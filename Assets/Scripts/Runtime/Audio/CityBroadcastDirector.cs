using System;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using Arrival = BarPromenade.CityBroadcastAudio.Arrival;
using Path = BarPromenade.CityBroadcastAcoustics.Path;

namespace BarPromenade
{
    // Environmental PA, not an NPC. An interior hears one leak through its real exterior opening.
    [DisallowMultipleComponent]
    internal sealed class CityBroadcastDirector : MonoBehaviour
    {
        private CityGameRoot city;
        private HomeInteriorRoot home;
        private Vector3 opening;
        private Arrival[] voices;
        private float[] contact, air;
        private int current = -1, day;
        private double previous;
        private float clock, refresh, duck = 1, enclosure;
        private Task<float[]> pending;
        private CancellationTokenSource cancellation;
        internal CityBroadcastAcoustics Field { get; private set; }
        internal AudioClip Transmission { get; private set; }

        private static CityBroadcastDirector Create(Transform parent)
        {
            var host = new GameObject("Municipal radio");
            host.transform.SetParent(parent, false);
            return host.AddComponent<CityBroadcastDirector>();
        }

        internal static void Street(CityGameRoot root, CityBroadcastAcoustics field)
        {
            var owner = Create(root.transform);
            owner.city = root;
            owner.Field = field;
            owner.Allocate(6);
        }

        internal static void Interior(Transform parent, Vector3 window, HomeInteriorRoot flat = null)
        {
            if (GameSessionState.CitySeed != GameSessionState.DefaultCitySeed ||
                GameSessionState.CityBlueprintId != GameSessionState.DefaultCityBlueprintId) return;
            var owner = Create(parent);
            owner.home = flat;
            owner.opening = window;
            owner.Allocate(2);
        }

        private void Allocate(int count)
        {
            voices = new Arrival[count];
            for (int i = 0; i < count; i++) voices[i] = new Arrival(transform, i == count - 1);
            contact = RecordedFoley.Read("JukeboxSwitch", count: 2);
            air = RecordedFoley.Read("Fan");
            _ = QwenSpeechBank.Current;
        }

        private void LateUpdate()
        {
            if (voices == null || city && (!city.IsInitialized || city.IsDormant)) return;
            if (GameSessionState.GameTimeOfDayMinutes < 420)
            {
                if (current >= 0) { StopTransmission(); current = -1; }
                return;
            }
            bool paused = GameTimeScaleRuntime.IsPaused || AudioListener.pause ||
                !GameSessionState.IsGameTimeRunning || TheaterEnding.Active;
            if (paused)
            {
                if (Transmission) foreach (var voice in voices) voice.Pause(true);
                return;
            }
            Tick(GameSessionState.GameDayIndex, GameSessionState.GameTimeOfDayMinutes, Time.unscaledDeltaTime);
        }

        private void Tick(int today, double minute, float dt)
        {
            int id = CityBroadcastPlan.At(today, minute, out double elapsed);
            if (id < 0 && current < 0) return;
            if (id != current || today != day || elapsed < previous || elapsed - previous > Math.Max(1, dt * 2))
            {
                StopTransmission();
                day = today;
                current = id;
                clock = (float)elapsed;
                if (id >= 0)
                {
                    var take = CityBroadcastPlan.Recording(id);
                    if (clock < CityBroadcastAudio.Lead + (float)take.Samples / CityBroadcastAudio.Rate + .4f)
                    {
                        cancellation = new CancellationTokenSource();
                        var token = cancellation.Token;
                        var click = contact;
                        var hiss = air;
                        pending = Task.Run(() => CityBroadcastAudio.Prepare(take, click, hiss, token), token);
                    }
                }
            }
            else if (id >= 0)
            {
                float delta = (float)(elapsed - Math.Max(previous, 0));
                clock = elapsed < 0 ? (float)elapsed :
                    Mathf.Max(clock, 0) + delta * GameTimeScaleRuntime.PerceptionPlaybackRate;
            }
            previous = elapsed;
            if (id < 0) return;
            if (pending != null && pending.IsCompleted)
            {
                var job = pending;
                pending = null;
                if (job.IsFaulted) { Debug.LogException(job.Exception); return; }
                if (job.IsCanceled) return;
                var data = job.Result;
                Transmission = AudioClip.Create("Municipal radio", data.Length, 1, CityBroadcastAudio.Rate, false);
                Transmission.SetData(data, 0);
            }
            if (!Transmission || clock < 0) return;
            if (clock >= Transmission.length) { StopTransmission(); return; }
            refresh -= dt;
            if (refresh <= 0)
            {
                Probe();
                refresh = .1f;
            }
            bool foreground = NpcSpeechVoice.Instance && NpcSpeechVoice.Instance.HasForegroundSpeech;
            duck = Mathf.MoveTowards(duck, foreground ? .21f : 1f, dt * (foreground ? 6 : 1.5f));
            var perception = GameTimeScaleRuntime.AudioPerception;
            float gain = perception.SpeechGain * duck * Mathf.Lerp(1, .23f, enclosure);
            float cutoff = Mathf.Min(perception.SpeechLowPassFrequencyHz, Mathf.Lerp(5000, 940, enclosure));
            foreach (var voice in voices)
            {
                voice.Pause(false);
                voice.Mix(Transmission, clock, gain, cutoff, dt);
            }
        }

