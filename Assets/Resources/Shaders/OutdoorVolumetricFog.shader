Shader "Hidden/BarPromenade/Outdoor Volumetric Fog"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        Cull Off ZWrite Off ZTest Always

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
        #include "OutdoorFogDensity.hlsl"

        TEXTURE2D_X_FLOAT(_OutdoorFogDepth);
        TEXTURE2D_X(_OutdoorFogIntegral);
        float4 _OutdoorFogRange;
        float4 _OutdoorFogObserver;
        float4 _OutdoorFogTexelSize;

        float OutdoorRawDepth(float2 uv)
        {
            return SAMPLE_TEXTURE2D_X_LOD(_OutdoorFogDepth, sampler_PointClamp, uv, 0).r;
        }

        float OutdoorFogOpticalDepth(float2 uv, float raw)
        {
            #if !UNITY_REVERSED_Z
                raw = lerp(UNITY_NEAR_CLIP_VALUE, 1, raw);
            #endif
            float3 eye = GetCameraPositionWS();
            float3 endpoint = ComputeWorldSpacePosition(uv, raw, UNITY_MATRIX_I_VP);
            float3 delta = endpoint - eye;
            float distanceToSurface = length(delta);
            float clearRadius = _OutdoorFogRange.x;
            float fullRadius = _OutdoorFogRange.y;
            float farLimit = _OutdoorFogRange.z;
            float leave = min(distanceToSurface, farLimit);
            if (leave <= clearRadius) return 0;

            float3 ray = delta / distanceToSurface;
            float3 observer = _OutdoorFogObserver.xyz;
            float surfaceRange = min(distanceToSurface, distance(endpoint, observer));
            float surfaceWeight = smoothstep(clearRadius + 3.5, fullRadius + 7, surfaceRange);
            if (surfaceWeight <= 0) return 0;

            const int sampleCount = 12;
            float stepLength = (farLimit - clearRadius) / sampleCount;
            float opticalDepth = 0;
            [loop] for (int step = 0; step < sampleCount; step++)
            {
                float start = clearRadius + stepLength * step;
                float segment = min(stepLength, leave - start);
                if (segment <= 0) break;
                float along = start + .5 * segment;
                float3 world = eye + ray * along;
                float nearFade = smoothstep(clearRadius, fullRadius, min(along, distance(world, observer)));
                float farFade = 1 - smoothstep(farLimit * .63, farLimit, along);
                float heightFade = 1 - smoothstep(10, 34, world.y - observer.y);
                // Retain the full distant veil, opening a little separation between
                // the nearest facades and the next row. No change to the clear radius.
                float middle = smoothstep(fullRadius, fullRadius + 5, along) *
                    (1 - smoothstep(fullRadius + 5, fullRadius + 16, along));
                float density = lerp(.10, 1.1, OutdoorFogDensity(world)) * (1 - .18 * middle);
                opticalDepth += segment * density * nearFade * farFade * heightFade;
            }
            return opticalDepth * .023 * surfaceWeight * _OutdoorFogObserver.w;
        }

        float2 OutdoorFogIntegrate(Varyings input) : SV_Target
        {
            UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
            float raw = OutdoorRawDepth(input.texcoord);
            return float2(OutdoorFogOpticalDepth(input.texcoord, raw),
                min(_OutdoorFogRange.z, LinearEyeDepth(raw, _ZBufferParams)));
        }

        float4 OutdoorFogResolve(Varyings input) : SV_Target
        {
            UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
            float2 uv = input.texcoord;
            float raw = OutdoorRawDepth(uv);
            float eyeDepth = min(_OutdoorFogRange.z, LinearEyeDepth(raw, _ZBufferParams));
            float2 pixel = uv * _OutdoorFogTexelSize.zw - .5;
            float2 cell = floor(pixel), fraction = frac(pixel);
            float depthTolerance = max(.12, eyeDepth * .025);
            float total = 0, weights = 0;
            [unroll] for (int y = 0; y < 2; y++)
            {
                [unroll] for (int x = 0; x < 2; x++)
                {
                    float2 tapUv = (cell + float2(x, y) + .5) * _OutdoorFogTexelSize.xy;
                    float2 tap = SAMPLE_TEXTURE2D_X_LOD(_OutdoorFogIntegral, sampler_PointClamp, tapUv, 0).rg;
                    float2 area = lerp(1 - fraction, fraction, float2(x, y));
                    float weight = area.x * area.y * saturate(1 - abs(tap.y - eyeDepth) / depthTolerance);
                    total += tap.x * weight;
                    weights += weight;
                }
            }
            // A thin foreground object can cover all the coarse rays at its edges.
            // Integrate up to that exact surface if its depth has no compatible sample.
            float opticalDepth;
            [branch] if (weights > .0001) opticalDepth = total / weights;
            else opticalDepth = OutdoorFogOpticalDepth(uv, raw);

            float opacity = _OutdoorFogRange.w * (1 - exp2(-2.0 * opticalDepth));
            return float4(unity_FogColor.rgb * (_OutdoorFogFlow.w * opacity), opacity);
        }
        ENDHLSL

        Pass
        {
            Name "Outdoor Fog Integration"
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment OutdoorFogIntegrate
            ENDHLSL
        }

        Pass
        {
            Name "Outdoor Fog Depth Resolve"
            Blend One OneMinusSrcAlpha
            ColorMask RGB
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment OutdoorFogResolve
            ENDHLSL
        }
    }
    Fallback Off
}
