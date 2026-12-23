using System;
using UnityEngine;
using static BarPromenade.TheaterEnding;
using static BarPromenade.CityPedestrianHandProps;

namespace BarPromenade
{
    // Both actors share one blocking clock and one moving palm contact.
    internal sealed class TheaterDuet
    {
        private readonly TheaterKeeper keeper;
        private readonly VillageResidentPresentation artist;
        private readonly NpcSpeechBubbleView speech;
        private readonly SpeechFaceAtlasPresenter face = new();
        private readonly SkinnedMeshRenderer body;
        private readonly Transform pelvis, keeperPelvis, spine, artistHand, keeperHand, freeHand;
        private readonly Transform breaker;
        private readonly Foot[] feet;
        private readonly float switchX;
        private readonly AudioSource effects;
        private readonly AudioClip exhale, click;
        private readonly Quaternion rightPalm, leftPalm, raised;
        private readonly int grip;
        private readonly Vector3 home;
        private float step, last, heldTime;
        private bool artistStep;
        private int faceCell = -1, lastStep;
        private const float Approach = 1.05f, Arrive = 7.7f, Depart = Arrive + 8;
        private const float ReturnSpeed = 1.12f, Stop = Depart + (9.95f-.49f)/ReturnSpeed;
        private const float Sigh = 3.16f, Cut = 5.16f;
        private const float Shift = .74f, SideStep = .31f, Through = Shift+4*SideStep;
        private const float Reply = 4.12f, Join = 6.23f;
        internal VillageResidentPresentation Artist => artist;
        internal bool Joined { get; private set; }
        internal Transform BreakerGrip { get; }
        internal float PowerCutAt { get; private set; } = -1;
        internal bool Exited { get; private set; }

        internal TheaterDuet(TheaterKeeper resident, AudioSource house = null)
        {
            keeper = resident;
            // The camera is farther from the entrance than the world voice range.
            effects = house;
            if (effects)
            {
                var audio = RetroAudioService.EnsureInstalled();
                exhale = audio.GetClip(RetroSfxId.HomeBedExhale);
                click = Resources.Load<AudioClip>("City/Theater/MainBreaker");
            }
            breaker = FindSocket(keeper.transform.parent,"HouseBreaker");
            raised = breaker.rotation;
            BreakerGrip = FindSocket(breaker,"BreakerGrip");
            speech = keeper.ClosingSpeech;
            speech.UseManualClock = true;
            home = keeper.transform.position;
            var host = new GameObject("Гравёрша");
            host.transform.SetParent(keeper.transform.parent,false);
            host.transform.position = Vector3.Scale(home,new Vector3(-1,1,1));

            // The workshop's Artist is an ordinary action-compatible rig. Bind only
            // the body and face here, without the bench, machine or ambient timer.
            const string path = CemeteryEngraver.Art;
            var model = UnityEngine.Object.Instantiate(Resources.Load<GameObject>(path),host.transform,false).transform;
            model.localRotation = Quaternion.Euler(0,180,0);
            model.localScale = Vector3.one * (1.60f/1.754f);
            Transform Bone(string id) => FindSocket(model,id);
            body = Bone("ArtistBody").GetComponent<SkinnedMeshRenderer>();
            var skin = Bone("GEO_FaceSurface").GetComponent<SkinnedMeshRenderer>();
            body.sharedMaterial = skin.sharedMaterial = Resources.Load<Material>(path);
            if (!face.Configure(skin,path+"Faces",false)) throw new InvalidOperationException("Engraver face atlas");
            grip = body.sharedMesh.GetBlendShapeIndex("GripR");
            artistHand = Bone("hand.R");
            freeHand = Bone("hand.L");
            Quaternion Palm(Transform hand,string side)
            {
                var normal = Bone("ANCHOR_HandGripPalm."+side).position - Bone("ANCHOR_HandGripCentre."+side).position;
                return Quaternion.Inverse(Quaternion.LookRotation(hand.up,normal))*hand.rotation;
            }
            rightPalm = Palm(artistHand,"R");
            leftPalm = Palm(freeHand,"L");
            keeperHand = FindSocket(keeper.Actor.ModelRoot,"hand.L");
            keeperPelvis = FindSocket(keeper.Actor.ModelRoot,"pelvis");
            pelvis = Bone("pelvis");
            spine = Bone("spine");
            var clips = new AnimationClip[Enum.GetValues(typeof(VillageResidentAction)).Length];
            for (int i=0; i<clips.Length; i++) clips[i] = keeper.Actor.GetClip((VillageResidentAction)i);
            artist = host.AddComponent<VillageResidentPresentation>();
            artist.ConfigureAuthoredActor(CemeteryEngraver.Role,model.GetComponent<Animator>(),model,
                Bone("ANCHOR_HandGripCentre.R"),Bone("ANCHOR_HandGripCentre.L"),Bone("head"),
                clips,Array.Empty<Renderer>(),Array.Empty<Color>(),null,null,null);
            speech.DeclareSpeaker(new NpcSpeaker(artist,artist.Head,CemeteryEngraver.Role,
                NpcEarshotProfile.Conversation,RussianVocalizerGender.Female));
            switchX = breaker.position.x+.72f;
            Advance(0,0,-1);
            feet = new[] { new Foot(keeper.Actor,false,true),new Foot(keeper.Actor,false,false),
                new Foot(artist,true,true),new Foot(artist,true,false) };
        }

