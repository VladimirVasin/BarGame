"""Metre-sized watch furniture and original four-ink street prints for City and Ridge.

Local forward is +Z. Brackets sit on z=0, the sentry door is flush with y=0.
Lettering, duty cycles, collisions and shared finishes belong to the City runtime.
"""
import hashlib
import itertools
import json
import math
import runpy
import sys
from pathlib import Path

sys.dont_write_bytecode = True
east = runpy.run_path(str(Path(__file__).with_name("build-city-east-exit-3d-model.py")))
kit, bp, bpy = (east[key] for key in ("kit", "bp", "bpy"))
box, beam, cylinder = (east[key] for key in ("box", "beam", "cylinder"))
name = "CityWatchKit3D"
out = east["MODEL_DIR"]
anchors = {
    "PetrolMotor": {"Exhaust": (.193, .443, 1.68)},
    "Generator": {"Outlet": (-.68, .525, 2.33), "TowerFeed": (-.66, 9.80, 1.39)},
    "Booth": {"Door": (0, 0, 1), "Bulb": (0, 2.29, 1.21)},
    "CameraMount": {"Pivot": (0, .12, .46)},
    "HandLight": {"Lens": (0, 0, .14)},
    "Portrait": {"PortraitCaption": (0, -1.46, .101)},
    "Poster": {"PosterCaption": (0, -.4161, .026)},
}


class Assembly:
    def __init__(self):
        self.parts = {}

    def add(self, role, solid):
        if bp.signed_volume(solid) <= 0:
            raise ValueError((role, kit.bounds(solid)))
        self.parts.setdefault(role, []).append(solid)

    def panel(self, role, center, size, bevel=.009):
        self.add(role, box(center, size, min(bevel, min(size) * .22)))

    def stud(self, role, center, radius, depth, segments=8):
        shape = cylinder((0, 0, 0), radius, depth, segments)
        self.add(role, kit.translated(bp.u_rotated(shape, (90, 0, 0)), center))

    def line(self, role, width, *points):
        for a, b in itertools.pairwise(points):
            self.add(role, beam(a, b, width))

    def joined(self):
        return {role: kit.merge_all(items) for role, items in self.parts.items()}


def tube(points, radius, sides=8):
    """Sweep one continuous jacket, carrying the cross-section through each bend."""
    vector = east["Vector"]
    path = [vector(p) for p in points]
    vertices, faces = [], []
    tangent = (path[1] - path[0]).normalized()
    axis = tangent.orthogonal().normalized()
    for i, point in enumerate(path):
        along = (path[min(i+1, len(path)-1)] - path[max(0, i-1)]).normalized()
        axis = tangent.rotation_difference(along) @ axis
        tangent = along
        other = tangent.cross(axis)
        for j in range(sides):
            angle = math.tau * j / sides
            offset = axis * math.cos(angle) + other * math.sin(angle)
            vertices.append(tuple(point + radius * offset))
            if i:
                a = (i-1)*sides + j
                b = (i-1)*sides + (j+1) % sides
                faces.append((a, b, b+sides, a+sides))
    faces.append(tuple(reversed(range(sides))))
    faces.append(tuple(range(len(vertices)-sides, len(vertices))))
    return vertices, faces


