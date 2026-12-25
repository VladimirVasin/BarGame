using System;

namespace BarPromenade
{
    public sealed class GameTimeState
    {
        public const float RealSecondsPerGameMinute = 6f;
        public const float RealSecondsPerGameDay = MinutesPerDay * RealSecondsPerGameMinute;
        public const double GameMinutesPerRealSecond = MinutesPerDay / (double)RealSecondsPerGameDay;

        private const int MinutesPerHour = 60;
        private const int MinutesPerDay = 24 * MinutesPerHour;
        private const int InitialMinuteOfDay = (5 * MinutesPerHour) + 59;
        private const int WakeMinuteOfDay = 6 * MinutesPerHour;

        // Sum seconds before converting so six one-second ticks reach a full
        // minute exactly, including at midnight.
        private double timeOfDaySeconds;

        public GameTimeState()
        {
            Reset();
        }

        public bool IsRunning { get; private set; }
        public int DayIndex { get; private set; }
        public int DayNumber => DayIndex == int.MaxValue
            ? int.MaxValue
            : DayIndex + 1;
        public int Hour => MinuteOfDay / MinutesPerHour;
        public int Minute => MinuteOfDay % MinutesPerHour;
        public int MinuteOfDay => (int)Math.Floor(TimeOfDayMinutes);
        public double TimeOfDayMinutes => timeOfDaySeconds / RealSecondsPerGameMinute;
        public double DayFraction => timeOfDaySeconds / RealSecondsPerGameDay;

        public readonly struct Checkpoint
        {
            internal readonly double Seconds;
            internal readonly int Day;
            internal readonly bool Running;
            internal Checkpoint(GameTimeState state)
            { Seconds = state.timeOfDaySeconds; Day = state.DayIndex; Running = state.IsRunning; }
        }

        public Checkpoint CaptureCheckpoint() => new Checkpoint(this);
        public void RestoreCheckpoint(Checkpoint saved)
        { timeOfDaySeconds = saved.Seconds; DayIndex = saved.Day; IsRunning = saved.Running; }

        public void Reset()
        {
            IsRunning = false;
            DayIndex = 0;
            timeOfDaySeconds = InitialMinuteOfDay * RealSecondsPerGameMinute;
        }

        public bool TryStartFromWake()
        {
            return TryStartAt(WakeMinuteOfDay);
        }

        /// <summary>
        /// Starts day one at a chosen minute. Callers that want a later hour
        /// use this rather than starting and then advancing: advancing is
        /// elapsed time and ages the hero's needs with it.
        /// </summary>
        public bool TryStartAt(int minuteOfDay)
        {
            return TryPrepareAt(minuteOfDay) && TryStartPrepared();
        }

        /// <summary>Sets a stopped day-one clock without elapsing time or starting simulation.</summary>
        public bool TryPrepareAt(int minuteOfDay)
        {
            if (IsRunning || minuteOfDay < 0 || minuteOfDay >= MinutesPerDay) return false;
            DayIndex = 0;
            timeOfDaySeconds = minuteOfDay * RealSecondsPerGameMinute;
            return true;
        }

        /// <summary>Starts the stopped clock at its already prepared minute.</summary>
        public bool TryStartPrepared()
        {
            if (IsRunning) return false;
            IsRunning = true;
            return true;
        }

        public bool TrySetDayNumber(int dayNumber)
        {
            if (dayNumber < 1)
            {
                return false;
            }

            int dayIndex = dayNumber - 1;
            if (DayIndex == dayIndex)
            {
                return false;
            }

            DayIndex = dayIndex;
            return true;
        }

        public double Advance(float scaledDelta)
        {
            if (!IsRunning ||
                scaledDelta <= 0f ||
                float.IsNaN(scaledDelta) ||
                float.IsInfinity(scaledDelta))
            {
                return 0d;
            }

            double advancedGameMinutes =
                scaledDelta * GameMinutesPerRealSecond;
            double combinedSeconds = timeOfDaySeconds + scaledDelta;
            double completedDays = Math.Floor(combinedSeconds / RealSecondsPerGameDay);
            if (completedDays <= 0d)
            {
                timeOfDaySeconds = combinedSeconds;
                return advancedGameMinutes;
            }

            timeOfDaySeconds = combinedSeconds % RealSecondsPerGameDay;
            if (completedDays >= int.MaxValue ||
                DayIndex > int.MaxValue - (int)completedDays)
            {
                DayIndex = int.MaxValue;
                return advancedGameMinutes;
            }

            DayIndex += (int)completedDays;
            return advancedGameMinutes;
        }
    }
}
