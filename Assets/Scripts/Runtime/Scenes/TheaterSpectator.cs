using UnityEngine;
using static BarPromenade.TheaterEnding;

namespace BarPromenade
{
    // Two banks of four seats per row. Each bank empties from the aisle outwards.
    internal sealed class TheaterSpectator
    {
        private readonly VillageResidentPresentation actor;
        private readonly Transform root, pelvis, spine, right, left, bouquet;
        // Isolated strikes in the recording, before the rest of the house joins.
        private static readonly float[] First = { 4.37f,6.05f,7.46f,8.54f,9.44f,10.16f,10.78f,11.24f };
        private static readonly float[] Answer = { 8.09f,9.68f,10.57f,11.12f,11.63f };
        private static readonly float[] Last = { 27.85f,28.27f,28.81f,29.44f,29.91f };
        internal bool Clapping { get; private set; }
        private readonly Transform[] legs = new Transform[6];
        private readonly Quaternion[] ankles = new Quaternion[2];
        private readonly NpcSpeechBubbleView speech;
        private readonly KioskVisitorFace face;
        private readonly Vector3 seat, aisle, outside, origin;
        private readonly float toAisle;
        private readonly int index, side;
        private readonly float phase, start, rise, stop, leave;
        private float step;
        internal Vector3 Position => root.position;
        private bool gone;

        internal TheaterSpectator(Transform parent, int i, NpcSpeechBubbleView calls, Transform flowers)
        {
            index = i;
            bouquet = flowers;
            int row = i/8, column = i%4;
            side = i%8 < 4 ? -1 : 1;
            phase = i*2.39996f;
            seat = new Vector3(side*(1.47f+.85f*column),.5125f,4.996f+1.85f*row);
            root = new GameObject(DefaultNpcPopulation.TheaterGuest(i)).transform;
            root.SetParent(parent,false);
            origin = root.position = new Vector3(seat.x,0,seat.z+.61f);
            aisle = new Vector3(side*.42f,0,seat.z+.84f);
            toAisle = Vector3.Distance(origin, aisle)/1.18f;
            outside = new Vector3(side*.42f,0,-1.93f);
            actor = DefaultNpcFactory.CreateForCharacter(root,root.name,initializeLocomotion:false);
            CityPortCrew.AlignWorkerModelWithPlacement(actor);
            Transform Bone(string name) => CityPedestrianHandProps.FindSocket(actor.ModelRoot,name);
            pelvis = Bone("pelvis");
            spine = Bone("spine");
            right = Bone("hand.R");
            left = Bone("hand.L");
            for (int foot = 0; foot < 2; foot++)
            {
                string suffix = foot == 0 ? ".L" : ".R";
                legs[3*foot] = Bone("thigh"+suffix);
                legs[3*foot+1] = Bone("shin"+suffix);
                legs[3*foot+2] = Bone("foot"+suffix);
                ankles[foot] = legs[3*foot+2].rotation;
            }
            face = new KioskVisitorFace(actor);
            if (i is 4 or 11 or 17)
            {
                speech = calls;
                calls.DeclareSpeaker(new NpcSpeaker(actor,actor.Head,root.name,NpcEarshotProfile.Shout,
                    DefaultNpcPopulation.TheaterGuestFemale(i) ? RussianVocalizerGender.Female : RussianVocalizerGender.Male));
            }
            start = i == 4 ? First[0] : i == 11 ? Answer[0] : 10.79f + (i*13%23)*.19f;
            rise = bouquet ? 17 : i == 17 ? 12.15f : 12.85f + (i*7%24)*.19f;
            // At the aisle, allow one full stride between consecutive people.
            leave = 23.65f + row*2.53f + column*.24f + (side>0 ? .38f : 0) + .07f*Mathf.Sin(phase);
            stop = i == 23 ? Last[^1]+.03f : leave-.88f-(i*11%17)*.139f;
            if (i == 23) leave = stop+.85f;
            Advance(0,0);
        }

