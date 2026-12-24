"""The publican. Export only his fitted parts on the stock worker bind pose."""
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

OUT = ROOT / "Assets/Resources/Bar/Publican.fbx"

# Wider mandibular angles, a forward chin, a low flat crown. Millimetres.
PROFILE = ((1465, 45, 54, -43), (1481, 73, 72, -35), (1509, 94, 90, -26),
           (1535, 100, 94, -23), (1570, 108, 98, -22), (1598, 109, 98, -20),
           (1625, 107, 96, -18), (1654, 105, 94, -14), (1684, 95, 86, -7),
           (1710, 76, 68, -2), (1728, 45, 41, 2), (1735, 4, 5, 3))


def sculpt_face(src, keys):
    vertices = []
    bell = sculpt._bell
    for i, xyz in enumerate(src):
        x, y, z = (c*1000 for c in xyz)
        a = abs(x)
        # Recess both lips into the plane of the jaw,
        # leaving a visible vermilion edge even in the open speech pose.
        mouth = max(0., 1-(a/29)**2)
        y += 17*mouth*bell(z, 1537, 16)
        y -= 4*bell(a, 10, 25)*bell(z, 1504, 15)
        z -= 3.7*bell(a, 29, 12)*bell(z, 1537, 10)
        y += 6*bell(a, 0, 10)*bell(z, 1565, 7)
        y -= 5*bell(a, 15, 8)*bell(z, 1568, 11)
        x += 2.7*bell(a, 0, 14)*bell(z, 1586, 18)
        # Heavy inner brows, hooded lids and short under-eye troughs.
        y -= 6*bell(a, 32, 25)*bell(z, 1631, 10)
        y += 3*bell(a, 37, 16)*bell(z, 1602, 4)
        if 1600 < z < 1623 and 20 < a < 55:
            z = 1612 + (z-1612)*.76
            keys["Face.Blink"][i].z *= .76
        if 1623 < z < 1648 and a < 56:
            z -= (9 if z < 1635 else 6)*bell(a, 20, 22)
        vertices.append(Vector((x, y, z))*.001)

    return vertices


def dress_head(append, front, ribbon, scalp):
    bell = sculpt._bell
    def whisker_motion(name, p):
        w = max(0., 1-(p.x/.029)**2)
        if name == "Face.Round":
            return Vector((-.12*p.x, -.0045, .001))*w
        return Vector((0, 0, .0015*w if name == "Face.Open" else 0))

    for s in [-1, 1]:
        # Dense split walrus moustache, tips dropping beyond the mouth corners.
        for k in range(6):
            t = k/5
            path = [(front(s*x*.001, z*.001, lift*.001), r*.001)
                    for x, z, lift, r in ((.5, 1552-6*t, 1, 1.6), (10, 1552-7*t, 4+t, 4.8),
                    (21, 1549-7*t, 5+t, 5), (31, 1544-7*t, 4, 4.7),
                    (38+5*(1-t), 1535-8*t, 3, 3.5), (43+5*(1-t), 1524-9*t, 1, .6))]
            ribbon(path, (2, 4, 2, 4, 2, 4)[k], whisker_motion)
        # Short temple creases and the fold from nostril to cheek.
        for start, end, z, drop in ((53, 69, 1610, 1), (53, 66, 1609, -5), (24, 51, 1558, -31)):
            ribbon([(front(s*(start+(end-start)*t)*.001, (z+drop*t)*.001, .0002),
                     .00025+.00052*math.sin(t*math.pi)) for t in (0, .3, .7, 1)], 9)
    for z, width in ((1651, .049), (1661, .038)):
        ribbon([(front(width*t, z*.001-.002*t*t+.0008*math.sin(6*t), .00018),
                 .00015+.00058*(1-t*t)) for t in (i/8 for i in range(-8, 9))], 9)

    # Close-cut hair swept back from a widow's peak. Silver over the ears.
    points, polys, colours = [], [], []
    n = 64
    for j in range(n):
        a = math.tau*j/n
        d = abs((a+math.pi)%math.tau-math.pi)
        low = 1.685+.018*bell(d, .59, .28)-.090*worker.cuts.fade((d-.75)/.75)
        low -= .035*bell(d, 1.16, .11)+.053*worker.cuts.fade((d-1.62)/1.18)
        for k, t in enumerate((0., .055, .20, .40, .60, .78, .91, 1.)):
            angle = a+.16*t
            relief = -.002 if k == 0 else .004+(.002*math.sin(j*2.4)+.005)*math.sin(math.pi*t)
            p = scalp(angle, low+(1.735-low)*t, relief)
            p.z += (.011+.003*bell(d, 0, .65))*math.sin(t*math.pi*.8)
            points.append(p)
            if k:
                b, c = 8*j+k, 8*((j+1)%n)+k
                polys.append((b-1, c-1, c, b))
                grey = 1.06 < d < 2.24 and t < .54-.42*abs(d-1.38)
                colours.append(4 if grey else 2)
    polys.append(tuple(8*j+7 for j in range(n)))
    colours.append(2)
    append(points, polys, colours.__getitem__)
