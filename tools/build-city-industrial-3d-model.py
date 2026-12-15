#!/usr/bin/env python3
"""Industrial frontage families, workstations and carriers. Unity metres, +Z to street."""
from collections import defaultdict
import hashlib
import json
import math
from pathlib import Path
import sys

import bpy
from mathutils import Vector

ROOT = Path(__file__).resolve().parents[1]
OUT = ROOT/'Assets/Resources/City'
sys.dont_write_bytecode = True
sys.path.insert(0, str(ROOT/'tools'))
from bar_parts import u_box, u_rotated_about, signed_volume, to_source
from city_industrial_parts import PURPOSES, ENTRANCE_X, industrial_prototype
from world_contact_finishes import response, WOOD, PAINTED_STEEL, RUBBER, BARE_METAL

parts = defaultdict(list)
# Gate centre and half-span. The repair bench faces into the L court.
GATES = [(-1.45, 2.24), (-2.5, 1.62), (-3.3, 1.73), (-4.8, 1.48),
         (-1.6, 1.82), (3.5, 1.06), (4.2, .77), (-3.8, 1.92)]
PITCH = dict(Timber=1.6, Fresh=1.6, Concrete=2., Roof=2., Rubber=.5, Grip=.6, Fabric=1.)
FINISH = dict(Timber=(WOOD, .15, 0), Fresh=(WOOD, .04, .86), Steel=(PAINTED_STEEL, 0, 0),
              Zinc=(BARE_METAL, .15, .03), Grip=(BARE_METAL, .88, .1), Rust=(PAINTED_STEEL,.3,.76),
              Rubber=(RUBBER,.52,0))


def box(role, p, size, rot=None, pivot=None):
    geom = u_box(p, size, min(.022, min(size)*.2))
    parts[role].append(u_rotated_about(geom, rot, pivot or p) if rot else geom)


def rod(role, a, b, r, sides=8):
    a, b = Vector(a), Vector(b)
    axis = (b-a).normalized()
    right = axis.cross(Vector((0, 0, 1)) if abs(axis.z)<.85 else Vector((1, 0, 0))).normalized()
    up = axis.cross(right)
    # Fold back the circular ends, keeping a small highlight around each lip.
    bevel = min(r*.18, (b-a).length*.18, .018)
    rings = [(a, r-bevel), (a+bevel*axis, r), (b-bevel*axis, r), (b, r-bevel)]
    vertices = [tuple(pt+radius*(right*math.cos(i*math.tau/sides)+up*math.sin(i*math.tau/sides)))
                for pt, radius in rings for i in range(sides)]
    faces = [tuple(reversed(range(sides))), tuple(range(3*sides, 4*sides))]
    for k in range(3):
        for i in range(sides):
            v, w = k*sides+i, k*sides+(i+1)%sides
            faces.append((v,w,w+sides,v+sides))
    parts[role].append((vertices,faces))


