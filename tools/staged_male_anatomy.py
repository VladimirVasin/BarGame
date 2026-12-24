"""Bind-metre tailoring and heads for individual men on the NPC V2 rigs."""
import math

import npc_detail_geometry as detail
from mathutils import Vector
from player_anatomy import bell


def fit_cloth(point, scale=1., padding=1.):
    """One displacement field for the body, cut panels and sewn details.

    Garment ease attenuates muscle definition. The belt and base of the
    collar, both used by existing actions, remain at their authored height.
    """
    x, y, z = point / scale
    u = abs(x)
    if y < 0:
        # Paired pectorals, a recessed sternum and a fold below the ribs.
        y -= padding * .010 * bell(u, .091, .060) * bell(z, 1.30 + .08*u, .060)
        y += padding * .004 * bell(u, 0., .027) * bell(z, 1.30, .060)
        y += .004 * bell(z, 1.229 - .11*u, .023) * bell(u, .082, .060)
        y -= .003 * bell(z, 1.096 + .17*x, .023) * bell(u, .07, .093)
    else:
        y += .006 * bell(u, .090, .056) * bell(z, 1.32, .095)
    z -= .018 * min(1., max(0., (z-1.30)/.075)) * bell(u, .212, .056) * bell(z, 1.413, .070)
    return Vector((x, y, z)) * scale


def fit_coat(result, padding=1.):
    for part in result.parts:
        if part.bone not in ("chest", "spine", "upper_arm.L", "upper_arm.R"):
            continue
        obj = part.obj
        for vertex in obj.data.vertices:
            vertex.co = fit_cloth(vertex.co + obj.location, padding=padding) - obj.location
        obj.data.update()


def mapped_face(rows, mapping):
    """Adapt shared lip, eyelid and nose loops to the character's bind frame."""
    import default_male_face as face
    (vertices, polygons), uvs, deltas = face.build(rows)
    uvs = face.flat_uv(uvs)
    basis = [mapping(Vector(point)) for point in vertices]
    keys = {}
    for name in face.NAMES[:7]:
        keys[name] = [mapping(Vector(v)+delta) - bind
                      for v, delta, bind in zip(vertices, deltas[name], basis, strict=True)]
    return (basis, polygons), uvs, keys


def fitted_head(result, *, fisherman):
    """One boundary across the rear cranium and the expression patch."""
    import bpy
    import default_male_face as face
    bpy.context.view_layer.update()
    parts = {p.obj.name: p.obj for p in result.parts}
    skin, rear = parts["GEO_FaceSurface"], parts["GEO_Head"]

    def fit(p):
        if fisherman:
            # The old hood narrows forward above the brow. Tuck the
            # crown into the hood without changing his eye or pipe position.
            crown = min(1., max(0., (p.z - 1.645)/.056))
            jaw = max(0., (1.525-p.z)/.060)
            brow = bell(abs(p.x),.038,.024)*bell(p.z,1.632,.009)
            cheek = bell(abs(p.x),.049,.021)*bell(p.z,1.589,.011)
            nose = bell(p.x,0.,.016)*bell(p.z,1.567,.019)
            return Vector((p.x*(.82-.19*crown+.045*jaw),
                           p.y*.81-.006+.015*crown-.004*brow-.003*cheek-.006*nose,
                           1.5766 + (p.z-1.5375)*.855-.017*crown-.015*jaw-.002*brow))
        return Vector((p.x*.92, p.y*.86-.005, 1.54 + (p.z-1.5375)*.85))

    geometry, uvs, keys = mapped_face(face.ROWS, fit)
    if fisherman:
        # Clamp the mouthpiece between the lips. Speech opens the free corner.
        for name in ("Face.Open", "Face.Round", "Face.Wide", "Face.Teeth"):
            for point, delta in zip(geometry[0], keys[name], strict=True):
                free = min(1., max(0., (abs(point.x-.00688)-.007)/.010))
                delta *= free*free*(3-2*free)
    detail.replace_mesh(skin, geometry)
    face.bind(skin, uvs, keys, tile=(0,0,1,1) if fisherman else (.75,0,.25,.25))
    close_skull(skin, rear, fit)


def close_skull(skin, rear, fit):
    import default_male_face as face
    angles = [math.radians(72+i*216/14) for i in range(15)]
    points = [fit(Vector((rx*math.sin(a), cy-ry*math.cos(a), z))) for z,rx,ry,cy in face.ROWS for a in angles]
    polygons = [(i,i+1,i+16,i+15) for i in range((len(face.ROWS)-1)*15) if i%15<14]
    detail.replace_mesh(rear, (points, polygons))
    for obj in (skin, rear):
        for polygon in obj.data.polygons:
            polygon.use_smooth = True

def preview_sculpt(obj, index):
    """Use the same solid polygon colours as the runtime 12-colour palette."""
    import bpy
    import default_male_face as face
    from atlas_kit import PixelCanvas
    canvas = PixelCanvas(12, 1)
    skin = ((180,154,132), (189,164,140), (186,156,133), (169,141,121), (161,133,113), (171,145,128))[index]
    hair = ((145,127,108), None, (94,79,62), None, (162,161,158), (81,74,61))[index]
    face.palette(canvas,0,0,12,index,skin,hair)
    image = bpy.data.images.new("SculptSwatches",width=12,height=1)
    image.pixels[:] = [v / 255 for v in canvas.pixels]
    material = bpy.data.materials.new("MAT_SculptPreview")
    material.use_nodes = True
    nodes, links = material.node_tree.nodes, material.node_tree.links
    tex = nodes.new("ShaderNodeTexImage")
    tex.image = image
    tex.interpolation = "Closest"
    shader = next(n for n in nodes if n.type=="BSDF_PRINCIPLED")
    shader.inputs["Roughness"].default_value = .9
    links.new(tex.outputs["Color"], shader.inputs["Base Color"])
    obj.data.materials.clear()
    obj.data.materials.append(material)
    return material
