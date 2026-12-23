"""Render source-derived corruption portraits and a bounded 1/4/7 art review.

Uses the production source and unchanged original rig; this command never
saves the source or exports/rebuilds the animation bank. Review PNGs are
temporary Captures outputs. Portraits use the existing transparent 192x256
inventory camera and material/shape profile for each appearance.
"""
from __future__ import annotations

import argparse
import importlib.util
import json
import sys
from pathlib import Path

import bpy
from mathutils import Vector

ROOT = Path(__file__).resolve().parents[1]
sys.dont_write_bytecode = True
sys.path.insert(0, str(ROOT / "tools"))
import player_corruption
import player_corruption_hair


def load_module():
    spec = importlib.util.spec_from_file_location("hero_corruption_source", ROOT / "tools/build-player-3d-model-v2.py")
    module = importlib.util.module_from_spec(spec)
    sys.modules[spec.name] = module
    spec.loader.exec_module(module)
    return module


def load_result(module):
    original = json.loads(module.DEFAULT_MANIFEST.read_text(encoding="utf-8"))
    bpy.ops.wm.open_mainfile(filepath=str(module.DEFAULT_OUTPUT))
    rig = next(obj for obj in bpy.data.objects if obj.type == "ARMATURE")
    rig.animation_data_create().action = None
    parts = [module.common.PartRecord(bpy.data.objects[p["name"]], p["role"], p["bone"], p["sprite_part"], p["side"])
             for p in original["parts"]]
    actions = {p["name"]: module.common.ActionRecord(bpy.data.actions[p["name"]], p["category"],
        p["duration_seconds"], p["loop"], p["source_frame_count"], p["source_fps"]) for p in original["actions"]}
    return module.common.BuildResult(rig.parent, rig, {}, {}, parts=parts, actions=actions)


def apply_stage(result, stage, originals, face_path=None):
    amount = player_corruption.STAGE_WEIGHTS[stage - 1] / 100.
    for key in bpy.data.objects["GEO_FaceSurface"].data.shape_keys.key_blocks:
        if key.name.startswith("Face."):
            key.value = 0.
    clothing = {material.name for part in result.parts if part.role == "clothing"
                for material in part.obj.data.materials}
    linear = lambda value: value / 12.92 if value <= .04045 else ((value + .055) / 1.055) ** 2.4
    for part in result.parts:
        keys = part.obj.data.shape_keys
        if keys and keys.key_blocks.get(player_corruption.SHAPE_NAME):
            keys.key_blocks[player_corruption.SHAPE_NAME].value = amount
        if keys and keys.key_blocks.get(player_corruption_hair.SHORT_SHAPE):
            keys.key_blocks[player_corruption_hair.SHORT_SHAPE].value = player_corruption_hair.SHORT_WEIGHTS[stage-1]/100.
            keys.key_blocks[player_corruption_hair.LONG_SHAPE].value = player_corruption_hair.LONG_WEIGHTS[stage-1]/100.
    for material, color in originals:
        skin = material.name.startswith(("MAT_Skin", "MAT_Lip"))
        if skin or material.name in clothing:
            multiplier = tuple(linear(1. - amount * (.20, .09, .18)[i]) if skin else
                               1. - amount * (.22, .23, .33)[i] for i in range(3))
            target = tuple(color[i] * multiplier[i] for i in range(3)) + (color[3],)
            material.diffuse_color = target
            node = material.node_tree.nodes.get("Principled BSDF") if material.use_nodes else None
            if node:
                base = node.inputs["Base Color"]
                tint = material.node_tree.nodes.get("CorruptionPreviewTint")
                if base.is_linked and not skin:
                    # Textured garments use the complete authored wear atlas;
                    # flat shirt/edge cloth still takes the shared runtime tint.
                    texture = next((n for n in material.node_tree.nodes if n.type == "TEX_IMAGE"), None)
                    if texture is not None:
                        path = player_corruption.ROOT/"Assets/Player3D/V2/Textures/PlayerClothingAtlas.png" if stage == 1 else player_corruption.TEXTURE_DIR/f"Clothing{stage}.png"
                        texture.image = bpy.data.images.load(str(path), check_existing=True)
                        multiplier = (1.,1.,1.)
                    if tint is None:
                        source = base.links[0].from_socket
                        tint = material.node_tree.nodes.new("ShaderNodeMixRGB")
                        tint.name = "CorruptionPreviewTint"
                        tint.blend_type = "MULTIPLY"
                        tint.inputs[0].default_value = 1.
                        material.node_tree.links.new(source, tint.inputs[1])
                        material.node_tree.links.new(tint.outputs[0], base)
                    tint.inputs[2].default_value = (*multiplier, 1.)
                else:
                    base.default_value = target
    face = bpy.data.materials["MAT_FaceAtlas"].node_tree.nodes["TEX_PlayerFaceAtlas"]
    path = player_corruption.SOURCES["Face"] if stage == 1 else player_corruption.TEXTURE_DIR / f"Face{stage}.png"
    face.image = bpy.data.images.load(str(face_path or path), check_existing=True)


