"""Metric layout, fixtures and collision of the offices, in entrance-facing metres.
X to the right on entry, Z into the building. The clock wing extends towards the street.
"""

import importlib.util
import json
import math
from collections import deque
from pathlib import Path

spec = importlib.util.spec_from_file_location(
    "hall_kit", Path(__file__).with_name("build-theater-3d-model.py")
)
kit = importlib.util.module_from_spec(spec)
spec.loader.exec_module(kit)
port = kit.port
STOREYS = [0, 4.28, 7.46, 10.64, 13.82, 17.0]
# The entrance ceiling and the first landing share one slab, with separate
# finishes below and above. Their exposed upper faces must never coincide.
ENTRY_CEILING = 3.99
ENTRY_SLAB_JOINT = ENTRY_CEILING + 0.05
HEADINGS = [
    "ПРИЁМНАЯ",
    "УЧЁТ ЗАСТРАХОВАННЫХ",
    "АДРЕСНОЕ БЮРО",
    "ДВИЖЕНИЕ ЛИЧНЫХ ДЕЛ",
    "АРХИВ",
    "ПОДТВЕРЖДЕНИЕ СВЕДЕНИЙ",
]
kit.FINISH.update(
    Glass="SteelLight",
    Sky="SteelDark",
    Enamel="Steel",
    Linoleum="Concrete",
    Green="Plaster",
    Cream="Plaster",
    Rust="SteelRust",
    File="Fabric",
    Red="Steel",
    Strips="Steel",
    Felt="Fabric",
)


class Interior(kit.House):
    def slab(self, key, x, y, z, w, h, d):
        self.group(key).box((x, y, z), (w, h, d), port.CONCRETE)

    def ring(self, key, pos, radius, wire):
        port.ring(self.group(key), pos, radius, wire, port.METAL, (0, 0, 1), 20)


def chair(a, x, z):
    b = a.box
    for side in (-0.26, 0.26):
        b("SteelDark", x + side, 0.23, z - 0.18, 0.036, 0.46, 0.036)
        b("SteelDark", x + side, 0.45, z + 0.21, 0.036, 0.9, 0.036)
        b("Steel", x + side, 0.395, z, 0.04, 0.042, 0.47)
    b("Walnut", x, 0.43, z, 0.57, 0.054, 0.48)
    b("Boards", x, 0.79, z + 0.23, 0.56, 0.21, 0.045)
    for dx in (-0.24, 0.24):
        a.slab("Steel", x + dx, 0.79, z + 0.204, 0.018, 0.018, 0.009)


def files(a, x, y, z, n):
    for i in range(n):
        h = 0.26 + 0.012 * ((i * 7) % 5)
        x0 = x + i * 0.077
        a.slab(
            ("File", "Olive", "Boards", "Sage", "Linen")[(i + int(x * 6)) % 5],
            x0,
            y + h / 2,
            z,
            0.073,
            h,
            0.226,
        )
        a.slab("Paper", x0, y + 0.18, z - 0.115, 0.056, 0.085, 0.007)
        a.slab("Ink", x0, y + 0.055, z - 0.115, 0.021, 0.019, 0.007)


def phone(a, x, y, z, *, receiver=True):
    a.box("Ink", x, y + 0.044, z, 0.184, 0.086, 0.162)
    a.box("SteelDark", x, y + 0.094, z - 0.034, 0.086, 0.02, 0.080)
    a.ring("Gilt", (x, y + 0.051, z - 0.084), 0.028, 0.005)
    if receiver:
        docked_receiver(a, x, y, z)
    for i in range(7):
        a.rod(
            "Ink",
            (x + 0.114 + i * 0.011, y + 0.014, z + 0.04),
            (x + 0.13 + i * 0.011, y + 0.014, z + 0.07),
            0.006,
            5,
        )


def docked_receiver(a, x, y, z):
    a.rod("Ink", (x - 0.085, y + 0.14, z), (x + 0.085, y + 0.14, z), 0.022, 12)
    for dx in (-0.085, 0.085):
        a.box("Ink", x + dx, y + 0.123, z, 0.055, 0.073, 0.061)


def desk():
    a = Interior("OfficeDesk")
    b = a.box
    b("Walnut", 0, 0.742, 0, 1.64, 0.07, 0.78)
    b("Boards", 0, 0.737, -0.388, 1.61, 0.037, 0.012, 0.003)
    b("Walnut", 0, 0.48, -0.34, 1.50, 0.45, 0.049)
    for x in (-0.729, 0.729):
        b("Walnut", x, 0.36, 0, 0.061, 0.70, 0.69)
        b("SteelDark", x, 0.031, 0, 0.067, 0.062, 0.70)
    for y in (0.23, 0.42, 0.61):
        b("Boards", -0.50, y, 0.035, 0.38, 0.179, 0.64)
        b("Steel", -0.50, y, 0.361, 0.097, 0.025, 0.024, 0.005)
    b("Felt", 0.02, 0.782, 0.118, 0.58, 0.01, 0.46)
    b("Paper", 0.02, 0.791, 0.181, 0.23, 0.009, 0.307)
    for i in range(8):
        a.slab(
            "Strips",
            0.02,
            0.796,
            0.10 + 0.021 * i,
            0.169 if i % 3 else 0.09,
            0.001,
            0.003,
        )
    b("Enamel", 0, 0.883, -0.31, 0.70, 0.195, 0.034)
    b("Paper", 0, 0.882, -0.329, 0.673, 0.161, 0.007, 0.003)
    for x in (-0.282, 0.282):
        b("Gilt", x, 0.803, -0.31, 0.041, 0.05, 0.113)
    files(a, -0.70, 0.777, -0.123, 4)
    phone(a, 0.512, 0.777, 0.02, receiver=False)
    chair(a, 0, 0.734)
    return a


def button():
    a = Interior("OfficeKey")
    a.rod("Ink", (0, 0, 0), (0, 0, 0.033), 0.055, 16)
    a.rod("SteelDark", (0, 0, -0.004), (0, 0, 0), 0.042, 16)
    return a


