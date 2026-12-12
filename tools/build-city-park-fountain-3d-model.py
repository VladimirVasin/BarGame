#!/usr/bin/env python3
"""Municipal fountain. Blender Z up, Y toward the avenue. One casting and one moving water mesh."""
import argparse
import hashlib
import json
import math
from pathlib import Path
import sys

import bpy
from mathutils import Vector

ROOT = Path(__file__).resolve().parents[1]
NAME = 'ParkFountain'
TAU = math.tau
WATER, MOUTH, LANDING = .58, .91, 1.94
# Finish indices in the second UV set. Stone, coping, wet masonry, bronze, rubbed brass, glass.
BLOCK, CAP, DARK, BRONZE, BRASS, LENS = range(6)


class Batch:
    def __init__(self, name):
        self.name = name
        self.vertices, self.faces, self.data = [], [], []

    def add(self, verts, faces, finish, level=1., uv=None, smooth=False):
        # Every turned section, individual voussoir and jet is closed.
        volume = 0.
        offset = len(self.vertices)
        self.vertices.extend(verts)
        for face in faces:
            a, b, c = (verts[i] for i in face[:3])
            normal = (b - a).cross(c - a)
            assert normal.length_squared > 1e-16
            for k in range(1, len(face)-1):
                volume += a.dot(verts[face[k]].cross(verts[face[k+1]])) / 6
            axes = [k for k in range(3) if k != max(range(3), key=lambda i: abs(normal[i]))]
            self.faces.append(tuple(i + offset for i in face))
            self.data.append((smooth, (finish, level),
                              [uv[i] if uv else tuple(verts[i][k]/1.5 for k in axes) for i in face]))
        assert volume > 1e-10, (self.name, finish, volume)

    def emit(self, root):
        mesh = bpy.data.meshes.new(self.name)
        mesh.from_pydata(self.vertices, [], self.faces)
        assert not mesh.validate()
        chart = mesh.uv_layers.new(name='Grain')
        tag = mesh.uv_layers.new(name='Finish')
        for poly, (smooth, pair, uvs) in zip(mesh.polygons, self.data):
            poly.use_smooth = smooth
            for index, uv in zip(poly.loop_indices, uvs):
                chart.data[index].uv = uv
                tag.data[index].uv = pair
        obj = bpy.data.objects.new(self.name, mesh)
        bpy.context.collection.objects.link(obj)
        obj.parent = root
        bounds = [[round(fn(v[k] for v in self.vertices), 5) for k in (0, 2, 1)] for fn in (min, max)]
        geometry = [[tuple(round(c, 6) for c in v) for v in self.vertices], self.faces, self.data]
        return dict(name=self.name, bounds=bounds, triangles=sum(len(f)-2 for f in self.faces),
                    sha256=hashlib.sha256(json.dumps(geometry).encode()).hexdigest())


def radial(a):
    return Vector((math.cos(a), math.sin(a), 0))


def lathe(batch, profile, finish, sides=32, centre=(0, 0, 0), axis=(0, 0, 1), level=1.,
          hollow=False, arc=None, flutes=0):
    """Pairs of radius and height follow the outer wall up, then return along the inner wall."""
    rot = Vector((0, 0, 1)).rotation_difference(Vector(axis).normalized())
    count = sides + int(arc is not None)
    verts, faces = [], []
    for r, z in profile:
        for i in range(count):
            a = (arc[0] + arc[1] * i/sides) if arc else TAU*i/sides
            size = r * (1 + (.036 * math.cos(flutes*a) if flutes else 0))
            verts.append(Vector(centre) + rot @ (size * radial(a) + Vector((0, 0, z))))
    for row in range(len(profile) - int(not hollow)):
        lower, upper = row*count, ((row+1) % len(profile))*count
        for i in range(sides):
            j = (i+1) % count
            faces.append((lower+i, lower+j, upper+j, upper+i))
    if not hollow:
        faces += [tuple(reversed(range(count))), tuple(range(len(verts)-count, len(verts)))]
    if arc:
        faces += [tuple(range(0, len(verts), count)), tuple(reversed(range(count-1, len(verts), count)))]
    batch.add(verts, faces, finish, level)


