using UnityEngine;

namespace BarPromenade
{
    public enum ResidentGait { Authored, Ordinary, Tired, Confident, Restless, Slow, Heavy, Careful, Energetic }

    public sealed partial class VillageResidentPresentation
    {
        public ResidentGait Gait { get; private set; }
        private float sleeveClearance, stature;
        internal float BreathOffset => breathPhase;

        // Work, stance and social attention have separate owners. This pass only
        // touches a fresh free sample and never restarts a route or a clip clock.
        private void ApplyGait(float seconds, float cycles, float moving, float weight,
            Vector3 across, Vector3 forward, float detail, bool street)
        {
            if (Gait == ResidentGait.Authored) return;
            var (pitch, rock, swivel, arms, lag, glance) = Gait switch
            {
                ResidentGait.Tired => (3.5f, 2f, 1f, -5f, .48f, .71f),
                ResidentGait.Confident => (-1.4f, .85f, 3f, 4f, .07f, 1.08f),
                ResidentGait.Restless => (1.6f, .95f, 2f, 1f, .09f, 1.76f),
                ResidentGait.Slow => (.8f, 2.3f, .8f, -4f, .63f, .63f),
                ResidentGait.Heavy => (2.5f, 3.1f, 2.6f, -2f, .37f, .78f),
                ResidentGait.Careful => (4f, 1.6f, .45f, -6f, .28f, .89f),
                ResidentGait.Energetic => (2f, .7f, 3.7f, 5.6f, .03f, 1.32f),
                _ => (0f, .94f, 1.35f, 0f, .16f, 1f)
            };
            float angle = Mathf.Repeat(cycles, 1f) * 6.283185f;
            float support = Mathf.Sin(angle - lag) * moving;
            float transfer = Mathf.Cos(angle - lag) * moving;
            float bob = Mathf.Sin(2f * angle - lag) * moving;
            float rest = (1f - moving) * weight * detail;
            float life = seconds * glance + breathPhase * 3.2f;
            float shift = Mathf.Sin(life * .62f) * rest;
            float shoulder = (.75f * shift + weight * rock * support) * stature;
            spine.rotation = Quaternion.AngleAxis(shoulder, forward) *
                Quaternion.AngleAxis(swivel * transfer * weight, Vector3.up) *
                Quaternion.AngleAxis((pitch + bob * .66f) * moving * weight, across) * spine.rotation;
            float swing = arms * transfer * weight;
            float clearance = weight * sleeveClearance;
            leftUpperArm.rotation = Quaternion.AngleAxis(-clearance, forward) *
                Quaternion.AngleAxis(swing + shift, across) * leftUpperArm.rotation;
            rightUpperArm.rotation = Quaternion.AngleAxis(clearance, forward) *
                Quaternion.AngleAxis(-swing + .65f * shift, across) * rightUpperArm.rotation;
            if (detail <= .001f) return;
            float wrist = weight * detail * moving * Mathf.Sin(angle - .9f - lag) * 3.2f;
            leftHand.rotation = Quaternion.AngleAxis(wrist, across) * leftHand.rotation;
            rightHand.rotation = Quaternion.AngleAxis(-wrist, across) * rightHand.rotation;
            float look = Mathf.SmoothStep(0f, 1f, (Mathf.Sin(life * .87f) - .49f) * 2f);
            neck.rotation = Quaternion.AngleAxis(look * shift * 9f, Vector3.up) *
                Quaternion.AngleAxis(-.35f * shoulder, forward) * neck.rotation;
            if (!street || rest < .001f) return;

            // A hand at the side pocket or a brief reach to the jacket collar.
            // The interval derives from identity. Nobody starts a new action.
            float interval = 14f + breathPhase;
            float t = Mathf.Repeat(seconds + breathPhase * 2.2f, interval);
            bool pocket = t < 5f;
            float u = pocket ? t / 5f : (t - 8f) / 2.3f;
            if (u <= 0f || u >= 1f) return;
            float blend = Mathf.SmoothStep(0f, 1f, Mathf.Min(u, 1f - u) * 4.3f) * rest;
            Vector3 upper = rightUpperArm.position;
            float length = LimbTwoBoneIk.ChainLength(rightUpperArm, rightForearm, rightHand);
            Vector3 target = pocket
                ? upper + length * (.16f * forward - .75f * Vector3.up + .044f * across)
                : neck.position + length * (.24f * forward + .15f * across - .13f * Vector3.up);
            Vector3 elbow = upper + length * (.22f * across - .42f * Vector3.up + (pocket ? -.2f : .19f) * forward);
            Quaternion hand = Quaternion.AngleAxis(pocket ? 10f : -66f, across) * rightHand.rotation;
            LimbTwoBoneIk.Solve(rightUpperArm, rightForearm, rightHand, target, hand, elbow, blend, .985f, false);
        }

        private void ApplyCarryWeight(float seconds, float moving, float duration)
        {
            // The load keeps its two grips. Counterbalance the small spine motion
            // at both shoulders before world-space cart or prop contacts run.
            Vector3 axis = (rightUpperArm.position - leftUpperArm.position).normalized;
            Quaternion left = leftHand.rotation, right = rightHand.rotation;
            Vector3 l = leftGrip.position, r = rightGrip.position;
            float strain = .65f * Mathf.Sin(2f * seconds + breathPhase) +
                moving * (1.15f + .82f * Mathf.Cos(12.56637f * seconds / Mathf.Max(.01f, duration)));
            spine.rotation = Quaternion.AngleAxis(strain, axis) * spine.rotation;
            SolveArm(true, l, 1f, left, true);
            SolveArm(false, r, 1f, right, true);
        }
    }
}