def architecture(v, style, spec):
    # All bearings use the catalogue shell. No posts in a footpath or delivery lane.
    w, d = spec.frontage_width_m/2, spec.depth_m/2
    h = spec.height_m - (2 if v==1 else 1.2)
    x, half = GATES[v-1]
    prefix = f'Front{v}{style}_'
    iron, sheet, zinc, patch = [prefix+k for k in ('Steel','Roof','Zinc','Rust')]
    # Three different load paths: tie rods, projecting boxed head, framed clerestory.
    span = half*2+.28
    height = [4.52,4.86,3.94,4.29,3.47,3.86,3.49,4.42][v-1]
    reach = [.64,.29,.49][style]
    back = d-(0 if v==3 else 1.18)
    # Keep the high task lamp on the outer face, illuminating the loading floor.
    front = d+reach if v==3 else d-.11
    if v==3:
        height = 4.68
    for dx in (-1,1):
        side = x+dx*(half-.06)
        box(iron,(side,height-.055,back+.14),(.13,.67,.29))
        box(iron,(side,height-.08,(front+back)*.5),(.108,.12,front-back))
        if style==0:
            rod(zinc,(side,height+.54,back),(side,height-.01,front-.04),.033)
        else:
            rod(iron,(side,height-.34,back+.06),(side,height-.11,front-.07),.052)
    box(sheet,(x,height,(back+front)*.5),(span,.092,front-back+.09))
    box(zinc,(x,height-.02,front+.04),(span+.02,.132,.085))
    if style==1:
        box(iron,(x,height+.15,front-.14),(span,.27,.25))
        for i in range(5):
            box(sheet,(x+span*(i-2)/5,height+.15,front), (span/5-.035,.21,.047))
    if style==2:
        for i in range(4):
            box(iron,(x+span*(i/3-.5),height+.2,front-.22),(.07,.45,.12))
        box(sheet,(x,height+.407,front-.22),(span+.13,.066,.23))
        box(zinc,(x,height+.207,front-.27),(span,.36,.024))
    # Staff portal and a recessed rain channel. Retain 1.4 by 2.4 clear opening.
    door = ENTRANCE_X[v-1]
    box(iron,(door,2.71,d+.19),(1.77,.091,.45))
    box(zinc,(door,2.664,d+.414),(1.78,.079,.041))
    for dx in (-.82,.82):
        box(patch if dx<0 else iron,(door+dx,1.06,d+.014),(.098,.78,.052))
    # No fixtures in the glazed inspection room, central underpass or repair cutout.
    side = 1 if v!=3 else -1
    x = side*w
    y = [2.85,3.34,2.94][style]
    run = 2*d-.6
    if style==0:
        # Spliced twin insulated flows bend through masonry at each end.
        for k in (0,.38):
            for z in (-d+.32,d-.32):
                rod(iron,(x,y+k,z),(x+side*.21,y+k,z),.135)
            rod(zinc,(x+side*.21,y+k,-d+.32),(x+side*.21,y+k,d-.32),.117)
            for z in (-d+.57,-.9,1.72,d-.57):
                rod(patch,(x+side*.21,y+k,z-.042),(x+side*.21,y+k,z+.042),.139)
            rod(sheet,(x+side*.21,y+k,-.84),(x+side*.21,y+k,1.66),.126)
        for z in (-d+.57,0,d-.57):
            box(iron,(x+side*.155,y-.16,z),(.36,.079,.119))
            box(iron,(x,y-.34,z),(.15,.48,.126))
    elif style==1:
        for z in (-.35*run,0,.35*run):
            box(iron,(x,y*.5+.19,z),(.16,y,.21))
        box(iron,(x,y+.12,0),(.27,.17,run+.15))
        for i in range(7):
            box(sheet,(x+side*.06,y-.89,(i-3)*run/7),(.091,1.64,run/7-.031))
        box(patch,(x+side*.116,y-.62,-run/7),(.028,.48,run/7-.14))
    else:
        # Deep jambs around a bank of extract louvres.
        for z in (-d*.46,d*.46):
            box(iron,(x,3.23,z),(.14,1.63,2.22))
            for i in range(6):
                box(sheet,(x+side*.143,2.61+i*.243,z),(.21,.096,2.06),(0,0,side*25))
            box(zinc,(x+side*.147,4.1,z),(.42,.084,2.43))
    # A rear maintenance gallery, duct or stiffened parapet changes the roof line.
    width = 4.74 if v==3 else w*2-.36
    mid = -5 if v==3 else 0
    if v==4:
        width,mid=5.42,4.77
    level = 3.14 if v!=4 else 3.44
    box(iron,(mid,level,-d-.078),(width,.123,.23))
    for i in range(3):
        at=mid+(i-1)*width*.427
        box(iron,(at,level-.33,-d-.033),(.156,.71,.13))
        rod(zinc,(at,level-.53,-d),(at,level-.06,-d-.19),.041)
    sx=mid+width*(.18 if style==2 else -.18)
    if style==0:
        for dx in (-.49,.49):
            rod(iron,(sx+dx,level,-d-.105),(sx+dx,h+.46,-d-.105),.057)
        for i in range(round((h-level+.46)/.33)):
            box(zinc,(sx,level+.18+i*.33,-d-.107),(.97,.036,.059))
        box(sheet,(sx,h+.22,-d+.18),(1.46,.12,.93))
    elif style==1:
        box(iron,(sx,(level+h)*.5,-d-.11),(.78,h-level,.28))
        for i in range(4):
            box(zinc,(sx,level+.19+(h-level)*i/4,-d-.11),(.87,.077,.33))
        box(sheet,(sx,h+.225,-d+.31),(1.08,.62,1.14))
        box(zinc,(sx,h+.577,-d+.31),(1.28,.113,1.39))
    else:
        box(sheet,(mid,h-.21,-d-.054),(width,.54,.12))
        for i in range(5):
            box(iron,(mid+width*(i-2)/4,h-.13,-d-.084),(.122,1.05,.17))
        box(zinc,(mid,h+.36,-d-.081),(width+.07,.104,.24))


