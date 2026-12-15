"""Street errands. Pivot at the floor, centre of a grip, or axle centre, in Unity metres."""
from collections import defaultdict
from pathlib import Path
import hashlib
import json
import math
import sys
import bpy
from mathutils import Vector

sys.dont_write_bytecode = True
ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / 'tools'))
from bar_parts import signed_volume, to_source, u_box, u_rotated_about

DEST = ROOT / 'Assets/Resources/City/StreetErrands'
parts = defaultdict(list)


def box(role, point, size, angle=(0, 0, 0), bevel=.012):
    shape = u_box(point, size, min(bevel, min(size)*.21))
    parts[role].append(u_rotated_about(shape, angle, point) if any(angle) else shape)


def rod(role, start, end, radius, sides=10):
    a, b = Vector(start), Vector(end)
    axis = (b-a).normalized()
    tangent = axis.cross(Vector((0, 0, 1)) if abs(axis.z) < .85 else Vector((1, 0, 0))).normalized()
    bitangent = axis.cross(tangent)
    # Recess both end caps to leave a narrow burnished rim.
    edge = min(radius*.13, (a-b).length*.16)
    rings = [(a, radius-edge), (a+axis*edge, radius), (b-axis*edge, radius), (b, radius-edge)]
    pts = [tuple(v+r*(tangent*math.cos(i*math.tau/sides)+bitangent*math.sin(i*math.tau/sides)))
           for v, r in rings for i in range(sides)]
    faces = [tuple(reversed(range(sides))), tuple(range(sides*3, sides*4))]
    for off in (0, sides, sides*2):
        faces.extend((off+i, off+(i+1) % sides, off+sides+(i+1) % sides, off+sides+i) for i in range(sides))
    parts[role].append((pts, faces))


