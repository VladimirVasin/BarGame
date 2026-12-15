"""Arch shelter, seven head fittings, tea and hand props for OrdinaryWorker in metres.
Run Blender in background with --factory-startup --python tools/build-city-arch-tea.py.
The head origin is 1.60 m on the neutral body. +Z faces out through the nose.
"""
from collections import defaultdict
from pathlib import Path
from math import asin, sin, cos, tau, pi
import sys
import bpy
from mathutils import Vector

ROOT = Path(__file__).resolve().parents[1]
sys.dont_write_bytecode = True
sys.path.insert(0, str(ROOT/'tools'))
from bar_parts import u_box, u_rotated_about, signed_volume, to_source

solids = defaultdict(list)
group = ''
iron, brass, rim = 'M463d33', 'Mba7833', 'Me8b85b'
wood, dark, grain = 'T735137', 'T423027', 'T906c49'
thread, red, blue = 'Fb99869', 'F823e30', 'F31434c'


def add(finish, shape, rotation=None, pivot=None):
    if rotation:
        shape = u_rotated_about(shape, rotation, pivot)
    assert signed_volume(shape) > 1e-13, (group, finish)
    solids[group+'_'+finish].append(shape)


def box(col, p, size, turn=None):
    add(col, u_box(p, size, min(.012, min(size)*.19)), turn, p)


def rings(col, p, profile, n=14, turn=None):
    x,y,z = p
    v = [(x+rx*cos(i*tau/n), y+h, z+rz*sin(i*tau/n)) for h,rx,rz in profile for i in range(n)]
    faces = [tuple(range(n)), tuple(range(len(v)-1,len(v)-n-1,-1))]
    for k in range(0,len(v)-n,n):
        for i in range(n):
            a,b = k+i,k+(i+1)%n
            faces.append((b,a,a+n,b+n))
    add(col,(v,faces),turn,p)


def bun(col, p, r, turn=None, n=10):
    x,y,z = r
    rings(col,p,[(y*sin(a),x*cos(a),z*cos(a)) for a in (-1.45,-.88,-.32,.32,.88,1.45)],n,turn)


def stem(col, a, b, r, end=None, n=7):
    a,b = Vector(a),Vector(b)
    d = (b-a).normalized()
    u = d.orthogonal().normalized()
    w = d.cross(u)
    end = r if end is None else end
    bevel=min((b-a).length*.18,r*.18,end*.36)
    profile = [(a,r*.84),(a+d*bevel,r),(b-d*bevel,end),(b,end*.8)]
    v = [tuple(c+s*(u*cos(i*tau/n)+w*sin(i*tau/n))) for c,s in profile for i in range(n)]
    faces = [tuple(reversed(range(n))), tuple(range(3*n,4*n))]
    for k in (0,n,2*n):
        for i in range(n):
            j=(i+1)%n
            faces.append((k+i,k+j,k+j+n,k+i+n))
    add(col,(v,faces))


def pipe(col, path, r):
    for a,b in zip(path,path[1:]):
        stem(col,a,b,r)


