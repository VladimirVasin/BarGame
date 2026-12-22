// A single lightmap covers the identical planar receiver of every opening.
// The two window slots keep independent time masks. No dynamic spotlight
// or additional shadow lookup is needed for this inward component.
TEXTURE2D(_CityPaneBake);
TEXTURE2D(_CityPaneFrames);
float4 _CityPaneTint;

half CityPaneDiffuse(float3 positionWS, half3 normalWS, int2 slot)
{
    float4 pane = LOAD_TEXTURE2D(_CityPaneFrames, slot);
    float3 delta = positionWS - pane.xyz;
    if (pane.w <= 0 || dot(delta, delta) * _CityPaneTint.w * _CityPaneTint.w > .25) return 0;
    float3 outward = LOAD_TEXTURE2D(_CityPaneFrames, slot + int2(1, 0)).xyz;
    if (dot(normalWS, outward) < .5 || abs(dot(delta, outward)) > .35) return 0;
    float2 uv = float2(dot(delta.xz, float2(outward.z, -outward.x)), delta.y);
    return pane.w * SAMPLE_TEXTURE2D_LOD(_CityPaneBake, sampler_LinearClamp, uv * _CityPaneTint.w + .5, 0).r;
}

half3 CityBakedIrradiance(float3 positionWS, half3 normalWS, float index)
{
    if (index < .5) return 0;
    return _CityPaneTint.rgb * (CityPaneDiffuse(positionWS, normalWS, int2(0, index)) +
                                CityPaneDiffuse(positionWS, normalWS, int2(2, index)));
}
