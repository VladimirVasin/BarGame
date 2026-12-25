"""Fixed portraits on the connected female face. Bind-space metres, +X left."""
import itertools
from math import cos, pi, sin

import default_woman_face
import npc_detail_geometry as geo
from mathutils import Vector as V
from mathutils.bvhtree import BVHTree
from player_anatomy import bell

# The south neighbour has a broad, soft jaw. The north neighbour has a long
# bridge and hollow cheeks. The smoker purses her mouth under heavy lids.
FEATURES = {
    "South": {"EyeRound": .38, "EyeDrooping": .62, "Cheeks": .80, "Lips": -.25, "Bridge": -.25, "Volume": .57, "Brow": .25},
    "North": {"EyeAlmond": .76, "EyeUpswept": .24, "Cheeks": -.48, "Bridge": .85, "Tip": .42, "Cant": .26, "Arch": .44},
    "Smoker": {"EyeHooded": 1., "Cheeks": .15, "Lids": .50, "Tip": -.46, "Cant": -.44, "Volume": -.38, "Orbit": .35},
    "Board": {"EyeUpswept": .67, "EyeOval": .33, "Cheeks": .49, "Arch": .55, "Lips": .20, "Bridge": .36, "Tip": .24},
    "Worker": {"EyeOval": .61, "EyeHooded": .39, "Cant": -.14, "Bridge": .25},
    "Seamer": {"EyeAlmond": .47, "EyeOval": .53, "Cheeks": .31, "Lips": .42, "Tip": -.36, "Arch": .28, "Cant": .12},
}


def ramp(x):
    x = min(1., max(0., x))
    return x*x*(3-2*x)


def fit(p, name):
    x, y, z = p
    a = abs(x)
    width, jaw, height, nose, smile = {
        "South": (1.017, .14, 1.046, -.002, .002),
        "North": (.90, -.09, 1.104, .006, -.001),
        "Smoker": (.972, .045, 1.065, .003, -.004),
        "Board": (.94, .10, 1.06, .002, .003),
        "Worker": (.974, -.02, 1.05, 0, 0),
        "Seamer": (.986, -.035, 1.03, -.001, .001)
    }[name]
    delta = V((x*(width-1+jaw*bell(z,1.543,.027)), 0, (height-1)*(z-1.689)))
    front = ramp((-y-.048)/.034)
    delta.y -= front*nose*bell(x,0,.013)*bell(z,1.578,.018)
    delta.z += front*smile*bell(a,.024,.011)*bell(z,1.537,.014)
    if name in ("South", "North", "Smoker"):
        delta.z -= .005*front*bell(a,.048,.022)*bell(z,1.575,.018)
        delta.y -= .003*front*bell(a,.036,.018)*bell(z,1.598,.006)
        delta.y += .002*front*bell(a,.018+(1.57-z)*.38,.006)*bell(z,1.552,.024)
        delta.z -= .003*front*bell(a,.039,.021)*bell(z,1.633,.012)
    if name == "Smoker":
        lip = front*bell(z,1.538,.013)*bell(a,0,.024)
        delta.x -= .18*x*lip
        delta.y -= .004*lip
    if name == "Board":
        delta.z += .003*front*bell(x,.039,.023)*bell(z,1.631,.011)
    return delta


