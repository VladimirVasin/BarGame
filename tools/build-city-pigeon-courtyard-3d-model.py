"""Metric kit for the inhabited Ridge pigeon courtyard, using the shared loft atlas."""
import argparse
import hashlib
import importlib.util
import json
import math
import os
import sys
from pathlib import Path

sys.dont_write_bytecode = True
import bpy
from mathutils import Vector
from mathutils.bvhtree import BVHTree

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "tools"))
import bar_parts as parts
import interior_kit as kit

spec = importlib.util.spec_from_file_location("loft", ROOT / "tools/build-city-pigeon-loft-3d-model.py")
loft = importlib.util.module_from_spec(spec)
spec.loader.exec_module(loft)
Assembly = loft.Assembly
NAME = "PigeonCourtyard"
OUT = ROOT / "Assets/Resources/City/PigeonCourtyard"
SOURCE = ROOT / "ArtSource/City/PigeonCourtyard"
TEXTURE = ROOT / "Assets/Resources/City/PigeonLoft/PigeonLoftSurface.png"
PIVOTS = {"ViceHandle": (.615, .946, .46), "GrainLid": (-.29, .76, .03)}
PARENTS = {"BathWater": "Bath", "HandLampGlass": "HandLamp",
           "ViceHandle": "Workbench", "GrainLid": "GrainStore"}
ANCHORS = {
    "Bath": {"PerchBath": (0, .105, -.49), "BathDrink": (0, .086, -.37)},
    "ViceHandle": {"ViceGrip": (.10, 0, 0)},
    "GrainLid": {"GrainLidGripRight": (.12, .045, 0), "GrainLidGripLeft": (-.12, .045, 0),
                 "GrainLidHandle": (0, .065, 0)},
}


