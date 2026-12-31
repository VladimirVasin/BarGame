using System;
using BarPromenade.Rendering;
using UnityEngine;
using UnityEngine.InputSystem;

namespace BarPromenade
{
    public enum HomeOpeningMenuOption
    {
        WakeUp = 0,
        Quit = 1
    }

    [DefaultExecutionOrder(250)]
    [DisallowMultipleComponent]
    public sealed class HomeOpeningController : MonoBehaviour
    {
        private enum OpeningCameraPose
        {
            None = 0,
            Clock = 1,
            Sleeper = 2
        }

        private const float ClockFieldOfView = 42f;
        // BedExit now carries its own four beats over six seconds, so the
        // opening only stretches it a little rather than doubling it.
        public const float OpeningWakeDurationMultiplier = 1.15f;

        // The day-start screen is deliberately one small vertical card.
        // Keep these logical rects together so drawing and pointer hitboxes
        // cannot drift apart when the shared 640x360 canvas is scaled.
        internal static Rect MenuPanelRect =>
            new Rect(390f, 240f, 228f, 67f);
        internal static Rect MenuWakeRect =>
            new Rect(402f, 249f, 204f, 22f);
        internal static Rect MenuQuitRect =>
            new Rect(402f, 275f, 204f, 22f);

        private readonly BarMinigameModalLock modalLock =
            new BarMinigameModalLock();

        private HomeInteriorRoot home;
        private HomeOpeningTimeline timeline;
        private OpeningCameraPose appliedCameraPose;
        private GUIStyle selectedStyle;
        private GUIStyle optionStyle;
        private bool initialClockFramePending;
        private bool restored;
        private bool newGamePending;
        public bool IsInitialized { get; private set; }
        public bool IsNewGameProfile { get; private set; }
        public bool QuitRequested { get; private set; }
        public HomeOpeningTimeline Timeline => timeline;
        public HomeOpeningPhase Phase =>
            IsNewGameProfile ? NewGamePhase :
            timeline != null
                ? timeline.Phase
                : HomeOpeningPhase.NotStarted;
        public HomeOpeningMenuOption SelectedOption
        {
            get;
            private set;
        } = HomeOpeningMenuOption.WakeUp;
        public bool IsCameraTransitioning =>
            IsNewGameProfile && home != null && home.Sleep.IsCameraReturning;

        private HomeOpeningPhase NewGamePhase
        {
            get
            {
                if (home == null || restored || !home.Sleep.IsNormalOpening || !home.Sleep.IsActive)
                    return newGamePending ? HomeOpeningPhase.NotStarted : HomeOpeningPhase.Complete;
                if (home.Sleep.PlayingOpeningDream) return HomeOpeningPhase.AwaitingWake;
                return home.Sleep.WaitingForStandUp ? HomeOpeningPhase.AwaitingStand : HomeOpeningPhase.Waking;
            }
        }

        public bool TryStand() => IsNewGameProfile && !restored && home != null && home.Sleep.TryStandUp();
        public void Cancel()
        {
            if (IsNewGameProfile)
            {
                SceneTransitionService.DestinationReady -= HandleDestinationReady;
                newGamePending = false;
                home?.Sleep?.CancelOpening();
                restored = true;
            }
            else AbortOpening();
        }

        public void Initialize(HomeInteriorRoot homeRoot)
        {
            if (homeRoot == null)
            {
                throw new ArgumentNullException(nameof(homeRoot));
            }

            if (homeRoot.Player.GameObject == null ||
                homeRoot.Bed == null ||
                homeRoot.AlarmClock == null ||
                homeRoot.CameraFollow == null ||
                homeRoot.FixedCamera == null)
            {
                throw new InvalidOperationException(
                    "The Home opening requires the complete room, player, " +
                    "bed, alarm clock and fixed camera.");
            }

            if (IsInitialized)
            {
                throw new InvalidOperationException(
                    "The Home opening is already initialized.");
            }

            home = homeRoot;
            if (home.Arrival == HomeArrivalKind.NewGameSleep)
            {
                IsNewGameProfile = true;
                if (SceneTransitionService.IsTransitioning)
                {
                    newGamePending = true;
                    SceneTransitionService.DestinationReady += HandleDestinationReady;
                }
                else BeginNewGameOpening();
                return;
            }
            if (!modalLock.TryCaptureAndDisable(
                    home.Player.Interactor,
                    home.CameraFollow,
                    home.IntoxicationHud))
            {
                throw new InvalidOperationException(
                    "The Home opening could not capture modal input.");
            }

            bool sleepStarted = false;
            try
            {
                sleepStarted = home.Bed.BeginSleeping();
                if (!sleepStarted)
                {
                    throw new InvalidOperationException(
                        "The player could not start in the sleeping loop.");
                }

                timeline = new HomeOpeningTimeline();
                timeline.Begin();
                ApplyClockDisplay();
                ApplyCameraPose(OpeningCameraPose.Clock);
                initialClockFramePending = true;
                IsInitialized = true;
            }
            catch
            {
                if (sleepStarted)
                {
                    home.AnimatedInteraction?
                        .CancelActiveInteraction();
                }

                modalLock.Restore();
                home = null;
                throw;
            }
        }

