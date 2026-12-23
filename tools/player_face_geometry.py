"""Sculpted facial planes and expression correctives on the production rig.

The mesh uses the same local 64 px coordinate system as both face atlases.
The mouth socket and the core skeleton remain fixed for physical contacts.
"""

from math import exp, sin

import player_portrait_planes as planes
from mathutils import Vector

SHAPES = ("Face.Jaw", "Face.Lids", "Face.WideEyes", "Face.Brows", "Face.Purse", "Face.Reveal")
COLUMNS = (0, 11, 17, 21, 25, 28, 32, 36, 39, 43, 47, 53, 64)
ROWS = (0, 11, 17, 22, 25, 28, 32, 36, 38, 40, 44, 47, 50, 54, 58, 64)
# Cross sections from hairline to turned-under beard. Keep the lip station
# at the original prop anchor. The outer columns wrap behind the sideburns.
PROFILES = (
    (1.694, .055, .062), (1.664, .080, .082), (1.624, .086, .088),
    (1.582, .086, .084), (1.542, .080, .073), (1.508, .072, .071),
    (1.462, .048, .050),
)
HEAD_RINGS = (
    (1.4880, .036, .038, -.002), (1.5060, .058, .057, -.007),
    (1.5360, .063, .067, -.012), (1.5790, .074, .076, -.015),
    (1.6230, .088, .081, -.013), (1.6720, .084, .079, -.007),
    (1.7090, .060, .056, -.003), (1.7222, .016, .016, .000),
)


def _bell(x, y, cx, cy, width, height):
    return exp(-((x - cx) / width) ** 2 - ((y - cy) / height) ** 2)


def ear_geometry(common, sign, scale):
    """Place the helix at brow height and the lobule beside the nasal base."""
    center = Vector((sign * .077, -.029, 1.589))
    points, faces = common.make_ellipsoid_geometry(center, Vector((.014, .015, .032)), 8, 5)
    for p in points:
        t = (p.z - center.z) / .032
        # The upper rim flares back. Tuck the lower half into the tapered jaw.
        p.x += sign * (.009*t - .006*exp(-((p.y+.035)/.009)**2 - (t/.55)**2))
        p.y += .006*t + .001*sign
        p *= scale
    return points, faces