HEAD_VIEWS = (
    ("face", (0., -1.28, 1.625), (0., -.020, 1.565), 78.),
    ("three-quarter", (.66, -1.22, 1.640), (0., -.015, 1.555), 82.),
    ("profile", (1.26, -.12, 1.61), (0., -.020, 1.565), 78.),
    ("rear", (.33, 1.11, 1.79), (0., 0., 1.575), 78.),
)


def preview_head(module, directory, stage):
    """Use the current generators, including unexported locks, in a disposable scene."""
    directory = directory.resolve()
    if not directory.is_relative_to((ROOT / "Captures").resolve()):
        raise ValueError("Head previews belong under Captures/")
    directory.mkdir(parents=True, exist_ok=True)
    config = module.common.BuildConfig(output=directory / "review.blend", preview=None, portrait=None,
        manifest=None, glb=None, fbx=None, animation_fbx=None, height=1.75, seed=17301, pose="apose")
    atlas = directory / "PlayerFaceAtlas.png"
    module.build_face_atlas(atlas, None)
    builder = module.HeroV2Builder(config, atlas, module.DEFAULT_CLOTHING_ATLAS)
    builder.preview_only = True
    result = builder.build()
    if stage > 1:
        source = player_corruption.read_generated_png(atlas)
        atlas = directory / f"Face{stage}.png"
        amount = player_corruption.STAGE_WEIGHTS[stage - 1] / 100.
        player_corruption.texture_pixels("Face", source, amount).write_png(atlas)
    apply_stage(result, stage, [(m, tuple(m.diffuse_color)) for m in bpy.data.materials], atlas)

    def pose_hair(scene, depsgraph=None):
        player_corruption_hair.apply_preview_pose(result, stage)

    bpy.app.handlers.frame_change_post.append(pose_hair)
    try:
        for name, position, target, lens in HEAD_VIEWS:
            module.render_relaxed_study(directory / f"stage{stage}-{name}.png", result,
                                        Vector(position), Vector(target), lens)
    finally:
        bpy.app.handlers.frame_change_post.remove(pose_hair)


