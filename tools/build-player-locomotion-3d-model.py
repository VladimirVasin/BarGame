"""Bone-only movement bank and measured, phase-indexed features for Hero V2.

The published model, contextual actions and skeleton are read-only. Rebuild via
tools/run-blender.py. The .blend retains all takes for artist inspection.
"""
import hashlib
import importlib.util
import json
import sys
from math import cos, pi, sin, tau
from pathlib import Path

import bpy
from mathutils import Vector

ROOT = Path(__file__).resolve().parents[1]
spec = importlib.util.spec_from_file_location("motion_hero", ROOT / "tools/build-player-3d-model-v2.py")
hero = importlib.util.module_from_spec(spec)
sys.modules[spec.name] = hero
spec.loader.exec_module(hero)
common, motion = hero.common, hero.player_motion_authoring
B = common.BonePose
FBX = ROOT / "Assets/Resources/Player/StreetMotion.fbx"
BLEND = ROOT / "ArtSource/PlayerV2/Blender/StreetMotion.blend"
FPS = 24
SPRINT = 6.2
BRAKE_STEPS = 30
# Forward distance under a planted boot, clearance and toe roll. A short
# double support leads to a flat, nearly constant-speed middle of stance.
WALK = ((-.294,0,-11),(-.157,0,-3),(.018,0,0),(.196,0,8),(.295,0,21),
        (.267,.044,24),(.045,.103,6),(-.206,.057,-8))
RUN = ((-.358,0,-15),(-.117,0,-4),(.196,0,13),(.362,.048,33),
       (.398,.232,30),(.238,.315,7),(-.103,.222,-13),(-.327,.078,-14))


def catalogue():
    # name, family, frames, entry support, speed, signed heading change, loop
    yield "RestLoop",0,48,-1,0,0,True
    for foot, side in enumerate(("L","R")):
        sign = -1 if foot == 0 else 1
        yield "Rest"+side+"Loop",0,48,foot,0,0,True
        for label, speed, frames in (("Gather",1.66,21),("Tap",.62,11)):
            yield label+side,1,frames,foot,speed,0,False
        yield "Drive"+side,12,19,foot,SPRINT,0,False
        for label, speed, frames in (("Settle",1.66,13),("Check",2.35,16),("Brake",SPRINT,BRAKE_STEPS+7)):
            yield label+side,3,frames,foot,speed,0,False
        for angle, frames in ((45,12),(90,20),(135,28),(180,36)):
            yield "Pivot"+side+str(angle),4,frames,foot,0.,sign*angle,False
        for angle in (32,82):
            yield "Arc"+side+str(angle)+"Loop",5,21,-1,1.66,sign*angle,True
        for speed, label, frames in ((1.66,"About",32),(SPRINT,"Cut",40)):
            yield label+side,10,frames,foot,speed,sign*180,False
        yield "Catch"+side,11,14,foot,0,sign*12,False
    for label,speed,frames in (("Slow",.95,26),("Stride",1.66,21),("Brisk",2.33,18),("Back",-1.4,23)):
        yield label+"Loop",2,frames,-1,speed,0,True
    yield "RunningLoop",6,13,-1,SPRINT,0,True
    yield "Surge",7,21,-1,4.35,0,False
    yield "Ease",8,22,-1,3.7,0,False
    yield "DigIn",9,18,-1,SPRINT,0,False
    for direction, family in (("Up",13),("Down",14)):
        # A walking foot takes one tread. At speed push up two, but
        # brake down one at a time. Timings are for a .24 m flight.
        running = ("Run",1.536,15) if family==13 else ("Run",1.047,11)
        for pace, speed, frames in (("Slow",.36,32),("Walk",.576,20),running):
            yield "Stair"+direction+pace+"Loop",family,frames,-1,speed,0,True


def ease(s):
    t=max(0.,min(1.,s))
    return t*t*(3-2*t)


def launch_push(u):
    return ease(u/.29)*(1-ease((u-.37)/.63))


