#ifndef BAR_PROMENADE_GROUND_LAYERS_INCLUDED
#define BAR_PROMENADE_GROUND_LAYERS_INCLUDED

// Linear companion maps: R smoothness multiplier, G shallow relief,
// B cavity tendency; junction atlas A holds the authored footprint.
// These are measured from each existing albedo family.
TEXTURE2D(_GroundResponse); SAMPLER(sampler_GroundResponse);
TEXTURE2D(_PortGroundWear);
TEXTURE2D(_GroundSubstrateMap); SAMPLER(sampler_GroundSubstrateMap);
TEXTURE2D(_GroundSubstrateResponse); SAMPLER(sampler_GroundSubstrateResponse);
TEXTURE2D(_GroundAsphaltMap); SAMPLER(sampler_GroundAsphaltMap);
TEXTURE2D(_GroundAsphaltResponse); SAMPLER(sampler_GroundAsphaltResponse);
TEXTURE2D(_GroundJunctionAtlas); SAMPLER(sampler_GroundJunctionAtlas);
TEXTURE2D(_GroundJunctionResponse); SAMPLER(sampler_GroundJunctionResponse);
TEXTURE2D(_GroundTalusMap); SAMPLER(sampler_GroundTalusMap);
TEXTURE2D(_GroundTalusResponse); SAMPLER(sampler_GroundTalusResponse);
// Junction bounds come from the snow renderer's property block; weather and preview are scene globals.
float4 _GroundJunctionBounds[4];
float _CityGroundWetness;
float _CityJointPreviewOff;

float GroundClampedV(float v, float footprint)
{
    float inset = clamp(footprint * .75, .5 / 256.0, .45);
    return clamp(v, inset, 1 - inset);
}

float2 GroundMaterialUv(float2 uv)
{
    // The old east strip is periodic along the seam, not across it.
    if (_GroundClampV > .5) uv.y = GroundClampedV(uv.y, fwidth(uv.y));
    return uv;
}

half GroundScreenSpaceReceiver()
{
    // Registered City roads carry their real road frame; painted markings,
    // park paths, snow, indoor floors and other wet grounds remain separate.
    return _GroundKind < .5h && _GroundRoadCoordinates > .5h
        ? saturate(_GroundWetness) : 0;
}

float GroundHash(float2 p)
{
    float3 q = frac(float3(p.xyx) * 0.1031);
    q += dot(q, q.yzx + 33.33);
    return frac((q.x + q.y) * q.z);
}

float GroundNoise(float2 p)
{
    float2 cell = floor(p), f = frac(p);
    f = f * f * (3.0 - 2.0 * f);
    return lerp(lerp(GroundHash(cell), GroundHash(cell + float2(1, 0)), f.x),
        lerp(GroundHash(cell + float2(0, 1)), GroundHash(cell + 1), f.x), f.y);
}

// Coverage of a strip in metres, integrated across the pixel. At a grazing
// angle a millimetre joint loses coverage instead of growing to a black line.
float PavingJoint(float distance, float radius, float pixelRadius)
{
    return max(0.0, min(radius, distance + pixelRadius) -
        max(-radius, distance - pixelRadius)) / (2.0 * pixelRadius);
}

// Two neighbouring pours meet at one cutting line. Each strip has its own
// spacing and phase, so the transverse joints stop at the longitudinal one.
float2 PavingCourse(float along, float strip, float seed, float pixelRadius)
{
    float row = GroundHash(float2(strip, seed));
    float span = lerp(11.0, 21.0, row);
    float station = along + row * 37.0;
    float cell = floor(station / span);
    float lot = GroundHash(float2(cell, strip + seed + 3.7));
    float previous = GroundHash(float2(cell - 1.0, strip + seed + 3.7));
    float cut = station - (cell + lerp(.22, .78, lot)) * span;
    float finish = lerp(previous, lot, smoothstep(-pixelRadius, pixelRadius, cut));
    return float2(finish, PavingJoint(cut, .018 + .022 * row, pixelRadius));
}

