"""The pawnbroker. Fitted waistcoat and a bargaining expression on the worker rig."""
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

OUT = ROOT / "Assets/Resources/Pawnshop/Pawnbroker.fbx"
PROFILE = ((1465, 34, 47, -43), (1484, 55, 62, -40), (1509, 73, 82, -31),
           (1535, 85, 87, -26), (1570, 100, 93, -23), (1598, 105, 94, -21),
           (1625, 103, 95, -18), (1654, 101, 93, -14), (1684, 95, 86, -8),
           (1710, 76, 71, -2), (1728, 45, 41, 2), (1735, 4, 5, 3))


def sculpt_face(src, keys):
    bell = sculpt._bell
    vertices = []
    keys["Quote"] = []
    keys["Profit"] = []
    for i, xyz in enumerate(src):
        x, y, z = (c*1000 for c in xyz)
        a = abs(x)
        # Long chin, hollow beneath the cheekbone, thin lips set back into the muzzle.
        mouth = max(0., 1-(a/29)**2)
        y += 16*mouth*bell(z, 1537, 16) + 4*bell(a, 47, 17)*bell(z, 1542, 18)
        y -= 4*bell(a, 0, 23)*bell(z, 1497, 13)
        y += 7*bell(a, 0, 12)*bell(z, 1566, 9)
        corner = bell(a, 27, 13)*bell(z, 1537, 13)
        side = 1 if x > 0 else -1
        x += side*corner*4
        z += corner*(2.2+side*1.7)
        brow = bell(a, 35, 16)*bell(z, 1634, 7)
        z += brow*(6 if x > 0 else -4)
        y -= 4*brow
        # Unequal lid apertures. Lids still meet at full blink.
        if 1600 < z < 1623 and 20 < a < 55:
            aperture = .72 if x < 0 else .94
            z = 1612 + (z-1612)*aperture
            keys["Face.Blink"][i].z *= aperture
        iris = max(0., 1-((a-37.5)/14)**2) * bell(z, 1612, 6)
        cheek = bell(a, 42, 16)*bell(z, 1569, 13)
        # Measure the goods, then lift just one corner when he has them.
        keys["Quote"].append(Vector((.002*iris, 0, -.0027*iris+.002*brow)))
        lift = 1 if side > 0 else .24
        keys["Profit"].append(Vector((.0035*side*corner, .002*corner-.0016*cheek,
                                      .007*corner+.0025*cheek+.003*brow))*lift)
        vertices.append(Vector((x, y, z))*.001)
    return vertices


def lens_point(angle, radius=1.):
    # A single lens seated between the cheek and raised brow.
    x = .039+.028*math.cos(angle)*radius
    z = 1.607+.027*math.sin(angle)*radius
    return Vector((x, -.130+(x-.011)*.31+.06*(z-1.607)-.002*(1-radius**2), z))


