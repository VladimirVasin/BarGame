"""Fitted female skull on the shared connected facial loops. Bind units are mm."""
import math

from mathutils import Vector

import default_male_face as loops


# Source ring, fitted height, radii and section centre. The last five rings
# fit the existing hair cap. The jaw sits around the upper neck, not on it.
SECTIONS = (
    (1465,1501, 16, 48,-41), (1486,1508, 36, 61,-34),
    (1512,1523, 54, 73,-25), (1541,1545, 68, 83,-20),
    (1570,1571, 80, 92,-16), (1598,1599, 91, 98,-14),
    (1625,1623, 91, 98,-14), (1654,1647, 89, 94,-14),
    (1684,1671, 82, 86,-14), (1710,1695, 70, 74,-14),
    (1728,1707, 59.5, 64.5,-14), (1735,1719, 49, 55,-14),
)


def fit_z(z):
    for lower, upper in zip(SECTIONS, SECTIONS[1:]):
        if z <= upper[0]:
            return lower[1]+(upper[1]-lower[1])*(z-lower[0])/(upper[0]-lower[0])
    return SECTIONS[-1][1]


# Upper and lower arc heights, curvature, bias of the apex, lash thickness.
# Canthal width and tilt are separate so the corners stay put during a blink.
EYES = {
    "Round":    (8.0, 6.8, .48, .44, -.06, 2.0),
    "Almond":   (6.6, 4.3, .92, .56, -.14, 2.7),
    "Hooded":   (4.0, 4.8, .31, .82, -.10, 2.0),
    "Upswept":  (6.0, 3.3, .62, 1.1, .27, 2.9),
    "Drooping": (6.6, 4.7, .47, .64, -.34, 2.2),
    "Oval":     (7.2, 5.7, .26, .33, .08, 2.4),
}


