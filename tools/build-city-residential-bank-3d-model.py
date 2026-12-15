"""Residential bank fittings, in Unity metres. Shares the housing atlas and shell survey."""
from pathlib import Path
import hashlib
import json
import math
import runpy
import sys

import bpy

ROOT = Path(__file__).resolve().parents[1]
OUT = ROOT / "Assets/Resources/Housing"
sys.dont_write_bytecode = True
sys.path.insert(0, str(ROOT / "tools"))
import bar_parts as bp
from city_building_parts import coastal_prototype

kit = runpy.run_path(str(ROOT / "tools/build-residential-frontages-3d-model.py"))
Module = kit["Module"]
modules = []


def part(name):
    m = Module(name)
    modules.append(m)
    return m


def shell(variant, family, spec):
    """The back of the L is only five metres wide. Keep both passage mouths clear."""
    m = part(f"House{variant-1}{family}")
    w, d = spec.frontage_width_m / 2, spec.depth_m / 2
    f, h = d - 1.2, spec.height_m - 1.2
    back = 0 if variant == 3 else -d
    door = spec.entrance_threshold_source[0]
    trim, infill = (("slate", "cement"), ("cream", "plaster"), ("oldwood", "brick"))[family]
    # Broad capped verges, rebuilt gables and the actual joint at each storey.
    for sign in (-1, 1):
        start = -d if sign < 0 else back
        z = (start+f)*.5
        length = f-start
        m.box((sign*(w-.008), h-.14, z), (.103,.21,length+.076), trim)
        m.box((sign*(w-.012), .34, z), (.097,.68,length-.036), "cement")
        for edge in (start+.085, f-.085):
            m.box((sign*(w+.003), h*.5, edge), (.063,h-.04,.154), infill)
        for y in (2.8,5.6,8.4,11.2,14.):
            if y+.32>=h:
                continue
            if family==0 or (y==2.8 and family==2):
                m.box((sign*(w+.01),y,z),(.046,.115,length-.2),trim)
        # The end with no windows carries a disused flue and its strapped repairs.
        if sign>0:
            x=w+.092
            zz=f-length*.37
            m.rod((x,.52,zz),(x,h+.34,zz),.066,"zinc")
            for y in (.58,3.28,h-.38):
                m.box((w+.074,y,zz),(.17,.069,.154),"iron")
            m.box((w+.033,1.03,zz-.58),(.12,.91,.62),trim)
            m.box((w+.108,1.03,zz-.58),(.044,.83,.54),"iron")
            for k in range(5):
                m.box((w+.14,.78+k*.117,zz-.58),(.056,.042,.47),"zinc",(0,0,-18))
            if family==1:
                # Filled-in stair windows stop under their original lintels.
                for y in (4.4,7.2):
                    m.box((w+.01,y,zz-1),(.04,1.56,.9),"brick")
                    m.box((w+.03,y+.82,zz-1),(.12,.115,1.12),"cement")
    for a,b,z in ([(-w,-2.5,-d),(-2.5,w,0)] if variant==3 else
                  [(-w,-1.81,-d),(1.81,w,-d)] if variant==4 else [(-w,w,-d)]):
        mid=(a+b)/2
        m.box((mid,.3,z-.006),(b-a-.11,.6,.057),"cement")
        m.box((mid,h-.11,z-.019),(b-a-.05,.185,.106),trim)
        # Cellar grille, its outside sill and a rain hood over the service tap.
        x=a+1.24
        m.box((x,.432,z-.045),(1.12,.4,.057),"iron")
        for k in range(6):
            m.box((x-.457+k*.181,.43,z-.081),(.026,.42,.029),"zinc")
        m.box((x,.647,z-.068),(1.22,.067,.158),"cement")
        for y in (2.8,5.6,8.4,11.2):
            if y+.57<h and (family==0 or y==2.8):
                m.box((mid,y,z-.018),(b-a-.07,.14,.108),trim)
    for slot in spec.window_slots:
        x,z,y=slot.center_source
        if slot.side=="Rear" and (slot.floor==0 or family==2):
            m.box((x,y-.81,z-.06),(.974,.073,.173),trim)
            if family==2:
                m.box((x,y+.849,z-.022),(1.04,.102,.105),"cement")
    # Front: uninterrupted clear door and balcony deck. Brackets attach under the slab.
    for sign in (-1,1):
        x=sign*w*.56
        for level in (2.8,5.6,8.4,11.2):
            if level+2.2>=h:
                continue
            m.box((x,level-.093,d-.003),(2.49,.134,.041),trim)
            if family!=0 and level>3:
                for dx in (-1.12,1.12):
                    m.rod((x+dx,level-.47,f+.01),(x+dx,level-.166,d-.19),.035,"iron")
        m.box((sign*(w-.18),.235,f+.058),(.144,.12,.138),"iron")
    if variant==4:
        for z in (f,-d):
            m.box((0,3.36,z),(3.99,.28,.188),trim)
            for sign in (-1,1):
                m.box((sign*1.93,1.62,z),(.19,3.23,.135),"cement")
                m.box((sign*1.923,3.16,z),(.24,.19,.214),trim)
    # Vestibule. The hinged leaf is parked against the left wall.
    m.box((door+.78,1.42,f-.858),(.113,.778,.841),"iron")
    for row in range(3):
        for col in range(2):
            z=f-.668-.395*col
            m.box((door+.715,1.16+row*.258,z),(.044,.241,.38),trim if col else "green")
            m.box((door+.684,1.21+row*.258,z),(.029,.032,.26),"iron")
    m.box((door+.938,1.369,f+.022),(.154,.314,.094),"enamel_edge")
    m.box((door+.938,1.427,f+.08),(.112,.121,.03),"zinc")
    for k in range(3):
        m.box((door+.938,1.277+k*.03,f+.075),(.089,.016,.025),"cream")
    m.rod((door-.66,1.93,f-.17),(door-.34,2.39,f-.18),.021,"iron")
    m.box((door-.37,2.36,f-.12),(.46,.064,.146),"zinc")
    m.box((door-.43,1.1,f-1.627),(.035,.32,.044),"grip")
    for y in (.959,1.241):
        m.rod((door-.43,y,f-1.68),(door-.43,y,f-1.627),.013,"iron")
    # Leave room directly over the lamp and the canonical courtyard canopy.
    # The through house has glass immediately on the negative X side.
    # The solid pier above the intercom clears the door trim and the arch.
    half=.17 if variant==4 else .228
    plaque=door+(1.345 if variant==4 else 1.535)
    assert plaque-half > door+1.16   # includes the canopy downpipe and clips
    assert plaque+half <= (w if variant!=4 else -2.05)
    for pane in spec.window_slots:
        if pane.side=="Front" and pane.floor==0:
            assert abs(plaque-pane.center_source[0]) > pane.size_m[0]/2+half+.095
    m.box((plaque,1.985,f+.033),(2*half,.308,.071),"green")
    for dx in (-half+.02,half-.02):
        m.box((plaque+dx,1.985,f+.071),(.014,.015,.012),"zinc")
    m.box((door+1.101,.22,f+.06),(.45,.42,.106),"cement")
    # Roof deck, counterflashing and chimney cap.
    y=h+.18
    x=w-1.172
    z=f-.93
    m.box((x,y+.028,z),(1.56,.059,1.42),"iron")
    m.box((x,y+.485,z),(.914,.94,.706),infill)
    m.box((x,y+.93,z),(.999,.093,.79),"iron")
    for dx in (-.242,.242):
        m.pot(x+dx,y+.95,z,.145,.246,"zinc")
        m.pot(x+dx,y+1.196,z,.191,.061,"iron")
    if family!=2:
        x=-w+1.19
        m.box((x,y+.072,z),(.54,.144,.48),"cement")
        m.rod((x,y+.134,z),(x,y+2.37,z),.032,"iron")
        m.rod((x-.74,y+2.32,z),(x+.74,y+2.32,z),.024,"iron")
        for i in range(5):
            q=x-.64+.32*i
            m.rod((q,y+2.344,z-.22-i*.039),(q,y+2.344,z+.22+i*.039),.012,"zinc")


