"""Offline mineral finishes. Work in UV, bottom row first, before tint solving.

CC0 graphs in ArtSource/SurfaceMasks/MaterialMaker, original sources:
https://www.materialmaker.org/material?id=456   Cracked Asphalt (ySrGD)
https://www.materialmaker.org/material?id=2077  Neutral Brick (SindSieEcht)
https://www.materialmaker.org/material?id=2085  Neutral Plaster (SindSieEcht)
https://www.materialmaker.org/material?id=2076  Neutral Concrete (SindSieEcht)
https://www.materialmaker.org/material?id=438   Damaged Plaster Wall (Arnklit)
https://www.materialmaker.org/material?id=217   Stylized plaster (Tarox)

Repack with python tools/mineral_wear.py EXPORT_FOLDER after exporting the
numbered graphs at 2048 px, Material Maker 1.8 Blender preset. Pin the resulting
pack across drivers. No extra runtime resources or shader samples.
"""
from functools import lru_cache
from hashlib import sha256
from pathlib import Path

import numpy as np
import terrain_wear
import interior_wear
import hardware_wear
import textile_wear

PACK = Path(__file__).resolve().parents[1] / "ArtSource/SurfaceMasks/MaterialMaker/mineral.npz"
DIGEST = "f4b89a6bd6f96b0306fa4ee59746845a3549a5f4c1bec70d8bbaa66bc2654247"

# Graph and pigment strength. Distinct names keep the two churches and the
# road and village sheets independent even where they share a base recipe.
RECIPES = {
    "CityRoadAsphalt": (456, .034), "CityRoadMarking": (456, .068),
    "RoadAsphalt": (456, .048), "VillageAsphalt": (456, .052),
    "CityFacadeOldTownBrick": (2077, .067), "BarExteriorBrick": (2077, .056),
    "PlayerHomeBrickPlinth": (2077, .069), "SupermarketBrick": (2077, .058),
    "CityFringeMasonry": (2077, .068), "BuildingIndustrialFacadeSecondary": (2077, .076),
    "BuildingNightlifeFacadeSecondary": (2077, .052), "BuildingOldTownFacadePrimary": (2077, .073),
    "BarCeilingPlaster": (217, .032), "HomeCeilingPlaster": (217, .028),
    "SupermarketCeiling": (217, .031), "CityFacadeResidentialCool": (2076, .048),
    "VillageAbandonedPlaster": (438, .077), "PlayerHomeStuccoRepair": (438, .048),
    "PortWarehousePlaster": (438, .061), "BuildingOldTownFacadeSecondary": (2085, .065),
    "BarExteriorPlaster": (2085, .061), "RoadInteriorPaint": (2085, .033),
    "RoadMasonry": (2085, .059), "RoadWallPaint": (2085, .041),
    "VillagePlaster": (2085, .063), "VillageWallPaint": (2085, .037),
    "PlayerHomeStuccoPrimary": (2085, .058), "SupermarketWallAtlas": (2085, .043),
    "StairwellWallPaint": (2085, .041), "SupermarketWallPaint": (2085, .037),
    "BuildingNightlifeFacadePrimary": (2085, .053), "BuildingNightlifePlinth": (2085, .072),
    "CityFacadeNightlifeMagenta": (2085, .052), "ChurchPlaster": (2085, .048),
    "ChurchInteriorPlaster": (2085, .032),
}


def key(graph):
    return f"mm{graph}_" + ("albedo" if graph == 217 else "displace")


def pack(folder):
    import subprocess
    channels = {}
    for graph in sorted({recipe[0] for recipe in RECIPES.values()}, key=key):
        source = key(graph)[2:] + (".png" if graph == 217 else ".exr")
        raw = subprocess.check_output([
            "ffmpeg", "-v", "error", "-i", str(folder / source),
            "-vf", "scale=768:768:flags=area,format=rgb24", "-f", "rawvideo", "-",
        ])
        rgb = np.frombuffer(raw, np.uint8).reshape(768, 768, 3)
        channels[key(graph)] = rgb[..., 1 if graph == 217 else 0].copy()
    np.savez_compressed(PACK, **channels)
    print(sha256(PACK.read_bytes()).hexdigest())


