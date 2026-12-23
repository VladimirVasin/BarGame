"""Measured Hero V2 body, independent workwear and collar-length hair.

Only geometry/weights/metadata live here. The production generator continues to
own the original skeleton, action bank, export and expression atlases.
"""
from __future__ import annotations

import math

import bpy
import character_joint_surfaces
from mathutils import Vector
from mathutils.bvhtree import BVHTree
import player_hand_frames
import player_hand_grip
import player_boots


HAND_SIZE_SCALE = 1.20
HAND_GIRTH_SCALE = .85


# Nine independent guides, packed into three skinned meshes. The first
# guide of each group preserves the socket names on older action clips.
HAIR_GUIDES = {
    "HairBack": (0, .151), "HairLeft": (81, .145), "HairRight": (-81, .142),
    "HairBack.L": (27, .161), "HairBack.R": (-27, .154),
    "HairLeft.Rear": (54, .159), "HairRight.Rear": (-54, .151),
    "HairLeft.Fore": (107, .118), "HairRight.Fore": (-107, .111),
}


def _guide_point(angle, length, t):
    # Follow the skull above the ear, then sweep back and taper at the neck.
    side = abs(angle)/107
    yaw = math.radians(angle*(1 - .13*t*t) + 2.6*math.sin(t*3.6+angle*.076)*t)
    radial = .082 + .023*math.sin(min(1., t*1.8)*math.pi*.5) - .009*t**3
    return (math.sin(yaw)*radial, -.017 + math.cos(yaw)*radial + .008*t*t,
            1.678 + .006*side - length*t)


HAIR_PATHS = {name: tuple(_guide_point(a, length, i/3) for i in range(4))
              for name, (a, length) in HAIR_GUIDES.items()}
HAIR_BONES = tuple(prefix + suffix for prefix in HAIR_PATHS for suffix in (".00", ".01", ".02", ".Tip"))
BODY_COVERAGE = {
    "shirt": ("GEO_Torso",),
    "jacket": ("GEO_UpperArm.L", "GEO_UpperArm.R", "GEO_Forearm.L", "GEO_Forearm.R",
               "GEO_Shoulder.L", "GEO_Shoulder.R"),
    "trousers": ("GEO_Pelvis", "GEO_Thigh.L", "GEO_Thigh.R", "GEO_Shin.L", "GEO_Shin.R"),
    "boots": ("GEO_Foot.L", "GEO_Foot.R"),
    "belt": (),
}
CLOTHES_FROM_BODY = {
    "GEO_Torso": "CLO_ShirtBody", "GEO_Pelvis": "CLO_TrousersPelvis",
    **{f"GEO_{part}.{side}": f"CLO_Trousers{part}.{side}" for part in ("Thigh", "Shin") for side in ("L", "R")},
    "GEO_Foot.L": "CLO_Boot.L", "GEO_Foot.R": "CLO_Boot.R",
}
# Waist and upper ribcage remain lean; the chest now actually flares toward
# the unchanged shoulder joints. The last ring slopes into the neck.
BODY_TORSO_PROFILES = ((.878,.132,.070,.012),(.970,.133,.074,.010),
    (1.105,.145,.081,.004),(1.250,.172,.089,-.004),
    (1.350,.190,.091,-.008),(1.415,.193,.085,-.010))
PELVIS_PROFILES = ((.775,.109,.070,.013,0.),(.815,.145,.094,.018,.020),
    (.850,.151,.102,.017,.034),(.878,.148,.100,.014,.029),
    (.920,.140,.082,.012,.012),(.972,.124,.067,.010,0.))
PELVIS_SIDES=24
# Flat cloth panels hang from the yoke, draw in mildly at the waist, and
# open into a straight free hem. Rear ease is gradual, never a gluteal bump.
JACKET_PROFILES = ((.805,.191,.139,.017),(.895,.188,.136,.014),
    (.970,.181,.135,.010),(1.115,.188,.132,.002),(1.285,.204,.127,-.006),
    (1.360,.210,.123,-.010),(1.452,.204,.110,-.012),(1.477,.088,.071,-.014))


def hair_specs(builder, common):
    result = []
    for prefix, path in HAIR_PATHS.items():
        for i in range(3):
            result.append(common.BoneSpec(prefix + f".{i:02}", builder.v(*path[i]), builder.v(*path[i + 1]),
                                          "head" if i == 0 else prefix + f".{i - 1:02}"))
        tip = Vector(path[-1]); end = tip + (tip - Vector(path[-2])).normalized() * .025
        result.append(common.BoneSpec(prefix + ".Tip", builder.v(*tip), builder.v(*end), prefix + ".02", deform=False))
    return result


def _replace_mesh(obj, geometry):
    vertices, faces = geometry
    old = obj.data
    materials = list(old.materials)
    mesh = bpy.data.meshes.new(obj.name + "_DetailedMesh")
    mesh.from_pydata([tuple(v - obj.location) for v in vertices], [], faces)
    mesh.update(calc_edges=True)
    for material in materials: mesh.materials.append(material)
    obj.data = mesh
    bpy.data.meshes.remove(old)
    # Vertices in a replaced mesh must acquire the object's preserved bone.
    for group in list(obj.vertex_groups): obj.vertex_groups.remove(group)
    group = obj.vertex_groups.new(name=obj["bp_bone"])
    group.add(range(len(mesh.vertices)), 1., "REPLACE")
    return obj


def _duplicate(builder, obj, name, slot):
    source = next(p for p in builder.result.parts if p.obj == obj)
    copy = obj.copy(); copy.data = obj.data.copy(); copy.name = name
    builder.result.collections["clothing"].objects.link(copy)
    copy["bp_role"] = "clothing"; copy["bp_wardrobe_slot"] = slot
    builder.result.parts.append(type(source)(copy, "clothing", source.bone, source.sprite_part, source.side))
    return copy


def _slot(name):
    if name.startswith("CLO_Belt"): return "belt"
    if name.startswith("CLO_Shirt"): return "shirt"
    if name.startswith("CLO_Trousers"): return "trousers"
    if name.startswith("CLO_Boot"): return "boots"
    return "jacket"


def _smooth(obj):
    for face in obj.data.polygons: face.use_smooth = len(face.vertices) == 4


def _solid_outline(points, depth):
    """Closed shallow panel, front outline clockwise when seen from -Y."""
    n = len(points)
    vertices = [Vector(p) for p in points] + [Vector(p) + Vector((0, depth, 0)) for p in points]
    faces = [tuple(reversed(range(n))), tuple(range(n, n * 2))]
    faces += [(i, (i + 1) % n, (i + 1) % n + n, i + n) for i in range(n)]
    # Outline authoring may be either handedness; make the closed volume outward.
    volume = sum(vertices[f[0]].dot(vertices[f[i]].cross(vertices[f[i+1]])) / 6
                 for f in faces for i in range(1, len(f)-1))
    if volume < 0: faces = [tuple(reversed(f)) for f in faces]
    return vertices, faces


def _closed_sections(sections):
    sides = len(sections[0])
    vertices = [point for section in sections for point in section]
    faces = [tuple(reversed(range(sides)))]
    faces.extend((a+j, a+(j+1)%sides, a+sides+(j+1)%sides, a+sides+j)
                 for a in range(0, len(vertices)-sides, sides) for j in range(sides))
    faces.append(tuple(range(len(vertices)-sides, len(vertices))))
    volume = sum(vertices[f[0]].dot(vertices[f[i]].cross(vertices[f[i+1]])) / 6
                 for f in faces for i in range(1, len(f)-1))
    return vertices, faces if volume > 0 else [tuple(reversed(f)) for f in faces]


def _jacket_part(builder, name, geometry, material):
    obj = builder.add_part(name, geometry, material, "clothing", "chest", "Body", "clothing")
    obj["bp_wardrobe_slot"] = "jacket"
    builder.skin_torso(obj)
    obj["bp_torso_weights"] = True
    return obj


def _m65_details(builder, shell):
    shell.data.calc_loop_triangles()
    surface = BVHTree.FromPolygons([v.co + shell.location for v in shell.data.vertices],
                                  [tuple(t.vertices) for t in shell.data.loop_triangles], all_triangles=True)

    def project(start, direction):
        point, _, _, _ = surface.ray_cast(builder.v(*start), Vector(direction))
        if point is None:
            raise ValueError(f"M-65 detail is outside the coat shell: {start}")
        return point

    for side, sign in (("L", 1), ("R", -1)):
        # Bellows are deeper low on the coat. Caps taper in toward the face;
        # backing rings are buried in the actual triangulated cloth shell.
        for label, x, z, w, h, depth in (("Chest", .109, 1.255, .097, .100, .014),
                                         ("Hip", .111, .955, .112, .129, .019)):
            x *= sign
            z += sign * (.003 if label == "Chest" else -.006)
            depth += (.002 if label == "Hip" and sign > 0 else 0.)
            outline = [(-w/2+.009, -h/2), (w/2-.009, -h/2), (w/2, -h/2+.009)]
            if label == "Chest":
                outline += [(w/2, h/2-.006), (w/2-.006, h/2), (-w/2+.006, h/2), (-w/2, h/2-.006)]
            else:
                outline += [(w/2, h/2), (-w/2, h/2)]
            outline.append((-w/2, -h/2+.009))
            slope = sign * (.045 if label == "Chest" else -.030)

            def front(dx, dz, lift):
                point = project((x+dx, -.32, z+dz+dx*slope), (0, 1, 0))
                point.y -= builder.d(lift + max(0., lift) * .19 * _bell(dx, 0., .022))
                return point

            pocket = _closed_sections([
                [front(dx*inset, dz*inset, lift + dz*.028) for dx, dz in outline]
                for inset, lift in ((1., -.0025), (1., depth-.005), (.91, depth))
            ])
            _jacket_part(builder, f"CLO_JacketPocket{label}.{side}", pocket, "Jacket")

            # The turned flap leaves the shell at its seam, overlaps the
            # pocket lip and wraps the two lower corners rather than floating.
            half = w/2+.005
            lower, upper = h/2-.035, h/2+.010
            flap = ((-half+.008, lower), (half-.008, lower), (half, lower+.008),
                    (half-.003, upper), (-half+.003, upper), (-half, lower+.008))
            flap_geometry = _closed_sections([
                [front(dx, dz, (depth+.005)*(upper-dz)/(upper-lower) + lift) for dx, dz in flap]
                for lift in (-.0035, .0015)
            ])
            # Press-stud under a cloth cap, sewn into the flap. Reuse its
            # material, weights and draw. Follow the flap slope at each point.
            cap = []
            for i in range(5):
                angle = math.tau*i/5.
                dx, dz = .007*math.sin(angle), lower+.014+.007*math.cos(angle)
                cap.append(front(dx,dz,(depth+.005)*(upper-dz)/(upper-lower)+.006))
            vertices, faces = flap_geometry
            stud, polygons = _solid_outline(cap, builder.d(.008))
            faces.extend(tuple(i+len(vertices) for i in face) for face in polygons)
            vertices.extend(stud)
            _jacket_part(builder, f"CLO_JacketFlap{label}.{side}", flap_geometry, "JacketEdge")

    # One open wrap with a turned top edge, thick enough to hold the folded
    # hood. It is continuous across the back and stands clear of the throat.
    collar_sections = []
    for j in range(17):
        angle = -math.pi/2+.44 + (math.tau-.88)*j/16
        height = 1.525 + .010*math.sin(angle) + .006*math.cos(angle) + .002*math.cos(3*angle)
        collar_sections.append([builder.v(rx*math.cos(angle), -.014+ry*math.sin(angle), z)
            for rx, ry, z in ((.088, .073, 1.472), (.081, .066, height),
                              (.070, .057, height-.002), (.079, .064, 1.470))])
    vertices, faces = _closed_sections(collar_sections)
    # Same pinned yoke field and facing material: no additional draw per tab.
    for sign in (1, -1):
        tab_points = ((.098, -.021), (.101, .004), (.169, .009), (.169, -.025))
        tab = _closed_sections([[project((x*sign, y, 1.56), (0, 0, -1)) + builder.v(0, 0, lift)
                                 for x, y in tab_points] for lift in (-.002, .004)])
        faces += [tuple(i+len(vertices) for i in face) for face in tab[1]]
        vertices += tab[0]
    collar = _jacket_part(builder, "CLO_JacketCollar", (vertices, faces), "JacketEdge")
    # Smooth the outer wrap between stations; retain the edge at the facing.
    for index in range(1, 65, 4):
        collar.data.polygons[index].use_smooth = True


