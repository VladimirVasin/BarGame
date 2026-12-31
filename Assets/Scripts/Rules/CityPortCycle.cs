using System;

namespace BarPromenade
{
    public enum CityPortCycleStage
    {
        Approach,
        Moor,
        Prepare,
        Unload,
        Secure,
        Unmoor,
        Depart,
        Idle
    }

    public enum CityPortCargoStage
    {
        None,
        LowerHook,
        Hoist,
        Slew,
        LowerLoad,
        Unhook,
        Trolley,
        Return
    }

    /// <summary>
    /// One complete port state, reconstructed without firing events. Cargo
    /// counts are cumulative within CycleIndex; landed cargo includes stored
    /// cargo. A cargo's identity is the pair (CycleIndex, CargoIndex).
    /// </summary>
    public readonly struct CityPortCycleSnapshot
    {
        internal CityPortCycleSnapshot(
            long cycleIndex,
            CityPortCycleStage stage,
            double secondsInStage,
            double stageDuration,
            int cargoIndex,
            double secondsInCargo,
            CityPortCargoStage cargoStage,
            float cargoStageProgress,
            int landedCargo,
            int storedCargo)
        {
            CycleIndex = cycleIndex;
            Stage = stage;
            SecondsInStage = secondsInStage;
            StageProgress = (float)(secondsInStage / stageDuration);
            CargoIndex = cargoIndex;
            SecondsInCargo = secondsInCargo;
            CargoProgress = (float)(secondsInCargo / CityPortCycle.CargoDurationSeconds);
            CargoStage = cargoStage;
            CargoStageProgress = cargoStageProgress;
            LandedCargo = landedCargo;
            StoredCargo = storedCargo;
        }

        public long CycleIndex { get; }
        public CityPortCycleStage Stage { get; }
        public double SecondsInStage { get; }
        public float StageProgress { get; }
        /// <summary>Clamped to the first/last cargo outside unloading.</summary>
        public int CargoIndex { get; }
        public double SecondsInCargo { get; }
        public float CargoProgress { get; }
        public CityPortCargoStage CargoStage { get; }
        public float CargoStageProgress { get; }
        public int ActiveCraneIndex => Stage == CityPortCycleStage.Unload
            ? 0 : -1;
        public int LandedCargo { get; }
        public int StoredCargo { get; }
        public bool VesselPresent => Stage != CityPortCycleStage.Idle;
        public float EngineLoad => Stage == CityPortCycleStage.Approach ? 1f - StageProgress :
            Stage == CityPortCycleStage.Depart ? StageProgress : 0f;
    }

    /// <summary>One daily catch. The west winch works by calendar, even outside City.
    /// The east winch takes from the other end. Only the current pair of cages
    /// is above the hold feed. Each eight stored cages make one shipping lot.</summary>
    public struct PortShift
    {
        public const int LotSize = 8;
        public const int Total = CityPortCycle.CargoCount * LotSize;
        public const int Rate = 2;
        public const double Interval = 90;
        private const double Prep = Interval - CityPortCycle.CargoDurationSeconds;
        public int East { get; private set; }
        public int Manual { get; private set; }
        public bool Joined { get; set; }
        public bool Collected { get; private set; }
        public int Outstanding => Collected ? 0 : Earnings;
        public void MarkCollected() => Collected = true;
        public bool Finished(double time) => Remaining(time) == 0 ||
            time >= Elapsed(CityPortCycle.ManualHandoverMinute);
        public int Earnings => Manual * Rate;
        public double CartStart { get; private set; }
        public bool Reserved { get; private set; }
        public int WestLimit => Total - East - (Reserved ? 1 : 0);
        public static double Elapsed(double minute) =>
            (minute - CityPortCycle.ReadyToUnloadMinute) * GameTimeState.RealSecondsPerGameMinute;

