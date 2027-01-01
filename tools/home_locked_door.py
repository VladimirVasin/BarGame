"""Apartment side of the sealed door, in Home metres. Only the inspection hatch has a sightline."""
import math

import bar_parts as bp
import interior_kit as kit


def oval(half_run, radius, wire):
    """Closed round stock around two semicircles, long axis along X."""
    vertices, faces = [], []
    for end in range(2):
        for bend in range(5):
            angle = math.pi * (end + bend / 4 - .5)
            for i in range(6):
                phase = math.tau * i / 6
                r = radius + wire * math.cos(phase)
                vertices.append(((1 - 2 * end) * half_run + r * math.cos(angle),
                                 r * math.sin(angle), wire * math.sin(phase)))
    for i in range(0, len(vertices), 6):
        j = (i + 6) % len(vertices)
        for side in range(6):
            following = (side + 1) % 6
            faces.append((i + side, j + side, j + following, i + following))
    return vertices, faces


def cut_leaf(size, centre):
    # Flare the inside of the tunnel towards the centre of the room.
    w, h, d = size
    y = 1.663 - centre[1]
    pieces = []
    for side in (-1, 1):
        height = h/2 - side*y - .079
        pieces.append(kit.joint_box((0, y + side*(.079+height/2), 0), (w, height, d), .002))
        edge = (w/2 + .19)/2
        pieces.append(kit.joint_box((side*edge, y, 0), (w/2-.19, .158, d), .002))
    return bp.to_source(kit.merge_all(pieces))


