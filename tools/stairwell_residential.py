"""Residential stair core, Unity metres. Group immobile details by finish, never by instance."""

from collections import defaultdict
from random import Random

import interior_kit as kit
from stairwell_clutter import under_stairs


def residential(add, box, swap, move, turn):
    groups = defaultdict(list)
    rng = Random(471)
    plaster, enamel, steel, iron = "Limewash", "Dado", "Steel", "Iron"
    wood, cream, rust, dirt = "Joinery", "Ivory", "Oxide", "Grime"

    def block(finish, x, y, z, w, h, d, cut=0):
        groups[finish].append(box((w, h, d), (x, y, z), cut))

    def pipe(finish, x, y, z, radius, length, horizontal=False):
        v, f = kit.lathe([(radius, -length / 2), (radius, length / 2)], 10)
        if horizontal:
            v = [(c, b, -a) for a, b, c in v]
        groups[finish].append(move((v, f), (x, y, z)))

    def slope(finish, x, y, z, w, h, depth, rise):
        v, f = box((w, h, depth), cut=0.004)
        groups[finish].append(
            move(([(a, b, c + b * rise / depth) for a, b, c in v], f), (x, y, z))
        )

    def speck(finish, x, y, z, w, h, side=0):
        # Paint islands in shallow relief, with broken edges and narrow runnels.
        poly = [
            (-0.48, 0.18),
            (-0.37, -0.32),
            (-0.17, -0.47),
            (0.08, -0.3),
            (0.33, -0.42),
            (0.48, 0.21),
            (0.23, 0.48),
            (-0.29, 0.39),
        ]
        g = kit.prism(
            [(a * w, (b + rng.uniform(-0.09, 0.09)) * h) for a, b in poly], 0.003
        )
        groups[finish].append(move(turn(g, side), (x, y, z)))

    # Structural core. The lobby widens to a cross passage at each flat.
    for side in (-1, 1):
        x = side * 1.9
        block(plaster, x + side * 0.09, 4.68, 0.5, 0.18, 9.36, 5.6)
        block(plaster, side * 3.04, 4.68, -2.21, 2.28, 9.36, 0.18)
        for level in (0, 3.2, 6.4):
            # Real reveals for the doors at either end of the cross passage.
            z = -3.72 if side == 1 else -3.5
            # Recess the masonry behind the live metal jamb and lintel.
            # Their inner faces are exposed when the door swings open.
            clearance = .012 if side == 1 and level == 3.2 else 0.
            reveal = .62 + clearance
            for lo, hi in ((-4.68, z - reveal), (z + reveal, -2.3)):
                block(
                    plaster, side * 4.3, level + 1.6, (lo + hi) / 2, 0.24, 3.2, hi - lo
                )
                block(
                    enamel,
                    side * 4.175,
                    level + 0.685,
                    (lo + hi) / 2,
                    0.012,
                    1.37,
                    hi - lo,
                )
            block(plaster, side * 4.3, level + 2.76 + clearance / 2, z,
                  .24, .88 - clearance, 2 * reveal)
            block(enamel, side * 3.04, level + 0.685, -2.306, 2.28, 1.37, 0.014)
            block(iron, side * 3.04, level + 1.387, -2.31, 2.28, 0.035, 0.016)
            if level == 6.4:
                continue
            # The return wall starts a half-storey higher on the right.
            base = level + (0 if side == -1 else 1.6)
            rise = -1.6 * side
            for off, h, finish in (
                (0.685, 1.37, enamel),
                (1.39, 0.04, iron),
                (0.06, 0.12, iron),
            ):
                slope(finish, side * 1.891, base + 0.8 + off, -0.8, 0.018, h, 3, rise)
            block(enamel, side * 1.891, level + 2.285, 1.98, 0.018, 1.37, 2.56)
            block(iron, side * 1.89, level + 2.99, 1.98, 0.02, 0.04, 2.56)
            for i in range(26):
                p = rng.random()
                height = base + 0.8 + (p - 0.5) * rise
                speck(
                    rng.choice([dirt, "Repair", plaster]),
                    side * 1.881,
                    height + rng.choice([0.21, 1.28, 0.88]) + rng.uniform(-0.06, 0.05),
                    -2.18 + p * 2.75,
                    rng.uniform(0.03, 0.28),
                    rng.uniform(0.015, 0.12),
                    90,
                )
            for j in range(10):
                z = -2.15 + j * 0.3
                top = base + (0.16 * (j + 1) if side == -1 else 0.16 * (10 - j))
                block(iron, side * 1.87, top + 0.052, z, 0.03, 0.108, 0.301, 0.004)
                # Dark aggregate chips around the edges of the nosings.
                if rng.random() < 0.7:
                    block(
                        dirt,
                        side * rng.uniform(0.32, 1.78),
                        top - 0.008,
                        z + side * 0.158,
                        rng.uniform(0.03, 0.13),
                        0.014,
                        0.006,
                        0.002,
                    )
            slope("Soffits", side * 1.05, base + 0.68, -0.8, 1.65, 0.245, 3.01, rise)
            # One railing per exposed edge. Narrow flat rods into a continuous steel stringer.
            x = side * 0.237
            slope(steel, x, base + 1.704, -0.8, 0.052, 0.046, 3.01, rise)
            slope(steel, x, base + 0.797, -0.8, 0.073, 0.145, 3.01, rise)
            for j in range(21):
                p = 0.012 + j * 0.0488
                y = base + 0.8 + (p - 0.5) * rise
                thick = 0.044 if j % 5 == 0 else 0.021
                block(steel, x, y + 0.465, -2.3 + p * 3, thick, 0.91, thick)
                if j % 5 == 0:
                    block(rust, x, y + 0.126, -2.3 + p * 3, 0.057, 0.097, 0.057, 0.003)
            # Matching wooden rail along the wall, on five cast brackets.
            for j in range(5):
                p = 0.08 + 0.21 * j
                y = base + 0.8 + (p - 0.5) * rise
                block(steel, side * 1.815, y + 0.83, -2.3 + p * 3, 0.16, 0.04, 0.04)
                block(steel, side * 1.75, y + 0.87, -2.3 + p * 3, 0.04, 0.13, 0.04)
                block(
                    iron,
                    side * 1.879,
                    y + 0.83,
                    -2.3 + p * 3,
                    0.026,
                    0.14,
                    0.086,
                    0.004,
                )

    for y in (1.6, 3.2, 4.8):
        z = -2.3 if y == 3.2 else 0.7
        block(wood, 0, y + 0.953, z, 0.55, 0.087, 0.087, 0.014)
        block(steel, 0, y + 0.881, z, 0.5, 0.07, 0.048)
        block(steel, 0, y + 0.45, z, 0.048, 0.91, 0.048)
    block(plaster, 0, 5.86, -4.78, 8.4, 7.0, 0.2)
    for a, b in ((-4.2, -2.31), (-0.59, 4.2)):
        block(plaster, (a + b) / 2, 1.18, -4.78, b - a, 2.36, 0.2)
    for y in (0, 3.2, 6.4):
        for a, b in ((-4.2, -2.31), (-0.59, 4.2)) if not y else ((-4.2, 4.2),):
            block(enamel, (a + b) / 2, y + 0.685, -4.674, b - a, 1.37, 0.014)
            block(iron, (a + b) / 2, y + 1.39, -4.67, b - a, 0.04, 0.02)
            block(iron, (a + b) / 2, y + 0.055, -4.66, b - a, 0.11, 0.042, 0.006)
        for i in range(20):
            x = rng.uniform(-4, 4)
            if not y and -2.49 < x < -0.41:
                continue
            speck(
                rng.choice([dirt, "Repair", plaster]),
                x,
                y + rng.uniform(0.14, 1.29),
                -4.666,
                rng.uniform(0.02, 0.36),
                rng.uniform(0.02, 0.14),
            )
        # Bell wiring, with conduit passing through the ceiling.
        block(iron, 3.75, y + 1.48, -4.62, 0.047, 2.96, 0.05, 0.005)
        block(cream, 3.73, y + 2.49, -4.59, 0.19, 0.16, 0.085, 0.011)
        for side in (-1, 1):
            block(iron, side * 4.11, y + 2.49, -3.5, 0.028, 0.023, 2.34)
            block(iron, side * 4.065, y + 1.97, -2.82, 0.025, 1.05, 0.025)
            block(wood, side * 4.115, y + 1.42, -2.82, 0.13, 0.135, 0.095, 0.008)
            block(cream, side * 4.042, y + 1.42, -2.82, 0.035, 0.061, 0.044, 0.008)
        block(iron, 0, y + 2.49, -4.62, 8.25, 0.026, 0.029)
        for i in range(13):
            block(steel, i * 0.64 - 3.84, y + 2.49, -4.64, 0.034, 0.065, 0.086)
        # Old flats: padded fronts on the left, painted panels on the right.
        for side in (-1, 1):
            z = -3.72 if side == 1 else -3.5
            if side == 1 and y == 3.2:
                # The live door owns its peephole, including the sweep through the opening.
                continue
            color = "Leather" if side == -1 and y else "Door"
            block(color, side * 4.19, y + 1.16, z, 0.135, 2.32, 1.24, 0.017)
            for sign in (-1, 1):
                block(
                    wood,
                    side * 4.14,
                    y + 1.19,
                    z + sign * 0.65,
                    0.205,
                    2.38,
                    0.125,
                    0.012,
                )
                block(
                    iron,
                    side * 4.072,
                    y + 1.12 + sign * 0.75,
                    z - 0.57,
                    0.085,
                    0.17,
                    0.043,
                    0.006,
                )
                if color == "Leather":
                    for j in range(13):
                        block(
                            "Brass",
                            side * 4.11,
                            y + 0.12 + j * 0.17,
                            z + sign * 0.535,
                            0.04,
                            0.025,
                            0.025,
                            0.006,
                        )
            block(wood, side * 4.14, y + 2.37, z, 0.205, 0.14, 1.42, 0.01)
            block(iron, side * 4.09, y + 1.1, z + 0.445, 0.08, 0.29, 0.091, 0.009)
            block("Brass", side * 4.015, y + 1.15, z + 0.37, 0.103, 0.045, 0.196, 0.009)
            block("Brass", side * 4.101, y + 1.57, z, 0.05, 0.043, 0.043, 0.009)
            block(wood, side * 4.065, y + 0.016, z, 0.261, 0.032, 1.3, 0.008)
            if y != 6.4:
                block("Mat", side * 3.61, y + 0.009, z, 0.58, 0.018, 0.88, 0.006)
                for j in range(8):
                    block(
                        iron,
                        side * (3.393 + j * 0.062),
                        y + 0.019,
                        z,
                        0.016,
                        0.004,
                        0.81,
                    )
    windows(block, pipe, speck)
    gate(block, pipe, slope)
    lobby(block, pipe, speck, rng)
    under_stairs(groups, box, move, turn)
    # The lower pour meets the sloped slab halfway through its thickness.
    # Leave the upper flights open. The first landing closes the back of the recess.
    section = [(-2.05, 0), (.7, 0), (.7, 1.48), (-2.05, .013)]
    groups["Stair base"].append(move(turn(kit.prism(section, 1.636), -90), (-1.05, 0, 0)))
    block("Soffits", 0, .685, 1.975, 3.8, 1.37, 2.55, .006)

    # Flush enamel ceiling rose, rolled rim and opal bowl over the second flat.
    for finish, profile in (
        ("Iron", [(.184,2.875), (.192,2.889), (.192,2.923), (.158,2.963)]),
        ("Brass", [(.181,2.863), (.19,2.881)]),
        ("Porch glass", [(.055,2.748), (.128,2.773), (.17,2.821), (.175,2.87)]),
    ):
        groups[finish].append(move(kit.lathe(profile, 12), (3.46, 0, -3.72)))
    for label, solids in groups.items():
        geometry = kit.merge_all(solids)
        lo, hi = kit.bounds(geometry)
        pos = swap(tuple((a + b) / 2 for a, b in zip(lo, hi)))
        size = swap(tuple(b - a for a, b in zip(lo, hi)))
        add(
            "Walkup " + label,
            size,
            "residential",
            geometry=move(geometry, tuple(-v for v in pos)),
            position=pos,
        )


