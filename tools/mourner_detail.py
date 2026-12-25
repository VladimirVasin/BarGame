"""The grave visitor. Metres in the V2 bind frame, +X anatomical left."""
import math
from math import cos, pi, sin

import bpy
import default_woman_face
import npc_detail_geometry as geo
from mathutils import Matrix
from mathutils import Vector as V
from player_anatomy import bell


def ramp(x):
    x = min(1., max(0., x))
    return x*x*(3-2*x)


def blend(obj, weights):
    obj["bp_joint_surface"] = True
    obj.vertex_groups.clear()
    for v in obj.data.vertices:
        for bone, w in weights(v.co+obj.location).items():
            if w > 0:
                group = obj.vertex_groups.get(bone) or obj.vertex_groups.new(name=bone)
                group.add([v.index], w, "REPLACE")


def build(builder, api):
    def put(name, geom, color, bone="head", role="clothing", smooth=True):
        ob = builder.add_part(name, geom, bone, role, color, bind_space=True)
        for poly in ob.data.polygons:
            poly.use_smooth = smooth and len(poly.vertices) <= 4
        return ob

    class Portrait:
        @staticmethod
        def add(name, geom, bone, color, role):
            skin = name == "GEO_FaceSurface"
            return put(name, geom, "mourner_sculpt" if skin else "mourner_skin", bone,
                       "facial_sculpt" if skin else "body")

    default_woman_face.build(Portrait())
    skin, skull = (r.obj for r in builder.result.parts[-2:])
    # Fit both surfaces at the temple seam. Bake her identity into every
    # expression so the wardrobe randomizer cannot change the portrait.
    for ob in (skin, skull):
        keys = ob.data.shape_keys
        mix = {"EyeHooded": .62, "EyeDrooping": .38, "Bridge": .48,
               "Cheeks": .52, "Lips": .31, "Volume": -.24, "Cant": -.14}
        for v in ob.data.vertices:
            x,y,z = v.co+ob.location
            a = abs(x)
            offset = V((-.042*x, 0., .055*(z-1.692)))
            if keys:
                for name, amount in mix.items():
                    offset += amount*(keys.key_blocks["Identity."+name].data[v.index].co-v.co)
                if y < -.056:
                    offset.y -= .003*bell(a,0,.009)*bell(z,1.582,.008)
                    offset.y -= .003*bell(a,.037,.017)*bell(z,1.601,.006)
                    offset.z -= .007*bell(a,.024,.012)*bell(z,1.539,.012)
                    offset.z += .004*bell(a,.018,.014)*bell(z,1.629,.009)
                for key in keys.key_blocks:
                    key.data[v.index].co += offset
            v.co += offset
        if keys:
            for key in list(keys.key_blocks)[::-1]:
                if key.name.startswith("Identity."):
                    ob.shape_key_remove(key)
            for uv in ob.data.uv_layers.active.data:
                uv.uv.y = .9375
            tremor = ob.shape_key_add(name="Grief.Lip", from_mix=False)
            for p in tremor.data:
                x,y,z = p.co+ob.location
                if y < -.08:
                    p.co.z -= .0019*bell(x,0,.017)*bell(z,1.525,.004)
        ob.data.update()
    put("GEO_Neck",geo.shell(((1.36,.064,.056,0),(1.421,.055,.053,-.008),
        (1.46,.044,.047,-.012),(1.491,.041,.048,-.012),(1.521,.057,.058,-.017))),"mourner_skin","neck","body")
    put("CLO_Hair", api.make_ellipsoid((0,.071,1.598),(.069,.055,.066),14,7),"mourner_hair")
    for side, s in (("L",1),("R",-1)):
        for i,colour in enumerate(("mourner_hair","mourner_silver")):
            lock = geo.segment((s*(.071+i*.003),-.079,1.647),(s*.089,-.046,1.542+i*.021),
                               ((0,.006,.6),(.4,.010,.7),(.72,.007,.7),(1,.001,.5)),7)
            for p in lock[0]:
                p.x += s*.011*bell(p.z,1.597,.037)
                if i:
                    p.x = s*.080 + .14*(p.x-s*.081)
                    p.y -= .009
            put(f"ACC_Temple{i}."+side,lock,colour)
    veil(put)
    clothing(put,api)


