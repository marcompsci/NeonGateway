// Neon Getaway car paint (round 5). A base coat (colour, metallic flake, pearl shift) under a clear coat: two
// specular lobes - the base's broad one and the lacquer's sharp one with its own Fresnel - both reflecting the
// reflection probe. Metallic flake sparkles in the base highlight (a hash on the object-space position, so the
// flakes stay put on the panel). Pearl tints the colour toward _PearlTint at grazing angles. Dirt (0-1) settles
// first low down and on the sills, dulls the lacquer and flattens the colour toward dust. In the rain (global
// _NGWet) beads of water stand on the paint: small domed drops that catch the light. Same property names as URP
// Lit (_BaseColor, _Smoothness, _Metallic) so everything that tints the paint still works.
Shader "NeonGetaway/Paint"
{
    Properties
    {
        _BaseColor ("Colour", Color) = (0.6, 0.05, 0.08, 1)
        _Smoothness ("Base Smoothness", Range(0, 1)) = 0.72
        _Metallic ("Metallic", Range(0, 1)) = 0.06
        _ClearCoat ("Clear Coat", Range(0, 1)) = 1
        _Flake ("Metallic Flake", Range(0, 1)) = 0
        _Pearl ("Pearl", Range(0, 1)) = 0
        _PearlTint ("Pearl Tint", Color) = (0.45, 0.65, 1, 1)
        _Dirt ("Dirt", Range(0, 1)) = 0
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }
        LOD 300

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor;
            half _Smoothness;
            half _Metallic;
            half _ClearCoat;
            half _Flake;
            half _Pearl;
            half4 _PearlTint;
            half _Dirt;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            Cull Back
            ZWrite On

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            half _NGWet;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS    : TEXCOORD1;
                float3 positionOS : TEXCOORD2;
                half3 normalOS    : TEXCOORD3;
                half fogFactor    : TEXCOORD4;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings Vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                VertexPositionInputs p = GetVertexPositionInputs(v.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.positionWS = p.positionWS;
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.positionOS = v.positionOS.xyz;
                o.normalOS = v.normalOS;
                o.fogFactor = ComputeFogFactor(p.positionCS.z);
                return o;
            }

            float NGP_Hash31(float3 p)
            {
                p = frac(p * 0.1031);
                p += dot(p, p.yzx + 33.33);
                return frac((p.x + p.y) * p.z);
            }

            float3 NGP_Hash33(float3 p)
            {
                p = float3(dot(p, float3(127.1, 311.7, 74.7)), dot(p, float3(269.5, 183.3, 246.1)), dot(p, float3(113.5, 271.9, 124.6)));
                return frac(sin(p) * 43758.5453);
            }

            // Value noise (for the dirt's patchiness).
            float NGP_Noise3(float3 p)
            {
                float3 i = floor(p), f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float n000 = NGP_Hash31(i), n100 = NGP_Hash31(i + float3(1, 0, 0)), n010 = NGP_Hash31(i + float3(0, 1, 0)), n110 = NGP_Hash31(i + float3(1, 1, 0));
                float n001 = NGP_Hash31(i + float3(0, 0, 1)), n101 = NGP_Hash31(i + float3(1, 0, 1)), n011 = NGP_Hash31(i + float3(0, 1, 1)), n111 = NGP_Hash31(i + float3(1, 1, 1));
                return lerp(lerp(lerp(n000, n100, f.x), lerp(n010, n110, f.x), f.y), lerp(lerp(n001, n101, f.x), lerp(n011, n111, f.x), f.y), f.z);
            }

            half NGP_D(half nh, half roughness)
            {
                half a = max(roughness * roughness, 0.002h);
                half a2 = a * a;
                float d = nh * nh * (a2 - 1.0) + 1.0;
                return a2 / max(PI * d * d, 1e-5);
            }

            half3 NGP_F(half3 f0, half vh)
            {
                return f0 + (1.0h - f0) * pow(1.0h - vh, 5.0h);
            }

            struct NGPSurf
            {
                half3 diffuse;      // base albedo for the diffuse term
                half3 f0;           // base specular colour
                half roughness;     // base lobe
                half coat;          // clear coat strength
                half coatRough;     // clear coat roughness
                half3 Nb;           // base normal (flake)
                half3 Nc;           // coat normal (beads)
            };

            half3 NGP_Lobe(Light light, NGPSurf s, half3 V)
            {
                half3 L = light.direction;
                half atten = light.shadowAttenuation * light.distanceAttenuation;
                half ndl = saturate(dot(s.Nc, L));
                half3 H = SafeNormalize(L + V);
                half vh = saturate(dot(V, H));
                // Clear coat on top: a sharp dielectric lobe; what it reflects doesn't reach the base.
                half fc = s.coat * (0.04h + 0.96h * pow(1.0h - vh, 5.0h));
                half coatSpec = NGP_D(saturate(dot(s.Nc, H)), s.coatRough) * 0.25h * fc;
                half3 baseSpec = NGP_D(saturate(dot(s.Nb, H)), s.roughness) * 0.25h * NGP_F(s.f0, vh);
                half3 diff = s.diffuse * saturate(dot(s.Nb, L));
                return ((diff + baseSpec) * (1.0h - fc) + coatSpec) * ndl * light.color * atten;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                half3 N = normalize(i.normalWS);
                half3 V = GetWorldSpaceNormalizeViewDir(i.positionWS);
                half nv = saturate(dot(N, V));
                float3 po = i.positionOS;

                // Dirt: settles low (below ~0.6 m), behind the wheels and on the lower panels first; patchy streaks.
                half low = saturate(1.0h - (half)po.y / 0.9h);
                half streak = NGP_Noise3(float3(po.x * 3.0, po.y * 9.0, po.z * 3.0)) * 0.6 + NGP_Noise3(po * 11.0) * 0.4;
                half dirtMask = saturate(_Dirt * (0.6h + 1.4h * low) * 1.25h - (1.0h - streak) * 0.55h);
                dirtMask = saturate(dirtMask + _Dirt * 0.25h);

                // Pearl: the colour slides toward the pearl tint as the panel turns away.
                half3 colour = _BaseColor.rgb;
                colour = lerp(colour, _PearlTint.rgb * max(max(colour.r, colour.g), colour.b) * 1.3h, _Pearl * pow(1.0h - nv, 2.0h) * 0.8h);

                // Metallic flake: each tiny cell of the paint has a slightly tilted flake.
                half3 Nb = N;
                half flakeLit = 0;
                if (_Flake > 0.01h)
                {
                    float3 cell = floor(po * 900.0);
                    float3 r = NGP_Hash33(cell) - 0.5;
                    Nb = normalize(N + (half3)r * 0.35h * _Flake);
                    flakeLit = step(0.82, NGP_Hash31(cell + 17.0)) * _Flake;
                }

                // Rain beads: domed drops on a jittered grid in object space (bigger and more on top surfaces).
                half3 Nc = N;
                half bead = 0;
                if (_NGWet > 0.01h)
                {
                    half3 nOS = normalize(i.normalOS);
                    float2 uv = abs(nOS.y) > 0.6 ? po.xz : (abs(nOS.x) > abs(nOS.z) ? po.zy : po.xy);
                    float scale = abs(nOS.y) > 0.6 ? 34.0 : 46.0;
                    float2 g = uv * scale;
                    float2 id = floor(g);
                    float2 f = frac(g) - 0.5;
                    float3 h = NGP_Hash33(float3(id, 3.7));
                    float2 c = (h.xy - 0.5) * 0.5;
                    float rad = 0.18 + 0.2 * h.z;
                    float d = length(f - c) / rad;
                    bead = (1.0 - saturate(d)) * step(0.35, h.z) * saturate(_NGWet * 1.5) * (1.0 - dirtMask * 0.5);
                    if (bead > 0.0)
                    {
                        float2 slope = (f - c) / rad * 0.9;
                        half3 Tw = normalize(cross(N, abs(N.y) < 0.9 ? half3(0, 1, 0) : half3(1, 0, 0)));
                        half3 Bw = cross(N, Tw);
                        Nc = normalize(N + (Tw * (half)slope.x + Bw * (half)slope.y) * (half)saturate(bead * 4.0));
                    }
                }

                NGPSurf s;
                half metal = _Metallic * (1.0h - dirtMask);
                half3 dust = half3(0.44h, 0.4h, 0.35h);
                half3 albedo = lerp(colour, dust, dirtMask * 0.85h);
                s.diffuse = albedo * (1.0h - metal);
                s.f0 = lerp(half3(0.04h, 0.04h, 0.04h), albedo, metal);
                s.roughness = lerp(1.0h - _Smoothness, 0.85h, dirtMask);
                s.coat = _ClearCoat * (1.0h - dirtMask * 0.85h);
                s.coatRough = lerp(0.04h, 0.02h, bead);
                s.Nb = Nb;
                s.Nc = Nc;
                // Water darkens the base a little where it lies (wet paint looks richer).
                s.diffuse *= 1.0h - 0.15h * saturate(_NGWet);

                float4 shadowCoord = TransformWorldToShadowCoord(i.positionWS);
                half4 shadowMask = half4(1, 1, 1, 1);
                Light mainLight = GetMainLight(shadowCoord, i.positionWS, shadowMask);
                half3 col = NGP_Lobe(mainLight, s, V);
                // Flake sparkle: tiny bright points in the main light's highlight.
                half3 Hm = SafeNormalize(mainLight.direction + V);
                col += flakeLit * pow(saturate(dot(Nb, Hm)), 200.0h) * 3.0h * mainLight.color * mainLight.shadowAttenuation * (1.0h - dirtMask);

                #if defined(_ADDITIONAL_LIGHTS)
                uint lightCount = GetAdditionalLightsCount();
                InputData inputData = (InputData)0;
                inputData.positionWS = i.positionWS;
                inputData.normalWS = N;
                inputData.viewDirectionWS = V;
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                #if USE_CLUSTER_LIGHT_LOOP
                [loop] for (uint li = 0; li < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS); li++)
                {
                    Light dl = GetAdditionalLight(li, i.positionWS, shadowMask);
                    col += NGP_Lobe(dl, s, V);
                }
                #endif
                LIGHT_LOOP_BEGIN(lightCount)
                    Light light = GetAdditionalLight(lightIndex, i.positionWS, shadowMask);
                    col += NGP_Lobe(light, s, V);
                LIGHT_LOOP_END
                #endif
                #if defined(_ADDITIONAL_LIGHTS_VERTEX)
                col += VertexLighting(i.positionWS, N) * s.diffuse;
                #endif

                // Ambient and reflections: the base's blurry one (tinted for metal), the coat's sharp one on top.
                col += SampleSH(Nb) * s.diffuse;
                half3 envBase = GlossyEnvironmentReflection(reflect(-V, Nb), s.roughness, 1.0h);
                half3 fb = s.f0 + (max(half3(1.0h - s.roughness, 1.0h - s.roughness, 1.0h - s.roughness), s.f0) - s.f0) * pow(1.0h - nv, 5.0h);
                half ncv = saturate(dot(Nc, V));
                half fcEnv = s.coat * (0.04h + 0.96h * pow(1.0h - ncv, 5.0h));
                half3 envCoat = GlossyEnvironmentReflection(reflect(-V, Nc), s.coatRough, 1.0h);
                col = col * (1.0h - fcEnv) + envBase * fb * (1.0h - fcEnv) * (1.0h - s.roughness * 0.6h) + envCoat * fcEnv;
                // Beads glint even off the coat's Fresnel.
                col += envCoat * bead * 0.25h;

                col = MixFog(col, i.fogFactor);
                return half4(col, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull Back

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex ShadowVert
            #pragma fragment ShadowFrag
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            struct A { float4 positionOS : POSITION; float3 normalOS : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct VOut { float4 positionCS : SV_POSITION; };

            VOut ShadowVert(A v)
            {
                VOut o;
                UNITY_SETUP_INSTANCE_ID(v);
                float3 positionWS = TransformObjectToWorld(v.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(v.normalOS);
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                    float3 lightDir = normalize(_LightPosition - positionWS);
                #else
                    float3 lightDir = _LightDirection;
                #endif
                o.positionCS = ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDir)));
                return o;
            }

            half4 ShadowFrag(VOut i) : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ZWrite On
            ColorMask R

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex DepthVert
            #pragma fragment DepthFrag
            #pragma multi_compile_instancing
            struct A { float4 positionOS : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct VOut { float4 positionCS : SV_POSITION; };
            VOut DepthVert(A v) { VOut o; UNITY_SETUP_INSTANCE_ID(v); o.positionCS = TransformObjectToHClip(v.positionOS.xyz); return o; }
            half DepthFrag(VOut i) : SV_Target { return i.positionCS.z; }
            ENDHLSL
        }
    }
    FallBack "Universal Render Pipeline/Lit"
}
