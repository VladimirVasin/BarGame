"""Seated yard resident. All measurements are in the shared Hero V2 bind frame."""

import math

import bpy
import default_male_face as face
import npc_detail_geometry as geo
import staged_male_anatomy as anatomy
from mathutils import Quaternion, Vector
from mathutils.bvhtree import BVHTree
from player_anatomy import bell

SIDES = (("L", 1), ("R", -1))
AXLE_Y = 0.036
TRACK = 0.31
RIM_X = 0.355
RADIUS = 0.25
SEAT = 0.447
FOOTREST = 0.054
HIPS = 0.500
WRIST_TO_RIM = Vector((0, -0.031, -0.087))
X = (1, 0, 0)
IDENTITY = Quaternion()
ZERO = Vector((0, 0, 0))
TAU = math.tau


def axis(b):
    return Vector(b.tail) - Vector(b.head)


def down(b):
    return axis(b).rotation_difference(Vector((0, 0, -1)))


def ease(x):
    t = max(0.0, min(1.0, x))
    return t * t * (3 - 2 * t)


def pose(api, t, rolling=True):
    """World targets converted to local FK rotations. Preserve all bone lengths.
    A 0.324 m drive on a 300 mm wheel sweeps 1.08 rad. Return outside the rim.
    """
    t = t % 1.0
    cycle = TAU * t
    breath = math.sin(cycle)
    load = math.sin(cycle + 0.1) if rolling else 0.16 * breath
    bones = api.BONE_BY_NAME
    out = {}

    def set_bone(name, rotation, parent=IDENTITY, shift=ZERO):
        rest = bpy.types.Bone.MatrixFromAxisRoll(axis(bones[name]).normalized(), 0.0).to_quaternion()
        q = rest.inverted() @ parent.inverted() @ rotation @ rest
        out[name] = api.BonePose(tuple(math.degrees(a) for a in q.to_euler()), tuple(rest.inverted() @ shift))

    offset = Vector((0, 0, HIPS - api.NPC_PELVIS_HEIGHT))
    set_bone("pelvis", Quaternion(), shift=offset)
    spine = Quaternion(X, math.radians(4 + 4 * load))
    chest = Quaternion((0, 1, 0), 0.025 * math.cos(cycle)) @ Quaternion(X, math.radians(9 + 8 * load))
    neck = Quaternion(X, math.radians(13 + 6 * load))
    head = (
        Quaternion((0, 0, 1), -0.078 + 0.045 * breath)
        @ Quaternion((0, 1, 0), -0.052)
        @ Quaternion(X, math.radians(9 + 4 * load + 1.6 * math.sin(2 * cycle - 0.6)))
    )
    set_bone("spine", spine)
    set_bone("chest", chest, spine)
    set_bone("neck", neck, chest)
    set_bone("head", head, neck)
    origin = Vector(bones["spine"].head) + offset + spine @ axis(bones["spine"])
    for side, s in SIDES:
        # Fixed leg rests. The braced leg extends slightly farther forward.
        def limb(name, side=side):
            return bones[name + "." + side]

        thigh = axis(limb("thigh")).rotation_difference(Vector((0.022 * s, -1.0, -0.016)))
        shin = axis(limb("shin")).rotation_difference(Vector((0.014 * s, -0.13 if s == 1 else -0.035, -1)))
        set_bone("thigh." + side, thigh)
        set_bone("shin." + side, shin, thigh)
        set_bone("foot." + side, Quaternion(), shin)
        # The shoulder follows the rib cage before the elbow is solved.
        clav = Quaternion((0, 0, 1), -s * 0.105 * load) @ chest
        set_bone("clavicle." + side, clav, chest)
        shoulder = (
            origin
            + chest @ (Vector(limb("clavicle").head) - Vector(bones["chest"].head))
            + clav @ axis(limb("clavicle"))
        )
        angle = -0.46
        lift = 0
        if rolling:
            if t <= 0.24:
                angle += t * 4.5 * (1 + 0.063 * s)
            else:
                u = (t - 0.24) / 0.76
                # Ease out past the release, sweep back low, settle just before catch.
                angle += 1.08 * (1 + 0.063 * s) * (1 - ease((u - 0.045) / 0.83)) + 0.11 * math.sin(
                    math.pi * min(1, u / 0.26)
                )
                lift = math.sin(math.pi * u) ** 1.6
        else:
            angle = -0.016
        contact = Vector(
            (
                s * (RIM_X + 0.055 * lift),
                AXLE_Y - RADIUS * math.sin(angle),
                0.30 + RADIUS * math.cos(angle) + 0.060 * lift,
            )
        )
        tilt = Quaternion(X, 0.58 * angle - 0.24 * lift)
        wrist = contact - tilt @ WRIST_TO_RIM
        reach = wrist - shoulder
        a = axis(limb("upper_arm"))
        b = axis(limb("forearm"))
        if reach.length >= a.length + b.length:
            raise ValueError(f"Rider reach {side} at {t}: {reach.length:.4f} m")
        d = reach.normalized()
        pole = Vector((s * (0.34 + 0.13 * lift), 1.0, 0.02))
        perp = (pole - d * d.dot(pole)).normalized()
        along = (a.length_squared - b.length_squared + reach.length_squared) / (2 * reach.length)
        elbow = shoulder + d * along + perp * math.sqrt(a.length_squared - along**2)
        upper = a.rotation_difference(elbow - shoulder)
        lower = b.rotation_difference(wrist - elbow)
        set_bone("upper_arm." + side, upper, clav)
        set_bone("forearm." + side, lower, upper)
        set_bone("hand." + side, tilt @ down(limb("hand")), lower)
    return out