def grid(rows):
    n = len(rows[0])
    return ([p for row in rows for p in row],
            [(i,i+1,i+1+n,i+n) for i in range((len(rows)-1)*n) if (i+1)%n])


def veil(put):
    # One hood with a shaped opening, returning over the collar onto the back.
    # Front edges roll under at both temples. Close the narrow crown.
    rows = []
    for z,w,d,y,start in (
            (1.253,.207,.170,.027,1.03),(1.327,.230,.159,.016,.83),
            (1.402,.202,.144,.008,.68),(1.448,.135,.139,.003,.59),
            (1.495,.112,.133,.001,.74),(1.568,.102,.138,-.002,.92),
            (1.625,.103,.131,-.006,.85),(1.663,.098,.124,-.009,.53),
            (1.680,.094,.115,-.012,0),(1.709,.079,.095,-.012,0),
            (1.732,.052,.068,-.010,0),(1.746,.028,.038,-.009,0),
            (1.750,.0001,.0001,-.009,0)):
        ring = []
        for i in range(33):
            a = start+(2*pi-2*start)*i/32
            fall = ramp((1.535-z)/.22)
            edge = max(0,1-min(i,32-i)/4.)
            r = 1+(.014+.041*fall)*sin(10*a+z*6)+.016*cos(7*a)
            ring.append((w*r*sin(a), y-d*r*cos(a)-.024*edge*fall-.008*edge*ramp(start/.5),
                         z+fall*(.072*sin(a)**2-.047*cos(a)+.040*sin(a))-.012*edge*start))
        rows.append(ring)
    shawl = put("CLO_Veil",grid(rows),"mourner_veil","head","signature_silhouette")
    def anchors(p):
        h = ramp((p.z-1.412)/.132)
        return {"head":h,"chest":1-h}
    blend(shawl,anchors)
    # Rolled selvedge follows both open sides from shoulder to brow.
    for index,side in ((0,"L"),(-1,"R")):
        edge = geo.loft([[(x+.004*cos(j*pi/3),y+.004*sin(j*pi/3),z) for j in range(6)]
                         for x,y,z in [row[index] for row in rows[:9]]])
        blend(put("CLO_VeilEdge."+side,edge,"mourner_veil_dark"),anchors)
    put("CLO_Throat",geo.shell(((1.385,.099,.086,-.012),(1.427,.084,.079,-.016),
        (1.467,.069,.073,-.017),(1.489,.058,.060,-.022)),18,.026),"mourner_veil_dark","neck")

    # A fine net with its own hem. U/V stay attached as the hand draws the
    # edge up. Each profile is clear of the corresponding nasal section.
    rows = []
    for z,w,d,curve in ((1.472,.091,.150,.069),(1.476,.091,.150,.069),
                        (1.519,.093,.151,.070),(1.565,.094,.153,.074),
                        (1.604,.092,.138,.060),(1.644,.087,.129,.053),
                        (1.685,.069,.119,.039)):
        row = []
        for j in range(25):
            u = (j-12)/12
            row.append((u*w,-d+curve*u*u+.003*sin(13*u+8*z),
                        z+.009*u*u-.005*u))
        rows.append(row)
    net = put("CLO_FaceVeil",grid(rows),"mourner_net")
    uv = net.data.uv_layers.new(name="UVMap")
    for loop in net.data.loops:
        i = loop.vertex_index
        uv.data[loop.index].uv = (i%25/24,(rows[i//25][12][2]-1.472)/.213)
    net.shape_key_add(name="Basis")
    for name in ("Fall","Press","Wipe"):
        shape = net.shape_key_add(name="Veil."+name,from_mix=False)
        for p in shape.data:
            x,y,z = p.co+net.location
            loose = ramp((1.664-z)/.164)
            if name=="Fall":
                p.co.y -= .095*loose
                p.co.z += .024*loose
            elif name=="Press":
                p.co.y += .018*bell(abs(x),.042,.024)*ramp((1.65-z)/.065)
            else:
                gather = bell(x,-.039,.046)*ramp((1.664-z)/.19)
                p.co.z += .129*gather
                p.co.y -= .009*gather
                p.co.x -= .28*(x+.039)*gather


def preview_net():
    m = bpy.data.materials.new("MAT_VeilPreview")
    m.use_nodes = True
    shader = next(n for n in m.node_tree.nodes if n.type=="BSDF_PRINCIPLED")
    shader.inputs["Base Color"].default_value = (.016,.013,.022,1)
    shader.inputs["Alpha"].default_value = .39
    m.diffuse_color = (.016,.013,.022,.39)
    return m


def clothing(put, api):
    wool = "mourner_coat"
    trim = "mourner_coat_dark"
    # Continuous cloth across the waist. Each side of the hem is pulled by
    # the corresponding stride, with the centre shared between both legs.
    def weights(p):
        foot = ramp((.94-p.z)/.34)
        shin = ramp((.615-p.z)/.27)
        left = ramp((p.x+.075)/.15)
        spine = ramp((p.z-.91)/.19)
        chest = ramp((p.z-1.112)/.16)
        return {"pelvis":1-foot-spine,"spine":spine-chest,"chest":chest,
                "thigh.L":foot*left*(1-shin),"thigh.R":foot*(1-left)*(1-shin),
                "shin.L":foot*left*shin,"shin.R":foot*(1-left)*shin}
    profile = ((.227,.258,.222,.003),(.241,.257,.222,.003),(.34,.248,.211,.006),
               (.52,.238,.194,.008),(.712,.212,.165,.006),(.876,.198,.152,.007),
               (.975,.174,.133,.003),(1.052,.160,.125,.002),(1.114,.164,.133,.002),
               (1.195,.183,.148,-.002),(1.255,.191,.158,-.009),(1.302,.197,.148,-.005),
               (1.366,.222,.128,0),(1.408,.207,.104,.002),(1.437,.144,.088,0),
               (1.449,.075,.076,-.006))
    coat = geo.shell(profile,32,.029,9)
    for p in coat[0]:
        p.y += .009*bell(p.x,0,.024)*bell(p.z,1.267,.064)
    blend(put("CLO_MourningCoat",coat,wool,"pelvis","signature_silhouette"),weights)
    def panel(name,cols,rows,color):
        shape = grid([[(x,y,z) for x,y,z in row] for row in rows])
        assert len(shape[0])%cols == 0
        blend(put(name,shape,color,"chest"),weights)
    panel("CLO_Placket",3,[[(x,-d+cy-.006+t,z) for x,t in ((-.016,.001),(-.012,-.002),(.015,0))]
                           for z,w,d,cy in profile[:-2]],trim)
    panel("CLO_Collar",3,[[(-w,y,z),(0,y-.035,z-.094),(w,y,z)] for w,y,z in
                         ((.113,-.141,1.354),(.125,-.119,1.395),(.077,-.072,1.462))],"mourner_coat_light")
    for i,(z,d) in enumerate(((1.255,.182),(1.114,.145),(.975,.143),(.84,.17),(.71,.175))):
        button = api.make_ellipsoid((-.004,-d,z),(.014,.007,.014),10,4)
        blend(put(f"ACC_CoatButton.{i}",button,trim,"chest","surface_detail"),weights)
    for side,sign in (("L",1),("R",-1)):
        def limb(name,bone,profile,color=wool,side=side):
            b = api.BONE_BY_NAME[bone+"."+side]
            put(name+"."+side,geo.segment(b.head,b.tail,profile,12),color,b.name)
        limb("CLO_SleeveUpper","upper_arm",((-.146,.043,.75),(-.05,.067,.83),(.08,.066,.93),
              (.27,.067,.96),(.57,.060,.98),(.82,.059,1),(.9,.062,.93),(1,.055,.98)))
        limb("CLO_SleeveLower","forearm",((0,.055,.98),(.12,.059,.97),(.24,.055,.96),
             (.31,.057,.95),(.65,.051,.97),(.91,.042,.98),(1.04,.038,1)))
        limb("CLO_Cuff","forearm",((.86,.045,1),(.89,.046,1),(1.04,.041,1),(1.06,.036,1)),trim)
        hand(put,api,side,sign)
        limb("CLO_Stocking","shin",((0,.059,.95),(.27,.066,.95),(.67,.044,.96),(1,.04,1)),"mourner_stocking")
        limb("CLO_BootRim","shin",((.53,.058,.99),(.55,.059,1),(.62,.055,1),(.91,.05,1),(1,.046,1)),"shoe")
        for name,rows in (("Boot",((-.215,.035,.05),(-.202,.049,.066),(-.161,.056,.077),
                (-.11,.055,.093),(-.045,.05,.138),(.006,.047,.155),(.055,.043,.107))),
                ("BootSole",((-.217,.036,.02),(-.197,.054,.022),(-.122,.057,.024),
                (-.04,.048,.035),(.055,.046,.037))),
                ("Heel",((-.018,.04,.038),(.049,.043,.038)))):
            rings = []
            for y,w,h in rows:
                low = .016 if name=="Boot" else .014*ramp((y+.13)/.11) if name=="BootSole" else 0
                rings.append([(sign*.096+w*x,y,low+t*(h-low)) for x,t in
                              ((-.9,0),(.9,0),(1,.18),(.94,.7),(.62,.95),(0,1),(-.62,.95),(-.94,.7),(-1,.18))])
            put("GEO_"+name+"."+side,geo.loft(rings),"shoe" if name=="Boot" else trim,"foot."+side,"body")


def frame(f,t):
    f,t = V(f).normalized(),V(t).normalized()
    f = (f-t*f.dot(t)).normalized()
    return Matrix((f,t,f.cross(t))).transposed()


def basis(s):
    wrist = V((.680,-.020,1.075) if s==1 else (-.678,-.016,1.069))
    return wrist,frame((s*.083,-.004,-.050),(0,-1,0))


def hand(put,api,side,s):
    wrist,axes = basis(s)

    def point(f,t,p):
        return wrist+axes@V((f,t,s*p))

    def fingers(closed):
        shapes = [geo.loft([[point(f, w*cos(j*pi/6),d*sin(j*pi/6)) for j in range(12)]
                           for f,w,d in ((-.012,.025,.018),(.024,.035,.02),(.060,.037,.017),(.075,.035,.012),(.083,.028,.008))])]
        for k,length in enumerate((.066,.072,.067,.052)):
            width = .026-k*.017
            rings = []
            for i,a in enumerate((0,.32,.62,.88,1.)):
                angle = a*(3.06 if closed else .39)
                r = (.0086,.009,.008,.007,.004)[i]*(.87 if k==3 else 1.)
                reach = length/(3.06 if closed else .39)
                rings.append([point(.070+(reach-r*sin(b))*sin(angle),width+r*cos(b),
                                    reach-(reach-r*sin(b))*cos(angle)) for b in (j*pi/4 for j in range(8))])
            shapes.append(geo.loft(rings))
        thumb = ((.018,.022,.003),(.035,.035,.018),(.050,.037,.044),(.073,.028,.054),(.085,.017,.052)) if closed else (
            (.018,.022,.003),(.039,.036,.009),(.052,.045,.012),(.072,.05,.017),(.081,.049,.018))
        shapes.append(geo.loft([[point(f,t+r*cos(j*pi/4),p+r*sin(j*pi/4)) for j in range(8)]
                                for (f,t,p),r in zip(thumb,(.015,.014,.012,.010,.006))]))
        return api.combine_geometry(*shapes)
    ob = put("GEO_Hand."+side,fingers(False),"mourner_skin","hand."+side,"body")
    ob.shape_key_add(name="Basis")
    curl = ob.shape_key_add(name="Grief.Grip",from_mix=False)
    for p,v in zip(curl.data,fingers(True)[0],strict=True):
        p.co = V(v)-ob.location


def flowers(api,key):
    wrist,axes = basis(-1)
    def pos(h,x=0,y=0):
        return wrist + axes@V((.074+x,h,-.024+y))
    parts = []
    for i,(x,y,h) in enumerate(((0.,0.,.217),(.046,.016,.192),(-.038,.021,.201),
                                 (.012,-.046,.171),(-.031,-.036,.153))):
        # A tightly tied sheaf also lies flat after rotating the stems
        # into the grave frame. Keep petals at their full size.
        x,y = x*.74,y*.66
        base = pos(.058,x*.14,y*.14)
        tip = pos(h,x,y)
        if key=="Stems":
            parts.extend((api.make_frustum_between(pos(-.107+.006*i,x*.27,y*.27),base,.003,.003,6,1),
                          api.make_frustum_between(base,tip,.003,.0036,6,1)))
        if key=="Greens":
            parts.append(geo.segment(base,pos(h-.025,x*1.6,y*1.6),
                                     ((0,.002,.3),(.55,.015,.22),(1,.001,.26)),6))
        if key==("BloomA" if i==0 else "BloomB"):
            parts.append(api.make_ellipsoid(tip,(.017,.016,.016),7,4))
            for j in range(7):
                a = j*2*pi/7+i
                parts.append(geo.segment(tip,pos(h+.018+.012*sin(i+a),x+.029*cos(a),y+.028*sin(a)),
                                         ((0,.006,.4),(.66,.013,.47),(1,.009,.22)),5))
    if key=="Wrap":
        for i in range(3):
            parts.append(api.make_frustum_between(pos(.042+.005*i),pos(.047+.005*i),.012,.012,10,1))
    return api.combine_geometry(*parts)


def rite(mix, stand, bow, rise, inhale, exhale, deep, wipe, dab, compose):
    # Absolute seconds. A still interval, hand to lips, two hands, a deep
    # hitch, an attempted recovery, then the last involuntary breath.
    return [(t/36.5,p) for t,p in (
        (0,stand),(.52,stand),(.92,mix(stand,bow,.21)),(1.21,mix(stand,bow,.53)),
        (1.58,mix(stand,bow,.87)),(1.9,bow),(2.22,bow),(2.47,bow),
        (2.78,mix(bow,rise,.25)),(3.17,mix(bow,rise,.76)),(3.5,rise),
        (5.2,rise),(6.6,compose),(7.8,rise),(8.5,compose),(9.6,inhale),
        (10.25,exhale),(11.65,inhale),(12.08,exhale),(13.9,inhale),
        (14.5,exhale),(15.4,inhale),(16.2,exhale),(17.85,inhale),
        (18.21,exhale),(18.7,inhale),(19.35,exhale),(21.5,inhale),
        (22.8,deep),(23.3,exhale),(23.74,deep),(25.6,deep),(26.5,exhale),
        (27.6,inhale),(28.7,compose),(30.5,rise),(31.35,exhale),(31.88,inhale),
        (32.43,exhale),(33.5,inhale),(33.84,wipe),(34.42,wipe),(34.85,dab),
        (35.21,compose),(35.79,compose),(36.32,rise),(36.5,stand))]


def pose(rig,t):
    """Bake both arms analytically on the existing avatar, before curve export."""
    bones = rig.pose.bones
    def posed(name):
        b = bones[name]
        return b.matrix@b.bone.matrix_local.inverted()
    if .52 < t < 3.5:
        kneel = ramp((t-.52)/1.38)*(1-ramp((t-2.47)/1.03))
        # Lock the ankle and shorten hip-to-ankle distance by flexing the
        # knees. The normal bank bake only corrects the last sole millimetres.
        pelvis = bones["pelvis"]
        mat = pelvis.matrix.copy()
        mat.translation = V((0,.012+.152*kneel,.872-.374*kneel))
        pelvis.matrix = mat
        bpy.context.view_layer.update()
        for side,sign in (("R",-1),("L",1)):
            thigh,shin,foot = [bones[n+"."+side] for n in ("thigh","shin","foot")]
            hip = thigh.head.copy()
            ankle = foot.bone.head_local.copy()
            ray = ankle-hip
            length = ray.length
            ray.normalize()
            pole = V((.18*sign,-1,0))
            pole = (pole-ray*pole.dot(ray)).normalized()
            along = (length*length+thigh.length**2-shin.length**2)/(2*length)
            knee = hip+ray*along+pole*math.sqrt(max(0,thigh.length**2-along**2))
            for bone,d in ((thigh,knee-hip),(shin,ankle-knee)):
                rest = bone.bone
                delta = (rest.tail_local-rest.head_local).rotation_difference(d)
                bone.matrix = Matrix.Translation(bone.head)@(delta.to_matrix()@rest.matrix_local.to_3x3()).to_4x4()
                bpy.context.view_layer.update()
            foot.matrix = foot.bone.matrix_local.copy()
            bpy.context.view_layer.update()
    head, chest = posed("head"), posed("chest")
    release = ramp((t-1.90)/.56)
    lower = ramp((t-.52)/1.38)
    for side,s in (("R",-1),("L",1)):
        upper,fore,hand_bone = [bones[n+"."+side] for n in ("upper_arm","forearm","hand")]
        shoulder = upper.head.copy()
        pole = V((.62*s,.32,-1))
        if t < 2.8 or t>=36.49:
            # Axis through the two closed hands points towards the flowers.
            if t>=36.49:
                lower = release = 0
            axis = (chest.to_3x3()@V((.26,-.18,1))).lerp(V((0,-1,0)),lower).normalized()
            grip = (chest@V((-.014,-.252,1.205))).lerp(V((.068,-.595,.205)),lower)
            centre = grip+axis*(.077 if s>0 else 0)
            if s < 0:
                # Stop to straighten the stems before pulling the hand away.
                centre += release*V((-.064,-.045,.034))
            else:
                centre += release*V((.095,.033,.114))
            axes = frame((-s,-.69,.06-.84*lower),axis)
            target = centre-axes@V((.074,0,s*.024))
        elif (s<0 and (9<=t<33.6)) or (s>0 and 14.5<=t<=27.6):
            mouth = s<0 and (t<14.5 or t>27.6)
            f = V((.92,0,.37) if mouth else (-s*.17,0,1))
            # Palms against the outside of the veil, thumbs towards nose.
            thumb = V((-.37,0,.92) if mouth else (s,0,.17))
            axes = head.to_3x3()@frame(f,thumb)
            centre = head@V((-.014,-.162,1.536) if mouth else (s*.045,-.147,1.575))
            target = centre-axes@V((.077,0,0))
        elif s<0 and 33.6<=t<=35.79:
            lift = ramp((t-33.84)/.58)*(1-ramp((t-34.85)/.36))
            axes = head.to_3x3()@frame((.33,0,.94),(.94,0,-.33))
            target = head@V((-.039,-.174,1.477+.116*lift))-axes@V((.081,0,0))
        elif t<8.55 or t>36.:
            axes = frame((-.22*s,-.23,-1),(0,-1,.24))
            target = shoulder+V((.053*s,-.142,-.535))
        else:
            axes = chest.to_3x3()@frame((-s,-.13,.62),(.62*s,0,1))
            target = chest@V((s*.137,-.196,1.162))
        ray = target-shoulder
        length = min(ray.length,upper.length+fore.length-.001)
        ray.normalize()
        pole = (pole-ray*pole.dot(ray)).normalized()
        along = (length*length+upper.length**2-fore.length**2)/(2*length)
        elbow = shoulder+ray*along+pole*math.sqrt(max(0,upper.length**2-along**2))
        for joint,d in ((upper,elbow-shoulder),(fore,shoulder+ray*length-elbow)):
            rest = joint.bone
            turn = (rest.tail_local-rest.head_local).rotation_difference(d)
            joint.matrix = Matrix.Translation(joint.head)@turn.to_matrix().to_4x4()@rest.matrix_local.to_3x3().to_4x4()
            bpy.context.view_layer.update()
        hand_bone.matrix = Matrix.Translation(hand_bone.head)@(axes@basis(s)[1].transposed()@
                                                              hand_bone.bone.matrix_local.to_3x3()).to_4x4()
        bpy.context.view_layer.update()
