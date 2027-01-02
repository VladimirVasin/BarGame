"""Measured living-room authoring for the enlarged Home; no bathroom edits."""
from __future__ import annotations

import math

import bar_parts as bp
import home_behind_flap
import home_furniture_geometry as furniture
import home_locked_door
import interior_kit as kit

ROOM_HEIGHT = 2.9
CEILING_UNDERSIDE = ROOM_HEIGHT - .04
SHELL = (-8.2, -4.0, 5.0, 4.0)
LOCKED = (-2.80, .82, 1.46, 3.88)
# Thicken only the west wall to the existing kitchen run; the room stays shut.
LOCKED_WALL_WEST = -3.28
LOCKED_COLLISION = (LOCKED_WALL_WEST, *LOCKED[1:])
UPPER_KITCHEN_DROP = .35
SLEEP = (-8.06, -1.45, -6.91, 1.10)
SOFA_DEPTH = 1.15
SOFA_DEPTH_SCALE = SOFA_DEPTH / 1.75
TABLE = (-2.65, -.45, -1.20, .75)
KITCHEN = (-7.85, 3.06, -3.28, SHELL[3] - .12)
COUNTER_Z = (KITCHEN[1] + KITCHEN[3]) * .5
TOP_Z = COUNTER_Z - .02
FRIDGE_Z = KITCHEN[3] - .38
FRIDGE_X = -4.6645
SEAT_TOP = (-1.925, .48, -1.0)
CHAIR_POSITION = (-1.925, .51, -1.015)
BOOKCASE = (-8.06,-3.76,-6.96,-3.11)
PAINTING_IMAGE_SIZE = (1.34, 1.34 * 941 / 1672, .006)
PAINTING_FRAME_SIZE = (1.40, .82, .045)
PAINTING_FRAME_CENTER = (-.97, 1.98, .745)
PAINTING_IMAGE_CENTER = (-.97, 1.98, .718)
PAINTING_TEXTURE = "Assets/Resources/Home/Textures/HomeWeaverPaintingAlbedo.png"
SHEETS = {
    "RoomWallpaper": (1.9, (.43, .405, .345, 1)),
    "RoomPlanks": (1.6, (.32, .235, .16, 1)),
    "RoomWood": (1.1, (.27, .185, .11, 1)),
    "RoomLaminate": (1.2, (.42, .44, .37, 1)),
    "RoomUpholstery": (.85, (.28, .335, .30, 1)),
}


def turned_sleep_position(position):
    """Original authored local +X footward becomes world +Z, back to the west."""
    x,y,z=position
    return (-7.485-(z+.375)*SOFA_DEPTH_SCALE,y,-.175+(x+5.475))


def turned_bookcase_position(position):
    x,y,z=position
    return (-7.51-(z-1.70),y,-3.435+(x+6.425))


def cuboid(center, size, cut=.008):
    return bp.to_source(bp.u_box(center, size, cut))


def combined(*pieces):
    return kit.merge_all(pieces)


def sink_countertop(size):
    x,y,z=size; hole_x=x*.5-.78988; half_x=.385; half_z=.235
    left=hole_x-half_x;right=hole_x+half_x
    return combined(cuboid(((-x*.5+left)*.5,0,0),(left+x*.5,y,z)),
                    cuboid(((right+x*.5)*.5,0,0),(x*.5-right,y,z)),
                    cuboid((hole_x,0,(-z*.5-half_z)*.5),(.77,y,z*.5-half_z)),
                    cuboid((hole_x,0,(z*.5+half_z)*.5),(.77,y,z*.5-half_z)))


def sink_bowl():
    rings=[]
    for width,depth,y,cut in ((.60,.32,-.09,.06),(.82,.52,.058,.054),
                              (.844,.544,.065,.045),(.85,.55,.078,.045),
                              (.844,.544,.089,.045),(.805,.505,.09,.040),
                              (.782,.482,.085,.040),(.764,.464,.065,.043),
                              (.64,.34,-.038,.054),(.57,.27,-.065,.060)):
        rings.append([(x,y,z) for x,z in kit.profile_chamfered(width,depth,cut)])
    vertices=[p for ring in rings for p in ring];faces=[]
    for j in range(len(rings)-1):
        for i in range(8):
            n=(i+1)%8;faces.append((j*8+i,j*8+n,(j+1)*8+n,(j+1)*8+i))
    faces += [tuple(reversed(range(8))),tuple(range(len(vertices)-8,len(vertices)))]
    geom=bp.to_source((vertices,faces))
    if bp.signed_volume(geom)<0:geom=(geom[0],[tuple(reversed(f)) for f in geom[1]])
    return geom


def pipe(points,radius=.014,segments=16):
    vertices=[];faces=[]
    for j,p in enumerate(points):
        a=points[max(0,j-1)];c=points[min(len(points)-1,j+1)]
        tangent=[c[k]-a[k] for k in range(3)];length=math.sqrt(sum(v*v for v in tangent))
        tangent=[v/length for v in tangent]
        ref=(1,0,0) if abs(tangent[0])<.9 else (0,0,1)
        u=(tangent[1]*ref[2]-tangent[2]*ref[1],tangent[2]*ref[0]-tangent[0]*ref[2],tangent[0]*ref[1]-tangent[1]*ref[0])
        length=math.sqrt(sum(v*v for v in u));u=[v/length for v in u]
        v=(tangent[1]*u[2]-tangent[2]*u[1],tangent[2]*u[0]-tangent[0]*u[2],tangent[0]*u[1]-tangent[1]*u[0])
        for i in range(segments):
            angle=math.tau*i/segments
            vertices.append(tuple(p[k]+radius*(u[k]*math.cos(angle)+v[k]*math.sin(angle)) for k in range(3)))
    for j in range(len(points)-1):
        for i in range(segments):
            n=(i+1)%segments;faces.append((j*segments+i,j*segments+n,(j+1)*segments+n,(j+1)*segments+i))
    faces += [tuple(reversed(range(segments))),tuple(range((len(points)-1)*segments,len(points)*segments))]
    geom=bp.to_source((vertices,faces))
    if bp.signed_volume(geom)<0:geom=(geom[0],[tuple(reversed(f)) for f in geom[1]])
    return geom