        internal bool Call(string key,float time,float window) =>
            speech.ShowAt(actor,LocalizationService.Get(key),time,window);

        private float Spread(float time,float sway)
        {
            var strikes = index == 4 ? First : index == 11 ? Answer : null;
            if (index == 23 && time > 27.6f) strikes = Last;
            if (strikes != null && time <= strikes[^1])
            {
                if (time < strikes[0]) return Ease(strikes[0],strikes[0]-.27f,time);
                for (int i=1;i<strikes.Length;i++)
                    if (time <= strikes[i])
                        return Mathf.Sin(Mathf.PI*Mathf.InverseLerp(strikes[i-1],strikes[i],time));
            }
            float beat = (time-(strikes == null ? start : strikes[^1]))*(2.61f+.113f*(index%8));
            return Mathf.Abs(Mathf.Sin(Mathf.PI*(beat+.095f*sway)));
        }

        internal bool Advance(float time, float dt)
        {
            Clapping = false;
            if (gone) return false;
            if (time >= leave) return Walk(time,dt);
            float sitting = 1-Ease(rise,rise+1.32f,time);
            float clap = bouquet ? 0 : Ease(start-.56f,start,time)*(1-Ease(stop,stop+.8f,time));
            Clapping = clap > .5f;
            float surprise = Ease(.08f,.56f+.09f*(index%5),time)*(1-Ease(start-1.8f,start-.55f,time));
            float sway = Mathf.Sin(time*1.43f+phase);
            actor.transform.localPosition = Vector3.zero;
            float approach = bouquet ? Ease(18.62f,19.72f,time)*(1-Ease(23.22f,24.27f,time)) : 0;
            if (bouquet) root.position = origin+new Vector3(.14f,0,.82f)*approach;
            float stride = Mathf.Sin(Mathf.PI*approach);
            if (stride > .001f) actor.ApplyLocomotion(.87f*stride,false,time < 22 ? time : 26-time);
            else actor.Apply(VillageResidentAction.Idle,time+phase);
            if (sitting > 0)
            {
                actor.transform.position += (seat + Vector3.up*.099f - pelvis.position)*sitting;
                for (int n=0; n<6; n+=3)
                {
                    Vector3 foot = new Vector3(seat.x+(n==0 ? -.115f : .115f),.094f,seat.z+.45f+.03f*sway);
                    LimbTwoBoneIk.Solve(legs[n],legs[n+1],legs[n+2],foot,ankles[n/3],
                        legs[n].position+Vector3.forward,sitting,.999f,true);
                }
            }
            float rocking = (index%4==0 ? -10 : index%4==1 ? 14 : 3)*surprise;
            float push = 22*Ease(rise-.42f,rise+.27f,time)*(1-Ease(rise+.27f,rise+1.28f,time));
            spine.rotation = Quaternion.Euler(rocking+push+1.7f*sway,-side*8,clap*2*sway)*spine.rotation;
            float glance = index%4==2 ? Ease(1,1.65f,time)*(1-Ease(2.65f,3.45f,time)) : 0;
            actor.Head.rotation = Quaternion.Euler(-rocking*.72f-4*surprise,-side*(9+40*glance),3*sway)*actor.Head.rotation;
            if (bouquet) OfferFlowers(time,sitting);
            else if (clap > 0)
            {
                float separation = .034f + (.125f+.015f*(index%4))*Spread(time,sway);
                float high = index%7==2 ? .92f : .33f+.056f*(index%5);
                Vector3 centre = pelvis.position+new Vector3(.048f*sway,high+.039f*sway,.39f);
                Vector3 along = Vector3.Lerp(Vector3.forward,Vector3.up,high*.8f);
                actor.ApplyHandContacts(centre+Vector3.right*separation,centre-Vector3.right*separation,
                    Aim(right,along),Aim(left,along),clap);
            }
            else if (sitting>0)
            {
                var lap = pelvis.position+Vector3.forward*.32f+Vector3.up*.094f;
                var hand = lap+Vector3.right*.14f;
                if (index%4==3) hand = Vector3.Lerp(hand,actor.Head.position+new Vector3(.018f,.036f,.144f),surprise);
                actor.ApplyHandContacts(hand,lap-Vector3.right*.14f,sitting);
            }
            else if (time > stop)
            {
                float tidy = Ease(leave-2.1f,leave-1.3f,time)*(1-Ease(leave-1.3f,leave-.3f,time));
                actor.ApplyHandContacts(pelvis.position+new Vector3(-.12f,.42f,.2f),null,tidy);
            }
            if (speech && speech.TryGetSpeechFaceSample(actor,out var sample))
                face.TrySetSpeechFace(this, SpeechFaceAnimation.Resolve(sample,SpeechFaceProfile.Foreman,time));
            else if (surprise > .38f)
                face.TrySetSpeechFace(this,new SpeechFacePose(index%3==0 ? SpeechMouthPose.Round : SpeechMouthPose.Open,
                    SpeechFaceExpression.Emphasis));
            else face.ReleaseSpeechFace(this);
            return false;
        }

