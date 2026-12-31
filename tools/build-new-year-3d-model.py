"""Fixed-metre holiday set. Build or compare the geometry manifest with run-blender.py."""

import argparse
import importlib.util
import itertools
import json
import random
import sys
from math import cos, pi, sin, tau
from pathlib import Path

from mathutils import Vector

sys.dont_write_bytecode = True
ROOT = Path(__file__).resolve().parents[1]
spec = importlib.util.spec_from_file_location(
    "theater", ROOT / "tools/build-theater-3d-model.py"
)
theater = importlib.util.module_from_spec(spec)
spec.loader.exec_module(theater)
port = theater.port

# Reuse theatre metric UVs and surface maps. Mesh names retain each finish.
theater.FINISH.update(
    {
        **dict.fromkeys(
            ("Fleece", "Pom", "Crimson", "Wine", "Rose", "Tablecloth"), "Fabric"
        ),
        **dict.fromkeys(
            (
                "Gold",
                "Silver",
                "Berry",
                "Blue",
                "Crystal",
                "Champagne",
                "ChampagneFoot",
                "ChampagneWaist",
                "Lacquer",
                "Porcelain",
                "Bottle",
                "WineSpill",
                "Mandarin",
                "Olivier",
                "Icing",
            ),
            "SteelLight",
        ),
        **dict.fromkeys(("Pine", "Fir", "Snow", "Drift", "Peak"), "Plaster"),
        **dict.fromkeys(("Paint", "Stain", "Cork"), "Timber"),
        **dict.fromkeys(("ClockInk", "HourHand", "MinuteHand", "SecondHand"), "SteelLight"),
        "Graphite": "SteelDark",
        "Deck": "SteelLight",
        "WalnutCase": "Timber",
        "Vent": "Rubber",
    }
)
LIGHTS = ("LampHoney", "LampPink", "LampHoney", "LampTeal", "LampHoney", "LampBlue")
SIDES = (-1, 1)


def stitch(rings):
    n = len(rings[0])
    assert all(len(r) == n for r in rings)
    top = (len(rings) - 1) * n
    faces = [tuple(range(n)), tuple(reversed(range(top, top + n)))]
    for start in range(0, top, n):
        for i in range(n):
            j, k = start + i, start + (i + 1) % n
            faces.append((j, j + n, k + n, k))
    return [p for ring in rings for p in ring], faces


def sweep(a, key, rings):
    v, f = stitch(rings)
    a.group(key).add(v, f, port.WOOD)


def lathe(a, key, centre, profile, sides=12):
    x, y, z = centre
    sweep(
        a,
        key,
        [
            [
                (x + r * cos(tau * i / sides), y + h, z + r * sin(tau * i / sides))
                for i in range(sides)
            ]
            for h, r in profile
        ],
    )


def bobble(a, key, centre, r, sides=7, height=1):
    lathe(
        a,
        key,
        centre,
        [
            (h * r * height, w * r)
            for h, w in (
                (-0.93, 0.34),
                (-0.51, 0.86),
                (0, 1),
                (0.51, 0.86),
                (0.93, 0.34),
            )
        ],
        sides,
    )


def jewel(a, key, centre, r):
    lathe(a, key, centre, [(-r, 0.25 * r), (0, r), (r, 0.25 * r)], 5)


def needles(a, key, start, end, width):
    # Paired tapered diamond fans give the branches depth from below as well as above.
    u, v = Vector(start), Vector(end)
    x = (v - u).normalized().cross(Vector((0, 1, 0))).normalized() * width
    y = (v - u).normalized().cross(x) * 0.37
    centre = u.lerp(v, 0.56)
    a.group(key).add(
        [u, centre + x, centre + y, centre - x, centre - y, v],
        [(tip, i + 1, (i + 1) % 4 + 1) for tip in (0, 5) for i in range(4)],
        port.WOOD,
    )


def fly_pull(a):
    # Small hinged tab with a real opening, centred at the slider.
    a.box("Silver", 0, 0, 0, .012, .012, .009, .0015)
    for side in SIDES:
        a.box("Silver", side*.004, -.009, .005, .003, .019, .003, .0007)
    a.box("Silver", 0, -.018, .005, .011, .004, .003, .0007)
    return a.finish()


def hat(a, index):
    # Rest-pose hair envelope (metres in head space). Front quadrants need
    # more volume than the nape, especially over the keeper's temple curls.
    # Release the ease above the hair so the tip still falls at its old pivot.
    forward, ease = ((0.022, 0.032), (0.026, 0.125), (0.014, 0.115), (0.0, 0.0))[index]
    x, z, sign, crown, cloth = (
        (0.121, 0.123, -1, 0.115, "Crimson"),
        (0.153, 0.148, 1, 0.2, "Rose"),
        (0.138, 0.127, 1, 0.125, "Wine"),
        (0.115, 0.124, -1, 0.07, "Crimson"),
    )[index]

    def section(dx, h, radius, tilt=0, fold=0):
        ring = []
        fit = max(0.0, min(1.0, (0.161 - h) / 0.063)) if index != 3 else 0.0
        fold *= 1.0 - fit * 0.74
        for i in range(24):
            angle = tau * i / 24
            w = radius * (1 + fold * sin(7 * angle + h * 24))
            if sin(angle) > 0:
                w *= 1 + ease * fit * sin(2 * angle) ** 2
            distance = w * x * cos(angle)
            ring.append(
                (
                    sign * dx + distance * cos(tilt),
                    h - sign * distance * sin(tilt),
                    z * w * sin(angle) - 0.014 * h + forward * fit,
                )
            )
        return ring

    sweep(
        a,
        "Fleece",
        [
            section(0, h, r, fold=0.01)
            for h, r in (
                (0, 0.92 if index == 3 else 0.978),
                (0.005, 1),
                (0.017, 1.04),
                (0.046, 1.035),
                (0.057, 0.995),
                (0.061, 0.88 if index == 3 else 0.94),
            )
        ],
    )
    drape = [
        (0, 0.04, 0.95, 0),
        (0.002, 0.068, 0.95, 0),
        (0.009, 0.088, 0.87, 0.1),
        (0.024, crown + 0.05, 0.66, 0.29),
        (0.079, crown + 0.104, 0.49, 0.82),
        (0.139, crown + 0.109, 0.32, 1.8),
        (0.167, crown + 0.077, 0.20, 2.5),
        (0.18, crown + 0.029, 0.092, 3.0),
    ]
    if index != 3:
        # Concealed seam under the rolled band and a full crown over the parting.
        drape[1:3] = [(0, 0.068, 0.986, 0), (0.004, 0.096, 0.935, 0.04)]
    sweep(a, cloth, [section(*p, fold=0.065) for p in drape])
    bobble(a, "Pom", (sign * 0.18, crown + 0.012, -0.004), 0.047, 12)
    # Embroidered piping and a sprig of holly on the turned hem.
    sweep(
        a,
        "Gold" if index != 2 else "Silver",
        [section(0, h, 1.044) for h in (0.013, 0.017)],
    )
    if index in (1, 2):
        z += forward + 0.006
        for j in range(3):
            needles(
                a,
                "Pine",
                (-0.043, 0.035, z),
                (-0.093 + 0.039 * j, 0.075 + 0.024 * (j % 2), z + 0.005),
                0.015,
            )
            bobble(
                a,
                "Berry",
                (-0.051 + 0.012 * j, 0.028 + 0.012 * (j % 2), z + 0.004),
                0.011,
            )
    return a.finish()


