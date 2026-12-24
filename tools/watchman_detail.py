"""Sculpt and padded work clothes of the gate watchman, in V2 bind metres."""
import math

import bpy
import default_male_face as face
import npc_detail_geometry as geo
import staged_male_anatomy as anatomy
from mathutils import Vector
from mathutils.bvhtree import BVHTree
from mathutils.geometry import barycentric_transform
from player_anatomy import bell


def fit(p):
    x, y, z = p
    a = abs(x)
    # A lean jaw, pronounced cheekbones and long nose. Keep both eyelid
    # rims in the same field so that a full blink still closes the slit.
    h = 1.538 + (z - 1.5375)*.89
    if y < -.045:
        y += .004*bell(a, .021+(1.563-z)*.48, .004)*bell(z, 1.544, .023)
        y += .006*bell(a, .053, .016)*bell(z, 1.546, .021)
        y -= .008*bell(a, 0., .014)*bell(z, 1.573, .024)
        y -= .006*bell(a, .038, .020)*bell(z, 1.601, .005)
        y += .003*bell(a, .039, .021)*bell(z, 1.590, .005)
        h -= .004*bell(a, 0., .013)*bell(z, 1.565, .009)
        h -= .003*bell(a, .039, .018)*bell(z, 1.602, .004)
        h -= (z-1.612)*.33*bell(a, .038, .030)*bell(z, 1.612, .013)
        y -= .003*bell(a, .034, .022)*bell(z, 1.632, .006)
        h += (.010 if x < 0 else -.002)*bell(a, .040, .026)*bell(z, 1.634, .013)
        h += (.008 if x > 0 else -.002)*bell(a, .031, .016)*bell(z, 1.538, .019)
    return Vector((x*.835, y*.86-.009, h))


def whiskers(geometry, uvs, keys):
    """Root each tuft on a cheek or upper lip triangle. Carry the same
    barycentric contact through all speech shapes, including rounded lips.
    """
    points, polygons = geometry
    tris = [(f[0], f[i], f[i+1]) for f in polygons for i in range(1, len(f)-1)]
    tree = BVHTree.FromPolygons(points, tris, all_triangles=True)

    def lock(x, z, offsets):
        root, _, index, _ = tree.ray_cast((x, -.25, z), (0, 1, 0))
        if root is None:
            raise ValueError(f"Watchman whiskers miss skin at {x}, {z}")
        tri = tris[index]
        for delta in keys.values():
            d = barycentric_transform(root, *(points[i] for i in tri), *(delta[i] for i in tri))
            delta.extend([d]*len(offsets))
        points.extend(root + Vector(offset) for offset in offsets)

    def patch(*indices):
        polygons.append(indices)
        uvs.extend([(11.5/12, .9375)]*len(indices))

    # Two brushed wings, the left one following the raised corner.
    for side in (-1, 1):
        start = len(points)
        for j in range(11):
            t = j/10
            x = side*(.001+.037*t)
            z = 1.551 + .002*math.sin(t*math.pi) - (.008 if side > 0 else .016)*t*t
            w = .0050*(1 + .5*math.sin(t*math.pi) - .67*t**6)
            depth = .008 + .003*math.sin(t*math.pi) + .0009*(j%2)
            lock(x, z, [(0, .004, w), (0, -depth*.66, w), (0, -depth, 0),
                        (side*.003, -depth*.86, -w-.001*(j%2)), (0, .003, -w)])
            if j:
                for k in range(5):
                    a = start+(j-1)*5
                    b, c = a+k, a+(k+1)%5
                    f = (b, b+5, c+5, c)
                    patch(*(f[::-1] if side > 0 else f))
        for j in (0, 10):
            cap = list(range(start+j*5, start+j*5+5))
            patch(*(cap[::-1] if (side > 0) == (j == 0) else cap))

    for i in range(240):
        x = -.053+.106*((i*.618034+.056*math.sin(i*4.431))%1)
        z = 1.489+.067*((i*.414214+.046*math.cos(i*2.825))%1)
        if abs(x) > .032+.5*(z-1.489) or (abs(x) < .032 and z > 1.521):
            continue
        n = len(points)
        lock(x, z, [(-.00065, -.00045-x*.015, 0), (0, -.0019, -.0019), (.00065, -.00045+x*.015, 0)])
        polygons.append((n, n+1, n+2))
        uvs.extend([(4.5/12, .9375)]*3)


