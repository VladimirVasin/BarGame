using UnityEngine;

namespace BarPromenade
{
    [DefaultExecutionOrder(260)]
    internal sealed class HomeMirrorPause : HomeBathroomSceneInteraction
    {
        private static readonly Vector3 Dock = new(2.075f, 0f, 2.86f);
        private Player3DCharacterPresentation hero;
        private HomeBrushingFirstPersonView view;
        private NpcHandPose hands;
        private Transform rightHand, leftHand;
        private HomeSinkFaucet tap;
        private NpcHeroUpperBodyPose.Binding pose;
        private float age, departure, shock;
        private Gesture gesture;
        private bool playing, done, underEye;
        private enum Gesture { Still, Touch, Wash }
        public override string PromptKey => "interaction.mirror_look";
        protected override string StopPromptKey => "interaction.mirror_pause";
        protected override bool WalkOutBackward => true;
        protected override Vector3 CameraLocalPosition => Dock + Vector3.up * 1.68f;
        protected override Vector3 CameraLocalLookAt => CameraLocalPosition + Vector3.forward;
        protected override float CameraFieldOfView => 37f - 4f * CameraBlend;
        protected override float CameraBlend => Ease(0, 1.55f, SceneElapsed) * (1f - Ease(0, 1, departure));
        protected override float CameraDriftWeight => 0;
        protected override bool SceneCompleted => done;
        protected override bool StopPromptVisible => playing && SceneElapsed > 1.55f;
        private static float Ease(float a, float b, float t) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(a, b, t));
        private float Pulse(float a, float b, float c, float d) => Ease(a,b,age) * (1 - Ease(c,d,age));

        internal void Initialize(HomeInteriorRoot home)
        {
            InitializeScene(home, Dock, Quaternion.identity, Dock - Vector3.forward * .38f,
                Quaternion.identity, home.TeethBrushing.InteractionPosition);
            hero = (Player3DCharacterPresentation)home.Player.Visual;
        }

        protected override bool PrepareScene()
        {
            if (!Home.BathroomMirror || !Home.BathroomMirror.HasTwin || !hero.CanAcquireClip(this)) return false;
            tap = Home.Room.GetComponentInChildren<HomeSinkFaucet>(true);
            if (!view) view = gameObject.AddComponent<HomeBrushingFirstPersonView>();
            hands = hero.Registry.GetComponent<NpcHandPose>();
            if (!hands || !hero.Registry.TryGetPart(Player3DAnatomicalPart.RightHand, out var right) ||
                !hero.Registry.TryGetPart(Player3DAnatomicalPart.LeftHand, out var left)) return false;
            rightHand = right.Bone;
            leftHand = left.Bone;
            pose ??= new NpcHeroUpperBodyPose.Binding(hero.Registry.ModelRoot);
            return tap && view.Initialize(Home);
        }

        protected override void OnSceneBegin()
        {
            if (!hero.TryAcquireClip(this, "Idle")) { CancelScene(); return; }
            view.Begin();
            GameCursor.Capture(this, CursorLockMode.Locked, false);
            shock = Home.Quiet.Shock;
            playing = true;
            done = underEye = false;
            gesture = Gesture.Still;
            age = departure = 0;
        }

        protected override void OnSceneAdvance(float dt)
        {
            if (!playing || dt <= 0 || SceneElapsed < 1.55f) return;
            age += dt;
            if (StopQueued)
            {
                departure = Mathf.Clamp01(departure + dt / 1.15f);
                return;
            }
            if (gesture != Gesture.Still)
            {
                if (age < (gesture == Gesture.Wash ? 5.5f : 3.2f)) return;
                gesture = Gesture.Still;
                age = 0;
            }
            if (GameInput.RehearseDrawPressed) gesture = Gesture.Touch;
            else if (GameInput.RehearseLowerPressed) gesture = Gesture.Wash;
            else return;
            if (gesture == Gesture.Touch) underEye = !underEye;
            age = 0;
        }

