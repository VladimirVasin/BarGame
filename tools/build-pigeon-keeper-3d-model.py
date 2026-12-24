"""One Ridge widower. Retain the worker's joints, clothing slots, speech and grip keys."""
import math
import sys
from pathlib import Path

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
    capture,
    portrait,
    sculpt,
    studio,
    swatch,
    worker,
)

OUT = ROOT / "Assets/Resources/City/PigeonLoft/Keeper.fbx"
PROFILE = ((1465,36,55,-45),(1486,57,69,-37),(1509,74,82,-24),(1535,85,84,-19),
           (1570,91,90,-15),(1598,98,94,-11),(1625,99,94,-9),(1654,99,96,-8),
           (1684,94,90,-3),(1710,75,66,0),(1728,44,41,2),(1735,4,6,3))
bell = sculpt._bell
shell = base.make_vertical_shell
oval = base.make_ellipsoid


def expression(name,p):
    x,_,z = Vector(p)*1000
    a = abs(x)
    side = 1 if x>0 else -1
    corner = bell(a,26,14)*bell(z,1536,11)
    lower = bell(a,0,20)*bell(z,1532,5)
    lids = bell(a,39,23)*bell(z,1598,8)
    brow = bell(a,25,20)*bell(z,1632,10)
    if name=="Tender":
        return Vector((side*.0025*corner,-.002*lids,.006*corner+.002*lids+.0015*brow))
    if name=="Strain":
        return Vector((-side*.002*brow,-.002*lower,.006*brow-.004*corner+.0018*lower))
    if name=="Tremble":
        return Vector((.0009*lower,-.0017*lower,-.0024*lower))
    if name=="Whistle":
        w = bell(a,0,27)*bell(z,1537,9)
        return Vector((-.22*x, -7, (z-1537)*.33))*.001*w
    return Vector()


def sculpt_keeper(src, keys):
    out = []
    for name in ("Tender","Strain","Tremble","Whistle","Tears"):
        keys[name] = []
    for i,p in enumerate(src):
        x,y,z = Vector(p)*1000
        a = abs(x)
        # Sunken cheeks between the cheekbone and slack jaw. The philtrum
        # follows the base of the bulb, without pushing the lips into profile.
        y += 8*bell(a,52,19)*bell(z,1548,22)-6*bell(a,47,19)*bell(z,1510,15)
        y += 15*max(0,1-(a/29)**2)*bell(z,1537,16)
        y -= 7*bell(a,10,10)*bell(z,1567,11)+5*bell(a,38,18)*bell(z,1597,5)
        x *= 1+.19*bell(a,11,9)*bell(z,1567,11)
        z -= 6*bell(a,0,15)*bell(z,1566,10)+2*bell(a,27,12)*bell(z,1537,10)
        if 1601<z<1624 and 19<a<56:
            z = 1612+(z-1612)*.81
            keys["Face.Blink"][i].z *= .81
        z -= (a-35)*.17*bell(a,40,22)*bell(z,1612,16)
        point = Vector((x,y,z))*.001
        out.append(point)
        for name in ("Tender","Strain","Tremble","Whistle","Tears"):
            keys[name].append(expression(name,point))
    return out