def cap(put):
    # Eight panels with a slight droop over one ear. Visor raised clear
    # of the eyebrow, rolled under at the perimeter.
    crown = geo.shell(((1.650,.101,.104,-.01), (1.666,.134,.137,-.012),
                       (1.680,.143,.154,-.015), (1.696,.141,.148,-.01),
                       (1.717,.112,.116,.002), (1.737,.061,.067,.005),
                       (1.743,.017,.021,.006)), 32, .019)
    for p in crown[0]:
        p.z += (.073*p.x-.039*p.y)*min(1., (1.743-p.z)/.05)
    put("CLO_CapDome", crown, "watch_cap", role="signature_silhouette")
    band = geo.shell(((1.619,.090,.096,-.012), (1.625,.096,.100,-.012),
                      (1.651,.102,.109,-.013), (1.669,.110,.118,-.014)), 24)
    for p in band[0]:
        p.z += -.26*p.y + .035*p.x
    put("CLO_CapBand", band, "watch_coat_dark")
    put("CLO_CapCrown", geo.shell(((1.740,.012,.012,.006), (1.746,.014,.014,.006),
                                   (1.750,.009,.009,.006)), 12), "watch_cap")
    rings = []
    for i in range(-10, 11):
        t = i/10
        y = -.193+.109*t*t
        z = 1.669-.025*t*t+.006*t
        rings.append([(.099*t, y+v*(.119-.095*t*t), z+w-.013*v)
                      for v,w in ((0,0),(.02,.004),(.42,.008),(1,.005),(1,-.006),(.4,-.004),(.02,-.003))])
    put("CLO_CapVisor", geo.loft(rings), "watch_cap", role="signature_silhouette")


def build(builder, api):
    result = builder.result
    bpy.context.view_layer.update()
    parts = {p.obj.name:p.obj for p in result.parts}

    def put(name, geometry, colour, bone="head", role="clothing", smooth=True):
        obj = parts.get(name)
        if obj is None:
            obj = builder.add_part(name, ([], []), bone, role, colour)
            obj.matrix_world.translation = obj.location
        geo.replace_mesh(obj, geometry)
        for poly in obj.data.polygons:
            poly.use_smooth = smooth and len(poly.vertices) <= 4
        return obj

    geometry, uvs, keys = anatomy.mapped_face(face.ROWS, fit)
    # Silver brow hairs keep the asymmetric arch through the frown.
    uvs = [(11.5/12, v) if round(u*12-.5) == 4 else (u, v) for u, v in uvs]
    whiskers(geometry, uvs, keys)
    skin = put("GEO_FaceSurface", geometry, "watch_sculpt", role="facial_sculpt")
    # Unity can discard corners when triangulating the small lip and
    # whisker polygons. Freeze Blender's diagonals before binding the keys.
    triangles = skin.data.loop_triangles
    uvs = [uvs[i] for tri in triangles for i in tri.loops]
    geo.replace_mesh(skin, (geometry[0], [tuple(tri.vertices) for tri in triangles]))
    face.bind(skin, uvs, keys)
    anatomy.close_skull(skin, parts["GEO_Head"], fit)
    put("GEO_Neck", geo.shell(((1.39,.066,.064,-.012), (1.444,.062,.061,-.014),
                               (1.480,.054,.053,-.015), (1.501,.059,.060,-.016),
                               (1.528,.064,.065,-.018)), 16), "skin")
    cap(put)
    coat(put, result, api)
    limbs(put, api)
    for side, sign in (("L",1), ("R",-1)):
        ear = geo.shell(((1.552,.005,.007,-.014),(1.565,.010,.014,-.015),
                         (1.591,.014,.020,-.011),(1.609,.012,.016,-.006),
                         (1.615,.006,.010,-.004)), 12)
        for p in ear[0]:
            p.x += sign*(.082+.15*(p.z-1.575))
        put("GEO_Ear."+side, ear, "skin")
        hair = geo.shell(((1.583,.004,.010,-.029),(1.611,.008,.018,-.028),
                          (1.640,.011,.037,-.011),(1.663,.008,.039,-.008)), 12, .12)
        for p in hair[0]:
            p.x += sign*.081
        put("ACC_Temple."+side, hair, "watch_grey", role="face_detail")


