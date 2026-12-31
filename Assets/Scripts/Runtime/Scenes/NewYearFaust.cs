using UnityEngine;
using static UnityEngine.Mathf;
using static BarPromenade.NewYearShot;

namespace BarPromenade
{
    // Keep one face and hat through the change from the lap pose to the
    // articulated limbs on the cable car. The counter dance has its own actor.
    internal sealed class NewYearFaust
    {
        internal static readonly Vector3 CounterTop = new(.29f,1.02f,2.35f);
        private readonly Transform polya, seat, head, tail, pom, stool, crate, parcel;
        private readonly Transform seatedBody;
        private readonly WindowBrace brace;
        private readonly Vector3 pomHome;
        private readonly Quaternion handFrame;
        internal Vector3 Contact { get; private set; }
        internal Quaternion StrokingHand { get; private set; }

        internal NewYearFaust(Transform actor, NewYearArt art, Quaternion frame)
        {
            polya = actor;
            handFrame = frame;
            var stage = actor.parent;
            seat = art.Faust(stage, dancing: false);
            seat.name = "Фауст";
            head = NewYearArt.CatJoint(seat, "Head", seat);
            tail = NewYearArt.CatJoint(seat, "Tail", seat);
            pom = NewYearArt.Pom(art.CatHat(head));
            pomHome = pom.localPosition;
            seatedBody = CityPedestrianHandProps.FindSocket(seat, "Body");
            brace = new WindowBrace(seat, art);
            stool = art.Place("Stool", stage, Vector3.zero);
            stool.name = "FaustStool";
            crate = art.Place("FaustCrate", stage, Vector3.zero);
            parcel = art.Place("FaustParcel", stage, Vector3.zero);
            seat.gameObject.SetActive(false);
            Supports(null);
        }

        private void Supports(Transform current)
        {
            Show(stool, current == stool);
            Show(crate, current == crate);
            Show(parcel, current == parcel);
        }

        private static void Show(Transform target, bool active)
        {
            if (target.gameObject.activeSelf != active) target.gameObject.SetActive(active);
        }

        internal void Pose(NewYearCut cut, NewYearBlocking mark, float t)
        {
            // The camera falls and is picked up in one continuous view of the counter.
            bool visible = !mark.Hidden || cut.Shot is Counter or Rescue;
            Show(seat, visible);
            if (!visible) { Supports(null); return; }
            float age = cut.Song - NewYearCableway.Release;
            bool jumping = cut.Set == NewYearSet.Cabin && age >= -.57f;
            Show(seatedBody, !jumping);
            Show(tail, !jumping);
            Show(brace.Root, jumping);
            if (jumping)
            {
                Supports(null);
                brace.Jump(seat, head, cut.Song, age);
                pom.localPosition = pomHome + Vector3.up * (.016f * Sin(29*age) * Exp(-6*Abs(age+.1f)));
                return;
            }
            if (mark.Sit > 0)
            {
                Supports(null);
                seat.SetPositionAndRotation(polya.TransformPoint(new Vector3(-.026f,.625f,.242f)),
                    polya.rotation * Quaternion.Euler(0,-7,0));
                Nuzzle(t);
                return;
            }

            Place(cut);
            // A quiet look around. Keep the same clock through cuts, the rewind
            // and the freeze frame. No turn or camera cue from the actors.
            float glance = NewYearCut.Smooth(.24f,.92f,Sin(1.19f*t));
            float lift = cut.Shot == Take ?
                cut.Hold(NewYearTiming.PopTime,NewYearTiming.PopTime+.28f,
                    NewYearTiming.PopTime+.55f,NewYearTiming.PopTime+1.38f) : cut.ToastBlend;
            // The head dips on each beat, alternating shoulders on the offbeat.
            // His attention snaps to Polya as she loses her balance.
            float alert = cut.Set == NewYearSet.Cabin ? NewYearCut.Smooth(-1.05f,-.65f,age) : 0;
            float groove = cut.Dance ? (1-alert)*(1-cut.ToastBlend) : 0;
            float phase = PI*cut.Beat;
            float nod = groove*Cos(2*phase);
            head.localPosition = new Vector3(0,.215f+.002f*Sin(t*2.84f)-.006f*nod,.052f);
            head.localRotation = Quaternion.Slerp(Quaternion.Euler(-6-8*glance-13*lift+8*nod,
                14*Sin(.91f*t),3*Sin(1.7f*t)+4*glance+5*groove*Sin(phase)), WindowBrace.Alert, alert);
            tail.localRotation = Quaternion.Euler(-4-2*Sin(2.4f*t),6*Sin(t*1.61f),0);
            pom.localPosition = pomHome + Vector3.up*(.006f*Sin(t*2.84f-.56f)-.009f*groove*Cos(2*phase-.8f));
        }

