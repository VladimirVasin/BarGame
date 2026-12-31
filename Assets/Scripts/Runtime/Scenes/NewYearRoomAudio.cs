using UnityEngine;
using static BarPromenade.NewYearEpilogueTiming;
using static UnityEngine.Mathf;

namespace BarPromenade
{
    // One finite stereo stem on the film's world bus. Baking the room returns
    // with the contacts preserves their tails even on a seek into black.
    internal sealed class NewYearRoomAudio : System.IDisposable
    {
        private const int Rate = RetroSfxLibrary.SampleRate;
        private const float Lead = 1f;
        private readonly AudioSource source;
        private readonly AudioClip clip;

        internal NewYearRoomAudio(AudioSource source)
        {
            this.source = source;
            int frames = Sample(End);
            var mix = new float[2 * frames];
            for (int i = 0; i < Gulps; i++)
            {
                // The four takes have different delays from the first lip
                // noise to the throat closing. Land the latter on the zoom.
                int take = i % 4;
                float peak = take switch { 0 => .166f, 1 => .162f, 2 => .068f, _ => .204f };
                float speed = 1f - .025f * i;
                Contact(mix, "DrinkGulp", At(i) - peak / speed, .50f + .032f * i, speed, 0, take, 4);
            }
            Reflections(mix);

            Contact(mix, "StairPipe", Reverse - 1.37f, .048f, .79f, -.51f);
            Contact(mix, "HomeBedExhale", Reverse + .40f, .103f, .85f, 0, 1, 2);
            Contact(mix, "HomeDrop", Reverse + 1.80f, .036f, .91f, .53f);
            Contact(mix, "HomeBedInhale", Portrait - 1.41f, .107f, .83f, 0, 0, 2);
            Contact(mix, "HomeBedExhale", Tear + .37f, .16f, .74f, 0, 0, 2);
            Contact(mix, "HomeBedInhale", Raise - .85f, .15f, .90f, 0, 1, 2);
            Contact(mix, "HomeBedCreak", Raise + .03f, .066f, .80f, .13f, 1, 2);
            Contact(mix, "HomeBedCloth", Raise + .17f, .22f, .77f, .11f, 0, 2);
            Contact(mix, "Slosh", Raise + .73f, .102f, .83f, .09f, 1, 3);
            Contact(mix, "BinLastSipSlosh", FirstGulp - .39f, .14f, .90f, 0);
            Room(mix);

            clip = AudioClip.Create("CRT and room", frames, 2, Rate, false);
            clip.SetData(mix, 0);
            source.clip = clip;
            source.bypassReverbZones = true;
        }

        private static int Sample(float t) => RoundToInt((t + Lead) * Rate);

        internal void Frame(float t)
        {
            if (t < -Lead || t >= End)
            {
                Stop();
                return;
            }
            int position = Min(clip.samples - 1, Sample(t));
            bool playing = source.isPlaying;
            if (!playing || Abs(source.timeSamples - position) > Rate / 10)
                source.timeSamples = position;
            if (!playing) source.Play();
        }

        internal void Stop()
        {
            if (source && source.isPlaying) source.Stop();
        }

        public void Dispose()
        {
            Stop();
            if (source) source.clip = null;
            if (clip) Object.Destroy(clip);
        }

        private static void Contact(float[] mix, string key, float at, float gain, float speed,
            float pan, int variant = 0, int count = 1)
        {
            var take = RecordedFoley.Read(key, variant, count);
            if (take == null) return;
            int start = Sample(at);
            for (int i = 0; start + i < mix.Length / 2; i++)
            {
                float p = i * speed;
                int j = (int)p;
                if (j + 1 >= take.Length) break;
                float sample = gain * LerpUnclamped(take[j], take[j + 1], p - j);
                int n = 2 * (start + i);
                mix[n] += sample * (1 - pan);
                mix[n + 1] += sample * (1 + pan);
            }
        }

