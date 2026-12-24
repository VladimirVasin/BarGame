using UnityEngine;

namespace BarPromenade
{
    // A single sweep between arrival at the standing mark and the existing sit.
    // We never take ownership of the passenger transfer, root or feet.
    internal sealed class CityBenchWipe
    {
        internal const float Duration = 1.52f;
        private readonly Transform spine, arm, elbow, hand;
        private readonly AnatomicalHandFrame palm;
        private readonly Vector3 centre, across, forward;
        private Quaternion back, shoulder, lower, wrist;
        private bool applied, swept;
        internal float Time;

        internal CityBenchWipe(CityPedestrianPresentation body, CityBenchRestPoint point)
        {
            var registry = body.Registry;
            var hands = registry.GetComponentInChildren<NpcHandPose>(true);
            if (!hands) return;
            spine = CityPedestrianHandProps.FindSocket(registry.ModelRoot, "spine");
            hand = CityPedestrianHandProps.FindSocket(registry.ModelRoot, "hand.R");
            elbow = hand.parent;
            arm = elbow.parent;
            palm = hands.GetAnatomicalFrame(false);
            forward = -point.SitFacing;
            across = Vector3.Cross(Vector3.up, forward);
            centre = point.SeatPosition + Vector3.up * .025f - forward * .088f;
        }

        internal void Apply()
        {
            if (!spine || applied) return;
            applied = true;
            back = spine.localRotation;
            shoulder = arm.localRotation; lower = elbow.localRotation; wrist = hand.localRotation;
            float reach = Mathf.SmoothStep(0f, 1f, Mathf.Min(Time / .45f, (Duration - Time) / .42f));
            float stroke = Mathf.SmoothStep(-.095f, .25f, Mathf.InverseLerp(.45f, 1.10f, Time));
            spine.rotation = Quaternion.AngleAxis(65f * reach, across) * spine.rotation;
            if (!swept && Time >= .74f && Time < 1.12f)
            {
                swept = true;
                Vector3 contact = centre + across * stroke;
                if (CityWetSurfaceRegistry.CurrentWetness > .25f)
                    LocalAir.Scatter(contact, across * .88f + Vector3.up * .49f, LocalAir.Water, 9, .026f, .46f, .15f);
                else CityContactAir.Dust(contact, across * 2f, .13f, 5);
            }
            Quaternion pose = palm.ResolveHandRotation(Vector3.down, forward);
            LimbTwoBoneIk.Solve(arm, elbow, hand, palm.ResolveHandPosition(centre + across * stroke, pose),
                pose, arm.position + across * .4f - Vector3.up * .35f, reach, .99f, true);
        }

        internal void Restore()
        {
            if (!applied || !spine) return;
            spine.localRotation = back; arm.localRotation = shoulder;
            elbow.localRotation = lower; hand.localRotation = wrist;
            applied = false;
        }
    }
}
