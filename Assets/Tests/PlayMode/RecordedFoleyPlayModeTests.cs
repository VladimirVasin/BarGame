using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace BarPromenade.Tests.PlayMode
{
    public sealed class RecordedFoleyPlayModeTests
    {
        [Category("RecordedAmbience")]
        [UnityTest]
        public IEnumerator SharedCues_UseTheCorrectTakeWithoutAddingVoices()
        {
            RetroAudioService service;
            string warning = null;
            void CheckPlayback(string message, string trace, LogType type)
            {
                if (message.Contains("Only custom filters can be played") && message.Contains("World Voice"))
                    warning = message;
            }
            Application.logMessageReceived += CheckPlayback;
            try
            {
                service = RetroAudioService.EnsureInstalled();
                yield return null;
            }
            finally { Application.logMessageReceived -= CheckPlayback; }
            Assert.That(warning, Is.Null);

            var checkedCues = new HashSet<RetroSfxId>();
            foreach (AudioClip master in Resources.LoadAll<AudioClip>(RecordedFoley.Folder.TrimEnd('/')))
            {
                Assert.That(master.channels, Is.EqualTo(1), master.name);
                Assert.That(master.loadState, Is.EqualTo(AudioDataLoadState.Loaded), master.name);
                if (master.loadType == AudioClipLoadType.CompressedInMemory)
                {
                    Assert.That(RecordedFoley.Bed(master.name), Is.SameAs(master), master.name);
                    Assert.That(RecordedFoley.Read(master.name), Is.Null, master.name);
                    continue;
                }
                Assert.That(master.loadType, Is.EqualTo(AudioClipLoadType.DecompressOnLoad), master.name);
                if (!System.Enum.TryParse(master.name, out RetroSfxId id)) continue;
                Assert.That(checkedCues.Add(id), Is.True, master.name);
                var cue = RetroSfxLibrary.GetDefinition(id);
                int length = Mathf.CeilToInt(cue.Duration * RetroSfxLibrary.SampleRate);
                Assert.That(master.samples, Is.EqualTo(length * cue.VariantCount), master.name);
                for (int variant = 0; variant < cue.VariantCount; variant++)
                {
                    AudioClip owned = service.GetClip(id, variant);
                    Assert.That(owned, Is.SameAs(service.GetClip(id, variant)), master.name);
                    AssertTake(owned, master, variant, cue.VariantCount);
                }
            }

            for (int i = 1; i < (int)RetroSfxId.Count; i++)
            {
                var id = (RetroSfxId)i;
                Assert.That(RetroSfxLibrary.GetDefinition(id).Id, Is.EqualTo(id));
                if (RetroSfxLibrary.RecordingOnly(id) || RetroSfxLibrary.IsGroundStep(id) || id is >= RetroSfxId.JacketStep and <= RetroSfxId.FurBrush)
                    Assert.That(checkedCues, Does.Contain(id));
            }
            Assert.That(Player3DCharacterPresentation.ClothingStep(false, false, "hero_briefs", true, true),
                Is.EqualTo(RetroSfxId.None));
            Assert.That(Player3DCharacterPresentation.ClothingStep(false, false, "hero_trousers", false, false),
                Is.EqualTo(RetroSfxId.DenimMove));
            Assert.That(Player3DCharacterPresentation.ClothingStep(true, true, "hero_trousers", true, true),
                Is.EqualTo(RetroSfxId.RainSleeve));
            Assert.That(HeroFootstepGround.BareStep(FootstepGroundKind.Wood), Is.EqualTo(RetroSfxId.BareWood));
            Assert.That(HeroFootstepGround.BareStep(FootstepGroundKind.Tile), Is.EqualTo(RetroSfxId.BareHard));
            Assert.That(HeroFootstepGround.BareStep(FootstepGroundKind.Carpet), Is.EqualTo(RetroSfxId.BareSoft));
            Assert.That(HeroFootstepGround.BareStep(FootstepGroundKind.Puddle), Is.EqualTo(RetroSfxId.FootstepPuddle));
            Assert.That(checkedCues, Does.Contain(RetroSfxId.UiConfirm));
            Assert.That(checkedCues, Does.Contain(RetroSfxId.ColdExhale));
            Assert.That(checkedCues, Does.Contain(RetroSfxId.RunBreath));
            Assert.That(checkedCues, Does.Contain(RetroSfxId.ToiletFlush));
            Assert.That(checkedCues, Does.Contain(RetroSfxId.RainOnSheet));
            var pane = CityWeatherSoundscape.Contact(CityRainSurfaceKind.Glass);
            var metal = CityWeatherSoundscape.Contact(CityRainSurfaceKind.Metal);
            Assert.That(pane, Is.EqualTo(RetroSfxId.RainOnGlass));
            Assert.That(checkedCues, Does.Contain(pane));
            Assert.That(metal, Is.EqualTo(RetroSfxId.RainOnSheet));
            for (int take = 0; take < 3; take++)
            {
                var drop = service.GetClip(pane, take);
                Assert.That(drop, Is.Not.Null);
                Assert.That(drop, Is.Not.SameAs(service.GetClip(metal, take)));
                var samples = new float[drop.samples];
                Assert.That(drop.GetData(samples, 0), Is.True);
                Assert.That(System.Array.Exists(samples, x => Mathf.Abs(x) > .01f), Is.True);
            }
            Assert.That(checkedCues, Does.Contain(RetroSfxId.Pour));
            Assert.That(checkedCues, Does.Contain(RetroSfxId.DrinkGulp));
            Assert.That(checkedCues, Does.Contain(RetroSfxId.Door));
            Assert.That(service.SourceCount, Is.EqualTo(RetroAudioService.TotalPoolSize));
            Assert.That(RecordedFoley.Read("DrinkGulp", variant: 4, count: 4), Is.Null);
            Assert.That(RecordedFoley.Read("Door", frames: 1), Is.Null);
            Assert.That(RecordedFoley.Read("Door", rate: 8000), Is.Null);
            Assert.That(service.GetClip(RetroSfxId.UiMove), Is.Not.Null);
        }

        [Category("RecordedAmbience")]
        [UnityTest]
        public IEnumerator WorldClips_RetainSpatialVariantsAndSceneOwnership()
        {
            var owned = new List<AudioClip>();
            void Check(AudioClip clip, string key, int variant = 0, int count = 1)
            {
                owned.Add(clip);
                AssertTake(clip, Resources.Load<AudioClip>(RecordedFoley.Folder + key), variant, count);
            }

            try
            {
                Check(CityRainAmbienceSynthesis.CreateRuntimeClip(), "Rain");
                Check(CitySurfAmbienceSynthesis.CreateRuntimeClip(), "Surf");
                Check(MountainRoadWindAmbienceSynthesis.CreateRuntimeClip(), "Wind");
                Check(LastRouteCarSoundSynthesis.CreateCueClip(LastRouteCarCueKind.DoorLatch), "CarLatch");
                Check(CitySourceSoundSynthesis.CreateRuntimeClip(CitySourceSoundId.WindowTelevision, 2), "WindowTV", 2, 3);
                Check(CitySourceSoundSynthesis.CreateRuntimeClip(CitySourceSoundId.ParkFountainLoop, 2), "Fountain", 2, 3);
                Check(CitySourceSoundSynthesis.CreateRuntimeClip(CitySourceSoundId.WaterworksDrip, 3), "Drip", 3, 4);
                Check(AlpineVillageSoundSynthesis.CreateRuntimeClip(AlpineVillageSoundKind.CascadeFall, 1), "Cascade", 1, 2);
                Check(AlpineVillageSoundSynthesis.CreateRuntimeClip(AlpineVillageSoundKind.DogBehindFence, 2), "Dog", 2, 3);

                Check(CitySourceSoundSynthesis.CreateRuntimeClip(CitySourceSoundId.WaterworksPipeLoop, 2), "Waterworks", 2, 3);
                Check(CitySourceSoundSynthesis.CreateRuntimeClip(CitySourceSoundId.DryingYardRopeCreak, 3), "YardRope", 3, 4);
                Check(CitySourceSoundSynthesis.CreateRuntimeClip(CitySourceSoundId.IndustrialWeighbridgeMechanismLoop, 2), "Weighbridge", 2, 3);
                Check(CitySourceSoundSynthesis.CreateRuntimeClip(CitySourceSoundId.LastRouteRelayLoop, 1), "Relay", 1, 3);
                Check(CitySourceSoundSynthesis.CreateRuntimeClip(CitySourceSoundId.ParkSwingCreak, 3), "Swing", 3, 4);
                Check(AlpineVillageSoundSynthesis.CreateRuntimeClip(AlpineVillageSoundKind.StationCableMetal, 2), "CableMetal", 2, 3);
                Check(AlpineVillageSoundSynthesis.CreateRuntimeClip(AlpineVillageSoundKind.SpringCatchWater, 1), "SpringCatch", 1, 3);
                Check(AlpineVillageSoundSynthesis.CreateRuntimeClip(AlpineVillageSoundKind.SourceWater, 1), "SourceWater", 1, 3);
                Check(AlpineVillageSoundSynthesis.CreateRuntimeClip(AlpineVillageSoundKind.GarlandWire, 1), "Wire", 1, 3);
                for (int variant = 0; variant < CemeteryRavenCallSynthesis.VariantCount; variant++)
                    Check(CemeteryRavenCallSynthesis.CreateRuntimeClip(variant), "RavenCall", variant, 3);

                Assert.That(RecordedFoley.Master("LoftCoo"), Is.Not.Null);
                Assert.That(RecordedFoley.Master("LoftWings"), Is.Not.Null);
                foreach (var (key, length) in new[] { ("Paws", 1837), ("DogPant", 26460),
                    ("VillageSnow", 14332), ("FanCoast", 110250), ("FrostWood", 15876), ("CableDrive", 44100) })
                    Assert.That(RecordedFoley.Master(key, length), Is.Not.Null, key);
                var motor = MountainCablewaySoundSynthesis.CreateMotorRuntimeClip();
                owned.Add(motor);
                var drive = new float[motor.samples];
                Assert.That(motor.GetData(drive, 0), Is.True);
                Assert.That(MaxDifference(drive, MountainCablewaySoundSynthesis.GenerateMotorSamples()),
                    Is.GreaterThan(.01f));
                Assert.That(drive[0], Is.EqualTo(drive[^1]).Within(.005f));
                Check(MountainRoadCafeSoundSynthesis.CreateRuntimeClip(MountainRoadCafeSoundKind.CoffeeBoiler, 1), "Boiler");
                Check(MountainRoadCafeSoundSynthesis.CreateRuntimeClip(MountainRoadCafeSoundKind.FluorescentFixture, 1), "CafeTube");
                Check(MothersHouseInteriorSoundSynthesis.CreateHearthRuntimeClip(7), "Hearth");
                Check(MothersHouseInteriorSoundSynthesis.CreateHearthRuntimeClip(7, true), "Stove");
                Check(MothersHouseInteriorSoundSynthesis.CreateMuffledWindRuntimeClip(7), "WindowWind");
                Check(MothersHouseInteriorSoundSynthesis.CreateClockRuntimeClip(), "WallClock");
                Check(CityTunnelLampSoundSynthesis.CreateBallastRuntimeClip(), "Ballast");
                var thunder = CityThunderSynthesis.CreateRuntimeClip();
                owned.Add(thunder);
                var storm = new float[thunder.samples];
                Assert.That(thunder.GetData(storm, 0), Is.True);
                Assert.That(MaxDifference(storm, CityThunderSynthesis.GenerateSamples()), Is.GreaterThan(.01f));

                var engine = LastRouteCarSoundSynthesis.CreateLoopClip(LastRouteCarLoopKind.Engine);
                owned.Add(engine);
                var data = new float[engine.samples];
                Assert.That(engine.GetData(data, 0), Is.True);
                float[] dry = LastRouteCarSoundSynthesis.GenerateLoop(LastRouteCarLoopKind.Engine);
                Assert.That(data.Length, Is.EqualTo(dry.Length));
                Assert.That(MaxDifference(data, dry), Is.GreaterThan(.01f));
            }
            finally
            {
                foreach (AudioClip clip in owned) Object.Destroy(clip);
            }

            yield return null;
            foreach (AudioClip clip in owned) Assert.That(clip == null, Is.True);
            Assert.That(RecordedFoley.Read("Rain"), Is.Not.Null);
        }

        [Category("RecordedAmbience")]
        [UnityTest]
        public IEnumerator DistrictAir_FollowsTheHeroAndReversesWithoutRestarting()
        {
            CityLayout layout = CityLayoutGenerator.Generate(CityBlueprintCatalog.Default,
                CityGenerationSettings.Default, GameSessionState.DefaultCitySeed);
            var host = new GameObject("City Ambience");
            var hero = new GameObject("Listener");
            var air = host.AddComponent<CityAmbiencePlayer>();
            Vector3 Centre(CityDistrictKind kind)
            {
                // Open land and shore cells need not have a building lot.
                var area = layout.Blueprint.Areas.First(a => a.Definition.Archetype == kind);
                Vector2 centre = layout.GetCellWorldBounds(area.Cells[0]).center;
                return new Vector3(centre.x, 1.5f, centre.y);
            }
            try
            {
                hero.transform.position = Centre(CityDistrictKind.Residential);
                string playbackWarning = null;
                void CheckPlayback(string message, string trace, LogType type)
                {
                    if (message.Contains("Only custom filters can be played"))
                        playbackWarning = message;
                }
                Application.logMessageReceived += CheckPlayback;
                try
                {
                    air.Bind(layout, hero.transform);
                    yield return null;
                }
                finally { Application.logMessageReceived -= CheckPlayback; }
                Assert.That(playbackWarning, Is.Null);
                var home = air.Source;
                Assert.That(home.clip.name, Is.EqualTo("AirHomes"));
                var voices = host.GetComponentsInChildren<AudioSource>();
                Assert.That(voices, Has.Length.EqualTo(2));
                var standby = voices.Single(voice => voice != home);
                Assert.That(standby.playOnAwake, Is.False);
                Assert.That(standby.isPlaying, Is.False);
                Assert.That(standby.clip, Is.Null);
                Assert.That(standby.outputAudioMixerGroup, Is.SameAs(home.outputAudioMixerGroup));
                var tone = standby.GetComponent<AudioLowPassFilter>();
                Assert.That(tone, Is.Not.Null);
                Assert.That(tone.cutoffFrequency, Is.EqualTo(air.ToneFilter.cutoffFrequency).Within(.01f));
                Assert.That(tone.lowpassResonanceQ, Is.EqualTo(air.ToneFilter.lowpassResonanceQ).Within(.01f));
                hero.transform.position = Centre(CityDistrictKind.Industrial);
                air.AdvanceMix(.6f);
                Assert.That(voices[0].volume + voices[1].volume, Is.EqualTo(.025f).Within(.00001f));
                Assert.That(home.volume, Is.EqualTo(.0125f).Within(.00001f));
                hero.transform.position = Centre(CityDistrictKind.Residential);
                air.AdvanceMix(.7f);
                Assert.That(air.Source, Is.SameAs(home));
                Assert.That(home.volume, Is.EqualTo(.025f).Within(.00001f));
                hero.transform.position = Centre(CityDistrictKind.Industrial);
                air.AdvanceMix(1.3f);
                Assert.That(air.ActiveClip.name, Is.EqualTo("AirWorks"));
                Assert.That(home.clip, Is.Null);
                hero.transform.position = Centre(CityDistrictKind.CentralPark);
                air.AdvanceMix(.4f);
                host.SetActive(false);
                host.SetActive(true);
                Assert.That(air.ActiveClip.name, Is.EqualTo("AirPark"));
                Assert.That(air.Source, Is.SameAs(home));
                Assert.That(standby.clip, Is.Null);
                Assert.That(standby.isPlaying, Is.False);
                Assert.That(host.GetComponentsInChildren<AudioSource>(), Has.Length.EqualTo(2));
                Assert.That(air.DistrictAir(CityDistrictKind.OldTown, 12, 1f).name, Is.EqualTo("AirOld"));
                Assert.That(air.DistrictAir(CityDistrictKind.Nightlife, 23, 1f).name, Is.EqualTo("AirNightlife"));
                Assert.That(air.DistrictAir(CityDistrictKind.Residential, 23, 1f).name, Is.EqualTo("AirLate"));
                Assert.That(air.DistrictAir(CityDistrictKind.Industrial, 2, 0f).name, Is.EqualTo("AirLateWorks"));
                Assert.That(air.DistrictAir(CityDistrictKind.Yard, 2, 0f).name, Is.EqualTo("AirLateCourt"));
                foreach (string key in new[] { "AirPark", "AirWorks", "AirHomes", "AirCoast", "AirStill", "AirCourt",
                    "AirRidge", "AirPort", "AirRoad", "AirAlpine", "AirRain", "AirRainLight", "AirShore",
                    "RoomPawnshop", "RoomTheater", "RoomCityHall", "RoomMarket", "RoomChurch" })
                {
                    var clip = RecordedFoley.Bed(key);
                    Assert.That(clip, Is.Not.Null, key);
                    Assert.That(clip.loadType, Is.EqualTo(AudioClipLoadType.CompressedInMemory), key);
                }
                yield return AreaCaptureFixture.CaptureDistrictAudio(layout, air, hero, Centre);
            }
            finally
            {
                Object.Destroy(host);
                Object.Destroy(hero);
            }
            yield return null;
            Assert.That(RecordedFoley.Master("AirPark"), Is.Not.Null);
        }

        [Category("RecordedAmbience")]
        [UnityTest]
        public IEnumerator RecordedRoomsAndWeather_ReactivateWithoutDestroyingMasters()
        {
            var host = new GameObject("Recorded rooms");
            AudioClip roomClip = RecordedFoley.Bed("RoomMarket");
            try
            {
                var room = RecordedFoley.Room(host.transform, "RoomMarket");
                var cabinet = RecordedFoley.Room(host.transform, "MarketCooler", Vector3.right);
                Assert.That(room.clip, Is.SameAs(roomClip));
                Assert.That(room.spatialBlend, Is.Zero);
                Assert.That(cabinet.spatialBlend, Is.EqualTo(1f));
                Assert.That(cabinet.transform.localPosition, Is.EqualTo(Vector3.right));
                Assert.That(cabinet.outputAudioMixerGroup, Is.SameAs(GameAudioMixer.AmbienceDetailsGroup));
                var storm = new GameObject("Weather");
                storm.transform.SetParent(host.transform, false);
                var rain = storm.AddComponent<CityRainSoundPlayer>();
                rain.SetIntensity(1f);
                Assert.That(rain.ActiveClip, Is.SameAs(RecordedFoley.Bed("AirRain")));
                rain.SetIntensity(.3f);
                Assert.That(rain.ActiveClip, Is.SameAs(RecordedFoley.Bed("AirRain")));
                var thunder = storm.AddComponent<CityThunderSoundPlayer>();
                thunder.PlayStrike(1f, 0f, Vector3.zero);
                Assert.That(thunder.ActiveClip, Is.SameAs(RecordedFoley.Master("ThunderFar")));
                thunder.PlayStrike(0f, 30f, Vector3.zero);
                Assert.That(thunder.ActiveClip, Is.SameAs(RecordedFoley.Master("ThunderRoll")));
                thunder.StopAll();
                host.SetActive(false);
                host.SetActive(true);
                yield return null;
                Assert.That(room.isPlaying && cabinet.isPlaying && rain.Source.isPlaying, Is.True);
                Assert.That(host.GetComponentsInChildren<AudioSource>(), Has.Length.EqualTo(5));
            }
            finally { Object.Destroy(host); }
            yield return null;
            Assert.That(roomClip != null, Is.True);
        }

        [UnityTest]
        public IEnumerator PerchedRavens_SecondCawIsSofterAndCancelledByWorkOrFlight()
        {
            var host = new GameObject("Perch");
            foreach (var mode in new[] { "perched", "work", "flight" })
            {
                var bird = CemeteryRavenVoice.Create(host.transform, 7);
                try
                {
                    // The first phrase of seed 7 is a double call just after twelve seconds.
                    for (int i = 0; i < 121; i++) bird.Advance(.1f, true);
                    var first = bird.Source.clip;
                    if (mode == "flight") bird.PlayTakeoffCaw();
                    for (int i = 0; i < 9; i++) bird.Advance(.1f, mode != "work" || i > 0);
                    float expected = mode == "perched" ? .66f : 1f;
                    Assert.That(bird.Source.volume, Is.EqualTo(CemeteryRavenVoice.Volume * expected).Within(.001f), mode);
                    if (mode == "perched") Assert.That(bird.Source.clip, Is.Not.SameAs(first));
                }
                finally { bird.Dispose(); }
            }
            Object.Destroy(host);
            yield return null;
        }

        private static void AssertTake(AudioClip clip, AudioClip master, int variant, int count)
        {
            Assert.That(master, Is.Not.Null);
            Assert.That(clip, Is.Not.Null, master.name);
            Assert.That(clip, Is.Not.SameAs(master));
            Assert.That(clip.frequency, Is.EqualTo(master.frequency), master.name);
            Assert.That(clip.samples * count, Is.EqualTo(master.samples), master.name);
            var expected = new float[clip.samples];
            var actual = new float[clip.samples];
            Assert.That(master.GetData(expected, clip.samples * variant), Is.True);
            Assert.That(clip.GetData(actual, 0), Is.True);
            Assert.That(MaxDifference(expected, actual), Is.LessThan(.0001f), master.name);
            float peak = 0f;
            foreach (float value in actual) peak = Mathf.Max(peak, Mathf.Abs(value));
            Assert.That(peak, Is.InRange(.01f, .98f), master.name);
        }

        private static float MaxDifference(float[] first, float[] second)
        {
            float peak = 0f;
            for (int i = 0; i < first.Length; i++)
                peak = Mathf.Max(peak, Mathf.Abs(first[i] - second[i]));
            return peak;
        }
    }
}
