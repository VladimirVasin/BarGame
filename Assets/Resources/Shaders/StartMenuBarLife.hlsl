#ifndef BAR_PROMENADE_START_MENU_BAR_LIFE
#define BAR_PROMENADE_START_MENU_BAR_LIFE

sampler2D _BarWall;
sampler2D _BarGuests;
float4 _MenuDetails;

// Pixel rectangles use the painted atlas's top-left origin.
static const float2 FigureAtlasSize = float2(928.0, 256.0);
static const float2 PaintingSize = float2(1672.0, 941.0);
static const float2 SignPivot = float2(1272.7, 285.6);
static const float2 SignLeftMount = float2(1252.6, 279.0);
static const float2 SignRightMount = float2(1293.5, 289.8);
static const float2 SignLeftEye = float2(1252.7, 300.9);
static const float2 SignRightEye = float2(1293.4, 311.0);

float2 PaintingUv(float2 p)
{
    return float2(p.x / PaintingSize.x, 1.0 - p.y / PaintingSize.y);
}

float PanelEdge(float2 p, float2 a, float2 b)
{
    float2 edge = b - a;
    float2 offset = p - a;
    return (edge.x * offset.y - edge.y * offset.x) * rsqrt(dot(edge, edge));
}

float PaintedSignOutline(float2 p)
{
    const float2 a = float2(1236.5, 304.1), b = float2(1244.4, 297.0);
    const float2 c = float2(1299.7, 307.5), d = float2(1307.5, 317.3);
    const float2 e = float2(1307.4, 379.4), f = float2(1300.5, 385.1);
    const float2 g = float2(1242.0, 377.1), h = float2(1236.3, 368.2);
    return min(min(min(PanelEdge(p, a, b), PanelEdge(p, b, c)),
                   min(PanelEdge(p, c, d), PanelEdge(p, d, e))),
               min(min(PanelEdge(p, e, f), PanelEdge(p, f, g)),
                   min(PanelEdge(p, g, h), PanelEdge(p, h, a))));
}

float2 ChainCoordinates(float2 p, float2 mount, float2 eye)
{
    float2 chain = eye - mount;
    float2 offset = p - mount;
    float invLength = rsqrt(dot(chain, chain));
    return float2((chain.x * offset.y - chain.y * offset.x) * invLength,
        dot(offset, chain) * invLength);
}

float OldChainMask(float2 p, float2 mount, float2 eye)
{
    float2 local = ChainCoordinates(p, mount, eye);
    return (1.0 - smoothstep(3.0, 5.1, abs(local.x))) *
        smoothstep(1.0, 3.8, local.y) * (1.0 - smoothstep(length(eye - mount), length(eye - mount) + 3.2, local.y));
}

float MovingChain(float2 p, float2 mount, float2 eye, float pixel)
{
    float2 local = ChainCoordinates(p, mount, eye);
    float span = length(eye - mount);
    float along = local.y / span;
    float link = frac(along * 2.75 + .10);
    float oval = length(float2(local.x / 2.05, (link - .5) * 2.1));
    float rim = (1.0 - smoothstep(.88, 1.06 + pixel * .22, oval)) * smoothstep(.42, .64, oval);
    float pin = (1.0 - smoothstep(.49, .84 + pixel * .36, abs(local.x))) *
        (1.0 - smoothstep(.14, .33, min(link, 1.0 - link)));
    return max(rim, pin) * smoothstep(-.75, .75, local.y) * (1.0 - smoothstep(span - .1, span + 1.0, local.y));
}

float2 SwingPosition(float2 p, float2 rotation, float foreshortening)
{
    float2 offset = (p - SignPivot) * float2(foreshortening, 1.0);
    return SignPivot + float2(dot(offset, float2(rotation.x, -rotation.y)),
        dot(offset, rotation.yx));
}

