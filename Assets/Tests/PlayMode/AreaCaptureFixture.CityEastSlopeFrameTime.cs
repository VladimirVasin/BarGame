#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditorInternal;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace BarPromenade.Tests.PlayMode
{
    public sealed partial class AreaCaptureFixture
    {
        private const string EastSlopeCapture = "CityEastSlopeFrameTime";

        [UnityTest]
        [Timeout(240000)]
        [Explicit("Rendered 02-01 after district streaming: compare frame time, reflection faces and platform shadow fade.")]
        public IEnumerator CityEastSlopeFrameTime()
        {
            Assert.That(SystemInfo.graphicsDeviceType, Is.Not.EqualTo(GraphicsDeviceType.Null));
            Assert.That(GraphicsEffectsSettings.CleanReflectionsEnabled, Is.True);
            bool wasRunningInBackground = Application.runInBackground;
            Application.runInBackground = true;
            try
            {
                yield return SceneManager.LoadSceneAsync(SceneIds.MainMenu, LoadSceneMode.Single);
                var blueprint = CityBlueprintCatalog.Resolve(GameSessionState.DefaultCityBlueprintId);
                var settings = CityGenerationSettings.Default;
                int seed = GameSessionState.DefaultCitySeed;
                CityLayoutCache.PrimeHomePlans(blueprint, settings, seed, EastSlopeCapture);
                var preparation = CityLayoutCache.WaitForPrimedPlans(blueprint, settings, seed);
                while (preparation != null && !preparation.IsCompleted) yield return null;
                var layout = CityLayoutCache.GetOrGenerate(blueprint, settings, seed);
                _ = layout.BuildingMasses;

                if (!Application.isFocused && !Application.isBatchMode) yield return FocusEastSlopeView();
                double entryStarted = Time.realtimeSinceStartupAsDouble;
                Assert.That(NewGameStartService.TryStart(NewGameLocation.Ridge, 6 * 60), Is.True);
                GameSessionState.TrySetDebugWeather(WeatherKind.LightRain);
                CityGameRoot city;
                do
                {
                    yield return null;
                    city = Object.FindAnyObjectByType<CityGameRoot>();
                } while (city == null || !city.IsInitialized || SceneTransitionService.IsTransitioning);

                double entrySeconds = Time.realtimeSinceStartupAsDouble - entryStarted;
                Assert.That(AreaAssetWarmup.CleanupPending, Is.False,
                    "Do not defer the menu eviction sweep into streamed City gameplay.");
                bool compareViews = Environment.GetCommandLineArgs().Contains("-bp-district-views");
                var observer = city.Camera.GetComponent<PlayerCameraFollow>();
                var east = CityHillsideAccessPlan.ForLayout(layout).Transfers.OrderByDescending(
                    stair => stair.RouteWorld[0].x).First();
                Vector3 high = east.RouteWorld.Last() + Vector3.up * EyeHeight;
                var outlook = Shot.At("ridge", high, east.RouteWorld[0] + new Vector3(-35f, 0f, 95f), 66f);
                void CaptureOutlook(string stage)
                {
                    var skyline = city.transform.Find("Distant City/Shared routes and skyline/Distant building masses");
                    Assert.That(skyline, Is.Not.Null);
                    Assert.That(skyline.gameObject.activeInHierarchy, Is.EqualTo(!city.LowerDistrictReady));
                    Assert.That(skyline.GetComponent<MeshFilter>().sharedMesh.vertexCount, Is.Positive);
                    Assert.That(skyline.GetComponent<Collider>(), Is.Null);
                    var viewCamera = city.Camera;
                    Vector3 savedEye = viewCamera.transform.position;
                    Quaternion savedRotation = viewCamera.transform.rotation;
                    float savedLens = viewCamera.fieldOfView;
                    try
                    {
                        ApplyCityLightingPose(viewCamera, outlook);
                        CaptureCurrentCamera(viewCamera, EastSlopeCapture, stage);
                    }
                    finally
                    {
                        viewCamera.transform.SetPositionAndRotation(savedEye, savedRotation);
                        viewCamera.fieldOfView = savedLens;
                    }
                }
                if (compareViews)
                {
                    Assert.That(city.LowerDistrictReady, Is.False);
                    CaptureOutlook("ridge-before");
                }
                // Start recording before teleport. The first editor profiler
                // transition is otherwise folded into the first approach interval.
                bool traceLoading = Environment.GetCommandLineArgs().Contains("-bp-district-cpu");
                using var loadingTrace = traceLoading ? new EastSlopeCpuTrace() : null;
                var approach = city.BusPlans.Single(line => line.Number == 3);
                var hero = city.Player;
                if (loadingTrace != null)
                {
                    double armed = Time.realtimeSinceStartupAsDouble;
                    // Include the first whole Timeline frame in setup. The editor
                    // registers its recording overhead one tick after enabling CPU.
                    for (int i = 0; i < 2; i++)
                    {
                        loadingTrace.MarkTick(Time.frameCount);
                        yield return null;
                    }
                    Debug.Log($"{EastSlopeCapture} profiler startup interval {(Time.realtimeSinceStartupAsDouble - armed) * 1000:F2} ms.");
                }
                hero.Motor.SetInputEnabled(false);
                hero.Interactor.SetInputEnabled(false);
                hero.Motor.Teleport(CityBusStopWaitPlanner.StandingPosition(approach, approach.Stops.Last(), city.Layout) +
                    Vector3.up * PlayerFactory.GroundedRootOffset);
                Physics.SyncTransforms();
                Debug.Log(EastSlopeCapture + " waiting for the lower district.");
                double approachStarted = Time.realtimeSinceStartupAsDouble, lastFrame = approachStarted, peakFrame = 0;
                var roadTimes = new Dictionary<string, double>();
                var terrainTimes = new Dictionary<string, double>();
                var ridgeWorld = city.World;
                var ridgeSeats = city.BenchSits;
                var frameCosts = new Dictionary<string, double>();
                var reached = new HashSet<string>();
                void RecordStep(string phase) => reached.Add(phase);
                string peakPhase = null, lastPhase = null;
                double peakWork = 0, frameWork = 0;
                int lastTick = Time.frameCount, peakStart = lastTick, peakEnd = lastTick;
                int turnStart = -1;
                loadingTrace?.MarkTick(lastTick);
                void RecordFrame(string phase, double milliseconds)
                {
                    loadingTrace?.Mark(phase, milliseconds);
                    frameCosts.TryGetValue(phase, out double previous);
                    frameCosts[phase] = Math.Max(previous, milliseconds);
                    lastPhase = phase;
                    frameWork += milliseconds;
                }
                void RecordWorldBlock(string block, double milliseconds)
                {
                    if (block.StartsWith("roads_and_river/", StringComparison.Ordinal))
                        roadTimes.Add(block, milliseconds);
                    else if (block.StartsWith("seacoast/", StringComparison.Ordinal) ||
                        block.StartsWith("fringe_ground/", StringComparison.Ordinal))
                        terrainTimes.Add(block, milliseconds);
                }
                CityWorldBuilder.BuildBlockMeasured += RecordWorldBlock;
                city.DistrictFrameMeasured += RecordFrame;
                city.DistrictStepReached += RecordStep;
                try
                {
                    while (!city.LowerDistrictReady)
                    {
                        yield return null;
                        double now = Time.realtimeSinceStartupAsDouble;
                        if (!city.LowerDistrictReady && lastPhase != null &&
                            lastPhase.StartsWith("district_", StringComparison.Ordinal))
                        {
                            Assert.That(city.World, Is.SameAs(ridgeWorld));
                            Assert.That(city.BenchSits, Is.SameAs(ridgeSeats));
                        }
                        if (lastPhase == "district_population_audio" || lastPhase == "district_population_worker")
                        {
                            Assert.That(city.Cannery, Is.Null, "Do not publish the crew during audio preparation.");
                        }
                        int tick = Time.frameCount;
                        if (compareViews && turnStart == -1 && reached.Contains("district_population_worker"))
                        {
                            observer.RotateYaw(180f);
                            observer.Snap();
                            turnStart = tick;
                        }
                        else if (turnStart > 0 && tick >= turnStart + 5)
                        {
                            observer.RotateYaw(-180f);
                            observer.Snap();
                            turnStart = -2;
                        }
                        loadingTrace?.MarkTick(tick);
                        if (now - lastFrame > peakFrame)
                        {
                            peakFrame = now - lastFrame;
                            peakStart = lastTick;
                            peakEnd = tick;
                            peakPhase = lastPhase ?? "no district callback";
                            peakWork = frameWork;
                        }
                        lastFrame = now;
                        lastTick = tick;
                        lastPhase = null;
                        frameWork = 0d;
                    }
                    // Keep the same post-publication observation window even
                    // though the wet street no longer starts a water camera.
                    var mirror = city.GetComponentsInChildren<CityFountainReflectionController>(true).Single();
                    Assert.That(mirror.TargetMaterial, Is.SameAs(CityFountainWaterResources.BasinMaterial));
                    var initial = mirror.ReflectionTexture;
                    double previous = lastFrame, mirrorPeak = 0;
                    for (int frame = 0; frame < 16; frame++)
                    {
                        yield return null;
                        double now = Time.realtimeSinceStartupAsDouble;
                        mirrorPeak = Math.Max(mirrorPeak, now - previous);
                        previous = now;
                        Assert.That(mirror.CaptureCount, Is.Zero, "The park is still outside the street draw radius.");
                        Assert.That(mirror.TargetMaterial.GetTexture("_ReflectionCube"), Is.SameAs(initial));
                    }
                    Debug.Log($"{EastSlopeCapture} district observed through {previous - approachStarted:F2} s, " +
                        $"peak interval after publication {mirrorPeak * 1000:F2} ms.");
                    yield return null;
                    yield return null;
                }
                finally
                {
                    CityWorldBuilder.BuildBlockMeasured -= RecordWorldBlock;
                    city.DistrictFrameMeasured -= RecordFrame;
                    city.DistrictStepReached -= RecordStep;
                    loadingTrace?.Dispose();
                }
                loadingTrace?.ReportLoadingFrames(peakStart: peakStart, peakEnd: peakEnd);
                Debug.Log(EastSlopeCapture + " terrain and shore (active ms): " +
                    string.Join(", ", terrainTimes.Select(pair => $"{pair.Key} {pair.Value:F2}")));
                Debug.Log(EastSlopeCapture + " population frame costs (ms): " +
                    string.Join(", ", frameCosts.Where(pair => pair.Key.StartsWith("district_population_", StringComparison.Ordinal))
                        .Select(pair => $"{pair.Key} {pair.Value:F2}")));
                string[] streamingPhases = { "fringe_ground_support", "fringe_ground_paving", "fringe_ground_church",
                    "district_roost_exclusions", "district_roost_river", "district_roost_coast", "district_roost_plazas",
                    "wind_supports", "wind_cloths", "fringe_ground_seam", "fringe_ground_garden",
                    "fringe_ground", "mountain_headland", "terrain_safety", "east_exit_masks", "east_exit_ground", "east_exit_litter_plan", "east_exit_litter",
                    "east_exit_tree_plan", "east_exit_trees", "east_exit_lights", "east_exit_materials", "east_exit",
                    "seacoast_sheets", "seacoast_swash", "seacoast_cove", "seacoast_sea", "seacoast_dressing", "seacoast_shore", "wind_plan", "ground_grass_templates",
                    "ground_paint_styles", "ground_dynamic_coatings", "ground_project_paint", "ground_restore_styles",
                    "ground_grass_index", "ground_grass_styles", "ground_joint_styles", "ground_sand_roots",
                    "river_bed", "river_walls", "river_rails", "river_bridges", "river_landings", "river_lights", "river",
                    "seacoast_port_setup", "seacoast_port_actor", "seacoast_port", "seacoast_port_clip",
                    "street_laundry", "street_court_parking", "street_court_props", "street_court_play", "street_courtyards",
                    "street_arch_shelter", "street_diner_model", "street_diner_cast", "street_diner_and_shelter", "fair_vendors",
                    "fair_visitors", "fair_child_rig", "fair_children", "district_loop_clip", "district_rain_bank", "district_rain_surfaces", "district_rain_tree", "street_venues", "district_street_services",
                    "district_diner_and_guards", "district_grave_work", "district_roost_plan", "district_roosts",
                    "district_board_games", "district_local_services", "mountain_ridges",
                    "mountain_and_fringe", "beach_mesh", "beach_ground", "ground_capture", "district_window_lights",
                    "district_lighting_ready", "district_visible_sector", "district_publish", "fountain_water",
                    "wind_dressing", "ground_publish", "ground_obstacles", "ground_grass_view", "ground_complete",
                    "soil_tree_survey", "soil_tree_placement", "world_complete" };
                Debug.Log(EastSlopeCapture + " streaming peaks (ms): " +
                    string.Join(", ", streamingPhases.Where(frameCosts.ContainsKey)
                        .Select(phase => $"{phase} {frameCosts[phase]:F2}")));
                Debug.Log($"{EastSlopeCapture} peak game interval {peakStart}..{peakEnd} ended at {peakPhase} with {peakWork:F2} ms of district work. " +
                    string.Join(", ", frameCosts.OrderByDescending(pair => pair.Value).Take(12)
                        .Select(pair => $"{pair.Key} {pair.Value:F2}")));
                Assert.That(roadTimes.ContainsKey("roads_and_river/east_distance"), Is.True);
                Debug.Log(EastSlopeCapture + " lower district road operations (active ms): " +
                    string.Join(", ", roadTimes.OrderByDescending(pair => pair.Value)
                        .Select(pair => $"{pair.Key} {pair.Value:F2}")));
                Assert.That(roadTimes["roads_and_river/east_exit/peak_step"],
                    Is.LessThan(roadTimes["roads_and_river/east_exit"]), "The exit must have separate build steps.");
                Debug.Log($"{EastSlopeCapture} staged entry {entrySeconds:F2} s, lower district ready in " +
                    $"{lastFrame - approachStarted:F2} s, peak frame {peakFrame * 1000:F2} ms, " +
                    $"slowest build phase {city.SlowestDistrictBuildPhase} {city.SlowestDistrictBuildMilliseconds:F2} ms.");
                Assert.That(reached, Does.Contain("fringe_ground_church"));
                Assert.That(reached, Does.Contain("seacoast_port_actor"));
                Assert.That(reached, Does.Contain("district_population_worker"));
                Assert.That(reached, Does.Contain("district_population_yards"));
                Assert.That(reached, Does.Contain("district_population_audio"));
                Assert.That(reached, Does.Contain("district_population_cannery"));
                Assert.That(reached, Does.Contain("district_population_equipment"));
                Assert.That(reached, Does.Contain("district_rain_tree"));
                Assert.That(reached, Does.Contain("seacoast_sea"));
                Assert.That(reached, Does.Contain("seacoast_dressing"));
                Assert.That(reached, Does.Contain("seacoast_shore"));
                Assert.That(reached, Does.Contain("seacoast_port"));
                Assert.That(reached, Does.Contain("street_diner_model"));
                Assert.That(reached, Does.Contain("street_diner_cast"));
                Assert.That(reached, Does.Contain("street_diner_and_shelter"));
                Assert.That(reached, Does.Contain("fair_children"));
                Assert.That(city.CityRavenRoosts, Is.Not.Null);
                Assert.That(reached, Does.Contain("mountain_ridges"));
                Assert.That(frameCosts.Keys, Does.Contain("district_publish"));
                Assert.That(city.Cannery.IsInitialized, Is.True);
                Assert.That(city.Cannery.WorkerCount, Is.EqualTo(5));
                Assert.That(city.Cannery.TruckEngineSource.clip, Is.Not.Null);
                Assert.That(city.Cannery.ColdStoreSoundSource.clip, Is.Not.Null);
                Assert.That(city.Cannery.ArrivalHornSource.clip, Is.Not.Null);

                var line02 = city.BusPlans.Single(line => line.Number == 2);
                var stop = line02.Stops.Single(platform => platform.SequenceIndex == 0);
                Assert.That(stop.Id, Does.EndWith("transfer:east-slope"));
                hero.Motor.Teleport(CityBusStopWaitPlanner.StandingPosition(line02, stop, city.Layout, 3f) +
                    Vector3.up * PlayerFactory.GroundedRootOffset);
                Physics.SyncTransforms();
                Camera camera = city.Camera;
                var follow = camera.GetComponent<PlayerCameraFollow>();
                follow.SetOrbitInputEnabled(false);
                Vector3 aim = stop.Position - hero.GameObject.transform.position;
                aim.y = 0f;
                follow.RotateYaw(Vector3.SignedAngle(Vector3.ProjectOnPlane(camera.transform.forward, Vector3.up), aim, Vector3.up));
                follow.Snap();
                yield return new WaitForSecondsRealtime(4f);
                if (!Application.isFocused && !Application.isBatchMode) yield return FocusEastSlopeView();

                Debug.Log($"{EastSlopeCapture} ready at {stop.Id}, hero {hero.GameObject.transform.position:F3}, " +
                    $"{camera.pixelWidth}x{camera.pixelHeight}, {SystemInfo.graphicsDeviceType}/{SystemInfo.renderingThreadingMode}, " +
                    $"focused={Application.isFocused}, both districts={city.LowerDistrictReady && city.RidgeDistrictReady}.");
                Assert.That(city.LowerDistrictReady && city.RidgeDistrictReady, Is.True);
                Assert.That(city.Map.IsOpen, Is.False);
                Assert.That(city.Map.AreaTabsConfigured, Is.True, "The idle warm must finish during the approach.");
                Assert.That(city.Map.MountainRoadOverlay.IsEmpty || city.Map.AlpineVillageOverlay.IsEmpty, Is.False);
                var port = city.Cannery.transform.parent.GetComponentInChildren<CityPortController>(true);
                Assert.That(port, Is.Not.Null);
                Assert.That(port.IsSupplyDriven, Is.True);
                Assert.That(port.GetComponentInChildren<CityPortCrew>(true).WorkerCount, Is.EqualTo(5));
                Assert.That(port.GetComponentInChildren<CityPortSound>(true).IsInitialized, Is.True);
                string directory = Path.Combine(Directory.GetCurrentDirectory(), "Captures", EastSlopeCapture);
                int width = camera.pixelWidth, height = camera.pixelHeight;
                const int requiredWindows = 3;
                int validWindows = 0;
                for (int attempt = 0; attempt < requiredWindows + 2 && validWindows < requiredWindows; attempt++)
                {
                    var options = new PerformanceCaptureOptions(SceneIds.City, EastSlopeCapture, .25, 4,
                        requestedRenderWidth: width, requestedRenderHeight: height);
                    Assert.That(RuntimePerformanceCapture.StartCapture(options, directory, camera), Is.True);
                    try
                    {
                        double deadline = Time.realtimeSinceStartupAsDouble + 12d;
                        while (RuntimePerformanceCapture.IsRunning && Time.realtimeSinceStartupAsDouble < deadline)
                            yield return null;
                        Assert.That(RuntimePerformanceCapture.IsRunning, Is.False);
                        var report = JsonUtility.FromJson<PerformanceCaptureReport>(File.ReadAllText(RuntimePerformanceCapture.LastReportPath));
                        Assert.That(report.reason, Is.EqualTo("completed"));
                        Assert.That(report.frameIntervalMs.sampleCount, Is.Positive);
                        Assert.That(report.pausedFrames, Is.Zero);
                        if (report.unfocusedFrames > 0)
                        {
                            Debug.Log($"{EastSlopeCapture} discarded unfocused capture {attempt + 1}.");
                            if (!Application.isFocused && !Application.isBatchMode) yield return FocusEastSlopeView();
                            continue;
                        }
                        validWindows++;
                        Debug.Log($"{EastSlopeCapture} window {validWindows}, frame median/p95/max " +
                            $"{report.frameIntervalMs.p50:F2}/{report.frameIntervalMs.p95:F2}/{report.frameIntervalMs.maximum:F2} ms.");
                    }
                    finally { RuntimePerformanceCapture.StopCapture(); }
                }

                var reflection = city.Lighting.Reflection;
                reflection.Rearm();
                using (new EastSlopeCpuTrace())
                    yield return new WaitForSecondsRealtime(6f);
                ReportEastSlopeProfilerFrames(camera);

                double captureDeadline = Time.realtimeSinceStartupAsDouble + 10d;
                while (!reflection.AllReady && Time.realtimeSinceStartupAsDouble < captureDeadline)
                    yield return null;
                Assert.That(reflection.AllReady, Is.True);
                foreach (var zone in CityReflectionSlots(city))
                {
                    var probe = zone.GetComponentInChildren<ReflectionProbe>();
                    Assert.That(probe.timeSlicingMode, Is.EqualTo(ReflectionProbeTimeSlicingMode.IndividualFaces));
                }
                CaptureCurrentCamera(camera, EastSlopeCapture, "east-slope-dawn");
                if (compareViews)
                {
                    Assert.That(turnStart, Is.EqualTo(-2), "Turn back before publication.");
                    CaptureOutlook("ridge-after");
                }

                // Imported rain meshes enter the bounded cache across frames.
                // Probe the measured platform while its district is still active.
                var eave = city.BusStops.GetComponentsInChildren<CityRainDripEdge>().Single(edge =>
                    (edge.transform.position - stop.ShelterPosition).sqrMagnitude < .0001f);
                Assert.That(city.Rain.Contacts.DripEdges.Count(edge => edge == eave), Is.EqualTo(1),
                    "The loaded stop must drip from its own canopy exactly once.");
                var sources = city.SoundscapePlan.Sources;
                for (int index = 1; index < sources.Count; index++)
                    Assert.That(string.CompareOrdinal(sources[index - 1].StableId, sources[index].StableId), Is.Negative);
                Vector3 lip = eave.Sample(.5f);
                var canopy = new Ray(lip - .45f * eave.transform.forward + Vector3.up * 6f, Vector3.down);
                yield return WaitFor(() => city.Rain.Contacts.ProbeSurface(canopy, 10f, out var roof) &&
                    Mathf.Abs(roof.Point.y - lip.y - .16f) < .055f, "Rain must hit the east slope canopy.");

                follow.enabled = false;
                var fixture = city.Night.Atmosphere.BusStopFixtures.Single(lamp =>
                    (lamp.transform.position - stop.ShelterPosition).sqrMagnitude < .0001f);
                var lightRanges = fixture.Lights.Select(light => light.range).ToArray();
                var lightPowers = fixture.Lights.Select(light => light.intensity).ToArray();
                var atmosphere = city.Night.Atmosphere;
                city.DayNight.enabled = false;
                Vector3 target = fixture.transform.position;
                Vector3 roadside = stop.RoadsideForward.normalized;
                foreach ((float distance, float strength) in new[] { (9f, 1f), (18f, .5f), (26f, 0f) })
                {
                    camera.transform.SetPositionAndRotation(target + roadside * distance + Vector3.up * 1.6f,
                        Quaternion.LookRotation(-roadside));
                    atmosphere.RefreshStopShadows(camera, 1f, true);
                    Assert.That(fixture.ShadowStrength, Is.EqualTo(strength).Within(.015f));
                    Assert.That(fixture.Lights.Select(light => light.range), Is.EqualTo(lightRanges));
                    Assert.That(fixture.Lights.Select(light => light.intensity), Is.EqualTo(lightPowers));
                    if (strength == 1f)
                        CaptureCurrentCamera(camera, EastSlopeCapture, $"platform-{distance:F0}m");
                }

                // Stand in the gap beside the bench, then move out past the drip lip.
                var rainBed = city.RainSound.GetComponent<CityWeatherSoundscape>();
                var cover = city.Rain.LocalShelters.Single(c => c.transform.parent == eave.transform);
                Assert.That(cover.isTrigger, Is.True);
                Assert.That(cover.GetComponent<CityRainSoundMaterial>().Contact, Is.EqualTo(RetroSfxId.RainOnSheet));
                Vector3 foot = eave.Sample(.87f);
                foot.y = stop.ShelterPosition.y + PlayerFactory.GroundedRootOffset;
                hero.Motor.Teleport(foot - .34f * eave.transform.forward);
                Physics.SyncTransforms();
                yield return WaitFor(() => rainBed.Cover > .95f, "Rain still loud under the canopy.");
                float inside = city.RainSound.Source.volume;
                hero.Motor.Teleport(foot + .75f * eave.transform.forward);
                Physics.SyncTransforms();
                yield return WaitFor(() => rainBed.Cover < .05f, "Rain still muffled on the pavement.");
                Assert.That(city.RainSound.Source.volume, Is.GreaterThan(inside * 2f));
                Debug.Log($"Stop rain volume under canopy {inside:F3}, pavement {city.RainSound.Source.volume:F3}.");

                // Exercise the streamed exit after the stationary measurements.
                Vector3 gate = CityEastExitPlanner.Create(city.Layout).CheckpointPosition;
                var view = Shot.At("streamed-exit", gate + new Vector3(-9.8f, 1.7f, 2.7f),
                    gate + new Vector3(-.6f, 1.25f, -3.6f), 61);
                MoveCityLightingObserver(city, view);
                yield return new WaitForSecondsRealtime(1f);
                Assert.That(city.World.EastExit, Is.Not.Null);
                CityWetSurfaceRegistry.SetImmediate(1f);
                Physics.SyncTransforms();
                CheckCheckpointMaterials(city);
                CheckGardenGrade(city.Layout);
                var atGate = hero.GameObject.GetComponentsInChildren<Renderer>(true)
                    .Where(r => !r.forceRenderingOff).ToArray();
                try
                {
                    foreach (var renderer in atGate) renderer.forceRenderingOff = true;
                    CaptureCurrentCamera(camera, EastSlopeCapture, "streamed-exit");
                }
                finally
                {
                    foreach (var renderer in atGate) if (renderer != null) renderer.forceRenderingOff = false;
                }
                Assert.That(city.World.MountainBoundaryRoot, Is.Not.Null);
                var grass = city.World.Root.GetComponentInChildren<CityGrassField>();
                Assert.That(grass.CachedChunkCount, Is.InRange(1, CityGrassField.MaximumCachedChunks));
                var leaves = city.World.Root.GetComponentInChildren<CityLeafField>();
                var trees = leaves.Sites.Where(s => s.Habitat == CityLeafHabitat.OpenGround).ToArray();
                Assert.That(trees.Length, Is.GreaterThanOrEqualTo(10));
                var arrivals = new CityMapCityTeleportGround(city.Layout);
                foreach (var tree in trees)
                {
                    var point = new Vector2(tree.Position.x, tree.Position.z);
                    Assert.That(CitySoilTrees.BlocksArrival(city.Layout, point, 0f), Is.True);
                    Assert.That(arrivals.TryResolveStandingPosition(point, out _), Is.False);
                }
                Assert.That(city.World.Cafe, Is.Not.Null);
                Assert.That(city.World.Fair.Vendors.ActorCount, Is.Positive);
                Assert.That(city.World.Fair.Adults.ActorCount, Is.Positive);
                Assert.That(city.World.Fair.Children.ActorCount, Is.Positive);
                var fair = city.World.Fair;
                Assert.That(fair.IsOpen || fair.Organ.enabled || fair.Bell.enabled, Is.False);
                Assert.That(fair.Vendors.Actors.All(actor => !actor.gameObject.activeInHierarchy), Is.True);
                Assert.That(fair.Vendors.Actors.Concat(fair.Adults.Actors).All(actor => !actor.IsInitialized),
                    Is.True, "At home the resident rigs should have released their animation graphs.");
                Assert.That(city.CafeMenu, Is.Not.Null);
                Assert.That(city.BoardGames, Is.Not.Null);
                Assert.That(city.BenchSits.Any(seat => seat.Plan.Id == city.World.CafeSite.CounterSeat.StableId), Is.True);
                yield return CheckStreetPuddle(city);
                var windows = city.Lighting.WindowLights;
                Assert.That(windows.CandidateCount, Is.Positive);
                Assert.That(windows.Lights.Count, Is.EqualTo(windows.FacadeLights.Count));
                yield return AssertCommonGroundSand(city);
                var fountain = city.World.Root.GetComponentsInChildren<CityFountainReflectionController>()
                    .Single(m => m.TargetMaterial == CityFountainWaterResources.BasinMaterial);
                Vector3 basin = fountain.transform.parent.GetComponentsInChildren<Renderer>()
                    .First(r => r.sharedMaterial == fountain.TargetMaterial).bounds.center;
                var fountainView = Shot.At("streamed-fountain", basin + new Vector3(3.2f, 1.9f, -3.2f), basin, 53f);
                MoveCityLightingObserver(city, fountainView);
                yield return CheckFountainDemand(city, fountain, traceLoading);
                Assert.That(fair.IsOpen && fair.Organ.enabled && fair.Bell.enabled, Is.True);
                Assert.That(fair.Vendors.Actors.All(actor => actor.gameObject.activeInHierarchy), Is.True);
                Assert.That(fair.Adults.Actors.All(actor => actor.gameObject.activeInHierarchy), Is.True);
                var visible = hero.GameObject.GetComponentsInChildren<Renderer>(true)
                    .Where(r => !r.forceRenderingOff).ToArray();
                try
                {
                    foreach (var renderer in visible) renderer.forceRenderingOff = true;
                    ApplyCityLightingPose(camera, fountainView);
                    CaptureCurrentCamera(camera, EastSlopeCapture, "streamed-fountain");
                    // Two views in the same tick keep the tide, load and crane phase identical.
                    var phase = port.Snapshot.Stage;
                    var berth = port.Plan.World(port.Plan.VesselBerthLocal + Vector3.up * 2.2f);
                    var ship = port.VesselLogicalPosition;
                    foreach (var position in new[] { new Vector3(-20f, CityPortPlan.DeckHeight + EyeHeight, -5f),
                        new Vector3(-9f, CityPortPlan.DeckHeight + EyeHeight, -3f) })
                    {
                        var quay = Shot.At("quay", port.Plan.World(position), berth, 65f);
                        MoveCityLightingObserver(city, quay);
                        port.RefreshPresentation();
                        Assert.That(port.ShorePresentationActive && port.VesselPresentationActive, Is.True);
                        city.Lighting.PrepareForCamera(camera);
                        CaptureCurrentCamera(camera, EastSlopeCapture, position.x < -10f ? "quay-far" : "quay-near");
                        Assert.That(port.Snapshot.Stage, Is.EqualTo(phase));
                        Assert.That(port.VesselLogicalPosition, Is.EqualTo(ship));
                    }
                    Debug.Log($"Port views at {phase}, vessel at {ship:F2}.");
                    MoveCityLightingObserver(city, fountainView);
                }
                finally
                {
                    foreach (var renderer in visible) if (renderer != null) renderer.forceRenderingOff = false;
                }
                yield return CheckParkFountainViews(city, fountain);
                MoveCityLightingObserver(city, view);
                yield return new WaitForSecondsRealtime(.5f);
                yield return CheckStreetPuddle(city, night: true);
                yield return CheckCancelledSupply(city, port);
                Assert.That(validWindows, Is.EqualTo(requiredWindows), "Need complete focused windows for comparison.");
            }
            finally
            {
                Application.runInBackground = wasRunningInBackground;
                GameSessionState.TrySetDebugWeather(null);
            }
        }

        private static IEnumerator CheckCancelledSupply(CityGameRoot city, CityPortController port)
        {
            var active = city.Cannery;
            var owner = new GameObject("Interrupted delivery");
            bool wasDriven = port.IsSupplyDriven;
            bool wasAutomatic = port.AutoAdvance;
            try
            {
                var before = new HashSet<AudioClip>(Resources.FindObjectsOfTypeAll<AudioClip>());
                bool published = false;
                CityCanneryController staged;
                AudioClip[] clips;
                GameObject worker;
                using (var build = CityCanneryController.BuildSteps(owner.transform, city.Layout, port,
                    city.Player.GameObject.transform, _ => published = true, city.World).GetEnumerator())
                {
                    while (build.MoveNext() && build.Current.Phase != "district_population_worker") { }
                    staged = owner.GetComponentInChildren<CityCanneryController>(true);
                    Assert.That(staged != null && !staged.IsInitialized, Is.True);
                    worker = staged.GetComponentInChildren<VillageResidentPresentation>(true).gameObject;
                    Assert.That(worker.activeInHierarchy, Is.False);
                    clips = Resources.FindObjectsOfTypeAll<AudioClip>().Where(clip => !before.Contains(clip) &&
                        string.IsNullOrEmpty(UnityEditor.AssetDatabase.GetAssetPath(clip))).ToArray();
                    Assert.That(clips.Length, Is.Positive);
                }
                // Destroy(host) and Destroy(clips) run in successive end-of-frame queues.
                yield return null;
                yield return null;
                Assert.That(staged == null && worker == null && !published, Is.True);
                Assert.That(clips.All(clip => clip == null), Is.True);
                Assert.That(city.Cannery, Is.SameAs(active));
                Assert.That(port.IsSupplyDriven, Is.EqualTo(wasDriven));
                Assert.That(port.AutoAdvance, Is.EqualTo(wasAutomatic));
            }
            finally { Object.Destroy(owner); }
        }

        private static void AssertCompleteWaterMirror(CityFountainReflectionController mirror)
        {
            Assert.That(mirror.CaptureCount, Is.Positive);
            Assert.That(mirror.TargetMaterial.GetTexture("_ReflectionCube"), Is.SameAs(mirror.ReflectionTexture));
            Assert.That(mirror.ReflectionTexture.IsCreated(), Is.True);
            Assert.That(mirror.ReflectionTexture.mipmapCount, Is.GreaterThan(1));
        }

        private static IEnumerator CheckFountainDemand(CityGameRoot city, CityFountainReflectionController fountain,
            bool traceLoading)
        {
            var camera = city.Camera;
            var eye = camera.transform.position;
            var facing = camera.transform.rotation;
            var trace = traceLoading ? new EastSlopeCpuTrace() : null;
            try
            {
                yield return WaitFor(() => fountain.CaptureCount > 0, "No dawn mirror at the basin.");
                AssertCompleteWaterMirror(fountain);
                var dawn = fountain.ReflectionTexture;
                int count = fountain.CaptureCount;

                // A time cut outside the draw radius must retain the dawn cube.
                camera.transform.position = eye + Vector3.up * (camera.farClipPlane + 100f);
                GameSessionState.AdvanceGameTime((float)((12 * 60 - GameSessionState.GameTimeOfDayMinutes) /
                    GameTimeState.GameMinutesPerRealSecond));
                city.DayNight.ApplyCurrentTime(true);
                for (int i = 0; i < 14; i++) yield return null;
                Assert.That(fountain.ReflectionTexture, Is.SameAs(dawn));
                camera.transform.position = eye;
                yield return null;
                yield return null;
                int partial = fountain.PendingFaceCount;
                Assert.That(partial, Is.InRange(1, 5));
                var away = Vector3.ProjectOnPlane(-(facing * Vector3.forward), Vector3.up).normalized;
                camera.transform.SetPositionAndRotation(eye + away * 1.5f, Quaternion.LookRotation(away));
                yield return null;
                Assert.That(fountain.PendingFaceCount, Is.EqualTo(partial), "No capture while facing away.");
                camera.transform.rotation = facing;
                camera.transform.position = eye + Vector3.up * (camera.farClipPlane + 100f);
                yield return null;
                Assert.That(fountain.PendingFaceCount, Is.EqualTo(partial), "A short cut must park the pending mirror.");
                Assert.That(fountain.ReflectionTexture, Is.SameAs(dawn));
                camera.transform.position = eye;
                yield return null;
                Assert.That(fountain.PendingFaceCount, Is.EqualTo(partial + 1));
                double deadline = Time.realtimeSinceStartupAsDouble + 8d;
                while (fountain.ReflectionTexture == dawn && Time.realtimeSinceStartupAsDouble < deadline)
                {
                    Assert.That(fountain.TargetMaterial.GetTexture("_ReflectionCube"), Is.SameAs(dawn));
                    yield return null;
                }
                Assert.That(fountain.ReflectionTexture, Is.Not.SameAs(dawn));
                Assert.That(fountain.CaptureCount, Is.EqualTo(count + 1));
                AssertCompleteWaterMirror(fountain);
                yield return null;
                yield return null;
            }
            finally
            {
                trace?.Dispose();
                camera.transform.SetPositionAndRotation(eye, facing);
            }
            trace?.ReportLoadingFrames(requireWater: true);
        }

        private static IEnumerator CheckStreetPuddle(CityGameRoot city, bool night = false)
        {
            var sheet = city.World.Root.GetComponentsInChildren<CityRainWaterReceiver>()
                .Single(receiver => receiver.Puddles != null);
            var material = sheet.GetComponent<MeshRenderer>().sharedMaterial;
            Assert.That(material, Is.SameAs(CityPuddleWaterResources.Material));
            Assert.That(material.GetFloat("_ReflectionStrength"), Is.Zero);
            Assert.That(material.GetTexture("_ReflectionCube"), Is.Not.InstanceOf<RenderTexture>());
            Assert.That(sheet.GetComponentInChildren<Camera>(true), Is.Null);
            Assert.That(sheet.GetComponentInChildren<ReflectionProbe>(true), Is.Null);

            // Find a rain contact inside a real street region, independently
            // of the combined mesh origin and the camera's current selection.
            var reflection = city.Lighting.Reflection;
            var contacts = city.Rain.Contacts;
            Vector3 point = default, source = default;
            float best = float.NegativeInfinity;
            foreach (var patch in sheet.Puddles)
            {
                if (!contacts.ProbeSurface(new Ray(patch.Center + 8f * Vector3.up, Vector3.down), 10f, out var hit) ||
                    hit.Kind != CityRainSurfaceKind.Puddle) continue;
                for (int i = 0; i < reflection.RegionCount; i++)
                {
                    if (!reflection.TryGetRegion(i, out var bounds, out var light) || !bounds.Contains(patch.Center)) continue;
                    float score = patch.Size.x * patch.Size.z / (1f + .05f * (light - patch.Center).sqrMagnitude);
                    if (score <= best) continue;
                    best = score;
                    point = patch.Center;
                    source = light;
                }
            }
            Assert.That(best, Is.Positive, "No wet patch in a City street reflection region.");
            var camera = city.Camera;
            var previousPose = new Pose(camera.transform.position, camera.transform.rotation);
            float previousFov = camera.fieldOfView;
            var toward = Vector3.ProjectOnPlane(source - point, Vector3.up).normalized;
            if (toward.sqrMagnitude < .01f) toward = Vector3.forward;
            var view = Shot.At("street-puddle", point - toward * 2.3f + Vector3.up * 1.25f, point, 51f);
            bool weather = city.Weather.enabled;
            float wetness = CityWetSurfaceRegistry.CurrentWetness;
            try
            {
                city.Weather.enabled = false;
                CityWetSurfaceRegistry.SetImmediate(1f);
                ApplyCityLightingPose(camera, view);
                city.Lighting.PrepareForCamera(camera);
                yield return WaitFor(() => reflection.AllReady, "Local reflection did not settle over the street.");
                city.Lighting.PrepareForCamera(camera);
                Assert.That(CityReflectionSlots(city).Any(zone => zone.IsReady && zone.CurrentGain > 0f &&
                    zone.Bounds.Contains(point)), Is.True, "No active local environment at the wet pixel.");
                Debug.Log($"{EastSlopeCapture} wet patch {point:F2} inside a ready street reflection region.");
                Assert.That(material.GetFloat("_SurfaceWetness"), Is.EqualTo(1f));
                CaptureCurrentCamera(camera, EastSlopeCapture, night ? "night-puddle" : "street-puddle");
                if (night)
                {
                    Vector3 side = Vector3.Cross(toward, Vector3.up);
                    for (int i = 1; i <= 8; i++)
                    {
                        var pass = Shot.At("night-pass", point - toward * 2.3f +
                            Vector3.up * (1.25f - .08f * i) + side * (.14f * i), point, 51f);
                        ApplyCityLightingPose(camera, pass);
                        city.Lighting.PrepareForCamera(camera);
                        yield return null;
                        Assert.That(material.GetTexture("_ReflectionCube"), Is.Not.InstanceOf<RenderTexture>());
                        if (i == 4 || i == 8) CaptureCurrentCamera(camera, EastSlopeCapture, "night-puddle-" + i);
                    }
                }
                CityWetSurfaceRegistry.SetImmediate(0f);
                Assert.That(material.GetFloat("_SurfaceWetness"), Is.Zero);
                Assert.That(contacts.ProbeSurface(new Ray(point + Vector3.up * 3f, Vector3.down), 6f, out var road), Is.True);
                Assert.That(road.Kind, Is.Not.EqualTo(CityRainSurfaceKind.Puddle));
                CaptureCurrentCamera(camera, EastSlopeCapture, night ? "night-dry" : "street-dry");
            }
            finally
            {
                camera.transform.SetPositionAndRotation(previousPose.position, previousPose.rotation);
                camera.fieldOfView = previousFov;
                CityWetSurfaceRegistry.SetImmediate(wetness);
                city.Weather.enabled = weather;
            }
        }

        private static IEnumerator FocusEastSlopeView()
        {
            var type = typeof(UnityEditor.EditorWindow).Assembly.GetType("UnityEditor.GameView");
            var view = UnityEditor.EditorWindow.GetWindow(type);
            view.Show();
            view.Focus();
            double deadline = Time.realtimeSinceStartupAsDouble + 3d;
            do { yield return null; }
            while (!Application.isFocused && Time.realtimeSinceStartupAsDouble < deadline);
        }

        private static void CheckGardenGrade(CityLayout layout)
        {
            var church = CityChurchPlanner.Create(layout);
            float seam = church.Grounds.yMax;
            var north = layout.Surfaces.Where(s => s.Kind == CitySurfaceKind.ChurchGround &&
                Mathf.Abs(s.WorldBounds.yMax - seam) < .001f).ToArray();
            Assert.That(north, Is.Not.Empty);
            foreach (var garden in north)
            {
                var neighbour = layout.Surfaces.Single(s => s.Cell == garden.Cell + Vector2Int.up);
                foreach (float x in new[] { garden.WorldBounds.xMin, garden.WorldBounds.center.x, garden.WorldBounds.xMax })
                {
                    var point = new Vector2(x, seam);
                    Assert.That(CityTerrainSurfacePlan.SampleTop(layout, garden, point),
                        Is.EqualTo(CityTerrainSurfacePlan.SampleTop(layout, neighbour, point)).Within(.001f));
                }
            }
        }

        // Optional CPU history is separate from the unprofiled frame-time run.
        private sealed class EastSlopeCpuTrace : IDisposable
        {
            private static readonly Guid BuildFrame = new Guid("2398b022-ec0b-4eac-b6c1-446e71d2340c");
            private readonly List<(string phase, double work)> steps = new();
            private readonly int[] index = new int[1];
            private readonly bool oldDeep, oldEditor, oldCpu;
            private bool disposed;
            private int lastSubmission = -1, submitted, currentFaces, peakSubmissions;

            // Editor profiler samples may span two PlayerLoop iterations.
            // Count real mask bits against the game frame at submission.
            private void RecordFaces(int frame, int mask)
            {
                if (lastSubmission != frame) currentFaces = 0;
                lastSubmission = frame;
                for (int bits = mask; bits != 0; bits &= bits - 1)
                {
                    currentFaces++;
                    submitted++;
                }
                peakSubmissions = Math.Max(peakSubmissions, currentFaces);
            }

            internal EastSlopeCpuTrace()
            {
                Assert.That(ProfilerDriver.enabled || Profiler.enabled || Profiler.enableBinaryLog, Is.False);
                oldDeep = ProfilerDriver.deepProfiling;
                oldEditor = ProfilerDriver.profileEditor;
                oldCpu = ProfilerDriver.IsAreaEnabled(ProfilerArea.CPU);
                try
                {
                    CityFountainReflectionController.FacesSubmitted += RecordFaces;
                    ProfilerDriver.ClearAllFrames();
                    ProfilerDriver.deepProfiling = false;
                    ProfilerDriver.profileEditor = true;
                    ProfilerDriver.SetAreaEnabled(ProfilerArea.CPU, true);
                    ProfilerDriver.enabled = true;
                    Profiler.enabled = true;
                }
                catch { Dispose(); throw; }
            }

            internal void MarkTick(int tick)
            {
                index[0] = tick;
                Profiler.EmitFrameMetaData(BuildFrame, 2, index);
            }

            internal void Mark(string phase, double work)
            {
                index[0] = steps.Count;
                steps.Add((phase, work));
                Profiler.EmitFrameMetaData(BuildFrame, 1, index);
            }

            public void Dispose()
            {
                if (disposed) return;
                disposed = true;
                CityFountainReflectionController.FacesSubmitted -= RecordFaces;
                ProfilerDriver.enabled = false;
                Profiler.enabled = false;
                ProfilerDriver.deepProfiling = oldDeep;
                ProfilerDriver.profileEditor = oldEditor;
                ProfilerDriver.SetAreaEnabled(ProfilerArea.CPU, oldCpu);
            }

            internal void ReportLoadingFrames(bool requireWater = false, int peakStart = -1, int peakEnd = -1)
            {
                var frames = new List<(int frame, float time, int step, int tick)>();
                double warmPeak = 0;
                double shaderPeak = 0;
                double rainPeak = 0;
                int compileFrame = -1, compileSample = -1;
                int waterFaces = 0, maxWaterFaces = 0;
                double waterPeak = 0;
                double waterCompilePeak = 0;
                var waterCompiles = new Dictionary<string, double>();
                for (int frame = ProfilerDriver.firstFrameIndex; frame <= ProfilerDriver.lastFrameIndex; frame++)
                {
                    using var main = ProfilerDriver.GetRawFrameDataView(frame, 0);
                    if (!main.valid) continue;
                    var mark = main.GetFrameMetaData<int>(BuildFrame, 1);
                    var tick = main.GetFrameMetaData<int>(BuildFrame, 2);
                    frames.Add((frame, main.frameTimeMs, mark.IsCreated && mark.Length > 0 ? mark[0] : -1,
                        tick.IsCreated && tick.Length > 0 ? tick[0] : -1));
                    int compileMarker = main.GetMarkerId("Shader.CompileGPUProgram");
                    int syncMarker = main.GetMarkerId("AsyncReadManager.SyncRequest");
                    int collectMarker = main.GetMarkerId("GC.Collect");
                    int allocMarker = main.GetMarkerId("GC.Alloc");
                    bool publish = mark.IsCreated && mark.Length > 0 && steps[mark[0]].phase == "district_publish";
                    int waterMarker = main.GetMarkerId("BarPromenade.WaterReflectionCube");
                    if (publish && allocMarker >= 0)
                    {
                        var sites = new Dictionary<string, long>();
                        for (int i = 1; i < main.sampleCount; i++)
                        {
                            if (main.GetSampleMarkerId(i) != allocMarker || main.GetSampleMetadataCount(i) < 1) continue;
                            int parent = i - 1;
                            while (parent > 0 && parent + main.GetSampleChildrenCountRecursive(parent) < i) parent--;
                            string source = main.GetSampleName(parent);
                            sites.TryGetValue(source, out long total);
                            sites[source] = total + main.GetSampleMetadataAsLong(i, 0);
                        }
                        Debug.Log($"{EastSlopeCapture} publication GC bytes " + string.Join(", ",
                            sites.OrderByDescending(pair => pair.Value).Take(8).Select(pair => $"{pair.Key} {pair.Value}")));
                    }
                    int faces = 0, waterEnd = -1;
                    double waterCompile = 0;
                    for (int i = 0; i < main.sampleCount; i++)
                    {
                        double ms = main.GetSampleTimeMs(i);
                        if (ms <= .01d)
                        {
                            i += main.GetSampleChildrenCountRecursive(i);
                            continue;
                        }
                        int marker = main.GetSampleMarkerId(i);
                        if (!requireWater && ((marker == syncMarker && syncMarker >= 0 && ms >= 2d) ||
                            (publish && marker == collectMarker && collectMarker >= 0)))
                        {
                            string label = main.GetSampleName(i);
                            for (int m = 0; m < main.GetSampleMetadataCount(i); m++)
                                label += " " + main.GetSampleMetadataAsString(i, m);
                            for (int k = i - 1, depth = 0; k >= 0 && depth < 5; k--)
                            {
                                if (k + main.GetSampleChildrenCountRecursive(k) < i) continue;
                                label = main.GetSampleName(k) + "/" + label;
                                depth++;
                            }
                            Debug.Log($"{EastSlopeCapture} IO/GC {frame} {ms:F2} ms {label}");
                        }
                        if (waterMarker >= 0 && marker == waterMarker)
                        {
                            waterEnd = i + main.GetSampleChildrenCountRecursive(i);
                            waterPeak = Math.Max(waterPeak, ms);
                        }
                        else if (i <= waterEnd && main.GetSampleName(i) == "Inl_UniversalRenderTotal") faces++;
                        if (i <= waterEnd && compileMarker >= 0 && marker == compileMarker)
                        {
                            waterCompile += ms;
                            string key = string.Empty;
                            for (int m = 0; m < main.GetSampleMetadataCount(i); m++)
                                key += " " + main.GetSampleMetadataAsString(i, m);
                            waterCompiles.TryGetValue(key, out double previous);
                            waterCompiles[key] = Math.Max(previous, ms);
                        }
                        if (ms > shaderPeak && compileMarker >= 0 && marker == compileMarker)
                        {
                            shaderPeak = ms;
                            compileFrame = frame;
                            compileSample = i;
                        }
                        if (ms > warmPeak && main.GetSampleName(i).Contains("CityMapController.WarmAreasWhenIdle"))
                            warmPeak = ms;
                        if (ms > rainPeak && main.GetSampleName(i).Contains("CityRainContactField.LateUpdate()"))
                            rainPeak = ms;
                    }
                    waterFaces += faces;
                    maxWaterFaces = Math.Max(maxWaterFaces, faces);
                    waterCompilePeak = Math.Max(waterCompilePeak, waterCompile);
                    if (!requireWater && mark.IsCreated && mark.Length > 0 && steps[mark[0]].phase == "district_publish")
                        Assert.That(faces, Is.Zero, "Publication must finish before fountain capture.");
                }
                string stage = requireWater ? "park" : "approach";
                Debug.Log($"{EastSlopeCapture} water faces {waterFaces} ({stage}), peak per profiler sample {maxWaterFaces}, " +
                    $"submitted {submitted}, peak per game frame {peakSubmissions}, " +
                    $"slowest face {waterPeak:F2} ms, peak shader work per frame {waterCompilePeak:F2} ms.");
                foreach (var compile in waterCompiles.OrderByDescending(pair => pair.Value).Take(8))
                    Debug.Log($"{EastSlopeCapture} water shader peak {compile.Value:F2} ms{compile.Key}");
                Assert.That(peakSubmissions, Is.LessThanOrEqualTo(1), "The fountain renders at most one face per game frame.");
                Assert.That(submitted, Is.EqualTo(waterFaces), "Every submitted face should have one URP render.");
                if (requireWater)
                {
                    Assert.That(waterFaces, Is.GreaterThanOrEqualTo(6), "The noon fountain cube must render.");
                    return;
                }
                Assert.That(waterFaces, Is.Zero, "Wet roads must not trigger a cubemap on descent.");
                if (compileFrame >= 0)
                {
                    using var main = ProfilerDriver.GetRawFrameDataView(compileFrame, 0);
                    var path = new List<string>();
                    for (int i = 0; i <= compileSample; i++)
                    {
                        int end = i + main.GetSampleChildrenCountRecursive(i);
                        if (end < compileSample) { i = end; continue; }
                        string label = main.GetSampleName(i);
                        for (int m = 0; m < main.GetSampleMetadataCount(i); m++)
                            label += " " + main.GetSampleMetadataAsString(i, m);
                        path.Add(label);
                    }
                    Debug.Log($"{EastSlopeCapture} peak shader compilation {shaderPeak:F2} ms, frame {compileFrame}: " +
                        string.Join(" / ", path));
                }
                Debug.Log($"{EastSlopeCapture} peak idle map coroutine (inclusive ms): " +
                    (warmPeak > 0 ? warmPeak.ToString("F2") : "not observed above 0.01"));
                Debug.Log($"{EastSlopeCapture} peak rain contact LateUpdate (inclusive ms): {rainPeak:F2}");
                var aroundPeak = frames.Where(x => x.tick >= 0 && x.tick >= peakStart - 1 && x.tick <= peakEnd + 1).ToList();
                if (!aroundPeak.Any(x => x.tick == peakStart) || !aroundPeak.Any(x => x.tick == peakEnd))
                    Debug.Log($"{EastSlopeCapture} interval {peakStart}..{peakEnd} crosses a CPU trace gap. " +
                        $"First captured game frame {frames.Where(x => x.tick >= 0).Select(x => x.tick).DefaultIfEmpty(-1).First()}.");
                foreach (var sample in frames.OrderByDescending(x => x.time).Take(6).Union(aroundPeak))
                {
                    using var main = ProfilerDriver.GetRawFrameDataView(sample.frame, 0);
                    var costs = new Dictionary<string, double>();
                    var parents = new Stack<(int end, string name)>();
                    for (int i = 0; i < main.sampleCount; i++)
                    {
                        while (parents.Count > 0 && i > parents.Peek().end) parents.Pop();
                        double ms = main.GetSampleTimeMs(i);
                        if (parents.Count > 0) costs[parents.Peek().name] -= ms;
                        string name = main.GetSampleName(i);
                        costs.TryGetValue(name, out double previous);
                        costs[name] = previous + ms;
                        int children = main.GetSampleChildrenCountRecursive(i);
                        if (children > 0) parents.Push((i + children, name));
                    }
                    var (phase, work) = sample.step >= 0 ? steps[sample.step] : ("no district step", 0d);
                    Debug.Log($"{EastSlopeCapture} CPU frame {sample.frame} (game {sample.tick}) {sample.time:F2} ms, {phase} {work:F2} ms, self ms: " +
                        string.Join(", ", costs.OrderByDescending(pair => pair.Value).Take(8)
                            .Select(pair => $"{pair.Key} {pair.Value:F2}")));
                }
            }
        }

        private static void ReportEastSlopeProfilerFrames(Camera view)
        {
            var frames = new List<float>();
            var localShadows = new List<double>();
            var gameView = new List<double>();
            var probeFrames = new List<double>();
            var behaviours = new Dictionary<string, double>();
            var stationary = new List<(float frame, double render, double shadows, double factory, double walkers, double rain,
                double present, double renderThread, double renderWait)>();
            // Active lights include many fixtures outside the view. This conservative
            // screen and range test is an upper bound, independent of URP atlas packing.
            var planes = GeometryUtility.CalculateFrustumPlanes(view);
            var lights = Object.FindObjectsByType<Light>(FindObjectsSortMode.None)
                .Where(light => light.isActiveAndEnabled && light.shadows != LightShadows.None &&
                    light.intensity > 0 && light.shadowStrength > 0 && light.type != LightType.Directional &&
                    GeometryUtility.TestPlanesAABB(planes, new Bounds(light.transform.position, Vector3.one * (2f * light.range))))
                .ToArray();
            var groups = lights.GroupBy(light => light.name.TrimEnd('0','1','2','3','4','5','6','7','8','9',' '))
                .Select(group => group.Key + " × " + group.Count());
            var volumes = lights.Select(light =>
                (mask: light.cullingMask, center: light.transform.position, radiusSquared: light.range * light.range)).ToArray();
            var candidates = new Dictionary<string, int>();
            foreach (var renderer in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                if (!renderer.enabled || renderer.forceRenderingOff ||
                    renderer.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.Off) continue;
                Bounds bounds = renderer.bounds;
                int layer = 1 << renderer.gameObject.layer;
                int overlaps = 0;
                foreach (var volume in volumes)
                    if ((layer & volume.mask) != 0 && bounds.SqrDistance(volume.center) <= volume.radiusSquared)
                        overlaps++;
                if (overlaps == 0) continue;
                string group = renderer is SkinnedMeshRenderer ? "skins" : renderer.name.TrimEnd('0','1','2','3','4','5','6','7','8','9',' ');
                candidates.TryGetValue(group, out int old);
                candidates[group] = old + overlaps;
            }
            Debug.Log($"{EastSlopeCapture} shadow candidates " + string.Join(", ", groups) + " / caster overlaps " +
                string.Join(", ", candidates.OrderByDescending(pair => pair.Value).Take(12)));
            int maxFaces = 0;
            float slowestCaptureFrame = 0f;
            for (int frame = ProfilerDriver.firstFrameIndex; frame <= ProfilerDriver.lastFrameIndex; frame++)
            {
                using var data = ProfilerDriver.GetRawFrameDataView(frame, 0);
                if (!data.valid) continue;
                frames.Add(data.frameTimeMs);
                double shadowTime = 0, gameViewTime = 0, probeTime = 0;
                double factory = 0, walkers = 0, rain = 0, present = 0;
                int probeEnd = -1, faces = 0;
                for (int sample = 0; sample < data.sampleCount; sample++)
                {
                    string marker = data.GetSampleName(sample);
                    if (marker.StartsWith("BarPromenade.Runtime.dll!", StringComparison.Ordinal))
                    {
                        behaviours.TryGetValue(marker, out double total);
                        double time = data.GetSampleTimeMs(sample);
                        behaviours[marker] = total + time;
                        if (marker.Contains("CityCanneryController.Update()")) factory += time;
                        else if (marker.Contains("CityPedestrianDirector.LateUpdate()")) walkers += time;
                        else if (marker.Contains("CityRainContactField.LateUpdate()")) rain += time;
                    }
                    if (marker == "ReflectionProbes.RenderProbe")
                    {
                        probeEnd = sample + data.GetSampleChildrenCountRecursive(sample);
                        probeTime += data.GetSampleTimeMs(sample);
                    }
                    else if (sample <= probeEnd && marker == "Inl_UniversalRenderTotal") faces++;
                    else if (marker == "Draw Additional Lights Shadowmap") shadowTime += data.GetSampleTimeMs(sample);
                    else if (marker == "GameView.Render") gameViewTime += data.GetSampleTimeMs(sample);
                    else if (marker == "Gfx.WaitForPresentOnGfxThread") present += data.GetSampleTimeMs(sample);
                }
                maxFaces = Math.Max(maxFaces, faces);
                if (faces > 0)
                {
                    probeFrames.Add(probeTime);
                    slowestCaptureFrame = Mathf.Max(slowestCaptureFrame, data.frameTimeMs);
                }
                else
                {
                    localShadows.Add(shadowTime);
                    gameView.Add(gameViewTime);
                    if (gameViewTime > 0)
                    {
                        double total = 0, wait = 0;
                        for (int thread = 1; thread < 64; thread++)
                        {
                            using var render = ProfilerDriver.GetRawFrameDataView(frame, thread);
                            if (!render.valid) break;
                            if (render.threadName != "Render Thread") continue;
                            for (int i = 0; i < render.sampleCount; i++)
                            {
                                string name = render.GetSampleName(i);
                                if (name == "RenderLoop" || name == "Gfx.ProcessCommands")
                                    total = Math.Max(total, render.GetSampleTimeMs(i));
                                if (name == "Gfx.WaitForGfxCommandsFromMainThread" || name == "Gfx.WaitForPresentOnGfxThread")
                                {
                                    wait += render.GetSampleTimeMs(i);
                                    i += render.GetSampleChildrenCountRecursive(i);
                                }
                            }
                            break;
                        }
                        stationary.Add((data.frameTimeMs, gameViewTime, shadowTime, factory, walkers, rain, present, total, wait));
                    }
                }
            }
            // Compare the same frames across systems. The shadow pass is
            // included in GameView.Render. Do not add these figures together.
            stationary.Sort((a, b) => a.frame.CompareTo(b.frame));
            if (stationary.Count >= 10)
            {
                int size = stationary.Count / 10;
                ReportBand("middle", (stationary.Count - size) / 2);
                ReportBand("slowest", stationary.Count - size);

                void ReportBand(string band, int start)
                {
                    var group = stationary.GetRange(start, size);
                    Debug.Log($"{EastSlopeCapture} stationary {band} decile without probes (mean ms): " +
                        $"frame {group.Average(x => x.frame):F2}, render {group.Average(x => x.render):F2}, " +
                        $"shadows {group.Average(x => x.shadows):F2}, factory {group.Average(x => x.factory):F2}, " +
                        $"walkers {group.Average(x => x.walkers):F2}, rain {group.Average(x => x.rain):F2}, " +
                        $"present wait {group.Average(x => x.present):F2}, render loop max {group.Average(x => x.renderThread):F2}, " +
                        $"render wait {group.Average(x => x.renderWait):F2}");
                }
            }
            Debug.Log($"{EastSlopeCapture} main-thread behaviours, inclusive mean ms/frame: " +
                string.Join(", ", behaviours.OrderByDescending(pair => pair.Value).Take(8)
                    .Select(pair => $"{pair.Key} {pair.Value / frames.Count:F2}")));
            Assert.That(probeFrames, Is.Not.Empty, "Capture real cubemap work in the rendered City.");
            Assert.That(maxFaces, Is.EqualTo(1), "Only one cubemap face may render in an engine frame.");
            Assert.That(gameView.Max(), Is.GreaterThan(0), "Measure a rendered Editor Game View.");
            frames.Sort();
            localShadows.Sort();
            gameView.Sort();
            Debug.Log($"{EastSlopeCapture} CPU Timeline frame ms median/p95/max " +
                $"{frames[frames.Count / 2]:F2}/{frames[(frames.Count - 1) * 95 / 100]:F2}/{frames[^1]:F2}, " +
                $"cubemap faces/frame {maxFaces}, peak cubemap {probeFrames.Max():F2} ms, " +
                $"longest frame carrying a face {slowestCaptureFrame:F2} ms, " +
                $"other frames median GameView.Render {gameView[gameView.Count / 2]:F2} ms and " +
                $"additional shadow maps {localShadows[localShadows.Count / 2]:F2} ms.");
        }
    }
}
#endif
