using System;
using UnityEngine;
using static UnityEngine.Mathf;
using Object = UnityEngine.Object;

namespace BarPromenade
{
    // A cast member is a presentation copy. The film never borrows a live controller,
    // an inventory, a schedule or a dialogue trigger from a gameplay scene.
    internal sealed class NewYearPerformer : IDisposable
    {
        private static readonly SpeechFaceProfile[] Profiles = { SpeechFaceProfile.Hero,
            SpeechFaceProfile.TheaterKeeper, SpeechFaceProfile.CanneryWoman, SpeechFaceProfile.CanneryWoman };
        private static readonly string[] Hats = { "HatHero", "HatKeeper", "HatArtist", "HatForeman" };
        private readonly int id;
        private readonly Transform root, pelvis, spine, hat, pom, glass, palm;
        private readonly Vector3 pelvisHome, pomHome;
        private readonly Quaternion spineHome, headHome;
        private readonly SpeechFaceAtlasPresenter face = new();
        private readonly Player3DFaceDeformation heroFace;
        private readonly NpcHandPose heroHands;
        private readonly AnatomicalHandFrame openHand, rightHand;
        private readonly float leftPad, rightPad;
        private readonly SkinnedMeshRenderer body;
        private readonly int gripL=-1, gripR=-1;
        private readonly Material costume;
        private readonly NewYearFaust cat;
        private readonly Quaternion waveFrame;
        private readonly Quaternion kissFrame, cueFrame;
        private readonly Vector3 kissLip, kissPad;
        private readonly Vector3[] keys = new Vector3[NewYearDance.Markers];
        private readonly Transform free, lips;
        private readonly NewYearDance dance;
        private readonly Vector3 lipOffset;
        private readonly Limb[] arms = new Limb[2], legs = new Limb[2];
        private readonly SkinnedMeshRenderer portrait;
        private readonly int smile = -1;
        private readonly Transform flyPull;

        internal Transform Head { get; }
        internal Vector3 Grip => palm.position;
        internal float PetGap => cat == null ? 0 : Vector3.Distance(cat.Contact, Grip);
        internal Vector3 FreeGrip => free.position;
        internal Vector3 KissPalm => arms[0].Tip.TransformPoint(kissPad);
        internal Vector3 Lips => lips.TransformPoint(lipOffset);
        internal Vector3 Edge => Rim - glass.forward*.046f;
        internal Vector3 Rim => glass.position + glass.up * .14f;

