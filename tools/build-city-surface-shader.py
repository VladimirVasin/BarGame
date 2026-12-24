"""Derive complete current URP Lit and wind passes around city material data."""
import argparse
import importlib.util
import re
import uuid
from pathlib import Path

from world_lit_source import specialize_opaque_surface

ROOT = Path(__file__).resolve().parents[1]
SHADERS = ROOT / "Assets/Resources/Shaders"


def facade_array(source, lit):
    """Specialise only the opaque colour pass. All auxiliary passes share CitySurfaceInput."""
    start = lit.index('Shader "')
    end = lit.index('            #include "CitySurfaceInput.hlsl"', start)
    shader = source.once(lit[start:end], 'Shader "Bar Promenade/City Surface"',
                         'Shader "Bar Promenade/City Facade Array"')
    shader = source.once(shader, '    Properties\n    {', '''    Properties
    {
        [NoScaleOffset] _FacadeAlbedoArray("Facade albedos", 2DArray) = "" {}
        [NoScaleOffset] _FacadeResponseArray("Facade responses", 2DArray) = "" {}''')
    shader = source.once(shader, '"Physical material response", Range(0,1)) = 0',
                         '"Physical material response", Range(0,1)) = 1')
    shader = source.once(shader, '#pragma target 3.5', '#pragma target 3.5\n            #pragma require 2darray')
    shader = source.once(shader, '#pragma vertex LitPassVertex', '#pragma vertex FacadeVertex')
    shader = source.once(shader, '#pragma fragment LitPassFragment', '#pragma fragment FacadeFragment')
    # Each facade batch is a unique mesh with finish data in the vertices.
    skip = ("#pragma shader_feature", "DOTS.hlsl", "ProbeVolumeVariants.hlsl",
            "FoveatedRenderingKeywords.hlsl", "multi_compile_instancing", "instancing_options")
    shader = re.sub(r"            // -+\n            // (Material Keywords|GPU Instancing)\n", "", shader)
    shader = "".join(line for line in shader.splitlines(keepends=True)
                     if not (line.lstrip().startswith("#") and any(tag in line for tag in skip)))
    shader += '''            #include "CityFacadeArrayPass.hlsl"
            ENDHLSL
        }

'''
    # The optional XR pass is absent in a non-XR Metal player. An unresolved
    # UsePass there invalidates the entire subshader, including ForwardLit.
    for name in ("ShadowCaster", "DepthOnly", "DepthNormals", "MotionVectors"):
        if f'Name "{name}"' not in lit:
            raise ValueError("Missing City auxiliary pass: " + name)
        shader += f'        UsePass "Bar Promenade/City Surface/{name.upper()}"\n'
    return shader + '''    }
    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
'''


