using UnityEngine;
using static UnityEngine.Mathf;

namespace BarPromenade
{
    // The tape and both broadcast wipes are built before the opening. Callers own the clips.
    internal static class NewYearTapeAudio
    {
        private const int Rate = 24000;
        private const float Key = NewYearTiming.RecordKey;
        internal const float SignalLock = NewYearTiming.NoSignal - .065f;
        internal const float LatchGlitch = Key + .05f, HeadGlitch = NewYearTiming.Setup + 2.55f;
        internal const float PopGlitch = NewYearTiming.PopTime, TailGlitch = NewYearTiming.PopTime + 4.6f;
        internal const float StarLead = NewYearTiming.Star;
        internal const float EndSlip = .10f, EndRoll = .72f, EndLock = 1.49f;
        internal const float Dropout = NewYearTiming.BlueAt - NewYearTiming.TrackingLoss;

        internal static AudioClip Create(float seconds)
        {
            var samples = new float[Max(1, RoundToInt(Rate * seconds))];
            InputHum(samples, 0, NewYearTiming.NoSignal);
            PowerAndFocus(samples);
            uint seed = 0x73484353u;
            // Record key, latch, then the roller seating against the capstan.
            Strike(samples, Key, 1710, .052f, ref seed);
            Strike(samples, Key + .018f, 505, .036f, ref seed);
            Strike(samples, Key + .079f, 220, .023f, ref seed);

            float phase = 0, low = 0, high = 0;
            for (int i = RoundToInt(Key * Rate); i < samples.Length; ++i)
            {
                float t = (float)i / Rate;
                float drive = Clamp01((t - Key) * 3);
                float noise = Noise(ref seed);
                low += .042f * (noise - low);
                high += .72f * (noise - high);
                phase += (62 + 85 * drive + 4 * low) / Rate;
                if (phase >= 1) phase -= 1;
                float motor = 4 * Abs(phase - .5f) - 1;
                float friction = .0036f * (high - low);
                float spin = motor * (.0009f + .007f * (1 - drive));
                samples[i] += (friction + spin) * Min(1, drive * 5) * Min(1, (samples.Length - 1 - i) / 6000f);
            }

            Tracking(samples, LatchGlitch, ref seed);
            Tracking(samples, HeadGlitch, ref seed);
            Tracking(samples, PopGlitch, ref seed);
            Tracking(samples, TailGlitch, ref seed);

            // Only the escaping gas. The bottle already has a separate pop.
            float air = 0, bubbles = 0;
            int start = RoundToInt(NewYearTiming.PopTime * Rate);
            int length = Min(Rate * 17 / 10, samples.Length - start);
            for (int i = 0; i < length; ++i)
            {
                float t = (float)i / Rate;
                float gas = Noise(ref seed);
                air += .34f * (gas - air);
                bubbles *= .982f;
                if (Noise(ref seed) > .992f) bubbles = .013f;
                float pressure = Min(1, 25 * t) * (1 - (float)i / length);
                samples[start + i] += (gas - air) * (.014f + bubbles) * pressure;
            }

            return Clip("VHS record and champagne foam", samples);
        }

        internal static AudioClip CreateEnding()
        {
            var data = new float[RoundToInt(Rate * (Dropout + NewYearTiming.EndHold))];
            uint seed = 0x415632u;
            Tracking(data, EndSlip, ref seed);
            Tracking(data, EndRoll, ref seed);
            Tracking(data, EndLock, ref seed);
            Strike(data, EndLock+.018f, 174, .039f, ref seed);
            // The two dragging rollers beat against one another as the belt
            // slips. Leave a short, completely silent black field before AV.
            float low = 0, phase = 0;
            int stop = RoundToInt((Dropout-.10f) * Rate);
            for (int i = 0; i < stop; i++)
            {
                float t = (float)i / Rate;
                float noise = Noise(ref seed);
                low += .12f * (noise-low);
                float drag = NewYearCut.Smooth(0,Dropout,t);
                phase += (92-51*drag+3*Sin(12*t)+6*low)*(2*PI/Rate);
                float rumble = Sin(phase)+.61f*Sin(phase*1.038f+low)+.26f*Sin(phase*2.07f);
                float scrape = Exp(-9*Abs(t-EndRoll)) + Exp(-6*Abs(t-EndLock));
                float level = .012f*scrape + .036f*Exp(-10*Abs(t-Dropout+.22f));
                float jam = (.012f+.014f*drag)*rumble + .042f*low*scrape;
                data[i] += ((noise-low)*level + jam*Min(1,t*9)) * Min(1,(stop-1-i)/450f);
            }
            InputHum(data, RoundToInt(Dropout*Rate), NewYearTiming.EndHold);
            return Clip("VHS signal lost", data);
        }

