using UnityEngine;

namespace BarPromenade
{
    /// <summary>Two moving water contacts and one bridge response travel with the lower City.</summary>
    internal sealed class CityRiverSound : MonoBehaviour
    {
        private CityGameRoot city;
        private CityRiverPlan river;
        private Player3DCharacterPresentation hero;
        private CityRiverBridgeDescriptor works, park, mouth;
        private AudioSource flow, wash, impact;
        private AudioLowPassFilter distant, close;
        private AudioClip water, stones, metal, creak;
        private Rect pier;
        private float pierTop;
        private Vector3 barge;
        private float nextHullGroan;
        private float south, north, width, centre, nextSample, nextStrike, nextGust;
        private bool inCave, suspended, subscribed, loaded;
        internal float LandingGain { get; private set; }
        internal bool Audible => flow && flow.volume > 0f && !suspended;

        internal void Initialize(CityGameRoot owner, CityMountainBoundaryPlan mountains, CitySeacoastPlan coast)
        {
            city = owner;
            river = city.Layout.River;
            Rect first = river.Segments[0].WaterBounds;
            centre = first.center.x;
            width = first.width*.5f;
            inCave = mountains.HasRiverCave;
            south = inCave ? mountains.RiverCave.WaterApproachBounds.yMin : first.yMin;
            north = river.Segments[river.Segments.Count-1].WaterBounds.yMax;
            foreach (var bridge in river.Bridges)
                switch (bridge.Definition.Style)
                {
                    case CityBridgeStyle.Works: works = bridge; break;
                    case CityBridgeStyle.TimberPark: park = bridge; break;
                    case CityBridgeStyle.Mouth: mouth = bridge; break;
                }
            if (coast != null)
            {
                pier = CitySeacoastPlanner.PierFootprint(coast.Frame);
                pierTop = coast.Frame.SeaTopY + CitySeacoastPlanner.PierDeckTopAboveSea;
                if (coast.TryGetPart("seacoast-barge-deck", out var deck)) barge = deck.Center;
            }
            hero = city.Player.Visual as Player3DCharacterPresentation;
            water = AlpineVillageSoundSynthesis.CreateRuntimeClip(AlpineVillageSoundKind.BrookRiffle, 1);
            stones = AlpineVillageSoundSynthesis.CreateRuntimeClip(AlpineVillageSoundKind.SourceWater, 0);
            metal = CitySourceSoundSynthesis.CreateRuntimeClip(CitySourceSoundId.IndustrialMetalStress);
            creak = RetroAudioService.EnsureInstalled().GetClip(RetroSfxId.HomeBedCreak, 0);
            flow = Voice("River current",water,22f,.71f);
            wash = Voice("Water on masonry",stones,13f,.86f);
            impact = Voice("Bridge response",null,17f,1f);
            distant = flow.gameObject.AddComponent<AudioLowPassFilter>();
            close = wash.gameObject.AddComponent<AudioLowPassFilter>();
            Subscribe();
        }

        private AudioSource Voice(string label, AudioClip clip, float range, float pitch)
        {
            var source = new GameObject(label).AddComponent<AudioSource>();
            source.transform.SetParent(transform,false);
            source.playOnAwake = false;
            source.loop = clip != null;
            source.clip = clip;
            source.pitch = pitch;
            source.spatialBlend = 1f;
            source.dopplerLevel = 0f;
            source.minDistance = 2f;
            source.maxDistance = range;
            source.spread = clip ? 68f : 18f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.priority = 177;
            source.volume = 0f;
            GameAudioMixer.Route(source,GameAudioGroup.AmbienceDetails);
            return source;
        }

        private void Subscribe()
        {
            if (!hero || subscribed || !isActiveAndEnabled) return;
            hero.OrdinaryFootContact += OnStep;
            subscribed = true;
        }

        private void OnEnable() => Subscribe();

        private void OnDisable()
        {
            if (subscribed && hero) hero.OrdinaryFootContact -= OnStep;
            subscribed = suspended = loaded = false;
            if (!flow) return;
            StopWater();
            impact.Stop();
        }

        private void OnDestroy()
        {
            if (water) Destroy(water);
            if (stones) Destroy(stones);
            if (metal) Destroy(metal);
        }

        private void StopWater()
        {
            if (flow.volume > 0f || flow.isPlaying || wash.isPlaying) { flow.Stop(); wash.Stop(); }
            flow.volume = wash.volume = LandingGain = 0f;
        }

        private void OnStep(bool left)
        {
            if (suspended || Time.time < nextStrike || GameTimeScaleRuntime.IsPaused || CompositionDriver.IsComposing) return;
            var anchors = hero.Registry.Anchors;
            Vector3 foot = (left ? anchors.LeftFoot : anchors.RightFoot).position;
            if (pier.Contains(new Vector2(foot.x,foot.z)) &&
                Mathf.Abs(foot.y - pierTop) < .28f)
                Strike(foot,creak,.074f,left ? .66f : .77f,1.8f);
            else if (park.SpanBounds.Contains(new Vector2(foot.x,foot.z)) && Mathf.Abs(foot.y-park.AverageY)<.55f)
                Strike(foot,creak,.105f,left ? .73f : .83f,1.35f);
        }

        private void Strike(Vector3 point, AudioClip clip, float volume, float pitch, float delay)
        {
            if (!clip || Time.time < nextStrike) return;
            nextStrike = Time.time + delay;
            impact.transform.position = point;
            impact.clip = clip;
            impact.volume = volume * WorldSoundListener.Sample(point,17f).VolumeMultiplier;
            impact.pitch = pitch;
            impact.Play();
        }