def coat(put, result, api):
    import character_joint_surfaces as joints

    def cloth(name, shape, colour, smooth=True):
        obj = put(name, shape, colour, "chest", smooth=smooth)
        # The stitches, placket and fasteners share their panel's skinning.
        for v in obj.data.vertices:
            z = (obj.matrix_world @ v.co).z
            chest = joints._smooth((z-1.12)/.18)
            pelvis = joints._smooth((1.08-z)/.21)
            joints._assign(obj, v.index, {"pelvis":pelvis, "spine":1.-chest-pelvis, "chest":chest})
        obj["bp_joint_surface"] = joints.CONTRACT

    # Replace the boxy midsection with one hem-to-shoulder padded shell.
    for part in list(result.parts):
        if part.obj.name in ("CLO_Waist", "CLO_Seat"):
            result.parts.remove(part)
            bpy.data.objects.remove(part.obj, do_unlink=True)

    def section(z, extra):
        w = .207+.011*bell(z,.904,.092)+.016*bell(z,1.334,.081)
        d = .136+.010*bell(z,1.1,.11)
        return (z, w+extra, d+extra, -.008*bell(z,1.13,.12))

    rows = [section(.821,-.004),section(.833,.004)]
    for i in range(6):
        z = .903+.092*i
        rows.extend([section(z-.036,.009),section(z-.010,.004),section(z,-.002),section(z+.010,.004)])
    rows.extend([(1.407,.210,.133,0),(1.432,.170,.112,0),(1.449,.093,.086,-.008),
                 (1.452,.066,.063,-.012)])
    padded = geo.shell(rows, 28, .009, 7)
    for p in padded[0]:
        p.z -= .018*bell(abs(p.x), .215, .057)*bell(p.z, 1.431, .050)
        p.z += .005*math.sin(21*p.x+8*p.z)
    cloth("CLO_Chest", padded, "watch_coat")
    # Narrow front overlap and a row of dull horn buttons.
    def strip(z, d, cy):
        y = cy-d
        return [(-.005,y-.004,z),(.061,y+.001,z),(.065,y+.005,z),(.061,y+.020,z),(-.005,y+.020,z)]
    cloth("ACC_Placket", geo.loft([strip(z,d,cy) for z,w,d,cy in rows[1:-5]]), "watch_coat_dark")
    buttons = []
    for z,w,d,cy in rows[2:-4:4]:
        buttons.append(geo.segment((.034,cy-d,z),(.034,cy-d-.013,z),
                                  ((0,.009,1),(.65,.012,1),(1,.009,1)),10))
    cloth("ACC_CoatButtons", api.combine_geometry(*buttons), "button")
    put("CLO_Collar", geo.shell(((1.383,.135,.116,-.01),(1.419,.130,.107,-.009),
                                 (1.460,.102,.097,-.006),(1.472,.088,.089,-.006),
                                 (1.457,.067,.065,-.009)),20), "watch_coat_dark", "chest")
    shirt = geo.shell(((1.355,.004,.006,-.151),(1.407,.040,.010,-.139),
                       (1.441,.039,.012,-.113),(1.451,.036,.008,-.091)),12)
    put("ACC_ShirtV", shirt, "watch_shirt", "chest")
    for side, sign in (("L",1),("R",-1)):
        lapel = []
        for x,y,z,w in ((.040,-.155,1.339,.005),(.058,-.157,1.377,.033),
                        (.071,-.138,1.413,.046),(.067,-.096,1.458,.025)):
            lapel.append([(sign*(x+w*t),y+t*.014*w/.06+offset,z)
                          for t,offset in ((-1,0),(-.3,-.004),(1,0),(1,.034),(-1,.036))])
        put("CLO_Lapel."+side,geo.loft(lapel),"watch_coat_dark","chest")
        pocket = []
        for z,w in ((.921,.034),(.935,.050),(1.028,.051),(1.041,.052)):
            front = [(sign*x, -.164+.083*(x/.205)**2,z+.016*t)
                     for t in (-1,-.5,0,.5,1) for x in [.122+w*t]]
            pocket.append(front+[(x,y+.024,h) for x,y,h in reversed(front)])
        cloth("CLO_Pocket."+side,geo.loft(pocket),"watch_coat")
        welt = [[(x,y-.004,z+.003) for x,y,z in row] for row in pocket[-2:]]
        cloth("CLO_Welt."+side,geo.loft(welt),"watch_coat_dark",False)


