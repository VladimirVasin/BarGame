#!/usr/bin/env python3
"""Fixed-metre Ridge Street kiosk, its rear court and potato pie. +Z faces the street."""
import argparse
import hashlib
import json
import math
import os
from pathlib import Path
import struct
import sys
import zlib

sys.dont_write_bytecode = True

import bpy
import numpy as np
from mathutils import Quaternion, Vector

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "tools"))
import bar_parts as parts
import interior_kit as kit

OUT = ROOT / "Assets/Resources/RidgeKiosk"
SOURCE = ROOT / "ArtSource/City/RidgeKiosk"
ANCHORS = {
    "KioskVendor": (0, .08, .45), "KioskLamp": (0, 2.13, .93),
    "KioskBeer": (-1.04, 1.04, 1.36), "KioskVodka": (-.42, 1.04, 1.36),
    "KioskPie": (.78, 1.04, 1.36), "KioskTalk": (0, 1.63, 1.17),
    "KioskApproach": (0, 0, 2.22),
    "KioskSignSource": (0, 2.672, 2.055), "KioskSignTarget": (0, 2.432, 1.756),
    "KioskHoursFront": (-1.130, 2.432, 1.750),
    "KioskServiceDoor": (-1.513, .08, -.632),
}
TABLES = ((-2.15, -4.94), (2.15, -4.94), (0., -8.43))
COURT_LAMP_OFFSET, COURT_LAMP_Y = .275, 2.437
COURT_EDGE_LAMP = (4.778, .982, -10.58 + 9.19 / 5)
COURT_ANCHORS = {f"KioskCourtTable{i}": (x, 1.06, z) for i, (x, z) in enumerate(TABLES)}
COURT_ANCHORS.update({f"KioskCanopy{i}": (x, 2.52, z) for i, (x, z) in enumerate(TABLES)})
COURT_ANCHORS.update({f"KioskCourtLamp{i}": (x, 2.52, z) for i, (x, z) in enumerate(TABLES)})
COURT_ANCHORS.update({f"KioskCourtLight{i}{side}": (x + sign * COURT_LAMP_OFFSET, COURT_LAMP_Y, z)
                      for i, (x, z) in enumerate(TABLES) for side, sign in (("Left", -1), ("Right", 1))})
COURT_ANCHORS["KioskCourtSlab"] = (0., 0., 0.)
PATHS = {
    "Service": ((-2.55, -1.27, -1.45, .75),),
    "Left": ((-3.91, -1.27, -2.55, .75), (-3.91, .75, -2.12, 3.40)),
    "Right": ((1.66, -1.27, 3.46, 3.40),),
    "LeftTurn": ((-2.12, 1.77, -1.50, 3.36),),
    "RightTurn": ((1.50, 1.77, 1.66, 3.36),),
}
COURT_ANCHORS.update({"KioskCourtPath" + part: (0., 0., 0.) for part in PATHS})
COURT_ANCHORS["KioskCourtEdges"] = (0., 0., 0.)
COURT_ANCHORS["KioskCourtEdgeLamp"] = COURT_EDGE_LAMP
# One paint/material atlas. Its alpha is smoothness for the URP lit surface.
SURFACES = {
    "sage": ((103, 127, 116), .34), "kick": ((65, 83, 80), .37),
    "iron": ((52, 57, 55), .46), "aluminium": ((162, 160, 147), .66),
    "roof": ((89, 95, 91), .50), "concrete": ((132, 128, 116), .15),
    "wood": ((126, 100, 73), .27), "enamel": ((182, 178, 151), .49),
    "paper": ((168, 139, 100), .12), "pastry": ((194, 135, 66), .27),
    "seam": ((156, 95, 43), .35), "tile": ((151, 151, 129), .35),
    "gasket": ((52, 50, 45), .20), "rust": ((111, 78, 57), .21),
    "tea": ((129, 88, 67), .45), "stitch": ((176, 164, 130), .27),
}
ATLAS = "RidgeKioskSurface"
GLASS = "KioskSashGlass"
LAMP = "KioskLampGlass"
SIGN_BOARD = "KioskSignBoard"
SIGN_LETTERS = "KioskSignLetters"
SIGN_TEXT = "КИОСК"
HOURS_TEXT = "24/7"
POSTER = "KioskAdvertisement"
# Stroke pattern in the plane of the fascia as seen by a reader: u right, v up.
# The path follows each numeral in order: 2 (5 strokes), 4 (4), / (1), 7 (3).
NEON_STROKES = (
    ((-.069, .0295), (-.043, .0295)), ((-.041, .0275), (-.041, .002)),
    ((-.043, 0), (-.069, 0)), ((-.071, -.002), (-.071, -.0275)),
    ((-.069, -.0295), (-.043, -.0295)),
    ((-.031, .0295), (-.031, .002)), ((-.029, 0), (-.003, 0)),
    ((-.001, .002), (-.001, .0295)), ((-.001, -.002), (-.001, -.0295)),
    ((.010, -.0295), (.031, .0295)),
    ((.040, .0295), (.068, .0295)), ((.070, .0275), (.070, .002)),
    ((.070, -.002), (.070, -.0295)),
)
NEON_SLOTS = tuple(f"KioskNeon{i:02d}" for i in range(len(NEON_STROKES)))


def field(rng, size, cells):
    """Wrap an interpolated noise field periodically within the swatch."""
    grid = rng.normal(size=(cells, cells))
    p = np.arange(size) * cells / size
    integer = p.astype(int)
    t = p - integer
    t = t*t*(3-2*t)
    a = grid[integer[:, None], integer]
    b = grid[integer[:, None], (integer+1) % cells]
    c = grid[(integer[:, None]+1) % cells, integer]
    d = grid[(integer[:, None]+1) % cells, (integer+1) % cells]
    return ((1-t)*a + t*b)*(1-t[:, None]) + ((1-t)*c + t*d)*t[:, None]


