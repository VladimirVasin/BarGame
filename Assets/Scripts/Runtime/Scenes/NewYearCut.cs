using UnityEngine;
using static UnityEngine.Mathf;
using static BarPromenade.NewYearSet;

namespace BarPromenade
{
    internal enum NewYearShot
    {
        Take, Titles, Speech, Toast,
        Television, Early, Director, Spotlight, Bow, Snow, Line, Spin,
        Bench, Shuffle, Offer, Stomp, FaceOff, Hide, Counter, Trip, Floor, Rescue,
        Bartender, Gondola, Sway, Dockers, Guests, Selfie, Photo, Company, Circle,
        Chorus, Fruit, Pour, Invite
    }

    // One continuous music clock. Acting, props and camera share a take, but
    // dialogue cues never restart the camera path or a neighbour's reaction.
    internal readonly struct NewYearCut
    {
        internal const float Pickup = .27f, Step = 60f / 138;
        internal const float SoloStart = 28.10f;
        internal readonly NewYearShot Shot;
        internal readonly NewYearSet Set;
        internal readonly float Seconds, Duration, Song;
        internal float U => Clamp01(Seconds / Duration);
        internal float Beat => (Song - Pickup) / Step;
        internal bool Dance => (int)Shot >= (int)NewYearShot.Television;
        internal float SoloLight => Shot switch
        {
            NewYearShot.Early => Smooth(SoloStart-5*Step,SoloStart,Song),
            NewYearShot.Director or NewYearShot.Spotlight => 1,
            NewYearShot.Bow => 1-Ease(2.55f,4.28f),
            _ => 0
        };
        internal bool Table => Shot is NewYearShot.Titles or NewYearShot.Speech or NewYearShot.Toast or
            NewYearShot.Fruit or NewYearShot.Pour or NewYearShot.Invite;
        // Let the last instrumental bars settle into the first spoken toast.
        internal float ToastBlend => Shot == NewYearShot.Toast ? 1 :
            Shot == NewYearShot.Invite ? Ease(Duration-2.1f,Duration-.12f) : 0;
        internal bool Crowd => Shot is NewYearShot.Company or NewYearShot.Circle or NewYearShot.Chorus;
        internal float Ring => Smooth(190,194,Song) * (1-Smooth(199,202,Song));
        internal static float Smooth(float a, float b, float t) => SmoothStep(0,1,InverseLerp(a,b,t));
        internal float Ease(float a,float b) => Smooth(a,b,Seconds);
        internal float Hold(float a, float b, float c, float d) => Ease(a,b)*(1-Ease(c,d));

        internal NewYearCut(NewYearShot shot, NewYearSet set, float seconds, float duration, float song=0)
        {
            Shot = shot;
            Set = set;
            Seconds = seconds;
            Duration = duration;
            Song = song;
        }

        // In points measured against the supplied master. The first eight counts
        // of each big section are staged differently, with a held breath going in.
        private static readonly (float Start, NewYearShot Shot, NewYearSet Set)[] Edit =
        {
            (0, NewYearShot.Television, Stage), (14.18f, NewYearShot.Early, Stage),
            (SoloStart, NewYearShot.Director, Stage), (35.05f, NewYearShot.Spotlight, Stage),
            (52.45f, NewYearShot.Bow, Stage), (56.80f, NewYearShot.Snow, Village),
            (67.24f, NewYearShot.Line, Village), (77.67f, NewYearShot.Spin, Village),
            (84.62f, NewYearShot.Bench, Workshop), (89.84f, NewYearShot.Shuffle, Workshop),
            (101.99f, NewYearShot.Offer, Quay), (111.57f, NewYearShot.Stomp, Quay),
            (119.40f, NewYearShot.FaceOff, Bar), (129.83f, NewYearShot.Hide, Bar),
            (134.18f, NewYearShot.Counter, Bar), (138.53f, NewYearShot.Trip, Bar),
            (141.14f, NewYearShot.Floor, Bar), (143.75f, NewYearShot.Rescue, Bar),
            (147.23f, NewYearShot.Gondola, Cabin), (NewYearCableway.Meet, NewYearShot.Sway, Cabin),
            (164.62f, NewYearShot.Dockers, Quay), (168.09f, NewYearShot.Guests, Bar),
            (171.57f, NewYearShot.Selfie, Stage), (176.79f, NewYearShot.Bartender, Bar),
            (180.26f, NewYearShot.Photo, Stage), (182.00f, NewYearShot.Company, Village),
            (190.70f, NewYearShot.Circle, Village), (201.13f, NewYearShot.Chorus, Village),
            (209.83f, NewYearShot.Fruit, Village), (213.31f, NewYearShot.Pour, Village),
            (221.13f, NewYearShot.Invite, Village)
        };

        internal static NewYearCut Music(float t, float length)
        {
            if (length < 28) return new NewYearCut(NewYearShot.Snow,Village,t,length,t);
            int i = 0;
            while (i+1 < Edit.Length && t >= Edit[i+1].Start) ++i;
            var take = Edit[i];
            float end = i+1 < Edit.Length ? Edit[i+1].Start : length;
            float beat = (t-Pickup)/Step;
            // Cut the background on the accents without restarting either
            // the dancers' stride or the tracking shot across the square.
            var set = take.Set;
            if (take.Shot == NewYearShot.Snow)
                set = beat switch
                {
                    >= 136 and < 142 => Quay,
                    >= 142 and < 148 => Stage,
                    _ => Village
                };
            // The shutter holds the actual rigs and camera while the music continues.
            float sample = take.Shot == NewYearShot.Photo ? Min(t, take.Start+.44f) : t;
            // Ease into and out of the rewind. Audio stays on the master.
            if (take.Shot == NewYearShot.Stomp)
                sample-=1.65f*Step*Smooth(264.65f,266,beat)*(1-Smooth(266,268,beat));
            return new NewYearCut(take.Shot, set, sample-take.Start, end-take.Start, sample);
        }
    }
}
