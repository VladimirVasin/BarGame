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