        private void Probe()
        {
            var listener = WorldSoundListener.Active;
            var ear = listener ? listener.Ear : city ? city.Camera.transform.position : opening;
            foreach (var voice in voices) voice.Claimed = false;
            enclosure = 0;
            if (!city)
            {
                float d = Vector3.Distance(ear, opening);
                Vector3 local = transform.InverseTransformPoint(ear);
                bool outside = home && home.BalconyLayout.BalconyBounds.Contains(new Vector2(local.x, local.z));
                enclosure = outside ? 0 : home && home.BalconyDoor ? 1 - .66f * home.BalconyDoor.OpenFraction : 1;
                float level = (home ? .22f : .17f) / (1 + d * .19f);
                voices[0].Set(new Path(0, opening, 42 + d, level, 2500), 0);
                voices[1].Set(new Path(-1, opening, 42 + d, level * .65f, 1700), home ? 4.5f : 2.75f);
                return;
            }
            if (city.BusRides != null)
                for (int i = 0; i < city.BusRides.Count; i++)
                {
                    var ride = city.BusRides[i];
                    if (!ride || ride.State == CityBusRideState.Outside) continue;
                    var bus = city.BusVehicles[i].Actor;
                    enclosure = bus && bus.Presentation ? .91f - .67f * bus.Presentation.DoorOpenness : .91f;
                    break;
                }
            Field.Sample(ear);
            // Retain leases when two loudspeakers exchange rank. Fade discarded rays before reuse.
            for (int i = 0; i < Field.Paths.Length; i++)
            {
                var path = Field.Paths[i];
                if (path.Gain <= 0) continue;
                // The footprint plan handles distant streets. Local decks, tunnels and
                // retaining walls can screen the strongest direct arrivals on the slope.
                if (i < 3 && enclosure == 0 && path.Distance < 48 && path.Cutoff > 2200)
                {
                    var cover = WorldSoundListener.Sample(path.Point, 48);
                    if (cover.IsOccluded)
                        path = new Path(path.Id, path.Point, path.Distance,
                            path.Gain * cover.VolumeMultiplier, cover.MaximumCutoffFrequency);
                }
                int first = i < 3 ? 0 : i < 5 ? 3 : 5;
                int end = i < 3 ? 3 : i < 5 ? 5 : 6;
                Arrival slot = null;
                for (int j = first; j < end; j++)
                {
                    if (voices[j].Id == path.Id) { slot = voices[j]; break; }
                    if (voices[j].Id == int.MinValue) slot = voices[j];
                }
                slot?.Set(path, Field.Decay);
            }
        }

        private void StopTransmission()
        {
            cancellation?.Cancel();
            cancellation?.Dispose();
            cancellation = null;
            pending = null;
            if (voices != null) foreach (var voice in voices) voice.Clear();
            if (Transmission) Destroy(Transmission);
            Transmission = null;
            refresh = 0;
            duck = 1;
        }

        private void OnDisable()
        {
            StopTransmission();
            current = -1;
        }
    }
}
