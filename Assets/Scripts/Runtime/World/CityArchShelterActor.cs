using UnityEngine;
using Stage = BarPromenade.CityArchShelterNpcStageKind;

namespace BarPromenade
{
    // Dialogue timing, frozen together with the sampled pose when somebody enters.
    internal readonly struct CityArchShelterArgument
    {
        internal readonly int Speaker, Partner;
        internal readonly float Start, Duration, Heat;

        internal CityArchShelterArgument(int day, int speaker, int partner, float start, float duration)
        {
            Speaker = speaker;
            Partner = partner;
            Start = start;
            Duration = duration;
            Heat = Mathf.InverseLerp(2, 7, day);
        }

        internal float Weight(float clock)
        {
            float t = clock - Start;
            return Mathf.SmoothStep(0, 1, Mathf.Min(t, Duration - t) * 4);
        }
    }

    // Motion is sampled against one clock. Targets are in the seat or standing frame,
    // held items follow the solved grips, and nothing here owns a second animator.
    internal sealed class CityArchShelterActor
    {
        private readonly Transform root, item, thread, mouth, headwear, spine, neck;
        private readonly DefaultNpcAppearance face;
        private readonly Transform indexTip;
        private readonly SkinnedMeshRenderer indexFinger;
        private readonly int indexCurl;
        private readonly Hand right, left;
        private readonly (Renderer renderer, Color tint)[] nearFire;
        private readonly VillageResidentPresentation actor;
        private readonly Stage stage;
        private readonly Seat seat;
        private readonly CityArchShelterTea tea;
        private readonly float offset;
        internal Transform Face => headwear;

        internal CityArchShelterActor(Transform root, CityArchShelterNpcAnchorDescriptor slot,
            CityArchShelterKit kit, CityArchShelterTea tea, CityArchShelterResidentProvider poses)
        {
            this.root = root;
            this.tea = tea;
            stage = slot.Stage;
            offset = slot.FirstDayNumber * 2.37f;
            actor = DefaultNpcFactory.CreateForCharacter(root, slot.StableId, initializeLocomotion: false);
            if (slot.HasAuthoredLoop)
            {
                var source = poses.GetPrefab((CityArchShelterResidentRole)stage)
                    .GetComponentInChildren<CityArchShelterResidentAssetRegistry>(true);
                actor.SetStationaryIdle(source.IdleClip);
                if (stage == Stage.Sleeper)
                {
                    // The loop was authored with its origin 22.5 mm above the broad
                    // support surface. Keep the anchor on the cardboard and offset the rig only.
                    actor.transform.localPosition += Vector3.up * .0225f;
                    kit.FitQuilt(source, actor.ModelRoot);
                    actor.GetComponent<DefaultNpcAppearance>().SetEyesClosed(true);
                }
                actor.Apply(VillageResidentAction.Walk, 0);
            }
            else CityPortCrew.AlignWorkerModelWithPlacement(actor);

            var fingers = actor.GetComponent<NpcHandPose>();
            right = new Hand(root, actor.ModelRoot, fingers, false);
            left = new Hand(root, actor.ModelRoot, fingers, true);
            Transform Joint(string name) => CityPedestrianHandProps.FindSocket(actor.ModelRoot, name);
            face = actor.GetComponent<DefaultNpcAppearance>();
            mouth = Joint(CityPedestrianHandProps.MouthSocketName);
            spine = Joint("spine");
            neck = Joint("neck");
            if (stage == Stage.StandingWarmer || stage == Stage.SeatedWarmer)
            {
                indexTip = Joint("ANCHOR_IndexOpenTip.R");
                indexFinger = Joint("GEO_HandFinger0.R").GetComponent<SkinnedMeshRenderer>();
                indexCurl = CharacterJointDeformation.FindShape(indexFinger.sharedMesh, fingers.ShapeName);
            }
            headwear = kit.Place(actor.transform, "Elder" + stage);
            Quaternion frame = Quaternion.LookRotation(mouth.up, actor.Head.up);
            headwear.SetPositionAndRotation(mouth.position - frame * new Vector3(0, -.062f, .141f)
                * actor.transform.lossyScale.y, frame);
            headwear.SetParent(actor.Head, true);
            if (stage == Stage.SeatedWarmer || stage == Stage.Conductor || stage == Stage.Tailor)
                seat = new Seat(root, actor, kit);
            if (stage == Stage.Conductor) item = kit.Place(root, "Spoon");
            if (stage == Stage.Tailor)
            {
                item = kit.Place(root, "Mitten");
                thread = kit.Place(root, "Thread");
            }
            if (stage == Stage.Relief) item = kit.Place(root, "Cup");

            // The two closest coats and faces sit within a metre of the unshielded point light.
            // Cache absolute albedos once so re-enabling the wardrobe never compounds the correction.
            if (stage == Stage.StandingWarmer || stage == Stage.SeatedWarmer || stage == Stage.Conductor)
            {
                float exposure = stage == Stage.Conductor ? .91f : .59f;
                var surfaces = actor.GetComponentsInChildren<Renderer>(true);
                nearFire = new (Renderer, Color)[surfaces.Length];
                var block = new MaterialPropertyBlock();
                for (int i = 0; i < surfaces.Length; i++)
                {
                    var surface = surfaces[i];
                    surface.GetPropertyBlock(block);
                    Color color = block.HasVector(Shader.PropertyToID("_BaseColor")) ? block.GetColor("_BaseColor") : Color.white;
                    nearFire[i] = (surface, new Color(color.r * exposure, color.g * exposure, color.b * exposure, color.a));
                }
            }
        }