def atlas_bytes(cell=256):
    pixels = np.zeros((cell*4, cell*4, 4), dtype=np.uint8)
    y, x = np.mgrid[0:cell, 0:cell] / cell
    for index, (name, (rgb, smoothness)) in enumerate(SURFACES.items()):
        rng = np.random.default_rng(834 + index)
        cloud, local = field(rng, cell, 5), field(rng, cell, 24)
        grit = rng.normal(size=(cell, cell))
        shade = 3.3*cloud + 2*local + 1.6*grit
        stain = np.zeros_like(x)
        if name in ("sage", "kick", "roof"):
            runoff = np.maximum(0, np.sin(x*77 + 2*cloud) - .62)
            shade -= (5 + 16*y**3) * runoff
            stain = np.clip((y-.64)*1.8 + local*.12 + grit*.06, 0, .8)
        elif name == "wood":
            grain = np.sin(37*y + 2*cloud + 3*np.sin(6*x+9*y))
            shade += 7*grain + 2*np.sin(grain*12)
        elif name == "concrete":
            shade += 4*grit + 5*local
        elif name in ("pastry", "seam"):
            # Bubbles in the fried skin, dispersed blisters and dark oil spots.
            shade += 15*cloud + 8*local + 2*grit
            for _ in range(150):
                cx, cy = rng.random(2)
                rx = rng.uniform(.004, .023)
                d = ((x-cx)/rx)**2 + ((y-cy)/(rx*.71))**2
                shade += 13*np.exp(-3.7*d) - 11*np.exp(-12*(d-.82)**2)
        elif name in ("paper", "stitch"):
            shade += 4*cloud + 2*np.sin(x*851) - 7*np.maximum(0, cloud-.6)
        elif name == "aluminium":
            shade += 2*np.sin(y*1214) + 2*cloud
        tone = np.array(rgb)[None, None, :] + shade[:, :, None]
        tone += stain[:, :, None]*np.array((7, -8, -12))
        rgba = np.dstack((np.clip(tone, 0, 255), np.clip(255*smoothness - 6*cloud - 4*local, 0, 255)))
        row, col = divmod(index, 4)
        pixels[row*cell:(row+1)*cell, col*cell:(col+1)*cell] = rgba.astype(np.uint8)
    def chunk(tag, data):
        return struct.pack(">I", len(data)) + tag + data + struct.pack(">I", zlib.crc32(tag+data))
    width = cell*4
    return (b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", width, width, 8, 6, 0, 0, 0)) +
            chunk(b"IDAT", zlib.compress(b"".join(b"\0" + row.tobytes() for row in pixels), 9)) + chunk(b"IEND", b""))


class Model:
    def __init__(self):
        self.solids = []
        self.groups = []
        self.group = None

    def add(self, surface, solid):
        vertices, faces = solid
        volume = parts.signed_volume(solid)
        if abs(volume) < 1e-13:
            raise ValueError(f"Degenerate solid on {surface}")
        if volume < 0:
            faces = [tuple(reversed(face)) for face in faces]
        self.solids.append((surface, (vertices, faces)))
        self.groups.append(self.group)

    def box(self, surface, xyz, size, bevel=.008):
        self.add(surface, parts.u_box(xyz, size, bevel))

    def beam(self, surface, first, second, width, depth):
        delta = Vector(second) - Vector(first)
        mid = (Vector(second) + Vector(first)) * .5
        geom = parts.u_box((0, 0, 0), (width, delta.length, depth), min(width, depth)*.16)
        rotation = Vector((0, 1, 0)).rotation_difference(delta)
        self.add(surface, ([tuple(mid + rotation @ Vector(v)) for v in geom[0]], geom[1]))

    def cylinder(self, surface, xyz, radius, height, sides=12):
        self.add(surface, parts.u_cylinder(xyz, (2*radius, height/2, 2*radius), sides))


def lettering(text, height):
    curve = bpy.data.curves.new("Kiosk lettering", "FONT")
    curve.body = text
    curve.font = bpy.data.fonts.load(str(ROOT / "Assets/Resources/Fonts/Roboto-Regular.ttf"), check_existing=True)
    curve.align_x = "CENTER"
    curve.resolution_u = 3
    curve.extrude = .005
    obj = bpy.data.objects.new("Kiosk lettering source", curve)
    bpy.context.collection.objects.link(obj)
    converted = bpy.data.meshes.new_from_object(obj.evaluated_get(bpy.context.evaluated_depsgraph_get()))
    low = min(v.co.y for v in converted.vertices)
    high = max(v.co.y for v in converted.vertices)
    scale = height / (high - low)
    points = [(v.co.x * scale, (v.co.y - (low + high) * .5) * scale, v.co.z * scale)
              for v in converted.vertices]
    faces = [tuple(poly.vertices[:]) for poly in converted.polygons]
    bpy.data.meshes.remove(converted)
    bpy.data.objects.remove(obj, do_unlink=True)
    bpy.data.curves.remove(curve)
    return points, faces


def fascia_sign(m):
    # The board sits on two feet bolted to the front hem of the canopy.
    for x in (-.57, .57):
        m.box("iron", (x, 2.341, 1.701), (.043, .25, .036), .003)
    m.box(SIGN_BOARD, (0, 2.432, 1.732), (1.52, .35, .036), .008)
    points, faces = lettering(SIGN_TEXT, .242)
    assert max(abs(p[0]) for p in points) < .69
    # The front faces +Z: from the public apron local -X is the reader's right.
    m.add(SIGN_LETTERS, ([(-u, 2.432+v, 1.753+d) for u,v,d in points], faces))
    # Short arm, downward lens and folded lip hide the source from the customer.
    m.beam("iron", (0, 2.535, 1.714), (0, 2.704, 2.035), .024, .026)
    m.box("iron", (0, 2.710, 2.056), (.32, .046, .16), .005)
    m.box("iron", (0, 2.684, 2.128), (.32, .072, .022), .004)
    m.box("enamel", (0, 2.680, 2.055), (.252, .012, .107), .003)
    # A separate fascia panel shares the canopy's front mounting hem. Keep
    # the hours to the customer's right of the shop name, above the aperture.
    cx, cy, cz = ANCHORS["KioskHoursFront"]
    m.box(SIGN_BOARD, (cx,cy,cz), (.62,.30,.036), .008)
    for x in (cx-.19, cx+.19):
        m.box("iron", (x, 2.341, 1.717), (.043,.25,.036), .003)
    for slot, ((u0,v0), (u1,v1)) in zip(NEON_SLOTS, NEON_STROKES):
        start = Vector((cx-3*u0, cy+3*v0, cz+.026))
        end = Vector((cx-3*u1, cy+3*v1, cz+.026))
        direction = end-start
        rotation = Vector((0,1,0)).rotation_difference(direction)
        points, faces = parts.u_cylinder((0,0,0), (.0099, direction.length*.5, .0099), 6)
        m.add(slot, ([tuple((start+end)*.5 + rotation @ Vector(p)) for p in points], faces))


