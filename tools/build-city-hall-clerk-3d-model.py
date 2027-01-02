"""Fixed outfit and two baked idle targets for the municipal reception desk."""
import argparse
import hashlib
import importlib.util
import json
import math
import sys
from pathlib import Path

import bpy
from mathutils import Matrix, Vector

sys.dont_write_bytecode = True
TOOLS = Path(__file__).resolve().parent
spec = importlib.util.spec_from_file_location("woman", TOOLS / "build-default-npc-woman-3d-model.py")
woman = importlib.util.module_from_spec(spec)
sys.modules[spec.name] = woman
spec.loader.exec_module(woman)
base = woman.base
HEIGHT = 1.68
MODEL = "CityHallClerk"


def sculpt_portrait(face):
    """Fit the clerk's smile and lids in bind millimetres before posing the head."""
    portrait = face.shape_key_add(name="Clerk", from_mix=True)
    keys = face.data.shape_keys.key_blocks
    for key in keys:
        key.value = 0
    portrait.value = 1
    blink = keys["Face.Blink"]
    bell = woman.default_woman_face.loops._bell

    # Hold the corners together over the full thickness of the closed lips.
    # For each oral ring: height at centre, projection, height at the corner.
    lips = {1524:(1528,114,1531),1531:(1535,118,1543),
            1536:(1540,119,1544),1537:(1540.4,118.4,1544.2),
            1537.5:(1540.8,118,1544.4),1537.9:(1541.2,118.5,1544.6),
            1539:(1541.5,119.5,1544.8),1544:(1546,118,1545.4),
            1549:(1552,116,1551)}
    rows = []
    for z in woman.default_woman_face.loops.LEVELS:
        width = 29 if 1590 <= z <= 1640 else 15 if 1524 <= z <= 1573 else 7
        rows.extend([z]*width)
    # Remaining points are the skull seam, pupils and iris glints.
    assert len(portrait.data) == len(rows) + 2*len(woman.default_woman_face.SECTIONS) + 24
    for i,v in enumerate(portrait.data):
        x,y,h = (v.co + face.location)*1000
        a, side = abs(x), math.copysign(1,x)
        row = rows[i] if i < len(rows) else None
        if row == 1509 and a < 40:
            y = -112 + .015*a*a
        if row in lips:
            middle, depth, corner = lips[row]
            t = min(1.,a/28)
            influence = 1-woman.smoothstep((a-28)/29)
            smile = middle + (corner-middle)*t*t + (1.75+side*.95)*t*t
            if row == 1544:
                smile += 1.9*bell(a,7,5)
            h += (smile-h)*influence
            # A soft cheek plane continues past the mouth into the jaw.
            cheek = -111 + .0092*a*a + .115*(1543-h)
            y += (cheek-(depth-110)*(1-t*t)-y)*influence
        if 1500 < h < 1595 and y < -52:
            jaw = bell(h,1530,34)*woman.smoothstep((a-8)/42)
            x *= 1-.081*jaw*woman.smoothstep((-y-52)/22)
            y -= 2*bell(a,39,21)*bell(h,1567,16)
            # Round the tip and narrow the bridge.
            y += 3.8*bell(a,0,12)*bell(h,1574,15)
            h -= 2.6*bell(a,0,18)*bell(h,1575,13)
            if row == 1555:
                y += 3.0*bell(a,0,17)
        if row in (1629,1635,1640) and a < 60:
            t = max(0.,min(1.,(a-11)/42))
            arch = 1627 + 3.6*math.sin(math.pi*t**1.28) - 3.5*t + side*.74
            h = 1639 if row == 1640 else arch + (row-1632)*(.75-.68*t**2)
            y -= 1.5*bell(a,33,21)
        if (row in (1602,1607,1612,1617,1620) or row is None) and 11 < a < 56 and y < -85:
            # The lash, iris and glint share a single closure line.
            span = (a-31)/17
            h = 1607 + (h-1607)*1.02
            y = -113.6 + .31*(a-31) + .021*(a-31)**2 + .031*(h-1607)**2
            if row == 1602:
                y -= .6
            if row != 1602:
                closed = 1605.7 + 1.65*span + (2.4 if row == 1620 else 0)
                blink.data[i].co = face.data.vertices[i].co + Vector((0,0,closed-h))*.001
        v.co = Vector((x,y,h))*.001-face.location

    # Relax only the cheek and chin. Pin the lip outline, eyelids and seam.
    neighbours = [[] for _ in portrait.data]
    for edge in face.data.edges:
        a,b = edge.vertices
        neighbours[a].append(b)
        neighbours[b].append(a)
    for _ in range(4):
        points = [v.co.copy() for v in portrait.data]
        for i,row in enumerate(rows):
            x,y,h = (points[i]+face.location)*1000
            if not (1503 < h < 1594 and y < -76) or (abs(x)<29 and row in lips):
                continue
            weight = woman.smoothstep((abs(x)-15)/17) if h>1550 else .85
            local = [points[j] for j in neighbours[i]]
            centroid = sum(local,Vector())/len(local)
            portrait.data[i].co.y = points[i].y + .24*weight*(centroid.y-points[i].y)
    # Balance unevenly spaced edge loops around the cheeks and chin.
    for i,row in enumerate(rows):
        x,y,h = (portrait.data[i].co+face.location)*1000
        a = abs(x)
        if not 1500<h<1600 or y>-65:
            continue
        cheek = -111 + .0086*a*a - 8*bell(a,43,20)*bell(h,1576,22)
        cheek += .0034*max(0,1557-h)**2 + .002*max(0,a-43)**2
        strength = woman.smoothstep((a-24)/16)*woman.smoothstep((1600-h)/15)
        strength *= woman.smoothstep((-y-65)/22)*woman.smoothstep((h-1504)/24)
        y += (cheek-y)*strength
        if row in (1486,1509,1524):
            chin = -112 + .010*a*a + .018*max(0,1518-h)**2
            y += (chin-y)*.70*woman.smoothstep((38-a)/20)
        portrait.data[i].co = Vector((x,y,h))*.001-face.location


