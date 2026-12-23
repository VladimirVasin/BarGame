"""Deterministic, vertex-painted poppy meadow in Unity metres. Run through Blender."""
import hashlib
import json
import math
import random
import sys
from itertools import pairwise
from pathlib import Path

import bpy
from mathutils import Matrix, Vector

OUT = Path(__file__).resolve().parents[1] / "Assets/Resources/Player/BlackoutPoppies3D.fbx"
rng = random.Random(7311)
bpy.ops.wm.read_factory_settings(use_empty=True)
verts, faces, colors = [], [], []


def face(points, color):
    index = len(verts)
    verts.extend((p.x, p.z, p.y) for p in points)
    faces.append(tuple(reversed(range(index, len(verts)))))
    colors.extend([color] * len(points))


def emit(name):
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(verts, [], faces)
    mesh.update()
    paint = mesh.color_attributes.new(name="Color", type="BYTE_COLOR", domain="POINT")
    for datum, color in zip(paint.data, colors):
        datum.color = (*color, 1)
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    verts.clear()
    faces.clear()
    colors.clear()


def axis(angle):
    return Vector((math.cos(angle), 0, math.sin(angle)))


up = Vector((0, 1, 0))


def rod(a, b, radius, color, sides=4):
    for i in range(sides):
        p = axis(math.tau*i/sides)*radius
        q = axis(math.tau*(i+1)/sides)*radius
        face((a+p, a+q, b+q*.7, b+p*.7), color)


def petal(center, angle, size, tilt, red):
    radial = axis(angle)
    tangent = axis(angle + math.pi/2)
    rows = []
    for length, width, lift in ((.03,.18,0),(.43,.52,.13),(.77,.71,.27),(1,.68,.39)):
        row = []
        for j in (-1,-.5,0,.5,1):
            pt = center + size * (radial*(length-.27*j*j) + tangent*j*width +
                up*(lift + tilt*length + .12*j*j + rng.uniform(-.085,.085)))
            row.append(pt)
        rows.append(row)
    for i in range(3):
        for j in range(4):
            face((rows[i][j],rows[i+1][j],rows[i+1][j+1],rows[i][j+1]),
                 (red*(.36,.78,1)[i]*rng.uniform(.80,1), .002+i*.002, .008+i*.003))


def bloom(top, angle, spread):
    for i in range(5):
        petal(top, angle+i*math.tau/5, spread, .25+.39*math.sin(angle+i), rng.uniform(.47,.91))
    rod(top,top+up*.015,.014,(.027,.015,.012),7)


def grow(x, z, height, flower):
    p = Vector((x, 0, z))
    angle = rng.random()*math.tau
    bend = axis(angle)*height*rng.uniform(.08,.25)
    knee = p + up*height*.52 + bend*.27
    top = p + up*height + bend
    green = (.045, rng.uniform(.072,.17), .031)
    rod(p, knee, .0065, green)
    rod(knee, top, .0048, green)
    for i in range(3):
        base = p.lerp(top,.17+i*.17)
        along = axis(angle+i*2.4)
        mid = base+along*.057+up*.032
        edge = axis(angle+i*2.4+math.pi/2)*.021
        tip = base+along*.115+up*.067
        face((base, mid+edge, tip, mid-edge), green)
    if flower:
        bloom(top, angle, rng.uniform(.043,.074))
    else:
        rod(top,top+up*.021,.012,(.065,.108,.051),6)


def bouquet():
    # The tie is the pivot. On the boards +Z points along the apron, +X at the camera.
    rng.seed(7311)
    stems = ((-.155,.27,.075),(-.048,.359,.08),(.068,.36,.05),(.165,.282,.048),
             (-.115,.19,.116),(.015,.268,.136),(.103,.171,.067))
    for j, (x,z,h) in enumerate(stems):
        green = (.057, rng.uniform(.16,.29), .031)
        tie = Vector((x*.083, 0, .009*math.sin(j*2.4)))
        head = Vector((x,z,-h))
        start = len(verts)
        rod(Vector((-x*.5, -.252+.017*(j%4), .022)),tie,.007,green,6)
        rod(tie,head,.006,green,6)
        for k in range(2):
            leaf = tie.lerp(head, .23+.29*k)
            along = axis(j*2.4+k*math.pi)
            mid = leaf+along*.057+up*.032
            edge = axis(j*2.4+k*math.pi+math.pi/2)*.021
            face((leaf,mid+edge,leaf+along*.115+up*.067,mid-edge),green)
        for i in range(start,len(verts)):
            a,b,c = verts[i]
            verts[i] = (a,c,max(-.028,-b))
        start = len(verts)
        bloom(Vector(), j*2.4, rng.uniform(.061,.074))
        turn = Matrix.Rotation(.21+.27*math.cos(j*2.4),3,'X') @ Matrix.Rotation(-.79-x,3,'Z')
        for i in range(start,len(verts)):
            a,b,c = verts[i]
            u,v,w = turn @ Vector((a,c,b))
            verts[i] = (x+u,z+w,h+v)
    # A short pale cloth binding sits against the floor under the stems.
    start = len(verts)
    rod(-up*.025,up*.024,.031,(.66,.49,.26),12)
    for i in range(start,len(verts)):
        a,b,c = verts[i]
        verts[i] = (a,c,-b)
    return {
        "bounds_min": [round(min(p[k] for p in verts),5) for k in (0,2,1)],
        "bounds_max": [round(max(p[k] for p in verts),5) for k in (0,2,1)],
        "triangles": sum(len(f)-2 for f in faces),
        "geometry_signature": hashlib.sha256(json.dumps([verts,faces,colors]).encode()).hexdigest(),
    }