def side_advertisements(m):
    # Two identical prints on this shop, on opposite sides. The 0.764 m
    # holder fits between the service doorway (ends at z=.21) and corner post.
    cy, cz = 1.43, .62
    for side in (-1, 1):
        m.box("iron", (side*1.509, cy, cz), (.018, 1.124, .764), .004)
        for dz in (-.369, .369):
            for dy in (-.55, .55):
                m.box("aluminium", (side*1.520, cy+dy, cz+dz), (.006,.012,.012), .002)
        # UV corners start at the reader's lower left on either side. Inward
        # winding would hide the image behind its backing under backface culling.
        x = side * 1.520
        sheet = [(x,cy-.54,cz-side*.36), (x,cy-.54,cz+side*.36),
                 (x,cy+.54,cz+side*.36), (x,cy+.54,cz-side*.36)]
        m.solids.append((POSTER, (sheet, [(3,2,1,0)])))


def kiosk():
    m = Model()
    # Plinth and the top landing meet the graded pavement on its own level.
    m.box("concrete", (0, -.205, 0), (2.91, .49, 2.40), .018)
    m.box("concrete", (0, -.25, 2.315), (3, .50, 2.17), .006)
    m.box("iron", (0, .054, 0), (3, .052, 2.50))
    m.box("tile", (0, .068, 0), (2.91, .024, 2.40), .003)
    m.box("sage", (0, 1.31, -1.205), (2.93, 2.46, .09))
    m.box("sage", (1.455, 1.31, 0), (.09, 2.46, 2.43))
    for low, high in ((-1.215, -.65), (.23, 1.215)):
        m.box("sage", (-1.455, 1.31, (low+high)/2), (.09, 2.46, high-low))
        m.box("kick", (-1.47, .225, (low+high)/2), (.064, .29, high-low))
    m.box("sage", (-1.455, 2.34, -.21), (.09, .40, .88))
    # Wainscot and projecting sill are separate from the clear aperture.
    m.box("sage", (0, .54, 1.205), (2.93, .92, .09))
    m.box("sage", (0, 2.335, 1.205), (2.93, .43, .09))
    for x in (-1.30, 1.30):
        m.box("sage", (x, 1.57, 1.205), (.37, 1.14, .09))
    for x in (-1.47, 1.47):
        for z in (-1.22, 1.22):
            m.box("kick", (x, 1.32, z), (.062, 2.51, .064))
        if x > 0:
            m.box("kick", (x, .225, 0), (.064, .29, 2.47))
        for z in (-.84, -.39, .06, .51, .96):
            if x < 0 and -.65 < z < .23:
                continue
            m.box("sage", (x, 1.42, z), (.066, 2.09, .024), .003)
    for z in (-1.22, 1.22):
        m.box("kick", (0, .22, z), (2.99, .28, .064))
        for x in (-.98, -.50, 0, .50, .98):
            m.box("sage", (x, .68 if z > 0 else 1.415, z), (.028, .57 if z > 0 else 2.08, .065), .002)
    # Separate jamb and leaf, with a real opening behind the closed door.
    for z in (-.638, .219):
        m.box("iron", (-1.484, 1.105, z), (.116, 2.05, .026), .003)
    m.box("iron", (-1.484, 2.124, -.21), (.116, .033, .88), .004)
    m.box("aluminium", (-1.48, .072, -.21), (.16, .016, .88), .004)
    m.group = "KioskServiceDoor"
    m.box("iron", (-1.493, 1.11, -.21), (.034, 2.02, .84))
    m.box("kick", (-1.514, 1.11, -.21), (.028, 1.96, .79))
    m.box("sage", (-1.531, 1.26, -.21), (.012, 1.59, .71))
    for y in (.36, 1.82):
        m.box("iron", (-1.536, y, -.58), (.035, .102, .05))
    m.box("aluminium", (-1.55, 1.08, .10), (.036, .20, .057))
    m.box("iron", (-1.58, 1.09, .055), (.04, .025, .12))
    m.box("iron", (-1.438, 1.09, .055), (.035, .027, .105), .005)
    m.group = None
    # The sheet falls to the rear. Raised seams, a shallow fascia and a hemmed canopy.
    m.box("roof", (0, 2.54, -.025), (3.10, .06, 2.59))
    for x in (-1.54, 1.54):
        m.box("iron", (x, 2.505, -.015), (.052, .134, 2.61))
    for x in (-1.37, -.82, -.27, .28, .83, 1.38):
        m.beam("roof", (x, 2.574, -1.30), (x, 2.606, 1.265), .028, .030)
    m.box("kick", (0, 2.536, 1.275), (3.14, .155, .066))
    m.box("aluminium", (0, 2.608, 1.275), (3.14, .021, .082), .002)
    canopy = parts.u_rotated(parts.u_box((0,0,0), (2.74, .051, .60)), (8, 0, 0))
    m.add("roof", kit.translated(canopy, (0, 2.255, 1.475)))
    m.box("kick", (0, 2.208, 1.763), (2.76, .073, .034))
    for x in (-1.27, 1.27):
        m.beam("iron", (x, 1.85, 1.265), (x, 2.202, 1.686), .03, .033)
    fascia_sign(m)
    side_advertisements(m)
    # Sliding glass is parked in a pair over the right-hand jamb. Sightline to the face stays open.
    for x in (-1.11, 1.11):
        m.box("aluminium", (x, 1.575, 1.247), (.047, 1.11, .045))
    for y in (1.055, 2.108):
        m.box("aluminium", (0, y, 1.248), (2.26, .033, .07))
    for x, z in ((.99, 1.221), (.973, 1.249)):
        m.box(GLASS, (x, 1.58, z), (.23, 1.012, .005), .001)
        m.box("aluminium", (x-.116, 1.58, z), (.018, 1.025, .016), .002)
    m.box("iron", (.858, 1.48, 1.264), (.032, .119, .034))
    m.box("wood", (0, .989, 1.207), (2.44, .066, .588))
    m.box("aluminium", (0, 1.028, 1.207), (2.48, .024, .594), .003)
    for x in (-.88, .81):
        m.beam("iron", (x,.74,1.25), (x,.95,1.43), .033, .037)
    # Enamel cold cabinet, modest storage and the vendor's work surface.
    m.box("enamel", (-.92, .826, -.73), (.74, 1.49, .65), .030)
    m.box("gasket", (-.92, .86, -.396), (.691, 1.31, .027), .015)
    m.box("enamel", (-.92, .84, -.37), (.672, 1.24, .040), .018)
    m.box("aluminium", (-.663, 1.097, -.325), (.025, .257, .044))
    for y in (.204, .239, .274):
        m.box("iron", (-.95, y, -.339), (.43,.012,.021), .002)
    for y in (.94, 1.53, 1.95):
        m.box("wood", (.49, y, -.91), (1.57, .045, .43))
        for x in (-.06, 1.03):
            m.beam("iron", (x, y-.17, -1.13), (x,y-.025,-.78), .021,.024)
    for i, x in enumerate((-.09, .07, .27, .78, .94)):
        height = (.165,.152,.192,.18,.175)[i]
        m.cylinder("tea" if i<3 else "enamel", (x,1.553+height*.5,-.87), .052, height)
        m.cylinder("aluminium", (x,1.556+height,-.87), .054, .009)
    for i in range(5):
        m.box("paper", (.64+i*.044, 1.65, -.9), (.040,.176,.123), .004)
    # Halted warming tray: the hinged lid is tipped behind the pastry stock.
    m.box("enamel", (.75,1.065,1.076), (.55,.048,.22), .008)
    for x in (.49, 1.01):
        m.box("aluminium", (x, 1.095, 1.076), (.025, .043,.223))
    lid = parts.u_rotated(parts.u_box((0,0,0), (.55,.022,.226)), (-61,0,0))
    m.add("enamel", kit.translated(lid, (.75,1.184,.925)))
    m.box("iron", (.75,1.271,.956), (.116,.024,.027))
    for i, x in enumerate((.575, .735, .895)):
        m.add("pastry", kit.translated(pastry(.86+i*.03), (x,1.088,1.073)))
    # Frosted diffuser underneath its visible sheet-metal shade, at the lamp anchor.
    m.box("enamel", (0,2.184,.93), (.58,.074,.16))
    m.box(LAMP, (0,2.144,.93), (.49,.032,.103))
    # Side vent, visible rivets and a single repair where road spray reaches the skin.
    for i in range(7):
        m.box("iron",(1.51,.76+.032*i,-.55), (.029,.014,.37), .003)
    m.box("kick",(1.51,.45,.68), (.027,.32,.48))
    for z in (.47,.89):
        for y in (.32,.58):
            m.box("rust",(1.532,y,z), (.020,.016,.016), .002)
    return m