def hair_strands(builder):
    """Overlapping tapered sections of the fringe, and two longer temple curls."""
    verts, faces = [], []
    def strand(path):
        for r,(angle,z,width,d) in enumerate(path):
            rx,ry,cy = builder.scalp_at(z)
            for j in range(5):
                f = j/2-1
                a = angle+width*f
                depth = d-.002*f*f
                verts.append(((rx+depth)*math.sin(a), cy-(ry+depth)*math.cos(a), z+.002*f*f))
                if r and j:
                    n = len(verts)-1
                    faces.append((n-1,n,n-5,n-6))
    for i in (-3,-2,-1,0,1,2,3):
        a = i*.26
        edge = 1.640 - .018*a*a + .004*math.sin(3.9*i+1)
        strand(((a*.58+.09,1.710,.095,.006), (a*.78+.03,1.686,.16,.020),
                (a*.96-.025,1.663,.148,.029), (a-.058,edge+.009,.092,.021),
                (a-.051,edge,.008,.015)))
    for sign in (-1,1):
        strand(((sign*.86,1.677,.09,.009),(sign*.99,1.649,.14,.018),
                (sign*1.06,1.612,.11,.017),(sign*1.09,1.579,.060,.018),
                (sign*1.03,1.552,.026,.025),(sign*1.08,1.533+.008*sign,.001,.032)))
    builder.add("Fringe", (verts,faces), "head", "hair", "hair")
    part = builder.parts["Fringe"]
    for poly in part.obj.data.polygons:
        poly.use_smooth = True
    woman.surfaces.assign_chart(part, "boundHair")


