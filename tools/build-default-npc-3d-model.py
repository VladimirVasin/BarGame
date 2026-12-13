#!/usr/bin/env python3
"""The ordinary-worker-v1 body and its interchangeable civilian wardrobe.

The NpcHumanV2 bind rig is unchanged. This generator owns StationWorker only;
the village generator continues to own its other residents and action banks.
Run through run-blender.py; --validate-only reconstructs without publishing.
"""
from __future__ import annotations
import argparse
import hashlib
import importlib.util
import itertools
import json
import math
from pathlib import Path
import sys

import bpy
from mathutils import Matrix, Quaternion, Vector

sys.dont_write_bytecode = True
ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "tools"))
spec = importlib.util.spec_from_file_location("default_npc_resident", Path(__file__).with_name("build-village-residents-3d-model.py"))
resident = importlib.util.module_from_spec(spec)
sys.modules[spec.name] = resident
spec.loader.exec_module(resident)
base = resident.base
from player_3d_model_common import hex_to_linear_rgba
from atlas_kit import PixelCanvas, read_generated_png
import hand_bowl_grip
import default_npc_body
import character_tailoring as cuts
import default_npc_surfaces as surfaces

VERSION = "3.2.0"
HAND_SIZE_SCALE = 1.20
HAND_GIRTH_SCALE = .85
HAND_GRIP_SHAPE = "CylindricalGrip"
HAND_GRIP_WORLD_RADIUS = .022
HAND_GRIP_RADIUS = HAND_GRIP_WORLD_RADIUS / (1.78 / 1.75)
MODEL = "StationWorker"
ASSETS = ROOT / "Assets/Resources/VillageLife"
SOURCE = ROOT / "ArtSource/VillageLife"
HERO_BODY_SOURCE = SOURCE / "DefaultMaleAnatomy.blend"
HEIGHT_SCALE = 1.78 / 1.75
COLORS = {
    "skin": "AD8C74", "skin_shadow": "9C7B64", "white": "FFFFFF",
    "hair": "64625A", "hair_dark": "4A4841", "seam": "4C4D42",
    "shirt_everyday": "B5AD95", "shirt_work": "7A897E", "shirt_warm": "9A9682",
    "outer_everyday": "706657", "outer_work": "73796B", "outer_warm": "546966",
    "outer_cardigan": "716A62", "outer_coat": "555A55", "outer_overshirt": "7C7968",
    "ferryman_oilcloth": "343839", "ferryman_binding": "404344", "ferryman_lining": "292B2A",
    "outer_transit": "384E50", "transit_binding": "435759", "transit_cap": "303F41",
    "transit_crease": "303F42", "transit_tie": "80463E", "transit_button": "827358",
    "pants_everyday": "494B49", "pants_work": "67695C", "pants_warm": "595B54",
    "boots_everyday": "544639", "boots_work": "494739", "boots_warm": "4B443B",
    "sole": "34342D", "cap_everyday": "655F50", "cap_work": "686D62", "cap_warm": "767764",
    "trim": "858271", "button": "514C40", "scarf": "9D9479", "glove": "77694E", "apron": "8C8974",
}
SLOTS = ("shirt", "outerwear", "trousers", "boots", "headwear", "scarf", "gloves", "apron")
OUTFITS = ("everyday", "work", "warm")
EXTRA_OUTERWEAR = ("cardigan", "coat", "overshirt")
ITEM_FINISHES = {
    "shirt.everyday": "shirt", "shirt.work": "workShirt", "shirt.warm": "flannel",
    "outerwear.everyday": "vest", "outerwear.work": "workJacket", "outerwear.warm": "quilt",
    "outerwear.cardigan": "cardigan", "outerwear.coat": "woolCoat", "outerwear.overshirt": "overshirt",
    "outerwear.ferryman": "oilcloth", "outerwear.transit": "uniform",
    "trousers.everyday": "slacks", "trousers.work": "workTrousers", "trousers.warm": "winterTrousers",
    "boots.everyday": "shoe", "boots.work": "workBoot", "boots.warm": "winterBoot",
    "headwear.everyday": "cap", "headwear.work": "rib", "headwear.warm": "woolCoat",
    "headwear.parkKing": "woolCoat", "headwear.parkDisc": "cap",
    "scarf.parkChecks": "scarf", "scarf.parkSpots": "scarf",
    "headwear.transit": "uniform", "scarf.warm": "scarf", "gloves.work": "glove", "apron.work": "apron",
}
HAIR_COLORS = {"gray":"64625A", "brunette":"423023", "blond":"AE9668"}
HAIR_MASKS = {}


def digest(value):
    return hashlib.sha256(json.dumps(value, sort_keys=True, separators=(",", ":")).encode()).hexdigest()


def publish(path, data, verify):
    if verify:
        if not path.is_file() or path.read_bytes() != data:
            raise RuntimeError("Deterministic asset differs: " + str(path))
    else:
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_bytes(data)
    return hashlib.sha256(data).hexdigest()


def outward(geometry):
    vertices, faces = geometry
    vertices = [Vector(p) for p in vertices]
    volume = sum(vertices[f[0]].dot(vertices[f[i]].cross(vertices[f[i + 1]])) / 6
                 for f in faces for i in range(1, len(f) - 1))
    return vertices, [tuple(reversed(f)) for f in faces] if volume < 0 else faces


def tube(points, radii, sides=12, depth=1.):
    """Continuous cross-sections through an elbow/knee, with rounded profiles."""
    points = [Vector(p) for p in points]
    vertices = []
    for i, (p, radius) in enumerate(zip(points, radii)):
        direction = (points[min(i + 1, len(points) - 1)] - points[max(0, i - 1)]).normalized()
        across = (Vector((0, 1, 0)) - direction * direction.y).normalized()
        normal = direction.cross(across).normalized()
        for j in range(sides):
            a = j * math.tau / sides
            vertices.append(p + across * math.cos(a) * radius * depth + normal * math.sin(a) * radius)
    faces = [tuple(reversed(range(sides)))]
    faces += [(r*sides+j, r*sides+(j+1)%sides, (r+1)*sides+(j+1)%sides, (r+1)*sides+j)
              for r in range(len(points)-1) for j in range(sides)]
    faces.append(tuple((len(points)-1)*sides+j for j in range(sides)))
    return outward((vertices, faces))


def cloth_panel(geometry, thickness=.002):
    """Real front, back and bound edges for a thin sewn cloth panel."""
    vertices,faces=outward(geometry);normals=[Vector() for _ in vertices];edges={}
    for face in faces:
        normal=(vertices[face[1]]-vertices[face[0]]).cross(vertices[face[2]]-vertices[face[0]])
        for i in face:normals[i]+=normal
        for a,b in zip(face,face[1:]+face[:1]):
            key=tuple(sorted((a,b)));edges.setdefault(key,[]).append((a,b))
    count=len(vertices)
    inside=[v-n.normalized()*thickness for v,n in zip(vertices,normals)]
    output=list(faces)+[tuple(i+count for i in reversed(face)) for face in faces]
    for occurrences in edges.values():
        if len(occurrences)==1:
            a,b=occurrences[0];output.append((a,a+count,b+count,b))
    return outward((vertices+inside,output))


