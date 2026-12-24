"""Bind-space detail for the receiver. Preserve skull, wrist and grip landmarks."""

import math
import random

import default_male_face as face
import npc_detail_geometry as geo
import staged_male_anatomy
from mathutils import Vector
from player_anatomy import bell

SKULL = (
    (1.657, 0.049, 0.052, -0.017),
    (1.678, 0.072, 0.073, -0.017),
    (1.702, 0.093, 0.091, -0.017),
    (1.726, 0.110, 0.104, -0.017),
    (1.750, 0.117, 0.112, -0.017),
    (1.776, 0.120, 0.119, -0.017),
    (1.802, 0.121, 0.123, -0.017),
    (1.827, 0.120, 0.122, -0.017),
    (1.852, 0.117, 0.118, -0.017),
    (1.877, 0.109, 0.109, -0.017),
    (1.902, 0.094, 0.095, -0.017),
    (1.925, 0.069, 0.073, -0.017),
)
EXPRESSIONS = (*face.NAMES[:7], "Face.Smirk", "Face.Grin")
NECK_RADIUS = 0.107


def neck():
    return geo.shell(
        (
            (1.535, NECK_RADIUS, 0.093, 0.004),
            (1.572, 0.102, 0.090, 0),
            (1.610, 0.086, 0.080, -0.009),
            (1.653, 0.075, 0.070, -0.013),
            (1.69, 0.066, 0.064, -0.013),
        ),
        20,
    )


def sculpt():
    scale = (SKULL[-1][0] - SKULL[0][0]) / 0.270
    sections = tuple((1.465 + (z - SKULL[0][0]) / scale, rx, ry, cy) for z, rx, ry, cy in SKULL)

    def profile(point):
        x, y, z = point
        a = abs(x)
        # The outer seam is also used by the rear cranium. Attenuate to
        # zero there, including on the much narrower bottom ring.
        front = min(1.0, max(0.0, (-y - 0.056) / 0.042))
        h = SKULL[0][0] + (z - 1.465) * scale
        if front > 0:
            eye = bell(a, 0.038, 0.025) * bell(z, 1.612, 0.019)
            x += math.copysign(0.006 * eye, x) if a > 0.012 else 0.0
            y -= 0.005 * bell(a, 0.040, 0.028) * bell(z, 1.630, 0.010)
            h += 0.015 * bell(a, 0.040, 0.046) * bell(z, 1.633, 0.013)
            x += (x - math.copysign(0.028, x)) * 0.32 * bell(z, 1.633, 0.009) * bell(a, 0.047, 0.024)
            y -= 0.004 * bell(a, 0.045, 0.019) * bell(z, 1.600, 0.006)
            y -= 0.003 * bell(a, 0.051, 0.026) * bell(z, 1.582, 0.015)
            # The beard grows from the jaw itself. Round the chin into
            # the lower lip and sweep the cheek line toward the sideburn.
            jaw = bell(z, 1.501, 0.039)
            cheek = bell(a, 0.054, 0.036) * bell(z, 1.533, 0.032)
            moustache = bell(a, 0.014, 0.015) * bell(z, 1.548, 0.005)
            depth = 0.014 * jaw + 0.008 * cheek + 0.009 * moustache
            y -= depth * front
            h -= 0.006 * jaw * front
            h += 0.019 * bell(z, 1.555, 0.035) * min(1.0, max(0.0, (a - 0.030) / 0.050)) * front
            h += 0.002 * bell(z, 1.553, 0.009) * bell(a, 0.012, 0.018)
            # Fine direction changes at the beard edge break up the
            # highlight without adding separate clumps to the chin.
            y -= 0.0018 * front * bell(z, 1.509, 0.025) * math.cos(184 * x + 18 * z)
            y += 0.006 * bell(z, 1.537, 0.008) * bell(a, 0.0, 0.020)
            y -= 0.009 * bell(z, 1.513, 0.016) * bell(a, 0.0, 0.036)
        return Vector((x, y, h))

    geometry, uvs, keys = staged_male_anatomy.mapped_face(sections, profile)
    points, faces = geometry
    # The two quiet reply beats are part of this character's existing
    # delivery. Raise one corner first, then carry the cheek with it.
    for name, both in (("Face.Smirk", False), ("Face.Grin", True)):
        offsets = []
        for x, y, z in points:
            front = min(1.0, max(0.0, (-y - 0.062) / 0.042))
            side = 1.0 if x > 0 else 0.65 if both else 0.03
            corner = bell(abs(x), 0.029, 0.016) * bell(z, 1.729, 0.021)
            cheek = bell(abs(x), 0.046, 0.023) * bell(z, 1.759, 0.025)
            smile = Vector(
                (
                    math.copysign(0.006 if both else 0.003, x) * corner,
                    0.004 * corner - 0.003 * cheek,
                    (0.008 if both else 0.006) * corner + 0.004 * cheek,
                )
            )
            offsets.append(smile * side * front)
        keys[name] = offsets
    return beard(points, faces, uvs, keys)


