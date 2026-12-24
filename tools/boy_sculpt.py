"""Child-scale facial relief and tailoring for the fair, street and choir boys.

All coordinates are Unity metres, +Z forward. Face loops continue into the
lids, nose and lips. Pigment is constant on a polygon, including the teeth.
"""
from __future__ import annotations

import math
from itertools import pairwise

# Skin, sclera, iris, pupil, lid, brow, upper lip, lower lip, mouth, teeth and nostrils.
PIGMENTS = (0xB79173, 0xD7C6AB, 0x625437, 0x322C24, 0x6B4938, 0x593F2E,
            0x905C4D, 0xAB6E5C, 0x482B28, 0xCCB599, 0x784838)
ROWS = (1.057, 1.068, 1.080, 1.094, 1.106, 1.114, 1.118, 1.119, 1.1195,
        1.120, 1.121, 1.125, 1.131, 1.137, 1.140, 1.144, 1.154,
        1.165, 1.171, 1.174, 1.177, 1.180, 1.183, 1.185, 1.190, 1.195,
        1.200, 1.205, 1.220, 1.238, 1.256, 1.272, 1.285, 1.292)
# Concentrate radial samples on the facial plane. The original back and
# scalp profile still fit all three hairstyles and the cap.
COLUMNS = (0, 4, 7, 11, 13, 15, 18, 19.5, 21.5, 23, 25, 27, 30, 33, 40,
           53, 70, 90, 112.5, 135, 157.5, 180)
SHAPES = ("Boy.Broad", "Boy.Taper", "Boy.Blink", "Boy.Sing", "Boy.Choir", "Boy.Look")


def pigment(y, angle):
    if 13 < angle < 33:
        if 1.171 <= y < 1.183:
            if 19.5 < angle < 25 and 1.174 <= y < 1.180:
                return 3
            if 18 < angle < 27:
                return 2
            return 1
        if y == 1.183:
            return 4
    if 11 < angle < 33 and y == 1.195:
        return 5
    if angle < 15:
        return {1.114: 7, 1.118: 8, 1.119: 8, 1.1195: 9, 1.120: 8, 1.121: 6}.get(y, 0)
    return 0


def bell(value, centre, radius):
    return math.exp(-((value - centre) / radius) ** 2)


def head(profile, loft):
    """Keep mouth/socket alignment and share the skin through both eyelids."""
    sides = 2 * (len(COLUMNS) - 1)
    points, faces = loft([(y, 1, 1, 0) for y in ROWS], sides)
    colours = [0, 0]  # loft caps
    shapes = {name: [] for name in SHAPES}
    for row, y in enumerate(ROWS):
        low, high = next((a, b) for a, b in pairwise(profile) if a[0] <= y <= b[0])
        t = (y - low[0]) / (high[0] - low[0])
        rx, rz, centre = [a + t * (b - a) for a, b in zip(low[1:], high[1:])]
        for column in range(sides):
            offset = sides // 2 - column
            angle = COLUMNS[abs(offset)]
            if row + 1 < len(ROWS):
                middle = (angle + COLUMNS[abs(offset - 1)]) * .5
                colours.append(10 if y == 1.137 and 4 < middle < 7 else pigment(y, middle))
            theta = math.radians(angle)
            x = math.copysign(rx * math.sin(theta), offset)
            z = centre + rz * math.cos(theta)
            front = max(0., math.cos(theta))
            cheek = bell(abs(x), .046, .025) * bell(y, 1.152, .024)
            chin = bell(x, 0, .034) * bell(y, 1.092, .018)
            bridge = bell(x, 0, .010) * bell(y, 1.160, .022)
            tip = bell(x, 0, .011) * bell(y, 1.144, .009)
            wing = bell(abs(x), .011, .005) * bell(y, 1.141, .006)
            socket = bell(abs(x), .036, .024) * bell(y, 1.177, .015)
            brow = bell(abs(x), .036, .022) * bell(y, 1.196, .006)
            orbit = ((abs(x) - .036) / .022) ** 2 + ((y - 1.177) / .009) ** 2
            eye = .008 * math.exp(-orbit) + .003 * bell(orbit, .78, .48)
            lips = bell(x, 0, .020) * (.004 * bell(y, 1.125, .004) +
                                       .005 * bell(y, 1.114, .004))
            muzzle = bell(x, 0, .029) * bell(y, 1.120, .013)
            z += front * (.006 * cheek + .009 * chin + .011 * bridge + .011 * tip +
                          .007 * wing - .006 * socket + .004 * brow + eye + .008 * muzzle + lips)
            height = y
            closed_y, closed_z = y, z
            open_y, open_z = y, z
            if 13 <= angle <= 33 and 1.171 <= y <= 1.185:
                arch = .27 + .73 * math.sqrt(max(0., 1 - ((angle - 23) / 10) ** 2))
                line = 1.177 - (angle - 23) * .00016
                height = line + (y - 1.177) * arch
                # Curve the iris and pupil margins toward each lid.
                x -= math.copysign(.0023, x) * (angle - 22.5) / 4.5 * bell(angle, 22.5, 5) * min(1., ((y - 1.177) / .005)**2)
                closed_y = line - .001 * arch + (height - line) * .012
                if y == 1.185:
                    closed_y += .0015 * arch
                # Sclera and pupil fold back underneath the upper lid.
                closed_z = z - .0025 * bell(y, 1.177, .003)
            if 11 <= angle <= 33 and 1.190 <= y <= 1.205:
                height += .003 * bell(angle, 24, 8) - .001 * bell(angle, 13, 5)
                closed_y = height
            if angle < 15 and 1.106 <= y <= 1.131:
                span = max(0., 1 - (angle / 15) ** 2)
                height = y + .0015 * (1 - span) * bell(y, 1.120, .007)
                fold = {1.118: .001, 1.119: .003, 1.1195: .0035, 1.120: .003, 1.121: .001}
                z -= fold.get(y, 0.) * span
                drop = {1.106: .006, 1.114: .009, 1.118: .010, 1.119: .009,
                        1.1195: .001, 1.120: -.001, 1.121: -.001}
                open_y = height - drop.get(y, 0.) * span
                open_z = z + (.001 if y == 1.1195 else 0.) * span
                closed_y, closed_z = height, z
            elif y <= 1.106:
                open_y -= .005 * bell(x, 0, .036) * bell(y, 1.090, .018) * front
            else:
                open_y = height
            jaw = x * bell(y, 1.120, .040)
            points[row * sides + column] = (x, height, z)
            lift = .002 * front * bell(y, 1.197, .009)
            shapes["Boy.Broad"].append((x + .065 * jaw, height + lift, z + front * (.003 * cheek - .002 * tip)))
            shapes["Boy.Taper"].append((x - .075 * jaw, height - lift, z + front * (.002 * bridge + .002 * chin)))
            shapes["Boy.Blink"].append((x, closed_y, closed_z))
            shapes["Boy.Sing"].append((x, open_y, open_z))
            shapes["Boy.Choir"].append((x + .003 * socket * front * math.sin(theta * 3),
                                         height, z + .003 * front * (muzzle - cheek)))
            shapes["Boy.Look"].append((x + .002 * socket * front, height + lift, z))
    if len(colours) != len(faces) or set(colours) != set(range(len(PIGMENTS))):
        raise RuntimeError("Incomplete sculpted head pigments")
    return (points, faces), colours, shapes


