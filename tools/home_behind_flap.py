"""The inaccessible bedroom. All shapes are solids, batched by cloth/finish."""
from collections import defaultdict
from itertools import groupby, pairwise
from math import cos, sin, tau
from random import Random

import bar_parts as bp
import interior_kit as kit
from mathutils import Vector


def solid(rows):
    """Sweep a closed cross section; keep winding through the local reflection."""
    count = len(rows[0])
    end = (len(rows)-1)*count
    faces = [tuple(reversed(range(count))), tuple(range(end, end+count))]
    for i in range(0, end, count):
        for j in range(count):
            a, b = i+j, i+(j+1)%count
            faces.append((a, b, b+count, a+count))
    mesh = ([tuple(p) for row in rows for p in row], faces)
    if bp.signed_volume(mesh) < 0:
        return mesh[0], [tuple(reversed(face)) for face in faces]
    return mesh


def build(b):
    batches = defaultdict(list)
    rng = Random(406)
    edges = Random(206)
    finishes = {
        'Oak': ('RoomWood', (.24, .157, .115)),
        'Veneer': ('RoomWood', (.355, .255, .175)),
        'Pewter': ('PaintedMetal', (.48, .41, .29)),
        'Sheet': ('BedLinen', (.49, .46, .37)),
        'Cover': ('RoomUpholstery', (.28, .32, .29)),
        'Drape': ('RoomUpholstery', (.22, .255, .25)),
        'Oxblood': ('RoomUpholstery', (.385, .166, .113)),
        'Shade': ('Plain', (.98, .62, .282)),
        'Pane': ('Plain', (.39, .59, .69)),
        'Cotton': ('BedLinen', (.815, .776, .643)),
        'Gauze': ('BedLinen', (.68, .621, .514)),
        'Soaked': ('BedLinen', (.429, .139, .095)),
        'Clot': ('BedLinen', (.32, .044, .041)),
        'Skin': ('Plain', (.54, .345, .26)),
        'Lip': ('Plain', (.268, .105, .081)),
        'Dark': ('Plain', (.065, .036, .031)),
        'White': ('Plain', (.94, .89, .74)),
        'Chestnut': ('Plain', (.245, .122, .078)),
        'Umber': ('Plain', (.133, .070, .055)),
        'Copper': ('Plain', (.341, .178, .098)),
        'Iris': ('Plain', (.23, .29, .242)),
    }

    def box(key, at, size, bevel=.009):
        batches[key].append(kit.joint_box(at, size, bevel))

    # Against the west wall, with two pillows and a collapsed, ridged quilt.
    box('Oak', (-1.88, .24, 2.69), (1.38, .42, 2.04))
    box('Veneer', (-1.88, .55, 3.76), (1.46, 1.1, .085))
    box('Oak', (-1.88, 1.094, 3.76), (1.49, .055, .111))
    box('Sheet', (-1.88, .52, 2.69), (1.395, .193, 2.03), .058)
    box('Veneer', (-1.88, .335, 1.64), (1.46, .67, .075))
    for x in (-2.205, -1.555):
        box('Sheet', (x, .699, 3.412), (.59, .174, .436), .079)
    folds = []
    for i in range(19):
        x = -2.59 + .079*i
        y = .693 + .052*sin(2.11*i)
        z = 2.883+.15*sin(.55*i)
        folds.append([(x, .62, 1.72), (x, .62, z), (x, y+.07, z+.065),
                      (x, y+.025, z-.12), (x, y+.014, 2.26), (x, .685, 1.72)])
    batches['Cover'].append(solid(folds))
    # A faded woven border follows the creases at the foot of the quilt.
    rows = []
    for section in folds:
        x, h, _ = section[5]
        h0, h1 = (h+(section[4][1]-h)*(z-1.72)/.54 for z in (1.81, 1.97))
        rows.append([(x, h0-.018, 1.81), (x, h1-.018, 1.97),
                     (x, h1+.029, 1.97), (x, h0+.021, 1.81)])
    batches['Oxblood'].append(solid(rows))

    # Unlettered cloth bindings and a small stack on the west wall shelf.
    box('Veneer', (-2.487, 1.182, 2.318), (.266, .044, 1.31), .006)
    for z in (1.813, 2.823):
        box('Oak', (-2.571, 1.063, z), (.098, .194, .048), .006)
    for i, h in enumerate((.263, .217, .235, .308, .289, .227)):
        box(('Cover', 'Oxblood', 'Drape', 'Sheet', 'Oak', 'Oxblood')[i],
            (-2.49+.012*sin(i*5), 1.204+h*.5, 1.852+i*.068), (.194, h, .064), .007)
    for i, key in enumerate(('Oak', 'Sheet', 'Cover')):
        box(key, (-2.493, 1.226+.044*i, 2.64+.015*cos(4*i)), (.196, .044, .296), .005)

    box('Oak', (-.873, .33, 3.57), (.51, .66, .52))
    box('Veneer', (-.873, .679, 3.57), (.55, .041, .55))
    for y in (.206, .493):
        box('Veneer', (-.873, y, 3.29), (.47, .267, .04))
        box('Pewter', (-.873, y, 3.25), (.101, .025, .05))
    # Turned foot, pleated shade and dark binding at both rims.
    def lamp(key, profile, count=10, pleat=0):
        batches[key].append(solid([
            [(-.772+(r-pleat*(i%2))*cos(tau*i/count), y,
              3.53+(r-pleat*(i%2))*sin(tau*i/count)) for i in range(count)]
            for y, r in profile]))

    lamp('Pewter', [(.6995, .107), (.72, .11), (.747, .062), (.758, .032),
                    (.924, .021), (.952, .046)])
    lamp('Shade', [(.943, .175), (1.178, .091)], 24, .014)
    lamp('Oak', [(.932, .179), (.951, .176)], 12)
    lamp('Oak', [(1.17, .096), (1.186, .094)], 12)
    lamp('Pewter', [(1.186, .022), (1.211, .018)], 8)
    box('Oak', (.807, 1.09, 3.561), (1.16, 2.18, .565))
    box('Veneer', (.807, 2.186, 3.561), (1.22, .058, .61))
    for sign in (-1, 1):
        x = .807+sign*.281
        box('Veneer', (x, 1.12, 3.257), (.547, 2.014, .046))
        box('Oak', (x, 1.19, 3.223), (.453, 1.716, .036))
        box('Pewter', (.807+sign*.06, 1.09, 3.181), (.021, .167, .055))
    # Heavy curtains over the narrow return, their hem just clear of the floor.
    box('Oak', (-.18, 2.593, 3.73), (.88, .045, .24))
    # Two heavy panels part over a sliver of the window. Keep the return wall closed.
    for panel in range(2):
        rows = []
        for i in range(14):
            x = -.585 + .432*panel + .028*i
            z = 3.737+.069*sin(1.46*i)
            hem = x + (.014 if panel else -.018)
            rows.append([(x, 2.587, z), (x, 2.587, z+.012),
                         (hem, .078+.019*cos(i), z+.018), (hem, .078+.019*cos(i), z-.012)])
        batches['Drape'].append(solid(rows))
    box('Pane', (-.187, 1.64, 3.851), (.282, 1.57, .012), .002)
    box('Oak', (-.187, 1.923, 3.826), (.246, .042, .032), .005)
    box('Veneer', (-.187, .851, 3.817), (.25, .04, .09), .006)

    # Local portrait coordinates. Positive depth faces the aperture.
    def world(x, y, z):
        return Vector((-.67+.74*x+.673*z, y, 2.35+.673*x-.74*z))

    def face(x, y, z):
        return world(.147+.756*x+.347*y, 2.002-.337*x+.83*y, .097+.87*z-.14*y)

    def oval(key, at, radii, space=face, slope=0):
        x, y, z = at
        w, h, d = radii
        batches[key].append(solid([
            [space(x+w*cos(a)*r, y+h*t+slope*w*cos(a)*r, z+d*sin(a)*r)
             for a in (tau*j/12 for j in range(12))]
            for t, r in ((-1, .22), (-.55, .84), (0, 1), (.55, .84), (1, .22))]))

    def wrap(profile, space, key, turns, width, tilt, *, sides=12, clean=False):
        # Each ring measures the centre, transverse radius and depth of a
        # cross section. Offset the tape along the changing body contour.
        def sample(y, a, lift):
            for lower, upper in pairwise(profile):
                if y <= upper[0]:
                    break
            f = max(0, min(1, (y-lower[0])/(upper[0]-lower[0])))
            x, z, w, d = (p+(q-p)*f for p, q in zip(lower[1:], upper[1:]))
            return space(x+(w+lift)*cos(a), y, z+(d+lift)*sin(a))

        batches[key].append(solid([[sample(y, tau*i/sides, 0) for i in range(sides)] for y, *_ in profile]))
        for j in range(turns):
            centre = profile[0][0]+(profile[-1][0]-profile[0][0])*(j+.5)/turns
            phase = rng.uniform(0, tau)
            rows = []
            for i in range(sides+1):
                a = tau*i/sides
                y = centre+tilt*sin(a+phase)
                r = .004+.003*(j%3)+.001*cos(3*a+phase)
                rows.append([sample(y+v*width, a, t) for v, t in
                             ((-.52, -.005), (.5, -.005), (.5, r), (-.52, r+.003))])
            colours = []
            for i in range(sides):
                colour = 'Cotton' if j%3 else 'Gauze'
                if not clean and 0 < i < sides//2:
                    # Mottled capillary stains crossing successive wraps.
                    stain = sin(1.18*i+.51*j)+.8*cos(1.48*j-.32*i)+rng.uniform(-.6, .6)
                    if stain > .66:
                        colour = 'Clot' if stain > 1.14 else 'Soaked'
                colours.append(colour)
            offset = 0
            for colour, sections in groupby(colours):
                last = offset + len(list(sections))
                if colour in ('Clot', 'Soaked'):
                    # Rough edges across the weave, with a lighter capillary
                    # fringe. Keep the underlying tape continuous and opaque.
                    batches['Gauze'].append(solid(rows[offset:last+1]))
                    bleed = []
                    for section in range(offset, last):
                        for step in range(3):
                            f = step/3
                            a, c = (rows[section][k].lerp(rows[section+1][k], f) for k in (2, 3))
                            out = (a-rows[section][1].lerp(rows[section+1][1], f)).normalized()
                            low = edges.uniform(.0, .32)
                            high = edges.uniform(.69, .99)
                            if step == 0 and section == offset:
                                low, high = .32, .54
                            bleed.append((a, c, out, low, high))
                    a, c = rows[last][2:]
                    bleed.append((a, c, (a-rows[last][1]).normalized(), .49, .68))
                    for dye, thickness, inset in [('Soaked', .002, 0), (colour, .0034, .078)]:
                        patch = []
                        for a, c, out, low, high in bleed:
                            top = a.lerp(c, low+inset)
                            bottom = a.lerp(c, high-inset)
                            patch.append([top-out*.001, bottom-out*.001, bottom+out*thickness, top+out*thickness])
                        batches[dye].append(solid(patch))
                        if colour == 'Soaked':
                            break
                else:
                    batches[colour].append(solid(rows[offset:last+1]))
                offset = last

    # Sweep the cloth along the bones. Rotate the cross sections through the
    # bent joint so the knee and elbow keep their volume at steep angles.
    def limb(start, joint, end):
        a, b, c = map(Vector, (start, joint, end))
        lower, upper = (b-a).normalized(), (c-b).normalized()
        bend = (b-a).length

        def section(x, distance, z):
            offset = distance-bend
            t = min(1., max(0., .5+offset/.18))
            direction = lower.lerp(upper, t).normalized()
            across = direction.cross(Vector((0, 0, 1))).normalized()
            centre = b + lower*min(0., offset) + upper*max(0., offset)
            return world(*(centre + across*x + across.cross(direction)*z))

        return section, bend, bend+(c-b).length

    raised_knee = (-.242, .934, .184)
    near_ankle = (-.037, .563, .113)
    far_ankle = (.398, .545, -.199)
    for ankle, knee, hip in ((far_ankle, (.079, .788, -.14), (.086, 1.179, -.124)),
                             (near_ankle, raised_knee, (.011, 1.181, .069))):
        leg, k, length = limb(ankle, knee, hip)
        wrap([(0, 0, 0, .03, .035), (.095, 0, 0, .038, .044),
              (k*.61, 0, 0, .059, .064), (k, 0, 0, .054, .058),
              (k+.134, .008, 0, .083, .09), (length-.094, .014, 0, .104, .103),
              (length, 0, 0, .113, .099)], leg, 'Gauze', 10, .088, .018, sides=10)
        x, y, z = ankle
        oval('Gauze', (x-.018, y-.054, z), (.042, .106, .043), world, .78)

    def spine(x, y, z):
        # Counter-rotate the rib cage above the pelvis. Lift the far shoulder
        # against the upstroke of the web, taper back to the fixed neck pivot.
        pull = max(0., min(1., (y-1.42)/.28, (1.915-y)/.15))
        a = .45*pull
        return world(.068+(x-.068)*cos(a)+z*sin(a), y-.28*z*pull,
                     z*cos(a)-.036*pull-(x-.068)*sin(a))

    # Opposing arcs of the shoulder and pelvic girdles, seen in profile.
    wrap([(1.042, .042, -.02, .109, .134), (1.11, .071, -.036, .165, .188),
          (1.19, .058, -.045, .221, .218), (1.263, .046, -.03, .209, .211),
          (1.362, .035, -.01, .151, .163), (1.479, .05, -.003, .104, .13),
          (1.566, .054, .019, .116, .143), (1.608, .006, .041, .164, .155),
          (1.666, -.011, .052, .192, .165), (1.707, .016, .029, .18, .155),
          (1.761, .086, .012, .127, .145), (1.801, .119, -.006, .084, .096),
          (1.85, .123, .002, .049, .055), (1.949, .128, .046, .057, .062)],
         spine, 'Gauze', 14, .073, .041, sides=16)
    # The swelling has its own continuous wrap. Its lower contour stands
    # clear of the thighs. No suspension line cuts across the highlight.
    wrap([(1.088, -.105, .088, .084, .084), (1.102, -.127, .094, .122, .108),
          (1.144, -.143, .102, .177, .151), (1.214, -.151, .112, .224, .202),
          (1.295, -.157, .117, .244, .225), (1.363, -.146, .111, .236, .216),
          (1.436, -.121, .092, .204, .196), (1.499, -.078, .073, .152, .161),
          (1.546, -.014, .031, .095, .112)], world, 'Cotton', 9, .063, .032,
         sides=20, clean=True)
    raised_wrist = (-.399, 2.064, -.167)
    low_elbow = (.385, 1.48, .087)
    for wrist, elbow, shoulder, clean in (
            (raised_wrist, (-.306, 1.808, -.251), (.016, 1.767, -.143), True),
            ((.223, 1.247, .006), low_elbow, (.154, 1.696, .091), False)):
        arm, e, length = limb(wrist, elbow, shoulder)
        wrap([(-.073, 0, 0, .024, .029), (.06, 0, 0, .037, .042),
              (e, 0, 0, .046, .048), (length-.109, 0, 0, .055, .061),
              (length, 0, 0, .059, .061)], arm, 'Gauze', 7, .102, .025, sides=8, clean=clean)

    # Keep the head wrappings with the face through the delayed neck turn.
    batches['BodyGauze'] = batches.pop('Gauze')
    batches['BodyCotton'] = batches.pop('Cotton')
    batches['BodySoaked'] = batches.pop('Soaked')
    batches['BodyClot'] = batches.pop('Clot')

    # Asymmetric jaw, deep socket, a single glassy eye and parted lips.
    oval('Skin', (0, 0, 0), (.128, .16, .132))
    oval('Lip', (-.047, .029, .12), (.05, .035, .015), slope=.21)
    oval('EyeDark', (-.047, .03, .128), (.042, .023, .012), slope=.18)
    oval('EyeWhite', (-.047, .029, .135), (.036, .017, .009), slope=.17)
    oval('EyeIris', (-.043, .029, .142), (.014, .015, .004))
    oval('EyeDark', (-.043, .029, .146), (.008, .011, .003))
    oval('EyeWhite', (-.048, .036, .15), (.0034, .0034, .002))
    oval('Lip', (.011, -.077, .117), (.049, .026, .015), slope=-.25)
    oval('Dark', (.014, -.075, .127), (.036, .012, .006), slope=-.26)
    for j, (height, width, skew, radius) in enumerate((
            (-.134, .063, -.17, .115), (-.029, .045, -.17, .143),
            (.010, .076, .81, .150), (.089, .062, -.058, .14),
            (.134, .063, .08, .117), (.169, .034, .03, .079))):
        rows = []
        for i in range(21):
            a = tau*i/20
            x = radius*cos(a)
            y = height + skew*x
            rows.append([face(x*k, y+width*v, radius*sin(a)*k) for k, v in
                         ((.75, -.5), (.75, .5), (1.09, .5), (1.12, -.5))])
        batches['Gauze' if j%2 else 'Cotton'].append(solid(rows))

    # Parted crown and loose clumps, expressed in portrait space. Keep
    # the eye and the corner of the mouth clear through the neck turns.
    def lock(material, points):
        rows = []
        for x, y, z, w in points:
            rows.append([world(x+w*dx, y, z+w*dz) for dx, dz in
                         ((-1, 0), (-.32, .58), (1, .04), (.15, -.63))])
        batches[material].append(solid(rows))

    for i in range(7):
        shift = (i-3)*.028
        side = 1 if i >= 3 else -1
        lock(('Umber', 'Chestnut', 'Copper')[i%3], [
            (.145+shift*.55, 2.146, .053, .037),
            (.184+shift*.7, 2.172-abs(shift)*.39, .096, .039),
            (.195+shift, 2.158-abs(shift)*.54, .145, .038),
            (.19+side*.069+shift*.65, 2.108-abs(shift)*.45, .203, .034),
            (.16+side*.105+shift*.41, 2.045, .203, .023),
            (.144+side*.121+shift*.37, 1.983, .18, .009)])
    # Thick back fall tapers to uneven points. The ends trail the skull.
    for i in range(10):
        r = i/9
        y = 1.419+.22*r+.065*sin(4*i)
        x = .27+.108*r
        z = -.067+.216*r
        lock(('Chestnut', 'Umber', 'Umber', 'Chestnut', 'Copper')[i%5], [
            (.203, 2.125, .047+r*.074, .042),
            (.25+r*.04, 2.077, z+.041, .042),
            (.255+r*.046, 1.976, z+.036, .036),
            (x+.011, 1.87, z, .046),
            (x+.029, 1.784, z-.013, .033),
            (x+.013*sin(i), (1.78+y)*.5, z-.046, .039),
            (x+.03*cos(i), y+.061, z-.065, .017),
            (x+.053*cos(i), y, z-.059, .002)])
    for i in range(4):
        d = .015*i
        lock(('Chestnut', 'Umber', 'Chestnut', 'Copper')[i], [
            (.086, 2.115, .119, .026), (.044-d, 2.048, .107+d, .027),
            (.015-d, 1.977, .048+d, .03), (.035-d, 1.893, .05+d, .026),
            (.023-d, 1.813, .045+d, .018), (-.046+d, 1.685+d, .087+d, .002)])
    for i in range(3):
        d = i*.024
        lock(('Umber', 'Chestnut', 'Copper')[i], [
            (.259+d*.28, 2.065, .197, .019), (.263+d*.41, 1.983, .212, .022),
            (.209+d, 1.902, .212, .017), (.193+d, 1.832, .197, .02),
            (.22+d, 1.75, .21-d, .012), (.195+d, 1.674+d, .19, .002)])

    # Parallel sections keep both faces of each thin ribbon planar. Twisting a
    # broad quad about its length lets the diagonals cut through the other face.
    pins = defaultdict(list)
    lens = Vector((.70, 1.663, .842))

    def strip(start, end, width, drop, colour, pin_start=0., pin_end=1.):
        axis = (end-start).normalized()
        side = axis.cross(lens-start).normalized()
        normal = axis.cross(side)
        roll = rng.uniform(-.48, .48)
        across = side*cos(roll)+normal*sin(roll)
        v = axis.cross(across)*.0032
        phase = rng.uniform(0, tau)
        rows = []
        for i in range(9):
            t = i/8
            p = start.lerp(end, t) - Vector((0, drop*4*t*(1-t), 0))
            u = across*width*(.5+.024*cos(10*t+phase))
            rows.append([p-u-v, p+u-v, p+u+v, p-u+v])
            pins['Web'+colour].extend([pin_start+(pin_end-pin_start)*t]*4)
        batches['Web'+colour].append(solid(rows))
        return [sum(row, Vector())*.25 for row in rows]

    runs = []
    for i, (x, y, z, end, width, drop) in enumerate((
        (*raised_wrist, (-2.62, 2.78, 1.76), .088, .024),
        (.01, 1.64, 0, (-2.62, 2.12, 1.16), .072, .16),
        (.05, 1.18, -.12, (-2.62, .84, 1.13), .101, .06),
        (*raised_knee, (-2.62, .48, 1.46), .06, .08),
        (.02, 1.17, -.12, (-2.62, 1.79, 3.24), .061, .21),
        (.096, 1.79, -.045, (-1.73, 2.86, 2.42), .064, .025),
        (.133, 1.72, -.05, (.45, 2.86, 3.61), .09, .042),
        (.093, 1.63, .01, (1.46, 2.53, 2.86), .076, .094),
        (*low_elbow, (1.46, 1.78, 2.62), .089, .105),
        (.16, 1.187, .1, (1.46, .98, 2.87), .068, .095),
        (*far_ankle, (1.46, .33, 3.02), .074, .055),
        (*near_ankle, (-1.01, .0, 1.93), .038, .086),
    )):
        start = world(x, y, z)
        anchor = Vector(end)
        runs.append(strip(start, anchor, width*.84, drop, 'Cotton' if i%3 else 'Gauze'))

    # Every branch shares its two junctions and their motion with the parent runs.
    for first, second in ((0, 1), (2, 3), (7, 6), (9, 8)):
        strip(runs[first][4], runs[second][2], .022, .06, 'Gauze', .5, .25)

    for name, pieces in batches.items():
        group = 'Room'
        finish = name
        for prefix in ('Body', 'Eye', 'Web'):
            if name.startswith(prefix):
                group, finish = prefix, name[len(prefix):]
                break
        if name in ('Lip', 'Dark', 'Skin', 'Gauze', 'Cotton'):
            group = 'Head'
        if name in ('Chestnut', 'Copper', 'Umber'):
            group = 'Hair'
        if name in ('Shade', 'Pane'):
            group = name
        sheet, tint = finishes[finish]
        geometry = kit.merge_all(pieces)
        lo, hi = kit.bounds(geometry)
        centre = tuple((a+c)/2 for a, c in zip(lo, hi))
        local = kit.translated(geometry, tuple(-v for v in centre))
        b.add('Home Locked Room Interior '+name, tuple(c-a for a, c in zip(lo, hi)),
              sheet, role='inspection', group=group, position=centre, geometry=bp.to_source(local),
              tint=(*tint, 1), wall_weights=pins.get(name))
