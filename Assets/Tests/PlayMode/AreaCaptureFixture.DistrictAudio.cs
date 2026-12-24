using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace BarPromenade.Tests.PlayMode
{
    public sealed partial class AreaCaptureFixture
    {
        [UnityTest, Explicit("Review the mixer at the entry to each gameplay scene, with a pair of floor probes.")]
        public IEnumerator LocationListeningSamples()
        {
            string folder = Environment.GetEnvironmentVariable("BAR_PROMENADE_DISTRICT_AUDIO");
            if (string.IsNullOrEmpty(folder)) Assert.Ignore("Set BAR_PROMENADE_DISTRICT_AUDIO to an output folder.");
            Directory.CreateDirectory(folder);
            var scenes = new[] { SceneIds.HomeInterior, SceneIds.StairwellInterior, SceneIds.BarInterior,
                SceneIds.SupermarketInterior, SceneIds.ChurchInterior, SceneIds.PawnshopInterior, SceneIds.CityHallInterior,
                SceneIds.MothersHouseInterior, SceneIds.MountainRoad, SceneIds.AlpineVillage, SceneIds.CombatTest, SceneIds.City };
            string only = Environment.GetEnvironmentVariable("BAR_PROMENADE_AUDIO_SCENE");
            if (!string.IsNullOrEmpty(only))
            {
                Assert.That(scenes, Does.Contain(only));
                scenes = new[] { only };
            }
            float step = Time.captureDeltaTime, volume = AudioListener.volume;
            bool paused = AudioListener.pause, started = false;
            try
            {
                foreach (string scene in scenes)
                {
                    Debug.Log("Listening at " + scene);
                    GameSessionState.BeginNewGame();
                    GameSessionState.TryStartGameTimeAt(13 * 60);
                    switch (scene)
                    {
                        case SceneIds.HomeInterior:
                            GameSessionState.EnterHome();
                            GameSessionState.PrepareHomeArrival(HomeArrivalKind.Normal);
                            break;
                        case SceneIds.StairwellInterior:
                            GameSessionState.EnterHome();
                            GameSessionState.PrepareStairwellArrival(StairwellArrivalKind.StreetDoor);
                            break;
                        case SceneIds.BarInterior: GameSessionState.EnterBar(CityBar.DefaultHomeBarId); break;
                        case SceneIds.SupermarketInterior: GameSessionState.EnterSupermarket(); break;
                        case SceneIds.ChurchInterior: GameSessionState.EnterChurch(); break;
                        case SceneIds.PawnshopInterior: GameSessionState.EnterPawnshop(); break;
                        case SceneIds.CityHallInterior: GameSessionState.EnterCityHall(); break;
                        case SceneIds.CombatTest:
                            // The fixture defaults to a silent practice arena. Listen
                            // to the production room, with its actual fan and tape.
                            CombatTestRoot.UseLegacyArenaForTests = false;
                            CombatTestRoot.WarehouseSeedForTests = 0;
                            break;
                        case SceneIds.MothersHouseInterior: GameSessionState.EnterMothersHouse(); break;
                    }
                    yield return SceneManager.LoadSceneAsync(scene, LoadSceneMode.Single);
                    float deadline = Time.realtimeSinceStartup + TimeoutSeconds;
                    do
                    {
                        yield return null;
                        Assert.That(Time.realtimeSinceStartup, Is.LessThan(deadline), scene);
                    } while (CompositionDriver.IsComposing || Camera.main == null ||
                        (scene == SceneIds.City && Object.FindAnyObjectByType<CityGameRoot>() is not { IsInitialized: true }) ||
                        (scene == SceneIds.MountainRoad && Object.FindAnyObjectByType<MountainRoadRoot>() is not { IsInitialized: true }) ||
                        (scene == SceneIds.AlpineVillage && Object.FindAnyObjectByType<AlpineVillageRoot>() is not { IsInitialized: true }));
                    var bar = Object.FindAnyObjectByType<BarInteriorRoot>();
                    if (bar != null) bar.ArrivalPresentation?.Skip();
                    if (scene == SceneIds.CombatTest)
                    {
                        var warehouse = Object.FindAnyObjectByType<CombatTestRoot>();
                        Assert.That(warehouse, Is.Not.Null);
                        Assert.That(warehouse.WarehousePlan, Is.Not.Null);
                        Assert.That(warehouse.GetComponentInChildren<WarehouseArenaAmbience>(), Is.Not.Null);
                        warehouse.AutomaticSimulation = false;
                    }
                    var hero = Object.FindAnyObjectByType<PlayerMotor>();
                    Assert.That(Object.FindAnyObjectByType<AudioListener>(), Is.Not.Null, scene);
                    int rate = AudioSettings.outputSampleRate;
                    Time.captureDeltaTime = .1f;
                    started = AudioRenderer.Start();
                    Assert.That(started, Is.True, scene);
                    AudioListener.pause = false;
                    AudioListener.volume = 1f;
                    var pcm = new float[rate * 10];
                    int at = 0;
                    for (int frame = -25; frame < 85 && at < pcm.Length; frame++)
                    {
                        yield return null;
                        if ((frame == 27 || frame == 34) && hero != null)
                        {
                            var feet = hero.transform.position;
                            if (!HeroFootstepGround.TryPlay(feet, hero.transform))
                                RetroAudio.PlayAt(RetroSfxId.Footstep, feet);
                        }
                        int count = AudioRenderer.GetSampleCountForCaptureFrame();
                        using var buffer = new Unity.Collections.NativeArray<float>(count * 2, Unity.Collections.Allocator.Temp);
                        if (!AudioRenderer.Render(buffer) || frame < 0) continue;
                        int size = Math.Min(pcm.Length - at, buffer.Length);
                        for (int i = 0; i < size; i++) pcm[at++] = buffer[i];
                    }
                    AudioListener.volume = 0f;
                    AudioRenderer.Stop();
                    started = false;
                    Time.captureDeltaTime = step;
                    Assert.That(at, Is.EqualTo(pcm.Length), scene);
                    double rms = ProductionAudioRms(pcm);
                    double room = ProductionAudioRms(pcm, end: 4 * rate); // Stereo, before the steps.
                    Debug.Log($"Location mix {scene}, RMS {rms:F7}, first two seconds {room:F7}");
                    Assert.That(rms, Is.GreaterThan(.00005), scene);
                    WritePcmWave(Path.Combine(folder, scene + ".wav"), pcm, rate, 2, 1f);
                    if (scene == SceneIds.CityHallInterior)
                        Assert.That(room, Is.InRange(.00005, .003), "The entrance strip should be quiet but audible.");
                    if (scene == SceneIds.CombatTest)
                        Assert.That(room, Is.GreaterThan(.00005), "Check warehouse sound before the floor probes.");
                    if (bar != null) yield return ReleaseBarService();
                }
            }
            finally
            {
                AudioListener.volume = 0f;
                if (started) AudioRenderer.Stop();
                AudioListener.pause = paused;
                AudioListener.volume = volume;
                Time.captureDeltaTime = step;
                GameSessionState.BeginNewGame();
            }
            yield return SceneManager.LoadSceneAsync(SceneIds.MainMenu);
        }

        // Optional music-free listening strips. The ordinary regression stays muted.
        internal static IEnumerator CaptureDistrictAudio(CityLayout layout, CityAmbiencePlayer air,
            GameObject hero, Func<CityDistrictKind, Vector3> centre)
        {
            string folder = Environment.GetEnvironmentVariable("BAR_PROMENADE_DISTRICT_AUDIO");
            if (string.IsNullOrEmpty(folder)) yield break;
            Directory.CreateDirectory(folder);
            var plan = CitySoundscapeAnchorPlanner.Create(layout, CityDecorationPlanner.CreatePlan(layout,
                RoadFencePlanner.CreatePlan(layout), CityNightFixturePlanner.CreatePlan(layout)));
            var root = new GameObject("District audio review");
            var muted = new Dictionary<AudioSource, bool>();
            float step = Time.captureDeltaTime, volume = AudioListener.volume;
            bool paused = AudioListener.pause, started = false;
            var profile = GameAudioMixer.CurrentProfile;
            var previous = Object.FindAnyObjectByType<AudioListener>();
            try
            {
                Time.captureDeltaTime = .1f;
                if (previous != null) previous.enabled = false;
                hero.AddComponent<AudioListener>();
                var sound = CitySoundscapeDirector.Create(root.transform, plan, hero.transform, layout,
                    Array.Empty<DryingYardBabushkaPresentation>(), null, Array.Empty<CityPlaygroundSwing>(), () => 0f);
                sound.enabled = false;
                var sources = air.GetComponentsInChildren<AudioSource>().Concat(sound.GetLoopSources())
                    .Concat(sound.GetDetailSources()).ToArray();
                Assert.That(GameAudioMixer.ApplyProfile(GameAudioProfile.City), Is.True);
                started = AudioRenderer.Start();
                Assert.That(started, Is.True);
                AudioListener.pause = false;
                AudioListener.volume = 1f;
                int rate = AudioSettings.outputSampleRate;
                double clock = 0;
                void Tick() => sound.Advance(.1f, clock += .1, true, new WindSample(45f, .58f), 0f);
                Vector3 Beside(CitySoundPhysicalOwnerKind owner) =>
                    plan.LoopingSources.First(s => s.PhysicalOwner == owner).WorldPosition + new Vector3(1.3f, .5f, -3f);
                foreach (var (key, position, localLoop) in new[] {
                    ("AirPark", Beside(CitySoundPhysicalOwnerKind.ParkFountainAndStatue), true),
                    ("AirHomes", Beside(CitySoundPhysicalOwnerKind.ResidentialDryingYard), true),
                    ("AirOld", Beside(CitySoundPhysicalOwnerKind.OldTownWaterworksCourt), true),
                    ("AirWorks", centre(CityDistrictKind.Industrial), false),
                    ("AirNightlife", centre(CityDistrictKind.Nightlife), false),
                    ("AirCoast", centre(CityDistrictKind.NorthWaterfront), false),
                    ("AirCourt", centre(CityDistrictKind.Yard), false),
                    ("AirStill", centre(CityDistrictKind.Cemetery), false) })
                {
                    hero.transform.position = position;
                    air.AdvanceMix(1.4f);
                    yield return PumpProductionAudio(rate * 4, null, muted, sources, Tick);
                    Assert.That(air.ActiveClip.name, Is.EqualTo(key));
                    if (localLoop) Assert.That(sound.ActiveLoopCount, Is.GreaterThan(0), key);
                    var samples = new List<float>(rate * 32);
                    yield return PumpProductionAudio(rate * 30, samples, muted, sources, Tick);
                    float[] pcm = samples.GetRange(0, rate * 30).ToArray();
                    double rms = ProductionAudioRms(pcm);
                    Debug.Log($"District audio {key} at {position}, RMS {rms:F7}");
                    WritePcmWave(Path.Combine(folder, key + ".wav"), pcm, rate, 2, 1);
                    Assert.That(rms, Is.GreaterThan(.00005), key);
                }

                var audio = RetroAudioService.EnsureInstalled();
                foreach (var surface in new[] { CityRainSurfaceKind.Metal, CityRainSurfaceKind.Glass })
                {
                    var cue = CityWeatherSoundscape.Contact(surface);
                    var strip = new float[RetroSfxLibrary.SampleRate * 2];
                    for (int take = 0; take < 3; take++)
                    {
                        var drop = audio.GetClip(cue, take);
                        var data = new float[drop.samples];
                        Assert.That(drop.GetData(data, 0), Is.True);
                        data.CopyTo(strip, (take + 1) * RetroSfxLibrary.SampleRate / 2);
                    }
                    WritePcmWave(Path.Combine(folder, cue + ".wav"), strip, RetroSfxLibrary.SampleRate, 1, 1);
                }

                var bird = CemeteryRavenVoice.Create(root.transform, 7);
                try
                {
                    root.transform.position = hero.transform.position + new Vector3(-1f, .1f, 2f);
                    for (int i = 0; i < 115; i++) bird.Advance(.1f, true);
                    var calls = new List<float>(rate * 7);
                    yield return PumpProductionAudio(rate * 6, calls, muted, new[] { bird.Source },
                        () => bird.Advance(.1f, true));
                    WritePcmWave(Path.Combine(folder, "Raven.wav"), calls.ToArray(), rate, 2, 1);
                }
                finally { bird.Dispose(); }
            }
            finally
            {
                AudioListener.volume = 0f;
                if (started) AudioRenderer.Stop();
                foreach (var pair in muted) if (pair.Key != null) pair.Key.mute = pair.Value;
                if (hero.TryGetComponent<AudioListener>(out var listener)) listener.enabled = false;
                if (previous != null) previous.enabled = true;
                AudioListener.pause = paused;
                AudioListener.volume = volume;
                Time.captureDeltaTime = step;
                if (profile != GameAudioProfile.None) GameAudioMixer.ApplyProfile(profile);
                Object.Destroy(root);
            }
        }
    }
}