def build(builder):
    rows = [tuple(v*.001 for v in (h, rx, ry, cy)) for h, _, rx, ry, cy in SECTIONS]
    bell = loops._bell
    features = {k: [] for k in ("Eyes", "Bridge", "Lips", "Brow", "Lids", "Cheeks",
                                "Arch", "Volume", "Tip", "Orbit")}

    features["Cant"] = []
    features.update({"Eye"+kind: [] for kind in EYES})
    pupil_vertices = {}

    def sculpt(x, z, section):
        # Keep the dialogue loops and speech targets. Fit the neutral planes
        # directly to this skull, including both sides of every eyelid.
        _, motion = loops._point(x, z, section)
        rx, ry, cy = section
        a, side = abs(x), 1 if x > 0 else -1 if x < 0 else 0
        delta = {key: Vector() for key in features}
        if z in (1607,1612,1617) and 33 < a < 42:
            pupil_vertices[len(features["Eyes"])] = (side, z, 37 < a < 38)
        h = fit_z(z)
        y = cy - ry * math.sqrt(1-(a/rx)**2)
        y -= 14*bell(a,0,34)*bell(z,1494,28)
        y -= 7*bell(a,0,38)*bell(z,1538,37)
        y -= 3.5*bell(a,33,16)*bell(z,1543,19)
        apple = bell(a,46,24)*bell(z,1578,26)
        hollow = bell(a,41,18)*bell(z,1547,29)
        y -= 5.4*apple + 5*hollow
        delta["Cheeks"] = Vector((side*(3*apple-2*hollow), 4*hollow-3*apple, 2*apple))

        if 1524 <= z <= 1549 and a <= 29:
            t = a/29
            roll = 1-t*t
            # Form a shallow cupid's bow, recessed mouth and soft lower lip.
            inner = {1524: -13, 1531: -6.8, 1536: -.65, 1537: -.45, 1537.5: .46,
                     1537.9: .65, 1539: .86, 1544: 5.3, 1549: 11}[z]
            profile = {1524: 4, 1531: 11, 1536: 12, 1537: 9, 1537.5: 6,
                       1537.9: 7, 1539: 13, 1544: 11.5, 1549: 8}[z]
            spread = .82 if z in (1524,1549) else 1.
            h = 1539 + inner*(1-.83*t*t) + 4.5*t*t
            if z==1537.5:
                h += .14*roll
            if z==1537.9:
                h += .12*roll
            if z in (1524,1549):
                h = 1539 + inner*(1-.28*t*t) + 2*t*t
            if z == 1544:
                h += 1.7*bell(a,7.5,4)
            if z == 1537.5:
                motion["Face.Teeth"].z -= .0008*roll
            y -= profile*roll + 1.2*t*t
            x -= side*6*t*spread
            delta["Lips"] = Vector((10*side*t*spread, 1.5*t, -3.6*t*t))*spread
            if z not in (1524,1549):
                h -= .29*inner*roll
                delta["Volume"] = Vector((0, -2.4*roll, .58*inner*roll))
        elif 1524 <= z <= 1549:
            # Fade the smile into the cheek.
            h += (1541-h)*.23*bell(a,29,14)
            y -= 1.8*bell(a,36,13)
        # The nose turns gradually from the brow, with a soft tip and short
        # underside. Vary projection and wing width around the septum.
        tip = bell(z,1569,11)
        wing = bell(a,12,5)*bell(z,1563,7)
        y -= 11*bell(a,0,11)*bell(z,1583,25)
        y -= 13*bell(a,0,12)*tip + 9*wing
        y -= 6*bell(a,0,13)*bell(z,1556,9)
        h += 5*bell(a,0,18)*tip
        if z == 1559:
            h += 4.8*bell(a,11,8)
        x -= side*1.8*min(a/15,1)*bell(a,12,15)*tip
        delta["Tip"] = Vector((side*6*min(a/15,1)*bell(a,12,15)*tip, -3*wing, 3*wing))
        delta["Bridge"] = Vector((0,
                                  -9*bell(a,0,11)*bell(z,1578,23)-2*wing,
                                  -5*bell(a,0,18)*tip))

        socket = min(1.,a/21,max(0.,(74-a)/20))*max(0.,min(1.,(z-1590)/12,(1654-z)/14))
        if socket:
            slope = max(-1.,min(1.,(a-37.5)/16.5))
            eye = max(0.,1-slope*slope)
            y += 4*eye*bell(z,1612,12)
            if 1602 <= z <= 1620 and 21 <= a <= 54:
                # Almond rim with circular iris, gently upturned outer corner.
                arch = .06+.94*math.sqrt(eye)
                level = {1602:-10,1607:-5.3,1612:0,1617:7.1,1620:9.8}[z]
                h = 1610 + level*arch - 2.3*slope
                for kind, (upper,lower,power,under,bias,lash) in EYES.items():
                    top = upper*(eye**power)*(1+bias*slope)
                    bottom = -lower*(eye**under)*(1-.35*bias*slope)
                    target = {1602: bottom-4*eye, 1607: bottom,
                              1612: (top+bottom)*.25, 1617: top,
                              1620: top+lash*math.sqrt(eye)}[z]
                    # Keep the shared corners closed. Move the iris with the
                    # opening and keep a thin line at the ends of the lids.
                    delta["Eye"+kind] = Vector((0,0,target-level*arch))*min(1.,eye*4)
                y -= {1602: 4,1607: 7,1612: 9,1617: 9,1620: 9}[z]*eye
                if 29 <= a <= 46:
                    # The pupil narrows at both rims, not a vertical stripe.
                    if z in (1607,1612,1617):
                        if 33 < a < 42:
                            x += side*(a-37.5)*(.10 if z!=1612 else .26)
                        else:
                            x -= side*(a-37.5)*(.24 if z==1617 else .31 if z==1607 else .10)
                        x -= side*.8*eye
                if z == 1620 and a > 53:
                    x += 3*side
                    h += 1.8
                close = -level*arch-1.3*eye if 1607 <= z <= 1617 else -4*eye if z==1620 else 0.
                motion["Face.Blink"] = Vector((0,-.45*eye,close))
            brow = bell(z,1632,10)
            if 1629 <= z <= 1635:
                line = 1631 + 4.8*bell(a,40,17)-3.8*max(0.,slope)
                h = line + (z-1632)*(.84-.61*max(0.,slope)) - 2.5*slope
                x += side*max(0.,slope)*5
                y -= 3.5*bell(a,40,21)
                curve = 3*bell(a,43,13)-2.6*slope*slope
                h -= curve*.35 + .16*(z-1632)
                delta["Arch"] = Vector((side*slope*2, -1, curve*.8+.30*(z-1632)))*socket
            x -= 6*side*socket
            y -= 5*a/90*socket
            h -= 3*socket
            delta["Eyes"] = Vector((8.6*side,8.6*a/90,0))*socket
            delta["Orbit"] = Vector((0,2*eye,7.6))*socket
            rim = min(1., (z-1590)/12, (1630-z)/10)*socket if z < 1630 else 0.
            x -= 2.5*side*slope*rim
            delta["Lids"] = Vector((5*side*slope,2.4*slope,0))*rim
            delta["Cant"] = Vector((0,0,5.8*slope))*rim
            delta["Brow"] = Vector((0,-1,3*slope+1.8*bell(a,46,14)+1.6))*socket*brow
        for key, value in delta.items():
            features[key].append(value*.001)
        return Vector((x,y,h))*.001, motion

    columns = tuple(sorted(loops.COLUMNS + (23.5, 26.5, 48.5, 51.5)))
    (vertices, polygons), chart, movement = loops.build(rows, sculpt, columns)
    # loops.build appends the two seam strips in source skull coordinates.
    # Fit them to the same rings as the rear cranium before applying contours.
    for i in range(len(features["Eyes"]), len(vertices)):
        x,y,z = vertices[i]
        vertices[i] = (x,y,fit_z(1000*z)*.001)
    keys = {name: movement[name] for name in loops.NAMES[:7]}
    for channel, values in features.items():
        values.extend(Vector() for _ in range(len(vertices)-len(values)))
        keys["Identity."+channel] = values
    # Cut a glint into the upper pupil on the lit side. Barycentric weights
    # carry the glint down with the lids and through all identity changes.
    faces, uv = [], []
    chart = loops.flat_uv(chart)
    # Keep a rim of iris above and below the pupil even in a wide eye.
    centres = {side: i for i,(side,z,mid) in pupil_vertices.items() if mid and z==1612}
    inset = {}
    for i,(side,z,mid) in pupil_vertices.items():
        if i == centres[side]:
            inset[i] = i
            continue
        inset[i] = len(vertices)
        radius = .94 if z==1612 else .66 if mid else .51
        for array in (vertices,*keys.values()):
            array.append(Vector(array[centres[side]]).lerp(Vector(array[i]),radius))
    cursor = 0
    for poly in polygons:
        u = chart[cursor][0]
        cursor += len(poly)
        if int(u*12) == 2:
            for a,b in zip(poly,poly[1:]+poly[:1]):
                if centres[pupil_vertices[a][0]] not in (a,b):
                    faces.append((a,b,inset[b],inset[a]))
                    uv.extend([(1.5/12,.125)]*4)
            poly = tuple(inset[i] for i in poly)
        if int(u*12) == 2 and poly[1] in centres.values():
            ring = []
            for i in range(4):
                ring.append(len(vertices))
                for array in (vertices, *keys.values()):
                    centre = sum((Vector(array[j]) for j in poly),Vector())*.25
                    array.append(centre.lerp(Vector(array[poly[i]]),.57))
            for i in range(4):
                faces.append((poly[i-1],poly[i],ring[i],ring[i-1]))
                uv.extend([(u,.125)]*4)
            poly = tuple(ring)
            u = 11.5/12
        faces.append(poly)
        uv.extend([(u,.125)]*len(poly))
    face = builder.add("GEO_FaceSurface", (vertices, faces), "head", "white", "facial_atlas")
    for p in face.data.polygons:
        p.use_smooth = True
    if sum(u > .94 for u,_ in uv) != 8:
        raise RuntimeError("Both eyes need a glint on the upper pupil.")
    loops.bind(face, uv, keys)

    # Matching open boundaries on the back skin. Contour morphs are added by
    # character_tailoring on both surfaces after the clothing is assembled.
    points, faces = [], []
    for j, (_, h, rx, ry, cy) in enumerate(SECTIONS):
        for k in range(19):
            theta = math.radians(72+12*k)
            points.append((rx*.001*math.sin(theta), (cy-ry*math.cos(theta))*.001,h*.001))
            if j and k:
                index = len(points)-1
                faces.append((index-20,index-19,index,index-1))
    skull = builder.add("GEO_Head",(points,faces),"head","skin","body")
    for p in skull.data.polygons:
        p.use_smooth = True

