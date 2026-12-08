using UnityEngine;

namespace BarPromenade
{
    internal sealed partial class OpeningNightmareStage
    {
        [System.Serializable]
        private sealed class DreamManifest { public ShaftLayout shaft; public CablewayLayout cableway; }

        [System.Serializable]
        private sealed class ShaftLayout
        {
            public float depth, sideHall, empty, folded, alongside, gate, weights, inspection;
        }

        private const float ImpactDistance = 4.5f;
        internal float DistanceToBed { get; private set; }
        private AudioSource impactSpring;
        private bool springTriggered;
        internal AudioSource ImpactSpring => impactSpring;
        private ShaftLayout layout;
        private Transform shaft, emptyCage, foldedCage, companion, basket, gate;
        private Transform foldedBody, fingers, tallBody, crown, pinnedArm, weights;
        private Light pillowLight;
        private AudioSource benchSound, gateSound, weightSound, doorSound;
        internal float FallDistance { get; private set; }
        internal Vector3 FoldedHead => foldedBody.TransformPoint(new Vector3(-.33f, 1.13f, .4f));
        internal Vector3 CompanionHead => crown.TransformPoint(new Vector3(-.14f, 2.4f, .10f));

        private void CreateShaftPivots()
        {
            shaft = Pivot(set, "Freight shaft", Vector3.zero);
            emptyCage = Pivot(shaft, "Empty freight cage", Vector3.zero);
            foldedCage = Pivot(shaft, "Ascending occupied cage", Vector3.zero);
            companion = Pivot(shaft, "Falling occupied cage", Vector3.zero);
            basket = Pivot(emptyCage, "Freight basket", Vector3.zero);
            gate = Pivot(companion, "Free gate hinge", Vector3.zero);
            foldedBody = Pivot(foldedCage, "Figure gripping the seat", Vector3.zero);
            fingers = Pivot(foldedCage, "Fingers beneath the seat", Vector3.zero);
            tallBody = Pivot(companion, "Hanging coat", Vector3.zero);
            crown = Pivot(companion, "Head against the roof", Vector3.zero);
            pinnedArm = Pivot(companion, "Arm hooked around the upright", Vector3.zero);
            weights = Pivot(shaft, "Travelling counterweights", Vector3.zero);
        }

        private Transform ShaftPartOwner(string role) => role switch
        {
            "Well" or "Lower" => shaft, "Basket" => basket, "Gate" => gate, "Weight" => weights,
            "Folded" => foldedBody, "Fingers" => fingers, "Tall" => tallBody,
            "Pinned" => pinnedArm, "Crown" => crown,
            _ when role.StartsWith("Flight", System.StringComparison.Ordinal) ||
                   role.StartsWith("Freight", System.StringComparison.Ordinal) => shaft,
            _ => set
        };