        internal void RestoreFinishes(MaterialPropertyBlock properties)
        {
            if (nearFire == null) return;
            foreach (var (surface, tint) in nearFire)
            {
                surface.GetPropertyBlock(properties);
                properties.SetColor("_BaseColor", tint);
                surface.SetPropertyBlock(properties);
            }
        }

        private Vector3 Point(float x, float y, float z) => root.TransformPoint(new Vector3(x, y, z));

        internal void Sample(float clock, Vector3 eyes, float watch, in CityArchShelterArgument argument, float hush)
        {
            float t = clock + offset;
            if (stage <= Stage.Sleeper)
                actor.Apply(VillageResidentAction.Idle, t);
            else
                actor.ApplyIdleVariation(t, true, .35f + .25f * Mathf.Sin(t * .53f));
            seat?.Sit(actor);
            if (stage == Stage.Sleeper) face.SetEyesClosed(watch < .15f);
            float speech = argument.Weight(clock) * (1 - watch);
            if (speech > 0) Argue(clock - argument.Start, speech, argument);
            if (watch > 0) Watch(eyes, watch);
            switch (stage)
            {
                case Stage.StandingWarmer:
                    if (watch > 0)
                    {
                        // Give both hands a resting pose even if a raised jab was interrupted.
                        right.Lower(watch * Mathf.SmoothStep(0, 1, (1 - hush) * 2));
                        left.Lower(watch);
                        if (hush > 0)
                        {
                            right.Hush(mouth.position, headwear, indexTip, hush);
                            if (indexCurl >= 0) indexFinger.SetBlendShapeWeight(indexCurl, 0);
                        }
                    }
                    break;
                case Stage.SeatedWarmer:
                    // Interrupt the shiver to push the round spectacles back up the nose.
                    float adjust = Mathf.SmoothStep(0, 1, (Mathf.Sin(t * .83f) - .65f) * 4);
                    adjust *= 1 - speech;
                    if (adjust > 0)
                        right.Reach(actor.Head.position + root.forward * .16f + root.right * .075f,
                            new Vector3(-.4f, 1, .1f), Vector3.back, .28f, adjust);
                    break;
                case Stage.Listener:
                    float tune = tea.Tuning;
                    float listen = 1 - Mathf.SmoothStep(0, 1, Mathf.Abs(tune - .62f) * 4);
                    Vector3 ear = actor.Head.position - root.right * .145f + root.forward * .04f;
                    Vector3 knob = Vector3.Lerp(tea.Dial, tea.Switch, watch);
                    float twist = (tune - .5f) * 90 * (1 - watch) + 24 * watch;
                    right.Reach(knob, new Vector3(0, -.64f, 1),
                        Quaternion.AngleAxis(twist, Vector3.forward) * Vector3.down, .78f);
                    left.Reach(Vector3.Lerp(Point(-.20f, 1.15f, .26f), ear, listen),
                        Vector3.Lerp(Vector3.forward, Vector3.up, listen), Vector3.right, .22f);
                    actor.Head.rotation = Quaternion.AngleAxis(-12 * listen * (1 - watch), root.forward) *
                        Quaternion.AngleAxis((27 - listen * 24) * (1 - watch), root.right) * actor.Head.rotation;
                    break;
                case Stage.Conductor:
                    // Wide downbeat, two shorter upbeats. The spoon stays in the right hand.
                    float beat = clock * (2 * Mathf.PI / .5f);
                    float sweep = Mathf.Sin(beat / 3f);
                    float lift = .12f * Mathf.Cos(beat) + .08f * sweep;
                    right.Reach(Point(.21f + .10f * sweep, 1.02f + lift, .42f),
                        new Vector3(-.27f * sweep, .36f + 2 * lift, 1), Vector3.left, 1);
                    left.Reach(Point(-.19f, .69f, .34f), Vector3.forward, Vector3.down, .18f);
                    item.SetPositionAndRotation(right.Grip, right.GripRotation);
                    actor.Head.rotation = Quaternion.AngleAxis((1 - watch) * 7 * Mathf.Sin(beat), root.right) * actor.Head.rotation;
                    break;
                case Stage.Tailor:
                    // Short stitches, then draw the thread out to the side.
                    float pull = Mathf.Pow(.5f + .5f * Mathf.Sin(t * 1.74f), 4);
                    float stitch = .022f * Mathf.Sin(t * 12);
                    right.Reach(Point(.025f + .27f * pull, .90f + .19f * pull + stitch, .39f),
                        new Vector3(-.8f + .88f * pull, .24f + .48f * pull, 1), Vector3.left, .91f);
                    left.Reach(Point(-.085f, .865f + stitch * .25f, .36f),
                        new Vector3(.65f, .18f, 1), Vector3.up, .63f);
                    item.SetPositionAndRotation(left.Grip, root.rotation * Quaternion.Euler(-20, 35, -24 + pull * 18));
                    Vector3 seam = item.TransformPoint(.01f, .036f, .018f);
                    Vector3 strand = right.Grip - seam;
                    thread.SetPositionAndRotation(seam, Quaternion.LookRotation(strand, root.up));
                    thread.localScale = new Vector3(1, 1, strand.magnitude);
                    actor.Head.rotation = Quaternion.AngleAxis((1 - watch) * (28 - 9 * pull), root.right) * actor.Head.rotation;
                    break;
                case Stage.Relief:
                    float toast = Mathf.SmoothStep(0, 1, .5f + .68f * Mathf.Sin(t * .97f));
                    right.Reach(Point(.23f, 1.09f + .36f * toast, .33f + .14f * toast),
                        Vector3.forward, Vector3.left, 1);
                    left.Reach(Point(-.16f, 1.01f, .24f), new Vector3(.7f, -.2f, 1), Vector3.right, .36f);
                    item.SetPositionAndRotation(right.Grip - root.right * .093f, root.rotation);
                    break;
            }
            if (stage <= Stage.Sleeper)
            {
                right.LimitBend();
                left.LimitBend();
            }
        }