def _bell(x, centre, width):
    return math.exp(-((x-centre)/width)**2)


def _canvas(x, z):
    """Depth behind the shoulder blades, inverted pleats and a drawn waist.
    Keep centre back and neckline on the measured bedding/hair envelopes.
    """
    u = abs(x)
    bias = .005 if x > 0 else -.005
    panel = character_joint_surfaces._smooth((.195-u)/.045)
    tension = _bell(z, 1.235 + .62*(u-.10) + bias, .039)
    pleat = .104 + .026*(z-1.10) + bias
    tuck = .014*_bell(u, pleat, .027) - .010*_bell(u, pleat-.042, .024)
    waist = 1.105 + .13*(u-.08) + bias
    cord = .011*_bell(z,waist+.034,.024) - .009*_bell(z,waist,.019)
    fall = .010*_bell(u, .067+.14*(1.04-z)+bias, .023) - .006*_bell(u,.135,.021)
    return panel * character_joint_surfaces._smooth(u/.052) * (
        tuck*_bell(z,1.245,.155) + .010*tension + cord + fall*_bell(z,.94,.16))


def _jacket_y(x,z,rx,ry,cy,back):
    """Shared panel cut for shell, constructed pockets and opening plackets."""
    shoulder=max(0.,min(1.,(z-1.360)/.117))
    exponent=(.65 if back else .78)*(1-shoulder)+shoulder
    section=math.sqrt(max(0.,1-(x/rx)**2))**exponent
    front_ease=1. if back else 1.-.10*character_joint_surfaces._smooth((z-1.0)/.2)
    # Long gravity folds live near the side panels, away from the throat.
    fold=.0028*math.exp(-((abs(x)-.155)/.017)**2)*(1-shoulder)
    if back:
        fold += _canvas(x,z)
    else:
        # Keep the edges at the placket, but let the side panel break at the cord.
        fold += min(1., abs(x)/.115)**3 * _bell(x*x, .014, .016) * (
            .008*_bell(z, 1.146-.24*abs(x), .031) - .007*_bell(z, 1.077, .024))
    return cy+(1 if back else -1)*(ry*front_ease*section+fold)


def _drape(x, z, column=0):
    # Same cut on the lining and both facings. The neck and the sleeve
    # aperture keep their station order as the shoulder seam slopes away.
    drop = .008 * _bell(z, 1.455, .043) * min(1., (abs(x)/.206)**2)
    hem = (.008*math.sin(22*x+.8) + .003*math.sin(43*x)) * _bell(z, .805, .084)
    # Keep both samples flanking each of the eight cloth controls pinned.
    distance = min(abs(column - i*24/7) for i in range(8))
    return z - drop + (hem if distance >= 1. else 0.)


def _open_jacket(builder, api, obj):
    profiles = api.subdivide_torso_profiles(JACKET_PROFILES)
    # Preserve the 25-column shell/lining pairing and the exact armhole indices.
    for z in (1.095, 1.142):
        a,b=next((a,b) for a,b in zip(profiles,profiles[1:]) if a[0]<z<b[0])
        profiles=sorted([*profiles, tuple(v+(w-v)*(z-a[0])/(b[0]-a[0]) for v,w in zip(a,b))])
    sides = 25; rings = len(profiles); vertices = []
    for inner in (False, True):
        for z,rx,ry,cy in profiles:
            gap = .24 + .20 * max(0., (z - 1.36) / .117)
            for j in range(sides):
                angle = -math.pi/2 + gap + (math.tau - 2*gap) * j/(sides-1)
                thickness = .004 if inner else 0.
                x=math.cos(angle)*(rx-thickness)
                vertices.append(builder.v(x,_jacket_y(x,z,rx-thickness,ry-thickness,cy,math.sin(angle)>0),_drape(x,z,j)))
    faces=[]; layer=rings*sides
    first=next(i for i,p in enumerate(profiles) if abs(p[0]-1.3225)<.00001)
    patches=((first,4),(first,17))
    for k in range(2):
        for row in range(rings-1):
            for j in range(sides-1):
                if any(r<=row<r+3 and c<=j<c+3 for r,c in patches):continue
                a=k*layer+row*sides+j
                f=(a,a+1,a+sides+1,a+sides)
                faces.append(tuple(reversed(f)) if k else f)
    for row in range(rings-1):
        a=row*sides; b=a+sides
        faces.append((a,b,b+layer,a+layer))
        a+=sides-1; b+=sides-1
        faces.append((a,a+layer,b+layer,b))
    for j in range(sides-1):
        a=j; faces.append((a,a+layer,a+layer+1,a+1))
        a=(rings-1)*sides+j; faces.append((a,a+1,a+layer+1,a+layer))
    armholes=[]
    for r,c in patches:
        ring=[r*sides+j for j in range(c,c+4)]
        ring += [i*sides+c+3 for i in range(r+1,r+4)]
        ring += [(r+3)*sides+j for j in range(c+2,c-1,-1)]
        ring += [i*sides+c for i in range(r+2,r,-1)]
        armholes.append(ring)
        faces.extend((a,b,b+layer,a+layer) for a,b in zip(ring,ring[1:]+ring[:1]))
    used=sorted({i for face in faces for i in face});mapping={old:new for new,old in enumerate(used)}
    _replace_mesh(obj,([vertices[i] for i in used],[tuple(mapping[i] for i in face) for face in faces]))
    obj["bp_jacket_outer_grid"]=[mapping.get(i,-1) for i in range(layer)]
    for side,ring in zip(("L","R"),armholes):
        obj["bp_jacket_armhole."+side]=[mapping[i] for i in ring]
        obj["bp_jacket_armhole_inner."+side]=[mapping[i+layer] for i in ring]
    api.assign_jacket_body_uv(obj); builder.skin_torso(obj); _smooth(obj)
    obj["bp_real_front_opening"] = True; obj["bp_shell_thickness_m"] = .004
    obj["bp_hem_half_width_m"] = JACKET_PROFILES[0][1]
    obj["bp_waist_half_width_m"] = JACKET_PROFILES[1][1]
    obj["bp_chest_half_width_m"] = JACKET_PROFILES[5][1]
    obj["bp_yoke_half_width_m"] = JACKET_PROFILES[6][1]
    obj["bp_yoke_rise_m"] = JACKET_PROFILES[7][0]-JACKET_PROFILES[6][0]
    _m65_details(builder, obj)
    for side,sign in (("L",1),("R",-1)):
        # Asymmetric open storm flap and zipper facing; both stay in the
        # same deforming hem field as the shell and lower pockets.
        points=[]
        for z,rx,ry,cy in profiles:
            gap=.24+.20*max(0.,(z-1.36)/.117)
            x=rx*math.sin(gap)
            width = (.026 if side == "R" else .014) * (1.-.4*max(0., (z-1.360)/.117))
            for dx in (-.002, width):
                px=x+dx
                points.append(builder.v(sign*px,_jacket_y(px,z,rx,ry,cy,False)-.003,_drape(sign*px,z)))
        count=len(points); points+= [p+builder.v(0,.004,0) for p in points]
        faces=[]
        for row in range(len(profiles)-1):
            a=row*2
            faces.extend(((a,a+1,a+3,a+2),(a+count,a+count+2,a+count+3,a+count+1),
                (a,a+2,a+2+count,a+count),(a+1,a+1+count,a+3+count,a+3)))
        faces.extend(((0,count,count+1,1),(count-2,count-1,2*count-1,2*count-2)))
        volume=sum(points[f[0]].dot(points[f[i]].cross(points[f[i+1]]))/6 for f in faces for i in range(1,len(f)-1))
        if volume<0: faces=[tuple(reversed(f)) for f in faces]
        _jacket_part(builder, f"CLO_JacketPlacket.{side}", (points, faces),
                     "JacketDark" if side == "L" else "JacketEdge")


def _hands(builder, api, common):
    for side,sign in (("L",1.),("R",-1.)):
        wrist=builder.points[f"wrist.{side}"]; end=builder.points[f"hand.{side}"]
        direction=(end-wrist).normalized()
        # Ulnar edge points backward; palmar surface points toward the body.
        # The old global -Y depth turned the broad palm toward the viewer and
        # made both thumbs point out. These axes rotate with the unchanged hand.
        across=(Vector((0,1,0))-direction*direction.y).normalized()
        depth=direction.cross(across).normalized()*(-sign)

        def local(along, width=0., thickness=0., thin_palm=False):
            # The cuff/wrist ring stays put; the visible palm and fingers grow
            # together. Thin their cross-sections independently of that reach;
            # keep the original skeleton and grip/socket frames.
            blend=max(0.,min(1.,along/.030))
            size=1+(HAND_SIZE_SCALE-1)*blend
            if thin_palm:
                thickness*=1+(HAND_GIRTH_SCALE-1)*blend
            return wrist+(direction*builder.d(along)+across*builder.d(width)+
                          depth*builder.d(thickness))*size

        palm= bpy.data.objects[f"GEO_Hand.{side}"]
        vertices=[]; sides=10
        stations=((-.012,.020,.012),(.012,.028,.0155),(.039,.033,.0185),(.060,.027,.014))
        for along,width,thickness in stations:
            for j in range(sides):
                angle=math.tau*j/sides
                metacarpal = .0022 * max(0., -math.sin(angle)) * _bell(along, .06, .014)
                thenar = .002 * max(0., -math.cos(angle)) * _bell(along, .035, .019)
                vertices.append(local(along,math.cos(angle)*width-thenar,
                                      math.sin(angle)*thickness-metacarpal,thin_palm=True))
        faces=[tuple(reversed(range(sides)))]
        faces += [(r*sides+j,r*sides+(j+1)%sides,(r+1)*sides+(j+1)%sides,(r+1)*sides+j)
                  for r in range(len(stations)-1) for j in range(sides)]
        faces.append(tuple((len(stations)-1)*sides+j for j in range(sides)))
        volume=sum(vertices[f[0]].dot(vertices[f[i]].cross(vertices[f[i+1]]))/6 for f in faces for i in range(1,len(f)-1))
        if volume<0: faces=[tuple(reversed(f)) for f in faces]
        _replace_mesh(palm,(vertices,faces)); _smooth(palm)
        palm["bp_palm_normal_bind"]=list(depth)
        palm["bp_thumb_direction_bind"]=list(-across)
        palm["bp_hand_size_scale"]=HAND_SIZE_SCALE
        palm["bp_hand_girth_scale"]=HAND_GIRTH_SCALE
        for index,(offset,length,radius) in enumerate(((-.023,.033,.0085),(-.007,.042,.009),(.009,.039,.0085),(.024,.030,.0075))):
            start=local(.052,offset)
            tip=local(.052+length,offset,.004)
            radius*=HAND_SIZE_SCALE*HAND_GIRTH_SCALE
            obj=builder.add_part(f"GEO_Finger{index}.{side}",api.make_profiled_segment_geometry(start,tip,
                ((0,builder.d(radius),.85),(.42,builder.d(radius*1.03),.85),(.80,builder.d(radius*.90),.82),(1,builder.d(radius*(.67 if index<2 else .59)),.80)),sides=7),
                "Skin","core",f"hand.{side}",f"{'Left' if side=='L' else 'Right'}LowerArm","body_detail","Left" if side=="L" else "Right",origin=wrist)
            _smooth(obj)
        thumb=bpy.data.objects[f"GEO_Thumb.{side}"]
        start=local(.018,-.022)
        tip=local(.055,-.041,.002)
        _replace_mesh(thumb,api.make_profiled_segment_geometry(start,tip,((0,builder.d(.013*HAND_SIZE_SCALE*HAND_GIRTH_SCALE),.8),(.45,builder.d(.013*HAND_SIZE_SCALE*HAND_GIRTH_SCALE),.8),(1,builder.d(.009*HAND_SIZE_SCALE*HAND_GIRTH_SCALE),.8)),sides=7))
        _smooth(thumb)


