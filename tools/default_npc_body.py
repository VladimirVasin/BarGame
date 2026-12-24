"""Neutral default male anatomy and bounded, shared garment morphs.

The anatomy donor isolates the original rest geometry from the playable hero.
Heads, hair, hands, contacts and the NPC action bank remain NPC-owned.
"""
from __future__ import annotations

import hashlib
import math

import bpy
import character_tailoring as cuts
from mathutils import Vector


CONTRACT = "hero_derived_male_v1"
SHAPE_NAMES = ("BodyShape.Slim", "BodyShape.Chubby")
SOURCE_PARTS = (
    "GEO_Torso", "GEO_Pelvis",
    *(f"GEO_{part}.{side}" for side in ("L", "R")
      for part in ("Shoulder", "UpperArm", "Forearm", "Thigh", "Shin", "Foot")),
)


def _smooth(value):
    t = max(0., min(1., value))
    return t * t * (3. - 2. * t)


def copy_hero_anatomy(builder, source_path, root):
    """Append only source objects needed by the anatomy, then dispose of them."""
    if not source_path.is_file():
        raise RuntimeError("Missing default male anatomy donor: " + str(source_path))
    before = {obj.as_pointer() for obj in bpy.data.objects}
    disposable = (bpy.data.meshes, bpy.data.armatures, bpy.data.materials,
                  bpy.data.images, bpy.data.actions, bpy.data.collections)
    previous_data = [{item.as_pointer() for item in collection} for collection in disposable]
    with bpy.data.libraries.load(str(source_path), link=False) as (available, loaded):
        missing = set(SOURCE_PARTS) - set(available.objects)
        if missing:
            raise RuntimeError("Hero source lacks bare anatomy: " + str(sorted(missing)))
        loaded.objects = list(SOURCE_PARTS)
    source_records = []
    combined = {}
    try:
        for name, source in zip(SOURCE_PARTS, loaded.objects):
            source_rig = source.find_armature()
            if source_rig is None:
                raise RuntimeError("Hero anatomy has no rest rig: " + name)
            transforms = {}
            for group in source.vertex_groups:
                if group.name not in builder.result.rig.data.bones:
                    raise RuntimeError("Hero body uses a non-NPC bone: " + group.name)
                transforms[group.name] = (builder.result.rig.data.bones[group.name].matrix_local
                                          @ source_rig.data.bones[group.name].matrix_local.inverted())
            vertices = []
            assignments = []
            for vertex in source.data.vertices:
                weights = {source.vertex_groups[g.group].name: g.weight
                           for g in vertex.groups if g.weight > 1e-7}
                total = sum(weights.values())
                if total <= 0:
                    raise RuntimeError("Unweighted hero anatomy: " + name)
                weights = {bone: weight / total for bone, weight in weights.items()}
                # Both authoring systems store rest points as mesh vertex +
                # named-part origin (see character_joint_surfaces._point).
                # A saved preview/pose must not enter the anatomy bind frame;
                # appended, unlinked objects also have stale world matrices.
                point = vertex.co + source.location
                vertices.append(sum(((transforms[bone] @ point) * weight
                                     for bone, weight in weights.items()), Vector()))
                assignments.append(weights)
            # Loaded objects use the same global names as the source. Rename
            # them before creating the destination, so wardrobe paths stay exact.
            source.name = "SOURCE_" + name
            if name.startswith(("GEO_Shoulder.", "GEO_UpperArm.", "GEO_Forearm.")):
                target, bone = "GEO_Arm." + name[-1], "upper_arm." + name[-1]
            elif name.startswith(("GEO_Pelvis", "GEO_Thigh.")):
                target, bone = "GEO_LegsUpper", "pelvis"
            elif name.startswith("GEO_Shin."):
                target, bone = "GEO_LegsLower." + name[-1], "shin." + name[-1]
            elif name.startswith("GEO_Foot."):
                target, bone = "GEO_FootShoe." + name[-1], "foot." + name[-1]
            else:
                target, bone = name, "chest"
            bundle = combined.setdefault(target, {"vertices": [], "faces": [], "weights": [], "bone": bone})
            offset = len(bundle["vertices"])
            bundle["vertices"].extend(vertices)
            bundle["faces"].extend(tuple(index + offset for index in p.vertices) for p in source.data.polygons)
            bundle["weights"].extend(assignments)
            source_records.append({"renderer": name, "vertices": len(vertices),
                                   "target_renderer": target,
                                   "triangles": sum(len(p.vertices) - 2 for p in source.data.polygons)})
        for name, bundle in combined.items():
            obj = builder.add(name, (bundle["vertices"], bundle["faces"]), bundle["bone"], "skin", "body")
            builder.weights(obj, bundle["weights"])
    finally:
        # Remove appended dependency objects too (armature, source parents).
        # Destination objects are recognized by result ownership, never names.
        keep = {p.obj.as_pointer() for p in builder.result.parts}
        keep.update((builder.result.root.as_pointer(), builder.result.rig.as_pointer()))
        for obj in list(bpy.data.objects):
            if obj.as_pointer() not in before and obj.as_pointer() not in keep:
                bpy.data.objects.remove(obj, do_unlink=True)
        for collection, previous in zip(disposable, previous_data):
            for item in list(collection):
                if item.as_pointer() not in previous and (item.users == 0 or
                        (item.use_fake_user and item.users == 1)):
                    collection.remove(item)
    return {"source_path": source_path.relative_to(root).as_posix(),
            "source_sha256": hashlib.sha256(source_path.read_bytes()).hexdigest(),
            "source_renderers": source_records,
            "rest_frame_remap": True, "npc_identity_preserved": True}


