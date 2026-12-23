"""Short-to-shoulder hair on nine weighted guides.

The weighted guides retain their bind matrices. Length keys
compensate the uniformly changed chain-rest translations used by PlayerHair;
the rendered target therefore changes once rather than stretching twice.
"""
from __future__ import annotations

import hashlib
import json
import math
from itertools import pairwise

SHORT_SHAPE = "HeroHairShort"
LONG_SHAPE = "HeroHairLong"
SHORT_SCALE = .55
LONG_SCALE = 1.8
SHORT_WEIGHTS = (100., 65., 25., 0., 0., 0., 0.)
LONG_WEIGHTS = (0., 0., 0., 20., 45., 70., 100.)
LOCK_SIDES, LOCK_RINGS = 5, 6
LOCK_VERTICES = LOCK_SIDES * LOCK_RINGS
GUIDE_VERTICES = 2 * LOCK_VERTICES


def fringe_paths(side, length):
    """Paired short and mature centrelines in mm. Keep both roots at the part."""
    from mathutils import Vector
    if side == "L":
        paths = (
            (((-36,-77,1711), (-7,-99,1720), (29,-109,1710), (53,-109,1691), (64,-102,1668), (74,-93,1635)),
             ((-36,-77,1711), (-6,-104,1721), (35,-117,1681), (59,-118,1635), (53,-119,1591), (48,-113,1558))),
            (((-30,-89,1706), (-5,-109,1708), (19,-124,1689), (40,-125,1669), (44,-122,1651), (39,-122,1636)),
             ((-30,-89,1706), (-4,-111,1709), (24,-124,1672), (19,-135,1634), (6,-136,1603), (12,-141,1582))),
        )
    else:
        paths = (
            (((-30,-70,1711), (-50,-89,1714), (-68,-92,1699), (-68,-102,1676), (-66,-108,1652), (-70,-97,1627)),
             ((-30,-70,1711), (-53,-97,1714), (-72,-104,1673), (-76,-108,1624), (-66,-108,1578), (-54,-103,1536))),
            (((-29,-80,1707), (-41,-101,1705), (-49,-111,1693), (-52,-119,1666), (-48,-120,1651), (-41,-120,1635)),
             ((-29,-80,1707), (-41,-106,1705), (-48,-117,1677), (-49,-123,1650), (-37,-129,1629), (-27,-128,1614))),
        )
    for short, long in paths:
        yield [Vector(a).lerp(Vector(b), length) for a, b in zip(short, long, strict=True)]


