"""Build deterministic albedo sheets for the generated Gothic church.

The sheets are intentionally modest 512 px authored textures.  Broad surfaces
tile, while sacred art, murals and glass are atlases consumed by UV'd
Blender panels.  Unity binds them to material assets cloned from the project's
shared RuntimePrimitiveLit and CityNoirEmission materials.

Run from the repository root::

    python tools/build-church-textures.py
"""

from __future__ import annotations

import argparse
import mineral_wear
import hashlib
import math
import random
import sys
from pathlib import Path

from PIL import Image, ImageDraw, ImageFilter

ROOT = Path(__file__).resolve().parents[1]
DEFAULT_OUTPUT = ROOT / "Assets" / "Church" / "Textures"
SIZE = 512
SEED = 260826


def clamp(value: float) -> int:
    return max(0, min(255, round(value)))


def wrapping_noise(
    rng: random.Random,
    lattice: int,
    amplitude: float,
) -> Image.Image:
    cell = Image.new("L", (lattice, lattice))
    cell.putdata([
        clamp(128 + rng.uniform(-amplitude, amplitude))
        for _ in range(lattice * lattice)
    ])
    tiled = Image.new("L", (lattice * 3, lattice * 3))
    for x in range(3):
        for y in range(3):
            tiled.paste(cell, (x * lattice, y * lattice))
    expanded = tiled.resize((SIZE * 3, SIZE * 3), Image.Resampling.BICUBIC)
    return expanded.crop((SIZE, SIZE, SIZE * 2, SIZE * 2))


def tinted_noise(
    rng: random.Random,
    color: tuple[int, int, int],
    lattice: int,
    amplitude: float,
) -> Image.Image:
    noise = wrapping_noise(rng, lattice, amplitude)
    image = Image.new("RGB", (SIZE, SIZE), color)
    source = noise.load()
    pixels = image.load()
    for y in range(SIZE):
        for x in range(SIZE):
            delta = source[x, y] - 128
            pixels[x, y] = tuple(clamp(channel + delta) for channel in color)
    return image


def wrapped_line(
    draw: ImageDraw.ImageDraw,
    start: tuple[float, float],
    end: tuple[float, float],
    fill: tuple[int, int, int],
    width: int,
) -> None:
    for ox in (-SIZE, 0, SIZE):
        for oy in (-SIZE, 0, SIZE):
            draw.line(
                ((start[0] + ox, start[1] + oy),
                 (end[0] + ox, end[1] + oy)),
                fill=fill,
                width=width,
            )


def wrapped_ellipse(
    draw: ImageDraw.ImageDraw,
    center: tuple[float, float],
    radii: tuple[float, float],
    fill: tuple[int, int, int],
) -> None:
    for ox in (-SIZE, 0, SIZE):
        for oy in (-SIZE, 0, SIZE):
            cx, cy = center[0] + ox, center[1] + oy
            rx, ry = radii
            draw.ellipse((cx - rx, cy - ry, cx + rx, cy + ry), fill=fill)


def plaster(rng: random.Random) -> Image.Image:
    image = tinted_noise(rng, (218, 216, 201), 20, 13)
    draw = ImageDraw.Draw(image)
    for _ in range(42):
        x = rng.uniform(0, SIZE)
        y = rng.uniform(0, SIZE)
        length = rng.uniform(18, 90)
        tone = rng.choice(((166, 169, 157), (184, 180, 163)))
        wrapped_line(
            draw,
            (x, y),
            (x + rng.uniform(-9, 9), y + length),
            tone,
            rng.choice((1, 1, 2)),
        )
    for _ in range(18):
        wrapped_ellipse(
            draw,
            (rng.uniform(0, SIZE), rng.uniform(0, SIZE)),
            (rng.uniform(10, 38), rng.uniform(4, 15)),
            rng.choice(((181, 185, 171), (194, 190, 172))),
        )
    return image.filter(ImageFilter.GaussianBlur(0.75))