def portrait(builder, names, put=None):
    class Portrait:
        @staticmethod
        def add(name, geom, bone, color, role):
            face = name == "GEO_FaceSurface"
            if put is None:
                return builder.add(name,geom,bone,"white" if face else "skin","facial_sculpt" if face else "body")
            return put(name,geom,("yard_sculpt" if names[0]=="South" else "board_sculpt")
                       if face else "neighbour_skin",bone,"facial_sculpt" if face else "body")

    default_woman_face.build(Portrait())
    for part in builder.result.parts[-2:]:
        obj = part.obj
        mesh = obj.data
        is_face = obj.name == "GEO_FaceSurface"
        if not mesh.shape_keys:
            obj.shape_key_add(name="Basis", from_mix=False)
        keys = mesh.shape_keys.key_blocks
        variants = [obj.shape_key_add(name="Portrait."+name, from_mix=False) for name in names[1:]]
        for v in mesh.vertices:
            offsets = []
            for name in names:
                delta = fit(v.co+obj.location,name)
                if is_face:
                    for channel, amount in FEATURES[name].items():
                        delta += amount*(keys["Identity."+channel].data[v.index].co-v.co)
                offsets.append(delta)
            for key in keys:
                key.data[v.index].co += offsets[0]
            v.co += offsets[0]
            for key, offset in zip(variants, offsets[1:]):
                key.data[v.index].co = v.co+offset-offsets[0]
        for key in list(keys)[::-1]:
            if key.name.startswith("Identity."):
                obj.shape_key_remove(key)
        if is_face:
            for uv in mesh.uv_layers.active.data:
                uv.uv.y = .9375
            if names[0] == "Seamer":
                warm = obj.shape_key_add(name="Face.Grin", from_mix=False)
                for v in warm.data:
                    x,y,z = v.co+obj.location
                    if y < -.072:
                        v.co.z += .003*bell(abs(x),.024,.015)*bell(z,1.532,.018)
                        v.co.y -= .002*bell(abs(x),.044,.020)*bell(z,1.571,.015)
                soft = obj.shape_key_add(name="Face.Smirk", from_mix=False)
                for point, target in zip(soft.data, warm.data):
                    point.co = point.co.lerp(target.co,.42)
        mesh.update()
    # Both pieces meet on the 72° temple ring. Use the same averaged
    # normal on either side, even though only the front carries expressions.
    face, skull = (part.obj for part in builder.result.parts[-2:])
    normals = [[v.normal.copy() for v in obj.data.vertices] for obj in (face,skull)]
    for i,v in enumerate(skull.data.vertices):
        if i%19 not in (0,18):
            continue
        p = v.co+skull.location-face.location
        closest = min(face.data.vertices,key=lambda u:(u.co-p).length_squared)
        if (closest.co-p).length > .00001:
            raise RuntimeError("Portrait temple boundary separated from skull")
        j = closest.index
        normals[0][j] = normals[1][i] = (normals[0][j]+normals[1][i]).normalized()
    for obj, values in zip((face,skull),normals):
        obj.data.normals_split_custom_set_from_vertices(values)


def grid(rows):
    n = len(rows[0])
    return ([p for row in rows for p in row],
            [(i,i+1,i+1+n,i+n) for i in range((len(rows)-1)*n) if (i+1)%n])


def creases(put, face):
    # Follow the actual cheeks and temples of each neighbour. The thin
    # tapered folds end outside the moving areas of the lips and lids.
    def lines(key):
        vertices = [p.co+face.location for p in face.data.shape_keys.key_blocks[key].data]
        surface = BVHTree.FromPolygons(vertices,[tuple(p.vertices) for p in face.data.polygons])
        points, faces = [], []
        for sign in (-1,1):
            for x,z,dx,dz,width in ((.051,1.598,.018,-.009,.0009),
                                    (.051,1.592,.013,-.012,.0007),
                                    (.020,1.560,.013,-.024,.0011),
                                    (.020,1.583,.029,-.005,.0008)):
                for i in range(9):
                    t = i/8
                    for edge in (0,1):
                        u = sign*(x+t*dx+.002*sin(t*pi))
                        h = z+t*dz+(.5-edge)*width*(.31+sin(t*pi))*1.65
                        p = surface.ray_cast(V((u,-.20,h)),V((0,1,0)))[0]
                        points.append((u,p.y-.00105,h))
                    k = len(points)-4
                    if i:
                        quad = (k,k+1,k+3,k+2)
                        faces.append(quad if sign>0 else quad[::-1])
        return points,faces
    folds = put("ACC_Creases",lines("Basis"),"gran_folds","head","surface_detail")
    folds.shape_key_add(name="Basis",from_mix=False)
    for variant in ("Portrait.North","Portrait.Smoker"):
        shape = folds.shape_key_add(name=variant,from_mix=False)
        for dest,p in zip(shape.data,lines(variant)[0],strict=True):
            dest.co = V(p)-folds.location


