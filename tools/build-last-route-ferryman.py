"""Island and mountain share one weathered driver on the production skeleton."""
import math
import random
import sys
from pathlib import Path

from mathutils import Vector

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parent))
import last_route_driver_poses
from counter_worker import (
    ROOT,
    CounterWorker,
    base,
    body,
    capture,
    portrait,
    sculpt,
    studio,
    worker,
)

OUT = ROOT/"Assets/Resources/City/LastRouteFerryman.fbx"
PROFILE = ((1465,27,47,-49),(1475,49,59,-40),(1499,66,69,-26),(1533,77,82,-14),
           (1560,85,90,-11),(1589,96,96,-9),(1611,98,97,-8),(1633,98,97,-9),
           (1651,98,95,-8),(1682,92,89,-6),(1709,72,70,-3),(1723,54,51,-2),(1731,32,31,0),(1735,11,12,0))
bell = sculpt._bell
HAT = "CLO_Hat_everyday"
COAT = "CLO_FerrymanCoat"


def face_form(src, keys):
    vertices = []
    keys["LookLeft"] = []
    keys["LookRight"] = []
    keys["UnderBrim"] = []
    for i,p in enumerate(src):
        x,y,z = Vector(p)*1000
        a = abs(x)
        # Deep temples, hollow cheeks, a prominent bridge and a compressed mouth.
        y += 12*bell(a,48,19)*bell(z,1548,24) - 5*bell(a,54,14)*bell(z,1584,10)
        y += 14*max(0,1-(a/30)**2)*bell(z,1537,16)
        y -= (8*bell(z,1581,21)+3*bell(z,1564,8))*bell(a,0,12)
        z -= 5*bell(a,3,12)*bell(z,1565,10)+4*bell(a,26,11)*bell(z,1538,10)
        x += 2*bell(a,0,13)*bell(z,1571,20)
        y -= 6*bell(a,35,22)*bell(z,1632,8)
        y += 4*bell(a,38,17)*bell(z,1610,11)
        if 1600 < z < 1624 and 18 < a < 56:
            z = 1612+(z-1612)*(.78 if x>0 else .84)
            keys["Face.Blink"][i].z *= .78 if x>0 else .84
        z += .105*(a-35)*bell(z,1633,8)*bell(a,33,25)
        # Move the iris loops, leaving both canthi and the lid perimeter anchored.
        travel = max(0,min(1,(16.5-abs(a-37.5))/8))*bell(z,1612,5.6)
        for name,s in (("LookLeft",1),("LookRight",-1)):
            keys[name].append(Vector((s*.0055,.001*s*(a-37.5)/9*(1 if x>0 else -1),0))*travel)
        keys["UnderBrim"].append(Vector((0,-.0005,.0022))*travel)
        vertices.append(Vector((x,y,z))*.001)
    return vertices


def detail(append, front, ribbon, scalp):
    rng=random.Random(1739)
    for s in (-1,1):
        def pt(x,z,h=.32,side=s):
            return front(side*x*.001,z*.001,h*.001)
        # Brow, creased lower eyelid and the fold beside the mouth.
        for i in range(9):
            x = 16+i*4.1
            z = 1628+.15*i+3*math.sin(.32*i)
            ribbon([(pt(x,z),.002),(pt(x+4,z+4,2),.003),(pt(x+10,z+3),.0004)],(2,4,4)[i%3])
        for x,z,end,drop,sag in ((21,1603,55,5,4),(29,1595,49,3,2),
                                 (52,1609,70,4,1),(54,1607,67,9,0),
                                 (18,1560,34,32,-2),(30,1530,39,16,1)):
            ribbon([(pt(x+(end-x)*t,z-drop*t-sag*math.sin(math.pi*t),.15),
                     .00019+.0006*math.sin(math.pi*t)) for t in (0,.25,.5,.75,1)],9)
        # Salt-and-pepper stubble fades out towards the cheekbones.
        for _ in range(242):
            x = rng.uniform(.55,55)
            z = 1471+.68*x+rng.uniform(0,54)
            if z>1524 and x<34:
                continue
            ribbon([(pt(x,z,.19),.00068),(pt(x+rng.uniform(-.15,.85),z-rng.uniform(1.6,4),.54),.00021)],rng.choice((4,4,8,4,0,4)))
        for i in range(31):
            x = 1+i*.81
            z = 1551-.19*x+2*math.sin(2*i)
            ribbon([(pt(x,z),.001),(pt(x+1,z-4,1.6),.0012),(pt(x+3,z-6),.00025)],(4,8,4,2)[i%4])
        # Swept-back iron-grey hair, cut short above each ear, longer at the nape.
        for i in range(50):
            a = 1.01+i*.043
            start = 1.683 + .028*worker.cuts.fade((a-1.11)/1.2)+.005*math.sin(i*1.7)
            length = start-1.617+.081*worker.cuts.fade((a-1.31)/.72)+.009*math.sin(i*2.72)
            ribbon([(scalp(s*(a+.36*t+.019*math.sin(i*23+t*5)),start-length*t,.003+.006*t),
                     .0005+.009*math.sin(math.pi*t)**.55)
                    for t in (0,.26,.58,.84,1)],(2,4,4,2,4,4,4,2)[i%8])


