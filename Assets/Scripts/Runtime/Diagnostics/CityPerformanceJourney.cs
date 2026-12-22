#if BP_GRAPHICS_BENCH && !UNITY_EDITOR
using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Linq;
using Unity.Profiling;
using UnityEngine;
using StateCollection = UnityEngine.Rendering.GraphicsStateCollection;
using UnityEngine.Rendering.Universal;
using Profiler = UnityEngine.Profiling.Profiler;
using ProfilerArea = UnityEngine.Profiling.ProfilerArea;

namespace BarPromenade
{
    // Only armed in the dedicated performance Player. Keep every interval,
    // including the long frames where a bank is built, published or released.
    [DefaultExecutionOrder(32000)]
    internal sealed class CityPerformanceJourney : MonoBehaviour
    {
        private const string Flag = "-bp-city-journey";
        private const int MaxFrames = 48000;
        private const float RideSeconds = 90f;
        private struct Sample
        {
            internal string Phase, Stage;
            internal double Interval, Build;
            internal int Frame, Active, Ambient, Flags, Width, Height, Lights;
            internal float Speed, Distance, Scale, Rain;
            internal long Draws, Triangles, Casters, Allocated, Resident, Physics;
            internal long Passing, Spawn, Forecast, Traffic, Contacts;
            internal long Models, Shadows, Effects, RainCpu, Pedestrians, Cannery, Streaming;
            internal long GpuProgram, Pipeline;
            internal int Collections;
            internal uint Uploads;
            internal int Fixed, Shown, Blocked, ConeMisses, Mobile, MaskedOutside;
            internal int Actors, Groups, Instances, Single, Hits, Writes, Shared, GaitHits, GaitMisses;
            internal int LodActors, VerticesSaved, BonesSaved, ShadowHits, ShadowBuilds;
        }

