#ifndef BAR_HERO_STREET_SOIL_INCLUDED
#define BAR_HERO_STREET_SOIL_INCLUDED
float4 _HeroRainFilm;

// Negative normal detail scales are reserved by the actor property blocks.
// Face highlights remain light-dependent and follow the authored expressions.
void ApplyCharacterFinish(float2 uv, half3 normal, inout SurfaceData surface)
{
    half tag = -_DetailNormalMapScale;
    [branch] if (tag < 10.5h || tag > 16.5h) return;
    half facingUp = smoothstep(-.38h, .87h, normal.y);
    half under = 1 - smoothstep(-.68h, -.08h, normal.y);
    if (tag >= 13.5h)
    {
        half water = tag > 15.5h ? 0 : _HeroRainFilm.y;
        half cheek = .065h * facingUp + .13h * water;
        if (tag < 14.5h)
        {
            // The open-eye patches match the 64 px face painter. The blink
            // tiles use the ordinary skin response and cannot retain a glint.
            float2 face = (uv - _BaseMap_ST.zw) / max(_BaseMap_ST.xy, .001);
            float2 eye = float2(face.x, 1 - face.y) * 64 - (face.x < .5 ? float2(21,28) : float2(43,29));
            cheek += .21h * (1 - smoothstep(.64, 1.16, length(eye / float2(5.2,2.25))));
        }
        surface.albedo *= 1.0h - .11h * under - .035h * water;
        surface.smoothness = min(.63h, surface.smoothness + cheek);
        surface.occlusion *= 1.0h - .18h * under;
        return;
    }
    half wet = tag < 11.5h ? _HeroRainFilm.x : tag < 12.5h ? _HeroRainFilm.z : _HeroRainFilm.y;
    [branch] if (wet <= .001h) return;
    half film = wet * lerp(.48h, 1.0h, facingUp);
    if (tag < 11.5h)
    {
        float weave = sin(uv.y * 426 + sin(uv.x * 63) * .9);
        film *= 1 - .072h * weave * (1 - smoothstep(.001, .008, fwidth(uv.y)));
    }
    surface.albedo *= 1.0h - (tag < 11.5h ? .32h : .19h) * film;
    surface.smoothness = lerp(surface.smoothness, tag < 11.5h ? .39h : tag < 12.5h ? .59h : .51h, film);
}

// Hero property blocks use the dormant detail slots of ordinary Lit. A negative
// scale opts in, outside the 0..2 material slider, preserving the URP SRP layout.
void ApplyStreetContact(float2 p, float2 scale, float centreY, float side, float coverage, float vein, float silt,
    inout SurfaceData surface)
{
    float2 d = (p - float2(.5 + .23 * side, centreY)) * scale;
    d.x += d.y * .43 * side;
    float mask = (1.0 - smoothstep(.55, 1.15, length(d) + silt)) * abs(coverage);
    bool wet = coverage < 0.0;
    half3 soil = wet ? half3(.051,.035,.019) : half3(.165,.124,.081);
    surface.albedo = lerp(surface.albedo, soil * (.90 + .10 * vein), mask * .90);
    surface.smoothness = lerp(surface.smoothness, wet ? .24h : .085h, mask);
}
void ApplyHeroStreetSoil(float2 uv, inout SurfaceData surface)
{
    // Fractional skin tag only during a staggered half-blink. Keep dirt,
    // mouth and brows on the current cell. No extra sample on ordinary faces.
    half lead = -_DetailNormalMapScale - 15.0h;
    [branch] if (abs(lead) > .001h && abs(lead) < .45h)
    {
        float2 face = (uv - _BaseMap_ST.zw) / max(_BaseMap_ST.xy, .001);
        float2 eye = float2(face.x, 1 - face.y) * 64 - (lead > 0 ? float2(21,28) : float2(43,29));
        half mask = 1 - smoothstep(.8, 1.14, length(eye / float2(8,4)));
        half3 closed = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv + float2(_BaseMap_ST.x, 0)).rgb;
        surface.albedo = lerp(surface.albedo, closed * _BaseColor.rgb, mask * saturate(abs(lead) * 2.5h));
    }
    [branch] if (_DetailAlbedoMapScale < -30.0h)
    {
        float4 contact = _DetailAlbedoMap_ST; // signed soil per side, spilled drink, atlas cells
        bool face = contact.w == 0.0;
        float2 p = face ? (uv - _BaseMap_ST.zw) / max(_BaseMap_ST.xy, .001) : frac(uv * contact.w);
        float2 scale = face ? float2(5.9, 8.3) : float2(2.9, 2.3);
        float centreY = face ? .37 : .52;
        float vein = sin(p.y * 38.0 + p.x * 17.0 + sin(p.x * 27.0) * 1.8);
        float silt = sin(p.x * 51.0 - p.y * 19.0) * .07 + vein * .10;
        [branch] if (contact.z > 0 && contact.w == 2)
        {
            // The shirt and zipper are separate geometry. Stay on the exposed
            // panel above the breast pocket, outside the central opening.
            float2 q = p * 128 - float2(48, 106);
            float mark = min(length(q / float2(6, 8)), length((q + float2(2, 7)) / float2(3, 7)));
            mark = min(mark, length((q + float2(-4, 11)) / float2(1.6, 2.5)));
            half damp = smoothstep(0, .65, contact.z) * (1 - smoothstep(.79, 1.1, mark + silt));
            surface.albedo *= 1 - .72h * damp;
            surface.smoothness = lerp(surface.smoothness, .36h, damp);
        }
        if (contact.x != 0) ApplyStreetContact(p, scale, centreY, -1, contact.x, vein, silt, surface);
        if (contact.y != 0) ApplyStreetContact(p, scale, centreY, 1, contact.y, vein, silt, surface);
    }
}
void HeroStreetGBufferSurface(float2 uv, out SurfaceData surface)
{
    InitializeStandardLitSurfaceData(uv, surface);
    ApplyHeroStreetSoil(uv, surface);
}
#endif
