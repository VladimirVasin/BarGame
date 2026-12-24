"""Chest belt in the existing pistol grip frame. Run via tools/run-blender.py."""
import argparse
import importlib.util
import json
import math
import sys
from pathlib import Path

import bpy
from mathutils import Matrix, Vector
from mathutils.bvhtree import BVHTree

ROOT = Path(__file__).resolve().parents[1]
sys.dont_write_bytecode = True
sys.path.insert(0, str(ROOT / "tools"))
spec = importlib.util.spec_from_file_location("carry", ROOT / "tools/build-combat-weapon-carry-3d-model.py")
carry = importlib.util.module_from_spec(spec)
spec.loader.exec_module(carry)
kit = carry.kit
kit.SURFACES = {"Leather": (.265, .192, .133), "Webbing": (.345, .278, .185), "Steel": (.48, .45, .39)}
# Measured on Player3DV2 with CombatWeaponCarry/Bindings in the bind pose.
ORIGIN = Vector((-.178513, 1.341323, .077429))
AXES = Matrix(((.422706, -.009391, -.906218), (.906260, .000522, .422721),
               (-.003497, -.999956, .008731)))
HEIGHT = 1.248


def dock(point):
    return tuple(AXES @ (Vector(point) - ORIGIN))


def torso(name, sides):
    obj = bpy.data.objects[name]
    rows = []
    for height in (1.204, 1.247, 1.304):
        points = set()
        for vertex in obj.data.vertices:
            x, y, z = obj.matrix_world @ vertex.co
            if abs(z - height) < .0001:
                points.add((round(-x, 6), round(-y, 6)))
        if len(points) != sides:
            raise ValueError(f"Check {name} ring at {height}: {len(points)}")
        rows.append(sorted((Vector(p) for p in points), key=lambda p: math.atan2(p.y, p.x) % math.tau))
    # Match the front centre and walk the same anatomical stations on each row.
    for i, row in enumerate(rows):
        start = max(range(sides), key=lambda j: row[j].x)
        rows[i] = row[start:] + row[:start]
    return rows


def upper_body(shirt):
    vertices, faces = [], []
    for obj in bpy.data.objects:
        if obj.type != "MESH" or not (obj.name.startswith(("GEO_Shoulder.", "GEO_Torso")) or
                                      shirt and obj.name.startswith(("CLO_ShirtBody", "CLO_ShirtSleeve."))):
            continue
        start = len(vertices)
        for vertex in obj.data.vertices:
            x, y, z = obj.matrix_world @ vertex.co
            vertices.append((-x, z, -y))
        faces.extend(tuple(start + i for i in face.vertices) for face in obj.data.polygons)
    return BVHTree.FromPolygons(vertices, faces)


def shoulder_strap(item, group, surface, side):
    # A flat strap from the front belt over the clavicle to the back belt.
    # Sample both edges independently so they lie on the sloping shoulder.
    stations = [(1.246, 0), (1.270, 0), (1.30, 0), (1.325, 0)]
    stations += [(1.34, degree) for degree in range(0, 181, 9)]
    stations += [(height, 180) for height in (1.325, 1.30, 1.27, 1.246)]
    vertices, faces = [], []
    profile = ((-.017, .003), (-.018, .004), (-.018, .006), (-.017, .0075),
               (0., .0075), (.017, .0075), (.018, .006), (.018, .004), (.017, .003), (0., .003))
    width = len(profile)
    for height, degree in stations:
        angle = math.radians(degree)
        outward = Vector((0., math.sin(angle), math.cos(angle)))
        x = side * (.105 + .015 * math.sin(angle))
        for across, depth in profile:
            origin = Vector((x + across, height, 0.))
            point = surface.ray_cast(origin + .24 * outward, -outward, .24)[0]
            if point is None:
                raise ValueError(f"Missing {group} shoulder at {origin}, {degree} degrees")
            vertices.append(dock(point + outward * (depth + .002 * math.sin(angle))))
    for j in range(len(stations) - 1):
        for i in range(width):
            a = j * width + i
            b = j * width + (i + 1) % width
            faces.append((a, b, b + width, a + width))
    faces.extend((tuple(reversed(range(width))), tuple(range(len(vertices) - width, len(vertices)))))
    if kit.bp.signed_volume((vertices, faces)) < 0:
        faces = [tuple(reversed(face)) for face in faces]
    item.add("Leather", (vertices, faces), group)


