"""A connected, expression-ready male face on the V2 skull boundary.

Coordinates are bind metres. The eyes, eyelids, bridge, lips and recessed
teeth share vertices with the cheeks. This keeps the collision and cut
surfaces continuous, including when a dialogue animates the face.
"""
import itertools
import math

from mathutils import Vector

ROWS = ((1.465, .035, .044, -.021), (1.486, .056, .060, -.024), (1.512, .076, .074, -.025),
        (1.541, .092, .084, -.026), (1.570, .102, .093, -.025), (1.598, .105, .095, -.023),
        (1.625, .104, .094, -.020), (1.654, .101, .091, -.015), (1.684, .093, .082, -.008),
        (1.710, .074, .067, -.001), (1.728, .042, .039, .003), (1.735, .005, .006, .005))
# Millimetres relative to the bind origin, ordered chin to crown.
LEVELS = (1465, 1486, 1509, 1524, 1531, 1536, 1537, 1537.5, 1537.9, 1539, 1544, 1549,
          1555, 1559, 1565, 1573, 1590, 1602, 1607, 1612, 1617, 1620, 1629,
          1635, 1640, 1654, 1684, 1710, 1728, 1735)
COLUMNS = (0, 7.5, 15, 21, 29, 34, 37.5, 41, 46, 54, 75)
NAMES = ("Face.Blink", "Face.Open", "Face.Round", "Face.Wide", "Face.Teeth",
         "Face.Raise", "Face.Frown", "Face.Transit", "Face.Whiskers", "Face.Beard")


