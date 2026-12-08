using UnityEngine;

namespace BarPromenade
{
    // All three performances use the same passing distance. Props follow the
    // solved hands, and the spill lands in the moving cabin's deck space.
    internal sealed class OpeningCabinParty
    {
        private readonly Transform cabin, stream, stain;
        private readonly Guest man, partner, toast;
        private readonly BarPatronDrinkProp bottle, glass;
        private readonly AudioSource music, laugh;
        private bool laughed, departing;
        internal Vector3 FaceCentre => (man.Mouth.position + partner.Mouth.position + toast.Mouth.position) / 3f;
        internal float KissDistance => Vector3.Distance(man.Mouth.position, partner.Mouth.position);
        internal bool Pouring => stream.gameObject.activeSelf;
        internal float MissDistance => Vector3.ProjectOnPlane(bottle.Mouth.position-glass.Mouth.position,cabin.up).magnitude;
        internal AudioSource Music => music;

        private sealed class Guest
        {
            internal readonly VillageResidentPresentation Actor;
            internal readonly Transform Pelvis, Spine, Mouth;
            private readonly Transform leftFoot, rightFoot;
            private readonly NpcHandPose fingers;

            internal Guest(Transform cabin, string id, Vector3 point, float yaw)
            {
                Actor = DefaultNpcFactory.CreateForCharacter(cabin,id,initializeLocomotion:false);
                Actor.transform.SetLocalPositionAndRotation(point,Quaternion.Euler(0,yaw,0));
                Transform Bone(string name) => CityPedestrianHandProps.FindSocket(Actor.ModelRoot,name) ??
                    throw new System.InvalidOperationException("Cabin passenger lacks " + name);
                Pelvis = Bone("pelvis");
                Spine = Bone("spine");
                Mouth = Bone("SOCKET_Mouth");
                leftFoot = Bone("foot.L");
                rightFoot = Bone("foot.R");
                fingers = Actor.GetComponent<NpcHandPose>();
            }

            internal void Idle(float t) => Actor.Apply(VillageResidentAction.Idle,t);

            internal void Sit(Vector3 hips, Vector3 soles, float splay)
            {
                Pelvis.position = hips;
                Plant(leftFoot,-1);
                Plant(rightFoot,1);
                void Plant(Transform foot, int side)
                {
                    Transform knee = foot.parent, thigh = knee.parent;
                    Vector3 target = soles + Actor.transform.right*(side*splay);
                    LimbTwoBoneIk.Solve(thigh,knee,foot,target,foot.rotation,
                        thigh.position + Actor.transform.forward*.65f + Actor.transform.right*(side*.12f));
                }
            }

            internal void Lean(Vector3 destination, float weight)
            {
                Vector3 from = Mouth.position-Spine.position, to = destination-Spine.position;
                Spine.rotation = Quaternion.Slerp(Quaternion.identity,Quaternion.FromToRotation(from,to),weight)*Spine.rotation;
            }

            internal void TurnTo(Vector3 other, float weight)
            {
                Vector3 face = Vector3.ProjectOnPlane(Mouth.position-Actor.Head.position,Actor.transform.up);
                Vector3 toward = Vector3.ProjectOnPlane(other-Actor.Head.position,Actor.transform.up);
                float yaw = Mathf.Clamp(Vector3.SignedAngle(face,toward,Actor.transform.up),-38f,38f);
                Actor.Head.rotation = Quaternion.AngleAxis(yaw*weight,Actor.transform.up)*Actor.Head.rotation;
            }

            internal void Hold(bool left, NpcHandGripKind kind) => fingers.SetGrip(left,1f,kind);
        }

        internal OpeningCabinParty(Transform cabin, Transform stream, Transform stain)
        {
            this.cabin = cabin;
            this.stream = stream;
            this.stain = stain;
            man = new Guest(cabin,DefaultNpcPopulation.DreamCabinDrinker,new Vector3(.12f,0,-.72f),-27);
            partner = new Guest(cabin,DefaultNpcPopulation.DreamCabinPartner,new Vector3(-.025f,0,-.34f),150);
            toast = new Guest(cabin,DefaultNpcPopulation.DreamCabinToast,new Vector3(-.42f,0,.37f),160);
            var container = VodkaBottleView.Create(cabin);
            container.SetOpened(true);
            container.SetRemaining(.56f);
            bottle = BarPatronDrinkProp.FromContainer(container);
            glass = BarPatronDrinkProp.Create(cabin,BarPatronDrinkPropKind.ShotGlass,BarDrinkPresentationCatalog.Get(DrinkId.Vodka));
            glass.Vessel.SetFillProgress(.24f);
            foreach (Collider c in glass.Root.GetComponentsInChildren<Collider>(true)) c.enabled = false;

            music = Source(cabin,"Radio under the bench","Audio/BarMusic/bar_theme",new Vector3(0,.39f,-.63f));
            music.loop = true;
            music.time = Mathf.Min(19f,music.clip.length*.36f);
            music.gameObject.AddComponent<AudioLowPassFilter>().cutoffFrequency = 850f;
            music.Play();
            laugh = Source(toast.Mouth,"Passenger laugh","Home/OpeningCabinLaugh",Vector3.zero);
            laugh.volume = .77f;
        }