        private void OfferFlowers(float time,float sitting)
        {
            if (time > 24.27f) return;
            // Keep the binding in both palms through the bow. The bunch belongs to
            // the room, so it stays on the lip even after its owner has left.
            float lay = Ease(19.78f,21.28f,time);
            float bow = Ease(19.75f,21.22f,time)*(1-Ease(21.94f,23.1f,time));
            float grip = 1-Ease(21.62f,22.55f,time);
            spine.rotation = Quaternion.AngleAxis(49*bow,Vector3.right)*spine.rotation;
            actor.Head.rotation = Quaternion.AngleAxis(14*lay-35*bow,Vector3.right)*actor.Head.rotation;
            var carry = pelvis.position+new Vector3(.025f,.24f-.1f*sitting,.31f);
            var rest = new Vector3(-1.33f,.831f,10.685f);
            var tie = Vector3.Lerp(carry,rest,lay)+Vector3.up*(.13f*Mathf.Sin(Mathf.PI*lay));
            // Turn the cut ends towards screen left while the flowers are still
            // raised, then set the whole length parallel to the front board.
            float turn = Ease(19.23f,20.92f,time);
            bouquet.SetPositionAndRotation(tie,Quaternion.Euler((-42+18*sitting)*(1-lay),-90*turn,0));
            var fingers = Vector3.forward-Vector3.up*bow;
            var spacing = Vector3.right*(.039f+.042f*turn);
            actor.ApplyHandContacts(tie+spacing,tie-spacing,
                Aim(right,fingers-Vector3.right*.33f),Aim(left,fingers+Vector3.right*.33f),grip);
        }

        private static Quaternion Aim(Transform hand,Vector3 direction) =>
            Quaternion.FromToRotation(hand.up,direction)*hand.rotation;

        private bool Walk(float time,float dt)
        {
            // Use the scene clock through the corner so frame rate cannot bunch the queue.
            float elapsed = time-leave;
            bool crossing = elapsed < toAisle;
            float speed = crossing ? 1.18f : 1.52f;
            root.position = crossing ? Vector3.Lerp(origin,aisle,elapsed/toAisle) :
                Vector3.MoveTowards(aisle,outside,speed*(elapsed-toAisle));
            var facing = crossing ? aisle-origin : Vector3.back;
            root.rotation = Quaternion.RotateTowards(root.rotation,Quaternion.LookRotation(facing),dt*320);
            actor.ApplyLocomotion(speed,false,time+phase);
            if (root.position.z > 0 && (step -= dt) <= 0)
            {
                step = .46f+.03f*Mathf.Sin(phase);
                RetroAudio.PlayAt(RetroSfxId.FootstepWood,root.position,.16f);
            }
            if (root.position != outside) return false;
            gone = true;
            root.gameObject.SetActive(false);
            return true;
        }
    }
}
