#!/usr/bin/env python3
"""Fixed-metre street loads. Each immutable mesh carries exactly one surface finish."""
import hashlib
import json
import math
from collections import defaultdict
from pathlib import Path
import sys

import bpy
from mathutils import Vector

sys.dont_write_bytecode = True
ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / 'tools'))
from bar_parts import signed_volume, to_source, u_box, u_tapered_cylinder, u_rotated_about
from world_contact_finishes import WOOD, BARE_METAL, PAINTED_STEEL, RUBBER, response

OUT = ROOT / 'Assets/Resources/City'
SOURCE = ROOT / 'ArtSource/City'
parts = defaultdict(list)
finish = {'Rubber': (RUBBER, .13), 'Handgrip': (RUBBER, .85),
          'Steel': (PAINTED_STEEL, .12), 'SteelLight': (BARE_METAL, .25),
          'SteelDark': (PAINTED_STEEL, .30), 'Timber': (WOOD, .21)}


def box(name, centre, dimensions, radius=.009, rotation=(0, 0, 0)):
    solid = u_box(centre, dimensions, min(radius, min(dimensions)*.21))
    parts[name].append(u_rotated_about(solid, rotation, centre) if any(rotation) else solid)


def rod(name, a, b, radius=.009, sides=7):
    a, b = Vector(a), Vector(b)
    axis = (b-a).normalized()
    right = axis.orthogonal().normalized()
    tangent = axis.cross(right)
    vertices = [tuple(c+radius*(right*math.cos(i*math.tau/sides) + tangent*math.sin(i*math.tau/sides)))
                for c in (a, b) for i in range(sides)]
    faces = [tuple(reversed(range(sides))), tuple(range(sides, sides*2))]
    faces += [(i, (i+1) % sides, (i+1) % sides+sides, i+sides) for i in range(sides)]
    parts[name].append((vertices, faces))


def bend(name, points, radius=.009, sides=7):
    for a, b in zip(points, points[1:]):
        rod(name, a, b, radius, sides)


def umbrella():
    rod('Umbrella_SteelLight', (0, -.07, 0), (0, .79, 0), .009)
    bend('Umbrella_Handgrip', [(0, .09, 0), (0, -.085, 0), (0, -.118, -.022),
                              (0, -.118, -.058), (0, -.095, -.078), (0, -.074, -.078)], .016)
    rod('Umbrella_SteelDark', (0, .62, 0), (0, .68, 0), .017)
    # Pivot at the ferrule. Each rib has its own hem scallop and a stitched dark return.
    def ring(index, r, y):
        t = index * math.tau / 20
        return (r*math.cos(t), y, r*math.sin(t))
    for i in range(20):
        edge = -.193 if i % 2 else -.226
        end = -.226 if i % 2 else -.193
        rim = ring(i, .455 if i % 2 else .484, edge)
        nxt = ring(i+1, .484 if i % 2 else .455, end)
        points = [(0, 0, 0), ring(i, .325, -.078), rim, nxt, ring(i+1, .325, -.078)]
        # A thin solid with both faces visible from the pavement.
        pts = points + [(x,y-.005,z) for x,y,z in points]
        faces = [(0,4,1), (1,4,3,2), (5,6,9), (6,7,8,9)]
        faces += [(i,(i+1)%5,5+(i+1)%5,5+i) for i in range(5)]
        parts['Canopy_Fabric'].append((pts, faces))
        rod('Canopy_SteelDark', rim, nxt, .005, 5)
        if i % 2 == 0:
            bend('Canopy_SteelDark', [(0,-.008,0), ring(i,.322,-.085), rim], .006, 5)
            rod('Canopy_SteelDark', (0,-.135,0), ring(i,.251,-.068), .004, 5)
    rod('Canopy_SteelDark', (0, -.012, 0), (0, .037, 0), .015)