def contours(parts):
    """Sculpt the jaw and cheek planes on both sides of the skull join."""
    for part in parts:
        obj = part.obj
        if obj.name not in ("GEO_FaceSurface", "GEO_Head"):
            continue
        square = obj.shape_key_add(name="Identity.Square", from_mix=False)
        jawline = obj.shape_key_add(name="Identity.Chin", from_mix=False)
        keys = obj.data.shape_keys.key_blocks
        for i, v in enumerate(obj.data.vertices):
            x, y, z = (c*1000 for c in v.co + obj.location)
            jaw = loops._bell(z,1520,34)
            cheek = loops._bell(z,1576,20)
            chin = loops._bell(z,1496,21)
            front = max(0., min(1., -y/65))
            side = min(1.,max(0.,(abs(x)-15)/35))
            # A long, hollow cheek versus a shorter, round mid-face.
            keys["Identity.Angular"].data[i].co = v.co + Vector((
                -x*(.075*jaw+.04*cheek), 1.5*side*jaw*front, -5*chin*front))*.001
            keys["Identity.Full"].data[i].co = v.co + Vector((
                x*(.094*jaw+.045*cheek), -4*side*front*loops._bell(z,1548,31), 2*chin*front))*.001
            jawline.data[i].co = v.co + Vector((
                .17*x*chin, -5*chin*front, -4*chin*front))*.001
            square.data[i].co = v.co + Vector((
                x*side*.126*jaw, -3*side*jaw*front, -3*side*jaw))*.001