def tinsel(a, wide):
    rng = random.Random(12)
    width = 0.24 if wide else 0.171
    depth = 0.205 if wide else 0.126
    strand = "Gold" if wide else "Silver"
    n = 43
    points = [
        Vector(
            (
                width * cos(tau * i / n),
                0.02
                - 0.057 * abs(cos(tau * i / n))
                - 0.126 * max(0, sin(tau * i / n)) ** 3,
                0.018 + depth * sin(tau * i / n),
            )
        )
        for i in range(n)
    ]
    points += [points[0]]
    for side in SIDES:
        tail = [
            Vector(
                (
                    side * width * (1 - 0.39 * t),
                    -0.035 - 0.35 * t,
                    0.024 + depth * (1 - (1 - t) ** 4),
                )
            )
            for t in (i / 16 for i in range(17))
        ]
        points.append(None)
        points.extend(tail)
    for u, v in itertools.pairwise(points):
        if u is None or v is None:
            continue
        a.rod(strand, u, v, 0.021, 5)
        for i in range(5):
            b = tau * i / 5 + rng.random() * 0.4
            tip = u + Vector((0.026 * cos(b), 0.036 * sin(b), 0.038 * cos(b * 2.5)))
            needles(a, strand if rng.random() > 0.19 else "LampHoney", u, tip, 0.01)
    return a.finish()


def glass(a):
    # Origin is a handhold. The gold lip is at y=.14m.
    lathe(
        a,
        "Crystal",
        (0, 0, 0),
        [
            (-0.062, 0.037),
            (-0.058, 0.038),
            (-0.055, 0.03),
            (-0.051, 0.012),
            (-0.041, 0.004),
            (0.031, 0.004),
            (0.043, 0.014),
            (0.061, 0.035),
            (0.082, 0.047),
            (0.14, 0.046),
            (0.14, 0.044),
            (0.082, 0.045),
            (0.061, 0.033),
            (0.046, 0.012),
        ],
        20,
    )
    # Each taper below the straight rim has its own pivot for filling.
    lathe(a, "ChampagneFoot", (0, 0, 0), [(0.048, 0.011), (0.063, 0.032)], 20)
    lathe(a, "ChampagneWaist", (0, 0, 0), [(0.063, 0.032), (0.082, 0.0435)], 20)
    lathe(a, "Champagne", (0, 0, 0), [(0.082, 0.0435), (0.115, 0.043)], 20)
    for y, r in ((0.14, 0.045), (-0.058, 0.036)):
        port.ring(a.group("Gold"), (0, y, 0), r, 0.0014, port.METAL, steps=20)
    for i in range(10):
        angle = i * 2.4
        jewel(
            a,
            "LampHoney",
            (0.031 * cos(angle), 0.085 + 0.003 * i, 0.031 * sin(angle)),
            0.0019,
        )
    return a.finish()


def fir(a, x, z, scale, rng, festive=False):
    def pos(dx, y, dz):
        return x + dx * scale, y * scale, z + dz * scale

    a.rod("Stain", pos(0, 0, 0), pos(0, 3.9, 0), 0.16 * scale, 8, 0.055 * scale)
    for k in range(7):
        h = 0.44 + 0.5 * k
        r = 1.52 - 0.192 * k
        color = "Pine" if k % 2 == 0 else "Fir"
        a.rod(
            color,
            pos(0, h + 0.01, 0),
            pos(0, min(4.25, h + 1.55), 0),
            r * 0.81 * scale,
            12,
            0.045 * scale,
        )
        n = 15 - k
        for i in range(n):
            angle = tau * (i + 0.33 * k) / n

            def branch(depth, up, angle=angle, r=r, h=h):
                return pos(depth * r * cos(angle), h + up, depth * r * sin(angle))

            tip = rng.uniform(0.91, 1.04)
            base = 0.51 - 0.025 * k
            needles(a, color, branch(0.22, base), branch(tip, -0.08), r * 0.31 * scale)
            if festive:
                for sign in SIDES:
                    needles(
                        a,
                        "Fir" if color == "Pine" else "Pine",
                        branch(0.46, base * 0.74),
                        branch(0.94, 0.004, angle + sign * 0.145),
                        r * 0.165 * scale,
                    )
            else:
                needles(
                    a,
                    "Snow",
                    branch(0.25, base + 0.072),
                    branch(tip, -0.034),
                    r * 0.276 * scale,
                )


