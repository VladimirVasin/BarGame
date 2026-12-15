using UnityEngine;
using UnityEngine.Rendering;

namespace BarPromenade
{
    [DisallowMultipleComponent]
    public sealed class CityArchShelterTea : MonoBehaviour
    {
        internal const int StandDay = 3;
        internal const int RadioDay = (int)CityArchShelterNpcStageKind.Listener + 1;
        private Transform lid, radio, dial, power, needle;
        private Renderer dialGlass;
        private MaterialPropertyBlock glassTint;
        private AudioClip waltz, boiling;
        private ParticleSystem plume;
        private ParticleSystem.Particle[] puffs;
        private AudioSource receiver, kettle;
        private bool muted, hushed;
        internal Vector3 Dial => dial.position - radio.right * .032f;
        internal Vector3 Switch => power.position - radio.right * .032f;
        internal float Tuning { get; private set; }
        internal bool RadioOff => hushed;

        internal void Initialize(CityArchShelterKit kit)
        {
            kit.Place(transform, "Stand");
            lid = kit.Place(transform, "Lid", new Vector3(0, 1.455f, .327f));
            radio = kit.Place(transform, "Radio", new Vector3(0, .90f, -.33f));
            glassTint = new MaterialPropertyBlock();
            dialGlass = radio.Find("Radio_Fb99869").GetComponent<Renderer>();
            dialGlass.sharedMaterial = CityNightResources.EmissiveMaterial;
            LightScale();
            dial = kit.Place(radio, "Dial", new Vector3(-.132f, .098f, -.164f));
            power = kit.Place(radio, "Switch", new Vector3(-.132f, .098f, -.091f));
            needle = kit.Place(radio, "Needle", new Vector3(-.131f, .201f, -.089f));
            gameObject.SetActive(false);
            if (!Application.isPlaying) return;
            var host = new GameObject("Samovar steam");
            host.transform.SetParent(transform, false);
            plume = host.AddComponent<ParticleSystem>();
            plume.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            puffs = new ParticleSystem.Particle[20];
            var main = plume.main;
            main.playOnAwake = false;
            main.maxParticles = puffs.Length;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            var emission = plume.emission;
            emission.enabled = false;
            var shape = plume.shape;
            shape.enabled = false;
            var renderer = host.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = CityNightResources.AtmosphereMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        internal void SetDay(int day)
        {
            bool visible = day >= StandDay;
            bool broadcasting = day >= RadioDay;
            bool startRadio = broadcasting && !radio.gameObject.activeSelf;
            radio.gameObject.SetActive(broadcasting);
            if (Application.isPlaying && visible && !kettle)
            {
                kettle = Sound(lid, false, .13f, 4);
                boiling = kettle.clip;
            }
            if (Application.isPlaying && broadcasting && !receiver)
            {
                receiver = Sound(radio, true, .21f, 7);
                waltz = receiver.clip;
            }
            if (startRadio && receiver && isActiveAndEnabled && !muted && !hushed) receiver.Play();
            gameObject.SetActive(visible);
        }

        internal void Sample(float time)
        {
            lid.localRotation = Quaternion.Euler(1.6f * Mathf.Sin(37 * time), 0, 1.2f * Mathf.Sin(46 * time));
            if (!plume) return;
            for (int i = 0; i < puffs.Length; i++)
            {
                bool smoke = i >= 10;
                float age = Mathf.Repeat(time * (smoke ? .67f : 1.16f) + i * .1f, 1);
                Vector3 source = smoke ? new Vector3(0, 1.807f, .327f) : new Vector3(-.135f, 1.481f, .37f);
                float drift = Mathf.Sin(2.3f * i + age * 5);
                Color tint = smoke ? new Color(.47f, .45f, .4f) : new Color(.94f, .94f, .87f);
                tint.a = .54f * (1 - age) * Mathf.Clamp01(12 * age);
                puffs[i] = new ParticleSystem.Particle
                {
                    position = source + age * new Vector3(-.11f + .055f * drift, smoke ? .53f : .46f, .07f * drift),
                    startColor = tint, startSize = .085f + age * .27f, startLifetime = 1,
                    remainingLifetime = 1 - .5f * age, rotation = i * 71 + age * 55
                };
            }
            plume.SetParticles(puffs, puffs.Length);
        }

        internal void Hush(bool value)
        {
            if (hushed == value) return;
            hushed = value;
            LightScale();
            if (receiver && receiver.isActiveAndEnabled) ResumeOrPause(receiver);
        }

        private void LightScale()
        {
            Color tint = hushed ? new Color(.044f, .026f, .012f) : new Color(1.22f, .49f, .094f);
            glassTint.SetColor("_BaseColor", tint);
            glassTint.SetColor("_Color", tint);
            glassTint.SetColor("_EmissionColor", tint);
            dialGlass.SetPropertyBlock(glassTint);
        }

        // One tuning curve drives both the recording and the hand on the dial.
        // Search across the carrier, settle briefly, drift back out and try again.
        private static float Sweep(float time)
        {
            float t = time % 6f;
            if (t < 2) return Mathf.SmoothStep(.04f, .95f, t * .5f);
            if (t < 3) return Mathf.SmoothStep(.95f, .62f, t - 2);
            if (t < 4.5f) return .62f + .009f * Mathf.Sin(4 * Mathf.PI * t);
            return Mathf.SmoothStep(.62f, .04f, (t - 4.5f) / 1.5f);
        }

        internal void Tune(float clock, float switchWeight)
        {
            power.localRotation = Quaternion.Euler(90 * switchWeight, 0, 0);
            if (hushed) return;
            Tuning = Sweep(receiver && receiver.isPlaying ? receiver.time : clock);
            dial.localRotation = Quaternion.Euler(Mathf.Lerp(-135, 135, Tuning), 0, 0);
            needle.localPosition = new Vector3(-.131f, .201f, Mathf.Lerp(-.175f, -.079f, Tuning));
        }

        private static AudioSource Sound(Transform origin, bool music, float gain, float distance)
        {
            var source = origin.gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = true;
            source.spatialBlend = 1;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = .85f;
            source.maxDistance = distance;
            source.dopplerLevel = 0;
            source.volume = gain;
            GameAudioMixer.Route(source, GameAudioGroup.SfxWorld);
            source.clip = CreateLoop(music);
            return source;
        }

        // A narrow-band original waltz, with a little receiver noise, and a separate bubbling hiss.
        private static AudioClip CreateLoop(bool music)
        {
            const int rate = 12000;
            const float tau = Mathf.PI * 2;
            float[] notes = { 220, 330, 349, 294, 262, 233, 196, 294, 330, 262, 233, 196,
                175, 262, 294, 349, 330, 294, 165, 247, 330, 294, 247, 208 };
            var sound = new float[music ? notes.Length * rate / 2 : rate * 3];
            var random = new System.Random(703);
            float noise = 0, whistlePhase = 0;
            for (int i = 0; i < sound.Length; i++)
            {
                float time = i / (float)rate;
                float t = time % .5f;
                noise = .65f * noise + .35f * ((float)random.NextDouble() * 2 - 1);
                if (music)
                {
                    float angle = tau * notes[i * 2 / rate] * t + .04f * Mathf.Sin(31 * t);
                    float envelope = Mathf.Min(1, t * 40) * (1 - t * 2);
                    float error = Mathf.Abs(Sweep(time) - .62f);
                    float hiss = Mathf.SmoothStep(0, 1, (error - .012f) * 9);
                    whistlePhase = Mathf.Repeat(whistlePhase + (240 + 2400 * error) / rate, 1);
                    float station = envelope * (.26f * Mathf.Sin(angle) + .13f * Mathf.Sin(2 * angle)
                        + .058f * Mathf.Sin(3 * angle));
                    float search = .39f * noise + .075f * Mathf.Sin(tau * whistlePhase)
                        + .04f * Mathf.Sin(tau * (whistlePhase + time * 48));
                    sound[i] = Mathf.Lerp(station + .024f * noise, search, hiss);
                }
                else
                {
                    float bubble = (time + .02f * Mathf.Sin(tau * time * 3)) % .125f;
                    sound[i] = noise * (.48f + .14f * Mathf.Sin(tau * time * 4)) +
                        .22f * Mathf.Sin(tau * bubble * (325 + bubble * 1800)) * Mathf.Max(0, 1 - bubble * 22);
                }
            }
            var clip = AudioClip.Create(music ? "Arch radio" : "Samovar", sound.Length, 1, rate, false);
            clip.SetData(sound, 0);
            return clip;
        }

        private void OnEnable()
        {
            if (!kettle) return;
            plume.Play();
            plume.Pause();
            muted = true;
            Update();
        }

        private void Update()
        {
            bool pause = GameTimeScaleRuntime.IsPaused || !GameSessionState.IsGameTimeRunning;
            if (!kettle || pause == muted) return;
            muted = pause;
            ResumeOrPause(kettle);
            if (receiver && receiver.isActiveAndEnabled) ResumeOrPause(receiver);
        }

        private void ResumeOrPause(AudioSource source)
        {
            if (muted || (source == receiver && hushed)) source.Pause();
            else
            {
                source.UnPause();
                if (!source.isPlaying) source.Play();
            }
        }

        private void OnDisable()
        {
            if (receiver) receiver.Stop();
            if (kettle) kettle.Stop();
        }

        private void OnDestroy()
        {
            if (waltz) Destroy(waltz);
            if (boiling) Destroy(boiling);
        }
    }
}