def models():
    # The mechanic passes the key by its open end. Origin at the palm.
    box('Spanner__Steel', (0, 0, .022), (.025, .012, .207), bevel=.004)
    for s in (-1, 1):
        box('Spanner__Steel', (s*.021, 0, .126), (.014, .014, .042), (0, s*9, 0))
        box('Spanner__Steel', (s*.012, 0, .106), (.028, .014, .024))
    rod('Spanner__Steel', (0, -.007, -.073), (0, .007, -.073), .022)
    rod('Spanner__Rubber', (0, -.008, -.073), (0, .008, -.073), .011, 6)

    # The handcart bed leaves a central slat-width gap on each side. Keep
    # the finger holes open, and use the same pivot on the ground and in arms.
    for i in range(4):
        box('Produce__Wood', ((i-1.5)*.112, .011, 0), (.106, .022, .313))
    for s in (-1, 1):
        for e in (-1, 1):
            box('Produce__Wood', (s*.20, .116, e*.139), (.035, .21, .036))
        for y in (.057, .139, .204):
            box('Produce__Dry', (0, y, s*.163), (.46, .052, .016))
        box('Produce__Dry', (s*.225, .058, 0), (.017, .080, .316))
        box('Produce__Wood', (s*.225, .202, 0), (.017, .048, .316))
        for z in (-.13, .13):
            box('Produce__Wood', (s*.226, .14, z), (.018, .094, .052))
    for i in range(4):
        for j in range(3):
            box('Produce__Paper' if (i+j)%3 else 'Produce__Dry',
                ((i-1.5)*.094, .144+((i*j)%3)*.015, (j-1)*.084),
                (.086, .095, .073), (-6*i, 8*j, 13*(i-j)), .025)

    # Low shoes stand by their soles. Crossed waxed laces and a recessed
    # lining distinguish the toes from the heel even in silhouette.
    for side in (-1, 1):
        x = side * .062
        box('RepairPair__Rubber', (x, .011, 0), (.106, .022, .262), bevel=.012)
        box('RepairPair__Leather', (x, .043, .033), (.103, .051, .188), (6, 0, 0), .017)
        box('RepairPair__Leather', (x, .059, -.087), (.097, .086, .081), bevel=.019)
        box('RepairPair__Leather', (x, .078, -.018), (.101, .059, .084), (18, 0, 0), .017)
        box('RepairPair__Rubber', (x, .101, -.084), (.071, .011, .063), bevel=.01)
        for i in range(3):
            z = -.03+i*.019
            for s in (-1, 1):
                rod('RepairPair__Canvas', (x-.031*s, .115-.006*i, z),
                    (x+.031*s, .109-.006*i, z+.015), .0026, 5)
    for sign in (-1, 1):
        # Single sagging cushion, scuffed wood frame, rolled arms.
        x = sign*.32
        for z in (-.28, .28):
            box('Chair__Wood', (x, .092, z), (.066, .184, .066))
        box('Chair__Cloth', (x, .45, 0), (.13, .41, .68), bevel=.032)
        rod('Chair__Piping', (x, .655, -.34), (x, .655, .34), .061)
        box('Chair__Wood', (x, .198, 0), (.083, .082, .71))
    box('Chair__Cloth', (0, .266, 0), (.68, .16, .7), bevel=.036)
    box('Chair__Piping', (0, .398, .044), (.535, .125, .58), (-3, 0, 0), .042)
    box('Chair__Cloth', (0, .626, -.293), (.65, .67, .16), (-8, 0, 0), .055)
    for x in (-.145, 0, .145):
        rod('Chair__Piping', (x, .727, -.266), (x, .727, -.206), .016)
    for x in (-.258, .258):
        for z in (-.52, .52):
            box('Table__Wood', (x, .348, z), (.063, .696, .063))
        box('Table__Paint', (x, .631, 0), (.034, .123, 1.15))
    for index in range(4):
        box('Table__Wood', (-.2355+index*.157, .718, 0), (.155, .044, 1.22))
    rod('Rug__Brick', (0, 0, -1.08), (0, 0, 1.08), .126, 16)
    for z in (-1, -.945, .945, 1):
        rod('Rug__Piping', (0, 0, z-.012), (0, 0, z+.012), .128, 16)
    for sign in (-1, 1):
        rod('Rug__Canvas', (0, 0, sign*.607), (0, 0, sign*.644), .133, 16)
        rod('Rug__Cloth', (0, 0, sign*1.078), (0, 0, sign*1.081), .078, 12)
        rod('Rug__Piping', (0, 0, sign*1.08), (0, 0, sign*1.082), .035)
    box('Rug__Brick', (.097, -.077, 0), (.07, .015, 2.16), (0, 0, 34))
    for sign in (-1, 1):
        box('Sack__Paper', (sign*.145, .139, 0), (.014, .27, .18), (0, 0, -sign*4))
        box('Sack__Paper', (0, .145, sign*.095), (.305, .29, .014))
        for x in (-.064, .064):
            rod('Sack__Canvas', (x, .26, sign*.094), (x, .4, sign*.038), .008)
        rod('Sack__Canvas', (-.064, .4, sign*.038), (.064, .4, sign*.038), .008)
    box('Sack__Paper', (0, .008, 0), (.294, .016, .2))
    box('Sack__Paint', (.048, .182, 0), (.126, .358, .109), (0, 0, -5))
    rod('Tin__Steel', (0, -.06, 0), (0, .06, 0), .047, 12)
    rod('Tin__Brick', (0, -.046, 0), (0, .046, 0), .049, 12)
    rod('Coin__Brass', (0, -.002, 0), (0, .002, 0), .017)
    box('Rag__Canvas', (0, -.014, 0), (.18, .03, .125), (5, 0, 11))
    box('Rag__Cloth', (.066, -.061, 0), (.034, .114, .126), (3, 0, -18))
    rod('Pan__Steel', (0, -.045, 0), (0, .024, 0), .14, 16)
    rod('Pan__Rubber', (.10, 0, 0), (.312, 0, 0), .022)
    rod('Pan__Paint', (0, .02, 0), (0, .028, 0), .131, 16)
    for sign in (-1, 1):
        rod('Wheel__Steel', (sign*.07, 0, 0), (sign*.085, 0, 0), .116, 16)
        rod('Wheel__Paint', (sign*.083, 0, 0), (sign*.093, 0, 0), .083)
        rod('Wheel__Steel', (sign*.088, 0, 0), (sign*.103, 0, 0), .032)
        for k in range(5):
            y, z = .063*math.sin(k*math.tau/5), .063*math.cos(k*math.tau/5)
            rod('Wheel__Steel', (sign*.09, y, z), (sign*.10, y, z), .009, 6)
    rod('Wheel__Rubber', (-.078, 0, 0), (.078, 0, 0), .18, 16)
    for sign in (-1, 1):
        for z in (-.302, .302):
            box('Cart__Steel', (sign*.265, .216, z), (.032, .128, .038))
        rod('Cart__Paint', (sign*.25, .294, -.376), (sign*.25, .96, -.50), .022)
        box('Cart__Steel', (sign*.246, .335, 0), (.024, .084, .77))
    rod('Cart__Rubber', (-.281, .96, -.5), (.281, .96, -.5), .025)
    for x in (-.165, 0, .165):
        box('Cart__Wood', (x, .272, 0), (.157, .048, .787))
    rod('Lead__Brick', (0, 0, 0), (0, 0, 1), .006, 6)
    for x in (-.32, .32):
        for k in range(5):
            box('Tracks__Mud', (x, 0, k*.177), (.054, .001, .137), (0, k-2, 0))
    for index in (-1, 0, 1):
        box('Seat__Dry', (index*.007, 0, index*.077), (.36-.05*abs(index), .001, .065))


