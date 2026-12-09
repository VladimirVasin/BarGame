#ifndef BAR_PROMENADE_WAREHOUSE_AMBIENT_VISIBILITY_INCLUDED
#define BAR_PROMENADE_WAREHOUSE_AMBIENT_VISIBILITY_INCLUDED
#include "WarehouseCleanCommon.hlsl"

// Scene globals, deliberately outside UnityPerMaterial: the single warehouse
// hero owns them. No material clones, keywords or per-renderer property blocks.
float4 _WarehouseAmbientOrigin;
float4 _WarehouseAmbientFalloff;

URP_LIGHT_ACCUM4 WarehouseFragmentPBR(InputData inputData, SurfaceData surfaceData,
    bool isSpecularSetup, bool useSpecularHighlights, bool useAlphaPremultiply, bool useClearCoat,
    bool receiveShadows, bool isSurfaceTypeTransparent, bool useEnvironmentReflections)
{
    UNITY_BRANCH
    if (_WarehouseAmbientOrigin.w > 0.5)
    {
        float heroDistance = distance(inputData.positionWS, _WarehouseAmbientOrigin.xyz);
        float fade = saturate((heroDistance - _WarehouseAmbientFalloff.x) * _WarehouseAmbientFalloff.y);
        float visibility = 1.0 - fade * fade * (3.0 - 2.0 * fade);
        // Only indirect diffuse light fades. Stock URP still owns real light,
        // occlusion, specular response, shadows and emission, including the beam.
        inputData.bakedGI *= visibility;
    }
    // This bounded irradiance comes from a real nearby lit floor patch. The
    // hero-distance rule above owns ambient, not this local source's transport.
    inputData.bakedGI += WarehouseLocalBounce(inputData.positionWS, inputData.normalWS);
    return UniversalFragmentPBR(inputData, surfaceData, isSpecularSetup, useSpecularHighlights,
        useAlphaPremultiply, useClearCoat, receiveShadows, isSurfaceTypeTransparent, useEnvironmentReflections);
}

#endif