def crate(prefix, x, y, z, repair=False):
    for i in range(4):
        box(prefix+'Timber',(x,y+.024,z+(i-1.5)*.121),(.81,.048,.118))
    for side in (-1,1):
        for i in range(3):
            box(prefix+('Fresh' if repair and i==2 and side==1 else 'Timber'),
                (x,y+.105+i*.127,z+side*.24),(.81,.105,.033))
            box(prefix+'Timber',(x+side*.387,y+.105+i*.127,z),(.034,.105,.45))
        for sign in (-1,1):
            box(prefix+'Timber',(x+sign*.337,y+.237,z+side*.196),(.057,.419,.054))
    if repair:
        for x0 in (-.33,-.28,.28,.33):
            rod(prefix+'Steel',(x+x0,y+.36,z+.252),(x+x0,y+.36,z+.265),.009,6)


def wheel(name,r,tyre=False):
    # Turning a bevelled octagonal section around the spindle leaves a true bore.
    for i in range(16):
        a=math.tau*i/16
        box(name,(math.sin(a)*r,math.cos(a)*r,0),(.405*r,.36*r if tyre else .036,.19 if tyre else .034),
            (0,0,-360*i/16))
    for i in range(3):
        box(name,(0,0,0),(r*1.97,.035,.039),(0,0,i*60))
    rod(name,(0,0,-.168),(0,0,.048),.055)


def bench(prefix, width=1.12):
    for dx in (-.44,.44):
        for dz in (-.232,.232):
            box(prefix+'Steel',(dx,.419,dz),(.062,.838,.065))
        box(prefix+'Steel',(dx,.28,0),(.064,.057,.47))
    box(prefix+'Timber',(0,.862,0),(width,.092,.574))
    box(prefix+'Grip',(0,.843,.286),(width,.044,.02))


