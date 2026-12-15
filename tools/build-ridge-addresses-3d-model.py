#!/usr/bin/env python3
"""Fixed-metre fittings for the Ridge. +Z faces the street, +Y is up.

Each named group is a kit of material meshes, never a combined texture or
a set of invisible alternatives in a placed prefab. Run via run-blender.py.
"""
import argparse
import importlib.util
import json
import math
from pathlib import Path
import sys

sys.dont_write_bytecode = True
import bpy

ROOT = Path(__file__).resolve().parents[1]
spec = importlib.util.spec_from_file_location("ridge_kit", ROOT / "tools/build-city-ridge-edges-3d-model.py")
edges = importlib.util.module_from_spec(spec)
spec.loader.exec_module(edges)
port = edges.port
NAME = "RidgeAddresses"
OUT = ROOT / "Assets/Resources/City/Hillside"
MANIFEST = NAME + "3D.json"


class Part(port.Geometry):
    """One placement pivot. The port exporter splits faces by finish."""
    def box(self, finish, center, size, bevel=.006):
        self.role = finish
        port.chamfer(self, center, size, port.EDGE, bevel)

    def bar(self, finish, a, b, radius, sides=6):
        self.role = finish
        self.rod(a, b, radius, port.METAL, sides)


def balconies(part):
    # The lower rail remains exposed on the left of each west balcony.
    # Peg the insert into the steel cap and the lip of the actual slab.
    for name, finish, pieces in (("PineScreen", "Timber", 7), ("EnamelScreen", "Steel", 3),
                                 ("RibbedScreen", "SteelLight", 2)):
        g = part(name)
        for i in range(pieces):
            width = 1.51/pieces
            g.box(finish, (.2+(i+.5)*width-.75, .49, .016), (width-.012, .84, .044))
        for x in (-.53, .95):
            g.box("SteelDark", (x, .435, .044), (.048, 1.04, .035))
            for y in (-.04, .954):
                g.box("SteelDark", (x, y, .012), (.13, .062, .11))
        if pieces == 2:
            for i in range(6):
                g.box(finish, (-.404+i*.24, .492, .04), (.034, .81, .017), .004)
    # Galvanised trough fixed to a rail with two hooks. Square roots and
    # blades grow from the trough, keeping both balcony doors free.
    g = part("WindowBox")
    g.box("Steel", (0, .787, .143), (.97, .205, .228), .016)
    g.box("Steel", (0, .89, .143), (1.02, .028, .27))
    for x in (-.345, .345):
        g.box("SteelDark", (x, .837, .016), (.049, .325, .045))
        g.box("SteelDark", (x, 1.008, -.043), (.049, .026, .158), .004)
        g.box("SteelDark", (x, .669, .14), (.05, .041, .289))
    g.role = "Foliage"
    for i in range(8):
        x = (i-3.5)*.11
        for sign in (-1, 1):
            edges.kit.leaf(g, (x, .897, .14), (x+sign*.085, 1.014+.041*((i+sign)%4), .14+sign*.154), .061)

    # Shallow roll-up reed blind with a real hollow under it. It is hung
    # from the *underside* of an existing east gallery roof.
    g = part("ReedBlind")
    for y in (-.07, -.867):
        g.bar("Timber", (-.66, y, 0), (.66, y, 0), .041, 8)
    for i in range(7):
        g.box("Timber", (0, -.137-i*.108, 0), (1.24, .091, .032), .005)
    for x in (-.44, .44):
        g.box("SteelDark", (x, -.045, 0), (.068, .10, .063))
        g.bar("SteelDark", (x, -.07, .025), (x, -.867, .025), .012)


