using UnityEngine;

namespace BarPromenade
{
    internal enum SeatSupport { Stool, Bench, Backed, Chair, Sofa, Pew, Board, Passenger }

    // Lean in degrees on the seat's right and forward axes. Correction can
    // overshoot. Only motion past the support boundary can commit a fall.
    internal sealed class SeatedBalance
    {
        private uint seed;
        private float paidAt = -10;
        private float age, phase, duration, strength, recovery, unrestricted, level, slip;
        private Vector2 direction, velocity, head, headVelocity;
        private int gesture;
        private bool caught;

        private Vector3 lastSeat, rideVelocity, rideLag;
        private bool rideSample, rideMoving;
        internal Vector2 PassengerLean { get; private set; }
        internal float Bump { get; private set; }

        // Differentiate the actual hip anchor, never the animated spine. Reject
        // warps and long gaps and wait for two intervals before measuring force.
        internal void Ride(Vector3 position, Quaternion facing, float dt)
        {
            if (Support != SeatSupport.Passenger || dt <= 0) return;
            Vector3 v = (position - lastSeat) / dt;
            lastSeat = position;
            if (!rideSample || dt > .2f || v.sqrMagnitude > 35 * 35)
            {
                rideSample = true;
                rideMoving = false;
                rideLag = default;
                PassengerLean = default;
                Bump = 0;
                return;
            }
            if (rideMoving)
            {
                float keep = Mathf.Exp(-dt / (.14f + .23f * Intensity));
                rideLag = Vector3.ClampMagnitude(rideLag * keep + (rideVelocity - v) * ((1 - keep) /
                    (dt / (.14f + .23f * Intensity))), 2);
                Vector3 local = Quaternion.Inverse(facing) * rideLag;
                float response = 1 - Mathf.Exp(-dt * 10);
                PassengerLean = Vector2.Lerp(PassengerLean,
                    new Vector2(local.x, Mathf.Max(-.55f, local.z)) * (6 * Intensity), response);
                Bump = Mathf.Lerp(Bump, Mathf.Clamp(local.y, -1, 1) * Intensity, response);
            }
            rideVelocity = v;
            rideMoving = true;
        }

        internal SeatSupport Support { get; private set; }
        internal Vector2 Lean { get; private set; }
        internal Vector2 HeadLag => head - Lean;
        internal float Slip => slip;
        internal float Brace { get; private set; }
        internal float Breath => Mathf.Sin(age * 1.64f + .28f * Mathf.Sin(age * .59f));
        internal float Nod { get; private set; }
        internal float Look { get; private set; }
        internal float Gesture { get; private set; }
        internal int GestureIndex => gesture;
        internal bool Falling => slip >= 1f;
        internal float Speed => velocity.magnitude;
        internal float Weight { get; private set; }
        internal Vector2 FallAxis { get; private set; }
        internal bool Restrained => Support is SeatSupport.Board or SeatSupport.Passenger;
        internal bool Backed => Support is SeatSupport.Backed or SeatSupport.Chair or SeatSupport.Sofa or SeatSupport.Pew;
        internal float Intensity => level / 100f;
        internal void Paid() => paidAt = age;
        internal float Counting => AlcoholMotion.Doublet(age - paidAt) * AlcoholMotion.Smooth(.4f, 1, Intensity);

        internal void Reset(SeatSupport support, int sequence, int initialLevel)
        {
            paidAt = -10;
            Support = support;
            rideSample = rideMoving = false;
            rideVelocity = rideLag = default;
            PassengerLean = default;
            Bump = 0;
            seed = sequence == 0 ? 1u : unchecked((uint)sequence);
            age = phase = unrestricted = slip = Brace = Gesture = Nod = Look = Weight = 0;
            Lean = velocity = head = headVelocity = FallAxis = Vector2.zero;
            level = initialLevel;
            gesture = 0;
            NextBeat();
        }

        private float Random01()
        {
            seed ^= seed << 13;
            seed ^= seed >> 17;
            seed ^= seed << 5;
            return (seed >> 8) / 16777216f;
        }

        private void NextBeat()
        {
            // Draw only at the start of a movement, independent of the render rate.
            duration = Mathf.Lerp(5.8f, 3.2f, Intensity) + Random01() * 2.6f;
            float axis = Random01();
            direction = new Vector2(Random01() < .5f ? -1 : 1, Random01() * .6f - .14f);
            if (axis < .18f && Support != SeatSupport.Stool) direction = new Vector2(direction.x * .23f, 1);
            else if (axis > .85f && !Backed) direction = new Vector2(direction.x * .42f, -1);
            if (Support == SeatSupport.Stool)
                direction.y = Mathf.Min(direction.y, -.72f); // the counter stops a forward fall
            direction.Normalize();
            strength = .44f + Random01() * .76f;
            recovery = .34f + .16f * Intensity + .09f * Random01();
            gesture = (gesture + 1 + (int)(Random01() * 6)) % 7;
            caught = false;
        }

