"""Offline Material Maker layers for reusable sheets. V rises from the bottom.

A graph supplies local contrast, height in metres and roughness variation.
The receiving material keeps its UV layout, joints, palette and packing.
"""

from functools import lru_cache
from zlib import crc32
import numpy as np

import procedural_wear as mm

# Relative strength, not an opacity for the whole sheet. In particular the
# existing facade rain tracks and frequent hand contacts must remain legible.
WOOD = {
    "CityParkTimber": 0.57,
    "CityPoiTimber": 0.48,
    "CitySeacoastPlank": 0.69,
    "PortTimber": 0.63,
    "GardenTimber": 0.42,
    "StairwellDirtyWood": 0.51,
    "VillageTimber": 0.48,
    "RoadTimber": 0.55,
    "AbandonedWood": 0.78,
    "LodgeFloorWood": 0.29,
    "LodgeRoughWood": 0.47,
    "BakeryYardWood": 0.65,
    "HomeRoomPlanks": 0.33,
    "HomePlankFloor": 0.38,
    "BarWornPlank": 0.49,
}
CONCRETE = {
    "CityFringeConcrete": 0.64,
    "CityPoiPaving": 0.37,
    "CitySeacoastConcrete": 0.74,
    "CitySidewalk": 0.32,
    "CityFacadeResidentialWarm": 0.28,
    "CityFacadeNightlifeCyan": 0.24,
    "BuildingResidentialFacadePrimary": 0.29,
    "BuildingResidentialFacadeSecondary": 0.32,
    "BuildingResidentialPlinth": 0.41,
    "BuildingIndustrialPlinth": 0.52,
    "PortConcrete": 0.56,
    "PortConcreteWall": 0.66,
    "PortDeck": 0.51,
    "CanneryFloor": 0.27,
    "PlayerHomeConcrete": 0.34,
    "VillageConcrete": 0.46,
    "RoadConcrete": 0.56,
}
STEEL = {
    "CityParkPaintedMetal": 0.40,
    "CityPoiPaintedMetal": 0.46,
    "BuildingOldTownMetal": 0.38,
    "BuildingNightlifeMetal": 0.33,
    "BuildingResidentialWindowFrame": 0.24,
    "BuildingIndustrialWindowFrame": 0.39,
    "BuildingNightlifeWindowFrame": 0.22,
    "BuildingIndustrialFacadePrimary": 0.41,
    "CityFacadeIndustrialSteel": 0.43,
    "PortPaintedSteel": 0.69,
    "PlayerHomePaintedMetal": 0.38,
    "SupermarketMetal": 0.32,
    "ChurchMetal": 0.17,
    "RoadPaintedMetal": 0.56,
    "VillagePaintedMetal": 0.43,
    "WreckPaint": 0.87,
    "BusShelterPaintedMetal": 0.59,
    "CityBusPaint": 0.34,
    "LastRouteCarPaint": 0.42,
    "HomePaintedMetal": 0.33,
    "BarPaintedMetal": 0.30,
    "SupermarketShelfMetal": 0.19,
}
STRENGTH = {**WOOD, **CONCRETE, **STEEL}
HORIZONTAL = {
    "VillageTimber",
    "RoadTimber",
    "GardenTimber",
}


