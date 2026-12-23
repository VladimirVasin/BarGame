using UnityEngine;

namespace BarPromenade
{
    /// <summary>Planar stance on the moving rig. Ground height and sole pitch stay with the probe.</summary>
    internal struct StrideSupport
    {
        private struct Contact
        {
            public Vector3 Anchor, Correction;
            public bool Planted;
            public void Sample(Vector3 ankle, Vector3 travel, float phase, float run, float weight, float limit)
            {
                float end = Mathf.Lerp(.50f, .32f, run);
                float fade = end * .22f;
                if (phase >= end || weight <= .001f)
                {
                    this = default;
                    return;
                }
                if (!Planted)
                {
                    // On the approach to heel strike lead a long step slightly.
                    // A partial first step after pooling starts directly under the boot.
                    Anchor = ankle + travel * (1f - Mathf.Clamp01(phase / fade));
                    Planted = true;
                }
                Vector3 shift = Anchor - ankle;
                shift.y = 0f;
                shift = Vector3.ClampMagnitude(shift, limit);
                // An obstructed turn may exhaust the available reach. Let the anchor
                // follow the limit, so reversing direction does not drag the knee.
                Anchor = ankle + shift;
                float inOut = Mathf.Min(phase, end - phase) / fade;
                Correction = shift * (Mathf.SmoothStep(0f, 1f, inOut) * weight);
            }
        }

        private Contact left, right;
        private PlayerFootContactSolver streetLeft, streetRight;
        private Vector3 previousRoot, previousForward;
        private int gait;
        private float previousPhase;
        public Vector3 Offset(int index) => index == 0 ? left.Correction : right.Correction;

        public Vector3 Residual(int index, Transform ankle, float surface)
        {
            if (gait != -1) return Vector3.zero;
            return index == 0 ? streetLeft.Residual(ankle,surface) : streetRight.Residual(ankle,surface);
        }

        public bool Street => gait == -1;
        public float Load(int index) => index == 0 ? streetLeft.Load : streetRight.Load;
        public float Yaw(int index) => gait != -1 ? 0f : index == 0 ? streetLeft.Yaw : streetRight.Yaw;

        public void AdvanceStreet(Transform root, Transform a, Transform b, Vector3 forwardA, Vector3 forwardB, Vector3 upA, Vector3 upB,
            float phase, float run, float weight, float dt, bool turning, bool rest,
            BoxCollider tread, bool descending, in Player3DProceduralLayerInput input)
        {
            if (!root || !a || !b || dt <= 0f) return;
            if (gait != -1 || (root.position - previousRoot).sqrMagnitude > .49f || dt > .2f ||
                Vector3.Dot(previousForward, root.forward) < .7f)
                streetLeft = streetRight = default;
            gait = -1;
            previousRoot = root.position;
            previousForward = root.forward;
            Vector3 l = Vector3.zero, r = Vector3.zero;
            if (tread && input.ForwardGait)
            {
                l = root.right * input.LeftFootOffsetLocal.x + root.forward * input.LeftFootOffsetLocal.y;
                r = root.right * input.RightFootOffsetLocal.x + root.forward * input.RightFootOffsetLocal.y;
            }
            float lead = phase < .5f ? 1f : -1f;
            streetLeft.Support(a, forwardA, upA, phase, run, weight, dt, turning, rest, tread, descending, l, lead);
            streetRight.Support(b, forwardB, upB, Mathf.Repeat(phase + .5f, 1f), run, weight, dt,
                turning, rest, tread, descending, r, -lead);
            left.Correction = streetLeft.Correction;
            right.Correction = streetRight.Correction;
        }

        public void Advance(Transform root, Transform leftFoot, Transform rightFoot,
            Player3DLocomotionState state, float phase, float run, float weight, float delta, bool longStride)
        {
            if (!root || !leftFoot || !rightFoot || weight <= .001f || state == Player3DLocomotionState.Idle)
            {
                this = default;
                return;
            }
            if (delta <= 0f) return;
            int mode = state == Player3DLocomotionState.Run ? (int)Player3DLocomotionState.Walk : (int)state;
            Vector3 forward = root.forward;
            Vector3 displacement = root.position - previousRoot;
            displacement.y = 0f;
            float cycleDelta = Mathf.Repeat(phase - previousPhase, 1f);
            bool pivot = state == Player3DLocomotionState.TurnLeft || state == Player3DLocomotionState.TurnRight;
            bool reset = mode != gait || cycleDelta > .35f || delta > .16f ||
                displacement.sqrMagnitude > .49f || Vector3.Dot(previousForward, forward) < .7f ||
                (!pivot && displacement.sqrMagnitude < .0000001f);
            previousRoot = root.position;
            previousPhase = phase;
            previousForward = forward;
            gait = mode;
            if (reset)
            {
                left = right = default;
                return;
            }
            float travel = displacement.magnitude;
            float clipReach = Mathf.Lerp(.25f, .32f, run);
            float lead = Mathf.Clamp(travel * Mathf.Lerp(.25f, .16f, run) / Mathf.Max(.001f, cycleDelta)
                - clipReach * weight, 0f, longStride ? .21f : .17f);
            Vector3 anticipation = pivot || travel < .0001f ? Vector3.zero : displacement * (lead / travel);
            float limit = pivot ? .095f : Mathf.Lerp(longStride ? .245f : .21f, .24f, run);
            left.Sample(leftFoot.position, anticipation, phase, run, weight, limit);
            right.Sample(rightFoot.position, anticipation, Mathf.Repeat(phase + .5f, 1f), run, weight, limit);
        }
    }
}