def generator():
    """Air-cooled petrol set in the front bay, in the tower's local metre frame."""
    a = Assembly()
    p = a.panel
    # A sunk pad remains level on the surveyed grades. The rear bay stays clear.
    p("Concrete", (-.36, -.055, 1.91), (1.24, .31, .90), .026)
    for x in (-.855, .135):
        for z in (1.65, 2.17):
            p("Rubber", (x, .13, z), (.12, .06, .105))
            p("SteelLight", (x, .158, z), (.13, .012, .11))
        a.add("SteelDark", tube([(x, .18, 1.9), (x, .18, 1.65), (x, .201, 1.61),
                                 (x, .24, 1.59), (x, .79, 1.59), (x, .84, 1.61),
                                 (x, .86, 1.66), (x, .86, 2.16), (x, .84, 2.21),
                                 (x, .79, 2.23), (x, .24, 2.23), (x, .201, 2.21),
                                 (x, .18, 2.17), (x, .18, 1.898)], .023))
        a.add("Rubber", tube([(x, .86, 1.77), (x, .86, 2.05)], .029))
    for z in (1.64, 2.18):
        a.line("SteelDark", .049, (-.86, .186, z), (.14, .186, z))
        a.line("SteelDark", .038, (-.86, .69, z), (.14, .69, z))
    for x in (-.64, -.12):
        p("SteelLight", (x, .222, 1.91), (.105, .037, .585))
        p("Rubber", (x, .255, 1.91), (.093, .030, .34))

    # Pressed tank, rolled seam, filler neck, cap and fuel line to the carburettor.
    p("SteelOxide", (-.36, .768, 1.91), (.93, .15, .558), .032)
    p("SteelDark", (-.36, .739, 1.91), (.95, .016, .573))
    a.add("SteelLight", cylinder((-.55, .85, 1.91), .069, .02, 12))
    a.add("Rubber", cylinder((-.55, .87, 1.91), .071, .025, 12))
    p("SteelLight", (-.55, .886, 1.91), (.108, .013, .028))
    a.add("Rubber", tube([(-.38, .70, 1.7), (-.38, .56, 1.7), (-.36, .52, 1.7),
                          (-.30, .48, 1.72), (-.22, .48, 1.79)], .013))

    frame = a
    a = Assembly()
    p = a.panel
    # Alternator and finned engine block. The recoil starter faces the street.
    a.add("SteelLight", tube([(-.78, .423, 1.90), (-.28, .423, 1.90)], .159, 12))
    for x in (-.745, -.705, -.665, -.625, -.38):
        a.add("SteelDark", tube([(x, .423, 1.90), (x+.02, .423, 1.90)], .165, 12))
    p("SteelDark", (-.13, .416, 1.926), (.373, .298, .34), .038)
    for y in (.55, .584, .618, .652):
        p("SteelLight", (-.147, y, 1.911), (.30, .017, .26))
    p("SteelDark", (-.147, .605, 1.911), (.254, .137, .21))
    a.stud("SteelOxide", (-.13, .427, 2.116), .173, .084, 16)
    a.stud("Rubber", (-.13, .427, 2.158), .135, .014, 16)
    for i in range(10):
        a.add("SteelDark", kit.translated(bp.u_rotated(box((0, .086, 0), (.026, .118, .016), .003),
                                                       (0, 0, 36*i)), (-.13, .427, 2.169)))
    a.stud("SteelLight", (-.13, .427, 2.172), .048, .024, 12)
    a.line("Rubber", .015, (-.233, .523, 2.14), (-.261, .623, 2.14))
    p("Rubber", (-.261, .62, 2.14), (.103, .033, .042))
    # Perforated exhaust cover on the opposite side and outboard tailpipe.
    p("SteelDark", (-.11, .494, 1.691), (.32, .214, .15), .018)
    for i in range(6):
        p("Rubber", (-.23+i*.048, .5, 1.615), (.023, .129, .009))
    a.add("SteelLight", tube([(.037, .466, 1.68), (.138, .466, 1.68), (.19, .444, 1.68)], .034))
    a.add("Rubber", tube([(.184, .447, 1.68), (.193, .443, 1.68)], .024))

    # Starter solenoid, short loom and starter case bolted to the crankcase.
    a.add("SteelDark", tube([(-.40, .374, 1.734), (-.206, .374, 1.734)], .051))
    a.add("SteelLight", tube([(-.358, .437, 1.722), (-.259, .437, 1.722)], .026))
    a.add("Rubber", tube([(-.364, .437, 1.722), (-.4, .437, 1.722),
                          (-.47, .542, 1.796), (-.47, .542, 2.07)], .009))
    motor = a.joined()
    a = frame
    p = a.panel
    # Breaker, analogue meter and locking plug with a strain relief.
    p("SteelDark", (-.577, .526, 2.116), (.462, .254, .147), .017)
    p("SteelLight", (-.577, .526, 2.193), (.427, .219, .014))
    p("Rubber", (-.462, .561, 2.202), (.137, .097, .017))
    p("SteelLight", (-.462, .565, 2.213), (.112, .067, .009))
    a.line("Rubber", .007, (-.462, .534, 2.22), (-.484, .586, 2.22))
    p("SteelOxide", (-.465, .461, 2.215), (.061, .044, .033))
    a.stud("SteelDark", (-.68, .525, 2.22), .083, .052, 12)
    a.stud("SteelOxide", (-.68, .525, 2.254), .067, .029, 12)
    a.stud("Rubber", (-.68, .525, 2.299), .048, .082, 12)

    # Short slack loop to a weatherproof disconnect. Keep it inside the pad and
    # pier line of travel. Clip the riser outside the front diagonal bracing.
    a.add("Rubber", tube([(-.68, .525, 2.33), (-.68, .50, 2.38), (-.698, .435, 2.395),
                          (-.765, .325, 2.38), (-.885, .262, 2.337), (-1.037, .253, 2.255),
                          (-1.177, .326, 2.113), (-1.287, .491, 1.905), (-1.34, .712, 1.679),
                          (-1.34, .834, 1.555), (-1.34, .94, 1.555)], .023))
    p("SteelDark", (-1.34, 1.076, 1.525), (.29, .325, .197), .016)
    p("SteelLight", (-1.34, 1.076, 1.63), (.254, .292, .022))
    p("SteelOxide", (-1.34, 1.07, 1.658), (.052, .134, .045))
    a.add("Rubber", cylinder((-1.34, .896, 1.555), .043, .057))
    a.add("SteelLight", tube([(-1.34, 1.22, 1.49), (-1.34, 8.71, 1.49), (-1.32, 8.78, 1.49),
                              (-1.26, 8.81, 1.49), (-.76, 8.81, 1.49), (-.692, 8.84, 1.44),
                              (-.66, 8.91, 1.39), (-.66, 9.80, 1.39)], .028))
    for y in (1.54, 3.08, 4.62, 6.16, 7.70, 8.64):
        p("SteelDark", (-1.34, y, 1.477), (.098, .041, .115))
    # The stock junction's outgoing raceway ends at the canopy. Follow the
    # hanging arm to its fixed swivel, leaving the rotating fork unobstructed.
    a.add("Rubber", tube([(-.36, 11.50, 1.49), (-.36, 11.55, 1.49), (-.337, 11.54, 1.55),
                          (-.337, 11.54, 3.18), (-.29, 11.54, 3.23), (-.24, 11.54, 3.29)], .018))
    for z in (1.77, 2.49, 3.10):
        p("SteelService", (-.328, 11.54, z), (.068, .053, .034))
    return a.joined(), motor


