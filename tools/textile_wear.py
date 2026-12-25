"""Offline textile modulation in bottom-up UV order. Material Maker CC0
https://www.materialmaker.org/material?id=<id> — 2080 Neutral Fabric
(SindSieEcht), 151 Stylized Burlap Fabric (ninao), 154 Blue carpet (Calinou).
textile.npz stores the corresponding 768px uint8 mask, height and roughness
planes from the project's Material Maker 3 bake beside the numbered graphs.
"""
from functools import lru_cache
from hashlib import sha256
from pathlib import Path

import numpy as np

PACK = Path(__file__).resolve().parents[1] / "ArtSource/SurfaceMasks/MaterialMaker/textile.npz"
DIGEST = "f82186baad868f82ac73cd1e00d5d310e1a2b4665b86ef074c92055c4b78a207"

# Repeat in metres, source plane, maximum pigment modulation.
SHEETS = {
    "HomeUpholstery": (.85, 2080, .073),
    "HomeRoomUpholstery": (.85, 2080, .068),
    "HomeBedLinen": (.9, 2080, .047),
    "HomeRug": (1.5, 154, .105),
    "BarPubCarpet": (1.15, 154, .095),
    "BarWornFabric": (.68, 2080, .079),
    "CityPoiCloth": (1.6, 2080, .056),
    "VillageCloth": (1.2, 2080, .064),
    "PortFabric": (1., 151, .087),
    "ChurchInteriorTextile": (.55, 2080, .056),
}


@lru_cache(maxsize=3)
def source(graph):
    if sha256(PACK.read_bytes()).hexdigest() != DIGEST:
        raise ValueError("Unexpected Material Maker textile planes")
    channel = {2080: "mask", 151: "displace", 154: "rough"}[graph]
    with np.load(PACK) as data:
        a = data[f"mm{graph}_{channel}"][::-1].astype(np.float32)
    # Circular filters keep the edges tileable. Remove large lighting bands
    # from the carpet and soften the binary crossings of the linen mask.
    f = np.fft.fftfreq(len(a)) ** 2
    r = f[:, None] + f[None, :]
    band = np.exp(-r * {2080: 38, 151: 11, 154: 5}[graph])
    if graph == 154:
        band *= (1 - np.exp(-r * 1600))
    a = np.fft.ifft2(np.fft.fft2(a - a.mean()) * band).real
    return np.clip(a / (1.65*a.std()), -1, 1).astype(np.float32)


def threads(graph, width, height):
    # 64 warp/weft pairs in #2080. Fit fewer complete pairs on tiny charts.
    u = (np.arange(width, dtype=np.float32)[None, :] + .5) / width
    v = (np.arange(height, dtype=np.float32)[:, None] + .5) / height
    w, h = 2*np.pi*u, 2*np.pi*v
    if graph == 2080:
        x = (min(64, width//5)*u + .19*np.sin(3*h+w) + .07*np.sin(7*h)) / 64
        y = (min(64, height//5)*v + .17*np.cos(2*w-h) + .08*np.sin(6*w)) / 64
    elif graph == 151 and width < 256:
        x, y = u/4, v/4
    else:
        x, y = u, v
    a = source(graph)
    x, y = x*len(a)-.5, y*len(a)-.5
    i, j = np.floor(x).astype(int), np.floor(y).astype(int)
    dx, dy = x-i, y-j
    left, right = i % len(a), (i+1) % len(a)
    low, high = j % len(a), (j+1) % len(a)
    sample = ((1-dy)*((1-dx)*a[low, left]+dx*a[low, right]) +
              dy*((1-dx)*a[high, left]+dx*a[high, right]))
    if graph == 2080:
        sample *= .82 + .10*np.cos(w+3*h) + .08*np.sin(4*w-2*h)
    return np.clip(sample - sample.mean(), -1, 1).astype(np.float32)


def tone(name, size):
    _, graph, amount = SHEETS[name]
    # A reduced response must follow the same threads as its colour map.
    # Average footprints on the host tile before sampling coarse bar charts.
    full = 1024 if name.startswith("Bar") else 512
    if size < full and full % size == 0:
        pixels = threads(graph, full, full)
        factor = full // size
        return amount * pixels.reshape(size, factor, size, factor).mean(axis=(1, 3))
    return amount * threads(graph, size, size)


def tile(canvas, x, y, width, height, amount=.075, *, graph=2080, gutter=2,
         pigment=None, normal=None, response=None):
    """Top-left PixelCanvas coordinates. Only alter owned cloth texels."""
    def view(target):
        pixels = np.frombuffer(target.pixels, np.uint8).reshape(target.height, target.width, 4)
        return pixels[y:y+height, x:x+width][::-1]

    rgb = view(canvas)[..., :3]
    v, u = np.ogrid[:height, :width]
    border = np.minimum(np.minimum(u, width-1-u), np.minimum(v, height-1-v))
    falloff = np.clip((border-gutter+1)/3, 0, 1)
    delta = amount * threads(graph, width, height) * falloff
    if pigment is not None:
        delta *= np.all(rgb == pigment[:3], axis=-1)
    rgb[:] = np.clip(np.rint(rgb * (1 + delta[..., None])), 0, 255)
    if normal is not None:
        nx = view(normal)[..., :2]
        dy, dx = np.gradient(delta)
        nx[:] = np.clip(np.rint(nx - 150 * np.stack((dx, dy), axis=-1)*falloff[..., None]), 0, 255)
        smooth = view(response)[..., 3]
        smooth[:] = np.clip(np.rint(smooth + 105*delta), 0, 255)


def clothing(canvas, surfaces, finishes):
    for finish in finishes:
        if surfaces.FINISHES[finish][0] in {"plain", "twill", "brushed", "canvas", "quilt", "knit", "rib"}:
            x, bottom = surfaces.tile_rect(finish)
            size = surfaces.TILE
            tile(canvas, x, canvas.height-bottom-size, size, size,
                 .048 if finish == "oilcloth" else .076, gutter=surfaces.GUTTER)
    return canvas


def costume(canvas, palette, shades):
    for shade in shades:
        index = palette[shade]
        tile(canvas, index % 8 * 32, canvas.height - (index//8 + 1)*32, 32, 32)
