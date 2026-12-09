"""Export the balcony's Hero V2 action bank and unbranded smoking props."""
from __future__ import annotations

import hashlib
import importlib.util
import math
from dataclasses import replace
from pathlib import Path
import sys

import bpy
from mathutils import Euler

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "tools"))
spec = importlib.util.spec_from_file_location("balcony_hero_v2", ROOT / "tools/build-player-3d-model-v2.py")
hero = importlib.util.module_from_spec(spec)
sys.modules[spec.name] = hero
spec.loader.exec_module(hero)
common = hero.common
from player_counter_seat_actions import load

OUT = ROOT / "Assets/Resources/Player"
FPS = 24


def capture_local(builder, action, time):
    rig = builder.result.rig
    rig.animation_data.action = action
    bpy.context.scene.frame_set(round(action.frame_end * time))
    bpy.context.view_layer.update()
    return {
        bone.name: common.BonePose(
            rotation_degrees=tuple(math.degrees(x) for x in bone.rotation_quaternion.to_euler("XYZ")),
            location_m=tuple(bone.location / builder.scale),
            scale=tuple(bone.scale),
        )
        for bone in rig.pose.bones
    }


def author_actions(builder):
    rig = builder.result.rig
    draw_source = builder.result.actions["SmokeLoop"].action
    settle_source = builder.result.actions["SmokeEnter"].action
    neutral = capture_local(builder, settle_source, 0.)
    rest = capture_local(builder, draw_source, 0.)
    rig.animation_data.action = None
    B = common.BonePose

    def change(pose, **bones):
        return builder.merge_pose(pose, {name.replace("_R", ".R").replace("_L", ".L"):
            B(rotation_degrees=rotation) for name, rotation in bones.items()})

    def mouth(pose, chest, head, lip_scale):
        pose = change(pose, chest=chest, head=head)
        pose["face.mouth"] = B(scale=lip_scale)
        return hero.player_smoking_actions.solve_contact(builder, pose, common)

    def approach(start, end, weight):
        pose = dict(start)
        for name in ("upper_arm.R", "forearm.R", "hand.R"):
            initial = Euler(tuple(map(math.radians, start[name].rotation_degrees))).to_quaternion()
            final = Euler(tuple(map(math.radians, end[name].rotation_degrees))).to_quaternion()
            rotation = tuple(map(math.degrees, initial.slerp(final, weight).to_euler()))
            pose[name] = replace(start[name], rotation_degrees=rotation)
        return pose

    seal = mouth(rest, (3.6, 0., -1.5), (2.5, 0., .1), (.78, .96, .78))
    deep = mouth(rest, (7.6, 0., -1.0), (1.0, 0., .4), (.69, .92, .73))
    release = mouth(rest, (5.1, 0., -1.2), (2.2, 0., .1), (.76, .96, .80))
    exhale_ready = change(rest, chest=(5., 0., -1.1), head=(-1.6, 0., 1.5))
    exhale_flow = change(rest, chest=(2.5, 0., -1.5), head=(-5.8, 0., 2.))
    exhale_flow["face.mouth"] = B(scale=(.76, 1.14, 1.01))
    exhale_finishes = change(rest, chest=(1.8, 0., -1.7), head=(-3.8, 0., 1.5))
    exhale_finishes["face.mouth"] = B(scale=(.86, 1.05, 1.))
    pocket = change(rest, upper_arm_L=(8., 8., -27.), forearm_L=(22., 20., -37.),
                    hand_L=(8., 0., -8.), head=(8., 0., -3.))
    show_pack = change(rest, upper_arm_L=(10., 8., -55.), forearm_L=(8., 28., -76.),
                       hand_L=(-3., 20., -12.), head=(12., 0., -3.))
    pick = change(show_pack, upper_arm_R=(10., -5., 55.), forearm_R=(12., -25., 55.),
                  hand_R=(9., -18., 10.))
    draw = change(show_pack, upper_arm_R=(10., -7., 47.), forearm_R=(4., -22., 51.),
                  hand_R=(8., -18., 13.))
    stow = builder.merge_pose(approach(draw, seal, .30),
        {name: pocket[name] for name in ("upper_arm.L", "forearm.L", "hand.L")})
    near_lips = builder.merge_pose(approach(draw, seal, .70),
        {name: pocket[name] for name in ("upper_arm.L", "forearm.L", "hand.L")})
    lighter_up = change(seal, upper_arm_L=(10., 10., -70.), forearm_L=(5., 38., -88.),
                        hand_L=(-5., 35., -10.))
    thumb = change(lighter_up, hand_L=(4., 31., -14.))
    retry = change(lighter_up, upper_arm_L=(8., 8., -63.), forearm_L=(5., 33., -74.),
                   hand_L=(-5., 23., -8.))
    light_breath = builder.merge_pose(deep, {name: thumb[name] for name in ("upper_arm.L", "forearm.L", "hand.L")})
    clips = {
        "BalconyLight": (14., False, ((0., neutral), (.12, pocket), (.245, show_pack), (.321, pick),
            (.349, pick), (.438, draw), (.493, stow), (.557, near_lips), (.625, seal), (.689, lighter_up),
            (.721, thumb), (.765, retry), (.802, lighter_up), (.831, thumb), (.87, light_breath),
            (.898, release), (.953, approach(release, rest, .55)), (1., rest))),
        "BalconySmokeRest": (6., True, ((0., rest), (.35, change(rest, chest=(3.6, 0., -1.6))),
            (.72, rest), (1., rest))),
        "BalconyDeepDraw": (5., False, ((0., rest), (.15, approach(rest, seal, .18)),
            (.33, approach(rest, seal, .62)), (.47, seal), (.57, deep), (.675, deep),
            (.73, release), (.86, approach(release, rest, .64)), (1., rest))),
        "BalconyExhale": (7 / 3, False, ((0., rest), (.16, exhale_ready), (.31, exhale_flow),
            (.62, exhale_finishes), (1., rest))),
    }
    for name, (seconds, loop, keys) in clips.items():
        builder._create_action(name, "smoking", seconds, loop, round(seconds * FPS), FPS, keys,
            interpolation="BEZIER", extra_keyed_bones=("SOCKET_Cigarette.R",))
    return clips