def keys(api, rolling):
    count = 48 if rolling else 12
    return tuple((i / count, pose(api, i / count, rolling)) for i in range(count + 1))


def gap(hand, sign):
    # Reconstruct the centre of the grasp from the actual wrist transform.
    rel = hand.matrix @ hand.bone.matrix_local.inverted()
    local = hand.bone.head_local + down_axis(hand).inverted() @ WRIST_TO_RIM
    p = rel @ local
    return math.hypot(p.x - sign * RIM_X, math.hypot(p.y - AXLE_Y, p.z - 0.3) - RADIUS)


def down_axis(hand):
    return (hand.bone.tail_local - hand.bone.head_local).rotation_difference(Vector((0, 0, -1)))


def line(points, r, sides=7):
    return geo.segment(points[0], points[1], [(0, r, 1), (1, r, 1)], sides)


def tube(points, radii, n=8):
    rings = []
    ref = Vector((1, 0, 0))
    for i, (p, r) in enumerate(zip(points, radii, strict=True)):
        direction = (Vector(points[min(i + 1, len(points) - 1)]) - Vector(points[max(i - 1, 0)])).normalized()
        if abs(ref.dot(direction)) > 0.99:
            ref = Vector((0, 1, 0))
        ref = (ref - direction * ref.dot(direction)).normalized()
        cross = direction.cross(ref)
        rings.append(
            [Vector(p) + r * (ref * math.cos(TAU * j / n) + cross * math.sin(TAU * j / n)) for j in range(n)]
        )
    return geo.loft(rings)


def cushion(center, w, d, h):
    x, y, z = center
    return geo.loft(
        [
            [
                (x + sx * (w * 0.5 - inset), y + sy * (d * 0.5 - inset), z + v * h)
                for sx, sy in (
                    (-0.92, -1),
                    (0.92, -1),
                    (1, -0.87),
                    (1, 0.87),
                    (0.92, 1),
                    (-0.92, 1),
                    (-1, 0.87),
                    (-1, -0.87),
                )
            ]
            for v, inset in ((-0.5, 0.009), (-0.33, 0), (0.33, 0), (0.5, 0.009))
        ]
    )


