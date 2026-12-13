using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace BarPromenade.Tests.PlayMode
{
    public sealed class RecordedFoleyPlayModeTests
    {
        [UnityTest]
        public IEnumerator SharedCues_UseTheCorrectTakeWithoutAddingVoices()
        {
            var service = RetroAudioService.EnsureInstalled();
            yield return null;

            var checkedCues = new HashSet<RetroSfxId>();
            foreach (AudioClip master in Resources.LoadAll<AudioClip>(RecordedFoley.Folder.TrimEnd('/')))
            {
                Assert.That(master.channels, Is.EqualTo(1), master.name);
                Assert.That(master.loadState, Is.EqualTo(AudioDataLoadState.Loaded), master.name);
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
                if (RetroSfxLibrary.IsGroundStep((RetroSfxId)i))
                    Assert.That(checkedCues, Does.Contain((RetroSfxId)i));
            Assert.That(checkedCues, Does.Contain(RetroSfxId.Pour));
            Assert.That(checkedCues, Does.Contain(RetroSfxId.DrinkGulp));
            Assert.That(checkedCues, Does.Contain(RetroSfxId.Door));
            Assert.That(service.SourceCount, Is.EqualTo(RetroAudioService.TotalPoolSize));
            Assert.That(RecordedFoley.Read("DrinkGulp", variant: 4, count: 4), Is.Null);
            Assert.That(RecordedFoley.Read("Door", frames: 1), Is.Null);
            Assert.That(RecordedFoley.Read("Door", rate: 8000), Is.Null);
            Assert.That(service.GetClip(RetroSfxId.UiMove), Is.Not.Null);
        }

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
                Check(CitySourceSoundSynthesis.CreateRuntimeClip(CitySourceSoundId.ParkFountainLoop, 2), "Fountain", 2, 3);
                Check(CitySourceSoundSynthesis.CreateRuntimeClip(CitySourceSoundId.WaterworksDrip, 3), "Drip", 3, 4);
                Check(AlpineVillageSoundSynthesis.CreateRuntimeClip(AlpineVillageSoundKind.CascadeFall, 1), "Cascade", 1, 2);
                Check(AlpineVillageSoundSynthesis.CreateRuntimeClip(AlpineVillageSoundKind.DogBehindFence, 2), "Dog", 2, 3);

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
