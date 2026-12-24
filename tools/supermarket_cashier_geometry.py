"""Normal cashier's tailored surfaces; the retained Watcher is not a caller.

Source metres and named renderers remain those of the shared service rig. Face
features are deliberately separate solids: this clerk keeps his raised brows
and slightly protruding eyes with articulated lids.
"""
from __future__ import annotations

import math
from mathutils import Vector

import npc_detail_geometry as detail


def _bounds(geometry):
    points, _ = geometry
    lo = Vector(tuple(min(p[i] for p in points) for i in range(3)))
    hi = Vector(tuple(max(p[i] for p in points) for i in range(3)))
    return lo, hi, (lo + hi) * .5


def _path(points, radius, sides=6):
    result = []
    for start, end in zip(points, points[1:]):
        result.append(detail.segment(start, end, ((0, radius, .72),
                                                   (1, radius, .72)), sides))
    return result


def _head():
    # Narrow temples, sunken cheeks below the sockets, protruding chin.
    stations = ((1.5196,.020,.032,-.024),(1.532,.042,.051,-.034),
                (1.546,.055,.060,-.034),(1.563,.064,.065,-.030),
                (1.581,.069,.068,-.027),(1.597,.077,.073,-.026),
                (1.612,.088,.078,-.025),(1.628,.090,.079,-.026),
                (1.650,.089,.079,-.028),(1.675,.087,.078,-.026),
                (1.692,.084,.075,-.024),(1.710,.077,.066,-.020),
                (1.730,.055,.048,-.017),(1.741,.035,.032,-.015),
                (1.747,.003,.003,-.016))
    vertices, faces = detail.shell(stations, 32)
    for v in vertices:
        if v.y > -.025: continue
        x = abs(v.x)
        def bell(a,b,c):
            return math.exp(-((a-b)/c)**2)
        v.y -= .010*bell(x,.048,.034)*bell(v.z,1.619,.022)
        v.y -= .016*bell(x,0,.018)*bell(v.z,1.603,.036)
        v.y += .004*bell(x,.033,.014)*bell(v.z,1.648,.009)
        v.y += .010*bell(x,.047,.016)*bell(v.z,1.580,.021)
        v.y -= .014*bell(x,0,.029)*bell(v.z,1.566,.014)
        v.y -= .009*bell(x,.037,.037)*bell(v.z,1.685,.014)
        v.y -= .006*bell(x,0,.023)*bell(v.z,1.538,.009)
    return vertices, faces


def _arc(points, widths, thickness, sides=8):
    return detail.loft([[(x, y+thickness*math.cos(math.tau*j/sides),
                           z+width*math.sin(math.tau*j/sides)) for j in range(sides)]
                        for (x,y,z),width in zip(points,widths,strict=True)])


def _eye(side):
    # Distances in bind metres. Keep the slight asymmetry of his right eye.
    return ((.032,1.648,.016,.011) if side=="L" else (-.032,1.647,.0171,.0118))


def _socket(side, profile):
    x,z,rx,rz=_eye(side)
    sign=1 if side=="L" else -1
    rings=[]
    for i in range(17):
        t=(i-8)/8
        h=math.sqrt(1-.99*t*t)
        ring=[]
        for width,height,depth in profile:
            ring.append((x+sign*rx*t*width, -.098-depth*(.45+.55*h)+.006*max(0,t)**2-.005*max(0,-t)**2,
                         z+rz*height*h-.0016*t))
        rings.append(ring)
    return detail.loft(rings)


def _lids(base, side, close):
    surfaces=[]
    for sgn,rest in ((1,.39 if side=="L" else .47),(-1,-.50)):
        edge=rest+(-.10-.045*sgn-rest)*close
        profile=[(1.24,1.50*sgn,-.011),(1.22,1.31*sgn,.007)]
        for t in (.24,.52,.82,1.):
            r=sgn+(edge-sgn)*t
            profile.append((1.08,r,.003+.010*math.sqrt(max(0,1-r*r))))
        profile.extend(((1.03,edge+.064*sgn,.008),(1.,edge+.09*sgn,-.006)))
        surfaces.append(_socket(side,profile))
    return base.combine_geometry(*surfaces)


