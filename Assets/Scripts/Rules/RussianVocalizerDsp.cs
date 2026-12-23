using System;

namespace BarPromenade
{
    /// <summary>Stateful source/filter kernel shared by finite speech and continuous vowels.</summary>
    internal sealed class RussianVocalizerDsp
    {
        private const double Tau = Math.PI * 2;
        private readonly RussianVocalizerVoice voice;
        private readonly RussianVocalizerStyle style;
        private readonly int sampleRate;
        private readonly double gainAlpha, dcPole, darkAlpha, openFraction, closureSeconds;
        private Resonator first, second, third, nasal, consonant;
        private Shape shape;
        private RussianSpeechSound sound;
        private bool stressed, stop, affricate, pause;
        private uint random, cycleRandom;
        private double phase, noiseLow, noiseHigh, dark, voicedGain, stressGain, dcInput, dcOutput;
        private double cycleJitter, cycleGain, highAlpha, lowAlpha;
        private int pulse;
        private readonly bool speech;
        private double drift, targetPressure, pressure, clarity, burstStart, burstWidth, contacts;
        private double cycleOpen, cycleClosure;
        private bool focus;

        public RussianVocalizerDsp(in RussianVocalizerVoice voice, int sampleRate, bool expressiveSpeech = false)
        {
            speech = expressiveSpeech;
            if (!voice.IsValid) throw new ArgumentException("A valid vocalizer identity is required.", nameof(voice));
            if (sampleRate < 8000 || sampleRate > 192000) throw new ArgumentOutOfRangeException(nameof(sampleRate));
            this.voice = voice;
            style = voice.Style;
            this.sampleRate = sampleRate;
            openFraction = .77 - .30 * style.Pressed;
            closureSeconds = Math.Max(3.0 / sampleRate, .00031 - .00014 * style.Pressed);
            double rateScale = RussianVocalizerSynthesis.SampleRate / (double)sampleRate;
            gainAlpha = 1 - Math.Exp(-1 / (.0025 * sampleRate));
            dcPole = sampleRate == RussianVocalizerSynthesis.SampleRate ? .987 : Math.Pow(.987, rateScale);
            double darkness = Math.Max(0, -style.Brightness);
            double authoredDarkAlpha = .82 - .64 * darkness;
            darkAlpha = sampleRate == RussianVocalizerSynthesis.SampleRate ? authoredDarkAlpha :
                1 - Math.Pow(1 - authoredDarkAlpha, rateScale);
            nasal.Tune(300 * voice.TractScale, 80, sampleRate);
            Reset();
        }

        internal void SetPhone(in Shape nextShape, RussianSpeechSound nextSound, bool isStressed,
            SpeechExpression expression = default, bool emphasized = false, int length = 0)
        {
            shape = nextShape;
            sound = nextSound;
            stressed = isStressed;
            if (speech)
            {
                focus = emphasized;
                clarity = Math.Clamp(style.Articulation + expression.Clarity, 0, 1);
                targetPressure = expression.Pressure + (focus ? .09 : stressed ? .04 : -.04);
                bool lip = sound is RussianSpeechSound.P or RussianSpeechSound.B;
                bool back = sound is RussianSpeechSound.K or RussianSpeechSound.G;
                burstStart = (lip ? .67 : back ? .49 : .57) - .06 * clarity;
                burstWidth = Math.Clamp((lip ? .006 : back ? .014 : .009) * sampleRate / Math.Max(1, length), .055, .3);
                contacts = Math.Clamp(Math.Round(length * 27.0 / sampleRate), 1, 4);
            }
            stop = sound == RussianSpeechSound.P || sound == RussianSpeechSound.B ||
                sound == RussianSpeechSound.T || sound == RussianSpeechSound.D ||
                sound == RussianSpeechSound.K || sound == RussianSpeechSound.G;
            affricate = sound == RussianSpeechSound.Ch || sound == RussianSpeechSound.Ts;
            pause = sound == RussianSpeechSound.Pause;
            highAlpha = 1 - Math.Exp(-Tau * Math.Min(sampleRate * .46, shape.NoiseHigh * voice.TractScale) / sampleRate);
            lowAlpha = 1 - Math.Exp(-Tau * shape.NoiseLow * voice.TractScale / sampleRate);
            if (shape.Noise > 0)
            {
                double center = Math.Sqrt(shape.NoiseLow * shape.NoiseHigh) * voice.TractScale;
                consonant.Clear();
                consonant.Tune(Math.Min(sampleRate * .44, center), (shape.NoiseHigh - shape.NoiseLow) * .32, sampleRate);
            }
        }