        public bool TryWake()
        {
            if (IsNewGameProfile) return false; // Only contact with the sleeping body ends the dream.
            if (!IsInitialized ||
                restored ||
                QuitRequested ||
                timeline == null ||
                timeline.Phase !=
                HomeOpeningPhase.AwaitingWake ||
                home == null ||
                home.AnimatedInteraction.Phase !=
                PlayerAnimatedInteractionPhase.Looping)
            {
                return false;
            }

            if (!timeline.RequestWake())
            {
                return false;
            }

            ApplyClockDisplay();
            GameSessionState.TryStartGameTimeFromWake();
            home.AlarmClock.FollowSessionTime();
            home.AlarmClock.StartRinging();
            return true;
        }

        private void HandleDestinationReady(string scene)
        {
            if (home == null || scene != home.gameObject.scene.name || !isActiveAndEnabled) return;
            SceneTransitionService.DestinationReady -= HandleDestinationReady;
            newGamePending = false;
            BeginNewGameOpening();
        }

        private void BeginNewGameOpening()
        {
            if (home.Sleep == null || !home.Sleep.TryBeginOpening())
                throw new InvalidOperationException("The new game could not acquire its normal sleeping presentation.");
            IsInitialized = true;
        }

        public bool TryQuit()
        {
            if (!IsInitialized ||
                timeline == null ||
                timeline.Phase !=
                HomeOpeningPhase.AwaitingWake ||
                QuitRequested)
            {
                return false;
            }

            QuitRequested = true;
            home?.AlarmClock?.StopRinging();
            Application.Quit();
            return true;
        }

        private void OnEnable()
        {
            if (restored)
            {
                enabled = false;
            }
        }

        private void Update()
        {
            if (IsNewGameProfile)
            {
                if (!newGamePending && IsInitialized &&
                    (home == null || !home.Sleep.IsNormalOpening || !home.Sleep.IsActive)) restored = true;
                return;
            }
            if (!IsInitialized ||
                timeline == null ||
                timeline.Phase ==
                HomeOpeningPhase.Complete)
            {
                return;
            }

            float openingDeltaTime =
                initialClockFramePending &&
                timeline.Phase ==
                HomeOpeningPhase.ClockHold
                    ? 0f
                    : timeline.Phase ==
                      HomeOpeningPhase.Waking
                        ? Time.deltaTime
                        : Time.unscaledDeltaTime;
            initialClockFramePending = false;
            timeline.Advance(openingDeltaTime);
            if (timeline.WakeAnimationReady &&
                !TryBeginWakeAnimation())
            {
                AbortOpening();
                return;
            }

            ApplyClockDisplay();
            if (timeline.ShouldRing &&
                !QuitRequested &&
                !home.AlarmClock.IsRinging)
            {
                home.AlarmClock.StartRinging();
            }
            else if ((!timeline.ShouldRing ||
                      QuitRequested) &&
                     home.AlarmClock.IsRinging)
            {
                home.AlarmClock.StopRinging();
            }

            ApplyCameraPose(timeline.Phase == HomeOpeningPhase.ClockHold
                ? OpeningCameraPose.Clock : OpeningCameraPose.Sleeper);

            if (timeline.Phase ==
                HomeOpeningPhase.AwaitingWake)
            {
                if (home.AnimatedInteraction.Phase !=
                    PlayerAnimatedInteractionPhase.Looping)
                {
                    AbortOpening();
                    return;
                }

                ReadMenuInput();
            }
            else if (timeline.Phase ==
                     HomeOpeningPhase.Waking &&
                     home.AnimatedInteraction.Phase ==
                     PlayerAnimatedInteractionPhase.Idle)
            {
                timeline.CompleteWake();
                CompleteOpening();
            }
            else if (timeline.Phase !=
                     HomeOpeningPhase.Waking &&
                     home.AnimatedInteraction.Phase !=
                     PlayerAnimatedInteractionPhase.Looping)
            {
                AbortOpening();
            }
        }

