using System;
using UnityEngine;

namespace BarPromenade
{
    /// <summary>The title illustration and its local animation layers.</summary>
    internal sealed class StartMenuArtwork
    {
        private static readonly int MenuPhases = Shader.PropertyToID("_MenuPhases");
        private static readonly int MenuDetails = Shader.PropertyToID("_MenuDetails");
        private static readonly int Lightning = Shader.PropertyToID("_MenuLightning");
        private static readonly int BarWall = Shader.PropertyToID("_BarWall");
        private static readonly int BarGuests = Shader.PropertyToID("_BarGuests");
        private Texture2D texture, wall, guests;
        private Material material;
        private bool loaded;

        private static readonly int Gust = Shader.PropertyToID("_MenuGust");

        public void Draw(double elapsedSeconds, Vector4 flash, float gust)
        {
            if (Event.current.type != EventType.Repaint) return;
            if (!loaded)
            {
                loaded = true;
                texture = Resources.Load<Texture2D>("UI/StartMenuBar");
                Shader shader = Resources.Load<Shader>("Shaders/StartMenuBar");
                if (texture != null && shader != null && shader.isSupported)
                {
                    material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
                    wall = Resources.Load<Texture2D>("UI/StartMenuBarWall");
                    guests = Resources.Load<Texture2D>("UI/StartMenuBarGuests");
                }
            }

            if (texture == null) return;

            // Fit the painted shot so unusual viewport ratios cannot crop the doorway
            // or the puddle. The UI uses its own shared logical canvas over this frame.
            float width = Mathf.Min(Screen.width, Screen.height * (16f / 9f));
            float height = width * (9f / 16f);
            var frame = new Rect((Screen.width - width) * .5f, (Screen.height - height) * .5f, width, height);
            if (material == null)
            {
                RetroUiTexture.DrawTexture(frame, texture, ScaleMode.StretchToFill, false);
                return;
            }

            // A shader refresh during a live menu can reset its material state.
            // Submit the layers alongside their clock on the repaint that uses them.
            material.SetTexture(BarWall, wall);
            material.SetTexture(BarGuests, guests);
            material.SetVector(Lightning,flash);
            material.SetFloat(Gust, gust);
            material.SetVector(MenuDetails, new Vector4(wall != null ? 1f : 0f, guests != null ? 1f : 0f));
            material.SetVector(MenuPhases, new Vector4(
                (float)(elapsedSeconds % 12.0),
                (float)(elapsedSeconds % 36.0),
                (float)Math.Sin(elapsedSeconds * (2.0 * Math.PI / 21.0)),
                (float)(elapsedSeconds % 60.0)));
            Graphics.DrawTexture(frame, texture, new Rect(0f, 0f, 1f, 1f),
                0, 0, 0, 0, Color.white, material, 0);
        }

        public void Release()
        {
            if (material != null) UnityEngine.Object.Destroy(material);
            if (texture != null) Resources.UnloadAsset(texture);
            if (wall != null) Resources.UnloadAsset(wall);
            if (guests != null) Resources.UnloadAsset(guests);
            material = null;
            texture = null;
            wall = null;
            guests = null;
            loaded = false;
        }
    }
}