def build():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    root = bpy.data.objects.new('StreetErrands', None)
    bpy.context.collection.objects.link(root)
    models()
    manifest = {}
    for name, solids in sorted(parts.items()):
        points, faces = [], []
        for solid in solids:
            assert signed_volume(solid) > 0, name
            vertices, polygons = to_source(solid)
            faces.extend(tuple(i+len(points) for i in face) for face in polygons)
            points.extend(vertices)
        mesh = bpy.data.meshes.new(name)
        mesh.from_pydata(points, [], faces)
        mesh.update()
        uv = mesh.uv_layers.new(name='UVMap')
        for face in mesh.polygons:
            major = max(range(3), key=lambda i: abs(face.normal[i]))
            a, b = [i for i in range(3) if i != major]
            for loop in face.loop_indices:
                v = mesh.vertices[mesh.loops[loop].vertex_index].co
                uv.data[loop].uv = (v[a]/1.8, v[b]/1.8)
        obj = bpy.data.objects.new(name, mesh)
        bpy.context.collection.objects.link(obj)
        obj.parent = root
        bounds = [[round(f(v[i] for v in points), 6) for i in (0, 2, 1)] for f in (min, max)]
        manifest[name] = dict(bounds=bounds, triangles=sum(len(f)-2 for f in faces),
                             mesh=hashlib.sha256(json.dumps([points, faces]).encode()).hexdigest())
    data = json.dumps(dict(unit='metre', parts=manifest), indent=2)+'\n'
    if '--validate-only' in sys.argv:
        assert (DEST/'StreetErrands.json').read_text() == data
        return
    DEST.mkdir(parents=True, exist_ok=True)
    bpy.ops.object.select_all(action='SELECT')
    bpy.ops.export_scene.fbx(filepath=str(DEST/'StreetErrands.fbx'), use_selection=True,
                             object_types={'EMPTY', 'MESH'}, axis_forward='-Z', axis_up='Y',
                             apply_scale_options='FBX_SCALE_ALL', bake_space_transform=False,
                             add_leaf_bones=False, bake_anim=False, mesh_smooth_type='FACE')
    (DEST/'StreetErrands.json').write_text(data)


if __name__ == '__main__':
    build()