def sweep(rows,point,closed=False,n=44):
    vertices = [point(r,math.tau*i/n) for r in rows for i in range(n)]
    faces = []
    for j in range(len(rows) if closed else len(rows)-1):
        a,b = n*j,n*((j+1)%len(rows))
        for k in range(n):
            m=(k+1)%n
            faces.append((a+k,a+m,b+m,b+k))
    if not closed:
        faces.extend((tuple(reversed(range(n))),tuple(range(len(vertices)-n,len(vertices)))))
    return vertices,faces


class Driver(CounterWorker):
    def hat(self):
        self.item("headwear.everyday")
        def felt(row,a):
            rx,ry,h,t = row
            s,c=math.sin(a),math.cos(a)
            pinch = math.exp(-((c-.76)/.19)**2)*t
            return Vector((s*(rx-.012*pinch),-.009-c*(ry-.009*pinch),
                           h+.005*s-.004*c-.006*t*c+.002*math.sin(3*a)*t))
        crown = sweep(((.104,.110,1.647,0),(.11,.117,1.655,0),(.108,.115,1.685,0),
                       (.103,.109,1.734,.95),(.098,.104,1.746,1),(.089,.095,1.751,1),
                       (.077,.083,1.747,.98),(.054,.069,1.731,.63),(.032,.052,1.728,0)),felt)
        self.add(HAT+"Crown",crown,"head","cap_everyday")
        band = sweep(((.111,.118,1.657,0),(.113,.12,1.66,0),(.111,.118,1.681,0),
                      (.109,.116,1.683,0),(.106,.113,1.681,0),(.108,.115,1.658,0)),felt,True)
        buckle = base.make_tapered_box((-.111,-.044,1.65),(-.11,-.044,1.677),
                                       (.008,.038,0),(.008,.031,0))
        self.add(HAT+"Band",base.combine_geometry(band,buckle),"head","seam")
        def brim(row,a):
            t,d = row
            s,c = math.sin(a),math.cos(a)
            curl = .022*s*s*t*t - .019*c*t + .005*math.sin(3*a+.4)*t
            return Vector((s*(.101+.103*t),-.01-c*(.108+.098*t),
                           1.651+.005*s-.004*c + curl + d))
        # Turned binding over a thick, uninterrupted oval brim.
        peak = sweep(((0,-.003),(.42,-.004),(.86,-.004),(.97,-.004),(1,-.001),
                      (1,.002),(.98,.004),(.95,.004),(.92,.002),(.68,.002),(.33,.003),(0,.003)),brim,True)
        self.add(HAT+"Peak",peak,"head","cap_everyday")

    @staticmethod
    def soft_felt(brim):
        # A stiff inner band and a soft bound edge. Both faces of the felt
        # turn together, including the piping. Angular weights sum to one.
        for sector in range(8):
            a = sector*math.pi/4
            for kind,sign in (("Lift",1),("Dip",-1)):
                key = brim.shape_key_add(name=f"Felt{kind}{sector}",from_mix=False)
                for v,dst in zip(brim.data.vertices,key.data):
                    x,y,_ = v.co + brim.location
                    theta = math.atan2(-x/.204,-(y+.01)/.206)
                    r = math.hypot(x/.204,(y+.01)/.206)
                    free = max(0,min(1,(r-.55)/.45))
                    arc = abs(math.remainder(theta-a,math.tau))
                    weight = free**1.65*(.5+.5*math.cos(min(math.pi,4*arc)))
                    dst.co = v.co+weight*Vector((.013*math.sin(theta),.013*math.cos(theta),sign*.027))

    def oilskin(self):
        self.item("outerwear.ferryman")
        # Use the common 24-column raglan pattern. Preserve the original hem overlap.
        self.trunk("CLO_Outer_workBody",((.853,.221,.156,.013),(.927,.217,.156,.008),
                   (1.07,.216,.152,0.),(1.244,.222,.145,-.008),(1.356,.216,.132,-.010),
                   (1.407,.181,.111,-.014),(1.452,.099,.091,-.017)),"ferryman_oilcloth",sides=24)
        for side in ("L","R"):
            self.arm("CLO_Outer_workSleeve."+side,side,
                     (.06,.08,.082,.067,.059,.054,.049,.043,.037),"ferryman_oilcloth",sides=14)
        body.tailor_clothes(self)
        self.result.parts[:] = [p for p in self.result.parts if "Sleeve." not in p.obj.name]
        coat = self.sew()
        coat.name = COAT+"Body"
        for s,side in ((1,"L"),(-1,"R")):
            # Stand collar turns back at the lapel. Inside return masks its cut edge.
            def turn(row,a,sign=s):
                u,v = row
                t = a/math.tau
                angle = .38 + 2.85*t
                radius = .112 + .018*u + v
                drop = math.exp(-t*9)
                return Vector((sign*math.sin(angle)*radius,-.013-math.cos(angle)*radius,
                               1.393+.104*u+.014*t - drop*(.109-.061*u)))
            panels = [turn(r,math.tau*i/20) for r in ((0,0),(.62,.004),(.98,.002),(1,0),
                      (.97,-.005),(.62,-.006),(0,-.006)) for i in range(21)]
            faces=[]
            for j in range(7):
                a,b=j*21,((j+1)%7)*21
                faces.extend((a+i,a+i+1,b+i+1,b+i) for i in range(20))
            faces.extend((tuple(range(0,147,21)),tuple(range(146,0,-21))))
            edge = worker.tube([(s*.012,-.146,.873),(s*.015,-.161,1.04),
                                (s*.022,-.165,1.22),(s*.052,-.147,1.355),(s*.05,-.13,1.402)],
                               (.009,.011,.012,.016,.005),8,.64)
            outer=self.add(COAT+"Facing."+side,base.combine_geometry(worker.outward((panels,faces)),edge),
                           "chest","ferryman_binding")
            self.weights(outer,[self.trunk_weight((v.co+outer.location).z) for v in outer.data.vertices])
        return coat

    def build_driver(self):
        self.begin("LastRoute")
        face=portrait(self,PROFILE,face_form,detail)
        coat=self.oilskin()
        self.hat()
        for part in self.result.parts:
            if part.obj.name.startswith(HAT):
                worker.surfaces.assign_chart(part,"binding" if part.obj.name.endswith("Band") else "woolCoat")
            else:
                self.uv(part)
        result=self.finish(face,coat)
        self.garment_shapes(*(p.obj for p in result.parts if p.obj not in (face,coat)))
        self.soft_felt(next(p.obj for p in result.parts if p.obj.name == HAT+"Peak"))
        return result