        private void Place(NewYearCut cut)
        {
            if (cut.Set == NewYearSet.Stage)
            {
                // The operator changes the seating between the rehearsal, the
                // number at the curtain and the two halves of the same selfie.
                var at = cut.Shot switch
                {
                    Take => new Vector3(.73f,0,1.12f),
                    Selfie or Photo => new Vector3(-1.05f,0,.74f),
                    _ => new Vector3(-2.23f,0,.03f)
                };
                Perch(stool,at,.46f,cut.Shot == Take ? 205 : 137);
                return;
            }
            if (cut.Set == NewYearSet.Quay)
            {
                bool group = cut.Shot == Snow;
                Perch(crate,group ? new Vector3(-2.55f,0,.62f) : new Vector3(1.17f,0,.83f),
                    .46f, group ? 148 : 205);
                return;
            }
            if (cut.Set == NewYearSet.Village && !cut.Table)
            {
                Perch(parcel,new Vector3(-2.98f,0,2.54f),.396f,148);
                return;
            }
            Supports(null);
            if (cut.Set == NewYearSet.Cabin)
            {
                float turn = NewYearCut.Smooth(-.94f,-.57f,cut.Song-NewYearCableway.Release);
                WindowBrace.Ride(seat,cut.Song,0,Lerp(165,270,turn));
            }
            else if (cut.Set == NewYearSet.Bar)
                seat.SetPositionAndRotation(CounterTop,Quaternion.Euler(0,193,0));
            else
                // Clear patch of cloth between the left fruit bowl and the plates.
                seat.SetPositionAndRotation(new Vector3(-1.02f,.86f,-1.133f),Quaternion.Euler(0,130,0));
        }

        private sealed class WindowBrace
        {
            internal static readonly Quaternion Alert = Quaternion.Euler(-22,46,-6);
            internal readonly Transform Root;
            private readonly Transform body, neck, tail;
            private readonly Paws left, right;

            internal WindowBrace(Transform seat, NewYearArt art)
            {
                Root = new GameObject("Brace").transform;
                Root.SetParent(seat,false);
                var model = art.Faust(Root, dancing:true);
                body = NewYearArt.CatJoint(model,"Body",Root);
                neck = NewYearArt.CatJoint(model,"Head",body);
                neck.GetChild(0).gameObject.SetActive(false);
                tail = NewYearArt.CatJoint(model,"Tail",body);
                left = new Paws(model,body,"L",-1);
                right = new Paws(model,body,"R",1);
                Root.gameObject.SetActive(false);
            }

            internal static void Ride(Transform seat, float time, float jump, float yaw)
            {
                // The near bench runs to x=-.90. Keep both feet on its last
                // cushion and spring across the gap before the camera dives.
                float arc = .5f*9.81f*.34f*.34f*jump*(1-jump);
                var at = new Vector3(Lerp(-.19f,-.8f,jump),.546f+arc,-.711f);
                seat.SetPositionAndRotation(NewYearCableway.Ride(time,false,at),
                    Quaternion.Euler(0,0,NewYearCableway.Swing(time,false))*Quaternion.Euler(0,yaw,0));
            }

            internal void Jump(Transform seat, Transform head, float time, float age)
            {
                float leap = InverseLerp(-.44f,-.10f,age);
                Ride(seat,time,leap,270);
                float rise = NewYearCut.Smooth(-.57f,-.37f,age);
                float load = NewYearCut.Smooth(-.18f,-.07f,age)*(1-NewYearCut.Smooth(-.07f,.12f,age));
                float lean = NewYearCut.Smooth(-.38f,-.12f,age);
                float bend = NewYearCut.Smooth(.02f,.46f,age);
                body.SetLocalPositionAndRotation(new Vector3(0,.044f+.123f*rise-.036f*load,-.004f),
                    Quaternion.Euler(6+12*lean+11*bend,0,0));
                tail.localRotation = Quaternion.Euler(14-9*lean,14*Sin(16*age),-8);
                left.Plant(Root,age);
                right.Plant(Root,age);

                var target = age < 0 ? NewYearCableway.Ride(time,false,new Vector3(-1.32f,1.22f,.08f)) :
                    NewYearCableway.Flight(time);
                // Unfold from the seated neck pivot before the paws leave the bench.
                head.position = Vector3.Lerp(seat.TransformPoint(new Vector3(0,.215f,.052f)),
                    neck.position,NewYearCut.Smooth(-.57f,-.44f,age));
                var look = seat.InverseTransformDirection(target-head.position);
                float pitch = -Atan2(look.y,new Vector2(look.x,look.z).magnitude)*Rad2Deg;
                float yaw = Atan2(look.x,look.z)*Rad2Deg;
                var follow = Quaternion.Euler(Clamp(pitch,-26,51),Clamp(yaw,-58,58),-8+7*bend);
                head.localRotation = Quaternion.Slerp(Alert,follow,lean);
            }