def court():
    m = Model()
    # Recessed footing and three poured panels with fine joints at their edges.
    m.group = "KioskCourtSlab"
    m.box("concrete", (0., -.163, -5.985), (10., .23, 9.43), .016)
    for z0, z1 in ((-10.70, -7.58), (-7.572, -4.42), (-4.412, -1.27)):
        m.box("concrete", (0., -.035, (z0+z1)/2), (10., .07, z1-z0), .012)
    m.group = None
    for i, (x, z) in enumerate(TABLES):
        m.cylinder("concrete", (x, .048, z), .28, .096)
        m.cylinder("iron", (x, 1.30, z), .044, 2.48, 12)
        m.cylinder("kick", (x, .984, z), .63, .054, 16)
        # Two bevelled rings give the round tabletop a worn, readable edge.
        rings = ((.625, 1.007), (.65, 1.023), (.647, 1.05), (.632, 1.06))
        n = 16
        points = [(x+r*math.cos(j*math.tau/n), y, z+r*math.sin(j*math.tau/n)) for r, y in rings for j in range(n)]
        faces = [tuple(range(n))]
        faces.extend((k*n+j, (k+1)*n+j, (k+1)*n+(j+1)%n, k*n+(j+1)%n)
                     for k in range(len(rings)-1) for j in range(n))
        faces.append(tuple(reversed(range((len(rings)-1)*n, len(rings)*n))))
        m.add("wood", (points, faces))
        for a in (0, math.tau/3, math.tau*2/3):
            m.beam("iron", (x, .79, z), (x+.49*math.cos(a), .98, z+.49*math.sin(a)), .025, .025)
        m.group = f"KioskCanopy{i}"
        centre = (x, 2.84, z)
        for j in range(8):
            a, b = (j + .5)*math.tau/8, (j+1.5)*math.tau/8
            p = (x+1.7*math.cos(a), 2.26, z+1.7*math.sin(a))
            q = (x+1.7*math.cos(b), 2.26, z+1.7*math.sin(b))
            top = [centre, p, q]
            bottom = [(v[0], v[1]-.012, v[2]) for v in top]
            m.add(("sage", "stitch", "kick")[i], (top+bottom, [(0,1,2), (5,4,3), (0,3,4,1), (1,4,5,2), (2,5,3,0)]))
            m.beam("iron", (x, 2.80, z), (p[0], 2.245, p[2]), .018, .016)
            m.beam(("kick", "paper", "sage")[i], p, q, .026, .023)
        m.cylinder("iron", (x, 2.84, z), .066, .07)
        m.group = f"KioskCourtLamp{i}"
        # A fixed annular fitting clamps to the mast. The textile canopy can
        # move separately, while the frosted lens and its sources stay aligned.
        m.add("iron", lamp_ring(x, z, ((.046, 2.484), (.055, 2.475),
                                      (.115, 2.475), (.115, 2.546), (.046, 2.546))))
        m.add("enamel", lamp_ring(x, z, ((.104, 2.456), (.367, 2.456), (.380, 2.467),
                                        (.380, 2.499), (.368, 2.511), (.104, 2.511))))
        m.add(LAMP, lamp_ring(x, z, ((.118, 2.443), (.343, 2.443), (.353, 2.450),
                                    (.353, 2.457), (.113, 2.457), (.113, 2.450))))
        m.group = None
    court_edges(m)
    court_edge_lamp(m)
    for name, rectangles in PATHS.items():
        m.group = "KioskCourtPath" + name
        for left, back, right, front in rectangles:
            # Disjoint panels share joints; the runtime only conforms this
            # authored surface to the survey's grade, including Home's copy.
            m.box("concrete", ((left+right)/2, -.076, (back+front)/2),
                  (right-left, .124, front-back), .006)
            rows = sorted({back, front, *[v for v in (.75, 1.35, 2.35) if back < v < front]})
            columns = max(1, math.ceil((right-left)/.95))
            for a, b in zip(rows, rows[1:]):
                for col in range(columns):
                    x0 = left + (right-left)*col/columns
                    x1 = left + (right-left)*(col+1)/columns
                    m.box("concrete", ((x0+x1)/2, -.028, (a+b)/2),
                          (x1-x0-.004, .056, b-a-.004), .005)
    return m


