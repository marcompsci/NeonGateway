// Neon Getaway skin: soft wrapped diffuse with per-channel scattering (red light bleeds further
// round the terminator and into shadow edges, like light under real skin), two specular lobes
// (a tight oily lobe modulated by the albedo alpha "oil" mask and a broad sheen lobe), a runtime
// painted normal map (creases, lips, lids) plus a tiled micro-normal for pores, SH ambient,
// environment reflections, a soft rim, main-light cascaded soft shadows, additional lights
// (forward and clustered), and fog. Four texture samples in the forward pass.
Shader "NeonGetaway/Skin"
{
    Properties
    {
        _BaseMap ("Albedo (A = oil)", 2D) = "white" {}
        _BaseColor ("Tint", Color) = (1,1,1,1)
        _BumpMap ("Normal", 2D) = "bump" {}
        _BumpScale ("Normal Strength", Float) = 1
        _DetailBump ("Pore Normal (tiled)", 2D) = "bump" {}
        _DetailTiling ("Pore Tiling (xy)", Vector) = (24, 14, 0, 0)
        _DetailStrength ("Pore Strength", Float) = 0.5
        _Smoothness ("Oily Lobe Smoothness", Range(0,1)) = 0.62
        _Sheen ("Sheen Lobe Smoothness", Range(0,1)) = 0.32
        _SpecWeight ("Specular", Range(0,2)) = 1
        _Wrap ("Scatter Wrap", Range(0,1)) = 0.5
        _ScatterColor ("Scatter Colour", Color) = (0.9, 0.32, 0.22, 1)
        _Rim ("Rim", Range(0,1)) = 0.25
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
            half _BumpScale;
            float4 _DetailTiling;
            half _DetailStrength;
            half _Smoothness;
            half _Sheen;
            half _SpecWeight;
            half _Wrap;
            half4 _ScatterColor;
            half _Rim;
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

            #include "NGPeople.hlsl"

            TEXTURE2D(_BaseMap);    SAMPLER(sampler_BaseMap);
            TEXTURE2D(_BumpMap);    SAMPLER(sampler_BumpMap);
            TEXTURE2D(_DetailBump); SAMPLER(sampler_DetailBump);

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float4 tangentOS  : TANGENT;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                half3 normalWS    : TEXCOORD2;
                half4 tangentWS   : TEXCOORD3;
                half fogFactor    : TEXCOORD4;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings Vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                VertexPositionInputs p = GetVertexPositionInputs(v.positionOS.xyz);
                VertexNormalInputs n = GetVertexNormalInputs(v.normalOS, v.tangentOS);
                o.positionCS = p.positionCS;
                o.positionWS = p.positionWS;
                o.normalWS = n.normalWS;
                o.tangentWS = half4(n.tangentWS, v.tangentOS.w * GetOddNegativeScale());
                o.uv = TRANSFORM_TEX(v.uv, _BaseMap);
                o.fogFactor = ComputeFogFactor(p.positionCS.z);
                return o;
            }

            half3 SkinLight(Light light, half3 N, half3 Ns, half3 V, half3 albedo, half r1, half r2)
            {
                half3 L = light.direction;
                half ndl = dot(N, L);
                half ndls = dot(Ns, L);
                // Red uses the softest normal and the widest wrap: it scatters furthest.
                half3 ndl3 = half3(lerp(ndl, ndls, 0.8h), lerp(ndl, ndls, 0.45h), ndl);
                half3 w = _Wrap * half3(1.0h, 0.45h, 0.3h);
                half3 diff = saturate((ndl3 + w) / (1.0h + w));
                // Shadow edges glow warm (light scattered under the skin from the lit side).
                half s = saturate(light.shadowAttenuation);
                half3 shc = lerp(s.xxx, half3(1, 1, 1), (1.0h - s) * s * 2.2h * _ScatterColor.rgb);
                shc = min(shc, half3(1, 1, 1));
                half3 term = saturate(1.0h - abs(ndls) * 2.5h) * saturate(ndls + 0.3h) * _ScatterColor.rgb * 0.12h * s;
                half3 d = albedo * (diff * shc + term);

                half3 H = SafeNormalize(L + V);
                half nl = saturate(ndl);
                half nh = saturate(dot(N, H));
                half nv = saturate(dot(N, V)) + 1e-4h;
                half vh = saturate(dot(V, H));
                half spec = (NG_GGX(nh, nl, nv, r1) * 0.45h + NG_GGX(nh, nl, nv, r2) * 0.55h) * NG_Schlick(0.028h, vh) * nl * s * _SpecWeight;
                return (d + spec) * light.color * light.distanceAttenuation;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                half4 tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv);
                half3 albedo = tex.rgb * _BaseColor.rgb;
                half oil = tex.a;

                half3 nMap = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, i.uv), _BumpScale);
                half3 nDet = UnpackNormalScale(SAMPLE_TEXTURE2D(_DetailBump, sampler_DetailBump, i.uv * _DetailTiling.xy), _DetailStrength);
                half3 nTS = normalize(half3(nMap.xy + nDet.xy, nMap.z * nDet.z));
                half3 nTSsoft = normalize(half3(nMap.xy * 0.6h, nMap.z));

                half3 Nv = normalize(i.normalWS);
                half3 T = normalize(i.tangentWS.xyz);
                half3 B = cross(Nv, T) * i.tangentWS.w;
                half3x3 tbn = half3x3(T, B, Nv);
                half3 N = normalize(TransformTangentToWorld(nTS, tbn));
                half3 Ns = normalize(TransformTangentToWorld(nTSsoft, tbn));
                half3 V = GetWorldSpaceNormalizeViewDir(i.positionWS);

                // Oily lobe: the T-zone, nose and lips are shinier (oil mask in the albedo alpha).
                half r1 = 1.0h - saturate(_Smoothness * (0.55h + 0.65h * oil));
                half r2 = 1.0h - _Sheen;

                InputData inputData = NG_InputData(i.positionWS, N, V, i.positionCS);
                Light mainLight = GetMainLight(inputData.shadowCoord, i.positionWS, inputData.shadowMask);
                half3 col = SkinLight(mainLight, N, Ns, V, albedo, r1, r2);

                #if defined(_ADDITIONAL_LIGHTS)
                uint lightCount = GetAdditionalLightsCount();
                #if USE_CLUSTER_LIGHT_LOOP
                [loop] for (uint li = 0; li < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS); li++)
                {
                    Light dl = GetAdditionalLight(li, i.positionWS, inputData.shadowMask);
                    col += SkinLight(dl, N, Ns, V, albedo, r1, r2);
                }
                #endif
                LIGHT_LOOP_BEGIN(lightCount)
                    Light light = GetAdditionalLight(lightIndex, i.positionWS, inputData.shadowMask);
                    col += SkinLight(light, N, Ns, V, albedo, r1, r2);
                LIGHT_LOOP_END
                #endif
                #if defined(_ADDITIONAL_LIGHTS_VERTEX)
                col += VertexLighting(i.positionWS, Ns) * albedo;
                #endif

                // Ambient: SH on the soft normal (sky above, street below), a warm bounce in the
                // shadowed red channel, environment reflections and a soft rim.
                half3 sh = SampleSH(Ns);
                half nv = saturate(dot(N, V));
                col += sh * albedo * (1.0h + 0.05h * _ScatterColor.rgb);
                half fre = NG_Schlick(0.028h, nv);
                half3 env = GlossyEnvironmentReflection(reflect(-V, N), r1, 1.0h);
                col += env * fre * _SpecWeight * (0.12h + 0.3h * oil);
                half rim = pow(1.0h - nv, 4.0h) * _Rim;
                col += rim * sh * (albedo * 0.6h + 0.12h);
                col += pow(1.0h - nv, 4.0h) * _NGRim.rgb * (albedo + 0.1h) * 0.9h;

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
