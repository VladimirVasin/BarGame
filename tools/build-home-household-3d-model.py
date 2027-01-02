"""Calendar dressing in room metres. Bake indivisible poses into interval/room/finish batches."""

import argparse
import importlib.util
import itertools
import json
import sys
from math import cos, sin, tau
from pathlib import Path

sys.dont_write_bytecode = True
ROOT = Path(__file__).resolve().parents[1]
spec = importlib.util.spec_from_file_location("view", ROOT / "tools/build-home-viewing-3d-model.py")
view = importlib.util.module_from_spec(spec)
spec.loader.exec_module(view)
film, port = view.film, view.port


class Household(view.flat.theater.House):
    def __init__(self):
        super().__init__("Household")
        self.tracks = {}
        self.pose("Room", "base")

    def pose(self, zone, item, first=1, last=7):
        assert 1 <= first <= last <= 7
        self.prefix = f"D{first}{last}{zone}_"
        if item != "base":
            spans = self.tracks.setdefault(item, [])
            assert not spans or spans[-1][1] < first, item
            spans.append((first, last, zone))

    def batch(self):
        # Batch active pieces of each finish by room.
        # Coalesce adjacent days with identical inputs. Keep heavy permanent
        # geometry separate so it is never repeated for a few crumbs.
        original, self.groups = self.groups, {}
        for suffix in sorted({name[3:] for name in original}):
            parts = {name: g for name, g in original.items() if name[3:] == suffix}
            fixed = "D17" + suffix
            if fixed in parts and len(parts) > 1 and len(parts[fixed].faces) > 100:
                self.groups[fixed] = parts.pop(fixed)
            start = 1
            previous = ()
            for day in range(1, 9):
                active = tuple(name for name in parts if int(name[1]) <= day <= int(name[2]))
                if active == previous:
                    continue
                if previous:
                    dest = port.Geometry()
                    self.groups[f"D{start}{day - 1}{suffix}"] = dest
                    for name in previous:
                        src = parts[name]
                        offset = len(dest.vertices)
                        dest.vertices.extend(src.vertices)
                        dest.faces.extend(tuple(index + offset for index in poly) for poly in src.faces)
                        dest.colors.extend(src.colors)
                        dest.uvs.extend(src.uvs)
                        dest.face_roles.extend(src.face_roles)
                previous, start = active, day

    def group(self, key):
        geometry = super().group(self.prefix + key)
        geometry.role = "Timber"
        return geometry

    def turn(self, k, x, y, z, profile, n=10):
        film.lathe(self, k, (x, y, z), profile, n)

    def arc(self, k, points, r):
        for start, end in itertools.pairwise(points):
            self.rod(k, start, end, r, 6)

    def fold(self, k, points, axis=0):
        # Offset along the local normal even when fabric turns over a rail.
        rings = []
        for i, (x, y, z, w, d) in enumerate(points):
            prev = points[max(0, i - 1)]
            nxt = points[min(i + 1, len(points) - 1)]
            dy = nxt[1] - prev[1]
            du = nxt[2 - axis] - prev[2 - axis]
            r = d / (dy * dy + du * du) ** 0.5
            ring = []
            for across, depth in ((-0.5, 0), (-0.48, 1), (0.47, 1), (0.5, 0)):
                u, v = across * w, depth * r * dy
                ring.append((x + (u if axis == 0 else v), y - depth * r * du, z + (v if axis == 0 else u)))
            rings.append(ring)
        film.sweep(self, k, rings)

    def rag(self, k, x, y, z, w, d, h):
        film.sweep(
            self,
            k,
            [
                [
                    (x + w * u, y + rise + (h * lift if top else 0), z + d * v)
                    for u, rise, top in (
                        (-0.49, 0, 0),
                        (-0.5, 0.006, 1),
                        (-0.22, 0.013, 1),
                        (0.09, 0.003, 1),
                        (0.32, 0.011, 1),
                        (0.48, 0.005, 1),
                        (0.5, 0, 0),
                    )
                ]
                for v, lift in ((-0.44, 0.04), (-0.32, 0.57), (-0.17, 0.39), (0.07, 1), (0.29, 0.32), (0.47, 0.02))
            ],
        )

    def spot(self, k, x, y, z, w, d, seed=0):
        edge = [(0.46 + 0.06 * sin(i * 7.8 + seed), tau * i / 11) for i in range(11)]
        film.sweep(
            self, k, [[(x + r * w * cos(t), y + dy, z + r * d * sin(t)) for r, t in edge] for dy in (0, 0.001)]
        )

    def bag(self, x, y, z, r):
        film.sweep(
            self,
            "Bin",
            [
                [
                    (x + r * (s * cos(t) + 0.07 * sin(j * 3 + t * 4)), y + r * h, z + r * s * sin(t))
                    for t in (tau * i / 9 for i in range(9))
                ]
                for j, (h, s) in enumerate(
                    (
                        (0, 0.72),
                        (0.36, 0.97),
                        (1.28, 0.91),
                        (1.74, 0.53),
                        (1.95, 0.1),
                        (2, 0.22),
                        (2.11, 0.13),
                        (2.37, 0.37),
                    )
                )
            ],
        )
        self.arc(
            "Bin",
            [(x + r * u, y + r * h, z) for u, h in ((-0.19, 2), (-0.34, 2.43), (-0.08, 2.52), (0.14, 2.08))],
            r * 0.055,
        )

    def jar(self, x, y, z, r, h, key="Glass", lid="Iron"):
        self.turn(key, x, y, z, [(0, r * 0.85), (0.009, r), (0.81 * h, r), (0.91 * h, r * 0.79), (h, r * 0.79)])
        self.turn(lid, x, y + h, z, [(0, r * 0.88), (0.016, r * 0.88)])
        self.turn("Paper", x, y + 0.22 * h, z, [(0, r + 0.001), (0.39 * h, r + 0.001)])

    def shoe(self, x, y, z, t, boot=False):
        def pt(u, v, h):
            return (x + u * cos(t) - v * sin(t), y + h, z + u * sin(t) + v * cos(t))

        edge = [
            (-0.049, -0.145),
            (0.049, -0.145),
            (0.061, 0.081),
            (0.038, 0.144),
            (-0.025, 0.146),
            (-0.066, 0.096),
        ]
        if not boot:
            sign = -1 if "LeftSlipper" in self.prefix else 1
            edge = [(u * sign * 1.12, v * 1.08) for u, v in edge[::sign]]
        film.sweep(self, "Shadow", [[pt(u, v, h) for u, v in edge] for h in (0, 0.023 if boot else 0.012)])
        film.sweep(
            self,
            "Oak" if boot else "Teal",
            [
                [pt(u * s, v * s + offset, h) for u, v in edge]
                for h, s, offset in (
                    [
                        (0.021, 1, 0),
                        (0.066, 0.98, 0),
                        (0.116, 0.61, -0.05),
                        (0.208, 0.49, -0.064),
                        (0.209, 0.41, -0.064),
                        (0.15, 0.38, -0.064),
                    ]
                    if boot
                    else [(0.011, 0.99, 0), (0.019, 0.95, 0), (0.021, 0.84, 0)]
                )
            ],
        )
        if not boot:
            # Sweep the fabric cross-section over the instep. Capping a
            # longitudinal extrusion would seal the opening in front of the toes.
            rings = []
            for u, height in (
                (-.065, 0), (-.062, .43), (-.049, .79), (-.027, .96), (0, 1),
                (.027, .96), (.049, .79), (.062, .43), (.065, 0),
            ):
                rings.append([
                    pt(u, v, .017 + (.109 - .34 * v) * height + edge)
                    for v, edge in ((.006, .002), (.009, 0), (.084, 0), (.087, .002),
                                    (.084, .006), (.009, .006))
                ])
            film.sweep(self, "Linen", rings)
        else:
            for v in (0.023, 0.052, 0.08):
                self.rod("Linen", pt(-0.032, v, 0.12 - 0.47 * v), pt(0.032, v, 0.12 - 0.47 * v), 0.004, 5)

    def book(self, x, y, z, k, w=0.16, d=0.23):
        self.box("Paper", x, y + 0.018, z, w, 0.03, d, 0.003)
        for h in (0.002, 0.035):
            self.box(k, x, y + h, z, w + 0.012, 0.004, d + 0.009, 0.0007)
        self.box(k, x - w * 0.5 - 0.004, y + 0.018, z, 0.008, 0.034, d + 0.008, 0.002)