        internal void Tune(double f1, double f2, double f3)
        {
            first.Tune(Math.Min(sampleRate * .46, f1 * voice.TractScale), shape.Nasal ? 80 : 95 + style.Brightness * 12, sampleRate);
            second.Tune(Math.Min(sampleRate * .46, f2 * voice.TractScale), 130 + style.Brightness * 25, sampleRate);
            third.Tune(Math.Min(sampleRate * .46, f3 * voice.TractScale), 190 + style.Brightness * 30, sampleRate);
        }

        public void Reset()
        {
            random = voice.Seed == 0 ? 0x6D2B79F5u : voice.Seed;
            cycleRandom = random ^ 0xA511E9B3u;
            phase = noiseLow = noiseHigh = dark = voicedGain = dcInput = dcOutput = cycleJitter = 0;
            stressGain = cycleGain = 1;
            pulse = 0;
            cycleOpen = openFraction;
            cycleClosure = closureSeconds;
            pressure = targetPressure = drift = 0;
            first.Clear(); second.Clear(); third.Clear(); nasal.Clear(); consonant.Clear();
        }

        internal double Process(double frequencyHz, double progress, double time,
            double attack, double release, double noiseEdge)
        {
            double noise = Noise(ref random);
            noiseHigh += highAlpha * (noise - noiseHigh);
            noiseLow += lowAlpha * (noiseHigh - noiseLow);
            double hiss = noiseHigh - noiseLow;
            phase += frequencyHz * (1 + cycleJitter * (.005 + .05 * style.Roughness)) / sampleRate;
            if (phase >= 1)
            {
                phase -= Math.Floor(phase); pulse++;
                cycleJitter = Noise(ref cycleRandom);
                cycleGain = 1 + (.055 + .30 * style.Roughness) * Noise(ref cycleRandom);
                if (speech)
                {
                    // Change the pulse shape only at a glottal cycle boundary.
                    drift = .88 * drift + .12 * cycleJitter;
                    pressure += .32 * (targetPressure - pressure);
                    cycleOpen = openFraction - .18 * pressure + .04 * drift;
                    cycleClosure = closureSeconds * (1.15 - .32 * pressure + .13 * drift - .10 * style.Pressed);
                    cycleJitter = .6 * cycleJitter + 1.4 * drift;
                    cycleGain *= 1 + .09 * drift + .16 * pressure;
                }
            }
            // Derivative of a glottal pulse. A slow opening and a short, equal-area
            // closure excite the upper formants even at a low fundamental.
            double closure = frequencyHz * cycleClosure;
            double periodic = 0;
            if (phase < cycleOpen)
                periodic = Math.Sin(Math.PI * phase / cycleOpen);
            else if (phase < cycleOpen + closure)
                periodic = -Math.Sin(Math.PI * (phase - cycleOpen) / closure) * cycleOpen / closure;
            double pulseGain = cycleGain * ((pulse & 1) != 0 ? 1 - .78 * style.Creak : 1);
            periodic *= pulseGain;
            double source = periodic * (.30 - .27 * style.Airiness) + noise *
                (.095 + 2 * voice.Breath + .78 * style.Airiness + .13 * style.Roughness);
            double voiceAmount = shape.Voice;
            double noiseGain = shape.Noise * (1 + .22 * style.Brightness);
            if (noiseGain > 0) hiss = .16 * hiss + 1.05 * consonant.Step(noise);
            double gain = 1;
            if (speech && stop)
            {
                // Place-dependent closure, short release and decaying aspiration.
                double t = (progress - burstStart) / burstWidth;
                voiceAmount *= t < 0 ? .24 : .24 + .56 * Math.Min(1, t);
                noiseGain *= t <= 0 ? 0 : (1.35 + .58 * clarity) * Math.Min(1, t * 6) * Math.Exp(-t);
            }
            else if (speech && affricate)
            {
                double t = Math.Max(0, progress - (sound == RussianSpeechSound.Ch ? .24 : .31));
                noiseGain *= Math.Min(1, 26 * t) * (1.22 + .21 * clarity - .66 * t);
            }
            else if (stop)
            {
                voiceAmount *= progress < .64 ? .32 : .68;
                noiseGain *= progress < .64 ? 0 : 1.55 * Math.Exp(-(progress - .64) * 8);
            }
            else if (affricate) noiseGain *= progress < .30 ? 0 : Math.Min(1, (progress - .30) * 18);
            else if (sound == RussianSpeechSound.R)
            {
                if (style.RVariant == RussianSpeechRVariant.Tap)
                    gain *= Math.Abs(progress - .45) < .15 ? 0 : .94;
                else if (style.RVariant == RussianSpeechRVariant.Guttural)
                {
                    gain *= .5 + .5 * Math.Max(0, Math.Sin(Tau * 43 * time));
                    noiseGain += .16; hiss += noise * .18;
                }
                else gain *= .06 + .94 * Math.Max(0, Math.Cos(Tau * (speech ? contacts : 2) * progress));
            }
            else if (shape.Vowel) gain *= .76 + .24 * 4 * progress * (1 - progress);
            else noiseGain *= .58 + .42 * 4 * progress * (1 - progress);
            if (speech && !stop && !affricate) noiseGain *= .87 + .25 * clarity;
            double oral = first.Step(source)
                - second.Step(source) * .65 * (1 + .35 * style.Brightness)
                + third.Step(source) * .36 * (1 + .8 * style.Brightness);
            double nasalSignal = nasal.Step(source);
            double vowel = Lerp(oral, nasalSignal * 1.15 + oral * .5, style.Nasality * .8);
            // Keep a low voiced murmur through a constriction without masking
            // the burst or the frication which identifies the consonant.
            if (speech && shape.Nasal)
                vowel = sound == RussianSpeechSound.M ? .88 * nasalSignal + .13 * vowel : .68 * nasalSignal + .36 * vowel;
            else if (speech && sound == RussianSpeechSound.L) vowel = .78 * oral + .18 * nasalSignal;
            else if (shape.Nasal) vowel = .76 * nasalSignal + (sound == RussianSpeechSound.M ? .08 : .22) * vowel;
            else if (stop || shape.Noise > 0) vowel = .65 * nasalSignal + .35 * vowel;
            // Preserve the pitch below F1, especially on open vowels.
            vowel += pulseGain * (.10 - .075 * style.Airiness) * Math.Sin(Tau * phase);
            voicedGain += gainAlpha * (voiceAmount * gain - voicedGain);
            stressGain += gainAlpha * ((stressed ? 1.04 + .18 * style.Stress : .94) - stressGain);
            if (speech && focus) vowel *= 1 + .07 * style.Stress;
            double value = (vowel * voicedGain + hiss * noiseGain * noiseEdge) * attack * release * stressGain;
            double darkness = Math.Max(0, -style.Brightness);
            dark += darkAlpha * (value - dark);
            value = Lerp(value, dark, darkness);
            if (pause) value = 0;
            double dcRemoved = value - dcInput + dcPole * dcOutput;
            dcInput = value; dcOutput = dcRemoved;
            if (pause) dcRemoved = 0;
            return dcRemoved / (1 + Math.Abs(dcRemoved) * .65);
        }

