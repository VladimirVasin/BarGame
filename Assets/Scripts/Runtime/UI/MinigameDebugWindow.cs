using System.Globalization;
using UnityEngine;
using UnityEngine.InputSystem;

namespace BarPromenade
{
    /// <summary>F9 session controls share one modal lock across locations.</summary>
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
        private GUIStyle cashStyle;
        private GUIStyle sectionStyle;
        private RetroUiTextField cashField;
        private string cashDraft;
        internal static Rect CashFieldRect => new Rect(248f, 59f, 142f, 24f);
        internal static Rect ApplyCashRect => new Rect(396f, 59f, 140f, 24f);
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
        /// Home adds its own appearance selector and city shortcut to F9.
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
            // Keep an extra digit so overlong input cannot become a valid truncated amount.
            cashField ??= new RetroUiTextField(5, singleLine: true);
            cashDraft = string.Empty;
            cashField.Open(cashDraft, autoFocus: false);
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

            if (!GameSessionState.TrySetDebugGameDay(dayNumber)) return false;
            RetroAudio.Play(RetroSfxId.UiMove);
            return true;
        }

        public bool TrySetHomeAppearance(int level)
        {
            if (!IsOpen || !homeDayController || !homeDayController.TrySetDebugAppearance(level)) return false;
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

            cashField.Tick();
            if (cashField.IsFocused) return;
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

            cashField.Close();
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

            RetroUiTheme.DrawPanel(new Rect(88f, 8f, 464f, 344f), RetroUiTheme.Panel, RetroUiTheme.BorderMuted);
            GUI.Label(new Rect(104f, 16f, 80f, 24f), LocalizationService.Get("debug.minigames.title"), titleStyle);
            GUI.Label(new Rect(184f, 16f, 272f, 24f), LocalizationService.Get("debug.minigames.hint"), footerStyle);
            if (Button(new Rect(460f, 16f, 76f, 22f), "Esc / F9")) { Close(); return; }

            Section(40f, "debug.section.hero");
            bool cashError = DrawCashControls();
            DrawIntoxicationControls();
            int appearance = DrawLevels(115f, "debug.hero_corruption", HeroCorruptionRules.FirstLevel,
                HeroCorruptionRules.LastLevel, CurrentHeroCorruptionLevel);
            if (appearance >= 0) TrySetHeroCorruptionLevel(appearance);
            if (Button(new Rect(104f, 143f, 140f, 24f), LocalizationService.Get("debug.nausea.trigger")))
                TryTriggerNausea();
            if (Button(new Rect(250f, 143f, 140f, 24f), LocalizationService.Get("debug.vomit.trigger")))
                TryTriggerVomit();
            if (Button(new Rect(396f, 143f, 140f, 24f), LocalizationService.Get("debug.hangover.trigger"),
                enabled: !GameSessionState.BlackoutPending && !GameSessionState.IsHungover))
                TryTriggerHangover();

            Section(171f, "debug.section.world");
            int day = DrawLevels(190f, "debug.day", GameSessionState.FirstDebugGameDayNumber,
                GameSessionState.LastDebugGameDayNumber, CurrentGameDayNumber,
                GameSessionState.HomeSleepAppearanceActive);
            if (day >= 0) TrySetGameDayNumber(day);
            DrawWeatherControls();

            if (homeDayController)
            {
                int preset = DrawLevels(246f, "opening.location.home", HomeApartmentDayRules.FirstDayNumber,
                    HomeApartmentDayRules.LastDayNumber, homeDayController.AppliedDayNumber);
                if (preset >= 0) TrySetHomeAppearance(preset);
            }
            else Section(246f, "debug.section.tools");
            DrawTools(homeDayController ? 274f : 265f);
            string message = cashError ? "debug.cash.invalid" : LastLaunchErrorKey;
            if (!string.IsNullOrEmpty(message))
                GUI.Label(new Rect(104f, 328f, 432f, 20f), LocalizationService.Get(message), footerStyle);
        }

        private void Section(float y, string key)
        {
            GUI.Label(new Rect(104f, y, 96f, 18f), LocalizationService.Get(key), sectionStyle);
            RetroUiTheme.FillRect(new Rect(204f, y + 9f, 332f, 1f), RetroUiTheme.BorderMuted);
        }

        private bool Button(Rect rect, string label, bool selected = false, bool enabled = true)
        {
            RetroUiTheme.DrawPanel(rect, RetroUiTheme.PanelInset, RetroUiTheme.BorderMuted);
            RetroUiTheme.DrawSelection(rect, selected);
            bool previous = GUI.enabled;
            GUI.enabled = previous && enabled;
            bool clicked = RetroUiInput.Button(rect, label, rowStyle);
            GUI.enabled = previous;
            return clicked;
        }

        private bool DrawCashControls()
        {
            GUI.Label(new Rect(104f, 59f, 140f, 24f),
                string.Format(LocalizationService.Get("drink_shop.balance"), GameSessionState.CashBalance), hintStyle);
            RetroUiTheme.DrawPanel(CashFieldRect, RetroUiTheme.Ink,
                cashField.IsFocused ? RetroUiTheme.AccentPale : RetroUiTheme.BorderMuted);
            cashDraft = cashField.Draw(CashFieldRect, cashDraft, cashStyle, out bool submit, out _);
            if (cashDraft.Length == 0 && !cashField.IsFocused)
                GUI.Label(CashFieldRect, LocalizationService.Get("debug.cash.placeholder"), footerStyle);
            bool valid = int.TryParse(cashDraft, NumberStyles.None, CultureInfo.InvariantCulture, out int amount)
                && cashDraft.Length <= 4 && amount <= GameSessionState.MaxDebugCash;
            bool apply = Button(ApplyCashRect, LocalizationService.Get("debug.cash.apply"), enabled: valid);
            if ((apply || submit) && valid && IsOpen && !HomeApartmentDayController.IsHomeBusy(home) &&
                GameSessionState.TrySetDebugCash(amount))
            {
                cashDraft = string.Empty;
                LastLaunchErrorKey = string.Empty;
                RetroAudio.Play(RetroSfxId.UiConfirm);
            }
            return !valid && cashDraft.Length != 0;
        }

        private void DrawIntoxicationControls()
        {
            int level = GameSessionState.IntoxicationLevel;
            if (Button(new Rect(104f, 87f, 76f, 24f), "←  −20", enabled: level > 0))
                TryAdjustIntoxication(-IntoxicationStep);
            GUI.Label(new Rect(180f, 87f, 280f, 24f),
                string.Format(LocalizationService.Get("drinking.intoxication"), level) +
                $"   Падение {GameSessionState.FallPressure:0.0}", hintStyle);
            if (Button(new Rect(460f, 87f, 76f, 24f), "+20  →", enabled: level < 100))
                TryAdjustIntoxication(IntoxicationStep);
        }

        private int DrawLevels(float y, string key, int first, int last, int current, bool allowRefresh = false)
        {
            int selection = -1;
            GUI.Label(new Rect(104f, y, 86f, 24f), LocalizationService.Get(key), hintStyle);
            for (int level = first; level <= last; level++)
            {
                var rect = new Rect(190f + (level - first) * 50f, y, 46f, 24f);
                if (Button(rect, level.ToString(), level == current, level != current || allowRefresh))
                    selection = level;
            }
            return selection;
        }

        private void DrawWeatherControls()
        {
            GUI.Label(new Rect(104f, 218f, 86f, 24f), LocalizationService.Get("debug.weather.title"), hintStyle);
            for (int index = 0; index < WeatherModes.Length; index++)
            {
                var mode = WeatherModes[index];
                bool selected = mode.Kind == GameSessionState.DebugWeatherOverride;
                var button = new Rect(190f + 70f * index, 218f, 66f, 24f);
                if (Button(button, LocalizationService.Get(weatherIsSnow ? mode.SnowKey : mode.RainKey), selected, !selected))
                    TrySetWeather(mode.Kind);
            }
        }

        private void DrawTools(float y)
        {
            bool speed = GameTimeScaleRuntime.DebugSpeedSelectionEnabled;
            if (Button(new Rect(104f, y, 213f, 24f),
                (speed ? "[X] " : "[ ] ") + LocalizationService.Get("debug.speed_selection"), speed))
            {
                GameTimeScaleRuntime.SetDebugSpeedSelectionEnabled(!speed);
                RetroAudio.Play(RetroSfxId.UiMove);
            }
            bool coordinates = PlayerCoordinatesHud.CoordinatesEnabled;
            if (Button(new Rect(323f, y, 213f, 24f),
                (coordinates ? "[X] " : "[ ] ") + LocalizationService.Get("debug.player_coordinates"), coordinates))
            {
                PlayerCoordinatesHud.CoordinatesEnabled = !coordinates;
                RetroAudio.Play(RetroSfxId.UiMove);
            }

            var map = new Rect(104f, y + 28f, cannery != null ? 213f : 432f, 24f);
            if (cityMap != null)
            {
                string key = DebugTeleportEnabled ? "debug.teleport.enabled" : "debug.teleport.disabled";
                if (Button(map, LocalizationService.Get(key), DebugTeleportEnabled)) ToggleDebugTeleport();
            }
            else if (homeCityShortcut != null && Button(map, LocalizationService.Get("debug.home.skip_to_city")))
                TrySkipHomeToCityMap();
            if (cannery != null && Button(new Rect(323f, y + 28f, 213f, 24f),
                LocalizationService.Get("debug.cannery.spawn_loaded"), enabled: CanSpawnLoadedCanneryTruck))
                TrySpawnLoadedCanneryTruck();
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

            titleStyle = RetroUiTheme.CreateLabelStyle(16, TextAnchor.MiddleLeft, RetroUiTheme.Text, true);
            sectionStyle = RetroUiTheme.CreateLabelStyle(11, TextAnchor.MiddleLeft, RetroUiTheme.AccentPale, true);
            hintStyle = RetroUiTheme.CreateLabelStyle(11, TextAnchor.MiddleCenter, RetroUiTheme.Text);
            rowStyle = RetroUiTheme.CreateButtonStyle(11, TextAnchor.MiddleCenter, RetroUiTheme.Text);
            cashStyle = RetroUiTheme.CreateLabelStyle(12, TextAnchor.MiddleLeft, RetroUiTheme.Text);
            cashStyle.padding = new RectOffset(8, 8, 0, 0);
            footerStyle = RetroUiTheme.CreateLabelStyle(10, TextAnchor.MiddleCenter, RetroUiTheme.Muted);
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