def roof_and_entries(part):
    # Two silhouettes: bank of unequal flues and a shared louvre hood.
    g = part("VentStacks")
    g.box("Roof", (0, .062, 0), (1.53, .132, .62), .028)
    for x, height in ((-.45, .57), (0, .87), (.45, .70)):
        g.bar("Steel", (x, .08, 0), (x, height, 0), .145, 10)
        for y in (.19, height-.069):
            g.bar("Steel", (x, y-.018, 0), (x, y+.018, 0), .167, 10)
        for dz in (-.105, .105):
            g.bar("Steel", (x, height, dz), (x, height+.096, dz), .024)
        g.bar("Steel", (x, height+.09, 0), (x, height+.137, 0), .195, 10)
    g = part("LouvreHood")
    g.box("Roof", (0, .33, 0), (1.45, .68, .55), .022)
    g.box("Steel", (0, .707, 0), (1.65, .094, .72), .017)
    for i in range(4):
        g.box("Steel", (0, .16+.135*i, .29), (1.39, .082, .098))

    # West stair piers stand 1.06 m forward of the entrance. Narrow
    # return plates sit on their outer edges below the landing.
    g = part("Banding")
    for side in (-1, 1):
        for i in range(3):
            g.box("SteelRust", (side*.98, .164+i*.34, 1.084), (.215, .106, .044))
            g.box("SteelRust", (side*1.096, .164+i*.34, .55), (.026, .106, 1.066))
        g.box("SteelRust", (side*.98, 2.535, 1.07), (.225, .116, .063))
    # Two shallow fuse boxes with conduit on the masonry beside the
    # recessed doorway. +Z=0 is the brick face, never the door leaf.
    for name, finish, count in (("TwinFuses", "Steel", 2), ("ServiceBox", "SteelRust", 1)):
        g = part(name)
        for i in range(count):
            y = 1.16 + i*.357
            g.box(finish, (0, y, .041), (.37, .312, .096), .012)
            g.box("SteelDark", (.124, y, .099), (.04, .083, .024))
            for j in range(3):
                g.box("SteelDark", (-.055, y+.027+j*.028, .094), (.148, .014, .024), .003)
        g.bar(finish, (-.104, .49, .048), (-.104, 1, .048), .018)
        g.box(finish, (-.104, .666, .036), (.083, .044, .095))

    for name, finish in (("PlinthVent", "Steel"), ("PatchedVent", "SteelRust")):
        g = part(name)
        g.box("SteelDark", (0, .39, .014), (.98, .366, .052))
        g.box(finish, (0, .575, .038), (1.06, .059, .125))
        for i in range(5):
            g.box(finish, (0, .237+i*.066, .055), (.938, .035, .052))
        for x in (-.478, .478):
            g.box(finish, (x, .374, .043), (.039, .338, .054))
        if name == "PatchedVent":
            for i in range(3):
                g.box("RepairMortar", (-.46+i*.29, .137+.016*i, .013), (.282, .087, .043))

    # Worn tile edges and iron shoe grille, flush with a paved entrance.
    g = part("DoorGrate")
    g.box("DampMortar", (0, -.008, 0), (1.10, .026, .467), .005)
    for i in range(8):
        g.box("SteelDark", (0, .005, (i-3.5)*.053), (1.008, .014, .029), .003)
    for x in (-.515, .515):
        g.box("SteelDark", (x, .005, 0), (.028, .014, .42), .003)