        private static double Lerp(double a, double b, double t) => a + (b - a) * t;

        private static double Noise(ref uint state)
        {
            state ^= state << 13;
            state ^= state >> 17;
            state ^= state << 5;
            return (state & 0xFFFFFF) / 8388607.5 - 1.0;
        }

        private struct Resonator
        {
            private double one, two, gain, x1, x2, y1, y2;

            public void Tune(double frequency, double bandwidth, int sampleRate)
            {
                double radius = Math.Exp(-Math.PI * bandwidth / sampleRate);
                one = 2.0 * radius * Math.Cos(Tau * frequency / sampleRate);
                two = radius * radius;
                gain = .5 * (1 - two);
            }

            public void Clear() { x1 = x2 = y1 = y2 = 0; }

            public double Step(double input)
            {
                // A band-pass numerator gives comparable gain at each resonance.
                double value = gain * (input - x2) + one * y1 - two * y2;
                x2 = x1;
                x1 = input;
                y2 = y1;
                y1 = value;
                return value;
            }
        }

        internal struct Shape
        {
            public double F1, F2, F3, Voice, Noise, NoiseLow, NoiseHigh;
            public bool Vowel, Nasal;

            private Shape(double f1, double f2, double f3, double voice = 1.0,
                double noise = 0.0, double low = 1000.0, double high = 6500.0,
                bool vowel = false, bool nasal = false)
            {
                F1 = f1; F2 = f2; F3 = f3; Voice = voice; Noise = noise;
                NoiseLow = low; NoiseHigh = high; Vowel = vowel; Nasal = nasal;
            }