        private static float Ramp(float t, float from, float to) =>
            Mathf.SmoothStep(0, 1, Mathf.InverseLerp(from, to, t));

        internal void Advance(float seconds, int rawLevel, bool free, bool handFree, bool planted)
        {
            free &= !Restrained;
            if (!free || rawLevel <= IntoxicationStageRules.BalanceThreshold)
            {
                unrestricted = 0;
                if (slip > 0) Recover();
            }
            // A hitch cannot skip the visible catch, nor build up a backlog.
            float remaining = Mathf.Min(.15f, seconds);
            while (remaining > 0)
            {
                float dt = Mathf.Min(remaining, 1f / 90f);
                remaining -= dt;
                age += dt;
                level = Mathf.MoveTowards(level, rawLevel, dt * 22);
                if (free && rawLevel > IntoxicationStageRules.BalanceThreshold) unrestricted += dt;
                Weight = Mathf.MoveTowards(Weight, free ? 1 : .16f, dt * 2.4f);
                phase += dt / duration;
                if (phase >= 1 && slip <= 0) { phase -= 1; NextBeat(); }
                float t = phase;
                float drunk = Intensity;
                float severe = Mathf.InverseLerp(60, 100, level);
                float reach = Ramp(t, .06f, recovery) * (1 - Ramp(t, recovery, recovery + .15f));
                float recoil = Ramp(t, recovery, recovery + .14f) * (1 - Ramp(t, recovery + .14f, .97f));
                float degrees = Mathf.Pow(2, level / 20f) * .94f;
                // Occasionally the returning shoulders miss the centre entirely.
                if (strength > 1.11f) degrees += 10 * Ramp(level, 60, 72) * (1 - severe);
                float motion = reach - (.16f + drunk * .28f) * recoil;
                float amplitude = Support == SeatSupport.Sofa ? .86f : Support == SeatSupport.Pew ? .84f : 1;
                Vector2 target = direction * (degrees * amplitude * strength * motion * Weight);
                target.x += Weight * .44f * Mathf.Sin(age * .86f);
                target.y += Weight * (.42f * Breath + drunk * 2);
                if (Backed) target.y = Mathf.Max(-2f, target.y);
                if (Support == SeatSupport.Stool) target.y = Mathf.Min(6, target.y);
                if (caught) target *= .18f;
                if (slip > 0) target = FallAxis * (22 + 16 * slip);
                float response = 7.8f - 3.4f * drunk;
                velocity += (response * response * (target - Lean) - response * 1.45f * velocity) * dt;
                Lean += velocity * dt;
                headVelocity += (42 * (Lean - head) - 9 * headVelocity) * dt;
                head += headVelocity * dt;
                float radius = Support switch
                {
                    SeatSupport.Stool => .111f,
                    SeatSupport.Bench => .137f,
                    SeatSupport.Backed => .152f,
                    SeatSupport.Chair => .155f,
                    SeatSupport.Pew => .162f,
                    _ => .172f
                };
                float forecast = (Lean + velocity * .12f).magnitude;
                float offset = .45f * Mathf.Sin(Mathf.Deg2Rad * forecast);
                float brace = Ramp(offset, .045f, .103f);
                Brace = Mathf.MoveTowards(Brace, caught ? .85f : brace, dt * 3.6f);
                float support = radius + (planted ? .012f : 0) + (handFree ? .027f * Brace : 0);
                if (!caught && slip == 0 && free && unrestricted > IntoxicationStatusController.ModalExitGraceDuration &&
                    severe > 0 && offset > support && Brace > .38f)
                {
                    FallAxis = Lean.normalized;
                    slip = .001f;
                }
                if (slip > 0) slip = Mathf.Min(1, slip + dt * 2.15f);
                float hold = Ramp(t, .04f, .31f) * (1 - Ramp(t, .59f, .85f));
                Gesture = hold * Weight * (1 - Brace);
                Nod = gesture == 3 ? (4 + 26 * drunk) * Weight *
                    (Ramp(t, .13f, .54f) - Ramp(t, .57f, .65f) - .15f * recoil) : 0;
                Look = (gesture == 1 ? 18 : 5) * direction.x * Gesture;
            }
        }

        internal void Recover()
        {
            slip = 0;
            FallAxis = Vector2.zero;
            caught = true;
            unrestricted = 0;
            velocity *= -.2f;
        }
    }
}
