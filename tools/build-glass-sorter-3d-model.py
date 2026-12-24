"""Fitted glass sorter, on the town worker's bind pose and grip frames."""
import math
import sys
from pathlib import Path

import bmesh
import bpy
from mathutils import Vector
from mathutils.bvhtree import BVHTree

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parent))
from counter_worker import (
    ROOT,
    CounterWorker,
    base,
    body,
    portrait,
    sculpt,
    swatch,
    worker,
)

OUT = ROOT / "Assets/Resources/City/GlassReturn/Sorter.fbx"
PROFILE = ((1465,48,55,-34),(1486,79,84,-24),(1509,96,91,-24),(1541,109,99,-23),
           (1570,114,100,-22),(1598,111,97,-21),(1625,107,96,-18),(1654,106,93,-13),
           (1684,96,86,-8),(1710,79,69,-2),(1728,46,41,2),(1735,5,6,4))


def sculpt_sorter(src, keys):
    points = []
    bell = sculpt._bell
    for i, xyz in enumerate(src):
        x,y,z = (q*1000 for q in xyz)
        a = abs(x)
        y += 16*max(0,1-(a/32)**2)*bell(z,1537,17)
        # A healed asymmetric bridge, fleshy tip and heavy lower lids.
        x -= 4.6*bell(z,1587,15)*bell(a,0,16)
        x += math.copysign(3.1,x)*bell(a,14,8)*bell(z,1568,10)
        y -= 6*bell(z,1572,15)*bell(a,8,16)
        y -= 4*bell(z,1599,5)*bell(a,37,20)
        y -= 5*bell(z,1631,9)*bell(a,36,22)
        if 1601 < z < 1623 and 19 < a < 55:
            z = 1612 + (z-1612)*.73
            keys["Face.Blink"][i].z *= .73
        points.append(Vector((x,y,z))*.001)
    return points


def details(append, front, ribbon, scalp):
    def stroke(side, points, pigment):
        ribbon([(front(side*x*.001, z*.001, r*.00052),r*.001) for x,z,r in points],pigment)
    for s in (-1,1):
        append(*base.make_ellipsoid((s*.108,-.006,1.578),(.019,.026,.040),12,6),10)
        ribbon([(Vector((s*.118,-.021,1.554)),.004),
                (Vector((s*.122,-.025,1.582)),.006),
                (Vector((s*.118,-.018,1.6)),.002)],9)
        for i in range(5):
            stroke(s,[(1,1552-i*1.9,1.2),(11,1552-i*2,3.4),(23,1549-i*1.8,3.2),
                      (32+i*.8,1541-i,1.1)],(4,4,8,4,4)[i])
        for j in range(7):
            stroke(s,[(17,1630+j*.6,.6),(29,1635+j*.8,1.6),(43,1633+j*.7,1.3),
                      (56+j,1627+j*.6,.35)],0 if j in (2,5) else 4)
        stroke(s,[(21,1600,.22),(36,1595,.86),(55,1599,.32)],9)
        stroke(s,[(25,1560,.35),(39,1549,.78),(48,1529,.26)],9)
        for j in range(5):
            x = 49+j*4
            stroke(s,[(x,1588-j%3,.12),(x+3,1584-j%2,.32),(x+1,1581-j%3,.14)],5)
        # Stubble follows the jaw surface, staying clear of the animated lip line.
        for j in range(79):
            z = 1484 + (j*13%66)
            x = 3 + j*29%65
            if z>1516 and x<42: continue
            stroke(s,[(x,z,.55),(x+.35,z-1.9,.15)],4 if j%3 else 8)
    stroke(-1,[(37,1624,.3),(39,1636,1.4),(42,1647,.6)],8)
    for h in (1650,1659):
        stroke(1,[(-47,h,.15),(-17,h-2,.58),(18,h-1,.6),(46,h+2,.14)],9)
    # Thin swept strands, a high bare forehead and two silver side patches.
    for s in (-1,1):
        for j in range(43):
            a = .93+j*.053
            low = 1.594-.06*worker.cuts.fade((a-1.53)/.8)+.097*worker.cuts.fade((1.28-a)/.29)
            ribbon([(scalp(s*(a+t*.32),low+(1.727-low)*t,.0015),r)
                    for t,r in ((0,.001),(.24,.006),(.57,.007),(.81,.006),(1,.001))],
                   0 if j%4==0 else 4)
    for j in range(21):
        a = -.32+j*.058
        ribbon([(scalp(a+2.56*t,1.696+.026*math.sin(t*math.pi)-.012*t,.007),r)
                for t,r in ((0,.0006),(.23,.0036),(.46,.0042),(.7,.0032),(1,.0006))],4 if j%3 else 0)


