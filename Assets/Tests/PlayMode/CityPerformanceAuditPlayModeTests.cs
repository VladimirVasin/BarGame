using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Unity.Profiling;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using BarPromenade.Rendering;
#if UNITY_EDITOR
using UnityEditorInternal;
#endif
using Object = UnityEngine.Object;

namespace BarPromenade.Tests.PlayMode
{
    /// <summary>Opt-in evidence for one real City. No machine-dependent FPS assertion.</summary>
    public sealed class CityPerformanceAuditPlayModeTests
    {
        private float timeScaleBeforeTest;
        private bool restoreTimeScaleAfterCleanup;

        [Timeout(210000), UnityTest, Explicit("Bounded offscreen City/port/cannery measurements and separate CPU/GC scope attribution.")]
        public IEnumerator CityIdlePortAndCannery_KeepComparableRenderAndCpuEvidence()
        {
            string[] arguments = Environment.GetCommandLineArgs();
            string label = Argument(arguments, "-bp-remediation-label") ?? "audit";
            string workload = Argument(arguments, "-bp-audit-workload") ?? "all";
            bool streamed = Array.IndexOf(arguments, "-bp-audit-streamed") >= 0;
            string[] route = streamed
                ? new[] { "city-idle", "port-near", "cannery-near", "street-day", "street-night", "street-rain" }
                : new[] { "city-idle", "port-near", "cannery-near" };
            if (workload != "all") CollectionAssert.Contains(route, workload);
            Assert.That(label.Length, Is.InRange(1, 40));
            int cycles = IntegerArgument(arguments, "-bp-audit-dormancy-cycles", 0, 0, 3);
            string directory = Path.Combine(Directory.GetCurrentDirectory(), "Captures", "City performance audit",
                SafeName(label) + " " + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture));
            Directory.CreateDirectory(directory);
            var summary = new AuditSummary { label = label, workload = workload };
            var phases = new List<PhaseResult>(route.Length);
            Camera camera = null;
            CityGameRoot city = null;
            RenderTexture target = null, previousTarget = null;
            PlayerCameraFollow follow = null;
            bool previousFollow = false, previousCameraEnabled = false;
            bool previousMotorInput = false, previousInteractorInput = false;
            bool previousBackground = Application.runInBackground;
            float previousDelta = Time.captureDeltaTime, previousScale = Time.timeScale, previousAspect = 0;
            timeScaleBeforeTest = previousScale;
            restoreTimeScaleAfterCleanup = true;
            Pose previousCameraPose = default;
            float previousFov = 0;
            CpuTrace trace = null;
            try
            {
                Assert.That(RuntimePerformanceCapture.IsRunning, Is.False, "Do not replace another diagnostic capture.");
                if (streamed)
                    yield return SceneManager.LoadSceneAsync(SceneIds.MainMenu, LoadSceneMode.Single);
                else GameSessionState.BeginNewGame();
                Application.runInBackground = true;
                Time.captureDeltaTime = 0f;
                double loadingStarted = Time.realtimeSinceStartupAsDouble;
                AsyncOperation loading = null;
                if (streamed)
                {
                    Assert.That(NewGameStartService.TryStart(NewGameLocation.City, 12 * 60), Is.True);
                    GameSessionState.TrySetDebugWeather(WeatherKind.Clear);
                }
                else loading = SceneManager.LoadSceneAsync(SceneIds.City, LoadSceneMode.Single);
                double deadline = loadingStarted + 110d;
                while ((loading != null && !loading.isDone) || city == null || !city.IsInitialized || SceneTransitionService.IsTransitioning)
                {
                    Assert.That(Time.realtimeSinceStartupAsDouble, Is.LessThan(deadline), "City audit readiness exceeded its bounded wait.");
                    city = Object.FindAnyObjectByType<CityGameRoot>();
                    yield return null;
                }
                summary.sceneReadySeconds = Time.realtimeSinceStartupAsDouble - loadingStarted;
                if (!streamed) Assert.That(GameSessionState.TryStartGameTimeAt(12 * 60), Is.True);
                summary.streamed = streamed;
                if (streamed) summary.onArrival = SnapshotOwners();
                Assert.That(city.Cannery, Is.Not.Null);
                CityPortController port = city.World.Root.GetComponentInChildren<CityPortController>(true);
                Assert.That(port, Is.Not.Null);
                camera = city.Camera;
                Assert.That(camera, Is.Not.Null);
                previousTarget = camera.targetTexture;
                previousAspect = camera.aspect;
                previousCameraPose = new Pose(camera.transform.position, camera.transform.rotation);
                previousFov = camera.fieldOfView;
                previousCameraEnabled = camera.enabled;
                follow = camera.GetComponent<PlayerCameraFollow>();
                previousFollow = follow != null && follow.enabled;
                if (follow != null) follow.enabled = false;
                previousMotorInput = city.Player.Motor.InputEnabled;
                previousInteractorInput = city.Player.Interactor.InputEnabled;
                city.Player.Motor.SetInputEnabled(false);
                city.Player.Interactor.SetInputEnabled(false);
                target = new RenderTexture(1280, 720, 24) { name = "City audit fixed offscreen target" };
                Assert.That(target.Create(), Is.True);
                camera.targetTexture = target;
                camera.aspect = 1280f / 720f;
                camera.enabled = true;
                Vector3 idlePosition = city.Player.GameObject.transform.position;
                foreach (string phase in route)
                {
                    if (workload != "all" && workload != phase) continue;
                    if (phase.StartsWith("street-", StringComparison.Ordinal)) StageStreet(city, camera, phase);
                    else StageWorkload(city, port, camera, phase, idlePosition, previousCameraPose, previousFov);
                    if (streamed)
                    {
                        city.Night?.Atmosphere?.RefreshImmediate();
                        city.Visibility?.Refresh(true);
                    }
                    Debug.Log("Measuring " + phase);
                    // Let ordinary live owners and the real camera settle; do not pause simulation.
                    double settled = Time.realtimeSinceStartupAsDouble + (streamed ? 3d : .5d);
                    while (Time.realtimeSinceStartupAsDouble < settled) yield return null;
                    string phaseDirectory = Path.Combine(directory, phase);
                    Assert.That(AudioListener.volume, Is.Zero, "City audit requires silent automated Play.");
                    using var draws = Counter("Draw Calls Count");
                    using var triangles = Counter("Triangles Count");
                    using var casters = Counter("Shadow Casters Count");
                    using var passes = Counter("SetPass Calls Count");
                    Assert.That(RuntimePerformanceCapture.StartCapture(new PerformanceCaptureOptions(
                        SceneIds.City, label + "/" + phase, streamed ? .5d : .25d, streamed ? 3d : 2d, 60d, 1280, 720),
                        phaseDirectory, camera), Is.True);
                    deadline = Time.realtimeSinceStartupAsDouble + 40d;
                    while (RuntimePerformanceCapture.IsRunning && Time.realtimeSinceStartupAsDouble < deadline) yield return null;
                    Assert.That(RuntimePerformanceCapture.IsRunning, Is.False, "A local measurement exceeded its bounded window.");
                    string path = RuntimePerformanceCapture.LastReportPath;
                    Assert.That(File.Exists(path), Is.True);
                    PerformanceCaptureReport report = JsonUtility.FromJson<PerformanceCaptureReport>(File.ReadAllText(path));
                    Assert.That(report.reason, Is.EqualTo("completed"));
                    Assert.That(report.resolutionMatched && report.renderWidth == 1280 && report.renderHeight == 720, Is.True);
                    Assert.That(report.renderTarget, Is.EqualTo("render_texture"));
                    Assert.That(report.pausedFrames, Is.Zero, "The audit must preserve live authoritative time.");
                    Assert.That(report.frameIntervalMs.sampleCount, Is.GreaterThan(0));
                    var result = new PhaseResult
                    {
                        phase = phase, report = report, rain = city.Weather.CurrentSample.RainIntensity,
                        draws = Median(draws), triangles = Median(triangles),
                        shadowCasters = Median(casters), setPass = Median(passes)
                    };
                    phases.Add(result);
                    if (Array.IndexOf(arguments, "-bp-audit-frames") >= 0)
                        AreaCaptureFixture.CaptureCurrentCamera(camera, "AuditRemediation", phase);
                    // Capture attribution after the unprofiled interval. Retain
                    // the original single trace location on direct City runs.
                    if (!streamed && workload == "all" && phase != route[route.Length - 1]) continue;
                    trace = new CpuTrace(Path.Combine(streamed ? phaseDirectory : directory, "CPU attribution"));
                    result.cpuTraceStatus = trace.Start() ? "recording" : "unavailable_or_already_recording";
                    if (trace.Running)
                    {
                        double stopAt = Time.realtimeSinceStartupAsDouble + (streamed ? 1.05d : .75d);
                        while (Time.realtimeSinceStartupAsDouble < stopAt)
                        {
                            trace.MarkFrame();
                            yield return null;
                        }
                        trace.Dispose();
                        result.cpuTraceStatus = trace.Status;
                    }
                    summary.cpuTraceStatus = result.cpuTraceStatus;
                    if (phase == "street-rain" && Array.IndexOf(arguments, "-bp-audit-blocks") >= 0)
                        yield return CompareBlocks(city, camera, label, directory);
                    if (city.Lighting?.WindowLights?.ShadowCache is { } cache)
                    {
                        Debug.Log($"Local depth {phase} builds={cache.Builds} hits={cache.Hits} " +
                            $"window={cache.WindowHits} street={cache.StreetHits} stop={cache.StopHits} industrial={cache.IndustrialHits} faces={cache.PointFaceHits}");
                        if (cache.Hits > 0) Assert.That(cache.Builds, Is.Positive);
                    }
                }
                if (Array.IndexOf(arguments, "-bp-audit-gpu-ab") >= 0)
                {
                    var gpu = new List<PhaseResult>(6);
                    yield return MeasureGpuProviders(camera, directory, label, gpu);
                    summary.gpuPairs = gpu.ToArray();
                }
                summary.beforeDormancy = SnapshotOwners();
                summary.dormancyCycles = cycles;
                for (int cycle = 0; cycle < cycles; cycle++)
                {
                    Assert.That(city.EnterDormant(), Is.True);
                    yield return null;
                    city.ResumeFromDormant();
                    if (follow != null) follow.enabled = false;
                    yield return null;
                }
                summary.afterDormancy = SnapshotOwners();
                summary.phases = phases.ToArray();
                File.WriteAllText(Path.Combine(directory, "Audit.json"), JsonUtility.ToJson(summary, true));
                if (streamed)
                {
                    Assert.That(CityStreetViewRange.IsActive(camera), Is.True);
                    Assert.That(camera.farClipPlane, Is.EqualTo(RuntimeSceneSetup.CityFarClipPlane));
                    VerifyCitySight(city, camera);
                    VerifyStreetDetails(camera);
                    VerifyRainGeometry();
                    if (SystemInfo.supportsAsyncGPUReadback) yield return VerifyRainReadback();
                }
                TestContext.Out.WriteLine("CITY_PERFORMANCE_AUDIT_OK " + directory);
            }
            finally
            {
                trace?.Dispose();
                RuntimePerformanceCapture.StopCapture();
                if (city != null && city.IsDormant) city.ResumeFromDormant();
                if (camera != null)
                {
                    camera.targetTexture = previousTarget;
                    camera.aspect = previousAspect;
                    camera.fieldOfView = previousFov;
                    camera.transform.SetPositionAndRotation(previousCameraPose.position, previousCameraPose.rotation);
                    camera.enabled = previousCameraEnabled;
                }
                if (follow != null) follow.enabled = previousFollow;
                if (city != null && city.IsInitialized)
                {
                    city.Player.Motor.SetInputEnabled(previousMotorInput);
                    city.Player.Interactor.SetInputEnabled(previousInteractorInput);
                }
                if (target != null) { target.Release(); Object.DestroyImmediate(target); }
                Application.runInBackground = previousBackground;
                Time.captureDeltaTime = previousDelta;
                Time.timeScale = previousScale;
            }
        }

