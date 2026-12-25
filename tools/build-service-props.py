"""Poly Haven CC0 workshop objects. Sources: https://polyhaven.com/a/<slug>.
Blender -b -noaudio --factory-startup -P tools/build-service-props.py -- SOURCE [--fetch]
SOURCE is a disposable cache outside Assets. No materials or animation from glTF.
"""
import argparse
import hashlib
import json
from pathlib import Path
import subprocess
import sys
import tempfile

import bmesh
import bpy
from mathutils import Vector
import numpy as np

sys.dont_write_bytecode = True
TOOLS = Path(__file__).resolve().parent
sys.path.insert(0, str(TOOLS))
from atlas_kit import PixelCanvas
from world_contact_finishes import PAINTED_STEEL, RUBBER, response

DEST = TOOLS.parent / 'Assets/Resources/ServiceProps'
# Atlas coordinates from the upper left. Retain larger islands for spoked wheels and valves.
PARTS = [
    ('portable_welding_cart', 'Welder', 3700, 0, 0, 512),
    ('old_drill_press', 'Press', 2650, 512, 0, 512),
    ('filmstrip_projector_8mm', 'Projector', 3400, 0, 512, 512),
    ('tire_pump', 'Pump', 860, 512, 512, 256),
    ('brass_blowtorch', 'Torch', 1400, 768, 512, 256),
    ('lifebuoy', 'Buoy', 1350, 512, 768, 256)
]
SIZE = 1024
PAD = 8


def sources(folder, fetch):
    for name, (url, digest) in json.loads((TOOLS/'service-props-sources.json').read_text()).items():
        path = folder / name
        if fetch and not path.exists():
            data = subprocess.check_output(['curl', '-fsSL', '--retry', '2',
                                            'https://dl.polyhaven.org/file/ph-assets/Models/' + url])
            if hashlib.sha256(data).hexdigest() != digest:
                raise ValueError(url)
            path.write_bytes(data)
        if hashlib.sha256(path.read_bytes()).hexdigest() != digest:
            raise ValueError(str(path))


def texture(path):
    # Raw pixels for both charts. Flip from Blender's bottom-left origin.
    image = bpy.data.images.load(str(path))
    image.colorspace_settings.name = 'Non-Color'
    data = np.empty((SIZE, SIZE, 4), np.float32)
    image.pixels.foreach_get(data.ravel())
    bpy.data.images.remove(image)
    return data[::-1, :, :3]


def paint(folder, slug, name, x, y, size, colour, finish):
    rgb = texture(folder / (slug+'_diff_1k.jpg'))
    arm = texture(folder / (slug+'_arm_1k.jpg'))
    # Remove labels and decals on the UV islands before filtering.
    if name == 'Projector':
        rgb[479:525, 288:349] = rgb[530:531, 288:349]
        rgb[560:633, 451:469] = rgb[560:633, 446:447]
        rgb[385:400, 534:555] = rgb[385:400, 528:529]
        reel = (rgb[:, :, 0] > .45) & (rgb[:, :, 0] > rgb[:, :, 1]*1.55)
        rgb[reel] *= (.70, .48, .46)
    elif name == 'Pump':
        rgb[519:, 197:615] = (.35, .36, .34)
        rgb[:110, 780:] = (.26, .22, .17)
    elif name == 'Press':
        rgb[598:676, 408:477] = (.27, .30, .24)
        rgb[625:657, 276:371] = (.23, .25, .21)
    elif name == 'Welder':
        rgb[72:128, 575:772] = (.72, .68, .58)
    # Average out photographic microdetail. Preserve painted metal, brass and worn rubber.
    block = SIZE // size
    def reduce(chart):
        return chart.reshape(size, block, size, block, 3).mean(axis=(1, 3))
    rgb, arm = reduce(rgb), reduce(arm)
    shade = rgb @ [.29, .58, .13]
    rgb = (.72*rgb + .28*shade[:, :, None]) * [.87, .85, .82] + [.055, .055, .05]
    rgb = np.rint(rgb*42)/42
    smooth, metal = response(RUBBER if name == 'Buoy' else PAINTED_STEEL,
                             1-arm[:, :, 1], arm[:, :, 2] * .80)
    # Replicate gutters outside the UV domain, keeping coarse mip levels local.
    indices = np.clip(np.rint((np.arange(size)-PAD)*(size-1)/(size-2*PAD-1)), 0, size-1).astype(int)
    tile = np.ix_(indices, indices)
    colour[y:y+size, x:x+size, :3] = rgb[tile]
    finish[y:y+size, x:x+size, 0] = metal[tile]
    finish[y:y+size, x:x+size, 3] = smooth[tile]


