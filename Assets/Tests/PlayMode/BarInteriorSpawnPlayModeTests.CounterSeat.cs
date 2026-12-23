using System;
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace BarPromenade.Tests.PlayMode
{
    public sealed partial class BarInteriorSpawnPlayModeTests
    {
        [UnityTest]
        public IEnumerator VodkaBottle_NeckClearsPouringPalm()
        {
            BarInteriorRoot bar = null;
            yield return LoadBar(result => bar = result);
            using var skins = new BarServiceCaptureSkinScope(bar);
            yield return OrderAtRightStool(bar, DrinkId.Vodka);
            var shop = bar.DrinkShop;
            var service = bar.DrinkServiceView;
            var probe = bar.gameObject.AddComponent<WarehouseRefrigeratorPresentationProbe>();
            foreach (float progress in new[] { .32f, .45f, .60f })
            {
                yield return WaitForContactPhase(() => shop.Phase == BarDrinkServicePhase.Pouring &&
                    shop.Timeline.PhaseProgress >= progress, "vodka pour");
                yield return AtFinalBarPose(probe, () =>
                {
                    Assert.That(service.IsStreamVisible, Is.True);
                    var hand = bar.Bartender.Registry.HandPose;
                    AssertHandWrap(hand, false, service.CarriedBottleGripCenterWorldPosition,
                        shop.ActiveBottleWorldRotation * Vector3.up, "Vodka neck");
                    BarDrinkServiceWorldBuilderPlayModeTests.AssertBottleDoesNotIntersectHand(
                        hand, false, service.CarriedBottleRoot, "Vodka neck");
                });
            }
        }

        private static readonly DrinkId[] CuffContactDrinks = { DrinkId.LightBeer, DrinkId.CognacVs };

        [UnityTest]
        public IEnumerator CounterLip_ClearsCuffDuringPickup([ValueSource(nameof(CuffContactDrinks))] DrinkId drink)
        {
            BarInteriorRoot bar = null;
            yield return LoadBar(result => bar = result);
            using var skins = new BarServiceCaptureSkinScope(bar);
            yield return OrderAtRightStool(bar, drink);
            var shop = bar.DrinkShop;
            yield return WaitForContactPhase(() => shop.CanDrinkServedVessel, "served vessel");
            Camera camera = Camera.main;
            camera.transform.LookAt(shop.HeroServiceVessel.GlassRenderer.bounds.center, Vector3.up);
            shop.RefreshServedDrinkAffordance();
            Assert.That(shop.BeginServedDrink(), Is.True);
            var probe = bar.gameObject.AddComponent<WarehouseRefrigeratorPresentationProbe>();
            using var clearance = new CounterSeatSkinClearance(bar);
            yield return WaitForContactPhase(() => shop.Phase == BarDrinkServicePhase.PlayerPickup &&
                shop.Timeline.PhaseProgress >= .40f, "hand crossing counter lip");
            int sampled = 0;
            while (shop.Phase == BarDrinkServicePhase.PlayerPickup && shop.Timeline.PhaseProgress < .64f)
            {
                yield return AtFinalBarPose(probe, () =>
                {
                    clearance.AssertClear("Counter lip " + drink);
                    sampled++;
                });
            }
            Assert.That(sampled, Is.Positive, "No pickup frame sampled at the counter edge.");
        }

        [UnityTest]
        public IEnumerator HangoverBurstAndFirstPortionSurviveCheckpoint()
        {
            BarInteriorRoot bar = null;
            yield return LoadBar(result => bar = result);
            // Enter at the completed rise, after the lost-time recovery.
            GameSessionState.UpdateDrinkingProgress(119, DrinkId.Vodka, 4);
            Assert.That(GameSessionState.TryOrderDrink(DrinkId.LightBeer, out var previousOrder).Succeeded, Is.True);
            Assert.That(GameSessionState.TryConsumeOrderedDrinkPortion(previousOrder, 1), Is.True);
            Assert.That(GameSessionState.TryCommitBlackoutWake(), Is.True);
            Assert.That(GameSessionState.IsQuestActive(QuestId.EaseHangover), Is.True);
            GameSessionState.CompleteBlackoutRise();
            GameSessionState.AdvanceIntoxicationRecovery(100000f);
            Assert.That(GameSessionState.PlantHangoverFoot(), Is.True);
            Assert.That(GameSessionState.PlantHangoverFoot(), Is.False);
            Assert.That(GameSessionState.AdvanceHangover(HangoverState.BurstSeconds, true), Is.EqualTo(HangoverBreath.Catch));
            Assert.That(GameSessionState.Hangover.SprintFraction, Is.Zero);
            GameSessionState.AdvanceHangover(0f, false);
            Assert.That(GameSessionState.Hangover.Reserve, Is.Zero);
            GameSessionState.AdvanceHangover(HangoverState.RecoverySeconds / 2f, false);
            var waiting = GameSessionState.CaptureCheckpoint();
            Assert.That(GameSessionState.Hangover.Reserve, Is.EqualTo(.5f).Within(.001f));
            GameSessionState.CompleteBlackoutRise();
            Assert.That(GameSessionState.Hangover.Reserve, Is.EqualTo(.5f).Within(.001f));

            using var skins = new BarServiceCaptureSkinScope(bar);
            yield return OrderAtRightStool(bar, DrinkId.LightBeer);
            var shop = bar.DrinkShop;
            yield return WaitForContactPhase(() => shop.CanDrinkServedVessel, "served beer");
            int drinks = GameSessionState.DrinksConsumed;
            int dose = GameSessionState.HeroCorruptionDose;
            Assert.That(GameSessionState.IsQuestActive(QuestId.EaseHangover), Is.True);
            Camera.main.transform.LookAt(shop.HeroServiceVessel.GlassRenderer.bounds.center, Vector3.up);
            shop.RefreshServedDrinkAffordance();
            Assert.That(shop.BeginServedDrink(), Is.True);
            var reach = bar.Player.GameObject.GetComponent<BarPlayerDrinkReach>();
            var probe = bar.gameObject.AddComponent<WarehouseRefrigeratorPresentationProbe>();
            const string folder = "Captures/HangoverBar";
            bool graphics = SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null;
            if (graphics) System.IO.Directory.CreateDirectory(folder);
            yield return WaitForContactPhase(() => reach.IsAttached && reach.CarryProgress > .60f, "supported beer");
            yield return AtFinalBarPose(probe, () =>
            {
                Assert.That(GameSessionState.Hangover.NeedsDrink, Is.True);
                if (graphics) AreaCaptureFixture.SaveBlackoutFrame(folder, "lift.png");
            });
            yield return WaitForContactPhase(() => !GameSessionState.Hangover.NeedsDrink, "first third at the mouth");
            Assert.That(shop.Phase, Is.EqualTo(BarDrinkServicePhase.PlayerDrinking));
            Assert.That(GameSessionState.GetQuestStatus(QuestId.EaseHangover), Is.EqualTo(QuestStatus.Completed));
            Assert.That(GameSessionState.DrinksConsumed, Is.EqualTo(drinks));
            int afterDose = GameSessionState.HeroCorruptionDose;
            Assert.That(afterDose - dose, Is.EqualTo(DrinkRules.GetIntoxicationGain(DrinkId.LightBeer) / 3));
            var eased = GameSessionState.CaptureCheckpoint();
            yield return WaitForContactPhase(() => shop.Phase == BarDrinkServicePhase.PlayerVesselReturn &&
                reach.CarryProgress < .7f, "single-hand return");
            if (graphics) yield return AtFinalBarPose(probe, () => AreaCaptureFixture.SaveBlackoutFrame(folder, "return.png"));
            yield return WaitForContactPhase(() => shop.CanDrinkServedVessel, "two thirds left on the wood");
            Assert.That(GameSessionState.HeroCorruptionDose, Is.EqualTo(afterDose));
            GameSessionState.RestoreCheckpoint(waiting);
            Assert.That(GameSessionState.IsQuestActive(QuestId.EaseHangover), Is.True);
            Assert.That(GameSessionState.Hangover.Reserve, Is.EqualTo(.5f).Within(.001f));
            Assert.That(GameSessionState.PlantHangoverFoot(), Is.False);
            GameSessionState.RestoreCheckpoint(eased);
            Assert.That(GameSessionState.GetQuestStatus(QuestId.EaseHangover), Is.EqualTo(QuestStatus.Completed));
            Assert.That(GameSessionState.Hangover.ReliefRemaining, Is.Positive);
            GameSessionState.AdvanceHangover(HangoverState.ReliefSeconds, true);
            Assert.That(GameSessionState.Hangover.Present, Is.False);
            Assert.That(GameSessionState.Hangover.SprintFraction, Is.EqualTo(1f));
        }

        [UnityTest]
        public IEnumerator CounterRepeatAtFullGaugeBlacksOutOnTheStool()
        {
            BarInteriorRoot bar = null;
            yield return LoadBar(result => bar = result);
            Time.captureDeltaTime = 1f / 30f;
            yield return OrderAtRightStool(bar, DrinkId.Vodka);
            var shop = bar.DrinkShop;
            var station = bar.CounterStations[bar.CounterStations.Count - 1];
            var seat = station.Seat;
            var interactor = bar.Player.Interactor;
            void UseVessel()
            {
                Camera.main.transform.LookAt(shop.HeroServiceVessel.GlassRenderer.bounds.center, Vector3.up);
                shop.RefreshServedDrinkAffordance();
                station.Interact(interactor);
            }
            yield return WaitForContactPhase(() => shop.CanDrinkServedVessel, "First vodka served");
            GameSessionState.UpdateDrinkingProgress(90, DrinkId.Vodka, 4);
            int dose = GameSessionState.HeroCorruptionDose;
            int perShot = DrinkRules.GetIntoxicationGain(DrinkId.Vodka);
            UseVessel();
            yield return WaitForContactPhase(() => shop.CanRepeatServedDrink, "Empty shot glass");
            Assert.That(GameSessionState.AlcoholLoad, Is.InRange(101, 119));
            Assert.That(GameSessionState.IntoxicationLevel, Is.EqualTo(100));
            Assert.That(GameSessionState.BlackoutPending, Is.False);
            Assert.That(seat.IsSeated, Is.True);
            int cash = GameSessionState.CashBalance;
            int price = shop.Offers[FindOfferIndex(shop, DrinkId.Vodka)].Price;
            UseVessel();
            Assert.That(shop.RepeatGesture.IsActive, Is.True);
            yield return WaitForContactPhase(() => shop.CanDrinkServedVessel, "Repeat served above 100");
            Assert.That(GameSessionState.CashBalance, Is.EqualTo(cash - price));
            Assert.That(GameSessionState.HeroCorruptionDose, Is.EqualTo(dose + perShot));
            Assert.That(GameSessionState.BlackoutPending, Is.False);
            UseVessel();
            yield return WaitForContactPhase(() => GameSessionState.BlackoutPending, "Threshold swallow");
            Assert.That(shop.Phase, Is.EqualTo(BarDrinkServicePhase.PlayerDrinking));
            Assert.That(GameSessionState.AlcoholLoad, Is.EqualTo(GameSessionState.BlackoutThreshold));
            Assert.That(GameSessionState.HeroCorruptionDose, Is.EqualTo(dose + 2 * perShot));
            Assert.That(GameSessionState.DrinksConsumed, Is.EqualTo(6));
            yield return VerifyCounterFall(bar);
        }

        [UnityTest, Category("BlackoutHearing")]
        public IEnumerator BlackoutFallsFromOccupiedStoolBeforeClosure()
        {
            BarInteriorRoot bar = null;
            yield return LoadBar(result => bar = result);
            Time.captureDeltaTime = 1f / 30f;
            yield return SitAtRightStool(bar);
            GameSessionState.UpdateDrinkingProgress(119, DrinkId.Vodka, 4);
            Assert.That(GameSessionState.TryOrderDrink(DrinkId.LightBeer, out var order).Succeeded, Is.True);
            Assert.That(GameSessionState.TryConsumeOrderedDrinkPortion(order, 1), Is.True);
            yield return VerifyCounterFall(bar);

            Time.captureDeltaTime = .15f;
            var scene = bar.gameObject.scene;
            var motor = bar.Player.Motor;
            var status = bar.IntoxicationStatus;
            int cuts = 1;
            bool dreamed = false, stood = false;
            float peak = 0f, silent = 0f;
            Vector3 previous = motor.transform.position;
            for (int frame = 0; frame < 1800 && GameSessionState.BlackoutPending; frame++)
            {
                yield return null;
                Assert.That(UnityEngine.SceneManagement.SceneManager.GetActiveScene(), Is.EqualTo(scene));
                Assert.That(SceneTransitionService.IsTransitioning, Is.False);
                Assert.That(motor.gameObject.scene, Is.EqualTo(scene));
                if (AlcoholBlackout.CompletedCuts > cuts)
                {
                    cuts++;
                    Assert.That(AlcoholBlackout.CompletedCuts, Is.EqualTo(cuts));
                    Assert.That(Vector3.Distance(previous, motor.transform.position), Is.GreaterThan(.8f));
                    Assert.That(motor.IsInteractionApproachSupported(motor.transform.position), Is.True);
                }
                previous = motor.transform.position;
                var mix = AlcoholBlackout.Hearing;
                if (cuts == 2)
                {
                    peak = Mathf.Max(peak, mix.Ring);
                    if (mix.Silence == 1f && AlcoholBlackout.EyeClosure >= .999f)
                        silent += Time.captureDeltaTime;
                }
                if (cuts == 3)
                {
                    Assert.That(mix.Ring + mix.Bass + mix.Impact, Is.Zero, "No tones in the field or on waking");
                    Assert.That(mix.Silence, Is.Zero);
                }
                dreamed |= AlcoholBlackout.FieldCamera != null;
                if (status.Rise?.WaitingForStand == true)
                {
                    Assert.That(GameSessionState.IsHungover, Is.True);
                    status.Rise.RequestStand();
                    stood = true;
                }
            }
            Assert.That(cuts, Is.EqualTo(3));
            Assert.That(dreamed && stood, Is.True);
            Assert.That(peak, Is.GreaterThan(1f));
            Assert.That(silent, Is.InRange(.5f, 1f));
            Assert.That(GameSessionState.BlackoutPending, Is.False);
            Assert.That(GameSessionState.IsQuestActive(QuestId.EaseHangover), Is.True);
            Assert.That(motor.InputEnabled, Is.True);
        }

        private static IEnumerator VerifyCounterFall(BarInteriorRoot bar)
        {
            var station = bar.CounterStations[bar.CounterStations.Count - 1];
            var body = bar.Player.GameObject.GetComponentInChildren<Player3DCharacterPresentation>();
            bool tipped = false;
            for (int frame = 0; frame < 120 && AlcoholBlackout.EyeClosure < .999f; frame++)
            {
                if (body.RagdollPoseActive && AlcoholBlackout.EyeClosure == 0f) tipped = true;
                Assert.That(station.CanInteract(bar.Player.Interactor), Is.False);
                yield return null;
            }
            Assert.That(AlcoholBlackout.EyeClosure, Is.GreaterThanOrEqualTo(.999f));
            Assert.That(tipped, Is.True, "The fall off the stool starts before the lids close.");
            Assert.That(station.Seat.IsSeated || bar.DrinkShop.IsOpen, Is.False);
            var scene = bar.gameObject.scene;
            var motor = bar.Player.Motor;
            Vector3 before = motor.transform.position;
            yield return WaitForContactPhase(() => AlcoholBlackout.CompletedCuts == 1 ||
                !GameSessionState.BlackoutPending || SceneTransitionService.IsTransitioning, "First blackout cut");
            Assert.That(AlcoholBlackout.CompletedCuts, Is.EqualTo(1));
            Assert.That(UnityEngine.SceneManagement.SceneManager.GetActiveScene(), Is.EqualTo(scene));
            Assert.That(Vector3.Distance(before, motor.transform.position), Is.GreaterThan(.8f));
            Assert.That(motor.IsInteractionApproachSupported(motor.transform.position), Is.True);
        }

        private static IEnumerator SitAtRightStool(BarInteriorRoot bar)
        {
            bar.ArrivalPresentation.Skip();
            var station = bar.CounterStations[bar.CounterStations.Count - 1];
            var entry = station.Seat.Plan.EntryPose;
            bar.Player.Motor.Teleport(entry.RootPosition);
            bar.Player.GameObject.transform.rotation = entry.RootRotation;
            Physics.SyncTransforms();
            station.Interact(bar.Player.Interactor);
            yield return WaitForContactPhase(() => station.Seat.IsSeated && bar.DrinkShop.IsBrowsing, "seated menu");
        }

        private static IEnumerator OrderAtRightStool(BarInteriorRoot bar, DrinkId drink)
        {
            yield return SitAtRightStool(bar);
            Assert.That(bar.DrinkShop.Select(FindOfferIndex(bar.DrinkShop, drink)), Is.True);
            Assert.That(bar.DrinkShop.ConfirmSelection(), Is.True);
        }

        private static IEnumerator WaitForContactPhase(Func<bool> ready, string phase)
        {
            for (int frame = 0; frame < 2400 && !ready(); frame++) yield return null;
            Assert.That(ready(), Is.True, phase);
        }

        [UnityTest]
        public IEnumerator BeerService_ThreeSeparateSipsPreserveRemainderAndOnePayment()
            => VerifyThreeSipService(DrinkId.LightBeer);

        [UnityTest]
        public IEnumerator WineService_FullGlassTakesThreeSeparateSips()
            => VerifyThreeSipService(DrinkId.RedWine);

        private IEnumerator VerifyThreeSipService(DrinkId drinkId)
        {
            GameSessionState.ResetEconomyState();
            GameSessionState.ResetDrinkingState();
            BarInteriorRoot bar = null;
            yield return LoadBar(value => bar = value);
            bar.ArrivalPresentation.Skip();
            using var freshSkins = new BarServiceCaptureSkinScope(bar);
            BarDrinkShopController shop = bar.DrinkShop;
            BarCounterStation station = bar.CounterStations[bar.CounterStations.Count - 1];
            CounterSeatPlan plan = station.Seat.Plan;
            bar.Player.Motor.Teleport(plan.EntryPose.RootPosition);
            bar.Player.GameObject.transform.rotation = plan.EntryPose.RootRotation;
            Physics.SyncTransforms();
            station.Interact(bar.Player.Interactor);
            int start = Time.frameCount;
            float started = Time.realtimeSinceStartup;
            while (!shop.IsBrowsing && HasBarSimulationBudget(start, 1800, started, 30f)) yield return null;
            Assert.That(shop.IsBrowsing, Is.True);
            Assert.That(shop.Select(FindOfferIndex(shop, drinkId)), Is.True);
            int balance = GameSessionState.CashBalance;
            int count = GameSessionState.DrinksConsumed;
            int dose = GameSessionState.HeroCorruptionDose;
            int notifications = shop.PaymentNotice.NotificationCount;
            int price = shop.SelectedOffer.Price;
            Assert.That(shop.ConfirmSelection(), Is.True);
            start = Time.frameCount;
            started = Time.realtimeSinceStartup;
            while (!shop.CanDrinkServedVessel && HasBarSimulationBudget(start, 3600, started, 30f)) yield return null;
            Assert.That(shop.CanDrinkServedVessel, Is.True);
            Assert.That(GameSessionState.CashBalance, Is.EqualTo(balance - price));
            Assert.That(GameSessionState.HeroCorruptionDose, Is.EqualTo(dose));
            BarDrinkVesselView vessel = shop.HeroServiceVessel;
            Assert.That(vessel.FillProgress, Is.EqualTo(1f));
            if (drinkId == DrinkId.RedWine)
            {
                float gapRatio = (vessel.DrinkRimWorldPosition.y - vessel.LiquidRenderer.bounds.max.y) /
                    vessel.GlassRenderer.bounds.size.y;
                Assert.That(gapRatio, Is.InRange(.04f, .12f),
                    "A full wine bowl must sit near the rim with safe headroom.");
            }
            CaptureBarWorkPose(bar, $"Three sips {drinkId} full", vessel.GlassRenderer.bounds.center);
            var probe = bar.gameObject.AddComponent<WarehouseRefrigeratorPresentationProbe>();
            PlayerAnimatedInteractionController interaction = shop.CounterSeatView.Seat.Controller;
            BarPlayerDrinkReach reach = shop.PlayerDrinkReach;
            Pose counter = new Pose(vessel.transform.position, vessel.transform.rotation);
            try
            {
                for (int sip = 1; sip <= 3; sip++)
                {
                    Camera camera = Camera.main;
                    camera.transform.rotation = Quaternion.LookRotation(
                        vessel.GlassRenderer.bounds.center - camera.transform.position, Vector3.up);
                    shop.RefreshServedDrinkAffordance();
                    Assert.That(shop.IsLookingAtServedVessel, Is.True);
                    Assert.That(station.PromptKey, Is.EqualTo(BarCounterStation.DrinkPromptKey));
                    Assert.That(vessel.IsInteractionHighlighted, Is.True);
                    station.Interact(bar.Player.Interactor);
                    Assert.That(interaction.IsNestedLoopActionActive, Is.True);
                    Assert.That(shop.BeginServedDrink(), Is.False, "Repeated input cannot start another sip during an action.");
                    bool sawRelease = false;
                    start = Time.frameCount;
                    started = Time.realtimeSinceStartup;
                    while ((interaction.IsNestedLoopActionActive || shop.CounterSeatView.IsActionLookLocked ||
                            (sip < 3 ? !shop.CanDrinkServedVessel : shop.IsServing)) &&
                           HasBarSimulationBudget(start, 1800, started, 30f))
                        yield return AtFinalBarPose(probe, () =>
                        {
                            sawRelease |= reach.ReturnContactObserved;
                            if (!reach.IsAttached) return;
                            Assert.That(reach.GripError, Is.LessThan(.02f));
                            Assert.That(reach.LastFootContactError, Is.LessThan(.002f));
                            Assert.That(reach.LastPelvisContactError, Is.LessThan(.001f));
                        });
                    Assert.That(interaction.IsNestedLoopActionActive, Is.False);
                    Assert.That(shop.CounterSeatView.IsActionLookLocked, Is.False);
                    Assert.That(shop.CounterSeatView.IsFirstPerson, Is.True);
                    Assert.That(sawRelease, Is.True);
                    Assert.That(shop.CanDrinkServedVessel, Is.EqualTo(sip < 3));
                    Assert.That(vessel.FillProgress, Is.EqualTo((3f - sip) / 3f).Within(.0001f));
                    Assert.That(Vector3.Distance(vessel.transform.position, counter.position), Is.LessThan(.005f));
                    Assert.That(GameSessionState.CashBalance, Is.EqualTo(balance - price));
                    Assert.That(shop.PaymentNotice.NotificationCount, Is.EqualTo(notifications + 1));
                    Assert.That(GameSessionState.HeroCorruptionDose,
                        Is.EqualTo(dose + DrinkRules.GetIntoxicationGain(drinkId) * sip / 3));
                    Assert.That(GameSessionState.LastAlcoholicDrink, Is.EqualTo(drinkId));
                    Assert.That(GameSessionState.DrinksConsumed, Is.EqualTo(count + (sip == 3 ? 1 : 0)));
                    Assert.That(shop.PurchaseCommitted, Is.EqualTo(sip < 3));
                    Assert.That(BarPromenade.Rendering.CinematicDepthOfField.IsActive, Is.False);
                    CaptureBarWorkPose(bar, $"Three sips {drinkId} remaining {3 - sip}", vessel.GlassRenderer.bounds.center);
                    for (int frame = 0; frame < 15; frame++) yield return null;
                    Assert.That(vessel.FillProgress, Is.EqualTo((3f - sip) / 3f).Within(.0001f),
                        "The next portion waits for a separate interaction.");
                }
            }
            finally { probe.CancelPending(); Object.Destroy(probe); }
        }

        [UnityTest]
        public IEnumerator CounterMenu_EscapeClosesBookBeforePause()
        {
            var input = new InputTestFixture();
            Keyboard keyboard = null;
            BarInteriorRoot bar = null;
            try
            {
                input.Setup();
                keyboard = InputSystem.AddDevice<Keyboard>();
                yield return LoadBar(value => bar = value);
                bar.ArrivalPresentation.Skip();
                BarCounterStation station = bar.CounterStation;
                CounterSeatPlan plan = station.Seat.Plan;
                bar.Player.Motor.Teleport(plan.EntryPose.RootPosition);
                bar.Player.GameObject.transform.rotation = plan.EntryPose.RootRotation;
                Physics.SyncTransforms();
                station.Interact(bar.Player.Interactor);
                float deadline = Time.realtimeSinceStartup + TimeoutSeconds;
                while (!bar.DrinkShop.CanRestPhysicalMenu &&
                       Time.realtimeSinceStartup < deadline) yield return null;
                Assert.That(bar.DrinkShop.CanRestPhysicalMenu, Is.True);
                yield return null;
                yield return null;
                int balance = GameSessionState.CashBalance;
                int drinks = GameSessionState.DrinksConsumed;

                input.Press(keyboard.escapeKey, queueEventOnly: true);
                yield return null;
                input.Release(keyboard.escapeKey, queueEventOnly: true);
                yield return null;

                Assert.That(bar.DrinkShop.MenuState,
                    Is.EqualTo(BarPromenade.Runtime.World.CounterMenuState.Resting));
                Assert.That(station.Seat.IsSeated, Is.True);
                Assert.That(bar.PauseMenu.IsOpen, Is.False,
                    "The menu owns Escape before the gameplay pause can open.");
                Assert.That(BarPromenade.Rendering.CinematicDepthOfField.IsActive, Is.False);
                Assert.That(GameSessionState.CashBalance, Is.EqualTo(balance));
                Assert.That(GameSessionState.DrinksConsumed, Is.EqualTo(drinks));
                Assert.That(bar.DrinkShop.PurchaseCommitted, Is.False);

                input.Press(keyboard.escapeKey, queueEventOnly: true);
                yield return null;
                input.Release(keyboard.escapeKey, queueEventOnly: true);
                Assert.That(bar.PauseMenu.IsOpen, Is.True,
                    "The next Escape must still pause once selection has closed.");
            }
            finally
            {
                if (bar != null && bar.PauseMenu != null) bar.PauseMenu.enabled = false;
                if (keyboard != null && keyboard.added) InputSystem.RemoveDevice(keyboard);
                input.TearDown();
            }
        }

        [UnityTest]
        public IEnumerator VodkaService_ReturnsToSeatedViewAfterEmptyShot()
            => VerifyBottleService(DrinkId.Vodka, BarDrinkVesselKind.ShotGlass,
                verifyCompletionOnly: true);

        private static IEnumerator VerifyHeroDrinkCompletion(BarInteriorRoot bar,
            BarDrinkVesselView vessel)
        {
            BarDrinkShopController shop = bar.DrinkShop;
            BarPlayerDrinkReach reach = shop.PlayerDrinkReach;
            CounterSeatView view = shop.CounterSeatView;
            PlayerAnimatedInteractionController interaction = view.Seat.Controller;
            var probe = bar.gameObject.AddComponent<WarehouseRefrigeratorPresentationProbe>();
            Pose counter = new Pose(vessel.transform.position, vessel.transform.rotation);
            bool sawReturnContact = false;
            bool sawRestoredPose = false;
            float returnError = float.PositiveInfinity;
            int steps = vessel.Kind == BarDrinkVesselKind.Pint || vessel.Kind == BarDrinkVesselKind.WineGlass ? 3 : 1;
            float deadline = Time.realtimeSinceStartup + 20f * steps;
            try
            {
                Assert.That(view.IsActionLookLocked, Is.True);
                while (shop.IsServing && Time.realtimeSinceStartup < deadline)
                {
                    BeginNextTestDrinkSip(bar);
                    yield return AtFinalBarPose(probe, () =>
                    {
                        if (!reach.ReturnContactObserved) return;
                        sawReturnContact = true;
                        returnError = reach.LastReturnContactError;
                        sawRestoredPose |= reach.IsReturnPoseRestored;
                        Assert.That(Vector3.Distance(vessel.transform.position, counter.position),
                            Is.LessThanOrEqualTo(BarPlayerDrinkReach.ReleaseTolerance));
                    });
                }
                yield return AtFinalBarPose(probe, () =>
                {
                    AreaCaptureFixture.CaptureCurrentCamera(Camera.main, SceneIds.BarInterior,
                        "Test vodka return to seated view");
                    Assert.That(shop.IsServing, Is.False,
                        $"phase={shop.Phase} progress={shop.Timeline.PhaseProgress:F4}, " +
                        $"attached={reach.IsAttached}, carry={reach.CarryProgress:F4}, " +
                        $"release={reach.ReturnContactObserved}, restored={reach.IsReturnPoseRestored}, " +
                        $"support={reach.CounterSupportError:F6}, lastReturn={reach.LastReturnContactError:F6}, " +
                        $"wrist={reach.LastSolvedWristTargetError:F6}, grip={reach.GripError:F6}, " +
                        $"nested={interaction.IsNestedLoopActionActive}, lookLocked={view.IsActionLookLocked}");
                    Assert.That(shop.Phase, Is.EqualTo(BarDrinkServicePhase.EmptyOnCounter));
                    Assert.That(interaction.IsNestedLoopActionActive, Is.False);
                    Assert.That(view.IsActionLookLocked, Is.False);
                    Assert.That(view.IsFirstPerson, Is.True, "The normal seated view must remain available.");
                    Assert.That(sawReturnContact && sawRestoredPose, Is.True,
                        "The hand must release at the counter and finish retracting before the action completes.");
                    Assert.That(returnError, Is.LessThanOrEqualTo(BarPlayerDrinkReach.ReleaseTolerance));
                    Assert.That(shop.PurchaseCommitted, Is.False);
                });
            }
            finally { probe.CancelPending(); Object.Destroy(probe); }
        }

        private static bool BeginNextTestDrinkSip(BarInteriorRoot bar)
        {
            BarDrinkShopController shop = bar.DrinkShop;
            if (!shop.CanDrinkServedVessel || shop.CounterSeatView.Seat.Controller.IsNestedLoopActionActive)
                return false;
            Camera camera = Camera.main;
            camera.transform.rotation = Quaternion.LookRotation(
                shop.HeroServiceVessel.GlassRenderer.bounds.center - camera.transform.position, Vector3.up);
            shop.RefreshServedDrinkAffordance();
            Assert.That(shop.BeginServedDrink(), Is.True);
            return true;
        }

        [UnityTest]
        public IEnumerator CounterSeats_SideEntryExitKeepBodyOutsideFurniture()
        {
            BarInteriorRoot bar = null;
            yield return LoadBar(value => bar = value);
            bar.ArrivalPresentation.Skip();
            Assert.That(bar.CounterStations, Has.Count.EqualTo(3));
            var jacket = ((Player3DCharacterPresentation)bar.Player.Visual).Registry.GetComponent<PlayerJacketCloth>();
            Assert.That(jacket.ClothPhysicsEnabled, Is.False, "The jacket uses the global rig-only gameplay presentation.");
            jacket.enabled = false;
            jacket.enabled = true;
            Assert.That(jacket.ClothPhysicsEnabled, Is.False, "Re-enabling the component must keep jacket physics off.");
            Camera camera = Camera.main;
            PlayerCameraFollow follow = camera.GetComponent<PlayerCameraFollow>();
            bool wasFollowing = follow.enabled;
            Vector3 cameraPosition = camera.transform.position;
            Quaternion cameraRotation = camera.transform.rotation;
            float fieldOfView = camera.fieldOfView;
            var finalPose = bar.gameObject.AddComponent<WarehouseRefrigeratorPresentationProbe>();
            var clock = new object();
            var clearance = new CounterSeatSkinClearance(bar);
            try
            {
                follow.enabled = false;
                for (int seatIndex = 0; seatIndex < bar.CounterStations.Count; seatIndex++)
                {
                    BarCounterStation station = bar.CounterStations[seatIndex];
                    CounterSeatPlan plan = station.Seat.Plan;
                    PlayerAnimatedInteractionController interaction = station.Seat.Controller;
                    bar.Player.Motor.Teleport(plan.ApproachWaypoints[0]);
                    bar.Player.GameObject.transform.rotation = plan.EntryPose.RootRotation;
                    Physics.SyncTransforms();
                    Assert.That(interaction.BeginExternalClock(clock), Is.True);
                    station.Interact(bar.Player.Interactor);
                    Assert.That(interaction.IsActive, Is.True);
                    string prefix = "seat-contact-" + (seatIndex + 1);
                    var support = new CounterSeatSupportTrace(plan);
                    clearance.SelectSeat(plan);
                    void StageObserver(bool rear = false)
                    {
                        Vector3 target = plan.InteractionPosition + Vector3.up * .08f;
                        Vector3 side = plan.EntryPose.RootRotation * Vector3.right * (int)plan.AccessSide;
                        Vector3 forward = plan.EntryPose.RootRotation * Vector3.forward;
                        Vector3 offset = rear ? -forward * 1.65f + side * .3f : side * 1.5f - forward * .8f;
                        camera.transform.SetPositionAndRotation(
                            target + offset + Vector3.up * .60f,
                            Quaternion.LookRotation(-offset - Vector3.up * .60f, Vector3.up));
                        camera.fieldOfView = 58f;
                    }
                    void CaptureProgress(string phase, int index)
                    {
                        StageObserver();
                        AreaCaptureFixture.CaptureCurrentCamera(camera, SceneIds.BarInterior,
                            prefix + "-" + phase + "-" + index + "-side");
                        StageObserver(true);
                        AreaCaptureFixture.CaptureCurrentCamera(camera, SceneIds.BarInterior,
                            prefix + "-" + phase + "-" + index + "-rear");
                        StageObserver();
                    }
                    StageObserver();
                    yield return null;

                    int frames = 0;
                    bool sawEnter = false, sawSide = false;
                    int nextShot = 0;
                    float[] shotProgress = { 0f, .18f, .40f, .48f, .58f, .68f, .84f, .98f };
                    while (interaction.Phase != PlayerAnimatedInteractionPhase.Looping && frames++ < 300)
                    {
                        interaction.AdvanceExternal(clock, .05f);
                        yield return AtFinalBarPose(finalPose, () =>
                        {
                            StageObserver();
                            CounterSeatSupportSample contacts = clearance.AssertClear(prefix + " enter " + interaction.PhaseProgress.ToString("F3"));
                            if (interaction.Phase != PlayerAnimatedInteractionPhase.Entering) return;
                            if (!clearance.HasFloorReference)
                            {
                                Assert.That(interaction.PhaseProgress, Is.LessThan(.03f),
                                    "Measure the boot clearance in the neutral handoff, before the side steps.");
                                contacts = clearance.UseStandingFloorReference(contacts);
                            }
                            sawEnter = true;
                            Vector3 pelvis = ((Player3DCharacterPresentation)bar.Player.Visual).Registry.Anchors.Pelvis.position;
                            if (Mathf.Abs(pelvis.x - plan.ActionHipPosition.x) > .38f) sawSide = true;
                            try { support.ObserveEntering(interaction.PhaseProgress, pelvis, contacts); }
                            catch (AssertionException) { CaptureProgress("enter-support-failure", nextShot); throw; }
                            if (nextShot < shotProgress.Length && interaction.PhaseProgress >= shotProgress[nextShot])
                            {
                                CaptureProgress("enter", nextShot);
                                nextShot++;
                            }
                        });
                    }
                    Assert.That(interaction.Phase, Is.EqualTo(PlayerAnimatedInteractionPhase.Looping));
                    Assert.That(sawEnter && sawSide, Is.True,
                        "Entry must visibly pass beside the seat before the first supported hip contact.");
                    yield return AtFinalBarPose(finalPose, () => support.AssertSeated(clearance.AssertClear(prefix + " seated")));
                    float menuDeadline = Time.realtimeSinceStartup + TimeoutSeconds;
                    while (!bar.DrinkShop.CanRestPhysicalMenu &&
                           Time.realtimeSinceStartup < menuDeadline) yield return null;
                    Assert.That(bar.DrinkShop.RestPhysicalMenuAtCounter(), Is.True);
                    Assert.That(station.Seat.RequestExit(), Is.True);
                    StageObserver();
                    yield return null;
                    frames = 0;
                    nextShot = 0;
                    bool sawExit = false, sawExitSide = false;
                    while (interaction.IsActive && frames++ < 300)
                    {
                        interaction.AdvanceExternal(clock, .05f);
                        yield return AtFinalBarPose(finalPose, () =>
                        {
                            StageObserver();
                            CounterSeatSupportSample contacts = clearance.AssertClear(prefix + " exit " + interaction.PhaseProgress.ToString("F3"));
                            if (interaction.Phase != PlayerAnimatedInteractionPhase.Exiting) return;
                            sawExit = true;
                            Vector3 pelvis = ((Player3DCharacterPresentation)bar.Player.Visual).Registry.Anchors.Pelvis.position;
                            try { support.ObserveExiting(interaction.PhaseProgress, contacts); }
                            catch (AssertionException) { CaptureProgress("exit-support-failure", nextShot); throw; }
                            if (Mathf.Abs(pelvis.x - plan.ActionHipPosition.x) > .38f) sawExitSide = true;
                            if (nextShot < shotProgress.Length && interaction.PhaseProgress >= shotProgress[nextShot])
                            {
                                CaptureProgress("exit", nextShot);
                                nextShot++;
                            }
                        });
                    }
                    Assert.That(interaction.IsActive, Is.False);
                    Assert.That(sawExit && sawExitSide, Is.True, "Exit must use the same side passage.");
                    support.AssertFinished();
                    Assert.That(Vector3.Distance(bar.Player.GameObject.transform.position, plan.ExitPose.RootPosition),
                        Is.LessThan(.025f), "The visible exit must finish at the independent grounded dock.");
                    interaction.ReleaseExternalClock(clock);
                    float closeDeadline = Time.realtimeSinceStartup + TimeoutSeconds;
                    while (bar.DrinkShop.IsOpen && Time.realtimeSinceStartup < closeDeadline)
                        yield return null;
                    Assert.That(bar.DrinkShop.IsOpen, Is.False);
                    Assert.That(bar.Player.Motor.InputEnabled, Is.True);
                    Assert.That(bar.Player.PresentationVisibility.IsHidden, Is.False);
                }
            }
            finally
            {
                finalPose.CancelPending(); Object.Destroy(finalPose);
                foreach (BarCounterStation station in bar.CounterStations)
                {
                    station.Seat.Cancel();
                    station.Seat.Controller.ReleaseExternalClock(clock);
                }
                clearance.Dispose();
                camera.transform.SetPositionAndRotation(cameraPosition, cameraRotation);
                camera.fieldOfView = fieldOfView;
                follow.enabled = wasFollowing;
            }
        }

        private struct CounterSeatSupportSample
        {
            internal float HipGap;
            internal bool LeftHip, RightHip;
            internal float LeftSole, RightSole;
            internal Vector3 LeftFoot, RightFoot;
            internal float BraceGap;
            internal bool Hip => HipGap <= .025f;
            internal bool Floor => LeftSole <= .015f || RightSole <= .015f;
            public override string ToString() => $"hipGap={HipGap:F4}, hips={LeftHip}/{RightHip}, soles={LeftSole:F4}/{RightSole:F4}, brace={BraceGap:F4}";
        }

        private sealed class CounterSeatSupportTrace
        {
            private readonly CounterSeatPlan plan;
            private bool touchedHip, sawOneHip, sawTwoHips, sawFloorBeforeHip;
            private bool sawExitFloor, releasedHip;
            private int plantedFoot = -1;
            private Vector3 plantedAt;

            internal CounterSeatSupportTrace(CounterSeatPlan plan) => this.plan = plan;

            internal void ObserveEntering(float progress, Vector3 pelvis, CounterSeatSupportSample sample)
            {
                string label = $"entry {progress:F3}: {sample}";
                Assert.That(sample.Floor || sample.Hip, Is.True,
                    label + ": the body must retain a real floor or seat support; a folded body suspended beside the stool is invalid.");
                if (progress >= .45f && progress <= .85f)
                    Assert.That(sample.BraceGap, Is.LessThanOrEqualTo(.025f),
                        label + ": the supporting palm must touch the actual counter while perching and climbing.");
                if (!touchedHip)
                {
                    sawFloorBeforeHip |= sample.Floor;
                    if (progress >= CounterSeatPlan.SideArrivalProgress) AssertPlantedFoot(sample, label);
                    if (sample.Hip)
                    {
                        touchedHip = true;
                        Vector3 lateral = plan.EntryPose.RootRotation * Vector3.right;
                        Assert.That(Mathf.Abs(Vector3.Dot(pelvis - plan.InteractionPosition, lateral)),
                            Is.GreaterThan(.10f), label + ": first touch must perch one hip at the edge before centring the pelvis.");
                        Assert.That(sample.LeftHip ^ sample.RightHip, Is.True,
                            label + ": first contact must use one clothed hip, with the other still off the seat.");
                        Assert.That(sample.Floor, Is.True,
                            label + ": the supporting boot must remain on the floor at first hip contact.");
                        sawOneHip = true;
                    }
                }
                else Assert.That(sample.Hip, Is.True,
                    label + ": the hip must keep touching the real seat throughout the climb to its centre.");
                sawTwoHips |= touchedHip && sample.LeftHip && sample.RightHip;
            }

            private void AssertPlantedFoot(CounterSeatSupportSample sample, string label)
            {
                int foot = plan.AccessSide == CounterSeatAccessSide.Right ? 1 : 0;
                Vector3 position = foot == 0 ? sample.LeftFoot : sample.RightFoot;
                float height = foot == 0 ? sample.LeftSole : sample.RightSole;
                Assert.That(height, Is.LessThanOrEqualTo(.015f),
                    label + ": the boot opposite the first hip contact must keep its neutral floor clearance.");
                if (plantedFoot < 0) { plantedFoot = foot; plantedAt = position; }
                Assert.That(Vector3.ProjectOnPlane(position - plantedAt, Vector3.up).magnitude,
                    Is.LessThan(.045f), label + ": the loaded boot must stay planted while the hip reaches the seat.");
            }

            internal void AssertSeated(CounterSeatSupportSample sample)
            {
                Assert.That(touchedHip && sawOneHip && sawFloorBeforeHip, Is.True,
                    "Entry must transfer support from the floor to one hip before the completed seated pose.");
                sawTwoHips |= sample.LeftHip && sample.RightHip;
                Assert.That(sample.Hip && sawTwoHips, Is.True,
                    "The completed pose must rest both clothed hips on the actual stool top: " + sample);
            }

            internal void ObserveExiting(float progress, CounterSeatSupportSample sample)
            {
                string label = $"exit {progress:F3}: {sample}";
                Assert.That(sample.Floor || sample.Hip, Is.True,
                    label + ": standing must keep a real seat or floor support.");
                sawExitFloor |= sample.Floor;
                if (!sample.Hip)
                {
                    Assert.That(sawExitFloor, Is.True,
                        label + ": a boot must reach the floor before the hip leaves the seat.");
                    releasedHip = true;
                }
                else Assert.That(releasedHip, Is.False,
                    label + ": the body must not lose seat support then land on it again during standing.");
            }

            internal void AssertFinished() => Assert.That(sawExitFloor && releasedHip, Is.True,
                "The visible exit must transfer its weight from the seat back onto the floor.");
        }

        private sealed class CounterSeatSkinClearance : IDisposable
        {
            private sealed class BodyMesh
            {
                internal Renderer Renderer;
                internal SkinnedMeshRenderer Skin;
                internal Vector3[] StaticVertices;
                internal int[] Triangles;
                internal bool HipCloth;
                internal int Sole = -1;
                internal int Hand = -1;
            }

            private sealed class TopSurface
            {
                internal Vector3 A, B, C;
                internal Vector3 Centre;
            }

            private readonly List<BarDrinkServiceWorldBuilderPlayModeTests.BottleSolid> furniture =
                new List<BarDrinkServiceWorldBuilderPlayModeTests.BottleSolid>();
            private readonly List<BodyMesh> body = new List<BodyMesh>();
            private readonly List<Vector3> vertices = new List<Vector3>();
            private readonly List<BarDrinkServiceWorldBuilderPlayModeTests.BottleSolid> nearby =
                new List<BarDrinkServiceWorldBuilderPlayModeTests.BottleSolid>();
            private readonly Mesh baked = new Mesh();
            private readonly List<TopSurface> stoolTops = new List<TopSurface>();
            private readonly List<TopSurface> seatTop = new List<TopSurface>();
            private readonly List<TopSurface> counterTop = new List<TopSurface>();
            private readonly List<Vector3> clipA = new List<Vector3>(8), clipB = new List<Vector3>(8);
            private float floorTop;
            private Transform pelvis;
            private Vector3 hipRight;
            private int braceHand;
            private float floorReference;
            internal bool HasFloorReference { get; private set; }

            internal CounterSeatSkinClearance(BarInteriorRoot bar)
            {
                var measuredParts = new HashSet<string>(StringComparer.Ordinal);
                foreach (MeshFilter mesh in bar.Room.GetComponentsInChildren<MeshFilter>(true))
                {
                    string name = mesh.name;
                    if (name == "Floor") floorTop = mesh.GetComponent<Renderer>().bounds.max.y;
                    if (!(name.StartsWith("Bar Stool ") || name.StartsWith("Bar Drink Service Stool") ||
                          name == "Counter Top" || name == "Counter Return Top" ||
                          name == "Counter Front Panels" || name == "Counter Return Panels" ||
                          name == "Counter Foot Rail" || name == "Counter Return Foot Rail" ||
                          name == "Bar Counter Return")) continue;
                    BarDrinkServiceWorldBuilderPlayModeTests.ReadSolidMesh(mesh.sharedMesh,
                        out Vector3[] points, out int[] triangles);
                    for (int vertex = 0; vertex < points.Length; vertex++)
                        points[vertex] = mesh.transform.TransformPoint(points[vertex]);
                    int previousCount = furniture.Count;
                    BarDrinkServiceWorldBuilderPlayModeTests.AddClosedPropPieces(furniture, name, points, triangles);
                    Assert.That(furniture.Count, Is.GreaterThan(previousCount), name);
                    measuredParts.Add(name);
                    bool stool = name.StartsWith("Bar Stool ") || name.StartsWith("Bar Drink Service Stool");
                    if (stool || name == "Counter Top")
                    {
                        Bounds bounds = new Bounds(points[0], Vector3.zero);
                        foreach (Vector3 point in points) bounds.Encapsulate(point);
                        for (int index = 0; index < triangles.Length; index += 3)
                        {
                            Vector3 a = points[triangles[index]], b = points[triangles[index + 1]], c = points[triangles[index + 2]];
                            if (Mathf.Abs(a.y - bounds.max.y) > .001f || Mathf.Abs(b.y - bounds.max.y) > .001f ||
                                Mathf.Abs(c.y - bounds.max.y) > .001f || Mathf.Abs(Vector3.Cross(b - a, c - a).normalized.y) < .98f) continue;
                            (stool ? stoolTops : counterTop).Add(new TopSurface { A = a, B = b, C = c, Centre = bounds.center });
                        }
                    }
                }
                var required = new List<string> { "Counter Top", "Counter Return Top", "Counter Front Panels",
                    "Counter Return Panels", "Counter Foot Rail", "Counter Return Foot Rail", "Bar Counter Return",
                    "Bar Drink Service Stool", "Bar Drink Service Stool Legs", "Bar Drink Service Stool Footring" };
                foreach (int index in new[] { 2, 4, 5, 6 })
                {
                    required.Add("Bar Stool " + index);
                    required.Add("Bar Stool " + index + " Leg");
                }
                Assert.That(measuredParts, Is.SupersetOf(required), "All functional furniture must participate.");
                foreach (Renderer renderer in bar.Player.Visual.Renderers)
                {
                    SkinnedMeshRenderer skin = renderer as SkinnedMeshRenderer;
                    Mesh source = skin != null ? skin.sharedMesh : renderer.GetComponent<MeshFilter>()?.sharedMesh;
                    if (source == null || renderer is ParticleSystemRenderer) continue;
                    BarDrinkServiceWorldBuilderPlayModeTests.ReadSolidMesh(source,
                        out Vector3[] points, out int[] triangles);
                    body.Add(new BodyMesh { Renderer = renderer, Skin = skin,
                        StaticVertices = skin == null ? points : null, Triangles = triangles,
                        HipCloth = renderer.name == "CLO_TrousersPelvis" || renderer.name.StartsWith("CLO_TrousersThigh."),
                        Sole = renderer.name == "CLO_BootSole.L" ? 0 : renderer.name == "CLO_BootSole.R" ? 1 : -1,
                        Hand = renderer.name == "GEO_Hand.L" ? 0 : renderer.name == "GEO_Hand.R" ? 1 : -1 });
                }
                Assert.That(body.Count, Is.GreaterThan(10), "Inspect the continuous modular hero and wardrobe.");
                Assert.That(body.Exists(part => part.HipCloth), Is.True, "Measure the visible trousers at the hips.");
                Assert.That(body.FindAll(part => part.Sole >= 0), Has.Count.EqualTo(2), "Measure both authored boot soles.");
                pelvis = ((Player3DCharacterPresentation)bar.Player.Visual).Registry.Anchors.Pelvis;
            }

            internal void SelectSeat(CounterSeatPlan plan)
            {
                seatTop.Clear();
                foreach (TopSurface top in stoolTops)
                    if (Vector3.ProjectOnPlane(top.Centre - plan.InteractionPosition, Vector3.up).sqrMagnitude < .0025f &&
                        Mathf.Abs(top.A.y - plan.InteractionPosition.y) < .01f)
                        seatTop.Add(top);
                Assert.That(seatTop, Is.Not.Empty, "The support probe must use the selected real stool's top triangles.");
                hipRight = plan.EntryPose.RootRotation * Vector3.right;
                braceHand = plan.AccessSide == CounterSeatAccessSide.Right ? 0 : 1;
            }

            internal CounterSeatSupportSample UseStandingFloorReference(CounterSeatSupportSample sample)
            {
                // Preserve the authored upright boot-to-floor clearance; do not
                // confuse that mesh allowance with an extra lift during entry.
                floorReference = Mathf.Min(sample.LeftSole, sample.RightSole);
                Assert.That(floorReference, Is.InRange(-.002f, .06f),
                    "The neutral hero must already stand next to the real floor before measuring support.");
                HasFloorReference = true;
                sample.LeftSole -= floorReference; sample.RightSole -= floorReference;
                return sample;
            }

            internal CounterSeatSupportSample AssertClear(string label)
            {
                var sample = new CounterSeatSupportSample {
                    HipGap = float.PositiveInfinity, LeftSole = float.PositiveInfinity, RightSole = float.PositiveInfinity,
                    BraceGap = float.PositiveInfinity };
                foreach (BodyMesh part in body)
                {
                    Renderer renderer = part.Renderer;
                    if (renderer == null || !renderer.enabled || !renderer.gameObject.activeInHierarchy) continue;
                    vertices.Clear();
                    if (part.Skin != null)
                    {
                        part.Skin.BakeMesh(baked, false);
                        baked.GetVertices(vertices);
                        // BakeMesh(false) already retains FBX scale: restore its
                        // compensated rigid frame without applying the 100x root twice.
                        for (int vertex = 0; vertex < vertices.Count; vertex++)
                            vertices[vertex] = renderer.transform.position + renderer.transform.rotation * vertices[vertex];
                    }
                    else
                        foreach (Vector3 point in part.StaticVertices)
                            vertices.Add(renderer.transform.TransformPoint(point));
                    Assert.That(vertices.Count, Is.GreaterThan(0), renderer.name);
                    Bounds worldBounds = new Bounds(vertices[0], Vector3.zero);
                    foreach (Vector3 vertex in vertices) worldBounds.Encapsulate(vertex);
                    if (part.Sole >= 0)
                    {
                        Vector3 contact = Vector3.zero;
                        int count = 0;
                        foreach (Vector3 vertex in vertices)
                            if (vertex.y <= worldBounds.min.y + .005f) { contact += vertex; count++; }
                        contact /= count;
                        float gap = worldBounds.min.y - floorTop;
                        Assert.That(gap, Is.GreaterThanOrEqualTo(-.002f), label + ": a boot penetrated the actual floor.");
                        if (part.Sole == 0) { sample.LeftSole = gap - floorReference; sample.LeftFoot = contact; }
                        else { sample.RightSole = gap - floorReference; sample.RightFoot = contact; }
                    }
                    nearby.Clear();
                    foreach (BarDrinkServiceWorldBuilderPlayModeTests.BottleSolid solid in furniture)
                        if (solid.Overlaps(worldBounds)) nearby.Add(solid);
                    int[] triangles = part.Triangles;
                    for (int index = 0; index < triangles.Length; index += 3)
                    {
                        if (part.HipCloth)
                            foreach (TopSurface top in seatTop)
                                AccumulateSupportContact(vertices[triangles[index]], vertices[triangles[index + 1]],
                                    vertices[triangles[index + 2]], top, true, ref sample);
                        if (part.Hand == braceHand)
                            foreach (TopSurface top in counterTop)
                                AccumulateSupportContact(vertices[triangles[index]], vertices[triangles[index + 1]],
                                    vertices[triangles[index + 2]], top, false, ref sample);
                        foreach (BarDrinkServiceWorldBuilderPlayModeTests.BottleSolid solid in nearby)
                            if (solid.IntersectsConvexInterior(vertices[triangles[index]],
                                vertices[triangles[index + 1]], vertices[triangles[index + 2]], .002f))
                            {
                                AreaCaptureFixture.CaptureCurrentCamera(Camera.main, SceneIds.BarInterior,
                                    label.Replace(' ', '-') + "-clearance-failure");
                                Assert.Fail($"{label}: visible {renderer.name} intersects {solid.Name} beyond 2 mm, triangle {index / 3}: " +
                                    $"{vertices[triangles[index]]:F5}, {vertices[triangles[index + 1]]:F5}, {vertices[triangles[index + 2]]:F5}.");
                            }
                    }
                }
                return sample;
            }

            private void AccumulateSupportContact(Vector3 a, Vector3 b, Vector3 c, TopSurface top,
                bool hip, ref CounterSeatSupportSample sample)
            {
                // Clip the entire real garment triangle into the actual top triangle's
                // vertical prism. Vertex-only probes miss contact in a broad cloth face.
                clipA.Clear(); clipA.Add(a); clipA.Add(b); clipA.Add(c);
                List<Vector3> input = clipA, output = clipB;
                Vector3 centre = (top.A + top.B + top.C) / 3f;
                for (int edge = 0; edge < 3; edge++)
                {
                    Vector3 start = edge == 0 ? top.A : edge == 1 ? top.B : top.C;
                    Vector3 end = edge == 0 ? top.B : edge == 1 ? top.C : top.A;
                    Vector3 normal = Vector3.Cross(end - start, Vector3.up).normalized;
                    if (Vector3.Dot(normal, centre - start) > 0f) normal = -normal;
                    output.Clear();
                    Vector3 previous = input[input.Count - 1];
                    float previousDistance = Vector3.Dot(normal, previous - start);
                    foreach (Vector3 current in input)
                    {
                        float distance = Vector3.Dot(normal, current - start);
                        if ((distance <= 0f) != (previousDistance <= 0f))
                            output.Add(Vector3.LerpUnclamped(previous, current,
                                previousDistance / (previousDistance - distance)));
                        if (distance <= 0f) output.Add(current);
                        previous = current; previousDistance = distance;
                    }
                    if (output.Count == 0) return;
                    List<Vector3> swap = input; input = output; output = swap;
                }
                foreach (Vector3 point in input)
                {
                    float gap = Mathf.Abs(point.y - top.A.y);
                    if (!hip) { sample.BraceGap = Mathf.Min(sample.BraceGap, gap); continue; }
                    if ((point - pelvis.position).sqrMagnitude > .25f * .25f) continue;
                    sample.HipGap = Mathf.Min(sample.HipGap, gap);
                    if (gap > .025f) continue;
                    float side = Vector3.Dot(point - pelvis.position, hipRight);
                    if (side < -.035f) sample.LeftHip = true;
                    if (side > .035f) sample.RightHip = true;
                }
            }

            public void Dispose() => Object.DestroyImmediate(baked);
        }
    }
}
