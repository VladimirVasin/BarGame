"""The fisherman's sculpted face and two physical grips on his existing rod.

Grip construction
uses the authored FishermanLean pose, then returns every vertex to its own
canonical hand's bind space; neither the shared rig nor the prop moves.
"""
from __future__ import annotations

import math
from mathutils import Vector

import npc_detail_geometry as detail

MOUTH_RAISE = .075  # Metres in the final model/head bind space.
BEARD_DROP = .018  # The accepted moustache stays fixed above the sculpted lip.
PIPE_INLET_BIND = (.00688, -.1212, 1.5016)  # Existing shared smoking_pipe stem.
PIPE_SOCKET_BIND = (.002, -.141, 1.538)
PIPE_SCALE = .72


def mouth_position(result):
    """Sample the lip centre where the pipe and smoke meet the sculpt."""
    face = next(part.obj for part in result.parts if part.obj.name == "GEO_FaceSurface")
    points = [face.matrix_world @ v.co for v in face.data.vertices]
    lip = min(points, key=lambda p: abs(p.x)+abs(p.z-1.5766))
    return [round(value, 9) for value in lip]


def pipe_mount_offset(result):
    """Total bind-space prop translation: inlet touches the real upper lip."""
    face=next(part.obj for part in result.parts if part.obj.name == "GEO_FaceSurface")
    points=[face.matrix_world @ vertex.co for vertex in face.data.vertices]
    x=PIPE_INLET_BIND[0]
    z=mouth_position(result)[2]+.005
    for polygon in face.data.polygons:
        ids=polygon.vertices
        for corners in ((ids[0], ids[j], ids[j+1]) for j in range(1, len(ids)-1)):
            a,b,c=(points[i] for i in corners)
            det=(b.z-c.z)*(a.x-c.x)+(c.x-b.x)*(a.z-c.z)
            if abs(det)<1e-12: continue
            wa=((b.z-c.z)*(x-c.x)+(c.x-b.x)*(z-c.z))/det
            wb=((c.z-a.z)*(x-c.x)+(a.x-c.x)*(z-c.z))/det
            wc=1-wa-wb
            if min(wa,wb,wc)>=-1e-6:
                y=wa*a.y+wb*b.y+wc*c.y-.001
                target=Vector((x,y,z))
                socket=Vector(PIPE_SOCKET_BIND)
                scaled_inlet=socket+PIPE_SCALE*(Vector(PIPE_INLET_BIND)-socket)
                return [round(value,9) for value in target-scaled_inlet]
    raise RuntimeError("Pipe inlet target lies outside the sculpted lip surface")


