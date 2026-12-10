#ifndef BAR_HERO_STREET_SOIL_INCLUDED
#define BAR_HERO_STREET_SOIL_INCLUDED
// Hero property blocks use the dormant detail slots of ordinary Lit. A negative
// scale opts in, outside the 0..2 material slider, preserving the URP SRP layout.
void ApplyHeroStreetSoil(float2 uv, inout SurfaceData surface)
{
    [branch] if (_DetailAlbedoMapScale < -30.0h)
    {
        float4 contact = _DetailAlbedoMap_ST; // coverage, wetness, signed side, cells per UV
        float2 p = contact.w == 0.0 ? (uv - _BaseMap_ST.zw) / max(_BaseMap_ST.xy, .001) : frac(uv * contact.w);
        float2 centre = float2(contact.z > 0.0 ? .73 : .27, contact.w == 0.0 ? .37 : .52);
        float2 d = (p - centre) * (contact.w == 0.0 ? float2(5.9, 8.3) : float2(2.9, 2.3));
        d.x += d.y * .43 * contact.z;
        float vein = sin(p.y * 38.0 + p.x * 17.0 + sin(p.x * 27.0) * 1.8);
        float silt = sin(p.x * 51.0 - p.y * 19.0) * .07 + vein * .10;
        float mask = (1.0 - smoothstep(.55, 1.15, length(d) + silt)) * contact.x;
        half3 soil = lerp(half3(.165,.124,.081), half3(.051,.035,.019), contact.y);
        surface.albedo = lerp(surface.albedo, soil * (.90 + .10 * vein), mask * .90);
        surface.smoothness = lerp(surface.smoothness, lerp(.085h,.24h,contact.y), mask);
    }
}
void HeroStreetGBufferSurface(float2 uv, out SurfaceData surface)
{
    InitializeStandardLitSurfaceData(uv, surface);
    ApplyHeroStreetSoil(uv, surface);
}
#endif
