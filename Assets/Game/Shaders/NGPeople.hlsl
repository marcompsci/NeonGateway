// Shared lighting helpers for the people shaders (NGSkin, NGHair, NGEye). Mobile-cheap: no
// extra texture samples here, only maths. Each shader declares its own UnityPerMaterial CBUFFER
// before including this file.
#ifndef NG_PEOPLE_INCLUDED
#define NG_PEOPLE_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

// Rim colour set globally by Atmosphere (city glow at night, low sun at dusk).
half4 _NGRim;

// GGX normal distribution with a Smith-joint visibility approximation (the same family URP uses).
half NG_GGX(half nh, half nl, half nv, half roughness)
{
    half a = max(roughness * roughness, 0.002h);
    half a2 = a * a;
    float d = nh * nh * (a2 - 1.0) + 1.0;
    half D = a2 / max(PI * d * d, 1e-5);
    half V = 0.5h / max(nl * (nv * (1.0h - a) + a) + nv * (nl * (1.0h - a) + a), 1e-4h);
    return D * V;
}

half NG_Schlick(half f0, half vh)
{
    half x = 1.0h - vh;
    half x2 = x * x;
    return f0 + (1.0h - f0) * x2 * x2 * x;
}

// Minimal InputData so the URP light-loop macros (Forward and the clustered loop) work.
InputData NG_InputData(float3 positionWS, half3 normalWS, half3 viewWS, float4 positionCS)
{
    InputData d = (InputData)0;
    d.positionWS = positionWS;
    d.normalWS = normalWS;
    d.viewDirectionWS = viewWS;
    d.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(positionCS);
    #if defined(MAIN_LIGHT_CALCULATE_SHADOWS)
        d.shadowCoord = TransformWorldToShadowCoord(positionWS);
    #else
        d.shadowCoord = float4(0, 0, 0, 0);
    #endif
    d.shadowMask = half4(1, 1, 1, 1);
    return d;
}

#endif
