"""Build the opening dream in Unity metres. The mother's threshold is the origin."""
import hashlib
import json
import math
import runpy
import sys
from collections import defaultdict
from pathlib import Path

import bpy

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
import bar_parts as bp
import interior_kit as kit


def geometry():
    groups = defaultdict(list)
    cable_kit = runpy.run_path(str(HERE / "build-cableway-crafted-parts-3d-model.py"))
    cable = cable_kit["make_geometry"]()

    def add(name, solid):
        vertices, faces = solid
        if bp.signed_volume(solid) < 0:
            faces = [tuple(reversed(f)) for f in faces]
        groups[name].append((vertices, faces))

    def box(name, pos, size, rotation=(0, 0, 0)):
        body = bp.u_box((0, 0, 0), size, min(.032, min(size) * .20))
        add(name, kit.translated(bp.u_rotated(body, rotation), pos))

    def fitting(role, name, pos, size):
        add(name, kit.translated(kit.scaled(cable[role], size), pos))

    # The incoming car is drawn from the working mountain line's crafted profiles.
    fitting("Roof", "Cabin_Steel", (0, 2.2, 0), (2.05, .15, 2.3))
    fitting("Deck", "Cabin_Steel", (0, -.08, 0), (2, .16, 2.2))
    fitting("Bench", "Cabin_Wood", (0, .48, -.76), (1.8, .12, .43))
    for x in (-.96, .96):
        fitting("Skirt", "Cabin_Steel", (x, .39, 0), (.07, .78, 2.2))
        for z in (-1.02, 1.02):
            fitting("PostY", "Cabin_Steel", (x, 1.44, z), (.065, 1.45, .065))
    box("Cabin_Steel", (0, .43, -1.05), (1.88, .86, .065))
    box("Cabin_Steel", (0, 2.72, 0), (.15, 1.04, .16))
    box("Rail_Steel", (.94, 0, 0), (1.88, .055, .055))

    box("Street_Snow", (0, -.62, -29), (38, 1.1, 58))
    box("Street_Wood", (0, .00, -32), (3.6, .13, 5))
    for side in (-1, 1):
        for i in range(12):
            z = -30 + i * 2.55
            height = .50 + .20 * math.sin(i * 1.8 + side)
            box("Street_Snow", (side * (2.28 + .15 * math.cos(i)), height * .22, z),
                (1.15, height, 3.0), (2 * math.cos(i), 4 * math.sin(i), side * 14))
    # A cradle of wind-loaded banks and irregular tree crowns closes the stage at eye level.
    for side in (-1, 1):
        for i in range(19):
            z = -53 + i * 3.7
            x = side * (14 + 1.6 * math.sin(i * 2.18 + side))
            height = 6.8 + 2.4 * math.sin(i * 1.53 + side)
            add("Street_Snow", bp.u_tapered_cylinder((x, .0, z), (9, 1.7, 7.5), .37, 7))
            for row in range(3):
                h = height * (.35 + .21 * row)
                width = height * (.40 - .085 * row)
                add("Street_Needles", bp.u_tapered_cylinder((x, h, z),
                    (width, height*.23, width*.91), .025, 7))
    for z in (-52, -42, -33):
        for x in (-2.23, 2.23):
            box("Street_Steel", (x, 2.1, z), (.15, 4.2, .16), (0, 0, x*2))
        box("Street_Steel", (-1.4, 4.15, z), (7.2, .17, .18))
    for x in (0, -4.1):
        box("Street_Steel", (x, 3.25, -44), (.036, .036, 29))
    # A maintained block house, with an actual open shaft behind its hinged leaf.
    for x in (-2.16, 2.16):
        box("Street_Stone", (x, .37, .25), (3.12, .74, 1))
        for row in range(10):
            box("Street_Wood", (x, .86 + row * .245, .19), (3.12, .246, .88))
        for pane in (-.28, .28):
            box("Street_Glass", (x + pane, 1.8, -.275), (.49, .78, .045))
        box("Street_Wood", (x, 1.35, -.34), (1.33, .12, .23))
        box("Street_Wood", (x, 2.25, -.31), (1.27, .13, .15))
    box("Street_Wood", (0, 2.77, .18), (1.24, .95, .88))
    for course in range(5):
        width = 7.25 - course * 1.48
        box("Street_Wood", (0, 3.23 + course*.235, .20), (width, .245, .88))
    for side in (-1, 1):
        box("Street_Snow", (side * 1.97, 3.83, 1.9), (4.31, .24, 5.4), (0, 0, -side * 16))
    for x in (-.64, .64):
        box("Street_Wood", (x, 1.13, -.31), (.115, 2.26, .21))
    box("Street_Wood", (0, 2.28, -.31), (1.4, .14, .21))
    for i in range(5):
        box("Leaf_Wood", (.113 + i * .222, 1.10, 0), (.221, 2.20, .08))
    for y in (.24, 1.94):
        box("Leaf_Steel", (.21, y, -.05), (.40, .052, .027))
    box("Leaf_Steel", (.94, 1.00, -.11), (.17, .04, .10))
    # Rough plaster, repeated architraves and one locked panel in a vertical corridor.
    for x in (-1.34, 1.34):
        box("Shaft_Plaster", (x, -4.7, 1.62), (.17, 14.1, 3.4))
    box("Shaft_Plaster", (0, -4.7, 3.30), (2.85, 14.1, .16))
    box("Shaft_Plaster", (0, -6.15, -.06), (2.85, 12.1, .14))
    box("Shaft_Plaster", (0, 2.30, 1.65), (2.86, .15, 3.4))
    for y in (.05, -2.85, -5.75, -8.65):
        for x in (-1.23, 1.23):
            box("Shaft_Wood", (x, y, 1.64), (.09, .14, 3.16))
        box("Shaft_Wood", (0, y, 3.17), (2.52, .15, .12))
    box("Shaft_Wood", (1.227, -4.34, 1.52), (.09, 2.12, 1.03))
    box("Shaft_Steel", (1.14, -4.33, 1.91), (.13, .045, .14))
    # Chair being glued and an open, empty milk churn beneath a downpipe.
    for x in (-1.62, -1.22):
        for z in (-17.35, -16.94):
            box("Street_Wood", (x, .42 if z < -17 else .22, z), (.065, .84 if z < -17 else .44, .065))
    box("Street_Wood", (-1.42, .46, -17.14), (.52, .08, .51))
    box("Street_Wood", (-1.42, .83, -17.35), (.47, .13, .05), (0, 0, -5))
    box("Street_Steel", (1.69, 1.80, -9.8), (.11, 2.5, .13))
    box("Street_Steel", (2.76, 3.04, -9.8), (2.25, .11, .16), (0, 0, 3))
    churn = cable_kit["turned"]
    # The return contour forms the visible inner rim and bottom.
    body = churn([(-1,.33),(-.92,.40),(.44,.40),(.70,.28),(.92,.26),(1,.30),
                  (1,.24),(.74,.22),(.4,.34),(-.8,.34)], 20, True)
    add("Street_Enamel", kit.translated(kit.scaled(body, (.94, .35, .94)), (1.68, .35, -9.8)))
    return {k: kit.merge_all(v) for k, v in groups.items()}


