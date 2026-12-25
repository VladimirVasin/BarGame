#!/usr/bin/env python3
"""Clothing overlays for ordinary rigs and six painted child faces. Forward +Y, up Z."""
from __future__ import annotations

import argparse
import importlib.util
import math
import random
import sys
from pathlib import Path

import bmesh
import bpy

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "tools"))
import atlas_kit
import interior_kit as kit

spec = importlib.util.spec_from_file_location("child", ROOT / "tools/build-city-fair-child-3d-model.py")
child = importlib.util.module_from_spec(spec)
spec.loader.exec_module(child)

# Each quartet is rest, vowel, blink, sustained vowel, sharing one closed head UV.
PORTRAITS = {
    "ChoirGirls": [
        (42, 86, 63, 83, 5, 16, (75, 77, 59), 2, False),
        (45, 83, 65, 85, 4, 14, (107, 79, 52), 0, True),
        (40, 88, 64, 82, 6, 18, (67, 76, 81), -1, False),
    ],
}


def textures(folder):
    for name, faces in PORTRAITS.items():
        canvas = child.face_atlas(faces)
        for i, face in enumerate(faces):
            for column, height in ((1, 4), (3, 7)):
                x, y = column * 128 + 64, i * 128 + face[3] + 2
                canvas.ellipse(x, y, 7, height, (126, 75, 63, 255))
                canvas.ellipse(x, y, 6, height - 1, (74, 47, 43, 255))
                canvas.line(x - 3, y - height + 2, x + 3, y - height + 2, (200, 173, 141, 255))
        canvas.write_png(folder / (name + ".png"))
    # Woven wool, linen, braid and marbled board. Each draw surface uses a
    # padded swatch. Irregular flecks and paired warp threads follow its UVs.
    pigments = ((208, 198, 168), (59, 88, 70), (163, 129, 69), (103, 42, 47),
                (50, 43, 47), (94, 62, 91), (59, 45, 41), (196, 179, 146))
    canvas = atlas_kit.PixelCanvas(512, 256)
    normal = atlas_kit.PixelCanvas(512, 256)
    response = atlas_kit.PixelCanvas(512, 256)
    rng = random.Random(172)
    for k, base in enumerate(pigments):
        for x in range(128):
            for y in range(128):
                n = rng.randrange(-5, 6) + (4 if (x + y // 2) % 3 == 0 else -2)
                if k == 2:
                    n += (12 if (x + y) % 8 < 3 else -13) + (18 if x % 21 < 3 else 0)
                elif k == 7 and 17 < x < 111 and 13 < y < 110 and y % 24 in (2, 5, 8, 11, 14):
                    n -= 65
                elif k == 6 and (x in (10, 12, 115, 117) or y in (10, 12, 115, 117)):
                    n += 40
                u, v = (k % 4) * 128 + x, (k // 4) * 128 + y
                canvas.put(u, v, (*[c + n for c in base], 255))
                ridge = (x + y // 2) % 3
                strength = (16, 14, 23, 16, 11, 14, 8, 4)[k]
                normal.put(u, v, (128 + (ridge - 1) * strength, 128 + (-1 if y % 2 else 1) * strength, 252, 255))
                smooth = (31, 42, 94, 38, 33, 56, 75, 26)[k]
                response.put(u, v, (22 if k == 2 else 0, 0, 128, smooth + max(-8, n // 2)))
    import textile_wear
    for k in (0, 1, 3, 4, 5):  # Keep metallic braid, cover and pages intact.
        textile_wear.tile(canvas, k%4*128, k//4*128, 128, 128, .058,
                          normal=normal, response=response)
    canvas.write_png(folder / "Vestments.png")
    normal.write_png(folder / "VestmentsNormal.png")
    response.write_png(folder / "VestmentsResponse.png")


class Pattern:
    def __init__(self):
        self.points, self.faces, self.uvs = [], [], []

    def panel(self, geometry, tile):
        points, faces = geometry
        start = len(self.points)
        self.points.extend(points)
        lo = [min(v) for v in zip(*points)]
        hi = [max(v) for v in zip(*points)]
        for face in faces:
            self.faces.append(tuple(start + i for i in face))
            axes = sorted(range(3), key=lambda a: max(points[i][a] for i in face) -
                          min(points[i][a] for i in face), reverse=True)[:2]
            uv = []
            for i in face:
                u, v = ((points[i][a] - lo[a]) / max(.0001, hi[a] - lo[a]) for a in axes)
                uv.append(((tile % 4 + .05 + .90 * u) / 4, 1 - (tile // 4 + .05 + .90 * v) / 2))
            self.uvs.extend(uv)

    def pleats(self, profile, fabric, trim, bands):
        # Lower selvage and neckline roll back into the same closed panel.
        count = 48
        vertices = []
        for y, w, d, relief in profile:
            for i in range(count):
                a = i * math.tau / count
                fold = 1 + relief * math.sin(12 * a + .7)
                vertices.append((w * math.sin(a) * fold, d * math.cos(a) * fold, y))
        faces = []
        for r in range(len(profile) - 1):
            for i in range(count):
                a, b = r * count + i, r * count + (i + 1) % count
                faces.append((a, b, b + count, a + count))
        faces.extend((tuple(range(count)), tuple(range(len(vertices) - count, len(vertices)))))
        offset = len(self.uvs)
        self.panel((vertices, faces), fabric)
        # Move the UVs of woven borders to gilt braid, preserving the folds.
        for j in range((len(profile) - 1) * count):
            r, i = divmod(j, count)
            if r in trim or (bands and i % 24 in (0, 23)):
                for k in range(offset + j * 4, offset + j * 4 + 4):
                    u, v = self.uvs[k]
                    self.uvs[k] = (u + (2 - fabric % 4) / 4, v + (fabric // 4) / 2)

    def box(self, pos, size, fabric):
        self.panel(kit.chamfered_box(pos, size, .003), fabric)

    def finish(self, name):
        mesh = bpy.data.meshes.new(name)
        mesh.from_pydata(self.points, [], self.faces)
        layer = mesh.uv_layers.new(name="UVMap")
        for loop, uv in zip(layer.data, self.uvs, strict=True):
            loop.uv = uv
        bm = bmesh.new()
        bm.from_mesh(mesh)
        bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
        if any(not e.is_manifold for e in bm.edges) or bm.calc_volume() <= 0:
            raise ValueError("Open pattern " + name)
        bm.to_mesh(mesh)
        bm.free()
        mesh.update()
        obj = bpy.data.objects.new(name, mesh)
        bpy.context.collection.objects.link(obj)
        if mesh.validate() or not all(0 <= v <= 1 for pair in self.uvs for v in pair):
            raise ValueError("Invalid geometry or UV in " + name)
        return obj


def garments():
    p = Pattern()
    p.pleats(((.14, .238, .176, .05), (.149, .259, .191, .08), (.169, .259, .191, .08),
              (.59, .232, .174, .07), (1.06, .204, .146, .03)), 0, (1,), False)
    p.pleats(((.57, .245, .192, .04), (.578, .256, .202, .06), (.602, .256, .202, .06),
              (.93, .227, .17, .05), (1.18, .231, .162, .035), (1.31, .278, .177, .025),
              (1.39, .268, .159, .02), (1.428, .178, .127, .01), (1.447, .11, .098, 0)),
             1, (1, 7), True)
    p.pleats(((1.414, .099, .099, 0), (1.464, .091, .091, 0)), 0, (), False)
    p.box((0, .18, 1.31), (.153, .01, .022), 2)
    yield p.finish("Chasuble")

    p = Pattern()
    p.pleats(((.95, .21, .144, .02), (1.2, .216, .17, .02), (1.36, .259, .171, .01),
              (1.416, .21, .141, .01), (1.455, .093, .10, 0)), 4, (), False)
    for sign in (-1, 1):
        p.box((sign * .082, .17, 1.198), (.076, .018, .435), 5)
        p.box((sign * .082, .181, 1.04), (.072, .009, .014), 2)
    p.box((0, .099, 1.453), (.053, .011, .025), 0)
    yield p.finish("ConfessorStole")

    p = Pattern()
    p.pleats(((.472, .198, .154, .08), (.48, .217, .165, .075), (.502, .217, .165, .075),
              (.71, .183, .139, .06), (.935, .165, .118, .03), (1.022, .129, .09, .01)),
             0, (1,), False)
    p.pleats(((.82, .20, .139, .04), (.825, .216, .15, .04), (.839, .216, .15, .04),
              (.945, .232, .145, .03), (.996, .211, .127, .02), (1.044, .105, .096, 0),
              (1.052, .088, .087, 0)), 3, (1, 5), False)
    p.box((0, .143, .956), (.026, .015, .03), 2)
    yield p.finish("ChoirCape")

    p = Pattern()
    for side in (-1, 1):
        # Open music folder with a common spine and raised outside edges.
        for y, thickness, material in ((0, .008, 6), (.007, .005, 7)):
            verts, faces = kit.chamfered_box((side * .077, 0, y),
                                             (.151 - y, .192 - y, thickness), .002)
            p.panel(([(a, b, c + abs(a) * .18) for a, b, c in verts], faces), material)
    p.box((0, 0, 0), (.013, .194, .017), 6)
    yield p.finish("ChoirScore")


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--model-dir", type=Path, default=ROOT / "Assets/Church/Models")
    args = parser.parse_args(sys.argv[sys.argv.index("--") + 1:])
    args.model_dir.mkdir(exist_ok=True, parents=True)
    bpy.ops.wm.read_factory_settings(use_empty=True)
    textures(args.model_dir)
    parts = list(garments())
    for obj in parts:
        obj.select_set(True)
    bpy.context.view_layer.objects.active = parts[0]
    bpy.ops.export_scene.fbx(filepath=str(args.model_dir / "ChurchVestments.fbx"), use_selection=True,
                             object_types={"MESH"}, axis_forward="-Z", axis_up="Y",
                             apply_scale_options="FBX_SCALE_ALL", bake_space_transform=True,
                             add_leaf_bones=False, bake_anim=False, mesh_smooth_type="FACE")


if __name__ == "__main__":
    main()