def windows(block, pipe, speck):
    # Deep masonry pockets, opaque frosted glazing, double sashes and old putty.
    for sign in (-1, 1):
        block("Limewash", sign * 1.65, 4.68, 3.39, 0.78, 9.36, 0.28)
        pipe("Ivory", sign * 1.68, 4.68, 3.04, 0.054, 9.36)
        for j in range(6):
            pipe("Oxide", sign * 1.68, 0.51 + j * 1.59, 3.04, 0.072, 0.085)
            block("Steel", sign * 1.68, 0.51 + j * 1.59, 3.15, 0.057, 0.057, 0.22)
    for lo, hi in ((0, 2.43), (4.35, 5.63), (7.55, 9.36)):
        block("Limewash", 0, (lo + hi) / 2, 3.39, 2.52, hi - lo, 0.28)
    for base in (1.6, 4.8):
        block("Soffits", 0, base - 0.12, 2.93, 3.8, 0.24, 0.68, 0.005)
        block("Dado", 0, base + 0.41, 3.244, 2.52, 0.82, 0.015)
        block("Ivory", 0, base + 0.815, 3.2, 2.81, 0.089, 0.52, 0.013)
        block(
            "Glass" if base < 2 else "High glass",
            0,
            base + 1.79,
            3.398,
            2.54,
            1.94,
            0.045,
        )
        for x in (-1.22, -0.44, 0.44, 1.22):
            block("Ivory", x, base + 1.79, 3.313, 0.102, 1.93, 0.16, 0.009)
            block("Joinery", x, base + 1.79, 3.222, 0.026, 1.93, 0.031, 0.004)
            for y in (1.08, 2.38):
                block("Oxide", x - 0.042, base + y, 3.215, 0.021, 0.14, 0.025)
        for y in (0.89, 2.21, 2.71):
            block("Ivory", 0, base + y, 3.31, 2.51, 0.084, 0.152, 0.007)
        for x in (-0.355, 0.355):
            block("Brass", x, base + 1.57, 3.194, 0.083, 0.031, 0.082, 0.005)
        for x in (-1.16, 0.97, 1.12):
            speck("Grime", x, base + 0.622, 3.234, 0.057, 0.33)
        for i in range(14):
            x = -0.97 + 0.148 * i
            block("Ivory", x, base + 0.432, 3.013, 0.114, 0.542, 0.174, 0.024)
            block("Grime", x, base + 0.426, 2.923, 0.057, 0.391, 0.009, 0.002)
        for y in (0.23, 0.636):
            pipe("Ivory", 0, base + y, 3.04, 0.039, 3.4, True)
            pipe("Oxide", 1.32, base + y, 3.04, 0.062, 0.105, True)
        pipe("Oxide", 1.32, base + 0.693, 3.04, 0.022, 0.119)
        pipe("Door", 1.32, base + 0.76, 3.04, 0.092, 0.024)
        for i in range(21):
            x = -0.4 + i * 0.076
            block("Steel", x, base + 0.56, 2.67, 0.024, 1.11, 0.027)
        for x in (-1.79, -0.9, -0.18, 1.22, 1.79):
            block("Steel", x, base + 0.56, 2.67, 0.046, 1.12, 0.046, 0.004)
            block("Oxide", x, base + 0.046, 2.67, 0.11, 0.092, 0.109, 0.004)
        for y in (0.17, 1.074):
            block("Steel", 0, base + y, 2.67, 3.8, 0.05, 0.054, 0.006)
        # A wide timber landing cap supports all four paws.
        if base == 1.6:
            # Keep the lip flush with the rail, avoid coplanar top faces.
            for sign in (-1, 1):
                block(
                    "Joinery",
                    -0.54,
                    base + 1.116,
                    2.67 + sign * 0.111,
                    0.94,
                    0.086,
                    0.13,
                    0.006,
                )
            for x in (-0.9, -0.18):
                block("Steel", x, base + 1.062, 2.67, 0.049, 0.038, 0.302, 0.004)