        protected override void OnScenePresentation(float dt)
        {
            if (!playing) return;
            if (!hero || !hero.OwnsClip(this) || !Home.BathroomMirror.IsActive) { CancelScene(); return; }
            pose.Restore();
            pose.Capture();
            var a = hero.Registry.Anchors;
            float wear = HomeQuietMoments.Wear;
            float weight = CameraBlend;
            bool wash = gesture == Gesture.Wash;
            float lower = wash ? Pulse(.7f, 1.65f, 3.7f, 4.7f) : 0;
            float touch = gesture == Gesture.Touch ? Pulse(0, .84f, 2.36f, 3.2f) : 0;
            float splash = wash ? Pulse(1.78f, 2.48f, 3.07f, 3.88f) : 0;
            float lapse = Ease(3.6f + shock * 3, 5.6f + shock * 3, SceneElapsed) *
                (.5f + .5f * Mathf.Sin(.81f * SceneElapsed)) * wear * (1f - touch);
            a.Spine.rotation = Quaternion.Euler(weight * (10 + 17 * lower + 4 * lapse),0,0) * a.Spine.rotation;
            a.Head.rotation = Quaternion.Euler(weight * (-9 + 16 * lapse + 12 * lower), 8 * touch, -3 * touch) * a.Head.rotation;
            float open = wash ? Pulse(.72f, 1.12f, 4.52f, 4.89f) * weight : 0;
            if ((open > 0) != (tap.OpenAmount > 0))
                Home.Soundscape.PlayBathroomValveTurn(Home.Audio, tap.GripPosition, open > 0);
            if (tap.OpenAmount != open) tap.SetOpen(open);
            Vector3 rim = Dock + new Vector3(0, .91f, .335f);
            Vector3 water = tap.OutletPosition - Vector3.up * .085f;
            Vector3 right = rim + Vector3.right * .195f;
            Vector3 left = rim - Vector3.right * .195f;
            float dip = wash ? Pulse(1.12f, 1.73f, 3.85f, 4.42f) : 0;
            float valve = wash ? Pulse(.02f, .69f, 1.13f, 1.63f) + Pulse(3.82f, 4.48f, 4.92f, 5.5f) : 0;
            if (wash)
            {
                var scoop = Vector3.Lerp(water, a.Mouth.position + Vector3.up * .04f, splash);
                right = Vector3.Lerp(right, scoop + Vector3.right * .058f, dip);
                left = Vector3.Lerp(left, scoop - Vector3.right * .058f, dip);
                left = Vector3.Lerp(left, tap.GripPosition, valve);
            }
            // The fingertips contact the cheek from below. Keep the wrist below the jaw.
            var cheek = a.Mouth.position + new Vector3(.076f, underEye ? -.018f : -.074f, .034f);
            cheek.y += .009f * Mathf.Sin(age * 6);
            right = Vector3.Lerp(right, cheek, touch);
            right.z += .14f * 4f * touch * (1 - touch);
            PlacePalm(rightHand, false, right, dip, Mathf.Max(touch, splash), weight);
            PlacePalm(leftHand, true, left, dip * (1 - valve), splash, weight);
            pose.IncludeContactCorrections();
            hero.TrySetContextualFacialExpression(this, splash > .45f || SceneElapsed % 5.1f < .13f
                ? PlayerFacialExpression.ClosedBlink : lapse > .32f ? PlayerFacialExpression.Drowsy :
                touch > .5f ? PlayerFacialExpression.Tense : PlayerFacialExpression.Watchful);
            if (wash)
            {
                float lookDown = Pulse(0, .7f, 4.82f, 5.5f);
                view.Present(weight, tap.GripPosition, lookDown, water, lower, 0);
            }
            else view.PresentMirror(weight, .18f + .11f * lapse - .09f * touch, -.6f * touch);
            if (departure >= 1f) { Finish(); done = true; }
        }

        protected override bool TryGetSceneCamera(out Vector3 position, out Quaternion rotation)
        {
            position = view.Position;
            rotation = view.Rotation;
            return true;
        }

        private void PlacePalm(Transform hand, bool left, Vector3 centre, float scoop, float face, float weight)
        {
            var frame = hands.GetAnatomicalFrame(left);
            float side = left ? -1f : 1f;
            Vector3 inward = Vector3.left * side;
            Quaternion support = frame.ResolveHandRotation(Vector3.down, Vector3.forward);
            Quaternion cup = frame.ResolveHandRotation(Vector3.up + inward * .48f, Vector3.forward + inward * .26f);
            Quaternion cheek = frame.ResolveHandRotation(Vector3.back + inward * .75f, Vector3.up + inward * .23f);
            Quaternion rotation = Quaternion.Slerp(Quaternion.Slerp(support, cup, scoop), cheek, face);
            var elbow = hand.parent;
            var shoulder = elbow.parent;
            var hint = shoulder.position + new Vector3(side * .16f, -.42f, .23f);
            LimbTwoBoneIk.Solve(shoulder, elbow, hand, frame.ResolveHandPosition(centre, rotation),
                rotation, hint, weight, .995f, true);
        }

        private void Finish()
        {
            if (!playing) return;
            playing = false;
            pose.Restore();
            if (tap) tap.SetOpen(0);
            if (hero)
            {
                hero.ReleaseContextualFacialExpression(this);
                hero.ReleaseOwnedClip(this);
            }
            view.End();
            GameCursor.Release(this);
        }

        protected override bool OnRequestStop() => true;
        protected override void OnSceneCommit() { }
        protected override void OnSceneRestore() => Finish();
    }
}
