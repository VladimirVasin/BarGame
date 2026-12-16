using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using BarPromenade.Rendering;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace BarPromenade.Tests.PlayMode
{
    public sealed class ChurchRemodelAssetsSetup : IPrebuildSetup
    {
        public void Setup()
        {
#if UNITY_EDITOR
            Type.GetType("BarPromenade.Editor.ChurchAssetSetup, BarPromenade.Editor", true)
                .GetMethod("BuildOrThrow", Type.EmptyTypes).Invoke(null, null);
            Type.GetType("BarPromenade.Editor.ChurchGardenAssetSetup, BarPromenade.Editor", true)
                .GetMethod("BuildOrThrow", Type.EmptyTypes).Invoke(null, null);
            Type.GetType("BarPromenade.Editor.ChurchCastAssetSetup, BarPromenade.Editor", true)
                .GetMethod("BuildOrThrow", Type.EmptyTypes).Invoke(null, null);
#endif
        }
    }

    public sealed partial class AreaCaptureFixture
    {
        private static IEnumerator CaptureChurchRemodelAcceptance()
        {
            string[] keys = { "graphics.clean_aa", "graphics.clean_reflections", "graphics.clean_volume",
                "graphics.clean_halation", "graphics.clean_directional_highlights", "graphics.clean_bounce",
                "graphics.dof", "graphics.intoxication_fx", "graphics.aspect_4_3" };
            var preferences = new Dictionary<string, int?>();
            foreach (string key in keys)
                preferences[key] = PlayerPrefs.HasKey(key) ? PlayerPrefs.GetInt(key) : (int?)null;
            float previousDelta = Time.captureDeltaTime;
            CityGameRoot city = null;
            ChurchInteriorRoot interior = null;
            ChurchAssetRegistry exterior = null;
            var hiddenInterior = new List<Renderer>();
            var pausedClocks = new List<GameTimeRuntime>();
            VolumeProfile grayscaleProfile = null;
            GameObject grayscaleOwner = null;
            try
            {
                Assert.That(AudioListener.volume, Is.Zero, "Church capture must be silent.");
                Time.captureDeltaTime = 1f / 30f;
                GameSessionState.BeginNewGame();
                Assert.That(GameSessionState.TryStartGameTimeAt(12 * 60), Is.True);
                SetCityNativeEffects(true);
                GraphicsEffectsSettings.CleanAntialiasingEnabled = true;
                GraphicsEffectsSettings.DepthOfFieldEnabled = false;
                GraphicsEffectsSettings.IntoxicationLensFxEnabled = true;
                GraphicsEffectsSettings.AspectRatio43Enabled = false;
                yield return Capture(SceneIds.City, () =>
                {
                    city = Object.FindAnyObjectByType<CityGameRoot>();
                    return city != null && city.IsInitialized && !CompositionDriver.IsComposing ? city : null;
                }, () =>
                {
                    PauseChurchRemodelClock(pausedClocks);
                    city.Camera.GetComponent<PlayerCameraFollow>().enabled = false;
                    city.DayNight.enabled = false;
                    city.Weather.enabled = false;
                    city.Player.Motor.SetInputEnabled(false);
                    exterior = city.World.Church.transform.parent.GetComponentInChildren<ChurchAssetRegistry>();
                    Assert.That(exterior, Is.Not.Null);
                    Assert.That(exterior.Kind, Is.EqualTo(ChurchAssetKind.Exterior));
                    CityChurchWorldBuilder.ValidateExteriorEntranceAnchor(exterior, city.World.ChurchPlan);
                    Vector3 entranceAnchor = exterior.EntranceAnchor.position;
                    Vector3 doorGround = city.World.ChurchPlan.DoorGroundPosition;
                    Assert.That(Vector2.Distance(new Vector2(entranceAnchor.x, entranceAnchor.z),
                        new Vector2(doorGround.x, doorGround.z)), Is.LessThan(.01f));
                    Assert.That(entranceAnchor.y - doorGround.y,
                        Is.EqualTo(CityChurchPlanner.FoundationTopAboveGround).Within(.001f),
                        "The visual threshold uses the model's foundation datum; the door dock uses physical ground.");
                    Assert.That(city.World.Church.transform.parent.Find("Church Door"), Is.Null,
                        "The imported model owns the door; there is no substitute primitive.");
                    Assert.That(city.World.Church.transform.parent.Find("Church Foundation"), Is.Null);
                    bool visibleDoor = false;
                    foreach (ChurchRendererBinding binding in exterior.RendererBindings)
                        if (binding.SourceName == "EXT_WestDoors")
                        {
                            Assert.That(binding.Renderer.enabled, Is.True);
                            visibleDoor = true;
                        }
                    Assert.That(visibleDoor, Is.True, "The authored metre-size door stays visible.");
                    ValidateChurchPavingSurfaces(city);
                    CityChurchCourtyardPlanner.ValidateOrThrow(city.Layout, city.World.ChurchPlan,
                        city.World.ChurchCourtyardPlan);
                    ValidateChurchGardenLights(city, false);
                    AssertChurchGardenGroundDraws(city);
                    grayscaleOwner = new GameObject("Church Acceptance Grayscale");
                    Volume volume = grayscaleOwner.AddComponent<Volume>();
                    volume.isGlobal = true;
                    volume.priority = 10000f;
                    volume.weight = 0f;
                    grayscaleProfile = ScriptableObject.CreateInstance<VolumeProfile>();
                    grayscaleProfile.Add<ColorAdjustments>(true).saturation.Override(-100f);
                    volume.sharedProfile = grayscaleProfile;
                    return ChurchRemodelCourtyardShots(city, volume);
                });
                AssertChurchGardenFramesHaveNoErrorPink();
                // Walk the production controller around the preserved garden loop.
                GameSessionState.UpdateDrinkingProgress(0, DrinkId.LightBeer, 0);
                city.Player.Motor.Teleport(city.World.ChurchPlan.ReturnPosition);
                foreach (Vector3 waypoint in CityChurchCourtyardPlanner.GetLoopWaypoints(city.World.ChurchCourtyardPlan))
                    yield return WalkChurchGardenLeg(city.Player.Motor, waypoint, "remodel-loop");
                yield return WalkChurchWallGarden(city);
                GameSessionState.UpdateDrinkingProgress(0, DrinkId.LightBeer, 0);
                SetChurchRemodelTime(12 * 60);
                city.Rain.SetIntensity(0f);
                city.Camera.GetComponent<PlayerCameraFollow>().enabled = true;
                yield return BeginChurchRemodelDoor(city.Player, city.World.Church);
                yield return WaitForChurchRemodel(() =>
                {
                    interior = Object.FindAnyObjectByType<ChurchInteriorRoot>();
                    return interior != null && interior.IsInitialized && !SceneTransitionService.IsTransitioning;
                }, "The real church entrance did not reach its interior.");
                PauseChurchRemodelClock(pausedClocks);
                interior.CameraFollow.enabled = false;
                interior.DayNight.enabled = false;
                interior.Player.Motor.SetInputEnabled(false);
                AssertChurchRemodelMetricContract(interior);
                yield return WalkChurchRemodelInterior(interior);
                Assert.That(interior.Service.Schedule.Phase, Is.EqualTo(ChurchPhase.Homily));
                foreach (Renderer renderer in interior.Player.GameObject.GetComponentsInChildren<Renderer>(true))
                    if (renderer.enabled) { renderer.enabled = false; hiddenInterior.Add(renderer); }
                foreach (Shot shot in ChurchRemodelInteriorShots())
                    yield return CaptureChurchRemodelInteriorView(interior, shot, false);
                SetChurchRemodelTime(21 * 60);
                interior.DayNight.RefreshImmediate();
                foreach (Shot shot in new[]
                {
                    Shot.At("church-night-nave", new Vector3(0f, EyeHeight, -8.2f), new Vector3(0f, 2.4f, 8.8f), 68f),
                    Shot.At("church-night-candles", new Vector3(1f, EyeHeight, 4.9f), new Vector3(2.6f, 1.2f, 6.3f), 58f)
                }) yield return CaptureChurchRemodelInteriorView(interior, shot, false);
                yield return CaptureChurchRemodelInteriorView(interior,
                    Shot.At("church-night-grayscale", new Vector3(0f, EyeHeight, -8.2f), new Vector3(0f, 2.4f, 8.8f), 68f), true);
                GameSessionState.UpdateDrinkingProgress(100, DrinkId.LightBeer, 1);
                yield return CaptureChurchRemodelInteriorView(interior,
                    Shot.At("church-night-intoxication", new Vector3(0f, EyeHeight, -8.2f), new Vector3(0f, 2.4f, 8.8f), 68f), false, 90);
                GameSessionState.UpdateDrinkingProgress(0, DrinkId.LightBeer, 0);
                AssertChurchRemodelLightingOwnership(interior);
                foreach (Renderer renderer in hiddenInterior) if (renderer != null) renderer.enabled = true;
                hiddenInterior.Clear();
                interior.CameraFollow.enabled = true;
                yield return BeginChurchRemodelDoor(interior.Player, interior.Exit);
                yield return WaitForChurchRemodel(() =>
                {
                    city = Object.FindAnyObjectByType<CityGameRoot>();
                    return city != null && city.IsInitialized && !SceneTransitionService.IsTransitioning;
                }, "The church exit did not return to City.");
                Vector3 expected = city.World.ChurchPlan.ReturnPosition;
                Vector3 actual = city.Player.GameObject.transform.position;
                Assert.That(Vector2.Distance(new Vector2(actual.x, actual.z), new Vector2(expected.x, expected.z)),
                    Is.LessThan(.06f), "Exit returns to the same western forecourt.");
                yield return SceneManager.LoadSceneAsync(SceneIds.MainMenu, LoadSceneMode.Single);
                Assert.That(Shader.GetGlobalInt("_WarehouseBounceCount"), Is.Zero);
                Assert.That(Shader.GetGlobalInt("_SceneSurfaceReflectionCount"), Is.Zero);
                Assert.That(Shader.GetGlobalInt("_MothersHouseAirSourceCount"), Is.Zero);
                Debug.Log("CHURCH REMODEL ACCEPTANCE OK: exact imported metre envelope, shared door/window frame, human furniture, clear garden/interior routes, actual door roundtrip, bounded shared lighting and day/night/weather/state views.");
            }
            finally
            {
                foreach (Renderer renderer in hiddenInterior) if (renderer != null) renderer.enabled = true;
                foreach (GameTimeRuntime clock in pausedClocks) if (clock != null) clock.enabled = true;
                if (grayscaleOwner != null) Object.DestroyImmediate(grayscaleOwner);
                if (grayscaleProfile != null) Object.DestroyImmediate(grayscaleProfile);
                if (city != null) { city.Player.Motor.SetInputEnabled(true); city.DayNight.enabled = true; city.Weather.enabled = true; }
                if (interior != null) { interior.Player.Motor.SetInputEnabled(true); interior.CameraFollow.enabled = true; interior.DayNight.enabled = true; }
                foreach (KeyValuePair<string, int?> preference in preferences)
                    if (preference.Value.HasValue) PlayerPrefs.SetInt(preference.Key, preference.Value.Value);
                    else PlayerPrefs.DeleteKey(preference.Key);
                PlayerPrefs.Save();
                GraphicsEffectsSettings.ResetLoadedStateForTests();
                Time.captureDeltaTime = previousDelta;
                GameSessionState.BeginNewGame();
            }
        }

        private static void AssertChurchGardenGroundDraws(CityGameRoot city)
        {
            var properties = new MaterialPropertyBlock();
            int checkedRenderers = 0;
            foreach (Renderer renderer in city.World.ChurchCourtyardRoot.GetComponentsInChildren<Renderer>(true))
                foreach (Material material in renderer.sharedMaterials)
                {
                    if (material == null || material.shader == null ||
                        material.shader.name != "Bar Promenade/Layered Ground") continue;
                    renderer.GetPropertyBlock(properties);
                    Assert.That(properties.isEmpty, Is.False,
                        renderer.name + " must use the supported per-renderer ground-weather path.");
                    Assert.That(properties.GetFloat("_GroundCityClimate"), Is.EqualTo(1f), renderer.name);
                    checkedRenderers++;
                    break;
                }
            Assert.That(checkedRenderers, Is.GreaterThan(0), "The actual garden ground-material donors must be covered.");
        }

        private static void AssertChurchGardenFramesHaveNoErrorPink()
        {
            var image = new Texture2D(2, 2, TextureFormat.RGB24, false);
            try
            {
                foreach (string shot in new[] { "day-church-garden-00-overview", "day-church-garden-02-fountain",
                    "day-church-garden-04-statue", "night-church-garden" })
                {
                    string path = Path.Combine(Directory.GetCurrentDirectory(), "Captures", SceneIds.City, shot + ".png");
                    Assert.That(image.LoadImage(File.ReadAllBytes(path)), Is.True, shot);
                    Assert.That(image.width, Is.EqualTo(Width));
                    Assert.That(image.height, Is.EqualTo(Height));
                    int errorPixels = 0;
                    // The fixed stone/clay/timber garden palette has no saturated
                    // magenta. A broad block survives fog/grade on a failed BRG
                    // draw; allow a few coloured-glass/AA pixels in the distance.
                    foreach (Color32 pixel in image.GetPixels32())
                        if (pixel.r > 160 && pixel.b > 160 && pixel.g < 140 &&
                            pixel.r - pixel.g > 65 && pixel.b - pixel.g > 65 &&
                            Mathf.Abs(pixel.r - pixel.b) < 32) errorPixels++;
                    Assert.That(errorPixels, Is.LessThan(128), shot + " contains a shader-error magenta block.");
                }
            }
            finally { Object.DestroyImmediate(image); }
        }

        private static IEnumerator WalkChurchWallGarden(CityGameRoot city)
        {
            Transform board = city.World.ChurchCourtyardRoot.transform.Find("church-service-board");
            Assert.That(board, Is.Not.Null);
            AssertServiceNotice(board);
            var trail = GameObject.Find(CityChurchGroundWorldBuilder.ObjectName).GetComponent<ChurchGardenTrail>();
            Assert.That(trail, Is.Not.Null);
            var path = city.World.ChurchCourtyardPlan.WallWalk;
            Assert.That(path.Count, Is.GreaterThan(3));
            var motor = city.Player.Motor;
            Vector3 start = motor.transform.position;
            for (int index = 0; index < path.Count; index++)
            {
                Vector2 p = path[index];
                Assert.That(CityTerrainSurfacePlan.TrySampleGroundTop(city.Layout, p, out float y, out _), Is.True);
                var waypoint = new Vector3(p.x, y + PlayerFactory.GroundedRootOffset, p.y);
                if (index == 0)
                {
                    motor.Teleport(waypoint);
                    yield return null;
                }
                else
                {
                    yield return WalkChurchGardenLeg(motor, waypoint, "church-wall-" + index);
                    if (index < path.Count - 1)
                        Assert.That(trail.IsActiveAt(motor.transform.position), Is.True, $"Trail contact {index}");
                }
            }
            motor.Teleport(start);
            yield return null;
        }

        private static IEnumerable<Shot> ChurchWallGardenShots(CityChurchCourtyardPlan plan)
        {
            Vector3 At(float x, float y, float z) =>
                new Vector3(plan.GardenOrigin.x + x, plan.GroundTopY + y, plan.GardenOrigin.y + z);
            yield return Shot.At("church-service-board", At(6.68f, EyeHeight, 17.97f), At(8.4f, 1.38f, 18.1f), 48f);
            yield return Shot.At("church-potting", At(10.58f, EyeHeight, 28.38f), At(10.53f, .66f, 26f), 58f);
            yield return Shot.At("church-drain", At(23.1f, 1.08f, 21.68f), At(22.83f, .42f, 19.53f), 60f);
            yield return Shot.At("church-wall-walk", At(25.25f, EyeHeight, 34f), At(24f, .55f, 43f), 64f);
            yield return Shot.At("church-wall-return", At(45f, EyeHeight, 39f), At(44f, 1.8f, 25f), 72f);
        }

        private static Shot[] ChurchRemodelCourtyardShots(CityGameRoot city, Volume gray)
        {
            var shots = new List<Shot>();
            Shot[] garden = ChurchGardenShots(city);
            foreach (Shot pose in garden) Add("day-" + pose.Name, pose, false);
            foreach (Shot pose in ChurchWallGardenShots(city.World.ChurchCourtyardPlan))
                Add("day-" + pose.Name, pose, false);
            Vector3 door = city.World.ChurchPlan.DoorGroundPosition;
            Add("day-church-door-contact", Shot.At("door", door + new Vector3(-2.5f, 1.1f, -2f), door + Vector3.up * 1.2f, 56f), false);
            Add("day-church-upper-windows", Shot.At("upper-windows",
                door + city.World.ChurchPlan.EntranceOutwardDirection * 8f + Vector3.up * 4f,
                door + Vector3.up * 9.3f, 50f), false);
            Add("night-church-garden", garden[0], true);
            Add("night-church-door", garden[1], true);
            Add("night-church-rain", garden[1], true, rain: true);
            Add("night-church-grayscale", garden[0], true, grayscale: true);
            Add("night-church-intoxication", garden[1], true, intoxicated: true);
            return shots.ToArray();
            void Add(string name, Shot pose, bool night, bool rain = false, bool grayscale = false, bool intoxicated = false)
            {
                int frames = 0;
                shots.Add(Shot.At(name, pose.Position, pose.Target, pose.FieldOfView, readyWhen: () =>
                {
                    if (frames++ == 0)
                    {
                        if (night) { SetChurchRemodelTime(21 * 60); city.DayNight.ApplyCurrentTime(true); }
                        gray.weight = grayscale ? 1f : 0f;
                        city.Rain.SetIntensity(rain ? 1f : 0f);
                        CityWaterResources.SetRainIntensity(rain ? 1f : 0f);
                        CityWetSurfaceRegistry.SetImmediate(rain ? 1f : 0f);
                        GameSessionState.UpdateDrinkingProgress(intoxicated ? 100 : 0, DrinkId.LightBeer, intoxicated ? 1 : 0);
                        MoveCityLightingObserver(city, pose);
                    }
                    Assert.That(city.Night.Atmosphere.RealtimeLightCount,
                        Is.LessThanOrEqualTo(CityNightAtmosphere.MaximumRealtimeLights));
                    Assert.That(city.Lighting.BounceRegionCount,
                        Is.LessThanOrEqualTo(CityLightingPresentation.MaximumBounceRegions));
                    return frames > (intoxicated ? 90 : rain ? 30 : SettleFrames);
                }));
            }
        }

        private static void AssertServiceNotice(Transform board)
        {
            var notice = board.GetComponentInChildren<TMPro.TextMeshPro>();
            Assert.That(notice, Is.Not.Null);
            notice.ForceMeshUpdate();
            Assert.That(notice.text, Does.Contain("ИСПОВЕДЬ").And.Contain("10:00 – 12:00").And.Contain("18:00 – 20:00"));
            Assert.That(notice.isTextOverflowing, Is.False);
            Assert.That(Vector3.Dot(-notice.transform.forward, Vector3.left), Is.GreaterThan(.99f));
        }

        private static IEnumerator CheckChurchReturns(ChurchInteriorRoot room)
        {
            var stage = new GameObject("Exterior detail check");
            try
            {
                Vector3 offset = new Vector3(32f,0,0);
                stage.transform.position = offset;
                var shell = Object.Instantiate(ChurchResources.LoadExteriorPrefab(), stage.transform, false);
                shell.transform.localScale = Vector3.one * CityChurchPlanner.ExteriorModelScale;
                var board = ChurchGardenModelProvider.Load().Instantiate(ChurchGardenAssetKind.ServiceBoard,
                    stage.transform, new Vector3(0,0,16f), -90f);
                CityChurchCourtyardWorldBuilder.MountServiceNotice(board.transform);
                AssertServiceNotice(board.transform);
                yield return CaptureChurchRemodelInteriorView(room,
                    Shot.At("church-notice", offset + new Vector3(-1.4f, 1.53f, 16f),
                        offset + new Vector3(0, 1.42f, 16f), 47f), false);
                foreach (int sign in new[] {-1,1})
                    yield return CaptureChurchRemodelInteriorView(room,
                        Shot.At("church-end-" + sign, offset + new Vector3(sign*5.2f, 1.65f, -14.4f),
                            offset + new Vector3(sign*5.05f, 2.08f, -9.7f), 66f), false);
            }
            finally { Object.DestroyImmediate(stage); }
        }

        [UnityTest]
        [Explicit("Service, loft, congregation and the entrance confessional and reverse angles.")]
        [PrebuildSetup(typeof(ChurchRemodelAssetsSetup))]
        public IEnumerator ChurchConfessionAndService()
        {
            var clocks = new List<GameTimeRuntime>();
            float previousDelta = Time.captureDeltaTime;
            try
            {
                Assert.That(AudioListener.volume, Is.Zero);
                Time.captureDeltaTime = 1f / 30f;
                GameSessionState.BeginNewGame();
                Assert.That(GameSessionState.TryStartGameTimeAt(658), Is.True);
                yield return SceneManager.LoadSceneAsync(SceneIds.ChurchInterior, LoadSceneMode.Single);
                ChurchInteriorRoot room = null;
                yield return WaitForChurchRemodel(() =>
                {
                    room = Object.FindAnyObjectByType<ChurchInteriorRoot>();
                    return room != null && room.IsInitialized && !SceneTransitionService.IsTransitioning;
                }, "Church service did not initialize.");
                PauseChurchRemodelClock(clocks);
                yield return ListenFromSecondRow(room);
                yield return VisitEntranceConfessional(room);
                foreach (Shot shot in ChurchServiceShots())
                    yield return CaptureChurchRemodelInteriorView(room, shot, false);
                yield return CheckChurchReturns(room);
                yield return CheckEveningService(room);
                yield return InterruptConfession(room);
                yield return StayUntilBlackout(room);
                yield return SceneManager.LoadSceneAsync(SceneIds.MainMenu, LoadSceneMode.Single);
            }
            finally
            {
                foreach (GameTimeRuntime clock in clocks) if (clock != null) clock.enabled = true;
                Time.captureDeltaTime = previousDelta;
                GameSessionState.BeginNewGame();
            }
        }

        private static IEnumerator ListenFromSecondRow(ChurchInteriorRoot room)
        {
            var seat = room.Pew;
            var reader = room.Player.Interactor;
            var motor = room.Player.Motor;
            Assert.That(seat.Plan.ActionHipPosition.x, Is.Negative);
            Assert.That(seat.Plan.ActionHipPosition.z, Is.EqualTo(-2.3f).Within(.01f));
            motor.SetInputEnabled(true);
            Vector3 aisle = seat.Plan.EntryRootPosition;
            aisle.x = -.45f;
            motor.Teleport(aisle - Vector3.forward * 1.4f);
            Physics.SyncTransforms();
            yield return null;
            yield return null;
            Assert.That(reader.ActiveInteractable, Is.Not.SameAs(seat), "Don't offer the seat through a pew.");
            motor.Teleport(aisle);
            room.CameraFollow.Snap();
            Physics.SyncTransforms();
            yield return null;
            yield return null;
            Assert.That(reader.ActiveInteractable, Is.SameAs(seat));
            reader.ActiveInteractable.Interact(reader);
            Assert.That(seat.OwnsActiveInteraction, Is.True);
            yield return WaitForChurchRemodel(() => seat.IsSeated || !seat.OwnsActiveInteraction,
                "The approach from the central aisle stalled.");
            Assert.That(seat.IsSeated, Is.True, $"Seat cancelled near {motor.transform.position}");
            SetChurchRemodelTime(660);
            yield return new WaitForSeconds(1.3f);
            var rig = room.Player.GameObject.GetComponentInChildren<Player3DAssetRegistry>();
            Assert.That(Vector3.Distance(rig.Anchors.Pelvis.position, seat.Plan.ActionHipPosition), Is.LessThan(.07f));
            Assert.That(room.Service.Sermon.IsShowing(room.Service.Cast.PreacherHead), Is.True);
            Assert.That(room.Service.Sermon.HideText || room.Confession.Occupied, Is.False);
            Assert.That(room.CameraFollow.FixedPoseCrop, Is.Zero);
            Assert.That(room.Music.IsPlaybackSuppressed, Is.True);
            if (!Application.isBatchMode) CaptureBoothUi("church-listener");
            yield return null;
            Assert.That(reader.ActiveInteractable, Is.SameAs(seat));
            reader.ActiveInteractable.Interact(reader);
            yield return WaitForChurchRemodel(() => !seat.OwnsActiveInteraction, "Could not leave the pew.");
            Assert.That(motor.InputEnabled && reader.InputEnabled, Is.True);
            Assert.That(Vector3.Distance(motor.transform.position, seat.Plan.EntryRootPosition), Is.LessThan(.1f));
            yield return null;
        }

        private static IEnumerator VisitEntranceConfessional(ChurchInteriorRoot room)
        {
            ChurchService service = room.Service;
            Assert.That(service.Schedule.Phase, Is.EqualTo(ChurchPhase.Homily));
            Assert.That(service.Cast.PreacherHead.gameObject.activeInHierarchy, Is.True);
            Assert.That(service.Cast.ConfessorHead, Is.Not.SameAs(service.Cast.PreacherHead));
            Assert.That(room.Music.IsPlaybackSuppressed, Is.True);
            Assert.That(room.Music.NormalizedGain, Is.Zero);
            PlayerMotor motor = room.Player.Motor;
            PlayerInteractor reader = room.Player.Interactor;
            ChurchConfessionInteraction stall = room.Confession;
            var rig = room.Player.GameObject.GetComponentInChildren<Player3DAssetRegistry>();
            motor.Teleport(stall.InteractionPosition - Vector3.right * .53f);
            motor.SetInputEnabled(true);
            room.CameraFollow.enabled = true;
            room.CameraFollow.Snap();
            Physics.SyncTransforms();
            yield return null;
            yield return null;
            Assert.That(reader.ActiveInteractable, Is.SameAs(stall));
            float started = Time.time;
            stall.Interact(reader);
            Assert.That(stall.Occupied, Is.True);
            bool originalFormat = GraphicsEffectsSettings.AspectRatio43Enabled;
            Assert.That(Camera.main.GetComponent<AudioReverbFilter>().decayTime, Is.GreaterThan(5f));
            Assert.That(Camera.main.GetComponent<AudioEchoFilter>().wetMix, Is.GreaterThan(.15f));
            Renderer curtain = null;
            foreach (ChurchRendererBinding binding in room.World.Registry.RendererBindings)
                if (binding.SourceName == "INT_ConfessionCurtain") curtain = binding.Renderer;
            Assert.That(curtain, Is.Not.Null);
            float closed = curtain.bounds.size.z;
            Assert.That(closed, Is.EqualTo(1.26f).Within(.015f));
            yield return WaitForChurchRemodel(() => curtain.bounds.size.z < closed * .68f,
                "The curtain must first gather at the hand.");
            // Sample after LateUpdate has solved the visible contact, not between
            // the next clip sample and the correction of the wrist.
            if (!Application.isBatchMode) yield return new WaitForEndOfFrame();
            CaptureCurrentCamera(Camera.main, SceneIds.ChurchInterior, "church-confession-pull");
            Assert.That(curtain.bounds.size.y, Is.EqualTo(2.105f).Within(.02f));
            Assert.That(curtain.bounds.max.z, Is.EqualTo(-6.14f).Within(.02f));
            if (!Application.isBatchMode)
                Assert.That(curtain.bounds.SqrDistance(rig.Anchors.LeftGrip.position), Is.LessThan(.06f * .06f),
                    $"Grip {rig.Anchors.LeftGrip.position}, curtain {curtain.bounds}");
            yield return WaitForChurchRemodel(() => curtain.bounds.size.z < closed * .17f,
                "The curtain must open before he crosses the threshold.");
            if (!Application.isBatchMode) yield return new WaitForEndOfFrame();
            CaptureCurrentCamera(Camera.main, SceneIds.ChurchInterior, "church-confession-entry");
            Assert.That(room.Music.IsPlaybackSuppressed, Is.True);
            Assert.That(curtain.bounds.size.z, Is.GreaterThan(.17f));
            yield return WaitForChurchRemodel(() => room.Music.IsFadeActive &&
                room.Music.NormalizedGain > 0f && room.Music.NormalizedGain < 1f,
                "The theme must fade in only behind the curtain.");
            Assert.That(room.CameraFollow.FixedPoseCrop, Is.InRange(.001f, .015f));
            yield return WaitForChurchRemodel(() => service.Answer.IsShowing(service.Cast.ConfessorHead),
                "The seated confessor never answered.");
            yield return null;
            yield return null;
            Assert.That(service.Sermon.HideText, Is.True);
            Assert.That(service.Sermon.SoundBarrier.Value.VolumeMultiplier, Is.LessThan(.1f));
            Assert.That(service.Sermon.SoundBarrier.Value.MaximumCutoffFrequency, Is.LessThan(500f));
            Assert.That(service.Loft.clip.name, Is.EqualTo("Response"));
            Assert.That(service.Loft.volume, Is.LessThan(.05f));
            Assert.That(service.LoftCutoff, Is.LessThan(500f));
            Assert.That(Camera.main.GetComponent<AudioReverbFilter>().enabled, Is.False);
            Assert.That(Camera.main.GetComponent<AudioEchoFilter>().enabled, Is.False);
            Assert.That(room.Music.ActiveClip.name, Is.EqualTo(ChurchMusicPlayer.TrackName));
            Assert.That(room.CameraFollow.FixedPoseActive, Is.True);
            Assert.That(curtain.bounds.size.z, Is.EqualTo(closed).Within(.001f));
            Assert.That(Time.time - started, Is.GreaterThanOrEqualTo(7.9f));
            Assert.That(room.CameraFollow.FixedPoseCrop, Is.InRange(.015f, .03f));
            Assert.That(GraphicsEffectsSettings.AspectRatio43Enabled, Is.EqualTo(originalFormat));
            Assert.That(service.Answer.UseSubtitles, Is.True);
            CaptureCurrentCamera(Camera.main, SceneIds.ChurchInterior, "church-confessor-at-screen");
            Assert.That(Vector3.Distance(rig.Anchors.Pelvis.position, new Vector3(4.94f, .488f, -6.78f)),
                Is.LessThan(.055f), "The hero must kneel inside the screen.");
            var confessor = service.Cast.ConfessorHead.GetComponentInParent<CanneryReceiverPresentation>();
            Assert.That(confessor, Is.Not.Null);
            var lenses = confessor.GlassesRoot.GetComponentInChildren<MeshRenderer>();
            Assert.That(lenses.enabled, Is.True);
            Assert.That(lenses.sharedMaterial.shader.name, Is.EqualTo("Bar Promenade/Confessional Lenses"));
            // Closing time must never strand someone who entered in time.
            SetChurchRemodelTime(720);
            yield return WaitForChurchRemodel(() => stall.Choosing, "Missing first reply menu.");
            yield return null;
            yield return null;
            Assert.That(service.Answer.HeldSubtitle, Is.EqualTo(LocalizationService.Get("church.confessor.listen")));
            Assert.That(room.InteractionPrompt.PromptKey, Is.Empty);
            Assert.That(stall.ChoiceCount, Is.EqualTo(4));
            Assert.That(LocalizationService.Get("church.leave"), Is.EqualTo("УЙТИ"));
            Assert.That(stall.ChoicesRect.xMin, Is.GreaterThan(80f));
            Assert.That(stall.ChoicesRect.xMax, Is.LessThan(560f));
            Assert.That(service.Answer.SubtitleBottom, Is.LessThan(stall.ChoicesRect.yMin));
            Assert.That(stall.ChoicesRect.yMax, Is.LessThan(RetroUiTheme.LogicalHeight));
            if (!Application.isBatchMode)
            {
                Assert.That(service.Answer.HasRenderedLayout, Is.True);
                Assert.That(room.InteractionPrompt.HasRenderedLayout, Is.False);
                Assert.That(service.Answer.LastRenderedPanelRect.yMax, Is.LessThan(stall.ChoicesRect.yMin));
                CaptureBoothUi("church-options-ui");
                yield return null;
                yield return null;
            }
            Assert.That(ChurchConfessionInteraction.SobInterval(95f),
                Is.LessThan(ChurchConfessionInteraction.SobInterval(12f) * .5f));
            Assert.That(ChurchConfessionInteraction.SobInterval(110f), Is.GreaterThan(14f));
            Time.captureDeltaTime = .2f;
            yield return WaitForChurchRemodel(() => room.CameraFollow.FixedPoseCrop > .105f,
                "The frame stopped closing after entry.");
            Assert.That(stall.WipeTime, Is.Negative);
            Time.captureDeltaTime = 1f / 30f;
            Renderer face = rig.FaceAtlas.Renderer;
            int baseLayers = face.sharedMaterials.Length;
            var film = new MaterialPropertyBlock();
            yield return WaitForChurchRemodel(() => stall.WipeTime >= .5f, "No reaction during the silence.");
            Assert.That(Time.time - started, Is.GreaterThan(31.5f));
            Assert.That(face.sharedMaterials.Length, Is.EqualTo(baseLayers + 1));
            face.GetPropertyBlock(film, baseLayers);
            var bead = film.GetVector("_Tear");
            Assert.That(bead.y, Is.GreaterThan(.9f));
            if (!Application.isBatchMode) CaptureBoothUi("church-tear-lid-ui");
            yield return WaitForChurchRemodel(() => stall.WipeTime >= 1.19f, "The tear never descended.");
            face.GetPropertyBlock(film, baseLayers);
            Assert.That(film.GetVector("_Tear").x, Is.GreaterThan(bead.x + .5f));
            if (!Application.isBatchMode) CaptureBoothUi("church-tear-cheek-ui");
            yield return WaitForChurchRemodel(() => stall.WipeTime >= 1.65f, "No wipe.");
            if (!Application.isBatchMode)
            {
                yield return new WaitForEndOfFrame();
                var cheek = rig.Anchors.Head.Find("face.eye.L");
                var fingers = rig.GetComponent<NpcHandPose>();
                var palm = fingers.GetAnatomicalFrame(true);
                Assert.That(rig.TryGetPart(Player3DAnatomicalPart.LeftHand, out var hand), Is.True);
                Vector3 contact = hand.Bone.position + hand.Bone.rotation * fingers.ExtendedIndexPad(true);
                Assert.That(Vector3.Distance(contact, cheek.position), Is.LessThan(.032f),
                    $"Index {contact} and eye {cheek.position}");
                Vector3 front = rig.Anchors.Mouth.up;
                Assert.That(Vector3.Dot(hand.Bone.rotation * palm.PalmNormalInHand, -front), Is.GreaterThan(.75f),
                    "The palm must face the cheek.");
                CaptureBoothUi("church-wipe-ui");
                CheckWipingHand(fingers, Camera.main);
                yield return null;
                yield return null;
            }
            Assert.That(stall.Choose(0), Is.True);
            Assert.That(stall.WipeTime, Is.Negative);
            Assert.That(face.sharedMaterials.Length, Is.EqualTo(baseLayers));
            Assert.That(stall.Choosing, Is.False);
            yield return WaitForChurchRemodel(() => service.Answer.IsShowing(reader),
                "The placeholder reply did not start.");
            var actor = rig.GetComponentInParent<Player3DCharacterPresentation>() ??
                room.Player.GameObject.GetComponentInChildren<Player3DCharacterPresentation>();
            for (int frame = 0; frame < 6; ++frame) yield return null;
            Assert.That(actor.HasSpeechFace, Is.True);
            Assert.That(actor.HasContextualFacialExpression, Is.False);
            Assert.That(service.Cast.ConfessorHead.gameObject.activeInHierarchy, Is.True);
            CaptureCurrentCamera(Camera.main, SceneIds.ChurchInterior, "church-reply-first");
            if (!Application.isBatchMode)
            {
                Assert.That(service.Answer.LastRenderedText, Is.EqualTo(LocalizationService.Get("church.reply.first")));
                Assert.That(room.InteractionPrompt.HasRenderedLayout, Is.False);
                Assert.That(service.Answer.LastRenderedPanelRect.yMax, Is.LessThan(RetroUiTheme.LogicalHeight));
                CaptureBoothUi("church-reply-ui");
            }
            Vector3 first = Camera.main.transform.position;
            for (int frame = 0; frame < 13; ++frame) yield return null;
            Assert.That(Vector3.Distance(first, Camera.main.transform.position), Is.GreaterThan(.0005f));
            yield return WaitForChurchRemodel(() => stall.Choosing, "Missing follow-up choice.");
            yield return null;
            Assert.That(service.Answer.HeldSubtitle, Is.EqualTo(LocalizationService.Get("church.confessor.begin")));
            Assert.That(stall.ChoiceCount, Is.EqualTo(4));
            Assert.That(stall.Choose(1), Is.True);
            yield return WaitForChurchRemodel(() => Camera.main.transform.position.x > 5.15f,
                "The closer reverse angle never arrived.");
            CaptureCurrentCamera(Camera.main, SceneIds.ChurchInterior, "church-reply-last");
            Assert.That(service.Answer.IsShowing(reader), Is.True);
            yield return WaitForChurchRemodel(() => !service.Answer.IsShowing(reader) && !actor.HasSpeechFace,
                "The hero must finish without restarting his replies.");
            // The accelerated capture clock is independent of the streaming
            // clip's load and unscaled music clock.
            yield return WaitForChurchRemodel(() => room.Music.NormalizedGain == 1f,
                "The streamed theme did not finish fading in.");
            // A second close-up after the dialogue must not trap him past closing.
            Time.captureDeltaTime = .2f;
            yield return WaitForChurchRemodel(() => stall.WipeTime > 2.0f, "No second gesture after the replies.");
            Time.captureDeltaTime = 1f / 30f;
            Assert.That(room.CameraFollow.FixedPoseCrop, Is.GreaterThan(.25f));
            Assert.That(actor.HasContextualFacialExpression, Is.True);
            Assert.That(face.sharedMaterials.Length, Is.EqualTo(baseLayers), "The finger must clear the tear.");
            if (!Application.isBatchMode)
            {
                CaptureBoothUi("church-waiting-ui");
                yield return new WaitForEndOfFrame();
                CheckWipingHand(rig.GetComponent<NpcHandPose>(), Camera.main);
                yield return null;
            }
            Assert.That(stall.ChoiceCount, Is.EqualTo(1));
            Assert.That(stall.PromptKey, Is.Empty);
            Assert.That(stall.CanInteract(reader), Is.False);
            stall.Interact(reader);
            Assert.That(stall.Choosing, Is.True, "Interact must not bypass the exit choice.");
            Assert.That(stall.Choose(0), Is.True);
            Assert.That(room.Music.IsPlaybackSuppressed, Is.True);
            yield return WaitForChurchRemodel(() => room.Music.IsFadeActive &&
                room.Music.NormalizedGain < 1f && room.Music.NormalizedGain > 0f,
                "The theme must fade down as the hero gets up.");
            yield return WaitForChurchRemodel(() => !stall.Occupied, "The curtain failed to release the hero.");
            yield return WaitForChurchRemodel(() => room.Music.IsPaused, "The theme did not finish fading out.");
            Assert.That(room.Music.NormalizedGain, Is.Zero);
            Assert.That(motor.InputEnabled && reader.InputEnabled, Is.True);
            Assert.That(room.CameraFollow.FixedPoseActive, Is.False);
            Assert.That(room.CameraFollow.FixedPoseCrop, Is.Zero);
            Assert.That(Camera.main.GetComponent<AudioReverbFilter>().enabled, Is.True);
            Assert.That(Camera.main.GetComponent<AudioEchoFilter>().enabled, Is.True);
            Assert.That(room.Service.Sermon.SoundBarrier, Is.Null);
            Assert.That(room.Service.Sermon.HideText, Is.False);
            Assert.That(room.Service.Loft.GetComponent<AudioLowPassFilter>().enabled, Is.False);
            Assert.That(lenses.enabled, Is.False);
            Assert.That(actor.HasContextualFacialExpression, Is.False);
            Assert.That(stall.WipeTime, Is.Negative);
            Assert.That(GraphicsEffectsSettings.AspectRatio43Enabled, Is.EqualTo(originalFormat));
            Assert.That(curtain.bounds.size.z, Is.EqualTo(closed).Within(.001f));
            Assert.That(service.Answer.IsShowing(service.Cast.ConfessorHead), Is.False);
            Assert.That(Vector3.Distance(motor.transform.position, stall.InteractionPosition), Is.LessThan(.1f));
            Assert.That(stall.CanInteract(reader), Is.False, "No new visits at noon.");
            SetChurchRemodelTime(11 * 60);
            yield return null;
            motor.SetInputEnabled(false);
            room.CameraFollow.enabled = false;
            motor.Teleport(room.Layout.PlayerSpawn);
        }

        // The finger meshes are rigidly bound to the wrist. Project the
        // original bind points plus their live curl, including imported scale.
        private static void CheckWipingHand(NpcHandPose fingers, Camera view)
        {
            float thumb = -1f, index = -1f, pinky = -1f, root = -1f;
            foreach (var hand in fingers.Hands)
            {
                if (!hand.IsLeft) continue;
                Vector3 along = hand.Hand.rotation * fingers.GetAnatomicalFrame(true).FingerDirectionInHand;
                foreach (var part in hand.Renderers)
                {
                    if (part.name != "GEO_Thumb.L" && part.name != "GEO_Finger0.L" && part.name != "GEO_Finger3.L")
                        continue;
                    Mesh mesh = part.sharedMesh;
                    var toWorld = hand.Hand.localToWorldMatrix * mesh.bindposes[Array.IndexOf(part.bones, hand.Hand)];
                    var points = mesh.vertices;
                    int grip = CharacterJointDeformation.FindShape(mesh, fingers.ShapeName);
                    var curl = new Vector3[points.Length];
                    mesh.GetBlendShapeFrameVertices(grip, mesh.GetBlendShapeFrameCount(grip) - 1, curl, null, null);
                    float weight = part.GetBlendShapeWeight(grip) * .01f;
                    for (int i = 0; i < points.Length; i++)
                    {
                        Vector3 point = toWorld.MultiplyPoint3x4(points[i] + weight * curl[i]);
                        float y = view.WorldToViewportPoint(point).y;
                        if (part.name == "GEO_Finger0.L") index = Mathf.Max(index, y);
                        else if (part.name == "GEO_Finger3.L") pinky = Mathf.Max(pinky, y);
                        else if (Vector3.Dot(point - hand.Hand.position, along) < .039f) root = Mathf.Max(root, y);
                        else thumb = Mathf.Max(thumb, y);
                    }
                }
            }
            string frame = $"Thumb {root} to {thumb}, index {index}, pinky {pinky}";
            Assert.That(root, Is.GreaterThan(0f), frame);
            Assert.That(pinky, Is.GreaterThan(0f), frame);
            Assert.That(index, Is.GreaterThan(pinky), frame);
            Assert.That(thumb, Is.GreaterThan(Mathf.Max(root, index)), frame);
        }

        private static void CaptureBoothUi(string name)
        {
            string path = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Captures",
                SceneIds.ChurchInterior, name + ".png"));
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            ScreenCapture.CaptureScreenshot(path);
        }

        private static IEnumerator InterruptConfession(ChurchInteriorRoot room)
        {
            // At closing time the stall is locked. Re-enter the next morning,
            // then interrupt the visit during the music fade.
            var stall = room.Confession;
            room.CameraFollow.enabled = true;
            room.Player.Motor.Teleport(stall.InteractionPosition);
            room.Player.Motor.SetInputEnabled(true);
            Physics.SyncTransforms();
            yield return null;
            Assert.That(stall.CanInteract(room.Player.Interactor), Is.False);
            SetChurchRemodelTime(600);
            yield return null;
            stall.Interact(room.Player.Interactor);
            Assert.That(stall.Occupied, Is.True);
            yield return WaitForChurchRemodel(() => room.Music.NormalizedGain > .2f,
                "Second visit could not resume the theme.");
            SetChurchRemodelTime(660);
            yield return null;
            Assert.That(room.Service.Loft.clip.name, Is.EqualTo("Response"));
            stall.enabled = false;
            Assert.That(stall.Occupied || room.CameraFollow.FixedPoseActive, Is.False);
            Assert.That(room.CameraFollow.FixedPoseCrop, Is.Zero);
            Assert.That(Camera.main.GetComponent<AudioReverbFilter>().enabled, Is.True);
            Assert.That(Camera.main.GetComponent<AudioEchoFilter>().enabled, Is.True);
            Assert.That(room.Service.Sermon.SoundBarrier, Is.Null);
            Assert.That(room.Service.Sermon.HideText, Is.False);
            Assert.That(room.Service.Loft.GetComponent<AudioLowPassFilter>().enabled, Is.False);
            Assert.That(room.Music.IsPlaybackSuppressed, Is.True);
            yield return WaitForChurchRemodel(() => room.Music.IsPaused, "Interrupted music did not fade out.");
            Assert.That(room.Service.Loft.volume, Is.GreaterThan(.25f),
                "The fading booth theme must leave the homily audible.");
            Assert.That(room.Music.NormalizedGain, Is.Zero);
            Assert.That(room.Player.Motor.InputEnabled && room.Player.Interactor.InputEnabled, Is.True);
        }

        [UnityTest]
        [Explicit("Stream a sleeping City during confession and check the actual bottle through blackout.")]
        public IEnumerator ChurchBlackoutPreparesStreetAndFullVodka()
        {
            var clocks = new List<GameTimeRuntime>();
            float previousDelta = Time.captureDeltaTime;
            try
            {
                Assert.That(AudioListener.volume, Is.Zero);
                Time.captureDeltaTime = 1f / 30f;
                GameSessionState.BeginNewGame();
                Assert.That(GameSessionState.TryStartGameTimeAt(658), Is.True);
                yield return SceneManager.LoadSceneAsync(SceneIds.ChurchInterior, LoadSceneMode.Single);
                ChurchInteriorRoot room = null;
                yield return WaitForChurchRemodel(() =>
                {
                    room = Object.FindAnyObjectByType<ChurchInteriorRoot>();
                    return room && room.IsInitialized && !SceneTransitionService.IsTransitioning;
                }, "Initial church entry.");
                PauseChurchRemodelClock(clocks);
                yield return StayUntilBlackout(room, capture: false);
                var city = Object.FindAnyObjectByType<CityGameRoot>();
                Assert.That(city && city.LowerDistrictReady && city.World.ChurchPlan != null, Is.True);
                const InventoryItemId vodka = InventoryItemId.VodkaBottle;
                int id = GameSessionState.VodkaBottleId;
                Assert.That(GameSessionState.TryDrinkVodkaSip(id, out _), Is.True);
                Assert.That(GameSessionState.TrySetInventoryItemEquipped(vodka, false), Is.True);
                Assert.That(GameSessionState.VodkaBottleRemainingMl, Is.LessThan(VodkaBottleState.FullMl));

                GameSessionState.EnterChurch();
                Assert.That(SceneTransitionService.RequestLoad(SceneIds.ChurchInterior), Is.True);
                yield return WaitForChurchRemodel(() => !SceneTransitionService.IsTransitioning, "Church reentry.");
                room = Object.FindAnyObjectByType<ChurchInteriorRoot>();
                Assert.That(room && room.IsInitialized && city.IsDormant, Is.True);
                PauseChurchRemodelClock(clocks);
                yield return StayUntilBlackout(room, capture: false, sleepingCity: city);
                Assert.That(city.IsDormant, Is.False);
                Assert.That(GameSessionState.GetInventoryItemCount(vodka), Is.EqualTo(1));
                Assert.That(GameSessionState.VodkaBottleId, Is.EqualTo(id));
                Assert.That(GameSessionState.BlackoutPending, Is.False);
                for (int i = 0; i < VodkaBottleState.FullBottleSipCount && !GameSessionState.BlackoutPending; i++)
                    Assert.That(GameSessionState.TryDrinkVodkaSip(id, out _), Is.True);
                Assert.That(GameSessionState.BlackoutPending, Is.True);
                Assert.That(GameSessionState.AlcoholLoad, Is.EqualTo(GameSessionState.BlackoutThreshold));
                GameSessionState.BeginNewGame();
                yield return SceneManager.LoadSceneAsync(SceneIds.MainMenu, LoadSceneMode.Single);
            }
            finally
            {
                foreach (GameTimeRuntime clock in clocks) if (clock != null) clock.enabled = true;
                Time.captureDeltaTime = previousDelta;
                GameSessionState.BeginNewGame();
            }
        }

        private static IEnumerator StayUntilBlackout(ChurchInteriorRoot room, bool capture = true, CityGameRoot sleepingCity = null)
        {
            var stall = room.Confession;
            var follow = room.CameraFollow;
            int initialMl = GameSessionState.VodkaBottleRemainingMl;
            capture &= !Application.isBatchMode;
            bool originalFormat = GraphicsEffectsSettings.AspectRatio43Enabled;
            stall.enabled = true;
            room.Player.Motor.Teleport(stall.InteractionPosition);
            Physics.SyncTransforms();
            yield return null;
            yield return null;
            Assert.That(stall.CanInteract(room.Player.Interactor), Is.True);
            stall.Interact(room.Player.Interactor);
            // Check at kneeling. The synthesized line runs on the audio clock,
            // which does not accelerate with the simulated picture clock.
            yield return WaitForChurchRemodel(() => room.Service.Answer.IsShowing(room.Service.Cast.ConfessorHead),
                "No conversation on the return visit.");
            Assert.That(follow.FixedPoseCrop, Is.InRange(.015f, .03f), "Every visit needs a fresh clock.");
            yield return WaitForChurchRemodel(() => stall.Choosing, "No choice after the confessor's line.");
            Time.captureDeltaTime = .2f;
            float pausedCrop = follow.FixedPoseCrop;
            using (GameTimeScaleRuntime.AcquirePause())
            {
                yield return null;
                yield return null;
                Assert.That(follow.FixedPoseCrop, Is.EqualTo(pausedCrop));
            }
            Assert.That(ChurchConfessionInteraction.CropAt(52f), Is.EqualTo(.25f).Within(.002f));
            Assert.That(ChurchConfessionInteraction.CropAt(90f) - ChurchConfessionInteraction.CropAt(60f),
                Is.GreaterThan(ChurchConfessionInteraction.CropAt(60f) - ChurchConfessionInteraction.CropAt(30f)));
            yield return WaitForChurchRemodel(() => follow.FixedPoseCrop >= .25f, "Did not reach 4:3.");
            if (capture) CaptureBoothUi("church-crossing");
            yield return WaitForChurchRemodel(() => follow.FixedPoseCrop >= .68f, "Stuck at 4:3.");
            if (capture) CaptureBoothUi("church-narrow");
            yield return null;
            Assert.That(stall.Choose(2), Is.True, "Silence must not restart the shot clock.");
            yield return null;
            Assert.That(stall.ChoiceCount, Is.EqualTo(1));
            yield return WaitForChurchRemodel(() => follow.FixedPoseCrop >= .95f, "The slit never closed.");
            Assert.That(SceneTransitionService.IsTransitioning, Is.False);
            Assert.That(stall.StreetPrepared, Is.True, "The street should be ready before the frame closes.");
            Assert.That(GameSessionState.VodkaBottleRemainingMl, Is.EqualTo(initialMl));
            if (sleepingCity != null) Assert.That(sleepingCity.IsDormant, Is.True);
            if (capture) CaptureBoothUi("church-slit");
            yield return WaitForChurchRemodel(() => follow.FixedPoseCrop >= 1f, "Missing black frame.");
            Assert.That(stall.Choose(0), Is.False);
            Time.captureDeltaTime = 1f / 30f;
            yield return WaitForChurchRemodel(() => SceneTransitionService.IsTransitioning, "No City transfer.");
            yield return WaitForChurchRemodel(() => !SceneTransitionService.IsTransitioning,
                "Transition did not release the player.");
            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(SceneIds.City));
            var city = Object.FindAnyObjectByType<CityGameRoot>();
            Assert.That(city && city.IsInitialized, Is.True);
            var position = city.Player.GameObject.transform.position;
            Assert.That(Vector3.Distance(position, city.World.ChurchPlan.ReturnPosition), Is.GreaterThan(25f));
            Assert.That(city.PlayerWalkableArea.Contains(position), Is.True);
            Assert.That(SessionCheckpointService.CheckpointScene, Is.EqualTo(SceneIds.City));
            Assert.That(GameSessionState.IntoxicationLevel, Is.EqualTo(80));
            Assert.That(GameSessionState.EquippedDrinkItem, Is.EqualTo(InventoryItemId.VodkaBottle));
            Assert.That(GameSessionState.VodkaBottleRemainingMl, Is.EqualTo(VodkaBottleState.FullMl));
            Assert.That(GameSessionState.DrinkOpened(InventoryItemId.VodkaBottle), Is.True);
            var drink = city.Player.GameObject.GetComponent<PlayerVodkaBottleController>();
            Assert.That(drink.ItemId, Is.EqualTo(GameSessionState.EquippedDrinkItem));
            Assert.That(drink.Phase, Is.EqualTo(PlayerVodkaBottleController.BottlePhase.Carrying));
            Assert.That(drink.Bottle != null && !drink.IsBottleConcealed, Is.True);
            Assert.That(GraphicsEffectsSettings.AspectRatio43Enabled, Is.EqualTo(originalFormat));
            yield return null;
            Assert.That(city.Player.Motor.InputEnabled && city.Player.Interactor.InputEnabled, Is.True);
            Assert.That(Camera.main.GetComponent<PlayerCameraFollow>().FixedPoseCrop, Is.Zero);
            if (capture) CaptureBoothUi("church-city");
            yield return null;
            yield return null;
        }

        private static IEnumerator CheckEveningService(ChurchInteriorRoot room)
        {
            ChurchService service = room.Service;
            foreach ((int minute, ChurchPhase phase) in new[]
            {
                (720, ChurchPhase.Dismissal), (735, ChurchPhase.Quiet), (1070, ChurchPhase.Gathering),
                (1080, ChurchPhase.Organ), (1085, ChurchPhase.OpeningChoir), (1089, ChurchPhase.Reading),
                (1095, ChurchPhase.Homily), (1096, ChurchPhase.Homily), (1097, ChurchPhase.Homily), (1113, ChurchPhase.Homily),
                (1118, ChurchPhase.Homily), (1142, ChurchPhase.Homily), (1148, ChurchPhase.Homily), (1170, ChurchPhase.Homily),
                (1191, ChurchPhase.Homily), (1192, ChurchPhase.Silence), (1194, ChurchPhase.ClosingChoir),
                (1200, ChurchPhase.Dismissal), (1215, ChurchPhase.Quiet)
            })
            {
                Assert.That(new ChurchServiceTime(minute).Phase, Is.EqualTo(phase));
                SetChurchRemodelTime(minute);
                yield return null;
                Assert.That(service.Schedule.Phase, Is.EqualTo(phase), $"Calendar {GameSessionState.GameTimeOfDayMinutes:R}");
                Assert.That(room.Music.IsPlaybackSuppressed, Is.True, "Services must never start church_theme.");
                Assert.That(service.Loft.clip != null, Is.EqualTo(service.Schedule.Playing));
                Assert.That(service.Cast.ConfessorHead.gameObject.activeInHierarchy, Is.EqualTo(
                    minute >= 1080 && minute < 1200));
                if (phase == ChurchPhase.Quiet)
                    Assert.That(service.Cast.PreacherHead.gameObject.activeInHierarchy, Is.False);
                Assert.That(service.Sermon.IsShowing(service.Cast.PreacherHead), Is.EqualTo(service.Schedule.Speaking));
                if (phase == ChurchPhase.Homily)
                {
                    Assert.That(service.Schedule.Singing, Is.True);
                    Assert.That(service.Loft.clip.name, Is.EqualTo("Response"));
                    int voices = 0;
                    for (int i = 0; i < DefaultNpcPopulation.ChurchChoirCount; ++i)
                        if (service.Schedule.Sings(i)) voices++;
                    Assert.That(voices, Is.Positive);
                    if (minute == 1095) Assert.That(voices, Is.EqualTo(1));
                    if (minute == 1096) Assert.That(voices, Is.EqualTo(2));
                    if (minute == 1097) Assert.That(voices, Is.EqualTo(3));
                    if (service.Schedule.Response >= 0) Assert.That(voices, Is.EqualTo(6));
                }
                if (minute == 1148)
                {
                    room.DayNight.RefreshImmediate();
                    Assert.That(room.Atmosphere.CandleFlames[13].BaseIntensity, Is.LessThan(1.2f));
                    yield return CaptureChurchRemodelInteriorView(room,
                        Shot.At("church-evening", new Vector3(.1f, 1.6f, -6.6f), new Vector3(0, 1.55f, 9), 60f), false);
                }
                if (minute == 1095) Assert.That(service.Schedule.Line, Is.EqualTo(4));
                if (minute == 1097) Assert.That(service.Schedule.Line, Is.EqualTo(5));
                if (minute == 1191) Assert.That(service.Schedule.Line, Is.EqualTo(59));
                if (minute == 1113 || minute == 1142 || minute == 1170)
                {
                    Assert.That(service.Loft.clip.name, Is.EqualTo("Response"));
                    Assert.That(service.Schedule.Singing && !service.Schedule.Speaking, Is.True);
                    Assert.That(service.Schedule.SongOffset, Is.EqualTo(minute == 1113 ? 98f :
                        minute == 1142 ? 214f : 326f).Within(.1f));
                }
                if (phase != ChurchPhase.OpeningChoir) continue;
                Assert.That(service.Schedule.SongOffset, Is.EqualTo(20f).Within(.1f));
                Assert.That(service.Loft.clip.name, Is.EqualTo("Introit"));
                room.DayNight.RefreshImmediate();
                yield return CaptureChurchRemodelInteriorView(room,
                    Shot.At("church-choir", new Vector3(0f, 4.4f, -6.3f), new Vector3(0f, 4.28f, -10.1f), 62f), false);
            }
        }

        private static Shot[] ChurchServiceShots() => new[]
        {
            Shot.At("church-day-ambo", new Vector3(-.9f, EyeHeight, 5.6f), new Vector3(-2.1f, 1.24f, 9.1f), 47f),
            Shot.At("church-day-pews", new Vector3(0f, 1.7f, 5f), new Vector3(.1f, 1.28f, -1f), 66f),
            Shot.At("church-day-booth", new Vector3(1.8f, EyeHeight, -7.75f), new Vector3(4.94f, 1.25f, -7.2f), 64f),
            Shot.At("church-vault-up", new Vector3(0, EyeHeight, -5.8f), new Vector3(0, 6.8f, -.5f), 72f),
            Shot.At("church-day-seat-contact", new Vector3(-.05f, .93f, 2.97f), new Vector3(1.94f, .85f, 2.2f), 59f),
        };

        private static Shot[] ChurchRemodelInteriorShots() => new[]
        {
            Shot.At("church-day-narthex-to-altar", new Vector3(0f, EyeHeight, -10.1f), new Vector3(0f, 2.5f, 8.8f), 68f),
            Shot.At("church-day-nave-vault", new Vector3(0f, EyeHeight, -5.2f), new Vector3(0f, 5.5f, 3f), 72f),
            Shot.At("church-day-north-aisle", new Vector3(-4.6f, EyeHeight, -6.6f), new Vector3(-4.8f, 2f, 6f), 64f),
            Shot.At("church-day-south-aisle", new Vector3(4.6f, EyeHeight, -5.6f), new Vector3(4.8f, 2f, 6f), 64f),
            Shot.At("church-day-confessional", new Vector3(2.3f, EyeHeight, -8f), new Vector3(4.94f, 1.2f, -7.2f), 60f),
            Shot.At("church-day-altar-rail", new Vector3(0f, EyeHeight, 6.7f), new Vector3(0f, 2.4f, 10f), 64f),
            Shot.At("church-day-organ-and-font", new Vector3(0f, EyeHeight, -6.9f), new Vector3(0f, 3f, -11.2f), 74f),
            Shot.At("church-day-west-rose-and-organ", new Vector3(2f, EyeHeight, -4f), new Vector3(0f, 4.6f, -11.8f), 68f),
            Shot.At("church-day-door-threshold", new Vector3(1.7f, 1.2f, -10.2f), new Vector3(0f, 1.1f, -12.1275f), 56f)
        };

        private static IEnumerator CaptureChurchRemodelInteriorView(ChurchInteriorRoot interior, Shot shot, bool gray, int frames = SettleFrames)
        {
            Camera camera = Camera.main;
            GameObject owner = null;
            VolumeProfile profile = null;
            try
            {
                if (gray)
                {
                    owner = new GameObject("Church Interior Grayscale");
                    Volume volume = owner.AddComponent<Volume>();
                    volume.isGlobal = true; volume.priority = 10000f;
                    profile = ScriptableObject.CreateInstance<VolumeProfile>();
                    profile.Add<ColorAdjustments>(true).saturation.Override(-100f);
                    volume.sharedProfile = profile;
                }
                camera.transform.SetPositionAndRotation(shot.Position, Quaternion.LookRotation(shot.Target - shot.Position));
                camera.fieldOfView = shot.FieldOfView;
                for (int frame = 0; frame < frames; frame++) yield return null;
                CaptureCurrentCamera(camera, SceneIds.ChurchInterior, shot.Name);
            }
            finally { if (owner != null) Object.DestroyImmediate(owner); if (profile != null) Object.DestroyImmediate(profile); }
        }

        private static void AssertChurchRemodelMetricContract(ChurchInteriorRoot interior)
        {
            ChurchInteriorLayoutPlan plan = interior.Layout;
            ChurchInteriorLayoutValidator.ValidateOrThrow(plan);
            Assert.That(plan.RoomSize.x, Is.LessThan(CityChurchPlanner.ModelWidth));
            Assert.That(plan.RoomSize.y, Is.EqualTo(CityChurchPlanner.ModelLength).Within(.001f));
            Assert.That(interior.World.Model.localScale, Is.EqualTo(Vector3.one));
            Bounds measured = new Bounds();
            bool first = true;
            foreach (Renderer renderer in interior.World.Registry.Renderers)
            {
                if (first) { measured = renderer.bounds; first = false; }
                else measured.Encapsulate(renderer.bounds);
            }
            Assert.That(first, Is.False);
            Assert.That(Vector3.Distance(measured.min, plan.ModelLocalBounds.min), Is.LessThan(.04f));
            Assert.That(Vector3.Distance(measured.max, plan.ModelLocalBounds.max), Is.LessThan(.04f));
            Assert.That(plan.Contains(new Vector3(5f, 0f, -10f)), Is.False);
            // City may be dormant or unloaded after entry, so compare against
            // the prefab's metre frame instead of retaining a destroyed scene object.
            ChurchAssetRegistry facade = ChurchResources.LoadExteriorPrefab().GetComponent<ChurchAssetRegistry>();
            ChurchAssetRegistry room = interior.World.Registry;
            Transform door = ChurchRemodelAnchor(room, "ANCHOR_Interior.Door");
            Vector3 localDoor = room.transform.InverseTransformPoint(door.position);
            Vector3 sourceDoor = facade.transform.InverseTransformPoint(facade.EntranceAnchor.position) * CityChurchPlanner.ExteriorModelScale;
            Assert.That(Vector3.Distance(ChurchInteriorLayoutPlanner.ToExteriorMetricPosition(localDoor), sourceDoor), Is.LessThan(.01f));
            foreach (string side in new[] { "North", "South" })
                for (int index = 0; index < ChurchInteriorLayoutPlanner.WindowDepths.Length; index++)
                {
                    string suffix = "Window." + side + "." + index;
                    Vector3 inner = room.transform.InverseTransformPoint(ChurchRemodelAnchor(room, "ANCHOR_Interior." + suffix).position);
                    Vector3 outer = facade.transform.InverseTransformPoint(ChurchRemodelAnchor(facade, "ANCHOR_Exterior." + suffix).position) * CityChurchPlanner.ExteriorModelScale;
                    Assert.That(Vector3.Distance(ChurchInteriorLayoutPlanner.ToExteriorMetricPosition(inner), outer), Is.LessThan(.01f), suffix);
                    Assert.That(Mathf.Abs(inner.x), Is.EqualTo(ChurchInteriorLayoutPlanner.WindowApertureX).Within(.001f));
                    Assert.That(inner.y, Is.EqualTo(ChurchInteriorLayoutPlanner.WindowCenterY).Within(.001f));
                }
            Vector3 rose = room.transform.InverseTransformPoint(ChurchRemodelAnchor(room, "ANCHOR_Interior.Rose").position);
            Vector3 roseEdge = room.transform.InverseTransformPoint(ChurchRemodelAnchor(room, "ANCHOR_Interior.Rose.Radius").position);
            Vector3 exteriorRose = facade.transform.InverseTransformPoint(ChurchRemodelAnchor(facade, "ANCHOR_Exterior.Rose").position)
                * CityChurchPlanner.ExteriorModelScale;
            Vector3 exteriorRoseEdge = facade.transform.InverseTransformPoint(ChurchRemodelAnchor(facade, "ANCHOR_Exterior.Rose.Radius").position)
                * CityChurchPlanner.ExteriorModelScale;
            Assert.That(Vector3.Distance(rose, ChurchInteriorLayoutPlanner.RoseCenter), Is.LessThan(.001f));
            Assert.That(Vector3.Distance(ChurchInteriorLayoutPlanner.ToExteriorMetricPosition(rose), exteriorRose), Is.LessThan(.001f));
            Assert.That(Vector3.Distance(ChurchInteriorLayoutPlanner.ToExteriorMetricPosition(roseEdge), exteriorRoseEdge), Is.LessThan(.001f));
            Assert.That(Vector3.Distance(rose, roseEdge) * 2f,
                Is.EqualTo(ChurchInteriorLayoutPlanner.RoseOpeningDiameter).Within(.001f));
            Assert.That(Vector3.Distance(exteriorRose, exteriorRoseEdge) * 2f,
                Is.EqualTo(ChurchInteriorLayoutPlanner.RoseOpeningDiameter).Within(.001f));
            Assert.That(facade.Dimensions.DoorWidth * CityChurchPlanner.ExteriorModelScale,
                Is.EqualTo(room.Dimensions.DoorWidth).Within(.001f));
            Assert.That(facade.Dimensions.DoorHeight * CityChurchPlanner.ExteriorModelScale,
                Is.EqualTo(room.Dimensions.DoorHeight).Within(.001f));
        }

        private static Transform ChurchRemodelAnchor(ChurchAssetRegistry registry, string name)
        {
            foreach (Transform transform in registry.GetComponentsInChildren<Transform>(true))
                if (transform.name == name) return transform;
            Assert.Fail("Missing church semantic anchor: " + name);
            return null;
        }

        private static IEnumerator WalkChurchRemodelInterior(ChurchInteriorRoot interior)
        {
            PlayerMotor motor = interior.Player.Motor;
            foreach (ChurchInteriorPathPlan path in interior.Layout.Paths)
            {
                bool alongZ = path.Bounds.height > path.Bounds.width;
                Vector3 first = new Vector3(alongZ ? path.Bounds.center.x : path.Bounds.xMin + .35f,
                    PlayerFactory.GroundedRootOffset, alongZ ? path.Bounds.yMin + .35f : path.Bounds.center.y);
                Vector3 last = new Vector3(alongZ ? path.Bounds.center.x : path.Bounds.xMax - .35f,
                    PlayerFactory.GroundedRootOffset, alongZ ? path.Bounds.yMax - .35f : path.Bounds.center.y);
                motor.Teleport(first);
                Physics.SyncTransforms();
                yield return WalkChurchGardenLeg(motor, last, path.Id);
            }
            motor.Teleport(new Vector3(0f, PlayerFactory.GroundedRootOffset, 7.4f));
            Physics.SyncTransforms();
            bool reachedSanctuary = false;
            for (int frame = 0; frame < 15; frame++)
            {
                reachedSanctuary |= motor.MoveTowardsApproachWaypoint(new Vector3(0f, 0f, 9f), .1f, .25f);
                yield return null;
            }
            motor.CancelInteractionPoseMove();
            Assert.That(reachedSanctuary, Is.False);
            Assert.That(motor.transform.position.z, Is.LessThan(interior.Layout.WalkableBounds.yMax));
            motor.TeleportPlanar(new Vector3(-5f, 0f, -10f), 0f);
            yield return null;
            Assert.That(interior.Layout.Contains(motor.transform.position, .2f), Is.True,
                "The narrower narthex remains the navigation boundary.");
            motor.Teleport(interior.Layout.PlayerSpawn);
        }

        private static void AssertChurchRemodelLightingOwnership(ChurchInteriorRoot interior)
        {
            ChurchInteriorAtmosphere atmosphere = interior.Atmosphere;
            Camera camera = Camera.main;
            Assert.That(SceneLightingPresentation.Resolve(camera), Is.SameAs(atmosphere));
            Assert.That(atmosphere.BounceRegionCount, Is.LessThanOrEqualTo(4));
            Assert.That(atmosphere.InteriorVolumeSourceCount, Is.LessThanOrEqualTo(2));
            Assert.That(atmosphere.InteriorVolumeBlockerCount, Is.LessThanOrEqualTo(24));
            Assert.That(atmosphere.HalationSourceCount, Is.LessThanOrEqualTo(16));
            Assert.That(atmosphere.Reflection, Is.Not.Null);
            Assert.That(atmosphere.Reflection.ReceiverCount, Is.GreaterThan(0));
            Assert.That(atmosphere.Reflection.ReceiverCount,
                Is.LessThanOrEqualTo(interior.World.Registry.Renderers.Count));
            Assert.That(atmosphere.Reflection.CaptureCompletedCount,
                Is.LessThanOrEqualTo(atmosphere.Reflection.CaptureCount));
            GraphicsEffectsSettings.CleanBounceEnabled = false;
            atmosphere.PrepareForCamera(camera);
            Assert.That(Shader.GetGlobalInt("_WarehouseBounceCount"), Is.Zero);
            GraphicsEffectsSettings.CleanBounceEnabled = true;
            atmosphere.PrepareForCamera(camera);
            atmosphere.enabled = false;
            Assert.That(SceneLightingPresentation.Resolve(camera), Is.Null);
            atmosphere.enabled = true;
            Assert.That(SceneLightingPresentation.Resolve(camera), Is.SameAs(atmosphere));
        }

        private static IEnumerator BeginChurchRemodelDoor(PlayerRuntime player, Component component)
        {
            PlayerDoorActionTarget action = component.GetComponent<PlayerDoorActionTarget>();
            Assert.That(action, Is.Not.Null);
            player.Motor.Teleport(action.Plan.EntryRootPosition);
            player.GameObject.transform.rotation = action.Plan.EntryRotation;
            player.Motor.SetInputEnabled(true);
            Physics.SyncTransforms();
            if (component is ChurchEntrance entrance)
            {
                Assert.That(entrance.CanInteract(player.Interactor), Is.True);
                entrance.Interact(player.Interactor);
            }
            else
            {
                ChurchExit exit = (ChurchExit)component;
                Assert.That(exit.CanInteract(player.Interactor), Is.True);
                exit.Interact(player.Interactor);
            }
            yield return WaitForChurchRemodel(() => SceneTransitionService.IsTransitioning,
                "The church door action did not complete.");
        }

        private static IEnumerator WaitForChurchRemodel(Func<bool> ready, string failure)
        {
            float deadline = Time.realtimeSinceStartup + TimeoutSeconds;
            while (!ready() && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(ready(), Is.True, failure);
        }
        private static void PauseChurchRemodelClock(List<GameTimeRuntime> paused)
        {
            GameTimeRuntime clock = Object.FindAnyObjectByType<GameTimeRuntime>();
            if (clock != null && clock.enabled) { clock.enabled = false; paused.Add(clock); }
        }
        private static void SetChurchRemodelTime(int minute)
        {
            double delta = minute - GameSessionState.GameTimeOfDayMinutes;
            if (delta < 0) delta += 24 * 60;
            GameSessionState.AdvanceGameTime((float)(delta / GameTimeState.GameMinutesPerRealSecond));
            // Advancing a double calendar by a single-precision delta can
            // land microseconds before the requested minute boundary.
            if (GameSessionState.GameTimeOfDayMinutes < minute) GameSessionState.AdvanceGameTime(.001f);
        }
    }
}
