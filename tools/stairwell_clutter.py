"""Discarded household things in the ordinary walk-up. Metres, Y up."""

from math import cos, sin, tau, hypot

import interior_kit as kit


def rod(start, end, radius, sides=6):
    # Map the lathe axis onto the segment in Blender coordinates.
    x, h, z = start
    dx, dh, dz = (b - a for a, b in zip(start, end))
    length = hypot(dx, dh, dz)
    planar = hypot(dx, dz)
    u, v = (dx / planar, dz / planar) if planar else (1, 0)
    c, s = dh / length, planar / length
    verts, faces = kit.lathe([(radius, 0), (radius, length)], sides)
    return [(x + u*(a*c + t*s) - v*b, z + v*(a*c + t*s) + u*b, h - a*s + t*c)
            for a, b, t in verts], faces


def tyre():
    # Open centre, with a flat contact patch at the bottom.
    verts, faces = [], []
    for i in range(16):
        a = tau*i/16
        for r, width in ((.132, -.016), (.158, -.016), (.158, .016), (.132, .016)):
            verts.append((r*cos(a), -width, r*sin(a)))
        for j in range(4):
            k = (j+1) % 4
            faces.append((4*i+j, 4*((i+1) % 16)+j, 4*((i+1) % 16)+k, 4*i+k))
    return verts, faces