def booth():
    a = Assembly()
    p = a.panel
    p("Concrete", (0, -.128, 0), (2.26, .256, 2.06), .013)
    p("Steel", (0, 1.2, -.95), (2.20, 2.4, .1))
    p("Steel", (0, 2.25, .95), (2.20, .30, .10))
    p("SteelDark", (0, 2.124, 1.022), (2.18, .048, .068))
    p("Roof", (0, 2.48, .15), (2.50, .16, 2.60), .023)
    p("SteelRust", (0, 2.408, 1.452), (2.44, .025, .018))
    for i in range(-4, 5):
        p("SteelDark", (i*.276, 2.562, .15), (.021, .025, 2.54))

    # A pair of worn sliding half-doors, fully retracted. Open sight slits
    # on either side have deep returns, rain guards and vertical dividers.
    for s in (-1, 1):
        x = s*1.05
        p("Steel", (x, .625, 0), (.1, 1.25, 1.80))
        p("Steel", (x, 2.145, 0), (.1, .51, 1.80))
        p("SteelDark", (s*1.071, 1.25, 0), (.188, .054, 1.46))
        p("SteelService", (s*1.083, 1.896, 0), (.242, .048, 1.52))
        p("SteelDark", (x, 1.57, -.18), (.075, .64, .049))
        for edge in (-1, 1):
            p("Steel", (x, 1.57, edge*.785), (.1, .64, .23))
            p("SteelDark", (s*1.077, 1.2, edge*.925), (.072, 2.4, .16))
            p("SteelRust", (s*1.097, .15, edge*.921), (.052, .207, .178))
        for z in (-.63, 0, .63):
            p("SteelService", (s*1.101, .67, z), (.021, 1.12, .035))
        p("SteelDark", (s*1.100, .079, 0), (.028, .148, 1.7))
        p("Steel", (s*.825, 1.05, .95), (.55, 2.10, .10))
        p("SteelService", (s*.818, 1.042, 1.029), (.529, 2.05, .055))
        p("Steel", (s*.82, 1.541, 1.062), (.397, .868, .022))
        p("Steel", (s*.82, .52, 1.062), (.397, .77, .022))
        p("SteelRust", (s*.818, .108, 1.069), (.487, .133, .018))
        p("SteelDark", (s*.655, 1, 1.065), (.108, .255, .028))
        a.line("SteelLight", .029, (s*.655, .925, 1.074), (s*.655, .925, 1.119),
               (s*.655, 1.067, 1.119), (s*.655, 1.067, 1.074))
        a.line("SteelDark", .046, (s*1.012, 2.06, 1), (s*1.012, 2.40, 1.376))
        for y in (.109, 2.268):
            a.stud("SteelLight", (s*1.034, y, 1.075 if y < 1 else 1.002), .019, .018)

    # Wired lamp, junction and drop, attached at the rear corner.
    p("SteelDark", (0, 2.371, 1.21), (.44, .07, .259))
    p("Glow", (0, 2.313, 1.21), (.33, .058, .163), .015)
    for x in (-.114, .114):
        p("SteelRust", (x, 2.319, 1.21), (.012, .092, .185))
    p("SteelService", (.783, 1.16, -1.039), (.28, .35, .10))
    a.line("Rubber", .022, (.784, -.04, -1.018), (.784, 2.27, -1.018),
           (.784, 2.375, -.91), (.784, 2.375, 1.21), (0, 2.375, 1.21))
    for y in (.37, 1.78, 2.15):
        p("SteelRust", (.784, y, -1.012), (.072, .019, .042))
    for x in (-.81, -.28, .28):
        p("SteelDark", (x, 1.2, -1.002), (.038, 2.36, .019))

    # Desk, log book and pen, stool stowed to one side, hardwired telephone.
    p("Timber", (.13, .789, -.706), (1.61, .063, .38))
    for x in (-.597, .86):
        p("SteelDark", (x, .384, -.57), (.05, .768, .05))
        p("SteelDark", (x, .741, -.714), (.05, .043, .396))
    p("Rubber", (-.247, .836, -.687), (.407, .032, .262))
    p("Plaster", (-.247, .85, -.687), (.382, .014, .246))
    p("Timber", (-.247, .852, -.687), (.017, .021, .251))
    a.line("Rubber", .009, (-.153, .861, -.613), (-.123, .861, -.738))
    a.add("Timber", cylinder((-.789, .444, -.323), .174, .048, 12))
    for s in (-1, 1):
        for t in (-1, 1):
            a.line("SteelDark", .031, (-.789+s*.122, 0, -.323+t*.122),
                   (-.789+s*.086, .436, -.323+t*.086))
    p("SteelDark", (.521, 1.43, -.837), (.26, .39, .137))
    a.stud("SteelService", (.505, 1.406, -.762), .089, .022, 12)
    a.stud("Rubber", (.505, 1.406, -.744), .042, .019)
    p("Rubber", (.515, 1.59, -.731), (.291, .055, .067))
    for x in (.391, .638):
        p("Rubber", (x, 1.576, -.738), (.078, .112, .111))
    a.line("Rubber", .013, (.638, 1.55, -.71), (.694, 1.196, -.742),
           (.676, 1.128, -.756), (.61, 1.091, -.783), (.57, 1.258, -.818))
    # The plan reserves a full-height clear lane for both player and sentry.
    for solids in a.parts.values():
        for solid in solids:
            lo, hi = kit.bounds(solid)
            if lo[0] < .549 and hi[0] > -.549 and lo[1] < 2.099 and hi[1] > .001 and hi[2] > -.5:
                raise ValueError(("Door blocked", lo, hi))
    return a.joined()