def palette(canvas, x, y, size, index=0, skin=(173, 140, 116), hair=None):
    """Twelve flat material colours. No feature or expression is painted."""
    iris = ((88, 103, 91), (105, 80, 56), (79, 96, 100), (102, 108, 90),
            (66, 82, 72), (86, 78, 60))[index]
    brow = ((91, 83, 68), (97, 83, 64), (76, 69, 58), (105, 102, 91),
            (83, 78, 65), (81, 74, 61))[index]
    colours = ((207, 194, 168), iris, (36, 37, 32), (88, 63, 53), brow,
               (134, 86, 71), (161, 106, 88), (68, 40, 36), (204, 182, 148),
               (102, 63, 47), tuple(skin[:3]), tuple(hair[:3]) if hair else brow)
    for j in range(size // 8):
        for i in range(size):
            canvas.put(x+i, y+j, colours[i*len(colours)//size] + (255,))


def flat_uv(texcoords):
    """Preserve the feature polygons and give every skin corner one swatch."""
    return [(x, y) if y > .90 else (10.5/12, .9375) for x, y in texcoords]


def _bell(t, centre, width):
    return math.exp(-((t-centre)/width)**2)


def _point(x, z, section):
    """Rest point and local facial movements; arguments and deltas in mm."""
    rx, ry, cy = section
    a, s = abs(x), 1 if x > 0 else -1 if x < 0 else 0
    d = {key: Vector() for key in NAMES}
    y = cy - ry * math.sqrt(1-(a/rx)**2)
    # Ogee curve of cheek and temple. Pin the outer seam and the crown.
    y -= 6 * _bell(a, 52, 21) * _bell(z, 1580, 18)
    y += 4 * _bell(a, 51, 14) * _bell(z, 1543, 19)
    y -= 8 * _bell(a, 0, 31) * _bell(z, 1508, 15)
    # Nasal root at the eyes. The alae widen at the base of the tip.
    bridge = {1555: 4, 1559: 17, 1565: 36, 1573: 33, 1590: 21,
              1602: 13, 1607: 10, 1612: 8, 1617: 6, 1620: 5, 1629: 3}
    y -= bridge.get(z, 0) * _bell(a, 0, 11 if z <= 1573 else 9)
    y -= 14 * _bell(a, 14, 6) * _bell(z, 1563, 7)

    # A small oral vestibule. Lip corners stay pinned during speaking.
    mouth = max(0., 1-(a/29)**2)
    height = z
    if 1524 <= z <= 1549:
        height = z + (1536-z)*(1-mouth)*.59 if a <= 29 else z
        chin = {1524: 14, 1531: 24, 1536: 26, 1537: 21, 1537.5: 20, 1537.9: 22,
                1539: 27, 1544: 24, 1549: 15}
        y -= chin[z]*mouth
        if z == 1544:
            height += 1.2*_bell(a, 7.5, 4)
        lip = {1524: -.65, 1531: -.86, 1536: -1., 1537: -.93,
               1537.5: .07, 1537.9: .1, 1539: .16, 1544: .11, 1549: .04}[z]
        for key, drop, spread, front in (("Open", 13, 0, 0), ("Round", 9, -6, 4.5),
                                          ("Wide", 5, 6, 0), ("Teeth", 6, 2, 0)):
            d["Face."+key] = Vector((spread*s*min(1, a/22)*_bell(a, 23, 15),
                                      -front*mouth, drop*lip*mouth))
        if z == 1537.5:
            d["Face.Teeth"].z -= 4.8*mouth
            d["Face.Teeth"].y -= 2.5*mouth
    if z == 1509:
        d["Face.Open"].z -= 5*mouth
        d["Face.Round"].z -= 3*mouth
    if 1544 <= z <= 1555:
        d["Face.Whiskers"].y -= 6*_bell(a, 14, 12)
    if 1486 <= z <= 1559:
        beard = _bell(a, 37, 16)*_bell(z, 1524, 29) + _bell(a, 0, 29)*_bell(z, 1496, 17)
        d["Face.Beard"] = Vector((s*beard, -5*beard, -4*beard))

    # Curved sclera and lids. The closure moves both rims to a common fold.
    eye = max(0., 1-((a-37.5)/16.5)**2)
    if 1590 <= z <= 1640:
        socket = _bell(a, 38, 18)
        y += 4.5*socket*_bell(z, 1612, 11)
        if 1602 <= z <= 1620 and 21 <= a <= 54:
            arch = .15+.85*math.sqrt(eye)
            height = 1612+(z-1612)*arch - 1.3*(a-37.5)/16.5
            y -= {1602: 5, 1607: 9, 1612: 10, 1617: 10, 1620: 8}[z]*eye
            if 1607 <= z <= 1617:
                d["Face.Blink"] = Vector((0, -.4*eye, (1612-z)*arch*.98-1.4*eye))
            elif z == 1620:
                d["Face.Blink"] = Vector((0, -eye, -3*eye))
        if 21 <= a <= 54:
            d["Face.Transit"].x = (a-37.5)*s*.25*_bell(z, 1611, 16)
        if 1629 <= z <= 1640:
            weight = _bell(z, 1632, 8)*_bell(a, 38, 27)
            height += 3*weight - 1.5*_bell(a, 16, 7)
            y -= 6*weight
            d["Face.Raise"].z += 5*weight
            d["Face.Frown"].z += (4 if x < 0 else -4)*weight
    return Vector((x, y, height))*.001, d


def _colour(a, z):
    if 21 < a < 54:
        if 1607 <= z < 1617:
            return 2 if 34 < a < 41 else 1 if 29 < a < 46 else 0
        if z == 1617:
            return 3
    if z == 1629 and 15 < a < 54:
        return 4
    if a < 29:
        return {1531: 6, 1536: 7, 1537: 7, 1537.5: 8, 1537.9: 7, 1539: 5}.get(z)
    return None


def build(rows=ROWS, point_fn=_point, eye_columns=COLUMNS):
    vertices, polygons, uvs, params = [], [], [], []
    keys = {name: [] for name in NAMES}

    def add(p, u, v, deltas=None):
        vertices.append(tuple(p))
        params.append((.012+.976*u, min(.85, .012+.976*v)))
        for name, offsets in keys.items():
            offsets.append(deltas[name]*.001 if deltas else Vector())
        return len(vertices)-1

    def poly(indices, colour=None):
        polygons.append(tuple(indices))
        uvs.extend(params[i] if colour is None else ((colour+.5)/12, .9375) for i in indices)

    # Concentrate edge loops around the eyes and mouth. Sparse rings meet
    # the unchanged skull with no T joints, even in a fully open jaw pose.
    rings = []
    for z in LEVELS:
        h = z / 1000
        lo, hi = next((a, b) for a, b in itertools.pairwise(rows) if a[0] <= h <= b[0])
        t = (h-lo[0])/(hi[0]-lo[0])
        section = [1000*(a+t*(b-a)) for a, b in zip(lo[1:], hi[1:])]
        rx = section[0]
        cols = eye_columns if 1590 <= z <= 1640 else COLUMNS[:5]+(46, 62, 75) if 1524 <= z <= 1573 else (0, 23, 47, 75)
        xx = [-a for a in reversed(cols[1:])] + list(cols)
        scale = min(1., .82*rx/75)
        ring = []
        for a in xx:
            # Pin the oral contact width while the jaw tapers to the chin.
            x = a*scale if len(cols) == 4 else a - math.copysign(max(0, abs(a)-29)*(1-scale)*75/46, a)
            p, deltas = point_fn(x, z, section)
            u = .5+math.asin(x/rx)/math.radians(144)
            ring.append((a, add(p, u, (h-rows[0][0])/(rows[-1][0]-rows[0][0]), deltas)))
        rings.append(ring)

    def join(lower, upper, z=None):
        i = j = 0
        while i+1 < len(lower) or j+1 < len(upper):
            x = lower[i+1][0] if i+1 < len(lower) else math.inf
            y = upper[j+1][0] if j+1 < len(upper) else math.inf
            start = lower[i][0]
            face = [lower[i][1]]
            if x <= y:
                i += 1
                face.append(lower[i][1])
            if y <= x:
                face.append(upper[j+1][1])
            face.append(upper[j][1])
            if y <= x:
                j += 1
            colour = _colour(abs((start+x)/2), z) if z and x == y else None
            if z == 1559 and 7.5 < abs((start+x)/2) < 15:
                colour = 9
            poly(face, colour)

    for r, (bottom, top) in enumerate(itertools.pairwise(rings)):
        join(bottom, top, LEVELS[r])
    for side in (-1, 1):
        seam, edge = [], []
        for h, rx, ry, cy in rows:
            a = side*math.radians(72)
            point = (rx*math.sin(a), cy-ry*math.cos(a), h)
            seam.append((h, add(point, .5+side*.5, (h-rows[0][0])/(rows[-1][0]-rows[0][0]))))
        for ring, z in zip(rings, LEVELS):
            edge.append((z/1000, ring[0 if side < 0 else -1][1]))
        join(edge, seam) if side < 0 else join(seam, edge)
    return (vertices, polygons), uvs, keys


def bind(obj, texcoords, keys, tile=(0, 0, 1, 1)):
    uv = obj.data.uv_layers.active or obj.data.uv_layers.new(name="UVMap")
    u, v, w, h = tile
    for loop, (x, y) in zip(obj.data.loops, texcoords, strict=True):
        uv.data[loop.index].uv = (u+w*x, v+h*y)
    if obj.data.shape_keys is None:
        obj.shape_key_add(name="Basis", from_mix=False)
    for name, offsets in keys.items():
        shape = obj.shape_key_add(name=name, from_mix=False)
        shape.value = 0.
        for vertex, target, delta in zip(obj.data.vertices, shape.data, offsets, strict=True):
            target.co = vertex.co+delta


def facial_hair(skin):
    """Fit the sideburns, moustache and chin to the animated mouth.

    Unselected locks sit beneath the skin. Selected patches follow the same
    contours as the jaw, with turned-under edges at the top and bottom.
    """
    from mathutils.bvhtree import BVHTree

    vertices, polygons, volumes = [], [], {}
    faces = [tuple(p.vertices) for p in skin.data.polygons]
    for name in ("Face.Whiskers", "Face.Beard", "Face.Stubble"):
        target = volumes[name] = {}
        source = skin.data.shape_keys.key_blocks.get(name)
        surface = BVHTree.FromPolygons([v.co+skin.location for v in
                                        (source.data if source else skin.data.vertices)], faces)

        def point(x, z, surface=surface, name=name):
            p = surface.ray_cast((x*.001, -.25, z*.001), (0, 1, 0))[0]
            if p is None:
                raise ValueError(f"{name} misses the jaw at {x}, {z}")
            return p

        def lock(tip, target=target):
            idx = len(vertices)
            target[idx] = tip
            vertices.append(tuple(tip+Vector((0., .028, 0.))))
            return idx

        if name == "Face.Stubble":
            # Small tapered locks, distributed over both cheeks and chin.
            for i in range(157):
                x = -58+116*((i*.618034+.056*math.sin(i*4.431))%1)
                z = 1488+68*((i*.414214+.046*math.cos(i*2.825))%1)
                if abs(x) > 44+.5*(z-1488) or (abs(x) < 30 and z > 1519):
                    continue
                root = point(x, z)
                across = Vector((.001, x*.000012, .0001))
                tip = root+Vector((x*-.000015, -.0036, -.0033))
                polygons.append((lock(root+across), lock(root-across), lock(tip)))
            continue

        # Cross-sections in mm. The moustache fans down from the philtrum,
        # and the beard rounds the jaw without covering the moving lower lip.
        if name == "Face.Whiskers":
            profile = [(0, 1546, 1553), (6, 1544, 1556), (13, 1542, 1555),
                       (20, 1540, 1552), (26, 1537, 1548), (32, 1532, 1542),
                       (35, 1531, 1535)]
            steps = 4
        else:
            profile = [(0, 1473, 1517), (9, 1474, 1515), (18, 1476, 1515),
                       (25, 1479, 1519), (29, 1481, 1525), (32, 1483, 1535),
                       (36, 1486, 1544), (44, 1492, 1549), (52, 1499, 1555),
                       (60, 1506, 1561), (66, 1515, 1566), (70, 1524, 1569)]
            steps = 8
        columns = [(-x, lo, hi) for x, lo, hi in profile[:0:-1]]+profile
        rows = []
        for r in range(steps+1):
            t = r/steps
            row = []
            for x, lo, hi in columns:
                p = point(x, lo+(hi-lo)*t)
                depth = .004+.003*math.sin(t*math.pi)+.0007*math.sin(1.3*x+.6*t)
                out = Vector((p.x*5., -1., -.18)).normalized()
                row.append(lock(p+out*depth))
            rows.append(row)
        for low, high in itertools.pairwise(rows):
            for i in range(len(low)-1):
                polygons.append((low[i], low[i+1], high[i+1], high[i]))
        rim = rows[0]+[row[-1] for row in rows[1:-1]]+rows[-1][::-1]+[row[0] for row in rows[-2:0:-1]]
        edge = {i: lock(target[i]+Vector((0., .015, 0.))) for i in rim}
        for a, b in itertools.pairwise(rim+rim[:1]):
            polygons.append((b, a, edge[a], edge[b]))
    return (vertices, polygons), volumes


def bind_hair(obj, volumes):
    obj.shape_key_add(name="Basis", from_mix=False)
    for name, target in volumes.items():
        key = obj.shape_key_add(name=name, from_mix=False)
        key.value = 0.
        for i, point in target.items():
            key.data[i].co = point-obj.location


def select_worker(parts, face_id):
    """Blender previews use the same proportions as DefaultNpcAppearance."""
    index = int(face_id.split("-")[-1])-1
    values = {"Identity.Angular": (.12, .95, 0., .58, 0., .78)[index],
              "Identity.Full": (.24, 0., 1., .06, .65, .12)[index],
              "Face.Transit": float(index >= 4),
              "Face.Whiskers": float(index in (1, 2, 5)),
              "Face.Beard": float(index == 2),
              "Face.Stubble": float(index in (0, 4))}
    for obj in parts:
        if obj.data.shape_keys:
            for key in obj.data.shape_keys.key_blocks:
                if key.name in values:
                    key.value = values[key.name]
