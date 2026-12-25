"""The theatre's resident. One tailored skin on the shared NpcHumanV2 rest rig."""
import argparse
import importlib.util
import hashlib
import json
import math
from pathlib import Path
import sys

import bpy
from mathutils import Vector

sys.dont_write_bytecode = True
spec = importlib.util.spec_from_file_location("worker", Path(__file__).with_name("build-default-npc-3d-model.py"))
worker = importlib.util.module_from_spec(spec)
sys.modules[spec.name] = worker
spec.loader.exec_module(worker)
base = worker.base
builder = worker.WorkerBuilder()
palette = {}
points, faces, weights, colors = [], [], [], []
eyes, pupils, lips, lower, brows, cheeks, whiskers, tuft = ([] for _ in range(8))
skin, rose, hair, ink = "D6A17F", "B97862", "392720", "211B21"
violet, fold, lilac = "80499E", "59336E", "AD79BE"
denim, fade, rubber, metal = "33476A", "75879B", "DDCFB5", "BB9961"


def piece(geometry, shade, bone):
    vertices, polygons = worker.outward(geometry)
    offset = len(points)
    points.extend(vertices)
    faces.extend(tuple(offset + i for i in f) for f in polygons)
    colors.extend([palette.setdefault(shade, len(palette))] * len(vertices))
    for p in vertices:
        weights.append(bone(p) if callable(bone) else {bone: 1})
    return range(offset, len(points))


def oval(c, r, shade, bone="head", sides=10):
    return piece(base.make_ellipsoid(c, r, sides, 6), shade, bone)


def line(path, radii, shade, bone="head", depth=1, sides=8):
    if isinstance(radii, float):
        radii = [radii] * len(path)
    return piece(worker.tube(path, radii, sides, depth), shade, bone)


def shells(rows, color, bone):
    piece(base.make_vertical_shell(rows, 16), color, bone)


