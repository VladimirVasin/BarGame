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
        [HideInInspector] _OpenChorePane("Second hinged leaf", Float) = 0
        [HideInInspector] _CityHouseAddress("Apartment sequence", Float) = 0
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
                float _OpenChorePane;
                float _CityHouseAddress;
                float _BalconyLeafState;
                float4 _BaseMap_TexelSize;
            CBUFFER_END

            float _CityWindowFixtureFactor;
            float _CityGridLoss;
            float _CityBuildingWindowStates[64];
            float4 _CityWind;
            float4 _CityHouseClock; // local seconds, calendar day, daytime, rain
            float4 _WatchUpper, _WatchLower;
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
                nointerpolation float3 roomLife : TEXCOORD6;
                half drawn : TEXCOORD7;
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
                output.positionCS = (slot + 1 == (int)_OpenBalconyPane || slot + 1 == (int)_OpenChorePane)
                    ? float4(2, 2, 2, 1) : positionInputs.positionCS;
                output.positionWS = positionInputs.positionWS;
                output.normalWS = normalInputs.normalWS;
                output.fogFactor = ComputeFogFactor(
                    positionInputs.positionCS.z);
                output.paneUv = input.paneUv;
                // Door slot is immediately followed by its own kitchen pane.
                bool balconyDraft = (_OpenBalconyPane > 0 && slot == (int)_OpenBalconyPane) ||
                    (_OpenChorePane > 0 && slot == (int)_OpenChorePane);
                output.draft = 0;
                if (_CityHouseAddress > 0 && _BalconyLeafState < 0)
                {
                    float offset = _CityHouseAddress + 17 * slot + 41 * _CityHouseClock.y;
                    float t = frac((_CityHouseClock.x + offset) / 79) * 79;
                    float draft = (balconyDraft ? 1 : .21) * _CityWind.z;
                    output.draft = draft * sin(_CityWind.w * 3.2 + offset);
                    float proximity = 1 - smoothstep(18,31,distance(positionInputs.positionWS,_WorldSpaceCameraPos));
                    float4 watch = positionInputs.positionWS.z < -180 ? _WatchUpper : _WatchLower;
                    float3 separation = positionInputs.positionWS - watch.xyz;
                    output.drawn = watch.w * (1 - smoothstep(3, 15, dot(separation,separation)));
                    output.roomLife = float3(t, proximity * _CityHouseClock.z, frac(offset * .618));
                }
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
                half fixture = saturate(_CityWindowFixtureFactor) * (1 - saturate(_CityGridLoss));
                half3 litColor = _WarmColor.rgb;
                half3 glass = family == 0
                    ? _OffColor.rgb * variantFactor
                    : lerp(
                        _DayColor.rgb,
                        litColor * variantFactor,
                        fixture);
                glass = lerp(glass, _OffColor.rgb * variantFactor, saturate(_CityGridLoss));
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
                // A person crossing a lit room briefly draws one curtain.
                // Preserve the fixture and its colour. Only the shape behind
                // the glass, including an occasional wiped arc, is attenuated.
                float3 activity = input.roomLife;
                half attenuation = 1;
                if (activity.y > 0.001 && family != 0 && activity.x < 33)
                {
                    float pause = smoothstep(1.5,2.3,activity.x) * (1-smoothstep(6.0,6.9,activity.x));
                    float walk = smoothstep(0,2.55,activity.x)+smoothstep(6,8.55,activity.x);
                    float centre = -.52 + walk;
                    float2 p = float2(activity.z < .5 ? room.x : 1-room.x,room.y);
                    float2 head = (p - float2(centre,.62 + .012*sin(activity.x*6))) * float2(5.6,10);
                    float2 body = (p - float2(centre,.25)) * float2(2.5,3.5);
                    float armX = lerp(.17,.82,smoothstep(2.4,4.6,activity.x));
                    float arcY = .45 + .12*(1-8*(p.x-.49)*(p.x-.49));
                    float2 palm = (p-float2(armX,arcY))*float2(10,18);
                    half shadow = 1-smoothstep(.52,1.75,min(min(dot(body,body),dot(head,head)),
                        dot(palm,palm)+2*(1-pause)));
                    room.x += pause * (armX-.33)*.21 * activity.y * (activity.z < .5 ? 1 : -1);
                    half wipe = smoothstep(.17,.23,p.x)*(1-smoothstep(armX,armX+.046,p.x))*
                        (1-smoothstep(.027,.065,abs(p.y-arcY))) * (1-smoothstep(7,33,activity.x));
                    wipe *= activity.y * _CityHouseClock.w;
                    film *= 1-.68*wipe;
                    attenuation += .06*wipe - .58*activity.y*shadow;
                }
                half close = input.drawn * .67h + (variant == 3 && _CityHouseAddress > 0 ? .17h : 0);
                half drape = 1.0h - smoothstep(.06h + close, .23h + close + .055h * variant,
                    (variant & 1) == 0 ? room.x : 1.0 - room.x);
                half recess = (1.0h - .21h * bevel - .19h * drape) * attenuation;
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
