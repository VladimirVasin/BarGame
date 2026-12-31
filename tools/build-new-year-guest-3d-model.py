"""Polya, a film-only guest. Body, facial chart, shoes and grip shapes on the city rig."""

import argparse
import importlib.util
import math
import sys
from pathlib import Path

import bpy
import numpy as np
from mathutils import Vector

sys.dont_write_bytecode = True
TOOLS = Path(__file__).resolve().parent
sys.path.insert(0, str(TOOLS))
import new_year_portrait as portrait
import textile_wear

spec = importlib.util.spec_from_file_location(
    "engraver", TOOLS / "build-cemetery-engraver-3d-model.py"
)
artist = importlib.util.module_from_spec(spec)
spec.loader.exec_module(artist)
woman, base, can = artist.woman, artist.base, artist.can
OUT = TOOLS.parent / "Assets/Resources/NewYearSet"
SOURCE = TOOLS.parent / "ArtSource/NewYearSet/Polya.blend"
HEIGHT = 1.67
FINISH = {
    "skin": (216, 168, 142, 36),
    "denim": (54, 63, 79, 20),
    "tee": (222, 214, 196, 25),
    "stripes": (228, 221, 205, 26),
    "leather": (58, 39, 36, 74),
    "sole": (32, 27, 26, 35),
    "gold": (213, 167, 94, 155),
    "nails": (163, 25, 43, 130),
    "Roots": (92, 64, 47, 48),
    "HairChestnut": (141, 102, 72, 60),
    "HairGold": (174, 134, 94, 62),
    "HairShadow": (114, 80, 57, 49),
    "pearl": (241, 218, 174, 129),
    "lace": (116, 85, 63, 30),
}


def atlas():
    canvas = can.PixelCanvas(1024, 1024)
    atlas_pixels = np.frombuffer(canvas.pixels, np.uint8).reshape(1024, 1024, 4)
    y, x = np.indices((256, 256))
    weave = textile_wear.threads(2080, 256, 256)
    for i, (name, col) in enumerate(FINISH.items()):
        tile = np.broadcast_to(np.array(col, float), (256, 256, 4)).copy()
        rgb = tile[:, :, :3]
        if name == "stripes":
            rgb[x % 10 < 4] = (33, 37, 46)
            rgb[x % 10 == 4] = (112, 115, 115)
        if name in ("stripes", "tee", "denim"):
            rgb *= 1 + (0.066 * weave)[:, :, None]
            if name == "tee":
                rgb += (3 * np.cos(x * 1.5))[:, :, None]
        elif name.startswith(("Hair", "Roots")):
            rgb += (4 * np.cos(x * 0.82 + y * 0.032) + 3 * np.sin(x * 0.45))[:, :, None]
        elif name in ("leather", "lace"):
            rgb += (5 * weave)[:, :, None]
        j, k = divmod(i, 4)
        atlas_pixels[j * 256 : (j + 1) * 256, k * 256 : (k + 1) * 256] = tile.clip(
            0, 255
        )
    return canvas.png_bytes()


