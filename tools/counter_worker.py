"""Shared worker skin, welded shoulders, garment morphs and portrait studio."""
import importlib.util
import itertools
import math
import sys
from pathlib import Path

import bpy
from mathutils import Vector
from mathutils.bvhtree import BVHTree

sys.dont_write_bytecode = True
spec = importlib.util.spec_from_file_location("worker", Path(__file__).with_name("build-default-npc-3d-model.py"))
worker = importlib.util.module_from_spec(spec)
spec.loader.exec_module(worker)
base, sculpt, body = worker.base, worker.sculpt, worker.default_npc_body
ROOT = worker.ROOT

def swatch(index):
    # Polygon pigments in the shared worker atlas. No portraits or mouth tiles.
    return .75 + (index+.5)/48, .9375/4


def portrait(builder, profile, sculpt_face, dress_head):
    rows = [tuple(t/1000 for t in row) for row in profile]
    (src, faces), chart, keys = sculpt.build(rows)
    keys = {k: v for k, v in keys.items() if k in sculpt.NAMES[:7]}
    uv = [(.75+u/4, v/4) for u, v in sculpt.flat_uv(chart)]
    vertices = sculpt_face(src, keys)
    def append(points, polygons, pigment, movement=None):
        start = len(vertices)
        vertices.extend(points)
        for name, offsets in keys.items():
            offsets.extend(movement(name, p) if movement else Vector() for p in points)
        for j, indices in enumerate(polygons):
            faces.append(tuple(start+k for k in indices))
            uv.extend([swatch(pigment(j) if callable(pigment) else pigment)]*len(indices))

    # Weld the side boundaries to the nape. The whole head uses one renderer.
    seam = len(vertices)-2*len(rows)
    rings = []
    for r, (h, rx, ry, cy) in enumerate(rows):
        ring = [seam+len(rows)+r]
        for k in range(1, 18):
            angle = math.radians(72+k*12)
            ring.append(len(vertices))
            append([Vector((rx*math.sin(angle), cy-ry*math.cos(angle), h))], [], 10)
        rings.append(ring+[seam+r])
    for lo, hi in itertools.pairwise(rings):
        for j in range(18):
            faces.append((lo[j], lo[j+1], hi[j+1], hi[j]))
            uv.extend([swatch(10)]*4)
    for z, cy, reverse in ((rows[0][0], rows[0][3], True), (rows[-1][0], rows[-1][3], False)):
        cap = sorted((i for i, p in enumerate(vertices) if abs(p.z-z) < .000001),
                     key=lambda i: math.atan2(vertices[i].y-cy, vertices[i].x), reverse=reverse)
        faces.append(tuple(cap))
        uv.extend([swatch(10)]*len(cap))
    surface = BVHTree.FromPolygons(vertices, faces)

    def front(x, z, lift):
        hit = surface.ray_cast((x, -.30, z), (0, 1, 0))[0]
        if hit is None:
            raise ValueError((x, z))
        return Vector((x, hit.y-lift, z))

    def ribbon(path, tint, motion=None):
        points, radii = zip(*path)
        geom = worker.tube(points, radii, 6, .72)
        append(*geom, tint, motion)

    def scalp(angle, h, relief):
        lo, hi = next((a, b) for a, b in itertools.pairwise(rows) if a[0] <= h <= b[0])
        t = (h-lo[0])/(hi[0]-lo[0])
        x, y, cy = [a+(b-a)*t for a, b in zip(lo[1:], hi[1:])]
        return Vector(((x+relief)*math.sin(angle), cy-(y+relief)*math.cos(angle), h))
    dress_head(append, front, ribbon, scalp)
    face = builder.add_part("GEO_FaceSurface", (vertices, faces), "head", "facial_atlas", "white")
    for poly in face.data.polygons:
        poly.use_smooth = True
    sculpt.bind(face, uv, keys)
    return face


