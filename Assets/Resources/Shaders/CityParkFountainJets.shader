Shader "Bar Promenade/City Park Fountain Jets"
{
    Properties
    {
        _NightFactor("Night", Range(0,1)) = 0
        _RainIntensity("Rain", Range(0,1)) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-95" "RenderType"="Transparent" }
        Pass
        {
            Name "ParkJets"
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite On
            Cull Back
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "CityValleyFog.hlsl"
            #include "CitySkyFill.hlsl"
            #include "ParkFountain.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half _NightFactor, _RainIntensity;
            CBUFFER_END
            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                float2 motion : TEXCOORD1;
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                float4 water : TEXCOORD2;
            };
            Varyings Vert(Attributes input)
            {
                Varyings o;
                float3 p = FountainMetres(input.positionOS.xyz);
                float3 offset = 0;
                float2 axis = FountainAxis(p.xz);
                float seed = input.motion.y;
                float drop = step(.5, input.motion.x);
                if (drop > .5)
                {
                    // Gravity gives ~8-17 cm of lift. Wrap below the waterline.
                    float duration = .29 + .11 * seed;
                    float age = frac(_Time.y / duration + seed) * duration;
                    offset.y = 4.905 * age * (duration - age);
                    float a = seed * 108.32;
                    offset.xz = float2(cos(a),sin(a)) * age * .5;
                }
                else
                {
                    float phase = (input.uv.y * .573 - _Time.y + seed) * 32;
                    offset.xz = float2(-axis.y, axis.x) * (.011 * sin(phase) * input.uv.y);
                }
                o.positionWS = TransformObjectToWorld(input.positionOS.xyz) + FountainVectorToWorld(offset);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(input.normalOS);
                o.water = float4(input.uv.x, input.uv.y * .573 + seed, drop, FountainFalloff(FountainLens(axis)-p));
                return o;
            }
            half4 Frag(Varyings input) : SV_Target
            {
                half3 n = normalize(input.normalWS);
                half3 v = GetWorldSpaceNormalizeViewDir(input.positionWS);
                half edge = 1.0h - saturate(dot(n,v));
                float t = input.water.y - _Time.y;
                float across = input.water.x + .115 * sin(t * 31 + input.water.x * 6);
                half sheen = saturate(.40 + .22 * sin(13*across + sin(t * 21)) + .17 * sin(89*t - 8*across));
                half glint = sheen * sheen + .82h * edge * edge + .40h * input.water.z;
                half3 light = FountainLight(_NightFactor) * (.13h + .97h * input.water.w);
                half3 color = (half3(.095,.165,.185) + half3(.37,.46,.49) * glint) *
                    (1.0h - _NightFactor * .78h) * CitySkyFill() + light * (.34h + glint);
                half fog = ComputeFogFactorZ0ToFar(max(-TransformWorldToView(input.positionWS).z - _ProjectionParams.y,0));
                color = MixFog(color, CityValleyFogFactor(fog, input.positionWS.y));
                return half4(color, saturate(.34h + .51h * glint + .06h * _RainIntensity + .07h * abs(n.y)));
            }
            ENDHLSL
        }
    }
}
