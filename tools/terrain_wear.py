"""Metric outdoor finishes, sampled offline in bottom-up UV order.

CC0 originals at https://www.materialmaker.org/material?id=<number>.
Arnklit: 74 Forest Ground, 371 Simple Layered Rock. Skywolf: 102 Galvanized
Steel with Grunge/Scratches. SindSieEcht: 2071 Dirt, 2072 Rock, 2073 Grass,
2074 Snow, 2075 Gravel, 2086 Cobblestone, 2087 Bark and 2090 Sand (Neutral).
456 and 2085 reuse the pinned mineral pack. Export the numbered graphs with
Material Maker 1.8 at 2048 px (Blender) and run this module on that folder.
Blender only needs NumPy to read the baked channels.
"""
from functools import lru_cache
from hashlib import sha256
from pathlib import Path

import numpy as np

FOLDER = Path(__file__).resolve().parents[1] / "ArtSource/SurfaceMasks/MaterialMaker"
PACK = FOLDER / "terrain.npz"
DIGEST = "b12d6ca9dbf61d3983a89817fdec40ea878ff4137c6ed0a26ed68a13c1093748"

# Material Maker source, pigment strength and metres per repeat (or chart).
# Each reused source has a different finish, including cut and uncut stone.
RECIPES = {
    "ArchDeadwood": (2087, .066, 2.5),
    "RoadBarkAndDeadwood": (2087, .075, 2.5),
    "RoadConiferNeedles": (2073, .034, 2.5),
    "RoadForestFloor": (74, .074, 5.),
    "RoadLayeredStone": (371, .080, 6.),
    "RoadWindSnow": (2074, .034, 5.),
    "CityEastGroundTransition": (2071, .048, 12.),
    "CityGroundSoil": (2071, .066, 12.),
    "CityRoof": (2085, .039, 4.),
    "MouthBridge": (2072, .044, 1.65),
    "VillageAbandonedRoof": (2087, .072, 2.4),
    "VillageBark": (2087, .073, 2.5),
    "VillageForestFloor": (74, .072, 5.),
    "VillageNeedles": (2073, .032, 2.5),
    "VillageRoof": (2087, .043, 2.4),
    "VillageSnow": (2074, .032, 5.),
    "VillageStone": (2072, .064, 2.4),
    "PlayerHomeRoofSlate": (2072, .054, 2.4),
    "CityCemeteryGranite": (2072, .034, 1.4),
    "CityCemeteryGravel": (2075, .069, 1.6),
    "CityCemeterySoil": (2071, .064, 3.),
    "CityCemeteryStone": (2072, .043, 1.8),
    "CityFringeForefield": (2071, .073, 8.),
    "CityFringeServiceTrack": (2075, .065, 4.),
    "CityParkBark": (2087, .065, 1.2),
    "CityParkFoliage": (2073, .041, 1.6),
    "CityParkLawn": (2073, .052, 3.),
    "CityParkPath": (2075, .057, 2.2),
    "CityParkPlaza": (2086, .042, 2.8),
    "CityParkStone": (2072, .052, 1.5),
    "DogParkSoil": (2071, .061, 8.),
    "CitySeacoastSand": (2090, .043, 2.6),
    "LaundryFloor": (2072, .036, 8.6),
    "CityRiverBed": (2075, .069, 2.),
    "CityRiverPaving": (2086, .049, 3.2),
    "CityRiverQuay": (2072, .045, 2.2),
    "CityMountainRock": (371, .081, 6.),
    "BuildingIndustrialRoof": (102, .046, 4.),
    "BuildingNightlifeRoof": (456, .042, 4.),
    "BuildingOldTownPlinth": (2072, .054, 2.4),
    "BuildingOldTownRoof": (2072, .052, 4.),
    "BuildingResidentialRoof": (456, .036, 4.),
    "CityFacadeOldTownStone": (2072, .050, 2.4),
    "GardenFoliage": (2073, .037, 1.),
    "GardenStone": (2072, .037, 1.),
    "ChurchInteriorStone": (2072, .038, .75),
    "ChurchStone": (2072, .052, 2.4),
}

# The four junction sheets and their atlas are composed from VillageAsphalt
# and VillageForestFloor by VillageJunctionTextureSetup, never stamped twice.
CHANNEL = {102: "rough", 2073: "albedo"}


def key(graph):
    return f"mm{graph}_" + CHANNEL.get(graph, "displace")


def pack(folder):
    import subprocess
    channels = {}
    for graph in sorted({r[0] for r in RECIPES.values()} - {456, 2085}, key=key):
        source = key(graph)[2:] + (".png" if graph == 2073 else ".exr")
        raw = subprocess.check_output([
            "ffmpeg", "-v", "error", "-i", str(folder / source),
            "-vf", "scale=768:768:flags=area,format=rgb24", "-f", "rawvideo", "-",
        ])
        channels[key(graph)] = np.frombuffer(raw, np.uint8).reshape(768, 768, 3)[
            ..., 1 if graph == 2073 else 0].copy()
    np.savez_compressed(PACK, **channels)
    print(sha256(PACK.read_bytes()).hexdigest())


@lru_cache(maxsize=2)
def verify(path):
    from mineral_wear import DIGEST as mineral_digest
    expected = DIGEST if path == PACK else mineral_digest
    if sha256(path.read_bytes()).hexdigest() != expected:
        raise ValueError(f"Unexpected outdoor surface masks in {path}")