        private static int WestAt(double time, double point) =>
            Math.Max(0, (int)Math.Floor((time - Prep - point) / Interval) + 1);
        public int WestLanded(double time) => Math.Min(WestLimit, WestAt(time, CityPortCycle.LandedAtSeconds));
        public int Remaining(double time) => Total - WestLanded(time) - East;
        public bool CanTake(double time) => !Reserved && time >= 0 && time < WestLimit * Interval &&
            WestLimit > WestAt(time, 0);
        public bool TryReserve(double time)
        {
            if (!CanTake(time)) return false;
            Reserved = true;
            return true;
        }
        public void Abandon() => Reserved = false;
        public bool CartReady(double time) => East == 0 || time >= CartStart + 36;
        public int Stored(double time) => Math.Min(WestLimit, WestAt(time, CityPortCycle.StoredAtSeconds))
            + East - (East > 0 && time < CartStart + 18 ? 1 : 0);

        public bool TryLand(double time, bool manual)
        {
            if (!Reserved || !CartReady(time)) return false;
            Reserved = false;
            East++;
            if (manual) Manual++;
            // West cart occupies [54,90). Allow the hook time to rise first.
            double ready = time + 3;
            double phase = ready % Interval;
            CartStart = phase <= 18 || time >= WestLimit * Interval ? ready : ready + Interval - phase;
            return true;
        }

        public double CartsClearAt => Math.Max(WestLimit * Interval, East > 0 ? CartStart + 36 : 0);

        public double VesselSeconds(int day, double minute)
        {
            double t = Elapsed(minute);
            if (t < 0 || minute >= CityPortCycle.UnmoorMinute)
                return CityPortCycle.ScheduledSeconds(day, minute);
            double start = day * CityPortCycle.CycleDurationSeconds;
            double finish = CartsClearAt;
            if (!Reserved && t >= finish)
                return start + CityPortCycle.UnloadEndSeconds +
                    Math.Min(t - finish, CityPortCycle.SecureDurationSeconds - .001);
            // Reuse the west choreography. No new GameObjects per lift.
            double phase = t < WestLimit * Interval ? Math.Max(0, t % Interval - Prep) : 0;
            return start + CityPortCycle.UnloadStartSeconds + phase;
        }
    }

    /// <summary>
    /// Finite three-load visits sampled from absolute scaled session seconds.
    /// Intervals include their start and exclude their end, so seeking, pausing
    /// and rebuilding the scene cannot repeat a handoff or add another load.
    /// </summary>
    public static class CityPortCycle
    {
        public const int CargoCount = 3;
        public const int ShiftStartMinute = 6 * 60;
        public const int ShiftEndMinute = 14 * 60;
        public const int ReadyToUnloadMinute = 7 * 60;
        public const int UnmoorMinute = 14 * 60;
        public const int ManualHandoverMinute = UnmoorMinute - 15;
        public static bool IsPlayerShiftOpen(double minuteOfDay) =>
            minuteOfDay >= ShiftStartMinute && minuteOfDay < ShiftEndMinute;

        public const double ApproachDurationSeconds = 70d;
        public const double MoorDurationSeconds = 26d;
        public const double PrepareDurationSeconds = 14d;
        public const double CargoDurationSeconds = 64d;
        public const double UnloadDurationSeconds = CargoCount * CargoDurationSeconds;
        public const double SecureDurationSeconds = 14d;
        public const double UnmoorDurationSeconds = 20d;
        public const double DepartDurationSeconds = 70d;
        public const double IdleDurationSeconds = 26d;
        public const double UnloadStartSeconds = ApproachDurationSeconds +
            MoorDurationSeconds + PrepareDurationSeconds;
        public const double UnloadEndSeconds = UnloadStartSeconds + UnloadDurationSeconds;
        public const double UnmoorStartSeconds = UnloadEndSeconds + SecureDurationSeconds;
        public const double IdleStartSeconds = UnmoorStartSeconds + UnmoorDurationSeconds + DepartDurationSeconds;
        public const double CycleDurationSeconds = IdleStartSeconds + IdleDurationSeconds;
        public const double ApproachStartMinute = ReadyToUnloadMinute -
            UnloadStartSeconds * GameTimeState.GameMinutesPerRealSecond;

