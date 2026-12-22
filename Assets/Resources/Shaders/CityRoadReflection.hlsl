#ifndef BAR_CITY_ROAD_REFLECTION_INCLUDED
#define BAR_CITY_ROAD_REFLECTION_INCLUDED
#include "ProjectScreenSpaceReflection.hlsl"

TEXTURE2D(_CityRoadHistory);
float4x4 _CityRoadProjection;
float4 _CityRoadTrace; // strength, ray metres, history texel size
static half4 cityRoadReflection = 0;

// These homogeneous coordinates interpolate linearly in world metres.
// Divide by w only at the sample. The same w is the previous eye depth.
float CityRoadEyeDepth(float3 ray)
{
    float2 uv = ray.xy / ray.z;
    return SAMPLE_TEXTURE2D_LOD(_CityRoadHistory, sampler_PointClamp, uv, 0).a;
}

float3 CityRoadHitColour(float2 uv, float depth)
{
    float2 texel = _CityRoadTrace.zw;
    float2 pixel = uv / texel - .5;
    float2 first = (floor(pixel) + .5) * texel;
    float2 f = frac(pixel);
    float4 result = 0;
    [unroll] for (int y = 0; y < 2; y++)
    [unroll] for (int x = 0; x < 2; x++)
    {
        float2 tap = first + float2(x, y) * texel;
        float4 value = SAMPLE_TEXTURE2D_LOD(_CityRoadHistory, sampler_PointClamp, tap, 0);
        float weight = (x ? f.x : 1 - f.x) * (y ? f.y : 1 - f.y);
        weight *= value.a > 0 ? 1 - smoothstep(.08, .325, abs(value.a - depth)) : 0;
        result += float4(value.rgb, 1) * weight;
    }
    return result.rgb / max(result.a, .0001);
}

half4 CityRoadTrace(float3 world, float3 normal, float3 view, float2 uv, half smoothness)
{
#if defined(_SCREENSPACEREFLECTIONS_OFF) || defined(_ENVIRONMENTREFLECTIONS_OFF)
    return 0;
#else
    half mask = saturate(projectScreenSpaceReceiver * _SceneScreenSpaceReflectionReady);
    [branch] if (mask <= .0001h || smoothness <= .2h) return 0;
    // Native path for platforms without a filterable HDR history.
    [branch] if (_CityRoadTrace.x <= 0) return GetScreenSpaceReflection(uv, world, 1 - smoothness);
    float3 origin = mul(_CityRoadProjection, float4(world, 1)).xyw;
    if (origin.z <= .05 || any(origin.xy <= 0) || any(origin.xy >= origin.z)) return 0;
    // Reject newly revealed road under a passing vehicle or around a corner.
    float visible = CityRoadEyeDepth(origin);
    if (visible <= 0 || abs(visible - origin.z) > max(.16, origin.z * .035)) return 0;

    float3 direction = reflect(-view, normal);
    float rise = dot(direction, normal);
    if (rise <= 0) return 0;
    origin += mul(_CityRoadProjection, float4(normal * .035, 0)).xyw;
    float3 delta = mul(_CityRoadProjection, float4(direction, 0)).xyw;
    float limit = _CityRoadTrace.y;
    float nearT = 0;
    [loop] for (int stepIndex = 1; stepIndex <= 24; stepIndex++)
    {
        // Densest near the contact. No samples can reach beyond the ray limit.
        float f = stepIndex / 24.0;
        float t = .08 + (limit - .08) * f * f;
        float3 ray = origin + t * delta;
        if (ray.z <= .05 || any(ray.xy <= 0) || any(ray.xy >= ray.z)) break;
        float surface = CityRoadEyeDepth(ray);
        if (surface > 0 && ray.z >= surface)
        {
            [unroll] for (int refine = 0; refine < 4; refine++)
            {
                float mid = (nearT + t) * .5;
                float3 candidate = origin + mid * delta;
                float d = CityRoadEyeDepth(candidate);
                if (d > 0 && candidate.z >= d)
                {
                    t = mid;
                    ray = candidate;
                    surface = d;
                }
                else nearT = mid;
            }
            // A foreground discontinuity or the receiving plane itself must
            // not feed the last frame's road back into its own reflection.
            if (ray.z - surface > .325 || t * rise < .04) break;
            float2 hit = ray.xy / ray.z;
            float2 edge = min(hit, 1 - hit);
            float2 viewer = min(uv, 1 - uv);
            float confidence = mask * smoothstep(.2, .45, smoothness) *
                smoothstep(.002, .045, min(viewer.x, viewer.y)) *
                smoothstep(0, .2, min(edge.x, edge.y)) *
                saturate((limit - t) * .5);
            // The native sampler unpremultiplies radiance. Only confidence
            // carries the requested strength into URP's environment blend.
            return half4(CityRoadHitColour(hit, surface), confidence * _CityRoadTrace.x);
        }
        nearT = t;
    }
    return 0;
#endif
}
#endif
