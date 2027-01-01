using System;
using UnityEngine;

namespace BarPromenade
{
    /// <summary>
    /// Deterministic broadband rain loop: filtered pseudo-random noise with a
    /// slow patter envelope, crossfaded into a seamless 4 second bed.
    /// </summary>
    public static class CityRainAmbienceSynthesis
    {
        public const int SampleRate = 22050;
        public const float Duration = 4f;
        public const int CrossfadeSamples = 2048;

        private const uint NoiseSeed = 0x5241494Eu;

        public static float[] GenerateSamples()
        {
            int sampleCount = Mathf.RoundToInt(SampleRate * Duration);
            var samples = new float[sampleCount + CrossfadeSamples];
            uint state = NoiseSeed;
            float body = 0f;
            float patter = 0f;

            for (int index = 0; index < samples.Length; index++)
            {
                float white = NextNoise(ref state);
                body += 0.30f * (white - body);
                float magnitude = white < 0f ? -white : white;
                patter += 0.0018f * (magnitude - patter);
                float envelope = 0.62f + patter * 2.4f;
                samples[index] = Mathf.Clamp(
                    body * envelope,
                    -0.72f,
                    0.72f);
            }

            var looped = new float[sampleCount];
            Array.Copy(samples, looped, sampleCount);
            for (int index = 0; index < CrossfadeSamples; index++)
            {
                float fade = (float)index / CrossfadeSamples;
                looped[index] =
                    looped[index] * fade +
                    samples[sampleCount + index] * (1f - fade);
            }

            return looped;
        }

        internal static AudioClip CreateRuntimeClip()
        {
            float[] samples = RecordedFoley.Read("Rain", frames: Mathf.RoundToInt(SampleRate * Duration))
                ?? GenerateSamples();
            AudioClip clip = AudioClip.Create(
                "CityRainAmbience",
                samples.Length,
                1,
                SampleRate,
                false);
            clip.SetData(samples, 0);
            clip.hideFlags = HideFlags.DontSave;
            return clip;
        }

        private static float NextNoise(ref uint state)
        {
            state ^= state << 13;
            state ^= state >> 17;
            state ^= state << 5;
            return state * (2f / uint.MaxValue) - 1f;
        }
    }

    /// <summary>
    /// Plays the rain bed and maps the continuous weather
    /// intensity onto loudness and brightness, so light rain stays a soft
    /// distant hiss while heavy rain moves closer and sharper.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(AudioSource))]
    [RequireComponent(typeof(AudioLowPassFilter))]
    public sealed class CityRainSoundPlayer : MonoBehaviour
    {
        public const float MaximumVolume = 0.115f;
        public const float QuietCutoffFrequency = 1500f;
        public const float HeavyCutoffFrequency = 3600f;

        /// <summary>
        /// One source, on this player's own GameObject. Scene audio budgets
        /// are asserted against owner constants rather than a hand-counted
        /// total, so this is the number they read.
        /// </summary>
        public const int OwnedSourceCount = 1;

        private const float MinimumAudibleIntensity = 0.005f;

        private AudioClip generatedClip;
        private AudioClip lightRain, downpour;
        private float appliedIntensity = -1f;

        public AudioSource Source { get; private set; }
        public AudioLowPassFilter ToneFilter { get; private set; }
        public AudioClip ActiveClip => Source ? Source.clip : null;
        public float Intensity =>
            appliedIntensity < 0f ? 0f : appliedIntensity;

        private void Awake()
        {
            Source = GetComponent<AudioSource>();
            ToneFilter = GetComponent<AudioLowPassFilter>();

            Source.playOnAwake = false;
            Source.loop = true;
            Source.spatialBlend = 0f;
            Source.dopplerLevel = 0f;
            Source.priority = 160;
            Source.volume = 0f;
            downpour = RecordedFoley.Bed("AirRain");
            if (!downpour) downpour = generatedClip = CityRainAmbienceSynthesis.CreateRuntimeClip();
            lightRain = RecordedFoley.Bed("AirRainLight") ?? downpour;
            Source.clip = downpour;
            GameAudioMixer.Route(
                Source,
                GameAudioGroup.AmbienceBeds);

            ToneFilter.cutoffFrequency = QuietCutoffFrequency;
            ToneFilter.lowpassResonanceQ = 1f;
            Source.Play();
        }

        /// <summary>
        /// The bed is started once in Awake; a rain object re-activated
        /// with a resident City restarts it here, at the volume the last
        /// intensity left on the source.
        /// </summary>
        private void OnEnable()
        {
            if (Source != null && Source.clip != null && !Source.isPlaying)
            {
                Source.Play();
            }
        }

        internal float DoorGain { get; private set; } = 1f;

        internal void SetDoorGain(float gain)
        {
            if (DoorGain == gain) return;
            DoorGain = gain;
            ApplyLevel(Intensity);
        }

        private float cover;
        internal void SetCover(float value)
        {
            if (Mathf.Abs(value - cover) < .001f) return;
            cover = Mathf.Clamp01(value);
            ApplyLevel(Intensity);
        }

        public void SetIntensity(float intensity)
        {
            float clamped = Mathf.Clamp01(intensity);
            if (clamped.Equals(appliedIntensity))
            {
                return;
            }

            // Pick a recording only at the dry edge. A continuous storm keeps its phase
            // and is shaped by intensity and shelter even when the forecast changes.
            if (appliedIntensity <= MinimumAudibleIntensity && clamped > MinimumAudibleIntensity && Source)
            {
                bool light = GameWeatherRules.EvaluateCurrent().Kind == WeatherKind.LightRain;
                AudioClip next = light && clamped <= GameWeatherRules.LightRainIntensity ? lightRain : downpour;
                if (Source.clip != next)
                {
                    Source.clip = next;
                    if (isActiveAndEnabled) Source.Play();
                }
            }
            appliedIntensity = clamped;
            ApplyLevel(clamped);
        }

        private void ApplyLevel(float clamped)
        {
            if (Source == null)
            {
                return;
            }

            if (clamped <= MinimumAudibleIntensity)
            {
                Source.volume = 0f;
                return;
            }

            Source.volume =
                DoorGain * MaximumVolume * Mathf.Pow(clamped, 0.85f) * Mathf.Lerp(1f, .34f, cover);
            ToneFilter.cutoffFrequency = Mathf.Lerp(
                QuietCutoffFrequency,
                HeavyCutoffFrequency,
                clamped) * Mathf.Lerp(1f, .48f, cover) * Mathf.Lerp(.32f, 1f, DoorGain);
        }

        private void OnDestroy()
        {
            if (generatedClip == null)
            {
                return;
            }

            if (Application.isPlaying)
            {
                Destroy(generatedClip);
            }
            else
            {
                DestroyImmediate(generatedClip);
            }

            generatedClip = null;
        }
    }
}
