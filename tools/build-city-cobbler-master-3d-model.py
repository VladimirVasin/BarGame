"""The Ridge cobbler. One skinned portrait and a removable pair of horn spectacles."""
import math
import sys
from pathlib import Path

import bpy
from mathutils import Vector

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

OUT = ROOT / "Assets/Resources/City/Cobbler/Master.fbx"
PROFILE = ((1465,31,50,-47),(1486,51,65,-36),(1509,66,80,-21),(1535,78,82,-17),
           (1570,89,94,-14),(1598,98,96,-12),(1625,99,96,-9),(1654,96,93,-6),
           (1684,90,88,-3),(1710,72,68,0),(1728,42,42,2),(1735,5,6,3))
bell = sculpt._bell
tube = worker.tube
oval = base.make_ellipsoid


def union(parts):
    pts, faces = [], []
    for vertices, loops in parts:
        faces.extend(tuple(len(pts)+i for i in loop) for loop in loops)
        pts.extend(vertices)
    return pts, faces


def pigment(obj, face, index):
    for loop in face.loop_indices:
        obj.data.uv_layers.active.data[loop].uv = swatch(index)


def sculpt_master(src, keys):
    out = []
    keys["Peer"] = []
    for i,p in enumerate(src):
        x,y,z = Vector(p)*1000
        a = abs(x)
        y += 9*bell(a,49,18)*bell(z,1540,23)+13*max(0,1-(a/29)**2)*bell(z,1537,14)
        y -= 9*bell(a,3,14)*bell(z,1569,16)+6*bell(a,40,18)*bell(z,1597,6)
        x *= 1+.23*bell(a,12,8)*bell(z,1567,11)
        z -= 6*bell(a,0,16)*bell(z,1567,10)+3*bell(a,24,12)*bell(z,1539,11)
        if 1601 < z < 1624 and 19 < a < 56:
            # The clouded left eye looks slightly out. The working eye narrows.
            z = 1612+(z-1612)*(.86 if x>0 else .73)
            if x>0:
                x += 3*bell(a,37,11)
            keys["Face.Blink"][i].z *= .86 if x>0 else .73
        z -= (a-35)*.14*bell(a,44,22)*bell(z,1612,16)
        out.append(Vector((x,y,z))*.001)
        keys["Peer"].append(keys["Face.Blink"][i]*(.21 if x>0 else .57)
                            + Vector((0,-.001,-.005))*bell(a,35,20)*bell(z,1634,8))
    return out


def features(append, front, ribbon, scalp):
    for sign in (-1,1):
        def pt(x,z,h=.36,s=sign):
            return front(s*x*.001,z*.001,h*.001)
        for j in range(13):
            x = 14+j*3.5
            z = 1630+6*math.sin(j*.37)-j*.32
            ribbon([(pt(x,z-2),.0015),(pt(x+3,z+1,3),.0034),
                    (pt(x+10,z+4*(j%3),1.1),.0003)],(4,8,4,0)[j%4])
        for x,z,end,dz,bow in ((22,1601,54,-2,5),(27,1594,54,-1,4),(51,1605,68,-7,1),
                               (52,1608,72,0,1),(18,1559,34,-31,-2),(29,1530,37,-18,2)):
            ribbon([(pt(x+t*(end-x),z+dz*t-bow*math.sin(math.pi*t),.22),
                     .00018+.00058*math.sin(math.pi*t)) for t in (0,.25,.5,.75,1)],9)
        for j in range(23):
            x = 1+j*1.05
            z = 1550-.19*x+math.sin(j*3)
            ribbon([(pt(x,z),.0016),(pt(x+3,z-4,3),.0024),
                    (pt(x+7,z-8-.21*x,2),.0005)],(8,4,8,0,4)[j%5])
        for j in range(108):
            x = 1+50*((j*.618)%1)
            z = 1475+((j*17.237)%47)+.68*x
            if x<33 and z>1522:
                continue
            ribbon([(pt(x,z,.35),.0007),(pt(x+.45,z-2.8,.52),.00023)],(4,8,0,4)[j%4])
        for j in range(51):
            a = sign*(1.08+j*.041)
            top = 1.651+.018*math.sin(j*.042)+.007*math.sin(j*2.81)
            ribbon([(scalp(a+sign*.4*t,top-t*(.048+.023*math.sin(j*3.16)),.002+.003*t),
                     .0004+.0036*math.sin(math.pi*t)) for t in (0,.32,.63,.94,1)],(0,4,0,8)[j%4])
        append(*oval((sign*.111,-.005,1.587),(.026,.026,.048),12,7),10)
        ribbon([(Vector((sign*(.111+.017*math.cos(t)),-.024,1.588+.034*math.sin(t))),.0036)
                for t in (-1.4,-.6,.1,.8,1.4,2,2.6)],6)
    for h in (1.645,1.652,1.661,1.669):
        ribbon([(front(i*.006,h+.0007*math.sin(i)+.000046*i*i,.00022),
                 .00082*(1-abs(i)/10)) for i in range(-9,10)],9)


