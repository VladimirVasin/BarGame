"""Static, text-free checkout dressing in Unity metres; no runtime primitives."""
from __future__ import annotations

import math

import bar_parts as bp
import interior_kit as kit


def boxes(specs, chamfer=.008):
    return kit.merge_all([bp.u_box(c, s, chamfer) for c, s in specs])


def pillow(center, size):
    """A sealed inflated wrapper, with a folded waist and thin heat-sealed ends."""
    x, y, z = center
    depth, height, width = size
    vertices, rings = [], []
    for level, broad, thick in ((0, .78, .13), (.055, .86, .16),
                                (.20, 1, .86), (.62, .96, 1),
                                (.86, .94, .70), (.945, .82, .16),
                                (1, .78, .13)):
        ring = []
        for i in range(8):
            angle = math.tau * i / 8
            ring.append(len(vertices))
            vertices.append((x + math.cos(angle) * depth * thick / 2,
                             y + (level - .5) * height,
                             z + math.sin(angle) * width * broad / 2))
        rings.append(ring)
    faces = [tuple(rings[0]), tuple(reversed(rings[-1]))]
    for low, high in zip(rings, rings[1:]):
        for i in range(8):
            j = (i + 1) % 8
            faces.append((low[j], low[i], high[i], high[j]))
    geometry = vertices, faces
    assert bp.signed_volume(geometry) > 0
    return geometry


def monitor_stack(add):
    """Two steel dual-view monitors, above the packing end on a bolted post.

    The cashier and a customer approaching from the aisle can both see the
    glass. One four-quadrant UV layout keeps all four feeds on one renderer.
    """
    pivot=(6.054,1.648,-3.355)
    def turn(geometry):
        return bp.u_rotated_about(geometry,(0,16,0),pivot)
    x,y,z=pivot
    case, dark, fasteners, glass=[],[],[],[]
    # Pole rises in the gap between the outer rail and the sweets.
    support=boxes([((5.813,1.10,-3.355),(.074,.022,.26)),
                   ((5.813,1.247,-3.355),(.046,.284,.046)),
                   ((5.923,1.396,-3.355),(.266,.032,.061))],.005)
    for row in range(2):
        h=y+(row-.5)*.258
        case.extend([((x,h,z),(.574,.254,.18)),((x,h,z-.095),(.52,.211,.040)),
                     ((x,h-.113,z+.094),(.540,.022,.015))])
        dark.extend([((x,h+.012,z+.092),(.55,.209,.012)),
                     ((x,h-.11,z+.102),(.264,.014,.006))])
        for j in range(8):
            dark.append(((x-.288,h+.064-j*.016,z-.022),(.006,.006,.092)))
            dark.append(((x+.288,h+.064-j*.016,z-.022),(.006,.006,.092)))
        for j in range(4):
            fasteners.append(((x+.167+j*.022,h-.112,z+.105),(.014,.010,.012)))
        for column in range(2):
            # Viewer faces -Z, so camera left is world +X.
            glass.append(bp.u_box((x+(.5-column)*.266,h+.012,z+.101),(.260,.195,.008),.002))
    obj=add("Checkout Surveillance Glass",turn(kit.merge_all(glass)),"",
            (.76,.94,.82,1),"register",emissive=True,casts_shadows=False)
    layer=obj.data.uv_layers[0]
    # Before the Y rotation, inset UVs half a texel to avoid adjacent feeds.
    vertices,_=kit.merge_all(glass)
    for loop in obj.data.loops:
        px,py,_=vertices[loop.vertex_index]
        col,row=int(px<x),int(py>y)
        u=.5-(px-x-(.5-col)*.266)/.260
        v=.5+(py-y-(row-.5)*.258-.012)/.195
        layer.data[loop.index].uv=((col+.004+.992*u)*.5,(row+.005+.990*v)*.5)
    return kit.merge_all([turn(boxes(case,.008)),support]), turn(boxes(dark,.001)), turn(boxes(fasteners,.002))


