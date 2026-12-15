#!/usr/bin/env python3
"""Two street entrances, the east stair canopy and three measured runs."""
import argparse
import importlib.util
import json
from pathlib import Path
import sys

sys.dont_write_bytecode = True
import bpy

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "tools"))
spec = importlib.util.spec_from_file_location("house_court", ROOT / "tools/build-city-residential-courtyard-3d-model.py")
kit = importlib.util.module_from_spec(spec)
spec.loader.exec_module(kit)
port = kit.port
port.SURFACE_TILES.update({"LandingGlass": 1.0, "Brick": .9})
OUT = ROOT / "Assets/Resources/City/Hillside"
MANIFEST = "RidgePassages.json"
WEST, EAST, SHORT = 3.594, 6.207, 2.868


class Assembly:
    def __init__(self, name):
        self.root = port.empty(name)
        self.parts = {}

    def part(self, key):
        if key not in self.parts:
            self.parts[key] = kit.geometry(key.split("__")[-1])
        return self.parts[key]

    def box(self, key, p, size, color=port.METAL, bevel=.009):
        kit.box(self.part(key), p, size, color, min(bevel, min(size)*.21))

    def rod(self, key, a, b, r=.025, color=port.METAL):
        self.part(key).rod(a, b, r, color, 8)

    def finish(self, material):
        for key, part in self.parts.items():
            kit.emit(part, key.split("__")[0], self.root, material)
        return self.root

    def lamp(self, name, x, y, z):
        self.box("SteelDark", (x,y-.05,z), (.54,.10,.30))
        self.box(name+"__Lens", (x,y-.132,z), (.44,.08,.21), port.ICE, .014)
        port.empty("ANCHOR_"+name, self.root, (x,y-.24,z))