def lamp_ring(x, z, profile, sides=16):
    """Revolve a closed chamfered cross-section around the umbrella mast."""
    vertices = [(x + radius * math.cos(i * math.tau / sides), y,
                 z + radius * math.sin(i * math.tau / sides))
                for radius, y in profile for i in range(sides)]
    faces = []
    for ring in range(len(profile)):
        first, second = ring * sides, ((ring + 1) % len(profile)) * sides
        for i in range(sides):
            following = (i + 1) % sides
            faces.append((first + i, second + i, second + following, first + following))
    return vertices, faces


def court_edge_lamp(m):
    source = Vector(COURT_EDGE_LAMP)
    z = source.z
    m.group = "KioskCourtEdgeLamp"
    # A pale enamel case rises above the dark railing on a steel bracket.
    # The hood stays within the footing, with its lens angled into the court.
    m.box("iron", (4.877, .961, z), (.076, .194, .086), .008)
    m.box("enamel", (4.912, 1.052, z), (.144, .192, .260), .012)
    m.box("enamel", (4.87, 1.124, z), (.220, .073, .282), .010)
    for side in (-1, 1):
        m.box("enamel", (4.839, 1.039, z+side*.116), (.142, .112, .030), .006)
    tilt = Quaternion((0., 0., 1.), math.radians(32.))
    for surface, setback, size in (
        ("iron", .039, (.022, .122, .202)),
        (LAMP, .019, (.016, .090, .164)),
    ):
        centre = source + tilt @ Vector((setback, 0., 0.))
        vertices, faces = parts.u_box((0., 0., 0.), size, .005)
        m.add(surface, ([tuple(centre + tilt @ Vector(vertex)) for vertex in vertices], faces))


def court_edges(m):
    m.group = "KioskCourtEdges"
    # Low repaired garden steel, with an open street-facing edge and rear gap.
    for start, end in (((-4.88, -10.58), (-4.88, -3.54)),
                       ((4.88, -10.58), (4.88, -1.39)),
                       ((-4.88, -10.58), (-1.12, -10.58)),
                       ((1.12, -10.58), (4.88, -10.58))):
        a, b = Vector((start[0], 0, start[1])), Vector((end[0], 0, end[1]))
        direction = (b-a).normalized()
        count = math.ceil((b-a).length/1.85)
        for i in range(count+1):
            p = a.lerp(b, i/count)
            m.box("concrete", (p.x, .065, p.z), (.24, .13, .24), .018)
            m.box("kick", (p.x, .47, p.z), (.068, .82, .068), .009)
            m.box("sage", (p.x, .90, p.z), (.094, .035, .094), .008)
            if i == count:
                continue
            q = a.lerp(b, (i+1)/count)
            for y in (.27, .79):
                m.beam("sage", (p.x, y, p.z), (q.x, y, q.z), .038, .038)
            mid = (p+q)*.5
            half = min(.39, (q-p).length*.28)
            diamond = (mid-direction*half + Vector((0,.53,0)), mid+Vector((0,.76,0)),
                       mid+direction*half + Vector((0,.53,0)), mid+Vector((0,.30,0)))
            for j in range(4):
                m.beam("sage", diamond[j], diamond[(j+1)%4], .025, .025)
            # A few dull bare welds, never an all-over rust overlay.
            if i % 3 == 1:
                m.box("rust", (p.x, .79, p.z), (.073, .027, .073), .003)
    for x in (-4.06, 4.06):
        z = -9.65
        m.box("concrete", (x, .055, z), (1.16, .11, .82), .022)
        for dx in (-.525, .525):
            m.box("concrete", (x+dx, .29, z), (.11, .42, .82), .018)
        for dz in (-.355, .355):
            m.box("concrete", (x, .29, z+dz), (.94, .42, .11), .018)
        m.box("gasket", (x, .395, z), (.94, .03, .60), .008)
        for i in range(5):
            px, pz = x-.35+.17*i, z+.12*math.sin(i*2.4)
            height = .15 + .07*(i%3)
            m.beam("kick", (px,.41,pz), (px,.41+height,pz), .018, .018)
            for side in (-1, 1):
                m.beam("sage", (px,.45,pz), (px+side*.09,.45+height*.65,pz+side*.07), .070, .022)


def crown(x):
    profile = max(.002, 1 - (x/.075)**2)**.62
    return .019 + .009*profile + .026*profile


def pastry(scale=1.0, bite_rows=()):
    # The pan flattens the lower face. Hand-stretched dough bulges on either
    # side of the top fold; the two ends narrow before they turn under.
    rings, sides = 29, 18
    points, faces = [], []
    for row in range(rings):
        x = -.07497*math.cos(math.pi*row/(rings-1))
        u = x / .075
        profile = max(.002, 1-u*u)**.62
        center = .019 + .009*profile
        for i in range(sides):
            angle = math.tau*i/sides
            h = math.sin(angle)
            ripple = .024*math.cos(4.7*math.pi*u+2.8*angle)+.013*math.sin(8.4*math.pi*u-angle)
            z = .045*profile*math.cos(angle)*(1+ripple) + .003*profile*math.sin(2.4*u)
            y = center + h*.026*profile*(1 + .052*math.sin(3*angle+4*u))
            y = max(.0034+.0018*(1-profile), y)
            cut = .004*math.sin(3*angle+.5*row) + .002*math.cos(5*angle) if row in bite_rows else 0
            points.append(((x+cut)*scale, y*scale, z*scale))
    faces.append(tuple(reversed(range(sides))))
    for row in range(rings-1):
        for i in range(sides):
            a = row*sides+i
            b = row*sides+(i+1)%sides
            faces.append((a,b,b+sides,a+sides))
    faces.append(tuple(range((rings-1)*sides,rings*sides)))
    return points, faces