def beard_geometry(name, result):
    """A short full beard and two moustache lobes, built as hair masses.

    Construction is in the final canonical head space. Invert the existing
    headwear remap only at the return boundary so add_part still applies it
    once, like every other part. This is intentionally not a clothing loft.
    """
    mouth = 1.5016 + MOUTH_RAISE
    if name == "ACC_Beard":
        import bpy
        bpy.context.view_layer.update()
        head=next(part.obj for part in result.parts if part.obj.name == "GEO_Head")
        face = next(part.obj for part in result.parts if part.obj.name == "GEO_FaceSurface")
        skull, triangles = [], []
        for obj in (head, face):
            start = len(skull)
            skull.extend(obj.matrix_world @ v.co for v in obj.data.vertices)
            triangles.extend((start+p.vertices[0], start+p.vertices[i], start+p.vertices[i+1])
                             for p in obj.data.polygons for i in range(1,len(p.vertices)-1))
        def skull_width(z):
            intersections=[]
            for a,b in ((skull[edge.vertices[0]],skull[edge.vertices[1]]) for edge in head.data.edges):
                if abs(a.z-b.z)>1e-9 and min(a.z,b.z)<=z<=max(a.z,b.z):
                    intersections.append(abs(a.x+(b.x-a.x)*(z-a.z)/(b.z-a.z)))
            return max(intersections) if intersections else None
        def skull_front(x,z):
            hits=[]
            for ids in triangles:
                a,b,c=(skull[i] for i in ids)
                det=(b.z-c.z)*(a.x-c.x)+(c.x-b.x)*(a.z-c.z)
                if abs(det)<1e-12: continue
                wa=((b.z-c.z)*(x-c.x)+(c.x-b.x)*(z-c.z))/det
                wb=((c.z-a.z)*(x-c.x)+(a.x-c.x)*(z-c.z))/det
                wc=1-wa-wb
                if min(wa,wb,wc)>=-1e-6:
                    hits.append(wa*a.y+wb*b.y+wc*c.y)
            return min(hits) if hits else None
        front = []
        columns, rows = 13, 5
        fringe = (.002, -.002, .002, -.004, .001, -.002, -.004,
                  .001, -.003, .002, -.001, .003, .001)
        for row in range(rows):
            t = row/(rows-1)
            half_width = .028 + .039*t
            outer_z=(mouth-.080+.028)*(1-t)+(mouth-.009+.049)*t-BEARD_DROP
            outline=skull_width(outer_z)
            side_weight=min(1.,t/.75)
            if outline is not None:
                half_width += (outline+.003-half_width)*side_weight
            for column in range(columns):
                u = column/(columns-1)*2-1
                bottom = mouth-.080 + .028*abs(u)**1.2 + fringe[column]
                top = mouth-.009 + .049*abs(u)**1.65
                z = bottom+(top-bottom)*t
                y = -.133 + .045*abs(u)**1.75
                y -= .006*math.sin(math.pi*t)
                y += .003*math.cos(column*math.pi)*math.sin(math.pi*t)
                x=u*half_width
                outline_at_z=skull_width(z-BEARD_DROP)
                if outline_at_z is not None:
                    sample_x=max(-outline_at_z*.97,min(outline_at_z*.97,x))
                    skin=skull_front(sample_x,z-BEARD_DROP)
                    if skin is not None:
                        edge=max(0.,min(1.,(abs(u)-.55)/.45))
                        edge=edge*edge*(3-2*edge)*side_weight
                        # Turn around the actual jaw, rather than extending a
                        # flat white plate sideways beneath the hood.
                        y += (skin-.003-y)*edge
                front.append(Vector((x,y,z)))
        # The lowered hair still grows from the jaw: bury its upper rear
        # surface into the chin instead of suspending a separate shell.
        back = [p+Vector((0,.022+.022*(index//columns/(rows-1))**2,0))
                for index,p in enumerate(front)]
        count=len(front)
        faces=[]
        for row in range(rows-1):
            for column in range(columns-1):
                a=row*columns+column; b=a+columns
                faces.extend(((a,a+1,b+1,b),(a+count,b+count,b+1+count,a+1+count)))
        boundary=list(range(columns))
        boundary += [row*columns+columns-1 for row in range(1,rows)]
        boundary += list(range(count-2,count-columns-1,-1))
        boundary += [row*columns for row in range(rows-2,0,-1)]
        for a,b in zip(boundary,boundary[1:]+boundary[:1]):
            faces.append((a,b,b+count,a+count))
        geometry=detail.outward((front+back,faces))
    elif name == "ACC_Moustache":
        import bpy
        bpy.context.view_layer.update()
        face = next(part.obj for part in result.parts if part.obj.name == "GEO_FaceSurface")
        skin_points = [face.matrix_world @ vertex.co for vertex in face.data.vertices]
        def skin_y(x,z):
            for polygon in face.data.polygons:
                ids=polygon.vertices
                for corners in ((ids[0], ids[j], ids[j+1]) for j in range(1, len(ids)-1)):
                    a,b,c=(skin_points[i] for i in corners)
                    det=(b.z-c.z)*(a.x-c.x)+(c.x-b.x)*(a.z-c.z)
                    if abs(det)<1e-12: continue
                    wa=((b.z-c.z)*(x-c.x)+(c.x-b.x)*(z-c.z))/det
                    wb=((c.z-a.z)*(x-c.x)+(a.x-c.x)*(z-c.z))/det
                    wc=1-wa-wb
                    if min(wa,wb,wc)>=-1e-6:
                        return wa*a.y+wb*b.y+wc*c.y
            raise RuntimeError(f"Moustache root is outside its actual skin patch: {x}, {z}")
        pieces=[]
        for sign in (-1,1):
            rings=[]
            for x,dz,radius,depth in ((.002,.007,.002,.001),(.010,.009,.004,.0025),
                                      (.020,.008,.0042,.0025),(.032,.006,.0026,.0017),
                                      (.040,.004,.0007,.0005)):
                ring=[]
                for j in range(9):
                    a=math.tau*j/9
                    px=sign*x
                    pz=mouth+dz+radius*math.sin(a)
                    # The rear surface follows the actual triangulated skin
                    # at 1 mm clearance, not a guessed constant depth plane.
                    py=skin_y(px,pz)-.001-depth*(1+math.cos(a))
                    ring.append((px,py,pz))
                rings.append(ring)
            pieces.append(detail.loft(rings))
        points,faces=[],[]
        for vertices,polygons in pieces:
            offset=len(points); points.extend(vertices)
            faces.extend(tuple(index+offset for index in polygon) for polygon in polygons)
        geometry=(points,faces)
    elif name.startswith("ACC_BeardLock"):
        index=int(name[len("ACC_BeardLock")])
        sign=1 if name.endswith(".L") else -1
        # Follow the beard's OWN curved front, not a parallel plane. Shallow,
        # short ridges are embedded in the chin and cannot become loose fangs.
        u=sign*(.12+index*.23)
        def on_beard(t):
            bottom=mouth-.080+.028*abs(u)**1.2
            top=mouth-.009+.049*abs(u)**1.65
            y=-.133+.045*abs(u)**1.75-.006*math.sin(math.pi*t)+.001
            return (u*(.028+.039*t),y,bottom+(top-bottom)*t)
        geometry=detail.segment(on_beard(.72),on_beard(.30),
            ((0,.002,.40),(.35,.003,.42),(.70,.002,.35),(1,.0006,.32)),7)
    else:
        return None
    scale_x=.80 if name == "ACC_Moustache" else .86
    points,faces=geometry
    if name.startswith("ACC_Beard"):
        points=[p-Vector((0,0,BEARD_DROP)) for p in points]
    return ([Vector((p.x/scale_x,(p.y+.020)/.92-.040,
                     1.75-(1.75-p.z)/.90)) for p in points],faces)


def _tube(points, radii, axis, sides=8):
    rings = []
    for i, (point, radius) in enumerate(zip(points, radii)):
        direction = points[min(i+1,len(points)-1)]-points[max(0,i-1)]
        across = (axis-direction.normalized()*axis.dot(direction.normalized())).normalized()
        normal = direction.normalized().cross(across)
        rings.append([point+radius*(across*math.cos(math.tau*j/sides)+normal*math.sin(math.tau*j/sides))
                      for j in range(sides)])
    return detail.loft(rings)


def _pipe_bowl_frame():
    start,end=Vector((.022,-.252,1.428)),Vector((.024,-.262,1.492))
    axis=(end-start).normalized()
    rotation=axis.to_track_quat("Z","Y")
    return start,end,axis,rotation@Vector((1,0,0)),rotation@Vector((0,1,0))


def pipe_bowl_geometry():
    """Preserve the old outer octagon, opening a real cavity below its rim."""
    start,end,axis,basis_x,basis_y=_pipe_bowl_frame()
    points=[]
    for center,radius in ((start,.026),(end,.030),(end,.024),(end-axis*.022,.019)):
        points.extend(center+radius*(basis_x*math.cos(math.tau*i/8)+
                                     basis_y*math.sin(math.tau*i/8)) for i in range(8))
    faces=[tuple(reversed(range(8)))]
    for a,b in ((0,8),(8,16),(16,24)):
        faces.extend((a+i,a+(i+1)%8,b+(i+1)%8,b+i) for i in range(8))
    faces.append(tuple(range(24,32)))
    return detail.outward((points,faces))


def pipe_ember_geometry():
    """Five broken, shallow coals with visible gaps in the existing bowl.

    The coals fit the hollow bowl and lie below the lip. The part-center
    runtime light/smoke anchor follows their recessed center automatically.
    """
    # Adjacent fractured cells, not five regularly spaced round dots. Their
    # shared split lines leave narrow seams; different cell areas and sloping
    # caps make one irregular bed of coal inside the existing bowl.
    outline=[Vector(p) for p in ((-1,-.45),(-.65,-1),(.35,-1),(1,-.6),
                                 (1,.38),(.56,1),(-.58,1),(-1,.53))]
    seeds=[Vector(p) for p in ((-.53,-.50),(.38,-.63),(.52,.32),
                               (-.06,.32),(-.66,.48))]
    def clip(poly, normal, limit):
        result=[]
        for a,b in zip(poly,poly[1:]+poly[:1]):
            da,db=a.dot(normal)-limit,b.dot(normal)-limit
            if da<=0: result.append(a)
            if (da<0)!=(db<0): result.append(a.lerp(b,da/(da-db)))
        return result
    cells=[]
    for seed in seeds:
        cell=outline[:]
        for other in seeds:
            if other==seed: continue
            cell=clip(cell,other-seed,(other.length_squared-seed.length_squared)*.5)
        cells.append(cell)
    centers=[sum(cell,Vector((0,0)))/len(cell) for cell in cells]
    def inset(scale):
        return [[c+(p-c)*scale for p in cell] for c,cell in zip(centers,cells)]
    def fill(polygons):
        area=sum(abs(sum(a.x*b.y-b.x*a.y for a,b in zip(poly,poly[1:]+poly[:1])))*.5
                 for poly in polygons)
        flat=[p for poly in polygons for p in poly]
        return area/((max(p.x for p in flat)-min(p.x for p in flat))*
                     (max(p.y for p in flat)-min(p.y for p in flat)))
    low,high=.5,1.
    for _ in range(28):
        middle=(low+high)*.5
        if fill(inset(middle))>.62: high=middle
        else: low=middle
    cells=inset((low+high)*.5)
    points,faces=[],[]
    for index,(cell,center) in enumerate(zip(cells,centers)):
        rings=[]
        z=(-.0006,.0003,-.0002,.0007,-.0001)[index]
        for scale,dz in ((.86,-.004),(1.,-.0005),(.91,.0035)):
            rings.append([Vector(((center.x+(p.x-center.x)*scale)*.018,
                                  (center.y+(p.y-center.y)*scale)*.018,
                                  z+dz+(.0008*math.sin(j*1.7+index) if dz>0 else 0)))
                          for j,p in enumerate(cell)])
        vertices,polygons=detail.loft(rings)
        offset=len(points); points.extend(vertices)
        faces.extend(tuple(i+offset for i in polygon) for polygon in polygons)
    lo=Vector(tuple(min(p[i] for p in points) for i in range(3)))
    hi=Vector(tuple(max(p[i] for p in points) for i in range(3)))
    _,top,axis,basis_x,basis_y=_pipe_bowl_frame()
    center=top-axis*.014
    extent=Vector((.030,.030,.010))
    normalized=[Vector(tuple(extent[i]*((p[i]-lo[i])/(hi[i]-lo[i])-.5)
                             for i in range(3))) for p in points]
    points=[center+basis_x*p.x+basis_y*p.y+axis*p.z for p in normalized]
    return points,faces


def rod_reel_geometry(api):
    """Small spinning reel in the clear span between the two existing grips.

    Author in metres along/below/across the posed rod, then return to the
    legacy prop source space. This measured inverse frame preserves the
    unchanged right-hand pose/anatomy; raw source -Z is NOT below the rod.
    """
    parts=[
        api.make_frustum_between((.034,.019,0),(.063,.019,0),.004,.004,6,1),
        api.make_frustum_between((.048,.018,0),(.043,.042,0),.0045,.005,6,1),
        api.make_ellipsoid((.039,.052,0),(.016,.017,.014),10,5),
        api.make_profiled_segment((.048,.052,0),(.076,.052,0),
            ((0,.014,1),(.14,.020,1),(.27,.015,1),(.73,.014,1),(.86,.019,1),(1,.016,1)),12),
        api.make_frustum_between((.036,.052,.010),(.036,.052,.030),.004,.003,6,1),
        api.make_frustum_between((.036,.052,.030),(.022,.069,.030),.003,.003,6,1),
        api.make_frustum_between((.022,.069,.029),(.022,.069,.041),.0055,.005,8,1),
    ]
    points,faces=api.combine_geometry(*parts)
    origin=Vector(api.ROD_GRIP)
    along=Vector((.134391770,-.992431819,.258445919))
    down=Vector((-.792822003,.022809170,.623696268))
    across=Vector((-.440019608,-.314534187,-.748090386))
    return detail.outward(([origin+along*p.x+down*p.y+across*p.z for p in points],faces))


def _gripping_hand(side, wrist, center, axis, radius, api):
    """Palm against the flank, fingers under the cane, thumb pointing up it."""
    up = Vector((0,0,1))
    up = (up - axis*axis.dot(up)).normalized()
    outside = axis.cross(up) * (1 if side == "R" else -1)
    if (wrist-center).dot(outside) < .040:
        raise RuntimeError("Fisherman's wrist is on the wrong side of the handle")
    knuckles = center + outside*(radius+.009) - up*.003
    direction = (knuckles-wrist).normalized()
    across = (axis-direction*axis.dot(direction)).normalized()
    normal = direction.cross(across).normalized()
    rings = []
    for t,width,depth in ((-.43,.022,.017),(-.1,.022,.016),(.16,.025,.016),
                          (.53,.032,.017),(.85,.035,.015),(1,.032,.011)):
        c = wrist.lerp(knuckles,t)
        edge = across.lerp(axis,max(0.,t)).normalized()
        rings.append([c+edge*width*math.cos(math.tau*j/12)+normal*depth*math.sin(math.tau*j/12)
                      for j in range(12)])
    pieces = [detail.loft(rings)]
    for index, offset in enumerate((.025,.008,-.009,-.024)):
        size = (1.,1.04,.96,.84)[index]
        # The little finger of the forward hand straddles the wider cork.
        r = (.019 if side=="L" and index==3 else radius) + .0069*size
        angles = (-.20,.38,.82,1.40,1.95,(2.55,2.70,2.59,2.38)[index])
        angles += (angles[-1]+.15, angles[-1]+.24)
        path = [center+axis*offset+(r-max(0,i-4)*.0008)*(outside*math.cos(a)-up*math.sin(a))
                for i,a in enumerate(angles)]
        pieces.append(_tube(path,tuple(size*v for v in (.0084,.0086,.0077,.0076,.0069,.006,.004,.002)),axis,10))
    # The thenar pad leads onto the upper quadrant. Neither thumb hooks
    # back over the index finger. Keep the last rings available to QA.
    # The near wrist is high and close to the cork. Start its pad
    # slightly behind the knuckle line to avoid bending the thumb down.
    root = wrist.lerp(knuckles,.40)
    root += axis*((-.002 if side=="R" else -.014) - axis.dot(root-center))
    thumb = [root+up*.004,
             center+axis*.017+outside*(radius+.011)+up*(radius+.001),
             center+axis*.033+outside*(radius*.74)+up*(radius+.005),
             center+axis*.046+outside*.007+up*(radius+.008),
             center+axis*.055+outside*.004+up*(radius+.008),
             center+axis*.060+outside*.003+up*(radius+.007),
             center+axis*.062+outside*.003+up*(radius+.0065)]
    pieces.append(_tube(thumb,(.015,.014,.011,.010,.009,.006,.003),up,10))
    return api.combine_geometry(*pieces)


def fit_grips(builder, api):
    """Close both hands about the same world-space rod and preserve the wrists."""
    rig = builder.result.rig
    api.reset_pose(rig)
    api.apply_pose(rig, api.fisherman_base_pose())
    deltas = {side: rig.pose.bones[f"hand.{side}"].matrix @
              rig.data.bones[f"hand.{side}"].matrix_local.inverted() for side in ("L", "R")}
    def rod_bind(p):
        return builder.remap_geometry_point(p, "hand.R", "signature_silhouette", "ACC_RodGrip")
    rod_origin = deltas["R"] @ rod_bind(api.ROD_GRIP)
    rod_tip = deltas["R"] @ rod_bind(api._rod_along(1))
    axis = (rod_tip-rod_origin).normalized()
    head_delta = rig.pose.bones["head"].matrix @ rig.data.bones["head"].matrix_local.inverted()
    look = (head_delta.to_3x3() @ Vector((0,-1,0))).normalized()
    replacements = {}
    contact_centers = {}
    measurements = []
    for side in ("R", "L"):
        bone = api.BONE_BY_NAME[f"hand.{side}"]
        wrist = deltas[side] @ Vector(bone.head)
        preferred = deltas[side] @ Vector(bone.head).lerp(Vector(bone.tail), .55)
        center = rod_origin + axis*(.12 if side=="L" else (preferred-rod_origin).dot(axis))
        along = (center-rod_origin).dot(axis)
        radius = .0195 if side=="R" else .013
        geometry = _gripping_hand(side,wrist,center,axis,radius,api)
        inverse = deltas[side].inverted()
        replacements[side]=([inverse@p for p in geometry[0]],geometry[1])
        contact_centers[side]=inverse@center
        measurements.append((side,round(along,5),round((wrist-center).length,5)))
    largest_error = 0.0
    # The authored breath/lift keys move both grips with the chest. Prove
    # that the real second contact never drifts off the right-hand rod axis.
    for _, pose in api.animation_keys()["FishermanLean"]:
        api.reset_pose(rig)
        api.apply_pose(rig, pose)
        motion = {side: rig.pose.bones[f"hand.{side}"].matrix @
                  rig.data.bones[f"hand.{side}"].matrix_local.inverted() for side in ("L", "R")}
        start = motion["R"]@rod_bind(api.ROD_GRIP)
        direction = ((motion["R"]@rod_bind(api._rod_along(1)))-start).normalized()
        for side in ("L", "R"):
            offset = motion[side]@contact_centers[side]-start
            largest_error=max(largest_error,(offset-direction*offset.dot(direction)).length)
    if largest_error > .0001:
        raise RuntimeError(f"Fisherman closed grip escapes its rod during the authored breath: {largest_error}")
    api.reset_pose(rig)
    for side, geometry in replacements.items():
        obj=next(p.obj for p in builder.result.parts if p.obj.name==f"GEO_Hand.{side}")
        detail.replace_mesh(obj,geometry)
        for polygon in obj.data.polygons:
            polygon.use_smooth = len(polygon.vertices)==4
        obj["bp_thumb_rings"] = (7,10)
        obj["bp_grip_axis"]="fishing_rod"
        obj["bp_grip_closed_fingers"]=4
    print(f"  Fisherman grip stations/wrist reaches: {measurements}; contact error={largest_error:.7f}m; face look Z={look.z:.5f}")


def add_preview_props(result, presentation, api):
    """Show the existing pipe and rod in Blender without publishing props."""
    import bpy
    for prop in api.HAND_PROPS:
        if prop.id not in {"fishing_rod", "smoking_pipe"}:
            continue
        source = api.hand_prop_rest_geometry(prop)
        for part in prop.parts:
            points, faces = source[part.name]
            if prop.id == "smoking_pipe":
                offset=Vector(pipe_mount_offset(result))
                socket=Vector(PIPE_SOCKET_BIND)
                points = [socket+offset+PIPE_SCALE*(p-socket) for p in points]
            mesh=bpy.data.meshes.new("PREVIEW_"+part.name)
            mesh.from_pydata(points, [], faces)
            mesh.update()
            obj=bpy.data.objects.new("PREVIEW_"+part.name, mesh)
            presentation.objects.link(obj)
            obj.parent=result.rig
            obj.color=api.PALETTE[part.palette]
            obj.data.materials.append(result.material)
            obj.vertex_groups.new(name=prop.bone).add(list(range(len(points))),1.,"REPLACE")
            obj.modifiers.new("PreviewRig","ARMATURE").object=result.rig

def build_slicker(builder, api):
    """A single cut from hem through the storm flap to the neck, in bind metres."""
    from staged_male_anatomy import fit_cloth

    # Height, radii, back offset. The outward turn below the shoulder
    # blades is the folded edge of the yoke, part of the same surface.
    stations = (
        (.728,.243,.172,.018), (.735,.248,.175,.018), (.748,.249,.175,.018),
        (.759,.246,.172,.018), (.835,.239,.169,.017), (.910,.231,.163,.015),
        (.972,.222,.158,.012), (1.015,.218,.154,.010), (1.064,.214,.150,.008),
        (1.095,.213,.149,.007), (1.125,.216,.153,.006), (1.151,.215,.151,.006),
        (1.195,.220,.155,.005), (1.245,.226,.158,.002), (1.250,.233,.167,.002),
        (1.260,.234,.168,.002), (1.273,.233,.165,.002), (1.324,.236,.163,.002),
        (1.376,.232,.153,.001), (1.410,.228,.144,.000), (1.439,.202,.129,.000),
        (1.458,.146,.104,.000), (1.466,.083,.079,.000))
    for part in builder.result.parts:
        if part.obj.name.startswith(("CLO_Sleeve", "CLO_HoodShell", "CLO_BootShaft", "GEO_Boot.")):
            for polygon in part.obj.data.polygons:
                polygon.use_smooth = len(polygon.vertices)==4
    sides = 32
    rings = []
    for z, rx, ry, cy in stations:
        ring = []
        for j in range(sides):
            angle = math.tau * j / sides
            x, back = math.sin(angle), -math.cos(angle)
            skirt = max(0., min(1., (1.10-z)/.28))
            fold = .022*math.cos(8*angle+.35+1.4*(z-.8)) + .012*math.sin(5*angle-.7)
            ripple = 1 + fold*(.34 + skirt + .48*max(0., back))
            # Bias the gathered hem and draw the flap down over the spine.
            height = z + skirt*(.006*math.cos(4*angle+.6)-.012*back)
            height -= .037*max(0.,back)**4*math.exp(-((z-1.25)/.066)**2)
            height += .013*x*math.exp(-((z-1.11)/.071)**2)
            p = Vector((rx*x*ripple, cy+ry*back*ripple, height))
            ring.append(fit_cloth(p, padding=.48))
        rings.append(ring)

    def sew(name, geometry, palette, bone="spine", role="clothing_detail"):
        obj = builder.add_part(name, geometry, bone, role, palette, bind_space=True)
        obj["bp_joint_surface"] = True
        obj.vertex_groups.clear()
        groups = [obj.vertex_groups.new(name=b) for b in ("pelvis", "spine", "chest")]
        for v in obj.data.vertices:
            z = (v.co + obj.location).z
            hip = min(1., max(0., (1.114-z)/.22))
            chest = min(1., max(0., (z-1.108)/.20))
            for group, weight in zip(groups, (hip, 1-hip-chest, chest)):
                if weight > .000001:
                    group.add([v.index], weight, "REPLACE")
        for polygon in obj.data.polygons:
            polygon.use_smooth = len(polygon.vertices) == 4
        return obj

    coat = sew("CLO_Slicker", detail.loft(rings), "slicker", role="signature_silhouette")
    # Keep a crisp downturn on the storm flap and hem.
    for edge in coat.data.edges:
        a,b = edge.vertices
        if a//sides == b//sides and a//sides in (1, 13, 14):
            edge.use_edge_sharp = True

    def front(u, row, depth):
        j = math.floor(u)
        p = rings[row][j].lerp(rings[row][j+1], u-j)
        return p + Vector((0,-depth,0))

    # Sample every seam from the actual shell. The placket, snaps and
    # pocket bellows share its weights through both bending zones.
    def strip(rows, start, end, inset, relief):
        steps = max(2, math.ceil(end-start)*2)
        columns = [start+(end-start)*j/steps for j in range(steps+1)]
        return detail.loft([[front(u, i, relief) for u in columns] +
                            [front(u, i, inset) for u in reversed(columns)] for i in rows])

    sew("CLO_SlickerPlacket", strip(range(1,22), -.36, .54, -.004, .007), "slicker_light")
    snaps = []
    for row in (4, 6, 9, 12, 17, 19):
        p = front(.11,row,.006)
        snaps.append(detail.segment(p, p+Vector((0,-.005,0)),
                                    ((0,.008,1),(.64,.008,1),(1,.006,1)),10))
    sew("ACC_SlickerClasps", api.combine_geometry(*snaps), "rod_reel")
    for side, sign in (("L",1),("R",-1)):
        lo,hi = sorted((sign*1.65,sign*5.0))
        sew("CLO_SlickerPocket."+side, strip(range(5,9),lo,hi,-.005,.011), "slicker")
        sew("CLO_SlickerPocketFlap."+side, strip((7,8),lo-.08,hi+.08,-.003,.017), "slicker_light")
        cord = [Vector((sign*.063,-.103,1.465)), Vector((sign*.062,-.130,1.421)),
                front(sign*1.32,18,.012), front(sign*1.48,17,.013),
                front(sign*1.65,16 if sign>0 else 15,.013)]
        sew("ACC_HoodCord."+side, _tube(cord,(.005,.004,.004,.004,.006),Vector((1,0,0))),
            "slicker_dark", "chest", "surface_detail")
