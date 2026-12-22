Shader "Hidden/BarPromenade/CityOpticalSmaa"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        Cull Off ZWrite Off ZTest Always
        HLSLINCLUDE
        #define USE_FULL_PRECISION_BLIT_TEXTURE 1
        #define _SMAA_PRESET_HIGH 1
        #include "Packages/com.unity.render-pipelines.universal/Shaders/PostProcessing/SubpixelMorphologicalAntialiasingBridge.hlsl"
        #include "OpticalDiffusion.hlsl"

        // Evaluate the old intermediate at pixel centres. Applying the
        // non-linear optical curve after filtering would smear bright cores.
        float4 OpticalPixel(float2 uv)
        {
            return ApplyOpticalDiffusion(SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_PointClamp, uv, 0), uv);
        }
        float3 Perceptual(float2 uv)
        {
            return PositivePow(OpticalPixel(uv).rgb, GAMMA_FOR_EDGE_DETECTION);
        }
        float Difference(float3 a, float3 b)
        {
            float3 d = abs(a - b);
            return Max3(d.r, d.g, d.b);
        }
        ENDHLSL

        Pass
        {
            Name "OpticalEdges"
            Stencil { WriteMask 64 Ref 64 Comp Always Pass Replace }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex VertEdge
            #pragma fragment OpticalEdges
            float4 OpticalEdges(VaryingsEdge input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float3 c = Perceptual(input.texcoord);
                float3 left = Perceptual(input.offsets[0].xy);
                float3 top = Perceptual(input.offsets[0].zw);
                float2 localDelta = float2(Difference(c, left), Difference(c, top));
                if (max(localDelta.x, localDelta.y) < SMAA_THRESHOLD) discard;
                float right = Difference(c, Perceptual(input.offsets[1].xy));
                float bottom = Difference(c, Perceptual(input.offsets[1].zw));
                float farLeft = Difference(left, Perceptual(input.offsets[2].xy));
                float farTop = Difference(top, Perceptual(input.offsets[2].zw));
                float contrast = max(Max3(right, bottom, localDelta.x), Max3(farLeft, farTop, localDelta.y));
                float cutoff = max(SMAA_THRESHOLD, contrast / SMAA_LOCAL_CONTRAST_ADAPTATION_FACTOR);
                return float4(step(cutoff, localDelta), 0, 0);
            }
            ENDHLSL
        }
        Pass
        {
            Name "OpticalResolve"
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex VertNeighbor
            #pragma fragment OpticalResolve
            float4 OpticalResolve(VaryingsNeighbor input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                float2 vertical = SAMPLE_TEXTURE2D_X_LOD(_BlendTexture, sampler_LinearClamp, uv, 0).xz;
                float2 positive = float2(
                    SAMPLE_TEXTURE2D_X_LOD(_BlendTexture, sampler_LinearClamp, input.offset.xy, 0).a,
                    SAMPLE_TEXTURE2D_X_LOD(_BlendTexture, sampler_LinearClamp, input.offset.zw, 0).g);
                float2 negative = vertical.yx;
                float4 center = OpticalPixel(uv);
                float2 axis = max(positive, negative);
                [branch] if (max(axis.x, axis.y) == 0) return center;
                bool horizontal = axis.x > axis.y;
                float2 stepUV = horizontal ? float2(_Metrics.x, 0) : float2(0, _Metrics.y);
                float2 weights = horizontal ? float2(positive.x, negative.x) : float2(positive.y, negative.y);
                // Fold both bilinear samples into the exact three pixel
                // coefficients of the selected SMAA neighbourhood.
                float2 factors = weights * weights / (weights.x + weights.y);
                return center + (OpticalPixel(uv + stepUV) - center) * factors.x
                              + (OpticalPixel(uv - stepUV) - center) * factors.y;
            }
            ENDHLSL
        }
    }
    Fallback Off
}
