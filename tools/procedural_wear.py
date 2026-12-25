"""Offline Material Maker masks. Sample in chart coordinates, V down.

Sources (CC0), stored under ArtSource/SurfaceMasks/MaterialMaker
https://www.materialmaker.org/material?id=659  Peeling Paint Over Rust
https://www.materialmaker.org/material?id=1112 Bunker concrete
https://www.materialmaker.org/material?id=773  Stylised Chipped Wooden Planks
https://www.materialmaker.org/material?id=455  Cracked Tiles

To repack, export the numbered graphs in Material Maker 1.8, Blender preset,
2048 px, then run python tools/procedural_wear.py EXPORT_FOLDER. Keep the
packed samples fixed across GPU drivers. Blender needs only numpy to bake.
"""

from functools import lru_cache
from hashlib import sha256
from pathlib import Path
import subprocess

import numpy as np

PACK = (
    Path(__file__).resolve().parents[1]
    / "ArtSource/SurfaceMasks/MaterialMaker/masks.npz"
)


def pack(folder):
    def channel(graph, kind, component=None, size=768):
        ext = "png" if kind == "albedo" else "exr"
        source = folder / f"{graph}_{kind}.{ext}"
        scale = f"scale={size}:{size}:flags=area,format=rgb24"
        data = subprocess.check_output(
            [
                "ffmpeg",
                "-v",
                "error",
                "-i",
                str(source),
                "-vf",
                scale,
                "-f",
                "rawvideo",
                "-",
            ]
        )
        rgb = np.frombuffer(data, np.uint8).reshape(size, size, 3)
        return rgb if component is None else rgb[..., component]

    np.savez_compressed(
        PACK,
        paint=channel(659, "albedo"),
        cement=channel(1112, "albedo", 1),
        height=channel(1112, "displace", 0),
        rough=channel(1112, "rough", 0),
        wood=channel(773, "albedo"),
        fibre=channel(773, "rough", 0),
        glaze=channel(455, "displace", 0, 1024),
    )


@lru_cache(maxsize=1)
def verified_pack():
    digest = sha256(PACK.read_bytes()).hexdigest()
    if digest != "59046c3875af24eea421f47b7015573e32c652c306a836aa5d3338b3e0415e2c":
        raise ValueError(f"Unexpected Material Maker mask pack: {digest}")
    return PACK


@lru_cache(maxsize=7)
def mask(key):
    with np.load(verified_pack(), allow_pickle=False) as data:
        return data[key]


def sample(key, u, v):
    src = mask(key)
    return (
        src[np.int32(v * len(src)) % len(src), np.int32(u * len(src)) % len(src)]
        / 255.0
    )


def sat(x):
    return np.clip(x, 0.0, 1.0)


def smooth(x):
    t = sat(x)
    return t * t * (3 - 2 * t)


def paint(u, v, seed, strength, rgb, gloss):
    """Coated iron only. RGB in byte range, gloss normalized, relief in metres."""
    s = sample("paint", 0.66 * u + 0.153 * seed, v * 0.96 + 0.185 * seed)
    b = sample("paint", 0.91 * u - 0.243 * seed, v * 0.74 - 0.229 * seed)
    rust = smooth((0.54 - s[..., 2]) * 5.9)
    lower = smooth((v - 0.65) * 3.6)
    border = smooth((0.043 - np.minimum(u, 1 - u)) * 30)
    pits = smooth((0.55 - b[..., 2]) * 5.3)
    flake = (
        rust * (0.26 + 0.53 * lower + 0.22 * border)
        + pits * lower * 0.8
        + border * (0.28 + 0.26 * pits)
    )
    f = sat(flake * 1.05) * strength
    stain = np.maximum(0, 0.685 - s[..., 0]) * 1.35
    drip = np.zeros_like(u)
    for j in range(1, 35):
        source = sample(
            "paint", 0.66 * u + 0.153 * seed, (v - j / 194) * 0.96 + 0.185 * seed
        )
        drip = np.maximum(
            drip, smooth((0.54 - source[..., 2]) * 5.9) * (1 - j / 35) * (v > j / 194)
        )
    shade = (stain * 0.38 + 0.14 * drip + 0.09 * lower) * 0.7
    base = (
        rgb * (1 - strength * shade[..., None])
        + ((s[..., 1] - 0.66) * 23 * strength)[..., None]
    )
    iron = np.array([105, 57, 32]) + (b[..., 0, None] - 0.52) * [68, 39, 30]
    return (
        base + (iron - base) * f[..., None],
        gloss * (1 - f) + (f * 38 + strength * drip * 11) / 255,
        -f * 0.0045 - strength * stain * 0.001,
    )