def details(append,front,ribbon,scalp):
    for side in (-1,1):
        def cheek(x,z,depth=.32,side=side):
            return front(side*x*.001,z*.001,depth*.001)
        # A broken overhanging brow, lid folds and fine creases, with a
        # glint that only emerges through the skin during a silent break.
        for j in range(9):
            x = 17+j*4.6
            z = 1634+4*math.sin(j*.51)-j*.59
            ribbon([(cheek(x-1,z-3),.001),(cheek(x+4,z+1,2),.0027),
                    (cheek(x+10,z+.7),.00045)],(4,0,4,8)[j%4],expression)
        for x0,z0,x1,z1,curve in ((22,1599,54,1598,4),(31,1594,53,1595,3),
                                   (52,1606,68,1601,1),(54,1609,69,1610,1),
                                   (20,1558,39,1529,-2),(33,1531,39,1516,2)):
            ribbon([(cheek(x0+(x1-x0)*t,z0+(z1-z0)*t-curve*math.sin(t*math.pi),.11),
                    .00015+.00048*math.sin(math.pi*t)) for t in (0,.23,.5,.77,1)],9,expression)
        def tear(key,p):
            return expression(key,p)+(Vector((0,-.00221,0)) if key=="Tears" else Vector())
        ribbon([(cheek(40+t*4,1605-t*(10+side*3),-1.9),.00065+.00038*t)
                for t in (0,.2,.4,.6,.8,1)],0,tear)
        # Grey temple hair interrupted by a long recession over the forehead.
        for j in range(34):
            a = side*(.87+j*.067)
            long = 1.38<abs(a)<1.86
            length = (.054 if long else .089)+.011*math.sin(2.9*j)
            ribbon([(scalp(a+side*(.26*t+.05*math.sin(3*t)),1.687-length*t,.001+.005*t*t),
                    .001+.0065*math.sin(2.6*(t+.14)) if t<1 else .0005)
                    for t in (0,.36,.68,.90,1)],(0,8,0,8)[j%4])
        for j in range(111):
            x = 1+59*((j*.618)%1)
            z = 1472+((j*27.319)%51)+.59*x+4*math.sin(j*2.12)
            if x<34 and 1522<z<1545:
                continue
            ribbon([(cheek(x,z,.28),.00077),(cheek(x+.52,z-3,.55),.00034)],
                   (4,8,0,4,4)[j%5],expression)
        for j in range(20):
            x = 4+29*((j*.681)%1)
            z = 1546+(j%3)*1.8-3*x/30
            ribbon([(cheek(x,z),.0007),(cheek(x+.4,z-2.2,.54),.00021)],(4,8,0)[j%3],expression)
    for h in (1.644,1.651,1.658):
        ribbon([(front(i*.006,h+.0008*math.sin(i),.00014),.00052*(1-abs(i)/9))
                for i in range(-8,9)],9,expression)


def merge(*items):
    verts, faces = [], []
    for points,polys in items:
        faces.extend(tuple(i+len(verts) for i in f) for f in polys)
        verts.extend(points)
    return verts,faces


def tone(obj,poly,index):
    for loop in poly.loop_indices:
        obj.data.uv_layers.active.data[loop].uv = swatch(index)


