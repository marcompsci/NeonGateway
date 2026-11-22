// Neon Getaway eyes. The same shader draws two layers:
//  _Cornea = 0: the eyeball (opaque) - iris/sclera texture, soft wrapped diffuse (eyes scatter
//               light), eye-socket occlusion (darker under the upper lid and towards the
//               corners) and a little gloss.
//  _Cornea = 1: the wet cornea shell over the iris (additive, no depth write) - only reflection:
//               a very sharp highlight from the main and additional lights, the environment, and
//               a soft catch-light so eyes keep their sparkle in shade.
// One texture sample.
Shader "NeonGetaway/Eye"
{
    Properties
    {
        _BaseMap ("Iris / Sclera", 2D) = "white" {}
        _BaseColor ("Tint", Color) = (1,1,1,1)
        _Cornea ("Cornea Layer", Float) = 0
        _Gloss ("Cornea Smoothness", Range(0,1)) = 0.96
        _Socket ("Socket Occlusion", Range(0,1)) = 0.7
        _CatchLight ("Catch Light", Range(0,2)) = 0.6
        _Radius ("Eyeball Radius (object space)", Float) = 0.012
        [Enum(UnityEngine.Rendering.BlendMode)] _SrcBlend ("Src Blend", Float) = 1
        [Enum(UnityEngine.Rendering.BlendMode)] _DstBlend ("Dst Blend", Float) = 0
        _ZWrite ("ZWrite", Float) = 1
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }
        LOD 300

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            half _Cornea;
            half _Gloss;
            half _Socket;
            half _CatchLight;
            float _Radius;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            Blend [_SrcBlend] [_DstBlend]
            ZWrite [_ZWrite]
            Cull Back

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

            #include "NGPeople.hlsl"

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                half3 normalWS    : TEXCOORD2;
                float3 positionOS : TEXCOORD3;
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
                o.positionOS = v.positionOS.xyz;
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.uv = TRANSFORM_TEX(v.uv, _BaseMap);
                o.fogFactor = ComputeFogFactor(p.positionCS.z);
                return o;
            }

            half CorneaSpec(half3 N, half3 L, half3 V, half rough)
            {
                half3 H = SafeNormalize(L + V);
                half nl = saturate(dot(N, L));
                half nv = saturate(dot(N, V)) + 1e-4h;
                return NG_GGX(saturate(dot(N, H)), nl, nv, rough) * NG_Schlick(0.04h, saturate(dot(V, H))) * nl;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                half3 N = normalize(i.normalWS);
                half3 V = GetWorldSpaceNormalizeViewDir(i.positionWS);
                InputData inputData = NG_InputData(i.positionWS, N, V, i.positionCS);
                Light mainLight = GetMainLight(inputData.shadowCoord, i.positionWS, inputData.shadowMask);
                half shadow = mainLight.shadowAttenuation * mainLight.distanceAttenuation;
                half rough = 1.0h - _Gloss;
                half3 sh = SampleSH(N);

                if (_Cornea > 0.5h)
                {
                    half3 c = CorneaSpec(N, mainLight.direction, V, rough) * mainLight.color * shadow;
                    #if defined(_ADDITIONAL_LIGHTS)
                    uint lightCount = GetAdditionalLightsCount();
                    LIGHT_LOOP_BEGIN(lightCount)
                        Light light = GetAdditionalLight(lightIndex, i.positionWS);
                        c += CorneaSpec(N, light.direction, V, rough * 1.5h) * light.color * light.distanceAttenuation;
                    LIGHT_LOOP_END
                    #endif
                    half nv = saturate(dot(N, V));
                    half fre = NG_Schlick(0.04h, nv);
                    c += GlossyEnvironmentReflection(reflect(-V, N), rough, 1.0h) * fre * 1.2h;
                    // Catch-light: a soft key from above and slightly to the side of the camera.
                    half3 up = half3(UNITY_MATRIX_V[1].xyz);
                    half3 right = half3(UNITY_MATRIX_V[0].xyz);
                    half3 Lc = normalize(V + up * 0.55h + right * 0.25h);
                    c += CorneaSpec(N, Lc, V, 0.12h) * _CatchLight * (0.05h + Luminance(sh)) * 0.5h;
                    return half4(max(c, 0), 0);
                }

                half4 tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv);
                half3 albedo = tex.rgb * _BaseColor.rgb;
                // Socket occlusion: the upper lid and brow ridge shade the top of the ball, the
                // corners sink into the socket.
                float3 p = i.positionOS / max(_Radius, 1e-4);
                // (round 5: tighter - a soft band under the upper lid, a little at the lower
                // lid and the corners - so the visible white stays white instead of grey)
                half lid = smoothstep(0.22h, 0.78h, (half)p.y);
                half lower = smoothstep(-0.5h, -0.85h, (half)p.y);
                half side = smoothstep(0.55h, 0.95h, (half)abs(p.x));
                half ao = 1.0h - _Socket * saturate(lid * 0.8h + side * 0.45h + lower * 0.3h);
                half ndl = dot(N, mainLight.direction);
                half diff = saturate((ndl + 0.6h) / 1.6h);
                half3 col = albedo * (diff * mainLight.color * shadow * ao + sh * ao * 0.8h);
                #if defined(_ADDITIONAL_LIGHTS)
                uint lightCount2 = GetAdditionalLightsCount();
                LIGHT_LOOP_BEGIN(lightCount2)
                    Light light = GetAdditionalLight(lightIndex, i.positionWS);
                    col += albedo * saturate((dot(N, light.direction) + 0.6h) / 1.6h) * light.color * light.distanceAttenuation * ao;
                LIGHT_LOOP_END
                #endif
                col += CorneaSpec(N, mainLight.direction, V, 0.35h) * mainLight.color * shadow * 0.3h;
                // Wet film over the sclera: a tight sheen and a soft environment reflection.
                col += CorneaSpec(N, mainLight.direction, V, 0.12h) * mainLight.color * shadow * 0.18h * ao;
                col += GlossyEnvironmentReflection(reflect(-V, N), 0.2h, 1.0h) * NG_Schlick(0.04h, saturate(dot(N, V))) * 0.25h * ao * (0.35h + 0.65h * shadow);
                col = MixFog(col, i.fogFactor);
                return half4(col, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ZWrite [_ZWrite]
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

            half DepthFrag(VOut i) : SV_Target
            {
                clip(0.5h - _Cornea);
                return i.positionCS.z;
            }
            ENDHLSL
        }
    }
    FallBack "Universal Render Pipeline/Lit"
}