def rail_hook(mesh):
    # A folded zinc cradle welded to the west quay's top tube, under the inner rim.
    path = [(-.124, .65), (-.046, .678), (.042, .678), (.084, .69), (.094, .748)]
    bm = bmesh.new()
    bm.from_mesh(mesh)
    rings = []
    for i, centre in enumerate(path):
        tangent = Vector(path[min(i+1, len(path)-1)]) - Vector(path[max(i-1, 0)])
        normal = Vector((-tangent.y, tangent.x)).normalized() * .012
        rings.append([bm.verts.new((side*.036, centre[0]+f*normal.x, centre[1]+f*normal.y))
                      for side, f in ((1,1),(-1,1),(-1,-1),(1,-1))])
    faces = [bm.faces.new(rings[0]), bm.faces.new(rings[-1][::-1])]
    for a, b in zip(rings, rings[1:]):
        for i in range(4):
            faces.append(bm.faces.new((a[i], a[i-1], b[i-1], b[i])))
    bmesh.ops.recalc_face_normals(bm, faces=faces)
    for face in faces:
        for loop in face.loops:
            loop[bm.loops.layers.uv.active].uv = (.875, .125)
    bm.to_mesh(mesh)
    bm.free()


def model(folder, slug, name, budget, x, y, size):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = json.loads((folder/(slug+'.gltf')).read_text())
    for k in ('materials', 'textures', 'images', 'animations', 'samplers'):
        scene.pop(k, None)
    for mesh in scene['meshes']:
        # Exclude transparent overlays (markings, sheet film).
        mesh['primitives'] = [p for p in mesh['primitives'] if not p.pop('material', 0)]
    for node in scene['nodes']:
        if 'mesh' in node and not scene['meshes'][node['mesh']]['primitives']:
            del node['mesh']
    with tempfile.NamedTemporaryFile(dir=folder, suffix='.gltf') as temp:
        Path(temp.name).write_text(json.dumps(scene))
        bpy.ops.import_scene.gltf(filepath=temp.name)
    bpy.ops.object.select_all(action='DESELECT')
    for part in list(bpy.context.scene.objects):
        if part.type != 'MESH' or part.name.endswith(('_cable', '_schuko', '_connector', '_film_side', '_cable_curve')):
            continue
        part.select_set(True)
        bpy.context.view_layer.objects.active = part
    if len(bpy.context.selected_objects) > 1:
        bpy.ops.object.join()
    obj = bpy.context.object
    obj.name = obj.data.name = name
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    mesh = obj.data
    bm = bmesh.new()
    bm.from_mesh(mesh)
    bmesh.ops.remove_doubles(bm, verts=bm.verts[:], dist=.00005)
    bm.to_mesh(mesh)
    bm.free()
    if mesh.has_custom_normals:
        bpy.ops.mesh.customdata_custom_splitnormals_clear()
    modifier = obj.modifiers.new('Simplify', 'DECIMATE')
    modifier.ratio = min(1., budget/len(mesh.loop_triangles))
    modifier.use_collapse_triangulate = True
    bpy.ops.object.modifier_apply(modifier=modifier.name)
    mesh = obj.data
    coords = np.array([tuple(v.co) for v in mesh.vertices])
    centre = (coords.min(0) + coords.max(0)) * .5
    centre[2] = coords[:, 2].min()
    for v in mesh.vertices:
        v.co -= Vector(centre)
    uv = mesh.uv_layers.active
    for loop in uv.data:
        u, v = loop.uv
        loop.uv = ((x+PAD+.5+min(1,max(0,u))*(size-2*PAD-1))/SIZE,
                   1-(y+PAD+.5+min(1,max(0,1-v))*(size-2*PAD-1))/SIZE)
    if name == 'Buoy':
        rail_hook(mesh)
        budget += 36
    mesh.update()
    mesh.set_sharp_from_angle(angle=.72)
    for face in mesh.polygons:
        face.use_smooth = True
    mesh.validate()
    count = len(mesh.loop_triangles)
    assert 0 < count <= budget+10 and not mesh.validate(), (name, count)
    print('OUTPUT', name, count, np.round(np.ptp(coords, axis=0), 4), flush=True)
    bpy.ops.export_scene.fbx(filepath=str(DEST/(name+'.fbx')), use_selection=True, object_types={'MESH'},
                             axis_forward='-Z', axis_up='Y', apply_scale_options='FBX_SCALE_ALL',
                             bake_space_transform=False, add_leaf_bones=False, bake_anim=False)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('folder', type=Path)
    parser.add_argument('--fetch', action='store_true')
    args = parser.parse_args(sys.argv[sys.argv.index('--')+1:])
    folder = args.folder.resolve()
    folder.mkdir(exist_ok=True, parents=True)
    sources(folder, args.fetch)
    DEST.mkdir(exist_ok=True)
    colour = np.ones((SIZE, SIZE, 4), np.float32)
    finish = np.zeros_like(colour)
    for slug, name, budget, x, y, size in PARTS:
        model(folder, slug, name, budget, x, y, size)
        paint(folder, slug, name, x, y, size, colour, finish)
    colour[768:,768:] = (.30,.32,.30,1)
    finish[768:,768:] = (.62,0,0,.43)
    import local_atlas_wear
    colour, finish = [np.rint(np.clip(data, 0, 1)*255).astype('uint8') for data in (colour, finish)]
    local_atlas_wear.props(colour, finish)
    for name, data in [('Pigment', colour), ('Finish', finish)]:
        canvas = PixelCanvas(SIZE, SIZE)
        canvas.pixels[:] = data.tobytes()
        (DEST/(name+'.png')).write_bytes(canvas.png_bytes())


if __name__ == '__main__':
    main()
