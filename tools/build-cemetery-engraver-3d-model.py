"""Seated portrait engraver. Same bind skeleton, hands and facial chart as the city women."""

import argparse
import importlib.util
import math
import sys
from dataclasses import replace
from pathlib import Path

sys.dont_write_bytecode = True
import bpy
import numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree

TOOLS = Path(__file__).resolve().parent
sys.path.insert(0, str(TOOLS))
spec = importlib.util.spec_from_file_location("woman", TOOLS / "build-default-npc-woman-3d-model.py")
woman = importlib.util.module_from_spec(spec)
spec.loader.exec_module(woman)
base, can = woman.base, woman.cannery
OUT = TOOLS.parent / "Assets/Resources/City/Engraver"

# Four columns. Faces are a separate speech atlas.
FINISH = {
    "skin": (196, 161, 147, 36),
    "denim": (38, 39, 44, 22),
    "tee": (31, 29, 34, 18),
    "check": (142, 48, 46, 24),
    "leather": (36, 35, 40, 104),
    "lapel": (53, 50, 54, 126),
    "sole": (23, 23, 25, 35),
    "welt": (174, 129, 59, 56),
    "steel": (151, 146, 136, 151),
    "root": (31, 37, 52, 51),
    "indigo": (43, 60, 87, 59),
    "blue": (64, 89, 124, 71),
    "light": (84, 110, 139, 65),
    "lace": (65, 62, 59, 28),
}