def seam(cuts=()):
    # Continuous crimp: an indented, slightly asymmetrical crest melds into the dough.
    points, faces = [], []
    steps = 53
    for i in range(steps):
        t=i/(steps-1)
        x=-.065+.130*t
        if cuts:
            nodes = (0, 18, 34, steps-1)
            positions = (-.065, *cuts, .065)
            segment = 0 if i < 18 else 1 if i < 34 else 2
            weight = (i-nodes[segment])/(nodes[segment+1]-nodes[segment])
            x = (1-weight)*positions[segment] + weight*positions[segment+1]
        taper=.30+.70*math.sin(math.pi*t)**.48
        phase=t*math.pi*18
        z=.0025*math.sin(3.3*t)-.0014+.0014*math.sin(phase)
        y=crown(x)-.003
        for dz,dy in ((-.007,-.004),(-.0045,.005),(.0007,.0085),(.0045,.0035),(.006,-.005)):
            roll=.0015*math.cos(phase+dz*270)
            points.append((x,y+(dy+roll)*taper,z+dz*taper))
    faces.append(tuple(reversed(range(5))))
    for row in range(steps-1):
        for i in range(5):
            a=row*5+i
            b=row*5+(i+1)%5
            faces.append((a,b,b+5,a+5))
    faces.append(tuple(range((steps-1)*5,steps*5)))
    return points, faces


def paper_fold(m, polygon, thickness=.0014):
    """Folded paper faces have a real back side in world and 3D receipt inspection."""
    normal = (Vector(polygon[1])-Vector(polygon[0])).cross(Vector(polygon[2])-Vector(polygon[0])).normalized()
    n = len(polygon)
    v = list(polygon) + [tuple(Vector(p)-normal*thickness) for p in polygon]
    f = [tuple(range(n)), tuple(reversed(range(n,2*n)))]
    f += [(i,(i+1)%n,n+(i+1)%n,n+i) for i in range(n)]
    # Top face faces away from the matching backside. Rim winding must follow it.
    f[2:] = [tuple(reversed(face)) for face in f[2:]]
    m.add("paper", (v,f))


def pie():
    m = Model()
    dough, _ = pastry(bite_rows=(10, 18))
    cuts = tuple(dough[row*18+4][0] for row in (10, 18))
    crimp, _ = seam(cuts)
    # The same jagged rings join both neighbours. Each closure cups inward,
    # with a narrow rim of dough around the exposed potato.
    for piece in range(3):
        m.group = f"PiePiece{3-piece}"
        pie_section(m, dough, 18, (0, 10, 18, 28), piece, "pastry")
        pie_section(m, crimp, 5, (0, 18, 34, 52), piece, "seam")
    m.group = None
    m.box("paper", (-.015,.002,0), (.131,.004,.095), .001)
    for side in (-1,1):
        edge = .047*side
        paper_fold(m, [(-.079,.003,edge),(.052,.003,edge),(.038,.013,side*.043),
                       (-.025,.037,side*.040),(-.074,.034,side*.029)])
        paper_fold(m, [(-.078,.004,edge),(-.074,.034,side*.029),(-.069,.033,0)])
    paper_fold(m, [(-.080,.004,-.045),(-.080,.004,.045),(-.072,.034,.028),
                   (-.068,.037,0),(-.072,.033,-.028)])
    return m


def pie_section(model, points, sides, rows, piece, surface):
    first, last = rows[piece:piece+2]
    vertices = points[first*sides:(last+1)*sides]
    end = len(vertices) - sides
    skin = [(i, i-i%sides+(i+1)%sides, i-i%sides+(i+1)%sides+sides, i+sides)
            for i in range(end)]
    # Close each shell for the signed volume check. The export replaces
    # the internal ends with a rim of dough and a cap of filling.
    model.add(surface, (vertices, [tuple(reversed(range(sides))), *skin,
                                  tuple(range(end, end+sides))]))


PIE_MARKS = {**{f"PiePiece{i}": (0, 0, 0) for i in range(1, 4)},
             "PieGrip": (-.043, .025, 0), "Bite1": (.066, .032, 0),
             "Bite2": (.031, .032, 0), "Bite3": (-.012, .028, 0)}


def signature(model):
    stable = [(surface, [[tuple(round(x,7) for x in point) for point in vertices], faces])
              for surface,(vertices,faces) in model.solids]
    if any(model.groups):
        stable.append(model.groups)
    return hashlib.sha256(json.dumps(stable,separators=(",",":")).encode()).hexdigest()


def cigarette_pack():
    model = Model()
    # Folded matte board, with a printed band and a sealed flip-top seam.
    model.box("paper", (0, .0325, 0), (.054, .065, .022), .0015)
    model.box("paper", (0, .076, 0), (.054, .022, .022), .0015)
    model.box("rust", (0, .011, 0), (.0544, .020, .0224), .0015)
    model.box("paper", (0, .06525, 0), (.052, .002, .020), .0004)
    model.box("stitch", (0, .067, .011), (.016, .014, .0007), .00015)
    return model


def measure(model):
    combined = kit.merge_all(solid for _,solid in model.solids)
    low, high = kit.bounds(combined)
    return dict(bounds_min=[round(v,5) for v in low],bounds_max=[round(v,5) for v in high],
                triangles=kit.triangle_count(combined), geometry_sha256=signature(model))


def swatch_uv(points, faces, surface, bounds_points=None):
    # Project each closed solid, leaving padding in the tile for mip filtering.
    tile = list(SURFACES).index(surface) if surface in SURFACES else 0
    row, col = divmod(tile,4)
    reference = points if bounds_points is None else bounds_points
    low = np.min(reference,axis=0)
    size = np.maximum(np.max(reference,axis=0) - low, .0001)
    result = []
    for f in faces:
        p0,p1,p2 = (np.array(points[i]) for i in f[:3])
        normal_axis = int(np.argmax(np.abs(np.cross(p1-p0,p2-p0))))
        # A rounded crust must have a continuous mapping across the shoulder.
        # Orthogonal wall projections would produce a stair of visible seams.
        axes = (0,2) if surface in ("pastry", "seam") else ((2,1),(0,2),(0,1))[normal_axis]
        for i in f:
            u,v = ((points[i][axis]-low[axis])/size[axis] for axis in axes)
            result.append(((col+.026+.948*u)/4,(3-row+.026+.948*v)/4))
    return result


