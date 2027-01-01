"""Bake the mirrored cotton panel in player_anatomy.briefs, in top-down pixels."""

from pathlib import Path

import numpy as np
from atlas_kit import PixelCanvas
from procedural_wear import sample

OUTPUT = (
    Path(__file__).resolve().parents[1] / "Assets/Player3D/V2/Textures/PlayerBriefs.png"
)


def bake():
    sheet = PixelCanvas(512, 256)
    y, x = np.indices((sheet.height, sheet.width)) + 0.5
    # Use only fine variation from the offline Material Maker fibre mask.
    fibre = sample("fibre", x / 512, y / 256)
    grain = fibre - np.roll(fibre, 2, axis=1)
    knit = 3 * np.cos(x * np.pi * 0.8 + (y // 2 % 2) * np.pi) + 18 * grain
    rgb = np.full((*x.shape, 3), (109, 123, 136), dtype=float)
    # Two lobes and a tapered point. Stagger the print across the outer seam.
    for row, centre in enumerate((72, 130, 188)):
        u = (x - row % 2 * 18) % 66 - 33
        v = y - centre
        half = 16 - row
        a = np.abs(u / half)
        b = v / 18
        heart = np.where(
            b < -0.38,
            np.hypot(2 * a - 1, (b + 0.38) / 0.55) - 1,
            a + (b + 0.38) / 1.38 - 1,
        )
        coverage = np.clip(0.5 - 9 * heart, 0, 1)[..., None]
        rgb += ((179, 56, 65) - rgb) * coverage

    # The chart mirrors at x=8. Keep the entire fly above the leg split.
    # Cut the facing from a quieter section of the same print.
    across = np.abs(x - 8)
    edge = np.hypot(across, np.maximum(0, y - 85))
    facing = edge < 29
    rgb[edge < 32] *= 0.54
    rgb[facing] = (0.68 * np.roll(rgb, (-12, -106), axis=(0, 1)) + 13)[facing]
    stitch = np.where(y < 85, y, 85 + edge * np.arctan2(y - 85, across))
    for line in (21, 26):
        rgb[(np.abs(edge - line) < 1) & (stitch % 6 < 4)] = (181, 181, 160)

    # Bound buttonhole, ivory rim, recessed centre and thread through four holes.
    radius = np.hypot(across, y - 76)
    rgb[(across < 2) & (np.abs(y - 76) < 16)] = (52, 53, 58)
    rgb[radius < 11] = (51, 49, 48)
    rgb[radius < 9] = (236, 223, 191)
    rgb[radius < 7] = (188, 176, 153)
    rgb[np.hypot(across - 3, np.abs(y - 76) - 3) < 1.8] = (55, 50, 46)
    rgb[(np.abs(across - 3) < 1) & (np.abs(y - 76) < 2)] = (224, 216, 195)

    # Inside leg seams, folded edges and two runs of topstitching.
    rgb[(x < 11) & (y >= 118)] *= 0.76
    rgb[(x >= 11) & (x < 13) & (y >= 118) & (y % 6 < 4)] += 31
    rgb[y >= 227] *= 0.80
    for seam in (229, 235):
        rgb[(np.abs(y - seam) < 1) & (x % 6 < 4)] += 53
    rgb[y >= 245] *= 0.78
    rgb += knit[..., None]

    # Ribbed elastic with a woven stripe and bound edges.
    band = y < 42
    rgb[band] = (204, 197, 174)
    rgb[band] += (11 * np.cos(x[band] * np.pi / 2) + knit[band])[:, None]
    rgb[(y < 11) | ((y >= 37) & band)] *= 0.75
    rgb[(y >= 26) & (y < 31)] *= (0.74, 0.31, 0.36)
    rgb[(y >= 14) & (y < 16) & (x % 6 < 4)] += 26
    rgba = np.frombuffer(sheet.pixels, np.uint8).reshape(*x.shape, 4)
    rgba[:, :, :3] = np.clip(rgb.round(), 0, 255)
    rgba[:, :, 3] = 255
    return sheet


if __name__ == "__main__":
    bake().write_png(OUTPUT)
