"""City cast. Full head skins and uniform pieces for the ordinary worker rig."""
import math
import sys
from pathlib import Path
from typing import NamedTuple

import bpy
from mathutils import Vector
from mathutils.bvhtree import BVHTree

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parent))
from city_face_planes import CONTOURS, FACES
from counter_worker import ROOT, swatch, CounterWorker, base, body, portrait, sculpt, worker


class Cut(NamedTuple):
    name: str
    age: int
    jaw: int          # changes in bind mm
    cheek: int
    bridge: int
    lid: float
    brow: int
    hair: str
    beard: str = ""
    glasses: str = ""


# Each row has its own skull, mouth, folds, parting and resting expression.
PARISH = [Cut("Preacher", 54, -6, -4, 9, .74, -2, "silver", "trim")]
HALL = [Cut("Vestibule", 51, 7, 4, -4, .72, 1, "crop", "brush"),
        Cut("Landing", 31, -3, -4, 5, .98, -3, "part")]
CITY = [
    Cut("Host", 73, 6, 4, 6, .68, -5, "tufts", "full"),
    Cut("Professor", 78, -9, -6, 12, .80, 4, "wings", "point", "round"),
    Cut("Sleeper", 68, 4, 6, -3, .65, 0, "rough", "full"),
    Cut("Listener", 71, -6, -4, 3, .94, 6, "silver", "pencil"),
    Cut("Conductor", 69, 7, 1, 7, .86, -4, "wings", "trim"),
    Cut("Tailor", 76, -5, -2, -4, .69, 3, "tufts", "point", "square"),
    Cut("Relief", 65, 0, 6, 8, .70, -1, "sweep", "brush"),
    Cut("Captain", 59, 8, 2, 11, .68, -4, "silver", "full"),
    Cut("Deckhand", 24, -4, -1, -5, 1., 2, "waves"),
    Cut("Winch", 46, 5, -3, 5, .75, -2, "crop", "brush"),
    Cut("Lookout", 37, -6, -4, 9, .91, 4, "part", "pencil"),
    Cut("Docker", 41, 10, 5, -6, .77, -4, "rough", "trim"),
    Cut("Delivery", 48, 1, 3, 6, .71, 1, "sweep", "walrus"),
    Cut("Preparation", 30, -7, -5, 4, .87, -2, "crop"),
    Cut("Retort", 56, 7, 5, -3, .68, 0, "silver", "brush", "square"),
    Cut("Cellar", 63, -3, 1, 10, .72, 2, "rough", "point"),
    Cut("Knit", 58, 3, 6, -4, .81, 5, "silver", "brush", "round"),
    Cut("Counter", 38, -5, -6, 7, .72, -4, "crop", "pencil"),
    Cut("Broom", 64, -7, -5, 8, .75, 5, "wings", "walrus"),
    Cut("Shovel", 35, 6, 4, -5, .87, -2, "rough", "trim"),
    Cut("Machinist", 53, 4, -4, 7, .68, -3, "crop", "walrus"),
    Cut("Carrier", 40, -2, 1, 2, .90, 3, "part", "trim"),
    Cut("Tenant", 47, 4, 6, -5, .81, -1, "tufts", "pencil"),
    Cut("Leash", 29, -4, 2, -3, .96, 4, "waves", "trim"),
    Cut("Bench", 60, 6, 0, 7, .75, 3, "silver", "brush", "square"),
    Cut("Fair0", 57, 7, 6, 3, .84, 5, "sweep", "walrus"),
    Cut("Fair1", 33, -2, -4, 9, .81, 1, "waves", "pencil"),
    Cut("Fair2", 46, -5, 0, 4, .72, -1, "part", "", "round"),
    Cut("Fair3", 39, 4, 2, -4, .88, -4, "rough", "full"),
    Cut("Motel0", 41, -8, -4, 10, .75, -2, "sweep", "point"),
    Cut("Motel1", 34, 7, 3, -3, .95, 3, "crop"),
    Cut("Motel2", 55, -4, 1, 6, .79, 2, "tufts", "pencil", "square"),
    Cut("Motel3", 26, -3, 0, -2, .89, -3, "waves", "brush"),
    Cut("Duty0", 21, 3, -3, -4, .93, -2, "crop"),
    Cut("Duty1", 39, 8, 3, 6, .74, -4, "part", "brush"),
    Cut("Duty2", 26, -6, -4, 7, .86, 0, "crop"),
    Cut("Duty3", 31, 1, 4, -3, .88, 3, "sweep"),
    Cut("Duty4", 44, 5, -1, 8, .68, -1, "crop", "pencil"),
    Cut("Duty5", 23, -1, 1, 1, .97, -4, "waves"),
    Cut("Transit0", 48, 4, 5, 1, .85, 3, "part"),
    Cut("Transit1", 52, -5, -3, 8, .80, -2, "silver", "brush"),
    Cut("Trade0", 36, -3, 2, 1, .89, -1, "crop", "brush"),
    Cut("Trade1", 43, 5, -2, 6, .76, 2, "sweep"),
    Cut("Trade2", 30, -5, -3, -2, .93, 4, "part", "trim"),
    Cut("Trade3", 52, 8, 3, 8, .71, -3, "rough", "pencil"),
]