def table_base():
    parts = []
    for x in (-.59, .59):
        for z in (-.465, .465):
            leg = kit.turned_leg(.73, .045, .030, .038, segments=16)
            parts.append(kit.translated(leg, (x, z, -.365)))
    for z in (-.48, .48):
        parts.append(cuboid((0, .305, z), (1.27, .12, .06)))
    for x in (-.605, .605):
        parts.append(cuboid((x, .305, 0), (.06, .12, .90)))
    return kit.merge_all(parts)


def chair():
    parts = [cuboid((0, -.065, .015), (.54, .07, .47), .018)]
    for x in (-.23, .23):
        for z in (-.245, .25):
            parts.append(cuboid((x, -.295, z), (.08 if z < 0 else .07, .43,
                               .08 if z < 0 else .07), .009))
        parts.append(cuboid((x, .215, -.245), (.08, .59, .08), .012))
    # Two curved-looking transverse rails and three separate back slats.
    for y in (.07, .465):
        parts.append(cuboid((0, y, -.245), (.54, .09, .08), .014))
    for x in (-.13, 0, .13):
        parts.append(cuboid((x, .265, -.245), (.065, .33, .06), .012))
    for x in (-.23, .23):
        parts.append(cuboid((x, -.29, .01), (.04, .04, .44), .005))
    return kit.merge_all(parts)


def painting_frame():
    """Four plain worn wooden rails around the full, uncropped image."""
    width, height, depth = PAINTING_FRAME_SIZE
    image_width, image_height, _ = PAINTING_IMAGE_SIZE
    side = (width-image_width)*.5
    rail = (height-image_height)*.5
    pieces = [cuboid((sign*(width-side)*.5,0,0),(side,height,depth),.0015)
              for sign in (-1,1)]
    pieces += [cuboid((0,sign*(height-rail)*.5,0),(image_width,rail,depth),.0015)
               for sign in (-1,1)]
    return kit.merge_all(pieces)


def cabinet(size):
    x, y, z = size
    t = .045
    parts = [cuboid((s * (x-t)*.5, 0, 0), (t, y, z)) for s in (-1, 1)]
    parts += [cuboid((0, 0, (z-t)*.5), (x-2*t, y, t))]
    for h in (-.5, -.26, 0, .26, .5):
        parts.append(cuboid((0, h*(y-t), 0), (x-2*t, t, z)))
    # Low cupboard fronts leave the upper shelves open.
    for s in (-1, 1):
        parts.append(cuboid((s*x*.235, -y*.34, -z*.5-.004),
                            (x*.44, y*.26, .036), .007))
    # Keep the declared envelope rather than growing the door proud of it.
    return fit(kit.merge_all(parts), size)


def fit(geom, size):
    lo, hi = kit.bounds(geom)
    geom = kit.translated(geom, [-(a+b)*.5 for a,b in zip(lo,hi)])
    return kit.scaled(geom, [s/(b-a) for s,a,b in zip((size[0],size[2],size[1]),lo,hi)])


def configure_fixed(fixed):
    for name in tuple(fixed):
        if name.startswith("Home Camera Corner "):
            del fixed[name]
    for name, size, sheet in (
        ("Home Floor", (13.2,.16,8), "RoomPlanks"),
        ("Home Ceiling", (13.68,.16,8.48), "CeilingPlaster"),
        ("Home Back Wall", (13.2,ROOM_HEIGHT,.24), "RoomWallpaper"),
        ("Home Left Wall", (.24,ROOM_HEIGHT,8), "RoomWallpaper"),
        ("Home Entry Wall Left", (6.90,ROOM_HEIGHT,.24), "RoomWallpaper"),
        ("Home Scarred Table", (1.45,.10,1.20), "RoomLaminate"),
        ("Home Bed Frame", (2.55,.38,SOFA_DEPTH), "RoomUpholstery"),
        ("Home Bed Crooked Blanket", (1.1475,.12,.315*SOFA_DEPTH_SCALE), "RoomUpholstery"),
        ("Home Battered Cabinet", (.65,2.25,1.10), "RoomWood"),
        ("Home Alarm Clock Nightstand", (.68,.72,.46), "RoomWood"),
        ("Home Alarm Clock Nightstand Top", (.73,.05,.5), "RoomWood"),
    ):
        fixed[name] = (size, sheet)
    for name, (size, sheet) in tuple(fixed.items()):
        if name.startswith("Home Kitchen "):
            fixed[name] = (size, "RoomLaminate")
        elif name.startswith(("Home Entry Wall", "Home Entry Lintel", "Home Entry Door Transom")):
            fixed[name] = (size, "RoomWallpaper")


