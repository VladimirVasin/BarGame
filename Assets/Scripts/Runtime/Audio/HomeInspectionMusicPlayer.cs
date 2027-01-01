namespace BarPromenade
{
    internal sealed class HomeInspectionMusicPlayer : SceneMusicPlayer
    {
        internal const string ResourcePath = HomeMusicPlayer.ResourceFolder + "/inspection_theme";
        protected override string TrackResourcePath => ResourcePath;
        protected override float OutputVolume => MusicMix.HomeInspectionOutputVolume;
        protected override bool PlayOnLoad => false;
    }
}