        private static void InputHum(float[] samples, int start, float duration)
        {
            // The set hums on the empty AV input. Cut the hum with the picture,
            // leaving a moment of silence before the camcorder relay closes.
            uint seed = 0x415631u;
            int end = Min(samples.Length-start, RoundToInt(duration * Rate));
            for (int i = 0; i < end; ++i)
            {
                float phase = 2 * PI * 50 * i / Rate;
                float mains = .010f * Sin(phase) + .016f * Sin(2 * phase) + .004f * Sin(4 * phase);
                float envelope = Min(1, Min(i / (Rate * .045f), (end - 1 - i) / (Rate * .054f)));
                samples[start+i] = envelope * (mains + .0018f * Noise(ref seed));
            }
            if (start == 0) Tracking(samples, SignalLock, ref seed);
        }

        private static void PowerAndFocus(float[] samples)
        {
            uint seed = 0x4C454E53u;
            Strike(samples, NewYearTiming.NoSignal + .11f, 640, .034f, ref seed);
            Strike(samples, NewYearTiming.NoSignal + .143f, 165, .021f, ref seed);
            // Ring friction follows the hand, including the stop before it turns back.
            float previous = 0, phase = 0, low = 0, high = 0;
            int end = Min(samples.Length, RoundToInt(NewYearTiming.Setup * Rate));
            for (int i = RoundToInt(NewYearTiming.NoSignal * Rate); i < end; ++i)
            {
                float ring = NewYearTiming.FocusRing((float)i / Rate);
                float speed = Abs(ring - previous) * (Rate / 2.5f);
                previous = ring;
                float noise = Noise(ref seed);
                low += .055f * (noise - low);
                high += .32f * (noise - high);
                phase += (240 + 145 * speed) * (2 * PI / Rate);
                samples[i] += speed * (.012f * (high - low) + .003f * Sin(phase));
            }
        }

        internal static AudioClip CreateStar()
        {
            const float landing = StarLead + NewYearTiming.StarDock;
            var samples = new float[RoundToInt((landing + .64f) * Rate)];
            uint seed = 0x54565354u;
            float phase = 0, low = 0, high = 0;
            for (int i = 0; i < samples.Length; ++i)
            {
                float t = (float)i / Rate;
                float offset = t - StarLead;
                float rise = Min(1, t / StarLead);
                // A glossy rising sweep bends back down as the star recedes.
                float sweep = rise * rise * Exp(-4.6f * Max(0, offset));
                phase += (210 + 1590 * sweep + 28*Sin(39*t)) * (2 * PI / Rate);
                float scan = Sin(phase + .85f * Sin(phase * 1.43f)) + .38f*Sin(phase*1.016f);
                float noise = Noise(ref seed);
                low += .055f * (noise - low);
                high += (.24f + .55f * sweep) * (noise - high);
                float rush = sweep * (.050f * scan + .09f * (high - low));

                // A rounded low pulse and a bright fleck at full cover. The short
                // repeat softens into the village as the star leaves the frame.
                float flash = rise * Exp(-Abs(offset) * (offset < 0 ? 94 : 28));
                float hit = .094f * Cos(2 * PI * 116 * offset) + .061f * (noise - high);
                samples[i] = rush + flash * hit;
            }
            // Each shake produces several slightly separated pellet impacts.
            Shake(.15f,.67f);
            Shake(.37f,.44f);
            Shake(.64f,.65f);
            Shake(1.03f,.49f);
            Shake(StarLead-.06f,.92f);
            Glint(samples,landing,1594,.092f);
            Shake(landing+.027f,.77f);
            return Broadcast("Star and sleigh bells", samples, StarLead, .44f);

            void Shake(float at, float gain)
            {
                for (int bell=0; bell<4; ++bell)
                {
                    int hit = RoundToInt(Rate*(at+bell*.021f+.009f*Noise(ref seed)));
                    float speed = (1850+377*bell+46*Noise(ref seed))*(2*PI/Rate);
                    float ring = .022f*gain;
                    for (int i=0; i<Rate/2 && hit+i<samples.Length; ++i)
                    {
                        float p = speed*i;
                        float metal = Sin(p)+.73f*Sin(p*1.517f)+.46f*Sin(p*2.396f);
                        samples[hit+i] += ring*(metal+.35f*Noise(ref seed))*Min(1,i/24f);
                        ring *= .99951f;
                    }
                }
            }
        }