THEATRE = [
    Cut("Playbill", 57, -4, -4, 8, .74, 3, "wings", "pencil", "round"),
    Cut("Sleeves", 27, 3, 4, -5, 1, -1, "waves"),
    Cut("Bravo", 46, 7, 1, 7, .81, -4, "part", "brush"),
    Cut("BalconySeat", 35, -5, 2, -2, .89, 4, "sweep"),
    Cut("OperaGlass", 62, 2, 6, 2, .72, 2, "silver", "", "square"),
    Cut("Gallery", 40, -6, -3, 10, .88, -2, "brushback", "trim"),
    Cut("Usual", 68, -5, -2, 2, .73, 5, "tufts", "walrus"),
    Cut("Cuff", 31, 6, -2, -3, .95, 1, "crop"),
    Cut("Critic", 54, -2, -5, 9, .67, -4, "recede", "point", "square"),
    Cut("Interval", 43, 4, 5, 4, .8, 4, "rough", "pencil"),
    Cut("FrontRow", 24, -3, -1, -4, .98, 3, "part"),
    Cut("Exit", 51, 5, 1, -2, .7, -3, "recede", "full"),
    Cut("Velvet", 37, -4, -4, 7, .9, 5, "brushback", "", "round"),
]
PARISH += [
    Cut("Psalter", 70, -7, -6, 8, .72, 2, "wings", "point"),
    Cut("Pew", 32, 4, 2, -2, .91, -3, "crop"),
    Cut("Sext", 59, 4, 6, 3, .7, 0, "silver", "brush", "square"),
    Cut("Hymnal", 45, -4, -1, 7, .86, 4, "part"),
    Cut("Kneeler", 65, 4, 1, -5, .76, -2, "silver", "trim"),
    Cut("Vesper", 28, -2, -4, 4, .97, 0, "waves", "", "round"),
    Cut("Sabbath", 52, 1, -3, 11, .75, -5, "brushback", "full"),
    Cut("Matins", 74, 1, 3, -4, .68, 5, "tufts"),
]
NEIGHBOURS = [
    Cut("Ash", 61, -4, -3, 9, .68, -3, "wings", "pencil"),
    Cut("Filter", 26, 0, -2, -5, .95, 2, "crop"),
    Cut("Smoke", 48, 6, 4, 2, .79, -4, "recede"),
    Cut("Ember", 38, -6, -4, 7, .8, 4, "rough", "trim"),
    Cut("Linen", 54, 3, -3, 5, .81, 4, "part", "brush", "round"),
    Cut("Geranium", 67, -3, 3, -2, .84, 2, "silver"),
    Cut("Bargain", 35, -5, -3, 10, .72, -3, "brushback", "pencil"),
    Cut("Window", 51, 4, 5, -3, .85, 5, "sweep", "", "square"),
    Cut("Browser", 29, -4, 2, 1, .96, 1, "waves", "trim"),
    Cut("ChairBack", 42, 7, 2, 6, .76, -5, "rough", "brush"),
    Cut("ChairFeet", 32, -6, -4, -3, .94, 3, "sweep"),
    Cut("TableEnd", 47, 1, 5, 2, .72, 1, "recede", "full"),
    Cut("Roll", 57, -5, -4, 8, .69, 5, "silver", "walrus"),
    Cut("Fringe", 23, 3, 2, -6, .99, -2, "crop"),
    Cut("Torque", 51, 6, -1, 5, .66, -3, "bald", "walrus"),
    Cut("Rag", 39, -6, -2, 9, .92, 2, "part", "", "square"),
    Cut("Tin", 62, -6, -6, 3, .74, 4, "tufts", "trim"),
    Cut("Tide", 54, -2, 1, 11, .79, 1, "silver"),
    Cut("Crate", 36, 4, 4, -4, .87, 3, "rough", "full"),
    Cut("Joiner", 66, -3, -2, 6, .71, -4, "wings", "", "round"),
]

