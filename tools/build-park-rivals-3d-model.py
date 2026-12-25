"""Two fitted NpcHumanV2 skins for the park. One armature and one woven atlas."""
import argparse
import hashlib
import importlib.util
import json
import math
import sys
from pathlib import Path

import bpy
from mathutils import Vector

sys.dont_write_bytecode = True
spec = importlib.util.spec_from_file_location("tailor", Path(__file__).with_name("build-theater-keeper.py"))
kit = importlib.util.module_from_spec(spec)
spec.loader.exec_module(kit)
base, builder, worker = kit.base, kit.builder, kit.worker
line, oval, shell, piece = kit.line, kit.oval, kit.shells, kit.piece
points = kit.points
bone, ash, shadow, brass = "CABFA4", "918D80", "403A35", "A48656"
wool, wool_edge = "343C41", "293035"
canvas, canvas_edge = "756952", "544D3D"


def loop(center, u, v, width, color, joint="head", n=20):
    path = [Vector(center)+Vector(u)*math.cos(i*math.tau/n)+Vector(v)*math.sin(i*math.tau/n)
            for i in range(n+1)]
    # Keep the cross-section continuous even on a ring normal to the Y axis.
    verts, faces = [], []
    axis = Vector(u).cross(Vector(v)).normalized()
    for i,p in enumerate(path[:-1]):
        radial = (p-Vector(center)).normalized()
        for j in range(6):
            a = math.tau*j/6
            verts.append(p+width*(math.cos(a)*radial+math.sin(a)*axis))
            k = (i+1)%n
            faces.append((6*i+j,6*i+(j+1)%6,6*k+(j+1)%6,6*k+j))
    return piece((verts,faces),color,joint)


def flat_cap():
    # A low, forward cut crown. Leave the temples and both brows exposed.
    shell([(1.662,.102,.115,-.012),(1.666,.105,.118,-.012),
           (1.686,.105,.117,-.012)],"302D29","head")
    rows = [(1.675,.105,.121,-.015),(1.681,.114,.135,-.02),
            (1.691,.117,.137,-.02),(1.708,.114,.123,-.01),
            (1.728,.098,.099,.001),(1.744,.067,.07,.009),
            (1.75,.025,.032,.008)]
    verts,faces = base.make_vertical_shell(rows,24)
    for p in verts:
        p.z += .095*p.y+.025*p.x
    piece((verts,faces),"514C44","head")
    # The narrow peak curves across the forehead, tucked under the cloth.
    brim,quads = [],[]
    for j in range(-8,9):
        k = j/8
        for fraction in (0,.55,1):
            brim.append(Vector((k*.093,-.114+.046*k*k-fraction*(.063-.033*k*k),
                                1.672-.012*k*k-.007*fraction)))
        if j>-8:
            n = len(brim)-3
            quads.extend((n+i-3,n+i,n+i+1,n+i-2) for i in (0,1))
    piece(worker.cloth_panel((brim,quads),.005),"3B3832","head")
    for i in (3,9,15,21):
        line([verts[24*j+i] for j in range(len(rows))],.0012,"605A51",sides=5)


