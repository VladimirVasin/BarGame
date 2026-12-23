"""Riverside theater. House models start at the door, traveller at the seam."""

import argparse
import importlib.util
import json
import math
import sys
from pathlib import Path

sys.dont_write_bytecode = True
ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "tools"))
import interior_kit as kit

spec = importlib.util.spec_from_file_location(
    "port", ROOT / "tools/build-city-port-3d-model.py"
)
port = importlib.util.module_from_spec(spec)
spec.loader.exec_module(port)

FINISH = {
    "Stucco": "Plaster",
    "Ivory": "Plaster",
    "Olive": "Plaster",
    "Gilt": "SteelLight",
    "Velvet": "Fabric",
    "Cloth": "Fabric",
    "Sage": "Fabric",
    "Linen": "Fabric",
    "Runner": "Fabric",
    "Hem": "Fabric",
    "Walnut": "Timber",
    "Boards": "Timber",
    "Brick": "ConcreteWall",
    "Bakelite": "SteelLight",
    "Ink": "Rubber",
    "Paper": "Plaster",
    "Print": "Plaster",
    "Tile": "Concrete",
    "Shade": "SteelDark",
    "Pane": "SteelDark",
}


class House:
    def __init__(self, name):
        self.root = port.empty(name)
        self.material = port.base.material(name + "Source")
        self.groups = {}

    def group(self, key):
        if key not in self.groups:
            g = self.groups[key] = port.Geometry()
            g.role = "SteelLight" if key.startswith("Lamp") else FINISH.get(key, key)
        return self.groups[key]

    def box(self, key, x, y, z, w, h, d, bevel=0.018):
        size = w, h, d
        geo = kit.chamfered_box(
            port.source((x, y, z)), port.source(size), min(bevel, min(size) * 0.22)
        )
        port.kit_add(self.group(key), geo, port.WOOD)

    def rod(self, key, start, end, radius, sides=8, tip=None):
        self.group(key).rod(start, end, radius, port.METAL, sides, tip)

    def panel(self, key, points, z, depth):
        n = len(points)
        verts = [(x, y, z + t) for t in (-depth / 2, depth / 2) for x, y in points]
        faces = [tuple(range(n)), tuple(reversed(range(n, 2 * n)))]
        faces += [(i, (i + 1) % n, n + (i + 1) % n, n + i) for i in range(n)]
        self.group(key).add(verts, faces, port.WOOD)

    def finish(self):
        for key, g in self.groups.items():
            port.obj(g, key, self.root, self.material)
        return self.root


def entrance(a, hinged=False):
    if not hinged:
        a.box("Ink", 0, 1.31, 0.015, 2.1, 2.62, 0.05)
    for sign in (-1, 1):
        leaf = House("ExitLeft" if sign < 0 else "ExitRight") if hinged else a
        b = leaf.box
        x = sign * 0.497
        b("Walnut", x, 1.26, 0.05, 0.982, 2.52, 0.086)
        for y, h in ((0.48, 0.67), (1.72, 1.23)):
            b("Timber", x, y, 0.095, 0.78, h, 0.034)
            b("Walnut" if y < 1 else "Pane", x, y, 0.114, 0.68, h - 0.10, 0.024)
        b("Walnut", x, 1.72, 0.14, 0.037, 1.20, 0.036)
        b("Walnut", x, 1.93, 0.14, 0.76, 0.04, 0.036)
        a.box("Timber", sign * 1.06, 1.30, 0.06, 0.115, 2.6, 0.15)
        b("Gilt", sign * 0.16, 1.05, 0.107, 0.09, 0.42, 0.027)
        for y in (0.92, 1.18):
            leaf.rod("Gilt", (sign * 0.16, y, 0.12), (sign * 0.16, y, 0.19), 0.019)
        leaf.rod("Gilt", (sign * 0.16, 0.92, 0.19), (sign * 0.16, 1.18, 0.19), 0.024)
        if hinged:
            pivot = leaf.finish()
            pivot.parent = a.root
            pivot.location = port.source((sign * 0.99, 0, 0.05))
            for child in pivot.children:
                child.location -= pivot.location
    a.box("Timber", 0, 2.58, 0.07, 2.32, 0.15, 0.19)


