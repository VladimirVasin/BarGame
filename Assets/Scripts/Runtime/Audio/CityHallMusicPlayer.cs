using UnityEngine;

namespace BarPromenade
{
    public sealed class CityHallMusicPlayer : SceneMusicPlayer
    {
        public const string Folder = "Audio/CityHallMusic/";
        private const string Theme = Folder + "city_hall_theme";
        protected override string TrackResourcePath => Theme;

        protected override AudioClip LoadThemeClip()
        {
            AudioClip clip = Resources.Load<AudioClip>(Theme);
            if (clip) return clip;
            foreach (var candidate in Resources.LoadAll<AudioClip>(Folder.TrimEnd('/')))
                if (!clip || string.CompareOrdinal(candidate.name, clip.name) < 0)
                    clip = candidate;
            return clip;
        }
    }
}