def structure(part):
    # Origin at the outer slab face, vertically at the deck datum.
    # The mouth is below the guard and its bearing crosses to the beam.
    for name, depth in (("CastSpout", .58), ("BracedSpout", .44)):
        g = part(name)
        g.box("SteelDark", (0, -.295, .025), (.426, .226, .063))
        for dx in (-.149, .149):
            g.bar("SteelDark", (dx, -.295, .045), (dx, -.295, .079), .031)
        g.bar("SteelRust", (0, -.32, .03), (0, -.403, .33), .087, 10)
        g.bar("SteelRust", (0, -.403, .33), (0, -.69, .33), .087, 10)
        g.bar("SteelRust", (0, -.661, .33), (0, -.701, .33), .103, 10)
        g.bar("SteelDark", (0, -.699, .33), (0, -.705, .33), .081, 10)
        g.box("SteelDark", (0, -.175-depth, -.486), (.226, .182, 1.058))
        for dx in (-.067, .067):
            g.bar("SteelDark", (dx, -.19-depth, -.057), (dx, -.98-depth, -.98), .053)
        if name == "CastSpout":
            g.box("RepairMortar", (.35, -.483, .006), (1.342, .183, .028))
        else:
            g.box("SteelRust", (0, -.63-depth, -.895), (.34, .546, .09))
            for x in (-.116, .116):
                for y in (-.51, -.81):
                    g.bar("SteelRust", (x, y-depth, -.87), (x, y-depth, -.814), .026)

    # A sliver of rock detached from the cut and a band of finer scree.
    g = part("RockShelf")
    g.role = "Rock"
    edges.slab(g, -.6, -.13, .91, .43, -.57, .55, -.10, 25)
    edges.slab(g, .42, -.11, .66, .46, -.48, .328, .15, 26)
    for i in range(8):
        edges.slab(g, -.82+i*.29, .281+(i%2)*.07, .17, .14, -.22, .089+(i%3)*.056, i*.78, 70+i)
    g.role = "Foliage"
    for i in range(14):
        x = .961 + .075*(i%5)
        edges.kit.leaf(g, (x, -.072, .17), (x+math.sin(i)*.26, .22+.105*(i%4), .17+math.cos(i)*.24), .056)

    g = part("TreeRoots")
    for i in range(5):
        a = i*math.tau/5
        start = (.10*math.cos(a), .297, .10*math.sin(a))
        bend = (.26*math.cos(a), .04, .26*math.sin(a))
        stop = (.45*math.cos(a+.17), -.16, .45*math.sin(a+.17))
        g.bar("Bark", start, bend, .078)
        g.bar("Bark", bend, stop, .057)
    g.role = "Foliage"
    for i in range(12):
        a = i*math.tau/12
        edges.kit.leaf(g, (.314*math.cos(a), -.055, .314*math.sin(a)),
                       (.47*math.cos(a+.28), .115+.052*(i%4), .47*math.sin(a+.28)), .041)


