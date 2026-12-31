using UnityEngine;

namespace BarPromenade
{
    // The room selector follows the feet. Only the operator takes the longer
    // route, through the free side of the opening and under the lintel.
    internal sealed class HomeBathroomPassage
    {
        private readonly PlayerCameraFollow follow;
        private readonly PlayerMotor motor;
        private readonly HomeCameraShot bath;
        private readonly Rect door;
        private readonly Vector3 sill;
        private Vector3 previous, velocity;
        private Vector3 lastEye, incomingVelocity;
        private float lastLens, lastStep, incomingZoom, carryTime;
        private uint teleport;
        private float progress, speed, approachVelocity, lensVelocity;
        private Pose start;
        private Quaternion aim;
        private float startLens;
        private bool leaving, finishForAction, crossed;
        internal bool Active { get; private set; }

        internal HomeBathroomPassage(PlayerCameraFollow follow, PlayerMotor motor,
            HomeCameraShot bath, HomeInteriorLayoutPlan layout)
        {
            this.follow = follow;
            this.motor = motor;
            this.bath = bath;
            door = layout.BathroomDoorway;
            sill = new Vector3(door.center.x - .1f, HomeBathroomBuilder.DoorHeight - .43f,
                layout.BathroomBounds.yMin);
            Reset();
        }

        internal void Reset()
        {
            Active = finishForAction = false;
            previous = motor ? motor.transform.position : default;
            teleport = motor ? motor.TeleportVersion : 0;
            lastStep = 0f;
            approachVelocity = follow.DoorApproach = 0f;
        }

        internal void FinishForAction() => finishForAction = true;

