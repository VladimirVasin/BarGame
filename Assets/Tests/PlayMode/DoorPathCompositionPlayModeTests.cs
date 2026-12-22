using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Profiling;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace BarPromenade.Tests.PlayMode
{
    /// <summary>
    /// A door into the City used to pay the whole city build inside one
    /// frozen frame after the door sequence, because only area travel
    /// pumped a registered composition. What has to hold here is the door
    /// path's own staging: the City registers from its Awake while the
    /// black is still up, is built over several frames with the transition
    /// guard held, and the door scene's camera does not outlive the load.
    /// </summary>
    public sealed class DoorPathCompositionPlayModeTests
    {
        private const float DeadlineSeconds = 120f;

        [UnityTearDown]
        public IEnumerator Cleanup()
        {
            float deadline = Time.realtimeSinceStartup + DeadlineSeconds;
            while ((SceneTransitionService.IsTransitioning || AreaTravelService.IsTraveling) &&
                   Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(SceneTransitionService.IsTransitioning || AreaTravelService.IsTraveling, Is.False);
            Scene blank = SceneManager.CreateScene("Door Path Composition Cleanup");
            SceneManager.SetActiveScene(blank);
            Scene city = SceneManager.GetSceneByName(SceneIds.City);
            if (city.isLoaded) yield return SceneManager.UnloadSceneAsync(city);
            for (int i = SceneManager.sceneCount - 1; i >= 0; i--)
            {
                Scene scene = SceneManager.GetSceneAt(i);
                if (scene.isLoaded && scene != blank && (AreaSceneCatalog.TryGetArea(scene.name, out _) ||
                    scene.name == SceneIds.AreaLoading || scene.name == SceneIds.BarInterior ||
                    scene.name == SceneIds.DoorTransition || scene.name == SceneIds.MainMenu ||
                    scene.name == SceneIds.StairwellInterior || scene.name == SceneIds.CityRidge))
                    yield return SceneManager.UnloadSceneAsync(scene);
            }
            // Voices that outlive the city (pooled effects, a detached music
            // tail) would play into the next test's listener-less scene and
            // trip its log assertions.
            foreach (AudioSource source in Object.FindObjectsByType<AudioSource>(
                         FindObjectsInactive.Include))
            {
                if (source != null) source.Stop();
            }
            MusicMix.ClearFadeOuts();
            GameSessionState.BeginNewGame();
        }

        [UnityTest]
        public IEnumerator RidgeStart_KeepsThePhysicalCliffAtTheReportedEdge()
        {
            yield return SceneManager.LoadSceneAsync(SceneIds.MainMenu, LoadSceneMode.Single);
            var blueprint = CityBlueprintCatalog.Default;
            var settings = CityGenerationSettings.Default;
            int seed = GameSessionState.DefaultCitySeed;
            CityLayoutCache.PrimeCityPlans(blueprint, settings, seed, nameof(RidgeStart_KeepsThePhysicalCliffAtTheReportedEdge));
            var plans = CityLayoutCache.WaitForPrimedPlans(blueprint, settings, seed);
            yield return WaitForStreaming(() => plans == null || plans.IsCompleted, "menu plans ready");
            CityLayoutCache.GetOrGenerate(blueprint, settings, seed);
            Assert.That(NewGameStartService.TryStart(NewGameLocation.Ridge, 4 * 60 + 40), Is.True);
            Assert.That(GameSessionState.TrySetDebugWeather(WeatherKind.HeavyRain), Is.True);
            yield return WaitForDoorDestination(SceneIds.City);
            var city = Object.FindAnyObjectByType<CityGameRoot>();
            Assert.That(city.RidgeDistrictReady, Is.True);
            Assert.That(city.LowerDistrictReady, Is.False);
            var boundary = city.World.MountainBoundaryRoot;
            Assert.That(boundary, Is.Not.Null, "A Ridge-only arrival must build the physical mountains.");
            Assert.That(boundary.scene.name, Is.EqualTo(SceneIds.CityRidge));
            const string rimId = "mountain-south-east-outer-rim";
            var hero = city.Player;
            hero.Motor.SetInputEnabled(false);
            hero.Motor.Teleport(new Vector3(57.9f, 40.6f, -373.7f));
            hero.GameObject.transform.rotation = Quaternion.LookRotation(Vector3.left);
            Physics.SyncTransforms();
            var camera = city.Camera;
            var follow = camera.GetComponent<PlayerCameraFollow>();
            follow.SetOrbitInputEnabled(false);
            follow.Snap();
            follow.RotateYaw(Mathf.DeltaAngle(camera.transform.eulerAngles.y, 90f));
            follow.RotatePitch(-follow.CurrentOrbitPitch);
            follow.Snap();
            for (int frame = 0; frame < 8; frame++) yield return null;
            Assert.That(city.LowerDistrictReady, Is.False);
            Assert.That(RenderSettings.fog && city.Night.FogField.Particles.particleCount > 0, Is.True);
            Assert.That(city.Rain.Intensity, Is.GreaterThan(.5f));
            var faces = Object.FindObjectsByType<MeshRenderer>()
                .Where(face => face.name.StartsWith(rimId, System.StringComparison.Ordinal)).ToArray();
            Assert.That(faces, Is.Not.Empty);

            using (GameTimeScaleRuntime.AcquirePause())
            {
                foreach (var (name, yaw, horizontal) in new[] {
                    ("streamed-rim-east", 90f, .82f), ("streamed-rim-south", 180f, .75f) })
                {
                    follow.RotateYaw(Mathf.DeltaAngle(camera.transform.eulerAngles.y, yaw));
                    follow.Snap();
                    if (SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null)
                        AreaCaptureFixture.CaptureCurrentCamera(camera, SceneIds.City, name);
                    var ray = camera.ViewportPointToRay(new Vector3(horizontal, .5f));
                    Assert.That(Physics.Raycast(ray, out var hit, 35f, Physics.DefaultRaycastLayers,
                        QueryTriggerInteraction.Ignore) &&
                        hit.collider.name.StartsWith(rimId, System.StringComparison.Ordinal), Is.True,
                        $"{name}: expected the rock in the shoulder camera, hit {hit.collider}.");
                    if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) continue;
                    try
                    {
                        foreach (var face in faces) face.forceRenderingOff = true;
                        AreaCaptureFixture.CaptureCurrentCamera(camera, SceneIds.City, name + "-hidden");
                    }
                    finally { foreach (var face in faces) face.forceRenderingOff = false; }
                    Assert.That(AreaCaptureFixture.RimDifference(name, name + "-hidden", horizontal),
                        Is.GreaterThan(8f), name + ": the cliff must remain distinguishable in predawn rain.");
                }
            }
        }

        [UnityTest]
        public IEnumerator DebugCity_StreamsTheWaterfrontAheadOfTheCamera()
        {
            CityLayoutCache.Reset();
            yield return SceneManager.LoadSceneAsync(SceneIds.MainMenu, LoadSceneMode.Single);
            var menu = Object.FindAnyObjectByType<StartMenuRoot>();
            Assert.That(menu.OpenDebugMenu(), Is.True);
            Assert.That(menu.ConfirmSelection(), Is.True);
            Assert.That(menu.ConfirmSelection(), Is.True);
            Assert.That(menu.SelectLocation(NewGameLocation.City), Is.True);

            double started = Time.realtimeSinceStartupAsDouble;
            Assert.That(menu.ConfirmSelection(), Is.True);
            yield return WaitForDoorDestination(SceneIds.City);
            TestContext.WriteLine($"Debug City confirmation to control: {Time.realtimeSinceStartupAsDouble - started:F2} s");
            var city = Object.FindAnyObjectByType<CityGameRoot>();
            var hero = city.Player.GameObject;
            Assert.That(city.PendingLowerTerrain, Is.Positive, "Far ground should still await its first visit.");
            Assert.That(city.World.Supermarket, Is.Not.Null);
            Assert.That(Vector3.Distance(hero.transform.position, city.World.Supermarket.ReturnPosition), Is.LessThan(.5f));
            var lower = city.World;
            var river = lower.RiverRoot;
            Assert.That(river, Is.Not.Null);
            var water = river.transform.Find("Flowing Water").GetComponentsInChildren<Renderer>();
            Assert.That(water, Is.Not.Empty);
            var structures = river.transform.Find("River Bridges");
            Assert.That(structures.childCount, Is.EqualTo(city.Layout.River.Bridges.Count));
            CaptureStreamingFrame(city, "debug-city-starter");

            Vector3 atShop = hero.transform.position;
            var park = city.Layout.Park;
            var gate = park.Gates.OrderBy(candidate => (candidate.Center - atShop).sqrMagnitude).First();
            Vector3 inward = gate.OutwardNormal;
            Vector3 verge = gate.Center + inward * 9f;
            Vector3 lawn = verge + Vector3.Cross(Vector3.up, inward) * (gate.Width * .5f + 2f);
            Assert.That(city.World.ParkRoot, Is.Not.Null);
            Assert.That(city.World.ParkRoot.transform.Find("Imported Park Tree Canopies"), Is.Not.Null);
            Assert.That(CityTerrainSurfacePlan.TrySampleGroundTop(city.Layout, new Vector2(lawn.x, lawn.z),
                out float lawnTop, out var surface), Is.True);
            Assert.That(surface.Kind, Is.EqualTo(CitySurfaceKind.ParkGround));
            lawn.y = lawnTop;
            AssertGrassSupport();

            var night = city.Night;
            var anchor = night.LampAnchors.OrderBy(candidate => (candidate.position - gate.Center).sqrMagnitude).First();
            Vector3 lampPosition = anchor.position;
            Light lamp = FindLamp();
            float rated = lamp.intensity / GameTimeDayNightRules.FixtureFactor(city.DayNight.CurrentSample.NightFactor);
            Assert.That(rated, Is.GreaterThan(0f));
            Vector3 street = city.Layout.Nodes.Select(city.Layout.GetNodeWorldPosition)
                .First(point => Mathf.Abs(point.x - atShop.x) is > 36f and < 85f &&
                    Mathf.Abs(point.z - atShop.z) < 65f && FindStreet(point, out _));
            Assert.That(FindStreet(street, out float before), Is.True);
            city.Player.Motor.Teleport(new Vector3(street.x, before + PlayerFactory.GroundedRootOffset, street.z));
            yield return null;
            Assert.That(FindStreet(street, out float whileBuilding), Is.True);
            Assert.That(whileBuilding, Is.EqualTo(before).Within(.015f));
            var motor = city.Player.Motor;
            var capsule = hero.GetComponent<CharacterController>();
            motor.enabled = false;
            Vector3 approach = gate.Center - inward * 2f;
            motor.Teleport(approach + Vector3.up * 1.5f);
            capsule.Move(Vector3.down * 3f);
            WalkTo(verge);
            WalkTo(lawn);
            yield return null;
            CheckLamp();
            AssertGrassSupport();
            Assert.That(capsule.Move(Vector3.down * .3f).HasFlag(CollisionFlags.Below), Is.True);
            Assert.That(hero.transform.position.y, Is.EqualTo(lawnTop + capsule.skinWidth).Within(.12f));
            var bridge = city.Layout.River.Bridges.Where(b => b.Definition.Role == CityBridgeRole.Road)
                .OrderBy(b => (b.SpanBounds.center - new Vector2(atShop.x, atShop.z)).sqrMagnitude).First();
            Rect span = bridge.SpanBounds;
            Vector3 nearBank = new Vector3(span.xMax + 3f, bridge.EastY, span.center.y);
            Vector3 farBank = new Vector3(span.xMin - 3f, bridge.WestY, span.center.y);
            var camera = city.Camera;
            var follow = camera.GetComponent<PlayerCameraFollow>();
            follow.enabled = false;
            camera.transform.position = nearBank + Vector3.right * 20f + Vector3.up * 1.7f;
            camera.transform.LookAt(farBank + Vector3.up);
            yield return null;
            AssertRiverView("bridge-approach");
            motor.Teleport(nearBank + Vector3.up * 1.2f);
            capsule.Move(Vector3.down * 2f);
            var promenade = city.Layout.River.Promenades.First(p => !p.WestBank);
            Rect quay = city.Layout.River.GetPromenadeSurfaceBounds(promenade);
            float quayZ = Mathf.MoveTowards(span.center.y, quay.center.y, 16f);
            camera.transform.position = new Vector3(quay.center.x, promenade.SampleTop(quayZ) + 1.7f, quayZ);
            camera.transform.LookAt(farBank + Vector3.up);
            yield return null;
            Assert.That(city.World, Is.SameAs(lower));
            Assert.That(water.Any(w => w.enabled && w.gameObject.activeInHierarchy &&
                GeometryUtility.TestPlanesAABB(GeometryUtility.CalculateFrustumPlanes(camera), w.bounds)), Is.True);
            AssertRiverView("quay-across");
            camera.transform.LookAt(new Vector3(quay.center.x, camera.transform.position.y,
                quayZ + Mathf.Sign(quay.center.y - quayZ) * 30f));
            AssertRiverView("quay-along");
            camera.transform.Rotate(Vector3.up, 180f, Space.World);
            AssertRiverView("quay-turn");
            camera.transform.LookAt(farBank + Vector3.up * 1.5f);
            yield return null;
            float peakFrame = 0f;
            int pendingAtShop = city.PendingLowerTerrain;
            for (int leg = 0; leg < 2; leg++)
            {
                Vector3 target = leg == 0 ? farBank : nearBank;
                float sign = leg == 0 ? -1f : 1f;
                int steps = Mathf.CeilToInt(Mathf.Abs(hero.transform.position.x - target.x) / .20f);
                for (int step = 0; step < steps; step++)
                {
                    capsule.Move(new Vector3(sign * .20f, -.08f, 0f));
                    Assert.That(hero.transform.position.y, Is.GreaterThan(Mathf.Min(bridge.WestY, bridge.EastY) - .65f));
                    if (step % 4 != 0) continue;
                    camera.transform.position = hero.transform.position + Vector3.up * 1.7f + Vector3.forward * 2f;
                    float frame = Time.realtimeSinceStartup;
                    yield return null;
                    peakFrame = Mathf.Max(peakFrame, Time.realtimeSinceStartup - frame);
                    Assert.That(city.World.RiverRoot, Is.SameAs(river));
                    CheckLamp();
                }
                Assert.That(Mathf.Abs(hero.transform.position.x - target.x), Is.LessThan(.65f), "Bridge crossing");
            }
            TestContext.WriteLine($"Bridge out and back peak rendered frame {peakFrame * 1000f:F1} ms; remaining terrain {city.PendingLowerTerrain} after {pendingAtShop} at the quay.");
            follow.enabled = true;
            motor.enabled = true;
            Assert.That(city.Player.GameObject, Is.SameAs(hero));
            Assert.That(Object.FindAnyObjectByType<CityPortController>(), Is.Not.Null);
            Assert.That(FindStreet(street, out float after), Is.True);
            Assert.That(after, Is.EqualTo(before).Within(.015f));
            CaptureStreamingFrame(city, "debug-city-extended");

            void AssertRiverView(string label)
            {
                // The far landing and both ramps already support the hero while standing on the near bank.
                for (float x = span.xMin - 3f; x <= span.xMax + 3f; x += .5f)
                {
                    float surfaceY = Mathf.Lerp(bridge.WestY, bridge.EastY, Mathf.InverseLerp(span.xMin, span.xMax, x));
                    Assert.That(Physics.RaycastAll(new Vector3(x, surfaceY + 1f, span.center.y), Vector3.down, 2f)
                        .Any(hit => !hit.collider.isTrigger && hit.collider is MeshCollider &&
                            hit.collider.GetComponent<MeshRenderer>()?.enabled == true), Is.True, $"Bridge floor at {x}");
                }
                if (System.Environment.GetEnvironmentVariable("BAR_PROMENADE_CAPTURE_CITY_STREAM") == "1" &&
                    SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null)
                    AreaCaptureFixture.CaptureCurrentCamera(camera, "CityDistrictStreaming", label);
            }

            void WalkTo(Vector3 target)
            {
                Vector3 start = hero.transform.position;
                Vector3 delta = Vector3.ProjectOnPlane(target - start, Vector3.up);
                int steps = Mathf.CeilToInt(delta.magnitude / .15f);
                for (int step = 0; step < steps; step++)
                {
                    capsule.Move(delta / steps + Vector3.down * .09f);
                    Assert.That(hero.transform.position.y, Is.GreaterThan(lawnTop - 1f), "Lost park support");
                }
                Assert.That(Vector3.ProjectOnPlane(hero.transform.position - target, Vector3.up).magnitude,
                    Is.LessThan(.45f), "Could not walk through the park gate to the lawn");
            }

            void AssertGrassSupport()
            {
                Assert.That(Physics.RaycastAll(lawn + Vector3.up, Vector3.down, 2f).Any(hit =>
                    Mathf.Abs(hit.point.y - lawnTop) < .06f &&
                    hit.collider is MeshCollider mesh && mesh.GetComponent<MeshRenderer>()?.enabled == true &&
                    mesh.sharedMesh == mesh.GetComponent<MeshFilter>().sharedMesh &&
                    mesh.GetComponent<FootstepGround>()?.ResolveKind(hit.triangleIndex) == FootstepGroundKind.Grass),
                    Is.True, $"Missing rendered, collidable lawn at {lawn}");
            }

            Light FindLamp()
            {
                int index = Enumerable.Range(0, city.Night.LampAnchors.Count).Single(i =>
                    (city.Night.LampAnchors[i].position - lampPosition).sqrMagnitude < .0001f);
                return city.Night.Atmosphere.GetLightForAnchor(index);
            }

            void CheckLamp()
            {
                if (night != city.Night) { night = city.Night; lamp = FindLamp(); }
                if (!lamp || !lamp.isActiveAndEnabled || Mathf.Abs(lamp.intensity -
                    rated * GameTimeDayNightRules.FixtureFactor(city.DayNight.CurrentSample.NightFactor)) > .02f)
                    Assert.Fail($"Park gate lamp changed at {lampPosition} during streaming.");
            }

            static bool FindStreet(Vector3 point, out float top)
            {
                foreach (var hit in Physics.RaycastAll(point + Vector3.up * .7f, Vector3.down, 1.5f))
                    if (hit.collider.GetComponent<CityTrafficRoadSurface>() != null)
                    {
                        top = hit.point.y;
                        return true;
                    }
                top = 0f;
                return false;
            }
        }

        [UnityTest]
        public IEnumerator BankScenes_KeepTheSameHeroAndBusAcrossDistricts()
        {
            yield return SceneManager.LoadSceneAsync(SceneIds.MainMenu, LoadSceneMode.Single);
            Assert.That(NewGameStartService.TryStart(NewGameLocation.Ridge, 12 * 60), Is.True);
            yield return WaitForDoorDestination(SceneIds.City);
            var city = Object.FindAnyObjectByType<CityGameRoot>();
            Assert.That(city.RidgeDistrictReady, Is.True);
            Assert.That(city.LowerDistrictReady, Is.False);
            Vector3 homeDock = city.World.PlayerHome.ReturnPosition;
            Scene homeBank = city.ReadyBankSceneAt(homeDock);
            Assert.That(homeBank.isLoaded, Is.True);
            Assert.That(city.World.PlayerHome.gameObject.scene, Is.EqualTo(homeBank));
            AssertBankGeometry(homeBank, "Terraced ground and courts");

            Scene ridge = SceneManager.GetSceneByName(SceneIds.CityRidge);
            CityBusDirector bus = city.BusVehicles.First(vehicle => vehicle.LineIndex == 2);
            yield return RideFromRidgeIntoCity(city, bus, ridge, homeDock, independentAscent: true);
            Assert.That(homeBank.isLoaded, Is.False);
            yield return WaitForStreaming(() => city.ReadyBankSceneAt(homeDock).isLoaded, "return to the Ridge bank");
            Assert.That(city.ReadyBankSceneAt(homeDock), Is.Not.EqualTo(homeBank));
        }

        [UnityTest]
        public IEnumerator MenuWarmup_ReusesSharedPlansAtTheStreetDoor()
        {
            CityLayoutCache.Reset();
            yield return SceneManager.LoadSceneAsync(SceneIds.MainMenu, LoadSceneMode.Single);
            StartMenuRoot menu = Object.FindAnyObjectByType<StartMenuRoot>();
            Assert.That(menu, Is.Not.Null);
            float menuStarted = Time.realtimeSinceStartup;
            float deadline = menuStarted + DeadlineSeconds;
            while (!CityLayoutCache.HasPendingCityPlans && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.That(CityLayoutCache.HasPendingCityPlans, Is.True);

            CityBlueprint blueprint = CityBlueprintCatalog.Default;
            CityGenerationSettings settings = CityGenerationSettings.Default;
            int seed = GameSessionState.DefaultCitySeed;
            var plans = CityLayoutCache.WaitForPrimedPlans(blueprint, settings, seed);
            while (plans != null && !plans.IsCompleted && Time.realtimeSinceStartup < deadline)
            {
                Assert.That(GameSessionState.IsGameTimeRunning, Is.False);
                Assert.That(SceneTransitionService.IsTransitioning, Is.False);
                Assert.That(AreaAssetWarmup.InFlightCount, Is.LessThanOrEqualTo(1));
                yield return null;
            }
            Assert.That(plans == null || plans.IsCompleted, Is.True);
            Assert.That(Object.FindAnyObjectByType<CityGameRoot>(), Is.Null);
            CityLayout prepared = CityLayoutCache.GetLayoutForBarSelection(blueprint, settings, seed);
            Assert.That(CityLayoutCache.GetOrGenerate(blueprint, settings, seed), Is.SameAs(prepared));
            Assert.That(CityWorldPlans.IsMemoised(prepared), Is.True);
            TestContext.WriteLine($"Menu plans ready in {Time.realtimeSinceStartup - menuStarted:F2}s.");

            Assert.That(menu.OpenDebugMenu(), Is.True);
            Assert.That(menu.ConfirmSelection(), Is.True);
            Assert.That(menu.ConfirmSelection(), Is.True);
            Assert.That(menu.SelectLocation(NewGameLocation.Stairwell), Is.True);
            Assert.That(menu.ConfirmSelection(), Is.True);
            yield return WaitForDoorDestination(SceneIds.StairwellInterior);

            float departed = Time.realtimeSinceStartup;
            Assert.That(SceneTransitionService.RequestDoorLoad(
                SceneIds.City, DoorTransitionDirection.ExitBuilding), Is.True);
            GameSessionState.PrepareHomeReturn();
            yield return WaitForDoorDestination(SceneIds.City);
            CityGameRoot city = Object.FindAnyObjectByType<CityGameRoot>();
            Assert.That(city, Is.Not.Null);
            Assert.That(city.IsInitialized, Is.True);
            Assert.That(city.Layout, Is.SameAs(prepared));
            Scene ridge = SceneManager.GetSceneByName(SceneIds.CityRidge);
            Assert.That(ridge.isLoaded, Is.True);
            Assert.That(ridge.path, Does.EndWith("/CityRidge.unity"));
            Assert.That(city.World.RidgeRoot.scene, Is.EqualTo(ridge));
            Assert.That(city.Player.GameObject.scene, Is.EqualTo(city.Scene));
            Assert.That(city.RidgeDistrictReady, Is.True);
            Assert.That(city.LowerDistrictReady, Is.False, "The first street door must only generate the Ridge.");
            Assert.That(Object.FindAnyObjectByType<CityPortController>(), Is.Null);
            TestContext.WriteLine($"First street door to City ready in {Time.realtimeSinceStartup - departed:F2}s.");
            ReportMemory("First street");

            Vector3 homeDock = city.World.PlayerHome.ReturnPosition;
            Scene homeBank = city.ReadyBankSceneAt(homeDock);
            Assert.That(homeBank.isLoaded, Is.True);
            Assert.That(homeBank, Is.Not.EqualTo(ridge));
            Assert.That(city.World.PlayerHome.gameObject.scene, Is.EqualTo(homeBank));
            GameObject bankRoot = homeBank.GetRootGameObjects().Single();
            Assert.That(bankRoot.activeInHierarchy, Is.True);
            CityBusDirector hillsideBus = city.BusVehicles.First(bus => bus.LineIndex == 2);
            GameSessionState.EnterHome();
            GameSessionState.PrepareStairwellArrival(StairwellArrivalKind.StreetDoor);
            Assert.That(SceneTransitionService.RequestDoorLoad(
                SceneIds.StairwellInterior, DoorTransitionDirection.EnterBuilding), Is.True);
            yield return WaitForDoorDestination(SceneIds.StairwellInterior);
            Assert.That(city.IsDormant, Is.True);
            Assert.That(ridge.isLoaded, Is.True);
            Assert.That(city.World.RidgeRoot.activeInHierarchy, Is.False);
            Assert.That(bankRoot.activeInHierarchy, Is.False);

            GameSessionState.PrepareHomeReturn();
            Assert.That(SceneTransitionService.RequestDoorLoad(
                SceneIds.City, DoorTransitionDirection.ExitBuilding), Is.True);
            yield return WaitForDoorDestination(SceneIds.City);
            Assert.That(city.IsDormant, Is.False);
            Assert.That(city.World.RidgeRoot.scene, Is.EqualTo(ridge));
            Assert.That(city.World.RidgeRoot.activeInHierarchy, Is.True);
            Assert.That(city.ReadyBankSceneAt(homeDock), Is.EqualTo(homeBank));
            Assert.That(bankRoot.activeInHierarchy, Is.True);
            CollectionAssert.Contains(city.BusVehicles, hillsideBus);
            Assert.That(Vector3.Distance(city.Player.GameObject.transform.position, homeDock), Is.LessThan(.5f));
            yield return RideFromRidgeIntoCity(city, hillsideBus, ridge, homeDock);
            Assert.That(homeBank.isLoaded, Is.False, "Evicting the Ridge also unloads its original bank scene.");
            yield return WaitForStreaming(() => city.ReadyBankSceneAt(homeDock).isLoaded, "Ridge bank after returning");
        }

        private static IEnumerator RideFromRidgeIntoCity(CityGameRoot city, CityBusDirector bus,
            Scene firstRidgeScene, Vector3 homeDock, bool independentAscent = false)
        {
            CityBusStopDescriptor stop = bus.Plan.Stops.Last();
            PlayerRuntime hero = city.Player;
            var districtPlan = new CityDistrictStreamingPlan(city.Layout);
            Assert.That(districtPlan.IsRidge(stop.ShelterPosition), Is.True);
            Vector3 pavement = CityBusStopWaitPlanner.StandingPosition(bus.Plan, stop, city.Layout);
            Assert.That(districtPlan.SignedDistance(pavement), Is.InRange(-CityDistrictStreamingPlan.PreloadDistance, -5f));
            hero.Motor.Teleport(pavement + Vector3.up * PlayerFactory.GroundedRootOffset);
            Physics.SyncTransforms();
            yield return WaitForStreaming(() => city.LowerDistrictReady, "approach from the Ridge");
            ReportStreamStage(city);
            Assert.That(firstRidgeScene.isLoaded, Is.True);
            Assert.That(Object.FindAnyObjectByType<CityPortController>(), Is.Not.Null);
            Vector3 west = city.Layout.GetNodeWorldPosition(new Vector2Int(1, 0));
            yield return WaitForStreaming(() => city.ReadyBankSceneAt(west).isLoaded, "City west bank geometry");
            AssertBankGeometry(city.ReadyBankSceneAt(west), "Ground sector ");

            foreach (var service in city.BusVehicles)
            {
                service.enabled = false;
                service.Actor.ReleasePresentation(service.transform);
            }

            var actor = bus.Actor;
            var ride = city.BusRides[city.BusVehicles.ToList().IndexOf(bus)];
            yield return BoardAtStop(city, bus, ride, stop);

            Transform seat = ride.ActivePlan.SeatAnchor;
            float before = bus.DistanceAlongLoop;
            for (int frame = 0; frame < 1600 && districtPlan.IsRidge(actor.Position); frame++)
            {
                bus.Advance(.12f);
                yield return null;
                Assert.That(ride.ActivePlan.SeatAnchor, Is.SameAs(seat));
                Assert.That(ride.IsPassengerAboard, Is.True);
            }
            Assert.That(districtPlan.IsRidge(actor.Position), Is.False, "Line 03 crossed into the lower city.");
            Assert.That(bus.DistanceAlongLoop, Is.Not.EqualTo(before));
            Assert.That(city.Player.GameObject, Is.SameAs(hero.GameObject));
            Assert.That(city.BusVehicles, Does.Contain(bus));
            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(SceneIds.City));
            AssertPhysicalStreet(actor.Position);
            CaptureStreamingFrame(city, "line-03-lower");

            if (independentAscent)
            {
                // Some layouts have their transfer stops on the slope itself.
                // Keep the occupied vehicle and exercise the actual west approach
                // independently of traffic timing on the rest of the circuit.
                int approachIndex = bus.Plan.OrderedLinkIndices.First(index =>
                {
                    var samples = bus.Plan.Links[index].Samples;
                    return !districtPlan.IsRidge(samples[0].Position) &&
                        districtPlan.IsRidge(samples[samples.Count - 1].Position);
                });
                var approach = bus.Plan.Links[approachIndex].Samples;
                float seam = approach.First(sample => districtPlan.IsRidge(sample.Position)).Distance;
                actor.ApplyDetachedPhase(new CityBusTimetable.Sample(approachIndex,
                    Mathf.Max(0f, seam - 12f), 0f, -1, 0f, -1), actor.DwellCount, "west_approach_test");
                yield return null;
                Assert.That(districtPlan.IsRidge(actor.Position), Is.False);
                AssertPhysicalStreet(actor.Position);
            }

            for (int frame = 0; frame < 2200 && !districtPlan.IsRidge(actor.Position); frame++)
            {
                bus.Advance(.12f);
                yield return null;
                Assert.That(ride.ActivePlan.SeatAnchor, Is.SameAs(seat));
                Assert.That(ride.IsPassengerAboard, Is.True);
                if (independentAscent) AssertPhysicalStreet(actor.Position);
            }
            Assert.That(districtPlan.IsRidge(actor.Position), Is.True,
                $"Line 03 should cross back onto the Ridge. Position {actor.Position}, phase {actor.MotionState}.");
            AssertPhysicalStreet(actor.Position);
            CaptureStreamingFrame(city, "line-03-west");

            ride.ForceReleaseForBusLifecycle();
            Vector3 north = city.BusPlans[0].Stops.OrderByDescending(point => point.ShelterPosition.z).First().ShelterPosition;
            hero.Motor.Teleport(north + Vector3.up * PlayerFactory.GroundedRootOffset);
            yield return WaitForStreaming(() => !city.RidgeDistrictReady && !firstRidgeScene.isLoaded,
                "Ridge eviction after travelling away");
            yield return Resources.UnloadUnusedAssets();
            ReportMemory("Lower city alone");

            Vector3 lowerApproach = city.BusPlans.SelectMany(line => line.Stops.Select(
                    platform => CityBusStopWaitPlanner.StandingPosition(line, platform, city.Layout)))
                .First(point => {
                    float distance = districtPlan.SignedDistance(point);
                    return distance > 5f && distance < CityDistrictStreamingPlan.PreloadDistance;
                });
            hero.Motor.Teleport(lowerApproach + Vector3.up * PlayerFactory.GroundedRootOffset);
            yield return WaitForStreaming(() => city.RidgeDistrictReady, "approach from the lower city");
            ReportStreamStage(city);
            hero.Motor.Teleport(homeDock);
            yield return WaitForStreaming(() => !city.LowerDistrictReady, "lower city eviction");
            yield return Resources.UnloadUnusedAssets();
            ReportMemory("Ridge after round trip");
            CaptureStreamingFrame(city, "ridge-alone");
        }

        private static IEnumerator BoardAtStop(CityGameRoot city, CityBusDirector bus,
            CityBusRideController ride, CityBusStopDescriptor stop)
        {
            var actor = bus.Actor;
            PlayerRuntime hero = city.Player;
            float along = Mathf.Max(0, stop.DistanceAlongLink - 8f);
            CityBusActor.EvaluateLink(bus.Plan.Links[stop.LinkIndex], along, out var spawn, out var heading);
            actor.PrepareSpawn(bus.Plan, new CityBusSpawnAnchor("ridge-crossing", stop.LinkIndex,
                along, spawn, heading, stop.RoadEdge), 7u);
            for (int frame = 0; frame < 260 && !(actor.CurrentStop == stop && actor.DoorsFullyOpen); frame++)
            {
                bus.Advance(.08f);
                yield return null;
            }
            Assert.That(actor.CurrentStop, Is.EqualTo(stop));
            Assert.That(actor.DoorsFullyOpen, Is.True);

            var capsule = hero.GameObject.GetComponent<CharacterController>();
            var rig = (Player3DCharacterPresentation)hero.Visual;
            Vector3 pelvis = hero.GameObject.transform.InverseTransformPoint(rig.Registry.Anchors.Pelvis.position);
            Assert.That(CityBusRidePlan.TryCreate(actor, city.World.WalkableArea, pelvis, capsule.radius,
                CityBusPassengerDoor.Front, CityStreetSurfacePlanner.Create(city.Layout), out var dock), Is.True);
            hero.Motor.Teleport(dock.EntryPose.RootPosition);
            hero.GameObject.transform.rotation = dock.EntryPose.RootRotation;
            Physics.SyncTransforms();
            Assert.That(ride.BeginBoarding(), Is.True);
            yield return WaitForStreaming(() => ride.State == CityBusRideState.Riding, "boarding line 03");
        }

        private static void AssertBankGeometry(Scene scene, string terrainName)
        {
            var root = scene.GetRootGameObjects().Single();
            Assert.That(root.GetComponentsInChildren<CityBuildingAssetRegistry>(), Is.Not.Empty);
            Assert.That(root.GetComponentsInChildren<MeshCollider>()
                .Any(collider => collider.name.StartsWith(terrainName, System.StringComparison.Ordinal)), Is.True);
            Assert.That(root.GetComponentsInChildren<CityTrafficRoadSurface>(), Is.Empty);
        }

        private static void AssertPhysicalStreet(Vector3 position)
        {
            Physics.SyncTransforms();
            Assert.That(Physics.RaycastAll(position + Vector3.up * .45f, Vector3.down, 1.4f)
                .Any(hit => hit.collider.GetComponent<CityTrafficRoadSurface>() != null &&
                    (hit.collider.gameObject.scene.name == SceneIds.City ||
                     hit.collider.gameObject.scene.name == SceneIds.CityRidge)),
                Is.True, $"The bus must cross over a physical street owned by the shared routes at {position}.");
        }

        private static void CaptureStreamingFrame(CityGameRoot city, string frame)
        {
            if (System.Environment.GetEnvironmentVariable("BAR_PROMENADE_CAPTURE_CITY_STREAM") == "1" &&
                SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null)
            {
                city.Camera.GetComponent<PlayerCameraFollow>()?.Snap();
                AreaCaptureFixture.CaptureCurrentCamera(city.Camera, "CityDistrictStreaming", frame);
            }
        }

        private static IEnumerator WaitForStreaming(System.Func<bool> ready, string description)
        {
            float deadline = Time.realtimeSinceStartup + DeadlineSeconds;
            float previous = Time.realtimeSinceStartup, peak = 0f;
            while (!ready() && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
                float now = Time.realtimeSinceStartup;
                peak = Mathf.Max(peak, now - previous);
                previous = now;
            }
            TestContext.WriteLine($"{description}: peak frame gap {peak * 1000f:F1} ms.");
            Assert.That(ready(), Is.True, description);
        }

        private static void ReportStreamStage(CityGameRoot city) =>
            TestContext.WriteLine($"Longest district composition frame: {city.SlowestDistrictBuildPhase}, " +
                $"{city.SlowestDistrictBuildMilliseconds:F1} ms.");

        private static void ReportMemory(string point)
        {
            TestContext.WriteLine($"{point} Unity memory: allocated {Profiler.GetTotalAllocatedMemoryLong()} B, " +
                $"reserved {Profiler.GetTotalReservedMemoryLong()} B, managed {Profiler.GetMonoUsedSizeLong()} B.");
        }

        private static IEnumerator WaitForDoorDestination(string destination)
        {
            float deadline = Time.realtimeSinceStartup + DeadlineSeconds;
            while (SceneTransitionService.IsTransitioning && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.That(SceneTransitionService.IsTransitioning, Is.False);
            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(destination));
        }

        [UnityTest]
        public IEnumerator LeavingTheBar_BuildsTheCityOverSeveralFramesBehindTheBlack() =>
            CheckColdCityReturn(false);

        [UnityTest]
        public IEnumerator DirectBarReturn_StagesTheCityWithoutADoorPresentation() =>
            CheckColdCityReturn(true);

        private static IEnumerator CheckColdCityReturn(bool direct)
        {
            GameSessionState.BeginNewGame();
            GameSessionState.TryStartGameTimeFromWake();
            GameSessionState.AdvanceGameTime((float)((22 * 60 - GameSessionState.GameTimeOfDayMinutes) /
                GameTimeState.GameMinutesPerRealSecond));
            GameSessionState.EnterBar("door-path-composition-test");
            yield return SceneManager.LoadSceneAsync(SceneIds.BarInterior, LoadSceneMode.Single);
            BarInteriorRoot bar = null;
            float deadline = Time.realtimeSinceStartup + DeadlineSeconds;
            while (bar == null || !bar.IsInitialized)
            {
                Assert.That(Time.realtimeSinceStartup, Is.LessThan(deadline), "Bar initialization timed out.");
                bar = Object.FindAnyObjectByType<BarInteriorRoot>();
                yield return null;
            }

            bool previousAudioPause = AudioListener.pause;
            int previousFrameInterval = OnDemandRendering.renderFrameInterval;
            // AlcoholBlackout uses RequestLoad without an arrival callback.
            // Both routes must prepare the street before releasing the cover.
            string operationId;
            bool accepted = direct
                ? SceneTransitionService.RequestLoad(SceneIds.City, out operationId)
                : SceneTransitionService.RequestDoorLoad(SceneIds.City, DoorTransitionDirection.ExitBar, out operationId);
            Assert.That(accepted, Is.True);
            GameSessionState.PrepareCityReturn();
            Assert.That(operationId, Is.Not.Empty);

            int composingFrames = 0;
            double previousTick = Time.realtimeSinceStartupAsDouble;
            double coveredPeak = 0d, revealPeak = 0d;
            deadline = Time.realtimeSinceStartup + DeadlineSeconds;
            while (SceneTransitionService.IsTransitioning && Time.realtimeSinceStartup < deadline)
            {
                if (CompositionDriver.IsComposing)
                {
                    composingFrames++;
                    Assert.That(AreaTravelService.IsTraveling, Is.False, "A bar exit composes without area travel.");
                    Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(SceneIds.City));
                    Assert.That(Object.FindAnyObjectByType<TransitionBlackoutOverlay>(), Is.Not.Null,
                        "The black must cover the partially built city.");
                    Assert.That(GameTimeScaleRuntime.IsPaused, Is.True);
                    Assert.That(AudioListener.pause, Is.True);
                }
                yield return null;
                double now = Time.realtimeSinceStartupAsDouble;
                if (SceneTransitionService.IsTransitioning) coveredPeak = System.Math.Max(coveredPeak, now - previousTick);
                else revealPeak = now - previousTick;
                previousTick = now;
            }

            Assert.That(SceneTransitionService.IsTransitioning, Is.False, "The bar exit never finished.");
            Assert.That(composingFrames, Is.GreaterThan(1), "The city must be built over several frames, not one.");
            Assert.That(CompositionDriver.IsComposing, Is.False);
            CityGameRoot city = Object.FindAnyObjectByType<CityGameRoot>();
            Assert.That(city, Is.Not.Null);
            Assert.That(city.IsInitialized, Is.True, "The transition ended before the city was ready.");
            Assert.That(GameTimeScaleRuntime.IsPaused, Is.False);
            Assert.That(AudioListener.pause, Is.EqualTo(previousAudioPause));
            Assert.That(OnDemandRendering.renderFrameInterval, Is.EqualTo(previousFrameInterval),
                "The finished city must restore the caller's drawing rate.");
            yield return null;
            Assert.That(Object.FindAnyObjectByType<TransitionBlackoutOverlay>(), Is.Null,
                "The black must leave with the transition.");
            Assert.That(Object.FindAnyObjectByType<DoorTransitionRoot>(), Is.Null);
            Camera main = Camera.main;
            Assert.That(main, Is.Not.Null);
            Assert.That(main.gameObject.scene.name, Is.EqualTo(SceneIds.City),
                "The door scene's camera must not outlive the Single load.");
            Assert.That(city.DayNight.CurrentSample.NightFactor, Is.GreaterThan(.95f));
            int applications = city.DayNight.VisualApplicationCount;
            for (int i = 0; i < 16; i++)
            {
                double now = Time.realtimeSinceStartupAsDouble;
                revealPeak = System.Math.Max(revealPeak, now - previousTick);
                previousTick = now;
                Assert.That(city.DayNight.CurrentSample.NightFactor, Is.GreaterThan(.95f));
                yield return null;
            }
            Debug.Log($"Night bar exit covered peak {coveredPeak * 1000:F2} ms, reveal peak {revealPeak * 1000:F2} ms, " +
                $"light applications {city.DayNight.VisualApplicationCount - applications}.");
        }
    }
}