def _point(x, y, grown=False):
    station = y * (len(PROFILES) - 1) / 64
    row = min(len(PROFILES) - 2, int(station))
    blend = station - row
    z, width, depth = (a + (b - a) * blend for a, b in zip(PROFILES[row], PROFILES[row + 1]))
    if not grown:
        # The clean jaw recedes under the lips. Keep the lip station unchanged.
        t = min(1., max(0., (y - 47.) / 11.))
        z += .006 * t
        depth += .002 * t
        width -= .006 * t + .006 * _bell(y, 0, 49, 0, 8, 1)
    side = x / 32 - 1
    edge = min(1., x / 11, (64 - x) / 11, y / 7, (64 - y) / 6)
    relief = (
        # Brow, recessed nasion at the inner canthi, then the nasal dorsum.
        .005 * _bell(x, y, 32., 21., 6., 3.2)
        - .002 * _bell(x, y, 32., 26., 5., 2.4)
        + .017 * _bell(x, y, 32., 34., 4.1, 5.8)
        + .011 * _bell(x, y, 32., 36.8, 6., 4.1)
        + .007 * _bell(x, y, 32., 38., 6., 3.2)
        + .008 * _bell(abs(x - 32), y, 6., 39., 2.8, 2.8)
        + .005 * _bell(x, y, 32., 47.2, 10., 2.5) + .0035 * _bell(x, y, 32., 56., 11., 4.)
    )
    # The zygoma slopes from the outer orbit towards the mouth, leaving
    # a shallow buccal hollow below it. Keep the inner cheek beside the nose.
    for eye, offset in ((21, -.35), (43, .3)):
        outward = (x-eye) * (1 if eye > 32 else -1)
        relief += (
            .009 * _bell(x, y, eye, 21.7 + offset, 8.5, 3.6)
            - .0055 * _bell(x, y, eye, 28.2 + offset, 7.8, 3.4)
            + .0024 * _bell(x, y, eye, 31.3 + offset, 6., 1.7)
            + .006 * _bell(outward, y, 5., 34.-.33*outward, 8., 5.4)
            - .004 * _bell(outward, y, 7., 42.-.38*outward, 5.8, 6.8)
            + .005 * _bell(outward, y, -2., 39., 4.5, 5.5)
        )
    # Break the bridge at the tip and turn the base in above the philtrum.
    relief += (-.002 * _bell(x, y, 32., 35., 3., 2.)
               + .004 * _bell(x, y, 32., 38., 4.2, 1.4)
               - .002 * _bell(x, y, 32., 40., 3.8, 1.8)
               + .002 * _bell(abs(x-32), y, 2.8, 42., 2., 3.)
               + .009 * _bell(x, y, 33, 57, 9., 3.5))
    # Rounded tip and alae. The turn below the brow stays at eye level.
    relief += (.004 * _bell(x, y, 32, 33, 3.8, 4.5)
               + .005 * _bell(abs(x-32), y, 4, 37, 2.4, 3.2)
               + .003 * _bell(x, y, 32, 40, 2.2, 1.1))
    cheek = _bell(abs(x-32), y, 18., 33., 8., 6.)
    hollow = _bell(abs(x-32), y, 19., 44., 7., 5.)
    dx = edge * (side * (.003 * cheek - .0018 * hollow) + .0015 * _bell(x, y, 32, 55, 10, 4))
    # A continuous pair of swept moustache ridges meets the cheek pads.
    # The centre gap leaves the straw, cigarette and drinking contact free.
    d = abs(x - 32)
    whiskers = _bell(d, y, 7., 43.5 + .15*d, 6., 2.6)
    fullness = _bell(d, y, 16., 51., 9., 9.)
    lower = min(1., max(0., (y - 26.) / 16.))
    wrap = abs(side)**3 * lower
    ridge = .008 * whiskers + .012 * fullness + .009 * _bell(x, y, 32, 58, 15, 4)
    if not grown:
        ridge *= .19
    chin = max(0., (y - 50.) / 14.)
    px = side * width * (.92 + lower * (.30 - .15 * side**2)) + dx
    # Roll the cheeks back into a tapered jaw. Keep both lip corners, the
    # bite and the nose on their original lateral stations.
    taper = .007 * _bell(y, 0, 30, 0, 9, 1) + .017 * _bell(y, 0, 47, 0, 12, 1)
    px -= side * max(0., (d - 11.) / 21.) * taper * (.78 if grown else 1.)
    py = -.033 - depth * (1 - .34 * side**2) - edge * (relief + ridge)
    py += wrap * (.010 + .038 * abs(side)**9) + .010 * chin**5
    pz = z + .023 * wrap * chin + .0015 * sin(x * .83) * chin
    if y == 38 and d <= 7:
        pz -= .0015 * (1. - d/7)
    # Tuck the temple into the skull to avoid a free edge casting a
    # diagonal shadow across the side of the head.
    if d == 32 and not grown:
        py = max(py, -.048 - .037 * _bell(y, 0, 10, 0, 12, 1) if y <= 32 else -.042)
        px *= .94 + .06 * _bell(y, 0, 15, 0, 10, 1)
    elif d == 21:
        px += side * (.006 * _bell(y, 0, 12, 0, 9, 1) + .005 * _bell(y, 0, 34, 0, 9, 1))
        py -= .003 * _bell(y, 0, 32, 0, 6, 1)
    # Fold the last row under the chin into the skull, including with jaw open.
    if y == 64:
        px *= .65
        py = -.039 + .022 * side**2
        pz = 1.510 + .016 * side**2
    # Support the lips in front of the curved arc of the teeth even at rest.
    if y in (44, 47, 50, 54) and d <= 11:
        py = min(py, -.114 + .000084*d*d + (.003 if y == 54 else 0.))
        # Roll both lips forward around the fixed seam. The upper bow has
        # two peaks, the lower lip a single, slightly fuller cushion.
        roll = (1. - (d/11)**2)**2
        if y == 44:
            py -= .004 * roll
            pz -= (.0031 - .0015 * _bell(d, 0, 4, 0, 2, 1)) * roll
        elif y == 50:
            py -= .0044 * roll
            pz += (.0018 if grown else -.001) * roll
        elif y == 47:
            pz += .0011 * _bell(d, 0, 4, 0, 2.6, 1) - .0019*(d/11)**2 + .00045 * side
    if not grown:
        # Cheek fat softens the planes under the eye and fills the jaw around
        # the fixed mouth. It wastes away with the beard and temple targets.
        pad = _bell(d, y, 18, 42, 7, 9)
        px += side * (.008 * pad + .003 * _bell(d, y, 22, 49, 6, 5))
        py -= edge * (.004 * pad + .004 * _bell(d, y, 8, 57, 10, 4)
                      + .004 * _bell(d, y, 0, 58, 10, 2.5)
                      + .003 * _bell(d, y, 17, 33, 6, 4))
        py += .001 * _bell(x, y, 32, 36, 4.8, 3.8)
        pz += .001 * _bell(d, y, 10, 47, 5, 3)
        pz -= .0045 * _bell(d, y, 0, 58, 14, 4)
        # Ease the forehead back under the side part. Keep the brow and
        # nasal root separate, with the break level with the inner canthi.
        py += .006 * _bell(y, 0, 10, 0, 6, 1)
        py += .002 * _bell(d, y, 11, 21, 9, 3)
    return Vector((px, py, pz))


