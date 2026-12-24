"""Directed doorway inserts. Unity metres, +Z towards viewer, origin at sill."""

import json
import math
import sys
from pathlib import Path

import bpy

sys.path.insert(0, str(Path(__file__).resolve().parent))
import bar_parts as bp
import interior_kit as kit

DEST = Path(__file__).resolve().parents[1] / "Assets/Resources/DoorShots"

# name, style, span, height, grip (on visible hardware), movement, swing,
# opening finish time, camera X, lens, roll, wood/metal paint, accent, hardware.
# fmt: off
SHOTS = [
    ('BarIn', 'pub', 1.45, 2.34, (-0.43, 1.13, 0.16), 'latch', 86, 1.13, -0.22, 42, -1.2, '244337', '803b30', 'd7a654'),
    ('BarOut', 'pub', 1.45, 2.34, (0.43, 1.13, 0.145), 'knob', 83, 1.09, 0.18, 44, 0.6, '563928', '884631', 'c7a161'),
    ('MarketIn', 'glass', 1.9, 2.4, (0.22, 1.28, 0.106), 'pull', -84, 0.99, -0.24, 45, 0.5, '646f69', '526f70', 'd1c8aa'),
    ('MarketOut', 'glass', 2.16, 2.85, (-0.12, 1.05, 0.105), 'pull', -90, 1.04, 0.31, 41, -0.6, '58635b', '405d59', 'b5bba9'),
    ('StreetIn', 'paint', 1.15, 2.3, (-0.37, 1.09, 0.124), 'lever', 85, 1.21, -0.12, 43, -1, '384b43', '52645b', 'aba38b'),
    ('StreetOut', 'paint', 1.72, 2.36, (-0.71, 1.154825, 0.138), 'lever', -84, 1.17, 0.2, 46, 0.8, '364543', '4f605b', '93876b'),
    ('FlatIn', 'flat', 1.24, 2.32, (-0.4725, 1.154825, 0.138), 'lever', 84, 1.14, -0.12, 40, -0.75, '53382a', '795744', 'b8a277'),
    ('FlatOut', 'flat', 1.132, 2.206, (0.414, 1.065, 0.113), 'lever', 88, 1.09, 0.14, 44, 0.6, '503021', '795038', 'ad9069'),
    ('ChurchIn', 'oak', 1.8, 2.6, (0.154, 1.07, 0.147), 'ring', -83, 1.31, -0.36, 39, -1.6, '462b1e', '72492f', '957453'),
    ('ChurchOut', 'oak', 1.8, 2.6, (-0.1, 1.04, 0.169), 'pull', -86, 1.25, 0.29, 42, 1.2, '573622', '78563a', 'ab8354'),
    ('MotherIn', 'boards', 0.92, 2.05, (-0.3036, 1.02, 0.075), 'knob', 84, 1.16, -0.16, 40, -0.6, '674731', '906749', '87795e'),
    ('MotherOut', 'cottage', 1.19, 2.16, (0.476, 1.05, 0.1), 'knob', 85, 1.09, 0.17, 42, 0.5, '654536', '90664b', 'a98a5c'),
    ('PawnIn', 'steel', 1.4, 2.35, (-0.56, 1.05, 0.089), 'pull', 88, 1.19, -0.28, 41, -1, '49534f', '707669', 'bdbea6'),
    ('PawnOut', 'steel', 1.4, 2.35, (0.56, 1.05, 0.089), 'pull', 90, 1.15, 0.24, 43, 0.9, '46514d', '59645e', 'c4c2aa'),
    ('HallIn', 'office', 1.4, 2.38, (0.45, 1.05, 0.16), 'pull', -86, 1.25, 0.3, 39, 0.45, '343e40', '616c6c', 'b1bcb5'),
    ('HallOut', 'office', 1.4, 2.38, (0.45, 1.05, 0.16), 'pull', 84, 1.18, -0.25, 44, -0.5, '414442', '737467', 'bfb79f'),
    ('TheaterIn', 'foyer', 1.98, 2.52, (0.16, 1.05, 0.14), 'pull', -88, 1.22, -0.28, 41, -1.3, '4e291d', '83452c', 'd1a356'),
    ('TheaterOut', 'foyer', 1.98, 2.52, (-0.16, 1.05, 0.14), 'pull', -86, 1.14, 0.24, 43, 1.1, '58321f', '905838', 'd5ae6c'),
    ('WarehouseIn', 'flat', 1.132, 2.206, (0.414, 1.154825, 0.113), 'lever', 89, 1.33, -0.32, 38, -2.8, '36251f', '553729', '9e7757'),
]
# fmt: on