if "--bouquet" in sys.argv:
    OUT = OUT.parents[1] / "City/Theater/PoppyBouquet.fbx"
    first = bouquet()
    verts.clear()
    faces.clear()
    colors.clear()
    second = bouquet()
    assert second == first and first["triangles"] < 2400
    assert first["bounds_min"][1] == -.031 and first["bounds_min"][0] > -.27
    assert first["bounds_min"][2] < -.24 and first["bounds_max"][2] > .39
    OUT.with_suffix(".json").write_text(json.dumps(first,indent=2)+"\n")
    emit("PoppyBouquet")
else:
    for i in range(1100):
        theta = rng.random()*math.tau
        r = 4.35*math.sqrt(rng.random())
        x, z = math.cos(theta)*r, math.sin(theta)*r*.87
        # A body-sized hollow. Stems bend away from the jacket instead of clipping it.
        body = (x/.41)**2 + ((z-.12)/1.05)**2
        if body < 1: continue
        height = rng.uniform(.20,.48)*min(1, .30+.50*(body-1))
        grow(x,z,height,rng.random()<.76)
    # Broken matt leaf litter and short grass carry the body and disappear into the dark.
    for i in range(2100):
        theta = rng.random()*math.tau
        r = 4.45*math.sqrt(rng.random())
        p = Vector((r*math.cos(theta),.001,r*.87*math.sin(theta)))
        a = axis(rng.random()*math.tau)
        b = Vector((-a.z,0,a.x))
        size = rng.uniform(.035,.10)
        face((p-a*size,p+b*size*.20,p+a*size,p-b*size*.17),(.029,.025,.013))
        for j in range(2):
            face((p-a*.009,p+a*.009,p+b*.035+up*rng.uniform(.035,.12)),(.047,.083,.028))
    emit("PoppyMeadow")

    # A single closed patch under every stem, with low hummocks outside the
    # impression of the body. Adjacent triangles share identical rim positions.
    rings = []
    sectors = 96
    for band in range(1, 25):
        row = []
        for i in range(sectors):
            angle = math.tau*i/sectors
            radius = band/24 * (4.78 + .09*math.sin(5*angle) + .07*math.cos(9*angle))
            x,z = radius*math.cos(angle), radius*math.sin(angle)*.88
            hollow = min(1, (x/.50)**2 + ((z-.04)/1.15)**2)
            y = -.013 + hollow*(.009*math.sin(5*x+z)*math.cos(3*z) + rng.uniform(-.009,.004))
            row.append(Vector((x,y,z)))
        rings.append(row)
    for i in range(sectors):
        nxt = (i+1)%sectors
        face((Vector((0,-.013,0)),rings[0][i],rings[0][nxt]),(.80,.80,.80))
        for a,b in pairwise(rings):
            face((a[i],b[i],b[nxt],a[nxt]),(.80,.80,.80))
    emit("FieldSoil")

    petal(Vector((0,0,0)),0,1,.12,.66)
    emit("LastPetal")

    # The stem pivots between the curled index and middle fingers.
    green = (.058, .152, .034)
    joint = up * .075
    top = up * .151 + axis(.7) * .012
    rod(-up*.083, joint, .0045, green, 7)
    rod(joint, top, .0032, green, 7)
    for i in range(2):
        angle = .3 + i*2.7
        base = up * (.041 + .026*i)
        mid = base + axis(angle)*.026 + up*.022
        edge = axis(angle+math.pi/2)*.011
        tip = base + axis(angle)*.060 + up*.047
        face((base, mid+edge, tip, mid-edge), green)
    for i in range(5):
        petal(top, i*math.tau/5, .063, .20+.24*math.sin(i), rng.uniform(.65,.91))
    seed = (.027,.015,.012)
    rod(top, top+up*.015, .014, seed, 9)
    for i in range(9):
        cap = top + up*.015
        face((cap+up*.003,cap+axis(i*math.tau/9)*.0098,cap+axis((i+1)*math.tau/9)*.0098),seed)
    emit("WakePoppy")
bpy.ops.export_scene.fbx(filepath=str(OUT), object_types={"MESH"}, axis_forward="-Z", axis_up="Y",
    apply_scale_options="FBX_SCALE_ALL", bake_anim=False, add_leaf_bones=False, mesh_smooth_type="FACE")