        private void DressShaft()
        {
            Object.Instantiate(basket, foldedCage, false);
            Object.Instantiate(basket, companion, false);
            gate.localPosition = new Vector3(-1.09f, 0, 1.03f);
            Transform firstGate = Object.Instantiate(gate, foldedCage, false);
            firstGate.localRotation = Quaternion.Euler(0, 70, 0);
            Object.Instantiate(gate, emptyCage, false).localRotation = Quaternion.Euler(0, 72, 0);
            foldedCage.localRotation = Quaternion.Euler(0, 212, 0);

            // Pools from the wall brackets graze successive landings at opposite angles.
            for (int floor = 0; floor < 19; floor += 3)
            {
                float rake = floor%2 == 0 ? .65f : -.70f;
                ShaftSpot("Landing lamp",new Vector3(-2.28f,-7.87f-5*floor,1.4f),
                    new Vector3(1,-.61f,rake),new Color(.77f,.85f,.65f),15,28,90,floor%9==0);
            }
            ShaftSpot("Lamp in the cross corridor",new Vector3(5.48f,2.12f-layout.sideHall,1.64f),
                new Vector3(-1,-.31f,.03f),new Color(1f,.54f,.26f),12,36,65,true);
            ShaftLight("Cross corridor reflected light",new Vector3(5.52f,1.89f-layout.sideHall,1.64f),
                new Color(.88f,.62f,.44f),6,2.4f);
            ShaftSpot("Empty lift lamp",new Vector3(3.85f,1.85f-layout.empty,4),
                new Vector3(-.70f,-.82f,-.36f),new Color(.59f,.78f,.81f),13,23,75,true);
            ShaftSpot("Seat inspection lamp",new Vector3(-.55f,1.80f-layout.folded,1.14f),
                new Vector3(-1,-.62f,.85f),new Color(1f,.70f,.42f),11,28,72,true);
            // The warm sliver from the moving canopy travels with the figure.
            // The colder fixed work lamps cross its bars as the cage descends.
            Light cageLamp = ShaftSpot("Cage canopy lamp",Vector3.zero,new Vector3(.67f,-.80f,.69f),
                new Color(.87f,.67f,.45f),5,5,82);
            cageLamp.transform.SetParent(companion, false);
            cageLamp.transform.localPosition = new Vector3(-.8f,2.42f,-.65f);
            foreach (int bay in new[] { 2, 7, 11, 16, 20 })
            {
                int side = bay%3 == 2 ? 1 : -1;
                ShaftSpot("Rail work lamp",new Vector3(side*5.15f,-107.18f-13*bay,2.26f),
                    new Vector3(-side,-.58f,-.18f),new Color(.55f,.79f,.79f),16,36,57,bay==11);
            }
            ShaftSpot("Crossbeam work light",new Vector3(-.92f,2-layout.gate,.67f),
                new Vector3(.77f,-.69f,.52f),new Color(.89f,.93f,.78f),13,24,83,true);
            ShaftSpot("Counterweight lamp",new Vector3(-3.4f,1.8f-layout.weights,2.7f),
                new Vector3(.34f,-.92f,.29f),new Color(.55f,.76f,.81f),14,27,77,true);
            ShaftSpot("Inspection cage lamp",new Vector3(1.7f,-layout.inspection-1,3.7f),
                new Vector3(-.86f,.37f,-.71f),new Color(1f,.67f,.37f),12,21,65,true);
            // This last pool of light belongs to the pillow itself.
            pillowLight = ShaftLight("Light at the pillow", Vector3.zero, new Color(1f,.81f,.60f), 4.2f, 2.2f);
            pillowLight.transform.position = anchors.Head.position + Vector3.up*1.4f - home.Room.forward*.45f;
            benchSound = ShaftSound(foldedCage, RetroSfxId.HomeBedCreak, .78f);
            gateSound = ShaftSound(gate, RetroSfxId.RefrigeratorHinge, .6f);
            weightSound = ShaftSound(weights, RetroSfxId.RopeCreak, .68f);
            doorSound = ShaftSound(leaf, RetroSfxId.BoothLatch, .68f);
            var spring = Pivot(shaft,"Mattress spring before impact",Vector3.zero);
            spring.position = anchors.Pelvis.position;
            impactSpring = ShaftSound(spring,RetroSfxId.HomeBedCreak,1f);
            impactSpring.priority = 75;
            impactSpring.loop = true;
            MoveCages(0,1.53f);
            shaft.gameObject.SetActive(false);
        }

        private Light ShaftLight(string name, Vector3 point, Color color, float range, float intensity)
        {
            Light light = LightAt(name, point, color, range, intensity);
            light.transform.SetParent(shaft, false);
            return light;
        }

        private Light ShaftSpot(string name, Vector3 point, Vector3 direction, Color color,
            float range, float intensity, float angle, bool castsShadows = false)
        {
            Light light = ShaftLight(name,point,color,range,intensity);
            light.type = LightType.Spot;
            light.spotAngle = angle;
            light.innerSpotAngle = angle*.57f;
            light.transform.localRotation = Quaternion.LookRotation(direction);
            if (castsShadows)
            {
                light.shadows = LightShadows.Hard;
                light.shadowStrength = .85f;
                light.shadowNearPlane = .10f;
            }
            return light;
        }

        private AudioSource ShaftSound(Transform parent, RetroSfxId id, float volume)
        {
            var source = parent.gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.clip = home.Audio.GetClip(id);
            source.volume = volume;
            source.spatialBlend = 1;
            source.minDistance = 1.5f;
            source.maxDistance = 18;
            source.dopplerLevel = 0;
            GameAudioMixer.Route(source, GameAudioGroup.SfxGameplay);
            return source;
        }

        private static float Ramp(float t, float a, float b) =>
            Mathf.SmoothStep(0, 1, Mathf.InverseLerp(a, b, t));