def facade_array_pass():
    """Only distant, opaque static sheets reach this forward pass."""
    return '''#include "CitySurfaceInput.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DistanceFog.hlsl"
#include "CityValleyFog.hlsl"
#include "CityFacadeBake.hlsl"

TEXTURE2D_ARRAY(_FacadeAlbedoArray); SAMPLER(sampler_FacadeAlbedoArray);
TEXTURE2D_ARRAY(_FacadeResponseArray); SAMPLER(sampler_FacadeResponseArray);
static float4 facadeTint, facadeSheet, facadeFinish, facadeSource;

// Full-strength SurfaceMaterialResponse at distance. Relief is already zero
// beyond 10.5 m. Skip its tangent reconstruction and the close reflection path.
void FacadeSurfaceData(float2 uv, out SurfaceData surface)
{
    half4 pigment = SAMPLE_TEXTURE2D_ARRAY(_FacadeAlbedoArray, sampler_FacadeAlbedoArray, uv, facadeSheet.x);
    half4 response = SAMPLE_TEXTURE2D_ARRAY(_FacadeResponseArray, sampler_FacadeResponseArray, uv, facadeSheet.x);
    half hollow = saturate(1.0h - response.a);
    surface = (SurfaceData)0;
    surface.albedo = pigment.rgb * facadeTint.rgb * (1.0h - .125h * hollow);
    surface.alpha = 1;
    surface.metallic = facadeSheet.y;
    surface.smoothness = (1.0h - response.b) * (1.0h - .18h * hollow);
    surface.normalTS = half3(0, 0, 1);
    surface.occlusion = response.a;
}

URP_LIGHT_ACCUM3 FacadeFog(URP_LIGHT_ACCUM3 color, float4 positionCS,
    InputData inputData, SurfaceData surfaceData)
{
    color += CityBakedIrradiance(inputData.positionWS, inputData.normalWS, facadeSheet.w) * surfaceData.albedo;
    float fog = ComputeFogFactorZ0ToFar(max(DistanceFogNearToFarZ(positionCS), 0.0));
    return MixFog(color, CityValleyFogFactor(fog, inputData.positionWS.y));
}

// Limit the substitutions to the finish include. Its original object
// frame was lost in batching. Source.w selects X (wide) or Z (narrow).
#define _FacadeFinish facadeFinish
#define _FacadeDecks float2(facadeTint.a, facadeSheet.z)
#define _CityWindGeometry 0
#define TransformWorldToObject(world) facadeSource.xyz
#define TransformWorldToObjectDir(normal) float3(1.0 - facadeSource.w, 0.0, facadeSource.w)
#include "CityFacadeFinish.hlsl"
#undef TransformWorldToObjectDir
#undef TransformWorldToObject
#undef _FacadeFinish
#undef _FacadeDecks
#undef _CityWindGeometry

#define ApplySceneMaterialNormal(world, uv, slope, normal)
#define InitializeStandardLitSurfaceData FacadeSurfaceData
#define BlendDistanceFog(color, positionCS) FacadeFog(color, positionCS, inputData, surfaceData)
#include "CitySurfaceForwardPass.hlsl"
#undef BlendDistanceFog
#undef InitializeStandardLitSurfaceData
#undef ApplySceneMaterialNormal

struct FacadeAttributes
{
    Attributes lit;
    float4 tint : TEXCOORD3;
    float4 sheet : TEXCOORD4;
    float4 finish : TEXCOORD5;
    float4 source : TEXCOORD6;
};

struct FacadeVaryings
{
    Varyings lit;
    nointerpolation float4 tint : TEXCOORD8;
    nointerpolation float4 sheet : TEXCOORD9;
    nointerpolation float4 finish : TEXCOORD10;
    float4 source : TEXCOORD11;
};

FacadeVaryings FacadeVertex(FacadeAttributes input)
{
    FacadeVaryings output;
    output.lit = LitPassVertex(input.lit);
    output.lit.uv = input.lit.texcoord;
    output.tint = input.tint;
    output.sheet = input.sheet;
    output.finish = input.finish;
    output.source = input.source;
    return output;
}

void FacadeFragment(FacadeVaryings input, out half4 color : SV_Target0
#ifdef _WRITE_RENDERING_LAYERS
    , out uint layers : SV_Target1
#endif
)
{
    facadeTint = input.tint;
    facadeSheet = input.sheet;
    facadeFinish = input.finish;
    facadeSource = input.source;
    LitPassFragment(input.lit, color
#ifdef _WRITE_RENDERING_LAYERS
        , layers
#endif
    );
}
'''