def homes_and_workshops(part):
    # Timber, old steel and an inset wicket already distinguish the doors.
    # The replacements tell three different maintenance stories.
    g = part("GarageRepairs")
    for side in (-1, 1):
        g.bar("SteelDark", (-5.25+side*.15, .53, -.074), (-5.25+side*1.35, 1.87, -.074), .033)
        for y in (.61, 1.82):
            x = -5.25+side*(.22 if y < 1 else 1.30)
            g.box("SteelDark", (x, y, -.075), (.136, .136, .07))
    g.box("SteelRust", (-2.51, .513, -.088), (1.073, .483, .043))
    for x in (-2.984, -2.061):
        for y in (.327, .693):
            g.bar("SteelDark", (x, y, -.071), (x, y, -.051), .019)
    g.box("SteelDark", (.931, 1.78, -.091), (.58, .332, .046))
    for i in range(4):
        g.box("Steel", (.931, 1.661+i*.078, -.048), (.54, .049, .069))

    # A timber patch and two re-fitted louvres below the eave. The first
    # two bays follow the local .0824 return of the earth cellar wall.
    g = part("CellarVents")
    for x in (-7.17, -.15, 7):
        g.box("SteelDark", (x, 2.005, .048), (.568, .154, .032))
        for j in range(2):
            g.box("Steel", (x, 1.966+j*.071, .068), (.543, .032, .041))
    for i, (x, y, z) in enumerate(g.vertices):
        g.vertices[i] = x, y+max(0, (-1.76-x)*.0824), z

    # Each folded second curtain stays behind the meeting rail, never on
    # the gallery walk. Later steel kick plates are separate from the cloth.
    g = part("MotelTextiles")
    for level in range(3):
        for i in range(6):
            x, y = -13+i*28/6, 3.06*level
            style = (level*7+i*5+i*level)%9
            if style not in (1, 3):
                for fold in range(2+style%5):
                    g.box("Fabric", (x+3.878-fold*.101, y+1.572, .052+.006*(fold%2)),
                          (.102, 1.148-.007*(fold%3), .032), .007)
            if style % 3 != 2:
                g.box("Steel" if style%2 else "SteelRust", (x+.87, y+.195, .034), (.906, .265, .024))
            if style % 4 == 0:
                g.box("Steel", (x+.87, y+1.24, .034), (.263, .085, .031))
                g.box("SteelDark", (x+.87, y+1.251, .051), (.212, .023, .018), .003)

    # The dry side of the loft has a hanging rake and slat carrier.
    # Both hook over the side joist, away from the stair and bird doors.
    g = part("LoftTools")
    for z in (-1.34, .98):
        g.box("SteelRust", (1.522, 1.812, z), (.063, .221, .075))
        g.box("SteelRust", (1.568, 1.74, z), (.144, .038, .072))
    for i in range(3):
        g.box("Timber", (1.574, 1.788+i*.059, -.192), (.076, .056, 2.669-i*.088))
    g.bar("Timber", (1.571, .455, -1.44), (1.572, 1.76, -1.44), .022)
    g.box("SteelRust", (1.572, .446, -1.44), (.043, .044, .42))
    for i in range(7):
        z = -1.62+i*.06
        g.bar("SteelRust", (1.572, .446, z), (1.642, .32, z), .01)
    # A restitched end panel preserves all open roosts and keeper contacts.
    for i in range(5):
        x = 1.534 + i*.087
        g.bar("SteelLight", (x, 2.494, -1.117), (x, 2.992, -1.117), .008)
    for i in range(7):
        y = 2.501 + .079*i
        g.bar("SteelLight", (1.498, y, -1.111), (1.913, y, -1.111), .007)
    for y in (2.522, 2.949):
        g.bar("SteelRust", (1.481, y-.014, -1.127), (1.587, y+.02, -1.118), .012)
    # Foot boards on the existing service landing and spilled grain.
    g = part("FeedingBoards")
    for i in range(4):
        g.box("Timber", (.343, 2.002, -1.48-.153*i), (1.273, .018, .148), .004)
    for i in range(23):
        x = .365+math.cos(i*2.4)*(.053+i*.015)
        z = -1.53+math.sin(i*2.4)*(.041+i*.009)
        g.bar("Tare", (x, 2.012, z), (x+.01, 2.013, z-.012), .009, 5)

    # A narrow upright case sits under the window sill. The shoes lie
    # parallel to the wall, never in front of a door or out in the aisle.
    g = part("LeftLuggage")
    for x, y in ((-.55, 3.06), (12.89, 6.12)):
        g.box("Timber", (x, y+.286, .11), (.673, .568, .173), .035)
        for dx in (-.203, .203):
            g.box("Rubber", (x+dx, y+.288, .114), (.051, .577, .19), .012)
        for dx in (-.083, .083):
            g.bar("SteelDark", (x+dx, y+.562, .111), (x+dx, y+.631, .111), .016)
        g.bar("Rubber", (x-.084, y+.626, .111), (x+.084, y+.626, .111), .019)
    for x, y in ((-9.76, 0), (4.391, 3.06), (-5.21, 6.12)):
        for sign in (-1, 1):
            xx = x + sign*.184
            g.box("Rubber", (xx, y+.023, .117), (.269, .046, .121), .019)
            g.box("Timber", (xx, y+.063, .117), (.257, .071, .113), .027)
            g.box("Timber", (xx-.052, y+.115, .117), (.134, .082, .126), .02)
            g.box("Rubber", (xx-.055, y+.149, .117), (.099, .018, .089), .007)

    # The surviving downpipe is clipped into the intact eastern pier.
    g = part("RavinePipe")
    for y, height in ((.39, 2.21), (2.63, 2.59), (5.25, 3.57)):
        g.bar("SteelRust", (6.105, y, 4.834), (6.105, y+height, 4.834), .071, 10)
        g.bar("SteelRust", (6.105, y-.055, 4.834), (6.105, y+.07, 4.834), .088, 10)
        g.box("SteelDark", (6.105, y+.15, 4.79), (.25, .059, .113))
    g.bar("SteelRust", (6.105, 8.812, 4.834), (6.105, 8.953, 4.676), .068, 10)
    g.bar("SteelRust", (6.105, .36, 4.834), (6.105, .17, 5.048), .069, 10)

    # Recognisable paired curved vents on the pawnshop's solid roof.
    g = part("PawnshopVents")
    for i, x in enumerate((-2.94, -2.29)):
        z, top = -2.772, 5.17-i*.38
        g.box("Roof", (x, 3.871, z), (.56, .164, .594), .022)
        g.bar("Steel", (x, 3.91, z), (x, top, z), .173, 12)
        g.bar("Steel", (x, top-.013, z), (x, top+.184, z-.185), .18, 12)
        g.bar("Steel", (x, top+.184, z-.157), (x, top+.184, z-.458), .18, 12)
        g.bar("SteelDark", (x, top+.184, z-.449), (x, top+.184, z-.465), .152, 12)
        for y in (4.019, top-.17):
            g.bar("SteelDark", (x, y, z), (x, y+.044, z), .185, 12)