def under_stairs(groups, box, move, turn):
    def add(finish, geometry):
        groups[finish].append(geometry)

    def tube(finish, a, b, r):
        add(finish, rod(a, b, r))

    # Old carrycot. Its lip, dark lining and fan-shaped hood are visible from above.
    def pram(finish, geometry):
        add(finish, move(turn(geometry, 24), (.92, 0, -1.655)))

    def frame(finish, a, b, r):
        pram(finish, rod(a, b, r))

    for x in (-.31, .31):
        frame("Steel", (x,.158,-.31), (x,.158,.31), .014)
        for side in (-1, 1):
            z = side*.273
            pram("Iron", move(tyre(), (x,.158,z)))
            for i in range(4):
                a = tau*i/8
                dx, dy = .14*cos(a), .14*sin(a)
                pram("Ivory", rod((x-dx,.158-dy,z), (x+dx,.158+dy,z), .004, 4))
            frame("Brass", (x,.158,z-.03), (x,.158,z+.03), .034)
            frame("Ivory", (x,.158,side*.235), (-x,.522,side*.235), .013)
    for side in (-1, 1):
        z = side*.234
        frame("Brass", (0,.34,z-.022), (0,.34,z+.022), .026)
        frame("Ivory", (.27,.495,z), (.59,.965,z), .014)
        frame("Ivory", (.59,.958,z), (.59,.958,0), .015)
    frame("Mat", (.59,.958,-.17), (.59,.958,.17), .024)
    pram("Leather", kit.prism([(-.445,.75), (-.412,.56), (-.32,.49), (.33,.49),
                               (.418,.55), (.454,.75)], .445))
    pram("Ivory", box((.86,.028,.451), (0,.56,0), .01))
    pram("Ivory", box((.913,.044,.467), (0,.756,0), .014))
    pram("Mat", box((.865,.018,.409), (0,.779,0), .007))
    pram("Paper", turn(box((.271,.048,.341), (-.251,.807,0), .023), -7))
    # A forgotten rag folded over the foot end, one corner hanging lower.
    cloth = [(-.493,.515),(-.469,.771),(-.428,.783),(-.276,.839)]
    verts, faces = kit.prism(cloth + [(x-.009,y+.011) for x,y in reversed(cloth)], .206)
    pram("Grime", ([(x, z-.041, y+z*.52 if y < .6 else y) for x,z,y in verts], faces))
    # Segmented cloth over the ribs, open toward the foot of the cot.
    arc = [(.451,.765), (.435,.908), (.381,1.015), (.28,1.097),
           (.148,1.132), (.027,1.125), (-.045,1.098)]
    inside = [(x-.016, y-.015) for x,y in arc]
    pram("Leather", kit.prism(arc + inside[::-1], .47))
    for side in (-1, 1):
        z = .233*side
        hinge = (.114, .769)
        pram("Leather", move(kit.prism([hinge]+arc, .016), (0,0,z)))
        for x,y in arc[2::2]:
            frame("Brass", (*hinge,z), (x,y,z), .009)
        frame("Ivory", (*hinge,z-.024), (*hinge,z+.024), .031)
    frame("Ivory", (*arc[-1],-.24), (*arc[-1],.24), .012)

    # Collapsed umbrella stroller pushed toward the back. Paired hooked handles.
    for x in (.59, .975):
        for z in (-.706, -.446):
            tube("Iron", (x-.033,.075,z), (x+.033,.075,z), .075)
            tube("Ivory", (x-.036,.075,z), (x+.036,.075,z), .027)
        tube("Steel", (x,.075,-.446), (x,.74,-.724), .015)
        tube("Ivory", (x,.075,-.706), (x,1.015,-.32), .016)
        tube("Mat", (x,1.005,-.325), (x,1.047,-.21), .023)
        tube("Mat", (x,1.047,-.22), (x,.975,-.17), .022)
    seat = kit.prism([(-.18,.745), (-.108,.314), (.04,.24), (.158,.80), (.015,.87)], .375)
    add("Door", move(turn(seat, -90), (.782,0,-.556)))
    for a,b in ((.59,.975), (.975,.59)):
        tube("Steel", (a,.18,-.685), (b,.743,-.733), .012)

    # Wooden crutches. Rubber ferrules on the slab, pads against the right wall.
    for foot, depth, lean, height in ((1.55,-2.145,.12,1.31), (1.7,-1.81,.015,1.41)):
        def point(t, offset=0):
            return (foot+(1.831-foot)*t+.32*offset, height*t, depth+lean*t+offset)
        tube("Mat", point(.004), point(.07), .026)
        tube("Brass", point(.06), point(.385), .019)
        for sign in (-1, 1):
            tube("Brass", point(.31), point(.55,.069*sign), .014)
            tube("Brass", point(.54,.069*sign), point(1,.093*sign), .014)
        for t in (.14,.2,.26,.35):
            add("Iron", rod(point(t,-.022), point(t,.022), .006, 4))
        tube("Joinery", point(.643,-.079), point(.643,.079), .022)
        tube("Ivory", point(1,-.129), point(1,.129), .034)
        tube("Leather", point(1.012,-.106), point(1.012,.106), .032)

    # Slatted box behind the wheels, with the loose lid propped against the wall.
    add("Mat", box((.497,.309,.404), (1.457,.155,-.595), .009))
    for y in (.062,.242):
        add("Joinery", box((.54,.108,.024), (1.457,y,-.806), .003))
    for x in (1.232,1.678):
        add("Oxide", box((.048,.327,.021), (x,.164,-.827), .003))
    add("Joinery", move(kit.prism([(-.098,0),(-.067,0),(.112,.854),(.083,.86)],.45),
                         (1.772,0,-1.09)))

    def bottle(x, y, z, finish, fallen=None):
        def place(material, profile):
            verts, faces = kit.lathe(profile, 6)
            if fallen is not None:
                verts = [(c,b,-a) for a,b,c in verts]
            add(material, move(turn((verts, faces), fallen or 0), (x,y,z)))
        place(finish, [(.032,0),(.04,.009),(.04,.172),(.016,.214),
                       (.014,.277),(.019,.28),(.019,.293),(.01,.293),(.01,.273)])
        place("Paper", [(.041,.052),(.041,.133)])

    # A cluster caught between the bags and the wheel, one under the axle,
    # and a single empty that rolled round the corner toward the notice board.
    bottle(.346,0,-1.878,"Door")
    bottle(.293,0,-1.966,"Oxide")
    bottle(.687,.04,-1.967,"Door",-47)
    bottle(1.516,.04,-2.294,"Steel",151)
    bottle(2.146,.04,-2.552,"Oxide",-17)
    bottle(1.36,.3095,-.652,"Steel")
    bottle(1.45,.3095,-.571,"Door")

    # Behind the prams the pile rises into the low end of the stair.
    # One drawer left out, a crooked old television and a bundle of newspapers.
    def piece(finish, size, center, yaw=0, cut=0):
        add(finish, move(turn(box(size, cut=cut), yaw), center))

    piece("Joinery", (1.04,.78,.622), (1.299,.39,.363), cut=.013)
    piece("Leather", (1.088,.045,.673), (1.299,.8025,.355), cut=.009)
    for y,z in ((.16,.034), (.397,.034), (.637,-.095)):
        piece("Oxide", (.964,.211,.028), (1.299,y,z), cut=.006)
        for x in (.994,1.604):
            piece("Brass", (.119,.024,.026), (x,y,z-.026))
    for x in (.827,1.771):
        piece("Joinery", (.021,.197,.153), (x,.631,-.013))
    piece("Mat", (.94,.16,.141), (1.3,.612,-.012))
    # Keep the set and its knobs in one local frame.
    def tv(finish, size, center, cut=0):
        add(finish, move(turn(box(size, center, cut), 11), (1.219,.825,.343)))

    tv("Iron", (.58,.425,.382), (0,.2125,0), .028)
    tv("Joinery", (.616,.44,.137), (0,.229,-.157), .012)
    tv("Steel", (.443,.35,.051), (-.054,.224,-.229), .02)
    tv("Door", (.406,.306,.044), (-.054,.224,-.253), .021)
    for y in (.188,.299):
        tv("Ivory", (.053,.053,.041), (.232,y,-.229), .009)
    for i in range(4):
        piece(("Paper","Grime")[i%2], (.24,.04,.32), (1.671,.845+i*.04,.315), i*6-12, .003)

    # Sagging striped mattress wedged against a stack of cartons.
    for y, yaw in ((.205,5), (.615,-3), (1.025,8)):
        piece("Mat", (.777,.41,.427), (.295,y,.414), yaw)
    def mattress(finish, size, center, cut=0):
        vertices, faces = box(size, center, cut)
        add(finish, ([(x, z+.189*h, h) for x,z,h in vertices], faces))

    mattress("Paper", (.838,1.54,.156), (.258,.77,-.126), .049)
    for x in (-.089,.081,.251,.421,.591):
        mattress("Grime", (.031,1.45,.008), (x,.77,-.205))
    for x in (-.004,.166,.336,.506):
        for y in (.842,1.263):
            mattress("Mat", (.026,.021,.009), (x,y,-.205))
    mattress("Leather", (.842,.032,.158), (.258,1.356,-.126), .005)

    # An old chair trapped sideways between the rail and the folded pushchair.
    def chair(finish, size, center, cut=0):
        add(finish, move(turn(box(size, center, cut), 23), (.117,0,-.769)))

    for x in (-.197,.197):
        chair("Joinery", (.038,.45,.038), (x,.225,-.19))
        chair("Joinery", (.038,.954,.038), (x,.477,.19))
    chair("Leather", (.466,.084,.452), (0,.463,0), .016)
    chair("Joinery", (.466,.126,.051), (0,.904,.19), .011)
    for x in (-.09,0,.09):
        chair("Brass", (.024,.36,.025), (x,.673,.19))
    # Weighted sacks with gathered necks, and a loose bundle at the open edge.
    def sack(finish, x, y, z, width, height, depth):
        shape = kit.lathe([(.32,0),(.49,.1),(.5,.48),(.39,.75),(.081,.92),(.144,1)], 7)
        vertices, faces = kit.scaled(shape, (width, depth, height))
        # Slump toward the neighbouring object. Keep the bottom ring flat.
        lean = -.135 if finish == "Iron" else .118
        verts = [(a+lean*h, b-.09*h, h*(1+.51*a-.28*b)) for a,b,h in vertices]
        add(finish, move((verts, faces), (x,y,z)))

    sack("Grime", .109,.505,-.831,.404,.444,.318)
    sack("Iron", .096,0,-1.364,.503,.72,.526)
    sack("Mat", .188,0,-1.749,.319,.393,.304)
    sack("Grime", 1.424,0,-1.022,.356,.447,.327)
    # The bundle has slipped forward against the foot of the rail.
    for i, yaw in enumerate((27,19,24,15)):
        piece(("Grime","Paper")[i%2], (.312,.046,.361), (.088+i*.009,.023+i*.046,-2.212),
              yaw, .004 if i == 3 else 0)
    piece("Mat", (.014,.192,.393), (.119,.096,-2.211), 22)

    def page(finish, x, z, yaw, width, depth, lift):
        # Uneven hem, shallow crease and one curled corner. The central span
        # rests on the slab even where the free edge rises clear of it.
        fold = [(-.5*width,.007), (-.33*width,.0), (.24*width,.0), (.5*width,lift)]
        verts, faces = kit.prism(fold + [(a,b+.003) for a,b in reversed(fold)], depth)
        verts = [(a+.016 if a>0 and b>0 else a, b, h*.3 if a>0 and b<0 else h)
                 for a,b,h in verts]
        add(finish, move(turn((verts,faces),yaw), (x,0,z)))

    page("Paper", .189,-2.457,-26,.298,.206,.024)
    page("Paper", .471,-2.564,43,.164,.123,.013)
    page("Grime", .765,-1.815,-18,.232,.169,.022)
    page("Paper", 1.575,-1.993,63,.197,.151,.019)
    for x,z,yaw,length in ((-.158,-2.42,14,.076), (.344,-2.695,-19,.048),
                           (.705,-2.34,8,.063), (1.818,-2.449,-38,.114),
                           (1.74,-2.335,29,.056), (2.42,-2.399,14,.034)):
        piece("Grime", (length,.005,.036), (x,.0025,z), yaw)