        // Freeze only this optional comparison, outside the live CPU audit.
        // A-B-B-A pairs keep cameras, traffic, weather and target identical.
        private static IEnumerator CompareBlocks(CityGameRoot city, Camera camera, string label, string directory)
        {
            var pose = new Pose(camera.transform.position, camera.transform.rotation);
            float speed = Time.timeScale;
            var lights = city.Lighting;
            var windows = lights.WindowLights;
            var views = new List<(string name, Pose pose)> { ("bar", pose) };
            var house = Object.FindObjectsByType<CityBuildingAssetRegistry>()
                .Where(x => x.District == CityDistrictKind.Residential)
                .OrderBy(x => (x.transform.position - pose.position).sqrMagnitude).First();
            Vector3 center = house.transform.position + Vector3.up * 4f;
            foreach (int metres in new[] { 14, 39, 64 })
            {
                Vector3 eye = center + (house.transform.forward + .45f * house.transform.right).normalized *
                    metres + Vector3.up * (metres == 14 ? 4f : 19f);
                views.Add(("housing-" + metres, new Pose(eye, Quaternion.LookRotation(center - eye))));
            }
            var stop = city.Night.Atmosphere.BusStopFixtures.Where(x => x && x.isActiveAndEnabled)
                .OrderBy(x => (x.transform.position - pose.position).sqrMagnitude).FirstOrDefault();
            if (stop)
            {
                Vector3 target = stop.SourceAnchors[0].position;
                Vector3 eye = target + stop.transform.forward * 6f + stop.transform.right * 3f;
                views.Add(("stop", new Pose(eye, Quaternion.LookRotation(target - eye))));
            }
            var industrial = Object.FindObjectsByType<Light>().Where(x => x.enabled && x.shadows != LightShadows.None &&
                lights.IsIndustrialShadow(x)).OrderBy(x => (x.transform.position - pose.position).sqrMagnitude).FirstOrDefault();
            if (industrial)
            {
                Vector3 target = industrial.transform.position;
                Vector3 eye = target + industrial.transform.right * 5f + Vector3.up;
                views.Add(("works", new Pose(eye, Quaternion.LookRotation(target - eye))));
            }

            try
            {
                Time.timeScale = 0f;
                using var output = new StreamWriter(Path.Combine(directory, "blocks.csv"));
                output.WriteLine("view,round,original,ms,draws,triangles,setpass,casters");
                foreach (var view in views)
                {
                    camera.transform.SetPositionAndRotation(view.pose.position, view.pose.rotation);
                    city.Night.Atmosphere.RefreshStopShadows(camera, 1f, true);
                    for (int round = 0; round < 4; round++)
                    {
                        bool original = round == 0 || round == 3;
                        CityWindowShadowCache.DebugWindowsOnly = original;
                        CityStreetDetail.DebugLocalDetail = original;
                        CityStreetDetail.Invalidate();
                        for (int warm = 0; warm < 14; warm++) yield return null;
                        var cache = windows.ShadowCache;
                        int street = cache?.StreetHits ?? 0, stops = cache?.StopHits ?? 0,
                            works = cache?.IndustrialHits ?? 0, point = cache?.PointFaceHits ?? 0;
                        using var draws = Counter("Draw Calls Count");
                        using var triangles = Counter("Triangles Count");
                        using var passes = Counter("SetPass Calls Count");
                        using var casters = Counter("Shadow Casters Count");
                        const int count = 32;
                        var intervals = new double[count];
                        double last = Time.realtimeSinceStartupAsDouble;
                        for (int i = 0; i < count; i++)
                        {
                            yield return null;
                            double now = Time.realtimeSinceStartupAsDouble;
                            intervals[i] = (now - last) * 1000d;
                            last = now;
                        }
                        long calls = Median(draws), tris = Median(triangles), sets = Median(passes), shadows = Median(casters);
                        foreach (double ms in intervals)
                            output.WriteLine(FormattableString.Invariant(
                                $"{view.name},{round},{original},{ms:F5},{calls},{tris},{sets},{shadows}"));
                        Debug.Log($"Blocks {view.name} round={round} layers={CityFacadeTiles.Count} " +
                            $"houses={CityFacadeLod.BuildingDraws} blocks={CityFacadeLod.BlockDraws} " +
                            $"sources={CityFacadeLod.ReplacedDraws} courts={CityCourtyardLod.ActiveGroupCount}/{CityCourtyardLod.GroupCount} " +
                            $"street={cache?.StreetHits - street} stop={cache?.StopHits - stops} works={cache?.IndustrialHits - works} faces={cache?.PointFaceHits - point}");
                        if (round < 2) AreaCaptureFixture.CaptureCurrentCamera(camera, label, view.name + "-" + round, 1280, 720);
                    }
                }
            }
            finally
            {
                CityWindowShadowCache.DebugWindowsOnly = false;
                CityStreetDetail.DebugLocalDetail = false;
                CityStreetDetail.Invalidate();
                camera.transform.SetPositionAndRotation(pose.position, pose.rotation);
                city.Night.Atmosphere.RefreshStopShadows(camera, 1f, true);
                Time.timeScale = speed;
            }
            yield return null;
        }