def vigilance(builder,base):
    parts={p.obj.name:p.obj for p in builder.result.parts}
    # Fasten the badge and studs against the actual curved waistcoat.
    from mathutils.bvhtree import BVHTree
    for side,labels in (("L",("CLO_NameTag","CLO_VestButton.02")),("R",("CLO_VestButton.01",))):
        vest=parts["CLO_VestFront."+side]
        surface=BVHTree.FromPolygons([vest.matrix_world@v.co for v in vest.data.vertices],
                                       [tuple(f.vertices) for f in vest.data.polygons])
        for label in labels:
            obj=parts[label]
            points=[obj.matrix_world@v.co for v in obj.data.vertices]
            back=max(v.y for v in points)
            for v,p in zip(obj.data.vertices,points):
                x=max(.019,abs(p.x))*(1 if side=="L" else -1)
                hit=surface.ray_cast(Vector((x,-.4,p.z)),Vector((0,1,0)))[0]
                if hit is not None:
                    v.co.y+=hit.y-back+.001

    def add(name,geometry,palette):
        return builder.add_part(name,geometry,"head","human_face",palette)
    def shape(obj,name,positions):
        if not obj.data.shape_keys:
            obj.shape_key_add(name="Basis")
        key=obj.shape_key_add(name=name,from_mix=False)
        key.value=0.
        for vertex,p in zip(key.data,positions,strict=True):
            vertex.co=Vector(p)-obj.location

    # One continuous pad tapering back into the cheek. A second high point
    # would break the silhouette into two detached crescents in side light.
    trough=((1.02,-.74,.007),(1.14,-.90,.011),(1.19,-1.14,.0115),
            (1.20,-1.34,.010),(1.19,-1.56,.007),(1.12,-1.79,.001),(.96,-2.0,-.013))
    bags=base.combine_geometry(*(_socket(side,trough) for side in "LR"))
    add("FACE_Troughs",bags,"fatigue")
    lids=add("FACE_Lids",base.combine_geometry(*(_lids(base,side,0) for side in "LR")),"lid")
    shut=base.combine_geometry(*(_lids(base,side,1) for side in "LR"))
    shape(lids,"Face.Blink",shut[0])
    for side in "LR":
        brow=parts["FACE_Brow."+side]
        shape(brow,"Face.Focus",[v.co+brow.location+Vector((0,0,.002-.006*(1-abs(v.co.x+brow.location.x)/.065)))
                                for v in brow.data.vertices])
    mouth=parts["FACE_Mouth"]
    shape(mouth,"Face.Press",[(p.x*.86,p.y-.001,1.565+(p.z-1.565)*.65-.003*(p.x/.024)**2)
                              for p in (v.co+mouth.location for v in mouth.data.vertices)])


def _vest_front(base, sign):
    rings = []
    for index, (z, rx, ry, cy) in enumerate((
            (.784, .156, .104, .008), (.812, .165, .109, .006),
            (.935, .165, .114, .001), (1.075, .164, .122, -.002),
            (1.205, .181, .124, -.003), (1.305, .184, .115, -.004),
            (1.367, .151, .094, -.009))):
        ring = []
        for inner in (False, True):
            for j in (range(9) if not inner else reversed(range(9))):
                u = j / 8
                extent = rx + .010
                x = sign * (.009 + u * (extent - .009))
                y = cy - (ry + .008) * math.sqrt(max(0, 1 - (x / extent)**2))
                fold = .0025 * math.sin(u * math.pi * 4 + index*.55)
                neckline = {4:.015, 5:.090, 6:.135}.get(index, 0) * (1-u)**1.4
                ring.append((x, y + (.006 if inner else -fold), z-neckline))
        rings.append(ring)
    panel = detail.loft(rings)
    # Welt pocket and front binding have thickness, following the curved
    # garment instead of sitting on a rectangular plaque in front of it.
    seams = []
    for z in (.922, 1.007):
        points = []
        for u in range(5):
            x = sign * (.049 + u*.021)
            y = .001 - .114 * math.sqrt(max(0, 1-(x/.168)**2)) - .006
            points.append((x, y, z + .0015*math.sin(u)))
        seams.extend(_path(points, .0023))
    binding = [(sign*.011, cy-ry-.003, z) for z, ry, cy in
               ((.792, .104, .008), (.94, .114, .001),
                (1.075, .122, -.002), (1.205, .124, -.003))]
    seams.extend(_path(binding, .0022))
    return base.combine_geometry(panel, *seams)


