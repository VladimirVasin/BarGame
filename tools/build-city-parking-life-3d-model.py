#!/usr/bin/env python3
"""Two unbranded utility cars on one platform. Local Z is forward; all measures in metres."""
from pathlib import Path
from math import cos, sin, tau
import argparse
import hashlib
import json
import sys

import bpy

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parent))
from bar_parts import signed_volume, to_source, u_box, u_cylinder, u_rotated_about

ROOT = Path(__file__).resolve().parents[1]


def geometry(van):
    # Mesh groups are split exactly at a joint or a change of finish.
    roof = 2.10 if van else 1.73
    pivots = dict(Body=(0., 0., 0.), Door=(-.845, .42, .976), Hatch=(0., roof-.047, -1.966),
                  Crate=(0., .815, -1.715), Stand=(0., 0., 0.), RainShadow=(0., 0., 0.))
    parts = {}

    def add(group, finish, solid):
        assert signed_volume(solid) > 0 and signed_volume(to_source(solid)) > 0
        parts.setdefault(group + '_' + finish, []).append(solid)

    def box(material, x, y, z, w, h, d, bevel=.009, pitch=0, group='Body'):
        solid = u_box((x, y, z), (w, h, d), min(bevel, min(w, h, d)*.32))
        if pitch:
            solid = u_rotated_about(solid, (pitch, 0, 0), (x, y, z))
        add(group, material, solid)

    def disc(group, material, centre, diameter, depth, sides, orientation):
        solid = u_cylinder(centre, (diameter, depth/2, diameter), sides)
        add(group, material, u_rotated_about(solid, orientation, centre))

    # Knuckles have separate pivots; the front pair also steer.
    for sign in (-1, 1):
        for z in (-1.26, 1.26):
            group = ('Front' if z > 0 else 'Rear') + ('Left' if sign < 0 else 'Right')
            centre = (.777*sign, .326, z)
            pivots[group] = centre
            disc(group, 'Rubber', centre, .652, .187, 18, (0, 0, 90))
            disc(group, 'Metal', (.869*sign, .326, z), .442, .024, 18, (0, 0, 90))
            disc(group, 'Trim', (.882*sign, .326, z), .333, .010, 16, (0, 0, 90))
            disc(group, 'Metal', (.891*sign, .326, z), .186, .024, 12, (0, 0, 90))
            for k in range(5):
                theta = k*tau/5
                disc(group, 'Metal', (.888*sign, .326+.131*cos(theta), z+.131*sin(theta)),
                     .037, .017, 6, (0, 0, 90))
            box('Rubber', sign*.79, .29, z-.35, .186, .29, .032, .007, 7)
            # Segmented wheel arch lip surrounding the open tyre.
            for i in range(9):
                t = (i+.5)*tau/18
                box('Trim', sign*.867, .326+.374*sin(t), z+.374*cos(t), .05, .045, .136,
                    .007, 90-i*20-10)

    box('Carpet', 0, .308, .0, 1.37, .142, 3.97, .036)
    box('Interior', 0, .626, -1.181, 1.68, .078, 1.602)
    box('Body', 0, .518, -1.9, 1.67, .218, .178)
    box('Body', 0, .532, 1.898, 1.67, .239, .171)
    box('Body', 0, .804, 1.50, 1.711, .263, .971, .049, 5)
    box('Body', 0, .951, 1.48, 1.66, .074, .988, .018, 5)
    box('Trim', 0, .963, 1.935, 1.2, .016, .046)
    box('Body', 0, 1.69, .21, 1.702, .084, 1.061, .035)
    box('Body', 0, roof-.053, -1.092, 1.73, .106, 1.778, .043)
    if van:
        box('Body', 0, 1.88, -.264, 1.68, .339, .111, .046, 9)
    for x in (-.57, -.285, 0, .285, .57):
        box('Body', x, roof+.003, -1.074, .065, .024, 1.42)

    # Front glass is sloped into the posts. Each front leaf encloses its glass.
    box('Glass', 0, 1.318, .872, 1.563, .72, .025, .004, -22)
    box('Dashboard', 0, .945, .948, 1.637, .18, .304, .052)
    box('Trim', 0, .731, 1.996, .973, .191, .055)
    for y in (.675, .721, .766, .811):
        box('Metal', 0, y, 2.024, .912, .016, .016)
    for end in (-1, 1):
        box('Trim', 0, .409, end*2.008, 1.797, .153, .158, .036)
        box('Metal', 0, .428, end*2.081, 1.625, .038, .029)
        box('Plate', 0, .565, end*2.002, .482, .116, .016)
    for sign in (-1, 1):
        x = sign*.831
        leaf = 'Door' if sign < 0 else 'Body'
        box('Body', x, .356, .0, .092, .112, 1.811)
        for z in (-1.81, 1.81):
            box('Body', x, .533, z, .098, .297, .343)
        box('Body', x, .54, -.544, .09, .301, .738)
        box('Body', x, .841, -1.088, .105, .323, 1.764, .033)
        box('Body', x, 1.33, .875, .102, .751, .065, .015, -22)
        box('Body', x, 1.348, -.202, .111, .744, .092)
        box('Body', x, (roof+.955)/2, -1.92, .116, roof-.955, .098)
        box('Body', x, .688, .394, .099, .557, 1.091, .018, group=leaf)
        box('Trim', x, .991, .295, .092, .056, .89, group=leaf)
        box('Glass', x, 1.335, .288, .028, .622, .894, group=leaf)
        box('Glass', x, 1.201, .786, .022, .395, .106, group=leaf)
        box('Trim', x, 1.339, -.142, .048, .665, .041, group=leaf)
        box('Trim', x, 1.337, .733, .032, .661, .031, group=leaf)
        box('Trim', sign*.888, .855, .018, .046, .048, .197, group=leaf)
        box('Metal', sign*.902, .843, .018, .037, .022, .158, group=leaf)
        box('Trim', sign*.792, .83, .371, .082, .056, .211, group=leaf)
        box('Trim', sign*.917, 1.018, .806, .203, .045, .065, group=leaf)
        box('Body', sign*.994, 1.081, .826, .189, .148, .136, .031, group=leaf)
        box('Chrome', sign*.994, 1.081, .755, .16, .121, .014, .006, group=leaf)
        if van:
            box('Body', x, 1.506, -1.059, .095, 1.038, 1.66, .027)
            box('AccentPaint', sign*.878, 1.55, -1.072, .014, .689, 1.421)
            for y in (1.35, 1.455, 1.56):
                box('Body', sign*.891, y, -1.071, .024, .046, 1.252)
        else:
            box('Glass', x, 1.337, -1.075, .026, .667, 1.649)
            box('Body', x, 1.347, -1.219, .073, .679, .08)
        box('Trim', sign*.884, .719, -1.095, .022, .041, 1.688)
        box('Trim', sign*.884, .719, .403, .022, .041, 1.061, group=leaf)
        box('Body', sign*.79, .721, -1.953, .114, .39, .066)
        box('TailLight', sign*.793, .776, -1.991, .099, .222, .031)
        box('MarkerLens', sign*.793, .956, -1.991, .099, .101, .037)
        box('Trim', sign*.669, .735, 1.994, .359, .222, .03)
        box('Headlight', sign*.645, .753, 2.016, .241, .149, .042, .016)
        box('MarkerLens', sign*.804, .744, 2.012, .064, .146, .045)
        # Front seats, headrests and visible headrest pins.
        box('Seat', .411*sign, .623, .322, .506, .173, .486, .045)
        box('Seat', .411*sign, .95, .067, .507, .637, .107, .043, -8)
        for delta in (-.073, .073):
            box('Metal', .411*sign+delta, 1.286, .031, .017, .123, .016)
        box('Seat', .411*sign, 1.376, .031, .269, .149, .101, .038)
    for k in range(12):
        theta = (k+.5)*tau/12
        centre = (-.411+.176*cos(theta), 1.038+.145*sin(theta), .708+.099*sin(theta))
        spoke = u_box(centre, (.097,.025,.027), .006)
        spoke = u_rotated_about(spoke, (0, 0, 90+15+30*k), centre)
        add('Body', 'Trim', u_rotated_about(spoke, (34,0,0), centre))
    box('Trim', -.411, 1.038, .708, .329, .052, .05)
    box('Trim', -.411, 1.011, .805, .066, .064, .211, .011, 19)
    # Both hatches are top-hung so the driver can clear the loaded box.
    box('Body', 0, .838, -1.971, 1.459, .347, .087, .024, group='Hatch')
    box('Trim', 0, .884, -2.032, .325, .06, .059, group='Hatch')
    box('Body', 0, roof-.1, -1.97, 1.494, .11, .07, group='Hatch')
    for sign in (-1,1):
        box('Body', .71*sign, (roof+.93)/2, -1.97, .068, roof-.96, .08, group='Hatch')
    box('Glass', 0, (roof+.866)/2, -1.969, 1.369, roof-1.116, .023, group='Hatch')
    # Slatted timber box: both grip rails rest at its centre + 105 mm.
    for z in (-1.896, -1.534):
        for y in (.731, .832, .93):
            box('Wood', 0,y,z,.478,.078,.025,group='Crate')
    for x in (-.227,.227):
        for z in (-1.865,-1.565):
            box('Wood', x,.815,z,.033,.294,.046,group='Crate')
        for y in (.727,.82,.92):
            box('Wood', x,y,-1.715,.028,.029 if y>.9 else .062,.307,group='Crate')
    box('Wood', 0,.68,-1.715,.429,.029,.36,group='Crate')
    # Low delivery stand and an undercarriage rain shadow, both in site coordinates.
    for x in (-.307,.307):
        for z in (-.2,.2):
            box('Metal', x,.291,z,.049,.582,.049,group='Stand')
        box('Trim', x,.142,0,.037,.045,.409,group='Stand')
    for z in (-.2,.2):
        box('Trim', 0,.142,z,.622,.039,.044,group='Stand')
    for z in (-.198,-.066,.066,.198):
        box('Wood', 0,.582,z,.748,.043,.128,group='Stand')
    box('Asphalt', 0,-.001,0,3.93,.006,1.621,.002,group='RainShadow')
    return pivots,parts