def face(day):
    global group
    group='Elder'+('StandingWarmer','SeatedWarmer','Sleeper','Listener','Conductor','Tailor','Relief')[day-1]
    hair=['Fcdc2a3','Fe4deca','Fcac7b9','Fd1cec4','Fe0d4b6','Fbcb9a8','Feae1cc'][day-1]
    shade=['F887862','Faba392','F777264','F98907f','F95856a','F7b786c','Fa39b87'][day-1]
    # Combed tufts, sideburns and a projecting pair of shaggy brows.
    for s in (-1,1):
        for i in range((3,5,2,3,4,2,4)[day-1]):
            lift = .033 if day==2 else 0
            bun(hair if i%3 else shade,(s*(.098+.005*(i%2)),.018+lift-.012*i,.031-.028*i),
                (.024+.008*(day==2),.045,.03),(-24+day*5,0,s*(7+day)),8)
        bun(hair,(s*.046,.039,.104),(.045,.009+(day%4)*.002,.014),
            (0,s*16,s*(-14+day*4)),9)
        # Each moustache parts above the animated mouth.
        length = (.061,.039,.048,.032,.067,.036,.062)[day-1]
        tilt = (22,33,9,0,-10,26,38)[day-1]
        bun(hair,(s*length*.84,-.066,.114), (length,.013+(day%2)*.007,.023),
            (0,s*14,-s*tilt),10)
        if day in (1,5,7):
            stem(hair,(s*.059,-.071,.107),(s*.093,-.092 if day!=5 else -.046,.09),.019,.006)
    # Never reuse a hat or beard silhouette, even in profile.
    if day==1:
        rings(red,(0,.105,-.012),[(-.044,.115,.111),(-.022,.125,.121),
              (.028,.117,.118),(.073,.086,.083),(.102,.030,.035)],16,(0,0,-9))
        bun(red,(.041,.205,-.024),(.038,.035,.038))
        for i in range(15):
            a=i*tau/15
            stem(thread,(.117*cos(a),.077-.017*cos(a),-.012+.115*sin(a)),
                 (.121*cos(a),.093-.017*cos(a),-.012+.118*sin(a)),.0028)
        bun(shade,(0,-.115,.074),(.068,.034,.049))
        for i in range(-2,3):
            bun(hair,(i*.023,-.124,.087),(.018,.036-.004*abs(i),.034),(7,0,-i*8),7)
    elif day==2:
        # Bare crown, a blown-out halo, round wire spectacles, forked goatee.
        for s in (-1,1):
            for i in range(3):
                stem(hair,(s*.084,.055,.02-i*.029),(s*(.157-i*.007),.076-.021*i,-.01-i*.043),.024,.003)
            lens=[(s*.046+.042*cos(i*tau/14),.002+.036*sin(i*tau/14),.133) for i in range(15)]
            pipe(iron,lens,.0038)
            stem(iron,(s*.087,.004,.132),(s*.112,.018,-.01),.0035)
            stem(hair,(s*.015,-.103,.08),(s*.034,-.205,.131),.031,.006)
        stem(iron,(-.014,.017,.137),(.014,.017,.137),.004)
    elif day==3:
        bun(blue,(0,.097,-.009),(.12,.083,.121),(-12,0,5))
        for j,col in enumerate((red,thread,blue,thread)):
            rings(col,(0,.045+.017*j,0),[(-.009,.12,.121),(.009,.119,.12)],16,(8,0,4))
        for i in range(11):
            a = (i-5)*.23
            bun(hair if i%2 else shade,(sin(a)*.076,-.132+.058*abs(a),.07+.038*cos(a)),
                (.032,.043,.036),(20,0,23*a),8)
    elif day==4:
        fur='F644c38'
        bun(fur,(0,.113,-.009),(.133,.084,.132))
        box(shade,(0,.088,.112),(.215,.076,.038),(-8,0,0))
        for s in (-1,1):
            bun(fur,(s*.127,.012 if s<0 else .134,0),(.034,.102,.072),(0,0,s*11))
            bun(hair,(s*.083,-.053,.061),(.028,.068,.036),(6,0,-s*16))
        pipe(fur,[(-.127,-.067,.028),(-.136,-.141,.064),(-.11,-.165,.08)],.005)
    elif day==5:
        hat='F483833'
        bun(hat,(-.01,.115,-.013),(.154,.069,.138),(0,0,14),14)
        bun(hat,(-.031,.18,-.01),(.014,.018,.015))
        for s in (-1,1):
            pipe(hair,[(s*.066,-.061,.114),(s*.102,-.067,.111),(s*.114,-.048,.111),
                       (s*.102,-.039,.107)],.009)
        bun(shade,(0,-.116,.074),(.038,.027,.038))
    elif day==6:
        # Creased felt porkpie with a turned-down brim and a patched band.
        hat='F685041'
        rings(hat,(0,.111,0),[(-.041,.135,.14),(.041,.111,.121),(.056,.083,.104)],16,(0,0,8))
        bun(hat,(0,.075,.015),(.185,.018,.176),(6,0,8),18)
        rings(blue,(0,.103,0),[(-.015,.134,.141),(.015,.129,.137)],16,(0,0,8))
        box(thread,(-.078,.096,.111),(.038,.021,.009),(0,-33,7))
        for i in (-1,0,1):
            stem(hair,(i*.031,-.106,.072),(i*.008,-.234,.154),.029,.005)
    else:
        cap='F434b40'
        bun(cap,(0,.101,.009),(.135,.061,.15),(5,0,-6),14)
        bun(blue,(0,.069,.128),(.116,.011,.082),(10,0,-5))
        box(thread,(.035,.114,.145),(.037,.023,.007),(4,18,-9))
        for s in (-1,1):
            for i in range(3):
                stem(hair,(s*.05,.035,.101),(s*(.098+.008*i),.05+.012*i,.104),.012,.002)
            bun(shade,(s*.05,-.098,.07),(.034,.066,.04),(0,0,-s*33))
            stem(hair,(s*.074,-.081,.091),(s*.012,-.153,.089),.023,.014)


