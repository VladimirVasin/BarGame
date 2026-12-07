"""Freight shaft, cage fittings and dream figures, authored in Unity metres."""
import math
from pathlib import Path

import bpy
from mathutils import Vector


# Metres below the threshold. Export these stations with the mesh so camera,
# mechanical cues and fixed work lights share the same physical locations.
SHAFT = dict(depth=450, sideHall=42, empty=126, folded=165, alongside=218,
             gate=275, weights=335, inspection=386)


def build_passages(box):
    # Each group has local culling bounds; the drop stays open down its centre.
    for i in range(19):
        top = -7.05 - i*5
        floor = top-4.90
        role = f"Flight{i//4}"
        def part(finish, point, size):
            box(f"{role}_{finish}", point, size)
        for z in (-.73,4.07):
            part("Plaster",(0,top-2.48,z),(5.24,5.08,.16))
            part("Worn",(0,floor+.2,z+(.11 if z<0 else -.11)),(5.18,.14,.12))
        door_side = 1 if i%2==0 else -1
        for side in (-1,1):
            x=2.55*side
            if side==door_side:
                for z,length in ((.09,1.5),(3.22,1.55)):
                    part("Plaster",(x,top-2.48,z),(.16,5.08,length))
                part("Plaster",(x,top-1.22,1.64),(.16,2.45,1.66))
                for z in (.85,2.44):
                    part("Wood",(x-.08*side,floor+1.20,z),(.15,2.40,.12))
                part("Worn",(x-.08*side,floor+2.42,1.645),(.18,.13,1.73))
                if i!=6:
                    part("Wood",(x+.06*side,floor+1.18,1.64),(.09,2.38,1.52))
                    part("Bare",(x-.035*side,floor+1.12,2.22),(.15,.045,.15))
                part("Enamel",(x-.13*side,floor+1.22,2.72),(.055,.16,.11))
            else:
                part("Plaster",(x,top-2.48,1.66),(.16,5.08,4.82))
            part("Stone",(side*1.98,floor,1.67),(1.18,.18,4.72))
            for z in (.04,3.32):
                part("Steel",(side*1.41,floor+.48,z),(.045,.93,.045))
            part("Worn",(side*1.41,floor+.95,1.68),(.078,.065,3.43))
        if i%3==0:
            part("Steel",(-2.34,top-.62,1.4),(.31,.09,.45))
            part("Glass",(-2.33,top-.71,1.4),(.21,.10,.31))
    # An actual lateral corridor, seen through the sixth landing's open jamb.
    y=2.25-SHAFT["sideHall"]
    for z in (.78,2.51):
        box("Flight1_Plaster",(5.67,y-.92,z),(6.2,2.46,.16))
    for level in (y-2.18,y+.34):
        box("Flight1_Stone",(5.68,level,1.64),(6.23,.15,1.87))
    box("Flight1_Wood",(8.72,y-.92,1.64),(.15,2.51,1.80))
    box("Flight1_Steel",(5.48,y+.17,1.64),(.42,.12,.37))
    box("Flight1_Glass",(5.48,y+.04,1.64),(.31,.16,.27))
    box("Flight1_Enamel",(8.60,y-.94,1.22),(.08,.18,.11))

    # From the apartment shell into a much wider service well. The near wall
    # braces and remote landings move at different apparent speeds.
    for i in range(22):
        top=-102-i*13
        role=f"Freight{i//2}"
        for side in (-1,1):
            x=5.48*side
            box(role+"_Stone",(x+side*.28,top-6.5,1.68),(.38,13.06,9.8))
            box(role+"_Plaster",(0,top-6.5,1.67+side*4.88),(11.72,13.06,.19))
            for z in (-2.92,6.3):
                box(role+"_Steel",(x,top-6.5,z),(.23,13.06,.25))
            for z in (-1,3.74):
                box(role+"_Bare",(side*3.85,top-6.5,z),(.047,13.08,.047))
            for y in (top-1,top-7.4):
                box(role+"_Steel",(x,y,1.68),(.32,.22,9.36))
                box(role+"_Steel",(0,y,1.67+side*4.67),(11.0,.19,.19))
                box(role+"_Steel",(x,y-1.45,1.68),(.16,.16,9.6),(side*17,0,0))
            if (i+side)%3==0:
                box(role+"_Worn",(side*4.56,top-7.24,1.69),(1.67,.14,8.9))
                box(role+"_Glass",(side*5.26,top-5.18,2.26),(.10,.16,.38))
    for idx in range(8):
        top=-388-idx*5
        width=3.5-idx*.12
        for side in (-1,1):
            box("Lower_Stone",(side*width,top-2.5,1.68),(.22,5.10,6.18))
            box("Lower_Steel",(0,top-.20,1.68+side*2.83),(2*width,.14,.19))
            box("Lower_Steel",(side*(width-.1),top-.20,1.68),(.27,.13,5.82))

    # Line the last drop right down to the occupied room. These four returns
    # frame the physical opening beside the bed when seen from inside the well.
    lip, base = -428.0, 2.2-SHAFT["depth"]
    h = lip-base
    for xt, xb in ((-2.66,-.58),(2.66,3.56)):
        box("Lower_Stone",((xt+xb)*.5,(lip+base)*.5,1.68),
            (.21,math.hypot(h,xt-xb)+.05,6.15),(0,0,-math.degrees(math.atan2(xt-xb,h))))
    for z in (-1.27,4.63):
        box("Lower_Plaster",(.45,(lip+base)*.5,z),(6.48,h+.05,.19))


