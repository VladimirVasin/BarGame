"""Keep the exterior ground variant on the project's complete project Lit/URP passes.

All passes share URP Lit's material buffer extended with the ground fields.
Forward and DepthNormals apply the surface layers.
Run --check after a URP or Lit upgrade. No Unity/package cache is modified.
"""
import argparse
import uuid
from pathlib import Path

from surface_depth_normals import build_depth_normals
from world_lit_source import read_world_lit, specialize_opaque_surface

ROOT = Path(__file__).resolve().parents[1]
SHADERS = ROOT / "Assets/Resources/Shaders"


def replace_once(text, old, new):
    if text.count(old) != 1:
        raise ValueError("Upstream shader contract changed: " + old[:90])
    return text.replace(old, new, 1)


def outputs():
    shader = specialize_opaque_surface(read_world_lit(SHADERS), ground=True)
    shader = shader[shader.index('Shader "'):]
    shader = replace_once(shader, 'Shader "Bar Promenade/Lit"',
                          'Shader "Bar Promenade/Layered Ground"')
    shader = replace_once(shader, '    Properties\n    {', '''    Properties
    {
        _GroundMountainTalus("Mountain talus surface", Float) = 0
        _GroundTalusMap("Mountain talus rock", 2D) = "white" {}
        _GroundTalusResponse("Mountain talus response", 2D) = "white" {}
        _GroundTalusColor("Mountain talus tint", Color) = (1,1,1,1)
        _GroundResponse("Linear material response", 2D) = "white" {}
        _PortGroundWear("Port yard wear and moisture", 2D) = "black" {}
        _PortGroundWearBounds("Port ground origin and inverse extent", Vector) = (0,0,0,0)
        _GroundSubstrateMap("Snow substrate", 2D) = "white" {}
        _GroundSubstrateResponse("Snow substrate response", 2D) = "white" {}
        _GroundAsphaltMap("Snow asphalt substrate", 2D) = "white" {}
        _GroundAsphaltResponse("Snow asphalt response", 2D) = "white" {}
        _GroundAsphaltColor("Snow asphalt tint", Color) = (1,1,1,1)
        _GroundJunctionAtlas("Snow junction substrate", 2D) = "white" {}
        _GroundJunctionResponse("Snow junction response", 2D) = "white" {}
        _GroundJunctions("Painted snow junctions", Float) = 0
        _GroundSubstrateColor("Snow substrate tint", Color) = (1,1,1,1)
        _GroundShoulderMix("Shoulder pitch, width and smoothness", Vector) = (0,0,0,0)
        _GroundKind("Surface family", Float) = 0
        _GroundPavingMetres("Asphalt paving metres per UV repeat", Float) = 0
        _GroundSidewalkMetres("Sidewalk metres per UV repeat", Float) = 0
        _GroundCourtStoneFrame("Waterworks footing XZ and course direction", Vector) = (0,0,0,0)
        _GroundCoveSand("Cove sand enable and west seam", Vector) = (0,0,0,0)
        _GroundWetness("Local weather amount", Range(0,1)) = 0
        _GroundCityClimate("City ground weather", Float) = 0
        _GroundClampV("Directional ground sheet", Float) = 0
        _GroundRoadCoordinates("Authored road coordinates", Float) = 0
        _GroundVergeTileRatio("Soil to verge texture pitch", Float) = 0
        _GroundVertexData("Existing snow state", Float) = 0''')
    shader = shader.replace('#pragma target 2.0', '#pragma target 3.5', 1)
    shader = shader.replace('#include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"',
                            '#include "GroundSurfaceInput.hlsl"')
    # Reuse a single wet hit for URP's environment BRDF and the local cube's
    # complementary confidence. No other material family reads road history.
    shader = replace_once(shader, '#include "ProjectLitDirectionalLighting.hlsl"',
        '''#include "CityRoadReflection.hlsl"
            #define GetScreenSpaceReflection(uv, world, roughness) cityRoadReflection
            #define ProjectScreenSpaceConfidence(uv, world, smoothness) cityRoadReflection.a
            #include "ProjectLitDirectionalLighting.hlsl"
            #undef ProjectScreenSpaceConfidence
            #undef GetScreenSpaceReflection''')
    shader = replace_once(shader,
        '#include "Packages/com.unity.render-pipelines.universal/Shaders/LitForwardPass.hlsl"',
        '#include "GroundSurfaceForwardPass.hlsl"')
    shader = replace_once(shader,
        '#include "Packages/com.unity.render-pipelines.universal/Shaders/LitDepthNormalsPass.hlsl"',
        '#include "GroundSurfaceDepthNormalsPass.hlsl"')
    depth_start = shader.index('Name "DepthNormals"')
    shader = shader[:depth_start] + shader[depth_start:].replace('#pragma target 2.0', '#pragma target 3.5', 1)
    shader = shader.replace('#pragma target 3.5', '''#pragma target 3.5
            #pragma require compute : _CITY_GROUND_SEAMS
            #pragma multi_compile_local_fragment _ _CITY_GROUND_SEAMS''')
    packages = list((ROOT / "Library/PackageCache").glob(
        "com.unity.render-pipelines.universal@*/Shaders/LitForwardPass.hlsl"))
    if len(packages) != 1:
        raise ValueError("Expected one imported URP LitForwardPass source")
    forward = packages[0].read_text(encoding="utf-8")
    forward = replace_once(forward, '#include "LitInput.hlsl"', '#include "GroundSurfaceInput.hlsl"')
    shader_input = (packages[0].parent / 'LitInput.hlsl').read_text(encoding='utf-8')
    shader_input = replace_once(shader_input, 'UNITY_TEXTURE_STREAMING_DEBUG_VARS;\nCBUFFER_END',
        '''UNITY_TEXTURE_STREAMING_DEBUG_VARS;
float4 _PortGroundWearBounds;
float4 _GroundCourtStoneFrame;
float4 _GroundCoveSand;
float4 _GroundShoulderMix;
half4 _GroundTalusColor;
half4 _GroundSubstrateColor;
half4 _GroundAsphaltColor;
float _GroundJunctions;
float _GroundKind;
float _GroundPavingMetres;
float _GroundSidewalkMetres;
float _GroundWetness;
float _GroundRoadCoordinates;
float _GroundVertexData;
float _GroundVergeTileRatio;
float _GroundCityClimate;
float _GroundClampV;
float _GroundMountainTalus;
CBUFFER_END''')
    forward = replace_once(forward, 'struct Attributes\n{', '''#include "GroundSurfaceLayers.hlsl"

struct Attributes
{
    float4 groundRoad : TEXCOORD3;
    half4 groundState : COLOR;
    half2 groundTalus : TEXCOORD4;''')
    forward = replace_once(forward, 'struct Varyings\n{', '''struct Varyings
{
    float4 groundRoad : TEXCOORD11;
    half4 groundState : TEXCOORD12;
    half groundTalus : TEXCOORD13;''')
    forward = replace_once(forward, '    output.uv = TRANSFORM_TEX(input.texcoord, _BaseMap);',
        '''    output.groundRoad = input.groundRoad;
    output.groundState = input.groundState;
    output.groundTalus = input.groundTalus.x;
    output.uv = TRANSFORM_TEX(input.texcoord, _BaseMap);''')
    forward = replace_once(forward, '    InitializeStandardLitSurfaceData(input.uv, surfaceData);',
        '''    float2 groundUv = GroundMaterialUv(input.uv);
    InitializeStandardLitSurfaceData(groundUv, surfaceData);
    half groundRelief;
    ApplyGroundLayers(groundUv, input.positionWS, input.normalWS,
        input.groundRoad, input.groundState, input.groundTalus, surfaceData, groundRelief);
    half groundReceiver = GroundScreenSpaceReceiver();
    half groundFallback = _GroundKind < .5h && _GroundRoadCoordinates > .5h ? groundReceiver : 1.0h;
    #if defined(_CITY_GROUND_SEAMS)
        ApplyCityGroundJoints(input.positionWS, input.normalWS, surfaceData, groundRelief, groundReceiver, groundFallback);
    #endif''')
    forward = replace_once(forward, '    InitializeInputData(input, surfaceData.normalTS, inputData);',
        '''    InitializeInputData(input, surfaceData.normalTS, inputData);
    inputData.normalWS = GroundReliefNormal(input.positionWS, inputData.normalWS, groundRelief);''')
    forward = replace_once(forward, '#include "GroundSurfaceLayers.hlsl"',
        '#include "GroundSurfaceLayers.hlsl"\n#include "VillageWetReflection.hlsl"')
    forward = replace_once(forward, '    color.rgb = ClampExposed(',
        '    color.rgb += VillageWetStoneReflection(inputData, surfaceData, _GroundKind);\n    color.rgb = ClampExposed(')
    forward = replace_once(forward, '    URP_LIGHT_ACCUM4 color = UniversalFragmentPBR(',
        '''    projectScreenSpaceReceiver = groundReceiver;
    projectReflectionFallbackWeight = groundFallback;
    cityRoadReflection = CityRoadTrace(inputData.positionWS, inputData.normalWS, inputData.viewDirectionWS,
        inputData.normalizedScreenSpaceUV, surfaceData.smoothness);
    URP_LIGHT_ACCUM4 color = UniversalFragmentPBR(''')
    depth = build_depth_normals((packages[0].parent / 'LitDepthNormalsPass.hlsl').read_text(encoding='utf-8'), 'Ground')
    header = '// Generated by tools/build-ground-surface-shader.py; edit its hooks or GroundSurfaceLayers.hlsl.\n'
    return {path: '\n'.join(line.rstrip() for line in value.splitlines()) + '\n'
            for path, value in {
                SHADERS / 'GroundSurfaceLit.shader': header + shader,
                SHADERS / 'GroundSurfaceInput.hlsl': header + shader_input,
                SHADERS / 'GroundSurfaceForwardPass.hlsl': header + forward,
                SHADERS / 'GroundSurfaceDepthNormalsPass.hlsl': header + depth}.items()}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--check', action='store_true')
    args = parser.parse_args()
    for path, value in outputs().items():
        if args.check:
            if not path.exists() or path.read_text(encoding='utf-8') != value:
                raise ValueError('Regenerate ground shader: ' + str(path))
        else:
            path.write_text(value, encoding='utf-8', newline='\n')
        meta = Path(str(path) + '.meta')
        if not args.check and not meta.exists():
            importer = 'ShaderImporter' if path.suffix == '.shader' else 'ShaderIncludeImporter'
            guid = uuid.uuid5(uuid.NAMESPACE_URL, path.relative_to(ROOT).as_posix()).hex
            meta.write_text(f'fileFormatVersion: 2\nguid: {guid}\n{importer}:\n  externalObjects: {{}}\n  userData:\n  assetBundleName:\n  assetBundleVariant:\n', encoding='utf-8')
    print('Ground shader source hooks match the complete upstream passes.')


if __name__ == '__main__':
    main()