def chair(builder, api):
    """Folding tubular frame, independent push hoops, soft seat and twin footrests."""
    combine = api.combine_geometry

    def put(name, geo, colour, role="wheelchair_frame"):
        builder.add_part("ACC_" + name, geo, "root", role, colour, origin=(0, 0, 0.44))

    wheels = {side: (s * TRACK, AXLE_Y, 0.30) for side, s in SIDES}
    casters = {side: (s * 0.215, -0.371, 0.073) for side, s in SIDES}
    for kind, layout in (("Wheel", wheels), ("Caster", casters)):
        for side, p in layout.items():
            builder.create_pivot(f"PIVOT_{kind}.{side}", p)
    frame = []
    grips = []
    for side, s in SIDES:
        c = wheels[side]

        def spin(name, shape, colour, role="wheel_mechanism", kind="Wheel", side=side):
            builder.add_pivot_part(
                "ACC_" + name + "." + side, shape, "PIVOT_" + kind + "." + side, "root", role, colour
            )

        spin("WheelTyre", api.make_torus_x(c, 0.278, 0.022, 40, 8), "chair_tyre", "wheel_tyre")
        rim = (RIM_X * s, AXLE_Y, 0.3)
        spin("PushRim", api.make_torus_x(rim, RADIUS, 0.010, 40, 6), "chair_rim", "wheel_rim")
        spokes = [
            api.make_torus_x(c, 0.255, 0.008, 40, 4),
            line(((s * 0.269, AXLE_Y, 0.3), (s * 0.338, AXLE_Y, 0.3)), 0.031, 12),
        ]
        for j in range(16):
            a = TAU * j / 16
            y, z = math.sin(a) * 0.255, math.cos(a) * 0.255
            spokes.append(
                line(
                    ((s * (TRACK + (-1) ** j * 0.016), AXLE_Y, 0.3), (s * TRACK, AXLE_Y + y, 0.3 + z)),
                    0.0026,
                    4,
                )
            )
            if j % 4 == 0:
                spokes.append(
                    line(((s * TRACK, AXLE_Y + y, 0.3 + z), (s * RIM_X, AXLE_Y + y, 0.3 + z)), 0.005, 6)
                )
        spin("WheelSpokes", combine(*spokes), "chair_frame_light")
        c = casters[side]
        spin("CasterTyre", api.make_torus_x(c, 0.057, 0.016, 20, 6), "chair_tyre", "caster", "Caster")
        spin(
            "CasterHub",
            line(((c[0] - 0.021, c[1], c[2]), (c[0] + 0.021, c[1], c[2])), 0.045, 14),
            "chair_frame_light",
            "caster",
            "Caster",
        )
        x = s * 0.218

        def rail(points, r=0.014):
            frame.append(tube(points, [r] * len(points)))

        rail(
            [
                (x, -0.303, 0.4),
                (x, 0.094, 0.4),
                (x, 0.127, 0.424),
                (x, 0.156, 0.814),
                (x, 0.167, 0.9),
                (x, 0.189, 0.917),
                (x, 0.299, 0.917),
            ]
        )
        rail(
            [
                (x, 0.128, 0.4),
                (x, 0.11, 0.233),
                (x, 0.082, 0.205),
                (x, -0.312, 0.205),
                (x, -0.35, 0.185),
                (x, -0.37, 0.14),
            ]
        )
        rail([(x, -0.296, 0.4), (x, -0.32, 0.37), (x, -0.32, 0.199)])
        rail([(x, 0.024, 0.21), (x, 0.036, 0.398)])
        rail([(x, 0.036, 0.3), (s * 0.304, 0.036, 0.3)], 0.021)
        for dx in (-0.027, 0.027):
            rail([(x + dx, -0.371, 0.073), (x + dx, -0.37, 0.13), (x, -0.37, 0.16)], 0.009)
        rail([(x, 0.027, 0.392), (-x, -0.192, 0.207)])
        rail([(x, -0.31, 0.3), (x, -0.439, 0.151), (x, -0.45, 0.034), (s * 0.045, -0.45, 0.034)], 0.011)
        grips.append(line(((x, 0.204, 0.917), (x, 0.307, 0.917)), 0.02, 10))
        put(
            "Footplate." + side,
            cushion((s * 0.111, -0.512, FOOTREST - 0.012), 0.18, 0.209, 0.024),
            "chair_tyre",
        )
    put("ChairFrame", combine(*frame), "chair_frame_light")
    put("Handles", combine(*grips), "chair_tyre")
    put("SeatCushion", cushion((0, -0.086, SEAT - 0.031), 0.435, 0.425, 0.062), "chair_seat", "seat")
    put(
        "Backrest",
        geo.shell(
            (
                (0.413, 0.202, 0.022, 0.125),
                (0.449, 0.226, 0.029, 0.126),
                (0.759, 0.226, 0.028, 0.157),
                (0.80, 0.210, 0.023, 0.162),
            ),
            20,
        ),
        "chair_seat",
        "seat",
    )


