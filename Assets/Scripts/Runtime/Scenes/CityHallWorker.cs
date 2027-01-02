using UnityEngine;

namespace BarPromenade
{
    // A seated pose on the same modular rig as the theatre audience. Sample hands,
    // stationery and sound from the same clock, including after leaving the floor.
    internal sealed class CityHallWorker
    {
        internal readonly VillageResidentPresentation Actor;
        internal readonly Transform Root;
        internal readonly KioskVisitorFace Face;
        // Numeric values correspond to the desk assignments in city_hall_offices.py.
        internal enum Job { Writing, Stamping, Calling, Waiting }
        internal readonly Job Task;
        internal readonly Transform Prop;
        private readonly Transform pelvis, spine, earBone;
        private readonly Transform phoneShoulder, phoneElbow, phoneWrist;
        private readonly Vector3 earpiece, phoneSocket;
        private readonly Quaternion earBasis, penRotation;
        private readonly Pose rightGrip, leftGrip;
        private readonly float rightCurl;
        private readonly NpcHandPose fingers;
        private readonly Transform[] legs = new Transform[6];
        private readonly Quaternion[] ankles = new Quaternion[2];
        private readonly Renderer[] renderers;
        private readonly AudioSource sound;
        private readonly float phase;
        private float nextSample;
        private int beat;
        internal bool Talking;

        internal CityHallWorker(Transform parent, int id, Vector3 location, Job job, CityHallWritingGrip writing)
        {
            phase = id*2.39996f;
            Task = job;
            Root = CityHallOffices.Child(parent, DefaultNpcPopulation.HallId(id), location);
            Root.localRotation = Quaternion.Euler(0,180,0);
            Actor = DefaultNpcFactory.CreateForCharacter(Root, Root.name, initializeLocomotion:false);
            CityPortCrew.AlignWorkerModelWithPlacement(Actor);
            Transform Bone(string name) => CityPedestrianHandProps.FindSocket(Actor.ModelRoot,name);
            pelvis = Bone("pelvis");
            spine = Bone("spine");
            for (int i=0;i<2;i++)
            {
                string suffix = i == 0 ? ".L" : ".R";
                legs[3*i] = Bone("thigh"+suffix);
                legs[3*i+1] = Bone("shin"+suffix);
                legs[3*i+2] = Bone("foot"+suffix);
                ankles[i] = legs[3*i+2].rotation;
            }
            fingers = Actor.GetComponent<NpcHandPose>();
            bool woman = DefaultNpcPopulation.HallWoman(id);

            // GetSocketPose converts the actual finger contact to the animation
            // socket, including the rig's scale. The right grip axis on the
            // woman's mesh points away from the thumb.
            Pose Grip(bool left, Vector3 centre, Vector3 thumb, Vector3 palm) =>
                fingers.GetSocketPose(left, centre, woman && !left ? -thumb : thumb, palm);
            // Off-hand flat on the near edge of the form, fingers toward the page.
            Vector3 along = new Vector3(-.24f, -.05f, -1f).normalized;
            leftGrip = Grip(true, new(.116f, woman ? .7885f : .785f, -.466f),
                Vector3.Cross(along, Vector3.down), Vector3.down + Vector3.forward * .05f);
            rightCurl = 1;
            switch (job)
            {
                case Job.Writing:
                    rightGrip = writing.Bind(fingers, woman, out penRotation);
                    rightCurl = 0;
                    break;
                case Job.Stamping:
                    rightGrip = Grip(false, Vector3.zero, Vector3.up, new Vector3(.92f, 0, .39f));
                    break;
                case Job.Calling:
                    // The receiver tracks the ear through head turns, including dialogue.
                    var ear = Bone("GEO_Ear.R").GetComponent<SkinnedMeshRenderer>();
                    earBone = Bone("head");
                    earBasis = Quaternion.Inverse(earBone.rotation);
                    var vertices = CityPedestrianShoeContacts.SkinWorldVertices(ear);
                    var contact = vertices[0];
                    foreach (var point in vertices)
                        if (point.x < contact.x) contact = point;
                    earpiece = earBone.InverseTransformPoint(contact);
                    phoneShoulder = Bone("upper_arm.R");
                    phoneElbow = Bone("forearm.R");
                    phoneWrist = Bone("hand.R");
                    phoneSocket = Quaternion.Inverse(phoneWrist.rotation) * (Actor.RightGrip.position - phoneWrist.position);
                    rightGrip = Grip(false, new(0, -.009f, 0), Vector3.up, new Vector3(1, 0, .38f));
                    break;
                case Job.Waiting:
                    // The two covers move as one. Both contacts stay in folder space.
                    Vector3 edge = woman ? new(.096f, -.027f, -.0097f) : new(.097f, -.027f, .006f);
                    float roll = woman ? -.31f : .30f;
                    leftGrip = Grip(true, edge, Vector3.up, new Vector3(-1, 0, roll));
                    edge.x = -edge.x;
                    rightGrip = Grip(false, edge, Vector3.up, new Vector3(1, 0, roll));
                    rightCurl = woman ? .85f : .58f;
                    break;
            }
            Face = new KioskVisitorFace(Actor);
            Prop = CityHallOffices.Place(Root, job switch
            {
                Job.Writing => "OfficePen", Job.Stamping => "OfficeStamp",
                Job.Calling => "OfficeReceiver", _ => "OfficeFolder"
            }, Vector3.zero, out _);
            renderers = Root.GetComponentsInChildren<Renderer>();
            if (job is Job.Stamping or Job.Waiting)
            {
                sound = Prop.gameObject.AddComponent<AudioSource>();
                sound.playOnAwake = false;
                sound.spatialBlend = 1;
                sound.dopplerLevel = 0;
                sound.volume = job == Job.Waiting ? .065f : .11f;
                sound.minDistance = 1.05f;
                sound.maxDistance = 6f;
                sound.rolloffMode = AudioRolloffMode.Linear;
                sound.clip = RecordedFoley.Master(job == Job.Waiting ? "BinPaperRustle" : "PayphoneKey");
                GameAudioMixer.Route(sound,GameAudioGroup.AmbienceDetails);
            }
        }