def forelocks(side, sign, scale):
    """Two tapered sweeps share the off-centre part, with a loose front tip."""
    path = ((-.046,-.057,1.712),(-.025,-.069,1.729),(.014,-.082,1.731),
            (.048,-.094,1.706),(.070,-.084,1.676),(.090,-.037,1.648)) if side == "L" else (
            (-.032,-.055,1.717),(-.047,-.067,1.718),(-.066,-.079,1.706),
            (-.080,-.079,1.697),(-.090,-.057,1.670),(-.090,-.037,1.638))
    vertices, faces = [], []
    for strand in (0, 1):
        base = len(vertices)
        for row, point in enumerate(path):
            t = row/5
            tangent = (Vector(path[min(5,row+1)])-Vector(path[max(0,row-1)])).normalized()
            normal = Vector((point[0],point[1]+.018,point[2]-1.643)).normalized()
            across = normal.cross(tangent).normalized()*sign
            normal = tangent.cross(across).normalized()*sign
            centre = Vector(point) + across*(.008 - strand*.022)*math.sin(t*2.6)
            if strand:
                centre += Vector((-sign*.032*t*t, -.036*t*t, -.010*t*t))
            width = (.009,.020,.023,.018,.012,.001)[row]*(1-.28*strand)
            for j in range(5):
                a = j*math.tau/5 + .36*t
                v = centre + across*(math.cos(a)*width) + normal*(math.sin(a)*width*.59)
                vertices.append(v * scale)
        faces.extend(_lock_faces(vertices, base))
    return vertices, faces


def _hair(builder, api, common):
    # Reuse the original scalp rig with a short side part and tucked temples.
    retired=[p for p in builder.result.parts if p.obj.name.startswith("GEO_HairTuft")]
    for p in retired:
        builder.result.parts.remove(p); mesh=p.obj.data
        bpy.data.objects.remove(p.obj,do_unlink=True); bpy.data.meshes.remove(mesh)
    # Break the uniform crown's reflection into swept clumps without uncovering
    # the scalp. The part is retained; no isolated crown spikes are introduced.
    cap=bpy.data.objects["GEO_HairCap"]
    for vertex in cap.data.vertices:
        p=vertex.co+cap.location
        a=math.atan2(p.y/builder.scale+.020,p.x/builder.scale)
        z=p.z/builder.scale
        amount=.0034*math.sin(5*a+.8+14*(z-1.65))+.0017*math.sin(3*a-1.1)
        p.x+=builder.d(math.cos(a)*amount)
        p.y+=builder.d(math.sin(a)*amount)
        p.z+=builder.d(.003*math.sin(3*a+.5)*max(0.,min(1.,(z-1.65)/.08))
                       + .009*_bell(z,1.63,.02)*max(0.,-math.sin(a))**3)
        vertex.co=p-cap.location
    cap.data.update()
    _swept_crown(builder)
    for side,sign in (("L",1.),("R",-1.)):
        vertices, faces = forelocks(side, sign, builder.scale)
        obj=builder.add_part(f"GEO_HairCurtain.{side}",(vertices,faces),"Hair","details","head","Body","hair")
        _smooth(obj)
    # A closed back/side scalp shell continues down to the natural nape.
    # Its width overlaps the nine free guides; no skin windows or tied tail.
    rows=((1.713,.060,.062,-.018),(1.681,.087,.085,-.018),
          (1.640,.092,.085,-.018),(1.610,.091,.079,-.018),(1.575,.081,.070,-.018))
    sides=13; vertices=[]
    for inner in (False,True):
        for z,rx,ry,cy in rows:
            for j in range(sides):
                a=math.radians(-135+270*j/(sides-1)); inset=.005 if inner else 0.
                edge=.012*(.5+.5*math.cos(9*a+.4)) if z==rows[-1][0] else 0.
                vertices.append(builder.v(math.sin(a)*(rx-inset),cy+math.cos(a)*(ry-inset),z+edge))
    faces=[]; layer=len(rows)*sides
    for k in range(2):
        for r in range(len(rows)-1):
            for j in range(sides-1):
                a=k*layer+r*sides+j; f=(a,a+1,a+sides+1,a+sides)
                faces.append(tuple(reversed(f)) if k else f)
    for r in range(len(rows)-1):
        a=r*sides; b=a+sides; faces.append((a,b,b+layer,a+layer))
        a+=sides-1; b+=sides-1; faces.append((a,a+layer,b+layer,b))
    for j in range(sides-1):
        faces.append((j,j+layer,j+layer+1,j+1))
        a=(len(rows)-1)*sides+j; faces.append((a,a+1,a+layer+1,a+layer))
    volume=sum(vertices[f[0]].dot(vertices[f[i]].cross(vertices[f[i+1]]))/6 for f in faces for i in range(1,len(f)-1))
    if volume<0: faces=[tuple(reversed(f)) for f in faces]
    nape=builder.add_part("GEO_HairNape",(vertices,faces),"Hair","details","head","Body","hair"); _smooth(nape)
    for group in ("HairBack", "HairLeft", "HairRight"):
        _lock_group(builder, group)


def _swept_crown(builder):
    """Carry the side part into the free locks above the existing scalp shell."""
    # The old ellipsoid projected past the guide roots. Four overlapping
    # crests bury their edges in the cap and taper into the nape instead.
    rows = ((1.738, .039, .038, .009, .004), (1.718, .066, .065, .019, .008),
            (1.693, .084, .085, .026, .010), (1.668, .090, .090, .022, .009),
            (1.641, .091, .093, .003, .003))
    verts, faces = [], []
    for lock, angle in enumerate((-47., -17., 12., 43.)):
        base = len(verts)
        for i, (z, rx, ry, width, rise) in enumerate(rows):
            t = i / (len(rows) - 1)
            a = math.radians(angle - 18 * (1-t)**2 + 5 * math.sin(3*t + lock*.74))
            centre = Vector((rx*math.sin(a), -.018 + ry*math.cos(a), z + .006*math.sin(2*lock+.7)*t))
            across = Vector((math.cos(a), -math.sin(a), 0.))
            normal = Vector((math.sin(a), math.cos(a), 1.5*(1-t)**2)).normalized()
            for side, lift in ((-1., -.65), (.15, 1.), (1., -.55)):
                verts.append(builder.v(*(centre + across*(side*width) + normal*(lift*rise))))
        faces.extend(_lock_faces(verts, base, sides=3, rings=len(rows)))
    back = _replace_mesh(bpy.data.objects["GEO_HairBack"], (verts, faces))
    _smooth(back)


def _lock_faces(vertices, base, sides=5, rings=6):
    """Close a solid lock with consistently outward winding."""
    last = base + (rings-1)*sides
    strip = [tuple(range(base, base+sides))]
    for i in range(base, last, sides):
        for j in range(sides):
            k = (j+1)%sides
            strip.append((i+j, i+sides+j, i+sides+k, i+k))
    strip.append(tuple(reversed(range(last, last+sides))))
    volume = sum(vertices[f[0]].dot(vertices[f[i]].cross(vertices[f[i+1]]))
                 for f in strip for i in range(1,len(f)-1))
    return [tuple(reversed(f)) for f in strip] if volume < 0 else strip


def _lock_group(builder, group):
    """Two staggered solid locks per guide. Anchor roots to the head."""
    vertices, faces, weights = [], [], []
    guides = [name for name in HAIR_PATHS if name.split(".")[0] == group]
    for guide in guides:
        angle, length = HAIR_GUIDES[guide]
        for lane in (-1, 1):
            base = len(vertices)
            phase = angle*.137 + lane*1.9
            edge = abs(angle) > 100
            extent = .948 + .068*math.sin(phase) - (.078 if edge and angle*lane > 0 else 0.)
            for row, t in enumerate((0., .17, .355, .565, .803, 1.)):
                sweep = angle + lane*(6.6 + 1.8*t) + 3.8*math.sin(phase+4*t)*t
                yaw = math.radians(sweep*(1-.13*t*t))
                centre = Vector(_guide_point(sweep, length*extent, t))
                tangent = Vector((math.cos(yaw), -math.sin(yaw), 0))
                out = Vector((math.sin(yaw), math.cos(yaw), 0))
                centre += out*(.0026*lane*math.sin(phase) + .004*math.sin(math.pi*t))
                width = (.0125, .0185, .019, .017, .0125, .0017)[row]
                depth = (.004, .008, .009, .008, .0058, .0014)[row]
                if edge:
                    width *= .86
                for j in range(5):
                    a = math.tau*j/5 + .27*math.sin(phase+t*2)
                    c, d = math.cos(a), math.sin(a)
                    v = centre + tangent*(width*c) + out*(depth*d - .002*c*c*(1-t))
                    v.z += lane*.24*width*c
                    vertices.append(builder.v(*v))
                    # Asymmetric weights avoid a hinge across the full lock.
                    u = min(2., max(0., 3*t*extent - .34 + .17*c + .08*lane))
                    k = int(u)
                    movable = (0., .48, .92, 1., 1., 1.)[row]
                    w = {"head": 1-movable, guide+f".{k:02}": movable*(1-u+k)}
                    if u>k:
                        w[guide+f".{k+1:02}"] = movable*(u-k)
                    weights.append(w)
            faces.extend(_lock_faces(vertices, base))
    obj = builder.add_part("GEO_"+group+"Length", (vertices, faces), "Hair", "details",
                           group+".00", "Body", "hair")
    obj.vertex_groups.clear()
    groups = {name: obj.vertex_groups.new(name=name) for name in
              ["head"]+[guide+f".{i:02}" for guide in guides for i in range(3)]}
    for i, record in enumerate(weights):
        for name, amount in record.items():
            if amount>0:
                groups[name].add([i], amount, "REPLACE")
    obj["bp_secondary_hair"] = True
    obj["bp_hair_chain"] = group
    _smooth(obj)


def _boots(builder, api):
    for side in ("L","R"):
        ankle=builder.points[f"ankle.{side}"]; toe=builder.points[f"toe.{side}"]
        # Keep every original support extreme, including the 12 mm raised heel.
        # Extra surface stations refine shading/UVs without changing how a
        # rotated boot plants on the floor in the existing action bank.
        reference,_=api.make_adult_boot_geometry(ankle.x,ankle.y,toe.y,builder.scale)
        vertices=[]
        for row in range(6):
            bl,br,tl,tr=reference[row*4:row*4+4]
            vertices.extend((bl,bl.lerp(br,.5),br,br.lerp(tr,.5),
                             tr,tr.lerp(tl,.5),tl,tl.lerp(bl,.5)))
        faces=[tuple(range(8))]
        for r in range(5):
            for j in range(8): faces.append((r*8+j,(r+1)*8+j,(r+1)*8+(j+1)%8,r*8+(j+1)%8))
        faces.append(tuple(reversed(tuple(5*8+j for j in range(8)))))
        volume=sum(vertices[f[0]].dot(vertices[f[i]].cross(vertices[f[i+1]]))/6 for f in faces for i in range(1,len(f)-1))
        if volume<0: faces=[tuple(reversed(f)) for f in faces]
        boot=bpy.data.objects[f"CLO_Boot.{side}"]
        _replace_mesh(boot,(vertices,faces)); api.assign_boot_uv(boot,"BootLeft" if side=="L" else "BootRight")
        _smooth(boot)