def knit_cap():
    # Slightly slack crown above a close-fitting turned cuff.
    rows = [(1.655,.113,.118,-.005),(1.692,.121,.124,-.004),
            (1.712,.116,.119,-.001),(1.735,.106,.106,.007),
            (1.759,.078,.081,.016),(1.771,.041,.047,.019),
            (1.774,.016,.024,.021)]
    verts,faces = base.make_vertical_shell(rows,32)
    for i,p in enumerate(verts):
        t = (i//32)/6
        p.x += .014*t*t
        p.z += t*(.003*math.sin(6*math.tau*i/32)-.045*p.x)
    piece((verts,faces),"404642","head")
    # Knit ribs are relief in the fold itself. No separate trim.
    fold = [(1.651,.114,.119,-.007),(1.655,.121,.125,-.007),
            (1.661,.123,.126,-.007),(1.692,.125,.127,-.006),
            (1.698,.123,.126,-.006),(1.701,.119,.123,-.005)]
    verts,faces = base.make_vertical_shell(fold,112)
    for i,p in enumerate(verts):
        p.z += .038*p.x-.08*p.y
        if i%2 and 1<=i//112<=4:
            p.xy *= 1.008
    piece((verts,faces),"4A504B","head")


def portrait(chess, skin):
    hair = "DCD5BD" if chess else "656257"
    rose = "B97B64" if chess else "B46451"
    for group in (kit.eyes,kit.pupils,kit.brows,kit.cheeks,kit.whiskers,kit.tuft,kit.lower,kit.lips):
        group.clear()
    # Sculpt the jowls and the fold underneath the chin in a single surface.
    rows = ([(1.441,.022,.038,-.054),(1.451,.039,.056,-.052),(1.472,.058,.069,-.043),
             (1.498,.074,.077,-.031),(1.526,.078,.084,-.025),(1.552,.08,.082,-.022),
             (1.576,.095,.091,-.02),(1.593,.094,.088,-.02),(1.61,.09,.089,-.02),
             (1.625,.093,.097,-.017),(1.674,.095,.103,-.015),(1.713,.082,.089,-.012)]
            if chess else
            [(1.428,.041,.05,-.028),(1.438,.07,.071,-.026),(1.453,.089,.082,-.022),
             (1.466,.094,.078,-.017),(1.478,.103,.088,-.019),(1.507,.11,.095,-.013),
             (1.534,.113,.096,-.012),(1.562,.116,.1,-.012),(1.583,.114,.099,-.012),
             (1.605,.108,.092,-.012),(1.629,.109,.1,-.009),(1.676,.105,.104,-.007),
             (1.709,.084,.079,0)])
    shell(rows,skin,"head")
    oval((0,.046,1.623),(.095 if chess else .107,.061,.083),hair)
    for s in (-1,1):
        x = s*(.096 if chess else .109)
        oval((x,-.006,1.558),(.021,.02,.043 if chess else .034),skin)
        oval((x,-.02,1.558),(.013,.009,.022),rose)
        line([(x,-.029,1.545),(x+s*.005,-.03,1.562),(x,-.027,1.573)],
             [.002,.004,.001],skin)
        # Swept temple locks turn into the hair at the nape, leaving the lobes bare.
        for j in range(10):
            a = -.51+.206*j
            z = (1.579 if chess else 1.562)-.063*max(0,math.sin(a))+.009*math.sin(5*j)
            def lock(r,h,t,s=s):
                return (s*r*math.cos(t),r*math.sin(t),h)
            line([lock(abs(x)*.91,1.68,a),lock(abs(x)*1.04,1.645,a+.02),
                  lock(abs(x)*1.09,1.616,a+.094),lock(abs(x)*1.075,z+.027,a+.15),
                  lock(abs(x)*(.96 if chess else 1.11),z,a+.23)],
                 [.013,.021,.017,.011,.001],[hair,ash,"ADA997"][j%3])
        x = s*.039
        h = .007 if chess or s==1 else .01
        kit.eyes.extend(oval((x,-.104,1.603),(.019,.008,h),"DED1B8"))
        first = len(points)
        kit.eyes.extend(oval((x,-.111,1.603),(.007,.003,h*.94),"5B655B" if chess else "64442D"))
        kit.eyes.extend(oval((x,-.112,1.603),(.0038,.002,h*.68),"261F1B"))
        kit.eyes.extend(oval((x-.002,-.114,1.606),(.0014,.0008,.0014),bone,sides=6))
        kit.pupils.extend(range(first,len(points)))
        for sign in (-1,1):
            kit.eyes.extend(line([(s*.019,-.106,1.603),(s*.033,-.111,1.603+sign*h),
                                   (s*.046,-.109,1.604+sign*h*.8),(s*.059,-.099,1.604)],
                                  [.001,.002,.002,.0007],rose if sign<0 else shadow))
        for j in range(2):
            line([(s*.058,-.098,1.599),(s*.068,-.089,1.602-j*.008),
                  (s*.076,-.079,1.604-j*.012)],[.0006,.0013,.0003],rose)
        kit.brows.extend(line([(s*.009,-.118,1.62),(s*.03,-.116,1.625 if chess else 1.631),
                         (s*.055,-.107,1.634),(s*.079,-.088,1.626)],
                        [.004,.008,.007,.001],ash if chess else shadow))
        line([(s*.024,-.106,1.591),(s*.04,-.105,1.586),(s*.061,-.093,1.591)],
             [.0005,.0016,.0006],rose)
        line([(s*.024,-.115,1.553),(s*.036,-.104,1.541),(s*.044,-.095,1.518)],
             [.001,.0018,.0004],rose)
        if chess:
            for j in range(3):
                kit.whiskers.extend(line([(s*.001,-.124,1.539-j*.003),(s*.017,-.125,1.54-j*.004),
                    (s*.037,-.115,1.533-j*.005),(s*.05,-.1,1.511-j*.006),(s*.048,-.096,1.504-j*.006)],
                    [.004,.008,.007,.005,.0006],[hair,"C9C1AB",ash][j]))
            oval((s*.015,-.126,1.558),(.01,.011,.008),rose)
            loop((s*.041,-.145,1.578),(.029,0,0),(0,0,.027),.0022,brass,n=24)
            line([(s*.071,-.145,1.58),(s*.083,-.137,1.585),(s*.106,-.034,1.597),
                  (s*.105,.005,1.58)],.002,brass)
        else:
            oval((s*.021,-.123,1.562),(.016,.012,.012),rose)
            line([(s*.103,-.042,1.565),(s*.098,-.052,1.514),(s*.078,-.077,1.486),
                  (s*.045,-.1,1.48),(0,-.106,1.479)],[.003,.014,.018,.017,.018],hair)
            for j in range(13):
                a = 1.16*j/12
                xx,yy = s*.105*math.sin(a),-.115*math.cos(a)
                z = 1.502+.025*a*a+.006*math.sin(j*5)
                kit.tuft.extend(line([(xx*.94,yy+.008,z),(xx,yy,z-.015),(xx*.94,yy+.004,z-.038)],
                                     [.003,.009,.001],[ash,hair,shadow,hair][j%4],sides=6))
            kit.whiskers.extend(line([(s*.002,-.12,1.538),(s*.02,-.117,1.536),(s*.04,-.107,1.529)],
                                      [.004,.006,.001],hair))
    for j in range(2):
        line([(-.046,-.102,1.643+.009*j),(0,-.116,1.641+.009*j),(.045,-.102,1.644+.009*j)],
             [.0003,.001,.0003],rose)
    if chess:
        shell([(1.544,.006,.008,-.137),(1.555,.015,.017,-.139),(1.582,.013,.019,-.128),
               (1.601,.012,.017,-.12),(1.629,.008,.012,-.107)],skin,"head")
        line([(-.012,-.145,1.587),(0,-.148,1.592),(.012,-.145,1.587)],.002,brass)
    else:
        shell([(1.548,.014,.016,-.121),(1.556,.021,.024,-.13),(1.566,.027,.031,-.13),(1.575,.023,.024,-.13),
               (1.585,.016,.018,-.119),(1.623,.01,.011,-.103)],rose,"head")
    kit.lower.extend(oval((0,-.11,1.517),(.024,.005,.004),rose))
    kit.lips.extend(kit.lower)
    kit.lips.extend(line([(-.032,-.107,1.528),(-.016,-.114,1.521),(0,-.116,1.52),
                          (.016,-.114,1.521),(.032,-.107,1.528)],[.001,.002,.0025,.002,.001],"754638"))
    mouth,_ = kit.articulation()
    enamel = []
    for j in range(-3,4):
        if chess or j not in (-1,1):
            enamel.extend(oval((j*.0046,-.096,1.518),(.0022,.001,.002),bone,sides=6))
    if chess:
        flat_cap()
    else:
        knit_cap()
    return mouth,enamel


def trunk(p):
    return builder.trunk_weight(p.z)


def panel(pairs,shade):
    # Folded fronts, sampled on the same stations as the underlying torso.
    verts = [v for pair in pairs for v in pair]
    faces = [(i,i+1,i+3,i+2) for i in range(0,len(verts)-2,2)]
    piece(worker.cloth_panel((verts,faces),.003),shade,trunk)


def fronts(rows,chess):
    edge = wool_edge if chess else canvas_edge
    def front(row,k,lift=.004):
        z,w,d,y = rows[row]
        return Vector((w*k,y-d*math.sqrt(1-k*k)-lift,z))

    # Shirt and a worn, narrow tie under a buttoned wool coat. The other
    # man has left the zip of his work jacket open over a heavy pullover.
    widths = [.01,.18,.29,.34,.37] if chess else [.05,.23,.34,.4,.44]
    # Follow the curved chest between the two lapels during the seated fold.
    cols = 9
    weave = [front(j,w*(2*i/(cols-1)-1),.008) for j,w in enumerate(widths,5)
             for i in range(cols)]
    quads = [(i,i+1,i+cols+1,i+cols) for i in range(len(weave)-cols) if i%cols!=cols-1]
    piece(worker.cloth_panel((weave,quads),.002),"AAA795" if chess else "6D4940",trunk)
    if chess:
        shell([(1.395,.081,.086,-.012),(1.427,.083,.094,-.012),
               (1.447,.07,.079,-.012)],"B4B2A4","chest")
        for j in (2,3,4,5):
            oval(front(j,.055,.009),(.009,.004,.009),"27292A",trunk)
        line([front(j,-.035,.004) for j in range(6)],.002,wool_edge,trunk)
        line([front(j,0,.014) for j in range(5,10)],[.002,.014,.011,.015,.012],
             "50403B",trunk,.45)
    else:
        line([front(j,0,.005) for j in range(6)],.005,edge,trunk,.65)
        line([front(j,0,.008) for j in range(6)],.0019,"938873",trunk)
        line([front(5,0,.016),front(5,0,.018)-Vector((.006,0,.026))],
             [.005,.004],"968B74",trunk,.48)
        # The knitted neckline follows the same chest profile as the pullover.
        line([front(8,k,.012)+Vector((0,0,.011+.017*(k/.38)**2))
              for k in (-.38,-.29,-.19,-.1,0,.1,.19,.29,.38)],
             .006,"60403A",trunk,.72)
        # Soft, gathered hem and a double-stitched yoke.
        shell([(.89,.22,.127,.002),(.896,.226,.134,-.005),(.926,.22,.14,-.01)],
              edge,"pelvis")
    for s in (-1,1):
        if chess:
            panel([(front(j,s*k,.013),front(j,s*b,.012))
                   for j,k,b in [(5,.01,.06),(6,.155,.35),(7,.26,.54),(8,.31,.45)]],"40484C")
            panel([(front(j,s*k,.017),front(j,s*b,.017))
                   for j,k,b in [(7,.28,.31),(8,.31,.52),(9,.34,.59)]],wool)
            panel([(front(7,s*.09,.02),front(7,s*.12,.02)),
                   (front(8,s*.04,.02),front(8,s*.28,.02)),
                   (front(9,s*.09,.018),front(9,s*.34,.018))],"C0BBA9")
        else:
            panel([(front(j,s*k,.013),front(j,s*b,.011))
                   for j,k,b in [(6,.19,.21),(7,.31,.56),(8,.36,.68),(9,.39,.56)]],edge)
            line([front(j,s*k,.014) for j,k in enumerate(widths,5)],.004,edge,trunk)
            line([front(6,s*k,.006) for k in (.26,.37,.48,.59,.7,.8)],
                 .0025,"877B64",trunk,sides=6)
        # Slant pockets with faded binding at the opening.
        line([front(3,s*k,.008)+Vector((0,0,h)) for k,h in
              [(.4,-.033),(.49,-.018),(.62,.007),(.72,.022)]],
             [.004,.009,.009,.005],edge,trunk,.65)
        for j in (3,4):
            line([front(j,s*.78),front(j,s*.6,.006)+Vector((0,0,.012)),
                  front(j,s*.28)],[.001,.005,.001],kit.violet,trunk)


def coat(chess,skin):
    kit.violet = wool if chess else canvas
    kit.denim = "403F3A" if chess else "50483E"
    kit.rubber,kit.fade,kit.rose = "28231D", "564D42",kit.denim
    for side in (".L",".R"):
        thigh,shin,foot = [n+side for n in ("thigh","shin","foot")]
        d,e,f = [Vector(base.BONE_BY_NAME[n].head) for n in (thigh,shin,foot)]
        def leg(p,upper=thigh,lower=shin):
            h = max(0,min(1,(p.z-.77)/.14))
            k = max(0,min(1,(.548-p.z)/.117))
            return {"pelvis":h,upper:1-h-k,lower:k}
        positions = [d.lerp(e,t) for t in (-.12,0,.29,.56,.9,1)]+[e.lerp(f,t) for t in (.12,.22,.65,.85,.9,1)]
        sizes = [r*(1 if chess else 1.17) for r in (.078,.088,.085,.074,.063,.062,.06,.061,.051,.052,.059,.056)]
        line(positions,sizes,kit.denim,leg,1.1,16)
        if chess:
            line([p-Vector((0,r*1.09,0)) for p,r in zip(positions,sizes)],.002,kit.fade,leg,sides=6)
        else:
            for t in (.78,.85):
                line([e.lerp(f,t+u) for u in (0,.022,.05)],[.062,.068,.063],kit.denim,shin,1.09)
        kit.shoe(f,foot)
    shell([(.766,.12,.076,0),(.795,.157,.102,0),(.855,.175,.117,.004),(.92,.163,.106,0)],kit.denim,"pelvis")
    neck = .048 if chess else .079
    shell([(1.35,.083,.069,0),(1.429,neck,neck,-.012),(1.529,neck,neck,-.019)],skin,"neck")
    if chess:
        oval((0,-.058,1.454),(.014,.011,.019),skin,"neck")
    rows = [(.865,.182,.119,.006),(.889,.186,.123,.006),(.96,.165,.115,0),
            (1.018,.162,.112,0),(1.091,.151,.105,0),(1.215,.164,.114,0),
            (1.301,.181,.123,-.006),(1.357,.191,.119,-.006),(1.402,.2,.097,0),
            (1.445,.159,.077,0),(1.46,.063,.06,-.003)]
    if not chess:
        rows = [(h,w+.041,d+a,y-.65*a) for (h,w,d,y),a in zip(rows,
                (.012,.022,.053,.075,.081,.054,.04,.033,.024,.01,.014))]
    first = len(points)
    kit.shirt(rows)
    # Roll the wool over the shoulder rather than pulling the top edge
    # of the armhole up with the elbow when he leans into his palms.
    for i in range(first,len(points)):
        arm_bone = "upper_arm."+("L" if points[i].x>0 else "R")
        assignment = kit.weights[i]
        if arm_bone in assignment:
            a = Vector(base.BONE_BY_NAME[arm_bone].head)
            along = (Vector(base.BONE_BY_NAME[arm_bone].tail)-a).normalized()
            t = min(1,max(0,(points[i]-a).dot(along)/.126))
            influence = assignment[arm_bone]*(.38+.62*t)
            kit.weights[i] = {arm_bone:influence,"chest":1-influence}
    fronts(rows,chess)


def arm(chess,s,skin,poses):
    side = ".L" if s>0 else ".R"
    upper,elbow,hand = [n+side for n in ("upper_arm","forearm","hand")]
    a,b,c = [Vector(base.BONE_BY_NAME[n].head) for n in (upper,elbow,hand)]
    def joint(p):
        t = min(1,max(0,.5+(p-b).dot((c-a).normalized())/.13))
        return {upper:1-t,elbow:t}
    scale = 1 if chess else 1.14
    stations = [a.lerp(b,.73),a.lerp(b,.91),b]+[b.lerp(c,t) for t in (.11,.21,.54,.6,.69,.88,.92)]
    line(stations,[r*scale for r in (.049,.055,.056,.06,.059,.047,.052,.047,.04,.037)],
         kit.violet,joint,1,14)
    # Keep the bent elbow covered. Only the coat has suede elbow patches.
    oval(b,(.057*scale,.056*scale,.056*scale),kit.violet,upper,14)
    if chess:
        back = Vector((0,1,0))
        length = (b-a).normalized()
        side_axis = back.cross(length).normalized()
        verts,faces = base.make_ellipsoid((0,0,0),(1,1,1),12,6)
        piece(([b-length*.029+side_axis*p.x*.042+back*(.044+p.y*.014)*scale+
                 length*p.z*.056 for p in verts],faces),"353A3D",upper)
        # Buttoned sleeve vent, just a sliver of shirt at the wrist.
        line([b.lerp(c,t) for t in (.89,.91,.952,.964)],
             [.034,.036,.035,.032],"B4B2A4",elbow,1,14)
        line([b.lerp(c,t) for t in (.755,.79,.9,.92)],
             [.044,.045,.043,.041],wool,elbow,1,16)
        for t in (.79,.852):
            oval(b.lerp(c,t)+Vector((0,.043,0)),(.007,.004,.007),"252729",elbow,8)
    else:
        line([b.lerp(c,t) for t in (.68,.74,.775,.807,.85,.93,.956)],
             [.055,.06,.056,.046,.044,.042,.04],canvas_edge,elbow,1,16)
        line([b.lerp(c,t) for t in (.66,.71,.75,.79)],
             [.054,.062,.061,.053],canvas,elbow,1,16)
    # Frame used by ParkRivalPose. Y runs to the knuckles, Z faces the palm.
    along = (Vector(base.BONE_BY_NAME[hand].tail)-c).normalized()
    radial = Vector((-s*along.z,0,s*along.x)).normalized()
    palm = along.cross(radial)*s
    def at(x,y,z):
        return c+radial*x+along*y+palm*z
    # The inside of the cuff follows the forearm. The heel of the hand
    # takes over only at the pivot, even with a sharply bent wrist.
    line([b.lerp(c,.84),b.lerp(c,.965),c],[.027*scale,.026*scale,.024*scale],skin,elbow,.91,12)
    oval(c,(.024*scale,.022*scale,.024*scale),skin,hand)
    line([at(0,t,0) for t in (-.006,.014,.023,.048,.076,.089)],
         [r*scale for r in (.022,.027,.031,.039,.039,.034)],skin,hand,.56,12)
    for j in range(4):
        start = (.026-j*.0175)*scale
        length = [.072,.078,.071,.058][j]*(1 if chess else .94)
        for pose in ("Rest","Point","Take"):
            path = []
            for t in (0,.27,.55,.8,.95,1):
                x,y,z = start*(1+.11*t),.078+length*t,.012*t*t
                if not chess and j==2:
                    x -= .008*t*t
                if pose!="Rest" and j>0:
                    y = .078+.033*math.sin(2.75*t)
                    z = .043*(1-math.cos(2.5*t))*.56
                if pose=="Take" and j==0 and chess:
                    x,y,z = .026-.043*math.sin(1.55*t),.078+.05*t,.043*t*t
                path.append(at(x,y,z))
            add_digit(hand,path,[.009,.009,.0085,.008,.007,.004],skin,pose,poses,scale)
        if j==2 and chess and s<0:
            loop(at(start,.091,0),radial*.0095,palm*.0095,.0019,brass,hand,12)
        if chess:
            line([at(start*.46,.008,-.011),at(start*.7,.052,-.022+.005*abs(j-1.5)),at(start,.08,-.012)],
                 [.0004,.0016,.0003],"A08670",hand,sides=5)
            oval(at(start*.83,.066,-.021+.003*abs(j-1.5)),(.003,.002,.003),"A67A60",hand,6)
        else:
            for k in range(4):
                x = start*.68
                line([at(x,.002+.01*k,-.012),at(x+.003,.01+.01*k,-.019-.0017*k),
                      at(x+.002,.018+.01*k,-.015)],[.0004,.0009,.0002],shadow,hand,sides=4)
    for pose in ("Rest","Point","Take"):
        tip = (.047,.099,.024)
        if pose=="Take" and chess:
            tip = (.029,.128,.043)
        path = [at(*p) for p in ((.014,.017,.002),(.029,.04,.008),(.044,.064,.015),
                (.045,.084,.026),tip)]
        add_digit(hand,path,[.014,.018,.013,.01,.007],skin,pose,poses,scale)


def add_digit(hand,path,widths,skin,pose,poses,scale):
    geo = worker.tube(path,[r*scale for r in widths],8)
    if pose=="Rest":
        piece(geo,skin,hand)
    else:
        poses[hand,pose].update(zip(range(len(points)-len(geo[0]),len(points)),geo[0]))


def rival(chess):
    skin = "CEA488" if chess else "C38B6B"
    mouth,enamel = portrait(chess,skin)
    first = len(points)
    coat(chess,skin)
    poses = {(hand,pose):{} for hand in ("hand.L","hand.R") for pose in ("Point","Take")}
    for s in (-1,1):
        arm(chess,s,skin,poses)
    name = "ChessElder" if chess else "DraughtsElder"
    obj = kit.finish(name)
    mesh = obj.data
    for face in mesh.polygons:
        if face.vertices[0]>=first and len(face.vertices)==4:
            face.use_smooth=True
    kit.expressions(obj,mouth,enamel)
    for (hand,pose),targets in poses.items():
        if pose=="Take" and (hand=="hand.L" or not chess):
            continue
        key = obj.shape_key_add(name=pose+hand[-1],from_mix=False)
        for i,v in targets.items():
            key.data[i].co = v-obj.location
    for axis,amount,label in [(0,.005,"Glance"),(2,-.003,"Down")]:
        key = obj.shape_key_add(name=label,from_mix=False)
        for i in kit.pupils:
            key.data[i].co[axis] += amount
    key = obj.shape_key_add(name="Mutter",from_mix=False)
    for i in kit.whiskers:
        key.data[i].co.z += .002
    signature = hashlib.sha256()
    for key in mesh.shape_keys.key_blocks:
        key.value = 0
        for p in key.data:
            signature.update(("{:.6f},{:.6f},{:.6f};".format(*tuple(p.co))).encode("ascii"))
    tris = sum(len(f.vertices)-2 for f in mesh.polygons)
    assert tris < 27000 and all(k.value==0 for k in mesh.shape_keys.key_blocks[1:]),tris
    return {"name": name,"triangles": tris,"shapes": list(mesh.shape_keys.key_blocks.keys())[1:],
                "signature": signature.hexdigest()}


def export(folder):
    builder.reset_scene()
    group = bpy.data.collections.new("EXPORT_ParkRivals")
    bpy.context.scene.collection.children.link(group)
    root = bpy.data.objects.new("ROOT_Player",None)
    group.objects.link(root)
    builder.result = base.BuildResult(root,builder.create_armature(group,root),group,builder.create_shared_material())
    base.PALETTE["white"] = worker.hex_to_linear_rgba("FFFFFF")
    data = [rival(True),rival(False)]
    assert len(kit.palette)<=64
    atlas = base.atlas_kit.PixelCanvas(256,256)
    for shade,tile in kit.palette.items():
        for x in range(32):
            for y in range(32):
                grain = (x*31+y*7+x*y)%11-5+((x+y)%3-1)*2
                rgb = tuple(max(0,min(255,c+grain)) for c in bytes.fromhex(shade))
                atlas.put(tile%8*32+x,255-tile//8*32-y,(*rgb,255))
    folder.mkdir(parents=True,exist_ok=True)
    import textile_wear
    textile_wear.costume(atlas, kit.palette, (wool, wool_edge, canvas, canvas_edge, "403F3A", "50483E"))
    atlas.write_png(folder/"RivalsCloth.png")
    (folder/"ParkRivals.json").write_text(json.dumps(data,indent=2)+"\n",encoding="utf-8")
    worker.export_model(folder/"ParkRivals.fbx",builder.result)


if __name__=="__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--model-dir",type=Path,required=True)
    export(parser.parse_args(sys.argv[sys.argv.index("--")+1:]).model_dir)