def build_checkout(asset, add_part, centre, size):
    x, _, z = centre
    width, height, length = size
    def add(name, geometry, sheet, tint, role="checkout", **kwargs):
        return add_part(asset, name, geometry, role, sheet, tint, **kwargs)

    # Three separate working zones, a recessed plinth, and a steel top with a
    # real relief edge. The open employee-side recess keeps knees off the case.
    add("Checkout Counter", boxes([
        ((x+.035, .53, z), (width-.23, .94, length-.04)),
        ((x-.355, .53, z-1.04), (.11, .94, 1.07)),
        ((x-.355, .53, z+1.04), (.11, .94, 1.07)),
        ((x, height-.035, z), (width, .07, length)),
        ((x-.015, .075, z), (width-.19, .15, length-.19)),
    ], .014), "Counter", (.31, .38, .32, 1))
    fascia = []
    for offset in (-1.03, 0, 1.03):
        # The middle panel sits behind the recessed hanging crisp display.
        panel_x = x-width/2+.027 + (.113 if offset == 0 else 0)
        fascia.append(((panel_x, .56, z+offset), (.038, .73, .998)))
        # Folded upper and lower returns seat each service panel on the case.
        for y in (.199, .921):
            fascia.append(((panel_x+.012, y, z+offset), (.052, .022, .97)))
    add("Checkout Front Panels", boxes(fascia, .007), "Counter", (.53, .49, .34, 1))

    metal = [
        ((x-width/2+.018, height+.026, z), (.035, .052, length-.08)),
        ((x+width/2-.018, height+.026, z+.88), (.035, .052, 1.25)),
        ((x, height+.026, z+length/2-.03), (width-.04, .052, .045)),
        ((x, height+.026, z-length/2+.03), (width-.04, .052, .045)),
        ((x, height+.026, z-.58), (width-.035, .052, .04)),
        ((x, height+.026, z+.55), (width-.035, .052, .04)),
        # Scanner window frame, receipt printer, cash drawer, coin tray.
        ((x-.08, height+.027, z+.37), (.29, .045, .32)),
        *(( (x-.08+side*.133,height+.060,z+.37), (.026,.030,.32)) for side in (-1,1)),
        *(( (x-.08,height+.060,z+.37+side*.148), (.248,.030,.024)) for side in (-1,1)),
        ((x+.19, height+.11, z+.93), (.23, .16, .22)),
        ((x+.05, height+.045, z+.84), (.56, .07, .55)),
        ((x+.255, height+.045, z-.30), (.20, .06, .29)),
    ]
    # Bag rack at the packing end, with a clear hand contact zone at z=-2.25.
    for zz in (z-1.30, z-1.06):
        metal.extend([((x+.25, 1.22, zz), (.028, .34, .028)),
                      ((x+.13, 1.38, zz), (.24, .025, .025))])
    # Feed belt wraps around two rollers. The packing end is a pressed metal
    # tray with a folded landing edge; its worktop stays below the cashier's palms.
    monitors,trim,knobs=monitor_stack(add)
    belt_center = (x-.09, height+.034, z-.185)
    belt = bp.u_box(belt_center, (.56, .042, .80), .015)
    add("Checkout Conveyor Belt", kit.merge_all([belt,trim]), "Counter", (.18, .19, .18, 1))
    rollers = []
    for dz in (-.595, .225):
        pivot = (belt_center[0], height+.029, z+dz)
        cylinder = bp.u_cylinder(pivot, (.044, .286, .044), 12)
        rollers.append(bp.u_rotated_about(cylinder, (0, 0, 90), pivot))
    steel = [((x-.005, height+.022, z-1.10), (.71, .038, .86)),
             ((x+.255, height+.080, z-.30), (.15, .014, .23))]
    for side in (-1,1):
        steel.extend([((x+side*.365, height+.047, z-1.10), (.024, .067, .86)),
                      ((belt_center[0]+side*.297, height+.039, belt_center[2]), (.020, .046, .89))])
    add("Checkout Rails Scanner Tray And Bag Rack",
        kit.merge_all([boxes(metal,.005), boxes(steel,.007), *rollers]),
        "ShelfMetal", (.47,.49,.44,1), "bag_rack")
    # Flush inset glass and four strips of steel around the scanner aperture.
    add("Checkout Scanner Glass",bp.u_box((x-.08,height+.066,z+.37),(.233,.012,.261),.004),
        "Counter",(.18,.24,.24,1))
    # Operator keyboard is on +X, facing the cashier. Customer display faces -X.
    add("Checkout Register", kit.merge_all([monitors,boxes([
        ((x+.06, height+.16, z+.78), (.39, .23, .43)),
        ((x+.06, height+.30, z+.80), (.14, .14, .30)),
        ((x+.07, height+.42, z+.80), (.10, .27, .38)),
        ((x-.31, height+.23, z+.76), (.05, .30, .035)),
        ((x-.31, height+.38, z+.76), (.065, .13, .25)),
    ], .010)]), "Counter", (.23, .26, .24, 1), "register")
    add("Checkout Register Keys", kit.merge_all([knobs,boxes([
        ((x+.266, height+.102+row*.041, z+.65+column*.071),
         (.013, .025, .047))
        for row in range(3) for column in range(4)
    ], .002)]), "", (.56, .55, .45, 1), "register", casts_shadows=False)
    add("Checkout Register Display", boxes([
        ((x+.126, height+.42, z+.80), (.012, .18, .29)),
        ((x-.349, height+.38, z+.76), (.012, .075, .19)),
    ], .002), "", (.24, .31, .22, 1), "register", emissive=True,
        casts_shadows=False)
    # Paper has actual thickness and bends. No printed signs or readable text.
    paper = [((x+.195, height+.20, z+.93), (.17, .014, .15)),
             ((x+.195, height+.16, z+.835), (.17, .095, .014))]
    for i in range(4):
        paper.append(((x+.10-i*.018, 1.20, z-1.17), (.018, .30, .23)))
    paper.extend([((x+.22, .80, z-1.26), (.20, .18, .21)),
                  ((x+.22, .82, z-1.00), (.20, .18, .21))])

    # A low stepped impulse display below the cashier's face and away from palms.
    stands = []
    for i in range(3):
        stands.append(((x-.23+i*.105, 1.085+i*.043, z-1.04),
                       (.11, .045, .72)))
    # Chips hang against the customer panel inside the counter footprint.
    for zz in (z-.25, z+.25):
        stands.append(((x-.355, .64, zz), (.022, .63, .018)))
        for y in (.35, .89):
            stands.append(((x-.338, y, zz), (.045, .032, .030)))
    for yy in (.35, .62, .89):
        stands.append(((x-.36, yy, z), (.022, .018, .56)))
    for row in range(2):
        for column in range(4):
            stands.append(((x-.380, .605+row*.28, z-.225+column*.15), (.092, .016, .016)))
    add("Checkout Decorative Snack Trays And Wire Rack", boxes(stands, .003),
        "ShelfMetal", (.24, .28, .25, 1), casts_shadows=False)
    snack_groups = [[], [], [], []]
    seals = []
    # Twenty-four bars/chocolate/gum packs and eight small chip bags.
    for row in range(3):
        for column in range(8):
            xx = x-.23+row*.105
            yy = 1.13+row*.043
            zz = z-1.34+column*.087
            centre_pack = (xx, yy, zz)
            geom = pillow(centre_pack, (.070, .085 if row == 0 else .065, .073))
            snack_groups[(row+column)%4].append(geom)
            seals.append(((xx-.036, yy, zz), (.008, .025, .058)))
    for row in range(2):
        for column in range(4):
            xx, yy, zz = x-.405, .50+row*.28, z-.225+column*.15
            snack_groups[(row+column+1)%4].append(pillow(
                (xx, yy, zz), (.065, .235, .142)))
            seals.append(((xx-.035, yy+.03, zz), (.008, .070, .095)))
    colors = ((.46, .29, .18, 1), (.57, .47, .23, 1),
              (.32, .40, .31, 1), (.43, .26, .27, 1))
    for i, (geometries, color) in enumerate(zip(snack_groups, colors), 1):
        add(f"Checkout Decorative Snack Wrappers {i:02d}",
            kit.merge_all(geometries), "Cardboard", color, casts_shadows=False)
    # Crumpled till slips and stacked empty paper cups on the far end.
    paper.extend([((6.27+i*.008,1.054+i*.005,-.887+i*.012),(.18,.005,.12)) for i in range(4)])
    cups=[bp.u_cylinder((5.985,1.112,-.898),(.076,.062,.076),12)]
    for i in range(3):
        cups.append(bp.u_cylinder((5.985,1.156+.009*i,-.898),(.083,.003,.083),12))
    add("Checkout Paper Bags And Till Rolls",kit.merge_all([boxes(seals,.001),boxes(paper,.002),*cups]),
        "Cardboard", (.65,.64,.52,1),"bag_rack",casts_shadows=False)

    # Wear stays limited to contact edges, panel feet and register-side hardware.
    wear = [((x-width/2+.006, .17, z+offset), (.012, .055, .38))
            for offset in (-1.05, .20, 1.15)]
    wear.extend([((x+.39, 1.058, z-.13), (.11, .012, .38)),
                 ((x+.41, .84, z+.80), (.018, .06, .16))])
    add("Checkout Contact Wear And Cable Ports", boxes(wear, .002),
        "Counter", (.23, .25, .22, 1), casts_shadows=False)

    # A visible practical over the warm pool. It belongs to trim rather than the
    # four fluorescent rows; lighting is still owned by the scene's six sources.
    lamp = [((6.05, 2.70, -2.10), (.52, .07, .56)),
            ((6.05, 3.035, -2.10), (.035, .60, .035)),
            ((6.05, 3.36, -2.10), (.20, .05, .20))]
    for dz in (-.27, .27):
        lamp.append(((6.05, 2.62, -2.10+dz), (.52, .14, .025)))
    for dx in (-.25, .25):
        lamp.append(((6.05+dx, 2.62, -2.10), (.025, .14, .54)))
    add("Checkout Warm Practical Housing", boxes(lamp, .005),
        "ShelfMetal", (.27, .30, .27, 1), "trim")
    add("Checkout Warm Practical Diffuser", bp.u_box(
        (6.05, 2.635, -2.10), (.43, .025, .45), .003),
        "", (.76, .58, .32, 1), "trim", emissive=True, casts_shadows=False)