def tree(a):
    fir(a, 0, 0, 1, random.Random(374), True)
    # Scalloped string lights between the ornaments and the bough tips.
    for ring in range(7):
        r = 1.47 - 0.19 * ring
        height = 0.46 + ring * 0.50
        n = 40 - 4 * ring

        def bulb(i, ring=ring, n=n, r=r, height=height):
            angle = tau * (i + 0.42 * ring) / n
            return (
                r * cos(angle),
                height + 0.091 * cos(angle * 5 - ring),
                r * sin(angle),
            )

        for i in range(n):
            at = bulb(i)
            a.rod("Gold", at, bulb(i + 1), 0.009, 5)
            jewel(a, LIGHTS[(i + ring) % len(LIGHTS)], at, 0.042)
            if i % 3 == 1:
                bottom = at[0], at[1] - 0.098, at[2]
                a.rod("Gold", at, bottom, 0.011, 5)
                bobble(
                    a,
                    ("Berry", "Blue", "Gold")[(i // 3 + ring) % 3],
                    bottom,
                    0.079 if ring < 5 else 0.061,
                )
    a.rod("Gold", (0, 4, 0), (0, 4.45, 0), 0.024)
    # Raised split facets on both sides of a radiant gold star.
    vs = [(0, 4.45, -0.114), (0, 4.45, 0.114)]
    for k in range(10):
        r = 0.354 if k % 2 == 0 else 0.162
        vs.append((r * sin(pi * k / 5), 4.45 + r * cos(pi * k / 5), 0))
    a.group("LampHoney").add(
        vs,
        [(side, 2 + k, 2 + (k + 1) % 10) for k in range(10) for side in (0, 1)],
        port.METAL,
    )
    for i in range(10):
        a.rod("Gold", vs[i + 2], vs[2 + (i + 1) % 10], 0.014)
    for i in range(12):
        x, z = 0.99 * cos(i * tau / 12), 0.99 * sin(i * tau / 12)
        h = 0.18 + 0.062 * (i % 4)
        a.box(("Crimson", "Blue", "Gold", "Pine")[i % 4], x, h / 2, z, 0.345, h, 0.306)
        ribbon = "Fleece" if i % 2 == 0 else "Gold"
        a.box(ribbon, x, h / 2, z, 0.352, h + 0.006, 0.052)
        a.box(ribbon, x, h / 2, z, 0.053, h + 0.009, 0.314)
        for sign in SIDES:
            port.ring(
                a.group(ribbon),
                (x + sign * 0.041, h + 0.038, z),
                0.046,
                0.012,
                port.METAL,
                (0, 0, 1),
                steps=7,
            )
    return a.finish()


def transition_star(a):
    # The same five points as the tree topper, with only the bevel lit.
    # Assemble one closed shell before splitting the faces by finish.
    vertices = [(0, 0, -0.017), (0, 0, 0.017)]
    for scale, depth in ((0.944, -0.0025), (1, 0), (0.944, 0.0025)):
        for i in range(10):
            radius = scale * (0.1 if i % 2 == 0 else 0.05)
            vertices.append((radius * sin(pi * i / 5), radius * cos(pi * i / 5), depth))
    facets = []
    for i in range(10):
        j = (i + 1) % 10
        for side, first in ((0, 2), (1, 22)):
            facets.append(("Paint" if i % 2 else "Gold", (side, first + i, first + j)))
            facets.append(("LampHoney", (first + i, 12 + i, 12 + j, first + j)))
    shell = port.Geometry()
    shell.add(vertices, [face for _, face in facets], port.METAL)
    for (finish, original), face in zip(facets, shell.faces, strict=True):
        assert set(original) == set(face)
        points = [vertices[i] for i in reversed(face)]
        a.group(finish).add(
            points, [tuple(range(len(points)))], port.METAL, solid=False
        )
    return a.finish()


def pines(a):
    rng = random.Random(39)
    for x, z, h in ((1.44, 0.38, 4.21), (-0.55, 1.73, 6), (-1.54, -0.4, 3.57)):
        fir(a, x, z, h / 4.25, rng)
    return a.finish()


def garland(a):
    def loop(i):
        x = i / 12 - 2.5
        return Vector((x, 0.42 * ((x / 2.5) ** 2 - 1), 0))

    for i in range(60):
        u, v = loop(i), loop(i + 1)
        a.rod("Pine", u, v, 0.043, 5)
        for side in SIDES:
            end = v + Vector((0.105 * side, 0.096 * side, -0.082))
            needles(a, "Fir" if i % 2 else "Pine", u, end, 0.052)
        jewel(
            a,
            LIGHTS[i // 2 % 6] if i % 2 == 0 else "Gold",
            u + Vector((0, 0, -0.063)),
            0.039,
        )
        if i % 6 == 3:
            point = u + Vector((0, -0.164, 0))
            a.rod("Gold", u, point, 0.008, 5)
            bobble(a, "Berry" if i % 12 == 3 else "Gold", point, 0.079)
    return a.finish()


def bottle(a):
    # The grip spans the lower label. The foil rolls over the lip but leaves
    # a real opening into the neck when the cork comes off.
    origin = (0, -0.115, 0)
    lathe(
        a,
        "Bottle",
        origin,
        [
            (0, 0.041),
            (0.007, 0.046),
            (0.023, 0.048),
            (0.162, 0.047),
            (0.185, 0.044),
            (0.203, 0.036),
            (0.229, 0.021),
            (0.251, 0.016),
            (0.306, 0.014),
            (0.312, 0.017),
            (0.33, 0.017),
            (0.332, 0.014),
            (0.332, 0.0115),
            (0.251, 0.0105),
        ],
        20,
    )
    lathe(
        a,
        "Gold",
        origin,
        [
            (0.19, 0.043),
            (0.205, 0.037),
            (0.231, 0.022),
            (0.247, 0.0175),
            (0.302, 0.015),
            (0.31, 0.018),
            (0.327, 0.018),
            (0.328, 0.017),
        ],
        20,
    )
    lathe(a, "Porcelain", origin, [(0.045, 0.0485), (0.151, 0.048)], 20)
    for y in (0.049, 0.141, 0.219, 0.268, 0.298):
        r = 0.049 if y < 0.16 else 0.030 if y < 0.24 else 0.018
        lathe(a, "Gold" if y < 0.16 else "Wine", origin, [(y, r), (y + 0.005, r)], 20)
    for side in SIDES:
        # Gilt grapes on an embossed seal on both sides.
        a.rod("Wine", (0, -0.017, 0.046 * side), (0, -0.017, 0.050 * side), 0.026, 16)
        for i in range(3):
            for j in range(3 - i):
                jewel(
                    a,
                    "Gold",
                    ((j - 1 + i * 0.5) * 0.011, -0.006 - 0.011 * i, 0.051 * side),
                    0.005,
                )
    return a.finish()


def wine_spill(a):
    # A shallow meniscus catches the glint even when the pool is spreading.
    # Keep the scatter in the same mesh so the whole silhouette scales together.
    rim = []
    for i in range(56):
        t = tau * i / 56
        r = (1 + 0.13 * sin(3*t + 0.6) + 0.085 * cos(5*t + 1.1)
             + 0.06 * sin(9*t - 0.8) + 0.03 * cos(13*t))
        rim.append((0.188 * r * cos(t), 0.126 * r * sin(t)))
    sweep(a, "WineSpill", [
        [(x * k, h, z * k) for x, z in rim]
        for h, k in ((0, 1), (0.0014, 0.993), (0.0024, 0.974), (0.0027, 0.95))
    ])
    # The tails of the larger drops point back towards the impact.
    for x, z, width, depth, angle in (
        (0.232, 0.023, 0.016, 0.009, 0.28),
        (0.263, 0.036, 0.006, 0.005, 0.43),
        (0.173, -0.085, 0.013, 0.008, -0.49),
        (0.044, 0.141, 0.017, 0.011, 1.18),
        (0.059, 0.164, 0.005, 0.004, 1.01),
        (-0.209, 0.088, 0.009, 0.006, 2.68),
        (-0.190, -0.062, 0.018, 0.012, 3.60),
        (-0.127, -0.144, 0.010, 0.007, 4.13),
    ):
        drop = []
        for i in range(10):
            t = tau * i / 10
            u, v = width * cos(t), depth * sin(t) * (1 + 0.28 * cos(t))
            drop.append((u * cos(angle) - v * sin(angle), u * sin(angle) + v * cos(angle)))
        sweep(a, "WineSpill", [
            [(x + u * k, h, z + v * k) for u, v in drop]
            for h, k in ((0, 1), (0.0015, 0.86), (0.0024, 0.54))
        ])
    return a.finish()


def cork(a):
    lathe(
        a,
        "Cork",
        (0, 0, 0),
        [
            (-0.022, 0.009),
            (-0.019, 0.011),
            (-0.002, 0.011),
            (0.002, 0.015),
            (0.005, 0.017),
            (0.019, 0.017),
            (0.023, 0.014),
            (0.024, 0.012),
        ],
        12,
    )
    lathe(a, "Wine", (0, 0, 0), [(0.008, 0.0174), (0.012, 0.0174)], 12)
    return a.finish()


def stream(a):
    # A single tapered bead, repeated along a ballistic path in the film.
    lathe(
        a,
        "Champagne",
        (0, 0, 0),
        [(0, 0.0059), (0.36, 0.006), (0.84, 0.0058), (1, 0.0056)],
        8,
    )
    return a.finish()


def mandarin(a):
    rings = []
    for h, r in (
        (-0.037, 0.006),
        (-0.039, 0.016),
        (-0.033, 0.029),
        (-0.018, 0.042),
        (0, 0.046),
        (0.018, 0.042),
        (0.034, 0.028),
        (0.039, 0.014),
        (0.035, 0.004),
    ):
        rings.append(
            [
                (
                    r * cos(i * tau / 20) * (1 - 0.035 * (i % 2)),
                    h,
                    r * sin(i * tau / 20) * (1 - 0.035 * (i % 2)),
                )
                for i in range(20)
            ]
        )
    sweep(a, "Mandarin", rings)
    a.rod("Stain", (0, 0.034, 0), (0.003, 0.045, 0), 0.0035, 7, 0.002)
    for i in range(6):
        needles(
            a,
            "Pine",
            (0, 0.036, 0),
            (0.011 * cos(i * tau / 6), 0.040, 0.011 * sin(i * tau / 6)),
            0.003,
        )
    needles(a, "Fir", (0.002, 0.042, 0), (0.048, 0.056, 0.012), 0.013)
    return a.finish()


def ornament(a):
    # Cross-faceted lacquer, gold border, raised stars, rolled metal cap and wire eye.
    r = 0.085
    lathe(
        a,
        "Lacquer",
        (0, 0, 0),
        [(r * sin(i * pi / 16), r * cos(i * pi / 16)) for i in range(-7, 8)],
        24,
    )
    for h in (-0.024, 0.024):
        port.ring(a.group("Gold"), (0, h, 0), 0.081, 0.0019, port.METAL, steps=24)
    for i in range(12):
        phi = i * tau / 12
        out = Vector((cos(phi), 0, sin(phi)))
        across = Vector((-sin(phi), 0, cos(phi)))
        pts = [out * 0.087, out * 0.081]
        for k in range(8):
            sz = 0.016 if k % 2 == 0 else 0.005
            pts.append(
                out * 0.084
                + sz * (across * cos(k * pi / 4) + Vector((0, sin(k * pi / 4), 0)))
            )
        a.group("Gold").add(
            pts,
            [(side, 2 + k, 2 + (k + 1) % 8) for k in range(8) for side in (0, 1)],
            port.METAL,
        )
    lathe(
        a,
        "Gold",
        (0, 0, 0),
        [
            (0.078, 0.019),
            (0.082, 0.020),
            (0.086, 0.015),
            (0.097, 0.015),
            (0.101, 0.010),
        ],
        16,
    )
    port.ring(
        a.group("Gold"), (0, 0.118, 0), 0.019, 0.002, port.METAL, (0, 0, 1), steps=16
    )
    return a.finish()


def stool(a):
    lathe(
        a,
        "Stain",
        (0, 0, 0),
        [(0.394, 0.187), (0.401, 0.209), (0.429, 0.21), (0.434, 0.204)],
        16,
    )
    lathe(
        a,
        "Wine",
        (0, 0, 0),
        [(0.426, 0.20), (0.441, 0.208), (0.455, 0.194), (0.46, 0.176)],
        16,
    )
    port.ring(a.group("Gold"), (0, 0.433, 0), 0.207, 0.003, port.METAL, steps=16)
    for side in SIDES:
        for z in SIDES:
            a.rod(
                "Stain",
                (0.16 * side, 0, 0.16 * z),
                (0.114 * side, 0.401, 0.114 * z),
                0.023,
                8,
                0.032,
            )
        a.rod(
            "Stain", (0.144 * side, 0.161, -0.145), (0.144 * side, 0.161, 0.145), 0.013
        )
        a.rod(
            "Stain", (-0.145, 0.161, 0.144 * side), (0.145, 0.161, 0.144 * side), 0.013
        )
    return a.finish()


def faust_crate(a):
    # A low slatted timber box on the quay. The lid supports all four paws.
    b = a.box
    b("Stain", 0, .226, 0, .408, .452, .348, .006)
    for i in range(5):
        b("Paint", 0, .446, (i-2)*.078, .456, .028, .077, .003)
    for side in SIDES:
        for i in range(4):
            b("Paint", 0, .054+i*.108, side*.18, .416, .105, .018, .004)
        for y in (.046, .385):
            b("Stain", side*.215, y, 0, .022, .08, .376, .004)
        for end in SIDES:
            b("Stain", end*.167, .216, side*.196, .061, .432, .023, .004)
            for y in (.05,.382):
                a.rod("Silver", (end*.167,y,side*.206), (end*.167,y,side*.21), .008)
    return a.finish()


def faust_parcel(a):
    # Wrap the bow around the front face so the lid stays flat.
    b = a.box
    b("Blue", 0, .172, 0, .463, .344, .394, .009)
    b("Blue", 0, .366, 0, .48, .06, .412, .007)
    for side in SIDES:
        b("Gold", -.152, .197, side*.205, .052, .394, .012, .003)
    b("Gold", -.152, .395, 0, .052, .006, .417, .002)
    b("Gold", 0, .27, 0, .469, .05, .402, .003)
    for side in SIDES:
        port.ring(a.group("Gold"), (-.152+side*.044,.28,-.222), .046, .011,
                  port.METAL, (0,0,1), steps=8)
    bobble(a, "Berry", (-.152,.273,-.229), .024)
    return a.finish()


def carrot(a):
    lathe(
        a,
        "Mandarin",
        (0, 0, 0),
        [
            (-0.05, 0.011),
            (-0.044, 0.021),
            (-0.03, 0.023),
            (0.002, 0.02),
            (0.048, 0.016),
            (0.082, 0.009),
            (0.104, 0.002),
        ],
        11,
    )
    for i in range(5):
        t = i * tau / 5
        tip = Vector((0.021 * cos(t), -0.115 + 0.009 * (i % 3), 0.021 * sin(t)))
        a.rod("Pine", (0, -0.046, 0), tip, 0.0035, 5, 0.001)
        needles(a, "Fir", Vector((0, -0.069, 0)), tip, 0.009)
        needles(
            a,
            "Fir",
            tip.lerp(Vector((0, -0.046, 0)), 0.5),
            tip + Vector((0.015, 0, 0.004)),
            0.008,
        )
    return a.finish()


def graver(a):
    lathe(
        a,
        "Rubber",
        (0, 0, 0),
        [
            (-0.066, 0.009),
            (-0.058, 0.016),
            (-0.045, 0.019),
            (-0.017, 0.016),
            (0.027, 0.016),
            (0.031, 0.014),
        ],
        12,
    )
    for y in (-0.052, -0.044, -0.036, 0.018):
        lathe(a, "Silver", (0, 0, 0), [(y, 0.0195), (y + 0.003, 0.019)], 12)
    lathe(
        a,
        "Silver",
        (0, 0, 0),
        [
            (0.029, 0.015),
            (0.048, 0.014),
            (0.053, 0.009),
            (0.066, 0.009),
            (0.079, 0.005),
            (0.082, 0.003),
            (0.105, 0.002),
            (0.108, 0.0006),
        ],
        12,
    )
    lathe(a, "Gold", (0, 0, 0), [(0.064, 0.010), (0.074, 0.008)], 12)
    a.box("Berry", 0, 0.004, 0.015, 0.010, 0.018, 0.005)
    a.rod("Rubber", (0, -0.064, 0), (0.004, -0.093, 0.002), 0.006, 8, 0.004)
    return a.finish()


def bench(a):
    # Clear top for the graver and wine. Four rubber shoes meet y=0.
    a.box("Paint", 0, 0.915, 0, 0.38, 0.038, 0.28, 0.006)
    a.box("Stain", 0, 0.207, 0, 0.303, 0.018, 0.211, 0.003)
    for side in SIDES:
        a.box("Stain", 0, 0.861, side * 0.103, 0.31, 0.071, 0.021, 0.003)
        a.box("Stain", side * 0.15, 0.861, 0, 0.021, 0.071, 0.209, 0.003)
        for end in SIDES:
            x, z = 0.15 * side, 0.103 * end
            a.box("Stain", x, 0.451, z, 0.038, 0.892, 0.038, 0.004)
            a.box("Rubber", x, 0.008, z, 0.04, 0.016, 0.04, 0.003)
            a.rod(
                "Silver",
                (x, 0.857, z + end * 0.018),
                (x, 0.857, z + end * 0.021),
                0.0045,
            )
    return a.finish()


def table(a):
    b = a.box
    for x in (-1.42, 1.42):
        for z in (-0.424, 0.424):
            a.rod("Stain", (x, 0, z), (x, 0.785, z), 0.048, 8, 0.067)
    b("Stain", 0, 0.795, 0, 3.276, 0.098, 1.086)
    b("Tablecloth", 0, 0.85, 0, 3.3, 0.019, 1.1)
    for sign in SIDES:
        b("Tablecloth", 0, 0.777, sign * 0.545, 3.3, 0.15, 0.016)
        b("Gold", 0, 0.729, sign * 0.554, 3.3, 0.012, 0.005)
        b("Tablecloth", sign * 1.642, 0.777, 0, 0.016, 0.15, 1.1)
        b("Gold", sign * 1.651, 0.729, 0, 0.005, 0.012, 1.1)
    b("Crimson", 0, 0.861, 0, 0.52, 0.009, 1.1)
    for i in range(4):
        x = -1.26 + 0.842 * i
        lathe(
            a,
            "Porcelain",
            (x, 0.86, 0.32),
            [(0, 0.085), (0.02, 0.133), (0.03, 0.132), (0.016, 0.094)],
        )
        port.ring(a.group("Gold"), (x, 0.89, 0.32), 0.127, 0.003, port.METAL)
        b("Wine", x, 0.899, 0.32, 0.117, 0.012, 0.17)
        for side in SIDES:
            b("Silver", x + 0.16 * side, 0.868, 0.324, 0.021, 0.01, 0.19)
    # Leave the right-hand bottle and the loose fruit for the actors.
    x = -0.91
    lathe(
        a,
        "Bottle",
        (x, 0.86, -0.272),
        [(0, 0.04), (0.018, 0.048), (0.18, 0.047), (0.227, 0.021), (0.307, 0.014)],
    )
    lathe(a, "Porcelain", (x, 0.86, -0.272), [(0.057, 0.049), (0.138, 0.049)])
    lathe(a, "Gold", (x, 0.86, -0.272), [(0.083, 0.051), (0.094, 0.051)])
    lathe(
        a,
        "Gold",
        (x, 0.86, -0.272),
        [
            (0.198, 0.039),
            (0.237, 0.021),
            (0.31, 0.016),
            (0.315, 0.019),
            (0.332, 0.018),
        ],
    )
    for i in range(3):
        x = (i - 1) * 1.273
        z = -0.16
        lathe(
            a,
            "Porcelain",
            (x, 0.866, z),
            [(0, 0.086), (0.018, 0.115), (0.11, 0.18), (0.112, 0.172), (0.086, 0.144)],
        )
        for n, r, h in ((10, 0.129, 0.126), (6, 0.082, 0.187), (1, 0, 0.25)):
            if i == 1 and n == 1:
                continue
            for j in range(n):
                angle = tau * j / n + h * 8
                p = (x + r * cos(angle), 0.866 + h, z + r * sin(angle))
                if i == 1:
                    bobble(a, "Mandarin", p, 0.046, 8, 0.88)
                    needles(
                        a,
                        "Pine",
                        Vector(p) + Vector((0, 0.03, 0)),
                        Vector(p) + Vector((0.045, 0.05, 0.021)),
                        0.012,
                    )
                else:
                    bobble(
                        a,
                        ("Olivier", "Fir", "Icing", "Mandarin")[j % 4],
                        p,
                        0.052,
                        6,
                        0.82,
                    )
    for x in (-0.52, 0.52):
        for j in range(3):
            y = 0.866 if j == 0 else 0.86
            z = -0.132 + (j - 1) * 0.124
            h = 0.31 - 0.073 * j
            a.rod("Gold", (x, y, z), (x, y + 0.074, z), 0.049, 12, 0.024)
            a.rod("Icing", (x, y + 0.065, z), (x, y + h, z), 0.026)
            a.rod(
                "LampHoney",
                (x, y + h, z),
                (x + 0.012, y + h + 0.058, z),
                0.014,
                7,
                0.003,
            )
    return a.finish()


def gable_clock(a):
    # The dial lies in XY. Its rear flange sits against the gable at z=0.
    def disk(key, profile, n=48):
        sweep(a, key, [
            [(r*sin(tau*i/n), r*cos(tau*i/n), z) for i in range(n)]
            for z, r in profile
        ])

    disk("Stain", [(-.125, .927), (-.097, .953), (-.009, .953), (0, .936)])
    disk("Gold", [(-.162, .892), (-.145, .922), (-.105, .922)])
    disk("ClockInk", [(-.18, .835), (-.165, .871), (-.154, .871)])
    disk("LampDial", [(-.19, .795), (-.177, .809)])
    disk("Gold", [(-.207, .104), (-.195, .113), (-.188, .107)], 24)
    disk("Gold", [(-.308, .047), (-.297, .064), (-.28, .064)], 16)
    disk("Berry", [(-.317, .028), (-.305, .04)], 12)

    # The cardinal points read even in the last wide shot. Only physical
    # markers on the enamel, so there are no texture glyphs or tiny labels.
    for i in range(60):
        theta = tau * i / 60
        c, s = cos(theta), sin(theta)
        if i % 5:
            a.rod("ClockInk", (.707*s, .707*c, -.194), (.751*s, .751*c, -.194), .009, 6)
            continue
        cardinal = i % 15 == 0
        r, w = (.531, .064) if cardinal else (.598, .036)
        points = [(0, r), (-w, .677), (-w*.71, .754), (w*.71, .754), (w, .677)]
        a.panel("ClockInk", [(x*c+y*s, y*c-x*s) for x, y in points], -.198, .014)
        if cardinal:
            bobble(a, "Gold", (.687*s, .687*c, -.211), .024, 8)

    # Separate finishes keep the hands independently pivotable at the axle.
    a.panel("HourHand", [(-.028, -.124), (-.045, .224), (-.079, .321),
                         (0, .48), (.079, .321), (.045, .224), (.028, -.124)], -.226, .024)
    a.panel("MinuteHand", [(-.022, -.157), (-.032, .483), (-.047, .543),
                           (0, .679), (.047, .543), (.032, .483), (.022, -.157)], -.253, .018)
    a.box("SecondHand", 0, .244, -.275, .022, .966, .014, .003)
    bobble(a, "SecondHand", (0, -.198, -.275), .039, 10)
    return a.finish()


def chalet(a, ochre):
    b = a.box
    coat = "Paint" if ochre else "Stain"
    second = "Stain" if ochre else "Paint"
    top = 4.33 if ochre else 4.75
    ridge = top + 1.97
    b("Stucco", 0, 1.2, 3, 8.1, 2.4, 6)
    b(coat, 0, (top + 2.4) / 2, 3, 8.1, top - 2.4, 6)
    a.panel(coat, [(-4.05, top - 0.04), (4.05, top - 0.04), (0, ridge)], 3, 6)
    for i in range(14):
        b(second if i % 5 == 1 else coat, 0, 2.38 + 0.143 * i, 0, 8.12, 0.14, 0.073)
    for sign in SIDES:
        b("Stain", sign * 3.94, top / 2, -0.036, 0.21, top, 0.162)

        def slope(y, thickness, depth, color, reach, sign=sign):
            edge = y - reach * 1.97 / 4.05
            a.panel(
                color,
                [
                    (0, y),
                    (reach * sign, edge),
                    (reach * sign, edge + thickness),
                    (0, y + thickness),
                ],
                3,
                depth,
            )

        slope(ridge - 0.11, 0.24, 7.34, "Stain", 4.49)
        slope(ridge + 0.12, 0.25, 7.43, "Snow", 4.56)
        for i in range(10):
            x = sign * (0.2 + 0.43 * i)
            y = ridge - 0.48 * abs(x)
            b("Stain", x, y - 0.148, -0.334, 0.15, 0.24, 0.664)
            a.rod("LampHoney", (x, y - 0.124, -0.711), (x, y - 0.22, -0.711), 0.024)
            jewel(
                a,
                "LampPink" if i % 3 == 0 else "LampHoney",
                (x, y - 0.22, -0.711),
                0.066,
            )
        b("Stain", sign * 3.78, ridge - 0.18, 3.59, 0.61, 1.69, 0.54)
        b("Snow", sign * 3.78, ridge + 0.717, 3.59, 0.79, 0.14, 0.654)
    b("Stain", 0, 1.12, -0.046, 1.32, 2.24, 0.144)
    b("Paint", 0, 1.08, -0.107, 1.08, 2.16, 0.09)
    b("LampPane", 0, 1.567, -0.16, 0.71, 0.64, 0.045)
    b("Stain", 0, 1.56, -0.196, 0.748, 0.053, 0.07)
    b("Stain", 0, 1.56, -0.196, 0.052, 0.676, 0.07)
    b("Gold", 0.428, 1, -0.233, 0.074, 0.19, 0.111)
    b("Stain", 0, 2.28, -0.273, 1.865, 0.123, 0.66)
    b("Snow", 0, 2.382, -0.273, 1.916, 0.131, 0.714)
    for row in range(2):
        for x in (-2.44, 2.44) if row == 0 else (-2.44, 0, 2.44):
            y = 1.22 + row * 2.15
            b("Stain", x, y, -0.092, 1.48, 1.51, 0.147)
            b(
                "LampPane" if row == 0 or ochre or x == 0 else "Pine",
                x,
                y,
                -0.17,
                1.22,
                1.265,
                0.034,
            )
            b("Stain", x, y, -0.212, 0.081, 1.31, 0.105)
            b("Stain", x, y + 0.202, -0.212, 1.25, 0.079, 0.105)
            for sign in SIDES:
                b(second, x + 0.92 * sign, y, -0.126, 0.31, 1.432, 0.139)
                for dy in (-0.487, 0.487):
                    b(coat, x + 0.92 * sign, y + dy, -0.211, 0.325, 0.11, 0.07)
            b("Stain", x, y - 0.796, -0.184, 1.73, 0.098, 0.363)
            b("Snow", x, y - 0.718, -0.284, 1.76, 0.092, 0.27)
    b("Stain", 0, 2.59, -0.545, 6.82, 0.155, 1.09)
    b("Snow", 0, 2.701, -0.555, 6.83, 0.11, 1.12)
    for x in (-3.21, 3.21):
        b("Stain", x, 1.26, -0.92, 0.178, 2.533, 0.178)
    for i in range(29):
        x = -3.36 + 0.24 * i
        b(coat, x, 3.07, -1.032, 0.124, 0.844, 0.124)
        if i % 2 == 0:
            jewel(a, "LampHoney", (x, 3.29, -1.148), 0.077)
    b(second, 0, 3.49, -1.024, 6.922, 0.145, 0.188)
    b("Snow", 0, 3.602, -1.024, 6.97, 0.127, 0.244)
    return a.finish()


def snow(a):
    rng = random.Random(360)

    # A flat foreground gives every foot an exact 0 plane. Faceted drifts lead
    # to two overlapping, irregular ridgelines beyond the chalets.
    def band(radius, h, delta=0):
        return [
            (
                radius * cos(i * tau / 68),
                h + rng.uniform(0, delta),
                radius * sin(i * tau / 68),
            )
            for i in range(68)
        ]

    sweep(
        a,
        "Snow",
        [band(42, -1.4), band(42, 0.4, 1.2), band(22, 0.18, 0.43), band(14, 0)],
    )
    for i in range(34):
        angle = i * tau / 34
        radius = rng.uniform(33, 40)
        x, z = radius * cos(angle), radius * sin(angle)
        h = rng.uniform(4, 11)
        upper = h * rng.uniform(0.67, 0.86)
        width = rng.uniform(5, 9)
        tip = x + rng.uniform(-3, 3)
        bottom = [
            (x + width * cos(tau * k / 8), 0, z + width * sin(tau * k / 8))
            for k in range(8)
        ]
        middle = [(tip * 0.7 + u * 0.3, upper, z * 0.7 + v * 0.3) for u, _, v in bottom]
        top = [
            (tip + 0.19 * cos(tau * k / 8), h, z + 0.19 * sin(tau * k / 8))
            for k in range(8)
        ]
        sweep(a, "Peak", [bottom, middle])
        sweep(a, "Drift", [middle, top])
    return a.finish()


def receiver(a):
    # Datum is the centre of the 4:3 raster. The PAL deck and the set are
    # separate units. Leave a lip around the glass for the curved mask.
    b = a.box
    b("WalnutCase", .035, 0, .273, .806, .574, .474, .022)
    b("Graphite", .035, 0, .046, .796, .557, .049, .011)
    b("Vent", 0, 0, .019, .651, .498, .023, .005)
    b("LampTube", 0, 0, .006, .62, .465, .012, .001)
    for side in SIDES:
        b("Graphite", side*.331, 0, .015, .019, .513, .036, .004)
        b("Graphite", 0, side*.254, .015, .654, .024, .036, .004)
        b("Deck", 0, side*.27, .018, .676, .004, .009, .001)
        for z in (.09, .429):
            b("Vent", side*.292, -.2935, z, .065, .013, .05, .003)
        for i in range(18):
            b("Vent", .035 + side*.403, .118, .205+i*.012, .002, .222, .006, .0004)
    # Recessed speaker, tuning dial with a single ivory index, push buttons.
    b("Vent", .386, .1, .018, .069, .306, .017, .003)
    for i in range(29):
        b("Graphite", .386, -.043+.0102*i, .006, .064, .005, .01, .001)
    for y in (-.098, -.171):
        a.rod("Vent", (.386,y,.023), (.386,y,.003), .033, 16)
        a.rod("Deck", (.386,y,.003), (.386,y,-.014), .026, 16, .023)
        b("Vent", .386, y+.013, -.014, .0025, .017, .002, .0004)
    b("LampRecord", .365, -.234, .016, .007, .006, .014)
    b("Deck", .398, -.234, .013, .03, .022, .025)

    # Slot, smoked counter window, transport keys and an extinguished play light.
    b("Graphite", 0, -.354, .23, .698, .108, .418, .009)
    b("Deck", 0, -.35, .018, .687, .085, .016, .003)
    for x in (-.295, .295):
        b("Vent", x, -.414, .223, .047, .012, .33)
    b("Vent", -.175, -.345, .009, .274, .057, .009)
    b("Graphite", -.175, -.345, .003, .262, .044, .006)
    b("Vent", .056, -.345, .009, .137, .048, .008)
    b("LampRecord", .004, -.346, .004, .015, .004, .003)
    for i in range(6):
        b("Graphite", .152+.031*i, -.358, .005, .028, .022, .013)
    # A second cassette abandoned on the lid. The two reels, hubs and
    # label strip read in silhouette without a written explanation.
    b("Vent", -.114, .301, .14, .191, .028, .108, .003)
    b("Deck", -.114, .302, .0855, .152, .012, .002, .0004)
    for x in (-.164, -.064):
        a.rod("Deck", (x,.315,.14), (x,.316,.14), .024, 16)
        a.rod("Vent", (x,.316,.14), (x,.317,.14), .012, 10)
    return a.finish()


PARTS = {
    "HatHero": (hat, 0),
    "FlyPull": (fly_pull,),
    "HatKeeper": (hat, 1),
    "HatArtist": (hat, 2),
    "HatForeman": (hat, 3),
    "TinselArtist": (tinsel, False),
    "TinselForeman": (tinsel, True),
    "Glass": (glass,),
    "Tree": (tree,),
    "TransitionStar": (transition_star,),
    "Pines": (pines,),
    "Garland": (garland,),
    "Table": (table,),
    "Bottle": (bottle,),
    "WineSpill": (wine_spill,),
    "Cork": (cork,),
    "Stream": (stream,),
    "Mandarin": (mandarin,),
    "Ornament": (ornament,),
    "Stool": (stool,),
    "FaustCrate": (faust_crate,),
    "FaustParcel": (faust_parcel,),
    "Carrot": (carrot,),
    "Graver": (graver,),
    "Bench": (bench,),
    "ChaletA": (chalet, True),
    "ChaletB": (chalet, False),
    "GableClock": (gable_clock,),
    "Snow": (snow,),
    "Receiver": (receiver,),
}


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument(
        "--model-dir", type=Path, default=ROOT / "Assets/Resources/NewYearSet"
    )
    parser.add_argument("--validate-only", action="store_true")
    parser.add_argument("--only", nargs="+", choices=PARTS)
    args = parser.parse_args(sys.argv[sys.argv.index("--") + 1 :])
    args.model_dir.mkdir(exist_ok=True, parents=True)
    filename = "NewYearSet.json"
    manifest = (
        json.loads((ROOT / "Assets/Resources/NewYearSet" / filename).read_text())
        if args.only
        else {}
    )
    for key, (make, *params) in PARTS.items():
        if args.only and key not in args.only:
            continue

        def generate(make=make, key=key, params=params):
            port.base.reset()
            item = make(theater.House(key), *params)
            return item, port.describe(item)

        _, first = generate()
        root, metrics = generate()
        assert first == metrics and 0 < metrics["triangles"] < 23000, key
        if key == "Receiver":
            assert metrics["bounds_min"][1] == -.42
            glass = next(o for o in root.children_recursive if o.name.startswith("LampTube__"))
            assert abs(glass.dimensions.x - .62) < .0001
            assert abs(glass.dimensions.z - .465) < .0001
        if key == "Glass":
            assert abs(metrics["bounds_max"][1] - 0.14) < 0.002
        if key == "WineSpill":
            lo, hi = metrics["bounds_min"], metrics["bounds_max"]
            assert lo[1] == 0 and hi[1] == 0.0027
            assert -0.27 <= lo[0] < -0.21 and 0.26 < hi[0] <= 0.27
            assert -0.17 <= lo[2] < -0.14 and 0.16 < hi[2] <= 0.17
            meshes = [o.name for o in root.children_recursive if o.type == "MESH"]
            assert meshes == ["WineSpill__SteelLight"]
        if key == "Bench":
            assert metrics["bounds_min"] == [-0.19, 0, -0.14]
            assert metrics["bounds_max"] == [0.19, 0.934, 0.14]
        heights = {
            "FlyPull": (-.020, .006),
            "Bottle": (-0.115, 0.217),
            "Cork": (-0.022, 0.024),
            "Stream": (0.0, 1.0),
            "Stool": (0.0, 0.46),
            "FaustCrate": (0.0, 0.46),
            "FaustParcel": (0.0, 0.398),
            "Carrot": (-0.115, 0.104),
            "Graver": (-0.093, 0.108),
            "Ornament": (-0.083, 0.139),
            "Mandarin": (-0.039, 0.056),
        }
        if key in heights:
            lo, hi = heights[key]
            assert (
                abs(metrics["bounds_min"][1] - lo) < 0.004
                and abs(metrics["bounds_max"][1] - hi) < 0.004
            ), key
        if key.startswith("Hat"):
            assert metrics["bounds_min"][1] == 0
        if key == "Tree":
            assert abs(metrics["bounds_max"][1] - 4.8) < 0.025
        if key == "GableClock":
            assert metrics["bounds_max"][2] == 0
            assert metrics["bounds_max"][1] == .953
            parts = {o.name.split("__")[0]: o for o in root.children_recursive if o.type == "MESH"}
            for hand in ("HourHand", "MinuteHand", "SecondHand"):
                assert parts[hand].location.length < 1e-6
            # Keep the outer edge under the rafters and above the upper sash.
            assert 4.13 < 5.18-.953 and 5.18+.953*(1+.49**2)**.5 < 6.72-.31
        if key == "TransitionStar":
            assert metrics["bounds_min"] == [-0.09511, -0.08090, -0.017]
            assert metrics["bounds_max"] == [0.09511, 0.1, 0.017]
        if not args.validate_only:
            port.base.export(root, args.model_dir / (key + ".fbx"))
        manifest[key] = metrics
        print(key, metrics["triangles"], metrics["bounds_min"], metrics["bounds_max"])
    path = args.model_dir / filename
    manifest = {key: manifest[key] for key in PARTS}
    if args.validate_only:
        assert json.loads(path.read_text()) == manifest
    else:
        path.write_text(json.dumps(manifest, indent=2) + "\n")


if __name__ == "__main__":
    main()
