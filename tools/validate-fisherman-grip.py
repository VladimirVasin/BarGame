#!/usr/bin/env python3
"""Measure the production support grip; optionally compare it to a baseline."""
from pathlib import Path
import argparse
import importlib.util
import sys

import bpy
from mathutils import Vector
from mathutils.bvhtree import BVHTree

ROOT=Path(__file__).resolve().parents[1]
parser=argparse.ArgumentParser(description=__doc__)
parser.add_argument("--bank",type=Path,default=ROOT/"ArtSource/Pedestrians/Blender/CityPedestrianLocomotion.blend")
parser.add_argument("--baseline",type=Path)
parser.add_argument("--candidate",type=Path,default=ROOT/"ArtSource/Pedestrians/Blender/LakeFisherman3D.blend")
parser.add_argument("--validate-only",action="store_true")
args=parser.parse_args(sys.argv[sys.argv.index("--")+1:] if "--" in sys.argv else [])
sys.path.insert(0,str(ROOT/"tools"))
spec=importlib.util.spec_from_file_location("fisherman_authoring",ROOT/"tools/build-city-pedestrian-3d-model.py")
api=importlib.util.module_from_spec(spec); sys.modules[spec.name]=api; spec.loader.exec_module(api)

def snapshot(path):
    bpy.ops.wm.open_mainfile(filepath=str(path))
    meshes={obj.name:(tuple(tuple(v.co) for v in obj.data.vertices),
                     tuple(tuple(p.vertices) for p in obj.data.polygons))
            for obj in bpy.data.objects if obj.type=="MESH" and obj.get("bp_export")}
    rig=next(obj for obj in bpy.data.objects if obj.type=="ARMATURE")
    bones=tuple((b.name,b.parent.name if b.parent else None,tuple(tuple(row) for row in b.matrix_local))
                for b in rig.data.bones)
    return meshes,bones

baseline=snapshot(args.baseline.resolve()) if args.baseline else None
after,after_bones=snapshot(args.candidate.resolve())
if len(after_bones)!=31: raise RuntimeError("Fisherman must retain the canonical 31-bone rig")
comparison="production model"
if baseline:
    before,before_bones=baseline
    if before_bones!=after_bones: raise RuntimeError("Canonical fisherman rig changed")
    if before.keys()!=after.keys(): raise RuntimeError("Fisherman renderer set changed")
    changed=[name for name in before if before[name]!=after[name]]
    if any(name not in {"GEO_Hand.L","CLO_SleeveCuff.L"} for name in changed):
        raise RuntimeError(f"Unrelated final fisherman geometry changed: {changed}")
    comparison=f"{len(before)-len(changed)} unchanged final meshes; changed {changed}"
rig=next(obj for obj in bpy.data.objects if obj.type=="ARMATURE")
parts={side:[bpy.data.objects[name+side] for name in
             ("CLO_Sleeve.","CLO_SleeveLower.","CLO_SleeveCuff.","GEO_Hand.")]
       for side in ("L","R")}
def bvh(obj,graph):
    evaluated=obj.evaluated_get(graph)
    return BVHTree.FromPolygons([evaluated.matrix_world@v.co for v in evaluated.data.vertices],
                               [tuple(p.vertices) for p in evaluated.data.polygons])
def mean(points):
    return sum(points,Vector())/len(points)

def posed(name,graph):
    obj=bpy.data.objects[name].evaluated_get(graph)
    return [obj.matrix_world@v.co for v in obj.data.vertices]

# The welded body must remain one connected fabric surface.
coat=bpy.data.objects["CLO_Slicker"]
adjacent=[set() for v in coat.data.vertices]
for edge in coat.data.edges:
    a,b=edge.vertices
    adjacent[a].add(b)
    adjacent[b].add(a)
seen=set()
pending=[0]
while pending:
    i=pending.pop()
    if i not in seen:
        seen.add(i)
        pending.extend(adjacent[i]-seen)
if len(seen)!=len(adjacent):
    raise RuntimeError("Disconnected slicker panels")

min_rise={s:float("inf") for s in parts}
min_clearance=float("inf")
smallest_elbow_x=float("inf")
clip=api.ACTION_BY_NAME["FishermanLean"]
with bpy.data.libraries.load(str(args.bank.resolve())) as (source,loaded):
    loaded.actions=[clip.name]
rig.animation_data_create().action=loaded.actions[0]
for frame in range(clip.frame_end+1):
    bpy.context.scene.frame_set(frame)
    bpy.context.view_layer.update(); graph=bpy.context.evaluated_depsgraph_get()
    smallest_elbow_x=min(smallest_elbow_x,rig.pose.bones["forearm.L"].head.x)
    evaluated={obj.name:bvh(obj,graph) for group in parts.values() for obj in group}
    cork=mean(posed("PREVIEW_ACC_RodGrip",graph))
    axis=(mean(posed("PREVIEW_ACC_RodTip",graph))-cork).normalized()
    handle=bvh(bpy.data.objects["PREVIEW_ACC_RodGrip"],graph)
    cane=bvh(bpy.data.objects["PREVIEW_ACC_RodButt"],graph)
    for side in parts:
        name="GEO_Hand."+side
        count,width=bpy.data.objects[name]["bp_thumb_rings"]
        thumb=posed(name,graph)[-count*width:]
        pad=mean(thumb[:width])
        tip=mean(thumb[-width:])
        rise=tip.z-pad.z
        min_rise[side]=min(min_rise[side],rise)
        if rise<.012 or (tip-pad).dot(axis)<.045:
            raise RuntimeError(f"Thumb {side} points down or hooks back at {frame}")
        for i in range(2,count):
            d=mean(thumb[i*width:(i+1)*width])-cork
            if (d-axis*d.dot(axis)).z<.009:
                raise RuntimeError(f"Thumb {side} is below the rod at {frame}")
        surface=handle if side=="R" else cane
        gap=min(surface.find_nearest(p)[3] for p in thumb[-4*width:])
        if gap>.003:
            raise RuntimeError(f"Thumb {side} is floating {gap} m at {frame}")
    reel=bvh(bpy.data.objects["PREVIEW_ACC_RodReel"],graph)
    for name,arm in evaluated.items():
        if reel.overlap(arm):
            raise RuntimeError(f"Reel intersects {name} at {frame}")
        min_clearance=min(min_clearance,min(reel.find_nearest(p)[3] for p in posed(name,graph)))
    for left in parts["L"]:
        for right in parts["R"]:
            if evaluated[left.name].overlap(evaluated[right.name]):
                raise RuntimeError(f"Arm geometry crosses at frame {frame}: {left.name}/{right.name}")
if smallest_elbow_x<=0: raise RuntimeError("The left elbow crossed the body midline")
print(f"Minimum upward thumb rise (m): {min_rise}, arm/reel clearance {min_clearance:.5f} m")
print(f"PASS: {comparison}; "
      f"all FishermanLean frames have separate arm surfaces; left elbow X >= {smallest_elbow_x:.4f} m")
