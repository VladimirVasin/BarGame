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
        private AudioClip old, nightlife, ridge, harbour, late, lateWorks, lateCourt;
        private CityPortPlan port;
        private AudioSource other;
        private AudioLowPassFilter secondFilter;
        private int lastMinute = -1;
        private AudioClip target;
        private float untilSample, otherLevel;
        private float doorGain = 1f;

        // Keep the district handover moving even behind a closed door.
        internal void SetDoorGain(float gain)
        {
            doorGain = gain;
            Source.volume = (OutputVolume - otherLevel) * gain;
            other.volume = otherLevel * gain;
        }

        internal void Bind(CityLayout city, Transform player, CityDistrictStreamingPlan partition = null,
            CityPortPlan portPlan = null)
        {
            layout = city;
            districts = partition;
            port = portPlan;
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
                old = Air("AirOld");
                nightlife = Air("AirNightlife");
                ridge = Air("AirRidge");
                harbour = Air("AirPort");
                late = Air("AirLate");
                lateWorks = Air("AirLateWorks");
                lateCourt = Air("AirLateCourt");
                // Adding a source to the live filtered bed can trigger playback
                // before AddComponent returns. Arm the idle channel while inactive.
                var channel = new GameObject("District Air Crossfade");
                channel.SetActive(false);
                channel.transform.SetParent(transform, false);
                other = channel.AddComponent<AudioSource>();
                other.playOnAwake = false;
                other.loop = true;
                other.dopplerLevel = 0f;
                other.spatialBlend = 0f;
                other.priority = Source.priority;
                other.outputAudioMixerGroup = Source.outputAudioMixerGroup;
                secondFilter = channel.AddComponent<AudioLowPassFilter>();
                secondFilter.lowpassResonanceQ = ToneFilter.lowpassResonanceQ;
                channel.SetActive(true);
            }
            StartAtHero();
        }

        private AudioClip Air(string key) => RecordedFoley.Bed(key) ?? fallback;

        private AudioClip AtHero()
        {
            // Both sides of a reversible fade follow the same dawn and dusk curve.
            int minute = GameSessionState.GameMinuteOfDay;
            if (minute != lastMinute)
            {
                float night = GameTimeDayNightRules.Evaluate(minute).NightFactor;
                ToneFilter.cutoffFrequency = secondFilter.cutoffFrequency = Mathf.Lerp(CutoffFrequency, 2450f, night);
                lastMinute = minute;
            }
            Vector3 p = hero.position;
            if (districts != null && districts.IsRidge(p)) return ridge;
            var point = new Vector2(p.x, p.z);
            if (port != null && (port.LandBounds.Contains(point) || port.BreakwaterBounds.Contains(point)
                || port.BreakwaterHeadBounds.Contains(point))) return harbour;
            var cell = Vector2Int.FloorToInt(layout.GetWorldGridCoordinate(p));
            return layout.TryGetArea(cell, out CityAreaDefinition area)
                ? DistrictAir(area.Archetype, GameSessionState.GameHour, CityPowerGrid.At(p))
                : fallback;
        }

        internal AudioClip DistrictAir(CityDistrictKind kind, int hour, float supply)
        {
            bool quiet = hour >= 22 || hour < 5;
            bool dark = supply < .05f;
            return kind switch
            {
                CityDistrictKind.Residential => quiet || dark ? late : homes,
                CityDistrictKind.Nightlife => dark || hour < 5 ? late : nightlife,
                CityDistrictKind.Industrial => dark ? lateWorks : works,
                CityDistrictKind.OldTown => quiet ? lateCourt : old,
                CityDistrictKind.CentralPark => park,
                CityDistrictKind.NorthWaterfront => coast,
                CityDistrictKind.Yard => quiet ? lateCourt : court,
                CityDistrictKind.Church or CityDistrictKind.Cemetery => still,
                _ => fallback
            };
        }

        private void StartAtHero()
        {
            // On reactivation the child may not be enabled yet. Always restart
            // on the parent's channel, even after an odd number of handovers.
            if (Source.gameObject != gameObject) (Source, other) = (other, Source);
            Source.Stop();
            other.Stop();
            other.clip = null;
            otherLevel = 0f;
            target = AtHero();
            Source.clip = target;
            SetDoorGain(doorGain);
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
            otherLevel = Mathf.MoveTowards(otherLevel, goal, seconds * OutputVolume / 1.2f);
            SetDoorGain(doorGain);
            if (otherLevel != goal) return;
            if (otherLevel > 0f) (Source, other) = (other, Source);
            otherLevel = 0f;
            other.Stop();
            other.clip = null;
        }
    }
}
