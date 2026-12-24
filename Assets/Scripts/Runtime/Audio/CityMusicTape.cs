using UnityEngine;
using UnityEngine.SceneManagement;

namespace BarPromenade
{
    // Follow the carrier's original supply even when its exit tail is detached.
    // The shared game clock also handles pause, time skips and retained rooms.
    internal struct CityMusicTape
    {
        private const float RunDownSeconds = 3f;
        private CityPowerGrid grid;
        private float originalCutoff;
        private double previousMinute;
        public float Speed { get; private set; }
        public float Gain { get; private set; }
        public bool Stopped => Gain == 0f;

        internal void Bind(Scene scene)
        {
            grid = CityPowerGrid.ForScene(scene);
            previousMinute = GameSessionState.GameTimeOfDayMinutes;
            // A new carrier has no running reel to wind down.
            Speed = Gain = grid && (previousMinute < CityPowerSchedule.Restore ||
                !grid.MusicPowerRestored) ? 0f : 1f;
        }

        internal bool Refresh(AudioLowPassFilter tone)
        {
            if (!grid) return false;
            double minute = GameSessionState.GameTimeOfDayMinutes;
            if (minute == previousMinute) return false;
            previousMinute = minute;
            if (minute >= CityPowerSchedule.Restore)
            {
                if (Gain == 1f || !grid.MusicPowerRestored) return false;
                Speed = Gain = 1f;
                if (originalCutoff > 0) tone.cutoffFrequency = originalCutoff;
                originalCutoff = 0;
                return true;
            }

            if (Stopped) return false;
            float seconds = (float)(minute / GameTimeState.GameMinutesPerRealSecond);
            if (seconds >= RunDownSeconds)
            {
                Speed = Gain = 0;
                return true;
            }

            if (originalCutoff == 0) originalCutoff = tone.cutoffFrequency;
            float progress = seconds / RunDownSeconds;
            // Briefly catch, slip free, then snag harder as the flywheel runs out.
            float snag = Catch(seconds, .46f, .15f) + Catch(seconds, 1.13f, .23f);
            float tension = Mathf.SmoothStep(0f, 1f, progress);
            float drag = 1f - tension;
            float flutter = Mathf.Sin(seconds * 37f) * .043f + Mathf.Sin(seconds * 9f) * .075f;
            Speed = Mathf.Max(.025f, drag * (1f - .55f * snag + flutter * Mathf.Clamp01(seconds * 4f)));
            Gain = (1f - progress * progress) * (1f - .72f * snag);
            tone.cutoffFrequency = Mathf.Lerp(340f, originalCutoff, drag * drag * (1f - .84f * snag));
            return true;
        }

        private static float Catch(float seconds, float center, float width) =>
            Mathf.SmoothStep(1, 0, Mathf.Clamp01(Mathf.Abs(seconds - center) / width));
    }
}
