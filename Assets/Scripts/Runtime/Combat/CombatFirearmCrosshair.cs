using UnityEngine;

namespace BarPromenade
{
    internal static class CombatFirearmCrosshair
    {
        internal static float BaseSpread(CombatActor actor) => 1f + (actor.IsShotgun ? 5f : 0f) +
            Mathf.Ceil((actor.IsShotgun ? 10f : 6f) * actor.FirearmAimMovementAmount);

        internal static void Draw(RetroUiCanvas canvas, Camera camera, CombatActor actor, Vector3 aimPoint, float spread)
        {
            Vector3 centre = camera.WorldToScreenPoint(aimPoint);
            if (centre.z <= 0f || centre.x < 0f || centre.x >= Screen.width ||
                centre.y < 0f || centre.y >= Screen.height) return;

            Vector2 point = canvas.ScreenToLogical(new Vector2(centre.x, Screen.height - centre.y));
            point = new Vector2(Mathf.Round(point.x), Mathf.Round(point.y));
            Color colour = actor.PistolBodyAvailable && actor.Firearm.CanFire && actor.PistolAimAligned
                ? RetroUiTheme.Text : RetroUiTheme.Muted;
            RetroUiTheme.FillRect(new Rect(point.x - 2f, point.y - 2f, 4f, 4f), RetroUiTheme.Ink);
            DrawPistolCrosshairArms(point, spread, RetroUiTheme.Ink, 1f);
            DrawPistolCrosshairArms(point, spread, colour, 0f);
            RetroUiTheme.FillRect(new Rect(point.x - 1f, point.y - 1f, 2f, 2f), colour);
        }

        private static void DrawPistolCrosshairArms(Vector2 point, float spread, Color colour, float rim)
        {
            RetroUiTheme.FillRect(new Rect(point.x - 4f - spread - rim, point.y - 1f - rim, 3f + rim * 2f, 2f + rim * 2f), colour);
            RetroUiTheme.FillRect(new Rect(point.x + 1f + spread - rim, point.y - 1f - rim, 3f + rim * 2f, 2f + rim * 2f), colour);
            RetroUiTheme.FillRect(new Rect(point.x - 1f - rim, point.y - 4f - spread - rim, 2f + rim * 2f, 3f + rim * 2f), colour);
            RetroUiTheme.FillRect(new Rect(point.x - 1f - rim, point.y + 1f + spread - rim, 2f + rim * 2f, 3f + rim * 2f), colour);
        }
    }
}