class Keeper(CounterWorker):
    def cap(self):
        self.item("headwear.everyday")
        verts,faces = shell(((1.667,.103,.106,-.009),(1.671,.125,.134,-.018),
                              (1.698,.13,.146,-.018),(1.724,.103,.117,-.014),
                              (1.742,.061,.070,-.009),(1.748,.012,.013,-.01)),64)
        for i,v in enumerate(verts):
            a = math.tau*(i%64)/64
            v.x += .013*worker.cuts.fade((v.z-1.67)/.06)
            v.z += .106*v.x+.139*v.y-.0038*math.cos(a*8)
            v.y *= 1-.019*math.cos(a*8)
        parts = [(verts,faces),oval((.013,-.010,1.747),(.012,.012,.006),10,4)]
        for i in range(0,64,8):
            parts.append(worker.tube([verts[i+k*64] for k in range(6)],[.0016]*6,5))
        self.add("CLO_Hat_everydayCrown",merge(*parts),"head","cap_everyday")
        band = shell(((1.651,.103,.104,-.01),(1.657,.106,.109,-.012),(1.679,.107,.11,-.012)),24)
        for v in band[0]:
            v.z += .091*v.x+.04*v.y
        self.add("CLO_Hat_everydayBand",band,"head","seam")
        peak = oval((0,-.113,1.654),(.092,.058,.007),22,4)
        for v in peak[0]:
            v.z += .09*v.x-1.52*v.x**2+.098*(v.y+.11)
        self.add("CLO_Hat_everydayPeak",peak,"head","cap_everyday")

    def jacket(self):
        self.item("outerwear.work")
        self.trunk("CLO_Outer_workBody",((.885,.179,.129,.01),(.91,.19,.139,.009),
                   (1.06,.195,.141,.008),(1.21,.196,.14,.001),(1.335,.212,.137,-.008),
                   (1.394,.203,.116,-.012),(1.428,.096,.092,-.013)),"outer_work",sides=24)
        for side in ("L","R"):
            self.arm("CLO_Outer_workSleeve."+side,side,
                     (.056,.081,.079,.068,.061,.063,.055,.045,.038),"outer_work",sides=14)
        body.tailor_clothes(self)
        self.result.parts[:] = [p for p in self.result.parts if "Sleeve." not in p.obj.name]
        coat = self.sew()
        cloth = BVHTree.FromPolygons([v.co+coat.location for v in coat.data.vertices],
                                    [tuple(f.vertices) for f in coat.data.polygons])

        def seat(x,z,relief=.005):
            p = cloth.ray_cast((x,-.4,z),(0,1,0))[0]
            if p is None:
                raise ValueError((x,z))
            return p-Vector((0,relief,0))

        def panel(fn,n=12,m=10):
            points = [fn(i/n,j/m) for j in range(m+1) for i in range(n+1)]
            polys = [(a,a+1,a+n+2,a+n+1) for j in range(m) for a in range(j*(n+1),j*(n+1)+n)]
            return worker.cloth_panel((points,polys),.003)

        def sewn(name,geometry):
            part = self.add("CLO_Outer_work"+name,geometry,"spine","outer_work")
            self.weights(part,[self.trunk_weight(v.co.z+part.location.z) for v in part.data.vertices])
            return part

        # The sweater, shirt points and jacket opening share the upper torso weights.
        knit = panel(lambda u,t:seat((2*u-1)*(.012+.085*t),1.18+.234*t,.006+.004*math.sin(math.pi*t)),16,18)
        rib = shell(((1.385,.104,.121,-.017),(1.411,.104,.119,-.019),
                     (1.44,.088,.100,-.021),(1.448,.083,.090,-.017)),24)
        sewn("PocketFlap.L",merge(knit,rib))
        corners, trim, darning = [],[],[]
        for s,side in ((1,"L"),(-1,"R")):
            def leaf(u,t,s=s):
                tip = 1.336 if s==1 else 1.379
                x = s*(.072-.023*t)+(.001+.036*t)*(2*u-1)
                return seat(x,tip+(1.411-tip)*t,.016+.006*(1-t))
            corners.append(panel(leaf))
            trim.append(panel(lambda u,t,s=s:seat(s*(.014+.094*t)+(.012+.048*t)*(u-.5),
                                                   1.18+.238*t,.017),4,18))
            patches = panel(lambda u,t,s=s:seat(s*.099+.116*(u-.5),.966+.135*t+.014*u*s,
                                                     .007+.005*math.sin(t*math.pi)))
            lip = panel(lambda u,t,s=s:seat(s*.099+.119*(u-.5),1.088+.019*t+.014*u*s,.014),12,2)
            sewn("Pocket."+side,merge(patches,lip))
        for i in range(8):
            x = -.146+i*.006
            darning.append(worker.tube([seat(x,1.015+i*.0009,.012),
                                       seat(x+.003,1.026+i*.0009,.015)],[.0012]*2,5))
        # Two little down feathers caught against the chest seam, one white chalk mark.
        for x,z in ((.135,1.239),(-.118,1.317)):
            pts = [seat(x+.009*t,z+.029*t,.007) for t in (0,.3,.75,1)]
            darning.append(worker.tube(pts,[.0006,.005,.003,.00025],6,.46))
        darning.append(oval(seat(-.167,1.366,.002),(.008,.006,.005),9,4))
        for j in range(13):
            darning.append(oval(seat(-.161+.015*math.sin(j),1.366-.002*j,.003),(.002,.002,.003),6,3))
        sewn("PocketFlap.R",merge(*corners))
        seam = [seat(.009,.901+i*.01,.004) for i in range(29)]
        sewn("Button0",merge(*trim,worker.tube(seam,[.003]*len(seam),5)))
        sewn("Button1",merge(*(oval(seat(0,z,.009),(.011,.005,.011),12,4) for z in (.933,1.086,1.165))))
        sewn("Button2",merge(*darning))
        sewn("Button3",oval(seat(0,1.008,.01),(.013,.006,.013),10,4))
        return coat

    def hand_details(self,obj):
        # Generate the wedding band from the same two finger loops in EVERY grip.
        # The back of the hand has tendons, raised knuckles and sun spots.
        finger = "Finger" in obj.name
        shapes = [(k.name,[p.co.copy() for p in k.data]) for k in obj.data.shape_keys.key_blocks]
        polys = [tuple(p.vertices) for p in obj.data.polygons]
        self.detail_start[obj.name] = len(polys)
        def extra(points):
            if finger:
                rings = []
                for t in (.25,.30,.50,.55):
                    ring = [a.lerp(b,t) for a,b in zip(points[:7],points[7:14])]
                    c = sum(ring,Vector())/7
                    rings.extend(c+(p-c)*(1.03 if t in (.25,.55) else 1.15) for p in ring)
                return rings,[(i+j,i+(j+1)%7,i+7+(j+1)%7,i+j+7) for i in (0,7,14) for j in range(7)]
            features = []
            for j in (6,7,8,9):
                path = [points[i+j] for i in (10,20,30)]
                features.append(worker.tube(path,[.0008,.0016,.0028],5))
                features.append(oval(path[-1],(.0038,.0038,.0038),6,3))
            for j in range(9):
                p = points[17+j%3].lerp(points[27+j%3],.12+.098*j)
                features.append(oval(p,(.0017,.0018,.0015),5,3))
            return merge(*features)
        verts = shapes[0][1]
        obj.shape_key_clear()
        obj.data.clear_geometry()
        pts,faces = merge((verts,polys),extra(verts))
        obj.data.from_pydata(pts,[],faces)
        self.weights(obj,[{"hand."+obj.name[-1]:1.}]*len(obj.data.vertices))
        for name,points in shapes:
            key = obj.shape_key_add(name=name,from_mix=False)
            for dst,src in zip(key.data,points+extra(points)[0],strict=True):
                dst.co = src
            key.value = 0.

    def build_keeper(self):
        self.begin("Keeper")
        face = portrait(self,PROFILE,sculpt_keeper,details)
        self.hands()
        self.detail_start = {}
        keep = ("GEO_HandThumb.R","GEO_HandFinger2.R","GEO_HandPalm.R","GEO_HandPalm.L")
        self.result.parts[:] = [p for p in self.result.parts if p.obj==face or p.obj.name in keep]
        for name in keep[1:]:
            self.hand_details(bpy.data.objects[name])
        self.item("trousers.work")
        self.trousers("work")
        coat = self.jacket()
        self.cap()
        self.item("boots.work")
        self.boots("work")
        self.result.parts[:] = [p for p in self.result.parts if "Eyestay" not in p.obj.name and "CargoPocket" not in p.obj.name]
        for part in self.result.parts:
            obj = part.obj
            name = obj.name
            if obj==face:
                for poly in obj.data.polygons:
                    p = poly.center+obj.location
                    if abs(obj.data.uv_layers.active.data[poly.loop_start].uv.x-swatch(10)[0])>.0001:
                        continue
                    if p.y<-.129 and abs(p.x)<.023 and 1.55<p.z<1.582:
                        tone(obj,poly,6)
                continue
            if "Trousers" in name:
                for v in obj.data.vertices:
                    p = v.co+obj.location
                    fullness = bell(p.z,.57,.22)
                    p.x += (p.x-math.copysign(.098,p.x))*(.14*fullness-.23*worker.cuts.fade((.24-p.z)/.06))
                    p.y += p.y*(.21*fullness-.23*worker.cuts.fade((.24-p.z)/.06))-.009*bell(p.z,.51,.06)
                    v.co = p-obj.location
            if "workShaft" in name:
                worker.surfaces.assign_chart(part,"rib")
            elif "workShoe" in name:
                worker.surfaces.assign_chart(part,"rubber")
            elif "PocketFlap.L" in name:
                worker.surfaces.assign_chart(part,"rib")
            elif "PocketFlap.R" in name:
                worker.surfaces.assign_chart(part,"flannel")
                for f in obj.data.polygons:
                    row,col = divmod(f.index%120,12)
                    tone(obj,f,3 if row%5==1 and col%5==1 else 4 if row%5==1 or col%5==1 else 8)
            else:
                self.uv(part)
            if name in keep[1:]:
                for f in obj.data.polygons[self.detail_start[name]:]:
                    if "Finger" in name:
                        tone(obj,f,8 if f.index%7 else 4)
                    elif f.index>=len(obj.data.polygons)-9*15:
                        tone(obj,f,5)
            if obj==coat:
                for f in obj.data.polygons:
                    p = f.center+obj.location
                    if abs(p.x)>.23 and 1.035<p.z<1.20 and p.y>.028:
                        tone(obj,f,8)
        result = self.finish(face,coat)
        self.garment_shapes(*(p.obj for p in result.parts if p.obj not in (face,coat)))
        # Opposition morph for the idle ring gesture. The ordinary thumb
        # stays available to every cylindrical and bowl contact.
        thumb = bpy.data.objects["GEO_HandThumb.R"]
        bone = base.BONE_BY_NAME["hand.R"]
        a = Vector(bone.head)
        d = (Vector(bone.tail)-a).normalized()
        across = (Vector((0,1,0))-d*d.y).normalized()
        normal = d.cross(across).normalized()
        key = thumb.shape_key_add(name="TurnBand",from_mix=False)
        path = [a+(d*u+across*v+normal*w)*worker.HAND_SIZE_SCALE for u,v,w in
                ((.018,-.023,0),(.041,-.019,.021),(.058,.006,.019))]
        closed = worker.tube(path,[r*worker.HAND_SIZE_SCALE*worker.HAND_GIRTH_SCALE
                                   for r in (.014,.013,.009)],8,.82)[0]
        for v,p in zip(key.data,closed,strict=True):
            v.co = p-thumb.location
        key.value = 0.
        return result


