#if BP_GRAPHICS_BENCH && !UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace BarPromenade
{
    // Main-thread, inclusive scopes. They compile out of all ordinary players.
    // No clock, recorder, allocation or timer strings in normal gameplay.
    internal static class GraphicCosts
    {
        internal enum Work
        {
            Light, Volume, Rain, RainSurfaces, Leaves, Pedestrians, WetRegistration, WetLookup,
            WetRemove, ShadowSelection, StreetModels, Cannery, DistrictStreaming,
            Reservation, Sensor, Schedule, Port, Truck, TruckView, Garland, Snow, Posture, HouseReflection, Count
        }
        private static readonly long[] Ticks = new long[(int)Work.Count];
        private static readonly long[] Bytes = new long[(int)Work.Count];
        private static readonly long[] Longest = new long[(int)Work.Count];
        private static int collections;
        private static long beginning, allocated;
        private static bool recording;

        internal readonly struct Scope : IDisposable
        {
            private readonly int slot;
            private readonly long ticks, bytes;

            internal Scope(Work work)
            {
                slot = (int)work;
                bytes = recording ? GC.GetAllocatedBytesForCurrentThread() : 0;
                ticks = recording ? Stopwatch.GetTimestamp() : 0;
            }

            public void Dispose()
            {
                if (ticks == 0) return;
                long duration = Stopwatch.GetTimestamp() - ticks;
                Ticks[slot] += duration;
                Longest[slot] = Math.Max(Longest[slot], duration);
                Bytes[slot] += GC.GetAllocatedBytesForCurrentThread() - bytes;
            }
        }

        internal static void Begin()
        {
            Array.Clear(Ticks, 0, Ticks.Length);
            Array.Clear(Bytes, 0, Bytes.Length);
            Array.Clear(Longest, 0, Longest.Length);
            collections = GC.CollectionCount(0);
            beginning = Stopwatch.GetTimestamp();
            allocated = GC.GetAllocatedBytesForCurrentThread();
            recording = true;
        }

        internal static long TakeNanoseconds(Work work)
        {
            long ticks = Ticks[(int)work];
            Ticks[(int)work] = 0;
            return (long)(ticks * (1e9 / Stopwatch.Frequency));
        }

        internal static void Stop() => recording = false;

        internal static void Report(string label)
        {
            if (!recording) return;
            recording = false;
            long elapsed = Stopwatch.GetTimestamp() - beginning;
            long bytes = GC.GetAllocatedBytesForCurrentThread() - allocated;
            double ms = 1000d / Stopwatch.Frequency;
            // Some non-development Mono players return zero throughout the
            // route, including the scene load. Do not report that as zero GC.
            Debug.Log(FormattableString.Invariant($"Route cost {label} Wall ms={elapsed * ms:F3} collections={GC.CollectionCount(0) - collections} bytes={(bytes > 0 ? bytes : -1)}"));
            for (int i = 0; i < Ticks.Length; ++i)
                if (Ticks[i] != 0)
                    Debug.Log(FormattableString.Invariant($"Route cost {label} {(Work)i} ms={Ticks[i] * ms:F3} maxMs={Longest[i] * ms:F3} bytes={(bytes > 0 ? Bytes[i] : -1)}"));
        }
    }

    // Explicit standalone run only. Drive the real camera, screen and game
    // clock. Never force quality, hide the actor or render extra frames.
    internal sealed class GraphicsPerformanceRoute : MonoBehaviour
    {
        private const string Flag = "-bp-graphics-route";
        private string directory;
        private bool frames;
        private bool failed;
        private double deadline;
        private PlayerCameraFollow cameraRig;
        private Vector3 eye;
        private Quaternion aim;
        private float fieldOfView;
        private double turnStarted;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Arm()
        {
            string[] args = Environment.GetCommandLineArgs();
            if (Array.IndexOf(args, Flag) < 0 || RuntimePerformanceCapture.IsRunning) return;
            var host = new GameObject("Standalone graphics route");
            DontDestroyOnLoad(host);
            var route = host.AddComponent<GraphicsPerformanceRoute>();
            route.frames = Array.IndexOf(args, "-bp-route-frames") >= 0;
            route.directory = Path.Combine(Application.temporaryCachePath, "GraphicsRoute");
            route.deadline = Time.realtimeSinceStartupAsDouble + PerformanceCaptureOptions.MaximumWaitSeconds;
        }

        private void Update()
        {
            if (failed) return;
            if (Time.realtimeSinceStartupAsDouble > deadline)
            {
                Abort("Timed out in " + SceneManager.GetActiveScene().name);
                return;
            }
            if (!cameraRig) return;
            float t = (float)(Time.realtimeSinceStartupAsDouble - turnStarted);
            float pan = 23f * Mathf.Sin(t * (Mathf.PI / 3f));
            cameraRig.SetFixedPose(eye, Quaternion.AngleAxis(pan, Vector3.up) * aim, fieldOfView);
        }

        private IEnumerator Start()
        {
            yield return null;
            Directory.CreateDirectory(directory);
            const string id = "graphics-route";
            GameSessionState.BeginNewGame(id);
            GameSessionState.TryStartGameTimeAt(7 * 60);
            GameSessionState.PrepareHomeArrival(HomeArrivalKind.Normal);
            GameSessionState.EnterHome();
            yield return SceneManager.LoadSceneAsync(SceneIds.HomeInterior);
            while (FindAnyObjectByType<HomeInteriorRoot>()?.IsInitialized != true) yield return null;
            yield return Measure("home");
            if (failed) yield break;

            GameSessionState.BeginNewGame(id);
            GameSessionState.TryStartGameTimeAt(12 * 60);
            GameSessionState.TrySetDebugWeather(WeatherKind.Clear);
            GraphicCosts.Begin();
            yield return SceneManager.LoadSceneAsync(SceneIds.City);
            CityGameRoot city;
            while (!(city = FindAnyObjectByType<CityGameRoot>()) || !city.IsInitialized) yield return null;
            GraphicCosts.Report("load-city");
            var bar = city.Layout.BuildingLots.First(lot => lot.IsBar);
            var crossing = CityStreetSurfacePlanner.Create(city.Layout).Crosswalks
                .OrderBy(c => (c.Center - bar.DoorPosition).sqrMagnitude).First();
            var point = crossing.Center + crossing.AcrossDirection * 3.9f + crossing.AlongDirection * 2f;
            Place(city, point, crossing.Center);
            yield return Measure("crossing");
            if (failed) yield break;

            GameSessionState.AdvanceGameTime((float)((22 * 60 - GameSessionState.GameTimeOfDayMinutes) /
                GameTimeState.GameMinutesPerRealSecond));
            GameSessionState.TrySetDebugWeather(WeatherKind.HeavyRain);
            city.DayNight.ApplyCurrentTime(true);
            city.Weather.ApplyCurrentWeather(true);
            CityWetSurfaceRegistry.SetImmediate(city.Weather.CurrentSample.RainIntensity);
            Vector3 normal = new Vector3(bar.FrontageDirection.x, 0, bar.FrontageDirection.y).normalized;
            Place(city, bar.DoorPosition + normal * 6f + Vector3.Cross(Vector3.up, normal) * 2f,
                bar.DoorPosition);
            yield return Measure("downpour");
            if (failed) yield break;

            cameraRig = null;
            GameSessionState.EnterBar(id);
            yield return SceneManager.LoadSceneAsync(SceneIds.BarInterior);
            BarInteriorRoot room;
            while (!(room = FindAnyObjectByType<BarInteriorRoot>()) || !room.IsInitialized) yield return null;
            room.ArrivalPresentation?.Skip();
            yield return Measure("bar");
            if (failed) yield break;
            Debug.Log("Graphics route complete");
            Application.Quit(0);
        }

        private void Place(CityGameRoot city, Vector3 point, Vector3 target)
        {
            city.Player.Motor.Teleport(point);
            city.Night.Atmosphere.RefreshImmediate();
            Physics.SyncTransforms();
            city.Visibility.Refresh(true);
            cameraRig = city.Camera.GetComponent<PlayerCameraFollow>();
            Vector3 direction = Vector3.ProjectOnPlane(target - point, Vector3.up).normalized;
            eye = point + Vector3.up * 2.1f - direction * 2.5f;
            aim = Quaternion.LookRotation(target + Vector3.up * 1.4f - eye);
            fieldOfView = 66f;
            turnStarted = Time.realtimeSinceStartupAsDouble;
        }

        private IEnumerator Measure(string label)
        {
            string scene = SceneManager.GetActiveScene().name;
            // Warm the full arc once and time two more sweeps. Each frame
            // interval still comes from the normal platform presentation.
            var options = new PerformanceCaptureOptions(scene, label, 6, 12);
            if (!RuntimePerformanceCapture.StartCapture(options, directory))
            {
                Abort("Capture already active");
                yield break;
            }
            Debug.Log("Graphics route warmup " + label);
            while (RuntimePerformanceCapture.IsRunning) yield return null;
            string path = RuntimePerformanceCapture.LastReportPath;
            if (string.IsNullOrEmpty(path) || JsonUtility.FromJson<PerformanceCaptureReport>(
                File.ReadAllText(path)).reason != "completed")
            {
                Abort("Incomplete capture " + label);
                yield break;
            }
            if (!frames) yield break;
            if (cameraRig) turnStarted = Time.realtimeSinceStartupAsDouble;
            yield return null;
            ScreenCapture.CaptureScreenshot(Path.Combine(directory, label + ".png"));
            yield return new WaitForSecondsRealtime(.5f);
        }

        private void Abort(string reason)
        {
            failed = true;
            Debug.LogError("Graphics route failed. " + reason);
            RuntimePerformanceCapture.StopCapture();
            Application.Quit(2);
        }
    }
}
#endif
