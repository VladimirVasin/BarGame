"""Bake selected free motion references to the film's metric IK controls.

Use tools/run-blender.py with --expect Assets/Resources/NewYearSteps.bytes
and -- <folder with FBX sources from Unity Asset Library>. No demo meshes,
controllers, masks or third-party characters are used by the player.
"""

import math
import struct
import sys
from pathlib import Path

import bpy
from mathutils import Vector

# Kevin Iglesias, Human Dance Animations FREE (Unity 161313), then
# Awesome Dog Mocap, Sample Dances Pack (Unity 303054). NewYearStep order.
STEPS = [
    ("HumanF@Dance02", 2),
    ("HumanM@Dance05", 4),
    ("HumanM@Dance06", 4),
    ("General Dance 1", 64),
    ("General Dance 6", 64),
    ("HumanM@Dance01", 4),  # Twist
    ("HumanF@Dance03", 4),  # StarJump
    ("HumanM@Dance04", 4),  # SideSlide
    # Short, forward-facing phrases from longer travelling takes. The last
    # two columns are the downbeat (FBX frame) and source frames per beat.
    # Keep half a beat of follow-through for the handover to the next move.
    ("General Dance 2", 8.5, 606, 13.91),  # SidePush
    ("General Dance 3", 8.5, 511, 14.14),  # HighSteps
    ("General Dance 4", 8.5, 629, 14.0),  # BreakOut
    ("Casual Dance 2", 8.5, 389, 14.55),  # Windmill
    ("Casual Dance 3", 8.5, 60, 14.41),  # CrossStep
    ("Casual Dance 4", 8.5, 517, 18.6),  # Slouch
    ("Casual Dance 7", 8.5, 57, 17.8),  # ShoulderRoll
    ("Casual Dance 8", 8.5, 647, 13.68),  # LowRock
]
TARGET = Path(__file__).resolve().parents[1] / "Assets/Resources/NewYearSteps.bytes"
JOINTS = {
    "Hips": "hips",
    "Neck": "neck",
    "Arm": "upperArm",
    "ForeArm": "forearm",
    "Hand": "hand",
    "Foot": "foot",
    "Leg": "shin",
    "UpLeg": "thigh",
}


def sample(path, beats, first=None, stride=None):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=str(path))
    rig = next(o for o in bpy.data.objects if o.type == "ARMATURE")
    scene = bpy.context.scene
    start, end = rig.animation_data.action.frame_range
    if first is not None:
        assert start <= first < first + beats * stride <= end
        start, end = first, first + beats * stride
    human = "B-hips" in rig.pose.bones

    def joint(name, side=""):
        key = (
            "B-" + JOINTS[name] + ("." + side[:1] if side else "")
            if human
            else "Unity:" + side + name
        )
        x, y, z = rig.matrix_world @ rig.pose.bones[key].head
        return Vector((-x, z, -y)) * (0.01 if human else 1)

    # 12 control keys per step. Runtime interpolates linearly, then closes the
    # limbs on each actor's own skeleton with its own proportions and contacts.
    frames = []
    for i in range(round(beats * 12)):
        at = start + (end - start) * i / (beats * 12)
        scene.frame_set(int(at), subframe=at % 1)
        hip = joint("Hips")
        up = (joint("Neck") - hip).normalized()
        right = (joint("Arm", "Right") - joint("Arm", "Left")).normalized()
        frame = [hip, up, right]
        for side in ["Left", "Right"]:
            shoulder = joint("Arm", side)
            elbow = joint("ForeArm", side)
            wrist = joint("Hand", side)
            reach = (elbow - shoulder).length + (wrist - elbow).length
            frame += [
                (wrist - shoulder) / reach,
                (elbow - shoulder) / reach,
                joint("Foot", side),
                joint("Leg", side) - joint("UpLeg", side),
            ]
        frames.append(frame)

    # Centre the step on the actor's mark. Keep the displacement of planted feet.
    centre = sum((f[0] for f in frames), Vector()) / len(frames)
    floor = min(f[j].y for f in frames for j in (5, 9))
    high = max(f[0].y for f in frames)
    assert 0.7 < high < 1.4 and 0.02 < floor < 0.25
    data = bytearray(struct.pack("<i", len(frames)))
    for frame in frames:
        for j in (0, 5, 9):
            frame[j] -= Vector((centre.x, high if j == 0 else floor, centre.z))
        for point in frame:
            assert all(math.isfinite(n) and abs(n) < 2 for n in point)
            data += struct.pack("<hhh", *(round(n * 10000) for n in point))
    print(
        path.name,
        "travel",
        [round(max(abs(f[0][a]) for f in frames), 3) for a in range(3)],
    )
    return data


def main():
    args = sys.argv[sys.argv.index("--") + 1 :]
    folder = Path(args[0])
    data = b"NY02" + b"".join(
        sample(folder / (name + ".fbx"), *timing) for name, *timing in STEPS
    )
    if "--validate-only" in args:
        assert TARGET.read_bytes() == data
    else:
        TARGET.write_bytes(data)


main()