def validate_locks(obj, guides):
    if not guides or len(obj.data.vertices) != len(guides) * GUIDE_VERTICES:
        raise ValueError("Expected two closed locks per guide on " + obj.name)
    for vertex in obj.data.vertices:
        guide = guides[vertex.index // GUIDE_VERTICES]
        row = vertex.index % LOCK_VERTICES // LOCK_SIDES
        bones = {obj.vertex_groups[g.group].name for g in vertex.groups if g.weight > 0}
        if row == 0 and bones != {"head"}:
            raise ValueError("Unpinned lock root on " + guide)
        if row == LOCK_RINGS - 1 and guide + ".02" not in bones:
            raise ValueError("Unweighted lock tip on " + guide)
        if any(name != "head" and name.rsplit(".", 1)[0] != guide for name in bones):
            raise ValueError("Lock crosses guide weights on " + guide)


def smooth(a, b, value):
    t=min(1.,max(0.,(value-a)/(b-a)))
    return t*t*(3-2*t)


def desired(point, root, length_scale, chain):
    from mathutils import Vector
    out=Vector(point)
    if chain:
        # The scalp overlap above the first joint is pinned; free rings grow
        # toward the original uneven ends rather than pulling the root open.
        freedom=smooth(.002,.036,root.z-point.z)
        out.z+=(point.z-root.z)*(length_scale-1.)*freedom
        long=max(0.,(length_scale-1.)/(LONG_SCALE-1.))
        tip=smooth(.045,.12,root.z-point.z)
        out.x+=long*tip*.010*math.sin(point.x*85.+point.y*13.)
        out.y+=long*tip*.009*math.sin(point.x*61.-point.y*17.)
    else:
        # Keep the cap and part while the nape grows into the free locks.
        root_z=1.675
        freedom=smooth(.002,.040,root_z-point.z)
        front=point.y<-.055 and abs(point.x)<.072
        factor=.30 if front else .55
        out.z+=(point.z-root_z)*(length_scale-1.)*freedom*factor
    return out


def cropped(point, destination, guide, name, index):
    """Fit the first haircut to the scalp, preserving the part and pinned roots."""
    if guide:
        t = (index % LOCK_VERTICES // LOCK_SIDES) / (LOCK_RINGS - 1)
        # Keep the roots and shorten the moving tips above the ears and nape.
        lift = .018 if guide.startswith("HairBack") else .026
        destination.z += lift * t
        inset = .17 * smooth(0., .48, t) + .045 * t*t
        destination.x *= 1. - inset
        destination.y -= (destination.y + .018) * inset
    elif name == "GEO_HairNape":
        side = smooth(.03, .084, abs(point.x))
        trim = smooth(0., .100, 1.675-point.z)
        destination.z += (.006 + .016*side) * trim
        destination.x *= 1. - .035*trim
    elif name.startswith("GEO_HairTemple"):
        destination.z += .016 * smooth(0., .08, 1.675-point.z)
        destination.x *= .975
    elif name == "GEO_HairBack":
        destination.y -= .008 * smooth(1.635, 1.691, point.z)
    if not guide:
        destination.z -= .008 * smooth(1.688, 1.75, point.z)
    return destination


def author(result, scale=1.):
    from mathutils import Vector
    from player_detailed_model import HAIR_PATHS, forelocks
    rig=result.rig
    for part in result.parts:
        if getattr(part,"role",None)!="hair":continue
        obj=part.obj
        world,inverse=obj.matrix_world,obj.matrix_world.inverted()
        keys=obj.data.shape_keys
        basis=keys.key_blocks[0].data if keys else obj.data.vertices
        chain=obj.get("bp_hair_chain","")
        guides = [g for g in HAIR_PATHS if g.split(".")[0]==chain]
        if chain:
            validate_locks(obj, guides)
        if keys is None:obj.shape_key_add(name="Basis",from_mix=False)
        for name,length_scale in ((SHORT_SHAPE,SHORT_SCALE),(LONG_SHAPE,LONG_SCALE)):
            key=obj.data.shape_keys.key_blocks.get(name) or obj.shape_key_add(name=name,from_mix=False)
            if obj.name.startswith("GEO_HairCurtain."):
                side = obj.name[-1]
                points, _ = forelocks(side, 1 if side == "L" else -1, scale, float(name == LONG_SHAPE))
                for vertex, point in zip(key.data, points, strict=True):
                    vertex.co = inverse @ point
                key.value = 0.
                continue
            for i,vertex in enumerate(basis):
                point=(world@vertex.co)/scale
                guide = guides[i // GUIDE_VERTICES] if guides else ""
                root = Vector(HAIR_PATHS[guide][0]) if guide else Vector((0.,0.,1.675))
                destination=desired(point,root,length_scale,guide)
                if guide:
                    # Ends fan into separate, increasingly unkempt clumps.
                    u = (i % LOCK_VERTICES // LOCK_SIDES) / (LOCK_RINGS - 1)
                    flow = (1 if (i // LOCK_VERTICES) % 2 else -1) * u * u
                    destination.x += .005*flow*(length_scale-1.)
                    destination.y += .008*u*u*(length_scale-1.)
                if name == SHORT_SHAPE:
                    destination = cropped(point, destination, guide, obj.name, i)
                skin_shift=Vector((0.,0.,0.))
                if chain:
                    for assignment in obj.data.vertices[i].groups:
                        bone_name=obj.vertex_groups[assignment.group].name
                        if bone_name.rsplit(".",1)[0] == guide:
                            bone_point=(rig.matrix_world@rig.data.bones[bone_name].head_local)/scale
                            skin_shift+=(bone_point-root)*(length_scale-1.)*assignment.weight
                key.data[i].co=inverse@((destination-skin_shift)*scale)
            key.value=0.
            key.slider_min=0.;key.slider_max=1.
        obj["bp_corruption_hair_lengths"]="hero_hair_length_v1"


def validate_fringe(obj, weights):
    """Read the exported keys together, including the facial wasting field."""
    from mathutils import Vector
    keys = obj.data.shape_keys.key_blocks
    for strand in range(2):
        # All five vertices of the last ring are on the head bone.
        end = (strand+1)*LOCK_VERTICES
        tips = range(end-LOCK_SIDES, end)

        def centre(key, indices=tips):
            return sum((obj.matrix_world @ key.data[i].co for i in indices), Vector()) / LOCK_SIDES

        base = centre(keys[0])
        short, long, worn = (centre(keys[k])-base for k in (SHORT_SHAPE, LONG_SHAPE, "HeroCorruption"))
        stages = [base + (short*a + long*b + worn*c)*.01
                  for a, b, c in zip(SHORT_WEIGHTS, LONG_WEIGHTS, weights, strict=True)]
        if any(a.z <= b.z for a, b in pairwise(stages)):
            raise ValueError("Front lock stopped growing on " + obj.name)
        if strand and (stages[-1].y > -.12 or abs(stages[-1].x) > .035 or stages[-1].z > 1.62):
            raise ValueError("Inner lock must fall across the brow on " + obj.name)


def manifest(result):
    rows=[];digest=hashlib.sha256()
    for part in sorted(result.parts,key=lambda p:p.obj.name):
        obj=part.obj
        keys=obj.data.shape_keys
        if keys is None or keys.key_blocks.get(SHORT_SHAPE) is None:continue
        row = {"renderer": obj.name, "vertex_count": len(obj.data.vertices)}
        for name in (SHORT_SHAPE,LONG_SHAPE):
            for vertex in keys.key_blocks[name].data:
                digest.update(json.dumps([round(float(c),7) for c in vertex.co],separators=(",",":")).encode())
        rows.append(row)
    return {
        "contract": "hero_hair_length_v1", "short_shape": SHORT_SHAPE, "long_shape": LONG_SHAPE,
        "shortest_scale": SHORT_SCALE, "longest_scale": LONG_SCALE,
        "short_stage_weights": list(SHORT_WEIGHTS), "long_stage_weights": list(LONG_WEIGHTS),
        "rest_translation_compensated": True, "root_pins_and_original_bones": True,
        "surfaces": rows, "geometry_sha256": digest.hexdigest(),
    }


def apply_preview_pose(result, stage):
    """The source renderer uses exactly the runtime's changed link rest lengths."""
    from mathutils import Matrix
    length_scale=1.+(SHORT_SCALE-1.)*SHORT_WEIGHTS[stage-1]/100.+(LONG_SCALE-1.)*LONG_WEIGHTS[stage-1]/100.
    from player_detailed_model import HAIR_PATHS
    for chain in HAIR_PATHS:
        for point,suffix in enumerate((".00",".01",".02",".Tip")):
            bone=result.rig.pose.bones[chain+suffix]
            if point==0:
                bone.matrix_basis=Matrix.Identity(4)
                continue
            parent=bone.parent
            local=parent.bone.matrix_local.inverted()@bone.bone.matrix_local
            local.translation*=length_scale
            bone.matrix=parent.matrix@local
