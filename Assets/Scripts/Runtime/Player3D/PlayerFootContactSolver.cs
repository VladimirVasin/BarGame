using UnityEngine;

namespace BarPromenade
{
    internal struct PlayerFootContactSolver
    {
        private Vector3 Anchor;
        private bool Planted;
        public Vector3 Correction;
        private Vector3 heading;
        private float releaseTime, lastPhase;
        private Vector3 releaseFrom;
        public float Yaw;
        private Vector3 worldPatch, localPatch;
        private float patchWeight;
        private bool hasPatch, wasResting;
        internal float Load { get; private set; }

        // The first solve handles clearance and reach. A pitch change can
        // still sweep the tread in XZ even with a stationary ankle. Transport
        // a point on the loaded sole in the final boot frame to remove that
        // residual without touching ground height or the authored toe roll.
        internal Vector3 Residual(Transform ankle, float surface)
        {
            if (patchWeight <= 0f) { hasPatch = false; return Vector3.zero; }
            if (!hasPatch)
            {
                worldPatch = ankle.position;
                worldPatch.y = surface;
                localPatch = ankle.InverseTransformPoint(worldPatch);
                hasPatch = true;
                return Vector3.zero;
            }
            Vector3 error = worldPatch - ankle.TransformPoint(localPatch);
            error.y = 0f;
            return Vector3.ClampMagnitude(error, .045f) * patchWeight;
        }

        // The heel establishes a world point. Transfer it along the same
        // sole as the centre of pressure moves towards the toe. During
        // push-off the boot can roll about that point without skating.
        public void Support(Transform ankle, Vector3 forward, Vector3 up, float phase, float run,
            float weight, float dt, bool turning, bool rest, BoxCollider tread, bool descending, Vector3 disorder, float lead)
        {
            float end = turning ? .51f : Mathf.Lerp(.515f, .315f, run);
            float u = phase / end;
            bool loaded = (rest || u < 1f) && weight > .001f;
            // A sprint has fewer frames of support. Start rolling off the
            // forefoot earlier so the ankle can accelerate into the swing.
            float pushOff = turning ? 0f : Mathf.InverseLerp(.45f, 1f, run);
            float releaseStart = Mathf.Lerp(.72f, .54f, pushOff);
            patchWeight = rest || turning ? 0f : weight * Mathf.SmoothStep(0f,1f,
                Mathf.InverseLerp(.15f,.24f,u)) * (1f-Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(releaseStart-.02f,.94f,u)));
            if (phase < lastPhase || patchWeight <= 0f) hasPatch = false;
            float load = rest ? 1f : Mathf.Max(
                Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.91f,1f,phase)),
                1f-Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(releaseStart-.03f,1f,u)));
            Load = load * weight;
            var flat = Vector3.ProjectOnPlane(forward, Vector3.up).normalized;
            // A released toe may still have an old anchor when the clip
            // settles. Transfer only the remaining offset into double support.
            if (rest != wasResting)
            {
                Planted = false;
                releaseTime = 0f;
                releaseFrom = Correction;
                wasResting = rest;
            }
            if (!loaded || (phase < lastPhase - .5f && !rest))
            {
                if (Planted) { releaseTime = 0f; releaseFrom = Correction; }
                Planted = false;
            }
            lastPhase = phase;
            if (!loaded)
            {
                releaseTime += dt;
                Correction = releaseFrom * Mathf.SmoothStep(1f, 0f, releaseTime / .095f);
                Yaw = Mathf.MoveTowards(Yaw, 0f, 156f * dt);
                return;
            }
            if (!Planted)
            {
                Anchor = ankle.position - up * .095f + Correction;
                if (tread && !turning)
                {
                    // Seat the middle of the sole on a tread once at
                    // touchdown. Keep that world anchor until toe-off.
                    Transform frame = tread.transform;
                    Vector3 centre = frame.TransformPoint(tread.center);
                    Vector3 scale = Vector3.Scale(tread.size, frame.lossyScale);
                    float edge = Mathf.Max(0f, scale.x * .5f - .12f);
                    Vector3 mid = Anchor + flat * (.5f * Player3DFootGroundProbe.ToeDistance);
                    Vector3 wish = mid + Vector3.ClampMagnitude(disorder, .085f) - centre;
                    float across = Mathf.Clamp(Vector3.Dot(wish, frame.right), -edge, edge);
                    float along = Vector3.Dot(wish, frame.forward);
                    // At rest split the stance around the capsule, with
                    // the leading foot uphill only when facing up.
                    float facing = Mathf.Sign(Vector3.Dot(flat, frame.forward));
                    // The descending phase already selected the landing
                    // tread. Boot swing or sway must not pick its neighbour.
                    float step = descending ? 0f : rest ? (lead * facing > 0f ? 0f : -1f) : Mathf.Round(along / scale.z);
                    Vector3 seat = centre + frame.right * across + frame.forward * (step * scale.z);
                    seat.y = mid.y;
                    Anchor += Vector3.ClampMagnitude(seat - mid, rest ? .19f : .11f);
                }
                heading = Quaternion.AngleAxis(Yaw, Vector3.up) * flat;
                Planted = true;
            }
            float swivel = Vector3.SignedAngle(flat, heading, Vector3.up);
            float limit = turning ? 26f : 16f;
            float release = rest ? 1f : 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(releaseStart, 1f, u));
            float contact = release * weight;
            Yaw = Mathf.MoveTowards(Yaw, Mathf.Clamp(swivel, -limit, limit) * contact, 156f * dt);
            Vector3 sole = Quaternion.AngleAxis(Yaw,Vector3.up) * forward;
            float pivot = rest ? 0f : Mathf.SmoothStep(-.065f, .14f, u);
            var shift = Anchor - ankle.position + Quaternion.AngleAxis(Yaw,Vector3.up) * up * .095f + (heading - sole) * pivot;
            shift.y = 0f;
            var clipped = Vector3.ClampMagnitude(shift, turning ? .135f : Mathf.Lerp(.21f, .255f, run));
            Anchor += clipped - shift;
            Correction = Vector3.MoveTowards(Correction, clipped * contact, Mathf.Lerp(1.6f, 3.6f, run) * dt);
        }
    }
}