def outfit(builder):
    # Bind the turned edge to the neck, with the wider bottom buried in the knit.
    builder.shell("Roll", ((1.425,.078,.067,-.008),(1.436,.073,.063,-.009),
                          (1.459,.061,.055,-.011),(1.463,.064,.056,-.011),
                          (1.482,.060,.052,-.011),(1.486,.055,.047,-.011)),
                  "neck", "shirt", sides=16)
    wrist = Vector(base.BONE_BY_NAME["hand.L"].head)
    up = (Vector(base.BONE_BY_NAME["forearm.L"].head) - wrist).normalized()
    outward = up.to_track_quat("Z", "Y") @ Vector((1, 0, 0))
    if outward.z < 0:
        outward.negate()
    centre = wrist + up*.023
    builder.add("Band", base.make_frustum_between(centre-up*.011, centre+up*.011,
                .037, .038, 16, .76), "forearm.L", "shoe")
    across = outward.cross(up)
    for name, depth, radius in (("Case", .037, .021), ("Dial", .040, .018)):
        vertices, faces = base.make_vertical_shell(((-.003,radius,radius,0),
            (.001,radius,radius,0),(.002,radius-.001,radius-.001,0)), 16)
        def corner(x, radius=radius):
            return math.copysign(math.sqrt(abs(x)*radius), x)
        points = [centre + outward*(depth+z) + up*corner(x) + across*corner(y)*.86
                  for x,y,z in vertices]
        builder.add(name, (points, faces), "forearm.L", "shoe")

    # Sweep the fringe as a connected sheet. Break its lower edge at the
    # temples, and let the longer end turn down alongside the near ear.
    crown = builder.parts["HAIR_PonytailCrown"].obj
    fringe = crown.data.shape_keys.key_blocks["Hair.Fringe"]
    start = builder.fringe_start["ponytail"]
    for row in range(5):
        t = row / 4
        for col in range(17):
            u = (col-8)/8
            a = u*1.04 + .15*(1-t) - .10*math.sin(math.pi*t)
            edge = 1.643 - .026*u*u + .003*math.sin(col*1.6) + .006*u
            z = 1.707 + (edge-1.707)*t
            rx,ry,cy = builder.scalp_at(z)
            d = .012 + .013*math.sin(t*math.pi) + .003*math.cos(col*2.5)
            point = Vector(((rx+d)*math.sin(a), cy-(ry+d)*math.cos(a), z))
            fringe.data[start+row*17+col].co = point - crown.location

    hair_strands(builder)
    groups = {"Face": ["GEO_FaceSurface"], "Skin": ["GEO_Head","GEO_Neck","GEO_Scalp","GEO_Ear.L","GEO_Ear.R"],
              "Knit": ["Roll"], "Twill": [], "Leather": ["Band","Dial"], "Copper": ["Fringe"], "Rose": ["Case"]}
    groups["Skin"].extend(n for n in builder.parts if n.startswith("GEO_Hand"))
    for item in builder.items:
        group = {"shirt.everyday":"Knit", "trousers.everyday":"Twill",
                 "boots.everyday":"Leather", "hair.ponytail":"Copper"}.get(item["id"])
        if group:
            groups[group].extend(n for n in item["renderers"] if n != "CLO_CrewNeckRib")
    for group, names in groups.items():
        for name in names:
            part = builder.parts[name]
            finish = {"Band":"rubber","Case":"hardware","Dial":"hardware"}.get(name)
            if group == "Knit":
                finish = "rib"
            if finish:
                woman.surfaces.assign_chart(part, finish)
            obj = part.obj
            if obj.data.shape_keys:
                for key, weight in (("Identity.EyeAlmond",.48), ("Identity.EyeOval",.52),
                                    ("Identity.Lids",.66), ("Identity.Cant",.52),
                                    ("Identity.Full",.23), ("Identity.Chin",.41),
                                    ("Identity.Lips",.46), ("Identity.Volume",.24),
                                    ("Identity.Tip",.24), ("Identity.Cheeks",.38),
                                    ("Identity.Arch",.40), ("Hair.Fringe",1.)):
                    shape = obj.data.shape_keys.key_blocks.get(key)
                    if shape:
                        shape.value = weight
    sculpt_portrait(builder.parts["GEO_FaceSurface"].obj)
    return groups


def tailor(name, point):
    x,y,z = point
    if name.startswith("CLO_Sleeve"):
        # Bring the sleeve head over the shoulder seam.
        t = woman.smoothstep((z-1.24)/.10)
        z += .036*t
        x *= 1-.064*t
    if name == "CLO_LongSleeveTop":
        x *= 1 + .09*math.exp(-((z-1.37)/.07)**2)
    if name == "CLO_LongSleeveTop" and y < 0:
        # Flatten the front dart gradually, leaving the waist and armscye unchanged.
        y *= 1 - .265*math.exp(-((z-1.263)/.082)**2)
    if name == "CLO_Trousers_SlacksUpper":
        hip = math.exp(-((z-.9)/.114)**2)
        x *= 1 + .071*hip
        if y > .015:
            y += .026*hip*woman.smoothstep((y-.015)/.098)
    return Vector((x,y,z))


