"""Fitted portrait, gauntlets and buttoned smock for the household laundry."""
import math
import sys
from pathlib import Path

import bpy
from mathutils import Vector
from mathutils.bvhtree import BVHTree

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parent))
from counter_worker import ROOT, CounterWorker, base, body, portrait, sculpt, worker

OUT = ROOT / "Assets/Resources/City/LaundryPressman.fbx"
PROFILE = ((1465,42,58,-30),(1485,59,72,-24),(1508,73,80,-20),
           (1541,84,88,-15),(1570,94,93,-10),(1598,96,94,-9),
           (1625,94,94,-8),(1654,96,94,-6),(1684,91,86,-3),
           (1710,72,71,0),(1731,47,49,1),(1740,6,6,2))


def features(src, keys):
    points = []
    bell = sculpt._bell
    for i, xyz in enumerate(src):
        x, y, z = (n*1000 for n in xyz)
        a = abs(x)
        # Flatten the muzzle, tighten the lip seam, sharpen bridge and cheekbones.
        y += 15*bell(a,0,29)*bell(z,1537,18)
        y -= 9*bell(a,0,11)*bell(z,1574,24)
        y -= 6*bell(a,57,20)*bell(z,1587,13)
        y += 4*bell(a,57,22)*bell(z,1552,18)
        z -= 4*bell(a,0,11)*bell(z,1571,12)
        if 1600 < z < 1624 and 18 < a < 56:
            z = 1612+(z-1612)*.76
            keys["Face.Blink"][i].z *= .76
        points.append(Vector((x,y,z))*.001)
    return points


def details(append, front, ribbon, scalp):
    for s in (-1,1):
        append(*base.make_ellipsoid((s*.092,-.006,1.588),(.016,.021,.036),12,6),10)
        ribbon([((s*.102,-.019,1.564),.003), ((s*.106,-.024,1.59),.004),
                ((s*.102,-.018,1.605),.002)],9)
        def stroke(samples, shade, s=s):
            ribbon([(front(s*x*.001, z*.001, r*.0006),r*.001) for x,z,r in samples],shade)
        stroke([(16,1635,.7),(32,1642,2.6),(46,1644,2.1),(61,1638,.34)],4)
        stroke([(21,1602,.45),(35,1598,2.6),(48,1599,1.6),(56,1603,.32)],9)
        stroke([(27,1595,.32),(41,1592,.79),(52,1595,.18)],9)
        stroke([(25,1561,.22),(34,1552,.65),(42,1533,.24)],9)
        # Wire rims sit clear of the moving lids. Arms turn down behind the ears.
        rim = [((s*(.039+.031*math.cos(t)), -.115+.006*math.cos(t),
                 1.610+.031*math.sin(t)),.00195) for t in (j*math.tau/26 for j in range(27))]
        ribbon(rim,4)
        ribbon([((s*.069,-.109,1.614),.0023), ((s*.093,-.086,1.614),.0021),
                ((s*.102,-.004,1.613),.002), ((s*.103,.011,1.587),.0016)],4)
        append(*base.make_ellipsoid((s*.07,-.109,1.614),(.004,.003,.003),7,4),8)
    ribbon([((x,y,z),.002) for x,y,z in ((-.010,-.121,1.617),(0,-.125,1.622),
                                         (.010,-.121,1.617))],4)

    # Scalloped hairline with a left part. Solid cap under swept, tapering locks.
    def edge(a):
        return 1.683-.089*worker.cuts.fade((abs(a)-.64)/.63)-.066*worker.cuts.fade((abs(a)-1.54)/.75)+.008*math.sin(4*a)
    points, faces = [], []
    n = 54
    for j in range(19):
        for k in range(n):
            a = math.tau*(k/n-.5)
            h = edge(a)+(1.740-edge(a))*j/18
            q = scalp(a,h,.005 if j else -.001)
            q.z += .009*(j/18)**4
            points.append(q)
            if j:
                i = (j-1)*n+k
                q = (j-1)*n+(k+1)%n
                faces.append((i,q,q+n,i+n))
    faces.append(tuple(range(n*18,n*19)))
    append(points,faces,4)
    # Continue the sweep across the crown, meeting a narrow off-centre part.
    for j in range(15):
        y = -.052 + j*.0069
        strand = []
        for i in range(12):
            t = i/11
            x = -.073+t*.119
            pos = Vector((x, y-.012*math.sin(t*math.pi), 1.70))
            radius = math.hypot(pos.x, pos.y)
            pos.z = 1.749 - .012*(radius/.047)**1.8 - max(0,radius-.048)*.55
            strand.append((pos,.0009+.0049*math.sin(t*math.pi)))
        ribbon(strand,4)
    for j in range(80):
        a = -math.pi + j*math.tau/80
        sweep = (1 if a>-.43 else -1)*(.19+.67*max(0,math.cos(a)))
        ribbon([(scalp(a+sweep*t,edge(a)+(1.739-edge(a))*t,.006+.004*math.sin(t*math.pi))+Vector((0,0,.007*t**4)),r)
                for t,r in ((0,.001),(.19,.005),(.5,.006),(.77,.005),(1,.001))],
               0 if 1.02<abs(a)<1.93 and j%3==0 else 4)


