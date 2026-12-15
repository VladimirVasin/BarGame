namespace BarPromenade
{
    /// <summary>
    /// Only crossing the curtain releases the scene track. The service has
    /// its own organ and choir, independent of the confessional.
    /// </summary>
    public sealed class ChurchMusicPlayer : SceneMusicPlayer
    {
        public const string ResourceFolder = "Audio/ChurchMusic";
        public const string TrackName = "church_theme";
        public const string ResourcePath =
            ResourceFolder + "/" + TrackName;
        public const float ThemeOutputVolume =
            MusicMix.ChurchOutputVolume;

        protected override string TrackResourcePath => ResourcePath;
        protected override float OutputVolume => ThemeOutputVolume;
        protected override bool InitiallySuppressed => true;
        protected override float SuppressionFadeOutSeconds => 1.5f;
    }
}
