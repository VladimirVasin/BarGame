using UnityEngine;

namespace BarPromenade
{
    /// <summary>Only scalar simulation state survives City unloading. No scene references.</summary>
    public static class CityFishSupplySession
    {
        private static double lastSessionSeconds;
        private static int shiftDay = -1;
        private static PortShift shift;
        private static int arrears;
        internal static int Due
        {
            get
            {
                ref PortShift today = ref Shift;
                return arrears + (today.Finished(ShiftSeconds) ? today.Outstanding : 0);
            }
        }
        internal static int Collect()
        {
            int due = Due;
            if (due <= 0 || !GameSessionState.TryEarnCash(due, "port_shift")) return 0;
            arrears = 0;
            if (Shift.Finished(ShiftSeconds)) Shift.MarkCollected();
            return due;
        }
        internal static (int Day, PortShift Work, int Arrears) CaptureWages() => (shiftDay, shift, arrears);
        internal static void RestoreWages((int Day, PortShift Work, int Arrears) state)
        {
            (shiftDay, shift, arrears) = state;
            shift.Abandon();
        }
        internal static ref PortShift Shift
        {
            get
            {
                if (shiftDay != GameSessionState.GameDayIndex)
                {
                    arrears += shift.Outstanding;
                    shiftDay = GameSessionState.GameDayIndex;
                    shift = default;
                }
                return ref shift;
            }
        }
        internal static double ShiftSeconds => PortShift.Elapsed(GameSessionState.GameTimeOfDayMinutes);
        private static int scheduledDay = -1;
        internal static bool UsesCalendar { get; private set; } = true;
        public static bool HasStarted { get; private set; }
        public static double WorkingSeconds { get; private set; }
        private static double SessionSeconds => (GameSessionState.GameDayIndex * 1440d +
            GameSessionState.GameTimeOfDayMinutes) / GameTimeState.GameMinutesPerRealSecond;

        // Standalone choreography previews can opt out of the daily timetable.
        public static bool TryStart(bool startPreview)
        {
            if (HasStarted || !startPreview || !GameSessionState.IsGameTimeRunning || GameTimeScaleRuntime.IsPaused)
                return false;
            return TrySetDebugWorkingSeconds(0d);
        }

        internal static double AdvanceScheduled(CityFishSupplyCycle cycle, float rate, double maximum)
        {
            if (!GameSessionState.IsGameTimeRunning || GameTimeScaleRuntime.IsPaused) return WorkingSeconds;
            if (!UsesCalendar) return Advance(rate, maximum);

            int day = GameSessionState.GameDayIndex;
            double minute = GameSessionState.GameTimeOfDayMinutes;
            double end = cycle.BatchStart((long)day + 1) - .001d;
            // Both dock carts use the driver's aisle. Queue the truck at its
            // normal fetch boundary, never partway through carrying a lot.
            if (minute < CityPortCycle.UnmoorMinute && (Shift.Reserved || ShiftSeconds < Shift.CartsClearAt))
                end = System.Math.Min(end, cycle.TransferUnitStart(CityFishSupplyStage.LoadFish, 0, day) - .001d);
            if (scheduledDay != day && minute >= CityPortCycle.ApproachStartMinute)
            {
                scheduledDay = day;
                HasStarted = true;
                double elapsed = CityPortCycle.UnloadStartSeconds +
                    (minute - CityPortCycle.ReadyToUnloadMinute) * GameTimeState.RealSecondsPerGameMinute;
                WorkingSeconds = System.Math.Min(cycle.BatchStart(day) + elapsed, end);
                lastSessionSeconds = SessionSeconds;
            }
            if (scheduledDay != day)
            {
                // After midnight finish the last visit before opening another.
                if (HasStarted) return Advance(rate, System.Math.Min(cycle.BatchStart(day) - .001d, maximum));
                return WorkingSeconds;
            }

            // A missed interval or a blocked truck cannot keep the ship at the
            // berth after departure. The finished unload still feeds this batch.
            if (minute >= CityPortCycle.UnmoorMinute)
                WorkingSeconds = System.Math.Max(WorkingSeconds, cycle.PortEventTime(CityPortCycle.UnloadEndSeconds, day));
            return Advance(rate, System.Math.Min(end, maximum));
        }

        internal static double VesselSeconds(double supplyPortSeconds) => UsesCalendar
            ? Shift.VesselSeconds(GameSessionState.GameDayIndex, GameSessionState.GameTimeOfDayMinutes)
            : supplyPortSeconds;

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
            UsesCalendar = false;
            return true;
        }

        internal static (bool Started, double Working, double Last, int Day, bool Calendar) CaptureCheckpoint()
            => (HasStarted, WorkingSeconds, lastSessionSeconds, scheduledDay, UsesCalendar);

        internal static void RestoreCheckpoint((bool Started, double Working, double Last, int Day, bool Calendar) state)
        {
            HasStarted = state.Started;
            WorkingSeconds = state.Working;
            lastSessionSeconds = state.Last;
            scheduledDay = state.Day;
            UsesCalendar = state.Calendar;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        public static void ResetForNewGame()
        {
            HasStarted = false;
            scheduledDay = shiftDay = -1;
            arrears = 0;
            shift = default;
            UsesCalendar = true;
            lastSessionSeconds = WorkingSeconds = 0;
        }
    }
}
