using System;
using System.Collections.Generic;
using UnityEngine;

namespace BarPromenade
{
    // Both clip graphs sample first. All offsets are relative to this frame's
    // pose, including the transition back to the unoccupied board.
    internal sealed class ParkRivalPose
    {
        internal const string ModelPath = "City/Park/ParkRivals";
        internal const string ClothPath = "City/Park/RivalsCloth";
        private static Material cloth;
        private readonly bool chess;
        private readonly Component owner;
        private readonly Transform head, hip, spine, chest;
        private readonly Limb right, left, legR, legL;
        private readonly SkinnedMeshRenderer skin;
        private readonly SpeechFaceAtlasPresenter face = new();
        private readonly int smile, glance, down, mutter, pointR, pointL, take;
        private readonly Vector3 forward, across, edge;
        private readonly float scale;
        private readonly Quaternion headBind;
        private float time, visit, wait, seated, watching, reaction, afterTaunt, reach;
        private bool playing, spectator, captured, wasShouting;
        private BoardGameStatus result;
        private Vector3 contact;

        internal NpcSpeechBubbleView Speech { get; set; }
        // Freeze a complete, solved pose. Rendering a culled clip without the
        // hand pass for even one frame puts both open palms above the cap.
        internal bool CanSleep => !skin.isVisible && !playing && !spectator && seated <= 0 &&
            watching <= 0 && !wasShouting && afterTaunt > 2;
        internal float GripWeight => reach;
        internal Vector3 Target => contact;
        internal Vector3 FingerContact => right.End.position + right.Frame * (GripOffset * scale);
        private Vector3 GripOffset => chess ? new Vector3(-.0065f,.128f,.043f) : new Vector3(-.033f,.151f,.012f);

        internal ParkRivalPose(VillageResidentPresentation actor, Component presenter,
            Vector3 seat, Vector3 facing)
        {
            owner = presenter;
            chess = presenter is ParkChessPlayerPresentation;
            forward = facing.normalized;
            across = Vector3.Cross(Vector3.up, forward);
            edge = seat + forward * (CityChessBoardGeometry.BenchCenterZMeters -
                CityChessBoardGeometry.FieldSizeMeters * .5f) + Vector3.up *
                (CityChessBoardGeometry.LightTopY - CityChessBoardGeometry.BenchSeatTopY);
            var model = actor.ModelRoot;
            actor.Animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            var bones = new Dictionary<string, Transform>();
            foreach (var t in model.GetComponentsInChildren<Transform>(true)) bones[t.name] = t;
            head = bones["head"];
            hip = bones["pelvis"];
            spine = bones["spine"];
            chest = bones["chest"];
            var asset = Resources.Load<GameObject>(ModelPath);
            var source = Array.Find(asset.GetComponentsInChildren<SkinnedMeshRenderer>(true),
                x => x.name == (chess ? "ChessElder" : "DraughtsElder"));
            if (!source) throw new InvalidOperationException("Missing fitted park rival.");
            var links = source.bones;
            Transform Bind(string name) => Array.Find(links, t => t.name == name);
            scale = Vector3.Distance(bones["thigh.L"].position,bones["shin.L"].position) /
                Vector3.Distance(Bind("thigh.L").position,Bind("shin.L").position);
            headBind = Quaternion.Inverse(Bind("head").rotation);
            right = new Limb(bones,".R", Bind("hand.R"));
            left = new Limb(bones,".L", Bind("hand.L"));
            legR = new Limb(bones,".R", null);
            legL = new Limb(bones,".L", null);
            if (!cloth)
            {
                cloth = new Material(CityPortAssetProvider.OpaqueMaterial)
                    { name = "Park • rivals", hideFlags = HideFlags.HideAndDontSave };
                var atlas = Resources.Load<Texture2D>(ClothPath);
                cloth.SetTexture("_BaseMap",atlas);
                cloth.SetTexture("_MainTex",atlas);
                cloth.SetFloat("_Smoothness",.13f);
                cloth.SetFloat("_Metallic",0);
            }
            foreach (var old in model.GetComponentsInChildren<Renderer>(true)) old.forceRenderingOff = true;
            skin = new GameObject(source.name).AddComponent<SkinnedMeshRenderer>();
            skin.transform.SetParent(model,false);
            skin.transform.SetLocalPositionAndRotation(source.transform.localPosition,source.transform.localRotation);
            skin.transform.localScale = source.transform.localScale;
            skin.sharedMesh = source.sharedMesh;
            for (int i=0; i<links.Length; i++) links[i] = bones[links[i].name];
            skin.bones = links;
            skin.rootBone = source.rootBone ? bones[source.rootBone.name] : hip;
            skin.sharedMaterial = cloth;
            // A long reach can take the wrist well beyond the rest bounds.
            skin.localBounds = new Bounds(Vector3.zero, Vector3.one * 4f / skin.rootBone.lossyScale.x);
            int Shape(string id)
            {
                int index = CharacterJointDeformation.FindShape(skin.sharedMesh,id);
                if (index < 0) throw new InvalidOperationException("Missing park expression " + id);
                return index;
            }
            if (!face.ConfigureSculpt(skin)) throw new InvalidOperationException("Missing park face.");
            smile = Shape("Face.HalfSmile");
            glance = Shape("Glance");
            down = Shape("Down");
            mutter = Shape("Mutter");
            pointR = Shape("PointR");
            pointL = Shape("PointL");
            take = chess ? Shape("TakeR") : pointR;
            time = chess ? 0 : 5.4f;
            afterTaunt = 10;
        }

