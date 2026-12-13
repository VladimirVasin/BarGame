Shader "Bar Promenade/Bar Drink Glass"
{
    Properties
    {
        _BaseMap("Surface Albedo", 2D) = "white" {}
        _BaseColor("Glass Tint", Color) = (0.62, 0.82, 0.86, 0.24)
        _SurfaceAlbedoCompensation("Surface Albedo Compensation", Float) = 1.0
        [HideInInspector] _GeometricMirrorStencilRef("Geometric Mirror Stencil Ref", Float) = 0
        [HideInInspector] _GeometricMirrorStencilComp("Geometric Mirror Stencil Comparison", Float) = 8
        [HideInInspector] _GeometricMirrorStencilReadMask("Geometric Mirror Stencil Read Mask", Float) = 0
        [HideInInspector] _GeometricMirrorStencilMotionRef("Geometric Mirror Motion Stencil Ref", Float) = 1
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

        Stencil
        {
            Ref [_GeometricMirrorStencilRef]
            ReadMask [_GeometricMirrorStencilReadMask]
            WriteMask 0
            Comp [_GeometricMirrorStencilComp]
            Pass Keep
        }

        Pass
        {
            Name "BarDrinkGlass"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off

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
                float4 _BaseMap_ST;
                half4 _BaseColor;
                half _SurfaceAlbedoCompensation;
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
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings GlassVertex(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                VertexPositionInputs positions =
                    GetVertexPositionInputs(input.positionOS.xyz);
                VertexNormalInputs normals =
                    GetVertexNormalInputs(input.normalOS);
                output.positionCS = positions.positionCS;
                output.positionWS = positions.positionWS;
                output.normalWS = normals.normalWS;
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                float viewZ = -TransformWorldToView(positions.positionWS).z;
                output.fogFactor = ComputeFogFactorZ0ToFar(
                    max(viewZ - _ProjectionParams.y, 0));
                return output;
            }

            half4 GlassFragment(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                half3 viewDirection =
                    GetWorldSpaceNormalizeViewDir(input.positionWS);
                half edge = pow(
                    1.0h - saturate(abs(dot(
                        normalize(input.normalWS),
                        viewDirection))),
                    2.0h);
                half facet = step(0.54h, frac(input.uv.x * 8.0h));
                half3 surface = saturate(
                    SAMPLE_TEXTURE2D(
                        _BaseMap,
                        sampler_BaseMap,
                        input.uv).rgb *
                    _SurfaceAlbedoCompensation);
                half3 color = _BaseColor.rgb * surface *
                    lerp(0.72h, 1.42h, edge) *
                    lerp(0.94h, 1.04h, facet);
                // Drop positions follow the vessel UV, including a tilted glass.
                float2 cell = input.uv * float2(38, 29);
                float3 noise = frac(floor(cell.xyx) * float3(.1031, .1030, .0973));
                noise += dot(noise, noise.yzx + 33.33);
                float3 randomCell = frac((noise.xxy + noise.yxx) * noise.zyx);
                float2 q = frac(cell) - .18 - .64 * randomCell.xy;
                q.y *= lerp(.68, 1., randomCell.x);
                float radius = lerp(.038, .122, randomCell.y * randomCell.y);
                float pixel = max(.008, length(fwidth(cell)) * .5);
                half cap = smoothstep(.72h, .99h, abs(input.normalWS.y));
                half drop = (1 - smoothstep(radius - pixel, radius + pixel, length(q))) *
                    smoothstep(.52, .91, randomCell.z) * (1 - smoothstep(.065, .23, pixel)) * (1 - cap);
                half rim = cap * (.12h + .65h * edge);
                half glint = drop * smoothstep(-radius, radius, q.y - q.x);
                color += half3(.89h,.83h,.71h) * (rim * .26h + glint * .31h - drop * .045h);
                color = MixFog(color, input.fogFactor);
                half alpha = saturate(_BaseColor.a * (1 - .45h * cap) + edge * .18h + rim * .11h + drop * .08h);
                return half4(color, alpha);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
