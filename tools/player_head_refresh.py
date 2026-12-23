"""Refit only the portrait surfaces of a published Hero V2 without rebaking actions."""
import hashlib
from itertools import pairwise
from pathlib import Path
from types import SimpleNamespace

import bpy
import player_corruption
import player_detailed_model
import player_face_geometry as face
from mathutils import Vector


def refit(module, builder):
    result = builder.result
    # Reuse the production vertex order so skin weights, UVs and all rig
    # references survive. Re-evaluate the same authoring functions as a full build.
    points = {"GEO_Head": module.common.make_ringed_ellipsoid(Vector((0, -.018, 0)), face.HEAD_RINGS, 12)[0]}
    for side, sign in (("L", 1.), ("R", -1.)):
        points["GEO_Ear." + side] = face.ear_geometry(module.common, sign, 1.)[0]
        points["GEO_HairCurtain." + side] = player_detailed_model.forelocks(side, sign, 1.)[0]
    parts = [p for p in result.parts if p.obj.name in points]
    if len(parts) != len(points):
        raise ValueError("Incomplete head surface set")
    for part in parts:
        obj = part.obj
        keys = obj.data.shape_keys.key_blocks
        for i, (vertex, point) in enumerate(zip(obj.data.vertices, points[obj.name], strict=True)):
            vertex.co = point - obj.location
            keys[0].data[i].co = vertex.co
        obj.data.update()
    surface = bpy.data.objects["GEO_FaceSurface"]
    builder._build_face_surface(surface)
    parts.append(next(p for p in result.parts if p.obj == surface))
    # Refresh the short/long targets on every lock, including the weighted nape.
    parts.extend(p for p in result.parts if p.role == "hair" and p.obj.name not in points)
    player_corruption.author(SimpleNamespace(parts=parts, rig=result.rig))


def refresh(module, config):
    if config.animation_fbx is not None or config.height != 1.75:
        raise ValueError("Head refit requires production scale and --skip-animation-export")
    data, builder = module.player_counter_seat_actions.load(module, config)
    result = builder.result
    builder._reset_pose()
    refit(module, builder)
    first = player_corruption.manifest(result)
    refit(module, builder)
    if first != player_corruption.manifest(result):
        raise ValueError("Head refit did not converge")
    mesh = bpy.data.objects["GEO_FaceSurface"].data
    mesh.calc_loop_triangles()
    part = next(p for p in data["parts"] if p["name"] == "GEO_FaceSurface")
    part.update(vertices=len(mesh.vertices), triangles=len(mesh.loop_triangles))
    quality = data["quality"] = player_detailed_model.manifest(result)["quality"]
    data["triangle_count"] = quality["complete_triangle_count"]
    print("Head refit", quality, flush=True)
    if quality["worn_triangle_count"] > 10860 or data["triangle_count"] > 12500:
        raise ValueError("Portrait exceeds Hero V2 budget")
    surface = bpy.data.objects["GEO_FaceSurface"]
    keys = mesh.shape_keys.key_blocks
    face.validate(surface)
    for side in ("L", "R"):
        ear = bpy.data.objects["GEO_Ear." + side]
        heights = [(ear.matrix_world @ v.co).z for v in ear.data.vertices]
        if abs(max(heights) - 1.621) > .005 or abs(min(heights) - 1.557) > .005:
            raise ValueError(f"{ear.name} must span the brow and nasal base")
    # Both lips seal exactly at rest, independently of wasting and speech.
    # The open bite must stay within the lower face even on the final stage.
    mid = face._grid().index((32, 47))
    lower = max(i for i, uv in enumerate(face._grid()) if uv == (32, 47))
    for shape in ("Basis", "HeroCorruption", "Face.Jaw", "Face.Purse", "Face.Reveal"):
        gap = keys[shape].data[mid].co.z - keys[shape].data[lower].co.z
        if not (.015 < gap < .019 if shape == "Face.Reveal" else abs(gap) < .00001):
            raise ValueError(f"Unexpected lip gap in {shape}: {gap}")
    data["face_deformation"] = list(face.SHAPES)
    clean, grown = keys[0].data, keys["HeroCorruption"].data
    hems = [min((surface.matrix_world @ a.co.lerp(b.co, weight / 100.)).z
                for a, b in zip(clean, grown)) for weight in player_corruption.STAGE_WEIGHTS]
    if any(a <= b for a, b in pairwise(hems)) or hems[0] - hems[-1] < .035:
        raise ValueError(f"Beard must extend at every stage: {hems}")
    path = module.DEFAULT_FACE_ATLAS
    atlas_hash = module.build_face_atlas(path, module.DEFAULT_EXPRESSION_SHEET)
    # Older sources may still resolve these relative to the export staging
    # folder. Dependent renders (e.g. the scarf) open the blend directly.
    for image in bpy.data.images:
        for atlas in (path, module.DEFAULT_CLOTHING_ATLAS):
            if Path(image.filepath).name == atlas.name:
                image.filepath = bpy.path.relpath(str(atlas))
                image.reload()
    module.dialogue_face_atlas.generate(module.dialogue_face_atlas.OUTPUT)
    data["detail_authoring_sha256"] = hashlib.sha256(Path(player_detailed_model.__file__).read_bytes()).hexdigest()
    data["face_atlas"]["sha256"] = atlas_hash
    data["face_paint_sha256"] = hashlib.sha256(Path(module.player_face_paint.__file__).read_bytes()).hexdigest()
    data["hero_corruption"].update(first, authoring_sha256=hashlib.sha256(Path(player_corruption.__file__).read_bytes()).hexdigest())
    data["hair"]["lengths"] = first["hair_lengths"]
    signature = module.content_signature(config, result, atlas_hash, data["texture_bindings"][0]["sha256"],
                                         data["bare_skin_atlas"]["sha256"])
    data["content_signature_sha256"] = signature
    result.root["bp_content_signature_sha256"] = signature
    bpy.context.scene["bp_content_signature_sha256"] = signature
    config.manifest.write_bytes(module.player_body_hair_surfaces.json_bytes(data))
    for kind in ("Face", "Dialogue"):
        player_corruption.refresh_face_atlases(config.manifest, kind)
    module.player_body_hair_surfaces.publish_maps()
    module.export_model_fbx(config.fbx, result)
    module.common.save_blend(config.output)