# Leave the neck socket and chin height alone. Move the crown, eyes and
# temples together, including every delta frame and the hat contact patch.
def fit(obj, hat=False):
    def move(p):
        q = p + obj.location
        q.x *= .91 if hat else .89
        q.y *= .94
        if "EarFlap" in obj.name:
            q.x *= .94
            q.z += .029
        q.z = 1.465 + .897 * (q.z - 1.465)
        return q - obj.location
    for v in obj.data.vertices:
        v.co = move(v.co)
    if obj.data.shape_keys:
        for key in obj.data.shape_keys.key_blocks:
            for p in key.data:
                p.co = move(p.co)
    obj.data.update()


def head(builder, cut):
    rows = []
    bell = sculpt._bell
    f = FACES[cut.name]
    widths = CONTOURS[f.contour]
    for z, rx, ry, cy in ((1465, 40, 51, -26), (1486, 58, 65, -24), (1512, 76, 76, -21),
                          (1541, 89, 85, -18), (1570, 97, 91, -15), (1598, 100, 94, -12),
                          (1625, 99, 95, -10), (1654, 98, 93, -7), (1684, 92, 86, -4),
                          (1710, 73, 68, 0), (1728, 44, 42, 2), (1735, 6, 6, 3)):
        if len(rows) < len(widths):
            rx = widths[len(rows)]
        jaw = cut.jaw * bell(z, 1504, 40)
        cheeks = cut.cheek * bell(z, 1562, 34)
        rows.append((z, rx+jaw+cheeks, ry+.57*jaw+.35*cheeks, cy))

    skin_count = 0

    def features(src, keys):
        nonlocal skin_count
        skin_count = len(src)
        out = []
        # Leave the skull seam and the crown intact. Remap each feature
        # between fixed outer anchors, with the same lid travel at closure.
        for i, point in enumerate(src):
            x, y, z = (a*1000 for a in point)
            a, side = abs(x), 1 if x >= 0 else -1
            if i >= len(src)-2*len(rows) or z > 1654:
                out.append(Vector(point))
                continue

            # Socket contact stays at the centre of the upper lip.
            y += 14*bell(a, 0, 31)*bell(z, 1537, 18)
            y -= 28*bell(a, 0, 52)*bell(z, 1533, 53)
            y -= (12+f.chin)*bell(a, 0, 39)*bell(z, 1495, 24)
            y -= 6*bell(a, 31, 17)*bell(z, 1526, 24)
            y -= (4-cut.cheek*.4)*bell(a, 57, 18)*bell(z, 1587, 14)
            y -= cut.cheek*1.35*bell(a, 48, 18)*bell(z, 1547, 24)
            if f.contour in ("long", "hollow", "diamond"):
                y += 4*bell(a, 51, 16)*bell(z, 1540, 27)
            dz = 7*bell(a, 0, 47)*bell(z, 1537, 28)
            # Upper and lower lip loops and their corners move together.
            lip = min(1., max(0., (z-1509)/15), max(0., (1559-z)/10))
            edge = min(a/29, max(0., (55-a)/26))
            x += side*(f.mouth-29)*lip*edge
            dz += lip*(edge**1.6*(f.corner+side*f.bend*.38)
                       + (z-1537)*(f.lip-1)*max(0., 1-(a/29)**2))
            y += lip*edge*(f.mouth-29)*.24
            y += (4-f.lip*2)*bell(a, 0, 25)*lip

            # Move alae independently from the dorsum and nose tip.
            nose = bell(z, 1567, 17)
            x += side*(f.ala-15)*min(a/15, max(0., (41-a)/26))*nose
            x += f.bend*bell(a, 0, 18)*bell(z, 1577, 22)
            dz += f.tip*bell(a, 0, 15)*bell(z, 1566, 12)
            # Round the tip across three columns and vary the sidewall
            # separately, so broad and short noses don't end in a spike.
            y -= cut.bridge*.82*bell(a, 0, 13)*bell(z, 1576, 25)
            y += 4*bell(a, 0, 5)*bell(z, 1565, 6)
            y -= (6+.4*(f.ala-15))*bell(a, 8, 6)*bell(z, 1567, 9)
            y -= 5*bell(a, 13, 9)*bell(z, 1581, 16)
            y -= (f.ala-15)*bell(a, 13, 8)*bell(z, 1566, 9)
            y += .63*f.tip*bell(a, 0, 10)*bell(z, 1583, 13)

            socket = min(1., max(0., (z-1585)/15), max(0., (1654-z)/21))
            if socket and a < 75:
                u = (a-37.5)/16.5
                t = min(1., a/21, (75-a)/21)
                slope = max(-1., min(1., u))
                dx = (f.eye-37.5+(f.span-16.5)*slope)*t*socket
                x += side*dx
                y += dx*a/95
                y += (f.brow-3)*1.7*bell(a, 36, 18)*bell(z, 1611, 13)
                dz += (f.level+(.78*f.tilt+1.3)*slope+side*f.bend*.27)*t*socket
                if 1600 < z < 1624 and 20 < a < 55:
                    # Rounder openings on the relaxed, wide-eyed faces.
                    # The flatter lower lid and hood on the others change
                    # the outline without leaving a gap during a blink.
                    round_eye = f.contour in ("round", "oval", "taper") or cut.name == "Landing"
                    aperture = cut.lid*(1+.08*f.tilt*u)
                    if round_eye:
                        aperture *= 1+.29*(1-u*u)
                    elif f.brow > 4:
                        aperture *= .95+.33*u*u
                    dz += (z-1612+1.3*u)*(aperture-1)
                    keys["Face.Blink"][i].z *= aperture
            out.append(Vector((x, y, z+dz))*.001)
        return out

    def details(append, front, ribbon, scalp):
        grey = cut.age >= 60
        pigment = 8 if grey else 4 if cut.hair in ("silver", "sweep") else 3
        for side in (-1, 1):
            temple = (rows[5][1]-100)*.001
            ear = .034+.0006*cut.brow
            append(*base.make_ellipsoid((side*(.096+temple), -.004, 1.592), (.018, .020, ear), 10, 6), 10)
            ribbon([((side*(x+temple-.002), y, z), r) for x,y,z,r in (
                (.105,-.018,1.565,.001), (.111,-.022,1.59,.004), (.108,-.02,1.61,.002))], 9)

            def line(samples, colour, motion=None, s=side):
                ribbon([(front(s*x*.001,z*.001,r*.00068), r*.001) for x,z,r in samples], colour, motion)

            def brow(name, p):
                if name == "Face.Raise":
                    return Vector((0, 0, .004))
                return Vector((0, 0, -.003 if p.x > 0 else .003)) if name == "Face.Frown" else Vector()

            eye, span = f.eye, f.span
            h = 1631+f.level+side*f.bend*.55
            r = f.brow
            arch = cut.brow > 1 or f.contour in ("oval", "taper")
            peak = h+f.tilt+4+cut.brow*.4
            line([(eye-span-5,h+cut.brow,r*.42), (eye-span*.56,h+cut.brow+3,r),
                  (eye,peak+2 if arch else (peak+h+cut.brow+3)*.5,r*.94),
                  (eye+span*.52,peak,r*.78), (eye+span+7,h+f.tilt-2,.45)],
                 4 if grey or r < 4 else 3, brow)
            if cut.age >= 36:
                line([(eye-span, h-29,.28), (eye-2,h-33,1.5), (eye+span*.7,h-33+f.tilt,1),
                      (eye+span+2,h-29+f.tilt,.24)], 9)
                line([(f.ala+11,1560,.2), (f.mouth+6,1550,.68), (f.mouth+11,1532,.23)], 9)
            if cut.age >= 54:
                line([(eye-span,h-34,.3), (eye,h-38,1), (eye+span,h-36+f.tilt,.15)], 9)
                line([(eye+span+1,h-18+f.tilt,.2), (64,h-21,.7), (72,h-25,.15)], 9)
                line([(1,1650,.5), (22,1652,.65), (42,1651,.13)], 9)
            if grey:
                line([(1,1659,.49), (23,1660,.58), (39,1658,.17)], 9)
                line([(51,1548,.25), (54,1534,.84), (53,1520,.15)], 9)
            if cut.beard:
                def lip(name, p):
                    return Vector((0, -.002 if name == "Face.Round" else 0,
                                   .001 if name in ("Face.Open", "Face.Wide") else 0))
                r = {"walrus": 7, "brush": 5.6, "pencil": 2.5}.get(cut.beard, 4.3)
                end = 1533 if cut.beard == "walrus" else 1544
                w = f.mouth
                line([(1,1556,r*.52), (w*.38,1557,r), (w*.77,1554+f.corner*.5,r*.93),
                      (w+2,1550+f.corner,r*.74), (w+8,end+f.corner,r*.22)], pigment, lip)
            if cut.beard in ("full", "trim", "point"):
                # Overlapping tapered locks follow the skin from cheek to jaw.
                # Length and fullness vary independently at the chin and sides.
                full = cut.beard == "full"
                bushy = cut.name in ("Sleeper", "Captain")
                cropped = cut.name in ("Preacher", "Docker", "Leash")
                fork = cut.name == "Professor"
                n = 6 if cut.beard == "point" else 17
                for k in range(n):
                    x = (k+.47)*.0049*min(1., rows[3][1]/89)
                    t = x/.083
                    top = 1.519-.013*math.sin(t*math.pi)+.080*t**3
                    top += (.025 if bushy else .008 if cropped else .002)*bell(t,.62,.31)
                    if cut.name in ("Host", "Fair3", "Shovel", "TableEnd", "Browser"):
                        top += .013*bell(t,.46,.25)
                    bottom = 1.469+.009*t+.068*t**2
                    radius = (.010 if full else .007)*(.91+.09*math.cos(k*2.4))
                    depth = .015 if full else .007
                    length = (.035 if fork else .032 if bushy else .012 if full else .006)*max(.08,1-t*1.6)
                    if cut.name in ("Sleeper", "Sabbath"):
                        length = .022*(1-t**2)
                    if cut.name == "Psalter":
                        length = .023*max(.1, 1-t*2.5)
                    width = 1.05 if fork else .98 if f.contour in ("pear", "block") else .89
                    a = front(side*x, top, -.001)
                    b = front(side*x*.97, bottom*.40+top*.60, radius*.48)
                    c = front(side*x*.91, bottom, depth*(1-t*.7))
                    tip = c+Vector((side*(.012 if fork else -.002),.006,-length*(.94+.15*math.cos(k))))
                    tip.x *= width
                    strand = [(a,.0015),(b,radius),(c,radius*1.1),(tip,.001)]
                    if cut in THEATRE or cut in NEIGHBOURS or cut in PARISH[1:]:
                        # Follow the convex chin between the lip and the jaw.
                        # A straight strand cuts back through the skin here.
                        if t < .43:
                            root = front(side*x*.99, top*.82+bottom*.18, radius*.33)
                            strand.insert(1, (root, radius*.66))
                    ribbon(strand, 4 if grey and k%11 == 1 and not fork else pigment)
            if cut.glasses:
                power = .60 if cut.glasses == "square" else 1.
                def edge(t, power=power):
                    return math.copysign(abs(t)**power, t)
                rim = [((side*(.039+.031*edge(math.cos(t))), -.123+.008*math.cos(t),
                         1.609+.024*edge(math.sin(t))), .0023) for t in (j*math.tau/24 for j in range(25))]
                ribbon(rim, 2)
                ribbon([((side*.070,-.115,1.614),.002), ((side*.098,-.080,1.615),.0023),
                        ((side*(.109+temple),-.005,1.614),.002), ((side*(.106+temple),.012,1.586),.0015)], 2)
        if cut.glasses:
            ribbon([((-.010,-.130,1.613),.002), ((0,-.137,1.618),.002), ((.010,-.130,1.613),.002)], 2)
        hair(cut, append, ribbon, scalp, pigment)

    obj = portrait(builder, rows, features, details)
    # Replace the standard flat brow under the raised, individually fitted one.
    chart = obj.data.uv_layers.active.data
    for loop in obj.data.loops:
        if loop.vertex_index < skin_count and abs(chart[loop.index].uv.x-swatch(4)[0]) < .0001:
            chart[loop.index].uv = swatch(10)
    fit(obj)
    if cut.name.startswith(("Duty", "Trade")):
        # Orthogonal identity channels shared by the skin and its trim.
        # Keep both rims of each eye together and pin the oral socket.
        angular = obj.shape_key_add(name="Identity.Angular", from_mix=False)
        full = obj.shape_key_add(name="Identity.Full", from_mix=False)
        for v, jaw, cheek in zip(obj.data.vertices, angular.data, full.data, strict=True):
            q = v.co+obj.location
            x, y, z = q*1000
            side = 1 if x >= 0 else -1
            a = abs(x)
            mask = worker.cuts.fade((-y-20)/36)
            chin = bell(z, 1499, 42)
            lips = bell(z, 1536, 18)*min(1., a/26)*mask
            eye = min(1., a/22)*bell(a, 33, 35)*bell(z, 1597, 25)*mask
            nose = bell(x, 0, 13)*bell(z, 1561, 17)*mask
            jaw.co.x -= .001*side*(.114*chin*a+4*lips)
            jaw.co.y -= .001*(chin*10*bell(x, 0, 32)*mask+9*nose)
            jaw.co.z -= .001*(3*nose+2*lips+eye*(a-33)*.14)
            cheek.co.x += .001*side*(.076*bell(z, 1533, 44)*a+6*eye)
            cheek.co.y -= .008*mask*bell(a, 43, 26)*bell(z, 1552, 29)
            cheek.co.z += .001*(3*lips-5*eye)
    obj.name = obj.data.name = cut.name
    count = sum(len(f.vertices)-2 for f in obj.data.polygons)
    heights = [(p.co + obj.location).z for p in obj.data.vertices]
    if count > 7100 or max(heights)-min(heights) > .290 or obj.data.validate():
        raise ValueError((obj.name, count, min(heights), max(heights)))
    return obj


