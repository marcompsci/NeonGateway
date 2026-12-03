// Neon Getaway city surfaces (round 4): one shader for every wall, roof and ground in Port Aurora.
//
// UV0.xy tiles a module inside one cell of a 4 x 4 texture atlas, UV0.z picks the cell (0-15), so a whole chunk of
// buildings in many styles is one material and one draw call. The vertex colour paints the module where the atlas
// alpha says it's paintable (pastel Victorians, stucco, tinted glass); its alpha seeds which windows are lit.
// Detail map: R glass, G smoothness, B shop window (always lit at night), A puddle mask (ground).
// Glass is interior-mapped: each window looks into a room 4.5 m deep (back wall, side walls, floor, ceiling,
// sometimes blinds) laid out on a world-aligned grid, lit at night by a share of the rooms that grows with _NGNight.
// Main light with cascaded soft shadows, SH ambient, environment reflections (a reflection probe), additional
// lights (forward and clustered), fog. Wet streets (global _NGWet) darken and turn glossy, puddles first.
Shader "NeonGetaway/City"
{
    Properties
    {
        _BaseMap ("Atlas Albedo (A = paint mask)", 2D) = "white" {}
        _DetailMap ("Atlas Detail (R glass, G smooth, B shop, A puddle)", 2D) = "black" {}
        _Smooth ("Smoothness Scale", Range(0, 2)) = 1
        _TintAll ("Vertex Colour Tints Everything", Range(0, 1)) = 0
        _Interior ("Interior Mapping", Range(0, 1)) = 1
        _WetAffects ("Gets Wet", Range(0, 1)) = 1
        _Cells ("Atlas Cells Per Side", Float) = 4
        _VertexGlow ("Vertex Colour Glow (round 11 neon)", Range(0, 4)) = 0
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }
        LOD 300

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half _Smooth;
            half _TintAll;
            half _Interior;
            half _WetAffects;
            float _Cells;
            half _VertexGlow;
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
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap);   SAMPLER(sampler_BaseMap);
            TEXTURE2D(_DetailMap); SAMPLER(sampler_DetailMap);
            half _NGNight;
            half _NGWet;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float3 uv         : TEXCOORD0;
                half4 color       : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 uv         : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                half3 normalWS    : TEXCOORD2;
                half4 color       : TEXCOORD3;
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
                o.uv = v.uv;
                o.color = v.color;
                o.fogFactor = ComputeFogFactor(p.positionCS.z);
                return o;
            }

            float Hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            half GGXSpec(half3 N, half3 L, half3 V, half roughness)
            {
                half3 H = SafeNormalize(L + V);
                half nh = saturate(dot(N, H));
                half nl = saturate(dot(N, L));
                half a = max(roughness * roughness, 0.002h);
                half a2 = a * a;
                float d = nh * nh * (a2 - 1.0) + 1.0;
                half D = a2 / max(PI * d * d, 1e-5);
                return D * 0.25h * nl;
            }

            // The room behind a window: returns its colour (lit rooms emit).
            half3 Room(float3 positionWS, half3 N, half seed, half shop, out half lit)
            {
                const float RW = 3.6, RH = 3.2, RD = 4.5;
                float3 T = normalize(float3(N.z, 0, -N.x));
                float2 rc = float2(dot(positionWS, T) / RW, positionWS.y / RH);
                float2 rid = floor(rc);
                float3 o = float3(frac(rc), 0.0);
                float3 dirWS = normalize(positionWS - _WorldSpaceCameraPos);
                float3 d = float3(dot(dirWS, T) / RW, dirWS.y / RH, max(-dot(dirWS, N), 0.02) / RD);
                d.x = abs(d.x) < 1e-4 ? 1e-4 : d.x;
                d.y = abs(d.y) < 1e-4 ? 1e-4 : d.y;
                float3 t3 = (step(0.0, d) - o) / d;
                float tmin = min(min(t3.x, t3.y), t3.z);
                float3 h = o + d * tmin;

                float r1 = Hash21(rid + seed * 17.0);
                float r2 = Hash21(rid.yx * 1.7 + seed * 5.0 + 3.1);
                float r3 = Hash21(rid * 2.3 + 7.7);
                // Wallpaper and floor.
                half3 wall = lerp(half3(0.82, 0.76, 0.66), half3(0.62, 0.7, 0.74), step(0.5, r2));
                wall = lerp(wall, half3(0.7, 0.74, 0.6), step(0.8, r2));
                half3 floorC = lerp(half3(0.36, 0.24, 0.15), half3(0.3, 0.3, 0.32), step(0.55, r3));
                half3 ceilC = half3(0.85, 0.84, 0.8);
                half3 col;
                half shadeFace;
                if (t3.z <= tmin + 1e-4) { col = wall; shadeFace = 0.9; }
                else if (t3.y <= tmin + 1e-4) { col = d.y > 0 ? ceilC : floorC; shadeFace = d.y > 0 ? 1.0 : 0.75; }
                else { col = wall * 0.85; shadeFace = 0.8; }
                // A bit of furniture: a dark band low on the back wall.
                if (t3.z <= tmin + 1e-4 && h.y < 0.32 && abs(h.x - 0.5) < 0.3 * r1 + 0.1) col *= 0.35;

                half litShare = lerp(0.04, 0.55 + 0.2 * (seed - 0.5), _NGNight);
                lit = shop > 0.5 ? 1.0 : step(r1, litShare);
                half3 lamp = lerp(half3(1.0, 0.72, 0.42), half3(1.0, 0.9, 0.75), step(0.7, r3));
                lamp = lerp(lamp, half3(0.55, 0.7, 1.0), step(0.93, r3));   // a television
                if (shop > 0.5) lamp = half3(1.0, 0.88, 0.7) * 1.5;
                // Light falls off into the room and pools under the ceiling lamp.
                half pool = saturate(1.0 - length(h.xz - float2(0.5, 0.45)) * 1.4);
                half3 litCol = col * lamp * (0.55 + 0.6 * pool) * shadeFace * (1.15 - 0.5 * h.z);
                half3 dayCol = col * shadeFace * (0.32 - 0.18 * h.z);
                // Blinds in some windows, part way down.
                half blindsDown = step(0.62, r2) * (0.35 + 0.5 * r1);
                if (o.y > 1.0 - blindsDown)
                {
                    half slat = step(0.4, frac(o.y * 26.0));
                    half3 b = half3(0.85, 0.82, 0.75) * (0.75 + 0.25 * slat);
                    litCol = b * lamp * 0.6;
                    dayCol = b * 0.45;
                }
                return lerp(dayCol, litCol, lit * max(_NGNight, shop * 0.25));
            }

            half3 Shade(Light light, half3 N, half3 V, half3 albedo, half roughness, half specScale)
            {
                half ndl = saturate(dot(N, light.direction));
                half atten = light.shadowAttenuation * light.distanceAttenuation;
                half3 diff = albedo * ndl;
                half spec = GGXSpec(N, light.direction, V, roughness) * specScale;
                return (diff + spec) * light.color * atten;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                float cells = _Cells;
                float idx = floor(i.uv.z + 0.5);
                float cx = fmod(idx, cells), cy = floor(idx / cells);
                const float inner = 480.0 / 2048.0, gut = 16.0 / 2048.0, step0 = 512.0 / 2048.0;
                float2 origin = float2(cx * step0 + gut, 1.0 - cy * step0 - gut - inner);
                float2 local = i.uv.xy;
                float2 auv = origin + frac(local) * inner;
                float2 dx = ddx(local) * inner, dy = ddy(local) * inner;
                half4 alb = SAMPLE_TEXTURE2D_GRAD(_BaseMap, sampler_BaseMap, auv, dx, dy);
                half4 det = SAMPLE_TEXTURE2D_GRAD(_DetailMap, sampler_DetailMap, auv, dx, dy);

                half paint = saturate(alb.a + _TintAll);
                half3 albedo = lerp(alb.rgb, alb.rgb * i.color.rgb, paint);
                half smooth = saturate(det.g * _Smooth);
                half3 N = normalize(i.normalWS);
                half3 V = GetWorldSpaceNormalizeViewDir(i.positionWS);

                // Rain: horizontal surfaces darken and shine, puddles first.
                half up = saturate(N.y * 3.0 - 2.0) * _WetAffects;
                half wet = _NGWet * up;
                half puddle = saturate(det.a * 1.6 - 0.2) * saturate(_NGWet * 2.0 - 0.6) * up;
                albedo *= lerp(1.0h, 0.55h, wet);
                albedo *= lerp(1.0h, 0.45h, puddle);
                smooth = lerp(smooth, 0.78h, wet);
                smooth = lerp(smooth, 0.97h, puddle);
                half3 Nr = normalize(lerp(N, half3(0, 1, 0), puddle));

                InputData inputData = (InputData)0;
                inputData.positionWS = i.positionWS;
                inputData.normalWS = Nr;
                inputData.viewDirectionWS = V;
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                #if defined(MAIN_LIGHT_CALCULATE_SHADOWS)
                    inputData.shadowCoord = TransformWorldToShadowCoord(i.positionWS);
                #else
                    inputData.shadowCoord = float4(0, 0, 0, 0);
                #endif
                inputData.shadowMask = half4(1, 1, 1, 1);

                half glass = step(0.5, det.r) * step(abs(N.y), 0.5);
                half roughness = 1.0h - smooth;
                half nv = saturate(dot(Nr, V));
                half fres = 0.04h + 0.96h * pow(1.0h - nv, 5.0h);
                half3 col;
                half3 emission = 0;
                Light mainLight = GetMainLight(inputData.shadowCoord, i.positionWS, inputData.shadowMask);

                if (glass > 0.5)
                {
                    // Window glass: the room behind it, the sky and city in front of it.
                    half lit = 0;
                    half3 room = _Interior > 0.5 ? Room(i.positionWS, N, i.color.a, det.b, lit) : half3(0.05, 0.06, 0.07);
                    half tinted = alb.a;                                   // curtain-wall glass carries the building tint
                    half3 tint = lerp(half3(1, 1, 1), i.color.rgb * 1.6, tinted);
                    half see = lerp(1.0h, 0.35h, tinted);
                    half3 env = GlossyEnvironmentReflection(reflect(-V, N), 0.05h, 1.0h) * tint;
                    half refl = saturate(0.18h + 0.82h * pow(1.0h - nv, 4.0h)) * lerp(1.0h, 0.55h, lit * _NGNight);
                    half3 behind = room * see;
                    col = lerp(behind * (1.0h - _NGNight * 0.5h) + alb.rgb * 0.15h, env, refl);
                    // Lit rooms glow through the glass (emission is not shadowed).
                    emission = room * see * lit * max(_NGNight, det.b * 0.35h) * (1.0h - refl * 0.6h);
                    half spec = GGXSpec(N, mainLight.direction, V, 0.06h);
                    col += spec * mainLight.color * mainLight.shadowAttenuation * 0.5h;
                }
                else
                {
                    col = Shade(mainLight, Nr, V, albedo, roughness, smooth * 0.6h + puddle * 2.0h);
                    #if defined(_ADDITIONAL_LIGHTS)
                    uint lightCount = GetAdditionalLightsCount();
                    #if USE_CLUSTER_LIGHT_LOOP
                    [loop] for (uint li = 0; li < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS); li++)
                    {
                        Light dl = GetAdditionalLight(li, i.positionWS, inputData.shadowMask);
                        col += Shade(dl, Nr, V, albedo, roughness, smooth);
                    }
                    #endif
                    LIGHT_LOOP_BEGIN(lightCount)
                        Light light = GetAdditionalLight(lightIndex, i.positionWS, inputData.shadowMask);
                        col += Shade(light, Nr, V, albedo, roughness, smooth);
                    LIGHT_LOOP_END
                    #endif
                    #if defined(_ADDITIONAL_LIGHTS_VERTEX)
                    col += VertexLighting(i.positionWS, Nr) * albedo;
                    #endif
                    col += SampleSH(Nr) * albedo;
                    half3 env = GlossyEnvironmentReflection(reflect(-V, Nr), roughness, 1.0h);
                    col += env * fres * smooth * (0.5h + 0.5h * smooth);
                    // Shop glow from a doorway light (detail B on non-glass, e.g. porch lights).
                    emission += alb.rgb * det.b * _NGNight * 2.0h;
                }

                // Round 11: neon painted by the vertex colour (the state's signs and strips in one material): dimmer by day.
                emission += i.color.rgb * _VertexGlow * lerp(0.45h, 1.0h, _NGNight);
                col += emission;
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
            Cull Back

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex DepthVert
            #pragma fragment DepthFrag
            #pragma multi_compile_instancing

            struct A { float4 positionOS : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct VOut { float4 positionCS : SV_POSITION; };

            VOut DepthVert(A v)
            {
                VOut o;
                UNITY_SETUP_INSTANCE_ID(v);
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                return o;
            }

            half DepthFrag(VOut i) : SV_Target { return i.positionCS.z; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormals" }
            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex DNVert
            #pragma fragment DNFrag
            #pragma multi_compile_instancing

            struct A { float4 positionOS : POSITION; float3 normalOS : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct VOut { float4 positionCS : SV_POSITION; half3 normalWS : TEXCOORD0; };

            VOut DNVert(A v)
            {
                VOut o;
                UNITY_SETUP_INSTANCE_ID(v);
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                return o;
            }

            half4 DNFrag(VOut i) : SV_Target { return half4(NormalizeNormalPerPixel(i.normalWS), 0); }
            ENDHLSL
        }
    }
    FallBack "Universal Render Pipeline/Lit"
}