def figure(body):
    # Anonymous draped civic figure, weight over the back foot. The arms gather
    # a diagonal fold. No text, insignia or water issuing from the hands.
    def sculpt(rows, level=1., pleats=0, sides=12):
        verts, faces = [], []
        for z, x, y, rx, ry in rows:
            for i in range(sides):
                a = TAU*i/sides
                f = 1 + (.075 * math.cos(pleats*a + 1.7*z) if pleats else 0)
                verts.append(Vector((x+rx*f*math.cos(a), y+ry*f*math.sin(a), z)))
        for k in range(len(rows)-1):
            for i in range(sides):
                a, b = sides*k+i, sides*k+(i+1)%sides
                faces.append((a, b, b+sides, a+sides))
        faces += [tuple(reversed(range(sides))), tuple(range(len(verts)-sides, len(verts)))]
        body.add(verts, faces, BRONZE, level)

    def limb(p, q, r, end, level=1.):
        d = Vector(q)-Vector(p)
        lathe(body, [(.68*r, -.028), (r, .018), (end, d.length-.018), (.65*end, d.length+.025)],
              BRONZE, 10, p, d, level)

    for x, y in ((-.125, .14), (.13, -.02)):
        sculpt([(2.045, x, y, .105, .185), (2.10, x, y, .108, .177), (2.185, x, y-.06, .078, .09)], .82)
    sculpt([(2.13, .02, -.02, .32, .225), (2.17, .02, -.02, .34, .25),
            (2.47, -.025, .025, .29, .21), (2.82, .03, 0, .255, .197),
            (3.05, .035, -.02, .218, .145), (3.16, .018, -.02, .195, .14),
            (3.38, 0, .01, .28, .192), (3.53, 0, -.012, .295, .157),
            (3.61, 0, -.024, .125, .098)], 1.02, 8, 24)
    sculpt([(3.076, .034, -.02, .229, .16), (3.145, .018, -.02, .22, .153)], .72)
    limb((0,-.025,3.53), (-.035,.029,3.77), .106,.081)
    sculpt([(3.688,-.042,.085,.068,.076),(3.752,-.04,.057,.119,.13),
            (3.865,-.036,.046,.145,.149),(3.99,-.03,.014,.144,.136),
            (4.069,-.025,.004,.087,.086)],1.21)
    sculpt([(3.79,-.04,.172,.023,.018),(3.815,-.04,.189,.032,.043),
            (3.896,-.04,.173,.023,.018)],1.22,0,7)
    sculpt([(3.824,-.02,-.056,.14,.103),(3.94,-.03,-.002,.161,.163),
            (4.04,-.03,-.014,.149,.139),(4.12,-.02,-.032,.074,.087)],.71,6,16)
    sculpt([(3.86,0,-.161,.052,.04),(3.947,0,-.178,.098,.084),(4.034,0,-.164,.06,.053)],.76)
    for shoulder, elbow, hand in [((-.255,0,3.49),(-.394,.042,3.19),(-.14,.18,3.115)),
                                   ((.249,0,3.49),(.361,.082,3.19),(.078,.205,3.43))]:
        limb(shoulder, elbow, .123,.083)
        limb(elbow, hand,.086,.055,1.09)
        limb(hand, Vector(hand)+Vector((-.04,.002,.084)),.059,.042,1.18)
    for i in range(3):
        limb((-.22,.068,3.56-i*.036), (.236,.145,3.355-i*.039), .053,.038,1.13-.12*i)


def build_stone(body):
    lathe(body, [(3.07,0),(3.19,.045),(3.20,.16),(3.15,.207),(3.08,.28)], DARK,48)
    lathe(body, [(3.10,.21),(3.108,.57),(3.14,.66),(3.12,.73),(2.72,.73),
                 (2.72,.56),(2.72,.227)], BLOCK,48,hollow=True)
    lathe(body, [(3.115,.28),(3.124,.308),(3.116,.33),(3.09,.33),(3.09,.28)], DARK,48,hollow=True)
    # Jointed capstones, with a narrow shadow line under the overhang.
    for i in range(24):
        lathe(body, [(3.14,.69),(3.197,.713),(3.197,.789),(3.166,.82),
                     (2.721,.82),(2.69,.791),(2.69,.712),(2.73,.69)], CAP, 2,
              hollow=True, level=.97+.058*math.sin(i*115.), arc=((i-.5)*TAU/24+.0015, TAU/24-.003))
    lathe(body, [(.803,.271),(.79,.535),(.745,.578),(.724,.692),(.658,.74),
                 (.605,.758),(.55,.88)], DARK)
    lathe(body, [(.57,.863),(.56,.937),(.493,1.012),(.456,1.34),(.49,1.417)], BLOCK,48,flutes=12)
    lathe(body, [(.50,1.357),(.54,1.397),(.586,1.427),(.63,1.51),(.769,1.54),
                 (.77,1.69),(.85,1.754),(.877,1.79),(.878,1.838),(.825,1.87)], CAP)
    for z,r in ((.844,.59),(1.397,.558),(1.53,.762),(1.748,.855),(1.856,.865)):
        lathe(body, [(r-.03,z-.017),(r,z-.009),(r,z+.01),(r-.022,z+.019)], BRASS, 24)
    lathe(body, [(.51,1.855),(.498,1.918),(.435,1.956),(.414,2.031),(.386,2.05)], DARK,16)
    for i in range(4):
        n = radial(i*TAU/4)
        # Flared collars, dark mouth and a bright rubbed edge.
        source = Vector((0,0,1.634))
        lathe(body,[(.14,.737),(.125,.792),(.084,.813),(.073,.896),(.077,.92),
                    (.056,.925),(.053,.895),(.052,.737)], BRONZE,12,source,n,hollow=True)
        lathe(body,[(.08,.882),(.086,.896),(.08,.916),(.054,.916),(.054,.882)],
              BRASS,12,source,n,hollow=True)
        socket = n*2.72+Vector((0,0,.677))
        lathe(body,[(.119,-.075),(.122,.025),(.104,.063),(.085,.065),(.085,-.075)],
              BRONZE,12,socket,-n,hollow=True)
        lathe(body,[(.092,.045),(.086,.066),(.079,.077),(.04,.085)], LENS,12,socket,-n)
        for j in range(4):
            a = TAU*(j+.5)/4
            bolt = socket + n.cross(Vector((0,0,1)))*(.097*math.cos(a)) + Vector((0,0,.097*math.sin(a)))
            lathe(body,[(.009,.048),(.009,.067),(.006,.072)], BRASS,6,bolt,-n)
    figure(body)