        private void MoveCages(float depth, float eyeHeight)
        {
            float passed = Ramp(depth,layout.empty-6,layout.empty+6);
            emptyCage.localPosition = new Vector3(2.25f,-layout.empty-2+4*passed,3.85f);
            float rise = Ramp(depth,layout.folded-3,layout.folded+7);
            foldedCage.localPosition = new Vector3(-2.20f,-layout.folded+2.5f*rise,2.77f);
            float unfurl = Ramp(depth,layout.folded-1,layout.folded+2);
            float length = Mathf.Lerp(.34f,1.06f,unfurl);
            fingers.localScale = new Vector3(length,1,1);
            fingers.localPosition = new Vector3(-.14f*(1-length),0,0);
            // Rock around the seat, keeping the planted end of the coat on the bench.
            Vector3 seat = new(.04f,.55f,.69f);
            foldedBody.localRotation = Quaternion.Euler(0, 0, -8f*unfurl);
            foldedBody.localPosition = seat - foldedBody.localRotation*seat;
            float beside = Ramp(depth,layout.alongside-12,layout.alongside);
            float recoil = Ramp(depth,layout.gate+4,layout.gate+13);
            float companionY = Mathf.Clamp(eyeHeight, -layout.gate-4, 16-layout.alongside) - 1.42f;
            companion.localPosition = new Vector3(2.62f-.25f*beside,
                companionY + 9*(1-beside) + 20*recoil, 2.78f);
            float sink = Ramp(depth,layout.alongside,layout.gate-3)*.20f;
            tallBody.localPosition = Vector3.down*sink;
            Vector3 wristPoint = new(-1.04f,1.85f,1.01f);
            Vector3 shoulder = new(.02f,1.98f,.39f);
            Vector3 radius = shoulder - wristPoint;
            Vector3 bent = radius - Vector3.up*sink;
            pinnedArm.localRotation = Quaternion.FromToRotation(radius,bent);
            pinnedArm.localScale = Vector3.one*(bent.magnitude/radius.magnitude);
            pinnedArm.localPosition = wristPoint - pinnedArm.localRotation*(wristPoint*pinnedArm.localScale.x);
            gate.localRotation = Quaternion.Euler(0, 76f*Ramp(depth,layout.gate-2,layout.gate+2) + 17f*recoil, 0);
            weights.localPosition = new Vector3(0, -layout.weights-5 + 12f*Ramp(depth,layout.weights-6,layout.weights+7), 1.8f);
        }

        // The corridor stays ballistic until the bedroom camera is fully on the sleeper.
        private static float FallDepth(float seconds, float toBed)
        {
            const float launchSpeed = 12f, acceleration = 6f;
            const float bedsideDistance = 26f, easingSeconds = .32f, bedsideRate = .10f;
            float entrySpeed = Mathf.Sqrt(launchSpeed*launchSpeed+2f*acceleration*(toBed-bedsideDistance));
            float entryTime = (entrySpeed-launchSpeed)/acceleration;
            float bedsideTime = Mathf.Max(0,seconds-entryTime);
            float rampTime = Mathf.Min(bedsideTime,easingSeconds);
            // Integral of the speed reduction during the ramp and its constant tail.
            float travelTime = seconds-(1f-bedsideRate)*(.5f*rampTime*rampTime/easingSeconds+bedsideTime-rampTime);
            return Mathf.Min(toBed,travelTime*(launchSpeed+.5f*acceleration*travelTime));
        }

        private static float BedsideBlend(float remaining) => 1-Ramp(remaining,34,60);

