"""Winter clothes and portrait for the seller at the Ridge window only."""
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

OUT = ROOT / "Assets/Resources/RidgeKiosk/WinterSeller.fbx"
PROFILE = ((1465,41,54,-37),(1487,68,72,-33),(1509,85,83,-27),(1535,99,91,-26),
           (1570,110,96,-22),(1598,109,96,-20),(1625,105,93,-17),(1654,102,91,-13),
           (1684,96,86,-7),(1710,75,71,-2),(1728,42,42,2),(1735,4,6,3))
bell = sculpt._bell


def weathered(src, keys):
    result = []
    keys["Notice"] = []
    keys["Patience"] = []
    for i, point in enumerate(src):
        x,y,z = Vector(point)*1000
        a = abs(x)
        # Full jaw, soft jowls. Recess the mouth behind the moustache.
        y += 18*max(0.,1-(a/29)**2)*bell(z,1537,16)
        y -= 5*bell(a,52,25)*bell(z,1532,27)
        z -= 2.3*bell(a,26,11)*bell(z,1537,11)
        # Broad bulb and rounded alae continuous with the bridge.
        y -= 10*bell(a,12,8)*bell(z,1571,12)
        y += 4*bell(a,0,8)*bell(z,1565,5)
        x *= 1+.25*bell(a,10,9)*bell(z,1569,13)
        z -= 2*bell(a,0,13)*bell(z,1565,8)
        y += 2.5*bell(a,37,13)*bell(z,1601,5)
        if 1600 < z < 1623 and 20 < a < 55:
            z = 1612+(z-1612)*.79
            keys["Face.Blink"][i].z *= .79
        z -= (a-36)*.13*bell(a,41,21)*bell(z,1611,16)
        z += (34-a)*.23*bell(a,36,17)*bell(z,1633,12)
        iris = bell(a,37.5,9)*bell(z,1612,5)
        keys["Notice"].append(Vector((0,-.0005,.0024))*iris)
        keys["Patience"].append(Vector((0,-.001,.005))*bell(a,34,15)*bell(z,1633,9)*(1 if x<0 else .22))
        result.append(Vector((x,y,z))*.001)
    return result


def details(append, front, ribbon, scalp):
    def bristle(key, p):
        w = bell(p.x,0,.029)
        return Vector((-.09*p.x,-.004,.001))*w if key=="Face.Round" else Vector((0,0,.002*w if key=="Face.Open" else 0))
    for s in (-1,1):
        for i in range(12):
            t = i/11
            x = 2+25*t
            path = [(front(s*(x+dx)*.001,(h-6*t)*.001,lift*.001),r*.001)
                    for dx,h,lift,r in ((0,1555,0,1.5),(1,1550,3,2.5),(5,1545,5,2.2),
                                         (7,1540+1.8*math.sin(i*4),3,.45))]
            ribbon(path, (8,4,8,0,8)[i%5],bristle)
        for x,h,end,fall in ((23,1559,45,-27),(51,1608,68,-6),(53,1610,67,0),(25,1601,50,-3)):
            ribbon([(front(s*(x+(end-x)*t)*.001,(h+fall*t-2*math.sin(t*math.pi))*.001,.00015),
                     .00016+.00049*math.sin(t*math.pi)) for t in (0,.24,.52,.76,1)],9)
        # Loose grey wisps emerge between the brow and the sheepskin.
        for j in range(6):
            a = s*(.778+.037*j)
            ribbon([(scalp(a+s*.12*t,1.679-t*(.048+.003*j),.005+.006*t),
                     .0048*(1-t)+.0006) for t in (0,.45,.8,1)],(4,0,4)[j%3])
        # Broken capillaries and scattered beard growth follow the cheek surface.
        for j in range(15):
            x = 36+30*((j*.382)%1)
            z = 1582+7*math.sin(j*7.22)
            ribbon([(front(s*(x+t*3)*.001,(z+t*math.cos(j)*2)*.001,.00026),
                     .00061*(1-.7*t)) for t in (0,.5,1)],6)
        for j in range(76):
            x = 4+64*((j*.61803)%1)
            z = 1487+((j*27.319)%37)+.3*x+4*math.sin(j*2.12)
            if x<34 and z>1520:
                continue
            ribbon([(front(s*x*.001,z*.001,.0001),.00062),
                    (front(s*(x+.54)*.001,(z-2.5)*.001,.00035),.00022)],4)
    for h in (1.647,1.655):
        ribbon([(front(i*.006,h+.0008*math.sin(i),.0002),.00055*(1-abs(i)/9))
                for i in range(-8,9)],9)