        internal bool Advance(bool inside, bool changed, float dt)
        {
            Vector3 hero = motor.transform.position;
            Vector3 motion = hero - previous;
            previous = hero;
            if (teleport != motor.TeleportVersion)
            {
                if (Active) follow.ClearFixedPose();
                Reset();
                return false;
            }
            if (follow.PresentationSuspended || GameTimeScaleRuntime.IsPaused ||
                PauseMenuController.IsAnyPaused || dt <= 0f)
            {
                lastStep = 0f;
                return Active;
            }

            float depth = hero.z - sill.z;
            float lateral = Mathf.Abs(hero.x - sill.x);
            bool aligned = lateral < door.width * .53f;
            if (!Active)
            {
                bool inbound = motion.z > .0001f && motion.z > Mathf.Abs(motion.x) * .7f;
                float approach = aligned && !inside && !follow.FixedPoseActive &&
                    (inbound || motion.sqrMagnitude < .00001f && follow.DoorApproach > .01f)
                    ? HomeShowerCameraPath.Ease(Mathf.InverseLerp(-1.6f, -.1f, depth)) : 0f;
                follow.DoorApproach = Mathf.SmoothDamp(follow.DoorApproach, approach,
                    ref approachVelocity, .17f, Mathf.Infinity, dt);
                bool headingOut = inside && aligned && depth < 1.35f && motion.z < -.0001f &&
                    follow.FixedFocus.Enabled && follow.OrbitInputEnabled;
                // Take the shoulder before the ordinary boom reaches the ajar leaf.
                bool headingIn = !inside && aligned && depth > -.87f && inbound &&
                    !follow.FixedPoseActive && follow.OrbitInputEnabled;
                if (!changed && !headingOut && !headingIn)
                {
                    // Sample the actual shoulder, including its wall clearance.
                    lastEye = follow.Camera.transform.position;
                    lastLens = follow.Camera.fieldOfView;
                    lastStep = follow.FixedPoseActive ? 0f : dt;
                    return false;
                }
                leaving = headingOut || changed && !inside;
                crossed = false;
                Active = true;
                start = new Pose(follow.Camera.transform.position, follow.Camera.transform.rotation);
                startLens = follow.Camera.fieldOfView;
                aim = start.rotation;
                float rate = headingIn && lastStep > .0001f ? 1f / lastStep : 0f;
                incomingVelocity = Vector3.ClampMagnitude((start.position - lastEye) * rate, 2.65f);
                incomingZoom = Mathf.Clamp((startLens - lastLens) * rate, -15f, 15f);
                carryTime = 0f;
                progress = speed = lensVelocity = approachVelocity = follow.DoorApproach = 0f;
                velocity = Vector3.zero;
            }

            // The player can wait, back up, or change direction mid-arc.
            // Keep the same curve and its velocity on reversal.
            crossed |= changed;
            float wanted;
            if (leaving)
                wanted = inside ? Mathf.InverseLerp(1.36f, -.42f, depth) : 1f;
            else if (inside)
                wanted = Mathf.Lerp(.34f, 1f, Mathf.InverseLerp(.17f, .83f, depth));
            else
                wanted = crossed || !aligned ? 0f : .34f * Mathf.InverseLerp(-.88f, .17f, depth);
            if (inside && (finishForAction || !aligned)) wanted = leaving ? 0f : 1f;
            dt = Mathf.Min(dt, .05f);
            // The feet can cross in one stride. Give the operator time to walk
            // through the opening, then settle into the corner at his own pace.
            progress = Mathf.SmoothDamp(progress, wanted, ref speed,
                leaving ? .27f : .32f, leaving ? .78f : .68f, dt);
            float t = Mathf.Clamp01(progress);
            Vector3 eye = follow.Camera.transform.position;
            // Carry the final step while the spline accelerates. Move both the
            // spring and its origin, and sweep the combined step from the real eye.
            float carry = dt * (1f - Mathf.SmoothStep(0f, 1f, (carryTime + .5f * dt) / .5f));
            carryTime += dt;
            Vector3 stride = incomingVelocity * carry;
            start.position += stride;
            startLens = Mathf.Clamp(startLens + incomingZoom * carry, 20f, 100f);
            Vector3 goal = leaving ? Exit(t) : Enter(t);
            Vector3 next = Vector3.SmoothDamp(eye + stride, goal, ref velocity, .14f, 2.65f, dt);
            Vector3 accepted = follow.SweepPassage(eye, next);
            if ((accepted - next).sqrMagnitude > .000001f)
            {
                // An oblique orbit can put the starting eye beside the jamb.
                // Slide towards the clear lane before trying to cross again.
                velocity = Vector3.zero;
                incomingVelocity = Vector3.zero;
                // Approach a blocked leaf from its free end on the room side.
                float clearZ = eye.x > door.xMax - .36f && eye.z < sill.z
                    ? Mathf.Min(eye.z, door.yMin - .81f) : eye.z;
                Vector3 lane = new Vector3(sill.x, sill.y, clearZ);
                accepted = follow.SweepPassage(eye, Vector3.MoveTowards(eye, lane, 2.8f * dt));
                if ((accepted - eye).sqrMagnitude < .000001f && clearZ < eye.z)
                    accepted = follow.SweepPassage(eye, eye + Vector3.back * (2.8f * dt));
            }

            Vector2 offset = bath.Focus.Resolve(bath.Position, bath.Rotation, bath.FieldOfView,
                follow.Camera.aspect, hero);
            Quaternion rest = FixedCameraFocus.Compose(bath.Rotation, offset);
            float roll = follow.CinematicMotionEnabled ? .6f * Mathf.Sin(t * Mathf.PI) : 0f;
            float turn = HomeShowerCameraPath.Ease(Mathf.InverseLerp(.27f, .99f, t));
            Quaternion rotation;
            float lens;
            if (leaving)
            {
                // Turn while he approaches, before the operator has finished
                // stepping out of the corner. Follow his height under the lens.
                Vector3 angles = rest.eulerAngles;
                float pan = Mathf.SmoothStep(0f, 1f, Mathf.Max(t, wanted) / .72f);
                Vector3 chest = hero + Vector3.up * 1.35f - accepted;
                float reach = new Vector2(chest.x, chest.z).magnitude;
                float down = Mathf.Atan2(-chest.y, Mathf.Max(.3f, reach)) * Mathf.Rad2Deg;
                float track = Mathf.SmoothStep(0f, 1f, t / .2f) *
                    (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.58f, .9f, t)));
                float pitch = Mathf.Lerp(Mathf.Lerp(angles.x, 13f, turn), down, track);
                rotation = Quaternion.Euler(pitch, Mathf.LerpAngle(angles.y, 180f, pan), -roll);
                lens = Mathf.Lerp(bath.FieldOfView, follow.FollowFieldOfView, turn);
            }
            else
            {
                float align = HomeShowerCameraPath.Ease(t / .56f);
                Quaternion through = Quaternion.Euler(17f, 2f, roll);
                rotation = Quaternion.Slerp(Quaternion.Slerp(start.rotation, through, align),
                    rest, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.38f, 1f, t)));
                lens = Mathf.Lerp(Mathf.Lerp(startLens, 70f, align), bath.FieldOfView, turn);
            }
            // Start from the actual focused frame, including the bathroom pan.
            // Let the turn trail the step and ease off before handing back control.
            float angle = Quaternion.Angle(aim, rotation);
            float blend = 1f - Mathf.Exp(-dt / (leaving ? .11f : .15f));
            aim = Quaternion.Slerp(aim, rotation, Mathf.Min(blend, 118f * dt / Mathf.Max(angle, .001f)));
            float currentLens = Mathf.Clamp(follow.Camera.fieldOfView + incomingZoom * carry, 20f, 100f);
            lens = Mathf.SmoothDamp(currentLens, lens, ref lensVelocity, .19f, 19f, dt);
            follow.SetFixedPose(accepted, aim, lens);

            bool endsInside = inside && wanted == (leaving ? 0f : 1f);
            bool endsOutside = !inside && wanted == (leaving ? 1f : 0f);
            // If he backed out before we settled, meet his live shoulder as
            // soon as both have cleared the jamb. The old orbit may be metres away.
            if (endsOutside && !leaving && crossed && t < .34f && accepted.z < door.yMin - .12f)
            {
                Reset();
                follow.EndBathroomPassage(false);
                return true;
            }
            if ((!endsInside && !endsOutside) || Mathf.Abs(t - wanted) > .005f ||
                (accepted - goal).sqrMagnitude > .0001f) return true;
            if (Quaternion.Angle(aim, rotation) > .5f) return true;
            // The moving target can still be centimetres from the actual mount.
            if (endsInside && !leaving && (accepted - bath.Position).sqrMagnitude > .002f * .002f)
                return true;
            if (endsInside && (Quaternion.Angle(aim, rest) > .5f ||
                Mathf.Abs(lens - bath.FieldOfView) > .2f)) return true;
            Reset();
            if (endsInside)
            {
                follow.SetFixedPose(bath.Position, bath.Rotation, bath.FieldOfView);
                follow.SetFixedFocus(bath.Focus);
            }
            else follow.EndBathroomPassage(leaving);
            return true;
        }

        private Vector3 Enter(float t)
        {
            // As at the shower curtain, the lens travels through two guides.
            // Match the tangent at the sill, then rise only inside the room.
            Vector3 tangent = Vector3.forward * .82f;
            if (t < .5f)
                return Arc(start.position, Vector3.Lerp(start.position, sill, .42f),
                    sill - tangent / 3f, sill, t * 2f);
            // Take the last half-step just beyond the mount, then lower the lens
            // as the operator braces against the wall.
            return Arc(sill, sill + tangent / 3f, bath.Position + new Vector3(0f, .27f, .34f),
                bath.Position, t * 2f - 1f);
        }

        private Vector3 Exit(float t)
        {
            Vector3 pivot = sill + new Vector3(.04f, .18f, .76f);
            if (t < .5f)
                return Arc(bath.Position, bath.Position + new Vector3(0f, .2f, .53f),
                    pivot + Vector3.up * .28f, pivot, t * 2f);
            return Arc(pivot, pivot - Vector3.up * .28f, sill + Vector3.forward * .3f,
                sill - Vector3.forward * .52f, t * 2f - 1f);
        }

        private static Vector3 Arc(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float t)
        {
            float u = 1f - t;
            return u * u * u * a + 3f * u * u * t * b + 3f * u * t * t * c + t * t * t * d;
        }
    }
}
