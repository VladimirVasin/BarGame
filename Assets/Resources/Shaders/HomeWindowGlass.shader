Shader "Bar Promenade/Home Window Glass"
{
    Properties
    {
        _BaseColor("Glass Tint", Color) =
            (0.34, 0.48, 0.56, 0.20)
        [NoScaleOffset] _BaseMap("Pane Detail (A)", 2D) = "white" {}
        [HideInInspector] _PaneWeather("Rain, flash, lane seed", Vector) = (0,0,0,0)
        [HideInInspector] _PaneDetail("Authored Pane", Float) = 0
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent"
            "RenderType" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "HomeWindowGlass"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex GlassVertex
            #pragma fragment GlassFragment
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half _PaneDetail;
                float4 _PaneWeather;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
                half fogFactor : TEXCOORD3;
                float2 pane : TEXCOORD4;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings GlassVertex(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                VertexPositionInputs positionInputs =
                    GetVertexPositionInputs(input.positionOS.xyz);
                VertexNormalInputs normalInputs =
                    GetVertexNormalInputs(input.normalOS);
                output.positionCS = positionInputs.positionCS;
                output.positionWS = positionInputs.positionWS;
                output.normalWS = normalInputs.normalWS;
                output.uv = input.uv;
                // Metres on the leaf, so a fold carries both the bead and its wake.
                output.pane = input.positionOS.zy * float2(
                    length(TransformObjectToWorldDir(float3(0,0,1), false)),
                    length(TransformObjectToWorldDir(float3(0,1,0), false)));
                float viewZ =
                    -TransformWorldToView(positionInputs.positionWS).z;
                output.fogFactor = ComputeFogFactorZ0ToFar(
                    max(viewZ - _ProjectionParams.y, 0));
                return output;
            }

            float PaneHash(float value)
            {
                float p = frac(value * .1031);
                p *= p + 33.33;
                return frac(p * (p + p));
            }

            // Each track has its own slope and bends, fixed to the glass.
            // A trickle slows at a pinning point, then releases under its weight.
            half3 Runoff(float2 pane, float rain)
            {
                float pixel = max(.00035, .5 * fwidth(pane.x));
                float x = pane.x * 23.0 + _PaneWeather.z;
                float lane = floor(x);
                float rate = PaneHash(lane + 17.0);
                float bend = PaneHash(lane + 45.0);
                float phase = PaneHash(lane + 73.0);
                float period = .26 + .20 * bend;
                float laneTime = _Time.y * (.20 + rate * rate * .95) + phase * 7.0;
                float cycle = frac(laneTime);
                float release = smoothstep(.18 + .32 * bend, .91, cycle);
                // Integral numbers of cycles keep the track continuous on wrap.
                float travel = floor(laneTime) + lerp(cycle, release, .94);
                float y = pane.y / period + travel + phase;
                float key = lane * 19.0 + floor(y) * 37.0;
                float amount = saturate((rain - (.28 * rate + .72 * PaneHash(key + 3.0))) * 9.0 + .55);
                float bendY = pane.y * (12.0 + 21.0 * bend) + lane;
                float curve = sin(bendY) * .0045 + sin(bendY * 2.61 + phase) * .0014;
                float dx = (frac(x) - .31 - .38 * PaneHash(key + 51.0)) / 23.0 + curve;
                float dy = (frac(y) - .10 - .28 * PaneHash(key + 7.0)) * period;
                float radius = .0024 + .0020 * PaneHash(key + 91.0) + .0008 * rate;
                float running = release * (1.0 - release) * 4.0;
                float d = length(float2(dx, dy * (.88 - .42 * running)));
                float bead = saturate(.5 + (radius - d) / pixel) * saturate(radius * 2.0 / pixel);
                float tail = saturate(1.0 - abs(dx) / (.0015 + pixel)) * saturate(.002 / pixel);
                tail *= step(0.0, dy) * saturate(1.0 - dy / (.025 + .075 * rain + .059 * running));

                // Smaller beads cling between tracks. Their highlights fade
                // when a running drop sweeps across them.
                float2 grid = pane * float2(49.0, 41.0) + _PaneWeather.z;
                float id = dot(floor(grid), float2(13.0, 71.0));
                float2 centre = .16 + .68 * float2(PaneHash(id), PaneHash(id + 8.0));
                float size = .0006 + .0013 * PaneHash(id + 33.0);
                float mist = saturate(.5 + (size - length((frac(grid) - centre) / float2(49,41))) / pixel);
                mist *= saturate(size / pixel) * saturate(rain * 1.8 - PaneHash(id + 102.0) * 2.0);
                float glint = saturate(.48 - .5 * dy / radius + .32 * dx / radius);
                return half3(bead * amount, tail * amount, glint * bead * amount + mist * .35);
            }

            half4 GlassFragment(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                half3 viewDirection =
                    GetWorldSpaceNormalizeViewDir(input.positionWS);
                half facing = saturate(abs(dot(
                    normalize(input.normalWS),
                    viewDirection)));
                half edgeHighlight =
                    pow(1.0h - facing, 2.0h);
                half grime =
                    sin(input.uv.x * 31.0h +
                        input.uv.y * 17.0h) *
                    0.5h + 0.5h;
                half3 color =
                    _BaseColor.rgb *
                    lerp(0.82h, 1.18h, edgeHighlight);
                // The cafe sheet encodes the wiped centre at 48/255 and
                // deposits in alpha. Keep the people behind the glass visible.
                [branch] if (_PaneDetail > 0.5h)
                {
                    half coating = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).a;
                    half deposit = saturate((coating - 48.0h / 255.0h) * 2.6h);
                    grime = deposit * 3.2h;
                    color *= 1.0h + deposit * (0.11h + 0.07h * edgeHighlight);
                }
                half alpha =
                    saturate(
                        _BaseColor.a +
                        edgeHighlight * 0.10h +
                        grime * 0.025h);
                // Other glass that uses this shader keeps its dry finish.
                [branch] if (_PaneWeather.x > 0.0 && _BaseColor.a < .9h)
                {
                    half3 water = Runoff(input.pane, _PaneWeather.x);
                    half flash = _PaneWeather.y;
                    color = lerp(color, half3(.11h, .17h, .19h), water.x);
                    color += half3(.60h, .68h, .72h) * water.z;
                    color += half3(.61h, .74h, 1.0h) * flash;
                    alpha = saturate(alpha + water.x * .42h + water.y * .19h + water.z * .21h + flash * .23h);
                }
                return half4(MixFog(color, input.fogFactor), alpha);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
