using UnityEngine;

namespace BarPromenade
{
    // The painted street has its own weather clock. The new game's calendar stays stopped.
    internal sealed class StartMenuStorm : MonoBehaviour
    {
        private const int StormSeed = 7;
        private readonly System.Random drops = new(StormSeed);
        private CityThunderSoundPlayer thunder;
        private RetroAudioService audioService;
        private AudioSource contact;
        private MountainRoadWindSoundPlayer wind;
        private CityMusicPlayer music;
        private double nextDrop;
        private long lastStrike = -1;

        internal Vector4 Flash { get; private set; }
        internal float Gust { get; private set; }

        private void Awake()
        {
            gameObject.AddComponent<CityRainSoundPlayer>().SetIntensity(GameWeatherRules.HeavyRainIntensity);
            thunder = gameObject.AddComponent<CityThunderSoundPlayer>();
            var windHost = new GameObject("Wind across the title street");
            windHost.transform.SetParent(transform, false);
            wind = windHost.AddComponent<MountainRoadWindSoundPlayer>();
            audioService = RetroAudioService.EnsureInstalled();
            var gutter = new GameObject("Rain on the gutter and pavement");
            gutter.transform.SetParent(transform,false);
            contact = gutter.AddComponent<AudioSource>();
            contact.playOnAwake = false;
            contact.priority = 160;
            GameAudioMixer.Route(contact,GameAudioGroup.SfxWorld);
        }

        private void OnEnable()
        {
            if (music == null)
            {
                var carrier = new GameObject("Title city theme");
                carrier.transform.SetParent(transform, false);
                music = carrier.AddComponent<CityMusicPlayer>();
                music.SetPlaybackSuppressed(false);
            }
            else music.ResumeWithFadeIn();
        }

        internal void Advance(double seconds, Transform listener)
        {
            var crosswind = new WindSample(270f, GameWeatherRules.ThunderstormWindStrength);
            float pulse = CityWindField.Gust(crosswind, (float)(seconds * .46)).Strength01;
            Gust = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.35f, .95f, pulse));
            wind.SetNormalizedStrength(Gust);
            if (seconds >= nextDrop)
            {
                bool metal = drops.Next(3) == 0;
                var cue = metal ? RetroSfxId.RainOnSheet : RetroSfxId.RainOnStone;
                contact.clip = audioService.GetClip(cue,drops.Next(3));
                contact.panStereo = metal ? .60f : (float)drops.NextDouble()*.70f-.50f;
                contact.pitch = .90f+.20f*(float)drops.NextDouble();
                contact.volume = metal ? .16f : .21f;
                if (contact.clip) contact.Play();
                nextDrop = seconds+.28+.61*drops.NextDouble();
            }

            // One weather minute per real second gives short flashes on the ordinary city schedule.
            LightningSample strike = GameWeatherRules.EvaluateLightning(StormSeed,seconds,forcedThunderstorm:true);
            if (!strike.IsFlashing) { Flash = Vector4.zero; return; }
            float direction = Mathf.Sin(strike.AzimuthDegrees*Mathf.Deg2Rad);
            float skyX = .239f+.081f*direction;
            Flash = new Vector4(strike.FlashIntensity*Mathf.Lerp(1f,.45f,strike.DistanceFactor),
                skyX,strike.AzimuthDegrees,strike.DistanceFactor);
            if (lastStrike == strike.StrikeId) return;
            lastStrike = strike.StrikeId;
            float bearing = listener.eulerAngles.y+Mathf.Atan((skyX-.5f)*1.55f)*Mathf.Rad2Deg;
            thunder.PlayStrike(strike.DistanceFactor,bearing,listener.position);
        }

        private void OnDisable()
        {
            Gust = 0f;
            Flash = Vector4.zero;
            if (music && !music.IsSceneExitFadeRequested) music.FadeOutAndPause(0f);
            if (thunder) thunder.StopAll();
            if (contact) contact.Stop();
        }
    }
}