def body(builder, api):
    def put(name, shape, bone="head", colour="roller_skin", role="body"):
        obj = builder.add_part(name, shape, bone, role, colour)
        for f in obj.data.polygons:
            f.use_smooth = len(f.vertices) <= 4
        return obj

    def fit(p):
        x, y, z = p
        # Tired asymmetric sockets, hollow lower cheeks and a crooked bridge.
        y += 0.014 * bell(x, 0, 0.018) * bell(z, 1.571, 0.022)
        z -= 0.011 * bell(abs(x), 0.03, 0.019) * bell(z, 1.538, 0.015)
        z -= 0.004 * bell(x, -0.022, 0.020) * bell(z, 1.632, 0.009)
        y += 0.006 * bell(abs(x), 0.067, 0.022) * bell(z, 1.56, 0.034)
        x += 0.006 * bell(x, 0, 0.019) * bell(z, 1.58, 0.022)
        return Vector((x * 0.89, y * 0.92 - 0.008, 1.61 + (z - 1.61) * 0.914))

    geometry, uvs, keys = anatomy.mapped_face(face.ROWS, fit)
    skin = put("GEO_FaceSurface", geometry, colour="roller_face", role="facial_sculpt")
    skin.matrix_world.translation = skin.location
    tris = skin.data.loop_triangles
    uvs = [uvs[i] for tri in tris for i in tri.loops]
    geo.replace_mesh(skin, (geometry[0], [tuple(t.vertices) for t in tris]))
    face.bind(skin, uvs, keys)
    skull = put("GEO_Head", ([], []))
    skull.matrix_world.translation = skull.location
    anatomy.close_skull(skin, skull, fit)
    put(
        "GEO_Neck",
        geo.shell(
            (
                (1.387, 0.065, 0.062, 0),
                (1.446, 0.058, 0.055, -0.014),
                (1.503, 0.053, 0.053, -0.014),
                (1.54, 0.06, 0.059, -0.014),
            ),
            16,
        ),
        "neck",
    )
    for side, s in SIDES:
        put("GEO_Ear." + side, api.make_ellipsoid((s * 0.090, -0.016, 1.59), (0.014, 0.016, 0.031), 10, 7))
    # Scalp has a receding front, short sides and a low, uneven hairline behind.
    rings = []
    for t in (0, 0.17, 0.38, 0.56, 0.78, 0.94, 1.0):
        ring = []
        for i in range(32):
            a = TAU * i / 32
            front = max(math.cos(a), 0)
            start = (
                1.54
                + 0.10 * (0.5 + 0.5 * math.cos(a))
                + 0.043 * front
                + 0.016 * math.sin(4 * a) ** 2 * front
                + 0.003 * math.sin(7 * a)
            )
            z = start + (1.746 - start) * t
            base = min(1.735, z - 0.011 * t)
            for lo, hi in zip(face.ROWS, face.ROWS[1:]):
                if lo[0] <= base <= hi[0]:
                    break
            _, w, d, cy = Vector(lo).lerp(Vector(hi), (base - lo[0]) / (hi[0] - lo[0]))
            ring.append(
                fit((math.sin(a) * (w + 0.005), cy - math.cos(a) * (d + 0.005), z))
                + Vector((0, 0, 0.015696 * t**3))
            )
        rings.append(ring)

    put("ACC_Hair", geo.loft(rings), colour="roller_hair", role="hair")
    # Cast onto the sculpt so that the dressing follows the cheek and brow.
    surface = BVHTree.FromPolygons(*geometry)

    def skin_point(x, z, h):
        hit = surface.ray_cast(Vector((x, -0.4, z)), Vector((0, 1, 0)))[0]
        return (x, hit.y - h, z)

    def strip(points, w, h):
        return geo.loft(
            [
                [
                    skin_point(x + dx, z + dz, h + dy)
                    for dx, dz, dy in ((-w, 0, 0), (w, 0, 0), (w, 0, 0.0016), (-w, 0, 0.0016))
                ]
                for x, z in points
            ]
        )

    patch = []
    for z, x, w in (
        (1.579, 0.043, 0.011),
        (1.586, 0.044, 0.030),
        (1.604, 0.043, 0.037),
        (1.625, 0.043, 0.036),
        (1.637, 0.043, 0.029),
        (1.64, 0.043, 0.012),
    ):
        patch.append(
            [skin_point(x + t * w, z, 0.008 + 0.005 * (1 - t * t)) for t in (-1, -0.6, 0, 0.6, 1)]
            + [skin_point(x + t * w, z, 0.002) for t in (1, 0.6, 0, -0.6, -1)]
        )
    put("ACC_EyePatch", geo.loft(patch), colour="chair_tyre", role="dressing")
    strap = [
        (0.067, -0.099, 1.617),
        (0.085, -0.071, 1.621),
        (0.10, -0.025, 1.626),
        (0.095, 0.018, 1.631),
        (0.071, 0.056, 1.644),
        (0, 0.076, 1.656),
        (-0.074, 0.053, 1.658),
        (-0.097, 0.002, 1.656),
        (-0.093, -0.049, 1.65),
        (-0.07, -0.092, 1.651),
        (-0.038, -0.108, 1.654),
        (0, -0.117, 1.649),
        (0.022, -0.114, 1.629),
    ]
    put("ACC_PatchStrap", tube(strap, [0.006] * len(strap)), colour="chair_tyre", role="dressing")
    scars = [
        strip([(-0.072, 1.594), (-0.058, 1.581), (-0.054, 1.574), (-0.039, 1.55)], 0.002, 0.002),
        strip([(-0.042, 1.675), (-0.034, 1.665), (-0.032, 1.647)], 0.0018, 0.002),
        strip([(0.064, 1.588), (0.055, 1.563), (0.043, 1.554)], 0.002, 0.003),
    ]
    scars.append(strip([(-0.019, 1.567), (-0.008, 1.561), (0.007, 1.555)], 0.002, 0.002))
    put("ACC_Scars", api.combine_geometry(*scars), colour="roller_scar", role="dressing")
    put(
        "ACC_CheekTape",
        strip([(-0.046, 1.588), (-0.052, 1.584), (-0.059, 1.578), (-0.066, 1.574)], 0.009, 0.006),
        colour="roller_tape",
        role="dressing",
    )

    def coat(name, shape, colour="roller_coat"):
        return put(name, shape, "chest", colour, "clothing")

    torso = coat(
        "GEO_Torso",
        geo.shell(
            (
                (0.824, 0.15, 0.118, 0.005),
                (0.89, 0.17, 0.124, 0.006),
                (0.968, 0.161, 0.122, 0.01),
                (1.006, 0.154, 0.106, 0.006),
                (1.09, 0.164, 0.115, 0),
                (1.19, 0.176, 0.126, 0),
                (1.304, 0.19, 0.124, -0.004),
                (1.355, 0.199, 0.113, -0.004),
                (1.392, 0.21, 0.098, 0),
                (1.423, 0.17, 0.077, 0),
                (1.455, 0.077, 0.064, 0),
            ),
            20,
            folds=0.016,
        ),
    )
    # Distribute the jacket from the fixed pelvis to the leaning rib cage.
    torso["bp_joint_surface"] = True
    for name in ("pelvis", "spine"):
        torso.vertex_groups.new(name=name)
    for v in torso.data.vertices:
        z = v.co.z + torso.location.z
        hip = 1 - ease((z - 0.87) / 0.22)
        chest = ease((z - 1.08) / 0.22)
        for group, weight in (("pelvis", hip), ("chest", chest), ("spine", 1 - hip - chest)):
            torso.vertex_groups[group].add([v.index], weight, "REPLACE")
    coat(
        "CLO_Collar",
        geo.shell(
            (
                (1.384, 0.115, 0.099, -0.008),
                (1.433, 0.106, 0.092, -0.005),
                (1.478, 0.091, 0.082, -0.008),
                (1.49, 0.083, 0.074, -0.008),
                (1.488, 0.068, 0.062, -0.01),
            ),
            20,
        ),
        "roller_coat_dark",
    )
    coat(
        "CLO_JacketPlacket",
        tube([(0, -0.126, 1.18), (0, -0.14, 1.296), (0, -0.119, 1.36), (0, -0.10, 1.419)], [0.009] * 4),
        "roller_coat_dark",
    )
    coat(
        "CLO_Buttons",
        api.combine_geometry(
            *(
                api.make_ellipsoid((0, y, z), (0.011, 0.006, 0.011), 8, 5)
                for y, z in ((-0.142, 1.244), (-0.137, 1.328), (-0.11, 1.40))
            )
        ),
        "chair_rim",
    )
    coat("CLO_BreastPocket", cushion((0.091, -0.106, 1.282), 0.088, 0.028, 0.080), "roller_coat_dark")
    coat("CLO_PocketFlap", cushion((0.091, -0.116, 1.314), 0.092, 0.022, 0.024), "roller_coat_light")
    put(
        "ACC_NeckWrap",
        geo.shell(
            (
                (1.471, 0.069, 0.067, -0.015),
                (1.484, 0.072, 0.069, -0.014),
                (1.496, 0.068, 0.066, -0.016),
                (1.499, 0.071, 0.068, -0.015),
                (1.513, 0.066, 0.067, -0.016),
            ),
            16,
        ),
        "neck",
        "roller_tape",
        "dressing",
    )
    put(
        "GEO_Pelvis",
        geo.shell(
            (
                (0.772, 0.107, 0.092, 0.002),
                (0.798, 0.157, 0.112, 0.005),
                (0.858, 0.166, 0.116, 0.009),
                (0.934, 0.144, 0.104, 0.007),
            ),
            16,
        ),
        "pelvis",
        "roller_trousers",
    )
    for side, s in SIDES:

        def part(bone, name, profile, col, sides=12, side=side):
            joint = bone + "." + side
            b = api.BONE_BY_NAME[joint]
            return put(name + "." + side, geo.segment(b.head, b.tail, profile, sides), joint, col, "clothing")

        sleeve = part(
            "upper_arm",
            "GEO_UpperArm",
            (
                (-0.30, 0.043, 1),
                (-0.17, 0.066, 0.97),
                (-0.053, 0.076, 0.96),
                (0.079, 0.067, 1),
                (0.25, 0.067, 1),
                (0.54, 0.064, 1),
                (0.85, 0.058, 1),
                (1, 0.054, 1),
            ),
            "roller_coat",
        )
        # The inset rows are sewn into the shoulder. Only the cap follows
        # the clavicle, so the humerus cannot pull the sleeve off the torso.
        sleeve["bp_joint_surface"] = True
        seam = sleeve.vertex_groups.new(name="chest")
        for v in sleeve.data.vertices:
            row = v.index // 12
            if row >= 4:
                break
            w = (1.0, 0.90, 0.37, 0.08)[row]
            a = TAU * (v.index % 12) / 12
            if row < 3:
                v.co.x = s * ((0.106, 0.154, 0.203)[row] - abs(sleeve.location.x))
                v.co.y = (0.063, 0.073, 0.077)[row] * math.cos(a)
                v.co.z = (-0.05, -0.035, -0.033)[row] + s * (0.062, 0.076, 0.077)[row] * math.sin(a)
            else:
                v.co.z -= 0.029
            seam.add([v.index], w, "REPLACE")
            sleeve.vertex_groups["upper_arm." + side].add([v.index], 1 - w, "REPLACE")
        part(
            "forearm",
            "GEO_Forearm",
            (
                (0, 0.054, 1),
                (0.18, 0.061, 1),
                (0.34, 0.064, 0.96),
                (0.57, 0.053, 1),
                (0.69, 0.047, 1),
                (0.72, 0.044, 1),
                (0.96, 0.035, 1),
                (1, 0.032, 1),
            ),
            "roller_coat",
        )
        part(
            "forearm",
            "CLO_Cuff",
            ((0.57, 0.056, 1), (0.60, 0.061, 1), (0.685, 0.059, 1), (0.71, 0.049, 1)),
            "roller_coat_dark",
        )
        part(
            "forearm",
            "ACC_WristWrap",
            tuple(
                (t, r, 1)
                for t, r in (
                    (0.70, 0.051),
                    (0.74, 0.051),
                    (0.76, 0.048),
                    (0.77, 0.05),
                    (0.82, 0.048),
                    (0.84, 0.044),
                    (0.85, 0.046),
                    (0.92, 0.041),
                    (1.04, 0.035),
                )
            ),
            "roller_tape",
        )
        part(
            "thigh",
            "GEO_Thigh",
            (
                (-0.12, 0.076, 0.90),
                (0.07, 0.102, 0.89),
                (0.30, 0.098, 0.91),
                (0.56, 0.092, 0.90),
                (0.84, 0.077, 0.94),
                (1, 0.073, 0.93),
            ),
            "roller_trousers",
        )
        part(
            "shin",
            "GEO_Shin",
            (
                (0, 0.073, 0.93),
                (0.14, 0.074, 0.88),
                (0.32, 0.072, 0.87),
                (0.64, 0.06, 0.92),
                (0.9, 0.058, 0.94),
                (1, 0.047, 0.94),
            ),
            "roller_trousers",
        )
        if s == 1:
            part(
                "shin",
                "ACC_ShinWrap",
                tuple(
                    (t, r, 0.92)
                    for t, r in (
                        (0.14, 0.079),
                        (0.23, 0.081),
                        (0.25, 0.078),
                        (0.27, 0.081),
                        (0.42, 0.078),
                        (0.44, 0.076),
                        (0.46, 0.078),
                        (0.68, 0.067),
                        (0.71, 0.065),
                        (0.73, 0.068),
                        (0.84, 0.064),
                    )
                ),
                "roller_tape",
            )
            for i, t in enumerate((0.24, 0.68)):
                part(
                    "shin",
                    "ACC_SplintStrap" + str(i),
                    ((t, 0.085 - 0.023 * (t - 0.24), 0.96), (t + 0.07, 0.084 - 0.023 * (t - 0.24), 0.96)),
                    "chair_tyre",
                )
            put(
                "ACC_Splint",
                line(((0.161, -0.014, 0.436), (0.151, -0.022, 0.154)), 0.012, 8),
                "shin.L",
                "chair_frame_light",
            )
        b = api.BONE_BY_NAME["foot." + side]
        x, y, z = b.head
        shoe = geo.shell(
            (
                (0.019, 0.064, 0.138, y - 0.062),
                (0.048, 0.066, 0.143, y - 0.063),
                (0.07, 0.065, 0.14, y - 0.06),
                (0.096, 0.061, 0.114, y - 0.041),
                (0.115, 0.06, 0.081, y - 0.01),
                (0.16, 0.055, 0.064, y),
            ),
            14,
        )
        put(
            "GEO_Foot." + side,
            ([p + Vector((x, 0, 0)) for p in shoe[0]], shoe[1]),
            "foot." + side,
            "roller_hair",
        )
        collar = geo.shell(((0.122, 0.061, 0.081, y), (0.139, 0.063, 0.082, y), (0.155, 0.058, 0.076, y)), 12)
        put(
            "ACC_ShoeSole." + side,
            api.combine_geometry(
                cushion((x, y - 0.06, 0.014), 0.133, 0.277, 0.023),
                ([p + Vector((x, 0, 0)) for p in collar[0]], collar[1]),
            ),
            "foot." + side,
            "chair_tyre",
        )
        hand(api, put, side, s)


