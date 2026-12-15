using System;

namespace BarPromenade
{
    public enum StreetErrand
    {
        Chair, Table, Rug, Dog, Groceries, Garage, Coins, Salvage, Quay, Cart,
        WestSteps, EastSteps, Stool, Linen
    }

    // The resident timetable still owns all commutes. These are short, silent
    // visits by the local cast. Re-entering a district does not restart one.
    public static class CityStreetDay
    {
        public readonly struct Visit
        {
            public readonly bool Open;
            public readonly float Second;
            public readonly int Period;

            internal Visit(bool open, float second, int period)
            { Open = open; Second = second; Period = period; }

            public bool Present => Open && Second < 56f;
        }

        public static Visit At(StreetErrand kind, int seed, int day, double minutes)
        {
            (int start, int end, int period) = kind switch
            {
                StreetErrand.Stool => (10, 19, 189),
                StreetErrand.Linen => (8, 18, 172),
                StreetErrand.Chair => (9, 18, 139),
                StreetErrand.Table => (11, 19, 125),
                StreetErrand.Rug => (8, 17, 157),
                StreetErrand.Dog => (6, 22, 96),
                StreetErrand.Groceries => (9, 21, 104),
                StreetErrand.Garage => (7, 18, 91),
                StreetErrand.Coins => (12, 22, 99),
                StreetErrand.Salvage => (5, 16, 132),
                StreetErrand.Quay => (15, 23, 117),
                StreetErrand.Cart => (7, 17, 93),
                StreetErrand.WestSteps => (8, 19, 142),
                StreetErrand.EastSteps => (10, 21, 115),
                _ => throw new ArgumentOutOfRangeException(nameof(kind))
            };
            // A dog walker is out around the shifts. Shop errands and the
            // return route to the river become more frequent after work.
            if (kind == StreetErrand.Dog && minutes >= 9*60 && minutes < 16*60) period = 178;
            if (minutes >= 17*60 && (kind == StreetErrand.Groceries || kind == StreetErrand.Coins ||
                kind == StreetErrand.Quay)) period -= 23;
            uint hash = unchecked((uint)seed * 0x85EBCA6Bu + ((uint)kind + 1) * 0x27D4EB2Du + (uint)day * 0x9E3779B9u);
            hash ^= hash >> 16;
            double t = minutes / GameTimeState.GameMinutesPerRealSecond;
            int boundary = kind == StreetErrand.Dog ? (minutes < 540 ? 0 : minutes < 960 ? 540 : 960) :
                minutes >= 1020 && end > 17 && (kind == StreetErrand.Groceries || kind == StreetErrand.Coins ||
                kind == StreetErrand.Quay) ? 1020 : 0;
            double offset = hash % 89;
            // Keep the same phase at a change in footfall, even across a
            // district unload. A new period begins only after the last visit.
            if (boundary > 0)
            {
                double elapsed = boundary / GameTimeState.GameMinutesPerRealSecond;
                int previous = kind == StreetErrand.Dog ? 96 : period + 23;
                offset = (elapsed + offset) % previous - elapsed;
                if (kind == StreetErrand.Dog && boundary == 960)
                {
                    double morning = 540 / GameTimeState.GameMinutesPerRealSecond;
                    offset = ((morning + hash % 89) % 96 + elapsed - morning) % 178 - elapsed;
                }
            }
            return new Visit(minutes >= start*60 && minutes < end*60, (float)((t + offset) % period), period);
        }
    }
}
