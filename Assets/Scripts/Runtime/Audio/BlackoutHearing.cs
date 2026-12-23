using UnityEngine;

namespace BarPromenade
{
    // All timing belongs to the presentation clock. Never consume the random
    // stream which chooses the next landing, walk length or lost minutes.
    internal sealed class BlackoutHearing
    {
        internal struct Mix
        {
            internal float Ring, Bass, Pitch, Split, Pan, Impact, Sweep, Distortion;
            internal float Duck, DeafLeft, DeafRight, Silence, Reverse, Repeat;
            internal float Closure, Resonance;
            internal bool Idle;
        }

        // The hangover owns its own clock and already closes the world bus.
        // Keep the heartbeat audible. The hand leads, the accent lands with
        // the damage and the tone fades as the hand leaves the temple.
        internal static Mix Spasm(in HangoverState state)
        {
            float hand = state.TempleHold;
            if (!state.NeedsDrink || hand <= 0f) return new Mix { Idle = true };
            float crest = state.MigraineAmount;
            float brace = state.MigraineBrace;
            // Only actual attacks advance the distortion. Waiting for the
            // rise or a free hand cannot skip the cleaner early spasms.
            float strain = Mathf.Clamp01(state.SpasmCount / 5f);
            float grit = (.16f + .84f * strain) * (.27f * hand + .39f * crest + .34f * state.MigraineFold);
            return new Mix
            {
                Distortion = grit,
                Ring = .43f * hand + .53f * crest + .10f * brace,
                Bass = .25f * hand + .38f * crest,
                Impact = .56f * crest * state.VisualPressure,
                Pitch = 2070f + 510f * crest + 170f * brace + 245f * grit,
                Split = 7f + 24f * crest + 12f * brace + 56f * grit,
                Pan = .28f * (state.MigraineFold - brace)
            };
        }

        private enum Effect { Pressure, Drown, Split, Ear, Reverse, Repeat, Sweep, Vacuum, Impact }
        private struct Burst
        {
            internal Effect Kind;
            internal float Start, Duration, Side;

            internal void Apply(float now, float depth, ref Mix mix)
            {
                if (Duration <= 0f || now <= Start || now >= Start + Duration) return;
                float t = (now - Start) / Duration;
                float amount = Ramp(t * 5f) * Ramp((1f - t) * 2.2f);
                // Echoes, dropouts and low impacts can pass without a whistle.
                if (Kind == Effect.Pressure || Kind == Effect.Drown || Kind == Effect.Split || Kind == Effect.Sweep)
                    mix.Ring = Mathf.Max(mix.Ring, amount * (Kind == Effect.Drown ? 1f : .78f));
                switch (Kind)
                {
                    case Effect.Pressure:
                        mix.Bass += amount * .8f;
                        mix.Duck = Mathf.Max(mix.Duck, depth * amount);
                        break;
                    case Effect.Drown:
                        mix.Duck = Mathf.Max(mix.Duck, amount * Mathf.Min(1f, 1.6f * depth));
                        break;
                    case Effect.Split:
                        mix.Split += amount * (24f + 58f * depth);
                        mix.Pan += Side * amount * .32f;
                        break;
                    case Effect.Ear:
                        if (Side < 0f) mix.DeafLeft = amount;
                        else mix.DeafRight = amount;
                        break;
                    case Effect.Reverse: mix.Reverse = amount * .89f; break;
                    case Effect.Repeat: mix.Repeat = amount * .84f; break;
                    case Effect.Sweep: mix.Sweep += Side * amount * 590f; break;
                    case Effect.Vacuum: mix.Silence = amount; break;
                    case Effect.Impact:
                        mix.Impact += Ramp(t * 24f) * (1f - t) * (1f - t);
                        break;
                }
            }
        }

        private readonly System.Random random;
        private readonly Effect[] bag = { Effect.Pressure, Effect.Drown, Effect.Split, Effect.Ear,
            Effect.Reverse, Effect.Repeat, Effect.Sweep, Effect.Vacuum, Effect.Impact };
        private int remaining, leg = -1;
        private float next;
        private Burst newest, previous;

        internal BlackoutHearing(int seed) => random = new System.Random(seed);

        private float Range(float a, float b) => Mathf.Lerp(a, b, (float)random.NextDouble());
        private static float Ramp(float t) => Mathf.SmoothStep(0f, 1f, t);