        internal NewYearPerformer(Transform parent, NewYearArt art, NewYearDance moves, int index)
        {
            id = index;
            dance = moves;
            root = new GameObject(NewYearScript.Roles[id]).transform;
            root.SetParent(parent, false);
            Transform model;
            Transform Bone(string name) => CityPedestrianHandProps.FindSocket(root, name)
                ?? throw new InvalidOperationException(root.name + " needs " + name);
            if (id == 0)
            {
                var hero = Player3DResources.Instantiate(root);
                PlayerCorruptionAppearance.Ensure(hero).ApplyLevel(HeroCorruptionRules.FirstLevel);
                var workwear = HeroOutfit.Workwear;
                hero.GetComponent<PlayerWardrobe>().Wear(new HeroOutfit(
                    workwear.Jacket, workwear.Shirt, workwear.Trousers, HeroOutfit.Martens));
                hero.Animator.enabled = false;
                heroHands = hero.GetComponent<NpcHandPose>();
                openHand = heroHands.GetAnatomicalFrame(true);
                rightHand = heroHands.GetAnatomicalFrame(false);
                leftPad = heroHands.PalmThickness(true);
                rightPad = heroHands.PalmThickness(false);
                model = hero.transform;
                heroFace = new Player3DFaceDeformation(hero.FaceAtlas);
                heroHands.PrepareGrip(true,NpcHandGripKind.Cartridge);
                // The festival atlas adds only a short beard to the
                // clean expressions. Keep the first-stage rig and wardrobe.
                if (!face.Configure(hero.FaceAtlas.Renderer,"NewYearSet/HeroSpeech",false))
                    throw new InvalidOperationException("Missing holiday hero expressions");
            }
            else if (id == 1)
            {
                model = Object.Instantiate(Resources.Load<GameObject>(TheaterKeeper.ModelPath), root, false).transform;
                model.localScale *= DefaultNpcPopulation.TheaterKeeperHeightCm / 175f;
                costume = new Material(CityPortAssetProvider.OpaqueMaterial);
                costume.SetTexture("_BaseMap", Resources.Load<Texture2D>(TheaterKeeper.ClothPath));
                costume.SetFloat("_Smoothness", .14f);
                foreach (var part in model.GetComponentsInChildren<Renderer>(true))
                {
                    if (part is SkinnedMeshRenderer) part.sharedMaterial = costume;
                    else part.enabled = false;
                }
                portrait = Bone("Keeper").GetComponent<SkinnedMeshRenderer>();
                smile = CharacterJointDeformation.FindShape(portrait.sharedMesh, "Face.HalfSmile");
                face.ConfigureSculpt(portrait);
            }
            else
            {
                string path = id == 2 ? CemeteryEngraver.Art : "NewYearSet/Polya";
                model = Object.Instantiate(Resources.Load<GameObject>(path), root, false).transform;
                if (id == 2) model.localScale *= 1.6f / 1.754f;
                var skin = Bone("GEO_FaceSurface").GetComponent<SkinnedMeshRenderer>();
                body = Bone(id == 2 ? "ArtistBody" : "PolyaBody").GetComponent<SkinnedMeshRenderer>();
                gripL = body.sharedMesh.GetBlendShapeIndex("GripL");
                gripR = body.sharedMesh.GetBlendShapeIndex("GripR");
                var finish = Resources.Load<Material>(CemeteryEngraver.Art);
                if (id == 3)
                {
                    costume = new Material(finish);
                    costume.SetTexture("_BaseMap", Resources.Load<Texture2D>(path));
                    finish = costume;
                }
                body.sharedMaterial = skin.sharedMaterial = finish;
                face.Configure(skin, path + "Faces", false);
            }
            foreach (var collider in model.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
            foreach (var skin in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                skin.updateWhenOffscreen = true;
            // The hero prefab and the standalone FBXs have different axis corrections.
            Vector3 right = Bone("upper_arm.R").position - Bone("upper_arm.L").position;
            model.Rotate(Vector3.up, Vector3.SignedAngle(Vector3.ProjectOnPlane(right, Vector3.up),
                Vector3.right, Vector3.up), Space.World);
            Head = Bone("head");
            pelvis = Bone("pelvis");
            spine = Bone("spine");
            pelvisHome = root.InverseTransformPoint(pelvis.position);
            spineHome = spine.localRotation;
            headHome = Head.localRotation;
            for (int side = 0; side < 2; ++side)
            {
                string s = side == 0 ? ".L" : ".R";
                arms[side] = new Limb(Bone("upper_arm"+s), Bone("forearm"+s), Bone("hand"+s), root);
                legs[side] = new Limb(Bone("thigh"+s), Bone("shin"+s), Bone("foot"+s), root);
            }
            float band = id switch { 0 => .155f, 1 => .175f, 3 => .151f, _ => .161f };
            hat = art.Place(Hats[id], root, Head.position + new Vector3(0, band, -.024f));
            hat.localScale *= id == 2 ? .92f : id == 3 ? .99f : 1;
            pom = NewYearArt.Pom(hat);
            pomHome = pom.localPosition;
            hat.SetParent(Head, true);
            if (id == 0)
            {
                flyPull = art.Place("FlyPull",root,Vector3.zero);
                flyPull.gameObject.SetActive(false);
            }
            if (id >= 2)
            {
                var collar = art.Place(id == 2 ? "TinselArtist" : "TinselForeman", root, Bone("neck").position);
                if (id == 3) collar.localScale = new Vector3(.76f, .83f, .89f);
                collar.SetParent(Bone("chest"), true);
            }
            Transform Socket(bool left)
            {
                string suffix = left ? ".L" : ".R";
                var hand = Bone("hand" + suffix);
                var socket = CityPedestrianHandProps.FindSocket(hand, id switch
                {
                    2 or 3 => "ANCHOR_HandGripCentre" + suffix,
                    _ => "SOCKET_Grip" + suffix
                });
                if (socket) return socket;
                var centre = new GameObject("Palm centre").transform;
                centre.position = hand.position + (hand.position - hand.parent.position).normalized * .068f;
                centre.SetParent(hand, true);
                return centre;
            }
            palm = Socket(id is 0 or 3);
            free = Socket(id is 1 or 2);
            lips = CityPedestrianHandProps.FindSocket(Head,"SOCKET_Mouth") ?? Head;
            // The hero's cigarette socket is out in front of the painted lips.
            Vector3 mouth = lips == Head ? Head.position + new Vector3(0,.042f,.111f) :
                id == 0 ? lips.position - new Vector3(0,.0096f,.0395f) : lips.position;
            lipOffset = lips.InverseTransformPoint(mouth);
            if (id == 1)
            {
                // Keeper's sculpted lip seam is above the stock rig's mouth
                // socket. In bind pose the palm faces forward, fingers along the grip.
                float scale = DefaultNpcPopulation.TheaterKeeperHeightCm / 175f;
                kissLip = Head.InverseTransformVector(new Vector3(0,.09f,.094f)*scale);
                var wrist = arms[0].Tip;
                kissFrame = Quaternion.Inverse(Quaternion.LookRotation(free.position-wrist.position,
                    root.forward))*wrist.rotation;
                kissPad = wrist.InverseTransformPoint(free.position+root.forward*(.021f*scale));
                var cueWrist=arms[1].Tip;
                cueFrame=Quaternion.Inverse(Quaternion.LookRotation(palm.position-cueWrist.position,
                    root.forward))*cueWrist.rotation;
            }
            glass = art.Place("Glass", root, palm.position);
            glass.SetParent(palm, true);
            glass.localPosition = Vector3.zero;
            glass.gameObject.SetActive(false);
            if (id == 3)
            {
                cat = new NewYearFaust(root, art, HandFrame(arms[0].Tip, palm, Bone("ANCHOR_HandGripPalm.L")));
                waveFrame = HandFrame(arms[1].Tip, free, Bone("ANCHOR_HandGripPalm.R"));
            }
        }

        // Correct the open wrist using the authored grip plane, not FBX bone axes.
        private static Quaternion HandFrame(Transform wrist, Transform grip, Transform pad)
        {
            Vector3 normal = pad.position - grip.position;
            Vector3 fingers = Vector3.ProjectOnPlane(grip.position - wrist.position, normal);
            return Quaternion.Inverse(Quaternion.LookRotation(fingers, normal)) * wrist.rotation;
        }

        internal void Pose(NewYearCut cut, NewYearBlocking p, float time, float speaking,
            SpeechFaceSample sample, Transform lens)
        {
            if (root.gameObject.activeSelf==p.Hidden) root.gameObject.SetActive(!p.Hidden);
            if (p.Hidden)
            {
                cat?.Pose(cut,p,time);
                return;
            }
            root.SetPositionAndRotation(p.At, Quaternion.Euler(0,0,p.Roll)*Quaternion.Euler(0,p.Yaw,0));
            float phase = 2.5f*time + id*1.7f;
            float energy = p.Step == NewYearStep.Still ? 0 : p.Energy;
            float lift = (.5f+.5f*Cos(2*PI*p.Beat))*energy;
            if (energy>0) dance.Sample(p,keys);
            float lean = p.Join;
            float sip = p.Sip;
            var swing = Quaternion.identity;
            if (energy>0)
            {
                Vector3 forward = Vector3.Cross(keys[2],keys[1]);
                swing=Quaternion.Slerp(Quaternion.identity,Quaternion.LookRotation(forward,keys[1]),energy);
            }
            var hip = pelvisHome + new Vector3(.012f*Sin(phase*.52f),-.016f,.038f*lean);
            hip += keys[0]*energy;
            hip.y = Lerp(hip.y,.55f,p.Sit);
            pelvis.position = root.TransformPoint(hip);
            spine.localRotation = spineHome;
            Head.localRotation = headHome;
            var bend = Quaternion.Euler(2+10*lean+p.Bow+speaking*Sin(phase)*2-6*sip,
                p.Turn+3*Sin(phase),-1.5f*Sin(phase*.52f));
            spine.rotation = root.rotation * swing * bend * Quaternion.Inverse(root.rotation) * spine.rotation;
            Head.rotation = root.rotation * Quaternion.Euler(p.Nod+2.5f*Sin(phase*2)*speaking-4*p.Wave+5*lift-13*sip,
                p.Gaze+2*Sin(phase*.81f),2*Cos(phase)-6*p.Press+3*p.Blow)*Quaternion.Inverse(root.rotation)*Head.rotation;

            // A seated foot slides forward under the table. During a travelling
            // step lower the hip enough to keep the planted sole on the floor.
            float drop=0;
            for (int s=0; s<2; ++s)
            {
                var leg=legs[s];
                float sign=2*s-1;
                Vector3 position=leg.Home + Vector3.right*(sign*(id==3 ? .03f : .018f));
                var ankle=keys[5+4*s];
                position=Vector3.Lerp(position,new Vector3(ankle.x+sign*(id==3?.025f:0),
                    leg.Home.y+Max(0,ankle.y-.006f),ankle.z),energy);
                position.z+=.37f*p.Sit;
                position+=new Vector3(0,.32f,.24f)*p.Tuck;
                leg.Pitch=0;
                if (p.Step==NewYearStep.Moonwalk)
                {
                    leg.Pitch=NewYearDance.Toe(p.Beat,s)*(1-p.FromWeight);
                    var toe=new Vector3(0,-leg.Home.y,.185f);
                    position+=toe-Quaternion.Euler(leg.Pitch,0,0)*toe;
                }
                leg.Goal=root.TransformPoint(position);
                if (cut.Shot==NewYearShot.Early) leg.Goal+=NewYearBlocking.FootOffset(id,s,cut.Song);
                if (id==0 && cut.Shot==NewYearShot.Guests)
                    leg.Goal+=NewYearBarExit.FootOffset(cut.Seconds,s,position);
                drop=Max(drop,leg.Overreach(root.up));
            }
            pelvis.position-=root.up*Min(drop,.145f);
            if (glass.gameObject.activeSelf != p.Glass) glass.gameObject.SetActive(p.Glass);
            if (p.Glass) NewYearArt.Fill(glass,p.Fill);
            if (heroHands)
            {
                bool exit = cut.Shot == NewYearShot.Guests;
                if (flyPull.gameObject.activeSelf != exit) flyPull.gameObject.SetActive(exit);
                float fasten = exit ? NewYearBarExit.Fastening(cut.Seconds) : 0;
                if (exit)
                {
                    // Trace the sewn front of the work trousers below the shirt.
                    var seam = new Vector3(0, Lerp(-.031f,.052f,p.Zip), Lerp(.073f,.084f,p.Zip));
                    flyPull.SetPositionAndRotation(pelvis.position+root.rotation*seam,
                        root.rotation*Quaternion.Euler(-54*fasten,0,0));
                }
                float curl = exit ? fasten : p.Glass ? 1 : 0;
                float hold = exit ? Max(.86f*NewYearBarExit.Grip(cut.Seconds),.29f*fasten) : p.Pouring ? .79f : 0;
                var kind = exit ? NpcHandGripKind.Cartridge : NpcHandGripKind.Cylindrical;
                if (heroHands.LeftGripWeight != curl || heroHands.GetGripKind(true) != kind)
                    heroHands.SetGrip(true,curl,kind);
                if (heroHands.RightGripWeight != hold) heroHands.SetGrip(false,hold);
                heroHands.SurfaceCurl(true,.12f*p.Clutch);
                heroHands.SurfaceCurl(false,.12f*p.Clutch);
            }
            if (cat != null)
            {
                cat.Pose(cut,p,time);
                float cork = cut.Shot == NewYearShot.Take ? 1-cut.Ease(NewYearTiming.PopTime-.08f,NewYearTiming.PopTime+.16f) : 0;
                body.SetBlendShapeWeight(gripL, p.Glass || p.Bottle ? 100 : 0);
                body.SetBlendShapeWeight(gripR, p.Carrot ? 100 : 78*cork);
            }
            else if (body)
            {
                if (gripR>=0) body.SetBlendShapeWeight(gripR,p.Glass ? 100 : 0);
                if (gripL>=0) body.SetBlendShapeWeight(gripL,p.Tool ? 100*(1-cut.Ease(2.94f,3.16f)) : 0);
            }
            for (int s=0; s<2; ++s)
            {
                Vector3 knee=Vector3.Lerp(Vector3.forward,keys[6+4*s],energy);
                var shoe=root.rotation;
                if (legs[s].Pitch!=0) shoe*=Quaternion.Euler(legs[s].Pitch,0,0);
                legs[s].Solve(legs[s].Goal,root.rotation*knee,shoe,true);
                Arm(s,p,cut,lens,speaking,phase,energy);
            }

            pom.localPosition = pomHome + new Vector3(.011f*Sin(PI*p.Beat)*energy,.009f*lift,.004f*Sin(phase));
            var expression = SpeechFaceAnimation.Resolve(sample,Profiles[id],time+id*.6f);
            if (p.Clutch>0 && !sample.IsTyping)
                expression = new SpeechFacePose(SpeechMouthPose.Round,SpeechFaceExpression.Emphasis);
            if (p.Kiss>.9f && p.Blow<.96f)
                expression = new SpeechFacePose(SpeechMouthPose.Round,
                    p.Press>.87f ? SpeechFaceExpression.Blink :
                    p.Blow>.02f ? SpeechFaceExpression.Emphasis : SpeechFaceExpression.HalfBlink);
            bool deadpan=p.Step is NewYearStep.Automaton or NewYearStep.Moonwalk;
            if (sip>.75f || p.Bite>.78f || !deadpan && energy>.39f && Sin(2*PI*p.Beat)>-.4f)
                expression = new SpeechFacePose(sip>.75f || Cos(PI*p.Beat)<0 ? SpeechMouthPose.Round : SpeechMouthPose.Open,
                    SpeechFaceExpression.Emphasis);
            face.Apply(expression);
            heroFace?.Apply(expression);
            if (smile>=0) portrait.SetBlendShapeWeight(smile,Lerp(48+24*Sin(phase),80*p.Blow,p.Kiss));
        }

        private void Arm(int side, NewYearBlocking p, NewYearCut c, Transform lens, float speaking,
            float phase, float energy)
        {
            bool main=side==(id is 0 or 3 ? 0 : 1);
            Transform grip=main ? palm : free;
            var arm=arms[side];
            float sign=side*2-1;
            Vector3 shoulder=arm.Origin;
            Vector3 hint=root.rotation*new Vector3(sign*.59f,-.82f,-.38f);
            if (cat != null && p.Sit > 0 && main)
            {
                var hand=cat.StrokingHand;
                var stop=cat.Contact-hand*arm.Tip.InverseTransformDirection(grip.position-arm.Tip.position);
                arm.Solve(stop,hint,root.rotation);
                arm.Tip.rotation=hand;
                return;
            }
            Vector3 offset=new(sign*(id==3 ? .13f : .106f),-.524f,.076f);
            // The free hand settles beside the cat after the wave.
            Vector3 rest = cat != null ? new Vector3(.014f,-.339f,.18f) : new Vector3(sign*.01f,-.24f,.38f);
            offset=Vector3.Lerp(offset,rest,p.Sit);
            offset+=new Vector3(sign*.035f,.23f,.19f)*speaking*(.5f+.5f*Sin(phase*1.7f+side*2));
            offset=Vector3.Lerp(offset,keys[3+4*side]*arm.Length,energy);
            hint=Vector3.Lerp(hint,root.rotation*keys[4+4*side],energy);
            if (p.Balance>0)
            {
                float reach=p.Balance*(1-.66f*p.Tuck);
                offset=Vector3.Lerp(offset,new Vector3(.18f*sign,.14f+sign*.23f*Sin(phase*3),.42f),reach);
                hint=Vector3.Lerp(hint,root.rotation*new Vector3(sign*.65f,-.38f,-.16f),reach);
            }
            if(!main)
            {
                float height = cat != null && p.Sit > 0 ? .18f : .31f;
                offset=Vector3.Lerp(offset,new Vector3(sign*.15f+.1f*Sin(phase*3),height,.19f),p.Wave);
                offset=Vector3.Lerp(offset,new Vector3(sign*.027f,-.04f+.095f*Cos(phase*2.4f),.42f),p.Point);
            }
            Vector3 target=shoulder+root.rotation*offset;
            if (main && p.Cue>0)
            {
                float u=p.Sweep;
                float arc=4*u*(1-u);
                var goal=shoulder + lens.right*Lerp(-.19f,.19f,u)
                    + lens.up*Lerp(-.18f,.115f,u) - lens.forward*(.33f+.15f*arc);
                var elbow=-.57f*lens.right-.8f*lens.up-.18f*lens.forward;
                arm.Solve(Vector3.Lerp(target,goal,p.Cue),Vector3.Lerp(hint,elbow,p.Cue),root.rotation);
                var fingertips=lens.up+Lerp(-.49f,1.24f,u)*lens.right;
                var turn=Quaternion.LookRotation(fingertips,-lens.forward)*cueFrame;
                arm.Tip.rotation=Quaternion.Slerp(arm.Tip.rotation,turn,p.Cue);
                return;
            }
            if (!main && p.Kiss>0)
            {
                // Lift outside the chest. The slightly curled fingertips meet
                // the moving lips before the wrist rolls palm-up towards camera.
                var mouth = Head.TransformPoint(kissLip);
                var forward = Vector3.ProjectOnPlane(lens.position-mouth,root.up).normalized;
                var right = Vector3.Cross(root.up,forward);
                var fingers = (root.up+.34f*right).normalized;
                var touch = mouth-.145f*fingers+.024f*forward;
                var reach = shoulder+.92f*arm.Length*(lens.position-shoulder).normalized+.095f*root.up;
                // Sweep below the chin, then settle the wrist only once the
                // star is airborne. Keep the fingertips clear of the frames.
                float arc = 4*p.Blow*(1-p.Blow);
                float settle = c.Ease(c.Duration-.47f*NewYearTiming.Star,c.Duration-.06f);
                var goal = Vector3.Lerp(touch,reach,p.Blow)-arc*(.043f*root.up+.026f*right)
                    -settle*(.15f*root.up+.065f*forward);
                var approach = Vector3.Lerp(target,goal,p.Kiss)+.74f*p.Kiss*(1-p.Kiss)*forward;
                var elbow = -.42f*right-.95f*root.up+.62f*forward;
                arm.Solve(approach,Vector3.Lerp(hint,elbow,p.Kiss),root.rotation);
                var turn = Quaternion.Slerp(Quaternion.LookRotation(fingers,-forward),
                    Quaternion.LookRotation(forward+(.29f-.43f*settle)*root.up,root.up),p.Blow*(2-p.Blow));
                arm.Tip.rotation=Quaternion.Slerp(arm.Tip.rotation,turn*kissFrame,p.Kiss);
                return;
            }
            if (id==0 && c.Shot==NewYearShot.Guests)
            {
                // Swing the free wrist opposite the stepping foot.
                target-=root.forward*(.104f*sign*Cos(PI*p.Beat));
                float handle=main ? 0 : NewYearBarExit.Grip(c.Seconds);
                float close=NewYearBarExit.Fastening(c.Seconds);
                if (handle>0 || close>0)
                {
                    Pose contact;
                    if (handle>0)
                    {
                        Vector3 point=NewYearBarExit.Handle(c.Seconds);
                        Vector3 handleAxis=NewYearBarExit.Door(c.Seconds)*Vector3.right;
                        contact=rightHand.ResolveCylinderPose(point,handleAxis,point-shoulder);
                    }
                    else if (main)
                    {
                        // The existing left pinch meets 32 mm past the grip
                        // centre and 30 mm towards the thumb.
                        Vector3 distal=root.rotation*new Vector3(.48f,-.88f,0).normalized;
                        Vector3 axis=Vector3.Cross(root.forward,distal);
                        Vector3 tab=flyPull.position-flyPull.up*.012f+flyPull.forward*.005f;
                        contact=openHand.ResolveCylinderPose(tab-.032f*distal-.030f*axis,axis,-root.forward);
                    }
                    else
                    {
                        // Brace the waistband with the other hand.
                        var brace=rightHand.ResolveHandRotation(-root.forward,-root.right-.36f*root.up);
                        var belt=pelvis.position+root.rotation*new Vector3(.092f,.124f,.128f);
                        contact=new Pose(rightHand.ResolveHandPosition(belt,brace),brace);
                    }
                    float weight=Max(handle,close);
                    var reach=Vector3.Lerp(target,contact.position,weight)+root.forward*(.29f*weight*(1-weight));
                    var elbow=Vector3.Lerp(new Vector3(sign*.86f,-.40f,.08f),
                        new Vector3(sign*.12f,-.5f,-.82f),handle);
                    arm.Solve(reach,Vector3.Lerp(hint,root.rotation*elbow,weight),root.rotation);
                    arm.Tip.rotation=Quaternion.Slerp(arm.Tip.rotation,contact.rotation,weight);
                    return;
                }
            }
            if (p.Clutch>0)
            {
                // The fleece band moves with the skull, including the turn
                // towards Sania. Keep the fingers forward of the bobble.
                var frame = side==0 ? openHand : rightHand;
                Vector3 outward = hat.right*sign;
                Vector3 normal = -(outward+.37f*hat.forward).normalized;
                var rotation = frame.ResolveHandRotation(normal,hat.up-.14f*hat.forward);
                var temple = hat.position + outward*.116f + hat.forward*.069f;
                var centre = temple-normal*(side==0 ? leftPad : rightPad);
                var goal = frame.ResolveHandPosition(centre,rotation);
                float weight = p.Clutch;
                float arc = 4*weight*(1-weight);
                var raised = Vector3.Lerp(target,goal,weight)+arc*(.11f*outward+.11f*root.forward);
                var elbow = root.rotation*new Vector3(sign*.86f,-.3f,.62f);
                arm.Solve(raised,Vector3.Lerp(hint,elbow,weight),root.rotation);
                arm.Tip.rotation=Quaternion.Slerp(arm.Tip.rotation,rotation,weight);
                return;
            }
            if(p.Clap>0)
                target=Vector3.Lerp(target,root.TransformPoint(new Vector3(sign*(.052f+.073f*Abs(Cos(p.Beat*PI))),
                    1.35f,.34f)),p.Clap);
            bool hold=false;
            if(main && p.Glass)
            {
                Vector3 cluster=new(id is 0 or 3 ? -.046f : .046f,1.255f,id<2 ? .046f : -.046f);
                var home=shoulder+root.rotation*new Vector3(0,-.22f+.09f*speaking,.39f);
                home+=root.rotation*new Vector3(0,.154f,.15f)*p.OfferGlass;
                if(p.Pouring) home=new Vector3(.103f,1.162f,-.79f);
                glass.rotation=root.rotation*Quaternion.Euler(-46*p.Sip,0,0);
                Vector3 drink=Lips+glass.forward*.046f-glass.up*.14f;
                target=Vector3.Lerp(Vector3.Lerp(home,cluster,p.Join),drink,p.Sip);
                hold=true;
            }
            if(p.Bottle && main!=p.Pouring)
            {
                target=p.Pouring ? NewYearDrinks.ServingHand(c) : shoulder+root.rotation*new Vector3(.21f,-.245f,.38f);
                if (c.Shot==NewYearShot.Take)
                {
                    float pop=NewYearTiming.PopTime;
                    target+=new Vector3(.043f,-.082f,.06f)*c.Hold(pop,pop+.135f,pop+.18f,pop+.59f);
                }
                hold=true;
            }
            if(!main && c.Shot==NewYearShot.Take && id==3)
            {
                float pop=NewYearTiming.PopTime;
                var tip=Grip+NewYearDrinks.OpeningTilt*Vector3.up*.217f;
                float lift=c.Hold(pop-.14f,pop+.07f,pop+.15f,pop+.62f);
                target=Vector3.Lerp(tip,target,c.Ease(pop-.1f,pop+.59f))+new Vector3(-.32f,.19f,-.035f)*lift;
                hold=true;
            }
            if(!main && p.Carrot)
            {
                target=Vector3.Lerp(shoulder+root.rotation*new Vector3(.06f,-.25f,.38f),
                    Lips-Vector3.forward*.104f,p.Bite);
                hold=true;
            }
            if(!main && p.Tool)
            {
                target=Vector3.Lerp(NewYearDrinks.Brush(c),target,c.Ease(3.04f,4.32f));
                hold=true;
            }
            if (!main && id==2 && c.Shot==NewYearShot.Shuffle)
            {
                float t=c.Song-NewYearWorkshop.Bump;
                float touch=NewYearCut.Smooth(-.29f,0,t)-NewYearCut.Smooth(.12f,.38f,t);
                if (touch>0)
                {
                    var edge=NewYearWorkshop.Contact(c.Song);
                    var reach=(edge-shoulder).normalized;
                    var stop=edge-reach*Vector3.Distance(arm.Tip.position,grip.position);
                    var elbow=root.rotation*new Vector3(-.56f,-.22f,-.38f);
                    arm.Solve(Vector3.Lerp(target,stop,touch),Vector3.Lerp(hint,elbow,touch),root.rotation);
                    var turn=Quaternion.FromToRotation(grip.position-arm.Tip.position,reach);
                    arm.Tip.rotation=Quaternion.Slerp(Quaternion.identity,turn,touch)*arm.Tip.rotation;
                    return;
                }
            }
            if (p.Cover && main && p.Reach > 0)
            {
                // An open palm stops parallel to the image plane. A grip target
                // would point the fingers through the lens as the wrist turns.
                Vector3 fingers = lens.up - .72f * lens.right;
                Quaternion rotation = openHand.ResolveHandRotation(-lens.forward, fingers);
                Vector3 centre = lens.TransformPoint(new Vector3(.013f, -.015f, .158f));
                Vector3 stop = openHand.ResolveHandPosition(centre, rotation);
                arm.Solve(Vector3.Lerp(target, stop, p.Reach), hint, root.rotation);
                arm.Tip.rotation = Quaternion.Slerp(arm.Tip.rotation, rotation,
                    SmoothStep(0, 1, p.Reach * 1.5f));
                return;
            }
            float dialRoll=0;
            if(p.Reach>0 && (main || !p.Cover && !p.SelfieGrip))
            {
                float spread=p.SelfieGrip ? -.321f : -sign*.127f;
                var contact=new Vector3(spread,p.SelfieGrip ? -.28f : -.014f,.1f);
                if(c.Shot==NewYearShot.Take && !main)
                {
                    // Trace the rim at frame right, then lift the same hand to REC.
                    const float key=NewYearTiming.RecordKey;
                    float press=c.Hold(key-.14f,key,key+.05f,key+.29f);
                    contact=new Vector3(.095f-.033f*press,.072f-.041f*press,.157f-.038f*press);
                    float ring=1-c.Ease(NewYearTiming.Setup-.04f,key-.14f);
                    float angle=Lerp(-.51f,.55f,NewYearTiming.FocusRing(c.Seconds));
                    var rim=new Vector3(.087f*Cos(angle),.087f*Sin(angle),.171f);
                    contact=Vector3.Lerp(contact,rim,ring);
                    dialRoll=-Rad2Deg*angle*ring;
                }
                target=Vector3.Lerp(target,lens.TransformPoint(contact),p.Reach);
                hold=true;
            }
            if (!hold)
            {
                arm.Solve(target,hint,root.rotation);
                if (cat != null && p.Sit > 0 && !main && p.Wave > 0)
                {
                    Vector3 fingers = lens.up + .29f*Sin(phase*3)*lens.right;
                    var raised = Quaternion.LookRotation(fingers,-lens.forward)*waveFrame;
                    arm.Tip.rotation = Quaternion.Slerp(arm.Tip.rotation, raised, p.Wave);
                }
                return;
            }
            Vector3 along=Vector3.ProjectOnPlane(target-shoulder,root.up).normalized;
            var wrist=target-along*Vector3.Distance(arm.Tip.position,grip.position);
            arm.Solve(wrist,hint,root.rotation);
            arm.Point(grip,along);
            if (dialRoll!=0) arm.Tip.rotation=Quaternion.AngleAxis(dialRoll,along)*arm.Tip.rotation;
            if (heroHands && (p.Pouring || main && p.Glass))
            {
                // Roll about the wrist-to-grip axis, preserving the solved centre.
                Vector3 axis=Vector3.ProjectOnPlane(heroHands.CylinderAxis(main),along);
                Vector3 wanted=main ? root.rotation*Quaternion.Euler(-46*p.Sip,0,0)*Vector3.up :
                    Quaternion.Euler(0,0,-104*c.Hold(.32f,1.85f,5.76f,7.41f))*Vector3.up;
                float twist=Vector3.SignedAngle(axis, Vector3.ProjectOnPlane(wanted,along),along);
                if (Abs(twist)>90) twist-=Sign(twist)*180;
                arm.Tip.rotation=Quaternion.AngleAxis(twist,along)*arm.Tip.rotation;
            }
            if(main && p.Glass) glass.rotation=root.rotation*Quaternion.Euler(-46*p.Sip,0,0);
        }

        private sealed class Limb
        {
            private readonly Transform upper, lower, tip;
            private readonly Quaternion a,b,c,planted;
            internal readonly Vector3 Home;
            internal readonly float Length;
            internal Vector3 Goal;
            internal float Pitch;
            internal Vector3 Origin => upper.position;
            internal Transform Tip => tip;

            internal Limb(Transform upper, Transform lower, Transform tip, Transform root)
            {
                this.upper=upper;
                this.lower=lower;
                this.tip=tip;
                a=upper.localRotation;
                b=lower.localRotation;
                c=tip.localRotation;
                planted=tip.rotation;
                Home=root.InverseTransformPoint(tip.position);
                Length=Vector3.Distance(upper.position,lower.position)+Vector3.Distance(lower.position,tip.position);
            }

            internal float Overreach(Vector3 up)
            {
                var gap=Origin-Goal;
                float height=Vector3.Dot(gap,up);
                return height-Sqrt(Max(0,Length*Length-gap.sqrMagnitude+height*height));
            }

            internal void Solve(Vector3 target, Vector3 bend, Quaternion rotation,bool foot=false)
            {
                upper.localRotation=a;
                lower.localRotation=b;
                tip.localRotation=c;
                LimbTwoBoneIk.Solve(upper,lower,tip,target,rotation*planted,upper.position+bend,1,.9999f,foot);
            }

            internal void Point(Transform grip, Vector3 direction) =>
                tip.rotation=Quaternion.FromToRotation(grip.position-tip.position,direction)*tip.rotation;
        }

        public void Dispose()
        {
            face.Clear();
            if (costume) Object.Destroy(costume);
        }
    }
}
