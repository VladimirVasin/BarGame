using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace BarPromenade.Tests.PlayMode
{
    public sealed partial class BarInteriorSpawnPlayModeTests
    {
        [Test]
        public void SeatSupport_ProtectsSoberAndBusyHeroes()
        {
            var motion = new SeatedBalance();
            foreach (SeatSupport support in System.Enum.GetValues(typeof(SeatSupport)))
            {
                motion.Reset(support, 1729, 60);
                for (int i = 0; i < 600; ++i) motion.Advance(.05f, 60, true, false, false);
                Assert.That(motion.Slip, Is.Zero, support.ToString());
                motion.Reset(support, 1729, 100);
                for (int i = 0; i < 600; ++i) motion.Advance(.05f, 100, motion.Restrained, false, false);
                Assert.That(motion.Slip, Is.Zero, support.ToString());
                var paused = motion.Lean;
                motion.Advance(0, 100, true, true, true);
                Assert.That(motion.Lean, Is.EqualTo(paused));
                if (motion.Restrained) continue;
                motion.Reset(support, 1729, 100);
                for (int i = 0; i < 3000 && !motion.Falling; ++i)
                    motion.Advance(.05f, 100, true, true, support != SeatSupport.Stool);
                Assert.That(motion.Falling, Is.True, support.ToString());
            }
            motion.Reset(SeatSupport.Stool, 1729, 100);
            for (int i = 0; i < 900 && motion.Slip <= 0; ++i)
                motion.Advance(.04f, 100, true, true, false);
            Assert.That(motion.Slip, Is.Positive);
            Assert.That(motion.Brace, Is.GreaterThan(.3f));
            motion.Advance(.04f, 60, true, true, false);
            Assert.That(motion.Slip, Is.Zero, "Sobering cancels an uncommitted slip.");
        }

        [UnityTest]
        public IEnumerator CounterSeat_DrunkCatchSlipAndRecoverWithoutBlackout()
        {
            BarInteriorRoot bar = null;
            yield return LoadBar(result => bar = result);
            Time.captureDeltaTime = 1f / 30;
            yield return SitAtRightStool(bar);
            var station = bar.CounterStations[bar.CounterStations.Count - 1];
            var actions = station.Seat.Controller;
            var hero = (Player3DCharacterPresentation)bar.Player.Visual;
            var status = bar.IntoxicationStatus;
            var motion = actions.SeatMotion;
            Assert.That(motion.Support, Is.EqualTo(SeatSupport.Stool));
            Assert.That(actions.SeatStatus, Is.SameAs(status));
            int cash = GameSessionState.CashBalance;
            GameSessionState.UpdateDrinkingProgress(100, DrinkId.Vodka, 4);
            Time.captureDeltaTime = .08f;
            for (int i = 0; i < 100; ++i) yield return null;
            Assert.That(motion.Slip, Is.Zero);
            Assert.That(bar.DrinkShop.RestPhysicalMenuAtCounter(), Is.True);
            bool caught = false, slipped = false;
            float maxLean = 0, maxHeadTravel = 0;
            Vector3 head = hero.Registry.Anchors.Head.position;
            Transform pelvis = hero.Registry.Anchors.Pelvis;
            Vector3 lastHip = pelvis.position;
            for (int i = 0; i < 650 && !status.IsFalling; ++i)
            {
                maxLean = Mathf.Max(maxLean, motion.Lean.magnitude);
                maxHeadTravel = Mathf.Max(maxHeadTravel, Vector3.Distance(head, hero.Registry.Anchors.Head.position));
                if (!caught && motion.Brace > .5f)
                {
                    caught = true;
                    AreaCaptureFixture.CaptureCurrentCamera(Camera.main, SceneIds.BarInterior, "seat-balance-brace", 800, 450);
                }
                lastHip = pelvis.position;
                slipped |= motion.Slip > .5f;
                yield return null;
            }
            Assert.That(maxLean, Is.GreaterThan(10f));
            Assert.That(maxHeadTravel, Is.GreaterThan(.065f));
            Assert.That(caught && slipped && status.IsRagdollActive, Is.True,
                $"Lean {maxLean}, brace {caught}, slip {slipped}, state {status.BalanceStateName}");
            Assert.That(station.Seat.IsSeated || bar.DrinkShop.IsOpen || station.SeatView.IsFirstPerson, Is.False);
            Assert.That(actions.SeatMotion, Is.Null);
            Assert.That(GameSessionState.BlackoutPending, Is.False);
            Assert.That(GameSessionState.CashBalance, Is.EqualTo(cash));
            Assert.That(Vector3.Distance(lastHip, pelvis.position), Is.LessThan(.24f),
                "The ragdoll must inherit the last seated hip position.");
            for (int i = 0; i < 3; ++i) yield return null;
            AreaCaptureFixture.CaptureCurrentCamera(Camera.main, SceneIds.BarInterior, "seat-balance-fall", 800, 450);
            for (int i = 0; i < 500 && status.IsFalling; ++i) yield return null;
            Assert.That(status.IsFalling, Is.False, status.RiseStageName);
            Assert.That(bar.Player.Motor.InputEnabled && bar.Player.Interactor.InputEnabled, Is.True);
            Assert.That(hero.RagdollPoseActive || hero.IsClipActive, Is.False);
        }
    }
}
