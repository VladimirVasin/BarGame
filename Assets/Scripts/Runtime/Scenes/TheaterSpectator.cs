using UnityEngine;
using static BarPromenade.TheaterEnding;

namespace BarPromenade
{
    // Two banks of four seats per row. Each bank empties from the aisle outwards.
    internal sealed class TheaterSpectator
    {
        private readonly VillageResidentPresentation actor;
        private readonly Transform root, pelvis, spine, right, left;
        private readonly Transform[] legs = new Transform[6];
        private readonly Quaternion[] ankles = new Quaternion[2];
        private readonly NpcSpeechBubbleView speech;
        private readonly KioskVisitorFace face;
        private readonly Vector3 seat, aisle, foyer, hidden;
        private readonly int index, side;
        private readonly float phase, start, rise, stop, leave;
        private int leg;
        private float step, turnDelay;
        private bool gone;

        internal TheaterSpectator(Transform parent, int i, NpcSpeechBubbleView calls)
        {
            index = i;
            int row = i/8, column = i%4;
            side = i%8 < 4 ? -1 : 1;
            phase = i*2.39996f;
            seat = new Vector3(side*(1.47f+.85f*column),.5125f,4.996f+1.85f*row);
            root = new GameObject(DefaultNpcPopulation.TheaterGuest(i)).transform;
            root.SetParent(parent,false);
            root.position = new Vector3(seat.x,0,seat.z+.61f);
            aisle = new Vector3(side*.42f,0,seat.z+.84f);
            foyer = new Vector3(side*.42f,0,1.64f);
            // Turn behind the opaque foyer return before retiring the actor.
            hidden = new Vector3(side*2.21f,0,1.64f);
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
            start = i == 4 ? 14.9f : i == 11 ? 19.95f : 21.1f + (i*13%23)*.176f;
            rise = i == 17 ? 21.75f : 23.2f + (i*7%24)*.302f;
            stop = 49.5f + (i*11%24)*.28f;
            leave = 54.6f + row*9.75f + column*1.58f + (side>0 ? 1.36f : 0) + .24f*Mathf.Sin(phase);
            if (i == 23) leave += 2.4f;
            turnDelay = i == 23 ? 1.55f : .12f;
            Advance(0,0);
        }

        internal void Call(string key) => speech.Show(actor,LocalizationService.Get(key));

        internal bool Advance(float time, float dt)
        {
            if (gone) return false;
            if (time >= leave) return Walk(time,dt);
            float sitting = 1-Ease(rise,rise+1.32f,time);
            float clap = Ease(start-.56f,start,time)*(1-Ease(stop,stop+.8f,time));
            float surprise = Ease(.08f,.56f+.09f*(index%5),time)*(1-Ease(start-3,start-.75f,time));
            float sway = Mathf.Sin(time*1.43f+phase);
            actor.transform.localPosition = Vector3.zero;
            actor.Apply(VillageResidentAction.Idle,time+phase);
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
            float glance = index%4==2 ? Ease(4,5,time)*(1-Ease(7,8,time)) : 0;
            actor.Head.rotation = Quaternion.Euler(-rocking*.72f-4*surprise,-side*(9+40*glance),3*sway)*actor.Head.rotation;
            if (clap > 0)
            {
                float beat = index==4 && time < 20.2f ? (time-15.4f)/1.34f :
                    (time-start)*(2.61f+.113f*(index%8))+.095f*sway;
                float separation = .034f + (.125f+.015f*(index%4))*Mathf.Abs(Mathf.Sin(Mathf.PI*beat));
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

        private static Quaternion Aim(Transform hand,Vector3 direction) =>
            Quaternion.FromToRotation(hand.up,direction)*hand.rotation;

        private bool Walk(float time,float dt)
        {
            Vector3 target = leg == 0 ? aisle : leg == 1 ? foyer : hidden;
            Vector3 delta = target-root.position;
            bool wait = leg == 1 && turnDelay > 0;
            if (wait) turnDelay -= dt;
            if (delta.sqrMagnitude > .0001f)
                root.rotation = Quaternion.RotateTowards(root.rotation,Quaternion.LookRotation(
                    wait && index==23 ? Vector3.forward : delta),dt*258);
            float speed = wait ? 0 : leg==0 ? .94f : 1.18f;
            root.position = Vector3.MoveTowards(root.position,target,dt*speed);
            actor.ApplyLocomotion(speed,false,time+phase);
            if (speed>0 && (step -= dt) <= 0)
            {
                step = .49f+.03f*Mathf.Sin(phase);
                RetroAudio.PlayAt(RetroSfxId.FootstepWood,root.position,.16f);
            }
            if (root.position != target || ++leg < 3) return false;
            gone = true;
            root.gameObject.SetActive(false);
            return true;
        }
    }
}