def reach_key(builder, rig, scale, floor, raised):
    # Place the index pad on the talk key in counter coordinates. Solve the
    # sleeve and wrist on the source skeleton before flattening the portrait.
    upper, fore, hand = [rig.pose.bones[name + ".L"] for name in ("upper_arm", "forearm", "hand")]
    wrist = hand.bone.head_local
    direction = (hand.bone.tail_local - wrist).normalized()
    palm = direction.to_track_quat("Z", "Y") @ Vector((0, -1, 0))
    aim = Vector((-.03, -1, -.32 if raised else -.41)).normalized()
    turn = direction.rotation_difference(aim)
    down = Vector((.81, 0, -1))
    down = (down - aim * down.dot(aim)).normalized()
    turn = (turn @ palm).rotation_difference(down) @ turn
    index = builder.parts["GEO_HandFinger0.L"].obj
    pad = min((turn @ (v.co + index.location - wrist) for v in index.data.vertices), key=lambda p: p.z)
    target = Vector((.246, -.366, 1.16) if raised else (.212, -.524, 1.1015))
    goal = target / scale + Vector((0, 0, floor)) - pad
    start = upper.head.copy()
    delta = goal - start
    axis = delta.normalized()
    a, b = upper.bone.length, fore.bone.length
    assert abs(a-b) < delta.length < a+b, (a,b,delta.length)
    along = (a*a - b*b + delta.length_squared)/(2*delta.length)
    pole = Vector((.58, .19, -1))
    bend = (pole - axis*pole.dot(axis)).normalized()
    elbow = start + axis*along + bend*math.sqrt(a*a - along*along)
    for bone, end in ((upper, elbow), (fore, goal), (hand, None)):
        rotation = turn if end is None else (bone.bone.tail_local - bone.bone.head_local).rotation_difference(end - bone.head)
        basis = rotation @ bone.bone.matrix_local.to_quaternion()
        bone.matrix = Matrix.Translation(bone.head.copy()) @ basis.to_matrix().to_4x4()
        bpy.context.view_layer.update()