        private void Update()
        {
            if (!city || !flow) return;
            bool hold = GameTimeScaleRuntime.IsPaused || AudioListener.pause || CompositionDriver.IsComposing;
            if (hold != suspended)
            {
                suspended = hold;
                if (hold) { flow.Pause(); wash.Pause(); impact.Pause(); }
                else { flow.UnPause(); wash.UnPause(); impact.UnPause(); nextSample = 0f; }
            }
            if (hold || Time.time < nextSample) return;
            nextSample = Time.time + .10f;
            var listener = WorldSoundListener.Active;
            Vector3 ear = listener ? listener.Ear : city.Camera.transform.position;
            if (barge != Vector3.zero && Time.time >= nextHullGroan &&
                (ear-barge).sqrMagnitude < 17f*17f && Time.time >= nextStrike)
            {
                float gust = CityWindField.Gust(GameWeatherRules.EvaluateCurrentWind(),Time.time).Strength01;
                if (gust > .34f)
                {
                    Strike(barge,metal,.066f,.58f + .11f*gust,2f);
                    nextHullGroan = Time.time + 21f + 14f*gust;
                }
            }
            float z = Mathf.Clamp(ear.z,south,north);
            if (Mathf.Abs(ear.x-centre) > width+22f || Mathf.Abs(z-ear.z)>22f)
            {
                StopWater();
                loaded = false;
                nextSample += .18f;
                return;
            }
            float level = river.Segments[0].SouthWaterY;
            for (int i = 0; i < river.Segments.Count; ++i)
            {
                var cell = river.Segments[i];
                if (z > cell.WaterBounds.yMax) continue;
                level = Mathf.Lerp(cell.SouthWaterY,cell.NorthWaterY,Mathf.InverseLerp(cell.WaterBounds.yMin,cell.WaterBounds.yMax,z));
                break;
            }
            level += CitySurfaceDescriptor.WaterTopOffset;
            float near = Mathf.InverseLerp(3.45f,1.9f,ear.y-level);
            float cave = inCave ? Mathf.InverseLerp(16f,0f,z-south) : 0f;
            float sea = Mathf.InverseLerp(north-23f,north,z);
            float shore = Mathf.Clamp(ear.x-centre,-width+.37f,width-.37f);
            float bridge = Mathf.Clamp01(1f-Mathf.Min(Mathf.Abs(z-works.SpanBounds.center.y),
                Mathf.Abs(z-mouth.SpanBounds.center.y))/12f);
            float pierX = Mathf.Clamp(shore,-works.SpanBounds.width*.30f,works.SpanBounds.width*.30f);
            shore = Mathf.Lerp(shore,pierX,bridge);
            LandingGain = near;
            Mix(flow,distant,new Vector3(centre+shore*.43f,level+.19f,z),
                (.112f+.061f*near+.048f*cave)*(1f-.78f*sea), 2700f-1590f*cave-750f*bridge);
            Mix(wash,close,new Vector3(centre+shore,level+.27f,z),
                (.046f+.139f*near+.061f*bridge)*(1f-.60f*sea), 2200f+2700f*near-980f*cave);
            wash.pitch = .86f - .19f*bridge - .22f*cave;
            bool bearing = (ear-At(works)).sqrMagnitude < 23f*23f && OnSteel();
            if (bearing && !loaded) Strike(At(works)-Vector3.up*.65f,metal,.125f,.81f,3.4f);
            loaded = bearing;
            if (Time.time >= nextGust && (ear-At(park)).sqrMagnitude < 15f*15f &&
                CityWindField.Gust(GameWeatherRules.EvaluateCurrentWind(),Time.time).Strength01 > .74f)
            {
                nextGust = Time.time+19f;
                Strike(At(park),creak,.047f,.63f,1.6f);
            }
        }

        private static Vector3 At(CityRiverBridgeDescriptor b) =>
            new(b.SpanBounds.center.x,b.AverageY,b.SpanBounds.center.y);

        private static void Mix(AudioSource source, AudioLowPassFilter tone, Vector3 point, float gain, float cutoff)
        {
            source.transform.position = point;
            var path = WorldSoundListener.Sample(point,source.maxDistance);
            tone.cutoffFrequency = Mathf.Min(cutoff,path.MaximumCutoffFrequency);
            source.volume = Mathf.Lerp(source.volume,gain*path.VolumeMultiplier,.47f);
            if (!source.isPlaying) source.Play();
        }

        private bool OnSteel()
        {
            bool Crosses(Vector3 point) => Mathf.Abs(point.y-works.AverageY)<2f &&
                works.SpanBounds.Contains(new Vector2(point.x,point.z));
            if (city.BusVehicles != null)
                for (int i=0;i<city.BusVehicles.Count;i++)
                {
                    var bus = city.BusVehicles[i]?.Actor;
                    if (bus && bus.isActiveAndEnabled && bus.Speed>1f && Crosses(bus.transform.position)) return true;
                }
            var traffic = city.AmbientTraffic;
            if (traffic && traffic.isActiveAndEnabled)
                for (int i=0;i<traffic.Count;i++)
                {
                    var driver = traffic.GetCar(i).Driver;
                    if (driver && driver.gameObject.activeInHierarchy && driver.Speed>1f && Crosses(driver.transform.position))
                        return true;
                }
            return false;
        }
    }
}