        private static void VerifyCitySight(CityGameRoot city, Camera camera)
        {
            var wall = new CityWallOcclusion.Panel(Vector3.forward * 5f, Vector3.forward,
                Vector3.right, 5f, 2f, 2f, 1f);
            Assert.That(wall.Contains(Vector3.forward * 10f, Vector3.one), Is.True);
            Assert.That(wall.Contains(Vector3.forward * 4f, Vector3.one), Is.False, "In front");
            Assert.That(wall.Contains(new Vector3(3f, 0f, 10f), Vector3.one), Is.False, "Visible corner");
            Assert.That(wall.Contains(new Vector3(0f, 3f, 10f), Vector3.one), Is.False, "Above roof");
            var pier = new CityWallOcclusion.Panel(new Vector3(-3f, 0f, 5f), Vector3.forward,
                Vector3.right, 5f, 1f, 3f, 1f);
            Assert.That(pier.Contains(Vector3.forward * 10f, Vector3.one), Is.False, "Open passage");
            Assert.That(pier.Contains(new Vector3(-6f, 0f, 10f), Vector3.one), Is.True);

            CityStreetDetail.Refresh(camera);
            CityPedestrianPresentation.PrepareStreetCamera(camera);
            var fixtures = city.Night.Atmosphere;
            fixtures.RefreshImmediate();
            for (int i = 0; i < fixtures.LampAnchors.Count; i++)
            {
                Transform anchor = fixtures.LampAnchors[i];
                if (!anchor) continue;
                Light lamp = fixtures.GetLightForAnchor(i);
                Assert.That(lamp, Is.SameAs(fixtures.StreetLightPool[i]));
                Assert.That(Vector3.Distance(lamp.transform.position, anchor.position), Is.LessThan(.002f));
            }
            CityPedestrianPresentation.PrepareStreetCamera(null);
            CityStreetDetail.Restore();
            Assert.That(CityStreetDetail.HiddenCount, Is.Zero);
        }