@lru_cache(maxsize=4)
def field(name):
    """Short, deterministic repeat. Never bake nail heads or a border into a shared tile."""
    size = 384
    axis = (np.arange(size, dtype=np.float32) + 0.5) / size
    u, v = np.meshgrid(axis, axis)
    seed = crc32(name.encode("ascii"))
    if name in WOOD:
        along, cross = (u, v) if name in HORIZONTAL else (v, u)
        # Sample inside the graph's planks. Leave seams to the host construction.
        lane = (cross * 8).astype(int)
        x = 0.035 + 0.92 * np.where(lane % 2, along, 1 - along)
        y = np.array([0.291, 0.153, 0.411, 0.655])[(lane + seed) % 4] + 0.072 * (
            cross * 8 - lane
        )
        lum = mm.sample("wood", x, y) @ np.array([0.3, 0.56, 0.14])
        line = lum - lum.mean()
        for i in range(8):
            section = lane == i
            line[section] -= 0.85 * line[section].mean()
        split = mm.smooth((0.23 - lum) * 7)
        tone = 0.94 * line - 0.046 * split
        height = 0.0014 * line - 0.00023 * split
        rough = 0.15 * (mm.sample("fibre", x, y) - 0.5) + 0.072 * split
    elif name in CONCRETE:
        delta, gloss, height = mm.concrete(u, 1 - v, seed % 17, 1.0, damp=0.0)
        tone = delta[..., 1] / 154.0
        rough = -gloss
        height *= 0.24
    else:
        # No long vertical trail on horizontal railings. The bus, car and shelter
        # multiply this field by their own body-panel and fastener masks.
        s = mm.sample(
            "paint", u * 0.85 + (seed % 13) * 0.17, (1 - v) * 0.85 + (seed % 23) * 0.12
        )
        loss = mm.smooth((0.54 - s[..., 2]) * 5.9)
        tone = -0.29 * loss + 0.13 * (s[..., 1] - 0.66)
        height = -0.00051 * loss
        rough = 0.18 * loss + 0.055 * (0.68 - s[..., 0])
    data = np.stack((tone, height, rough), axis=-1).astype(np.float32)
    # Periodic cross-fade with the opposite half. Both the value and the first
    # derivative meet at the wrap, including in the smaller response maps.
    for dim, phase in enumerate((v, u)):
        weight = (np.sin(np.pi * phase) ** 2)[..., None]
        data = data * weight + np.roll(data, size // 2, axis=dim) * (1 - weight)
    data[..., :2] -= data[..., :2].mean(axis=(0, 1))
    return data * STRENGTH[name]


def sample(name, u, v):
    data = field(name)
    x, y = u * len(data) - 0.5, v * len(data) - 0.5
    i, j = np.floor(x).astype(int), np.floor(y).astype(int)
    fx, fy = (
        (x - i).astype(np.float32)[..., None],
        (y - j).astype(np.float32)[..., None],
    )
    a, b, c, d = i % len(data), (i + 1) % len(data), j % len(data), (j + 1) % len(data)
    value = (data[c, a] * (1 - fx) + data[c, b] * fx) * (1 - fy) + (
        data[d, a] * (1 - fx) + data[d, b] * fx
    ) * fy
    return value[..., 0], value[..., 1], value[..., 2]


def sheet(name, size, row=None):
    """Map a chart to a periodic layer, with independent facade bays and padded edges."""
    axis = (np.arange(size, dtype=np.float32) + 0.5) / size
    u, v = axis[None, :], axis[:, None]
    width = height = 1.0
    if row:
        layout = row["layout"]
        width = height = row["meters_per_tile"]
        if layout == "building_side_atlas":
            front, side, h = row["reference_dimensions_m"]
            face = np.floor(u * 4)
            scale = np.where(face < 2, front, side)
            u = (
                np.clip(((u * 4) % 1 - 4 / 256) / (1 - 8 / 256), 0, 1) * scale / 3
                + face * 0.39
            )
            v = np.clip((v - 4 / 1024) / (1 - 8 / 1024), 0, 1) * h / 3
            width, height = 4 * scale / (1 - 8 / 256), h / (1 - 8 / 1024)
        elif layout in ("full_face", "bay_grid"):
            width, _, height = row.get("reference_dimensions_m") or (10.0, 0.0, 9.4)
            u, v = u * max(1, round(width / 3)), v * max(1, round(height / 3))
        elif name == "CitySidewalk":
            u, v = u * 2, v * 2
    tone, depth, rough = sample(name, u, v)
    return tone, depth, rough, width, height


def pigment(rgb, tone, rough, steel):
    rgb *= 1 + tone[..., None]
    if steel:
        rgb += np.maximum(rough, 0)[..., None] * np.array(
            [0.26, -0.04, -0.19], np.float32
        )
    np.clip(rgb, 0, 1, out=rgb)


def apply(name, values, kind, pitch=1.0, row=None):
    if name not in STRENGTH:
        return values
    size = len(values)
    tone, depth, rough, width, height = sheet(name, size, row)
    if kind == "albedo":
        pigment(values, tone, rough, name in STEEL)
    elif kind == "ground":
        values[..., 0] -= rough * 2
        values[..., 1] += depth / 0.0015
        values[..., 2] += np.maximum(0, -depth) * 130
    else:
        if row is None:
            width = height = pitch
        dx = (np.roll(depth, -1, 1) - np.roll(depth, 1, 1)) * size / (2 * width)
        dy = (np.roll(depth, -1, 0) - np.roll(depth, 1, 0)) * size / (2 * height)
        if row and row["layout"] == "building_side_atlas":
            # Never take a derivative across unrelated faces.
            dx[:, :: size // 4] = dx[:, size // 4 - 1 :: size // 4] = 0
        values[..., 0] += dx * 0.5
        values[..., 1] += dy * 0.5
        values[..., 2] += rough
        values[..., 3] -= np.maximum(0, -depth) * 130
    np.clip(values, 0, 1, out=values)
    return values
