"""Watch platform and suspended lamp in the eastern wall kit's metre basis."""
import hashlib
import json
import runpy
import sys
from pathlib import Path

sys.dont_write_bytecode = True
east = runpy.run_path(str(Path(__file__).with_name("build-city-east-exit-3d-model.py")))
kit, bp, bpy = (east[key] for key in ("kit", "bp", "bpy"))
box, beam, cylinder = (east[key] for key in ("box", "beam", "cylinder"))
out = east["MODEL_DIR"]
name = "CityEastTower3D"
anchors = {"Deck": (.52, 9.2, 1.10), "Swivel": (0, 10.77, 3.45), "Lens": (0, 0, .54)}


def assemble():
    batches = {}

    def add(role, shape, group="Watch"):
        if bp.signed_volume(shape) <= 0:
            raise ValueError((role, kit.bounds(shape)))
        batches.setdefault(group, {}).setdefault(role, []).append(shape)

    def panel(role, center, size, bevel=.009, group="Watch"):
        add(role, box(center, size, bevel), group)

    # Four raked bays, bolted sockets and a return corbel behind the last panel
    # where there is no walkable land east of the cemetery.
    panel("Stone", (0, .03, 1.38), (3.6, .92, 3.92), .045, "Return")
    for side in (-1, 1):
        for edge in (-1, 1):
            x, z = 1.34*side, 1.34*edge
            panel("Stone", (x, -.48, z), (.65, 2.18, .65), .035)
            panel("SteelRust", (x, .66, z), (.46, .12, .46))
            panel("Steel", (x, 4.88, z), (.19, 8.36, .19))
            panel("SteelDark", (1.49*side, 10.42, 1.49*edge), (.106, 2.48, .106))
            for y in (3.42, 6.2, 8.87):
                panel("SteelRust", (x, y, z), (.23, .33, .23))
        for row in range(3):
            y = .75 + row*2.76
            for direction in (-1, 1):
                h = (1.34 + .055*direction)*side
                a, b = -1.31*direction, 1.31*direction
                add("SteelDark", beam((a, y, h), (b, y+2.7, h), .088, .075))
                add("Steel", beam((h, y, a), (h, y+2.7, b), .088, .075))
        panel("SteelDark", (side*1.35, 8.95, 0), (.17, .27, 3.55))
        panel("Steel", (side*1.5, 9.67, 0), (.06, .88, 2.96))
        panel("SteelRust", (side*1.5, 10.16, 0), (.095, .09, 3.06))
        panel("Steel", (side*.82, 9.52, 1.5), (1.3, .64, .068))
        panel("SteelService", (side*.82, 10.19, 1.5), (1.3, .065, .065))
        panel("SteelDark", (side*.19, 9.7, 1.5), (.06, 1.06, .08))
        panel("SteelDark", (side*.32, 5.04, -1.85), (.06, 10.15, .065))
        for y in (1, 4.1, 7.1, 9):
            add("SteelRust", beam((side*.32, y, -1.85), (side*1.34, y, -1.34), .07))
        add("Steel", beam((side*1.49, 10.99, 1.49), (side*.93, 11.61, 1.49), .093))
        panel("SteelDark", (side*.26, 11.59, 1.24), (.125, .19, 4.74))
        add("Steel", beam((side*.26, 11.42, 3.45), (side*1.49, 11.24, 1.49), .095))
    for i in range(32):
        panel("SteelService", (0, .27+i*.286, -1.85), (.61, .04, .072), .005)
    panel("Steel", (0, 9.10, 0), (3.55, .2, 3.55), .019)
    panel("SteelDark", (0, 9.02, 1.76), (3.6, .28, .1))
    panel("Steel", (-.96, 10.35, -1.49), (1.07, 2.32, .08))
    panel("Steel", (.96, 10.35, -1.49), (1.07, 2.32, .08))
    panel("SteelRust", (0, 11.58, 0), (3.53, .14, 3.56))
    panel("Roof", (0, 11.72, 0), (3.98, .16, 3.99), .03)
    for i in range(-7, 8):
        panel("SteelDark", (i*.25, 11.81, 0), (.032, .046, 3.92), .006)
    # Junction box, conduit and pendant. The fork yaws and the barrel pitches.
    panel("SteelService", (-.58, 9.94, 1.39), (.56, .37, .29))
    panel("SteelDark", (-.58, 10.15, 1.39), (.61, .06, .32))
    panel("SteelRust", (-.36, 10.84, 1.49), (.047, 1.54, .048))
    panel("SteelDark", (0, 11.55, 3.45), (.68, .19, .32))
    add("SteelRust", cylinder((0, 11.425, 3.45), .17, .17, 12))
    panel("Steel", (0, .59, 0), (1.12, .105, .17), group="Fork")
    for side in (-1, 1):
        panel("Steel", (side*.51, .27, 0), (.077, .63, .15), group="Fork")
    add("SteelRust", bp.u_rotated(cylinder((0, 0, 0), .112, 1.18, 12), (0, 0, 90)), "Fork")
    for z, radius, depth, role in ((-.4, .315, .18, "SteelDark"), (0, .398, .78, "Steel"),
                                   (-.29, .414, .043, "SteelRust"), (.30, .432, .12, "SteelDark"),
                                   (.42, .448, .13, "SteelService"), (.49, .407, .048, "Glow")):
        add(role, bp.u_rotated(cylinder((0, z, 0), radius, depth, 20), (90, 0, 0)), "Drum")
    return {key: {role: kit.merge_all(parts) for role, parts in batch.items()}
            for key, batch in batches.items()}