def build_jets(water):
    # Ballistic centreline parameterised by time. The falling jet narrows as it accelerates.
    for i in range(4):
        direction = radial(i*TAU/4)
        cross = radial((i+1)*TAU/4)
        verts, faces, uv = [], [], []
        steps, sides = 20, 10
        for k in range(steps+2):
            t = k/steps
            centre = direction*(MOUTH+(LANDING-MOUTH)*t)+Vector((0,0,1.634+.556*t-1.61*t*t))
            velocity = direction*(LANDING-MOUTH)+Vector((0,0,.556-3.22*t))
            other = velocity.normalized().cross(cross)
            width = .047*math.sqrt((LANDING-MOUTH)/velocity.length)
            for j in range(sides):
                a = j*TAU/sides
                v = centre + (cross*math.cos(a)+other*math.sin(a))*width*(1+.065*math.sin(k*1.7+j*2.3+i))
                verts.append(v)
                uv.append((math.cos(a), t))
                if k:
                    p, q = (k-1)*sides+j, (k-1)*sides+(j+1)%sides
                    faces.append((p,q,q+sides,p+sides))
            if k in (0,steps):
                assert (sum(verts[-sides:], Vector())/sides-centre).length < .003
        faces += [tuple(reversed(range(sides))),tuple(range(len(verts)-sides,len(verts)))]
        water.add(verts,faces,0,i*.217,uv,True)
        # Small droplets start under the surface, rise and re-enter in the vertex shader.
        for j in range(12):
            size = .009+.007*math.cos(j*13.53)**2
            centre = direction*LANDING+radial(j*2.399+i)*(.044+.026*math.sin(j*18.34))+Vector((0,0,WATER-.025))
            drop = [centre + radial(n*TAU/4)*size for n in range(4)]
            drop.extend((centre+Vector((0,0,.025)), centre-Vector((0,0,.019))))
            water.add(drop, [(n,(n+1)%4,4) for n in range(4)] + [((n+1)%4,n,5) for n in range(4)],
                      1+i*.25,(j*.618+i*.47)%1)


def build():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    root = bpy.data.objects.new(NAME, None)
    bpy.context.collection.objects.link(root)
    stone, water = Batch('Masonry'), Batch('Jets')
    build_stone(stone)
    build_jets(water)
    parts = [stone.emit(root), water.emit(root)]
    assert parts[0]['bounds'][1][1] == 4.12
    assert parts[1]['bounds'][0][1] < WATER < parts[1]['bounds'][1][1]
    assert sum(p['triangles'] for p in parts) < 12500, parts
    return dict(model=NAME, generator=Path(__file__).name, parts=parts, metres=dict(
        floor=.28, water=WATER, rim=.82, inner_radius=2.72, outer_radius=3.2,
        nozzle_radius=MOUTH, nozzle_height=1.634, landing_radius=LANDING,
        lamp_radius=2.635, lamp_height=.677))


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument('--model-dir', type=Path, default=ROOT/'Assets/Resources/City')
    parser.add_argument('--validate-only', action='store_true')
    args = parser.parse_args(sys.argv[sys.argv.index('--')+1:] if '--' in sys.argv else [])
    report = build()
    assert report == build(), 'Fountain geometry is not deterministic'
    manifest = args.model_dir/(NAME+'.json')
    if args.validate_only:
        assert json.loads(manifest.read_text()) == report
    else:
        args.model_dir.mkdir(parents=True, exist_ok=True)
        bpy.ops.export_scene.fbx(filepath=str(args.model_dir/(NAME+'.fbx')), object_types={'EMPTY','MESH'},
                                 axis_forward='-Z', axis_up='Y', apply_scale_options='FBX_SCALE_ALL',
                                 bake_space_transform=False, bake_anim=False, mesh_smooth_type='FACE')
        manifest.write_text(json.dumps(report, indent=2)+'\n')
    print('FOUNTAIN OK', report)


if __name__ == '__main__':
    main()
