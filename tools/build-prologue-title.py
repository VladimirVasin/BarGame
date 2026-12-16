"""Bake the localized ink and matching pieces of the prologue title (Pillow)."""
import argparse
import json
import math
from pathlib import Path
import random
import struct

from PIL import Image, ImageChops, ImageDraw, ImageFilter, ImageFont

project = Path(__file__).resolve().parents[1]
resources = project / "Assets/Resources"
entries = json.loads((resources / "Localization/ru.json").read_text())["entries"]
parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument("--hangover", action="store_true", help="Bake the street wake title instead.")
wake = parser.parse_args().hangover
key = "quest.hangover.title" if wake else "opening.chapter.prologue"
word = next(row["value"] for row in entries if row["key"] == key)
if wake:
    word = word.upper()
font = ImageFont.truetype(str(project / "ArtSource/Home/Roboto-Black.ttf"), 440)
left, top, right, bottom = font.getbbox(word)
width, height = right - left + 12, bottom - top + 12
ink = Image.new("L", (width, height))
ImageDraw.Draw(ink).text((6-left, 6-top), word, fill=255, font=font)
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
name = "HangoverInk.png" if wake else "PrologueInk.png"
Image.merge("RGB",(ink,rim,order)).save(out/name, optimize=True)
if not wake:
    (out/"ProloguePieces.bytes").write_bytes(records)