        public static double ScheduledSeconds(int day, double minute, double? supplyPortSeconds = null)
        {
            double start = day * CycleDurationSeconds;
            if (minute < ApproachStartMinute)
                return Math.Max(0, day - 1) * CycleDurationSeconds + IdleStartSeconds;
            if (minute < ReadyToUnloadMinute)
                return start + (minute - ApproachStartMinute) / GameTimeState.GameMinutesPerRealSecond;
            if (minute < UnmoorMinute)
            {
                double local = supplyPortSeconds.HasValue ? supplyPortSeconds.Value - start :
                    (minute - ApproachStartMinute) / GameTimeState.GameMinutesPerRealSecond;
                return start + Math.Max(UnloadStartSeconds, Math.Min(UnmoorStartSeconds - .001d, local));
            }
            return start + Math.Min(IdleStartSeconds,
                UnmoorStartSeconds + (minute - UnmoorMinute) / GameTimeState.GameMinutesPerRealSecond);
        }

        public const double HookedAtSeconds = 6d;
        public const double HoistedAtSeconds = 12d;
        public const double SlewedAtSeconds = 20d;
        public const double LandedAtSeconds = 25d;
        public const double UnhookedAtSeconds = 28d;
        public const double StoredAtSeconds = 46d;
        /// <summary>Door crossings for the canonical warehouse route and
        /// trolley. Runtime measures its placed route; focused coverage keeps
        /// standalone rule sampling aligned with that authored geometry.</summary>
        public const double DefaultDockWorkerStoreExitAtSeconds = 57.18104507576412d;
        public const double DefaultTrolleyStoreEntryAtSeconds = 33.58818479962432d;

        private static readonly double[] StageDurations =
        {
            ApproachDurationSeconds,
            MoorDurationSeconds,
            PrepareDurationSeconds,
            UnloadDurationSeconds,
            SecureDurationSeconds,
            UnmoorDurationSeconds,
            DepartDurationSeconds,
            IdleDurationSeconds
        };

        private static readonly double[] CargoStageEnds =
        {
            HookedAtSeconds,
            HoistedAtSeconds,
            SlewedAtSeconds,
            LandedAtSeconds,
            UnhookedAtSeconds,
            StoredAtSeconds,
            CargoDurationSeconds
        };

        public static CityPortCycleSnapshot Sample(double seconds)
        {
            if (double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds < 0d)
                throw new ArgumentOutOfRangeException(nameof(seconds));

            double cycle = Math.Floor(seconds / CycleDurationSeconds);
            if (cycle >= long.MaxValue)
                throw new ArgumentOutOfRangeException(nameof(seconds));

            double stageSeconds = seconds % CycleDurationSeconds;
            int stageIndex = 0;
            while (stageIndex < StageDurations.Length - 1 &&
                   stageSeconds >= StageDurations[stageIndex])
            {
                stageSeconds -= StageDurations[stageIndex++];
            }

            var stage = (CityPortCycleStage)stageIndex;
            int cargoIndex;
            double cargoSeconds;
            int landed;
            int stored;
            var cargoStage = CityPortCargoStage.None;
            float cargoStageProgress = 0f;
            if (stage == CityPortCycleStage.Unload)
            {
                cargoIndex = (int)(stageSeconds / CargoDurationSeconds);
                cargoSeconds = stageSeconds % CargoDurationSeconds;
                landed = cargoIndex + (cargoSeconds >= LandedAtSeconds ? 1 : 0);
                stored = cargoIndex + (cargoSeconds >= StoredAtSeconds ? 1 : 0);
                int cargoStageIndex = 0;
                double previousEnd = 0d;
                while (cargoStageIndex < CargoStageEnds.Length - 1 &&
                       cargoSeconds >= CargoStageEnds[cargoStageIndex])
                {
                    previousEnd = CargoStageEnds[cargoStageIndex++];
                }

                cargoStage = (CityPortCargoStage)(cargoStageIndex + 1);
                cargoStageProgress = (float)((cargoSeconds - previousEnd) /
                    (CargoStageEnds[cargoStageIndex] - previousEnd));
            }
            else
            {
                bool unloaded = stageIndex > (int)CityPortCycleStage.Unload;
                cargoIndex = unloaded ? CargoCount - 1 : 0;
                cargoSeconds = unloaded ? CargoDurationSeconds : 0d;
                landed = stored = unloaded ? CargoCount : 0;
            }

            return new CityPortCycleSnapshot(
                (long)cycle, stage, stageSeconds, StageDurations[stageIndex],
                cargoIndex, cargoSeconds, cargoStage, cargoStageProgress,
                landed, stored);
        }
    }
}
