#ifndef CITY_FACADE_FINISH_INCLUDED
#define CITY_FACADE_FINISH_INCLUDED
float _CityGroundWetness;
float4 _CounterRings[4];

float FacadeVariation(float2 cell)
{
    float3 q = frac(float3(cell.xyx) * float3(.1031,.1030,.0973));
    q += dot(q, q.yzx + 33.33);
    return frac((q.x + q.y) * q.z);
}

void ApplyCityFinish(float3 world, half3 normal, inout SurfaceData surface)
{
    half water = saturate(_CityGroundWetness);
    [branch] if (_CityWindGeometry > .5 && (_CityWindGeometry < 1.5 || _CityWindGeometry > 2.5))
    {
        // The outside of the crown catches rain. Down-facing leaves retain
        // their matte underside, even when the path below is saturated.
        half film = water * smoothstep(-.24h, .82h, normal.y);
        surface.albedo *= 1 - .09h * film;
        surface.smoothness = lerp(surface.smoothness, .48h, film * .64h);
    }

    float kind = abs(_FacadeFinish.w);
    [branch] if (kind > 9)
    {
        if (normal.y < .86h) return;
        float coverage = 0;
        float aaRing = clamp(length(fwidth(world.xz)), .0005, .012);
        [unroll] for (int i = 0; i < 4; i++)
        {
            float4 stamp = _CounterRings[i];
            float2 d = world.xz - stamp.xy;
            float band = abs(length(d) - stamp.z);
            float ring = 1 - smoothstep(.0012, .0038 + aaRing, band);
            coverage = max(coverage, ring * stamp.w * saturate(.004 / aaRing));
        }
        surface.albedo *= 1 - coverage * .29;
        surface.smoothness = lerp(surface.smoothness, .88, coverage);
        return;
    }
    [branch] if (kind < .5 || distance(world, GetCameraPositionWS()) > 56) return;
    float3 p = TransformWorldToObject(world);
    float3 n = TransformWorldToObjectDir(normal);
    bool wide = abs(n.z) > abs(n.x);
    float x = wide ? p.x : p.z;
    float2 uv = float2(x, p.y);
    float aa = clamp(max(fwidth(x), fwidth(p.y)), .006, .3);
    float fade = 1 - smoothstep(25., 56., distance(world, GetCameraPositionWS()));
    bool works = _FacadeFinish.w < 0;
    float2 seed = floor(_FacadeFinish.yz * 251.);
    float2 size = works ? float2(1.16, 3.65) : float2(2.34, 2.8);
    float2 grid = (uv + float2(_FacadeFinish.x, 0)) / size;
    float age = FacadeVariation(floor(grid) + seed);
    float2 local = (frac(grid) - .5) * size;
    float drain = abs(abs(x) - (_FacadeFinish.x - (works ? .14 : .18)));
    half streak = wide ? 1 - smoothstep(.036, .16 + aa, drain) : 0;
    half soil = 1 - smoothstep(.04, .64 + age * .21, p.y);
    half tone = 1;
    if (kind < 1.5)
    {
        float2 d = abs(local - (age-.5)*.46) - float2(.57,.34);
        half repair = smoothstep(.71,.86,age) * (1 - smoothstep(-aa,aa,max(d.x,d.y)));
        tone += .12 * repair - (.13 + .09 * water) * streak - .17 * soil;
        if (works)
        {
            float seam = size.x * .5 - abs(local.x);
            half lap = (1 - smoothstep(.007, .024 + aa, seam)) * saturate(.025 / aa);
            half rust = lap * (1 - smoothstep(.03,.31,frac(p.y * 1.26))) * age;
            tone += (age - .5) * .18 - .19 * lap;
            surface.albedo *= lerp(half3(1,1,1), half3(.94,.73,.55), rust * fade);
            surface.smoothness = saturate(surface.smoothness + fade * (.08 * age - .12 * rust));
        }
        else
        {
            float course = abs(frac((p.y - .12) / 2.8 + .5) - .5) * 2.8;
            tone -= .095 * (1 - smoothstep(.045, .14 + aa, course));
        }
    }
    else if (kind < 2.5) tone -= .21 * soil + .14 * streak;
    else if (kind < 3.5) tone += .32 * (_FacadeFinish.z - .36) + .12 * (age - .5);
    else if (kind < 4.5)
    {
        half oxide = (soil + .29 * streak) * (.36 + .46 * age);
        tone += .12 * saturate(normal.y) - .24 * oxide;
        surface.smoothness = saturate(surface.smoothness + fade * (.08 * water - .18 * oxide));
    }
    else tone += .09 * normal.y - .09 * streak;
    surface.albedo *= lerp(1, tone, fade);
}
#endif
