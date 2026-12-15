Shader "Bar Promenade/Confession Tear"
{
    Properties
    {
        _Tear ("Descent, volume, wipe", Vector) = (0,0,0,0)
        _SpillPosition ("Grille spill (world)", Vector) = (0,0,0,0)
        _SpillColor ("Grille spill (linear)", Vector) = (0,0,0,0)
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Offset -1, -1
            HLSLPROGRAM
            #pragma vertex TearVertex
            #pragma fragment TearFragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float4 _Tear;
                float4 _SpillPosition;
                float4 _SpillColor;
            CBUFFER_END

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float2 pixel : TEXCOORD1;
            };

            Varyings TearVertex(float3 positionOS : POSITION, float2 uv : TEXCOORD0)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(positionOS);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                // Untransformed face UVs keep the film on the moving eyelid
                // through every atlas change, including a blink.
                o.pixel = float2(uv.x, 1 - uv.y) * 64;
                return o;
            }

            half4 TearFragment(Varyings i) : SV_Target
            {
                float2 p = i.pixel - float2(43.8, 31);
                clip(min(3.8 - abs(p.x), 5.5 - abs(p.y - 4)));
                float drop = 3.3 * _Tear.x;
                float depth = saturate(p.y / 3.3);
                float x = p.x - depth * (1.9 - 1.16 * depth);
                float w = _Tear.y;
                float2 q = float2(x - 1.25 * _Tear.z, p.y - drop) / max(.04, w);
                q /= float2(1.39 + .23 * clamp(q.y, -1, 1), .8 + .45 * _Tear.x);
                float r = length(q);
                float bead = 1 - smoothstep(.84, 1.07, r);
                float trail = (1 - smoothstep(.14, .43, abs(x))) *
                    smoothstep(-.42, .32, p.y) * (1 - smoothstep(drop, drop + .45, p.y));
                float alpha = max(bead * .77, trail * .30) * saturate(2 * w);
                clip(alpha - .004);

                // A narrow warm catchlight from the grille and a cooler
                // refracted rim on the opposite edge of the rounded drop.
                float3 h = normalize(normalize(_SpillPosition.xyz - i.positionWS)
                    + GetWorldSpaceNormalizeViewDir(i.positionWS));
                float2 glint = q - float2(h.x, -h.y) * .82;
                float reflection = exp2(-18 * dot(glint, glint));
                float rim = smoothstep(.60, .96, r) * saturate(q.y + .15);
                half3 water = lerp(half3(.018,.017,.016), half3(.10,.14,.16), saturate(q.y + .2));
                water += rim * half3(.19,.21,.21) + reflection * _SpillColor.rgb;
                half3 film = lerp(half3(.012,.010,.010), half3(.17,.16,.14), smoothstep(-.33, .17, x));
                return half4(lerp(film, water, bead), alpha);
            }
            ENDHLSL
        }
    }
}