def bags():
    for kind, length, height, width in [('Market',.33,.30,.185), ('Case',.44,.27,.17), ('Work',.36,.218,.168)]:
        y = -.108 - height/2
        box(kind+'_Fabric', (0, y, 0), (width, height, length), .029)
        for s in (-1,1):
            for face in (-1,1):
                box(kind+'_Rubber', (face*(width/2-.002), y, s*length*.29), (.011, height*.95, .024))
            box(kind+'_Rubber', (0, y-height*.48, s*length*.29), (width-.01, .015, .024))
            box(kind+'_SteelLight', (0, -.109, s*.091), (.042,.027,.037))
        bend(kind+'_Handgrip', [(0,-.12,-.09),(0,-.018,-.09),(0,0,-.07),(0,0,.07),
                               (0,-.018,.09),(0,-.12,.09)], .016)
        if kind == 'Work':
            box('Work_Fabric', (.08,y,.02), (.038,.121,.163))
            box('Work_SteelLight', (.104,y+.017,.02), (.01,.042,.029))
        if kind == 'Case':
            for side in (-1,1):
                box('Case_SteelLight', (0,y,side*length/2), (.018,height-.035,.009))
        if kind == 'Market':
            for side in (-1,1):
                for band in range(2):
                    box('Market_Trim', (side*width/2,y-.023+band*.042,0), (.01,.018,length-.007))
    # Cardboard parcel and folded taped top.
    box('Paper_Paper', (0,.134,0), (.31,.27,.172), .02)
    box('Paper_Trim', (0,.257,0), (.30,.031,.185), .005, (3,0,0))
    box('Paper_Trim', (0,.129,.086), (.046,.25,.006))
    # Bottle carrier, one palm under each side handle.
    box('Crate_Timber', (0,.014,0), (.44,.028,.243))
    for side in (-1,1):
        for y in (.061,.135):
            box('Crate_Timber', (0,y,.11*side), (.44,.063,.022))
        box('Crate_Timber', (.207*side,.064,0), (.023,.098,.187))
        rod('Crate_Timber', (.207*side,.162,-.109), (.207*side,.162,.109), .016)
        for z in (-.096,.096):
            box('Crate_SteelDark', (.216*side,.08,z), (.022,.17,.023))
    for i in range(4):
        for z in (-.043,.043):
            x = (i-1.5)*.089
            h = .14 if (i==2 and z>0) else .179
            for y, height, diameter, scale in [(.03+h/2,h,.069,1.),(.048+h,.036,.069,.43),
                                             (.10+h,.07,.028,1.),(.137+h,.012,.034,1.)]:
                parts['Crate_Glass'].append(u_tapered_cylinder((x,y,z),(diameter,height/2,diameter),scale))
    box('Board_Timber', (0,0,0), (.125,.042,1.28))
    for z in (-.51,.51):
        rod('Board_SteelDark',(0,.019,z),(0,.024,z),.009)


def wheel(name, radius, width):
    def p(i, x=0, scale=1.):
        return (x, scale*radius*math.cos(i*math.tau/16), scale*radius*math.sin(i*math.tau/16))
    for i in range(16):
        rod(name+'_Rubber', p(i), p(i+1), width, 7)
        if i % 2 == 0:
            rod(name+'_SteelLight', (0,0,0), p(i), .005, 5)
    rod(name+'_SteelLight', (-.031,0,0),(.031,0,0),.023)