def pie_export_faces(surface, solid, piece):
    points, faces = solid
    for index, face in enumerate(faces):
        cut = index == 0 and piece != 3 or index == len(faces)-1 and piece != 1
        if not cut:
            yield points, face, surface
            continue
        ring = [Vector(points[i]) for i in face]
        centre = sum(ring, Vector()) / len(ring)
        inward = .0018 if index == 0 else -.0018
        inner = [point.lerp(centre, .19) + Vector((inward, 0, 0)) for point in ring]
        rim = [tuple(p) for p in ring + inner]
        n = len(ring)
        for i in range(n):
            following = (i+1)%n
            yield rim, (i, following, n+following, n+i), surface
        # The existing muted cream swatch suits the soft potato. Break the
        # centre very slightly so the two exposed faces read as bitten dough.
        filling = [tuple(p) for p in inner] + [tuple(centre + Vector((inward*1.6, .0012, -.002)))]
        for i in range(n):
            yield filling, (i, (i+1)%n, n), "stitch" if surface == "pastry" else surface


def measure_pie(model):
    exported = []
    for (surface, solid), group in zip(model.solids, model.groups):
        if group:
            exported.extend((group, finish, [points[i] for i in face])
                            for points, face, finish in pie_export_faces(surface, solid, int(group[-1])))
        else:
            exported.extend((None, surface, [solid[0][i] for i in face]) for face in solid[1])
    return {**measure(model), "anchors": PIE_MARKS,
            "triangles": sum(len(face)-2 for _, _, face in exported),
            "geometry_sha256": hashlib.sha256(json.dumps(exported).encode()).hexdigest()}


