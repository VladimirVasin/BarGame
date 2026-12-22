#ifndef BP_OPTICAL_DIFFUSION
#define BP_OPTICAL_DIFFUSION
TEXTURE2D_X(_CleanHalationTexture);

// Match the optical headroom of the standalone pass. Keep alpha untouched.
half4 ApplyOpticalDiffusion(half4 image, float2 uv)
{
    half3 glow = SAMPLE_TEXTURE2D_X_LOD(_CleanHalationTexture, sampler_LinearClamp, uv, 0).rgb;
    image.rgb += min(glow * .42h, .145h) * (1.0h - smoothstep(.18h, .96h, image.rgb));
    return image;
}
#endif
