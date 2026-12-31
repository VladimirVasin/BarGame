using UnityEngine;

namespace BarPromenade
{
    [DisallowMultipleComponent]
    public sealed class IntoxicationHudView : MonoBehaviour
    {
        private GUIStyle labelStyle;
        private GUIStyle stageStyle;
        private GUIStyle hangoverStyle, healthCaption;
        private GameplayHudMeter healthHud;
        private bool CanShowHealth => Visible && !GameSessionState.BlackoutPending &&
            GameInput.CanRead(GameInputContext.Gameplay);
        internal float HealthHudOpacity => CanShowHealth ? healthHud.HealthOpacity : 0f;

        private void OnEnable() => healthHud.Reset(GameSessionState.StreetVitals.Health);

        private void LateUpdate()
        {
            if (PauseMenuController.IsAnyPaused) return;
            var body = GameSessionState.StreetVitals;
            if (CanShowHealth) healthHud.AdvanceHealth(body, Time.unscaledDeltaTime);
            else healthHud.Reset(body.Health);
        }

        internal const string HangoverLabelKey = "status.hangover";

        // The HUD runs during ordinary gameplay whenever intoxication
        // is above zero, and the level changes rarely - the formatted
        // label is rebuilt only when it actually does.
        private int cachedLevel = -1;
        private string cachedLabel = string.Empty;

        public bool Visible { get; set; } = true;
        public bool ShouldRender =>
            !GameSessionState.BlackoutPending && Visible &&
            (GameSessionState.IntoxicationLevel > 0 || GameSessionState.IsHungover);
        public IntoxicationStage CurrentStage =>
            IntoxicationStageRules.GetStage(
                GameSessionState.IntoxicationLevel);

        public static Rect ResolvePanelRect(RetroUiCanvas canvas)
        {
            Rect viewport = canvas.ViewportRect;
            return RetroUiTheme.SnapRect(new Rect(
                viewport.xMin + 10f,
                viewport.yMin + 9f,
                164f,
                GameSessionState.IsHungover ? 52f : 42f));
        }

        private GUIStyle portCaption;
        private int lastManual = -1, lastRemaining = -1, lastDue = -1;
        private bool wasWorking;
        private string portText;
        private int endDay = -1;
        private float showEndUntil;
        private void DrawPortShift(RetroUiCanvas canvas, bool working, int due)
        {
            ref PortShift shift = ref CityFishSupplySession.Shift;
            int remaining = shift.Remaining(CityFishSupplySession.ShiftSeconds);
            if (lastRemaining != remaining || lastManual != shift.Manual || lastDue != due || working != wasWorking)
            {
                lastRemaining = remaining;
                lastManual = shift.Manual;
                lastDue = due;
                wasWorking = working;
                portText = working ? string.Format(LocalizationService.Get("status.port_work"),
                    PortShift.Rate, shift.Manual, shift.Earnings, remaining, PortShift.Total)
                    : LocalizationService.Get("status.port_end");
                if (due > 0) portText += "\n" + string.Format(LocalizationService.Get("status.port_collect"), due);
            }
            GUI.depth = -70;
            portCaption ??= RetroUiTheme.CreateLabelStyle(11, TextAnchor.MiddleCenter, RetroUiTheme.SelectionText);
            var panel = RetroUiTheme.SnapRect(new Rect(canvas.ViewportRect.xMax - 284f,
                canvas.ViewportRect.yMin + 9f, 274f, working && due > 0 ? 82f : 54f));
            RetroUiTheme.DrawPanel(panel, RetroUiTheme.Panel, RetroUiTheme.BorderMuted, false, 0f, 1f);
            GUI.Label(panel, portText, portCaption);
        }