def tea():
    global group
    group='Stand'
    # Origin at ground. Local -X faces the residents after the stand turns 180 degrees.
    for i in range(4):
        box(wood if i!=2 else grain,((i-1.5)*.142,.878,0),(.139,.044,1.6))
    for s in (-1,1):
        box(dark,(0,.815,s*.586),(.55,.082,.104))
        for r in (-1,1):
            box(wood,(r*.185,.403,s*.586),(.084,.817,.094),(0,0,r*7))
            stem(iron,(r*.217,.759,s*.586),(r*.14,.759,s*.586),.014)
        box(grain,(0,.216,s*.586),(.472,.078,.072))
    box(dark,(0,.249,0),(.072,.11,1.36))
    box(iron,(0,.91,.323),(.54,.019,.685))
    # Turned brass, squat skirt, domed lid and chimney.
    p=(0,.92,.327)
    rings(brass,p,[(h,r,r) for h,r in [(0,.151),(.018,.16),(.038,.158),(.066,.11),(.124,.098),
        (.149,.143),(.178,.16),(.255,.201),(.376,.219),(.465,.2),(.505,.16),(.525,.167)]],20)
    for y,r in ((.934,.162),(1.064,.148),(1.155,.201),(1.422,.171),(1.453,.178)):
        stem(rim,(0,y-.009,p[2]),(0,y+.009,p[2]),r,n=20)
    for s in (-1,1):
        pipe(rim,[(0,1.216,.327+s*.178),(0,1.205,.327+s*.267),
                   (0,1.335,.327+s*.292),(0,1.347,.327+s*.199)],.016)
        stem(dark,(0,1.204,.327+s*.268),(0,1.332,.327+s*.294),.024)
    pipe(rim,[(-.135,1.12,.327),(-.254,1.115,.327),(-.26,1.065,.327)],.022)
    stem(brass,(-.222,1.11,.327),(-.222,1.177,.327),.013)
    stem(dark,(-.222,1.177,.282),(-.222,1.177,.372),.011)
    stem(iron,(0,1.445,.327),(0,1.799,.327),.051,n=14)
    stem(brass,(0,1.775,.327),(0,1.8,.327),.064,n=14)
    stem(iron,(0,1.799,.327),(0,1.803,.327),.044,n=14)
    group='Lid'
    rings(brass,(0,0,0),[(0,.164,.164),(.021,.168,.168),(.064,.093,.093),(.069,.072,.072)],20)
    for s in (-1,1):
        stem(dark,(0,.04,.125*s),(0,.085,.125*s),.02)
    group='Radio'
    box(dark,(0,.147,0),(.208,.294,.442))
    box(wood,(-.102,.147,0),(.022,.259,.417))
    box(iron,(-.117,.151,.07),(.013,.216,.242))
    for i in range(11):
        box(grain,(-.128,.054+i*.019,.07),(.009,.006,.226))
    box(thread,(-.12,.206,-.127),(.014,.081,.121))
    for i in range(9):
        box(iron,(-.129,.224,-.175+i*.012),(.004,.024 if i%2 else .014,.004))
    pipe(iron,[(0,.279,.133),(0,.365,.125),(0,.365,-.126),(0,.279,-.131)],.013)
    pipe('M9a9a86',[(.059,.289,-.184),(.061,.504,-.215),(.031,.727,-.314)],.006)
    bun(iron,(.031,.727,-.314),(.012,)*3)
    group='Needle'
    box(red,(0,0,0),(.004,.06,.006))
    for group in ('Dial','Switch'):
        stem(brass,(.020,0,0),(-.020,0,0),.031)
        stem(iron,(-.018,0,0),(-.026,0,0),.022)
        box(thread,(-.027,.012,0),(.004,.019,.005))
    group='Seat'
    for s in (-1,1):
        for r in (-1,1):
            box(dark,(s*.189,.198,r*.158),(.042,.396,.046))
        for j in range(3):
            box(wood,(0,.072+.13*j,s*.191),(.475,.11,.03))
            box(grain,(s*.225,.072+.13*j,0),(.032,.11,.36))
        box(iron,(s*.173,.199,-.21),(.027,.372,.011))
    for i in (-1,0,1):
        box(grain,(i*.155,.407,0),(.15,.037,.416))
    group='Cup'
    rings('Mbbbaa4',(0,0,0),[(-.055,.048,.048),(-.045,.055,.055),(.054,.06,.06)],14)
    stem(blue,(0,.049,0),(0,.059,0),.062,n=14)
    stem(dark,(0,.058,0),(0,.061,0),.053,n=14)
    pipe('Mbbbaa4',[(.05,.04,0),(.09,.034,0),(.096,-.023,0),(.05,-.027,0)],.008)
    group='Spoon'
    stem(rim,(0,-.05,0),(0,.157,0),.007)
    bun(brass,(0,.175,0),(.023,.041,.009))
    group='Thread'
    stem(thread,(0,0,0),(0,0,1),.0016,n=6)
    group='Mitten'
    bun(red,(0,0,0),(.059,.036,.094))
    bun(red,(.052,0,.012),(.025,.023,.05),(0,37,0))
    box(blue,(0,0,-.073),(.101,.048,.041))
    for i in range(4):
        box(thread,(-.024+i*.015,.035,.018),(.004,.006,.027),(0,15,0))