def hair(cut, append, ribbon, scalp, pigment):
    f = FACES[cut.name]
    parting = -.46 if f.bend >= 0 else .46
    sparse = cut.hair in ("tufts", "wings", "bald")
    wave = cut.hair in ("waves", "rough")
    swept = cut.hair in ("part", "sweep", "silver", "brushback", "recede")
    def edge(a):
        temple = worker.cuts.fade((abs(a)-.61)/.7)
        nape = worker.cuts.fade((abs(a)-1.55)/.9)
        crest = {"crop": 1.691, "part": 1.673, "sweep": 1.681, "silver": 1.696,
                 "waves": 1.664, "rough": 1.676}.get(cut.hair, 1.686)
        front = math.exp(-(abs(a)/1.09)**4)
        high = .048*front if sparse else 0
        if cut.hair == "bald":
            high = .046*math.exp(-(abs(a)/1.38)**6)
        if cut.hair == "recede":
            # Expose the temples without leaving an isolated central tuft.
            centre = {"Critic": -.28, "Exit": .19, "TableEnd": -.17}.get(cut.name, 0)
            ridge = .009 if cut.name in ("Smoke", "TableEnd") else .022
            high += front*(ridge+.015*sculpt._bell(abs(a-centre), .72, .35)
                           -.012*sculpt._bell(a-centre, 0, .46))
        elif cut.hair == "brushback":
            high -= .014*front*sculpt._bell(a, 0, .43)
        elif cut.hair == "part":
            high += front*(.023*sculpt._bell(a, parting, .18)+parting*.024*math.sin(3*a))
        elif cut.hair == "sweep":
            high += front*(.012*math.sin(3*a)+.008*math.sin(5*a))
        elif cut.hair == "silver":
            high -= front*.015*sculpt._bell(a, 0, .28)
        elif wave:
            high += front*.008*math.cos(7*a)
        if not sparse:
            high += front*(.0015*f.tip+.0014*f.bend*math.sin(5*a))
        return crest-.092*temple-.054*nape+high+.004*math.sin(4*a)+.002*math.cos(10*a)
    def lock(a, t, inset):
        h = min(1.735, edge(a)+(1.735-edge(a))*t)
        p = scalp(a, h, inset)
        p.z += (.009 if wave else .004)*t**3
        return p
    points, faces = [], []
    n = 36
    for j in range(10):
        for k in range(n):
            a = math.tau*(k/n-.5)
            points.append(lock(a, j/9, .0035 if j else -.001))
            if j:
                i = (j-1)*n+k
                q = (j-1)*n+(k+1)%n
                faces.append((i,q,q+n,i+n))
    faces.append(tuple(range(n*9,n*10)))
    append(points, faces, 4 if pigment == 8 else pigment)
    locks = 28 if f.brow >= 4 else 32
    for j in range(locks):
        a = -math.pi+j*math.tau/locks
        if sparse and abs(a) < (1.08 if cut.hair == "bald" else .79):
            continue
        drift = (.74 if swept else .22) * (1 if a > parting else -1)
        if cut.hair == "sweep":
            drift = -.81 if f.bend < 0 else .81
        if cut.hair == "brushback":
            drift = .22*math.sin(2*a)
        if cut.hair == "recede":
            drift = .11*f.bend
        if cut.hair == "crop":
            drift = f.bend*.067
        if wave:
            drift += .18*math.sin(5*a+f.tilt)
        width = .008 if wave or cut.hair == "wings" else .003 if cut.hair == "crop" else .0055
        strand = []
        for t, r in ((0,.0006),(.23,width),(.61,width*.92),(.93,.001)):
            p = lock(a+drift*t, t, .004+.002*math.sin(t*math.pi))
            p.z += (.008*math.cos(5*a)-.011)*(1-t)**3 if wave else 0
            if cut.hair == "brushback":
                p.z += .012*math.sin(t*math.pi)*sculpt._bell(a, 0, 1.2)
                r *= 1.23
            strand.append((p,r))
        tint = 8 if cut.hair == "silver" and 1.06 < abs(a) < 1.91 and j%2 else pigment
        ribbon(strand, tint if j%3 else 4)