def _hands(base, side, thumb):
    sign = 1 if side == "L" else -1
    wrist = Vector((sign*.680, -.018, 1.075))
    axis = (Vector((sign*.755, -.022, 1.035))-wrist).normalized()
    across = (Vector((0, 1, 0))-axis*axis.y).normalized()
    depth = axis.cross(across).normalized() * (-1 if side == "L" else 1)
    def point(t, w=0, d=0):
        return wrist + axis*t + across*w + depth*d
    if thumb:
        return detail.segment(point(.016, -.022, .001), point(.063, -.047, .012),
            ((0,.012,.82), (.18,.013,.85), (.46,.0123,.86),
             (.64,.0106,.83), (.84,.0098,.80), (1,.007,.75)), 8)
    palm = detail.loft([[point(t, math.cos(math.tau*j/12)*width,
                                math.sin(math.tau*j/12)*thickness)
                        for j in range(12)] for t,width,thickness in
                       ((-.009,.020,.013),(.009,.025,.015),(.029,.031,.017),
                        (.047,.033,.018),(.060,.030,.014))])
    fingers = []
    for offset,length,radius in ((-.025,.041,.008),(-.008,.049,.0085),
                                 (.010,.045,.008),(.027,.034,.0068)):
        fingers.append(detail.segment(point(.053,offset),
            point(.053+length,offset,.006),
            ((0,radius,.84),(.18,radius*1.12,.88),(.40,radius,.84),
             (.56,radius*1.05,.86),(.76,radius*.88,.80),(1,radius*.58,.76)),8))
    return base.combine_geometry(palm,*fingers)