def optics():
    mount = Assembly()
    mount.panel("SteelRust", (0, 0, .025), (.194, .314, .05))
    mount.panel("SteelDark", (0, 0, .254), (.072, .068, .443))
    mount.line("Steel", .043, (0, -.118, .046), (0, -.023, .372))
    mount.add("SteelService", cylinder((0, .069, .46), .077, .102, 12))
    mount.line("Rubber", .017, (.058, .043, .043), (.047, -.076, .23),
               (.046, -.027, .41), (.038, .063, .438))
    for x in (-.073, .073):
        for y in (-.119, .119):
            mount.stud("SteelLight", (x, y, .053), .012, .011)

    camera = Assembly()
    camera.add("SteelDark", cylinder((0, .017, 0), .058, .035, 12))
    camera.panel("SteelService", (0, .129, 0), (.205, .198, .458), .021)
    camera.panel("SteelDark", (0, .129, .224), (.178, .158, .026))
    camera.panel("SteelLight", (0, .232, .039), (.249, .029, .591))
    for x in (-.113, .113):
        camera.panel("SteelLight", (x, .184, .039), (.02, .102, .591))
    camera.stud("Rubber", (0, .123, .261), .067, .058, 12)
    camera.stud("Steel", (0, .123, .292), .044, .009, 12)
    camera.stud("Rubber", (0, .123, .297), .035, .009, 12)

    horn = Assembly()
    horn.panel("SteelDark", (0, 0, .022), (.178, .28, .044))
    horn.panel("Steel", (0, -.064, .17), (.09, .065, .26))
    horn.stud("SteelRust", (0, 0, .237), .117, .203, 12)
    # Hollow spun bell, including the folded lip and inward return.
    horn.add("SteelService", kit.lathe([(.09, .33), (.14, .51), (.296, .728),
             (.296, .744), (.275, .744), (.118, .523), (.076, .342)], 16))
    horn.stud("Rubber", (0, 0, .347), .075, .028, 12)
    horn.stud("SteelDark", (0, 0, .441), .04, .163, 12)
    horn.line("Rubber", .019, (0, -.099, .26), (.012, -.167, .191),
              (.013, -.184, .137), (0, -.129, .019))

    torch = Assembly()
    torch.stud("Rubber", (0, 0, -.034), .025, .172, 10)
    torch.stud("Steel", (0, 0, -.11), .028, .02, 10)
    torch.stud("SteelDark", (0, 0, .079), .045, .08, 12)
    torch.stud("SteelService", (0, 0, .121), .048, .027, 12)
    torch.stud("Glow", (0, 0, .135), .04, .01, 12)
    torch.panel("SteelRust", (0, .025, .016), (.016, .008, .026))
    return {"CameraMount": mount.joined(), "CameraHead": camera.joined(),
            "Horn": horn.joined(), "HandLight": torch.joined()}