def faces():
    """SpeechFaceAnimation: five expressions by six mouth shapes, 8 cells per row."""
    c = can.PixelCanvas(512, 256)
    tiles = np.frombuffer(c.pixels, np.uint8).reshape(256, 512, 4)
    j, i = np.indices((128, 128))
    x, y = abs(i - 63.5) * 0.5, (j * 0.5 - 6) / 0.92

    def spot(a, b, w, h):
        return np.exp(-(((x - a) / w) ** 2) - ((y - b) / h) ** 2)

    for cell in range(32):
        expression, mouth = divmod(cell % 30, 6)
        tone = np.broadcast_to(np.array(FINISH["skin"], float), (128, 128, 4)).copy()
        rgb = tone[:, :, :3]

        def shade(mask, colour, rgb=rgb):
            rgb[:] += mask[:, :, None] * np.array(colour)

        shade(spot(17, 42, 8, 7) + spot(1, 53, 6, 2), (-24, -24, -18))
        shade(spot(0, 34, 1.7, 6), (12, 11, 9))
        shade(spot(3, 37, 1.5, 4), (-25, -20, -16))
        # Bare skin. Follow the lower orbit, deepest at the inside corner.
        arc = 32 - 0.051 * (x - 10) ** 2
        shade(spot(11, arc, 7.9, 4.65), (-75, -64, -44))
        shade(spot(7, 30, 3.7, 4.4), (-19, -17, -14))
        shade(spot(11, 25, 7.6, 4.9), (-39, -36, -31))
        shade(spot(12, arc + 4, 7.2, 1.7), (12, 10, 8))
        rgb[(x - 2.3) ** 2 + 4 * (y - 40.8) ** 2 < 1.6] = (127, 87, 81)
        width = (8.6, 8, 8, 5, 9, 8)[mouth]
        gap = (0, 0.8, 2, 2.4, 1.2, 1.4)[mouth]
        lip = 49.4 + 0.012 * x * x
        rgb[(x < width) & (abs(y - lip) < (1.8 + gap) * (1 - (x / width) ** 2))] = (163, 111, 105)
        rgb[(x < width) & (abs(y - lip) < (0.4 + gap) * (1 - (x / width) ** 2))] = (
            (99, 66, 65) if not mouth else (73, 51, 51)
        )
        if mouth in (2, 4, 5):
            rgb[(x < width * 0.73) & (y > lip - gap) & (y < lip - 0.15)] = (195, 172, 151)
        lift = 1.8 if expression == 3 or expression == 4 else 0
        brow = 19.85 - np.where((i < 64) | (expression == 3), lift, 0)
        thickness = 1.15 - 0.047 * (x - 5)
        coverage = np.clip(0.5 + 2 * (thickness - abs(y - brow)), 0, 1)
        coverage *= (x > 5) & (x < 19)
        rgb += coverage[:, :, None] * ((109, 81, 71) - rgb)
        u = (x - 11) / 5.95
        lid = (1, 0.53, 0, 1, 0.85)[expression]
        top = 28.2 - lid * 4.2 + (lid * 4.2 - 1.5) * u * u
        eye = (abs(u) < 1) & (y > top) & (y < 28.2 - 1.5 * u * u)
        rgb[eye] = (210, 193, 179)
        r = (x - 10.4) ** 2 + (y - 26.1) ** 2
        rgb[eye & (r < 6.2)] = (69, 61, 55)
        rgb[eye & (r < 3.3)] = (29, 27, 26)
        rgb[eye & ((i % 64 - np.where(i > 64, 19, 41)) ** 2 + (j - 59) ** 2 < 1.85)] = (224, 211, 193)
        rgb[(abs(u) < 1) & (abs(y - top) < 0.48)] = (101, 78, 71)
        ox, oy = 64 * (cell % 8), 64 * (cell // 8)
        tiles[oy : oy + 64, ox : ox + 64] = tone.reshape(64, 2, 64, 2, 4).mean(axis=(1, 3)).clip(0, 255)
    return c.png_bytes()


def atlas():
    c = can.PixelCanvas(512, 512)
    y, x = np.indices((128, 128))
    grain = ((x * 37 + y * 71 + x * y * 23) % 19 - 9) * 0.5
    for i, (key, col) in enumerate(FINISH.items()):
        pixels = np.broadcast_to(np.array(col, float), (128, 128, 4)).copy()
        rgb = pixels[:, :, :3]
        if key == "check":
            for axis in (x, y):
                q = axis % 16
                rgb *= np.where((q < 6), 0.52, 1.0)[:, :, None]
                rgb[q == 9] *= 0.68
                rgb[q == 13] += (27, 19, 15)
            rgb += (grain + 3 * ((x - y) % 3 == 0))[:, :, None]
        elif key != "skin":
            rgb += grain[:, :, None]
            if key == "denim":
                rgb += ((x + 2 * y) % 4)[:, :, None]
            if key in ("indigo", "light", "blue", "root"):
                rgb += (5 * np.sin(x * 1.21 + y * 0.12) + 6 * np.cos(x * 0.5))[:, :, None]
            if key in ("leather", "lapel"):
                pixels[:, :, 3] += grain * 3
                rgb += np.maximum(0, 5 * np.cos(y * 0.31 + x * 0.03))[:, :, None]
        pixels[:4] = pixels[4]
        pixels[-4:] = pixels[-5]
        pixels[:, :4] = pixels[:, 4:5]
        pixels[:, -4:] = pixels[:, -5:-4]
        np.frombuffer(c.pixels, np.uint8).reshape(512, 512, 4)[
            i // 4 * 128 : i // 4 * 128 + 128, i % 4 * 128 : i % 4 * 128 + 128
        ] = pixels.clip(0, 255)
    return c.png_bytes()


def combine(shapes):
    verts, faces = [], []
    for vs, fs in shapes:
        faces.extend(tuple(i + len(verts) for i in f) for f in fs)
        verts.extend(vs)
    return verts, faces


class Artist(woman.OrdinaryWomanBuilder):
    def head(self):
        can.WomanBuilder.head(self, with_hair=False)
        face = self.parts[can.FACE_NAME].obj
        # Sculpt the cheek and jaw planes inside the existing face boundary.
        # The skin and its painted face still join along the same cranium.
        for vertex in face.data.vertices:
            column = vertex.index % 9
            if column in (0, 8):
                continue
            x, _, z = vertex.co + face.location
            edge = math.sin(math.pi * column / 8) ** 2
            cheek = math.exp(-((abs(x) - .046) / .023)**2 - ((z - 1.573) / .034)**2)
            jaw = math.exp(-(x / .037)**2 - ((z - 1.493) / .028)**2)
            temple = math.exp(-((abs(x) - .066) / .023)**2 - ((z - 1.617) / .027)**2)
            vertex.co.y += edge * (.0045 * temple - .0085 * cheek - .0045 * jaw)
        self.shell("GEO_Scalp", ((1.712, .054, .059, -.014), (1.719, .049, .055, -.014),
                                (1.735, .019, .022, -.014), (woman.HEAD_CROWN, .003, .004, -.014)),
                   "head", "skin", role="body")

    def bob_cap(self):
        # Follow the actual skull cross-sections, including the crown. The
        # uneven lower edge is the hairline, with volume built above it.
        rings, segments = woman.CROWN_RINGS, woman.CROWN_SEGMENTS
        vertices = []
        for row in range(rings):
            t = math.sin(row / (rings - 1) * math.pi * .5)
            for j in range(segments):
                angle = math.tau * j / segments
                front = (1 + math.cos(angle)) * .5
                edge = 1.523 + (1.643 - 1.523) * front**2.4
                edge += .009 * math.sin(angle * 2 + .7) * front + .003 * math.cos(7*angle + .4)
                z = edge + (woman.HEAD_CROWN - edge) * t
                rx, ry, cy = self.scalp_at(min(z, woman.HEAD_CROWN))
                lift = .005 + .007 * math.sin(math.pi * t * .5)
                lock = (.004 * math.sin(angle * 5 + t * 3) + .0015 * math.cos(9*angle-t)) * math.sin(t * math.pi)
                lift += lock
                y = cy - (ry + lift) * math.cos(angle)
                rear = max(0., -math.cos(angle))**1.4
                fall = .097 + .035 * woman.smoothstep((1.675 - z) / .152)
                y += rear * woman.smoothstep((1.71 - z) / .055) * max(0., fall - ry - lift)
                vertices.append(((rx + lift) * math.sin(angle), y, z + .016 * t**3))
        faces = [(row * segments + j, row * segments + (j + 1) % segments,
                  (row + 1) * segments + (j + 1) % segments, (row + 1) * segments + j)
                 for row in range(rings - 1) for j in range(segments)]
        faces.append(tuple(range((rings - 1) * segments, rings * segments)))
        return vertices, faces

    def bob(self):
        cap, faces = self.bob_cap()
        cap = [(x, y, z + 0.029 * max(0, -y / 0.11) ** 3 * max(0, 1 - (z - 1.64) / 0.10)) for x, y, z in cap]
        self.add("Roots", (cap, faces), "head", "hair")
        locks = {key: [] for key in ("indigo", "blue", "light")}
        # Dense overlapping nape, shorter at one ear. A few thin flyaways break the outline.
        for i in range(19):
            a = 1.02 + 4.26 * i / 18
            s, c = math.sin(a), math.cos(a)
            end = 1.454 + 0.022 * s + 0.019 * math.sin(i * 11)
            path = [
                (0.058 * s, -0.012 - 0.06 * c, 1.72),
                (0.096 * s, -0.009 - 0.10 * c, 1.672),
                (0.106 * s, 0.005 - 0.112 * c, 1.599),
                (0.107 * s, 0.014 - 0.114 * c, 1.54),
                (0.084 * s + 0.012 * math.cos(i), 0.008 - 0.103 * c, end),
            ]
            locks[("blue", "indigo", "indigo")[i % 3]].append(
                self.tube_path(path, (0.019, 0.031, 0.034, 0.029, 0.002), 5)
            )
            if i % 2:
                path[-1] = (0.148 * s, 0.012 - 0.144 * c, end + 0.064)
                locks["blue"].append(self.tube_path(path[1:], (0.012, 0.024, 0.013, 0.001), 4))
        for sign in (-1, 1):
            for i in range(5):
                # Off-centre part, broad sweep to one side and tucked opposite temple.
                t = i * 0.013
                path = [
                    (0.027, -0.057 + t, 1.71),
                    (0.018 + sign * 0.036, -0.07 + t, 1.736 - i * 0.003),
                    (sign * 0.069, -0.092 + t, 1.695 + t * 0.42),
                    (sign * (0.089 + t * 0.48), -0.115 + t, 1.608 + t),
                    (sign * (0.085 + t * 0.62), -0.088 + t, 1.49 + t * 1.4 + (0.072 if sign > 0 else 0)),
                ]
                locks[("blue", "indigo", "light", "blue", "indigo")[i]].append(
                    self.tube_path(path, (0.017, 0.022, 0.030, 0.022, 0.001), 5)
                )
        for key, shapes in locks.items():
            obj = self.add(key, combine(shapes), "head", "hair")
            obj.shape_key_add(name="Basis")
            keyframe = obj.shape_key_add(name="Sweep")
            for v in obj.data.vertices:
                x, y, z = v.co + obj.location
                amount = woman.smoothstep((1.64 - z) / 0.16)
                keyframe.data[v.index].co += (
                    Vector((-0.009, 0.045 if x < 0 and y < -0.04 else 0.012, 0.016)) * amount
                )
        hoops = []
        for sign in (-1, 1):
            path = [
                (
                    0.098 * sign,
                    0.016 * math.cos(i * math.pi / 6) - 0.021,
                    1.552 + 0.018 * math.sin(i * math.pi / 6),
                )
                for i in range(13)
            ]
            hoops.append(self.tube_path(path, [0.002] * 13, 5))
        self.add("Hoops", combine(hoops), "head", "buckle")

    def layers(self):
        # Split tails fall outside the seated legs. Follow the torso above the waist.
        rows = [
            (0.78, 0.213, 0.166, 1.65),
            (0.87, 0.22, 0.202, 1.37),
            (0.95, 0.207, 0.199, 0.48),
            (1.035, 0.171, 0.126, 0.22),
            (1.085, 0.154, 0.12, 0.23),
            (1.16, 0.156, 0.121, 0.25),
            (1.21, 0.166, 0.13, 0.25),
            (1.245, 0.174, 0.13, 0.26),
            (1.275, 0.178, 0.129, 0.26),
            (1.295, 0.174, 0.125, 0.26),
            (1.32, 0.168, 0.12, 0.27),
            (1.355, 0.17, 0.114, 0.32),
            (1.39, 0.163, 0.1, 0.4),
            (1.419, 0.15, 0.089, 0.54),
            (1.444, 0.068, 0.061, 0.52),
        ]
        stations = ((1.06, "pelvis"), (1.134, "spine"), (1.26, "chest"))
        for jacket in (False, True):
            verts, faces, edges = [], [], [[], []]
            for z, rx, ry, opening in rows[4 if jacket else 0 :]:
                gap = opening + (0.106 if jacket else 0)
                pad = 0.014 if jacket else 0
                for j in range(25):
                    a = gap + (math.tau - 2 * gap) * j / 24
                    front = max(math.cos(a), 0.0)
                    depth = max(ry, can.cloth_front_depth(z) + 0.016)
                    p = (
                        (rx + pad) * math.sin(a),
                        -(ry + pad) * math.cos(a) - (depth - ry) * front**2 - 0.005,
                        z + pad * 0.45,
                    )
                    k = len(verts)
                    if k >= 25 and j:
                        faces.append((k - 26, k - 25, k, k - 1))
                    if j in (0, 24):
                        edges[j // 24].append(p)
                    verts.append(p)
            obj = self.add("Jacket" if jacket else "Flannel", (verts, faces), "chest", "shirt")
            self.weight_height(obj, stations)
            if jacket:
                zipline = self.add(
                    "Zip",
                    combine(self.tube_path(path, [0.003] * len(path), 6) for path in edges),
                    "chest",
                    "shirt",
                )
                self.weight_height(zipline, stations)
        flaps, snaps = [], []
        for sign in (-1, 1):
            flap = [
                (sign * x, y, z)
                for x, y, z in (
                    (0.06, -0.197, 1.25),
                    (0.127, -0.139, 1.337),
                    (0.098, -0.147, 1.355),
                    (0.14, -0.093, 1.389),
                    (0.057, -0.084, 1.448),
                    (0.053, -0.158, 1.357),
                    (0.056, -0.179, 1.315),
                )
            ]
            faces = [(0, 1, 6), (1, 2, 5, 6), (5, 2, 3, 4)]
            flaps.append((flap, faces if sign > 0 else [f[::-1] for f in faces]))
            snaps.append(base.make_ellipsoid((sign * 0.102, -0.14, 1.361), (0.006, 0.004, 0.006), 8, 4))
        self.add("Lapel", combine(flaps), "chest", "shirt")
        self.add("Snaps", combine(snaps), "chest", "shirt")
        for sign in (-1, 1):
            cap = self.add(
                "Shoulder" + str(sign),
                base.make_ellipsoid((0.149 * sign, 0, 1.391), (0.068, 0.06, 0.052), 12, 7),
                "chest",
                "shirt",
            )
            sleeve = self.parts["CLO_Sleeve." + ("L" if sign > 0 else "R")].obj
            for ring, factor in enumerate((1.22, 1.34, 1.26, 1.16, 1.10, 1.08, 1.06)):
                vs = sleeve.data.vertices[ring * 14 : ring * 14 + 14]
                centre = sum((v.co for v in vs), Vector()) / 14
                for v in vs:
                    v.co = centre + (v.co - centre) * factor
            for poly in cap.data.polygons:
                poly.use_smooth = True
        self.shell(
            "Collar",
            ((1.415, 0.086, 0.069, -0.009), (1.45, 0.078, 0.065, -0.01), (1.467, 0.079, 0.065, -0.01)),
            "chest",
            "shirt",
        )

    def boots(self, side):
        bone = "foot." + side
        x = base.BONE_BY_NAME[bone].head[0]
        for prefix in ("GEO_WorkShoe.", "GEO_ShoeWelt.", "GEO_ShoeHeel."):
            self.remove_part(prefix + side)

        # Constrain the tucked denim below the boot lip, even with a flexed ankle.
        jeans = self.parts[woman.TROUSER_NAMES[0]].obj
        for v in jeans.data.vertices:
            point = jeans.location + v.co
            if point.x * x > 0 and point.z < 0.29:
                t = woman.smoothstep((0.29 - point.z) / 0.075)
                v.co.x -= (point.x - x) * 0.38 * t
                v.co.y -= (point.y - 0.006) * 0.38 * t

        def section(name, *rows):
            self.shell(name + side, rows, bone, "shoe", x=x)

        section(
            "Tread",
            (0.005, 0.064, 0.134, -0.067),
            (0.012, 0.069, 0.139, -0.067),
            (0.037, 0.068, 0.137, -0.067),
        )
        section("Stitch", (0.034, 0.069, 0.139, -0.067), (0.039, 0.069, 0.139, -0.067))
        section(
            "Boot",
            (0.038, 0.068, 0.137, -0.067),
            (0.047, 0.068, 0.137, -0.067),
            (0.075, 0.065, 0.126, -0.06),
            (0.09, 0.059, 0.113, -0.051),
            (0.118, 0.057, 0.085, -0.027),
            (0.158, 0.059, 0.067, -0.009),
            (0.195, 0.061, 0.065, -0.004),
            (0.255, 0.066, 0.068, 0.002),
            (0.259, 0.06, 0.061, 0.002),
        )
        section(
            "Rim", (0.245, 0.068, 0.071, 0.001), (0.257, 0.069, 0.071, 0.002), (0.264, 0.065, 0.069, 0.002)
        )
        lace, eyes, lugs = [], [], []
        prev = 0.0
        for i in range(8):
            y = -0.157 + 0.084 * min(i / 4, 1) ** 0.67 + 0.001 * i
            z = 0.096 + 0.020 * i
            for s in (1, -1):
                p = (x + s * 0.025, y, z)
                eyes.append(base.make_ellipsoid(p, (0.006, 0.005, 0.005), 4, 2))
                if i:
                    lace.append(
                        base.make_frustum_between(p, (x - s * 0.025, prev, z - 0.020), 0.0035, 0.0035, 4)
                    )
            prev = y
        for i in range(9):
            lugs.append(
                can.outward_box(
                    (x, -0.18 + 0.028 * i, 0.006),
                    (0.114 * math.sqrt(1 - ((i - 4) * 0.21) ** 2), 0.017, 0.012),
                )
            )
        for name, shapes in (("Lace", lace), ("Eyelets", eyes), ("Lugs", lugs)):
            self.add(name + side, combine(shapes), bone, "shoe")

        # The shaft, its hardware and lacing flex together above the ankle.
        for prefix in ("Boot", "Rim", "Eyelets", "Lace"):
            obj = self.parts[prefix + side].obj
            self.weight_height(obj, ((0.113, bone), (0.24, "shin." + side)))

    def chart(self, obj):
        if obj.name == can.FACE_NAME:
            return
        key = next(
            (
                v
                for k, v in {
                    "Flannel": "check",
                    "CLO_Cuff": "check",
                    "CLO_Sleeve": "leather",
                    "CLO_Trousers": "denim",
                    "CLO_": "tee",
                    "Shoulder": "leather",
                    "Collar": "lapel",
                    "Jacket": "leather",
                    "Zip": "steel",
                    "Lapel": "lapel",
                    "Snaps": "steel",
                    "Roots": "root",
                    "Hoops": "steel",
                    "Eyelets": "steel",
                    "Stitch": "welt",
                    "Lace": "lace",
                    "Tread": "sole",
                    "Lugs": "sole",
                    "Rim": "lapel",
                    "Boot": "leather",
                    "GEO_": "skin",
                }.items()
                if obj.name.startswith(k)
            ),
            obj.name,
        )
        idx = list(FINISH).index(key)
        mesh = obj.data
        uv = mesh.uv_layers.active or mesh.uv_layers.new(name="UVMap")
        for poly in mesh.polygons:
            if obj.name.startswith("GEO_HandFinger") and min(poly.vertices) >= 12:
                # Black varnish on the backs of the distal phalanges only.
                finger = obj.name[-1]
                grip = self.result.anchors["ANCHOR_HandGripCentre." + finger].matrix_world.translation
                palm = self.result.anchors["ANCHOR_HandGripPalm." + finger].matrix_world.translation - grip
                idx = list(FINISH).index("leather" if poly.normal.dot(palm) < -0.025 else "skin")
            axis = max(range(3), key=lambda a: abs(poly.normal[a]))
            for li in poly.loop_indices:
                x, y, z = mesh.vertices[mesh.loops[li].vertex_index].co + obj.location
                u, v = ((y, z), (x, z), (x, y))[axis]
                if obj.name in ("Flannel", "Jacket"):
                    u = (mesh.loops[li].vertex_index % 25 - 12) * 0.0435
                    v = z - 1.13
                uv.data[li].uv = (
                    (128 * (idx % 4) + 64 + u * 73) / 512,
                    1
                    - (
                        128 * (idx // 4)
                        + 64
                        - (v - (0 if obj.name in ("Flannel", "Jacket") or axis == 2 else 0.9)) * 62
                    )
                    / 512,
                )
                if key == "check":
                    if obj.name.startswith("CLO_Cuff"):
                        u, v = abs(x) - 0.63, z - 1.06
                    uv.data[li].uv = ((128 * (idx % 4) + 64 + u * 110) / 512, 1 - (64 - v * 110) / 512)

    @staticmethod
    def fit(obj):
        # Scale all layers together, preserving contact lengths and the boot opening.
        name = obj.name
        if name.startswith("CLO_Sleeve"):
            for i in range(0, len(obj.data.vertices), 14):
                ring = obj.data.vertices[i : i + 14]
                centre = sum((v.co for v in ring), Vector()) / len(ring)
                for v in ring:
                    v.co = centre + (v.co - centre) * (0.89 if i < 180 else 0.96)
            return
        for v in obj.data.vertices:
            x, y, z = v.co + obj.location
            if name.startswith(("GEO_Head", "GEO_FaceSurface", "GEO_Ear")):
                v.co.x -= x * 0.064 * woman.smoothstep((1.653 - z) / 0.09)
            elif name.startswith(
                (
                    "CLO_Long",
                    "CLO_Trousers",
                    "CLO_Crew",
                    "GEO_Neck",
                    "Jacket",
                    "Shoulder",
                    "Flannel",
                    "Zip",
                    "Collar",
                    "Lapel",
                    "Snaps",
                )
            ):
                waist = math.exp(-(((z - 1.11) / 0.152) ** 2))
                width = 0.862 - 0.07 * waist
                depth = 0.82 - 0.053 * waist
                if z < 0.82 and name.startswith("CLO_Trousers"):
                    axis = math.copysign(0.079, x)
                    width = 0.82
                    v.co.x += (1 - width) * axis * woman.smoothstep((0.81 - z) / 0.43)
                v.co.x -= (1 - width) * x
                v.co.y -= (1 - depth) * y
        obj.data.update()

    def tool_grips(self):
        """Close around the rubber grip or the narrower brush, in the same wrist frame."""
        wrist = Vector(base.BONE_BY_NAME["hand.R"].head)
        forward = (Vector(base.BONE_BY_NAME["hand.R"].tail) - wrist).normalized()
        frame = forward.to_track_quat("Z", "Y")
        normal = frame @ Vector((0, -1, 0))
        across = frame @ Vector((1, 0, 0))
        centre = wrist + forward * 0.070 + normal * 0.036
        for part in ("Palm", "Thumb", "Finger0", "Finger1", "Finger2", "Finger3"):
            obj = self.parts["GEO_Hand" + part + ".R"].obj
            pen = obj.data.shape_keys.key_blocks["GripR"]
            brush = obj.shape_key_add(name="BrushGrip", from_mix=False)
            points = [v.co + obj.location for v in obj.data.vertices]
            for key, radius in ((pen, 0.0215), (brush, 0.012)):
                radius /= 1.60 / 1.754
                if part == "Palm":
                    for v, point in zip(key.data, points):
                        mask = woman.smoothstep(((point - wrist).dot(forward) - 0.018) / 0.037)
                        v.co = point - obj.location + normal * mask * (0.036 - radius - 0.019)
                    continue
                sides = 8 if part == "Thumb" else 6
                rings = [points[i : i + sides] for i in range(0, len(points), sides)]
                joints = [sum(ring, Vector()) / sides for ring in rings]
                if part == "Thumb":
                    # Opposition on the cable side, without bending back at the base.
                    bent = [
                        joints[0] + 0.009 * forward - 0.005 * across,
                        centre + 0.029 * across - (radius + 0.009) * forward - 0.016 * normal,
                        centre + 0.024 * across - (radius + 0.006) * forward,
                        centre + 0.016 * across - (radius + 0.005) * (0.78 * forward - 0.626 * normal),
                    ]
                else:
                    # Preserve segment lengths along the cylindrical surface.
                    angle = -0.10
                    axial = (joints[0] - centre).dot(across)
                    bent = []
                    for i, joint in enumerate(joints):
                        distance = radius + (0.0075, 0.007, 0.0065, 0.005)[i]
                        if i:
                            angle += 2 * math.asin((joint - joints[i - 1]).length / (2 * distance))
                        radial = forward * math.sin(angle) - normal * math.cos(angle)
                        bent.append(centre + across * axial + radial * distance)
                for i, ring in enumerate(rings):
                    lo, hi = max(i - 1, 0), min(i + 1, len(rings) - 1)
                    turn = (joints[hi] - joints[lo]).rotation_difference(bent[hi] - bent[lo])
                    for j, point in enumerate(ring):
                        key.data[i * sides + j].co = bent[i] + turn @ (point - joints[i]) - obj.location

    def build(self):
        base.PALETTE.update({name: can.hex_to_linear_rgba(value) for name, value in woman.COLORS.items()})
        result = can.WomanBuilder.build(self)
        self.hands()
        for name in list(self.parts):
            if name.startswith("CLO_Glove"):
                self.remove_part(name)
            if name.startswith("GEO_Hand"):
                self.parts[name].obj.data.shape_keys.key_blocks[1].name = "Grip" + name[-1]
        self.tool_grips()
        for hidden in ("GEO_Scalp", "CLO_CrewNeckRib"):
            self.remove_part(hidden)
        self.bob()
        self.layers()
        for side in ("L", "R"):
            self.boots(side)
        bpy.context.view_layer.update()
        for part in result.parts:
            obj = part.obj
            self.fit(obj)
            ratio = next(
                (
                    value
                    for prefix, value in (
                        ("CLO_Long", 0.2),
                        ("CLO_Trousers", 0.44),
                        ("Roots", 0.52),
                        ("CLO_Sleeve", 0.70),
                        ("Hoops", 0.55),
                        ("GEO_Ear", 0.5),
                        ("Boot", 0.74),
                        ("Shoulder", 0.68),
                        ("Zip", 0.58),
                    )
                    if obj.name.startswith(prefix)
                ),
                None,
            )
            if ratio:
                bpy.context.view_layer.objects.active = obj
                modifier = obj.modifiers.new("Worn budget", "DECIMATE")
                modifier.ratio = ratio
                obj.modifiers.move(len(obj.modifiers) - 1, 0)
                bpy.ops.object.modifier_apply(modifier=modifier.name)
            self.chart(obj)

            assert all(
                0 <= u <= 1 and 0 <= v <= 1 for u, v in (p.uv for p in obj.data.uv_layers.active.data)
            ), obj.name

        # The seated back panel and the covered denim share the pelvis joint.
        # Check the exported surfaces after simplification, including both hip bulges.
        def rear_surface(name):
            obj = self.parts[name].obj
            points = [obj.location + v.co for v in obj.data.vertices]
            return BVHTree.FromPolygons(points, [p.vertices[:] for p in obj.data.polygons])

        shirt = rear_surface("Flannel")
        denim = rear_surface(woman.TROUSER_NAMES[0])
        gaps = []
        for x in range(-120, 121, 5):
            for z in range(840, 1001, 5):
                ray = ((x / 1000, 0.35, z / 1000), (0, -1, 0))
                inside = denim.ray_cast(*ray)[3]
                if inside is not None:
                    gaps.append(inside - shirt.ray_cast(*ray)[3])
        print("Minimum shirt clearance", min(gaps))
        assert min(gaps) > 0.003
        # One skin for clothing and figure, one for the facial chart.
        bpy.ops.object.select_all(action="DESELECT")
        body = self.parts["Jacket"]
        for part in result.parts:
            part.obj.select_set(part.obj.name != can.FACE_NAME)
        bpy.context.view_layer.objects.active = body.obj
        bpy.ops.object.join()
        body.obj.name = "ArtistBody"
        result.parts[:] = [body, self.parts[can.FACE_NAME]]
        bpy.context.view_layer.update()
        assert {"GripL", "GripR", "BrushGrip", "Sweep"} <= set(body.obj.data.shape_keys.key_blocks.keys())
        points = [body.obj.matrix_world @ v.co for v in body.obj.data.vertices]
        assert abs(max(p.z for p in points) - min(p.z for p in points) - 1.754) < 0.0001
        triangles = sum(len(p.obj.data.loop_triangles) for p in result.parts)
        print("Worn triangles", triangles)
        assert triangles <= 10000
        return result


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--model-dir", type=Path, default=OUT)
    parser.add_argument("--validate-only", action="store_true")
    args = parser.parse_args(sys.argv[sys.argv.index("--") + 1 :])

    def narrow(point):
        x, y, z = point
        if 0.15 < abs(x) < 0.25 and z > 1.35:
            x *= 0.862
        elif 0.39 < abs(x) < 0.45 and z > 1.18:
            x *= 0.97
        elif 0.09 < abs(x) < 0.115 and 0.85 < z < 0.9:
            x *= 0.862
        return x, y, z

    base.SKELETON = tuple(
        replace(b, head=narrow(b.head), tail=narrow(b.tail))
        for b in base.SKELETON
        if not b.name.startswith("Hair")
    )
    base.BONE_BY_NAME = {b.name: b for b in base.SKELETON}
    model = Artist().build()
    target = args.model_dir / "Artist"
    png = atlas()
    can.publish_bytes(args.model_dir / "ArtistFaces.png", faces(), args.validate_only)
    if args.validate_only:
        assert target.with_suffix(".png").read_bytes() == png and target.with_suffix(".fbx").is_file()
    else:
        args.model_dir.mkdir(parents=True, exist_ok=True)
        target.with_suffix(".png").write_bytes(png)
        base.export_fbx(target.with_suffix(".fbx"), model)
