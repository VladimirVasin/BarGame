float4 _CityWind; // CityWindField, including pause and the active district rotation.
// Contact distances in horizontal world metres. Only the two sea materials bind
// this survey. The wave height remains shared with the CPU buoyancy sampler.
float CoastBox(float2 p, float2 halfSize)
{
    float2 q = abs(p) - halfSize;
    return length(max(q, 0.)) + min(0., max(q.x, q.y));
}

float2 SeaChop(float2 p, float depth, inout float3 ripple)
{
    float2 dock = p - _SeaBasin.xy;
    float sheltered = _SeaBasin.z * (1. - smoothstep(-4., 6.,
        CoastBox(dock - float2(-5., 11.), float2(16., 15.))));
    float2 mouth = p - float2(_SeaMouth.x, _SeaMouth.z);
    float plume = (1. - smoothstep(0., 19., mouth.y)) *
        (1. - smoothstep(.48, 1.3, abs(mouth.x) / max(1., _SeaMouth.y + mouth.y * .16)));
    float t = _Time.y;
    float gust = (.28 + .72 * _CityWind.z) * (1. - .78 * sheltered);
    float2 wind = _CityWind.xy;
    float along = dot(p, wind);
    float stripe = sin(along * 2.36 - t * 2.8 + sin(p.y * .76 + p.x * .49));
    float chop = stripe + .53 * sin(5.7 * along - t * 4.2 + p.x * 1.4);
    ripple.xz *= (.76 + .42 * gust) * (1. - .35 * sheltered);
    ripple.xz += wind * (chop * gust * .075 * (1. - smoothstep(16., 45., depth)));
    ripple.xz += plume * .085 * float2(sin(mouth.y * 2.4 - t * 1.9 + mouth.x),
        cos(mouth.x * 1.8 + sin(mouth.y - t)));
    return float2(sheltered, plume);
}

void SeaContact(float3 world, float3 n, float3 view, float2 flow, float depth, float viewZ,
    inout half3 color, inout float foam)
{
    float2 p = world.xz;
    float t = _Time.y;
    float detail = 1. - smoothstep(25., 49., viewZ);
    float noise = sin(2.4*p.x + sin(4.1*p.y - t) + .8*t) * .5 +
                  sin(5.7*p.y + 2.8*p.x - 1.6*t) * .28;
    // The overcast sky is already graded by the City clock. Only sky-facing
    // facets pick it up, so the troughs stay dark beside the broken ridges.
    float3 ray = reflect(-view, n);
    float airborne = smoothstep(.01, .37, ray.y);
    float grazing = 1. - smoothstep(.05, .72, abs(dot(view, n)));
    float sky = airborne * (.04 + .17 * grazing) * (.82 + .18 * noise);
    color = lerp(color, unity_FogColor.rgb, sky * (1. - .70 * flow.x) * saturate(depth * .94));
    // A thin silt fan, with counter-current foam along its banks.
    color = lerp(color, _BaseColor.rgb * CitySkyFill(), flow.y * (.20 + .09 * noise));
    foam += flow.y * (1. - flow.y) * (.55 + .35 * noise);
    if (detail <= 0.) return;
    float2 q = p - _SeaBasin.xy;
    float gap = 100.;
    if (_SeaBasin.z > .5)
    {
        gap = min(CoastBox(q - float2(-3.5, -5.), float2(22.5, 5.)),
              min(CoastBox(q - float2(-23.,14.), float2(2.,14.)),
                  CoastBox(q - float2(-16.,30.), float2(9.,2.))));
        gap = abs(gap);
    }
    float2 wr = p - _SeaWreck.xy;
    float2 dir = _SeaWreck.zw;
    if (dot(dir, dir) > .1)
        gap = min(gap, abs(CoastBox(float2(dot(wr,dir), dot(wr,float2(-dir.y,dir.x))), float2(5.78,1.7))));
    float2 pile = float2(abs(p.x - _SeaPier.x) - _SeaPier.z, p.y - _SeaPier.y);
    pile.y -= clamp(round(pile.y / max(.01, _SeaPier.w)), 0., 4.) * _SeaPier.w;
    float post = max(0.,length(pile) - .13);
    float beat = .5 + .5 * sin(1.58*t + p.x*.57 - p.y*.68 + noise*.25);
    float contact = 1. - smoothstep(.035, .28 + .42*beat, gap + noise * .13);
    float swirl = step(.01, _SeaPier.w) * (1. - smoothstep(.05, .64, post)) * (.63+.35*sin(post*18.-t*3.+noise));
    float shore = 1. - smoothstep(.1, 2.5, abs(depth));
    float caustic = saturate((abs(noise) - .55) * 3.5);
    color *= 1. + detail * (caustic * .105 * shore * (1.-_NightFactor) - .12 * flow.x);
    // Only the revealed island can break a wave at the island's foot.
    if (_LanternGlint > 0.)
    {
        float island = length((p - _LanternPosition.xz) * float2(.73, 1.));
        contact = max(contact, saturate(1.-abs(island-6.8+noise*.4)) * saturate(_LanternGlint));
    }
    // Distort a short, dark hull reflection in the reflected viewing direction.
    // The moored vessel casts it too, while its propeller wake is off.
    if (_PortCourse.w > 0.)
    {
        float2 delta = p - _PortHull.xz;
        float2 heading = _PortCourse.xy;
        float2 side = float2(-heading.y, heading.x);
        float nose = dot(delta, heading);
        float across = dot(delta, side);
        float width = 2.64 * (1. - .89 * smoothstep(5.3,10.2,nose));
        float hull = CoastBox(float2(nose,across), float2(9.94,width));
        float2 projected = delta + ray.xz * (1.45 + .48*noise);
        float shadow = 1.-smoothstep(-.4,.25,CoastBox(float2(dot(projected,heading),dot(projected,side)),float2(9.94,width)));
        color *= 1. - .55 * detail * shadow * (1.-smoothstep(.1,2.5,hull));
        contact = max(contact, (1.-smoothstep(0.,.28+.13*noise,abs(hull))) * (.55+.38*beat));
        float feather = abs(abs(across) - (width + .22 * (10.-nose)));
        foam += detail * _PortHull.w * (1.-smoothstep(.05, .86, feather)) *
            smoothstep(-7.,5.,nose) * (1.-smoothstep(10.,11.,nose)) * (.73+.27*noise);
    }
    foam += detail * (contact * (.54 + .28*beat) + swirl) * (.91 + .35*noise);
}
