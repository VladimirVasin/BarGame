"""The two checkpoint portraits, in the common guard bind space."""
import math

from mathutils import Vector
from mathutils.bvhtree import BVHTree

import default_male_face as face
import npc_detail_geometry as geo
import staged_male_anatomy
from player_anatomy import bell

EXPRESSIONS = (*face.NAMES[:7], "Face.Glance", "Face.Warmth")


def skull(senior):
    # Different jaw, brow, temple and chin profiles. The rear uses these same
    # stations so neither a turn nor a speaking pose can split the temples.
    return tuple((z, broad if senior else lean, depth, cy)
                 for z, broad, lean, depth, cy in (
        (1.465, .039, .035, .052, -.034),
        (1.486, .068, .062, .075, -.031),
        (1.512, .092, .077, .087, -.023),
        (1.541, .103, .091, .096, -.018),
        (1.570, .106, .100, .103, -.016),
        (1.598, .109, .106, .109, -.014),
        (1.625, .107, .103, .111, -.012),
        (1.654, .105, .103, .110, -.010),
        (1.684, .099, .097, .101, -.007),
        (1.710, .079, .078, .086, -.003),
        (1.728, .046, .043, .055, .002),
        (1.735, .008, .008, .009, .002)))


def stubble(points, polygons, uv, keys):
    """A continuous cut along the chin. Interpolate every pose at the cut."""
    level = [z - 1.711 - .023*min(1., abs(x)/.082)**1.6 + max(0., y+.068)
             for x,y,z in points]
    cuts, faces, colours = {}, [], []
    cursor = 0
    for poly in polygons:
        colour = uv[cursor]
        cursor += len(poly)
        if int(colour[0]*12) != 10:
            faces.append(poly)
            colours.extend([colour]*len(poly))
            continue
        halves = ([], [])
        for a,b in zip(poly, poly[1:]+poly[:1]):
            halves[level[a]<0].append(a)
            if (level[a]<0) == (level[b]<0):
                continue
            edge = (min(a,b),max(a,b))
            if edge not in cuts:
                t = level[a]/(level[a]-level[b])
                cuts[edge] = len(points)
                for array in (points, *keys.values()):
                    array.append(array[a].lerp(array[b], t))
            for half in halves:
                half.append(cuts[edge])
        for half, tint in zip(halves, (colour, (11.5/12,.9375))):
            if len(half) >= 3:
                faces.append(tuple(half))
                colours.extend([tint]*len(half))
    return faces, colours


def relief(points, polygons, uv, keys, senior):
    """Taper the brows and lids, binding them to their moving skin triangles."""
    surface = BVHTree.FromPolygons(points, polygons)
    uv[:] = [(10.5/12,.9375) if int(u*12)==4 else (u,v) for u,v in uv]

    def ridge(path, sign, colour, depth):
        rings = []
        for x, z, radius in path:
            x *= sign
            hit, normal, poly, _ = surface.ray_cast(Vector((x,-.30,z)), Vector((0,1,0)))
            if hit is None:
                raise RuntimeError("Missing cheek surface")
            # Interpolate on the closest triangle fan in the x/z projection.
            indices = polygons[poly]
            for i in range(1,len(indices)-1):
                tri = (indices[0],indices[i],indices[i+1])
                a,b,c = (points[k] for k in tri)
                v,w,q = b-a, c-a, hit-a
                det = v.x*w.z-v.z*w.x
                if abs(det)<1e-10:
                    continue
                u = (q.x*w.z-q.z*w.x)/det
                t = (v.x*q.z-v.z*q.x)/det
                if min(1-u-t,u,t) >= -.001:
                    break
            for offsets in keys.values():
                delta = sum((offsets[k]*f for k,f in zip(tri,(1-u-t,u,t))),Vector())
                offsets.extend([delta]*6)
            rings.append([(x,hit.y-depth*math.cos(j*math.pi/3),
                           z+radius*math.sin(j*math.pi/3)) for j in range(6)])
        vertices, faces = geo.loft(rings)
        for f in faces:
            polygons.append(tuple(k+len(points) for k in f))
            uv.extend([((colour+.5)/12,.9375)]*len(f))
        points.extend(vertices)

    for sign in (-1,1):
        if senior:
            brow = [(.013,1.819,.001),(.020,1.820,.0048),(.031,1.823,.0054),
                    (.042,1.826,.0049),(.053,1.825,.0035),(.066,1.819,.0005)]
        else:
            brow = [(.014,1.827,.0006),(.021,1.828,.0034),(.033,1.829,.004),
                    (.044,1.831,.0036),(.053,1.830,.0022),(.062,1.826,.0004)]
        ridge([(x,z+(.002 if sign>0 else 0),r) for x,z,r in brow],sign,4,.0029)
        # Lower eyelid and a shallower, shorter fold on the young face.
        ridge([(.020,1.801,.0002),(.029,1.798,.0011),(.038,1.796,.0014),
               (.047,1.797,.0011),(.055,1.801,.0002)],sign,10,.0011)
        if senior:
            ridge([(.022,1.795,.0002),(.034,1.789,.0011),(.046,1.790,.0008),
                   (.057,1.794,.0003)],sign,10,.001)
            ridge([(.058,1.802,.0002),(.065,1.801,.0012),(.072,1.798,.0003)],sign,10,.0014)