        internal void Advance(float dt, float time, float t)
        {
            if (Exited) return;
            // Use the same scene clock for both subtitles and blocking. Only the
            // actors wait for a slowed voice. The speech view must keep advancing.
            speech.AdvanceTo(time);
            t -= heldTime;
            if ((t >= Arrive + Reply && last < Reply && speech.IsShowing(keeper)) ||
                (t >= Arrive + Join && last < Join && speech.IsShowing(artist)))
            {
                heldTime += dt;
                t -= dt;
            }
            float rest = 1-Ease(.3f,Approach,t);
            float close = Mathf.Clamp01((t-Approach)/1.48f);
            float walk = Mathf.Clamp01((t-Approach-1.48f)/(Arrive-Approach-1.48f));
            float at = t-Arrive;
            float glance = Ease(1.4f,2.32f,at);
            float answer = Ease(2.45f,3.35f,at);
            float turn = Ease(6.15f,7.04f,at);
            float leave = Ease(7.21f,8,at);
            float lift = Ease(.15f,.78f,at)*(1-Ease(1.12f,1.73f,at));
            float grin = Ease(1.1f,1.95f,at)*(1-Ease(5.6f,6.4f,at));
            float speed = t >= Approach && t < Arrive ? 1.16f : 0;
            var centre = new Vector3(0,0,Mathf.Lerp(home.z,4.02f,close)+5.93f*walk);
            var separation = Vector3.right * Mathf.Lerp(-home.x,.373f,close);
            float approachYaw = 78 * Ease(.65f,1.25f,t)*(1-Ease(1.99f,2.63f,t));
            float keeperYaw = Mathf.Lerp(Mathf.Lerp(approachYaw,43,glance),90,turn);
            float artistYaw = Mathf.Lerp(Mathf.Lerp(approachYaw,43,answer),90,turn);
            float distance = 0;
            float pause = t-Stop;
            float after = pause-Cut;
            float hold = Ease(.48f,1.31f,pause)*(1-Ease(.16f,.72f,after));
            float back = Ease(1.38f,2.35f,pause)*(1-Ease(3.77f,4.58f,pause));
            keeperYaw = Mathf.Lerp(keeperYaw,180,leave);
            artistYaw = Mathf.Lerp(-artistYaw,-180,leave);
            if (t >= Depart)
            {
                // Keep to the aisle until both shoulders clear the open portal.
                // Step back in line with the double doors before crossing the sill.
                float shift = Mathf.Clamp((after-Shift)/SideStep,0,4);
                float outside = Mathf.Clamp01((after-Through)/2.12f);
                distance = Mathf.Min(t-Depart,Stop-Depart)*ReturnSpeed + 2.42f*outside;
                float into = Ease(-2,0,pause);
                float across = .5f*(Ease(0,2,shift)+Ease(2,4,shift));
                centre = new Vector3(switchX*(into-across),0,9.95f-distance);
                speed = pause < 0 || after >= Through ? ReturnSpeed : 0;
                float towardDoor = Ease(-.1f,1,shift)*(1-Ease(3,4,shift));
                keeperYaw += 28*into*(1-Ease(.24f,1.12f,after)) + 12*back - 29*towardDoor;
                artistYaw += 20*into*(1-Ease(.2f,1.1f,after)) - 23*towardDoor
                    + 24*Ease(-.51f,.64f,pause)*(1-Ease(.1f,.79f,after));
                Exited = outside >= 1;
            }
            Place(keeper.transform,centre-separation,keeperYaw);
            Place(artist.transform,centre+separation,artistYaw);
            if (Exited)
            {
                keeper.gameObject.SetActive(false);
                artist.gameObject.SetActive(false);
                return;
            }

            if (last < 2 && at >= 2)
                Speak(keeper,"theater.encore",time,1.9f);
            if (last < Reply && at >= Reply)
                Speak(artist,"encore.engraver",time,2.2f);
            if (effects && last < Stop-Arrive+Sigh && pause >= Sigh) effects.PlayOneShot(exhale,.17f);
            if (hold > 0 || after >= 0)
                breaker.rotation = Quaternion.AngleAxis(140*Ease(-.52f,0,after),Vector3.right)*raised;
            if (PowerCutAt < 0 && after >= 0)
            {
                PowerCutAt = time-after;
                if (effects) effects.PlayOneShot(click,.84f);
            }
            last = at;
            keeper.PerformEnding(dt,rest,speed,lift,grin);
            artist.ApplyLocomotion(speed,false,time+.37f);
            if (pause > -2.4f && after < Through+.36f)
            {
                float weight = Ease(-2.4f,-2,pause)*(1-Ease(Through,Through+.36f,after));
                float pace = 6+Mathf.Min(pause,0)/.4f+Mathf.Clamp((after-Shift)/SideStep,0,4);
                // Lower the hips only as far as the longer reach needs, before
                // solving either knee. The two rigs have different leg lengths.
                for (int i=0;i<feet.Length;i+=2)
                {
                    var hips = i == 0 ? keeperPelvis : pelvis;
                    float drop = Mathf.Max(feet[i].Plant(pace,switchX),feet[i+1].Plant(pace,switchX));
                    hips.position += (Vector3.down*drop + Vector3.left*(.025f*Mathf.Sin(Mathf.PI*pace)))*weight;
                    feet[i].Solve(weight);
                    feet[i+1].Solve(weight);
                }
            }
            if (hold > 0)
            {
                float breath = Ease(2.5f,Sigh,pause)*(1-Ease(Sigh,4.34f,pause));
                keeper.WorkBreaker(BreakerGrip.position,hold,back,breath);
                artist.Head.rotation = Quaternion.AngleAxis(31*hold,Vector3.up)*artist.Head.rotation;
            }
            if (rest > 0)
            {
                spine.rotation = Quaternion.Euler(0,-9*rest,7*rest)*spine.rotation;
                artist.Head.rotation = Quaternion.Euler(0,-6*rest,-12*rest)*artist.Head.rotation;
            }
            float folded = 1-Ease(5.36f,6.34f,at);
            if (folded > 0)
            {
                // Stack the forearms at different heights. Turn the palms against
                // the opposite sleeves, with the lower fingers tucked at the elbow.
                Vector3 across = artist.transform.right;
                Vector3 front = artist.transform.forward;
                Vector3 lower = pelvis.position+Vector3.up*.303f+front*.151f;
                Vector3 upper = lower+Vector3.up*.119f+front*.012f;
                artist.ApplyHandContacts(upper-across*.147f,lower+across*.149f,
                    Quaternion.LookRotation(-across+Vector3.up*.46f-front*.22f,-front)*rightPalm,
                    Quaternion.LookRotation(across+Vector3.up*.11f-front*.24f,-front)*leftPalm,folded);
            }
            float look = Ease(-.42f,.3f,at)*(1-turn);
            keeper.Actor.Head.rotation = Quaternion.AngleAxis(10*look,keeper.transform.right)*Quaternion.Euler(0,43*glance*look,-6*grin)*keeper.Actor.Head.rotation;
            artist.Head.rotation = Quaternion.AngleAxis((8-16*answer)*look,artist.transform.right)*Quaternion.Euler(0,-43*answer*look,4*answer*look)*artist.Head.rotation;
            var pose = speech.TryGetSpeechFaceSample(artist,out var sample)
                ? SpeechFaceAnimation.Resolve(sample,SpeechFaceProfile.CanneryWoman,time)
                : SpeechFaceAnimation.ResolveListening(SpeechFaceProfile.CanneryWoman,time);
            if (faceCell != pose.AtlasCell && face.Apply(pose)) faceCell = pose.AtlasCell;

            float reach = Ease(Join,6.99f,at);
            float take = Ease(6.54f,7.16f,at);
            if (reach > 0)
            {
                var hand = centre+Vector3.up*(1.01f-.09f*leave+.018f*Mathf.Sin(distance*5))
                    + Vector3.back*Mathf.Lerp(-.10f,.074f+.054f*Mathf.Sin(distance*5),leave);
                var gap = separation.normalized*.014f;
                var inward = separation.normalized*Mathf.Lerp(1,.46f,leave);
                var down = Vector3.down*Mathf.Lerp(.45f,1,leave);
                keeper.Actor.ApplyHandContacts(null,hand-gap,null,
                    Aim(keeperHand,keeper.Actor.LeftGrip,inward+down),reach);
                artist.ApplyHandContacts(hand+gap,null,
                    Aim(artistHand,artist.RightGrip,-inward+down),null,take);
                body.SetBlendShapeWeight(grip,48*take);
                Joined = take >= 1;
            }
            if (pause > -2.4f && after < Through+.1f)
            {
                float beat = 6+Mathf.Min(pause,0)/.4f+Mathf.Max(after-Shift,0)/SideStep;
                int strike = Mathf.FloorToInt(beat);
                if (strike > lastStep)
                {
                    lastStep = strike;
                    RetroAudio.PlayAt(RetroSfxId.FootstepTile,keeper.transform.position,.39f);
                }
            }
            else if (speed > 0 && (step -= dt) <= 0)
            {
                RetroAudio.PlayAt(RetroSfxId.FootstepWood,
                    artistStep ? artist.transform.position : keeper.transform.position,.39f);
                step = artistStep ? .28f : .21f;
                artistStep = !artistStep;
            }
        }

