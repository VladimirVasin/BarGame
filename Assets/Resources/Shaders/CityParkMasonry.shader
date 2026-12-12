Shader "Bar Promenade/City Park Masonry"
{
    Properties
    {
        _BaseMap("Park stone", 2D) = "gray" {}
        _SceneMaterialResponse("Stone response", 2D) = "gray" {}
        _NightFactor("Night", Range(0,1)) = 0
        _RainIntensity("Rain", Range(0,1)) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Name "ParkStone"
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "CityValleyFog.hlsl"
            #include "CitySkyFill.hlsl"
            #include "ParkFountain.hlsl"

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);

            CBUFFER_START(UnityPerMaterial)
                half _NightFactor, _RainIntensity;
            CBUFFER_END
            static const half _SceneNormalStrength = .46h;
            static const half _SceneResponseStrength = 1.0h;
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/SurfaceData.hlsl"
            #include "SurfaceMaterialResponse.hlsl"
            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                float2 finish : TEXCOORD1;
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 local : TEXCOORD1;
                half3 normalWS : TEXCOORD2;
                float4 chart : TEXCOORD3;
            };
            Varyings Vert(Attributes input)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.local = FountainMetres(input.positionOS.xyz);
                o.normalWS = TransformObjectToWorldNormal(input.normalOS);
                o.chart = float4(input.uv, input.finish);
                return o;
            }
            half4 Frag(Varyings input) : SV_Target
            {
                float3 p = input.local;
                half id = input.chart.z;
                half3 stone = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.chart.xy).rgb;
                half4 relief = SAMPLE_TEXTURE2D(_SceneMaterialResponse, sampler_SceneMaterialResponse, input.chart.xy);
                half metal = step(2.5h, id);
                half lens = step(4.5h, id);
                half3 pigment = id < .5 ? half3(.53,.466,.362) :
                    id < 1.5 ? half3(.84,.772,.639) : half3(.279,.253,.217);
                half3 bronze = lerp(half3(.089,.062,.032), half3(.086,.166,.143),
                    saturate((stone.g - .16) * 3.6 + .08 * p.y));
                if (id > 3.5) bronze = half3(.357,.208,.077);
                half3 albedo = lerp(pigment * stone, bronze, metal) * input.chart.w;
                half wet = max(_RainIntensity * .6h, 1.0h - smoothstep(.57,.78,p.y));
                albedo *= 1.0h - .29h * wet;
                half3 n = normalize(input.normalWS);
                ApplySceneMaterialNormal(input.positionWS, input.chart.xy, (relief.rg * 2 - 1) * (1 - metal), n);
                half3 v = GetWorldSpaceNormalizeViewDir(input.positionWS);
                half day = 1.0h - _NightFactor;
                half3 ambient = (.035h + .34h * day) * CitySkyFill();
                half gloss = saturate(half(.19) + .31h * wet + .34h * metal + .16h * (1 - relief.b));
                half3 key = _MainLightPosition.xyz;
                half spec = pow(saturate(dot(n, SafeNormalize(key + v))), 8.0h + 64.0h * gloss);
                half3 color = albedo * ambient * relief.a + _MainLightColor.rgb *
                    (albedo * saturate(dot(n,key)) * .66h + spec * gloss * .17h);

                // The cornice screens the figure from the individual lenses.
                // Give the bronze one broad return from the illuminated stone,
                // with the same falloff on both sides of each drapery fold.
                [branch] if (metal > .5h && p.y > 2.02)
                {
                    half3 fill = normalize(FountainVectorToWorld(float3(.52,-.38,.82)));
                    half facing = saturate(.50h + .50h * dot(n,fill));
                    half rim = 1.0h - saturate(dot(n,v));
                    half3 patina = lerp(half3(.115,.122,.092), albedo, .55h);
                    half3 reflected = patina * half3(1,.85,.60) * (.20h + .92h * facing * facing);
                    reflected += half3(.032,.042,.039) * rim * rim;
                    color = lerp(color, reflected, smoothstep(.12h, .87h, _NightFactor));
                }
                else
                {
                    float3 delta = FountainLens(FountainAxis(p.xz)) - p;
                    half3 l = SafeNormalize(FountainVectorToWorld(delta));
                    half inward = 1.0h - smoothstep(2.68, 2.86, length(p.xz));
                    half3 glow = FountainLight(_NightFactor);
                    half sheen = pow(saturate(dot(n, SafeNormalize(l + v))), 32.0h);
                    color += glow * (inward * FountainFalloff(delta)) *
                        (albedo * (.45h + 4.3h * saturate(dot(n,l))) + sheen * gloss);
                    color += glow * albedo * (.30h + .24h * saturate(-n.y)) *
                        (1.0h - smoothstep(.62, 1.14, length(p.xz))) * smoothstep(.62, 1.5, p.y);
                    color += lens * (half3(.16,.15,.10) * day + glow * 1.58h);
                }
                half fog = ComputeFogFactorZ0ToFar(max(-TransformWorldToView(input.positionWS).z - _ProjectionParams.y,0));
                return half4(MixFog(color, CityValleyFogFactor(fog, input.positionWS.y)), 1);
            }
            ENDHLSL
        }
    }
}
