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
        private const float ContactSpeed = .48f;
        internal float DistanceToBed { get; private set; }
        private AudioSource impactSpring;
        private bool springTriggered;
        internal AudioSource ImpactSpring => impactSpring;
        private ShaftLayout layout;
        private Transform shaft, emptyCage, foldedCage, companion, basket, gate;
        private Transform foldedBody, fingers, tallBody, crown, pinnedArm, weights;
        private Light crossLight, pillowLight;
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

            for (int i = 0; i < 19; i += 3)
                ShaftLight("Landing lamp", new Vector3(-2.1f,-7.94f-5*i,1.4f),
                    new Color(.79f,.82f,.73f), 11, 4.4f);
            ShaftLight("Lamp in the cross corridor", new Vector3(5.48f,2.12f-layout.sideHall,1.64f),
                new Color(1f,.72f,.45f), 9, 9);
            ShaftLight("Empty lift lamp", new Vector3(3.85f,1.85f-layout.empty,4),
                new Color(.78f,.85f,.80f), 10, 5);
            ShaftLight("Seat inspection lamp", new Vector3(-.55f,1.80f-layout.folded,1.14f),
                new Color(1f,.82f,.61f), 9, 6);
            // The travelling lamp lets the coat stay readable between stationary landings.
            Light cageLamp = ShaftLight("Cage canopy lamp", Vector3.zero, new Color(.76f,.83f,.80f), 4.2f, 2.1f);
            cageLamp.transform.SetParent(companion, false);
            cageLamp.transform.localPosition = new Vector3(-.8f,2.42f,-.65f);
            crossLight = ShaftLight("Crossbeam work light", new Vector3(-.92f,2-layout.gate,.67f),
                new Color(.89f,.93f,.78f), 13, 16);
            crossLight.type = LightType.Spot;
            crossLight.spotAngle = 83;
            crossLight.innerSpotAngle = 58;
            crossLight.shadows = LightShadows.Hard;
            crossLight.shadowStrength = .86f;
            crossLight.transform.localRotation = Quaternion.LookRotation(new Vector3(.77f,-.69f,.52f));
            ShaftLight("Counterweight lamp", new Vector3(-3.4f,1.8f-layout.weights,2.7f), new Color(.58f,.73f,.75f), 13, 6);
            ShaftLight("Inspection cage lamp", new Vector3(1.7f,-layout.inspection-1,3.7f), new Color(.90f,.75f,.52f), 9, 5);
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

        private enum Subject { Hall, Empty, Folded, Companion, Gate, Inspection, Sleeper }

        // A metre mark cues the shot. Once crossed, the shot clock owns both
        // the lens and the dolly until release, at any incoming velocity.
        private readonly struct FallShot
        {
            public readonly float Start, Speed, Duration;
            private readonly float acquire, release;

            public FallShot(float mark)
            {
                Speed = 2.5f;
                acquire = 1.1f;
                release = 1.1f;
                Duration = acquire + 1.8f + release;
                Start = mark - (acquire + 1.1f) * Speed;
            }

            public FallShot(float start, float end)
            {
                Start = start;
                Speed = 9f;
                Duration = (end - start) / Speed;
                acquire = 1.1f;
                release = 0f; // Travel alongside until the gate turns across the lens.
            }

            public float End => Start + Speed * Duration;
            public float Weight(float seconds) => Ramp(seconds, 0, acquire) *
                (release > 0 ? 1 - Ramp(seconds, Duration - release, Duration) : 1);
        }

        private FallShot[] shots;
        private int shotIndex;
        private float shotSeconds;

        private float Look(Subject subject)
        {
            if (subject == Subject.Companion && shotIndex == (int)Subject.Gate)
                return 1 - Ramp(shotSeconds, 2.9f, 4f);
            return shotIndex == (int)subject ? shots[shotIndex].Weight(shotSeconds) : 0f;
        }

        private static float FreeFallSpeed(float depth) => Mathf.Sqrt(144f + 4.8f * depth);

        private float BetweenShotsSpeed(float depth, float toBed)
        {
            float free = FreeFallSpeed(depth);
            float speed = free;
            if (shotIndex > 0)
            {
                var previous = shots[shotIndex - 1];
                speed = Mathf.Lerp(previous.Speed, free, Ramp(depth, previous.End, previous.End + 4f));
            }
            if (shotIndex < shots.Length)
            {
                var next = shots[shotIndex];
                speed = Mathf.Lerp(next.Speed, speed, Ramp(next.Start - depth, 0, 4f));
            }
            return Mathf.Lerp(ContactSpeed, speed, Ramp(toBed - depth, ImpactDistance - 1.4f, ImpactDistance));
        }

        private float AdvanceFall(float seconds, float toBed)
        {
            shots ??= new[] {
                new FallShot(layout.sideHall + 1), new FallShot(layout.empty), new FallShot(layout.folded),
                new FallShot(layout.alongside - 10, layout.gate - 11), new FallShot(layout.gate),
                new FallShot(layout.inspection), new FallShot(toBed - 19)
            };
            float depth = FallDistance;
            while (seconds > 0 && depth < toBed)
            {
                if (shotIndex < shots.Length && depth >= shots[shotIndex].Start)
                {
                    var shot = shots[shotIndex];
                    float left = shot.Duration - shotSeconds;
                    if (seconds < left)
                    {
                        shotSeconds += seconds;
                        return shot.Start + shot.Speed * shotSeconds;
                    }
                    depth = shot.End;
                    seconds -= left;
                    shotSeconds = 0;
                    shotIndex++;
                    continue;
                }

                // Split at the entrance, even when a hitch crosses it mid-frame.
                float step = Mathf.Min(seconds, 1f/90f);
                float middle = depth + .5f * step * BetweenShotsSpeed(depth, toBed);
                float speed = BetweenShotsSpeed(middle, toBed);
                float boundary = shotIndex < shots.Length ? shots[shotIndex].Start : toBed;
                if (depth + step * speed >= boundary)
                {
                    seconds -= Mathf.Min(step, (boundary - depth) / speed);
                    depth = boundary;
                }
                else
                {
                    depth += step * speed;
                    seconds -= step;
                }
            }
            return depth;
        }

        private static float BedsideBlend(float remaining) => 1-Ramp(remaining,34,60);

        private Pose FlyShaft(float dt, out Vector3 grip, out float lens, out float drop, out float envelope)
        {
            Vector3 start = set.TransformPoint(new Vector3(0,1.53f,1.52f));
            Vector3 end = anchors.Pelvis.position;
            float toBed = start.y-end.y;
            float previous = FallDistance;
            float d = FallDistance = AdvanceFall(dt,toBed);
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
            leaf.localPosition = Vector3.Lerp(new Vector3(-.56f,0,-.37f),new Vector3(-.56f,2.31f,.37f),close);
            leaf.localRotation = Quaternion.Slerp(Quaternion.Euler(0,-87,0),Quaternion.Euler(90,0,0),close);
            thresholdLight.intensity = 7*(1-close);
            float speedRatio = dt > 0 ? (d - previous) / (dt * FreeFallSpeed(d)) : 0;
            float mechanicalPitch = Mathf.Lerp(.48f, 1f, speedRatio);
            benchSound.pitch = gateSound.pitch = weightSound.pitch = mechanicalPitch;
            if (previous < 5.5f && d >= 5.5f) doorSound.Play();
            if (previous < layout.folded && d >= layout.folded) benchSound.Play();
            if (previous < layout.gate-1 && d >= layout.gate-1) gateSound.Play();
            if (previous < layout.weights-5 && d >= layout.weights-5) weightSound.Play();

            Quaternion attitude = set.rotation*Quaternion.Euler(48+23*Ramp(d,0,14),0,-5);
            Quaternion Aim(Vector3 target, float roll) =>
                Quaternion.LookRotation(target-eye, set.up)*Quaternion.Euler(0,0,roll);
            attitude = Quaternion.Slerp(attitude,Aim(set.TransformPoint(new Vector3(6.5f,1.5f-layout.sideHall,1.65f)),3),
                Look(Subject.Hall));
            attitude = Quaternion.Slerp(attitude,Aim(emptyCage.TransformPoint(new Vector3(0,.62f,.63f)),-7),
                Look(Subject.Empty));
            attitude = Quaternion.Slerp(attitude,Aim(FoldedHead,7), Look(Subject.Folded));
            attitude = Quaternion.Slerp(attitude,Aim(CompanionHead,-4),
                Look(Subject.Companion));
            attitude = Quaternion.Slerp(attitude,Aim(gate.TransformPoint(new Vector3(.75f,1.2f,0)),3),Look(Subject.Gate));
            Quaternion rush = set.rotation*Quaternion.Euler(79,11,-11);
            attitude = Quaternion.Slerp(attitude,rush,Ramp(d,layout.gate+4,layout.gate+14));
            attitude = Quaternion.Slerp(attitude,Aim(set.TransformPoint(new Vector3(-1.74f,.55f-layout.inspection,2.1f)),6),
                .75f*Look(Subject.Inspection));
            float releaseLook = Ramp(remaining,36,78);
            float detach = BedsideBlend(remaining);
            float glance = Ramp(d,0,.6f)*releaseLook;
            float dive = -Mathf.Asin(Mathf.Clamp(Vector3.Dot(attitude*Vector3.forward,set.up),-1,1))*Mathf.Rad2Deg;
            float tilt = pitch < 0 ? pitch*(86+dive)/88 : pitch*(86-dive)/86;
            attitude = Quaternion.AngleAxis(yaw*glance,set.up)*attitude*Quaternion.Euler(tilt*glance,0,0);
            Pose pose = new(eye,attitude);
            if (detach > 0)
            {
                pose.position = Vector3.Lerp(eye,bedroomPose.position,detach);
                // Keep looking down into the real shaft until the exit surrounds
                // the lens, then turn towards the sleeper from inside the room.
                Quaternion bedsideAim = Quaternion.LookRotation(ContactFocus-pose.position,bedroomPose.rotation*Vector3.up);
                pose.rotation = Quaternion.Slerp(attitude,bedsideAim,detach);
            }
            grip = RestGrip(pose);
            drop = Mathf.Lerp(.46f,1f,Ramp(d,0,9));
            envelope = 1-detach;
            lens = Mathf.Lerp(69 - 8*Look(Subject.Folded) - 10*slip +
                7*Ramp(d,layout.gate+3,layout.gate+12),bedroomLens,detach);
            lens = Mathf.Lerp(65,lens,Ramp(d,0,4)) - 3f*Look(Subject.Sleeper);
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
            if (remaining <= ImpactDistance)
            {
                float pull = 1-Ramp(remaining,0,ImpactDistance);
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