        private void Schedule(int cuts, float time, float left)
        {
            bool finale = cuts == 2 && left <= 8f;
            float interval = finale ? Range(1f, 3f) : cuts == 2 ? Range(3f, 6f) :
                cuts == 1 ? Range(5f, 9f) : Range(7f, 12f);
            next = time + interval;
            if (leg != cuts) { leg = cuts; return; }
            if (remaining == 0) remaining = bag.Length;
            int pick = random.Next(remaining);
            if (remaining == bag.Length && bag[pick] == newest.Kind) pick = (pick + 1) % remaining;
            Effect kind = bag[pick];
            bag[pick] = bag[--remaining];
            bag[remaining] = kind;
            previous = newest;
            newest = new Burst
            {
                Kind = kind, Start = time, Side = random.Next(2) == 0 ? -1f : 1f,
                Duration = kind == Effect.Vacuum ? Range(.38f, .64f) : Range(.82f, 1.85f)
            };
        }

        // 'left' is time to full closure, including the lowering of the lids.
        internal Mix Evaluate(int cuts, float clock, float progress, float left, float lean, float stumble,
            bool walking, bool recovering, bool covered)
        {
            if (cuts >= 3) return default;
            if (covered && cuts == 2) return new Mix { Silence = 1f };
            // Progress raises the ceiling of the next swell, never the floor.
            float peak = cuts == 0 ? .30f : cuts == 1 ? .60f : 1f;
            float level = peak * (.65f + .35f * Ramp(progress));
            float closing = Ramp(1f - left / (cuts == 2 ? 2.25f : 1.25f));
            float swell = recovering
                ? (cuts == 1 ? .30f : .60f) * Ramp(1f - progress * 3f)
                : Mathf.Max(closing, .55f * stumble) * level;
            float end = !recovering && cuts == 2 ? Ramp(1f - left / 8f) : 0f;
            float beat = Mathf.Repeat(clock, HangoverState.PulseSeconds);
            float pulse = Ramp(1f - Mathf.Abs(beat - .60f) / .16f) +
                          .48f * Ramp(1f - Mathf.Abs(beat - .85f) / .12f);
            float drift = Mathf.Sin(clock * 1.83f) + .4f * Mathf.Sin(clock * 4.21f);
            var mix = new Mix
            {
                Bass = .25f * stumble,
                Pitch = 2070f + 570f * level + 31f * drift,
                Split = 2.7f + 4f * level + 1.2f * drift,
                Pan = .15f * drift + .32f * lean,
                Duck = stumble * .38f,
                Impact = stumble * .54f
            };
            if (walking && (leg != cuts || clock >= next || cuts == 2 && left <= 8f && next > clock + 3f))
                Schedule(cuts, clock, left);
            if (!recovering && left > 1f)
            {
                float depth = cuts == 0 ? .22f : cuts == 1 ? .45f : left > 8f ? .75f : 1f;
                previous.Apply(clock, depth, ref mix);
                newest.Apply(clock, depth, ref mix);
            }
            swell = Mathf.Max(swell, mix.Ring * level);
            mix.Ring = swell * (.86f + .14f * pulse);
            mix.Bass += swell * (.42f + .58f * pulse);
            mix.Duck = Mathf.Max(mix.Duck, .12f * swell);
            if (!recovering)
            {
                float fall = Ramp((2f - left) / .15f) * Ramp((left - 1.13f) / .72f);
                mix.Impact += fall * (.42f + .23f * cuts);
                if (cuts == 2)
                {
                    float split = Ramp((5f - left) * .65f);
                    float waves = Ramp((3f - left) * 2f);
                    float converge = Ramp(1f - left);
                    mix.Split = (mix.Split + split * 86f) * (1f - converge);
                    mix.Pitch += end * 310f;
                    mix.Duck = Mathf.Max(Mathf.Max(mix.Duck, converge), end * (.49f + waves * (.29f + .22f * Mathf.Cos(10f * left))));
                    mix.Repeat = Mathf.Max(mix.Repeat, waves * .83f * (1f - converge));
                    mix.Ring = Mathf.Lerp(mix.Ring, 1.14f, converge);
                    mix.Bass += closing * .5f;
                }
            }
            return mix;
        }
    }
}