        internal void Show(bool visible)
        {
            foreach (var r in renderers) r.forceRenderingOff = !visible;
            if (!visible && sound) sound.Stop();
        }

        internal void Tick(Vector3 hero,bool entered)
        {
            float time = Time.time;
            if (!entered && !Talking && time < nextSample) return;
            var seat = Root.position;
            float distance = (hero-seat).sqrMagnitude;
            nextSample = time + (distance < 25 ? .042f : distance < 80 ? .13f : .32f);
            float t = time + phase;
            float cycle = t / (Task == Job.Waiting ? 14.5f : 6.8f);
            Sample(t, Mathf.Repeat(cycle, 1));
            int tick = Mathf.FloorToInt(cycle + .04f);
            if (!entered && !Talking && sound && sound.clip && distance < 36f && tick != beat) sound.Play();
            beat = tick;
        }

        internal void Sample(float t, float turn)
        {
            Vector3 seat = Root.position;
            float sway = Mathf.Sin(t*1.51f);
            Actor.transform.localPosition = Vector3.zero;
            Actor.Apply(VillageResidentAction.Idle,t);
            Actor.transform.position += seat + Vector3.up*.552f - pelvis.position;
            for (int n=0;n<6;n+=3)
            {
                var foot = seat + new Vector3(n==0 ? .125f : -.125f,.093f,-.416f+.025f*sway);
                LimbTwoBoneIk.Solve(legs[n],legs[n+1],legs[n+2],foot,ankles[n/3],legs[n].position+Vector3.back,1,.999f,true);
            }
            if (Task == Job.Calling)
            {
                // Turn the torso away from the receiver, leaving room between
                // wrist and shoulder for a folded sleeve. Look back at the desk.
                spine.rotation = Quaternion.Euler(-14f, 26f, sway) * spine.rotation;
                Actor.Head.rotation = Quaternion.Euler(Talking ? 7 : -5, -32f + 3f*sway, 10f) * Actor.Head.rotation;
            }
            else
            {
                float bend = Talking ? 1 : 12 + sway*3;
                spine.rotation = Quaternion.Euler(-bend,0,sway)*spine.rotation;
                Actor.Head.rotation = Quaternion.Euler(Talking ? 8 : -bend*.76f,Talking ? 0 : 5*sway,0)*Actor.Head.rotation;
            }
            float lift = Mathf.SmoothStep(0, 1, (.954f-turn)*14f) * Mathf.SmoothStep(0, 1, (turn-.76f)*9);
            const float paper = .796f;
            Pose right = rightGrip;
            Pose left = leftGrip;
            left.position += seat;
            switch (Task)
            {
                case Job.Writing:
                    Vector3 nib = seat + new Vector3(-.006f + (Talking ? 0 : .05f*Mathf.Sin(t*1.81f) + .006f*Mathf.Sin(t*29f)),
                        paper + .039f*lift, -.504f + .011f*Mathf.Sin(t*14.2f));
                    Prop.SetPositionAndRotation(nib, penRotation);
                    right.position += nib;
                    break;
                case Job.Stamping:
                    Prop.SetPositionAndRotation(seat + new Vector3(-.024f, paper + .0555f + .16f*lift, -.495f),
                        Quaternion.identity);
                    right.position += Prop.position;
                    break;
                case Job.Calling:
                    Quaternion tilt = earBone.rotation * earBasis * Quaternion.Euler(70f, 0, 0);
                    Prop.SetPositionAndRotation(earBone.TransformPoint(earpiece) - tilt * new Vector3(.0535f, .085f, 0), tilt);
                    right = PropPose(rightGrip);
                    break;
                case Job.Waiting:
                    Prop.SetPositionAndRotation(seat + new Vector3(.003f, .898f + .046f*lift, -.364f),
                        Quaternion.Euler(16 + lift*17, 0, -3*sway));
                    right = PropPose(rightGrip);
                    left = PropPose(leftGrip);
                    break;
            }
            if (Task == Job.Calling)
            {
                // The ordinary forward reach becomes ambiguous so close to
                // the shoulder. Keep the elbow down and just outside the ribs.
                Actor.ApplyHandContacts(null, left.position, null, left.rotation);
                LimbTwoBoneIk.Solve(phoneShoulder, phoneElbow, phoneWrist,
                    right.position - right.rotation * phoneSocket, right.rotation,
                    phoneShoulder.position + new Vector3(-.095f, -.28f, -.13f));
            }
            else Actor.ApplyHandContacts(right.position, left.position, right.rotation, left.rotation);
            fingers.SetGrip(false, rightCurl);
            fingers.SetGrip(true, Task == Job.Waiting ? rightCurl : 0);
        }

        private Pose PropPose(Pose contact) => new(Prop.TransformPoint(contact.position), Prop.rotation * contact.rotation);
    }
}