def build_shaft(add, box, fitting):
    def loft(role, rings, sides=10):
        # Carry a transverse axis along the centreline, including the bent wrists.
        centers = [Vector(row[:3]) for row in rings]
        verts, faces = [], []
        axis = Vector((0, 0, 1))
        for i, (_, _, _, width, depth) in enumerate(rings):
            tangent = (centers[min(i + 1, len(rings)-1)] - centers[max(0, i-1)]).normalized()
            if abs(tangent.dot(axis)) > .985:
                axis = Vector((0, 1, 0)) if abs(tangent.y) < .9 else Vector((1, 0, 0))
            axis = (axis - tangent * tangent.dot(axis)).normalized()
            other = tangent.cross(axis)
            for j in range(sides):
                angle = math.tau * j / sides
                verts.append(tuple(centers[i] + axis * (math.cos(angle)*width) +
                                   other * (math.sin(angle)*depth)))
                if i:
                    a = (i-1)*sides+j
                    b = (i-1)*sides+(j+1)%sides
                    faces.append((a,b,b+sides,a+sides))
        faces += [tuple(reversed(range(sides))), tuple(range(len(verts)-sides,len(verts)))]
        add(role,(verts,faces))

    # Individual finishes are merged in metre coordinates; all cages reuse one basket.
    for x in (-1.09, 1.09):
        for z in (-1.03, 1.03):
            box("Basket_Steel",(x,1.32,z),(.085,2.72,.085))
            box("Basket_Bare",(x,2.58,z),(.14,.15,.14))
        for y in (.04,2.62):
            box("Basket_Steel",(x,y,0),(.10,.11,2.13))
    for z in (-1.03,1.03):
        for y in (.04,.98,2.62):
            box("Basket_Steel",(0,y,z),(2.25,.075,.07))
        for j in range(1,8):
            box("Basket_Bare",(-1.09+j*.273,1.32,z),(.032,2.55,.032))
    for j in range(8):
        box("Basket_Steel",(1.09,1.33,-.88+j*.25),(.038,2.55,.038))
    for j in range(10):
        box("Basket_Wood",(-.99+j*.22,.04,0),(.208,.09,2))
    fitting("Bench","Basket_Worn",(.0,.51,.75),(1.88,.12,.43))
    for x in (-.8,.8):
        box("Basket_Steel",(x,.25,.77),(.09,.48,.22))
    for z in (0,-2.05):
        box("Gate_Steel",(0,1.31,z),(.07,2.48,.065))
    for y in (.14,1.02,2.49):
        box("Gate_Steel",(0,y,-1.02),(.063,.065,2.09))
    for i in range(1,8):
        box("Gate_Bare",(0,1.32,-i*.256),(.027,2.29,.034))
    for z in (-1,1):
        for x in (-1.07,1.07):
            loft("Basket_Steel",[(x,2.63,z,.035,.035),(x*.35,3.22,z*.2,.03,.03)],6)
    box("Basket_Bare",(0,3.22,0),(.86,.11,.5))
    box("Basket_Steel",(0,5.71,0),(.045,4.92,.045))

    # Bent double, hood buried between the knees; feet rest on the deck.
    loft("Folded_Coat",[(.04,.55,.69,.21,.22),(.13,.74,.74,.32,.24),(.10,1.01,.68,.38,.25),
        (-.04,1.22,.54,.34,.22),(-.22,1.19,.42,.24,.19),(-.32,1.01,.39,.16,.13)])
    loft("Folded_Skin",[(-.25,1.21,.42,.12,.08),(-.36,1.15,.40,.16,.13),(-.41,.95,.42,.095,.09)])
    # The bony bridge and brow project below a padded collar folded over the ears.
    loft("Folded_Skin",[(-.35,1.18,.40,.14,.09),(-.43,1.13,.40,.145,.073),
        (-.49,1.08,.40,.045,.06),(-.46,1.03,.40,.041,.045)])
    for s in (-1,1):
        loft("Folded_Seam",[(.10,.73,.74+s*.23,.025,.027),(.14,1.02,.67+s*.30,.034,.033),
            (-.035,1.20,.54+s*.27,.033,.038),(-.19,1.19,.44+s*.19,.024,.032)])
        z=.49+s*.26
        loft("Folded_Coat",[(.10,.65,.72+s*.15,.15,.18),(-.17,.83,z,.165,.17),
            (-.46,1.02,z,.155,.15),(-.49,.77,z,.115,.12),(-.43,.26,z,.08,.095)])
        loft("Folded_Steel",[(-.43,.29,z,.08,.09),(-.47,.16,z,.1,.12),(-.65,.13,z,.104,.065)])
        loft("Folded_Coat",[(-.06,1.17,.54+s*.27,.115,.13),(-.32,1.03,z+s*.09,.11,.12),
            (-.36,.74,z+s*.13,.085,.087),(-.20,.50,.54+s*.18,.065,.067)])
        loft("Folded_Skin",[(-.20,.51,.54+s*.18,.065,.064),(-.14,.445,.57+s*.18,.07,.048),
            (-.12,.45,.67+s*.18,.05,.03)])
    # The arm under the seat persists on the return glance, knuckles first.
    loft("Fingers_Skin",[(-.14,.45,.64,.069,.055),(-.35,.38,.63,.066,.062),
        (-.67,.27,.59,.052,.051),(-.96,.18,.59,.073,.046),(-1.08,.15,.59,.085,.039)])
    for j in range(5):
        z=.513+j*.035
        loft("Fingers_Skin",[(-1.03,.16,z,.021,.023),(-1.12,.115,z,.021,.02),
            (-1.145,.04,z+.01,.017,.018),(-1.16,-.05 + abs(j-2)*.015,z,.009,.012)],7)

    # A work lamp follows the companion; its hood sits under the open canopy.
    box("Crown_Steel",(-.80,2.57,-.65),(.32,.11,.28))
    box("Crown_Glass",(-.80,2.48,-.65),(.23,.08,.19))
    # The second figure's crown and cuff are fastened to the stationary cage.
    loft("Tall_Coat",[(.02,.59,.14,.25,.22),(.08,.83,.12,.31,.23),(.17,1.22,.12,.24,.15),
        (.14,1.62,.14,.29,.17),(.02,1.97,.11,.39,.19),(-.09,2.13,.09,.23,.13)])
    loft("Crown_Skin",[(-.095,1.91,.10,.082,.074),(-.11,2.17,.10,.095,.09),
        (-.14,2.33,.09,.17,.135),(-.14,2.52,.09,.15,.14),(-.10,2.62,.11,.13,.085)])
    for s in (-1,1):
        loft("Tall_Seam",[(.0,.69,.13+s*.21,.033,.045),(-.045,1.08,.14+s*.19,.040,.048),
            (-.055,1.56,.15+s*.21,.050,.065),(-.14,1.91,.11+s*.28,.060,.066),
            (-.10,2.06,.11+s*.16,.043,.052)])
        loft("Crown_Skin",[(-.19,2.49,.09+s*.11,.055,.055),(-.272,2.42,.09+s*.095,.04,.046),
            (-.27,2.30,.09+s*.080,.025,.035),(-.24,2.22,.09+s*.055,.015,.029)])
    for j in range(3):
        loft("Crown_Coat",[(-.26,2.31+j*.071,-.03,.015,.013),(-.29,2.33+j*.065,.09,.017,.017),
            (-.25,2.37+j*.056,.21,.012,.012)],6)
    for s in (-1,1):
        z=.13+s*.18
        loft("Tall_Coat",[(.03,.76,z,.14,.17),(-.14,.50,z,.11,.125),(-.04,.21,z+s*.05,.08,.10)])
        loft("Tall_Steel",[(-.04,.23,z,.08,.092),(-.10,.15,z,.10,.09),(-.29,.115,z,.11,.06)])
    loft("Tall_Coat",[(.0,1.98,-.18,.16,.14),(-.08,1.52,-.34,.105,.10),
        (-.30,1.16,-.25,.09,.09),(-.42,.89,-.18,.062,.07)])
    loft("Tall_Skin",[(-.42,.91,-.18,.063,.067),(-.48,.72,-.22,.069,.047),
        (-.46,.53,-.18,.045,.037)])
    # Separate arm pivot stretches slightly as the shoulder sinks below the fixed wrist.
    loft("Pinned_Coat",[(.02,1.98,.39,.14,.13),(-.23,1.87,.57,.12,.10),
        (-.55,1.59,.75,.088,.095),(-.83,1.76,.90,.07,.075),(-1.02,1.84,1.00,.055,.066)])
    for j in range(4):
        y=1.81+j*.032
        loft("Pinned_Skin",[(-1.00,y,.95,.025,.022),(-1.10,y,1.00,.026,.021),
            (-1.13,y,1.055,.019,.018),(-1.07,y,1.08,.014,.014)],7)

    build_passages(box)
    for side in (-1,1):
        for i in range(6):
            box("Weight_Steel",(side*3.02,i*.29,side*1.45),(.91,.26,.55))
        box("Weight_Bare",(side*3.02,3.43,side*1.45),(.046,4.0,.046))
    box("Well_Steel",(2.6,-SHAFT["gate"]+.15,2.34),(3.6,.24,.19))
    # The two short lamp brackets stop outside the drop. Both lamps rake the figures from the aisle.
    box("Well_Steel",(-2.96,-SHAFT["folded"]+2.1,1.14),(5.0,.13,.13))
    box("Well_Steel",(2.20,-SHAFT["gate"]+2.3,.66),(6.5,.13,.15))
    inspection=-SHAFT["inspection"]
    # An open inspection cage: a perimeter catwalk leaves the sightline through the floor.
    for side in (-1,1):
        for z in (-.24,3.95):
            box("Well_Worn",(side*1.97,inspection+1.5,z),(.14,4.6,.14))
        for y in (inspection-.70,inspection+3.72):
            box("Well_Steel",(side*1.98,y,1.85),(.48,.16,4.52))
            box("Well_Steel",(0,y,1.85+side*2.08),(3.64,.15,.38))
        for j in range(9):
            box("Well_Bare",(side*1.99,inspection+1.5,-.10+j*.46),(.035,4.25,.035))
    for x,y,z in ((4,2-SHAFT["empty"],4),(-.53,1.95-SHAFT["folded"],1.14),
                  (-.94,2.16-SHAFT["gate"],.66),(-3.5,2-SHAFT["weights"],2.8),(1.8,inspection-.8,3.8)):
        box("Well_Steel",(x,y+.10,z),(.63,.13,.36))
        box("Well_Glass",(x,y,z),(.47,.11,.23))

    # The last pass only catches fragments through the outside of the catwalk.
    # Nothing crosses the opening used by the camera or hides the bed below it.
    for side, y, z in ((1,inspection+2.7,.82),(-1,inspection+1,3.16)):
        loft("Well_Coat",[(side*2.35,y-.88,z+.09,.23,.17),(side*2.42,y-.44,z,.36,.27),
            (side*2.31,y-.08,z,.32,.23),(side*2.20,y+.05,z-.04,.21,.16)])
        loft("Well_Coat",[(side*2.34,y-.08,z+.16,.13,.14),(side*2.22,y-.31,z+.32,.11,.09),
            (side*2.05,y-.15,z+.45,.063,.065)])
        for j in range(4):
            h=y-.14+j*.034
            loft("Well_Skin",[(side*2.06,h,z+.44,.026,.024),(side*1.99,h,z+.48,.025,.023),
                (side*1.94,h-.013,z+.46,.021,.02),(side*1.94,h-.043,z+.42,.013,.013)],7)

    # A motionless outline sampled from the actual seated BedExit rig.
    source=Path(__file__).resolve().parents[1]/"ArtSource/PlayerV2/Blender/PlayerCharacter3DV2.blend"
    with bpy.data.libraries.load(str(source)) as (available, selected):
        selected.objects=["RIG_Player"]
        selected.actions=[next(n for n in available.actions if n == "BedExit" or n.endswith("_BedExit"))]
    rig=selected.objects[0]
    bpy.context.collection.objects.link(rig)
    action=selected.actions[0]
    rig.animation_data_create()
    rig.animation_data.use_nla=False
    rig.animation_data.action=action
    first,last=action.frame_range
    bpy.context.scene.frame_set(round(first+.87*(last-first)))
    pose=rig.evaluated_get(bpy.context.evaluated_depsgraph_get()).pose.bones
    origin=pose["pelvis"].head
    def point(vec):
        d=vec-origin
        return (-1.73+d.y, inspection+d.z, 2.1+d.x)
    for name in ("pelvis","spine","chest","neck","head","upper_arm","forearm","hand","thigh","shin","foot"):
        width={"pelvis":.20,"spine":.21,"chest":.235,"neck":.08,"head":.135,
               "upper_arm":.083,"forearm":.067,"hand":.049,"thigh":.125,"shin":.09,"foot":.08}[name]
        for suffix in (("",) if name in ("pelvis","spine","chest","neck","head") else (".L",".R")):
            bone=pose[name+suffix]
            a,b=point(bone.head),point(bone.tail)
            if (Vector(a)-Vector(b)).length < .005: continue
            loft("Well_Shadow",[(*a,width*.72,width*.6),
                (*tuple(Vector(a).lerp(Vector(b),.38)),width,width*.83),(*b,width*.71,width*.58)])
    box("Well_Worn",(-1.73,inspection-.15,2.12),(.5,.10,.91))
    bpy.data.objects.remove(rig,do_unlink=True)
