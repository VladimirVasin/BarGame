"""Metric furniture for the eastern hairpin. +Z faces the customer."""
from itertools import pairwise
from math import cos, pi, sin, tau


def pipe(m, role, points, radius, sides=7):
    for a, b in pairwise(points):
        m.rod(role,a,b,radius,sides)


def hoop(m, role, x, y, z, radius, width, vertical=False, n=12):
    points = []
    for i in range(n+1):
        a = tau*i/n
        points.append((x+radius*cos(a),y+(radius*sin(a) if vertical else 0),
                       z+(0 if vertical else radius*sin(a))))
    pipe(m,role,points,width,5)


def flacon(m, role, x, y, z, h, r, neck, sides=9):
    profile=((0,.88),(.06,1),(neck,1),(neck+.12,.38),(.91,.35),(.92,.46),(1,.46))
    vertices=[(x+cos(2*pi*i/sides)*r*w,y+h*t,z+sin(2*pi*i/sides)*r*w)
              for t,w in profile for i in range(sides)]
    quads=[(k+i,k+(i+1)%sides,k+sides+(i+1)%sides,k+sides+i)
           for k in range(0,len(vertices)-sides,sides) for i in range(sides)]
    m.solid(role,vertices,quads+[tuple(range(sides)),tuple(range(len(vertices)-sides,len(vertices)))])


def wear(m, x, y, z, width, height, role):
    # Non-repeating chipped islands on a vertical finish.
    m.solid(role,[(x+u*width,y+v*height,z+d) for d in (0,.002)
                  for u,v in ((0,.3),(.21,0),(.55,.22),(.98,.15),(.81,.8),(.35,1),(.15,.69))],
            [tuple(range(7)),tuple(range(7,14))]+[(i,(i+1)%7,(i+1)%7+7,i+7) for i in range(7)])


def facade(m):
    b,r=m.box,m.rod
    b("Paint",(0,.444,1.578),(4.476,.886,.028))
    for s in (-1,1):
        for z,d in ((-1.26,.63),(.78,1.59)) if s==1 else ((0,3.15),):
            b("Paint",(s*2.244,.444,z),(.015,.886,d))
        b("SteelDark",(s*1.327,1.575,1.678),(.019,1.216,.015))
        for k in range(4):
            r("SteelRust",(s*1.61,2.271,1.65+k*.187),(s*1.61,2.284,1.65+k*.187),.021)
            wear(m,s*1.56-.08+.22*k,2.215+.012*k,2.382,.09,.025,"SteelRust")
        for y in (2.42,2.856):
            r("SteelRust",(s*1.628,y,2.393),(s*1.628,y,2.404),.016)
    for j in range(32):
        x=-2.21+(j*1.723)%4.20
        wear(m,x,.035+(j*.283)%.76,1.592,.036+.14*(j%5)/5,.016+.067*(j%7)/7,
             "Concrete" if j%3 else "SteelRust")
    for j in range(6):
        wear(m,-1.82+.018*j,1.89+.049*j,1.571,.035,.069,"Concrete")
    for x,y,w,h in ((1.57,1.34,.028,.051),(1.70,1.51,.041,.026),(1.79,1.36,.056,.014),(1.69,1.345,.035,.024)):
        wear(m,x,y,1.571,w,h,"Plaster")
    # Discarded caps and a few small cullet chips stay along the wall.
    for j in range(6):
        x=-1.32+j*.081
        r("SteelRust" if j%2 else "SteelLight",(x,.001,1.624+.04*(j%3)),(x,.010,1.624+.04*(j%3)),.016,9)
        r("GlassGreen",(.91+j*.054,.003,1.665),(.94+j*.046,.008,1.673+.02*(j%2)),.009,3)
    # Downpipe, wire bindings, service cable and screw-mounted rate card.
    pipe(m,"Roof",[(-2.11,.105,1.89),(-2.11,.25,1.67),(-2.11,2.53,1.67),(-2.11,2.74,1.58)],.056,10)
    for y in (.29,1.31,2.4):
        r("SteelRust",(-2.11,y,1.67),(-2.11,y+.034,1.67),.064,10)
        b("SteelDark",(-2.11,y,1.61),(.038,.025,.097))
    pipe(m,"Rubber",[(1.75,2.29,1.60),(2.06,2.29,1.60),(2.06,2.56,1.60),(.45,2.56,1.60)],.014)
    b("SteelDark",(2.06,2.42,1.62),(.18,.19,.10),.012)
    b("SteelDark",(-1.71,1.535,1.609),(.61,.40,.074),.014)
    b("Plaster",(-1.71,1.535,1.651),(.575,.367,.018))
    for x in (-1.97,-1.45):
        for y in (1.38,1.69):
            r("SteelRust",(x,y,1.656),(x,y,1.664),.009)
    # Short wall-mounted waiting seat and an open cut-down drum in a steel ring.
    for j in range(3):
        b("Timber",(1.824,.448,1.67+j*.129),(.798,.041,.121),.006)
    for x in (1.53,2.11):
        pipe(m,"SteelDark",[(x,.424,1.53),(x,.424,1.96),(x,.125,1.54)],.024)
    r("SteelRust",(-1.66,.104,1.81),(-1.66,.563,1.81),.158,14)
    r("Rubber",(-1.66,.563,1.81),(-1.66,.567,1.81),.145,14)
    for y in (.16,.43,.568):
        hoop(m,"SteelDark",-1.66,y,1.81,.153,.012)
    b("SteelDark",(-1.66,.28,1.625),(.12,.36,.14))
    # Polished counter nose, water rings and change tray behind the shutter plane.
    b("SteelLight",(0,1.011,1.784),(2.74,.018,.012),.003)
    for x,z,radius in ((-.68,1.58,.036),(-.569,1.56,.039),(-.2,1.59,.034),(-.18,1.604,.033),(.235,1.585,.031),(.47,1.63,.039),(.665,1.54,.034)):
        hoop(m,"SteelDark",x,1.0206,z,radius,.0008)



