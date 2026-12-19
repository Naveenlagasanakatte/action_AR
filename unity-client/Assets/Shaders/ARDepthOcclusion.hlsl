#ifndef LIGHTWARS_AR_DEPTH_OCCLUSION_INCLUDED
#define LIGHTWARS_AR_DEPTH_OCCLUSION_INCLUDED

TEXTURE2D(_LightWarsEnvDepthTex);
SAMPLER(sampler_LightWarsEnvDepthTex);
float _LightWarsUseEnvDepth;
float _LightWarsDepthDebug;
float _LightWarsGrainIntensity;

inline float LightWarsSampleRealDepth(float2 screenUV)
{
    return SAMPLE_TEXTURE2D(_LightWarsEnvDepthTex, sampler_LightWarsEnvDepthTex, screenUV).r;
}

// Returns 1.0 when visible, 0.0 when occluded, with soft edge across [realDepth-0.02 .. realDepth+0.04].
inline float LightWarsGetOcclusionVisibility(float2 screenUV, float virtualEyeDepthMeters)
{
    if (_LightWarsUseEnvDepth < 0.5) return 1.0;
    float realDepth = LightWarsSampleRealDepth(screenUV);
    if (realDepth <= 0.01) return 1.0;
    return 1.0 - smoothstep(realDepth - 0.02, realDepth + 0.04, virtualEyeDepthMeters);
}

inline void LightWarsApplyAROcclusionClip(float2 screenUV, float virtualEyeDepthMeters)
{
    if (_LightWarsUseEnvDepth < 0.5) return;
    float realDepth = LightWarsSampleRealDepth(screenUV);
    if (realDepth > 0.01 && virtualEyeDepthMeters > (realDepth + 0.03))
    {
        clip(-1);
    }
}

inline half3 LightWarsApplyCameraGrain(half3 color, float2 screenUV, float timeSec)
{
    if (_LightWarsGrainIntensity <= 0.0001) return color;
    float noise = frac(sin(dot(screenUV * 480.0 + timeSec * 13.7, float2(12.9898, 78.233))) * 43758.5453);
    return color + (noise - 0.5) * _LightWarsGrainIntensity;
}

#endif