def mailbox():
    a = Assembly()
    p = a.panel
    p("Steel", (0, -.006, .088), (.429, .628, .176))
    p("SteelDark", (0, .304, .106), (.45, .032, .212))
    p("SteelService", (0, -.091, .177), (.384, .404, .021))
    p("SteelDark", (0, .183, .177), (.358, .053, .014))
    a.add("SteelRust", kit.translated(bp.u_rotated(box((0, 0, 0), (.374, .014, .055), .003),
                                                   (23, 0, 0)), (0, .208, .19)))
    a.stud("SteelLight", (.124, -.087, .188), .026, .028, 10)
    p("Rubber", (.124, -.087, .204), (.006, .024, .006))
    for y in (-.218, .04):
        p("SteelRust", (-.188, y, .185), (.03, .073, .028))
    return a.joined()


def print_shapes(small):
    """Flat ink separations, in hundredths of the sheet, from the bottom left."""
    fields = []

    def paint(ink, *polygon):
        fields.append((ink, polygon))

    paint("Paper", (0, 0), (100, 0), (100, 100), (0, 100))
    paint("Crimson", (4, 25), (96, 25), (96, 97), (4, 97))
    # Oblique fields behind the head break at the print margins.
    if small:
        paint("Shade", (4, 74), (54, 46), (4, 91))
        paint("Shade", (96, 59), (55, 53), (96, 74))
    else:
        paint("Shade", (4, 81), (71, 47), (96, 61), (96, 72), (71, 57), (4, 95))
    paint("Ink", (4, 25), (4, 33), (32, 43), (35, 52), (65, 52), (69, 43), (96, 32), (96, 25))
    paint("Shade", (34, 47), (45, 40), (69, 43), (48, 29), (35, 40))
    paint("Paper", (30, 42), (46, 32), (47, 25), (40, 25))
    paint("Crimson", (68, 43), (56, 30), (53, 25), (61, 25))
    paint("Shade", (5, 31), (25, 38), (31, 36), (12, 31))
    # Jaw, recessed ears, high parting, temple and cheek.
    paint("Ink", (21, 85), (29, 91), (41, 91), (45, 95), (65, 93), (79, 86),
          (75, 63), (67, 49), (57, 40), (43, 40), (29, 50))
    for side in (-1, 1):
        paint("Shade", (50+side*22, 67), (50+side*30, 69),
              (50+side*28, 59), (50+side*21, 57))
    paint("Shade", (25, 78), (39, 87), (59, 85), (70, 80), (74, 64),
          (69, 52), (57, 42), (43, 42), (29, 52), (27, 59))
    paint("Paper", (29, 79), (41, 86), (56, 84), (53, 71),
          (48, 69), (46, 61), (41, 57), (50, 55), (53, 48),
          (50, 43), (42, 44), (31, 53), (28, 62))
    paint("Ink", (24, 83), (41, 88), (64, 85), (68, 81),
          (54, 82), (38, 82), (31, 78), (27, 66))
    paint("Shade", (33, 89), (48, 92), (62, 90), (45, 90), (37, 87))
    paint("Ink", (70, 83), (67, 81), (71, 66), (75, 70))
    paint("Shade", (27, 58), (32, 64), (43, 62), (36, 59), (35, 51))
    paint("Ink", (70, 59), (64, 60), (60, 58), (66, 60), (67, 54))
    # Direct gaze, interrupted brow and short, compressed mouth.
    for side in (-1, 1):
        def eye(ink, *points, side=side):
            paint(ink, *((50+x*side, y) for x, y in points))
        eye("Ink", (1, 69), (13, 72), (23, 70), (11, 69), (5, 66), (2, 66))
        eye("Ink", (4, 66), (11, 69), (20, 67), (18, 64), (7, 63))
        eye("Paper", (6, 65), (10, 67), (15, 67), (18, 65), (12, 64))
        eye("Ink", (10, 67), (14, 67), (14, 64), (10, 64))
    paint("Ink", (49, 68), (52, 63), (57, 57), (51, 57))
    paint("Ink", (41, 57), (45, 58), (50, 56), (56, 58), (59, 57), (51, 54))
    paint("Crimson", (39, 50), (45, 53), (55, 53), (62, 50), (51, 50))
    paint("Ink", (38, 49), (44, 51), (56, 51), (62, 49), (54, 50), (45, 50))
    paint("Ink", (44, 47), (55, 47), (50, 46))
    # Areas of abrasion and earlier pasted layers along the edges.
    paint("Shade", (3, 5), (6, 11), (4, 12), (6, 21), (3, 19))
    if small:
        paint("Paper", (96, 97), (82, 97), (83, 94), (91, 92), (89, 89), (96, 85))
        paint("Shade", (99, 83), (81, 99), (99, 99))
        paint("Paper", (3, 72), (9, 68), (7, 67), (13, 61), (4, 62))
    else:
        paint("Paper", (4, 36), (13, 41), (11, 37), (16, 37), (4, 35))
        paint("Shade", (94, 6), (98, 15), (98, 3), (90, 3))
    return fields


