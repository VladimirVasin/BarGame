Shader "Hidden/BarPromenade/SceneComposite"
{
    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Opaque"
        }

        ZWrite Off
        ZTest Always
        Cull Off

        Pass
        {
            Name "NativeComposite"
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment FragNative
            #include "SceneComposite.hlsl"

            float4 FragNative(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float halfBar = (1.0 - _SceneAspectFraction) * 0.5;
                if (input.texcoord.x < halfBar || input.texcoord.x > 1.0 - halfBar)
                    return float4(0.0, 0.0, 0.0, 1.0);
                float2 targetUv = input.texcoord;
                targetUv.x = (targetUv.x - halfBar) / _SceneAspectFraction;
                float4 color = SampleSceneComposite(targetUv, true);
                return color;
            }
            ENDHLSL
        }

        Pass
        {
            Name "NativePresentation"
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment FragNativePresentation
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            float _SceneAspectFraction, _ArrivalDarkness, _EyeClosure;

            float4 FragNativePresentation(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float halfBar = (1.0 - _SceneAspectFraction) * 0.5;
                if (input.texcoord.x < halfBar || input.texcoord.x > 1.0 - halfBar)
                    return float4(0.0, 0.0, 0.0, 1.0);
                float4 color = SAMPLE_TEXTURE2D_X_LOD(
                    _BlitTexture, sampler_LinearClamp, input.texcoord, 0.0);
                if (_EyeClosure > 0.0)
                {
                    float2 uv = input.texcoord;
                    #if UNITY_UV_STARTS_AT_TOP
                        uv.y = 1.0 - uv.y;
                    #endif
                    float x = uv.x * 2.0 - 1.0;
                    float bow = .14 * (1.0 - x*x) + .012 * sin(8.0*x);
                    float shutter = (1.0 - bow) * _EyeClosure * (1.0 + .24 * _EyeClosure);
                    float opening = min(1.0 - uv.y - .72 * shutter, uv.y - .28 * shutter);
                    color.rgb *= smoothstep(0.0, .034 * _EyeClosure, opening) * (1.0 - step(.999, _EyeClosure));
                }
                if (_ArrivalDarkness > 0.0)
                {
                    // Measure a circle in output pixels, up to the corner of the visible frame.
                    float2 size = _ScaledScreenParams.xy;
                    float radius = length((input.texcoord-.5)*size) / length(.5*size*float2(_SceneAspectFraction,1));
                    float front = (1.0-_ArrivalDarkness)*1.38;
                    color.rgb *= smoothstep(0.0,.38,front-radius);
                }
                return color;
            }
            ENDHLSL
        }

        // The light mask follows the same optics, but never the perceptual
        // colour grade: grading it would tint and amplify halation twice.
        Pass
        {
            Name "NativeLightSourceLens"
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment FragLightSourceLens
            #include "SceneComposite.hlsl"

            float4 FragLightSourceLens(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float halfBar = (1.0 - _SceneAspectFraction) * 0.5;
                if (input.texcoord.x < halfBar || input.texcoord.x > 1.0 - halfBar)
                    return float4(0.0, 0.0, 0.0, 1.0);
                float2 targetUv = input.texcoord;
                targetUv.x = (targetUv.x - halfBar) / _SceneAspectFraction;
                return SampleSceneComposite(targetUv, false);
            }
            ENDHLSL
        }
        Pass
        {
            Name "BlackoutColourReduction"
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment FragReduce
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            float _SceneAspectFraction;

            half4 FragReduce(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                float2 d = fwidth(uv) * .25;
                float halfBar = .5 * (1.0 - _SceneAspectFraction);
                float2 lo = float2(halfBar, 0), hi = float2(1.0 - halfBar, 1);
                return .25h * (
                    SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, clamp(uv - d, lo, hi), 0) +
                    SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, clamp(uv + d, lo, hi), 0) +
                    SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, clamp(uv + float2(d.x,-d.y), lo, hi), 0) +
                    SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, clamp(uv + float2(-d.x,d.y), lo, hi), 0));
            }
            ENDHLSL
        }
    }

    Fallback Off
}