def repairs(part):
    # Shallow, irregular patches placed in bounded flat paving. These have
    # their own finish, with no additional render pass, collision or decal.
    g = part("ParkingWear")
    g.role = "Asphalt"
    for x, z, rx, rz, seed in ((-1.66, -1.72, .31, 1.51, 6), (.21, -2.5, .212, 1.11, 7),
                                (.12, -5.03, .19, .52, 8), (-1.72, -4.14, .25, .71, 9),
                                (2.8, -7.5, 1.31, 2.3, 10), (2.81, -10, .66, .83, 11)):
        # Millimetres of rake on a road patch, never a full rock profile.
        start = len(g.vertices)
        edges.slab(g, x, z, rx, rz, -.42, .06, .074, seed)
        for i in range(start, len(g.vertices)):
            px, pz, py = g.vertices[i]
            g.vertices[i] = px, pz, py*.014+.004
    for x in (-6.64, 6.64):
        g.box("SteelDark", (x, -.009, -2.14), (.533, .029, .868))
        for j in range(9):
            g.box("Steel", (x, .004, -2.5+j*.09), (.479, .013, .043), .003)

    g = part("ApronMend")
    g.box("DampMortar", (0, -.018, 0), (1.87, .045, .4))
    for i in range(5):
        g.box("RepairMortar", (-.746+i*.373, -.01, .01), (.362, .036, .35), .007)
    g = part("BenchNosing")
    # Short copper-grey plates on the outer worn tread arrises, clear
    # of the existing statue and both pedestrian entry routes.
    for sign in (-1, 1):
        for step in range(6):
            x = sign*(3.43-.078*(step%3))
            y, z = .16*(step+1), -.36*step
            g.box("Steel", (x, y-.025, z-.035), (1.08, .064, .079))
            for k in (-1, 1):
                g.bar("SteelDark", (x+k*.387, y, z-.032), (x+k*.387, y+.011, z-.032), .023)
    # A chalk dash can be tilted on its local ground triangle separately.
    # Chipped edges omit small lengths of paint on both sides.
    g = part("CourtChalk")
    for x, size in ((-.147, .174), (.024, .143), (.185, .105)):
        g.box("RoadMarking", (x, -.001, 0), (size, .011, .051-.029*abs(x)), .002)
    g = part("CourtScuffs")
    for x, y in ((-.738, .082), (.794, -.324), (.81, -.282), (-.64, -.497), (.114, .407)):
        # Faint, broken compression marks on the opaque back wall.
        arc = [(x+.083*math.cos(.48*i), y+.087*math.sin(.48*i), -.002) for i in range(11)]
        for i in (0, 1, 3, 4, 5, 8, 9):
            g.bar("DampMortar", arc[i], arc[i+1], .007)
    g = part("CourtTwine")
    def knot(i, row):
        a = math.tau*(i+.5*(row%2))/10
        r = (.24,.207,.17,.147)[row]
        return r*math.cos(a), -.108*row, r*math.sin(a)
    for row, a, b in ((0,7,7), (1,7,8), (2,8,7), (1,7,7), (2,7,7)):
        g.bar("Tare", knot(a, row), knot(b, row+1), .008)
    g.bar("Tare", knot(7, 3), (-.078, -.372, -.17), .007)

    for name, finish in (("WornWalk", "DampMortar"), ("AsphaltFill", "Asphalt")):
        g = part(name)
        g.role = finish
        for i, (x,z,rx,rz) in enumerate(((-.42, -.04, .43, .22), (.24, .064, .42, .24),
                                          (.748, -.068, .2, .123), (.17, -.215, .18, .103))):
            start = len(g.vertices)
            edges.slab(g, x, z, rx, rz, -.5, .066, -.1, 714+i)
            for index in range(start, len(g.vertices)):
                a, b, h = g.vertices[index]
                g.vertices[index] = a, b, h*.017+.004+i*.0005