half3 HangingSign(half3 color, float2 p, float pixel, float clock)
{
    if (_MenuDetails.x < .5 || p.x < 1194.0 || p.x > 1353.0 || p.y < 274.0 || p.y > 411.0)
        return color;

    float oldBoard = smoothstep(-5.1, -1.1, PaintedSignOutline(p));
    float oldChains = max(OldChainMask(p, SignLeftMount, SignLeftEye),
        OldChainMask(p, SignRightMount, SignRightEye));
    float patch = max(oldBoard, oldChains);
    if (patch > 0.0)
    {
        float2 wallUv = (p - float2(1220.0, 264.0)) / float2(112.0, 136.0);
        color = lerp(color, tex2D(_BarWall, float2(wallUv.x, 1.0 - wallUv.y)).rgb, patch);
    }

    // Mixed wind periods stay continuous when the sixty-second clock wraps.
    float gust = sin(clock * (2.0 * UNITY_PI / 12.0) + .8);
    float swing = (.143 + .046 * gust) * sin(clock * (2.0 * UNITY_PI / 4.0)) +
        .038 * sin(clock * (2.0 * UNITY_PI / 3.0) + 1.1);
    float yaw = .32 * sin(clock * (2.0 * UNITY_PI / 5.0) + .94) + .19 * gust;
    float foreshortening = cos(yaw);
    float2 rotation = float2(cos(swing), sin(swing));
    float2 leftEye = SwingPosition(SignLeftEye, rotation, foreshortening);
    float2 rightEye = SwingPosition(SignRightEye, rotation, foreshortening);
    float chains = max(MovingChain(p, SignLeftMount, leftEye, pixel),
        MovingChain(p, SignRightMount, rightEye, pixel));
    color = lerp(color, half3(.027, .024, .019), chains * .94);

    float2 offset = p - SignPivot;
    float2 source = SignPivot + float2(dot(offset, rotation) / foreshortening,
        dot(offset, float2(-rotation.y, rotation.x)));
    float silhouette = smoothstep(-pixel * .56, pixel * .56, PaintedSignOutline(source));
    if (silhouette > 0.0)
        color = lerp(color, tex2D(_MainTex, PaintingUv(source)).rgb * (.96 + .09 * yaw), silhouette);
    return color;
}

float PaneRange(float value, float low, float high)
{
    return smoothstep(low, low + 1.35, value) * (1.0 - smoothstep(high - 1.35, high, value));
}

float Muntin(float value, float centre, float halfWidth)
{
    return smoothstep(halfWidth - .65, halfWidth + .65, abs(value - centre));
}

float Gesture(float phase, float start, float end)
{
    return smoothstep(start, start + .115, phase) * (1.0 - smoothstep(end - .12, end, phase));
}

half3 Guest(half3 color, float2 p, float4 destination, float cell, float3 movement, float glass)
{
    float2 local = (p - destination.xy) / destination.zw;
    float shoulders = 1.0 - smoothstep(.30, .91, local.y);
    float head = 1.0 - smoothstep(.29, .56, local.y);
    float forearms = smoothstep(.56, .84, local.y);
    local -= float2(movement.x * shoulders, movement.y * head + movement.z * forearms);
    if (any(local < 0.0) || any(local > 1.0)) return color;

    float2 source = (float2(cell * 256.0 + 2.0, 2.0) + local * 252.0) / FigureAtlasSize;
    half4 painted = tex2D(_BarGuests, float2(source.x, 1.0 - source.y));
    // The amber light and muted glass reflections are already in the illustration.
    half3 interior = painted.rgb * half3(.76, .60, .43) + half3(.005, .0028, .0011);
    return lerp(color, interior, painted.a * glass);
}