def head(builder, base, tube, senior):
    rows = skull(senior)

    def profile(point):
        x, y, z = point
        a = abs(x)
        nasal = bell(a, 0, .015) * bell(z, 1.578, .028)
        cheek = bell(a, .054, .024) * bell(z, 1.582, .016)
        orbit = bell(a, .037, .023)
        brow = orbit * bell(z, 1.632, .013)
        chin = bell(a, 0, .039) * bell(z, 1.495, .017)
        # Preserve the anterior/posterior seam at 72 degrees.
        front = max(0., min(1., (-y-.058)/.035))
        if senior:
            y -= front*(.004*nasal + .006*brow + .005*chin + .004*cheek)
            z -= front*(.002*nasal + .0015*brow + .002*bell(a,.026,.013)*bell(z,1.537,.012))
            y += front*.003*orbit*bell(z,1.598,.005)
        else:
            y += front*(.005*nasal - .006*cheek + .006*bell(a,.048,.024)*bell(z,1.546,.021))
            z += front*(.002*nasal + (.003 if x > 0 else .001)*brow)
        # Form the tip, alae, philtrum, lip corners and curved eye openings.
        y += front*(.005*bell(a,0,.013)*bell(z,1.565,.007)
                    - .005*bell(a,.012,.007)*bell(z,1.567,.006)
                    - .004*bell(a,.006,.004)*bell(z,1.548,.008))
        x += front*(.0018 if senior else -.0008)*bell(z,1.581,.027)*bell(a,0,.013)
        y -= front*(.006 if senior else .004)*bell(a,.029,.011)*bell(z,1.537,.017)
        y -= front*(.005 if senior else .003)*orbit*bell(z,1.618,.004)
        y += front*.003*orbit*bell(z,1.623,.003)
        z += front*(.0013 if senior else .0024)*bell(a,.043,.014)*bell(z,1.617,.003)
        z -= front*.0016*bell(a,.034,.012)*bell(z,1.607,.003)
        # The iris narrows at the eyelid margins, rather than running
        # straight across the full height of the eye.
        rim = bell(abs(z-1.612),.006,.003)*bell(a,.038,.011)
        x -= front*rim*(x-math.copysign(.0375,x))*.36
        return Vector((x, y, z + .192))

    (points, polygons), uv, keys = staged_male_anatomy.mapped_face(rows, profile)
    # Set the resting sagittal contour separately from lip articulation.
    # The philtrum meets the base of the nose, the closed lips sit just
    # forward of it and the chin supports them below a shallow fold.
    depths = (.086,.126,.130,.124,.125,.128,.124,.123,.124,.129,.128,.126,.128)
    midline = [p.copy() for p in points if abs(p.x)<.003][:len(depths)]
    offsets = [p.y + d + (.0015 if senior else 0) for p,d in zip(midline, depths, strict=True)]
    for point in points:
        if point.z > midline[-1].z+.001 or point.y > -.060:
            continue
        i = min(range(len(depths)), key=lambda k: abs(midline[k].z-point.z))
        point.y -= offsets[i]*bell(point.x,0,.023 if i>2 else .044)
        if 3 <= i <= 11:
            # The mouth narrows into the cheeks and closes at the corners.
            corner = min(1.,abs(point.x)/.029)**2 * bell(abs(point.x),.024,.018)
            point.z += (1.729-point.z)*corner*.42
    # Allow a slight rounding in speech, without pushing the entire mouth out.
    for delta in keys["Face.Round"]:
        delta.y *= .54
    # Move both irises together along the surface. This is a glance towards
    # the other post, with the standing senior on the north side of the road.
    glance, warmth = [], []
    for x, y, z in points:
        a = abs(x)
        front = max(0., min(1., (-y-.057)/.036))
        iris = bell(a,.0375,.010)*bell(z,1.804,.008)*front
        dx = (.0045 if senior else -.0052)*iris
        glance.append(Vector((dx, dx*x/.099, (.0007 if senior else -.0006)*iris)))
        corner = bell(a,.027,.015)*bell(z,1.729,.014)
        cheek = bell(a,.048,.024)*bell(z,1.761,.024)
        lid = bell(a,.039,.016)*bell(z,1.795,.006)
        brow = bell(a,.023,.019)*bell(z,1.824,.010)
        lift = (.0038 if senior else .0065) * (1. if x > 0 else .84)
        warmth.append(front * Vector((math.copysign(.0028*corner, x),
            .002*corner - .0025*cheek, lift*corner + .003*cheek + .001*lid + .002*brow)))

    keys["Face.Glance"], keys["Face.Warmth"] = glance, warmth
    def mid(z0, z1):
        return [i for i,p in enumerate(points) if z0 <= p.z <= z1 and abs(p.x)<.014]
    nose_indices, mouth_indices, chin_indices = mid(1.753,1.770), mid(1.722,1.740), mid(1.675,1.705)
    if senior:
        polygons, uv = stubble(points, polygons, uv, keys)
    relief(points, polygons, uv, keys, senior)
    # Check the actual lip loop against the tip and chin, including speech.
    for expression in (None, *EXPRESSIONS):
        posed = points if not expression else [p+d for p,d in zip(points, keys[expression], strict=True)]
        tip, lip, chin = (-min(posed[i].y for i in group)
                          for group in (nose_indices, mouth_indices, chin_indices))
        if tip-lip < .012 or lip-chin > .006:
            raise ValueError(f"Guard profile protrudes in {expression}: {tip}, {lip}, {chin}")
    skin = builder.add("GEO_FaceSurface", (points, polygons), "head", "white", "facial_sculpt")
    triangles = skin.data.loop_triangles
    uv = [uv[i] for t in triangles for i in t.loops]
    skin.matrix_world.translation = skin.location
    geo.replace_mesh(skin, (points, [tuple(t.vertices) for t in triangles]))
    face.bind(skin, uv, keys)
    skin["bp_uv_contract"] = "solid_swatches"
    angles = [math.radians(72+i*216/16) for i in range(17)]
    vertices = [(rx*math.sin(a), cy-ry*math.cos(a), z+.192) for z,rx,ry,cy in rows for a in angles]
    faces = [(i,i+1,i+18,i+17) for i in range(17*(len(rows)-1)) if i%17<16]
    rear = builder.add("GEO_Head", (vertices, faces), "head", "skin", "body")
    for obj in (skin, rear):
        for poly in obj.data.polygons:
            poly.use_smooth = True
    neck = builder.add("GEO_Neck", geo.shell(((1.533,.096,.090,.004),
        (1.574,.089,.083,0), (1.62,.074,.070,-.004), (1.663,.064,.062,-.011),
        (1.706,.058,.059,-.011)),20), "neck", "skin", "body")
    builder.weight_height(neck, ((1.557,"chest"),(1.64,"neck"),(1.708,"head")))
    for side, sign in (("L",1),("R",-1)):
        x = .106 if senior else .103
        builder.add("GEO_Ear."+side, base.make_ellipsoid((sign*x,-.006,1.783),
            (.016,.021,.034),12,7),"head","skin","body_detail")
        builder.add("GEO_EarFold."+side,tube([(sign*(x+d),y,z) for d,y,z in (
            (.006,-.019,1.801),(.012,-.021,1.795),(.013,-.018,1.781),(.009,-.017,1.774))],
            (.003,.004,.004,.002),6),"head","skin","body_detail")
    hair(builder, base, senior)