float2 PavingGrainUv(float2 metres)
{
    return float2(.8 * metres.x - .6 * metres.y, .6 * metres.x + .8 * metres.y);
}

void ApplyCityPaving(float2 uv, float2 uvDx, float2 uvDy, float4 road, float footprint,
    half wetness, inout SurfaceData surface, inout half relief)
{
    float2 metres = uv * _GroundPavingMetres;
    bool hasFrame = _GroundRoadCoordinates > .5 && road.z > .1;
    float2 paving = hasFrame ? road.xy : metres;
    float seed = hasFrame ? floor(road.w * 251.0) : 31.0;
    // A strip follows the paver. The two sides use this exact same wandering
    // boundary. Open aprons use the authored metre UVs, including at Home.
    float ragged = GroundNoise(metres * 5.3) - .5;
    float width = hasFrame ? clamp(road.z, 2.6, 3.7) : 3.4;
    float across = paving.x + .38 + .24 * (GroundNoise(float2(paving.y * .23, seed)) - .5) + .055 * ragged;
    float boundary = floor(across / width + .5);
    float lateral = across - boundary * width;
    float aa = clamp(footprint * .5, .008, .65);
    float along = paving.y + .075 * paving.x + .12 * ragged;
    float strip = lateral < 0 ? boundary - 1.0 : boundary;
    float2 course = PavingCourse(along, strip, seed, aa);
    if (abs(lateral) < aa)
    {
        float other = lateral < 0 ? boundary : boundary - 1.0;
        course = lerp(PavingCourse(along, other, seed, aa), course, .5 + .5 * abs(lateral) / aa);
    }
    half binder = max(course.y, PavingJoint(lateral, .026 + .017 * ragged, aa));
    half mixAge = course.x;
    half visible = 1.0h - smoothstep(.24h, 1.1h, footprint);
    surface.albedo *= lerp(1.0h, lerp(.77h, 1.22h, mixAge) * (1.0h - .35h * binder), visible);
    surface.smoothness *= lerp(1.0h, lerp(1.22h, .79h, mixAge), visible);
    surface.smoothness += (.045h + .11h * wetness) * binder * visible;
    relief -= .0010h * binder * visible;

    // Reuse the isotropic aggregate at close range. Its G channel describes
    // material height: exposed grains lighten the older mix, tar fills lows.
    half detail = 1.0h - smoothstep(.018h, .065h, footprint);
    [branch] if (detail > 0.0h)
    {
        half aggregate = SAMPLE_TEXTURE2D_GRAD(_GroundResponse, sampler_GroundResponse,
            PavingGrainUv(metres), PavingGrainUv(uvDx * _GroundPavingMetres),
            PavingGrainUv(uvDy * _GroundPavingMetres)).g - .5h;
        half exposed = detail * (1.0h - binder) * lerp(.5h, 1.4h, mixAge);
        surface.albedo *= 1.0h + aggregate * 1.45h * exposed;
        surface.smoothness -= aggregate * .21h * exposed;
        relief += aggregate * .0015h * exposed;
    }
    surface.smoothness = saturate(surface.smoothness);
}