def bedroom(a):
    b = a.box
    a.pose("Room", "base")
    # West wall above the upholstered back. Shelf is screwed into the wall.
    b("Oak", -7.929, 1.943, -0.13, 0.303, 0.045, 1.95, 0.006)
    for z in (-0.91, 0.62):
        b("Brass", -8.063, 1.841, z, 0.03, 0.188, 0.033, 0.005)
        a.rod("Brass", (-8.055, 1.762, z), (-7.825, 1.924, z), 0.012)
    for i in range(18):
        z = -1.01 + i * 0.047
        h = 0.21 + 0.045 * sin(2.7 * i)
        b(("Teal", "Braid", "Oak", "Linen")[i % 4], -7.95, 1.966 + h / 2, z, 0.199, h, 0.045, 0.004)
        b("Paper", -7.849, 2.01, z, 0.003, 0.01, 0.042, 0.0005)
    # Lamp on a wall-mounted bracket behind the clock, a braided cord to the outlet.
    b("Oak", -7.939, 1.111, -1.874, 0.28, 0.036, 0.352, 0.005)
    a.turn("Brass", -7.95, 1.129, -1.87, [(0, 0.092), (0.027, 0.094), (0.05, 0.026), (0.23, 0.017)])
    # Isolate the shade from the other ochre fabrics for its powered finish.
    a.pose("BedsideLamp", "base")
    a.turn("Ochre", -7.95, 1.356, -1.87, [(0, 0.129), (0.016, 0.128), (0.178, 0.075), (0.19, 0.074)])
    a.pose("Room", "base")
    a.arc(
        "Shadow",
        [(-7.99, 1.13, -1.99), (-8.051, 0.93, -2.138), (-8.03, 0.453, -2.186), (-8.054, 0.39, -2.325)],
        0.006,
    )
    b("Paper", -8.06, 0.391, -2.326, 0.036, 0.125, 0.114, 0.009)
    for j in range(11):
        z = -3.47 + j * 0.615
        b("Linen", -8.078, 1.511, z, 0.003, 2.65, 0.006, 0.0005)
    for i in range(5):
        b("Veneer", -8.06, 1.639, -2.81 + i * 0.139, 0.011, 0.016, 0.016, 0.003)
    for i in range(4):
        a.book(-7.938, 1.966 + i * 0.037, 0.691, ("Braid", "Teal")[i % 2], 0.19, 0.22)
    for i in range(7):
        for start, end, x, y, z in (
            (1, 3, -7.939, 1.966, 0.03 + i * 0.063),
            (4, 5, -7.939, 1.966, 0.03 + i * 0.063) if i < 3 else (4, 5, -7.58, (i - 3) * 0.037, 1.32),
            (6, 7, -7.861, (i % 3) * 0.037, 1.369 + (i // 3) * 0.27),
        ):
            a.pose("Room", f"Book{i}", start, end)
            k = ("Braid", "Teal", "Linen")[i % 3]
            if y > 1:
                b(k, x, y + 0.122, z, 0.181, 0.244, 0.057, 0.004)
                b("Paper", x + 0.091, y + 0.055, z, 0.003, 0.022, 0.049, 0.0006)
            else:
                a.book(x, y, z, k)
    # Soft furnishings above the contact surface withdraw with the bed action.
    for start, last, z, w, d, h in (
        (1, 1, 0.177, 0.85, 1.41, 0.025),
        (2, 2, 0.367, 0.803, 0.95, 0.115),
        (3, 4, 0.507, 0.72, 0.63, 0.167),
    ):
        a.pose("Bed", "Coverlet", start, last)
        a.rag("Teal", -7.42, 0.558, z, w, d, h)
        a.fold(
            "Linen",
            [
                (-7.41, 0.578 + h * f, z + d * v, w * 0.92, 0.008)
                for v, f in ((-0.34, 0.57), (-0.295, 0.54), (-0.27, 0.5))
            ],
        )
    # Each slipper has its own movable root at the sole centre, toe towards +Z.
    for side in ("RightSlipper", "LeftSlipper"):
        a.pose(side, side)
        a.shoe(0, 0, 0, 0)
    # A woven runner, with nested lozenges and a corner lifted by foot traffic.
    for start, last, x, z, lift in (
        (1, 2, -4.984, -0.192, 0),
        (3, 4, -4.97, -0.14, 0.041),
        (5, 7, -4.898, -0.213, 0.126),
    ):
        a.pose("Room", "Runner", start, last)

        def height(u, v, lift=lift):
            return 0.011 + lift * max(0, (u + v - 1.4) / 0.47)

        film.sweep(
            a,
            "Kilim",
            [
                [
                    (x + u, height(u, v) - dy, z + v)
                    for u, dy in ((-0.685, 0.011), (-0.685, 0), (0.231, 0), (0.561, 0), (0.685, 0), (0.685, 0.011))
                ]
                for v in (-1.18, 0.708, 0.969, 1.18)
            ],
        )
        for s in (-1, 1):
            for k, r, offset in (("Ochre", 0.012, 0.602), ("Linen", 0.006, 0.556)):
                a.arc(
                    k,
                    [(x + s * offset, 0.002 + height(s * offset, v), z + v) for v in (-1.144, 0.73, 0.96, 1.144)],
                    r,
                )
            for j in range(17):
                u = (j - 8) * 0.073
                a.rod(
                    "Linen",
                    (x + u, height(u, s * 1.18) - 0.005, z + s * 1.18),
                    (x + u + 0.012 * sin(j), 0.004, z + s * (1.226 + 0.022 * sin(j))),
                    0.004,
                    5,
                )
        for j in (-1, 0, 1):
            for k, r in (("Ochre", 0.31), ("Teal", 0.19), ("Linen", 0.071)):
                a.arc(
                    k,
                    [
                        (x + r * cos(t), 0.014, z + j * 0.714 + r * sin(t))
                        for t in (0, tau / 4, tau / 2, 0.75 * tau, tau)
                    ],
                    0.011,
                )
    for i in range(3):
        a.pose("Room", f"BedsideJournal{i}", 1, 4 - i)
        a.book(-7.66, 0.037 * i, -2.365, "Braid", 0.24, 0.317)
        a.pose("Room", f"BedsideJournal{i}", 5 - i, 7)
        a.book(-6.82 + 0.27 * i, 0, -1.622 - 0.202 * i, "Teal", 0.24, 0.317)
    for i in range(8):
        a.pose("Room", f"BedsideDebris{i}", 4 + i // 2, 7)
        x, z = -7.027 + 0.123 * (i % 3), -2.012 - 0.183 * (i // 3)
        a.turn("Amber", x, 0, z, [(0, 0.04), (0.182, 0.045), (0.226, 0.018), (0.274, 0.014), (0.278, 0.02)])
        a.turn("Paper", x, 0.059, z, [(0, 0.046), (0.078, 0.046)])
    a.pose("Room", "RunnerStains", 5)
    for j in range(6):
        a.spot("Leak", -4.73 + 0.212 * cos(j * 2), 0.015, -0.726 + 0.101 * j, 0.079 + 0.135 * (j % 2), 0.189, j)
    a.pose("Room", "Papers", 6)
    a.rag("Paper", -6.376, 0, -1.523, 0.346, 0.324, 0.064)
    a.rag("Linen", -6.379, 0, -2.574, 0.586, 0.423, 0.19)


def sitting(a):
    b = a.box
    a.pose("Corner", "base")
    for s in (-1, 1):
        z = -2.35 + s * 0.9
        a.rod("Oak", (4.61, 2.733, z), (4.88, 2.733, z), 0.016)
        a.rod("Brass", (4.61, 2.733, z + s * 0.05), (4.61, 2.733, z + s * 0.091), 0.033)
    # Thin inner lace, behind the sill. Retain the strip of sky at centre.
    for i in range(8):
        z = -3.07 + i * 0.177
        a.rod("Iron", (4.844, 2.633, z), (4.844, 2.575, z), 0.005)
        a.fold(
            "Curtain",
            [(4.841, y, z + 0.016 * sin(i), 0.122, 0.012) for y in (2.586, 2.521, 2.455 + 0.028 * sin(i))],
            1,
        )
    for first, last, spread, drop in (
        (1, 2, 0.373, 0),
        (3, 3, 0.508, 0),
        (4, 5, 0.617, 0.24),
        (6, 6, 0.808, 0.34),
        (7, 7, 0.859, 0.752),
    ):
        a.pose("Corner", "Drapes", first, last)
        for s in (-1, 1):
            edge = -2.35 + s * 0.864
            for i in range(8):
                t = i / 7
                dz = spread / 7
                z = edge - s * t * spread
                fall = drop * max(0, (t - 0.42) / 0.58) ** 1.6 if s == 1 else 0
                tilt = 0.062 * t if first == 7 and s == 1 else 0
                if fall == 0:
                    a.rod("Brass", (4.61, 2.734 - tilt, z), (4.61, 2.661 - tilt, z), 0.009, 6)
                film.sweep(
                    a,
                    "Curtain" if i != 0 else "Teal",
                    [
                        [
                            (4.61 + dx + u, y - tilt, z + v * dz + s * shift)
                            for u, v in (
                                (-0.045, -0.57),
                                (0.018, -0.19),
                                (0.019, 0.21),
                                (-0.045, 0.56),
                                (-0.051, 0.56),
                                (-0.05, -0.57),
                            )
                        ]
                        for y, dx, shift in (
                            (2.672 - fall, 0, 0),
                            (2.59 - fall, -0.013, 0),
                            (1.685 - fall * 0.55, -0.04, 0.109 * t),
                            (1.337 - fall * 0.6, -0.067, 0.082 * t),
                            (0.876 + 0.036 * cos(i) - fall * 0.81, -0.025, 0.047 * t),
                        )
                    ],
                )
    for first, last, end in ((1, 6, 2.733), (7, 7, 2.665)):
        a.pose("Corner", "CurtainRod", first, last)
        a.rod("Oak", (4.61, 2.733, -3.31), (4.61, end, -1.39), 0.021)
        if first == 7:
            a.rod("Brass", (4.61, end, -1.45), (4.61, 2.734, -1.45), 0.008)
    for first, last, h, k in ((1, 2, 0.44, "Leaf"), (3, 4, 0.307, "Moss"), (5, 5, 0.19, "Ochre")):
        a.pose("Corner", "Geranium", first, last)
        x, z = 4.741, -2.393
        a.turn(
            "Terra",
            x,
            1.53,
            z,
            [(0, 0.064), (0.156, 0.095), (0.163, 0.106), (0.192, 0.106), (0.192, 0.094), (0.16, 0.088)],
        )
        a.turn("Leak", x, 1.681, z, [(0, 0.092), (0.017, 0.092)])
        for j in range(9):
            t = j * 2.4
            y = 1.7 + h * (0.44 + 0.063 * j)
            u, v = 0.056 * cos(t), 0.107 * sin(t)
            a.rod("Moss", (x, 1.691, z), (x + u, y, z + v), 0.005, 5)
            film.sweep(
                a,
                k,
                [
                    [
                        (x + u * l + q * w * sin(t), y + r + dy, z + v * l - q * w * cos(t))
                        for q, dy in ((-1, 0), (0, 0.015), (1, 0), (0, 0.006))
                    ]
                    for l, w, r in ((0.92, 0.009, -0.017), (1.29, 0.061, 0.016), (1.74, 0.026, h * 0.42 - 0.122))
                ],
            )
    a.pose("Corner", "Geranium", 6)
    a.rod("Terra", (4.715, 1.614, -2.49), (4.715, 1.625, -2.302), 0.073, 12, 0.096)
    a.rod("Leak", (4.715, 1.625, -2.303), (4.715, 1.625, -2.297), 0.083)
    for j in range(6):
        a.rod(
            "Ochre",
            (4.71, 1.621, -2.3),
            (4.68 + 0.045 * sin(j), 1.54 + 0.007 * j, -2.06 + 0.07 * cos(j)),
            0.004,
            5,
        )
        a.spot("Leak", 4.71 + 0.036 * sin(j), 1.531, -2.229 + 0.027 * j, 0.069, 0.068, j)
    a.pose("Corner", "Soil", 7)
    for j in range(11):
        a.spot("Leak", 4.61 + 0.09 * cos(j), 0.001, -2.544 + 0.042 * j, 0.075, 0.092, j)
    for start, last, x, y, z in (
        (1, 2, 4.358, 0.602, -1.89),
        (3, 4, 3.798, 0.632, -1.919),
        (5, 6, 3.859, 0, -2.269),
        (7, 7, 3.424, 0, -3.069),
    ):
        a.pose("Corner", "Remote", start, last)
        b("Graphite", x, y + 0.014, z, 0.061, 0.028, 0.19, 0.006)
        for j in range(12):
            b(
                "Iron" if j else "Terra",
                x + 0.016 * (j % 3 - 1),
                y + 0.029,
                z + 0.065 - 0.022 * (j // 3),
                0.011,
                0.004,
                0.013,
                0,
            )
    for start, last, x, y, z in ((1, 4, 3.556, 1.307, -3.501), (5, 6, 3.514, 0, -2.868), (7, 7, 3.531, 0, -3.184)):
        a.pose("Corner", "Doily", start, last)
        a.rag("Curtain", x, y, z, 0.595, 0.393, 0.002 if start == 1 else 0.074)
        for i in range(11):
            a.rod(
                "Curtain",
                (x + 0.045 * (i - 5), y + 0.005, z + 0.18),
                (x + 0.045 * (i - 5), y + 0.005, z + 0.233),
                0.005,
                5,
            )
    for j in range(3):
        for start, last, x, y, z in (
            (1, 2 + j, 3.533, 0.327 + j * 0.028, -3.393),
            (3 + j, 7, 3.128 + j * 0.213, 0, -2.664 - j * 0.118),
        ):
            a.pose("Corner", f"VHS{j}", start, last)
            b("Graphite", x, y + 0.014, z, 0.187, 0.028, 0.106, 0.004)
            for s in (-1, 1):
                a.turn("Paper", x + s * 0.05, y + 0.028, z, [(0, 0.021), (0.001, 0.021)])
                a.turn("Graphite", x + s * 0.05, y + 0.029, z, [(0, 0.009), (0.002, 0.009)])
            b("Paper", x, y + 0.015, z + 0.053, 0.142, 0.017, 0.002, 0)
    for start, last, x, y, z in (
        (1, 2, 4.038, 0.6, -3.251),
        (3, 5, 4.287, 0.602, -1.979),
        (6, 7, 3.962, 0, -2.613),
    ):
        a.pose("Corner", "TeaGlass", start, last)
        a.turn("Glass", x, y, z, [(0, 0.034), (0.126, 0.045), (0.126, 0.039), (0.02, 0.03)], 14)
        a.turn("Brass", x, y, z, [(0, 0.048), (0.008, 0.047), (0.015, 0.04), (0.07, 0.044)])
        a.arc(
            "Brass",
            [
                (x + 0.04, y + 0.069, z),
                (x + 0.068, y + 0.08, z),
                (x + 0.063, y + 0.022, z),
                (x + 0.039, y + 0.021, z),
            ],
            0.006,
        )
    a.pose("Corner", "ChairThrow", 1, 3)
    a.fold(
        "Teal",
        [
            (3.4, y, z, w, 0.014)
            for y, z, w in (
                (0.814, -1.397, 0.45),
                (1.021, -1.411, 0.5),
                (1.061, -1.47, 0.52),
                (1.066, -1.552, 0.52),
                (0.99, -1.63, 0.496),
                (0.762, -1.65, 0.485),
            )
        ],
    )
    a.pose("Corner", "ChairThrow", 4)
    a.rag("Teal", 3.451, 0, -1.271, 0.722, 0.31, 0.098)
    a.pose("Corner", "Coat", 3, 5)
    a.rag("Linen", 3.4, 0.426, -1.992, 0.606, 0.503, 0.164)
    a.fold(
        "Linen",
        [
            (3.265, 0.509, -2.171, 0.186, 0.043),
            (3.302, 0.391, -2.351, 0.181, 0.042),
            (3.241, 0.192, -2.368, 0.154, 0.039),
        ],
    )
    a.pose("Corner", "Coat", 6)
    a.rag("Linen", 3.268, 0, -2.451, 0.493, 0.252, 0.134)
    a.pose("Corner", "AshScars", 4)
    for j in range(7):
        a.spot("Shadow", 3.004 + 0.019 * cos(j), 0.63, -1.973 + j * 0.036, 0.033, 0.029, j)
        a.spot("Leak", 4.105 + 0.037 * sin(j), 0.603, -1.99 - 0.015 * j, 0.036, 0.026, j)
    a.pose("Corner", "CushionBurn", 6)
    a.spot("Leak", 3.41, 0.431, -2, 0.272, 0.214)
    for j in range(5):
        a.spot("Shadow", 3.27 + 0.048 * j, 0.433, -2.1 + 0.064 * sin(j), 0.04, 0.026, j)


def kitchen(a):
    b = a.box
    a.pose("Kitchen", "base")
    # The 1.2 m run west of the draining rack stays clear to the front edge.
    # Keep stock bottles against the splashback, well behind the cutting board.
    a.pose("Kitchen", "CuttingBoard")
    x, z = -7.21, 3.34
    b("Veneer", x, 1.048, z, 0.51, 0.036, 0.345, 0.012)
    for end in (-1, 1):
        b("Oak", x + end * 0.268, 1.048, z, 0.026, 0.036, 0.341, 0.005)
    for j in range(5):
        a.rod("Oak", (x - 0.138 + j * 0.034, 1.066, z + 0.054),
              (x - 0.08 + j * 0.029, 1.066, z - 0.058 + j * 0.011), 0.001, 5)
    # Riveted knife with a tapered point, handle facing the cook.
    b("Shadow", x + 0.174, 1.077, z - 0.081, 0.033, 0.022, 0.121, 0.005)
    for offset in (-0.118, -0.049):
        a.turn("Brass", x + 0.174, 1.088, z + offset, [(0, 0.003), (0.001, 0.003)], 6)
    film.sweep(a, "Iron", [
        [(x + u, y, z + v) for u, y in ((lo, 1.072), (lo, 1.077), (0.187, 1.077), (0.187, 1.072))]
        for v, lo in ((-0.021, 0.137), (0.079, 0.137), (0.116, 0.149), (0.149, 0.185))
    ])
    a.pose("Kitchen", "base")
    a.turn("Amber", -7.71, 1.03, 3.74, [(0, .041), (.012, .047), (.162, .047),
           (.192, .021), (.224, .016)], 12)
    a.turn("Brass", -7.71, 1.254, 3.74, [(0, .019), (.021, .019)])
    a.jar(-7.562, 1.03, 3.74, .056, .112, "Ivory", "Teal")
    # A narrow wooden rail on the return above the worktop, away from hood and clock.
    for y in (1.43, 1.771):
        b("Oak", -7.952, y, 2.435, 0.247, 0.04, 1.175, 0.006)
        b("Oak", -8.051, y + 0.08, 2.435, 0.046, 0.128, 1.175, 0.005)
        b("Brass", -7.833, y + 0.054, 2.435, 0.011, 0.012, 1.175, 0.002)
    for i in range(6):
        a.jar(-7.944, 1.791, 1.959 + i * 0.186, 0.076, 0.163 + 0.048 * (i % 2), "Amber" if i % 3 == 0 else "Green")
    for i in range(4):
        a.pose("Kitchen", f"Spice{i}", 1, 3 + i)
        a.jar(-7.942, 1.45, 2.386 + 0.166 * i, 0.066, 0.117, "Ivory", "Teal")
    a.pose("Kitchen", "base")
    a.rod("Iron", (-8.05, 1.317, 1.901), (-8.05, 1.317, 2.952), 0.016)
    for i in range(3):
        z = 2.386 + 0.236 * i
        a.rod("Oak", (-7.999, 1.329, z), (-7.999, 1.092, z), 0.018)
        b("Iron", -7.999, 1.069, z, 0.015, 0.103, 0.081, 0.003)
    for x in (-3.415, -3.49):
        a.rod("Oxide", (x, 1.03, 3.815), (x, 2.856, 3.815), 0.018)
        for y, surface in ((1.139, 3.852), (2.361, 3.88)):
            a.rod("Brass", (x, y, 3.815), (x, y + 0.066, 3.815), 0.028)
            b("Iron", x, y + 0.033, (3.815 + surface) / 2, 0.044, 0.047, surface - 3.815, 0.005)
    a.rod("Terra", (-3.49, 1.32, 3.815), (-3.49, 1.32, 3.681), 0.015)
    b("Terra", -3.49, 1.32, 3.68, 0.132, 0.03, 0.026, 0.005)
    b("Iron", -3.512, 2.481, 3.853, 0.383, 0.333, 0.044, 0.008)
    for i in range(9):
        b("Shadow", -3.512, 2.367 + i * 0.029, 3.829, 0.338, 0.012, 0.008, 0.002)
    # Stove. The enamel pot loses its lid, then the food dries on the bottom.
    a.turn(
        "Glaze",
        -3.861,
        1.109,
        3.621,
        [(0, 0.116), (0.013, 0.137), (0.173, 0.143), (0.177, 0.134), (0.018, 0.127)],
        14,
    )
    for s in (-1, 1):
        b("Graphite", -3.861 + s * 0.154, 1.239, 3.621, 0.047, 0.034, 0.081, 0.007)
    for first, last, x, y, z in (
        (1, 3, -3.861, 1.286, 3.621),
        (4, 6, -3.515, 1.109, 3.27),
        (7, 7, -3.521, 0, 2.285),
    ):
        a.pose("Kitchen", "PotLid", first, last)
        a.turn("Iron", x, y, z, [(0, 0.147), (0.009, 0.147), (0.042, 0.06), (0.046, 0.035)])
        a.turn("Graphite", x, y + 0.046, z, [(0, 0.019), (0.036, 0.026)])
    a.pose("Kitchen", "Stew", 4, 5)
    a.turn("Ochre", -3.861, 1.126, 3.621, [(0, 0.128), (0.084, 0.132)])
    a.pose("Kitchen", "Crust", 6)
    for j in range(9):
        a.spot("Leak", -3.861 + 0.063 * cos(j), 1.129, 3.621 + 0.066 * sin(j), 0.097, 0.081, j)
    for j in range(5):
        a.pose("Fridge", f"Magnet{j}", 1, 7 if j < 2 else j + 2)
        x = -4.956 + 0.131 * j
        b(("Terra", "Teal", "Ochre")[j % 3], x, 1.72 + 0.086 * sin(j * 4), 3.008, 0.096, 0.075, 0.024, 0.005)
        b("Paper", x, 1.72 + 0.086 * sin(j * 4), 2.994, 0.043, 0.043, 0.006, 0.002)
        if j >= 2:
            a.pose("Kitchen", f"Magnet{j}", j + 3, 7)
            b(("Terra", "Teal", "Ochre")[j % 3], x, 0.012, 2.96, 0.096, 0.024, 0.075, 0.005)
    for start, end, x, y, z in (
        (1, 1, -7.942, 1.45, 2.014),
        (2, 2, -1.842, 0.833, 0.236),
        (3, 4, -6.116, 0.963, 3.425),
        (5, 5, 4.433, 0.602, -1.805),
        (6, 7, 3.151, 0, -2.836),
    ):
        a.pose("Corner" if start >= 5 else "Kitchen", "BlueMug", start, end)
        a.turn("Glaze", x, y, z, [(0, 0.044), (0.011, 0.049), (0.119, 0.052), (0.122, 0.045), (0.012, 0.042)], 12)
        a.arc(
            "Glaze",
            [
                (x, y + 0.102, z + 0.043),
                (x, y + 0.103, z + 0.083),
                (x, y + 0.048, z + 0.085),
                (x, y + 0.036, z + 0.044),
            ],
            0.009,
        )
        a.turn("Ivory", x, y + 0.114, z, [(0, 0.053), (0.006, 0.053)])
    for first, last, x, y, z in (
        (1, 3, -6.373, 1.03, 3.74),
        (4, 5, -6.203, 0.96, 3.591),
        (6, 7, -7.758, 0, 2.329),
    ):
        a.pose("Kitchen", "Sponge", first, last)
        b("Ochre", x, y + 0.018, z, 0.116, 0.036, 0.069, 0.007)
        b("Moss", x, y + 0.038, z, 0.117, 0.008, 0.07, 0.003)
    a.pose("Kitchen", "SinkCloth", 3, 4)
    a.fold(
        "Linen",
        [(-5.89, y, z, 0.267, 0.013) for y, z in ((1.036, 3.201), (1.035, 3.033), (0.976, 3.007), (0.741, 2.983))],
    )
    a.pose("Kitchen", "SinkCloth", 5)
    a.rag("Linen", -7.471, 0, 2.284, 0.34, 0.318, 0.041)
    a.pose("Kitchen", "DishSoap", 1, 5)
    a.jar(-7.932, 1.45, 2.207, 0.038, 0.191, "Green", "Terra")
    a.pose("Kitchen", "DishSoap", 6)
    a.jar(-6.48, 1.03, 3.746, 0.038, 0.191, "Green", "Terra")
    for j in range(3):
        a.pose("Kitchen", f"WashingUp{j}", 3 + j)
        a.turn(
            "Ivory", -5.918, 0.957 + j * 0.019, 3.421, [(0, 0.051), (0.038, 0.101), (0.04, 0.094), (0.025, 0.057)]
        )
    a.pose("Kitchen", "Bin", 1)
    a.turn(
        "Graphite", -7.79, 0, 1.881, [(0, 0.141), (0.375, 0.184), (0.394, 0.19), (0.394, 0.176), (0.038, 0.13)], 12
    )
    a.pose("Kitchen", "BinLid", 1, 3)
    a.turn("Glaze", -7.79, 0.393, 1.881, [(0, 0.193), (0.021, 0.19), (0.043, 0.08), (0.076, 0.035)])
    a.pose("Kitchen", "BinLid", 4)
    a.turn("Glaze", -7.39, 0, 1.921, [(0, 0.193), (0.021, 0.19), (0.043, 0.08), (0.076, 0.035)])
    a.pose("Kitchen", "Waste", 4)
    a.bag(-7.789, 0.143, 1.881, 0.143)
    a.pose("Kitchen", "Wrapper", 5)
    a.rag("Paper", -7.796, 0.397, 1.989, 0.247, 0.146, 0.095)
    a.pose("Kitchen", "Overflow", 6)
    a.bag(-7.772, 0, 1.515, 0.155)
    a.rag("Paper", -7.344, 0, 1.546, 0.224, 0.239, 0.069)
    # Keep a clear place setting on the near edge for the shared sit action.
    for first, last, width, hang in (
        (1, 2, 1.44, 0.108),
        (3, 4, 1.44, 0.171),
        (5, 6, 1.17, 0.352),
        (7, 7, 0.693, 0.493),
    ):
        a.pose("Table", "Oilcloth", first, last)
        x = -2.65 + width
        film.sweep(
            a,
            "Oilcloth",
            [
                [
                    (u, y, z)
                    for u, y in (
                        (-2.661, 0.83 - hang + 0.04 * sin(z * 21)),
                        (-2.658, 0.817),
                        (-2.642, 0.832),
                        (x - 0.042, 0.832),
                        (x, 0.836 + 0.004 * cos(z * 16)),
                        (x, 0.833 + 0.004 * cos(z * 16)),
                        (x - 0.042, 0.829),
                        (-2.641, 0.829),
                        (-2.655, 0.816),
                        (-2.658, 0.83 - hang + 0.04 * sin(z * 21)),
                    )
                ]
                for z in (-0.432, -0.21, 0.187, 0.395, 0.73)
            ],
        )
        for j in range(6):
            b("Braid", -2.663, 0.791, 0.618 - j * 0.187, 0.003, 0.025, 0.082, 0.0005)
        for s in (-1, 1):
            b("Braid", -2.65 + width * 0.5, 0.833, 0.151 + s * 0.52, width - 0.046, 0.001, 0.018, 0)
    a.pose("Table", "Breadbox", 1, 4)
    b("Veneer", -1.961, 0.934, 0.555, 0.356, 0.199, 0.236, 0.041)
    for i in range(7):
        b("Ochre", -1.961, 0.89 + i * 0.018, 0.436, 0.307, 0.012, 0.009, 0.002)
    b("Oak", -1.961, 0.914, 0.421, 0.11, 0.026, 0.032, 0.005)
    for i in range(2):
        a.pose("Table", f"Condiment{i}", 1, 4 + i)
        a.jar(-1.403, 0.833, 0.319 + 0.204 * i, 0.047 + 0.021 * i, 0.109, "Ivory", "Brass")
    a.pose("Table", "TeaMark", 3)
    a.arc(
        "Oxide",
        [(-1.842 + 0.048 * cos(i * tau / 16), 0.834, 0.236 + 0.048 * sin(i * tau / 16)) for i in range(16)],
        0.002,
    )
    for j in range(13):
        a.pose("Table", f"Crumb{j}", 3 + j % 5)
        a.spot("Ochre", -2.166 + 0.033 * j, 0.834, -0.25 + 0.079 * sin(j * 7), 0.021, 0.012, j)
    a.pose("Table", "Supper", 5)
    a.turn("Ivory", -1.639, 0.831, 0.481, [(0, 0.069), (0.026, 0.132), (0.028, 0.129), (0.009, 0.084)], 14)
    a.spot("Leak", -1.639, 0.841, 0.481, 0.142, 0.114)
    for i in range(2):
        a.pose("Kitchen", f"FloorPlate{i}", 6 + i)
        a.turn("Ivory", -7.626, 0.011 * i, 2.256, [(0, 0.06), (0.029, 0.116), (0.031, 0.111), (0.01, 0.062)])


def entry(a):
    b = a.box
    a.pose("Entry", "base")
    for i in range(8):
        b("Oak", -2.807 + i * 0.224, 1.338, -3.849, 0.206, 1.718, 0.058, 0.007)
    for y in (0.21, 0.46, 2.206):
        b("Veneer", -2.023, y, -3.674, 1.83, 0.054, 0.398, 0.006)
    for x in (-2.896, -1.15):
        b("Oak", x, 0.235, -3.673, 0.047, 0.47, 0.382, 0.006)
    for i in range(6):
        x = -2.708 + i * 0.271
        a.arc("Brass", [(x, 1.873, -3.827), (x, 1.781, -3.736), (x, 1.818, -3.696)], 0.012)
    a.rod("Shadow", (-1.274, 0.481, -3.508), (-1.32, 1.19, -3.687), 0.016)
    a.rod("Teal", (-1.274, 0.49, -3.508), (-1.31, 1.101, -3.661), 0.017, 9, 0.068)
    a.arc(
        "Shadow",
        [(-1.32, 1.19, -3.687), (-1.318, 1.278, -3.701), (-1.25, 1.292, -3.71), (-1.226, 1.228, -3.71)],
        0.018,
    )
    b("Iron", 1.103, 1.894, -3.815, 0.411, 0.544, 0.13, 0.021)
    b("Graphite", 1.103, 1.959, -3.743, 0.291, 0.136, 0.019, 0.006)
    for i in range(5):
        b("Ivory", 0.992 + i * 0.056, 1.954, -3.716, 0.037, 0.072, 0.04, 0.005)
    a.arc("Iron", [(1.1, 2.16, -3.83), (1.1, 2.581, -3.83), (0.031, 2.581, -3.83), (0.031, 2.369, -3.83)], 0.012)
    for j in range(4):
        b("Iron", 1.084, 1.732 + j * 0.019, -3.742, 0.209, 0.009, 0.012, 0.002)
    for i in range(2):
        a.pose("Entry", f"Outerwear{i}", 1, 7 - i * 5)
        x = -2.683 + i * 0.547
        k = "Moss" if i == 0 else "Linen"
        film.sweep(
            a,
            k,
            [
                [(x + w * cos(t), y, -3.682 + d * sin(t)) for t in (j * tau / 12 for j in range(12))]
                for y, w, d in (
                    (0.638, 0.231, 0.107),
                    (0.782, 0.239, 0.126),
                    (1.251, 0.178, 0.115),
                    (1.597, 0.242, 0.122),
                    (1.703, 0.224, 0.121),
                    (1.754, 0.093, 0.109),
                    (1.822, 0.078, 0.085),
                )
            ],
        )
        for s in (-1, 1):
            a.rod(k, (x + s * 0.207, 1.62, -3.65), (x + s * 0.229, 1.004, -3.563), 0.074, 9, 0.061)
        for j in range(5):
            a.rod("Shadow", (x, 1.566 - j * 0.145, -3.582), (x, 1.566 - j * 0.145, -3.549), 0.014)
    for i in range(2):
        for start, last, x, y, z, t in (
            (1, 1 + i, -2.711 + 0.181 * i, 0.237, -3.666, 0),
            (2 + i, 4, -2.479 + 0.277 * i, 0, -3.218, 0.4 - i),
            (5, 7, -2.777 + 0.622 * i, 0, -3.144 + 0.344 * i, 1.42 + i),
        ):
            a.pose("Entry", f"Boot{i}", start, last)
            a.shoe(x, y, z, t, True)
    a.pose("Entry", "Polish", 1, 4)
    a.turn("Bin", -1.48, 0.237, -3.619, [(0, 0.062), (0.043, 0.062)])
    b("Oak", -1.877, 0.284, -3.651, 0.203, 0.041, 0.084, 0.007)
    b("Shadow", -1.877, 0.25, -3.651, 0.199, 0.026, 0.08, 0.004)
    a.pose("Entry", "ShoppingBag", 1, 3)
    a.rag("Ochre", -1.668, 0.489, -3.701, 0.394, 0.301, 0.345)
    a.arc("Ochre", [(-1.781, 0.723, -3.688), (-1.652, 1.012, -3.698), (-1.56, 0.744, -3.689)], 0.018)
    a.pose("Entry", "ShoppingBag", 4)
    a.rag("Ochre", -1.311, 0, -3.047, 0.434, 0.316, 0.046)
    for i in range(3):
        a.pose("Entry", f"HallWaste{i}", 5 + i)
        a.bag(-1.846 - 0.433 * i, 0, -3.171 + 0.452 * (i % 2), 0.19 + 0.014 * i)
    for i in range(6):
        a.pose("Entry", f"Tread{i}", 2 + i)
        x, z = 0.14 * (-1) ** i, -3.162 + 0.191 * i
        for j in range(4):
            a.spot("Leak", x + 0.012 * j, 0.031, z + 0.032 * j, 0.101, 0.024, j)
    a.pose("Entry", "LooseEdge", 5)
    a.fold(
        "Kilim",
        [
            (0.646, 0.03, -2.24, 0.25, 0.006),
            (0.67, 0.089, -2.126, 0.196, 0.009),
            (0.693, 0.031, -2.03, 0.162, 0.005),
        ],
    )
    a.pose("Entry", "SwitchGrime", 4)
    for i in range(6):
        a.rod(
            "Oxide",
            (1.382 + i * 0.027, 1.14, -3.877),
            (1.37 + i * 0.027, 1.079 + 0.054 * sin(i), -3.877),
            0.005,
            5,
            0.002,
        )


def bathroom(a):
    b = a.box
    a.pose("Bath", "base")
    for y in (1.143, 1.795):
        b("Tin", 2.932, y, 3.734, 0.612, 0.03, 0.213, 0.006)
        b("Iron", 2.932, y + 0.048, 3.636, 0.604, 0.012, 0.012, 0.002)
        for x in (2.659, 3.2):
            b("Iron", x, y - 0.055, 3.824, 0.027, 0.136, 0.055, 0.005)
            a.rod("Iron", (x, y + 0.05, 3.634), (x, y, 3.633), 0.006)
    for x in (3.275, 3.34):
        a.rod("Oxide", (x, 0.019, 3.805), (x, 2.852, 3.805), 0.022)
        for y in (0.209, 1.091, 2.26):
            a.rod("Iron", (x, y, 3.805), (x, y + 0.061, 3.805), 0.034)
    for i in range(4):
        x = 2.721 + 0.135 * i
        for first, last, u, y, z in (
            (1, 3 + i, x, 1.81, 3.749),
            (4 + i, 7, 3.072 + 0.053 * i, 0.024, 3.131 - 0.123 * i),
        ):
            a.pose("Bath", f"Shampoo{i}", first, last)
            k = ("Ivory", "Teal", "Green", "Ochre")[i]
            a.turn(k, u, y, z, [(0, 0.04), (0.021, 0.049), (0.155, 0.048), (0.19, 0.025)])
            a.turn("Graphite", u, y + 0.19, z, [(0, 0.024), (0.028, 0.024)])
            a.turn("Paper", u, y + 0.07, z, [(0, 0.049), (0.057, 0.049)])
    a.pose("Bath", "base")
    a.turn("Ivory", 2.741, 1.158, 3.738, [(0, 0.041), (0.134, 0.057), (0.134, 0.05), (0.013, 0.039)])
    a.rod("Iron", (2.74, 1.168, 3.74), (2.789, 1.381, 3.711), 0.009)
    b("Graphite", 2.789, 1.378, 3.711, 0.079, 0.024, 0.023, 0.004)
    b("Ivory", 3.119, 1.177, 3.742, 0.164, 0.038, 0.112, 0.008)
    for day in range(1, 7):
        a.pose("Bath", "Soap", day, day)
        b(
            "Ochre",
            3.117,
            1.196 + 0.003 * (7 - day),
            3.74,
            0.118 - 0.012 * day,
            0.006 * (7 - day),
            0.071 - 0.006 * day,
            0.004,
        )
    for first, last, x, y, z in ((1, 4, 2.931, 1.158, 3.712), (5, 7, 3.216, 0.024, 2.746)):
        a.pose("Bath", "Toothpaste", first, last)
        a.rod("Tin", (x - 0.093, y + 0.016, z), (x + 0.069, y + 0.023, z), 0.011, 8, 0.023)
        a.rod("Ivory", (x + 0.069, y + 0.023, z), (x + 0.091, y + 0.023, z), 0.01)
    a.pose("Bath", "PasteCap", 1, 2)
    a.rod("Ivory", (3.01, 1.181, 3.712), (3.035, 1.181, 3.712), 0.015)
    a.pose("Bath", "PasteCap", 3, 5)
    a.turn("Ivory", 2.857, 1.158, 3.775, [(0, 0.016), (0.023, 0.016)])
    a.pose("Bath", "base")
    a.rod("Iron", (2.658, 1.024, 3.7), (3.208, 1.024, 3.7), 0.016)
    for x in (2.66, 3.205):
        a.rod("Iron", (x, 1.024, 3.7), (x, 1.024, 3.857), 0.016)
    for first, last, x, drop in ((1, 2, 2.932, 0.04), (3, 4, 3.036, 0.241)):
        a.pose("Bath", "HandTowel", first, last)
        a.fold(
            "Curtain",
            [
                (x, y, z, 0.333, 0.016)
                for y, z in ((0.668 + drop, 3.763), (1.04, 3.729), (1.042, 3.673), (0.676 - drop, 3.648))
            ],
        )
        b("Teal", x, 0.753 - drop, 3.646, 0.335, 0.038, 0.01, 0.002)
    for first, last, z, h in ((1, 3, 2.104, 0.003), (4, 5, 2.179, 0.024), (6, 7, 2.228, 0.098)):
        a.pose("Bath", "BathMat", first, last)
        a.rag("Teal", 3.654, 0.024, z, 0.861, 0.434, h)
    a.pose("Bath", "base")
    a.turn(
        "Ivory", 2.355, 0.024, 3.411, [(0, 0.157), (0.234, 0.183), (0.248, 0.18), (0.249, 0.167), (0.012, 0.147)]
    )
    a.turn(
        "Glaze", 2.355, 0.151, 3.411, [(0, 0.11), (0.198, 0.157), (0.217, 0.17), (0.218, 0.144), (0.015, 0.099)]
    )
    a.pose("Bath", "DampLaundry", 5)
    a.rag("Linen", 2.355, 0.342, 3.411, 0.327, 0.282, 0.148)
    for i in range(8):
        a.pose("Bath", f"Scale{i}", 3 + i % 5)
        x = 2.656 + 0.073 * i
        a.rod("Oxide", (x, 1.12, 3.855), (x, 0.379 + 0.29 * sin(i), 3.855), 0.008, 5, 0.001)
        a.spot("Oxide", 3.016 + 0.075 * sin(i), 0.025, 2.18 + 0.097 * i, 0.103, 0.086, i)


def balcony(a):
    a.pose("Balcony", "base")
    for i in range(2):
        x = 5.471 + 0.568 * i
        a.box("Paper", x, 0.217, -3.007, 0.547, 0.434, 0.463, 0.012)
        a.box("Oak", x, 0.437, -3.007, 0.065, 0.008, 0.461, 0.001)
        a.box("Oak", x, 0.225, -2.774, 0.065, 0.417, 0.004, 0.001)
    for i in range(4):
        a.pose("Balcony", f"Preserves{i}", 1, 3 + i)
        a.jar(5.29 + 0.139 * i, 0.442, -2.921, 0.056, 0.178, "Glass", "Brass")
    a.pose("Balcony", "base")
    for i in range(3):
        a.turn(
            "Terra",
            6.05,
            0.44 + i * 0.072,
            -3,
            [(0, 0.087), (0.193, 0.124), (0.21, 0.134), (0.21, 0.114), (0.023, 0.071)],
        )
    a.rod("Kilim", (6.427, 0.113, -3.018), (6.992, 0.113, -3.018), 0.112, 12)
    for x in (6.534, 6.885):
        a.rod("Linen", (x, 0.115, -3.018), (x + 0.027, 0.115, -3.018), 0.115)
    a.arc("Iron", [(5.102, 2.385, -3.217), (6.02, 2.244, -3.217), (7.067, 2.382, -3.217)], 0.005)
    a.rod("Iron", (7.067, 0.013, -3.217), (7.067, 2.397, -3.217), 0.019)
    for j in range(7):
        a.pose("Balcony", f"Peg{j}", 1, 7 - j % 4)
        x = 5.305 + 0.113 * j
        a.box("Oak", x, 2.385 - (x - 5.102) * 0.154, -3.218, 0.021, 0.086, 0.029, 0.004)
    for j in range(2):
        a.pose("Balcony", f"Refuse{j}", 5 + j)
        a.bag(5.35 + j * 0.511, 0, -2.481, 0.204)
    a.pose("Balcony", "Paper", 6)
    a.rag("Paper", 6.228, 0, -2.56, 0.261, 0.353, 0.047)


def generate():
    port.base.reset()
    a = Household()
    for layer in (bedroom, sitting, kitchen, entry, bathroom, balcony):
        layer(a)
    a.batch()
    root = a.finish()
    metrics = port.describe(root)
    assert metrics["bounds_min"][1] >= -0.001, metrics["bounds_min"]
    assert metrics["bounds_max"][1] <= 2.86, metrics["bounds_max"]
    meshes = [o for o in root.children_recursive if o.type == "MESH"]
    days = []
    for day in range(1, 8):
        visible = [o for o in meshes if int(o.name[1]) <= day <= int(o.name[2])]
        triangles = sum(len(p.vertices) - 2 for o in visible for p in o.data.polygons)
        days.append({"day": day, "batches": len(visible), "triangles": triangles})
        assert triangles < view.flat.theater.kit.DETAILED_INTERIOR_TRIANGLES, days[-1]

    assert max(d["batches"] for d in days) <= 140, days
    assert len(meshes) < 310, len(meshes)
    assert sum(len(steps) > 1 for steps in a.tracks.values()) >= 40
    metrics.update(calendar=days, tracks=a.tracks)
    return root, json.loads(json.dumps(metrics))


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--validate-only", action="store_true")
    args = parser.parse_args(sys.argv[sys.argv.index("--") + 1 :])
    _, first = generate()
    root, data = generate()
    assert first == data
    path = ROOT / "ArtSource/Home/Interior/household.json"
    if args.validate_only:
        assert json.loads(path.read_text()) == data
    else:
        port.base.export(root, ROOT / "Assets/Resources/Home/Household.fbx")
        path.write_text(json.dumps(data, indent=2) + "\n")
    print(data["calendar"])