class CounterWorker(worker.WorkerBuilder):
    def sew(self, prefix="CLO_Outer_work"):
        # Replace both side panels with continuous armholes. Connect each one
        # to the first full sleeve ring, keeping the worker elbow and cuff.
        coat = bpy.data.objects[prefix+"Body"]
        def read(obj):
            v = [a.co+obj.location for a in obj.data.vertices]
            w = [{obj.vertex_groups[g.group].name:g.weight for g in a.groups} for a in obj.data.vertices]
            return v, w
        vertices, weights = read(coat)
        sides = 24
        low, high = len(vertices)//sides-5, len(vertices)//sides-2
        def ring(r, k):
            return r*sides+k%sides
        for q in vertices:
            q.z += .047*worker.cuts.fade((abs(q.x)-.085)/.09)*worker.cuts.fade((q.z-1.316)/.056)
        holes = {frozenset((ring(r,k),ring(r,k+1),ring(r+1,k+1),ring(r+1,k)))
                 for centre in (0,12) for r in range(low, high) for k in range(centre-2,centre+2)}
        polys = [tuple(f.vertices) for f in coat.data.polygons if frozenset(f.vertices) not in holes]
        for side, centre in (("L",0),("R",12)):
            sleeve = bpy.data.objects[prefix+"Sleeve."+side]
            points, skin = read(sleeve)
            # Outward circuit, from lower front around the armpit and over the cap.
            path = ([ring(low,k) for k in range(centre-2,centre+2)]
                    + [ring(r,centre+2) for r in range(low,high)]
                    + [ring(high,k) for k in range(centre+2,centre-2,-1)]
                    + [ring(r,centre-2) for r in range(high,low,-1)])
            start = len(vertices)
            vertices.extend(points[28:])
            weights.extend(skin[28:])
            polys.extend(tuple(start+i-28 for i in f.vertices) for f in sleeve.data.polygons if min(f.vertices)>=28)
            def distance(shift, start=start, path=path):
                return sum((vertices[idx]-vertices[start+(k+shift)%14]).length_squared for k,idx in enumerate(path))
            shift = min(range(14),key=distance)
            end = [start+(k+shift)%14 for k in range(14)]
            last = path
            for t in (.34, .68, 1.):
                rim = []
                for i,j in zip(path,end):
                    if t == 1:
                        rim.append(j)
                        continue
                    rim.append(len(vertices))
                    p = vertices[i].lerp(vertices[j],t)
                    dome = math.sin(t*math.pi)
                    p.z += dome*(.031*worker.cuts.fade((vertices[i].z-1.32)/.07)-.008)
                    p.y *= 1+.22*dome
                    vertices.append(p)
                    weights.append({"chest":1-t, "upper_arm."+side:t})
                polys.extend((last[k-1],last[k],rim[k],rim[k-1]) for k in range(14))
                last = rim
            bpy.data.objects.remove(sleeve,do_unlink=True)
        # Round the cap and share shoulder rotation progressively towards the neck.
        for _ in range(3):
            prev = [p.copy() for p in vertices]
            near = [set() for p in vertices]
            for f in polys:
                for i,j in zip(f, f[1:]+f[:1]):
                    near[i].add(j)
                    near[j].add(i)
            for i, q in enumerate(vertices):
                if not near[i] or not .121 < abs(q.x) < .345 or q.z < 1.24:
                    continue
                average = sum((prev[j] for j in near[i]),Vector())/len(near[i])
                q[:] = prev[i].lerp(average,.43)
                t = worker.cuts.fade((abs(q.x)-.127)/.164)
                weights[i] = {"chest":1-t, "upper_arm."+("L" if q.x>0 else "R"):t}
        used = sorted({i for f in polys for i in f})
        lookup = {i:j for j,i in enumerate(used)}
        coat.data.clear_geometry()
        coat.data.from_pydata([vertices[i]-coat.location for i in used], [],
                              [tuple(lookup[i] for i in f) for f in polys])
        self.weights(coat,[weights[i] for i in used])
        for f in coat.data.polygons:
            f.use_smooth = True
        coat.data.update()
        # A closed manifold has no shoulder boundary even under extreme IK.
        import bmesh
        mesh = bmesh.new()
        mesh.from_mesh(coat.data)
        if not all(edge.is_contiguous for edge in mesh.edges):
            raise ValueError("Open or reversed shirt seam")
        mesh.free()
        return coat

    def begin(self, label):
        self.reset_scene()
        collection = bpy.data.collections.new(label)
        bpy.context.scene.collection.children.link(collection)
        root = bpy.data.objects.new("ROOT_Player", None)
        collection.objects.link(root)
        rig = self.create_armature(collection, root)
        self.result = base.BuildResult(root, rig, collection, self.create_shared_material())
        base.PALETTE.update({k:worker.hex_to_linear_rgba(v) for k, v in worker.COLORS.items()})

    def garment_shapes(self, *garments):
        rig = self.result.rig
        bpy.context.view_layer.update()
        for garment in garments:
            if garment.data.shape_keys is None:
                garment.shape_key_add(name="Basis")
            for name in body.SHAPE_NAMES:
                shape = garment.shape_key_add(name=name, from_mix=False)
                for v, dest in zip(garment.data.vertices, shape.data):
                    weights = {garment.vertex_groups[g.group].name: g.weight for g in v.groups}
                    dest.co = body.shaped_point(v.co+garment.location, name, rig, weights)-garment.location
            worker.cuts.frame_shape(garment)

    def finish(self, face, *garments):
        self.garment_shapes(*garments)
        base.npc_joint_surfaces.correct_continuous(self.result)
        for obj in (p.obj for p in self.result.parts):
            if obj.data.validate() or any(not v.co.length < 2 for v in obj.data.vertices):
                raise ValueError(obj.name)
        for key in face.data.shape_keys.key_blocks[1:]:
            if max((a.co-b.co).length for a, b in zip(key.data, face.data.vertices)) < .001:
                raise ValueError(key.name)
        return self.result