def hand_prop(name):
    a = Interior(name)
    if name == "OfficeStamp":
        a.box("Ink", 0, -0.042, 0, 0.078, 0.027, 0.045)
        a.rod("Walnut", (0, -0.03, 0), (0, 0.042, 0), 0.022, 12)
        a.rod("Walnut", (0, 0.042, 0), (0, 0.049, 0), 0.024, 12, 0.018)
    elif name == "OfficePen":
        # The origin is the nib. The shaft is aligned to the pinch on the hand.
        a.rod("Gilt", (0, 0, 0), (0, 0.014, 0), 0.001, 8, 0.0075)
        a.rod("Ink", (0, 0.014, 0), (0, 0.155, 0), 0.0075, 10)
        a.rod("Gilt", (0, 0.124, 0), (0, 0.128, 0), 0.008, 10)
    elif name == "OfficeReceiver":
        a.rod("Ink", (0, -0.085, 0), (0, 0.085, 0), 0.022, 12)
        for y in (-0.085, 0.085):
            a.box("Ink", 0.017, y, 0, 0.073, 0.055, 0.061)
    else:
        a.box("File", 0, 0, 0, 0.235, 0.314, 0.025)
        a.box("Paper", 0, 0.025, -0.014, 0.134, 0.075, 0.004)
        a.box("Linen", 0, 0, -0.017, 0.008, 0.31, 0.004)
    return a