def concrete(u, v, seed, amount, damp=1.0):
    """Additive RGB bytes, smoothness and height in metres."""
    x, y = u * 0.526 + 0.061 + 0.286 * seed, v * 0.379 + 0.098 + seed * 0.475
    col = sample("cement", x, y)
    ht = sample("height", x, y)
    gl = sample("rough", x, y)
    pits = smooth((0.88 - ht) * 4.2)
    grain = 0.81 * (col - 0.33)
    run = smooth((0.344 - col) * 11)
    salt = smooth((col - 0.362) * 12)
    wet = smooth((v - 0.59 + grain * 1.8) * 3) * damp
    delta = grain * 142 + salt * 28 - run * 13 - wet * 26 - pits * 16
    return (
        amount * (delta[..., None] + pits[..., None] * [11, 4, -5]),
        amount * (wet * 53 - 32 * pits - 22 * (gl - 0.5)) / 255,
        amount * (0.0038 * np.maximum(ht, 0.64) - 0.0022 * pits + 0.0014 * grain),
    )


def plank(u, v, amount, lanes=1, fastened=False, seed=0):
    """One continuous sample along each real plank. Same units as concrete."""
    lane = np.minimum((v * lanes).astype(int), lanes - 1)
    t = v * lanes - lane
    strip = (lane + seed) % 4
    x = 0.035 + np.where(strip % 2 == 0, u, 1 - u) * 0.92
    y = np.array([0.291, 0.153, 0.411, 0.655])[strip] + 0.072 * t
    lum = sample("wood", x, y) @ np.array([0.30, 0.56, 0.14])
    gr = sample("fibre", x, y)
    line = lum - lum.mean()
    for j in range(lanes):
        line[lane == j] -= 0.66 * line[lane == j].mean()
    rim = smooth((0.097 - np.minimum(t, 1 - t) + line * 0.19) * 13)
    split = smooth((0.248 - lum) * 7)
    end = smooth((0.1 - np.minimum(u, 1 - u) + 0.15 * line) * 9)
    nail = (
        np.exp(-(((abs(u - 0.5) - 0.426) / 0.019) ** 2 + ((t - 0.5) / 0.16) ** 2))
        if fastened
        else 0.0
    )
    delta = line * 160 - 14 * rim - 19 * end - 28 * nail - 9 * split
    return (
        amount * (delta[..., None] + [-13, -4, 8]),
        amount * (28 * (0.5 - gr) - 36 * rim - 38 * split + 13 * end) / 255,
        amount * (0.003 * line - 0.0018 * rim - 0.001 * split - 0.0009 * nail),
    )


def tile(u, v, threshold=0.55):
    """Sample inside each ceramic tile and keep fissures clear of mortar."""
    i, j = np.floor(u).astype(np.float64), np.floor(v).astype(np.float64)
    a, b = u - i, v - j
    variation = np.mod(np.sin(57.41 * i + 37.68 * j) * 23452.32, 1.0)
    edges = np.minimum.reduce((a, b, 1 - a, 1 - b))
    seed = np.mod(np.sin(i * 144.215 + j * 117.7) * 9288.18, 1.0)
    rot = np.mod(np.sin(i * 8.765 - j * 74.51) * 64211.34, 1.0)
    flip = rot > 0.5
    a1 = np.where(flip, b, a)
    b1 = np.where(flip, 1 - a, b)
    tx = (
        np.floor(variation * 16) % 4
        + 0.045
        + 0.91 * np.where(rot % 0.5 > 0.25, a1, 1 - a1)
    ) / 4
    ty = (np.floor(variation * 4) + 0.045 + 0.91 * np.where(seed > 0.5, b1, 1 - b1)) / 4
    ht = sample("glaze", tx, ty)
    coverage = np.zeros_like(ht)
    high = np.maximum(ht, sample("glaze", tx + 0.013, ty - 0.012))
    for dx in range(-3, 4):
        for dy in range(-3, 4):
            covered = sample("glaze", tx + 0.0016 * dx, ty + 0.0018 * dy)
            coverage += smooth((high - covered - 0.025) * 6)
    cracks = (
        sat(coverage / 12)
        * smooth((edges - 0.024) * 20)
        * smooth((seed - threshold) / 0.16)
    )
    grout = smooth((0.081 - edges) * 14)
    return cracks, grout, variation


if __name__ == "__main__":
    import argparse

    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("folder", type=Path)
    pack(parser.parse_args().folder)
