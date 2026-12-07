"""Render the three window portraits from the bar's OrdinaryWorker source.

Run with tools/run-blender.py and --expect Assets/Resources/UI/StartMenuBarGuests.png.
Only the window cells are replaced; the independent bench illustration shares this atlas.
"""
import importlib.util
import json
import sys
import tempfile
from pathlib import Path

import bpy
import numpy as np
from mathutils import Vector


ROOT = Path(__file__).resolve().parents[1]
SOURCE = ROOT / "ArtSource"
RESIDENTS = ROOT / "Assets/Resources/VillageLife"
ATLAS = ROOT / "Assets/Resources/UI/StartMenuBarGuests.png"
CAST = SOURCE / "Pedestrians/Blender/MountainRoadCafeCast.blend"
sys.dont_write_bytecode = True
sys.path.insert(0, str(ROOT / "tools"))
from asset_pipeline import publish_files

spec = importlib.util.spec_from_file_location("city_pedestrian", ROOT / "tools/build-city-pedestrian-3d-model.py")
pedestrian = importlib.util.module_from_spec(spec)
sys.modules[spec.name] = pedestrian
spec.loader.exec_module(pedestrian)


def read_rgba(path):
    image = bpy.data.images.load(str(path), check_existing=False)
    image.alpha_mode = "CHANNEL_PACKED"
    image.colorspace_settings.name = "Non-Color"
    pixels = np.empty((image.size[1], image.size[0], 4), dtype=np.float32)
    image.pixels.foreach_get(pixels.ravel())
    bpy.data.images.remove(image)
    return pixels


def set_look(model, material, clothes, face, hair):
    items = model["wardrobe"]["items"]
    all_clothes = {name for item in items for name in item["renderers"]}
    worn = [item for item in items if item["id"] in clothes]
    covered = {name for item in worn for name in item["covered_renderers"]}
    visible = {name for item in worn for name in item["renderers"]}
    hair_color = next(entry["color"] for entry in model["hair_colors"] if entry["id"] == hair)
    for part in model["parts"]:
        obj = bpy.data.objects[part["name"]]
        obj.hide_render = obj.name in covered or (obj.name in all_clothes and obj.name not in visible)
        obj.color = hair_color if obj.name.startswith("HAIR_") else part["color"]
        obj.data.materials[0] = material
    face = next(entry for entry in model["faces"]["items"] if entry["id"] == face)
    key = "texture" if hair == "gray" else hair + "_texture"
    material.node_tree.nodes["Face atlas"].image = bpy.data.images.load(str(RESIDENTS / face[key]))


def actor_material():
    material = bpy.data.materials.new("Menu worker")
    material.use_nodes = True
    tree = material.node_tree
    shader = tree.nodes.get("Principled BSDF")
    shader.inputs["Roughness"].default_value = .9
    tint = tree.nodes.new("ShaderNodeObjectInfo")
    atlas = tree.nodes.new("ShaderNodeTexImage")
    atlas.name = "Face atlas"
    mix = tree.nodes.new("ShaderNodeMixRGB")
    mix.blend_type = "MULTIPLY"
    mix.inputs[0].default_value = 1
    tree.links.new(tint.outputs["Color"], mix.inputs[1])
    tree.links.new(atlas.outputs["Color"], mix.inputs[2])
    tree.links.new(mix.outputs[0], shader.inputs["Base Color"])
    return material


def towel_at_hand(rig):
    with bpy.data.libraries.load(str(SOURCE / "Pedestrians/Blender/CityPedestrianHandProps.blend")) as (_, load):
        load.objects = ["ACC_ServiceTowel"]
    towel = load.objects[0]
    bpy.context.collection.objects.link(towel)
    towel.parent = None
    towel.modifiers.clear()
    cloth = bpy.data.materials.new("Service linen")
    cloth.use_nodes = True
    cloth.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (.445, .465, .42, 1)
    towel.data.materials.clear()
    towel.data.materials.append(cloth)
    # The authored towel is a vertical fold at rest. Lay the broad face on the counter.
    centre = sum((v.co for v in towel.data.vertices), Vector()) / len(towel.data.vertices)
    towel.rotation_euler = (1.5708, 0, 0)
    towel.scale = (1, 1, 1)
    palm = rig.matrix_world @ rig.pose.bones["hand.L"].tail
    towel.location = palm + Vector((0, -.025, -.018)) - towel.rotation_euler.to_matrix() @ centre
    return towel


def lamp(scene, location, power, size):
    light = bpy.data.lights.new("Soft light", "AREA")
    light.energy, light.shape, light.size = power, "DISK", size
    obj = bpy.data.objects.new(light.name, light)
    scene.collection.objects.link(obj)
    obj.location = location
    obj.rotation_euler = (Vector((0, 0, 1.25)) - obj.location).to_track_quat("-Z", "Y").to_euler()


