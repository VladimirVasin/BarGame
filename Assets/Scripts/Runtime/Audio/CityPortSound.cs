using System;
using System.Collections.Generic;
using UnityEngine;

namespace BarPromenade
{
    /// <summary>Bounded physical voices. Seeking reconstructs state without replaying cargo impacts.</summary>
    [DefaultExecutionOrder(210)]
    public sealed class CityPortSound : MonoBehaviour
    {
        // Announce the approach while the hull is still coming in; departure
        // gets its signal just before the vessel starts moving away.
        public const double ArrivalHornAtSeconds = CityPortCycle.ApproachDurationSeconds - 20d;
        public const double DepartureHornAtSeconds = CityPortCycle.CycleDurationSeconds -
            CityPortCycle.IdleDurationSeconds - CityPortCycle.DepartDurationSeconds - 4d;
        public const float HornTailSeconds = 4.6f;
        public const float ArrivalHornTailSeconds = 7.2f;
        private CityPortController port;
        private Transform engineAnchor, hornAnchor, refrigerationAnchor;
        private Transform driveAnchor;
        private readonly AudioSource[] loops = new AudioSource[4];
        private readonly AudioClip[] clips = new AudioClip[5];
        private readonly bool[] started = new bool[4];
        private readonly float[] gain = new float[4];
        private readonly CityWorkSoundPath[] loopPaths = new CityWorkSoundPath[4];
        private AudioSource contact, horn;
        private CityWorkSoundPath contactPath, hornPath;
        private AudioClip hornClip, arrivalHornClip;
        private AudioEchoFilter hornEcho;
        private AudioReverbFilter hornReverb;
        private bool hornSignalActive;
        private long lastArrivalHornCycle = -1, lastDepartureHornCycle = -1;
        private double previousSeconds;
        private bool hasPrevious, paused;
        private long lastManualBatch = -1;
        private int lastManualUnit = -1;
        public AudioSource EngineSource => loops[0];
        public AudioSource FirstCraneSource => loops[1];
        public AudioSource TrolleySource => loops[2];
        public AudioSource RefrigerationSource => loops[3];
        public AudioSource ContactSource => contact;
        public AudioSource HornSource => horn;
        public int ContactsPlayed { get; private set; }
        public int HornsPlayed { get; private set; }
        public bool IsInitialized { get; private set; }
        public bool IsPaused => paused;

        public static CityPortSound Build(Transform parent, CityPortController controller, int seed)
        {
            CityPortSound result = null;
            RuntimeComposition.RunSynchronously(BuildSteps(parent, controller, seed, value => result = value).GetEnumerator());
            return result;
        }

