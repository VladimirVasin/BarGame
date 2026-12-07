#ifndef BAR_PROMENADE_START_MENU_BAR_WATER
#define BAR_PROMENADE_START_MENU_BAR_WATER

// Coordinates are registered to StartMenuBar.png (origin at the upper left).
static const float2 DrainOutlet = float2(.944, .830);
static const float2 DrainImpact = float2(.953, .852);
static const float2 DrainCurb = float2(.937, .883);
static const float2 GroundScale = float2(12.0, 11.0);

float2 ImageAspect(float2 value)
{
    return value * float2(16.0 / 9.0, 1.0);
}

float Track(float2 uv, float2 start, float2 end, float width, float pixel, out float along)
{
    float2 tangent = ImageAspect(end - start);
    float2 offset = ImageAspect(uv - start);
    along = saturate(dot(offset, tangent) / dot(tangent, tangent));
    float separation = length(offset - tangent * along);
    return 1.0 - smoothstep(width * .38, width + pixel, separation);
}

float PoolShape(float2 uv, float2 centre, float2 extent)
{
    float2 offset = (uv - centre) / extent;
    return 1.0 - smoothstep(.62, 1.0, dot(offset, offset));
}

float Pools(float2 uv)
{
    if (uv.y < .831 || uv.x < .295 || uv.x > .961) return 0.0;

    // The main broken reflection is a single puddle with narrow extensions.
    float pool = max(PoolShape(uv, float2(.816, .941), float2(.102, .023)),
        PoolShape(uv, float2(.724, .937), float2(.055, .018)));
    pool = max(pool, PoolShape(uv, float2(.895, .944), float2(.066, .016)));
    pool = max(pool, PoolShape(uv, float2(.503, .908), float2(.067, .015)));
    return max(pool, PoolShape(uv, float2(.357, .841), float2(.062, .010)));
}

float PavementBack(float x)
{
    float steps = smoothstep(.669, .681, x) * (1.0 - smoothstep(.751, .761, x));
    float bench = smoothstep(.782, .794, x) * (1.0 - smoothstep(.890, .903, x));
    return .724 + .112 * x + .015 * steps + .007 * bench;
}

float CurbTop(float x)
{
    return .735 + .158 * x;
}

float AsphaltEdge(float x)
{
    return CurbTop(x) + .006 + .012 * x;
}

// X is paved slab, Y is asphalt. The curb face separates the two films.
float2 GroundSurfaces(float2 uv)
{
    float slabs = smoothstep(.0010, .0035, uv.y - PavementBack(uv.x)) *
        (1.0 - smoothstep(-.0035, -.0010, uv.y - CurbTop(uv.x)));
    float road = smoothstep(.0004, .0035, uv.y - AsphaltEdge(uv.x));
    return float2(slabs, road);
}

float WaterSeed(float2 cell)
{
    float3 hash = frac(cell.xyx * float3(.1031, .1030, .0973));
    hash += dot(hash, hash.yzx + 33.33);
    return frac((hash.x + hash.y) * hash.z);
}

float2 GroundGrid(float2 uv)
{
    // Perspective projection onto the ground plane. Contacts spread out and
    // their round waves flatten vertically as the plane recedes toward the street.
    float depth = uv.y - .48;
    return float2((uv.x - .10) * GroundScale.x, GroundScale.y) / depth;
}

float2 GroundImage(float2 grid)
{
    float depth = GroundScale.y / grid.y;
    return float2(.10 + grid.x * depth / GroundScale.x, .48 + depth);
}

float SplashBead(float2 uv, float2 position, float size, float pixel)
{
    return 1.0 - smoothstep(size * .35, size + pixel, length(ImageAspect(uv - position)));
}

float PavingSplash(float2 uv, float2 impact, float age, float size, float pixel)
{
    const float lifetime = .23;
    if (age >= lifetime) return 0.0;
    float progress = age / lifetime;
    float height = 4.0 * progress * (1.0 - progress) * size;
    float spread = progress * size * .86;
    float bead = SplashBead(uv, impact + float2(-spread, -height), size * .16, pixel);
    bead += SplashBead(uv, impact + float2(spread * .82, -height * .70), size * .14, pixel);
    bead += SplashBead(uv, impact + float2(spread * 1.13, -height * .35), size * .10, pixel);
    float wetMark = SplashBead(impact + (uv - impact) * float2(1.0, 3.3),
        impact, size * (.38 + progress * .62), pixel);
    return (bead * .68 + wetMark * .46) * (1.0 - progress);
}

