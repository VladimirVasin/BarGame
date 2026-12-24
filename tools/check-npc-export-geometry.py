#!/usr/bin/env python3
"""Compare published NPC FBX parts to their evaluated source and manifest."""
from __future__ import annotations

import argparse
import json
import sys
from pathlib import Path

import bpy

ROOT = Path(__file__).resolve().parents[1]
FAMILIES = (
    ("Assets/Pedestrians", "ArtSource/Pedestrians/Blender"),
    ("Assets/Vehicles/Drivers/Models", "ArtSource/Vehicles/Drivers/Blender"),
    ("Assets/Supermarket/Cashier/Models", "ArtSource/Supermarket/Cashier/Blender"),
    ("Assets/Resources/VillageLife", "ArtSource/VillageLife"),
    ("Assets/Resources/City/EastExit/Guards", "ArtSource/City/EastExit/Guards"),
    ("Assets/Resources/City/Port/Foreman", "ArtSource/City/Port/Foreman"),
    ("Assets/Resources/City/Cannery/Receiver", "ArtSource/City/CanneryReceiver"),
)


def triangles(mesh):
    return sum(len(polygon.vertices) - 2 for polygon in mesh.polygons)


def check_movement(model, name, expected, errors):
    obj = bpy.data.objects.get(name)
    keys = obj.data.shape_keys.key_blocks if obj and obj.data.shape_keys else {}
    for key in sorted(expected):
        if key in keys and abs(keys[key].value) > 1e-6:
            errors.append(f"{model}: {name} exported with active movement {key}")
        if key not in keys or not any((p.co - q.co).length > 1e-6 for p, q in
                                      zip(keys[key].data, keys["Basis"].data, strict=True)):
            errors.append(f"{model}: {name} missing movement {key}")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--model", action="append", default=[], help="Optional exact model stem")
    parser.add_argument("--validate-only", action="store_true")
    args = parser.parse_args(sys.argv[sys.argv.index("--") + 1:])
    errors = []
    checked = set()
    for asset_folder, source_folder in FAMILIES:
        for path in sorted((ROOT / asset_folder).rglob("*.json")):
            payload = json.loads(path.read_text(encoding="utf-8"))
            if not payload.get("joint_surfaces") and path.stem not in ("EastGuardJunior", "EastGuardSenior"):
                continue
            if not path.with_suffix(".fbx").is_file():
                continue
            if args.model and path.stem not in args.model:
                continue
            checked.add(path.stem)
            names = {part["name"] for part in payload["parts"]}
            bpy.ops.wm.open_mainfile(filepath=str(ROOT / source_folder / (path.stem + ".blend")))
            depsgraph = bpy.context.evaluated_depsgraph_get()
            source = {}
            expressions = set()
            for name in names:
                obj = bpy.data.objects[name]
                if name == "GEO_FaceSurface" and obj.data.shape_keys:
                    expressions = {k.name for k in obj.data.shape_keys.key_blocks if k.name.startswith("Face.")}
                evaluated = obj.evaluated_get(depsgraph)
                mesh = evaluated.to_mesh()
                source[name] = triangles(mesh)
                evaluated.to_mesh_clear()
            if sum(source.values()) != payload["triangle_count"]:
                errors.append(f"{path.stem}: evaluated source differs from manifest triangles")
            bpy.ops.wm.read_factory_settings(use_empty=True)
            bpy.ops.import_scene.fbx(filepath=str(path.with_suffix(".fbx")), use_anim=False)
            exported = {obj.name: triangles(obj.data) for obj in bpy.data.objects if obj.type == "MESH"}
            if set(exported) != names:
                errors.append(f"{path.stem}: exported part names differ: {sorted(set(exported) ^ names)}")
            differences = [(name, source[name], exported.get(name))
                           for name in sorted(names) if source[name] != exported.get(name)]
            if differences:
                errors.append(f"{path.stem}: evaluated/exported triangles differ {differences}")
            if path.stem in ("EastGuardJunior", "EastGuardSenior", "CanneryReceiver", "SnowNeighbor", "LakeFisherman3D", "CemeteryWatchman3D", "PipebackRoller3D", "StationWorker", "PortForeman"):
                face = bpy.data.objects["GEO_FaceSurface"].data
                uv = face.uv_layers.active.data
                if any(len({tuple(uv[i].uv) for i in p.loop_indices}) != 1 for p in face.polygons):
                    errors.append(f"{path.stem}: facial polygons must use solid colours")
                if "face_atlas" in payload or "texture" in payload.get("face", {}):
                    errors.append(f"{path.stem}: unexpected face atlas dependency")
                expressions.update(("Face.Open", "Face.Round", "Face.Wide", "Face.Teeth"))
            if expressions or path.stem == "LakeFisherman3D":
                expressions.update(("Face.Blink", "Face.Raise", "Face.Frown"))
                check_movement(path.stem, "GEO_FaceSurface", expressions, errors)
            if path.stem == "PortForeman":
                # The seated foreman keeps his measured carrot contact.
                # The chin and lips deform one continuous head.
                chin = payload["secondary_chin"]
                for part in chin["renderers"]:
                    check_movement(path.stem, part["renderer"], chin["shapes_source_metres"], errors)
                if exported.get(payload["dialogue_face"]["renderer"], 0) < 2 * 24 * 24:
                    errors.append("PortForeman: expected the subdivided eye, nose and lip surface")
            for seam in payload.get("joint_surfaces", {}).get("seams", []):
                key = seam.get("corrective_shape")
                for name in set(seam["renderers"]):
                    obj = bpy.data.objects.get(name)
                    if key and (obj is None or not obj.data.shape_keys or key not in obj.data.shape_keys.key_blocks):
                        errors.append(f"{path.stem}: {name} exported corrective missing {key}")
            print(f"NPC EXPORT {path.stem}: source={sum(source.values())}, FBX={sum(exported.values())}, manifest={payload['triangle_count']}", flush=True)
    if missing := set(args.model) - checked:
        errors.append("Requested NPC models were not checked: " + ", ".join(sorted(missing)))
    if not checked:
        raise RuntimeError("No matching NPC models were checked")
    if errors:
        raise RuntimeError("NPC export geometry failed:\n" + "\n".join(errors))
    print(f"NPC export geometry passed: {len(checked)} models, exact parts, evaluated triangles, expressions and corrective keys", flush=True)


if __name__ == "__main__":
    main()
