namespace BarPromenade
{
    public enum ChurchPhase { Quiet, Gathering, Organ, OpeningChoir, Reading, Homily, Silence, ClosingChoir, Dismissal }

    /// <summary>One timetable in game minutes. Clip offsets and entrances use real seconds within it.</summary>
    public readonly struct ChurchServiceTime
    {
        public const int NoonStart = 10 * 60;
        public const int EveningStart = 18 * 60;
        public const int DurationMinutes = 120;
        public const int NoonEnd = NoonStart + DurationMinutes;
        public const int EveningEnd = EveningStart + DurationMinutes;
        public const int PreparationMinutes = 10;
        public const int DepartureMinutes = 15;
        public const float Opening = 12f, Reading = 34f, Homily = 58f;
        // Four passages of speech, with a sung response after each of the first three.
        public const float LineSeconds = 6f, ResponseSeconds = 18f;
        public const int LineCount = 60;
        private const float Passage = 16 * LineSeconds;
        private const float Cycle = Passage + ResponseSeconds;
        public const float Length = (float)(DurationMinutes / GameTimeState.GameMinutesPerRealSecond);
        public const float Closing = Length - 25f, Silence = Closing - 8f;
        public static bool ConfessionOpen(double minutes) =>
            minutes >= NoonStart && minutes < NoonEnd || minutes >= EveningStart && minutes < EveningEnd;
        public readonly ChurchPhase Phase;
        public readonly float Seconds;
        public readonly bool Evening;
        public bool Attended => Phase != ChurchPhase.Quiet;
        public readonly int Response;
        public readonly int Line;
        public bool DuringReadingOrHomily => Phase == ChurchPhase.Reading || Phase == ChurchPhase.Homily;
        public bool Singing => Phase == ChurchPhase.OpeningChoir || Phase == ChurchPhase.ClosingChoir || DuringReadingOrHomily;
        public bool Speaking => Line >= 0;
        public float SongOffset => DuringReadingOrHomily ? Seconds - Reading :
            Phase == ChurchPhase.ClosingChoir ? Seconds - Closing : Seconds;
        public bool Playing => Phase == ChurchPhase.Organ || Singing;

        // Read the same seats as the rendered recording, including on a direct
        // arrival mid-verse. The neighbouring bars cue raising/lowering the book.
        public bool Sings(int seat, float ahead = 0f)
        {
            float t = Seconds + ahead;
            if (t < Opening || t >= Length) return false;
            if (t < Reading || t >= Closing) return true;
            return t < Silence && (ChurchChoirScore.At(t - Reading) & (1 << seat)) != 0;
        }

        public ChurchServiceTime(double minutes)
        {
            Evening = minutes >= EveningStart - PreparationMinutes;
            double local = minutes - (Evening ? EveningStart : NoonStart);
            Seconds = (float)(local / GameTimeState.GameMinutesPerRealSecond);
            Phase = local < -PreparationMinutes || local >= DurationMinutes + DepartureMinutes ? ChurchPhase.Quiet
                : local < 0 ? ChurchPhase.Gathering
                : local >= DurationMinutes ? ChurchPhase.Dismissal
                : Seconds < Opening ? ChurchPhase.Organ
                : Seconds < Reading ? ChurchPhase.OpeningChoir
                : Seconds < Homily ? ChurchPhase.Reading
                : Seconds < Silence ? ChurchPhase.Homily
                : Seconds < Closing ? ChurchPhase.Silence : ChurchPhase.ClosingChoir;
            Line = Response = -1;
            if (!DuringReadingOrHomily) return;
            float elapsed = Seconds - Reading;
            int passage = (int)(elapsed / Cycle);
            if (elapsed - passage * Cycle >= Passage) Response = passage;
            else Line = (int)((elapsed - passage * ResponseSeconds) / LineSeconds);
        }
    }
}