def gate(block, pipe, slope):
    metal = "Locked grille"
    # Keep the corner on the inner rail of the gated (negative X) flight.
    corner = -.17
    left, right = -1.9, corner + .0425
    posts = (-1.855, -1.543, -0.436, corner)
    for x in posts:
        block(metal, x, 4.68, -2.36, 0.077, 2.96, 0.089, 0.006)
        for y in (3.226, 6.134):
            block("Oxide", x, y, -2.36, 0.123, 0.052, 0.152, 0.004)
    for y in (3.245, 5.483, 6.11):
        block(metal, (left + right) / 2, y, -2.36, right - left, 0.078, 0.079, 0.004)
    # Fixed side panels and fanlight, with a separate inset hinged wicket.
    for a, b, divisions in zip(posts, posts[1:], (2, 8, 2)):
        for i in range(1, divisions):
            x = a + (b - a) * i / divisions
            block(metal, x, 5.79, -2.36, 0.023, 0.585, 0.026)
            if divisions == 2:
                block(metal, x, 4.36, -2.36, 0.027, 2.17, 0.027)
    # The wicket has play in the padlock. Never move the fixed panels,
    # fanlight, hinge pins or the railing along the upper flight.
    leaf = "Wicket"
    for x in (-1.46, -0.52):
        block(leaf, x, 4.36, -2.371, 0.049, 2.116, 0.062, 0.005)
    for y in (3.329, 3.684, 4.25, 5.06, 5.389):
        block(leaf, -0.99, y, -2.372, 0.94, 0.048, 0.058, 0.004)
    for j in range(7):
        block(leaf, -1.35 + j * 0.12, 4.36, -2.365, 0.027, 2.037, 0.028, 0.003)
    for y in (3.63, 4.959):
        pipe("Oxide", -1.5, y, -2.412, 0.031, 0.19)
        for k in (-1, 1):
            block(
                leaf if k > 0 else "Steel",
                -1.5 + k * 0.047,
                y + k * 0.041,
                -2.404,
                0.091,
                0.082,
                0.025,
                0.002,
            )
    block("Wicket plate", -0.566, 4.278, -2.407, 0.222, 0.334, 0.027, 0.008)
    for y in (4.207, 4.36):
        block(leaf, -0.625, y, -2.466, 0.026, 0.026, 0.106, 0.003)
    pipe("Wicket grip", -0.625, 4.281, -2.518, 0.024, 0.179)
    for x in (-0.507, -0.448):
        block("Oxide", x, 4.257, -2.466, 0.027, 0.061, 0.103, 0.006)
    # Exposed lock bow and worn keyway.
    for x in (-0.535, -0.416):
        pipe("Brass", x, 4.212, -2.488, 0.013, 0.127)
    pipe("Brass", -0.476, 4.259, -2.488, 0.013, 0.13, True)
    block("Oxide", -0.476, 4.145, -2.488, 0.158, 0.115, 0.076, 0.015)
    block("Iron", -0.476, 4.151, -2.528, 0.018, 0.035, 0.008, 0.004)
    for i in range(8):
        block("Oxide", -1.797 + 0.224 * i, 3.336, -2.403, 0.071, 0.066, 0.007)

    # Rise with the far handrail from the flat to the high landing. The
    # upper rail is free-standing here; only the foot saddles grip the wood.
    for y in (4.237, 5.483, 6.116):
        slope(metal, corner, y + .8, -.8, .056, .064, 3., 1.6)
    for i in range(23):
        t = i / 22
        post = i in (0, 11, 22)
        width = .052 if post else .024
        z = -2.30 + 3. * t
        block(metal, corner, 5.176 + 1.6*t, z, width, 1.88, width, .003)
        if post:
            block("Oxide", -.207, 4.206 + 1.6*t, z, .119, .052, .098, .005)


