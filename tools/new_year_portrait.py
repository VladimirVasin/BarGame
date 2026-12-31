"""Film guest. Sculpt and paint in the same coordinates as the city women's speech rig."""

import math

import numpy as np


def head(self, woman):
    from mathutils import Vector

    can = woman.cannery
    can.WomanBuilder.head(self, with_hair=False)
    self.shell("GEO_Scalp", ((1.712, .054, .059, -.014), *woman.SCALP_ROWS[-3:]),
               "head", "skin", role="body")

    # Preserve the boundary and the UV rows of the facial chart. Extra columns
    # between the eyes allow a narrower bridge and a rounded, distinct nose tip.
    self.remove_part(can.FACE_NAME)
    points, quads = [], []
    columns = 17
    for row, (z, rx, ry, cy) in enumerate(can.HEAD_ROWS):
        for i in range(columns):
            a = math.radians(-68 + 136*i/(columns-1))
            x, y = rx*math.sin(a), cy - ry*math.cos(a)
            front = math.sin(math.pi*i/(columns-1)) ** 2

            def plane(u, v, w, h, x=x, z=z):
                return math.exp(-((abs(x)-u)/w)**2 - ((z-v)/h)**2)

            cheek = plane(.049, 1.571, .031, .036)
            x *= 1 + .079*front*cheek
            y -= front*(.012*cheek + .012*plane(0, 1.513, .049, .032)
                        + .011*plane(0, 1.595, .011, .032) + .021*plane(0, 1.566, .016, .015)
                        - .004*plane(.035, 1.603, .021, .013))
            points.append((x, y, z))
            if i and row:
                j = len(points)-1
                quads.append((j-columns-1, j-columns, j, j-1))
    face = self.add(can.FACE_NAME, (points, quads), "head", "white", "facial_atlas")
    face["bp_face_atlas_renderer"] = True
    face["bp_uv_contract"] = "local_0_1_runtime_cell_scale_offset"
    mesh = face.data
    uv = mesh.uv_layers.new(name="UVMap")
    for loop in mesh.loops:
        row, column = divmod(loop.vertex_index, columns)
        uv.data[loop.index].uv = column/(columns-1), row/(len(can.HEAD_ROWS)-1)

    # A small amount of real relief survives the stage wash, while both
    # temples still share exactly the analytic normals of GEO_Head.
    for polygon in mesh.polygons:
        polygon.use_smooth = True
    mesh.update()
    normals = []
    for vertex, (x, y, z) in zip(mesh.vertices, points):
        radial = Vector((x/.09, (y+.014)/.10, (z-1.61)/.13)).normalized()
        blend = .61 * math.sin(math.pi*(vertex.index % columns)/(columns-1))**2
        normals.append(radial.lerp(vertex.normal, blend).normalized())
    mesh.normals_split_custom_set_from_vertices(normals)


def _join(parts):
    vertices, polygons = [], []
    for points, faces in parts:
        polygons.extend(tuple(i+len(vertices) for i in poly) for poly in faces)
        vertices.extend(points)
    return vertices, polygons


def hair(self, woman):
    # The same skull envelope as the engraver. Lift the front edge into a
    # shallow part, leaving the brows and both earlobes exposed.
    crown, polygons = self.bob_cap()
    for i, (x, y, z) in enumerate(crown):
        front = woman.smoothstep((-y-.025)/.063)
        lift = .019 * front * woman.smoothstep((1.715-z)/.055)
        crown[i] = x, y, z + lift
    self.add("Roots", (crown, polygons), "head", "hair")
    locks = {"HairChestnut": [], "HairShadow": [], "HairGold": []}
    # Closed locks arch over the back of the cranium and turn out slightly
    # where the straight lengths brush the back of the collar.
    for i in range(13):
        angle = 1.60 + (math.tau-3.20)*i/12
        s, c = math.sin(angle), -math.cos(angle)
        tip = 1.404 + .015*math.cos(4.68*i) + .018*abs(s)
        path = [
            (.071*s, .077*c-.012, 1.681),
            (.094*s, .103*c+.010, 1.626),
            (.087*s, .092*c+.034, 1.547),
            (.086*s, .088*c+.037, 1.475),
            (.104*s, .087*c+.041, tip+.015),
            (.111*s, .090*c+.044, tip),
        ]
        key = ("HairChestnut", "HairShadow", "HairChestnut", "HairChestnut")[i % 4]
        locks[key].append(self.tube_path(path, (.018, .026, .030, .026, .021, .006), 5))
        if i % 3 == 0:
            accent = [(x+d*s, y+d*c, z) for (x, y, z), d in zip(path[1:], (.012, .016, .014, .012, .003))]
            locks["HairGold"].append(self.tube_path(accent, (.003, .007, .006, .004, .001), 4))
    hoops = []
    for sign in (-1, 1):
        # Sweep from the part over the ear. The shorter side tucks farther back.
        for i, key in enumerate(("HairChestnut", "HairGold", "HairChestnut")):
            path = [
                (.011, -.081 + .012*i, 1.704+.003*i),
                (.011+.048*sign, -.089+.010*i, 1.674+.007*i),
                (.087*sign, -.061+.008*i, 1.635+.005*i),
                (.097*sign, -.031+.008*i, 1.612+.008*i),
                (.100*sign, .016, 1.594+.005*i),
                (.095*sign, .032, 1.522+.017*i),
            ]
            locks[key].append(self.tube_path(path, (.006, .015, .015, .010, .012, .002), 5))
        # A thick oval earring, with its top loop passing through the lobe.
        ring = []
        for i in range(13):
            a = math.tau*i/12
            ring.append((sign*(.095+.008*math.cos(a)), -.019+.007*math.cos(a),
                         1.557+.013*math.sin(a)))
        hoops.append(self.tube_path(ring, [.0034]*13, 5, ellipticity=[1.]*13))
    for key, pieces in locks.items():
        self.add(key, _join(pieces), "head", "hair")
    self.add("Hoops", _join(hoops), "head", "buckle")