def reinforce(add):
    iron, steel, brass, polished = [], [], [], []

    def plate(batch, x, y, z, width, height, depth, bevel=.005):
        batch.append(kit.joint_box((x, y, z), (width, height, depth), bevel))

    def pin(batch, x, y, z, diameter, depth, sides=8, horizontal=False):
        rod = bp.u_cylinder((0, 0, 0), (diameter, depth / 2, diameter), sides)
        turned = bp.u_rotated(rod, (0, 0, 90) if horizontal else (90, 0, 0))
        batch.append(kit.translated(turned, (x, y, z)))

    def padlock(x, y):
        # The shackle hangs on the projecting keeper behind its retaining head.
        pin(iron, x, y, .674, .032, .080)
        pin(polished, x, y, .630, .052, .015)
        bow = bp.u_rotated(oval(.033, .043, .013), (0, 0, 90))
        polished.append(kit.translated(bow, (x, y - .047, .650)))
        body = y - .128
        plate(brass, x, body, .650, .152, .123, .075, .014)
        plate(iron, x, body, .650, .159, .066, .080, .007)
        pin(polished, x, body, .607, .059, .010, 12)
        pin(iron, x, body + .007, .600, .020, .005)
        plate(iron, x, body - .007, .600, .010, .023, .005, .001)
        for offset in (-.057, .057):
            pin(brass, x + offset, body, .608, .011, .007)

    # The middle shoe takes the bracing palm at (.510, 1.38, .683).
    # Each shoe wraps the rail and seats on either the trim or the leaf.
    for y, lock_x, start in ((2.005, 1.077, .720), (1.380, .346, .065), (.498, 1.013, .065)):
        plate(steel, (start + 1.295) / 2, y, .733, 1.295 - start, .070, .040, .007)
        plate(iron, (start + 1.295) / 2, y, .711, 1.295 - start, .023, .006, .002)
        for x in ((.790, 1.255) if start > .5 else (.105, .510, .857, 1.255)):
            back = .758 if x in (.105, 1.255) else .793
            plate(iron, x, y, back - .009, .067, .181, .020)
            for sign in (-1, 1):
                plate(iron, x, y + sign * .044, .737, .054, .020, .084)
                pin(polished, x, y + sign * .070, back - .022, .023, .012, 6)
            plate(steel, x, y, .694, .059, .109, .022)
        padlock(lock_x, y)

    # A slack chain on two jamb studs. Equal arc-length spacing keeps the
    # alternating links engaged even where the slope is steepest.
    for x, y in ((.105, 1.068), (1.255, .958)):
        plate(iron, x, y, .750, .060, .105, .018)
        pin(steel, x, y, .723, .020, .052)
        pin(polished, x, y, .693, .047, .015, 6)

    def slope(t):
        return (-.110 + .88 * (2 * t - 1)) / 1.15

    def arc(t):
        m = slope(t)
        return (m * math.hypot(1, m) + math.asinh(m)) * 1.15 ** 2 / 3.52

    step = (arc(1) - arc(0)) / 22
    link = oval(step / 2 - .012, .020, .0075)
    for i in range(23):
        t = i / 22
        for _ in range(4):
            t -= (arc(t) - arc(0) - step * i) / (1.15 * math.hypot(1, slope(t)))
        centre = (.105 + 1.15 * t, 1.068 - .110 * t - .88 * t * (1 - t), .716)
        turned = bp.u_rotated(link, (90 * (i % 2), 0, 0))
        turned = bp.u_rotated(turned, (0, 0, math.degrees(math.atan(slope(t)))))
        steel.append(kit.translated(turned, centre))

    # Hinge and bolt have separate rigid transforms in Home.
    lid, latch = [], []
    plate(lid, .68, 1.663, .758, .363, .140, .022, .005)
    for side in (-1, 1):
        plate(iron, .68+side*.211, 1.663, .781, .038, .226, .024)
        plate(iron, .68, 1.663+side*.091, .781, .388, .044, .024)
    for side in (-1, 1):
        x = .68 + side * .204
        plate(steel, x, 1.663, .756, .038, .212, .027)
        for height in (1.580, 1.746):
            pin(polished, x, height, .739, .021, .012, 6)
        plate(steel, .68, 1.663 + side * .088, .756, .362, .036, .027)
        x = .68 + side * .118
        plate(iron, x, 1.730, .739, .046, .076, .015)
        pin(polished, x, 1.729, .727, .028, .067, horizontal=True)
    plate(lid, .68, 1.614, .736, .052, .061, .024)
    pin(latch, .727, 1.606, .715, .020, .305, horizontal=True)
    pin(latch, .746, 1.606, .691, .026, .055)
    pin(latch, .746, 1.606, .660, .034, .092, horizontal=True)
    plate(iron, .871, 1.606, .721, .023, .039, .052)
    for x in (.638, .704):
        plate(lid, x, 1.606, .722, .018, .040, .053)

    # Original apartment lever, below the middle rail. The grip sits at
    # (.952, 1.123, .690) with room for the fingers behind the spindle.
    plate(iron, 1.044, 1.091, .785, .084, .221, .018)
    plate(brass, 1.044, 1.091, .773, .069, .206, .012)
    for y in (1.003, 1.179):
        pin(iron, 1.044, y, .766, .011, .006)
    pin(iron, 1.044, 1.048, .763, .036, .011, 12)
    pin(polished, 1.044, 1.048, .757, .024, .006)
    plate(iron, 1.044, 1.048, .753, .004, .017, .003, .001)
    pin(iron, 1.044, 1.123, .760, .057, .020, 12)
    pin(polished, 1.044, 1.123, .751, .046, .013, 12)
    pin(brass, 1.044, 1.123, .715, .032, .081, 12)
    plate(brass, .969, 1.123, .690, .186, .037, .035, .009)
    pin(polished, .952, 1.123, .690, .044, .119, 12, horizontal=True)
    pin(brass, .890, 1.123, .690, .046, .012, 12, horizontal=True)

    # One static mesh per finish, with centred pivots for the Home importer.
    for name, batch, tint in (
            ("Flap", lid, (.32, .35, .34, 1)),
            ("Bolt", latch, (.62, .43, .24, 1)),
            ("Iron", iron, (.185, .187, .175, 1)),
            ("Bars", steel, (.395, .428, .414, 1)),
            ("Padlocks", brass, (.61, .428, .225, 1)),
            ("Hardware", polished, (.54, .53, .49, 1))):
        if any(bp.signed_volume(piece) <= 0 for piece in batch):
            raise ValueError("Inverted door fitting: " + name)
        geometry = kit.merge_all(batch)
        lo, hi = kit.bounds(geometry)
        if lo[0] < .04 or hi[0] > 1.32 or lo[2] < .59 or hi[2] > .795:
            raise ValueError("Door fitting outside frame or approach clearance: " + name)
        size = tuple(b - a for a, b in zip(lo, hi))
        centre = tuple((a + b) / 2 for a, b in zip(lo, hi))
        local = kit.translated(geometry, tuple(-v for v in centre))
        add("Home Locked Room Door " + name, size, centre, "PaintedMetal",
            geometry=bp.to_source(local), tint=tint)