class Tailor(CounterWorker):
    def headwear(self, outfit):
        if outfit != "warm":
            return super().headwear(outfit)
        self.add("CLO_Hat_warmCrown", base.make_vertical_shell((
            (1.659,.110,.112,-.002),(1.681,.117,.116,-.004),(1.724,.119,.116,-.004),
            (1.750,.112,.107,-.002),(1.764,.086,.084,0),(1.768,.04,.052,0)), 20), "head", "cap_warm")
        self.add("CLO_Hat_warmFrontFold", base.make_vertical_shell((
            (1.652,.094,.018,-.119),(1.659,.108,.021,-.119),(1.711,.109,.022,-.111),
            (1.722,.094,.02,-.108)), 20), "head", "trim")
        for side, sign in (("L",1),("R",-1)):
            points, faces = base.make_vertical_shell((
                (1.515,.014,.028,0),(1.523,.024,.054,-.002),(1.553,.026,.069,-.004),
                (1.618,.024,.075,-.004),(1.652,.022,.068,-.004),(1.665,.014,.055,0)), 16)
            for q in points:
                q.x += sign*.116
            self.add("CLO_Hat_warmEarFlap."+side,(points,faces),"head","cap_warm")

    # Matching rings let every sleeve use the same continuous shoulder seam.
    def arm(self, name, side, radii, color, role="clothing", sides=12):
        return super().arm(name, side, radii, color, role, 14)

    def trunk(self, name, rows, color, role="clothing", sides=20):
        return super().trunk(name, rows, color, role, 24 if name.endswith("Body") else sides)


