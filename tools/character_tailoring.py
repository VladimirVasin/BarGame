"""Metre-space cuts for civilian clothing. No per-character geometry at runtime."""

import math

from mathutils import Vector


def bell(x, centre, width):
    return math.exp(-((x-centre)/width)**2)


def fade(t):
    t = min(1., max(0., t))
    return t*t*(3.-2.*t)


def stations(rows, extra):
    """Add profile sections by height, leaving each source seam in place."""
    output = list(rows)
    for z in extra:
        for a, b in zip(rows, rows[1:]):
            if a[0]+.005 < z < b[0]-.005:
                output.append(tuple(x+(y-x)*(z-a[0])/(b[0]-a[0]) for x,y in zip(a,b)))
                break
    return sorted(output)


def panel(point, ease=1., scale=1.):
    """Back pleats fall from the shoulder blades. Keep the front fastening pinned."""
    x, y, z = point / scale
    u = abs(x)
    bias = .006 if x>0 else -.004
    waist = 1.143 + .17*u + bias
    tuck = .011*bell(z,waist,.029)-.005*bell(z,waist-.038,.021)
    # Compression from the tucked side seam, then the loose bias cut.
    tuck += .006*bell(z,1.019-.28*u+bias,.028)*bell(u,.105,.044)
    # The scaled duty uniforms have measured horizontal sections at
    # chest, abdomen and belt. Tailor their depth only.
    if scale == 1.:
        point.z += ease*.005*math.sin(31*x+.8)*bell(z,.95,.11)*fade(u/.068)
        point.z -= ease*.009*bell(z,1.414,.056)*fade((u-.095)/.103)
    pleat = .010*bell(u,.102+.09*(z-1.20),.026)-.004*bell(u,.061,.021)
    tension = .007*bell(z,1.235+.52*(u-.09)+bias,.036)
    back = (pleat*bell(z,1.21,.21) + tension +
            .008*bell(u,.061+bias,.026)*bell(z,.975,.13))
    cut = fade((1.39-z)/.09)*fade((z-.76)/.18)*fade(u/.065)
    point.y += ease*scale*cut*(back+tuck if y>0 else -tuck-.68*tension)*fade(abs(y)/.069)
    point.x += ease*scale*cut*math.copysign(1.,x)*fade((u-.085)/.08)*(
        .008*bell(z,1.19,.067)-.005*bell(z,1.108,.053)+.005*bell(z,1.312,.052))
    return point


def sleeve(points, sides, elbow, ease=1.):
    """Opposing diagonal breaks above and below a bent elbow, gathered cuff."""
    count = len(points)//sides
    for row in range(3,count-1):
        start = row*sides
        ring = [Vector(p) for p in points[start:start+sides]]
        centre = sum(ring,Vector())/sides
        t = (row-elbow)/(elbow if row<elbow else count-1-elbow)
        for j, p in enumerate(ring):
            a = math.tau*j/sides
            slant = .065*math.cos(a+(.41 if centre.x > 0 else .94))
            bunch = (.0075*bell(t,-.54+slant,.20) + .007*bell(t,-.23-slant,.08)
                     -.003*bell(t,-.115-slant,.068) + .006*bell(t,.18+slant,.085)
                     +.005*bell(t,.69-slant,.086) + .007*bell(t,.86+slant,.071))
            points[start+j] = p + (p-centre).normalized()*ease*bunch*(.78+.22*math.cos(a))
    return points


def leg(z, angle, sign, ease=1.):
    """Slack above the shoe, crease under the knee, diagonal tension at the hip."""
    slant = .026*sign*math.cos(angle) + .009*math.sin(angle+sign*.38)
    front = max(0., -math.sin(angle))
    fold = (.010*bell(z,.195+slant,.028) - .002*bell(z,.242+slant,.024)
            + .007*bell(z,.294-slant,.031) + .008*bell(z,.422+slant,.032)
            + .008*bell(z,.554-slant,.033) + .006*bell(z,.728+slant,.035))
    return ease*(fold*(.67+.33*front) + .005*front**6*bell(z,.57,.27) + .004*front*bell(z,.506,.043))


def frame_shape(obj):
    """A second, independent build axis. Pin neck, fingertips and seated contacts."""
    deltas = []
    for vertex in obj.data.vertices:
        x, y, z = vertex.co + obj.location
        shoulder = bell(z,1.353,.107)*fade((1.475-z)/.07)*fade((.425-abs(x))/.174)
        hip = bell(z,.938,.105)*fade((.26-abs(x))/.055)
        dx = x*(.103*shoulder - .018*hip)
        dy = y*(.090*bell(z,1.267,.108)*fade((.32-abs(x))/.085))
        deltas.append(Vector((dx,dy,0.)) if .78 < z < 1.47 and abs(x)<.425 else Vector())
    if max(d.length for d in deltas) < .0001:
        return
    key = obj.shape_key_add(name="BodyShape.Broad", from_mix=False)
    for vertex, target, delta in zip(obj.data.vertices, key.data, deltas):
        target.co = vertex.co + delta
    key.value = 0.


def head_shapes(parts):
    """Two continuous rest contours for the head and fitted facial hair.
    The front patch and skull share this function, including both open seams.
    Pin the crown, ears, neck and oral contact position.
    """
    for part in parts:
        obj = part.obj
        facial_hair = (obj.name == "HAIR_Chin" and obj.data.shape_keys and
                       "Face.Whiskers" in obj.data.shape_keys.key_blocks)
        if not facial_hair and obj.name not in ("GEO_FaceSurface", "GEO_Head"):
            continue
        if obj.data.shape_keys is None:
            obj.shape_key_add(name="Basis", from_mix=False)
        for name, width, cheek, chin in (("Angular", -.112, .036, .007),
                                        ("Full", .107, .062, -.003)):
            key = obj.shape_key_add(name="Identity." + name, from_mix=False)
            for source, dest in zip(obj.data.vertices, key.data):
                x, y, z = source.co + obj.location
                jaw = bell(z, 1.515, .042)
                mask = fade((1.615-z)/.056) * fade((z-1.466)/.026)
                arch = bell(z, 1.567, .024)
                lateral = fade((abs(x)-.016)/.040)
                dx = x * (width*jaw + cheek*arch)
                dy = -.006*arch*lateral*fade(-y/.076)
                dz = -chin*jaw*fade(-y/.070)*fade((1.533-z)/.022)
                dest.co = source.co + Vector((dx,dy,dz))*mask
            key.value = 0.
