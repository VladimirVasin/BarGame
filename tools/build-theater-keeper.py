"""The theatre's resident. One tailored skin on the shared NpcHumanV2 rest rig."""
import argparse
import importlib.util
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
eyes, lips = [], []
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
    oval((0,-.011,1.664),(.11,.116,.089),hair, sides=16)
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
        eyes.extend(oval((x,-.109,1.603),(.022,.008,.0095),"F2DCC0"))
        eyes.extend(oval((x,-.115,1.604),(.008,.003,.008),"40291E"))
        eyes.extend(oval((x-.002,-.118,1.606),(.002,.001,.002),"FFF3D3"))
        eyes.extend(line([(s*.019,-.114,1.603),(x,-.117,1.612),(s*.062,-.107,1.604)],
                         [.001,.002,.001],hair))
        eyes.extend(line([(s*.019,-.114,1.602),(x,-.116,1.595),(s*.062,-.107,1.604)],
                         [.001,.0025,.001],rose))
        oval((s*.05,-.095,1.578),(.028,.012,.016),skin)
        line([(s*.013,-.123,1.634),(s*.038,-.119,1.636),(s*.061,-.104,1.634),
              (s*.075,-.094,1.628)],[.003,.005,.004,.001],hair)
        line([(s*.001,-.115,1.54),(s*.018,-.114,1.538),(s*.033,-.109,1.532),
              (s*.043,-.101,1.521)],[.003,.006,.005,.001],"684534")
        oval((s*.015,-.128,1.558),(.01,.01,.007),rose)
    shells([(1.549,.009,.009,-.129),(1.561,.017,.02,-.131),(1.572,.014,.021,-.125),
            (1.621,.009,.013,-.111)],skin,"head")
    lips.extend(oval((0,-.11,1.517),(.022,.005,.004),rose))
    lips.extend(line([(-.032,-.107,1.528),(-.016,-.114,1.521),(0,-.116,1.52),
                      (.016,-.114,1.521),(.032,-.107,1.528)],[.001,.002,.0025,.002,.001],"66362D"))
    oval((0,-.111,1.497),(.018,.006,.008),"634133")


def spectacles():
    for s in (-1,1):
        rim = [(s*x,-.141+.012*(x/.097)**2,1.603+z)
               for x,z in [(.009,.019),(.016,.025),(.067,.026),(.093,.024),(.089,-.011),
                           (.081,-.022),(.026,-.024),(.015,-.018),(.009,.019)]]
        line(rim,.0035,ink)
        line([rim[3],(s*.105,-.036,1.616),(s*.104,.002,1.591)],.003,ink)
        oval(rim[3],(.003,.004,.002),metal)
    line([(-.011,-.141,1.619),(0,-.144,1.622),(.011,-.141,1.619)],.0035,ink)


def costume():
    trunk = lambda p: builder.trunk_weight(p.z)
    shells([(1.347,.069,.062,0),(1.421,.052,.05,-.01),(1.532,.05,.045,-.018)],skin,"neck")
    rows = [(.956,.134,.095,.005),(.985,.15,.104,.004),(1.012,.143,.096,0),
            (1.032,.146,.097,0),(1.108,.131,.09,0),(1.23,.153,.103,0),
            (1.31,.167,.108,-.006),(1.368,.19,.094,-.005),(1.4,.204,.081,0),
            (1.436,.169,.069,-.005),(1.46,.065,.058,-.01)]
    # The shirt, suspenders and button strip share the same rib and yoke
    # contour so they stay together while he reads or reaches for tickets.
    rows = [(z,rx,ry+.012*math.exp(-((z-1.314)/.072)**2),y) for z,rx,ry,y in rows]
    start = len(points)
    shells(rows,violet,trunk)
    shells([(1.406,.083,.072,-.016),(1.464,.065,.063,-.012)],lilac,"chest")
    line([(0,y-ry,z) for z,_,ry,y in rows],.009,fold,trunk,.38)
    for z,_,ry,y in rows[1:9]:
        oval((0,y-ry-.004,z),(.005,.003,.005),rubber,trunk)
    for s in (-1,1):
        strap = [(s*rx*.62,y-ry*.81,z) for z,rx,ry,y in rows[:-1]]
        strap += [(s*.106,-.003,1.453),(s*.106,.053,1.438),
                  (s*.079,.085,1.341),(0,.107,1.229)]
        line(strap,.013,ink,trunk,.43)
        for z,y in [(.976,-.082),(1.251,-.087)]:
            piece(base.make_box((s*(.091 if z>1 else .088),y-.006,z),(.029,.009,.017)),metal,trunk)
        line([(0,-.105,1.409),(s*.046,-.103,1.416),(s*.057,-.098,1.415)],
             [.012,.028,.022],ink,"chest",.52)
        line([(s*.059,-.065,1.448),(s*.047,-.084,1.428),(s*.039,-.1,1.383)],
             [.016,.021,.002],lilac,"chest",.48)
    oval((0,-.115,1.41),(.015,.012,.016),"3C223D","chest")
    line([(0,y+ry,z) for z,_,ry,y in rows[:6]],.014,ink,trunk,.45)
    oval((0,.106,1.225),(.019,.006,.023),"65412F",trunk)
    for p in points[start:]:
        p.z -= .030*(p.x/.20)**2*math.exp(-((p.z-1.411)/.048)**2)
        p.x *= 1.-.045*math.exp(-((p.z-1.13)/.104)**2)
    shells([(.823,.139,.086,.012),(.893,.155,.102,.009),(.958,.14,.099,.006),
            (.971,.139,.098,.006)],denim,"pelvis")
    shells([(.943,.144,.102,.006),(.966,.144,.102,.006)],"283654","pelvis")