@lru_cache(maxsize=6)
def field(graph):
    if sha256(PACK.read_bytes()).hexdigest() != DIGEST:
        raise ValueError("Material Maker mineral pack drifted")
    with np.load(PACK, allow_pickle=False) as archive:
        src = archive[key(graph)][::-1].astype(np.float32)
    # The masonry graph has its own mortar, and the road has deep potholes.
    # Keep only their interior grain. Randomising its phase avoids a second
    # course grid, and leaves the host's joints, rut and patch masks in charge.
    if graph in (2077, 456):
        src = np.maximum(src, 162 if graph == 2077 else 112)
    n = len(src)
    freq = np.fft.fftfreq(n)
    radius = freq[None, :] ** 2 + freq[:, None] ** 2
    spectrum = np.fft.fft2(src)
    if graph in (2077, 456):
        phase = np.fft.fft2(np.random.default_rng(graph).standard_normal(src.shape))
        spectrum *= phase / np.maximum(np.abs(phase), 1e-8)
    # Remove broad lighting changes and feather sharp chip rims. On damaged
    # plaster select the top coat only, never the revealed donor brick below.
    if graph == 438:
        spectrum = np.fft.fft2(np.maximum(src, 220))
    sigma = {456: 2., 2077: 7., 438: 19., 2085: 14.}.get(graph, 10.)
    band = np.exp(-12 * radius) - np.exp(-2 * np.pi**2 * sigma**2 * radius)
    grain = np.fft.ifft2(spectrum * band).real.astype(np.float32)
    if graph in (438, 2085):
        # Do not stamp the same distinctive cavity into every wall. Preserve
        # the graph's fine pore spectrum, but localise erosion with the top
        # coat mask. The damaged donor's exposed brick faces stay excluded.
        noise = np.fft.fft2(np.random.default_rng(graph).standard_normal(src.shape))
        noise /= np.maximum(np.abs(noise), 1e-8)
        fine = np.exp(-9 * radius) - np.exp(-190 * radius)
        pores = np.fft.ifft2(spectrum * fine * noise).real.astype(np.float32)
        pores /= pores.std()
        if graph == 438:
            coating = np.fft.ifft2(spectrum * np.exp(-2600 * radius)).real
            exposed = np.clip((245 - coating) / 23, 0, 1)
            grain = pores * (.3 + .6 * exposed) - 1.3 * exposed
        else:
            grain = .72 * pores + .38 * np.clip(grain / grain.std(), -2.6, 2.)
        grain -= grain.mean()
    return np.clip(grain / grain.std(), -2.9, 2.4)


def opening_mask(row, size):
    from PIL import Image
    source = PACK.parents[3] / "Assets/Resources" / (row["source"] + ".png")
    with Image.open(source) as pigment:
        mask = pigment.convert("L").resize((size, size), Image.Resampling.BOX)
    return np.clip((np.asarray(mask, np.float32)[::-1] - 72) / 54, 0, 1)


def has_layer(name):
    return any(name in recipes for recipes in (
        RECIPES, terrain_wear.RECIPES, interior_wear.RECIPES, hardware_wear.RECIPES, textile_wear.SHEETS))