def details():
    for i,finish in enumerate(("slate","cement","green","oldwood")):
        m=part("Hood"+str(i))
        m.box((0,0,.417),(2.29,.095,.918),finish,(3,0,0))
        m.box((0,-.032,.885),(2.32,.111,.061),"zinc")
        for x in (-1.03,1.03):
            m.rod((x,-.445,.015),(x,-.06,.768),.034,"iron")
        if i in (0,2):
            for j in range(7):
                m.box((-.87+j*.29,.054,.424),(.033,.036,.888),"zinc",(3,0,0))
    # Shallow openings framed between the jambs on the back.
    for i,name in enumerate(("Blind","Drape","Screen")):
        m=part(name)
        if i==0:
            for j in range(10):
                m.box((0,.683-.088*j,0),(.675,.082,.043),"cream" if j!=6 else "plaster",(14,0,0))
        if i==1:
            for j in range(4):
                m.box((-.284+.072*j,0,.018*(j%2)),(.083,1.35,.041),"stripe",(0,-8+j*6,0))
        if i==2:
            m.box((.06,-.34,.006),(.49,.398,.106),"dark")
            m.box((.06,-.321,.066),(.427,.299,.032),"enamel")
            m.box((.06,-.565,.02),(.552,.065,.118),"wood")
    m=part("Airer")
    for z in (-.24,.24):
        for dx in (-1,1):
            m.rod((dx*.32,0,z),(-dx*.32,.88,z),.014,"zinc")
    for j in range(5):
        m.rod((-.36,.88,-.24+j*.12),(.36,.88,-.24+j*.12),.011,"iron")
    m.box((0,.612,.255),(.43,.56,.026),"stripe")
    m=part("Cupboard")
    m.box((0,.59,0),(.59,1.18,.44),"oldwood")
    m.box((0,.59,.221),(.518,1.09,.037),"green")
    m.box((-.18,.58,.248),(.053,.096,.035),"iron")
    for x in (-.16,.08):
        m.pot(x,1.18,0,.097,.218,"jar")
        m.pot(x,1.398,0,.09,.027,"cream")
    m=part("Stool")
    m.box((0,.44,0),(.4,.052,.344),"seat")
    for x in (-.152,.152):
        for z in (-.124,.124):
            m.box((x,.207,z),(.044,.414,.044),"oldwood")
            m.pot(x,.466,z,.014,.004,"zinc")
            m.box((x,.470,z),(.021,.001,.004),"iron")
    m.box((0,.302,-.124),(.294,.043,.035),"wood")
    m=part("Driver")
    m.rod((0,0,0),(0,0,.16),.008,"zinc")
    m.rod((0,0,0),(0,0,-.122),.024,"green")
    for z in (0,-.107):
        m.rod((0,0,z),(0,0,z-.012),.027,"enamel_edge")
    m=part("Basket")
    m.box((0,.087,0),(.514,.174,.412),"mat")
    for sign in (-1,1):
        x=sign*.251
        m.box((x,.133,0),(.035,.235,.433),"mat")
        m.box((0,.133,.203*sign),(.498,.235,.033),"mat")
        for y in (.04,.229):
            m.rod((x,y,-.213),(x,y,.213),.015,"wood")
            m.rod((-.251,y,.213*sign),(.251,y,.213*sign),.015,"wood")
        for z in (-.088,.088):
            m.rod((x,.233,z),(sign*.266,.32,z),.014,"wood")
        m.rod((sign*.266,.32,-.088),(sign*.266,.32,.088),.017,"wood")
    m.box((0,.19,0),(.448,.057,.36),"stripe")
    # Each section has a real hinge at its upper hem. Three columns and
    # two rows turn into six layers of cloth at constant thickness.
    m=part("Sheet")
    for j in range(2):
        m.box((-.086+j*.172,-.18,0),(.175,.36,.024),
              "linen" if j%2 else "stripe")
        m.rod((-.086+j*.172,-.348,-.006),(-.086+j*.172,-.012,-.006),.008,"linen")
    for sign in (-1,1):
        m.rod((sign*.166,-.005,0),(sign*.166,-.354,0),.013,"stripe")


