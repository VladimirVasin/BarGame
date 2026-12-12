#ifndef BAR_PROMENADE_PARK_FOUNTAIN_INCLUDED
#define BAR_PROMENADE_PARK_FOUNTAIN_INCLUDED

// The FBX may keep both the unit conversion and the Y/Z turn on the parent.
// Its X axis stays horizontal. The water plane defines up for every part.
float3x3 FountainFrame()
{
    float3 right = TransformObjectToWorldDir(float3(1, 0, 0), false);
    right = normalize(float3(right.x, 0, right.z));
    return float3x3(right, float3(0, 1, 0), float3(-right.z, 0, right.x));
}

float3 FountainMetres(float3 p)
{
    return mul(FountainFrame(), TransformObjectToWorldDir(p, false));
}

float3 FountainVectorToWorld(float3 v)
{
    return mul(v, FountainFrame());
}

// Four shielded lenses sit on the cardinal axes of the bowl. Evaluate the nearest
// one in the fountain's own metre frame. No light list entries or spill onto paths.
float2 FountainAxis(float2 p)
{
    return abs(p.x) > abs(p.y) ? float2(sign(p.x), 0) : float2(0, sign(p.y));
}

float3 FountainLens(float2 axis)
{
    return float3(axis.x * 2.635, .677, axis.y * 2.635);
}

half3 FountainLight(half night)
{
    return half3(1, .705, .368) * smoothstep(.15h, .85h, night);
}

half FountainFalloff(float3 delta)
{
    float d = dot(delta, delta);
    return saturate(1.0 - d * .11) / (1.0 + 1.65 * d);
}

// Each impact perturbs the same normal that reflects the statue. No floating splash decals.
half3 FountainBasin(float3 p, half night, inout float3 normalWS)
{
    float2 axis = FountainAxis(p.xz);
    float2 delta = p.xz - axis * 1.94;
    float radius = length(delta);
    float crest = sin(34.0 * radius - _Time.y * 9.0 + .38 * sin(_Time.y * 6.0 + delta.x * 12.0));
    float envelope = saturate(1.0 - 1.38 * radius);
    float2 slope = delta / max(.025, radius) * (crest * envelope * .17);
    normalWS = normalize(normalWS + TransformObjectToWorldDir(float3(slope.x, 0, slope.y), false));

    float3 toLamp = FountainLens(axis) - p;
    half light = FountainFalloff(toLamp);
    half ripple = envelope * (.5 + .5 * crest);
    half sparkle = saturate(5.0 * dot(normalWS.xz, normalWS.xz));
    return half3(.028, .046, .047) * (ripple + saturate(1.0 - radius * 7.0)) +
        FountainLight(night) * light * (.19 + .18 * sparkle + .14 * ripple);
}
#endif