def station_assets():
    # Raised dock, backed by the original shutters. All motion inside the recess.
    bench('Pack_')
    for j in range(5):
        box('PackTimber_Timber',(-1.06,.11+j*.083,0),(.84,.072,.34))
    for dx in (-1.39,-.75):
        box('PackTimber_Steel',(dx,.264,0),(.052,.53,.43))
    crate('Stitched_',0,0,0,True)
    crate('Case_',0,0,0)
    box('Clamp_Steel',(0,.074,0),(.18,.166,.419))
    box('Clamp_Grip',(.143,.146,0),(.23,.048,.046))
    bench('Lathe_')
    for x in (-.39,.39):
        box('Lathe_Steel',(x,1.035,0),(.146,.25,.33))
    rod('Lathe_Steel',(-.47,1.158,0),(.45,1.158,0),.145)
    box('Slide_Steel',(0,.037,0),(.15,.074,.42))
    box('Slide_Grip',(0,.088,.181),(.191,.061,.083))
    # Pallets pass over a roller table. The two end stops retain the load.
    for x in (-1.41,1.41):
        for z in (-.241,.241):
            box('Rack_Steel',(x,.309,z),(.075,.618,.088))
        box('Rack_Rust',(x,.798,-.26),(.09,.44,.084))
    for z in (-.266,.266):
        box('Rack_Steel',(0,.572,z),(2.92,.12,.075))
    for i in range(12):
        rod('Rack_Zinc',(-1.32+i*.24,.62,-.244),(-1.32+i*.24,.62,.244),.058)
    for y in (0,.396):
        box('Trolley_Steel',(0,.182+y,0),(1.02,.052,.48))
    for x in (-.404,.404):
        box('Trolley_Steel',(x,.542,0),(.041,.713,.046))
        box('Trolley_Steel',(x,.142,0),(.056,.12,.274))
    rod('Trolley_Grip',(.404,.9,-.19),(.404,.9,.19),.027)
    for i in range(3):
        box('Trolley_Tare',(0,.264+i*.09,0),(.718,.08,.413))
    # Service jack and wheel. Pistons and saddle rise together.
    for dx in (-.32,.32):
        box('Jack_Steel',(dx,.063,0),(.139,.126,.79))
        rod('Jack_Steel',(dx,.108,0),(dx,.45,0),.082)
        rod('Lift_Zinc',(dx,-.31,0),(dx,.03,0),.049)
    box('Lift_Steel',(0,.029,0),(.95,.073,.47))
    box('Lift_Rust',(.431,.138,.14),(.081,.194,.063))
    wheel('Tyre_Rubber',.302,True)
    rod('Lift_Zinc',(0,.412,-.193),(0,.412,.124),.058)
    box('Lift_Steel',(0,.278,-.177),(.107,.422,.061))
    # Manifold, brass valve, pressure indicator, connecting rod and belt drive.
    for z in (-.25,.25):
        rod('Valve_Steel',(-.41,.084,z),(-.41,1.52,z),.081)
        rod('Valve_Zinc',(-.41,1.46,z),(-.41,1.46,0),.081)
    box('Valve_Steel',(-.41,.131,0),(.364,.262,.657))
    rod('Valve_Steel',(-.41,1.14,.25),(-.41,1.14,.367),.103)
    wheel('Tap_Rust',.21)
    box('Pressure_Steel',(0,.38,-.25),(.156,.76,.107))
    rod('Pressure_Zinc',(0,.774,-.304),(0,.774,-.127),.203,16)
    for i in range(-3,4):
        box('Pressure_Steel',(0,.916,-.117),(.016,.044,.017),(0,0,30*i),(0,.774,-.117))
    box('Needle_Rust',(0,.064,0),(.014,.157,.025))
    wheel('Drive_Steel',.24)
    rod('Pressure_Steel',(0,.246,-.4),(0,.246,.018),.077)
    box('Pressure_Steel',(0,.067,-.24),(.77,.134,.528))
    for x in (-.298,.298):
        box('Pressure_Rubber',(x,.029,-.24),(.112,.058,.583))
    # Galvanised wash channel with a real grate, flange and splash lip.
    box('Drain_Steel',(0,.016,0),(.83,.032,.214))
    for i in range(-6,7):
        box('Drain_Zinc',(i*.062,.039,0),(.03,.021,.211))
    for x in (-.411,.411):
        box('Drain_Zinc',(x,.044,0),(.026,.086,.222))
    # Hanging rubber baffle under the lintel, with bolted rail.
    box('Baffle_Steel',(0,0,0),(1.77,.086,.09))
    for i in range(7):
        box('Flap_Fabric',((i-3)*.238,-.246,0),(.233,.50+(i%2)*.068,.025))
    # Fitted stock and wear strips stay inside the loading plinth.
    for x in (-.32,.32):
        box('Skids_Rubber',(x,.007,0),(.122,.014,.83))
        box('Skids_Grip',(x,.016,.331),(.073,.006,.12))
    for y in range(3):
        for j in range(3):
            box('Stock_Steel',(0,.057+y*.106,(j-1)*.094),(1.26,.087,.082))
        box('Stock_Timber',(0,.106+y*.106,0),(.99,.018,.288))