        private bool TryBeginWakeAnimation()
        {
            if (!timeline.WakeAnimationReady ||
                !home.Bed.RequestWake(
                    OpeningWakeDurationMultiplier))
            {
                return false;
            }

            if (!timeline.BeginWakeAnimation())
            {
                return false;
            }

            return true;
        }

        private void ReadMenuInput()
        {
            if (QuitRequested || DebugFreeCamera.BlocksWorldInput)
            {
                return;
            }

            Keyboard keyboard = Keyboard.current;
            Gamepad gamepad = Gamepad.current;
            bool previous =
                keyboard != null &&
                (keyboard.upArrowKey.wasPressedThisFrame ||
                 keyboard.wKey.wasPressedThisFrame) ||
                gamepad != null &&
                gamepad.dpad.up.wasPressedThisFrame;
            bool next =
                keyboard != null &&
                (keyboard.downArrowKey.wasPressedThisFrame ||
                 keyboard.sKey.wasPressedThisFrame) ||
                gamepad != null &&
                gamepad.dpad.down.wasPressedThisFrame;
            if (previous || next)
            {
                SelectedOption =
                    SelectedOption ==
                    HomeOpeningMenuOption.WakeUp
                        ? HomeOpeningMenuOption.Quit
                        : HomeOpeningMenuOption.WakeUp;
            }

            bool confirm =
                keyboard != null &&
                (keyboard.enterKey.wasPressedThisFrame ||
                 keyboard.eKey.wasPressedThisFrame ||
                 keyboard.spaceKey.wasPressedThisFrame) ||
                gamepad != null &&
                gamepad.buttonSouth.wasPressedThisFrame;
            if (confirm)
            {
                ActivateSelectedOption();
            }

            if (keyboard != null &&
                keyboard.escapeKey.wasPressedThisFrame ||
                gamepad != null &&
                gamepad.buttonEast.wasPressedThisFrame)
            {
                SelectedOption = HomeOpeningMenuOption.Quit;
            }
        }

        private void ActivateSelectedOption()
        {
            if (SelectedOption ==
                HomeOpeningMenuOption.WakeUp)
            {
                TryWake();
            }
            else
            {
                TryQuit();
            }
        }

        private void ApplyCameraPose(
            OpeningCameraPose pose)
        {
            if (home == null ||
                home.CameraFollow == null ||
                pose == OpeningCameraPose.None ||
                pose == appliedCameraPose)
            {
                return;
            }

            appliedCameraPose = pose;
            if (pose == OpeningCameraPose.Sleeper)
            {
                CinematicDepthOfField.End();
                home.ShowSleepingSofa();
                return;
            }

            Transform clock = home.AlarmClock.transform;
            Vector3 target = clock.position + new Vector3(0f, -.009f, 0f);
            Vector3 position = target + clock.TransformDirection(new Vector3(-.34f, .29f, -.885f));
            home.CameraFollow.SetFixedPose(position, LookAt(position, target), ClockFieldOfView);
            CinematicDepthOfField.Begin(Vector3.Distance(position, clock.position), 4f);
        }

        private void ApplyClockDisplay()
        {
            if (home == null ||
                home.AlarmClock == null ||
                timeline == null ||
                home.AlarmClock.IsFollowingSessionTime)
            {
                return;
            }

            home.AlarmClock.SetDisplayTime(
                timeline.DisplayHour,
                timeline.DisplayMinute);
            home.AlarmClock.SetDisplayVisible(
                timeline.DisplayVisible);
        }

        private void CompleteOpening()
        {
            if (restored)
            {
                return;
            }

            home.AlarmClock.StopRinging();
            home.AlarmClock.FollowSessionTime();
            CinematicDepthOfField.End();
            modalLock.Restore();
            home.FixedCamera.RestoreGameplayCamera();
            restored = true;
            appliedCameraPose = OpeningCameraPose.None;
            enabled = false;
        }

        private void AbortOpening()
        {
            if (restored)
            {
                return;
            }

            timeline?.Cancel();
            ApplyClockDisplay();
            RestoreSessionClockDisplay();
            home?.AlarmClock?.StopRinging();
            home?.AnimatedInteraction?
                .CancelActiveInteraction();
            CinematicDepthOfField.End();
            modalLock.Restore();
            if (home != null &&
                home.FixedCamera != null &&
                home.FixedCamera.isActiveAndEnabled)
            {
                home.FixedCamera.RestoreGameplayCamera();
            }

            restored = true;
            appliedCameraPose = OpeningCameraPose.None;
            enabled = false;
        }