        // Footprints stay in world space as the shared centre moves. Six strides
        // approach the wall, then two lead-and-close steps return to the doors.
        private sealed class Foot
        {
            private readonly Transform thigh, shin, ankle;
            private readonly Quaternion sole;
            private readonly bool left, artist;
            private readonly float height, reach;
            private Vector3 target;
            private Quaternion rotation;

            internal Foot(VillageResidentPresentation actor, bool engraver, bool isLeft)
            {
                artist = engraver;
                left = isLeft;
                string suffix = left ? ".L" : ".R";
                thigh = FindSocket(actor.ModelRoot,"thigh"+suffix);
                shin = FindSocket(actor.ModelRoot,"shin"+suffix);
                ankle = FindSocket(actor.ModelRoot,"foot"+suffix);
                sole = Quaternion.Inverse(actor.transform.rotation)*ankle.rotation;
                height = Mathf.Clamp(ankle.position.y,.079f,.103f);
                reach = .994f*(Vector3.Distance(thigh.position,shin.position)+Vector3.Distance(shin.position,ankle.position));
            }

            internal float Plant(float pace,float switchX)
            {
                // The left foot leads towards screen left. The trailing foot
                // stays planted until the other sole has reached the tile.
                int offset = left ? 0 : 1;
                int from = 2*Mathf.FloorToInt((pace-offset)*.5f)+offset;
                float swing = Ease(.02f,.98f,pace-from);
                var start = Print(from-2,switchX,out var facing);
                var end = Print(from,switchX,out var next);
                rotation = Quaternion.Slerp(facing,next,swing);
                target = Vector3.Lerp(start,end,swing);
                target.y = height + (from < 6 ? .092f : .073f)*Mathf.Sin(Mathf.PI*swing);
                Vector3 d = thigh.position-target;
                return Mathf.Max(0,d.y-Mathf.Sqrt(Mathf.Max(0,reach*reach-d.x*d.x-d.z*d.z)));
            }