def shape(info,u):
    _name,k,_,foot,v,angle,_ = info
    side = -1 if foot==0 else 1 if foot==1 else 0
    cycle = (0.5 if foot==1 else 0.)
    gain,run,turn,load,bend = 1.,0.,0.,0.,0.
    wave = sin(pi*u)**2
    if k==0:
        gain=0.
        load=-side*(.023+.004*cos(tau*u))+.002*sin(tau*u)
        bend=.55*sin(tau*u)
    elif k in (13,14):
        cycle=u
        gain=.62 if v<.5 else 1.
        run=float(v>1.)
        # Push through the high knee on ascent. On descent sit back,
        # absorbing the landing before rolling off the supporting toe.
        absorb=cos(2*tau*u-.78)
        load=(.028-.013*run)*cos(tau*u-.76)
        bend=(9+2*absorb+3*run if k==13 else -2+3*absorb-6*run)*gain
    elif k==1:
        cycle+=.5*u
        gain=ease(u/.88)*min(1.,v/1.55)
        load=-side*.031*wave
        bend=wave*(1.5+v)
    elif k==12:
        # Compress over the supporting knee, push off, then open the stride.
        # The first contact leads into Surge, well below full running speed.
        cycle+=.5*u
        drive=launch_push(u)
        gain=ease((u-.08)/.90)
        run=.32*gain
        load=-side*.045*drive
        bend=24*drive+4*gain
    elif k==3:
        # Walk closes in one step. A run needs two alternating contacts,
        # lowering into the first and unloading on the shortened second.
        running=v>3
        # The boots finish with the capsule. Give the shoulders and hips
        # their own tail without stretching the last contact into a slide.
        step=min(1.,u*info[2]/BRAKE_STEPS) if running else u
        cycle+=step*(1.95-.95*step) if running else .5*u
        run=(1-ease(step/.72)) if running else 0.
        gain=1-ease((step-.06)/.94)
        load=-side*(.036*cos(tau*step)*sin(pi*step)**2 if running else .021*wave)
        bend=(-19*ease(step/.29)*(1-ease((u-.27)/.69))+1.25*sin(pi*max(0.,(u-.77)/.23))**2
              if running else -(4 if v<2 else 8)*wave)
    elif k==9:
        cycle+=.5*u
        run=1-ease(u/.52)
        gain=1-ease(u/.88)
        bend=-16*wave
    elif k in (4,10,11):
        cycle+=u*(2 if abs(angle)>=135 else 1 if abs(angle)>=75 else .5)
        gain=wave*(.25 if k==4 else .31 if k==11 else .57)
        turn=wave*(1 if angle>0 else -1)
        bend=(2 if k==4 else 5.8)*wave
        load=.032*cos(tau*cycle)*wave
    else:
        cycle+=u if v>0 else -u
        gain=min(1.,abs(v)/1.6) if v>0 else .84
        run=1. if k==6 else ease(u) if k==7 else 1-ease(u) if k==8 else 0.
        turn=angle/90.
        bend=wave*(10 if k==7 else -6 if k==8 else 0)
    return cycle%1.,gain,run,turn,load,bend