def stone(rng: random.Random) -> Image.Image:
    image = tinted_noise(rng, (178, 177, 166), 24, 15)
    draw = ImageDraw.Draw(image)
    course = 64
    for row in range(SIZE // course):
        y = row * course
        wrapped_line(draw, (0, y), (SIZE, y), (111, 113, 108), 5)
        offset = 0 if row % 2 == 0 else course
        for x in range(offset, SIZE + course, course * 2):
            wrapped_line(
                draw,
                (x, y),
                (x, y + course),
                (119, 120, 113),
                4,
            )
    for _ in range(80):
        wrapped_ellipse(
            draw,
            (rng.uniform(0, SIZE), rng.uniform(0, SIZE)),
            (rng.uniform(2, 8), rng.uniform(1, 5)),
            rng.choice(((135, 137, 130), (204, 199, 181))),
        )
    return image.filter(ImageFilter.GaussianBlur(0.45))


def wood(rng: random.Random) -> Image.Image:
    image = tinted_noise(rng, (172, 139, 103), 16, 13)
    draw = ImageDraw.Draw(image)
    for x in range(0, SIZE, 64):
        wrapped_line(draw, (x, 0), (x, SIZE), (103, 73, 52), 5)
        wrapped_line(draw, (x + 5, 0), (x + 5, SIZE), (207, 174, 127), 2)
    for _ in range(45):
        x = rng.uniform(0, SIZE)
        y = rng.uniform(0, SIZE)
        wrapped_line(
            draw,
            (x, y),
            (x + rng.uniform(-5, 5), y + rng.uniform(25, 100)),
            rng.choice(((119, 83, 58), (201, 164, 119))),
            rng.choice((1, 2)),
        )
    return image.filter(ImageFilter.GaussianBlur(0.4))


def metal(rng: random.Random) -> Image.Image:
    image = tinted_noise(rng, (154, 160, 151), 28, 17)
    draw = ImageDraw.Draw(image)
    for x in range(0, SIZE, 86):
        wrapped_line(draw, (x, 0), (x, SIZE), (81, 91, 86), 4)
        wrapped_line(draw, (x + 4, 0), (x + 4, SIZE), (196, 199, 183), 2)
    for _ in range(70):
        x = rng.uniform(0, SIZE)
        y = rng.uniform(0, SIZE)
        length = rng.uniform(8, 70)
        wrapped_line(
            draw,
            (x, y),
            (x + length, y + rng.uniform(-2, 2)),
            rng.choice(((101, 111, 104), (185, 189, 174))),
            1,
        )
    return image.filter(ImageFilter.GaussianBlur(0.35))


def floor(rng: random.Random) -> Image.Image:
    image = tinted_noise(rng, (154, 149, 137), 24, 12)
    draw = ImageDraw.Draw(image)
    tile = 64
    # Old buff and smoke-grey encaustic tiles keep the original grout
    # spacing. The star insets are flat contrasting stone, not relief.
    for y in range(0, SIZE, tile):
        for x in range(0, SIZE, tile):
            if (x // tile + y // tile) % 2:
                image.paste(image.crop((x,y,x+tile,y+tile)).point(lambda p: int(p * .81)), (x,y))
            elif x % 128 == 0:
                cx, cy = x + 32, y + 32
                draw.polygon([(cx + r*math.cos(i*math.pi/4), cy + r*math.sin(i*math.pi/4))
                              for i, r in enumerate([16, 6] * 4)], fill=(109,94,73))
    for index in range(0, SIZE, tile):
        wrapped_line(draw, (index, 0), (index, SIZE), (91, 89, 84), 4)
        wrapped_line(draw, (0, index), (SIZE, index), (91, 89, 84), 4)
        wrapped_line(draw, (index + 4, 0), (index + 4, SIZE), (185, 179, 161), 1)
        wrapped_line(draw, (0, index + 4), (SIZE, index + 4), (185, 179, 161), 1)
    for _ in range(35):
        x = rng.uniform(0, SIZE)
        y = rng.uniform(0, SIZE)
        wrapped_line(
            draw,
            (x, y),
            (x + rng.uniform(8, 34), y + rng.uniform(-3, 3)),
            (103, 100, 94),
            1,
        )
    return image.filter(ImageFilter.GaussianBlur(0.3))


def textile(rng: random.Random) -> Image.Image:
    image = tinted_noise(rng, (111, 34, 31), 20, 11)
    draw = ImageDraw.Draw(image)
    gold = (180, 127, 59)
    # Woven lozenges at a physical repeat of 13.75 cm on the velvet.
    for y in range(0, SIZE, 64):
        for x in range(y % 128, SIZE, 128):
            for dx in (-64,64):
                wrapped_line(draw, (x, y), (x + dx, y + 64), (141, 71, 40), 2)
            wrapped_ellipse(draw, (x, y), (4, 4), gold)
            for dx,dy in ((1,0),(-1,0),(0,1),(0,-1)):
                wrapped_line(draw, (x+dx*6,y+dy*6), (x+dx*13,y+dy*13), gold, 3)
    return image.filter(ImageFilter.GaussianBlur(0.25))


def sacred_art_atlas(rng: random.Random) -> Image.Image:
    image = Image.new("RGB", (SIZE, SIZE), (92, 58, 34))
    draw = ImageDraw.Draw(image)
    cell = SIZE // 4
    dark, gold = (56,39,33), (219,177,79)
    robes = ((89, 35, 31), (36, 58, 83), (75, 52, 77), (43, 75, 57))
    for row in range(4):
        for column in range(4):
            left = column * cell
            top = row * cell
            inset = 8
            draw.rectangle(
                (left + inset, top + inset, left + cell - inset, top + cell - inset),
                fill=(130 + row * 6, 94 + column * 4, 39),
                outline=(225, 185, 73),
                width=6,
            )
            cx = left + cell // 2
            # UV rows start at the bottom. The procession walks from
            # narthex to choir along the north wall, returning on the south.
            station = (3-row)*4 + column + 1
            draw.polygon([(left+14,top+90),(cx,top+68),(left+114,top+84),
                          (left+114,top+114),(left+14,top+114)], fill=(93,74,54))

            def figure(x, h, colour, halo=False, left=left, top=top):
                y = top+h
                x += left
                if halo:
                    draw.ellipse((x-15,y-15,x+15,y+15), fill=gold, outline=dark)
                draw.polygon([(x-7,y+7),(x+6,y+6),(x+16,top+108),
                              (x-15,top+108)], fill=colour, outline=dark)
                draw.ellipse((x-7,y-8,x+7,y+7), fill=(183,137,91), outline=dark, width=2)
                draw.line([(x-4,y+8),(x-7,top+104)], fill=gold,width=2)

            if station in (1,4,5,6,8,10,11,12,13,14):
                figure(29,54,robes[station%4])
            if station in (1,8,11,12,13,14):
                figure(99,52,robes[(station+1)%4])
            if 2 <= station <= 9:
                fallen = station in (3,7,9)
                offset = 14 if fallen else 0
                draw.line([(left+21,top+29+offset),(left+97,top+86+offset)],fill=dark,width=9)
                draw.line([(left+26,top+65+offset),(left+61,top+21+offset)],fill=dark,width=8)
                figure(65,68 if fallen else 47,robes[0],True)
            elif station in (11,12,13):
                draw.line([(cx,top+17),(cx,top+108)],fill=dark,width=9)
                draw.line([(cx-32,top+43),(cx+32,top+43)],fill=dark,width=8)
                figure(64,40 if station == 12 else 69,robes[0],True)
                if station == 12:
                    draw.line([(cx-27,top+43),(cx,top+54),(cx+27,top+43)],fill=robes[0],width=6)
            elif station == 14:
                draw.rectangle((cx-37,top+81,cx+37,top+109),fill=dark)
                draw.polygon([(cx-33,top+81),(cx-18,top+70),(cx+32,top+81)],fill=(203,180,128))
                draw.ellipse((cx-30,top+63,cx-11,top+81),fill=gold)
            else:
                figure(64,42,robes[0],True)
                if station == 10:
                    figure(95,55,robes[1])
            # A few stable chips stop the atlas reading as pristine print.
            for _ in range(5):
                x = rng.randint(left + 12, left + cell - 12)
                y = rng.randint(top + 12, top + cell - 12)
                draw.rectangle((x, y, x + 2, y + 2), fill=(77, 52, 37))
    return image.filter(ImageFilter.GaussianBlur(0.35))


def mural_atlas(rng: random.Random) -> Image.Image:
    image = Image.new("RGB", (SIZE, SIZE), (107, 119, 116))
    draw = ImageDraw.Draw(image)
    cell_w = SIZE // 4
    cell_h = SIZE // 2
    for row in range(2):
        for column in range(4):
            x0 = column * cell_w
            y0 = row * cell_h
            draw.rectangle(
                (x0 + 5, y0 + 5, x0 + cell_w - 5, y0 + cell_h - 5),
                fill=(84 + row * 12, 106 + column * 4, 111 - row * 7),
                outline=(159, 137, 89),
                width=5,
            )
            cx = x0 + cell_w // 2
            draw.ellipse((cx - 34, y0 + 33, cx + 34, y0 + 101), fill=(172, 143, 73))
            draw.ellipse((cx - 20, y0 + 47, cx + 20, y0 + 91), fill=(160, 119, 89))
            draw.polygon(
                ((cx, y0 + 95), (x0 + 20, y0 + 230), (x0 + cell_w - 20, y0 + 230)),
                fill=((87, 42, 42) if column % 2 == 0 else (44, 63, 87)),
            )
            for _ in range(15):
                px = rng.randint(x0 + 8, x0 + cell_w - 8)
                py = rng.randint(y0 + 8, y0 + cell_h - 8)
                draw.point((px, py), fill=(70, 74, 69))
    return image.filter(ImageFilter.GaussianBlur(0.6))


def glass_atlas(rng: random.Random) -> Image.Image:
    # Match the regions in assign_atlas_uv. Leaded glass uses a single
    # non-repeating atlas. No painted glare or lighting gradients.
    lead = (25,31,33)
    blue, ochre, wine, jade = (69,110,135),(172,131,61),(126,56,46),(56,99,87)
    colour = (blue,ochre,wine,jade)
    image = Image.new("RGB", (SIZE,SIZE), lead)
    draw = ImageDraw.Draw(image)
    for radius, tint in ((124,ochre),(117,blue),(108,jade)):
        draw.ellipse((128-radius,128-radius,128+radius,128+radius),
                     fill=tint, outline=lead, width=3)

    def polar(r, spokes):
        angle = spokes*math.tau/16
        return 128+r*math.cos(angle),128+r*math.sin(angle)

    for i in range(16):
        draw.polygon([polar(26,i+.5),polar(72,i),polar(115,i+.5),polar(72,i+1)],
                     fill=colour[(i*2)%3], outline=lead, width=3)
        draw.polygon([polar(47,i+.5),polar(78,i+.25),polar(94,i+.5),polar(78,i+.75)],
                     fill=ochre if i%2 else jade, outline=lead, width=2)
    draw.ellipse((100,100,156,156),fill=wine,outline=lead,width=4)
    draw.polygon([polar(r,i) for i,r in enumerate([23,12]*8)],fill=ochre)
    # Five nave panes and a shorter paired belfry design.
    for i in range(6):
        cx = round((i+.5)*SIZE/5) if i < 5 else 314
        top = 256 if i < 5 else 0
        draw.rectangle((cx-48,top+4,cx+48,top+251),fill=colour[(i+3)%4],
                       outline=lead,width=3)
        draw.rectangle((cx-41,top+11,cx+41,top+244),outline=ochre,width=4)
        for j in range(3):
            y = top+58+j*70
            diamond = [(cx,y-42),(cx+38,y),(cx,y+42),(cx-38,y)]
            draw.polygon(diamond, fill=colour[(i+j)%4], outline=lead, width=4)
            draw.ellipse((cx-21,y-21,cx+21,y+21),fill=colour[(i+j+1)%4],
                         outline=lead,width=3)
            for x in (-9,9):
                for dy in (-9,9):
                    draw.ellipse((cx+x-5,y+dy-5,cx+x+5,y+dy+5),
                                 fill=ochre if j%2 else blue, outline=lead,width=2)
    draw.rectangle((382,8,505,248),fill=(184,139,74))
    grain = wrapping_noise(rng,84,15)
    return Image.blend(image, grain.convert("RGB"), .08).filter(ImageFilter.GaussianBlur(.36))


BUILDERS = {
    "ChurchPlasterAlbedo.png": plaster,
    "ChurchStoneAlbedo.png": stone,
    "ChurchWoodAlbedo.png": wood,
    "ChurchMetalAlbedo.png": metal,
    "ChurchFloorAlbedo.png": floor,
    "ChurchTextileAlbedo.png": textile,
    "ChurchSacredArtAtlasAlbedo.png": sacred_art_atlas,
    "ChurchMuralAtlasAlbedo.png": mural_atlas,
    "ChurchGlassAtlasAlbedo.png": glass_atlas,
}

TILEABLE = {
    "ChurchPlasterAlbedo.png",
    "ChurchStoneAlbedo.png",
    "ChurchWoodAlbedo.png",
    "ChurchMetalAlbedo.png",
    "ChurchFloorAlbedo.png",
    "ChurchTextileAlbedo.png",
}


def seal_edges(image: Image.Image) -> Image.Image:
    """Make the sampled wrap boundary exact after non-wrapping blur passes."""
    pixels = image.load()
    for y in range(SIZE):
        pixels[SIZE - 1, y] = pixels[0, y]
    for x in range(SIZE):
        pixels[x, SIZE - 1] = pixels[x, 0]
    return image


def seam_error(image: Image.Image) -> int:
    pixels = image.load()
    horizontal = max(
        max(abs(a - b) for a, b in zip(pixels[0, y], pixels[SIZE - 1, y]))
        for y in range(SIZE)
    )
    vertical = max(
        max(abs(a - b) for a, b in zip(pixels[x, 0], pixels[x, SIZE - 1]))
        for x in range(SIZE)
    )
    return max(horizontal, vertical)


def finish_layer(name):
    import numpy as np
    import local_wear
    axis = (np.arange(SIZE, dtype=np.float32) + .5) / SIZE
    x, y = np.meshgrid(axis, axis)
    if name == "Wood":
        tone, rough = local_wear.detail("wood", x, 1-y, 126)
        edge = np.exp(-np.minimum(x*8%1, 1-x*8%1)*15)
        return tone*.46, rough*.5-.035*edge
    # The original 64px grout grid. No fissures or added sheen on star insets.
    _, grout, variation = local_wear.graphs.tile(x*8, y*8)
    joint = np.minimum(np.minimum(x*8%1, 1-x*8%1), np.minimum(y*8%1, 1-y*8%1))
    loss = (joint < .059) * grout * (.46+.54*variation)
    return -.18*loss, .085*loss


def material_response(name: str) -> Image.Image:
    """Physical slopes/roughness/cavity, sharing the albedo's authored joints.

    Geometry, not brightness, defines relief: dark paint/figures never become
    holes. Physical tile pitches match the generator's metre charts.
    """
    import numpy as np

    y, x = np.mgrid[0:SIZE, 0:SIZE].astype(float)
    rng = np.random.default_rng(int.from_bytes(hashlib.sha256(name.encode()).digest()[:8], "little"))
    grain = np.zeros((SIZE, SIZE), dtype=float)
    for _ in range(8):
        a, b = rng.integers(1, 18, size=2)
        grain += np.sin((x * a + y * b) * math.tau / SIZE + rng.uniform(0, math.tau)) / 8
    height = grain * .00012
    cavity = np.ones_like(height)
    roughness = np.full_like(height, .78)
    distance_x = np.minimum(x % 64, 64 - x % 64)
    distance_y = np.minimum(y % 64, 64 - y % 64)
    if name == "Stone":
        stagger = (np.floor(y / 64) % 2) * 64
        joint_x = np.minimum((x - stagger) % 128, 128 - (x - stagger) % 128)
        joint = np.maximum(np.exp(-(distance_y / 2.3) ** 2), np.exp(-(joint_x / 1.8) ** 2))
        height -= joint * .0025
        cavity -= joint * .15
        roughness = .81 + grain * .055
    elif name == "Floor":
        joint = np.maximum(np.exp(-(distance_x / 1.7) ** 2), np.exp(-(distance_y / 1.7) ** 2))
        height -= joint * .0018
        cavity -= joint * .16
        # Worn faces keep a broad quiet sheen; recessed mortar stays matte.
        roughness = .55 + joint * .24 + grain * .035
    elif name == "Wood":
        joint = np.exp(-(distance_x / 1.8) ** 2)
        height += np.sin((x * 27 + np.sin(y * math.tau / SIZE) * 3) * math.tau / SIZE) * .00014
        height -= joint * .001
        cavity -= joint * .11
        roughness = .62 + joint * .17 + grain * .065
    elif name == "Metal":
        pitch = x % 86
        joint = np.exp(-(np.minimum(pitch, 86 - pitch) / 1.6) ** 2)
        height -= joint * .0006
        cavity -= joint * .06
        roughness = .48 + grain * .075 + joint * .13
    elif name == "Textile":
        height += np.sin(x * math.tau / 4) * np.sin(y * math.tau / 4) * .00007
        roughness = .91 + grain * .025
    elif name != "Plaster":
        raise ValueError(name)
    if name in ("Wood", "Floor"):
        roughness += finish_layer(name)[1]
    metres_per_texel = {"Plaster": 1.7, "Stone": .75, "Wood": .75,
                        "Metal": .4, "Floor": 1.25, "Textile": .55}[name] / SIZE
    du = (np.roll(height, -1, axis=1) - np.roll(height, 1, axis=1)) / (2 * metres_per_texel)
    # Image rows run opposite the model's V axis.
    dv = (np.roll(height, 1, axis=0) - np.roll(height, -1, axis=0)) / (2 * metres_per_texel)
    channels = np.stack((du * .5 + .5, dv * .5 + .5, roughness, cavity), axis=-1)
    if name in ("Stone", "Plaster", "Metal", "Textile"):
        mineral_wear.apply("ChurchInterior" + name, channels[::-1], "response", metres_per_texel * SIZE)
    return seal_edges(Image.fromarray(np.round(np.clip(channels, 0, 1) * 255).astype("uint8")).copy())


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--output", type=Path, default=DEFAULT_OUTPUT)
    parser.add_argument("--responses-only", action="store_true")
    parser.add_argument("--validate-only", action="store_true")
    args = parser.parse_args()
    args.output.mkdir(parents=True, exist_ok=True)

    print("CHURCH TEXTURES BUILD OK")
    for name, builder in (() if args.responses_only else BUILDERS.items()):
        rng = random.Random(f"{SEED}:{name}")
        image = builder(rng).convert("RGB")
        if name in ("ChurchStoneAlbedo.png", "ChurchPlasterAlbedo.png",
                     "ChurchMetalAlbedo.png", "ChurchTextileAlbedo.png"):
            import numpy as np
            pigment = np.asarray(image, np.float32) / 255
            pitch = {"Plaster": 1.7, "Stone": .75, "Metal": .4, "Textile": .55}[name[6:-10]]
            mineral_wear.apply("ChurchInterior" + name[6:-10], pigment[::-1], "albedo", pitch)
            image = Image.fromarray(np.uint8(np.rint(pigment * 255)))
        if name in ("ChurchWoodAlbedo.png", "ChurchFloorAlbedo.png"):
            import numpy as np
            tone, _ = finish_layer(name[6:-10])
            image = Image.fromarray(np.uint8(np.clip(np.rint(np.asarray(image)*(1+tone[...,None])),0,255)))
        if name in TILEABLE:
            image = seal_edges(image)
        if image.size != (SIZE, SIZE):
            raise RuntimeError(f"{name} lost its {SIZE} px contract")
        target = args.output / name
        if args.validate_only:
            if not target.exists() or Image.open(target).convert("RGB").tobytes() != image.tobytes():
                raise RuntimeError(f"Stale church albedo: {name}")
        else:
            image.save(target, "PNG", optimize=False)
        digest = hashlib.sha256(target.read_bytes()).hexdigest()
        if name in TILEABLE and seam_error(image) > 2:
            raise RuntimeError(f"{name} has an excessive wrapped-edge delta")
        print(f"  {name}: sha256 {digest[:16]}")
    for family in ("Plaster", "Stone", "Wood", "Metal", "Floor", "Textile"):
        response = material_response(family)
        target = args.output / f"Church{family}Response.png"
        if args.validate_only:
            if not target.exists() or Image.open(target).convert("RGBA").tobytes() != response.tobytes():
                raise RuntimeError(f"Stale church response: {family}")
        else:
            response.save(target, "PNG", optimize=False)
        if seam_error(response) != 0:
            raise RuntimeError(f"Non-periodic church response: {family}")
        print(f"  {target.name}: physical RG/B/A, wrapped")
    print(f"  Output: {args.output}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
