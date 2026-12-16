using UnityEngine;

namespace BarPromenade
{
    // Both HUDs read the same living body. Their visibility clocks stay local to the scene.
    internal struct GameplayHudMeter
    {
        private float lastHealth, hold, fade;
        internal float HealthOpacity => Mathf.SmoothStep(0f, 1f, fade);

        internal void Reset(float health, bool preserveBaseline = false)
        {
            if (!preserveBaseline) lastHealth = health;
            hold = fade = 0f;
        }

        internal void AdvanceHealth(MeleeCombatant body, float seconds)
        {
            hold = body.Health != lastHealth ? 3f : Mathf.Max(0f, hold - seconds);
            lastHealth = body.Health;
            fade = FadeHud(fade, hold > 0f || body.Health < body.Settings.MaxHealth, seconds);
        }

        internal static float FadeHud(float value, bool show, float seconds) =>
            Mathf.MoveTowards(value, show ? 1f : 0f, seconds / (show ? .15f : .3f));

        internal static GUIStyle CreateCaption() =>
            RetroUiTheme.CreateLabelStyle(8, TextAnchor.MiddleLeft, RetroUiTheme.Text);

        internal static void DrawHealth(GUIStyle caption, Rect rect, MeleeCombatant body, float opacity) =>
            Draw(caption, rect, "combat.health", body.Health, body.Settings.MaxHealth, opacity, true);

        internal static void Draw(GUIStyle hudCaption, Rect rect, string key, float value, float max, float opacity,
            bool health, float limit = -1f)
        {
            if (opacity <= 0f) return;
            RetroUiTheme.FillRect(rect, RetroUiTheme.Fade(RetroUiTheme.Ink, .75f * opacity));
            DrawLabel(new Rect(rect.x + 4, rect.y - 1, rect.width - 8, 12), LocalizationService.Get(key), hudCaption, opacity);
            Rect track = new Rect(rect.x + 4, rect.yMax - 5, rect.width - 8, health ? 3 : 2);
            RetroUiTheme.FillRect(track, RetroUiTheme.Fade(RetroUiTheme.BorderMuted, opacity));
            RetroUiTheme.FillRect(new Rect(track.x, track.y, track.width * Mathf.Clamp01(value / max), track.height),
                RetroUiTheme.Fade(health ? RetroUiTheme.AccentPale : RetroUiTheme.Text, opacity));
            if (health && value <= max * .25f)
                RetroUiTheme.FillRect(new Rect(rect.x - 3, rect.y, 1, rect.height), RetroUiTheme.Fade(RetroUiTheme.Text, opacity));
            if (limit >= 0f)
                RetroUiTheme.FillRect(new Rect(track.x + (track.width - 1) * limit, track.y - 1, 1, track.height + 2),
                    RetroUiTheme.Fade(RetroUiTheme.AccentPale, opacity));
        }

        internal static void DrawLabel(Rect rect, string text, GUIStyle style, float opacity)
        {
            Color previous = GUI.color;
            GUI.color = RetroUiTheme.Fade(previous, opacity);
            try { GUI.Label(rect, text, style); }
            finally { GUI.color = previous; }
        }
    }
}