        private void Argue(float time, float weight, in CityArchShelterArgument argument)
        {
            bool speaking = (int)stage == argument.Speaker;
            bool answering = (int)stage == argument.Partner;
            float heat = argument.Heat;
            float phase = (time - (speaking ? 0 : .18f)) * Mathf.Lerp(4.1f, 10.9f, heat);
            float beat = .5f + .5f * Mathf.Sin(phase);
            float accent = Mathf.Lerp(beat, beat * beat * beat, heat);
            float side = Mathf.Sin(.52f * phase);
            if (!speaking && !answering)
            {
                // Silent regulars react to the quarrel without letting go of their work.
                if (stage != Stage.Sleeper)
                    neck.rotation = Quaternion.AngleAxis(heat * weight * side * 11, root.up) * neck.rotation;
                return;
            }
            if (stage == Stage.Sleeper)
            {
                // Only the chin moves above the quilt, keeping the weight on the cardboard.
                actor.Head.rotation = Quaternion.AngleAxis(weight * (3 + heat * 9) * side,
                    headwear.up) * actor.Head.rotation;
                return;
            }

            bool seated = stage == Stage.SeatedWarmer;
            float chest = seated ? .985f : 1.265f;
            float lean = speaking ? 3 + heat * (8 + 11 * accent) : -heat * (3 + 9 * accent);
            spine.rotation = Quaternion.AngleAxis(weight * lean, root.right) *
                Quaternion.AngleAxis(weight * side * (2 + 10 * heat), root.up) * spine.rotation;
            actor.Head.rotation = Quaternion.AngleAxis(weight * (speaking ? -lean * .65f : 0), root.right) *
                Quaternion.AngleAxis(weight * side * (speaking ? 4 : 16) * heat, root.up) * actor.Head.rotation;

            // An open question turns into a jab. The listener first rocks back, then tries to cut in.
            float force = speaking ? weight : weight * (.18f + .82f * heat);
            float reach = .27f + .075f * beat + heat * (.06f + .17f * accent);
            float height = chest + .045f * side + heat * (.22f - .24f * accent);
            if (!speaking) { reach -= .07f; height += heat * .09f; }
            Vector3 palm = speaking ? Vector3.Slerp(Vector3.up, Vector3.left, heat) :
                Vector3.Slerp(Vector3.up, Vector3.forward, heat);
            Vector3 fingers = speaking ? new Vector3(-.26f, .16f + heat * (.46f - .7f * accent), 1) :
                new Vector3(-.23f, .4f + heat, .5f);
            right.Reach(Point(.18f + side * (.035f + heat * .09f), height, reach),
                fingers, palm, speaking ? .16f + .84f * heat : .24f, force);
            if (speaking && heat >= .6f && indexCurl >= 0) indexFinger.SetBlendShapeWeight(indexCurl, 0);
            if (heat < .2f) return;
            float interruption = Mathf.InverseLerp(.15f, 1, heat);
            left.Reach(Point(-.2f + .085f * side, chest + heat * (.22f - .33f * beat), .31f + heat * .14f * beat),
                new Vector3(.18f, .5f - beat, 1), speaking ? Vector3.right : Vector3.up,
                .12f + .52f * heat, force * interruption);
        }