def inside(point, polygon):
    # The overlapping ink boundaries are constraints, not nested holes.
    # Classify complete triangles by their centres after cutting the sheet.
    x, y = point
    hits = 0
    for (u, v), (s, t) in itertools.pairwise((*polygon, polygon[0])):
        if (v > y) != (t > y) and x < u + (y - v) * (s - u) / (t - v):
            hits += 1
    return hits % 2


def paint_separations(a, fields, w, h, front):
    """Cut inks into one coplanar sheet. Ragged patches leave uncovered wall visible."""
    from mathutils import Vector
    from mathutils.geometry import delaunay_2d_cdt

    points, boundaries = [], []
    for _, loop in fields:
        boundaries.append(list(range(len(points), len(points) + len(loop))))
        points.extend(Vector(xy) for xy in loop)
    verts, _, tris, _, _, _ = delaunay_2d_cdt(points, [], boundaries, 0, 1e-5)
    area = 0.
    for tri in tris:
        x, y, z = [verts[i] for i in tri]
        cross = (y - x).cross(z - x)
        if cross <= 0:
            raise ValueError("Inside-out print")
        uv = [(u, v) for u, v in (x, y, z)]
        centroid = (x + y + z) / 3
        ink = next((ink for ink, shape in reversed(fields) if inside(centroid, shape)), None)
        if ink is None:
            continue
        area += cross*.5
        a.parts.setdefault(ink, []).append(([(w*(u*.01-.5), h*(v*.01-.5), front) for u, v in uv],
                                            [(0, 1, 2)]))
    return area


