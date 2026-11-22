// Neon Getaway water (round 4): the bay and the Pacific. Opaque and cheap: six travelling sine waves give the
// normals (no textures), a fresnel blend from the deep colour to the sky and city in the reflection probe, sun or
// moon glints, swell that grows away from the shore, and surf: vertex colour R is how close the shore is (foam
// lines run in toward the sand and break), G is how shallow it is (a greener, lighter shelf near the beach).
// Round 5: two scrolling layers of a ripple normal map on top of the swell (crisper reflections close up), a
// stronger fresnel toward the horizon (sky and the city's lights in the probe), sparkling sun/moon paths, and a
// ring of lapping foam round the pier piles and wharf edges (vertex colour B).
Shader "NeonGetaway/Water"
{
    Properties
    {
        _Deep ("Deep", Color) = (0.02, 0.09, 0.13, 1)
        _Shallow ("Shallow", Color) = (0.08, 0.3, 0.32, 1)
        _Foam ("Foam", Color) = (0.92, 0.95, 0.95, 1)
        _WaveScale ("Wave Scale", Float) = 1
        _NormalTex ("Ripples (normal map)", 2D) = "bump" {}
        _Ripple ("Ripple Strength", Range(0, 2)) = 0.45
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }
        LOD 200

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 _Deep;
            half4 _Shallow;
            half4 _Foam;
            float _WaveScale;
            float4 _NormalTex_ST;
            half _Ripple;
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
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            half _NGNight;
            TEXTURE2D(_NormalTex); SAMPLER(sampler_NormalTex);

            struct Attributes
            {
                float4 positionOS : POSITION;
                half4 color       : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half4 color       : TEXCOORD1;
                half fogFactor    : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            // Direction (xy), wavelength, amplitude.
            static const float4 W[6] =
            {
                float4(0.8, 0.6, 23.0, 0.10), float4(-0.3, 0.95, 13.0, 0.06), float4(0.95, -0.2, 7.0, 0.035),
                float4(-0.7, -0.7, 4.3, 0.02), float4(0.2, 0.98, 2.7, 0.012), float4(-0.9, 0.4, 1.7, 0.008),
            };

            float3 Waves(float2 p, float t, float swell, out float h)
            {
                float2 grad = 0;
                h = 0;
                [unroll] for (int k = 0; k < 6; k++)
                {
                    float2 d = normalize(W[k].xy);
                    float kk = 6.2831853 / W[k].z;
                    float speed = sqrt(9.8 / kk);
                    float a = W[k].w * (k < 2 ? swell : 1.0) * _WaveScale;
                    float ph = dot(d, p) * kk - speed * kk * t * 0.35;
                    h += a * sin(ph);
                    grad += d * (a * kk * cos(ph));
                }
                return normalize(float3(-grad.x, 1.0, -grad.y));
            }

            Varyings Vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                float3 ws = TransformObjectToWorld(v.positionOS.xyz);
                float h;
                Waves(ws.xz, _Time.y, 1.0 + 2.0 * (1.0 - v.color.g), h);
                ws.y += h * 0.6;
                o.positionWS = ws;
                o.positionCS = TransformWorldToHClip(ws);
                o.color = v.color;
                o.fogFactor = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                float t = _Time.y;
                half shore = i.color.r;
                half shallow = i.color.g;
                float h;
                float3 N = Waves(i.positionWS.xz, t, 1.0 + 2.0 * (1.0 - shallow), h);
                float dist = length(_WorldSpaceCameraPos - i.positionWS);
                // Far away the ripples average out: flatten the normal so the horizon doesn't sparkle.
                // Ripples: two layers of the normal map drifting in different directions, fading out with distance.
                float2 wp = i.positionWS.xz;
                half3 r1 = SAMPLE_TEXTURE2D(_NormalTex, sampler_NormalTex, wp / 9.0 + float2(t * 0.021, t * 0.013)).xyz * 2.0h - 1.0h;
                half3 r2 = SAMPLE_TEXTURE2D(_NormalTex, sampler_NormalTex, wp / 23.0 + float2(-t * 0.011, t * 0.017)).xyz * 2.0h - 1.0h;
                half rip = _Ripple * saturate(1.0 - dist / 260.0);
                N = normalize(N + float3(r1.x + r2.x, 0, r1.y + r2.y) * rip * 0.35);
                N = normalize(lerp(N, float3(0, 1, 0), saturate(dist / 900.0)));
                half3 V = GetWorldSpaceNormalizeViewDir(i.positionWS);
                half nv = saturate(dot(N, V));
                half fres = 0.02h + 0.98h * pow(1.0h - nv, 4.0h);

                half3 body = lerp(_Deep.rgb, _Shallow.rgb, shallow);
                Light sun = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                half3 lit = body * (SampleSH(half3(0, 1, 0)) * 0.9h + sun.color * saturate(sun.direction.y) * 0.25h * sun.shadowAttenuation);
                half3 env = GlossyEnvironmentReflection(reflect(-V, N), 0.08h, 1.0h);
                half3 col = lerp(lit, env, saturate(fres * 1.2h));
                // Glints of the sun (or the moon).
                half3 H = SafeNormalize(sun.direction + V);
                half glint = pow(saturate(dot(N, H)), 380.0h) * 6.0h + pow(saturate(dot(N, H)), 60.0h) * 0.25h;
                col += glint * sun.color * sun.shadowAttenuation;

                // Surf: lines of foam running in to the beach, breaking and fading on the sand.
                half band = saturate(shore * 1.3h);
                float wave = frac(shore * 3.0 - t * 0.12 + sin(i.positionWS.z * 0.05 + i.positionWS.x * 0.02) * 0.08);
                half crest = smoothstep(0.82h, 0.97h, wave) * band;
                half lace = step(0.55h, frac(sin(dot(floor(i.positionWS.xz * 1.7), float2(12.9898, 78.233))) * 43758.5453)) * band * band;
                half wash = smoothstep(0.75h, 1.0h, shore);
                half foam = saturate(crest + wash * (0.55h + 0.35h * lace) + lace * crest);
                // Foam lapping round piles and wharf edges (B), breaking up with the ripples.
                half pier = i.color.b;
                half lap = smoothstep(0.35h, 0.9h, pier + 0.25h * sin(t * 1.3 + wp.x * 0.7 + wp.y * 0.5) + (r1.x + r2.y) * 0.35h);
                foam = saturate(foam + lap * 0.8h);
                col = lerp(col, _Foam.rgb * (SampleSH(half3(0, 1, 0)) + sun.color * 0.6h * sun.shadowAttenuation), foam * 0.85h);

                col = MixFog(col, i.fogFactor);
                return half4(col, 1);
            }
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
    FallBack "Universal Render Pipeline/Unlit"
}