def house(mat):
    # Origin on the downstairs pavement, eight metres in from the street.
    h = Assembly("ThroughHouse")
    box, rod = h.box, h.rod
    for s in (-1,1):
        x = s*3.65
        box("Concrete", (x,-.20,0), (4.70,2,12), port.CONCRETE,.035)
        box("Brick", (x,6.45,0), (4.70,11.3,12), port.RUST,.034)
        box("Roof", (x,12.18,0), (4.96,.20,12.36), port.DARK,.024)
        for z in (-4.3,-1.52,1.36,4.3):
            for i in range(4):
                if i == 0 and z<2: continue
                y = 1.72 + i*3
                box("SteelLight", (s*6.035,y,z), (.12,1.64,1.48), port.CABIN)
                box("LandingGlass",(s*6.108,y,z),(.028,1.47,1.29),port.GLASS)
                box("SteelLight",(s*6.132,y,z+.19),(.039,1.54,.054),port.CABIN)
                box("Concrete",(s*6.12,y-.82,z),(.27,.085,1.62),port.EDGE)
        for f in (-1,1):
            for i in range(4):
                if f < 0 and i == 0: continue
                y = 1.75+3*i
                for dx in (-.99,.99):
                    xx = x+dx
                    box("SteelLight",(xx,y,6.04*f),(1.55,1.74,.11),port.CABIN)
                    box("LandingGlass",(xx,y,6.112*f),(1.36,1.58,.034),port.GLASS)
                    if (i+int(dx>0)+int(f>0)+int(s>0))%3==0:
                        box("Timber",(xx+.34,y,6.14*f),(.64,1.57,.042),port.WOOD)
                    box("SteelLight",(xx-.17,y,6.177*f),(.066,1.58,.054),port.EDGE)
                    box("Concrete",(xx,y-.89,6.092*f),(1.73,.11,.33),port.CONCRETE)
                box("Concrete",(x,y+.93,6.011*f),(4.69,.16,.07),port.CONCRETE)
        for off in (0,.22):
            xx = s*(5.78-off)
            box("Brick",(xx,12.57,1.63*s),(.41,.73,.58),port.RUST,.022)
            box("Concrete",(xx,12.98,1.63*s),(.47,.12,.68),port.EDGE)
        # Closed flat doors, reveal, inset panel, peephole, handle and sill.
        box("Plaster",(s*1.289,3.64,0),(.036,7.72,11.99),port.CABIN)
        b = WEST*.5
        z = -.38*s
        box("SteelDark",(s*1.253,b+1.10,z),(.064,2.2,1.12))
        box("Timber",(s*1.212,b+1.06,z),(.052,2.09,.99),port.WOOD)
        for yy in (.49,1.47):
            box("Timber",(s*1.181,b+yy,z),(.032,.82,.81),port.RUST)
        rod("SteelLight",(1.16*s,b+1.48,z),(1.14*s,b+1.48,z),.022,port.EDGE)
        rod("SteelLight",(1.17*s,b+1,z-.34),(1.09*s,b+1,z-.34),.027)
        rod("SteelLight",(1.09*s,b+1,z-.34),(1.09*s,b+1,z-.19),.019)
        box("Concrete",(s*1.17,b+.025,z),(.23,.052,1.10),port.EDGE)
        for off in (0,.14):
            p = (s*1.195,0,4.27+off)
            rod("SteelRust",p,(p[0],4.10,p[2]),.04,port.RUST)
            for y in (.91,2.19,3.43):
                box("SteelDark",(s*1.232,y,p[2]),(.13,.044,.112))
    for f in (-1,1):
        base = WEST if f < 0 else 0
        # A stepped soffit leaves daylight above both open mouths.
        box("Concrete",(0,base+3.12,6*f),(2.96,.24,2.9),port.EDGE,.022)
        box("Roof",(0,base+3.26,6.02*f),(3.12,.06,2.96),port.PAINT)
        h.lamp("Entry"+str(f+2),0,base+3,6.28*f)
        for row in range(2 if f>0 else 1):
            y = base+4.86+3.10*row
            box("SteelDark",(0,y,5.86*f),(2.62,3.36,.13))
            for i in range(4):
                xx = (i-1.5)*.618
                box("LandingGlass",(xx,y,5.969*f),(.57,2.71,.069),port.GLASS)
                for j in range(-3,4):
                    rod("LandingGlass",(xx+j*.074,y-1.35,6.01*f),(xx+j*.074,y+1.35,6.01*f),.014,port.GLASS)
                box("SteelLight",(xx+.30,y,6.025*f),(.048,2.85,.058),port.CABIN)
            box("SteelLight",(0,y+.39,6.047*f),(2.59,.062,.065),port.CABIN)
        rod("SteelDark",(-1.43,base+3.28,f*7.43),(1.43,base+3.28,f*7.43),.054)
        rod("SteelDark",(1.43,base+3.28,f*7.43),(1.43,base+3.19,f*6.22),.05)
        rod("SteelDark",(1.43,base+3.19,f*6.22),(1.43,base+.37,f*6.22),.05)
        rod("SteelDark",(1.43,base+.37,f*6.22),(1.43,base+.19,f*6.51),.05)
    box("Brick",(0,10.97,0),(2.63,2.42,12),port.RUST)
    box("Roof",(0,12.25,0),(2.73,.16,12.37),port.DARK)
    box("Concrete",(0,6.78,-1.12),(2.63,.26,9.5),port.CONCRETE)
    box("Concrete",(0,4.52,4.32),(2.63,.24,2.71),port.CONCRETE)
    box("Plaster",(0,5.62,3.24),(2.63,2.11,.17),port.CABIN)
    h.lamp("Middle",0,6.65,-.48)
    for row in range(3):
        for col in range(4):
            z,y = 4.73+.286*col,1.06+.258*row
            box("Steel",(-1.185,y,z),(.19,.25,.277),port.PAINT)
            box("SteelDark",(-1.084,y+.052,z),(.02,.028,.19),port.DARK)
            box("SteelLight",(-1.08,y-.039,z),(.024,.04,.086),port.CABIN)
    box("Steel",(1.17,1.39,5.34),(.21,1.21,.79),port.PAINT)
    for y in range(5):
        box("SteelDark",(1.055,1.67+.035*y,5.34),(.022,.017,.42))
    return h.finish(mat)