def pigment(obj, face, tone):
    for index in face.loop_indices:
        obj.data.uv_layers.active.data[index].uv = swatch(tone)


def shell(rows, n=24):
    return base.make_vertical_shell(rows,n)


class Seller(CounterWorker):
    def ushanka(self):
        self.item("headwear.warm")
        crown = shell(((1.657,.116,.116,-.008),(1.669,.13,.132,-.008),
                       (1.72,.13,.129,-.004),(1.762,.121,.119,0),
                       (1.782,.095,.098,0),(1.789,.048,.061,.002)),32)
        for v in crown[0]:
            v.z += .017*v.x-.069*max(0.,v.y/.13)*bell(v.z,1.657,.045)
        self.add("CLO_Hat_warmCrown",crown,"head","cap_warm")
        # A folded fur band curved around the forehead, with an uneven rolled edge.
        points, faces = [], []
        for i in range(25):
            t = (i-12)/12
            a = t*1.01
            for j,(h,d) in enumerate(((1.655,.123),(1.66,.143),(1.682,.150),(1.719,.15),
                                      (1.74,.142),(1.743,.121),(1.73,.114),(1.66,.114))):
                p = Vector((d*math.sin(a),-.009-d*math.cos(a),h))
                p.z += .005+.008*t*t-.028*abs(t)**8*j/6+.0016*math.sin(24*t+j)
                p.y += .002*math.cos(i*2.8+j)
                points.append(p)
                if i:
                    k = 8*i+j
                    q = 8*i+(j+1)%8
                    faces.append((k-8,k,q,q-8))
        faces.extend((tuple(range(7,-1,-1)),tuple(range(192,200))))
        self.add("CLO_Hat_warmFrontFold",(points,faces),"head","trim")
        for side,s in (("L",1),("R",-1)):
            points,faces = shell(((1.492,.012,.024,-.016),(1.501,.022,.044,-.012),
                                  (1.535,.026,.055,-.004),(1.608,.029,.071,.001),
                                  (1.664,.029,.080,.003),(1.704,.015,.056,.002)),18)
            for j,v in enumerate(points):
                v.x += s*(.119+.009*bell(v.z,1.517,.04)+.0015*math.cos(j*11))
                v.z += .12*v.y
            tie = [Vector((s*x,y,z)) for x,y,z in
                   ((.127,-.023,1.498),(.129,-.029,1.476),(.134,-.061,1.447),
                    (.142,-.091,1.412),(.139,-.115,1.383+.013*s))]
            v,f = worker.tube(tie,[.004,.003,.003,.003,.004],6)
            start = len(points)
            faces.extend(tuple(start+k for k in poly) for poly in f)
            points.extend(v)
            self.add("CLO_Hat_warmEarFlap."+side,(points,faces),"head","trim")

    def collar(self):
        self.item("scarf.warm")
        self.add("CLO_ScarfTail",shell(((1.385,.105,.094,-.009),(1.429,.095,.094,-.015),
                (1.467,.079,.078,-.019),(1.474,.078,.074,-.019))),"neck","shirt_warm")
        # Plaid woven around the neck, one end tucked beneath the coat opening.
        rows = []
        for i in range(13):
            t = i/12
            r = math.sin(math.pi*t)
            rows.append((1.348+.101*t,.125+.021*r,.134+.026*r,-.019))
        points,faces = shell(rows,64)
        for i,v in enumerate(points):
            a = math.tau*(i%64)/64
            v.z += .03*v.x+.019*math.sin(a)*math.cos(a+.9)+.014*math.sin(a)
            v.y -= .01*bell(v.x,-.031,.04)*bell(v.y,-.14,.06)
        wrap, bands = points,faces
        points,faces = [],[]
        for i in range(15):
            t = i/14
            for j in range(13):
                x = (j-6)*.007+.062-.107*t
                points.append((x,-.153-.032*t-.031*math.sin(t*math.pi)+x*x*1.45,
                               1.254+t*.135+.21*x))
                if i and j:
                    k = len(points)-1
                    faces.append((k-14,k-13,k,k-1))
        points,faces = worker.cloth_panel((points,faces),.005)
        bands.extend(tuple(i+len(wrap) for i in face) for face in faces)
        shawl = self.add("CLO_ScarfNeck",(wrap+points,bands),"chest","scarf")
        self.weights(shawl,[self.trunk_weight((v.co+shawl.location).z) for v in shawl.data.vertices])


    def padded_coat(self):
        self.item("outerwear.work")
        rows = ((.902,.209,.158,.009),(.922,.218,.164,.009),(1.01,.226,.177,.003),
                (1.12,.228,.182,-.003),(1.23,.231,.175,-.006),(1.335,.225,.158,-.009),
                (1.394,.197,.121,-.012),(1.428,.101,.092,-.013))
        self.trunk("CLO_Outer_workBody",rows,"outer_work",sides=24)
        for side in ("L","R"):
            self.arm("CLO_Outer_workSleeve."+side,side,
                     (.063,.092,.094,.081,.068,.072,.063,.052,.041),"outer_work",sides=14)
        body.tailor_clothes(self)
        self.result.parts[:] = [p for p in self.result.parts if "Sleeve." not in p.obj.name]
        coat = self.sew()
        for v in coat.data.vertices:
            p = v.co+coat.location
            if p.z<1.267 and abs(p.x)<.242:
                # Narrow vertical quilting catches light along the belly.
                p.y *= 1+.045*math.cos(math.pi*(v.index%24))*worker.cuts.fade((1.267-p.z)/.08)
                v.co = p-coat.location
        coat.data.update()
        cloth = BVHTree.FromPolygons([v.co+coat.location for v in coat.data.vertices],
                                     [tuple(f.vertices) for f in coat.data.polygons])
        def seat(x,z,raise_by):
            hit = cloth.ray_cast((x,-.4,z),(0,1,0))[0]
            if hit is None:
                raise ValueError((x,z))
            return hit-Vector((0,raise_by,0))
        # Thread follows the padded panels, with a wider reinforced placket.
        seams = []
        for x in (-.171,-.127,-.082,-.037,.013,.045,.09,.135,.18):
            stop = 1.29 if abs(x)<.065 else 1.345
            start = 1.159 if abs(x)>.05 else .921
            path = [seat(x,start+(stop-start)*j/23,.00175) for j in range(24)]
            seams.append(worker.tube(path,[.0034 if x==.013 else .0016]*len(path),5))
        verts = [v.co+coat.location for v in coat.data.vertices]
        polys = [tuple(f.vertices) for f in coat.data.polygons]
        skin = [{coat.vertex_groups[g.group].name:g.weight for g in v.groups} for v in coat.data.vertices]
        self.stitch_start = len(polys)
        for points,faces in seams:
            polys.extend(tuple(len(verts)+i for i in face) for face in faces)
            verts.extend(points)
            skin.extend(self.trunk_weight(v.z) for v in points)
        coat.data.clear_geometry()
        coat.data.from_pydata([v-coat.location for v in verts],[],polys)
        self.weights(coat,skin)
        for poly in coat.data.polygons:
            poly.use_smooth = True
        coat.data.update()
        for s,side in ((1,"L"),(-1,"R")):
            for name,h0,h1,extra in (("Pocket",.945,1.112,.010),("PocketFlap",1.096,1.123,.015)):
                verts = []
                for i in range(6):
                    t = i/5
                    for j in range(9):
                        u = j/8
                        h = h0+(h1-h0)*t+.035*u
                        x = .047+u*.135+.007*t
                        verts.append(seat(s*x,h,extra+.006*math.sin(math.pi*u)*t))
                polys = [(k,k+1,k+10,k+9) for i in range(5) for k in range(9*i,9*i+8)]
                if s<0:
                    polys = [f[::-1] for f in polys]
                patch = self.add("CLO_Outer_work"+name+"."+side,worker.cloth_panel((verts,polys),.005),
                                 "spine","outer_work")
                self.weights(patch,[self.trunk_weight(v.co.z+patch.location.z) for v in patch.data.vertices])
        for i in range(4):
            z = .958+i*.091
            button = self.add("CLO_Outer_workButton"+str(i),
                              base.make_ellipsoid(seat(0,z,.004),(.012,.005,.012),12,5),"spine","button")
            self.weights(button,[self.trunk_weight(z)]*len(button.data.vertices))
        return coat

    def felt(self):
        self.item("boots.warm")
        self.boots("warm")
        leg = bpy.data.objects["CLO_Trousers_warmUpper"]
        for side,s in (("L",1),("R",-1)):
            sock = bpy.data.objects["CLO_Boot_warmShaft."+side]
            shoe = bpy.data.objects["CLO_Boot_warmShoe."+side]
            # Keep the foot seam and sole untouched. Raise the open cuff below the kneecap.
            for v in sock.data.vertices:
                p = v.co+sock.location
                ring = v.index%32//8
                if not ring:
                    continue
                cy = -.005 if s==1 else .013
                dx = p.x-s*.096
                dy = p.y-cy
                angle = math.atan2(dy,dx)
                r = (0,.060,.076,.077)[ring]-(.005 if v.index>=32 else 0)
                p.x = s*(.096-.004*ring/3)+r*math.cos(angle)
                p.y = cy+(r+.009)*math.sin(angle)
                p.z = (0,.206,.326,.424)[ring]+.005*math.cos(angle*2)
                v.co = p-sock.location
            sock.data.update()
            self.weights(sock,[{"foot."+side:1-t,"shin."+side:t} for t in
                               ((0,.59,1.,1.)[i%32//8] for i in range(len(sock.data.vertices)))])
            assert all((shoe.data.vertices[32+i].co+shoe.location-sock.data.vertices[i].co-sock.location).length
                       < .00001 for i in range(8))
            for v in leg.data.vertices:
                p = v.co+leg.location
                if p.x*s<0:
                    continue
                fullness = .28*bell(p.z,.457,.020)-.20*worker.cuts.fade((.45-p.z)/.05)
                p.x += (p.x-s*.092)*fullness
                p.y += (p.y-(-.005 if s==1 else .013))*fullness
                v.co = p-leg.location

    def finish_surface(self, part):
        obj = part.obj
        name = obj.name
        if name=="GEO_FaceSurface":
            for poly in obj.data.polygons:
                p = poly.center+obj.location
                first = obj.data.uv_layers.active.data[poly.loop_start].uv
                if abs(first.x-swatch(10)[0])>.0001:
                    continue
                if p.y<-.134 and abs(p.x)<.021 and 1.557<p.z<1.583:
                    pigment(obj,poly,6)
            return
        if name.startswith("CLO_Glove"):
            worker.surfaces.assign_chart(part,"scarf")
            if "Palm" not in name:
                # One grip mesh across the cut edge. The last phalanx is bare in every pose.
                sides = 8 if "Thumb" in name else 7
                for poly in obj.data.polygons:
                    pigment(obj,poly,10 if poly.index>sides else 4)
        elif name=="CLO_ScarfNeck":
            self.uv(part)
            for poly in obj.data.polygons:
                if poly.index<770:
                    if len(poly.vertices)!=4:
                        continue
                    row,col = divmod(poly.index-1,64)
                else:
                    row,col = divmod((poly.index-770)%168,12)
                a,b = row%8,col%8
                if a==1 or b==1:
                    pigment(obj,poly,8 if a!=b else 0)
                elif a>=5 or b>=5:
                    pigment(obj,poly,7 if a>=5 and b>=5 else 5)
        elif "Boot_warmShaft" in name:
            worker.surfaces.assign_chart(part,"woolCoat")
        elif "Boot_warmShoe" in name:
            worker.surfaces.assign_chart(part,"rubber")
        elif "Hat_warm" in name:
            worker.surfaces.assign_chart(part,"woolCoat" if "Crown" in name else "looseHair")
            if "EarFlap" in name:
                for poly in obj.data.polygons:
                    if min(poly.vertices)>=108:
                        pigment(obj,poly,3)
        elif name=="CLO_Outer_workBody":
            worker.surfaces.assign_chart(part,"quilt")
            for poly in obj.data.polygons[self.stitch_start:]:
                pigment(obj,poly,8)
        elif name=="CLO_ScarfTail":
            worker.surfaces.assign_chart(part,"rib")
        else:
            self.uv(part)

    def pinch(self):
        # Opposed pads on the index and middle finger. Same local axes as
        # ANCHOR_HandGripCentre / Axis / Palm, scaled by the live hand in Unity.
        bone = base.BONE_BY_NAME["hand.R"]
        a = Vector(bone.head)
        d = (Vector(bone.tail)-a).normalized()
        across = (Vector((0,1,0))-d*d.y).normalized()
        palm = d.cross(across).normalized()
        for i in range(4):
            obj = bpy.data.objects["CLO_GloveFinger"+str(i)+".R"]
            key = obj.shape_key_add(name="WinterPinch",from_mix=False)
            key.value = 0.
            if i>=2:
                for v,src in zip(key.data,obj.data.shape_keys.key_blocks[worker.HAND_GRIP_SHAPE].data):
                    v.co = src.co
                continue
            offset = (-.023,-.007)[i]*worker.HAND_SIZE_SCALE
            origin = a+across*offset
            radius = (.0088,.0093)[i]*1.11*worker.HAND_SIZE_SCALE*worker.HAND_GIRTH_SCALE
            x = .081+(.013 if i==0 else -.013)
            path = [origin+d*.066,origin+d*x+palm*.020,origin+d*(x-.004)+palm*.041]
            verts,_ = worker.tube(path,[radius,radius*.96,radius*.7],7,.9)
            for v,p in zip(key.data,verts,strict=True):
                v.co = p-obj.location

    def fittings(self):
        self.begin("WinterSeller")
        face = portrait(self,PROFILE,weathered,details)
        self.item("trousers.warm")
        self.trousers("warm")
        coat = self.padded_coat()
        self.ushanka()
        self.collar()
        self.felt()
        self.item("gloves.work")
        self.hands(gloves=True)
        skip = ("CLO_Trousers_warmLower","CLO_Trousers_warmWaistband","CLO_Boot_warmEyestay")
        self.result.parts[:] = [p for p in self.result.parts if not p.obj.name.startswith(skip)]
        bpy.context.view_layer.update()
        for part in self.result.parts:
            self.finish_surface(part)
        # The worker caches body keys after grip and knee keys, before the sewn sleeve keys.
        result = self.finish(face,coat)
        self.garment_shapes(*(p.obj for p in result.parts if p.obj not in (face,coat)))
        self.pinch()
        return result


def review(builder):
    scene,cam = studio(builder)
    colours = {"CLO_Hat_warmCrown":"594336","CLO_Hat_warm":"81644C",
               "CLO_Outer_workButton":"403C2E","CLO_Outer_workPocketFlap":"55543E",
               "CLO_Outer_work":"67684A","CLO_Trousers":"565448","CLO_ScarfTail":"793D40",
               "CLO_Boot_warmShaft":"85847B","CLO_Boot":"302F29","CLO_Scarf":"CBC2AA",
               "CLO_GlovePalm":"5C594D","CLO_Glove":"FFFFFF"}
    selected = {p.obj for p in builder.result.parts}
    for obj in bpy.context.scene.objects:
        if obj.type=="MESH" and obj not in selected:
            obj.hide_render = True
    for obj in selected:
        if obj.name.startswith("CLO_"):
            obj.color = worker.hex_to_linear_rgba(next(c for k,c in colours.items() if obj.name.startswith(k)))
            obj.data.shape_keys.key_blocks["BodyShape.Chubby"].value = .48
    for label,loc,h,size in (("Face",(.49,-3,1.61),1.585,.505),
                             ("Side",(-3,-.39,1.56),1.57,.51),
                             ("Window",(-.47,-3,1.54),1.355,.99),
                             ("Walk",(1.21,-3,1.28),.917,1.96)):
        capture(scene,cam,builder,"RidgeSeller"+label,loc,h,size,
                base.cafe_attendant_base_pose() if label=="Window" else base.CITIZEN_HANGING_ARMS)


if __name__=="__main__":
    seller = Seller()
    model = seller.fittings()
    if "--validate-only" not in sys.argv:
        worker.export_model(OUT,model)
    if "--review" in sys.argv:
        review(seller)
