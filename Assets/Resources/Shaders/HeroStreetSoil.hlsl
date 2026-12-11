#ifndef BAR_HERO_STREET_SOIL_INCLUDED
#define BAR_HERO_STREET_SOIL_INCLUDED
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
    [branch] if (_DetailAlbedoMapScale < -30.0h)
    {
        float4 contact = _DetailAlbedoMap_ST; // signed dry/wet coverage per side, unused, atlas cells
        bool face = contact.w == 0.0;
        float2 p = face ? (uv - _BaseMap_ST.zw) / max(_BaseMap_ST.xy, .001) : frac(uv * contact.w);
        float2 scale = face ? float2(5.9, 8.3) : float2(2.9, 2.3);
        float centreY = face ? .37 : .52;
        float vein = sin(p.y * 38.0 + p.x * 17.0 + sin(p.x * 27.0) * 1.8);
        float silt = sin(p.x * 51.0 - p.y * 19.0) * .07 + vein * .10;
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
