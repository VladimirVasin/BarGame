"""Material Maker detail in the receiving part's coordinates. No runtime assets.

Inputs are normalized UVs with V up. tone is a signed pigment adjustment and
rough is an independent change in roughness. Callers own packing, chart guards
and the existing macro relief, including the physically authored slope maps.
"""
from zlib import crc32

import numpy as np

import material_wear as wear
import procedural_wear as graphs


# Stable offsets differentiate the finish even on objects with identical UVs.
# The shared generators use neutral, periodic fields. A joint or an edge belongs
# to the object's own chart and must never occur once per texture repeat.
RECIPES = {
    "HomeConcrete": ("stone", .33),
    "HomeDarkWood": ("wood", .60),
    "HomeRoomWood": ("wood", .64),
    "HomeEnamel": ("enamel", .46),
    "BarDarkWood": ("wood", .69),
    "BarPolishedWood": ("wood", .55),
    "ArchEnamel": ("enamel", .66),
    "PaleEnamel": ("enamel", .69),
    "RustedIron": ("rust", .85),
    "Enamel": ("enamel", .58),
    "Joinery": ("wood", .67),
    "WreckRust": ("rust", .55),
    "PlayerHomePaintedWood": ("paintwood", .72),
    "PlayerHomeWindowFrame": ("paintwood", .55),
    "CanneryInsulation": ("enamel", .66),
    "CanneryWashWall": ("enamel", .49),
    "LodgeDarkWood": ("wood", .51),
    "LodgeHatchWood": ("wood", .65),
    "LodgeOakWood": ("wood", .42),
    "LodgePaintedWood": ("paintwood", .61),
    "LodgePaleWood": ("wood", .46),
    "SupermarketFasciaAtlas": ("enamel", .51),
    "BakeryTrayWood": ("polish", .52),
    "CitySeacoastHull": ("paintwood", .90),
    "PortTare": ("paintwood", .82),
    "CityRiverIron": ("rust", .93),
    "BuildingIndustrialMetal": ("rust", .78),
    "BuildingOldTownWindowFrame": ("paintwood", .71),
    "CityFacadeIndustrialRust": ("rust", .69),
    "ChurchWood": ("wood", .45),
}


def detail(finish, u, v, seed, horizontal=False):
    """Periodic fields in material space. Return pigment and scattering deltas."""
    u = u + (seed % 29) / 29
    v = v + (seed % 43) / 43
    if finish in ("wood", "polish", "paintwood"):
        grain, _, scatter = wear.sample("GardenTimber" if horizontal else "BarWornPlank", u, v)
        if finish == "wood":
            return grain * 1.53, scatter - grain * .46
        if finish == "polish":
            return grain * .78, -.059 + .55 * grain + scatter
        # Worn paint opens onto timber grain, with no iron oxide tint.
        _, _, loss = wear.sample("CityParkPaintedMetal", u, v)
        chip = graphs.smooth((loss - .004) * 29)
        return grain * (.32 + 1.25 * chip) - chip * .087, scatter * .5 + .135 * chip
    if finish == "stone":
        grain, _, scatter = wear.sample("PortConcrete", u, v)
        return grain * 1.45, scatter
    if finish == "rust":
        # Existing oxide is retained. Only fine vertical run-off is new.
        pigment, _, scatter = wear.sample("PortPaintedSteel", u * 3, v)
        return pigment * .67, scatter * .54
    if finish == "enamel":
        pigment, _, scatter = wear.sample("PortPaintedSteel", u, v)
        return pigment, scatter
    raise ValueError(f"Unknown finish: {finish}")


def layer(name, size):
    finish, strength = RECIPES[name]
    axis = (np.arange(size, dtype=np.float32) + .5) / size
    u, v = axis[None, :], axis[:, None]
    if name == "SupermarketFasciaAtlas":
        u, v = u * 2 % 1, v * 2 % 1
        # Quadrant rims only. Preserve the field of each sign and its padding.
        edge = np.minimum(np.minimum(u, 1-u), np.minimum(v, 1-v))
        strength *= graphs.smooth((.17-edge)*10) * graphs.smooth((edge-.018)*48)
    if name == "BakeryTrayWood":
        strength *= graphs.smooth((.22 - np.minimum(v, 1-v)) * 8)
    if name == "CityFacadeIndustrialRust":
        u, v = 4*u, 3*v
    horizontal = name.startswith("Lodge") or name in ("Joinery", "CitySeacoastHull", "BakeryTrayWood")
    tone, rough = detail(finish, u, v, crc32(name.encode()), horizontal)
    return tone * strength, rough * strength


def sheet(name, data, kind):
    """Add detail to an already sampled, ascending-V sheet before mean solve."""
    if name not in RECIPES or kind == "ground":
        return data
    tone, rough = layer(name, len(data))
    if kind == "albedo":
        data[..., :3] *= 1 + tone[..., None]
    elif kind == "response":
        data[..., 2] += rough
    else:
        raise ValueError(kind)
    np.clip(data, 0., 1., out=data)
    return data


def chart(family, name, u, v, width, height, strength):
    """Metre coordinates relative to the chart origin, V up. Protect glass and signs."""
    finish = {
        "PaintedWood": "paintwood", "LodgePaintedWood": "paintwood",
        "PaintedMetal": "enamel", "Enamel": "enamel", "RustedIron": "rust",
        "Concrete": "stone", "AbandonedPlaster": "stone", "WallPaint": "stone",
        "PlankFloor": "wood", "PaleWood": "wood", "DarkWood": "wood",
        "LodgeDarkWood": "wood", "LodgeRoughWood": "wood", "LodgeOakWood": "wood",
        "LodgeFloorWood": "wood", "LodgeHatchWood": "wood", "LodgePaleWood": "wood",
        "BakeryYardWood": "wood", "AbandonedWood": "wood", "Timber": "wood",
    }.get(family)
    if finish is None or any(tag in name.lower() for tag in (
            "glass", "sign", "poster", "menu", "letter", "print", "label", "picture", "photo")):
        return None
    x = np.clip(u, 0, width)
    y = np.clip(v, 0, height)
    edge = np.minimum(np.minimum(x, width-x), np.minimum(y, height-y))
    rub = np.exp(-edge / .048)
    weight = .32 + .68 * rub if finish in ("wood", "stone") else .12 + .88 * rub
    tone, rough = detail(finish, x/1.21, y/1.21, crc32(name.encode()), width > height)
    if finish == "wood":
        rough = rough - .047 * rub
    return tone * weight * strength, rough * weight * strength
