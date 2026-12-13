using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace BarPromenade.Tests.PlayMode
{
    public sealed class GraphicsRouteAssets : IPrebuildSetup, IPostBuildCleanup
    {
        public void Setup()
        {
#if UNITY_EDITOR
            System.Type.GetType("BarPromenade.Editor.CityBuildingAssetSetup, BarPromenade.Editor", true)
                .GetMethod("BuildOrThrow", System.Type.EmptyTypes).Invoke(null, null);
#endif
        }

        public void Cleanup()
        {
#if UNITY_EDITOR
            if (!Application.isBatchMode || UnityEditor.EditorApplication.isPlaying) return;
            var current = SceneManager.GetActiveScene();
            if (current.isDirty || SceneManager.sceneCount > 1 || !string.IsNullOrEmpty(current.path) &&
                !current.name.StartsWith("InitTestScene")) return;
            var menu = UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/Scenes/MainMenu.unity");
            var setup = UnityEditor.SceneManagement.EditorSceneManager.GetSceneManagerSetup();
            if (setup.Length != 1 || !setup[0].isLoaded || !setup[0].isActive || setup[0].path != menu.path)
                throw new System.InvalidOperationException("Graphics route editor restoration failed");
            Debug.Log("Graphics route verified active " + menu.path);
#endif
        }
    }

    public sealed partial class AreaCaptureFixture
    {
        [UnityTest, Timeout(480000), Explicit("Eye-level lighting, clothing and surface comparisons on the Home to bar route.")]
        [PrebuildSetup(typeof(GraphicsRouteAssets)), PostBuildCleanup(typeof(GraphicsRouteAssets))]
        public IEnumerator GraphicsRoute()
        {
            const string barId = "graphics-route";
            float oldStep = Time.captureDeltaTime;
            bool oldSmaa = GraphicsEffectsSettings.CleanAntialiasingEnabled;
            bool oldLens = GraphicsEffectsSettings.IntoxicationLensFxEnabled;
            GameSessionState.BeginNewGame(barId);
            try
            {
                Time.captureDeltaTime = 1f / 30f;
                Assert.That(HeroRain.State, Is.EqualTo(Vector4.zero));
                HeroRain.Advance(1, 5);
                Vector4 wet = HeroRain.State;
                HeroRain.Advance(0, 1);
                Assert.That(HeroRain.State.x, Is.LessThan(wet.x));
                HeroRain.Transfer();
                Assert.That(HeroRain.State.w, Is.LessThan(wet.w * .7f));
                HeroRain.Set(default);
                GameSessionState.TryStartGameTimeAt(7 * 60);
                GameSessionState.PrepareHomeArrival(HomeArrivalKind.Normal);
                GameSessionState.EnterHome();
                yield return ReviewRoom(SceneIds.HomeInterior, () =>
                    Object.FindAnyObjectByType<HomeInteriorRoot>()?.IsInitialized == true);
                GameSessionState.PrepareStairwellArrival(StairwellArrivalKind.ApartmentDoor);
                yield return ReviewRoom(SceneIds.StairwellInterior, () =>
                    Object.FindAnyObjectByType<StairwellInteriorRoot>()?.IsInitialized == true);
                ApplyCityLightingPose(Camera.main, StairwellAuthoredShots(Object.FindAnyObjectByType<StairwellInteriorRoot>())[1]);
                RouteFrame("rail");

                GameSessionState.BeginNewGame(barId);
                GameSessionState.TryStartGameTimeAt(7 * 60);
                yield return SceneManager.LoadSceneAsync(SceneIds.City);
                CityGameRoot city = null;
                yield return WaitFor(() => (city = Object.FindAnyObjectByType<CityGameRoot>()) && city.IsInitialized, "City");
                // The survey eye occupies the hero's head. Exclude only his meshes during
                // these camera renders, retaining all gameplay and actor simulation.
                var heroParts = city.Player.GameObject.GetComponentsInChildren<Renderer>(true);
                var hidden = new bool[heroParts.Length];
                BuildingLot bar = city.Layout.BuildingLots.First(l => l.IsBar);
                var crossing = CityStreetSurfacePlanner.Create(city.Layout).Crosswalks
                    .OrderBy(c => (c.Center - bar.DoorPosition).sqrMagnitude).First();
                var street = Shot.At("crossing", crossing.Center + crossing.AcrossDirection * 3.9f +
                    crossing.AlongDirection * 2f + Vector3.up * EyeHeight, crossing.Center + Vector3.up * 1.2f, 66f);
                var park = city.Layout.Park.Regions[0];
                var port = city.World.PortPlan;
                var front = new Vector3(bar.FrontageDirection.x, 0, bar.FrontageDirection.y).normalized;
                var entrance = Shot.At("entrance", bar.DoorPosition + front * 7f +
                    Vector3.Cross(Vector3.up, front) * 2.4f + Vector3.up * EyeHeight, bar.DoorPosition + Vector3.up * 1.3f, 64f);
                var housing = FrameWindowFacade("housing", FindOrdinaryFrontage(city.Layout, CityDistrictKind.Residential));
                // Discard first-use shader compilation and the first resident
                // drawer upload before comparing the morning elevation.
                MoveCityLightingObserver(city, housing);
                city.Visibility.Refresh(true);
                yield return null;
                ApplyCityLightingPose(city.Camera, housing);
                city.Camera.Render();
                yield return null;
                foreach (int hour in new[] { 8, 12, 18, 22 })
                {
                    AdvanceNightGradeClock(hour * 60);
                    city.DayNight.ApplyCurrentTime(true);
                    foreach (var kind in new[] { WeatherKind.Clear, WeatherKind.HeavyRain })
                    {
                        GameSessionState.TrySetDebugWeather(kind);
                        city.Weather.ApplyCurrentWeather(true);
                        CityWetSurfaceRegistry.SetImmediate(city.Weather.CurrentSample.RainIntensity);
                        foreach (var pose in new[] { housing, street, entrance })
                            yield return AtSite(pose, hour + "-" + kind + "-");
                    }
                    if (hour == 18)
                    {
                        var cafe = city.World.Cafe;
                        var detail = new MaterialPropertyBlock();
                        foreach (var pane in cafe.Model.Parts.Where(p => p.Sheet == "CafeGlassDetail"))
                        {
                            pane.Renderer.GetPropertyBlock(detail);
                            Assert.That(detail.GetFloat("_PaneDetail"),
                                Is.EqualTo(pane.Group is "glazing" or "door" ? 1f : 0f), pane.SourceName);
                        }
                        Vector3 glass = cafe.Model.Parts.First(p => p.SourceName == "Cafe_Glass_01").Renderer.bounds.center;
                        var eyeAtCafe = glass + cafe.Plan.DoorForward * 2.4f + cafe.Plan.Right * .8f;
                        eyeAtCafe.y = cafe.Plan.FloorY + EyeHeight;
                        yield return AtSite(Shot.At("cafe", eyeAtCafe, glass, 60f), "");
                    }
                    if (hour != 12) continue;
                    yield return AtSite(FrameWindowFacade("works", FindOrdinaryFrontage(city.Layout, CityDistrictKind.Industrial)), "");
                    yield return AtSite(Shot.At("park", park.Center + Vector3.back * 4f + Vector3.up * EyeHeight,
                        park.Center + Vector3.forward * 8f + Vector3.up, 65f), "");
                    yield return AtSite(Shot.At("coast", port.World(new Vector3(18.5f, CityPortPlan.DeckHeight + EyeHeight, -5f)),
                        port.World(new Vector3(0f, 3f, 3.2f)), 68f), "");
                }

                AdvanceNightGradeClock(12 * 60);
                city.DayNight.ApplyCurrentTime(true);
                var house = RidgeRavinePlan.ForLayout(city.Layout);
                yield return AtSite(Shot.At("ravine", house.Origin + new Vector3(4.60f,1.58f,1.98f),
                    house.Origin + new Vector3(4.65f,1.15f,-.83f), 62f), "");
                GraphicsEffectsSettings.CleanAntialiasingEnabled = true;
                yield return AtSite(street, "smaa-");
                GraphicsEffectsSettings.CleanAntialiasingEnabled = false;
                ApplyCityLightingPose(city.Camera, street);
                yield return AtSite(street, "raw-");
                yield return SampleRouteAA(city.Camera, street);
                GraphicsEffectsSettings.CleanAntialiasingEnabled = oldSmaa;
                AdvanceNightGradeClock(22 * 60);
                city.DayNight.ApplyCurrentTime(true);
                var player = city.Player.GameObject.transform;
                Vector3 toward = Vector3.ProjectOnPlane(street.Target - street.Position, Vector3.up).normalized;
                player.rotation = Quaternion.LookRotation(toward);
                Vector3 eye = player.position + Vector3.up * 1.71f - toward * 1.55f;
                var back = Shot.At("back", eye, player.position + Vector3.up * 1.29f, 53f);
                ApplyCityLightingPose(city.Camera, back);
                Vector4 film = HeroRain.State;
                HeroRain.Set(default);
                RouteFrame("dry");
                HeroRain.Set(Vector4.one);
                RouteFrame("wet");
                HeroRain.Set(film);
                Assert.That(film.x, Is.GreaterThan(0), "Live exposure reached the hero");

                IEnumerator AtSite(Shot shot, string prefix)
                {
                    MoveCityLightingObserver(city, shot);
                    city.Visibility.Refresh(true);
                    for (int i = 0; i < 4; i++) yield return null;
                    ApplyCityLightingPose(city.Camera, shot);
                    for (int i = 0; i < heroParts.Length; i++)
                    {
                        if (!heroParts[i]) continue;
                        hidden[i] = heroParts[i].forceRenderingOff;
                        heroParts[i].forceRenderingOff = true;
                    }
                    try { RouteFrame(prefix + shot.Name); }
                    finally
                    {
                        for (int i = 0; i < heroParts.Length; i++)
                            if (heroParts[i]) heroParts[i].forceRenderingOff = hidden[i];
                    }
                }

                // Reuse the current moving street camera. A render target can
                // compare deposits but cannot validate the desktop swapchain.
                GraphicsEffectsSettings.IntoxicationLensFxEnabled = true;
                var bulb = city.Night.LampAnchors.Take(city.Night.Atmosphere.StreetMastCount)
                    .OrderBy(x => (x.position - player.position).sqrMagnitude).First().position
                    + Vector3.up * CityNightWorldBuilder.StreetLightBelowBulb;
                var follow = city.Camera.GetComponent<PlayerCameraFollow>();
                Vector3 lampEye = player.position + Vector3.up * 1.7f - toward * 2.75f;
                Quaternion faceLamp = Quaternion.LookRotation(bulb - lampEye);
                follow.SetFixedPose(lampEye, faceLamp, 58f);
                yield return null;
                RouteFrame("lamp");
                if (city.DebugWindow.Open() && city.DebugWindow.TryTriggerHangover())
                {
                    for (int k = 0; k < 23; k++)
                    {
                        follow.SetFixedPose(lampEye, Quaternion.Euler(0, Mathf.Clamp(k - 7,0,8) * 2.5f,0) * faceLamp, 58f);
                        yield return null;
                        if (k == 6 || k == 13 || k == 22) RouteFrame("lamp-" + k);
                    }
                }
                GameSessionState.BeginNewGame(barId);
                GameSessionState.TryStartGameTimeAt(22 * 60);
                HeroRain.Set(film);
                GameSessionState.EnterBar(barId);
                yield return ReviewRoom(SceneIds.BarInterior, () =>
                    Object.FindAnyObjectByType<BarInteriorRoot>()?.IsInitialized == true);
                var room = Object.FindAnyObjectByType<BarInteriorRoot>();
                room.ArrivalPresentation?.Skip();
                ApplyCityLightingPose(Camera.main, Shot.At("counter", room.Room.TransformPoint(new Vector3(0f, 1.65f, -.65f)),
                    room.Bartender.Registry.Head.position - Vector3.up * .25f, 58f));
                RouteFrame("counter");
                HeroRain.Set(Vector4.one);
                Vector3 sole = room.Player.GameObject.transform.position - Vector3.up * PlayerFactory.GroundedRootOffset;
                sole -= room.Player.GameObject.transform.forward * .37f;
                room.Player.Motor.LeavePrint(sole, true);
                Assert.That(HeroRain.State.w, Is.LessThan(1f), "Sole transfer on the bar floor");
                ApplyCityLightingPose(Camera.main, Shot.At("sole", sole + new Vector3(.38f,.66f,-.53f), sole, 51f));
                RouteFrame("sole");
                var slab = room.Room.Find("Counter Top").GetComponent<Renderer>();
                var trace = slab.GetComponent<BarCounterFilm>();
                Vector3 centre = slab.bounds.center;
                centre.y = slab.bounds.max.y;
                Assert.That(trace.Deposit(centre + Vector3.up * .1f, .032f), Is.False);
                var service = room.DrinkShop.ServiceView;
                Assert.That(service.ShowVesselForDrink(DrinkId.LightBeer), Is.True);
                var vessel = service.ActiveVessel;
                vessel.SetFillProgress(1);
                Vector3 contact = vessel.transform.position;
                contact.y = slab.bounds.max.y;
                Debug.Log($"Counter glass gap {vessel.GlassRenderer.bounds.min.y - contact.y} at {contact}");
                for (int tick = 0; tick < 8; ++tick) yield return null;
                ApplyCityLightingPose(Camera.main, Shot.At("drink", contact + new Vector3(.14f,.24f,-.44f),
                    contact + Vector3.up * .10f, 42f));
                RouteFrame("drink");
                Debug.Log($"Seated glass rings {trace.Count}");
                service.HideVessel();
                Assert.That(trace.Count, Is.EqualTo(1), "The seated service glass leaves one ring.");
                centre = contact;
                ApplyCityLightingPose(Camera.main, Shot.At("film", centre + new Vector3(.14f,.36f,-.39f), centre, 44f));
                RouteFrame("ring");
                trace.Wipe(new Bounds(centre + Vector3.up * .18f, Vector3.one * .1f));
                Assert.That(trace.Count, Is.Positive);
                trace.Wipe(new Bounds(centre + Vector3.up * .05f, Vector3.one * .1f));
                Assert.That(trace.Count, Is.Zero);
                RouteFrame("wiped");
                yield return ReleaseBarService();

                GameSessionState.EnterSupermarket();
                yield return ReviewRoom(SceneIds.SupermarketInterior, () =>
                    Object.FindAnyObjectByType<SupermarketInteriorRoot>()?.IsInitialized == true);
                GameSessionState.EnterChurch();
                yield return ReviewRoom(SceneIds.ChurchInterior, () =>
                    Object.FindAnyObjectByType<ChurchInteriorRoot>()?.IsInitialized == true);
                GameSessionState.EnterPawnshop();
                yield return ReviewRoom(SceneIds.PawnshopInterior, () =>
                    Object.FindAnyObjectByType<PawnshopInteriorRoot>()?.IsInitialized == true);
                AdvanceNightGradeClock(9 * 60);
                yield return ReviewRoom(SceneIds.MountainRoad, () =>
                    Object.FindAnyObjectByType<MountainRoadRoot>()?.IsInitialized == true);
                yield return ReviewRoom(SceneIds.AlpineVillage, () =>
                    Object.FindAnyObjectByType<AlpineVillageRoot>()?.IsInitialized == true);
                GameSessionState.EnterMothersHouse();
                yield return ReviewRoom(SceneIds.MothersHouseInterior, () =>
                    Object.FindAnyObjectByType<MothersHouseInteriorRoot>()?.IsInitialized == true);
            }
            finally
            {
                GraphicsEffectsSettings.CleanAntialiasingEnabled = oldSmaa;
                GraphicsEffectsSettings.IntoxicationLensFxEnabled = oldLens;
                Time.captureDeltaTime = oldStep;
                GameSessionState.BeginNewGame();
            }
            yield return SceneManager.LoadSceneAsync(SceneIds.MainMenu);
        }

        private static IEnumerator ReviewRoom(string id, System.Func<bool> ready)
        {
            Debug.Log("Graphics route " + id);
            yield return SceneManager.LoadSceneAsync(id);
            yield return WaitFor(ready, id);
            for (int i = 0; i < 8; ++i) yield return null;
            RouteFrame(id);
        }

        private static IEnumerator SampleRouteAA(Camera camera, Shot shot)
        {
            var data = camera.GetUniversalAdditionalCameraData();
            var oldAA = data.antialiasing;
            var target = camera.targetTexture;
            var previous = RenderTexture.active;
            var buffer = RenderTexture.GetTemporary(960, 540, 24, RenderTextureFormat.Default, RenderTextureReadWrite.Default, 1);
            var image = new Texture2D(960, 540, TextureFormat.RGB24, false);
            var follow = camera.GetComponent<PlayerCameraFollow>();
            bool following = follow.enabled;
            try
            {
                follow.enabled = false;
                camera.targetTexture = buffer;
                var start = shot.Position - Vector3.right * 1.8f;
                for (int mode = 0; mode < 2; mode++)
                {
                    GraphicsEffectsSettings.CleanAntialiasingEnabled = mode == 0;
                    data.antialiasing = mode == 1 ? AntialiasingMode.TemporalAntiAliasing : AntialiasingMode.None;
                    data.resetHistory = true;
                    for (int k = 0; k < 12; ++k)
                    {
                        Vector3 at = start + Vector3.right * (Mathf.Max(0, k-4) * .042f);
                        camera.transform.SetPositionAndRotation(at, Quaternion.LookRotation(shot.Target - at));
                        yield return null;
                        camera.Render();
                        if (k != 4 && k != 11) continue;
                        RenderTexture.active = buffer;
                        image.ReadPixels(new Rect(0,0,960,540),0,0);
                        image.Apply();
                        RenderTexture.active = previous;
                        System.IO.File.WriteAllBytes("Captures/GraphicsRoute/" + (mode == 0 ? "spatial" : "temporal")
                            + k + ".png", image.EncodeToPNG());
                    }
                }
            }
            finally
            {
                data.antialiasing = oldAA;
                data.resetHistory = true;
                follow.enabled = following;
                camera.targetTexture = target;
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(buffer);
                Object.Destroy(image);
            }
        }

        private static void RouteFrame(string name)
        {
            var timings = new FrameTiming[1];
            bool available = FrameTimingManager.IsFeatureEnabled() && FrameTimingManager.GetLatestTimings(1, timings) > 0;
            Debug.Log($"Graphics route {name} allocated={Profiler.GetTotalAllocatedMemoryLong()} " +
                $"cpu={(available ? timings[0].cpuFrameTime : -1)} gpu={(available && timings[0].gpuFrameTime > 0 ? timings[0].gpuFrameTime : -1)}");
            if (FrameTimingManager.IsFeatureEnabled()) FrameTimingManager.CaptureFrameTimings();
            CaptureCurrentCamera(Camera.main, "GraphicsRoute", name, 960, 540);
        }
    }
}