def wardrobe(b):
    # Local metres from the plinth centre. Both leaves rotate about their outer stile.
    def piece(label, sheet, solids, group="case", tint=None):
        geom = combined(*solids)
        lo, hi = kit.bounds(geom)
        size = tuple(hi[i]-lo[i] for i in (0, 2, 1))
        b.add("Home Wardrobe "+label, size, sheet, geometry=geom,
              group="wardrobe."+group, tint=tint)

    wood = [cuboid((0, 1.12, -.29), (1.32, 2.12, .028)),
            cuboid((0, .057, 0), (1.34, .114, .55)),
            cuboid((0, 2.175, 0), (1.44, .07, .64)),
            cuboid((0, 2.122, 0), (1.411, .046, .61)),
            cuboid((.16, 1.23, -.015), (.029, 1.73, .515))]
    for x in (-.676, .676):
        wood.append(cuboid((x, 1.112, -.014), (.046, 2.04, .58)))
    for y in (.13, .35, 1.89):
        wood.append(cuboid((0, y, -.012), (1.31, .035, .524)))
    for y in (.73, 1.11, 1.49):
        wood.append(cuboid((.412, y, -.012), (.48, .028, .51)))
    piece("Carcass", "RoomWood", wood)
    metal = [pipe([(-.66, 1.81, 0), (.16, 1.81, 0)], .014, 10)]
    for side, name in ((-1,"Left"), (1,"Right")):
        x = -side*.343
        panels = [cuboid((x, 1.112, 0), (.68, 1.967, .026))]
        for edge in (-1, 1):
            panels.append(cuboid((x+edge*.298, 1.112, .022), (.084, 1.967, .025)))
        for y in (.189, .868, 2.038):
            panels.append(cuboid((x, y, .022), (.52, .113, .025)))
        for y, h in ((.528, .524), (1.45, 1.018)):
            panels.append(cuboid((x, y, .014), (.464, h, .016), .007))
        piece(name+" Leaf", "RoomWood", panels, name)
        handle = -side*.60
        piece(name+" Pull", "PaintedMetal", [pipe([(handle, .99, .03), (handle, .99, .076),
              (handle, 1.16, .076), (handle, 1.16, .03)], .012, 10)], name)
    for i, x in enumerate((-.545, -.37, -.195, -.02)):
        metal.append(pipe([(x,1.75,0), (x,1.829,.022), (x,1.831,-.022), (x,1.798,-.03)], .006, 8))
        metal.append(pipe([(x,1.626,-.19), (x,1.755,0), (x,1.626,.19)], .012, 8))
        piece("Hanging "+str(i), "RoomUpholstery", [
            cuboid((x, 1.24, 0), (.105, .89, .347), .039),
            cuboid((x, 1.36, .158), (.12, .62, .10), .033),
            cuboid((x, 1.36, -.158), (.12, .62, .10), .033)],
            tint=((.21,.25,.19,1),(.26,.215,.17,1),(.15,.17,.16,1),(.29,.274,.21,1))[i])
    piece("Rail", "PaintedMetal", metal)
    piece("Linen", "RoomUpholstery", [cuboid((.41, y+.034+n*.064, .01),
        (.362-.012*n, .064, .39), .024) for y in (.37, .744, 1.505) for n in range(3)])
    piece("Shoes", "RoomWood", [cuboid((x, .205, .042), (.12, .115, .29), .034)
        for x in (-.45, -.30)] + [cuboid((x, .258, -.05), (.115, .155, .135), .027)
        for x in (-.45, -.30)], tint=(.135,.088,.066,1))


def add_bindings(b):
    wardrobe(b)
    size=(2.55,.56,.16*SOFA_DEPTH_SCALE)
    back=[]
    for bay in range(3):
        back.append(kit.translated(furniture.padded((size[0]/3-.004,size[1],size[2])),
                                   ((bay-1)*size[0]/3,0,0)))
    b.add("Home Sleeping Sofa Back",size,"RoomUpholstery",geometry=fit(kit.merge_all(back),size))
    for side in ("Left", "Right"):
        size=(.08,.60,SOFA_DEPTH)
        b.add("Home Sleeping Sofa Arm " + side,size,"RoomUpholstery",geometry=furniture.padded(size))
    b.add("Home Dining Table Base", (1.27,.73,1.02), "RoomWood", geometry=table_base())
    b.add("Dining Chair", (.54,1.02,.57), "RoomWood", geometry=chair())
    b.add("Home Weaver Painting Frame", PAINTING_FRAME_SIZE, "RoomWood",
          geometry=painting_frame(), tint=(.20,.15,.105,1))
    b.add("Home Weaver Painting Image", PAINTING_IMAGE_SIZE, "Plain",
          geometry=kit.box((0,0,0),(PAINTING_IMAGE_SIZE[0],PAINTING_IMAGE_SIZE[2],PAINTING_IMAGE_SIZE[1])),
          tint=(1,1,1,1), uv_mode="full_image_xy")
    # Closed revolved shade wall, with an open underside around the real bulb.
    profile=((.29,-.11),(.17,.09),(.065,.11),(.055,.09),(.15,.065),(.27,-.11))
    geometry=kit.lathe(profile,32)
    vertices,faces=geometry;faces=faces[:-2]
    for i in range(32):
        n=(i+1)%32
        faces.append(((len(profile)-1)*32+i,(len(profile)-1)*32+n,n,i))
    b.add("Home Main Lamp Shade",(.58,.22,.58),"PaintedMetal",geometry=(vertices,faces),tint=(.25,.30,.27,1))
    b.add("Home Main Lamp Wire",(.028,.15,.028),"PaintedMetal")


