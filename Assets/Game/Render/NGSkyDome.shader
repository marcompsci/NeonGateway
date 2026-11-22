// Neon Getaway sky dome (round 5): drawn over the procedural skybox, behind everything (the dome is projected onto
// the far plane round the camera, depth-tested, no depth write). Two layers of scrolling cloud from one tileable
// noise texture projected on a curved cloud deck: lit on the sun side, warm at sunset, a silver lining round the sun,
// darker and denser with rain. At night, stars (hashed on the view direction, twinkling, hidden by cloud) and a moon
// with a soft halo. Lightning (_Flash) lights the clouds from within.
Shader "NeonGetaway/SkyDome"
{
    Properties
    {
        _Noise ("Cloud Noise", 2D) = "gray" {}
        _Cover ("Cloud Cover", Range(0, 1)) = 0.35
        _CloudLit ("Cloud Lit", Color) = (1, 1, 1, 1)
        _CloudShade ("Cloud Shade", Color) = (0.6, 0.65, 0.72, 1)
        _SunCol ("Sun Colour", Color) = (1, 0.95, 0.85, 1)
        _SunDir ("Sun Direction", Vector) = (0, 1, 0, 0)
        _MoonDir ("Moon Direction", Vector) = (0, 1, 0, 0)
        _Stars ("Stars", Range(0, 1)) = 0
        _Moon ("Moon", Range(0, 1)) = 0
        _Flash ("Lightning", Range(0, 4)) = 0
        _Speed ("Wind", Float) = 1
    }

    SubShader
    {
        Tags { "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-499" "IgnoreProjector"="True" }

        Pass
        {
            Name "SkyDome"
            Tags { "LightMode"="UniversalForward" }
            Cull Off
            ZWrite Off
            ZTest LEqual
            Blend One OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_Noise); SAMPLER(sampler_Noise);
            CBUFFER_START(UnityPerMaterial)
                float4 _Noise_ST;
                half _Cover;
                half4 _CloudLit;
                half4 _CloudShade;
                half4 _SunCol;
                float4 _SunDir;
                float4 _MoonDir;
                half _Stars;
                half _Moon;
                half _Flash;
                float _Speed;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 dir : TEXCOORD0; };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                float3 dir = normalize(v.positionOS.xyz);
                float3 ws = _WorldSpaceCameraPos + dir * 100.0;
                o.positionCS = TransformWorldToHClip(ws);
                // Onto the far plane (any far clip distance).
                #if UNITY_REVERSED_Z
                    o.positionCS.z = o.positionCS.w * 1e-6;
                #else
                    o.positionCS.z = o.positionCS.w * (1.0 - 1e-6);
                #endif
                o.dir = dir;
                return o;
            }

            float Hash31(float3 p)
            {
                p = frac(p * 0.1031);
                p += dot(p, p.yzx + 33.33);
                return frac((p.x + p.y) * p.z);
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float3 d = normalize(i.dir);
                float3 sun = normalize(_SunDir.xyz);
                float up = d.y;
                half horizon = saturate(up * 7.0);
                // Cloud deck: a curved plane, so clouds stretch toward the horizon.
                float2 uv = d.xz / (up + 0.18) * 0.22;
                float t = _Time.y * 0.004 * _Speed;
                half n1 = SAMPLE_TEXTURE2D(_Noise, sampler_Noise, uv + float2(t, t * 0.4)).r;
                half n2 = SAMPLE_TEXTURE2D(_Noise, sampler_Noise, uv * 2.7 + float2(-t * 1.7, t)).r;
                // The two layers average toward the middle: stretch back to the full range.
                half n = saturate((n1 * 0.68h + n2 * 0.32h - 0.5h) * 1.45h + 0.5h);
                half thr = 1.0h - _Cover;
                half cloud = smoothstep(thr - 0.06h, thr + 0.22h, n) * horizon;
                half thick = saturate((n - thr) * 3.0h);
                // Lighting: the sun side bright (and warm at sunset), thick middles darker, a lining near the sun.
                half toSun = saturate(dot(d, sun) * 0.5h + 0.5h);
                half sunUp = saturate(sun.y * 4.0h + 0.3h);
                half3 lit = lerp(_CloudShade.rgb, _CloudLit.rgb, saturate(toSun * 0.7h + 0.3h - thick * 0.45h));
                half lining = pow(saturate(dot(d, sun)), 12.0h) * (1.0h - thick) * sunUp;
                half3 cloudCol = lit + _SunCol.rgb * lining * 1.6h;
                // Lightning lights the cloud from inside, strongest in the thick parts.
                cloudCol += half3(0.75h, 0.8h, 1.0h) * _Flash * (0.35h + thick);

                // Night: stars and the moon (only where there's no cloud).
                half3 night = 0;
                if (_Stars > 0.01h)
                {
                    float3 g = d * 260.0;
                    float3 id = floor(g);
                    float h = Hash31(id);
                    half star = step(0.9965, h) * saturate(1.0 - length(frac(g) - 0.5) * 2.6);
                    half tw = 0.65h + 0.35h * sin(_Time.y * (2.0 + h * 5.0) + h * 40.0);
                    night += star * tw * _Stars * saturate(up * 4.0) * lerp(half3(0.8h, 0.85h, 1.0h), half3(1.0h, 0.9h, 0.75h), frac(h * 13.0)) * 1.6h;
                }
                if (_Moon > 0.01h)
                {
                    float3 m = normalize(_MoonDir.xyz);
                    float cm = dot(d, m);
                    half disc = smoothstep(0.99985, 0.99992, cm);
                    // A gibbous moon: the terminator offset toward the sun.
                    float3 side = normalize(sun - m * dot(sun, m) + 1e-4);
                    half shade = saturate(0.6 + dot(normalize(d - m * cm + 1e-5), side) * 0.9);
                    night += disc * half3(1.0h, 0.97h, 0.9h) * (0.25h + 0.85h * shade) * 2.2h * _Moon;
                    night += pow(saturate(cm), 900.0) * half3(0.45h, 0.5h, 0.6h) * 0.35h * _Moon;
                }
                half3 col = cloudCol * cloud + night * (1.0h - cloud);
                return half4(col, cloud);
            }
            ENDHLSL
        }
    }
}