def validate_and_export(builder, clips):
    rig = builder.result.rig
    def sample(name, t):
        action = builder.result.actions[name].action
        rig.animation_data.action = action
        bpy.context.scene.frame_set(round(action.frame_end * t))
        bpy.context.view_layer.update()
        return {bone.name: bone.matrix_basis.copy() for bone in rig.pose.bones}

    rest = sample("SmokeLoop", 0.)
    for name, t in (("BalconyLight", 1.), ("BalconySmokeRest", 0.), ("BalconySmokeRest", 1.),
                    ("BalconyDeepDraw", 0.), ("BalconyDeepDraw", 1.),
                    ("BalconyExhale", 0.), ("BalconyExhale", 1.)):
        actual = sample(name, t)
        error = max(abs(actual[b][r][c] - rest[b][r][c]) for b in rest for r in range(4) for c in range(4))
        if error > .00005:
            raise RuntimeError(f"{name} does not join the production smoking pose: {error}")

    for name, markers in (("BalconyLight", (.625, .831, .87)), ("BalconyDeepDraw", (.47, .57, .675))):
        for marker in markers:
            sample(name, marker)
            mouth, socket = (rig.pose.bones[b] for b in ("SOCKET_Mouth", "SOCKET_Cigarette.R"))
            error = (rig.matrix_world.to_3x3() @ (mouth.head - socket.head)).length
            if error > .004:
                raise RuntimeError(f"{name} loses lip contact at {marker}: {error:.4f}m")

    for name, start, end in (("BalconyLight", .438, .625), ("BalconyDeepDraw", 0., .47)):
        last_position = last_rotation = None
        peak_speed = peak_turn = 0.
        frames = round(clips[name][0] * FPS)
        for frame in range(round(start * frames), round(end * frames) + 1):
            sample(name, frame / frames)
            socket = rig.pose.bones["SOCKET_Cigarette.R"]
            position = rig.matrix_world @ socket.head
            rotation = rig.pose.bones["hand.R"].matrix.to_quaternion()
            if last_position is not None:
                peak_speed = max(peak_speed, (position - last_position).length * FPS)
                angle = rotation.rotation_difference(last_rotation).angle
                peak_turn = max(peak_turn, math.degrees(min(angle, math.tau - angle)) * FPS)
            last_position, last_rotation = position, rotation
        print(f"{name} approach: {peak_speed:.2f}m/s, {peak_turn:.0f}deg/s")
        if peak_speed > .88 or peak_turn > 165.:
            raise RuntimeError(f"{name} exceeds the wrist speed limit on approach")

    # FBX's all-actions export enumerates Blender's data blocks, not the result map.
    rig.animation_data.action = None
    for action in list(bpy.data.actions):
        if action.name not in clips:
            bpy.data.actions.remove(action)
    bpy.context.scene.render.fps = FPS
    common.export_animation_fbx(OUT / "PlayerBalconySmokingActions.fbx", builder.result)


