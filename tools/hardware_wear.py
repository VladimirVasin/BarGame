"""Offline brushed metals, tyre grain and vinyl, in bottom-up UV order.

CC0 at https://www.materialmaker.org/material?id=<number>. New sources:
770 Steel_01 (yosoyfreeman), 1131 Rubber flooring (marcatore). Reuse
102 from terrain and 209/2083 from interior. Repack numbered 2048 px
Material Maker 1.8 Blender exports with python tools/hardware_wear.py DIR.
"""
from functools import lru_cache
from hashlib import sha256
from pathlib import Path

import numpy as np

import interior_wear
import terrain_wear

PACK = terrain_wear.FOLDER / "hardware.npz"
DIGEST = "11a9b0c3f0a5d89a44cb7c714a6e2d6fc777ac862e5a52e973dd0b5b48e9a34a"

# Graph, amplitude and repeat in metres. The step has a fitted 2.56 x 8 m
# chart. The counter's roughness shares the brass grain, not a second stamp.
RECIPES = {
    "BusStep": (1131, .036, 2.56),
    "CityBusFloor": (1131, .060, .62),
    "CityBusMetal": (770, .046, .90),
    "CityBusRubber": (1131, .061, .55),
    "CityBusSeat": (2083, .043, .70),
    "BarAgedBrass": (209, .061, .42),
    "BarCounterBrass": (209, .061, .42),
    "CanneryStainless": (770, .051, 1.5),
    "CanneryWorkSteel": (770, .044, 1.5),
    "PawnshopTray": (770, .043, .752),
    "PawnshopZinc": (102, .055, .53),
    "LastRouteCarRubber": (1131, .065, .50),
    "BakeryFlue": (102, .035, 1.8),
    "PortRoofMetal": (102, .058, 2.),
    "PortRubber": (1131, .058, .50),
    "BeerCan": (209, .069, .23),
    "BuildingResidentialMetal": (102, .043, 1.8),
    "ChurchInteriorMetal": (209, .037, .40),
}


def pack(folder):
    import subprocess
    inputs = {}
    for graph in (770, 1131):
        raw = subprocess.check_output([
            "ffmpeg", "-v", "error", "-i", str(folder / f"{graph}_rough.exr"),
            "-vf", "scale=768:768:flags=area,format=rgb24", "-f", "rawvideo", "-"])
        inputs[f"mm{graph}_rough"] = np.frombuffer(raw, np.uint8).reshape(768,768,3)[..., 0].copy()
    np.savez_compressed(PACK, **inputs)
    print(sha256(PACK.read_bytes()).hexdigest())


@lru_cache(maxsize=3)
def read(path, digest):
    if sha256(path.read_bytes()).hexdigest() != digest:
        raise ValueError(f"Unexpected material pack: {path}")
    with np.load(path, allow_pickle=False) as inputs:
        return {k: inputs[k] for k in inputs if k in (
            "mm770_rough", "mm1131_rough", "mm102_rough", "mm2083_rough")}


def flat_rubber(data):
    # This export has ten staggered rows. Discard the raised discs *and*
    # their rounded shoulders before computing any pore statistics.
    v, u = np.indices(data.shape, dtype=np.float32)
    x, y = (u+.5)*10/data.shape[1], (v+.5)*10/data.shape[0]
    dx = (x + .5*(np.floor(y) % 2)) % 1 - .5
    radius = np.hypot(dx, y % 1 - .5)
    flat = np.clip((radius-.35)*16, 0, 1)
    return flat * (data - np.sum(flat*data)/flat.sum())


@lru_cache(maxsize=5)
def grain(graph):
    if graph == 209:
        # Short marks in the polishing direction, with their original soft ends.
        src = interior_wear.source(209, False)
        src = (np.roll(src, 1, 0) + 2*src + np.roll(src, -1, 0)) * .25
        return np.clip((src.mean() - src) / src.std(), -2.7, .5)
    path, digest = {102: (terrain_wear.PACK, terrain_wear.DIGEST),
                    2083: (interior_wear.PACK, interior_wear.DIGEST)}.get(graph, (PACK, DIGEST))
    raw = read(path, digest)[f"mm{graph}_rough"].astype(np.float32)
    if graph == 1131:
        raw = flat_rubber(raw)
    spectrum = np.fft.fft2(raw[::-1])
    f = np.fft.fftfreq(len(raw))
    x, y = -2*np.pi**2 * f[None, :]**2, -2*np.pi**2 * f[:, None]**2
    if graph == 770:
        # Mill direction along U, with long and short strokes. No new oxide.
        band = (np.exp(16**2*x + 1.25**2*y) + .42*np.exp(5**2*x + y)) * (1-np.exp(10**2*y))
    else:
        # Vinyl uses only the small-scale matte finish, without hide creases.
        lo, hi = {1131: (6., 1.25), 2083: (4., 1.15), 102: (23., 1.7)}[graph]
        band = np.exp(hi**2*(x+y)) - np.exp(lo**2*(x+y))
        if graph in (1131, 2083):
            # Keep the measured size distribution without reproducing the
            # stud layout or lines of natural leather on a moulded surface.
            phase = np.fft.fft2(np.random.default_rng(graph).standard_normal(raw.shape))
            spectrum *= phase / np.maximum(1.e-8, abs(phase))
    value = -np.fft.ifft2(spectrum * band).real.astype(np.float32)
    return np.clip(value / value.std(), -2.6, 2.6)


def tone(name, size):
    graph, amount, width = RECIPES[name]
    if name == "BarCounterBrass":
        name = "BarAgedBrass"
    src = grain(graph)
    h, w = (size, size) if isinstance(size, int) else size
    depth = {"BusStep": 8., "PawnshopTray": .845}.get(name, width)
    rng = np.random.default_rng(int.from_bytes(sha256(name.encode()).digest()[:4], "little"))
    result = np.zeros((h, w), np.float32)
    for i, weight in enumerate((1., .45)):
        span = {1131: .58, 102: 1.2}.get(graph, width)
        # Stretch the cuts along U. Filter for the output footprint before
        # wrapping and differentiating each sheet at its own resolution.
        px = span * (1.63 if i else 1.)
        py = px / 3 if graph == 209 else px
        data = src if not i else src[::-1, ::-1]
        row = terrain_wear._axis(data.T, w, width, px, rng.random())
        result += weight * terrain_wear._axis(row.T, h, depth, py, rng.random())
    result -= result.mean()
    result *= amount / max(float(result.std()), .28)
    if name == "PawnshopTray":
        result = result.T  # drawer moves along V
    if name == "ChurchInteriorMetal":
        # Preserve the raised lips of the sheet metal and its original seams.
        x = (np.arange(w, dtype=np.float32) + .5) * 512 / w
        edge = np.minimum(np.abs((x+43) % 86 - 43), 512-x)
        result *= np.clip((edge-6)/9, 0, 1)
    return np.clip(result, -.17, .16)


if __name__ == "__main__":
    import sys
    pack(Path(sys.argv[1]))