COLOURS = {"CLO_Outer_workButton0":"455660","CLO_Outer_workButton1":"403B34",
           "CLO_Outer_workButton2":"E6DEC6","CLO_Outer_workButton3":"A4946B",
           "CLO_Outer_workPocketFlap.L":"A47D44","CLO_Outer_workPocketFlap.R":"C3B39D",
           "CLO_Outer_work":"697B84","CLO_Hat_everydayBand":"504034","CLO_Hat":"75604D",
           "CLO_Trousers":"524F49","CLO_Boot_workShaft":"968B77","CLO_Boot":"383632"}


def review(builder):
    builder.active_item = None
    builder.trunk("PreviewNeck",((1.387,.085,.068,-.002),(1.417,.073,.063,-.010),
                  (1.447,.061,.055,-.016),(1.471,.061,.054,-.020),(1.50,.055,.054,-.022)), "skin","body",16)
    builder.uv(builder.result.parts[-1])
    scene,cam = studio(builder)
    selected = {p.obj for p in builder.result.parts}
    for obj in bpy.context.scene.objects:
        if obj.type=="MESH" and obj not in selected and not obj.name.startswith("GEO_Hand"):
            obj.hide_render = True
    for obj in selected:
        if obj.name.startswith("CLO_"):
            obj.color = worker.hex_to_linear_rgba(next(c for k,c in COLOURS.items() if obj.name.startswith(k)))
            obj.data.shape_keys.key_blocks["BodyShape.Slim"].value = .54
    keys = bpy.data.objects["GEO_FaceSurface"].data.shape_keys.key_blocks
    for label,loc,h,size in (("Face",(.78,-3,1.60),1.59,.425),("Profile",(-3,-.7,1.57),1.595,.43),
                             ("Coat",(-.55,-3,1.35),1.286,1.08),("Stand",(1.18,-3,1.29),.908,1.93),
                             ("Soft",(-1.4,-3,1.60),1.59,.43),("Grief",(.6,-3,1.6),1.59,.43)):
        keys["Tender"].value = float(label=="Soft")
        for key in ("Face.Blink","Strain","Tears"):
            keys[key].value = float(label=="Grief")
        capture(scene,cam,builder,"LoftKeeper"+label,loc,h,size,base.CITIZEN_HANGING_ARMS)


if __name__=="__main__":
    keeper = Keeper()
    model = keeper.build_keeper()
    if "--validate-only" not in sys.argv:
        worker.export_model(OUT,model)
    if "--review" in sys.argv:
        review(keeper)
