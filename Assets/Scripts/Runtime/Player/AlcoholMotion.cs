using UnityEngine;

namespace BarPromenade
{
    // Last real swallow, in seconds of free recovery. Debug level changes are not sips.
    internal struct AlcoholCourse
    {
        private float recent, rush;
        internal float Fresh => Mathf.SmoothStep(0, 1, recent / 48f);
        internal float RapidSips => rush;
        internal float AfterSip => AlcoholMotion.Pulse(48 - recent, .65f, 1.28f, 2.18f);

        internal void Swallow()
        {
            rush = Mathf.Clamp01(rush + Mathf.InverseLerp(36, 48, recent) * .65f);
            recent = 48;
        }

        internal void Advance(float seconds)
        {
            recent = Mathf.Max(0, recent - seconds);
            rush = Mathf.Max(0, rush - seconds / 24f);
        }
    }

    internal static class AlcoholMotion
    {
        internal static float DexterityLoss => Smooth(.2f, 1, GameSessionState.IntoxicationLevel * .01f);
        internal static float Excess => Smooth(IntoxicationStageRules.MaximumLevel,
            GameSessionState.BlackoutThreshold - 1, GameSessionState.AlcoholLoad);

        internal static float Smooth(float lo, float hi, float t) =>
            Mathf.SmoothStep(0, 1, Mathf.InverseLerp(lo, hi, t));

        internal static float Pulse(float t, float start, float peak, float end) =>
            Smooth(start, peak, t) * (1 - Smooth(peak, end, t));

        // Small pairs of contractions. Ends at rest, including across a clock wrap.
        internal static float Doublet(float t) => Pulse(t, 0, .11f, .36f) + .68f * Pulse(t, .42f, .51f, .84f);
    }

    // Sample achieved travel, excluding the balance correction itself. A turn at
    // constant speed still has lateral acceleration. The accumulated velocity
    // error is bounded even for an instantaneous reversal against a wall.
    internal struct TravelInertia
    {
        private bool ready;
        private Vector3 previous, lag;
        private Vector3 heading;
        private float pivot;
        internal Vector2 Lean { get; private set; }
        internal float Pivot => pivot;

        internal Vector2 Sample(Vector3 velocity, Vector3 forward, float dose, float dt)
        {
            if (dt <= 0) return default;
            if (!ready || dt > .2f || dose <= .2f)
            {
                this = default;
                ready = dose > .2f;
                previous = velocity;
                heading = forward;
                return default;
            }
            float loss = AlcoholMotion.Smooth(.2f, 1, dose);
            float keep = Mathf.Exp(-dt / .19f);
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            float turn = Vector3.Dot(heading, right);
            pivot = pivot * keep + Mathf.Clamp(turn / dt, -3, 3) * (1 - keep) * loss;
            heading = forward;
            Vector3 delta = previous - velocity;
            previous = velocity;
            lag = Vector3.ClampMagnitude(lag * keep + delta * ((1 - keep) * .19f / dt), 1.75f);
            Vector2 local = new Vector2(Vector3.Dot(lag, right), Vector3.Dot(lag, forward));
            // Let him start and back up cautiously. Braking sends him forward.
            if (Vector3.Dot(lag, velocity) < 0) local *= .42f;
            Lean = Vector2.ClampMagnitude((local * loss + Vector2.right * (.13f * pivot)), 1.4f);
            return Lean * (.24f * dt);
        }
    }
}