def scarf(put, api):
    # One folded kerchief with a turned edge and an open oval for the face.
    rows = []
    for z,w,d,y,start in (
            (1.423,.076,.097,-.010,.12),(1.453,.080,.108,-.012,.13),
            (1.502,.093,.116,-.012,.66),(1.578,.104,.125,-.009,.94),
            (1.628,.106,.118,-.010,.82),(1.658,.103,.115,-.010,.55),
            (1.676,.096,.108,-.010,0),(1.706,.080,.093,-.008,0),
            (1.729,.059,.068,-.002,0),(1.744,.032,.036,-.001,0),(1.750,.001,.001,0,0)):
        ring = []
        for i in range(25):
            a = start+(2*pi-2*start)*i/24
            r = 1+.022*sin(7*a+z*7)+.013*cos(5*a)
            ring.append((w*r*sin(a), y-d*r*cos(a),z+.013*start*sin(a)))
        rows.append(ring)
    put("CLO_Scarf",grid(rows),"gran_scarf","head","signature_silhouette")
    for i,s in ((0,1),(-1,-1)):
        edge = [row[i] for row in rows[:7]]
        put("CLO_ScarfHem."+str(i),api.combine_geometry(*[
            geo.segment(a,b,((0,.0045,1),(1,.0045,1)),7) for a,b in itertools.pairwise(edge)]),"gran_scarf_dark")
        put("CLO_ScarfTail."+str(i),geo.segment((0,-.119,1.435),(s*.061,-.148,1.354+s*.017),
            ((0,.014,.68),(.42,.028,.44),(.72,.032,.33),(1,.009,.49)),9),"gran_scarf")
    put("CLO_ScarfKnot",api.make_ellipsoid((.002,-.123,1.438),(.033,.023,.026),10,5),"gran_scarf_dark")


def shape(obj, name, transform):
    if not obj.data.shape_keys:
        obj.shape_key_add(name="Basis",from_mix=False)
    key = obj.shape_key_add(name="Portrait."+name,from_mix=False)
    for v in key.data:
        v.co = transform(v.co+obj.location)-obj.location


def body(builder, api, yard):
    def put(name, geom, color, bone="head", role="clothing"):
        obj = builder.add_part(name,geom,bone,role,color,bind_space=True)
        for poly in obj.data.polygons:
            poly.use_smooth = len(poly.vertices) <= 4
        return obj

    portrait(builder, ("South","North","Smoker") if yard else ("Worker","Board"), put)
    if yard:
        creases(put,builder.result.parts[-2].obj)
    put("GEO_Neck",geo.shell(((1.364,.072,.056,0),(1.417,.062,.056,-.006),
        (1.472,.046,.049,-.011),(1.526,.056,.056,-.014))),"neighbour_skin","neck","body")
    hair = "gran_silver" if yard else "board_hair"
    put("CLO_Hair",api.make_ellipsoid((0,.009,1.668),(.081,.084,.051) if yard else (.093,.097,.065),18,8),hair)
    for side,s in (("L",1),("R",-1)):
        if not yard:
            put("GEO_Ear."+side,api.make_ellipsoid((s*.088,-.013,1.59),(.012,.019,.031),9,5),
                "neighbour_skin","head","body")
        if yard:
            put("ACC_Temple."+side,geo.segment((s*.043,-.091,1.667),(s*.080,-.055,1.593),
                ((0,.009,.63),(.46,.011,.76),(.79,.009,.52),(1,.001,.76)),8),hair)
            continue
        for j in range(3):
            put(f"ACC_Lock{j}."+side,geo.segment((s*(.037+j*.014),-.064,1.677),
                (s*(.088+j*.002),-.048+j*.013,1.598-j*.008),
                ((0,.012,.60),(.37,.021,.64),(.78,.015,.67),(1,.003,.72)),8),
                hair if j!=1 else "neighbour_streak")
    if yard:
        start = len(builder.result.parts)
        scarf(put,api)
        for part in builder.result.parts[start:]:
            def north(p):
                return V((p.x*.956+.022*ramp((1.52-p.z)/.10),p.y,p.z))
            def smoker(p):
                return V((p.x-.024*ramp((1.52-p.z)/.10),p.y,p.z-.024*ramp((1.54-p.z)/.10)))
            shape(part.obj,"North",north)
            shape(part.obj,"Smoker",smoker)
    else:
        put("CLO_Cap",geo.shell(((1.65,.101,.113,-.009),(1.687,.102,.115,-.005),
            (1.716,.092,.105,.004),(1.742,.055,.068,.018),(1.75,.021,.029,.022)),24,.018,12),
            "weigh_cap","head","signature_silhouette")
        put("CLO_CapBand",geo.shell(((1.647,.103,.115,-.009),(1.652,.106,.118,-.009),
            (1.678,.106,.118,-.007),(1.685,.102,.116,-.006)),40,.014,20),"weigh_cap")
        put("CLO_Bun",api.make_ellipsoid((0,.097,1.563),(.055,.048,.052),14,7),hair)
    clothes(put,api,yard)


