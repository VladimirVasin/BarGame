"""The passing mine cage. Moving parts are modelled about their actual pivots."""
import math

import bar_parts as bp
import interior_kit as kit


def shell(rows, sides=12):
    """Transverse XZ sections, in metres, from sole to crown."""
    vertices = [(x + rx*math.cos(math.tau*i/sides), y, z + rz*math.sin(math.tau*i/sides))
                for x, y, z, rx, rz in rows for i in range(sides)]
    faces = [tuple(range(sides)), tuple(reversed(range(len(vertices)-sides, len(vertices))))]
    for level in range(len(rows)-1):
        for i in range(sides):
            a = level*sides+i
            b = level*sides+(i+1) % sides
            faces.append((a, a+sides, b+sides, b))
    return vertices, faces


def oval(add, role, center, radii, rotation=(0, 0, 0)):
    rows = [(0, radii[1]*y, 0, radii[0]*w, radii[2]*w)
            for y, w in ((-1,.08),(-.79,.61),(-.38,.92),(.13,1),(.65,.77),(.93,.37),(1,.08))]
    add(role, kit.translated(bp.u_rotated(shell(rows), rotation), center))


def sculpt_face(add, role, width, jaw, skew):
    # A continuous facial envelope, with the eye hollows, nose, brow and
    # diagonal pull at the mouth sculpted into the same section as the temples.
    rows = ((-.072,.28,-.049,.046),(-.050,jaw/width,-.050,.062),(-.010,.88,-.051,.069),
            (.043,1,-.053,.073),(.087,1,-.061,.074),(.120,.88,-.066,.066),(.145,.62,-.064,.044))
    def section(y):
        for (v,w,z,r),(vv,ww,zz,rr) in zip(rows,rows[1:]):
            if y <= vv:
                t = max(0,(y-v)/(vv-v))
                return width*(w+(ww-w)*t), z+(zz-z)*t, r+(rr-r)*t
        return width*rows[-1][1], rows[-1][2], rows[-1][3]

    def centre(y):
        return skew*max(0,min(1,(.103-y)/.135))

    def eye_y(x):
        return .065+x*skew*6

    def mouth_y(x):
        if role == 'Witness':
            return -.011+.032*(max(0,-x)/.066)**1.4-.007*x/.066
        return -.009+x*skew*4

    def depth(x,y):
        w,z,r = section(y)
        local = x-centre(y)
        front = math.sqrt(max(0,1-(local/w)**2))
        def bump(dx,dy,wx,wy):
            return math.exp(-((dx/wx)**2+(dy/wy)**2))
        eye = abs(x)-width*.43
        h = eye_y(x)
        relief = -.025*bump(eye,y-h,.030,.023)
        relief += (.019 if role=='Drinker' else .013)*bump(eye,y-h-.024,.040,.012)
        relief += .030*bump(x-skew*.3,y-.038,.016,.038)
        relief += .017*bump(x-skew*.55,y-.021,.023,.013)
        relief += .013*bump(abs(local)-.052,y-.035,.027,.012)
        relief -= (.023 if role=='Witness' else .013)*bump(local+.050,y-.005,.025,.023)
        relief += .011*bump(x,y-mouth_y(x)+.008,.035,.007)
        return z+r*front+front*relief

    n, layers = 48, 32
    verts, faces = [], []
    for j in range(layers+1):
        y = rows[0][0]+(rows[-1][0]-rows[0][0])*j/layers
        w,z,r = section(y)
        for i in range(n):
            a = math.tau*i/n
            x = centre(y)+w*math.sin(a)
            verts.append((x,y,depth(x,y) if math.cos(a)>0 else z+r*math.cos(a)))
            if j:
                q = (j-1)*n+i
                k = (j-1)*n+(i+1)%n
                faces.append((q,k,k+n,q+n))
    faces += [tuple(reversed(range(n))),tuple(range(layers*n,(layers+1)*n))]
    add(role+'_Wax',(verts,faces))

    # Thin inlaid surfaces follow the concavity of each socket and the curled
    # lip. Their perimeter sits in the face; no separate eyeballs or lip blocks.
    def inset(finish, cx, cy, rx, ry, contour, lift):
        loops = []
        for radius, dz in ((.91,-.004),(1,lift),(.54,lift+.0018),(.04,lift+.0024)):
            ring = []
            for i in range(24):
                a = math.tau*i/24
                x = cx + rx*radius*math.cos(a)
                y = cy + contour(x) + ry*radius*math.sin(a)
                ring.append((x,y,depth(x,y)+dz))
            loops.append(ring)
        vertices = sum(loops,[])
        sides = [(j*24+i,j*24+(i+1)%24,(j+1)*24+(i+1)%24,(j+1)*24+i)
                 for j in range(3) for i in range(24)]
        add(role+'_'+finish,(vertices,sides+[tuple(reversed(range(24))),tuple(range(72,96))]))
    for side in (-1,1):
        x = side*width*.43
        inset('Hollow',x,0,.032,.016,eye_y,.001)
        inset('Ivory',x,-.001,.022,.008 if role!='Witness' or side<0 else .0025,eye_y,.0045)
        inset('Pitch',x-.006,-.001,.0055,.006,eye_y,.007)
    inset('Hollow',-.012 if role=='Witness' else 0,0,.051 if role=='Witness' else .031,.005,
          mouth_y,.002)


