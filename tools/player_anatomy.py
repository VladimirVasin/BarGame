"""Hero anatomy in bind metres. All detail is baked before the Unity import."""
import math

import character_joint_surfaces as joints
from mathutils import Vector

# Height, lateral radius, sagittal radius and spine offset. The last two
# stations form the clavicle shelf and the sloping base of the neck.
TORSO = (
    (.920, .148, .087, .012), (.970, .144, .083, .010),
    (1.020, .141, .087, .005), (1.083, .139, .083, .004),
    (1.145, .148, .089, .002), (1.204, .162, .096, .001),
    (1.247, .169, .099, -.002), (1.304, .177, .102, -.003),
    (1.350, .176, .098, -.004), (1.403, .163, .080, -.005),
    (1.469, .063, .054, -.010),
)


def bell(x, centre, width):
    return math.exp(-((x - centre) / width) ** 2)


def contour(point, scale, clothed):
    x, y, z = point / scale
    u = abs(x)
    if z < .96:
        return
    # The knit bridges the sternum, hangs off the ribs and blouses over the belt.
    if clothed:
        y -= .007 * bell(z, 1.05 + .12*x, .040) * bell(u, .04, .09) if y < 0 else 0
        y += .004 * bell(z, 1.107 - .18*x, .033) if y < 0 else 0
    elif y < 0:
        # Broad outer pectoral, recessed sternum, subcostal arch and ASIS.
        y -= .019 * bell(u, .077, .056) * bell(z, 1.30 + .09*u, .056)
        y += .005 * bell(u, 0, .022) * bell(z, 1.315, .085)
        y += .009 * bell(z, 1.249 - .09*u, .019) * bell(u, .073, .067)
        y -= .006 * bell(z, 1.212 - .40*u, .032) * bell(u, .072, .065)
        y -= .007 * bell(z, 1.012, .078) * bell(u, 0, .079)
        y += .004 * bell(z, 1.020, .016) * bell(u, 0, .014)
        y -= .005 * bell(z, 1.395 + .11*u, .020) * bell(u, .088, .057)
        y += .008 * bell(z, 1.410, .028) * bell(u, 0, .030)
        y -= .005 * bell(u, .120, .023) * bell(z, .979, .05)
    else:
        y += .011 * bell(u, .088, .047) * bell(z, 1.325, .081)
        y -= .008 * bell(u, 0, .022)
        y -= .008 * bell(z, 1.085, .092) * bell(u, 0, .11)
    # Keep the axilla hollow. The outer edge of the clavicle slopes down.
    if 1.38 < z < 1.44:
        z += .034 - .021*(u/.18)**2
    point.xyz = Vector((x, y, z)) * scale


def shoulder(builder, side, radial):
    """Sweep from the scapula out to the humerus, opening under the deltoid."""
    sign = 1 if side == "L" else -1
    pivot = builder.points["shoulder." + side]
    points = []
    for span, height, depth, rise in ((.102, 1.381, .039, .035),
                                      (.133, 1.344, .058, .088),
                                      (.205, 1.343, .063, .064)):
        for r in radial:
            up = r.z / (.039 * builder.scale * .815)
            front = r.y / (.039 * builder.scale * .86)
            outer = span > .17
            x = span + (.025 if outer else .001) * up
            # Tuck the anterior axillary fold into the ribs on the inner side.
            y = depth * front * (1 + .52*min(0., up))
            z = height + rise*up + (.016 if outer else 0.)*min(0., up)**2
            points.append(builder.v(sign*x, -.003+y, z))
    return points + [pivot + r for r in radial]


def deltoid(result, row, cap, arm, scale):
    # The seam belongs on the arm below its pivot. Leaving it centred on
    # the bone head pinches the top when the A-pose closes into an idle.
    bone = result.rig.data.bones[row["bone"]]
    axis = (bone.tail_local - bone.head_local).normalized()
    for i, (a, b) in enumerate(zip(row["vertices_a"], row["vertices_b"])):
        p = joints._point(arm, b)
        outside = max(0., (p.z - bone.head_local.z) / (.040*scale))
        p += axis * ((.103 - .043*outside) * scale)
        for obj, index in ((cap, a), (arm, b)):
            joints._move(obj, index, p)
            joints._assign(obj, index, {"chest": .14, row["bone"]: .86})
        row["points_blender"][i] = dict(zip(("x", "y", "z"), p))
    for obj in (cap, arm):
        obj.data.update()


