using NUnit.Framework;
using UnityEngine;

namespace BarPromenade.Tests.EditMode
{
    public sealed class CityFishSupplySessionTests
    {
        private float previousTimeScale;

        [SetUp]
        public void SetUp()
        {
            previousTimeScale = Time.timeScale;
            GameSessionState.BeginNewGame();
            Time.timeScale = 1f;
        }

        [TearDown]
        public void TearDown()
        {
            GameSessionState.BeginNewGame();
            Time.timeScale = previousTimeScale;
        }

        [TestCase(96)]
        [TestCase(320)]
        public void TruckObstacleQuery_SaturationKeepsFilteringAndFindsBlockingBodies(int ownBodyCount)
        {
            var owner = new GameObject("Cannery obstacle query owner");
            var external = new GameObject("Cannery obstacle query external bodies");
            Vector3 origin = new Vector3(10000f, 10000f, 10000f);
            owner.transform.position = external.transform.position = origin;
            var cannery = owner.AddComponent<CityCanneryController>();
            try
            {
                // Fill both the retained-growth and complete-fallback paths
                // with hits which the final body filter must ignore.
                for (int index = 0; index < ownBodyCount; index++)
                {
                    var ownBody = new GameObject("Own truck body " + index);
                    ownBody.transform.SetParent(owner.transform, false);
                    ownBody.transform.localPosition = Vector3.up;
                    ownBody.AddComponent<BoxCollider>().size = Vector3.one * .2f;
                }
                var lowBody = new GameObject("Low ground body");
                lowBody.transform.SetParent(external.transform, false);
                lowBody.transform.localPosition = Vector3.down;
                lowBody.AddComponent<BoxCollider>().size = Vector3.one * .2f;
                var blockingBody = new GameObject("Blocking pedestrian body");
                blockingBody.transform.SetParent(external.transform, false);
                blockingBody.transform.localPosition = Vector3.up;
                BoxCollider blocker = blockingBody.AddComponent<BoxCollider>();
                blocker.size = Vector3.one * .3f;
                blocker.enabled = false;

                Physics.SyncTransforms();
                Assert.That(cannery.FindTruckObstacle(origin, Vector3.one * 2f,
                    Quaternion.identity, origin.y), Is.Null,
                    "A saturated set of ignored bodies must not stop delivery forever.");
                blocker.enabled = true;
                Physics.SyncTransforms();
                Assert.That(cannery.FindTruckObstacle(origin, Vector3.one * 2f,
                    Quaternion.identity, origin.y), Is.SameAs(blocker),
                    "A real body cannot disappear behind a full scratch buffer.");
                blocker.enabled = false;
                Physics.SyncTransforms();
                Assert.That(cannery.FindTruckObstacle(origin, Vector3.one * 2f,
                    Quaternion.identity, origin.y), Is.Null,
                    "Reusing query storage cannot retain a disabled blocker.");
            }
            finally
            {
                Object.DestroyImmediate(external);
                Object.DestroyImmediate(owner);
                Physics.SyncTransforms();
            }
        }

        [Test]
        public void DailyVisitUsesCalendarAndKeepsOneBatchAcrossAbsenceAndPause()
        {
            var cycle = new CityFishSupplyCycle(45d, 18d, 35d, 40d, 2d, 2d, 40d);
            Assert.That(CityFishSupplySession.AdvanceScheduled(cycle, 1f, double.PositiveInfinity), Is.Zero);
            Assert.That(GameSessionState.TryStartGameTimeAt(6 * 60), Is.True);
            Assert.That(CityFishSupplySession.AdvanceScheduled(cycle, 1f, double.PositiveInfinity), Is.Zero);
            Assert.That(CityFishSupplySession.HasStarted, Is.False);

            GameSessionState.AdvanceGameTime(60 * GameTimeState.RealSecondsPerGameMinute);
            Time.timeScale = 0f;
            Assert.That(CityFishSupplySession.AdvanceScheduled(cycle, 1f, double.PositiveInfinity), Is.Zero);
            Time.timeScale = 1f;
            double ready = CityFishSupplySession.AdvanceScheduled(cycle, 1f, double.PositiveInfinity);
            Assert.That(ready, Is.EqualTo(CityPortCycle.UnloadStartSeconds));
            Assert.That(CityFishSupplySession.HasStarted, Is.True);
            double atGate = cycle.PortEventTime(CityPortCycle.UnloadStartSeconds + CityPortCycle.LandedAtSeconds);
            GameSessionState.AdvanceGameTime(200f);
            Assert.That(CityFishSupplySession.AdvanceScheduled(cycle, 1f, atGate), Is.EqualTo(atGate));

            var saved = CityFishSupplySession.CaptureCheckpoint();
            GameSessionState.EnterSupermarket();
            GameSessionState.AdvanceGameTime((14 - 7) * 60 * GameTimeState.RealSecondsPerGameMinute - 200f);
            double closing = CityFishSupplySession.AdvanceScheduled(cycle, 0f, atGate);
            Assert.That(closing, Is.EqualTo(cycle.PortEventTime(CityPortCycle.UnloadEndSeconds)));
            Assert.That(CityPortCycle.Sample(CityFishSupplySession.VesselSeconds(cycle.Sample(closing).PortSeconds)).Stage,
                Is.EqualTo(CityPortCycleStage.Unmoor));

            CityFishSupplySession.RestoreCheckpoint(saved);
            Assert.That(CityFishSupplySession.WorkingSeconds, Is.EqualTo(atGate));
            Assert.That(CityFishSupplySession.UsesCalendar, Is.True);
            GameSessionState.AdvanceGameTime(150 * GameTimeState.RealSecondsPerGameMinute);
            Assert.That(cycle.Sample(CityFishSupplySession.AdvanceScheduled(cycle, 1f, double.PositiveInfinity)).Batch,
                Is.Zero, "The truck cannot start a second visit during the same day.");
            GameSessionState.AdvanceGameTime(14.5f * 60f * GameTimeState.RealSecondsPerGameMinute);
            double next = CityFishSupplySession.AdvanceScheduled(cycle, 1f, double.PositiveInfinity);
            Assert.That(next, Is.EqualTo(cycle.BatchStart(1) + CityPortCycle.UnloadStartSeconds).Within(.00001d));
            Assert.That(cycle.Sample(next).Batch, Is.EqualTo(1));
        }
    }
}