        private static void VerifyStreetDetails(Camera camera)
        {
            // Exercise the live streamed objects after resume, outside the timed window.
            Vector3 eye = camera.transform.position;
            float fov = camera.fieldOfView;
            CityStreetDetail.Restore();
            try
            {
                var buildings = Object.FindObjectsByType<CityBuildingAssetRegistry>();
                var house = buildings.First(b => b.ColliderBounds.Count(box => box.min.y < .1f) > 1 &&
                    b.transform.parent.Find(CityBuildingPrototypeWorldBuilder.FoundationObjectName) != null);
                var footing = house.transform.parent.Find(CityBuildingPrototypeWorldBuilder.FoundationObjectName);
                Assert.That(footing.GetComponent<MeshFilter>().sharedMesh.GetIndexCount(0),
                    Is.EqualTo(36 * house.ColliderBounds.Count(box => box.min.y < .1f)));
                Assert.That(footing.GetComponent<Collider>(), Is.Null);
                Assert.That(house.TryGetRenderer(CityBuildingMeshRole.WindowFrame, out var frame), Is.True);
                Assert.That(house.TryGetRenderer(CityBuildingMeshRole.FacadePrimary, out var wall), Is.True);
                var rail = Object.FindObjectsByType<CityStreetDetail>()
                    .Select(site => site.GetComponent<MeshFilter>())
                    .First(filter => filter && filter.sharedMesh && filter.sharedMesh.name == "TerraceRail local batch");
                Mesh original = rail.sharedMesh;
                camera.fieldOfView = 60f;
                camera.transform.position = frame.bounds.center + Vector3.up * 250f;
                CityStreetDetail.Refresh(camera);
                Assert.That(frame.shadowCastingMode, Is.EqualTo(UnityEngine.Rendering.ShadowCastingMode.Off));
                var replacement = CityFacadeLod.ActiveReplacement(wall);
                var shadow = CityFacadeLod.ActiveReplacement(wall, shadows: true);
                Assert.That(wall.forceRenderingOff, Is.EqualTo(replacement && shadow));
                Assert.That(wall.shadowCastingMode, Is.EqualTo(shadow ?
                    UnityEngine.Rendering.ShadowCastingMode.Off : replacement ?
                    UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly : UnityEngine.Rendering.ShadowCastingMode.On));
                if (shadow)
                {
                    Assert.That(shadow.shadowCastingMode, Is.EqualTo(UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly));
                    Assert.That(shadow.staticShadowCaster, Is.True);
                    Assert.That(shadow.bounds.Contains(wall.bounds.center), Is.True);
                    Assert.That(shadow.renderingLayerMask, Is.EqualTo(wall.renderingLayerMask));
                    Assert.That(shadow.GetComponent<Collider>(), Is.Null);
                }
                if (replacement)
                {
                    Assert.That(replacement.shadowCastingMode, Is.EqualTo(UnityEngine.Rendering.ShadowCastingMode.Off));
                    Assert.That(replacement.bounds.Contains(wall.bounds.center), Is.True,
                        $"{replacement.name} {replacement.bounds} missed {wall.name} {wall.bounds}");
                    Assert.That(replacement.sharedMaterial.shader.name, Is.EqualTo(CityFacadeTiles.ShaderName));
                    Assert.That(replacement.sharedMaterial.shader.isSupported, Is.True);
                    Assert.That(replacement.sharedMaterial.FindPass("ForwardLit"), Is.GreaterThanOrEqualTo(0));
                }
                Assert.That(rail.sharedMesh.GetIndexCount(0), Is.InRange(3u, original.GetIndexCount(0) - 1u));
                Assert.That(rail.sharedMesh.bounds, Is.EqualTo(original.bounds));
                Assert.That(wall.staticShadowCaster, Is.True);
                if (CityFacadeTiles.Count > 0)
                {
                    Assert.That(CityFacadeTiles.Bytes + CitySurfaceLibrary.Manifest.estimated_gpu_bytes,
                        Is.LessThanOrEqualTo(CitySurfaceLibrary.Manifest.gpu_budget_bytes));
                    Assert.That(CityFacadeLod.ReplacedDraws, Is.GreaterThan(CityFacadeLod.BlockDraws));
                    Assert.That(CityFacadeLod.BlockDraws, Is.Positive);
                    Assert.That(CityFacadeLod.ShadowDraws, Is.Positive);
                    Assert.That(CityFacadeLod.SavedShadowDraws, Is.Positive);
                    Assert.That(CityFacadeLod.SavedShadowTriangles, Is.Positive);
                    Assert.That(CityFacadeTiles.Material.GetTexture("_FacadeAlbedoArray"), Is.TypeOf<Texture2DArray>());
                    Assert.That(CityFacadeTiles.Material.GetTexture("_FacadeResponseArray"), Is.TypeOf<Texture2DArray>());
                }
                if (CityCourtyardLod.GroupCount > 0)
                {
                    Assert.That(CityCourtyardLod.ActiveGroupCount, Is.Positive);
                    Assert.That(CityCourtyardLod.SavedTriangles, Is.GreaterThanOrEqualTo(0));
                    Assert.That(CityCourtyardLod.SavedDraws, Is.GreaterThanOrEqualTo(0));
                }
                Assert.That(frame.staticShadowCaster, Is.False);
                Assert.That(wall.motionVectorGenerationMode, Is.EqualTo(MotionVectorGenerationMode.Camera));
                var members = Object.FindObjectsByType<CityStreetDetail>().Where(x => x.InDistantSector).ToArray();
                Assert.That(members.Length, Is.GreaterThan(1));
                Assert.That(members.All(x => x.GetComponent<Renderer>().forceRenderingOff), Is.True);
                var member = members[0];
                camera.transform.position = member.GetComponent<Renderer>().bounds.center;
                CityStreetDetail.Refresh(camera);
                Assert.That(member.InDistantSector, Is.False);
                Assert.That(member.GetComponent<Renderer>().forceRenderingOff, Is.False);
                camera.transform.position = rail.GetComponent<Renderer>().bounds.center;
                CityStreetDetail.Refresh(camera);
                Assert.That(rail.sharedMesh, Is.SameAs(original));
                if (shadow)
                {
                    // At 19 m the original walls must render in colour while
                    // the shadow pass still uses the reduced per-lot shell.
                    camera.transform.position = shadow.bounds.center + Vector3.up * (shadow.bounds.extents.y + 19f);
                    CityStreetDetail.Refresh(camera);
                    Assert.That(CityFacadeLod.ActiveReplacement(wall), Is.Null);
                    Assert.That(CityFacadeLod.ActiveReplacement(wall, shadows: true), Is.SameAs(shadow));
                    Assert.That(wall.forceRenderingOff, Is.False);
                    Assert.That(wall.shadowCastingMode, Is.EqualTo(UnityEngine.Rendering.ShadowCastingMode.Off));
                }
                camera.transform.position = frame.bounds.center;
                CityStreetDetail.Refresh(camera);
                Assert.That(frame.shadowCastingMode, Is.EqualTo(UnityEngine.Rendering.ShadowCastingMode.On));
                camera.transform.position = wall.bounds.center;
                CityStreetDetail.Refresh(camera);
                Assert.That(CityFacadeLod.ActiveReplacement(wall), Is.Null);
                Assert.That(CityFacadeLod.ActiveReplacement(wall, shadows: true), Is.Null);
                Assert.That(wall.forceRenderingOff, Is.False);
                Assert.That(wall.shadowCastingMode, Is.EqualTo(UnityEngine.Rendering.ShadowCastingMode.On));
                CityStreetDetail.Restore();
                Assert.That(CityFacadeLod.ReplacedDraws, Is.Zero);
                Assert.That(CityFacadeLod.ShadowDraws, Is.Zero);
                Assert.That(CityCourtyardLod.ActiveGroupCount, Is.Zero);
                Assert.That(wall.forceRenderingOff, Is.False);
            }
            finally
            {
                camera.transform.position = eye;
                camera.fieldOfView = fov;
                CityStreetDetail.Refresh(camera);
            }
        }