def _face_delta(name, x, y, lower=False):
    eye = 21 if x < 32 else 43
    lid = _bell(x, y, eye, 26.5, 7., 3.6)
    brow = _bell(x, y, eye, 22., 8., 3.8)
    lips = _bell(x, y, 32., 49., 11., 6.5)
    if name == "Face.Reveal":
        # Two coincident edges at rest. Pin the corners while exposing the bite.
        curve = max(0., 1. - (abs(x-32)/11.)**2)
        lift = {44: .0061, 47: -.0086 if lower else .0082, 50: -.0066, 54: -.001}.get(y, 0.)
        return Vector((0., -.001*curve if y == 47 else 0., lift*curve))
    if name == "Face.Jaw":
        weight = max(0., min(1., (y - 47.) / 7.)) * (1. - abs(x / 32 - 1)**2)
        return Vector((0., .002 * weight, -.005 * weight))
    if name == "Face.Lids":
        return Vector((0., -.0005 * lid, -.0015 * lid))
    if name == "Face.WideEyes":
        return Vector((0., 0., .0034 * lid))
    if name == "Face.Brows":
        return Vector((0., -.001 * brow, .0037 * brow))
    return Vector(((32 - x) * .00030 * lips, -.0024 * lips, 0.))


def _grid():
    coords = [(x, y) for y in reversed(ROWS) for x in COLUMNS]
    # The lower lip needs its own vertices, including a separate normal.
    coords.extend((x, 47) for x in COLUMNS if 21 < x < 43)
    return coords