def limbs(builder, rows):
    for side in ("L", "R"):
        for stem, bone_name in (("Thigh", "thigh"), ("Shin", "shin")):
            obj = rows["GEO_" + stem + "." + side]
            bone = builder.result.rig.data.bones[bone_name + "." + side]
            axis = bone.tail_local - bone.head_local
            for vertex in obj.data.vertices:
                p = (vertex.co + obj.location)
                t = (p - bone.head_local).dot(axis) / axis.length_squared
                radial = (p - bone.head_local - axis*t) / builder.scale
                front = max(0., -radial.y/.055)
                if stem == "Thigh":
                    # Quads lie forward and narrow to the patellar tendon.
                    p.y -= builder.d(front*(.009*bell(t, .48, .33) + .006*bell(t, .94, .06)))
                    p.x += builder.d(radial.x * .068*bell(t, .42, .37))
                else:
                    p.y -= builder.d(.007*front*bell(t, .01, .12))
                    p.y += builder.d(.009*max(0., radial.y/.055)*bell(t, .34, .21))
                    p.x -= builder.d(radial.x*.13*bell(t, .73, .17))
                    p.z += builder.d(.009*radial.x/.04*bell(t, 1., .09)*(1 if side == "L" else -1))
                if (stem == "Thigh" and t > .99) or (stem == "Shin" and t < .01):
                    p += axis * (t - (p - bone.head_local).dot(axis) / axis.length_squared)
                vertex.co = p - obj.location
            obj.data.update()


def foot(builder, side):
    """Six rounded transverse sections, a raised medial arch and offset great toe."""
    ankle = builder.points["ankle." + side]
    sign = 1 if side == "L" else -1
    vertices = []
    for y, width, bottom, top in ((.052, .025, .009, .067), (.022, .038, 0., .111),
                                  (-.025, .041, .002, .128), (-.078, .042, .006, .077),
                                  (-.131, .051, 0., .051), (-.190, .040, .003, .029)):
        for i in range(8):
            a = math.tau * i / 8
            x, h = math.cos(a), math.sin(a)
            inner = max(0., -sign*x)
            arch = .015 * inner * bell(y, -.079, .039)
            z = bottom + (top-bottom) * (.5 + .5*math.copysign(abs(h)**.64, h))
            toe = (.012*(1-inner) + .011*sign*x) if y < -.18 else 0.
            vertices.append(builder.v(width*x, y+toe, z+arch*(1-h)*.5) + Vector((ankle.x, ankle.y, 0)))
    return closed_strip(vertices, 8)


def closed_strip(vertices, n):
    faces = [tuple(reversed(range(n)))]
    for base in range(0, len(vertices)-n, n):
        for i in range(n):
            a, b = base+i, base+(i+1)%n
            faces.append((a, b, b+n, a+n))
    faces.append(tuple(range(len(vertices)-n, len(vertices))))
    return vertices, faces