def yards():
    m=part("Mend")
    for k in range(3):
        m.box((k*.14-.14,0,0),(.134,.061,.484),"oldwood" if k==0 else "wood")
    for z in (-.18,.18):
        m.box((0,-.028,z),(.456,.052,.065),"iron")
        for x in (-.14,.14):
            m.pot(x,.03,z,.017,.009,"zinc")
    m=part("Clips")
    m.pot(0,0,0,.117,.118,"enamel")
    for k in range(6):
        m.box((math.cos(k)*.063,.123,math.sin(k)*.066),(.027,.093,.022),
              ("wood","green","rose")[k%3],(k*3,16*k,8))
    m=part("Leads")
    for x in (-.21,.21):
        m.rod((x,-.37,0),(x,.062,0),.023,"iron")
        m.rod((x,.062,0),(x,.062,.122),.023,"zinc")
        m.rod((x,.062,.122),(x,.113,.122),.019,"iron")
        for j in range(9):
            a=j*math.tau/9
            b=(j+1)*math.tau/9
            def loop(t):
                return (x+.069*math.cos(t),-.241+.324*math.sin(t),.075)
            m.rod(loop(a),loop(b),.016,"oldwood" if x>0 else "green")
    m=part("WashPipe")
    for x in (-.41,.41):
        m.rod((x,-1.32,.092),(x,1.44,.092),.033,"zinc")
        for y in (-1.21,.16,1.36):
            m.box((x,y,.049),(.114,.042,.185),"iron")
    m.rod((-.41,1.44,.092),(.41,1.44,.092),.033,"zinc")
    m.box((0,.172,.068),(.76,.748,.19),"green")
    for j in range(7):
        m.box((0,-.061+j*.075,.171),(.568,.046,.069),"zinc",(21,0,0))
    m=part("StallTies")
    for x in (-1.32,1.32):
        for j in range(3):
            m.box((x,1.95+j*.055,1),(.143,.041,.14),"mat")
        m.rod((x,2.05,1),(x*.72,2.277,1),.019,"mat")
    m=part("Caddy")
    m.box((0,.042,0),(.188,.084,.115),"green")
    for i in range(6):
        m.box((-.01,.109,-.03+.011*i),(.139,.113,.009),"linen",(0,0,3*i-5))
    m=part("PipeShoe")
    for y in (-.69,.2,.96):
        m.box((0,y,.046),(.18,.062,.16),"iron")
    m.rod((0,-.843,.105),(0,1.222,.105),.082,"zinc")
    m.rod((0,-.843,.105),(0,-1.04,.292),.082,"zinc")
    m=part("Glasshouse")
    for x in (-1.86,.63,1.69):
        for z in (-1.22,1.24):
            m.box((x,.41,z),(.876,.34,.575),"oldwood")
            m.box((x,.59,z),(.825,.04,.514),"soil")
            kit["plant"](m,x,.61,z,1.93,True)
    for x in (-1.27,1.27):
        m.rod((x,.24,1.88),(x,2.146,1.88),.03,"green")
    m=part("RainChain")
    for sign in (-1,1):
        x=sign*3.88
        m.rod((x,.227,.256),(x,2.817,.256),.054,"zinc")
        m.rod((x,2.817,.256),(x,2.84,1.124),.054,"zinc")
        for y in (.41,2.47):
            m.box((x,y,.211),(.164,.052,.172),"iron")
    m=part("Chalk")
    for j in range(4):
        for k in range(2 if j%2 else 1):
            x=(k-.5)*.319 if j%2 else 0
            for z in (-.15,.15):
                m.box((x,.002,j*.31+z),(.301,.003,.012),"cream",(0,j-3,0))
            for dx in (-.15,.15):
                m.box((x+dx,.002,j*.31),(.012,.003,.293),"cream",(0,j-2,0))
    m=part("Toy")
    m.box((0,.055,0),(.177,.071,.114),"wine")
    m.box((.019,.11,0),(.086,.053,.097),"slate")
    for x in (-.058,.058):
        m.rod((x,.03,-.063),(x,.03,.063),.03,"iron")
    m=part("Patch")
    for j in range(4):
        m.box((-.282+j*.188,.002,0),(.181,.004,.416),"cement" if j!=1 else "plaster")
    m=part("Drain")
    m.box((0,.001,0),(.623,.006,.334),"iron")
    for j in range(10):
        m.box((-.28+j*.062,.006,0),(.024,.007,.302),"zinc")
    m=part("Tread")
    for j in range(10):
        for sign in (-1,1):
            m.box((sign*.042,.002,-.45+.1*j),(.075,.003,.033),"dark",(0,sign*19,0))
    m=part("Lilac")
    for j in range(6):
        a=j*2.4
        end=(.19*math.cos(a),.38+(j%3)*.142,.18*math.sin(a))
        m.rod((0,-.074,0),end,.014,"oldwood")
        for k in range(3):
            m.box((end[0],end[1]-.117*k,end[2]),(.221,.065,.149),
                  "sage" if k==0 else "leaf",(17,31*j+32*k,30-11*k))
        if j%2:
            m.pot(end[0],end[1],end[2],.063,.13,"rose",base=1.35)
    m=part("Roots")
    for k in range(5):
        a=k*1.26
        m.rod((0,.114,0),(.59*math.cos(a),-.026,.59*math.sin(a)),.047,"oldwood")
    m=part("Edging")
    for i in range(5):
        m.box((-.51+.255*i,.076,0),(.242,.19,.118),"cement" if i!=3 else "brick",(i-2,2*i,i-3))
    m=part("Rack")
    for x in (-.68,.68):
        m.rod((x,-.06,0),(x,1.7,0),.029,"iron")
        for y in (.26,1.55):
            m.rod((x,y,0),(x,y,-.21),.026,"iron")
    m.rod((-.71,1.684,0),(.71,1.684,0),.021,"zinc")
    m=part("Buggy")
    for x in (-.196,.196):
        m.rod((x,.105,-.24),(x,.851,.471),.018,"iron")
        m.rod((x,.105,.24),(x,.555,-.23),.019,"zinc")
        for z in (-.24,.24):
            m.rod((x-.03,.101,z),(x+.03,.101,z),.102,"iron")
    m.rod((-.2,.851,.471),(.2,.851,.471),.023,"oldwood")
    m.box((0,.503,0),(.396,.213,.633),"green")
    m.box((0,.714,-.223),(.406,.284,.219),"stripe",(-18,0,0))