class Publican(CounterWorker):
    def add(self, name, geometry, *args, **kwargs):
        if name != "CLO_ApronPanel":
            return super().add(name, geometry, *args, **kwargs)
        # Reinforce both neck-strap ends. A replacement tab on his right has
        # a second row of coarse stitches. Sew everything into the bib field.
        vertices, faces = map(list, geometry)
        surface = BVHTree.FromPolygons(vertices, faces)
        def seat(x, z, offset):
            hit = surface.ray_cast((x, -.3, z), (0, 1, 0))[0]
            return (x, hit.y-offset, z)
        self.trim = {}
        def patch(geom, colour):
            first = len(vertices)
            vertices.extend(geom[0])
            for poly in geom[1]:
                self.trim[len(faces)] = colour
                faces.append(tuple(first+i for i in poly))
        for s in (1, -1):
            x = s*.091
            z = 1.253 if s == -1 else 1.270
            outline = [(-.016, 1.308), (-.016, z+.009), (0, z), (.016, z+.009), (.016, 1.308)]
            patch(worker.cloth_panel(([seat(x+u, h, .006) for u, h in outline], [(0, 1, 2, 3, 4)])),
                  10 if s == -1 else 4)
            patch(base.make_ellipsoid(seat(x, 1.291, .007), (.006, .003, .006), 10, 4), 0)
            if s == -1:
                for k in range(5):
                    h = z+.013+k*.007
                    patch(worker.tube([seat(x-.012, h, .006), seat(x-.005, h+.002, .007)],
                                      [.0012, .0012], 5), 0)
        return super().add(name, (vertices, faces), *args, **kwargs)

    def fittings(self):
        self.begin("Publican")
        face = portrait(self, PROFILE, sculpt_face, dress_head)
        self.trunk("GEO_Neck", ((1.387,.089,.072,-.002), (1.421,.079,.070,-.010),
                  (1.447,.073,.066,-.016), (1.471,.070,.062,-.020),
                  (1.50,.067,.060,-.022)), "skin", "body", 16)
        neck = bpy.data.objects["GEO_Neck"]
        self.weights(neck, [{"neck": t, "chest": 1-t} for t in
                     (max(0, min(1, (v.co.z+neck.location.z-1.41)/.05)) for v in neck.data.vertices)])
        self.apron()
        self.item("outerwear.work")
        self.outer("work")
        body.tailor_clothes(self)
        self.result.parts[:] = [p for p in self.result.parts if p.obj.name in ("GEO_FaceSurface","GEO_Neck","CLO_ApronPanel","CLO_Outer_workBody")]
        coat = self.sew()
        for part in self.result.parts:
            self.uv(part)
        bib = bpy.data.objects["CLO_ApronPanel"]
        for index, tint in self.trim.items():
            for loop in bib.data.polygons[index].loop_indices:
                bib.data.uv_layers.active.data[loop].uv = swatch(tint)
        return self.finish(face, coat, bib)


def review(builder):
    scene, cam = studio(builder)
    for obj in (bpy.data.objects["CLO_ApronPanel"],bpy.data.objects["CLO_Outer_workBody"]):
        obj.data.shape_keys.key_blocks["BodyShape.Broad"].value = .95
        obj.data.shape_keys.key_blocks["BodyShape.Chubby"].value = .36
    poses = base.animation_keys()
    for ob in bpy.context.scene.objects:
        if ob.name.startswith("CLO_"):
            dye = "936849" if ob.name == "CLO_ApronPanel" else "664734" if "Apron" in ob.name else "344345"
            ob.color = worker.hex_to_linear_rgba(dye)
    for label, loc, h, size in (("Front",(.2,-3,1.59),1.60,.36), ("Side",(3,-.06,1.60),1.60,.36),
                                ("Chest",(-1.4,-3,1.58),1.41,.76),
                                ("Rest",(0,-3,1.58),1.34,.95), ("Wipe",(.65,-3,1.58),1.29,1.04),
                                ("Pour",(-1.5,-3,1.58),1.29,1.04)):
        pose = {"Rest":base.CITIZEN_HANGING_ARMS, "Wipe":poses["CafeAttendantWipe"][2][1],
                "Pour":poses["CafeAttendantPour"][3][1]}.get(label,{})
        capture(scene, cam, builder, "Publican"+label, loc, h, size, pose)


if __name__ == "__main__":
    actor = Publican()
    parts = actor.fittings()
    if "--validate-only" not in sys.argv:
        worker.export_model(OUT, parts)
    if "--review" in sys.argv:
        review(actor)
