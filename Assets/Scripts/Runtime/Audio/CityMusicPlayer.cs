using UnityEngine;

namespace BarPromenade
{
    public sealed class CityMusicPlayer : SceneMusicPlayer
    {
        public const string ResourceFolder = "Audio/CityMusic";
        public const string TrackName = "city_theme_01";
        public const string ResourcePath = ResourceFolder + "/" + TrackName;
        public const float ThemeOutputVolume = MusicMix.CityOutputVolume;
        internal static readonly string[] Tracks =
        {
            ResourcePath,
            ResourceFolder + "/city_theme_02",
            ResourceFolder + "/city_theme_03"
        };

        private static CityMusicPlaylist session;
        internal CityMusicPlaylist Playlist { get; private set; }
        private int loadedTrack;
        private float endGain = 1f;
        private bool started;

        internal static void ResetSession() => session = null;

        protected override void Awake()
        {
            // Detached tails retain their own session across a new game.
            Playlist = session ??= new CityMusicPlaylist(Tracks.Length, System.Environment.TickCount);
            base.Awake();
        }

        protected override bool LoopTrack => false;
        protected override bool DelayPlayback => Playlist.GapSeconds > 0f;
        protected override bool InitiallySuppressed => GameSessionState.CarDashboard.RadioOn;
        protected override float OutputVolume => ThemeOutputVolume * endGain;
        protected override string TrackResourcePath => Tracks[Playlist.Track];

        protected override AudioClip LoadThemeClip()
        {
            started = false;
            endGain = 1f;
            while (Playlist.Track >= 0)
            {
                loadedTrack = Playlist.Track;
                AudioClip clip = base.LoadThemeClip();
                if (clip != null && clip.loadState != AudioDataLoadState.Failed) return clip;
                Playlist.SkipMissing();
            }
            return null;
        }

        protected override void PrepareForPlayback()
        {
            // The previous carrier can keep advancing during a door fade.
            // Read its final position only once the mix lets this source start.
            if (loadedTrack == Playlist.Track && Playlist.Sample > 0)
                Source.timeSamples = Mathf.Min(Playlist.Sample, ActiveClip.samples - 1);
            started = true;
        }

        protected override void Update()
        {
            bool paused = AudioListener.pause || GameTimeScaleRuntime.IsPaused;
            if (!paused && IsFadeInDeferred && DelayPlayback && !MusicMix.IsFadeOutActive)
                Playlist.AdvanceGap(Time.unscaledDeltaTime);

            if (started && ActiveClip != null && loadedTrack == Playlist.Track)
            {
                if (Source.isPlaying)
                {
                    CapturePosition();
                    float remaining = (ActiveClip.samples - Playlist.Sample) / (float)ActiveClip.frequency;
                    // Follow the audible end even when intoxication slows the transport.
                    float gain = Mathf.SmoothStep(0f, 1f, remaining / MusicMix.FadeOutSeconds);
                    if (gain != endGain)
                    {
                        endGain = gain;
                        ApplyNormalizedGain(NormalizedGain);
                    }
                }
                else if (!paused && !IsSceneExitFadeRequested && !IsPlaybackSuppressed &&
                         (PlaybackState == SceneMusicPlaybackState.Playing ||
                          PlaybackState == SceneMusicPlaybackState.FadingIn))
                {
                    Playlist.FinishTrack();
                    ReloadTheme();
                }
            }

            base.Update();
        }

        private void CapturePosition()
        {
            int sample = Source.timeSamples;
            if (sample > 0) Playlist.Sample = sample;
        }

        protected override void PrepareForSceneExitFade()
        {
            if (started && Source.isPlaying && loadedTrack == Playlist.Track)
                CapturePosition();
        }

        protected override void OnDisable()
        {
            if (started && Source != null && Source.isPlaying && loadedTrack == Playlist.Track)
                CapturePosition();
            base.OnDisable();
        }
    }
}