def faces(can, skin):
    """Five expression rows of six phonemes, plus two quiet smiles, packed eight across."""
    canvas = can.PixelCanvas(512, 256)
    sheet = np.frombuffer(canvas.pixels, np.uint8).reshape(256, 512, 4)
    # Coordinates in one 64px tile. Resolve the lashes and single-pixel lip
    # corners at triple resolution before handing the pixels to the atlas.
    y, u = (np.indices((192, 192))+.5)/3
    u -= 32
    x = abs(u)

    def spot(cx, cy, w, h):
        return np.exp(-((x-cx)/w)**2 - ((y-cy)/h)**2)

    rgba = (*skin, 36) if len(skin) == 3 else skin
    base = np.broadcast_to(np.array(rgba, float), (192, 192, 4)).copy()
    skin_rgb = base[..., :3]
    skin_rgb += spot(14, 38, 7, 5)[..., None] * (12, -18, -13)
    skin_rgb += spot(10, 29, 8, 4)[..., None] * (-30, -29, -22)
    skin_rgb += spot(9, 33, 6, 2)[..., None] * (-13, -15, -11)
    skin_rgb += spot(0, 37, 2, 6)[..., None] * (12, 13, 11)
    skin_rgb += spot(3, 38, 1.4, 4)[..., None] * (-21, -17, -11)
    skin_rgb += spot(0, 42, 4, 1.1)[..., None] * (-42, -37, -29)
    skin_rgb += spot(0, 53, 7, 1.7)[..., None] * (-19, -19, -15)
    skin_rgb[spot(2.6, 41.4, 1.2, .7) > .42] = (130, 78, 66)
    for cell in range(32):
        expr, mouth = divmod(cell if cell < 30 else 0, 6)
        tile = base.copy()
        rgb = tile[..., :3]
        # Ash brown brows with a high outer arch. Lift one for the double take.
        brow = 23.4 - 1.48*np.exp(-((x-14)/5.4)**2)
        brow -= 2.2*(expr == 3) + (expr == 4)*np.where(u < 0, 2.3, -.7)
        rgb[(x > 4.7) & (x < 19.7) & (abs(y-brow) < 1.17-.042*(x-5))] = (134, 91, 65)
        d = (x-10.6)/6.1
        lid = (1, .47, 0, 1.16, .82)[expr]
        arch = 1-d*d
        lower = 30.5 - .42*d + 1.62*arch
        upper = lower - lid*5.05*arch
        eye = (abs(d) < 1) & (y < lower) & (y > upper)
        rgb[eye] = (238, 222, 206)
        iris = (x-10.2)**2 + (y-29.45)**2
        rgb[eye & (iris < 7.7)] = (49, 60, 62)
        rgb[eye & (iris < 5.1)] = (88, 121, 127)
        rgb[eye & (iris < 2.3)] = (34, 29, 31)
        rgb[eye & ((x-10.2+.85*np.sign(u))**2+(y-28.8)**2 < .70)] = (255, 246, 227)
        rgb[(abs(d) < 1.04) & (abs(y-upper) < .60)] = (83, 52, 43)
        # The unequal smile corners stay in place between syllables.
        width = (10.5, 9, 9.3, 5.7, 11.5, 10.8)[mouth]
        gap = (.38, .94, 2.48, 2.75, 1.53, 1.23)[mouth]
        corner = (x/width)**2
        smile = 1.85 + .62*np.sign(u) + .83*(cell == 31) - .87*(cell == 30)
        seam = 48.7 - smile*corner*(.39 if mouth == 3 else 1)
        profile = np.maximum(0, 1-corner)**.68
        top = (gap+1.06+.46*np.exp(-((x-2.7)/2)**2))*profile
        bottom = (gap+1.68)*profile
        rgb[(y > seam-top) & (y < seam+bottom)] = (177, 91, 86)
        rgb[(x < width) & (abs(y-seam) < gap*profile+.22)] = (95, 46, 42)
        if mouth in (2, 4, 5):
            rgb[(x < .79*width) & (y > seam-gap*profile) & (y < seam+.1)] = (237, 213, 186)
        rgb += spot(width+.4, 48.7-smile, 1.1, 1.4)[..., None] * (-42, -37, -27)
        ox, oy = 64*(cell % 8), 64*(cell // 8)
        sheet[oy:oy+64, ox:ox+64] = tile.reshape(64, 3, 64, 3, 4).mean(axis=(1, 3)).clip(0, 255)
    return canvas.png_bytes()
