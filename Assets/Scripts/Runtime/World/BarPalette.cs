using UnityEngine;

namespace BarPromenade
{
    /// <summary>Authored surface tints and counter lamps of the city bar.</summary>
    internal static class BarPalette
    {
        internal static readonly Color CounterWoodTint = new Color(.075f, .024f, .017f);
        internal static readonly Color WallTint = new Color(.29f, .075f, .075f);
        internal static readonly Color PendantColor = new Color(1f, .54f, .20f);
        internal const float PendantIntensityScale = .9f;
        internal static readonly Color SignAccentColor = new Color(1f, .62f, .28f);
        internal static readonly Color FloorTint = new Color(.14f, .06f, .042f);
        internal static readonly Color CeilingTint = Color.Lerp(WallTint, Color.black, .78f);
        internal static readonly Color WallPanelTint = Color.Lerp(WallTint, Color.black, .58f);
        internal static readonly Color DarkWoodTint = Color.Lerp(CounterWoodTint, Color.black, .28f);
        internal static readonly Color WoodTint = new Color(.16f, .055f, .028f);
        internal static readonly Color UpholsteryTint = new Color(.30f, .035f, .045f);
        internal static readonly Color MetalTint = new Color(.86f, .46f, .14f);
        internal static readonly Color GlassTint = Color.Lerp(new Color(.055f, .18f, .19f), PendantColor, .2f);
        internal static readonly Color SignGlowColor = SignAccentColor * 2.6f;
    }
}