def studio(builder):
    # Studio checks use the same worker clothes and polygon pigments.
    start = len(builder.result.parts)
    builder.active_item = None
    for side, s in (("L", 1), ("R", -1)):
        builder.add("Ear."+side, base.make_ellipsoid((s*.105,-.001,1.598),(.020,.022,.037),10,6),
                    "head","skin","body_detail")
    for part in builder.result.parts[start:]:
        builder.uv(part)
    mat = builder.result.material
    nodes = mat.node_tree.nodes
    shader = next(n for n in nodes if n.type=="BSDF_PRINCIPLED")
    info = nodes.new("ShaderNodeObjectInfo")
    tex = nodes.new("ShaderNodeTexImage")
    tex.image = bpy.data.images.load(str(worker.ASSETS/"StationWorkerAtlas.png"))
    tex.interpolation = "Closest"
    mix = nodes.new("ShaderNodeMixRGB")
    mix.blend_type = "MULTIPLY"
    mix.inputs[0].default_value = 1
    for source, dest in ((info.outputs["Color"],mix.inputs[1]), (tex.outputs["Color"],mix.inputs[2]),
                         (mix.outputs[0],shader.inputs["Base Color"])):
        mat.node_tree.links.new(source,dest)
    scene = bpy.context.scene
    scene.render.engine = "CYCLES"
    scene.cycles.samples = 5
    scene.cycles.use_denoising = True
    scene.world = bpy.data.worlds.new("Studio")
    scene.world.color = (.14,.16,.16)
    for loc, power in (((-3,-4,5),420), ((3,-1,3),170), ((0,3,3),350)):
        light = bpy.data.lights.new("Softbox","AREA")
        light.energy = power
        light.size = 3
        ob = bpy.data.objects.new("Softbox",light)
        scene.collection.objects.link(ob)
        ob.location = loc
        ob.rotation_euler = (Vector((0,0,1.4))-ob.location).to_track_quat("-Z","Y").to_euler()
    camera = bpy.data.cameras.new("Check")
    cam = bpy.data.objects.new("Check",camera)
    scene.collection.objects.link(cam)
    camera.type = "ORTHO"
    scene.camera = cam
    scene.render.resolution_x = scene.render.resolution_y = 520
    return scene, cam


def capture(scene, cam, builder, name, loc, h, size, pose=None):
    base.reset_pose(builder.result.rig)
    base.apply_pose(builder.result.rig,pose or {})
    bpy.context.view_layer.update()
    cam.location = loc
    cam.rotation_euler = (Vector((0,-.025,h))-cam.location).to_track_quat("-Z","Y").to_euler()
    cam.data.ortho_scale = size
    scene.render.filepath = str(ROOT/"Captures"/(name+".png"))
    bpy.ops.render.render(write_still=True)


