Shader "Hidden/BarPromenade/CityRoadHistory"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "PackOpaqueRoadHistory"
            ZTest Always ZWrite Off Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment PackHistory
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            TEXTURE2D_X_FLOAT(_CityRoadDepth);
            float _CityRoadDepthFlip;

            half4 PackHistory(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                float2 depthUv = float2(uv.x, _CityRoadDepthFlip > .5 ? 1 - uv.y : uv.y);
                float raw = SAMPLE_TEXTURE2D_X_LOD(_CityRoadDepth, sampler_PointClamp, depthUv, 0).r;
                if (raw == UNITY_RAW_FAR_CLIP_VALUE) return 0;
                // Keep colour and depth at the same sample. Filtering happens
                // after intersection, where we can reject foreground edges.
                float3 radiance = SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_PointClamp, uv, 0).rgb;
                radiance *= 8.0 / max(8.0, Max3(radiance.r, radiance.g, radiance.b));
                if (AnyIsNaN(radiance) || AnyIsInf(radiance)) return 0;
                return half4(radiance, LinearEyeDepth(raw, _ZBufferParams));
            }
            ENDHLSL
        }
    }
}