def briefs(builder):
    """One continuous waist and seat, splitting into two short fitted legs."""
    points, weights, faces, corners = [], [], [], []

    # Mirror the print from the centre seam to the back. The remaining three
    # panels wrap the inside of each leg, with a UV cut at the inseam.
    columns = (8, 84, 146, 200, 262, 338, 393, 448, 504)

    def strip(lower, upper, bottom, top, sign=1):
        chart = columns if len(lower) == 8 else columns[:6] + columns[4::-1]
        indices = range(len(lower))[::sign]
        for k, j in enumerate(indices):
            i = indices[k-1]
            faces.append((lower[i], lower[j], upper[j], upper[i]))
            start = i if sign == 1 else j
            a, b = chart[start:start+2][::sign]
            corners.extend(((a, bottom), (b, bottom), (b, top), (a, top)))

    def cap(ring, y):
        faces.append(tuple(ring))
        for i in range(len(ring)):
            angle = math.tau * i / len(ring)
            corners.append((420 + 3*math.cos(angle), y + 3*math.sin(angle)))

    # The front and back centre of the seat meet along a short shared
    # inseam. The side panels start bending before the leg openings.
    for z, width, front, back, blend in ((.849, .183, .109, .122, .08),
                                         (.944, .161, .096, .106, 0.)):
        for i in range(10):
            a = math.tau * i / 10
            x, y = math.sin(a), -math.cos(a)
            points.append(builder.v(width*x, .010 + y*(back if y > 0 else front),
                                    z + blend*(.14*abs(x) - .042*abs(y))))
            mix = blend * min(1., 2*abs(x))
            weights.append({"pelvis": 1.-mix, "thigh."+("L" if x > 0 else "R"): mix})
    strip(range(10), range(10, 20), 118, 8)
    cap(range(10, 20), 18)
    for y in (.048, -.027):
        points.append(builder.v(0., y, .803))
        weights.append({"pelvis": 1.})

    # Copy the same eight spokes as the thigh. In the bind pose the two
    # femurs have different fore/aft offsets inside the skin.
    parts = {p.obj.name: p.obj for p in builder.result.parts}
    for side, sign in (("L", 1), ("R", -1)):
        upper = [(sign*i) % 10 for i in range(6)] + [20, 21]
        bone = "thigh." + side
        thigh = parts["GEO_Thigh." + side]
        top = 118
        for span, ease, mix, bottom in ((-.175, 1.14, .92, 151), (0., 1.14, 1., 185),
                                        (.27, 1.12, 1., 248)):
            lower = list(range(len(points), len(points)+8))
            ring = []
            for i in range(8):
                j = (6-i if sign == 1 else 5+i) % 8
                p = thigh.data.vertices[8+j].co
                ring.append(thigh.location + p.lerp(thigh.data.vertices[16+j].co, span))
            centre = sum(ring, Vector()) / len(ring)
            for p in ring:
                points.append(centre + (p-centre)*ease)
                weights.append({bone: mix, "pelvis": 1.-mix})
            strip(lower, upper, bottom, top, sign)
            upper, top = lower, bottom
        cap(upper[::-sign], 242)

    obj = builder.add_part("CLO_Briefs", (points, faces), "Shirt", "clothing",
                           "pelvis", "Body", "clothing")
    uv = obj.data.uv_layers.new(name="Briefs")
    for loop, (x, y) in zip(uv.data, corners, strict=True):
        loop.uv = (x/512, 1-y/256)
    for index, binding in enumerate(weights):
        joints._assign(obj, index, binding)
    obj["bp_wardrobe_slot"] = "briefs"
    joints._surface(builder.result, obj)
    return obj


def shoulder_normals(result):
    """Continue the deltoid highlight across capped renderer partitions."""
    parts = {p.obj.name: p.obj for p in result.parts}
    for seam in result.joint_surfaces["seams"]:
        if not seam["id"].startswith("Skin shoulder."):
            continue
        cap, arm = (parts[name] for name in seam["renderers"])
        bone = result.rig.data.bones[seam["bone"]]
        axis = (bone.tail_local - bone.head_local).normalized()
        normals = []
        for obj in (cap, arm):
            values = [Vector() for _ in obj.data.vertices]
            for loop, normal in zip(obj.data.loops, obj.data.corner_normals):
                values[loop.vertex_index] += normal.vector
            normals.append([n.normalized() for n in values])
        for a, b in zip(seam["vertices_a"], seam["vertices_b"]):
            p = joints._point(arm, b) - bone.head_local
            radial = (p-axis*p.dot(axis)).normalized()
            normals[0][a] = normals[1][b] = radial
            # Follow the rounded shoulder instead of the flat closure polygon.
            surface = Vector((math.copysign(.46, bone.head_local.x) if radial.z > 0 else radial.x,
                              radial.y * 1.45, radial.z + .15))
            normals[0][a-10] = surface.normalized()
        for obj, values in zip((cap, arm), normals):
            obj.data.normals_split_custom_set_from_vertices(values)