def utilities():
    # One metre along local +Z. End shoes abut the two surveyed walls.
    for x in (-.35,.35):
        for h in (0,.32):
            box('Rail_Steel',(x,h,.5),(.186,.068,1.))
        box('Rail_Zinc',(x,.174,.5),(.029,.29,1.))
        rod('Mains_Zinc',(x,0,0),(x,0,1),.11,12)
        rod('Sleeve_Steel',(x,0,-.065),(x,0,.065),.141)
    box('Sleeve_Steel',(0,-.16,0),(.96,.084,.12))
    box('Rib_Zinc',(0,.343,0),(.93,.075,.081))
    box('Rib_Rust',(0,.393,0),(.34,.046,.107))
    for x in (-.56,.56):
        box('Support_Steel',(x,-.33,0),(.18,1.37,.125))
        rod('Support_Steel',(x,-.92,0),(x,-.07,.93),.057)
        box('Support_Steel',(x,-.026,.53),(.18,.106,1.12))
        box('Terminal_Roof',(x,-.30,.78),(.058,1.55,1.56))
        for z in (.12,1.44):
            box('Terminal_Zinc',(x,-.27,z),(.102,1.53,.092))
    box('Terminal_Roof',(0,.477,.79),(1.31,.094,1.61))
    box('Terminal_Steel',(0,-1.04,.78),(1.19,.14,1.56))
    box('Support_Steel',(0,-.05,.12),(1.22,.112,.21))
    for sign in (-1,1):
        x=sign*.324
        box('Carrier_Zinc',(x,-.379,0),(.045,.705,.052))
        for z in (-.18,.18):
            rod('Carrier_Rubber',(sign*.265,.108,z),(sign*.328,.108,z),.074)
            box('Carrier_Steel',(sign*.225,.009,z),(.046,.227,.049))
    box('Carrier_Steel',(0,-.096,0),(.779,.082,.542))
    for i in range(3):
        box('Contents_Tare',(0,.103+i*.098,0),(.33,.09,.59))
    box('Contents_Grip',(0,.311,0),(.34,.032,.61))
    box('Carrier_Steel',(0,-.716,0),(.684,.062,.935))
    # A battered dockside heat exchanger, ducted to the cold room.
    for name, x, y, z in [('Dock',-5,5.24,-15.4),('Hall',-4,4.28,-3.7)]:
        prefix=name+'_'
        for dx in (-1.33,1.33):
            box(prefix+'Steel',(x+dx,y+.116,z),(.156,.24,1.78))
            rod(prefix+'Zinc',(x+dx,y+.61,z+.31),(x+dx,y-.062,z+.31),.133,12)
        box(prefix+'Roof',(x,y+.649,z),(3.51,.861,1.35))
        for i in range(3):
            xx=x+(i-1)*1.14
            rod(prefix+'Steel',(xx,y+.664,z+.647),(xx,y+.664,z+.78),.39,16)
            for n in range(-3,4):
                box(prefix+'Zinc',(xx+n*.093,y+.667,z+.884),(.021,.74,.033))
        for side in (-1,1):
            box(prefix+'Zinc',(x+side*1.67,y+.63,z+.72),(.067,.836,.08))
        for i in range(8):
            box(prefix+'Steel',(x,y+.3+.093*i,z-.695),(3.37,.04,.115),(22,0,0))
        # Folded rain trough with two cast shoes and a downspout on solid masonry.
        if name=='Dock':
            end, length, pipe, wall, base = -11.67,12.42,-7.47,-11.81,1.72
            center=-2
        else:
            end, length, pipe, wall, base = 7.31,8.45,-7.79,7.04,.24
            center=-4
        for off in (-.093,.093):
            box(prefix+'Zinc',(center,y-.172,end+off),(length,.166,.026))
        box(prefix+'Steel',(center,y-.25,end),(length,.041,.213))
        for i in range(7):
            box(prefix+'Steel',(center+(i-3)*length/7,y-.266,end-.093),(.048,.078,.384))
        rod(prefix+'Zinc',(pipe,y-.23,end),(pipe,y-.53,wall+.07),.069)
        rod(prefix+'Zinc',(pipe,y-.53,wall+.07),(pipe,base+.13,wall+.07),.069)
        rod(prefix+'Steel',(pipe,base+.13,wall+.07),(pipe,base,wall+.22),.077)
        for yy in (base+.53,y-1):
            box(prefix+'Steel',(pipe,yy,wall+.057),(.197,.069,.244))
    for angle in range(0,360,60):
        box('Rotor_Zinc',(0,.18,0),(.11,.31,.043),(0,18,angle),(0,0,0))
    rod('Rotor_Zinc',(0,0,-.067),(0,0,.046),.103)