        private Pose FlyShaft(out Vector3 grip, out float lens, out float drop, out float envelope)
        {
            Vector3 start = set.TransformPoint(new Vector3(0,1.53f,1.52f));
            Vector3 end = anchors.Pelvis.position;
            float toBed = start.y-end.y;
            float previous = FallDistance;
            float d = FallDistance = FallDepth(elapsed,toBed);
            float remaining = DistanceToBed = toBed-d;
            float exitStation = layout.inspection+7f;
            if (previous < exitStation && d >= exitStation) EnterBedroomShaft();
            if (remaining <= 60f) UpdateBedroomView(remaining);
            Vector3 eye = Vector3.Lerp(start,end,d/toBed);
            float drift = Ramp(d,layout.folded-12,layout.folded-3)-Ramp(d,layout.folded+3,layout.folded+13);
            float slip = Ramp(d,layout.alongside-10,layout.alongside)-Ramp(d,layout.gate,layout.gate+9);
            eye += set.right*(-.33f*drift+.20f*slip) - set.forward*(.45f*slip+.34f*drift);
            MoveCages(d, set.InverseTransformPoint(eye).y);

            float close = Ramp(d,.15f,5.5f);
            if (eclipseLight.enabled)
            {
                eclipseLight.intensity = EclipseLightIntensity*(1-close);
                eclipseLight.enabled = close < 1;
            }
            leaf.localPosition = Vector3.Lerp(new Vector3(-.56f,0,-.37f),new Vector3(-.56f,2.31f,.37f),close);
            leaf.localRotation = Quaternion.Slerp(Quaternion.Euler(0,-87,0),Quaternion.Euler(90,0,0),close);
            thresholdLight.intensity = 7*(1-close);
            if (previous < 5.5f && d >= 5.5f) doorSound.Play();
            if (previous < layout.folded && d >= layout.folded) benchSound.Play();
            if (previous < layout.gate-1 && d >= layout.gate-1) gateSound.Play();
            if (previous < layout.weights-5 && d >= layout.weights-5) weightSound.Play();

            float detach = BedsideBlend(remaining);
            Pose pose = new(eye,LookRotation);
            if (detach > 0)
            {
                pose.position = Vector3.Lerp(eye,bedroomPose.position,detach);
                // Keep looking down into the real shaft until the exit surrounds
                // the lens, then turn towards the sleeper from inside the room.
                Quaternion bedsideAim = Quaternion.LookRotation(ContactFocus-pose.position,bedroomPose.rotation*Vector3.up);
                pose.rotation = Quaternion.Slerp(pose.rotation,bedsideAim,detach);
            }
            grip = RestGrip(pose);
            drop = Mathf.Lerp(.46f,1f,Ramp(d,0,9));
            envelope = 1-detach;
            float bedsideFocus = Ramp(remaining,14.5f,17.25f)*(1-Ramp(remaining,21.75f,24.5f));
            lens = Mathf.Lerp(65f,bedroomLens-3f*bedsideFocus,detach);
            camera.backgroundColor = Color.Lerp(OutsideAir,ShaftDark,close);
            if (passingCeiling && pose.position.y < ceiling.bounds.min.y-camera.nearClipPlane)
            {
                RestoreCeiling();
                atBedside = true;
                camera.cullingMask = (originalMask & ~DreamMask) | BodyMask;
            }
            if (atBedside) SetBedsideDouble(remaining);
            pillowLight.intensity = 2.2f*Ramp(remaining,0,4);

            // The latch muffles the source above. Move the silent loop to the real clock
            // halfway down; its direction and distance then resolve naturally from below.
            if (d < layout.folded)
                ApplyAlarm(1-Ramp(d,0,18));
            else
            {
                bell.transform.position = home.AlarmClock.transform.position;
                ApplyAlarm(1-Ramp(remaining,1,23));
                float handoff = 1-Ramp(remaining,0,3);
                var bedside = home.AlarmClock.Source;
                bell.volume = Mathf.Lerp(bell.volume,bedside.volume,handoff);
                bell.minDistance = Mathf.Lerp(2,bedside.minDistance,handoff);
                bell.maxDistance = Mathf.Lerp(24,bedside.maxDistance,handoff);
                muffler.cutoffFrequency = Mathf.Lerp(muffler.cutoffFrequency,22000,handoff);
            }
            const float springLead = 11f;
            if (remaining <= springLead)
            {
                float pull = 1-Ramp(remaining,0,springLead);
                impactSpring.pitch = Mathf.Lerp(.66f,.23f,pull);
                impactSpring.volume = Mathf.Lerp(.45f,1f,1-pull) * Ramp(remaining,0,.6f);
                bell.volume *= 1-.70f*(1-Ramp(remaining,3.9f,ImpactDistance))*Ramp(remaining,0,.55f);
                if (!springTriggered && remaining > 0) { springTriggered = true; impactSpring.Play(); }
                if (remaining <= 0) impactSpring.Stop();
            }
            if (remaining <= 0) { ContactPose = pose; Phase = OpeningDreamPhase.Contact; }
            return pose;
        }

        private static void PauseCue(AudioSource source, bool pause)
        {
            if (source == null) return;
            if (pause) source.Pause();
            else source.UnPause();
        }
    }
}