        private static CityPerformanceJourney current;
        private readonly Sample[] samples = new Sample[MaxFrames];
        private CityGameRoot city;
        private CityDistrictStreamingPlan districts;
        private CityBusDirector bus;
        private Camera view;
        private Vector3 eye;
        private Quaternion aim;
        private bool frozen, completed;
        private float lens;
        private string scenario, stage;
        private int count, width, height, lights, gaitHits, gaitMisses;
        private double deadline, intervalStart, build, longest;
        private ProfilerRecorder draws, triangles, casters, allocated, residents, physics;
        private ProfilerRecorder passing, spawn, forecast, traffic, contacts;
        private ProfilerRecorder gpuProgram, pipeline;
        private CityShadowBudget budget;
        private string tracePath;
        private int traceStart = -1;
        private bool boardingTrace, tracing, previousStacks, previousGpu;
        private string previousLog;
        private StateCollection recording;
        private bool recordLens;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Mute()
        {
            if (!Environment.GetCommandLineArgs().Contains(Flag)) return;
            AudioListener.volume = 0f;
            Application.runInBackground = true;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Arm()
        {
            string[] args = Environment.GetCommandLineArgs();
            int at = Array.IndexOf(args, Flag);
            if (at < 0 || current) return;
            if (at + 1 >= args.Length || args[at + 1] is not ("street" or "crowd" or "ride" or "survey") ||
                args.Contains("-bp-graphics-route") || RuntimePerformanceCapture.IsRunning)
            {
                Debug.LogError("Select a City journey (street, crowd, ride or survey) without another capture.");
                Application.Quit(2);
                return;
            }
            bool trace = args.Contains("-bp-city-trace");
            bool boarding = args.Contains("-bp-city-boarding-trace");
            bool captureStates = args.Contains("-bp-city-pso-record");
            if ((boarding && (trace || args[at + 1] != "ride")) || (trace && args[at + 1] == "survey") ||
                (captureStates && (trace || boarding)) ||
                ((trace || boarding || captureStates) && (!Debug.isDebugBuild || Profiler.enabled || Profiler.enableBinaryLog)))
            {
                Debug.LogError("Use one trace with an idle Development Player. Boarding requires ride. Survey supports PSO recording.");
                Application.Quit(2);
                return;
            }
            var host = new GameObject("City performance journey");
            DontDestroyOnLoad(host);
            current = host.AddComponent<CityPerformanceJourney>();
            current.scenario = args[at + 1];
            current.boardingTrace = boarding;
            if (captureStates)
            {
                current.recording = new StateCollection();
                if (!current.recording.BeginTrace())
                {
                    current.Abort("graphics state tracing unavailable");
                    return;
                }
            }
            if (trace || boarding)
                current.tracePath = Path.Combine(Application.temporaryCachePath, "CityJourney",
                    current.scenario + "-trace-" + DateTime.UtcNow.Ticks + ".raw");
            current.deadline = Time.realtimeSinceStartupAsDouble + 300;
        }

        // The capture is independent of the editor connection. Use the actual
        // crossing rather than a timer: the bus can spend time in traffic.
        private void StartTrace()
        {
            if (tracePath == null || traceStart >= 0) return;
            Directory.CreateDirectory(Path.GetDirectoryName(tracePath));
            previousStacks = Profiler.enableAllocationCallstacks;
            previousGpu = Profiler.GetAreaEnabled(ProfilerArea.GPU);
            previousLog = Profiler.logFile;
            tracing = true;
            traceStart = Time.frameCount;
            Profiler.logFile = tracePath;
            Profiler.enableBinaryLog = true;
            Profiler.enableAllocationCallstacks = scenario == "ride" && !boardingTrace;
            Profiler.enabled = true;
            if (scenario == "street") Profiler.SetAreaEnabled(ProfilerArea.GPU, true);
        }

        private void EndTrace()
        {
            if (!tracing) return;
            tracing = false;
            Profiler.enabled = false;
            Profiler.enableBinaryLog = false;
            Profiler.enableAllocationCallstacks = previousStacks;
            if (scenario == "street") Profiler.SetAreaEnabled(ProfilerArea.GPU, previousGpu);
            Profiler.logFile = previousLog;
            Debug.Log($"JOURNEY trace frames={traceStart}..{Time.frameCount} path={tracePath}");
        }

        internal static void Observe(in CameraData data, int visibleLights)
        {
            if (!current || data.camera != current.view || data.renderType != CameraRenderType.Base) return;
            current.width = data.cameraTargetDescriptor.width;
            current.height = data.cameraTargetDescriptor.height;
            current.lights = visibleLights;
            // The pedestrian director evaluates poses in LateUpdate, after
            // the coroutine resumes. Latch its counters at camera submission.
            current.gaitHits = CityNpcCrowd.GaitHits;
            current.gaitMisses = CityNpcCrowd.GaitMisses;
        }

        private void LateUpdate()
        {
            if (recordLens)
                Rendering.IntoxicationRenderState.Set(IntoxicationStageRules.Evaluate(100), 1.25f,
                    .35f, Vector2.one * 12f, view.transform.position + view.transform.forward * 2f);
            if (!completed && Time.realtimeSinceStartupAsDouble > deadline)
            {
                Abort("journey timeout");
                return;
            }
            if (frozen && view)
            {
                view.transform.SetPositionAndRotation(eye, aim);
                view.fieldOfView = lens;
            }
        }

        private IEnumerator Start()
        {
            yield return null;
            if (AudioListener.volume != 0f || !NewGameStartService.TryStart(
                scenario == "ride" ? NewGameLocation.Ridge : NewGameLocation.City, 12 * 60))
            {
                Abort("silent city startup failed");
                yield break;
            }
            GameSessionState.TrySetDebugWeather(WeatherKind.Clear);
            while (!(city = FindAnyObjectByType<CityGameRoot>()) || !city.IsInitialized ||
                SceneTransitionService.IsTransitioning) yield return null;
            view = city.Camera;
            city.Player.Motor.SetInputEnabled(false);
            city.Player.Interactor.SetInputEnabled(false);
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            city.DistrictFrameMeasured += DistrictFrame;
            draws = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count");
            triangles = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
            casters = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Shadow Casters Count");
            allocated = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");
            residents = ProfilerRecorder.StartNew(ProfilerCategory.Scripts, "City.ResidentLife");
            physics = ProfilerRecorder.StartNew(ProfilerCategory.Physics, "Physics.Simulate");
            passing = ProfilerRecorder.StartNew(ProfilerCategory.Scripts, "City.ResidentPassing");
            spawn = ProfilerRecorder.StartNew(ProfilerCategory.Scripts, "City.ResidentSpawn");
            forecast = ProfilerRecorder.StartNew(ProfilerCategory.Scripts, "City.VehicleForecast");
            traffic = ProfilerRecorder.StartNew(ProfilerCategory.Scripts, "City.TrafficDecisions");
            contacts = ProfilerRecorder.StartNew(ProfilerCategory.Scripts, "City.RainContactQueries");
            gpuProgram = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Shader.CreateGPUProgram");
            pipeline = ProfilerRecorder.StartNew(ProfilerCategory.Render, "CreateGraphicsGraphicsPipelineImpl");
            budget = view.GetComponent<CityShadowBudget>();
            Debug.Log($"JOURNEY {scenario} seed={GameSessionState.CitySeed} display={Screen.width}x{Screen.height} " +
                $"device={SystemInfo.graphicsDeviceName} api={SystemInfo.graphicsDeviceType}");
            IEnumerator exercise = scenario switch { "ride" => Ride(), "survey" => Survey(), _ => Street() };
            while (!completed)
            {
                bool pending;
                try { pending = exercise.MoveNext(); }
                catch (Exception exception)
                {
                    Abort(exception.ToString());
                    break;
                }
                if (!pending) break;
                yield return exercise.Current;
            }
            GraphicCosts.Stop();
            EndTrace();
            if (completed) yield break;
            if (recording && scenario == "survey")
            {
                // Exercise the shared close-up, resolve and intoxication passes
                // independently of any vehicle, after the timed world samples.
                bool closeUp = Rendering.CinematicDepthOfField.TryBeginOwned(this, 1.4f, 8f, 50f);
                try
                {
                    for (int i = 0; i < 36; i++)
                    {
                        recordLens = i >= 24;
                        yield return null;
                    }
                }
                finally
                {
                    recordLens = false;
                    Rendering.IntoxicationRenderState.Clear();
                    if (closeUp) Rendering.CinematicDepthOfField.EndOwned(this, true);
                }
            }
            if (tracePath != null && (traceStart < 0 || !File.Exists(tracePath) || new FileInfo(tracePath).Length == 0))
            {
                Abort("empty profiler capture");
                yield break;
            }
            if (count == 0 || width == 0 || height == 0)
            {
                Abort("missing camera samples");
                yield break;
            }
            string directory = Path.Combine(Application.temporaryCachePath, "CityJourney");
            Directory.CreateDirectory(directory);
            string path = tracePath != null ? Path.ChangeExtension(tracePath, ".csv") :
                Path.Combine(directory, scenario + "-" + DateTime.UtcNow.Ticks + ".csv");
            Save(path);
            // Unity-owned Shader objects only. Driver allocations aren't exposed by this API.
            long shaderBytes = 0;
            var shaders = Resources.FindObjectsOfTypeAll<Shader>();
            foreach (Shader shader in shaders) shaderBytes += Profiler.GetRuntimeMemorySizeLong(shader);
            Debug.Log($"JOURNEY shaders={shaders.Length} shaderObjectBytes={(shaderBytes > 0 ? shaderBytes : -1)}");
            if (recording)
            {
                recording.EndTrace();
                string states = Path.ChangeExtension(path, ".graphicsstate");
                if (recording.totalGraphicsStateCount == 0 || !recording.SaveToFile(states))
                {
                    Abort("graphics state capture failed");
                    yield break;
                }
                Debug.Log($"JOURNEY PSO variants={recording.variantCount} states={recording.totalGraphicsStateCount} path={states}");
                // Compare complete render states, not just shader names. Append to the
                // disposable recording only, after its original contents have been saved.
                var published = Resources.Load<StateCollection>(PlayerShaderWarmup.ResourcePath(
                    recording.runtimePlatform, recording.graphicsDeviceType, recording.qualityLevelName));
                if (published && recording.Append(published))
                    Debug.Log($"JOURNEY PSO missing={recording.totalGraphicsStateCount - published.totalGraphicsStateCount}");
                else Debug.Log("JOURNEY PSO missing=unavailable");
            }
            completed = true;
            Debug.Log($"JOURNEY DONE frames={count} csv={path}");
            Application.Quit(0);
        }

        private void Save(string path)
        {
            // Serialization and its allocations stay outside the measurement.
            using (var writer = new StreamWriter(path))
            {
                writer.WriteLine("phase,frame,ms,npc,width,height,visibleLights,draws,triangles,casters,gcBytes," +
                    "residentNs,physicsNs,timeScale,rain,flags,speed,loopMetres,buildMs,stage," +
                    "fixed,shown,blocked,coneMisses,mobile,actors,groups,instances,single,hits,writes,shared," +
                    "passingNs,spawnNs,forecastNs,trafficNs,contactNs,gaitHits,gaitMisses," +
                    "ambient,modelNs,shadowNs,lightNs,rainNs,pedestrianNs,canneryNs,streamingNs,collections," +
                    "lodActors,verticesSaved,bonesSaved,shadowHitsTotal,shadowBuildsTotal,shaderUploads,maskedOutside," +
                    "gpuProgramNs,pipelineNs");
                for (int i = 0; i < count; i++)
                {
                    ref readonly Sample row = ref samples[i];
                    writer.Write(string.Format(CultureInfo.InvariantCulture,
                        "{0},{1},{2:F5},{3},{4},{5},{6},{7},{8},{9},{10},{11},{12},{13},{14},{15},{16:F3},{17:F3},{18:F4},{19}",
                        row.Phase, row.Frame, row.Interval, row.Active, row.Width, row.Height, row.Lights,
                        row.Draws, row.Triangles, row.Casters, row.Allocated, row.Resident, row.Physics, row.Scale,
                        row.Rain, row.Flags, row.Speed, row.Distance, row.Build, row.Stage));
                    writer.WriteLine(string.Format(CultureInfo.InvariantCulture,
                        ",{0},{1},{2},{3},{4},{5},{6},{7},{8},{9},{10},{11},{12},{13},{14},{15},{16},{17},{18}," +
                        "{19},{20},{21},{22},{23},{24},{25},{26},{27},{28},{29},{30},{31},{32},{33},{34},{35},{36}",
                        row.Fixed, row.Shown, row.Blocked, row.ConeMisses, row.Mobile,
                        row.Actors, row.Groups, row.Instances, row.Single, row.Hits, row.Writes, row.Shared,
                        row.Passing, row.Spawn, row.Forecast, row.Traffic, row.Contacts,
                        row.GaitHits, row.GaitMisses, row.Ambient, row.Models, row.Shadows, row.Effects,
                        row.RainCpu, row.Pedestrians, row.Cannery, row.Streaming, row.Collections,
                        row.LodActors, row.VerticesSaved, row.BonesSaved, row.ShadowHits, row.ShadowBuilds, row.Uploads,
                        row.MaskedOutside, row.GpuProgram, row.Pipeline));
                }
            }
        }

        private void DistrictFrame(string label, double milliseconds)
        {
            if (milliseconds > longest)
            {
                longest = milliseconds;
                stage = label;
            }
            build += milliseconds;
        }

        private void Begin(string phase)
        {
            if (AudioListener.volume != 0f) throw new InvalidOperationException("Journey audio was unmuted.");
            Debug.Log($"JOURNEY phase={phase} frame={Time.frameCount} active={city.Pedestrians.ActiveCount} " +
                $"ambient={city.Pedestrians.AmbientStreet?.ActiveCount ?? 0} scene={width}x{height} lights={lights}");
            build = longest = 0;
            stage = null;
            GraphicCosts.Begin();
            intervalStart = Time.realtimeSinceStartupAsDouble;
        }

        private void Record(string phase)
        {
            double now = Time.realtimeSinceStartupAsDouble;
            if (count >= samples.Length) throw new InvalidOperationException("Journey exceeded its sample bound.");
            ref Sample row = ref samples[count++];
            row.Phase = phase;
            row.Frame = Time.frameCount;
            row.Uploads = UnityEngine.Shaders.VariantsUploadedToGpuLastFrame.count;
            row.GpuProgram = Read(gpuProgram);
            row.Pipeline = Read(pipeline);
            row.Interval = (now - intervalStart) * 1000d;
            intervalStart = now;
            row.Active = city.Pedestrians.ActiveCount;
            row.Ambient = city.Pedestrians.AmbientStreet?.ActiveCount ?? 0;
            row.Models = GraphicCosts.TakeNanoseconds(GraphicCosts.Work.StreetModels);
            row.Shadows = GraphicCosts.TakeNanoseconds(GraphicCosts.Work.ShadowSelection);
            row.Effects = GraphicCosts.TakeNanoseconds(GraphicCosts.Work.Light);
            row.RainCpu = GraphicCosts.TakeNanoseconds(GraphicCosts.Work.Rain);
            row.Pedestrians = GraphicCosts.TakeNanoseconds(GraphicCosts.Work.Pedestrians);
            row.Cannery = GraphicCosts.TakeNanoseconds(GraphicCosts.Work.Cannery);
            row.Streaming = GraphicCosts.TakeNanoseconds(GraphicCosts.Work.DistrictStreaming);
            row.Collections = GC.CollectionCount(0);
            row.Width = width;
            row.Height = height;
            row.Lights = lights;
            row.Flags = (Application.isFocused ? 1 : 0) | (city.LowerDistrictReady ? 2 : 0) |
                (city.RidgeDistrictReady ? 4 : 0) | (bus && districts.IsRidge(bus.Actor.Position) ? 8 : 0);
            row.Scale = Time.timeScale;
            row.Rain = city.Weather.CurrentSample.RainIntensity;
            row.Speed = bus ? bus.Actor.Speed : 0;
            row.Distance = bus ? bus.DistanceAlongLoop : 0;
            row.Draws = Read(draws);
            row.Triangles = Read(triangles);
            row.Casters = Read(casters);
            row.Allocated = Read(allocated);
            row.Resident = Read(residents);
            row.Physics = Read(physics);
            row.Passing = Read(passing);
            row.Spawn = Read(spawn);
            row.Forecast = Read(forecast);
            row.Traffic = Read(traffic);
            row.Contacts = Read(contacts);
            if (budget)
            {
                row.Fixed = budget.FixedCount;
                row.Shown = budget.FixedInView;
                row.Blocked = budget.FixedOccluded;
                row.ConeMisses = budget.FixedConeMisses;
                row.Mobile = budget.LiveCount;
                row.MaskedOutside = budget.CookieCulled;
            }
            row.Actors = CityNpcCrowd.Actors;
            row.LodActors = CityNpcDetail.LodActors;
            row.VerticesSaved = CityNpcDetail.LodVerticesSaved;
            row.BonesSaved = CityNpcDetail.LodBonesSaved;
            var cache = city.Lighting?.WindowLights?.ShadowCache;
            row.ShadowHits = cache?.Hits ?? -1;
            row.ShadowBuilds = cache?.Builds ?? -1;
            row.Groups = CityNpcCrowd.Groups;
            row.Instances = CityNpcCrowd.Instances;
            row.Single = CityNpcCrowd.SingleDraws;
            row.Hits = CityNpcCrowd.PoseHits;
            row.Writes = CityNpcCrowd.PoseWrites;
            row.Shared = CityNpcCrowd.SharedPoseHits;
            row.GaitHits = gaitHits;
            row.GaitMisses = gaitMisses;
            row.Build = build;
            row.Stage = stage;
            build = longest = 0;
            stage = null;
        }

        private static long Read(ProfilerRecorder recorder) => recorder.Valid ? recorder.LastValue : -1;

        private IEnumerator Survey()
        {
            // Keep cuts separate. Fixed angular steps prevent a stalled
            // frame from skipping directions on the first pass.
            var sites = new (string Name, Vector3 Position, int Hour, WeatherKind Weather, float Fov)[]
            {
                ("arrival", city.Player.GameObject.transform.position, 12, WeatherKind.Clear, 60),
                ("park", city.Layout.Park.Regions[0].Center + Vector3.back * 4f, 12, WeatherKind.Clear, 60),
                ("market", city.World.Supermarket.ReturnPosition, 18, WeatherKind.Clear, 60),
                ("church", city.World.ChurchPlan.ReturnPosition, 18, WeatherKind.HeavyRain, 32),
                ("port", city.World.PortPlan.World(new Vector3(12f, CityPortPlan.DeckHeight, -5f)), 22, WeatherKind.HeavyRain, 60)
            };
            view.GetComponent<PlayerCameraFollow>().enabled = false;
            frozen = true;
            foreach (var site in sites)
            {
                string cut = site.Name + "-cut";
                Begin(cut);
                double minutes = site.Hour * 60 - GameSessionState.GameTimeOfDayMinutes;
                if (minutes > 0) GameSessionState.AdvanceGameTime((float)(minutes / GameTimeState.GameMinutesPerRealSecond));
                GameSessionState.TrySetDebugWeather(site.Weather);
                city.DayNight.ApplyCurrentTime(true);
                city.Weather.ApplyCurrentWeather(true);
                CityWetSurfaceRegistry.SetImmediate(city.Weather.CurrentSample.RainIntensity);
                city.Player.Motor.Teleport(site.Position);
                eye = site.Position + Vector3.up * 2.1f;
                lens = site.Fov;
                aim = Quaternion.Euler(6f, 0f, 0f);
                LateUpdate();
                Physics.SyncTransforms();
                city.Night.Atmosphere.RefreshImmediate();
                city.Visibility.Refresh(true);
                for (int i = 0; i < 10; i++)
                {
                    yield return null;
                    Record(cut);
                }
                for (int turn = 0; turn < 2; turn++)
                {
                    string phase = site.Name + (turn == 0 ? "-first" : "-repeat");
                    Begin(phase);
                    for (int i = 1; i <= 180; i++)
                    {
                        aim = Quaternion.Euler(6f, i * 2f, 0f);
                        yield return null;
                        Record(phase);
                    }
                }
            }
        }

        private IEnumerator Street()
        {
            int hour = scenario == "crowd" ? 18 : 22;
            GameSessionState.AdvanceGameTime((float)((hour * 60 - GameSessionState.GameTimeOfDayMinutes) /
                GameTimeState.GameMinutesPerRealSecond));
            if (scenario == "street") GameSessionState.TrySetDebugWeather(WeatherKind.HeavyRain);
            city.DayNight.ApplyCurrentTime(true);
            city.Weather.ApplyCurrentWeather(true);
            CityWetSurfaceRegistry.SetImmediate(city.Weather.CurrentSample.RainIntensity);
            var bar = city.Layout.BuildingLots.First(lot => lot.IsBar);
            Vector3 n = new Vector3(bar.FrontageDirection.x, 0, bar.FrontageDirection.y).normalized;
            Vector3 along = Vector3.Cross(Vector3.up, n);
            Vector3 point = bar.DoorPosition + n * 6f + along * 2f;
            city.Player.Motor.Teleport(point);
            view.GetComponent<PlayerCameraFollow>().enabled = false;
            eye = point + Vector3.up * 2.1f + n * 2.5f;
            var main = Quaternion.LookRotation(bar.DoorPosition + Vector3.up * 1.4f - eye);
            var street = Quaternion.LookRotation(along - Vector3.up * .035f);
            aim = scenario == "crowd" ? street : main;
            frozen = true;
            lens = 60f;
            LateUpdate();
            Physics.SyncTransforms();
            city.Night.Atmosphere.RefreshImmediate();
            city.Visibility.Refresh(true);
            if (scenario == "crowd")
            {
                yield return new WaitForSecondsRealtime(30);
                if (tracePath != null)
                {
                    StartTrace();
                    // Keep the profiler startup out of the first turn.
                    for (int i = 0; i < 10; i++) yield return null;
                }
                Begin("crowd");
                double start = intervalStart;
                int peak = 0;
                while (intervalStart - start < 36)
                {
                    aim = Quaternion.AngleAxis(65f * Mathf.Sin((float)(intervalStart - start) * (Mathf.PI / 6f)),
                        Vector3.up) * street;
                    yield return null;
                    Record("crowd");
                    peak = Math.Max(peak, samples[count - 1].Active + samples[count - 1].Ambient);
                    if (tracing && intervalStart - start >= 3) break;
                }
                if (peak < 12) throw new InvalidOperationException("Insufficient street population.");
                yield break;
            }
            for (int i = 0; i < 125; i++) yield return null;
            foreach (string phase in new[] { "cap", "live", "live", "control", "live", "live",
                "stop", "stop", "bar", "street", "zoom", "live" })
            {
                aim = phase == "stop" ? Quaternion.LookRotation(n - Vector3.up * .08f) :
                    phase is "street" or "zoom" ? street : main;
                lens = phase == "zoom" ? 28f : 60f;
                Time.timeScale = phase == "control" ? 0f : 1f;
                Application.targetFrameRate = phase == "cap" ? 60 : -1;
                int warm = phase == "control" ? 50 : 65;
                for (int i = 0; i < warm; i++) yield return null;
                if (phase == "street") StartTrace();
                Begin(phase);
                int length = phase == "zoom" ? 50 : 100;
                for (int i = 0; i < length; i++)
                {
                    yield return null;
                    Record(phase);
                }
                if (phase == "street") EndTrace();
            }
        }

        private IEnumerator Ride()
        {
            districts = new CityDistrictStreamingPlan(city.Layout);
            var line = city.BusVehicles.First(vehicle => vehicle.LineIndex == 2);
            var stop = line.Plan.Stops.Last();
            var player = city.Player;
            var pavement = CityBusStopWaitPlanner.StandingPosition(line.Plan, stop, city.Layout);
            if (!districts.IsRidge(pavement) || !city.RidgeDistrictReady)
                throw new InvalidOperationException("Line 03 must start on the Ridge.");
            for (int i = 0; i < 125; i++) yield return null;
            Begin("approach");
            player.Motor.Teleport(pavement + Vector3.up * PlayerFactory.GroundedRootOffset);
            Physics.SyncTransforms();
            view.GetComponent<PlayerCameraFollow>().Snap();
            double arrival = intervalStart;
            do
            {
                yield return null;
                Record("approach");
            } while (!city.LowerDistrictReady || intervalStart - arrival < 5);

            // Stage just the departing bus eight metres before its real stop.
            // The normal fleet, passengers, traffic and time run during the trip.
            int index = city.BusVehicles.ToList().IndexOf(line);
            var passenger = city.BusRides[index];
            var actor = line.Actor;
            line.enabled = false;
            actor.ReleasePresentation(line.transform);
            float along = Mathf.Max(0, stop.DistanceAlongLink - 8f);
            CityBusActor.EvaluateLink(line.Plan.Links[stop.LinkIndex], along, out var spawn, out var heading);
            actor.PrepareSpawn(line.Plan, new CityBusSpawnAnchor("journey", stop.LinkIndex, along, spawn,
                heading, stop.RoadEdge), 7u);
            line.enabled = true;
            bus = line;
            Begin("platform");
            while (actor.CurrentStop != stop || !actor.DoorsFullyOpen)
            {
                if (boardingTrace && actor.CurrentStop == stop) StartTrace();
                yield return null;
                Record("platform");
            }
            if (boardingTrace) StartTrace();
            var capsule = player.GameObject.GetComponent<CharacterController>();
            var rig = (Player3DCharacterPresentation)player.Visual;
            Vector3 pelvis = player.GameObject.transform.InverseTransformPoint(rig.Registry.Anchors.Pelvis.position);
            if (!CityBusRidePlan.TryCreate(actor, city.World.WalkableArea, pelvis, capsule.radius,
                CityBusPassengerDoor.Front, CityStreetSurfacePlanner.Create(city.Layout), out var dock))
                throw new InvalidOperationException("Missing passenger boarding plan.");
            player.Motor.Teleport(dock.EntryPose.RootPosition);
            player.GameObject.transform.rotation = dock.EntryPose.RootRotation;
            Physics.SyncTransforms();
            if (!passenger.BeginBoarding()) throw new InvalidOperationException("Boarding failed.");
            Begin("boarding");
            while (passenger.State != CityBusRideState.Riding)
            {
                yield return null;
                Record("boarding");
            }
            if (boardingTrace) yield break;
            Transform seat = passenger.ActivePlan.SeatAnchor;
            Begin("ride");
            double start = intervalStart;
            bool crossed = false;
            while (intervalStart - start < RideSeconds || !crossed && intervalStart - start < 175)
            {
                yield return null;
                Record("ride");
                if (!passenger.IsPassengerAboard || passenger.ActivePlan?.SeatAnchor != seat || !actor.IsSpawned)
                    throw new InvalidOperationException("Lost passenger or vehicle during the trip.");
                crossed |= districts.IsLower(actor.Position);
                if (tracePath != null)
                {
                    float distance = districts.SignedDistance(actor.Position);
                    if (distance >= -5f) StartTrace();
                    if (tracing && (distance > 5f || Time.frameCount - traceStart >= 270))
                    {
                        EndTrace();
                        if (!crossed) Abort("capture ended before crossing");
                        yield break;
                    }
                }
            }
            if (!crossed) Abort("line 03 did not reach the lower city");
        }

        private void Abort(string reason)
        {
            EndTrace();
            completed = true;
            Debug.LogError("JOURNEY FAILED " + reason);
            Application.Quit(3);
        }

        private void OnDestroy()
        {
            if (recording)
            {
                if (recording.isTracing) recording.EndTrace();
                Destroy(recording);
            }
            EndTrace();
            if (city) city.DistrictFrameMeasured -= DistrictFrame;
            draws.Dispose();
            triangles.Dispose();
            casters.Dispose();
            allocated.Dispose();
            residents.Dispose();
            physics.Dispose();
            passing.Dispose();
            spawn.Dispose();
            forecast.Dispose();
            traffic.Dispose();
            contacts.Dispose();
            gpuProgram.Dispose();
            pipeline.Dispose();
            if (current == this) current = null;
        }
    }
}
#endif