def backroom(m):
    b,r=m.box,m.rod
    # A high shelf of well-kept oddities. Shortest to tallest.
    for i in range(10):
        flacon(m,("GlassBrown","GlassClear","GlassGreen")[i%3],-.516+.192*i,1.708,-.975,
               .108+i*.026,.036+.009*(i%4),(.45,.67,.58)[i%3],(6,10,4,12)[i%4])
    b("Paint",(0,.54,-1.346),(4.05,1.08,.014))
    # Lamp cord and clean ceramic clock bezel.
    pipe(m,"Rubber",[(-.88,2.6,.94),(-.88,2.6,-1.31),(-.88,2.25,-1.31),(-1.15,2.25,-1.31),(-1.15,2.16,-1.31)],.011)
    r("SteelDark",(-1.15,1.97,-1.346),(-1.15,1.97,-1.281),.225,28)
    r("Plaster",(-1.15,1.97,-1.281),(-1.15,1.97,-1.271),.205,28)
    for i in range(12):
        a=tau*i/12
        r("Rubber",(-1.15+.17*cos(a),1.97+.17*sin(a),-1.269),
          (-1.15+.19*cos(a),1.97+.19*sin(a),-1.269),.006)
    # Kettle, sugar jar, bagged loaf and shortwave set.
    r("SteelLight",(-.36,1.069,-1),(-.36,1.252,-1),.105,12)
    r("SteelDark",(-.36,1.25,-1),(-.36,1.27,-1),.086,12)
    r("Rubber",(-.36,1.268,-1),(-.36,1.295,-1),.023)
    pipe(m,"Rubber",[(-.46,1.12,-1),(-.525,1.13,-1),(-.525,1.235,-1),(-.45,1.24,-1)],.012)
    r("SteelLight",(-.3,1.14,-1),(-.195,1.24,-1),.032)
    r("Plaster",(-.08,1.069,-.95),(-.08,1.204,-.95),.057,10)
    r("Steel",(-.08,1.204,-.95),(-.08,1.219,-.95),.063,10)
    b("Timber",(.15,1.131,-.98),(.24,.124,.15),.032)
    r("Fabric",(.23,1.16,-.98),(.318,1.226,-.98),.03)
    b("Timber",(.755,1.181,-1),(.518,.224,.174),.014)
    b("Rubber",(.755,1.181,-.91),(.476,.186,.017))
    for k in range(9):
        b("SteelDark",(.825,1.112+.017*k,-.898),(.279,.006,.01))
    for x in (.555,.622):
        r("SteelLight",(x,1.145,-.9),(x,1.145,-.872),.026,10)
    b("Plaster",(.584,1.22,-.895),(.11,.035,.01))
    r("SteelLight",(.9,1.283,-1),(1.17,1.578,-1),.005)
    flacon(m,"GlassBrown",1.204,1.069,-.98,.12,.073,.66)
    for i in (-1,0,1):
        r("GlassGreen",(1.204,1.167,-.98),(1.204+i*.067,1.36-.081*abs(i),-.98),.024,9)
    # Stool, jacket on a hook, brush, pan and cullet bin.
    r("Timber",(-1.44,.426,-.845),(-1.44,.48,-.845),.19,12)
    for s in (-1,1):
        for t in (-1,1):
            r("SteelDark",(-1.44+s*.144,.01,-.845+t*.144),(-1.44+s*.11,.444,-.845+t*.11),.018)
    r("SteelDark",(-1.735,1.73,-1.351),(-1.735,1.73,-1.232),.018)
    b("Fabric",(-1.735,1.323,-1.225),(.297,.825,.16),.065)
    for s in (-1,1):
        r("Fabric",(-1.735+s*.074,1.623,-1.195),(-1.735+s*.154,1.07,-1.138),.072,9)
    r("Timber",(1.72,.088,-1),(1.94,1.56,-1.18),.018)
    b("Rubber",(1.72,.054,-1),(.31,.102,.13))
    b("Steel",(1.76,.035,-.70),(.30,.06,.32))
    r("SteelDark",(1.76,.046,-.77),(1.76,.49,-.84),.014)
    r("SteelLight",(-1.67,.01,.03),(-1.67,.407,.03),.165,12)
    r("SteelDark",(-1.67,.408,.03),(-1.67,.412,.03),.159,12)
    # The can starts inside the rim. The crushed can drops into the next bay.
    for x,z in ((.079,1.225),(.535,.88)):
        for side in (-1,1):
            b("SteelDark",(x,.49,z+side*.106),(.183,.978,.012))
            b("Steel",(x+side*.086,.49,z),(.012,.978,.209))
        b("Rubber",(x,.859,z),(.163,.008,.192))
    # Side bench and mechanical scales, facing the opening.
    b("Timber",(1.66,.925,1.073),(.733,.073,.59),.008)
    for x in (1.38,1.94):
        for z in (.859,1.28):
            b("SteelDark",(x,.452,z),(.046,.90,.046))
    b("Steel",(1.58,1.04,1.027),(.39,.156,.345),.024)
    r("SteelDark",(1.524,1.20,1.163),(1.524,1.20,1.247),.133,20)
    r("Plaster",(1.524,1.20,1.247),(1.524,1.20,1.252),.116,20)
    r("Rubber",(1.524,1.20,1.256),(1.495,1.287,1.256),.005)
    r("SteelDark",(1.59,1.12,.951),(1.59,1.35,.951),.042)
    b("SteelLight",(1.59,1.368,.951),(.42,.035,.32),.014)
    b("Plaster",(-1.13,1.032,1.245),(.283,.043,.185),.008)
    r("Timber",(-1.23,1.06,1.242),(-1.04,1.06,1.284),.005)
    b("Rubber",(-.849,1.041,1.245),(.13,.061,.17),.01)
    for i in range(4):
        for j in range(4):
            b("Plaster",(-.894+.03*i,1.076,1.233+.023*j),(.023,.009,.016))
    b("Steel",(-.849,1.073,1.199),(.107,.008,.025))


