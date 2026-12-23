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
    (1.5360, .077, .069, -.012), (1.5790, .088, .079, -.015),
    (1.6230, .089, .081, -.013), (1.6720, .084, .079, -.007),
    (1.7090, .060, .056, -.003), (1.7222, .016, .016, .000),
)


def _bell(x, y, cx, cy, width, height):
    return exp(-((x - cx) / width) ** 2 - ((y - cy) / height) ** 2)


def _point(x, y, grown=False):
    station = y * (len(PROFILES) - 1) / 64
    row = min(len(PROFILES) - 2, int(station))
    blend = station - row
    z, width, depth = (a + (b - a) * blend for a, b in zip(PROFILES[row], PROFILES[row + 1]))
    if not grown:
        # The clean jaw recedes under the lips. Keep the lip station unchanged.
        t = min(1., max(0., (y - 47.) / 11.))
        z += .012 * t
        depth -= .006 * t
        width -= .009 * t + .006 * _bell(y, 0, 49, 0, 8, 1)
    side = x / 32 - 1
    edge = min(1., x / 11, (64 - x) / 11, y / 7, (64 - y) / 6)
    relief = (
        .017 * _bell(x, y, 31.7, 35.5, 6., 9.) + .0115 * _bell(x, y, 32., 38., 7.5, 3.6)
        + .008 * _bell(abs(x - 32), y, 6., 39., 2.8, 2.8)
        + .005 * _bell(x, y, 32., 47.2, 10., 2.5) + .0035 * _bell(x, y, 32., 56., 11., 4.)
    )
    for eye, offset in ((21, -.6), (43, .3)):
        relief += (
            .007 * _bell(x, y, eye, 22.3 + offset, 8., 3.)
            - .0065 * _bell(x, y, eye, 28.6 + offset, 8., 3.7)
            + .003 * _bell(x, y, eye, 26.7 + offset, 6.6, 1.35)
            + .0075 * _bell(x, y, eye, 34.7 + offset, 8., 3.3)
            - .006 * _bell(x, y, eye, 41.8 + offset, 6.5, 6.)
        )
    # The lower lid turns in under the eyeball. Carry the zygomatic plane
    # out toward the temple, leaving the perimeter and the lip socket fixed.
    for eye, offset in ((21, -.6), (43, .3)):
        relief += (.0026 * _bell(x, y, eye, 30.3 + offset, 5.8, 1.6)
                   - .0019 * _bell(x, y, eye, 32.1 + offset, 6., 1.3)
                   + .0032 * _bell(x, y, eye + (3 if eye > 32 else -3), 35, 7., 4.)
                   + .0021 * _bell(x, y, eye, 21 + offset, 8., 3.))
    relief += .003 * _bell(x, y, 33, 56, 9., 3.5)
    cheek = _bell(abs(x-32), y, 19., 36., 8., 5.)
    hollow = _bell(abs(x-32), y, 19., 44., 7., 5.)
    dx = edge * (side * (.004 * cheek - .003 * hollow) + .0015 * _bell(x, y, 32, 55, 10, 4))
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
    py = -.033 - depth * (1 - .34 * side**2) - edge * (relief + ridge)
    py += wrap * (.010 + .038 * abs(side)**9) + .010 * chin**5
    pz = z + .036 * wrap * chin + .0015 * sin(x * .83) * chin
    # Fold the last row under the chin into the skull, including with jaw open.
    if y == 64:
        px *= .65
        py = -.039 + .022 * side**2
        pz = 1.510 + .016 * side**2
    # Support the lips in front of the curved arc of the teeth even at rest.
    if y in (44, 47, 50, 54) and d <= 11:
        py = min(py, -.114 + .000084*d*d + (.003 if y == 54 else 0.))
        if y == 47:
            pz -= .0016*(d/11)**2
    return Vector((px, py, pz))


def _face_delta(name, x, y, lower=False):
    eye = 21 if x < 32 else 43
    lid = _bell(x, y, eye, 26.5, 7., 3.6)
    brow = _bell(x, y, eye, 22., 8., 3.8)
    lips = _bell(x, y, 32., 49., 11., 6.5)
    if name == "Face.Reveal":
        # Two coincident edges at rest. Pin the corners while exposing the bite.
        curve = max(0., 1. - (abs(x-32)/11.)**2)
        lift = {44: .0038, 47: -.0086 if lower else .0082, 50: -.0048, 54: -.001}.get(y, 0.)
        return Vector((0., -.001*curve if y == 47 else 0., lift*curve))
    if name == "Face.Jaw":
        weight = max(0., min(1., (y - 47.) / 7.)) * (1. - abs(x / 32 - 1)**2)
        return Vector((0., .002 * weight, -.005 * weight))
    if name == "Face.Lids":
        return Vector((0., -.001 * lid, -.004 * lid))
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
    vmap = {44: 41.75, 47: 47.5, 50: 55.5, 54: 59.5, 58: 62}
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
    planes.sculpt(vertices, faces, pixels, controls)
    for i, control in enumerate(controls, len(coords)):
        if control and control[0] in ("jaw", "moustache"):
            # Retract the roots and ends under the skin on the clean Basis.
            v = vertices[i]
            if control[0] == "jaw":
                v.x *= .79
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
        polygon.use_smooth = polygon.index < (len(ROWS)-1)*(width-1)
    face.shape_key_add(name="Basis", from_mix=False)
    for name in SHAPES:
        key = face.shape_key_add(name=name, from_mix=False)
        key.value = 0.
        for i, (x, y) in enumerate(coords):
            key.data[i].co += _face_delta(name, x, y, i >= skin_count) * builder.scale
        for i, control in enumerate(controls, len(coords)):
            key.data[i].co += planes.corrective(name, vertices[i], control) * builder.scale
    return face, [(x / 64, 1. - y / 64) for x, y in pixels]


def grown_points():
    """Targets in bind space before the common wasting field is sampled."""
    grid = _grid()
    vertices, controls = [], []
    planes.sculpt(vertices, [], [], controls)
    for i, (x, y) in enumerate(grid):
        if y >= 36:
            yield i, _point(x, y, grown=True)
    for i, (v, control) in enumerate(zip(vertices, controls), len(grid)):
        if control and control[0] in ("jaw", "moustache"):
            if control[0] == "jaw":
                v.z -= .013 * min(1., max(0., (1.53-v.z)/.04))
            yield i, v


def validate(face):
    keys = face.data.shape_keys.key_blocks
    basis = keys[0]
    for name in SHAPES:
        shape = keys.get(name)
        if shape is None or shape.value != 0. or not any((vertex.co - original.co).length > .001
                                    for vertex, original in zip(shape.data, basis.data)):
            raise RuntimeError(f"Missing sculpted deformation {name}")