class Guest(artist.Artist):
    def head(self):
        portrait.head(self, woman)

    def uv(self, part):
        # Keep the local facial chart. Clothing is mapped after fitting.
        pass

    def fitted(self):
        for name, part in self.parts.items():
            obj = part.obj
            if name.startswith("CLO_Sleeve"):
                verts = obj.data.vertices
                for i in range(0, len(verts) - 13, 14):
                    ring = verts[i : i + 14]
                    centre = sum((v.co for v in ring), Vector()) / 14
                    # More ease in the sleeve and a small gather at the button cuff.
                    for v in ring:
                        v.co = centre + (v.co - centre) * (
                            1.19 + 0.1 * math.cos(i * 0.12)
                        )
            if not name.startswith(("CLO_Trousers", "CLO_Long")):
                continue
            for v in obj.data.vertices:
                x, y, z = v.co + obj.location
                if name.startswith("CLO_Trousers"):
                    flare = math.exp(-(((z - 0.86) / 0.17) ** 2))
                    v.co.x += x * 0.13 * flare
                    v.co.y += y * (0.16 if y > 0 else 0.05) * flare
                else:
                    v.co.x += x * 0.043
                    v.co.y += min(y, 0) * 0.137 * math.exp(-(((z - 1.26) / 0.088) ** 2))

    def overshirt(self):
        rows = [
            (0.945, 0.231, 0.198, 0.91),
            (1.002, 0.204, 0.164, 0.62),
            (1.07, 0.164, 0.126, 0.53),
            (1.12, 0.152, 0.119, 0.56),
            (1.17, 0.161, 0.128, 0.57),
            (1.21, 0.178, 0.14, 0.58),
            (1.245, 0.183, 0.145, 0.59),
            (1.276, 0.185, 0.143, 0.59),
            (1.302, 0.182, 0.137, 0.59),
            (1.336, 0.176, 0.127, 0.57),
            (1.36, 0.174, 0.118, 0.56),
            (1.395, 0.18, 0.108, 0.54),
            (1.417, 0.154, 0.094, 0.56),
            (1.445, 0.069, 0.066, 0.55),
        ]
        stations = ((1.105, "pelvis"), (1.18, "spine"), (1.28, "chest"))
        verts, faces, edges = [], [], [[], []]
        for z, rx, ry, gap in rows:
            for j in range(33):
                a = gap + (math.tau - 2 * gap) * j / 32
                depth = max(ry, can.cloth_front_depth(z) * 1.14 + 0.025)
                fold = 0.003 * math.cos(10 * a + z * 4)
                p = (
                    (rx + fold) * math.sin(a),
                    -(ry + fold) * math.cos(a)
                    - (depth - ry) * max(0, math.cos(a)) ** 2
                    - 0.006,
                    z,
                )
                k = len(verts)
                if k >= 33 and j:
                    faces.append((k - 34, k - 33, k, k - 1))
                if j in (0, 32):
                    edges[j // 32].append(p)
                verts.append(p)
        panel = self.add("Overshirt", (verts, faces), "chest", "shirt")
        self.weight_height(panel, stations)
        for poly in panel.data.polygons:
            poly.use_smooth = True
        trim = self.add(
            "Piping",
            artist.combine(
                self.tube_path(edge, [0.003] * len(edge), 5) for edge in edges
            ),
            "chest",
            "shirt",
        )
        self.weight_height(trim, stations)
        buttons = self.add(
            "Buttons",
            artist.combine(
                base.make_ellipsoid(
                    (x + 0.006, y - 0.004, z), (0.006, 0.004, 0.006), 8, 4
                )
                for x, y, z in edges[0][1:12:2]
            ),
            "chest",
            "buckle",
        )
        self.weight_height(buttons, stations)
        flaps = []
        for side in (-1, 1):
            flap = [
                (side * x, y, z)
                for x, y, z in (
                    (0.047, -0.081, 1.443),
                    (0.121, -0.086, 1.412),
                    (0.134, -0.118, 1.36),
                    (0.095, -0.164, 1.323),
                    (0.07, -0.138, 1.367),
                )
            ]
            polys = [(0, 4, 1), (4, 2, 1), (4, 3, 2)]
            flaps.append((flap, polys if side > 0 else [p[::-1] for p in polys]))
            cap = self.add(
                "Shoulder" + str(side),
                base.make_ellipsoid(
                    (side * 0.177, 0, 1.382), (0.068, 0.066, 0.058), 12, 7
                ),
                "chest",
                "shirt",
            )
            for poly in cap.data.polygons:
                poly.use_smooth = True
        self.add("Lapel", artist.combine(flaps), "chest", "shirt")
        chain = [
            (-0.055, -0.053, 1.437),
            (-0.036, -0.098, 1.387),
            (0, -0.132, 1.35),
            (0.036, -0.098, 1.387),
            (0.055, -0.053, 1.437),
        ]
        self.add(
            "Pendant",
            artist.combine(
                (
                    self.tube_path(chain, [0.002] * 5, 5),
                    base.make_ellipsoid((0, -0.14, 1.343), (0.009, 0.006, 0.012), 8, 5),
                )
            ),
            "chest",
            "buckle",
        )

    def chart(self, obj):
        if obj.name == can.FACE_NAME:
            return
        keys = {
            "CLO_Sleeve": "stripes",
            "CLO_Cuff": "stripes",
            "CLO_Trousers": "denim",
            "CLO_": "tee",
            "Overshirt": "stripes",
            "Shoulder": "stripes",
            "Lapel": "stripes",
            "Piping": "tee",
            "Buttons": "pearl",
            "Hoops": "gold",
            "Pendant": "gold",
            "Rim": "leather",
            "Boot": "leather",
            "Stitch": "lace",
            "Lace": "lace",
            "Eyelets": "gold",
            "Tread": "sole",
            "Lugs": "sole",
            "GEO_": "skin",
        }
        key = next(
            (v for prefix, v in keys.items() if obj.name.startswith(prefix)), obj.name
        )
        mesh = obj.data
        uv = mesh.uv_layers.active or mesh.uv_layers.new(name="UVMap")
        for poly in mesh.polygons:
            face_key = key
            if obj.name.startswith("GEO_HandFinger") and min(poly.vertices) >= 12:
                hand = obj.name[-1]
                centre = self.result.anchors[
                    "ANCHOR_HandGripCentre." + hand
                ].matrix_world.translation
                palm = self.result.anchors[
                    "ANCHOR_HandGripPalm." + hand
                ].matrix_world.translation
                if poly.normal.dot(palm - centre) < -0.025:
                    face_key = "nails"
            idx = list(FINISH).index(face_key)
            seam = any(i % 14 == 13 for i in poly.vertices)
            for li in poly.loop_indices:
                i = mesh.loops[li].vertex_index
                x, _y, z = mesh.vertices[i].co + obj.location
                u, v = 0.5 + 0.55 * x, 0.5 - 0.44 * (z - 0.9)
                if obj.name == "Overshirt":
                    u, v = 0.06 + 0.88 * (i % 33) / 32, 0.92 - 1.6 * (z - 0.94)
                elif obj.name.startswith(("CLO_Sleeve", "CLO_Cuff")):
                    j = i % 14
                    u, v = 0.12 + 0.32 * ((14 if seam and j == 0 else j) / 14), abs(x)
                elif obj.name.startswith(("Lapel", "Shoulder")):
                    u = 0.12 + abs(x) * 0.93
                uv.data[li].uv = ((idx % 4 + u) / 4, 1 - (idx // 4 + v) / 4)

    def build(self):
        base.PALETTE.update(
            {
                name: can.hex_to_linear_rgba(value)
                for name, value in woman.COLORS.items()
            }
        )
        result = can.WomanBuilder.build(self)
        self.hands()
        for name in list(self.parts):
            if name.startswith("CLO_Glove"):
                self.remove_part(name)
            if name.startswith("GEO_Hand"):
                self.parts[name].obj.data.shape_keys.key_blocks[1].name = (
                    "Grip" + name[-1]
                )
        self.remove_part("GEO_Scalp")
        self.fitted()
        portrait.hair(self, woman)
        self.overshirt()
        for side in ("L", "R"):
            self.boots(side)
        bpy.context.view_layer.update()
        for part in result.parts:
            obj = part.obj
            self.chart(obj)
            for prefix, ratio in (
                ("CLO_Long", 0.38),
                ("CLO_Trousers", 0.51),
                ("Roots", 0.58),
                ("Boot", 0.72),
                ("GEO_Ear", 0.54),
            ):
                if obj.name.startswith(prefix):
                    bpy.context.view_layer.objects.active = obj
                    modifier = obj.modifiers.new("Film silhouette", "DECIMATE")
                    modifier.ratio = ratio
                    obj.modifiers.move(len(obj.modifiers) - 1, 0)
                    bpy.ops.object.modifier_apply(modifier=modifier.name)
                    break
            assert all(
                0 <= u <= 1 and 0 <= v <= 1
                for u, v in (p.uv for p in obj.data.uv_layers.active.data)
            ), obj.name
        bpy.ops.object.select_all(action="DESELECT")
        body = self.parts["Overshirt"]
        for part in result.parts:
            part.obj.select_set(part.obj.name != can.FACE_NAME)
        bpy.context.view_layer.objects.active = body.obj
        bpy.ops.object.join()
        body.obj.name = "PolyaBody"
        result.parts[:] = [body, self.parts[can.FACE_NAME]]
        assert {"GripL", "GripR"} <= set(body.obj.data.shape_keys.key_blocks.keys())

        def height():
            bpy.context.view_layer.update()
            zs = [(body.obj.matrix_world @ v.co).z for v in body.obj.data.vertices]
            return max(zs) - min(zs)

        result.root.scale *= HEIGHT / height()
        triangles = sum(len(p.obj.data.loop_triangles) for p in result.parts)
        print("Polya, height in metres", height(), "triangles", triangles)
        assert abs(height() - HEIGHT) < 0.0001 and triangles <= 15000
        return result


def save_source(model, folder):
    SOURCE.parent.mkdir(parents=True, exist_ok=True)
    for part, texture in zip(model.parts, ("Polya.png", "PolyaFaces.png")):
        mesh = part.obj.data
        mat = bpy.data.materials.new("Guest " + texture[:-4])
        mat.use_nodes = True
        nodes = mat.node_tree.nodes
        tex = nodes.new("ShaderNodeTexImage")
        tex.location = (-470, 130)
        tex.image = bpy.data.images.load(str(folder / texture))
        tex.image.pack()
        shader = nodes.get("Principled BSDF")
        mat.node_tree.links.new(tex.outputs["Color"], shader.inputs["Base Color"])
        shader.inputs["Roughness"].default_value = 0.68
        mesh.materials.clear()
        mesh.materials.append(mat)
        if part.obj.name == can.FACE_NAME:
            # Rest smile for Blender. The exported rig retains local speech UVs.
            for uv in mesh.uv_layers.active.data:
                u, v = uv.uv
                uv.uv = u / 8, 0.75 + v / 4
    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.wm.save_as_mainfile(filepath=str(SOURCE), compress=True)


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--model-dir", type=Path, default=OUT)
    parser.add_argument("--validate-only", action="store_true")
    args = parser.parse_args(sys.argv[sys.argv.index("--") + 1 :])
    base.SKELETON = tuple(b for b in base.SKELETON if not b.name.startswith("Hair"))
    base.BONE_BY_NAME = {b.name: b for b in base.SKELETON}
    model = Guest().build()
    target = args.model_dir / "Polya.fbx"
    can.publish_bytes(
        args.model_dir / "PolyaFaces.png",
        portrait.faces(can, FINISH["skin"]),
        args.validate_only,
    )
    can.publish_bytes(args.model_dir / "Polya.png", atlas(), args.validate_only)
    if args.validate_only:
        assert target.is_file() and SOURCE.is_file()
    else:
        base.export_fbx(target, model)
        save_source(model, args.model_dir)
