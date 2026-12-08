using UnityEngine;

namespace BarPromenade
{
    internal sealed class PrologueNightmareMusicPlayer : SceneMusicPlayer
    {
        internal const string ResourcePath = "Audio/PrologueNightmareMusic/prologue_theme";
        protected override string TrackResourcePath => ResourcePath;
        protected override float OutputVolume => .60f;
        protected override bool PlayOnLoad => false;

        protected override void Awake()
        {
            base.Awake();
            if (ActiveClip == null)
            {
                enabled = false;
                return;
            }

            ToneFilter.cutoffFrequency = 5400f;
            Source.reverbZoneMix = 0f;
            var space = gameObject.AddComponent<AudioReverbFilter>();
            space.reverbPreset = AudioReverbPreset.User;
            space.dryLevel = 0f;
            space.room = -800f;
            space.roomHF = -1900f;
            space.decayTime = 2.7f;
            space.decayHFRatio = .52f;
            space.reflectionsLevel = -1500f;
            space.reflectionsDelay = .041f;
            space.reverbLevel = -650f;
            space.reverbDelay = .055f;
        }

        protected override void Update()
        {
            if (!GameTimeScaleRuntime.IsPaused && !PauseMenuController.IsAnyPaused) base.Update();
        }
    }
}
