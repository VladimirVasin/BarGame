using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace BarPromenade.Tests.PlayMode
{
    public sealed class TechnicalLifecyclePlayModeTests
    {
        private const float DeadlineSeconds = 60f;

        [UnityTearDown]
        public IEnumerator Cleanup()
        {
            RuntimePerformanceCapture.StopCapture();
            float deadline = Time.realtimeSinceStartup + DeadlineSeconds;
            while ((SceneTransitionService.IsTransitioning || AreaTravelService.IsTraveling) &&
                   Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(SceneTransitionService.IsTransitioning || AreaTravelService.IsTraveling, Is.False);
            const string cleanupName = "Technical Lifecycle Cleanup";
            Scene blank = SceneManager.GetSceneByName(cleanupName);
            if (!blank.IsValid()) blank = SceneManager.CreateScene(cleanupName);
            SceneManager.SetActiveScene(blank);
            for (int i = SceneManager.sceneCount - 1; i >= 0; i--)
            {
                Scene scene = SceneManager.GetSceneAt(i);
                if (scene != blank && (AreaSceneCatalog.TryGetArea(scene.name, out _) ||
                    scene.name == SceneIds.AreaLoading || scene.name == SceneIds.MainMenu ||
                    scene.name == SceneIds.HomeInterior))
                    yield return SceneManager.UnloadSceneAsync(scene);
            }
            GameSessionState.BeginNewGame();
        }

        [UnityTest]
        public IEnumerator DebugWorldStart_FromStartMenuLandsAtTheVillageLaneFootWithARunningClock()
        {
            yield return SceneManager.LoadSceneAsync(SceneIds.MainMenu, LoadSceneMode.Single);
            StartMenuRoot menu = Object.FindAnyObjectByType<StartMenuRoot>();
            Assert.That(menu, Is.Not.Null, "The launch scene must install the start card.");
            Assert.That(Object.FindAnyObjectByType<MainMenuRoot>(), Is.Null,
                "The launch card must await an explicit story or Debug selection.");
            Assert.That(menu.BackdropCamera, Is.Not.Null);
            Assert.That(menu.SelectedOption, Is.EqualTo(StartMenuOption.NewGame));
            // A missing key renders as itself and nothing else notices.
            Assert.That(LocalizationService.Get("opening.new_game"),
                Is.Not.EqualTo("opening.new_game"));
            Assert.That(LocalizationService.Get("opening.quit"), Is.Not.EqualTo("opening.quit"));

            yield return CaptureStartMenuPages(menu);
            Assert.That(menu.OpenDebugMenu(), Is.True);
            Assert.That(menu.ConfirmSelection(), Is.True);
            Assert.That(menu.IsChoosingStartTime, Is.True);
            Assert.That(menu.ConfirmSelection(), Is.True);
            Assert.That(menu.IsChoosingLocation, Is.True);
            Assert.That(menu.SelectedLocation, Is.EqualTo(NewGameLocation.AlpineVillage));
            Assert.That(menu.IsStartingNewGame, Is.False);
            Assert.That(GameSessionState.IsGameTimeRunning, Is.False, "The picker is still the waiting start card.");
            Assert.That(AreaTravelService.IsTraveling || SceneTransitionService.IsTransitioning, Is.False);
            Assert.That(menu.ConfirmSelection(), Is.True);
            Assert.That(menu.ConfirmSelection(), Is.False, "A second click must not travel twice.");
            AssertFreshStart();

            bool sawLoadingScreen = false;
            float deadline = Time.realtimeSinceStartup + DeadlineSeconds;
            while (AreaTravelService.IsTraveling && Time.realtimeSinceStartup < deadline)
            {
                sawLoadingScreen |= Object.FindAnyObjectByType<AreaLoadingRoot>() != null;
                yield return null;
            }

            Assert.That(AreaTravelService.IsTraveling, Is.False, "The village never finished loading.");
            Assert.That(sawLoadingScreen, Is.True, "New Game must travel through the loading screen.");
            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(SceneIds.AlpineVillage));

            AlpineVillageRoot village = Object.FindAnyObjectByType<AlpineVillageRoot>();
            Assert.That(village, Is.Not.Null);
            Assert.That(village.IsInitialized, Is.True);
            Assert.That(village.HadAreaArrival, Is.True);
            Assert.That(village.ArrivalToken, Is.EqualTo(AreaArrivalToken.Default));

            Transform hero = village.Player.GameObject.transform;
            Vector3 offset = hero.position - village.Plan.SpawnPosition;
            offset.y = 0f;
            Assert.That(offset.magnitude, Is.LessThan(0.5f),
                "He stands at the lane foot, not on the cableway platform.");
            Assert.That(Vector3.Dot(hero.forward, village.Plan.SpawnForward),
                Is.GreaterThan(0.99f), "He faces uphill at the mother's house.");
            Assert.That(GameSessionState.IsRidingAVehicle, Is.False,
                "There is no cabin and no ride: he is simply there.");

            // The loading screen's own seconds are game minutes until the
            // composition pause lands, so the hour is pinned and the minute is not.
            Assert.That(GameSessionState.IsGameTimeRunning, Is.True);
            Assert.That(GameSessionState.GameHour, Is.EqualTo(7));
            Assert.That(GameSessionState.GameTimeOfDayMinutes, Is.InRange(460d, 480d));
        }

        private static readonly NewGameLocation[] SelectedStarts =
            { NewGameLocation.City, NewGameLocation.Ridge, NewGameLocation.Cannery, NewGameLocation.Home, NewGameLocation.SkiLodge };

        [UnityTest]
        public IEnumerator DebugWorldStart_UsesSelectedArrivalWithoutTheStoryOpening(
            [ValueSource(nameof(SelectedStarts))] NewGameLocation location)
        {
            yield return SceneManager.LoadSceneAsync(SceneIds.MainMenu, LoadSceneMode.Single);
            StartMenuRoot menu = Object.FindAnyObjectByType<StartMenuRoot>();
            Assert.That(menu, Is.Not.Null);
            if (location == NewGameLocation.SkiLodge)
                yield return CaptureStartMenuPages(menu, location);
            Assert.That(menu.OpenDebugMenu(), Is.True);
            Assert.That(menu.ConfirmSelection(), Is.True);
            Assert.That(menu.IsChoosingStartTime, Is.True);
            Assert.That(menu.ConfirmSelection(), Is.True);
            Assert.That(menu.SelectLocation(location), Is.True);
            Assert.That(menu.SelectedLocation, Is.EqualTo(location));
            Assert.That(menu.IsChoosingLocation, Is.True);
            Assert.That(GameSessionState.IsGameTimeRunning, Is.False);
            Assert.That(GameSessionState.HasInventoryItem(InventoryItemId.ChestFlashlight), Is.False);
            // A preview cannot become a continuation of state dirtied while the menu was open.
            GameSessionState.UpdateNeeds(55, 30);
            GameSessionState.PrepareHomeArrival(HomeArrivalKind.OpeningSleep);
            Assert.That(menu.ConfirmSelection(), Is.True);
            Assert.That(menu.ConfirmSelection(), Is.False);
            AssertFreshStart();

            bool sawAreaLoading = false, sawDoorTransition = false;
            float deadline = Time.realtimeSinceStartup + DeadlineSeconds;
            while ((AreaTravelService.IsTraveling || SceneTransitionService.IsTransitioning) &&
                Time.realtimeSinceStartup < deadline)
            {
                sawAreaLoading |= Object.FindAnyObjectByType<AreaLoadingRoot>() != null;
                sawDoorTransition |= SceneManager.GetActiveScene().name == SceneIds.DoorTransition;
                yield return null;
            }
            Assert.That(AreaTravelService.IsTraveling || SceneTransitionService.IsTransitioning, Is.False);
            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(NewGameLocationCatalog.SceneName(location)));
            Assert.That(Object.FindAnyObjectByType<MainMenuRoot>(), Is.Null);
            Assert.That(Object.FindAnyObjectByType<HomeOpeningController>(), Is.Null);
            Assert.That(sawDoorTransition, Is.False, "Choosing a start is not passing through a door.");
            Assert.That(GameSessionState.IsRidingAVehicle, Is.False);
            Assert.That(GameSessionState.FerrymanRide, Is.EqualTo(LastRouteFerrymanRideStage.NotTaken));
            Assert.That(GameSessionState.GameDayNumber, Is.EqualTo(1));
            Assert.That(GameSessionState.IsGameTimeRunning, Is.True);

            if (location == NewGameLocation.City || location == NewGameLocation.Ridge)
            {
                Assert.That(sawAreaLoading, Is.True);
                CityGameRoot city = Object.FindAnyObjectByType<CityGameRoot>();
                Assert.That(city.IsInitialized, Is.True);
                bool ridge = location == NewGameLocation.Ridge;
                Assert.That(city.RidgeDistrictReady, Is.EqualTo(ridge));
                Assert.That(city.LowerDistrictReady, Is.EqualTo(!ridge));
                Vector3 expected = ridge ? city.World.PlayerHome.ReturnPosition : city.World.Supermarket.ReturnPosition;
                Vector3 position = city.Player.GameObject.transform.position;
                Assert.That(Vector3.Distance(position, expected), Is.LessThan(.5f));
                Assert.That(new CityDistrictStreamingPlan(city.Layout).IsRidge(position), Is.EqualTo(ridge));
                Assert.That(city.World.WalkableArea.Contains(position, .32f), Is.True);
                Assert.That(NewGameStartService.TryConsumeArrival(location), Is.False);
            }
            else if (location == NewGameLocation.Cannery)
            {
                Assert.That(sawAreaLoading, Is.True, "City points use the shared area composition overlay.");
                CityGameRoot city = Object.FindAnyObjectByType<CityGameRoot>();
                Assert.That(city, Is.Not.Null);
                Assert.That(city.IsInitialized, Is.True);
                Assert.That(city.Cannery, Is.Not.Null);
                Vector3 local = city.Cannery.Plan.Local(city.Player.GameObject.transform.position);
                Assert.That(local.x, Is.InRange(-1.95f, -.25f), "Start in the public passage, clear of the work floor.");
                Assert.That(local.z, Is.InRange(-9f, 9f));
                Assert.That(CityFishSupplySession.HasStarted, Is.False, "A factory start is not a dock-entry event.");
            }
            else if (location == NewGameLocation.SkiLodge)
            {
                Assert.That(sawAreaLoading, Is.True, "The lodge start uses the village composition overlay.");
                AlpineVillageRoot village = Object.FindAnyObjectByType<AlpineVillageRoot>();
                Assert.That(village, Is.Not.Null);
                Assert.That(village.IsInitialized, Is.True);
                Assert.That(village.HadAreaArrival, Is.True);
                Assert.That(village.ArrivalToken, Is.EqualTo(AreaArrivalToken.Default));
                Transform hero = village.Player.GameObject.transform;
                Vector3 entrance = village.Plan.Expansion.LodgeEntrance;
                Vector3 expected = entrance - village.Plan.Expansion.LodgeForward * 3f;
                Vector3 offset = hero.position - expected;
                offset.y = 0f;
                Assert.That(offset.magnitude, Is.LessThan(.5f), "Start beside the base entrance, not at the village lane foot.");
                Assert.That(village.LodgeShelter.ContainsInterior(hero.position), Is.False);
                Vector3 towardsDoor = entrance - hero.position;
                towardsDoor.y = 0f;
                Assert.That(Vector3.Dot(hero.forward, towardsDoor.normalized), Is.GreaterThan(.99f));
                Assert.That(village.World.WalkableArea.Contains(hero.position, .32f), Is.True);
                float groundDeadline = Time.realtimeSinceStartup + 3f;
                while (!village.Player.Motor.IsGrounded && Time.realtimeSinceStartup < groundDeadline)
                    yield return null;
                Assert.That(village.Player.Motor.IsGrounded, Is.True, "The outdoor arrival must settle onto the real ground.");
                Assert.That(village.Player.Motor.InputEnabled && village.Player.Interactor.InputEnabled, Is.True);
                Assert.That(GameInput.CanRead(GameInputContext.Movement), Is.True);
                Assert.That(GameTimeScaleRuntime.IsPaused || CompositionDriver.IsComposing, Is.False);
                Assert.That(AreaTravelService.HasPendingTravel, Is.False);
                Assert.That(AreaTravelService.TryConsumeArrival(GameAreaId.AlpineVillage, out _), Is.False,
                    "The initial arrival was already consumed by the village root.");
                Assert.That(NewGameStartService.TryConsumeArrival(NewGameLocation.SkiLodge), Is.False,
                    "The lodge selection must not survive its launch.");
                yield return null;
                Assert.That(Object.FindAnyObjectByType<AreaLoadingRoot>(), Is.Null);
                if (!Application.isBatchMode && Environment.GetEnvironmentVariable("BARGAME_CAPTURE_START_MENU") == "1")
                    yield return CaptureStartMenuFrame("ski-lodge-start");
            }
            else
            {
                Assert.That(sawAreaLoading, Is.False, "Home uses its ordinary direct interior load.");
                HomeInteriorRoot home = Object.FindAnyObjectByType<HomeInteriorRoot>();
                Assert.That(home, Is.Not.Null);
                Assert.That(home.IsInitialized, Is.True);
                Assert.That(home.Arrival, Is.EqualTo(HomeArrivalKind.DebugSleep));
                Assert.That(home.Opening, Is.Null);
                Assert.That(home.AnimatedInteraction.Phase, Is.EqualTo(PlayerAnimatedInteractionPhase.Looping));
                Assert.That(home.Bed.PromptKey, Is.EqualTo(HomeBedInteraction.WakePromptKey));
                Assert.That(GameSessionState.Outfit, Is.EqualTo(default(HeroOutfit)));
                Assert.That(home.Bed.RequestWake(), Is.True);
                deadline = Time.realtimeSinceStartup + DeadlineSeconds;
                while (!home.Player.Motor.InputEnabled && Time.realtimeSinceStartup < deadline)
                    yield return null;
                Assert.That(home.Player.Motor.InputEnabled, Is.True);
                Assert.That(home.Exit, Is.Not.Null, "The regular apartment exit remains installed.");
                Assert.That(home.Exit.GetComponent<PlayerDoorActionTarget>(), Is.Not.Null);

                var equipment = home.Player.GameObject.GetComponent<PlayerChestFlashlightController>();
                Assert.That(equipment.Flashlight, Is.Null, "The debug starter lamp is off and still unallocated.");
                bool capture = Environment.GetEnvironmentVariable("BARGAME_CAPTURE_DEBUG_FLASHLIGHT") == "1";
                if (capture) AreaCaptureFixture.CaptureCurrentCamera(home.CameraFollow.Camera, "DebugFlashlight", "off");

                Assert.That(home.Inventory.Open(), Is.True);
                int lampIndex = 0;
                while (GameSessionState.InventoryItems[lampIndex].ItemId != InventoryItemId.ChestFlashlight)
                    lampIndex++;
                Assert.That(home.Inventory.SelectItem(lampIndex), Is.True);
                Assert.That(home.Inventory.UseSelected(), Is.True);
                Assert.That(home.Inventory.Close(), Is.True);
                yield return null;
                CombatChestFlashlight lamp = equipment.Flashlight;
                Assert.That(lamp, Is.Not.Null);
                Assert.That(lamp.SpotLight.isActiveAndEnabled, Is.True);
                Assert.That(lamp.SpotLight.range, Is.EqualTo(CombatChestFlashlight.Range));
                if (capture) AreaCaptureFixture.CaptureCurrentCamera(home.CameraFollow.Camera, "DebugFlashlight", "on");

                Assert.That(home.Inventory.Open(), Is.True);
                Assert.That(home.Inventory.SelectedStack.ItemId, Is.EqualTo(InventoryItemId.ChestFlashlight));
                Assert.That(home.Inventory.UseSelected(), Is.True);
                Assert.That(home.Inventory.Close(), Is.True);
                Assert.That(lamp.SpotLight.isActiveAndEnabled, Is.False);
                Assert.That(GameSessionState.GetInventoryItemCount(InventoryItemId.ChestFlashlight), Is.EqualTo(1));
            }
        }

        private static void AssertFreshStart()
        {
            Assert.That(GameSessionState.IsGameTimeRunning, Is.True);
            Assert.That(GameSessionState.GameHour, Is.EqualTo(7));
            Assert.That(GameSessionState.GameMinute, Is.EqualTo(40));
            Assert.That(GameSessionState.GameDayNumber, Is.EqualTo(1));
            Assert.That(GameSessionState.HungerLevel, Is.EqualTo(GameSessionState.DefaultHunger));
            Assert.That(GameSessionState.StressLevel, Is.EqualTo(GameSessionState.DefaultStress));
            Assert.That(GameSessionState.FatigueLevel, Is.EqualTo(GameSessionState.DefaultFatigue));
            Assert.That(GameSessionState.IntoxicationLevel, Is.Zero);
            Assert.That(GameSessionState.CashBalance, Is.EqualTo(GameSessionState.DefaultCash));
            Assert.That(GameSessionState.IsRidingAVehicle, Is.False);
            Assert.That(GameSessionState.GetInventoryItemCount(InventoryItemId.ChestFlashlight), Is.EqualTo(1));
            Assert.That(GameSessionState.IsInventoryItemEquipped(InventoryItemId.ChestFlashlight), Is.False);
            Assert.That(GameSessionState.IsWorldItemCollected(StairwellLabyrinthPuzzles.FlashlightSourceId), Is.True);
        }

        private static IEnumerator CaptureStartMenuPages(StartMenuRoot menu,
            NewGameLocation selectedLocation = NewGameLocation.AlpineVillage)
        {
            if (Application.isBatchMode || Environment.GetEnvironmentVariable("BARGAME_CAPTURE_START_MENU") != "1") yield break;
#if UNITY_EDITOR
            Type gameViewType = typeof(UnityEditor.EditorWindow).Assembly.GetType("UnityEditor.GameView");
            UnityEditor.EditorWindow gameView = UnityEditor.EditorWindow.GetWindow(gameViewType);
            gameView.Show();
            gameView.Focus();
#endif
            foreach (string language in new[] { "ru", "en" })
            {
                using (new MenuLanguageScope(language))
                {
                    Assert.That(menu.IsChoosingLocation, Is.False);
                    yield return CaptureStartMenuFrame("main-" + language);
                    Assert.That(menu.OpenDebugMenu(), Is.True);
                    yield return CaptureStartMenuFrame("debug-" + language);
                    Assert.That(menu.ConfirmSelection(), Is.True);
                    Assert.That(menu.IsChoosingStartTime, Is.True);
                    yield return CaptureStartMenuFrame("time-" + language);
                    Assert.That(menu.ConfirmSelection(), Is.True);
                    Assert.That(menu.IsChoosingLocation, Is.True);
                    Assert.That(menu.IsStartingNewGame, Is.False);
                    Assert.That(GameSessionState.IsGameTimeRunning, Is.False);
                    if (selectedLocation != menu.SelectedLocation)
                        Assert.That(menu.SelectLocation(selectedLocation), Is.True);
                    Assert.That(menu.SelectedLocation, Is.EqualTo(selectedLocation));
                    yield return CaptureStartMenuFrame(selectedLocation == NewGameLocation.SkiLodge
                        ? "locations-ski-lodge-" + language : "locations-" + language);
                    Assert.That(menu.ReturnToMainMenu(), Is.True);
                    Assert.That(menu.IsDebugMenu, Is.True);
                    Assert.That(menu.ReturnToMainMenu(), Is.True);
                    Assert.That(menu.IsDebugMenu, Is.False);
                    Assert.That(menu.SelectOption(StartMenuOption.NewGame), Is.True);
                }
            }
        }

        private static IEnumerator CaptureStartMenuFrame(string name)
        {
            for (int frame = 0; frame < 3; frame++) yield return null;
            string path = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Captures", "MainMenu", name + ".png"));
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            DateTime previous = File.Exists(path) ? File.GetLastWriteTimeUtc(path) : DateTime.MinValue;
            ScreenCapture.CaptureScreenshot(path);
            float deadline = Time.realtimeSinceStartup + 3f;
            do { yield return null; }
            while ((!File.Exists(path) || File.GetLastWriteTimeUtc(path) <= previous) && Time.realtimeSinceStartup < deadline);
            Assert.That(File.Exists(path) && File.GetLastWriteTimeUtc(path) > previous, Is.True,
                "Capture the actual Game view with OnGUI, not a camera-only substitute.");
            Debug.Log("START MENU FRAME: " + path);
        }

        [Serializable]
        private sealed class MenuCatalog { public MenuEntry[] entries = Array.Empty<MenuEntry>(); }
        [Serializable]
        private sealed class MenuEntry { public string key = string.Empty; public string value = string.Empty; }

        private sealed class MenuLanguageScope : IDisposable
        {
            private readonly Dictionary<string, string> values;
            private readonly Dictionary<string, string> previous = new Dictionary<string, string>();
            private readonly List<string> added = new List<string>();

            public MenuLanguageScope(string language)
            {
                LocalizationService.Get("opening.new_game");
                values = (Dictionary<string, string>)typeof(LocalizationService).GetField("Values",
                    BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
                TextAsset asset = Resources.Load<TextAsset>("Localization/" + language);
                Assert.That(asset, Is.Not.Null);
                foreach (MenuEntry entry in JsonUtility.FromJson<MenuCatalog>(asset.text).entries)
                {
                    if (!entry.key.StartsWith("opening.", StringComparison.Ordinal)) continue;
                    if (values.TryGetValue(entry.key, out string value)) previous[entry.key] = value;
                    else added.Add(entry.key);
                    values[entry.key] = entry.value;
                }
            }

            public void Dispose()
            {
                foreach (var entry in previous) values[entry.Key] = entry.Value;
                foreach (string key in added) values.Remove(key);
            }
        }

        [UnityTest]
        public IEnumerator AreaTravel_ComposesEachDestinationBeforeCompleting()
        {
            GameSessionState.BeginNewGame();
            yield return SceneManager.LoadSceneAsync(SceneIds.AreaLoading);
            var destinations = new[] { GameAreaId.MountainRoad,
                GameAreaId.AlpineVillage, GameAreaId.City };
            foreach (GameAreaId destination in destinations)
            {
                bool previousAudioPause = AudioListener.pause;
                int previousFrameInterval = OnDemandRendering.renderFrameInterval;
                Assert.That(AreaTravelService.Request(destination), Is.True);
                float deadline = Time.realtimeSinceStartup + DeadlineSeconds;
                int compositionFrames = 0;
                float lastProgress = 0f;
                while (AreaTravelService.IsTraveling && Time.realtimeSinceStartup < deadline)
                {
                    if (CompositionDriver.IsComposing)
                    {
                        compositionFrames++;
                        AreaLoadingRoot overlay = Object.FindAnyObjectByType<AreaLoadingRoot>();
                        Assert.That(overlay, Is.Not.Null, "The bar must cover partially built worlds.");
                        Assert.That(GameTimeScaleRuntime.IsPaused, Is.True);
                        Assert.That(AudioListener.pause, Is.True);
                        Assert.That(AreaTravelService.Progress, Is.GreaterThanOrEqualTo(lastProgress));
                        lastProgress = AreaTravelService.Progress;
                        if (!DestinationReady(destination))
                            Assert.That(AreaTravelService.Progress, Is.LessThan(1f));
                    }
                    yield return null;
                }

                Assert.That(AreaTravelService.IsTraveling, Is.False, "Area construction never finished.");
                Assert.That(compositionFrames, Is.GreaterThan(1), "Construction must yield under the bar.");
                Assert.That(DestinationReady(destination), Is.True);
                var map = Object.FindAnyObjectByType<CityMapController>();
                Assert.That(map, Is.Not.Null);
                Assert.That(map.IsInitialized, Is.True);
                Assert.That(map.EnsureCurrentAreaGround().Area, Is.EqualTo(destination));
                Assert.That(map.BusOverlay.IsEmpty, Is.False,
                    "The city network must be ready before the first tab selection in every area.");
                Assert.That(SceneManager.GetActiveScene().name,
                    Is.EqualTo(AreaSceneCatalog.GetSceneName(destination)));
                Assert.That(AudioListener.pause, Is.EqualTo(previousAudioPause));
                Assert.That(GameTimeScaleRuntime.IsPaused, Is.False);
                Assert.That(OnDemandRendering.renderFrameInterval, Is.EqualTo(previousFrameInterval),
                    "The finished world must restore the caller's drawing rate.");
                yield return null;
                Assert.That(Object.FindAnyObjectByType<AreaLoadingRoot>(), Is.Null);
            }

            // Opt-in measurements piggyback on this already constructed City;
            // ordinary lifecycle regressions do not incur a performance run.
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-bp-audit-capture") >= 0)
            {
                yield return CaptureAtResolution(1920, 1080);
                yield return CaptureAtResolution(3840, 2160);
            }
        }

        [UnityTest]
        public IEnumerator StoppedTransitionOwner_ReleasesGuardAndSceneQueue()
        {
            yield return SceneManager.LoadSceneAsync(SceneIds.AreaLoading);
            Assert.That(SceneTransitionService.RequestLoad(SceneIds.AreaLoading), Is.True);
            // Let the coroutine begin its preload, then remove its owner.
            yield return null;
            SceneTransitionService owner = Object.FindAnyObjectByType<SceneTransitionService>();
            Assert.That(owner, Is.Not.Null);
            owner.enabled = false;
            Assert.That(SceneTransitionService.IsTransitioning, Is.False);
            AsyncOperation following = SceneManager.LoadSceneAsync(SceneIds.AreaLoading);
            float deadline = Time.realtimeSinceStartup + DeadlineSeconds;
            while (!following.isDone && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(following.isDone, Is.True, "A held activation stranded the scene queue.");
            Object.Destroy(owner.gameObject);
        }

        private static bool DestinationReady(GameAreaId area)
        {
            switch (area)
            {
                case GameAreaId.City:
                    return Object.FindAnyObjectByType<CityGameRoot>()?.IsInitialized == true;
                case GameAreaId.MountainRoad:
                    return Object.FindAnyObjectByType<MountainRoadRoot>()?.IsInitialized == true;
                case GameAreaId.AlpineVillage:
                    return Object.FindAnyObjectByType<AlpineVillageRoot>()?.IsInitialized == true;
                default: return false;
            }
        }

        private static IEnumerator CaptureAtResolution(int width, int height)
        {
            Camera camera = Camera.main;
            Assert.That(camera, Is.Not.Null);
            Assert.That(camera.enabled, Is.True, "The production camera must render each measured frame.");
            RenderTexture previousTarget = camera.targetTexture;
            float previousAspect = camera.aspect;
            var target = new RenderTexture(width, height, 24, RenderTextureFormat.DefaultHDR)
            { name = "Lifecycle performance target", hideFlags = HideFlags.DontSave, antiAliasing = 1 };
            try
            {
                Assert.That(target.Create(), Is.True);
                camera.targetTexture = target;
                camera.aspect = width / (float)height;
                for (int i = 0; i < 5; i++) yield return null;
                Assert.That(camera.pixelWidth, Is.EqualTo(width));
                Assert.That(camera.pixelHeight, Is.EqualTo(height));
                string label = $"city-idle-offscreen-{width}x{height}";
                string directory = Path.GetFullPath(Path.Combine(Application.dataPath,
                    "..", "TestResults", "PerformanceCaptures"));
                Assert.That(RuntimePerformanceCapture.StartCapture(
                    new PerformanceCaptureOptions(SceneIds.City, label, 2, 5, 60, width, height), directory, camera), Is.True);
                float deadline = Time.realtimeSinceStartup + 20f;
                while (RuntimePerformanceCapture.IsRunning && Time.realtimeSinceStartup < deadline)
                    yield return null;
                Assert.That(RuntimePerformanceCapture.IsRunning, Is.False);
                Assert.That(RuntimePerformanceCapture.LastReportPath, Is.Not.Empty);
                PerformanceCaptureReport report = JsonUtility.FromJson<PerformanceCaptureReport>(
                    File.ReadAllText(RuntimePerformanceCapture.LastReportPath));
                Assert.That(report.reason, Is.EqualTo("completed"));
                Assert.That(report.label, Is.EqualTo(label));
                Assert.That(report.renderTarget, Is.EqualTo("render_texture"));
                Assert.That(report.resolutionMatched, Is.True);
                Assert.That(report.requestedRenderWidth, Is.EqualTo(width));
                Assert.That(report.requestedRenderHeight, Is.EqualTo(height));
                Assert.That(report.renderWidth, Is.EqualTo(width));
                Assert.That(report.renderHeight, Is.EqualTo(height));
                Assert.That(report.frameIntervalMs.sampleCount, Is.GreaterThan(0));
                Debug.Log($"Offscreen performance measurement {report.renderWidth}x{report.renderHeight}, " +
                    $"Editor screen {report.width}x{report.height}: {RuntimePerformanceCapture.LastReportPath}");
            }
            finally
            {
                RuntimePerformanceCapture.StopCapture();
                if (camera != null) { camera.targetTexture = previousTarget; camera.aspect = previousAspect; }
                target.Release();
                Object.Destroy(target);
            }
        }

        [UnityTest]
        public IEnumerator PerformanceCapture_RejectsMismatchedExplicitTargetBeforeRecording()
        {
            var host = new GameObject("Resolution rejection camera");
            var target = new RenderTexture(64, 32, 0) { hideFlags = HideFlags.DontSave };
            try
            {
                Camera camera = host.AddComponent<Camera>();
                camera.enabled = false;
                camera.targetTexture = target;
                Assert.That(camera.pixelWidth, Is.EqualTo(64));
                Assert.That(camera.pixelHeight, Is.EqualTo(32));
                string directory = Path.GetFullPath(Path.Combine(Application.dataPath,
                    "..", "TestResults", "PerformanceCaptureContracts"));
                Assert.That(RuntimePerformanceCapture.StartCapture(new PerformanceCaptureOptions(
                    SceneManager.GetActiveScene().name, "rejected target", 0, 1, 60, 128, 64), directory, camera), Is.True);
                float deadline = Time.realtimeSinceStartup + 2f;
                while (RuntimePerformanceCapture.IsRunning && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.That(RuntimePerformanceCapture.IsRunning, Is.False);
                Assert.That(RuntimePerformanceCapture.LastReportPath, Is.Not.Empty);
                PerformanceCaptureReport report = JsonUtility.FromJson<PerformanceCaptureReport>(
                    File.ReadAllText(RuntimePerformanceCapture.LastReportPath));
                Assert.That(report.reason, Is.EqualTo("resolution_mismatch"));
                Assert.That(report.resolutionMatched, Is.False);
                Assert.That(report.requestedRenderWidth, Is.EqualTo(128));
                Assert.That(report.requestedRenderHeight, Is.EqualTo(64));
                Assert.That(report.renderWidth, Is.EqualTo(64));
                Assert.That(report.renderHeight, Is.EqualTo(32));
                Assert.That(report.renderTarget, Is.EqualTo("render_texture"));
                Assert.That(report.frameIntervalMs.sampleCount, Is.Zero);
                Assert.That(report.gcAllocatedBytes.sampleCount, Is.Zero);
                Assert.That(report.measuredSeconds, Is.Zero);
            }
            finally
            {
                RuntimePerformanceCapture.StopCapture();
                Object.Destroy(host);
                target.Release();
                Object.Destroy(target);
            }
        }
    }
}
