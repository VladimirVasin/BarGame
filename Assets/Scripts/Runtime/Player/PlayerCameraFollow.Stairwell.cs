using UnityEngine;

namespace BarPromenade
{
    public sealed partial class PlayerCameraFollow
    {
        private StairwellInteriorRoot stairwell;
        private float manualStairLook;

        private void AdvanceStairwellOrbit(Vector2 input, float dt)
        {
            if (aimTransitionActive || CombatBodyFocusActive || FocusOverrideWeight > .001f) return;
            var plan = stairwell.Layout;
            Vector3 root = followTarget.position;
            // The shoulder tucks in along the last part of either door approach.
            // Slabs, soffits and rails are colliders, so use the full boom sweep
            // on every floor rather than limiting the lens to one ceiling height.
            bool apartment = root.y > plan.MiddleElevation;
            Vector3 dock = apartment ? plan.ApartmentDoorActionRoot : plan.StreetDoorActionRoot;
            float facing = Vector3.Dot(followTarget.forward, apartment ? Vector3.right : Vector3.back);
            float approach = Mathf.SmoothStep(0f, 1f,
                Mathf.InverseLerp(1.12f, .32f, Vector3.Distance(root, dock)) * Mathf.Clamp01(facing));
            DoorApproach = Mathf.MoveTowards(DoorApproach, approach, 2.4f * dt);

            if (stairwell.DoorAttempt)
            {
                // Look over the working shoulder, leaving the latch in view.
                var action = stairwell.AnimatedInteraction;
                float side = action.Phase == PlayerAnimatedInteractionPhase.Exiting
                    ? Mathf.SmoothStep(1f, 0f, action.PhaseProgress) : 1f;
                float yaw = stairwell.DoorAttempt.ViewYaw(side);
                targetYaw = Mathf.MoveTowardsAngle(targetYaw, yaw, 270f * dt);
                targetPitch = Mathf.MoveTowards(targetPitch, Mathf.Lerp(interiorPitch, 10f, side), 48f * dt);
                return;
            }

            if (stairwell.CatInteraction && stairwell.CatInteraction.OwnsExecution)
            {
                // Look past the left arm at the tin and the cat, then settle
                // behind the hero as the arm lowers.
                var action = stairwell.AnimatedInteraction;
                float side = action.Phase == PlayerAnimatedInteractionPhase.Exiting
                    ? Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(.15f, .8f, action.ClipProgress)) : 1f;
                float yaw = stairwell.CatFeedingPlan.EntryFacingLocalRotation.eulerAngles.y + 78f * side;
                targetYaw = Mathf.MoveTowardsAngle(targetYaw, yaw, 124f * dt);
                targetPitch = Mathf.MoveTowards(targetPitch, Mathf.Lerp(interiorPitch, 17f, side), 44f * dt);
                return;
            }

            manualStairLook = input.sqrMagnitude > .0001f ? 1.2f : Mathf.Max(0f, manualStairLook - dt);
            if (!OrbitInputEnabled || manualStairLook > 0f) return;
            if (stairwell.DescentBlocker && stairwell.DescentBlocker.IsTurningBack)
            {
                targetYaw = Mathf.MoveTowardsAngle(targetYaw, 0f, 158f * dt);
                targetPitch = Mathf.MoveTowards(targetPitch, interiorPitch, 46f * dt);
                return;
            }
            if (!WalkingView || walkingMotor.FreeSteering) return;
            // Follow tank turns through the switchback. Stay where the player
            // left the lens during a stationary inspection.
            if (walkingMotor.PlanarVelocity.sqrMagnitude < .0025f &&
                Mathf.Abs(walkingMotor.GaitYawRate) < 1f) return;
            targetYaw = Mathf.MoveTowardsAngle(targetYaw, followTarget.eulerAngles.y, 158f * dt);
            Vector3 gaze = Quaternion.AngleAxis(targetYaw, Vector3.up) * Vector3.forward;
            float pitch = interiorPitch + StairPitchOffset(plan.LowerFlight, root, gaze)
                + StairPitchOffset(plan.ApartmentFlight, root, gaze);
            targetPitch = Mathf.MoveTowards(targetPitch, ClampOrbitPitch(pitch), 46f * dt);
        }

        // Sample the continuous run, never the animated feet or individual nosings.
        // Anticipate the lip while approaching; release before the far landing.
        internal static float StairPitchOffset(in StairwellFlightPlan flight, Vector3 root, Vector3 gaze)
        {
            var offset = new Vector2(root.x, root.z) - flight.Start;
            float along = Vector2.Dot(offset, flight.Direction);
            float across = Mathf.Abs(offset.x * flight.Direction.y - offset.y * flight.Direction.x);
            if (across > flight.Width * .5f || along < -.9f || along > flight.RunLength + .9f) return 0f;
            float height = Mathf.Lerp(flight.BaseElevation, flight.TopElevation, along / flight.RunLength);
            // The apartment landing overlaps the foot of the ground flight in XZ.
            if (Mathf.Abs(root.y - height) > .45f) return 0f;
            float alignment = Vector2.Dot(new Vector2(gaze.x, gaze.z), flight.Direction);
            float ahead = along + .42f * alignment;
            float weight = Mathf.SmoothStep(0f, 1f,
                Mathf.InverseLerp(-.46f, .46f, Mathf.Min(ahead, flight.RunLength - ahead)));
            float incline = Mathf.Atan2(flight.StepRise, flight.StepDepth) * Mathf.Rad2Deg;
            return -alignment * incline * .64f * weight;
        }
    }
}
