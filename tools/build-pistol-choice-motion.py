"""Bake a reversible free-arm reach on the production PistolRest skeleton.
Run via tools/run-blender.py with --expect Assets/Resources/CombatPistol/Choice.json.
The runtime aligns the last key with the live right temple.
"""

import importlib.util
import json
import math
import sys
from pathlib import Path

import bpy
from mathutils import Quaternion, Vector

ROOT = Path(__file__).resolve().parents[1]
sys.dont_write_bytecode = True
spec = importlib.util.spec_from_file_location(
    "pistol", ROOT / "tools/build-combat-pistol-3d-model.py"
)
pistol = importlib.util.module_from_spec(spec)
sys.modules["pistol"] = pistol
spec.loader.exec_module(pistol)


def unity(v):
    return dict(zip("xyz", (round(n, 6) for n in (-v.x, v.z, -v.y))))


def key(builder, centre, pitch, yaw, roll, pole):
    rig = builder.result.rig
    turn = (
        Quaternion((0, 0, 1), math.radians(-yaw))
        @ Quaternion((1, 0, 0), math.radians(-pitch))
        @ Quaternion((0, -1, 0), math.radians(roll))
    )
    forward = turn @ Vector((0, -1, 0))
    axis = turn @ Vector((0, 0, 1))
    rotation = pistol.hand_rotation(builder, "R", axis, axis.cross(forward))
    grip = Vector(centre)
    rest = rig.data.bones["hand.R"]
    offset = builder.hand_frame("R")[0] - rest.head_local
    wrist = grip - rotation @ rest.matrix_local.to_3x3().inverted() @ offset
    builder.solve_arm("R", wrist, rotation, pole)
    if (rig.pose.bones["hand.R"].head - wrist).length > 0.001:
        raise ValueError("Wrist left the authored grip")
    return {
        "grip": unity(grip),
        "elbow": unity(rig.pose.bones["forearm.R"].head),
        "forward": unity(forward),
        "up": unity(axis),
    }


def bake():
    bpy.ops.wm.open_mainfile(
        filepath=str(ROOT / "ArtSource/Combat/PistolActions.blend")
    )
    rig = bpy.data.objects["RIG_Player"]
    rig.animation_data.action = bpy.data.actions["PistolRest"]
    bpy.context.scene.frame_set(0)
    bpy.context.view_layer.update()
    rig.animation_data.action = None
    config = pistol.common.BuildConfig(
        None, None, None, None, None, None, None, 1.75, 20260919, "apose"
    )
    builder = pistol.combat.CombatBuilder(
        config, pistol.hero.DEFAULT_FACE_ATLAS, pistol.hero.DEFAULT_CLOTHING_ATLAS
    )
    builder.result = pistol.common.BuildResult(
        root=rig.parent, rig=rig, collections={}, materials={}, parts=[]
    )
    builder.points = builder.create_pose_points()
    reach = [
        key(builder, *args)
        for args in (
            ((-0.23, -0.22, 0.85), -73.74, 0, 0, (-0.3, -0.4, -1)),
            ((-0.29, -0.28, 0.99), -48, -19, 4, (-0.7, -0.2, -1)),
            ((-0.34, -0.33, 1.17), -15, -45, 8, (-0.9, -0.18, -1)),
            ((-0.355, -0.31, 1.33), 7, -74, 14, (-1.05, -0.22, -1)),
            ((-0.32, -0.24, 1.44), 15, -96, 16, (-1.12, -0.27, -1)),
            ((-0.268, -0.154, 1.491), 13, -106, 14, (-1.18, -0.32, -1)),
        )
    ]
    # A separate resting point for the downward look, outside the return arc.
    inspect = key(builder, (-0.215, -0.365, 1.31), -10, -55, 28, (-0.86, -0.14, -1))
    return {"keys": reach, "inspect": inspect}


frames = bake()
path = ROOT / "Assets/Resources/CombatPistol/Choice.json"
path.write_text(json.dumps(frames, ensure_ascii=False, indent=2) + "\n")
