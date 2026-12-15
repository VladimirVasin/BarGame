"""Hero V2. Reach, part the curtain, step through, turn, kneel and return.
The motor owns the approach. Only the shared pelvis path translates the actor.
"""
import hashlib
import importlib.util
import json
import math
import sys
from pathlib import Path

import bpy
from mathutils import Quaternion, Vector

TOOLS = Path(__file__).resolve().parent
sys.path.insert(0, str(TOOLS))
spec = importlib.util.spec_from_file_location("confession_v2", TOOLS / "build-player-3d-model-v2.py")
hero = importlib.util.module_from_spec(spec)
sys.modules[spec.name] = hero
spec.loader.exec_module(hero)
common = hero.common
B = common.BonePose
OUT = TOOLS.parent / "Assets/Resources/Player/ChurchConfession"
FPS = common.ANIMATION_FPS


def smooth(a, b, t):
    p = min(1., max(0., (t - a) / (b - a)))
    return p * p * (3 - 2 * p)


def angles(q):
    return B(rotation_degrees=tuple(math.degrees(v) for v in q.to_euler()))


def arm(builder, side, center, direction):
    """Solve palm centre from the measured shoulder, with a low, outward elbow."""
    rig = builder.result.rig
    arm = "upper_arm." + side
    fore = "forearm." + side
    hand = "hand." + side
    sign = 1 if side == "L" else -1
    a, b = (rig.data.bones[key].length for key in (arm, fore))
    vec = Vector(direction).normalized()
    end = Vector(center) - .5 * rig.data.bones[hand].length * vec
    delta = end - rig.pose.bones[arm].head
    dist = delta.length
    if dist > a + b - .001:
        raise ValueError(f"{side} reach {dist} from {rig.pose.bones[arm].head} to {center}")
    d = delta.normalized()
    axis = Vector((.42 * sign, .67, -1.))
    across = (axis - d * d.dot(axis)).normalized()
    along = (a*a + dist*dist - b*b) / (2.*dist)
    elbow = d * along + across * math.sqrt(a*a-along*along)
    return {arm: B(armature_direction=tuple(elbow)), fore: B(armature_direction=tuple(delta-elbow)),
            hand: B(armature_direction=tuple(vec))}


class PrayerBuilder(hero.HeroV2Builder):
    def bake(self, pose):
        self._reset_pose()
        self._apply_pose(pose)
        return {bone.name: bone.rotation_quaternion.copy() for bone in self.result.rig.pose.bones}

    def sample(self, t, breath=0.):
        if t == 0.:
            return self.relaxed_pose()
        step = smooth(.26, .66, t)
        turn = smooth(.55, .75, t)
        kneel = smooth(.73, .96, t)
        reach = smooth(.02, .13, t) - smooth(.27, .36, t)
        spread = smooth(.13, .27, t)
        prayer = smooth(.68, .95, t)
        pose = self.merge_pose(self.relaxed_pose(), {
            "spine": B((7*kneel + 8*reach, 0, 0)),
            "chest": B((5*kneel + 3*reach, 0, 0)),
            "head": B((12*kneel + breath*1.4, 0, -6*reach)),
            "neck": B((-4*kneel + breath*.42, 0, 0))
        })
        for side, sign in (("L", 1), ("R", -1)):
            first = smooth(.26, .45, t)
            second = smooth(.45, .66, t)
            gait = sign * (first - second) * math.sin(math.pi * step)
            lift = max(0., math.sin(2 * math.pi * step) * sign)
            thigh = .52*gait + .22*lift + .285*kneel
            shin = -.52*gait + .32*lift + 1.626*kneel
            pose["thigh."+side] = B(armature_direction=(0, -math.sin(thigh), -math.cos(thigh)))
            pose["shin."+side] = B(armature_direction=(0, math.sin(shin), -math.cos(shin)))
            pose["foot."+side] = B(armature_direction=(0, -1., -.26 - .48*kneel - .16*lift))
        q = self.bake(pose)
        if reach > 0:
            # Grip the outside fold, gathering the fabric toward the left jamb.
            target = (-.16 + spread*.56, -.407 + .008, 1.245)
            fingers = arm(self, "L", target, (0., -.95, .12))
            touched = self.bake(self.merge_pose(pose, fingers))
            for name in fingers:
                q[name] = q[name].slerp(touched[name], reach)
        if prayer > 0:
            arms = {}
            for side, sign in (("L", 1), ("R", -1)):
                # Reaching forward in armature space before turning towards the screen.
                arms.update(arm(self, side, (.098*sign, -.438+.008, .835+.965-.488),
                                (-.22*sign, -.97, -.05)))
            contact = self.bake(self.merge_pose(pose, arms))
            for name in arms:
                q[name] = q[name].slerp(contact[name], prayer)
        if turn:
            basis = self.result.rig.data.bones["pelvis"].matrix_local.to_quaternion()
            q["pelvis"] = basis.inverted() @ Quaternion((0,0,1), -.5*math.pi*turn) @ basis
        start_blend = smooth(0, .065, t)
        return {name: angles(self.neutral[name].slerp(value, start_blend)) for name, value in q.items()}

    def build_actions(self):
        self.neutral = self.bake(self.relaxed_pose())
        count = 4 * FPS
        keys = [(i/count, self.sample(i/count)) for i in range(count+1)]
        self._create_action("ConfessionEnter", "church", 4, False, 48, 12, keys)
        self._create_action("ConfessionLoop", "church", 4, True, 48, 12,
                            [(i/8, self.sample(1., math.sin(math.pi*i/4))) for i in range(9)])
        self._create_action("ConfessionExit", "church", 4, False, 48, 12,
                            [(1-t, pose) for t, pose in reversed(keys)])


