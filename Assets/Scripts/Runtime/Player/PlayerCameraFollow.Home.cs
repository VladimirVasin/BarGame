using BarPromenade.Rendering;
using UnityEngine;

namespace BarPromenade
{
    public sealed partial class PlayerCameraFollow
    {
        private HomeInteriorRoot sofaHome;
        private Pose sofaSource;
        private float sofaLens, sofaTime;
        private bool sofaFromSeat;
        private Transform leftLid, rightLid;
        private Vector3 sleepingFace, faceSpeed;
        private Vector3 arcOrigin;
        private float arcStartAngle, arcEndAngle, arcElapsed;
        internal bool WalkingAroundSofa { get; private set; }

        internal void BeginSofaShot(HomeInteriorRoot home, bool fromSeat = false)
        {
            sofaHome = home;
            sofaFromSeat = fromSeat;
            sofaTime = 0f;
            sofaSource = new Pose(controlledCamera.transform.position, controlledCamera.transform.rotation);
            sofaLens = controlledCamera.fieldOfView;
            if (!fromSeat)
            {
                var head = ((Player3DCharacterPresentation)home.Player.Visual).Registry.Anchors.Head;
                leftLid = head.Find("face.eye.L");
                rightLid = head.Find("face.eye.R");
                sleepingFace = EyeLine();
                faceSpeed = Vector3.zero;
                CinematicDepthOfField.TryBeginOwned(this, 1.8f, 4.8f, 43f, 0f, .48f, true);
            }
            UpdateSofaShot(0f);
        }

        private Vector3 EyeLine() => leftLid && rightLid
            ? (leftLid.position + rightLid.position) * .5f
            : ((Player3DCharacterPresentation)sofaHome.Player.Visual).Registry.Anchors.Head.position + Vector3.up * .065f;

        private void EndSofaShot()
        {
            CinematicDepthOfField.EndOwned(this, true);
            sofaHome = null;
            leftLid = rightLid = null;
        }

        // Small weight shifts, a slower breath and fine hand corrections run on
        // different clocks. Neither the idle shot nor the stride copies a head bone.
        private static Vector3 ShoulderMotion(float t, out Vector3 angles)
        {
            float shift = Mathf.Sin(t * 1.48f) + .33f * Mathf.Sin(t * 3.8f);
            float breath = Mathf.Sin(t * 2.12f + .7f);
            angles = new Vector3(.28f * breath + .1f * Mathf.Sin(6.3f * t),
                .46f * shift + .12f * Mathf.Sin(5.4f * t), .51f * Mathf.Sin(1.72f * t + .6f) +
                .18f * Mathf.Sin(4.85f * t));
            return new Vector3(.034f * shift, .018f * breath + .004f * Mathf.Sin(t * 7.8f),
                .026f * Mathf.Sin(t * 1.13f));
        }

        // Start and finish each move with zero velocity and acceleration.
        private static float SleepEase(float time, float start, float end)
        {
            float t = Mathf.InverseLerp(start, end, time);
            return t * t * t * (10f + t * (6f * t - 15f));
        }

        // Back away along the sofa, drift towards the feet during the wide
        // hold, then return to the pillow from slightly above the sleeper.
        private static Vector3 SleepingOffset(float seconds, out float wide, out float lens)
        {
            float t = Mathf.Repeat(seconds + 13f, 36f);
            wide = SleepEase(t, 3.5f, 13f) - SleepEase(t, 16f, 25.5f);
            float pillow = SleepEase(t, 24f, 30f) - SleepEase(t, 31f, 36f);
            float slide = SleepEase(t, 10f, 18f);
            Vector3 close = new Vector3(.33f + .075f * pillow,
                .435f + .15f * pillow,
                .07f - .15f * pillow + .014f * Mathf.Sin(seconds * .54f));
            // Step beyond the torso so the wide view looks back along the wall
            // towards the alarm clock. Leave room for the nearer feet.
            lens = Mathf.Lerp(32f, 41f, wide);
            return Vector3.Lerp(close, new Vector3(1.23f, .91f, .97f + .24f * slide), wide);
        }