def hand(api, put, side, s):
    name = "hand." + side
    bone = api.BONE_BY_NAME[name]
    rotate = down(bone).inverted()

    def place(shape):
        return [Vector(bone.head) + rotate @ Vector((s * x, y, z)) for x, y, z in shape[0]], [
            tuple(reversed(f)) if s < 0 else f for f in shape[1]
        ]

    palm = geo.loft(
        [
            [(x + w * math.cos(TAU * j / 12), y + d * math.sin(TAU * j / 12), z) for j in range(12)]
            for x, y, z, w, d in (
                (0, 0, 0.012, 0.026, 0.03),
                (0, 0, -0.014, 0.027, 0.033),
                (0.008, -0.016, -0.043, 0.026, 0.042),
                (0.015, -0.026, -0.064, 0.022, 0.044),
                (0.022, -0.031, -0.079, 0.014, 0.039),
            )
        ]
    )
    fingers = []
    for i in range(4):
        y = -0.061 + i * 0.020
        end = -0.115 + (0.003, 0, 0.003, 0.012)[i]
        fingers.append(
            tube(
                [
                    (0.024, y, -0.067),
                    (0.024, y, -0.088),
                    (0.017, y, end + 0.009),
                    (0.005, y, end),
                    (-0.006, y, end + 0.003),
                ],
                [0.011, 0.010, 0.009, 0.008, 0.0065],
                7,
            )
        )
    put("GEO_Hand." + side, place(api.combine_geometry(palm, *fingers)), name, "roller_skin", "hand")
    thumb = tube(
        [(-0.008, -0.027, -0.024), (-0.019, -0.043, -0.043), (-0.024, -0.056, -0.069), (-0.021, -0.06, -0.091)],
        [0.018, 0.015, 0.012, 0.009],
        8,
    )
    put("GEO_Thumb." + side, place(thumb), name, "roller_skin", "hand")
    tape = geo.loft(
        [
            [(0.006 + 0.028 * math.cos(TAU * j / 12), y + d * math.sin(TAU * j / 12), z) for j in range(12)]
            for y, z, d in ((-0.009, -0.028, 0.041), (-0.017, -0.044, 0.044))
        ]
    )
    put("ACC_PalmTape." + side, place(tape), name, "roller_tape", "dressing")


