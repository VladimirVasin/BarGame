Shader "Bar Promenade/City NPC Crowd"
{
    Properties
    {
        [MainTexture] _BaseMap("Albedo", 2D) = "white" {}
        [MainColor] _BaseColor("Color", Color) = (1,1,1,1)
        _Cutoff("Alpha Cutoff", Range(0,1)) = 0.5
        _Smoothness("Smoothness", Range(0,1)) = 0.5
        _Metallic("Metallic", Range(0,1)) = 0
        _MetallicGlossMap("Metallic", 2D) = "white" {}
        _SpecColor("Specular", Color) = (0.2,0.2,0.2,1)
        _SpecGlossMap("Specular", 2D) = "white" {}
        _BumpScale("Normal scale", Float) = 1
        [Normal] _BumpMap("Normal", 2D) = "bump" {}
        _OcclusionStrength("Occlusion", Float) = 1
        [HideInInspector] _DetailAlbedoMapScale("Detail", Float) = 1
        [HideInInspector] _DetailNormalMapScale("Finish", Float) = 1
        [HideInInspector] _ClearCoatMask("Directional response", Float) = 0
        [HideInInspector] _ClearCoatSmoothness("Matte metal contact", Float) = 0
        [HideInInspector] _Cull("Cull", Float) = 2
        [HideInInspector] _Blend("Blend", Float) = 0
        [HideInInspector] _Surface("Surface", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "UniversalMaterialType"="Lit" }
        Cull [_Cull]
        ZWrite On
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex StreetForwardVertex
            #pragma fragment StreetForwardFragment
            #pragma multi_compile_instancing
            #pragma instancing_options renderinglayer
            #pragma multi_compile_local _ NPC_DETAIL
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _LIGHT_FALLOFF_QUADRATIC
            #pragma multi_compile _ EVALUATE_SH_MIXED EVALUATE_SH_VERTEX
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _SCREEN_SPACE_REFLECTION
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile_fragment _ _VOLUMETRIC_FOG
            #pragma multi_compile_fragment _FOG_ANALYTIC _FOG_VOLUMETRIC
            #pragma multi_compile _ _LIGHT_LAYERS
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile _ _EXPOSURE
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #define _ENVIRONMENTREFLECTIONS_OFF 1
            #if defined(NPC_DETAIL)
                #define _NORMALMAP 1
                #define _METALLICSPECGLOSSMAP 1
            #endif
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            #include "HeroStreetSoil.hlsl"
            #define PROJECT_LIT_SURFACE_RESPONSE ApplyHeroStreetSoil
            #include "ProjectLitDirectionalLighting.hlsl"
            static half3 streetTint;
            void StreetSurfaceData(float2 uv, out SurfaceData surface)
            {
                ProjectLitSurfaceData(uv, surface);
                surface.albedo *= streetTint;
            }
            #define UniversalFragmentPBR ProjectLitFragmentPBR
            #define InitializeStandardLitSurfaceData StreetSurfaceData
            #define BlendDistanceFog(color, positionCS) ProjectLitBlendDistanceFog(color, positionCS, inputData.positionWS.y)
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitForwardPass.hlsl"
            #undef BlendDistanceFog
            #undef InitializeStandardLitSurfaceData
            #undef UniversalFragmentPBR
            #include "CityNpcCrowdSkin.hlsl"

            Varyings StreetForwardVertex(StreetVertex input, out half3 tint : TEXCOORD8)
            {
                tint = input.tint.rgb;
                return LitPassVertex(StreetSkin(input));
            }

            void StreetForwardFragment(Varyings input, half3 tint : TEXCOORD8, out half4 color : SV_Target0
                #ifdef _WRITE_RENDERING_LAYERS
                    , out uint layers : SV_Target1
                #endif
            )
            {
                streetTint = tint;
                LitPassFragment(input, color
                    #ifdef _WRITE_RENDERING_LAYERS
                        , layers
                    #endif
                );
            }
            ENDHLSL
        }
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ZTest LEqual
            ColorMask 0
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex StreetShadowVertex
            #pragma fragment ShadowPassFragment
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/ShadowCasterPass.hlsl"
            #define STREET_SHADOW
            #include "CityNpcCrowdSkin.hlsl"
            Varyings StreetShadowVertex(StreetVertex input) { return ShadowPassVertex(StreetSkin(input)); }
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex StreetDepthVertex
            #pragma fragment DepthOnlyFragment
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/DepthOnlyPass.hlsl"
            #define STREET_DEPTH_ONLY
            #include "CityNpcCrowdSkin.hlsl"
            Varyings StreetDepthVertex(StreetVertex input) { return DepthOnlyVertex(StreetSkin(input)); }
            ENDHLSL
        }
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormals" }
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex StreetNormalsVertex
            #pragma fragment DepthNormalsFragment
            #pragma multi_compile_instancing
            #pragma instancing_options renderinglayer
            #pragma multi_compile_local _ NPC_DETAIL
            #pragma multi_compile _ _WRITE_SMOOTHNESS
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"
            #if defined(NPC_DETAIL)
                #define _NORMALMAP 1
                #define _METALLICSPECGLOSSMAP 1
            #endif
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitDepthNormalsPass.hlsl"
            #define STREET_DEPTH_NORMALS
            #include "CityNpcCrowdSkin.hlsl"
            Varyings StreetNormalsVertex(StreetVertex input) { return DepthNormalsVertex(StreetSkin(input)); }
            ENDHLSL
        }
        Pass
        {
            Name "MotionVectors"
            Tags { "LightMode"="MotionVectors" }
            ColorMask RG
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex StreetMotionVertex
            #pragma fragment StreetMotionFragment
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.core/ShaderLibrary/FoveatedRenderingKeywords.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/MotionVectorsCommon.hlsl"
            struct Attributes
            {
                float4 position : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct StreetMotion
            {
                float4 raster : SV_POSITION;
                float4 current : TEXCOORD0;
                float4 previous : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };
            #define STREET_MOTION
            #include "CityNpcCrowdSkin.hlsl"
            StreetMotion StreetMotionVertex(StreetVertex input)
            {
                // The sampled pose is held between updates. Only the owner
                // moves continuously, just as for a baked MeshRenderer.
                Attributes body = StreetSkin(input);
                StreetMotion motion = (StreetMotion)0;
                UNITY_TRANSFER_INSTANCE_ID(input, motion);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(motion);
                float4 world = mul(UNITY_MATRIX_M, body.position);
                motion.raster = TransformWorldToHClip(world.xyz);
                motion.current = mul(_NonJitteredViewProjMatrix, world);
                motion.previous = mul(_PrevViewProjMatrix, mul(UNITY_PREV_MATRIX_M, body.position));
                return motion;
            }
            float4 StreetMotionFragment(StreetMotion motion) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(motion);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(motion);
                return float4(CalcNdcMotionVectorFromCsPositions(motion.current, motion.previous), 0, 0);
            }
            ENDHLSL
        }
    }
}
