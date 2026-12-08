"""Bake two Cyrillic lines into ink fragments and four cockroach gait poses."""
import json
import math
from pathlib import Path
import struct

from PIL import Image, ImageDraw, ImageFont, ImageStat

project = Path(__file__).resolve().parents[1]
resources = project / "Assets/Resources"
entries = {r["key"]: r["value"] for r in json.loads((resources/"Localization/ru.json").read_text(encoding="utf-8"))["entries"]}
width, height = 1024, 512
ink = Image.new("L", (width, 256))
for key, face, size, top, width_limit in [
    ("opening.wall.day", resources/"Fonts/Roboto-Regular.ttf", 74, 12, 950),
    ("opening.wall.work", project/"ArtSource/Home/Roboto-Black.ttf", 108, 96, 950)
]:
    text = entries[key]
    font = ImageFont.truetype(str(face), size)
    left, upper, right, lower = font.getbbox(text)
    line = Image.new("L", (right-left, lower-upper))
    ImageDraw.Draw(line).text((-left, -upper), text, font=font, fill=255)
    line = line.crop(line.getbbox())
    if line.width > width_limit:
        line = line.resize((width_limit, line.height), Image.Resampling.LANCZOS)
    ink.paste(line, ((width-line.width)//2, top))

# Every nonempty patch leaves from the ink's centre of mass, including thin edge strokes.
cells = bytearray()
for top in range(0,256,32):
    for left in range(0,width,32):
        tile = ink.crop((left,top,left+32,top+32))
        if not tile.getbbox():
            continue
        mass = ImageStat.Stat(tile).sum[0]
        pixels = tile.load()
        cx = sum((u+.5)*pixels[u,v] for v in range(32) for u in range(32))/mass
        cy = sum((v+.5)*pixels[u,v] for v in range(32) for u in range(32))/mass
        cells.extend(struct.pack("<4H",left,top,round((left+cx)*16),round((top+cy)*16)))

atlas=Image.new("RGBA",(width,height))
letter=Image.new("RGBA",ink.size,(230,212,180,255))
letter.putalpha(ink)
atlas.paste(letter,(0,0))
# The roach points up. Alternate the two tripods and let the feelers sweep out of phase.
for frame in range(4):
    bug=Image.new("RGBA",(256,256))
    pen=ImageDraw.Draw(bug)
    dark=(38,25,20,255)
    for side in (-1,1):
        for leg,(hip,knee,foot) in enumerate(((112,99,81),(132,139,148),(153,179,202))):
            step=math.sin(frame*math.pi/2+leg*math.pi+(side+1)*math.pi/2)
            pen.line([(128+side*20,hip),(128+side*48,knee+step*11),(128+side*66,foot+step*19)],
                     fill=(76,52,39,255),width=5)
        sweep=math.sin(frame*math.pi/2+side)*6
        pen.line([(128+side*9,85),(128+side*25,57),
                  (128+side*(45+sweep),34),(128+side*(63+sweep),23)], fill=(95,73,52,255),width=3)
        pen.line([(128+side*10,185),(128+side*19,205)],fill=dark,width=4)
    pen.ellipse((111,73,145,107),fill=dark)
    pen.polygon([(128,85),(148,94),(156,123),(153,151),(144,177),(128,196),(111,176),
                 (103,150),(101,122),(108,97)],fill=(65,40,28,255))
    pen.polygon([(106,122),(118,112),(127,114),(126,182),(111,164)],fill=(108,72,43,255))
    pen.polygon([(130,114),(146,113),(150,127),(143,163),(130,182)],fill=(86,52,32,255))
    pen.ellipse((104,92,152,122),fill=(76,47,30,255))
    pen.arc((105,92,151,119),186,285,fill=(158,116,73,255),width=4)
    pen.line([(112,128),(115,152),(123,170)],fill=(136,94,58,255),width=3)
    atlas.paste(bug,(256*frame,256))
folder=resources/"Home"
atlas.save(folder/"OpeningWakeWriting.png", optimize=True)
(folder/"OpeningWakeWritingCells.bytes").write_bytes(cells)