            internal void Solve(float weight)
            {
                LimbTwoBoneIk.Solve(thigh,shin,ankle,target,rotation*sole,
                    thigh.position+rotation*Vector3.forward,weight,.999f,true);
            }

            private Vector3 Print(int stride,float switchX,out Quaternion rotation)
            {
                float z = .49f + Mathf.Max(0,4.5f-stride)*.4f*ReturnSpeed;
                if (stride == 4) z = .59f;
                float into = Ease(2.73f,.49f,z);
                float across = Mathf.Clamp01((stride/2-2)*.5f);
                float yaw = stride < 6 ? (artist ? 20 : 28)*into : stride < 8 ? -24 : 0;
                rotation = Quaternion.Euler(0,180+yaw,0);
                return new Vector3(switchX*(into-across)+(artist ? .373f : -.373f),0,z)
                    + rotation*Vector3.right*(left ? -.105f : .105f);
            }
        }

        private void Speak(UnityEngine.Object actor, string key, float time, float window)
        {
            // Authored subtitle slots include the voice service's preparation reserve.
            float rate = Mathf.Max(IntoxicationPerceptionRules.MinimumPlaybackRate,
                GameTimeScaleRuntime.PerceptionPlaybackRate);
            float reserve = NpcSpeechVoice.SynthesisWindowReserveSeconds;
            speech.ShowAt(actor,LocalizationService.Get(key),time,reserve+(window-reserve)/rate);
        }

        private static Quaternion Aim(Transform wrist, Transform palm, Vector3 direction) =>
            Quaternion.FromToRotation(palm.position-wrist.position,direction)*wrist.rotation;

        private static void Place(Transform actor, Vector3 point, float yaw) =>
            actor.SetPositionAndRotation(point,Quaternion.Euler(0,yaw,0));
    }
}
