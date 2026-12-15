Shader "Bar Promenade/City East Distance"
{
    Properties
    {
        _HazeColor("Area Haze", Color) = (0.330, 0.380, 0.355, 1)
        _Tint("Surface", Color) = (0.12, 0.15, 0.14, 1)
        _Role("Panorama Surface Role", Float) = 0
        _DepthBandMeters("Far Depth Band (Metres)", Float) = 0.20
        _DepthWrite("Opaque Panorama Depth", Float) = 1
        [HideInInspector] _StreetSkyline("Project inside street radius", Float) = 0
        _ViewDirection("View Hemisphere", Vector) = (1, 0, 0, 0)
        _Visibility("Area Visibility", Range(0, 1)) = 1
        _CheckpointView("Checkpoint XZ / Full / Hidden Distance", Vector) = (0, 0, 0, 0)
        [HideInInspector] _YardEdge("City terrain boundary X", Float) = 0
        [HideInInspector] _WallView("Frontage and inland fade", Vector) = (0,0,0,0)
        _ViewpointEyeY("Viewpoint Eye Height", Float) = 0
        [HideInInspector] _EastHillView("Eastern Hillside", Vector) = (0, 0, 0, 0)
        [HideInInspector] _QuarterView("Joined upper streets", Vector) = (0, 0, 0, 0)
        [HideInInspector] _WestHillView("Western Hillside", Vector) = (0, 0, 0, 0)
        [HideInInspector] _ValleyViewZ("Coast and cemetery handoff Z ranges", Vector) = (0, 0, 0, 0)
        _RockMap("Shared Weathered Stone", 2D) = "gray" {}
        _RoadMap("Shared Asphalt", 2D) = "gray" {}
    }
    SubShader
    {
        Tags { "Queue"="Transparent-80" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" }
        Pass
        {
            Name "EastDistance"
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite [_DepthWrite]
            ZTest LEqual
            Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex DistanceVertex
            #pragma fragment DistanceFragment
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "CitySkyFill.hlsl"

            TEXTURE2D(_RockMap); SAMPLER(sampler_RockMap);
            TEXTURE2D(_RoadMap); SAMPLER(sampler_RoadMap);
            CBUFFER_START(UnityPerMaterial)
                half4 _HazeColor;
                half4 _Tint;
                float _Role;
                float _DepthBandMeters;
                float _DepthWrite;
                float _StreetSkyline;
                float4 _ViewDirection;
                float _Visibility;
                float4 _CheckpointView;
                float _ViewpointEyeY;
                float _YardEdge;
                float4 _WallView;
                float4 _EastHillView;
                float4 _WestHillView;
                float4 _QuarterView;
                float4 _ValleyViewZ;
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
                float2 uv : TEXCOORD0;
                float3 world : TEXCOORD1;
                float3 normal : TEXCOORD2;
                half panoramaAlpha : TEXCOORD3;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            half HillsideCoverage(float4 zone)
            {
                if (zone.w <= 0) return 0;
                float2 camera = _WorldSpaceCameraPos.xz;
                float inside = min(zone.z - camera.y,
                    min(camera.x - zone.x, zone.y - camera.x));
                return (half)smoothstep(0.0, zone.w, inside);
            }

            Varyings DistanceVertex(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                float3 world = TransformObjectToWorld(input.positionOS.xyz);
                // Keep the distant basin in the cliff view. From the low street,
                // bring the skyline, windows and their glow forward as one group
                // so the broken upper floors clear the outer return of the wall.
                if (_StreetSkyline > .5)
                    world.x = lerp(_CheckpointView.x, world.x, .44);
                float4 clipPosition = TransformWorldToHClip(world);
                // Keep true perspective W. A radial vertex warp also distorted
                // interpolation across broad terrain faces.
                // Only the final 20 cm of camera depth is used by the panorama.
                // Source depth orders its surfaces; nearer world depth wins.
                if (_DepthBandMeters > 0)
                {
                    float4 band = mul(UNITY_MATRIX_P,
                        float4(0, 0, -(_ProjectionParams.z - _DepthBandMeters), 1));
                    float sourceDepth = max(0.01, -TransformWorldToView(world).z);
                    float fraction = 300.0 / (300.0 + sourceDepth);
                    #if UNITY_REVERSED_Z
                        clipPosition.z = clipPosition.w * (band.z / band.w) * fraction;
                    #else
                        clipPosition.z = clipPosition.w * (1.0 -
                            (1.0 - band.z / band.w) * fraction);
                    #endif
                }
                output.panoramaAlpha = 1.0h - max(HillsideCoverage(_QuarterView), max(HillsideCoverage(_EastHillView), HillsideCoverage(_WestHillView)));
                if (_ValleyViewZ.y > _ValleyViewZ.x)
                    output.panoramaAlpha *= 1.0h - smoothstep(_ValleyViewZ.x, _ValleyViewZ.y, _WorldSpaceCameraPos.z);
                if (_ValleyViewZ.w > _ValleyViewZ.z)
                    output.panoramaAlpha *= smoothstep(_ValleyViewZ.z, _ValleyViewZ.w, _WorldSpaceCameraPos.z);
                output.positionCS = clipPosition;
                output.uv = input.uv;
                output.world = world;
                output.normal = TransformObjectToWorldNormal(input.normalOS);
                return output;
            }

            half4 DistanceFragment(Varyings input, out float depth : SV_Depth) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                clip(input.panoramaAlpha - 0.0001h);
                float3 ray = input.world - _WorldSpaceCameraPos;
                clip(dot(ray, _ViewDirection.xyz));
                float d = length(ray);
                depth = input.positionCS.z;
                if (_StreetSkyline > .5)
                {
                    // Preserve the authored bearing and source depth order in the last 20 cm of the street sphere.
                    float cosView = dot(ray / max(d, .001), GetViewForwardDir());
                    float radius = _ProjectionParams.z - _DepthBandMeters * (300.0 / (300.0 + d));
                    float eyeDepth = radius * max(cosView, .001);
                    depth = saturate((rcp(eyeDepth) - _ZBufferParams.w) / _ZBufferParams.z);
                }
                half3 normal = normalize(input.normal);
                half cityVisibility = 1.0h;
                if (_CheckpointView.w > 0)
                {
                    float horizontal = distance(_WorldSpaceCameraPos.xz, _CheckpointView.xy);
                    cityVisibility = (1 - smoothstep(_CheckpointView.z, _CheckpointView.w, horizontal)) *
                        (1 - smoothstep(3.0, 6.0, abs(_WorldSpaceCameraPos.y - _ViewpointEyeY)));
                    // Off-axis roofline on the lower street only. Physical wall
                    // depth removes the lower storeys. The cliff has no frontage.
                    if (_WallView.w > 0)
                    {
                        float z = _WorldSpaceCameraPos.z;
                        float frontage = smoothstep(_WallView.x, _WallView.x + 10, z)
                            * (1 - smoothstep(_WallView.y - 46, _WallView.y - 12, z));
                        float lateral = abs(_WorldSpaceCameraPos.x - _CheckpointView.x);
                        float shore = 1 - smoothstep(_WallView.z, _WallView.w, lateral);
                        cityVisibility = max(cityVisibility, 0.68 * frontage * shore);
                    }
                    clip(cityVisibility - 0.0001h);
                }
                half rangeFade = 1.0h;
                if (_DepthBandMeters <= 0)
                {
                    clip(_ProjectionParams.z - d);
                    rangeFade = 1 - smoothstep(_ProjectionParams.z - 9.0, _ProjectionParams.z, d);
                }
                if (_Role > 13.5)
                {
                    // Both the lens haze and the pool use source-space depth,
                    // just like their mast and road. Ordinary particle halos
                    // would be clipped at 48 m or appear over nearer slopes.
                    float2 centered = input.uv * 2.0 - 1.0;
                    float radius = dot(centered, centered);
                    float soft = exp(-radius * 4.5) * (1.0 - smoothstep(0.55, 1.0, radius));
                    float reach = exp(-d / (_Role > 14.5 ? 1100.0 : 2400.0));
                    float alpha = soft * reach * (_Role > 14.5 ? 0.23 : 0.12);
                    return half4(_Tint.rgb, alpha * rangeFade * _Visibility * input.panoramaAlpha);
                }
                if (_Role > 4.5 && _Role < 5.5)
                {
                    // Broad light pollution in the existing haze: overlapping
                    // district pools, with no bright strip, pulsing or new fog.
                    // Density is authored-space, so it cannot swim with a turn.
                    float x = input.uv.x * 2.0 - 1.0;
                    float height = saturate(input.uv.y);
                    float centre = exp(-pow((x + 0.07) / 0.42, 2.0));
                    float west = exp(-pow((x + 0.53) / 0.24, 2.0));
                    float east = exp(-pow((x - 0.46) / 0.31, 2.0));
                    float pools = centre + west * 0.34 + east * 0.47;
                    float sides = smoothstep(0.0, 0.13, input.uv.x) *
                        (1.0 - smoothstep(0.87, 1.0, input.uv.x));
                    float rise = smoothstep(0.0, 0.15, height);
                    float ceiling = pow(1.0 - height, 2.2);
                    float grain = 0.90 + 0.065 * sin(x * 18.0 + height * 9.0) +
                        0.035 * sin(x * 31.0 - height * 16.0);
                    float density = pools * sides * rise * ceiling * grain;
                    return half4(_Tint.rgb, saturate(density * 0.42) * _Visibility * cityVisibility * input.panoramaAlpha);
                }

                half3 surface = _Tint.rgb;
                half visibility;
                if (_Role > 12.5)
                {
                    visibility = 0.28h * exp(-d / 2400.0);
                }
                else if (_Role > 11.5)
                {
                    float fogFactor = d * unity_FogParams.x;
                    visibility = exp2(-fogFactor * fogFactor) +
                        0.22h * smoothstep(35.0, 130.0, d) * exp(-d / 850.0);
                }
                else if (_Role > 9.5)
                {
                    // Emissive lenses face along the car. No realtime Light.
                    half facing = saturate(dot(normal, normalize(-ray)));
                    visibility = (0.22h + 0.60h * facing) * exp(-d / 2600.0);
                }
                else if (_Role > 7.5)
                {
                    visibility = 0.48h * exp(-d / 3300.0) + 0.06h;
                    surface *= 0.82h + 0.18h * saturate(normal.y);
                }
                else if (_Role > 5.5 || _Role < 0.5)
                {
                    // The valley relief also extends back under the checkpoint.
                    // In City the textured yard owns that ground up to its return.
                    // Never clip the asphalt, its shoulders or the cliff profile.
                    if (_YardEdge > 0) clip(input.world.x - _YardEdge);
                    half slopeLight = 0.62h + 0.62h * saturate(dot(normal,
                        normalize(half3(-0.35h, 0.8h, -0.48h))));
                    float2 rockUv = abs(normal.y) > 0.60h ? input.world.xz / 18.0 :
                        (abs(normal.x) > abs(normal.z) ? input.world.zy : input.world.xy) / 18.0;
                    half grain = SAMPLE_TEXTURE2D(_RockMap, sampler_RockMap, rockUv).r;
                    half grainStrength = 0.28h * exp(-d / 700.0);
                    surface *= slopeLight * lerp(1.0h, 0.65h + grain, grainStrength);
                    visibility = 0.28h * exp(-d / 2300.0) + 0.035h;
                }
                else if (_Role > 3.5)
                {
                    // Constant warm rooms, softened into the same shared haze.
                    visibility = 0.32h;
                }
                else if (_Role > 2.5)
                {
                    half height = smoothstep(0.02h, 0.95h, saturate(input.uv.y));
                    half nearRank = 1 - smoothstep(2200, 6500, d / (_StreetSkyline > .5 ? .44 : 1));
                    visibility = lerp(0.09h, 0.3h, height) + nearRank * 0.23h;
                    // Foundation haze is continuous across surviving floor slabs.
                    float2 courses = input.world.zy / float2(11.0, 9.5);
                    float2 aa = max(fwidth(courses), 0.001);
                    float2 pane = 1 - smoothstep(0.26 - aa, 0.26 + aa, abs(frac(courses) - .5));
                    half apertures = pane.x * pane.y * saturate(1.2 - max(aa.x, aa.y)) * abs(normal.x);
                    surface *= (0.81h + 0.38h * abs(normal.z) + .25h * saturate(normal.y))
                        * (1 - apertures * 0.72h * nearRank);
                }
                else
                {
                    // The first decorative metres meet the real asphalt in
                    // its existing fog. Material detail and paint dissolve
                    // continuously into the broad distant road ribbon.
                    // Use the active Exp2 density so the authored road joins
                    // the ordinary road through the same air after fog tuning.
                    float fogFactor = d * unity_FogParams.x;
                    half nearVisibility = exp2(-fogFactor * fogFactor);
                    half distantVisibility = (_Role > 1.5 ? 0.50h : 0.24h) * exp(-d / 3000.0) + 0.045h;
                    visibility = max(nearVisibility,
                        distantVisibility * (_Role > 1.5 ? smoothstep(32.0, 100.0, d) : smoothstep(35.0, 160.0, d)));
                    if (_Role > 1.5)
                    {
                        half grain = SAMPLE_TEXTURE2D(_RoadMap, sampler_RoadMap,
                            float2(input.uv.y, input.uv.x * 6.0) / 12.0).r;
                        surface *= lerp(1.0h, 0.65h + grain, exp(-d / 180.0));
                        float u = input.uv.x;
                        float aa = max(fwidth(u), 0.001);
                        float centre = 1.0 - smoothstep(0.012, 0.012 + aa, abs(u - 0.5));
                        float edges = 1.0 - smoothstep(0.012, 0.012 + aa,
                            min(abs(u - 0.055), abs(u - 0.945)));
                        float dash = 1.0 - smoothstep(0.42, 0.46, frac(input.uv.y / 6.0));
                        float paint = max(edges, centre * dash) * exp(-d / 450.0);
                        surface = lerp(surface, half3(0.55, 0.54, 0.41), paint);
                    }
                }
                // Match the dense foreground fog just above the rear concrete
                // coping. Keep the roof silhouette above it in clearer air.
                if (_StreetSkyline > .5)
                    visibility *= lerp(.08, 1, smoothstep(.008, .127, ray.y / max(d, .001)));
                // Opaque skyline/window depth remains coherent while their
                // contrast melts into haze. Alpha/discard would reveal distant
                // surfaces through buildings or pop them at the outer bound.
                bool emissive = (_Role >= 4 && _Role <= 5) || (_Role >= 10 && _Role <= 11) || _Role >= 13;
                surface *= emissive ? 1.0h : CitySkyFill();
                half3 haze = _DepthBandMeters > 0 ? _HazeColor.rgb * CitySkyFill() : unity_FogColor.rgb;
                return half4(lerp(haze, surface, visibility * rangeFade * _Visibility), input.panoramaAlpha * cityVisibility);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
