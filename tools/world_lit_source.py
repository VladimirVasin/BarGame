"""World material generators inherit project Lit's passes, excluding the hero's contact finish."""
from pathlib import Path


def read_world_lit(shader_directory: Path) -> str:
    source = (shader_directory / "Lit.shader").read_text(encoding="utf-8")
    for hook in (
        '#include "HeroStreetSoil.hlsl"',
        '#define PROJECT_LIT_SURFACE_RESPONSE ApplyHeroStreetSoil',
        '#define InitializeStandardLitSurfaceData HeroStreetGBufferSurface',
    ):
        source = source.replace(f"            {hook}\n", "")
    stock_gbuffer = '#include "Packages/com.unity.render-pipelines.universal/Shaders/LitGBufferPass.hlsl"'
    return source.replace(stock_gbuffer + "\n            #undef InitializeStandardLitSurfaceData", stock_gbuffer)


def specialize_opaque_surface(shader: str, *, ground: bool) -> str:
    """Keep the Lit pass layout and specialize only the runtime-built opaque families."""
    # These meshes use runtime lights, probes and project-owned LOD swaps.
    # No baked lighting, LODGroup cross-fades or URP decal renderer. Their
    # physical response comes from packed surface maps, not Lit detail layers.
    # CitySurfaceLibrary excludes translucent and emissive donors. Alpha test
    # remains independent (the covered-passage graffiti enables it at runtime).
    unused = {
        "LIGHTMAP_ON", "DYNAMICLIGHTMAP_ON", "DIRLIGHTMAP_COMBINED",
        "LIGHTMAP_SHADOW_MIXING", "LIGHTMAP_BICUBIC_SAMPLING", "USE_LEGACY_LIGHTMAPS",
        "SHADOWS_SHADOWMASK", "LOD_FADE_CROSSFADE", "_DBUFFER_MRT1", "_DBUFFER_MRT2", "_DBUFFER_MRT3",
        "_SURFACE_TYPE_TRANSPARENT", "_ALPHAPREMULTIPLY_ON", "_ALPHAMODULATE_ON",
        "_TRANSPARENT_RECEIVE_FOG", "_EMISSION", "_PARALLAXMAP", "_OCCLUSIONMAP",
        "_DETAIL_MULX2", "_DETAIL_SCALED", "_SPECULAR_SETUP", "_SPECGLOSSMAP",
    }
    if ground:
        # GroundSurfaceLayers supplies relief and smoothness. Keep wet-road
        # history, its native SSR fallback and the two ground seam passes.
        unused.update(("_NORMALMAP", "_METALLICSPECGLOSSMAP", "_SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A"))
    else:
        # Only ground assigns projectScreenSpaceReceiver. Probes and local
        # cubemaps still apply to these surfaces, which still write depth.
        unused.add("_SCREEN_SPACE_REFLECTION")

    lines = []
    removed = set()
    for line in shader.splitlines(keepends=True):
        if line.lstrip().startswith(("#pragma shader_feature", "#pragma multi_compile")):
            keywords = set(line.split()[2:]) - {"_"}
            if keywords & unused:
                if keywords - unused:
                    raise ValueError("Check new choices on Lit variant axis: " + line.strip())
                removed.update(keywords)
                continue
        lines.append(line)
    if unused - removed:
        raise ValueError(f"Lit variant declarations changed: {sorted(unused - removed)}")
    return "".join(lines)
