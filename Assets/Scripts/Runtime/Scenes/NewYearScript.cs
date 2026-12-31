namespace BarPromenade
{
    // One ordering for staging, speech casting and the four-way toast.
    internal static class NewYearScript
    {
        internal const int All = -1;
        internal const string Guest = "newspecial.guest";
        internal const int Slate = 1, Recording = 2;
        internal const int Wishes = 2, Question = 3, Call = 4, Music = 5;
        // The last word of Yulia's recorded question begins here.
        internal const float PunchIn = 1.07f;
        internal static readonly string[] Roles =
            { "hero", DefaultNpcPopulation.TheaterKeeper, CemeteryEngraver.Role, Guest };

        internal static readonly (int Actor, string Key)[][] Sections =
        {
            new[]
            {
                (1, "newspecial.serious"),
                (2, "newspecial.take"),
                (0, "newspecial.recording")
            },
            new[]
            {
                (0, "newspecial.thanks"),
                (0, "newspecial.friends"),
                (0, "newspecial.love"),
                (2, "newspecial.year"),
                (0, "newspecial.cue"),
                (1, "newspecial.time")
            },
            new[]
            {
                (0, "newspecial.us"),
                (All, "newspecial.cheer")
            }
        };
    }

    // All room cues are relative to the first movement away from the blue raster.
    internal static class NewYearEpilogueTiming
    {
        internal const float Start = NewYearTiming.BlueAt + NewYearTiming.EndHold;
        internal const float Reverse = 5.55f, Portrait = 9.35f, Tear = 9.65f, Raise = 13.25f;
        internal const float FirstGulp = 15.18f;
        internal const int VisibleGulps = 4, Gulps = VisibleGulps + 2;
        // Add 220 ms to each successive gap, including both off-screen gulps.
        internal static float At(int index) => FirstGulp + .70f * index + .22f * index * (index - 1) / 2;
        internal static readonly float Black = At(VisibleGulps - 1) + .4f;
        internal static readonly float End = Black + 5f;
    }

    // Tape, cork flight, camera and actors share the uninterrupted camcorder
    // clock. At the table we wait for each recorded take to finish instead.
    internal static class NewYearTiming
    {
        internal const float NoSignal = 3f;
        internal const float Setup = NoSignal + 1.52f, RecordKey = Setup + .25f;
        internal const float FirstWord = Setup + .76f, SlateAt = Setup + 3.78f, PopTime = Setup + 5.40f;
        internal const float RecordingAt = PopTime + 2.80f;
        internal const float Reaction = 2.60f, Kiss = 1.52f, Star = 1.48f;
        internal const float StarDock = .83f, TitleReveal = StarDock + .44f;
        internal const float TitleDuration = 4.16f;
        // Seconds from the four-way toast. The entire dropout precedes the blue hold.
        internal const float TrackingLoss = 13.4f, BlueAt = 16f, EndHold = 5f;
        internal static float Power(float t) => NewYearCut.Smooth(.14f,.56f,t-NoSignal);
        // One long turn past the keeper's glasses, then a shorter correction.
        internal static float FocusRing(float t) => NewYearCut.Smooth(.44f,1.04f,t-NoSignal) -
            .35f*NewYearCut.Smooth(NoSignal+1.13f,Setup-.04f,t);
        internal static float Stand(float elapsed) => NewYearCut.Smooth(1.33f,2.05f,elapsed);

        internal static float TableHold(int line) => line switch
        {
            0 => 1.41f,
            1 => 1.62f,
            NewYearScript.Wishes => -.37f, // Yulia deliberately interrupts.
            NewYearScript.Question => 1.92f,
            NewYearScript.Call => 1.36f,
            NewYearScript.Music => .13f + NewYearMusicWipe.Lead,
            _ => .63f
        };
    }
}
