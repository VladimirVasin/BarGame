using System;

namespace BarPromenade
{
    // One timetable in calendar time. There is no per-horn timer or mutable shuffle cursor.
    internal static class CityBroadcastPlan
    {
        internal const int PowerNotice = 50;
        internal const int PowerMinute = 22 * 60 + 5;
        internal const int Count = 66;
        private static readonly int[] Minutes = {
            420, 445, 490, 550, 600, 650, 752, 844, 943,
            1035, 1111, 1191, 1265, PowerMinute, 1380, 1435
        };

        internal static int At(int day, double minute, out double seconds)
        {
            if (minute < 420) { seconds = 0; return -1; }
            for (int i = Minutes.Length - 1; i >= 0; i--)
            {
                seconds = (minute - Minutes[i]) / GameTimeState.GameMinutesPerRealSecond;
                if (seconds < -2) continue;
                if (seconds >= 60) break;
                // Coprime strides form a full deck in each shift, including across midnight.
                long d = day;
                return i switch
                {
                    0 => 65, // power restored
                    1 or 2 or 3 => (int)(((d * 3 + i - 1) * 7) % 10),
                    >= 4 and <= 8 => 10 + (int)(((d * 5 + i - 4) * 13) % 30),
                    9 or 10 or 11 => 40 + (int)(((d * 3 + i - 9) * 3) % 10),
                    12 => 51 + day % 7,
                    13 => PowerNotice,
                    14 => 58 + (int)(d % 6),
                    _ => 64 // final call before midnight
                };
            }
            seconds = 0;
            return -1;
        }

        internal static QwenSpeechBank.Take Recording(int id)
        {
            string number = id.ToString("D2", System.Globalization.CultureInfo.InvariantCulture);
            string role = "broadcast.f", key = role + "." + number;
            string text = LocalizationService.Get(key);
            if (text == key)
            {
                role = "broadcast.m";
                text = LocalizationService.Get(role + "." + number);
            }
            if (!QwenSpeechBank.Current.TryFind(role, text, out var take))
                throw new InvalidOperationException("Missing broadcast recording " + number);
            return take;
        }
    }
}