def emit(name, model, marks, model_dir, source_dir, image):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    materials = {}
    slots = (ATLAS, GLASS, LAMP, SIGN_BOARD, SIGN_LETTERS, POSTER, *NEON_SLOTS)
    for slot in slots:
        if slot in NEON_SLOTS and NEON_SLOTS[0] in materials:
            materials[slot] = materials[NEON_SLOTS[0]]
            continue
        mat = bpy.data.materials.new("KioskNeonGlass" if slot in NEON_SLOTS else slot)
        mat.use_nodes = True
        bsdf = mat.node_tree.nodes.get("Principled BSDF")
        if slot == ATLAS:
            node = mat.node_tree.nodes.new("ShaderNodeTexImage")
            node.image = bpy.data.images.load(str(image))
            node.image.alpha_mode = "CHANNEL_PACKED"
            mat.node_tree.links.new(node.outputs["Color"],bsdf.inputs["Base Color"])
        elif slot in NEON_SLOTS:
            bsdf.inputs["Base Color"].default_value = (.82,.04,.26,1)
            bsdf.inputs["Emission Color"].default_value = (.82,.025,.22,1)
            bsdf.inputs["Emission Strength"].default_value = 1.5
        elif slot in (SIGN_BOARD, SIGN_LETTERS, POSTER):
            bsdf.inputs["Base Color"].default_value = (.025,.031,.026,1) if slot == SIGN_BOARD else (.79,.70,.52,1)
            bsdf.inputs["Roughness"].default_value = .97
        else:
            bsdf.inputs["Base Color"].default_value = (.29,.38,.37,1) if slot == GLASS else (.91,.78,.49,1)
            if slot == GLASS:
                bsdf.inputs["Alpha"].default_value = .4
        materials[slot] = mat
    root = bpy.data.objects.new(name+"_MetricRoot", None)
    bpy.context.collection.objects.link(root)
    parents = {None: root}
    for key,(x,y,z) in marks.items():
        marker = bpy.data.objects.new(key,None)
        bpy.context.collection.objects.link(marker)
        marker.empty_display_size = .04
        marker.location = (x,z,y)
        marker.parent = root
        parents[key] = marker
    groups = dict.fromkeys(model.groups)
    for group, slot in ((g, s) for g in groups for s in slots):
        solids = [(s,solid) for (s,solid),g in zip(model.solids,model.groups)
                  if g == group and (s if s in slots else ATLAS) == slot]
        if not solids:
            continue
        vertices, faces, uvs, smooth = [], [], [], []
        for surface, solid in solids:
            if name == "PotatoPie" and group:
                # Share source positions along the skin and use the intact
                # swatch projection on every piece. Keep the cut faces flat.
                reference = pastry(bite_rows=(10, 18))[0] if surface == "pastry" else seam()[0]
                lookup = {}
                for points, face, face_surface in pie_export_faces(surface, solid, int(group[-1])):
                    skin = points is solid[0]
                    source_face = tuple(reversed(face))
                    indices = []
                    for i in source_face:
                        key = (points[i], skin)
                        if key not in lookup:
                            lookup[key] = len(vertices)
                            x, y, z = key[0]
                            vertices.append((x, z, y))
                        indices.append(lookup[key])
                    faces.append(tuple(indices))
                    smooth.append(skin)
                    uvs.extend(swatch_uv(points, [source_face], face_surface, reference if skin else None))
                continue
            points, oriented = solid
            source_points, source_faces = parts.to_source(solid)
            if group:
                pivot = parents[group].location
                source_points = [tuple(Vector(point)-pivot) for point in source_points]
            offset = len(vertices)
            vertices.extend(source_points)
            faces.extend([tuple(offset+i for i in f) for f in source_faces])
            smooth.extend([surface in ("pastry", "seam")]*len(source_faces))
            if slot == POSTER:
                uv_corners = ((0,0),(1,0),(1,1),(0,1))
                uvs.extend(uv_corners[i] for face in source_faces for i in face)
            else:
                uvs.extend(swatch_uv(points,source_faces,surface))
        mesh = bpy.data.meshes.new(name+"_"+(group+"_" if group else "")+slot)
        mesh.from_pydata(vertices,[],faces)
        mesh.update()
        mesh.uv_layers.new(name="UVMap").data.foreach_set("uv",np.array(uvs,dtype=np.float32).ravel())
        mesh.polygons.foreach_set("use_smooth",smooth)
        mesh.materials.append(materials[slot])
        obj = bpy.data.objects.new(mesh.name,mesh)
        bpy.context.collection.objects.link(obj)
        obj.parent = parents[group]
    bpy.ops.object.select_all(action="SELECT")
    bpy.context.view_layer.objects.active = root
    bpy.ops.export_scene.fbx(filepath=str(model_dir/(name+".fbx")), use_selection=True,
                              object_types={"MESH","EMPTY"}, axis_forward="-Z", axis_up="Y",
                              apply_scale_options="FBX_SCALE_ALL", bake_space_transform=False,
                              add_leaf_bones=False, bake_anim=False, mesh_smooth_type="FACE", path_mode="STRIP")
    # Both editing files share the tracked atlas, including after a staged build.
    for texture in bpy.data.images:
        if texture.source == "FILE" and texture.filepath:
            texture.filepath = "//" + os.path.relpath(OUT/image.name, SOURCE).replace(os.sep, "/")
    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.wm.save_as_mainfile(filepath=str(source_dir/(name+".blend")), compress=True, relative_remap=False)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--model-dir",type=Path,default=OUT)
    parser.add_argument("--source-dir",type=Path,default=SOURCE)
    parser.add_argument("--validate-only",action="store_true")
    parser.add_argument("--kiosk-only", action="store_true",
                        help="Publish the kiosk and court; preserve unchanged stock assets.")
    parser.add_argument("--court-only", action="store_true",
                        help="Publish the rear court; preserve kiosk, stock and shared palette.")
    parser.add_argument("--pie-only", action="store_true",
                        help="Publish the pie; preserve kiosk, court and shared palette.")
    parser.add_argument("--pack-only", action="store_true",
                        help="Publish the cigarette pack with the existing kiosk palette.")
    args = parser.parse_args(sys.argv[sys.argv.index("--")+1:] if "--" in sys.argv else [])
    builds = (("RidgeKiosk", kiosk, ANCHORS), ("PotatoPie", pie, PIE_MARKS),
              ("RidgeKioskCourt", court, COURT_ANCHORS), ("KioskCigarettePack", cigarette_pack, {}))
    texture = atlas_bytes()
    payload = {"front":"+Z","unit":"metre","palette_sha256":hashlib.sha256(texture).hexdigest(),
               "sign_text":SIGN_TEXT,"hours_text":HOURS_TEXT,"neon_sectors":list(NEON_SLOTS),
               "anchors":ANCHORS,"court_anchors":COURT_ANCHORS,"models":{}}
    for name,make,_ in builds:
        model = make()
        if name == "RidgeKiosk":
            assert len(NEON_SLOTS) == 13
            for slot in NEON_SLOTS:
                sectors = [solid for surface,solid in model.solids if surface == slot]
                assert len(sectors) == 1
                assert all(-1.346 <= x <= -.912 and 2.338 <= y <= 2.526 and
                           1.771 <= z <= 1.781 for x,y,z in sectors[0][0])
        measure_asset = measure_pie if name == "PotatoPie" else measure
        record = measure_asset(model)
        if record != measure_asset(make()):
            raise ValueError(name+" geometry is not deterministic")
        payload["models"][name] = record
    bounds = payload["models"]["RidgeKiosk"]
    assert bounds["bounds_min"][0] < -1.5 and bounds["bounds_min"][1] == -.5
    assert bounds["bounds_max"][2] == 3.4 and abs(bounds["bounds_max"][1] - 2.733) < .001
    court_bounds = payload["models"]["RidgeKioskCourt"]
    assert court_bounds["bounds_max"][2] == 3.4 and court_bounds["bounds_min"][2] == -10.7
    assert court_bounds["triangles"] < 15000
    model = court()
    for (_, solid), group in zip(model.solids, model.groups):
        if not (group or "").startswith("KioskCourtPath"):
            assert max(v[2] for v in solid[0]) <= -1.27 + 1e-6
        if group == "KioskCourtEdgeLamp":
            assert all(4.76 - 1e-6 <= x <= 5.0 for x, _, _ in solid[0]), "Rail lamp projects into the aisle"
    pack_bounds = payload["models"]["KioskCigarettePack"]
    assert pack_bounds["bounds_min"][1] == 0 and pack_bounds["bounds_max"][1] == .087
    assert bounds["triangles"] + payload["models"]["PotatoPie"]["triangles"] + pack_bounds["triangles"] < 13000
    manifest = json.dumps(payload, indent=2)+"\n"
    if args.validate_only:
        assert (args.model_dir/"RidgeKiosk.json").read_text() == manifest
        assert (args.model_dir/"RidgeKioskPalette.png").read_bytes() == texture
    else:
        args.model_dir.mkdir(parents=True,exist_ok=True)
        args.source_dir.mkdir(parents=True,exist_ok=True)
        partial = args.kiosk_only or args.court_only or args.pie_only or args.pack_only
        path = (OUT if partial else args.model_dir)/"RidgeKioskPalette.png"
        if partial:
            existing = json.loads((OUT/"RidgeKiosk.json").read_text())
            if not args.pie_only:
                assert existing["models"]["PotatoPie"] == json.loads(manifest)["models"]["PotatoPie"]
            if args.court_only or args.pie_only or args.pack_only:
                assert existing["models"]["RidgeKiosk"] == payload["models"]["RidgeKiosk"]
            if args.pie_only or args.pack_only:
                assert existing["models"]["RidgeKioskCourt"] == payload["models"]["RidgeKioskCourt"]
            assert path.read_bytes() == texture
        else:
            path.write_bytes(texture)
        (args.model_dir/"RidgeKiosk.json").write_text(manifest)
        for name,make,marks in builds:
            if args.pack_only and name != "KioskCigarettePack":
                continue
            if args.pie_only and name != "PotatoPie":
                continue
            if args.court_only and name != "RidgeKioskCourt":
                continue
            if args.kiosk_only and name in ("PotatoPie", "KioskCigarettePack"):
                continue
            emit(name,make(),marks,args.model_dir,args.source_dir,path)
    print("RIDGE KIOSK AND STOCK MODELS OK")

if __name__ == "__main__":
    main()