def geometry_for(base, name, geometry):
    side = name.rsplit(".", 1)[-1]
    sign = 1 if side == "L" else -1
    if name == "GEO_Head":
        return _head()
    if name == "HAIR_FlatCombover":
        rings=[]
        for i,(z,rx,ry,cy) in enumerate(((1.662,.094,.084,-.026),(1.683,.092,.081,-.026),
                (1.703,.085,.076,-.022),(1.722,.073,.062,-.020),
                (1.740,.050,.043,-.016),(1.748,.028,.023,-.015),(1.75,.004,.004,-.014))):
            ring=[]
            for j in range(24):
                a=math.tau*j/24
                hairline=max(0.,math.cos(a))**1.55
                raised=(.042,.025,.011,.004,0,0,0)[i]*hairline
                ring.append((rx*math.sin(a)*(1-raised*2.7),cy-(ry-raised*.30)*math.cos(a),
                             z+raised+.004*math.sin(a*3+.5)*hairline*(i<3)))
            rings.append(ring)
        locks=[]
        for i in range(5):
            locks.append(_arc([(-.070,-.060,1.697),(-.043,-.082,1.710),
                (-.009,-.095,1.710),(.030,-.092,1.701),(.053,-.078,1.691-.002*i)],
                (.001,.004,.004,.003,.0007),.003))
            for v in locks[-1][0]:
                v.z+=.0028*i
                v.y+=.001*i
        return base.combine_geometry(detail.loft(rings),*locks)
    if name == "GEO_Neck":
        return detail.shell(((1.398,.061,.057,-.010),(1.424,.054,.050,-.014),
            (1.460,.047,.044,-.019),(1.496,.044,.043,-.023),
            (1.525,.047,.044,-.025)),16)
    if name == "GEO_Torso":
        torso = detail.shell(((.790,.151,.091,.010),(.835,.163,.098,.008),
            (.930,.160,.102,.002),(1.06,.156,.110,-.002),
            (1.20,.172,.113,-.003),(1.29,.213,.102,-.004),
            (1.335,.200,.091,-.006),(1.366,.155,.076,-.009),
            (1.405,.078,.067,-.010)),20,folds=.012,fold_count=5)
        return torso
    if name.startswith("GEO_UpperArm."):
        shoulder=Vector((sign*.208,-.004 if side=="L" else .004,1.292))
        elbow=Vector((sign*.470,-.010,1.175))
        start=shoulder-(elbow-shoulder).normalized()*.040
        return detail.segment(start,elbow,
            ((0,.042,.94),(.07,.063,.94),(.17,.070,.94),(.31,.065,.94),
             (.46,.061,.94),(.63,.058,.94),(.81,.056,.94),(.94,.055,.94),
             (1,.055,.94)),16)
    if name.startswith("CLO_VestFront."):
        return _vest_front(base,sign)
    if name == "CLO_ShirtBib":
        # A narrow stitched shirt placket inside the V, not the old broad
        # rectangular plate floating ahead of the upper chest.
        return detail.loft([[(x,y+back,z) for x,back in
            ((-.015,0),(.015,0),(.015,.003),(-.015,.003))]
            for z,y in ((1.205,-.118),(1.255,-.116),(1.305,-.107),
                        (1.335,-.101),(1.372,-.087))])
    if name == "CLO_VestBack":
        rings = []
        segments = 12
        thickness = .006
        for z, rx, ry, cy in ((.787, .154, .106, .008), (.82, .164, .110, .006),
                              (.96, .164, .111, .001), (1.10, .165, .119, -.002),
                              (1.27, .183, .117, -.004), (1.365, .151, .094, -.009)):
            ring = []
            for inset in (0.0, thickness):
                indices = range(segments + 1)
                for j in (reversed(indices) if inset else indices):
                    a = math.pi * j / segments
                    ring.append(((rx + .01 - inset) * math.cos(a),
                                 cy + (ry + .01 - inset) * math.sin(a), z))
            rings.append(ring)
        points, faces = detail.loft(rings)
        # Bridge the paired arcs so the FBX importer receives a strip of
        # simple faces at each hem, including where the vest closes at the sides.
        hems = [(cap[j], cap[j + 1], cap[-2 - j], cap[-1 - j])
                for cap in (faces[0], faces[-1]) for j in range(segments)]
        return points, faces[1:-1] + hems
    if name.startswith("GEO_Hand."):
        return _hands(base,side,False)
    if name.startswith("GEO_Thumb."):
        return _hands(base,side,True)
    if name.startswith("FACE_EyeWhite."):
        x,z,rx,rz=_eye(side)
        return detail.outward(base.make_ellipsoid((x,-.097,z),(rx,.010,rz),16,8))
    if name.startswith("FACE_Pupil."):
        x,z,_,_=_eye(side)
        return detail.outward(base.make_ellipsoid((x,-.107,z),(.0044,.0018,.0047),12,6))
    if name.startswith("FACE_Brow."):
        heights=(1.664,1.665,1.669,1.673,1.671,1.665) if side=="L" else (
                 1.666,1.670,1.674,1.676,1.672,1.665)
        return _arc([(sign*x,y,z) for (x,y),z in zip(
            ((.011,-.106),(.020,-.107),(.031,-.104),(.043,-.098),(.053,-.089),(.064,-.076)),
            heights)],(.001,.004,.004,.003,.002,.0008),.005)
    if name == "FACE_Nose":
        return detail.shell(((1.590,.006,.005,-.112),(1.594,.015,.012,-.113),
            (1.600,.017,.018,-.114),(1.606,.012,.021,-.115),(1.615,.010,.019,-.111),
            (1.640,.008,.012,-.106),(1.660,.006,.008,-.101)),14)
    if name == "FACE_Mouth":
        upper = [(-.024,-.094,1.562),(-.013,-.105,1.567),(-.005,-.109,1.569),
                 (.001,-.110,1.568),(.006,-.109,1.569),(.016,-.103,1.567),(.023,-.095,1.564)]
        lower = [(x,y+.0005,1.562+.002*x/.024) for x,y,z in upper]
        return base.combine_geometry(_arc(upper,(.001,.002,.003,.002,.003,.002,.001),.003),
                                     _arc(lower,(.001,.002,.003,.003,.003,.002,.001),.003))
    if name.startswith("FACE_Ear."):
        lo,hi,c=_bounds(geometry)
        r=(hi-lo)*.5
        lobe=detail.outward(base.make_ellipsoid(c,(r.x*.82,r.y*.72,r.z),12,6))
        rim=[(c.x+sign*r.x*.43,c.y-r.y*.55+r.y*.68*math.cos(a),
              c.z+r.z*.78*math.sin(a)) for a in [i*math.tau/12 for i in range(13)]]
        return base.combine_geometry(lobe,*_path(rim,.0030))
    if name.startswith("CLO_VestButton."):
        _,_,c=_bounds(geometry)
        return detail.outward(base.make_ellipsoid(c,(.0065,.003,.0065),10,5))
    return geometry