        internal static IEnumerable<CompositionStep> BuildSteps(Transform parent, CityPortController controller,
            int seed, Action<CityPortSound> completed = null)
        {
            if (controller == null) throw new ArgumentNullException(nameof(controller));
            var host = new GameObject("Port Mechanical Sounds");
            host.transform.SetParent(parent, false);
            var sound = host.AddComponent<CityPortSound>();
            sound.port = controller;
            sound.engineAnchor = CityPortAssetProvider.FindPart(controller.Vessel.gameObject, "ANCHOR_Engine");
            sound.hornAnchor = CityPortAssetProvider.FindPart(controller.Vessel.gameObject, "ANCHOR_Horn");
            sound.refrigerationAnchor = CityPortAssetProvider.FindPart(controller.Dock.gameObject,
                "ANCHOR_WarehouseRefrigeration");
            sound.driveAnchor = CityPortAssetProvider.FindPart(controller.CraneBases[0].gameObject, "ANCHOR_HoistFeed");
            sound.clips[0] = CityOffshoreBoatSynthesis.CreateEngineClip(seed ^ 0x504F5254, 0);
            yield return new CompositionStep("seacoast_port_clip", .65f);
            sound.clips[1] = CitySourceSoundSynthesis.CreateRuntimeClip(CitySourceSoundId.IndustrialWeighbridgeMechanismLoop, 0);
            yield return new CompositionStep("seacoast_port_clip", .65f);
            sound.clips[2] = CitySourceSoundSynthesis.CreateRuntimeClip(CitySourceSoundId.IndustrialWeighbridgeMechanismLoop, 2);
            yield return new CompositionStep("seacoast_port_clip", .65f);
            float[] landing = RecordedFoley.Read("Cargo") ??
                CitySourceSoundSynthesis.GenerateSamples(CitySourceSoundId.DryingYardCarpetStrike, 1);
            sound.clips[3] = AudioClip.Create("Cargo landing", landing.Length, 1, CitySourceSoundSynthesis.SampleRate, false);
            sound.clips[3].SetData(landing, 0);
            yield return new CompositionStep("seacoast_port_clip", .65f);
            float[] fanSamples = RecordedFoley.Ventilation();
            sound.clips[4] = AudioClip.Create("Port cold-store ventilation", fanSamples.Length, 1,
                StairwellSoundscapeSynthesis.SampleRate, false);
            sound.clips[4].SetData(fanSamples, 0);
            yield return new CompositionStep("seacoast_port_clip", .65f);
            string[] names = { "Trawler Diesel", "Crane Drive", "Cargo Trolley Wheels",
                "Warehouse refrigeration fan" };
            for (int i = 0; i < sound.loops.Length; i++)
            {
                sound.loops[i] = sound.CreateVoice(names[i], true,
                    i == 3 ? 1700f : i == 0 ? 4000f : i == 2 ? 4200f : 6500f,
                    out sound.loopPaths[i],
                    i == 3, i == 3 ? 14f : i == 0 ? 48f : 32f);
                int clipIndex = i == 3 ? 4 : i;
                sound.loops[i].clip = sound.clips[clipIndex];
                sound.loops[i].pitch = i == 2 ? .62f : 1f;
            }
            sound.contact = sound.CreateVoice("Cargo Landing", false, 6500f, out sound.contactPath);
            sound.contact.clip = sound.clips[3];
            sound.contact.pitch = .72f;
            sound.contact.volume = .36f;
            sound.horn = sound.CreateVoice("Trawler Arrival and Departure Horn", false, 1250f, out sound.hornPath, radius: 64f);
            float[] dryHorn = CityOffshoreBoatSynthesis.GenerateHornSamples(seed ^ 0x504F5254, 0);
            sound.hornClip = CreateHornClip("Trawler departure horn", dryHorn, HornTailSeconds);
            sound.arrivalHornClip = CreateHornClip("Trawler arrival horn", dryHorn, ArrivalHornTailSeconds);
            sound.horn.minDistance = 6f;
            // The roof horn alone has long harbour reflections. The appended
            // zero-input region lets the real DSP ring out on this same local
            // voice, under its distance, pause and lifetime owner.
            sound.hornEcho = sound.horn.gameObject.AddComponent<AudioEchoFilter>();
            sound.hornReverb = sound.horn.GetComponent<AudioReverbFilter>();
            sound.ConfigureHorn(false);
            sound.RememberHornWindows(controller.ElapsedSeconds);
            sound.previousSeconds = controller.ElapsedSeconds;
            sound.hasPrevious = true;
            sound.IsInitialized = true;
            controller.CraneWork.LandedOnTrolley += sound.OnManualLanding;
            sound.SyncAnchors();
            completed?.Invoke(sound);
        }