def storage(m):
    b,r=m.box,m.rod
    # A low pallet and a tied canvas hood, drooping between the slats.
    for j in range(6):
        b("Timber",(-.466,.099,.25+j*.12),(.96,.033,.105))
    for x in (-.87,-.07):
        b("Timber",(x,.041,.553),(.074,.08,.737))
    for y in (.235,.482):
        b("Tare",(-.46,y,.54),(.705,.232,.48),.025)
        for k in (-1,1):
            b("Steel",(-.46,y+.072,.54+k*.24),(.69,.013,.019))
    for j in range(8):
        h=.672-.054*abs(j-3.5)/3.5+.016*cos(4*j)
        b("Fabric",(-.811+.1*j,h,.545),(.113,.091,.56),.018)
    for x in (-.73,-.16):
        pipe(m,"Timber",[(x,.146,.82),(x,.706,.79),(x,.706,.29),(x,.147,.25)],.009)
    # Empty inverted plastic tote on the free corner of the pallet.
    for x in (-.78,-.14):
        for z in (1.14,1.53):
            b("Tare",(x,.113,z),(.034,.226,.034))
    b("Tare",(-.46,.227,1.335),(.68,.031,.43),.008)
    for j in range(3):
        for sign in (-1,1):
            b("Tare",(-.46,.04+j*.063,1.335+.20*sign),(.668,.034,.025))
            b("Tare",(-.46+.322*sign,.04+j*.063,1.335),(.025,.034,.407))
    # Hand truck, tilted back onto the rear frame.
    for s in (-1,1):
        x=1.36+s*.195
        pipe(m,"Steel",[(x,.04,1.27),(x,1.10,1.08),(x,1.12,.94)],.022)
        r("Rubber",(x,1.12,1.02),(x,1.12,.91),.029)
        r("Rubber",(x,.134,1.15),(x+s*.072,.134,1.15),.13,12)
        r("SteelLight",(x,.134,1.15),(x+s*.08,.134,1.15),.065,10)
    for i in range(4):
        b("Steel",(1.36,.27+.203*i,1.229-.037*i),(.41,.054,.029))
    b("SteelDark",(1.36,.026,1.425),(.505,.044,.34))
    b("SteelRust",(2.06,.824,.539),(.056,.10,.092),.007)
    hoop(m,"SteelDark",2.052,.892,.54,.036,.008,True)
    for i in range(7):
        hoop(m,"SteelRust",1.88-i*.022,1-.043*i,1.835,.032,.005,True,6)
    for x,z in ((-1.59,1.269),(-1.245,1.245),(.52,.75)):
        r("Fabric",(x,.01,z),(x,.384,z),.162,9)
        r("Fabric",(x,.384,z),(x,.46,z),.14,9)
        for i in range(9):
            a=tau*i/9
            x1,z1=x+.094*cos(a),z+.094*sin(a)
            r("SteelLight",(x1,.43,z1),(x1+.015,.48+.024*sin(3*a),z1),.037,7)
        for j in range(4):
            hoop(m,"SteelDark",x,.09+.09*j,z,.164,.004,n=9)
    for i in range(46):
        x=-1.982+.084*i
        for j in range(3):
            r("GlassGreen",(x,0,1.76),(x+.064*sin(i+3*j),.098+.105*cos(i*j)**2,1.785+.026*j),.011,4)