def measured():
    data = assemble()
    raw = east["manifest_for"](data)
    manifest = {key: raw[key] for key in ("signature", "units", "assemblies", "triangle_count")}
    manifest.update(generator=Path(__file__).name, anchors=anchors)
    if manifest["triangle_count"] > 12500:
        raise ValueError(manifest["triangle_count"])
    return data, json.dumps(manifest, indent=2) + "\n"


def main():
    data, body = measured()
    path = out / (name + ".json")
    if body != measured()[1]:
        raise ValueError("Nondeterministic eastern tower")
    if "--validate-only" in sys.argv:
        if path.read_text() != body:
            raise ValueError("Stale eastern tower")
    else:
        east["PITCH"].update(Steel=2, SteelDark=2, SteelService=2, SteelRust=2)
        root, groups = east["build_scene"](data, "ROOT_" + name)
        for label, (x, y, z) in anchors.items():
            anchor = bpy.data.objects.new(label, None)
            bpy.context.scene.collection.objects.link(anchor)
            anchor.parent = groups["Drum" if label == "Lens" else "Watch"]
            anchor.location = (x, z, y)
        bpy.ops.object.select_all(action="SELECT")
        bpy.context.view_layer.objects.active = root
        bpy.ops.export_scene.fbx(filepath=str(out / (name + ".fbx")), use_selection=True,
                                 object_types={"EMPTY", "MESH"}, axis_forward="-Z", axis_up="Y",
                                 apply_scale_options="FBX_SCALE_NONE", bake_space_transform=False,
                                 add_leaf_bones=False, bake_anim=False, mesh_smooth_type="FACE")
        path.write_text(body)
        for ext in (".fbx", ".json"):
            meta = out / (name + ext + ".meta")
            if meta.exists():
                continue
            template = (out / ("CityEastExit3D" + ext + ".meta")).read_text()
            guid = hashlib.md5((name + ext).encode()).hexdigest()
            lines = ["guid: " + guid if line.startswith("guid:") else
                     line.replace("isReadable: 1", "isReadable: 0") for line in template.splitlines()]
            meta.write_text("\n".join(lines) + "\n")
    print("CityEastTower3D verified", json.loads(body)["triangle_count"])


if __name__ == "__main__":
    main()