        private void Watch(Vector3 eyes, float weight)
        {
            // Start from the freshly sampled frozen frame. Share the turn between the spine,
            // neck and head without translating the seat, boots or the sleeping man's hips.
            Vector3 direction = eyes - headwear.position;
            if (direction.sqrMagnitude < .001f) return;
            float yaw = Vector3.SignedAngle(root.forward, Vector3.ProjectOnPlane(direction, Vector3.up), Vector3.up);
            if (stage != Stage.Sleeper)
            {
                float turn = Mathf.Clamp(yaw * .62f, -75, 75);
                if (stage == Stage.Listener) turn *= .36f;
                spine.rotation = Quaternion.AngleAxis(weight * turn, Vector3.up) * spine.rotation;
            }
            var focus = Quaternion.LookRotation(direction, Vector3.up);
            var delta = focus * Quaternion.Inverse(headwear.rotation);
            neck.rotation = Quaternion.Slerp(Quaternion.identity, delta, weight * .38f) * neck.rotation;
            Vector3 target = eyes - headwear.position;
            if (target.sqrMagnitude < .001f) return;
            delta = Quaternion.LookRotation(target, Vector3.up) * Quaternion.Inverse(headwear.rotation);
            actor.Head.rotation = Quaternion.Slerp(Quaternion.identity, delta, weight) * actor.Head.rotation;
        }

        // Contact and orientation come from the actual hand mesh, not the rest rotation of a
        // hanging wrist. Use the same measured hand and two-bone solver as the kiosk drinkers.
        private sealed class Hand
        {
            private readonly Transform root, upper, elbow, wrist;
            private readonly NpcHandPose fingers;
            private readonly bool left;
            private readonly AnatomicalHandFrame frame;
            public Vector3 Grip => wrist.position + wrist.rotation * frame.CylinderCentreInHand;
            public Quaternion GripRotation => Quaternion.LookRotation(wrist.rotation * frame.FingerDirectionInHand,
                wrist.rotation * frame.ThumbDirectionInHand);