void ApplyCitySidewalk(float2 metres, float4 edges, float footprint, half wetness,
    inout SurfaceData surface, inout half relief)
{
    // Cast concrete flags in half bond. The metric field continues across
    // mesh boundaries; the surveyed curb trims the last flag at the street.
    float aa = clamp(footprint * .5, .001, .18);
    float row = floor(metres.y / .50);
    float2 cell = float2(metres.x / .75 + .5 * fmod(abs(row), 2.0), metres.y / .50);
    float2 jointDistance = (.5 - abs(frac(cell) - .5)) * float2(.75, .50);
    float seam = PavingJoint(min(jointDistance.x, jointDistance.y), .005, aa);
    float cast = GroundHash(floor(cell));
    float corner = max(jointDistance.x, jointDistance.y);
    float spall = saturate((cast - .61) * 5) * (1 - smoothstep(.014, .038 + aa, corner))
        * (1 - smoothstep(.01, .05, footprint));
    seam = max(seam, spall * .75);
    float tone = lerp(.87, 1.12, cast);
    float polish = lerp(.88, 1.12, cast);
    if (edges.z < -.5)
    {
        float second = -1.0 - edges.z;
        float distanceToStreet = min(edges.x, second);
        float along = edges.x < second ? edges.y : edges.w;
        float curb = 1.0 - smoothstep(.16-aa, .16+aa, distanceToStreet);
        float end = (.5 - abs(frac(along) - .5));
        float mortar = PavingJoint(end, .007, aa);
        seam = max(lerp(seam, mortar, curb), PavingJoint(distanceToStreet - .16, .006, aa));
        tone = lerp(tone, lerp(1.10, 1.28, GroundHash(float2(floor(along), 4))), curb);
        polish = lerp(polish, 1.25, curb);
    }
    half visible = 1.0h - smoothstep(.05h, .30h, footprint);
    surface.albedo *= lerp(1.0h, tone * (1.0h - .40h * seam), visible);
    surface.smoothness *= lerp(1.0h, polish * (1.0h - .32h * seam), visible);
    surface.smoothness += .035h * wetness * seam * visible;
    relief -= .0015h * seam * visible;
}

void ApplyWaterworksStone(float2 position, float footprint, half wetness,
    inout SurfaceData surface, inout half relief)
{
    float2 relative = position - _GroundCourtStoneFrame.xy;
    float2 forward = _GroundCourtStoneFrame.zw;
    float2 metres = float2(dot(relative, float2(forward.y, -forward.x)), dot(relative, forward));
    // A boundary is shared by the stones on either side. Offset alternating
    // courses and vary each cut slightly without moving the neighbouring bed.
    float bed = floor(metres.y / .32 + .5);
    float toBed = metres.y - .32 * bed - .045 * (GroundHash(float2(bed, 7)) - .5);
    float row = bed - (toBed < 0 ? 1.0 : 0.0);
    float along = metres.x + .27 * (2.0 * frac(.5 * row));
    float cut = floor(along / .54 + .5);
    float toCut = along - .54 * cut - .15 * (GroundHash(float2(cut, row)) - .5);
    float face = GroundHash(float2(cut - (toCut < 0 ? 1.0 : 0.0), row + 31));
    float distance = min(abs(toBed), abs(toCut));
    float aa = clamp(footprint * .5, .001, .12);
    half joint = PavingJoint(distance, .007, aa);
    half lip = 1.0h - smoothstep(.006 - aa, .019 + aa, distance);
    half visible = 1.0h - smoothstep(.06h, .26h, footprint);
    // Wear is concentrated where a person can stand at the spout.
    half wear = (1.0h - smoothstep(.25, 1.15, length(metres * float2(.91, 1.6)))) * (1.0h - lip);
    half3 tone = lerp(half3(.77h,.81h,.84h), half3(1.23h,1.19h,1.14h), face);
    surface.albedo *= lerp(1.0h, tone * (1.0h - .48h * joint) * (1.0h + .11h * wear), visible);
    surface.smoothness = saturate(surface.smoothness + visible *
        ((.055h + .08h * wetness) * wear - .08h * joint));
    relief -= visible * (.003h * lip + .001h * joint);
}

