Shader "Bar Promenade/Balcony Breath Volume"
{
    Properties
    {
        [HideInInspector] _OutdoorFogDensityNoise("Volume density", 3D) = "" {}
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Cull Front
            ZWrite Off
            ZTest LEqual
            Blend One OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex SmokeVertex
            #pragma fragment SmokeFragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "OutdoorFogDensity.hlsl"
            #include "CitySkyFill.hlsl"

            static const float HeightStretch = 1.22;

            struct Attributes
            {
                float3 positionOS : POSITION;
                half4 color : COLOR;
                float3 centerOS : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float4 centerAndRadius : TEXCOORD1;
                half4 color : COLOR;
            };

            Varyings SmokeVertex(Attributes input)
            {
                Varyings output;
                float3 center = TransformObjectToWorld(input.centerOS);
                float3 outward = TransformObjectToWorld(input.positionOS) - center;
                float radius = max(.001, length(outward));
                output.centerAndRadius = float4(center, rcp(radius));
                outward.y *= HeightStretch;
                output.positionWS = center + outward * 1.025;
                output.positionCS = TransformWorldToHClip(output.positionWS);
                float nearDepth = max(_ProjectionParams.y, -TransformWorldToView(center).z - radius * HeightStretch);
                float4 nearCS = mul(UNITY_MATRIX_P, float4(0, 0, -nearDepth, 1));
                output.positionCS.z = nearCS.z / nearCS.w * output.positionCS.w;
                output.color = input.color;
                return output;
            }

            half4 SmokeFragment(Varyings input) : SV_Target
            {
                float3 eye = GetCameraPositionWS();
                float3 ray = normalize(input.positionWS - eye);
                float3 metric = float3(1, rcp(HeightStretch), 1) * input.centerAndRadius.w;
                float3 origin = (eye - input.centerAndRadius.xyz) * metric;
                float3 direction = ray * metric;
                float speedSq = dot(direction, direction);
                float middle = -dot(origin, direction) / speedSq;
                float3 nearest = origin + direction * middle;
                float core = 1 - dot(nearest, nearest);
                clip(core);
                float halfChord = sqrt(max(0, core) / speedSq);
                float rawDepth = SampleSceneDepth(GetNormalizedScreenSpaceUV(input.positionCS));
                float depth = LinearEyeDepth(rawDepth, _ZBufferParams) / max(.001, dot(ray, GetViewForwardDir()));
                float entry = max(.012, middle - halfChord);
                float leave = min(depth, middle + halfChord);
                clip(leave - entry - .0005);

                const int SampleCount = 6;
                float interval = (leave - entry) / SampleCount;
                float opacity = 0;
                float radiance = 0;
                [unroll] for (int sampleIndex = 0; sampleIndex < SampleCount; sampleIndex++)
                {
                    float at = entry + (sampleIndex + .5) * interval;
                    float3 local = origin + direction * at;
                    float3 world = eye + ray * at;
                    float3 folds = world * float3(4.6, 7.2, 4.6) + local * .13 - _Time.y * float3(.13, .24, .09);
                    float density = SampleOutdoorFogDensity(folds) * saturate(1 - dot(local, local));
                    float absorbed = (1 - exp2(-19 * density * interval * input.color.a)) * (1 - opacity);
                    opacity += absorbed;
                    radiance += absorbed * lerp(.70, 1.14, saturate(local.y * .5 + .5));
                }
                // Pale air takes the exterior fill. The base City haze still
                // determines the background and never fills the lungs/plume.
                half lighting = lerp(.38h, .94h, saturate(CitySkyFill()));
                return half4(input.color.rgb * (lighting * radiance), opacity);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