        internal void Sit(bool atThisTable)
        {
            playing = atThisTable;
            spectator = !playing;
            result = BoardGameStatus.Playing;
            visit = wait = reaction = 0;
            afterTaunt = 10;
        }

        internal void Leave()
        {
            playing = spectator = false;
            Release();
        }

        internal void Move(bool hero, bool capture, BoardGameStatus status)
        {
            wait = 0;
            result = status;
            captured = !hero && capture;
            reaction = hero ? 0 : 1;
        }

        internal void Reach(Vector3 target, float weight)
        {
            contact = target;
            reach = weight;
        }

        internal void Release() => reach = 0;

        private static float Ease(float t) => Mathf.SmoothStep(0,1,t);
        private static float Beat(float t, float duration, float ramp = .32f) =>
            Ease(t/ramp) * Ease((duration-t)/ramp);

        internal void Present(float dt, float taunt)
        {
            time += dt;
            visit += dt;
            afterTaunt += dt;
            if (taunt >= 0) wasShouting = true;
            else if (wasShouting)
            {
                wasShouting = false;
                afterTaunt = 0;
            }
            seated = Mathf.MoveTowards(seated,playing ? 1 : 0,dt*1.5f);
            watching = Mathf.MoveTowards(watching,spectator ? 1 : 0,dt);
            if (reach <= 0)
            {
                wait += dt;
                reaction = Mathf.MoveTowards(reaction,0,dt*.45f);
            }


            float shout = taunt < 0 ? 0 : Beat(taunt,1,.19f);
            float idle = (1-seated)*(1-shout);
            float peer = idle * Mathf.Lerp(Beat(time%17-11,2.2f,.6f),.73f+.2f*Mathf.Sin(time*2),watching);
            float mimic = chess ? 0 : Beat(time%19-12,3,.65f)*idle;
            float win = result == BoardGameStatus.LightWins ? seated : 0;
            float lost = result == BoardGameStatus.DarkWins ? seated : 0;
            float pleased = Mathf.Max(win,reaction*(captured ? 1 : .36f))*seated*(1-reach);
            float welcome = seated*Beat(visit-.15f,2,.55f);
            float tidy = Mathf.Max(Beat(afterTaunt,1.7f,.48f),
                chess ? 0 : Beat(time%21-8,1.8f,.45f))*idle;
            float adjust = Beat(time%(chess ? 13 : 10)-2,1.65f,.5f)*idle*(1-peer)*(1-tidy);
            float rub = chess ? 0 : lost*Beat(wait,3,.52f);
            float tap = chess || result != BoardGameStatus.Playing ? 0 :
                seated*Beat(wait%7-3.6f,2.7f,.45f);
            float chuckle = chess ? 0 : pleased*Mathf.Sin(21*time);
            float ponder = chess ? Beat(time%9-4,2.2f)* (1-shout) : 0;

            var profile = chess ? SpeechFaceProfile.EastGuardSenior : SpeechFaceProfile.Foreman;
            SpeechFaceSample sample = default;
            bool speaking = Speech != null && Speech.TryGetSpeechFaceSample(owner,out sample) && sample.IsTyping;
            var expression = speaking ? SpeechFaceAnimation.Resolve(sample,profile,time) :
                SpeechFaceAnimation.ResolveListening(profile,time);
            if (!speaking && ponder > .4f && Mathf.Sin(time*14)>.23f)
                expression = new SpeechFacePose(SpeechMouthPose.Narrow,expression.Expression);
            if (!speaking && !chess && pleased>.5f)
                expression = new SpeechFacePose(SpeechMouthPose.Teeth,expression.Expression);
            face.Apply(expression);
            skin.SetBlendShapeWeight(smile,100*Mathf.Max(pleased,chess ? 0 : Mathf.Max(tidy,.27f)));
            skin.SetBlendShapeWeight(mutter,100*ponder*(.5f+.5f*Mathf.Sin(14*time)));
            skin.SetBlendShapeWeight(glance,100*Mathf.Max(peer,shout));
            float eyesUp = playing ? Beat(visit,2,.16f) : 0;
            skin.SetBlendShapeWeight(down,65*(1-Mathf.Max(peer,Mathf.Max(shout,eyesUp))));
            skin.SetBlendShapeWeight(pointL,chess ? 100*shout : 0);
            skin.SetBlendShapeWeight(pointR,100*Mathf.Max(tap,chess ? 0 : reach));
            if (chess) skin.SetBlendShapeWeight(take,100*reach);

            Vector3 footR = legR.End.position, footL = legL.End.position;
            Quaternion soleR = legR.End.rotation, soleL = legL.End.rotation;
            float look = Mathf.Max(welcome,Mathf.Max(pleased,peer));
            float depth = Vector3.Dot(contact-edge,forward);
            float lean = Ease((depth+.05f)/1.05f)*reach;
            float stretch = Ease((depth-.46f)/.63f)*reach;
            float yaw = Mathf.Atan2(Vector3.Dot(contact-edge,across)-.2f,
                Mathf.Max(.45f,depth+.38f))*Mathf.Rad2Deg*reach;
            if (reach>0)
            {
                hip.rotation = Quaternion.AngleAxis(yaw*.45f,Vector3.up)*
                    Quaternion.AngleAxis(54*stretch,across)*hip.rotation;
            }
            spine.rotation = Quaternion.AngleAxis(yaw*.55f,Vector3.up)*
                Quaternion.AngleAxis(-9*seated-12*pleased+4*lost+6*mimic+2*chuckle+27*lean-28*stretch,across)*spine.rotation;
            chest.rotation = Quaternion.AngleAxis(-12*peer-(chess ? 0 : 12)*shout,Vector3.up)*chest.rotation;
            head.rotation = Quaternion.AngleAxis(-33*peer,Vector3.up)*
                Quaternion.AngleAxis(-10*(1-shout)-12*look+5*lost+5*mimic+3*chuckle-10*lean-18*stretch,across)*head.rotation;
            if (!chess)
            {
                legR.Root.rotation = Quaternion.AngleAxis(14,Vector3.up)*legR.Root.rotation;
                legL.Root.rotation = Quaternion.AngleAxis(-14,Vector3.up)*legL.Root.rotation;
                footR += .1f*across;
                footL -= .1f*across;
            }

            // Approach and withdrawal follow an arc above the back rank.
            Vector3 aim = Quaternion.AngleAxis(yaw, Vector3.up)*forward;
            Quaternion grasp = Quaternion.LookRotation(-aim-Vector3.up*.48f,aim*.48f-Vector3.up);
            grasp = Quaternion.Slerp(grasp,Quaternion.LookRotation(Vector3.down,aim),stretch);
            Vector3 wrist = contact-grasp*(GripOffset*scale);
            if (reach>0)
            {
                hip.position += Vector3.up*(.32f*lean+.076f*stretch);
                Vector3 toward = wrist-right.Root.position;
                float excess = Mathf.Max(0,toward.magnitude-right.Span+.01f);
                Vector3 shift = Vector3.ProjectOnPlane(toward,Vector3.up).normalized*excess;
                hip.position += shift*reach;
                // At the far edge he rises off the plank, supported by the other hand.
                toward = wrist-right.Root.position;
                hip.position += toward.normalized*(Mathf.Max(0,toward.magnitude-right.Span+.002f)*reach);
                legR.Place(footR,soleR,forward+across*.25f);
                legL.Place(footL,soleL,forward-across*.25f);
            }
            for (int side=-1;side<=1;side+=2)
            {
                bool useRight = side==1;
                Limb arm = useRight ? right : left;
                Vector3 outwards = across*side;
                Quaternion skull = head.rotation*headBind;
                Vector3 up = skull*Vector3.up, front = skull*Vector3.back;
                Vector3 lateral = skull*Vector3.left*side;
                Vector3 target = head.position + scale*(lateral*(chess ? .088f : .115f)+front*.064f-up*.038f);
                Quaternion frame = Quaternion.LookRotation(-lateral-front*.18f,up-front*.18f);
                void Blend(Vector3 point,Quaternion rotation,float t)
                {
                    target = Vector3.Lerp(target,point,t);
                    frame = Quaternion.Slerp(frame,rotation,t);
                }
                Quaternion flat = Quaternion.LookRotation(Vector3.down,forward);
                Vector3 rest = edge+outwards*.32f-forward*.135f+Vector3.up*.017f;
                Blend(rest,flat,seated*(1-lost));
                if (useRight)
                {
                    if (chess)
                    {
                        // Middle finger reaches the bridge, index stays outside the lens.
                        var lift = Quaternion.LookRotation(-front,up);
                        Blend(head.position+scale*(front*.123f+up*(.101f+.009f*Mathf.Sin(8*time))+
                            lateral*.009f)-lift*new Vector3(0,.156f,.012f)*scale,lift,adjust);
                    }
                    else
                    {
                        Blend(head.position+front*.138f-up*(.072f+.011f*Mathf.Sin(16*time)),
                            Quaternion.LookRotation(-front,up-lateral*.6f),adjust);
                        Blend(rest+Vector3.up*(.007f+.012f*(1+Mathf.Sin(23*time))),flat,tap);
                    }
                    Blend(chest.position+forward*(chess ? .157f : .232f)+Vector3.up*(chess ? .02f : -.095f)
                        +across*.038f,Quaternion.LookRotation(-forward,Vector3.up-across*.46f),tidy);
                }
                Blend(head.position+front*.128f+lateral*.045f-up*(.025f+.04f*Mathf.Sin(7*time)),
                    Quaternion.LookRotation(-front,up),rub);
                if (shout>0)
                {
                    if (!useRight && chess)
                        Blend(arm.End.position,Quaternion.LookRotation(forward,Vector3.up),shout);
                    else if (!chess)
                        Blend(arm.Root.position+outwards*.29f+forward*.265f,
                              Quaternion.LookRotation(Vector3.up,outwards+forward),shout);
                    else Blend(rest,flat,shout);
                }
                if (useRight && reach>0)
                {
                    Blend(wrist,grasp,reach);
                    target += Vector3.up*(.14f*4*reach*(1-reach));
                }
                if (!useRight)
                    Blend(rest+forward*.031f,flat,reach);
                Vector3 pole = Vector3.Lerp(outwards*.94f-Vector3.up*.52f+forward*.74f,
                    outwards*.6f-Vector3.up+forward*.12f,Mathf.Max(seated,shout));
                arm.Place(target,frame*arm.Bind,pole);
            }
        }