def print_panel(small):
    a = Assembly()
    w, h, front, back = (.84, 1.14, .022, .004) if small else (3, 4, .096, .058)
    p = a.panel
    if small:
        p("Timber", (0, 0, .004), (w, h, .008))
    else:
        for s in (-1, 1):
            p("SteelRust", (s*1.15, 0, .031), (.12, 3.92, .062))
            p("SteelDark", (0, s*1.83, .047), (2.93, .107, .028))
    area = paint_separations(a, print_shapes(small), w, h, front)
    if not {"Ink", "Crimson", "Paper", "Shade"}.issubset(a.parts) or abs(area - 10000.) > .01:
        raise ValueError(area)
    shell = [(x*w/2, y*h/2, z) for z in (back, front) for x, y in ((-1,-1),(1,-1),(1,1),(-1,1))]
    faces = [(3, 2, 1, 0)] + [(i, (i+1)%4, (i+1)%4+4, i+4) for i in range(4)]
    a.parts["Paper"].append((shell, faces))
    for s in (-1, 1):
        for t in (-1, 1):
            a.stud("SteelRust", (s*w*.48, t*h*.482, front), w*.009, w*.006)
    return a.joined()


def bars():
    """Upper and lower lugs clear both the 0.72 and 0.85 m ground-floor frames."""
    a = Assembly()
    for s in (-1, 1):
        for t in (-1, 1):
            x, y = s*.401, t*.868
            a.panel("SteelRust", (x, y, .011), (.118, .114, .022))
            a.panel("SteelDark", (x, y, .061), (.039, .041, .106))
            a.stud("SteelService", (x-s*.038, y, .025), .012, .011)
        a.panel("SteelDark", (0, s*.868, .108), (.853, .046, .042))
        a.panel("SteelRust", (0, s*.50, .136), (.835, .041, .016))
    for i in range(-3, 4):
        x = i*.133
        a.panel("SteelDark", (x, 0, .115), (.029, 1.71, .032))
    # Oxidized ferrules on the lower welds, one more recent splice.
    for i in (-3, -1, 1, 3):
        a.panel("SteelService" if i == -1 else "SteelRust", (i*.133, -.809, .115),
                (.039, .079, .042))
    return a.joined()


def conduit(short=False):
    """The service loop ends at the wall plate of either camera or horn."""
    a = Assembly()
    a.panel("Steel", (0, .149, .057), (.223, .298, .114))
    a.panel("SteelDark", (0, .153, .12), (.239, .306, .021))
    a.panel("SteelService", (0, .149, .132), (.207, .268, .011))
    for x in (-.083, .083):
        for y in (.055, .24):
            a.stud("SteelRust", (x, y, .139), .011, .011)
    # Shorten only the straight run. Keep the box, fixings and bend full size.
    cut = 2.1 if short else 0
    a.add("SteelDark", cylinder((0, 1.717 - cut * .5, .035), .02, 2.854 - cut, 10))
    for y in ((.313, 3.133 - cut) if short else (.313, 1.021, 2.84, 3.133)):
        a.add("SteelRust", cylinder((0, y, .035), .027, .045, 10))
    for y in ((.472, 2.98 - cut) if short else (.472, 1.9, 2.98)):
        a.panel("SteelService", (0, y, .032), (.079, .027, .064))
    loop = ((0, 3.14, .035), (.024, 3.25, .054), (.09, 3.347, .061),
            (.09, 3.434, .064), (.046, 3.498, .04), (0, 3.547, .021), (0, 3.6, .021))
    a.line("Rubber", .019, *((x, y - cut, z) for x, y, z in loop))
    return a.joined()