        private static void VerifyRainGeometry()
        {
            // Start the second ray below the original surface. Its new hit
            // requires both live vertices and a conservative compression bound.
            var vertices = new[] { Vector3.zero, Vector3.forward, Vector3.right };
            var sand = new CityRainMesh(vertices, new[] { 0, 1, 2 }, CityBeachSandPlan.MaximumLooseDepth);
            var kinds = new[] { CityRainSurfaceKind.Soil, CityRainSurfaceKind.Metal };
            var ray = new Ray(new Vector3(.2f, 1f, .2f), Vector3.down);
            float limit = 2f;
            Assert.That(sand.Trace(ray, kinds, ref limit, out _, out _), Is.True);
            Assert.That(limit, Is.EqualTo(1f).Within(.0001f));
            for (int i = 0; i < vertices.Length; i++) vertices[i].y = -.08f;
            limit = 1f;
            var compressed = new Ray(new Vector3(.2f, -.03f, .2f), Vector3.down);
            Assert.That(sand.Trace(compressed, kinds, ref limit, out _, out _), Is.True);
            Assert.That(limit, Is.EqualTo(.05f).Within(.0001f));

            var mesh = new Mesh { name = "Rain material boundaries" };
            try
            {
                mesh.vertices = new[] { Vector3.zero, Vector3.forward, Vector3.right,
                    Vector3.up * .5f, Vector3.forward + Vector3.up * .5f,
                    Vector3.right + Vector3.up * .5f, Vector3.one - Vector3.up * .5f };
                mesh.subMeshCount = 2;
                mesh.SetTriangles(Enumerable.Repeat(new[] { 0, 1, 2 }, 33).SelectMany(t => t).ToArray(), 0);
                mesh.SetIndices(new[] { 3, 4, 6, 5 }, MeshTopology.Quads, 1);
                var shape = new CityRainMesh(mesh, 35);
                limit = 2f;
                Assert.That(shape.Trace(ray, kinds, ref limit, out int slot, out _), Is.True);
                Assert.That(slot, Is.EqualTo(1));
                Assert.That(limit, Is.EqualTo(.5f).Within(.0001f));
                kinds[1] = CityRainSurfaceKind.Ignore;
                limit = 2f;
                Assert.That(shape.Trace(ray, kinds, ref limit, out slot, out _), Is.True);
                Assert.That(slot, Is.Zero);
                Assert.That(limit, Is.EqualTo(1f).Within(.0001f));
            }
            finally { Object.DestroyImmediate(mesh); }
        }