def spectacles(builder):
    horn, glass, edges, tape = [], [], [], []
    for s in (-1,1):
        def rim(a, depth=0, size=1, s=s):
            x = math.cos(a)
            z = math.sin(a)
            return Vector((s*.047+.0355*size*x,
                           -.132+.013*x*s+depth,1.611+.002*s+.029*size*z+.002*x))
        ring = [rim(math.tau*i/32) for i in range(33)]
        horn.append(tube(ring,[.0046 if p.z>1.617 else .0032 for p in ring],8))
        edges.append(tube([rim(math.tau*i/32,-.003,.94) for i in range(33)],[.0024]*33,6))
        # Biconvex glass, a visible bevel and a thin clear centre.
        rings = [[rim(math.tau*i/32,d,r) for i in range(32)] for r,d in
                 ((.47,-.008),(.94,-.005),(.963,.003),(.51,.006))]
        glass.append(([v for ring in rings for v in ring],[tuple(range(32)),tuple(reversed(range(96,128)))]
                      + [(i*32+j,(i+1)*32+j,(i+1)*32+(j+1)%32,i*32+(j+1)%32)
                         for i in range(3) for j in range(32)]))
        horn.append(tube([rim(0 if s==1 else math.pi),Vector((s*.099,-.104,1.617)),
                          Vector((s*.111,-.034,1.628)),Vector((s*.111,.004,1.626)),
                          Vector((s*.112,.021,1.594))],[.004,.006,.004,.005,.0035],8))
        if s<0:
            a,b = Vector((s*.099,-.104,1.617)),Vector((s*.111,-.034,1.628))
            for j in range(6):
                tape.append(tube([a.lerp(b,t) for t in (.22+.054*j,.278+.054*j)],
                                 [.007,.0066],8))
    horn.append(tube([(-.015,-.144,1.615),(0,-.147,1.619),(.015,-.144,1.618)],[.004]*3,8))
    for sign in (-1,1):
        horn.append(tube([(sign*.013,-.144,1.608),(sign*.012,-.121,1.601)],[.003,.005],7))
    frame = builder.add_part("CobblerHorn",union(horn+edges+tape),"head","facial_atlas","white")
    layer = frame.data.uv_layers.new()
    end, edge_end = len(union(horn)[1]), len(union(horn+edges)[1])
    for f in frame.data.polygons:
        index = 7 if f.index<end else 0 if f.index<edge_end else 2
        for loop in f.loop_indices:
            layer.data[loop].uv = swatch(index)
    builder.add_part("CobblerLenses",union(glass),"head","glass","white")