def gallery(mat):
    # Local zero at the middle landing, open on three sides. The canopy
    # follows the rise in three overlapping runs tied to one set of posts.
    g = Assembly("EastLaundry")
    box, rod = g.box, g.rod
    for x,y in ((-6.44,-EAST/4),(0,0),(6.44,EAST/4)):
        half = 2.99 if x == 0 else 1.22
        for s in (-1,1):
            for edge in (-1,1):
                xx = x+edge*1.204
                z = half*s
                box("Concrete",(xx,y-1.82,z),(.19,3.55,.19),port.CONCRETE,.02)
                box("Steel",(xx,y+1.57,z),(.106,3.18,.106),port.PAINT)
                box("SteelDark",(xx,y+.049,z),(.17,.112,.165))
                rod("SteelDark",(xx,y+2.46,z),(xx-edge*.57,y+3.09,z),.03)
            box("SteelDark",(x,y+3.105,half*s),(2.69,.133,.103))
        span = 4.56 if x==0 else 4.22
        cx = x if x==0 else x-(1.01 if x>0 else -1.01)
        depth = 6.61 if x==0 else 3.04
        box("Roof",(cx,y+3.22,0),(span,.092,depth),port.PAINT)
        for i in range(int(span/.143)):
            xx = cx-span*.5+.083+i*.143
            box("Steel",(xx,y+3.27,0),(.072,.064,depth),port.PAINT,.016)
            box("Steel",(xx,y+3.173,0),(.054,.057,depth),port.PAINT,.013)
        for s in (-1,1):
            box("SteelDark",(x+s*1.205,y+3.10,0),(.099,.12,half*2+.19))
        if x==0: g.lamp("Gallery",0,3.155,0)
        rod("SteelDark",(cx-span*.5,y+3.21,depth*.5),(cx+span*.5,y+3.21,depth*.5),.054)
    # Laundry is bound at this bar by the shared city cloth simulator.
    rod("SteelDark",(-1.205,2.08,-2.99),(1.205,2.08,-2.99),.012)
    for x in (-1.12,1.12):
        rod("SteelDark",(x,3.19,3.30),(x,3.06,2.89),.038)
        rod("SteelDark",(x,3.06,2.89),(x,.22,2.89),.038)
        rod("SteelDark",(x,.22,2.89),(x,.12,3.27),.038)
    return g.finish(mat)


def run(mat, name, rise, west=False):
    g = Assembly(name)
    for i in range(12):
        y = rise*(i+1)/12
        g.box("Concrete",(0,(y-.25)*.5,(i+.5)*.32),(2.6,y+.25,.32),port.CONCRETE,.011)
        for s in (-1,1):
            g.box("ConcreteWall",(s*.81,y-.012,i*.32+.017),(.67,.032,.04),port.EDGE,.006)
    for side in (-1,1):
        x=side*1.23
        def line(z, h): return (x,h+z*rise/3.84,z)
        g.rod("Timber" if west else "Steel",line(.04,1.06),line(3.8,1.06),.041 if west else .031,
              port.WOOD if west else port.PAINT)
        if not west:
            g.rod("Steel",line(.04,.3),line(3.8,.3),.017,port.PAINT)
        for i in range(5 if west else 21):
            z = .04+3.76*i/(4 if west else 20)
            g.rod("Steel",(x,rise*(int(z/.32)+1)/12,z),line(z,1.06),.024 if i%5==0 else .013,port.PAINT)
    return g.finish(mat)


def build():
    mat = port.base.material("HillsideHouseAuthoring")
    roots = [house(mat), gallery(mat), run(mat,"WoodGripRun",WEST/2,True),
             run(mat,"GalleryRun",EAST/4), run(mat,"CourtyardRun",SHORT/2)]
    bpy.context.view_layer.update()
    port.validate_surfaces(roots)
    models = [port.describe(r) for r in roots]
    assert all(m["triangles"] < cap for m,cap in zip(models,[36000,19000,4500,5500,5500]))
    assert all(abs(m["bounds_max"][2]-3.84)<.01 for m in models[2:])
    return roots, {"design_id":"ridge_passages_v1","models":models}


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--model-dir",type=Path,default=OUT)
    parser.add_argument("--validate-only",action="store_true")
    args = parser.parse_args(sys.argv[sys.argv.index("--")+1:])
    port.base.reset()
    roots, data = build()
    if args.validate_only:
        assert json.loads((args.model_dir/MANIFEST).read_text()) == data
    else:
        for root in roots:
            port.base.export(root,args.model_dir/(root.name+".fbx"))
        (args.model_dir/MANIFEST).write_text(json.dumps(data,indent=2)+"\n")
    port.base.reset()
    assert build()[1] == data
    print("RIDGE PASSAGES", [(m["name"],m["triangles"]) for m in data["models"]])
