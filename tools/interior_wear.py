"""Offline Material Maker finishes in bottom-up texture coordinates (NumPy/Blender).

CC0 sources at https://www.materialmaker.org/material?id=<id>:
Tarox 209 Scratches, MatteoKip 534 Cardboard, SindSieEcht 2081 Neutral
Ceramic and 2083 Neutral Leather. Repack numbered Blender exports from
Material Maker 1.8 (2048 px) with python tools/interior_wear.py <directory>.
"""
from functools import lru_cache
from hashlib import sha256
from pathlib import Path

import numpy as np

from terrain_wear import _axis

PACK = Path(__file__).resolve().parents[1] / "ArtSource/SurfaceMasks/MaterialMaker/interior.npz"
DIGEST = "5cc2df6ee1d2d2d6bf2a0cb6f854822cc9c90ba5e05a11b1c22cc0a6eb19979a"
KEYS = {209: "209_albedo", 534: "534_albedo", 2081: "2081_rough", 2083: "2083_rough"}

# Source, pigment amplitude, physical span. Unique floors use their actual
# extents. The bottle span describes just the strip of rolled closures.
RECIPES = {
    "HomeWallpaper": (534, .042, 1.9),
    "HomeRoomWallpaper": (534, .036, 1.9),
    "BarWallpaper": (534, .041, 1.8),
    "BarPaper": (534, .045, .55),
    "CityPoiPaper": (534, .039, .9),
    "CanneryCardboard": (534, .057, 1.),
    "SupermarketCardboard": (534, .054, .9),
    "BarWornLeather": (2083, .065, .9),
    "BarCeramic": (2081, .026, .42),
    "GardenTerracotta": (2081, .048, 1.),
    "BarBottleFinishes": (209, .15, .58),
    "HomeRoomLaminate": (209, .108, 1.2),
    "HomeWornLaminate": (209, .145, 1.2),
    "SupermarketCounter": (209, .125, 1.2),
    "SupermarketLinoleum": (209, .13, 2.4),
    "RoadLinoleum": (209, .14, 2.4),
    "VillageLinoleum": (209, .125, 1.2),
    "CanneryResin": (209, .145, 2.),
    "PawnshopFloor": (209, .162, 7.7),
    "SupermarketFloorRolls": (209, .19, 16.),
}


def pack(folder):
    import subprocess
    arrays = {}
    for key in KEYS.values():
        colour = key.endswith("albedo")
        raw = subprocess.check_output([
            "ffmpeg", "-v", "error", "-i", str(folder / (key + (".png" if colour else ".exr"))),
            "-vf", "scale=768:768:flags=area,format=rgb24", "-f", "rawvideo", "-",
        ])
        arrays["mm"+key] = np.frombuffer(raw, np.uint8).reshape(768, 768, 3)[..., int(colour)].copy()
    np.savez_compressed(PACK, **arrays)
    print(sha256(PACK.read_bytes()).hexdigest())


@lru_cache(maxsize=6)
def source(graph, clay):
    if sha256(PACK.read_bytes()).hexdigest() != DIGEST:
        raise ValueError("Unexpected interior surface masks")
    with np.load(PACK, allow_pickle=False) as inputs:
        data = inputs["mm" + KEYS[graph]][::-1].astype(np.float32)
    if graph == 209:
        # Keep the actual paths. Feather cut-off marks at the export edges.
        t = (np.arange(len(data), dtype=np.float32) + .5) / len(data)
        fade = np.minimum(1., np.minimum(t, 1-t) * 32)
        return np.sqrt(data/255) * fade[:, None] * fade
    if graph == 2081:
        # The export is a 6x6 tile grid. Discard grout, chips and tile tint.
        # Match the pore spectrum without cloning a recognisable crack.
        cells = data.reshape(6,128,6,128).transpose(0,2,1,3)[:, :, 16:-16, 16:-16]
        cells = np.minimum(cells, 48 if clay else 68)
        cells -= cells.mean((2,3), keepdims=True)
        power = abs(np.fft.fft2(cells * np.outer(np.hanning(96), np.hanning(96)))).mean((0,1))
        noise = np.random.default_rng(graph + clay).standard_normal(data.shape)
        data = np.fft.ifft2(np.fft.fft2(noise) * power.repeat(8,0).repeat(8,1)).real
    if graph == 534:
        data -= data.mean(axis=0)
        data -= data.mean(axis=1, keepdims=True)
    # Suppress broad variations. Paper keeps uneven pulp, leather its cells.
    fy, fx = np.fft.fftfreq(len(data))[:, None], np.fft.fftfreq(len(data))[None, :]
    radius = -2*np.pi**2 * (fy**2 + fx**2)
    low, high = {534: (9., 1.45), 2083: (15., 1.2), 2081: (6., .75)}[graph]
    band = np.exp(radius * high**2) - np.exp(radius * low**2)
    value = np.fft.ifft2(np.fft.fft2(data) * band).real.astype(np.float32)
    return np.clip(value / value.std(), -2.55, 2.55)


def tone(name, size, depth=None):
    """Signed change to pigment, shared by colour and the physical channels."""
    graph, strength, width = RECIPES[name]
    h, w = (size, size) if isinstance(size, int) else size
    data = source(graph, name == "GardenTerracotta")
    rng = np.random.default_rng(int.from_bytes(sha256(name.encode()).digest()[:4], "little"))
    result = np.zeros((h,w), np.float32)
    for i, gain in enumerate((1., .52)):
        # On fitted floors, keep cuts short enough for shoe scuffs. Two
        # different windings break the repeat along long rolls.
        period = (1.34 if i == 0 else 2.23) if graph == 209 else (width if i == 0 else width*.5)
        src = data if i == 0 else np.rot90(data)
        across = _axis(src.T, w, width, period, rng.random())
        result += gain * _axis(across.T, h, depth or width, period, rng.random())
    result -= result.mean()
    if graph == 209:
        # A scratch cuts through gloss. Slightly pale lips shade into its core.
        result = np.clip(-result / max(.13, result.std()) * .34, -1.6, .3)
        if name in ("SupermarketCounter", "SupermarketLinoleum"):
            v = (np.arange(h, dtype=np.float32)[:, None] + .5) / h
            if name == "SupermarketCounter":
                result *= np.exp(-((v-.16)/.13)**2) * np.minimum(1, np.minimum(v, 1-v)*32)
            else:
                u = (np.arange(w, dtype=np.float32) + .5) / w
                edge = np.minimum(abs((4*u+.5)%1-.5), abs((4*v+.5)%1-.5))
                result *= np.clip((edge-.014)*38, 0, 1)
    else:
        result /= max(.55, float(result.std()))
        if graph == 2081:
            result = -result
    return np.clip(result * strength, -.26, .19)


def cap_marks(style, finish, u, v):
    """Leave the glass, ink, crimp boundaries and padding exactly intact."""
    count = int(style.max()) + 1
    field = tone("BarBottleFinishes", (192, 1024), .026)
    x = ((style + u) * (1024/count)).astype(int) % 1024
    y = (v * 191).astype(int)
    gate = np.clip((np.minimum.reduce((u, v, 1-u, 1-v))-.035)*18, 0, 1)
    return field[y, x] * gate * (finish == 1)


if __name__ == "__main__":
    import sys
    pack(Path(sys.argv[1]))