class Pressman(CounterWorker):
    def fittings(self):
        self.begin("LaundryPressman")
        face = portrait(self, PROFILE, features, details)
        self.apron()
        self.item("outerwear.work")
        self.outer("work")
        body.tailor_clothes(self)
        self.hands()
        self.item("gloves.work")
        self.hands(gloves=True)
        self.result.parts[:] = [p for p in self.result.parts if p.obj.name.startswith(
            ("GEO_FaceSurface","CLO_Apron","CLO_Outer_workBody","CLO_Glove"))]
        self.item("outerwear.work")
        for side in ("L","R"):
            bone = "forearm."+side
            arm = base.BONE_BY_NAME[bone]
            start,end = Vector(arm.head), Vector(arm.tail)
            sleeve = bpy.data.objects["CLO_Outer_workSleeve."+side]
            for row,(t,r) in enumerate(((.14,.058),(.16,.06),(.18,.062),(.19,.06),(.207,.055),(.246,.042)),10):
                ring = sleeve.data.vertices[row*14:(row+1)*14]
                centre = sum((v.co for v in ring), Vector())/14
                for v in ring:
                    v.co = start.lerp(end,t) + (v.co-centre).normalized()*r - sleeve.location
            cuff = "CLO_Outer_workPocket."+side
            bpy.data.objects[cuff].name = "Unused"+cuff
            rows = ((.198,.054),(.216,.068),(.255,.069),(.285,.061),(.31,.06),(.48,.052),
                    (.75,.039),(.82,.038),(.86,.034),(.9,.036),(.95,.032),(1.035,.029))
            obj = self.add(cuff, worker.tube([start.lerp(end,t) for t,r in rows],
                           [r for t,r in rows],14,.94),bone,"glove")
            self.weights(obj,[{bone:1.} for _ in obj.data.vertices])
        coat = self.sew()
        # Longer work smock, restrained waist and a clean break at the knees.
        for v in coat.data.vertices:
            p = v.co+coat.location
            if p.z < 1.015 and abs(p.x)<.225:
                fall = worker.cuts.fade((1.015-p.z)/.08)
                v.co.z -= .142*fall
                v.co.x += .23*p.x*fall
                v.co.y += .41*p.y*fall
        surface = BVHTree.FromPolygons([v.co+coat.location for v in coat.data.vertices],
                                        [tuple(f.vertices) for f in coat.data.polygons])
        def insert(slot,geom):
            name = "CLO_Outer_work"+slot
            bpy.data.objects[name].name="Unused"+name
            obj = self.add(name,geom,"chest","outer_work")
            self.weights(obj,[self.trunk_weight(v.co.z+obj.location.z) for v in obj.data.vertices])

        # White shirt with two turned collar points and one dark top button.
        pts, polys = [], []
        for j,(h,half) in enumerate(((1.303,.004),(1.35,.042),(1.39,.066),(1.42,.071))):
            for i in range(13):
                f=(i-6)/6
                z=h-(.012*(1-abs(f)) if j==3 else .024*(1-abs(abs(f)-.63)*2) if j==1 else 0)
                x=half*f
                point=surface.ray_cast((x,-.40,z),(0,1,0))[0]
                pts.append((x,point.y-.004-.009*(j==1),z))
                k=j*13+i
                if j and i:
                    polys.append((k-14,k-13,k,k-1))
        insert("Button3",worker.cloth_panel((pts,polys)))
        insert("Button2",base.make_ellipsoid((0,pts[32][1]-.003,1.39),(.006,.004,.006),8,4))
        # Brush is sunk into the pocket. Only the wooden back and bristles emerge.
        insert("Button1",worker.tube([(.048,-.175,1.001),(.058,-.177,1.075)],[.014,.015],8,.48))
        points,faces=[],[]
        for j in range(6):
            vs,fs=worker.tube([(.052+j*.0018,-.173,1.036+j*.006),
                               (.082+j*.0018,-.173,1.033+j*.006)],[.0032,.0026],6)
            faces.extend(tuple(i+len(points) for i in f) for f in fs)
            points.extend(vs)
        insert("Button0",(points,faces))
        for part in self.result.parts:
            obj=part.obj
            if obj.name.startswith(("CLO_Outer_workPocket","CLO_Apron","CLO_Glove")):
                worker.surfaces.assign_chart(part,"rubber")
            else:
                self.uv(part)
            if obj.name.startswith("CLO_Glove"):
                old=obj.name.replace("CLO_Glove","GEO_Hand")
                bpy.data.objects[old].name="Unused"+old
                obj.name=old
        parts=self.finish(face,coat)
        self.garment_shapes(*(p.obj for p in parts.parts if p.obj not in (face,coat)))
        return parts


if __name__=="__main__":
    result=Pressman().fittings()
    count=sum(len(f.vertices)-2 for p in result.parts for f in p.obj.data.polygons)
    if count>22000:
        raise ValueError("Too many triangles for laundry worker")
    if "--validate-only" not in sys.argv:
        worker.export_model(OUT,result)
    print("Laundry worker triangles",count)
