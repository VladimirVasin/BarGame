using UnityEngine;

namespace BarPromenade
{
    /// <summary>Only scalar simulation state survives City unloading. No scene references.</summary>
    public static class CityFishSupplySession
    {
        private static double lastSessionSeconds;
        public static bool HasStarted { get; private set; }
        public static double WorkingSeconds { get; private set; }
        private static double SessionSeconds => (GameSessionState.GameDayIndex * 1440d +
            GameSessionState.GameTimeOfDayMinutes) / GameTimeState.GameMinutesPerRealSecond;

        public static bool TryStart(bool heroAtDocks)
        {
            if (HasStarted || !heroAtDocks || !GameSessionState.IsGameTimeRunning || GameTimeScaleRuntime.IsPaused)
                return false;
            // Time spent elsewhere before the first visit is not port time.
            // This session latch survives unloading City; returning never restarts it.
            lastSessionSeconds = SessionSeconds;
            HasStarted = true;
            return true;
        }

        public static double Advance(bool blocked)
            => Advance(blocked ? 0f : 1f);

        public static double Advance(float rate, double maximum = double.PositiveInfinity)
        {
            if (!HasStarted) return 0d;
            double now = SessionSeconds;
            if (now >= lastSessionSeconds)
                WorkingSeconds += System.Math.Min((now - lastSessionSeconds) * Mathf.Clamp01(rate),
                    System.Math.Max(0d, maximum - WorkingSeconds));
            lastSessionSeconds = now;
            return WorkingSeconds;
        }

        /// <summary>The City debug delivery selects only this supply timeline.
        /// Rebase against the unchanged calendar so closing a paused menu
        /// continues from the selected pose without adding earlier elapsed time.</summary>
        public static bool TrySetDebugWorkingSeconds(double seconds)
        {
            if (double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds < 0d) return false;
            WorkingSeconds = seconds;
            lastSessionSeconds = SessionSeconds;
            HasStarted = true;
            return true;
        }

        internal static (bool Started, double Working, double Last) CaptureCheckpoint()
            => (HasStarted, WorkingSeconds, lastSessionSeconds);

        internal static void RestoreCheckpoint((bool Started, double Working, double Last) state)
        {
            HasStarted = state.Started;
            WorkingSeconds = state.Working;
            lastSessionSeconds = state.Last;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        public static void ResetForNewGame()
        {
            HasStarted = false;
            lastSessionSeconds = WorkingSeconds = 0;
        }
    }
}
