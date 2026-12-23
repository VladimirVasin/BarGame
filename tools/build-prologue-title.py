"""Bake the localized ink and matching pieces of the prologue title (Pillow)."""
import argparse
import json
import math
import random
import struct
from pathlib import Path

from PIL import Image, ImageChops, ImageDraw, ImageFilter, ImageFont

project = Path(__file__).resolve().parents[1]
resources = project / "Assets/Resources"
entries = json.loads((resources / "Localization/ru.json").read_text())["entries"]
parser = argparse.ArgumentParser(description=__doc__)
mode = parser.add_mutually_exclusive_group()
mode.add_argument("--hangover", action="store_true", help="Bake the street wake title instead.")
mode.add_argument("--ammunition", action="store_true", help="Bake the two impressions for the pistol scene.")
mode.add_argument("--encore", action="store_true", help="Bake the theater ending.")
args = parser.parse_args()
wake = args.hangover
key = "quest.ammunition.title" if args.ammunition else "quest.hangover.title" if wake else "opening.chapter.prologue"
if args.encore:
    key = "encore.title"
word = next(row["value"] for row in entries if row["key"] == key)
lines = word.upper().split() if args.ammunition else [word.upper() if wake else word]
font = ImageFont.truetype(str(project / "ArtSource/Home/Roboto-Black.ttf"), 440)
boxes = [font.getbbox(line) for line in lines]
width = max(r - l for l, t, r, b in boxes) + 12
row = max(b - t for l, t, r, b in boxes) + 12
height = row * len(lines)
ink = Image.new("L", (width, height))
for i, (line, (l, t, r, b)) in enumerate(zip(lines, boxes)):
    x, y = (width - r - l) // 2, i * row + (row - b - t) // 2
    ImageDraw.Draw(ink).text((x, y), line, fill=255, font=font)
rim = ink.filter(ImageFilter.MaxFilter(5))
interior = ink.filter(ImageFilter.GaussianBlur(18))
order = Image.new("L", ink.size)
draw = ImageDraw.Draw(order)
rng = random.Random(459)

# Shared corners give adjacent pieces a continuous ink edge until either one lifts.
cols, rows = round(width/23), round(height/23)
grid = [[(round((x + (rng.uniform(-.25,.25) if 0 < x < cols else 0))*width/cols),
          round((y + (rng.uniform(-.25,.25) if 0 < y < rows else 0))*height/rows))
         for x in range(cols+1)] for y in range(rows+1)]
pieces = []
for y in range(rows):
    for x in range(cols):
        corners = [grid[y][x], grid[y][x+1], grid[y+1][x+1], grid[y+1][x]]
        cx, cy = (sum(p[k] for p in corners)//4 for k in (0, 1))
        bounds = (min(p[0] for p in corners), min(p[1] for p in corners),
                  max(p[0] for p in corners)+1, max(p[1] for p in corners)+1)
        mask = Image.new("L", (bounds[2]-bounds[0], bounds[3]-bounds[1]))
        ImageDraw.Draw(mask).polygon([(px-bounds[0],py-bounds[1]) for px,py in corners], fill=255)
        if not ImageChops.multiply(rim.crop(bounds), mask).getbbox():
            continue
        # Ragged exterior strokes lift first, followed by a breeze across the counters.
        wave = .5 + .5*math.sin(cx/95 + cy/60)
        time = .40*interior.getpixel((cx,cy))/255 + .24*cx/width + .13*cy/height + .10*wave + .13*rng.random()
        pieces.append((time, corners))
pieces.sort()
records = bytearray()
for time, corners in pieces:
    rank = round(1 + 253*(time-pieces[0][0])/(pieces[-1][0]-pieces[0][0]))
    draw.polygon(corners, fill=rank)
    uv = [v for x,y in corners for v in (round(x/width*65535),round((1-y/height)*65535))]
    records.extend(struct.pack("<B8H", rank, *uv))
out = resources / "Home"
name = "AmmunitionInk.png" if args.ammunition else "HangoverInk.png" if wake else "PrologueInk.png"
if args.encore:
    name = "EncoreInk.png"
Image.merge("RGB",(ink,rim,order)).save(out/name, optimize=True)
if not wake and not args.ammunition and not args.encore:
    (out/"ProloguePieces.bytes").write_bytes(records)
