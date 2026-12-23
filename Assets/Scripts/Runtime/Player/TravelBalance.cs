using UnityEngine;

namespace BarPromenade
{
    // Only the scalar travels between scenes. The last stride belongs to the
    // current motor and must never cause a brake or trip after a handoff.
    internal struct TravelBalance
    {
        internal const float Limit = 100f;
        private const float Walk = 2f, Backwards = 2.5f, Run = 6f;
        private const float Brake = 5f, StepOver = 3f, StairTrip = 8f;
        private const float MaxTerrainAndTurn = 2.4f;
        private float sprintTime, peakSpeed, brakeWindow;
        private bool overEdge;

        internal static float Multiplier(int dose)
        {
            if (dose <= IntoxicationStageRules.BalanceThreshold) return 0;
            // Smooth the four boundaries around the nominal pace bands.
            return 1f + .5f * AlcoholMotion.Smooth(66, 74, dose)
                      + .5f * AlcoholMotion.Smooth(76, 84, dose)
                      + AlcoholMotion.Smooth(86, 94, dose)
                      + AlcoholMotion.Smooth(100, 110, dose);
        }

        internal static float Recovery(float hand, bool still, bool turning, float back)
        {
            float rest = still ? Mathf.Lerp(turning ? 6f : 8f, 12f, back) : 0;
            if (hand <= 0) return rest;
            float support = hand <= .13f ? 1f :
                hand <= .31f ? Mathf.Lerp(1, 3, Mathf.InverseLerp(.13f, .31f, hand)) :
                hand <= .56f ? Mathf.Lerp(3, 6, Mathf.InverseLerp(.31f, .56f, hand)) :
                hand <= .70f ? Mathf.Lerp(6, 8, Mathf.InverseLerp(.56f, .70f, hand)) :
                hand <= .76f ? Mathf.Lerp(8, 10, Mathf.InverseLerp(.70f, .76f, hand)) :
                    Mathf.Lerp(10, 14, Mathf.InverseLerp(.76f, .90f, hand));
            return still ? Mathf.Max(rest, support + 4f) : support;
        }

        // Signed effort: -1 reverse, 0 coasting, 1 walk, 2 sprint.
        // The caller has already excluded pause, cutscenes and unsupported feet.
        internal float Advance(float value, float dt, int dose, bool allowed, bool moving,
            float speed, float effort, float turn, float hand, float back, float climb,
            bool snow, bool obstacle, bool stumble)
        {
            if (dt <= 0) return value;
            float multiplier = Multiplier(dose);
            if (!moving || hand > 0 || multiplier == 0 || !allowed)
            {
                this = default;
                overEdge = obstacle;
                float recovery = Recovery(hand, !moving, Mathf.Abs(turn) > .1f, back);
                if (multiplier == 0) recovery = Mathf.Max(recovery, 8);
                return Mathf.Max(0, value - recovery * dt);
            }

            float sprint = Mathf.Clamp01(effort - 1f);
            float rate = effort < 0 ? -effort * Backwards :
                effort > 0 ? Mathf.Min(effort, 1) * Walk + sprint * (Run - Walk) :
                Walk * Mathf.Clamp01(speed / PlayerLocomotionModel.Walk);
            float bend = AlcoholMotion.Smooth(.35f, 1, Mathf.Abs(turn));
            float terrain = climb > .18f ? 1.3f : climb < -.18f ? 1.6f : 1;
            if (snow) terrain *= 1.2f;
            float factor = Mathf.Min(MaxTerrainAndTurn, terrain * (1 + bend * (.4f + .4f * sprint)));

            float extra = stumble && Mathf.Abs(climb) > .18f ? StairTrip :
                obstacle && !overEdge ? StepOver : 0;
            overEdge = obstacle;
            // Arm once per sustained run. A slow coast, a full stop and
            // tapping Shift cannot generate repeated braking impulses.
            if (sprint > .5f)
            {
                sprintTime += dt;
                peakSpeed = speed;
                brakeWindow = sprintTime >= .25f ? .35f : 0;
            }
            else
            {
                sprintTime = 0;
                if (brakeWindow > 0 && peakSpeed - speed > .65f)
                {
                    extra += Brake;
                    brakeWindow = 0;
                }
                brakeWindow = Mathf.Max(0, brakeWindow - dt);
            }
            return Mathf.Min(Limit, value + dt * rate * multiplier * factor + extra);
        }
    }
}
