Shader "Bar Promenade/Opening Nightmare Fold"
{
    Properties { _Fold("Strength, stride, fall, envelope", Vector) = (0,0,0,0) }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        ZWrite Off ZTest Always Cull Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FoldFragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            float4 _Fold;
            half4 FoldFragment(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                float depth = LinearEyeDepth(SampleSceneDepth(uv), _ZBufferParams);
                float2 radial = uv - 0.5;
                float peripheral = smoothstep(0.045, 0.40, length(radial));
                float moving = smoothstep(0.85, 5.5, depth) * peripheral;
                float pleat = sin(log2(1.0 + min(depth, 80.0)) * 2.7 - _Fold.y * 0.63);
                float2 warped = radial * (1.0 + moving * pleat * _Fold.x * 0.40);
                warped.y += moving * _Fold.x * (0.025 + 0.075 * _Fold.z) *
                    sin(radial.x * 7.0 + pleat + _Fold.y * 0.28);
                half3 color = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, saturate(0.5 + warped)).rgb;
                // A second, opposing fold pulls a narrow oxide-green print from far edges.
                // The near hand, handle and undistorted core remain registered.
                float split = moving * _Fold.x * _Fold.w;
                float2 printUV = saturate(0.5 + warped - radial * (0.055 * pleat * split));
                half3 printColor = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, printUV).rgb;
                color.gb = lerp(color.gb, printColor.gb, 0.7 * split);
                half luma = dot(color, half3(0.25, 0.62, 0.13));
                half3 cold = lerp(color, luma * half3(0.74, 0.88, 0.85), 0.53);
                // Warm window glass survives the cold adaptation of the street.
                float amber = saturate((color.r - color.b) * 2.2);
                cold = lerp(cold, color, amber);
                float aerial = smoothstep(7.0, 48.0, depth) * (1.0 - _Fold.z);
                cold = lerp(cold, half3(0.19, 0.222, 0.216), aerial * 0.84);
                return half4(lerp(color, cold, _Fold.w), 1);
            }
            ENDHLSL
        }
    }
}