def box(name, location, dimensions, bevel):
    bpy.ops.mesh.primitive_cube_add(size=1., location=location)
    obj = bpy.context.object
    obj.name = name
    obj.dimensions = dimensions
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    rounded = obj.modifiers.new("Soft edges", "BEVEL")
    rounded.width = bevel
    rounded.segments = 2
    bpy.ops.object.modifier_apply(modifier=rounded.name)
    return obj


def cylinder(name, location, length, radius, turn, top_radius=None):
    bpy.ops.mesh.primitive_cone_add(vertices=10, radius1=radius,
        radius2=radius if top_radius is None else top_radius, depth=length,
        location=location, rotation=(0., turn, 0.))
    obj = bpy.context.object
    obj.name = name
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)
    return obj


def export_prop(name, parts, grip_height, height, extra_anchors=()):
    root = bpy.data.objects.new(name, None)
    bpy.context.collection.objects.link(root)
    anchors = (("SOCKET_Grip", (0., 0., grip_height)), ("SOCKET_Top", (0., 0., height)),
               ("SOCKET_Front", (0., -.025, grip_height))) + extra_anchors
    for anchor_name, location in anchors:
        anchor = bpy.data.objects.new(anchor_name, None)
        if anchor.name != anchor_name:
            raise RuntimeError(f"{name} cannot export its {anchor_name} anchor")
        anchor.location = location
        bpy.context.collection.objects.link(anchor)
        parts += (anchor,)
    for part in parts:
        part.parent = root
    bpy.ops.object.select_all(action="DESELECT")
    root.select_set(True)
    for part in parts:
        part.select_set(True)
    bpy.context.view_layer.objects.active = root
    bpy.ops.export_scene.fbx(filepath=str(OUT / f"{name}.fbx"), use_selection=True,
        object_types={"EMPTY", "MESH"}, axis_forward="-Z", axis_up="Y",
        bake_anim=False, add_leaf_bones=False)


def author_props():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    export_prop("BalconyCigarettePack", (
        box("PackBody", (0., -.0092, .037), (.051, .0026, .074), .001),
        box("PackBack", (0., .0092, .037), (.051, .0026, .074), .001),
        box("PackBottom", (0., 0., .0012), (.048, .019, .0024), .0006),
        box("PackLeft", (-.0242, 0., .037), (.0026, .018, .074), .0008),
        box("PackRight", (.0242, 0., .037), (.0026, .018, .074), .0008),
        box("PackCollar", (0., .007, .076), (.047, .005, .015), .0008),
        box("PackFoil", (-.0104, 0., .072), (.023, .016, .0018), .0004),
    ), .035, .082, (("SOCKET_Filter", (.008, -.001, .093)),))
    bpy.ops.wm.read_factory_settings(use_empty=True)
    export_prop("BalconyLighter", (
        box("LighterBody", (0., 0., .027), (.022, .012, .054), .0017),
        box("LighterCap", (0., 0., .057), (.019, .011, .009), .0009),
        cylinder("LighterWheel", (.006, 0., .062), .005, .0038, math.pi / 2),
        cylinder("LighterFlame", (-.003, 0., .073), .018, .0044, 0., top_radius=.0005),
        cylinder("LighterSpark", (-.003, 0., .068), .007, .0019, 0., top_radius=.0004),
    ), .026, .064)


if __name__ == "__main__":
    config = common.BuildConfig(None, None, None, None, None, None, None, 1.75, 17301, "apose")
    _, builder = load(hero, config)
    validate_and_export(builder, author_actions(builder))
    author_props()
    for name in ("PlayerBalconySmokingActions", "BalconyCigarettePack", "BalconyLighter"):
        path = OUT / f"{name}.fbx.meta"
        if not path.exists():
            guid = hashlib.sha256(path.relative_to(ROOT).as_posix().encode()).hexdigest()[:32]
            path.write_text(f"fileFormatVersion: 2\nguid: {guid}\n", encoding="utf-8")
    print("BALCONY SMOKING ACTIONS OK")