def render():
    bpy.ops.wm.open_mainfile(filepath=str(SOURCE / "VillageLife/StationWorker.blend"))
    scene = bpy.context.scene
    scene.render.engine = "CYCLES"
    scene.cycles.samples = 12
    scene.cycles.seed = 19
    scene.render.film_transparent = True
    scene.render.resolution_percentage = 100
    scene.render.pixel_aspect_x = 1.20
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGBA"
    scene.view_settings.view_transform = "Standard"
    scene.view_settings.look = "None"
    lamp(scene, (-2, -3, 4), 150, 3)
    lamp(scene, (2, -.8, 2.5), 70, 3)
    lamp(scene, (0, 2.5, 3), 105, 2)
    cam = bpy.data.objects.new("Window view", bpy.data.cameras.new("Window view"))
    scene.collection.objects.link(cam)
    cam.data.type = "ORTHO"
    scene.camera = cam
    rig = bpy.data.objects["RIG_Player"]
    with bpy.data.libraries.load(str(CAST)) as (_, load):
        load.actions = ["CafeAttendantWipe", "CafeManIdle"]
    model = json.loads((RESIDENTS / "StationWorker.json").read_text())
    material = actor_material()
    atlas = read_rgba(ATLAS)
    assert atlas.shape == (256, 928, 4)
    atlas[:, :768] = 0
    # Bounds correspond to the three window samples in StartMenuBarLife.hlsl.
    figures = [
        ((2, 2, 252, 252), "CafeAttendantWipe", 57, .65, .48, "face-03", "brunette",
         ("shirt.work", "outerwear.work", "trousers.work", "boots.work", "apron.work")),
        ((258, 2, 252, 252), "CafeManIdle", 42, -1.18, .54, "face-02", "brunette",
         ("shirt.everyday", "outerwear.everyday", "trousers.everyday", "boots.everyday", "headwear.everyday")),
        ((514, 2, 252, 252), "CafeManIdle", 18, 1.30, .45, "face-04", "gray",
         ("shirt.warm", "outerwear.cardigan", "trousers.work", "boots.everyday")),
    ]
    with tempfile.TemporaryDirectory() as folder:
        for index, (rect, action, frame, angle, head_x, face, hair, outfit) in enumerate(figures):
            set_look(model, material, outfit, face, hair)
            anim = rig.animation_data_create()
            anim.action = bpy.data.actions[action]
            anim.action_slot = anim.action.slots[0]
            scene.frame_set(frame)
            if index == 0:
                # The cafe clip carries a pot in its free hand. The barman only has the towel.
                sample = {b.name: b.matrix_basis.copy() for b in rig.pose.bones}
                anim.action = None
                for name, basis in sample.items():
                    rig.pose.bones[name].matrix_basis = basis
                pedestrian.apply_pose(rig, {name: pose for name, pose in pedestrian.CITIZEN_HANGING_ARMS.items()
                                            if name.endswith(".R")})
            towel = towel_at_hand(rig) if index == 0 else None
            x, y, width, height = rect
            camera_dir = Vector((np.sin(angle), -np.cos(angle), .09)).normalized()
            orientation = (-camera_dir).to_track_quat("-Z", "Y")
            right, up = orientation @ Vector((1, 0, 0)), orientation @ Vector((0, 1, 0))
            head = bpy.data.objects["GEO_Head"].evaluated_get(bpy.context.evaluated_depsgraph_get())
            points = [head.matrix_world @ v.co for v in head.data.vertices]
            centre = sum(points, Vector()) / len(points)
            vertical_span = .83
            horizontal_span = vertical_span * scene.render.pixel_aspect_x * width / height
            focus = centre + up * (max((p - centre).dot(up) for p in points) + .045 - vertical_span / 2)
            focus -= right * ((head_x - .5) * horizontal_span)
            cam.location, cam.rotation_euler = focus + camera_dir * 4, orientation.to_euler()
            cam.data.ortho_scale = horizontal_span
            scene.render.resolution_x, scene.render.resolution_y = width, height
            path = Path(folder) / f"{index}.png"
            scene.render.filepath = str(path)
            bpy.ops.render.render(write_still=True)
            atlas[256-y-height:256-y, x:x+width] = read_rgba(path)
            if towel:
                bpy.data.objects.remove(towel, do_unlink=True)
        out = bpy.data.images.new("Title cast", width=928, height=256, alpha=True)
        out.colorspace_settings.name = "Non-Color"
        out.alpha_mode = "CHANNEL_PACKED"
        out.pixels.foreach_set(atlas.ravel())
        staged = Path(folder) / ATLAS.name
        out.filepath_raw = str(staged)
        out.file_format = "PNG"
        out.save()
        if not np.array_equal(read_rgba(staged)[:, 768:], atlas[:, 768:]):
            raise ValueError("Packing the window figures changed the bench illustration.")
        publish_files([(staged, ATLAS)])


if __name__ == "__main__":
    render()