class Floor(Interior):
    def __init__(self, n):
        super().__init__("CityHallVestibule" if not n else f"Office{n}")
        self.n = n
        self.h = ENTRY_CEILING if n == 0 else 2.85 if n < 5 else 2.55
        self.plan = {
            "y": STOREYS[n],
            "name": self.root.name,
            "solids": [],
            "signs": [],
            "desks": [],
            "seats": [],
            "lights": [],
        }
        self.boxes = self.plan["solids"]

    def solid(self, x, y, z, w, h, d):
        self.boxes.append({"x": x, "y": y, "z": z, "w": w, "h": h, "d": d})

    def fixture(self, key, x, y, z, w, h, d):
        self.box(key, x, y, z, w, h, d)
        self.solid(x, y, z, w, h, d)

    def sign(self, text, x, y, z, w=0.85, h=0.19, side=0):
        self.plan["signs"].append(
            {"text": text, "x": x, "y": y, "z": z, "w": w, "h": h, "side": side}
        )

    def plate(self, text, x, y, z, w=0.88, h=0.20, side=0, support=0.074):
        # Start at the supporting wall's centreline. TMP faces local -Z.
        # Use the same cardinal normal for the slab and its lettering: sin(pi)
        # is nonzero in floating point, so it cannot select the long edge.
        nx, nz = {0: (0, -1), 90: (-1, 0), 180: (0, 1), -90: (1, 0)}[side]
        depth = 0.024
        centre = support + depth / 2
        self.box(
            "Enamel",
            x + centre * nx,
            y,
            z + centre * nz,
            depth if nx else w,
            h,
            w if nx else depth,
            0.006,
        )
        face = support + depth + 0.003
        self.sign(text, x + face * nx, y, z + face * nz, w * 0.95, h * 0.84, side)

    def lamp(self, x, z, w=1.24, *, stair_link=0):
        h = self.h
        self.box("Steel", x, h - 0.065, z, w, 0.13, 0.316)
        self.box("LampTube", x, h - 0.133, z, w - 0.12, 0.045, 0.23)
        light = {"x": x, "y": h - 0.17, "z": z}
        if stair_link:
            light["stairLink"] = stair_link
        self.plan["lights"].append(light)

    def wall(self, x1, z1, x2, z2, kind="wall"):
        # Partitions are closed at the head even over a clear door opening.
        assert (x1 == x2) != (z1 == z2)
        x, z = (x1 + x2) / 2, (z1 + z2) / 2
        w, d = abs(x2 - x1), abs(z2 - z1)
        length = w + d
        h = self.h

        def band(key, y, t, depth, soft=True):
            (self.box if soft else self.slab)(key, x, y, z, w or depth, t, d or depth)

        if kind == "door":
            band("Walnut", 2.17, 0.092, 0.197)
            band("Cream", (h + 2.22) / 2, h - 2.22, 0.145)
            for dx, dz in ((x1, z1), (x2, z2)):
                self.box(
                    "Walnut",
                    dx,
                    1.073,
                    dz,
                    0.086 if w else 0.194,
                    2.147,
                    0.194 if w else 0.086,
                )
            self.solid(x, (h + 2.125) / 2, z, w or 0.18, h - 2.125, d or 0.18)
            return
        self.solid(x, h / 2, z, w or 0.17, h, d or 0.17)
        band("Walnut" if kind == "wood" else "Green", 0.61, 1.22, 0.148)
        band("SteelDark", 0.08, 0.155, 0.172)
        band("Boards" if kind == "wood" else "Strips", 1.22, 0.048, 0.17)
        if kind == "glass":
            band("Glass", 1.744, 1.008, 0.04, False)
            for i in range(1, math.ceil(length / 1.32)):
                t = i / math.ceil(length / 1.32)
                self.box(
                    "Steel",
                    x1 + (x2 - x1) * t,
                    1.747,
                    z1 + (z2 - z1) * t,
                    0.047,
                    1.014,
                    0.065,
                )
            band("SteelDark", 2.261, 0.055, 0.159)
            band("Cream", (2.285 + h) / 2, h - 2.285, 0.148)
        else:
            band(
                "Boards" if kind == "wood" else "Cream", (1.24 + h) / 2, h - 1.24, 0.148
            )
            if kind == "wood":
                for i in range(1, math.ceil(length / 1.1)):
                    t = i / math.ceil(length / 1.1)
                    self.slab(
                        "Walnut",
                        x1 + (x2 - x1) * t,
                        h / 2,
                        z1 + (z2 - z1) * t,
                        0.026 if w else 0.158,
                        h - 0.02,
                        0.158 if w else 0.026,
                    )
        band("Strips", h - 0.044, 0.081, 0.164)

    def slot(self, x, z, label, side=0):
        self.wall(x - 0.68, z, x + 0.68, z, "door")
        self.plate(label, x, 2.39, z, 1.16, 0.234, side, support=0.0725)

    def work(self, id, x, z):
        # The same assignment drives the hand animation and the phone cradle.
        job = id % 3
        if id in (6, 13, 20):
            job = 0
        elif id in (23, 29):
            job = 1
        if job != 2:
            docked_receiver(self, x + 0.512, 0.777, z + 0.02)
        self.plan["desks"].append({"id": id, "x": x, "z": z, "job": job})
        self.solid(x, 0.39, z, 1.64, 0.78, 0.78)
        self.solid(x, 0.67, z + 0.77, 0.61, 1.34, 0.69)
        self.boxes[-1]["owner"] = id + 1
        self.sign("@" + str(id), x, 0.882, z - 0.3355, 0.643, 0.144)

    def seat(self, id, x, z):
        chair(self, x, z)
        self.solid(x, 0.65, z - 0.16, 0.60, 1.30, 0.90)
        self.plan["seats"].append({"id": id, "x": x, "z": z})

    def cabinet(self, x, z, count=2):
        for j in range(count):
            xx = x + j * 0.549
            self.fixture("Steel", xx, 0.939, z, 0.544, 1.878, 0.62)
            self.box("SteelDark", xx, 0.071, z - 0.005, 0.547, 0.142, 0.632)
            for i in range(6):
                y = 0.282 + 0.286 * i
                self.box("Strips", xx, y, z - 0.317, 0.519, 0.271, 0.024, 0.005)
                self.slab("Paper", xx, y + 0.05, z - 0.334, 0.136, 0.063, 0.011)
                self.box(
                    "SteelDark", xx, y - 0.036, z - 0.345, 0.147, 0.026, 0.048, 0.006
                )
            if not j % 3:
                files(self, xx - 0.18, 1.88, z, 5)

    def shelf(self, x, z, l):
        self.solid(x + l / 2, 1.1, z, l, 2.2, 0.54)
        b = self.slab
        sections = round(l / 1.04)
        for j in range(sections + 1):
            for k in (-0.237, 0.237):
                b("Steel", x + l * j / sections, 1.11, z + k, 0.046, 2.22, 0.045)
        for i in range(6):
            h = 0.115 + i * 0.407
            self.box("Strips", x + l / 2, h, z, l, 0.044, 0.535)
            if i == 5:
                continue
            for j in range(sections):
                width = l / sections
                u = x + (j + 0.5) * width
                for k in range(3):
                    t = (j * 5 + i * 12 + k * 7 + int(z * 22)) % 11
                    xx = u + (k - 1) * width / 3.3
                    if t == 0:
                        continue
                    if t == 1:
                        files(self, xx - 0.079, h + 0.024, z - 0.10, 3)
                        continue
                    ht = 0.216 + 0.011 * t
                    b(
                        ("File", "Boards", "Linen", "Sage", "Olive")[t % 5],
                        xx,
                        h + ht / 2 + 0.022,
                        z,
                        width * 0.273,
                        ht,
                        0.455,
                    )
                    b("Walnut", xx, h + ht + 0.025, z, width * 0.289, 0.028, 0.474)
                    for s in (-1, 1):
                        b("Paper", xx, h + 0.157, z + s * 0.231, 0.16, 0.068, 0.009)
                        b("Ink", xx, h + 0.203, z + s * 0.231, 0.067, 0.014, 0.01)

    def stairs(self):
        # Stacked straight flights in the narrow entrance core.
        n = self.n
        if n == 5:
            return
        rise = STOREYS[n + 1] - STOREYS[n]
        # The landing slab is also the ceiling visible from the flight below.
        # Keep it in the same shell as its last tread and destination plate.
        self.fixture("Linoleum", 0, rise - 0.165, 10.755, 2.4, 0.33, 2.71)
        count = 24 if not n else 18
        for i in range(count):
            depth = 6.90 / count
            y = rise * (i + 1) / count
            z = 2.50 + depth * (i + 0.5)
            self.box("Concrete", 0, y - 0.146, z, 2.39, 0.292, depth + 0.002, 0.009)
            self.slab("Strips", 0, y - 0.015, z - depth * 0.5, 2.38, 0.028, 0.04)
        for x in (-1.068, 1.068):
            self.rod("Walnut", (x, 0.91, 2.50), (x, rise + 0.91, 9.4), 0.046, 10)
            for i in range(6):
                t = i / 5
                self.rod(
                    "SteelDark",
                    (x, 0.91 + rise * t, 2.5 + 6.90 * t),
                    (x * 1.124, 0.81 + rise * t, 2.5 + 6.90 * t),
                    0.022,
                )
        self.plate(
            str(n + 1) + "   " + HEADINGS[n + 1], 0, rise + 1.63, 12.10, 2.22, 0.293
        )

    def shell(self):
        n = self.n
        self.stairs()
        if n == 0:
            self.fixture("Tile", 0, -0.105, 5.37, 2.61, 0.21, 10.88)
            self.fixture(
                "Cream", 0, (ENTRY_CEILING + ENTRY_SLAB_JOINT) / 2, 1.24,
                2.53, ENTRY_SLAB_JOINT - ENTRY_CEILING, 2.52,
            )
            for x in (-1.265, 1.265):
                self.wall(x, 0, x, 10.82)
                self.wall(math.copysign(0.79, x), 0, x, 0)
            self.wall(0 - 1.23, 10.80, 1.23, 10.80)
            self.solid(0, 1.24, 0.02, 1.55, 2.48, 0.17)
            self.box("SteelDark", 0, 1.19, 0.02, 1.4, 2.38, 0.115)
            self.box("Steel", 0, 1.25, 0.083, 1.25, 2.19, 0.035)
            for edge in (-0.75, 0.75):
                self.box("SteelDark", edge, 1.23, 0.02, 0.095, 2.46, 0.20)
            self.box("SteelDark", 0, 2.44, 0.02, 1.59, 0.10, 0.20)
            self.box("Cream", 0, 3.21, 0, 1.57, 1.56, 0.151)
            for y in (0.91, 1.19):
                self.rod("SteelLight", (0.45, y, 0.09), (0.45, y, 0.18), 0.026)
            self.rod("SteelLight", (0.45, 0.91, 0.18), (0.45, 1.19, 0.18), 0.027)
            self.box("Rubber", 0, 0.009, 1.22, 1.79, 0.018, 1.62)
            for i in range(32):
                self.slab("Ink", 0, 0.019, 0.46 + 0.049 * i, 1.73, 0.007, 0.019)
            self.lamp(0, 1.9)
            self.plate("ПРИЁМНАЯ", 1.265, 1.56, 1.62, 1.34, 0.23, 90)
            return
        for x, z, w, d, thickness in (
            (8.35, 6.3, 14.30, 11.62, 0.33),
            (11.83, -2.69, 7.34, 6.36, 0.33),
            (0, 1.495, 2.4, 2.01, STOREYS[1] - ENTRY_SLAB_JOINT if n == 1 else 0.33),
        ):
            self.fixture("Linoleum", x, -thickness / 2, z, w, thickness, d)
            if n == 5 and x != 0:
                self.fixture("Cream", x, self.h + 0.056, z, w, 0.112, d)
        if n == 5:
            self.fixture("Cream", 0, self.h + 0.056, 6.3, 2.4, 0.112, 11.62)
        for i in range(-5, 12):
            self.slab(
                "Strips",
                11.84 if i <= 0 else 8.35,
                0.0006,
                i,
                7.25 if i <= 0 else 14.2,
                0.0012,
                0.007,
            )
        for x1, z1, x2, z2 in (
            (-1.22, 0.50, -1.22, 12.10),
            (-1.22, 0.50, 8.16, 0.50),
            (8.16, -5.87, 8.16, 0.50),
            (8.16, -5.87, 15.5, -5.87),
            (15.5, -5.87, 15.5, 12.1),
            (-1.22, 12.1, 15.5, 12.1),
        ):
            self.wall(x1, z1, x2, z2)
        self.wall(1.2, 2.49, 1.2, 9.43)
        self.plate("ВЫХОД   " + str(n), 0.0, 1.59, 0.50, 1.34, 0.26, 180)
        self.plate(str(n), 1.2, 1.66, 2.96, 0.47, 0.46, -90)
        if n == 5:
            # A suspended ceiling on the blind upper storey.
            for j in range(-5, 12):
                self.slab(
                    "Steel",
                    11.82 if j <= 0 else 8.33,
                    self.h - 0.017,
                    j,
                    7.31 if j <= 0 else 14.27,
                    0.035,
                    0.026,
                )
            for j in range(2, 16):
                self.slab(
                    "Steel",
                    j,
                    self.h - 0.017,
                    6.3 if j < 9 else 3.11,
                    0.03,
                    0.034,
                    11.59 if j < 9 else 17.94,
                )
        self.lamp(0, 1.42, stair_link=1 if n < 5 else 0)
        self.lamp(0, 10.63, stair_link=-1)
        if n == 5:
            for z in (5.21, 10.45):
                self.box("Strips", 1.314, 2.117, z, 0.068, 0.39, 0.641)
                for k in range(9):
                    self.slab("Ink", 1.355, 1.98 + 0.034 * k, z, 0.02, 0.019, 0.52)
        for x in (4.5, 9.76, 13.65):
            for z in (2.17, 5.83, 9.67):
                self.lamp(x, z)
        for z in (-4.34, -1.34):
            for x in (9.8, 13.55):
                self.lamp(x, z)

    def windows(self):
        n = self.n
        if n == 5:
            return
        bays = (2.62, 4.94, 7.26) if n == 1 else (2.32, 4.64, 6.60)
        for x in (*bays, 9.58, 11.9, 14.22):
            for z, s in [(12.0, -1), (-5.77 if x > 8 else 0.60, 1)]:
                # Leave a blind bay where a partition would split the glazing.
                if any(
                    wall["h"] == self.h
                    and wall["d"] > 0.2
                    and abs(wall["x"] - x) < wall["w"] / 2 + 0.87
                    and abs(wall["z"] - z) < wall["d"] / 2 + 0.19
                    for wall in self.boxes
                ):
                    continue
                self.slab("Sky", x, 1.677, z, 1.59, 1.392, 0.038)
                for dx in (-0.812, 0, 0.812):
                    self.box("Strips", x + dx, 1.68, z + s * 0.023, 0.057, 1.47, 0.084)
                for y in (0.967, 2.012, 2.387):
                    self.box("Steel", x, y, z + s * 0.028, 1.68, 0.053, 0.093)
                self.box("Ivory", x, 0.905, z + s * 0.06, 1.74, 0.075, 0.24)
                if n >= 3:
                    for k in range(3 if n == 3 else 9):
                        self.slab(
                            "Strips",
                            x,
                            2.29 - k * 0.132,
                            z + s * 0.09,
                            1.583,
                            0.115,
                            0.023,
                        )

    def reception(self):
        # The booth abuts the back wall. The two windows really share a clerk.
        b, r = self.box, self.rod
        self.wall(3.06, 9.87, 3.06, 12.04)
        self.wall(6.96, 9.87, 6.96, 12.04)
        self.fixture("Walnut", 5, 0.478, 10.28, 3.89, 0.956, 0.728)
        b("Boards", 5, 0.979, 10.28, 3.93, 0.081, 0.81)
        b("SteelDark", 5, 0.112, 9.904, 3.84, 0.175, 0.048)
        self.solid(5, 1.895, 10.288, 3.84, 1.81, 0.096)
        self.boxes[-1]["glazing"] = True
        for x in (3.12, 5, 6.88):
            b("SteelDark", x, 1.88, 10.28, 0.129, 1.85, 0.16)
            b("Steel", x, 1.82, 10.19, 0.055, 1.56, 0.032)
            for y in (1.12, 1.74, 2.50):
                r("Gilt", (x, y, 10.168), (x, y, 10.179), 0.014, 6)
        b("SteelDark", 5, 1.064, 10.28, 3.85, 0.088, 0.177)
        b("Enamel", 5, 2.643, 10.28, 3.85, 0.407, 0.19)
        b("Steel", 5, 2.449, 10.28, 3.87, 0.082, 0.216)
        for i, x in enumerate((4.2, 5.8)):
            pane = 4.06 + i * 1.88
            self.slab("Glass", pane, 1.753, 10.28, 1.781, 1.312, 0.053)
            for side in (-1, 1):
                b("Rubber", pane + side * 0.856, 1.753, 10.23, 0.043, 1.322, 0.055)
                b("Steel", pane, 1.753 + side * 0.632, 10.225, 1.739, 0.047, 0.046)
                for h in (1.215, 2.29):
                    b(
                        "Steel",
                        pane + side * 0.787,
                        h,
                        10.242,
                        0.123,
                        0.117,
                        0.041,
                        0.009,
                    )
                    r(
                        "SteelDark",
                        (pane + side * 0.785, h, 10.206),
                        (pane + side * 0.785, h, 10.234),
                        0.022,
                        6,
                    )
            # The extra laminated band sits in the channel just above the document tray.
            self.slab("Glass", pane, 1.213, 10.228, 1.504, 0.181, 0.022)
            b("SteelDark", x + 0.216, 1.05, 10.586, 0.195, 0.062, 0.118)
            r("Red", (x + 0.216, 1.08, 10.61), (x + 0.216, 1.10, 10.61), 0.034, 10)
            self.plate(
                ("1   СПРАВКИ", "2   ВЫДАЧА")[i],
                x,
                2.648,
                10.28,
                1.39,
                0.26,
                support=0.095,
            )
            # Document tray, microphone grill, button and status light.
            b("SteelDark", x - 0.268, 1.035, 10.08, 0.445, 0.036, 0.366)
            b("Steel", x - 0.268, 1.054, 10.08, 0.409, 0.012, 0.335)
            b("Ink", x - 0.268, 1.087, 10.178, 0.392, 0.064, 0.028)
            b("Strips", x + 0.22, 1.234, 10.127, 0.326, 0.425, 0.235)
            r("Steel", (x + 0.22, 1.341, 9.982), (x + 0.22, 1.341, 10.024), 0.103, 20)
            r("Ink", (x + 0.22, 1.341, 9.979), (x + 0.22, 1.341, 9.983), 0.087, 20)
            for j in range(-4, 5):
                self.slab(
                    "Steel",
                    x + 0.22,
                    1.341 + j * 0.017,
                    9.976,
                    2 * math.sqrt(0.086**2 - (j * 0.017) ** 2),
                    0.006,
                    0.009,
                )
            r("Ink", (x + 0.22, 1.137, 9.953), (x + 0.22, 1.137, 10.024), 0.068, 16)
            r("Red", (x + 0.328, 1.16, 9.993), (x + 0.328, 1.16, 10.019), 0.024, 10)
            r("Ink", (x + 0.325, 1.416, 10.119), (x + 0.43, 1.50, 10.17), 0.009)
            r("Ink", (x + 0.43, 1.50, 10.17), (x + 0.71, 1.49, 10.17), 0.009)
            r("Ink", (x + 0.71, 1.49, 10.17), (x + 0.71, 1.04, 10.17), 0.009)
            r("SteelDark", (x + 0.18, 1.01, 10.58), (x + 0.30, 1.42, 10.57), 0.013)
            r("Ink", (x + 0.30, 1.42, 10.57), (x + 0.30, 1.48, 10.66), 0.033)
        # Desk clock hands, local to the dial for cheap runtime rotation.
        self.cabinet(3.51, 11.60, 1)
        self.cabinet(6.49, 11.60, 1)
        files(self, 5.88, 1.022, 10.49, 6)
        phone(self, 3.6, 1.02, 10.49)
        b("Ivory", 5.38, 1.093, 10.535, 0.099, 0.142, 0.092)
        b("Walnut", 5.38, 1.167, 10.535, 0.083, 0.006, 0.078)
        b("Steel", 5, 2.786, 10.94, 2.82, 0.112, 0.33)
        b("LampDesk", 5, 2.723, 10.94, 2.66, 0.027, 0.258)
        # Noticeboard, uneven sheets held by pins, analogue clock.
        self.wall(3.61, 5.84, 7.77, 5.84)
        b("Walnut", 5.21, 1.55, 5.939, 2.42, 1.32, 0.075)
        b("Boards", 5.21, 1.55, 5.984, 2.31, 1.207, 0.027)
        for j in range(8):
            x = 4.424 + j % 4 * 0.52
            y = 1.28 + 0.555 * (j // 4) + 0.018 * (j % 3)
            b("Ivory" if j % 3 else "Paper", x, y, 6.004, 0.399, 0.462, 0.008)
            b("Red", x, y + 0.18, 6.014, 0.016, 0.016, 0.012)
            for i in range(6):
                self.slab(
                    "Strips",
                    x,
                    y + 0.008 - 0.029 * i,
                    6.011,
                    0.267 - 0.03 * ((j + i) % 3),
                    0.007,
                    0.004,
                )
            self.sign(
                (
                    "ПРИЁМ",
                    "ЗАПИСЬ",
                    "СРОКИ",
                    "СПРАВКИ",
                    "ЗАЯВЛЕНИЯ",
                    "ВЫДАЧА",
                    "ОБРАЗЕЦ",
                    "СПИСКИ",
                )[j],
                x,
                y + 0.10,
                6.011,
                0.37,
                0.071,
                180,
            )
        r("Ink", (7, 1.87, 5.921), (7, 1.87, 6.052), 0.317, 32)
        r("Ivory", (7, 1.87, 6.05), (7, 1.87, 6.068), 0.287, 32)
        for i in range(12):
            ang = i * math.pi / 6
            self.slab(
                "Ink",
                7 + 0.251 * math.sin(ang),
                1.87 + 0.251 * math.cos(ang),
                6.072,
                0.022,
                0.024,
                0.01,
            )
        for key, length, width in (("Minute", 0.212, 0.016), ("Hour", 0.151, 0.026)):
            needle = Interior(key)
            needle.box("Ink", 0, length * 0.43, 0, width, length, 0.014)
            pivot = needle.finish()
            pivot.parent = self.root
            pivot.location = port.source((7, 1.87, 6.097 if key == "Minute" else 6.082))
        for x in (4.48, 5.24, 6.0):
            b("Walnut", x, 0.45, 6.45, 0.73, 0.079, 0.59)
            b("Walnut", x, 0.768, 6.17, 0.737, 0.32, 0.076)
            b("SteelDark", x, 0.216, 6.45, 0.102, 0.43, 0.26)
            b("Steel", x, 0.035, 6.45, 0.29, 0.067, 0.41)
        self.solid(5.24, 0.461, 6.45, 2.26, 0.922, 0.68)
        # Filling shelf, pen tether, bin, recycled forms.
        self.fixture("Boards", 6.99, 0.974, 7.045, 0.67, 0.083, 1.79)
        for z in (6.23, 7.84):
            b("Walnut", 6.99, 0.474, z, 0.55, 0.948, 0.07)
        self.solid(7, 0.46, 7.045, 0.60, 0.92, 1.74)
        b("Paper", 6.98, 1.028, 7.11, 0.292, 0.019, 0.213)
        r("Ink", (6.80, 1.042, 7.29), (6.95, 1.042, 7.31), 0.009)
        for j in range(18):
            r(
                "Steel",
                (6.94 + j * 0.016, 1.044, 7.31 + 0.008 * (j % 2)),
                (6.957 + j * 0.016, 1.044, 7.318 - 0.008 * (j % 2)),
                0.004,
                5,
            )
        r("SteelDark", (4, 0.01, 6.53), (4, 0.549, 6.53), 0.159, 10, 0.211)
        r("Ink", (4, 0.548, 6.53), (4, 0.553, 6.53), 0.191, 10)
        self.solid(4, 0.27, 6.53, 0.39, 0.54, 0.39)
        # Waiting side of the board. A radiator underneath the window.
        for i in range(17):
            b("Ivory", 3.42 + 0.12 * i, 0.43, 0.768, 0.098, 0.654, 0.154)
        for y in (0.212, 0.67):
            r("Strips", (3.18, y, 0.768), (5.62, y, 0.768), 0.03)
            r("Strips", (3.18, y, 0.768), (3.18, y, 0.53), 0.03)
        self.solid(4.4, 0.41, 0.767, 2.28, 0.82, 0.17)
        self.wall(7.77, 0.59, 7.77, 5.84, "glass")
        self.wall(7.77, 5.84, 7.77, 8.14)
        self.wall(7.77, 8.14, 7.77, 9.74, "door")
        self.wall(7.77, 9.74, 7.77, 12.02, "glass")
        self.plate("1   УЧЁТ", 7.77, 2.383, 8.94, 1.2, 0.253, 90, support=0.0725)
        for i in range(8):
            self.work(
                i, 9.97 if i % 2 == 0 else 13.68, (10.51, 6.33, 2.24, -2.98)[i // 2]
            )
        self.cabinet(4.528, 5.415, 5)
        self.cabinet(11.5, 11.66)
        for i, (x, z) in enumerate(
            ((4.02, 4.1), (4.88, 4.1), (11.68, 6.63), (12.50, 6.63), (9.11, -0.473))
        ):
            self.seat(30 + i, x, z)

    def addresses(self):
        # The old 204, the new wing and a shortened way back via the stair passage.
        self.wall(3.46, 8.06, 4.49, 8.06)
        self.slot(5.17, 8.06, "204")
        self.wall(5.85, 8.06, 9.90, 8.06)
        self.slot(10.58, 8.06, "203")
        self.wall(11.26, 8.06, 13.44, 8.06)
        self.slot(14.12, 8.06, "201")
        self.wall(14.80, 8.06, 15.42, 8.06)
        for x in (3.46, 7.68, 12.16):
            self.wall(x, 8.06, x, 12.02)
        self.plate("Круглов Б. П.", 3.956, 1.686, 8.06, 0.90, 0.19)
        self.plate("201 – 204", 3.46, 1.54, 9.81, 1.33, 0.184, 90)
        self.work(8, 5.31, 10.36)
        self.work(9, 9.93, 10.36)
        self.work(10, 13.85, 10.36)
        self.wall(3.46, 0.57, 3.46, 5.97)
        self.wall(3.46, 5.97, 4.15, 5.97)
        self.slot(4.83, 5.97, "207", 180)
        self.wall(5.51, 5.97, 8.05, 5.97)
        self.wall(8.05, 0.57, 8.05, 5.97)
        self.work(11, 6.47, 3.68)
        self.seat(35, 4.23, 4.14)
        self.seat(36, 6.97, 7.672)
        self.wall(10.27, 1.68, 10.27, 5.97, "glass")
        self.wall(10.27, 5.97, 12.184, 5.97)
        self.slot(12.864, 5.97, "208", 180)
        self.wall(13.544, 5.97, 15.41, 5.97)
        self.work(12, 13.46, 3.61)
        self.wall(8.23, -1.20, 12.76, -1.20)
        self.slot(13.44, -1.2, "204а", 180)
        self.wall(14.12, -1.20, 15.41, -1.20)
        self.work(13, 10.38, -2.87)
        self.cabinet(8.71, -1.64, 2)
        self.cabinet(10.92, 1.18, 3)
        self.cabinet(6.56, 11.62, 2)
        self.cabinet(14.56, 11.62, 1)

    def movement(self):
        self.wall(3.29, 7.64, 3.29, 11.99, "glass")
        self.wall(3.29, 7.64, 7.60, 7.64)
        self.wall(7.60, 7.64, 7.60, 9.73, "wood")
        self.wall(7.60, 9.73, 7.60, 11.27, "door")
        self.wall(7.60, 11.27, 7.60, 12.02)
        self.wall(3.29, 2.48, 3.29, 4.725)
        self.wall(3.29, 4.725, 3.29, 6.31, "door")
        self.wall(3.29, 6.31, 3.29, 7.64)
        self.plate("301", 3.29, 2.38, 5.51, 0.63, 0.22, 90, support=0.0725)
        self.work(14, 5.11, 6.19)
        self.work(20, 5.02, 10.56)
        self.wall(3.29, 2.48, 6.94, 2.48, "wood")
        self.slot(7.62, 2.48, "302", 180)
        self.wall(8.30, 2.48, 10.74, 2.48)
        self.wall(10.74, 2.48, 10.74, 6.49)
        self.work(15, 9.23, 5.83)
        self.seat(37, 6.49, 6.55)
        self.wall(3.29, 0.57, 3.29, 2.48)
        self.wall(8.22, -1.12, 9.46, -1.12)
        self.slot(10.14, -1.12, "303", 180)
        self.wall(10.82, -1.12, 11.96, -1.12)
        self.work(16, 9.50, -3.12)
        self.work(17, 13.18, -3.06)
        self.wall(13.48, 1.21, 15.43, 1.21, "wood")
        self.wall(11.96, -1.12, 11.96, 0.09, "glass")
        self.wall(7.60, 7.64, 12.84, 7.64, "glass")
        self.slot(13.52, 7.64, "305")
        self.wall(14.20, 7.64, 15.43, 7.64)
        self.wall(12.15, 7.64, 12.15, 9.55)
        self.work(18, 13.72, 5.09)
        self.work(19, 10.12, 10.72)
        self.seat(38, 14.78, 11.56)
        self.cabinet(8.097, 11.66, 2)
        self.cabinet(6.54, 11.68, 2)
        self.cabinet(14.29, 1.884, 2)
        self.wall(10.74, 0.085, 11.96, 0.085, "glass")
        self.wall(10.74, 0.085, 10.74, 2.48, "wood")
        self.cabinet(9.446, 1.87, 2)

    def archive(self):
        # Offset end bays form three interconnected aisles and blind storage pockets.
        for x, z, l in (
            (3.41, 10.02, 8.63),
            (5.18, 8.05, 10.18),
            (3.41, 6.09, 3.13),
            (8.37, 6.09, 4.92),
            (6.79, 4.16, 3.66),
            (12.12, 4.16, 3.23),
            (3.41, 2.22, 4.63),
            (10.01, 2.22, 3.64),
            (8.32, 0.24, 2.89),
            (13, 0.24, 2.27),
            (10.35, -1.63, 5.01),
        ):
            self.shelf(x, z, l)
        self.wall(3.41, 0.58, 3.41, 2.22)
        self.wall(3.41, 2.22, 3.41, 5.96)
        self.wall(3.41, 6.23, 3.41, 10.03)
        self.work(21, 14.34, 10.756)
        self.work(22, 5.04, 4.16)
        self.work(23, 12.71, -3.213)
        for x, z, label in (
            (6.20, 10.02, "А – Г"),
            (9.26, 8.05, "Д – И"),
            (11.68, 6.09, "К – О"),
            (8.82, 4.16, "П – С"),
            (11.6, 2.22, "Т – Ч"),
            (9.36, 0.24, "Ш – Я"),
        ):
            self.plate(label, x, 0.115 + 4 * 0.407, z, 0.78, 0.16, 180, support=0.2675)
        self.box("Walnut", 13.322, 0.806, -2.963, 0.16, 0.049, 0.153)
        self.rod("Gilt", (13.322, 0.808, -2.963), (13.322, 1.363, -2.963), 0.019)
        self.box("Enamel", 13.322, 1.35, -2.963, 0.346, 0.128, 0.178)
        self.box("LampDesk", 13.322, 1.28, -2.963, 0.304, 0.032, 0.148)
        self.plan["lights"].append({"id": 1, "x": 13.322, "y": 1.25, "z": -2.963})
        self.seat(39, 14.94, -2.48)
        self.cabinet(8.64, -1.016, 1)
        self.cabinet(14.59, -0.229, 1)

    def confirmation(self):
        # The window into 505 is at the landing. Only the other side has a door.
        self.wall(3.30, 7.81, 3.30, 12.04, "glass")
        self.plate("505", 3.30, 1.02, 10.65, 0.61, 0.204, 90)
        self.wall(3.30, 7.81, 6.75, 7.81, "wood")
        self.wall(6.75, 7.81, 6.75, 8.23)
        self.wall(6.75, 8.23, 6.75, 9.64, "door")
        self.wall(6.75, 9.64, 6.75, 12.04)
        self.work(29, 4.772, 10.528)
        self.box("Linen", 4.765, 0.779, 10.545, 1.63, 0.003, 0.726)
        self.box("Rust", 5.36, 0.87, 10.809, 0.156, 0.176, 0.155)
        for j in range(-2, 3):
            u = 5.36 + j * 0.061
            self.rod(
                "Sage",
                (5.36, 0.929, 10.809),
                (u, 1.14 + 0.07 * (j % 2), 10.806),
                0.016,
                5,
                0.032,
            )
            self.rod(
                "Olive",
                (u, 1.14 + 0.07 * (j % 2), 10.806),
                (u + 0.04 * j, 1.22 + 0.057 * (j % 2), 10.793),
                0.03,
                5,
                0.004,
            )
        self.wall(3.3, 0.58, 3.3, 5.87, "wood")
        self.wall(3.30, 5.87, 5.28, 5.87)
        self.wall(5.28, 4.03, 5.28, 5.87, "wood")
        self.wall(5.28, 4.03, 7.12, 4.03)
        self.wall(3.30, 2.25, 8.80, 2.25, "wood")
        self.wall(7.12, 4.03, 7.12, 4.67, "wood")
        self.wall(7.12, 6.17, 9.23, 6.17)
        self.wall(9.23, 4.12, 9.23, 6.17)
        self.wall(8.8, 0.31, 8.80, 2.25)
        self.wall(8.80, 0.31, 9.12, 0.31, "wood")
        self.slot(9.80, 0.31, "503", 180)
        self.wall(10.48, 0.31, 11.87, 0.31, "wood")
        self.wall(11.87, -1.75, 11.87, 0.31, "glass")
        self.wall(8.24, -1.75, 10.19, -1.75)
        self.wall(10.19, -3.78, 10.19, -1.75, "wood")
        self.wall(11.87, -3.65, 13.88, -3.65)
        self.wall(13.88, -3.65, 13.88, 1.76, "wood")
        self.wall(9.23, 4.12, 11.94, 4.12, "wood")
        self.wall(11.94, 1.76, 11.94, 4.12)
        self.wall(11.94, 1.76, 13.88, 1.76)
        self.wall(13.72, 3.56, 13.72, 6.11)
        self.wall(11.03, 6.11, 13.72, 6.11, "glass")
        self.wall(11.03, 6.11, 11.03, 10.26, "wood")
        self.wall(8.84, 7.81, 8.84, 10.34, "wood")
        self.wall(6.75, 7.81, 8.84, 7.81)
        self.wall(8.84, 7.81, 9.35, 7.81)
        self.wall(9.23, 6.17, 9.23, 7.81)
        self.wall(9.35, 7.81, 10.71, 7.81, "wood")
        self.plate("505", 8.84, 1.633, 9.37, 0.58, 0.22, -90)
        self.wall(10.71, 7.81, 11.03, 7.81)
        self.work(24, 4.29, 4.49)
        self.work(25, 12.73, 4.72)
        self.work(26, 9.23, -2.933)
        self.work(27, 12.91, -1.451)
        self.work(28, 13.20, 10.48)
        self.seat(40, 14.83, 11.51)
        self.cabinet(12.54, 7.05, 3)
        self.cabinet(4.27, 7.329, 3)
        self.cabinet(12.50, 1.205, 2)
        self.plate("501 – 504", 3.30, 1.642, 5.12, 1.44, 0.204, 90)
        self.plate("506", 10.52, 1.612, 4.12, 0.69, 0.204)
        self.plate("507", 12.83, 1.612, 1.76, 0.68, 0.212, 180)

    def check(self):
        if not self.n:
            return
        # Capsule clearance in the horizontal slice between boot and crown.
        cells = set()
        for p in self.boxes:
            if p["y"] + p["h"] * 0.5 < 0.06 or p["y"] - p["h"] * 0.5 > 1.90:
                continue
            x, z = p["x"], p["z"]
            w, d = p["w"] * 0.5 + 0.40, p["d"] * 0.5 + 0.40
            cells.update(
                (u, v)
                for u in range(math.ceil((x - w) * 10), math.floor((x + w) * 10) + 1)
                for v in range(math.ceil((z - d) * 10), math.floor((z + d) * 10) + 1)
            )
        origin = (0, 108)
        frontier = deque([origin])
        reached = {origin: 0}
        while frontier:
            x, z = frontier.popleft()
            for u, v in ((x + 1, z), (x - 1, z), (x, z + 1), (x, z - 1)):
                if u < 0 or u > 154 or v < -58 or v > 120 or u < 14 and 24 < v < 95:
                    continue
                if (u, v) in reached or (u, v) in cells:
                    continue
                reached[u, v] = reached[x, z] + 1
                frontier.append((u, v))
        targets = [
            (d["id"], round(d["x"] * 10), round(d["z"] * 10 - 11))
            for d in self.plan["desks"]
        ]
        targets.append(("stairs", 0, 15))
        if self.n == 1:
            targets.extend([("1", 42, 94), ("2", 58, 94)])
        for name, x, z in targets:
            assert (x, z) in reached, (self.n, name, x, z)


def publish(args):
    def generate(n):
        if isinstance(n, int):
            a = Floor(n)
            a.shell()
            if n:
                (a.reception, a.addresses, a.movement, a.archive, a.confirmation)[
                    n - 1
                ]()
                a.windows()
            a.check()
            return a, a.plan
        return (
            desk()
            if n == "OfficeDesk"
            else button()
            if n == "OfficeKey"
            else hand_prop(n)
        ), None

    levels = []
    for n in (
        *range(6),
        "OfficeDesk",
        "OfficeKey",
        "OfficePen",
        "OfficeStamp",
        "OfficeReceiver",
        "OfficeFolder",
    ):
        port.base.reset()
        first, plan = generate(n)
        original = port.describe(first.finish())
        port.base.reset()
        second, check = generate(n)
        root = second.finish()
        measure = port.describe(root)
        assert (
            measure == original and check == plan and 0 < measure["triangles"] < 180000
        )
        if plan is not None:
            levels.append(plan)
        path = args.model_dir / (root.name + ".json")
        if args.validate_only:
            assert json.loads(path.read_text()) == measure
        else:
            port.base.export(root, path.with_suffix(".fbx"))
            path.write_text(json.dumps(measure, indent=2) + "\n")
        print(root.name, measure["triangles"], flush=True)
    assert sorted(x["id"] for l in levels for x in l["desks"] + l["seats"]) == list(
        range(41)
    )
    path = args.model_dir / "OfficePlan.json"
    document = (
        json.dumps({"floors": levels}, ensure_ascii=False, separators=(",", ":")) + "\n"
    )
    if args.validate_only:
        assert path.read_text() == document
    else:
        path.write_text(document)