def passenger_faces(add):
    # Each shell replaces the facial atlas on this dream actor. The centre
    # is the mouth socket, forward is out of the face. Hair, ears and nape
    # still belong to the guest, and the cheeks meet the skull behind the ear.
    for role, width, jaw, skew in (('Witness',.090,.044,-.020),
                                   ('Drinker',.107,.078,.012), ('Lover',.083,.050,.016)):
        sculpt_face(add, role, width, jaw, skew)
    # Both ends bury into their respective cheeks. Runtime scales only the
    # length between them; the thin lower edge never thickens with the gap.
    rows = [(0,z,y,w,d) for z,y,w,d in
            ((0,0,.031,.045),(.18,-.014,.027,.039),(.52,-.033,.010,.019),
             (.79,-.012,.019,.033),(1,0,.028,.043))]
    vertices, faces = shell(rows)
    add('Cheek_Wax', ([(x,y,z) for x,z,y in vertices],faces))


def build_cage(add, box, fitting, link, grip):
    # Sunken open grating, with worn upper edges over the lamp. The perimeter
    # girders carry the posts around the broken corner instead of a solid skirt.
    for x in (-.94,.94):
        box('Cage_Oxide',(x,-.09,0),(.14,.21,2.20))
        box('Cage_Bare',(x,-.188,0),(.17,.026,2.21))
    for z in (-1.04,1.04):
        box('Cage_Oxide',(0,-.088,z),(1.99,.21,.12))
    for i in range(15):
        z = (i-7)*.136
        sag = .060*(1-(i/8)**2)
        link('Cage_ClockIron',(-.91,-.014,z),(-.16,-.014-sag,z),.049,.036)
        link('Cage_ClockIron',(-.16,-.014-sag,z),(.91,-.014,z),.049,.036)
    for x in (-.71,-.37,0,.37,.71):
        box('Cage_Steel',(x,-.083,0),(.036,.045,2.03))
    fitting('Roof','Cage_Oxide',(0,2.19,0),(2.02,.15,2.23))
    for x in (-.94,.94):
        box('Cage_ClockIron',(x,2.09,0),(.11,.15,2.20))
        for z in (-1.01,1.01):
            link('Cage_Oxide',(x,-.08,z),(x*.94,2.15,z*.99),.086,.086)
            box('Cage_Bare',(x,.06,z),(.13,.28,.13))
        # Short kick plates leave the people visible at eye height.
        box('Cage_Oxide',(x,.16,-.16),(.044,.29,1.68),(2,0,0))
        for z in (-.79,-.20,.48):
            box('Cage_Bare',(x*1.026,.21,z),(.015,.034,.035))
    # Mended expanded-metal screen across the far side, with a torn lower
    # edge. The near window remains open for the whole passing shot.
    for i in range(-4,5):
        z = i*.219
        top = 1.98
        bottom = .78+.17*math.cos(i*1.34)
        for side in (-1,1):
            end = max(-.99,min(.99,z+side*.54))
            link('Cage_Oxide',(.94,bottom,z),(.90,top,end),.026,.030)
    box('Cage_ClockIron',(.92,1.97,0),(.064,.075,2.03))
    for z in (-.88,-.39,.68):
        box('Cage_Worn',(.94,.45,z),(.055,.54,.33),(0,0,-5))
    for x in (-.70,-.41,-.12,.17,.46,.75):
        link('Cage_ClockIron',(x,1.93,1.02),(x+.09,2.14,1.02),.031,.034)
    box('Cage_Oxide',(0,1.93,1.02),(1.84,.049,.06))
    for z in (-.87,-.67,-.47):
        box('Cage_Wood',(0,.48,z),(1.74,.093,.185))
    for x in (-.64,.64):
        fitting('PostY','Cage_Steel',(x,.22,-.69),(.08,.45,.11))
    for level in range(6):
        y = .82+level*.147
        box('Cage_Wood',(.11,y,-.955),(1.52,.142,.071),(0,0,(level%3-1)*.85))
    for x in (-.57,.79):
        box('Cage_ClockIron',(x,1.16,-.994),(.058,.95,.052))
    # Two occiputs break through the rear planks, visible as the sightline
    # crosses the negative Z end. Dry ridges of paint run over hair and wood.
    for x,y,lean in ((-.25,1.45,-11),(.29,1.34,14)):
        oval(add,'Cage_Worn',(x,y,-1.006),(.157,.203,.113),(0,0,lean))
        oval(add,'Cage_Hollow',(x,y+.025,-1.054),(.123,.152,.091),(0,0,lean))
        for i in range(-2,3):
            oval(add,'Cage_Wood',(x+i*.041,y+.013,-1.118+abs(i)*.009),
                 (.014,.133-abs(i)*.012,.025),(5,0,lean+i*6))
        oval(add,'Cage_Wax',(x+.109,y-.041,-1.072),(.025,.052,.027),(0,0,lean-12))
        box('Cage_Worn',(x,y-.061,-1.145),(.16,.012,.016),(0,0,lean*.28))
    # The door shoe swings from a surviving strap under the leading corner.
    box('Shoe_Oxide',(0,-.12,0),(.044,.27,.063),(6,0,0))
    box('Shoe_Bare',(0,-.26,.036),(.133,.084,.176),(6,0,0))
    box('Cage_ClockIron',(-.87,-.33,.70),(.12,.07,.14))
    # Hinge off the bearer, a fork outside the cone, and one lamp swinging
    # about the pin. The grate can cast its real shadows onto the passengers.
    box('Cage_Steel',(-.46,-.095,-.28),(.29,.08,.10))
    for x in (-.135,.135):
        box('PitLamp_Bare',(x,-.13,0),(.026,.27,.032))
    box('Cage_ClockIron',(-.61,2.12,-1.10),(.11,.08,.44))
    fitting('Roof','PitLamp_ClockIron',(0,-.285,0),(.31,.08,.27))
    box('PitLamp_Glass',(0,-.238,0),(.19,.035,.16))
    for x in (-.13,.13):
        box('PitLamp_Bare',(x,-.235,0),(.018,.11,.22))
    x,y,z = (grip[k] for k in ('x','y','z'))
    oval(add,'Saloon_Bare',(x,y,z+.004),(.028,.023,.138))
    oval(add,'Saloon_Wax',(x-.004,y+.013,z),(.036,.033,.071),(0,0,18))
    for sign in (-1,1):
        oval(add,'Saloon_Wax',(x,y+.010,z+sign*.057),(.025,.019,.044),(sign*12,0,0))
    passenger_faces(add)