def _cloth_loft(builder, api, obj, start, end, profile, uv, region, creases, fullness, phase=0.):
    """Tailor slanted compression folds without moving end loops or stretching UV charts."""
    rows = list(zip(profile, uv))
    for t in creases:
        i = next(i for i in range(len(profile)-1) if profile[i][0] < t < profile[i+1][0])
        a, b = profile[i:i+2]
        mix = (t-a[0])/(b[0]-a[0])
        rows.append((tuple(x+(y-x)*mix for x,y in zip(a,b)), uv[i]+(uv[i+1]-uv[i])*mix))
    rows.sort()
    geometry = api.make_profiled_segment_geometry(start, end,
        [(t, builder.d(r), depth) for (t,r,depth), _ in rows], sides=12)
    for row, ((t,_,_),_) in enumerate(rows[1:-1], 1):
        centre = start.lerp(end,t)
        for j in range(12):
            angle = j*math.tau/12 + phase
            shift = .039*math.sin(angle+.65) + .012*math.cos(angle*2.)
            depth = sum(strength*_bell(t, station+shift, width)
                        for station, width, strength in fullness)
            # Compression turns into a shallow hollow on the opposite side.
            delta = depth * (.74+.26*math.cos(angle-1.7))
            p = geometry[0][row*12+j]
            p += (p-centre).normalized()*builder.d(delta)
    _replace_mesh(obj, geometry)
    api.assign_ring_strip_uv(obj,region,12,len(rows))
    _retain_strip_uv(obj,api,region,12,[v for _,v in rows])
    _smooth(obj)
    return [p for p,_ in rows]


def _sleeves(builder, api):
    """Refine cloth cross-sections within the existing opposite-hand envelope."""
    for side in ("L","R"):
        shoulder=builder.points[f"shoulder.{side}"]; elbow=builder.points[f"elbow.{side}"]; wrist=builder.points[f"wrist.{side}"]
        anatomical="Left" if side=="L" else "Right"
        sleeve=bpy.data.objects[f"CLO_JacketSleeve.{side}"]
        start=shoulder-(elbow-shoulder).normalized()*builder.d(.012)
        end=elbow.lerp(wrist,.02)
        # Slight upper-sleeve room matches the free coat body without turning
        # the unchanged anatomical shoulders into padded caps.
        profile=((0,.055,.88),(.14,.060,.86),(.30,.055,.87),(.70,.049,.86),
                 (.86,.050,.8493333333),(.94,.050,.844),(1,.050,.84))
        profile = _cloth_loft(builder,api,sleeve,start,end,profile,
            (0,.25,.5,.75,.8833333333,.95,1),"JacketSleeve"+anatomical,
            (.072,.46,.60,.77,.82), ((.38,.145,.004),(.63,.074,.006),(.74,.05,-.003),(.83,.059,.006)))
        jacket=bpy.data.objects["CLO_JacketBody"]
        source=list(jacket["bp_jacket_armhole."+side])
        points=[jacket.data.vertices[i].co+jacket.location for i in source]
        centre=sum(points,Vector())/12
        axis=(elbow-shoulder).normalized()
        reference=[(v.co+sleeve.location-start).normalized() for v in sleeve.data.vertices[:12]]
        radial=[(p-centre-axis*(p-centre).dot(axis)).normalized() for p in points]
        shift=min(range(12),key=lambda s:sum((reference[j]-radial[(j+s)%12]).length_squared for j in range(12)))
        source=source[shift:]+source[:shift]
        for vertex,index in zip(sleeve.data.vertices[:12],source):
            vertex.co=jacket.data.vertices[index].co+jacket.location-sleeve.location
        sleeve["bp_jacket_armhole_body_ids"]=source
        # Sleeve cloth has a small forward elbow reserve, rather than a taut
        # cylinder on a straight bone. Endpoint rings retain the exact seam.
        for row,(t,_,_) in enumerate(profile[1:-1],1):
            for vertex in sleeve.data.vertices[row*12:(row+1)*12]:
                vertex.co.y-=builder.d(.005*math.sin(math.pi*t))
                if t < .31:
                    # Ease the deltoid into the set-in cap, in the same
                    # order as the sewn rim. Keep the entire elbow band.
                    j = vertex.index % 12
                    a = sleeve.data.vertices[j].co
                    b = sleeve.data.vertices[4*12+j].co
                    arc = (vertex.co - start + sleeve.location).normalized()
                    target = a.lerp(b, t/.30) + arc*builder.d(.009*math.sin(math.pi*t/.30))
                    vertex.co = vertex.co.lerp(target, .68)
        sleeve.data.update()
        sleeve["bp_shoulder_overlap_m"]=0.;sleeve["bp_set_in_sleeve"]=True
        forearm=bpy.data.objects[f"CLO_JacketForearm.{side}"]
        profile=((0,.049,.86),(.07,.0484615385,.8587307692),(.15,.0478461538,.8572802198),
                 (.26,.047,(.049*.86+.045*.85)/(.049+.045)),
                 (.52,.045,.85),(.76,.0405,(.045*.85+.036*.83)/(.045+.036)),(1,.036,.83))
        _cloth_loft(builder,api,forearm,elbow,wrist,profile,
            (0,.07/.26*.25,.15/.26*.25,.25,.5,.75,1),"JacketForearm"+anatomical,
            (.37,.64,.72,.815,.88), ((.18,.059,.005),(.29,.066,-.002),(.43,.14,.004),
            (.662,.064,.006),(.745,.05,-.002),(.805,.05,.007)))


