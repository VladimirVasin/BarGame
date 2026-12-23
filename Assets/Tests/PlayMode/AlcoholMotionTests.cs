using NUnit.Framework;
using UnityEngine;

namespace BarPromenade.Tests.PlayMode
{
    public sealed class AlcoholMotionTests
    {
        private static PlayerBalanceInput Sample(float load, bool resting = false, bool reaching = false) =>
            new PlayerBalanceInput(1f, resting ? Vector2.zero : Vector2.up, 0, 0, true,
                default, false, default, 1, 1, 0, true, load > 0 || reaching, Vector2.left,
                load > 0, load, resting, reaching);

        [Test]
        public void Pressure_PaceDoseSupportAndOneShotEvents()
        {
            var meter = new TravelBalance();
            float Tick(float value = 0, float dt = 1, int dose = 65, bool moving = true, float speed = 1f,
                float pace = 1f, float hand = 0, float turn = 0, float climb = 0, bool snow = false,
                bool obstacle = false, bool trip = false, bool allowed = true) =>
                meter.Advance(value, dt, dose, allowed, moving, speed, pace, turn, hand, 0, climb, snow, obstacle, trip);

            Assert.That(Tick(24, dose: 60), Is.EqualTo(16));
            Assert.That(Tick(pace: .5f), Is.EqualTo(1));
            Assert.That(Tick(pace: -1), Is.EqualTo(2.5f));
            Assert.That(Tick(pace: 1.375f), Is.EqualTo(3.5f));
            Assert.That(Tick(turn: 1), Is.EqualTo(2.8f).Within(.001f));
            Assert.That(Tick(climb: 1), Is.EqualTo(2.6f).Within(.001f));
            Assert.That(Tick(climb: -1), Is.EqualTo(3.2f).Within(.001f));
            Assert.That(Tick(snow: true), Is.EqualTo(2.4f).Within(.001f));
            Assert.That(Tick(obstacle: true), Is.EqualTo(5));
            Assert.That(Tick(obstacle: true), Is.EqualTo(2));
            Assert.That(Tick(climb: 1, trip: true), Is.EqualTo(10.6f).Within(.001f));
            Assert.That(Tick(95, allowed: false), Is.EqualTo(95));
            Assert.That(Tick(95, dt: 0), Is.EqualTo(95));
            Assert.That(Tick(99, moving: false), Is.EqualTo(91));
            Assert.That(Tick(99, moving: false, turn: 1), Is.EqualTo(93));
            Assert.That(Tick(99, moving: false, hand: .92f), Is.EqualTo(81));
            Assert.That(Tick(99, dt: 10, moving: false, hand: .92f), Is.Zero);
            Assert.That(TravelBalance.Recovery(0, true, false, 1), Is.EqualTo(12));
            foreach (var (load, rate) in new[] { (.13f, 1), (.31f, 3), (.56f, 6), (.70f, 8), (.76f, 10), (.92f, 14) })
                Assert.That(Tick(99, dose: 119, pace: 2, hand: load, turn: 1, trip: true, climb: -1),
                    Is.EqualTo(99 - rate).Within(.001f));
            foreach (var (level, expected) in new[] { (65, 2), (75, 3), (85, 4), (95, 6), (110, 8) })
            {
                Assert.That(Tick(dose: level), Is.EqualTo(expected));
                Assert.That(Tick(dose: level, speed: .2f, pace: 2), Is.EqualTo(3 * expected));
            }
            Assert.That(Tick(dose: 65, pace: 2, speed: 4, turn: 1, climb: -1, snow: true),
                Is.EqualTo(14.4f).Within(.001f));
            Assert.That(Tick(dt: .1f, speed: 2), Is.EqualTo(5.2f).Within(.001f));
            Assert.That(Tick(dt: .1f, speed: 1), Is.EqualTo(.2f).Within(.001f));
            Assert.That(Tick(99, dose: 100), Is.EqualTo(100));
        }

        [Test]
        public void Pressure_IndependentOfFrameRateAndSwaySeed()
        {
            foreach (int hz in new[] { 30, 60, 120 })
            {
                var meter = new TravelBalance();
                var body = new PlayerBalanceModel(hz);
                float amount = 0;
                var walking = new PlayerBalanceInput(1, Vector2.up, 0, 0, true, default,
                    false, default, 1, 1, 0, false, false, default, false);
                for (int i = 0; i < 50 * hz; i++)
                {
                    amount = meter.Advance(amount, 1f / hz, 65, true, true, 1, 1, 0, 0, 0, 0, false, false, false);
                    body.SetTravelPressure(amount);
                    body.Advance(1f / hz, walking);
                    if (body.LostBalance) Assert.Fail($"Early physical fall at {amount}");
                }
                Assert.That(amount, Is.EqualTo(100).Within(.01f));
                Assert.That(body.Output.Instability, Is.GreaterThan(.95f));
                body.LoseTravelBalance(Vector2.up);
                Assert.That(body.LostBalance, Is.True);
                Assert.That(body.FallCause, Is.EqualTo(BalanceFallCause.TravelLimit));
                Assert.That(body.Output.FallVelocity.magnitude, Is.Positive);
            }
        }

