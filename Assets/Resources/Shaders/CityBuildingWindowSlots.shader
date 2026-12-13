Shader "Bar Promenade/City Building Window Slots"
{
    Properties
    {
        [MainTexture][NoScaleOffset] _BaseMap("Window Atlas", 2D) = "white" {}
        _OffColor("Unlit Glass", Color) = (0.025, 0.035, 0.04, 1)
        _DayColor("Day Glass", Color) = (0.045, 0.055, 0.062, 1)
        _WarmColor("Street Lamp Light", Color) = (1.0, 0.72, 0.42, 1)
        _EmissionStrength("Emission Strength", Range(0, 2)) = 0.48
        [HideInInspector] _OpenBalconyPane("Open balcony pane", Float) = 0
        [HideInInspector] _BalconyLeafState("Hinged leaf window state", Float) = -1
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Geometry"
            "RenderType" = "Opaque"
            "RenderPipeline" = "UniversalPipeline"
        }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            Cull Back
            ZWrite On
            ZTest LEqual

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex WindowVertex
            #pragma fragment WindowFragment
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "CityValleyFog.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            CBUFFER_START(UnityPerMaterial)
                half4 _OffColor;
                half4 _DayColor;
                half4 _WarmColor;
                half _EmissionStrength;
                float _OpenBalconyPane;
                float _BalconyLeafState;
                float4 _BaseMap_TexelSize;
            CBUFFER_END

            float _CityWindowFixtureFactor;
            float _CityBuildingWindowStates[64];
            float4 _CityWind;
            #define CITY_WINDOW_SLOT_DIVISOR 256.0

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 paneUv : TEXCOORD0;
                float2 slotUv : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                half fogFactor : TEXCOORD2;
                float2 paneUv : TEXCOORD3;
                nointerpolation float encodedState : TEXCOORD4;
                nointerpolation float draft : TEXCOORD5;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings WindowVertex(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                VertexPositionInputs positionInputs =
                    GetVertexPositionInputs(input.positionOS.xyz);
                VertexNormalInputs normalInputs =
                    GetVertexNormalInputs(input.normalOS);
                int slot = clamp(
                    (int)floor(
                        input.slotUv.x * CITY_WINDOW_SLOT_DIVISOR),
                    0,
                    63);
                // The serialized facade is closed by default. Move only this pane
                // out of the opening while the resident operates the hinged leaf.
                output.positionCS = slot + 1 == (int)_OpenBalconyPane
                    ? float4(2, 2, 2, 1) : positionInputs.positionCS;
                output.positionWS = positionInputs.positionWS;
                output.normalWS = normalInputs.normalWS;
                output.fogFactor = ComputeFogFactor(
                    positionInputs.positionCS.z);
                output.paneUv = input.paneUv;
                // Door slot is immediately followed by its own kitchen pane.
                output.draft = _OpenBalconyPane > 0 && slot == (int)_OpenBalconyPane ?
                    _CityWind.z * sin(_CityWind.w * 3.2 + slot) : 0;
                output.encodedState = _BalconyLeafState >= 0 ? _BalconyLeafState : _CityBuildingWindowStates[slot];
                return output;
            }

            half4 WindowFragment(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                int encoded = (int)round(input.encodedState);
                int family = encoded / 4;
                int variant = encoded - family * 4;
                half variantFactor =
                    0.88h + ((half)variant) * 0.04h;
                half fixture = saturate(_CityWindowFixtureFactor);
                half3 litColor = _WarmColor.rgb;
                half3 glass = family == 0
                    ? _OffColor.rgb * variantFactor
                    : lerp(
                        _DayColor.rgb,
                        litColor * variantFactor,
                        fixture);
                half2 tileOrigin = half2(
                    (variant & 1) * 0.5h,
                    ((variant >> 1) & 1) * 0.5h);
                half2 texel = (half2)_BaseMap_TexelSize.xy;
                half2 atlasUv = tileOrigin + texel * 0.5h +
                    saturate(input.paneUv) * (0.5h - texel);
                half3 panePattern = SAMPLE_TEXTURE2D(
                    _BaseMap,
                    sampler_BaseMap,
                    atlasUv).rgb;
                half2 edge = min(input.paneUv, 1.0h - input.paneUv);
                half bevel = 1.0h - smoothstep(.046h, .132h, min(edge.x, edge.y));
                half film = saturate(.14h * variant + .45h * bevel);
                // Parallax is confined to a second layer behind the fixed sash.
                float3 eye = GetWorldSpaceNormalizeViewDir(input.positionWS);
                float3 across = cross(float3(0,1,0), input.normalWS);
                float2 room = input.paneUv + float2(dot(eye, across), eye.y) * (.06 + .027 * variant);
                room.x += input.draft * .052 * (1 - saturate(input.paneUv.y));
                half drape = 1.0h - smoothstep(.06h, .23h + .055h * variant,
                    (variant & 1) == 0 ? room.x : 1.0 - room.x);
                half recess = 1.0h - .21h * bevel - .19h * drape;
                glass *= panePattern * recess * lerp(1.0h, 1.09h, film);
                // The atlas contains painted sash and curtain shadows, but
                // the whole authored glass pane is luminous. Actual separate
                // frame geometry stays dark and still occludes the room light.
                half paneLuminance = dot(panePattern,
                    half3(0.2126h, 0.7152h, 0.0722h));
                half paneEmission = lerp(0.72h, 1.0h,
                    saturate(paneLuminance));

                InputData inputData = (InputData)0;
                inputData.positionWS = input.positionWS;
                inputData.positionCS = input.positionCS;
                inputData.normalWS = NormalizeNormalPerPixel(
                    input.normalWS);
                inputData.viewDirectionWS =
                    GetWorldSpaceNormalizeViewDir(input.positionWS);
                inputData.shadowCoord =
                    TransformWorldToShadowCoord(input.positionWS);
                inputData.fogCoord = input.fogFactor;
                inputData.vertexLighting = half3(0.0h, 0.0h, 0.0h);
                inputData.bakedGI = SampleSH(inputData.normalWS);
                inputData.normalizedScreenSpaceUV =
                    GetNormalizedScreenSpaceUV(input.positionCS);
                inputData.shadowMask = half4(1.0h, 1.0h, 1.0h, 1.0h);

                SurfaceData surface = (SurfaceData)0;
                surface.albedo = glass;
                surface.specular = half3(0.28h, 0.28h, 0.28h);
                surface.metallic = 0.05h;
                surface.smoothness = .69h - .23h * film;
                surface.normalTS = half3(0.0h, 0.0h, 1.0h);
                surface.emission = family == 0
                    ? half3(0.0h, 0.0h, 0.0h)
                    : litColor * paneEmission * variantFactor * recess *
                      (fixture * _EmissionStrength);
                surface.occlusion = 1.0h;
                surface.alpha = 1.0h;

                half4 color = UniversalFragmentPBR(inputData, surface);
                color.rgb = MixFog(color.rgb, CityValleyFogFactor(inputData.fogCoord, input.positionWS.y));
                color.a = 1.0h;
                return color;
            }
            ENDHLSL
        }
    }

    FallBack Off
}