def pose_at(info,u,builder,rest,upper,soles):
    phase,gain,run,turn,load,bend=shape(info,u)
    launch=info[1]==12
    brake=info[1]==3 and info[4]>3
    brace=ease(u/.25)*(1-ease((u-.31)/.69)) if brake else sin(pi*u)**2 if info[1]==9 else 0.
    push=launch_push(u) if launch else 0.
    angle=tau*phase
    stairs=info[1] in (13,14)
    up=info[1]==13
    pose=motion._stride_pose(rest,B,phase,run>.5,upper)
    sway=cos(angle-.48)
    breath=sin(tau*u) if info[1]==0 else 0.
    # Arm targets rotate continuously from hanging to swinging. Heading
    # changes are distributed through the spine opposite the loaded hip.
    for suffix,side in ((".L",1),(".R",-1)):
        swing=-side*cos(angle-.13)
        flex=.5-.5*side*cos(angle-.35)
        pitch=gain*((18.+16.*run)*swing-1.-4.*run)+push*(29*swing+9)-brace*(11+6*side)
        spread=10.8+3*run+2*flex+turn*side*1.9+brace*(15 if info[1]==9 else 11)+4*push
        if stairs:
            pitch+=gain*((7+5*run)*swing+4 if up else -6-(2+9*run)*swing)
            spread+=(2 if up else 8+4*run)+2*flex
        upper_axis=motion._direction(side,pitch,spread)
        fore=motion._direction(side,pitch+14+gain*(flex*9+run*(47+7*flex))+push*(25+14*flex),1.8-3*flex)
        delta=upper[suffix].rotation_difference(upper_axis)
        pose["upper_arm"+suffix]=B(target_direction=tuple(upper_axis))
        pose["forearm"+suffix]=B(target_direction=tuple(delta.inverted()@fore))
        pose["hand"+suffix]=B(rotation_degrees=(3+2.8*gain*side*sin(angle-.53),-5-6*flex*gain,side*2))
    rise=motion._cycle(motion.WALK_RISE,phase)*(1-run)+run*(motion._cycle(motion.RUN_RISE,2*phase)-.012*cos(angle+.32))
    rise=rise*gain-.018*(1-gain)-.002*min(13,abs(bend))-.006*abs(turn)
    rise-=.031*push+.035*brace
    if stairs:
        rise-=.019+(.012 if up else .031)*(1+cos(2*angle-(1.6 if up else .72)))
    if info[1] in (4,10,11): rise-=.021*abs(turn)
    pose["spine"]=B(rotation_degrees=(-2.7+7.5*run+.55*bend+.52*gain*sin(2*angle-.48),-1.8*gain*cos(angle-.28)-4*turn,2.5*turn+.9*gain*sway))
    twist=(3.4+2.6*run)*gain*cos(angle-.35)+(6*push-5*brace)*(1-2*max(0,info[3]))
    pose["chest"]=B(rotation_degrees=(4+3*run+.49*bend+.78*gain*sin(2*angle-.89)+.4*breath,-twist-6*turn,1.9*turn+.64*gain*sway))
    pose["neck"]=B(rotation_degrees=(-1.6-3.9*run-.40*bend-.65*gain*sin(2*angle-.7),-2*turn,.4*turn-.57*gain*sway))
    pose["head"]=B(rotation_degrees=(.9-4.6*run-.52*bend-.71*gain*sin(2*angle-.55)-.32*breath,1.1*gain*cos(angle-.52)-4*turn,-1.45*turn-.42*gain*sway))
    profile=[]
    for i,(a,b) in enumerate(zip(WALK,RUN)):
        travel,lift,roll=[(x+(y-x)*run)*gain for x,y in zip(a,b)]
        if stairs:
            # Tread heights come from the live flight. Author clearance
            # above that surface, with early toe lift vs a late toe reach.
            # Keep the stance sweep close to the distance the pelvis
            # covers during support. Downhill the boot lands under the hip.
            travel*= (.52 if up else .33) if run else (.45 if gain==1 else .62)
            lift=(0,0,0,.018*run,.036+.044*run,.145,.175,.091)[i] if up else (
                0,0,0,.012*run,.012+.032*run,.084,.096,.036)[i]
            lift*=.62+.24*gain+(.26 if up else .08)*run
            roll=((0,0,0,4,17,6,-8,-6) if up else (9,1,0,7,22,26,16,13))[i]
        if brake:
            travel-=.052*brace
        if launch and i>4:
            lift+=push*(.065 if i==6 else .032)
        if info[1] in (4,10,11) and i>4:
            lift+=abs(turn)*(.034 if i==6 else .017)
        profile.append((travel,lift,roll))
    for attempt in range(18):
        # The hips follow the push, then sit behind the heels on the check.
        pose["pelvis"]=B(rotation_degrees=(1.+2.35*run+5*push-3*brace+.7*gain*cos(2*angle-1.2),3.3*gain*cos(angle+.2)+3*turn,-1.75*gain*sway-2.8*turn),
                         armature_location_m=(load+(.024-.01*run)*gain*sway,0,rise))
        try:
            motion._fit_boots(builder,B,pose,phase,profile,soles,info[0])
            return pose
        except RuntimeError as error:
            if "cannot reach" not in str(error): raise
            rise-=.003
    raise ValueError((info[0],u,"unreachable"))


