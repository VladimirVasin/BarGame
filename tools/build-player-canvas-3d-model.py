"""Two authored pairs on the production foot lasts. Only the torn canvas kit is rigged."""
import math
import sys
from pathlib import Path

import bpy
from mathutils import Vector

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parent))
import atlas_kit
import character_joint_surfaces as joints
import player_boots as boots
from counter_worker import base, worker

ROOT = Path(__file__).resolve().parents[1]
OUT = ROOT/"Assets/Resources/Player"
COLORS = ((65,81,83),(92,100,94),(147,133,103),(63,57,48),
          (54,58,55),(140,134,116),(174,124,100),(210,166,139),
          (127,111,81),(87,61,38),(105,86,59),(44,41,35))


def palette():
    canvas = atlas_kit.PixelCanvas(256,192)
    for n,color in enumerate(COLORS):
        for x in range(64):
            for y in range(64):
                v = 4*math.sin(x*7+y*31)+3*math.cos(x*4-y*13)
                if n < 2:
                    v += 4*((x+y)%2)+7*math.cos(x*.25+y*.06)+6*math.sin(y*.35)
                if n in (2,5):
                    v -= 15*(math.sin(y*.27+x*.053)>.86)
                # Broken scuff lines follow the weave. Oxide stains soak into
                # the canvas and pool along the old foxing and once-white laces.
                dye = [c+v for c in color]
                if n in (0,1,2,5,8,10):
                    tide = math.sin(.13*x+.08*y)+.65*math.cos(.33*y-.18*x)+.26*math.sin(.86*y+.7*x)
                    dirt = max(0,min(.94,.53*tide+.28+.012*v))
                    dye = [a*(1-dirt)+b*dirt for a,b in zip(dye,(52,38,24))]
                    nick = abs(math.sin(.27*x+.05*y+.23*math.cos(.4*y)))
                    if nick<.103 and math.cos(.13*y+.4*x)>.25:
                        dye = [value+33 for value in dye]
                canvas.put(n%4*64+x,n//4*64+y,tuple(int(c) for c in dye)+(255,))
    import textile_wear
    for x in (0, 64):
        textile_wear.tile(canvas, x, 0, 64, 64, .081, graph=151)
    canvas.write_png(OUT/"FadedCanvas.png")


def add_uv(obj, colours):
    layer = obj.data.uv_layers.new(name="UVMap")
    for face,n in zip(obj.data.polygons,colours,strict=True):
        for loop in face.loop_indices:
            p = obj.data.vertices[obj.data.loops[loop].vertex_index].co
            # Break the correlation of adjacent texture samples at the toe.
            phase = .85 if obj.name.endswith(".L") else -.3
            layer.data[loop].uv = ((n%4+.5+.41*math.sin(26*p.y+28*p.x+phase))/4,
                                   1-(n//4+.5+.41*math.sin(42*p.z-14*p.x+phase))/3)


def canvas(side,rig,scale):
    ankle=rig.data.bones["foot."+side].head_local.copy()
    toe=rig.data.bones["foot."+side].tail_local.copy()
    pivot=Vector((ankle.x,toe.y+.070*scale,.030*scale))
    outline=boots._outline(ankle,toe,scale)
    centre=Vector((ankle.x,ankle.y-.0585*scale,0))
    def local(x,y,z):
        return Vector((ankle.x+x*scale,toe.y+y*scale,z*scale))
    sole=bpy.data.objects["CLO_BootSole."+side]
    rims=[]
    for level,inset in ((0,1),(.004,.997),(.013,1),(.016,.999),(.024,.985)):
        row=[]
        for q in outline:
            p=centre+(q-centre)*inset
            p.z=level*scale+boots._sole_under(q,ankle,scale)
            row.append(p)
        rims.append(row)
    geometry=boots._closed_rings(rims)
    boots._replace(sole,geometry)
    add_uv(sole,[([3,2,4,2][i//16] if i<64 else 3) for i in range(len(geometry[1]))])
    for v in sole.data.vertices:
        joints._assign(sole,v.index,{"foot."+side:1.})
    boots._toe_keys(sole,side,pivot,scale)
    upper=bpy.data.objects["CLO_Boot."+side]
    rows = []
    for h,inset in ((.022,.964),(.042,.95),(.058,.905)):
        ring=[]
        for q in outline:
            p=centre+(q-centre)*inset
            p.z=(h+.017*boots._smooth((q.y-toe.y)/(.20*scale)))*scale+boots._heel_height(q,ankle,scale)
            ring.append(p)
        for j,p in enumerate(ring):
            if j in (3,4,11,12,13):
                p.x += .0028*math.sin(j*2.31+h*181+(1 if side=="L" else 0))*scale
                p.z -= .003*math.sin(j+1.5)*scale
        rows.append(ring)
    arc=[]
    for i,p in enumerate(rows[-1]):
        p=p.copy()
        p.x=ankle.x+(p.x-ankle.x)*.87
        p.y+=(.021 if i in (0,1,15) else .006)*scale
        p.z+=(.012 if i in (0,1,2,14,15) else .016)*scale
        arc.append(p)
    rows.append(arc)
    for z,rx,ry,shift in ((.101,.052,.057,.006),(.119,.049,.049,.011),(.129,.05,.05,.012)):
        rows.append([Vector((ankle.x+rx*scale*math.sin(j*math.tau/16),
                              ankle.y+scale*(shift-ry*math.cos(j*math.tau/16)),
                              (z+.010*math.cos(j*math.tau/16))*scale)) for j in range(16)])
    vertices,faces = boots._closed_rings(rows)
    colours = [2 if i%16 in (14,15,0,1) and i<48 else 1 if i//16==5 else 0
               for i in range(len(faces))]
    def insert(geom, tone):
        pts, polys = geom
        faces.extend(tuple(i+len(vertices) for i in f) for f in polys)
        colours.extend([tone]*len(polys))
        vertices.extend(pts)

    def thread(pts,r,tone):
        insert(worker.tube(pts,[r*scale]*len(pts),6),tone)

    if side=="R":
        # Cut through the right toe cap. The tucked return has a darker backing.
        for i in (33,32,17,16):
            faces.pop(i)
            colours.pop(i)
        rim=[rows[i][j] for i,j in ((1,0),(1,1),(1,2),(2,2),(3,2),(3,1),(3,0),(2,0))]
        inset = [p+Vector((0,.011,-.006))*scale for p in rim]
        insert((rim+inset,[(j,(j+1)%8,(j+1)%8+8,j+8) for j in range(8)]
                + [tuple(range(8,16))]),11)
        thread(rim+[rim[0]],.0019,5)
        insert(base.make_ellipsoid(local(.018,.014,.053),Vector((.0165,.029,.015))*scale,14,8),6)
        insert(base.make_ellipsoid(local(.018,-.001,.065),Vector((.010,.011,.0035))*scale,10,5),7)
        for i in range(7):
            p=rim[i].lerp(rim[i+1],.62)
            thread([p,p+Vector((.004*math.sin(i),-.005,-.003))*scale],.00072,8)

    # The dirt is densest above the rubber. Each fleck stays in the boot
    # deformation field, including when the toe leaves the ground.
    offset = .08 if side=="L" else .47
    for i in range(123):
        j=(7*i+3)%16
        r=(i*.683+offset)%1
        h=.08+((i*.381+offset)%1)**2*.88
        a=rows[0][j].lerp(rows[1][j],h)
        b=rows[0][(j+1)%16].lerp(rows[1][(j+1)%16],h)
        p=a.lerp(b,r)
        normal=(b-a).cross(Vector((0,0,1))).normalized()
        p += normal*.00032*scale
        d=(b-a).normalized()*(.002+.006*((i*.071)%1))*scale
        rise=Vector((0,0,.0013+.0035*((i*.731)%1)))*scale
        insert(([p-d,p+d,p+rise,p-d*.7+rise*.56],[(0,1,2,3)]),9 if i%4 else 10)
    # Layered dried silt above the sole. Pin the edge to the cloth and
    # vary its height around the shoe rather than drawing a uniform stripe.
    for j in range(16):
        nxt = (j+1)%16
        a,b=rows[0][j],rows[0][nxt]
        normal=(b-a).cross(Vector((0,0,1))).normalized()
        for k in range(6):
            t=k/6
            s=(k+1)/6
            def edge(u, high, j=j, nxt=nxt, a=a, b=b, normal=normal):
                height=.14 if not high else .30+.52*abs(math.sin(37*(j+u)+offset*6))**4
                point=a.lerp(b,u).lerp(rows[1][j].lerp(rows[1][nxt],u),height)
                return point+normal*.00055*scale
            if (k+j+(side=="R"))%5:
                insert(([edge(t,False),edge(s,False),edge(s,True),edge(t,True)],
                        [(0,1,2,3)]),10 if k%3 else 9)
    # Short rubbed-through scars above the mud line on the two outside quarters.
    for j in ((2,3,13) if side=="L" else (13,14)):
        a=rows[1][j]
        b=rows[2][j]
        for sign in (-1,1):
            p=a.lerp(b,.36+.09*sign)
            q=p.lerp(rows[2][j+sign],.42)
            thread([p,q],.0017,11)
            thread([p,p.lerp(q,.79)+Vector((0,0,.002))*scale],.00095,5)
    if side=="R":
        for i in range(12):
            p=rim[4+i%3].lerp(rim[5+i%3],(i*.73)%1)
            thread([p,p+Vector((.004*math.sin(i),-.006,.003)),
                    p+Vector((.005*math.cos(i),-.009,-.003))],.0009,2)
    else:
        # The other toe has split where the old glue failed.
        line=[rows[1][j].lerp(rows[2][j],t) for j,t in ((14,.14),(15,.31),(0,.17),(1,.33))]
        thread(line,.0017,11)
        thread([p+Vector((0,-.001,.003)) for p in line],.0015,5)

    # Crossed laces with tarnished eyelets, a stitched side patch and collar piping.
    for sign in (-1,1):
        def eye(t,s=sign):
            return rows[3][2*s].lerp(rows[4][s],t)+Vector((0,0,.003*scale))
        thread([eye(.09),eye(.96)],.004,1)
        for j in range(5):
            t=.16+j*.173
            p=eye(t)
            insert(base.make_ellipsoid(p,Vector((.005,.005,.003))*scale,7,4),4)
            if j<4 and not (side=='L' and j==2 and sign<0):
                q=eye(t+.173,-sign)
                thread([p,p.lerp(q,.5)+Vector((0,0,(.008+.002*sign)*scale)),q],.0024,8)
        a,b=rows[2][4*sign],rows[2][5*sign]
        for j in range(6):
            p=a.lerp(b,j/6)
            thread([p,p.lerp(b,.074)],.0013,5)
    if side=="L":
        p=rows[3][-2].lerp(rows[4][-1],.5)
        thread([p,p+Vector((-.017,-.012,.009)),p+Vector((-.031,-.014,-.011)),
                p+Vector((-.036,-.019,-.037))],.0021,8)
    thread(rows[-1]+[rows[-1][0]],.0028,4)
    boots._replace(upper,(vertices,faces))
    add_uv(upper,colours)
    for v in upper.data.vertices:
        w=boots._smooth(((v.co+upper.location).z/scale-.055)/.080)
        joints._assign(upper,v.index,{"shin."+side:w,"foot."+side:1-w})
    boots._ankle_keys(upper,side,ankle,scale)
    boots._toe_keys(upper,side,pivot,scale)
    for obj in (upper,sole):
        assert not obj.data.validate(),obj.name
        assert min((v.co+obj.location).z for v in obj.data.vertices)>=-.00001
        assert all(len(k.data)==len(obj.data.vertices) for k in obj.data.shape_keys.key_blocks)


def build():
    bpy.ops.wm.open_mainfile(filepath=str(ROOT/"ArtSource/PlayerV2/Blender/PlayerCharacter3DV2.blend"))
    rig=next(o for o in bpy.data.objects if o.type=="ARMATURE")
    rig.animation_data_clear()
    for bone in rig.pose.bones:
        bone.matrix_basis.identity()
    shoes=[bpy.data.objects[prefix+side] for side in ("L","R")
           for prefix in ("CLO_Boot.","CLO_BootSole.")]
    bpy.context.view_layer.update()
    scale=shoes[0]["bp_footwear_scale"]
    # A static display of the actual burgundy meshes, including original UVs.
    bpy.ops.object.select_all(action="DESELECT")
    for obj in shoes:
        duplicate=bpy.data.objects.new("Pair"+obj.name,obj.data.copy())
        bpy.context.scene.collection.objects.link(duplicate)
        duplicate.matrix_world=obj.matrix_world
        duplicate.shape_key_clear()
        duplicate.select_set(True)
    def export(path):
        bpy.ops.export_scene.fbx(filepath=str(path),use_selection=True,
            object_types={"ARMATURE","MESH"},add_leaf_bones=False,bake_anim=False,
            use_mesh_modifiers=False,axis_forward="-Z",axis_up="Y")
    export(OUT/"CobblerPair.fbx")
    palette()
    for side in ("L","R"):
        canvas(side,rig,scale)
    bpy.ops.object.select_all(action="DESELECT")
    rig.select_set(True)
    for obj in shoes:
        obj.select_set(True)
    bpy.context.view_layer.objects.active=rig
    export(OUT/"TornSneakers.fbx")
    if "--review" not in sys.argv:
        return
    scene=bpy.context.scene
    for obj in scene.objects:
        obj.hide_render=obj.type=="MESH" and obj not in shoes
    mat=bpy.data.materials.new("Canvas review")
    mat.use_nodes=True
    tex=mat.node_tree.nodes.new("ShaderNodeTexImage")
    tex.image=bpy.data.images.load(str(OUT/"FadedCanvas.png"))
    mat.node_tree.links.new(tex.outputs[0],mat.node_tree.nodes.get("Principled BSDF").inputs[0])
    for obj in shoes:
        obj.data.materials.clear()
        obj.data.materials.append(mat)
    scene.render.engine="CYCLES"
    scene.cycles.samples=5
    scene.render.resolution_x=700
    scene.render.resolution_y=480
    scene.render.resolution_percentage=100
    camera=bpy.data.objects.new("Sneaker review",bpy.data.cameras.new("Review"))
    scene.collection.objects.link(camera)
    scene.camera=camera
    camera.data.type="ORTHO"
    camera.data.ortho_scale=.56
    camera.location=(-.45,-1,.57)
    camera.rotation_euler=(Vector((0,-.07,.057))-camera.location).to_track_quat("-Z","Y").to_euler()
    light=bpy.data.objects.new("Light",bpy.data.lights.new("Softbox","POINT"))
    scene.collection.objects.link(light)
    light.location=(-.4,-.6,.93)
    light.data.energy=45
    scene.render.filepath=str(ROOT/"Captures/CobblerMasterSneakers.png")
    bpy.ops.render.render(write_still=True)


if __name__=="__main__":
    build()