# Tailored cloth, built in the same metre frame as the guard and bedding.
# A closed shell gives the inside its own normal, including the turned hems.
def sheet(col, at, normal, nx, ny, gauge=.009):
    n = Vector(normal).normalized() * (.5*gauge)
    vertices = [tuple(Vector(at(i/nx,j/ny)) + s*n)
                for s in (-1,1) for j in range(ny+1) for i in range(nx+1)]
    stride = nx+1
    count = stride*(ny+1)
    faces = []
    for j in range(ny):
        for i in range(nx):
            a = i+j*stride
            face = (a,a+1,a+stride+1,a+stride)
            faces.extend([face, tuple(k+count for k in reversed(face))])
    rim = [*range(nx), *(nx+j*stride for j in range(ny)),
           *(count-1-i for i in range(nx)), *((ny-j)*stride for j in range(ny))]
    for a,b in zip(rim,rim[1:]+rim[:1]):
        faces.append((b,a,a+count,b+count))
    if signed_volume((vertices,faces)) < 0:
        faces = [tuple(reversed(f)) for f in faces]
    add(col,(vertices,faces))


def tent():
    global group
    group = 'BrownTent'
    main, faded = ('Fad8c66','F886049')
    half = 1.08
    peak = 1.27
    for end in (-half+.04,half-.04):
        for s in (-1,1):
            stem(wood,(end,.031,s*.749),(end,peak-.02,0),.031,.022)
            stem(iron,(end,0,s*.742),(end,.076,s*.742),.045,.043)
        for k in range(3):
            stem(thread,(end-.032,peak-.038+k*.014,-.046),(end+.032,peak-.038+k*.014,.046),.009)
    stem(dark,(-half-.08,peak,0),(half+.08,peak,0),.032)
    for s in (-1,1):
        def panel(u,v):
            bow = sin(pi*u)
            fold = sin(pi*v)*(.033*cos(u*5*pi+v)+.019*sin(u*11*pi-v))
            return ((2*u-1)*half,peak+.029-(peak-.105)*v-.068*bow*v+.32*fold,
                    s*(.89*v+fold+.023*bow*v))
        slope = (0,.84,s*peak)
        sheet(main if s<0 else faded,panel,slope,18,7,.013)
        # Bound edges and a mismatched rectangular repair sewn into the sloped panel.
        for at in (0,.976):
            sheet(thread,lambda u,v: panel(at+.024*u,v),slope,1,7,.021)
        sheet(faded if s<0 else main,lambda u,v: panel(u,.943+.057*v),slope,18,1,.022)
        a = .26 if s<0 else .61
        sheet(red,lambda u,v: panel(a+u*.119,.51+v*.204),slope,3,3,.027)
        for i in range(5):
            u = a+.008+i*.023
            stem(dark,Vector(panel(u,.51))+Vector((0,.01,s*.013)),
                 Vector(panel(u+.006,.532))+Vector((0,.01,s*.013)),.0035)
        # Narrow triangular gable sections with a loose flap on the doorway.
        for side in (-1,1):
            width = .998 if side>0 else (.77 if s==1 else .25)
            def flap(u,v):
                return (side*(half-.009+.022*sin(u*3*pi)*v),peak+.019-v*(peak+.017),
                        s*(.002+v*.91)*(1-width*u))
            sheet(faded if side<0 else main,flap,(1,0,0),6,8)
            if side<0:
                pipe(thread,[flap(1,i/8) for i in range(9)],.008)
        # A weighted skirt closes the ground gap, including the rear corners.
        sheet(faded,lambda u,v: ((2*u-1)*half,.14*v,s*(.93-.04*v+.023*sin(pi*u))),
              (0,0,1),16,2)
    box(blue,(.09,.064,0),(1.81,.128,1.18))
    bun(thread,(-.46,.211,-.1),(.32,.114,.39),(-5,4,0))
    for j,col in enumerate((red,thread,red)):
        box(col,(.4,.15+j*.043,0),(.8,.044,1.14))