def fittings(builder, shells):
    # Front closures and bib straps follow the finished shell, including its
    # raised sternum. Short spans keep the line continuous during a chest bend.
    for style in ("coat", "overshirt", "cardigan", "apron"):
        apron = style == "apron"
        prefix = "CLO_Outer_" + ("work" if apron else style)
        shell = shells[prefix+"Body"]
        surface = BVHTree.FromPolygons([v.co+shell.location for v in shell.data.vertices],
                                       [tuple(p.vertices) for p in shell.data.polygons])
        builder.item("apron.work" if apron else "outerwear."+style)
        hem = {"coat": .675, "overshirt": .94, "cardigan": .948, "apron": 1.301}[style]
        for side, sign in (("L",1),("R",-1)):
            points = []
            for i in range(25):
                z = hem+(1.405-hem)*i/24
                t = worker.cuts.fade((z-1.22)/.185)
                x = sign*(.013+(.055 if style=="cardigan" else .001)*t)
                if apron:
                    x = sign*(.093-.021*i/24)
                hit = surface.ray_cast((x,-.42,z),(0,1,0))[0]
                if hit is None:
                    raise ValueError((style,side,z))
                points.append((x,hit.y-.005,z))
            if apron:
                points += [(sign*x,y,z) for x,y,z in (
                    (.067,-.097,1.433),(.067,-.061,1.451),(.069,-.002,1.458),
                    (.072,.069,1.445),(.084,.106,1.410),(.103,.126,1.346),(.11,.14,1.282))]
            name = "CLO_ApronStrap." if apron else prefix+"FrontBinding."
            if name+side in bpy.data.objects:
                bpy.data.objects[name+side].name = "Original"+name+side
            obj = builder.add(name+side, worker.tube(points,[.009 if apron else .006]*len(points),8,.54),
                              "chest", "apron" if apron else "seam")
            builder.weights(obj,[builder.trunk_weight(v.co.z+obj.location.z) for v in obj.data.vertices])