def lobby(block, pipe, speck, rng):
    # Continue the worn lower paint into the open ground-floor recess.
    block("Dado", 1.891, .57, -.8, .018, 1.14, 3)
    block("Iron", 1.89, 1.15, -.8, .02, .025, 3)
    block("Iron", 1.88, .054, -.8, .04, .108, 3, .004)
    block("Iron", -1.78, 2.203, -4.541, 0.39, 0.109, 0.127, 0.011)
    block("Steel", -1.553, 2.32, -4.49, 0.482, 0.039, 0.06, 0.006)
    block("Mat", -1.388, 0.009, -4.11, 1.837, 0.018, 0.971, 0.008)
    for i in range(15):
        block("Iron", -1.388, 0.02, -4.52 + i * 0.059, 1.79, 0.005, 0.023)
    # A row of enamel mailboxes. Bent lip, letter caught in slot, missing cover.
    block("Iron", 0.971, 1.298, -4.569, 2.46, 1.042, 0.222, 0.012)
    for i in range(6):
        for j in range(3):
            x, y = -0.027 + i * 0.4, 0.978 + j * 0.323
            if (i, j) != (2, 1):
                block(
                    "Steel" if (i + j) % 4 else "Door",
                    x,
                    y,
                    -4.432,
                    0.384,
                    0.307,
                    0.054,
                    0.008,
                )
                block("Iron", x, y + 0.079, -4.399, 0.277, 0.041, 0.018)
                block("Brass", x + 0.114, y - 0.069, -4.393, 0.039, 0.047, 0.028, 0.006)
                if (i, j) in ((2, 2), (0, 0), (4, 1)):
                    block("Paper", x, y + 0.039, -4.383, 0.18, 0.089, 0.009)
            else:
                block("Oxide", x, y - 0.13, -4.402, 0.377, 0.04, 0.121, 0.004)
    for level in (0, 3.2):
        block("Steel", -2.87, level + 1.445, -2.392, 1.04, 0.927, 0.166, 0.012)
        block("Door", -2.87, level + 1.445, -2.493, 0.966, 0.864, 0.05, 0.009)
        for i in range(5):
            block(
                "Iron", -2.852, level + 1.594 + i * 0.036, -2.521, 0.519, 0.014, 0.016
            )
        block("Brass", -2.475, level + 1.348, -2.536, 0.038, 0.142, 0.063, 0.005)
        for x in (-2.754, -2.814, -2.902):
            pipe("Iron", x, level + 2.42, -2.395, 0.018, 1.082)
        block("Joinery", 2.99, level + 1.52, -2.351, 1.35, 1.094, 0.089, 0.013)
        block("Mat", 2.99, level + 1.52, -2.398, 1.244, 0.992, 0.015)
        for j in range(16):
            x, y = rng.uniform(2.5, 3.45), level + rng.uniform(1.149, 1.874)
            speck(
                "Paper",
                x,
                y,
                -2.41 - j * 0.002,
                0.22 if j < 6 else 0.067,
                0.27 if j < 5 else 0.043,
            )
            block("Iron", x, y + 0.012, -2.414 - j * 0.002, 0.011, 0.011, 0.009)
    for i in range(23):
        x, z = rng.uniform(-0.02, 3.02), rng.uniform(-4.55, -4.34)
        block("Paper" if i % 4 else "Oxide", x, 0.004, z, 0.041, 0.008, 0.016)
