"""School No. 3. Shared port finishes, +Z faces park, local paving top at zero."""
import importlib.util
import json
import sys
from pathlib import Path

sys.dont_write_bytecode = True
ROOT = Path(__file__).resolve().parents[1]
spec = importlib.util.spec_from_file_location("hall", ROOT / "tools/build-city-hall-3d-model.py")
hall = importlib.util.module_from_spec(spec)
spec.loader.exec_module(hall)
port = hall.port
port.SURFACE_TILES.update(SteelService=1.5, SteelOxide=1.5)


def school():
    a = hall.Assembly("CitySchool")
    b, r = a.box, a.rod
    b("ConcreteWall", (0, -.28, 0), (16.4, .52, 16.4))
    b("Asphalt", (0, -.06, 0), (16.4, .12, 16.4))
    # The two street elevations have a structural grid. Recess the classroom
    # glass behind the outside of the masonry and fit each sash in the reveal.
    a.surface("Brick").role = "ConcreteWall"
    a.surface("Shade").role = "SteelLight"
    a.surface("Hall").role = "SteelLight"
    a.surface("Shelter").role = "SteelLight"
    glazing = {}

    def pane(name, x, y, z, width, height, variant, end=False):
        a.surface(name).role = "SteelDark"
        size = (.042,height,width) if end else (width,height,.042)
        a.surface(name).box((x,y,z),size,port.DARK)
        glazing.setdefault(name,[]).append((x,y,z,width,height,variant,end))

    def trim(role, center, size):
        # Thin inset rebates. Their outer edging belongs to the bevelled frame.
        a.surface(role).box(center,size,port.METAL)

    b("ConcreteWall", (0,4.94,-4.7),(14.32,9.88,4.84))
    b("Brick",(0,.36,-4.7),(15.09,.82,5.67))
    b("Concrete",(0,.756,-4.7),(15.21,.12,5.81))
    for floor in range(3):
        y = 1.95+3.16*floor
        for side in (-1,1):
            front = side > 0
            z = -4.7+side*2.8
            for j in range(7):
                x = (j-3)*2.30
                if front and ((not floor and j==3) or (floor<2 and j==6)):
                    continue
                b("Plaster",(x,y,z-side*.18),(.45,2.09,.44))
                b("ConcreteWall",(x,y,z+side*.049),(.21,2.03,.045))
            for col,x in enumerate((-5.75,-3.45,-1.15,1.15,3.45,5.75)):
                if front and ((not floor and abs(x)<2) or (floor<2 and x>4)):
                    continue
                key = col+floor*5+(0 if front else 4)
                frame = "SteelLight" if key%4 else "Timber"
                depth = z-side*.21
                tint = ("Class","Dim","Class","Staff","Dim","Dim","Class")[key%7]
                pane(tint,x,y,depth-side*.105,1.87,2.02,key%4)
                b("Concrete",(x,y-1.063,z-side*.04),(2.13,.117,.65))
                b("SteelService",(x,y-.985,z-side*.027),(1.91,.046,.58))
                for dx in (-.89,.89,-.305,.305):
                    trim(frame,(x+dx,y,depth),(.064,2.04,.095))
                for dy in (-.95,.52,.95):
                    trim(frame,(x,y+dy,depth),(1.8,.059,.095))
                # Convector and furniture profiles vary from bay to bay.
                trim("SteelDark",(x,y-.86,depth-.055*side),(1.66,.14,.04))
                if key%3 != 1:
                    trim("Timber",(x+.14,y-.57,depth-.045*side),(1.27,.085,.046))
                    for dx in (-.39,.65):
                        trim("SteelDark",(x+dx,y-.737,depth-.04*side),(.047,.33,.05))
                    for k in range(key%4):
                        trim("SteelRust",(x+.39,y-.499+k*.052,depth-.045*side),(.27+.04*k,.045,.04))
                if key%3 == 1:
                    for k in range(3+key%5):
                        trim("Shade",(x,y+.88-k*.092,depth+side*.039),(1.76,.066,.039))
                if key%4 == 2:
                    for k in range(4):
                        trim("Fabric",(x-.827+.085*k,y,depth-.055*side),(.09,1.89,.046+(k%2)*.028))
            b("Plaster",(0,y+1.474,z-side*.18),(14.24,.91,.44))
            b("Concrete",(0,y+1.146,z+side*.075),(14.7,.11,.23))
            b("Steel",(0,y+1.247,z+side*.052),(14.3,.078,.125))
            b("Plaster",(0,y-.999,z-side*.18),(14.19,.29,.42))
            # Narrow infills at the corners and at the gym joint.
            for x in (-7.3,7.3):
                b("Brick",(x,y+.2,z-side*.26),(.45,3.19,.61))
        for side in (-1,1):
            # Stairwell end walls with long ribbed glazing and a lintel.
            x = 7.5*side
            for z in (-6.52,-2.88):
                b("Brick",(x-.14*side,y+.15,z),(.39,3.18,1.71))
            b("Plaster",(x-.145*side,y+1.52,-4.7),(.38,1,2.1))
            b("Concrete",(x-.09*side,y-1.10,-4.7),(.51,.18,2.35))
            pane("Hall",x-.23*side,y,-4.7,2.08,2.13,3,True)
            for dz in (-.99,-.32,.32,.99):
                trim("SteelService",(x-.09*side,y,-4.7+dz),(.126,2.13,.059))
            for dy in (-.55,.18,.91):
                trim("SteelLight",(x-.09*side,y+dy,-4.7),(.11,.052,2.06))
    # Stepped coping, rooftop exhausts, guttering and a ladder to the roof.
    b("Plaster",(0,9.66,-4.7),(15.09,.62,5.65))
    b("Concrete",(0,9.91,-4.7),(15.36,.21,5.94))
    b("Roof",(0,10.06,-4.7),(15.44,.12,6.02))
    for z in (-7.45,-1.95):
        b("ConcreteWall",(0,10.27,z),(15.14,.34,.18))
        b("SteelService",(0,10.46,z),(15.25,.064,.23))
        r("SteelDark",(-7.35,9.77,z+(.31 if z>-2 else -.31)),(7.35,9.77,z+(.31 if z>-2 else -.31)),.09)
    for x in (-5.3,2.1,3.4):
        b("Brick",(x,10.46,-5),(.72,.72,.74))
        b("SteelDark",(x,10.84,-5),(.85,.12,.86))
        for k in range(3):
            trim("Rubber",(x,10.48+.073*k,-4.62),(.53,.04,.05))
    for x in (-7.22,7.22):
        for z in (-7.75,-1.65):
            if x>0 and z>-2:
                continue
            r("SteelService",(x,.24,z),(x,9.8,z),.085)
            r("SteelDark",(x,.24,z),(x,.13,z+(.21 if z>-2 else -.21)),.09)
            for y in (1,3.1,5.4,7.4,9.6):
                b("SteelRust",(x,y,z),(.21,.065,.43))
    for z in (-6.85,-6.23):
        r("SteelRust",(-7.79,2.37,z),(-7.79,10.71,z),.034)
        for y in (2.6,5.8,9.6):
            r("SteelDark",(-7.79,y,z),(-7.45,y,z),.044)
    for k in range(25):
        r("SteelDark",(-7.79,2.53+k*.33,-6.85),(-7.79,2.53+k*.33,-6.23),.023)
    # The high gym strip sits between brick buttresses over the ball wall.
    b("Brick",(5.8,1.43,1.25),(3.4,2.94,6.4))
    b("ConcreteWall",(5.8,.25,1.25),(3.51,.54,6.47))
    b("Concrete",(5.8,2.91,1.25),(3.56,.18,6.53))
    b("ConcreteWall",(5.8,4.18,1.25),(2.68,2.53,6.4))
    b("Plaster",(5.8,5.64,1.25),(3.47,.61,6.42))
    b("Roof",(5.8,5.98,1.25),(3.76,.22,6.63))
    for x,side in ((4.1,-1),(7.5,1)):
        for z in (-1.78,.24,2.25,4.27):
            b("ConcreteWall",(x-.12*side,4.22,z),(.53,2.47,.27))
            b("Concrete",(x+.065*side,1.52,z),(.14,2.95,.22))
        for z in (-.77,1.24,3.25):
            pane("Gym",x-.22*side,4.18,z,1.79,2.43,2,True)
            for dz in (-.8,-.28,.28,.8):
                trim("SteelService",(x-.072*side,4.18,z+dz),(.114,2.38,.059))
            for dy in (-.48,.41):
                trim("SteelLight",(x-.075*side,4.18+dy,z),(.11,.063,1.76))
            b("Concrete",(x,3.04,z),(.53,.09,1.83))
    for x in (4.47,7.12):
        b("Brick",(x,4.18,4.37),(.82,2.5,.23))
    b("Steel",(5.8,4.22,4.48),(1.86,1.37,.075))
    for i in range(10):
        trim("SteelDark",(5.8,3.68+i*.12,4.55),(1.72,.065,.14))
    r("SteelService",(7.21,.19,4.59),(7.21,5.95,4.59),.093)
    for y in (.67,2.41,4.77,5.83):
        b("SteelRust",(7.21,y,4.57),(.24,.068,.33))
    # Continuous landing. Tread noses, worn rubber runner and round handrails.
    b("Concrete",(0,.09,.03),(3.57,.18,3.78))
    b("ConcreteWall",(0,.235,-.14),(3.57,.17,3.44))
    b("Rubber",(0,.33,.77),(1.93,.025,1.28))
    for side in (-1,1):
        x=side*1.67
        for z,y in ((.27,.32),(1.36,.32),(1.82,.18)):
            r("SteelDark",(x,y,z),(x,y+.9,z),.038)
            b("SteelService",(x,y+.02,z),(.14,.05,.14))
        for y in (.46,.91):
            r("Steel",(x,y+.32,.03),(x,y+.32,1.36),.037)
            r("Steel",(x,y+.32,1.36),(x,y+.18,1.82),.037)
        b("Brick",(side*1.58,1.73,-.94),(.29,3.46,2.04))
        b("Steel",(side*1.3,1.61,0),(.48,2.69,.18))
        for k in range(6):
            trim("SteelDark",(side*1.3,.55+k*.35,.097),(.39,.035,.044))
        r("SteelDark",(side*1.57,2.32,.12),(side*1.57,3.23,1.33),.041)
    b("SteelDark",(0,1.51,-1.86),(2.35,2.56,.12))
    b("Steel",(0,2.99,0),(2.9,.48,.18))
    b("Concrete",(0,3.43,.1),(4.65,.29,4.42))
    b("Roof",(0,3.65,.1),(4.76,.17,4.53))
    for k in range(12):
        trim("Steel",(0,3.25,-1.85+k*.357),(4.55,.079,.045))
    b("Steel",(0,3.47,2.34),(4.71,.33,.12))
    b("SteelLight",(0,3.63,2.38),(4.78,.048,.16))
    b("SteelLight",(0,2.99,.105),(2.54,.48,.065))
    b("SteelDark",(0,2.99,.138),(2.47,.417,.055))
    for x in (-1.17,1.17):
        for y in (2.84,3.14):
            r("SteelService",(x,y,.15),(x,y,.186),.021)
    a.surface("Entry").role = "SteelLight"
    b("SteelDark",(0,3.197,.94),(1.46,.121,.35))
    b("Entry",(0,3.116,.94),(1.31,.1,.25))
    b("SteelDark",(-1.52,2.52,.145),(.37,.44,.112))
    r("SteelOxide",(-1.52,2.52,.18),(-1.52,2.52,.34),.155,16)
    r("SteelLight",(-1.52,2.52,.34),(-1.52,2.52,.367),.036)
    r("SteelDark",(-1.52,2.67,.163),(-1.52,3.24,.163),.019)
    for side in (-1,1):
        pivot = port.empty("Leaf"+str(side), a.root, (side*1.09,.34,0))
        for role, center, size in (
            ("Steel",(-side*.54,1.21,0),(1.08,2.41,.092)),
            ("SteelDark",(-side*.54,1.67,.044),(.85,1.14,.035)),
            ("SteelService",(-side*.54,1.68,.079),(.87,.057,.055)),
            ("Timber",(-side*.54,.701,.052),(.84,.51,.033)),
            ("SteelLight",(-side*.96,1,.091),(.05,.39,.112)),
            ("SteelDark",(-side*.54,.146,.042),(.98,.21,.028))):
            g = port.Geometry()
            g.role = role
            port.chamfer(g, center, size, port.METAL, .009)
            port.obj(g, "Door"+str(side)+role+str(center[1]), pivot, a.material)
    # Open gates, one on each side of the main approach.
    for x0,x1,z in ((-8,-6,8),(-4,-1,8),(1,8,8)):
        fence(a,x0,x1,z,False)
    for x in (-8,8):
        fence(a,-6,8,x,True)
    for z in (1.1,4.4):
        for x in (-7.5,-5.52):
            r("Steel", (x,0,z), (x,2.43,z), .055)
        for x in (-7.28,-5.77):
            b("SteelDark", (x,.21,z), (.09,.42,.38))
        for offset in (-.17,0,.17):
            b("Timber", (-6.52,.44,z+offset), (1.86,.09,.15))
    b("Roof", (-6.52,2.5,2.75), (2.48,.17,3.93))
    for x,y in ((-3.95,1.71),(-2.8,1.71),(-1.65,1.41)):
        r("Steel", (x,0,5.85), (x,y,5.85), .052)
    for x,y in ((-3.95,1.7),(-2.8,1.4)):
        r("SteelRust", (x,y,5.85), (x+1.15,y,5.85), .037)
    for z in (1.15,3.15):
        r("SteelLight", (3.83,0,z), (3.83,1.51,z), .054)
        r("SteelLight", (3.83,1.5,z), (4.13,1.5,z), .043)
    r("SteelLight", (3.83,1.5,1.15), (3.83,1.5,3.15), .054)
    for z in (.52,3.89):
        for i in range(8):
            b("SteelService", (-3.6+i,.002,z), (.85 if i%3 else .56,.005,.054), .001)
    for x in (-4.12,0,3.52):
        b("SteelService", (x,.002,2.2), (.06,.005,3.36), .001)
    # Edge of the retaining cut. The uphill pavement is above the back yard.
    b("ConcreteWall",(0,.94,-8.07),(16.32,2.1,.18))
    b("Concrete",(0,2.04,-8.07),(16.4,.13,.23))
    for x in (-8,8):
        for k in range(3):
            b("ConcreteWall",(x,.29+k*.19,-6.65-k*.49),(.18,1.02+.49*k,.54))
    for x in (-6.96,5.89):
        b("ConcreteWall",(x,.126,6.52),(1.37,.25,1.34))
        b("Timber",(x,.25,6.52),(1.17,.06,1.14))
    for z in (1.1,4.4):
        for x in (-7.5,-5.52):
            r("Steel",(x,1.89,z),(x,2.42,z+(.51 if z<2 else -.51)),.041)
        for y in (.65,.84):
            b("Timber",(-6.52,y,z+(-.25 if z<2 else .25)),(1.89,.145,.052))
    b("SteelDark",(-6.52,2.39,2.75),(1.32,.085,.31))
    b("Shelter",(-6.52,2.314,2.75),(1.21,.077,.22))
    for x in (-7.64,-5.4):
        b("Steel", (x,2.47,2.75),(.16,.24,4.02))
    for z in (1.15,3.15):
        r("SteelLight",(3.83,0,z),(4.1,0,z),.041)
        for k in range(1,10):
            r("Fabric",(3.86,.15*k,z),(4.1,.15*k,z),.009,4)
    for k in range(1,13):
        r("Fabric",(3.86,1.49,1.15+k*.15),(4.09,1.49,1.15+k*.15),.009,4)
    root = a.finish()
    # Map each whole opening to one of the existing four City curtain variants.
    for mesh in root.children_recursive:
        key = mesh.name.split("__")[0].removeprefix("CitySchool")
        if mesh.type!="MESH" or key not in glazing:
            continue
        uv = mesh.data.uv_layers.active.data
        assert len(mesh.data.polygons) == len(glazing[key])*6
        for i,face in enumerate(mesh.data.polygons):
            x,y,z,w,h,v,end = glazing[key][i//6]
            for loop in face.loop_indices:
                p=mesh.data.vertices[mesh.data.loops[loop].vertex_index].co
                u = (p.y-z if end else p.x-x)/w+.5
                t = (p.z-y)/h+.5
                uv[loop].uv=((v%2+.035+.93*u)/2,(v//2+.035+.93*t)/2)
    return root


def fence(a, start, end, offset, vertical):
    def pos(p,y):
        return (offset,y,p) if vertical else (p,y,offset)
    for y in (.22,1.12):
        a.box("Steel",pos((start+end)/2,y),(.055,.07,end-start) if vertical else (end-start,.07,.055))
    for i in range((end-start)*4+1):
        if vertical and i in (0,(end-start)*4):
            continue
        post = i%8==0 or i==(end-start)*4
        p = start+i*.25
        a.rod("SteelDark",pos(p,0 if post else .16),pos(p,1.25 if post else 1.17),.05 if post else .019,6)


if __name__ == "__main__":
    port.base.reset()
    first = port.describe(school())
    port.base.reset()
    model = school()
    data = port.describe(model)
    assert first == data and data["bounds_max"][1] > 10 and data["triangles"] < 75000
    path = ROOT/"Assets/Resources/City/School/CitySchool.json"
    if "--validate-only" in sys.argv:
        assert json.loads(path.read_text()) == data
    else:
        path.parent.mkdir(exist_ok=True)
        port.base.export(model,path.with_suffix(".fbx"))
        path.write_text(json.dumps(data,indent=2)+"\n")
    print("CitySchool",data["triangles"])