        [Test]
        public void Standing_TurnsAndSwayNeverStartAFall()
        {
            Assert.That(PlayerBalanceInput.Quiet(1f).FallAllowed, Is.False);
            var still = Sample(0, resting: true);
            for (int seed = 1; seed <= 6; seed++)
            {
                var model = new PlayerBalanceModel(seed);
                float peak = 0;
                for (int i = 0; i < 7200; i++)
                {
                    model.Advance(1f / 30, still.WithTurnInput(Mathf.Sin(i * .1f)));
                    peak = Mathf.Max(peak, model.ComOffset.magnitude);
                    if (model.LostBalance || model.Phase == BalancePhase.Toppling)
                        Assert.Fail($"Fall while stationary, seed {seed}, frame {i}");
                }
                Assert.That(peak, Is.GreaterThan(.01f));
                model.ForceLoseBalance(1);
                model.Advance(.033f, still);
                Assert.That(model.LostBalance, Is.True);
            }
        }

        [Test]
        public void LoadedHands_ResistOnlyMotionIntoTheSupport()
        {
            float Speed(float strength, float impulse)
            {
                var model = new PlayerBalanceModel(14);
                model.InjectPerturbation(Vector2.right * impulse);
                model.Advance(1f / 60, Sample(strength));
                return model.ComVelocity.x;
            }
            float last = Speed(0, 2);
            foreach (float load in new[] { .13f, .31f, .56f, .70f, .76f, .92f })
            {
                float next = Speed(load, 2);
                Assert.That(next, Is.LessThan(last));
                Assert.That(Speed(load, -2), Is.EqualTo(Speed(0, -2)).Within(.02f));
                last = next;
            }
            // Compare the same stumble with and without a two-handed catch.
            // Hands take 100 ms to land. A weak shove can be saved by the feet alone.
            int catches = 0;
            for (int tenth = 20; tenth <= 34; tenth++)
            {
                var saved = new PlayerBalanceModel(14);
                var falling = new PlayerBalanceModel(14);
                Vector2 shove = Vector2.right * (tenth * .1f);
                saved.InjectPerturbation(shove);
                falling.InjectPerturbation(shove);
                int reach = 0;
                bool recovered = false;
                for (int i = 0; i < 90; i++)
                {
                    if (saved.Phase == BalancePhase.Toppling || reach > 0) reach++;
                    saved.Advance(1f / 60, Sample(reach > 6 ? .92f : 0, reaching: reach > 0));
                    falling.Advance(1f / 60, Sample(0));
                    recovered |= reach > 6 && saved.Phase == BalancePhase.Recovering;
                }
                if (falling.LostBalance && recovered && !saved.LostBalance) catches++;
            }
            Assert.That(catches, Is.Positive, "Landing the palms should save an otherwise lost topple.");
        }

        [Test]
        public void BrakingAndTurns_OnlyDeflectTheDrunkHeroAndDoNotFeedBack()
        {
            var motion = new TravelInertia();
            Vector3 front = Vector3.forward;
            motion.Sample(front * 4, front, 0, .02f);
            Assert.That(motion.Sample(Vector3.zero, front, 0, .02f), Is.EqualTo(Vector2.zero));
            motion.Sample(front * 4, front, 1, .02f);
            Assert.That(motion.Sample(Vector3.zero, front, 1, .02f).y, Is.Positive);
            for (int i = 0; i < 90; i++) motion.Sample(Vector3.zero, front, 1, .02f);
            Assert.That(motion.Lean.magnitude, Is.LessThan(.001f));
            motion.Sample(Vector3.zero, Vector3.right, 1, .02f);
            Assert.That(motion.Pivot, Is.Negative);
            Assert.That(motion.Sample(front * 4, front, 1, .4f), Is.EqualTo(Vector2.zero));
        }

        [Test]
        public void Passenger_RespondsToRealBrakingAndRejectsTeleports()
        {
            var seat = new SeatedBalance();
            foreach (int level in new[] { 0, 100 })
            {
                seat.Reset(SeatSupport.Passenger, 33, level);
                for (int i = 0; i < 4; i++)
                    seat.Ride(Vector3.forward * (.25f * i), Quaternion.identity, .05f);
                Assert.That(seat.PassengerLean, Is.EqualTo(Vector2.zero));
                seat.Ride(Vector3.forward * .75f, Quaternion.identity, .05f);
                Assert.That(seat.PassengerLean.y > 0, Is.EqualTo(level > 0));
                seat.Advance(.05f, level, true, false, false);
                Assert.That(seat.Slip, Is.Zero);
                seat.Ride(Vector3.right * 50, Quaternion.identity, .05f);
                Assert.That(seat.PassengerLean, Is.EqualTo(Vector2.zero));
            }
        }

        [Test]
        public void RepeatedSipsAndMovement_AffectOnlyTheRestBetweenBouts()
        {
            var course = new AlcoholCourse();
            course.Swallow();
            Assert.That(course.RapidSips, Is.Zero);
            course.Advance(2);
            course.Swallow();
            Assert.That(course.RapidSips, Is.Positive);
            Assert.That(course.Fresh, Is.EqualTo(1));
            Assert.That(IntoxicationNauseaController.RestRate(4, 2, 1, course.RapidSips), Is.InRange(1.4f, 1.65f));
            course.Advance(50);
            Assert.That(course.Fresh + course.RapidSips, Is.Zero);
            Assert.That(IntoxicationNauseaController.RestRate(0, 0, 0, 0), Is.LessThan(1));
        }
    }
}