        private void OnGUI()
        {
            bool showIntoxication = ShouldRender;
            float healthOpacity = HealthHudOpacity;
            bool showPort = Visible && !GameSessionState.BlackoutPending && GameSessionState.IsGameTimeRunning &&
                !PauseMenuController.IsAnyPaused && !GameTimeScaleRuntime.IsPaused && !SceneTransitionService.IsTransitioning;
            int due = showPort ? CityFishSupplySession.Due : 0;
            bool working = showPort && CityFishSupplySession.Shift.Joined &&
                !CityFishSupplySession.Shift.Finished(CityFishSupplySession.ShiftSeconds);
            bool noPay = showPort && !working && CityFishSupplySession.Shift.Joined &&
                CityFishSupplySession.Shift.Manual == 0;
            if (noPay && endDay != GameSessionState.GameDayIndex)
            {
                endDay = GameSessionState.GameDayIndex;
                showEndUntil = Time.unscaledTime + 6f;
            }
            bool displayShift = working || due > 0 || (noPay && Time.unscaledTime < showEndUntil);
            if (!showIntoxication && healthOpacity <= 0f && !displayShift)
            {
                return;
            }

            int previousDepth = GUI.depth;
            RetroUiCanvas canvas = RetroUiTheme.CalculateCanvas(
                Screen.width,
                Screen.height);
            Matrix4x4 previousMatrix =
                RetroUiTheme.BeginCanvas(canvas);
            try
            {
                if (displayShift) DrawPortShift(canvas, working, due);
                if (healthOpacity > 0f)
                {
                    GUI.depth = -50;
                    healthCaption ??= GameplayHudMeter.CreateCaption();
                    var layout = new CombatHudLayout(canvas, false, false);
                    GameplayHudMeter.DrawHealth(healthCaption, layout.Health, GameSessionState.StreetVitals, healthOpacity);
                }
                if (!showIntoxication) return;
                GUI.depth = -70;
                EnsureStyles();
                Rect panel = ResolvePanelRect(canvas);
                float x = panel.x;
                float y = panel.y;
                float width = panel.width;
                RetroUiTheme.DrawPanel(
                    panel,
                    RetroUiTheme.Panel,
                    RetroUiTheme.BorderMuted,
                    false,
                    0f,
                    1f);

                int level = GameSessionState.IntoxicationLevel;
                if (level != cachedLevel)
                {
                    cachedLevel = level;
                    cachedLabel = string.Format(
                        LocalizationService.Get(
                            "drinking.intoxication"),
                        level);
                }

                string label = cachedLabel;
                GUI.Label(
                    new Rect(x + 6f, y + 3f, 93f, 12f),
                    label,
                    labelStyle);

                IntoxicationProfile profile =
                    IntoxicationStageRules.Evaluate(
                        GameSessionState.IntoxicationLevel);
                GUI.Label(
                    new Rect(
                        x + 99f,
                        y + 3f,
                        width - 105f,
                        12f),
                    LocalizationService.Get(
                        profile.StageNameKey),
                    stageStyle);

                Rect track = new Rect(
                    x + 6f,
                    y + 20f,
                    width - 12f,
                    12f);
                DrawStageTrack(
                    track,
                    GameSessionState.IntoxicationLevel);
                if (GameSessionState.IsHungover)
                {
                    Color ink = RetroUiTheme.AccentPale;
                    ink.a = .45f + .55f * GameSessionState.Hangover.LensPulse;
                    hangoverStyle.normal.textColor = ink;
                    GUI.Label(new Rect(track.x, track.yMax + 2f, track.width, 15f),
                        LocalizationService.Get(HangoverLabelKey), hangoverStyle);
                }
            }
            finally
            {
                GUI.depth = previousDepth;
                RetroUiTheme.EndCanvas(previousMatrix);
            }
        }

        private void EnsureStyles()
        {
            if (labelStyle != null)
            {
                return;
            }

            labelStyle = RetroUiTheme.CreateLabelStyle(
                8,
                TextAnchor.MiddleLeft,
                RetroUiTheme.Text,
                true);
            stageStyle = RetroUiTheme.CreateLabelStyle(
                8,
                TextAnchor.MiddleRight,
                RetroUiTheme.AccentPale,
                true);
            hangoverStyle = RetroUiTheme.CreateLabelStyle(9, TextAnchor.MiddleLeft, RetroUiTheme.AccentPale, true);
        }

        private static void DrawStageTrack(
            Rect track,
            int intoxication)
        {
            const float gap = 2f;
            float segmentWidth =
                (track.width - gap * 4f) / 5f;
            for (int index = 0; index < 5; index++)
            {
                Rect segment = new Rect(
                    track.x + index * (segmentWidth + gap),
                    track.y,
                    segmentWidth,
                    track.height);
                RetroUiTheme.DrawPanel(
                    segment,
                    RetroUiTheme.Ink,
                    RetroUiTheme.BorderMuted,
                    false,
                    0f,
                    1f);
                float fill = Mathf.Clamp01(
                    (intoxication - index * 20f) / 20f);
                if (fill <= 0f)
                {
                    continue;
                }

                float normalized =
                    (index * 20f + fill * 20f) / 100f;
                RetroUiTheme.FillRect(
                    new Rect(
                        segment.x + 1f,
                        segment.y + 1f,
                        Mathf.Floor(
                            (segment.width - 2f) * fill),
                        segment.height - 2f),
                    Color.Lerp(
                        RetroUiTheme.Good,
                        RetroUiTheme.Bad,
                        normalized));
            }
        }
    }
}
