using System;

namespace BarPromenade
{
    public enum HangoverBreath { None, Catch, Swallow, Exhale }

    /// <summary>One street wake. All clocks are gameplay seconds and travel with the session.</summary>
    public struct HangoverState
    {
        public const float BurstSeconds = 3.6f;
        public const float RecoverySeconds = 7f;
        public const float ReliefSeconds = 6f;
        private const float MigrainePeriod = 14f;
        private const float MigraineDuration = 1.76f;
        private const float MigraineLead = .36f;
        public const float PulseSeconds = 1.8f;
        private const float PulseCrest = .6f;
        private float pulsePhase;
        private float TimeUntilPulsePhase(float phase)
        {
            float remaining = phase - pulsePhase;
            return remaining > 0f ? remaining : remaining + PulseSeconds;
        }

        public bool ReachesPulseCrest(float seconds) => Present && seconds >= TimeUntilPulsePhase(PulseCrest);
        public float SecondsSinceHeartbeat => (pulsePhase + PulseSeconds - PulseCrest) % PulseSeconds;
        public float LensPulse
        {
            get
            {
                if (!Present) return 0f;
                return Envelope(pulsePhase, .20f, PulseCrest, PulseCrest, 1.49f) * Weight;
            }
        }

        private float migrainePhase;
        // The shoulder anticipates the loud crest. The lid releases first,
        // then the knees and torso, and finally the palm leaves the temple.
        public float MigraineBrace => Attack(0f, .17f, MigraineLead, .65f);
        public float MigraineAmount => Attack(.22f, MigraineLead, .62f, 1.12f);
        public float StreetSoundIsolation => NeedsDrink
            ? Envelope(migrainePhase, .18f, MigraineLead, MigraineLead + 1f, MigraineDuration) : 0f;
        public float MigraineFold => Attack(.14f, MigraineLead, .89f, 1.52f);
        public float TempleHold => Attack(.06f, MigraineLead, 1.14f, MigraineDuration);
        public float ReliefExhale => !NeedsDrink && Present
            ? Envelope(ReliefSeconds - ReliefRemaining, .06f, .30f, .41f, 1.02f) : 0f;
        public float VisualPressure => LensPulse * (NeedsDrink ? 1f :
            .14f + .86f * (1f - Smooth((ReliefSeconds - ReliefRemaining) / .28f)));

        private float Attack(float onset, float crest, float release, float end) =>
            (NeedsDrink ? 1f : HandWeight) * Envelope(migrainePhase, onset, crest, release, end);

        private static float Envelope(float time, float onset, float crest, float release, float end) =>
            Smooth(Math.Min((time - onset) / (crest - onset), (end - time) / (end - release)));

        private static float Smooth(float value)
        {
            float t = Math.Max(0f, Math.Min(1f, value));
            return t * t * (3f - 2f * t);
        }
        public bool NeedsDrink { get; private set; }
        public float Reserve { get; private set; }
        public float ReliefRemaining { get; private set; }
        public bool FirstStepPending { get; private set; }
        public float StepPulse { get; private set; }
        public float Strain { get; private set; }
        public float Age { get; private set; }
        public int SpasmCount { get; private set; }
        private bool warningSounded, hadEffort;
        private float breathCooldown;
        public bool Present => NeedsDrink || ReliefRemaining > 0f;
        public float Weight => NeedsDrink ? 1f : ReliefRemaining / ReliefSeconds;
        public float HandWeight => NeedsDrink ? 1f : Math.Max(0f, 1f - (ReliefSeconds - ReliefRemaining) / .32f) * Weight;
        public float SprintFraction => Present
            ? 1f - Weight * (1f - Math.Min(1f, Reserve / .26f)) : 1f;

        public static HangoverState AfterRise() =>
            new HangoverState { NeedsDrink = true, Reserve = 1f, FirstStepPending = true, migrainePhase = MigrainePeriod - 5f };

        public bool PlantFoot()
        {
            if (!FirstStepPending || !NeedsDrink) return false;
            FirstStepPending = false;
            StepPulse = 1f;
            // On an early first plant the existing heartbeat crests at the bottom of the camera dip.
            if (Age < .29f) pulsePhase = .29f;
            return true;
        }

        public bool Swallow()
        {
            if (!NeedsDrink) return false;
            NeedsDrink = FirstStepPending = false;
            ReliefRemaining = ReliefSeconds;
            return true;
        }

        public HangoverBreath Advance(float seconds, bool running, bool canShowMigraine = true) =>
            Advance(seconds, running, canShowMigraine, out _);

        public HangoverBreath Advance(float seconds, bool running, bool canShowMigraine, out bool templeContact)
        {
            templeContact = false;
            if (!Present || !(seconds > 0f)) return HangoverBreath.None;
            float untilMigraineOnset = TimeUntilPulsePhase(PulseCrest - MigraineLead);
            pulsePhase = (pulsePhase + seconds) % PulseSeconds;
            Age = Math.Min(60f, Age + seconds);
            StepPulse = Math.Max(0f, StepPulse - seconds / .62f);
            Strain = Math.Max(0f, Strain - seconds / 2.5f);
            breathCooldown = Math.Max(0f, breathCooldown - seconds);
            if (!NeedsDrink)
            {
                migrainePhase += seconds;
                float before = ReliefRemaining;
                ReliefRemaining = Math.Max(0f, ReliefRemaining - seconds);
                return before > ReliefSeconds - .25f && ReliefRemaining <= ReliefSeconds - .25f
                    ? HangoverBreath.Exhale : HangoverBreath.None;
            }
            if (canShowMigraine)
            {
                float previous = migrainePhase;
                migrainePhase += seconds;
                if (migrainePhase >= MigrainePeriod && seconds >= untilMigraineOnset)
                {
                    // After the rest, start on the next upstroke so the hand reaches
                    // the temple and the louder thud lands on the same visual crest.
                    float sinceOnset = (seconds - untilMigraineOnset) % PulseSeconds;
                    if (sinceOnset <= migrainePhase - MigrainePeriod)
                    {
                        migrainePhase = sinceOnset;
                        previous = 0f;
                    }
                }
                // One edge, even when a long frame crosses the entire crest.
                templeContact = previous < MigraineLead && migrainePhase >= MigraineLead;
                if (templeContact) ++SpasmCount;
            }
            else if (migrainePhase < MigraineDuration)
                migrainePhase = MigraineDuration;

            if (running)
            {
                Reserve = Math.Max(0f, Reserve - seconds / BurstSeconds);
                if (Reserve < .64f) hadEffort = true;
                if (Reserve <= .28f && !warningSounded)
                {
                    warningSounded = true;
                    Strain = 1f;
                    return HangoverBreath.Catch;
                }
            }
            else
            {
                Reserve = Math.Min(1f, Reserve + seconds / RecoverySeconds);
                if (hadEffort)
                {
                    hadEffort = false;
                    if (breathCooldown <= 0f)
                    {
                        breathCooldown = 5f;
                        Strain = 1f;
                        return HangoverBreath.Swallow;
                    }
                }
                if (warningSounded && Reserve >= .98f)
                {
                    warningSounded = false;
                    return HangoverBreath.Exhale;
                }
            }
            return HangoverBreath.None;
        }
    }
}