void ApplyGroundAsphalt(float2 plane, half upward, float4 road, float roadFootprint,
    inout half3 albedo, inout half smoothness)
{
    if (_GroundRoadCoordinates > 0.5 && road.z > 0.1)
    {
        float side = abs(road.x) / max(0.1, road.z);
        float grit = smoothstep(0.72, 1.0,
            side + (GroundNoise(plane * 2.1) - 0.5) * 0.11);
        float track = abs(abs(abs(road.x) - road.z * .5) - .74);
        float wheels = (1.0 - smoothstep(.074, .245 + roadFootprint, track))
            * (1.0 - smoothstep(.10, .42, roadFootprint));
        smoothness += wheels * (.024h + .069h * saturate(_GroundWetness));
        float span = 14.0;
        float block = floor((road.y + road.w * span) / span);
        float selector = GroundHash(float2(block, floor(road.w * 83.0)));
        float centre = (selector - 0.5) * road.z * 1.35;
        float2 delta = float2(road.x - centre,
            frac((road.y + road.w * span) / span) * span - 6.5);
        float2 halfSize = float2(0.45 + selector * 0.7, 0.8 + selector * 1.2);
        float edge = max(abs(delta.x) - halfSize.x, abs(delta.y) - halfSize.y);
        edge += (GroundNoise(plane * 6.0) - 0.5) * 0.06;
        float aa = max(roadFootprint, 0.018);
        float patch = (1.0 - smoothstep(-aa, aa, edge)) * step(0.30, selector);
        float seam = (1.0 - smoothstep(0.025, 0.055 + aa, abs(edge))) * step(0.30, selector);
        albedo *= (1.0 - patch * 0.23 - seam * 0.13 + wheels * 0.035);
        // Same neutral aggregate, locally denser along the true kerb.
        albedo = lerp(albedo, albedo * 1.16, grit * upward);
        smoothness *= lerp(1.0, 0.35, grit);
        smoothness = lerp(smoothness, min(0.56h, smoothness * 1.12h), patch);
    }
    smoothness = min(smoothness, 0.55h);
}