class Master(CounterWorker):
    def cardigan(self):
        # Sew the worker pattern before assigning the fitted cardigan slot.
        self.item("outerwear.cardigan")
        self.trunk("CLO_Outer_workBody",((.913,.185,.133,.008),(.945,.195,.142,.012),
                   (1.062,.186,.133,.008),(1.21,.184,.137,.003),(1.335,.208,.135,-.008),
                   (1.394,.199,.113,-.012),(1.428,.091,.089,-.013)),"outer_cardigan",sides=24)
        for side in ("L","R"):
            self.arm("CLO_Outer_workSleeve."+side,side,
                     (.056,.079,.080,.068,.060,.059,.054,.046,.038),"outer_cardigan",sides=14)
        body.tailor_clothes(self)
        self.result.parts[:] = [p for p in self.result.parts if "Sleeve." not in p.obj.name]
        coat = self.sew()
        coat.name = "CLO_Outer_cardiganBody"
        def attached(slot,geom):
            ob = self.add("CLO_Outer_cardigan"+slot,geom,"chest","outer_cardigan")
            self.weights(ob,[self.trunk_weight(v.co.z+ob.location.z) for v in ob.data.vertices])
        for side,s in (("L",1),("R",-1)):
            line = [(s*.036,-.151,1.254),(s*.063,-.144,1.32),
                    (s*.096,-.129,1.388),(s*.091,-.087,1.425),(s*.071,.007,1.442)]
            attached("FrontBinding."+side,tube(line,[.014,.015,.019,.023,.017],9,.62))
        # Shirt inset, collar points and a leather bib with a reinforced top.
        inset = base.make_vertical_shell(((1.254,.112,.151,-.008),(1.338,.114,.154,-.013),
            (1.402,.102,.142,-.014),(1.44,.076,.091,-.017)),26)
        grid = []
        for i in range(-4,5):
            x = .017*i
            grid.append(tube([(x,-y*(1-.37*(x/.105)**2),z) for y,z in
                         ((.165,1.30),(.168,1.338),(.157,1.402),(.132,1.42))],[.0016]*4,5))
        for i in range(7):
            z = 1.309+i*.017
            y = .168-.012*abs(z-1.338)/.064
            grid.append(tube([(x,-y*(1-.37*(x/.105)**2),z) for x in
                         (-.08,-.06,-.04,-.02,0,.02,.04,.06,.08)],[.0013]*9,5))
        attached("Button0",union([inset]+grid))
        check_start = len(inset[1])
        self.check_start = check_start
        for i,s in enumerate((-1,1)):
            pts = [(s*x,-y,z) for x,y,z in ((.010,.153,1.415),(.068,.13,1.419),
                                           (.084,.14,1.368),(.05,.172,1.329))]
            attached("Pocket."+("L" if i else "R"),worker.cloth_panel((pts,[(0,1,2,3)]),.003))
        attached("Button1",union([tube([(x,-.179+.026*(x/.113)**2,1.304)
            for x in (-.113,-.08,-.04,0,.04,.08,.113)],[.004]*7,6)]
            + [oval((x,-.163,1.295),(.005,.004,.005),8,4) for x in (-.092,.092)]))
        attached("Button2",union([tube([(.044,-.183,1.003),(.054,-.182,1.115),(.055,-.181,1.13)],
                                        [.006,.006,.0008],6),
                                  worker.cloth_panel(([(-.068,-.18,1.002),(-.032,-.18,1.002),
                                    (-.045,-.183,1.153),(-.081,-.183,1.153)],[(0,1,2,3)]),.005)]))
        marks = []
        for i in range(12):
            p = Vector((-.073+.0011*i,-.186,1.032+i*.01))
            marks.append(tube([p,p+Vector((.014 if i%5==0 else .008,0,0))],[.0008]*2,5))
        for i in range(22):
            x,z = .087+.031*math.sin(i*1.5),1.106+.076*math.sin(i*2.78)
            y = -.173+.026*(x/.14)**2
            marks.append(tube([(x,y,z),(x-.009,y-.002,z-.009)],[.0016,.0003],5))
        for i in range(16):
            x,z = -.078+.026*math.cos(i*2.34),1.217+i*.0035
            marks.append(oval((x,-.17+.026*(x/.127)**2,z),(.004,.002,.003),6,4))
        attached("Button3",union(marks))
        self.apron()
        return coat

    def fingers(self, obj):
        # Build the nail, finger guard and skin relief in each actual grip.
        name = obj.name
        shapes = [(k.name,[p.co.copy() for p in k.data]) for k in obj.data.shape_keys.key_blocks]
        polys = [tuple(p.vertices) for p in obj.data.polygons]
        def extras(pts):
            if "Palm" in name:
                parts = []
                for j in range(6,10):
                    line = [pts[j+i] for i in (10,20,30)]
                    parts.extend((tube(line,[.001,.0018,.003],6),oval(line[-1],(.005,.005,.005),7,4)))
                for i in range(12):
                    p = pts[17+i%3].lerp(pts[27+i%3],.06+.076*i)
                    parts.append(oval(p,(.0017,.0016,.0017),6,3))
                parts.append(tube([pts[17],pts[28]],[.0009,.0011],5))
                return union(parts)
            loops = [pts[i:i+7] for i in (0,7,14)]
            centres = [sum(row,Vector())/7 for row in loops]
            nail = [centres[2]+(v-centres[2])*1.08 for v in loops[2]]
            faces = [tuple(range(7))]
            if name=="GEO_HandFinger0.L":
                for row,c in zip(loops,centres):
                    nail.extend(c+(p-c)*1.10 for p in row)
                faces.extend((i+j,i+(j+1)%7,i+7+(j+1)%7,i+j+7) for i in (7,14) for j in range(7))
            return nail,faces
        verts = shapes[0][1]
        obj.shape_key_clear()
        obj.data.clear_geometry()
        points,faces = union([(verts,polys),extras(verts)])
        obj.data.from_pydata(points,[],faces)
        self.weights(obj,[{"hand."+name[-1]:1.}]*len(points))
        for key,pts in shapes:
            shape = obj.shape_key_add(name=key,from_mix=False)
            for dst,p in zip(shape.data,pts+extras(pts)[0],strict=True):
                dst.co = p
            shape.value = 0
        return len(polys)

    def build_master(self):
        self.begin("Master")
        face = portrait(self,PROFILE,sculpt_master,features)
        self.hands()
        self.result.parts[:] = [p for p in self.result.parts if p.obj==face or
                                p.obj.name.startswith(("GEO_HandPalm","GEO_HandFinger"))]
        borders = {p.obj:self.fingers(p.obj) for p in self.result.parts if p.obj!=face}
        self.item("trousers.work")
        self.trousers("work")
        coat = self.cardigan()
        self.item("boots.work")
        self.boots("work")
        # Stitched toe caps sit on the existing work boot lasts.
        for side,sign in (("L",1),("R",-1)):
            shoe = bpy.data.objects["CLO_Boot_workShoe."+side]
            points = [v.co.copy() for v in shoe.data.vertices]
            polys = [tuple(f.vertices) for f in shoe.data.polygons]
            stitches = []
            for i in range(12):
                p = points[16].lerp(points[23],.08+i*.075)
                p.y -= .0006
                stitches.append(tube([p,p+Vector((.004,0,0))],[.0011]*2,5))
            verts,loops = union([(points,polys)]+stitches)
            shoe.data.clear_geometry()
            shoe.data.from_pydata(verts,[],loops)
            self.weights(shoe,[{"foot."+side:1.}]*len(verts))

        self.result.parts[:] = [p for p in self.result.parts if "CargoPocket" not in p.obj.name]
        for part in self.result.parts:
            obj = part.obj
            name = obj.name
            if obj==face:
                for f in obj.data.polygons:
                    p = f.center+obj.location
                    ink = round((obj.data.uv_layers.active.data[f.loop_start].uv.x-.75)*48-.5)
                    if 1.603<p.z<1.62 and .019<p.x<.057 and ink in (1,2):
                        pigment(obj,f,0 if ink==2 else 8)
                    elif 1.611<p.z<1.624 and abs(p.x)<.057 and ink==3:
                        pigment(obj,f,5)
                    elif p.y<-.145 and abs(p.x)<.019 and 1.548<p.z<1.575 and ink==10:
                        pigment(obj,f,6)
                continue
            if "Trousers" in name:
                for v in obj.data.vertices:
                    p = v.co+obj.location
                    loose = bell(p.z,.51,.23)
                    p.x += (p.x-math.copysign(.098,p.x))*.17*loose
                    p.y += .21*loose*p.y-.017*bell(p.z,.51,.061)
                    v.co = p-obj.location
            self.uv(part)
            if obj in borders:
                for f in obj.data.polygons[borders[obj]:]:
                    if "Finger" in name:
                        pigment(obj,f,5 if f.index==borders[obj] else 3)
                    elif f.index>=len(obj.data.polygons)-240:
                        pigment(obj,f,6)
            if obj==coat:
                for f in obj.data.polygons:
                    p = f.center+obj.location
                    if abs(p.x)>.23 and 1.025<p.z<1.19 and p.y>.022:
                        pigment(obj,f,4)
            if name.endswith("cardiganButton0") or "cardiganPocket" in name:
                worker.surfaces.assign_chart(part,"flannel")
                if name.endswith("Button0"):
                    for f in obj.data.polygons[self.check_start:]:
                        pigment(obj,f,4)
            if "workShoe" in name:
                for f in obj.data.polygons:
                    if f.index >= 34:
                        pigment(obj,f,8)
                    elif f.index in (9,15,16):
                        pigment(obj,f,4)
        spectacles(self)
        result = self.finish(face,coat)
        self.garment_shapes(*(p.obj for p in result.parts if p.obj not in (face,coat)
                              and not p.obj.name.startswith("Cobbler")))
        return result


