using UnityEngine;
using static BarPromenade.RetroSfxId;
using Act = BarPromenade.NewYearSpecialRoot.Act;

namespace BarPromenade
{
    internal sealed class NewYearFoley : System.IDisposable
    {
        private readonly AudioSource effects;
        private readonly AudioClip gulp, zoom, rustle, kiss;
        private readonly (float At, AudioClip Clip, float Gain)[] cues;
        private AudioClip horn, star, musicWipe;

        internal NewYearFoley(AudioSource effects, AudioClip ovation, AudioClip clink)
        {
            this.effects = effects;
            var bank = RetroAudioService.EnsureInstalled();
            gulp = bank.GetClip(DrinkGulp);
            var wind = bank.GetClip(SwingAir);
            zoom = bank.GetClip(SwingAir,1);
            rustle = bank.GetClip(GarmentRustle);
            horn = CityOffshoreBoatSynthesis.CreateHornClip(53, 0);
            kiss = Resources.Load<AudioClip>("NewYearSet/AirKiss");
            star = NewYearTapeAudio.CreateStar();
            musicWipe = NewYearTapeAudio.CreateMusicWipe();

            // In song order, on the unwarped clock even during the foreman's rewind.
            cues = new (float, AudioClip, float)[]
            {
                // The company steps back, Sania reaches for the lens, then takes a bow.
                (NewYearCut.SoloStart - 2*NewYearCut.Step, bank.GetClip(FootstepWood), .17f),
                (NewYearCut.SoloStart + 3.34f, bank.GetClip(PalmCatch), .15f),
                (NewYearCut.Pickup + 127.5f*NewYearCut.Step, bank.GetClip(PalmCatch, 1), .13f),

                // Two plants in the boot close-up, then Yulia sets the graver down.
                (70.96f, bank.GetClip(FootstepSnow), .19f),
                (71.43f, bank.GetClip(FootstepSnow, 1), .14f),
                (87.62f, bank.GetClip(LidTap), .24f),
                (NewYearWorkshop.Bump, RecordedFoley.Master("BarChair"), .13f),
                // The first glass transient is 49 ms into the recording.
                (NewYearWorkshop.Impact - .049f, RecordedFoley.Master("LampBurst", rate: 24000), .28f),

                (103.67f, clink, .21f),
                (107.93f, gulp, .42f),
                (110.30f, bank.GetClip(EatBite), .27f),
                (116.88f, horn, .11f),
                (118.02f, bank.GetClip(ShoeSkid), .19f),

                // Cover the lens, drop it, pick it up.
                (133.61f, bank.GetClip(HandPass), .14f),
                (141.11f, RecordedFoley.Master("BottleOnWood"), .57f),
                (144.35f, rustle, .19f),

                (NewYearCableway.Meet, bank.GetClip(RailTouch), .16f),
                (NewYearCableway.Release, wind, .13f),
                (NewYearCableway.Landing, bank.GetClip(FootstepSnow, 2), .58f),
                (180.70f, bank.GetClip(LampClick), .84f),

                // The recording builds for ten seconds. Its crest falls on the crowd's cheer.
                (189.00f, ovation, .19f),
                (215.18f, RecordedFoley.Master("Pour"), .54f),
                (230.76f, bank.GetClip(Slosh), .15f)
            };
        }

        internal void Advance(Act act, int line, float previous, float elapsed, float length)
        {
            void Hit(float at, AudioClip clip, float gain)
            {
                // Don't replay missed contacts after a seek or stall.
                if (previous < at && elapsed >= at && elapsed-at < .32f && clip)
                    effects.PlayOneShot(clip,gain);
            }
            switch (act)
            {
                case Act.Opening when line==NewYearScript.Recording:
                    // The lip transient is 143 ms into the take, just before the breath.
                    Hit(length-NewYearTapeAudio.StarLead-.18f,kiss,.66f);
                    // The Foley source carries the tail across the cut after the tape stops.
                    Hit(length-NewYearTapeAudio.StarLead,star,1f);
                    break;
                case Act.Friends when line==NewYearScript.Question:
                    Hit(NewYearScript.PunchIn,zoom,.14f);
                    Hit(NewYearScript.PunchIn+.46f,rustle,.12f);
                    break;
                case Act.Friends when line==NewYearScript.Music:
                    Hit(length-NewYearMusicWipe.Lead,musicWipe,1f);
                    break;
                case Act.Toast when line==1: Hit(2.89f,gulp,.31f); break;
                case Act.Dance:
                    foreach (var cue in cues)
                    {
                        if (cue.At > elapsed) break;
                        Hit(cue.At,cue.Clip,cue.Gain);
                    }
                    break;
            }
        }

        public void Dispose()
        {
            // All other clips belong to Resources or the shared sound bank.
            if (horn) Object.Destroy(horn);
            if (star) Object.Destroy(star);
            if (musicWipe) Object.Destroy(musicWipe);
            horn = star = musicWipe = null;
        }
    }
}
