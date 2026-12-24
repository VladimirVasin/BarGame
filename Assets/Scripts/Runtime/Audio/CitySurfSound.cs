using System;
using System.Collections.Generic;
using UnityEngine;

namespace BarPromenade
{
    /// <summary>
    /// Deterministic surf loop: a dark low-passed rumble that swells
    /// and eases on two slow envelopes, with a brighter breaker hiss
    /// gated onto each crest — crossfaded into a seamless nine second
    /// bed, the rain synthesis's shape slowed to the sea's clock.
    ///
    /// The envelopes complete whole cycles inside the loop (two and
    /// three per bed), so the swell itself is seam-free by
    /// construction and only the noise needs the crossfade.
    /// </summary>
    public static class CitySurfAmbienceSynthesis
    {
        public const int SampleRate = 22050;
        public const float Duration = 9f;
        public const int CrossfadeSamples = 4096;

        private const uint NoiseSeed = 0x53555246u; // "SURF"

        public static float[] GenerateSamples()
        {
            int sampleCount = Mathf.RoundToInt(SampleRate * Duration);
            var samples = new float[sampleCount + CrossfadeSamples];
            uint state = NoiseSeed;
            float rumble = 0f;
            float hiss = 0f;

            for (int index = 0; index < samples.Length; index++)
            {
                float seconds = (float)index / SampleRate;
                float white = NextNoise(ref state);

                // The body: noise filtered far darker than rain's, the
                // weight of water rather than the patter of it.
                rumble += 0.085f * (white - rumble);

                // Two swell envelopes, two and three cycles per bed,
                // never cresting together.
                float swell =
                    0.5f +
                    0.30f * Mathf.Sin(
                        2f * Mathf.PI * seconds * (2f / Duration)) +
                    0.20f * Mathf.Sin(
                        2f * Mathf.PI * seconds * (3f / Duration) +
                        1.9f);

                // The breaker: a brighter band that only exists near
                // the crest of the swell, the wave actually falling.
                hiss += 0.42f * (white - hiss);
                float breaker = Mathf.Clamp01((swell - 0.62f) * 3.2f);

                samples[index] = Mathf.Clamp(
                    rumble * (0.55f + swell * 1.05f) * 2.4f +
                    (hiss - rumble) * breaker * 0.34f,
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
            float[] samples = RecordedFoley.Read("Surf", frames: Mathf.RoundToInt(SampleRate * Duration))
                ?? GenerateSamples();
            AudioClip clip = AudioClip.Create(
                "CitySurfAmbience",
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
    /// Plays one synthesized surf voice at the nearest point of the real,
    /// finite waterline. Spatial rolloff makes the sea disappear with
    /// distance while retaining an unambiguous shoreward direction.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(AudioSource))]
    [RequireComponent(typeof(AudioLowPassFilter))]
    public sealed class CitySurfSoundPlayer : MonoBehaviour
    {
        public const int OwnedSourceCount = 1;
        public const float MaximumVolume = 0.10f;
        public const float FarCutoffFrequency = 900f;
        public const float ShoreCutoffFrequency = 2600f;
        public const float MinimumDistance = 4f;
        public const float MaximumDistance = 44f;
        public const float ActivationMargin = 4f;

        private const float MinimumAudibleIntensity = 0.005f;

        private AudioClip generatedClip;
        private float appliedIntensity = -1f;
        private CitySeacoastPlan coast;
        private float sourceHeight;
        private float exposure = 1f;
        private float occlusionVolume = 1f;
        private float occlusionCutoff = float.MaxValue;

        public AudioSource Source { get; private set; }
        public AudioLowPassFilter ToneFilter { get; private set; }
        public Vector3 Anchor =>
            Source != null ? Source.transform.position : Vector3.zero;
        public AudioClip ActiveClip => Source ? Source.clip : null;
        public float Intensity =>
            appliedIntensity < 0f ? 0f : appliedIntensity;

        private void Awake()
        {
            Source = GetComponent<AudioSource>();
            ToneFilter = GetComponent<AudioLowPassFilter>();
            ConfigureSource(Source, ToneFilter);
        }

        public void SetShoreline(CitySeacoastPlan plan)
        {
            coast = plan;
            if (coast == null)
            {
                StopAll();
                return;
            }

            CitySeacoastFrame frame = plan.Frame;
            sourceHeight = frame.SeaTopY + 0.18f;
            Source.transform.position = new Vector3(
                frame.BeachRowBounds.center.x,
                sourceHeight,
                frame.WaterlineZ + .35f);
        }

        public void SetIntensity(float intensity)
        {
            float clamped = Mathf.Clamp01(intensity);
            if (clamped.Equals(appliedIntensity))
            {
                return;
            }

            appliedIntensity = clamped;
            ApplyMix();
        }

        public void SetOcclusion(CitySoundOcclusionSample occlusion)
        {
            if (occlusionVolume.Equals(occlusion.VolumeMultiplier) &&
                occlusionCutoff.Equals(
                    occlusion.MaximumCutoffFrequency))
            {
                return;
            }

            occlusionVolume = occlusion.VolumeMultiplier;
            occlusionCutoff = occlusion.MaximumCutoffFrequency;
            ApplyMix();
        }

        private void ApplyMix()
        {
            float intensity = Mathf.Max(0f, appliedIntensity);
            float volume = intensity <= MinimumAudibleIntensity
                ? 0f
                : MaximumVolume *
                  Mathf.Pow(intensity, 0.85f) *
                  occlusionVolume * exposure;
            float directCutoff = Mathf.Lerp(
                FarCutoffFrequency,
                ShoreCutoffFrequency,
                intensity);
            Source.volume = volume;
            ToneFilter.cutoffFrequency = Mathf.Min(
                directCutoff * exposure,
                occlusionCutoff);
            if (volume <= 0f && Source.isPlaying)
            {
                Source.Stop();
            }
        }

        public void SetListenerPosition(Vector3 listenerPosition)
        {
            if (coast == null)
            {
                return;
            }

            // One voice follows the nearest point of the finite waterline.
            // It remains visibly explainable as surf, avoids four copies of
            // the same loop and cannot produce phase seams along the beach.
            Vector2 surf = coast.NearestWaterline(listenerPosition);
            Source.transform.position = new Vector3(surf.x, sourceHeight, surf.y + .35f);
            var f = coast.Frame;
            float cove = Mathf.InverseLerp(f.BeachRowBounds.xMax - 5f, f.BeachRowBounds.xMax + 10f, surf.x);
            float cliff = Mathf.InverseLerp(f.BeachRowBounds.xMin + 22f, f.BeachRowBounds.xMin, surf.x);
            float shelter = coast.Port == null ? 0f :
                1f - Mathf.SmoothStep(0f, 1f, Mathf.Abs(surf.x - coast.Port.Origin.x) / 32f);
            float muffled = Mathf.Max(cove, shelter * .67f);
            // The sheltered bay deepens and gains weight where the wash strikes concrete.
            float impact = coast.WallBreaker is { } wall
                ? 1f - Mathf.SmoothStep(0f, 1f, (listenerPosition - wall).sqrMagnitude / 144f) : 0f;
            Source.pitch = 1f - .095f * cliff - .054f * muffled - .074f * impact;
            float openness = Mathf.Min(1f, 1f - .38f * muffled + .25f * impact);
            if (!Mathf.Approximately(exposure, openness))
            {
                exposure = openness;
                ApplyMix();
            }
            float activeDistance = MaximumDistance + ActivationMargin;
            Vector3 delta = Source.transform.position - listenerPosition;
            delta.y = 0f;
            bool shouldRun =
                appliedIntensity > MinimumAudibleIntensity &&
                delta.sqrMagnitude <= activeDistance * activeDistance;
            if (shouldRun && !Source.isPlaying)
            {
                Source.Play();
            }
            else if (!shouldRun && Source.isPlaying)
            {
                Source.Stop();
            }
        }

        private void ConfigureSource(
            AudioSource source,
            AudioLowPassFilter filter)
        {
            source.playOnAwake = false;
            source.loop = true;
            source.spatialBlend = 1f;
            source.dopplerLevel = 0f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = MinimumDistance;
            source.maxDistance = MaximumDistance;
            source.spread = 72f;
            source.priority = 184;
            source.volume = 0f;
            source.clip = RecordedFoley.Bed("AirShore")
                ?? (generatedClip = CitySurfAmbienceSynthesis.CreateRuntimeClip());
            source.reverbZoneMix = 0.7f;
            GameAudioMixer.Route(
                source,
                GameAudioGroup.AmbienceDetails);

            filter.cutoffFrequency = FarCutoffFrequency;
            filter.lowpassResonanceQ = 1f;
        }

        private void StopAll()
        {
            Source?.Stop();
        }

        private void OnDestroy()
        {
            StopAll();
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

    /// <summary>
    /// Keeps the surf source on the nearest physical waterline point and
    /// drives its breaker strength from deterministic weather wind.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CitySurfSoundController : MonoBehaviour
    {
        public const float OcclusionRefreshSeconds = 0.25f;

        private CitySurfSoundPlayer player;
        private Transform listener;
        private CitySoundOcclusion.Geometry occlusionGeometry;
        private float occlusionCountdown;
        private bool ready;

        public void Initialize(
            CitySurfSoundPlayer surfPlayer,
            Transform listenerTransform,
            CitySeacoastPlan seacoastPlan,
            IReadOnlyList<BuildingLot> occlusionLots)
        {
            player = surfPlayer != null
                ? surfPlayer
                : throw new ArgumentNullException(nameof(surfPlayer));
            listener = listenerTransform != null
                ? listenerTransform
                : throw new ArgumentNullException(
                    nameof(listenerTransform));
            if (occlusionLots == null) throw new ArgumentNullException(nameof(occlusionLots));
            occlusionGeometry = null;
            ready = false;
            if (seacoastPlan == null)
            {
                ready = false;
                player.SetIntensity(0f);
                return;
            }

            player.SetShoreline(seacoastPlan);
            occlusionGeometry = CitySoundOcclusion.Capture(occlusionLots);
            ready = true;
        }

        private void Update()
        {
            if (!ready || player == null || listener == null)
            {
                return;
            }

            WindSample wind = CityWindField.Gust(GameWeatherRules.EvaluateCurrentWind(), Time.time);
            player.SetIntensity(Mathf.Clamp01(
                0.72f + 0.28f * wind.Strength01));
            player.SetListenerPosition(listener.position);
            occlusionCountdown -= Time.deltaTime;
            if (occlusionCountdown <= 0f)
            {
                occlusionCountdown = OcclusionRefreshSeconds;
                player.SetOcclusion(occlusionGeometry.Evaluate(
                    player.Anchor,
                    listener.position));
            }
        }

        private void OnDestroy() { ready = false; occlusionGeometry = null; }
    }
}
