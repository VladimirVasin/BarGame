#!/usr/bin/env python3
"""One stout elderly dock foreman, on the unchanged production NpcHumanV2 rig.

The shared resident builder owns anatomy, skinning, UVs and export. This file
owns his barrel coat, age/face, stool and nine grounded seated actions. No world
placement, speech text or gameplay is authored into the passive asset.
"""
from __future__ import annotations
import argparse
import hashlib
import importlib.util
import json
import math
import itertools
from pathlib import Path
import sys

import bpy
from mathutils import Matrix, Vector
from mathutils.bvhtree import BVHTree

ROOT=Path(__file__).resolve().parents[1]
spec=importlib.util.spec_from_file_location("port_foreman_resident",Path(__file__).with_name("build-village-residents-3d-model.py"))
resident=importlib.util.module_from_spec(spec)
sys.modules[spec.name]=resident
spec.loader.exec_module(resident)
base=resident.base
VERSION="2.0.0"
ACTIONS_VERSION="1.5.0"
FPS=24
CLIPS=(("SeatedIdle",4.0,True),("SeatedGrumble",4.0,True),
       ("CarrotBite1",4.0,False),("CarrotBite2",4.0,False),("CarrotBite3",4.0,False),
       ("CarrotDiscard",2.4,False),("CarrotTake",2.4,False),
       ("SeatedListen",4.0,True),("SeatedTalk",4.0,True))
SEAT_TOP=.50
PELVIS_HEIGHT=base.NPC_PELVIS_HEIGHT+SEAT_TOP-(.910-.132)
FOOT_X=.37
FOOT_Y=-.32
HAND_GRIP=Vector(base.BONE_BY_NAME["SOCKET_Grip.L"].head)
HAND_AXIS=(Vector(base.BONE_BY_NAME["hand.L"].tail)-Vector(base.BONE_BY_NAME["hand.L"].head)).normalized()
PALM_NORMAL=(Vector((0,-1,0))-HAND_AXIS*Vector((0,-1,0)).dot(HAND_AXIS)).normalized()
# The shared socket lies inside the neutral hand. Food is held on its volar
# surface, between the opposed thumb and curled fingers, never through its back.
CARROT_GRIP=HAND_GRIP+PALM_NORMAL*.055
CARROT_TIP=CARROT_GRIP+Vector((0,0,.205))
CARROT_TIPS=(.205,.140,.075)
BITE_MOUTH=Vector((0,-.146,1.533))
BITE_COMMIT=1.65
POCKET=Vector((.18,-.318,1.125))
BIN_TARGET=Vector((.80,.05,.18))
CHIN_PARTS=("GEO_FaceSurface",)
CHIN_SHAPES={"ChinDrop":(0,0,-.018),"ChinLift":(0,0,.010),
             "ChinLeft":(.012,0,0),"ChinRight":(-.012,0,0),
             "ChinForward":(0,-.008,0),"ChinBack":(0,.006,0)}


def build_chin_shapes(result):
    """Continuous flesh deformation with the upper attachment held in place."""
    bpy.context.view_layer.update()
    for part in result.parts:
        obj=part.obj
        if obj.name not in CHIN_PARTS:continue
        keys=obj.data.shape_keys.key_blocks
        rest=keys["Basis"]
        points=[obj.matrix_world@vertex.co for vertex in rest.data]
        attachment=1.520
        obj["bp_secondary_chin_pin_height_source"]=attachment
        weights=[]
        for point in points:
            # Smoothly attenuate from the soft fold into the neck and lips.
            fraction=max(0,min(1,(attachment-point.z)/.057))
            front=max(0,min(1,(-point.y+.012)/.110))
            weights.append(fraction*fraction*(3-2*fraction)*front*front*(3-2*front))
        max_weight=max(weights)
        inverse=obj.matrix_world.inverted().to_3x3()
        for name,direction in CHIN_SHAPES.items():
            key=obj.shape_key_add(name=name,from_mix=False);delta=inverse@Vector(direction)
            for index,weight in enumerate(weights):
                key.data[index].co=rest.data[index].co+delta*(weight/max_weight)
            key.value=0


def validate_chin_shapes(result):
    records=[];signature=[];minimum_normal_dot=1;minimum_volume=10
    for part in result.parts:
        obj=part.obj
        if obj.name not in CHIN_PARTS:continue
        keys=obj.data.shape_keys.key_blocks
        if not set(CHIN_SHAPES).issubset(keys.keys()):raise RuntimeError("Missing chin shapes")
        rest=[obj.matrix_world@point.co for point in keys["Basis"].data]
        deltas={name:[obj.matrix_world.to_3x3()@(point.co-keys["Basis"].data[index].co)
                      for index,point in enumerate(keys[name].data)] for name in CHIN_SHAPES}
        pin=obj["bp_secondary_chin_pin_height_source"]
        pinned=[index for index,point in enumerate(rest) if point.z>=pin-.000001]
        if len(pinned)<len(rest)//3:raise RuntimeError("Foreman fat lacks a broad fixed attachment")
        for name,direction in CHIN_SHAPES.items():
            if keys[name].value!=0:raise RuntimeError("Foreman fat must import at its neutral shape")
            if any(deltas[name][index].length>.000001 for index in pinned):raise RuntimeError("Foreman fat tears its attachment")
            maximum=max(delta.length for delta in deltas[name])
            if abs(maximum-Vector(direction).length)>.000001:raise RuntimeError("Foreman fat displacement differs from its contract")
            signature.append((obj.name,name,[[round(value,7) for value in point.co] for point in keys[name].data]))
        obj.data.calc_loop_triangles()
        triangles=[tuple(face.vertices) for face in obj.data.loop_triangles]
        # A single closed manifold, including both cheeks and the neck fold.
        import bmesh
        bm=bmesh.new()
        bm.from_mesh(obj.data)
        if any(not edge.is_manifold for edge in bm.edges):
            raise RuntimeError("Foreman head has an open seam")
        bm.free()
        # All signed-axis combinations cover the runtime's independently
        # clamped spring channels, including simultaneous vertical/lateral sway.
        for vertical,lateral,depth in itertools.product((None,"ChinDrop","ChinLift"),(None,"ChinLeft","ChinRight"),(None,"ChinForward","ChinBack")):
            active=[name for name in (vertical,lateral,depth) if name]
            points=[point+sum((deltas[name][index] for name in active),Vector()) for index,point in enumerate(rest)]
            volume=0
            for first,second,third in triangles:
                old=(rest[second]-rest[first]).cross(rest[third]-rest[first]).normalized()
                new=(points[second]-points[first]).cross(points[third]-points[first]).normalized()
                minimum_normal_dot=min(minimum_normal_dot,old.dot(new))
                volume+=points[first].dot(points[second].cross(points[third]))/6
            minimum_volume=min(minimum_volume,volume)
        records.append({"renderer":obj.name,"pinned_from_source_z":round(pin,7),"pinned_vertices":len(pinned)})
    if len(records)!=1 or minimum_normal_dot<.25 or minimum_volume<=0:raise RuntimeError("Foreman fat inverts during combined spring deformation")
    moving=[part.obj for part in result.parts if part.obj.name in CHIN_PARTS]
    mouth_clearance=10
    try:
        for name in CHIN_SHAPES:
            for obj in moving:obj.data.shape_keys.key_blocks[name].value=1
            bpy.context.view_layer.update()
            mouth_clearance=min(mouth_clearance,dialogue_face_visibility(result)["mouth_skin_min_clearance_m"])
            for obj in moving:obj.data.shape_keys.key_blocks[name].value=0
    finally:
        for obj in moving:
            for key in obj.data.shape_keys.key_blocks:key.value=0
        bpy.context.view_layer.update()
    return {"renderers":records,"shapes_source_metres":CHIN_SHAPES,"default_weight":0,
            "minimum_deformed_normal_dot":round(minimum_normal_dot,7),"minimum_signed_volume_m3":round(minimum_volume,9),
            "minimum_mouth_clearance_during_shapes_m":round(mouth_clearance,7),
            "shape_signature":hashlib.sha256(json.dumps(signature,separators=(",",":")).encode()).hexdigest()}


def validate_exported_chin_shapes(path):
    from io_scene_fbx import parse_fbx
    root,_=parse_fbx.parse(str(path))
    objects=next(element for element in root.elems if element.id==b"Objects")
    channels=[element for element in objects.elems if element.id==b"Deformer" and element.props[-1]==b"BlendShapeChannel"]
    names=[element.props[1].split(b"\x00",1)[0].decode() for element in channels]
    if any(sum(value.endswith(name) for value in names)!=1 for name in CHIN_SHAPES):
        raise RuntimeError("Foreman FBX lost its chin motion: "+repr(names))
    for joint in ("Elbow.L", "Elbow.R", "Knee.L", "Knee.R"):
        if sum(value.endswith("JointVolume."+joint) for value in names)!=2:
            raise RuntimeError("Foreman FBX lost a joint correction: "+repr(names))