            public Hand(Transform root, Transform model, NpcHandPose fingers, bool left)
            {
                this.root = root;
                this.fingers = fingers;
                this.left = left;
                frame = fingers.GetAnatomicalFrame(left);
                string side = left ? ".L" : ".R";
                upper = CityPedestrianHandProps.FindSocket(model, "upper_arm" + side);
                elbow = CityPedestrianHandProps.FindSocket(model, "forearm" + side);
                wrist = CityPedestrianHandProps.FindSocket(model, "hand" + side);
            }

            public void Reach(Vector3 centre, Vector3 along, Vector3 palm, float curl, float weight = 1)
            {
                Quaternion rotation = frame.ResolveHandRotation(root.rotation * palm, root.rotation * along);
                Vector3 pole = upper.position - root.up * .30f + root.right * (left ? -.115f : .115f);
                LimbTwoBoneIk.Solve(upper, elbow, wrist, centre - rotation * frame.CylinderCentreInHand,
                    rotation, pole, weight, .985f, true);
                fingers.SetGrip(left, curl * weight);
                LimitBend();
            }

            public void Lower(float weight)
            {
                var outward = root.right * (left ? -1 : 1);
                var target = upper.position + Vector3.down * .59f + outward * .095f + root.forward * .08f;
                Reach(target, new Vector3(0, -1, .15f), left ? Vector3.right : Vector3.left, .2f, weight);
            }

            public void Hush(Vector3 lips, Transform face, Transform tip, float weight)
            {
                // Solve the fingertip in world metres. The beard sits just in front of the mouth socket.
                Vector3 offset = Quaternion.Inverse(wrist.rotation) * (tip.position - wrist.position);
                Quaternion rotation = frame.ResolveHandRotation(-face.forward, face.up - .16f * face.right);
                Vector3 contact = lips + face.forward * .022f + face.up * .027f;
                Vector3 pole = upper.position - Vector3.up * .34f + face.right * .08f;
                LimbTwoBoneIk.Solve(upper, elbow, wrist, contact - rotation * offset, rotation,
                    pole, weight, .99f, true);
                fingers.SetGrip(false, weight);
            }

            public void LimitBend()
            {
                Vector3 axis = (wrist.position - elbow.position).normalized;
                Vector3 distal = wrist.rotation * frame.FingerDirectionInHand;
                const float maximum = 31 * Mathf.Deg2Rad;
                if (Vector3.Dot(axis, distal) >= Mathf.Cos(maximum)) return;
                Vector3 limited = Vector3.RotateTowards(axis, distal, maximum, 0);
                wrist.rotation = Quaternion.FromToRotation(distal, limited) * wrist.rotation;
            }
        }

        private sealed class Seat
        {
            private readonly Transform root, pelvis;
            private readonly Transform[] thighs = new Transform[2], shins = new Transform[2], feet = new Transform[2];
            private readonly Quaternion[] rotations = new Quaternion[2];

            public Seat(Transform root, VillageResidentPresentation actor, CityArchShelterKit kit)
            {
                this.root = root;
                Transform Joint(string name) => CityPedestrianHandProps.FindSocket(actor.ModelRoot, name);
                pelvis = Joint("pelvis");
                for (int i = 0; i < 2; i++)
                {
                    string side = i == 0 ? ".L" : ".R";
                    thighs[i] = Joint("thigh" + side);
                    shins[i] = Joint("shin" + side);
                    feet[i] = Joint("foot" + side);
                    rotations[i] = Quaternion.Inverse(root.rotation) * feet[i].rotation;
                }
                var box = kit.Place(root, "Seat").gameObject.AddComponent<BoxCollider>();
                box.center = Vector3.up * .213f;
                box.size = new Vector3(.478f, .426f, .418f);
            }

            public void Sit(VillageResidentPresentation actor)
            {
                Vector3 target = root.TransformPoint(0, .555f, 0);
                actor.transform.position += target - pelvis.position;
                for (int i = 0; i < 2; i++)
                    LimbTwoBoneIk.Solve(thighs[i], shins[i], feet[i],
                        root.TransformPoint(i == 0 ? -.15f : .15f, .1f, i == 0 ? .47f : .53f),
                        root.rotation * rotations[i], target + root.forward, 1f, .999f, true);
            }
        }
    }
}