@lru_cache(maxsize=8)
def field(graph, fine):
    path = FOLDER / "mineral.npz" if graph in (456, 2085) else PACK
    verify(path)
    with np.load(path, allow_pickle=False) as masks:
        src = masks[key(graph)][::-1].astype(np.float32)
    if graph == 102:
        src = 255 - src  # bare zinc has a softer glint than its oxidised film
    if graph in (2086, 456):
        # Only the grain inside the stones or roofing felt. Neither the
        # donor's paving joints nor road cracks belong on these surfaces.
        src = np.maximum(src, 173 if graph == 2086 else 112)
    if graph == 2087 and fine:
        src = np.maximum(src, 145)  # sawn shingles shed the deep bark cuts
    spectrum = np.fft.fft2(src)
    if graph in (2086, 456, 2085) or (graph == 2087 and fine):
        phase = np.fft.fft2(np.random.default_rng(graph).standard_normal(src.shape))
        spectrum *= phase / np.maximum(np.abs(phase), 1e-8)
    freq = np.fft.fftfreq(len(src))
    radius = freq[:, None]**2 + freq[None, :]**2
    # Keep bedding in rock, wind streaks in snow and wavelets on sand;
    # suppress large undulations on cut slabs, carvings and building fronts.
    low = {371: 48., 2074: 39., 2090: 32., 2087: 19., 2075: 12.}.get(graph, 16.)
    high = {2073: 2.2, 2074: 1.7, 2090: 1.3, 102: 1.4}.get(graph, .76)
    if fine:
        low = 5.
    band = np.exp(-2*np.pi**2*high**2*radius) - np.exp(-2*np.pi**2*low**2*radius)
    grain = np.fft.ifft2(spectrum * band).real.astype(np.float32)
    return np.clip(grain / grain.std(), -2.6, 2.5)


def _axis(data, count, metres, period, phase):
    # Filter to the texel footprint before sampling. An integer winding and
    # wrapped neighbours close each edge even at non-divisor resolutions.
    repeats = max(1, round(metres / period))
    while len(data) % 2 == 0 and len(data) * repeats >= 2 * count:
        data = (data[::2] + data[1::2]) * .5
    t = (np.arange(count, dtype=np.float32) + .5) * repeats / count + phase
    p = t * len(data) - .5
    i = np.floor(p).astype(np.int32)
    w = (p - i).astype(np.float32)[:, None]
    return data[i % len(data)] * (1 - w) + data[(i + 1) % len(data)] * w


def tone(name, size, extent=None, variant=0):
    """Return a bottom-up signed pigment field, also used to drive relief."""
    graph, strength, pitch = RECIPES[name]
    h, w = (size, size) if isinstance(size, int) else size
    width, height = extent or (pitch, pitch)
    fine = graph in (456, 2085, 2086) or (graph == 2087 and "Roof" in name) or (
        graph == 2072 and name not in ("VillageStone", "CityParkStone", "ChurchStone"))
    src = field(graph, fine)
    period = {371: 6., 74: 4., 2075: 1.7, 2074: 5., 2090: 2.6}.get(graph, 2.6)
    # A second offset, coarser sample softens the repeat without crossing
    # the grain on bark, wind crust, slate or strata.
    rng = np.random.default_rng(int.from_bytes(sha256(name.encode()).digest()[:4], "little") + variant)
    result = np.zeros((h, w), np.float32)
    for index, weight in enumerate((1., .51)):
        data = src if not index else src[::-1, ::-1]
        scale = period * (1.76 if index else 1.)
        horizontal = _axis(data.T, w, width, scale, rng.random())
        result += weight * _axis(horizontal.T, h, height, scale, rng.random())
    result -= result.mean()
    result *= strength / max(.72, float(result.std()))
    return np.clip(result, -.24, .2)


def transition(size):
    """Match the lawn and forefield phases at the 24 x 8 m eastern join."""
    from importlib import import_module
    owner = import_module("build-city-east-ground-texture")
    t = (np.arange(size, dtype=np.float32) + .5) / size
    x = t[None, :] * owner.REPEAT
    z = (t[:, None] * 2 - 1) * owner.HALF_DEPTH
    weight = owner.mask(x, z)

    def sample(name):
        pitch = RECIPES[name][2]
        src = tone(name, 512)
        # Box prefilter before wrapping world coordinates onto each swatch.
        while len(src) * owner.REPEAT >= 2 * pitch * size:
            src = src.reshape(len(src)//2, 2, len(src)//2, 2).mean((1, 3))
        u, v = (x / pitch % 1) * len(src) - .5, (z / pitch % 1) * len(src) - .5
        i, j = np.floor(u).astype(int), np.floor(v).astype(int)
        a, b = (u - i).astype(np.float32), (v - j).astype(np.float32)
        lo, hi = i % len(src), (i+1) % len(src)
        row = src[:, lo.ravel()] * (1 - a) + src[:, hi.ravel()] * a
        return row[j.ravel() % len(src)] * (1 - b) + row[(j.ravel()+1) % len(src)] * b

    return sample("CityParkLawn") * (1 - weight) + sample("CityFringeForefield") * weight


if __name__ == "__main__":
    import sys
    pack(Path(sys.argv[1]))