def dress_head(append, front, ribbon, scalp):
    bell = sculpt._bell
    for s in (-1, 1):
        for x, end, z, drop in ((51, 65, 1609, -4), (25, 43, 1558, -24)):
            ribbon([(front(s*(x+(end-x)*t)*.001,(z+drop*t)*.001,.00012),
                     .00014+.00059*math.sin(t*math.pi)) for t in (0,.3,.7,1)],9)
    # The rolled rim sits in two narrow galleries. The slack cord returns
    # behind the ear so it moves with the head during the sale and argument.
    rim = [lens_point(a*math.tau/32) for a in range(33)]
    append(*worker.tube(rim,[.0021]*len(rim),6),lambda j: 10 if j%6 in (1,2) else 3)
    for centre in (math.pi/2,-math.pi/2):
        ledge = [lens_point(centre+.19*i) for i in range(-2,3)]
        edge = [front(p.x,p.z,.0008) for p in ledge]
        strip = [(i,i+1,i+6,i+5) for i in range(4)]
        append(*worker.cloth_panel((ledge+edge,strip),.0023),4)
    bail = lens_point(-.42)
    append(*base.make_ellipsoid(bail,(.0036,.0036,.0042),8,4),10)
    cord = [bail,Vector((.070,-.114,1.568)),Vector((.078,-.106,1.528)),
            Vector((.090,-.087,1.510)),Vector((.101,-.064,1.517)),
            Vector((.109,-.042,1.549)),Vector((.112,-.028,1.603)),
            Vector((.111,-.017,1.628)),Vector((.110,.002,1.631))]
    ribbon([(p,.00135) for p in cord],2)
    # Combed over to one side. The part is a shallow groove in a single cap.
    points, polys, tints = [], [], []
    n = 72
    for j in range(n):
        a = math.tau*j/n
        signed = (a+math.pi)%math.tau-math.pi
        d = abs(signed)
        low = 1.672+.019*bell(d,.78,.33)-.085*worker.cuts.fade((d-.80)/.69)
        low += .006*math.sin(a*2)-.043*bell(d,1.18,.095)-.033*worker.cuts.fade((d-1.65)/1.13)
        wave = bell(signed,-.08,.72)
        part = bell(signed,.52,.054)
        for k,t in enumerate((0., .04, .18, .36, .56, .76, .92, 1.)):
            sweep = math.sin(t*math.pi)
            depth = .005+(.003*math.sin(a*11)+.004+.009*wave-.007*part)*sweep
            p = scalp(a-.29*t, low+(1.735-low)*t, -.002 if k==0 else depth)
            p.z += (.011+.012*wave-.007*part)*math.sin(t*math.pi*.82)
            p.x -= .010*t
            points.append(p)
            if k:
                b, c = 8*j+k, 8*((j+1)%n)+k
                polys.append((b-1,c-1,c,b))
                tints.append(2 if part>.5 else 3)
    polys.append(tuple(8*j+7 for j in range(n)))
    tints.append(3)
    append(points,polys,tints.__getitem__)

    # A single rolled brim, silk ribbon and blocked felt dome, slightly rakish.
    profile = ((1.662,.099,2),(1.664,.129,2),(1.668,.142,2),(1.673,.145,2),
               (1.676,.142,2),(1.671,.129,2),(1.670,.116,2),(1.673,.117,7),
               (1.694,.116,7),(1.696,.114,2),(1.728,.111,2),(1.751,.102,2),
               (1.772,.084,2),(1.787,.055,2),(1.793,.028,2),(1.794,.008,2))
    shell, faces = base.make_vertical_shell([(z,r,r+.007,-.011) for z,r,_ in profile],32)
    for v in shell:
        v.z += .083*v.x+.008*(v.x/.14)**4
    append(shell,faces,lambda j: profile[min(len(profile)-1,(j+31)//32)][2])
    for x,z,half in ((.114,1.684,.010),(.118,1.685,.006)):
        append(*base.make_ellipsoid((x,-.018,z+.01),(.005,half*2,half),10,4),7 if x<.116 else 3)


class Broker(CounterWorker):
    def cane(self):
        # Grip centre is the origin. Brass pommel, collars, lacquered shaft and rubber foot.
        rows = ((-.960,.012,2),(-.957,.014,2),(-.930,.014,2),(-.928,.012,10),
                (-.917,.012,10),(-.915,.010,3),(-.097,.016,3),(-.094,.019,10),
                (-.084,.019,10),(-.082,.016,3),(-.066,.021,3),(.057,.021,3),
                (.060,.024,10),(.066,.024,10),(.069,.021,3),(.077,.021,10),
                (.089,.032,10),(.103,.035,10),(.116,.028,10),(.124,.012,10))
        geom = base.make_vertical_shell([(h,r,r,0) for h,r,_ in rows],16)
        obj = self.add_part("ClerkCane",geom,"root","prop","white",origin=(0,0,0),bind_space=True)
        uv = obj.data.uv_layers.new()
        for poly in obj.data.polygons:
            pigment = rows[min(len(rows)-1,(poly.index+15)//16)][2]
            for idx in poly.loop_indices:
                uv.data[idx].uv = swatch(pigment)

    def monocle(self):
        points = [lens_point(0,0)]+[lens_point(i*math.tau/32,.99) for i in range(32)]
        faces = [(0,1+i,1+(i+1)%32) for i in range(32)]
        return self.add_part("MonocleGlass",(points,faces),"head","glass","white")

    def waistcoat(self):
        # Measured edge of each armhole. Gradually roll around the side seam.
        rows = ((.955,.196,.147,-.02,1.57),(1.03,.197,.151,-.02,1.57),
                (1.12,.205,.154,-.02,1.57),(1.19,.216,.158,0,1.57),
                (1.22,.219,.161,.09,1.57),(1.245,.22,.161,.18,1.19),
                (1.28,.224,.163,.31,.92),(1.33,.227,.164,.45,.85),
                (1.37,.217,.156,.55,.88),(1.404,.193,.141,.62,.92),
                (1.431,.154,.119,.64,1.02),(1.435,.125,.112,.65,1.32))
        points, faces = [], []
        n = 11
        for sign in (1,-1):
            for back in (True,False):
                for i,(z,w,depth,opening,arc) in enumerate(rows):
                    for j in range(n):
                        t = j/(n-1)
                        angle = arc*t+((max(0,opening-.08) if i>=7 else 0) if back else opening)*(1-t)
                        x = math.sin(angle)*w
                        y = -.009+depth*math.cos(angle)*(1 if back else -1)
                        hem = .041*sculpt._bell(x,.05,.044) if i==0 and not back else 0
                        points.append((sign*x,y+(.004 if sign<0 and not back else 0),z-hem))
                        if i and j:
                            q = len(points)-1
                            f = (q-n-1,q-n,q,q-1)
                            faces.append(f if (sign>0)!=back else f[::-1])
        # The front and rear straps meet across the shoulder, above the shirt.
        for sign in (-1,1):
            rear = 0 if sign==1 else 2*n*len(rows)
            last = rear+n*(len(rows)-1)
            prev = [last+j for j in range(n)]
            for fraction in (.25,.50,.75,1.):
                arc = []
                for j in range(n):
                    a = last+j
                    b = last+n*len(rows)+j
                    if fraction==1:
                        arc.append(b)
                        continue
                    arc.append(len(points))
                    x,y,z = Vector(points[a]).lerp(Vector(points[b]),fraction)
                    points.append((x,y,z+.010*math.sin(fraction*math.pi)))
                for k in range(1,n):
                    f = (prev[k-1],prev[k],arc[k],arc[k-1])
                    faces.append(f[::-1] if sign==1 else f)
                prev = arc
        vest = self.add("CLO_Outer_everydayVest",worker.cloth_panel((points,faces),.003),"chest","outer_everyday")
        self.weights(vest,[self.trunk_weight((v.co+vest.location).z) for v in vest.data.vertices])
        return vest

    def haberdashery(self, shirt, vest):
        # The collar, cravat, pin and chain share the torso field and draws.
        def surface(obj):
            return BVHTree.FromPolygons([v.co+obj.location for v in obj.data.vertices],
                                        [tuple(f.vertices) for f in obj.data.polygons])
        fabric, wool = surface(shirt), surface(vest)
        vertices = [v.co+shirt.location for v in shirt.data.vertices]
        faces = [tuple(f.vertices) for f in shirt.data.polygons]
        skin = [{shirt.vertex_groups[g.group].name:g.weight for g in v.groups} for v in shirt.data.vertices]
        accents = {}
        def mount(geom, pigment):
            first = len(vertices)
            for p in geom[0]:
                vertices.append(Vector(p))
                skin.append(self.trunk_weight(p[2]))
            for f in geom[1]:
                if pigment is not None:
                    accents[len(faces)] = pigment
                faces.append(tuple(first+i for i in f))
        def seat(x,z,lift,cloth=fabric):
            pt = cloth.ray_cast((x,-.35,z),(0,1,0))[0]
            if pt is None:
                raise ValueError((x,z))
            return pt-Vector((0,lift,0))
        for sign in (-1,1):
            collar = [seat(sign*x,z,lift) for x,z,lift in
                      ((.005,1.426,.023),(.040,1.334,.022),(.087,1.397,.020),(.062,1.428,.016))]
            mount(worker.cloth_panel((collar,[(0,1,2,3) if sign>0 else (3,2,1,0)]),.005),None)
        # Two scooped folds below a gathered knot.
        rows = ((1.201,.002,.004),(1.24,.022,.011),(1.30,.046,.016),
                (1.336,.042,.024),(1.368,.022,.015),(1.398,.030,.017),(1.424,.016,.026))
        cloth, panels = [], []
        for i,(z,w,depth) in enumerate(rows):
            for j in range(9):
                t = (j-4)/4
                lift = depth*(1-.35*t*t+.18*math.cos(t*math.tau))
                cloth.append(seat(t*w,z,lift))
                if i and j:
                    q = len(cloth)-1
                    panels.append((q-10,q-9,q,q-1))
        mount(worker.cloth_panel((cloth,panels),.003),1)
        pin = seat(0,1.349,.030)
        for delta, size, pigment in ((0,(.019,.006,.023),10),(.005,(.015,.006,.018),7),
                                     (.010,(.010,.003,.013),8)):
            mount(base.make_ellipsoid(pin-Vector((0,delta,0)),size,14,6),pigment)
        for z in (1.165,1.105,1.045,.985):
            mount(base.make_ellipsoid(seat(.008,z,.006,wool),(.009,.004,.009),10,4),10)
        welt = [seat(x,1.13+x*.07,.005,wool) for x in (.064,.09,.12,.15)]
        mount(worker.tube(welt,[.005,.006,.006,.005],6),7)
        chain = [seat(.008+.116*t,1.165-.027*t-.043*math.sin(math.pi*t),.009,wool)
                 for t in (i/22 for i in range(23))]
        mount(worker.tube(chain,[.0026]*len(chain),6),10)
        for pt in chain[1::2]:
            mount(base.make_ellipsoid(pt,(.0038,.0033,.0038),6,3),8)
        shirt.data.clear_geometry()
        shirt.data.from_pydata([p-shirt.location for p in vertices],[],faces)
        self.weights(shirt,skin)
        for f in shirt.data.polygons:
            f.use_smooth = len(f.vertices)==4
        shirt.data.update()
        return accents

    def fittings(self):
        self.begin("Pawnbroker")
        face = portrait(self, PROFILE, sculpt_face, dress_head)
        self.item("outerwear.work")
        self.outer("work")
        body.tailor_clothes(self)
        self.result.parts[:] = [p for p in self.result.parts if p.obj.name in ("GEO_FaceSurface","CLO_Outer_workBody")]
        shirt = self.sew()
        shirt.name = "CLO_Shirt_workBody"
        shirt["bp_wardrobe_item"] = "shirt.work"
        self.item("outerwear.everyday")
        vest = self.waistcoat()
        accents = self.haberdashery(shirt,vest)
        for part in self.result.parts:
            self.uv(part)
        for idx,pigment in accents.items():
            for i in shirt.data.polygons[idx].loop_indices:
                shirt.data.uv_layers.active.data[i].uv = swatch(pigment)
        self.monocle()
        self.cane()
        bpy.context.view_layer.update()
        return self.finish(face, shirt, vest)


def review(builder):
    builder.active_item = None
    builder.trunk("GEO_Neck", ((1.387,.085,.068,-.002), (1.417,.073,.063,-.010),
                  (1.447,.061,.055,-.016), (1.471,.061,.054,-.020),
                  (1.50,.055,.054,-.022)), "skin", "body", 16)
    builder.uv(builder.result.parts[-1])
    scene, cam = studio(builder)
    for ob in bpy.context.scene.objects:
        if ob.name.startswith("CLO_"):
            ob.hide_render = ob.name not in ("CLO_Shirt_workBody","CLO_Outer_everydayVest")
            if not ob.hide_render:
                ob.color = worker.hex_to_linear_rgba("BBAA8D" if "Shirt" in ob.name else "61383A")
                ob.data.shape_keys.key_blocks["BodyShape.Broad"].value = .119
                ob.data.shape_keys.key_blocks["BodyShape.Chubby"].value = .421
    glass = bpy.data.objects["MonocleGlass"]
    mat = bpy.data.materials.new("Glass review")
    mat.use_nodes = True
    nodes = mat.node_tree.nodes
    clear = nodes.new("ShaderNodeBsdfTransparent")
    clear.inputs[0].default_value = (.90,.93,.91,1)
    mat.node_tree.links.new(clear.outputs[0],nodes.get("Material Output").inputs[0])
    glass.data.materials[0] = mat
    shapes = bpy.data.objects["GEO_FaceSurface"].data.shape_keys.key_blocks
    for label, loc, h, size in (("Front",(.04,-3,1.61),1.634,.38),("Side",(-3,-.03,1.59),1.634,.38),
                                ("Trade",(.5,-3,1.53),1.405,.86), ("Profit",(-.68,-3,1.59),1.56,.51),("Reach",(-1.15,-3,1.45),1.275,1.10)):
        shapes["Profit"].value = float(label=="Profit")
        shapes["Quote"].value = float(label=="Trade")
        capture(scene, cam, builder, "Clerk"+label, loc, h, size, base.cafe_attendant_base_pose() if label=="Reach" else base.CITIZEN_HANGING_ARMS)


if __name__ == "__main__":
    actor = Broker()
    parts = actor.fittings()
    if "--validate-only" not in sys.argv:
        worker.export_model(OUT, parts)
    if "--review" in sys.argv:
        review(actor)