def wheels():
    wheel('CycleWheel',.266,.022)
    wheel('CartWheel',.115,.026)
    # Wheels are independent pivots. The hand meets the handle from behind.
    for side in (-1,1):
        bend('Cart_Steel',[(side*.197,.139,0),(side*.197,.90,-.195),(side*.167,.94,-.217)],.014)
        rod('Cart_Steel',(side*.197,.125,0),(side*.197,.135,.31),.015)
        rod('Cart_Steel',(side*.197,.135,.31),(side*.197,.01,.31),.015)
    rod('Cart_Handgrip',(-.178,.94,-.217),(.178,.94,-.217),.016)
    rod('Cart_SteelDark',(-.232,.141,0),(.232,.141,0),.018)
    box('Cart_Fabric',(0,.43,.11),(.361,.54,.316),.036)
    box('Cart_Trim',(0,.695,.11),(.383,.046,.347),.018)
    for x in (-.097,.097):
        box('Cart_Trim',(x,.44,.266),(.031,.49,.016))
    # A step-through roadster, saddle, rear rack, mudguards and brake levers.
    for side in (-1,1):
        bend('Cycle_Steel',[(.039*side,.288,-.45),(.039*side,.316,-.04),(0,.706,.344),(0,.80,.32)],.019)
        bend('Cycle_SteelDark',[(.039*side,.288,.45),(.039*side,.581,.375),(0,.648,.352)],.013)
        rod('Cycle_Steel',(.039*side,.288,-.45),(0,.714,-.153),.013)
        rod('Cycle_SteelLight',(.039*side,.288,-.45),(.048*side,.618,-.51),.008)
        rod('Cycle_Handgrip',(.079*side,.968,.25),(.208*side,.968,.25),.016)
    rod('Cycle_SteelLight', (0,.79,.32),(0,.968,.25),.015)
    rod('Cycle_SteelLight',(-.2,.968,.25),(.2,.968,.25),.01)
    rod('Cycle_Steel',(0,.317,-.04),(0,.778,-.157),.019)
    rod('Cycle_Steel',(0,.59,-.11),(0,.65,.36),.018)
    box('Cycle_Rubber',(0,.79,-.16),(.143,.052,.211),.025)
    box('Cycle_SteelDark',(0,.615,-.44),(.104,.023,.383))
    rod('Cycle_SteelDark',(-.115,.317,-.04),(.115,.317,-.04),.018)
    for s in (-1,1):
        rod('Cycle_SteelDark',(.109*s,.317,-.04),(.109*s,.317+.121*s,-.04),.012)
        box('Cycle_Rubber',(.121*s,.317+.121*s,-.04),(.075,.019,.063))
        for i in range(7):
            def mud(j):
                return (0,.288+.307*math.sin(.18+j*.39),s*.45+.307*math.cos(.18+j*.39))
            rod('Cycle_SteelLight', mud(i), mud(i+1), .024, 6)


def main():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    umbrella()
    bags()
    wheels()
    root = bpy.data.objects.new('WalkerLoads', None)
    bpy.context.collection.objects.link(root)
    manifest = {'unit': 'metre', 'geometry': {}, 'response': {}, 'wheel_radii': [.288,.141]}
    signature = hashlib.sha256()
    for role, solids in parts.items():
        vertices, faces = [], []
        for solid in solids:
            assert signed_volume(solid) > 0, (role,signed_volume(solid))
            points, polygons = to_source(solid)
            offset = len(vertices)
            vertices.extend(points)
            faces.extend(tuple(offset+i for i in face) for face in polygons)
        mesh = bpy.data.meshes.new(role)
        mesh.from_pydata(vertices, [], faces)
        mesh.update()
        uv = mesh.uv_layers.new(name='UVMap')
        for face in mesh.polygons:
            major = max(range(3), key=lambda i: abs(face.normal[i]))
            a,b = [i for i in range(3) if i != major]
            if role.endswith('Timber') and major != 1: a,b = b,a
            for loop in face.loop_indices:
                point = mesh.vertices[mesh.loops[loop].vertex_index].co
                uv.data[loop].uv = (point[a]/.64, point[b]/.64)
        part = bpy.data.objects.new(role, mesh)
        bpy.context.collection.objects.link(part)
        part.parent = root
        signature.update(json.dumps([role, vertices, faces], separators=(',', ':')).encode())
        manifest['geometry'][role] = {'triangles': sum(len(p)-2 for p in faces),
                                     'span': [round(max(axis)-min(axis),5) for axis in zip(*vertices)]}
    assert manifest['geometry']['Canopy_Fabric']['span'][0] == .968
    assert manifest['geometry']['Board_Timber']['span'][1] == 1.28
    for name, spec in finish.items():
        manifest['response'][name] = [round(float(v),4) for v in response(*spec)]
    manifest['mesh_sha256'] = signature.hexdigest()
    text = json.dumps(manifest, indent=2)+'\n'
    if '--validate-only' in sys.argv:
        assert (OUT/'WalkerLoads.json').read_text() == text
        return
    bpy.ops.object.select_all(action='SELECT')
    bpy.ops.export_scene.fbx(filepath=str(OUT/'WalkerLoads.fbx'), use_selection=True, object_types={'EMPTY','MESH'},
                             axis_forward='-Z', axis_up='Y', apply_scale_options='FBX_SCALE_ALL',
                             bake_space_transform=False, add_leaf_bones=False, bake_anim=False, mesh_smooth_type='FACE')
    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.wm.save_as_mainfile(filepath=str(SOURCE/'WalkerLoads.blend'), compress=True)
    (OUT/'WalkerLoads.json').write_text(text)


if __name__ == '__main__':
    main()