def beard(points, faces, uvs, keys):
    """Cut a continuous beard line through the cheeks. Vertices on a
    shared edge use the very same interpolation in all nine poses.
    """
    output, colours, cuts = [], [], {}
    hair = (11.5 / 12, 0.9375)

    def distance(p):
        x = abs(p.x)
        line = 1.741 + 0.004 * bell(x, 0.014, 0.011) - 0.006 * bell(x, 0.038, 0.015)
        line += 0.033 * min(1.0, max(0.0, (x - 0.040) / 0.064)) ** 1.5
        return p.z - line

    heights = list(map(distance, points))

    def split(i, j):
        edge = (min(i, j), max(i, j))
        if edge not in cuts:
            t = heights[i] / (heights[i] - heights[j])
            cuts[edge] = len(points)
            points.append(points[i].lerp(points[j], t))
            for offsets in keys.values():
                offsets.append(offsets[i].lerp(offsets[j], t))
        return cuts[edge]

    def emit(f, colour):
        output.append(tuple(f))
        colours.extend([colour] * len(f))

    cursor = 0
    for poly in faces:
        colour = uvs[cursor]
        cursor += len(poly)
        if colour[0] != 10.5 / 12:
            emit(poly, colour)
            continue
        parts = ([], [])
        for i, j in zip(poly, poly[1:] + poly[:1], strict=True):
            lower = heights[i] < 0
            parts[lower].append(i)
            if lower != (heights[j] < 0):
                k = split(i, j)
                parts[0].append(k)
                parts[1].append(k)
        for f, tint in zip(parts, (colour, hair), strict=True):
            if len(f) >= 3:
                emit(f, tint)

    # Short strokes change direction round the chin. Their roots inherit
    # the triangle's expression deltas. Leave the lip aperture clear.
    rng = random.Random(735)
    offset = 0
    for f in output.copy():
        shade = colours[offset]
        offset += len(f)
        if shade != hair:
            continue
        for j in range(1, len(f) - 1):
            ids = (f[0], f[j], f[j + 1])
            a, b, c = (points[k] for k in ids)
            normal = (b - a).cross(c - a)
            for _ in range(int(normal.length * 5100 + rng.random())):
                u, v = rng.random(), rng.random()
                if u + v > 1:
                    u, v = 1 - u, 1 - v
                root = a + (b - a) * u + (c - a) * v
                if root.z < 1.663 or (abs(root.x) < 0.032 and root.z > 1.712):
                    continue
                n = normal.normalized()
                tangent = n.cross(Vector((0, 0, 1))).normalized()
                origin = root + n * 0.0004
                tip = origin + n * 0.0012 + Vector((-0.025 * root.x, 0, -rng.uniform(0.003, 0.006)))
                edge = tangent * rng.uniform(0.0007, 0.0014)
                k = len(points)
                points.extend((origin - edge, origin + edge, tip))
                for deltas in keys.values():
                    da, db, dc = (deltas[i] for i in ids)
                    deltas.extend([da + (db - da) * u + (dc - da) * v] * 3)
                emit((k, k + 1, k + 2), (4.5 / 12, 0.9375))
    return (points, output), colours, keys