def _limb_axis(point, bone):
    direction = bone.tail_local - bone.head_local
    fraction = max(0., min(1., (point - bone.head_local).dot(direction) / direction.length_squared))
    return bone.head_local + direction * fraction, fraction


def tailor_clothes(builder):
    """Shape outer layers and their fasteners in the same rest-space field.

    StationWorker always wears trousers and a shirt. The visible silhouette
    comes from their cut even when the body underneath is completely culled.
    """
    bell, fade = cuts.bell, cuts.fade
    for part in builder.result.parts:
        obj = part.obj
        name = obj.name
        if not name.startswith("CLO_"):
            continue
        sleeve = "Sleeve." in name
        upper = name.startswith(("CLO_Shirt", "CLO_Outer", "CLO_Ferryman", "CLO_Transit", "CLO_Apron"))
        leg = name.startswith("CLO_Trousers")
        if not (upper or sleeve or leg):
            continue
        for vertex in obj.data.vertices:
            p = vertex.co + obj.location
            u, y, z = abs(p.x), p.y, p.z
            if sleeve:
                # Round off the deltoid into the hanging sleeve. Leave the
                # elbow and wrist rings in their original contact frames.
                bone = builder.result.rig.data.bones["upper_arm." + name[-1]]
                axis, t = _limb_axis(p, bone)
                p += (p - axis) * (.075 * bell(t, .28, .18) - .055 * bell(t, .70, .15))
                p.z -= .009 * bell(t, .12, .16) * fade((u - .17) / .08)
            elif leg:
                # The kneecap pushes the crease forward. Shape the calf behind
                # the shin and round the seat without moving its bottom edge.
                front = fade(-y / .045)
                p.y -= front * (.006 * bell(z, .486, .044) + .010 * bell(z, .684, .119))
                p.y += fade(y / .05) * (.007 * bell(z, .355, .055)
                                         + .013 * bell(z, .87, .073) * bell(u, .09, .078))
                p.x += math.copysign(.006, p.x) * fade((u - .105) / .055) * bell(z, .728, .114)
            else:
                # Narrow the waist, bridge the sternum and turn the shoulder
                # down outboard of the clavicle. Pin the neck and coat tails.
                rib = bell(z, 1.306, .085)
                p.x *= 1. - .060 * bell(z, 1.107, .118) + .012 * rib
                p.z += (.016 - .038 * fade((u - .09) / .116)) * bell(z, 1.397, .052)
                p.y -= fade(-y / .070) * (.007 + .007 * bell(u, .075, .054)) * rib
                p.y += fade(y / .066) * .008 * bell(u, .085, .07) * rib
            vertex.co = p - obj.location
        obj.data.update()


def shaped_point(point, kind, rig, weights):
    """One continuous field for skin, sewn layers and attached surface details."""
    p = Vector(point)
    chubby = kind == SHAPE_NAMES[1]
    # Preserve head, hand, sole and the exact wrist/ankle contact frames.
    if p.z > 1.47 or p.z < .12:
        return p
    limb = {name: weight for name, weight in weights.items()
            if name.startswith(("upper_arm.", "forearm.", "thigh.", "shin."))}
    limb_weight = sum(limb.values())
    if limb_weight > .01:
        delta = Vector()
        for name, weight in limb.items():
            axis, fraction = _limb_axis(p, rig.data.bones[name])
            # Keep the sleeve and wrist tailored as the trunk and thighs fill out.
            maximum = .065 if name.startswith(("upper_arm.", "forearm.")) else .10
            amount = maximum if chubby else -.10
            if name.startswith(("upper_arm.", "thigh.")):
                amount *= .65 + .65 * cuts.bell(fraction, .43, .32)
            if name.startswith("forearm."):
                amount *= 1. - _smooth((fraction - .65) / .35)
            if name.startswith("shin."):
                amount *= _smooth((p.z - .12) / .18)
            delta += (p - axis) * amount * weight
        p += delta
    # The central field varies through the trunk and hips. All concentric
    # garment layers move together, retaining their authored clearance.
    trunk = _smooth((p.z - .76) / .15) * (1. - _smooth((p.z - 1.30) / .14))
    lateral = 1. - _smooth((abs(p.x) - .17) / .14)
    torso_weight = max(0., 1. - limb_weight) * trunk * lateral
    if torso_weight > 0:
        belly = math.exp(-((p.z - 1.055) / .145) ** 2)
        front = _smooth((.012 - p.y) / .045)
        amount = .12 if chubby else -.10
        amount += (.045 if chubby else -.024) * math.exp(-((p.z-.937)/.088)**2)
        p.x += p.x * amount * torso_weight
        chest = cuts.bell(p.z, 1.278, .086)
        seat = cuts.bell(p.z, .915, .090)
        p.y += ((-.054 if chubby else .018) * front * belly
                + (-.014 if chubby else .008) * front * chest
                + (.013 if chubby else -.006) * (1. - front) * seat
                + (.012 if chubby else -.008) * (1. - front)) * torso_weight
    return p