void ApplyGroundLayers(float2 uv, float3 world, half3 normal,
    float4 road, half4 vertexData, half talusInfluence, inout SurfaceData surface, out half relief)
{
    half3 response = SAMPLE_TEXTURE2D(_GroundResponse, sampler_GroundResponse, uv).rgb;
    half upward = saturate(normal.y * 4.0);
    float2 plane = abs(normal.y) > 0.5 ? world.xz :
        (abs(normal.x) > abs(normal.z) ? world.zy : world.xy);
    float2 groundDx = ddx(world.xz), groundDy = ddy(world.xz);
    float2 uvDx = ddx(uv), uvDy = ddy(uv);
    float roadFootprint = length(fwidth(road.xy)) + length(fwidth(plane)) * 0.36;
    half broad = GroundNoise(plane * 0.19);
    half wetness = saturate(max(_GroundWetness, _CityGroundWetness * _GroundCityClimate));
    half damp = smoothstep(0.30h, 0.75h, broad) * wetness;
    // Compact wet sand shares its albedo and finish with the beach. Beyond
    // the seam, large irregular wind/salt patches take over the repeated
    // source texture at distance; its actual grains remain at the player's feet.
    [branch] if (_GroundCoveSand.x > .5)
    {
        half inside = smoothstep(0, 3.0, world.x - _GroundCoveSand.y);
        half distanceFade = smoothstep(4.0, 29.0, distance(world, _WorldSpaceCameraPos));
        half flats = GroundNoise(world.xz * .075 + float2(3.2, 8.7)) * .7h + broad * .3h;
        half3 meanSand = SAMPLE_TEXTURE2D_LOD(_BaseMap, sampler_BaseMap, float2(.5,.5), 12).rgb * _BaseColor.rgb;
        half blend = inside * lerp(.35h, .93h, distanceFade);
        surface.albedo = lerp(surface.albedo, meanSand * lerp(.85h, 1.08h, flats), blend);
        response.gb = lerp(response.gb, half2(.50h,.50h), blend);
    }
    // Height above the water works on both banks, including the curved inlet.
    // Broken wrack lines stay on the sand as the moving swash recedes.
    [branch] if (_GroundCoveSand.w > .5)
    {
        float height = world.y - _GroundCoveSand.z;
        half grain = GroundNoise(world.xz * float2(1.6, 3.7));
        float shelf = height + .26 * (broad - .5) + .078 * (grain - .5);
        half tidal = 1. - smoothstep(.39, 1.14, shelf);
        half wrack = (1. - smoothstep(.01, .084, abs(shelf - .82))) * smoothstep(.36h, .68h, grain);
        half windrows = sin(world.x * 1.12 + world.z * 6.3 + broad * 5.7 + grain * .62);
        surface.albedo *= lerp(half3(.91,.94,.96), half3(.47,.55,.59), tidal) *
            (1. - wrack * .39 + .053 * windrows * (1. - tidal));
        surface.smoothness = lerp(surface.smoothness, .36h, tidal);
    }
    half turfRelief = 0.5h;
    bool pathContour = _GroundShoulderMix.w > .5;
    [branch] if (_GroundShoulderMix.x > 0.0 && _CityJointPreviewOff < .5 && (pathContour || road.z > .1))
    {
        float distanceToEdge = pathContour ? road.x : road.z - abs(road.x);
        float wear = lerp(.72, 1.28, GroundNoise(world.xz * 5.1));
        half shoulder = 1.0h - smoothstep(0.0, _GroundShoulderMix.y * wear, distanceToEdge);
        [branch] if (shoulder > .001h)
        {
            float2 jointUv = world.xz * _GroundShoulderMix.x;
            half3 pigment = SAMPLE_TEXTURE2D_GRAD(_GroundSubstrateMap, sampler_GroundSubstrateMap,
                jointUv, groundDx * _GroundShoulderMix.x, groundDy * _GroundShoulderMix.x).rgb;
            half3 shoulderResponse = SAMPLE_TEXTURE2D_GRAD(_GroundSubstrateResponse, sampler_GroundSubstrateResponse,
                jointUv, groundDx * _GroundShoulderMix.x, groundDy * _GroundShoulderMix.x).rgb;
            surface.albedo = lerp(surface.albedo, pigment * _GroundSubstrateColor.rgb, shoulder);
            surface.smoothness = lerp(surface.smoothness, _GroundShoulderMix.z, shoulder);
            response = lerp(response, shoulderResponse, shoulder);
        }
    }
    [branch] if (_GroundVergeTileRatio > 0.0)
    {
        // Affine distances to the surveyed edges interpolate exactly on the original terrain.
        // These parcels carry the same registered, wet, 12 m soil below both cover materials.
        float4 distances = min(road, vertexData * 16.0);
        float edge = min(min(distances.x, distances.y), min(distances.z, distances.w));
        float2 city = uv * 12.0;
        float wear = GroundNoise(city * .57) * .66 + GroundNoise(city * 1.71) * .34;
        bool turf = _GroundKind > 2.5;
        float width = turf ? 1.35 : .34;
        half cover = smoothstep(width * (.07 + .31 * wear), width * (.66 + .50 * wear), edge) *
            lerp(.38h, .83h, smoothstep(.18h, .78h, wear));
        float2 coverUv = uv * _GroundVergeTileRatio;
        half3 pigment = SAMPLE_TEXTURE2D(_GroundSubstrateMap, sampler_GroundSubstrateMap, coverUv).rgb;
        half3 coatResponse = SAMPLE_TEXTURE2D(_GroundSubstrateResponse, sampler_GroundSubstrateResponse, coverUv).rgb;
        surface.albedo = lerp(surface.albedo, pigment * _GroundSubstrateColor.rgb * lerp(1.0h, .88h, wetness), cover);
        surface.smoothness = lerp(surface.smoothness, lerp(.035h, .20h, wetness), cover);
        response = lerp(response, coatResponse, cover);
        turfRelief = lerp(1.0h, .5h, cover);
    }
    // The street registry already owns the road's tint and scalar. Other
    // city grounds share its clock on the GPU, without thousands of entries.
    if (_GroundCityClimate > 0.5)
    {
        surface.albedo *= lerp(1.0h, 0.88h, wetness);
        half wetMaximum = (_GroundKind > 3.5 && _GroundKind < 6.5) ? 0.32h : 0.20h;
        surface.smoothness = lerp(surface.smoothness, wetMaximum, wetness);
    }
    surface.albedo *= lerp(0.95h, 1.04h, broad);
    surface.smoothness *= response.r;
    surface.smoothness *= lerp(0.65h, 1.0h, damp);
    relief = (response.g - 0.5h) * 0.0015h;
    [branch] if (dot(_GroundCourtStoneFrame.zw, _GroundCourtStoneFrame.zw) > .5 && normal.y > .5)
        ApplyWaterworksStone(world.xz, max(length(groundDx), length(groundDy)), wetness, surface, relief);
    [branch] if (_GroundSidewalkMetres > 0.0)
        ApplyCitySidewalk(uv * _GroundSidewalkMetres, road,
            max(length(uvDx), length(uvDy)) * _GroundSidewalkMetres, wetness, surface, relief);
    [branch] if (_GroundPavingMetres > 0.0 && _GroundKind < .5 && normal.y > .5)
        ApplyCityPaving(uv, uvDx, uvDy, road, max(length(groundDx), length(groundDy)), wetness, surface, relief);
    [branch] if (_PortGroundWearBounds.z > 0.0 && normal.y > 0.5)
    {
        float2 wearUv = (world.xz - _PortGroundWearBounds.xy) * _PortGroundWearBounds.zw;
        half3 wear = SAMPLE_TEXTURE2D(_PortGroundWear, sampler_LinearClamp, wearUv).rgb;
        surface.albedo *= 1.0h - .36h*wear.r + .31h*wear.g - (.21h + .14h*wetness)*wear.b;
        surface.smoothness = lerp(surface.smoothness, lerp(.14h,.34h,wetness), wear.b);
    }
    if (_GroundKind < 0.5) // Asphalt: patches and edges belong to the road frame.
    {
        ApplyGroundAsphalt(plane, upward, road, roadFootprint, surface.albedo, surface.smoothness);
    }
    else if (_GroundKind > 8.5 && _GroundKind < 9.5) // Snow: consumes actual pressing/edge data.
    {
        half pressure = vertexData.r * _GroundVertexData;
        half exposed = saturate(vertexData.g * _GroundVertexData);
        surface.albedo *= lerp(1.0h, 0.93h, pressure);
        surface.smoothness = lerp(surface.smoothness, 0.16h * response.r, pressure);
        relief *= 0.3h;
        // Deep snow has no visible substrate; skip its texture/noise work.
        [branch] if (exposed > 0.0h)
        {
            half3 soil = SAMPLE_TEXTURE2D_GRAD(_GroundSubstrateMap, sampler_GroundSubstrateMap,
                world.xz / 5.0, groundDx / 5.0, groundDy / 5.0).rgb;
            half3 soilResponse = SAMPLE_TEXTURE2D_GRAD(_GroundSubstrateResponse,
                sampler_GroundSubstrateResponse, world.xz / 5.0, groundDx / 5.0, groundDy / 5.0).rgb;
            soil *= _GroundSubstrateColor.rgb * lerp(0.95h, 1.04h, broad) *
                (1.0h - soilResponse.b * lerp(0.025h, 0.085h, damp));
            half3 asphalt = SAMPLE_TEXTURE2D_GRAD(_GroundAsphaltMap, sampler_GroundAsphaltMap,
                world.xz / 3.5, groundDx / 3.5, groundDy / 3.5).rgb *
                _GroundAsphaltColor.rgb * lerp(0.95h, 1.04h, broad);
            half3 asphaltResponse = SAMPLE_TEXTURE2D_GRAD(_GroundAsphaltResponse,
                sampler_GroundAsphaltResponse, world.xz / 3.5, groundDx / 3.5, groundDy / 3.5).rgb;
            half asphaltSmoothness = 0.045h * asphaltResponse.r * lerp(0.65h, 1.0h, damp);
            ApplyGroundAsphalt(plane, upward, road, roadFootprint, asphalt, asphaltSmoothness);
            half asphaltWeight = saturate(vertexData.b * _GroundVertexData);
            half3 substrate = lerp(soil, asphalt, asphaltWeight);
            half substrateSmoothness = lerp(0.03h * soilResponse.r * lerp(0.65h, 1.0h, damp),
                asphaltSmoothness, asphaltWeight);
            half substrateHeight = lerp(soilResponse.g, asphaltResponse.g, asphaltWeight);
            if (_GroundJunctions > 0.5)
            {
                // Sample the SAME painted atlas as the underlying terrain. Future
                // mask edits cannot make the snow reveal the old procedural mask.
                [unroll] for (int index = 0; index < 4; index++)
                {
                    float4 bounds = _GroundJunctionBounds[index];
                    float2 junctionPoint = (world.xz - bounds.xy) / max(bounds.zw, 0.001);
                    if (all(junctionPoint >= 0) && all(junctionPoint <= 1))
                    {
                        float2 atlasUv = (float2(index % 2, index / 2) * 1024.0 +
                            4.5 + junctionPoint * 1015.0) / 2048.0;
                        half3 junctionColor = SAMPLE_TEXTURE2D_LOD(_GroundJunctionAtlas, sampler_GroundJunctionAtlas, atlasUv, 0).rgb *
                            lerp(0.95h, 1.04h, broad);
                        half4 junction = SAMPLE_TEXTURE2D_LOD(_GroundJunctionResponse,
                            sampler_GroundJunctionResponse, atlasUv, 0);
                        substrate = lerp(substrate, junctionColor, junction.a);
                        substrateSmoothness = lerp(substrateSmoothness,
                            0.045h * junction.r * lerp(0.65h, 1.0h, damp), junction.a);
                        substrateHeight = lerp(substrateHeight, junction.g, junction.a);
                    }
                }
            }
            surface.albedo = lerp(surface.albedo, substrate, exposed);
            surface.smoothness = lerp(surface.smoothness, substrateSmoothness, exposed);
            relief = lerp(relief, (substrateHeight - 0.5h) * 0.0015h, exposed);
        }
    }
    else
    {
        // Existing joints/grain stay registered to their colour sheet.
        half joints = response.b * lerp(0.025h, 0.085h, damp);
        surface.albedo *= 1.0h - joints;
        if (_GroundKind > 6.5 && _GroundKind < 7.5) relief *= 0.4h; // sand
        if (_GroundKind > 2.5 && _GroundKind < 3.5) relief *= turfRelief; // lawn
        if (_GroundKind > 9.5) relief = 0; // paint / soft silt
    }
    [branch] if (_GroundMountainTalus > .5 && talusInfluence > .001h)
    {
        // The surveyed toe mask follows each old fall. A smaller-scale broken
        // edge lets the local soil show between stones without a painted border.
        half edge = GroundNoise(world.xz * 2.7) * .65h + GroundNoise(world.xz * 7.3) * .35h;
        half cover = smoothstep(.04h, .93h, talusInfluence + (edge - .5h) * .34h);
        float2 rockUv = world.xz / 6.0;
        half3 rock = SAMPLE_TEXTURE2D(_GroundTalusMap, sampler_GroundTalusMap, rockUv).rgb;
        half3 rockResponse = SAMPLE_TEXTURE2D(_GroundTalusResponse, sampler_GroundTalusResponse, rockUv).rgb;
        rock *= _GroundTalusColor.rgb * lerp(1.0h, .88h, wetness);
        surface.albedo = lerp(surface.albedo, rock, cover);
        surface.smoothness = lerp(surface.smoothness, lerp(.025h, .20h, wetness) * rockResponse.r, cover);
        relief = lerp(relief, (rockResponse.g - .5h) * .0015h, cover);
    }
    surface.metallic = 0;
}

half3 GroundReliefNormal(float3 world, half3 normal, half relief)
{
    float3 dx = ddx(world), dy = ddy(world);
    float3 rx = cross(dy, normal), ry = cross(normal, dx);
    float determinant = dot(dx, rx);
    float3 gradient = (ddx(relief) * rx + ddy(relief) * ry) /
        (abs(determinant) > 1e-8 ? determinant : 1.0);
    // Keep subpixel grain quiet at distance and at grazing angles.
    gradient *= saturate(1.0 - max(length(dx), length(dy)) * 1.5);
    gradient /= max(1.0, length(gradient) / 0.10);
    return normalize(normal - gradient);
}

#if defined(_CITY_GROUND_SEAMS)
#include "CityGroundJoints.hlsl"
#endif
#endif
