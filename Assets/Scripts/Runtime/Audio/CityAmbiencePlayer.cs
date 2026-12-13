using UnityEngine;

namespace BarPromenade
{
    // Diffuse air follows the actual land-use cell. Local fixtures keep their
    // own positions, schedules and occlusion in CitySoundscapeDirector.
    public sealed partial class CityAmbiencePlayer
    {
        private CityLayout layout;
        private CityDistrictStreamingPlan districts;
        private Transform hero;
        private AudioClip homes, works, park, coast, court, still, fallback;
        private AudioSource other;
        private AudioClip target;
        private float untilSample;

        internal void Bind(CityLayout city, Transform player, CityDistrictStreamingPlan partition = null)
        {
            layout = city;
            districts = partition;
            hero = player;
            if (other == null)
            {
                fallback = ActiveClip;
                homes = Air("AirHomes");
                works = Air("AirWorks");
                park = Air("AirPark");
                coast = Air("AirCoast");
                court = Air("AirCourt");
                still = Air("AirStill");
                // Both sources share the object's low pass. Only a crossing
                // needs a second playing source.
                other = gameObject.AddComponent<AudioSource>();
                other.playOnAwake = false;
                other.loop = true;
                other.dopplerLevel = 0f;
                other.spatialBlend = 0f;
                other.priority = Source.priority;
                other.outputAudioMixerGroup = Source.outputAudioMixerGroup;
            }
            StartAtHero();
        }

        private AudioClip Air(string key) =>
            RecordedFoley.Master(key, 8 * RetroAmbienceSynthesis.SampleRate) ?? fallback;

        private AudioClip AtHero()
        {
            if (districts != null && districts.IsRidge(hero.position)) return court;
            var cell = Vector2Int.FloorToInt(layout.GetWorldGridCoordinate(hero.position));
            if (!layout.TryGetArea(cell, out CityAreaDefinition area)) return fallback;
            return area.Archetype switch
            {
                CityDistrictKind.Residential or CityDistrictKind.Nightlife => homes,
                CityDistrictKind.Industrial or CityDistrictKind.OldTown => works,
                CityDistrictKind.CentralPark => park,
                CityDistrictKind.NorthWaterfront => coast,
                CityDistrictKind.Yard => court,
                CityDistrictKind.Church or CityDistrictKind.Cemetery => still,
                _ => fallback
            };
        }

        private void StartAtHero()
        {
            Source.Stop();
            other.Stop();
            other.clip = null;
            other.volume = 0f;
            target = AtHero();
            Source.clip = target;
            Source.volume = OutputVolume;
            untilSample = .2f;
            if (isActiveAndEnabled) Source.Play();
        }

        protected override void OnEnable()
        {
            if (other != null && hero != null) StartAtHero();
            else base.OnEnable();
        }

        private void OnDisable()
        {
            if (other == null) return;
            Source.Stop();
            other.Stop();
        }

        private void Update()
        {
            if (hero != null && !GameTimeScaleRuntime.IsPaused && !AudioListener.pause)
                AdvanceMix(Time.deltaTime);
        }

        internal void AdvanceMix(float seconds)
        {
            untilSample -= seconds;
            if (untilSample <= 0f)
            {
                target = AtHero();
                untilSample = .2f;
            }
            if (other.clip == null)
            {
                if (target == Source.clip) return;
                other.clip = target;
                other.timeSamples = Source.timeSamples % target.samples;
                other.Play();
            }

            // Reverse immediately on a U-turn. A third district waits for
            // the occupied channel to fade out before replacing its clip.
            float goal = target == Source.clip ? 0f : OutputVolume;
            float gain = Mathf.MoveTowards(other.volume, goal, seconds * OutputVolume / 1.2f);
            other.volume = gain;
            Source.volume = OutputVolume - gain;
            if (gain != goal) return;
            if (gain > 0f) (Source, other) = (other, Source);
            other.Stop();
            other.clip = null;
        }
    }
}