def windbreak(north):
    global group
    group = 'NorthCloth' if north else 'SouthCloth'
    side = 1 if north else -1
    # Top rope spans two posts lashed directly to the long terrace guard.
    def rope(u):
        return ((u-.5)*3.30,1.83-.20*u-.149*sin(pi*u),0)
    for i in (0,1):
        x,h,z = rope(i)
        stem(wood,(x,0,z),(x,h+.066,z),.034,.029)
        for y in (.545,1.03):
            pipe(thread,[(x-.034,y-.018,0),(x-.039,y+.036,side*.285),
                         (x+.032,y+.043,side*.285),(x+.034,y-.027,0),(x-.034,y-.018,0)],.012)
        for k in (-.02,0,.02):
            stem(thread,(x-.037,h+k,0),(x+.037,h+k,0),.013)
    pipe(thread,[rope(i/24) for i in range(25)],.012)
    def drape(u,v):
        x,h,_ = rope(u)
        return (x*.985,h-.014-v*(h-.135-.047*sin(5*pi*u+.3*side)),
                side*(sin(pi*u)*sin(pi*v)*.076+(.031*sin(12*pi*u+.8*v)+.017*sin(21*pi*u-v))*v))
    for j,col in enumerate(('F956944','F8c8570','F786753') if north else ('F405c60','F7a8980','F536b69')):
        sheet(col,lambda u,v: drape((j+u)/3,v),(0,0,1),12,9)
        sheet(dark,lambda u,v: drape((j+u)/3,.966+.034*v),(0,0,1),12,1,.016)
        if j:
            sheet(thread,lambda u,v: drape(j/3+.008*(u-.5),v),(0,0,1),1,9,.018)
    for i in range(12):
        u = (i+.35)/11.7
        x,y,z = drape(u,0)
        stem(iron,(x,y-.022,z-.013),(x,y-.022,z+.013),.019)
        pipe(thread,[(x,y-.02,-.014),(x,y+.027,-.01),(x,y+.027,.01),(x,y-.02,.014)],.006)
    for k,(a,b) in enumerate(((.094,.31),(.58,.65),(.80,.24))):
        sheet((blue,red,thread)[k],lambda u,v: drape(a+u*.087,b+v*.158),(0,0,1),4,4,.023)
    if north:
        def line(u):
            x,h,_=rope(u)
            return (x,h-.139-.081*sin(pi*u),-.133*sin(pi*u))
        pipe(thread,[line(i/18) for i in range(19)],.007)
        for i,u in enumerate((.23,.324,.59,.676)):
            x,y,z=line(u)
            col = blue if i<2 else red
            box(col,(x,y-.132,z),(.128,.274,.039))
            box(thread,(x,y-.042,z),(.136,.033,.043))
            bun(col,(x-.054,y-.267,z),(.124,.058,.035),(0,0,17))
            box(grain,(x,y+.006,z),(.022,.089,.062),(0,0,i*9))


