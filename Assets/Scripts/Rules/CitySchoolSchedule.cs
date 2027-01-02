namespace BarPromenade
{
    public static class CitySchoolSchedule
    {
        public const int FirstBell = 480, Dismissal = 780;
        public static bool TeachingDay(int dayNumber) => (dayNumber - 1) % 7 < 5;
        public static bool Recess(int minute) => minute is >= 600 and < 620 or >= 720 and < 740;
        public static bool Bell(int minute) => minute is FirstBell or 600 or 620 or 720 or 740 or Dismissal;
        public static int LeaveClass(int pupil) => Dismissal + pupil * 9;
        public static int LeaveHome(int pupil) => 450 + pupil * 4;
        public static int ReturnHome(int pupil) => 1020 + pupil * 5;
        public static bool CanPlay(int dayNumber, double minute, int pupil) =>
            minute >= (TeachingDay(dayNumber) ? LeaveClass(pupil) + 9 : 480) && minute < ReturnHome(pupil);
    }
}
