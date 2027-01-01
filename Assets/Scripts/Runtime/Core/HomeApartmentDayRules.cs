namespace BarPromenade
{
    /// <summary>
    /// Shared bounds for the authored apartment presets and calendar-based city stages.
    /// Each caller supplies its own independent value.
    /// </summary>
    public static class HomeApartmentDayRules
    {
        public const int FirstDayNumber = 1;
        public const int LastDayNumber = 7;

        public static int ResolveDay(int gameDayNumber)
        {
            return gameDayNumber < FirstDayNumber
                ? FirstDayNumber
                : gameDayNumber > LastDayNumber
                    ? LastDayNumber
                    : gameDayNumber;
        }
    }
}
