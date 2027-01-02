using UnityEngine;

namespace BarPromenade
{
    public sealed class MainMenuMusicPlayer : SceneMusicPlayer
    {
        public const string ResourcePath = "Audio/MainMenuMusic/main_menu_theme";

        public const string FallbackPath = CityMusicPlayer.ResourceFolder + "/city_theme";
        protected override string TrackResourcePath => ResourcePath;
        protected override float OutputVolume => MusicMix.CityOutputVolume;

        protected override AudioClip LoadThemeClip()
        {
            AudioClip titleTheme = base.LoadThemeClip();
            return titleTheme != null ? titleTheme : Resources.Load<AudioClip>(FallbackPath);
        }
    }
}