def fence(length, gate=False, repaired=False):
    m = Assembly()
    for x in (.022, length-.022):
        m.box("iron", (x,.71,0), (.028,1.27,.032), .002)
    for y in (.09, 1.335):
        m.box("iron", (length*.5,y,0), (length,.03,.032), .002)
    columns = round(length/.125)
    for i in range(1, columns):
        m.box("zinc" if repaired and i>=columns//2 else "iron", (length*i/columns,.71,.003), (.008,1.23,.008), 0)
    for i in range(1,11):
        y = .09+i*.124
        if repaired:
            for x,surface in ((.25,"iron"),(.75,"zinc")):
                m.box(surface,(length*x,y,-.004),(length*.5-.008,.008,.008),.001)
        else:
            m.box("iron",(length*.5,y,-.004),(length-.04,.008,.008),.001)
    if repaired:
        for u in (.50,.962):
            m.box("zinc",(length*u,.71,.014),(.024,1.25,.017),.003)
            for y in (.17,.50,.89,1.25):
                m.bar("iron",(length*u-.025,y-.014,.020),(length*u+.023,y+.019,.020),.009,.011,.001)
                m.pin("zinc",(length*u,y,.020),(length*u,y,.031),.009)
    if gate:
        for y in (.30,1.11):
            m.box("iron",(.082,y,.021),(.170,.059,.014),.005)
            for x in (.053,.139):
                m.pin("zinc",(x,y,.025),(x,y,.036),.011)
            m.pin("iron",(0,y-.074,0),(0,y+.080,0),.015)
            for offset in (-.039,.041):
                m.pin("rust",(0,y+offset-.03,0),(0,y+offset+.03,0),.026,12)
        m.bar("rust", (.05,.14,.014),(length-.05,1.29,.014),.014,.014,0)
        for sign in (-1,1):
            m.box("iron",(length-.082,.80,sign*.026),(.158,.088,.014),.005)
            for x in (length-.133,length-.024):
                m.bar("iron",(x,.80,sign*.030),(x,.80,sign*.054),.022,.027)
            m.pin("latch",(length-.145,.80,sign*.054),(length+.019,.80,sign*.054),.012)
        # The keeper pushes this rail near the hinge; the hero takes the far latch.
        m.bar("iron",(.025,.958,0),(.32,.958,0),.023,.028)
        m.pin("latch",(.145,.958,0),(.232,.958,0),.019)
    return m


def post():
    m = Assembly()
    m.box("iron",(0,.73,0),(.07,1.5,.07),.004)
    m.box("zinc",(0,1.487,0),(.083,.026,.083),.003)
    m.box("rust",(0,.08,0),(.075,.16,.075),.003)
    return m


def bench_details(m):
    # Under the lamp a short shelf carries two mismatched cups. The discoloured
    # one is set back, clear of the vice travel and the keeper's turning elbow.
    y = .8525
    m.box("tar",(-.30,y+.013,-.175),(1.05,.026,.206),.003)
    for x,r,h,color in ((-.464,.047,.092,"enamel"),(-.305,.041,.082,"moss")):
        z = -.162 if x<-.4 else -.216
        m.turned(color,(x,y+.026,z),[(r*.83,0),(r,.007),(r,h),(r-.004,h),(r-.004,.009)],12)
        m.collar("iron",(x,y+.026+h-.004,z),[(r-.003,0),(r+.001,0),(r+.001,.005),(r-.003,.005)],12)
        pts = [(x+r*.94,y+.026+h*t,z) for t in (.24,.82)]
        a,b = [(px+.029,py,z) for px,py,z in pts]
        for start,end in ((pts[0],a),(a,b),(b,pts[1])):
            m.bar(color,start,end,.009,.012,.001)
    m.turned("sage",(-.715,y+.026,-.169),[(.055,0),(.062,.013),(.062,.211),(.04,.24)],12)
    m.turned("zinc",(-.715,y+.266,-.169),[(.044,0),(.048,.009),(.048,.062),(.043,.065)],12)
    m.collar("iron",(-.715,y+.047,-.169),[(.060,0),(.064,0),(.064,.021),(.060,.021)],12)
    # A tin for special feed, three differently filled grain jars and a wire coil.
    for i,color in enumerate(("grain","straw","perch")):
        x = -.12+i*.122
        m.turned(color,(x,y+.026,-.174),[(.049,0),(.051,.008),(.051,.082+.02*i),(.039,.094+.02*i)],10)
        m.disk(("zinc","rust","iron")[i],(x,y+.128+.02*i,-.174),.045,.018,10)
    m.box("zinc",(-.25,y+.026,.23),(.213,.052,.132),.005)
    m.box("rust",(-.25,y+.058,.23),(.221,.012,.137),.002)
    for i in range(3):
        m.collar("iron" if i!=1 else "rust",(.194,y+.011*i,.183),
                 [(.066,0),(.078,0),(.078,.010),(.066,.010)],12)
    # Hammer and pliers hung on pins through the mesh frame.
    for x in (-.342,.075):
        m.pin("zinc",(x,1.345,-.482),(x,1.345,-.381),.006,6)
    m.box("iron",(-.342,1.374,-.402),(.169,.047,.042),.005)
    m.bar("bare",(-.37,1.374,-.40),(-.384,1.07,-.328),.026,.026,.003)
    for s in (-1,1):
        m.bar("iron",(.075+.016*s,1.372,-.401),(.075,1.287,-.384),.014,.015,.001)
        m.bar("rust",(.075,1.287,-.384),(.075-.036*s,1.132,-.343),.015,.016,.001)
    # One open stool, its cleaner mate folded behind it on the bottom shelf.
    for s in (-1,1):
        for dx in (-1,1):
            x = .038+.104*s+.011*dx
            m.bar("tar",(x,.247,.115+dx*.111),(x,.565,.115-dx*.112),.021,.023,.002)
        m.bar("fade",(.44+.103*s,.247,-.225),(.44+.103*s,.675,-.29),.024,.022,.002)
        m.bar("bare",(.44+.13*s,.247,-.261),(.44+.13*s,.638,-.227),.022,.022,.002)
    for i in range(4):
        m.box("tar" if i==1 else "bare",(.038,.573,.002+.075*i),(.286,.024,.068),.003)
        m.box("sage",(.44,.408+.064*i,-.214-.007*i),(.275,.056,.021),.003)
    m.bar("bare",(.31,.26,-.241),(.57,.26,-.241),.026,.024,.003)


def resting_rails():
    m = Assembly()
    for x,color in ((-.26,"bare"),(.26,"tar")):
        for offset in (-.15,.15):
            m.bar("iron",(x+offset,-.14,0),(x+offset,0,.127),.023,.025,.002)
            m.bar("iron",(x+offset,0,-.02),(x+offset,0,.15),.023,.025,.002)
        m.box(color,(x,.024,.125),(.465,.033,.081),.005)
    return m


def kernels():
    m = Assembly()
    for i in range(15):
        r = .0044*math.sqrt(i)
        x,z = math.cos(2.4*i)*r,math.sin(2.4*i)*r
        m.box("grain" if i%3 else "straw",(x,.001+.002*(i<4),z),(.003,.0025,.005),0)
    return m


def workbench():
    m = Assembly()
    for i in range(5):
        m.box(("bare","tar","bare","fade","bare")[i],(0,.82,-.36+i*.18),(1.92,.065,.175),.007)
    for x in (-.78,.78):
        for z in (-.31,.31):
            m.bar("tar",(x*.98,.018,z*.98),(x,.79,z),.085)
        m.bar("bare",(x,.24,-.31),(x,.24,.31),.055)
    for z in (-.31,.31):
        m.bar("iron",(-.78,.71,z),(.78,.71,z),.045,.055)
        m.bar("bare",(-.75,.25,z),(.75,.25,z),.04,.06)
    for i in range(4):
        m.box("bare",(0,.23,-.30+i*.20),(1.53,.034,.14),.004)
    # A visibly repaired panel leans behind the table, with a replacement stile.
    for x in (-.55,.49):
        m.bar("moss" if x<0 else "bare",(x,.85,-.35),(x,1.39,-.49),.035,.045)
    for y,z in ((.89,-.36),(1.36,-.483)):
        m.box("fade",(-.03,y,z),(1.08,.035,.042),.003)
    for i in range(1,10):
        m.bar("iron",(-.55+i*.104,.91,-.366),(-.55+i*.104,1.345,-.478),.006,.006,0)
    # Cast-iron vice has opposing jaws, a moving screw and a loose cross handle.
    m.turned("iron",(.615,.8525,.206),[(.114,0),(.129,.010),(.124,.028),(.090,.041)],20)
    for x in (.51,.72):
        m.disk("zinc",(x,.884,.206),.012,.013,6)
    m.box("iron",(.615,.92,.191),(.167,.094,.163),.016)
    m.box("zinc",(.615,.947,.289),(.083,.047,.159),.005)
    for z,side in ((.146,1),(.337,-1)):
        m.box("iron",(.615,.991,z),(.197,.104,.063),.014)
        m.box("iron",(.615,1.031,z),(.254,.058,.060),.007)
        m.box("jaw",(.615,1.045,z+side*.029),(.249,.038,.015),.002)
    m.pin("iron",(.615,.946,.354),(.615,.946,.455),.024,12)
    for i in range(5):
        z=.37+i*.014
        m.pin("zinc",(.615,.946,z),(.615,.946,z+.004),.0255,12)
    handle = Assembly()
    handle.pin("iron",(.615,.946,.433),(.615,.946,.482),.030,12)
    handle.pin("iron",(.477,.946,.46),(.753,.946,.46),.010,12)
    for x in (.477,.697):
        handle.pin("latch",(x,.946,.46),(x+.056,.946,.46),.0115,12)
    for x in (.470,.747):
        handle.pin("zinc",(x,.946,.46),(x+.014,.946,.46),.015,10)
    # Galvanized mesh roll and two short frame offcuts rest on the low shelf.
    for z in (-.12,.12):
        for i in range(12):
            a=math.tau*i/12
            b=math.tau*(i+1)/12
            m.bar("zinc",(-.37+math.cos(a)*.13,.385+math.sin(a)*.13,z),
                  (-.37+math.cos(b)*.13,.385+math.sin(b)*.13,z),.008,.008,0)
    for i in range(12):
        a=math.tau*i/12
        m.bar("iron",(-.37+math.cos(a)*.13,.385+math.sin(a)*.13,-.15),
              (-.37+math.cos(a)*.13,.385+math.sin(a)*.13,.15),.006,.006,0)
    m.box("bare",(.33,.285,-.12),(.50,.044,.055),.003)
    m.box("fade",(.33,.332,-.16),(.43,.045,.043),.003)
    bench_details(m)
    return m, at_pivot(handle, PIVOTS["ViceHandle"])


def grain_store():
    m = Assembly()
    for x in (-.49,0,.49):
        m.box("tar",(x,.045,0),(.10,.09,.76),.004)
    for z in (-.30,-.15,0,.15,.30):
        m.box("bare",(0,.115,z),(1.12,.045,.13),.005)
    # Preserve the outside silhouette while returning down the inner wall.
    # The lifted lid reveals a real rim, depth and ordinary stored grain.
    m.turned("zinc",(-.29,.14,.03),[(.16,0),(.185,.025),(.19,.59),(.18,.62),
        (.17,.62),(.18,.59),(.175,.03),(.15,.025)],24)
    m.turned("grain",(-.29,.55,.03),[(.165,0),(.17,.012)],24)
    for y in (.22,.42,.66):
        ring, faces = kit.lathe([(.19,0),(.198,.009),(.198,.022),(.19,.029),
            (.186,.029),(.186,0),(.19,0)], 24)
        # A closed annular profile owns its underside. Lathe's generic end
        # disks would otherwise seal the whole opening at every reinforcing band.
        m.add("iron",kit.translated(([(x,h,z) for x,z,h in ring],faces[:-2]),(-.29,y,.03)))
    lid = Assembly()
    lid.turned("zinc",(-.29,.76,.03),[(.184,0),(.198,.003),(.201,.009),(.198,.018),
        (.183,.022),(.152,.031),(.136,.027),(.073,.031),(.018,.033)],32)
    for x in (-.369,-.211):
        lid.box("iron",(x,.797,.03),(.035,.010,.051),.003)
        lid.bar("iron",(x,.800,.03),(x,.825,.03),.014,.021,.003)
        lid.disk("zinc",(x,.802,.047),.005,.004,8)
    lid.pin("latch",(-.369,.825,.03),(-.211,.825,.03),.011,12)
    m.box("straw",(.29,.365,-.07),(.35,.45,.36),.072)
    m.box("bare",(.29,.60,-.07),(.25,.038,.115),.015)
    # A closed sack and a spare scoop are protected beneath the loft.
    m.box("straw",(.24,.28,.27),(.37,.27,.21),.065)
    m.box("zinc",(.26,.43,.27),(.13,.016,.12),.003)
    m.bar("bare",(.26,.45,.24),(.26,.45,.43),.025,.03)
    return m, at_pivot(lid, PIVOTS["GrainLid"])


def at_pivot(assembly, pivot):
    result = Assembly()
    offset = tuple(-value for value in pivot)
    for surface, solid in assembly.solids:
        result.add(surface, kit.translated(solid, offset))
    return result


def bath():
    m = Assembly()
    profile=[(.39,0),(.43,.012),(.476,.089),(.48,.101),(.469,.105),(.457,.098),(.413,.027),(.10,.027)]
    v,f=kit.lathe(profile,40)
    m.add("enamel",([(x,z,y*.92) for x,y,z in v],f))
    # Fine dark rolled lip and the still water surface remain opaque shared swatches.
    v,f=kit.lathe([(.472,.093),(.48,.099),(.475,.106),(.465,.101)],40)
    m.add("iron",([(x,z,y*.92) for x,y,z in v],f))
    water=Assembly()
    v,f=kit.lathe([(.447,.082),(.447,.086)],40)
    water.add("water",([(x,z,y*.92) for x,y,z in v],f))
    # The feet anchor is backed by a broad stepping stone with a flat contact top.
    m.box("stone",(0,.0525,-.49),(.32,.105,.28),.025)
    m.box("stone",(-.54,.041,.16),(.24,.082,.29),.035)
    for x,y,z in ((.54,.013,-.1),(.38,.009,.48),(-.38,.011,-.48)):
        m.disk("stone",(x,y,z),.025,.018,7)
    return m, water


def gravel_patch():
    m=Assembly()
    # Full-width flush ends join into one track; the long sides have shallow wear variation.
    # Runtime drapes the shallow closed mesh to existing earth while retaining its relief.
    rim=[(-.5,-.4),(-.28,-.37),(0,-.395),(.22,-.38),(.5,-.4),(.5,.4),(.27,.365),(.02,.39),(-.24,.375),(-.5,.4)]
    vertices=[(x,-.005,z) for x,z in rim]+[(x,.003,z) for x,z in rim]
    n=len(rim)
    faces=[tuple(reversed(range(n))),tuple(range(n,2*n))]
    faces += [(i,(i+1)%n,(i+1)%n+n,i+n) for i in range(n)]
    m.add("earth",(vertices,faces))
    for i in range(22):
        x=.40*math.sin(i*2.399); z=.29*math.cos(i*1.731)
        m.disk("stone" if i%3==0 else "earth",(x,.009,z),.009+.004*(i%3),.012,5)
    return m


def hand_lamp():
    # Same measured silhouette as CityHandLampWorldBuilder, authored as an imported mesh.
    body, glass = Assembly(), Assembly()
    body.box("iron",(0,.02,0),(.13,.04,.13),.001)
    body.box("iron",(0,.215,0),(.14,.04,.14),.001)
    for sign in (-1,1):
        body.box("iron",(sign*.055,.262,0),(.012,.07,.012),.001)
    body.box("iron",(0,.292,0),(.122,.012,.012),.001)
    glass.box("lens",(0,.13,0),(.095,.145,.095),.001)
    return body, glass


def build():
    basin, water = bath()
    lamp, glass = hand_lamp()
    bench, handle = workbench()
    grain, lid = grain_store()
    pieces={"RestingRails":resting_rails(),"Handful":kernels(),"FencePanel":fence(1),"FencePanelRepair":fence(1,repaired=True),"FencePost":post(),
            "Gate":fence(1.45,gate=True),"Workbench":bench,"ViceHandle":handle,
            "GrainStore":grain,"GrainLid":lid,
            "Bath":basin,"BathWater":water,"GravelPatch":gravel_patch(),
            "HandLamp":lamp,"HandLampGlass":glass}
    record={"design":"ridge_pigeon_courtyard_v1","units":"Unity metres; props face +Z; fences extend +X",
            "pieces":{key:loft.metrics(value) for key,value in pieces.items()},"anchors":ANCHORS,
            "pivots": PIVOTS, "parents": PARENTS,
            "shared_material":"City/PigeonLoft/PigeonLoftSurface"}
    lamp_bounds=record["pieces"]["HandLamp"]
    assert lamp_bounds["min"]==[-.07,0,-.07] and lamp_bounds["max"]==[.07,.298,.07]
    assert record["pieces"]["Gate"]["max"][0]<1.49
    assert record["pieces"]["GrainStore"]["max"][1]<1
    assert record["pieces"]["Bath"]["max"][1]<.15
    # Probe the metal itself at the keeper's animated grip, in each moving
    # piece's pivot frame. A correctly named anchor alone proves no contact.
    for name, anchor in (("ViceHandle","ViceGrip"),("GrainLid","GrainLidHandle")):
        tree = BVHTree.FromPolygons(*kit.merge_all(solid for _,solid in pieces[name].solids))
        centre = Vector(ANCHORS[name][anchor])
        hit = tree.ray_cast(centre + Vector((0,.035,0)),Vector((0,-1,0)),.035)[0]
        assert hit is not None and .008 < hit.y-centre.y < .015, (name, "grip", hit)
    assert record["pieces"]["GrainStore"]["triangles"] < 1900
    for child, pivot in PIVOTS.items():
        for surface, solid in pieces[child].solids:
            restored = kit.translated(solid, pivot)
            assert parts.signed_volume(restored) > 0, (child, surface)
    grain_tree = BVHTree.FromPolygons(*kit.merge_all(solid for _, solid in grain.solids))
    for dx, dz in ((0, 0), (.08, 0), (0, .08), (-.08, -.08)):
        hit = grain_tree.ray_cast(Vector((-.29 + dx, .90, .03 + dz)), Vector((0, -1, 0)), .6)[0]
        assert hit is not None and abs(hit.y - .562) < .001, ("Open grain bin", hit)
    mesh=kit.merge_all(solid for _,solid in pieces["Bath"].solids)
    tree=BVHTree.FromPolygons(*mesh)
    x,y,z=ANCHORS["Bath"]["PerchBath"]
    for dx in (-.07,0,.07):
        for dz in (-.06,0,.06):
            hit=tree.ray_cast(Vector((x+dx,y+.03,z+dz)),Vector((0,-1,0)),.05)[0]
            assert hit is not None and abs(hit.y-y)<.001, ("Bath toe contact",hit)
    water_tree=BVHTree.FromPolygons(*kit.merge_all(solid for _,solid in water.solids))
    x,y,z=ANCHORS["Bath"]["BathDrink"]
    hit=water_tree.ray_cast(Vector((x,y+.03,z)),Vector((0,-1,0)),.05)[0]
    assert hit is not None and abs(hit.y-y)<.001, ("Bath bill contact",hit)
    total = sum(piece["triangles"] for piece in record["pieces"].values())
    assert total < 15000, total
    return pieces,record


def emit(pieces,model_dir,source_dir):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    material=bpy.data.materials.new("PigeonLoftSurface")
    material.use_nodes=True
    tex=material.node_tree.nodes.new("ShaderNodeTexImage")
    tex.image=bpy.data.images.load(str(TEXTURE))
    tex.image.alpha_mode="CHANNEL_PACKED"
    material.node_tree.links.new(tex.outputs["Color"],material.node_tree.nodes.get("Principled BSDF").inputs["Base Color"])
    root=loft.empty(NAME+"_MetricRoot",None,(0,0,0))
    objects={}
    for name,piece in pieces.items():
        obj=loft.mesh_object(name,piece.solids,material)
        parent_name=PARENTS.get(name)
        obj.parent=objects[parent_name] if parent_name else root
        pivot = PIVOTS.get(name, (0, 0, 0))
        obj.location = (pivot[0], pivot[2], pivot[1])
        objects[name]=obj
        for anchor,point in ANCHORS.get(name,{}).items():
            loft.empty(anchor,obj,point)
    bpy.ops.object.select_all(action="SELECT")
    bpy.context.view_layer.objects.active=root
    bpy.ops.export_scene.fbx(filepath=str(model_dir/(NAME+".fbx")),use_selection=True,
        object_types={"MESH","EMPTY"},axis_forward="-Z",axis_up="Y",apply_scale_options="FBX_SCALE_ALL",
        bake_space_transform=False,add_leaf_bones=False,bake_anim=False,mesh_smooth_type="FACE",path_mode="STRIP")
    tex.image.filepath="//"+os.path.relpath(TEXTURE,SOURCE).replace(os.sep,"/")
    bpy.context.preferences.filepaths.save_version=0
    bpy.ops.wm.save_as_mainfile(filepath=str(source_dir/(NAME+".blend")),compress=True,relative_remap=False)


def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--model-dir",type=Path,default=OUT)
    parser.add_argument("--source-dir",type=Path,default=SOURCE)
    parser.add_argument("--validate-only",action="store_true")
    args=parser.parse_args(sys.argv[sys.argv.index("--")+1:] if "--" in sys.argv else [])
    pieces,record=build()
    assert build()[1]==record,"Non-deterministic courtyard geometry"
    record["atlas_sha256"]=hashlib.sha256(TEXTURE.read_bytes()).hexdigest()
    manifest=json.dumps(record,indent=2)+"\n"
    if args.validate_only:
        assert (args.model_dir/(NAME+".json")).read_text()==manifest
    else:
        args.model_dir.mkdir(parents=True,exist_ok=True)
        args.source_dir.mkdir(parents=True,exist_ok=True)
        emit(pieces,args.model_dir,args.source_dir)
        (args.model_dir/(NAME+".json")).write_text(manifest)
    print("PIGEON COURTYARD", {key:piece["triangles"] for key,piece in record["pieces"].items()})


if __name__=="__main__":
    main()
