"""The two branches, rolling contacts and station in dream-set metres."""
import math

import bar_parts as bp
import interior_kit as kit

LINE = dict(lane=2.8, arrival=-91., departure=-122., otherStart=-99., floor=.10,
            grade=1.70/31, gripHeight=3.30, wheelZ=-89.1,
            stations=[-126., -113., -101.], rollerRadius=.21)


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
    fitting('Carriage', 'Cabin_Steel', (0, 2.32, 0), (.42, .17, .45))
    for z in (-.13, .13):
        path = [(0, 2.33, z), (.18, 2.62, z), (.18, h-.25, z), (0, h-.11, z)]
        for a, b in zip(path, path[1:]):
            link('Cabin_Steel', a, b, .065, .08)
    fitting('Grip', 'Cabin_Bare', (0, h-.045, 0), (.18, .20, .41))
    # Kept in pivot space for a single wheel and six shared roller instances.
    radius = LINE['lane']/2
    fitting('Bullwheel', 'Wheel_Oxide', (0, 0, 0), (2*radius, .085, 2*radius))
    fitting('Hub', 'Wheel_Bare', (0, 0, 0), (.31, .16, .31))
    for n in range(4):
        box('Wheel_Steel', (0, 0, 0), (.08, .10, radius*1.9), (0, n*45, 0))
    roller = kit.scaled(cable['Roller'], (.60, .095, .60))
    add('Roller_Bare', bp.u_rotated(roller, (0, 0, 90)))
    box('Roller_Oxide', (0, .10, .10), (.198, .065, .065), (45, 0, 0))
    end = LINE['wheelZ']
    for x in (0, -LINE['lane']):
        link('Line_Bare', (x, cable_y(-134), -134), (x, cable_y(end), end), .046, .046)
    for i in range(24):
        def rim(n):
            a = math.pi*n/24
            z = end + radius*math.sin(a)
            return -radius + radius*math.cos(a), cable_y(z), z
        link('Line_Bare', rim(i), rim(i+1), .046, .046)
    for z in LINE['stations'] + [end]:
        top = cable_y(z)+.82
        for x in (-4.70, 1.99):
            fitting('PostY', 'Line_Steel', (x, top/2, z), (.18, top, .21))
        fitting('BeamX', 'Line_Steel', (-1.36, top, z), (6.9, .19, .19))
        if z == end:
            fitting('Hub', 'Line_Steel', (-radius, top-.40, z), (.20, .39, .20))
            continue
        for x in (0, -LINE['lane']):
            fitting('PostY', 'Line_Steel', (x-.19, top-.30, z), (.09, .62, .13))
            box('Line_Bare', (x-.10, cable_y(z)+LINE['rollerRadius'], z), (.27, .075, .075))
    box('Cabin_Bare', (0,1.93,.59), (1.55,.033,.033))
    for x in (-.75,.75):
        box('Cabin_Steel', (x,2.035,.59), (.035,.21,.04))
    # Moving-cabin lamp, liquid column and spreading irregular wet patch.
    # Each mesh has its own material role and local pivot.
    # A worn timber seat back catches the sidelight behind the faces.
    for i in range(5):
        box('Saloon_Wood', (.933,.90+i*.155,-.23), (.052,.147,1.49))
    for z in (-.90,.40):
        box('Saloon_Steel', (.966,1.23,z), (.045,.86,.064))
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
    pulses = ((.11,.16,286,.56),(.31,.20,313,.88),(.58,.24,251,.73),(.91,.17,222,.29))
    pcm = array.array('h')
    phase = 0.
    seed = 703
    for i in range(round(rate*1.19)):
        t = i/rate
        seed = (1664525*seed+1013904223) & 0xffffffff
        noise = seed/2147483648.-1.
        voice = 0.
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
    with wave.open(str(path),'wb') as out:
        out.setparams((1,2,rate,0,'NONE','not compressed'))
        out.writeframes(pcm.tobytes())