def build_environment(asset, add_part):
    def add(name, geometry, sheet, tint, **kwargs):
        return add_part(asset, name, geometry, "trim", sheet, tint, **kwargs)
    # Recessed service routes explain the hardware instead of free-floating boxes.
    services = [((7.84, 2.03, -.40), (.06, .045, 7.20)),
                ((7.83, 1.16, -1.50), (.07, 1.77, .045)),
                ((7.80, .84, -1.50), (.13, .20, .20)),
                ((7.82, 2.60, 1.80), (.08, .46, .70)),
                ((7.82, 2.60, -4.20), (.08, .46, .70))]
    # Vented cover relief is shallow so the shop's protected paths do not change.
    for zz in (1.80, -4.20):
        for i in range(6):
            services.append(((7.765, 2.44+i*.059, zz), (.035, .025, .60)))
    services.extend([((6.87, 3.35, -2.10), (1.65, .035, .04)),
                     ((7.72, 2.71, -2.10), (.035, 1.29, .04))])
    # Exposed trunking links the four ceiling drops back to the checkout.
    for side in (-1,1):
        z=side*4.63
        services.append(((0.,3.443,z),(14.26,.049,.069)))
        for x in (-7.13,7.13):
            services.append(((x,3.426,z),(.214,.102,.184)))
        for j in range(-6,7,2):
            services.append(((j,3.460,z),(.042,.09,.102)))
    services.extend([((7.13,3.44,0),(.066,.056,9.26)),
                     ((6.483,3.44,-3.38),(1.32,.048,.058)),
                     ((5.841,2.666,-3.38),(.043,1.555,.040)),
                     ((5.841,1.914,-3.38),(.098,.065,.075))])
    add("Wall Service Conduit And Ventilation", boxes(services, .004),
        "ShelfMetal", (.35, .37, .32, 1))
    # Basket stack at the front-right edge, clear of the door and cross-aisle.
    basket_frames, basket_dark = [], []
    for i in range(5):
        xx, yy, zz = 3.10, .13+i*.072, -5.02
        basket_frames.extend([
            ((xx, yy, zz), (.54, .025, .39)),
            ((xx-.265, yy+.085, zz), (.025, .17, .39)),
            ((xx+.265, yy+.085, zz), (.025, .17, .39)),
            ((xx, yy+.085, zz-.185), (.51, .17, .025)),
            ((xx, yy+.085, zz+.185), (.51, .17, .025)),
        ])
        for j in range(5):
            basket_dark.append(((xx-.20+j*.10, yy+.09, zz-.201),
                                (.05, .070, .012)))
    add("Entrance Stacked Shopping Baskets", boxes(basket_frames, .006),
        "Counter", (.29, .35, .30, 1))
    add("Entrance Basket Openings And Handles", boxes(basket_dark+[
        ((3.10, .55, -4.84), (.43, .025, .025)),
        ((2.88, .47, -4.84), (.025, .16, .025)),
        ((3.32, .47, -4.84), (.025, .16, .025)),
    ], .003), "", (.12, .16, .13, 1), casts_shadows=False)
