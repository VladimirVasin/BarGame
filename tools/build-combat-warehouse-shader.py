#!/usr/bin/env python3
"""Retain complete project Lit/URP passes while adding bounded warehouse wear sampling.

Surface response extends Forward; corpse clipping shares the albedo sampler in
every pass. All passes use the same extended UnityPerMaterial layout, preserving
SRP batching. --check detects an upstream project Lit/URP change; no package or
shared shader is modified.
"""
import argparse
from pathlib import Path
from world_lit_source import read_world_lit
import uuid
from surface_depth_normals import build_depth_normals

ROOT = Path(__file__).resolve().parents[1]
SHADERS = ROOT / "Assets/Resources/Shaders"


def once(source, old, new):
    if source.count(old) != 1:
        raise ValueError("Warehouse shader upstream hook changed: " + old[:100])
    return source.replace(old, new, 1)


def outputs():
    packages = list((ROOT / "Library/PackageCache").glob(
        "com.unity.render-pipelines.universal@*/Shaders/LitInput.hlsl"))
    if len(packages) != 1:
        raise ValueError("Expected one imported URP LitInput source")
    source_folder = packages[0].parent
    shader = read_world_lit(SHADERS)
    # Warehouse supplies its own surface UV/roughness hooks and brush frame.
    # Both paths reuse DirectionalMetalLighting, never stack forward wrappers.
    shader = shader.replace('            #include "ProjectLitDirectionalLighting.hlsl"\n', '')
    shader = shader.replace('            #define InitializeStandardLitSurfaceData ProjectLitSurfaceData\n', '')
    shader = shader.replace('            #undef InitializeStandardLitSurfaceData\n', '')
    shader = shader.replace('            #define BlendDistanceFog(color, positionCS) ProjectLitBlendDistanceFog(color, positionCS, inputData.positionWS.y)\n', '')
    shader = shader.replace('            #undef BlendDistanceFog\n', '')
    shader = shader.replace('#define UniversalFragmentPBR ProjectLitFragmentPBR',
                            '#define UniversalFragmentPBR WarehouseFragmentPBR')
    shader = shader[shader.index('Shader "'):]
    shader = once(shader, 'Shader "Bar Promenade/Lit"',
                  'Shader "Bar Promenade/Warehouse Surface"')
    shader = once(shader, '    Properties\n    {', '''    Properties
    {
        _WarehouseMaterialResponse("Unique slopes / roughness / cavity", 2D) = "gray" {}
        _WarehouseResponseStrength("Physical material response", Range(0,1)) = 0
        _WarehouseNormalStrength("Near material relief", Range(0,1)) = 0
        _WarehouseAnisotropy("Directional metal response", Range(0,0.55)) = 0
        _WarehouseWetReflection("Local wet reflection", Range(0,1)) = 0
        _WarehouseAuxRect("Bounded auxiliary surface patch", Vector) = (1,1,0,0)
        _WarehouseAuxiliary("Auxiliary surface coordinates", Float) = 0
        [HideInInspector] _CorpseDecay("Corpse material decay", Range(0,1)) = 0
        [HideInInspector] _CorpseSeed("Corpse material pattern", Float) = 0''')
    shader = shader.replace('#pragma target 2.0', '#pragma target 3.5', 1)
    shader = shader.replace(
        '#include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"',
        '#include "WarehouseSurfaceInput.hlsl"')
    shader = once(shader,
        '#include "Packages/com.unity.render-pipelines.universal/Shaders/LitForwardPass.hlsl"',
        '#include "WarehouseSurfaceForwardPass.hlsl"')
    shader = once(shader,
        '#include "Packages/com.unity.render-pipelines.universal/Shaders/LitDepthNormalsPass.hlsl"',
        '#include "WarehouseSurfaceDepthNormalsPass.hlsl"')
    depth_start = shader.index('Name "DepthNormals"')
    shader = shader[:depth_start] + shader[depth_start:].replace('#pragma target 2.0', '#pragma target 3.5', 1)
    shader = once(shader,
        '#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"',
        '#include "WarehouseDirectionalLighting.hlsl"')
    shader_input = packages[0].read_text(encoding="utf-8")
    shader_input = once(shader_input, 'UNITY_TEXTURE_STREAMING_DEBUG_VARS;\nCBUFFER_END', '''UNITY_TEXTURE_STREAMING_DEBUG_VARS;
half _WarehouseResponseStrength;
half _WarehouseNormalStrength;
half _WarehouseAnisotropy;
half _WarehouseWetReflection;
float4 _WarehouseAuxRect;
half _WarehouseAuxiliary;
half _CorpseDecay;
float _CorpseSeed;
CBUFFER_END''')
    # Keep breakup on the shared base-map sampler used by the URP passes.
    shader_input = once(shader_input,
        'half4 SampleBaseMap(float2 uv)          { return SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv); }',
        '''#if defined(WAREHOUSE_CORPSE_DECAY)
#include "WarehouseCorpseDecay.hlsl"
#endif
half4 SampleBaseMap(float2 uv)
{
    half4 albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv);
#if defined(WAREHOUSE_CORPSE_DECAY)
    albedo.rgb *= WarehouseCorpseBreakup(uv);
#endif
    return albedo;
}''')
    forward = (source_folder / "LitForwardPass.hlsl").read_text(encoding="utf-8")
    forward = forward.replace('"LitInput.hlsl"', '"WarehouseSurfaceInput.hlsl"')
    forward = once(forward, 'struct Attributes\n{',
                   '#include "WarehouseSurfaceLayers.hlsl"\n#include "WarehouseReflection.hlsl"\n\nstruct Attributes\n{')
    forward = once(forward, '    float2 uv                       : TEXCOORD0;',
                   '    float2 uv                       : TEXCOORD0;\n    float2 warehouseMetres          : TEXCOORD11;')
    forward = once(forward, '    output.uv = TRANSFORM_TEX(input.texcoord, _BaseMap);',
                   '    output.uv = TRANSFORM_TEX(input.texcoord, _BaseMap);\n    output.warehouseMetres = input.staticLightmapUV;')
    forward = once(forward, '    InitializeStandardLitSurfaceData(input.uv, surfaceData);',
        '''    float2 warehouseSurfaceUv = WarehouseSurfaceUv(input.uv, input.warehouseMetres);
    InitializeStandardLitSurfaceData(warehouseSurfaceUv, surfaceData);
    half2 warehouseSlope;
    ApplyWarehouseSurface(input.positionWS, warehouseSurfaceUv, surfaceData, warehouseSlope);''')
    forward = once(forward, '    InitializeInputData(input, surfaceData.normalTS, inputData);',
        '''    InitializeInputData(input, surfaceData.normalTS, inputData);
    ApplyWarehouseNormal(input.positionWS, warehouseSurfaceUv, warehouseSlope, inputData.normalWS);''')
    forward = once(forward, '    URP_LIGHT_ACCUM4 color = UniversalFragmentPBR(',
        '''    ApplyWarehouseWetSmoothness(input.positionWS, inputData.normalWS, surfaceData);
    projectScreenSpaceReceiver = WarehouseScreenSpaceReceiver(input.positionWS, inputData.normalWS);
    WarehouseSetBrushFrame(input.positionWS, warehouseSurfaceUv, inputData.normalWS);
    URP_LIGHT_ACCUM4 color = UniversalFragmentPBR(''')
    forward = once(forward, '    color.rgb = ClampExposed(',
        '''    color.rgb += WarehouseWetReflection(input.positionWS, inputData.normalWS,
        inputData.viewDirectionWS, surfaceData);
    color.rgb = ClampExposed(''')
    # Corpse snapshots are runtime-created materials. Their clipping variant
    # must exist in players even if no authored warehouse material uses alpha
    # testing. Keep a separate, always-clipped shader instead of retaining
    # otherwise unused alpha variants for all ordinary warehouse materials.
    corpse_shader = once(shader, 'Shader "Bar Promenade/Warehouse Surface"',
                         'Shader "Bar Promenade/Warehouse Corpse Surface"')
    corpse_shader = corpse_shader.replace('            HLSLPROGRAM',
        '            HLSLPROGRAM\n            #define WAREHOUSE_CORPSE_DECAY 1')
    corpse_shader = corpse_shader.replace('            #pragma shader_feature_local_fragment _ALPHATEST_ON',
        '            #define _ALPHATEST_ON 1').replace('            #pragma shader_feature_local _ALPHATEST_ON',
        '            #define _ALPHATEST_ON 1')
    header = '// Generated by tools/build-combat-warehouse-shader.py; edit its hooks or WarehouseSurfaceLayers.hlsl.\n'
    depth = build_depth_normals((source_folder / 'LitDepthNormalsPass.hlsl').read_text(encoding='utf-8'), 'Warehouse')
    return {SHADERS / name: header + '\n'.join(line.rstrip() for line in value.splitlines()) + '\n'
            for name, value in {
                'WarehouseSurface.shader': shader,
                'WarehouseCorpseSurface.shader': corpse_shader,
                'WarehouseSurfaceInput.hlsl': shader_input,
                'WarehouseSurfaceForwardPass.hlsl': forward,
                'WarehouseSurfaceDepthNormalsPass.hlsl': depth}.items()}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--check', action='store_true')
    args = parser.parse_args()
    for path, value in outputs().items():
        if args.check:
            if not path.exists() or path.read_text(encoding='utf-8') != value:
                raise ValueError('Regenerate warehouse shader: ' + str(path))
        else:
            path.write_text(value, encoding='utf-8', newline='\n')
            meta = Path(str(path) + '.meta')
            if not meta.exists():
                importer = 'ShaderImporter' if path.suffix == '.shader' else 'ShaderIncludeImporter'
                guid = uuid.uuid5(uuid.NAMESPACE_URL, path.relative_to(ROOT).as_posix()).hex
                meta.write_text(f'fileFormatVersion: 2\nguid: {guid}\n{importer}:\n  externalObjects: {{}}\n  userData:\n  assetBundleName:\n  assetBundleVariant:\n', encoding='utf-8')
    print('Warehouse shader hooks retain the upstream project Lit/URP passes and material layout.')


if __name__ == '__main__':
    main()