def atlas(path, verify, face_index=0, hair_id="gray"):
    c = surfaces.albedo()
    # A 128 px face: an ordinary older worker, quiet eyes, receding grey hair,
    # fuller cheek and blunt nose. No hero hair, scar, tattoo, slogan or symbol.
    f=PixelCanvas(128,128);hair=PixelCanvas(128,128)
    skin=(173,140,116)
    for y in range(128):
        for x in range(128):
            edge = math.sin(x / 127 * math.pi) * math.sin(y / 127 * math.pi)
            cheek = math.exp(-((abs(x - 64) - 29) / 18)**2 - ((y - 82) / 17)**2)
            temple = math.exp(-((abs(x - 64) - 44) / 15)**2 - ((y - 54) / 23)**2)
            light = 7 * math.exp(-((x - 54) / 37)**2 - ((y - 45) / 38)**2) + 4 * cheek
            eye = (39,40,42,40,38,39)[face_index]
            age = (1., .52, .76, 1.3, .83, .67)[face_index]
            socket = math.exp(-((abs(x-64)-(64-eye))/14)**2-((y-59)/9)**2)
            hollow = math.exp(-((abs(x-64)-36)/10)**2-((y-89)/14)**2)
            light += 5 * math.exp(-((abs(x-64)-24)/14)**2-((y-70)/4)**2)
            shade = 8 * temple + 8 * math.exp(-((y - 116) / 12)**2) + (9+age*6)*socket + age*11*hollow
            grain = ((x * 17 + y * 7) % 23 == 0) - ((x * 3 + y * 13) % 19 == 0)
            f.put(x, y, tuple(round(v + edge * (light - shade + grain + warmth*cheek)) for v,warmth in zip(skin,(7,0,-1))) + (255,))
    for y in ((27,32) if face_index != 3 else (24,29,34)):
        f.line(43,y,84,y-1,(158,126,103,255))
    transit=face_index >= 4
    eye_centres=((41,87),(40,88),(42,86),(40,88),(38,89),(39,88))[face_index]
    eye_skin=bytes(f.pixels) if transit else None
    for side,cx in enumerate(eye_centres):
        y=57+side
        brow=((94,87,71,255),(100,87,67,255),(81,75,65,255),(107,106,94,255),
              (88,83,70,255),(83,79,66,255))[face_index]
        arch=(2,4,0,3,2,4)[face_index];thickness=(2,1,3,2,2,2)[face_index]
        reach=3 if transit else 0
        hair.line(cx-12-reach,47+side,cx-1,47-arch+side,brow,thickness)
        hair.line(cx-1,47-arch+side,cx+10+reach,47+side,brow,thickness)
        eye_height=(3,3,2,2,4,3)[face_index];eye_width=(9,8,10,9,16,15)[face_index]
        f.ellipse(cx,y,eye_width,eye_height,(199,190,159,255) if transit else (175,167,143,255))
        iris=((99,112,100,255),(110,92,64,255),(90,103,104,255),(119,123,106,255),
              (76,91,81,255),(90,84,66,255))[face_index]
        f.ellipse(cx,y,3,eye_height,iris);f.line(cx,y-eye_height+1,cx,y+eye_height-1,(48,57,49,255))
        f.put(cx-1,y-1,(196,191,164,255))
        f.line(cx-10,y-3,cx+9,y-2,(113,91,73,255))
        f.line(cx-9,y+7,cx+8,y+6,(148,115,93,255))
        f.line(cx-8,y+10,cx+7,y+9,(163,129,105,255))
        sx=-1 if side==0 else 1
        f.line(cx+sx*12,y+3,cx+sx*16,y+6,(155,120,95,255))
        if transit:
            f.line(cx-15,y-2,cx-6,y-4,(107,82,67,255))
            f.line(cx-6,y-4,cx+10,y-3,(107,82,67,255))
            f.line(cx-14,y+6,cx+11,y+7,(141,109,85,255))
            f.line(cx+sx*14,y+2,cx+sx*20,y+5,(148,115,91,255))
    bridge, width, tip, lip = ((63,10,80,15),(65,8,82,17),(64,11,79,14),
                               (63,10,80,17),(64,9,83,16),(65,8,79,14))[face_index]
    f.line(bridge-4,61,bridge-width+2,tip-2,(148,110,86,255))
    f.line(bridge+4,61,bridge+width-2,tip-2,(184,150,122,255))
    f.ellipse(bridge,tip,width,5,(172,127,103,255))
    for sign in (-1,1):
        f.line(bridge+sign*width,tip+1,bridge+sign*(width-4),tip+3,(108,75,60,255))
    f.line(bridge-4,tip-3,bridge+3,tip-3,(193,155,121,255))
    f.line(50,84,46,95,(154,118,94,255));f.line(78,84,82,96,(154,118,94,255))
    f.line(64-lip,100,65,101 if face_index!=1 else 100,(113,76,58,255));f.line(65,101 if face_index!=1 else 100,64+lip,99 if face_index!=3 else 101,(113,76,58,255))
    f.line(55,104,74,104,(170,117,94,255));f.line(57,111,74,110,(154,120,94,255))
    for y in range(99,124):
        for x in range(26,103):
            if (x*7+y*17)%31==0: hair.put(x,y,(145,126,105,255))
    if face_index==1:
        # Fine brown-grey moustache, narrower eyes and a clean chin.
        for x in range(45,84):
            centre=64;top=90+int(abs(x-centre)/12);bottom=96+int(abs(x-centre)/15)
            for y in range(top,bottom):
                if abs(x-64)>2:hair.put(x,y,(106+(x+y)%11,94+(x+y)%10,74+(x+y)%8,255))
        hair.line(45,96,49,94,(115,98,78,255));hair.line(79,94,83,96,(115,98,78,255))
    elif face_index==2:
        # Short, uneven greying beard belongs to an ordinary worker. The
        # lip and cheek notches stay readable rather than a painted mask.
        for y in range(84,126):
            for x in range(24,105):
                edge=84+round(19*math.exp(-((x-64)/23)**2))+(x*7)%3
                if y>=edge and not (49<x<82 and 97<y<105):
                    n=(x*7+y*11)%13 + round(5*math.cos(.88*x+.27*y))
                    hair.put(x,y,(110+n,103+n,87+n,255))
        for x in range(47,82):
            for y in range(91,96):
                if abs(x-64)>2:hair.put(x,y,(94+(x+y)%12,90+(x+y)%12,78+(x+y)%12,255))
    elif face_index==3:
        # Weathered clean-shaven face: paler brows, fine crow's feet and a
        # blunt reddish nose, with no scars or narrative marks.
        f.ellipse(64,80,8,3,(175,123,101,255))
        for side,cx in enumerate(eye_centres):
            sign=-1 if side==0 else 1
            for offset in (0,4,8):f.line(cx+sign*11,60+offset,cx+sign*18,63+offset,(155,120,98,255))
        f.line(38,86,34,99,(153,119,96,255));f.line(91,86,95,99,(153,119,96,255))
        f.line(48,106,45,113,(152,116,94,255));f.line(83,105,86,113,(152,116,94,255))
    elif face_index==5:
        for x in range(47,83):
            if abs(x-64)>2:
                hair.line(x,91+abs(x-64)//11,x,94+abs(x-64)//12,(115,101,83,255))
    # Only explicitly authored hair pixels take the hair palette. Skin,
    # freckles/creases, eye colour and every textile pixel stay identical.
    tint=tuple(int(HAIR_COLORS[hair_id][i:i+2],16) for i in (0,2,4))
    mask=[]
    for i in range(128*128):
        offset=i*4
        if not hair.pixels[offset+3]:continue
        rgb=tuple(hair.pixels[offset:offset+3]);mask.append(i)
        if hair_id!="gray":
            shade=(rgb[0]*.2126+rgb[1]*.7152+rgb[2]*.0722)/98
            rgb=tuple(max(20,min(220,round(v*shade))) for v in tint)
        f.put(i%128,i//128,rgb+(255,))
    HAIR_MASKS[face_index]=set(mask)
    for y in range(128):
        offset=((384+y)*512+384)*4
        c.pixels[offset:offset+512]=f.pixels[y*512:(y+1)*512]
    if transit:
        # Same face and hair palette. Only the actual eyelid area differs.
        for side,cx in enumerate(eye_centres):
            cy=57+side
            for y in range(cy-5,cy+5):
                start=(y*128+cx-17)*4
                f.pixels[start:start+35*4]=eye_skin[start:start+35*4]
            f.line(cx-14,cy+1,cx-4,cy+3,(111,86,69,255))
            f.line(cx-4,cy+3,cx+12,cy+1,(111,86,69,255))
        for y in range(128):
            offset=((384+y)*512+256)*4
            c.pixels[offset:offset+512]=f.pixels[y*512:(y+1)*512]
    return publish(path,c.png_bytes(),verify)


class WorkerBuilder(base.PedestrianBuilder):
    def __init__(self):
        super().__init__(None)
        self.items=[]
        self.active_item=None
        self.hand_grip_frames=[]
        self.hand_grip_segments=[]
        self.hand_bowl_frames=[]
        self.hand_bowl_segments=[]

    def remap_geometry_point(self,point,bone_name,role,name):
        return Vector(point)

    def add(self,name,geometry,bone,color,role="clothing",smooth=True):
        obj=self.add_part(name,outward(geometry),bone,role,color)
        for p in obj.data.polygons: p.use_smooth=smooth and len(p.vertices)==4
        if self.active_item:
            self.active_item["renderers"].append(name)
            obj["bp_wardrobe_item"]=self.active_item["id"]
        return obj

    def item(self,item_id,covered=()):
        item={"id":item_id,"slot":item_id.split(".")[0],"renderers":[],"covered_renderers":list(covered)}
        self.items.append(item);self.active_item=item
        return item

    def contact(self,name,bone,point):
        anchor=bpy.data.objects.new(name,None)
        self.result.export_collection.objects.link(anchor)
        anchor.parent=self.result.rig;anchor.parent_type="BONE";anchor.parent_bone=bone
        bpy.context.view_layer.update()
        anchor.matrix_world=Matrix.Translation(point)
        self.result.anchors[name]=anchor

    def weights(self,obj,assignments):
        for group in list(obj.vertex_groups): obj.vertex_groups.remove(group)
        names=sorted({name for assignment in assignments for name in assignment})
        groups={n:obj.vertex_groups.new(name=n) for n in names}
        for i,assignment in enumerate(assignments):
            total=sum(assignment.values())
            for name,w in assignment.items():
                if w>0: groups[name].add([i],w/total,"REPLACE")

    @staticmethod
    def trunk_weight(z):
        if z < 1.10:
            t=max(0,min(1,(z-.94)/.16));return {"pelvis":1-t,"spine":t}
        t=max(0,min(1,(z-1.10)/.22));return {"spine":1-t,"chest":t}

    def trunk(self,name,rows,color,role="clothing",sides=20):
        tailored = name.startswith("CLO_") and name.endswith("Body")
        if tailored:
            rows=cuts.stations(rows,(.975,1.076,1.102,1.145,1.179,1.265,1.348))
        geometry=base.make_vertical_shell(rows,sides)
        if tailored:
            ease=.72 if "Shirt" in name else 1.14 if "cardigan" in name else 1.
            geometry=([cuts.panel(Vector(p),ease) for p in geometry[0]],geometry[1])
        obj=self.add(name,geometry,"chest",color,role)
        self.weights(obj,[self.trunk_weight(v.co.z+obj.location.z) for v in obj.data.vertices])
        return obj

    def arm(self,name,side,radii,color,role="clothing",sides=12):
        upper="upper_arm."+side;lower="forearm."+side
        a=Vector(base.BONE_BY_NAME[upper].head);b=Vector(base.BONE_BY_NAME[lower].head);c=Vector(base.BONE_BY_NAME[lower].tail)
        points=[a.lerp(b,t) for t in (-.08,.07,.37,.76,1.)]+[b.lerp(c,t) for t in (.22,.53,.82,1.)]
        # A sewn shoulder is a rounded dome recessed into the torso. Starting
        # a full-radius cylinder at the shoulder produces pointed epaulettes
        # as soon as the A-pose arms hang down.
        # The last two stations turn over the wrist into a rolled edge.
        # Padded sleeves keep more ease above the fold than shirts.
        padded = any(label in name for label in ("Outer_warm", "Ferryman", "Outer_coat"))
        shoulder_fit = .93 if "Outer_work" in name else .98
        radii = (radii[0] * .15, radii[1] * .64, radii[2] * shoulder_fit, *radii[3:6],
                 radii[6] * (1.045 if padded else .99), radii[7] * .95, radii[8] * 1.025)
        # Extra stations preserve every original elbow weight and shoulder loop.
        samples=(0,1,2,2.5,3,3.45,3.75,4,4.45,5,6,6.65,7,7.32,7.57,8)
        centres=[]; profile=[]
        for row in samples:
            k=min(7,int(row)); blend=row-k
            centres.append(points[k].lerp(points[k+1],blend))
            profile.append(radii[k]*(1-blend)+radii[k+1]*blend)
        vertices,faces=tube(centres,profile,sides,.91)
        cuts.sleeve(vertices,sides,7,.7 if "Shirt" in name else 1.13 if padded else 1.)
        obj=self.add(name,(vertices,faces),upper,color,role)
        assignments=[]
        for i in samples:
            lower_weight=max(0,min(1,(i-3)/2))
            chest_weight=.30 if i==0 else .12 if i==1 else 0
            assignments.extend([{upper:(1-lower_weight)*(1-chest_weight),lower:lower_weight,"chest":chest_weight}]*sides)
        self.weights(obj,assignments)
        # Fit the sewn shoulder in its working hanging pose, then inverse
        # skin it back into the unchanged shared bind frame. Contacts and
        # bone matrices remain identical; only the garment's upper dome fits.
        rig=self.result.rig;base.reset_pose(rig);base.apply_pose(rig,base.CITIZEN_HANGING_ARMS);bpy.context.view_layer.update()
        matrices={n:rig.pose.bones[n].matrix@rig.data.bones[n].matrix_local.inverted() for n in (upper,lower,"chest")}
        sign=1 if side=="L" else -1
        for vertex,assignment in zip(obj.data.vertices,assignments):
            row=vertex.index//sides
            if row>2:continue
            matrix=sum((matrices[n]*w for n,w in assignment.items()),Matrix(((0,0,0,0),)*4))
            target=matrix@(vertex.co+obj.location)
            amount=(1.,.65,.20)[row]
            target.x=target.x*(1-.35*amount)+sign*.192*(.35*amount)
            target.z-=.035*amount+.009*cuts.fade((abs(target.x)-.188)/.068)*(.92 if row==1 else .51)
            vertex.co=matrix.inverted()@target-obj.location
        base.reset_pose(rig);bpy.context.view_layer.update()
        return obj

    def hands(self,gloves=False):
        for side,sign in (("L",1),("R",-1)):
            bone="hand."+side;a=Vector(base.BONE_BY_NAME[bone].head);end=Vector(base.BONE_BY_NAME[bone].tail)
            direction=(end-a).normalized();across=(Vector((0,1,0))-direction*direction.y).normalized()
            normal=direction.cross(across).normalized()*-sign
            # Match the production hero's local hand basis. The thumb is on
            # the forward edge of the palm, never an outward second finger.
            factor=1.11 if gloves else 1.
            prefix="CLO_Glove" if gloves else "GEO_Hand"
            color="glove" if gloves else "skin"
            centre=a+direction*.063+normal*.030
            bowls=[(name,world_radius/(1.78/1.75),
                    a+direction*.063+normal*((world_radius+.008)/(1.78/1.75)))
                   for name,world_radius in hand_bowl_grip.VARIANTS]
            if not gloves:
                anchors={}
                for label,point in (("Centre",centre),("Axis",centre-across*.05),("Palm",centre+normal*.05)):
                    name="ANCHOR_HandGrip"+label+"."+side
                    anchor=bpy.data.objects.new(name,None);self.result.export_collection.objects.link(anchor)
                    anchor.parent=self.result.rig;anchor.parent_type="BONE";anchor.parent_bone=bone
                    bpy.context.view_layer.update();anchor.matrix_world=Matrix.Translation(point)
                    self.result.anchors[name]=anchor;anchors[label.lower()+"_anchor"]=name
                self.hand_grip_frames.append({"side":side,"bone":bone,**anchors,
                    "source_centre":list(centre),"source_axis":list(-across),"source_palm":list(normal)})
                for shape_name,radius,bowl_centre in bowls:
                    anchors={}
                    for label,point in (("Centre",bowl_centre),("Axis",bowl_centre-across*.05),("Palm",bowl_centre+normal*.05)):
                        name="ANCHOR_"+shape_name+label+"."+side
                        anchor=bpy.data.objects.new(name,None);self.result.export_collection.objects.link(anchor)
                        anchor.parent=self.result.rig;anchor.parent_type="BONE";anchor.parent_bone=bone
                        bpy.context.view_layer.update();anchor.matrix_world=Matrix.Translation(point)
                        self.result.anchors[name]=anchor;anchors[label.lower()+"_anchor"]=name
                    self.hand_bowl_frames.append({"shape_name":shape_name,"source_cylinder_radius_m":radius,
                        "side":side,"bone":bone,**anchors,"source_centre":list(bowl_centre),
                        "source_axis":list(-across),"source_palm":list(normal)})
            def shape(obj,closed,name=HAND_GRIP_SHAPE):
                if obj.data.shape_keys is None:obj.shape_key_add(name="Basis")
                key=obj.shape_key_add(name=name)
                for vertex,point in zip(key.data,closed):vertex.co=point-obj.location
                key.value=0.
            def local(along,x,z):
                # Enlarge the visible palm/fingers around the fixed wrist,
                # preserving the first ring at the sleeve and blending into
                # the larger hand. Rig, grips and animation frames do not move.
                blend=max(0,min(1,along/.030))
                size=1+(HAND_SIZE_SCALE-1)*blend
                depth=1+(HAND_GIRTH_SCALE-1)*blend
                return a+(direction*along+across*x+normal*z*depth)*size
            stations=((-.011,.021,.013),(.013,.030,.017),(.043,.034,.019),(.063,.027,.015))
            vertices=[];faces=[];n=10
            for along,width,depth in stations:
                for j in range(n):
                    angle=j*math.tau/n;vertices.append(local(along,width*factor*math.cos(angle),depth*factor*math.sin(angle)))
            faces=[tuple(reversed(range(n)))]+[(r*n+j,r*n+(j+1)%n,(r+1)*n+(j+1)%n,(r+1)*n+j) for r in range(3) for j in range(n)]
            faces.append(tuple(30+j for j in range(n)))
            palm=self.add(prefix+"Palm."+side,(vertices,faces),bone,color,"clothing" if gloves else "body")
            # The distal palm cups behind the rim. Its wrist rings and back
            # surface stay put; the contact face is a tangent to the cylinder.
            closed=[]
            for point in vertices:
                along=(point-a).dot(direction);depth=(point-a).dot(normal)
                inset=max(0,depth-(.030-HAND_GRIP_RADIUS-.001)) if along>.038 else 0
                closed.append(point-normal*inset)
            shape(palm,closed)
            for shape_name,radius,bowl_centre in bowls:
                closed=[]
                tangent=(bowl_centre-a).dot(normal)-radius-.001
                for point in vertices:
                    along=(point-a).dot(direction);depth=(point-a).dot(normal)
                    inset=max(0,depth-tangent) if along>.038 else 0
                    closed.append(point-normal*inset)
                shape(palm,closed,shape_name)
            for i,(offset,length,radius) in enumerate(((-.023,.035,.0088),(-.007,.044,.0093),(.009,.041,.0088),(.024,.032,.0078))):
                points=[local(.055,offset,0),local(.065+length*.35,offset,.002),local(.055+length,offset,.005)]
                if not gloves and i==0 and side=="R":
                    self.contact("ANCHOR_IndexOpenTip.R",bone,points[-1])
                radii=tuple(radius*f*factor*HAND_SIZE_SCALE*HAND_GIRTH_SCALE for f in (1,.96,.70))
                obj=self.add(prefix+"Finger"+str(i)+"."+side,tube(points,radii,7,.9),bone,color,"clothing" if gloves else "body_detail")
                # Preserve both phalanx lengths. Moving the already buried
                # knuckle to the palm edge permits a real wrap without claws.
                ring_radius=HAND_GRIP_RADIUS+radii[0]+.003
                angles=[math.radians(30)]
                for p,q in zip(points,points[1:]):
                    angles.append(angles[-1]+2*math.asin((q-p).length/(2*ring_radius)))
                closed_points=[centre+across*(offset*HAND_SIZE_SCALE)+direction*(ring_radius*math.sin(t))-normal*(ring_radius*math.cos(t)) for t in angles]
                shape(obj,tube(closed_points,radii,7,.9)[0])
                self.hand_grip_segments.append((obj.name,points,closed_points,radii,7))
                for shape_name,radius,bowl_centre in bowls:
                    closed_points=hand_bowl_grip.finger_centres(points,bowl_centre,direction,normal,radius,radii[0])
                    shape(obj,tube(closed_points,radii,7,.9)[0],shape_name)
                    self.hand_bowl_segments.append((shape_name,obj.name,points,closed_points,radii,7))
            points=[local(.018,-.023,0),local(.037,-.037,.002),local(.056,-.041,.004)]
            radii=tuple(r*factor*HAND_SIZE_SCALE*HAND_GIRTH_SCALE for r in (.014,.013,.009))
            obj=self.add(prefix+"Thumb."+side,tube(points,radii,8,.82),bone,color,"clothing" if gloves else "body_detail")
            closed_points=[points[0]]
            for index,(along,width,depth) in enumerate(((.026,-.040,.020),(.033,-.041,.044))):
                wanted=a+direction*along+across*width+normal*depth
                closed_points.append(closed_points[-1]+(wanted-closed_points[-1]).normalized()*(points[index+1]-points[index]).length)
            shape(obj,tube(closed_points,radii,8,.82)[0])
            self.hand_grip_segments.append((obj.name,points,closed_points,radii,8))
            for shape_name,radius,bowl_centre in bowls:
                closed_points=hand_bowl_grip.thumb_centres(points,bowl_centre,direction,normal,radius,radii[-1])
                shape(obj,tube(closed_points,radii,8,.82)[0],shape_name)
                self.hand_bowl_segments.append((shape_name,obj.name,points,closed_points,radii,8))

    def head(self):
        # A single adjoining face/back surface, not floating eyes on a skull.
        rows=((1.465,.035,.044,-.021),(1.486,.056,.060,-.024),(1.512,.076,.074,-.025),
              (1.541,.092,.084,-.026),(1.570,.102,.093,-.025),(1.598,.105,.095,-.023),
              (1.625,.104,.094,-.020),(1.654,.101,.091,-.015),(1.684,.093,.082,-.008),
              (1.710,.074,.067,-.001),(1.728,.042,.039,.003),(1.735,.005,.006,.005))
        def surface(angles,face):
            vertices=[]
            for r,(z,rx,ry,cy) in enumerate(rows):
                for angle in angles:
                    x=rx*math.sin(angle);y=cy-ry*math.cos(angle)
                    if face:
                        nose=(.004,.002,.008,.023,.029,.017,.004,0,0,0,0,0)[r]
                        y-=nose*max(0,1-abs(math.sin(angle))/.38)**1.5
                        if r in (3,4): y-=.005*math.exp(-((abs(x)-.055)/.025)**2)
                    vertices.append((x,y,z))
            n=len(angles);faces=[(r*n+j,r*n+j+1,(r+1)*n+j+1,(r+1)*n+j) for r in range(len(rows)-1) for j in range(n-1)]
            return vertices,faces
        face_angles=[math.radians(-72+i*144/12) for i in range(13)]
        rear_angles=[math.radians(72+i*216/14) for i in range(15)]
        face=self.add("GEO_FaceSurface",surface(face_angles,True),"head","white","facial_atlas")
        uv=face.data.uv_layers.new(name="UVMap")
        for loop in face.data.loops:
            row=loop.vertex_index//13;col=loop.vertex_index%13
            # Face painting has a rectangular forehead-to-chin layout. The
            # tiny cranial cap above its top fades into scalp instead.
            height=(rows[row][0]-rows[0][0])/(rows[-1][0]-rows[0][0])
            uv.data[loop.index].uv=((385+col/12*126)/512,(1+height*126)/512)
        rear=self.add("GEO_Head",surface(rear_angles,False),"head","skin","body")
        # The face and rear skull share positions and boundary normals. They
        # are separate renderers only for appearance ownership, not two shells
        # whose lighting makes a visible glued-on face seam.
        for obj,count in ((face,13),(rear,15)):
            normals=[]
            for vertex in obj.data.vertices:
                row=vertex.index//count;column=vertex.index%count
                if obj==rear or column in (0,count-1):
                    point=vertex.co+obj.location;z,rx,ry,cy=rows[row]
                    normals.append(Vector((point.x/max(.005,rx),(point.y-cy)/max(.005,ry),(z-1.602)/.15)).normalized())
                else:normals.append(vertex.normal.copy())
            obj.data.normals_split_custom_set_from_vertices(normals)
        self.trunk("GEO_Neck", ((1.387,.085,.068,-.002), (1.417,.073,.063,-.010),
                  (1.447,.061,.055,-.016), (1.471,.061,.054,-.020),
                  (1.50,.055,.054,-.022)), "skin", "body", 16)
        neck=bpy.data.objects["GEO_Neck"]
        self.weights(neck,[{"neck":max(0,min(1,(v.co.z+neck.location.z-1.41)/.05)),"chest":1-max(0,min(1,(v.co.z+neck.location.z-1.41)/.05))} for v in neck.data.vertices])
        for side,sign in (("L",1),("R",-1)):
            self.add("GEO_Ear."+side,base.make_ellipsoid((sign*.105,-.001,1.598),(.020,.022,.037),10,6),"head","skin","body_detail")
            self.add("GEO_EarFold."+side,tube(((sign*.116,-.018,1.618),(sign*.120,-.023,1.606),(sign*.119,-.021,1.588)),(.003,.005,.003),6),"head","skin_shadow","body_detail")
        # Cropped greying hair has receding temples and a shaped back edge.
        angles=[math.radians(68+i*224/18) for i in range(19)]
        vertices=[]
        for r in range(5):
            t=r/4
            for angle in angles:
                lower=1.564+.052*abs(math.cos(angle))+.005*math.sin(7*angle+.4);z=lower+(1.727-lower)*t
                lo,hi=next((lo,hi) for lo,hi in zip(rows,rows[1:]) if lo[0]<=z<=hi[0])
                s=(z-lo[0])/(hi[0]-lo[0]);rx=lo[1]+(hi[1]-lo[1])*s+.004;ry=lo[2]+(hi[2]-lo[2])*s+.004;cy=lo[3]+(hi[3]-lo[3])*s
                lock = (.003 * math.sin(6 * angle - t * 1.9) + .001*math.cos(9*angle)) * math.sin(math.pi * t)
                vertices.append(((rx + lock) * math.sin(angle), cy - (ry + lock) * math.cos(angle), z))
        faces=[(r*19+j,r*19+j+1,(r+1)*19+j+1,(r+1)*19+j) for r in range(4) for j in range(18)]
        self.add("HAIR_Sides",(vertices,faces),"head","hair","hair")
        crown = self.add("HAIR_Crown",base.make_ellipsoid((0,.015,1.704),(.082,.079,.034),20,6),"head","hair","hair")
        for v in crown.data.vertices:
            x,y,z = v.co+crown.location
            a = math.atan2(y-.015,x)
            sweep = math.sin(7*a+30*(z-1.69))*cuts.fade(math.hypot(x,y-.015)/.058)
            v.co.z += .003*sweep + .034*x
            v.co.y -= (.006+.003*sweep)*cuts.fade(-y/.05)
        crown.data.update()

    def trousers(self,outfit=None):
        """Joined legs, crotch and waist; separately covered lower cuffs."""
        skin=outfit is None;prefix="GEO_Legs" if skin else "CLO_Trousers_"+outfit
        color="skin" if skin else "pants_"+outfit
        factor=.82 if skin else 1. if outfit=="everyday" else 1.045 if outfit=="work" else 1.065
        taper, crease = {None: (1., 0.), "everyday": (.92, .0045),
                        "work": (1., .0035), "warm": (1.06, .002)}[outfit]
        sides=16;vertices=[];faces=[];assignments=[];tops={}
        stations=((.255,.096,.053,.061),(.35,.094,.060,.068),(.47,.091,.052,.060),(.55,.089,.059,.067),
                  (.65,.09,.075,.082),(.77,.093,.088,.097),(.865,.094,.090,.100))
        stations=cuts.stations(stations,(.290,.391,.422,.453,.493,.531,.583,.71,.739))
        for side,sign in (("L",1),("R",-1)):
            start=len(vertices);cy=-.005 if side=="L" else .013
            for z,cx,rx,ry in stations:
                leg_fit = 1. + (taper - 1.) * max(0., 1. - abs(z - .45) / .195)
                for j in range(sides):
                    angle=j*math.tau/sides
                    front = max(0., -math.sin(angle))**7
                    fold = crease * front * math.sin((z - .255) / .045)
                    slack=cuts.leg(z,angle,sign,factor)*cuts.fade((z-.255)/.048)
                    if outfit=="work" and .395<z<.572: slack*=1-front**.25
                    vertices.append((sign*cx+(rx*factor*leg_fit+slack)*math.cos(angle),
                                     cy+(ry*factor+slack)*math.sin(angle)-fold,z))
                    knee=max(0,min(1,(z-.43)/.12));hip=max(0,min(1,(z-.77)/.17))
                    assignments.append({"shin."+side:1-knee,"thigh."+side:knee*(1-hip),"pelvis":knee*hip})
            for r in range(len(stations)-1):
                for j in range(sides):
                    a=start+r*sides+j;b=start+r*sides+(j+1)%sides;faces.append((a,b,b+sides,a+sides))
            faces.append(tuple(reversed([start+j for j in range(sides)])))
            tops[side]=[start+(len(stations)-1)*sides+j for j in range(sides)]
        # Outer arcs traverse both legs; the remaining inside arcs make a
        # genuine crotch bridge, with no floating rectangular pelvis cover.
        boundary=[tops["L"][j%sides] for j in range(10,23)]+[tops["R"][j%sides] for j in range(2,15)]
        li=[tops["L"][j] for j in range(6,11)];ri=[tops["R"][j%sides] for j in range(18,13,-1)]
        for j in range(4): faces.append((li[j],li[j+1],ri[j+1],ri[j]))
        previous=boundary
        angles=[math.atan2((vertices[i][1]-.004)/.105,vertices[i][0]/.185) for i in boundary]
        for z,rx,ry in ((.915,.18,.11),(.965,.174,.109),(1.005,.167,.102)):
            ring=[]
            for angle in angles:
                ring.append(len(vertices));vertices.append((rx*factor*math.cos(angle),.004+ry*factor*math.sin(angle),z));assignments.append({"pelvis":1.})
            for i in range(len(ring)):
                j=(i+1)%len(ring);faces.append((previous[i],previous[j],ring[j],ring[i]))
            previous=ring
        faces.append(tuple(previous))
        obj=self.add(prefix+"Upper",(vertices,faces),"pelvis",color,"body" if skin else "clothing")
        self.weights(obj,assignments)
        for side,sign in (("L",1),("R",-1)):
            cy=-.005 if side=="L" else .013
            rows=((.11,.096,.045,.055),(.166,.096,.048,.057),(.188,.096,.056,.064),(.210,.096,.051,.057),(.231,.096,.055,.063),(.255,.096,.053,.061))
            geo=base.make_vertical_shell(tuple((z,rx*factor,ry*factor,cy) for z,cx,rx,ry in rows),16)
            geo=([(x+sign*.096,y,z) for x,y,z in geo[0]],geo[1])
            self.add(prefix+"Lower."+side,geo,"shin."+side,color,"body" if skin else "clothing")
        if skin:return
        self.add(prefix+"Waistband",base.make_vertical_shell(((.981,.17*factor,.106*factor,.004),(1.009,.168*factor,.105*factor,.004)),20),"pelvis","seam")
        # Different civilian cuts also carry different construction: pressed
        # everyday fronts, reinforced work knees and side cargo pockets.
        if outfit=="everyday":
            for side,sign in (("L",1),("R",-1)):
                vertices=[];cy=-.005 if side=="L" else .013
                for z,cx,rx,ry in (s for s in stations if s[0]>=.55):
                    for offset in (-.0015,.0015):
                        vertices.append((sign*cx+offset,cy-ry-cuts.leg(z,-math.pi/2,sign)-.001,z))
                crease=self.add(prefix+"FrontCrease."+side,
                    (vertices,[(r*2,r*2+1,r*2+3,r*2+2) for r in range(len(vertices)//2-1)]),
                    "thigh."+side,"seam")
        if outfit=="work":
            for side,sign in (("L",1),("R",-1)):
                vertices=[];cy=-.005 if side=="L" else .013
                for z in (.415,.47,.515,.555):
                    lo,hi=next((lo,hi) for lo,hi in zip(stations,stations[1:]) if lo[0]<=z<=hi[0])
                    t=(z-lo[0])/(hi[0]-lo[0]);cx=lo[1]+(hi[1]-lo[1])*t
                    rx=(lo[2]+(hi[2]-lo[2])*t)*factor;ry=(lo[3]+(hi[3]-lo[3])*t)*factor
                    for j in range(7):
                        x=(j-3)*.012;y=cy-ry*math.sqrt(max(.01,1-(x/rx)**2))-.006
                        vertices.append((sign*cx+x,y,z))
                faces=[(r*7+j,r*7+j+1,(r+1)*7+j+1,(r+1)*7+j) for r in range(3) for j in range(6)]
                obj=self.add(prefix+"KneePatch."+side,(vertices,faces),"shin."+side,"trim")
                self.weights(obj,[{"shin."+side:1-max(0,min(1,(v.co.z+obj.location.z-.43)/.12)),"thigh."+side:max(0,min(1,(v.co.z+obj.location.z-.43)/.12))} for v in obj.data.vertices])
                self.add(prefix+"CargoPocket."+side,
                    base.make_tapered_box((sign*.178,cy-.004,.652),(sign*.182,cy-.004,.755),
                                         (.014,.108,0),(.016,.112,0)),"thigh."+side,color)

    def boots(self,outfit=None):
        skin=outfit is None;color="skin" if skin else "boots_"+outfit
        prefix="GEO_Foot" if skin else "CLO_Boot_"+outfit
        for side,sign in (("L",1),("R",-1)):
            x=sign*.096;cy=-.022 if side=="L" else .014;toe=-.212 if side=="L" else -.18
            # Eight-sided horizontal cross-sections create an actual toe box,
            # instep and ankle. The lower sole stays exactly on the floor.
            rows=((.006,.052,toe-.027,.068),(.026,.059,toe-.031,.073),(.065,.058,toe-.028,.062),
                  (.10,.052,toe+.016,.054),(.138,.043,cy-.052,.048))
            if skin:rows=tuple((z*.60,w*.82,front+.01,rear*.85) for z,w,front,rear in rows)
            elif outfit=="everyday":
                rows=tuple((z*.92,w*.96,front+.012,rear*.96) for z,w,front,rear in rows)
            elif outfit=="warm":
                rows=tuple((z,w*1.035,front-.008,rear*1.02) for z,w,front,rear in rows)
            vertices=[]
            for z,width,front,rear in rows:
                toe_corner=.82 if outfit=="work" else .65
                points=((-width*toe_corner,front),(-width,front+.032),(-width,cy+rear*.55),(-width*.65,cy+rear),
                        (width*.65,cy+rear),(width,cy+rear*.55),(width,front+.032),(width*toe_corner,front))
                vertices.extend((x+xx,yy,z) for xx,yy in points)
            faces=[tuple(reversed(range(8)))]+[(r*8+j,r*8+(j+1)%8,(r+1)*8+(j+1)%8,(r+1)*8+j) for r in range(4) for j in range(8)]
            faces.append(tuple(32+j for j in range(8)))
            shoe=self.add(prefix+"Shoe."+side,(vertices,faces),"foot."+side,color,"body" if skin else "clothing")
            if skin:continue
            height={"everyday":.155,"work":.19,"warm":.30}[outfit]
            upper_cy=-.005 if side=="L" else .013
            upper_width=.068 if outfit=="warm" else .061
            upper_depth=.074 if outfit=="warm" else .066
            # The former overlapping shaft was a different sixteen-point
            # cylinder. A planted foot under a bent shin could expose its
            # separate cap. Sew the upper directly to the shoe's actual last:
            # both copies of the interface carry the identical foot binding.
            bottom=[Vector(point) for point in vertices[-8:]]
            angles=[math.atan2(point.y-cy,point.x-x) for point in bottom]
            collar=[Vector((x+upper_width*math.cos(angle),upper_cy+upper_depth*math.sin(angle),height))
                    for angle in angles]
            shaft_vertices=[];shaft_weights=[]
            for t in (0.,1/3,2/3,1.):
                shaft_vertices.extend(a.lerp(b,t) for a,b in zip(bottom,collar))
                shaft_weights.extend([{"foot."+side:1-t,"shin."+side:t}]*8)
            outside_faces=[
                (r*8+j,r*8+(j+1)%8,(r+1)*8+(j+1)%8,(r+1)*8+j)
                for r in range(3) for j in range(8)]
            # Trousers are tucked into this collar. A solid top cap would
            # occlude their continuation and read as a corked, detached boot.
            # Give the shaft a real thin lining and an open annular rim; every
            # lining station shares its outer station's exact skin field.
            lining=[]
            for row,t in enumerate((0.,1/3,2/3,1.)):
                centre=Vector((x,cy+(upper_cy-cy)*t,0))
                for point in shaft_vertices[row*8:(row+1)*8]:
                    radial=Vector((point.x-centre.x,point.y-centre.y,0)).normalized()
                    lining.append(point-radial*.003)
            shaft_vertices.extend(lining)
            shaft_weights.extend([dict(weights) for weights in shaft_weights])
            shaft_faces=outside_faces+[tuple(index+32 for index in reversed(face)) for face in outside_faces]
            for j in range(8):
                following=(j+1)%8
                shaft_faces.append((24+j,24+following,56+following,56+j))
                shaft_faces.append((j,32+j,32+following,following))
            obj=self.add(prefix+"Shaft."+side,(shaft_vertices,shaft_faces),"shin."+side,color)
            self.weights(obj,shaft_weights)
            joints=base.npc_joint_surfaces.joints
            joints._surface(self.result,shoe);joints._surface(self.result,obj)
            joints._data(self.result)["seams"].append({
                "id":"Footwear ankle "+outfit+"."+side,"bone":"foot."+side,
                "renderers":[shoe.name,obj.name],"vertices_a":list(range(32,40)),"vertices_b":list(range(8)),
                "bones":["shin."+side,"foot."+side],
                "points_blender":[dict(zip(("x","y","z"),map(float,point))) for point in bottom],
                "band_m":height-bottom[0].z,"loose":False,"corrective_shape":"",
                "corrective_angle_degrees":0.,"weight_curve":"sewn_foot_to_shin"})
            sole=([(x+(xx-x)*inset,cy+(yy-cy)*inset,z)
                   for z,inset in ((0.,.982),(.006,1.),(.012,.963),(.018,1.012),(.023,.98))
                   for xx,yy,_ in vertices[8:16]],faces)
            self.add(prefix+"Sole."+side,sole,"foot."+side,"sole")
            if outfit=="work":
                self.contact("ANCHOR_WorkSole."+side,"foot."+side,
                             (x,cy-.100,min(point[2] for point in sole[0])))
            # A single sewn eyestay follows the last. The shared eyelet chart
            # holds the recessed lacing, freeing the floating lace geometry.
            panel = []
            for station, half_width in zip(rows[2:], (.020, .026, .028)):
                z, _, front, _ = station
                panel.extend(((x-half_width, front-.002, z+.003),
                              (x, front-.006, z+.009),
                              (x+half_width, front-.002, z+.003)))
            faces = [(a, a+1, a+4, a+3) for a in (0, 1, 3, 4)]
            self.add(prefix+"Eyestay."+side, cloth_panel((panel, faces), .0018),
                     "foot."+side, color)

    def shirt(self,outfit):
        prefix="CLO_Shirt_"+outfit;color="shirt_"+outfit
        rows=((.976,.175,.113,.003),(1.035,.175,.113,.001),(1.12,.18,.115,-.001),(1.22,.191,.121,-.004),
              (1.32,.20,.119,-.008),(1.388,.19,.104,-.01),(1.422,.085,.075,-.015))
        width, depth, hem = {"everyday": (.985, .98, .006), "work": (1.025, 1.025, -.013),
                             "warm": (1.015, 1.045, -.022)}[outfit]
        rows = tuple((z + hem * max(0., (1.15-z)/.174), rx*width, ry*depth, cy) for z,rx,ry,cy in rows)
        self.trunk(prefix+"Body",rows,color)
        for side in ("L","R"):
            self.arm(prefix+"Sleeve."+side,side,
                     tuple(r*width for r in (.052,.070,.069,.056,.05,.052,.045,.036,.031)),color)
        if outfit=="warm":
            self.add(prefix+"Collar",base.make_vertical_shell(((1.394,.087,.078,-.013),(1.454,.079,.072,-.018)),16),"neck",color)
        else:
            for side,sign in (("L",1),("R",-1)):
                self.add(prefix+"Collar."+side,base.make_tapered_box((sign*.041,-.102,1.361),(sign*.046,-.074,1.441),(.067,.008,0),(.055,.008,0)),"chest",color)
            self.trunk(prefix+"Placket",((1.01,.009,.115,-.002),(1.35,.009,.125,-.004)),color, sides=8)

    def outer(self,outfit):
        prefix="CLO_Outer_"+outfit;color="outer_"+outfit
        if outfit in EXTRA_OUTERWEAR:
            return self.civilian_outer(outfit)
        if outfit=="everyday":
            rows=((.966,.187,.127,.002),(1.03,.19,.129,.002),(1.16,.203,.139,-.003),(1.28,.215,.143,-.008),(1.390,.205,.123,-.009),(1.434,.102,.093,-.014))
            vertices=[];sides=25
            for row,(z,rx,ry,cy) in enumerate(rows):
                opening=(.055,.055,.075,.25,.49,.59)[row]
                for j in range(sides):
                    angle=-math.pi/2+opening+j*(math.tau-2*opening)/(sides-1)
                    vertices.append((rx*math.cos(angle),cy+ry*math.sin(angle),z))
            faces=[(r*sides+j,r*sides+j+1,(r+1)*sides+j+1,(r+1)*sides+j) for r in range(len(rows)-1) for j in range(sides-1)]
            # The border follows the actual V, so its hem and opening are
            # smooth sewn edges instead of missing rectangular surface cells.
            obj=self.add(prefix+"Vest",cloth_panel((vertices,faces)),"chest",color)
            self.weights(obj,[self.trunk_weight(v.co.z+obj.location.z) for v in obj.data.vertices])
        else:
            width=.204 if outfit=="work" else .225;depth=.137 if outfit=="work" else .151
            rows=((.935,width*.90,depth*.92,.008),(1.01,width*.94,depth,.006),(1.12,width*.94,depth,-.001),
                  (1.23,width,depth,-.005),(1.335,width,depth*.94,-.009),(1.394,.194,depth*.78,-.012),(1.428,.096,.087,-.013))
            self.trunk(prefix+"Body",rows,color, sides=24)
            for side in ("L","R"):
                r=(.054,.074,.072,.061,.054,.056,.050,.040,.035) if outfit=="work" else (.067,.09,.089,.076,.067,.07,.064,.05,.038)
                self.arm(prefix+"Sleeve."+side,side,r,color, sides=14)
        # Pocket flaps and front fasteners are attached to the cloth surface.
        depth=.133 if outfit=="everyday" else .144 if outfit=="work" else .158
        width=.19 if outfit=="everyday" else .202 if outfit=="work" else .222
        for side,sign in (("L",1),("R",-1)):
            for label,z0,z1,extra,tint in (("Pocket",1.035,1.113,.002,color),("PocketFlap",1.095,1.12,.005,"seam")):
                vertices=[]
                for z in (z0,z1):
                    for i in range(5):
                        x=sign*(.073+i*.021);y=-depth*math.sqrt(max(.01,1-(x/width)**2))-.004-extra
                        vertices.append((x,y,z))
                faces=[(i,i+1,i+6,i+5) for i in range(4)]
                panel = self.add(prefix+label+"."+side, cloth_panel((vertices,faces),
                                 .0028 if label == "PocketFlap" else .0034), "spine", tint)
                self.weights(panel, [self.trunk_weight(v.co.z + panel.location.z) for v in panel.data.vertices])
        for i in range(4):
            z=1.015+i*.088
            self.add(prefix+"Button"+str(i),base.make_ellipsoid((.010,-depth-.001,z),(.005,.003,.005),6,3),"spine" if z<1.2 else "chest","button")

    def civilian_outer(self,style):
        """Constructed civilian cuts on the same continuous garment rig."""
        prefix="CLO_Outer_"+style;color="outer_"+style
        hem={"cardigan":.925,"coat":.655,"overshirt":.92}[style]
        width={"cardigan":.209,"coat":.222,"overshirt":.216}[style]
        depth={"cardigan":.143,"coat":.155,"overshirt":.148}[style]
        # Put the second station above the hem for each cut.
        # A repeated lower station on the long overshirt creates a flat fold.
        lower = max(hem + .03, .94)
        rows=((hem,width*.98,depth,.012),(lower,width*.95,depth,.008),
              (1.04,width*.96,depth,.002),(1.17,width,depth,-.004),
              (1.32,width,depth*.94,-.008),(1.39,.198,depth*.79,-.010),
              (1.435,.095,.087,-.015))
        # A coat's skirt remains one continuous sewn shell. Its lower half
        # follows the pelvis, rather than being rigidly attached to the chest.
        obj=self.trunk(prefix+"Body",rows,color,sides=24)
        sleeve=(.058,.080,.077,.063,.058,.060,.051,.040,.034)
        if style=="cardigan":sleeve=tuple(radius*.96 for radius in sleeve)
        for side in ("L","R"):
            self.arm(prefix+"Sleeve."+side,side,sleeve,color,sides=12)
        # Bound front edges and placket are real narrow panels, not a line
        # painted across an uninterrupted cylinder.
        for side,sign in (("L",1),("R",-1)):
            if style=="cardigan":
                points=((sign*.012,-depth-.005,.94),(sign*.014,-depth-.006,1.17),
                        (sign*.081,-.100,1.398),(sign*.068,-.075,1.445))
                radii=(.009,.010,.011,.010)
            else:
                points=((sign*.010,-depth-.005,hem+.02),(sign*.010,-depth-.006,1.17),
                        (sign*.011,-depth*.90-.012,1.36))
                radii=(.008,.008,.008)
            trim=self.add(prefix+"FrontBinding."+side,tube(points,radii,6,.30),"chest","seam")
            self.weights(trim,[self.trunk_weight(v.co.z+trim.location.z) for v in trim.data.vertices])
            # Thick, folded civilian collar/lapels; no M-65 pockets or patch.
            if style!="cardigan":
                self.add(prefix+"Collar."+side,
                    base.make_tapered_box((sign*.044,-.111,1.365),(sign*.052,-.073,1.442),
                                         (.071,.010,0),(.060,.012,0)),"chest",color)
            pocket_z=1.18 if style=="overshirt" else .99 if style=="cardigan" else .86
            pocket_w=.069 if style=="overshirt" else .082
            x=sign*.103
            vertices=[]
            for z in (pocket_z,pocket_z+.09):
                for j in range(5):
                    xx=x+(j-2)*pocket_w/4
                    yy=-depth*math.sqrt(max(.05,1-(xx/width)**2))-.007
                    vertices.append((xx,yy,z))
            panel=self.add(prefix+"Pocket."+side,cloth_panel((vertices,[(j,j+1,j+6,j+5) for j in range(4)])),"spine",color)
            self.weights(panel,[self.trunk_weight(v.co.z+panel.location.z) for v in panel.data.vertices])
        for index in range(4 if style=="cardigan" else 5):
            z=hem+.10+index*(1.32-hem-.10)/(3 if style=="cardigan" else 4)
            self.add(prefix+"Button"+str(index),base.make_ellipsoid((.011,-depth-.009,z),(.005,.003,.005),6,3),
                     "pelvis" if z<1.0 else "spine" if z<1.2 else "chest","button")

    def headwear(self,outfit):
        prefix="CLO_Hat_"+outfit;color="cap_"+outfit
        if outfit=="everyday":
            self.add(prefix+"Crown",base.make_ellipsoid((0,-.021,1.711),(.116,.132,.049),16,6),"head",color)
            self.add(prefix+"Band",base.make_vertical_shell(((1.674,.109,.109,-.009),(1.698,.113,.118,-.012)),16),"head","seam")
            self.add(prefix+"Peak",base.make_ellipsoid((0,-.100,1.677),(.102,.073,.008),16,3),"head",color)
        elif outfit=="work":
            self.add(prefix+"Crown",base.make_ellipsoid((0,.005,1.71),(.11,.112,.066),16,7),"head",color)
            self.add(prefix+"Fold",base.make_vertical_shell(((1.66,.112,.106,-.002),(1.689,.117,.113,-.001),(1.706,.116,.113,0)),16),"head",color)
        else:
            self.add(prefix+"Crown",base.make_ellipsoid((0,.002,1.711),(.116,.12,.065),16,7),"head",color)
            self.add(prefix+"FrontFold",base.make_tapered_box((0,-.118,1.655),(0,-.102,1.71),(.192,.022,0),(.197,.020,0)),"head","trim")
            for side,sign in (("L",1),("R",-1)):
                self.add(prefix+"EarFlap."+side,base.make_ellipsoid((sign*.113,.001,1.601),(.025,.061,.068),12,6),"head",color)

    def park_players(self):
        # The raised crown and the raked double lip are readable from the path.
        # Each cap carries the grey locks it actually exposes at its brim.
        for chess in (True, False):
            label = "King" if chess else "Disc"
            prefix = "CLO_Park" + label
            self.item("headwear.park" + label, ["HAIR_Crown", "HAIR_Sides"])
            rows = ((1.664, .109, .114, -.014), (1.685, .121, .128, -.014),
                    (1.738, .077, .080, -.010), (1.750, .085, .086, -.010),
                    (1.766, .048, .049, -.010)) if chess else (
                    (1.662, .108, .112, -.010), (1.694, .113, .117, -.010))
            self.add(prefix + "Band", base.make_vertical_shell(rows, 14), "head", "cap_work")
            if chess:
                cross = base.combine_geometry(
                    base.make_tapered_box((0, -.012, 1.762), (.018, -.015, 1.824),
                                          (.023,.023,0), (.019,.021,0)),
                    base.make_box((.011,-.014,1.801), (.067,.023,.015)))
                self.add(prefix + "Cross", cross, "head", "trim", smooth=False)
            else:
                axis = Vector((.17,.35,.92)).normalized()
                start = Vector((-.003,-.003,1.700))
                profile = [(0.,.147),(.009,.151),(.019,.141),(.033,.142),(.043,.151),(.050,.145)]
                def disc(lo, hi, r1, r2):
                    return base.make_frustum_between(start + axis * lo, start + axis * hi, r1, r2, 14)
                for i, ((lo,r1),(hi,r2)) in enumerate(zip(profile, profile[1:])):
                    self.add(prefix + "Turn" + str(i), disc(lo,hi,r1,r2), "head",
                             "cap_everyday" if i in (0,3,4) else "trim")
                self.add(prefix + "TurnedCentre", disc(.050,.057,.054,.046), "head", "cap_everyday")
            locks = []
            for side in (-1,1):
                for i in range(3):
                    y = -.041 + i*.048
                    locks.append(tube(((side*.097,y,1.682), (side*.104,y+.006,1.638),
                                       (side*(.097-i*.003), y+(.014 if chess else .035),
                                        1.606-i*(.014 if chess else .022))),
                                      (.015,.021,.008), 6, .74))
            self.add(prefix + "TempleHair", base.combine_geometry(*locks), "head", "hair", "hair")
            self.item("scarf.park" + ("Checks" if chess else "Spots"), ["GEO_Neck"])
            self.add(prefix + "ScarfRoll", base.make_vertical_shell((
                (1.395,.119,.112,-.008),(1.421,.117,.117,-.012),(1.458,.091,.087,-.016)),14),
                "neck", "scarf")
            panels, marks = [], []
            for sign in (-1,1):
                def point(u, t, relief=0.):
                    return (sign*(.072+.019*t+u), -.119-.060*t-relief, 1.411-.189*t)
                def patch(u0,u1,t0,t1):
                    return cloth_panel(([point(u0,t0),point(u1,t0),point(u1,t1),point(u0,t1)],
                                         [(0,1,2,3)]), .004)
                panels.append(patch(-.030,.030,0,1))
                for row in range(6):
                    t = (row+.5)/6
                    u = -.015 if row%2 else .015
                    marks.append(base.make_ellipsoid(point(u,t,.004), (.013,.004,.013),8,3)
                                 if not chess else cloth_panel(([
                                     point(u+du,t+dt,.006) for du,dt in
                                     ((-.015,-1/12),(.015,-1/12),(.015,1/12),(-.015,1/12))],
                                     [(0,1,2,3)]),.002))
            self.add(prefix + "Lapels", base.combine_geometry(*panels), "chest", "transit_binding")
            self.add(prefix + "ScarfPattern", base.combine_geometry(*marks), "chest", "scarf")

    def transit_uniform(self,covered):
        """A short uniform coat that hangs clear of the seated thighs."""
        self.item("outerwear.transit",covered)
        prefix="CLO_Outer_transit"
        self.trunk(prefix+"Body",((.969,.188,.132,.005),(1.020,.194,.144,.003),
            (1.102,.196,.146,-.002),(1.213,.218,.151,-.007),(1.310,.218,.140,-.009),
            (1.378,.204,.119,-.012),(1.419,.098,.085,-.017)),"outer_transit",sides=24)
        for side,sign in (("L",1),("R",-1)):
            self.arm(prefix+"Sleeve."+side,side,(.059,.082,.081,.068,.057,.062,.055,.043,.036),
                     "outer_transit",sides=14)
            self.add(prefix+"Lapel."+side,cloth_panel(([
                (sign*.024,-.155,1.228),(sign*.083,-.136,1.288),
                (sign*.111,-.106,1.376),(sign*.069,-.091,1.416),
                (sign*.031,-.133,1.364),(sign*.045,-.151,1.295)
            ],[(0,1,5),(1,2,4,5),(2,3,4)]),.004),"chest","transit_binding")
            self.add(prefix+"Pocket."+side,cloth_panel(([
                (sign*.083,-.140,1.113),(sign*.166,-.108,1.108),
                (sign*.179,-.097,1.164),(sign*.079,-.148,1.173)
            ],[(0,1,2,3)]),.004),"spine","transit_binding")
            for i in range(2):
                z=1.052+i*.032
                self.add(prefix+f"Fold{i}."+side,tube(
                    ((sign*.052,-.143,z),(sign*.099,-.136,z+.006),(sign*.147,-.111,z-.005)),
                    (.0018,.0028,.0014),5,.65),"spine","transit_crease")
        self.add(prefix+"Tie",cloth_panel(([
            (-.016,-.126,1.393),(.014,-.126,1.394),(.024,-.161,1.256),
            (.003,-.161,1.224),(-.025,-.161,1.251)
        ],[(0,1,2,4),(4,2,3)]),.004),"chest","transit_tie")
        self.add(prefix+"TieKnot",base.make_ellipsoid((0,-.131,1.373),(.019,.010,.021),8,4),
                 "chest","transit_tie")
        for i in range(3):
            self.add(prefix+f"Button{i}",base.make_ellipsoid((.010,-.149,1.028+i*.063),
                (.006,.003,.006),8,3),"spine","transit_button")
        self.item("headwear.transit",["HAIR_Crown"])
        self.add("CLO_Hat_transitCrown",base.make_vertical_shell((
            (1.670,.107,.112,-.015),(1.697,.114,.122,-.017),(1.729,.113,.122,-.021),
            (1.747,.093,.105,-.021),(1.749,.073,.089,-.021)),16),"head","transit_cap")
        self.add("CLO_Hat_transitBand",base.make_vertical_shell((
            (1.668,.108,.114,-.016),(1.691,.116,.127,-.020)),16),"head","transit_binding")
        self.add("CLO_Hat_transitPeak",base.make_ellipsoid((0,-.121,1.668),
            (.092,.083,.009),16,4),"head","transit_cap")

    def ferryman_coat(self, covered):
        self.item("outerwear.ferryman", covered)
        cloth = "ferryman_oilcloth"
        prefix = "CLO_FerrymanCoat"
        self.trunk(prefix + "Body", ((.853,.221,.156,.013),(.927,.217,.156,.008),
                   (1.07,.216,.152,0.),(1.244,.227,.145,-.008),(1.356,.216,.132,-.010),
                   (1.415,.175,.111,-.014),(1.452,.099,.091,-.017)),cloth,sides=28)
        for side, sign in (("L",1.),("R",-1.)):
            self.arm(prefix + "Sleeve." + side, side,
                     (.054,.076,.074,.062,.055,.053,.046,.040,.034),cloth,sides=14)
            # Rounded front crease, rain collar and an unmarked, broad pocket.
            points=((sign*.012,-.145,.865),(sign*.016,-.157,1.029),
                    (sign*.024,-.145,1.231),(sign*.071,-.116,1.398),
                    (sign*.089,-.082,1.469))
            binding=self.add(prefix+"Facing."+side,tube(points,(.012,.012,.013,.018,.016),8,.63),
                             "chest","ferryman_binding")
            self.weights(binding,[self.trunk_weight(v.co.z+binding.location.z) for v in binding.data.vertices])
            for y,z,w,h in ((-.141,1.005,.103,.118),(-.148,1.064,.111,.025)):
                patch=self.add(prefix+f"Pocket{round(z*1000)}."+side,
                    base.make_ellipsoid((sign*.114,y,z),(w*.5,.009,h*.5),12,6),"spine",cloth)
                self.weights(patch,[self.trunk_weight(v.co.z+patch.location.z) for v in patch.data.vertices])

            # Each half has an inner return, front and rear vents and a sewn
            # overlap at the waist. The hem follows the same leg through the
            # sill and sits outside the thigh rather than entering the cushion.
            vertices, faces, weights = [], [], []
            rows=((.946,.213,.149,.07,.01),(.876,.224,.157,.075,.06),
                  (.796,.231,.159,.15,.34),(.696,.234,.160,.24,.75),
                  (.574,.231,.161,.30,.93),(.494,.223,.155,.34,.94))
            columns=12
            for layer in (0.,.005):
                for z,width,depth,vent,leg in rows:
                    for i in range(columns):
                        t=i/(columns-1)
                        angle=vent+t*(math.pi-2.*vent)
                        fold=.007*math.sin(angle*5.+z*5.)*leg
                        x=sign*((width-layer)*math.sin(angle)+fold)
                        y=.023-(depth-layer)*math.cos(angle)
                        vertices.append((x,y,z))
                        # Rear and front corners can spread, while the crown
                        # stays with the waist through the door turn.
                        w=leg*(.56+.44*math.sin(angle))
                        weights.append({"pelvis":1-w,"thigh."+side:w})
            stride=len(rows)*columns
            for layer in (0,stride):
                for row in range(len(rows)-1):
                    for i in range(columns-1):
                        a=layer+row*columns+i
                        face=(a,a+1,a+columns+1,a+columns)
                        faces.append(face if layer==0 else tuple(reversed(face)))
            rim=list(range(columns))+[r*columns+columns-1 for r in range(1,len(rows))]
            rim+=list(range(stride-2,stride-columns-1,-1))+[r*columns for r in range(len(rows)-2,0,-1)]
            for a,b in zip(rim,rim[1:]+rim[:1]): faces.append((b,a,a+stride,b+stride))
            skirt=self.add(prefix+"Hem."+side,(vertices,faces),"pelvis",cloth)
            self.weights(skirt,weights)
            skirt.shape_key_add(name="Basis")
            lifted=skirt.shape_key_add(name="FerrymanHemBreeze")
            for vertex,target in zip(skirt.data.vertices,lifted.data):
                low=max(0.,(.795-(vertex.co.z+skirt.location.z))/.31)**2
                target.co.x+=sign*.029*low
                target.co.y+=.021*low
                target.co.z+=.014*low

        for z in (1.055,1.185,1.307):
            self.add(prefix+f"Fastening{round(z*1000)}",base.make_ellipsoid((.014,-.158,z),(.009,.003,.009),8,4),
                     "spine" if z<1.20 else "chest","ferryman_binding")

    def accessories(self):
        self.item("scarf.warm",["GEO_Neck"]+[p.obj.name for p in self.result.parts if p.obj.name.startswith("CLO_Shirt_") and "Collar" in p.obj.name])
        self.add("CLO_ScarfNeck",base.make_vertical_shell(((1.391,.113,.111,-.004),(1.428,.113,.105,-.012),(1.47,.088,.083,-.02)),16),"neck","scarf")
        self.trunk("CLO_ScarfTail",((1.075,.041,.014,-.181),(1.205,.046,.015,-.18),(1.34,.049,.014,-.162),(1.429,.038,.014,-.12)),"scarf",sides=8)
        hands=[p.obj.name for p in self.result.parts if p.obj.name.startswith("GEO_Hand")]
        self.item("gloves.work",hands);self.hands(gloves=True)
        self.apron()

    def apron(self):
        self.item("apron.work")
        rows = ((.760,.132,-.211), (.890,.151,-.186), (1.019,.160,-.168),
                (1.154,.138,-.168), (1.309,.113,-.163))

        def panel_point(row, x, offset=0.):
            z, width, front = row
            return (x, front + .026 * (x / width)**2 - offset, z)

        def apron_weights(vertex):
            weights = self.trunk_weight(vertex.z)
            # The short lower hem follows the upper thighs while the bib
            # and the sewn pocket keep the same torso field.
            movement = .30 * max(0., min(1., (.89 - vertex.z) / .13))
            if movement > 0.:
                left = max(0., min(1., .5 + vertex.x / .25))
                weights["pelvis"] -= movement
                weights.update({"thigh.L": left * movement, "thigh.R": (1. - left) * movement})
            return weights

        vertices = [panel_point(row, (column - 4) * row[1] / 4) for row in rows for column in range(9)]
        faces = [(r*9+j, r*9+j+1, (r+1)*9+j+1, (r+1)*9+j) for r in range(4) for j in range(8)]
        obj = self.add("CLO_ApronPanel", cloth_panel((vertices, faces), .002), "chest", "apron")
        self.weights(obj, [apron_weights(v.co + obj.location) for v in obj.data.vertices])

        for side, sign in (("L",1), ("R",-1)):
            end = panel_point(rows[-1], sign*.092, .004)
            points = (end, (sign*.073,-.113,1.397), (sign*.055,.07,1.422), (sign*.101,.152,1.27))
            obj = self.add("CLO_ApronStrap."+side, tube(points, (.009,.009,.009,.009), 6, .35), "chest", "apron")
            self.weights(obj, [self.trunk_weight(v.co.z + obj.location.z) for v in obj.data.vertices])

        pocket = [panel_point(row, (column - 4) * .022, .005) for row in rows[1:3] for column in range(9)]
        faces = [(j, j+1, j+10, j+9) for j in range(8)]
        obj = self.add("CLO_ApronPocket", cloth_panel((pocket, faces), .0015), "pelvis", "apron")
        self.weights(obj, [apron_weights(v.co + obj.location) for v in obj.data.vertices])

    def uv(self,part):
        name = part.obj.name
        if name != surfaces.FACE:
            finish = surfaces.finish_for(part, ITEM_FINISHES, part.obj.get("bp_wardrobe_item"))
            surfaces.assign_chart(part, finish)

    def build(self):
        self.reset_scene();collection=bpy.data.collections.new("EXPORT_DefaultNpc");bpy.context.scene.collection.children.link(collection)
        root=bpy.data.objects.new("ROOT_Player",None);collection.objects.link(root)
        material=self.create_shared_material();rig=self.create_armature(collection,root)
        self.result=base.BuildResult(root,rig,collection,material)
        base.PALETTE.update({k:hex_to_linear_rgba(v) for k,v in COLORS.items()})
        self.head()
        cuts.head_shapes(self.result.parts)
        self.hero_body_source=default_npc_body.copy_hero_anatomy(self,HERO_BODY_SOURCE,ROOT)
        self.hands()
        body_names=[p.obj.name for p in self.result.parts]
        for outfit in OUTFITS:
            self.item("shirt."+outfit,["GEO_Torso","GEO_Arm.L","GEO_Arm.R"]);self.shirt(outfit)
        for outfit in OUTFITS+EXTRA_OUTERWEAR:
            covers=[]
            if outfit!="everyday":
                covers=[p.obj.name for p in self.result.parts if p.obj.name.startswith("CLO_Shirt_") and "Collar" not in p.obj.name]
            self.item("outerwear."+outfit,covers);self.outer(outfit)
        self.ferryman_coat([p.obj.name for p in self.result.parts
                            if p.obj.name.startswith("CLO_Shirt_") and "Collar" not in p.obj.name])
        self.transit_uniform([p.obj.name for p in self.result.parts
                             if p.obj.name.startswith("CLO_Shirt_") and "Collar" not in p.obj.name])
        for outfit in OUTFITS:
            self.item("trousers."+outfit,[n for n in body_names if n.startswith("GEO_Legs")]);self.trousers(outfit)
        for outfit in OUTFITS:
            covers=[n for n in body_names if n.startswith("GEO_Foot")]
            if outfit=="warm":covers += [p.obj.name for p in self.result.parts if p.obj.name.startswith("CLO_Trousers_") and "Lower." in p.obj.name]
            self.item("boots."+outfit,covers);self.boots(outfit)
        for outfit in OUTFITS:
            self.item("headwear."+outfit,["HAIR_Crown"]);self.headwear(outfit)
        self.accessories()
        self.park_players()
        self.active_item=None
        for part in self.result.parts:self.uv(part)
        bpy.context.view_layer.update()
        base.npc_joint_surfaces.correct_continuous(self.result)
        self.body_shape=default_npc_body.author_shapes(self,self.hero_body_source,HEIGHT_SCALE)
        return self.result


def wardrobe(builder):
    outfits=[]
    for name in OUTFITS:
        items=[slot+"."+name for slot in SLOTS[:5]]
        if name=="work":items += ["gloves.work","apron.work"]
        if name=="warm":items += ["scarf.warm","gloves.work"]
        outfits.append({"id":name,"items":items})
    return {"default_outfit_id":"warm","items":builder.items,"outfits":outfits}


def visible_names(result,wardrobe_data,item_ids):
    all_clothes={n for item in wardrobe_data["items"] for n in item["renderers"]}
    selected=[item for item in wardrobe_data["items"] if item["id"] in item_ids]
    covered={n for item in selected for n in item["covered_renderers"]}
    return ({p.obj.name for p in result.parts}-all_clothes | {n for item in selected for n in item["renderers"]})-covered


def validate(builder,data):
    result=builder.result;parts={p.obj.name:p.obj for p in result.parts}
    for seam in base.npc_joint_surfaces.joints.manifest(result)["seams"]:
        obj=parts[seam["renderers"][1]]
        area=base.npc_joint_surfaces.joints._section_area([v.co+obj.location for i in seam["vertices_b"] for v in (obj.data.vertices[i],)])
        if area<1e-10:
            raise RuntimeError("Degenerate joint section: "+seam["id"]+" "+str(seam["renderers"])+" vertices="+str(seam["vertices_b"]))
    errors=[];base.npc_joint_surfaces.joints.validate(result,errors)
    if errors:raise RuntimeError("Default NPC joint surface check failed: "+"; ".join(errors))
    if len(parts)!=len(result.parts):raise RuntimeError("Duplicate part names")
    if len({p.data.as_pointer() for p in parts.values()})!=len(parts):raise RuntimeError("Source meshes must not be shared between items")
    expected=base.npc_v2_bone_specs()
    if len(result.rig.data.bones)!=31:raise RuntimeError("NpcHumanV2 bone count differs")
    for b in expected:
        actual=result.rig.data.bones[b.name]
        if (actual.head_local-Vector(b.head)).length>1e-6 or (actual.tail_local-Vector(b.tail)).length>1e-6:
            raise RuntimeError("Bind skeleton changed: "+b.name)
    geometry=[];triangles={}
    for name,obj in parts.items():
        triangles[name]=sum(len(p.vertices)-2 for p in obj.data.polygons)
        for v in obj.data.vertices:
            if abs(sum(g.weight for g in v.groups)-1)>1e-5:raise RuntimeError("Invalid skin weights: "+name)
            if not all(math.isfinite(c) for c in v.co):raise RuntimeError("Nonfinite geometry: "+name)
        if len(obj.data.uv_layers)!=1:raise RuntimeError("One UV channel required: "+name)
        for uv in obj.data.uv_layers[0].data:
            if not all(0<=n<=1 for n in uv.uv):raise RuntimeError("UV outside atlas: "+name)
        geometry.append((name,triangles[name]))
        # Every closed source shell must face outwards. An open facial/hair
        # or stitched overlay uses its explicit front winding instead.
        edges={}
        for polygon in obj.data.polygons:
            face=list(polygon.vertices)
            for a,b in zip(face,face[1:]+face[:1]):
                key=tuple(sorted((a,b)));edges[key]=edges.get(key,0)+1
        if all(count==2 for count in edges.values()):
            vertices=[v.co for v in obj.data.vertices]
            volume=sum(vertices[p.vertices[0]].dot(vertices[p.vertices[i]].cross(vertices[p.vertices[i+1]]))/6 for p in obj.data.polygons for i in range(1,len(p.vertices)-1))
            if volume<=0:raise RuntimeError("Inward or degenerate solid: "+name)
    ids=[item["id"] for item in data["items"]]
    if len(ids)!=len(set(ids)):raise RuntimeError("Duplicate wardrobe IDs")
    for item in data["items"]:
        if item["slot"] not in SLOTS or not item["renderers"]:raise RuntimeError("Invalid wardrobe item")
        if set(item["renderers"]) & set(item["covered_renderers"]):raise RuntimeError("An item hides itself")
        if (set(item["renderers"])|set(item["covered_renderers"]))-set(parts):raise RuntimeError("Missing renderer reference: "+item["id"])
    outfit_triangles={o["id"]:sum(triangles[n] for n in visible_names(result,data,o["items"])) for o in data["outfits"]}
    max_triangles=0;max_items=[]
    choices=[[None]+[i["id"] for i in data["items"] if i["slot"]==slot] for slot in SLOTS]
    for combination in itertools.product(*choices):
        selected=[i for i in combination if i]
        count=sum(triangles[n] for n in visible_names(result,data,selected))
        if count>max_triangles:max_triangles=count;max_items=selected
    if max_triangles>10000:raise RuntimeError(f"Visible wardrobe budget exceeded: {max_triangles} {max_items}")
    return {"outfit_triangle_counts":outfit_triangles,"maximum_visible_triangles":max_triangles,
            "maximum_visible_items":max_items,"unchanged_bind_bones":31,"unique_mesh_data":True,
            "normalized_skin_weights":True,"outward_solid_winding":True,"all_combinations_measured":True,
            "cylindrical_grip":validate_grip(builder),
            "body_shape":default_npc_body.validate(builder,builder.body_shape),
            "footwear_interfaces":validate_footwear_interfaces(builder)}


def validate_footwear_interfaces(builder):
    """Measure the sewn ankle while the shin bends over a planted shoe."""
    parts={p.obj.name:p.obj for p in builder.result.parts}
    joints=base.npc_joint_surfaces.joints
    maximum_gap=0.;minimum_cuff_overlap=float("inf")
    angles=(-60.,-30.,0.,30.,60.)
    for style in OUTFITS:
        for side in ("L","R"):
            shoe=parts["CLO_Boot_"+style+"Shoe."+side]
            shaft=parts["CLO_Boot_"+style+"Shaft."+side]
            sole=parts["CLO_Boot_"+style+"Sole."+side]
            if any(joints._weights(shoe,i)!={"foot."+side:1.} or
                   joints._weights(shaft,j)!={"foot."+side:1.} for i,j in zip(range(32,40),range(8))):
                raise RuntimeError("Sewn shoe/shaft interface must use identical foot-only weights")
            if any(joints._weights(sole,v.index)!={"foot."+side:1.} for v in sole.data.vertices):
                raise RuntimeError("The support sole must remain foot-only: "+sole.name)
            ankle=Vector(base.BONE_BY_NAME["foot."+side].head)
            for shape_name in (None,*default_npc_body.SHAPE_NAMES):
                def point(obj,index):
                    data=obj.data.shape_keys.key_blocks[shape_name].data if shape_name else obj.data.vertices
                    return data[index].co+obj.location
                for angle in angles:
                    rotate=Quaternion((1,0,0),math.radians(angle))
                    def posed(obj,index):
                        p=point(obj,index);skin=joints._weights(obj,index)
                        return p*skin.get("foot."+side,0.)+(rotate@(p-ankle)+ankle)*skin.get("shin."+side,0.)
                    for shoe_id,shaft_id in zip(range(32,40),range(8)):
                        gap=(posed(shoe,shoe_id)-posed(shaft,shaft_id)).length
                        maximum_gap=max(maximum_gap,gap)
                        if gap>2e-6:
                            raise RuntimeError(f"Footwear ankle opens: {style}.{side} {shape_name} {angle:g}: {gap:g}m")
                if any(joints._weights(shaft,i)!={"shin."+side:1.} for i in (*range(24,32),*range(56,64))):
                    raise RuntimeError("Boot collar must remain attached to the shin: "+shaft.name)
                top_ids=set(range(24,32))|set(range(56,64))
                rim=[p for p in shaft.data.polygons if set(p.vertices).issubset(top_ids)]
                if len(rim)!=8 or any(len(p.vertices)!=4 for p in rim):
                    raise RuntimeError("Tucked trousers require an open, annular boot collar: "+shaft.name)
                if any((point(shaft,i)-point(shaft,i+32)).length<.002 for i in range(24,32)):
                    raise RuntimeError("Boot collar has lost its lining thickness: "+shaft.name)
                collar=min(point(shaft,i).z for i in range(24,32))
                for trousers in OUTFITS:
                    cuff=parts["CLO_Trousers_"+trousers+"Lower."+side]
                    overlap=collar-min(point(cuff,i).z for i in range(16))
                    minimum_cuff_overlap=min(minimum_cuff_overlap,overlap)
                    if overlap<.025:
                        raise RuntimeError("Trouser cuff no longer overlaps the shin-bound boot collar")
    return {"contract":"sewn_default_npc_ankle_v1","shoe_shaft_maximum_gap_m":round(maximum_gap,8),
            "minimum_cuff_overlap_m":round(minimum_cuff_overlap,7),"angles_degrees":list(angles),
            "builds":["neutral",*default_npc_body.SHAPE_NAMES],"planted_shoe":True,"collar_shin_bound":True,
            "open_annular_collar":True,"lining_thickness_m":.003}


def hand_grip_manifest(builder):
    hands=[]
    for frame in builder.hand_grip_frames:
        names=[p.obj.name for p in builder.result.parts if p.obj.name.startswith(("GEO_Hand","CLO_Glove")) and p.obj.name.endswith("."+frame["side"])]
        hands.append({**frame,"renderers":names})
    variants=[]
    for shape_name,radius in hand_bowl_grip.VARIANTS:
        frames=[{**frame,"renderers":[p.obj.name for p in builder.result.parts
                    if p.obj.name.startswith(("GEO_Hand","CLO_Glove")) and p.obj.name.endswith("."+frame["side"])]}
                for frame in builder.hand_bowl_frames if frame["shape_name"]==shape_name]
        variants.append({"shape_name":shape_name,"cylinder_radius_m":radius,"hands":frames,
            "shape_signature":digest([(p.obj.name,[[round(float(c),7) for c in v.co]
                for v in p.obj.data.shape_keys.key_blocks[shape_name].data])
                for p in builder.result.parts if p.obj.data.shape_keys and shape_name in p.obj.data.shape_keys.key_blocks])})
    return {"shape_name":HAND_GRIP_SHAPE,"cylinder_radius_m":HAND_GRIP_WORLD_RADIUS,"variants":variants,
            "source_cylinder_radius_m":HAND_GRIP_RADIUS,"hands":hands,
            "shape_signature":digest([(p.obj.name,[[round(float(c),7) for c in v.co] for v in p.obj.data.shape_keys.key_blocks[HAND_GRIP_SHAPE].data])
                for p in builder.result.parts if p.obj.data.shape_keys and HAND_GRIP_SHAPE in p.obj.data.shape_keys.key_blocks])}


def validate_grip(builder):
    def segment_distance(p,q):
        edge=q-p;t=max(0,min(1,-p.dot(edge)/edge.length_squared)) if edge.length_squared>1e-14 else 0
        return (p+edge*t).length
    def distance(triangle):
        p,q,r=triangle
        def cross(a,b):return a.x*b.y-a.y*b.x
        signs=[cross(p,q),cross(q,r),cross(r,p)]
        if abs(cross(q-p,r-p))>1e-12 and (min(signs)>=0 or max(signs)<=0):return 0.
        return min(segment_distance(p,q),segment_distance(q,r),segment_distance(r,p))
    clearances={};segment_error=0.;radius_error=0.;parts={p.obj.name:p.obj for p in builder.result.parts}
    for name,neutral,closed,radii,sides in builder.hand_grip_segments:
        for i in range(2):segment_error=max(segment_error,abs((neutral[i+1]-neutral[i]).length-(closed[i+1]-closed[i]).length))
        obj=parts[name];keys=obj.data.shape_keys.key_blocks
        for i in range(3):
            before=max((keys["Basis"].data[i*sides+j].co+obj.location-neutral[i]).length for j in range(sides))
            after=max((keys[HAND_GRIP_SHAPE].data[i*sides+j].co+obj.location-closed[i]).length for j in range(sides))
            radius_error=max(radius_error,abs(before-after))
    for frame in builder.hand_grip_frames:
        centre=Vector(frame["source_centre"]);axis=Vector(frame["source_axis"]);normal=Vector(frame["source_palm"])
        direction=Vector(base.BONE_BY_NAME[frame["bone"]].tail)-Vector(base.BONE_BY_NAME[frame["bone"]].head);direction.normalize()
        for label,wanted in (("centre",centre),("axis",centre+axis*.05),("palm",centre+normal*.05)):
            anchor=builder.result.anchors[frame[label+"_anchor"]]
            if (anchor.matrix_world.translation-wanted).length>1e-5:raise RuntimeError("Grip anchor frame drift: "+anchor.name)
        for name,obj in parts.items():
            if not name.startswith(("GEO_Hand","CLO_Glove")) or not name.endswith("."+frame["side"]):continue
            keys=obj.data.shape_keys.key_blocks
            if set(keys.keys())-set(default_npc_body.SHAPE_NAMES)!={"Basis",HAND_GRIP_SHAPE,*(row[0] for row in hand_bowl_grip.VARIANTS)}:
                raise RuntimeError("Missing authored grip: "+name)
            for shape_name in default_npc_body.SHAPE_NAMES:
                key=keys.get(shape_name)
                if key and any((point.co-obj.data.vertices[i].co).length>1e-8 for i,point in enumerate(key.data)):
                    raise RuntimeError("Body build moved the grip-owned hand: "+name)
            if any((v.co-keys["Basis"].data[v.index].co).length>1e-8 for v in obj.data.vertices):raise RuntimeError("Grip changed neutral mesh")
            vertices=[v.co+obj.location for v in keys[HAND_GRIP_SHAPE].data]
            volume=sum(vertices[p.vertices[0]].dot(vertices[p.vertices[i]].cross(vertices[p.vertices[i+1]]))/6 for p in obj.data.polygons for i in range(1,len(p.vertices)-1))
            if volume<=0:raise RuntimeError("Grip solid winding flipped: "+name)
            projected=[Vector(((v-centre).dot(direction),(v-centre).dot(normal))) for v in vertices]
            gap=min(distance([projected[p.vertices[j]] for j in (0,i,i+1)]) for p in obj.data.polygons for i in range(1,len(p.vertices)-1))-HAND_GRIP_RADIUS
            clearances[name]=round(gap*(1.78/1.75),6)
            if gap*(1.78/1.75)<-.0025 or gap*(1.78/1.75)>.008:
                raise RuntimeError(f"Grip surface misses cylinder: {name} {gap*(1.78/1.75):.6f}m")
            if "Palm" in name and any((keys[HAND_GRIP_SHAPE].data[i].co-keys["Basis"].data[i].co).length>1e-8 for i in range(20)):
                raise RuntimeError("Grip moved wrist/palm base: "+name)
        for name,neutral,closed,radii,sides in builder.hand_grip_segments:
            if not name.endswith("."+frame["side"]):continue
            if (closed[-1]-centre).dot(normal)<=HAND_GRIP_RADIUS*.20:raise RuntimeError("Finger does not curl onto far side: "+name)
            radial=(closed[-1]-centre).dot(direction)
            if ("Thumb" in name and radial>=-.01) or ("Finger" in name and radial<=.01):raise RuntimeError("Grip thumb is not opposed: "+name)
    if segment_error>1e-6 or radius_error>1e-6:raise RuntimeError("Grip stretches finger lengths or girth")
    bowl_clearances={};root_gaps={}
    for frame in builder.hand_bowl_frames:
        shape_name=frame["shape_name"];radius=frame["source_cylinder_radius_m"]
        centre=Vector(frame["source_centre"]);normal=Vector(frame["source_palm"])
        direction=(Vector(base.BONE_BY_NAME[frame["bone"]].tail)-Vector(base.BONE_BY_NAME[frame["bone"]].head)).normalized()
        for prefix in ("GEO_Hand","CLO_Glove"):
            palm=parts[prefix+"Palm."+frame["side"]]
            points=[v.co+palm.location for v in palm.data.shape_keys.key_blocks[shape_name].data]
            palm_triangles=[tuple(points[p.vertices[j]] for j in (0,i,i+1))
                            for p in palm.data.polygons for i in range(1,len(p.vertices)-1)]
            for name,obj in parts.items():
                if not name.startswith(prefix) or not name.endswith("."+frame["side"]):continue
                keys=obj.data.shape_keys.key_blocks
                vertices=[v.co+obj.location for v in keys[shape_name].data]
                projected=[Vector(((v-centre).dot(direction),(v-centre).dot(normal))) for v in vertices]
                gap=min(distance([projected[p.vertices[j]] for j in (0,i,i+1)])
                        for p in obj.data.polygons for i in range(1,len(p.vertices)-1))-radius
                bowl_clearances[shape_name+":"+name]=round(gap*(1.78/1.75),6)
                if not -.0025 <= gap*(1.78/1.75) <= .008:
                    raise RuntimeError(f"Bowl grip surface misses cylinder: {shape_name} {name} {gap*(1.78/1.75):.6f}m")
                if "Palm" in name and any((keys[shape_name].data[i].co-keys["Basis"].data[i].co).length>1e-8 for i in range(20)):
                    raise RuntimeError("Bowl grip moved wrist/palm base: "+name)
                if "Finger" in name:
                    sides=7
                    gap=min(hand_bowl_grip.outside_surface_gap(vertices[i],palm_triangles) for i in range(sides))
                    root_gaps[shape_name+":"+name]=round(gap*(1.78/1.75),6)
                    if gap*(1.78/1.75)>.003:
                        raise RuntimeError(f"Bowl finger root separates from palm: {shape_name} {name} {gap:.6f}m")
        for variant,name,neutral,closed,radii,sides in builder.hand_bowl_segments:
            if variant!=shape_name or not name.endswith("."+frame["side"]):continue
            for before,after,next_before,next_after in zip(neutral,closed,neutral[1:],closed[1:]):
                segment_error=max(segment_error,abs((next_before-before).length-(next_after-after).length))
            if "Thumb" in name and (closed[-1]-centre).dot(direction)>=-.01:
                raise RuntimeError("Bowl thumb is not opposed: "+name)
    if segment_error>1e-6:raise RuntimeError("Bowl grip stretches original phalange lengths")
    return {"surface_clearances_m":clearances,"bowl_surface_clearances_m":bowl_clearances,
            "bowl_finger_root_gaps_m":root_gaps,"maximum_segment_length_error_m":round(segment_error,8),
            "maximum_cross_section_radius_error_m":round(radius_error,8),"wrist_unchanged":True,"opposed_thumb":True}


def export_model(path,result):
    # Applying modifiers during FBX export discards authored shape keys.
    # The armature remains a normal skin binding; all neutral vertices stay
    # identical and the shared skeleton/export axes are unchanged.
    base.select_export_objects(result)
    bpy.ops.export_scene.fbx(filepath=str(path),use_selection=True,object_types={"EMPTY","ARMATURE","MESH"},
        axis_forward="-Z",axis_up="Y",add_leaf_bones=False,bake_anim=False,use_armature_deform_only=False,
        use_mesh_modifiers=False,mesh_smooth_type="FACE",use_custom_props=True)


def previews(result,data,texture,face_data):
    # One consistent neutral studio is used for every outfit and close-up.
    mat=result.material;mat.use_nodes=True;nodes=mat.node_tree.nodes
    shader=next(n for n in nodes if n.type=="BSDF_PRINCIPLED")
    info=nodes.new("ShaderNodeObjectInfo");tex=nodes.new("ShaderNodeTexImage");tex.image=bpy.data.images.load(str(texture));tex.interpolation="Closest"
    mix=nodes.new("ShaderNodeMixRGB");mix.blend_type="MULTIPLY";mix.inputs[0].default_value=1
    mat.node_tree.links.new(info.outputs["Color"],mix.inputs[1]);mat.node_tree.links.new(tex.outputs["Color"],mix.inputs[2]);mat.node_tree.links.new(mix.outputs[0],shader.inputs["Base Color"])
    shader.inputs["Roughness"].default_value=.88
    scene=bpy.context.scene;scene.render.engine="BLENDER_EEVEE";scene.render.resolution_percentage=100
    scene.world=bpy.data.worlds.new("DefaultNpcReview");scene.world.color=(.19,.20,.20)
    scene.view_settings.view_transform="Standard";scene.view_settings.look="None"
    for location,power,size in (((-3,-4,5),650,5),((3,-1,3),350,4),((0,3,3),600,3)):
        light=bpy.data.lights.new("ReviewSoftbox","AREA");light.energy=power;light.shape="DISK";light.size=size
        ob=bpy.data.objects.new("ReviewSoftbox",light);scene.collection.objects.link(ob);ob.location=location;ob.rotation_euler=(Vector((0,0,1))-ob.location).to_track_quat("-Z","Y").to_euler()
    camera=bpy.data.cameras.new("ReviewCamera");cam=bpy.data.objects.new("ReviewCamera",camera);scene.collection.objects.link(cam);camera.type="ORTHO";scene.camera=cam
    combinations={o["id"]:o["items"] for o in data["outfits"]}
    combinations["mixed"]=["shirt.warm","outerwear.everyday","trousers.work","boots.everyday","headwear.work","scarf.warm"]
    for label,items in combinations.items():
        visible=visible_names(result,data,items)
        for part in result.parts:part.obj.hide_render=part.obj.name not in visible
        base.reset_pose(result.rig);base.apply_pose(result.rig,base.CITIZEN_HANGING_ARMS)
        views=[("Front",(0,-4,1.0),(0,0,.9),2.0),("ThreeQuarter",(2.8,-5,2.1),(0,0,.9),2.0)]
        if label=="everyday":views += [("Head",(.9,-2.7,1.70),(0,-.035,1.60),.47),("Hands",(1.8,-.6,.93),(.275,-.02,.88),.34)]
        for suffix,location,focus,size in views:
            cam.location=location;cam.rotation_euler=(Vector(focus)-cam.location).to_track_quat("-Z","Y").to_euler();camera.ortho_scale=size
            scene.render.resolution_x=700;scene.render.resolution_y=900 if size>1 else 700
            scene.render.filepath=str(SOURCE/(MODEL+"_"+label+suffix+".png"));bpy.ops.render.render(write_still=True)
            if label=="warm" and suffix=="Front":
                # Preserve the existing curated preview path used by village
                # source reviews; it always shows the current default outfit.
                (SOURCE/(MODEL+".png")).write_bytes(Path(scene.render.filepath).read_bytes())
        if label=="work":
            base.reset_pose(result.rig);base.apply_pose(result.rig,resident.action_pose("StationWork",.45));bpy.context.view_layer.update()
            cam.location=(2.5,-4,1.9);cam.rotation_euler=(Vector((0,0,.95))-cam.location).to_track_quat("-Z","Y").to_euler();camera.ortho_scale=2.
            scene.render.resolution_x=700;scene.render.resolution_y=900;scene.render.filepath=str(SOURCE/(MODEL+"_WorkPose.png"));bpy.ops.render.render(write_still=True)
    visible=visible_names(result,data,combinations["everyday"])
    for part in result.parts:part.obj.hide_render=part.obj.name not in visible
    base.reset_pose(result.rig);base.apply_pose(result.rig,base.CITIZEN_HANGING_ARMS)
    cam.location=(.9,-2.7,1.70);cam.rotation_euler=(Vector((0,-.035,1.60))-cam.location).to_track_quat("-Z","Y").to_euler();camera.ortho_scale=.47
    scene.render.resolution_x=700;scene.render.resolution_y=700
    for face in face_data["items"]:
        tex.image=bpy.data.images.load(str(ASSETS/face["texture"]))
        scene.render.filepath=str(SOURCE/(MODEL+"_"+face["id"]+".png"));bpy.ops.render.render(write_still=True)
    # A bare-headed bearded face makes both the mesh hair and painted facial
    # hair visible in the same pose, so colour agreement is reviewable.
    visible=visible_names(result,data,[i for i in combinations["everyday"] if not i.startswith("headwear.")])
    for part in result.parts:part.obj.hide_render=part.obj.name not in visible
    bearded=face_data["items"][2]
    for hair_id,color in HAIR_COLORS.items():
        key="texture" if hair_id=="gray" else hair_id+"_texture"
        tex.image=bpy.data.images.load(str(ASSETS/bearded[key]))
        for part in result.parts:
            if part.obj.name.startswith("HAIR_"):part.obj.color=hex_to_linear_rgba(color)
        scene.render.filepath=str(SOURCE/(MODEL+"_hair-"+hair_id+".png"));bpy.ops.render.render(write_still=True)
    for part in result.parts:
        if part.obj.name.startswith("HAIR_"):part.obj.color=part.color
    tex.image=bpy.data.images.load(str(texture))
    base.reset_pose(result.rig)
    visible=visible_names(result,data,next(o["items"] for o in data["outfits"] if o["id"]=="warm"))
    for part in result.parts:part.obj.hide_render=part.obj.name not in visible


def grip_previews(result,data,texture):
    mat=result.material;mat.use_nodes=True;nodes=mat.node_tree.nodes
    shader=next(n for n in nodes if n.type=="BSDF_PRINCIPLED")
    info=nodes.new("ShaderNodeObjectInfo");tex=nodes.new("ShaderNodeTexImage");tex.image=bpy.data.images.load(str(texture));tex.interpolation="Closest"
    mix=nodes.new("ShaderNodeMixRGB");mix.blend_type="MULTIPLY";mix.inputs[0].default_value=1
    mat.node_tree.links.new(info.outputs["Color"],mix.inputs[1]);mat.node_tree.links.new(tex.outputs["Color"],mix.inputs[2]);mat.node_tree.links.new(mix.outputs[0],shader.inputs["Base Color"])
    shader.inputs["Roughness"].default_value=.88
    scene=bpy.context.scene;scene.render.engine="BLENDER_EEVEE";scene.render.resolution_percentage=100
    scene.world=bpy.data.worlds.new("GripReview");scene.world.color=(.16,.17,.18)
    scene.view_settings.view_transform="Standard";scene.view_settings.look="None"
    base.reset_pose(result.rig);base.apply_pose(result.rig,base.CITIZEN_HANGING_ARMS);bpy.context.view_layer.update()
    centre=result.anchors["ANCHOR_HandGripCentre.L"].matrix_world.translation
    axis=(result.anchors["ANCHOR_HandGripAxis.L"].matrix_world.translation-centre).normalized()
    normal=(result.anchors["ANCHOR_HandGripPalm.L"].matrix_world.translation-centre).normalized()
    bone=result.rig.pose.bones["hand.L"];direction=(bone.tail-bone.head).normalized()
    for location,power,size in ((centre+normal*1.2-axis*.6+Vector((0,0,1)),110,1),
                                (centre-normal*.7+axis*.5+Vector((0,0,.5)),80,.7)):
        light=bpy.data.lights.new("GripReviewLight","AREA");light.energy=power;light.shape="DISK";light.size=size
        obj=bpy.data.objects.new(light.name,light);scene.collection.objects.link(obj);obj.location=location;obj.rotation_euler=(centre-obj.location).to_track_quat("-Z","Y").to_euler()
    mesh=bpy.data.meshes.new("GripReviewCylinderMesh");vertices,faces=base.make_frustum_between(centre-axis*.09,centre+axis*.09,HAND_GRIP_RADIUS,HAND_GRIP_RADIUS,32,1.)
    mesh.from_pydata(vertices,[],faces);mesh.update();cylinder=bpy.data.objects.new("GripReviewCylinder",mesh);scene.collection.objects.link(cylinder)
    rubber=bpy.data.materials.new("GripReviewRubber");rubber.diffuse_color=(.045,.052,.058,1);cylinder.data.materials.append(rubber)
    camera=bpy.data.cameras.new("GripReviewCamera");cam=bpy.data.objects.new(camera.name,camera);scene.collection.objects.link(cam);camera.type="ORTHO";camera.ortho_scale=.245;scene.camera=cam
    scene.render.resolution_x=900;scene.render.resolution_y=800
    for part in result.parts:
        if part.obj.data.shape_keys and HAND_GRIP_SHAPE in part.obj.data.shape_keys.key_blocks:part.obj.data.shape_keys.key_blocks[HAND_GRIP_SHAPE].value=1.
    for label,extra in (("Bare",[]),("Glove",["gloves.work"])):
        items=next(o["items"] for o in data["outfits"] if o["id"]=="everyday")+extra
        visible=visible_names(result,data,items)
        for part in result.parts:part.obj.hide_render=part.obj.name not in visible
        for suffix,offset in (("Front",normal*.25+axis*.16-direction*.08),("Profile",-axis*.25+normal*.09-direction*.035)):
            cam.location=centre+offset;cam.rotation_euler=(-offset).to_track_quat("-Z","Y").to_euler()
            scene.render.filepath=str(SOURCE/(MODEL+"_Grip"+label+suffix+".png"));bpy.ops.render.render(write_still=True)
    for part in result.parts:
        if part.obj.data.shape_keys and HAND_GRIP_SHAPE in part.obj.data.shape_keys.key_blocks:part.obj.data.shape_keys.key_blocks[HAND_GRIP_SHAPE].value=0.
    cylinder.hide_render=True;base.reset_pose(result.rig)
    visible=visible_names(result,data,next(o["items"] for o in data["outfits"] if o["id"]=="warm"))
    for part in result.parts:part.obj.hide_render=part.obj.name not in visible


def main():
    global ASSETS, SOURCE
    parser=argparse.ArgumentParser();parser.add_argument("--validate-only",action="store_true");parser.add_argument("--no-preview",action="store_true");parser.add_argument("--grip-preview-only",action="store_true")
    parser.add_argument("--model-dir", type=Path, default=ASSETS)
    parser.add_argument("--source-dir", type=Path, default=SOURCE)
    args=parser.parse_args(sys.argv[sys.argv.index("--")+1:] if "--" in sys.argv else [])
    ASSETS, SOURCE = args.model_dir, args.source_dir
    if not args.validate_only:
        ASSETS.mkdir(parents=True, exist_ok=True)
        SOURCE.mkdir(parents=True, exist_ok=True)
    builder=WorkerBuilder();result=builder.build();data=wardrobe(builder);checks=validate(builder,data)
    map_hashes=surfaces.publish_maps(ASSETS,args.validate_only,publish)
    texture=ASSETS/(MODEL+"Atlas.png");texture_hash=atlas(texture,args.validate_only)
    face_data={"default_face_id":"face-01","items":[]}
    face_hashes=[]
    for i in range(6):
        name=MODEL+("" if i==0 else "Face"+str(i+1).zfill(2))+"Atlas.png"
        hashed=texture_hash if i==0 else atlas(ASSETS/name,args.validate_only,i)
        face={"id":"face-"+str(i+1).zfill(2),"texture":name}
        if i >= 4:
            face["has_blink_tile"]=True
        for hair_id in ("brunette","blond"):
            variant=MODEL+"Face"+str(i+1).zfill(2)+hair_id.title()+"Atlas.png"
            face[hair_id+"_texture"]=variant
            atlas(ASSETS/variant,args.validate_only,i,hair_id)
        face_data["items"].append(face)
        face_hashes.append(hashed)
    if len(set(face_hashes))!=len(face_hashes):raise RuntimeError("All authored faces must differ")
    reference=read_generated_png(texture)[2]
    for face in face_data["items"][1:]:
        width,height,pixels=read_generated_png(ASSETS/face["texture"])
        if (width,height)!=(512,512):raise RuntimeError("Face atlas dimensions differ")
        for y in range(512):
            end=(256 if face.get("has_blink_tile") else 384) if y>=384 else 512
            start=y*512*4
            if pixels[start:start+end*4]!=reference[start:start+end*4]:
                raise RuntimeError("Face variant changes clothing or body pixels")
    hair_hashes=[]
    for index,face in enumerate(face_data["items"]):
        reference=read_generated_png(ASSETS/face["texture"])[2]
        for hair_id in ("brunette","blond"):
            path=ASSETS/face[hair_id+"_texture"];width,height,pixels=read_generated_png(path)
            if (width,height)!=(512,512):raise RuntimeError("Hair atlas dimensions differ")
            changed=0
            for i in range(512*512):
                if pixels[i*4:i*4+4]==reference[i*4:i*4+4]:continue
                x=i%512-384;y=i//512-384
                if face.get("has_blink_tile") and -128<=x<0:
                    x+=128
                if not 0<=x<128 or not 0<=y<128 or y*128+x not in HAIR_MASKS[index]:
                    raise RuntimeError("Hair palette changes a non-hair pixel")
                changed+=1
            if not changed:raise RuntimeError("Hair palette must visibly differ")
            hair_hashes.append({"face_id":face["id"],"hair_id":hair_id,"sha256":hashlib.sha256(path.read_bytes()).hexdigest()})
    metrics=resident.measured(result)
    payload={"generator":Path(__file__).name,"version":VERSION,"role":MODEL,"catalog_model_id":"ordinary-worker-v1","anatomy_standard":"NpcHumanV2",
             "joint_surfaces":base.npc_joint_surfaces.joints.manifest(result),
             "height_scale":HEIGHT_SCALE,**metrics,"atlas_sha256":texture_hash,"atlas_size":[512,512],"palette_encoding":"linear",
             "body_shape":builder.body_shape,
             "parts":[{"name":p.obj.name,"color":list(p.color)} for p in result.parts],"wardrobe":data,"faces":face_data,"face_atlas_sha256":face_hashes,
             "geometry_signature":resident.geometry_signature(result),"validation":checks}
    payload["hair_colors"]=[{"id":name,"color":list(hex_to_linear_rgba(color))} for name,color in HAIR_COLORS.items()]
    payload["hand_size_scale"]=HAND_SIZE_SCALE
    payload["hand_girth_scale"]=HAND_GIRTH_SCALE
    payload["hand_grip"]=hand_grip_manifest(builder)
    payload["hair_atlas_sha256"]=hair_hashes
    payload["uv_signature"]=digest([(p.obj.name,[[round(float(v),7) for v in uv.uv] for uv in p.obj.data.uv_layers[0].data]) for p in result.parts])
    payload["surfaces"]=surfaces.manifest(result,data["items"],ITEM_FINISHES,map_hashes)
    payload["signature"]=digest(payload)
    publish(ASSETS/(MODEL+".json"),(json.dumps(payload,indent=2)+"\n").encode(),args.validate_only)
    if not args.validate_only:
        export_model(ASSETS/(MODEL+".fbx"),result)
        if not args.no_preview:
            if not args.grip_preview_only:previews(result,data,texture,face_data)
            grip_previews(result,data,texture)
        bpy.context.preferences.filepaths.save_version=0
        bpy.ops.wm.save_as_mainfile(filepath=str(SOURCE/(MODEL+".blend")))
    print(json.dumps({"model":MODEL,**metrics,**checks,"validated_only":args.validate_only}),flush=True)


if __name__=="__main__":main()
