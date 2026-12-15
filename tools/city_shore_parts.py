"""Detached parts of the municipal boat kit. Metres, with Blender Z vertical."""
import math
from itertools import pairwise

from mathutils import Vector
from river_bridge_mesh import Part


class MetricPart(Part):
    def atlas_uv(self, cell, s, t, point, axis):
        u, v = ((1, 2), (0, 2), (0, 1))[axis]
        return point[u] / cell, point[v] / cell

    def member(self, a, b, radius, pitch=1.8):
        direction = Vector(b) - Vector(a)
        across = direction.normalized().orthogonal().normalized() * radius
        other = direction.normalized().cross(across)
        rings = [[tuple(Vector(p) + across * math.cos(i * math.pi / 3) + other * math.sin(i * math.pi / 3))
                  for i in range(6)] for p in (a, b)]
        self.loft(rings, pitch)

    def loft(self, rings, pitch):
        n = len(rings[0])
        vertices = [v for ring in rings for v in ring]
        faces = [tuple(reversed(range(n))), tuple(range(len(vertices)-n, len(vertices)))]
        for base in range(0, len(vertices)-n, n):
            for i in range(n):
                a, b = base+i, base+(i+1) % n
                faces.extend(((a, b, b+n), (a, b+n, a+n)))
        volume = sum(Vector(vertices[f[0]]).dot(Vector(vertices[f[i]]).cross(Vector(vertices[f[i+1]])))
                     for f in faces for i in range(1, len(f)-1))
        assert volume > 1e-9, self.name
        self.append((vertices, faces), pitch)


def grounded_barge():
    # Rolled about the keel by the coast plan. Leave the two centre gunwales
    # exactly at deck height for the birds. Frames show through missing plating.
    hull = MetricPart('BargePlate')
    ribs = MetricPart('BargeFrames')
    hull.box((0, 0, -1.19), (11.55, 3.28, .14), 2.1, .03)
    for side in (-1, 1):
        hull.box((5.67*side, 0, -.22), (.25, 3.37, 2.14), 2.1, .034)
        hull.box((0, 1.56*side, -.84), (11.45, .25, .74), 2.1, .028)
        for i in range(10):
            x = (i-4.5)*1.13
            height = (.25 if i == 2 else .7) if i in (2, 3) and side == -1 else 1.34
            hull.box((x, 1.558*side, -.49+height*.5), (1.122, .25, height), 2.1, .014)
            ribs.member((x-.52,1.434*side,-.64), (x-.52,1.434*side,.776), .069)
        for a,b in ([(-5.65,5.65)] if side == 1 else [(-5.65,-3.39),(-1.13,5.65)]):
            ribs.box(((a+b)/2,1.563*side,.813), (b-a,.258,.074), 2.1, .009)
        for x in (-5, -3.85, -1.48, 1, 2.2, 4.85):
            ribs.box((x, 1.286*side, .764), (.13, .502, .12), 1.8, .017)
        for x in (2.91, 4.91):
            ribs.box((x, side*1.12, 1.626), (.124, .13, 1.72), 1.6, .012)
        hull.box((3.9, side*1.12, 1.076), (2.1, .116, .58), 1.8, .028)
        ribs.box((3.9, side*1.12, 2.31), (2.1, .11, .137), 1.6, .012)
        if side == 1:
            ribs.box((3.93, side*1.12, 1.76), (.082, .094, .96), 1.6)
    for x in (-5.12, -1.85, -.2, 1.55, 2.78, 4.95):
        ribs.box((x, 0, .653), (.16, 2.96, .22), 2, .016)
    for x, length in ((-4.69, 1.9), (3.16, 4.96)):
        ribs.box((x, 0, .786), (length, 3.06, .115), 2.1, .011)
    for x in (-3.61, .41):
        hull.box((x, 0, .85), (.126, 2.24, .59), 1.8, .015)
        ribs.member((x, -1, .74), (x+.2, 1.39, 1.18), .054)
    for side in (-1, 1):
        hull.box((-1.6, side*1.07, .85), (4.04, .105, .63), 2.1, .02)
    hull.box((3.96, 0, 2.48), (2.53, 2.68, .14), 2., .028)
    ribs.box((4.95, 0, 1.54), (.125, 2.22, 1.43), 1.8, .026)
    ribs.member((4.4, -.6, 2.52), (4.4, -.6, 3.34), .204)
    ribs.member((4.4, -.6, 3.29), (4.4, -.6, 3.41), .265)
    ribs.member((3.5, .42, 2.52), (3.39, .59, 4.14), .052)
    ribs.member((2.92, .55, 3.69), (3.9, .55, 3.69), .038)
    ribs.member((3.4, .59, 4.05), (1.01, 1.41, .85), .019)
    for x in (-5.08, -4.32, 1.79, 2.61):
        ribs.member((x, -1.56, .81), (x, -1.56, 1.28), .044)
    for x in (-5.08, 1.79):
        ribs.member((x, -1.56, 1.27), (x+.81, -1.53, 1.22), .038)
    return hull, ribs


def shore_parts():
    rock = MetricPart('Ledge')
    # Broad bedding planes terminate in an asymmetric split lip.
    outline = [(-.50,-.21), (-.19,-.50), (.34,-.44), (.5,-.14),
               (.42,.32), (.14,.50), (-.33,.44), (-.49,.12)]
    rock.loft([[(x*s+dx, y*s, z + rise*(x*.51+y*.18)) for x, y in outline]
               for s,dx,z,rise in ((.85,0,-.5,0), (1,0,.07,.2), (.86,.036,.24,.42),
                                    (.65,.08,.38,.3))], 1.6)
    shaft = MetricPart('TowerCourse')
    shaft.loft([[(r*math.cos(i*math.pi/6), r*math.sin(i*math.pi/6), z) for i in range(12)]
                for z, r in ((-.5,.5),(-.41,.5),(-.385,.485),(.44,.474),(.50,.45))], 1.)
    coping = MetricPart('Coping')
    coping.box((0,0,0), (1,1,1), 1., .041)
    stones = MetricPart('Revetment')
    for i in range(3):
        cuts = (0,.5,1) if i%2 == 0 else (0,.22,.72,1)
        for a,b in pairwise(cuts):
            stones.box((0,(a+b)*.5-.5,(i-1)/3), (1,b-a,.3334), 1., .022)
    post = MetricPart('SplitPile')
    post.loft([[(r*math.cos(i*math.pi/4), r*math.sin(i*math.pi/4), z-h*((i*3)%7)/7)
                for i in range(8)] for r,z,h in ((.46,-.5,0),(.49,.35,0),(.443,.5,.11))], 1.)
    return [*grounded_barge(), rock, shaft, coping, stones, post]