def belt(item, group, rows):
    sides = len(rows[0])

    def section(height):
        if height < 1.247:
            return [a.lerp(b, (height - 1.204) / .043) for a, b in zip(*rows[:2])]
        return [a.lerp(b, (height - 1.247) / .057) for a, b in zip(*rows[1:])]

    # A rolled edge on both sides. Reserve space for the slight spine blend
    # below the chest bone. Follow the knit and skin polygons independently.
    profile = ((-.017, .004), (-.017, .006), (-.016, .007), (.016, .007),
               (.017, .006), (.017, .004), (.016, .003), (-.016, .003))
    vertices, faces = [], []
    for dy, offset in profile:
        row = section(HEIGHT + dy)
        for i, p in enumerate(row):
            tangent = (row[(i + 1) % sides] - row[i - 1]).normalized()
            x, z = p + Vector((tangent.y, -tangent.x)) * offset
            vertices.append(dock((x, HEIGHT + dy, z)))
    for j in range(len(profile)):
        for i in range(sides):
            a, b = j * sides, ((j + 1) % len(profile)) * sides
            k = (i + 1) % sides
            faces.append((a + i, a + k, b + k, b + i))
    if kit.bp.signed_volume((vertices, faces)) < 0:
        faces = [tuple(reversed(face)) for face in faces]
    item.add("Leather", (vertices, faces), group)
    surface = upper_body(group == "Shirt")
    for side in (-1, 1):
        shoulder_strap(item, group, surface, side)

    # Tangent at the sternum. A worn folded tongue sits inside a steel frame.
    row = section(HEIGHT)
    front = row[sides // 4].y + .007

    def detail(role, x, y, z, size):
        points, polys = kit.bp.u_box((x, HEIGHT + y, front + z), size, .0008)
        item.add(role, ([dock(p) for p in points], polys), group)

    detail("Webbing", .004, 0, .0005, (.070, .029, .005))
    for sign in (-1, 1):
        detail("Steel", sign * .021, 0, .004, (.004, .041, .005))
        detail("Steel", 0, sign * .0185, .004, (.040, .004, .005))
    detail("Steel", -.003, 0, .006, (.034, .003, .003))
    detail("Leather", .033, 0, .002, (.009, .035, .007))

    # Return around the outside of the pocket. Leave the bore, magazine and
    # hand-off path clear. The short inside leg beds into the chest belt.
    item.box("Webbing", (.023, .036, .093), (.004, .045, .024), group, chamfer=.0008)
    item.box("Leather", (0., .005, .083), (.049, .004, .019), group, chamfer=.0008)
    item.box("Webbing", (-.023, .058, .083), (.004, .108, .019), group, chamfer=.0008)
    item.rod("Steel", (-.024, .10, .083), (-.026, .10, .083), .0035, group)


def build():
    item = kit.Item("PistolBelt")
    belt(item, "Bare", torso("GEO_Torso", 24))
    belt(item, "Shirt", torso("CLO_ShirtBody", 12))
    return [item]


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--model-dir", type=Path, default=ROOT / "Assets/Resources/CombatWeaponCarry")
    parser.add_argument("--validate-only", action="store_true")
    args = parser.parse_args(sys.argv[sys.argv.index("--") + 1:])
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=str(ROOT / "Assets/Player3D/V2/Models/PlayerCharacter3DV2.fbx"), use_anim=False)
    items = build()
    signature = kit.signature(items)
    if signature != kit.signature(build()):
        raise ValueError("Pistol belt builds differ")
    data = kit.manifest(items, signature)
    data.update(generator="tools/" + Path(__file__).name, generator_version="1.0", fits=["Bare", "Shirt"])
    path = args.model_dir / "PistolBelt.json"
    if args.validate_only:
        if json.loads(path.read_text()) != json.loads(json.dumps(data)):
            raise ValueError("Pistol belt manifest differs")
    else:
        kit.export(kit.build_objects(items)[0], path.with_suffix(".fbx"))
        path.write_text(json.dumps(data, indent=2) + "\n")
    kit.verify_fbx(args.model_dir, data)


if __name__ == "__main__":
    main()