def build():
    cfg=common.BuildConfig(BLEND,None,None,FBX.with_name("StreetMotionFeatures.json"),None,None,FBX,1.75,20260915,"apose")
    _,builder=hero.player_counter_seat_actions.load(hero,cfg)
    rig=builder.result.rig
    rig.animation_data_clear()
    for act in list(bpy.data.actions): bpy.data.actions.remove(act)
    builder.result.actions.clear()
    bpy.context.scene.render.fps=FPS
    builder._reset_pose()
    rest=builder.relaxed_pose()
    upper,soles={},{}
    for side in (".L",".R"):
        arm=rig.data.bones["upper_arm"+side]
        upper[side]=(arm.tail_local-arm.head_local).normalized()
        sole=bpy.data.objects["CLO_BootSole"+side]
        transform=rig.matrix_world.inverted()@sole.matrix_world
        ankle=rig.data.bones["foot"+side].head_local
        soles[side]=[transform@p.co-ankle for p in sole.data.vertices]
    entries=[]
    for info in catalogue():
        name,k,count,foot,speed,yaw,loop=info
        print("Authoring",name,flush=True)
        rig.animation_data_create().action=None
        keys=[(i/count,pose_at(info,i/count,builder,rest,upper,soles)) for i in range(count+1)]
        builder._create_action(name,"locomotion",count/FPS,loop,count,FPS,keys,interpolation="BEZIER")
        act=builder.result.actions[name].action
        if loop:
            for curve in common.iter_action_fcurves(act):
                curve.modifiers.new("CYCLES")
                curve.update()
                if abs(curve.evaluate(0)-curve.evaluate(count))>1e-4:
                    raise ValueError((name,curve.data_path,"loop seam"))
        rig.animation_data.action=act
        samples=[]
        def coord(bone):
            p=rig.pose.bones[bone].head/builder.scale
            return Vector((-p.x,p.z,-p.y))
        for i in range(count+1):
            bpy.context.scene.frame_set(i)
            phase,_,run,_,_,_=shape(info,i/count)
            l,r,hip=[coord(n) for n in ("foot.L","foot.R","pelvis")]
            if min(l.y,r.y)<0 or not .65<hip.y<1.12: raise ValueError((name,i,l,r,hip))
            samples.append({"phase": phase,"left": l,"right": r,"hip": hip,"run": run,
                "stance": .5-.18*run,"rotation": yaw*(i/count if loop else ease(i/count)),
                "distance": speed*(min(i,BRAKE_STEPS) if k==3 and speed>3 else i)/FPS*
                (.25 if k==12 else .5 if k in (1,3,9) else 1.)})
        def vec(v): return {"x": round(v.x,6),"y": round(v.y,6),"z": round(v.z,6)}
        for i,s in enumerate(samples):
            a=i-1 if i else count-1 if loop else 0
            b=i+1 if i<count else 1 if loop else count
            for key in ("left","right","hip"):
                s[key+"Velocity"]=(samples[b][key]-samples[a][key])*(FPS/(1 if a==i or b==i else 2))
        frames=[{k:vec(v) if isinstance(v,Vector) else round(v,6) for k,v in s.items()} for s in samples]
        entries.append({"name": name,"family": k,"foot": foot,"speed": speed,"yaw": yaw,"seconds": count/FPS,"loop": loop,"frames": frames})
    assert len(entries)==47 and len({e["name"] for e in entries})==47
    rig.animation_data.action=None
    builder._reset_pose()
    payload=json.dumps({"version": 3,"tracks": entries},separators=(",",":"),allow_nan=False)+"\n"
    out=FBX.with_name("StreetMotionFeatures.json")
    if "--validate-only" in sys.argv:
        if out.read_text()!=payload: raise ValueError("Motion features changed")
    else:
        common.export_animation_fbx(FBX,builder.result)
        common.save_blend(BLEND)
        out.write_text(payload)
    print("Validated",len(entries),"motion tracks",hashlib.sha256(payload.encode()).hexdigest(),flush=True)


if __name__=="__main__": build()
