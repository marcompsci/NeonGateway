// Neon Getaway round 9: the Heartline reveal. An extra material slot on a person's renderers while Heartline is
// held: drawn after the world with the depth test off (so it shows through walls), additive, a Fresnel rim plus a
// faint fill in _RimColor (red for threats, white for people, blue for police), pulsing with _Pulse (the heartbeat).
// Unlit, one pass, no textures: cheap on the phone.
Shader "NeonGetaway/PulseRim"
{
    Properties
    {
        _RimColor ("Rim colour", Color) = (1, 0.15, 0.1, 1)
        _Strength ("Strength", Range(0, 2)) = 1
        _Pulse ("Pulse", Range(0, 1)) = 0
    }

    SubShader
    {
        Tags { "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "Queue"="Overlay" "IgnoreProjector"="True" }

        Pass
        {
            Name "PulseRim"
            Tags { "LightMode"="UniversalForward" }
            Cull Back
            ZWrite Off
            ZTest Always
            Blend One One

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _RimColor;
                half _Strength;
                half _Pulse;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; float3 viewWS : TEXCOORD1; };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                float3 pws = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(pws);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.viewWS = GetWorldSpaceViewDir(pws);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                half3 n = normalize(i.normalWS);
                half3 v = normalize(i.viewWS);
                half rim = 1.0h - saturate(abs(dot(n, v)));
                rim = rim * rim * rim;
                half fill = 0.06h + 0.05h * _Pulse;
                half a = (rim * (0.9h + 0.5h * _Pulse) + fill) * _Strength;
                return half4(_RimColor.rgb * a, 0);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