def build():
    builder = woman.OrdinaryWomanBuilder()
    result = builder.build()
    groups = outfit(builder)
    parts = {n: builder.parts[n] for names in groups.values() for n in names}

    def sample(phase, reach=None):
        pose = woman.street_arm_pose(woman.resident.action_pose("Idle", phase), .028, 1.8)
        pose["head"] = base.BonePose(rotation_degrees=(1., -4., -3.))
        base.apply_pose(result.rig, pose)
        bpy.context.view_layer.update()
        if reach:
            reach_key(builder, result.rig, scale, floor, reach == "raise")
        deps = bpy.context.evaluated_depsgraph_get()
        return {n: [tailor(n,p) for p in base.evaluated_part_world_vertices(part,deps)]
                for n,part in parts.items()}

    rest, breath = sample(0.), sample(.25)
    face = parts["GEO_FaceSurface"].obj
    face.data.shape_keys.key_blocks["Face.Blink"].value = 1
    blink = sample(0.)[face.name]
    face.data.shape_keys.key_blocks["Face.Blink"].value = 0
    speech = {}
    for label in ("Open", "Round", "Wide", "Teeth"):
        key = face.data.shape_keys.key_blocks["Face." + label]
        key.value = 1
        speech[label] = sample(0.)[face.name]
        key.value = 0
    floor = min(p.z for points in rest.values() for p in points)
    scale = HEIGHT/(max(p.z for points in rest.values() for p in points)-floor)

    raised, send = sample(0., "raise"), sample(0., "press")

    def fit(p):
        return (p-Vector((0,0,floor)))*scale

    # The cap is 34 mm in radius, 80 mm above the inside counter.
    tip = min(map(fit, send["GEO_HandFinger0.L"]), key=lambda p: p.z)
    assert (tip - Vector((.216, -.52, 1.10))).length < .009, tip
    assert min(fit(p).z for name, points in send.items() if name.startswith("GEO_Hand")
               and name.endswith(".L") for p in points) >= 1.097
    bpy.ops.object.select_all(action="DESELECT")
    digest = hashlib.sha256()
    counts = {}
    for group, names in groups.items():
        vertices, faces, uv, smooth = [], [], [], []
        for name in names:
            mesh = parts[name].obj.data
            offset = len(vertices)
            vertices.extend(fit(p) for p in rest[name])
            for poly in mesh.polygons:
                faces.append(tuple(offset+i for i in poly.vertices))
                smooth.append(poly.use_smooth)
            uv.extend(tuple(loop.uv) for loop in mesh.uv_layers.active.data)
        if group == "Face":
            # First occurrence and material index must agree in the FBX.
            swatches = (1,2,3,3,4,5,6,3,3,4,0,1)
            ordered = sorted(mesh.polygons, key=lambda p: swatches[int(uv[p.loop_start][0]*12)])
            faces = [faces[p.index] for p in ordered]
            smooth = [smooth[p.index] for p in ordered]
            uv = [uv[i] for p in ordered for i in p.loop_indices]
        mesh = bpy.data.meshes.new(group)
        mesh.from_pydata(vertices, [], faces)
        mesh.update()
        for polygon, flag in zip(mesh.polygons, smooth, strict=True):
            polygon.use_smooth = flag
        if group == "Face":
            # Thin lip loops and large cheek planes share a soft normal transition.
            normals = [v.normal.copy() for v in mesh.vertices]
            sums = [Vector() for _ in normals]
            for edge in mesh.edges:
                a,b = edge.vertices
                sums[a] += normals[b]
                sums[b] += normals[a]
            mesh.normals_split_custom_set_from_vertices([
                n.lerp(total.normalized(), .58).normalized() for n,total in zip(normals,sums,strict=True)])
        layer = mesh.uv_layers.new()
        for loop, coord in zip(layer.data, uv, strict=True):
            loop.uv = coord
        if group == "Face":
            # Keep the continuous, smooth blinking surface, with explicit
            # material slots for the feature polygons of the shared sculpt.
            palette = ("Complexion", "Sclera", "Iris", "Lash", "Brow", "UpperLip", "LowerLip")
            for label in palette:
                mesh.materials.append(bpy.data.materials.new(label))
            for poly in mesh.polygons:
                poly.material_index = swatches[int(uv[poly.loop_start][0]*12)]
            assert {p.material_index for p in mesh.polygons} == set(range(len(palette)))
            digest.update(bytes(p.material_index for p in mesh.polygons))
        obj = bpy.data.objects.new(group, mesh)
        bpy.context.scene.collection.objects.link(obj)
        obj.select_set(True)
        counts[group] = base.triangulated_count(mesh)
        obj.shape_key_add(name="Basis")
        targets = {"Breathe":[fit(p) for n in names for p in breath[n]]}
        if group in ("Skin","Knit","Leather","Rose"):
            targets["Raise"] = [fit(p) for n in names for p in raised[n]]
            targets["Transmit"] = [fit(p) for n in names for p in send[n]]
        if group in ("Twill", "Leather"):
            # A pair of alternate lateral steps. Planted soles counter the moving root.
            for side,sign in (("Left",1),("Right",-1)):
                def step(p, sign=sign):
                    v=fit(p)
                    t=woman.smoothstep((.861-v.z)/.59)*woman.smoothstep(.5+sign*v.x/.09)
                    return v+Vector((sign*.133*t,0,0))
                targets["Step"+side]=[step(p) for n in names for p in rest[n]]
                targets["Lift"+side]=[v+Vector((0,0,.036*abs(step(p).x-v.x)/.133))
                                     for n in names for p in rest[n] for v in (fit(p),)]
        if group == "Face":
            targets["Blink"] = [fit(p) for p in blink]
            targets.update({label: [fit(p) for p in points] for label, points in speech.items()})
        for label, points in targets.items():
            key = obj.shape_key_add(name=label, from_mix=False)
            for vertex, point in zip(key.data, points, strict=True):
                vertex.co = point
        for sequence in (vertices, faces, uv, *targets.values()):
            digest.update(str([tuple(round(c,6) for c in v) for v in sequence]).encode())
    assert sum(counts.values()) <= 10000, counts
    for side in ("L","R"):
        assert abs(min(fit(p).z for p in rest["CLO_WalkingShoeSole."+side])) < .005
    points = [fit(p) for vertices in rest.values() for p in vertices]
    return {"triangles":counts, "mesh_sha256":digest.hexdigest(),
            "bounds_xyz_m":[[round(fn(p[i] for p in points),5) for i in (0,2,1)] for fn in (min,max)]}


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--model-dir", type=Path, default=TOOLS.parent/"Assets/Resources/City/Hall")
    parser.add_argument("--validate-only", action="store_true")
    args = parser.parse_args(sys.argv[sys.argv.index("--")+1:])
    path = args.model_dir / MODEL
    measure = build()
    assert measure == build()
    woman.cannery.publish_bytes(path.with_suffix(".json"), (json.dumps(measure, indent=2)+"\n").encode(), args.validate_only)
    if not args.validate_only:
        bpy.ops.export_scene.fbx(filepath=str(path.with_suffix(".fbx")), use_selection=True,
            object_types={"MESH"}, axis_forward="-Z", axis_up="Y", use_mesh_modifiers=False,
            add_leaf_bones=False, bake_anim=False, use_metadata=False)
    print("CITY HALL CLERK OK", measure)


if __name__ == "__main__":
    main()