def foothill(part):
    """Sweep coping, individual slabs, shuttered pours and guards along the survey."""
    from mathutils import Vector
    import re
    port.SURFACE_TILES["Brick"] = 1.5
    source = (ROOT / "Assets/Scripts/Runtime/World/RidgeFootPlan.cs").read_text()
    walks = re.findall(r'new\("(\w+)", "transfer-\w+", (?:true|false),(.+?)\)\)', source, re.S)
    if len(walks) != 3:
        raise ValueError("Missing Ridge foot survey")
    for name, body in walks:
        sections = []
        for row in re.findall(r'new Section\(([^)]+)\)', body + ')'):
            x, y, z, dx, dy, dz, *extra = [float(v.strip().rstrip('f')) for v in row.split(",")]
            center, side = Vector((x, y, z)), Vector((dx, dy, dz))
            if not sections:
                pivot = center.copy()
            left = center - side - Vector((0, 0, sum(extra)))
            sections.append((left-pivot, center-pivot, center+side-pivot))
        if len(sections) < 4:
            raise ValueError("Incomplete promenade " + name)
        east = name == "GardenWalk"
        slab, rail, repair = part(name), part(name+"Guard"), part(name+"Repairs")
        up = Vector((0, 1, 0))
        for index, (a, b) in enumerate(zip(sections, sections[1:])):
            run = (b[1]-a[1]).length

            def sweep(g, role, x, y, z, width, depth, length, bevel=.009):
                start = len(g.vertices)
                g.box(role, (x, y, z), (width, depth, length), bevel)
                for i in range(start, len(g.vertices)):
                    u, v, h = g.vertices[i]
                    u = (u + 1.) * .5
                    va, vb = a[0].lerp(a[2], u), b[0].lerp(b[2], u)
                    g.vertices[i] = port.source(va.lerp(vb, v/run) + up*h)

            # The plinth reaches below the lowest soil even where the street
            # shoulder falls away behind the bus. Paving is divided at repairs.
            depth = max(a[1].y, b[1].y) + pivot.y - 3.6
            sweep(slab, "ConcreteWall", 0, -.14-depth*.5, run*.5, 1.983, depth, run, .021)
            count = max(1, math.ceil(run/(1.52 if east else 2.32)))
            pitch = run/count
            for n in range(count):
                finish = "RepairMortar" if (n+index*3) % 7 == 3 else "Concrete"
                sweep(slab, finish, 0, -.08, pitch*(n+.5), 2.033, .16, pitch-.008, .012)
            for k, sign in ((0, -1), (2, 1)):
                sweep(slab, "DampMortar", sign*.999, -.227, run*.5, .038, .116, run-.012)
                start, end = a[k], b[k]
                bars = math.ceil((end-start).length/(1.95 if east else 1.66))
                for n in range(bars + int(index == len(sections)-2)):
                    p = start.lerp(end, n/bars)
                    rail.bar("SteelDark", p-up*.06, p+up*.94, .032)
                    rail.box("SteelRust", p+up*.023, (.108, .046, .108))
                for height in (.38, .93):
                    rail.bar("Steel" if east else "SteelDark", start+up*height, end+up*height,
                             .034 if height > .5 else .019)
                if not east:
                    for n in range(count):
                        sweep(repair, "ConcreteWall", sign*1.018, -.79, pitch*(n+.5), .07, 1.14, .139, .015)
            if not east and index == 2:
                # Alternating half-bonds under the leaking shutter joint.
                sign = -1 if name == "FoundryReturn" else 1
                for row in range(4):
                    for col in range(6-(row % 2)):
                        sweep(repair, "Brick", sign*1.005, -.341-row*.084,
                              run*.5+.265*(col-2.5+.5*(row % 2)), .04, .078, .256, .005)
                for sign in (-1, 1):
                    for h in (-.45, -.87):
                        sweep(repair, "SteelRust", sign*1.078, h, run*.5, .047, .048, run-.095)
        # Runoff is anchored to this same socket in RidgeAddressDetails.
        a, b = sections[-2:]
        p = a[2].lerp(b[2], .5)
        outward = (b[1]-a[1]).cross(up).normalized() * -1
        repair.bar("SteelDark", p-up*.19, p-up*.24+outward*.31, .083, 8)
        repair.bar("SteelRust", p-up*.24+outward*.31, p-up*.42+outward*.31, .087, 8)

    g = part("ScreeWing")
    # Jointed stone is wedged underneath the end of the old portal wing.
    for x, y, z, w, h, d, tilt in ((-.84, .19, .03, 1.88, 1.45, 1.02, -.21),
                                 (.64, .14, -.08, 1.55, 1.12, 1.22, .32),
                                 (.19, -.04, .66, 1.23, .68, .88, -.15),
                                 (-.92, -.1, .74, .78, .51, .57, .29)):
        start = len(g.vertices)
        g.box("Rock", (x, y, z), (w, h, d), .16)
        for i in range(start, len(g.vertices)):
            a, b, c = g.vertices[i]
            g.vertices[i] = a+tilt*c, b-c*.34, c+tilt*(a-x)
    g = part("WingDrain")
    g.box("DampMortar", (0, -.072, 0), (1.34, .149, .44), .025)
    for z in (-.174, .174):
        g.box("Concrete", (0, -.025, z), (1.4, .087, .1), .018)
    for i in range(15):
        g.box("SteelDark", ((i-7)*.086, .01, 0), (.046, .022, .27), .005)


