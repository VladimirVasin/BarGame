using System.Collections;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace BarPromenade.Tests.PlayMode
{
    /// <summary>Real repaint/hitboxes driven by Input System devices, without native IMGUI events.</summary>
    public sealed class InputSystemUiPlayModeTests
    {
        private InputTestFixture devices;
        private Mouse mouse;
        private Keyboard keyboard;
        private GameObject probeObject, playerObject, pauseObject;
        private InputSystemUiProbe probe;
        private StartMenuRoot disabledPointerMenu;
        private bool pointerMenuWasEnabled;
        private float previousCaptureDelta;
        private string previousClipboard;
#if UNITY_EDITOR
        private UnityEditor.EditorWindow gameView, previousFocused;
        private bool createdGameView;
#endif

        [UnitySetUp]
        public IEnumerator SetUp()
        {
#if ENABLE_LEGACY_INPUT_MANAGER
            Assert.Fail("This regression must run with Input System Package only, not Both.");
#endif
            Assert.That(Application.isBatchMode, Is.False, "Run with a visible Game View: repaint is part of this contract.");
            previousCaptureDelta = Time.captureDeltaTime;
            previousClipboard = GUIUtility.systemCopyBuffer;
            Time.captureDeltaTime = 1f / 30f;
#if UNITY_EDITOR
            previousFocused = UnityEditor.EditorWindow.focusedWindow;
            System.Type viewType = typeof(UnityEditor.EditorWindow).Assembly.GetType("UnityEditor.GameView");
            Assert.That(viewType, Is.Not.Null);
            Object[] windows = Resources.FindObjectsOfTypeAll(viewType);
            createdGameView = windows.Length == 0;
            gameView = createdGameView ? UnityEditor.EditorWindow.GetWindow(viewType) : (UnityEditor.EditorWindow)windows[0];
            gameView.Show();
            gameView.Focus();
#endif
            devices = new InputTestFixture();
            devices.Setup();
            keyboard = InputSystem.AddDevice<Keyboard>();
            mouse = InputSystem.AddDevice<Mouse>();
            CombatTestStartService.TryConsumePreparationSelection(out _);
            SceneManager.LoadScene(SceneIds.MainMenu, LoadSceneMode.Single);
            yield return Frames();
            GameInput.HandleApplicationFocus(true);
            RetroUiInput.Reset();
            yield return Pointer(Vector2.zero);
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (pauseObject != null) Object.Destroy(pauseObject);
            if (playerObject != null) Object.Destroy(playerObject);
            if (probe != null) GameCursor.Release(probe);
            if (disabledPointerMenu != null) disabledPointerMenu.enabled = pointerMenuWasEnabled;
            disabledPointerMenu = null;
            if (probeObject != null) Object.Destroy(probeObject);
            yield return null;
            GameInput.HandleApplicationFocus(true);
            RetroUiInput.Reset();
            GUIUtility.systemCopyBuffer = previousClipboard;
            devices?.TearDown();
            Time.captureDeltaTime = previousCaptureDelta;
#if UNITY_EDITOR
            if (createdGameView && gameView != null) gameView.Close();
            if (previousFocused != null) previousFocused.Focus();
#endif
        }

        [UnityTest]
        public IEnumerator Pointer_UsesScaledGroupsSingleReleaseScrollAndFocusCleanup()
        {
            disabledPointerMenu = Object.FindAnyObjectByType<StartMenuRoot>();
            Assert.That(disabledPointerMenu, Is.Not.Null);
            pointerMenuWasEnabled = disabledPointerMenu.enabled;
            disabledPointerMenu.enabled = false;
            probeObject = new GameObject("Input System repaint probe");
            probe = probeObject.AddComponent<InputSystemUiProbe>();
            GameCursor.Capture(probe, CursorLockMode.None, true);
            yield return Frames();
            Assert.That(probe.Paints, Is.GreaterThan(0), "A headless stand-in cannot prove GUI input.");
            Vector2 inside = InputSystemUiProbe.WindowPoint(InputSystemUiProbe.ButtonRect.center);
            yield return Pointer(inside);
            Assert.That(Vector2.Distance(probe.LocalPointer, InputSystemUiProbe.ButtonRect.center), Is.LessThan(.5f),
                "Canvas scale and GUI.BeginGroup must share the visible hitbox.");
            yield return Pointer(inside, 1);
            Assert.That(probe.Clicks, Is.Zero, "Buttons activate on release.");
            yield return Pointer(inside);
            Assert.That(probe.Clicks, Is.EqualTo(1));
            Assert.That(probe.CoveredClicks, Is.Zero, "A release is consumed once across overlapping controls.");

            yield return Pointer(inside, 1);
            yield return Pointer(inside + Vector2.right * 200f);
            Assert.That(probe.Clicks, Is.EqualTo(1), "Release outside must cancel.");
            yield return Pointer(inside + Vector2.right * 200f, 1);
            yield return Pointer(inside);
            Assert.That(probe.Clicks, Is.EqualTo(1), "A press outside cannot become a click inside.");

            yield return Pointer(inside, 0, new Vector2(0f, 120f));
            Assert.That(probe.LastScroll.y, Is.EqualTo(-3f));
            Assert.That(probe.ScrollAfterConsume, Is.EqualTo(Vector2.zero));
            yield return Pointer(inside, 2);
            yield return Pointer(inside + Vector2.right * 12f, 2);
            Assert.That(probe.RightDrags, Is.GreaterThan(0));
            Assert.That(probe.DragAfterConsume, Is.False);
            yield return Pointer(inside);

            yield return Pointer(inside, 1);
            GameInput.HandleApplicationFocus(false);
            yield return Frames();
            GameInput.HandleApplicationFocus(true);
            yield return Pointer(inside);
            Assert.That(probe.Clicks, Is.EqualTo(1), "Focus loss discards capture and a delayed release.");
            yield return Click(inside);
            Assert.That(probe.Clicks, Is.EqualTo(2));

            yield return Pointer(inside, 1);
            probe.SkipPointerPass = true;
            yield return Pointer(inside, 1);
            yield return Frames();
            probe.SkipPointerPass = false;
            yield return Pointer(inside);
            Assert.That(probe.Clicks, Is.EqualTo(3),
                "A held press survives skipped pointer UI repaints and completes on release.");

            probe.SkipPointerPass = true;
            yield return Pointer(inside, 1);
            yield return Pointer(inside);
            yield return Frames();
            Assert.That(probe.Clicks, Is.EqualTo(3));
            probe.SkipPointerPass = false;
            yield return Frames();
            Assert.That(probe.Clicks, Is.EqualTo(4),
                "A complete click between pointer UI repaints is retained until the same rendered control consumes it.");
            yield return Frames();
            Assert.That(probe.Clicks, Is.EqualTo(4), "A buffered release activates only once.");
            Assert.That(probe.CoveredClicks, Is.Zero);
        }

        [UnityTest]
        public IEnumerator Pause_UsesItsOwnPointerContextWhileGameplayMenusAreBlocked()
        {
            playerObject = new GameObject("Pointer pause player");
            playerObject.AddComponent<CharacterController>();
            PlayerMotor motor = playerObject.AddComponent<PlayerMotor>();
            motor.Initialize(null, null);
            PlayerInteractor interactor = playerObject.AddComponent<PlayerInteractor>();
            pauseObject = new GameObject("Pointer pause menu");
            var pause = pauseObject.AddComponent<PauseMenuController>();
            pause.Initialize(new PlayerRuntime(playerObject, motor, interactor, null), null, null);
            Assert.That(pause.Open(), Is.True);
            yield return Frames();
            Assert.That(GameInput.CanRead(GameInputContext.Menu), Is.False);
            Assert.That(GameInput.CanRead(GameInputContext.PauseMenu), Is.True);
            // The resume row starts 58 px below the main page panel.
            yield return Click(LogicalWindowPoint(new Vector2(320f, 106f)));
            yield return Frames();
            Assert.That(pause.IsOpen, Is.False, "The actual pause button must remain clickable while Menu input is blocked.");
        }

        [UnityTest]
        public IEnumerator MainMenu_WindowArtworkSurvivesUnusedAssetSweep()
        {
            Time.captureDeltaTime = 0f;
            yield return Capture("main-menu-guests-before-sweep");
            AssertWindowArtworkLoaded();

            yield return Resources.UnloadUnusedAssets();
            yield return Frames();

            AssertWindowArtworkLoaded();

            StartMenuRoot menu = Object.FindAnyObjectByType<StartMenuRoot>();
            FieldInfo titleClock = typeof(StartMenuRoot).GetField("openedAt", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(menu, Is.Not.Null);
            Assert.That(titleClock, Is.Not.Null);
            double originalClock = (double)titleClock.GetValue(menu);
            Texture2D cleanPlate = ReadTitlePlate();
            try
            {
                // Let ordinary repaints and startup work run without forcing the animation clock.
                yield return new WaitForSecondsRealtime(12f);
                float leftmost = float.PositiveInfinity, rightmost = float.NegativeInfinity;
                float bottleLeft = float.PositiveInfinity, bottleRight = float.NegativeInfinity;
                for (int i = 0; i < 9; i++)
                {
                    yield return new WaitForSecondsRealtime(.55f);
                    yield return new WaitForEndOfFrame();
                    Texture2D frame = ScreenCapture.CaptureScreenshotAsTexture();
                    try
                    {
                        float bottleX = AssertTitleFigures(frame, cleanPlate, Time.unscaledTimeAsDouble - originalClock).bottleX;
                        bottleLeft = Mathf.Min(bottleLeft, bottleX);
                        bottleRight = Mathf.Max(bottleRight, bottleX);
                        float mugX = MugFoamCentreX(frame, cleanPlate);
                        leftmost = Mathf.Min(leftmost, mugX);
                        rightmost = Mathf.Max(rightmost, mugX);
                    }
                    finally { Object.Destroy(frame); }
                }
                Assert.That(rightmost - leftmost, Is.GreaterThan(4f),
                    "The painted mug must keep moving while the title is left idle.");
                Assert.That(bottleRight - bottleLeft, Is.GreaterThan(4f),
                    "The vodka bottle must swing with the seated hero's hand during real idle time.");

                double[] phases = { .1, 1.35, 3.9, 6.05, 8.8, 12.0, 13.2, 28.2, 59.95, 60.05 };
                float headHigh = float.PositiveInfinity, headLow = float.NegativeInfinity;
                foreach (double phase in phases)
                {
                    titleClock.SetValue(menu, Time.unscaledTimeAsDouble - phase);
                    yield return new WaitForEndOfFrame();
                    Texture2D frame = ScreenCapture.CaptureScreenshotAsTexture();
                    try
                    {
                        float headY = AssertTitleFigures(frame, cleanPlate, phase).headY;
                        headHigh = Mathf.Min(headHigh, headY);
                        headLow = Mathf.Max(headLow, headY);
                    }
                    finally { Object.Destroy(frame); }
                    if (phase == 6.05) yield return Capture("main-menu-guests-after-sweep");
                }
                Assert.That(headLow - headHigh, Is.GreaterThan(3f),
                    "The hero's head and supporting hand must visibly sink as the shoulders slump.");
            }
            finally
            {
                titleClock.SetValue(menu, originalClock);
                Object.Destroy(cleanPlate);
            }
        }

        private static void AssertWindowArtworkLoaded()
        {
            Texture2D[] textures = Resources.FindObjectsOfTypeAll<Texture2D>();
            Assert.That(System.Array.Exists(textures, texture => texture.name == "StartMenuBarGuests"), Is.True,
                "The visible bar must retain its guest atlas during an unused asset sweep.");
            Assert.That(System.Array.Exists(textures, texture => texture.name == "StartMenuBarWall"), Is.True,
                "The swinging sign must retain the wall artwork behind it.");
        }

        private static Texture2D ReadTitlePlate()
        {
            Texture2D plate = Resources.Load<Texture2D>("UI/StartMenuBar");
            Assert.That(plate, Is.Not.Null);
            var copy = new Texture2D(plate.width, plate.height, TextureFormat.RGB24, false);
            RenderTexture previousTarget = RenderTexture.active;
            bool previousWrite = GL.sRGBWrite;
            RenderTexture target = RenderTexture.GetTemporary(plate.width, plate.height, 0,
                RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            try
            {
                GL.sRGBWrite = QualitySettings.activeColorSpace == ColorSpace.Linear;
                Graphics.Blit(plate, target);
                RenderTexture.active = target;
                copy.ReadPixels(new Rect(0, 0, plate.width, plate.height), 0, 0);
                return copy;
            }
            finally
            {
                RenderTexture.active = previousTarget;
                GL.sRGBWrite = previousWrite;
                RenderTexture.ReleaseTemporary(target);
            }
        }

        private static (float headY, float bottleX) AssertTitleFigures(Texture2D frame, Texture2D cleanPlate, double phase)
        {
            AssertPaintVisible(frame, cleanPlate, new Rect(987, 548, 29, 27), "bartender", phase, false);
            AssertPaintVisible(frame, cleanPlate, new Rect(1381, 546, 32, 27), "left guest", phase, false);
            AssertPaintVisible(frame, cleanPlate, new Rect(1471, 548, 41, 28), "right guest", phase, false);
            Vector2 head = AssertPaintVisible(frame, cleanPlate, new Rect(1362, 639, 36, 38), "hero's bowed head and hand", phase, true);
            Vector2 bottle = AssertPaintVisible(frame, cleanPlate, new Rect(1375, 739, 36, 20), "bottle below the bench seat", phase, true);
            return (head.y, bottle.x);
        }

        private static Color SampleTitleFrame(Texture2D frame, float u, float v)
        {
            float width = Mathf.Min(frame.width, frame.height * (16f / 9f));
            float height = width * (9f / 16f);
            return frame.GetPixelBilinear(.5f + (u - .5f) * width / frame.width,
                .5f + (v - .5f) * height / frame.height);
        }

        private static float MugFoamCentreX(Texture2D frame, Texture2D cleanPlate)
        {
            float totalX = 0f;
            int count = 0;
            // Track the light ochre foam inside the board, away from the wet wall and chains.
            for (int y = 311; y <= 333; y++)
            for (int x = 1246; x <= 1295; x++)
            {
                Color c = SampleTitleFrame(frame, (x + .5f) / cleanPlate.width, 1f - (y + .5f) / cleanPlate.height);
                if (c.r < .42f || c.r - c.b < .12f) continue;
                totalX += x;
                count++;
            }
            Assert.That(count, Is.GreaterThan(15), "The foam on the mug must be visible.");
            return totalX / count;
        }

        private static Vector2 AssertPaintVisible(Texture2D frame, Texture2D cleanPlate, Rect region, string detail,
            double phase, bool lighterThanPlate)
        {
            int silhouetteSamples = 0;
            Vector2 sum = Vector2.zero;
            // Indoor faces darken the panes. Outside, the hero's hand and bottle catch the door light.
            for (float y = region.yMin; y < region.yMax; y += 2f)
            for (float x = region.xMin; x < region.xMax; x += 2f)
            {
                float u = (x + .5f) / cleanPlate.width;
                float v = 1f - (y + .5f) / cleanPlate.height;
                float difference = SampleTitleFrame(frame, u, v).r - cleanPlate.GetPixelBilinear(u, v).r;
                if ((lighterThanPlate ? difference : -difference) <= .105f) continue;
                silhouetteSamples++;
                sum += new Vector2(x, y);
            }
            Assert.That(silhouetteSamples, Is.GreaterThanOrEqualTo(14),
                $"The {detail} should be visible at phase {phase:0.00}s.");
            return sum / silhouetteSamples;
        }

        [UnityTest]
        public IEnumerator MainMenu_RainAndLightningShareTheCitySoundscape()
        {
            var menu = Object.FindAnyObjectByType<StartMenuRoot>();
            var storm = menu.GetComponentInChildren<StartMenuStorm>();
            var rain = storm.GetComponent<CityRainSoundPlayer>();
            var thunder = storm.GetComponent<CityThunderSoundPlayer>();
            Assert.That(rain.Source.isPlaying && rain.Source.loop,Is.True);
            Assert.That(rain.Source.outputAudioMixerGroup,Is.EqualTo(GameAudioMixer.AmbienceBedsGroup));
            var wind = storm.GetComponentInChildren<MountainRoadWindSoundPlayer>();
            var score = storm.GetComponentInChildren<MainMenuMusicPlayer>();
            var titleClip = Resources.Load<AudioClip>(MainMenuMusicPlayer.ResourcePath);
            var expectedClip = titleClip != null ? titleClip : Resources.Load<AudioClip>(MainMenuMusicPlayer.FallbackPath);
            Assert.That(expectedClip, Is.Not.Null);
            Assert.That(score.ActiveClip, Is.SameAs(expectedClip));
            Assert.That(score.Source.outputAudioMixerGroup, Is.EqualTo(GameAudioMixer.MusicGroup));
            Assert.That(wind.Source.outputAudioMixerGroup, Is.EqualTo(GameAudioMixer.AmbienceBedsGroup));
            var voices = thunder.GetComponentsInChildren<AudioSource>();
            var contact = storm.transform.Find("Rain on the gutter and pavement").GetComponent<AudioSource>();
            Assert.That(contact.clip,Is.Not.Null);
            Assert.That(contact.outputAudioMixerGroup,Is.EqualTo(GameAudioMixer.SfxWorldGroup));

            // Use the real menu update and IMGUI repaint. Keep both samples away from title lettering.
            yield return new WaitForEndOfFrame();
            while (storm.Flash.x > 0f) yield return new WaitForEndOfFrame();
            var quiet = ScreenCapture.CaptureScreenshotAsTexture();
            int before = thunder.StrikesPlayed;
            Texture2D flash = null;
            try
            {
                float deadline = Time.realtimeSinceStartup+35;
                while (storm.Flash.x < .15f && Time.realtimeSinceStartup < deadline)
                    yield return new WaitForEndOfFrame();
                Assert.That(thunder.StrikesPlayed,Is.EqualTo(before+1));
                flash = ScreenCapture.CaptureScreenshotAsTexture();
                float bright = SampleTitleFrame(flash,.30f,.89f).b;
                Assert.That(bright,Is.GreaterThan(SampleTitleFrame(quiet,.30f,.89f).b+.016f));
                string folder = Path.Combine(Application.dataPath,"../Captures/InputSystemUi");
                Directory.CreateDirectory(folder);
                File.WriteAllBytes(Path.Combine(folder,"street-storm.png"),flash.EncodeToPNG());
            }
            finally { Object.Destroy(quiet); if (flash) Object.Destroy(flash); }

            AudioSource roll = System.Array.Find(voices,voice => voice.clip == thunder.ActiveClip && voice.isPlaying);
            Assert.That(roll,Is.Not.Null);
            Assert.That(roll.outputAudioMixerGroup,Is.EqualTo(GameAudioMixer.SfxWorldGroup));
            float soundDeadline = Time.realtimeSinceStartup+CityThunderSoundPlayer.FarDelaySeconds+1;
            while (roll.timeSamples == 0 && Time.realtimeSinceStartup < soundDeadline) yield return null;
            Assert.That(roll.timeSamples,Is.Positive,"The scheduled rumble must start after the flash.");
            Assert.That(storm.Flash.x,Is.Zero);
            Assert.That(thunder.StrikesPlayed,Is.EqualTo(before+1));
            Assert.That(GameSessionState.IsGameTimeRunning,Is.False);
            float quietest = 1f, strongest = 0f;
            float gustDeadline = Time.realtimeSinceStartup + 18f;
            while ((quietest > .06f || strongest < .70f) && Time.realtimeSinceStartup < gustDeadline)
            {
                yield return null;
                Assert.That(wind.Strength, Is.EqualTo(storm.Gust).Within(.001f));
                quietest = Mathf.Min(quietest, wind.Strength);
                strongest = Mathf.Max(strongest, wind.Strength);
            }
            Assert.That(quietest, Is.LessThanOrEqualTo(.06f));
            Assert.That(strongest, Is.GreaterThanOrEqualTo(.70f));
            Assert.That(score.Source.loop && score.Source.isPlaying && score.Source.timeSamples > 0, Is.True);
            Assert.That(menu.OpenDebugMenu(),Is.True);
            yield return null;
            Assert.That(wind.Source.isPlaying || score.Source.isPlaying || rain.Source.isPlaying || roll.isPlaying,Is.False);
            Assert.That(menu.ReturnToMainMenu(),Is.True);
            yield return null;
            Assert.That(rain.Source.isPlaying && wind.Source.isPlaying && score.Source.isPlaying,Is.True);
        }

        [UnityTest]
        public IEnumerator MainMenu_UsesPointerKeyboardAndRussianTextWithoutLegacyInput()
        {
            StartMenuRoot menu = Object.FindAnyObjectByType<StartMenuRoot>();
            Assert.That(menu, Is.Not.Null);
            yield return Capture("main-menu-title");
            Rect debugRow = StartMenuRoot.MenuDebugRect;
            yield return Click(LogicalWindowPoint(new Vector2(debugRow.xMax - 1f, debugRow.center.y)));
            Assert.That(menu.IsDebugMenu, Is.True);
            yield return KeyPress(Key.Enter);
            Assert.That(menu.IsChoosingStartTime, Is.True);
            int before = menu.SelectedStartMinuteOfDay;
            yield return Click(LogicalWindowPoint(new Vector2(194f, 151f)));
            Assert.That(menu.SelectedStartMinuteOfDay, Is.EqualTo((before + 23 * 60) % (24 * 60)));
            yield return Click(LogicalWindowPoint(StartMenuRoot.StartTimeOptionRect(StartTimeOption.Continue).center));
            Assert.That(menu.IsChoosingLocation, Is.True);
            yield return Capture("main-menu-start-locations");
            AssertLocationRowUsesAuthoredCharcoal("main-menu-start-locations");
            yield return Click(LogicalWindowPoint(StartMenuRoot.LocationOptionRect(NewGameLocationCatalog.Count).center));
            Assert.That(menu.IsChoosingStartTime, Is.True);
            yield return KeyPress(Key.Escape);
            yield return KeyPress(Key.DownArrow);
            Assert.That(menu.SelectedOption, Is.EqualTo(StartMenuOption.CombatTest), "A stationary pointer cannot steal keyboard selection.");
            yield return KeyPress(Key.Enter);
            Assert.That(menu.IsChoosingCombatWeapon, Is.True);
            yield return KeyPress(Key.Escape);
            yield return Click(LogicalWindowPoint(StartMenuRoot.MenuVocalizerRect.center));
            Assert.That(menu.IsVocalizerActive, Is.True);
            RussianVocalizerLab lab = menu.VocalizerLab;
            lab.Phrase = string.Empty;
            yield return Click(LogicalWindowPoint(new Vector2(100f, 58f)));
            foreach (char letter in "Проверка") InputSystem.QueueTextEvent(keyboard, letter);
            yield return Frames();
            Assert.That(lab.Phrase, Is.EqualTo("Проверка"));
            Key modifier = Application.platform == RuntimePlatform.OSXEditor ? Key.LeftMeta : Key.LeftCtrl;
            yield return KeyPress(modifier, Key.A);
            GUIUtility.systemCopyBuffer = "Первая строка\nВторая строка";
            yield return KeyPress(modifier, Key.V);
            Assert.That(lab.Phrase, Is.EqualTo(GUIUtility.systemCopyBuffer), "Unicode selection/paste must use the owned text editor.");
            yield return KeyPress(Key.Backspace);
            Assert.That(lab.Phrase, Is.EqualTo("Первая строка\nВторая строк"));
            yield return KeyPress(Key.LeftArrow);
            yield return KeyPress(Key.Delete);
            Assert.That(lab.Phrase, Is.EqualTo("Первая строка\nВторая стро"), "Navigation and forward deletion must share native function-key mappings.");
            yield return Click(LogicalWindowPoint(new Vector2(320f, 159f)));
            Assert.That(lab.VoiceFilter, Is.EqualTo(RussianVocalizerLabFilter.Male));
            yield return Capture("vocalizer-input-system");
            yield return KeyPress(Key.Escape);
            Assert.That(menu.IsVocalizerActive, Is.False);
            string closedPhrase = lab.Phrase;
            InputSystem.QueueTextEvent(keyboard, 'Я');
            yield return Frames();
            Assert.That(lab.Phrase, Is.EqualTo(closedPhrase), "Closing releases the text callback.");
            yield return Capture("main-menu-input-system");
            yield return KeyPress(Key.Escape);
            Assert.That(menu.IsDebugMenu, Is.False);
            Assert.That(menu.SelectedOption, Is.EqualTo(StartMenuOption.Debug));
            yield return Capture("main-menu-title-after-debug");
            yield return KeyPress(Key.UpArrow);
            Assert.That(menu.SelectedOption, Is.EqualTo(StartMenuOption.NewGame));
        }

        [UnityTest, Category("TheaterEnding")]
        public IEnumerator DebugStart_PistolCashAndStreetAim()
        {
            const InventoryItemId pistol = InventoryItemId.CombatPistol;
            const InventoryItemId cartridge = InventoryItemId.LastCartridge;
            Assert.That(GameSessionState.HasInventoryItem(cartridge), Is.False);
            Assert.That(GameSessionState.HasInventoryItem(pistol), Is.False);
            Assert.That(NewGameStartService.TryStart(NewGameLocation.Bar, 14 * 60), Is.True);
            float deadline = Time.realtimeSinceStartup + 30f;
            while (SceneTransitionService.IsTransitioning && Time.realtimeSinceStartup < deadline)
                yield return null;
            yield return Frames();
            var bar = Object.FindAnyObjectByType<BarInteriorRoot>();
            Assert.That(bar && bar.IsInitialized, Is.True);
            Assert.That(GameSessionState.GetInventoryItemCount(pistol), Is.EqualTo(1));
            Assert.That(GameSessionState.BoughtPawnshopPistol, Is.True);
            Assert.That(GameSessionState.IsInventoryItemEquipped(pistol), Is.False);
            Assert.That(GameSessionState.CashBalance, Is.EqualTo(GameSessionState.DefaultCash));
            Assert.That(AudioListener.volume, Is.Zero);

            yield return KeyPress(Key.F9);
            Assert.That(bar.DebugWindow.IsOpen, Is.True);
            Vector2 field = LogicalWindowPoint(MinigameDebugWindow.CashFieldRect.center);
            Vector2 apply = LogicalWindowPoint(MinigameDebugWindow.ApplyCashRect.center);
            yield return Click(field);
            foreach (char c in "9999") InputSystem.QueueTextEvent(keyboard, c);
            yield return Frames();
            yield return KeyPress(Key.RightArrow);
            Assert.That(GameSessionState.IntoxicationLevel, Is.Zero);
            Assert.That(GameSessionState.CashBalance, Is.EqualTo(GameSessionState.DefaultCash));
            yield return KeyPress(Key.Enter);
            Assert.That(GameSessionState.CashBalance, Is.EqualTo(9999));
            yield return Capture("debug-start-balance");

            Key modifier = Application.platform == RuntimePlatform.OSXEditor ? Key.LeftMeta : Key.LeftCtrl;
            foreach (string invalid in new[] { "-1", "2.5", "10000", "123456" })
            {
                yield return KeyPress(modifier, Key.A);
                foreach (char c in invalid) InputSystem.QueueTextEvent(keyboard, c);
                yield return KeyPress(Key.Enter);
                Assert.That(GameSessionState.CashBalance, Is.EqualTo(9999), invalid);
            }
            yield return KeyPress(modifier, Key.A);
            InputSystem.QueueTextEvent(keyboard, '0');
            yield return Frames();
            yield return Click(apply);
            Assert.That(GameSessionState.CashBalance, Is.Zero);
            yield return Click(field);
            InputSystem.QueueTextEvent(keyboard, '9');
            yield return Frames();
            yield return KeyPress(Key.Escape);
            Assert.That(bar.DebugWindow.IsOpen, Is.False);
            Assert.That(GameSessionState.CashBalance, Is.Zero);

            Assert.That(bar.Inventory.Open(), Is.True);
            int index = 0;
            while (GameSessionState.InventoryItems[index].ItemId != pistol) index++;
            Assert.That(bar.Inventory.SelectItem(index), Is.True);
            Assert.That(InventoryIconLibrary.GetIcon(pistol).GetPixels32(), Has.Some.Matches<Color32>(pixel => pixel.a > 0));
            yield return Frames();
            yield return Capture("debug-start-inventory");
            var combat = bar.Player.GameObject.GetComponent<PlayerCrowbarCombatController>();
            var actor = combat.Actor;
            var state = (PistolState)actor.CarriedFirearm(CombatWeaponId.Pistol);
            Assert.That(state.Rounds + state.ReserveRounds, Is.Zero);
            Assert.That(state.SlideBack, Is.Zero);
            var action = actor.GetComponent<PlayerLastCartridge>();
            Assert.That(action, Is.Not.Null);
            var hands = actor.GetComponentInChildren<NpcHandPose>();
            var leftElbow = CityPedestrianHandProps.FindSocket(actor.DamageRigRoot, "forearm.L");
            var rightElbow = CityPedestrianHandProps.FindSocket(actor.DamageRigRoot, "forearm.R");
            void CheckWrists()
            {
                if (action.Elapsed < .12f || action.Elapsed > 2.32f) return;
                foreach (var binding in hands.Hands)
                {
                    bool left = binding.IsLeft;
                    Vector3 forearm = binding.Hand.position - (left ? leftElbow : rightElbow).position;
                    Vector3 fingers = Vector3.ProjectOnPlane(hands.CylinderCentre(left) - binding.Hand.position,
                        hands.PalmNormal(left));
                    Assert.That(Vector3.Angle(forearm, fingers), Is.LessThan(35f),
                        $"Wrist bent at {action.Elapsed} on {binding.Hand.name}");
                    if (left && action.Elapsed >= 1.15f && action.Elapsed <= 1.40f)
                        Assert.That(Vector3.Dot(hands.PalmNormal(true), actor.Weapon.transform.up), Is.LessThan(-.80f),
                            "Left palm must face down across the slide.");
                }
            }
            for (int attempt = 0; attempt < 2; attempt++)
            {
                Assert.That(GameSessionState.GetInventoryItemCount(cartridge), Is.EqualTo(1));
                index = 0;
                while (GameSessionState.InventoryItems[index].ItemId != cartridge) index++;
                if (bar.Inventory.SelectedItemIndex != index)
                    Assert.That(bar.Inventory.SelectItem(index), Is.True);
                yield return Frames();
                Assert.That(bar.Inventory.CanUseSelected, Is.True);
                if (attempt == 0) yield return Capture("debug-cartridge");
                yield return KeyPress(Key.U);
                Assert.That(bar.Inventory.IsOpen, Is.False);
                deadline = Time.realtimeSinceStartup + 12f;
                while (action.enabled && action.Elapsed < 1.16f && Time.realtimeSinceStartup < deadline)
                {
                    yield return new WaitForEndOfFrame();
                    CheckWrists();
                    yield return null;
                }
                Assert.That(action.Round.activeInHierarchy, Is.True,
                    $"No round at {action.Elapsed}, held {actor.HasWeaponInHand}, switching {actor.IsSwitchingWeapon}");
                Assert.That(state.Rounds, Is.Zero);
                Assert.That(actor.TriggerContact, Is.Zero);
                if (attempt == 0)
                {
                    yield return Capture("debug-cartridge-lift");
                    actor.CancelLastCartridge();
                    yield return Frames();
                    Assert.That(state.Rounds, Is.Zero);
                    Assert.That(action.Round.activeSelf, Is.False);
                    Assert.That(bar.Inventory.Open(), Is.True);
                }
                else
                {
                    while (action.Elapsed < 1.36f && action.enabled && Time.realtimeSinceStartup < deadline)
                    {
                        yield return new WaitForEndOfFrame();
                        CheckWrists();
                        yield return null;
                    }
                    yield return Capture("debug-cartridge-seat");
                    while (action.enabled && Time.realtimeSinceStartup < deadline)
                    {
                        yield return new WaitForEndOfFrame();
                        CheckWrists();
                        yield return null;
                    }
                }
            }
            Assert.That(state.Rounds, Is.EqualTo(1));
            Assert.That(state.ReserveRounds, Is.Zero);
            Assert.That(GameSessionState.HasInventoryItem(cartridge), Is.False);
            Assert.That(actor.CanLoadLastCartridge, Is.False);
            Assert.That(action.Round.activeSelf, Is.False);
            Assert.That(bar.Player.Motor.InputEnabled, Is.True);
            Assert.That(combat.Actor.HasWeaponInHand && !combat.Actor.IsSwitchingWeapon, Is.True);
            Assert.That(combat.ShowPistolCrosshair, Is.False);
            yield return Frames();
            devices.Press(mouse.rightButton, queueEventOnly: true);
            deadline = Time.realtimeSinceStartup + 8f;
            while (!combat.Actor.Pistol.CanFire && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(combat.Actor.Pistol.CanFire, Is.True, "The shoulder aim must settle first.");
            Assert.That(combat.ShowPistolCrosshair, Is.True);
            yield return Capture("debug-start-aim");
            Assert.That(actor.TriggerContact, Is.EqualTo(1f));
            Assert.That(actor.TriggerPressure, Is.Zero);
            devices.Press(mouse.leftButton, queueEventOnly: true);
            yield return Frames();
            var choice = combat.PistolChoice;
            Assert.That(choice.Active, Is.True);
            InputSystem.QueueStateEvent(mouse, new MouseState());
            deadline = Time.realtimeSinceStartup + 12f;
            while (!choice.Choosing && Time.realtimeSinceStartup < deadline) yield return null;
            yield return Frames();
            devices.Press(mouse.leftButton, queueEventOnly: true);
            while (choice.Choice > -.7f && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(actor.TriggerPressure, Is.InRange(.22f, .82f));
            yield return Capture("debug-cartridge-press");
            while (!SceneTransitionService.IsTransitioning && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(state.Rounds, Is.Zero);
            devices.Release(mouse.leftButton, queueEventOnly: true);
            devices.Release(mouse.rightButton, queueEventOnly: true);
            deadline = Time.realtimeSinceStartup + 30;
            while (SceneTransitionService.IsTransitioning && Time.realtimeSinceStartup < deadline) yield return null;
            yield return Frames();
            var theater = Object.FindAnyObjectByType<TheaterInteriorRoot>();
            Assert.That(theater, Is.Not.Null);
            var ending = theater.GetComponent<TheaterEnding>();
            Assert.That(ending.Remaining, Is.EqualTo(24));
            Assert.That(ending.Hero.State.IsDefeated && ending.Hero.IsWeaponDropped && ending.Hero.IsRagdollActive);
            Assert.That(ending.GetComponent<CombatHeadDestruction>().DetachedSectorCountFor(ending.Hero), Is.Positive);
            Assert.That(SessionCheckpointService.HasCheckpoint, Is.False);
            Transform view = theater.Camera.transform;
            var position = view.position;
            var rotation = view.rotation;
            yield return Capture("encore-shot");
            while (ending.TimeOnStage < 3) yield return null;
            yield return Capture("encore-seated");
            var stains = ending.GetComponent<CombatBloodEffects>();
            float firstStain = stains.DefeatPoolAreaFor(ending.Hero);
            var keeper = theater.Keeper;
            var duet = ending.Duet;
            var artist = duet.Artist;
            Assert.That(artist.transform.position.x,Is.EqualTo(-keeper.transform.position.x).Within(.01f));
            Assert.That(artist.transform.position.z,Is.EqualTo(keeper.transform.position.z).Within(.01f));
            Time.captureDeltaTime = 1f/15f;
            while (ending.TimeOnStage < 7) yield return null;
            Assert.That(ending.Clapping,Is.EqualTo(1),"Let the first spectator clap alone");
            while (ending.TimeOnStage < 9.4f) yield return null;
            Assert.That(ending.Clapping,Is.EqualTo(2));
            while (ending.TimeOnStage < 15.3f) yield return null;
            Assert.That(ending.Clapping,Is.GreaterThan(19));
            yield return Capture("encore-standing");
            Assert.That(stains.DefeatPoolAreaFor(ending.Hero), Is.GreaterThan(firstStain + 1f));
            while (ending.TimeOnStage < 20.5f) yield return null;
            yield return Capture("encore-offer");
            while (ending.TimeOnStage < 21.5f) yield return null;
            yield return Capture("encore-poppies");
            var blooms = ending.Bouquet.GetComponentInChildren<MeshRenderer>();
            var onBoards = blooms.bounds;
            while (ending.TimeOnStage < 25.1f) yield return null;
            Assert.That(ending.GuestPosition(0).z,Is.LessThan(5.5f));
            Assert.That(ending.Clapping,Is.InRange(1,20),"The exit starts during the applause");
            yield return Capture("encore-believe");
            while (ending.TimeOnStage < 32.4f) yield return null;
            Assert.That(ending.AudienceCalls,Is.EqualTo(8));
            Assert.That(ending.Clapping,Is.Zero);
            yield return Capture("encore-exit");
            Assert.That(ending.Remaining, Is.InRange(1,23));
            while (ending.Remaining > 0 && ending.TimeOnStage < 45) yield return null;
            Assert.That(ending.Remaining, Is.Zero);
            for (int i = 0; i < 24; i++)
            {
                Vector3 point = ending.GuestPosition(i);
                Assert.That(Mathf.Abs(point.x),Is.LessThan(.85f));
                Assert.That(point.z,Is.LessThan(-1f));
            }
            Assert.That(keeper.transform.position.z, Is.LessThan(4));
            while (keeper.transform.position.z < 9.9f && ending.TimeOnStage < 54) yield return null;
            Assert.That(artist.transform.position.z, Is.GreaterThan(9.85f));
            float arrival = ending.TimeOnStage;
            while (ending.TimeOnStage < arrival+.65f) yield return null;
            yield return Capture("encore-keeper");
            while (ending.TimeOnStage < arrival+2.5f) yield return null;
            Assert.That(keeper.ClosingSpeech.IsShowing(keeper));
            yield return Capture("encore-glance");
            while (!keeper.ClosingSpeech.IsShowing(artist) && ending.TimeOnStage < arrival+5f)
                yield return null;
            Assert.That(keeper.ClosingSpeech.IsShowing(artist));
            Assert.That(keeper.ClosingSpeech.IsShowing(keeper), Is.False, "The reply must own the subtitle");
            Assert.That(keeper.ClosingSpeech.OpacityOf(artist),Is.Positive);
            yield return Capture("encore-reply");
            Assert.That(keeper.ClosingSpeech.TryGetSpeechFaceSample(artist,out var reply) &&
                reply.Text == LocalizationService.Get("encore.engraver"), Is.True);
            while (!duet.Joined && ending.TimeOnStage < 63) yield return null;
            Assert.That(duet.Joined);
            yield return Capture("encore-hands");
            float maxGap = 0;
            bool paired = false;
            Transform handle = duet.BreakerGrip;
            Vector3 raised = handle.position;
            var jamb = CityPedestrianHandProps.FindSocket(theater.transform,"ExitLeft");
            Assert.That(theater.Camera.WorldToViewportPoint(raised).x,
                Is.GreaterThan(theater.Camera.WorldToViewportPoint(jamb.position).x));
            Assert.That(raised.z,Is.InRange(.1f,.35f),"Breaker belongs to the entrance wall");
            float stopped = -1, handError = 0;
            bool glanced = false;
            var ankles = new Transform[4];
            var previousFeet = new Vector3[4];
            var planted = new int[4];
            var raisedFeet = new int[4];
            for (int i=0;i<4;i++)
                ankles[i] = CityPedestrianHandProps.FindSocket(i<2 ? keeper.Actor.ModelRoot : artist.ModelRoot,
                    i%2==0 ? "foot.L" : "foot.R");
            void CheckSteps(int leg)
            {
                for (int i=0;i<4;i+=2)
                {
                    int sample = leg+i/2;
                    Vector3 a = ankles[i].position, b = ankles[i+1].position;
                    if (Mathf.Abs(a.y-b.y) > .04f) raisedFeet[sample]++;
                    if (Mathf.Min(Vector3.Distance(previousFeet[i],a),Vector3.Distance(previousFeet[i+1],b)) < .012f)
                        planted[sample]++;
                    previousFeet[i] = a;
                    previousFeet[i+1] = b;
                }
            }
            void FeetFrame(string name)
            {
                try
                {
                    view.SetPositionAndRotation(new Vector3(-.52f,1.14f,2.81f),Quaternion.Euler(10,180,0));
                    AreaCaptureFixture.CaptureCurrentCamera(theater.Camera,"InputSystemUi",name,960,640);
                }
                finally { view.SetPositionAndRotation(position,rotation); }
            }
            bool incoming = false, sidestep = false;
            while (duet.PowerCutAt < 0 && ending.TimeOnStage < 79)
            {
                maxGap = Mathf.Max(maxGap,Vector3.Distance(keeper.Actor.LeftGrip.position,artist.RightGrip.position));
                if (!paired && keeper.transform.position.z < 8)
                {
                    paired = true;
                    yield return Capture("encore-duet");
                }
                if (keeper.transform.position.z is > .55f and < 2.5f)
                {
                    CheckSteps(0);
                    if (!incoming && keeper.transform.position.z < 1.23f)
                    {
                        incoming = true;
                        FeetFrame("encore-approach");
                    }
                }
                if (keeper.transform.position.z <= .5f)
                {
                    if (stopped < 0) stopped = ending.TimeOnStage;
                    float pause = ending.TimeOnStage-stopped;
                    if (pause >= 1.5f)
                        handError = Mathf.Max(handError,Vector3.Distance(keeper.Actor.RightGrip.position,handle.position));
                    if (pause >= 2.45f && !glanced)
                    {
                        glanced = true;
                        // Inspect both contacts at full resolution between game frames.
                        try
                        {
                            view.SetPositionAndRotation(new Vector3(-.97f,1.31f,1.78f),Quaternion.Euler(0,180,0));
                            AreaCaptureFixture.CaptureCurrentCamera(theater.Camera,"InputSystemUi","encore-grip",960,640);
                        }
                        finally { view.SetPositionAndRotation(position,rotation); }
                        yield return Capture("encore-lookback");
                    }
                }
                yield return null;
            }
            Assert.That(duet.PowerCutAt,Is.Positive);
            Assert.That(paired && glanced);
            yield return Capture("encore-switch");
            Assert.That(keeper.ClosingSpeech.IsShowing(artist), Is.False);
            var lights = theater.GetComponentsInChildren<Light>();
            bool leaving = false, stageOnly = false;
            while (ending.TimeOnStage < duet.PowerCutAt+7.2f)
            {
                float elapsed = ending.TimeOnStage-duet.PowerCutAt;
                foreach (var lamp in lights)
                {
                    int cut = lamp.name switch
                    {
                        "Chandelier" => 0,
                        "Shaded sconce" => Mathf.RoundToInt((lamp.transform.position.z-4.36f)/2.68f)+1,
                        "Apron bounce" => 3,
                        "Curtain wash" or "Working light" => 7,
                        _ => 4
                    };
                    Assert.That(lamp.enabled,Is.EqualTo(elapsed < cut),lamp.name);
                }
                if (!duet.Exited)
                    maxGap = Mathf.Max(maxGap,Vector3.Distance(keeper.Actor.LeftGrip.position,artist.RightGrip.position));
                if (elapsed is > .75f and < 1.97f)
                {
                    CheckSteps(2);
                    if (!sidestep && elapsed > 1.48f)
                    {
                        sidestep = true;
                        FeetFrame("encore-sidestep");
                    }
                }
                if (!leaving && elapsed > 2.22f)
                {
                    leaving = true;
                    yield return Capture("encore-leaving");
                }
                if (!stageOnly && elapsed > 5)
                {
                    stageOnly = true;
                    yield return Capture("encore-stage-last");
                }
                yield return null;
            }
            Assert.That(duet.Exited);
            foreach (var person in new[] { keeper.transform, artist.transform })
            {
                Assert.That(Mathf.Abs(person.position.x),Is.LessThan(.85f));
                Assert.That(person.position.z,Is.LessThan(-1f));
            }
            Assert.That(ending.CurtainProgress,Is.Zero);
            yield return Capture("encore-dark");
            while (ending.CurtainProgress < .72f && ending.TimeOnStage < 92) yield return null;
            Assert.That(!keeper.Asleep && !ending.MenuReady);
            Assert.That(ending.HemLag, Is.GreaterThan(.04f), "The hanging cloth must trail its runners.");
            yield return Capture("encore-curtain");
            while (!ending.MenuReady && ending.TimeOnStage < 96) yield return null;
            Assert.That(!keeper.Asleep && ending.MenuReady);
            TestContext.WriteLine($"Menu available at {ending.TimeOnStage:F2}s, max palm gap {maxGap:F3} m, lever error {handError:F3} m");
            Assert.That(handError,Is.LessThan(.05f),"Palm lost the moving handle");
            Assert.That(raised.y-handle.position.y,Is.GreaterThan(.28f));
            Assert.That(ending.CurtainProgress, Is.EqualTo(1));
            Assert.That(ending.HemLag, Is.EqualTo(0).Within(.01f));
            Assert.That(view.position, Is.EqualTo(position));
            Assert.That(view.rotation, Is.EqualTo(rotation));
            Time.captureDeltaTime = 1f/30f;
            yield return Capture("encore-title");
            for (int i=0;i<26;i++) yield return null;
            yield return Capture("encore-sway");
            TestContext.WriteLine($"Foot plants {string.Join(",",planted)}, lifts {string.Join(",",raisedFeet)}, bouquet {onBoards}");
            Assert.That(planted,Is.All.GreaterThan(3));
            Assert.That(raisedFeet,Is.All.GreaterThan(3));
            Assert.That(blooms.bounds.center,Is.EqualTo(onBoards.center));
            Assert.That(onBoards.min.y,Is.EqualTo(theater.Stage.bounds.max.y).Within(.015f));
            Assert.That(onBoards.min.z,Is.GreaterThan(theater.Stage.bounds.min.z));
            Assert.That(onBoards.size.x,Is.GreaterThan(onBoards.size.z*1.25f));
            Assert.That(Vector3.Dot(ending.Bouquet.forward,view.right),Is.GreaterThan(.99f),
                "Blossoms on screen right, stems visible on the left");
            Assert.That(maxGap,Is.LessThan(.075f),"Palm anchors separated during the exit");
            Assert.That(ending.Hero.Ragdoll.PelvisBody.position.y, Is.LessThan(theater.Stage.bounds.max.y+.32f),
                "The hips must settle on the boards before the title.");
            yield return KeyPress(Key.Enter);
            deadline = Time.realtimeSinceStartup + 20;
            while (SceneTransitionService.IsTransitioning && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(SceneIds.MainMenu));
            Assert.That(SessionCheckpointService.HasCheckpoint, Is.False);
        }

        private IEnumerator Pointer(Vector2 topLeftPosition, ushort buttons = 0, Vector2 wheel = default)
        {
            InputSystem.QueueStateEvent(mouse, new MouseState
            {
                position = new Vector2(topLeftPosition.x, Screen.height - topLeftPosition.y),
                buttons = buttons,
                scroll = wheel
            });
            yield return Frames();
        }

        private IEnumerator Click(Vector2 point)
        {
            yield return Pointer(point, 1);
            yield return Pointer(point);
        }

        private IEnumerator KeyPress(params Key[] keys)
        {
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(keys));
            yield return Frames();
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            yield return Frames();
        }

        private static IEnumerator Frames()
        {
            yield return null;
            yield return new WaitForEndOfFrame();
            yield return null;
        }

        private static Vector2 LogicalWindowPoint(Vector2 logical)
        {
            RetroUiCanvas canvas = RetroUiTheme.CalculateCanvas(Screen.width, Screen.height);
            return canvas.ScreenOffset + logical * canvas.Scale;
        }

        private static IEnumerator Capture(string name)
        {
            string directory = Path.Combine(Application.dataPath, "../Captures/InputSystemUi");
            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory, name + ".png");
            if (File.Exists(path)) File.Delete(path);
            ScreenCapture.CaptureScreenshot(path);
            float deadline = Time.realtimeSinceStartup + 5f;
            do
            {
                yield return Frames();
            }
            while ((!File.Exists(path) || new FileInfo(path).Length == 0) &&
                Time.realtimeSinceStartup < deadline);
            Assert.That(File.Exists(path), Is.True, "The current menu frame must produce a fresh capture: " + path);
            Assert.That(new FileInfo(path).Length, Is.GreaterThan(0));
            yield return Frames();
        }

        private static void AssertLocationRowUsesAuthoredCharcoal(string name)
        {
            string path = Path.Combine(Application.dataPath, "../Captures/InputSystemUi", name + ".png");
            var capture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                Assert.That(capture.LoadImage(File.ReadAllBytes(path)), Is.True,
                    "The fresh capture must contain a complete PNG.");
                Rect row = StartMenuRoot.LocationOptionRect(1);
                Vector2 screenPoint = LogicalWindowPoint(new Vector2(row.xMax - 12f, row.center.y));
                int x = Mathf.Clamp(Mathf.FloorToInt(screenPoint.x * capture.width / Screen.width), 0, capture.width - 1);
                int y = Mathf.Clamp(capture.height - 1 - Mathf.FloorToInt(screenPoint.y * capture.height / Screen.height),
                    0, capture.height - 1);
                Color pixel = capture.GetPixel(x, y);
                Assert.That(Mathf.Max(pixel.r, pixel.g, pixel.b) * 255f, Is.LessThan(80f),
                    "An unselected location row must retain its charcoal panel; a native grey button covers the text.");
            }
            finally { Object.Destroy(capture); }
        }
    }

    public sealed class InputSystemUiProbe : MonoBehaviour
    {
        internal static readonly Rect ButtonRect = new Rect(24f, 18f, 90f, 24f);
        private static readonly Vector2 Offset = new Vector2(13f, 27f), Group = new Vector2(90f, 60f);
        internal int Paints, Clicks, CoveredClicks, RightDrags;
        internal bool SkipPointerPass;
        internal Vector2 LocalPointer, LastScroll, ScrollAfterConsume;
        internal bool DragAfterConsume;
        internal static Vector2 WindowPoint(Vector2 local) => Offset + (Group + local) * 1.5f;

        private void OnGUI()
        {
            if (SkipPointerPass && Event.current.type == EventType.Repaint) return;
            using var input = RetroUiInput.Begin();
            Matrix4x4 matrix = GUI.matrix;
            GUI.matrix = Matrix4x4.TRS(Offset, Quaternion.identity, new Vector3(1.5f, 1.5f, 1f));
            GUI.BeginGroup(new Rect(Group.x, Group.y, 240f, 120f));
            try
            {
                if (Event.current.type == EventType.Repaint)
                {
                    Paints++;
                    LocalPointer = RetroUiInput.MousePosition;
                    if (RetroUiInput.ScrollDelta.sqrMagnitude > 0f)
                    {
                        LastScroll = RetroUiInput.ScrollDelta;
                        RetroUiInput.ConsumeScroll();
                        ScrollAfterConsume = RetroUiInput.ScrollDelta;
                    }
                    if (RetroUiInput.GetPointerDragged(1))
                    {
                        RightDrags++;
                        RetroUiInput.ConsumePointerDrag(1);
                        DragAfterConsume = RetroUiInput.GetPointerDragged(1);
                    }
                }
                if (RetroUiInput.Button(ButtonRect, "Один")) Clicks++;
                if (RetroUiInput.Button(ButtonRect, "Два")) CoveredClicks++;
            }
            finally { GUI.EndGroup(); GUI.matrix = matrix; }
        }

        private void OnDestroy() => GameCursor.Release(this);
    }
}
