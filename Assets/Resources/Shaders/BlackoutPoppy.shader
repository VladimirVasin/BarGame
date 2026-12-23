Shader "BarPromenade/Blackout Poppies"
{
    Properties { _SoilMap("Soil", 2D) = "white" {} }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_local _ FIELD_SOIL
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _FieldOrigin;
                float _BreathTime;
                float _HouseDim;
            CBUFFER_END
            TEXTURE2D(_SoilMap);
            SAMPLER(sampler_SoilMap);
            struct Attributes { float4 positionOS:POSITION; float3 normalOS:NORMAL; half4 pigment:COLOR; };
            struct Varyings { float4 positionCS:SV_POSITION; half3 paint:COLOR; float2 fieldXZ:TEXCOORD0; };
            Varyings Vert(Attributes v)
            {
                float3 world = TransformObjectToWorld(v.positionOS.xyz);
                // The detached flower is held at the pinch, outside the field's wind and vignette.
                float3 local = (world - _FieldOrigin.xyz) * (1 - _FieldOrigin.w);
                float sway = sin(dot(local.xz, float2(1.8, 1.3)) + _BreathTime * .8);
                world.x += .07 * saturate(local.y) * saturate(local.y) * sway;
                float3 n = normalize(TransformObjectToWorldNormal(v.normalOS));
                float shade = .26 + .74 * abs(dot(n, normalize(float3(-.55,.62,.48))));
                Varyings o;
                o.positionCS = TransformWorldToHClip(world);
                o.fieldXZ = local.xz;
                o.paint = SRGBToLinear(v.pigment.rgb) * shade;
                return o;
            }
            half4 Frag(Varyings i):SV_Target
            {
                float2 p = i.fieldXZ;
                float edge = 1 - smoothstep(3.20,4.60,length(p * float2(1,1.14)));
                #ifdef FIELD_SOIL
                    // The authored loam has fine aggregate. A second, rotated
                    // scale breaks repetition and keeps the surface legible near the hand.
                    half3 soil = SAMPLE_TEXTURE2D(_SoilMap,sampler_SoilMap,p*.88).rgb;
                    half patch = SAMPLE_TEXTURE2D(_SoilMap,sampler_SoilMap,float2(p.y,-p.x)*.31).r;
                    float contact = smoothstep(.3,1.08,length((p-float2(0,.04))*float2(2.65,1.14)));
                    half3 earth = (soil * half3(1.36,.92,.70) + half3(.028,.013,.007))
                        * (.79 + 2.3*patch) * lerp(.62,1,contact);
                    return half4(earth*edge,1);
                #else
                    float pool = .35 + .65*(1-smoothstep(1.0,3.7,length(p-float2(-.45,.55))));
                    return half4(i.paint*half3(.98,.63,.70)*pool*edge*(1-_HouseDim),1);
                #endif
            }
            ENDHLSL
        }
    }
}