def main():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    for v in range(1,6):
        spec=coastal_prototype("Residential",v)
        for k in range(3):
            shell(v,k,spec)
    details()
    yards()
    digest=hashlib.sha256()
    bounds={}
    for m in modules:
        assert m.name not in bounds
        for solid,finish in m.parts:
            assert bp.signed_volume(solid)>0,(m.name,finish)
        axes=list(zip(*(v for (verts,_),_ in m.parts for v in verts)))
        bounds[m.name]=[[round(f(axis),5) for axis in axes] for f in (min,max)]
        digest.update(repr((m.name,m.parts)).encode())
        m.export()
    assert bounds["Stool"][0][1]==0 and bounds["Basket"][0][1]==0
    assert len([k for k in bounds if k.startswith("House")])==15
    text=json.dumps(dict(unit="metre",sha256=digest.hexdigest(),unity_bounds=bounds),indent=2)+"\n"
    kit["paint"]("--validate-only" in sys.argv)
    manifest=OUT/"ResidentialBank.json"
    if "--validate-only" in sys.argv:
        assert manifest.read_text()==text
    else:
        bpy.ops.export_scene.fbx(filepath=str(OUT/"ResidentialBank.fbx"),object_types={"MESH"},
            axis_forward="-Z",axis_up="Y",apply_scale_options="FBX_SCALE_ALL",bake_space_transform=False,
            add_leaf_bones=False,bake_anim=False,mesh_smooth_type="OFF",use_custom_props=False)
        manifest.write_text(text)
    print("RESIDENTIAL BANK OK",len(bounds),digest.hexdigest())


if __name__=="__main__":
    main()