def patch():
    """Two layers torn through at the edges and uneven roller strokes."""
    a = Assembly()
    fields = [
        ("Paper", [(0, 27), (2, 37), (0, 53), (2, 86), (5, 80), (9, 85),
                   (10, 95), (24, 96), (19, 71), (20, 33), (15, 6), (8, 10), (6, 4)]),
        ("Crimson", [(2, 39), (4, 73), (10, 80), (11, 89), (20, 90), (15, 20), (6, 17)]),
        ("Shade", [(72, 24), (76, 0), (92, 6), (93, 15), (99, 24), (96, 34), (99, 49),
                   (97, 62), (100, 98), (94, 94), (93, 100), (83, 92), (80, 77)]),
        ("Ink", [(86, 24), (96, 30), (94, 53), (89, 61)]),
        ("Paper", [(86, 54), (96, 70), (98, 93), (94, 87), (92, 92), (89, 90)]),
        ("Concrete", [(3, 33), (5, 24), (4, 20), (17, 21), (14, 13),
                         (49, 8), (70, 13), (92, 11), (92, 15), (89, 18), (97, 20),
                         (95, 36), (97, 37), (96, 45), (90, 55), (95, 57), (91, 67),
                         (94, 74), (87, 75), (91, 84), (69, 82), (53, 89), (30, 86),
                         (8, 90), (8, 83), (11, 81), (8, 74), (5, 75), (7, 63),
                         (3, 61), (8, 56), (5, 50), (4, 39), (10, 34)]),
        ("Plaster", [(9, 84), (46, 81), (40, 76), (21, 76), (13, 79)]),
        ("Plaster", [(52, 21), (87, 24), (94, 21), (63, 19)]),
        ("Plaster", [(80, 64), (93, 61), (87, 59), (64, 63)]),
    ]
    area = paint_separations(a, fields, 1.9, .7, .006)
    if not 6200 < area < 9500:
        raise ValueError(area)
    return a.joined()


def measured():
    frame, motor = generator()
    data = {"Booth": booth(), **optics(), "Mailbox": mailbox(),
            "Portrait": print_panel(False), "Poster": print_panel(True),
            "Bars": bars(), "Conduit": conduit(), "ShortConduit": conduit(short=True),
            "Patch": patch(), "Generator": frame, "PetrolMotor": motor}
    raw = east["manifest_for"](data)
    manifest = {key: raw[key] for key in ("signature", "units", "assemblies", "triangle_count")}
    manifest.update(generator=Path(__file__).name, anchors=anchors)
    power = sum(kit.triangle_count(mesh) for group in ("Generator", "PetrolMotor") for mesh in data[group].values())
    if manifest["triangle_count"] - power > 8500 or power > 4800:
        raise ValueError((manifest["triangle_count"], power))
    return data, json.dumps(manifest, indent=2) + "\n"


def main():
    data, body = measured()
    path = out / (name + ".json")
    if body != measured()[1]:
        raise ValueError("Nondeterministic City watch kit")
    if "--validate-only" in sys.argv:
        if path.read_text() != body:
            raise ValueError("Stale City watch kit")
    else:
        # Discard the old civilian booth's unique atlas chart. These pieces
        # use the same metric UVs and shared steel finishes as the tower.
        east["finish"].GROUPS.difference_update({"Booth", "Patch"})
        east["PITCH"].update({role: 2 for batch in data.values() for role in batch})
        root, groups = east["build_scene"](data, "ROOT_" + name)
        for group, items in anchors.items():
            for label, (x, y, z) in items.items():
                anchor = bpy.data.objects.new(label, None)
                bpy.context.scene.collection.objects.link(anchor)
                anchor.parent = groups[group]
                anchor.location = (x, z, y)
        bpy.ops.object.select_all(action="SELECT")
        bpy.context.view_layer.objects.active = root
        bpy.ops.export_scene.fbx(filepath=str(out / (name + ".fbx")), use_selection=True,
                                 object_types={"EMPTY", "MESH"}, axis_forward="-Z", axis_up="Y",
                                 apply_scale_options="FBX_SCALE_NONE", bake_space_transform=False,
                                 add_leaf_bones=False, bake_anim=False, mesh_smooth_type="FACE")
        path.write_text(body)
        for ext in (".fbx", ".json"):
            meta = out / (name + ext + ".meta")
            if meta.exists():
                continue
            template = (out / ("CityEastTower3D" + ext + ".meta")).read_text()
            guid = hashlib.md5((name + ext).encode()).hexdigest()
            lines = ["guid: " + guid if line.startswith("guid:") else line for line in template.splitlines()]
            meta.write_text("\n".join(lines) + "\n")
    print("CityWatchKit3D verified", json.loads(body)["triangle_count"])


if __name__ == "__main__":
    main()