        private sealed class Limb
        {
            internal readonly Transform Root, End;
            private readonly Transform joint;
            private readonly float upper, lower;
            internal readonly Quaternion Bind;
            internal float Span => upper+lower;
            internal Quaternion Frame => End.rotation*Quaternion.Inverse(Bind);

            internal Limb(Dictionary<string,Transform> bones,string suffix,Transform hand)
            {
                Root = bones[(hand ? "upper_arm" : "thigh")+suffix];
                joint = bones[(hand ? "forearm" : "shin")+suffix];
                End = bones[(hand ? "hand" : "foot")+suffix];
                upper = Vector3.Distance(Root.position,joint.position);
                lower = Vector3.Distance(joint.position,End.position);
                if (hand) Bind = Quaternion.Inverse(Quaternion.LookRotation(
                    Vector3.ProjectOnPlane(Vector3.back,hand.up),hand.up))*hand.rotation;
            }

            internal void Place(Vector3 target, Quaternion rotation, Vector3 pole)
            {
                Vector3 delta = target-Root.position;
                Vector3 axis = delta.normalized;
                float distance = Mathf.Clamp(delta.magnitude,Mathf.Abs(upper-lower)+.0001f,Span-.0001f);
                float along = (upper*upper-lower*lower+distance*distance)/(2*distance);
                Vector3 bend = Vector3.ProjectOnPlane(pole,axis).normalized;
                if (bend.sqrMagnitude < .1f) bend = Vector3.ProjectOnPlane(Vector3.up,axis).normalized;
                Vector3 pivot = Root.position+axis*along+bend*Mathf.Sqrt(Mathf.Max(0,upper*upper-along*along));
                Root.rotation = Quaternion.FromToRotation(joint.position-Root.position,pivot-Root.position)*Root.rotation;
                joint.rotation = Quaternion.FromToRotation(End.position-joint.position,
                    Root.position+axis*distance-joint.position)*joint.rotation;
                End.rotation = rotation;
            }
        }
    }
}
