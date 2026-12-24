using System;
using System.Threading;
using UnityEngine;
using Path = BarPromenade.CityBroadcastAcoustics.Path;

namespace BarPromenade
{
    // One filtered transmission shared by all arrivals. Only the diffuse bus owns a tail.
    internal static class CityBroadcastAudio
    {
        internal const int Rate = RussianVocalizerSynthesis.SampleRate;
        internal const float Lead = .49f;
        internal const float Tail = 5.5f;

        // Worker only. The switch and air are excerpts from the existing mono foley masters.
        internal static float[] Prepare(QwenSpeechBank.Take take, float[] contact, float[] air,
            CancellationToken token)
        {
            float[] voice = take.Read(take.Samples, token);
            int start = (int)(Rate * Lead);
            int release = start + voice.Length + Rate / 6;
            var output = new float[release + (int)(Rate * Tail)];
            float bass = 0, treble = 0, cone = 0, previous = 0, envelope = 0;
            for (int i = 0; i < release + Rate / 4; i++)
            {
                if ((i & 4095) == 0) token.ThrowIfCancellationRequested();
                int n = i - start;
                float x = n >= 0 && n < voice.Length ? voice[n] : 0;
                if (air != null && i < release)
                {
                    int k = i % air.Length;
                    x += (air[k] - air[k == 0 ? air.Length - 1 : k - 1]) * (n < 0 ? .38f : .09f);
                }
                int j = i < release ? i : i - release;
                if (contact != null && j < Rate / 5 && j < contact.Length / 2)
                    x += .42f * contact[j + (i < release ? 0 : contact.Length / 2)] * (1f - j * 5f / Rate);
                // Band-limit the driver, emphasize the midrange, compress peaks, then soften clipping.
                bass += .093f * (x - bass);
                float high = x - bass;
                cone += .37f * (high - cone);
                float mid = high + .62f * (cone - previous);
                previous += .19f * (cone - previous);
                float peak = Math.Abs(mid);
                envelope += (peak > envelope ? .02f : .00048f) * (peak - envelope);
                float driven = 2.5f * mid / (1 + 3.4f * envelope);
                treble += .72f * (driven / (1 + .82f * Math.Abs(driven)) - treble);
                output[i] = treble;
            }
            return output;
        }

        internal sealed class Arrival
        {
            internal readonly AudioSource Source;
            private readonly AudioLowPassFilter filter;
            private readonly AudioReverbFilter reverb;
            internal int Id { get; private set; } = int.MinValue;
            internal bool Claimed;
            private bool playing, paused;
            private Path path;

            internal Arrival(Transform parent, bool wet)
            {
                var host = new GameObject(wet ? "City diffuse return" : "Street arrival");
                host.transform.SetParent(parent, false);
                Source = host.AddComponent<AudioSource>();
                Source.playOnAwake = false;
                Source.volume = 0;
                filter = CityWorkAudio.Configure(Source, false, 4400, 150, false);
                Source.minDistance = 149; // path gain already includes both legs
                Source.priority = wet ? 150 : 133;
                if (!wet) return;
                Source.spatialBlend = .16f;
                Source.spread = 150;
                reverb = host.AddComponent<AudioReverbFilter>();
                reverb.reverbPreset = AudioReverbPreset.User;
                reverb.dryLevel = -10000;
                reverb.room = -250;
                reverb.roomHF = -900;
                reverb.decayHFRatio = .49f;
                reverb.reflectionsLevel = -1600;
                reverb.reflectionsDelay = .075f;
                reverb.reverbDelay = .049f;
                reverb.reverbLevel = 180;
                reverb.diffusion = 92;
                reverb.density = 88;
            }

            internal void Set(Path next, float decay)
            {
                Claimed = true;
                if (Id != next.Id)
                {
                    Clear();
                    Id = next.Id;
                    Source.transform.position = next.Point;
                }
                path = next;
                if (reverb && decay > 0 && Mathf.Abs(reverb.decayTime - decay) > .01f)
                    reverb.decayTime = playing ? Mathf.Lerp(reverb.decayTime, decay, .24f) : decay;
            }

            internal void Pause(bool value)
            {
                if (!playing || paused == value) return;
                paused = value;
                if (value) Source.Pause();
                else Source.UnPause();
            }

            internal void Mix(AudioClip clip, float clock, float gain, float cutoff, float dt)
            {
                float blend = 1 - Mathf.Exp(-dt * 15);
                Source.volume = Mathf.Lerp(Source.volume, Claimed ? path.Gain * gain : 0, blend);
                if (!Claimed && Source.volume < .001f)
                {
                    if (Id != int.MinValue) Clear();
                    return;
                }
                if (Id == int.MinValue) return;
                Source.transform.position = Vector3.Lerp(Source.transform.position, path.Point, blend);
                filter.cutoffFrequency = Mathf.Lerp(filter.cutoffFrequency, Mathf.Min(cutoff, path.Cutoff), blend);
                float phase = clock - path.Delay;
                if (phase < 0 || phase >= clip.length) return;
                if (!playing)
                {
                    Source.clip = clip;
                    Source.timeSamples = Math.Min(clip.samples - 1, (int)(phase * Rate));
                    Source.Play();
                    playing = true;
                }
                // Track moving path length gently, without restarting a syllable at a cell boundary.
                float drift = phase - Source.timeSamples / (float)Rate;
                Source.pitch = GameTimeScaleRuntime.PerceptionPlaybackRate + Mathf.Clamp(drift * .65f, -.035f, .035f);
            }

            internal void Clear()
            {
                Source.Stop();
                Source.clip = null;
                Source.volume = 0;
                Id = int.MinValue;
                playing = paused = false;
            }
        }
    }
}
