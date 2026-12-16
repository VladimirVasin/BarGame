using UnityEngine;
using Object = UnityEngine.Object;

namespace BarPromenade
{
    // One stem, on the real street rig. The rise clock drives both the shot and the
    // gesture. Sampling the bones again must never launch the flower a second time.
    internal sealed class BlackoutWakePoppy
    {
        internal const float Release = 2.28f;
        internal const float FollowThrough = 3.04f;
        private readonly AlcoholBlackout owner;
        private readonly NpcHandPose hands;
        private readonly Transform stem;
        private readonly Transform wrist;
        internal AnatomicalHandFrame Grip { get; }
        internal Vector3 StemAxis => stem.rotation * Quaternion.Inverse(imported) * Vector3.up;
        private readonly Material pigment;
        private readonly Quaternion imported;
        private readonly PlayerRiseModel rise;
        private Vector3 velocity, spin;
        private float flight;
        private bool landed;

        internal BlackoutWakePoppy(AlcoholBlackout owner, NpcHandPose hands, Transform stem,
            Material pigment, PlayerRiseModel rise)
        {
            this.owner = owner;
            this.hands = hands;
            this.stem = stem;
            this.pigment = pigment;
            this.rise = rise;
            imported = stem.rotation;
            // SmokingGrip curls index and middle finger around a thin shaft.
            // Only the smoking clips key the filter socket. Reconstruct the pad
            // centre from the fixed hand axes in tools/player_smoking_grip.py.
            var hand = hands.Hands[0].IsLeft ? hands.Hands[1] : hands.Hands[0];
            wrist = hand.Hand;
            Quaternion local = Quaternion.Inverse(wrist.rotation);
            Vector3 centre = hand.CentreAnchor.position;
            Vector3 palm = local * (hand.PalmAnchor.position - centre).normalized;
            Vector3 thumb = local * (hand.AxisAnchor.position - centre).normalized;
            Vector3 distal = Vector3.ProjectOnPlane(local * (centre - wrist.position), palm).normalized;
            Grip = new AnatomicalHandFrame(hands.GetAnatomicalFrame(false).PalmCentreInHand,
                distal, thumb, palm, distal * .081f + palm * .020f + thumb * .018f);
            rise.HasWakePoppy = true;
            hands.SetOwnedGrip(owner, false, 1f);
        }

        private float Seconds => rise.Stage == PlayerRiseStage.Seated ? rise.StageElapsed : Released ? FollowThrough : 0f;
        internal bool Posing => Seconds < FollowThrough;
        internal bool Released { get; private set; }
        internal bool Recoiling => Seconds >= 1.18f && Seconds < 2.56f;
        internal float Lift => Ramp(.06f, .99f);
        internal float Flinch => Ramp(1.44f, 1.97f) * (1f - Ramp(2.38f, 2.97f));
        internal float Fling => Ramp(2.01f, 2.45f);
        internal float ArmWeight => 1f - Ramp(2.48f, FollowThrough);
        internal float Look => Ramp(.08f, .65f) * (1f - Ramp(1.79f, 2.28f));
        internal float Inspect => Ramp(0f, .92f) * (1f - Ramp(2.01f, 2.89f));
        internal float Pan => Ramp(1.98f, 2.43f) * (1f - Ramp(2.43f, 3.03f));
        internal Vector3 Pinch => stem.position;
        internal Vector3 Bloom => stem.position + stem.rotation * Quaternion.Inverse(imported) * Vector3.up * .151f;

        private float Ramp(float a, float b) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a, b, Seconds));

        internal void Attach(Vector3 forward)
        {
            if (Released || !stem) return;
            Vector3 axis = wrist.rotation * Grip.ThumbDirectionInHand;
            stem.SetPositionAndRotation(wrist.position + wrist.rotation * Grip.CylinderCentreInHand,
                Quaternion.LookRotation(Vector3.ProjectOnPlane(forward, axis), axis) * imported);
            if (!stem.gameObject.activeSelf) stem.gameObject.SetActive(true);
        }

        internal void AfterPose(Transform actor)
        {
            if (!stem || landed || Seconds < Release) return;
            if (!Released)
            {
                Released = true;
                hands.ReleaseGrip(owner, false);
                velocity = actor.right * 2.45f + actor.forward * .74f + Vector3.up * .88f;
                spin = (actor.forward - actor.right * .45f).normalized;
            }
            // Advance only by new seated time. This also freezes the arc on pause.
            float dt = Seconds - Release - flight;
            if (dt <= 0f) return;
            flight += dt;
            Vector3 step = (velocity + Physics.gravity * (.5f * dt)) * dt;
            velocity += Physics.gravity * dt;
            if (Physics.SphereCast(stem.position, .038f, step.normalized, out var hit, step.magnitude,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                Vector3 along = Vector3.ProjectOnPlane(actor.right + actor.forward * .55f, hit.normal).normalized;
                stem.SetPositionAndRotation(hit.point + hit.normal * .032f,
                    Quaternion.LookRotation(hit.normal, along) * imported);
                landed = true;
                return;
            }
            stem.SetPositionAndRotation(stem.position + step,
                Quaternion.AngleAxis(-535f * dt, spin) * stem.rotation);
            if (Seconds >= FollowThrough) stem.gameObject.SetActive(false);
        }

        internal void Dispose()
        {
            if (!Released && hands) hands.ReleaseGrip(owner, false);
            if (stem) Object.Destroy(stem.gameObject);
            Object.Destroy(pigment);
        }
    }
}