        private void OnDisable()
        {
            if (IsNewGameProfile)
            {
                if (!restored) Cancel();
                return;
            }
            if (!IsInitialized || restored)
            {
                return;
            }

            home?.AlarmClock?.StopRinging();
            home?.AnimatedInteraction?
                .CancelActiveInteraction();
            timeline?.Cancel();
            ApplyClockDisplay();
            RestoreSessionClockDisplay();
            modalLock.Restore();
            if (home != null &&
                home.FixedCamera != null &&
                home.FixedCamera.isActiveAndEnabled)
            {
                home.FixedCamera.RestoreGameplayCamera();
            }

            restored = true;
        }

        private void OnDestroy()
        {
            OnDisable();
        }

        private void RestoreSessionClockDisplay()
        {
            if (home == null || home.AlarmClock == null)
            {
                return;
            }

            // An abort before the wake beat must not strand the session
            // on the timeline's frozen 05:59: game time starts here
            // (idempotent - a wake that already started it wins) and the
            // clock display goes back to following it.
            GameSessionState.TryStartGameTimeFromWake();
            home.AlarmClock.FollowSessionTime();
        }

        private void OnGUI()
        {
            if (GameSessionState.BlackoutPending) return;
            if (IsNewGameProfile) return;
            using var input = RetroUiInput.Begin();
            if (!IsInitialized ||
                restored ||
                timeline == null ||
                timeline.Phase ==
                HomeOpeningPhase.Complete)
            {
                return;
            }

            EnsureStyles();
            GUI.depth = -120;
            RetroUiCanvas canvas = RetroUiTheme.CalculateCanvas(
                Screen.width,
                Screen.height);
            Matrix4x4 previousMatrix =
                RetroUiTheme.BeginCanvas(canvas);
            try
            {
                DrawPresentation(canvas);
            }
            finally
            {
                RetroUiTheme.EndCanvas(previousMatrix);
            }
        }

        private void DrawPresentation(RetroUiCanvas canvas)
        {
            if (timeline.MenuVisible)
            {
                RetroUiTheme.DrawPanel(
                    MenuPanelRect,
                    RetroUiTheme.PanelInset,
                    RetroUiTheme.FrameOuter,
                    false,
                    0f,
                    1f);
                DrawMenu(canvas);
            }

        }

        private void DrawMenu(RetroUiCanvas canvas)
        {
            DrawOption(
                canvas,
                MenuWakeRect,
                HomeOpeningMenuOption.WakeUp,
                "opening.wake_up");
            DrawOption(
                canvas,
                MenuQuitRect,
                HomeOpeningMenuOption.Quit,
                "opening.quit");
        }

        private void DrawOption(
            RetroUiCanvas canvas,
            Rect rect,
            HomeOpeningMenuOption option,
            string localizationKey)
        {
            Vector2 mouse =
                RetroUiTheme.LogicalMousePosition(canvas);
            if (rect.Contains(mouse) &&
                RetroUiInput.PointerMoved)
            {
                SelectedOption = option;
            }

            bool selected = SelectedOption == option;
            if (selected)
            {
                RetroUiTheme.DrawSelection(rect, true);
            }

            string prefix = selected ? "> " : "  ";
            if (RetroUiInput.Button(
                    rect,
                    prefix +
                    LocalizationService.Get(localizationKey),
                    selected
                        ? selectedStyle
                        : optionStyle))
            {
                SelectedOption = option;
                ActivateSelectedOption();
            }
        }

        private void EnsureStyles()
        {
            if (selectedStyle != null)
            {
                return;
            }

            selectedStyle = RetroUiTheme.CreateButtonStyle(
                13,
                TextAnchor.MiddleLeft,
                RetroUiTheme.SelectionText,
                false);
            optionStyle = RetroUiTheme.CreateButtonStyle(
                11,
                TextAnchor.MiddleLeft,
                RetroUiTheme.Muted,
                false);
        }

        private static Quaternion LookAt(
            Vector3 position,
            Vector3 target)
        {
            Vector3 forward = target - position;
            if (forward.sqrMagnitude < 0.000001f)
            {
                return Quaternion.identity;
            }

            return Quaternion.LookRotation(
                forward.normalized,
                Vector3.up);
        }

        private static float SmootherStep(float amount)
        {
            float clamped = Mathf.Clamp01(amount);
            return clamped *
                   clamped *
                   clamped *
                   (clamped *
                    (clamped * 6f - 15f) +
                    10f);
        }
    }
}