        private void UpdateSofaShot(float dt)
        {
            var home = sofaHome;
            HomeOpeningTimeline opening = home.Opening ? home.Opening.Timeline : null;
            bool clock = !sofaFromSeat && opening?.Phase == HomeOpeningPhase.ClockHold;
            if (!clock) sofaTime += dt;
            float time = clock ? opening.PhaseElapsedSeconds : sofaTime;
            var action = home.AnimatedInteraction;
            float rise = action.Phase == PlayerAnimatedInteractionPhase.Exiting ? action.ClipProgress : 0f;
            float sit = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.04f, .52f, rise));
            float stand = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.71f, .99f, rise));
            // The eyes sit left of centre so we see the cheek, pillow seam
            // and a little shoulder. Slide past the pillow while he breathes.
            // Pull away with the first push, ahead of the planted hand.
            float open = sofaFromSeat ? 1f : SleepEase(rise, .09f, .51f);
            Vector3 center = home.BedInteractionPlan.ActionHipPosition;
            center.y = 0f;
            center.z -= HomeBedInteractionPlan.ActionHipFootwardOffset;
            float z = Mathf.Lerp(-.14f, .62f, sit) + .52f * stand;
            Vector3 eye = home.Room.TransformPoint(center + new Vector3(2.52f + .06f * sit + .05f * stand,
                1.44f + .20f * sit + .14f * stand, z));
            Vector3 aim = home.Room.TransformPoint(center + new Vector3(.25f + .12f * sit + .09f * stand,
                .60f + .15f * sit + .17f * stand, z * .15f));
            float fov = 47f + 3f * sit + 7f * stand;
            if (!sofaFromSeat)
            {
                Vector3 eyes = EyeLine();
                if (sofaTime < .08f) sleepingFace = eyes;
                else sleepingFace = Vector3.SmoothDamp(sleepingFace, eyes, ref faceSpeed,
                    rise > 0f ? .17f : .4f, 2f, dt);
                Vector3 offset = SleepingOffset(sofaTime, out float wide, out float sleepLens);
                // Find his expression before following the elbow push. The lens
                // stays on the hand and cheek through the two small rubs.
                float gather = SleepEase(rise, 0f, .16f);
                offset = Vector3.Lerp(offset, new Vector3(.72f, .43f, .34f), gather);
                wide = Mathf.Lerp(wide, .21f, gather);
                sleepLens = Mathf.Lerp(sleepLens, 36f, gather);
                Vector3 framing = home.Room.forward * Mathf.Lerp(.045f, .62f, wide)
                    - Vector3.up * Mathf.Lerp(.035f, .105f, wide);
                eye = Vector3.Lerp(sleepingFace + home.Room.TransformDirection(offset), eye, open);
                aim = Vector3.Lerp(sleepingFace + framing, aim, open);
                fov = Mathf.Lerp(sleepLens, fov, open);
            }
            Quaternion rotation = Quaternion.LookRotation(aim - eye);
            float aspect = Mathf.Max(.64f, controlledCamera.aspect);
            // Frame the eyes vertically. Only the wide shot needs extra
            // vertical coverage on narrow displays to keep both armrests.
            if (aspect < 16f / 9f && open > 0f)
                fov = Mathf.Lerp(fov, Mathf.Min(100f, Camera.HorizontalToVerticalFieldOfView(
                    Camera.VerticalToHorizontalFieldOfView(fov, 16f / 9f), aspect)), open);
            float hand = Mathf.Lerp(.14f, 1f, open);
            float fromClock = 1f;
            if (clock || sofaFromSeat)
            {
                float weight = clock ? HomeShowerCameraPath.Ease((time - 2.35f) / 2.65f)
                    : Mathf.SmoothStep(0f, 1f, time / HomeBedInteraction.WakeStandSeconds);
                eye = Vector3.Lerp(sofaSource.position, eye, weight);
                rotation = Quaternion.Slerp(sofaSource.rotation, rotation, weight);
                fov = Mathf.Lerp(sofaLens, fov, weight);
                if (clock) fromClock = weight;
                else hand *= weight;
            }
            Vector3 drift = ShoulderMotion(clock ? time - HomeOpeningTimeline.LockedClockSeconds : time,
                out Vector3 angles);
            eye += rotation * drift * hand;
            rotation *= Quaternion.Euler(angles * hand);
            SetFixedPose(eye, rotation, fov);
            if (!sofaFromSeat)
            {
                Vector3 subject = clock ? Vector3.Lerp(home.AlarmClock.transform.position, sleepingFace, fromClock)
                    : sleepingFace;
                CinematicDepthOfField.SetOwnedFocusDistance(this,
                    Vector3.Dot(subject - eye, rotation * Vector3.forward));
                if (open >= 1f) CinematicDepthOfField.EndOwned(this, false);
            }
        }

        private void WalkAroundSofa()
        {
            Transform eye = controlledCamera.transform;
            sofaSource = new Pose(eye.position, eye.rotation);
            sofaLens = controlledCamera.fieldOfView;
            arcOrigin = followTarget.position;
            Vector3 offset = eye.position - arcOrigin;
            arcStartAngle = Mathf.Atan2(offset.z, offset.x) * Mathf.Rad2Deg;
            // Leave the bedside through the open aisle by his feet. The final
            // bearing is the hero's, never the pre-sleep orbit across the room.
            targetYaw = followTarget.eulerAngles.y;
            targetPitch = interiorPitch;
            ClearFixedPose();
            eye.SetPositionAndRotation(sofaSource.position, sofaSource.rotation);
            controlledCamera.fieldOfView = sofaLens;
            arcEndAngle = arcStartAngle + 160f;
            arcElapsed = 0f;
            WalkingAroundSofa = mouseLookResetPending = true;
        }

        private void AdvanceSofaArc(float dt, Vector3 previousEye)
        {
            Transform eye = controlledCamera.transform;
            Vector3 live = eye.position;
            Quaternion liveAim = eye.rotation;
            float liveLens = controlledCamera.fieldOfView;
            arcElapsed += Mathf.Min(dt, .05f);
            float t = Mathf.Clamp01(arcElapsed / 2.55f);
            float travel = Mathf.SmoothStep(0f, 1f, t);
            Vector3 root = followTarget.position;
            Vector3 start = sofaSource.position - arcOrigin;
            Vector3 end = live - root;
            arcEndAngle += Mathf.DeltaAngle(arcEndAngle, Mathf.Atan2(end.z, end.x) * Mathf.Rad2Deg);
            float angle = Mathf.Lerp(arcStartAngle, arcEndAngle, travel) * Mathf.Deg2Rad;
            float radius = Mathf.Lerp(new Vector2(start.x, start.z).magnitude,
                new Vector2(end.x, end.z).magnitude, travel);
            float stride = Mathf.Sin(t * Mathf.PI);
            float height = Mathf.Lerp(start.y, end.y, travel) -
                stride * (.13f + .028f * Mathf.Cos(arcElapsed * 11f));
            Vector3 goal = root + new Vector3(Mathf.Cos(angle) * radius, height, Mathf.Sin(angle) * radius);
            // A player already walking east can carry the arc into the sealed
            // corner. Shorten its radius against geometry before sweeping the step.
            Vector3 chest = root + Vector3.up * 1.38f;
            goal = ConstrainContextualCamera(chest, goal);
            Vector3 eyePoint = SweepPassage(previousEye, Vector3.MoveTowards(previousEye, goal, 6f * dt));
            Vector3 firstAim = start + sofaSource.rotation * Vector3.forward * 2.51f;
            Vector3 focus = root + Vector3.Lerp(firstAim, Vector3.up * 1.38f,
                Mathf.SmoothStep(0f, 1f, t * 2.5f));
            Quaternion pan = Quaternion.LookRotation(focus - eyePoint);
            pan *= Quaternion.Euler(0f, 0f, stride * (-1.35f + .28f * Mathf.Sin(arcElapsed * 6f)));
            Quaternion aim = Quaternion.Slerp(sofaSource.rotation, pan, Mathf.SmoothStep(0f, 1f, t * 4f));
            aim = Quaternion.Slerp(aim, liveAim, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.63f, 1f, t)));
            eye.SetPositionAndRotation(eyePoint, aim);
            controlledCamera.fieldOfView = Mathf.Lerp(sofaLens, liveLens, travel);
            if (t < 1f) return;
            WalkingAroundSofa = false;
            settlingShoulder = (eyePoint - live).sqrMagnitude > .00001f;
        }
    }
}