        private static IEnumerator VerifyRainReadback()
        {
            // The far corner of the AABB is empty. Once both GPU buffers arrive
            // the probe must stop hitting that corner and still hit the face.
            var panel = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var mesh = new Mesh { name = "Rain readback triangle" };
            try
            {
                panel.GetComponent<Collider>().enabled = false;
                mesh.vertices = new[] { Vector3.zero, Vector3.forward, Vector3.right + Vector3.up };
                mesh.triangles = new[] { 0, 1, 2 };
                mesh.UploadMeshData(true);
                panel.GetComponent<MeshFilter>().sharedMesh = mesh;
                using var index = new CityRainSurfaceIndex();
                index.Rebuild(panel.transform, null);
                var corner = new Ray(new Vector3(.9f, 2f, .9f), Vector3.down);
                var face = new Ray(new Vector3(.2f, 2f, .2f), Vector3.down);
                index.BeginFrame();
                Assert.That(index.TraceStatic(corner, 3f, out _), Is.True);
                double deadline = Time.realtimeSinceStartupAsDouble + 5d;
                while (index.TraceStatic(corner, 3f, out _))
                {
                    Assert.That(Time.realtimeSinceStartupAsDouble, Is.LessThan(deadline), "Rain mesh readback stalled");
                    yield return null;
                    index.BeginFrame();
                }
                Assert.That(index.TraceStatic(face, 3f, out var hit), Is.True);
                Assert.That(hit.LocalPoint.y, Is.EqualTo(.2f).Within(.001f));
            }
            finally
            {
                Object.DestroyImmediate(panel);
                Object.DestroyImmediate(mesh);
            }
        }

        private static ProfilerRecorder Counter(string name) =>
            ProfilerRecorder.StartNew(ProfilerCategory.Render, name, 512);

        private static long Median(ProfilerRecorder recorder)
        {
            if (!recorder.Valid || recorder.Count == 0) return -1;
            var samples = recorder.ToArray();
            Array.Sort(samples, (a, b) => a.Value.CompareTo(b.Value));
            return samples[samples.Length / 2].Value;
        }