def author_shapes(builder, source, height_scale):
    renderers = []
    rig = builder.result.rig
    for part in builder.result.parts:
        obj = part.obj
        # Head/hair and grip fingers stay identity/contact owned. Accessories
        # still carry zero keys where the shape field intentionally pins them.
        if part.role != "body" and not obj.name.startswith("CLO_"):
            continue
        if obj.name.startswith(("GEO_Head", "GEO_Neck")):
            continue
        if obj.data.shape_keys is None:
            obj.shape_key_add(name="Basis")
        for shape_name in SHAPE_NAMES:
            key = obj.shape_key_add(name=shape_name)
            for vertex, output in zip(obj.data.vertices, key.data):
                weights = {obj.vertex_groups[g.group].name: g.weight for g in vertex.groups}
                output.co = shaped_point(vertex.co + obj.location, shape_name, rig, weights) - obj.location
            key.value = 0.
        cuts.frame_shape(obj)
        renderers.append(obj.name)
    # Stature excludes hair/headwear. The old importer scale stays unchanged;
    # runtime uses this measured reference rather than the old nominal height.
    crown = max(v.co.z + p.obj.location.z for p in builder.result.parts
                if p.obj.name in ("GEO_Head", "GEO_FaceSurface") for v in p.obj.data.vertices)
    sole = min(v.co.z + p.obj.location.z for p in builder.result.parts
               if p.obj.name.startswith("GEO_FootShoe.") for v in p.obj.data.vertices)
    return {"contract": CONTRACT, "shape_names": list(SHAPE_NAMES), "renderers": renderers,
            "base_height_m": round((crown - sole) * height_scale, 7),
            "height_range_cm": [160, 185], "neutral_build": .5, **source}


def validate(builder, data):
    parts = {part.obj.name: part.obj for part in builder.result.parts}
    extrema = {}
    signatures = []
    for shape in SHAPE_NAMES:
        points = []
        moved = 0
        for name in data["renderers"]:
            obj = parts[name]
            key = obj.data.shape_keys.key_blocks.get(shape)
            if key is None or len(key.data) != len(obj.data.vertices):
                raise RuntimeError("Missing body morph: " + name + ":" + shape)
            for vertex, output in zip(obj.data.vertices, key.data):
                point = output.co + obj.location
                if not all(math.isfinite(c) for c in point):
                    raise RuntimeError("Nonfinite body morph: " + name)
                moved += (output.co - vertex.co).length > 1e-6
                points.append(point)
            signatures.append((name, shape, [[round(c, 7) for c in v.co] for v in key.data]))
        if moved < 100:
            raise RuntimeError("Body build does not change the anatomy and garments: " + shape)
        torso = parts["GEO_Torso"]
        belly = [v.co + torso.location for v in torso.data.shape_keys.key_blocks[shape].data
                 if .98 < v.co.z + torso.location.z < 1.17]
        extrema[shape] = {"minimum_front_y_m": round(min(p.y for p in belly), 7),
                          "waist_width_m": round(max(p.x for p in belly) - min(p.x for p in belly), 7),
                          "changed_vertices": moved}
    slim, fuller = (extrema[name] for name in SHAPE_NAMES)
    belly_change = slim["minimum_front_y_m"] - fuller["minimum_front_y_m"]
    if not .05 <= belly_change <= .068 or fuller["waist_width_m"] - slim["waist_width_m"] > .08:
        raise RuntimeError(f"Fuller build must keep a moderate waist and belly: {extrema}")
    import json
    return {"extremes": extrema,
            "signature": hashlib.sha256(json.dumps(signatures, separators=(",", ":")).encode()).hexdigest(),
            "source_geometry_reused": True, "shared_skin_garment_field": True,
            "head_hair_hand_contact_preserved": True}