def design(row):
    (
        key,
        style,
        w,
        h,
        (gx, gy, gz),
        motion,
        angle,
        end,
        eye,
        lens,
        roll,
        base,
        trim,
        brass,
    ) = row
    groups = {}
    pair = style in ("glass", "foyer", "oak")
    side = 1 if gx > 0 else -1
    hinge = (side if pair else -side) * w / 2
    metal = style in ("glass", "paint", "steel", "office")
    thick = 0.065 if style in ("flat", "steel", "boards", "cottage") else 0.096
    frame = "c2af86" if key == "BarIn" else "958978" if style == "oak" else base

    def add(group, colour, geom):
        if bp.signed_volume(geom) <= 0:
            raise ValueError((key, group))
        tag = "Metal" if colour == brass or metal else "Wood"
        if colour in ("344748", "f0b65e"):
            tag = "Pane"
        groups.setdefault(f"{group}_{tag}_{colour}", []).append(geom)

    def box(group, colour, x, y, z, a, b, c):
        add(
            group,
            colour,
            bp.u_box((x, y, z), (a, b, c), min(0.009, 0.21 * min(a, b, c))),
        )

    def rod(group, colour, x, y, z, d, length, axis="y"):
        cyl = bp.u_cylinder((0, 0, 0), (d, length / 2, d), 12)
        rotation = {"x": (0, 0, 90), "y": (0, 0, 0), "z": (90, 0, 0)}[axis]
        add(group, colour, kit.translated(bp.u_rotated(cyl, rotation), (x, y, z)))

    for sign in (-1, 1):
        box("Frame", frame, sign * (w / 2 + 0.065), h / 2, 0, 0.126, h, 0.21)
        box("Frame", trim, sign * (w / 2 + 0.101), h / 2, 0.115, 0.036, h, 0.032)
    box("Frame", frame, 0, h + 0.07, 0, w + 0.256, 0.14, 0.22)
    box("Frame", trim, 0, h + 0.123, 0.105, w + 0.27, 0.04, 0.06)
    box("Frame", brass, 0, 0.011, 0, w, 0.022, 0.24)
    width = w / 2 if pair else w
    ax = (
        gx + side * (0.061 if abs(gx) < 0.46 else 0.075)
        if motion in ("lever", "latch")
        else gx
    )
    for sign in [side, -side] if pair else [side]:
        moving = sign == side
        group = "Leaf" if moving else "Frame"
        grip = "Grip" if moving else group
        x = sign * width / 2 if pair else 0
        k = sign * abs(gx)
        pivot = ax if moving else k
        face = thick / 2

        def panel(cx, cy, sx, sy, colour=trim, group=group, face=face):
            box(group, colour, cx, cy, face + 0.007, sx, sy, 0.022)
            for s in (-1, 1):
                box(
                    group,
                    colour,
                    cx + s * (sx / 2 - 0.015),
                    cy,
                    face + 0.022,
                    0.025,
                    sy,
                    0.018,
                )
                box(
                    group,
                    colour,
                    cx,
                    cy + s * (sy / 2 - 0.015),
                    face + 0.022,
                    sx - 0.05,
                    0.025,
                    0.018,
                )

        box(group, base, x, h / 2 + 0.008, 0, width - 0.012, h - 0.036, thick)
        if style == "pub":
            for col in (-0.36, 0.36):
                panel(col, 0.62, 0.54, 0.72)
                panel(col, 1.55, 0.54, 0.66)
            box(
                group,
                "f0b65e" if key == "BarIn" else "344748",
                0,
                2.13,
                0.059,
                1.28,
                0.28,
                0.032,
            )
            box(group, brass, k, 1.34, 0.064, 0.12, 0.22, 0.038)
        elif style == "boards":
            for i in range(5):
                box(group, trim, (i - 2) * 0.184, 1.04, 0.036, 0.176, 2, 0.012)
            box(group, base, 0, 0.118, 0.046, 0.908, 0.075, 0.018)
        elif style == "flat":
            for col in (-1, 1):
                for y, dy in ((0.485, 0.54), (1.475, 1.16)):
                    panel(col * width * 0.2, y, width * 0.33, dy)
            rod(group, brass, 0, 1.58, 0.043, 0.044, 0.028, "z")
            rod(group, "151817", 0, 1.58, 0.06, 0.021, 0.01, "z")
        elif style == "glass":
            panel(x, h * 0.53, width - 0.155, h - 0.36, "344748")
            for pos in (0.13, h - 0.11):
                box(group, brass, x, pos, 0.067, width - 0.025, 0.115, 0.032)
            if key == "MarketOut":
                box(group, base, x, 0.86, 0.079, width - 0.05, 0.105, 0.047)
        elif style == "foyer":
            panel(x, 0.48, 0.78, 0.67)
            panel(x, 1.72, 0.78, 1.23)
            box(group, "344748", x, 1.72, 0.078, 0.68, 1.13, 0.024)
            box(group, base, x, 1.72, 0.098, 0.037, 1.2, 0.036)
            box(group, base, x, 1.93, 0.098, 0.76, 0.04, 0.036)
            box(group, brass, k, 1.05, 0.062, 0.09, 0.42, 0.04)
        elif style == "oak":
            for y in (0.45, 1.27, 2.14):
                panel(x, y, 0.67, 0.63 if y < 1 else 0.72)
            if key == "ChurchIn":
                for y in (0.766, 1.765):
                    box(group, brass, sign * 0.6, y, 0.081, 0.619, 0.064, 0.03)
                    for t in (0.38, 0.57, 0.79):
                        rod(group, brass, sign * t, y, 0.103, 0.03, 0.02, "z")
        elif style == "office":
            panel(0, 1.25, 1.25, 2.19)
        elif style == "paint":
            for y in (0.58, 1.68):
                panel(0, y, w - 0.33, 0.82)
        else:
            for y, dy in ((0.62, 0.68), (1.54, 0.82)):
                panel(0, y, w - 0.33, dy)
            if key == "PawnIn":
                box(group, brass, 0, 0.24, 0.064, 1.1, 0.26, 0.025)
        for y in (0.34, h - 0.34):
            hx = sign * w / 2 if pair else hinge
            rod(group, brass, hx, y, 0.069, 0.036, 0.146)
            box(group, brass, hx * 0.94, y, face + 0.01, 0.09, 0.048, 0.02)
        if motion == "pull":
            size = 0.60 if key == "MarketIn" else 0.21 if style == "steel" else 0.26
            for end_y in (gy - size / 2, gy + size / 2):
                rod(
                    grip,
                    brass,
                    k,
                    end_y,
                    (face + gz) / 2,
                    0.042,
                    gz - face + 0.008,
                    "z",
                )
            rod(grip, brass, k, gy, gz, 0.046, size + 0.033)
        elif motion == "ring":
            box(group, brass, k, 1.01, 0.085, 0.098, 0.31, 0.033)
            rod(group, brass, k, 1.07, 0.116, 0.046, 0.065, "z")
            for i in range(12):
                t = i * math.tau / 12
                part = bp.u_cylinder((0, 0, 0), (0.033, 0.021, 0.033), 8)
                add(
                    grip,
                    brass,
                    kit.translated(
                        bp.u_rotated(part, (0, 0, math.degrees(t))),
                        (k + 0.069 * math.cos(t), 1 + 0.069 * math.sin(t), gz),
                    ),
                )
        else:
            box(group, brass, pivot, gy - 0.045, face + 0.006, 0.055, 0.196, 0.018)
            rod(group, "1a1915", pivot, gy - 0.09, face + 0.018, 0.019, 0.012, "z")
            rod(grip, brass, pivot, gy, (face + gz) / 2, 0.035, gz - face, "z")
            if motion == "knob":
                rod(grip, brass, k, gy, gz - 0.017, 0.078, 0.035, "z")
            else:
                box(grip, brass, k, gy, gz - 0.015, 0.164, 0.035, 0.034)
    parts = {
        name: bp.to_source(kit.merge_all(solids)) for name, solids in groups.items()
    }
    info = {
        "id": key,
        "height": h,
        "width": w,
        "hinge": hinge,
        "spindle": ax,
        "grip": {"x": gx, "y": gy, "z": gz},
        "motion": motion,
        "swing": angle,
        "finish": end,
        "eye": eye,
        "lens": lens,
        "roll": roll,
        "triangles": sum(len(f) - 2 for _, faces in parts.values() for f in faces),
    }
    if info["triangles"] > 12000 or not any(n.startswith("Grip_") for n in parts):
        raise ValueError(key)
    return parts, info