def kit(builder, transit):
    styles = ("work", "warm", "cardigan", "overshirt", "coat") if transit else ("work",)
    for style in styles:
        builder.item("outerwear."+style)
        builder.outer(style)
    if transit:
        for style in ("work", "warm", "everyday"):
            builder.item("shirt."+style)
            builder.shirt(style)
        builder.transit_uniform([])
    body.tailor_clothes(builder)
    builder.result.parts[:] = [p for p in builder.result.parts if p.obj.name.endswith("Body")
                              or p.obj.name.startswith(("CLO_Hat_", "CLO_Outer_transitTie",
                                  "CLO_Outer_transitLapel", "CLO_Outer_transitPocket", "CLO_Outer_overshirtPocket"))]
    shells = {p.obj.name:p.obj for p in builder.result.parts if p.obj.name.endswith("Body")}
    for name in shells:
        builder.sew(name[:-4])
    if transit:
        fittings(builder, shells)
    for style in ("work", "everyday", "warm"):
        builder.item("headwear."+style)
        builder.headwear(style)
    for part in builder.result.parts:
        if part.obj.name.startswith("CLO_Hat_"):
            fit(part.obj, True)
        if "Tie" in part.obj.name or "Lapel" in part.obj.name or "Pocket" in part.obj.name:
            for vertex in part.obj.data.vertices:
                pos = vertex.co+part.obj.location
                if "Tie" in part.obj.name:
                    vertex.co.y -= .007+.013*sculpt._bell(pos.z, 1.36, .055)
                elif "Pocket" in part.obj.name:
                    vertex.co.y -= .012
                else:
                    vertex.co.y -= .013
        if part.obj.name.endswith("Body"):
            for vertex in part.obj.data.vertices:
                pos = vertex.co+part.obj.location
                if .88 < pos.z < 1.05:
                    vertex.co.x *= 1+.045*worker.cuts.fade((1.05-pos.z)/.09)
        builder.uv(part)
    builder.garment_shapes(*(p.obj for p in builder.result.parts))
    builder.active_item = None


def generate(label, cuts):
    builder = Tailor()
    builder.begin(label)
    if label in ("PortraitWardrobe", "HallPortraits"):
        kit(builder, label == "PortraitWardrobe")
    for cut in cuts:
        head(builder, cut)
    result = builder.result
    base.npc_joint_surfaces.correct_continuous(result)
    if "--validate-only" not in sys.argv:
        worker.export_model(ROOT/"Assets/Resources/City"/(label+".fbx"), result)
    print(label, len(cuts), "portraits", len(result.parts), "skins")


if __name__ == "__main__":
    # One wardrobe shared between the street, pews and auditorium.
    all_cuts = CITY + NEIGHBOURS + THEATRE + PARISH + HALL
    if len(all_cuts) != len(FACES) or {c.name for c in all_cuts} != set(FACES):
        raise ValueError("Missing or duplicate portrait")
    generate("PortraitWardrobe", [])
    generate("TheatrePortraits", THEATRE)
    generate("ParishPortrait", PARISH)
    generate("HallPortraits", HALL)
    generate("CityPortraits", CITY + NEIGHBOURS)
