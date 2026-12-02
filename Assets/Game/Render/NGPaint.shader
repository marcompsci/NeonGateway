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
        // Round 10 body shop (garage agent): two-tone, a wrap/livery and a door decal, all in object space normalised
        // by the body's bounds (no UVs needed). Zero = off, so every older car looks exactly as before.
        _Color2 ("Second Colour", Color) = (0.1, 0.1, 0.1, 1)
        _ToneMode ("Two-tone (0 off, 1 roof, 2 lower, 3 front/back, 4 shoulder)", Float) = 0
        _WrapMode ("Wrap (0 off, 1-9 patterns)", Float) = 0
        _WrapColor ("Wrap Colour", Color) = (1, 1, 1, 1)
        _DecalMode ("Decal (0 off, 1-7)", Float) = 0
        _DecalColor ("Decal Colour", Color) = (1, 0.8, 0.1, 1)
        _DecalNum ("Decal Number", Float) = 7
        _BodyMin ("Body Min (object)", Vector) = (-1, 0, -2.2, 0)
        _BodyMax ("Body Max (object)", Vector) = (1, 1.4, 2.2, 0)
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
            float4 _Color2;
            float _ToneMode;
            float _WrapMode;
            float4 _WrapColor;
            float _DecalMode;
            float4 _DecalColor;
            float _DecalNum;
            float4 _BodyMin;
            float4 _BodyMax;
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

            // Round 10: a 7-segment digit (0-9) in a 0..1 box; returns 1 on a lit segment.
            float NGP_Seg(float2 p, float2 a, float2 b, float w)
            {
                float2 pa = p - a, ba = b - a;
                float h = saturate(dot(pa, ba) / dot(ba, ba));
                return step(length(pa - ba * h), w);
            }

            float NGP_Bit(float bits, float k) { return fmod(floor(bits / exp2(k)), 2.0); }

            float NGP_Digit(float2 p, float d)
            {
                float inside = step(0.0, p.x) * step(p.x, 1.0) * step(0.0, p.y) * step(p.y, 1.0);
                // Segments a..g as bits: a top, b top-right, c bottom-right, d bottom, e bottom-left, f top-left, g middle.
                float bits = d < 0.5 ? 63.0 : d < 1.5 ? 6.0 : d < 2.5 ? 91.0 : d < 3.5 ? 79.0 : d < 4.5 ? 102.0 : d < 5.5 ? 109.0 : d < 6.5 ? 125.0 : d < 7.5 ? 7.0 : d < 8.5 ? 127.0 : 111.0;
                float w = 0.11, m = 0.0;
                float2 tl = float2(0.15, 0.9), tr = float2(0.85, 0.9), ml = float2(0.15, 0.5), mr = float2(0.85, 0.5), bl = float2(0.15, 0.1), br = float2(0.85, 0.1);
                m = max(m, NGP_Bit(bits, 0.0) * NGP_Seg(p, tl, tr, w));
                m = max(m, NGP_Bit(bits, 1.0) * NGP_Seg(p, tr, mr, w));
                m = max(m, NGP_Bit(bits, 2.0) * NGP_Seg(p, mr, br, w));
                m = max(m, NGP_Bit(bits, 3.0) * NGP_Seg(p, bl, br, w));
                m = max(m, NGP_Bit(bits, 4.0) * NGP_Seg(p, ml, bl, w));
                m = max(m, NGP_Bit(bits, 5.0) * NGP_Seg(p, tl, ml, w));
                m = max(m, NGP_Bit(bits, 6.0) * NGP_Seg(p, ml, mr, w));
                return m * inside;
            }

            // Round 10: the door decal's shape in decal space (-1..1 square), 1 = paint it. One return, floats only.
            float NGP_Decal(float2 q, float mode, float num)
            {
                float r = length(q);
                float result = 0.0;
                if (mode < 1.5)
                {
                    // Race number: a roundel ring with two digits inside.
                    float ring = step(0.86, r) * step(r, 1.0);
                    float tens = floor(num / 10.0);
                    float ones = num - tens * 10.0;
                    float2 dq = q * float2(1.0, 0.85);
                    float two = max(NGP_Digit((dq - float2(-0.62, -0.55)) / float2(0.58, 1.1), tens), NGP_Digit((dq - float2(0.04, -0.55)) / float2(0.58, 1.1), ones));
                    float one = NGP_Digit((dq - float2(-0.29, -0.55)) / float2(0.58, 1.1), ones);
                    result = max(ring, lerp(one, two, step(0.5, tens)));
                }
                else if (mode < 2.5)
                {
                    float a = step(abs(q.x - (q.y * 0.45 + 0.15)), 0.16) * step(0.0, q.y) * step(q.y, 0.95);
                    float b = step(abs(q.x - (q.y * 0.45 - 0.15)), 0.16) * step(-0.95, q.y) * step(q.y, 0.0);
                    float c = step(abs(q.y), 0.12) * step(abs(q.x), 0.32);
                    result = max(max(a, b), c);
                }
                else if (mode < 3.5)
                {
                    float ang = atan2(q.x, q.y);
                    float k = cos(floor(0.5 + ang / 1.2566) * 1.2566 - ang);
                    float rad = lerp(0.42, 1.0, pow(saturate(k), 18.0));
                    result = step(r * (0.75 + 0.25 * k), rad * 0.95);
                }
                else if (mode < 4.5)
                {
                    float disc = step(r, 0.28);
                    float2 wq = float2(abs(q.x) - 0.55, q.y - 0.12 + 0.25 * abs(q.x));
                    float feather = step(length(wq / float2(0.48, 0.2)), 1.0) * step(0.2, abs(q.x));
                    result = max(disc, feather);
                }
                else if (mode < 5.5)
                {
                    float almond = step(abs(q.y), 0.55 * (1.0 - q.x * q.x));
                    result = max(almond * (1.0 - step(r, 0.42)), step(r, 0.22));
                }
                else if (mode < 6.5)
                {
                    float y = 0.35 * sin(q.x * 3.6) - 0.1;
                    result = step(abs(q.y - y), 0.16) * step(abs(q.x), 1.0);
                }
                else
                {
                    float band = step(abs(q.y + 0.45), 0.15) * step(abs(q.x), 0.8);
                    float px = frac((q.x + 0.8) / 1.6 * 3.0) - 0.5;
                    float pts = step(q.y + 0.3, 0.9 - abs(px) * 2.4) * step(-0.3, q.y) * step(abs(q.x), 0.8);
                    result = max(band, pts);
                }
                return result;
            }

            float3 NGP_Body(float3 colour, float3 po, float3 nO)
            {
                float3 bsz = max(_BodyMax.xyz - _BodyMin.xyz, float3(0.01, 0.01, 0.01));
                float3 u = saturate((po - _BodyMin.xyz) / bsz);
                float sideFace = step(0.5, abs(nO.x));
                // Two-tone.
                float tone = floor(_ToneMode + 0.5);
                float t = 0.0;
                if (abs(tone - 1.0) < 0.5) t = step(0.74, u.y);
                else if (abs(tone - 2.0) < 0.5) t = step(u.y, 0.36);
                else if (abs(tone - 3.0) < 0.5) t = step(0.5, u.z);
                else if (abs(tone - 4.0) < 0.5) t = step(0.56, u.y);
                colour = lerp(colour, _Color2.rgb, t);
                // Wrap / livery.
                float wrap = floor(_WrapMode + 0.5);
                float m = 0.0;
                if (abs(wrap - 1.0) < 0.5) { float d = abs(u.x - 0.5); m = step(0.035, d) * step(d, 0.11) * (1.0 - sideFace); }
                else if (abs(wrap - 2.0) < 0.5) { float y = 0.3 + 0.28 * u.z; m = step(abs(u.y - y), 0.05) * sideFace * step(0.08, u.z) * step(u.z, 0.95); }
                else if (abs(wrap - 3.0) < 0.5) { m = step(frac(u.z * 7.0 + abs(u.y - 0.42) * 5.0), 0.3) * step(0.26, u.y) * step(u.y, 0.58) * step(0.35, u.z); }
                else if (abs(wrap - 4.0) < 0.5) { float c = fmod(floor(u.z * 30.0) + floor(u.y * 30.0), 2.0); m = c * step(0.3, u.y) * step(u.y, 0.44) * sideFace; }
                else if (abs(wrap - 5.0) < 0.5) { float3 cell = floor(float3(u.x * 3.0, u.y * 5.0 + u.z * 2.0, u.z * 9.0 - u.y * 3.0)); m = step(0.55, NGP_Hash31(cell + 3.1)); }
                else if (abs(wrap - 6.0) < 0.5) { m = smoothstep(0.15, 0.85, u.z); }
                else if (abs(wrap - 7.0) < 0.5) { m = max(step(abs(u.y - 0.54), 0.006) * sideFace, step(abs(u.x - 0.5), 0.006) * (1.0 - sideFace) * step(0.6, u.y)); }
                else if (abs(wrap - 8.0) < 0.5) { float2 h = float2(u.z * 26.0, u.y * 30.0 + fmod(floor(u.z * 26.0), 2.0) * 0.5); float2 f = abs(frac(h) - 0.5); m = step(0.42, max(f.x, f.y)) * step(u.z, 0.55); }
                else if (abs(wrap - 9.0) < 0.5) { float f = u.z - 0.42 - 0.12 * sin(u.y * 32.0 + NGP_Noise3(po * 4.0) * 3.0) - 0.4 * abs(u.y - 0.42); m = step(0.0, f) * step(0.22, u.y) * step(u.y, 0.62); }
                colour = lerp(colour, _WrapColor.rgb, m);
                // Door decal on both sides (mirrored on the left so a number reads the right way round).
                float decal = floor(_DecalMode + 0.5);
                if (decal > 0.5 && sideFace > 0.5)
                {
                    float cz = (_BodyMin.z + _BodyMax.z) * 0.5 - bsz.z * 0.04, cy = _BodyMin.y + bsz.y * 0.4;
                    float size = min(bsz.y * 0.2, 0.36);
                    float2 q = float2((po.z - cz) * (nO.x > 0 ? 1.0 : -1.0), po.y - cy) / size;
                    if (abs(q.x) <= 1.05 && abs(q.y) <= 1.05) colour = lerp(colour, _DecalColor.rgb, NGP_Decal(q, decal, floor(_DecalNum + 0.5)));
                }
                return colour;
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
                if (_ToneMode > 0.5 || _WrapMode > 0.5 || _DecalMode > 0.5) colour = (half3)NGP_Body((float3)colour, po, normalize((float3)i.normalOS));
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