float GroundWater(float2 uv, float2 pixel, float seconds, out float2 refraction)
{
    refraction = 0.0;
    if (uv.y < PavementBack(uv.x) - .009) return 0.0;

    float2 grid = GroundGrid(uv);
    float2 cell = floor(grid);
    float beat = seconds * 1.5 + WaterSeed(cell);
    // The 36-second water clock contains exactly 54 slots at this rate.
    float cycle = floor(beat);
    cycle -= floor(cycle / 54.0) * 54.0;
    float seed = WaterSeed(cell + cycle * float2(1.93, 3.17));
    float2 centre = cell + .28 + .44 * float2(seed, frac(seed * 13.31));
    float age = frac(beat) * (2.0 / 3.0);
    float2 impact = GroundImage(centre);
    float2 surface = GroundSurfaces(impact);
    if (surface.x + surface.y <= 0.0) return 0.0;

    float depth = impact.y - .48;
    float size = lerp(.0040, .0085, saturate((depth - .25) * 3.75)) * lerp(.82, 1.18, seed);
    float puddle = Pools(impact) * surface.y;
    float splash = PavingSplash(uv, impact, age, size * lerp(.75, 1.0, surface.x), pixel.y * .65);
    splash *= dot(float2(.33, .23), surface) + .16 * puddle;

    // Puddles sustain ring trains; a thin film on slabs and asphalt damps them quickly.
    float2 receiver = GroundSurfaces(uv);
    float film = dot(surface, receiver);
    float pool = puddle * Pools(uv) * receiver.y;
    float surfaceWater = film * (1.0 - puddle);
    float filmDecay = (1.0 - smoothstep(.08, .31, age)) * surfaceWater;
    float poolDecay = (1.0 - smoothstep(.32, .64, age)) * pool;
    if (filmDecay + poolDecay <= 0.0) return splash;

    float2 radial = grid - centre;
    float distanceFromDrop = length(radial);
    float radius = .028 + age * lerp(.32, .34, puddle);
    float footprint = min(.059, max(GroundScale.x * pixel.x / depth,
        GroundScale.y * pixel.y / (depth * depth)) * .46);
    float band = (distanceFromDrop - radius) / (.017 + footprint);
    float ring = 1.0 - smoothstep(.10, 1.15, abs(band));
    float innerRing = (1.0 - smoothstep(.12, 1.0,
        abs((distanceFromDrop - radius + .053) / (.014 + footprint)))) * smoothstep(.08, .24, age);
    float onset = smoothstep(0.0, .065, age);
    float envelope = onset * (poolDecay + .24 * filmDecay);
    float slope = band * ring - .22 * innerRing;
    // Shift the painted reflection along the crest normal inside the wet mask.
    refraction = radial * float2(.0068, -.0023) * slope * envelope /
        max(distanceFromDrop, .035);
    return splash + onset * (poolDecay * (.20 * ring + .082 * innerRing) + .074 * ring * filmDecay);
}

float RoofWater(float2 uv, float2 eaveLeft, float2 eaveRight, float2 rise,
    float rows, float lanes, float seconds)
{
    float2 eave = eaveRight - eaveLeft;
    float2 offset = uv - eaveLeft;
    float determinant = eave.x * rise.y - eave.y * rise.x;
    float2 roof = float2(offset.x * rise.y - offset.y * rise.x,
        eave.x * offset.y - eave.y * offset.x) / determinant;
    if (any(roof < 0.0) || any(roof > 1.0)) return 0.0;

    float2 cells = roof * float2(lanes, rows);
    float2 cell = floor(cells);
    float seed = WaterSeed(cell);
    float age = frac(seconds * 2.5 + seed);
    float2 strike = frac(cells) - (.29 + .42 * float2(seed, frac(seed * 17.3)));
    float spread = .038 + age * .28;
    float struck = length(strike);
    float splash = (1.0 - smoothstep(spread * .26, spread + .12, struck)) *
        (1.0 - smoothstep(.13, .49, age));
    float wash = (1.0 - smoothstep(.025, .099, abs(struck - spread))) *
        smoothstep(.04, .19, age) * (1.0 - smoothstep(.24, .58, age));

    // Each runoff trace follows the pitch into the same edge used by the gutter.
    float runnelSeed = WaterSeed(float2(cell.x, lanes));
    float runnel = 1.0 - smoothstep(.025, .13, abs(frac(cells.x) - (.26 + runnelSeed * .48)));
    float pulse = frac(roof.y * 4.0 + seconds * 2.0 + runnelSeed);
    float wetness = .22 + .78 * smoothstep(.11, .37, pulse) * (1.0 - smoothstep(.62, .91, pulse));
    float edge = smoothstep(0.0, .035, roof.y) * (1.0 - smoothstep(.90, 1.0, roof.y));
    return (.27 * splash + .12 * wash + .24 * runnel * wetness * smoothstep(.13, .43, runnelSeed)) * edge;
}

