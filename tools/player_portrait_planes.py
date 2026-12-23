"""Faceted portrait in hero millimetres. One skin and the existing facial keys."""
from itertools import pairwise
from math import cos, sin, tau

from mathutils import Vector
from player_detailed_model import _lock_faces


def sculpt(vertices, faces, pixels, controls, worn=False):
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

    def band(side, low, high, pigment, motion=None):
        # Order each strip in anatomical coordinates, then restore front winding.
        count = len(low)
        quads = [(j, j+1, count+j+1, count+j) for j in range(count-1)]
        add(low + high, quads if side > 0 else [q[::-1] for q in quads], pigment)
        if motion:
            if len(motion) != 2*count:
                raise ValueError("Missing motion for portrait strip")
            controls[-2*count:] = motion

    def orbit(s):
        eye = 21 if s < 0 else 43
        z = 1603 + .45*s
        # The two canthi anchor a shallow corneal arc. The fixed iris sits
        # behind both rims throughout a blink, even with a raised brow.
        xs = (16, 21, 27, 33, 40, 47, 52)
        depths = (114, 116, 117.7, 117, 115, 111, 108)
        upper = (-1.4, 2.2, 4.3, 4.85+.23*s, 4.25, 2.15, .25)
        lower = (-1.4, -3.25, -4.45, -4.9, -4.05, -2.1, .25)
        seam = (-1.4, -2.1, -2.7, -2.9, -2.2, -1.4, .25)

        def arc(heights, offset=0):
            return [(s*x, -depth-offset, z+h) for x, depth, h in zip(xs, depths, heights, strict=True)]

        globe = len(vertices)
        band(s, arc((-1, -4, -6, -6, -6, -4, 0)), arc((0, 4, 6, 6, 6, 4, 1)), (eye-1.5, 28.5))
        oval(32.6*s, -117.75, z+.55, 7.4, 7.3, .55, (eye-.5, 28.5), None, .245*s, 9)
        oval(32.6*s, -118.5, z+.55, 3.85, 3.85, .25, (eye+.5, 28.5), None, .245*s, 8)
        oval(32.6*s-2.05, -119.25-.50*s, z+2.35, .8, .73, .15, (eye+1.5, 28.5), None, n=4)
        # The lash edge travels with the upper lid. Both edges meet at a
        # single curve, leaving just the dark contact line on closure.
        def travel(heights, lift):
            return [('lid', (closed-h, lift*(hi-lo))) for h, closed, hi, lo
                    in zip(heights, seam, upper, lower, strict=True)]

        fixed = [('orbit', s)]*len(xs)
        top, bottom = travel(upper, .45), travel(lower, -.15)
        # A subtle roll breaks the light just below the eye.
        fold = [h-w for h, w in zip(lower, (.4, 1., 1.45, 1.6, 1.35, 1.2, .5))]
        edge = [h + w for h, w in zip(upper, (.4, 1.35, 1.85, 1.95, 1.9, 1.45, .35))]
        lash = len(vertices)
        band(s, arc(upper, 3.1), arc(edge, 3.1), 1, top + top)
        band(s, arc(edge, 3.1), arc((3, 9, 11, 11, 10, 8, 4), 1.2), 6, top + fixed)
        rim = len(vertices) + len(xs)
        band(s, arc(fold, 2.1), arc(lower, 3.1), 14, bottom + bottom)
        band(s, arc((-4, -7, -10, -11, -10, -7, -4), 1.15), arc(fold, 2.1), 15, fixed + bottom)

        # Tapered hair lies against the brow ridge, with a softer broken tail.
        ridge = [(13, 125, 1616), (22, 127, 1616), (34, 124, 1617+.45*s),
                 (45, 118, 1617.5+.6*s), (55, 110, 1614+s), (61, 100, 1609)]
        brow = [(x*s, -d, h) for x, d, h in ridge]
        crest = [(x*s, -d-2, h+w) for (x, d, h), w in zip(ridge, (2.1, 7.8, 8.8, 7., 3.8, .5))]
        band(s, brow, crest, 0, [('brow', s)]*12)
        # Return the inner brow under the glabella so the hair has no
        # exposed leading edge when viewed down the side of the nose.
        roots = [(x, y+inset, h-.4) for (x, y, h), inset in zip(brow, (4, 4, 4, 3, 1, .15))]
        band(s, roots, brow, 4, [('brow', s)]*12)

        # Carry the whole eye, including both sides of the blink seam, on
        # the same sagging arc. The inner brow draws down as the lids tire.
        first = len(vertices) - len(controls)
        for i in range(globe, len(vertices)):
            if controls[i-first] is None:
                controls[i-first] = ('orbit', s)
            if worn:
                point = vertices[i]
                outer = min(1., max(0., (abs(point.x)-.015)/.036))
                if controls[i-first][0] == 'brow':
                    point.z -= (.005 + .001*s)*(1.-outer)
                else:
                    point.z -= .002 + (.005 + .001*s)*outer
                    point.y += .002*outer
        return range(globe, lash), [(lash+i, rim+i) for i in range(len(xs))]

    eyes = []
    for s in (-1, 1):
        eyes.append(orbit(s))
        # Alar wings and the shadow inside each nostril.
        oval(15*s,-126,1560,7.9,6.5,8.6,7,None,.52*s,8)
        oval(13*s,-134,1556,4.7,1.9,2.25,8,None,.38*s,6)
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
               [4,10,11,5], 2, ('jaw', 'sideburn'), .93)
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
    stroke([(-42,-82,1706), (-34,-112,1680), (-12,-121,1663),
            (23,-121,1654), (54,-113,1636)], [7,18,15,12,1], 2, depth=.61)
    path = [(-38,-83,1712), (-14,-113,1692), (8,-128,1670), (24,-128,1652), (20,-126,1636)]
    if worn:
        path = [(-38,-83,1712), (-23,-114,1692), (-11,-134,1660), (-14,-137,1630), (-7,-138,1599)]
    stroke(path, [4,8,7,4,.65], 2, ('fringe', 1), depth=.68)
    # Turn the inner tip over the forehead, clear of the temple in a bowed pose.
    stroke([(-44,-54,1713), (-15,-80,1731), (25,-91,1723), (54,-95,1694),
            (60,-107,1655)], [5,13,17,13,1], 4, depth=.77)
    stroke([(-44,-41,1713), (-15,-42,1736), (25,-41,1735), (76,-42,1710),
            (93,-27,1672)], [5,13,17,13,1], 2, depth=.77)
    stroke([(-32,-74,1718), (-57,-83,1715), (-75,-84,1687), (-81,-72,1638)],
           [4,11,12,1], 3, depth=.78)
    stroke([(-32,-63,1718), (-57,-74,1719), (-77,-60,1696), (-87,-34,1659)],
           [4,11,12,1], 2, depth=.78)
    return eyes


def corrective(name, point, control):
    delta = Vector()
    if control is None:
        return delta
    region, value = control
    if region == 'lid':
        if name == 'Face.Lids':
            delta.z = value[0]*.001
        if name == 'Face.WideEyes':
            delta.z = value[1]*.001
    if region == 'brow' and name == 'Face.Brows':
        delta.z = .0045 + value*.0014
        delta.y = .001 * (abs(point.x) < .035)
    if region == 'lower' and name == 'Face.Jaw':
        delta.y, delta.z = .0007, -.0042
    if region == 'moustache' and name == 'Face.Jaw':
        delta.z = .003
        delta.y = .006
    if region == 'jaw' and name == 'Face.Jaw':
        weight = min(1., max(0., (1.548 - point.z) / .035)) * (1 - (point.x/.095)**2)
        delta.y, delta.z = .002*weight, -.005*weight
    return delta