def review(api, rig, camera, scene, path):
    """Portrait and drive extremes for contact review on the real armature."""
    original = camera.matrix_world.copy()
    size = scene.render.resolution_x, scene.render.resolution_y
    scene.render.resolution_x = scene.render.resolution_y = 600
    for name, t, pos, focus in (
        ("Face", 0.0, (-0.32, -0.72, 1.46), (0, -0.104, 1.292)),
        ("Catch", 0.0, (2.61, -0.14, 0.83), (0, -0.115, 0.70)),
        ("Release", 0.24, (2.61, -0.14, 0.83), (0, -0.115, 0.70)),
        ("Return", 0.62, (2.61, -0.14, 0.83), (0, -0.115, 0.70)),
        ("Grip", 0.125, (1.09, -0.39, 0.73), (0.35, 0.0, 0.527)),
    ):
        api.reset_pose(rig)
        api.apply_pose(rig, pose(api, t))
        bpy.context.view_layer.update()
        camera.location = pos
        camera.rotation_euler = (Vector(focus) - camera.location).to_track_quat("-Z", "Y").to_euler()
        scene.render.filepath = str(path.with_name(path.stem + name + ".png"))
        bpy.ops.render.render(write_still=True)
    camera.matrix_world = original
    scene.render.resolution_x, scene.render.resolution_y = size
    scene.render.filepath = str(path)