def work_lighting():
    # The fixed diffuser clears the door, hands and top of the cart.
    for dx in (-.35,.35):
        box('BenchLamp_Steel',(dx,.159,-.924),(.064,.078,1.869))
        box('BenchLamp_Steel',(dx,.034,-1.86),(.104,.38,.083))
        rod('BenchLamp_Zinc',(dx,-.14,-1.86),(dx,.137,-.712),.032)
    box('BenchLamp_Roof',(0,.062,0),(1.07,.122,.297))
    box('BenchLamp_Lens',(0,-.017,0),(.913,.043,.206))
    for dx in (-.477,.477):
        box('BenchLamp_Steel',(dx,.012,0),(.063,.12,.314))
    for dx in (-.93,.93):
        box('ShopWall_Steel',(dx,1.29,-.964),(.069,2.58,.129))
        rod('ShopWall_Zinc',(dx,1.84,-.96),(dx,2.56,.76),.038)
    box('ShopWall_Roof',(0,2.626,.017),(2.24,.105,2.23))
    box('ShopWall_Zinc',(0,2.591,1.117),(2.28,.106,.076))
    box('ShopWall_Timber',(0,1.54,-.904),(1.87,.77,.081))
    for i in range(6):
        x=(i-2.5)*.264
        box('ShopWall_Steel',(x,1.79,-.827),(.034,.037,.157))
        if i==1:
            continue
        rod('ShopWall_Zinc',(x,1.79,-.814),(x,1.32+i*.041,-.814),.024)
        box('ShopWall_Rust',(x,1.32+i*.041,-.814),(.091,.084,.055))
    # Padded handle and working end of the adjustable slide.
    rod('Lathe_Zinc',(-.329,1.158,0),(.321,1.158,0),.153,12)
    for x in (-.29,.27):
        rod('Lathe_Grip',(x,1.158,0),(x+.036,1.158,0),.166,12)
    box('Slide_Rust',(0,.127,.203),(.095,.102,.1))
    # Cold cart wheel pairs share an axle and roll about +Z in metre space.
    for z in (-.173,.173):
        rod('Castors_Rubber',(0,0,z-.024),(0,0,z+.024),.077,10)
        rod('Castors_Grip',(0,0,z-.03),(0,0,z+.03),.028,8)
    # Cracked lid secured by two new straps at the returns bench.
    for i in range(4):
        box('ReturnLid_Timber',(0,.024,(i-1.5)*.12),(.794,.048,.114))
    for x in (-.285,.285):
        box('ReturnLid_Fresh',(x,.067,0),(.068,.04,.493))
        for z in (-.193,.193):
            rod('ReturnLid_Grip',(x,.086,z),(x,.096,z),.011,6)


def district_stock():
    # One set per district, indexed from the gate. Repaired lining, salt
    # guards, conduit and tyre rub are limited to their actual contact planes.
    for side in (-1,1):
        x=side*.68
        for y in (.142,1.29,1.55):
            box('Docks_Zinc',(x,y,-.488),(.138,.11,.122))
        box('Docks_Rubber',(x,.812,-.466),(.104,1.52,.105))
        box('OldWorks_Timber',(x,.88,-.49),(.129,1.76,.107))
        for y in (.16,.42,1.36,1.54):
            box('OldWorks_Rust',(x,y,-.482),(.132,.068,.131))
            rod('OldWorks_Zinc',(x,y,-.421),(x,y,-.393),.018,6)
        for x0 in (.245,.32):
            box('Dispatch_Rubber',(side*x0,.002,-.024),(.06,.004,.907))
        for i in range(4):
            # Recess the plates into the concrete, clear of boots and cart wheels.
            box('Dispatch_Grip',(side*.662,-.009,-.32+i*.19),(.208,.022,.12))
        box('Fabrication_Steel',(x,.724,-.487),(.074,1.448,.115))
        rod('Fabrication_Zinc',(x,.504,-.493),(x,.042,-.26),.025)
        box('Fabrication_Rust',(x,.034,-.321),(.12,.069,.332))
    for i in range(3):
        rod('Services_Zinc',(-.61+.07*i,.012,-.477),(-.61+.07*i,1.16,-.477),.028)
    box('Services_Steel',(-.552,1.232,-.475),(.282,.292,.146))
    for i in range(3):
        box('Services_Rust',(-.552,1.153+.055*i,-.394),(.211,.025,.034))