        private static AudioSource Source(Transform parent, string name, string path, Vector3 offset)
        {
            var source = new GameObject(name).AddComponent<AudioSource>();
            source.transform.SetParent(parent,false);
            source.transform.localPosition = offset;
            source.clip = Resources.Load<AudioClip>(path) ?? throw new System.InvalidOperationException(path);
            source.playOnAwake = false;
            source.spatialBlend = 1;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = 2;
            source.maxDistance = 18;
            source.dopplerLevel = .35f;
            GameAudioMixer.Route(source,GameAudioGroup.SfxGameplay);
            return source;
        }

        private static float Beat(float from, float to, float value) =>
            Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(from,to,value));

        internal void Sample(float seconds, float gap)
        {
            if (departing) return;
            float sway = Mathf.Sin(seconds*3.6f);
            float kiss = Beat(13,3,gap) * Beat(-12,-2,gap);
            float tip = Beat(11,4,gap) * Beat(-11,-4,gap);
            Vector3 At(float x,float y,float z) => cabin.TransformPoint(new Vector3(x,y,z));
            man.Idle(seconds);
            partner.Idle(seconds+.44f);
            toast.Idle(seconds+1.3f);
            man.Sit(At(.12f,.63f,-.72f),At(.04f,.09f,-.22f),.20f);
            partner.Sit(At(-.025f,.77f,-.34f),At(.23f,.10f,-.69f),.115f);
            // She pulls him forward by the collar. The torsos meet over the
            // supported hips; the two mouths share a point with a small cheek offset.
            man.TurnTo(partner.Mouth.position,kiss);
            partner.TurnTo(man.Mouth.position,kiss);
            Vector3 cheek = cabin.right*.022f;
            Vector3 meet = KissContact(man.Spine.position,man.Mouth.position,
                partner.Spine.position-cheek,partner.Mouth.position-cheek);
            man.Lean(meet,kiss);
            partner.Lean(meet+cheek,kiss);
            toast.Spine.rotation = Quaternion.AngleAxis(4*sway,cabin.forward)*toast.Spine.rotation;

            Vector3 bottleHand = At(-.27f,1.05f+.14f*tip,-.20f+.04f*sway);
            man.Actor.ApplyHandContacts(partner.Pelvis.position+cabin.up*.16f+cabin.right*.16f,bottleHand);
            partner.Actor.ApplyHandContacts(man.Mouth.position-cabin.up*.19f+cabin.right*.10f,
                man.Actor.Head.position+cabin.right*.085f-cabin.forward*.07f);
            man.Hold(true,NpcHandGripKind.Cylindrical);

            Quaternion tilt = cabin.rotation * Quaternion.AngleAxis(20+94*tip,new Vector3(.87f,0,.49f).normalized);
            bottle.Root.SetPositionAndRotation(bottle.RootPositionAtGrip(man.Actor.LeftGrip.position,tilt),tilt);
            Vector3 missed = new Vector3(-.045f,0,.16f) * Beat(6,0,gap);
            Vector3 receiving = cabin.InverseTransformPoint(bottle.Mouth.position) + missed;
            receiving.y = 1.03f;
            Vector3 glassHand = cabin.TransformPoint(receiving) - cabin.rotation*(glass.RimLocalPosition-glass.GripLocalPosition);
            toast.Actor.ApplyHandContacts(glassHand,At(-.67f,1.93f,.59f));
            toast.Hold(false,glass.GripKind);
            glass.Root.SetPositionAndRotation(glass.RootPositionAtGrip(toast.Actor.RightGrip.position,cabin.rotation),cabin.rotation);
            Vector3 mouth = cabin.InverseTransformPoint(bottle.Mouth.position);
            float pouring = Beat(.66f,.85f,tip);
            stream.gameObject.SetActive(pouring>.01f);
            if (pouring>.01f)
            {
                Vector3 floor = new(mouth.x-.07f,.009f,mouth.z+.08f);
                Vector3 drop = mouth-floor;
                stream.localPosition = mouth;
                stream.localRotation = Quaternion.FromToRotation(Vector3.up,drop.normalized);
                stream.localScale = new Vector3(pouring,drop.magnitude*pouring,pouring);
                stain.localPosition = floor;
            }
            float wet = Beat(4,-4,gap);
            stain.localScale = new Vector3(wet,1,wet);
            music.volume = .78f*Beat(17,5,Mathf.Abs(gap));
            if (!laughed && gap < 6f) { laughed = true; laugh.Play(); }
            if (gap < -20f) EndPass();
        }

        // Each torso leans about its own planted spine. The reachable mouth
        // positions form two spheres; take their common point nearest the faces.
        private static Vector3 KissContact(Vector3 a, Vector3 lipA, Vector3 b, Vector3 lipB)
        {
            Vector3 axis = b-a;
            float d = Mathf.Max(.001f,axis.magnitude);
            axis /= d;
            float ra = Vector3.Distance(a,lipA), rb = Vector3.Distance(b,lipB);
            float along = Mathf.Clamp((ra*ra-rb*rb+d*d)/(2*d),-ra,ra);
            Vector3 centre = a+along*axis;
            Vector3 radial = Vector3.ProjectOnPlane((lipA+lipB)*.5f-centre,axis).normalized;
            return centre + radial*Mathf.Sqrt(Mathf.Max(0,ra*ra-along*along));
        }

        internal void SetPaused(bool paused)
        {
            if (departing) return;
            if (paused) { music.Pause(); laugh.Pause(); }
            else { music.UnPause(); laugh.UnPause(); }
        }

        internal void EndPass()
        {
            departing = true;
            music.Stop();
            laugh.Stop();
            stream.gameObject.SetActive(false);
        }
    }
}