def limbs(put, api):
    for side, sign in (("L",1),("R",-1)):
        arm, forearm, hand, thigh, shin = [api.BONE_BY_NAME[n+"."+side]
                                          for n in ("upper_arm","forearm","hand","thigh","shin")]

        def sleeve(bone, name, profile, colour="watch_coat", side=side):
            put(name+"."+side, geo.segment(bone.head, bone.tail, profile, 12),
                colour, bone.name)

        sleeve(arm, "CLO_SleeveUpper", ((-.05,.025,.53),(.03,.057,.53),(.14,.073,.67),
                                        (.29,.080,.88),(.48,.078,.94),(.71,.075,.91),
                                        (.80,.068,.91),(.91,.072,.92),(1,.065,.95)))
        sleeve(forearm, "CLO_SleeveLower", ((0,.065,.95),(.15,.073,.96),(.23,.067,.94),
                                             (.45,.071,.96),(.72,.061,.94),(.78,.062,.9),
                                             (.87,.047,.93),(.98,.043,1)))
        sleeve(forearm, "CLO_Cuff", ((.84,.059,.98),(.87,.059,.98),(.98,.047,1),(1,.041,1)),
               "watch_coat_dark")
        fingers = geo.hand(hand.head, hand.tail, side, 1.37)
        put("GEO_Hand."+side,api.combine_geometry(*(f for name,f in fingers.items() if name != "thumb")), "skin")
        put("GEO_Thumb."+side,fingers["thumb"], "skin")
        sleeve(thigh,"CLO_Thigh", ((0,.095,.95),(.29,.101,.93),(.58,.09,.93),
                                     (.72,.081,.91),(.83,.086,.91),(.96,.073,.9),(1,.072,.89)), "watch_trousers")
        sleeve(shin,"CLO_Shin", ((0,.072,.89),(.12,.078,.89),(.29,.079,.89),
                                  (.65,.066,.89),(.78,.062,.91),(.85,.067,.88),(.93,.061,.9),
                                  (1,.060,.89)), "shoe")
        sleeve(shin,"CLO_BootRim", ((.043,.075,.92),(.06,.081,.91),(.13,.081,.91),(.15,.077,.91)),
               "shoe")
        for sole in (False,True):
            stations = ((-.225,.035,.057),(-.21,.059,.077),(-.164,.067,.083),
                        (-.109,.064,.094),(-.048,.059,.144),(.015,.059,.141),(.044,.048,.1))
            sections = []
            for y,w,h in stations:
                low, high = (0.,.026) if sole else (.016,h)
                sections.append([(sign*.096+w*x,y,low+t*(high-low))
                                 for x,t in ((-.90,0),(.90,0),(1,.2),(.97,.66),(.71,.94),
                                             (0,1),(-.71,.94),(-.97,.66),(-1,.2))])
            put(("GEO_BootSole." if sole else "GEO_Boot.")+side,
                geo.loft(sections), "shoe", "foot."+side, smooth=not sole)