def hair(builder, base, senior):
    # Different hairlines and side graduations. The short crop follows the
    # skull. The junior parts his hair above one temple and combs it across.
    def cap(angle, t, extra=0.):
        c, s = math.cos(angle), math.sin(angle)
        front = max(0., c)
        edge = 1.741 + .077*(1+c)
        edge -= .052*bell(c,.25,.17)
        edge += (.022 if senior else .004)*bell(c,.78,.14)
        edge -= (.010 if senior else .022)*front**8
        edge += (.003 if senior else .022)*s*front
        z = edge + (1.960-edge)*t
        volume = (.006 if senior else .022) * bell(c,.78,.63) * math.sin(math.pi*t)**1.1
        z += volume*(.85-.45*s) + (0 if senior else .008*t*t)
        dome = max(.001,1-((edge+(1.960-edge)*t-1.817)/.144)**2)**.50
        turn = (.08 if senior else .32)*math.sin(t*math.pi*.8)
        a = angle+turn*front
        ridge = math.sin(24*angle+.3)*(.0009 if senior else .002)*math.sin(math.pi*t)
        pad = extra+ridge-(.018 if t==0 else 0) + .004*bell(c,0.,.54)
        x = math.sin(a)*(.114*dome+pad) - (.003 if senior else .016)*t
        y = -.008-math.cos(a)*(.120*dome+pad) - .72*volume
        return Vector((x,y,z))

    rings = [[cap(math.tau*i/48,t) for i in range(48)]
             for t in (0.,.035,.10,.20,.32,.47,.62,.76,.88,.96,1.)]
    vertices, polygons = geo.loft(rings)
    builder.add("HAIR_Crown", (vertices,polygons[1:]), "head", "hair", "hair")

    def ribbon(angle, end, width, lift, low, high):
        # Closed, tapered locks follow the cap in both directions.
        rings = []
        for t,w in ((0.,.025),(.14,.62),(.39,1.),(.68,.91),(.87,.53),(1.,.04)):
            center = angle + (end-angle)*t
            r = []
            for j in range(8):
                f = math.tau*j/8
                a = center + math.sin(f)*width*w
                p = cap(a,low+(high-low)*t, w*lift*math.cos(f)-.001)
                r.append(p)
            rings.append(r)
        return geo.loft(rings)

    temples = []
    for sign in (-1,1):
        for j in range(5):
            a = sign*(1.02+.123*j)
            temples.append(ribbon(a,a+sign*.25,.103,.0027,.025+.012*(j%2),.46+.06*j))
    builder.add("HAIR_Temples",base.combine_geometry(*temples),"head",
                "temple","hair")

    locks = []
    for i in range(12 if senior else 10):
        a = -.96 + i*(.157 if senior else .139)
        locks.append(ribbon(a,a+(.17 if senior else .43),.096 if senior else .125,
                            .003 if senior else .008,.030+.013*(i%3),.73+.065*(i%2)))
    builder.add("HAIR_SweptLocks",base.combine_geometry(*locks),"head","hair","hair")
    if not senior:
        part = [ribbon(.49+j*.14,.63+j*.14,.118,.005,.04,.67-j*.07) for j in range(4)]
        builder.add("HAIR_Part",base.combine_geometry(*part),"head","temple","hair")