def build():
    root = port.empty(NAME)
    mat = port.base.material(NAME)
    pieces = {}

    def part(name):
        if name in pieces:
            raise ValueError("Duplicate Ridge fitting: " + name)
        pieces[name] = Part()
        return pieces[name]

    for family in (balconies, roof_and_entries, structure, homes_and_workshops, repairs, foothill):
        family(part)
    models = []
    for name, g in pieces.items():
        group = edges.kit.emit(g, name, root, mat)
        measured = port.describe(group)
        measured["finishes"] = sorted(set(g.face_roles))
        if len(measured["finishes"]) > 4 or measured["triangles"] > (5400 if name in ("MotelTextiles", "GardenWalkGuard", "GardenWalk", "FoundryWalkRepairs", "FoundryReturnRepairs") else 2050):
            raise ValueError(f"Ridge fitting over budget: {name} {measured}")
        front = measured["bounds_max"][2]
        if name.endswith("Spout") and measured["bounds_max"][1] > -.13:
            raise ValueError("Deck fitting above guard footing")
        if name.endswith("Screen") and (front > .12 or measured["bounds_min"][2] < -.08):
            raise ValueError("Rail screen enters walkable balcony")
        if name in ("CourtChalk", "ParkingWear", "DoorGrate", "ApronMend") and measured["bounds_max"][1] > .013:
            raise ValueError("Raised floor repair")
        models.append(measured)
    port.validate_surfaces([root])
    roles = sorted(set(role for g in pieces.values() for role in g.face_roles))
    return root, {"design_id": "ridge_address_fittings_v1", "models": models,
                  "semantic_uv_tiles_metres": {r: port.SURFACE_TILES[r] for r in roles}}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--model-dir", type=Path, default=OUT)
    parser.add_argument("--validate-only", action="store_true")
    args = parser.parse_args(sys.argv[sys.argv.index("--")+1:])
    port.base.reset()
    root, data = build()
    manifest = args.model_dir / MANIFEST
    if args.validate_only:
        if json.loads(manifest.read_text()) != data:
            raise ValueError("Published Ridge fittings differ from source")
    else:
        args.model_dir.mkdir(parents=True, exist_ok=True)
        port.base.export(root, args.model_dir / (NAME + ".fbx"))
        manifest.write_text(json.dumps(data, indent=2)+"\n")
    port.base.reset()
    if build()[1] != data:
        raise ValueError("Ridge fittings must be repeatable")
    print("RIDGE ADDRESSES: deterministic finish, bounds, UV and geometry signatures", flush=True)


if __name__ == "__main__":
    main()