def outputs():
    path = ROOT / "tools/build-mothers-house-shader.py"
    spec = importlib.util.spec_from_file_location("house_surface_shader_source", path)
    source = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(source)
    result = {}
    header = "// Generated by tools/build-city-surface-shader.py; preserve complete URP passes and wind.\n"
    for old_path, value in source.outputs().items():
        name = old_path.name.replace("MothersHouseSurface.shader", "CitySurfaceLit.shader").replace("MothersHouse", "City")
        value = value[value.index('\n')+1:]
        value = value.replace("MothersHouseSurface", "CitySurface").replace(
            'Shader "Bar Promenade/Mothers House Surface"', 'Shader "Bar Promenade/City Surface"')
        if name == "CitySurfaceInput.hlsl":
            value = source.once(value, "CBUFFER_START(UnityPerMaterial)",
                                "CBUFFER_START(UnityPerMaterial)\nfloat _CityWindGeometry;\nfloat4 _FacadeFinish;\nfloat4 _FacadeDecks;")
        if name == "CitySurfaceLit.shader":
            value = source.once(value, '    Properties\n    {', '    Properties\n    {\n        [HideInInspector] _CityWindGeometry("City wind geometry", Float) = 0\n        [HideInInspector] _FacadeFinish("Facade finish", Vector) = (0,0,0,0)\n        [HideInInspector] _FacadeDecks("Facade deck bounds", Vector) = (0,0,0,0)')
        if name == "CitySurfaceForwardPass.hlsl":
            value = source.once(value, '#include "CitySurfaceInput.hlsl"',
                                '#include "CitySurfaceInput.hlsl"\n#include "CityFacadeFinish.hlsl"')
            normal = "    ApplySceneMaterialNormal(input.positionWS, input.uv, sceneMaterialHeightSlope, inputData.normalWS);"
            value = source.once(value, normal, normal + "\n    half contact = ApplyCityFinish(input.positionWS, inputData.normalWS, surfaceData);")
            fog = "    color.rgb = ClampExposed("
            value = source.once(value, fog, "    color.rgb *= 1.0h - contact;\n" + fog)
        result[SHADERS/name] = header+value
    foliage = (SHADERS/"LitFoliage.shader").read_text(encoding="utf8")
    foliage = foliage[foliage.index('Shader "'):]
    foliage = source.once(foliage,'Shader "Bar Promenade/Lit Foliage"',
                          'Shader "Bar Promenade/City Surface Foliage"')
    foliage = source.once(foliage,'    Properties\n    {','''    Properties
    {
        [HideInInspector] _FacadeFinish("Facade finish", Vector) = (0,0,0,0)
        [HideInInspector] _FacadeDecks("Facade deck bounds", Vector) = (0,0,0,0)
        [HideInInspector] _CityWindGeometry("City wind geometry", Float) = 0
        [NoScaleOffset] _SceneMaterialResponse("Physical slopes / roughness / cavity", 2D) = "gray" {}
        _SceneResponseStrength("Physical material response", Range(0,1)) = 0
        _SceneNormalStrength("Near material relief", Range(0,1)) = 0''')
    foliage = foliage.replace('#include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"',
                              '#include "CitySurfaceInput.hlsl"')
    foliage = foliage.replace('#pragma target 2.0', '#pragma target 3.5', 1)
    foliage = source.once(foliage,
        '            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitForwardPass.hlsl"',
        '''            #include "SurfaceMaterialResponse.hlsl"
            #define PROJECT_LIT_SURFACE_RESPONSE(uv, surfaceData) ApplySceneMaterialResponse(uv, surfaceData)
            #include "ProjectLitDirectionalLighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "WarehouseAmbientVisibility.hlsl"
            #define UniversalFragmentPBR ProjectLitFragmentPBR
            #define InitializeStandardLitSurfaceData ProjectLitSurfaceData
            #define BlendDistanceFog(color, positionCS) ProjectLitBlendDistanceFog(color, positionCS, inputData.positionWS.y)
            #include "CitySurfaceForwardPass.hlsl"
            #undef BlendDistanceFog
            #undef InitializeStandardLitSurfaceData
            #undef UniversalFragmentPBR
            #undef PROJECT_LIT_SURFACE_RESPONSE''')
    def wind_vertex(entry, original, position, normal=None):
        if normal:
            deform = f"""                float3 normal = surface.{normal};
                CityWindSurfaceDisplaceNormal(surface.{position}, normal, input.wind);
                surface.{normal} = normal;"""
        else:
            deform = f"                CityWindSurfaceDisplace(surface.{position}, input.wind);"
        return f'''            #include "CityWindSurface.hlsl"
            struct CityWindAttributes
            {{
                Attributes surface;
                float4 wind : TEXCOORD3;
            }};

            Varyings {entry}(CityWindAttributes input)
            {{
                Attributes surface = input.surface;
                UNITY_SETUP_INSTANCE_ID(surface);
{deform}
                return {original}(surface);
            }}'''

    for entry, original, position, normal in (
        ("FoliageLitPassVertex", "LitPassVertex", "positionOS", "normalOS"),
        ("FoliageShadowPassVertex", "ShadowPassVertex", "positionOS", "normalOS"),
        ("FoliageDepthOnlyVertex", "DepthOnlyVertex", "position", None),
        ("FoliageDepthNormalsVertex", "DepthNormalsVertex", "positionOS", "normal"),
    ):
        pattern = r'            #include "MountainWindSway.hlsl"[^#]*?Varyings ' + entry + r'\(Attributes input\).*?\n            }'
        foliage, replacements = re.subn(pattern, wind_vertex(entry, original, position, normal), foliage, flags=re.DOTALL)
        if replacements != 1:
            raise ValueError("City wind vertex hook changed for " + entry)
    foliage = source.once(foliage, "#pragma vertex LitGBufferPassVertex", "#pragma vertex FoliageGBufferVertex")
    gbuffer = '            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/GBufferOutputFormat.hlsl"'
    foliage = source.once(foliage, gbuffer, gbuffer + "\n" +
                          wind_vertex("FoliageGBufferVertex", "LitGBufferPassVertex", "positionOS", "normalOS"))
    foliage = foliage.replace('Packages/com.unity.render-pipelines.universal/Shaders/Utils/ObjectMotionVectors.hlsl',
                              'CityWindSurfaceMotionVectors.hlsl')
    result[SHADERS/"CitySurfaceFoliage.shader"] = header+"\n".join(line.rstrip() for line in foliage.splitlines())+"\n"

    # Only Layered Ground accepts City SSR. LitDepthNormalsPass initializes
    # alpha to zero before its optional smoothness write. Keep normals, depth
    # and motion for GTAO and for rays hitting these surfaces from the road.
    for name in ("CitySurfaceLit.shader", "CitySurfaceFoliage.shader"):
        opaque = specialize_opaque_surface(result[SHADERS/name], ground=False)
        result[SHADERS/name] = source.once(opaque,
            "#pragma multi_compile _ _WRITE_SMOOTHNESS",
            "// Non-receiver. Keep URP's zero DepthNormals alpha for SSR.")

    motion = (SHADERS/"CityGrassMotionVectors.hlsl").read_text(encoding="utf8")
    motion = motion.replace("tools/build-city-grass-shader.py", "tools/build-city-surface-shader.py")
    motion = motion.replace("CITY_GRASS_MOTION_VECTORS", "CITY_WIND_SURFACE_MOTION_VECTORS")
    motion = motion.replace('#include "CityGrassWind.hlsl"', '#include "CityWindSurface.hlsl"')
    motion = source.once(motion, "float2 uv                   : TEXCOORD0; // rooted stem metadata also when alpha test is off",
                         "float2 uv                   : TEXCOORD0;\n    float4 wind                 : TEXCOORD3;")
    motion = source.once(motion, "CityGrassDisplace(currentPosition, input.uv);",
                         "CityWindSurfaceDisplace(currentPosition, input.wind);")
    motion = source.once(motion, "CityGrassPreviousPositionWS(prevPos, input.uv)",
                         "CityWindSurfacePositionWS(prevPos, input.wind, true)")
    result[SHADERS/"CityWindSurfaceMotionVectors.hlsl"] = motion
    facade_header = "// Generated by tools/build-city-surface-shader.py for static opaque facade meshes.\n"
    result[SHADERS / "CityFacadeArray.shader"] = facade_header + facade_array(source, result[SHADERS / "CitySurfaceLit.shader"])
    result[SHADERS / "CityFacadeArrayPass.hlsl"] = facade_header + facade_array_pass()
    return result


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--check", action="store_true")
    args = parser.parse_args()
    for path, data in outputs().items():
        if args.check:
            if not path.exists() or path.read_text(encoding="utf8") != data:
                raise ValueError("Regenerate city surface shader: "+str(path))
        else:
            if not path.exists() or path.read_text(encoding="utf8") != data:
                path.write_text(data,encoding="utf8",newline="\n")
            meta=Path(str(path)+".meta")
            if not meta.exists():
                kind="ShaderImporter" if path.suffix==".shader" else "ShaderIncludeImporter"
                guid=uuid.uuid5(uuid.NAMESPACE_URL,path.relative_to(ROOT).as_posix()).hex
                meta.write_text(f"fileFormatVersion: 2\nguid: {guid}\n{kind}:\n  externalObjects: {{}}\n  userData:\n  assetBundleName:\n  assetBundleVariant:\n",encoding="utf8")
    print("City Lit, facade arrays and foliage retain the project lighting and shared material layout.")


if __name__ == "__main__":
    main()
