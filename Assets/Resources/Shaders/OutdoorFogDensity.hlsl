#ifndef BAR_PROMENADE_OUTDOOR_FOG_DENSITY_INCLUDED
#define BAR_PROMENADE_OUTDOOR_FOG_DENSITY_INCLUDED

TEXTURE3D(_OutdoorFogDensityNoise);
SAMPLER(sampler_OutdoorFogDensityNoise);
float4 _OutdoorFogFlow;
int _OutdoorVolumeActive;

float SampleOutdoorFogDensity(float3 noisePosition)
{
    float bank = SAMPLE_TEXTURE3D_LOD(_OutdoorFogDensityNoise, sampler_OutdoorFogDensityNoise, noisePosition, 0).r;
    float3 curl = noisePosition.zxy * 1.93 + bank * float3(.23, .51, .16);
    float fold = SAMPLE_TEXTURE3D_LOD(_OutdoorFogDensityNoise, sampler_OutdoorFogDensityNoise, curl, 0).r;
    return smoothstep(.25, .75, bank * .72 + fold * .28);
}

float OutdoorFogDensity(float3 world)
{
    float3 noisePosition = world * _OutdoorFogFlow.z * float3(1, 1.55, 1);
    noisePosition.xz -= _OutdoorFogFlow.xy;
    return SampleOutdoorFogDensity(noisePosition);
}

#endif
