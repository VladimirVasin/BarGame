"""Build Polya's tabby for NewYearSpecial via tools/run-blender.py.

Unity millimetres, Y up, +Z towards the nose. The default is the seated
cat and shared texture. Pass --dance for the standing FBX only.
"""

import argparse
import importlib.util
import sys
from math import cos, sin, tau
from pathlib import Path

import bpy
import numpy as np
from mathutils import Vector

sys.dont_write_bytecode = True
TOOLS = Path(__file__).resolve().parent
sys.path.insert(0, str(TOOLS))
import procedural_wear as mm
from trawler_finishes import png

# Same coordinate conversion and FBX export path as the other holiday props.
spec = importlib.util.spec_from_file_location(
    "base", TOOLS / "build-city-offshore-boats-3d-model.py"
)
base = importlib.util.module_from_spec(spec)
spec.loader.exec_module(base)
OUT = TOOLS.parent / "Assets/Resources/NewYearSet"
WHITE = (1, 1, 1, 1)
COAT, MASK, LEGS, RINGS, CREAM, BUFF, EAR, INK, EYE, LIGHT, NOSE, SEPIA = range(12)


def texture():
    # Broad mackerel stripes and a dark M above the eyes. The offline
    # Material Maker fibre map breaks up the edge of each marking.
    a = np.clip(((np.arange(128) + 0.5) - 8) / 112, 0, 1)
    u, v = np.meshgrid(a, a)
    x = abs(2 * u - 1)
    fibre = mm.sample("fibre", u * 0.46, v * 0.12)
    fibre = fibre - fibre.mean()
    w = v + 0.038 * fibre
    flank = np.cos(tau * (w * 5.6 + 0.42 * x + 0.19 * np.sin(8 * u))) > 0.49
    forehead = (abs(x - 0.10 - 0.065 * np.sin(w * 15)) < 0.052) | (
        abs(x - 0.41 + 0.55 * (w - 0.63)) < 0.064
    )
    cheek = (np.cos(tau * (6 * w - 0.62 * x)) > 0.35) & (x > 0.53)
    patterns = (
        flank,
        np.where(v > 0.64, forehead | (x > 0.67), cheek),
        np.cos(tau * (w * 4 + 0.27 * x)) > 0.54,
        (np.cos(tau * 6 * w) > 0.23) | (v > 0.86),
    )
    colors = [
        (148, 116, 85),
        (170, 135, 94),
        (166, 127, 92),
        (143, 107, 74),
        (233, 210, 176),
        (193, 159, 119),
        (182, 112, 100),
        (37, 27, 25),
        (177, 187, 89),
        (253, 242, 213),
        (132, 74, 65),
        (82, 58, 45),
    ]
    sheet = np.empty((384, 512, 3), dtype=np.uint8)
    for i, col in enumerate(colors):
        y, z = (i // 4) * 128, (i % 4) * 128
        field = np.full((128, 128, 3), col, float)
        if i < 4:
            field[patterns[i]] = (80, 57, 43)
        if i <= EAR:
            field += (15 * fibre + 14 * (v - 0.5))[..., None]
        sheet[y : y + 128, z : z + 128] = np.clip(field, 0, 255)
    return png(sheet)


class Part(base.Geometry):
    def loft(self, rings, tint):
        n = len(rings[0])
        assert all(len(r) == n for r in rings)
        faces = [tuple(range(n)), tuple(range(len(rings) * n - n, len(rings) * n))]
        for j in range(len(rings) - 1):
            for i in range(n):
                k, h = j * n + i, j * n + (i + 1) % n
                faces.append((k, h, h + n, k + n))
        verts = [p for ring in rings for p in ring]
        uv = [
            (
                (tint % 4 + 0.5 + 0.4375 * cos(tau * i / n)) / 4,
                (tint // 4 + 0.0625 + 0.875 * j / (len(rings) - 1)) / 3,
            )
            for j in range(len(rings))
            for i in range(n)
        ]
        self.add(verts, faces, WHITE, uv)

    def form(self, tint, profile, n=12):
        self.loft(
            [
                [
                    (x + rx * cos(tau * i / n), y, z + rz * sin(tau * i / n))
                    for i in range(n)
                ]
                for x, y, z, rx, rz in profile
            ],
            tint,
        )

    def oval(self, tint, centre, radii, n=10):
        x, y, z = centre
        a, b, c = radii
        self.form(
            tint,
            [
                (x, y + b * h, z, a * r, c * r)
                for h, r in (
                    (-0.98, 0.2),
                    (-0.57, 0.83),
                    (0, 1),
                    (0.57, 0.83),
                    (0.98, 0.2),
                )
            ],
            n,
        )

    def arc(self, tint, points, n=8):
        centres = [Vector(p[:3]) for p in points]
        rings = []
        for i, p in enumerate(centres):
            along = (
                centres[min(i + 1, len(points) - 1)] - centres[max(i - 1, 0)]
            ).normalized()
            a = along.cross(Vector((0, 1, 0))).normalized()
            b = along.cross(a)
            rings.append(
                [
                    p + points[i][3] * (cos(tau * k / n) * a + sin(tau * k / n) * b)
                    for k in range(n)
                ]
            )
        self.loft(rings, tint)

    def attach(self, name, root, mat, pivot=(0, 0, 0)):
        origin = Vector(base.source(pivot))
        self.vertices = [(Vector(v) - origin) * 0.001 for v in self.vertices]
        obj = self.object(name, root, mat)
        obj.location = origin * 0.001
        return obj


def body(part=Part):
    p = part()
    p.form(
        COAT,
        [
            (0, 0, 0, 47, 48),
            (0, 14, -2, 68, 66),
            (0, 63, -5, 73, 74),
            (0, 119, 8, 66, 71),
            (0, 177, 26, 60, 62),
            (0, 211, 42, 51, 47),
            (0, 242, 51, 38, 36),
        ],
        16,
    )
    p.form(
        BUFF,
        [
            (0, 95, 69, 5, 6),
            (0, 162, 74, 37, 19),
            (0, 203, 70, 43, 26),
            (0, 229, 68, 27, 18),
        ],
    )
    for s in (-1, 1):
        p.oval(COAT, (s * 50, 59, -2), (34, 58, 57))
        p.form(
            LEGS,
            [
                (s * 25, 10, 94, 13, 14),
                (s * 26, 54, 82, 16, 17),
                (s * 31, 99, 66, 17, 20),
                (s * 38, 143, 54, 22, 26),
                (s * 33, 181, 50, 18, 23),
            ],
        )
        p.form(
            BUFF,
            [
                (s * 27, 0, 103, 16, 21),
                (s * 27, 8, 103, 20, 26),
                (s * 27, 18, 101, 19, 24),
                (s * 27, 30, 93, 14, 15),
            ],
        )
    return p


def head():
    p = Part()
    p.form(
        MASK,
        [
            (0, 203, 71, 21, 28),
            (0, 218, 66, 50, 45),
            (0, 245, 66, 68, 53),
            (0, 267, 66, 64, 52),
            (0, 286, 66, 55, 45),
            (0, 301, 66, 36, 34),
            (0, 307, 66, 10, 12),
        ],
        20,
    )
    p.oval(CREAM, (0, 222, 112), (21, 13, 13))
    for s in (-1, 1):
        p.form(
            SEPIA,
            [
                (s * 41, 274, 55, 27, 25),
                (s * 46, 298, 55, 20, 19),
                (s * 57, 338, 53, 4, 5),
                (s * 57, 342, 53, 2, 2),
            ],
            8,
        )
        p.form(
            EAR,
            [
                (s * 41, 289, 75, 16, 6),
                (s * 47, 304, 71, 11, 5),
                (s * 56, 333, 61, 2, 2),
            ],
            8,
        )
        # Layered eye rims, green-gold irises, pupils and reflected pin lights.
        p.oval(INK, (s * 26, 258, 112), (15, 11, 6))
        p.oval(EYE, (s * 26, 257, 114), (12, 9, 6))
        p.oval(INK, (s * 25, 257, 118), (5, 9, 3), 8)
        p.oval(LIGHT, (s * 25 - 2, 261, 121), (2.4, 2.4, 1.4), 6)
        p.oval(CREAM, (s * 13, 235, 115), (18, 13, 15))
        for i in range(3):
            p.arc(
                CREAM,
                [
                    (s * 23, 235 + i * 3, 125, 0.85),
                    (s * 49, 232 + i * 6, 128, 0.62),
                    (s * (74 + i * 4), 220 + i * 11, 120, 0.24),
                ],
                4,
            )
    p.form(NOSE, [(0, 233, 129, 2, 2), (0, 242, 127, 10, 6), (0, 244, 126, 8, 4)], 8)
    return p


def dancing_cat(part=Part, face=head):
    # Keep independent mesh pivots in bind space. The film assembles the
    # parent chains after FBX unit and axis conversion, before the first frame.
    base.reset()
    root = base.empty("DanceCat")
    mat = bpy.data.materials.new("Tabby")
    body = part()
    body.form(
        COAT,
        [
            (0, 139, -9, 26, 29),
            (0, 151, -8, 50, 47),
            (0, 181, -6, 68, 60),
            (0, 224, 0, 71, 65),
            (0, 259, 2, 65, 59),
            (0, 312, 4, 58, 53),
            (0, 348, 6, 65, 56),
            (0, 372, 10, 56, 48),
            (0, 408, 21, 38, 37),
            (0, 431, 25, 30, 30),
        ],
        16,
    )
    body.form(
        BUFF,
        [
            (0, 180, 50, 12, 7),
            (0, 225, 53, 38, 18),
            (0, 309, 48, 34, 15),
            (0, 352, 46, 46, 24),
            (0, 390, 44, 31, 18),
            (0, 413, 43, 21, 14),
        ],
    )
    body.attach("Body", root, mat, (0, 178, -4))
    # Reuse the exact facial features and relative neck pivot.
    neck = face().attach("Head", root, mat, (0, 215, 52))
    neck.location = base.source((0, 0.408, 0.022))
    tail = part()
    tail.arc(
        RINGS,
        [
            (0, 176, -42, 17),
            (21, 153, -72, 17),
            (61, 130, -89, 16),
            (96, 125, -98, 16),
            (129, 141, -104, 16),
            (150, 170, -109, 15),
            (157, 215, -112, 14),
            (149, 252, -111, 13),
            (131, 270, -105, 12),
            (111, 272, -99, 12),
            (101, 267, -94, 9),
            (98, 263, -93, 4),
        ],
        10,
    )
    tail.attach("Tail", root, mat, (0, 176, -42))
    for side, s in (("L", -1), ("R", 1)):
        # Planted paws, deep hocks and rounded, overlapping haunches.
        thigh = part()
        thigh.form(
            COAT,
            [
                (s * 53, 79, 27, 10, 10),
                (s * 53, 90, 27, 25, 28),
                (s * 51, 129, 13, 36, 38),
                (s * 45, 169, -4, 39, 42),
                (s * 42, 201, -6, 32, 32),
                (s * 42, 216, -5, 12, 14),
            ],
        )
        thigh.attach("Thigh" + side, root, mat, (s * 42, 178, -4))
        shin = part()
        shin.form(
            LEGS,
            [
                (s * 56, 13, -8, 13, 12),
                (s * 56, 31, -13, 17, 18),
                (s * 55, 50, -9, 20, 21),
                (s * 53, 93, 23, 24, 25),
                (s * 53, 110, 27, 19, 20),
                (s * 53, 119, 28, 10, 10),
            ],
        )
        shin.attach("Shin" + side, root, mat, (s * 53, 99, 27))
        foot = part()
        foot.form(
            BUFF,
            [
                (s * 56, 0, 12, 22, 33),
                (s * 56, 6, 13, 26, 38),
                (s * 56, 16, 13, 28, 40),
                (s * 56, 28, 6, 23, 31),
                (s * 56, 37, -9, 16, 18),
            ],
        )
        for toe in (-1, 0, 1):
            foot.oval(
                CREAM, (s * 56 + toe * 14, 12, 46 - abs(toe) * 4), (10, 11, 14), 8
            )
        foot.attach("Foot" + side, root, mat, (s * 56, 22, -9))
        shoulder = part()
        shoulder.form(
            COAT,
            [
                (s * 79, 249, 49, 11, 11),
                (s * 78, 264, 48, 22, 23),
                (s * 69, 312, 24, 26, 26),
                (s * 58, 344, 11, 28, 30),
                (s * 55, 363, 10, 21, 22),
                (s * 54, 368, 9, 12, 14),
            ],
        )
        shoulder.attach("Shoulder" + side, root, mat, (s * 58, 344, 11))
        arm = part()
        arm.form(
            LEGS,
            [
                (s * 78, 249, 48, 11, 10),
                (s * 78, 268, 55, 21, 22),
                (s * 78, 305, 76, 19, 21),
                (s * 78, 350, 103, 16, 17),
                (s * 78, 367, 109, 13, 14),
            ],
        )
        arm.attach("Elbow" + side, root, mat, (s * 78, 264, 48))
        paw = part()
        paw.oval(BUFF, (s * 78, 370, 116), (22, 26, 20))
        for toe in (-1, 0, 1):
            paw.oval(
                CREAM, (s * 78 + toe * 12, 386 - abs(toe) * 4, 121), (9, 13, 11), 8
            )
        paw.attach("Paw" + side, root, mat, (s * 78, 358, 105))
    return root


def seated_cat(part=Part, face=head):
    base.reset()
    root = base.empty("LapCat")
    mat = bpy.data.materials.new("Tabby")
    body(part).attach("Body", root, mat)
    face().attach("Head", root, mat, (0, 215, 52))
    tail = part()
    tail.arc(
        RINGS,
        [
            (47, 56, -43, 14),
            (72, 37, -34, 16),
            (80, 22, 2, 16),
            (79, 17, 48, 16),
            (70, 16, 101, 15),
            (50, 15, 132, 14),
            (24, 14, 143, 13),
            (-6, 14, 145, 13),
            (-34, 16, 142, 12),
            (-53, 22, 134, 11),
            (-62, 25, 121, 8),
            (-62, 26, 115, 4),
        ],
        10,
    )
    tail.attach("Tail", root, mat, (47, 56, -43))
    return root


def validate(root, dance):
    bpy.context.view_layer.update()
    verts = []
    triangles = 0
    for obj in root.children:
        assert not obj.data.validate()
        verts.extend(base.source(obj.matrix_world @ v.co) for v in obj.data.vertices)
        triangles += sum(len(f.vertices) - 2 for f in obj.data.polygons)
    lo, hi = np.min(verts, axis=0), np.max(verts, axis=0)
    assert abs(lo[1]) < 1e-5
    if dance:
        assert 0 < triangles < 5000 and 0.50 < hi[1] < 0.57
        assert len(root.children) == 15

        def pivot(name, side):
            return bpy.data.objects[name + side].location

        for side in ("L", "R"):
            # At full sway the ankles must remain within reach of both hips.
            a, b, c = pivot("Thigh", side), pivot("Shin", side), pivot("Foot", side)
            assert (a - c).length + 0.008 < (a - b).length + (b - c).length
            assert (
                pivot("Paw", side).y
                > pivot("Elbow", side).y
                > pivot("Shoulder", side).y
            )
    else:
        assert 0 < triangles < 4000 and 0.32 < hi[1] < 0.36
        assert hi[0] - lo[0] < 0.19 and hi[2] - lo[2] < 0.24
    print(root.name, triangles, lo, hi)


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--model-dir", type=Path, default=OUT)
    parser.add_argument("--validate-only", action="store_true")
    parser.add_argument("--dance", action="store_true")
    args = parser.parse_args(sys.argv[sys.argv.index("--") + 1 :])
    root = dancing_cat() if args.dance else seated_cat()
    validate(root, args.dance)
    atlas = texture()
    if args.dance or args.validate_only:
        assert (OUT / "LapCat.png").read_bytes() == atlas
    else:
        (args.model_dir / "LapCat.png").write_bytes(atlas)
    if not args.validate_only:
        base.export(root, args.model_dir / (root.name + ".fbx"))


if __name__ == "__main__":
    main()
