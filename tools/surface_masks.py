"""Offline CC0 source catalog. Keep scans out of Unity's imported assets."""
from hashlib import sha256
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1] / "ArtSource/SurfaceMasks"

# https://docs.ambientcg.com/license/ — Opacity only, from the 1K-PNG archives.
# https://ambientcg.com/view?id=SurfaceImperfections003
SMEARS = "SurfaceImperfections003_1K-PNG_Opacity.png"
# https://ambientcg.com/view?id=SurfaceImperfections007
DROPS = "SurfaceImperfections007_1K-PNG_Opacity.png"
# https://polyhaven.com/a/fine_grained_wood — CC0, https://polyhaven.com/license
WOOD = "fine_grained_wood_col_1k.png"
LACQUER = "fine_grained_wood_rough_1k.png"
# https://ambientcg.com/view?id=Scratches001
SCRATCHES = "Scratches001_1K-PNG_Opacity.png"
# https://polyhaven.com/a/brown_leather
LEATHER = "brown_leather_albedo_1k.png"
HIDE_ROUGHNESS = "brown_leather_rough_1k.png"
# https://polyhaven.com/a/rusty_iron
OXIDE = "rusty_iron_rough_1k.png"
# https://polyhaven.com/a/peeling_painted_wall
PAINT = "peeling_painted_wall_diff_1k.png"
# https://polyhaven.com/a/damaged_concrete_floor
CONCRETE = "damaged_concrete_floor_diff_1k.png"
CONCRETE_ROUGH = "damaged_concrete_floor_rough_1k.png"
# https://polyhaven.com/a/asphalt_02
ASPHALT = "asphalt_02_diff_1k.png"
# https://polyhaven.com/a/rough_plaster_broken
PLASTER = "rough_plaster_broken_diff_1k.png"
PLASTER_DEPTH = "rough_plaster_broken_disp_1k.png"
CHECKSUMS = {
    PLASTER: "0d220e1aefc3f002a80c7a88c9f1605a13e93f1dcc1b554c2274b1c8a240a6f6",
    PLASTER_DEPTH: "a48c74359d84184c28f9d28c8c8f6629e77eda573a5f94a96f8c15b6f11dba40",
    CONCRETE: "1be8dc9525c1f11a700fdc733673c854fbe9f98d16b679ed943e64c59918d8ac",
    CONCRETE_ROUGH: "624cfcb6e66d7cca461086c942787cbe6daad9e9d1b92837bd199cd37a532b2e",
    ASPHALT: "68f85c76965ea664d500839c7ffe28fc7f2ddd297db32323dd63976589316bd3",
    SMEARS: "18c71b306bcc97158e0487b09c7a6ed6ced38e4abae018fa18dc55ec553245c7",
    DROPS: "5afc64665e57d6b9e26514e719594b1b9ee347e42875ee9a18dbba9a4b2d5d91",
    WOOD: "61dfb743d7f6364ac328f697f8e5707f66cb4c1f576e93d516db6ba47db5ec47",
    LACQUER: "0e8cd8d6f16e7a05278ed45f11b51fb6e5d227e71c71d5a556f1a939d513694d",
    SCRATCHES: "b4b88d19ac8b8432f560f71c9b797cdc197d8bc34f09de0efc1501438c5cdc45",
    LEATHER: "24f8bf54ee3b436f3077eacefb710ab77f62772fb75c5298e862854b597cd664",
    HIDE_ROUGHNESS: "80f3b3b886e2ca6deb1b54559457fc50945745df021c7773e39e1bebc9d8daa1",
    OXIDE: "516d6f0db648a7e38fc36357103d1f2f57fcc278cb6869f4df326affc41e3aa3",
    PAINT: "d4e58ab63195cb4e7ad7f7deea423407e8f3b2df8697d6e0e5602c01cfbdacec",
}


def verified(name):
    path = ROOT / name
    if sha256(path.read_bytes()).hexdigest() != CHECKSUMS[name]:
        raise ValueError(f"Unexpected CC0 mask: {name}")
    return path


def grey(name, size):
    """Read coverage or luminance in source units, retaining 16-bit precision."""
    import numpy as np
    from PIL import Image

    with Image.open(verified(name)) as source:
        data = source.convert("F") if source.mode == "I;16" else source.convert("L").convert("F")
        return np.asarray(data.resize(size, Image.Resampling.BOX), dtype=np.float64)


def normalized(field):
    return (field - field.mean()) / max(field.std(), 1.)
