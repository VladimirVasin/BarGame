"""The two branches, rolling contacts and station in dream-set metres."""
import math

import bar_parts as bp
import interior_kit as kit
from opening_nightmare_mine_cage import build_cage

LINE = dict(lane=2.8, arrival=-91., departure=-202., otherStart=-91.6, floor=.10,
            grade=1.70/31, gripHeight=3.30, wheelZ=-89.1,
            stations=[-188., -157., -136., -116., -101.], rollerRadius=.21, weightZ=-86.95, weightY=2.05, idlerRadius=.23, braceGrip=dict(x=-.075, y=1.20, z=.27))


def cable_y(z):
    return LINE['floor'] + (LINE['arrival'] - z)*LINE['grade'] + LINE['gripHeight']


def build_line(add, box, fitting, cable):
    def link(name, a, b, width, height):
        dx, dy, dz = (q-p for p, q in zip(a, b))
        length = math.sqrt(dx*dx + dy*dy + dz*dz)
        box(name, tuple((p+q)*.5 for p, q in zip(a, b)), (width, height, length),
            (-math.degrees(math.asin(dy/length)), math.degrees(math.atan2(dx, dz)), 0))

    # Bowed hanger ends at the actual jaw on the moving line.
    h = LINE['gripHeight']
    fitting('Carriage', 'Hanger_Steel', (0, 2.32, 0), (.42, .17, .45))
    for z in (-.13, .13):
        path = [(0, 2.33, z), (.18, 2.62, z), (.18, h-.25, z), (0, h-.11, z)]
        for a, b in zip(path, path[1:]):
            link('Hanger_Steel', a, b, .065, .08)
    fitting('Grip', 'Hanger_Bare', (0, h-.045, 0), (.18, .20, .41))
    # Kept in pivot space for a single wheel and shared guide rollers.
    radius = LINE['lane']/2
    fitting('Bullwheel', 'Wheel_Oxide', (0, 0, 0), (2*radius, .085, 2*radius))
    fitting('Hub', 'Wheel_Bare', (0, 0, 0), (.31, .16, .31))
    for n in range(4):
        box('Wheel_Steel', (0, 0, 0), (.08, .10, radius*1.9), (0, n*45, 0))
    roller = kit.scaled(cable['Roller'], (.60, .095, .60))
    add('Roller_Bare', bp.u_rotated(roller, (0, 0, 90)))
    box('Roller_Oxide', (0, .10, .10), (.198, .065, .065), (45, 0, 0))
    end = LINE['wheelZ']
    # The blind ends disappear into the far rock face. Sample each sagging
    # span once: the renderer and the moving grips use exactly the same chords.
    profile = []
    supports = [-228.] + LINE['stations']
    for lo, hi in zip(supports, supports[1:]):
        for i in range(8):
            u = i/8
            z = lo+(hi-lo)*u
            profile.append((z, cable_y(z)-.075*(hi-lo)*u*(1-u)))
    last = supports[-1]
    profile.append((last, cable_y(last)))
    LINE['profileZ'], LINE['profileY'] = map(list, zip(*profile))
    for x in (0, -LINE['lane']):
        for (z, y), (zz, yy) in zip(profile, profile[1:]):
            lo, hi = LINE['stations'][1:3]
            if lo <= z < hi:
                if x == 0:
                    # Author the moving bay along its chord. Extra local Y
                    # stretch deepens the sag without shifting either axle.
                    angle = math.atan(LINE['grade'])
                    def in_bay(at, height):
                        dy, dz = height-cable_y(lo), at-lo
                        return 0, dy*math.cos(angle)+dz*math.sin(angle), dz*math.cos(angle)-dy*math.sin(angle)
                    link('Flex_Bare',in_bay(z,y),in_bay(zz,yy),.046,.046)
            else:
                link('Line_Bare', (x,y,z), (x,yy,zz), .046,.046)
        link('Tangent_Bare', (x,0,0), (x,cable_y(end)-cable_y(last),end-last), .046,.046)

    for i in range(24):
        def rim(n):
            a = math.pi*n/24
            z = end + radius*math.sin(a)
            return -radius + radius*math.cos(a), cable_y(z), z
        link('Return_Bare', rim(i), rim(i+1), .046, .046)
    for z in LINE['stations'] + [end]:
        top = cable_y(z)+.82
        foot = -12.4 if z < -104 else -.1
        for x in (-4.70, 1.99):
            fitting('PostY', 'Line_Steel', (x,(top+foot)/2,z), (.18,top-foot,.21))
            box('Line_Stone', (x,foot+.12,z), (.62,.36,.65))
        fitting('BeamX', 'Line_Steel', (-1.36, top, z), (6.9, .19, .19))
        if z < -104:
            sill = cable_y(z)-h-1.4
            fitting('BeamX','Line_Steel',(-1.36,sill,z),(6.9,.17,.17))
            for x in (-4.70,1.99):
                link('Line_Steel', (x,-6.7,z), (-1.36,sill,z), .12,.12)
        if z != end:
            for x in (0, -LINE['lane']):
                fitting('PostY', 'Line_Steel', (x-.19, top-.30, z), (.09, .62, .13))
                box('Line_Bare', (x-.10, cable_y(z)+LINE['rollerRadius'], z), (.27, .075, .075))

    # The return axle hangs from a sliding crosshead. A separate quarter-turn
    # idler takes its haul rope down into the guided stack, clear of the exit.
    x, y = -radius, cable_y(end)
    wz, wy, r = LINE['weightZ'], LINE['weightY'], LINE['idlerRadius']
    top = y+.67
    for side in (-1,1):
        xx = x+side*.48
        fitting('ChannelZ','Line_Steel',(xx,y+.77,(end+wz)/2),(.12,.17,wz-end+1.12))
        box('Return_Bare',(xx,y+.67,end),(.23,.12,.59))
        box('Line_Steel',(xx,top*.5,wz),(.085,top,.12))
        box('Line_Stone',(xx,.09,wz),(.33,.27,.40))
    box('Line_Steel',(x,top+.10,wz),(1.10,.14,.21))
    box('Line_Steel',(x+.48,3.08,wz-.15),(.10,.12,.35))
    fitting('Roof','Line_Steel',(x+.48,3.07,wz-.35),(.30,.10,.30))
    box('StationLamp_Glass',(x+.48,3.005,wz-.35),(.19,.044,.17))
    fitting('Carriage','Return_Oxide',(x,y+.51,end),(1.16,.23,.57))
    for dy in (.20,.42):
        fitting('Hub','Return_Bare',(x,y+dy,end),(.39,.08,.39))
    fitting('Hub','Return_Steel',(x,y+.26,end),(.21,.29,.21))
    box('Return_Steel',(x,y+.56,end+.25),(.15,.26,.15))
    # The two straight leads have fixed ends at the sheave and scale from there.
    iz = wz-r
    ropeY = top+r
    link('Haul_Bare',(0,0,0),(0,0,end+.25-iz),.027,.027)
    link('Tail_Bare',(0,0,0),(0,wy-top,0),.027,.027)
    for i in range(10):
        def bend(n):
            a = math.pi*n/20
            return x,top+r*math.cos(a),iz+r*math.sin(a)
        link('Line_Bare',bend(i),bend(i+1),.027,.027)
    link('Return_Bare',(x,y+.59,end+.25),(x,ropeY,end+.25),.05,.05)
    add('Idler_Oxide', bp.u_rotated(kit.scaled(cable['Roller'], (r/.35,.13,r/.35)), (0,0,90)))
    box('Line_Bare',(x,top,iz),(.94,.075,.075))
    for side in (-1,1):
        box('Line_Steel',(x+side*.34,top,iz+.10),(.12,.23,.39))
    for i in range(4):
        fitting('Weight','Ballast_ClockIron',(0,-.17-i*.18,0),(.76,.17,.41))
    box('Ballast_Oxide',(0,-.34,0),(.13,.71,.47))
    box('Ballast_Bare',(0,-.055,0),(.32,.11,.26))
    box('Cabin_Bare', (0,1.93,.59), (1.55,.033,.033))
    for x in (-.75,.75):
        box('Cabin_Steel', (x,2.035,.59), (.035,.21,.04))
    # Moving-cabin lamp, liquid column and spreading irregular wet patch.
    # Each mesh has its own material role and local pivot.
    # A worn timber seat back catches the sidelight behind the faces.
    grip = LINE['braceGrip']
    # A short seat-side grab rail lets the standing guest brace below her
    # shoulder. The steel feet and the worn cylinder share the grip centre.
    x, y, z = (grip[k] for k in ('x','y','z'))
    for end_z in (z-.23, z+.23):
        fitting('PostY','Saloon_Steel',(x,y*.5,end_z),(.037,y,.037))
        box('Saloon_Steel',(x,.020,end_z),(.115,.04,.115))
    bar = bp.u_tapered_cylinder((0,0,0),(.020,.25,.020),1.,12)
    add('Saloon_Bare',kit.translated(bp.u_rotated(bar,(90,0,0)),(x,y,z)))
    build_cage(add, box, fitting, link, grip)
    fitting('Roof', 'PartyLamp_Steel', (0, .04, 0), (.30, .07, .22))
    box('PartyLamp_Glass', (0, -.008, 0), (.19, .04, .13))
    add('Pour_Liquor', bp.u_tapered_cylinder((0, -.5, 0), (.016, .5, .016), .68, 8))
    add('Spill_Wet', bp.u_tapered_cylinder((0, .002, 0), (.20, .004, .11), .79, 11))