def moving(make):
    for name,x,y,depth in (("Hour",-1.15,1.97,-1.259),("Minute",-1.15,1.97,-1.249)):
        m=make(name,(x,y,depth))
        length=.107 if name=="Hour" else .164
        m.box("Rubber",(0,length*.42,0),(.014,length,.007))
    m=make("Tray",(-.456,1.021,1.515))
    m.box("SteelLight",(0,.009,0),(.222,.018,.164),.006)
    m.box("SteelDark",(0,.018,0),(.196,.003,.14))
    m=make("Cup",(-.545,1.01,1.257))
    m.rod("Plaster",(0,.002,0),(0,.098,0),.044,14)
    m.rod("Timber",(0,.099,0),(0,.100,0),.039,14)
    hoop(m,"SteelDark",0,.099,0,.044,.004)
    pipe(m,"Plaster",[(-.037,.085,0),(-.078,.077,0),(-.075,.028,0),(-.038,.019,0)],.008)
    m=make("Wipe",(-.688,1.012,1.466))
    for j in range(6):
        m.box("Fabric",(-.076+j*.03,.009+.003*sin(j*3),0),(.035,.015,.116+.009*cos(j)),.005)
    m=make("Tin",(.079,.865,1.225))
    m.rod("SteelLight",(0,0,0),(0,.119,0),.034,10)
    m.rod("Steel",(0,.026,0),(0,.097,0),.035,10)
    m.rod("Rubber",(.013,.119,0),(.013,.12,0),.008,7)