float RoofDrainage(float2 uv, float pixel, float seconds)
{
    static const float2 roofEaveLeft = float2(.506, .304);
    static const float2 roofEaveRight = float2(.934, .145);
    float glint = 0.0;
    if (uv.x > .50 && uv.y < .312)
    {
        float ridge = max(.302 - (uv.x - .506) * 1.34, .435 - uv.x * .453);
        float eave = lerp(roofEaveLeft.y, roofEaveRight.y,
            (uv.x - roofEaveLeft.x) / (roofEaveRight.x - roofEaveLeft.x));
        float slate = smoothstep(.001, .005, uv.y - ridge) *
            (1.0 - smoothstep(-.004, 0.0, uv.y - eave));
        bool chimney = (uv.x > .876 && uv.x < .965 && uv.y < lerp(.087, .046, saturate((uv.x - .876) / .089))) ||
            (uv.x > .591 && uv.x < .642 && uv.y < .184);
        if (!chimney && slate > 0.0)
            glint += slate * RoofWater(uv, roofEaveLeft, roofEaveRight, float2(.116, -.187), 12.0, 34.0, seconds);
        float along;
        float gutter = Track(uv, roofEaveLeft, roofEaveRight, .00082, pixel * .49, along);
        // Along-roof motion ends at the mouth of the downpipe. The pipe is opaque.
        float wave = frac(along * 10.0 - seconds * 2.0);
        glint += gutter * (.031 + .11 * smoothstep(.28, .59, wave) * (1.0 - smoothstep(.71, .95, wave)));
    }
    if (uv.x > .639 && uv.x < .772 && uv.y > .399 && uv.y < .486)
        glint += RoofWater(uv, float2(.645, .479), float2(.730, .465), float2(.039, -.053), 4.0, 12.0, seconds);
    return glint;
}

float DrainOutletWater(float2 uv, float2 pixel, float seconds, out float2 refraction)
{
    refraction = 0.0;
    if (uv.x < .918 || uv.x > .978 || uv.y < DrainOutlet.y || uv.y > .919) return 0.0;

    float height = (uv.y - DrainOutlet.y) / (DrainImpact.y - DrainOutlet.y);
    float fall = sqrt(saturate(height));
    float phase = seconds * (UNITY_PI * 6.0) - height * 23.0;
    float arc = lerp(DrainOutlet.x, DrainImpact.x, fall) + sin(phase) * fall * .00072;
    float width = lerp(.0024, .0039, fall);
    float distanceFromStream = abs(uv.x - arc);
    float lengthMask = 1.0 - smoothstep(.96, 1.06, height);
    float body = (1.0 - smoothstep(width * .38, width + pixel.x * .58, distanceFromStream)) * lengthMask;
    float crest = (1.0 - smoothstep(width * .09, width * .48, distanceFromStream)) * lengthMask;
    float pulse = .62 + .38 * sin(phase);

    // Successive bursts share the jet's landing area and spread onto the paving.
    float beat = seconds * 5.0;
    float impact = PavingSplash(uv, DrainImpact, frac(beat) * .23, .0093, pixel.y * .67);
    impact += PavingSplash(uv, DrainImpact + float2(-.0029, .0021),
        frac(beat + .49) * .23, .0070, pixel.y * .67);
    float fan = PoolShape(uv, DrainImpact + float2(-.0015, .002), float2(.012, .0054));

    float topAlong, bottomAlong, gutterAlong;
    float topFlow = Track(uv, DrainImpact, float2(.947, .866), .0031, pixel.y * .6, topAlong);
    float bottomFlow = Track(uv, float2(.947, .866), DrainCurb, .0035, pixel.y * .6, bottomAlong);
    float gutter = Track(uv, DrainCurb, float2(.935, .905), .0020, pixel.y * .55, gutterAlong);
    float distanceDownstream = topAlong + bottomAlong + gutterAlong;
    float current = .68 + .32 * sin((distanceDownstream * 1.42 - seconds * 3.0) * (2.0 * UNITY_PI));
    float flow = max(topFlow, bottomFlow);
    refraction = float2(.0036, .00125) * (flow + .42 * fan) * current;
    return body * .26 + crest * pulse * .32 + impact * .23 +
        fan * (.061 + .058 * current) + flow * (.075 + .105 * current) + gutter * (.11 * current);
}

#endif