def _retain_strip_uv(obj,api,region,sides,stations):
    _,v0,_,v1=api.uv_region_normalized(region)
    for face in obj.data.polygons:
        if len({index//sides for index in face.vertices})==1:continue
        for loop in face.loop_indices:
            ring=obj.data.loops[loop].vertex_index//sides
            obj.data.uv_layers.active.data[loop].uv.y=v0+(v1-v0)*stations[ring]


def _torso_and_shoulders(builder, api, common):
    """A tapered trunk and sloping deltoid transitions, with separate anatomy.

    Keep the old ring rows/atlas coordinates, and the rig's shoulder pivots.
    Shoulder connectors end on the upper-arm seam instead of being balls
    placed between an abruptly narrowed chest and a detached arm.
    """
    profiles=api.subdivide_torso_profiles(BODY_TORSO_PROFILES)
    for name,clearance in (("GEO_Torso",0.),("CLO_ShirtBody",.004)):
        obj=bpy.data.objects[name]
        sides=PELVIS_SIDES if not clearance else api.TORSO_SIDES
        stations=([( .920,.140,.082,.012)]+[p for p in profiles if p[0]>=.970]) if not clearance else profiles
        rings=tuple((builder.d(z),builder.d(rx+clearance),builder.d(ry+clearance),builder.d(cy))
                    for z,rx,ry,cy in stations)
        vertices,faces=common.make_ringed_ellipsoid(builder.v(0,0,0),rings,sides)
        if not clearance:vertices[:sides]=_pelvis_points(builder,PELVIS_PROFILES[4:5])
        for point in vertices:
            z=point.z/builder.scale
            blend=max(0.,min(1.,(z-1.350)/.065))
            across=abs(point.x)/(builder.d(BODY_TORSO_PROFILES[-1][1]+clearance))
            centre_lift=.031 if not clearance else .035
            point.z+=builder.d(blend*(.025+centre_lift*(1-min(1.,across))-.011*min(1.,across)**2))
            if 1.00 < z < 1.435:
                x=abs(point.x)/builder.scale
                if point.y>0:
                    # Scapular plane either side of the spine, narrowing into the lumbar arch.
                    relief=.007*_bell(x,.091,.049)*_bell(z,1.32,.075)-.004*_bell(x,0,.023)
                    relief-=.004*_bell(z,1.105,.081)
                else:
                    relief=-.005*_bell(z,1.377+.18*x,.023)*_bell(x,.082,.064)
                    relief-=.004*_bell(z,1.273,.057)*_bell(x,.082,.054)
                    relief-=.004*_bell(z,1.055,.066)*_bell(x,0,.082)
                if clearance and point.y < 0:
                    # Brown knit gathers just above the belt.
                    relief -= .006*_bell(z,1.047+.14*point.x,.042)*_bell(x,.06,.085)
                    relief += .004*_bell(z,1.113-.22*point.x,.035)
                point.y+=builder.d(relief*(.8 if clearance else 1.))
        _replace_mesh(obj,(vertices,faces));builder.skin_torso(obj);_smooth(obj)
        # Both shapes share the existing bare-torso UV chart, including the
        # unchanged nipple/waist station rows; the shirt remains flat charcoal.
        api.assign_bare_skin_ring_strip_uv(obj,"BareTorso",sides,len(rings))
        _,v0,_,v1=api.atlas_kit.uv_rect_normalized(*api.bare_skin_region("BareTorso"),api.BARE_SKIN_ATLAS_SIZE,1.)
        for polygon in obj.data.polygons:
            if len({i//sides for i in polygon.vertices})==1 or any(i>=sides*len(stations) for i in polygon.vertices):continue
            for loop in polygon.loop_indices:
                ring=obj.data.loops[loop].vertex_index//sides
                obj.data.uv_layers.active.data[loop].uv.y=v0+(v1-v0)*api.torso_ring_v(stations[ring][0])
        obj["bp_torso_sides"]=sides
        obj["bp_waist_half_width_m"]=BODY_TORSO_PROFILES[1][1]+clearance
        obj["bp_chest_half_width_m"]=BODY_TORSO_PROFILES[4][1]+clearance
        obj["bp_upper_torso_half_width_m"]=BODY_TORSO_PROFILES[-1][1]+clearance
        obj["bp_torso_taper_contract"]="lean_waist_to_shoulder_v1"
    for side,sign in (("L",1.),("R",-1.)):
        pivot=builder.points[f"shoulder.{side}"]
        direction=(builder.points[f"elbow.{side}"]-pivot).normalized()
        # Use the upper arm's existing angular basis for a ten-point shared
        # seam. Broad, buried roots follow the ribcage rather than projecting
        # a spherical shoulder cap above it.
        reference,_=api.make_profiled_segment_geometry(pivot,pivot+direction*builder.d(.01),
            ((0,builder.d(.039),.86),(1,builder.d(.039),.86)),sides=10)
        radial=[point-pivot for point in reference[:10]]
        centres=(builder.v(sign*.140,pivot.y/builder.scale,1.400),
                 builder.v(sign*.187,pivot.y/builder.scale,1.424),pivot)
        radii=(.039,.044,.039)
        vertices=[centre+offset*(radius/.039) for centre,radius in zip(centres,radii) for offset in radial]
        faces=[tuple(reversed(range(10)))]
        faces.extend((row*10+j,row*10+(j+1)%10,(row+1)*10+(j+1)%10,(row+1)*10+j)
                     for row in range(2) for j in range(10))
        faces.append(tuple(range(20,30)))
        volume=sum(vertices[f[0]].dot(vertices[f[i]].cross(vertices[f[i+1]]))/6
                   for f in faces for i in range(1,len(f)-1))
        if volume<0:faces=[tuple(reversed(face)) for face in faces]
        shoulder=builder.add_part(f"GEO_Shoulder.{side}",(vertices,faces),
            "Skin","core",f"upper_arm.{side}",f"{'Left' if side=='L' else 'Right'}UpperArm",
            "body_part","Left" if side=='L' else "Right")
        shoulder["bp_body_coverage"]="jacket";shoulder["bp_default_visible"]=False
        shoulder["bp_shoulder_connector"]=True;shoulder.hide_render=True;_smooth(shoulder)


def _pelvis_points(builder,profiles):
    points=[]
    for z,rx,ry,cy,lobe in profiles:
        row=PELVIS_PROFILES.index((z,rx,ry,cy,lobe))
        for j in range(PELVIS_SIDES):
            angle=j*math.tau/PELVIS_SIDES;x=rx*math.cos(angle)
            back=max(0.,math.sin(angle))
            front=(.070,.074,.077,.075,.073,.067)[row]
            y=cy+(ry if back>0 else front)*math.sin(angle)
            if back>0 and lobe:
                # Two elliptical posterior lobes, with an explicit central
                # valley. The surrounding side/crotch surface stays joined.
                rounded=.095*math.sqrt(max(0.,1-((abs(x)-.063)/.073)**2))
                target=max(y,cy+.038+rounded)-.035*math.exp(-(x/.020)**2)
                y+=(target-y)*.75*(lobe/.034)*back
            points.append(builder.v(x,y,z))
    return points


def _pelvis_and_hips(builder,api):
    """Modest male hips with paired posterior mass beneath independent pants."""
    rows={p.obj.name:p.obj for p in builder.result.parts}
    for name,clearance in (("GEO_Pelvis",0.),("CLO_TrousersPelvis",.008)):
        profiles=tuple(p for i,p in enumerate(PELVIS_PROFILES) if not clearance or i!=4)
        body_points=_pelvis_points(builder,profiles)
        faces=[tuple(reversed(range(PELVIS_SIDES)))]
        faces.extend((r*PELVIS_SIDES+j,r*PELVIS_SIDES+(j+1)%PELVIS_SIDES,
                      (r+1)*PELVIS_SIDES+(j+1)%PELVIS_SIDES,(r+1)*PELVIS_SIDES+j)
                     for r in range(len(profiles)-1) for j in range(PELVIS_SIDES))
        faces.append(tuple(range((len(profiles)-1)*PELVIS_SIDES,len(body_points))))
        obj=rows[name];points=[]
        for i,p in enumerate(body_points):
            angle=(i%PELVIS_SIDES)*math.tau/PELVIS_SIDES
            points.append(p+builder.v(math.cos(angle)*clearance,math.sin(angle)*clearance,0))
        for i, point in enumerate(points):
            # Inguinal line slopes to the centre seam below the belt.
            x=abs(point.x/builder.scale)
            if point.y<0 and .786<point.z/builder.scale<.912:
                point.y += builder.d(.004*_bell(point.z/builder.scale,.805+.52*x,.029))
        if clearance:
            # The anatomical pelvis cap is hidden inside the belly. A garment
            # waistband follows the visible torso, rather than that buried cap.
            for j in range(PELVIS_SIDES):
                angle=j*math.tau/PELVIS_SIDES
                points[-PELVIS_SIDES+j]=builder.v(.142*math.cos(angle),.010+.084*math.sin(angle),.972)
        _replace_mesh(obj,(points,faces));_smooth(obj)
        if clearance:
            api.assign_ring_strip_uv(obj,"JeansPelvis",PELVIS_SIDES,len(profiles))
        else:
            api.assign_bare_skin_ring_strip_uv(obj,"BarePelvis",PELVIS_SIDES,len(profiles))
        # Inserted silhouette rows interpolate the existing atlas stations.
        old_z=(.775,.820,.878,.935,.972);stations=[]
        for profile in profiles:
            z=profile[0];index=next((i for i in range(4) if old_z[i]<=z<=old_z[i+1]),3)
            stations.append((index+(z-old_z[index])/(old_z[index+1]-old_z[index]))/4)
        region="JeansPelvis" if clearance else "BarePelvis"
        if clearance:_retain_strip_uv(obj,api,region,PELVIS_SIDES,stations)
        else:
            _,v0,_,v1=api.atlas_kit.uv_rect_normalized(*api.bare_skin_region(region),api.BARE_SKIN_ATLAS_SIZE,1.)
            for polygon in obj.data.polygons:
                if len({i//PELVIS_SIDES for i in polygon.vertices})==1:continue
                for loop in polygon.loop_indices:
                    ring=obj.data.loops[loop].vertex_index//PELVIS_SIDES
                    obj.data.uv_layers.active.data[loop].uv.y=v0+(v1-v0)*stations[ring]
        for vertex,p in zip(obj.data.vertices,body_points):
            x,z=p.x/builder.scale,p.z/builder.scale
            vertical=character_joint_surfaces._smooth((.870-z)/.095)
            lateral=character_joint_surfaces._smooth((abs(x)-.016)/.09)
            mix=.40*vertical*lateral;side="L" if x>=0 else "R"
            character_joint_surfaces._assign(obj,vertex.index,{"pelvis":1-mix,"thigh."+side:mix})
        obj["bp_pelvis_surface"]="male_pelvis_gluteal_v1"
        character_joint_surfaces._surface(builder.result,obj)
    # Seat thigh roots inside the hip envelope, retaining every lower station,
    # knee seam ID, and the authored slim upper-thigh girth.
    for side in ("L","R"):
        for stem,sides,factor in (("GEO_Thigh.",8,.65),("CLO_TrousersThigh.",12,.74)):
            obj=rows[stem+side];bone=builder.result.rig.data.bones["thigh."+side]
            axis=(bone.tail_local-bone.head_local).normalized()
            for vertex in obj.data.vertices[:sides]:
                p=vertex.co+obj.location;centre=bone.head_local+axis*(p-bone.head_local).dot(axis)
                embedded=Vector((centre.x,.013*builder.scale,centre.z+.030*builder.scale))
                vertex.co=embedded+(p-centre)*factor-obj.location
            for vertex in obj.data.vertices[sides:2*sides]:
                p=vertex.co+obj.location;centre=bone.head_local+axis*(p-bone.head_local).dot(axis)
                embedded=Vector((centre.x,.013*builder.scale,centre.z))
                vertex.co=embedded+(p-centre)*(.88 if stem.startswith("GEO") else .90)-obj.location
            obj.data.update()


def _belt(builder,api):
    trousers=next(p.obj for p in builder.result.parts if p.obj.name=="CLO_TrousersPelvis")
    lower=[v.co+trousers.location for v in trousers.data.vertices[-2*PELVIS_SIDES:-PELVIS_SIDES]]
    upper=[v.co+trousers.location for v in trousers.data.vertices[-PELVIS_SIDES:]]
    def outline(z,angle,clearance):
        u=angle/math.tau*PELVIS_SIDES;j=int(u)%PELVIS_SIDES;t=u-int(u)
        a=lower[j].lerp(lower[(j+1)%PELVIS_SIDES],t)
        b=upper[j].lerp(upper[(j+1)%PELVIS_SIDES],t)
        point=a.lerp(b,(z*builder.scale-a.z)/(b.z-a.z))
        return point+builder.v(math.cos(angle)*clearance,math.sin(angle)*clearance,0)
    sides=16;vertices=[]
    # Rectangular webbing section: inner-bottom, outer-bottom, outer-top, inner-top.
    for z,offset in ((.942,.004),(.942,.007),(.972,.007),(.972,.004)):
        vertices.extend(outline(z,j*math.tau/sides,offset) for j in range(sides))
    faces=[(r*sides+j,r*sides+(j+1)%sides,((r+1)%4)*sides+(j+1)%sides,((r+1)%4)*sides+j)
           for r in range(4) for j in range(sides)]
    volume=sum(vertices[f[0]].dot(vertices[f[i]].cross(vertices[f[i+1]]))/6
               for f in faces for i in range(1,len(f)-1))
    if volume<0:faces=[tuple(reversed(face)) for face in faces]
    obj=builder.add_part("CLO_Belt",(vertices,faces),"JacketDark","clothing","pelvis","Body","clothing")
    obj["bp_wardrobe_slot"]="belt";obj["bp_independent_webbing"]=True
    obj["bp_width_m"]=.030;obj["bp_garment_clearance_m"]=.004;_smooth(obj)
    front=min(p.y for p in vertices)
    points=[builder.v(x,front/builder.scale-.003,z) for x,z in ((-.020,.939),(.020,.939),(.020,.975),(-.020,.975))]
    buckle=builder.add_part("CLO_BeltBuckle",_solid_outline(points,builder.d(.004)),
        "Metal","clothing","pelvis","Body","clothing")
    buckle["bp_wardrobe_slot"]="belt";buckle["bp_independent_buckle"]=True


def repaint_clothing(canvas, api):
    """Cloth construction follows real geometry; pixel detail keeps the low-poly register."""
    rect=api.atlas_rect_bottom_left; line=api.atlas_line_bottom_left
    color={k:api.rgba_from_hex(v) for k,v in api.V2_PALETTE_HEX.items()}
    softened=tuple(round(color["Jacket"][i]*.7+color["JacketDark"][i]*.3) for i in range(3))+(255,)
    weave=tuple(round(color["Jacket"][i]*.7+color["JacketEdge"][i]*.3) for i in range(3))+(255,)
    x,y,w,h=api.clothing_region("JacketBody")
    rect(canvas,x,y,x+w,y+h,color["Jacket"])
    for xx in (x,x+64):
        line(canvas,xx+3,y+10,xx+60,y+10,softened)
        line(canvas,xx+3,y+106,xx+60,y+104,softened)
    # Twin back pleats, their wear lines and the pressed channel of the waist cord.
    for xx, direction in ((x+80, -1), (x+111, 1)):
        line(canvas,xx+direction*2,y+25,xx+direction*2,y+106,color["JacketEdge"])
        line(canvas,xx+direction,y+55,xx+direction,y+106,softened)
        line(canvas,xx+direction,y+55,xx,y+47,softened)
    for xx in (x, x+64):
        line(canvas,xx+4,y+55,xx+60,y+55,softened)
        line(canvas,xx+4,y+56,xx+60,y+56,weave)
        for stitch in range(5,60,4):
            line(canvas,xx+stitch,y+12,xx+stitch+1,y+12,weave)
    for px in range(w):
        for py in range(h):
            if (px*17+py*29)%157==0:
                base=color["Jacket"]
                rect(canvas,x+px,y+py,x+px+1,y+py+1,tuple(min(255,v+4) for v in base[:3])+(255,))
    # Continuous sleeves: construction follows a small seam, not a dark
    # armband. The right repair patch remains the only asymmetric marking.
    for region in ("JacketSleeveLeft","JacketSleeveRight"):
        x,y,w,h=api.clothing_region(region)
        rect(canvas,x,y,x+w,y+h,color["Jacket"])
        # The seam drops onto the arm; the coat hangs beyond his narrower torso.
        line(canvas,x+3,y+14,x+w-4,y+14,softened)
        line(canvas,x+w//2,y+4,x+w//2,y+h-4,weave)
    x,y,w,h=api.clothing_region("JacketSleeveRight")
    # One uneven repair, sewn over a fabric tear rather than shaped as a badge.
    for row in range(14,28):
        shift = (row-14)//5
        rect(canvas,x+19+shift,y+row,x+45+shift-(2 if row>24 else 0),y+row+1,color["Patch"])
    for stitch in range(21,44,3):
        line(canvas,x+stitch,y+14,x+stitch+1,y+16,color["JacketDark"])
        line(canvas,x+stitch+1,y+25,x+stitch+2,y+27,weave)
    line(canvas,x+22,y+17,x+24,y+25,color["JacketDark"])
    line(canvas,x+43,y+17,x+45,y+24,weave)
    # Identical quiet diagonal folds, preserving clean lower-arm symmetry.
    for region in ("JacketForearmLeft","JacketForearmRight"):
        x,y,w,h=api.clothing_region(region)
        rect(canvas,x,y,x+w,y+h,color["Jacket"])
        line(canvas,x+2,y+h-4,x+w-3,y+h-4,color["JacketDark"])
        for px,py in ((5,11),(29,25),(14,38)):
            line(canvas,x+px,y+py,x+px+17,y+py+3,softened)
            line(canvas,x+px+3,y+py,x+px+13,y+py+2,color["JacketDark"])
        for px in range(4,w-4,9):
            for py in range(5,h-12,11):
                line(canvas,x+px,y+py,x+px+1,y+py,weave)
    for region in ("JeansThighLeft","JeansThighRight","JeansShinLeft","JeansShinRight"):
        x,y,w,h=api.clothing_region(region)
        worn = tuple(round(.67*a+.33*b) for a,b in zip(color["Jeans"],color["JeansEdge"]))
        offset = 3 if region.endswith("Left") else -2
        for py, slope in ((11,4),(20,-3),(39,2)):
            line(canvas,x+6,y+py+offset,x+21,y+py+slope+offset,worn)
            line(canvas,x+38,y+py+1,x+56,y+py-slope,worn)
        for py in range(4,h-5,4):
            line(canvas,x+31,y+py,x+31,y+py+1,worn)
    player_boots.paint(canvas,api)


def refine(builder, api, common):
    """Upgrade wearing geometry while keeping independent anatomy bindings."""
    records={p.obj.name:p for p in builder.result.parts}
    for name,target in CLOTHES_FROM_BODY.items():
        garment=_duplicate(builder,records[name].obj,target,_slot(target))
        garment["bp_default_visible"]=True
        if target.startswith("CLO_Trousers"):
            # Additional silhouette stations, including actual narrow knees.
            side=target[-1] if target[-2:][0]=='.' else None
            if side in ("L","R"):
                thigh="Thigh" in target
                start=builder.points[f"hip.{side}" if thigh else f"knee.{side}"]
                end=builder.points[f"knee.{side}" if thigh else f"ankle.{side}"]
                profile=((0,.083,.87),(.12,.087,.88),(.30,.086,.89),(.55,.078,.87),(.78,.065,.85),
                         (.90,.0606363636,.8445454545),(1,.057,.84)) if thigh else \
                        ((0,.058,.84),(.06,.060,.85),(.12,.062,.86),(.37,.071,.88),(.78,.042,.78),(1,.041,.78))
                region=('JeansThigh' if thigh else 'JeansShin')+('Left' if side=='L' else 'Right')
                if thigh:
                    _cloth_loft(builder,api,garment,start,end,profile,(0,.2,.4,.6,.8,.9090909091,1),
                        region,(.19,.25,.68,.84,.95),
                        ((.19,.045,.007),(.27,.045,-.004),(.65,.22,.007),(.80,.05,-.002),(.884,.056,.009)),
                        .35 if side=="L" else -.23)
                else:
                    _cloth_loft(builder,api,garment,start,end,profile,(0,.1,.2,.4,.6,1),region,
                        (.21,.47,.57,.65,.71,.84),
                        ((.105,.051,.006),(.20,.058,-.003),(.53,.115,.008),(.62,.045,-.001),
                         (.687,.061,.011),(.775,.049,.004)), .22 if side=="L" else -.16)
                    # Cloth continues into the boot behind the eyestays. Keep
                    # the original full coverage even with the footwear off.
                    for v in garment.data.vertices[-36:]:
                        v.co.y+=builder.d(.012)
        _smooth(garment)
        body=records[name].obj; body.data.materials[0]=builder.result.materials["Skin"]
        body["bp_body_coverage"]=_slot(target); body["bp_default_visible"]=False
        # UV identity of existing bare-skin pixels remains stable.
        bare=next(k for k,v in api.BARE_SKIN_REGIONS.items() if v[0]==name)
        body[api.BARE_SKIN_ATLAS_REGION_PROP]=bare
        body.hide_render=True
        for vertex in body.data.vertices:
            p=vertex.co+body.location
            if name=="GEO_Torso":
                p.x*=.91; p.y=.004+(p.y-.004)*.90
            elif name=="GEO_Pelvis":
                p.x*=.91; p.y=.014+(p.y-.014)*.88
            elif "Foot" in name:
                # An actual bare foot: low arch and ankle, without a boot shaft.
                cx=builder.points[f"ankle.{name[-1]}"].x
                p.x=cx+(p.x-cx)*.83
                p.z*=.62
                p.y=builder.points[f"ankle.{name[-1]}"].y+(p.y-builder.points[f"ankle.{name[-1]}"].y)*.94
            else:
                bone=builder.result.rig.data.bones[records[name].bone]
                direction=(bone.tail_local-bone.head_local).normalized()
                axis=bone.head_local+direction*(p-bone.head_local).dot(direction)
                t=(axis-bone.head_local).length / bone.length
                # A calf carries its mass high and to the rear, a thigh forward.
                rear=1. if p.y>axis.y else -1.
                profile=(.052*rear*_bell(t,.33,.21) - .030*_bell(t,.81,.14) if "Shin" in name
                         else -.060*rear*_bell(t,.46,.20) - .045*rear*_bell(t,.94,.086))
                p=axis+(p-axis)*(.89+profile)
            vertex.co=p-body.location
        body.data.update(); _smooth(body)
        if name=="GEO_Torso":
            body["bp_waist_half_width_m"]=.166*.91
            body["bp_chest_half_width_m"]=.187*.91
    # Upper/lower arms have true skin and stay independent of the jacket.
    for name in BODY_COVERAGE["jacket"]:
        if name not in records: continue
        obj=records[name].obj; obj.hide_render=True
        obj["bp_default_visible"]=False; obj["bp_body_coverage"]="jacket"
        # Palette shadows are supplied by lighting/skin data. A separate dark
        # upper-arm material made the shoulder seam read as a plugged limb.
        obj.data.materials[0]=builder.result.materials["Skin"]
        _smooth(obj)
        if name.startswith(("GEO_UpperArm.","GEO_Forearm.")):
            # Match the genuinely slimmer arms underneath the revised sleeve.
            # Blend back to the unchanged wrist, preserving hand/socket frames.
            bone=builder.result.rig.data.bones[records[name].bone]
            direction=bone.tail_local-bone.head_local
            length=direction.length; direction.normalize()
            for vertex in obj.data.vertices:
                point=vertex.co+obj.location
                along=(point-bone.head_local).dot(direction)
                t=max(0.,min(1.,along/length))
                factor=(.82+.12*t) if "UpperArm" in name else (.85+.15*t)
                factor+=.085*_bell(t,.31 if "Forearm" in name else .43,.19)
                factor-=.034*_bell(t,.77 if "Forearm" in name else .85,.11)
                centre=bone.head_local+direction*along
                vertex.co=centre+(point-centre)*factor-obj.location
            obj.data.update()
    _open_jacket(builder,api,records["CLO_JacketBody"].obj)
    _sleeves(builder,api)
    _replace_mesh(records["GEO_Neck"].obj, api.make_profiled_segment_geometry(builder.v(0,-.008,1.405),
        builder.v(0,-.020,1.522),((0,builder.d(.074),.84),(.28,builder.d(.071),.85),
            (.67,builder.d(.057),.87),(1,builder.d(.054),.87)),sides=12))
    records["GEO_Neck"].obj.data.materials[0]=builder.result.materials["Skin"]
    records["GEO_Neck"].obj["bp_top_width_m"]=.108
    _smooth(records["GEO_Neck"].obj)
    _hands(builder,api,common)
    _hair(builder,api,common)
    _boots(builder,api)
    for part in builder.result.parts:
        if part.obj.name in ("GEO_Head","GEO_HairCap","GEO_HairBack"):
            _smooth(part.obj)
    for side in ("L","R"):
        # Separate sleeve cuffs share the original shell's orientation.
        elbow=builder.points[f"elbow.{side}"]; wrist=builder.points[f"wrist.{side}"]
        direction=(wrist-elbow).normalized()
        cuff_end=wrist+direction*builder.d(.004)
        cuff_start=elbow.lerp(wrist,.86)
        stations=(0.,.35,.68,1.)
        vertices,faces=api.make_profiled_segment_geometry(cuff_start,cuff_end,
             tuple((station,builder.d(radius),.84) for station,radius in zip(stations,(.0385,.038,.0368,.0345))),sides=12)
        # Cut the stepped closure into the existing cuff rings. The tab follows
        # the cuff's weights and has no separate renderer to lag at the wrist.
        outer=max(range(12),key=lambda j: abs(vertices[j].x)-.4*vertices[j].y)
        for row,station in enumerate(stations):
            centre=cuff_start.lerp(cuff_end,station)
            for offset,falloff in ((-1,.40),(0,1.),(1,.80)):
                j=row*12+(outer+offset)%12
                vertices[j]+=(vertices[j]-centre).normalized()*builder.d((.001,.006,.006,.002)[row]*falloff)
        cuff=builder.add_part(f"CLO_JacketCuff.{side}",(vertices,faces),"JacketEdge","clothing",f"forearm.{side}",
             f"{'Left' if side=='L' else 'Right'}LowerArm","clothing","Left" if side=='L' else "Right")
        cuff["bp_wardrobe_slot"]="jacket"; _smooth(cuff)
        boot=bpy.data.objects[f"CLO_Boot.{side}"]
        # Beveled welt/heel geometry extends only within the original boot footprint.
        # Use a thin, fully enclosed welt, without coplanar collapsed faces.
        sole_geo=api.make_adult_boot_geometry(builder.points[f"ankle.{side}"].x,
                   builder.points[f"ankle.{side}"].y,builder.points[f"toe.{side}"].y,builder.scale)
        for row in range(6):
            bottom=sole_geo[0][row*4].z
            for p in sole_geo[0][row*4:row*4+4]:
                p.x=builder.points[f"ankle.{side}"].x+(p.x-builder.points[f"ankle.{side}"].x)*.998
                p.z=bottom+(p.z-bottom)*.12+.0003*builder.scale
        sole=builder.add_part(f"CLO_BootSole.{side}",sole_geo,"BootSole","clothing",f"foot.{side}",
                  f"{'Left' if side=='L' else 'Right'}LowerLeg","clothing","Left" if side=='L' else "Right")
        sole["bp_wardrobe_slot"]="boots"
    player_boots.author(builder,api)
    _torso_and_shoulders(builder,api,common)
    _pelvis_and_hips(builder,api)
    _belt(builder,api)
    for part in builder.result.parts:
        obj=part.obj
        if part.role=="clothing":
            obj["bp_wardrobe_slot"]=_slot(obj.name); obj["bp_default_visible"]=True
        elif not obj.get("bp_body_coverage"):
            obj["bp_default_visible"]=True
    # Joint station loops are construction geometry, not redundant rigid-hull
    # vertices. Contacts use posed conservative envelopes after articulation.
    for side in ("L","R"):
        for stem in ("CLO_JacketSleeve.","CLO_JacketForearm."):
            bpy.data.objects[stem+side]["bp_joint_surface"]=character_joint_surfaces.CONTRACT
    player_hand_frames.ensure_contact_convexity(builder)
    player_hand_grip.author(builder.result, builder.scale)
    _joints(builder)


def _joints(builder):
    """Shared skin seams and a separately authored loose M-65 elbow surface."""
    result=builder.result; rows={p.obj.name:p.obj for p in result.parts}
    scale=builder.scale
    def seam(label,a,b,upper,lower,band,loose=False,corrective=None):
        bone_a=result.rig.data.bones[upper]; bone_b=result.rig.data.bones[lower]
        ring_a=character_joint_surfaces.terminal_ring(rows[a],bone_a.tail_local-bone_a.head_local,"end")
        ring_b=character_joint_surfaces.terminal_ring(rows[b],bone_b.tail_local-bone_b.head_local,"start")
        return character_joint_surfaces.join_ring_seam(result,rows[a],ring_a,rows[b],ring_b,upper,lower,
            name=label,band_m=band*scale,loose=loose,
            corrective_name=corrective or (("JacketElbowFold."+a[-1]) if loose else None))
    for side in ("L","R"):
        upper=rows["GEO_UpperArm."+side]
        axis=result.rig.data.bones["upper_arm."+side].tail_local-result.rig.data.bones["upper_arm."+side].head_local
        ring=character_joint_surfaces.terminal_ring(upper,axis,"start")
        character_joint_surfaces.join_ring_seam(result,rows["GEO_Shoulder."+side],list(range(20,30)),
            upper,ring,"chest","upper_arm."+side,name="Skin shoulder."+side,band_m=.060*scale)
        # The embedded collarbone side remains on the trunk; only the distal
        # ring shares the upper arm's field. This avoids moving the whole
        # shoulder root away from the chest when the arm rises.
        for index in range(20):
            mix=0. if index<10 else .25
            character_joint_surfaces._assign(rows["GEO_Shoulder."+side],index,
                {"chest":1-mix,"upper_arm."+side:mix})
        seam("Skin elbow."+side,"GEO_UpperArm."+side,"GEO_Forearm."+side,
             "upper_arm."+side,"forearm."+side,.055,corrective="JointVolume.Elbow."+side)
        seam("Jacket elbow."+side,"CLO_JacketSleeve."+side,"CLO_JacketForearm."+side,
             "upper_arm."+side,"forearm."+side,.110,True)
        seam("Skin knee."+side,"GEO_Thigh."+side,"GEO_Shin."+side,
             "thigh."+side,"shin."+side,.070,corrective="JointVolume.Knee."+side)
        seam("Trouser knee."+side,"CLO_TrousersThigh."+side,"CLO_TrousersShin."+side,
             "thigh."+side,"shin."+side,.120,True,corrective="TrouserKneeFold."+side)
        seam("Skin wrist."+side,"GEO_Forearm."+side,"GEO_Hand."+side,
             "forearm."+side,"hand."+side,.025,corrective="JointVolume.Wrist."+side)
        # Attached volumes meet a trunk or a shaped foot rather than a second
        # ring strip. Keep their existing overlap and original contact anchors,
        # with normalized parent transition fields; these are not welded seams.
        for renderer,bone,parent,band,endpoint in (
            ("GEO_Thigh.","thigh.","pelvis",.080,"start"),
            ("CLO_TrousersThigh.","thigh.","pelvis",.095,"start"),
            ("GEO_Shin.","shin.","foot."+side,.045,"end")):
            character_joint_surfaces.blend_attachment(result,rows[renderer+side],bone+side,parent,
                name=renderer+side+" attachment",band_m=band*scale,endpoint=endpoint)
        for stem,sides in (("GEO_Thigh.",8),("CLO_TrousersThigh.",12)):
            obj=rows[stem+side]
            # The hip socket stays seated in the parent volume. Its first
            # strip bends into the thigh, while the lower posterior pelvis
            # blends into the same leg; rotating a rigid cap cannot open it.
            for vertex in obj.data.vertices[:sides]:
                character_joint_surfaces._assign(obj,vertex.index,{"pelvis":.5,"thigh."+side:.5})
            character_joint_surfaces.correct_continuous_joint(result,obj,"pelvis","thigh."+side,
                name=("Skin" if stem.startswith("GEO") else "Trouser")+" hip."+side,
                band_m=(.115 if stem.startswith("GEO") else .140)*scale,
                corrective_name="JointVolume.Hip."+side,ring=list(range(sides)))
    neck=rows["GEO_Neck"]
    for vertex in neck.data.vertices:
        z=(vertex.co.z+neck.location.z)/scale
        def smooth(value):
            t=max(0.,min(1.,value));return t*t*(3-2*t)
        head=smooth((z-1.452)/.053)
        chest=1-smooth((z-1.420)/.038)
        character_joint_surfaces._assign(neck,vertex.index,
            {"head":head,"chest":(1-head)*chest,"neck":(1-head)*(1-chest)})
    character_joint_surfaces._surface(result,neck)
    character_joint_surfaces._data(result)["attachments"].extend([
        {"id":"Neck base","name":neck.name,"bone":"neck","parent_bone":"chest","band_m":.038*scale,"endpoint":"start"},
        {"id":"Neck jaw","name":neck.name,"bone":"neck","parent_bone":"head","band_m":.053*scale,"endpoint":"end"}])
    # One actual waist perimeter is partitioned into anatomical renderers.
    # The pelvis's upper overlap stays buried inside the torso volume.
    ring_a=list(range(4*PELVIS_SIDES,5*PELVIS_SIDES));ring_b=list(range(PELVIS_SIDES))
    for a,b in zip(ring_a,ring_b):
        character_joint_surfaces._assign(rows["GEO_Pelvis"],a,{"pelvis":1.})
        character_joint_surfaces._assign(rows["GEO_Torso"],b,{"pelvis":1.})
    character_joint_surfaces._data(result)["seams"].append({
        "id":"Skin waist","bone":"chest","renderers":["GEO_Pelvis","GEO_Torso"],
        "vertices_a":ring_a,"vertices_b":ring_b,"bones":["pelvis","chest"],
        "points_blender":[dict(zip(("x","y","z"),map(float,v.co+rows["GEO_Torso"].location)))
                           for v in rows["GEO_Torso"].data.vertices[:PELVIS_SIDES]],
        "band_m":.035*scale,"loose":False,"corrective_shape":"","corrective_angle_degrees":0.,"weight_curve":"none"})
    character_joint_surfaces._surface(result,rows["GEO_Torso"])
    jacket=rows["CLO_JacketBody"]
    for side in ("L","R"):
        sleeve=rows["CLO_JacketSleeve."+side];ring=list(sleeve["bp_jacket_armhole_body_ids"])
        points=[jacket.data.vertices[i].co+jacket.location for i in ring]
        fractions=[.18+.42*character_joint_surfaces._smooth((1.455-p.z/scale)/.145) for p in points]
        # Both thickness layers and the neighboring body strip share the
        # armhole's field; the seam remains sewn when the upper arm rises.
        for vertex in jacket.data.vertices:
            point=vertex.co+jacket.location
            nearest=min(range(12),key=lambda j:(point-points[j]).length_squared)
            distance=(point-points[nearest]).length
            if distance<.055*scale:
                mix=fractions[nearest]*character_joint_surfaces._smooth(1-distance/(.055*scale))
                weights={n:w*(1-mix) for n,w in character_joint_surfaces._weights(jacket,vertex.index).items()}
                weights["upper_arm."+side]=mix
                character_joint_surfaces._assign(jacket,vertex.index,weights)
        inner=dict(zip(list(jacket["bp_jacket_armhole."+side]),list(jacket["bp_jacket_armhole_inner."+side])))
        for index,body_index,fraction in zip(range(12),ring,fractions):
            weights={"chest":1-fraction,"upper_arm."+side:fraction}
            character_joint_surfaces._assign(jacket,body_index,weights)
            character_joint_surfaces._assign(jacket,inner[body_index],weights)
            character_joint_surfaces._assign(sleeve,index,weights)
            character_joint_surfaces._assign(sleeve,index+12,{"chest":.10,"upper_arm."+side:.90})
        character_joint_surfaces._data(result)["seams"].append({
            "id":"Jacket shoulder."+side,"bone":"upper_arm."+side,
            "renderers":[jacket.name,sleeve.name],"vertices_a":ring,"vertices_b":list(range(12)),
            "points_blender":[dict(zip(("x","y","z"),map(float,p))) for p in points],
            "bones":["chest","upper_arm."+side],"band_m":.055*scale,"loose":True,
            "corrective_shape":"","corrective_angle_degrees":0.,"weight_curve":"none"})
        character_joint_surfaces._surface(result,jacket);character_joint_surfaces._surface(result,sleeve)
    character_joint_surfaces.reconcile_normals(result)
    _blend_hip_normals(result)


def _blend_hip_normals(result):
    """Smooth the embedded hip overlap without changing the distal seams."""
    from mathutils.bvhtree import BVHTree
    from mathutils.geometry import barycentric_transform
    rows={p.obj.name:p.obj for p in result.parts}
    def normals(obj):
        values=[Vector() for _ in obj.data.vertices];counts=[0]*len(values)
        for loop,normal in zip(obj.data.loops,obj.data.corner_normals):
            values[loop.vertex_index]+=normal.vector;counts[loop.vertex_index]+=1
        return [value.normalized() for value in values]
    for parent_name,stem,sides in (("GEO_Pelvis","GEO_Thigh.",8),("CLO_TrousersPelvis","CLO_TrousersThigh.",12)):
        parent=rows[parent_name];parent.data.calc_loop_triangles()
        points=[v.co+parent.location for v in parent.data.vertices]
        triangles=[tuple(t.vertices) for t in parent.data.loop_triangles]
        tree=BVHTree.FromPolygons(points,triangles,all_triangles=True)
        parent_normals=normals(parent)
        for side in ("L","R"):
            obj=rows[stem+side];values=normals(obj)
            for vertex in obj.data.vertices[:2*sides]:
                point=vertex.co+obj.location;nearest,normal,index,distance=tree.find_nearest(point)
                a,b,c=triangles[index]
                parent_normal=barycentric_transform(nearest,points[a],points[b],points[c],
                    parent_normals[a],parent_normals[b],parent_normals[c]).normalized()
                mix=1. if vertex.index<sides else .35
                values[vertex.index]=(parent_normal*mix+values[vertex.index]*(1-mix)).normalized()
            obj.data.normals_split_custom_set_from_vertices([tuple(n) for n in values])


def manifest(result):
    items=[]
    for slot,covered in BODY_COVERAGE.items():
        names=[p.obj.name for p in result.parts if p.role=="clothing" and p.obj.get("bp_wardrobe_slot")==slot]
        items.append({"id":"hero_"+slot,"slot":slot,"renderers":names,"covered_body_renderers":list(covered)})
    counts={}
    for part in result.parts:
        part.obj.data.calc_loop_triangles(); counts[part.obj.name]=len(part.obj.data.loop_triangles)
    hidden=set(name for values in BODY_COVERAGE.values() for name in values)
    return {**player_boots.manifest(result),"joint_surfaces":character_joint_surfaces.manifest(result),
            "wardrobe":{"contract":"hero_outfit_v1","default_outfit_id":"hero_field_workwear","items":items},
            "body_bone_count":31,"hair_bone_count":len(HAIR_BONES),
            "hair":{"contract":"hero_locks_v2","chains":[{"name":prefix,
                "bones":[prefix+suffix for suffix in (".00",".01",".02",".Tip")],
                "points_blender":[list(p) for p in path],
                "renderers":[p.obj.name for p in result.parts if p.obj.get("bp_hair_chain")==prefix.split(".")[0]],
                "contact_radius_m":.012} for prefix,path in HAIR_PATHS.items()]},
            "quality":{"worn_triangle_count":sum(c for name,c in counts.items() if name not in hidden),
                "hidden_body_triangle_count":sum(counts[name] for name in hidden),
                "complete_triangle_count":sum(counts.values()),"worn_triangle_budget":[0,10860]},
            "fit":{"torso_contract":"lean_waist_to_shoulder_v1",
                "body_torso_profiles_blender":[list(p) for p in BODY_TORSO_PROFILES],
                "shirt_clearance_m":.004,"shoulder_connector":"tapered_shared_upper_arm_ring",
                "neck_top_width_m":.108,"neck_base_width_m":.148,
                "neck_skin_field":"chest_to_neck_to_head; upper ring fully follows head",
                "pelvis_contract":"male_pelvis_gluteal_v1",
                "pelvis_profiles_blender":[list(p) for p in PELVIS_PROFILES],
                "trousers_pelvis_clearance_m":.008,
                "pelvis_measured":_pelvis_fit(result),
                "measured":_torso_fit(result),
                "hand_size_scale":HAND_SIZE_SCALE,"hand_girth_scale":HAND_GIRTH_SCALE,
                "hand_wrist_blend_m":.030,
                "upper_sleeve_max_radius_m":.060,
                "shoulder_shell_half_width_m":JACKET_PROFILES[6][1],
                "jacket_cut_contract":"m65_flat_panels_set_in_sleeves_v1",
                "jacket_armhole_ring_vertices":12,
                "jacket_hem_nodes_blender":_jacket_hem_nodes(result),
                "jacket":"olive M-65: four shaped bellows and wrap flaps, standing collar, shoulder tabs, overlapping placket and shaped cuffs"},
            "body_coverage":[{"renderer":name,"region":slot} for slot,names in BODY_COVERAGE.items() for name in names]}


def _jacket_hem_nodes(result):
    """Eight open-chain controls lie on the actual authored hem perimeter."""
    obj=next(p.obj for p in result.parts if p.obj.name=="CLO_JacketBody")
    grid=list(obj["bp_jacket_outer_grid"])
    points=[obj.data.vertices[i].co+obj.location for i in grid[:25]]
    nodes=[]
    for index in range(8):
        coordinate=24*index/7; first=min(23,int(coordinate))
        point=points[first].lerp(points[first+1],coordinate-first)
        nodes.append(dict(zip(("x","y","z"),map(float,point))))
    return nodes


def _torso_fit(result):
    """Read dimensions from actual authored rings, rather than copied labels."""
    rows={p.obj.name:p.obj for p in result.parts};obj=rows["GEO_Torso"]
    station=[]
    sides=int(obj.get("bp_torso_sides",10))
    for start in range(0,len(obj.data.vertices)-2,sides):
        points=[v.co+obj.location for v in obj.data.vertices[start:start+sides]]
        station.append({"side_z_m":float(points[0].z),
                        "half_width_m":max(abs(p.x) for p in points),
                        "half_depth_m":(max(p.y for p in points)-min(p.y for p in points))*.5})
    waist=min(station,key=lambda p:abs(p["side_z_m"]-.970))
    chest=min(station,key=lambda p:abs(p["side_z_m"]-1.350))
    jacket=rows["CLO_JacketBody"]
    grid=list(jacket.get("bp_jacket_outer_grid",range(len(jacket.data.vertices)//2)))
    jacket_stations=[]
    for start in range(0,len(grid),25):
        points=[jacket.data.vertices[i].co+jacket.location for i in grid[start:start+25] if i>=0]
        back=jacket.data.vertices[grid[start+12]].co+jacket.location
        jacket_stations.append({"z_m":back.z,
                                "half_width_m":max(abs(p.x) for p in points),
                                "rear_extent_m":back.y})
    return {"body_stations":station,"jacket_stations":jacket_stations,
            "waist_half_width_m":waist["half_width_m"],"upper_ribcage_half_width_m":chest["half_width_m"],
            "upper_ribcage_to_waist_ratio":chest["half_width_m"]/waist["half_width_m"]}


def _pelvis_fit(result):
    rows={p.obj.name:p.obj for p in result.parts};body=rows["GEO_Pelvis"]
    points=[v.co+body.location for v in body.data.vertices[2*PELVIS_SIDES:3*PELVIS_SIDES]]
    left=max((p for p in points if p.x>.015 and p.y>0),key=lambda p:p.y)
    right=max((p for p in points if p.x<-.015 and p.y>0),key=lambda p:p.y)
    return {"hip_half_width_m":max(abs(p.x) for p in points),
        "posterior_extent_m":max(p.y for p in points),
        "central_cleft_depth_m":(left.y+right.y)*.5-points[PELVIS_SIDES//4].y,
        "left_crest_x_m":left.x,"right_crest_x_m":right.x,
        "waistband_half_width_m":max(abs(v.co.x+rows["CLO_TrousersPelvis"].location.x)
                                    for v in rows["CLO_TrousersPelvis"].data.vertices[-PELVIS_SIDES:])}


def _validate_pelvis_fit(result,errors):
    from mathutils.bvhtree import BVHTree
    rows={p.obj.name:p.obj for p in result.parts};data=_pelvis_fit(result)
    if not (.149<data["hip_half_width_m"]<.153 and .128<data["posterior_extent_m"]<.145):
        errors.append("Actual male hips must retain narrow width and modest posterior volume")
    if not (.030<data["central_cleft_depth_m"]<.060 and data["left_crest_x_m"]>.030 and data["right_crest_x_m"]<-.030):
        errors.append("Pelvis must contain two distinct rounded gluteal crests and a central cleft: "+str(data))
    pants=rows["CLO_TrousersPelvis"]
    rings=[[v.co+pants.location for v in pants.data.vertices[start:start+PELVIS_SIDES]]
           for start in range(0,len(pants.data.vertices),PELVIS_SIDES)]
    for vertex in rows["GEO_Pelvis"].data.vertices:
        point=vertex.co+rows["GEO_Pelvis"].location
        a,b=next((a,b) for a,b in zip(rings,rings[1:]) if a[0].z-.00001<=point.z<=b[0].z+.00001)
        t=(point.z-a[0].z)/(b[0].z-a[0].z);j=vertex.index%PELVIS_SIDES
        outer=a[j].lerp(b[j],t);angle=j*math.tau/PELVIS_SIDES
        if (outer-point).dot(Vector((math.cos(angle),math.sin(angle),0)))<.003:
            errors.append("Independent trousers must clear the actual paired pelvis");break
    jacket=rows["CLO_JacketBody"];jacket.data.calc_loop_triangles()
    jacket_tree=BVHTree.FromPolygons([v.co+jacket.location for v in jacket.data.vertices],
        [tuple(t.vertices) for t in jacket.data.loop_triangles],all_triangles=True)
    for obj in (pants,rows["CLO_TrousersThigh.L"],rows["CLO_TrousersThigh.R"]):
        for vertex in obj.data.vertices:
            point=vertex.co+obj.location
            if not .810<point.z<.970 or (point.y<.02 and abs(point.x)<.055):continue
            direction=Vector((0,1 if point.y>.017 else -1,0))
            hit,normal,index,distance=jacket_tree.ray_cast(point,direction,.2)
            if hit is None or distance<.001:
                errors.append("Authored lower jacket must clear trouser hips/thighs before cloth simulation: "+obj.name+" "+str(tuple(point)));break
    for vertex in rows["GEO_Torso"].data.vertices[:PELVIS_SIDES*2]:
        point=vertex.co+rows["GEO_Torso"].location
        if point.z<.940 or point.z>.973:continue
        angle=math.atan2((point.y-.010)/.084,point.x/.142)
        outer=Vector((.142*math.cos(angle),.010+.084*math.sin(angle),point.z))
        if (outer-point).length<.004:
            errors.append("Trouser waistband must cover the actual visible torso without skin holes");break
    for name,sides in (("GEO_Thigh.L",8),("GEO_Thigh.R",8)):
        parent=rows["GEO_Pelvis"];parent.data.calc_loop_triangles()
        tree=BVHTree.FromPolygons([v.co+parent.location for v in parent.data.vertices],
            [tuple(t.vertices) for t in parent.data.loop_triangles],all_triangles=True)
        for vertex in rows[name].data.vertices[:sides]:
            point=vertex.co+rows[name].location;nearest,normal,_,distance=tree.find_nearest(point)
            if (point-nearest).dot(normal)>-.00005:
                errors.append("Hip root cap must be embedded in its actual pelvis: "+name+" "+str(tuple(point))+" signed="+str((point-nearest).dot(normal)));break
    for row in character_joint_surfaces.manifest(result)["seams"]:
        if row["id"].startswith("Trouser knee") and (not row["loose"] or not row["corrective_shape"].startswith("TrouserKneeFold.")):
            errors.append("Independent trousers require their own loose knee field and fabric corrective")
    if rows["CLO_Belt"].get("bp_wardrobe_slot")!="belt" or rows["CLO_BeltBuckle"].get("bp_wardrobe_slot")!="belt":
        errors.append("Military webbing and buckle must remain independent belt garments")


def _validate_torso_fit(result,errors):
    from mathutils.bvhtree import BVHTree
    rows={p.obj.name:p.obj for p in result.parts};data=_torso_fit(result)
    jacket=rows["CLO_JacketBody"]
    for side in ("L","R"):
        outer=list(jacket.get("bp_jacket_armhole."+side,()))
        inner=list(jacket.get("bp_jacket_armhole_inner."+side,()))
        sleeve=rows["CLO_JacketSleeve."+side]
        if len(outer)!=12 or len(inner)!=12 or not sleeve.get("bp_set_in_sleeve"):
            errors.append("M65 sleeve must meet a twelve-point authored curved armhole: "+side)
            continue
        for a,b in zip(outer,inner):
            thickness=(jacket.data.vertices[a].co-jacket.data.vertices[b].co).length
            if thickness<.001 or character_joint_surfaces._weights(jacket,a)!=character_joint_surfaces._weights(jacket,b):
                errors.append("M65 armhole thickness rim must retain matching normalized skin fields: "+side);break
    hanging=[r["rear_extent_m"] for r in data["jacket_stations"] if .804<r["z_m"]<1.361]
    if len(hanging)<5 or any(b>a+.002 for a,b in zip(hanging,hanging[1:])):
        errors.append("Loose coat rear must fall continuously toward the hem without a local gluteal bulge")
    station=[r for r in data["body_stations"] if .969<r["side_z_m"]<1.351]
    if len(station)<3 or any(b["half_width_m"]<=a["half_width_m"] for a,b in zip(station,station[1:])):
        errors.append("Actual lean torso must expand continuously from waist into upper ribcage")
    if not 1.38<data["upper_ribcage_to_waist_ratio"]<1.48:
        errors.append("Actual lean torso must have a restrained waist-to-ribcage taper")
    for name in ("GEO_Torso","CLO_ShirtBody"):
        obj=rows[name]
        for vertex in obj.data.vertices:
            point=vertex.co+obj.location;z=float(point.z)
            if z>=1.453:continue # Sloping collarbone surface meets the open yoke.
            a,b=next((a,b) for a,b in zip(JACKET_PROFILES,JACKET_PROFILES[1:]) if a[0]<=z<=b[0])
            t=(z-a[0])/(b[0]-a[0]);rx=a[1]+(b[1]-a[1])*t-.004
            ry=a[2]+(b[2]-a[2])*t-.004;cy=a[3]+(b[3]-a[3])*t
            if (point.x/rx)**2+((point.y-cy)/ry)**2>=.985:
                errors.append("Independent jacket must clear the actual tapered body/shirt: "+name);break
    torso=rows["GEO_Torso"]
    top=[v.co+torso.location for v in torso.data.vertices[-int(torso.get("bp_torso_sides",10))-2:-2]]
    if max(p.z for p in top)-min(p.z for p in top)<.027:
        errors.append("Collarbone/trapezius must slope into shoulder rather than form a flat torso cap")
    neck=rows["GEO_Neck"]
    if len(neck.data.vertices)!=48 or neck.data.materials[0].name!="MAT_Skin":
        errors.append("Neck needs a tapered four-station skin surface")
    for vertex in neck.data.vertices[-12:]:
        if character_joint_surfaces._weights(neck,vertex.index)!={"head":1.}:
            errors.append("Upper neck ring must follow the jaw completely during head rotation");break
    def enclosure(obj):
        obj.data.calc_loop_triangles()
        return BVHTree.FromPolygons([v.co+obj.location for v in obj.data.vertices],
            [tuple(t.vertices) for t in obj.data.loop_triangles],all_triangles=True)
    head_tree=enclosure(rows["GEO_Head"]);torso_tree=enclosure(torso)
    for label,obj,vertices,tree in (
        ("Neck jaw",neck,neck.data.vertices[-12:],head_tree),
        ("Neck base",neck,neck.data.vertices[:12],torso_tree),
        *(("Shoulder root "+side,rows["GEO_Shoulder."+side],
           rows["GEO_Shoulder."+side].data.vertices[:10],torso_tree) for side in ("L","R"))):
        for vertex in vertices:
            point=vertex.co+obj.location;nearest,normal,_,distance=tree.find_nearest(point)
            if nearest is None or (point-nearest).dot(normal)>-.0001:
                errors.append(label+" must be embedded in its actual parent surface");break


def validate(result, errors):
    character_joint_surfaces.validate(result, errors)
    player_boots.validate(result,errors)
    _validate_torso_fit(result, errors)
    _validate_pelvis_fit(result, errors)
    player_hand_frames.validate_neutral(result, errors)
    player_hand_frames.validate_contact_convexity(result, errors)
    data=manifest(result); rows={p.obj.name:p for p in result.parts}
    clothing=[p.obj.name for p in result.parts if p.role=="clothing"]
    declared=[name for item in data["wardrobe"]["items"] for name in item["renderers"]]
    if sorted(clothing)!=sorted(declared) or len(declared)!=len(set(declared)):
        errors.append("Every independently wearable garment must have exactly one slot")
    for item in data["wardrobe"]["items"]:
        for name in item["covered_body_renderers"]:
            if name not in rows or rows[name].role!="body_part": errors.append("Clothing coverage requires independent anatomy: "+name)
    for p in result.parts:
        for vertex in p.obj.data.vertices:
            if abs(sum(g.weight for g in vertex.groups)-1.)>1e-5:
                errors.append("Normalized detailed-character weights required: "+p.obj.name); break
    worn=data["quality"]["worn_triangle_count"]
    if worn>10860: errors.append(f"Worn character exceeds 10860-triangle budget: {worn}")
    if not rows["CLO_JacketBody"].obj.get("bp_real_front_opening"):
        errors.append("Independent shirt must be revealed through real open jacket geometry")
    if data["quality"]["complete_triangle_count"]>12500:
        errors.append("Complete character including independent hidden body exceeds 12500 triangles")
    if set(HAIR_BONES)-set(result.rig.data.bones.keys()): errors.append("Missing authored collar-length hair joints")
