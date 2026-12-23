"""Faceted portrait in hero millimetres. One skin and the existing facial keys."""
from itertools import pairwise
from math import cos, sin, tau

from mathutils import Vector
from player_detailed_model import _lock_faces


def sculpt(vertices, faces, pixels, controls):
    # Each small solid samples a pigment inside the current expression cell.
    # Eyes stay on the original per-eye shader coordinates for staggered blinks.
    def add(points, polygons, pigment, control=None):
        start = len(vertices)
        for i, point in enumerate(points):
            vertices.append(Vector(point) * .001)
            u, v = pigment if isinstance(pigment, tuple) else (pigment*4 + 2, 1.5)
            pixels.append((u + .26*cos(i*2.1), v + .26*sin(i*2.1)))
            controls.append(control)
        faces.extend(tuple(start+i for i in poly) for poly in polygons)

    def stroke(path, widths, pigment, control=None, depth=.65):
        # Triangular swept sections. One front ridge and a buried return.
        points = []
        for i, (p, radius) in enumerate(zip(path, widths, strict=True)):
            axis = (Vector(path[min(i+1, len(path)-1)]) - Vector(path[max(i-1, 0)])).normalized()
            across = Vector((axis.z, 0, -axis.x)).normalized()
            outward = across.cross(axis)
            for a, b in ((-1., -.42), (.12, 1.), (1., -.42)):
                points.append(Vector(p) + radius*(across*a + outward*(b*depth)))
        add(points, _lock_faces(points, 0, 3, len(path)), pigment, control)

    def oval(x, y, z, rx, rz, depth, pigment, control, tilt=0., n=10):
        # Convex low-poly inset, tapered into its backing surface at the rim.
        points = [(x, y-depth, z)]
        for j in range(n):
            a = tau*j/n
            points.append((x+rx*cos(a), y+tilt*rx*cos(a), z+rz*sin(a)))
        add(points, [(0, j+1, (j+1)%n+1) for j in range(n)], pigment, control)

    for s in (-1, 1):
        eye = 21 if s < 0 else 43
        row = 28
        z = 1598 + s
        pivot = ('eye', z)
        oval(33*s, -117, z, 18.5, 7.4+s*.53, 5, (eye-1.5, row+.5), pivot, .29*s)
        oval(33*s, -122.1, z, 7.2, 6.6, 1.4, (eye-.5, row+.5), pivot, .23*s)
        oval(33*s, -123.7, z, 4.1, 4.9, .9, (eye+.5, row+.5), pivot, .19*s, 8)
        oval(33*s-2, -125.4, z+2, 1.25, 1.35, .35, (eye+1.5, row+.5), pivot, n=6)
        stroke([(14*s,-122,z), (24*s,-122,z+5), (35*s,-120,z+6),
                (46*s,-115,z+6), (54*s,-108,z)], [.7,1.6,2,1.7,.4], 1, ('lid', z))
        stroke([(12*s,-127,1616), (22*s,-129,1619+s), (39*s,-122,1622+s*2),
                (54*s,-111,1622+s*2), (65*s,-100,1618+s)], [2.2,5.1,5.5,3,1], 2, ('brow', s))
        stroke([(14*s,-128,1618), (30*s,-127,1623+s), (45*s,-118,1625+s*2)],
               [.6,1.9,.5], 4, ('brow', s))
        # Rounded nostril wings tuck into the broad central ridge.
        oval(12*s,-128,1559,7,5.5,6,7,None,.44*s,8)
        oval(11*s,-133,1556,4,1.65,1.3,8,None,.30*s,6)
        # The moustache sweeps out from the philtrum and leaves the lips clear.
        stroke([(1*s,-126,1550),(13*s,-125,1549),(25*s,-119,1547),(38*s,-111,1546),
                (46*s,-103,1543)], [3,5.5,5,3.5,.8], 3, ("moustache", 0), depth=.82)
        stroke([(3*s,-128,1551),(14*s,-128,1549),(25*s,-122,1547),(36*s,-115,1543)],
               [.8,2.6,2.8,.5], 4, ("moustache", 0))
        stroke([(6*s,-130,1551),(14*s,-129,1548),(20*s,-125,1545)],
               [.8,1.6,.5], 5, ("moustache", 0))
        # Sideburns bridge to the ear. Beard follows the jaw, beard tips grow
        # with the same continuous emaciation field as the rest of the face.
        stroke([(83*s,-47,1629),(84*s,-55,1577),(78*s,-63,1546),(65*s,-69,1519)],
               [4,10,11,5], 2, ('jaw', 0), .93)
        for j, (x,y,h,dx,dy,w) in enumerate(((76,-78,1566,14,0,9),(65,-88,1549,15,4,10),
                (55,-98,1540,14,4,10),(45,-103,1513,11,8,11),
                (20,-111,1505,2,17,14),(6,-111,1505,1,16,10))):
            end = 1485 + .0065*x*x + 1.4*sin(j*4+s)
            stroke([(s*x,y+2,h), (s*(x-2),y-1,(h+end)*.5+5),
                    (s*(x-dx*.6),y+2,end+6), (s*(x-dx),y+dy,end)],
                   [1.3,w,w*.94,3.6], (3,2,3,2,3,2)[j], ('jaw', 0), .54)
        for j in range(2):
            x = 12 + 15*j
            stroke([(s*x,-115+3*j,1505+2*j), (s*(x-2),-115+2*j,1498+4*j),
                    (s*(x-6),-103,1485+6*j)], [.6,2,.4], 5 if j == 0 else 4, ('jaw', 0))
    # The dark recess sits behind the two dental arches, inside the lip seam.
    for s in (-1, 1):
        xs = (0, 12, 22, 29)
        wall = [(s*x, -103 + .010*x*x, h) for x in xs for h in (1518, 1538)]
        quads = [(j, j+2, j+3, j+1) for j in (0, 2, 4)]
        add(wall, quads if s > 0 else [q[::-1] for q in quads], 10)
        for upper in (True, False):
            # Six individually bevelled crowns per arch. Incisors have broad
            # edges, the canines taper. The lower row sits behind the upper.
            spans = (0, 8.5, 15.5, 22) if upper else (0, 6.7, 13.4, 20)
            for j, (a, b) in enumerate(pairwise(spans)):
                x = (a+b)/2
                z = (1528.55 + (0., .5, .1)[j] if upper else 1527.85 - .15*j)
                w = (b-a)*.49
                crown = []
                for dx, dz, inset in ((-.96, 9, 1), (-1, 1.2, .32), (-.73+j*.19, .1, 0),
                                      (.76-j*.19, 0, 0), (1, 1.3, .35), (.96, 9, 1),
                                      (0, 3.1, -.62), (0, 4, 3)):
                    u = x + dx*w
                    crown.append((s*u, (-109 if upper else -108) + .014*u*u + inset,
                                  z + dz*(1 if upper else -.93)))
                tris = [(6, i, (i+1)%6) for i in range(6)] + [(7, (i+1)%6, i) for i in range(6)]
                if (s < 0) == upper:
                    tris = [tri[::-1] for tri in tris]
                add(crown, tris, (11 if upper else 12) if j < 2 else 13, None if upper else ('lower', 0))
    # Offset, broken part. Some ends return into the temple, others lie on the forehead.
    for j in range(4):
        t = j/3
        stroke([(-44,-62+21*t,1713),(-15,-94+52*t,1728+8*t),
                (25,-105+64*t,1718+17*t),(57+19*t,-99+57*t,1694+16*t),
                (52+41*t,-109+82*t,1654+18*t)],
               [5,13,17,13,1], (3,2,4,2,3)[j], depth=.77)
    for j in range(2):
        stroke([(-32,-74+11*j,1718),(-57,-83+9*j,1715+4*j),
                (-77,-73+13*j,1691+5*j),(-87,-45+11*j,1653+6*j)],
               [4,11,12,1], (3,2,4)[j], depth=.78)


def corrective(name, point, control):
    delta = Vector()
    if control is None:
        return delta
    region, value = control
    if region in ('eye', 'lid'):
        height = point.z - value*.001
        if name == 'Face.Lids':
            delta.z = -height*(.93 if region == 'eye' else .78) - .001
        if name == 'Face.WideEyes':
            delta.z = .52 * height
    if region == 'brow' and name == 'Face.Brows':
        delta.z = .005 + value*.002
    if region == 'lower' and name == 'Face.Jaw':
        delta.y, delta.z = .0007, -.0042
    if region == 'moustache' and name == 'Face.Jaw':
        delta.z = .003
        delta.y = .006
    if region == 'jaw' and name == 'Face.Jaw':
        weight = min(1., max(0., (1.548 - point.z) / .035)) * (1 - (point.x/.095)**2)
        delta.y, delta.z = .002*weight, -.005*weight
    return delta