def main():
    out = HERE.parent / "Assets/Resources/Home"
    data = geometry()
    signature = hashlib.sha256(json.dumps(data, sort_keys=True).encode()).hexdigest()
    bpy.ops.object.select_all(action="SELECT")
    bpy.ops.object.delete(use_global=False)
    records = {}
    for name, solid in data.items():
        assert bp.signed_volume(solid) > 0
        vertices, faces = bp.to_source(solid)
        mesh = bpy.data.meshes.new(name)
        mesh.from_pydata(vertices, [], faces)
        mesh.update()
        uv = mesh.uv_layers.new(name="UVMap")
        for poly in mesh.polygons:
            major = max(range(3), key=lambda axis: abs(poly.normal[axis]))
            a, b = [i for i in range(3) if i != major]
            for loop in poly.loop_indices:
                v = mesh.vertices[mesh.loops[loop].vertex_index].co
                uv.data[loop].uv = (v[a], v[b])
        obj = bpy.data.objects.new(name, mesh)
        bpy.context.collection.objects.link(obj)
        records[name] = {"bounds": kit.bounds(solid), "triangles": kit.triangle_count(solid)}
    bpy.ops.export_scene.fbx(filepath=str(out / "OpeningNightmare3D.fbx"), object_types={"MESH"},
        axis_forward="-Z", axis_up="Y", apply_scale_options="FBX_SCALE_ALL", bake_anim=False,
        add_leaf_bones=False, mesh_smooth_type="FACE")
    (out / "OpeningNightmare3D.json").write_text(json.dumps({"signature": signature, "parts": records},
        indent=2) + "\n")


if __name__ == "__main__":
    main()
