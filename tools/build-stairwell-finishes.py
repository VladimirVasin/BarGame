"""Bake stairwell finishes, then run build-home-corruption-textures.py --refresh-micro."""
import argparse
import io
from pathlib import Path

import numpy as np
import material_wear
import mineral_wear
import local_wear
import procedural_wear as weather
import surface_masks as masks
from PIL import Image

ROOT = Path(__file__).resolve().parents[1]
SOURCE = ROOT / "ArtSource/Stairwell/Surfaces"
OUTPUT = ROOT / "Assets/Resources/Stairwell/Textures"
SIZE = (512, 512)


def wall():
    # Preserve the building's green-grey paint. Only the narrow cracks and
    # crumbling edges survive, not the scan's large missing patches or pink tint.
    paint = masks.grey(masks.PAINT, SIZE)
    cracks = np.clip((np.median(paint) - paint - 3.) / 17., 0., 1.)
    deposits = masks.normalized(masks.grey(masks.SMEARS, SIZE))
    pores = mineral_wear.layer("StairwellWallPaint", SIZE[0])[0][::-1]
    return -48 * cracks + 7 * np.clip(deposits, -1.8, 1.8) + 145 * pores


def steel():
    oxide = masks.normalized(masks.grey(masks.OXIDE, SIZE))
    scratches = masks.normalized(masks.grey(masks.SCRATCHES, SIZE))
    axis = (np.arange(512, dtype=np.float32)+.5)/512
    trail, _ = local_wear.detail("rust", axis[None,:], axis[::-1,None], 111)
    return (-15 * np.clip(oxide, -2., 2.) + 8 * np.clip(scratches, -.7, 3.)
            + 110 * trail * np.clip(.4+oxide*.42, 0, 1))


def bake(name, detail, compensation):
    size = len(detail)
    with Image.open(SOURCE / name) as original:
        base = np.asarray(original.convert("RGB").resize((size, size), Image.Resampling.LANCZOS), dtype=float)
    # Preserve original tile joins and mean channel values. Late-game wall
    # damage is authored separately in non-repeating room coordinates.
    ramp = np.clip(np.minimum(np.arange(size), np.arange(size - 1, -1, -1)) / 14., 0., 1.)
    detail *= np.outer(ramp, ramp)
    pixels = np.uint8(np.clip(np.rint(base + (detail - detail.mean())[..., None]), 0, 255))
    # Mirror the imported stairwell's tint, contrast and seam limits.
    sample = pixels[::8, ::8] / 255.
    weights = np.array([.2126, .7152, .0722])
    brightness = (((sample + .055) / 1.055) ** 2.4 @ weights).mean() * compensation
    low, high = np.percentile(sample @ weights * 255, [5, 95])
    edges = pixels.astype(float)
    seam = (abs(edges[0] - edges[-1]).mean() + abs(edges[:, 0] - edges[:, -1]).mean()) / 2
    if abs(brightness - 1.) > .08 or high - low < 24 or seam > 16:
        raise ValueError(f"{name}: brightness {brightness}, contrast {high-low}, edge delta {seam}")
    stream = io.BytesIO()
    Image.fromarray(pixels).save(stream, format="PNG", compress_level=9)
    return stream.getvalue()


