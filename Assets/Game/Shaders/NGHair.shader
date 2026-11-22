// Neon Getaway hair: strand-textured, alpha-tested with alpha-to-coverage (soft card edges under
// MSAA), double sided, Kajiya-Kay style anisotropic lighting with two shifted highlights (a
// white primary and a coloured, sparkly secondary), root-to-tip colour, wrapped diffuse,
// main-light soft shadows, additional lights and fog. The strand direction runs away from a
// crown point in object space (scalp hair) or straight down the surface (beards, lashes).
// Round 5: strand cards (uv.x >= 15.5, grown in Tools/people/strands.py) take the strand
// direction from the mesh tangent frame (along v), get depth from their layer (floor(u) - 16:
// inner layers darker and denser), and use depth-aware alpha-to-coverage: the alpha is
// rescaled by the texture's mip level (thin strands don't vanish with distance) and sharpened
// by its screen-space derivative (crisp strands up close, dithered coverage far away).
// Two texture samples in the forward pass.
Shader "NeonGetaway/Hair"
{
    Properties
    {
        _BaseMap ("Strands (R tone, G root->tip, B shift noise, A alpha)", 2D) = "white" {}
        _BaseColor ("Hair Colour", Color) = (0.1,0.07,0.05,1)
        _RootColor ("Root Colour", Color) = (0.05,0.035,0.03,1)
        _TipColor ("Tip Colour", Color) = (0.16,0.11,0.08,1)
        _Cutoff ("Alpha Cutoff", Range(0,1)) = 0.35
        _Crown ("Crown (xyz object space, w 1 radial / 0 down / 2 mesh tangents)", Vector) = (0, 0.2, -0.02, 1)
        _Shift1 ("Primary Shift", Range(-1,1)) = 0.08
        _Shift2 ("Secondary Shift", Range(-1,1)) = -0.12
        _Exp1 ("Primary Exponent", Float) = 90
        _Exp2 ("Secondary Exponent", Float) = 22
        _Spec1 ("Primary Strength", Float) = 0.22
        _Spec2 ("Secondary Strength", Float) = 0.45
        _Wrap ("Diffuse Wrap", Range(0,1)) = 0.45
        _Occlusion ("Root Occlusion", Range(0,1)) = 0.5
        _EdgeFade ("Silhouette Fade (shells)", Range(0,1)) = 0
        _Solid ("Solid on top (shell under cards)", Range(0,1)) = 0
    }

    SubShader
    {
        Tags { "RenderType"="TransparentCutout" "RenderPipeline"="UniversalPipeline" "Queue"="AlphaTest" }
        LOD 300

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            half4 _RootColor;
            half4 _TipColor;
            half _Cutoff;
            float4 _Crown;
            half _Shift1;
            half _Shift2;
            half _Exp1;
            half _Exp2;
            half _Spec1;
            half _Spec2;
            half _Wrap;
            half _Occlusion;
            half _EdgeFade;
            half _Solid;
        CBUFFER_END
        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            Cull Off
            ZWrite On
            AlphaToMask On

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

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float4 tangentOS  : TANGENT;
                float2 uv         : TEXCOORD0;
                float2 uv1        : TEXCOORD1;      // x: closeness to the mesh border (0 if absent)
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                half3 normalWS    : TEXCOORD2;
                half3 strandWS    : TEXCOORD3;
                half fogFactor    : TEXCOORD4;
                half2 border      : TEXCOORD5;      // x: closeness to the border, y: hanging hair (no silhouette thinning)
                half2 card        : TEXCOORD6;      // x: 1 on strand cards, y: card layer depth 0 (inner) .. 1 (outer)
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings Vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                VertexPositionInputs p = GetVertexPositionInputs(v.positionOS.xyz);
                half3 n = TransformObjectToWorldNormal(v.normalOS);
                // Strand direction: away from the crown (object space), or down the surface.
                float3 d = v.positionOS.xyz - _Crown.xyz;
                float3 tOS = d - v.normalOS * dot(d, v.normalOS);
                half3 tRadial = TransformObjectToWorldDir(tOS + float3(0, -1e-4, 0));
                half3 down = half3(0, -1, 0);
                half3 tDown = down - n * dot(down, n);
                o.strandWS = normalize(lerp(tDown, tRadial, saturate(_Crown.w)) + half3(0, -1e-3, 0));
                // Round 7: w = 2 - the (skinned) shell carries its strand direction in its tangents.
                if (_Crown.w > 1.5 && dot(v.tangentOS.xyz, v.tangentOS.xyz) > 1e-6)
                    o.strandWS = normalize(TransformObjectToWorldDir(v.tangentOS.xyz));
                // Cards: the strand runs along the card's v (the bitangent of the UV frame).
                half isCard = v.uv.x >= 15.5 ? 1.0h : 0.0h;
                o.card = half2(isCard, saturate((floor(v.uv.x) - 16.0) * 0.5));
                if (isCard > 0.5h && dot(v.tangentOS.xyz, v.tangentOS.xyz) > 1e-6)
                {
                    float3 bt = cross(v.normalOS, v.tangentOS.xyz) * (v.tangentOS.w >= 0 ? 1.0 : -1.0);
                    o.strandWS = normalize(TransformObjectToWorldDir(bt));
                }
                o.positionCS = p.positionCS;
                o.positionWS = p.positionWS;
                o.normalWS = n;
                o.uv = TRANSFORM_TEX(v.uv, _BaseMap);
                o.fogFactor = ComputeFogFactor(p.positionCS.z);
                o.border = isCard > 0.5h ? half2(0, 0) : saturate(v.uv1.xy);     // cards: no border thinning
                return o;
            }

            half StrandSpec(half3 T, half3 H, half e)
            {
                half th = dot(T, H);
                half s = sqrt(max(1.0h - th * th, 0.0h));
                return smoothstep(-1.0h, 0.0h, th) * pow(s, e);
            }

            half3 HairLight(Light light, half3 N, half3 T1, half3 T2, half3 V, half3 albedo, half sparkle)
            {
                half3 L = light.direction;
                half ndl = dot(N, L);
                half diff = saturate((ndl + _Wrap) / (1.0h + _Wrap));
                half3 H = SafeNormalize(L + V);
                half spec1 = StrandSpec(T1, H, _Exp1) * _Spec1;
                half spec2 = StrandSpec(T2, H, _Exp2) * _Spec2 * sparkle;
                half vis = saturate(ndl * 0.5h + 0.6h);
                half3 c = albedo * diff + (spec1.xxx + spec2 * albedo * 2.0h) * vis;
                return c * light.color * light.distanceAttenuation * light.shadowAttenuation;
            }

            half4 Frag(Varyings i, FRONT_FACE_TYPE face : FRONT_FACE_SEMANTIC) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                half4 tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv);
                // Depth-aware coverage for cards: mip-level alpha rescale (keeps strand density
                // with distance) and inner layers denser than the outer wisps.
                if (i.card.x > 0.5h)
                {
                    float2 dx = ddx(i.uv * 256.0), dy = ddy(i.uv * 256.0);
                    half mip = (half)max(0.0, 0.5 * log2(max(dot(dx, dx), dot(dy, dy))));
                    tex.a = saturate(tex.a * (1.0h + mip * 0.35h) * lerp(1.25h, 0.9h, i.card.y));
                }
                // Border thinning: strands get sparser towards the hairline / beard edge.
                half borderK = saturate((1.0h - i.border.x) * 1.8h - 0.25h + (tex.r - 0.5h) * 0.9h + (tex.b - 0.5h) * 0.5h);
                half edgeFade = _EdgeFade * (1.0h - i.border.y);
                // hanging hair is a dense mass away from its edges (strands show in the colour)
                half core = i.border.y * saturate(1.0h - i.border.x * 1.4h) * 0.9h;
                // round 6: a shell under close-up cards is solid away from the hairline (the strand UVs converge at
                // the crown, the mip-averaged alpha faded there and the scalp showed through as a bare patch)
                core = max(core, _Solid * saturate(1.0h - i.border.x * 1.6h));
                {
                    half nvC = saturate(abs(dot(normalize(i.normalWS), GetWorldSpaceNormalizeViewDir(i.positionWS))));
                    half edgeC = saturate(nvC * 3.0h - 0.15h + (tex.r - 0.5h) * 0.8h);
                    clip(max(tex.a * borderK * lerp(1.0h, edgeC, edgeFade), core) - max(_Cutoff, 0.2h * edgeFade) * 0.5h);
                }
                half3 N = normalize(i.normalWS);
                N = IS_FRONT_VFACE(face, true, false) ? N : -N;
                half3 V = GetWorldSpaceNormalizeViewDir(i.positionWS);
                half3 T = normalize(i.strandWS);
                // Root -> tip colour, strand tone variation, darker near the roots (self-shadow).
                half3 albedo = lerp(_RootColor.rgb, _TipColor.rgb, tex.g);
                albedo *= (0.65h + 0.7h * tex.r);
                half occl = lerp(1.0h - _Occlusion, 1.0h, tex.g);
                // Cards: deeper layers sit in the shadow of the outer ones.
                occl *= lerp(1.0h, lerp(0.62h, 1.0h, i.card.y), i.card.x);
                half shiftN = tex.b - 0.5h;
                half3 T1 = normalize(T + N * (_Shift1 + shiftN * 0.25h));
                half3 T2 = normalize(T + N * (_Shift2 + shiftN * 0.35h));
                half sparkle = 0.4h + 1.2h * tex.b * tex.r;

                InputData inputData = NG_InputData(i.positionWS, N, V, i.positionCS);
                Light mainLight = GetMainLight(inputData.shadowCoord, i.positionWS, inputData.shadowMask);
                half3 col = HairLight(mainLight, N, T1, T2, V, albedo, sparkle);

                #if defined(_ADDITIONAL_LIGHTS)
                uint lightCount = GetAdditionalLightsCount();
                #if USE_CLUSTER_LIGHT_LOOP
                [loop] for (uint li = 0; li < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS); li++)
                {
                    Light dl = GetAdditionalLight(li, i.positionWS, inputData.shadowMask);
                    col += HairLight(dl, N, T1, T2, V, albedo, sparkle);
                }
                #endif
                LIGHT_LOOP_BEGIN(lightCount)
                    Light light = GetAdditionalLight(lightIndex, i.positionWS, inputData.shadowMask);
                    col += HairLight(light, N, T1, T2, V, albedo, sparkle);
                LIGHT_LOOP_END
                #endif
                #if defined(_ADDITIONAL_LIGHTS_VERTEX)
                col += VertexLighting(i.positionWS, N) * albedo;
                #endif

                half3 sh = SampleSH(N);
                col += sh * albedo;
                // A faint sky sheen along the strands.
                col += sh * StrandSpec(T1, normalize(V + half3(0, 1, 0)), _Exp1 * 0.5h) * _Spec1 * 0.5h;
                col += pow(1.0h - saturate(abs(dot(N, V))), 3.0h) * _NGRim.rgb * (albedo + 0.1h) * 0.8h;
                col *= occl;
                col = MixFog(col, i.fogFactor);
                // Sharpen the alpha edge so alpha-to-coverage gives soft, not blurry, strands.
                // Shells: thin out towards the silhouette so the outline breaks into strands.
                half nvE = saturate(abs(dot(normalize(i.normalWS), V)));
                half edge = saturate(nvE * 3.0h - 0.15h + (tex.r - 0.5h) * 0.8h);
                half alphaV = max(tex.a * borderK * lerp(1.0h, edge, edgeFade), core);
                half a = saturate((alphaV - _Cutoff) / max(fwidth(alphaV), 1e-4h) + 0.5h);
                return half4(col, a);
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
            Cull Off

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex ShadowVert
            #pragma fragment ShadowFrag
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            struct A { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct VOut { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };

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
                o.uv = TRANSFORM_TEX(v.uv, _BaseMap);
                return o;
            }

            half4 ShadowFrag(VOut i) : SV_Target
            {
                clip(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).a - _Cutoff);
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ZWrite On
            ColorMask R
            Cull Off

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex DepthVert
            #pragma fragment DepthFrag
            #pragma multi_compile_instancing

            struct A { float4 positionOS : POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct VOut { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };

            VOut DepthVert(A v)
            {
                VOut o;
                UNITY_SETUP_INSTANCE_ID(v);
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.uv = TRANSFORM_TEX(v.uv, _BaseMap);
                return o;
            }

            half DepthFrag(VOut i) : SV_Target
            {
                clip(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).a - _Cutoff);
                return i.positionCS.z;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormals" }
            ZWrite On
            Cull Off

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex DNVert
            #pragma fragment DNFrag
            #pragma multi_compile_instancing

            struct A { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct VOut { float4 positionCS : SV_POSITION; half3 normalWS : TEXCOORD0; float2 uv : TEXCOORD1; };

            VOut DNVert(A v)
            {
                VOut o;
                UNITY_SETUP_INSTANCE_ID(v);
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.uv = TRANSFORM_TEX(v.uv, _BaseMap);
                return o;
            }

            half4 DNFrag(VOut i) : SV_Target
            {
                clip(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).a - _Cutoff);
                return half4(NormalizeNormalPerPixel(i.normalWS), 0);
            }
            ENDHLSL
        }
    }
    FallBack "Universal Render Pipeline/Lit"
}
