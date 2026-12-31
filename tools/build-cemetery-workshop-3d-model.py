"""The engraver's workshop. Unity metres, visitors enter facing +Z."""

import argparse
import hashlib
import importlib.util
import json
import math
import sys
from pathlib import Path

sys.dont_write_bytecode = True
import bpy
import numpy as np
from mathutils import Vector

TOOLS = Path(__file__).resolve().parent
sys.path.insert(0, str(TOOLS))
import itertools

import interior_kit as kit
from atlas_kit import PixelCanvas, decode_generated_png
from bar_parts import u_rotated
from world_contact_finishes import BARE_METAL, PAINTED_STEEL, RUBBER, WOOD, response

spec = importlib.util.spec_from_file_location("metres", TOOLS / "build-city-offshore-boats-3d-model.py")
base = importlib.util.module_from_spec(spec)
spec.loader.exec_module(base)
OUT = TOOLS.parent / "Assets/Resources/City/Engraver"
# Pigment, smoothness. A single shared Lit chart for the entire room.
PALETTE = {
    "plaster": (143, 145, 128, 0.12),
    "concrete": (99, 100, 91, 0.17),
    "timber": (118, 94, 72, 0.24),
    "oak": (161, 132, 94, 0.28),
    "paint": (68, 94, 89, 0.25),
    "steel": (76, 84, 81, 0.37),
    "iron": (45, 53, 54, 0.21),
    "tin": (147, 151, 141, 0.46),
    "grip": (48, 45, 42, 0.14),
    "cloth": (94, 83, 67, 0.13),
    "paper": (198, 191, 165, 0.09),
    "stone": (43, 47, 51, 0.53),
    "cut": (97, 99, 103, 0.13),
    "dust": (156, 156, 144, 0.11),
    "rust": (120, 79, 58, 0.22),
    "apron": (74, 84, 89, 0.12),
    "blank": (65, 69, 72, 0.24),
    "rim": (117, 134, 126, 0.28),
    "work": (41, 45, 49, 0.44),
    "proof": (201, 194, 168, 0.1),
    "olive": (52, 68, 42, 0.65),
    "claret": (67, 47, 39, 0.58),
    "bone": (206, 197, 167, 0.16),
    "done": (42, 46, 50, 0.55),
}
COL = {k: tuple(c / 255 for c in v[:3]) + (1.0,) for k, v in PALETTE.items()}
RECT = {k: (i % 8 * 128, i // 8 * 128, 128, 128) for i, k in enumerate(PALETTE)}
RECT.update(
    bone=(896, 640, 48, 80),
    olive=(944, 640, 40, 80),
    claret=(984, 640, 40, 80),
    blank=(896, 384, 128, 128),
    rim=(896, 512, 128, 128),
    work=(0, 384, 320, 640),
    done=(320, 384, 320, 640),
    proof=(640, 384, 256, 344),
    plaster=(0, 256, 512, 128),
    concrete=(512, 256, 512, 128),
    stone=(640, 728, 384, 296),
)


def santa_planes(plane):
    """One pattern for the reference sheet, the work in progress and the finished stone."""
    # Shoulders, fur collar and the broad planes beneath the beard.
    plane(2, (6, 115), (12, 99), (34, 85), (67, 85), (89, 99), (94, 115))
    plane(1, (11, 100), (27, 84), (72, 84), (89, 100), (77, 97), (73, 105), (49, 114), (26, 102))
    plane(4, (23, 48), (76, 48), (83, 72), (78, 70), (82, 84), (75, 81),
          (72, 96), (66, 93), (62, 108), (57, 104), (48, 118), (35, 106),
          (34, 99), (28, 103), (26, 88), (19, 91), (23, 78), (16, 80))
    plane(5, (20, 64), (51, 74), (61, 92), (52, 106), (53, 97), (46, 108),
          (34, 92), (34, 98), (23, 82), (28, 84))
    plane(3, (57, 86), (77, 67), (72, 85), (68, 82), (64, 96))
    plane(2, (33, 77), (68, 77), (56, 91), (45, 91))
    plane(1, (38, 78), (62, 78), (55, 88), (45, 88))
    plane(5, (42, 79), (58, 79), (54, 82), (46, 82))

    # Stocking cap folded over to the left, with a bright rolled brim.
    plane(2, (13, 37), (17, 24), (36, 11), (54, 8), (73, 19), (79, 39),
          (27, 38), (29, 26), (21, 31), (18, 39))
    plane(3, (17, 24), (36, 11), (54, 8), (66, 17), (45, 14), (35, 21))
    plane(1, (28, 30), (41, 20), (31, 34))
    plane(5, (6, 39), (10, 33), (16, 32), (21, 38), (20, 46), (14, 51), (8, 48))
    plane(4, (8, 48), (15, 45), (21, 38), (20, 46), (14, 51))
    plane(2, (25, 43), (76, 43), (74, 69), (63, 76), (38, 76), (25, 64))
    plane(3, (26, 44), (58, 44), (53, 58), (48, 71), (28, 68))
    plane(5, (22, 36), (37, 31), (65, 31), (80, 36), (79, 48), (65, 44),
          (37, 44), (23, 48))
    plane(4, (65, 31), (80, 36), (79, 48), (65, 44), (71, 39))
    for sign in (-1, 1):
        def mirrored(level, *points, sign=sign):
            plane(level, *((50 + sign * u, v) for u, v in points))

        # Bushy eyebrows, dark eyes, cheeks and upturned halves of the moustache.
        mirrored(5, (3, 53), (6, 48), (16, 46), (23, 52), (16, 51), (10, 54))
        mirrored(1, (5, 58), (11, 54), (16, 55), (20, 59), (14, 58), (11, 61))
        mirrored(4, (10, 64), (17, 60), (23, 62), (19, 68))
        mirrored(1, (0, 70), (13, 69), (24, 75), (32, 69), (28, 81), (17, 86), (0, 78))
        mirrored(5, (0, 71), (12, 67), (23, 73), (32, 67), (29, 76),
                 (18, 82), (7, 79), (0, 76))
        mirrored(4, (7, 79), (17, 78), (29, 76), (18, 82))
    plane(2, (41, 65), (46, 60), (55, 60), (60, 66), (56, 72), (45, 72))
    plane(4, (41, 65), (46, 60), (55, 60), (56, 66), (46, 70))


def portrait(tile, kind, holiday=False):
    """Broad cut planes shared by the working drawing and the half-pecked stone."""
    h, w = tile.shape[:2]
    yy, xx = np.mgrid[:h, :w]
    x = 100 * (xx + 0.5) / w
    y = 132 * (yy + 0.5) / h if kind == "proof" else 200 * (yy + 0.5) / h
    tone = np.zeros((h, w), np.int16)
    edge = np.zeros((h, w), bool)

    def plane(level, *points):
        inside = np.zeros_like(edge)
        outline = np.zeros_like(edge) if holiday else edge
        for (a, b), (c, d) in zip(points, points[1:] + points[:1]):
            if d != b:
                inside ^= ((b > y) != (d > y)) & (x < a + (y - b) * (c - a) / (d - b))
            t = np.clip(((x - a) * (c - a) + (y - b) * (d - b)) / ((a - c) ** 2 + (b - d) ** 2), 0, 1)
            outline[:] |= (x - a - t * (c - a)) ** 2 + (y - b - t * (d - b)) ** 2 < 0.145
        if holiday:
            # The moustache and rolled brim cover the construction lines below.
            edge[inside] = False
            edge[:] |= outline
        tone[inside] = level

    if holiday:
        santa_planes(plane)
    else:
        portrait_planes(plane, kind)
    if kind == "proof":
        tile[edge] = [69, 68, 60, 27]
        return
    if kind == "work":
        # Keep the tuft of the beard visible, leave the right cheek and coat in outline.
        finished = (y < 108) & (x < 86 - 0.20 * y) if holiday else (y < 88) & (x < 84 - 0.29 * y)
        tone[(~finished) & (~edge)] = 0
        tone[(~finished) & edge] = 2
    dots = ((xx % 5 - 2) ** 2 + (yy % 5 - 2) ** 2) <= 2
    value = np.take([0, 16, 46, 80, 110, 143], tone) + dots * 32
    mask = tone > 0
    tile[mask, :3] += value[mask, None].astype(np.uint8)
    tile[mask, 3] = 40


def portrait_planes(plane, kind):
    plane(2, (9, 115), (15, 99), (40, 87), (61, 87), (87, 99), (93, 115))
    plane(4, (33, 92), (40, 79), (60, 79), (66, 92), (51, 117))
    plane(1, (46, 99), (51, 95), (55, 99), (54, 104), (57, 115), (46, 115), (49, 104))
    plane(2, (33, 64), (30, 46), (20, 48), (23, 61))
    plane(2, (67, 65), (69, 46), (79, 48), (76, 61))
    plane(3, (26, 36), (38, 22), (62, 20), (74, 37), (70, 72), (56, 88), (43, 88), (30, 72))
    plane(5, (27, 38), (37, 26), (55, 27), (48, 48), (30, 50))
    plane(2, (52, 47), (71, 42), (68, 70), (57, 84), (59, 66))
    plane(4, (31, 54), (46, 53), (39, 66), (34, 65))
    plane(1, (30, 46), (39, 43), (47, 47), (44, 49), (32, 48))
    plane(1, (54, 47), (65, 43), (70, 47), (56, 49))
    for a in (39, 61):
        plane(5, (a - 6, 52), (a, 49), (a + 6, 52), (a, 54))
        plane(1, (a - 2, 50), (a + 2, 50), (a + 1, 54), (a - 2, 53))
    plane(5, (50, 47), (53, 64), (44, 64))
    plane(1, (44, 64), (57, 63), (51, 67))
    plane(4, (43, 80), (57, 78), (54, 85), (46, 85))
    if kind == "done":
        plane(4, (26, 45), (23, 32), (40, 19), (63, 21), (74, 33), (75, 48), (67, 35), (46, 31), (30, 37))
        plane(1, (39, 72), (60, 70), (54, 74), (43, 74))
        plane(1, (23, 37), (25, 22), (43, 15), (65, 19), (76, 34), (60, 27), (39, 31))
    else:
        plane(
            2,
            (27, 48),
            (20, 32),
            (27, 21),
            (49, 13),
            (68, 16),
            (78, 31),
            (73, 46),
            (64, 31),
            (51, 34),
            (34, 33),
        )
        plane(5, (21, 32), (28, 21), (54, 14), (64, 18), (35, 30))
        plane(4, (43, 32), (65, 19), (71, 24), (63, 29))
        plane(1, (34, 75), (39, 68), (48, 65), (61, 67), (66, 75), (52, 71), (49, 73), (45, 71))
        plane(5, (38, 71), (43, 67), (49, 66), (46, 69))
        plane(1, (44, 75), (56, 75), (52, 77))


def atlas(holiday=False):
    pixels = np.zeros((1024, 1024, 4), dtype=np.uint8)
    rng = np.random.default_rng(829)
    for key, (r, g, b, gloss) in PALETTE.items():
        x, y, w, h = RECT[key]
        v, u = np.mgrid[0 : h - 8, 0 : w - 8]
        u, v = u / w, v / h
        grain = rng.normal(0, 2, u.shape)
        finish = {
            "grip": RUBBER,
            "steel": BARE_METAL,
            "tin": BARE_METAL,
            "paint": PAINTED_STEEL,
            "oak": WOOD,
            "timber": WOOD,
        }.get(key)
        if finish:
            chip = (v > 0.88 + 0.06 * np.sin(47 * u)) * (grain > 1)
            gloss, _ = response(finish, np.sin(np.pi * u) ** 4 * (0.8 if key == "grip" else 0.2), chip)
            if finish == WOOD:
                grain += 6 * np.sin(98 * v + 2 * np.sin(12 * u)) + 3 * np.sin(201 * v)
            grain += chip * 15
        if key in ("plaster", "concrete"):
            grain += 5 * np.sin(24 * u + 3 * np.sin(9 * v)) - 20 * (
                v > 0.88 + 0.055 * np.sin(17 * u) + grain * 0.01
            )
        if key in ("stone", "work", "done", "blank", "cut"):
            grain += 9 * (grain > 3)
        tile = np.empty((*u.shape, 4), np.uint8)
        tile[:, :, :3] = [r, g, b] + grain[:, :, None]
        tile[:, :, 3] = np.rint(gloss * 255)
        if key in ("work", "done", "proof"):
            portrait(tile, key, holiday)
        pixels[y : y + h, x : x + w] = np.pad(tile, ((4, 4), (4, 4), (0, 0)), mode="edge")
    image = PixelCanvas(1024, 1024)
    image.pixels[:] = pixels.tobytes()
    from local_atlas_wear import canvas
    canvas("workshop", image)
    return image.png_bytes()


def holiday_atlas(target, validate):
    png = atlas(holiday=True)
    if validate:
        assert target.read_bytes() == png
        original = (OUT / "Workshop.png").read_bytes()
        assert original == atlas()
        # Include the smoothness channel and gutters in this check.
        before, after = (np.frombuffer(decode_generated_png(data)[2], np.uint8).reshape(1024, 1024, 4)
                         for data in (original, png))
        changed = np.any(before != after, axis=2)
        for key in ("work", "done", "proof"):
            x, y, w, h = RECT[key]
            interior = changed[y+4 : y+h-4, x+4 : x+w-4]
            assert interior.any(), key
            interior[:] = False
        assert not changed.any()
    else:
        target.parent.mkdir(parents=True, exist_ok=True)
        target.write_bytes(png)
    print("SantaWorkshop", hashlib.sha256(png).hexdigest())


class Part:
    def __init__(self, name, origin=(0, 0, 0)):
        self.name, self.origin = name, Vector(origin)
        self.mesh = base.Geometry()
        self.uv = {}

    def box(self, key, pos, size, bevel=0.006, angle=(0, 0, 0), panel=None):
        shape = kit.chamfered_box((0, 0, 0), size, min(bevel, min(size) * 0.2))
        verts, faces = kit.translated(u_rotated(shape, angle), pos)
        start = len(self.mesh.faces)
        self.mesh.add(verts, faces, COL[key])
        if panel:
            # Local front (-Z) carries the full chart, including the uncut granite foot.
            for i, face in enumerate(faces):
                if all(abs(shape[0][j][2] + size[2] / 2) < 1e-6 for j in face):
                    first = len(self.mesh.vertices) - len(verts)
                    self.uv[start + i] = (
                        panel,
                        {
                            first + j: (x / size[0] + 0.5, 0.5 - y / size[1])
                            for j, (x, y, _) in enumerate(shape[0])
                        },
                    )

    def rod(self, key, a, b, r, end=None, n=8):
        self.mesh.rod(a, b, r, COL[key], n, end)

    def hose(self, key, r, *points):
        for a, b in itertools.pairwise(points):
            self.rod(key, a, b, r)

    def seal(self):
        obj = self.mesh.object(self.name, root, mat)
        keys = {v: k for k, v in COL.items()}
        layer = obj.data.uv_layers.active.data
        for poly, color in zip(obj.data.polygons, self.mesh.colors):
            points = [Vector(base.source(obj.data.vertices[i].co)) for i in poly.vertices]
            axes = sorted(
                range(3), key=lambda a: max(p[a] for p in points) - min(p[a] for p in points), reverse=True
            )[:2]
            if poly.index in self.uv:
                key, projection = self.uv[poly.index]
                coords = [projection[i] for i in poly.vertices]
            else:
                key = keys[color]
                coords = []
                for axis in axes:
                    lo, hi = min(p[axis] for p in points), max(p[axis] for p in points)
                    coords.append([(p[axis] - lo) / max(hi - lo, 0.12) for p in points])
                coords = zip(*coords)
            x, y, w, h = RECT[key]
            for loop, (u, v) in zip(poly.loop_indices, coords):
                layer[loop].uv = ((x + 4.5 + u * (w - 9)) / 1024, 1 - (y + 4.5 + v * (h - 9)) / 1024)
        obj.location = base.source(self.origin)
        for point in obj.data.vertices:
            point.co -= obj.location
        return obj


def solid(name, pos, size):
    boxes.append({"name": name, "center": pos, "size": size})
    g = base.Geometry()
    g.box((0, 0, 0), size, COL["iron"])
    obj = g.object("COL_" + name, root, mat)
    obj.location = base.source(pos)
    obj.display_type = "WIRE"
    obj.hide_render = True


def shell():
    m = Part("Masonry")
    b, r = m.box, m.rod

    def block(name, key, p, d):
        b(key, p, d, 0.004)
        solid(name, p, d)

    block("Floor", "concrete", (0, -0.045, 0), (4.5, 0.17, 3.8))
    # Sloped wall crowns meet the underside of the folded tin roof.
    for s in (-1, 1):
        x = 2.17 * s
        block("Side" + str(s), "plaster", (x, 1.305, 0), (0.16, 2.53, 3.8))
        b("concrete", (x, 0.205, 0), (0.176, 0.33, 3.8))
        # Dark weatherboarding on the face washed by the lodge bulb.
        if s == 1:
            for j in range(14):
                b("iron", (2.264, 0.442 + j * 0.156, 0), (0.032, 0.153, 3.79))
            for z in (-1.832, 0, 1.832):
                b("steel", (2.288, 1.463, z), (0.023, 2.22, 0.058))
        b("timber", (2.079 * s, 0.365, 0), (0.033, 0.062, 3.5))
        b("timber", (2.074 * s, 1.308, -1.731), (0.045, 2.55, 0.042))
        b("timber", (2.074 * s, 1.308, 1.731), (0.045, 2.55, 0.042))
        block("Front" + str(s), "plaster", (1.535 * s, 1.305, -1.82), (1.11, 2.53, 0.16))
        block("Back" + str(s), "plaster", (1.685 * s, 1.305, 1.82), (0.81, 2.53, 0.16))
        for z in (-1.91, 1.91):
            b("timber", (x, 1.31, z), (0.115, 2.54, 0.06))
        b("timber", (0.967 * s, 1.16, -1.82), (0.085, 2.24, 0.21))
        b("paint", (1.448 * s, 1.14, -1.988), (0.91, 2.16, 0.058))
        solid("Door" + str(s), (1.448 * s, 1.14, -1.988), (0.91, 2.16, 0.058))
        for i in range(6):
            b("rim" if i == 2 else "paint", ((1.072 + 0.15 * i) * s, 1.14, -2.026), (0.145, 2.13, 0.022))
        for h in (0.38, 1.88):
            b("iron", (1.17 * s, h, -2.052), (0.45, 0.06, 0.026))
            r("steel", (0.976 * s, h - 0.065, -1.956), (0.976 * s, h + 0.065, -1.956), 0.036)
            b("steel", (0.976 * s, h, -2.01), (0.04, 0.05, 0.09))
        m.hose(
            "tin",
            0.015,
            (1.79 * s, 0.94, -2.034),
            (1.79 * s, 0.94, -2.108),
            (1.79 * s, 1.13, -2.108),
            (1.79 * s, 1.13, -2.034),
        )

    block("Lintel", "plaster", (0, 2.41, -1.82), (1.96, 0.32, 0.16))
    b("timber", (0, 2.25, -1.82), (2.03, 0.09, 0.225))
    block("Sill", "plaster", (0, 0.51, 1.82), (2.56, 0.94, 0.16))
    block("Head", "plaster", (0, 2.425, 1.82), (2.56, 0.29, 0.16))
    b("oak", (0, 0.98, 1.77), (2.67, 0.07, 0.31))
    for x in (-1.25, -0.43, 0.43, 1.25):
        b("paint", (x, 1.645, 1.81), (0.065, 1.27, 0.11))
    for h in (1.04, 1.95, 2.25):
        b("paint", (0, h, 1.808), (2.54, 0.06, 0.12))
    glass = Part("Glass")
    glass.box("tin", (0, 1.645, 1.81), (2.5, 1.21, 0.012))
    glass.seal()
    solid("Window", (0, 1.645, 1.81), (2.56, 1.27, 0.11))
    # Ceiling, side fascias and raised seams. Roof drains toward the fence.
    b("timber", (0, 2.61, 0), (4.19, 0.08, 3.8))
    b("timber", (0, 2.753, -1.85), (4.21, 0.214, 0.1))
    for s in (-1, 1):
        verts, faces = kit.box((2.17 * s, 2.665, 0), (0.165, 0.19, 3.8))
        m.mesh.add([(x, y - 0.053 * z if y > 2.67 else y, z) for x, y, z in verts], faces, COL["timber"])
    b("iron", (0, 2.811, 0), (4.88, 0.107, 4.36), 0.015, (3, 0, 0))
    for i in range(-6, 7):
        b("steel", (i * 0.38, 2.875, 0), (0.037, 0.037, 4.36), 0.007, (3, 0, 0))
    b("timber", (0, 2.576, -1.914), (4.45, 0.072, 0.046))
    for z in (-1.57, -0.57, 0.43, 1.43):
        b("timber", (0, 2.505, z), (4.2, 0.13, 0.11))
    solid("Roof", (0, 2.61, 0), (4.88, 0.1, 4.36))
    # Two outdoor blanks in a timber cradle on the apron.
    for x in (1.22, 1.74):
        b("timber", (x, 0.055, -2.48), (0.14, 0.11, 0.79))
        for z in (-2.685, -2.465, -2.252):
            b("timber", (x, 0.21, z), (0.095, 0.25, 0.067))
    for i in range(2):
        b("blank" if i else "cut", (1.48, 0.39, -2.35 - i * 0.235), (0.87, 0.56, 0.13), 0.023)
    solid("Outside", (1.48, 0.335, -2.48), (0.87, 0.67, 0.79))
    m.seal()


# Surface coordinates, measured along the rake from the lower edge.
def rake(x, d, h=0):
    a = math.radians(36)
    return (0.33 + x, 0.701 + d * math.sin(a) + h * math.cos(a), -0.085 + d * math.cos(a) - h * math.sin(a))


def bench():
    m = Part("Easel")
    b, r = m.box, m.rod
    for s in (-1, 1):
        x = 0.33 + s * 0.285
        b("iron", (x, 0.08, 0.391), (0.085, 0.08, 1.04))
        for d in (0.06, 0.88):
            _, y, z = rake(0, d, -0.124)
            b("paint", (x, (0.12 + y) / 2, z), (0.055, y - 0.12, 0.055))
            r("tin", (x - 0.045, y - 0.025, z), (x + 0.045, y - 0.025, z), 0.018)
        b("steel", rake(0.285 * s, 0.49, -0.122), (0.06, 1.09, 0.074), 0.006, (54, 0, 0))
        b("grip", rake(s * 0.161, 0.5, -0.089), (0.045, 1, 0.018), 0.003, (54, 0, 0))
        b("steel", rake(s * 0.161, -0.022, -0.045), (0.078, 0.044, 0.17), 0.006, (54, 0, 0))
    for d in (0.045, 0.5, 0.93):
        b("iron", rake(0, d, -0.119), (0.52, 0.06, 0.043), 0.004, (54, 0, 0))
    b("stone", rake(0, 0.5, -0.04), (0.50, 1, 0.08), 0.014, (54, 0, 0), "work")
    b("grip", (0.33, 0.723, -0.152), (0.54, 0.067, 0.095), 0.014)
    b("steel", (0.33, 0.676, -0.148), (0.62, 0.04, 0.072))
    solid("Stand", (0.33, 0.661, 0.351), (0.636, 1.242, 1.09))
    for x in (0.07, 0.59):
        r("steel", (x, 0.586, 0.037), (x, 0.667, -0.15), 0.017)
    # Drawing board clamped to the frame.
    r("iron", (0.049, 0.68, 0.008), (-0.15, 0.974, 0.209), 0.019)
    b("timber", (-0.15, 1.072, 0.23), (0.282, 0.389, 0.026), 0.005, (21, 0, 0))
    b("paper", (-0.15, 1.08, 0.211), (0.25, 0.343, 0.012), 0.002, (21, 0, 0), "proof")
    b("tin", (-0.15, 1.244, 0.269), (0.097, 0.035, 0.034), 0.003, (21, 0, 0))
    # Task light and extraction duct.
    m.hose(
        "grip",
        0.006,
        (0.476, 1.719, 0.108),
        (0.728, 1.77, 0.211),
        (0.872, 1.53, 0.59),
        (0.95, 0.167, 0.577),
        (1.347, 0.05, 0.341),
        (1.96, 0.05, 0.326),
        (2.054, 0.735, 0.3),
    )
    m.hose(
        "paint", 0.021, (0.62, 0.94, 0.68), (0.835, 1.52, 0.59), (0.728, 1.74, 0.211), (0.476, 1.71, 0.108)
    )
    for x, y, z in ((0.835, 1.52, 0.59), (0.728, 1.74, 0.211)):
        r("steel", (x - 0.037, y, z), (x + 0.037, y, z), 0.042)
    r("paint", (0.476, 1.715, 0.108), (0.476, 1.59, 0.108), 0.041, 0.129, 12)
    lens = Part("Lens")
    lens.rod("paper", (0.476, 1.59, 0.108), (0.476, 1.576, 0.108), 0.109, n=12)
    lens.seal()
    m.hose(
        "steel",
        0.055,
        (-0.035, 1.203, 0.45),
        (-0.076, 1.27, 0.486),
        (-0.08, 1.41, 1.18),
        (-0.08, 0.72, 1.54),
        (-0.08, 0.72, 1.74),
    )
    r("iron", (-0.035, 1.203, 0.45), (0.043, 1.163, 0.425), 0.055, 0.081)
    b("steel", (-0.08, 0.72, 1.71), (0.28, 0.28, 0.075))
    # A low wheeled machinist's seat, with a screw stem and worn back pad.
    for i in range(5):
        a = math.tau * i / 5
        x, z = 0.33 + 0.25 * math.cos(a), -0.5 + 0.25 * math.sin(a)
        r("steel", (0.33, 0.18, -0.5), (x, 0.104, z), 0.025)
        r("grip", (x, 0.04, z), (x, 0.107, z), 0.039)
    r("steel", (0.33, 0.15, -0.5), (0.33, 0.438, -0.5), 0.044)
    r("grip", (0.33, 0.432, -0.5), (0.33, 0.52, -0.5), 0.212, n=12)
    m.hose("steel", 0.023, (0.33, 0.43, -0.5), (0.33, 0.412, -0.733), (0.33, 0.85, -0.77))
    b("cloth", (0.33, 0.845, -0.775), (0.395, 0.19, 0.081), 0.024, (-7, 0, 0))
    solid("Seat", (0.33, 0.28, -0.5), (0.447, 0.48, 0.462))
    solid("Backrest", (0.33, 0.682, -0.758), (0.392, 0.52, 0.12))
    m.seal()


def equipment():
    m = Part("Fittings")
    b, r = m.box, m.rod
    # Drawer cart on the right, with a line to the wall socket.
    b("paint", (0.941, 0.412, 0.076), (0.50, 0.744, 0.64), 0.012)
    b("oak", (0.941, 0.811, 0.076), (0.526, 0.056, 0.672))
    for h in (0.21, 0.45, 0.675):
        b("rim", (0.941, h, -0.255), (0.451, 0.20, 0.031))
        b("steel", (0.941, h + 0.04, -0.285), (0.168, 0.03, 0.041))
    solid("Cart", (0.941, 0.439, 0.076), (0.526, 0.798, 0.672))
    b("grip", (0.871, 0.86, -0.031), (0.16, 0.042, 0.109))
    tool = Part("Engraver", (0.875, 0.9, -0.036))
    for a, c, w, t, key in (
        (0.74, 0.78, 0.0015, 0.005, "tin"),
        (0.78, 0.815, 0.006, 0.021, "steel"),
        (0.815, 0.9, 0.021, 0.022, "grip"),
        (0.9, 0.987, 0.031, 0.028, "paint"),
        (0.987, 1.021, 0.028, 0.018, "tin"),
        (1.021, 1.05, 0.014, 0.008, "grip"),
    ):
        tool.rod(key, (a, 0.902, -0.031), (c, 0.902, -0.031), w, t, 10)
    tool.box("rust", (0.947, 0.931, -0.031), (0.029, 0.008, 0.014))
    tool.seal()
    # Six flexible spans between the pen and the fixed lead on the cart.
    for i in range(6):
        p = (1.05 + i * 0.03, 0.902 - 0.097 * i / 6, -0.031 + 0.062 * i / 6)
        lead = Part("Lead" + str(i), p)
        lead.rod("grip", p, (p[0] + 0.1, p[1], p[2]), 0.006)
        lead.seal()
    m.hose(
        "grip",
        0.006,
        (1.23, 0.805, 0.031),
        (1.247, 0.196, 0.04),
        (1.35, 0.048, 0.19),
        (2.02, 0.048, 0.25),
        (2.06, 0.72, 0.25),
    )
    b("paper", (2.064, 0.74, 0.25), (0.058, 0.109, 0.146))
    b("tin", (0.95, 0.862, 0.257), (0.31, 0.046, 0.198))
    for i in range(6):
        r("iron", (0.86, 0.889, 0.192 + 0.024 * i), (1.028, 0.889, 0.192 + 0.024 * i), 0.004)
    brush = Part("Brush", (0.973, 0.849, -0.159))
    brush.rod("oak", (0.861, 0.851, -0.159), (1.082, 0.851, -0.159), 0.012)
    brush.rod("tin", (0.824, 0.851, -0.159), (0.871, 0.851, -0.159), 0.015)
    brush.rod("cloth", (0.767, 0.851, -0.159), (0.825, 0.851, -0.159), 0.02, 0.015)
    brush.seal()
    # Back rack with a finished stone, offcuts and a second blank.
    for x in (-1.85, -0.63):
        b("steel", (x, 0.829, 1.584), (0.067, 1.578, 0.063))
        b("timber", (x, 0.096, 1.346), (0.12, 0.112, 0.662))
    for h in (0.19, 0.814, 1.516):
        b("timber", (-1.24, h, 1.588), (1.346, 0.071, 0.096))
    b("oak", (-1.24, 0.18, 1.287), (1.37, 0.056, 0.433))
    b("stone", (-1.055, 0.814, 1.457), (0.60, 1.212, 0.114), 0.024, (3, 0, 0), "done")
    b("cut", (-1.644, 0.675, 1.456), (0.47, 0.934, 0.118), 0.022, (4, 0, 0))
    solid("Rack", (-1.24, 0.829, 1.36), (1.36, 1.578, 0.537))
    # Bench and a shallow shelf fixed to the left wall.
    for x in (-1.986, -1.538):
        for z in (-1.27, 0.625):
            b("timber", (x, 0.438, z), (0.089, 0.796, 0.09))
    b("oak", (-1.76, 0.877, -0.32), (0.62, 0.082, 2.08))
    solid("Counter", (-1.76, 0.479, -0.32), (0.62, 0.878, 2.08))
    for h in (1.43, 1.928):
        b("timber", (-1.971, h, -0.75), (0.25, 0.045, 1.29))
        for z in (-1.22, -0.27):
            r("steel", (-2.09, h - 0.23, z), (-1.88, h - 0.02, z), 0.017)
        for i in range(3 if h == 1.43 else 0, 5):
            x, z = -1.975, -1.25 + i * 0.212
            r("paint" if i % 2 else "cloth", (x, h + 0.022, z), (x, h + 0.174, z), 0.069)
            r("tin", (x, h + 0.174, z), (x, h + 0.2, z), 0.075)
    solid("Shelf", (-1.971, 1.661, -0.75), (0.25, 0.535, 1.29))
    for i in range(3):
        z = 0.454 - i * 0.331
        b("stone", (-1.757, 0.943, z), (0.368, 0.05, 0.268))
        if i == 2:
            continue
        for j in range(5):
            r(
                "dust",
                (-1.88, 0.969, z - 0.08 + j * 0.032),
                (-1.76 + 0.015 * j, 0.969, z - 0.08 + j * 0.032),
                0.002 + j * 0.00055,
            )
    b("tin", (-1.55, 0.923, -0.587), (0.053, 0.01, 0.65))
    r("paper", (-1.626, 0.926, -0.619), (-1.686, 0.926, -0.755), 0.008)
    # Goggles, a folded dust mask and the apron on the peg.
    for z in (-1.1, -0.992):
        r("iron", (-1.73, 0.918, z), (-1.73, 0.956, z), 0.057)
        r("rim", (-1.73, 0.956, z), (-1.73, 0.965, z), 0.048)
    m.hose(
        "grip",
        0.007,
        (-1.73, 0.93, -1.155),
        (-1.96, 0.932, -1.185),
        (-1.96, 0.932, -0.896),
        (-1.73, 0.93, -0.937),
    )
    r("paper", (-1.919, 0.918, -0.557), (-1.919, 0.985, -0.557), 0.087, 0.044)
    b("steel", (2.023, 1.78, -0.86), (0.14, 0.05, 0.048))
    m.hose("cloth", 0.014, (2.014, 1.537, -1.002), (2.014, 1.8, -0.86), (2.014, 1.537, -0.716))
    b("apron", (2.014, 1.342, -0.86), (0.04, 0.4, 0.314))
    b("apron", (2.014, 0.846, -0.86), (0.051, 0.612, 0.523))
    b("cloth", (1.982, 0.974, -0.86), (0.017, 0.205, 0.332))
    # Folded rag and dustpan under the bench. Stone grit lies in the tray.
    for i in range(3):
        b("cloth", (-1.941, 0.935 + i * 0.031, -0.402), (0.16, 0.032, 0.093), 0.012, (0, 5 * i, 0))
    b("steel", (-1.705, 0.053, -0.204), (0.316, 0.026, 0.245))
    for z in (-0.32, -0.088):
        b("steel", (-1.705, 0.084, z), (0.305, 0.056, 0.014))
    r("oak", (-1.845, 0.061, -0.204), (-1.993, 0.165, -0.204), 0.018)
    for i in range(19):
        b(
            "dust",
            (-1.79 + 0.071 * math.cos(i * 7), 0.068, -0.2 + 0.073 * math.sin(i * 5)),
            (0.028, 0.005, 0.012),
            0.001,
            (0, i * 19, 0),
        )
    # Closed utility cabinet and pail.
    b("paint", (1.674, 1.017, 1.442), (0.796, 1.954, 0.54), 0.015)
    solid("Locker", (1.674, 1.017, 1.442), (0.796, 1.954, 0.54))
    for x in (1.48, 1.867):
        b("rim", (x, 1.015, 1.165), (0.37, 1.875, 0.031))
        b("steel", (x, 1.02, 1.124), (0.078, 0.034, 0.061))
        for i in range(4):
            b("iron", (x, 1.78 - 0.045 * i, 1.144), (0.219, 0.013, 0.012))
    r("tin", (1.876, 0.04, -1.422), (1.876, 0.35, -1.422), 0.12, 0.161, 10)
    r("iron", (1.876, 0.35, -1.422), (1.876, 0.354, -1.422), 0.144, n=10)
    r("oak", (1.884, 0.35, -1.44), (2.034, 1.11, -1.58), 0.015)
    solid("Pail", (1.876, 0.197, -1.422), (0.30, 0.314, 0.30))
    m.seal()


def still_life():
    # Empty wine bottles with open necks and bands of stained paper.
    m = Part("EmptyBottles")
    for i, (x, y, z, h) in enumerate(
        (
            (-1.965, 1.4525, -1.25, 0.325),
            (-1.991, 1.4525, -1.11, 0.302),
            (-1.945, 1.4525, -0.855, 0.272),
            (-1.90, 0.918, 0.648, 0.319),
            (-1.75, 0.918, 0.635, 0.281),
            (0.725, 1.015, 1.68, 0.293),
            (0.91, 1.015, 1.711, 0.334),
            (1.025, 1.015, 1.666, 0.306),
            (-0.355, 1.015, 1.673, 0.322),
        )
    ):
        glass = "claret" if i in (1, 4, 5, 8) else "olive"
        verts = []
        n = 10
        for high, radius in (
            (0, 0.035),
            (0.018, 0.04),
            (0.59, 0.04),
            (0.645, 0.037),
            (0.718, 0.019),
            (0.75, 0.014),
            (0.944, 0.014),
            (0.953, 0.017),
            (0.993, 0.017),
            (1, 0.015),
            (1, 0.010),
            (0.911, 0.010),
        ):
            for j in range(n):
                a = math.tau * j / n + math.pi / 2
                verts.append((x + radius * math.cos(a), y + high * h, z + radius * math.sin(a)))
        faces = [tuple(range(n)), tuple(reversed(range(len(verts) - n, len(verts))))]
        for j in range(len(verts) - n):
            k = j + 1 if j % n != n - 1 else j + 1 - n
            faces.append((j, k, k + n, j + n))
        m.mesh.add(verts, faces, COL[glass])
        m.rod("iron", (x, y + 0.926 * h, z), (x, y + 0.944 * h, z), 0.010, n=10)
        if i not in (1, 6):
            m.rod(
                "paper" if i % 2 == 0 else "cloth", (x, y + 0.18 * h, z), (x, y + 0.46 * h, z), 0.0406, n=10
            )
            m.rod("rust", (x, y + 0.35 * h, z), (x, y + 0.375 * h, z), 0.041, n=10)
            m.rod("rust" if i % 2 else "tin", (x, y + 0.84 * h, z), (x, y + 0.938 * h, z), 0.0146, n=10)
    m.seal()

    # An animal skull used for drawing practice. The upper jaw rests on the third granite sample.
    skull = Part("AnimalSkull")

    def pt(u, v, w):
        return (-1.757 + 0.75 * (u - 0.15) - 0.66 * w, 0.968 + v, -0.208 + 0.66 * (u - 0.15) + 0.75 * w)

    def loft(rows, key="bone"):
        verts = []
        faces = []
        for row, (u, y, half, height) in enumerate(rows):
            for j in range(10):
                a = j * math.tau / 10
                verts.append(pt(u, y + height * math.cos(a), half * math.sin(a)))
                k = row * 10 + j
                nxt = row * 10 + (j + 1) % 10
                if row:
                    faces.append((k - 10, nxt - 10, nxt, k))
        faces.extend((tuple(range(10)), tuple(range(len(verts) - 10, len(verts)))))
        skull.mesh.add(verts, faces, COL[key])

    loft(
        (
            (0.002, 0.067, 0.03, 0.045),
            (0.027, 0.075, 0.064, 0.062),
            (0.077, 0.087, 0.069, 0.068),
            (0.127, 0.083, 0.048, 0.063),
            (0.161, 0.077, 0.059, 0.054),
            (0.21, 0.064, 0.044, 0.046),
            (0.252, 0.056, 0.029, 0.029),
            (0.29, 0.05, 0.021, 0.014),
        )
    )
    loft(
        (
            (0.143, 0.042, 0.049, 0.027),
            (0.196, 0.042, 0.047, 0.031),
            (0.242, 0.034, 0.028, 0.018),
            (0.282, 0.025, 0.023, 0.013),
            (0.31, 0.027, 0.032, 0.011),
        )
    )
    loft(
        (
            (0.191, 0.103, 0.041, 0.016),
            (0.23, 0.09, 0.034, 0.015),
            (0.275, 0.075, 0.03, 0.009),
            (0.297, 0.065, 0.015, 0.004),
        )
    )
    for s in (-1, 1):

        def chain(key, r, *path, sign=s):
            skull.hose(key, r, *(pt(u, y, sign * w) for u, y, w in path))

        # Deep orbital bowls and projecting zygomatic arches.
        ring = []
        for j in range(11):
            a = math.tau * j / 10
            ring.append(
                (0.112 + 0.042 * math.cos(a), 0.094 + 0.04 * math.sin(a), 0.071 + 0.007 * math.cos(a))
            )
        chain("bone", 0.008, *ring)
        for j in range(10):
            a, b = ring[j : j + 2]
            skull.mesh.add(
                [pt(u, y, w * s) for u, y, w in (a, b, (0.112, 0.092, 0.060), (0.112, 0.092, 0.055))],
                [(0, 1, 2), (0, 2, 3), (0, 3, 1), (1, 3, 2)],
                COL["grip" if j < 5 else "cloth"],
            )
        chain(
            "bone",
            0.011,
            (0.018, 0.05, 0.044),
            (0.069, 0.045, 0.076),
            (0.128, 0.054, 0.075),
            (0.17, 0.073, 0.05),
        )
        chain(
            "bone",
            0.008,
            (0.042, 0.119, 0.04),
            (0.10, 0.134, 0.07),
            (0.15, 0.12, 0.061),
            (0.224, 0.086, 0.037),
        )
        chain("cloth", 0.006, (0.245, 0.062, 0.024), (0.269, 0.053, 0.021), (0.287, 0.047, 0.017))
        chain("bone", 0.006, (0.221, 0.05, 0.033), (0.271, 0.035, 0.027), (0.306, 0.032, 0.03))
        for i in range(6):
            u = 0.132 + i * 0.016
            skull.rod(
                "paper",
                pt(u, 0.032, 0.035 * s),
                pt(u, 0.001 * (i % 2), (0.037 - 0.001 * i) * s),
                0.009,
                0.007,
                5,
            )
        for i in range(3):
            skull.rod(
                "bone",
                pt(0.304, 0.026, (0.005 + 0.009 * i) * s),
                pt(0.311, 0.008, (0.006 + 0.009 * i) * s),
                0.006,
                0.004,
                5,
            )
    skull.seal()


def generate():
    global root, mat, boxes
    base.reset()
    root = base.empty("EngravingWorkshop")
    mat = base.material("Workshop")
    boxes = []
    shell()
    bench()
    equipment()
    still_life()
    anchors = {
        "Seat": (0.33, 0.52, -0.5),
        "Feet": (0.33, 0.04, -0.139),
        "HandLeft": (0.161, 0.757, -0.152),
        "ToolRest": (0.875, 0.902, -0.031),
        "Lead": (1.23, 0.805, 0.031),
        "BrushRest": (0.973, 0.851, -0.159),
        "Needle": rake(0, 0.57),
        "Lamp": (0.476, 1.55, 0.108),
        "Drawing": (-0.15, 1.08, 0.211),
        "Door": (0, 0.04, -1.9),
    }
    for name, p in anchors.items():
        base.empty("ANCHOR_" + name, root, p)
    bpy.context.view_layer.update()
    meshes = [o for o in root.children if o.type == "MESH" and not o.name.startswith("COL_")]
    data = {}
    for o in meshes:
        lo, hi = kit.bounds(([base.source(o.matrix_world @ v.co) for v in o.data.vertices], []))
        data[o.name] = {"bounds": [round(v, 5) for v in (*lo, *hi)], "triangles": len(o.data.loop_triangles)}
    assert abs(data["AnimalSkull"]["bounds"][1] - 0.968) < 0.001
    assert sum(m["triangles"] for m in data.values()) < 20000
    assert len({box["name"] for box in boxes}) == len(boxes)
    # The working tip touches the exposed granite, including after the duct is fitted.
    normal = Vector(base.source((0, math.cos(math.radians(36)), -math.sin(math.radians(36)))))
    tip = Vector(base.source(anchors["Needle"]))
    hit, point, _, _ = bpy.data.objects["Easel"].ray_cast(tip + normal * 0.25, -normal, distance=0.255)
    assert hit and (point - tip).length < 0.001
    for x in (-0.78, 0, 0.78):
        for y in (0.12, 1.2, 2.1):
            assert not bpy.data.objects["Masonry"].ray_cast(
                Vector((x, -2.6, y)), Vector((0, 1, 0)), distance=1.1
            )[0]
    return {"parts": data, "anchors": anchors, "boxes": boxes}


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--model-dir", type=Path)
    parser.add_argument("--validate-only", action="store_true")
    parser.add_argument("--holiday-only", action="store_true")
    args = parser.parse_args(sys.argv[sys.argv.index("--") + 1 :])
    if args.holiday_only:
        destination = args.model_dir or OUT.parents[1] / "NewYearSet"
        holiday_atlas(destination / "SantaWorkshop.png", args.validate_only)
        sys.exit(0)
    args.model_dir = args.model_dir or OUT
    model = generate()
    png = atlas()
    model["atlasSHA256"] = hashlib.sha256(png).hexdigest()
    contract = json.dumps(model, indent=2, sort_keys=True) + "\n"
    target = args.model_dir / "Workshop"
    if args.validate_only:
        assert target.with_suffix(".json").read_text() == contract
        assert target.with_suffix(".png").read_bytes() == png
        assert target.with_suffix(".fbx").is_file()
    else:
        args.model_dir.mkdir(parents=True, exist_ok=True)
        target.with_suffix(".json").write_text(contract)
        target.with_suffix(".png").write_bytes(png)
        base.export(root, target.with_suffix(".fbx"))
    print("Engraver", model["parts"])