        private static void Room(float[] mix)
        {
            var fan = RecordedFoley.Read("Fan");
            var motor = RecordedFoley.Read("FridgeMotor");
            // Match the three partials of NewYearTapeAudio.InputHum. Bring the
            // electrical buzz back up through the last two offscreen swallows.
            var hum = new float[Rate / 50];
            for (int i = 0; i < hum.Length; i++)
            {
                float phase = 2 * PI * i / hum.Length;
                hum[i] = .010f * Sin(phase) + .016f * Sin(2 * phase) + .004f * Sin(4 * phase);
            }
            uint seed = 0x752435u;
            float air = 0, power = 0, buzz = 0;
            float last = At(Gulps - 1);
            for (int i = 0; i < mix.Length / 2; i++)
            {
                // Control rates are slow except for the short handover as
                // the on-tape hum fades, and the hard cut at the end.
                if (i % 64 == 0)
                {
                    float t = (float)i / Rate - Lead;
                    float pull = NewYearCut.Smooth(0, Reverse, t);
                    float pressure = NewYearCut.Smooth(Raise, last + .15f, t);
                    float release = NewYearCut.Smooth(last + 1f, End, t);
                    air = NewYearCut.Smooth(-Lead, Reverse - .6f, t) * (1f - .81f * pressure);
                    power = Clamp01(1 + t / .054f) * (1 - .67f * pull)
                        + 7.45f * pressure * pressure * (1 - release);
                    buzz = .062f * pressure;
                }
                seed = unchecked(1664525u * seed + 1013904223u);
                float hiss = (seed >> 8) / 8388608f - 1f;
                float tube = power * (hum[i % hum.Length] + .0018f * hiss + buzz * hum[7 * i % hum.Length]);
                float drone = motor == null ? 0 : .19f * motor[i % motor.Length];
                float left = fan == null ? 0 : .12f * fan[i % fan.Length];
                float right = fan == null ? 0 : .12f * fan[(i + 583) % fan.Length];
                float fade = Min(1, (mix.Length / 2 - 1 - i) / (Rate * .012f));
                mix[2 * i] = fade * Clamp(mix[2 * i] + tube + air * (left + .83f * drone), -.99f, .99f);
                mix[2 * i + 1] = fade * Clamp(mix[2 * i + 1] + tube + air * (right + drone), -.99f, .99f);
            }
        }

        private static void Reflections(float[] mix)
        {
            // Short, unequal paths scatter the throat sound. A separate pair
            // of longer returns crosses the stereo field after the cut to black.
            var a = new Delay(673);
            var b = new Delay(839);
            var c = new Delay(1013);
            var d = new Delay(1217);
            var left = new Delay(5071);
            var right = new Delay(6947);
            for (int i = Sample(FirstGulp - .35f); i < mix.Length / 2; i++)
            {
                int n = 2 * i;
                float t = (float)i / Rate - Lead;
                float depth = NewYearCut.Smooth(FirstGulp - .35f, At(Gulps - 1), t);
                float send = mix[n] * (.07f + .52f * depth);
                float feedback = .48f + .44f * depth;
                // Orthogonal four-way reflection keeps total feedback below unity.
                float half = .5f * (a.Value + b.Value + c.Value + d.Value);
                mix[n] += .43f * (a.Value - c.Value) + left.Value;
                mix[n + 1] += .43f * (b.Value - d.Value) + right.Value;
                a.Push(send + feedback * (a.Value - half));
                b.Push(send + feedback * (b.Value - half));
                c.Push(-send + feedback * (c.Value - half));
                d.Push(-send + feedback * (d.Value - half));
                float echo = .19f + .49f * depth;
                float prior = left.Value;
                left.Push(.88f * send + echo * right.Value);
                right.Push(.62f * send + echo * prior);
            }
        }

        private sealed class Delay
        {
            private readonly float[] line;
            private int index;
            internal float Value { get; private set; }

            internal Delay(int frames) => line = new float[frames];

            internal void Push(float input)
            {
                line[index] = input;
                if (++index == line.Length) index = 0;
                Value += .57f * (line[index] - Value);
            }
        }
    }
}