        private static void StageStreet(CityGameRoot city, Camera camera, string phase)
        {
            if (phase != "street-day" && GameSessionState.GameTimeOfDayMinutes < 22 * 60)
                GameSessionState.AdvanceGameTime((float)((22 * 60 - GameSessionState.GameTimeOfDayMinutes) /
                    GameTimeState.GameMinutesPerRealSecond));
            GameSessionState.TrySetDebugWeather(phase == "street-rain" ? WeatherKind.HeavyRain : WeatherKind.Clear);
            city.DayNight.ApplyCurrentTime(true);
            city.Weather.ApplyCurrentWeather(true);
            CityWetSurfaceRegistry.SetImmediate(city.Weather.CurrentSample.RainIntensity);
            var bar = city.Layout.BuildingLots.First(lot => lot.IsBar);
            var normal = new Vector3(bar.FrontageDirection.x, 0, bar.FrontageDirection.y).normalized;
            Vector3 point = bar.DoorPosition + normal * 6f + Vector3.Cross(Vector3.up, normal) * 2f;
            city.Player.Motor.Teleport(point);
            Vector3 eye = point + Vector3.up * 2.1f + normal * 2.5f;
            camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(bar.DoorPosition + Vector3.up * 1.4f - eye));
            camera.fieldOfView = 60f;
            Physics.SyncTransforms();
        }

        private static void StageWorkload(CityGameRoot city, CityPortController port, Camera camera,
            string phase, Vector3 idlePosition, Pose idleCamera, float idleFov)
        {
            double seconds = 0d;
            Vector3 observer = idlePosition, eye = idleCamera.position, aim = eye + idleCamera.rotation * Vector3.forward;
            if (phase == "port-near")
            {
                observer = port.Plan.ArrivalWorld;
                eye = observer + Vector3.up * 1.6f;
                aim = port.Plan.World(new Vector3(0, CityPortPlan.DeckHeight + 2f, -2f));
                seconds = city.Cannery.Cycle.StageStart(CityFishSupplyStage.LoadFish, 0) +
                    city.Cannery.Cycle.StageDuration(CityFishSupplyStage.LoadFish, 0) * .35d;
            }
            else if (phase == "cannery-near")
            {
                observer = city.Cannery.Plan.World(new Vector3(-1.1f,
                    CityCanneryPlan.FloorTop + PlayerFactory.GroundedRootOffset, 2f));
                eye = observer + Vector3.up * 1.6f;
                aim = city.Cannery.Plan.World(new Vector3(-4f, 1.4f, 0));
                seconds = city.Cannery.Cycle.ProductionStageStart(CityCanneryProductionStage.Fill) +
                    city.Cannery.Cycle.ProductionStageDuration(CityCanneryProductionStage.Fill) * .35d;
            }
            city.Player.Motor.Teleport(observer);
            Assert.That(CityFishSupplySession.TrySetDebugWorkingSeconds(seconds), Is.True);
            city.Cannery.ApplyAt(seconds);
            camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(aim - eye));
            camera.fieldOfView = phase == "city-idle" ? idleFov : 60f;
            Physics.SyncTransforms();
        }

        // Diagnostic toggles only. The live scene/sources and the other providers
        // remain intact; the saved settings/debug state are restored on failure.
        private static IEnumerator MeasureGpuProviders(Camera camera, string directory, string label,
            List<PhaseResult> rows)
        {
            SceneScreenSpaceReflectionFeature ssr = null;
            SceneCompositeRendererFeature composite = null;
            foreach (var item in Resources.FindObjectsOfTypeAll<SceneScreenSpaceReflectionFeature>())
                if (item.isActive) { ssr = item; break; }
            foreach (var item in Resources.FindObjectsOfTypeAll<SceneCompositeRendererFeature>())
                if (item.isActive) { composite = item; break; }
            bool oldTracing = ssr != null && ssr.DebugDisableTracing;
            bool oldVolume = GraphicsEffectsSettings.CleanVolumeEnabled;
            bool oldHalation = GraphicsEffectsSettings.CleanHalationEnabled;
            try
            {
                foreach (string provider in new[] { "ssr", "volume", "halation" })
                {
                    // An absent/disabled provider is not an optimization debt.
                    if (provider == "ssr" && (ssr == null || !GraphicsEffectsSettings.CleanReflectionsEnabled)) continue;
                    if (provider == "volume" && !oldVolume || provider == "halation" && !oldHalation) continue;
                    foreach (bool enabled in new[] { false, true })
                    {
                        if (provider == "ssr") ssr.DebugDisableTracing = !enabled;
                        if (provider == "volume") GraphicsEffectsSettings.CleanVolumeEnabled = enabled;
                        if (provider == "halation") GraphicsEffectsSettings.CleanHalationEnabled = enabled;
                        string phase = "gpu-" + provider + (enabled ? "-on" : "-off");
                        Assert.That(RuntimePerformanceCapture.StartCapture(new PerformanceCaptureOptions(
                            SceneIds.City, label + "/" + phase, .5d, 2d, 60d, 1280, 720),
                            Path.Combine(directory, phase), camera), Is.True);
                        double deadline = Time.realtimeSinceStartupAsDouble + 8d;
                        while (RuntimePerformanceCapture.IsRunning && Time.realtimeSinceStartupAsDouble < deadline) yield return null;
                        Assert.That(RuntimePerformanceCapture.IsRunning, Is.False);
                        PerformanceCaptureReport report = JsonUtility.FromJson<PerformanceCaptureReport>(
                            File.ReadAllText(RuntimePerformanceCapture.LastReportPath));
                        Assert.That(report.reason, Is.EqualTo("completed"));
                        Assert.That(report.resolutionMatched, Is.True);
                        bool applied = provider == "ssr" ? ssr.LastCameraReady && ssr.LastCameraEligible :
                            composite != null && (provider == "volume" ? composite.DebugCleanVolumeApplied : composite.DebugCleanHalationApplied);
                        rows.Add(new PhaseResult { phase = phase, providerApplied = applied, report = report });
                        if (provider == "ssr") ssr.DebugDisableTracing = oldTracing;
                        if (provider == "volume") GraphicsEffectsSettings.CleanVolumeEnabled = oldVolume;
                        if (provider == "halation") GraphicsEffectsSettings.CleanHalationEnabled = oldHalation;
                    }
                }
            }
            finally
            {
                if (ssr != null) ssr.DebugDisableTracing = oldTracing;
                GraphicsEffectsSettings.CleanVolumeEnabled = oldVolume;
                GraphicsEffectsSettings.CleanHalationEnabled = oldHalation;
            }
        }

        [UnityTearDown]
        public IEnumerator Cleanup()
        {
            RuntimePerformanceCapture.StopCapture();
            Scene city = SceneManager.GetSceneByName(SceneIds.City);
            if (city.IsValid() && city.isLoaded)
            {
                Scene blank = SceneManager.CreateScene("City Performance Audit Cleanup");
                SceneManager.SetActiveScene(blank);
                yield return SceneManager.UnloadSceneAsync(city);
            }
            RetroAudioService.Instance?.StopAll();
            MusicMix.ClearFadeOuts();
            GameSessionState.BeginNewGame();
            if (restoreTimeScaleAfterCleanup)
            {
                Time.timeScale = timeScaleBeforeTest;
                restoreTimeScaleAfterCleanup = false;
            }
        }

        private static OwnerSnapshot SnapshotOwners() => new OwnerSnapshot
        {
            managedBytes = GC.GetTotalMemory(false), nativeAllocatedBytes = Profiler.GetTotalAllocatedMemoryLong(),
            cityRoots = Object.FindObjectsByType<CityGameRoot>(FindObjectsInactive.Include).Length,
            generatedMeshOwners = Object.FindObjectsByType<RuntimeGeneratedMeshOwner>(FindObjectsInactive.Include).Length,
            materials = Resources.FindObjectsOfTypeAll<Material>().Length,
            meshes = Resources.FindObjectsOfTypeAll<Mesh>().Length,
            renderTextures = Resources.FindObjectsOfTypeAll<RenderTexture>().Length,
            audioClips = Resources.FindObjectsOfTypeAll<AudioClip>().Length
        };

        private static string Argument(string[] args, string key)
        {
            for (int index = 0; index < args.Length; index++)
            {
                if (args[index].StartsWith(key + "=", StringComparison.OrdinalIgnoreCase)) return args[index].Substring(key.Length + 1);
                if (string.Equals(args[index], key, StringComparison.OrdinalIgnoreCase)) return index + 1 < args.Length ? args[index + 1] : string.Empty;
            }
            return null;
        }

        private static int IntegerArgument(string[] args, string key, int fallback, int minimum, int maximum)
        {
            string value = Argument(args, key);
            if (value == null) return fallback;
            Assert.That(int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int result), Is.True, key);
            Assert.That(result, Is.InRange(minimum, maximum), key);
            return result;
        }

        private static string SafeName(string value)
        {
            foreach (char invalid in Path.GetInvalidFileNameChars()) value = value.Replace(invalid, '_');
            return value.Replace('/', '_').Replace('\\', '_');
        }

        [Serializable] private sealed class AuditSummary
        {
            public string label, workload, cpuTraceStatus;
            public string mode = "Enabled production camera renders to a fixed 1280x720 offscreen target. Normal live time and simulation; observer input disabled. Screen size and original pacing are recorded independently. Not a Windows player benchmark.";
            public string comparison = "Use identical revision-independent workload, seed, settings, backend and label-separated runs. A label alone does not establish comparable conditions or an optimization.";
            public string ownerLimit = "Optional direct City dormancy/resume cycles only; process-wide material/mesh/memory snapshots include Editor and caches. Not a full interior roundtrip or proof of no leaks.";
            public double sceneReadySeconds;
            public int dormancyCycles;
            public bool streamed;
            public OwnerSnapshot onArrival, beforeDormancy, afterDormancy;
            public PhaseResult[] phases;
            public PhaseResult[] gpuPairs;
        }
        [Serializable] private sealed class PhaseResult
        {
            public string phase, cpuTraceStatus;
            public bool providerApplied;
            public float rain;
            public long draws, triangles, shadowCasters, setPass;
            public PerformanceCaptureReport report;
        }
        [Serializable] private sealed class OwnerSnapshot
        {
            public long managedBytes, nativeAllocatedBytes;
            public int cityRoots, generatedMeshOwners, materials, meshes, renderTextures, audioClips;
        }

        private sealed class CpuTrace : IDisposable
        {
            private readonly Guid MetadataId = Guid.NewGuid();
            private readonly int[] metadata = new int[1];
            private readonly string directory;
            internal bool Running { get; private set; }
            internal string Status { get; private set; } = "unavailable_in_player";
#if UNITY_EDITOR
            private bool oldDriver, oldEnabled, oldEditor, oldDeep, oldCpu, oldBinary;
            private string oldLog;
#endif
            internal CpuTrace(string folder) { directory = folder; }
            internal bool Start()
            {
#if UNITY_EDITOR
                if (ProfilerDriver.enabled || Profiler.enabled || Profiler.enableBinaryLog) return false;
                Directory.CreateDirectory(directory);
                oldDriver = ProfilerDriver.enabled; oldEnabled = Profiler.enabled;
                oldEditor = ProfilerDriver.profileEditor; oldDeep = ProfilerDriver.deepProfiling;
                oldCpu = ProfilerDriver.IsAreaEnabled(ProfilerArea.CPU);
                oldBinary = Profiler.enableBinaryLog; oldLog = Profiler.logFile;
                Running = true;
                try
                {
                    ProfilerDriver.deepProfiling = false; ProfilerDriver.profileEditor = true;
                    ProfilerDriver.SetAreaEnabled(ProfilerArea.CPU, true);
                    Profiler.logFile = Path.Combine(directory, "CPU.raw"); Profiler.enableBinaryLog = true;
                    ProfilerDriver.enabled = true; Profiler.enabled = true;
                    Status = "recording";
                    return true;
                }
                catch { Dispose(); throw; }
#else
                return false;
#endif
            }
            internal void MarkFrame()
            {
                if (!Running) return;
                metadata[0] = Time.frameCount;
                Profiler.EmitFrameMetaData(MetadataId, 1, metadata);
            }
            public void Dispose()
            {
                if (!Running) return;
                Running = false;
#if UNITY_EDITOR
                try
                {
                    ProfilerDriver.enabled = false; Profiler.enabled = false;
                    Profiler.enableBinaryLog = false; Profiler.logFile = string.Empty;
                    try { ExportScopes(); }
                    catch (Exception exception)
                    {
                        // A profiler-history limitation cannot invalidate the
                        // completed unprofiled windows or remove the raw trace.
                        Status = "timeline_export_unavailable: " + exception.GetType().Name + ": " + exception.Message;
                        try { File.WriteAllText(Path.Combine(directory, "Interpretation.txt"), Status); }
                        catch (IOException) { }
                        catch (UnauthorizedAccessException) { }
                    }
                }
                finally
                {
                    ProfilerDriver.deepProfiling = oldDeep; ProfilerDriver.profileEditor = oldEditor;
                    ProfilerDriver.SetAreaEnabled(ProfilerArea.CPU, oldCpu);
                    Profiler.logFile = oldLog; Profiler.enableBinaryLog = oldBinary;
                    ProfilerDriver.enabled = oldDriver; Profiler.enabled = oldEnabled;
                }
#endif
            }
#if UNITY_EDITOR
            private void ExportScopes()
            {
                const int maxFrames = 120, maxRows = 180000;
                int rows = 0, marked = 0;
                using var writer = new StreamWriter(Path.Combine(directory, "Scopes.csv"));
                writer.WriteLine("profiler_frame,unity_frame,thread,inclusive_ms,name,parent_scope,bytes");
                int last = ProfilerDriver.lastFrameIndex;
                int first = Math.Max(ProfilerDriver.firstFrameIndex, last - maxFrames + 1);
                for (int frame = first; frame <= last && rows < maxRows; frame++)
                {
                    int unityFrame;
                    using (var main = ProfilerDriver.GetRawFrameDataView(frame, 0))
                    {
                        if (!main.valid) continue;
                        var mark = main.GetFrameMetaData<int>(MetadataId, 1);
                        if (!mark.IsCreated || mark.Length == 0) continue;
                        unityFrame = mark[0]; marked++;
                    }
                    for (int thread = 0; thread < 32 && rows < maxRows; thread++)
                    {
                        using var data = ProfilerDriver.GetRawFrameDataView(frame, thread);
                        if (!data.valid) break;
                        if (data.threadName != "Main Thread" && data.threadName != "Render Thread") continue;
                        var parents = new Stack<(int sample, int end)>();
                        for (int sample = 0; sample < data.sampleCount && rows < maxRows; sample++)
                        {
                            while (parents.Count > 0 && sample > parents.Peek().end) parents.Pop();
                            string name = data.GetSampleName(sample);
                            double duration = data.GetSampleTimeMs(sample);
                            if (name == "GC.Alloc" || duration >= .015d)
                            {
                                string parent = parents.Count > 0 ? data.GetSampleName(parents.Peek().sample) : string.Empty;
                                long bytes = name == "GC.Alloc" && data.GetSampleMetadataCount(sample) > 0
                                    ? data.GetSampleMetadataAsLong(sample, 0) : 0;
                                writer.WriteLine(FormattableString.Invariant($"{frame},{unityFrame},{Csv(data.threadName)},{duration:F6},{Csv(name)},{Csv(parent)},{bytes}"));
                                rows++;
                            }
                            int children = data.GetSampleChildrenCountRecursive(sample);
                            if (children > 0) parents.Push((sample, sample + children));
                        }
                    }
                }
                Status = "marked_frames=" + marked + ";rows=" + rows + ";row_cap=" + maxRows +
                    ";GC.Alloc parents are profiler scope attribution, not managed callstacks; raw trace includes profiling overhead";
                File.WriteAllText(Path.Combine(directory, "Interpretation.txt"), Status);
            }
            private static string Csv(string value) => "\"" + value.Replace("\"", "\"\"") + "\"";
#endif
        }
    }
}