class Sorter(CounterWorker):
    def rolled(self, side):
        bone = "forearm."+side
        arm = base.BONE_BY_NAME[bone]
        start,end = Vector(arm.head),Vector(arm.tail)
        sleeve = bpy.data.objects["CLO_Outer_workSleeve."+side]
        for row, amount in enumerate((1,1,1.17,1.21,1.23,1.23,1.2,1.17,1.17,1.17)):
            ring = sleeve.data.vertices[row*14:(row+1)*14]
            mid = sum((v.co for v in ring),Vector())/14
            for v in ring:
                v.co = mid+(v.co-mid)*amount
        for row,(t,r) in enumerate(((.238,.069),(.258,.072),(.31,.071),(.326,.067),(.36,.068),(.362,.053)),10):
            ring = sleeve.data.vertices[row*14:(row+1)*14]
            mid = sum((v.co for v in ring),Vector())/14
            for v in ring:
                v.co = start.lerp(end,t)+(v.co-mid).normalized()*r-sleeve.location
        points,faces = worker.tube([start.lerp(end,t) for t in (.24,.39,.57,.82,.98,1.04)],
                                  [.052,.054,.050,.036,.029,.024],14,.91)
        # The metal watch sits on the uncovered wrist.
        self.watch = len(faces)
        if side == "R":
            def join(geom):
                verts, polys = geom
                first=len(points)
                points.extend(verts)
                faces.extend(tuple(k+first for k in p) for p in polys)
            join(worker.tube([start.lerp(end,t) for t in (.824,.894)],[.039,.037],12))
            axis = (end-start).normalized()
            centre = start.lerp(end,.86)+axis.cross(Vector((0,1,0))).normalized()*.036
            join(base.make_ellipsoid(centre,(.021,.021,.010),12,5))
        obj = self.add("GEO_Arm."+side,(points,faces),bone,"skin","body")
        self.weights(obj,[{bone:1.} for _ in points])

    def neckline(self, face, centre_y):
        # Continue the actual mandibular perimeter through the nape to the
        # trapezius. No second skin intersects the rotating jaw.
        mesh=bmesh.new()
        mesh.from_mesh(face.data)
        uv=mesh.loops.layers.uv.active
        shapes=list(mesh.verts.layers.shape.values())
        cap=min((f for f in mesh.faces if len(f.verts)>20),key=lambda f:f.calc_center_median().z)
        rim=list(cap.verts)
        mesh.faces.remove(cap)
        original=len(mesh.verts)
        _, rx, ry, _ = PROFILE[0]
        angles=[]
        for v in rim:
            p=v.co+face.location
            angles.append(math.atan2(p.x / rx, (centre_y - p.y) / ry))
        # Successively widen the underside behind the chin. The front
        # contracts below the jaw, while the nape bends outward to the back.
        for v,a in zip(rim,angles):
            p=v.co+face.location
            rear=(1-math.cos(a))*.5
            p.x=.068*math.sin(a)
            p.y=-.092+.135*rear
            p.z=1.458+.008*rear
            delta=p-face.location-v.co
            v.co+=delta
            for shape in shapes:
                v[shape]+=delta
        weights=[{"head":1.} for _ in range(original)]
        for h,width,front,back,rise,head,neck in (
                (1.453,.068,-.083,.045,.006,.80,.20),
                (1.445,.072,-.080,.050,.004,.47,.53),
                (1.434,.079,-.083,.058,.003,.18,.74),
                (1.422,.091,-.089,.072,.002,.04,.59),
                (1.407,.111,-.097,.082,0,0,.24),
                (1.384,.146,-.104,.094,0,0,0)):
            lower=[]
            for a in angles:
                rear=(1-math.cos(a))*.5
                p=Vector((width*math.sin(a),front+(back-front)*rear,h+rise*rear))
                v=mesh.verts.new(p-face.location)
                for shape in shapes:
                    v[shape]=v.co
                weights.append({"head":head,"neck":neck,"chest":max(0,1-head-neck)})
                lower.append(v)
            for i in range(len(rim)):
                f=mesh.faces.new((rim[i-1],rim[i],lower[i],lower[i-1]))
                f.smooth=True
                for loop in f.loops:
                    loop[uv].uv=swatch(10)
            rim=lower
        for loop in mesh.faces.new(rim).loops:
            loop[uv].uv=swatch(10)
        mesh.normal_update()
        mesh.to_mesh(face.data)
        mesh.free()
        self.weights(face,weights)

    def fittings(self):
        self.begin("GlassSorter")
        face = portrait(self,PROFILE,sculpt_sorter,details)
        # Keep eye and mouth heights near the original action sockets. Resize
        # every expression about the same pivot, ears and whiskers included.
        pivot = Vector((0,-.023,1.57)) - face.location
        scale = .86
        offset = Vector((0, -.007, -.021))
        for key in face.data.shape_keys.key_blocks:
            for v in key.data:
                v.co = pivot + (v.co - pivot) * scale + offset
        for v in face.data.vertices:
            v.co = face.data.shape_keys.key_blocks[0].data[v.index].co
        centre_y = (pivot + face.location).y
        self.neckline(face, centre_y + (PROFILE[0][3] * .001 - centre_y) * scale + offset.y)
        self.apron()
        self.item("outerwear.work")
        self.outer("work")
        body.tailor_clothes(self)
        for side in ("L","R"):
            self.rolled(side)
        self.hands()
        self.item("gloves.work")
        self.hands(gloves=True)
        self.result.parts[:] = [p for p in self.result.parts if
            p.obj.name.startswith(("GEO_FaceSurface","CLO_Apron","CLO_Outer_workBody","GEO_Arm."))
            or p.obj.name == "GEO_HandFinger0.R" or (p.obj.name.startswith("CLO_Glove") and p.obj.name.endswith(".L"))]
        coat = self.sew()
        for part in self.result.parts:
            obj = part.obj
            if obj == coat or obj.name.startswith("CLO_Apron"):
                for v in obj.data.vertices:
                    p = v.co + obj.location
                    # Ease over the belly and the side seam, fading out
                    # along the sleeve to preserve the elbow and cuff frames.
                    bib = obj != coat
                    side = worker.cuts.fade((.397-abs(p.x))/.167)
                    front = worker.cuts.fade(-p.y/.105)
                    belly = sculpt._bell(p.z,1.062,.196)
                    chest = sculpt._bell(p.z,1.295,.158)
                    expand = (.26*belly+.16*chest)*side
                    if bib:
                        expand += .13
                    v.co.x += p.x*expand
                    v.co.y += side*((.20*belly+.15*chest)*p.y-.067*belly*front)
                    if bib:
                        v.co.y -= .009*front
                    if obj.name.startswith("CLO_ApronStrap") and p.y>0:
                        v.co.y -= .053*worker.cuts.fade(p.y/.15)
                    if obj.name=="CLO_ApronPanel":
                        # Wrap the side edges around the stomach rather than
                        # widening the whole lower bib into a flat board.
                        v.co.y += .046*(abs(v.co.x+obj.location.x)/.214)**2*belly
                    if obj.name=="CLO_ApronPocket":
                        v.co.y += .046*(abs(v.co.x+obj.location.x)/.214)**2*belly
                    if obj.name == "CLO_ApronPanel" and p.z<.8:
                        v.co.z -= .108
            if obj.name.startswith("CLO_Apron"):
                worker.surfaces.assign_chart(part,"rubber")
            else:
                self.uv(part)
            for f in obj.data.polygons:
                tint=None
                if obj.name=="GEO_Arm.R" and f.index>=self.watch:
                    tint=4 if f.index<self.watch+14 else 0
                if obj.name=="GEO_HandFinger0.R" and min(f.vertices)<7 and max(f.vertices)>=7:
                    tint=8
                if tint is not None:
                    for i in f.loop_indices:
                        obj.data.uv_layers.active.data[i].uv=swatch(tint)
            if obj.name.startswith("CLO_Glove"):
                old=obj.name.replace("CLO_Glove","GEO_Hand")
                bpy.data.objects[old].name="Unused"+old
                obj.name=old
        # The grey vest inset is stitched to the open jacket, reusing the
        # stock top fastener slot and the exact sampled chest profile.
        top = "CLO_Outer_workButton3"
        bpy.data.objects[top].name = "UnusedButton"
        cloth = BVHTree.FromPolygons([v.co+coat.location for v in coat.data.vertices],
                                     [tuple(f.vertices) for f in coat.data.polygons])
        verts,polys=[],[]
        for j,(z,w) in enumerate(((1.314,.005),(1.34,.023),(1.38,.054),(1.398,.067),(1.422,.071))):
            for k in range(9):
                x=(k-4)*w/4
                h=z-(1-((k-4)/4)**2)*.022*(j==4)
                hit=cloth.ray_cast((x,-.44,h),(0,1,0))[0]
                verts.append((x,hit.y-.004,h))
                if k and j:
                    i=j*9+k
                    polys.append((i-10,i-9,i,i-1))
        self.item("outerwear.work")
        inset=self.add(top,worker.cloth_panel((verts,polys)),"chest","outer_work")
        self.weights(inset,[self.trunk_weight(v.co.z+inset.location.z) for v in inset.data.vertices])
        worker.surfaces.assign_chart(self.result.parts[-1],"shirt")
        parts = self.finish(face,coat)
        self.garment_shapes(*(p.obj for p in parts.parts if p.obj not in (face,coat)))
        return parts


if __name__ == "__main__":
    result=Sorter().fittings()
    if "--validate-only" not in sys.argv:
        worker.export_model(OUT,result)
    print("Sorter triangles",sum(len(f.vertices)-2 for p in result.parts for f in p.obj.data.polygons))