def build_back_fence(box):
    def section(x, z, along, length):
        for y in (.47, 1.01):
            size = (.12,.19,length) if along else (length,.19,.12)
            box('Fence_Wood', (x,y,z), size)
        box('Fence_Worn', (x if along else x-length/2,.71,z-length/2 if along else z), (.18,1.54,.19))
    for left, right in [(-15, -4.55), (1.85, 15)]:
        for i in range(3):
            span=(right-left)/3
            section(left+(i+.5)*span,-100.9,False,span)
    for x in (-4.55, 1.85):
        for i in range(2):
            section(x,-99.4 + 3*i,True,3)
        box('Fence_Worn',(x,.71,-94.9),(.18,1.54,.19))
    # The retaining sill closes the foot route below both cabins' swept decks.
    box('Yard_Stone',(-1.35,.20,-103.8),(6.58,.44,.40))
    for x in (-4.55, 1.85):
        box('Yard_Stone',(x,.20,-102.35),(.40,.44,3.30))

def write_laugh(path):
    """A short voiced intake and three descending ha's, just behind the glass."""
    import array
    import wave
    rate = 24000
    pulses = ((.33,.15,240,.56),(.53,.19,277,.88),(.80,.20,206,.73), (1.05,.11,188,.24))
    pcm = array.array('h')
    phase = 0.
    seed = 703
    breath = 0.
    for i in range(round(rate*1.19)):
        t = i/rate
        seed = (1664525*seed+1013904223) & 0xffffffff
        noise = seed/2147483648.-1.
        breath += .28*(noise-breath)
        inhale = max(0, min(1, (t-.015)/.265))
        voice = .88*breath*math.sin(math.pi*inhale)**1.15
        for onset, duration, pitch, gain in pulses:
            u = (t-onset)/duration
            if not 0 < u < 1:
                continue
            f = pitch*(1.13-.28*u+.038*math.sin(u*math.tau))
            phase += math.tau*f/rate
            vowel = 0.
            for n in range(1,11):
                hz = n*f
                energy = (.33*math.exp(-((hz-790)/235)**2)+.23*math.exp(-((hz-1510)/310)**2)
                          +.10*math.exp(-((hz-2800)/410)**2))
                vowel += energy*math.sin(n*phase)
            voice = gain*math.sin(math.pi*u)**.95*(vowel + .16*noise*math.exp(-8*u))
        pcm.append(round(24000*math.tanh(voice)))
    for asset, samples in ((path,pcm),(path.with_name('OpeningCabinBreath.wav'),pcm[:round(.29*rate)])):
        with wave.open(str(asset),'wb') as out:
            out.setparams((1,2,rate,0,'NONE','not compressed'))
            out.writeframes(samples.tobytes())
