using UnityEngine;

namespace BarPromenade
{
    // The frame, meter, conduit and cable belong to the tower. Only the engine on
    // its rubber feet moves. Entering an already dark district goes straight to Run.
    internal sealed class CityPetrolGenerator : MonoBehaviour
    {
        private enum Phase { Off, Crank, Run, Coast }
        private Transform motor, exhaust;
        private Vector3 rest;
        private ParticleSystem fumes;
        private AudioSource voice;
        private AudioLowPassFilter filter;
        private AudioClip crank, run, coast;
        private int slot, branch;
        private float emission, nextPath, shake;
        private Phase playing;
        private bool paused;
        private static readonly int Wind = Shader.PropertyToID("_CityWind");
        internal float Output { get; private set; } = 1;
        internal bool Running => playing == Phase.Run;

        internal void Prepare(Transform mount, int index)
        {
            slot = index;
            branch = CityPowerGrid.Line(mount.position);
            motor = CityWatchKit.Place(mount, "PetrolMotor");
            rest = motor.localPosition;
            exhaust = motor.Find("Exhaust");
            crank = Resources.Load<AudioClip>("Audio/PetrolStart");
            run = Resources.Load<AudioClip>("Audio/PetrolRun");
            coast = Resources.Load<AudioClip>("Audio/PetrolStop");
            var anchor = CityWatchKit.Mount(transform, "Engine sound", Vector3.zero, Quaternion.identity);
            anchor.position = mount.TransformPoint(-.23f, .43f, 1.92f);
            voice = anchor.gameObject.AddComponent<AudioSource>();
            voice.playOnAwake = false;
            filter = CityWorkAudio.Configure(voice, false, 6600, 86, false);
            fumes = exhaust.gameObject.AddComponent<ParticleSystem>();
            fumes.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = fumes.main;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 22;
            var rate = fumes.emission;
            rate.enabled = false;
            var shape = fumes.shape;
            shape.enabled = false;
            var fade = fumes.colorOverLifetime;
            fade.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(new[]{new GradientColorKey(Color.white,0),new GradientColorKey(Color.white,1)},
                new[]{new GradientAlphaKey(.85f,0),new GradientAlphaKey(0,1)});
            fade.color = gradient;
            var size = fumes.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.Linear(0,.17f,1,1));
            var renderer = fumes.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = CityNightResources.Smoke;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        internal static float Load(double minute, int line, int day, int index, out float started, out float stopped)
        {
            float delay = CityPowerSchedule.Delay(line, day);
            started = ((float)minute - delay) * GameTimeState.RealSecondsPerGameMinute - 1.2f - .17f * (index % 4);
            stopped = ((float)minute - CityPowerSchedule.Restore - delay * 1.18f) * GameTimeState.RealSecondsPerGameMinute - 3.3f;
            if (started < 0) return CityPowerSchedule.Voltage(minute, line, day);
            if (stopped >= 0) return 1;
            float warm = Mathf.InverseLerp(2.54f, 3.5f, started);
            return Mathf.SmoothStep(0, 1, warm) * (1 - .09f * Mathf.Max(0, 1 - Mathf.Abs(started - 3.64f) * 6));
        }

        private void Update()
        {
            if (!voice) return;
            bool pause = GameTimeScaleRuntime.IsPaused || !GameSessionState.IsGameTimeRunning;
            if (paused != pause)
            {
                if (pause) { voice.Pause(); fumes.Pause(); }
                else { voice.UnPause(); if (fumes.isPaused) fumes.Play(); }
                paused = pause;
            }
            if (paused) return;
            Output = Load(GameSessionState.GameTimeOfDayMinutes, branch, GameSessionState.GameDayIndex, slot,
                out float sinceStart, out float sinceStop);
            Phase phase = sinceStart < 0 || sinceStop >= 3.07f ? Phase.Off :
                sinceStop >= 0 ? Phase.Coast : sinceStart < 3.6f ? Phase.Crank : Phase.Run;
            if (phase == Phase.Off && playing == Phase.Off) return;
            var listener = WorldSoundListener.Active;
            float distance = listener ? Vector3.Distance(listener.Ear, voice.transform.position) : 0;
            if (phase != playing)
            {
                playing = phase;
                voice.Stop();
                motor.localPosition = rest;
                nextPath = 0;
                if (phase == Phase.Off)
                {
                    fumes.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                    return;
                }
                voice.clip = phase == Phase.Crank ? crank : phase == Phase.Run ? run : coast;
                voice.loop = phase == Phase.Run;
                voice.pitch = phase == Phase.Run ? .964f + .013f * slot : 1;
                if (voice.clip)
                {
                    voice.time = Mathf.Clamp(phase == Phase.Crank ? sinceStart :
                        phase == Phase.Run ? (sinceStart + slot * .53f) % run.length : sinceStop, 0, voice.clip.length - .01f);
                    voice.Play();
                }
            }
            if (Time.unscaledTime >= nextPath)
            {
                nextPath = Time.unscaledTime + .18f;
                if (distance > 86) voice.volume = 0;
                else
                {
                    var path = WorldSoundListener.Sample(voice.transform.position, 86, transform.parent);
                    CityWorkAudio.Mix(voice, filter, (phase == Phase.Run ? .53f : .84f) /
                        (1 + distance * .065f), Mathf.Lerp(7300, 970, distance / 78), path);
                }
            }
            if (distance > 37) { motor.localPosition = rest; return; }
            float vibration = phase == Phase.Crank ? .009f : phase == Phase.Coast ?
                .007f * Mathf.Clamp01(1 - sinceStop / 2.55f) : .0035f;
            shake += Time.deltaTime * (phase == Phase.Run ? 108 : 56);
            motor.localPosition = rest + vibration * new Vector3(Mathf.Sin(shake), Mathf.Sin(shake * 1.37f) * .6f, 0);
            if (sinceStart < 1.1f || sinceStop > 1.3f || (emission -= Time.deltaTime) > 0) return;
            bool starting = phase == Phase.Crank;
            emission = starting ? .087f : .31f;
            Vector4 wind = Shader.GetGlobalVector(Wind);
            if (!fumes.isPlaying) fumes.Play();
            fumes.Emit(new ParticleSystem.EmitParams {
                position = exhaust.position,
                velocity = transform.parent.right * .39f + Vector3.up * .51f +
                    new Vector3(wind.x, 0, wind.y) * wind.z * .85f,
                startColor = new Color(.40f,.40f,.37f, starting ? .32f : .115f),
                startSize = starting ? .67f : .43f, startLifetime = 1.48f,
                rotation = shake * 12
            }, 1);
        }

        private void OnDisable()
        {
            if (voice) voice.Stop();
            if (fumes) fumes.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            if (motor) motor.localPosition = rest;
            playing = Phase.Off;
            paused = false;
        }
    }
}