def tailor(parts):
    """Continuous slope at the shoulder seam, arm ease, knees and shoe roll."""
    for part in parts:
        role = part.name.split("_")[-1]
        for (points, _), _, _, _ in part.components:
            for i, (x, y, z) in enumerate(points):
                side = abs(x)
                if role in {"Body", "Torso", "Vest", "Closure"} or role.startswith("Sleeve."):
                    # Share the same cut across both layers and both sides of the armhole.
                    z *= 1 + .052 * bell(y, .918, .057) * bell(side, .055, .084)
                    if role.startswith("Sleeve."):
                        y -= (.006 + .022 * min(1., max(0., (side - .117) / .074))) * bell(y, 1.009, .051)
                        x *= 1 - .11 * bell(y, 1.01, .029) * bell(side, .121, .034)
                        z += (z - .012) * (.085 * bell(y, .906, .037) +
                                           .068 * bell(y, .793, .034) - .041 * bell(y, .856, .019))
                    elif role == "Body" and part.outfit == "Raincoat":
                        # Keep both upper thighs underneath the loose raincoat hem.
                        flare = bell(y, .58, .052) * min(1., side / .10)
                        x *= 1 + .071 * flare
                        z *= 1 + .20 * flare
                elif role == "Trousers":
                    z += .005 * bell(y, .340, .025) * max(0., z / .070)
                    z -= .004 * bell(y, .240, .049) * max(0., -z / .025)
                elif role.startswith("Boots."):
                    z += .005 * bell(y, .045, .023) * max(0., z / .140)
                    y += .005 * max(0., (z - .085) / .064) ** 2
                elif role.startswith("Hand."):
                    z += .002 * bell(y, .680, .012) * bell(side, .299, .020)
                elif role == "Neck":
                    x *= 1 + .19 * bell(y, 1.016, .013)
                elif role == "Hair" and part.outfit != "Quilted":
                    # Flatten the conical peak and offset the swept front hairline.
                    row, around = divmod(i, 24)
                    phase = around * math.tau / 24
                    sweep = 1 if part.outfit == "Raincoat" else -1
                    crown = bell(row, 9, .84)
                    ridge = .011 * crown + .002 * math.sin(phase * 6 + row * .42) * bell(row, 3, 3)
                    x += ridge * math.cos(phase) + sweep * .005 * (row / 10) ** 2
                    z += ridge * math.sin(phase)
                    y -= .010 * bell(row, 0, 1.65) * bell(x, sweep * .032, .022) * max(0., z / .075)
                points[i] = (x, y, z)