def jacket_details(builder, jacket, base, senior):
    # Project each stitch onto the tailored front before the individual
    # stature conversion. Every row follows the same skin as the shell.
    surface = BVHTree.FromPolygons([v.co+jacket.location for v in jacket.data.vertices],
                                   [tuple(p.vertices) for p in jacket.data.polygons])

    def front(x, z, lift):
        hit = surface.ray_cast(Vector((x,-.4,z)),Vector((0,1,0)))[0]
        if hit is None:
            raise ValueError(f"Unseated jacket detail at {x}, {z}")
        return (x,hit.y-lift,z)

    def sew(name, rows, colour, depth=.006):
        rings = []
        for z, centre, width in rows:
            # Curved seven-point cross section with turned-under edges.
            rings.append([front(centre+width*t,z,h) for t,h in (
                (-1,0),(-.93,depth),(-.51,depth),(0,depth),(.51,depth),(.93,depth),(1,0),
                (.91,-.004),(.45,-.004),(0,-.004),(-.45,-.004),(-.91,-.004))])
        obj = builder.add(name, geo.loft(rings), "chest", colour)
        builder.weight_height(obj, ((1.11,"pelvis"),(1.27,"spine"),(1.48,"chest")))

    top = 1.625 if senior else 1.514
    sew("CLO_FrontPlacket", [(1.08+(top-1.08)*i/20,0,.019) for i in range(21)], "coat_edge")
    for i in range(5 if senior else 4):
        z = 1.12 + i*.112
        obj = builder.add("CLO_Fastener"+str(i), base.make_ellipsoid(front(0,z,.008),
                          (.008,.004,.008),8,4), "chest","metal")
        builder.weight_height(obj, ((1.11,"pelvis"),(1.27,"spine"),(1.48,"chest")))
    for sign in (-1,1):
        for label,z,w,h in (("Chest",1.441,.053,.108), ("Lower",1.226,.056,.076)):
            x = sign * .124
            sew("CLO_"+label+"Pocket"+str(sign), [(z-h,x,w*.85),(z-h+.009,x,w),
                (z-h*.52,x,w),(z-.018,x,w),(z-.014,x,w)], "coat",.006)
            sew("CLO_"+label+"Flap"+str(sign), [(z-.037,x,w*.76),(z-.029,x,w),
                (z-.009,x,w),(z,x,w)], "coat_edge",.010)
        if senior:
            collar = [(1.561,.047,.009),(1.590,.060,.030),(1.609,.069,.031),(1.631,.066,.022)]
        else:
            collar = [(1.509,.050,.007),(1.557,.066,.033),(1.595,.080,.039),(1.622,.074,.025)]
        sew("CLO_Collar"+str(sign), [(z,sign*x,w) for z,x,w in collar],"coat_edge",.011)
    if not senior:
        sew("CLO_ShirtNeck", [(1.508,0,.014),(1.542,0,.041),(1.602,0,.064),
                              (1.622,0,.058),(1.644,0,.043)],"shirt",.003)