def limbs(side, s):
    upper, arm, hand, thigh, shin, foot = [n+"."+side for n in ("upper_arm","forearm","hand","thigh","shin","foot")]
    a,b,c,d,e,f = [Vector(base.BONE_BY_NAME[n].head) for n in (upper,arm,hand,thigh,shin,foot)]
    # Blend the sleeve head into the yoke even with raised arms.
    shoulder = lambda p: {upper:.65, "chest":.35}
    oval(a-Vector((s*.026,0,.022)),(.083,.074,.056),violet,shoulder)
    oval(a-Vector((0,0,.010)),(.065,.069,.056),violet,upper)
    line([a.lerp(b,t) for t in (0,.28,.66,.79,.85,.93)],[.060,.065,.049,.058,.053,.051],violet,upper)
    for t,color in [(.804,fold),(.84,lilac),(.903,"9462B0")]:
        line([a.lerp(b,t+u) for u in (0,.009,.07,.078)],[.055,.059,.057,.053],color,upper)
    oval(b,(.041,.039,.04),skin,arm)
    line([a.lerp(b,.916),b],[.041,.039],skin,upper)
    line([a.lerp(b,.91),b,b.lerp(c,.27),b.lerp(c,.62),b.lerp(c,.84),c],
         [.04,.039,.043,.033,.025,.024],skin,arm)
    along = (Vector(base.BONE_BY_NAME[hand].tail)-c).normalized()
    across = Vector((s*.55,0,.84))
    line([c,c+along*.052,c+along*.09],[.023,.038,.033],skin,hand,.56)
    for j in range(4):
        h=c+along*.078+across*(j-1.5)*.017
        line([h,h+along*.044,h+along*(.069-.008*abs(j-2))+Vector((0,-.018,0))],
             [.01,.009,.006],skin,hand)
    line([c+along*.027,c+along*.058+across*.041,c+along*.09+across*.049+Vector((0,-.016,0))],
         [.017,.012,.008],skin,hand)
    def leg(p):
        hip=min(1,max(0,(p.z-.77)/.15))
        knee=min(1,max(0,(.552-p.z)/.124))
        return {"pelvis":hip,thigh:1-hip-knee,shin:knee}
    line([d.lerp(e,t) for t in (-.14,.18,.64,.91,1)]+[e.lerp(f,t) for t in (.12,.37,.79,.84,.95,1)],
         [.069,.08,.063,.052,.054,.052,.059,.038,.044,.038,.042],denim,leg,1.09,12)
    for t,w in ([(.95,.041),(.86,.024)] if s==1 else [(1.08,.036),(.74,.026),(.79,.021)]):
        x,y,z = d.lerp(e,t)
        y -= .058 if t>.84 else .067
        path = [(x-w,y+.01,z-.006),(x-.012,y,z+.002),(x+.01,y,z),(x+w,y+.008,z+.005)]
        line(path,[.003,.017,.012,.002],fade,leg,.37)
        line([(a,b-.004,c) for a,b,c in path],[.001,.011,.008,.001],rose,leg,.47)
        for i in (-1,1):
            line([(a,b-.009,c+.006*i) for a,b,c in path],.0016,rubber,leg)
    x,y,_=f
    for z,h,w,l,color in [(.017,.017,.06,.137,rubber),(.022,.004,.061,.138,ink),
                          (.057,.041,.058,.131,"272536"),(.088,.048,.051,.073,"302C3B"),
                          (.047,.028,.057,.052,rubber)]:
        cy=y-(.163 if z==.047 else .024 if z==.088 else .078)
        shells_at = base.make_vertical_shell([(z-h,w*.95,l*.95,cy),(z-h*.76,w,l,cy),
                                               (z+h*.62,w,l,cy),(z+h,w*.91,l*.91,cy)])
        piece(([v+Vector((x,0,0)) for v in shells_at[0]],shells_at[1]),color,foot)
    for i in range(4):
        v=y-.14+i*.017
        z=.097+max(0,i-2)*.018
        line([(x-.028,v,z),(x,v-.004,z+.004),(x+.028,v+.006,z)],.0035,rubber,foot)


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
    costume()
    limbs("L",1)
    limbs("R",-1)
    # Keep joint landmarks unchanged. Fit the crown alone to the standard 175 cm bind pose.
    top = max(v.z for v in points)
    for v in points:
        if v.z > 1.68:
            v.z = 1.68 + (v.z-1.68)*.07/(top-1.68)
    assert abs(min(v.z for v in points)) < .0001 and abs(max(v.z for v in points)-1.75) < .0001
    obj = finish("Keeper")
    obj.shape_key_add(name="Basis")
    for name, indices, pivot, scale in [("Blink",eyes,1.603,.09),("Speak",lips,1.524,2.6)]:
        key = obj.shape_key_add(name=name,from_mix=False)
        key.value = 0.
        for j in indices:
            p = key.data[j].co
            p.z += (p.z + obj.location.z - pivot)*(scale-1)
    spectacles()
    finish("Spectacles")
    props()
    assert len(palette) <= 64
    canvas = worker.PixelCanvas(256,256)
    for shade, tile in palette.items():
        for x in range(32):
            for y in range(32):
                grain = (x*31+y*7+x*y)%11-5
                col = tuple(max(0,min(255,c+grain)) for c in bytes.fromhex(shade))
                canvas.put(tile%8*32+x,255-tile//8*32-y,(*col,255))
    folder.mkdir(parents=True,exist_ok=True)
    canvas.write_png(folder/"KeeperCloth.png")
    worker.export_model(folder/"TheaterKeeper.fbx",builder.result)


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--model-dir", type=Path, required=True)
    export(parser.parse_args(sys.argv[sys.argv.index("--")+1:]).model_dir)