COLOURS = {"CLO_Outer_cardiganButton0":"CBBF9F","CLO_Outer_cardiganButton1":"A17E51",
           "CLO_Outer_cardiganButton2":"CE9946","CLO_Outer_cardiganButton3":"B79F76",
           "CLO_Outer_cardiganPocket":"CDBFA8","CLO_Outer_cardiganFront":"735435",
           "CLO_Outer":"967547","CLO_Apron":"5F4030","CLO_Trousers":"514F47","CLO_Boot":"433329"}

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
    glass = bpy.data.objects["CobblerLenses"]
    mat = bpy.data.materials.new("Glass review")
    mat.use_nodes = True
    nodes = mat.node_tree.nodes
    clear = nodes.new("ShaderNodeBsdfTransparent")
    clear.inputs[0].default_value = (.90,.93,.91,1)
    mat.node_tree.links.new(clear.outputs[0],nodes.get("Material Output").inputs[0])
    glass.data.materials[0] = mat

    for obj in bpy.context.scene.objects:
        if obj.name.startswith("Ear."):
            obj.hide_render = True
    for label,loc,h,size in (("Face",(.68,-3,1.616),1.60,.42),("Side",(-3,-.8,1.57),1.595,.45),
                             ("Coat",(-.55,-3,1.35),1.286,1.08),("Stand",(1.18,-3,1.29),.908,1.93),
                             ("Eyes",(.28,-3,1.6),1.606,.32)):
        if label=="Eyes":
            for name in ("CobblerHorn","CobblerLenses"):
                bpy.data.objects[name].hide_render = True
        capture(scene,cam,builder,"CobblerMaster"+label,loc,h,size,base.CITIZEN_HANGING_ARMS)


if __name__=="__main__":
    master = Master()
    model = master.build_master()
    if "--validate-only" not in sys.argv:
        worker.export_model(OUT,model)
    if "--review" in sys.argv:
        review(master)