def finish(name, rigid=False):
    obj = builder.add(name, (points, faces), "root" if rigid else "pelvis", "white", smooth=False)
    if not rigid:
        builder.weights(obj, weights)
    mesh = obj.data
    uv = mesh.uv_layers.new(name="Weave")
    for i, loop in enumerate(mesh.loops):
        j = loop.vertex_index
        tile = colors[j]
        x, y, z = points[j]
        uv.data[i].uv = ((tile % 8 + .5 + .39 * math.sin(19*x + 13*y))/8,
                         (tile // 8 + .5 + .39 * math.sin(24*z + 11*y))/8)
    points.clear()
    faces.clear()
    weights.clear()
    colors.clear()
    return obj


def portrait():
    shells([(1.468,.037,.043,-.053),(1.49,.063,.067,-.041),(1.54,.084,.084,-.028),
            (1.578,.098,.092,-.023),(1.61,.096,.092,-.022),(1.665,.096,.099,-.021),
            (1.709,.075,.076,-.017),(1.731,.042,.05,-.015)], skin, "head")
    shells([(1.455,.023,.029,-.069),(1.467,.046,.051,-.058),(1.487,.067,.069,-.043),
            (1.517,.078,.08,-.026)], "52362B", "head")
    # Tuck the front of the crown behind the forehead. The part and
    # temple curls define the hairline, leaving the brows clear.
    crown = oval((0,-.011,1.664),(.11,.116,.089),hair, sides=16)
    for i in crown:
        p = points[i]
        if p.y < -.04 and p.z < 1.67:
            p.y += .025 * min(1.,(-p.y-.04)/.045)
    line([(.018,-.115,1.692),(.008,-.124,1.677),(-.011,-.128,1.669),
          (-.037,-.123,1.669),(-.055,-.111,1.664),(-.066,-.095,1.652),
          (-.065,-.087,1.642)],[.008,.012,.012,.009,.006,.004,.0006],hair)
    oval((0,.042,1.603),(.103,.063,.092),hair)
    for s in (-1,1):
        oval((s*.099,-.008,1.559),(.016,.017,.032),skin)
        oval((s*.106,-.019,1.558),(.009,.009,.019),rose)
        oval((s*.079,-.026,1.522),(.011,.034,.034),"56392D")
        line([(s*.095,-.041,1.585),(s*.087,-.045,1.535),(s*.067,-.077,1.499),
              (s*.028,-.095,1.478)],[.009,.009,.012,.014],hair)
        # Raised waves part off centre, curl back over the ear and taper into the nape.
        for j in range(7):
            t = j/6
            h = .008*math.sin(2.7*j + s)
            y = -.106 + .139*t
            line([(.015,y,1.683-.024*t),(s*.045,y-.008,1.729+h-.02*t),
                  (s*.083,y+.004,1.716+h-.029*t),(s*(.112+.008*t),y+.01,1.675+h-.06*t),
                  (s*.128,y+.027,1.66-.093*t),(s*.144,y+.046,1.679-.142*t)],
                 [.014,.027,.03,.023,.014,.001],["483128",hair,"55392B","302121"][j%4])
        for j in range(5):
            # Lighter waves wrap the brow, overhang the temples and turn up at the tips.
            x = .008*j
            y = -.134 + .007*j
            line([(.012,y+.009,1.686), (s*.042,y,1.719-.003*j),
                  (s*.077,y,1.731-.004*j),(s*(.102+x),y+.017,1.69-.009*j),
                  (s*(.117+x),y+.033,1.654-.009*j),(s*(.103+x),y+.055,1.63-.014*j),
                  (s*(.138+x),y+.082,1.64-.014*j)],
                 [.005,.011,.017,.014,.012,.01,.001],["523728",hair,"422D22","54382A",hair][j],depth=1.4)
        for j in range(3):
            y = -.06+.04*j
            line([(s*.098,y,1.665),(s*.113,y+.012,1.615),(s*.104,y+.035,1.563),
                  (s*.119,y+.05,1.544)],[.018,.019,.012,.001],hair)
        x = s*.04
        first = len(points)
        eyes.extend(oval((x,-.109,1.603),(.022,.008,.0095),"F2DCC0"))
        eyes.extend(oval((x,-.115,1.604),(.008,.003,.008),"40291E"))
        eyes.extend(oval((x-.002,-.118,1.606),(.002,.001,.002),"FFF3D3"))
        pupils.extend(range(first,len(points)))
        eyes.extend(line([(s*.019,-.114,1.603),(x,-.117,1.612),(s*.062,-.107,1.604)],
                         [.001,.002,.001],hair))
        eyes.extend(line([(s*.019,-.114,1.602),(x,-.116,1.595),(s*.062,-.107,1.604)],
                         [.001,.0025,.001],rose))
        cheeks.extend(oval((s*.05,-.095,1.578),(.028,.012,.016),skin))
        brows.extend(line([(s*.013,-.123,1.634),(s*.038,-.119,1.636),(s*.061,-.104,1.634),
              (s*.075,-.094,1.628)],[.003,.005,.004,.001],hair))
        whiskers.extend(line([(s*.001,-.115,1.54),(s*.018,-.114,1.538),(s*.033,-.109,1.532),
              (s*.043,-.101,1.521)],[.003,.006,.005,.001],"684534"))
        oval((s*.015,-.128,1.558),(.01,.01,.007),rose)
    shells([(1.549,.009,.009,-.129),(1.561,.017,.02,-.131),(1.572,.014,.021,-.125),
            (1.621,.009,.013,-.111)],skin,"head")
    lower.extend(oval((0,-.11,1.517),(.022,.005,.004),rose))
    lips.extend(lower)
    lips.extend(line([(-.032,-.107,1.528),(-.016,-.114,1.521),(0,-.116,1.52),
                      (.016,-.114,1.521),(.032,-.107,1.528)],[.001,.002,.0025,.002,.001],"66362D"))
    tuft.extend(oval((0,-.111,1.497),(.018,.006,.008),"634133"))


def spectacles():
    for s in (-1,1):
        rim = [(s*x,-.141+.012*(x/.097)**2,1.603+z)
               for x,z in [(.009,.019),(.016,.025),(.067,.026),(.093,.024),(.089,-.011),
                           (.081,-.022),(.026,-.024),(.015,-.018),(.009,.019)]]
        line(rim,.0035,ink)
        line([rim[3],(s*.105,-.036,1.616),(s*.104,.002,1.591)],.003,ink)
        oval(rim[3],(.003,.004,.002),metal)
    line([(-.011,-.141,1.619),(0,-.144,1.622),(.011,-.141,1.619)],.0035,ink)


def articulation():
    # Store the inner mouth seam inside the actual upper lip. A narrow vowel
    # must uncover it immediately, even at partial weight under the duet smile.
    path = []
    for j in range(-8,9):
        x = .003*j
        edge = max(0,abs(x)-.016)
        y = -.115+.125*abs(x)+.31*edge
        z = 1.52+.0625*abs(x)+.375*edge
        path.extend(((x,y,z-.0004),(x,y,z+.0004)))
    panels = [(i,i+2,i+3,i+1) for i in range(0,len(path)-2,2)]
    mouth = piece(worker.cloth_panel((path,panels),.00035),"4B2523","head")
    enamel = oval((0,-.096,1.518),(.017,.001,.0015),rubber)
    return mouth,enamel


def expressions(obj, mouth, enamel):
    obj.shape_key_add(name="Basis")
    def shape(name):
        key = obj.shape_key_add(name="Face."+name,from_mix=False)
        key.value = 0.
        return key.data

    def position(i):
        return obj.data.vertices[i].co + obj.location

    blink = shape("Blink")
    for i in eyes:
        v = position(i)
        blink[i].co.z += (1.603-v.z)*.96
        if i in pupils:
            blink[i].co.y += .018
    raise_brow, quirk = shape("Raise"),shape("Frown")
    for i in brows:
        x = position(i).x
        arch = max(0,1-(abs(x)/.076)**2)
        raise_brow[i].co.z += .006*arch
        quirk[i].co.z += (.005 if x>0 else -.002)*arch

    for name,width,drop,projection in (("Open",.96,.012,0),("Round",.62,.009,.0035),
                                       ("Wide",1.16,.005,0),("Teeth",1.05,.006,0)):
        key = shape(name)
        for i in lips:
            x = position(i).x
            strength = max(0,1-(x/.033)**2)
            key[i].co.x += x*(width-1)
            key[i].co.z += (-drop if i in lower else .0014)*strength
            key[i].co.y -= projection*strength
        for i in mouth:
            v = position(i)
            key[i].co.x += v.x*(width-1)
            strength = max(0,1-(v.x/.033)**2)
            if (i-mouth.start)%2:
                key[i].co.z += .0014*strength
            else:
                # Close both corners while the centre follows the lower lip.
                t = abs(v.x)/.024
                key[i].co.z += (1.518-drop*strength-v.z)*(1-t**6)
            key[i].co.y -= projection*strength
        if name=="Teeth":
            for i in enamel:
                key[i].co.y -= .020-.002*(position(i).x/.017)**2
        for i in whiskers:
            v = position(i)
            key[i].co.x += v.x*(width-1)*.22
            key[i].co.y -= projection*.5
        for i in tuft:
            key[i].co.z -= drop*.34

    # His answer in the duet is in one corner of the mouth, independent of speech.
    smile = shape("HalfSmile")
    for i in lips + whiskers + cheeks + brows + list(mouth) + list(enamel):
        x = position(i).x
        t = math.exp(-((x-.029)/.022)**2)
        smile[i].co.z += t*(.003 if i in brows else .006)
        smile[i].co.x += t*.003
        if i in cheeks:
            smile[i].co.y -= .002*t


def shirt(rows):
    # Cut two armholes and sew each sleeve onto its own 14-edge boundary.
    # The chest and sleeve really share their seam, including in the book pose.
    vertices, panels = base.make_vertical_shell(rows,24)
    joints = [builder.trunk_weight(p.z) for p in vertices]
    def idx(row,k):
        return row*24+k%24
    low,high = 6,9
    for side,k in (("L",0),("R",12)):
        upper = "upper_arm."+side
        a = Vector(base.BONE_BY_NAME[upper].head)
        b = Vector(base.BONE_BY_NAME["forearm."+side].head)
        holes = {frozenset((idx(r,j),idx(r,j+1),idx(r+1,j+1),idx(r+1,j)))
                 for r in range(low,high) for j in range(k-2,k+2)}
        panels = [f for f in panels if frozenset(f) not in holes]
        seam = ([idx(low,j) for j in range(k-2,k+2)] + [idx(r,k+2) for r in range(low,high)]
                + [idx(high,j) for j in range(k+2,k-2,-1)] + [idx(r,k-2) for r in range(high,low,-1)])
        assert len(seam)==14 and len(holes)==12
        sleeve,faces_local = worker.tube([a.lerp(b,t) for t in (.18,.33,.49,.66,.72,.78,.83,.93)],
                                         [.067,.065,.059,.052,.057,.052,.055,.049],14,1.05)
        for i,p in enumerate(sleeve):
            p.z -= (.024,.012,.003,0,0,0,0,0)[i//14]
        start = len(vertices)
        vertices.extend(sleeve)
        joints.extend({upper:1} for _ in sleeve)
        panels.extend(tuple(start+i for i in f) for f in faces_local[1:])
        shift = min(range(14),key=lambda j: sum((vertices[n]-sleeve[(i+j)%14]).length_squared
                                               for i,n in enumerate(seam)))
        end = [start+(i+shift)%14 for i in range(14)]
        previous = seam
        for t in (.31,.65,1):
            ring = []
            for v,w in zip(seam,end):
                if t==1:
                    ring.append(w)
                    continue
                p = vertices[v].lerp(vertices[w],t)
                p.z += math.sin(math.pi*t)*(.006 if vertices[v].z>1.41 else .009)
                p.y *= 1+.15*math.sin(math.pi*t)
                ring.append(len(vertices))
                vertices.append(p)
                joints.append({"chest":1-t,upper:t})
            panels.extend((previous[i-1],previous[i],ring[i],ring[i-1]) for i in range(14))
            previous = ring
    sewn_mesh(vertices,panels,joints,violet)


def sewn_mesh(vertices,panels,joints,tone):
    # Remove the unused interiors of the cutouts. Check winding at every seam.
    edges = [(u,v) for f in panels for u,v in zip(f,f[1:]+f[:1])]
    assert len(set(edges))==len(edges) and set(edges)=={(v,u) for u,v in edges}
    remap = {n:i for i,n in enumerate(sorted({u for u,_ in edges}))}
    ids = piece(([vertices[n] for n in remap],[tuple(remap[n] for n in f) for f in panels]),tone,"chest")
    for i,n in zip(ids,remap):
        weights[i] = joints[n]


def suspender(path,trunk):
    # Keep the webbing flat even where the strap runs straight over the shoulder.
    path = [Vector(p) for p in path]
    verts,panels = worker.tube(path,[.013]*len(path),8)
    for i,p in enumerate(path):
        tangent = (path[min(i+1,len(path)-1)]-path[max(i-1,0)]).normalized()
        normal = Vector((1,0,0)).cross(tangent).normalized()
        across = tangent.cross(normal)
        for j in range(8):
            a = math.tau*j/8
            verts[i*8+j] = p+.013*math.cos(a)*across+.004*math.sin(a)*normal
    piece((verts,panels),ink,trunk)


def costume():
    trunk = lambda p: builder.trunk_weight(p.z)
    shells([(1.347,.069,.062,0),(1.421,.052,.05,-.01),(1.532,.05,.045,-.018)],skin,"neck")
    rows = [(.951,.132,.094,.005),(.974,.145,.101,.004),(1.007,.149,.101,0),
            (1.023,.138,.095,0),(1.098,.127,.089,0),(1.216,.149,.103,0),
            (1.31,.172,.122,-.006),(1.366,.184,.111,-.005),(1.403,.186,.093,0),
            (1.438,.161,.071,-.005),(1.46,.065,.058,-.01)]
    shirt(rows)
    shells([(1.401,.08,.079,-.014),(1.454,.071,.067,-.013),(1.463,.065,.061,-.012)],lilac,"chest")
    line([(0,y-ry-.001,z) for z,_,ry,y in rows],.009,fold,trunk,.36)
    for z,_,ry,y in (rows[2],rows[4],rows[5],rows[6],rows[7]):
        oval((0,y-ry-.005,z),(.005,.003,.005),rubber,trunk)
    for s in (-1,1):
        # Front and rear runs use the same stations and bone weights as the shirt.
        front = [(s*rx*.605,y-ry*.808-.002,z) for z,rx,ry,y in rows[:-1]]
        back = [(s*rx*u,y+ry*math.sqrt(1-u*u)+.002,z)
                for (z,rx,ry,y),u in zip(rows[5:10],(.02,.37,.51,.57,.605))]
        suspender(front+[(s*.097,-.047,1.45),(s*.097,-.006,1.456),(s*.097,.037,1.45)]
                  +back[::-1],trunk)
        for k in (1,6):
            x,y,z = front[k]
            for dz in (-.008,.008):
                line([(x-.014,y-.006,z+dz),(x+.014,y-.006,z+dz)],.0021,metal,trunk)
            for dx in (-.013,.013):
                line([(x+dx,y-.006,z-.008),(x+dx,y-.006,z+.008)],.002,metal,trunk)
            line([(x-.013,y-.007,z),(x+.013,y-.007,z)],.0016,metal,trunk)
        # Rolled edges of each wing and two pressed folds lead into the knot.
        line([(0,-.11,1.409),(s*.034,-.113,1.414),(s*.053,-.108,1.416),(s*.058,-.104,1.416)],
             [.011,.022,.028,.023],ink,"chest",.5,12)
        for up in (-1,1):
            line([(s*.011,-.12,1.41),(s*.032,-.124,1.414+up*.005),
                  (s*.053,-.12,1.416+up*.011)],[.0006,.0026,.0007],"422C40","chest")
        line([(s*.056,-.067,1.448),(s*.044,-.092,1.428),(s*.042,-.11,1.383)],
             [.016,.022,.001],lilac,"chest",.45)
        for z,ry,y in ((1.017,.095,0),(1.098,.089,0)):
            line([(s*.117,y-.05,z+.029),(s*.089,y-.066,z+.012),(s*.035,y-ry,z)],
                 [.001,.004,.0006],"764093",trunk,.5)
    line([(0,-.12,1.396),(0,-.12,1.399),(0,-.12,1.42),(0,-.12,1.424)],
         [.012,.015,.014,.011],"392434","chest",.82,10)
    line([(0,y+ry+.002,z) for z,_,ry,y in rows[:6]],.014,ink,trunk,.45)
    oval((0,.11,1.216),(.019,.006,.023),"65412F",trunk)
    piece(base.make_vertical_shell([(.94,.156,.106,.006),(.945,.156,.106,.006),
                                    (.964,.148,.104,.006)],24),"283654","pelvis")
    for s in (-1,1):
        line([(s*.068,-.086,.937),(s*.098,-.077,.914),(s*.133,-.05,.898)],
             .002,"596C83","pelvis")
        line([(s*.055,-.096,.94),(s*.056,-.094,.97)],.007,denim,"pelvis",.36)


def arm_and_hand(side,s):
    upper,arm,hand = [n+"."+side for n in ("upper_arm","forearm","hand")]
    a,b,c = [Vector(base.BONE_BY_NAME[n].head) for n in (upper,arm,hand)]
    for t,color in ((.784,fold),(.829,lilac),(.891,"9462B0")):
        line([a.lerp(b,t+u) for u in (0,.012,.056,.068)],[.054,.058,.057,.053],color,upper,1.05,14)
    # A continuous forearm, wrist and palm. The thumb is on the radial side.
    along = (Vector(base.BONE_BY_NAME[hand].tail)-c).normalized()
    across = Vector((-s*along.z,0,s*along.x)).normalized()
    palm = Vector((0,-1,0))
    def joint(p):
        elbow = min(1,max(0,.5-(p-b).dot((c-a).normalized())/.089))
        wrist = min(1,max(0,.5+(p-c).dot(along)/.043))
        return {upper:elbow,arm:1-elbow-wrist,hand:wrist}
    stations = [a.lerp(b,.83),a.lerp(b,.94),b]+[b.lerp(c,t) for t in (.1,.23,.43,.67,.89,1)]
    stations.extend(c+along*t for t in (.017,.041,.068,.083,.092))
    widths = [.042,.039,.038,.039,.043,.038,.03,.024,.023,.027,.036,.039,.037,.032]
    depths = [.042,.04,.037,.04,.044,.038,.031,.023,.019,.018,.021,.018,.015,.011]
    pts,loops = worker.tube(stations,widths,12)
    for i,p in enumerate(pts):
        j = i//12
        p.y = stations[j].y+(p.y-stations[j].y)*depths[j]/widths[j]
    piece((pts,loops),skin,joint)
    for j,length in enumerate((.056,.069,.077,.07)):
        # Three phalanges with a gentle cascade from index to little finger.
        h = c+along*(.076+.003*j)+across*(j-1.5)*.0172
        curl = .023-j*.004
        axis = (along+across*(j-1.5)*.048).normalized()
        line([h+axis*length*t+palm*curl*t*t for t in (0,.21,.5,.76,.9,1)],
             [.009,.0095,.0085,.0077,.007,.004],skin,hand,.95)
    line([c+along*t+across*w+palm*d for t,w,d in
          ((.013,.009,.003),(.037,.026,.006),(.055,.039,.01),
           (.072,.049,.016),(.09,.052,.024),(.096,.052,.027))],
         [.012,.018,.015,.012,.009,.005],skin,hand)


def shoe(f,foot):
    x,y,_ = f
    # Flattened heel and welt; the instep rises out of the canvas vamp.
    outline = [(0,-.219),(.032,-.213),(.05,-.19),(.058,-.147),(.056,-.109),
               (.046,-.049),(.047,.024),(.033,.054),(0,.06)]
    outline += [(-u,v) for u,v in reversed(outline[1:-1])]
    def shell(rows,color):
        pts,polys = base.make_vertical_shell([(h,1,1,0) for h,_ in rows],len(outline))
        for i,p in enumerate(pts):
            u,v = outline[i%len(outline)]
            scale = rows[i//len(outline)][1]
            p.x = x+u*scale
            p.y = y-.08+(v+.08)*scale
            p.z += .006*max(0,(-v-.175)/.044)**2
        piece((pts,polys),color,foot)
    shell([(0,.97),(.004,1.01),(.029,1.014),(.035,.99)],rubber)
    shell([(.017,1.016),(.021,1.016)],ink)
    shell([(.031,.982),(.049,.978),(.068,.89),(.077,.77)],"272536")
    # Transverse sections share the ankle opening with the shin.
    path = [(-.203,.013,.07),(-.187,.034,.079),(-.155,.051,.086),(-.128,.054,.095),
            (-.09,.05,.115),(-.055,.047,.139),(-.018,.047,.145),(.029,.044,.134),(.047,.029,.108)]
    pts,polys = worker.tube([(x,y+v,(h+.038)/2) for v,w,h in path],[1]*len(path),12)
    for i,p in enumerate(pts):
        v,w,h = path[i//12]
        a = math.tau*(i%12)/12
        p.xyz = x+w*math.cos(a),y+v,.038+(h-.038)*(.5+.5*math.sin(a))
    piece((pts,polys),"302C3B",foot)
    for s in (-1,1):
        line([(x+s*w,y+v,h) for w,v,h in ((.057,-.138,.052),(.052,-.09,.069),
              (.045,-.057,.104),(.047,-.015,.109),(.042,.026,.103))],.0017,fade,foot)
    for i in range(4):
        v = -.143+i*.022
        z = .092+i*.011
        for s in (-1,1):
            oval((x+s*.027,y+v,z-.006),(.004,.004,.003),metal,foot,8)
            line([(x+s*.027,y+v,z-.006),(x,y+v+.01,z+.009+s*.0015),
                  (x-s*.026,y+v+.021,z+.005)],.0026,rubber,foot,sides=6)
    line([(x+.053*math.sin(a),y-.146-.061*math.cos(a),.056+.023*math.cos(a))
          for a in (-1.57,-1,-.5,0,.5,1,1.57)],.002,rubber,foot)


def trousers():
    # Each half of the waist shares a short inseam with the other leg.
    verts,panels = base.make_vertical_shell([(.857,.17,.1,.005),(.896,.168,.106,.006),
                                             (.935,.155,.103,.006),(.968,.14,.099,.006)],24)
    panels.pop(0)
    joints = [{"pelvis":1} for _ in verts]
    bridge = list(range(len(verts),len(verts)+3))
    for y in (-.055,0,.055):
        verts.append(Vector((0,y,.79+abs(y)*.52)))
        joints.append({"pelvis":.6,"thigh.L":.2,"thigh.R":.2})
    for side,s in (("L",1),("R",-1)):
        arc = [(6*s-i)%24 for i in range(13)]
        seam = arc+(bridge if s>0 else bridge[::-1])
        trouser_leg(side,s,verts,panels,joints,seam)
    sewn_mesh(verts,panels,joints,denim)


def trouser_leg(side,s,verts,panels,joints,seam):
    thigh,shin,foot = [n+"."+side for n in ("thigh","shin","foot")]
    d,e,f = [Vector(base.BONE_BY_NAME[n].head) for n in (thigh,shin,foot)]
    def leg(p):
        hip=min(1,max(0,(p.z-.77)/.15))
        knee=min(1,max(0,(.552-p.z)/.124))
        return {"pelvis":hip,thigh:1-hip-knee,shin:knee}
    rings,cloth = worker.tube([d.lerp(e,t) for t in (.25,.4,.64,.91,1)]+
                              [e.lerp(f,t) for t in (.12,.37,.79,.84,.95,1)],
                              [.079,.077,.063,.052,.054,.052,.059,.038,.044,.038,.042],16,1.09)
    offset = len(verts)
    verts.extend(rings)
    joints.extend(leg(p) for p in rings)
    panels.extend(tuple(offset+i for i in f) for f in cloth[1:])
    shift = min(range(16),key=lambda j: sum((verts[n]-rings[(i+j)%16]).length_squared
                                           for i,n in enumerate(seam)))
    edge = [offset+(i+shift)%16 for i in range(16)]
    panels.extend((seam[i-1],seam[i],edge[i],edge[i-1]) for i in range(16))
    for t,w in ([(.95,.041),(.86,.024)] if s==1 else [(1.08,.036),(.74,.026),(.79,.021)]):
        x,y,z = d.lerp(e,t)
        y -= .058 if t>.84 else .067
        path = [(x-w,y+.01,z-.006),(x-.012,y,z+.002),(x+.01,y,z),(x+w,y+.008,z+.005)]
        line(path,[.003,.017,.012,.002],fade,leg,.37)
        line([(a,b-.004,c) for a,b,c in path],[.001,.011,.008,.001],rose,leg,.47)
        for i in (-1,1):
            line([(a,b-.009,c+.006*i) for a,b,c in path],.0016,rubber,leg)
    for t in (.79,.86):
        line([e.lerp(f,t+u) for u in (0,.018,.04)],[.039,.043,.039],denim,shin,1.08,12)
    shoe(f,foot)


def props():
    # Inert objects share the actor atlas and are mounted by their local pivots.
    for side in (-1,1):
        line([(0,0,0),(.066*side,0,.014),(.14*side,0,.016)],
             [.105,.105,.104],rubber,depth=.08)
        for j in range(6):
            z=-.073+j*.027
            line([(.018*side,-.009,z),(.11*side,-.009,z+.013)],.0015,fade)
    finish("PromptBook", True)
    oval((0,0,0),(.32,.26,.056),"C5B89D",sides=16)
    finish("Pillow",True)
    for i in range(3):
        oval((0,0,.03+i*.04),(.29,.143,.046),"794845" if i!=1 else "B37E61",sides=16)
    finish("Throw",True)
    shells([(0,.17,.17,0),(.016,.18,.18,0),(.043,.17,.17,0)],"805235","root")
    for i in (-1,1):
        for j in (-1,1):
            line([(.125*i,.125*j,-.464),(.094*i,.094*j,0)],.019,hair)
    finish("Stool",True)
    for i in range(3):
        piece(base.make_box((0,0,.018*i+.009),(.21,.264,.018)),[fold,rubber,"675442"][i],"root")
    oval((0,.2,.054),(.052,.049,.023),hair)
    line([(0,.2,.056),(0,.2,.28),(0,.16,.36),(0,.11,.365)],.009,metal)
    shade = base.make_vertical_shell([(.262,.089,.089,.11),(.276,.09,.09,.11),(.369,.034,.034,.11)])
    piece(shade,"305046","root")
    oval((0,.11,.27),(.052,.052,.023),"FFDB8E")
    finish("Desk",True)
    shells([(0,.035,.035,0),(.087,.039,.039,0),(.091,.04,.04,0)],rubber,"root")
    line([(.035,0,.02),(.062,0,.029),(.067,0,.066),(.037,0,.078)],.006,rubber)
    oval((0,0,.091),(.035,.035,.002),hair)
    finish("Cup",True)
    for s in (-1,1):
        line([(s*x,y,.013) for x,y in [(.004,0),(.01,.034),(.083,.036),(.077,-.012),(.015,-.013),(.004,0)]],.004,ink)
        line([(s*.08,.032,.013),(-s*.05,.005,.003)],.003,ink)
    line([(-.01,.024,.013),(.01,.024,.013)],.004,ink)
    finish("FoldedGlasses",True)
    # Enamel kettle on the narrow ledge and a spare shirt by the pillow.
    piece(base.make_box((0,0,-.025),(.86,.286,.05)),hair,"root")
    shells([(0,.097,.097,0),(.04,.112,.112,0),(.155,.095,.095,0),
            (.172,.088,.088,0),(.186,.035,.035,0)],"76887D","root")
    line([(-.092,0,.04),(-.142,0,.094),(-.168,0,.161)],[.042,.023,.019],"76887D")
    line([(-.079,0,.159),(-.061,0,.259),(.071,0,.259),(.084,0,.156)],.011,ink)
    oval((0,0,.19),(.019,.019,.02),ink)
    for i in range(2):
        piece(base.make_box((.25,.015,i*.044+.022),(.213,.21,.044)),[hair,fold][i],"root")
    finish("Kettle",True)
    line([(0,0,.027),(.035,0,.048),(0,0,.087),(-.034,0,.074)],.006,metal)
    shells([(-.653,.172,.048,0),(-.62,.173,.057,0),(-.217,.146,.037,0),
            (-.07,.196,.051,0),(.012,.067,.044,0)],"74617D","root")
    for s in [-1,1]:
        line([(.157*s,0,-.077),(.205*s,0,-.296),(.193*s,0,-.596)],[.064,.058,.041],"74617D",depth=.65)
    line([(0,-.049,0),(0,-.041,-.31),(0,-.062,-.65)],.006,fold)
    finish("Spare",True)
    piece(base.make_box((0,0,0),(.65,.025,.435)),hair,"root")
    piece(base.make_box((0,-.014,0),(.61,.009,.395)),"AE9C7D","root")
    for i in range(5):
        x = (i-2)*.108
        z = .038+.018*(i%3)
        oval((x,-.022,z),(.04,.005,.05),"816853")
        oval((x,-.022,z-.127),(.061,.006,.081),["625442","51473A"][i%2])
    finish("Company",True)


def export(folder):
    builder.reset_scene()
    collection = bpy.data.collections.new("EXPORT_TheaterKeeper")
    bpy.context.scene.collection.children.link(collection)
    root = bpy.data.objects.new("ROOT_Player",None)
    collection.objects.link(root)
    material = builder.create_shared_material()
    builder.result = base.BuildResult(root,builder.create_armature(collection,root),collection,material)
    base.PALETTE["white"] = worker.hex_to_linear_rgba("FFFFFF")
    portrait()
    original = len(points)
    mouth,enamel = articulation()
    clothing = len(points)
    costume()
    arm_and_hand("L",1)
    arm_and_hand("R",-1)
    trousers()
    # Keep joint landmarks unchanged. Fit the crown alone to the standard 175 cm bind pose.
    top = max(v.z for v in points)
    for v in points:
        if v.z > 1.68:
            v.z = 1.68 + (v.z-1.68)*.07/(top-1.68)
    assert abs(min(v.z for v in points)) < .0001 and abs(max(v.z for v in points)-1.75) < .0001
    obj = finish("Keeper")
    for face in obj.data.polygons:
        if face.vertices[0]>=clothing and len(face.vertices)==4:
            face.use_smooth = True
    expressions(obj,mouth,enamel)
    spectacles()
    finish("Spectacles")
    props()
    assert len(palette) <= 64
    canvas = base.atlas_kit.PixelCanvas(256,256)
    for shade, tile in palette.items():
        for x in range(32):
            for y in range(32):
                grain = (x*31+y*7+x*y)%11-5
                col = tuple(max(0,min(255,c+grain)) for c in bytes.fromhex(shade))
                canvas.put(tile%8*32+x,255-tile//8*32-y,(*col,255))
    folder.mkdir(parents=True,exist_ok=True)
    import textile_wear
    textile_wear.costume(canvas, palette, (violet, denim, lilac))
    canvas.write_png(folder/"KeeperCloth.png")
    mesh = obj.data
    triangles = sum(len(f.vertices)-2 for f in mesh.polygons)
    assert triangles <= 20000, triangles
    assert all(k.value == 0 for k in mesh.shape_keys.key_blocks[1:])
    signature = hashlib.sha256()
    for key in mesh.shape_keys.key_blocks:
        for v in key.data:
            signature.update(("%.6f,%.6f,%.6f;" % tuple(v.co)).encode("ascii"))
    for face in mesh.polygons:
        signature.update(str(tuple(face.vertices)).encode("ascii"))
    manifest = {
        "name":"TheaterKeeper", "rig":"NpcHumanV2", "body_triangles":triangles,
        "portrait_vertices":original,
        "shapes":[k.name for k in mesh.shape_keys.key_blocks][1:],
        "geometry_signature":signature.hexdigest()
    }
    (folder/"TheaterKeeper.json").write_text(json.dumps(manifest,indent=2)+"\n",encoding="utf-8")
    worker.export_model(folder/"TheaterKeeper.fbx",builder.result)


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--model-dir", type=Path, required=True)
    export(parser.parse_args(sys.argv[sys.argv.index("--")+1:]).model_dir)