def bill(a, x, y, z, sign):
    # Two-colour paper cuts under a metal cap. Type stays editable in Unity.
    b = a.box
    b("SteelDark", x, y, z, 1.12, 1.64, 0.085)
    b("Paper", x, y, z + 0.046, 1, 1.50, 0.014)
    b("Steel", x, y + 0.835, z + 0.035, 1.2, 0.056, 0.18)

    def cut(role, pts, d):
        a.panel(role, [(x + sign * u, y + v) for u, v in pts], z + d, 0.004)

    cut("Print", [(-0.42, -0.51), (0.09, 0.43), (0.42, -0.51)], 0.057)
    cut("Ink", [(-0.38, -0.51), (-0.23, 0.06), (0.01, 0.19), (0.22, -0.51)], 0.063)
    if sign > 0:
        cut(
            "Ink",
            [(-0.19, 0.12), (-0.27, 0.36), (-0.07, 0.48), (0.06, 0.29), (-0.01, 0.14)],
            0.069,
        )
        cut("Paper", [(-0.06, 0.34), (0.14, 0.24), (-0.06, 0.25)], 0.075)
    else:
        cut("Ink", [(-0.35, 0.02), (-0.17, 0.42), (0.03, 0.02)], 0.069)
        cut(
            "Paper",
            [(-0.22, -0.28), (-0.22, -0.05), (-0.09, -0.05), (-0.09, -0.28)],
            0.075,
        )