def export_model(folder, source, van, validate):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    pivots, parts = geometry(van)
    assert (pivots,parts) == geometry(van)
    key = 'CityParcelVan' if van else 'CityEstate'
    root = bpy.data.objects.new(key, None)
    bpy.context.collection.objects.link(root)
    counts = {}
    for name, xyz in pivots.items():
        joint = bpy.data.objects.new(name, None)
        bpy.context.collection.objects.link(joint)
        joint.parent = root
        joint.location = xyz[0],xyz[2],xyz[1]
        for part, solids in parts.items():
            if part.split('_')[0] != name:
                continue
            points, faces = [],[]
            for solid in solids:
                vertices, polygons = to_source(solid)
                start = len(points)
                points.extend(tuple(v[i]-joint.location[i] for i in range(3)) for v in vertices)
                faces.extend(tuple(start+i for i in face) for face in polygons)
            mesh = bpy.data.meshes.new(part)
            mesh.from_pydata(points, [], faces)
            mesh.update()
            uv = mesh.uv_layers.new(name='UVMap')
            for face in mesh.polygons:
                axis = max(range(3),key=lambda i:abs(face.normal[i]))
                u,v = (i for i in range(3) if i != axis)
                for loop in face.loop_indices:
                    point = mesh.vertices[mesh.loops[loop].vertex_index].co
                    # Parking asphalt chart is continuous with the bay beneath.
                    if name == 'RainShadow':
                        uv.data[loop].uv = ((point.x+5.55)*.5, (point.y+1.45)*.5)
                    else:
                        pitch = 1.6 if part.endswith('_Wood') else 1.8
                        uv.data[loop].uv = point[u]/pitch,point[v]/pitch
            counts[part] = sum(len(face)-2 for face in faces)
            obj = bpy.data.objects.new(part, mesh)
            bpy.context.collection.objects.link(obj)
            obj.parent = joint
    assert len(counts) == len(parts)
    signature = hashlib.sha256(json.dumps((pivots,parts),sort_keys=True).encode()).hexdigest()
    manifest = json.dumps(dict(unit='m', pivots=pivots, triangles=counts, geometry_sha256=signature),indent=2)+'\n'
    if validate:
        assert (folder/(key+'.json')).read_text() == manifest
        return
    folder.mkdir(exist_ok=True,parents=True)
    source.mkdir(exist_ok=True,parents=True)
    bpy.ops.export_scene.fbx(filepath=str(folder/(key+'.fbx')), object_types={'MESH','EMPTY'},
                             axis_forward='-Z',axis_up='Y', apply_scale_options='FBX_SCALE_ALL',
                             add_leaf_bones=False,mesh_smooth_type='FACE',bake_anim=False)
    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.wm.save_as_mainfile(filepath=str(source/(key+'.blend')),compress=True)
    (folder/(key+'.json')).write_text(manifest)


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--model-dir',type=Path,default=ROOT/'Assets/Resources/City/DistrictParking')
    parser.add_argument('--source-dir',type=Path,default=ROOT/'ArtSource/City/DistrictParking')
    parser.add_argument('--validate-only',action='store_true')
    args = parser.parse_args(sys.argv[sys.argv.index('--')+1:])
    for is_van in (False,True):
        export_model(args.model_dir,args.source_dir,is_van,args.validate_only)