def export(key, parts):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    root = bpy.data.objects.new(key, None)
    bpy.context.collection.objects.link(root)
    for name, (verts, faces) in parts.items():
        mesh = bpy.data.meshes.new(name)
        mesh.from_pydata(verts, [], faces)
        mesh.update()
        uv = mesh.uv_layers.new(name="Metres")
        for face in mesh.polygons:
            major = max(range(3), key=lambda i: abs(face.normal[i]))
            a, b = ((1, 2), (0, 2), (0, 1))[major]
            for idx in face.loop_indices:
                point = verts[mesh.loops[idx].vertex_index]
                uv.data[idx].uv = (point[a], point[b])
        obj = bpy.data.objects.new(name, mesh)
        bpy.context.collection.objects.link(obj)
        obj.parent = root
    bpy.ops.export_scene.fbx(
        filepath=str(DEST / (key + ".fbx")),
        axis_forward="-Z",
        axis_up="Y",
        object_types={"MESH", "EMPTY"},
        bake_anim=False,
        add_leaf_bones=False,
        use_metadata=False,
    )


DEST.mkdir(parents=True, exist_ok=True)
shots = []
for row in SHOTS:
    parts, info = design(row)
    if (parts, info) != design(row) or any(
        other["id"] == info["id"] for other in shots
    ):
        raise ValueError(row[0])
    if "--validate-only" not in sys.argv:
        export(row[0], parts)
    shots.append(info)
if "--validate-only" not in sys.argv:
    (DEST / "Catalog.json").write_text(json.dumps({"shots": shots}, indent=2) + "\n")
print("DoorShots: measured and repeated", len(shots), "designs")