def at_the_edges():
    # Replacement slats in a steel cradle under the returnable bottle stand.
    for j in range(5):
        box('Returns_Timber',(-3.84,.095+j*.061,-.85),(.355,.055,.66))
    for x in (-4.024,-3.656):
        box('Returns_Steel',(x,.21,-.85),(.029,.42,.72))
        box('Returns_Grip',(x,.422,-.85),(.046,.027,.746))
    for label, w, eave, d in [('Substation', 5.,3.1,2.), ('MunicipalWorkshop',7.4,3.8,2.1),
                                ('PortWorkshop',6.,3.6,2.2)]:
        # Eave at the service wall. A storm shoe feeds the ground below.
        x=-w*.5+.34
        for offset in (-.065,.065):
            box(label+'_Zinc',(0,eave-.122,-d-.045+offset),(w+.18,.133,.022))
        box(label+'_Steel',(0,eave-.19,-d-.045),(w+.18,.032,.152))
        for i in range(5):
            box(label+'_Steel',((i-2)*w*.21,eave-.22,-d+.029),(.072,.051,.345))
        rod(label+'_Zinc',(x,.42,-d-.04),(x,eave-.178,-d-.04),.062)
        for y in (.81, eave-.48):
            box(label+'_Steel',(x,y,-d+.05),(.184,.071,.321))
        rod(label+'_Steel',(x,.42,-d-.04),(x,.29,-d-.18),.069)
        if label=='Substation':
            for i in range(3):
                rod(label+'_Rubber',(1.96,2.63,-.59+i*.5),(2.48,2.2,-.75+i*.25),.029)
        elif label=='MunicipalWorkshop':
            for j in range(3):
                box(label+'_Timber',(3.05,.895+j*.073,d-.12),(.536,.068,.25))
        else:
            for j in range(4):
                rod(label+'_Steel',(-1.71+j*.63,2.86,d-.23),(-1.71+j*.63,3.11,d+.07),.044)


def write():
    # Separate meshes per finish, one draw per material for each static assembly.
    root=bpy.data.objects.new('IndustrialBank',None)
    bpy.context.collection.objects.link(root)
    digest=hashlib.sha256()
    manifest={}
    for name,solids in sorted(parts.items()):
        group,finish=name.split('_')
        verts,faces=[],[]
        for solid in solids:
            assert signed_volume(solid)>0,name
            points,polys=to_source(solid)
            faces.extend(tuple(len(verts)+i for i in face) for face in polys)
            verts.extend(points)
        mesh=bpy.data.meshes.new(name)
        mesh.from_pydata(verts,[],faces)
        mesh.update()
        uv=mesh.uv_layers.new(name='UVMap')
        pitch=PITCH.get(finish,1.8)
        for poly in mesh.polygons:
            normal=max(range(3),key=lambda a:abs(poly.normal[a]))
            a,b=[i for i in range(3) if i!=normal]
            for k in poly.loop_indices:
                v=mesh.vertices[mesh.loops[k].vertex_index].co
                uv.data[k].uv=(v[a]/pitch,v[b]/pitch)
        obj=bpy.data.objects.new(name,mesh)
        bpy.context.collection.objects.link(obj)
        obj.parent=root
        xyz=list(zip(*verts))
        digest.update(str((name,verts,faces,pitch)).encode())
        manifest[name]=[[round(f(xyz[i]),5) for i in (0,2,1)] for f in (min,max)]
    assert len([s for s in manifest if s.startswith('Front') and s.endswith('_Steel')])==24
    assert manifest['Dispatch_Grip'][1][1] <= .002, "Raised plates under boots"
    return manifest,digest.hexdigest()


def main():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    for v in range(1,9):
        spec=industrial_prototype(v)
        for family in range(3):
            architecture(v,family,spec)
    station_assets()
    utilities()
    work_lighting()
    district_stock()
    at_the_edges()
    bounds,checksum=write()
    physical=[dict(name=k,smoothness=round(float(s),4),metallic=round(float(m),4))
              for k,f in FINISH.items() for s,m in (response(*f),)]
    text=json.dumps(dict(unit='metre',purposes=PURPOSES,families=3,sha256=checksum,
                         contact_response=physical,unity_bounds=bounds),indent=2)+'\n'
    path=OUT/'IndustrialBank.json'
    if '--validate-only' in sys.argv:
        assert path.read_text()==text
    else:
        bpy.ops.object.select_all(action='SELECT')
        bpy.ops.export_scene.fbx(filepath=str(OUT/'IndustrialBank.fbx'),use_selection=True,
            object_types={'EMPTY','MESH'},axis_forward='-Z',axis_up='Y',apply_scale_options='FBX_SCALE_ALL',
            bake_space_transform=False,add_leaf_bones=False,bake_anim=False,mesh_smooth_type='FACE')
        path.write_text(text)
    print('INDUSTRIAL BANK OK',len(bounds),checksum)


if __name__=='__main__':
    main()