def add_decor(b, cloth, dish, cylinder, irregular_patch):
    def add(name, size, position, sheet="RoomWood", *, day=1, last=7,
            geometry=None, tint=None, group="shell", rotation=(0,0,0), collider=False):
        if group == "home.bed.surface-clutter":
            position=turned_sleep_position(position)
            # Scale across the assembled sofa, after each cloth's authored
            # turn, so late bedding never hangs beyond its narrower support.
            unity=bp.u_rotated(bp.to_source(geometry),rotation)
            geometry=bp.to_source(([(x,y,z*SOFA_DEPTH_SCALE) for x,y,z in unity[0]],unity[1]))
            low,high=kit.bounds(geometry)
            size=(high[0]-low[0],high[2]-low[2],high[1]-low[1])
            rotation=(0,-90,0)
        elif group == "home.furniture.bookcase":
            position=turned_bookcase_position(position)
            rotation=(rotation[0],rotation[1]-90,rotation[2])
        elif group == "home.furniture.table":
            position=(position[0]+.70,position[1],position[2]+.10)
        # Keep the upper storage and the shelf contents together at their
        # authored scale, with the pot below the lowered ceiling.
        if name.startswith(("Home Kitchen Upper ", "Home Kitchen Wall Shelf",
                            "Home Kitchen Shelf Bracket ", "Home Kitchen Unmarked Cup ",
                            "Home Kitchen Kettle ", "Home Kitchen Stored Pot", "Home Kitchen Pot Lid")):
            position=(position[0],position[1]-UPPER_KITCHEN_DROP,position[2])
        if name.startswith(("Home Kitchen Cabinet Door","Home Kitchen Drawer Front")):
            geometry=furniture.cabinet_front(size)
        if name.startswith(("Home Kitchen Drawer Pull","Home Kitchen Cabinet Pull")):
            geometry=furniture.pull(size)
        if name.startswith("Home Kitchen Upper") and name.endswith("Handle"):
            geometry=furniture.pull(size,vertical=True)
        return b.add(name,size,sheet,role="decor",position=position,rotation=rotation,
                     min_day=day,max_day=last,geometry=geometry,tint=tint,
                     group=group,collider=collider)

    # The front owns the whole dining-side face. The return starts behind it.
    # Chamfer the exposed ends only, leaving both meeting edges flush.
    def wall_run(name, x0, x1, z0, z1, front):
        x,z=(x1-x0)*.5,(z1-z0)*.5
        cut=.012
        profile=[(-x+cut,-z),(x-cut,-z),(x,-z+cut),(x,z),(-x,z),(-x,-z+cut)]
        if not front:
            profile=[(-u,-v) for u,v in profile]
        mesh=furniture.ring_shell([[(u,v,h) for u,v in profile]
                                   for h in (-ROOM_HEIGHT*.5,ROOM_HEIGHT*.5)])
        add("Home Locked Room "+name,(2*x,ROOM_HEIGHT,2*z),
            ((x0+x1)*.5,ROOM_HEIGHT*.5,(z0+z1)*.5),"RoomWallpaper",geometry=mesh,collider=True)

    joint=LOCKED[1]+.18
    wall_run("West Wall",LOCKED_WALL_WEST,-2.62,joint,LOCKED[3],False)
    wall_run("Front Left",LOCKED_WALL_WEST,.155,LOCKED[1],joint,True)
    add("Home Locked Room Front Right",(.255,ROOM_HEIGHT,.18),(1.3325,ROOM_HEIGHT*.5,.91),"RoomWallpaper",collider=True)
    add("Home Locked Room Lintel",(1.05,ROOM_HEIGHT-2.20,.18),(.68,(ROOM_HEIGHT+2.20)*.5,.91),"RoomWallpaper",collider=True)
    add("Home Locked Room Door",(1.05,2.20,.08),(.68,1.10,.855),
        geometry=home_locked_door.cut_leaf((1.05,2.20,.08),(.68,1.10,.855)),collider=True)
    # Thin routed trim and skirt carry the room's scale without creating clutter.
    for name, center, size in (
        ("Home West Skirting",(-8.055,.095,0),(.05,.19,7.72)),
        ("Home North Skirting West",(-7.94,.095,3.855),(.18,.19,.05)),
        ("Home South Skirting West",(-4.73,.095,-3.855),(6.58,.19,.05)),
        ("Home South Skirting East",(3.10,.095,-3.855),(3.60,.19,.05)),
        ("Home Locked Room Skirting",((LOCKED_WALL_WEST+.285)*.5,.095,.795),(.285-LOCKED_WALL_WEST,.19,.05)),
    ):
        add(name,size,center,collider=True)
    for side,x in (("Left",.105),("Right",1.255)):
        add("Home Locked Room Door Architrave "+side,(.08,2.29,.055),(x,1.145,.785),collider=True)
    add("Home Locked Room Door Architrave Head",(1.23,.08,.055),(.68,2.25,.785))
    add("Home Locked Room Door Recessed Panel",(.85,1.86,.018),(.68,1.10,.801),
        geometry=home_locked_door.cut_leaf((.85,1.86,.018),(.68,1.10,.801)),tint=(.215,.145,.085,1),collider=True)
    home_locked_door.reinforce(add)
    home_behind_flap.build(b)

    # Kitchen hardware follows its cabinets and never overlaps the refrigerator gap.
    for i,x in enumerate((-6.23,-5.68,-7.48,-6.88)):
        add(f"Home Kitchen Cabinet Door {i}",(.51,.72,.055),(x,.48,3.025),"RoomLaminate",group="home.furniture.kitchen.left")
        add(f"Home Kitchen Cabinet Pull {i}",(.14,.025,.045),(x,.70,2.975),"PaintedMetal",group="home.furniture.kitchen.left",tint=(.36,.35,.30,1))
        add(f"Home Kitchen Drawer Front {i}",(.51,.13,.055),(x,.875,3.022),"RoomLaminate",group="home.furniture.kitchen.left")
        add(f"Home Kitchen Drawer Pull {i}",(.15,.022,.035),(x,.875,2.975),"PaintedMetal",group="home.furniture.kitchen.left")
    # The refrigerator backs onto plaster. End both tiled runs at its recess.
    for side, x, width in (("Left",-6.54475,2.6105), ("Right",-3.68475,.8095)):
        add("Home Kitchen Splashback " + side,(width,.5275,.028),(x,1.29375,3.866),
            "RoomLaminate",tint=(.48,.49,.42,1))
    for i,x in enumerate((-6.36,-6.08,-5.8,-5.52,-3.82,-3.55,-6.64,-6.92,-7.2,-7.48,-7.76)):
        add(f"Home Kitchen Splashback Joint {i}",(.009,.52,.003),(x,1.29375,3.8505),
            "Plain",tint=(.28,.29,.25,1))
    # Two ordinary upper cupboards, with frame joinery and separate shallow doors.
    for i,x in enumerate((-6.29,-5.66)):
        for suffix,c,size in (
            ("Left",(x-.29,2.68,3.65),(.045,.56,.46)),
            ("Right",(x+.29,2.68,3.65),(.045,.56,.46)),
            ("Top",(x,2.9375,3.65),(.58,.045,.46)),
            ("Bottom",(x,2.4225,3.65),(.58,.045,.46)),
            ("Back",(x,2.68,3.8675),(.58,.515,.025)),
            ("Door",(x,2.68,3.4075),(.575,.515,.035)),
        ):
            add(f"Home Kitchen Upper {i} {suffix}",size,c,"RoomLaminate")
        add(f"Home Kitchen Upper {i} Handle",(.025,.15,.04),(x+.19,2.56,3.365),"PaintedMetal")
        add(f"Home Kitchen Upper {i} Recess",(.45,.38,.010),(x,2.68,3.386),"RoomLaminate",tint=(.365,.39,.32,1))
    # Real sink drain and a finite curved faucet; no water or new interaction.
    drain_size=(.075,.006,.075)
    sink_x = -6.02938
    add("Home Kitchen Sink Drain",drain_size,(sink_x,.948,TOP_Z),"PaintedMetal",geometry=cylinder(drain_size),group="home.furniture.kitchen.left")
    for i in range(4):
        add(f"Home Kitchen Sink Drain Slot {i}",(.003,.001,.050),(-6.04738+i*.012,.9515,TOP_Z),"Plain",group="home.furniture.kitchen.left",tint=(.05,.055,.05,1))
    faucet=pipe(((0,-.155,.14),(0,.07,.14),(0,.135,.10),(0,.15,.035),(0,.145,-.06),(0,.105,-.12)),.014)
    faucet=fit(faucet,(.028,.333,.288))
    add("Home Kitchen Curved Faucet",(.028,.333,.288),(-6.02938,1.2705,3.61),"PaintedMetal",geometry=faucet,group="home.furniture.kitchen.left",tint=(.50,.52,.48,1))
    add("Home Kitchen Faucet Base",(.085,.045,.075),(-6.02938,1.1225,3.75),"PaintedMetal",group="home.furniture.kitchen.left")
    add("Home Kitchen Faucet Lever",(.11,.025,.032),(-5.971,1.20,3.75),"PaintedMetal",group="home.furniture.kitchen.left")
    # The stove is an integrated right cabinet; the underlying front is recessed.
    add("Home Stove Enamel Top",(.72,.035,.69),(-3.685,1.048,3.44),"Enamel",group="home.furniture.kitchen.right",tint=(.57,.565,.49,1))
    add("Home Stove Oven Frame",(.68,.53,.035),(-3.685,.46,3.025),"PaintedMetal",group="home.furniture.kitchen.right")
    add("Home Stove Oven Glass",(.53,.33,.018),(-3.685,.445,2.998),"Plain",group="home.furniture.kitchen.right",tint=(.075,.08,.07,1))
    add("Home Stove Oven Handle",(.53,.035,.055),(-3.685,.705,2.968),"PaintedMetal",group="home.furniture.kitchen.right")
    for i,(x,z) in enumerate(((-3.87,3.27),(-3.50,3.27),(-3.87,3.62),(-3.50,3.62))):
        size=(.22,.025,.22)
        add(f"Home Stove Burner {i}",size,(x,1.077,z),"PaintedMetal",geometry=cylinder(size,((1,-.5),(1,.5),(.72,.5),(.72,-.5))),group="home.furniture.kitchen.right",tint=(.12,.13,.115,1))
        for angle in (0,90):
            add(f"Home Stove Trivet {i} {angle}",(.27,.018,.028),(x,1.10,z),"PaintedMetal",group="home.furniture.kitchen.right",rotation=(0,angle,0),tint=(.12,.13,.115,1))
    for i in range(4):
        size=(.045,.045,.035)
        add(f"Home Stove Control {i}",size,(-3.91+i*.15,.855,2.989),"Plain",tint=(.10,.11,.095,1),group="home.furniture.kitchen.right")
    add("Home Stove Hood Canopy",(.78,.14,.65),(-3.685,2.02,3.42),"PaintedMetal",tint=(.39,.41,.36,1))
    add("Home Stove Hood Flue",(.28,CEILING_UNDERSIDE-2.09,.28),(-3.685,(CEILING_UNDERSIDE+2.09)*.5,3.48),"PaintedMetal",tint=(.39,.41,.36,1))
    add("Home Stove Hood Filter",(.61,.014,.44),(-3.685,1.943,3.41),"PaintedMetal",tint=(.18,.21,.18,1))
    for i in range(9):
        add(f"Home Stove Hood Vent {i}",(.022,.003,.35),(-3.925+i*.060,1.934,3.41),"Plain",tint=(.075,.085,.07,1))
    shelf = (1.35, .065, .32)
    shelf_at = (-5.93, 1.94, 3.72)
    add("Home Kitchen Wall Shelf", shelf, shelf_at, "RoomWood")
    for x in (-6.40,-5.47):
        add("Home Kitchen Shelf Bracket "+str(x),(.035,.2425,.23),(x,1.78625,3.737),"PaintedMetal")
    for i in range(3):
        size=(.115,.17,.115)
        add(f"Home Kitchen Unmarked Cup {i}",size,(-6.30+i*.19,2.0575,3.70),"Enamel",geometry=cylinder(size,((1,-.5),(1,.5),(.82,.5),(.82,-.38))),tint=(.47,.49,.42,1))
    kettle_size=(.24,.25,.24)
    add("Home Kitchen Kettle Body",kettle_size,(-5.47,2.0975,3.70),"Enamel",geometry=cylinder(kettle_size,((.68,-.5),(.9,-.43),(1,-.17),(.96,.22),(.65,.43),(.52,.5))),tint=(.41,.45,.40,1))
    add("Home Kitchen Kettle Lid",(.135,.025,.135),(-5.47,2.235,3.70),"PaintedMetal",geometry=cylinder((.135,.025,.135)))
    handle=pipe(((-.085,-.08,0),(-.10,.07,0),(-.065,.13,0),(.065,.13,0),(.10,.07,0),(.085,-.08,0)),.012)
    handle=fit(handle,(.224,.234,.024))
    add("Home Kitchen Kettle Handle",(.224,.234,.024),(-5.47,2.24,3.70),"PaintedMetal",geometry=handle,tint=(.14,.16,.135,1))
    add("Home Kitchen Kettle Spout",(.11,.065,.065),(-5.62,2.105,3.70),"PaintedMetal")
    pot_size=(.30,.21,.30)
    add("Home Kitchen Stored Pot",pot_size,(-6.20,3.065,3.64),"Enamel",geometry=cylinder(pot_size,((.84,-.5),(1,-.4),(1,.5),(.89,.5),(.89,-.32))),tint=(.38,.42,.37,1))
    add("Home Kitchen Pot Lid",(.305,.028,.305),(-6.20,3.185,3.64),"PaintedMetal",geometry=cylinder((.305,.028,.305)))
    pan_size=(.27,.055,.27)
    # A hanging pan's bowl faces the room, separate from its metal handle.
    pan_geom=kit.rotated_z(cylinder(pan_size),0)
    unity=bp.to_source(pan_geom)
    pan_geom=bp.to_source(bp.u_rotated(unity,(90,0,0)))
    add("Home Kitchen Hanging Pan",(.27,.27,.055),(-5.385,1.194,3.8245),"PaintedMetal",geometry=fit(pan_geom,(.27,.27,.055)),tint=(.20,.22,.19,1))
    add("Home Kitchen Pan Handle",(.045,.20,.025),(-5.385,1.424,3.8395),"PaintedMetal")
    # Narrow draining rack stays wholly left of the sink rim.
    for x in (-6.64,-6.48):
        add("Home Kitchen Rack Rail "+str(x),(.012,.045,.40),(x,1.054,3.46),"PaintedMetal",group="home.furniture.kitchen.left")
    for i in range(6):
        x=-6.63+i*.03
        add(f"Home Kitchen Rack Wire {i}",(.008,.09,.35),(x,1.08,3.46),"PaintedMetal",group="home.furniture.kitchen.left")

    # Slim LED channel between the shelf brackets. Keep the lens proud of
    # the lower face so the metal housing cannot swallow the lit surface.
    underside = shelf_at[1] - UPPER_KITCHEN_DROP - shelf[1] * .5
    led_z = shelf_at[2] - shelf[2] * .5 + .055
    housing = (.64, .024, .084)
    lens = (.604, .014, .060)
    add("Home Kitchen Task Fixture", housing, (sink_x, underside - housing[1] * .5, led_z),
        "PaintedMetal", geometry=kit.joint_box((0,0,0), (housing[0],housing[2],housing[1]), .003))
    add("Home Kitchen Task Diffuser", lens, (sink_x, underside - housing[1] - lens[1] * .5, led_z),
        "Enamel", geometry=kit.joint_box((0,0,0), (lens[0],lens[2],lens[1]), .002),
        tint=(.78,.75,.63,1))

    # Clock and radio keep their roles; ordinary possessions acquire no new lore.
    add("Home Old Radio",(.56,.30,.36),(-6.425,2.40,1.70),"RoomWood",group="home.furniture.bookcase")
    add("Home Radio Dial",(.32,.12,.018),(-6.425,2.41,1.51),"Plain",group="home.furniture.bookcase",tint=(.29,.20,.10,1))
    for i in range(7):
        add(f"Home Radio Speaker Slot {i}",(.014,.105,.004),(-6.65+i*.025,2.41,1.509),"Plain",group="home.furniture.bookcase",tint=(.08,.09,.075,1))

    def rag(name,pos,day,size,group="shell",tint=(.38,.39,.32,1),rotation=0,last=7):
        if day==1:
            geometry=furniture.hemmed_blanket(size,cloth)
        elif "Bathroom" in name:
            geometry=cloth(size)
        else:
            style="paper" if "Paper" in name else "shirt" if day==3 else "linen"
            geometry=furniture.household_cloth(size,day,style)
        return add(name,size,pos,"BedLinen",day=day,last=last,geometry=geometry,group=group,tint=tint,rotation=(0,rotation,0))
    def bottle(name,x,z,slot,day):
        width,height=((.104,.32),(.096,.285),(.108,.35),(.102,.305))[slot%4]
        size=(width,height,width)
        pos=(x,.83+height/2,z)
        return add(name,size,pos,"Plain",day=day,last=min(7,day+2),geometry=cylinder(size,((.68,-.5),(.90,-.49),(1,-.44),(.985,-.28),(.985,.10),(.94,.19),(.70,.26),(.35,.31),(.30,.34),(.30,.44),(.40,.45),(.40,.49),(.33,.50),(.23,.50),(.23,.44))),tint=(.16,.22,.135,1),group="home.furniture.table",rotation=(0,(slot*43)%120,0))
    def stain(name,pos,day,size,group="shell",overlay=False):
        p=add(name,size,pos,"Plain",day=day,geometry=irregular_patch(size,sum(map(ord,name))%41),tint=(.16,.13,.095,1),group=group)
        if overlay:p["surface_overlay"]=True
        return p
    # The table group below is translated by (+.70,+.10). Leave the near
    # edge free for his forearm and put the dish within his right-hand reach.
    ash_x, ash_z = -1.665-.70, -.31-.10
    add("Home Table Ashtray",(.26,.045,.26),(ash_x,.856,ash_z),"Enamel",geometry=dish((.26,.045,.26),True),group="home.furniture.table")
    for i in range(2):
        add(f"Home Day1 Stacked Plate {i}",(.25,.025,.25),(-2.30,.843+i*.026,.34),"Enamel",geometry=furniture.household_plate((.25,.025,.25)),last=2,group="home.furniture.table")
    rag("Home Day1 Folded Towel",(-5.435,1.0525,3.64),1,(.29,.045,.28),"home.furniture.kitchen.left",last=2)
    # Stagger the clusters behind his hands, clear of the breakfast plates.
    bottle_positions=(
        (-2.73,-.16), (-2.89,-.18), (-2.20,.03), (-2.57,-.16), (-2.30,-.08),
        (-2.91,-.04), (-3.20,.01), (-2.14,-.14), (-2.81,-.02), (-2.03,.29),
        (-3.18,-.22), (-2.01,-.06), (-2.42,-.17), (-2.59,.03), (-2.88,.48),
        (-3.06,-.31), (-1.99,.55), (-2.76,.44), (-2.05,.22), (-2.58,.48),
        (-2.69,.17))
    plate_count=0
    for day in range(2,8):
        for i in range(day-1):
            slot=(day-2)*(day-1)//2+i
            x,z=bottle_positions[slot]
            bottle(f"Day{day} Table Bottle {i}",x,z,slot,day)
        for i in range(max(1,day-2)):
            size=(.25,.035,.25)
            # Two stable stacks on the landing to the right of the rim.
            # Leave the towel's rear dock free through day two.
            pile=plate_count%2
            center=(-5.435,1.0475+(plate_count//2)*.011,3.20+pile*.44)
            add(f"Day{day} Kitchen Plate {i}",size,center,"Enamel",day=day,
                geometry=furniture.household_plate(size,segments=20),group="home.furniture.kitchen.left")
            plate_count+=1
        for i in range(day+1):
            angle=day*1.3+i*2.399
            add(f"Day{day} Ashtray End {i}",(.013,.013,.064),(ash_x+math.cos(angle)*.07,.887+min(day-2,2)*.006,ash_z+math.sin(angle)*.07),"Plain",day=day,last=min(7,day+2),geometry=cylinder((.013,.013,.064)),rotation=(0,math.degrees(angle),0),group="home.furniture.table",tint=(.42,.35,.24,1))
        if day>=3:
            rag(f"Day{day} Sofa Foot Linen",(-4.57,.602 if day<5 or day==7 else .702,.12),day,(.40,.075,.46),"home.bed.surface-clutter",rotation=day*13,last=day)
        if day>=4:
            stain(f"Day{day} Table Spill",(-2.41,.836+(day-4)*.002,.25),day,(.35,.004,.31),"home.furniture.table")
            stain(f"Day{day} Kitchen Spill",(-5.44,1.033+(day-4)*.001,3.42),day,(.30,.004,.25),"home.furniture.kitchen.left")
        if day>=5:
            # These bathroom calendar parts keep their original placement, mesh and tint.
            rag(f"Day{day} Bathroom Towel",(2.94+(day-5)*.025,.05+(day-5)*.065,3.44+(day-5)*.035),day,(.39,.08,.46),tint=(.28,.29,.23,1))
            size=(.46+(day-5)*.09,.004,.51)
            add(f"Day{day} Bathroom Floor Soil",size,(3.17,.029+(day-5)*.001,2.03),"Plain",day=day,geometry=irregular_patch(size,sum(map(ord,f"Day{day} Bathroom Floor Soil"))%41),tint=(.14,.17,.13,1))
    rag("Day5 Sofa Abandoned Duvet",(-5.30,.655,-.38),5,(1.82,.18,1.32),"home.bed.surface-clutter",last=6,rotation=-5)
    rag("Day7 Sofa Crumpled Duvet",(-4.676,.716,-.842),7,(.54,.31,.685),"home.bed.surface-clutter")
    rag("Day6 Sofa Dirty Sheet",(-5.04,.76,-.54),6,(1.02,.17,.82),"home.bed.surface-clutter",rotation=17,last=6)
    for i,(day,pos,size) in enumerate(((4,(-.42,.003,-1.35),(.76,.004,.62)),(5,(1.12,.004,-.28),(1.18,.004,.58)),(6,(.18,.005,-2.75),(1.18,.004,.43)),(6,(2.38,.005,-1.90),(.54,.004,.90)),(7,(.31,.006,-1.28),(1.43,.004,1.12)),(7,(1.67,.006,-.86),(.82,.004,1.37)))):
        stain(f"Day{day} Floor Tracked Grime {i}",pos,day,size,overlay=True)
    for i,(x,z) in enumerate(((.63,-1.49),(1.53,-.16),(.41,-2.47),(2.24,-2.59),(-.36,-.57),(1.42,-1.92),(2.35,-.65),(.95,-3.22))):
        p=rag(f"Day{5+i//3} Floor Flattened Paper {i}",(x,.015,z),5+i//3,(.24,.018,.19),tint=(.45,.39,.26,1),rotation=i*47)
        p["surface_overlay"]=True


def preview_poses():
    poses={"Home Floor":(-1.6,-.08,0),"Home Back Wall":(-1.6,ROOM_HEIGHT*.5,4),
            "Home Ceiling":(-1.6,ROOM_HEIGHT+.04,0),"Home Entry Wall Left":(-4.75,ROOM_HEIGHT*.5,-4),
            "Home Left Wall":(-8.2,ROOM_HEIGHT*.5,0),"Home Bed Frame":(-5.475,.22,-.375),
            "Home Bed Mattress":(-5.475,.47,-.375),"Home Pillow":(-6.299,.6035,-.375),
            "Home Bed Crooked Blanket":(-5.025,.60,.17),
            "Home Sleeping Sofa Back":(-5.475,.80,.380),
            "Home Sleeping Sofa Arm Left":(-6.71,.60,-.375),
            "Home Sleeping Sofa Arm Right":(-4.24,.60,-.375),
            "Home Scarred Table":(-1.925,.78,.15),"Home Dining Table Base":(-1.925,.365,.15),
            "Dining Chair":CHAIR_POSITION,
            "Home Weaver Painting Frame":PAINTING_FRAME_CENTER,
            "Home Weaver Painting Image":PAINTING_IMAGE_CENTER,
            "Home Battered Cabinet":(-6.425,1.125,1.70),
            "Home Cabinet Shelf 1":(-6.475,.46,1.227),"Home Cabinet Shelf 2":(-6.475,1.08,1.227),
            "Home Alarm Clock Nightstand":(-7.485,.36,-1.84),
            "Home Alarm Clock Nightstand Top":(-7.485,.745,-1.84),
            "Alarm Clock Body":(-7.485,.853,-1.84),"Alarm Clock Face":(-7.4094,.853,-1.84),
            "Alarm Clock Snooze":(-7.494,.9448,-1.84),
            "Home Kitchen Counter Left":(-6.54475,.48,COUNTER_Z),"Home Kitchen Top Left":(-6.54475,.98,TOP_Z),
            "Home Kitchen Counter Right":(-3.68475,.48,COUNTER_Z),"Home Kitchen Top Right":(-3.68475,.98,TOP_Z),
            "Home Refrigerator Cabinet Left":(-5.1395,1.12,FRIDGE_Z),"Home Refrigerator Cabinet Right":(-4.1895,1.12,FRIDGE_Z),
            "Home Refrigerator Cabinet Top":(-4.6645,2.125,FRIDGE_Z),"Home Refrigerator Cabinet Bottom":(-4.6645,.115,FRIDGE_Z),
            "Home Refrigerator Cabinet Back":(-4.6645,1.12,FRIDGE_Z+.3025),"Home Refrigerator Door Enamel":(-4.6645,1.12,FRIDGE_Z-.43)}
    for name in sleep_binding_names():
        poses[name]=turned_sleep_position(poses[name])
    # Keep the folded strip clear of the unchanged sleeper's shoulder/hand
    # corridor; it is folded against the back, rather than underneath him.
    poses["Home Bed Crooked Blanket"]=(-7.925,.60,.275)
    for name in bookcase_binding_names():
        poses[name]=turned_bookcase_position(poses[name])
    return poses


def sleep_binding_names():
    return ("Home Bed Frame","Home Bed Mattress","Home Pillow","Home Bed Crooked Blanket",
            "Home Sleeping Sofa Back","Home Sleeping Sofa Arm Left","Home Sleeping Sofa Arm Right")


def preview_rotations():
    rotations={name:(0,-90,0) for name in (*sleep_binding_names(),*bookcase_binding_names(),
            "Home Alarm Clock Nightstand","Home Alarm Clock Nightstand Top",
            "Alarm Clock Body","Alarm Clock Face","Alarm Clock Snooze")}
    rotations["Home Bed Crooked Blanket"]=(0,-90,-2)
    return rotations


def bookcase_binding_names():
    return ("Home Battered Cabinet","Home Cabinet Shelf 1","Home Cabinet Shelf 2")