def layer(name, size, pitch=2.4, row=None):
    from PIL import Image
    if name in textile_wear.SHEETS:
        span = textile_wear.SHEETS[name][0]
        return textile_wear.tone(name, size), span, span, 1, 1
    if name in hardware_wear.RECIPES:
        span = hardware_wear.RECIPES[name][2]
        return hardware_wear.tone(name, size), span, span, 1, 1
    if name in interior_wear.RECIPES:
        span = interior_wear.RECIPES[name][2]
        return interior_wear.tone(name, size), span, span, 1, 1
    if name == "CityEastGroundTransition":
        return terrain_wear.transition(size), 24., 8., 1, 1
    if name in terrain_wear.RECIPES:
        w = h = terrain_wear.RECIPES[name][2]
        if row and row["layout"] == "full_face":
            w, _, h = row["reference_dimensions_m"]
        if row and row["layout"] == "bay_grid":
            w, h = 10., 9.4
        tone = terrain_wear.tone(name, size, (w, h))
        if row and row["layout"] == "bay_grid":
            tone *= opening_mask(row, size)
        return tone, w, h, 1, 1
    graph, strength = RECIPES[name]
    src = field(graph)
    seed = int.from_bytes(sha256(name.encode()).digest()[:4], "little")
    rng = np.random.default_rng(seed)
    layout = row["layout"] if row else "repeat"
    if row:
        pitch = row["meters_per_tile"]
    w, d, h = (row or {}).get("reference_dimensions_m") or (pitch, pitch, pitch)
    if layout == "bay_grid":
        w, h = 10., 9.4
    nx, ny, gutter = {"building_side_atlas": (4, 1, .004),
                      "quadrant_atlas": (2, 2, .003)}.get(layout, (1, 1, 0.))
    rows, cols = size // ny, size // nx
    border = round(gutter * size)
    tone = np.zeros((size, size), np.float32)
    width = np.empty((1, size), np.float32)
    period = 1.75 if graph == 456 else 3.1
    for j in range(ny):
        for i in range(nx):
            span = d if i >= 2 else w
            dst = tone[j*rows:(j+1)*rows, i*cols:(i+1)*cols]
            width[:, i*cols:(i+1)*cols] = span * size / (cols - 2*border)
            # Whole periods close repeated sheets. Two differently oriented
            # passes soften repetition while preserving the physical scale.
            for k, weight in enumerate((1., .56)):
                fx = max(1, round(span / period * (1 if k == 0 else .57)))
                fy = max(1, round(h / period * (1 if k == 0 else .57)))
                source = np.roll(np.rot90(src, k), rng.integers(0, len(src), 2), (0, 1))
                tile = Image.fromarray(source).resize(
                    (max(1, round(cols / fx)), max(1, round(rows / fy))),
                    Image.Resampling.BILINEAR)
                # Interpolate at the exact fractional phase, even when a
                # physical period spans a non-integer number of texels.
                def axis(count, repeats, samples):
                    t = np.arange(count, dtype=np.float32) + .5
                    t = np.clip(t - border, 0, count - 2*border) / (count - 2*border)
                    p = t * repeats * samples - .5
                    index = np.floor(p).astype(np.int32)
                    return index % samples, (index + 1) % samples, (p - index).astype(np.float32)

                x0, x1, a = axis(cols, fx, tile.width)
                y0, y1, b = axis(rows, fy, tile.height)
                data = np.asarray(tile)
                x = data[:, x0] * (1 - a) + data[:, x1] * a
                dst += weight * (x[y0] * (1 - b[:, None]) + x[y1] * b[:, None])
    # Calibrate at pigment resolution, never amplify aliasing on coarse mips.
    tone -= tone.mean()
    tone *= strength / max(.55, float(tone.std()))
    if layout == "bay_grid":
        # Dark cut-outs in the authored bay sheets are openings. Fade the
        # effect at their reveal, including on the half-resolution response.
        tone *= opening_mask(row, size)
    if name == "CityRoadMarking":
        tone = np.minimum(tone, .018)
    return np.clip(tone, -.28, .2), width, h * size / (rows - 2*border), nx, ny


def apply(name, values, kind, pitch=2.4, row=None):
    if not has_layer(name):
        return values
    size = len(values)
    tone, width, height, nx, ny = layer(name, size, pitch, row)
    if kind == "albedo":
        values[..., :3] *= 1 + tone[..., None]
    else:
        relief = tone * .00125
        rough = -.48 * tone
        cavity = np.maximum(0, -tone) * .34
        if kind == "ground":
            values[..., 0] -= 2 * rough
            values[..., 1] += relief / .0015
            values[..., 2] += cavity
        elif kind == "response":
            for axis, span, count in ((1, width, nx), (0, height, ny)):
                slope = (np.roll(relief, -1, axis) - np.roll(relief, 1, axis)) * size / (4 * span)
                if count > 1 or nx > 1 or (axis == 0 and name == "CityEastGroundTransition"):
                    view = np.moveaxis(slope, axis, 0)
                    view[::size//count] = view[size//count-1::size//count] = 0
                values[..., 1-axis] += slope
            values[..., 2] += rough
            values[..., 3] -= cavity
        else:
            raise ValueError(kind)
    return np.clip(values, 0, 1, out=values)



@lru_cache(maxsize=12)
def _chart_layer(name, pitch, size):
    return layer(name, size, pitch)[0]


def chart(name, u, v, pitch, density):
    """Sample a footprint-filtered mask in the host mesh's metric coordinates."""
    size = min(1024, 2 ** max(4, int(np.ceil(np.log2(pitch * density)))))
    texture = _chart_layer(name, pitch, size)
    x, y = (u / pitch % 1) * size - .5, (v / pitch % 1) * size - .5
    i, j = np.floor(x).astype(int), np.floor(y).astype(int)
    fx, fy = x - i, y - j
    a, b = i % size, (i + 1) % size
    c, d = j % size, (j + 1) % size
    low = texture[c, a] * (1 - fx) + texture[c, b] * fx
    high = texture[d, a] * (1 - fx) + texture[d, b] * fx
    return low * (1 - fy) + high * fy


if __name__ == "__main__":
    import sys
    pack(Path(sys.argv[1]))