def stair_chain():
    global group
    group = 'StairChain'
    # The two sloping rails return horizontally at the landing, 0.68 m either
    # side of centre. Sleeve each tube and pin the last link to its inner edge.
    steel, oxide = 'Me5d7b5', 'Mb39267'
    for side in (-1, 1):
        z = side * .68
        stem(oxide, (-.025, .90, z), (.058, .90, z), .058, n=10)
        stem(steel, (-.045, .857, z), (.044, .857, z), .015, n=6)

    # Equal arc spacing keeps the inside tips in contact. Alternating planes
    # leave a real opening through each bent rod, even viewed from below.
    radius = 1.36
    arc = asin(.64 / radius)
    for k in range(-9, 10):
        a = arc * k / 9
        centre = Vector((0, .855 + radius * (cos(arc) - cos(a)), radius * sin(a)))
        tangent = Vector((0, sin(a), cos(a)))
        twist = .35 + (k % 2) * pi / 2
        across = Vector((sin(twist), cos(a) * cos(twist), -sin(a) * cos(twist)))
        normal = tangent.cross(across)
        vertices, faces = [], []
        for i in range(12):
            b = (i % 6) * pi / 5 - pi / 2 + (i // 6) * pi
            radial = tangent * cos(b) + across * sin(b)
            bend = centre + tangent * (.024 if i < 6 else -.024) + radial * .0225
            for j in range(6):
                angle = j * tau / 6
                vertices.append(tuple(bend + .0095 * (radial * cos(angle) + normal * sin(angle))))
                p, q = i * 6, (i + 1) % 12 * 6
                nxt = (j + 1) % 6
                faces.append((p+j, q+j, q+nxt, p+nxt))
        add(oxide if k in (-7, -2, 5) else steel, (vertices, faces))


def shelter():
    global group
    tent()
    windbreak(False)
    windbreak(True)
    group='Bundle'
    for j in range(4):
        box('F7d8467' if j%2 else 'F59634e',(0,.047+j*.094,0),(.79-.017*j,.094,.48))
    for s in (-1,1):
        pipe(thread,[(s*.216,.014,-.24),(s*.216,.377,-.239),
                     (s*.216,.38,.239),(s*.216,.014,.24)],.013)
    group='Boxes'
    for i in (-1,1):
        x=.285*i
        for s in (-1,1):
            for t in (-1,1):
                box(dark,(x+s*.208,.211,t*.186),(.055,.422,.054))
            for j in range(4):
                box(wood,(x,.056+.101*j,s*.218),(.517,.091,.026))
                box(grain,(x+s*.249,.056+.101*j,0),(.026,.091,.411))
        box(wood,(x,.028,0),(.456,.054,.396))
    group='Bedroll'
    for j,col in enumerate((blue,thread,blue)):
        box(col,(0,.044+j*.088,0),(.708,.088,.43))
    stem(red,(-.314,.365,0),(.314,.365,0),.105,n=13)
    for x in (-.19,.19):
        stem(thread,(x-.017,.365,0),(x+.017,.365,0),.112,n=13)


def wind_keys(obj,name):
    # Use the same displacement function across seams, repairs, knots and hanging socks.
    # The top rope, posts and ties are pinned. Unity drives the flex from CityWindField.
    part,finish = name.split('_')
    if part not in ('NorthCloth','SouthCloth') or finish.startswith('M') or finish==wood:
        return
    obj.shape_key_add(name='Basis')
    key = obj.shape_key_add(name='Gust')
    for vert in key.data:
        x,z,y = vert.co
        u = max(0,min(1,x/3.3+.5))
        top = 1.83-.20*u-.149*sin(pi*u)
        dip = max(0,min(1,(top-y-.05)/1.38))
        offset = .106*dip*sin(pi*u)*(.81+.19*cos(11*u))
        if part=='NorthCloth' and z<-.066:
            offset = .068*max(0,min(1,(top-y-.205)/.31))
        vert.co.y += offset
        vert.co.z += .20*offset


def write():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    for d in range(1,8):
        face(d)
    tea()
    stair_chain()
    shelter()
    root=bpy.data.objects.new('ArchTea',None)
    bpy.context.collection.objects.link(root)
    for name,pieces in sorted(solids.items()):
        verts,faces=[],[]
        for solid in pieces:
            points,polys=to_source(solid)
            faces.extend(tuple(len(verts)+i for i in face) for face in polys)
            verts.extend(points)
        mesh=bpy.data.meshes.new(name)
        mesh.from_pydata(verts,[],faces)
        mesh.update()
        assert not mesh.validate(),name
        uv=mesh.uv_layers.new(name='UVMap')
        pitch={'M':.45,'F':.27,'T':1.1}[name.split('_')[1][0]]
        for poly in mesh.polygons:
            normal=max(range(3),key=lambda a:abs(poly.normal[a]))
            a,b=[i for i in range(3) if i!=normal]
            for k in poly.loop_indices:
                v=mesh.vertices[mesh.loops[k].vertex_index].co
                uv.data[k].uv=(v[a]/pitch,v[b]/pitch)
        obj=bpy.data.objects.new(name,mesh)
        bpy.context.collection.objects.link(obj)
        obj.parent=root
        wind_keys(obj,name)
    bpy.ops.object.select_all(action='SELECT')
    bpy.ops.export_scene.fbx(filepath=str(ROOT/'Assets/Resources/City/ArchTea.fbx'),use_selection=True,
        object_types={'EMPTY','MESH'},axis_forward='-Z',axis_up='Y',apply_scale_options='FBX_SCALE_ALL',
        bake_space_transform=False,add_leaf_bones=False,bake_anim=False,mesh_smooth_type='FACE')
    print('ARCH TEA OK',len(solids),'batches')

write()