def main():
    manifest = OUT.with_suffix(".json")
    fbx = OUT.with_suffix(".fbx")
    config = common.BuildConfig(None, None, None, manifest, None, None, fbx, 1.75, 20261215, "apose")
    builder = PrayerBuilder(config, hero.DEFAULT_FACE_ATLAS, hero.DEFAULT_CLOTHING_ATLAS)
    result = builder.build()
    rig = result.rig

    def snapshot(name, factor):
        action = result.actions["Confession"+name].action
        rig.animation_data.action = action
        bpy.context.scene.frame_set(round(action.frame_end * factor))
        bpy.context.view_layer.update()
        return {b.name: b.matrix.copy() for b in rig.pose.bones}

    for a, b in [(("Enter",0),("Exit",1)), (("Enter",1),("Loop",0)), (("Exit",0),("Loop",1))]:
        left, right = snapshot(*a), snapshot(*b)
        if max(abs(left[k][r][c]-right[k][r][c]) for k in left for r in range(4) for c in range(4)) > .0001:
            raise ValueError(f"Endpoint mismatch {a}, {b}")
    snapshot("Loop",0)
    contacts = {}
    for side in ("L","R"):
        p = rig.pose.bones["pelvis"].head
        hand = rig.pose.bones["hand."+side]
        palm = (hand.head + hand.tail)*.5 - p
        knee = rig.pose.bones["shin."+side].head - p
        contacts[side] = {"palm_y": .488+palm.z, "palm_x": 4.94-palm.y, "palm_z": -6.78+palm.x,
                          "knee_y": .488+knee.z, "knee_x": 4.94-knee.y, "knee_z": -6.78+knee.x}
        if abs(.488+palm.z-.965) > .002 or abs(.488+knee.z-.154) > .003 or abs(palm.x+.438) > .002:
            raise ValueError(f"Dock mismatch: {contacts}")
    rig.animation_data.action = None
    builder._reset_pose()
    digest = hashlib.sha256()
    for name, record in result.actions.items():
        for curve in common.iter_action_fcurves(record.action):
            if not curve.data_path.startswith('pose.bones['):
                raise ValueError("Non-bone animation curve")
            digest.update(json.dumps([name, curve.data_path, curve.array_index,
                                     [[round(x, 6) for x in k.co] for k in curve.keyframe_points]]).encode())
    common.export_animation_fbx(fbx, result)
    manifest.write_text(json.dumps({"rig": "HeroV2", "clips": list(result.actions), "seconds": 4,
        "entry": [3.79,.875,-6.64], "action": [4.94,.488,-6.78], "exit": [3.79,.875,-6.64],
        "contacts": contacts, "signature": digest.hexdigest()}, indent=2)+"\n", encoding="utf8")


if __name__ == "__main__":
    main()