            private sealed class Paws
            {
                private readonly Transform thigh, shin, foot, shoulder, elbow, paw;
                private readonly float side;

                internal Paws(Transform model, Transform body, string suffix, float side)
                {
                    this.side = side;
                    Transform Joint(string name, Transform parent) => NewYearArt.CatJoint(model,name+suffix,parent);
                    thigh = Joint("Thigh",body);
                    shin = Joint("Shin",thigh);
                    foot = Joint("Foot",shin);
                    shoulder = Joint("Shoulder",body);
                    elbow = Joint("Elbow",shoulder);
                    paw = Joint("Paw",elbow);
                }

                internal void Plant(Transform root, float age)
                {
                    thigh.localRotation = shin.localRotation = shoulder.localRotation = elbow.localRotation = Quaternion.identity;
                    var sole = root.TransformPoint(new Vector3(side*.056f,.022f,-.009f));
                    LimbTwoBoneIk.Solve(thigh,shin,foot,sole,root.rotation,thigh.position+root.forward);
                    // Curl in flight, then hook the two forepaws over the .78 m
                    // sill in quick succession. The pads sit .031 below the wrist.
                    float reach = NewYearCut.Smooth(-.26f,-.085f+side*.017f,age);
                    var tuck = shoulder.position+root.TransformDirection(new Vector3(.021f*side,-.04f,.083f));
                    var sill = root.TransformPoint(new Vector3(.068f*side,.265f,.148f));
                    var palm = root.rotation*Quaternion.Euler(Lerp(134,90,reach),0,0);
                    LimbTwoBoneIk.Solve(shoulder,elbow,paw,Vector3.Lerp(tuck,sill,reach),palm,
                        shoulder.position-root.up+root.right*(side*.31f));
                }
            }
        }

        private void Perch(Transform support, Vector3 at, float height, float yaw)
        {
            Supports(support);
            support.SetPositionAndRotation(at, Quaternion.Euler(0,-8,0));
            seat.SetPositionAndRotation(at + Vector3.up*height, Quaternion.Euler(0,yaw,0));
        }

        private void Nuzzle(float t)
        {
            float phase = t*3.4f + .45f*Sin(1.61f*t);
            float stroke = .5f-.5f*Cos(phase);
            float nuzzle = .5f-.5f*Cos(phase-.45f);
            float look = SmoothStep(0,1,Sin(t*1.18f));
            float breath = .004f*Sin(2.85f*t);
            var tilt = Quaternion.Euler(-5-18*look+6*Sin(phase), 11*Sin(1.47f*t)-13*look, 12*nuzzle-4);
            head.localRotation = tilt;
            head.localPosition = new Vector3(-.005f*nuzzle,.215f+breath,.052f);
            tail.localRotation = Quaternion.Euler(-4-3*Sin(t*2.3f)-4*nuzzle,4*Sin(t*1.62f),0);
            pom.localPosition = pomHome + Vector3.up*(.009f*Sin(phase-.56f));

            var onCheek = new Vector3(-.060f-.007f*Sin(PI*stroke),.067f-.052f*stroke,.022f+.008f*stroke);
            Quaternion turn = seat.rotation*tilt;
            var inward = turn*new Vector3(1,Lerp(-.48f,.31f,stroke),-.18f).normalized;
            var fingers = turn*new Vector3(.11f,-.25f-.4f*stroke,1);
            Contact = head.position + turn*onCheek + .019f*inward;
            StrokingHand = Quaternion.LookRotation(Vector3.ProjectOnPlane(fingers,inward),inward)*handFrame;
        }
    }
}
