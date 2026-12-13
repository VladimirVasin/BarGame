#ifndef BAR_PROMENADE_PROJECT_LIT_DIRECTIONAL_LIGHTING_INCLUDED
#define BAR_PROMENADE_PROJECT_LIT_DIRECTIONAL_LIGHTING_INCLUDED
#include "WarehouseCleanCommon.hlsl"
#include "DirectionalMetalLighting.hlsl"
#include "ProjectScreenSpaceReflection.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
#include "WarehouseAmbientVisibility.hlsl"
#include "SceneSurfaceReflection.hlsl"
#include "CityValleyFog.hlsl"

// Stock Lit reserves these CBUFFER slots for clear coat, which it never shades.
// Their explicit project meanings are opt-in anisotropy and its matte contact
// smoothness floor. The floor's sign opts selected surfaces into scene-local
// reflection, while its absolute value retains metal response unchanged.
// Reusing the layout keeps every URP pass SRP compatible.
static float2 projectLitSurfaceUv;

void ProjectLitSurfaceData(float2 uv, out SurfaceData surfaceData)
{
    InitializeStandardLitSurfaceData(uv, surfaceData);
#if defined(PROJECT_LIT_SURFACE_RESPONSE)
    PROJECT_LIT_SURFACE_RESPONSE(uv, surfaceData);
#endif
    projectLitSurfaceUv = uv;
    [branch] if (_ClearCoatMask > .001h && _WarehouseCleanEffects.y > 0)
        surfaceData.smoothness = lerp(surfaceData.smoothness,
            max(surfaceData.smoothness, min(abs(_ClearCoatSmoothness), .3h)),
            saturate(_WarehouseCleanEffects.y));
}

URP_LIGHT_ACCUM4 ProjectLitFragmentPBR(InputData inputData, SurfaceData surfaceData,
    bool isSpecularSetup, bool useSpecularHighlights, bool useAlphaPremultiply, bool useClearCoat,
    bool receiveShadows, bool isSurfaceTypeTransparent, bool useEnvironmentReflections)
{
#if defined(BAR_HERO_STREET_SOIL_INCLUDED)
    ApplyCharacterFinish(projectLitSurfaceUv, inputData.normalWS, surfaceData);
#endif
    directionalMetalAmount = clamp(_ClearCoatMask, 0, .3h) * _WarehouseCleanEffects.y;
#if defined(_NORMALMAP)
    // Character hair uses a negative mask and UV-V follows the large locks.
    // The skinned frame moves with the head in both sun and local lighting.
    [branch] if (_ClearCoatMask < 0)
    {
        directionalMetalAxis = inputData.tangentToWorld[1];
        directionalMetalAmount = -_ClearCoatMask;
    }
    else
#endif
    [branch] if (directionalMetalAmount > 0)
    {
        float3 fallbackTangent = TransformObjectToWorldDir(float3(1, 0, 0));
#if defined(_NORMALMAP)
        fallbackTangent = inputData.tangentToWorld[0];
#endif
        DirectionalMetalSetFrame(inputData.positionWS, projectLitSurfaceUv,
            inputData.normalWS, fallbackTangent, directionalMetalAmount);
    }
    URP_LIGHT_ACCUM4 color = WarehouseFragmentPBR(inputData, surfaceData, isSpecularSetup,
        useSpecularHighlights, useAlphaPremultiply, useClearCoat, receiveShadows,
        isSurfaceTypeTransparent, useEnvironmentReflections);
    color.rgb += SceneSurfaceReflection(inputData, surfaceData);
    return color;
}

URP_LIGHT_ACCUM3 ProjectLitBlendDistanceFog(URP_LIGHT_ACCUM3 color, float4 positionCS, float receiverY)
{
    // Preserve the established City altitude adjustment after lighting and reflections.
    float distanceFog = ComputeFogFactorZ0ToFar(max(DistanceFogNearToFarZ(positionCS), 0.0));
    return MixFog(color, CityValleyFogFactor(distanceFog, receiverY));
}
#endif
