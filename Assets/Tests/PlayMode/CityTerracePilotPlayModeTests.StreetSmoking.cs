using System;
using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;

namespace BarPromenade.Tests.PlayMode
{
    public sealed partial class CityTerracePilotPlayModeTests
    {
        [UnityTest, PrebuildSetup(typeof(KioskMenuCaptureSetup)), Timeout(240000)]
        public IEnumerator LiveCity_SmokesWhileWalkingAndDiscardsOnce()
        {
            var input = new InputTestFixture();
            input.Setup();
            var keyboard = InputSystem.AddDevice<Keyboard>();
            keyboard.MakeCurrent();
            var mouse = InputSystem.AddDevice<Mouse>();
            mouse.MakeCurrent();
            var cursorOwner = new object();
            bool previousFocus = GameInput.MovementFocused;
            float previousCaptureStep = Time.captureDeltaTime;
            bool capture = Environment.GetEnvironmentVariable(KioskMenuCaptureSetup.CaptureEnvironment) == "1";
            RidgeKioskMenuController menu = null;
            WorldItemFoundScreen receipt = null;
            try
            {
                GameCursor.Capture(cursorOwner, CursorLockMode.Locked, false, 0);
                yield return LoadProductionCity();
                GameInput.HandleApplicationFocus(true);
                if (!GameSessionState.IsGameTimeRunning) GameSessionState.TryStartGameTimeAt(720);
                var hero = city.Player.Interactor;
                var motor = city.Player.Motor;
                var smoking = hero.GetComponent<PlayerStreetSmokingController>();
                Assert.That(smoking, Is.Not.Null);
                var site = CityKioskSites.ForLayout(city.Layout).Sites.First(x => x.IsRidge);
                Transform kiosk = city.World.RidgeRoot.transform.Find("Ridge Kiosk");
                var station = kiosk.GetComponentInChildren<RidgeKioskStation>();
                receipt = WorldItemFoundScreen.For(hero);
                menu = station.Menu;

                Vector3 store = site.Approach + Vector3.up * PlayerFactory.GroundedRootOffset;
                motor.Teleport(store);
                hero.transform.rotation = Quaternion.LookRotation(-kiosk.forward);
                Physics.SyncTransforms();
                yield return null;
                Assert.That(menu.Open(station, hero), Is.True);
                Assert.That(menu.Select((int)RidgeKioskFocus.Cigarettes), Is.True);
                yield return null; yield return null;
                Assert.That(menu.ConfirmSelection(), Is.True, menu.FeedbackKey);
                yield return WaitForKiosk(() => receipt.IsShowing, "Cigarette purchase did not open a receipt.");
                Assert.That(receipt.Dismiss(), Is.True);
                yield return WaitForKiosk(() => !receipt.IsPresenting, "The shared receipt did not close.");
                menu.Close();
                yield return null;
                int packCount = GameSessionState.GetInventoryItemCount(InventoryItemId.CigarettePack);
                Assert.That(packCount, Is.Positive);
                int packIndex = GameSessionState.InventoryItems.ToList().FindIndex(x => x.ItemId == InventoryItemId.CigarettePack);

                void LightFromInventory()
                {
                    Assert.That(city.Inventory.Open(), Is.True);
                    city.Inventory.SelectItem(packIndex);
                    Assert.That(city.Inventory.SelectedStack.ItemId, Is.EqualTo(InventoryItemId.CigarettePack));
                    Assert.That(city.Inventory.CanUseSelected, Is.True);
                    Assert.That(city.Inventory.UseSelected(), Is.True);
                    Assert.That(city.Inventory.IsOpen, Is.False);
                }

                var follow = city.Camera.GetComponent<PlayerCameraFollow>();
                hero.transform.rotation = Quaternion.LookRotation(kiosk.forward);
                follow.ClearFixedPose();
                yield return null;
                LightFromInventory();
                Time.captureDeltaTime = capture ? .045f : .125f;
                yield return WaitForKiosk(() => smoking.Phase == PlayerStreetSmokingController.SmokingPhase.Lighting,
                    "The pack did not start the outdoor equipment action.");
                Assert.That(GameSessionState.CigarettesInCurrentPack, Is.EqualTo(20));
                yield return WaitForKiosk(() => smoking.IsLit, "The cigarette did not reach ignition.");
                Assert.That(GameSessionState.CigarettesInCurrentPack, Is.EqualTo(19));
                Assert.That(GameSessionState.CaptureCheckpoint().Inventory.OpenPackRemaining, Is.EqualTo(19));
                if (capture) yield return CaptureStreetSmoking("01-light");
                yield return WaitForKiosk(() => smoking.Phase == PlayerStreetSmokingController.SmokingPhase.Carrying,
                    "The lit cigarette did not settle into carry.");

                Assert.That(city.Inventory.Open(), Is.True);
                float beforePause = smoking.BurnRemaining;
                Assert.That(city.Inventory.SelectedEquipmentStatusLabel, Is.EqualTo("Осталось 19 из 20"));
                if (!Application.isBatchMode)
                {
                    yield return WaitForKiosk(() => city.Inventory.View.CigarettePackBadge == "19/20",
                        "The pack did not paint its remaining cigarettes on the inventory tile.");
                    yield return PawnshopMvpPlayModeTests.CheckInventoryScroll(city.Inventory, mouse);
                    city.Inventory.SelectItem(packIndex);
                    if (capture) yield return CaptureStreetSmoking("04-pack-scroll");
                }
                yield return null; yield return null;
                Assert.That(smoking.BurnRemaining, Is.EqualTo(beforePause));
                city.Inventory.Close();
                yield return null; yield return null;

                int firstPuff = smoking.PuffCount;
                input.Press(mouse.leftButton);
                yield return WaitForKiosk(() => smoking.PuffCount > firstPuff, "Holding LMB did not complete a puff.");
                if (capture) yield return CaptureStreetSmoking("02-exhale");
                Time.captureDeltaTime = .125f;
                for (int i = 0; i < 1600 && smoking.BurnRemaining > 3f; i++) yield return null;
                Assert.That(smoking.BurnRemaining, Is.LessThanOrEqualTo(3f));
                Assert.That(smoking.PuffCount, Is.GreaterThan(firstPuff + 1));
                Vector3 stepStart = hero.transform.position;
                input.Press(keyboard.wKey);
                input.Press(keyboard.dKey);
                yield return WaitForKiosk(() => smoking.DiscardCount == 1, "The stub was not discarded automatically.");
                Assert.That(motor.InputEnabled, Is.True);
                Assert.That(Vector3.Distance(hero.transform.position, stepStart), Is.GreaterThan(.1f));
                Assert.That(smoking.LastButt, Is.Not.Null);
                if (capture) yield return CaptureStreetSmoking("03-release");
                input.Release(keyboard.dKey);
                input.Release(keyboard.wKey);
                input.Release(mouse.leftButton);
                yield return WaitForKiosk(() => smoking.LastButtLanded &&
                    smoking.Phase == PlayerStreetSmokingController.SmokingPhase.Idle, "The released stub did not land and finish.");
                Assert.That(GameSessionState.GetInventoryItemCount(InventoryItemId.CigarettePack), Is.EqualTo(packCount));
                Assert.That(GameSessionState.CigarettesInCurrentPack, Is.EqualTo(19));

                motor.Teleport(store);
                hero.transform.rotation = Quaternion.LookRotation(-kiosk.forward);
                Physics.SyncTransforms();
                yield return null;
                LightFromInventory();
                yield return WaitForKiosk(() => smoking.Phase == PlayerStreetSmokingController.SmokingPhase.Carrying,
                    "A second cigarette could not be lit.");
                Assert.That(GameSessionState.CigarettesInCurrentPack, Is.EqualTo(18));
                var seat = city.GetComponentsInChildren<CityBenchSitInteraction>()
                    .Single(x => x.Plan.Id == CityPawnshopDescentPlan.BenchId);
                var rig = ((Player3DCharacterPresentation)city.Player.Visual).Registry;
                Transform heldCigarette = rig.Anchors.RightCigarette.Find("Street Cigarette");
                Assert.That(heldCigarette, Is.Not.Null);
                motor.Teleport(seat.Plan.EntryRootPosition);
                hero.transform.rotation = seat.Plan.EntryRotation;
                Vector3 eye = motor.transform.position + Vector3.up * 1.5f - seat.Plan.ApproachDirection * .15f;
                follow.SetFixedPose(eye, Quaternion.LookRotation(seat.InteractionPosition - eye), 59f);
                Physics.SyncTransforms();
                yield return WaitForKiosk(() => ReferenceEquals(hero.ActiveInteractable, seat), "Bench prompt did not become active.");
                input.Press(keyboard.eKey);
                yield return null;
                input.Release(keyboard.eKey);
                yield return WaitForKiosk(() => seat.IsSeated, "The hero did not sit with his cigarette.");
                Assert.That(heldCigarette.gameObject.activeInHierarchy, Is.True);
                Assert.That(smoking.IsLit && smoking.DiscardCount == 1, Is.True);

                if (capture)
                {
                    Transform root = hero.transform;
                    Vector3 at = rig.Anchors.Chest.position + root.forward * .12f;
                    Vector3 view = at + root.right * .95f + root.forward * 1.15f + Vector3.up * .25f;
                    follow.SetFixedPose(view, Quaternion.LookRotation(at - view), 55f);
                }
                int seatedPuffs = smoking.PuffCount;
                input.Press(mouse.leftButton);
                yield return WaitForKiosk(() => smoking.Phase == PlayerStreetSmokingController.SmokingPhase.Drawing,
                    "A click did not start a seated draw.");
                input.Release(mouse.leftButton);
                float drawStart = Time.time;
                float untilMidDraw = drawStart + 1.4f;
                while (Time.time < untilMidDraw) yield return null;
                Assert.That(smoking.Phase, Is.EqualTo(PlayerStreetSmokingController.SmokingPhase.Drawing));
                Assert.That(Vector3.Distance(rig.Anchors.Pelvis.position, seat.Plan.ActionHipPosition), Is.LessThan(.015f));
                if (capture) yield return CaptureStreetSmoking("05-seated-draw");
                yield return WaitForKiosk(() => smoking.PuffCount > seatedPuffs, "The seated draw did not complete.");
                Assert.That(Time.time - drawStart, Is.GreaterThan(3.5f));
                Assert.That(seat.IsSeated && smoking.DiscardCount == 1, Is.True);

                follow.SetFixedPose(eye, Quaternion.LookRotation(seat.InteractionPosition - eye), 59f);
                yield return WaitForKiosk(() => ReferenceEquals(hero.ActiveInteractable, seat), "There is no stand prompt.");
                input.Press(keyboard.eKey);
                yield return null;
                input.Release(keyboard.eKey);
                yield return WaitForKiosk(() => !seat.OwnsActiveInteraction, "Standing did not finish.");
                Assert.That(heldCigarette.gameObject.activeInHierarchy && smoking.IsLit, Is.True);
                Assert.That(smoking.DiscardCount, Is.EqualTo(1));

                follow.ClearFixedPose();
                motor.Teleport(store);
                hero.transform.rotation = Quaternion.LookRotation(-kiosk.forward);
                Physics.SyncTransforms();
                yield return WaitForKiosk(() => ReferenceEquals(hero.ActiveInteractable, station), "The kiosk entry is not available.");
                input.Press(keyboard.eKey);
                yield return null;
                input.Release(keyboard.eKey);
                yield return WaitForKiosk(() => menu.IsOpen, "The original E did not carry through the early discard.");
                Assert.That(smoking.DiscardCount, Is.EqualTo(2));
                Assert.That(smoking.Phase, Is.EqualTo(PlayerStreetSmokingController.SmokingPhase.Idle));

                menu.Close();
                Assert.That(GameSessionState.TryAddInventoryItem(InventoryItemId.VodkaBottle), Is.True);
                Assert.That(GameSessionState.TrySetInventoryItemEquipped(InventoryItemId.VodkaBottle, true), Is.True);
                var bottle = hero.GetComponent<PlayerVodkaBottleController>();
                yield return WaitForKiosk(() => bottle.Phase == PlayerVodkaBottleController.BottlePhase.Carrying,
                    "The bottle did not finish drawing.");
                int fill = GameSessionState.DrinkRemainingMl(InventoryItemId.VodkaBottle);
                input.Press(keyboard.eKey);
                yield return null;
                input.Release(keyboard.eKey);
                yield return WaitForKiosk(() => menu.IsOpen, "The same E did not open the kiosk after the bottle stow.");
                Assert.That(bottle.OccupiesHand || GameSessionState.IsInventoryItemEquipped(InventoryItemId.VodkaBottle), Is.False);
                Assert.That(GameSessionState.DrinkPreviewRemainingMl(InventoryItemId.VodkaBottle), Is.EqualTo(fill));
                menu.Close();
                yield return null; yield return null;
                Assert.That(bottle.Phase, Is.EqualTo(PlayerVodkaBottleController.BottlePhase.Hidden),
                    "A bottle put away for an interaction must stay in inventory.");
            }
            finally
            {
                Time.captureDeltaTime = previousCaptureStep;
                if (receipt != null && receipt.IsPresenting) receipt.Abandon();
                if (menu != null) menu.Close();
                if (city != null) city.Inventory.Close();
                GameCursor.Release(cursorOwner);
                GameInput.HandleApplicationFocus(previousFocus);
                input.TearDown();
            }
        }

        private static IEnumerator CaptureStreetSmoking(string name)
        {
            string path = Path.GetFullPath(Path.Combine("Captures", "StreetSmoking", name + ".png"));
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            DateTime before = File.Exists(path) ? File.GetLastWriteTimeUtc(path) : DateTime.MinValue;
            ScreenCapture.CaptureScreenshot(path);
            yield return WaitForKiosk(() => File.Exists(path) && File.GetLastWriteTimeUtc(path) > before &&
                new FileInfo(path).Length > 1000, "The Game view did not capture street smoking " + name);
        }
    }
}