half3 OccupiedWindows(half3 color, float2 p, float clock)
{
    if (_MenuDetails.y < .5 || p.y < 528.0 || p.y > 627.0) return color;

    if (p.x > 918.0 && p.x < 1058.0)
    {
        float glass = PaneRange(p.y, 500.0, 612.0) *
            Muntin(p.y, 550.0 - (p.x - 913.0) * .066, 2.4) *
            Muntin(p.x, 944.0, 2.1) * Muntin(p.x, 981.2, 2.1) * Muntin(p.x, 1019.7, 2.0);
        // The bar top and bottles in front still show through at the lower edge.
        glass *= 1.0 - .75 * smoothstep(588.0, 611.0, p.y);
        float phase = frac(clock / 10.0 + .13);
        float wipe = Gesture(phase, .09, .71);
        float shift = -2.8 * Gesture(phase, .40, .86) + 1.9 * wipe;
        float arm = .036 * sin(clock * (2.0 * UNITY_PI / 2.0)) * wipe;
        // The head stays in the pane between the two central uprights.
        return Guest(color, p, float4(952.0 + shift, 541.0, 90.0, 75.0),
            0.0, float3(.032 * wipe, .066 * wipe, arm), glass * .95);
    }
    if (p.x > 1323.0 && p.x < 1517.0)
    {
        float glass = PaneRange(p.y, 523.0, 621.0) *
            Muntin(p.y, 527.4 - (p.x - 1322.0) * .061, 2.6) *
            Muntin(p.x, 1367.2, 2.25) * Muntin(p.x, 1417.0, 2.4) * Muntin(p.x, 1466.3, 2.2);
        float leftChair = PaneRange(p.x, 1351.0, 1406.0) * smoothstep(590.0, 594.0, p.y);
        float rightChair = PaneRange(p.x, 1469.0, 1518.0) * smoothstep(588.0, 593.0, p.y);
        float foreground = max(max(leftChair, rightChair), smoothstep(605.0, 614.0, p.y));
        glass *= (1.0 - foreground) * .96;

        float phase = frac(clock / 12.0 + .16);
        float lean = Gesture(phase, .06, .49);
        float nod = Gesture(phase, .16, .38);
        color = Guest(color, p, float4(1348.0, 542.0, 85.2, 71.0),
            1.0, float3(.046 * lean, .053 * nod, -.061 * nod), glass);
        float answerTime = frac(clock / 15.0 + .49);
        float answer = Gesture(answerTime, .13, .62);
        float answerNod = Gesture(answerTime, .27, .48);
        return Guest(color, p, float4(1449.0, 544.0, 84.0, 70.0),
            2.0, float3(-.043 * answer, .062 * answerNod, -.055 * answerNod), glass);
    }
    return color;
}

half3 SeatedHero(half3 color, float2 p, float clock)
{
    if (_MenuDetails.y < .5 || p.x < 1336.0 || p.x > 1450.0 || p.y < 618.0 || p.y > 790.0)
        return color;

    // The seat takes his weight; each sole meets the wet pavement just in front of it.
    float seat = PoolShape(p, float2(1398, 718.5), float2(46, 4));
    float boots = max(PoolShape(p, float2(1358, 783.5), float2(16, 3.6)),
        PoolShape(p, float2(1420, 783.5), float2(16, 3.6)));
    color *= 1.0 - .43 * max(seat, boots);

    const float2 origin = float2(1346, 622), size = float2(95, 162);
    float2 local = (p - origin) / size;
    // He sinks into his palm, holds there, then straightens only a little.
    // Head and palm travel together. The motion tapers to zero at the seated hips.
    float settle = smoothstep(.06, .93, .5 - .5 * cos(clock * (2.0 * UNITY_PI / 12.0)));
    float breath = sin(clock * (2.0 * UNITY_PI / 4.0) + .45);
    float upperBody = 1.0 - smoothstep(.17, .56, local.y);
    float2 slouch = float2(-4.4, 7.5) * settle + float2(-.8, 1.4) * breath;

    // The free forearm pivots at the elbow. Sample the hand and bottle with the
    // same inverse rotation in painting pixels so the grip and glass stay rigid.
    float armCentre = lerp(.73, .49, smoothstep(.35, .57, local.y));
    float arm = (1.0 - smoothstep(.17, .27, abs(local.x - armCentre))) *
        smoothstep(.35, .52, local.y) * (1.0 - smoothstep(.87, .92, local.y));
    float swing = .133 * sin(clock * (2.0 * UNITY_PI / 5.0) + .6) + .035 * (2.0 * settle - 1.0);
    float sine, cosine;
    sincos(swing * arm, sine, cosine);
    float2 lever = p - float2(1413, 693);
    float2 rotated = float2(dot(lever, float2(cosine, sine)), dot(lever, float2(-sine, cosine)));
    local += (rotated - lever - upperBody * slouch) / size;
    if (any(local < 0.0) || any(local > 1.0)) return color;
    float2 uv = (float2(776, 4) + local * float2(146, 248)) / FigureAtlasSize;
    half4 hero = tex2D(_BarGuests, float2(uv.x, 1.0 - uv.y));
    return lerp(color, hero.rgb * half3(.83, .79, .77), hero.a);
}

#endif