def palm(world):
    # From the shared wrist ring to the metacarpal heads. Flatten the
    # knuckle end across the four fingers instead of tapering to a pole.
    rows = (
        (0.0, 0.023, 0.017),
        (0.010, 0.026, 0.020),
        (0.020, 0.032, 0.022),
        (0.043, 0.040, 0.024),
        (0.061, 0.042, 0.022),
        (0.077, 0.041, 0.017),
        (0.084, 0.039, 0.013),
        (0.089, 0.035, 0.009),
    )
    rings = []
    for z, w, d in rows:
        ring = []
        for j in range(16):
            a = j * math.tau / 16
            x = math.copysign(abs(math.cos(a)) ** 0.73, math.cos(a))
            y = math.copysign(abs(math.sin(a)) ** 0.79, math.sin(a))
            ring.append(world((x * w, y * d, z - 0.003 * x * x)))
        rings.append(ring)
    return geo.loft(rings)


def finger(world, x, length):
    # Keep each fingertip, especially the glasses contact, fixed.
    end = 0.078 + length
    return [
        world((x * spread, y, 0.074 + (end - 0.074) * t))
        for t, y, spread in (
            (0, 0, 0.96),
            (0.22, -0.002, 1),
            (0.40, -0.005, 1.01),
            (0.53, -0.008, 1.01),
            (0.76, -0.014, 1.01),
            (0.91, -0.020, 1.0),
            (1, -0.023, 1.0),
        )
    ]


def arm_hair(geometry, side):
    """Lay tapered strokes on the actual arm triangles. Stay on the
    rigid spans between sleeve, elbow and wrist deformation bands.
    No separate renderer, material, alpha texture or simulation.
    """
    rng = random.Random(6127 if side == "L" else 2981)
    vertices, polygons = geometry
    weights = []
    # Start below the hem, skip the elbow hinge. The lower rows
    # narrow toward the wrist. Angle and length vary with the grain.
    for row, count in ((1, 100), (2, 37), (5, 65), (6, 190), (7, 204), (8, 137), (9, 39)):
        for i in range(count):
            j = (i * 7 + row) % 16
            a = row * 16 + j
            b = row * 16 + (j + 1) % 16
            p, q, s, r = (Vector(vertices[k]) for k in (a, b, a + 16, b + 16))
            u = rng.uniform(0.06, 0.94)
            v = rng.uniform(0.012, 0.60 if row in (2, 5, 9) else 0.952)
            # Match the fixed diagonal used for the underlying skin.
            if u >= v:
                root = p * (1 - u) + q * (u - v) + r * v
                normal = (q - p).cross(r - p).normalized()
            else:
                root = p * (1 - v) + s * (v - u) + r * u
                normal = (r - p).cross(s - p).normalized()
            across = (q - p).normalized()
            along = normal.cross(across).normalized()
            drift = 0.44 * math.cos(j * 0.65 + row * 0.33) + rng.uniform(-0.25, 0.25)
            length = rng.uniform(0.007, 0.017) * (0.72 if row in (1, 2, 5, 9) else 1.0)
            if row in (2, 5, 9):
                length *= 0.45 + 0.55 * (v if row == 5 else 1 - v)
            width = rng.uniform(0.00064, 0.00118)
            base = root + normal * 0.00045
            tip = base + (along + across * drift) * length + normal * rng.uniform(0.001, 0.0028)
            index = len(vertices)
            vertices.extend((base - across * width, base + across * width, tip))
            polygons.append((index, index + 1, index + 2))
            weights.extend([0.0 if row < 4 else 1.0] * 3)
    return weights