def finish_surfaces(result):
    """Smooth curved skin/glass, retaining cloth facets and hard sole edges."""
    for part in result.parts:
        name=part.obj.name
        smooth=name.startswith(("GEO_Head","GEO_Neck","FACE_","GEO_Hand.",
                                "GEO_Thumb.","GEO_Foot.","GEO_Torso","GEO_Pelvis",
                                "GEO_UpperArm.","GEO_Forearm.","GEO_Thigh.",
                                "GEO_Shin.","CLO_Vest"))
        if smooth:
            for polygon in part.obj.data.polygons:
                polygon.use_smooth=len(polygon.vertices)<=4


def assign_surface_uv(obj, region, atlas_size, prop_name):
    """Full-density front X/Z UVs and a continuous cylindrical skin island.

    The legacy shoe-oriented box mapper projects front faces through X/Y;
    that removes almost all vertical artwork from a shirt or a human face.
    """
    mesh=obj.data
    layer=mesh.uv_layers.new(name="UVMap")
    obj[prop_name]=region.name
    points=[obj.matrix_world@vertex.co for vertex in mesh.vertices]
    lo=Vector(tuple(min(p[i] for p in points) for i in range(3)))
    hi=Vector(tuple(max(p[i] for p in points) for i in range(3)))
    for polygon in mesh.polygons:
        local=[]
        normal=obj.matrix_world.to_3x3()@polygon.normal
        for index in polygon.loop_indices:
            point=points[mesh.loops[index].vertex_index]
            if region.kind=="head":
                u=.5+math.atan2(point.x-.006,-(point.y+.028))/math.tau
                v=(point.z-1.5196)/(.2274)
            else:
                # Front/back keep height. End caps and the sides have their
                # own dominant plane, each using the whole padded cell.
                axis=max(range(3),key=lambda i:abs(normal[i]))
                a,b=((1,2) if axis==0 else (0,2) if axis==1 else (0,1))
                u=(point[a]-lo[a])/max(1e-6,hi[a]-lo[a])
                v=(point[b]-lo[b])/max(1e-6,hi[b]-lo[b])
            local.append([index,max(0,min(1,u)),max(0,min(1,v))])
        if region.kind=="head" and max(p[1] for p in local)-min(p[1] for p in local)>.5:
            for point in local:
                if point[1]<.5: point[1]=1
        for index,u,v in local:
            layer.data[index].uv=((region.x+3+u*(region.width-6))/atlas_size,
                                  (region.y+3+v*(region.height-6))/atlas_size)
    layer.active_render=True