def floor_atlas(maps):
    """Individual charts, bottom-left origin, matching StairwellWorldBuilder."""
    scan = masks.normalized(masks.grey(masks.CONCRETE, (512, 512)))
    grit = masks.normalized(masks.grey(masks.CONCRETE_ROUGH, (512, 512)))
    bases = {}
    for key in ("Concrete", "StairConcrete"):
        with Image.open(io.BytesIO(maps[f"Stairwell{key}Albedo.png"])) as source:
            bases[key] = np.asarray(source.convert("RGB").resize((256, 256), Image.Resampling.LANCZOS))
    page = np.full((1024, 1024, 3), (163, 164, 153), dtype=np.uint8)
    occupied = np.zeros(page.shape[:2], bool)

    def chart(rect, metres, zone, index=0):
        left, bottom, width, height = rect
        span, depth = metres
        x, z = np.meshgrid(((np.arange(width)+.5)/width-.5)*span, ((np.arange(height)+.5)/height-.5)*depth)
        # Separate offsets prevent duplicated stains across treads.
        u, v = x + index*.73, z + index*.39
        i, j = np.floor(u/4.5*512).astype(int) % 512, np.floor(-v/4.5*512).astype(int) % 512
        dirt = np.clip(scan[j, i], -2.3, 2.3)
        pores = np.clip(grit[j, i], -2.5, 1.5)
        pitch = 2.8 if zone == "entry" else 1.6
        base = bases["Concrete" if zone == "entry" else "StairConcrete"]
        colour = base[np.floor(-v/pitch*256).astype(int) % 256, np.floor(u/pitch*256).astype(int) % 256]
        edge = np.minimum(span/2 - abs(x), depth/2 - abs(z))
        if zone == "step":
            # Local -Z faces the approaching shoe, even on the returning flight.
            lane = np.exp(-((x-.09*np.sin(index*.49))/.46)**4)
            lip = np.exp(-((z+depth/2-.032)/.026)**2)
            wear = lane * (.38 + .84*lip)
            soil = .83*np.exp(-((span/2-abs(x))/.155)**2) + .47*np.exp(-((z-depth/2)/.04)**2)
        else:
            if zone == "entry":
                lane = np.exp(-((x+1.45)/.61)**2 - ((z+3.88)/1.36)**4)
            else:
                lane = np.exp(-((z+.03*np.sin(x*4))/.42)**2)
                if zone == "apartment":
                    lane *= np.clip(x+.38, 0, 1)
            wear = .82*lane
            soil = np.exp(-edge/.21)*(1-.68*lane)
        change = 13*dirt + 6*pores + wear*(27-5*dirt) - soil*(41-7*pores)
        # Dry interior aggregate stays quieter down the polished walking lane.
        mineral, _, _ = weather.concrete(x/span+.5, .5-z/depth, index, .33, damp=0.)
        result = np.clip(np.rint(colour + mineral*(1-.65*lane[..., None]) + change[..., None]), 0, 255).astype(np.uint8)
        region = np.s_[bottom-8:bottom+height+8, left-8:left+width+8]
        if occupied[region].any():
            raise ValueError(f"Floor charts overlap at {rect}")
        occupied[region] = True
        page[region] = np.pad(result, ((8, 8), (8, 8), (0, 0)), mode="edge")

    chart((8, 8, 584, 656), (8.6, 9.6), "entry")
    chart((8, 680, 460, 150), (4.45, 1.45), "middle", 51)
    chart((8, 846, 712, 150), (6.45, 1.36), "apartment", 52)
    for flight in range(3):
        for step in range(16):
            chart((612 + 140*flight, 10 + 42*step, 124, 22), (1.55, .255), "step", 16*flight+step)
    stream = io.BytesIO()
    Image.fromarray(page[::-1]).save(stream, format="PNG", compress_level=9)
    return stream.getvalue()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--validate-only", action="store_true")
    args = parser.parse_args()
    maps = {name: bake(name, field(), gain) for name, field, gain in (
        ("StairwellWallPaintAlbedoV2.png", wall, 2.52),
        ("StairwellCorrodedMetalAlbedoV2.png", steel, 3.98))}
    wood = "StairwellDirtyWoodAlbedo.png"
    with Image.open(SOURCE / wood) as original:
        tone = material_wear.sheet("StairwellDirtyWood", original.width)[0]
    maps[wood] = bake(wood, tone[::-1] * 150, 3.54)
    # Low-amplitude variation in the repeatable base is balanced by reducing the
    # chart-specific mineral layer. Preserve the separate story damage overlays.
    for key, finish, gain, seed in (("Concrete", "stone", 2.51, 110),
                                    ("StairConcrete", "stone", 2.69, 113),
                                    ("DoorPaintAlbedoV2", "enamel", 3.13, 112)):
        name = "Stairwell" + key + (".png" if key.endswith("V2") else "Albedo.png")
        with Image.open(SOURCE / name) as src:
            axis = (np.arange(src.width, dtype=np.float32)+.5)/src.width
        tone, _ = local_wear.detail(finish, axis[None,:], axis[::-1,None], seed)
        maps[name] = bake(name, tone*(65 if finish == "stone" else 92), gain)
    maps["StairwellFloorWear.png"] = floor_atlas(maps)
    for name, data in maps.items():
        path = OUTPUT / name
        if not path.exists() or path.read_bytes() != data:
            if args.validate_only:
                raise ValueError(f"Stale stairwell texture: {name}")
            path.write_bytes(data)
    print("Stairwell paint, steel, wood and floor charts OK")


if __name__ == "__main__":
    main()