def exterior():
    a = House("TheaterExterior")
    b = a.box
    for i in range(4):
        b("Concrete", (i - 1.5) * 0.9, -0.12, 0.75, 0.897, 0.24, 1.50, 0.006)
    b("Stucco", 0, 3.82, -7.52, 15, 8.16, 14.96, 0.048)
    b("ConcreteWall", 0, -0.38, -7.5, 15.06, 1.64, 15.02)
    for side in (-1, 1):
        b("Ivory", side * 4.34, 0.46, -7.5, 6.45, 0.105, 15.15)
    for y, w, h, d in (
        (3.22, 15.22, 0.21, 15.20),
        (7.33, 15.25, 0.14, 15.24),
        (7.62, 15.44, 0.29, 15.4),
        (7.84, 15.62, 0.16, 15.52),
    ):
        b("Ivory", 0, y, -7.5, w, h, d)
    b("Roof", 0, 7.99, -7.5, 15.72, 0.18, 15.62)
    b("Stucco", 0, 8.16, -11.4, 11.2, 1.82, 6)
    b("Roof", 0, 9.14, -11.4, 11.48, 0.18, 6.24)
    for i in range(-3, 4):
        b("SteelDark", i * 1.49, 8.45, -8.38, 0.93, 0.55, 0.06)
        for j in range(3):
            b("Steel", i * 1.49, 8.27 + 0.17 * j, -8.31, 0.99, 0.049, 0.12)
    entrance(a)
    for i in range(-2, 3):
        x = i * 2.72
        b("Ivory", x, 4.05, 0.045, 1.94, 0.16, 0.34)
        b("Pane", x, 5.06, -0.006, 1.54, 1.90, 0.12)
        for sign in (-1, 1):
            b("Ivory", x + sign * 0.85, 5.06, 0.037, 0.16, 1.90, 0.20)
        for j in range(12):

            def at(k, r, x=x):
                t = math.pi * k / 12
                return (x + r * math.cos(t), 6 + r * math.sin(t))

            a.panel(
                "Ivory",
                [at(j, 0.76), at(j, 0.96), at(j + 1, 0.96), at(j + 1, 0.76)],
                0.058,
                0.18,
            )
            a.panel("Pane", [(x, 6), at(j, 0.77), at(j + 1, 0.77)], 0.006, 0.097)
            if j % 3 == 0 and j:
                a.rod("Timber", (x, 6, 0.08), (*at(j, 0.77), 0.08), 0.029)
        b("Walnut", x, 6, 0.09, 1.58, 0.085, 0.08)
        for dx in (-0.27, 0.27):
            b("Timber", x + dx, 5.04, 0.082, 0.056, 1.85, 0.065)
        b("Ivory", x, 6.89, 0.15, 0.23, 0.35, 0.19)
    for sign in (-1, 1):
        for dx in (1.36, 4.08, 7.02):
            x = dx * sign
            b("Stucco", x, 3.97, 0.015, 0.40, 6.96, 0.23)
            for y in (0.67, 3.01, 3.43, 7.16):
                b("Ivory", x, y, 0.068, 0.58, 0.24, 0.29)
        bill(a, sign * 2.72, 1.68, 0.036, sign)
        for row in range(6):
            for col in range(4 - row // 2):
                b(
                    "Brick",
                    sign * (4.72 + 0.36 * col + 0.18 * (row % 2)),
                    0.61 + 0.133 * row,
                    -0.03,
                    0.349,
                    0.126,
                    0.038,
                )
        for j in range(3):
            b(
                "ConcreteWall",
                sign * (6.39 - 0.14 * j),
                2.52 + j * 0.08,
                -0.032,
                0.081,
                1.14 - j * 0.18,
                0.024,
            )
        x = sign * 1.36
        a.rod("SteelDark", (x, 2.36, 0.12), (x, 2.36, 0.52), 0.043)
        a.rod("SteelDark", (x, 2.32, 0.51), (x, 2.42, 0.51), 0.19, 8, 0.07)
        a.rod("Lamp", (x, 1.94, 0.51), (x, 2.32, 0.51), 0.117, 8, 0.157)
        a.rod("SteelDark", (x, 1.90, 0.51), (x, 1.96, 0.51), 0.134)
        for z in (-2.1, -5.4, -8.7, -12.1):
            b("Stucco", sign * 7.51, 3.9, z, 0.17, 6.88, 0.46)
            for y in (2.0, 5.6):
                b("Pane", sign * 7.51, y, z - 0.98, 0.084, 1.54, 1.09)
                b("Timber", sign * 7.56, y, z - 0.98, 0.067, 1.54, 0.056)
                b("Concrete", sign * 7.55, y - 0.8, z - 0.98, 0.25, 0.10, 1.31)
        a.rod("Steel", (sign * 7.23, 0.14, 0.22), (sign * 7.23, 7.83, 0.22), 0.078)
        for y in (0.76, 3.24, 5.63, 7.18):
            b("SteelDark", sign * 7.23, y, 0.109, 0.15, 0.05, 0.29)
        for dx in (1.98, 2.56):
            a.rod("SteelDark", (sign * dx, 2.54, 0), (sign * dx, 3.1, 1.09), 0.063)
        for y in (3.39, 4.14):
            b("SteelDark", sign * 2.59, y, 0.65, 0.055, 0.062, 1.3)
        for j in range(6):
            b("SteelDark", sign * 2.59, 3.73, 0.1 + j * 0.21, 0.034, 0.83, 0.037)
    b("Concrete", 0, 3.18, 0.64, 5.48, 0.25, 1.39)
    for y in (3.36, 3.51, 4.14):
        b("SteelDark", 0, y, 1.28, 5.27, 0.065, 0.065)
    for j in range(-13, 14):
        b("SteelDark", j * 0.2, 3.73, 1.28, 0.035, 0.86, 0.04)
        if j % 2 == 0:
            port.ring(
                a.group("SteelDark"),
                (j * 0.2, 3.84, 1.28),
                0.159,
                0.018,
                port.METAL,
                (0, 0, 1),
                10,
            )
    b("Olive", 0, 7.97, 0.275, 5.6, 1.03, 0.27)
    for y in (7.49, 8.46):
        b("Ivory", 0, y, 0.41, 5.78, 0.098, 0.15)
    for side in (-1, 1):
        b("Ivory", side * 2.77, 7.97, 0.414, 0.10, 0.96, 0.14)
        a.rod("SteelDark", (side * 2.35, 8.29, 0.2), (side * 2.35, 8.04, -0.95), 0.06)
    for x in (-6, -3, 0, 3, 6):
        b("ConcreteWall", x, 3.9, -15.02, 0.39, 6.85, 0.17)
        b("SteelDark", x + 0.8, 5.6, -15.02, 0.86, 1.18, 0.14)
    return a.finish()


def house_breaker(a):
    # The audience looks towards +Z. From the stage this jamb is on the right.
    x, y = -1.375, 1.36
    a.rod("SteelDark", (x, y, 0.032), (x, 3.17, 0.032), 0.029)
    for h in (1.92, 2.84):
        a.box("Steel", x, h, 0.038, 0.13, 0.045, 0.071)
    a.box("SteelDark", x, y, 0.044, 0.445, 0.72, 0.096)
    a.box("Ivory", x, y, 0.096, 0.39, 0.656, 0.024)
    a.box("Ink", x, y, 0.111, 0.235, 0.524, 0.018)
    lever = House("HouseBreaker")
    # Put the palm on the outer curve, leaving its movement independent of the bar thickness.
    grip_y, grip_z, radius = 0.19, 0.061, 0.04
    bar_y, bar_z = grip_y - 0.6 * radius, grip_z - 0.8 * radius
    for sign in (-1, 1):
        for end in (-1, 1):
            p = x + sign * 0.16, y + end * 0.29
            a.rod("SteelDark", (*p, 0.105), (*p, 0.121), 0.018, 6)
        a.box("Steel", x + sign * 0.14, y, 0.134, 0.046, 0.13, 0.091)
        dx = sign * 0.098
        lever.rod("Gilt", (dx, 0, 0), (dx, bar_y, bar_z), 0.023)
    a.rod("Gilt", (x - 0.17, y, 0.155), (x + 0.17, y, 0.155), 0.036)
    lever.rod("Bakelite", (-0.158, bar_y, bar_z), (0.158, bar_y, bar_z), radius, 12)
    port.empty("BreakerGrip", lever.root, (0, grip_y, grip_z))
    pivot = lever.finish()
    pivot.parent = a.root
    pivot.location = port.source((x, y, 0.155))


def foyer(a):
    b = a.box
    b("ConcreteWall", 0, -0.14, 1.5, 14.6, 0.22, 3)
    for i in range(24):
        for j in range(5):
            b(
                "Tile" if (i + j) % 2 else "Concrete",
                (i - 11.5) * 0.6,
                -0.022,
                0.3 + 0.60 * j,
                0.598,
                0.044,
                0.598,
                0.004,
            )
    # Open threshold and a dark return beyond the swinging leaves.
    for sign in (-1, 1):
        b("Olive", sign * 4.15, 1.6, -0.1, 6.3, 3.2, 0.2)
        b("Ink", sign * 1.18, 1.3, -1.5, 0.12, 2.6, 3)
    b("Olive", 0, 2.88, -0.1, 2.0, 0.64, 0.2)
    b("Ink", 0, 1.3, -3, 2.4, 2.6, 0.1)
    b("Ink", 0, -0.05, -1.5, 2.4, 0.1, 3)
    b("Ink", 0, 2.65, -1.5, 2.4, 0.1, 3)
    b("Ivory", 0, 3.26, 1.5, 14.6, 0.18, 3.12)
    entrance(a, hinged=True)
    house_breaker(a)
    for sign in (-1, 1):
        b("Olive", sign * 4.36, 1.61, 3.05, 5.88, 3.22, 0.20)
        b("Walnut", sign * 1.42, 1.4, 3.04, 0.17, 2.8, 0.35)
        b("Walnut", sign * 2.07, 1.3, 3.22, 1.32, 2.60, 0.13)
        for y in (0.68, 1.88):
            b("Timber", sign * 2.07, y, 3.30, 1.12, 1.05, 0.06)
            b("Walnut", sign * 2.07, y, 3.34, 0.97, 0.88, 0.04)
        b("Gilt", sign * 2.57, 1.1, 3.39, 0.09, 0.31, 0.12)
        for x in (2.56, 5.49):
            bill(a, sign * x, 1.65, 0.048, sign)
        a.rod("Gilt", (sign * 3.34, 2.97, 1.5), (sign * 3.34, 3.19, 1.5), 0.21)
        a.rod(
            "LampFoyer", (sign * 3.34, 2.83, 1.5), (sign * 3.34, 2.98, 1.5), 0.22, 12, 0.34
        )
    b("Olive", 0, 2.96, 3.05, 2.87, 0.53, 0.2)
    b("Walnut", 0, 2.74, 3.05, 3.14, 0.19, 0.37)
    box_office(a)
    b("Walnut", 4.55, 0.47, 1.66, 4.15, 0.94, 0.45)
    b("Timber", 4.55, 0.98, 1.66, 4.35, 0.115, 0.60)
    b("Timber", 4.55, 1.94, 2.87, 4.38, 0.28, 0.14)
    for j in range(12):
        x = 2.65 + j * 0.345
        a.rod("Gilt", (x, 1.93, 2.84), (x, 1.86, 2.66), 0.018)
        a.rod("Gilt", (x, 1.86, 2.66), (x, 1.98, 2.63), 0.019)
        if j not in (3, 8):
            a.rod("Ivory", (x, 1.79, 2.67), (x, 1.79, 2.64), 0.068, 12)


def box_office(a):
    # The door and the service window share the return wall at the end of the foyer.
    b = a.box
    b("Olive", -4.10, 2.81, 1.48, 0.18, 0.74, 2.96)
    b("Olive", -4.10, 1.22, 0.095, 0.18, 2.44, 0.19)
    b("Olive", -4.10, 1.22, 1.45, 0.18, 2.44, 0.20)
    b("Olive", -4.10, 1.22, 2.86, 0.18, 2.44, 0.20)
    b("Olive", -4.10, 0.48, 2.155, 0.18, 0.96, 1.21)
    b("Olive", -4.10, 2.265, 2.155, 0.18, 0.35, 1.21)
    for x in (-4.205, -3.995):
        for z in (0.18, 1.36):
            b("Walnut", x, 1.22, z, 0.066, 2.44, 0.105)
        b("Walnut", x, 2.44, 0.77, 0.066, 0.125, 1.3)
        for z in (1.55, 2.76):
            b("Walnut", x, 1.53, z, 0.078, 1.16, 0.106)
        b("Walnut", x, 2.09, 2.155, 0.078, 0.108, 1.33)
    # Rolled-up shutter, metal pull, framed opening, wood sill and ticket slot.
    b("SteelDark", -4.10, 1.98, 2.155, 0.14, 0.125, 1.21)
    b("Gilt", -4.00, 1.966, 2.155, 0.075, 0.04, 0.20)
    b("Timber", -4.14, 0.96, 2.155, 0.96, 0.105, 1.45)
    b("Gilt", -3.82, 1.021, 2.17, 0.25, 0.017, 0.32)
    b("SteelDark", -3.82, 1.031, 2.17, 0.21, 0.006, 0.28)
    b("Walnut", -4.40, 0.46, 2.63, 0.41, 0.91, 0.46)
    for i in range(3):
        b("Timber", -4.613, 0.19 + 0.27 * i, 2.63, 0.042, 0.245, 0.42)
        b("Gilt", -4.65, 0.21 + 0.27 * i, 2.63, 0.042, 0.036, 0.13)
    for i in range(4):
        b(
            "Print" if i == 0 else "Paper",
            -4.42,
            1.024 + i * 0.023,
            2.61 - i * 0.01,
            0.25,
            0.022,
            0.14,
        )
    b("Paper", -4.43, 1.025, 1.78, 0.31, 0.023, 0.39)
    b("Ink", -4.44, 1.044, 1.78, 0.26, 0.014, 0.017)
    b("Walnut", -3.97, 2.31, 2.155, 0.102, 0.28, 1.10)
    # A separate shaded light behind the counter, switched on over the ticket books.
    a.rod("SteelDark", (-5.07, 2.76, 1.83), (-5.07, 3.18, 1.83), 0.025)
    a.rod("Shade", (-5.07, 2.60, 1.83), (-5.07, 2.77, 1.83), 0.246, 12, 0.09)
    a.rod("LampFoyer", (-5.07, 2.56, 1.83), (-5.07, 2.60, 1.83), 0.19, 12)
    # Sleeping sofa. The long axis runs parallel to the west wall. Same usable
    # dimensions and support plane as the hero's sofa, with both arms clear.
    b("Walnut", -6.56, 0.145, 1.49, 1.06, 0.26, 2.49)
    b("Sage", -6.56, 0.325, 1.49, 1.15, 0.17, 2.55, 0.036)
    b("Sage", -7.076, 0.716, 1.49, 0.118, 0.73, 2.55, 0.043)
    for z in (0.255, 2.725):
        b("Sage", -6.56, 0.565, z, 1.15, 0.56, 0.08, 0.025)
        b("Walnut", -6.56, 0.852, z, 1.08, 0.038, 0.088)
    b("Linen", -6.50, 0.47, 1.49, 1.018, 0.18, 2.39, 0.056)
    b("Sage", -5.985, 0.482, 1.49, 0.014, 0.018, 2.32)
    for j in range(3):
        b("Sage", -6.945, 0.81, 0.71 + 0.78 * j, 0.145, 0.54, 0.751, 0.05)
    # Keep the passage by the doorway clear of the waiting bench.
    b("Timber", -2.67, 0.47, 2.66, 1.68, 0.095, 0.52)
    b("Walnut", -2.67, 0.76, 2.89, 1.68, 0.54, 0.079)
    for x in (-3.32, -2.02):
        b("Walnut", x, 0.22, 2.66, 0.15, 0.44, 0.43)


def seats(a):
    b = a.box
    for z in (4.95, 6.80, 8.65):
        for side in (-1, 1):
            for i in range(4):
                x = side * (1.47 + 0.85 * i)
                b("SteelDark", x, 0.18, z, 0.21, 0.36, 0.26)
                b("Steel", x, 0.037, z, 0.43, 0.074, 0.42)
                b("Walnut", x, 0.384, z, 0.74, 0.108, 0.56)
                b("Velvet", x, 0.46, z + 0.046, 0.69, 0.105, 0.48, 0.029)
                b("Walnut", x, 0.72, z - 0.245, 0.73, 0.73, 0.092, 0.039)
                b("Velvet", x, 0.81, z - 0.173, 0.66, 0.52, 0.092, 0.039)
                b("Gilt", x, 1.006, z - 0.296, 0.158, 0.076, 0.012)
            for j in range(5):
                x = side * (1.045 + 0.85 * j)
                b("Walnut", x, 0.654, z, 0.113, 0.075, 0.59)
                b("SteelDark", x, 0.455, z - 0.042, 0.066, 0.33, 0.28)
                b("SteelDark", x, 0.16, z, 0.068, 0.32, 0.16)


def curtain(a, x0, x1, y0, y1, z, waves):
    # Closed pleats with a scalloped hem and a smaller amplitude at the track.
    count = waves * 8 + 1
    vertices = []
    for depth in (-0.027, 0.027):
        for level in (0, 0.034, 1):
            for j in range(count):
                u = j / (count - 1)
                phase = math.tau * u * waves
                vertices.append(
                    (
                        x0 + (x1 - x0) * u,
                        y0
                        + (y1 - y0) * level
                        + 0.047 * (1 - level) * math.cos(phase / 2),
                        z + depth + (0.117 - 0.038 * level) * math.sin(phase),
                    )
                )
    faces = []
    for k in (0, 1, 3, 4):
        for j in range(count - 1):
            i = k * count + j
            faces.append((i, i + 1, i + 1 + count, i + count))
    for k in (0, 2):
        for j in range(count - 1):
            i = k * count + j
            faces.append((i, i + 1, i + 1 + 3 * count, i + 3 * count))
    for i in (0, count - 1, count, 2 * count - 1):
        faces.append((i, i + count, i + 4 * count, i + 3 * count))
    a.group("Velvet").add(vertices, faces, port.ROPE)


def stage(a):
    b = a.box
    b("Walnut", 0, 0.37, 12.50, 14.6, 0.74, 4.20)
    for j in range(24):
        b("Boards", 0, 0.77, 10.4875 + 0.175 * j, 14.58, 0.06, 0.174, 0.005)
    for x in range(-5, 6):
        b("Timber", x, 0.38, 10.389, 0.91, 0.52, 0.045)
        b("Walnut", x, 0.38, 10.357, 0.83, 0.44, 0.038)
    for side in (-1, 1):
        for j in range(5):
            h = 0.16 * (j + 1)
            b("Boards", side * 6.20, h * 0.5, 9.14 + 0.28 * j, 1.40, h, 0.28, 0.012)
            b("Gilt", side * 6.20, h - 0.031, 8.999 + 0.28 * j, 1.38, 0.029, 0.014)
        b("Olive", side * 6.17, 3.78, 11.88, 2.22, 6, 0.27)
        for dx, width, key in (
            (5.05, 0.33, "Ivory"),
            (5.29, 0.12, "Gilt"),
            (4.85, 0.08, "Gilt"),
        ):
            b(key, side * dx, 3.24, 11.68, width, 4.91, 0.31)
        for y, w, h in (
            (1.08, 0.73, 0.57),
            (1.43, 0.78, 0.13),
            (5.39, 0.67, 0.26),
            (5.63, 0.91, 0.22),
        ):
            b("Ivory", side * 5.10, y, 11.59, w, h, 0.52)
        curtain(a, side * 3.28, side * 5.04, 0.875, 5.9, 11.91, 5)
        b("Cloth", side * 5.61, 3.38, 13.24, 3.31, 5.16, 0.095)
        for x in (1.4, 2.98):
            b("Hem", side * x, 0.802, 12.65, 0.28, 0.004, 0.034, 0.001)
            b("Hem", side * x, 0.803, 12.74, 0.032, 0.005, 0.17, 0.001)
    b("Olive", 0, 6.2, 11.88, 10.19, 1.25, 0.27)
    curtain(a, -5.04, 5.04, 4.98, 5.86, 11.74, 27)
    for y, h, d, key in (
        (5.67, 0.14, 0.39, "Gilt"),
        (5.87, 0.24, 0.51, "Ivory"),
        (6.09, 0.14, 0.62, "Ivory"),
    ):
        b(key, 0, y, 11.66, 11.35, h, d)
    b("Cloth", 0, 3.63, 14.55, 14.6, 5.74, 0.094)
    # Disused flats and their timber stays.
    for x, height in ((-2.96, 2.45), (-1.77, 1.76)):
        b("Shade", x, 0.8 + height / 2, 13.91, 1.16, height, 0.084)
        for dx in (-0.53, 0.53):
            b("Timber", x + dx, 0.8 + height / 2, 13.83, 0.075, height, 0.085)
        a.rod(
            "Timber", (x - 0.53, 0.86, 13.82), (x + 0.53, height + 0.74, 13.82), 0.041
        )
        a.rod("Timber", (x, 0.81, 14.43), (x, 1.98, 13.93), 0.054)
    a.rod("SteelDark", (-7.28, 5.35, 9.7), (7.28, 5.35, 9.7), 0.064)
    for x in (-3.9, -1.95, 0, 1.95, 3.9):
        b("SteelDark", x, 5.17, 9.7, 0.065, 0.37, 0.072)
        a.rod("SteelDark", (x, 5.15, 9.62), (x, 4.78, 9.96), 0.155, 10, 0.25)
        a.rod("LampStage" if x == 0 else "Pane", (x, 4.78, 9.96), (x, 4.76, 9.98), 0.17, 12)


def interior():
    a = House("TheaterInterior")
    b = a.box
    foyer(a)
    b("Boards", 0, -0.125, 8.8, 14.6, 0.23, 11.6)
    b("Runner", 0, -0.004, 6.675, 1.94, 0.014, 7.35, 0.002)
    b("Ivory", 0, 6.89, 8.8, 14.83, 0.20, 11.9)
    b("Olive", 0, 4.96, 3.045, 14.6, 3.67, 0.22)
    b("Olive", 0, 3.41, 14.71, 14.8, 6.82, 0.22)
    for side in (-1, 1):
        b("Olive", side * 7.39, 3.395, 7.32, 0.2, 6.79, 14.86)
        b("Hem", side * 0.86, 0.004, 6.675, 0.04, 0.004, 7.35, 0.001)
        b("Walnut", side * 7.26, 0.60, 7.27, 0.09, 1.21, 14.56)
        b("Timber", side * 7.21, 1.22, 7.27, 0.18, 0.10, 14.56)
        for j in range(7):
            z = 3.84 + j * 1.05
            b("Timber", side * 7.21, 0.62, z, 0.034, 0.86, 0.90)
            b("Walnut", side * 7.18, 0.62, z, 0.038, 0.75, 0.79)
        for y, w, h in (
            (5.7, 0.24, 0.14),
            (6.34, 0.32, 0.28),
            (6.58, 0.52, 0.22),
            (6.73, 0.68, 0.10),
        ):
            b("Ivory", side * 7.25, y, 8.9, w, h, 11.52)
        for lamp, z in (("LampRear", 4.36), ("LampMiddle", 7.04), ("LampFront", 9.72)):
            b("Stucco", side * 7.21, 3.49, z, 0.20, 4.49, 0.48)
            b("Gilt", side * 7.08, 2.74, z, 0.12, 0.63, 0.18)
            a.rod("Gilt", (side * 7.08, 2.5, z), (side * 6.83, 2.64, z), 0.036)
            a.rod(
                lamp, (side * 6.83, 2.63, z), (side * 6.83, 2.96, z), 0.09, 8, 0.171
            )
    seats(a)
    stage(a)
    a.rod("Gilt", (0, 4.75, 6.35), (0, 6.87, 6.35), 0.039)
    a.rod("Ivory", (0, 6.61, 6.35), (0, 6.83, 6.35), 0.65, 24, 1.32)
    a.rod("Gilt", (0, 4.59, 6.35), (0, 5.05, 6.35), 0.17, 12, 0.38)
    port.ring(a.group("Gilt"), (0, 4.88, 6.35), 1.21, 0.047, port.METAL, steps=24)
    for k in range(10):
        x, z = (
            1.21 * math.cos(k * math.tau / 10),
            1.21 * math.sin(k * math.tau / 10) + 6.35,
        )
        a.rod("Gilt", (0, 4.76, 6.35), (x, 4.89, z), 0.032)
        a.rod("LampChandelier", (x, 4.89, z), (x, 5.17, z), 0.107, 8, 0.186)
    return a.finish()


def traveller():
    a = House("TheaterCurtain")
    # Double-sided velvet. Subdivide along the drop for the hanging cloth solver.
    vertices, faces = [], []
    stride = 19 * 8 + 1
    for row in range(25):
        v = row / 24
        for j in range(stride):
            u = j / (stride - 1)
            phase = math.tau * j / 8
            depth = (0.038 - 0.011 * v) * math.sin(
                phase + 0.34 * math.sin(phase / 3 + v * 4) * (1 - v)
            )
            vertices.append((3.4 * u, 4.75 * v, depth))
            if row and j:
                i = len(vertices) - 1
                faces.append((i - stride - 1, i - stride, i, i - 1))
    a.group("Velvet").add(vertices, faces, port.ROPE, solid=False)
    return a.finish()


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument(
        "--model-dir", type=Path, default=ROOT / "Assets/Resources/City/Theater"
    )
    parser.add_argument("--validate-only", action="store_true")
    parser.add_argument("--curtain", action="store_true")
    parser.add_argument("--interior", action="store_true")
    args = parser.parse_args(sys.argv[sys.argv.index("--") + 1 :])
    args.model_dir.mkdir(parents=True, exist_ok=True)
    models = (traveller,) if args.curtain else (exterior, interior, traveller)
    for make in ((interior,) if args.interior else models):
        port.base.reset()
        first = port.describe(make())
        port.base.reset()
        root = make()
        metrics = port.describe(root)
        assert metrics == first and 0 < metrics["triangles"] < 85000
        width = metrics["bounds_max"][0] - metrics["bounds_min"][0]
        assert 3.39 < width < 3.41 if make is traveller else 14.7 < width < 16
        path = args.model_dir / (root.name + ".json")
        print(
            root.name,
            metrics["triangles"],
            metrics["bounds_min"],
            metrics["bounds_max"],
        )
        if args.validate_only:
            assert json.loads(path.read_text()) == metrics
        else:
            port.base.export(root, path.with_suffix(".fbx"))
            path.write_text(json.dumps(metrics, indent=2) + "\n")


if __name__ == "__main__":
    main()