def clothes(put,api,yard):
    wool, trim = ("gran_robe","gran_robe_dark") if yard else ("weigh_jacket","weigh_jacket_dark")
    legs = "gran_wool" if yard else "weigh_trousers"
    hem = ((.354,.263,.205,.006),(.375,.262,.204,.006),(.545,.253,.194,.010),
           (.726,.239,.176,.012),(.880,.220,.158,.012)) if yard else (
           (.792,.206,.138,.011),(.812,.214,.144,.009),(.880,.213,.143,.008))
    rows = hem+((.975,.214,.153,.005),(1.056,.212,.151,0),(1.143,.210,.148,0),
                (1.235,.209,.154,-.005),(1.30,.212,.146,-.003),(1.361,.238,.129,.002),
                (1.409,.231,.108,.003),(1.439,.163,.089,.002),(1.444,.064,.064,-.005))

    def garment(name,geom,color):
        obj = put(name,geom,color,"pelvis")
        obj["bp_joint_surface"] = True
        obj.vertex_groups.clear()
        for v in obj.data.vertices:
            x,_y,z = v.co+obj.location
            spine = ramp((z-.89)/.185)
            chest = ramp((z-1.10)/.15)
            foot = ramp((.90-z)/.25) if yard else 0
            shin = ramp((.59-z)/.25)
            left = ramp((x+.08)/.16)
            weights = {"pelvis":1-spine-foot,"spine":spine-chest,"chest":chest,
                       "thigh.L":foot*left*(1-shin),"thigh.R":foot*(1-left)*(1-shin),
                       "shin.L":foot*left*shin,"shin.R":foot*(1-left)*shin}
            for bone, weight in weights.items():
                if weight>0:
                    group = obj.vertex_groups.get(bone) or obj.vertex_groups.new(name=bone)
                    group.add([v.index],weight,"REPLACE")
        if yard:
            for variant,slim in (("North",.18),("Smoker",.085)):
                def contour(p, slim=slim):
                    k = 1-slim*ramp((1.379-p.z)/.20)
                    return V((p.x*k,p.y*k,p.z))
                shape(obj,variant,contour)
        return obj

    garment("CLO_Housecoat" if yard else "CLO_Quilt",geo.shell(rows,28,.014,9),wool)
    def patch(subset, width, offset=0, depth=.008):
        return grid([[(offset+width*i/5,y-depth-d*(1-((offset+width*i/5)/w)**2)**.5,z)
                      for i in range(-5,6)] for z,w,d,y in subset])
    garment("CLO_Placket",patch(rows[:-1],.015,depth=.007),trim)
    for i,(z,w,d,y) in enumerate(rows[-9:-3]):
        garment(f"ACC_Button{i}",api.make_ellipsoid((0,y-d-.011,z),(.010,.006,.010),8,4),"button")
    if yard:
        garment("CLO_Apron",patch(hem[1:]+rows[5:6],.158,depth=.017),"gran_apron")
        garment("CLO_Pocket",patch(hem[2:4],.056,.076,.026),"gran_robe_light")
        garment("CLO_ApronBinding",patch(((.923,.216,.155,.009),rows[5]),.16,depth=.024),"gran_robe_dark")
    else:
        for i,(z,w,d,y) in enumerate(rows[1:-3]):
            garment("ACC_QuiltSeam"+str(i),geo.shell(((z-.003,w+.003,d+.003,y),
                (z+.003,w+.003,d+.003,y)),28),trim)
        for s in (-1,1):
            garment("CLO_Pocket"+str(s),patch(rows[2:5],.051,s*.107,.013),wool)
        put("CLO_KnitCollar",geo.shell(((1.375,.149,.126,0),(1.423,.126,.111,0),
            (1.451,.094,.087,-.003),(1.469,.078,.070,-.003)),24,.021,10),"weigh_cap","chest")
        put("CLO_Seat",geo.shell(((.715,.166,.095,.008),(.76,.193,.124,.008),(.86,.19,.126,.01))),legs,"pelvis")
    for side,s in (("L",1),("R",-1)):
        def limb(name,bone,stations,color,side=side):
            b = api.BONE_BY_NAME[bone+"."+side]
            geometry = geo.segment(b.head,b.tail,stations,12)
            if bone == "upper_arm":
                # Slope the shoulder into the collar above the arm pivot.
                for v in geometry[0]:
                    v.z -= .088*ramp((v.z-1.342)/.19)
            put(name+"."+side,geometry,color,b.name)
        limb("CLO_SleeveUpper","upper_arm",((-.245,.045,.76),(-.117,.077,.79),(.02,.081,.87),(.16,.075,.96),
            (.43,.067,.96),(.75,.061,.99),(.9,.062,1),(1,.054,1)),wool)
        if yard:
            limb("GEO_Forearm","forearm",((0,.054,1),(.19,.051,.96),(.34,.047,.96),(.78,.032,.97),
                (1.02,.028,.96)),"neighbour_skin")
            limb("CLO_Roll","forearm",((.10,.055,1),(.11,.059,1),(.155,.057,1),(.18,.060,1),(.24,.054,1)),trim)
        else:
            limb("CLO_SleeveLower","forearm",((0,.054,1),(.18,.059,.98),(.63,.052,1),(.89,.046,.96),(1,.039,1)),wool)
            limb("CLO_Cuff","forearm",((.85,.047,1),(.92,.049,1),(1.04,.038,1)),trim)
            limb("CLO_Thigh","thigh",((-.06,.083,1),(.12,.103,1),(.39,.091,.97),(.79,.073,1),(1,.065,1)),legs)
        limb("CLO_Shin","shin",((0,.065,1),(.22,.069,.95),(.48,.065,1),(.85,.049,1),(1,.047,1)),legs)
        for name,start,end,color in (("Boot",.019,.104,"shoe"),("Sole",0,.026,trim)):
            shoe = geo.shell(((start,.055,.121,-.071),(start+.006,.06,.129,-.072),
                         (end,.056,.121,-.068)) + (((.141,.049,.063,-.018),) if name=="Boot" else ()),16)
            for v in shoe[0]:
                v.x += s*.096
                if v.z>.1:
                    v.z -= .042*ramp((-v.y-.05)/.126)
            put("GEO_"+name+"."+side,shoe,color,"foot."+side,"body")
        bone = api.BONE_BY_NAME["hand."+side]
        hand = geo.hand(bone.head,bone.tail,side,1.27)
        if yard and side=="R":
            # Fingers wrap around the prop's actual grip, with a separate
            # relaxed pose for the cigarette socket on this same rig.
            centre = V(api.BEATER_GRIP)
            axis = V(api.BEATER_DIRECTION).normalized()
            radial = V((-1,0,0))
            across = radial.cross(axis)
            for i in range(4):
                key = "finger"+str(i)
                for j,v in enumerate(hand[key][0]):
                    u = (j//8)/3
                    a = -.98+u*3.6
                    r = .023+.008*cos(j*pi/4)
                    v.xyz = centre+axis*(.029-i*.019+.009*sin(j*pi/4))+r*(radial*cos(a)+across*sin(a))
        obj = put("GEO_Hand."+side,api.combine_geometry(*hand.values()),"neighbour_skin",bone.name,"body")
        if yard and side=="R":
            loose = geo.hand(bone.head,bone.tail,side,1.27)
            paper = next(p for p in api.HAND_PROPS if p.id=="cigarette")
            rod = api.hand_prop_rest_geometry(paper)["ACC_Cigarette"][0]
            start = sum(rod[:6],V())/6
            end = sum(rod[6:],V())/6
            # Keep the wrist in front of the lips. Match the paper slide in
            # DryingYardBabushkaPresentation.FitCigarette (metres).
            pinch = start.lerp(end,.32) - (end-start).normalized()*.065
            for i in range(4):
                finger = "finger"+str(i)
                a = V((-.721,-.019,1.061-i*.011))
                b = pinch+V((-.012,-.015,(.015,-.015)[i])) if i<2 else a+V((-.019,-.018,-.008))
                loose[finger] = geo.segment(a,b,((0,.010,1),(.4,.010,1),(.73,.009,1),(1,.007,.84)),8)
            loose["thumb"] = geo.segment((-.697,-.033,1.054),(-.744,-.046,1.057),
                ((0,.015,1),(.43,.015,1),(.78,.013,1),(1,.010,.84)),8)
            obj.shape_key_add(name="Basis",from_mix=False)
            key = obj.shape_key_add(name="Portrait.Smoker",from_mix=False)
            for point, v in zip(key.data,api.combine_geometry(*loose.values())[0],strict=True):
                point.co = v-obj.location

def preview(api,face,name):
    material = api.staged_male_anatomy.preview_sculpt(face, 0)
    image = next(n.image for n in material.node_tree.nodes if n.type=="TEX_IMAGE")
    iris,brow,skin = {"Seamer": (0x86522A,0x684434,0xB79A87),
                      "South": (0x654B34,0x756655,0xB59684),
                      "Board": (0x495D58,0x503A2C,0xB59684)}[name]
    for i,value in ((1,iris),(4,brow),(10,skin)):
        image.pixels[4*i:4*i+3] = [((value>>shift)&255)/255 for shift in (16,8,0)]
    return material
