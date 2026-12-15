using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.TestTools;

namespace BarPromenade.Tests.PlayMode
{
    public sealed partial class AreaCaptureFixture
    {
        [UnityTest, Explicit("Compare the cape, working harbour, mouth, station and tidal shore in the same City.")]
        public IEnumerator CityCoastCircuit() => CaptureCityLocalAcceptance(CoastCircuit);

        private static IEnumerator CoastCircuit(CityGameRoot city)
        {
            CitySeacoastPlan coast = city.World.SeacoastPlan;
            var f = coast.Frame;
            var port = coast.Port;
            var cove = city.Layout.EastCove.Value;
            Vector3 pier = coast.Parts.Single(p => p.StableId == CitySeacoastPlanner.PierDeckHeadId).Center;
            Vector3 board = coast.Parts.Single(p => p.Kind == CitySeacoastPartKind.HutSign).Center;
            Vector3 wreck = coast.Parts.First(p => p.Kind == CitySeacoastPartKind.Barge).Center;
            Vector3 bridge = coast.Parts.First(p => p.Kind == CitySeacoastPartKind.FootbridgeDeck).Center;
            Vector3 shore = new Vector3(wreck.x, f.SeaTopY, f.WaterlineZ);
            Vector3 cape = new Vector3(f.BeachRowBounds.xMin, f.SeaTopY, f.WaterlineZ);
            float x = cove.Bounds.xMin + 9f;
            Vector3 bend = new Vector3(x, f.SeaTopY, cove.ShoreZ(x));
            Assert.That(AudioListener.volume, Is.Zero);
            Debug.Log($"Coast circuit illustrated map {CityMapArtResources.TryGet(city.Map, out _, out _)}");
            var fleet = city.World.Root.GetComponentInChildren<CityOffshoreBoatController>(true);
            Assert.That(fleet, Is.Not.Null);
            city.Player.Motor.Teleport(new Vector3(pier.x, f.BeachEdgeTopY, f.WaterlineZ - 1f));
            fleet.Advance(CityOffshoreBoatController.PresenceFadeSeconds + 1f);
            Assert.That(fleet.IsSpawned, Is.True);
            ValidateOffshoreCourses(city, fleet);
            for (float east = cove.Bounds.xMin; east < cove.WalkableEndX; east += .37f)
            {
                var here = new Vector3(east, f.SeaTopY, cove.ShoreZ(east));
                Assert.That(Vector2.Distance(coast.NearestWaterline(here), new Vector2(east, here.z)), Is.LessThan(.05f));
                Assert.That(CityOffshoreBoatPlanner.ShorePresence(coast, here), Is.EqualTo(1f));
            }
            yield return View("cape", cape + new Vector3(9, 2.2f, -5), cape + Vector3.forward * 4);
            yield return View("berth", port.World(new Vector3(-14, 3.2f, -6)), port.World(new Vector3(0, 3, 3)), true);
            yield return View("crane", port.World(new Vector3(7, 3.2f, -6)), port.World(new Vector3(0, 4, 0)));
            yield return View("store", port.World(new Vector3(-5, 3.2f, -7)), port.World(new Vector3(-2, 3, -13)));
            yield return View("mole", port.World(new Vector3(-23, 3.2f, 14)), port.World(new Vector3(-8, 1, 3)));
            yield return View("mouth", bridge + Vector3.up * 1.7f, bridge + new Vector3(6, -1, 13));
            yield return View("station", board + new Vector3(3,-1,6), board - Vector3.up);
            yield return View("pier", pier + new Vector3(.6f,1.7f,-9), pier + Vector3.up);
            yield return View("island", pier + new Vector3(.7f,1.7f,-2), pier + new Vector3(6,4,25));
            yield return View("barge", shore + new Vector3(-5,2,-2), wreck);
            yield return View("wash", shore + new Vector3(0,2,-3), shore + new Vector3(4,0,1), true);
            yield return View("cove", bend + new Vector3(0,2,-3), bend + new Vector3(12,0,-3));
            yield return WalkRentalReturn(city, coast);
            GameSessionState.AdvanceGameTime((float)((21*60-GameSessionState.GameTimeOfDayMinutes)/GameTimeState.GameMinutesPerRealSecond));
            city.DayNight.ApplyCurrentTime(true);
            city.Rain.SetIntensity(1f);
            CityWaterResources.SetRainIntensity(1f);
            CityWetSurfaceRegistry.SetImmediate(1f);
            try
            {
                yield return View("rain-pier", pier + new Vector3(.6f,1.7f,-7), pier + Vector3.up);
                yield return View("rain-port", port.World(new Vector3(-14, 3.2f, -6)), port.World(new Vector3(0, 3, 3)));
            }
            finally
            {
                CityWaterResources.SetRainIntensity(0f);
                CityWetSurfaceRegistry.SetImmediate(0f);
            }

            var work = city.World.Root.GetComponentInChildren<CityPortController>(true);
            var crew = work.GetComponentInChildren<CityPortCrew>(true);
            bool advance = work.AutoAdvance, force = work.ForcePresentation;
            bool supply = city.Cannery.AutoAdvance;
            try
            {
                city.Cannery.AutoAdvance = false;
                work.AutoAdvance = false;
                work.ForcePresentation = true;
                SetPortForemanHour(7);
                city.DayNight.ApplyCurrentTime(true);
                work.ApplyAt(CityPortCycle.UnloadStartSeconds + 10d, Time.timeSinceLevelLoad);
                crew.ApplyAt(work.ElapsedSeconds);
                yield return View("shift", port.World(new Vector3(-7, 3.2f, -2)), port.World(new Vector3(0, 3, 3)));
                Assert.That(crew.CaptainHandsMatch && crew.CraneHandsMatch, Is.True);
                ValidateTrawlerFinishes(work);
                ValidatePortMeshesAndGround(work, city);
                ValidatePortCargoCycle(work);
            }
            finally
            {
                work.AutoAdvance = advance;
                work.ForcePresentation = force;
                city.Cannery.AutoAdvance = supply;
            }

            IEnumerator View(string id, Vector3 eye, Vector3 target, bool sample = false)
            {
                city.Player.Motor.Teleport(eye - Vector3.up * EyeHeight);
                city.Visibility.Refresh(true);
                PoseLocalAcceptanceCamera(city, eye, target, 59f);
                for (int i = 0; i < 10; i++) yield return null;
                if (sample)
                {
                    double start = Time.realtimeSinceStartupAsDouble;
                    const int frames = 24;
                    for (int i = 0; i < frames; i++) yield return null;
                    double ms = (Time.realtimeSinceStartupAsDouble - start) * 1000 / frames;
                    Debug.Log($"Coast circuit {id} Editor {ms:F2} ms, allocated {Profiler.GetTotalAllocatedMemoryLong() / 1048576} MiB");
                }
                CaptureCurrentCamera(city.Camera, SceneIds.City, "tideline-" + id);
            }
        }
    }
}