def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--head-preview", nargs="?", type=int, const=1, choices=range(1, 8),
                        help="Render four head views from current generators, without publishing or baking actions.")
    parser.add_argument("--output-dir", type=Path, default=player_corruption.TEXTURE_DIR)
    parser.add_argument("--review-dir", type=Path, default=ROOT / "Captures/hero-corruption-source")
    parser.add_argument("--hair-preview-dir", type=Path, help="Publish matched rear studies of the three hair lengths")
    parser.add_argument("--publish-base", action="store_true", help="Also refresh the relaxed hero studies")
    parser.add_argument("--mouth-review", action="store_true", help="Review closed, speaking and exposed teeth at all stages")
    parser.add_argument("--no-portraits", action="store_true")
    parser.add_argument("--no-review", action="store_true")
    args = parser.parse_args(argv)
    module = load_module()
    if args.head_preview:
        if args.publish_base or args.mouth_review or args.hair_preview_dir or args.no_review:
            parser.error("--head-preview is a standalone review")
        preview_head(module, args.review_dir, args.head_preview)
        return
    result = load_result(module)
    originals = [(m, tuple(m.diffuse_color)) for m in bpy.data.materials]
    current_stage = [1]
    def apply_hair_after_action(scene, depsgraph=None):
        player_corruption_hair.apply_preview_pose(result, current_stage[0])
    bpy.app.handlers.frame_change_post.append(apply_hair_after_action)
    if args.publish_base:
        apply_stage(result, 1, originals)
        module.render_relaxed_preview(module.DEFAULT_PREVIEW, result)
        paths = (module.DEFAULT_HEAD_FRONT, module.DEFAULT_HEAD_THREE_QUARTER,
                 module.DEFAULT_HEAD_FRONT.with_name("PlayerCharacter3DV2HeadProfile.png"))
        for path, (_, position, target, lens) in zip(paths, HEAD_VIEWS[:3], strict=True):
            module.render_relaxed_study(path, result, Vector(position), Vector(target), lens)
    if not args.no_review or args.hair_preview_dir:
        for stage in (1, 4, 7):
            current_stage[0] = stage
            apply_stage(result, stage, originals)
            if args.hair_preview_dir:
                module.render_relaxed_study(args.hair_preview_dir / f"PlayerCharacter3DV2Hair{stage}.png", result,
                    Vector((.33, 1.11, 1.79)), Vector((0., 0., 1.575)), 78.)
            if args.no_review:
                continue
            for name, position, target, lens in (
                ("front", (0., -3.5, 1.03), (0., 0., .9), 54.),
                ("side", (3.5, 0., 1.03), (0., 0., .9), 54.),
                *HEAD_VIEWS[:3],
            ):
                module.render_relaxed_study(args.review_dir / f"stage{stage}-{name}.png", result,
                    Vector(position), Vector(target), lens)
    if not args.no_portraits:
        # Only the head's meshes enter the transparent portrait, including the
        # movable hair strips. Clothes and the neck never enter the silhouette.
        heads = [part.obj for part in result.parts if part.bone == "head" or part.role == "hair"]
        for obj in bpy.context.scene.objects:
            if obj.type == "MESH" and obj not in heads:
                obj.hide_render = True
        camera = bpy.data.objects["CAM_PlayerPortrait"]
        camera.data.type = "ORTHO"
        camera.data.sensor_fit = "VERTICAL"
        orientation = camera.rotation_euler.to_quaternion()
        result.rig.animation_data.action = result.actions["Relaxed"].action
        for stage in range(1, 8):
            current_stage[0] = stage
            apply_stage(result, stage, originals)
            bpy.context.scene.frame_set(0)
            bpy.context.view_layer.update()
            graph = bpy.context.evaluated_depsgraph_get()
            points = []
            for obj in heads:
                mesh = obj.evaluated_get(graph)
                to_camera_axes = orientation.inverted().to_matrix().to_4x4() @ mesh.matrix_world
                points.extend(to_camera_axes @ vertex.co for vertex in mesh.data.vertices)
            lo = Vector(tuple(min(p[i] for p in points) for i in range(3)))
            hi = Vector(tuple(max(p[i] for p in points) for i in range(3)))
            camera.location = orientation @ ((lo + hi) * .5 + Vector((0, 0, 2)))
            # Inventory displays the central 192 x 192 square of the 192 x 256 render.
            camera.data.ortho_scale = max(hi.x - lo.x, hi.y - lo.y) * 1.12 * 256 / 192
            portrait = args.output_dir / f"Portrait{stage}.png"
            module.common.render_inventory_portrait(portrait, result)
            if stage == 1 and args.publish_base:
                module.DEFAULT_PORTRAIT.write_bytes(portrait.read_bytes())
    if args.mouth_review:
        surface = bpy.data.objects["GEO_FaceSurface"]
        layers = surface.data.uv_layers
        texture = bpy.data.materials["MAT_FaceAtlas"].node_tree.nodes["TEX_PlayerFaceAtlas"]
        for stage in range(1, 8):
            current_stage[0] = stage
            apply_stage(result, stage, originals)
            for name, kind, col, row, rows, opening in (
                ("closed", "Face", 0, 0, 4, 0.), ("open", "Dialogue", 2, 0, 8, .66),
                ("brush", "Face", 2, 2, 4, .12), ("teeth", "Face", 1, 3, 4, .42),
            ):
                path = (player_corruption.SOURCES[kind] if stage == 1 else
                        player_corruption.TEXTURE_DIR / f"{kind}{stage}.png")
                texture.image = bpy.data.images.load(str(path), check_existing=True)
                for src, dest in zip(layers["UVMap"].data, layers["UVNeutral"].data):
                    dest.uv = ((src.uv.x + col)/8, (src.uv.y + rows-row-1)/rows)
                keys = surface.data.shape_keys.key_blocks
                keys["Face.Jaw"].value = opening
                keys["Face.Reveal"].value = {"teeth": 1., "brush": .68}.get(name, 0.)
                if stage in (1, 4, 7) and name == "teeth":
                    for side in (-1, 1):
                        module.render_relaxed_study(args.review_dir / f"turn{stage}-{side}.png", result,
                            Vector((side*.21, -.737, 1.553)), Vector((0., -.090, 1.53)), 93.)
                module.render_relaxed_study(args.review_dir / f"mouth{stage}-{name}.png", result,
                    Vector((0., -.77, 1.553)), Vector((0., -.090, 1.53)), 93.)
    print("HERO CORRUPTION SOURCE REVIEW OK",
          {"form_studies": not args.no_review, "rear_studies": bool(args.hair_preview_dir),
           "portraits": not args.no_portraits}, flush=True)


if __name__ == "__main__":
    main()
