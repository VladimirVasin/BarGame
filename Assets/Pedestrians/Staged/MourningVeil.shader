Shader "BarPromenade/MourningVeil"
{
    Properties { _BaseColor ("Thread", Color) = (.012,.011,.015,1) }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            Cull Off
            ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor;
            CBUFFER_END
            struct Varyings
            {
                float4 clip : SV_POSITION;
                float2 uv : TEXCOORD0;
                half2 lightFog : TEXCOORD1;
            };
            Varyings Vert(float3 pos : POSITION, float3 normal : NORMAL, float2 uv : TEXCOORD0)
            {
                Varyings o;
                float3 world = TransformObjectToWorld(pos);
                o.clip = TransformWorldToHClip(world);
                o.uv = uv;
                o.lightFog = half2(1 + .45 * TransformObjectToWorldNormal(normal).y, ComputeFogFactor(o.clip.z));
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                // Diamond threads gradually integrate to a continuous tint
                // before the cell pitch reaches the pixel sampling limit.
                float2 weave = float2(i.uv.x+i.uv.y, i.uv.x-i.uv.y)*33;
                float2 width = max(fwidth(weave), .001);
                float2 d = abs(frac(weave)-.5);
                float2 thread = (1-smoothstep(.05-width*.5,.05+width*.5,d))*(1-smoothstep(.19,.54,width));
                float hem = 1-smoothstep(.009,.019+fwidth(i.uv.y),i.uv.y);
                half alpha = .32 + .35*max(thread.x,thread.y) + .28*hem;
                return half4(MixFog(_BaseColor.rgb*i.lightFog.x, i.lightFog.y),alpha);
            }
            ENDHLSL
        }
    }
}