def review(builder):
    builder.active_item=None
    builder.trunk("Neck",((1.39,.084,.07,0),(1.45,.06,.06,-.01),(1.51,.054,.056,-.02)),"skin","body",16)
    builder.uv(builder.result.parts[-1])
    scene,cam=studio(builder)
    for part in builder.result.parts:
        ob = part.obj
        if ob.name.startswith(HAT):
            ob.color=worker.hex_to_linear_rgba("57412E" if ob.name.endswith("Band") else "292D2B")
    keys=last_route_driver_poses.action_keys(base)
    for name,loc,h,size,pose in (("Face",(-.61,-3,1.60),1.59,.53,base.CITIZEN_HANGING_ARMS),
                                 ("Profile",(3,-.44,1.59),1.56,.61,base.CITIZEN_HANGING_ARMS),
                                 ("Perch",(1,-3,1.85),1.44,.94,keys["FerrymanWait"][0][1])):
        capture(scene,cam,builder,"RouteFelt"+name,loc,h,size,pose)
    felt = next(p.obj for p in builder.result.parts if p.obj.name == HAT+"Peak")
    felt.data.shape_keys.key_blocks["FeltLift2"].value = 1.
    capture(scene,cam,builder,"RouteFeltFlex",(0,-3,1.68),1.638,.49,base.CITIZEN_HANGING_ARMS)
    for part in builder.result.parts:
        if part.obj.name.startswith(HAT):
            part.obj.hide_render = True
    capture(scene,cam,builder,"RouteFeltBare",(-2,-2,1.93),1.59,.51,base.CITIZEN_HANGING_ARMS)


if __name__=="__main__":
    driver=Driver()
    model=driver.build_driver()
    if "--validate-only" not in sys.argv:
        worker.export_model(OUT,model)
    if "--review" in sys.argv:
        review(driver)