            public void Articulate(RussianSpeechSound sound, bool soft, in RussianVocalizerStyle style)
            {
                if (soft)
                {
                    F2 += 190 * style.Softness;
                    F3 += 85 * style.Softness;
                }
                switch (sound)
                {
                    case RussianSpeechSound.L:
                        F2 = soft ? 2170 : 930;
                        F3 = soft ? 3070 : 2510;
                        break;
                    case RussianSpeechSound.R:
                        F2 *= style.RVariant == RussianSpeechRVariant.Guttural ? .85 : 1.04;
                        break;
                    case RussianSpeechSound.Sh: NoiseLow = 1180; NoiseHigh = 3950; break;
                    case RussianSpeechSound.Zh: NoiseLow = 1030; NoiseHigh = 3620; break;
                    case RussianSpeechSound.Sch: NoiseLow = 2450; NoiseHigh = 6450; break;
                    case RussianSpeechSound.Z: NoiseLow = soft ? 4600 : 3750; NoiseHigh = 8100; break;
                    case RussianSpeechSound.S: NoiseLow = soft ? 5300 : 4550; NoiseHigh = 9350; break;
                    case RussianSpeechSound.Ch: NoiseLow = 2050; NoiseHigh = 5700; break;
                    case RussianSpeechSound.Ts: NoiseLow = 3600; NoiseHigh = 8600; break;
                }
            }

            public static Shape For(RussianSpeechSound sound, bool soft)
            {
                Shape value;
                switch (sound)
                {
                    case RussianSpeechSound.A: value = new Shape(730, 1250, 2650, vowel: true); break;
                    case RussianSpeechSound.O: value = new Shape(500, 900, 2550, vowel: true); break;
                    case RussianSpeechSound.U: value = new Shape(330, 720, 2300, vowel: true); break;
                    case RussianSpeechSound.I: value = new Shape(280, 2250, 3100, vowel: true); break;
                    case RussianSpeechSound.Y: value = new Shape(390, 1500, 2600, vowel: true); break;
                    case RussianSpeechSound.E: value = new Shape(540, 1850, 2600, vowel: true); break;
                    case RussianSpeechSound.M: value = new Shape(260, 1050, 2200, 0.8, nasal: true); break;
                    case RussianSpeechSound.N: value = new Shape(290, 1600, 2600, 0.7, nasal: true); break;
                    case RussianSpeechSound.L: value = new Shape(400, 1100, 2800, 0.85); break;
                    case RussianSpeechSound.R: value = new Shape(460, 1350, 2500, 0.8); break;
                    case RussianSpeechSound.J: value = new Shape(280, 2250, 3100, 0.75); break;
                    case RussianSpeechSound.P: value = new Shape(320, 750, 2300, 0, 0.54, 280, 4000); break;
                    case RussianSpeechSound.B: value = new Shape(320, 750, 2300, 0.7, 0.29, 280, 4000); break;
                    case RussianSpeechSound.T: value = new Shape(400, 1700, 3000, 0, 0.65, 3800, 8500); break;
                    case RussianSpeechSound.D: value = new Shape(400, 1700, 3000, 0.65, 0.5, 3800, 8500); break;
                    case RussianSpeechSound.K: value = new Shape(300, 2100, 2400, 0, 0.8, 1050, 4050); break;
                    case RussianSpeechSound.G: value = new Shape(300, 2100, 2400, 0.65, 0.45, 1050, 4050); break;
                    case RussianSpeechSound.S: value = new Shape(350, 1800, 3000, 0, 0.40, 4200, 9000); break;
                    case RussianSpeechSound.Z: value = new Shape(350, 1800, 3000, 0.55, 0.35, 4200, 9000); break;
                    case RussianSpeechSound.Sh: value = new Shape(400, 1400, 2500, 0, 0.42, 1220, 4400); break;
                    case RussianSpeechSound.Zh: value = new Shape(400, 1400, 2500, 0.48, 0.40, 1220, 4400); break;
                    case RussianSpeechSound.Sch: value = new Shape(350, 2100, 3100, 0, 0.40, 2600, 6800); break;
                    case RussianSpeechSound.Ch: value = new Shape(350, 2100, 3100, 0, 0.48, 2400, 6800); break;
                    case RussianSpeechSound.Ts: value = new Shape(350, 1800, 3000, 0, 0.48, 4000, 9000); break;
                    case RussianSpeechSound.F: value = new Shape(350, 1250, 2600, 0, 0.20, 700, 7000); break;
                    case RussianSpeechSound.V: value = new Shape(350, 1250, 2600, 0.55, 0.14, 700, 7000); break;
                    case RussianSpeechSound.H: value = new Shape(500, 1500, 2600, 0, 0.22, 500, 3500); break;
                    default: value = new Shape(400, 1400, 2600, 0); break;
                }
                if (soft && !value.Vowel)
                {
                    value.F2 = Math.Max(value.F2, 2050.0);
                    value.F3 = Math.Max(value.F3, 2950.0);
                    value.NoiseLow *= 1.12;
                }
                return value;
            }
        }
    }
}