def author(builder, existing=None):
    coords = _grid()
    vertices = [_point(x, y) for x, y in coords]
    # Keep the top pigment strip out of the forehead. The covered corners
    # retain the original full UV extent for the atlas importer.
    # Keep speech local to the mouth. The old mapping stretched vowels over the chin.
    vmap = {44: 44, 47: 47.5, 50: 52, 54: 59.5, 58: 62}
    pixels = [(x, 4 if y == 0 and 0 < x < 64 else vmap.get(y, y)) for x, y in coords]
    controls = []
    width = len(COLUMNS)
    faces = []
    skin_count = len(ROWS)*width
    split = {coords.index(coords[i]): i for i in range(skin_count, len(coords))}
    for row in range(len(ROWS) - 1):
        for col in range(width - 1):
            i = row * width + col
            faces.append((i, i+1, split.get(i+1+width, i+1+width), split.get(i+width, i+width)))
    eyes = planes.sculpt(vertices, faces, pixels, controls)
    for i, control in enumerate(controls, len(coords)):
        if control and control[0] in ("jaw", "moustache"):
            # Retract the roots and ends under the skin on the clean Basis.
            v = vertices[i]
            if control[0] == "jaw":
                v.x *= .69
                v.y *= .71
                v.z = 1.54 + (v.z - 1.54)*.60
            else:
                v.y += .018
    points = [builder.v(*v) for v in vertices]
    if existing is None:
        face = builder.add_part("GEO_FaceSurface", (points, faces), "FaceAtlas", "details", "head",
                                "Body", "facial_atlas", origin=builder.bone_heads["head"])
    else:
        face = existing
        face.shape_key_clear()
        mesh = face.data
        mesh.clear_geometry()
        mesh.from_pydata([v - face.location for v in points], [], faces)
        mesh.update()
        (face.vertex_groups.get("head") or face.vertex_groups.new(name="head")).add(range(len(points)), 1., "REPLACE")
        for layer in list(mesh.uv_layers):
            mesh.uv_layers.remove(layer)
    # Smooth the continuous skin between planes. The solid features retain
    # their individual facets and crisp ridges.
    for polygon in face.data.polygons:
        polygon.use_smooth = (polygon.index < (len(ROWS)-1)*(width-1)
                              or any(controls[i-len(coords)] and controls[i-len(coords)][0] == 'lid'
                                     for i in polygon.vertices if i >= len(coords)))
    face.shape_key_add(name="Basis", from_mix=False)
    for name in SHAPES:
        key = face.shape_key_add(name=name, from_mix=False)
        key.value = 0.
        for i, (x, y) in enumerate(coords):
            key.data[i].co += _face_delta(name, x, y, i >= skin_count) * builder.scale
        for i, control in enumerate(controls, len(coords)):
            key.data[i].co += planes.corrective(name, vertices[i], control) * builder.scale
    blink = face.data.shape_keys.key_blocks["Face.Lids"].data
    basis = face.data.shape_keys.key_blocks["Basis"].data
    for globe, margins in eyes:
        aperture = max(basis[i].co.z - basis[j].co.z for i, j in margins)
        if not .009 * builder.scale < aperture < .011 * builder.scale:
            raise RuntimeError("Clean eye must be open without exposing the full iris")
        if any((blink[i].co - basis[i].co).length > 1e-6 for i in globe):
            raise RuntimeError("Blink must leave the iris and sclera stationary")
        if any((blink[i].co - blink[j].co).length > 1e-6 for i, j in margins):
            raise RuntimeError("Blink must close the entire eyelid seam")
    return face, [(x / 64, 1. - y / 64) for x, y in pixels]


def grown_points():
    """Targets in bind space before the common wasting field is sampled."""
    grid = _grid()
    vertices, controls = [], []
    planes.sculpt(vertices, [], [], controls, worn=True)
    for i, (x, y) in enumerate(grid):
        # The wasted cheek pulls farther inward than the temple. Roll the
        # outer strip forward to keep the skin ahead of the cranial shell.
        if y >= 36 or (x in (0, 64) and 17 <= y <= 32):
            yield i, _point(x, y, grown=True)
    for i, (v, control) in enumerate(zip(vertices, controls), len(grid)):
        if control and control[0] in ("orbit", "lid", "brow", "fringe"):
            yield i, v
        elif control and control[0] in ("jaw", "moustache"):
            if control[0] == "jaw":
                # Keep the sideburns on the narrower ramus as the beard grows.
                v.x *= .84 + .16 * min(1., max(0., (v.z - 1.565) / .06))
                v.z -= .018 * min(1., max(0., (1.53-v.z)/.04))
                if control[1] == 'sideburn':
                    v.y -= .017 * min(1., max(0., (v.z-1.54)/.04))
            yield i, v


def validate(face):
    keys = face.data.shape_keys.key_blocks
    basis = keys[0]
    grid = _grid()

    def point(x, y):
        return basis.data[grid.index((x, y))].co

    cheek_span = point(64, 36).x - point(0, 36).x
    jaw_span = point(64, 47).x - point(0, 47).x
    bridge = min(point(x, 32).y for x in (28, 36)) - point(32, 32).y
    root = point(32, 25).y
    if root < point(32, 22).y + .002 or point(32, 28).y < point(32, 32).y + .008:
        raise RuntimeError("Nasal root must turn in below the brow before the bridge projects")
    if not .74 < jaw_span / cheek_span < .84 or not .060 < bridge / cheek_span < .14:
        raise RuntimeError("Hero face lost its jaw taper or raised nasal bridge")
    if max(point(32, y).y for y in (44, 50)) > point(32, 47).y - .002:
        raise RuntimeError("Lips must project beyond the closed seam")
    for name in SHAPES:
        shape = keys.get(name)
        if shape is None or shape.value != 0. or not any((vertex.co - original.co).length > .001
                                    for vertex, original in zip(shape.data, basis.data)):
            raise RuntimeError(f"Missing sculpted deformation {name}")