        private static AudioClip CreateHornClip(string name, float[] dryHorn, float tailSeconds)
        {
            var samples = new float[dryHorn.Length + Mathf.RoundToInt(CityOffshoreBoatSynthesis.SampleRate * tailSeconds)];
            Array.Copy(dryHorn, samples, dryHorn.Length);
            var clip = AudioClip.Create(name, samples.Length, 1, CityOffshoreBoatSynthesis.SampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        private void ConfigureHorn(bool arrival)
        {
            // The approaching ship gets twice the direct gain and a broader,
            // darker harbour response. Its own silence padding keeps the tail
            // on the same physical source through pause/distance/cleanup.
            horn.clip = arrival ? arrivalHornClip : hornClip;
            hornPath.ApplyContact(arrival ? .64f : .32f, port.Vessel);
            hornEcho.delay = arrival ? 780f : 620f;
            hornEcho.decayRatio = arrival ? .58f : .42f;
            hornEcho.wetMix = arrival ? .45f : .30f;
            hornEcho.dryMix = 1f;
            hornReverb.room = arrival ? -1000f : -1400f;
            hornReverb.roomHF = arrival ? -2600f : -2800f;
            hornReverb.decayTime = arrival ? 6.2f : 3.8f;
            hornReverb.decayHFRatio = .42f;
            hornReverb.reflectionsLevel = arrival ? -750f : -1200f;
            hornReverb.reflectionsDelay = arrival ? .18f : .12f;
            hornReverb.reverbLevel = arrival ? -650f : -1200f;
            hornReverb.reverbDelay = arrival ? .10f : .08f;
            hornReverb.diffusion = arrival ? 88f : 82f;
            hornReverb.density = arrival ? 72f : 65f;
        }

        private void LateUpdate()
        {
            if (port == null) { OnDisable(); return; }
            Advance(port.ElapsedSeconds, Time.deltaTime, (port.AutoAdvance || port.IsSupplyDriven) &&
                port.isActiveAndEnabled && GameSessionState.IsGameTimeRunning && !GameTimeScaleRuntime.IsPaused);
        }

        public void Advance(double seconds, float deltaTime, bool timeRunning)
        {
            if (!IsInitialized || port == null) return;
            if (!port.ShorePresentationActive && !port.VesselPresentationActive)
            { OnDisable(); return; }
            timeRunning &= port.isActiveAndEnabled;
            CityPortCycleSnapshot now = CityPortCycle.Sample(seconds);
            SyncAnchors();
            SetPaused(!timeRunning);
            float delta = float.IsNaN(deltaTime) || float.IsInfinity(deltaTime) ? 0f : Mathf.Clamp(deltaTime, 0f, .5f);
            double elapsed = hasPrevious ? seconds - previousSeconds : 0d;
            // Day changes, captures, reloads and clock seeks never catch up
            // impacts; only a nearby forward crossing in ordinary playback does.
            bool continuous = hasPrevious && elapsed > 0d && elapsed <= .35d &&
                elapsed <= Math.Max(.08d, delta * 2.5d + .02d);
            if (elapsed < 0d || elapsed > .35d) contact.Stop();
            AdvanceHorn(seconds, now, timeRunning, continuous, elapsed);
            if (timeRunning && continuous && port.ShorePresentationActive && Audible(contact, port.Trolley.position))
            {
                CityPortCycleSnapshot before = CityPortCycle.Sample(previousSeconds);
                if (before.CycleIndex == now.CycleIndex && before.CargoIndex == now.CargoIndex &&
                    before.Stage == CityPortCycleStage.Unload && now.Stage == CityPortCycleStage.Unload &&
                    before.SecondsInCargo < CityPortCycle.LandedAtSeconds &&
                    now.SecondsInCargo >= CityPortCycle.LandedAtSeconds &&
                    (now.CycleIndex != lastManualBatch || now.CargoIndex != lastManualUnit))
                    PlayLanding(port.Cargo[now.CargoIndex]);
            }
            previousSeconds = seconds;
            hasPrevious = true;
            if (!timeRunning) return;

            float engine = now.VesselPresent ?
                now.Stage == CityPortCycleStage.Approach || now.Stage == CityPortCycleStage.Depart ? .60f : .24f : 0f;
            // The engine eases off into the berth and builds revs after casting off.
            loops[0].pitch = .90f + .15f * Mathf.SmoothStep(0f, 1f, now.EngineLoad);
            SetLoop(0, engine, delta);
            bool craneMoves = now.CargoStage == CityPortCargoStage.LowerHook ||
                now.CargoStage == CityPortCargoStage.Hoist || now.CargoStage == CityPortCargoStage.Slew ||
                now.CargoStage == CityPortCargoStage.LowerLoad || now.CargoStage == CityPortCargoStage.Return ||
                (now.CargoStage == CityPortCargoStage.Unhook && now.SecondsInCargo >= 26d);
            float movement = Mathf.Sin(Mathf.Clamp01(now.CargoStageProgress) * Mathf.PI);
            float drive = port.CraneWork.DrivesHook ? port.CraneWork.DriveGain : craneMoves ? movement : 0f;
            loops[1].pitch = .84f + drive * .19f;
            SetLoop(1, drive * .24f, delta);
            bool cartMoves = now.CargoStage == CityPortCargoStage.Trolley || now.CargoStage == CityPortCargoStage.Return;
            SetLoop(2, cartMoves ? .16f * movement : 0f, delta);
            // Cold storage remains working between deliveries. Its quiet fan
            // belongs to the ceiling unit, with the same pause/distance owner.
            SetLoop(3, .12f, delta);
        }

        private void OnManualLanding(long batch, int unit)
        {
            lastManualBatch = batch;
            lastManualUnit = unit;
            if (isActiveAndEnabled && port.ShorePresentationActive && !GameTimeScaleRuntime.IsPaused &&
                Audible(contact, port.Trolley.position)) PlayLanding(port.Trolley);
        }

        private void PlayLanding(Transform source)
        {
            contact.transform.position = source.position;
            contactPath.ApplyContact(.36f, source);
            contact.Play();
            ContactsPlayed++;
        }

        private void SyncAnchors()
        {
            loops[0].transform.position = engineAnchor.position;
            horn.transform.position = hornAnchor.position;
            loops[1].transform.position = driveAnchor.position;
            loops[2].transform.position = port.Trolley.position + Vector3.up * .2f;
            loops[3].transform.position = refrigerationAnchor.position;
        }

        private void AdvanceHorn(double seconds, CityPortCycleSnapshot now, bool running, bool continuous, double elapsed)
        {
            bool audible = port.VesselPresentationActive && now.VesselPresent && Audible(horn, hornAnchor.position);
            if (!audible || elapsed < 0d || elapsed > .35d || elapsed > 0d && hornSignalActive && !paused && !horn.isPlaying) StopHorn();
            if (running && continuous && audible)
            {
                double start = now.CycleIndex * CityPortCycle.CycleDurationSeconds;
                bool arrival = now.CycleIndex > lastArrivalHornCycle &&
                    previousSeconds < start + ArrivalHornAtSeconds && seconds >= start + ArrivalHornAtSeconds;
                bool departure = now.CycleIndex > lastDepartureHornCycle &&
                    previousSeconds < start + DepartureHornAtSeconds && seconds >= start + DepartureHornAtSeconds;
                if (arrival || departure)
                {
                    // One low ship blast at each manoeuvre, from the actual
                    // roof horn; never an ambient repeating alarm.
                    ConfigureHorn(arrival);
                    hornEcho.enabled = hornReverb.enabled = true;
                    horn.Play();
                    hornSignalActive = true;
                    HornsPlayed++;
                }
            }
            RememberHornWindows(seconds);
        }

        private void StopHorn()
        {
            if (horn != null) horn.Stop();
            if (hornEcho != null) hornEcho.enabled = false;
            if (hornReverb != null) hornReverb.enabled = false;
            hornSignalActive = false;
        }

        private void RememberHornWindows(double seconds)
        {
            CityPortCycleSnapshot sample = CityPortCycle.Sample(seconds);
            double local = seconds - sample.CycleIndex * CityPortCycle.CycleDurationSeconds;
            // Crossed windows are consumed even while inaudible or seeking.
            // Rewinding, returning to the port or rebuilding cannot replay one.
            lastArrivalHornCycle = Math.Max(lastArrivalHornCycle,
                sample.CycleIndex - (local >= ArrivalHornAtSeconds ? 0 : 1));
            lastDepartureHornCycle = Math.Max(lastDepartureHornCycle,
                sample.CycleIndex - (local >= DepartureHornAtSeconds ? 0 : 1));
        }

        private void SetLoop(int index, float target, float delta)
        {
            bool visible = index == 0 ? port.VesselPresentationActive : port.ShorePresentationActive;
            if (index != 0) target *= CityPowerGrid.At(loops[index].transform.position);
            if (!visible || !Audible(loops[index], loops[index].transform.position))
            {
                loops[index].Stop(); loops[index].volume = 0f;
                gain[index] = 0f; started[index] = false;
                return;
            }
            gain[index] = Mathf.MoveTowards(gain[index], target, delta * .6f);
            if (gain[index] > .0001f)
                loopPaths[index].Apply(gain[index], index == 0 ? port.Vessel : null);
            else loops[index].volume = 0f;
            if (gain[index] > .0001f && !started[index])
            {
                loops[index].Play();
                started[index] = true;
            }
            else if (gain[index] <= .0001f && started[index])
            {
                loops[index].Stop();
                started[index] = false;
            }
        }

        private bool Audible(AudioSource source, Vector3 position)
        {
            if (port.ForcePresentation || port.PresentationObserver == null) return true;
            float radius = source.maxDistance + (source.isPlaying ? 8f : 4f);
            return (port.PresentationObserver.position - position).sqrMagnitude < radius * radius;
        }

        private void SetPaused(bool value)
        {
            if (paused == value) return;
            paused = value;
            for (int i = 0; i < loops.Length; i++)
            {
                if (!started[i]) continue;
                if (value) loops[i].Pause(); else loops[i].UnPause();
            }
            if (value) contact.Pause(); else contact.UnPause();
            if (value)
            {
                horn.Pause();
                hornEcho.enabled = hornReverb.enabled = false;
            }
            else if (hornSignalActive)
            {
                hornEcho.enabled = hornReverb.enabled = true;
                horn.UnPause();
            }
        }

        private AudioSource CreateVoice(string name, bool loop, float cutoff, out CityWorkSoundPath path,
            bool interior = false, float radius = 32f)
        {
            var host = new GameObject(name);
            host.transform.SetParent(transform, false);
            var source = host.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = loop;
            source.volume = 0f;
            path = new CityWorkSoundPath(source, CityWorkAudio.Configure(source, interior, cutoff, radius));
            return source;
        }

        private void OnDisable()
        {
            for (int i = 0; i < loops.Length; i++)
            {
                if (loops[i] != null) { loops[i].Stop(); loops[i].volume = 0f; }
                started[i] = false;
                gain[i] = 0f;
            }
            if (contact != null) contact.Stop();
            StopHorn();
            hasPrevious = false;
            paused = false;
        }

        private void OnDestroy()
        {
            if (port && port.CraneWork) port.CraneWork.LandedOnTrolley -= OnManualLanding;
            OnDisable();
            foreach (AudioSource source in loops) if (source != null) DestroyOwned(source.gameObject);
            if (contact != null) DestroyOwned(contact.gameObject);
            if (horn != null) DestroyOwned(horn.gameObject);
            DestroyOwned(hornClip);
            DestroyOwned(arrivalHornClip);
            foreach (AudioClip clip in clips) DestroyOwned(clip);
            IsInitialized = false;
        }

        private static void DestroyOwned(UnityEngine.Object value)
        {
            if (value == null) return;
            if (Application.isPlaying) Destroy(value); else DestroyImmediate(value);
        }
    }
}
