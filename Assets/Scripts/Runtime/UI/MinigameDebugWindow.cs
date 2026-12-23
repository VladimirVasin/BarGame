using UnityEngine;
using UnityEngine.InputSystem;

namespace BarPromenade
{
    /// <summary>
    /// The F9 debug window. The bar minigames it once launched are cut
    /// from the project; what remains is the debug surface itself:
    /// intoxication adjustment, game-day/weather/hero-appearance selection, the City map's
    /// test-teleport toggle, loaded cannery truck and F8 diagnostics, under the same
    /// modal lock.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MinigameDebugWindow : MonoBehaviour
    {
        private const int IntoxicationStep = 20;
        private static readonly (WeatherKind? Kind, string RainKey, string SnowKey)[] WeatherModes =
        {
            (null, "debug.weather.auto", "debug.weather.auto"),
            (WeatherKind.Clear, "debug.weather.drizzle", "debug.weather.quiet"),
            (WeatherKind.LightRain, "debug.weather.rain", "debug.weather.snow"),
            (WeatherKind.HeavyRain, "debug.weather.downpour", "debug.weather.snowfall"),
            (WeatherKind.Thunderstorm, "debug.weather.storm", "debug.weather.blizzard")
        };

        internal static string WeatherModeKey(WeatherKind kind, bool snow)
        {
            var mode = WeatherModes[1 + (int)kind];
            return snow ? mode.SnowKey : mode.RainKey;
        }

        private readonly BarMinigameModalLock modalLock =
            new BarMinigameModalLock();

        private PlayerRuntime player;
        private PlayerCameraFollow cameraFollow;
        private IntoxicationHudView intoxicationHud;
        private CityMapController cityMap;
        private CityCanneryController cannery;
        private BarDrinkShopController drinkShop;
        private HomeInteriorRoot home;
        private HomeDebugCityMapShortcut homeCityShortcut;
        private HomeApartmentDayController homeDayController;
        private GUIStyle titleStyle;
        private GUIStyle hintStyle;
        private GUIStyle rowStyle;
        private GUIStyle weatherStyle;
        private GUIStyle footerStyle;
        private bool weatherIsSnow;
        private int inputUnlockFrame;

        public bool IsInitialized { get; private set; }
        public bool IsOpen { get; private set; }
        public string LastLaunchErrorKey { get; private set; } =
            string.Empty;
        public bool DebugTeleportEnabled =>
            cityMap != null && cityMap.DebugTeleportEnabled;
        public int CurrentGameDayNumber =>
            GameSessionState.GameDayNumber;
        private bool HasPendingApartmentDay => homeDayController != null &&
            homeDayController.AppliedDayNumber != homeDayController.PendingDayNumber;
        public int CurrentHeroCorruptionLevel =>
            GameSessionState.HeroCorruptionLevel;
        public bool CanSpawnLoadedCanneryTruck =>
            cannery != null && cannery.IsInitialized && cannery.isActiveAndEnabled;

        public void Initialize(
            PlayerRuntime playerRuntime,
            PlayerCameraFollow follow,
            IntoxicationHudView hud,
            CityMapController map = null,
            BarDrinkShopController activeDrinkShop = null,
            bool weatherIsSnow = false)
        {
            player = playerRuntime;
            cameraFollow = follow;
            intoxicationHud = hud;
            cityMap = map;
            drinkShop = activeDrinkShop;
            this.weatherIsSnow = weatherIsSnow;
            IsInitialized = player.Interactor != null;
        }

        public void BindCannery(CityCanneryController controller) => cannery = controller;

        public bool TrySpawnLoadedCanneryTruck()
        {
            if (!IsOpen) return false;
            if (!CanSpawnLoadedCanneryTruck || !cannery.TryDebugSpawnLoadedTruckNearFactory())
            {
                LastLaunchErrorKey = "debug.minigames.unavailable";
                return false;
            }

            LastLaunchErrorKey = string.Empty;
            Close(false);
            RetroAudio.Play(RetroSfxId.UiConfirm);
            return true;
        }

        /// <summary>
        /// Home shares this window's day buttons. Its former F9 shortcut
        /// becomes an explicit button, leaving one owner of the key.
        /// </summary>
        public void BindHome(
            HomeInteriorRoot homeRoot,
            HomeDebugCityMapShortcut cityShortcut,
            HomeApartmentDayController dayController = null)
        {
            home = homeRoot != null
                ? homeRoot
                : throw new System.ArgumentNullException(nameof(homeRoot));
            homeCityShortcut = cityShortcut != null
                ? cityShortcut
                : throw new System.ArgumentNullException(nameof(cityShortcut));
            homeDayController = dayController;
            homeCityShortcut.SetKeyboardShortcutEnabled(false);
            homeDayController?.BindDebugWindow(this);
        }

        public bool Open()
        {
            if (!IsInitialized ||
                IsOpen ||
                SceneTransitionService.IsTransitioning ||
                HomeApartmentDayController.IsHomeBusy(home) ||
                HasCommittedDrinkService())
            {
                LastLaunchErrorKey =
                    "debug.minigames.unavailable";
                return false;
            }

            if (!CloseOtherModalContent())
            {
                LastLaunchErrorKey =
                    "debug.minigames.unavailable";
                return false;
            }

            if (!modalLock.TryCaptureAndDisable(
                    player.Interactor,
                    cameraFollow,
                    intoxicationHud))
            {
                LastLaunchErrorKey =
                    "debug.minigames.unavailable";
                return false;
            }

            inputUnlockFrame = Time.frameCount + 1;
            LastLaunchErrorKey = string.Empty;
            IsOpen = true;
            RetroAudio.Play(RetroSfxId.UiConfirm);
            return true;
        }

        public bool Close()
        {
            return Close(true);
        }

        public bool Toggle()
        {
            return IsOpen ? Close() : Open();
        }

        public bool ToggleDebugTeleport()
        {
            if (cityMap == null)
            {
                return false;
            }

            cityMap.SetDebugTeleportEnabled(
                !cityMap.DebugTeleportEnabled);
            RetroAudio.Play(RetroSfxId.UiConfirm);
            return true;
        }

        public bool TrySetGameDayNumber(int dayNumber)
        {
            if (!IsOpen || HomeApartmentDayController.IsHomeBusy(home) ||
                dayNumber < GameSessionState.FirstDebugGameDayNumber ||
                dayNumber > GameSessionState.LastDebugGameDayNumber)
            {
                return false;
            }

            // After midnight the selected date may already be today's date
            // while the room still has yesterday's appearance.
            if (GameSessionState.TrySetDebugGameDay(dayNumber))
                homeDayController?.RefreshImmediate();
            else if (dayNumber != CurrentGameDayNumber || !HasPendingApartmentDay ||
                     !homeDayController.RefreshImmediate())
                return false;
            RetroAudio.Play(RetroSfxId.UiMove);
            return true;
        }

        internal bool TrySetWeather(WeatherKind? kind)
        {
            if (!IsOpen || HomeApartmentDayController.IsHomeBusy(home) ||
                !GameSessionState.TrySetDebugWeather(kind))
            {
                return false;
            }

            RetroAudio.Play(RetroSfxId.UiMove);
            return true;
        }

        internal bool TryTriggerHangover()
        {
            if (!IsOpen || GameSessionState.BlackoutPending || GameSessionState.IsHungover) return false;
            GameSessionState.StartHangover();
            Close(false);
            RetroAudio.Play(RetroSfxId.UiConfirm);
            return true;
        }

        public bool TrySetHeroCorruptionLevel(int level)
        {
            if (!IsOpen || HomeApartmentDayController.IsHomeBusy(home) ||
                !GameSessionState.TrySetDebugHeroCorruptionLevel(level))
                return false;
            RetroAudio.Play(RetroSfxId.UiMove);
            return true;
        }

        /// <summary>
        /// A nausea bout now, stage and clock ignored. The window holds
        /// the full-screen lock and the bout is gated on nobody holding
        /// one, so the window closes first and reopens only on refusal.
        /// </summary>
        public bool TryTriggerNausea()
        {
            if (!IsOpen)
            {
                return false;
            }

            IntoxicationStatusController status =
                GetComponent<IntoxicationStatusController>();
            if (status == null)
            {
                status = FindAnyObjectByType<IntoxicationStatusController>();
            }

            IntoxicationNauseaController nausea =
                status != null ? status.Nausea : null;
            if (nausea == null)
            {
                LastLaunchErrorKey = "debug.minigames.unavailable";
                return false;
            }

            Close(false);
            if (nausea.DebugForceBout())
            {
                return true;
            }

            Open();
            LastLaunchErrorKey = "debug.minigames.unavailable";
            return false;
        }

        /// <summary>
        /// A bout of vomiting now, the gauge skipped. The window closes
        /// first like the nausea's button: the bout takes no lock, but it
        /// borrows the interact key, which this window holds captured.
        /// </summary>
        public bool TryTriggerVomit()
        {
            if (!IsOpen)
            {
                return false;
            }

            IntoxicationStatusController status =
                GetComponent<IntoxicationStatusController>();
            if (status == null)
            {
                status = FindAnyObjectByType<IntoxicationStatusController>();
            }

            IntoxicationVomitController vomit =
                status != null ? status.Vomit : null;
            if (vomit == null)
            {
                LastLaunchErrorKey = "debug.minigames.unavailable";
                return false;
            }

            Close(false);
            if (vomit.DebugForceBout())
            {
                return true;
            }

            Open();
            LastLaunchErrorKey = "debug.minigames.unavailable";
            return false;
        }

        public bool TrySkipHomeToCityMap()
        {
            if (!IsOpen || homeCityShortcut == null ||
                HomeApartmentDayController.IsHomeBusy(home))
            {
                return false;
            }

            // Restore this window's captured inputs before the transition
            // takes ownership, so closing the window cannot unlock travel.
            Close(false);
            if (homeCityShortcut.TrySkipToCityMap())
            {
                return true;
            }

            Open();
            return false;
        }

        private void Update()
        {
            if (WasOpenLogDirectoryPressed())
            {
                if (GameDiagnosticsSnapshot.TryOpenLogDirectory())
                {
                    RetroAudio.Play(RetroSfxId.UiConfirm);
                }

                return;
            }

            if (WasSnapshotPressed())
            {
                if (GameDiagnosticsSnapshot.Capture("f8_hotkey"))
                {
                    RetroAudio.Play(RetroSfxId.UiConfirm);
                }

                return;
            }

            if (WasTogglePressed())
            {
                Toggle();
                return;
            }

            if (!IsOpen || Time.frameCount <= inputUnlockFrame)
            {
                return;
            }

            if (WasCancelPressed())
            {
                Close();
                return;
            }

            int intoxicationDelta = ReadIntoxicationDelta();
            if (intoxicationDelta != 0)
            {
                TryAdjustIntoxication(intoxicationDelta);
            }
        }

        private void OnGUI()
        {
            if (GameSessionState.BlackoutPending) return;
            using var input = RetroUiInput.Begin();
            if (!IsOpen)
            {
                return;
            }

            EnsureStyles();
            GUI.depth = -300;

            RetroUiCanvas canvas = RetroUiTheme.CalculateCanvas(
                Screen.width,
                Screen.height);
            Matrix4x4 previousMatrix =
                RetroUiTheme.BeginCanvas(canvas);
            try
            {
                DrawWindow();
            }
            finally
            {
                RetroUiTheme.EndCanvas(previousMatrix);
            }
        }

        private void OnDisable()
        {
            Close(false);
        }

        private void OnDestroy()
        {
            Close(false);
        }

        private bool Close(bool playSound)
        {
            if (!IsOpen)
            {
                return false;
            }

            IsOpen = false;
            modalLock.Restore();
            if (playSound)
            {
                RetroAudio.Play(RetroSfxId.UiCancel);
            }

            return true;
        }

        private bool CloseOtherModalContent()
        {
            if (HasCommittedDrinkService())
            {
                return false;
            }

            if (cityMap != null && cityMap.IsOpen)
            {
                cityMap.Close();
            }

            if (drinkShop != null && drinkShop.IsOpen)
            {
                drinkShop.Close();
            }

            return true;
        }

        private bool HasCommittedDrinkService()
        {
            return drinkShop != null && drinkShop.IsServing;
        }

        private void DrawWindow()
        {
            RetroUiTheme.FillRect(
                new Rect(
                    0f,
                    0f,
                    RetroUiTheme.LogicalWidth,
                    RetroUiTheme.LogicalHeight),
                RetroUiTheme.WithAlpha(
                    RetroUiTheme.Backdrop,
                    0.92f));

            Rect panel = new Rect(112f, 12f, 416f, 336f);
            RetroUiTheme.DrawPanel(
                panel,
                RetroUiTheme.Panel,
                RetroUiTheme.BorderMuted,
                false,
                0f,
                1f);
            GUI.Label(
                new Rect(132f, 30f, 376f, 25f),
                LocalizationService.Get(
                    "debug.minigames.title"),
                titleStyle);
            GUI.Label(
                new Rect(132f, 58f, 376f, 28f),
                LocalizationService.Get(
                    "debug.minigames.hint"),
                hintStyle);
            DrawIntoxicationControls();
            DrawDayControls();
            if (cityMap != null)
            {
                DrawDebugTeleportControl();
            }
            else if (homeCityShortcut != null)
            {
                DrawHomeCityShortcutControl();
            }

            DrawNauseaControl();
            DrawVomitControl();
            DrawSpeedSelectionControl();
            DrawHeroCorruptionControls();
            DrawCoordinatesControl();
            DrawHangoverControl();
            DrawWeatherControls();
            if (cannery != null) DrawCanneryTruckControl();

            if (!string.IsNullOrEmpty(LastLaunchErrorKey))
            {
                GUI.Label(
                    new Rect(132f, 331f, 376f, 14f),
                    LocalizationService.Get(LastLaunchErrorKey),
                    footerStyle);
            }
        }

        private void DrawIntoxicationControls()
        {
            int intoxication = GameSessionState.IntoxicationLevel;
            Rect decreaseButton = new Rect(132f, 96f, 64f, 24f);
            Rect valueLabel = new Rect(202f, 96f, 236f, 24f);
            Rect increaseButton = new Rect(444f, 96f, 64f, 24f);

            DrawIntoxicationButton(
                decreaseButton,
                "←  −20",
                -IntoxicationStep,
                intoxication > 0);
            GUI.Label(
                valueLabel,
                string.Format(
                    LocalizationService.Get(
                        "drinking.intoxication"),
                    intoxication) + $"   Падение {GameSessionState.FallPressure:0.0}",
                hintStyle);
            DrawIntoxicationButton(
                increaseButton,
                "+20  →",
                IntoxicationStep,
                intoxication < 100);
        }

        private void DrawSpeedSelectionControl()
        {
            bool enabled = GameTimeScaleRuntime.DebugSpeedSelectionEnabled;
            Rect button = new Rect(132f, 216f, 376f, 24f);
            RetroUiTheme.DrawPanel(button, RetroUiTheme.PanelInset, RetroUiTheme.BorderMuted);
            RetroUiTheme.DrawSelection(button, enabled);
            string label = (enabled ? "[X] " : "[ ] ") +
                LocalizationService.Get("debug.speed_selection");
            if (RetroUiInput.Button(button, label, rowStyle))
            {
                GameTimeScaleRuntime.SetDebugSpeedSelectionEnabled(!enabled);
                RetroAudio.Play(RetroSfxId.UiMove);
            }
        }

        private void DrawCoordinatesControl()
        {
            bool enabled = PlayerCoordinatesHud.CoordinatesEnabled;
            Rect button = new Rect(132f, 276f, 184f, 24f);
            RetroUiTheme.DrawPanel(button, RetroUiTheme.PanelInset, RetroUiTheme.BorderMuted);
            RetroUiTheme.DrawSelection(button, enabled);
            if (RetroUiInput.Button(button, (enabled ? "[X] " : "[ ] ") +
                    LocalizationService.Get("debug.player_coordinates"), rowStyle))
            {
                PlayerCoordinatesHud.CoordinatesEnabled = !enabled;
                RetroAudio.Play(RetroSfxId.UiMove);
            }
        }

        private void DrawHangoverControl()
        {
            Rect button = new Rect(324f, 276f, 184f, 24f);
            bool previous = GUI.enabled;
            GUI.enabled = previous && !GameSessionState.BlackoutPending && !GameSessionState.IsHungover;
            RetroUiTheme.DrawPanel(button, RetroUiTheme.PanelInset, RetroUiTheme.BorderMuted);
            if (RetroUiInput.Button(button, LocalizationService.Get("debug.hangover.trigger"), rowStyle))
                TryTriggerHangover();
            GUI.enabled = previous;
        }

        private void DrawWeatherControls()
        {
            GUI.Label(new Rect(132f, 306f, 56f, 24f),
                LocalizationService.Get("debug.weather.title"), hintStyle);
            WeatherKind? current = GameSessionState.DebugWeatherOverride;
            bool previousEnabled = GUI.enabled;
            for (int index = 0; index < WeatherModes.Length; index++)
            {
                var mode = WeatherModes[index];
                var button = new Rect(194f + 63f * index, 306f, 62f, 24f);
                bool selected = mode.Kind == current;
                RetroUiTheme.DrawPanel(button, RetroUiTheme.PanelInset, RetroUiTheme.BorderMuted);
                RetroUiTheme.DrawSelection(button, selected);
                GUI.enabled = previousEnabled && !selected;
                string key = weatherIsSnow ? mode.SnowKey : mode.RainKey;
                if (RetroUiInput.Button(button, LocalizationService.Get(key), weatherStyle))
                    TrySetWeather(mode.Kind);
                GUI.enabled = previousEnabled;
            }
        }

        private void DrawNauseaControl()
        {
            Rect button = new Rect(324f, 156f, 184f, 24f);
            RetroUiTheme.DrawPanel(
                button,
                RetroUiTheme.PanelInset,
                RetroUiTheme.BorderMuted,
                false,
                0f,
                1f);
            if (RetroUiInput.Button(
                    button,
                    LocalizationService.Get("debug.nausea.trigger"),
                    rowStyle))
            {
                TryTriggerNausea();
            }
        }

        private void DrawVomitControl()
        {
            Rect button = new Rect(324f, 186f, 184f, 24f);
            RetroUiTheme.DrawPanel(
                button,
                RetroUiTheme.PanelInset,
                RetroUiTheme.BorderMuted,
                false,
                0f,
                1f);
            if (RetroUiInput.Button(
                    button,
                    LocalizationService.Get("debug.vomit.trigger"),
                    rowStyle))
            {
                TryTriggerVomit();
            }
        }

        private void DrawDebugTeleportControl()
        {
            Rect button = new Rect(132f, 156f, 184f, 24f);
            RetroUiTheme.DrawPanel(
                button,
                RetroUiTheme.PanelInset,
                RetroUiTheme.BorderMuted,
                false,
                0f,
                1f);
            RetroUiTheme.DrawSelection(
                button,
                DebugTeleportEnabled);
            string label = LocalizationService.Get(
                DebugTeleportEnabled
                    ? "debug.teleport.enabled"
                    : "debug.teleport.disabled");
            if (RetroUiInput.Button(button, label, rowStyle))
            {
                ToggleDebugTeleport();
            }
        }

        private void DrawCanneryTruckControl()
        {
            Rect button = new Rect(132f, 186f, 184f, 24f);
            RetroUiTheme.DrawPanel(button, RetroUiTheme.PanelInset, RetroUiTheme.BorderMuted);
            bool previousEnabled = GUI.enabled;
            GUI.enabled = previousEnabled && CanSpawnLoadedCanneryTruck;
            if (RetroUiInput.Button(button, LocalizationService.Get("debug.cannery.spawn_loaded"), rowStyle))
                TrySpawnLoadedCanneryTruck();
            GUI.enabled = previousEnabled;
        }

        private void DrawDayControls()
        {
            const float buttonWidth = 39f;
            const float buttonGap = 3f;
            GUI.Label(
                new Rect(132f, 125f, 78f, 24f),
                LocalizationService.Get("debug.day"),
                hintStyle);

            for (int dayNumber =
                     GameSessionState.FirstDebugGameDayNumber;
                 dayNumber <= GameSessionState.LastDebugGameDayNumber;
                 dayNumber++)
            {
                int buttonIndex =
                    dayNumber - GameSessionState.FirstDebugGameDayNumber;
                Rect button = new Rect(
                    214f + buttonIndex * (buttonWidth + buttonGap),
                    125f,
                    buttonWidth,
                    24f);
                bool selected = dayNumber == CurrentGameDayNumber;
                RetroUiTheme.DrawPanel(
                    button,
                    RetroUiTheme.PanelInset,
                    RetroUiTheme.BorderMuted,
                    false,
                    0f,
                    1f);
                RetroUiTheme.DrawSelection(button, selected);

                bool previousEnabled = GUI.enabled;
                GUI.enabled = previousEnabled && (!selected || GameSessionState.HomeSleepAppearanceActive ||
                    HasPendingApartmentDay);
                if (RetroUiInput.Button(
                        button,
                        dayNumber.ToString(),
                        rowStyle))
                {
                    TrySetGameDayNumber(dayNumber);
                }

                GUI.enabled = previousEnabled;
            }
        }

        private void DrawHeroCorruptionControls()
        {
            GUI.Label(new Rect(132f, 246f, 78f, 24f),
                LocalizationService.Get("debug.hero_corruption"), hintStyle);
            for (int level = HeroCorruptionRules.FirstLevel;
                 level <= HeroCorruptionRules.LastLevel; level++)
            {
                Rect button = new Rect(214f + (level - HeroCorruptionRules.FirstLevel) * 42f,
                    246f, 39f, 24f);
                bool selected = level == CurrentHeroCorruptionLevel;
                RetroUiTheme.DrawPanel(button, RetroUiTheme.PanelInset, RetroUiTheme.BorderMuted);
                RetroUiTheme.DrawSelection(button, selected);
                bool previousEnabled = GUI.enabled;
                GUI.enabled = previousEnabled && !selected;
                if (RetroUiInput.Button(button, level.ToString(), rowStyle))
                    TrySetHeroCorruptionLevel(level);
                GUI.enabled = previousEnabled;
            }
        }

        private void DrawHomeCityShortcutControl()
        {
            Rect button = new Rect(132f, 156f, 184f, 24f);
            RetroUiTheme.DrawPanel(
                button,
                RetroUiTheme.PanelInset,
                RetroUiTheme.BorderMuted,
                false,
                0f,
                1f);
            if (RetroUiInput.Button(
                    button,
                    LocalizationService.Get("debug.home.skip_to_city"),
                    rowStyle))
            {
                TrySkipHomeToCityMap();
            }
        }

        private void DrawIntoxicationButton(
            Rect rect,
            string label,
            int delta,
            bool enabled)
        {
            RetroUiTheme.DrawPanel(
                rect,
                enabled
                    ? RetroUiTheme.PanelRaised
                    : RetroUiTheme.PanelInset,
                enabled
                    ? RetroUiTheme.AccentPale
                    : RetroUiTheme.BorderMuted,
                false,
                0f,
                1f);

            bool previousEnabled = GUI.enabled;
            GUI.enabled = previousEnabled && enabled;
            if (RetroUiInput.Button(rect, label, rowStyle))
            {
                TryAdjustIntoxication(delta);
            }

            GUI.enabled = previousEnabled;
        }

        private bool TryAdjustIntoxication(int delta)
        {
            if (!IsOpen || delta == 0)
            {
                return false;
            }

            int current = GameSessionState.IntoxicationLevel;
            int adjusted = Mathf.Clamp(current + delta, 0, 100);
            if (adjusted == current)
            {
                return false;
            }

            GameSessionState.UpdateDrinkingProgress(
                adjusted,
                GameSessionState.LastAlcoholicDrink,
                GameSessionState.DrinksConsumed);
            RetroAudio.Play(RetroSfxId.UiMove);
            return true;
        }

        private void EnsureStyles()
        {
            if (titleStyle != null)
            {
                return;
            }

            titleStyle = RetroUiTheme.CreateLabelStyle(
                18,
                TextAnchor.MiddleCenter,
                RetroUiTheme.Text,
                true);
            hintStyle = RetroUiTheme.CreateLabelStyle(
                10,
                TextAnchor.MiddleCenter,
                RetroUiTheme.Text,
                false,
                true);
            rowStyle = RetroUiTheme.CreateButtonStyle(
                12,
                TextAnchor.MiddleCenter,
                RetroUiTheme.Text,
                true);
            weatherStyle = new GUIStyle(rowStyle) { fontSize = 11, padding = new RectOffset(4, 4, 0, 0) };
            footerStyle = RetroUiTheme.CreateLabelStyle(
                9,
                TextAnchor.MiddleCenter,
                RetroUiTheme.Muted,
                false,
                true);
        }

        private static bool WasTogglePressed()
        {
            Keyboard keyboard = Keyboard.current;
            return keyboard != null &&
                   keyboard.f9Key.wasPressedThisFrame;
        }

        private static bool WasSnapshotPressed()
        {
            Keyboard keyboard = Keyboard.current;
            return keyboard != null &&
                   keyboard.f8Key.wasPressedThisFrame;
        }

        private static bool WasOpenLogDirectoryPressed()
        {
            Keyboard keyboard = Keyboard.current;
            return keyboard != null &&
                   keyboard.f8Key.wasPressedThisFrame &&
                   (keyboard.leftShiftKey.isPressed ||
                    keyboard.rightShiftKey.isPressed);
        }

        private static bool WasCancelPressed()
        {
            Keyboard keyboard = Keyboard.current;
            return keyboard != null &&
                   keyboard.escapeKey.wasPressedThisFrame;
        }

        private static int ReadIntoxicationDelta()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null)
            {
                return 0;
            }

            if (keyboard.leftArrowKey.wasPressedThisFrame)
            {
                return -IntoxicationStep;
            }

            if (keyboard.rightArrowKey.wasPressedThisFrame)
            {
                return IntoxicationStep;
            }

            return 0;
        }
    }
}