def atlas(path,validate_only=False):
    c=base.atlas_kit.PixelCanvas(256,256)
    c.rect(0,0,256,256,(247,246,241,255))
    # The same resident UV cells: quilted/stitched coat, knit, boot leather,
    # plain cloth and flat pigment samples. All values multiply body colours.
    for y in range(128):
        for x in range(128):
            value=235+(x*17+y*13)%15
            c.put(x,y,(value,value,value,255))
    c.line(63,3,63,124,(147,151,143,255),1)
    for y in (28,50,72,95):c.ellipse(67,y,2,2,(107,112,102,255))
    for x in (14,84):
        c.line(x,62,x+30,64,(143,151,139,255))
        c.line(x,64,x,89,(185,191,178,255))
        c.line(x,89,x+30,89,(185,191,178,255))
    c.rect(85,106,111,119,(203,207,193,255))
    for x in range(87,112,4):c.line(x,104,x+1,108,(145,153,138,255))
    for y in range(4,124,5):c.line(132,y,252,y,(216,220,209,255))
    for y in (203,217,237):c.line(7,y,119,y,(139,145,132,255),1)
    for y in range(154,197,8):
        c.line(43,y,80,y+7,(161,164,151,255))
        c.line(80,y,43,y+7,(184,188,173,255))
    for i, colour in enumerate(PIGMENTS):
        x,y=192+16*(i%4),192+16*(i//4)
        c.rect(x,y,x+16,y+16,(*colour,255))
    # The previously unused lower-right middle cell gives the carrot a quiet
    # rough skin with fine root rings, rather than painting orange hand cloth.
    c.rect(192,128,256,192,(244,240,225,255))
    for y in range(131,191,9):
        for x in (195,218,240):
            c.line(x,y,x+10,y+1,(190,185,166,255))
    for y in range(130,191):
        for x in range(193,255):
            if (x*7+y*11)%43==0:c.put(x,y,(224,219,198,255))
    data=c.png_bytes()
    if validate_only:
        if path.read_bytes()!=data:raise RuntimeError("Foreman deterministic atlas differs")
    else:
        path.parent.mkdir(parents=True,exist_ok=True);path.write_bytes(data)
    return hashlib.sha256(data).hexdigest()


# Muted pigments multiplied by the skin material. One swatch per polygon.
PIGMENTS = ((249,244,240), (222,225,221), (91,110,104), (38,43,40),
            (102,101,95), (142,89,81), (176,124,112), (65,38,37),
            (224,215,192), (131,89,77), (197,169,153), (227,210,194))


def sculpt_foreman(face):
    """The broad, drooping face is built around the actual bite contact.

    Anatomical rows in millimetres. The eyes close at the lower rim and
    the recessed teeth emerge between the two lips during articulation.
    """
    # Z, half width, anterior reach, lateral depth and posterior reach.
    # One section from nape to nose. The fold is shallowest at the corners
    # of the jaw and curves upwards towards each ear.
    sections = (
        (1452, 58,  93, -26,  26), (1456, 76, 112,-27,35),
        (1463, 89, 126, -28,  43), (1471, 94, 133,-28,49),
        (1478, 99, 135, -28,  54), (1484,103, 133,-28,57),
        (1490,107, 128, -28,  60), (1493,109, 126,-28,62),
        (1496,111, 127, -28,  64), (1501,113, 134,-28,66),
        (1508,115, 140, -28,  68), (1515,116, 141,-28,69),
        (1534,117, 140, -28,  71), (1568,114, 140,-27,72),
        (1595,110.527,134,-22,72), (1616,109,127,-20,71),
        (1634,107,121,-18, 69), (1652,104,116,-16,65),
        (1668, 99,110,-14,60), (1685,90,100,-13,54),
        (1700, 77, 86,-12,48), (1713,60,69,-11,39),
        (1722, 40, 47,-10,28), (1727,21,30,-10,10),
        (1728.333, 6,16,-10,-4))
    heights = sorted({r[0] for r in sections} | {1522,1528,1532,1532.5,1533,1533.4,
                      1539,1545,1550,1557,1561,1577,1584,1590,1599,1604,1608,
                      1611,1623,1630,1646,1655,1665})
    columns = (0,6,12,19,24,29,34,37,40,43,46,51,56,62,71,83,93,99,102)
    xs = tuple(-v for v in columns[:0:-1]) + columns
    rear = 16
    n = len(xs)+rear-1
    inv = face.matrix_world.inverted()
    points, polys, pigments = [], [], []
    names = ("Blink", "Open", "Round", "Wide", "Teeth", "Raise", "Frown")
    shapes = {name: [] for name in names}

    def bell(t, radius):
        return math.exp(-(t/radius)**2)

    def add(x, y, z, shifts):
        points.append(inv @ (Vector((x,y,z))*.001))
        for name in names:
            shapes[name].append(inv.to_3x3() @ (Vector(shifts.get(name, (0,0,0)))*.001))

    for row, h in enumerate(heights):
        low, high = next((lo,hi) for lo,hi in itertools.pairwise(sections) if lo[0]<=h<=hi[0])
        t = (h-low[0])/(high[0]-low[0])
        width, depth, cy, back = [a+(b-a)*t for a,b in zip(low[1:],high[1:])]
        for col, x in enumerate(xs):
            a, sign = abs(x), (1 if x > 0 else -1 if x < 0 else 0)
            eye = bell(a-40, 22)
            z, shifts = h, {}
            f = x/102
            # Taper the fold into the cheek, so there is no separate pad
            # at either side of the mouth. Lead the loose skin down in front.
            radius = math.sqrt(max(0,1-f*f))
            y = cy - (depth+cy)*radius
            y += (depth-138)*bell(h-1493,11)*(1-bell(x,49))*radius
            y += 4*bell(h-1533,16)*bell(a,30)
            z += 16*f*f*bell(h-1482,47)
            y -= 8*bell(a-64,26)*bell(h-1530,38)*radius
            y -= 7*bell(a-52, 24)*bell(h-1576,16)
            y += 4*bell(a-(28+(1556-h)*.44),6)*bell(h-1542,21)
            # Wide bulbous nose, folded nostrils and furrowed brow.
            y -= 18*bell(a,14)*bell(h-1580,32)*max(0, min(1, (h-1550)/17))+14*bell(a,17)*bell(h-1570,11)
            y -= 14*bell(a-17,8)*bell(h-1566,7)
            y += 6*eye*bell(h-1604,12)
            y -= 5*eye*bell(h-1590,5)
            if 1595 <= h <= 1616 and 24 <= a <= 56:
                arch = .16 + .84*math.sqrt(max(0, 1-((a-40)/16)**2))
                z = 1604+(h-1604)*arch + .06*(a-40)
                y -= (12 if 1599 <= h <= 1608 else 9 if h == 1611 else 6)*arch
                if 1599 <= h <= 1608:
                    shifts["Blink"] = (0, -arch, (1602-h)*arch*.99)
                elif h == 1611:
                    shifts["Blink"] = (0, -arch, -5*arch)
            if 1623 <= h <= 1634:
                z += .23*(a-40)*bell(a-40,34)
                y -= (10 if h != 1634 else 5)*eye
                shifts["Raise"] = (0, -eye, 6*eye)
                shifts["Frown"] = (0, -eye, -sign*4*eye)
            if h in (1652,1665):
                y += 2*bell(x,48)
            # Downturned corners, a deep seam and a projecting lower lip.
            m = max(0, 1-(a/37)**2)
            if 1515 <= h <= 1550:
                z -= 8*(1-m)*bell(a-36,19)*bell(h-1533,12)
                y -= {1515:0,1522:3,1528:6,1532:6,1532.5:1,1533:0,
                      1533.4:1,1534:6,1539:5,1545:2,1550:0}[h]*m
                lip = {1515:-.28,1522:-.65,1528:-.88,1532:-1,1532.5:-.94,1533:.05,
                       1533.4:.10,1534:.14,1539:.10,1545:.05,1550:0}[h]
                for key, drop, spread, front in (("Open",13,0,0), ("Round",9,-7,4),
                                                  ("Wide",5,6,0), ("Teeth",6,2,0)):
                    shifts[key] = (spread*sign*bell(a-29,13), -front*m, drop*lip*m)
                if h == 1533:
                    shifts["Teeth"] = (0,-2*m,-4*m)
            add(f*width, y, z, shifts)
            if col and row:
                index = len(points)-1
                polys.append((index-n-1,index-n,index,index-1))
                u, v = abs((x+xs[col-1])/2), heights[row-1]
                pigment = 0
                if 24 < u < 56 and 1599 <= v < 1608:
                    pigment = 3 if 37 < u < 43 else 2 if 34 < u < 46 else 1
                elif 24 < u < 56 and v == 1608:
                    pigment = 9
                elif 19 < u < 62 and v == 1623:
                    pigment = 4
                elif 24 < u < 56 and v == 1590:
                    pigment = 11
                elif 6 < u < 19 and v == 1557:
                    pigment = 9
                elif u < 37:
                    pigment = {1528:6,1532:7,1532.5:7,1533:8,1533.4:7,1534:5}.get(v,0)
                pigments.append(pigment)
        for i in range(1,rear):
            angle = math.pi*i/rear
            add(width*math.cos(angle), cy+(back-cy)*math.sin(angle),
                h+16*bell(h-1482,47), {})
        if row:
            for col in range(len(xs)-1,n):
                a = row*n+col
                b = row*n+(col+1)%n
                polys.append((a-n,b-n,b,a))
                pigments.append(0)
    for start, direction in ((0,-1),(len(points)-n,1)):
        centre=len(points)
        points.append(sum(points[start:start+n],Vector())/n)
        for shape in shapes.values():shape.append(Vector())
        for i in range(n):
            polys.append((centre,start+i,start+(i+direction)%n))
            pigments.append(0)
    mesh = face.data
    mesh.clear_geometry()
    mesh.from_pydata(points,[],polys)
    mesh.update()
    (face.vertex_groups.get("head") or face.vertex_groups.new(name="head")).add(list(range(len(points))),1,"REPLACE")
    uv = mesh.uv_layers.active or mesh.uv_layers.new(name="UVMap")
    for poly, colour in zip(mesh.polygons,pigments,strict=True):
        poly.use_smooth = True
        for loop in poly.loop_indices:
            uv.data[loop].uv = ((200+16*(colour%4))/256,(56-16*(colour//4))/256)
    for modifier in list(face.modifiers):
        if modifier.type == "TRIANGULATE":
            face.modifiers.remove(modifier)
    face.shape_key_add(name="Basis",from_mix=False)
    for name, offsets in shapes.items():
        key = face.shape_key_add(name="Face."+name,from_mix=False)
        for vert, point, delta in zip(key.data,points,offsets,strict=True):
            vert.co = point+delta
        key.value = 0


def carrot_hand(builder):
    """A cupped palm and opposing digits around the elliptical carrot base."""
    from npc_detail_geometry import loft

    def local(x,y,z):
        return CARROT_GRIP + .001*Vector((x,y,z))

    def skin(name,geometry,role="body_detail"):
        obj=builder.add_part(name,geometry,"hand.L",role,"f_skin")
        for poly in obj.data.polygons:
            poly.use_smooth=True

    # From the wrist beneath the cuff to the metacarpal heads. The fingers
    # start inside the palm, so their roots stay covered in an oblique view.
    palm=[]
    for x,y,z,ry,rz in ((-74,59,40,23,25),(-58,58,34,27,30),
                        (-39,55,23,28,35),(-19,50,10,25,40),
                        (3,46,0,22,41),(19,42,-6,21,38),
                        (29,35,-8,19,34),(36,29,-9,14,27),(40,24,-10,9,15)):
        palm.append([local(x,y+ry*math.cos(t),z+rz*math.sin(t))
                     for t in (math.tau*i/16 for i in range(16))])
    skin("GEO_Hand.L",loft(palm),"body")

    def digit(stations):
        centres=[local(x,y,z) for x,y,z,_ in stations]
        rings=[]
        for i,(_,_,_,radius) in enumerate(stations):
            tangent=(centres[min(i+1,len(centres)-1)]-centres[max(0,i-1)]).normalized()
            across=tangent.cross(Vector((0,0,1))).normalized()
            depth=tangent.cross(across)
            rings.append([centres[i]+radius*.001*(math.cos(t)*across+.91*math.sin(t)*depth)
                          for t in (j*math.tau/10 for j in range(10))])
        return loft(rings)

    fingers=[]
    for z,r,end in ((13,9.6,-12),(-3,9.8,-18),(-19,9.1,-15),(-33,7.8,-6)):
        # The pinky wraps the narrower crown just above the greens.
        scale=.90 if z==-33 else 1.
        fingers.append(digit([(21,40,z,1.19*r),(32,31,z,1.12*r),(38*scale,16,z,r),
                              (39*scale,1,z,r),(36*scale,-12,z,.94*r),
                              (28*scale,-23,z,.94*r),(17*scale,-30,z,.9*r),
                              (4,-33*scale,z,.9*r),(end+4,-32*scale,z+1,.82*r),
                              (end,-31*scale,z+1,.62*r),(end-2,-30*scale,z+1,.29*r)]))
    skin("GEO_ForemanGripFingers.L",base.combine_geometry(*fingers))
    skin("GEO_Thumb.L",digit([(-34,49,22,19),(-39,35,18,18),
                             (-40,16,16,15),(-39,-2,18,13),
                             (-34,-16,22,12),(-25,-24,26,11),
                             (-13,-29,29,10),(0,-30,31,10),
                             (10,-28,33,9),(18,-25,34,7),(23,-21,34,4)]))


class ForemanBuilder(resident.ResidentBuilder):
    defer_joints = True

    def __init__(self):
        super().__init__(False)
        self.canonical=False

    def remap_geometry_point(self,point,bone_name,role,name):
        return Vector(point) if self.canonical else super().remap_geometry_point(point,bone_name,role,name)

    def remove(self,*prefixes):
        for part in list(self.result.parts):
            if part.obj.name.startswith(prefixes):
                self.result.parts.remove(part);bpy.data.objects.remove(part.obj,do_unlink=True)

    def build(self):
        result=super().build()
        self.remove("CLO_WinterCoat","CLO_Scarf","CLO_KnitCap","CLO_CapFold","CLO_CapEarFlap",
                    "CLO_Collar","CLO_PocketFlap","HAIR_Temple")
        palette={"f_skin":(.61,.47,.385,1),"f_coat":(.205,.275,.25,1),
                 "f_dark":(.12,.175,.155,1),"f_pants":(.195,.205,.20,1),
                 "f_hair":(.46,.47,.415,1),"f_boot":(.12,.13,.12,1),
                 "f_knit":(.32,.35,.31,1),"f_wood":(.34,.28,.22,1),
                 "f_metal":(.19,.23,.205,1),"f_mouth":(.20,.15,.125,1),
                 "f_carrot":(.70,.31,.105,1),"f_greens":(.235,.31,.16,1)}
        base.PALETTE.update(palette)
        color_map={"v_skin":"f_skin","v_coat":"f_coat","v_dark":"f_dark",
                   "v_pants":"f_pants","v_boot":"f_boot","v_knit":"f_knit",
                   "v_glove":"f_skin","v_hair":"f_hair","v_trim":"f_dark"}
        bpy.context.view_layer.update()
        for part in result.parts:
            key=color_map.get(part.palette_name,"f_skin")
            if part.obj.name.startswith(("GEO_Hand","GEO_Thumb")):key="f_skin"
            part.color=palette[key];part.obj.color=part.color;part.palette_name=key
            if part.bone.startswith(("thigh.","shin.","upper_arm.","forearm.")):
                # Keep sleeve, thigh and calf fullness away from the joint ends.
                bone=base.BONE_BY_NAME[part.bone]
                start=Vector(bone.head);axis=(Vector(bone.tail)-start).normalized()
                inv=part.obj.matrix_world.inverted()
                for vertex in part.obj.data.vertices:
                    point=part.obj.matrix_world@vertex.co
                    along=start+axis*(point-start).dot(axis)
                    t=(along-start).length/(Vector(bone.tail)-start).length
                    taper=math.exp(-((t-.38)/.28)**2)
                    girth=1.40 if part.bone.startswith("thigh") else 1.24
                    vertex.co=inv@(along+(point-along)*(girth+.075*taper))
        face=next(p.obj for p in result.parts if p.obj.name=="GEO_FaceSurface")
        base.npc_joint_surfaces.apply(result)
        self.remove("GEO_Head")
        sculpt_foreman(face)
        self.canonical=True
        self.remove("GEO_Thumb.L","GEO_Hand.L")
        carrot_hand(self)
        # A true convex barrel, widest and deepest below the chest. The coat
        # is one skin, continuously weighted through belly, waist and chest.
        stations=((.88,.305,.225,.020),(1.00,.354,.266,-.035),(1.115,.360,.277,-.040),
                  (1.20,.333,.247,-.024),(1.25,.322,.232,-.020),(1.319,.31,.216,-.012),
                  (1.385,.290,.180,-.002),(1.43,.247,.153,-.003),(1.448,.104,.09,-.008))
        shell=self.add_part("CLO_ForemanBarrelCoat",base.make_vertical_shell(stations,20),"chest","clothing","f_coat")
        bpy.context.view_layer.update()
        for group in list(shell.vertex_groups):shell.vertex_groups.remove(group)
        groups={name:shell.vertex_groups.new(name=name) for name in ("pelvis","spine","chest")}
        for vertex in shell.data.vertices:
            point=shell.matrix_world@vertex.co
            if point.z>1.3:
                point.z-=.032*(abs(point.x)/.29)**2
                point.y-=.010*math.exp(-((abs(point.x)-.128)/.082)**2) if point.y<0 else 0
                vertex.co=shell.matrix_world.inverted()@point
            height=point.z
            pair=("pelvis","spine") if height<1.12 else ("spine","chest")
            blend=max(0,min(1,(height-(.92 if height<1.12 else 1.12))/.20))
            groups[pair[0]].add([vertex.index],1-blend,"REPLACE")
            groups[pair[1]].add([vertex.index],blend,"REPLACE")
        self.add_part("CLO_ForemanSeat",base.make_ellipsoid((0,.050,.910),(.310,.235,.132),16,8),"pelvis","clothing","f_dark")
        self.add_part("CLO_ForemanCollar",base.make_vertical_shell(((1.393,.117,.108,-.015),(1.453,.104,.092,-.020)),16),"neck","clothing","f_knit")
        for side,sign in (("L",1), ("R",-1)):
            if side=="R":
                self.add_part("CLO_ForemanPocket."+side,base.make_tapered_box((sign*.205,-.240,1.07),(sign*.205,-.244,1.115),(.14,.018,0),(.155,.019,0)),"spine","clothing","f_dark")
            self.add_part("HAIR_ForemanTemple."+side,base.make_ellipsoid((sign*.094,.013,1.610),(.023,.058,.059),16,8),"head","hair","f_hair")
        self.add_part("HAIR_ForemanBack",base.make_ellipsoid((0,.062,1.602),(.101,.038,.055),14,5),"head","hair","f_hair")
        for part in result.parts:
            if part.obj.name.startswith("HAIR_Foreman"):
                for polygon in part.obj.data.polygons:
                    polygon.use_smooth=True
        build_chin_shapes(result)
        # Speech and chewing shapes share the sculpted surface.
        # A usable open patch pocket follows the convex coat. Its opaque front,
        # two gussets and bottom conceal the fresh carrot before withdrawal.
        pocket_faces=[]
        for z0,z1 in ((.90,1.04),(1.04,1.14)):
            pocket_faces.append(base.make_box((.18,-.360,(z0+z1)/2),(.196,.015,z1-z0)))
            for x in (.082,.278):
                pocket_faces.append(base.make_box((x,-.317,(z0+z1)/2),(.014,.100,z1-z0)))
        pocket_faces.append(base.make_box((.18,-.316,.90),(.196,.10,.014)))
        self.add_part("CLO_ForemanPocket.L",base.combine_geometry(*pocket_faces),"spine","clothing","f_dark")
        self.add_part("CLO_ForemanPocketRim",base.make_box((.18,-.364,1.145),(.214,.023,.027)),"spine","clothing","f_coat")
        self.create_bone_anchor("ANCHOR_ForemanPocket","spine",POCKET,(0,0,1))

        # Three separately closed pieces vanish only at their bite commits.
        # Their exposed caps become the next genuine food/mouth contact.
        def carrot_section(a,ra,b,rb,offset=CARROT_GRIP):
            return base.make_frustum_between(offset+Vector((0,0,a)),offset+Vector((0,0,b)),ra,rb,12)
        carrots=[]
        for index,(a,ra,b,rb) in enumerate(((.140,.0148,.205,.0045),(.075,.0218,.140,.0148),(.010,.0272,.075,.0218)),1):
            carrots.append(self.add_part("FOOD_ForemanCarrotBite"+str(index),carrot_section(a,ra,b,rb),"hand.L","food","f_carrot"))
        stem_geometry=base.combine_geometry(carrot_section(-.033,.024,-.012,.029),carrot_section(-.012,.029,.010,.0272))
        carrots.append(self.add_part("FOOD_ForemanCarrotStem",stem_geometry,"hand.L","food","f_carrot"))
        stems=[]
        for dx,dy,length in ((-.010,.002,.055),(.009,.004,.041),(0,-.010,.048)):
            stems.append(base.make_frustum_between(CARROT_GRIP+Vector((dx,dy,-.029)),
                CARROT_GRIP+Vector((dx*1.7,dy*1.7,-.029-length)),.0045,.002,6))
        self.add_part("FOOD_ForemanCarrotGreens",base.combine_geometry(*stems),"hand.L","food","f_greens")
        self.create_bone_anchor("ANCHOR_ForemanCarrotTip","hand.L",CARROT_TIP,(0,0,1))
        for index,height in ((2,.140),(3,.075)):
            self.create_bone_anchor("ANCHOR_ForemanCarrotTip"+str(index),"hand.L",CARROT_GRIP+Vector((0,0,height)),(0,0,1))
        self.create_bone_anchor("ANCHOR_ForemanCarrotStemTip","hand.L",CARROT_GRIP+Vector((0,0,.010)),(0,0,1))
        self.create_bone_anchor("ANCHOR_ForemanStemGrip","hand.L",CARROT_GRIP,(0,0,1))
        self.create_bone_anchor("ANCHOR_ForemanBiteMouth","head",BITE_MOUTH,(0,-1,0))
        # Static throw copy is centred on the exact same grip frame as the
        # held stub. Runtime moves this imported host; it creates no geometry.
        thrown=self.create_pivot("MOVE_ForemanThrownStem",(0,0,0))
        bpy.context.view_layer.update()
        grip_inverse=result.anchors["ANCHOR_ForemanStemGrip"].matrix_world.inverted()
        for name,geometry,color in (("FOOD_ForemanThrownStem",stem_geometry,"f_carrot"),
                                    ("FOOD_ForemanThrownGreens",base.combine_geometry(*stems),"f_greens")):
            vertices,faces=geometry
            part=self.add_part(name,([tuple(grip_inverse@Vector(v)) for v in vertices],faces),"root","food",color)
            part.parent=thrown
            if color=="f_carrot":carrots.append(part)
        # Small worn open pail on his left. The hollow interior, rolled rim,
        # dark bottom and folded handle provide a visible destination for stems.
        pail=[];count=16;vertices=[]
        for radius,z in ((.133,.015),(.166,.345),(.153,.350),(.121,.035)):
            vertices.extend((.80+radius*math.cos(i*math.tau/count),.05+radius*math.sin(i*math.tau/count),z) for i in range(count))
        faces=[]
        for layer in range(3):
            for i in range(count):
                j=(i+1)%count;faces.append((layer*count+i,layer*count+j,(layer+1)*count+j,(layer+1)*count+i))
        for i in range(count):
            j=(i+1)%count;faces.append((3*count+i,3*count+j,j,i))
        self.add_part("GEO_ForemanStemPailShell",(vertices,faces),"root","furniture","f_metal")
        self.add_part("GEO_ForemanStemPailBottom",base.make_frustum_between((.80,.05,.015),(.80,.05,.035),.133,.121,16),"root","furniture","f_dark")
        for i in range(count):
            a=i*math.tau/count;b=(i+1)*math.tau/count
            pail.append(base.make_frustum_between((.80+.16*math.cos(a),.05+.16*math.sin(a),.35),(.80+.16*math.cos(b),.05+.16*math.sin(b),.35),.009,.009,6))
        self.add_part("GEO_ForemanStemPailRim",base.combine_geometry(*pail),"root","furniture","f_metal")
        for sign in (-1,1):
            self.add_part("GEO_ForemanStemPailHandle"+str(sign),base.make_frustum_between((.80+sign*.157,.05,.31),(.80+sign*.122,-.115,.22),.007,.007,6),"root","furniture","f_metal")
        self.add_part("GEO_ForemanStemPailHandleBar",base.make_frustum_between((.678,-.115,.22),(.922,-.115,.22),.007,.007,6),"root","furniture","f_metal")
        bin_anchor=bpy.data.objects.new("ANCHOR_ForemanBinTarget",None)
        result.export_collection.objects.link(bin_anchor);bin_anchor.parent=result.root;bin_anchor.location=BIN_TARGET
        result.anchors[bin_anchor.name]=bin_anchor
        # Broad plain timber stool: bevelled circular seat, four splayed legs,
        # cross stretchers, bolted brackets. It has no armature modifier.
        self.add_part("GEO_ForemanStool_Seat",base.make_vertical_shell(((.425,.274,.255,.05),(.44,.292,.272,.05),(.487,.292,.272,.05),(.50,.276,.256,.05)),20),"root","furniture","f_wood")
        for x in (-1,1):
            for y in (-1,1):
                a=(x*.244,.05+y*.215,.032);b=(x*.185,.05+y*.164,.446)
                self.add_part(f"GEO_ForemanStool_Leg{x}_{y}",base.make_frustum_between(a,b,.040,.043,8),"root","furniture","f_wood")
                self.add_part(f"GEO_ForemanStool_Foot{x}_{y}",base.make_box((a[0],a[1],.013),(.081,.080,.026)),"root","furniture","f_boot")
        for side in (-1,1):
            self.add_part("GEO_ForemanStool_RungX"+str(side),base.make_frustum_between((-.215,.05+side*.190,.225),(.215,.05+side*.190,.225),.021,.021,8),"root","furniture","f_wood")
            self.add_part("GEO_ForemanStool_RungY"+str(side),base.make_frustum_between((side*.215,-.140,.255),(side*.215,.240,.255),.021,.021,8),"root","furniture","f_wood")
        for part in result.parts:
            if len(part.obj.data.uv_layers)==0:self.uv(part)
        face["bp_geometric_speech"]=True
        bpy.context.view_layer.update()
        for carrot in carrots:
            for loop in carrot.data.loops:
                offset=Vector((0,0,0)) if "Thrown" in carrot.name else CARROT_GRIP
                point=carrot.matrix_world@carrot.data.vertices[loop.vertex_index].co-offset
                u=.5+math.atan2(point.y,point.x)/math.tau
                v=max(0,min(1,(point.z+.033)/.238))
                carrot.data.uv_layers.active.data[loop.index].uv=((193+u*62)/256,(65+v*62)/256)
        # Coat front owns the same stitched cell as the shared resident coat.
        coat=next(p for p in result.parts if p.obj.name=="CLO_ForemanBarrelCoat")
        for loop in coat.obj.data.uv_layers.active.data:
            loop.uv.x=(loop.uv.x*256-130)/60*123/256+2/256
            loop.uv.y+=.5
        anchor=bpy.data.objects.new("ANCHOR_ForemanSeat",None)
        result.export_collection.objects.link(anchor);anchor.parent=result.root;anchor.location=(0,.05,SEAT_TOP)
        anchor["bp_export"]=True
        result.anchors[anchor.name]=anchor
        seated_pose(result,"CarrotDiscard",1.0/2.4)
        release=bpy.data.objects.new("ANCHOR_ForemanThrowRelease",None)
        result.export_collection.objects.link(release);release.parent=result.root
        release.matrix_world=result.anchors["ANCHOR_ForemanStemGrip"].matrix_world.copy()
        result.anchors[release.name]=release
        base.reset_pose(result.rig)
        self.canonical=False
        return result


def aim_bone(bone,tip):
    rest=(bone.bone.tail_local-bone.bone.head_local).normalized()
    rotation=rest.rotation_difference((Vector(tip)-bone.head).normalized())@bone.bone.matrix_local.to_quaternion()
    bone.matrix=Matrix.Translation(bone.head.copy())@rotation.to_matrix().to_4x4()
    bpy.context.view_layer.update()


def solve_legs(result):
    rig=result.rig
    for side,sign in (("L",1), ("R",-1)):
        upper=rig.pose.bones["thigh."+side];lower=rig.pose.bones["shin."+side];foot=rig.pose.bones["foot."+side]
        yaw=Matrix.Rotation(math.radians(sign*17),4,"Z")
        foot_rotation=yaw.to_quaternion()@foot.bone.matrix_local.to_quaternion()
        # Determine each actual sole offset under the intended yaw; grounding
        # uses mesh vertices, so boot changes cannot silently sink the feet.
        rest_head=foot.bone.head_local
        q=yaw.to_quaternion()
        points=[q@(p.obj.matrix_world@v.co-rest_head) for p in result.parts if p.bone=="foot."+side for v in p.obj.data.vertices]
        ankle=Vector((sign*FOOT_X,FOOT_Y,-min(p.z for p in points)))
        hip=upper.head.copy();line=ankle-hip;distance=line.length
        a,b=upper.length,lower.length
        if not abs(a-b)<distance<a+b:raise RuntimeError("Unreachable seated foreman ankle")
        axis=line.normalized();pole=Vector((sign*.31,-.235,.465))-hip
        bend=(pole-axis*pole.dot(axis)).normalized()
        along=(a*a-b*b+distance*distance)/(2*distance)
        knee=hip+axis*along+bend*math.sqrt(max(0,a*a-along*along))
        aim_bone(upper,knee);aim_bone(lower,ankle)
        foot.matrix=Matrix.Translation(ankle)@foot_rotation.to_matrix().to_4x4()
        bpy.context.view_layer.update()


def eating_state(seconds):
    lift=chew=0.0;contact=1.3<=seconds<BITE_COMMIT
    if .4<=seconds<1.3:lift=resident.smooth((seconds-.4)/.9)
    elif 1.3<=seconds<=BITE_COMMIT:lift=1.0
    elif BITE_COMMIT<seconds<2.5:lift=1-resident.smooth((seconds-BITE_COMMIT)/(2.5-BITE_COMMIT))
    if BITE_COMMIT<=seconds<3.3:
        envelope=resident.smooth((seconds-BITE_COMMIT)/.18)*(1-resident.smooth((seconds-2.95)/.35))
        chew=envelope*(.5+.5*math.sin((seconds-BITE_COMMIT)*math.tau*2.8))
    return lift,chew,contact


def duration(name):return next(seconds for key,seconds,_ in CLIPS if key==name)


def visible_part(part,name,seconds):
    key=part.obj.name
    if "Thrown" in key:return False
    if not key.startswith("FOOD_ForemanCarrot"):return True
    if name=="CarrotDiscard":return seconds<1.0 and (key.endswith("Stem") or key.endswith("Greens"))
    if name=="CarrotTake":return seconds>=1.2
    if name.startswith("CarrotBite"):
        ordinal=int(name[-1])+(1 if seconds>=BITE_COMMIT else 0)
        return "Bite" not in key or int(key[-1])>=ordinal
    return True


def seated_pose(result,name,phase):
    rig=result.rig;base.reset_pose(rig)
    seconds=phase*duration(name)
    eating,chew,contact=eating_state(seconds) if name.startswith("CarrotBite") else (0.0,0.0,False)
    breath=math.sin(phase*math.tau)**2
    dialogue=math.sin(phase*math.pi)**2 if name in ("SeatedListen","SeatedTalk") else 0.
    nod=math.sin(phase*math.tau*2)*dialogue
    speaking=name=="SeatedTalk"
    base.apply_pose(rig,{"spine":base.BonePose(rotation_degrees=(3+.65*breath+(.6 if speaking else -.25)*dialogue,0,0)),
                         "chest":base.BonePose(rotation_degrees=(-2-.35*breath-(.35 if speaking else .15)*dialogue,0,0)),
                         "neck":base.BonePose(rotation_degrees=(-3,0,0)),
                         "head":base.BonePose(rotation_degrees=(4+1.3*eating+(1.6 if speaking else .65)*nod,0,0))})
    pelvis=rig.pose.bones["pelvis"];matrix=pelvis.matrix.copy();matrix.translation.z=PELVIS_HEIGHT;pelvis.matrix=matrix
    bpy.context.view_layer.update();solve_legs(result)
    lift=math.sin(math.pi*phase)**2 if name in ("SeatedGrumble","SeatedTalk") else 0
    shake=math.sin(phase*math.tau*4)*lift
    # Left palm rests over the thigh; the right hand rises toward chest height
    # and shakes away from the body while speaking, returning exactly to rest.
    # The wrist rotates the carrot away from the belly while lowered, and
    # points its tapered end back/up at the mouth while raised. Solve onto the
    # actual prop offset, so neither the carrot nor hand teleports at contact.
    rest_hand=rig.data.bones["hand.L"].matrix_local.to_quaternion()
    low_rotation=Vector((0,0,1)).rotation_difference(Vector((.36,-.10,.93)).normalized())
    # Wider bitten ends approach almost horizontally, keeping the whole cut
    # surface in front of the lips rather than pushing a rim into the face.
    bite_axis=(0,.82,.57) if name!="CarrotBite2" and name!="CarrotBite3" else (0,.96,.28) if name=="CarrotBite2" else (0,.995,.10)
    bite_rotation=Vector((0,0,1)).rotation_difference(Vector(bite_axis).normalized())
    # Roll about the carrot after aiming it. A shortest-arc aim alone
    # put the wrist on the far side of the grip, folding it back 170°.
    def roll(degrees):
        return Matrix.Rotation(math.radians(degrees),4,"Z").to_quaternion()
    delta=low_rotation.slerp(bite_rotation,eating) @ roll(-82-46*eating)
    low_rotation=low_rotation @ roll(-82)
    neutral=Vector((.34,-.29,.74))
    left=neutral.copy()
    if name=="CarrotDiscard":
        swing=resident.smooth((seconds-.72)/.48)*resident.smooth((2.1-seconds)/.80)
        delta=low_rotation.slerp(Matrix.Rotation(math.radians(54),4,"Y").to_quaternion() @ roll(-40),swing)
        keys=((0,neutral),(.35,neutral),(.72,Vector((.36,-.28,.87))),
              (1.0,Vector((.61,-.14,.98))),(1.3,Vector((.66,-.05,1.06))),
              (2.1,neutral),(2.4,neutral))
        for (a,p),(b,q) in zip(keys,keys[1:]):
            if a<=seconds<=b:left=p.lerp(q,resident.smooth((seconds-a)/(b-a)));break
    elif name=="CarrotTake":
        spine=rig.pose.bones["spine"]
        mapping=spine.matrix@spine.bone.matrix_local.inverted()
        pocket=mapping@POCKET;up=mapping.to_quaternion()@Vector((0,0,1))
        pocket_rotation=Vector((0,0,1)).rotation_difference(-up) @ roll(150)
        if seconds<1.05:
            blend=resident.smooth((seconds-.35)/.70)
            left=neutral.lerp(pocket,blend);delta=low_rotation.slerp(pocket_rotation,blend)
        elif seconds<1.35:left=pocket;delta=pocket_rotation
        elif seconds<1.75:
            left=pocket+up*.27*resident.smooth((seconds-1.35)/.40);delta=pocket_rotation
        elif seconds<2.0:
            left=pocket+up*.27;delta=pocket_rotation.slerp(low_rotation,resident.smooth((seconds-1.75)/.25))
        else:left=(pocket+up*.27).lerp(neutral,resident.smooth((seconds-2.0)/.40))
    hand=rig.pose.bones["hand.L"]
    hand.matrix=Matrix.Translation(hand.head.copy())@(delta@rest_hand).to_matrix().to_4x4()
    bpy.context.view_layer.update()
    head=rig.pose.bones["head"]
    mouth=head.matrix@head.bone.matrix_local.inverted()@BITE_MOUTH
    tip_height=CARROT_TIPS[int(name[-1])-1] if name.startswith("CarrotBite") else CARROT_TIPS[0]
    bite_grip=mouth-delta@Vector((0,0,tip_height))
    if name.startswith("CarrotBite"):left=neutral.lerp(bite_grip,eating)
    # During lifting, a shallow outward bow carries the hand around the round
    # jacket before it approaches the face. It vanishes at both endpoints.
    left.y-=.125*math.sin(math.pi*eating)
    # The shared solver positions its centreline socket; compensate the true
    # palm contact so every existing food/pocket/mouth trajectory stays exact.
    targets={"L":left-delta@(CARROT_GRIP-HAND_GRIP),"R":(-.34-.085*lift-.045*shake,-.235-.13*lift,.72+.31*lift+.034*shake)}
    if eating>0:
        pole=Vector((1,.2,-.15)).lerp(Vector((1,-1,-.65)),resident.smooth(eating*1.65))
        resident.solve_grips(rig,{"L":targets["L"]},pole=pole)
        resident.solve_grips(rig,{"R":targets["R"]})
    else:
        resident.solve_grips(rig,targets)
    jaw=rig.pose.bones["face.mouth"];matrix=jaw.matrix.copy()
    matrix.translation.z-=.007*chew;matrix.translation.y-=.0015*chew;jaw.matrix=matrix
    bpy.context.view_layer.update()
    return contact


def evaluated_points(result,select=lambda p:True):
    bpy.context.view_layer.update();deps=bpy.context.evaluated_depsgraph_get();points=[]
    for part in result.parts:
        if not select(part):continue
        evaluated=part.obj.evaluated_get(deps);mesh=evaluated.to_mesh()
        points.extend(evaluated.matrix_world@v.co for v in mesh.vertices);evaluated.to_mesh_clear()
    return points


def evaluated_bvh(result,select):
    bpy.context.view_layer.update();deps=bpy.context.evaluated_depsgraph_get();points=[];faces=[]
    for part in result.parts:
        if not select(part):continue
        evaluated=part.obj.evaluated_get(deps);mesh=evaluated.to_mesh();start=len(points)
        points.extend(evaluated.matrix_world@v.co for v in mesh.vertices)
        faces.extend([start+i for i in face.vertices] for face in mesh.polygons)
        evaluated.to_mesh_clear()
    return BVHTree.FromPolygons(points,faces)


def grip_geometry(result):
    """Measure the real skin/food surfaces, independently of food anchors."""
    def points(name):return evaluated_points(result,lambda p:p.obj.name==name)
    def centre(values):return sum(values,Vector())/len(values)
    palm=points("GEO_Hand.L");thumb=points("GEO_Thumb.L")
    fingers=points("GEO_ForemanGripFingers.L");stem=points("FOOD_ForemanCarrotStem")
    hand=result.rig.pose.bones["hand.L"]
    deformation=hand.matrix.to_3x3()@hand.bone.matrix_local.to_3x3().inverted()
    normal=(deformation@PALM_NORMAL).normalized()
    across=(deformation@Vector((1,0,0))).normalized()
    signed=(centre(stem)-centre(palm)).dot(normal)
    stem_bvh=evaluated_bvh(result,lambda p:p.obj.name=="FOOD_ForemanCarrotStem")
    gap=lambda values:min(stem_bvh.find_nearest(point)[3] for point in values)
    thumb_gap,finger_gap,palm_gap=gap(thumb),gap(fingers),gap(palm)
    opposed=(centre(thumb)-centre(stem)).dot(across)<-.015 and (centre(fingers)-centre(stem)).dot(across)>.004
    if signed<.040 or not opposed or thumb_gap>.006 or finger_gap>.006 or palm_gap>.012:
        raise RuntimeError(f"Foreman carrot lacks a true palm grip: signed={signed}, opposed={opposed}, thumb={thumb_gap}, fingers={finger_gap}, palm={palm_gap}")
    return {"stem_palm_signed_m":round(signed,7),"thumb_stem_gap_m":round(thumb_gap,7),
            "fingers_stem_gap_m":round(finger_gap,7),"palm_stem_gap_m":round(palm_gap,7)}


def make_actions(result):
    rig=result.rig;report=[];tracks=[];max_ground=0;max_seat=0;hand_positions=[];pose_bounds=[]
    max_bite_error=0;min_talking_clearance=10;max_anchor_error=0;mouth_travel=0;contact_samples=0
    max_pickup_error=0;release_error=0;neutral_poses={};release_rotation_error=0
    # Read the ring centres from the authored hand, then carry them
    # through the same rigid skin matrices as the exported vertices.
    def pad(name,end):
        obj=next(p.obj for p in result.parts if p.obj.name==name)
        points=[obj.matrix_world@v.co for v in obj.data.vertices]
        return sum(points[end-10:end],Vector())/10
    thumb=pad("GEO_Thumb.L",110)
    index_tip=pad("GEO_ForemanGripFingers.L",110)
    thumb_root=pad("GEO_Thumb.L",10)
    if (thumb-index_tip).z < .014:
        raise RuntimeError("Thumb is on the stem side of the index finger")
    max_bend=0
    thumb_rise=1
    thumb_above_index=1
    transfer_mesh_error=0;pocket_body_outside=0;grip_report=grip_geometry(result)
    scene=bpy.context.scene;scene.render.fps=FPS
    for name,seconds,loop in CLIPS:
        action=bpy.data.actions.new(name);action.use_fake_user=True;action.use_frame_range=True
        action.frame_start=0;action.frame_end=seconds*FPS;action.use_cyclic=loop
        rig.animation_data_create().action=action;prior={}
        frames=sorted(set(float(f) for f in range(math.floor(seconds*FPS)+1))|{seconds*FPS})
        for frame in frames:
            phase=frame/(seconds*FPS);at=frame/FPS;contact=seated_pose(result,name,phase)
            if name.startswith("CarrotBite"):
                wrist=rig.pose.bones["hand.L"]
                bend=math.degrees(wrist.vector.angle(rig.pose.bones["forearm.L"].vector))
                max_bend=max(max_bend,bend)
                hand_rotation=wrist.matrix.to_3x3()@wrist.bone.matrix_local.to_3x3().inverted()
                above=(hand_rotation@(thumb-index_tip)).z
                rise=(hand_rotation@(thumb-thumb_root)).z
                thumb_above_index=min(thumb_above_index,above)
                thumb_rise=min(thumb_rise,rise)
                if bend>60 or above<.005 or rise<.001:
                    raise RuntimeError(f"Foreman wrist/thumbnail {name} {at:.3f}: {bend=}, {above=}, {rise=}")
            for bone in rig.pose.bones:
                if bone.name in prior:bone.rotation_quaternion.make_compatible(prior[bone.name])
                prior[bone.name]=bone.rotation_quaternion.copy()
                for channel in ("location","rotation_quaternion","scale"):bone.keyframe_insert(channel,frame=frame,group=bone.name)
            if frame%6==0 or frame==frames[-1]:
                for side in ("L","R"):
                    feet=evaluated_points(result,lambda p:p.bone=="foot."+side)
                    max_ground=max(max_ground,abs(min(p.z for p in feet)))
                butt=evaluated_points(result,lambda p:p.obj.name=="CLO_ForemanSeat")
                max_seat=max(max_seat,abs(min(p.z for p in butt)-SEAT_TOP))
                if name=="SeatedGrumble":hand_positions.append(tuple(rig.pose.bones["SOCKET_Grip.R"].head))
                pose_bounds.extend(evaluated_points(result,lambda p:visible_part(p,name,at)))
                ordinal=int(name[-1]) if name.startswith("CarrotBite") else 1
                suffix=str(ordinal) if ordinal>1 else ""
                tip=result.anchors["ANCHOR_ForemanCarrotTip"+suffix].matrix_world.translation
                mouth=result.anchors["ANCHOR_ForemanBiteMouth"].matrix_world.translation
                actual_tip=rig.pose.bones["hand.L"].matrix@rig.data.bones["hand.L"].matrix_local.inverted()@(CARROT_GRIP+Vector((0,0,CARROT_TIPS[ordinal-1])))
                max_anchor_error=max(max_anchor_error,(tip-actual_tip).length)
                if contact:
                    max_bite_error=max(max_bite_error,(tip-mouth).length);contact_samples+=1
                if name in ("SeatedGrumble","SeatedTalk","SeatedListen"):
                    min_talking_clearance=min(min_talking_clearance,(tip-mouth).length)
                head_bvh=evaluated_bvh(result,lambda p:p.bone in ("head","face.mouth"))
                hand_bvh=evaluated_bvh(result,lambda p:p.bone=="hand.L" and not p.obj.name.startswith("FOOD_"))
                if hand_bvh.overlap(head_bvh):raise RuntimeError(f"Foreman left hand enters face during {name} at {frame/FPS:.3f}s")
                has_food=any(p.obj.name.startswith("FOOD_ForemanCarrot") and visible_part(p,name,at) for p in result.parts)
                if has_food:
                    carrot_bvh=evaluated_bvh(result,lambda p:p.obj.name.startswith("FOOD_ForemanCarrot") and visible_part(p,name,at))
                    if carrot_bvh.overlap(head_bvh):raise RuntimeError(f"Foreman carrot cuts through face during {name} at {frame/FPS:.3f}s")
                jaw=rig.pose.bones["face.mouth"]
                rest_jaw=(jaw.parent.matrix@jaw.parent.bone.matrix_local.inverted()@jaw.bone.matrix_local).translation
                jaw_shift=(jaw.matrix.translation-rest_jaw).length
                if not name.startswith("CarrotBite") and jaw_shift>.0001:
                    raise RuntimeError("Foreman chews outside a committed bite")
                mouth_travel=max(mouth_travel,jaw_shift)
                if name=="CarrotTake" and 1.05<=at<=1.35:
                    pickup=result.anchors["ANCHOR_ForemanPocket"].matrix_world.translation
                    max_pickup_error=max(max_pickup_error,(pickup-result.anchors["ANCHOR_ForemanStemGrip"].matrix_world.translation).length)
                    to_pocket=rig.data.bones["spine"].matrix_local@rig.pose.bones["spine"].matrix.inverted()
                    for point in evaluated_points(result,lambda p:p.obj.name.startswith("FOOD_ForemanCarrotBite")):
                        p=to_pocket@point
                        pocket_body_outside=max(pocket_body_outside,.089-p.x,p.x-.271,-.3525-p.y,p.y+.267,.907-p.z,p.z-1.14)
                if name=="CarrotDiscard" and abs(at-1.0)<.001:
                    release=result.anchors["ANCHOR_ForemanThrowRelease"].matrix_world
                    grip=result.anchors["ANCHOR_ForemanStemGrip"].matrix_world
                    release_error=(release.translation-grip.translation).length
                    release_rotation_error=release.to_quaternion().rotation_difference(grip.to_quaternion()).angle
                    for held,thrown in (("FOOD_ForemanCarrotStem","FOOD_ForemanThrownStem"),("FOOD_ForemanCarrotGreens","FOOD_ForemanThrownGreens")):
                        held_points=evaluated_points(result,lambda p:p.obj.name==held)
                        thrown_points=evaluated_points(result,lambda p:p.obj.name==thrown)
                        transfer_mesh_error=max(transfer_mesh_error,max((a-release@b).length for a,b in zip(held_points,thrown_points)))
            if frame in (0.0,frames[-1]):
                neutral_poses[(name,frame==0.0)]={b.name:b.matrix.copy() for b in rig.pose.bones}
        for curve in base.iter_action_fcurves(action):
            for key in curve.keyframe_points:key.interpolation="LINEAR"
            tracks.append((name,curve.data_path,curve.array_index,[[round(k.co.x,7),round(k.co.y,7)] for k in curve.keyframe_points]))
        rig.animation_data.action=None
        report.append({"name":name,"duration_seconds":seconds,"loop":loop})
    base.reset_pose(rig)
    if max_ground>.001 or max_seat>.003:raise RuntimeError(f"Foreman feet/seat contact failed: {max_ground}/{max_seat}")
    if max_bite_error>.002 or max_anchor_error>.001 or contact_samples<3 or min_talking_clearance<.20 or mouth_travel<.005:
        raise RuntimeError(f"Foreman carrot contact failed: mouth={max_bite_error}, anchor={max_anchor_error}, samples={contact_samples}, speech={min_talking_clearance}")
    neutral=neutral_poses[("SeatedIdle",True)];neutral_error=0
    for matrices in neutral_poses.values():
        neutral_error=max(neutral_error,max(abs(matrices[name][i][j]-neutral[name][i][j]) for name in neutral for i in range(4) for j in range(4)))
    if max_pickup_error>.002 or release_error>.002 or release_rotation_error>.001 or neutral_error>.002 or transfer_mesh_error>.002 or pocket_body_outside>.002:
        raise RuntimeError(f"Foreman prop transfer endpoints differ: pickup={max_pickup_error}, release={release_error}, rotation={release_rotation_error}, neutral={neutral_error}, mesh={transfer_mesh_error}, pocket={pocket_body_outside}")
    thrown_radius=max(p.length for p in evaluated_points(result,lambda p:"Thrown" in p.obj.name))
    if thrown_radius>.115 or BIN_TARGET.z+thrown_radius>=.345 or BIN_TARGET.z-thrown_radius<=.035:
        raise RuntimeError("Foreman discarded stem does not fit below the pail rim")
    reach=max(p[2] for p in hand_positions)-min(p[2] for p in hand_positions)
    if reach<.27:raise RuntimeError("Foreman grumble lacks its visible raised-hand gesture")
    seated_pose(result,"SeatedIdle",0)
    feet={}
    for side in ("L","R"):
        points=evaluated_points(result,lambda p:p.bone=="foot."+side)
        feet[side]={"bounds_min":[round(min(p[i] for p in points),6) for i in range(3)],
                    "bounds_max":[round(max(p[i] for p in points),6) for i in range(3)]}
    base.reset_pose(rig)
    measured={"max_sole_error_m":round(max_ground,7),"max_seat_error_m":round(max_seat,7),
              "right_hand_height_range_m":round(reach,7),
              "carrot_mouth_max_error_m":round(max_bite_error,7),
              "carrot_anchor_max_error_m":round(max_anchor_error,7),
              "carrot_speech_min_distance_m":round(min_talking_clearance,7),
              "chewing_jaw_bone_travel_m":round(mouth_travel,7),
              "pocket_pickup_error_m":round(max_pickup_error,7),"throw_release_error_m":round(release_error,7),
              "throw_release_rotation_error_rad":round(release_rotation_error,7),"neutral_endpoint_error":round(neutral_error,7),
              "throw_mesh_transfer_error_m":round(transfer_mesh_error,7),"pocket_body_outside_m":round(pocket_body_outside,7),
              "thrown_stem_radius_m":round(thrown_radius,7),
              "max_bite_wrist_bend_deg":round(max_bend,4),
              "min_thumb_above_index_m":round(thumb_above_index,6),
              "min_thumb_rise_m":round(thumb_rise,6),
              "palm_grip":grip_report,
              "seated_foot_bounds":feet,
              "posed_bounds_min":[round(min(p[i] for p in pose_bounds),6) for i in range(3)],
              "posed_bounds_max":[round(max(p[i] for p in pose_bounds),6) for i in range(3)],
              "curve_signature":hashlib.sha256(json.dumps(tracks,separators=(",",":")).encode()).hexdigest()}
    return {"generator":Path(__file__).name,"version":ACTIONS_VERSION,"anatomy_standard":"NpcHumanV2",
            "bone_count":len(rig.data.bones),"fps":FPS,"root_motion":False,"clips":report,
            "bite_contract":{"raise":.4,"contact":1.3,"commit":BITE_COMMIT,"lowered":2.5,"chew_end":3.3},
            "discard_contract":{"release":1.0,"inside_bin":1.65,"duration":2.4},
            "take_contract":{"pickup":1.2,"withdrawn":2.0,"duration":2.4},
            "carrot_tip_anchor":"ANCHOR_ForemanCarrotTip","mouth_contact_anchor":"ANCHOR_ForemanBiteMouth","validation":measured}


def dialogue_face_visibility(result,enforce=True):
    """Measure the sculpted lips against skull, cheeks and chin."""
    face=next(p.obj for p in result.parts if p.obj.name=="GEO_FaceSurface")
    mesh=face.data;mesh.calc_loop_triangles();bpy.context.view_layer.update()
    vertices=[face.matrix_world@v.co for v in mesh.vertices]
    # In bind space measure against the moving jaw, not the interior of
    # the mouth itself. Keep the rim free throughout the entire spring travel.
    keys=mesh.shape_keys.key_blocks
    deformed=vertices[:]
    for name in CHIN_SHAPES:
        if keys[name].value:
            deformed=[face.matrix_world@v.co for v in keys[name].data]
    lower=[tuple(t.vertices) for t in mesh.loop_triangles
           if all(vertices[i].z < 1.519 for i in t.vertices)]
    skin=BVHTree.FromPolygons(deformed,lower,all_triangles=True)
    minimum=10;forward=1;samples=0;positions=[];mouth_center=None
    for triangle in mesh.loop_triangles:
        points=[vertices[i] for i in triangle.vertices]
        if not all(abs(p.x)<.039 and p.y<-.11 and 1.521 < p.z < 1.544 for p in points):
            continue
        normal=(points[1]-points[0]).cross(points[2]-points[0]).normalized()
        # Recesses and the projecting lip rims intentionally face each other.
        if -normal.y<.45:continue
        for first in range(5):
            for second in range(5-first):
                a,b=first/4,second/4
                point=points[0]*a+points[1]*b+points[2]*(1-a-b)
                positions.append(point)
                minimum=min(minimum,skin.find_nearest(point)[3])
                forward=min(forward,-normal.y)
                for yaw in (-35,-20,0,20,35):
                    direction=Vector((math.sin(math.radians(yaw)),-math.cos(math.radians(yaw)),0))
                    location,_,_,distance=skin.ray_cast(point+direction,-direction,2)
                    samples+=1
                    if location is not None:minimum=min(minimum,distance-1)
    mouth_center=min(positions,key=lambda point:(point-BITE_MOUTH).length)
    metrics={"mouth_skin_min_clearance_m":round(minimum,7),"mouth_min_forward_normal":round(forward,7),
             "mouth_visibility_rays":samples,"camera_yaw_range_degrees":[-35,35],
             "mouth_bite_anchor_gap_m":round((mouth_center-BITE_MOUTH).length,7),
             "mouth_bounds_source_min":[round(min(v[i] for v in positions),6) for i in range(3)],
             "mouth_bounds_source_max":[round(max(v[i] for v in positions),6) for i in range(3)]}
    if enforce and (samples<500 or minimum<.001 or forward<.45 or (mouth_center-BITE_MOUTH).length>.008):
        raise RuntimeError("Foreman mouth visibility/contact alignment failed: "+json.dumps(metrics))
    return metrics


def manifest(result,texture_hash):
    metrics=resident.measured(result)
    if len(result.rig.data.bones)!=31:raise RuntimeError("Foreman lost the canonical31 bones")
    coat=next(p for p in result.parts if p.obj.name=="CLO_ForemanBarrelCoat")
    vertices=[coat.obj.matrix_world@v.co for v in coat.obj.data.vertices]
    width=max(v.x for v in vertices)-min(v.x for v in vertices)
    depth=max(v.y for v in vertices)-min(v.y for v in vertices)
    # Measured original bind dimensions, before the facial sculpt. The
    # foreman keeps his broad cheeks, hanging second chin and barrel coat.
    def span(names, axis):
        values = [(p.obj.matrix_world @ v.co)[axis] for p in result.parts
                  if p.obj.name in names for v in p.obj.data.vertices]
        return max(values)-min(values)
    for label, actual, expected in (
            ("belly width", width, .720), ("belly depth", depth, .562),
            ("cheek width", span(CHIN_PARTS,0), .234),
            ("head including chin",span(CHIN_PARTS,2),.276333)):
        if abs(actual-expected) > .0001:
            raise RuntimeError(f"Foreman lost his original {label}: {actual}")
    face=next(p for p in result.parts if p.obj.name=="GEO_FaceSurface")
    uv=[loop.uv for loop in face.obj.data.uv_layers.active.data]
    if any(value<-.00001 or value>1.00001 for point in uv for value in point):
        raise RuntimeError("Foreman dialogue face UVs leave the local unit square")
    if any(p.obj.name.startswith("FACE_Foreman") for p in result.parts):
        raise RuntimeError("Static face overlays conceal the expressive face")
    return {"generator":Path(__file__).name,"version":VERSION,"role":"PortForeman","anatomy_standard":"NpcHumanV2",
            "coordinate_system":"Blender metres +Z up / -Y facing; import swaps YZ, placement resolves facing",
            "joint_surfaces":base.npc_joint_surfaces.joints.manifest(result),
            "height_scale":1.0,**metrics,"seat_top_m":SEAT_TOP,"coat_width_m":round(width,6),"coat_depth_m":round(depth,6),
            "anchor_seat_unity":[0,SEAT_TOP,.05],"atlas_sha256":texture_hash,
            "dialogue_face":{"renderer":"GEO_FaceSurface","shapes":list(face.obj.data.shape_keys.key_blocks.keys())[1:],
                             "base_tint":list(face.color),
                             "validation":dialogue_face_visibility(result)},
            "secondary_chin":validate_chin_shapes(result),
            "carrot_length_m":.238,"carrot_hand":"hand.L","carrot_tip_heights_from_grip_m":list(CARROT_TIPS),
            "palm_normal_source":list(PALM_NORMAL),"carrot_grip_offset_source":list(CARROT_GRIP-HAND_GRIP),
            "carrot_visible_parts":["FOOD_ForemanCarrotBite1","FOOD_ForemanCarrotBite2","FOOD_ForemanCarrotBite3","FOOD_ForemanCarrotStem","FOOD_ForemanCarrotGreens"],
            "thrown_stem_host":"MOVE_ForemanThrownStem","throw_release_anchor":"ANCHOR_ForemanThrowRelease",
            "pocket_anchor":"ANCHOR_ForemanPocket","bin_target_anchor":"ANCHOR_ForemanBinTarget",
            "bin_rim_height_m":.359,"bin_inside_target_source":list(BIN_TARGET),
            "parts":[{"name":p.obj.name,"bone":p.bone,"color":list(p.color)} for p in result.parts],
            "geometry_signature":resident.geometry_signature(result)}


def preview(result,path,texture,clip="SeatedIdle",seconds=0,grip_view=None):
    for obj in list(bpy.data.objects):
        if obj.name.startswith(("ForemanReviewCamera","ForemanReviewLight")):
            bpy.data.objects.remove(obj,do_unlink=True)
    mat=result.material;nodes=mat.node_tree.nodes;links=mat.node_tree.links
    shader=next(n for n in nodes if n.type=="BSDF_PRINCIPLED")
    info=nodes.new("ShaderNodeObjectInfo");image=nodes.new("ShaderNodeTexImage")
    image.image=bpy.data.images.load(str(texture),check_existing=True);image.interpolation="Closest"
    image.image.pack()
    mix=nodes.new("ShaderNodeMixRGB");mix.blend_type="MULTIPLY";mix.inputs[0].default_value=1
    links.new(info.outputs["Color"],mix.inputs[1]);links.new(image.outputs["Color"],mix.inputs[2]);links.new(mix.outputs[0],shader.inputs["Base Color"])
    shader.inputs["Roughness"].default_value=.85
    seated_pose(result,clip,seconds/duration(clip))
    for part in result.parts:part.obj.hide_render=not visible_part(part,clip,seconds)
    thrown=result.pivots["MOVE_ForemanThrownStem"];thrown.matrix_world=Matrix.Identity(4)
    if clip=="CarrotDiscard" and 1.0<=seconds<1.65:
        release=result.anchors["ANCHOR_ForemanThrowRelease"].matrix_world
        fraction=(seconds-1.0)/.65
        position=release.translation.lerp(BIN_TARGET,fraction)+Vector((0,0,.22*4*fraction*(1-fraction)))
        thrown.matrix_world=Matrix.Translation(position)@Matrix.Rotation(math.radians(150)*fraction,4,"X")@release.to_quaternion().to_matrix().to_4x4()
        for part in result.parts:
            if "Thrown" in part.obj.name:part.obj.hide_render=False
    scene=bpy.context.scene;scene.render.engine="CYCLES";scene.cycles.samples=16
    scene.render.resolution_x=720;scene.render.resolution_y=820;scene.render.resolution_percentage=100
    scene.world=bpy.data.worlds.new("ForemanReviewWorld");scene.world.color=(.20,.23,.22)
    for i,(position,power,size) in enumerate((((-3,-4,4),700,4),((3,-1,3),450,3),((0,3,4),600,3))):
        data=bpy.data.lights.new("ForemanReviewLight"+str(i),"AREA");data.energy=power;data.size=size
        light=bpy.data.objects.new(data.name,data);scene.collection.objects.link(light);light.location=position
        light.rotation_euler=(Vector((0,0,.70))-light.location).to_track_quat("-Z","Y").to_euler()
    camera_data=bpy.data.cameras.new("ForemanReviewCamera");camera=bpy.data.objects.new(camera_data.name,camera_data)
    scene.collection.objects.link(camera);camera.location=(2.0,-4.2,1.90)
    camera.rotation_euler=(Vector((0,-.06,.70))-camera.location).to_track_quat("-Z","Y").to_euler()
    camera_data.type="ORTHO";camera_data.ortho_scale=2.02;scene.camera=camera
    if grip_view is not None:
        hand=result.rig.pose.bones["hand.L"]
        deformation=hand.matrix.to_3x3()@hand.bone.matrix_local.to_3x3().inverted()
        contact=result.anchors["ANCHOR_ForemanStemGrip"].matrix_world.translation
        normal=(deformation@PALM_NORMAL).normalized()
        side=(deformation@Vector((1,0,0))).normalized()
        up=(deformation@Vector((0,0,1))).normalized()
        target=contact+up*.05
        camera.location=target+normal*(1 if grip_view=="palm" else .30)+side*(.22 if grip_view=="palm" else 1)+up*.22
        camera.rotation_euler=(target-camera.location).to_track_quat("-Z","Y").to_euler()
        camera_data.ortho_scale=.48
    scene.render.filepath=str(path);bpy.ops.render.render(write_still=True)
    thrown.matrix_world=Matrix.Identity(4)
    for part in result.parts:part.obj.hide_render=not visible_part(part,"SeatedIdle",0)
    base.reset_pose(result.rig)


def main():
    parser=argparse.ArgumentParser();parser.add_argument("--model-dir",type=Path,default=ROOT/"Assets/Resources/City/Port/Foreman")
    parser.add_argument("--source-dir",type=Path,default=ROOT/"ArtSource/City/Port/Foreman")
    parser.add_argument("--validate-only",action="store_true");parser.add_argument("--no-preview",action="store_true")
    parser.add_argument("--actions-only",action="store_true",help="Preserve the published passive model and atlas; replace only the animation bank and source scene.")
    parser.add_argument("--face-review-only",action="store_true",help="Only measure the curved dialogue face against surrounding skin; no assets are written.")
    args=parser.parse_args(sys.argv[sys.argv.index("--")+1:] if "--" in sys.argv else [])
    texture=args.model_dir/"PortForemanAtlas.png"
    texture_hash=atlas(texture,args.validate_only or args.actions_only or args.face_review_only)
    builder=ForemanBuilder();result=builder.build()
    if args.face_review_only:
        print(json.dumps(dialogue_face_visibility(result)),flush=True)
        print(json.dumps(validate_chin_shapes(result)),flush=True)
        return
    body=manifest(result,texture_hash)
    if args.actions_only and json.loads((args.model_dir/"PortForeman.json").read_text(encoding="utf-8"))!=body:
        raise RuntimeError("Actions-only publication would change the passive foreman model")
    if not args.validate_only and not args.actions_only:
        args.model_dir.mkdir(parents=True,exist_ok=True);args.source_dir.mkdir(parents=True,exist_ok=True)
        base.export_fbx(args.model_dir/"PortForeman.fbx",result)
        validate_exported_chin_shapes(args.model_dir/"PortForeman.fbx")
    actions=make_actions(result)
    if args.validate_only:
        for stem,payload in (("PortForemanActions",actions),) if args.actions_only else (("PortForeman",body),("PortForemanActions",actions)):
            if json.loads((args.model_dir/(stem+".json")).read_text(encoding="utf-8"))!=payload:
                raise RuntimeError("Foreman deterministic manifest differs: "+stem)
    else:
        for stem,payload in (("PortForemanActions",actions),) if args.actions_only else (("PortForeman",body),("PortForemanActions",actions)):
            (args.model_dir/(stem+".json")).write_text(json.dumps(payload,indent=2)+"\n",encoding="utf-8")
        base.export_animation_fbx(args.model_dir/"PortForemanActions.fbx",result)
        if not args.no_preview:
            preview(result,args.source_dir/"PortForeman.png",texture)
            preview(result,args.source_dir/"PortForemanEating.png",texture,"CarrotBite1",1.45)
            preview(result,args.source_dir/"PortForemanThirdBite.png",texture,"CarrotBite3",1.45)
            preview(result,args.source_dir/"PortForemanDiscard.png",texture,"CarrotDiscard",1.3)
            preview(result,args.source_dir/"PortForemanTake.png",texture,"CarrotTake",1.75)
            preview(result,args.source_dir/"PortForemanGrumble.png",texture,"SeatedGrumble",1.76)
            preview(result,args.source_dir/"PortForemanListen.png",texture,"SeatedListen",1.4)
            preview(result,args.source_dir/"PortForemanTalk.png",texture,"SeatedTalk",1.76)
            preview(result,args.source_dir/"PortForemanGrip.png",texture,grip_view="palm")
            preview(result,args.source_dir/"PortForemanGripSide.png",texture,grip_view="side")
        bpy.context.preferences.filepaths.save_version=0
        seated_pose(result,"SeatedIdle",0)
        bpy.ops.wm.save_as_mainfile(filepath=str(args.source_dir/"PortForeman.blend"),check_existing=False)
    result=ForemanBuilder().build();repeat=manifest(result,texture_hash);repeat_actions=make_actions(result)
    if body!=repeat or actions!=repeat_actions:raise RuntimeError("Foreman deterministic rebuild differs")
    print("PORT FOREMAN ART CONTRACT OK: canonical31 bones, stool/soles, three carrot contacts, clear face, pocket pickup, matched stem throw, raised-hand grumble",flush=True)
    print(json.dumps({"body":{k:body[k] for k in ("mesh_count","triangle_count","bounds_min","bounds_max","seat_top_m","coat_width_m","coat_depth_m")},"actions":actions["validation"]}),flush=True)


if __name__=="__main__":main()
