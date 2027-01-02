using System;

namespace BarPromenade
{
    /// <summary>One session's street score. Keeps no scene objects or clips alive.</summary>
    public sealed class CityMusicPlaylist
    {
        private readonly Random random;
        private readonly bool[] missing;
        private readonly bool[] played;
        private int last = -1;

        public int Track { get; private set; }
        public int Sample { get; set; }
        public float GapSeconds { get; private set; }

        public CityMusicPlaylist(int count, int seed)
        {
            if (count < 1) throw new ArgumentOutOfRangeException(nameof(count));
            random = new Random(seed);
            missing = new bool[count];
            played = new bool[count];
            // First visit always opens with the first supplied track.
            Track = 0;
        }

        public void AdvanceGap(float seconds) => GapSeconds = Math.Max(0f, GapSeconds - seconds);

        public void FinishTrack()
        {
            last = Track;
            played[last] = true;
            GapSeconds = random.Next(15, 31);
            SelectNext();
        }

        public void SkipMissing()
        {
            missing[Track] = true;
            SelectNext();
        }

        private void SelectNext()
        {
            Sample = 0;
            Track = Draw();
            if (Track >= 0) return;

            Array.Clear(played, 0, played.Length);
            Track = Draw();
            // A single surviving recording can repeat. An empty catalog stays silent.
            if (Track < 0 && last >= 0 && !missing[last]) Track = last;
        }

        private int Draw()
        {
            int selection = -1;
            int candidates = 0;
            for (int i = 0; i < played.Length; i++)
                if (!missing[i] && !played[i] && i != last && random.Next(++candidates) == 0)
                    selection = i;
            return selection;
        }
    }
}