        internal static AudioClip CreateMusicWipe()
        {
            const float lead = NewYearMusicWipe.Lead;
            var samples = new float[RoundToInt((lead+NewYearMusicWipe.Tail)*Rate)];
            uint seed = 0x4348524du;
            float phase=0, low=0, high=0;
            for (int i=0; i<samples.Length; ++i)
            {
                float t=(float)i/Rate, offset=t-lead;
                // A bent electronic whistle streaks across the stereo field.
                // The ribbon closes on a punch, leaving room for the record.
                float pass=offset<0 ? NewYearCut.Smooth(0,lead,t) : Exp(-7*offset);
                float hz=117+1240*pass*pass+67*Sin(17*t);
                phase+=hz*(2*PI/Rate);
                float whistle=Sin(phase+1.2f*Sin(phase*1.31f))+.48f*Sin(phase*2.014f);
                float noise=Noise(ref seed);
                low+=.043f*(noise-low);
                high+=(.14f+.69f*pass)*(noise-high);
                samples[i]=pass*(.066f*whistle+.19f*(high-low));
                if (offset<0) continue;
                float thump=2*PI*(72*offset+6*(1-Exp(-42*offset)));
                samples[i]+=.19f*Sin(thump)*Exp(-20*offset)+.11f*noise*Exp(-36*offset);
            }
            Glint(samples,lead-.025f,1175,.068f);
            return Broadcast("Chrome star sweep",samples,lead,1);
        }

        private static void Glint(float[] samples, float at, float hz, float gain)
        {
            int start=RoundToInt(at*Rate);
            for (int i=start; i<samples.Length; ++i)
            {
                float t=(float)(i-start)/Rate;
                float p=2*PI*(hz*t-1.8f*(1-Exp(-75*t)));
                float chime=Sin(p)+.63f*Sin(1.011f*p)+.48f*Sin(2.39f*p);
                samples[i]+=gain*chime*Min(1,t*340)*Exp(-7*t);
            }
        }

        // Cross-feed the two short delays like a stereo rack unit. Fade the
        // returns into silence so the next cut never clips an echo.
        private static AudioClip Broadcast(string name, float[] samples, float centre, float width)
        {
            var stereo=new float[2*samples.Length];
            const int left=2*(Rate*89/1000), right=2*(Rate*127/1000);
            for (int i=0; i<samples.Length; ++i)
            {
                int n=2*i;
                float pan=width*(NewYearCut.Smooth(-.62f,.62f,(float)i/Rate-centre)-.5f);
                float fade=Min(1,(samples.Length-1-i)/1200f);
                stereo[n]=fade*(samples[i]*(1-pan)+(n<left ? 0 : .31f*stereo[n-left+1]));
                stereo[n+1]=fade*(samples[i]*(1+pan)+(n<right ? 0 : .27f*stereo[n-right]));
            }
            var clip=AudioClip.Create(name,samples.Length,2,Rate,false);
            clip.SetData(stereo,0);
            return clip;
        }

        private static AudioClip Clip(string name, float[] samples)
        {
            var clip = AudioClip.Create(name, samples.Length, 1, Rate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        private static float Noise(ref uint seed)
        {
            seed = unchecked(seed * 1664525u + 1013904223u);
            return (seed >> 8) / 8388608f - 1;
        }

        private static void Strike(float[] samples, float at, float hz, float gain, ref uint seed)
        {
            int start = RoundToInt(at * Rate);
            for (int i = 0; i < Rate / 24 && start + i < samples.Length; ++i)
            {
                samples[start + i] += gain * (Sin(2 * PI * hz * i / Rate) + .64f * Noise(ref seed));
                gain *= .993f;
            }
        }

        private static void Tracking(float[] samples, float at, ref uint seed)
        {
            // Brief head-switching crackle, repeated more faintly one field later.
            int start = RoundToInt(at * Rate);
            float gain = .023f;
            for (int i = 0; i < Rate / 60 && start + i < samples.Length; ++i)
            {
                float tick = gain * Noise(ref seed);
                samples[start + i] += tick;
                int repeat = start + i + Rate / 50;
                if (repeat < samples.Length) samples[repeat] += tick * .48f;
                gain *= .988f;
            }
        }
    }
}
