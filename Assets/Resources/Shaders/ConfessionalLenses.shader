Shader "Bar Promenade/Confessional Lenses"
{
    Properties
    {
        _SpillPosition ("Grille spill (world)", Vector) = (0,0,0,0)
        _SpillColor ("Grille spill (linear)", Vector) = (0,0,0,0)
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Blend One One
            ZWrite Off
            ZTest LEqual
            HLSLPROGRAM
            #pragma vertex LensVertex
            #pragma fragment LensFragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _SpillPosition;
                float4 _SpillColor;
            CBUFFER_END

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
            };

            Varyings LensVertex(float3 positionOS : POSITION, float3 normalOS : NORMAL)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(positionOS);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(normalOS);
                return o;
            }

            half4 LensFragment(Varyings i) : SV_Target
            {
                // Only the narrow opening above the grille is bright enough
                // to reflect. Its image travels over the curved glass.
                float3 light = normalize(_SpillPosition.xyz - i.positionWS);
                float3 view = GetWorldSpaceNormalizeViewDir(i.positionWS);
                float3 delta = normalize(i.normalWS) - normalize(view + light);
                float2 aperture = float2(delta.x + .33 * delta.y, delta.y) * float2(13, 6);
                float glint = exp2(-dot(aperture, aperture));
                float bloom = .065 * exp2(-17 * dot(delta, delta));
                return half4(_SpillColor.rgb * (glint + bloom), 0);
            }
            ENDHLSL
        }
    }
}
