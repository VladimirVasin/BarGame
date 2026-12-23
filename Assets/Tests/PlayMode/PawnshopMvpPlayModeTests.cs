using System;
using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;
using PuzzleAction = BarPromenade.StairwellLabyrinthPuzzleAction;

namespace BarPromenade.Tests.PlayMode
{
    public sealed class PawnshopMvpAssetsSetup : IPrebuildSetup
    {
        public void Setup()
        {
#if UNITY_EDITOR
            Type.GetType("BarPromenade.Editor.PawnshopAssetSetup, BarPromenade.Editor", true)
                .GetMethod("EnsureAssetsReady", Type.EmptyTypes).Invoke(null, null);
            Type.GetType("BarPromenade.Editor.CityBenchAccessStairAssetSetup, BarPromenade.Editor", true)
                .GetMethod("EnsureAssetsReady", Type.EmptyTypes).Invoke(null, null);
            Type.GetType("BarPromenade.Editor.ProjectSceneSetup, BarPromenade.Editor", true)
                .GetMethod("ConfigurePawnshopScene", Type.EmptyTypes).Invoke(null, null);
            if (!Application.isBatchMode && Environment.GetEnvironmentVariable("BAR_PROMENADE_CAPTURE_PAWNSHOP") == "1")
                Type.GetType("BarPromenade.Editor.CityMapArtReferenceExport, BarPromenade.Editor", true)
                    .GetMethod("FocusGameViewForCapture", Type.EmptyTypes).Invoke(null, null);
#endif
        }
    }

    [PrebuildSetup(typeof(PawnshopMvpAssetsSetup))]
    public sealed partial class PawnshopMvpPlayModeTests
    {
        private const float Step = 1f / 30f;
        private const float Timeout = 45f;

        private static IEnumerator TapKey(InputTestFixture input, Keyboard keyboard, Key key)
        {
            input.Press(keyboard[key], queueEventOnly: true);
            yield return null;
            input.Release(keyboard[key], queueEventOnly: true);
            yield return null;
            yield return null;
        }

        [UnityTest]
        public IEnumerator Pawnshop_PistolPurchaseAndCityAim()
        {
            var input = new InputTestFixture();
            input.Setup();
            var keyboard = InputSystem.AddDevice<Keyboard>();
            var mouse = InputSystem.AddDevice<Mouse>();
            IEnumerator Tap(Key key) => TapKey(input, keyboard, key);
            bool capture = !Application.isBatchMode && Environment.GetEnvironmentVariable("BAR_PROMENADE_CAPTURE_PAWNSHOP") == "1";
            var previousSession = GameSessionState.CaptureCheckpoint();
            bool previousFocus = GameInput.MovementFocused;
            float previousStep = Time.captureDeltaTime;
            PawnshopInteriorRoot shop = null;
            const InventoryItemId item = InventoryItemId.CombatPistol;
            try
            {
                GameSessionState.BeginNewGame();
                GameInput.HandleApplicationFocus(true);
                GameCursor.Capture(input, CursorLockMode.Locked, false, 0);
                Time.captureDeltaTime = Step;
                yield return SceneManager.LoadSceneAsync(SceneIds.PawnshopInterior, LoadSceneMode.Single);
                shop = Object.FindAnyObjectByType<PawnshopInteriorRoot>();
                Assert.That(shop && shop.IsInitialized, Is.True);
                var player = shop.Player;
                var screen = WorldItemFoundScreen.For(player.Interactor);
                var trade = shop.Trade;
                var offer = GameSessionState.PawnshopPurchaseOffers.Single(row => row.Item == item);
                Assert.That(offer.Price, Is.EqualTo(999));
                var fresh = GameSessionState.CaptureCheckpoint();
                Assert.That(GameSessionState.TryBuyPawnshopItem(GameSessionState.PawnshopPurchaseOffers[0]), Is.True);
                Assert.That(GameSessionState.TryBuyPawnshopItem(offer), Is.False);
                Assert.That(GameSessionState.HasInventoryItem(item), Is.False);
                GameSessionState.RestoreCheckpoint(fresh);

                player.Motor.Teleport(shop.Layout.TradePosition + new Vector3(0f, PlayerFactory.GroundedRootOffset, -.48f));
                yield return AimAt(player, shop.CameraFollow, trade.InteractionPosition);
                yield return Tap(Key.E);
                yield return Tap(Key.E);
                yield return Tap(Key.DownArrow);
                yield return Tap(Key.DownArrow);
                Assert.That(trade.SelectedBranch, Is.EqualTo(PawnshopTradeBranch.Buy));
                if (capture) yield return CaptureGameView("pistol-list");
                yield return Tap(Key.E);
                yield return WaitFor(() => screen.IsShowing, "Missing pistol quote.", 8f);
                Assert.That(screen.ActiveItemId, Is.EqualTo(item));
                Assert.That(screen.ActionLabel, Is.EqualTo("Купить за $999"));
                if (capture)
                {
#if UNITY_EDITOR
                    yield return null;
                    yield return WaitFor(() => !UnityEditor.ShaderUtil.anythingCompiling,
                        "The item backdrop was still compiling.", 15f);
#endif
                    yield return CaptureGameView("pistol-quote");
                }
                yield return Tap(Key.Escape);
                yield return WaitFor(() => !screen.IsPresenting, "Quote cancellation stuck.", 8f);
                Assert.That(GameSessionState.CashBalance, Is.EqualTo(999));
                Assert.That(GameSessionState.HasInventoryItem(item), Is.False);
                yield return null; yield return null;
                yield return Tap(Key.E);
                yield return WaitFor(() => screen.IsShowing, "Missing second quote.", 8f);
                yield return Tap(Key.E);
                Assert.That(screen.ActionKey, Is.EqualTo(WorldItemFoundScreen.CloseActionKey));
                yield return Tap(Key.E);
                yield return WaitFor(() => !screen.IsPresenting, "Receipt stuck.", 8f);
                Assert.That(GameSessionState.CashBalance, Is.Zero);
                Assert.That(GameSessionState.GetInventoryItemCount(item), Is.EqualTo(1));
                Assert.That(GameSessionState.PawnshopPurchaseBlocker(offer), Is.EqualTo("pawnshop.trade.sold_out"));
                Assert.That(GameSessionState.TryBuyPawnshopItem(offer), Is.False);
                Assert.That(GameSessionState.IsInventoryItemEquipped(item), Is.False);
                trade.Close();
                shop.CameraFollow.ClearFixedPose();
                player.Motor.Teleport(shop.Layout.PlayerSpawn + Vector3.forward);
                yield return null;
                var inventory = shop.Inventory;
                Assert.That(inventory.Open(), Is.True);
                Assert.That(inventory.SelectItem(GameSessionState.InventoryItems.ToList().FindIndex(row => row.ItemId == item)), Is.True);
                Assert.That(inventory.UseSelected() && inventory.Close(), Is.True);
                var combat = player.GameObject.GetComponent<PlayerCrowbarCombatController>();
                yield return WaitFor(() => combat.Actor && combat.Actor.HasWeaponInHand && !combat.Actor.IsSwitchingWeapon,
                    "Inventory draw did not finish.", 8f);
                Assert.That(combat.Actor.LoadoutSelection, Is.EqualTo(CombatLoadoutSelection.PistolOnly));
                Assert.That(combat.Actor.CarriedWeapon(CombatWeaponId.Crowbar), Is.Null);
                yield return Tap(Key.Digit2);
                Assert.That(GameSessionState.IsInventoryItemEquipped(item), Is.True);
                var pistol = combat.Actor.CarriedFirearm(CombatWeaponId.Pistol);
                int rounds = pistol.Rounds;
                yield return CheckCityAim(input, mouse, combat, shop.CameraFollow, pistol, capture ? "pistol-aim" : null);
                Assert.That(GameSessionState.IsInventoryItemEquipped(item), Is.False);
                yield return Tap(Key.Digit1);
                yield return WaitFor(() => combat.Actor.HasWeaponInHand && !combat.Actor.IsSwitchingWeapon, "Shortcut draw stuck.", 8f);
                Assert.That(PlayerCrowbarCombatController.AllowsWorldPistolShots(SceneIds.City, true), Is.False);
                Assert.That(PlayerCrowbarCombatController.AllowsWorldPistolShots(SceneIds.StairwellInterior, false), Is.False);
                Assert.That(PlayerCrowbarCombatController.AllowsWorldPistolShots(SceneIds.StairwellInterior, true), Is.True);

                GameSessionState.CommitHomeSleepAppearance();
                var puzzles = GameSessionState.StairwellLabyrinthPuzzles;
                foreach (var action in new[] { PuzzleAction.Roll0, PuzzleAction.Roll0, PuzzleAction.Roll1,
                    PuzzleAction.Roll2, PuzzleAction.Roll2, PuzzleAction.ClothBolt, PuzzleAction.ShutterStop, PuzzleAction.CarriageSend })
                    Assert.That(puzzles.TryApply(action), Is.True);
                yield return SceneManager.LoadSceneAsync(SceneIds.StairwellInterior, LoadSceneMode.Single);
                var stairs = Object.FindAnyObjectByType<StairwellInteriorRoot>();
                yield return WaitFor(() => stairs && stairs.IsInitialized, "Labyrinth did not initialize.");
                Assert.That(stairs.LabyrinthPuzzles.PistolPickup, Is.Null);
                Assert.That(puzzles.CanPassGate(3), Is.False);
                combat = stairs.Player.GameObject.GetComponent<PlayerCrowbarCombatController>();
                yield return WaitFor(() => combat.Actor && combat.Actor.HasWeaponInHand && !combat.Actor.IsSwitchingWeapon,
                    "Travel lost the equipped pistol.", 8f);
                var actor = combat.Actor;
                pistol = actor.CarriedFirearm(CombatWeaponId.Pistol);
                Assert.That(pistol.Rounds, Is.EqualTo(rounds));
                Assert.That(GameSessionState.TryCollectWorldItem(StairwellLabyrinthPuzzles.CrowbarSourceId, InventoryItemId.CombatCrowbar), Is.True);
                yield return WaitFor(() => actor.CarriedWeapon(CombatWeaponId.Crowbar) != null, "Later crowbar was lost.", 8f);
                Assert.That(combat.Actor, Is.SameAs(actor));
                Assert.That(actor.CarriedFirearm(CombatWeaponId.Pistol), Is.SameAs(pistol));
                foreach (var action in new[] { PuzzleAction.Bird0, PuzzleAction.Bird0, PuzzleAction.Bird1,
                    PuzzleAction.Bird2, PuzzleAction.Bird2, PuzzleAction.BirdLift })
                    Assert.That(puzzles.TryApply(action), Is.True);
                Assert.That(puzzles.CanPassGate(3), Is.True);
                Assert.That(GameSessionState.GetInventoryItemCount(item), Is.EqualTo(1));
            }
            finally
            {
                if (shop)
                {
                    shop.Inventory.Close();
                    shop.Trade.Close();
                    shop.CameraFollow.ClearFixedPose();
                }
                GameSessionState.RestoreCheckpoint(previousSession);
                GameCursor.Release(input);
                Time.captureDeltaTime = previousStep;
                GameInput.HandleApplicationFocus(previousFocus);
                input.TearDown();
            }
        }

        private static IEnumerator CheckCityAim(InputTestFixture input, Mouse mouse, PlayerCrowbarCombatController combat, PlayerCameraFollow follow,
            IFirearmState pistol, string capture, bool misfire = false)
        {
            input.Press(mouse.rightButton, queueEventOnly: true);
            yield return WaitFor(() => follow.FreeAimActive && pistol.CanFire, "Shoulder aim did not settle.", 8f);
            int rounds = pistol.Rounds, sequence = pistol.ShotSequence;
            var choice = combat.PistolChoice;
            Assert.That(choice, Is.Not.Null);
            bool frames = Environment.GetEnvironmentVariable("BAR_PROMENADE_CAPTURE_PISTOL_CHOICE") == "1";
            var hands = combat.Actor.Weapon.GetComponentInParent<NpcHandPose>();
            void CheckGrip()
            {
                Assert.That(hands.GetGripKind(false), Is.EqualTo(NpcHandGripKind.Pistol));
                Assert.That(hands.RightGripWeight, Is.EqualTo(1f));
                Assert.That(Vector3.Distance(hands.CylinderCentre(false), combat.Actor.Weapon.transform.position),
                    Is.LessThan(.002f), "Right palm lost the pistol handle.");
                foreach (var part in hands.Hands.Single(h => !h.IsLeft).Renderers)
                {
                    var mesh = part.sharedMesh;
                    int shape = CharacterJointDeformation.FindShape(mesh, "PistolGrip");
                    Assert.That(shape, Is.GreaterThanOrEqualTo(0), part.name);
                    Assert.That(part.GetBlendShapeWeight(shape), Is.EqualTo(100f).Within(.01f), part.name);
                }
            }
            CheckGrip();
            if (capture != null || frames) yield return CaptureGameView(capture ?? "choice-aim");
            input.Press(mouse.leftButton, queueEventOnly: true);
            yield return WaitFor(() => choice.Active, "Purchased pistol ignored an aimed click.", 2f);
            var probe = combat.gameObject.AddComponent<WatchLateCapture>();
            IEnumerator CapturePose(string shot)
            {
                if (!Application.isBatchMode) yield return CaptureGameView(shot);
                else
                {
                    // Camera.Render is synchronous in the batch capture path.
                    probe.Pending = () => CaptureGameView(shot).MoveNext();
                    yield return WaitFor(() => probe.Pending == null, "Missing late frame for " + shot);
                }
            }
            if (frames)
            {
                yield return WaitFor(() => choice.Elapsed >= 1.42f, "Reach stalled.");
                yield return CapturePose("choice-entry");
            }
            yield return WaitFor(() => choice.Choosing, "Choice did not open.");
            yield return null;
            Assert.That(pistol.AimRequested || follow.FreeAimActive, Is.False);
            Assert.That(combat.GetComponent<PlayerMotor>().InputEnabled, Is.False);
            Assert.That(choice.Choosing, Is.True, "Held aim selected an answer.");
            Assert.That(combat.GetComponentInChildren<Player3DCharacterPresentation>().HasSpeechFace, Is.True);
            Assert.That(follow.PresentationSuspended, Is.True);
            Assert.That(choice.Isolation, Is.EqualTo(1f));
            Assert.That(choice.Muffle, Is.EqualTo(1f));
            Assert.That(GameAudioMixer.Mixer.GetFloat(HomeToiletUnderwaterEffect.CutoffParameter, out float muffled), Is.True);
            Assert.That(muffled, Is.LessThanOrEqualTo(421f));
            CheckGrip();
            if (frames) yield return CapturePose("choice-hold");
            var mouth = combat.GetComponentInChildren<Player3DAssetRegistry>().Anchors.Mouth;
            // The coroutine resumes after the additive pose is unwound. Measure
            // the reacquired palm and the lens together in the completed pose.
            float contact = float.PositiveInfinity;
            Vector3 face = default;
            probe.Pending = () =>
            {
                contact = Vector3.Distance(combat.Actor.PistolMuzzle.position, choice.Temple);
                face = follow.Camera.WorldToViewportPoint(mouth.position);
            };
            yield return WaitFor(() => probe.Pending == null, "Missing late pistol pose.");
            Assert.That(contact, Is.LessThan(.015f));
            Assert.That(face.z, Is.Positive);
            Assert.That(face.x, Is.InRange(.35f, .65f));
            Assert.That(face.y, Is.InRange(.2f, .58f));
            // Both mouse buttons share a byte. Two queued bit deltas would each preserve the
            // other button's old value and leave the initiating left click depressed.
            InputSystem.QueueStateEvent(mouse, new MouseState());
            yield return null;
            yield return null;
            Assert.That(choice.Choice, Is.Zero);
            Assert.That(choice.PulseBpm, Is.EqualTo(78));
            float wideLens = follow.Camera.fieldOfView;
            if (misfire)
            {
                InputSystem.QueueStateEvent(mouse, new MouseState { delta = new Vector2(0f, 180f), buttons = 1 });
                yield return WaitFor(() => choice.Choice <= -.60f, "No left hold.");
                Assert.That(choice.HeightOffset, Is.InRange(.01f, .0121f));
                float amount = choice.Choice, time = choice.Elapsed;
                float lens = follow.Camera.fieldOfView, bpm = choice.PulseBpm;
                Assert.That(bpm, Is.GreaterThan(110f));
                Assert.That(lens, Is.LessThan(wideLens));
                input.Release(mouse.leftButton, queueEventOnly: true);
                yield return WaitFor(() => choice.Elapsed >= time + .88f, "Release stopped simulation.");
                Assert.That(choice.Choice, Is.EqualTo(amount + (choice.Elapsed - time) / 6f).Within(.012f));
                Assert.That(choice.PulseBpm, Is.LessThan(bpm));
                Assert.That(follow.Camera.fieldOfView, Is.GreaterThan(lens));
                if (frames) yield return CapturePose("choice-ease");
                input.Press(mouse.leftButton, queueEventOnly: true);
                yield return WaitFor(() => choice.Choice <= -.59f, "Left hold failed to resume.");
                if (frames) yield return CapturePose("choice-fear");
                input.Press(mouse.rightButton, queueEventOnly: true);
                amount = choice.Choice;
                yield return null;
                yield return null;
                Assert.That(choice.Choice, Is.GreaterThan(amount), "Two buttons must release tension.");
                InputSystem.QueueStateEvent(mouse, new MouseState { buttons = 1 });
            }
            else
            {
                input.Press(mouse.leftButton, queueEventOnly: true);
                yield return WaitFor(() => choice.Choice <= -.16f, "No partial left hold.");
                InputSystem.QueueStateEvent(mouse, new MouseState { buttons = 2 });
                yield return null;
                yield return null;
                Assert.That(choice.Choice, Is.Negative, "Changing answers must first unwind.");
                yield return WaitFor(() => choice.Choice >= 0, "No neutral sample between answers.");
                Assert.That(choice.Choice, Is.Zero);
            }
            float remaining = 3 * (1 - Mathf.Abs(choice.Choice));
            float resume = choice.Elapsed;
            yield return WaitFor(() => Mathf.Abs(choice.Choice) >= .89f, "Progress stalled.");
            Assert.That(choice.Choosing, Is.True);
            if (frames) yield return CapturePose(misfire ? "choice-brace" : "choice-resolve");
            yield return WaitFor(() => choice.Exiting, "Hold failed to commit.");
            float start = choice.Elapsed;
            Assert.That(start - resume, Is.EqualTo(remaining).Within(2 * Step));
            Assert.That(choice.Misfire, Is.EqualTo(misfire));
            Assert.That(choice.PulseBpm, Is.EqualTo(misfire ? 138 : 116).Within(.1f));
            if (frames)
            {
                yield return WaitFor(() => choice.Elapsed >= start + .79f, "Exit stalled.");
                yield return CapturePose(misfire ? "choice-still" : "choice-sigh");
                if (misfire)
                {
                    yield return WaitFor(() => choice.Elapsed >= start + 2.5f, "No recovery breath.");
                    yield return CapturePose("choice-gasp");
                }
            }
            yield return WaitFor(() => choice.Elapsed >= start + (misfire ? 4.8f : 3.42f), "No inspection.");
            CheckGrip();
            Assert.That(choice.PulseBpm, Is.LessThan(misfire ? 138 : 116));
            if (frames)
            {
                yield return CapturePose(misfire ? "choice-stare" : "choice-look");
                if (misfire)
                {
                    yield return WaitFor(() => choice.Elapsed >= start + 6.55f, "No face wipe.");
                    yield return CapturePose("choice-wipe");
                }
            }
            yield return WaitFor(() => choice.Elapsed >= start + (misfire ? 8f : 5.1f), "Street sound never returned.");
            Assert.That(choice.Muffle, Is.LessThan(choice.Isolation));
            if (frames) yield return CapturePose(misfire ? "choice-recover" : "choice-street");
            Object.Destroy(probe);
            yield return WaitFor(() => !choice.Active, "Pistol choice did not release input.");
            Assert.That(choice.Isolation, Is.Zero);
            Assert.That(GameAudioMixer.Mixer.GetFloat(HomeToiletUnderwaterEffect.CutoffParameter, out float clear), Is.True);
            Assert.That(clear, Is.GreaterThan(muffled));
            yield return null;
            Assert.That(combat.Actor.HasWeaponInHand || combat.Actor.IsSwitchingWeapon, Is.False);
            Assert.That(hands.GetGripKind(false), Is.Not.EqualTo(NpcHandGripKind.Pistol));
            Assert.That(follow.FreeAimActive || follow.PresentationSuspended, Is.False);
            Assert.That(combat.GetComponent<PlayerMotor>().InputEnabled, Is.True);
            Assert.That(combat.GetComponentInChildren<Player3DCharacterPresentation>().HasSpeechFace, Is.False);
            Assert.That(pistol.Rounds, Is.EqualTo(rounds));
            Assert.That(pistol.ShotSequence, Is.EqualTo(sequence));
            input.Release(misfire ? mouse.leftButton : mouse.rightButton, queueEventOnly: true);
            yield return null;
            yield return null;
        }

        [UnityTest]
        public IEnumerator Pawnshop_PistolStreetReturn()
        {
            var input = new InputTestFixture();
            input.Setup();
            var keyboard = InputSystem.AddDevice<Keyboard>();
            var mouse = InputSystem.AddDevice<Mouse>();
            var previousSession = GameSessionState.CaptureCheckpoint();
            bool previousFocus = GameInput.MovementFocused;
            float previousStep = Time.captureDeltaTime;
            try
            {
                GameSessionState.BeginNewGame();
                GameInput.HandleApplicationFocus(true);
                GameCursor.Capture(input, CursorLockMode.Locked, false, 0);
                Time.captureDeltaTime = Step;
                yield return SceneManager.LoadSceneAsync(SceneIds.PawnshopInterior, LoadSceneMode.Single);
                var shop = Object.FindAnyObjectByType<PawnshopInteriorRoot>();
                var offer = GameSessionState.PawnshopPurchaseOffers.Single(row => row.Item == InventoryItemId.CombatPistol);
                Assert.That(GameSessionState.TryBuyPawnshopItem(offer), Is.True);
                yield return WalkTo(shop.Player, shop.Exit.GetComponent<PlayerDoorActionTarget>().Plan.EntryRootPosition);
                yield return AimAt(shop.Player, shop.CameraFollow, shop.Exit.InteractionPosition);
                Assert.That(shop.Player.Interactor.ActiveInteractable, Is.SameAs(shop.Exit));
                yield return TapKey(input, keyboard, Key.E);
                CityGameRoot city = null;
                yield return WaitFor(() => SceneManager.GetActiveScene().name == SceneIds.City &&
                    (city = Object.FindAnyObjectByType<CityGameRoot>()) && city.IsInitialized && !SceneTransitionService.IsTransitioning,
                    "The pawnshop exit did not return to the street.");
                Assert.That(GameSessionState.CashBalance, Is.Zero);
                Assert.That(GameSessionState.GetInventoryItemCount(offer.Item), Is.EqualTo(1));
                var combat = city.Player.GameObject.GetComponent<PlayerCrowbarCombatController>();
                yield return WaitFor(() => combat.Actor != null, "The street did not restore the purchase.", 8f);
                yield return TapKey(input, keyboard, Key.Digit1);
                yield return WaitFor(() => combat.Actor.HasWeaponInHand && !combat.Actor.IsSwitchingWeapon, "City draw stuck.", 8f);
                bool capture = !Application.isBatchMode && Environment.GetEnvironmentVariable("BAR_PROMENADE_CAPTURE_PAWNSHOP") == "1";
                var follow = city.Camera.GetComponent<PlayerCameraFollow>();
                var pistol = combat.Actor.CarriedFirearm(CombatWeaponId.Pistol);
                yield return CheckCityAim(input, mouse, combat, follow, pistol, capture ? "pistol-street" : null, misfire: true);
                yield return TapKey(input, keyboard, Key.Digit1);
                yield return WaitFor(() => combat.Actor.HasWeaponInHand && !combat.Actor.IsSwitchingWeapon,
                    "Could not draw again after the misfire.", 8f);
                yield return CheckCityAim(input, mouse, combat, follow, pistol, null);
            }
            finally
            {
                GameSessionState.RestoreCheckpoint(previousSession);
                GameCursor.Release(input);
                Time.captureDeltaTime = previousStep;
                GameInput.HandleApplicationFocus(previousFocus);
                input.TearDown();
            }
        }

        [UnityTest]
        public IEnumerator Pawnshop_PurchasesAndInventoryScroll()
        {
            var input = new InputTestFixture();
            input.Setup();
            Keyboard keyboard = InputSystem.AddDevice<Keyboard>();
            keyboard.MakeCurrent();
            var mouse = InputSystem.AddDevice<Mouse>();
            mouse.MakeCurrent();
            bool capture = !Application.isBatchMode && Environment.GetEnvironmentVariable("BAR_PROMENADE_CAPTURE_PAWNSHOP") == "1";
            bool previousFocus = GameInput.MovementFocused;
            var previousSession = GameSessionState.CaptureCheckpoint();
            PawnshopInteriorRoot interior = null;

            IEnumerator Tap(Key key) => TapKey(input, keyboard, key);

            try
            {
                GameInput.HandleApplicationFocus(true);
                GameSessionState.BeginNewGame();
                yield return SceneManager.LoadSceneAsync(SceneIds.PawnshopInterior, LoadSceneMode.Single);
                yield return WaitFor(() => (interior = Object.FindAnyObjectByType<PawnshopInteriorRoot>()) && interior.IsInitialized,
                    "The pawnshop was not ready.");
                var player = interior.Player;
                var trade = interior.Trade;
                const InventoryItemId item = InventoryItemId.CassettePlayer;
                const InventoryItemId flashlight = InventoryItemId.ChestFlashlight;
                const int cassettePrice = 24, flashlightPrice = 18;
                var screen = WorldItemFoundScreen.For(player.Interactor);
                int cash = GameSessionState.CashBalance;
                player.Motor.Teleport(interior.Layout.TradePosition + new Vector3(0f, PlayerFactory.GroundedRootOffset, -.48f));
                yield return AimAt(player, interior.CameraFollow, trade.InteractionPosition);
                Assert.That(player.Interactor.ActiveInteractable, Is.SameAs(trade));

                yield return Tap(Key.E);
                Assert.That(trade.IsOpen && !screen.IsPresenting, Is.True);
                yield return Tap(Key.E);
                Assert.That(trade.SelectedBranch, Is.EqualTo(PawnshopTradeBranch.Buy));
                if (capture) yield return CaptureGameView("purchase-list");
                yield return Tap(Key.E);
                yield return WaitFor(() => screen.IsShowing, "The purchase quote did not show the item.");
                Assert.That(player.PresentationVisibility.RenderersHidden, Is.True,
                    "The third-person hero must not occlude the held model.");
                Assert.That(screen.ActiveItemId, Is.EqualTo(item));
                Assert.That(screen.ActionLabel, Is.EqualTo("Купить за $" + cassettePrice));
                Assert.That(GameSessionState.CashBalance, Is.EqualTo(cash));
                Assert.That(GameSessionState.GetInventoryItemCount(item), Is.Zero);
                if (capture) yield return CaptureGameView("cassette-player-quote");
                yield return Tap(Key.Escape);
                yield return WaitFor(() => !screen.IsPresenting, "Cancelling the quote left the screen open.");
                Assert.That(trade.IsOpen && trade.SelectedBranch == PawnshopTradeBranch.Buy, Is.True);
                Assert.That(player.PresentationVisibility.RenderersHidden, Is.False);
                Assert.That(GameSessionState.CashBalance, Is.EqualTo(cash));
                Assert.That(GameSessionState.GetInventoryItemCount(item), Is.Zero);
                yield return null; yield return null;

                Assert.That(GameSessionState.TryAddInventoryItem(item), Is.True);
                yield return Tap(Key.E);
                Assert.That(screen.IsPresenting, Is.False);
                Assert.That(trade.FeedbackKey, Is.EqualTo("pawnshop.trade.already_owned"));
                Assert.That(GameSessionState.CashBalance, Is.EqualTo(cash));
                Assert.That(GameSessionState.TryRemoveInventoryItem(item), Is.True);

                yield return Tap(Key.E);
                yield return WaitFor(() => screen.IsShowing, "The purchase quote did not reopen.");
                yield return Tap(Key.E);
                Assert.That(screen.IsShowing && screen.ActionKey == WorldItemFoundScreen.CloseActionKey, Is.True);
                Assert.That(screen.FeedbackKey, Is.EqualTo(SupermarketShelfShopController.ReceivedFeedbackKey));
                Assert.That(GameSessionState.CashBalance, Is.EqualTo(cash - cassettePrice));
                Assert.That(GameSessionState.GetInventoryItemCount(item), Is.EqualTo(1));
                if (capture) yield return CaptureGameView("cassette-player-receipt");
                yield return Tap(Key.E);
                yield return WaitFor(() => !screen.IsPresenting, "Closing the receipt left the screen open.");
                Assert.That(trade.IsOpen && BarMinigameModalLock.IsAnyLocked, Is.True);
                Assert.That(player.PresentationVisibility.RenderersHidden, Is.False);
                yield return null; yield return null;
                yield return Tap(Key.E);
                Assert.That(trade.FeedbackKey, Is.EqualTo("pawnshop.trade.sold_out"));
                Assert.That(screen.IsPresenting, Is.False);
                Assert.That(GameSessionState.GetInventoryItemCount(item), Is.EqualTo(1));
                Assert.That(GameSessionState.CashBalance, Is.EqualTo(cash - cassettePrice));

                yield return Tap(Key.DownArrow);
                yield return Tap(Key.E);
                yield return WaitFor(() => screen.IsShowing, "The flashlight quote did not show the item.");
                Assert.That(screen.ActiveItemId, Is.EqualTo(flashlight));
                Assert.That(screen.ActionLabel, Is.EqualTo("Купить за $" + flashlightPrice));
                if (capture)
                {
#if UNITY_EDITOR
                    yield return WaitFor(() => !UnityEditor.ShaderUtil.anythingCompiling,
                        "The flashlight shade was still compiling for the capture.", 15f);
#endif
                    yield return CaptureGameView("flashlight-quote");
                }
                yield return Tap(Key.E);
                Assert.That(screen.ActionKey, Is.EqualTo(WorldItemFoundScreen.CloseActionKey));
                Assert.That(GameSessionState.GetInventoryItemCount(flashlight), Is.EqualTo(1));
                Assert.That(GameSessionState.CashBalance, Is.EqualTo(cash - cassettePrice - flashlightPrice));
                yield return Tap(Key.E);
                yield return WaitFor(() => !screen.IsPresenting, "Closing the flashlight receipt left the screen open.");
                yield return null; yield return null;
                yield return Tap(Key.E);
                Assert.That(trade.FeedbackKey, Is.EqualTo("pawnshop.trade.sold_out"));
                Assert.That(GameSessionState.GetInventoryItemCount(flashlight), Is.EqualTo(1));
                Assert.That(GameSessionState.CashBalance, Is.EqualTo(cash - cassettePrice - flashlightPrice));

                yield return Tap(Key.Escape);
                yield return Tap(Key.Escape);
                Assert.That(BarMinigameModalLock.IsAnyLocked, Is.False);
                Assert.That(player.Interactor.InputEnabled && player.Motor.InputEnabled, Is.True);
                Assert.That(trade.transform.Find("Inventory Preview Cassette Player"), Is.Null);
                Assert.That(interior.Inventory.Open(), Is.True);
                int index = GameSessionState.InventoryItems.ToList().FindIndex(stack => stack.ItemId == item);
                Assert.That(index, Is.GreaterThanOrEqualTo(0));
                if (interior.Inventory.SelectedItemIndex != index) Assert.That(interior.Inventory.SelectItem(index), Is.True);
                Assert.That(interior.Inventory.HasSelectedUseAction, Is.False);
                if (capture) yield return CaptureGameView("cassette-player-inventory");
                int lightIndex = GameSessionState.InventoryItems.ToList().FindIndex(stack => stack.ItemId == flashlight);
                Assert.That(interior.Inventory.SelectItem(lightIndex), Is.True);
                Assert.That(interior.Inventory.CanUseSelected && interior.Inventory.SelectedIsEquippable, Is.True);

                if (!Application.isBatchMode)
                    yield return CheckInventoryScroll(interior.Inventory, mouse);
            }
            finally
            {
                if (interior)
                {
                    interior.Inventory.Close();
                    interior.Trade.Close();
                    interior.CameraFollow.ClearFixedPose();
                }
                GameSessionState.RestoreCheckpoint(previousSession);
                GameInput.HandleApplicationFocus(previousFocus);
                input.TearDown();
            }
        }

        internal static IEnumerator CheckInventoryScroll(InventoryController inventory, Mouse mouse)
        {
            var extraItems = new[] { InventoryItemId.FoldingScrewdriver, InventoryItemId.Caliper,
                InventoryItemId.PocketRadio, InventoryItemId.MechanicalWatch, InventoryItemId.SilverRing,
                InventoryItemId.ChildShoeLast, InventoryItemId.BracedBoot, InventoryItemId.ClampMirror };
            foreach (InventoryItemId item in extraItems) Assert.That(GameSessionState.TryAddInventoryItem(item), Is.True);
            inventory.SelectItem(0);
            Assert.That(inventory.View.FirstVisibleRow, Is.Zero);
            RetroUiCanvas canvas = RetroUiTheme.CalculateCanvas(Screen.width, Screen.height);
            void Point(float x, float y, ushort buttons = 0, float scroll = 0f)
            {
                Vector2 pixel = canvas.LogicalToScreen(new Vector2(x, y));
                InputSystem.QueueStateEvent(mouse, new MouseState
                {
                    position = new Vector2(pixel.x, Screen.height - pixel.y),
                    buttons = buttons, scroll = new Vector2(0f, scroll)
                });
            }

            Point(304f, 70f);
            yield return null; yield return null;
            Assert.That(inventory.SelectedItemIndex, Is.Zero, "Hovering must keep the current selection.");
            Point(304f, 70f, 1);
            yield return null; yield return null;
            Point(304f, 70f);
            yield return WaitFor(() => inventory.SelectedItemIndex == 1, "Clicking the next slot did not select it.", 5f);
            Point(400f, 30f, scroll: -120f);
            yield return WaitFor(() => inventory.View.FirstVisibleRow == 1, "The mouse wheel did not scroll one row.", 5f);
            Assert.That(inventory.SelectedItemIndex, Is.EqualTo(1));
            Point(400f, 30f, scroll: 120f);
            yield return WaitFor(() => inventory.View.FirstVisibleRow == 0, "The wheel did not return to the first row.", 5f);
            Point(617f, 62f, 1);
            yield return null; yield return null;
            Point(617f, 169f, 1);
            int last = (GameSessionState.InventoryItems.Count - 1) / InventoryController.GridColumns - 1;
            yield return WaitFor(() => inventory.View.FirstVisibleRow == last, "The scrollbar thumb did not reach the last row.", 5f);
            Point(617f, 169f);
            yield return null; yield return null;
            Assert.That(inventory.SelectedItemIndex, Is.EqualTo(1), "Dragging must keep the selected item.");
        }

        [UnityTest]
        public IEnumerator CityPawnshop_EnterViewBuyAndEmptySaleAndReturn()
        {
            var input = new InputTestFixture();
            input.Setup();
            Keyboard keyboard = InputSystem.AddDevice<Keyboard>();
            keyboard.MakeCurrent();
            bool previousFocus = GameInput.MovementFocused;
            float previousStep = Time.captureDeltaTime;
            float previousScale = Time.timeScale;
            object cursor = new object();
            PlayerCameraFollow follow = null;
            PlayerCameraFollow exteriorFollow = null;
            PawnshopInteriorRoot interior = null;
            bool capture = Environment.GetEnvironmentVariable("BAR_PROMENADE_CAPTURE_PAWNSHOP") == "1" &&
                SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null;
            try
            {
                GameInput.HandleApplicationFocus(true);
                GameCursor.Capture(cursor, CursorLockMode.Locked, false, 0);
                Time.captureDeltaTime = Step;
                Time.timeScale = 1f;
                GameSessionState.BeginNewGame();
                GameSessionState.PreparePawnshopReturn(); // Stream the district containing the tested doorway first.
                yield return SceneManager.LoadSceneAsync(SceneIds.City, LoadSceneMode.Single);
                CityGameRoot city = null;
                yield return WaitFor(() =>
                {
                    city = Object.FindAnyObjectByType<CityGameRoot>();
                    return city != null && city.IsInitialized && !SceneTransitionService.IsTransitioning;
                }, "City did not finish preparing the pawnshop approach.");

                Assert.That(CityPawnshopPlan.TryCreate(city.Layout, out var site), Is.True);
                Transform exterior = city.World.RidgeRoot.transform.Find("Pawnshop Exterior");
                Assert.That(exterior, Is.Not.Null);
                Assert.That(Vector3.Distance(exterior.position, site.Origin), Is.LessThan(.005f));
                Assert.That(Quaternion.Angle(exterior.rotation, site.Rotation), Is.LessThan(.01f));
                var entrance = exterior.GetComponentInChildren<PawnshopEntrance>();
                Assert.That(entrance, Is.Not.Null);
                var entryAction = entrance.GetComponent<PlayerDoorActionTarget>();
                Assert.That(entryAction != null && entryAction.IsConfigured, Is.True);
                Assert.That(city.World.WalkableArea.Contains(site.Origin, .32f), Is.False,
                    "Neither pedestrian navigation nor map arrival may put the hero inside the exterior shell.");
                if (new CityMapCityTeleportGround(city.Layout)
                    .TryResolveStandingPosition(new Vector2(site.Origin.x, site.Origin.z), out Vector3 safeArrival))
                    Assert.That(city.World.WalkableArea.Contains(safeArrival, .32f), Is.True,
                        "A clamped map request must land outside the actual rotated building with body clearance.");

                PlayerRuntime player = city.Player;
                follow = city.Camera.GetComponent<PlayerCameraFollow>();
                exteriorFollow = follow;
                var crossings = CityPawnshopCrosswalkPlan.ForLayout(city.Layout).Crossings;
                Assert.That(crossings.Count, Is.EqualTo(2), "Both adjacent roads need a zebra onto the island.");
                Assert.That(crossings.Select(crossing => crossing.Lane), Is.EquivalentTo(new[] { 4, 5 }));
                foreach (var crossing in crossings)
                {
                    Assert.That(crossing.Width, Is.EqualTo(2.4f));
                    Assert.That(crossing.Stripes.Count, Is.EqualTo(6));
                    foreach (RuntimeOrientedBox stripe in crossing.Stripes)
                        Assert.That((stripe.Rotation * Vector3.up).y, Is.GreaterThan(.8f),
                            "The zebra's imported paint face must point upward on the real road.");
                    Assert.That(crossing.ApproachPath.Count, Is.GreaterThanOrEqualTo(crossing.WalkPath.Count));
                    player.Motor.Teleport(crossing.ApproachPath[0] + Vector3.up * PlayerFactory.GroundedRootOffset);
                    Physics.SyncTransforms();
                    for (int i = 0; i < 5; i++) yield return null;
                    if (capture)
                    {
                        Vector3 away = crossing.WalkPath[0] - crossing.Center;
                        away.y = 0f;
                        Vector3 eye = crossing.WalkPath[0] + away.normalized * 2f + Vector3.up * 2.1f;
                        Vector3 target = Vector3.Lerp(crossing.Center, site.DoorWorld, .35f) + Vector3.up * .35f;
                        follow.SetFixedPose(eye, Quaternion.LookRotation(target - eye), 62f);
                        yield return null;
                        yield return CaptureExteriorGameView(city, 0, "00-crossing-" + crossing.Lane + "-night");
                    }
                    foreach (Vector3 point in crossing.ApproachPath)
                        yield return WalkTo(player, point + Vector3.up * PlayerFactory.GroundedRootOffset);
                    for (int point = crossing.ApproachPath.Count - 1; point >= 0; point--)
                        yield return WalkTo(player, crossing.ApproachPath[point] + Vector3.up * PlayerFactory.GroundedRootOffset);
                }
                player.Motor.Teleport(site.ReturnWorld);
                Physics.SyncTransforms();
                for (int i = 0; i < 5; i++) yield return null;
                float[] nightIntensities = null;
                void CheckNightLights() => nightIntensities = AssertExteriorLighting(city, exterior);
                void CheckDayLights()
                {
                    float[] day = AssertExteriorLighting(city, exterior);
                    Assert.That(nightIntensities, Is.Not.Null);
                    for (int index = 0; index < day.Length; index++)
                        Assert.That(day[index], Is.GreaterThanOrEqualTo(nightIntensities[index] * (2f / 3f) - .01f),
                            "The practicals retain the shared daylight fixture floor.");
                }
                if (capture)
                {
                    player.Motor.Teleport(site.ReturnWorld + site.DoorOutward*5f);
                    Vector3 eye = new Vector3(-45.5f, site.Origin.y + 1.72f, -301.3f);
                    follow.SetFixedPose(eye, Quaternion.LookRotation(site.Origin + Vector3.up * 1.65f - eye), 65f);
                    yield return null;
                    yield return CaptureExteriorGameView(city, 0, "01-facade-from-hero-night", CheckNightLights);
                    eye = site.ReturnWorld + site.DoorOutward * 4f + site.Rotation * Vector3.right * 5f + Vector3.up * 2.2f;
                    follow.SetFixedPose(eye, Quaternion.LookRotation(site.Origin + Vector3.up * 1.5f - eye), 60f);
                    yield return null;
                    yield return CaptureExteriorGameView(city, 0, "02-facade-and-street-night");
                    yield return CaptureExteriorGameView(city, 12 * 60, "02-facade-and-street-day", CheckDayLights);
                    foreach (float side in new[] { -1f, 1f })
                    {
                        Vector3 window = site.Origin + site.Rotation * new Vector3(side*2.25f,1.66f,-4.5f);
                        eye = site.Origin + site.Rotation * new Vector3(side*3.32f,1.68f,-7.05f);
                        follow.SetFixedPose(eye,Quaternion.LookRotation(window-eye),60f);
                        yield return null;
                        yield return CaptureExteriorGameView(city, 12*60, side<0 ? "07-left-window" : "08-right-window");
                        eye = site.Origin + site.Rotation * new Vector3(side*3.20f,1.67f,-11.3f);
                        Vector3 sign = site.Origin + site.Rotation * new Vector3(0,2.06f,-4.52f);
                        follow.SetFixedPose(eye,Quaternion.LookRotation(sign-eye),57f);
                        yield return null;
                        yield return CaptureExteriorGameView(city, 0, side<0 ? "09-left-sign" : "10-right-sign");
                    }
                    eye = site.Origin + site.Rotation * new Vector3(.48f,1.61f,-6.84f);
                    follow.SetFixedPose(eye,Quaternion.LookRotation(site.DoorWorld+Vector3.up*1.24f-eye),63f);
                    yield return null;
                    yield return CaptureExteriorGameView(city, 12*60, "11-door-threshold");
                    player.Motor.Teleport(site.ReturnWorld);
                    Physics.SyncTransforms();
                }
                else
                {
                    yield return CaptureExteriorGameView(city, 0, null, CheckNightLights);
                    yield return CaptureExteriorGameView(city, 12 * 60, null, CheckDayLights);
                }

                yield return WalkTo(player, entryAction.Plan.EntryRootPosition);
                yield return AimAt(player, follow, entrance.InteractionPosition);
                Assert.That(player.Interactor.ActiveInteractable, Is.SameAs(entrance),
                    "The ordinary City door prompt must be discovered from the real approach.");
                input.Press(keyboard.eKey, queueEventOnly: true);
                yield return null;
                input.Release(keyboard.eKey, queueEventOnly: true);
                yield return WaitFor(() => SceneManager.GetActiveScene().name == SceneIds.PawnshopInterior,
                    "E at the exterior door did not load the pawnshop.");
                yield return WaitFor(() =>
                {
                    interior = Object.FindAnyObjectByType<PawnshopInteriorRoot>();
                    return interior != null && interior.IsInitialized && !SceneTransitionService.IsTransitioning;
                }, "PawnshopInterior did not initialize.");
                Assert.That(city != null && city.IsDormant, Is.True,
                    "The same City stays dormant behind its new interior.");
                Assert.That(interior.Player.Visual, Is.InstanceOf<Player3DCharacterPresentation>());
                Assert.That(interior.Clerk, Is.Not.Null);
                Assert.That(Vector3.Distance(interior.Clerk.transform.position, new Vector3(0f, 0f, 2f)),
                    Is.LessThan(.08f), "The clerk stands in the separate secure room.");
                Bounds room = BoundsOf(interior.Model);
                Assert.That(room.size.x, Is.InRange(7.4f, 8.3f), "Imported meshes retain authored metres.");
                Assert.That(room.size.z, Is.InRange(8.4f, 9.3f));
                Assert.That(room.size.y, Is.InRange(3f, 4.1f));
                Assert.That(interior.Model.GetComponentsInChildren<Collider>(true), Is.Empty,
                    "The imported model remains passive; the validated room owns collision.");
                Assert.That(interior.Lights.Any(light => light != null && light.enabled && light.intensity > 0f), Is.True);
                Assert.That(interior.LightingPresentation.BounceRegionCount, Is.EqualTo(2));
                if (capture && GraphicsEffectsSettings.CleanReflectionsEnabled)
                {
                    // Batch Game views have no repaint loop. Drive the ordinary
                    // camera presentation and give the probe real rendered frames.
                    var camera = interior.Camera;
                    var previousTarget = camera.targetTexture;
                    var target = Application.isBatchMode ? RenderTexture.GetTemporary(320,180,24) : null;
                    try
                    {
                        if (target != null) camera.targetTexture = target;
                        yield return WaitFor(() => {
                            if (target != null)
                            {
                                interior.LightingPresentation.PrepareForCamera(camera);
                                camera.Render();
                            }
                            return interior.LightingPresentation.Reflection.IsReady;
                        }, "The bounded room reflection must be ready before reviewing its glass and metal.");
                    }
                    finally
                    {
                        camera.targetTexture = previousTarget;
                        if (target != null) RenderTexture.ReleaseTemporary(target);
                    }
                }
                Physics.SyncTransforms();
                BoxCollider barrier = interior.World.SolidColliders.Single(collider =>
                    collider.name.EndsWith("Secure staff barrier", StringComparison.Ordinal));
                foreach (float x in new[] { -3.2f, 0f, 3.2f })
                    Assert.That(barrier.Raycast(new Ray(new Vector3(x, 1.5f, -.2f), Vector3.forward), out _, 2f), Is.True,
                        "The anti-theft partition must close the full room, including beside the counter.");

                player = interior.Player;
                follow = interior.CameraFollow;
                if (capture)
                {
                    // Stand the camera just ahead of the arrival hero so his
                    // near-plane head cannot hide the room being reviewed.
                    follow.SetFixedPose(new Vector3(0f, 1.64f, -2.95f),
                        Quaternion.LookRotation(new Vector3(0f, 1.25f, 1.1f) - new Vector3(0f, 1.64f, -2.95f)), 65f);
                    yield return null;
                    yield return CaptureGameView("03-entrance-to-counter");
                    follow.SetFixedPose(new Vector3(.45f, 1.58f, -1.05f),
                        Quaternion.LookRotation(interior.Clerk.Head.position - new Vector3(.45f, 1.58f, -1.05f)), 57f);
                    yield return null;
                    yield return CaptureGameView("04-clerk-behind-grille");
                }

                var furnishings = interior.Model.GetComponentsInChildren<Renderer>().ToDictionary(r => r.name);
                foreach (var (part, finish) in new[] {
                    ("PART_Floor","Floor"), ("PART_CounterTop","Counter"), ("PART_TransferTray","Tray"),
                    ("PART_Case0Glass","Glass"), ("PART_Case1Glass","Glass"), ("PART_RadioDialAndGrille","Zinc") })
                {
                    var material = furnishings[part].sharedMaterial;
                    Assert.That(material.GetTexture("_BaseMap").name, Is.EqualTo("Pawnshop"+finish+"Albedo"),part);
                    if (finish != "Glass") Assert.That(material.GetTexture("_SceneMaterialResponse").name,
                        Is.EqualTo("Pawnshop"+finish+"Response"),part);
                }
                Bounds tray = furnishings["PART_TransferTray"].bounds;
                Bounds grille = furnishings["PART_SecurityGrille"].bounds;
                Assert.That(tray.min.z,Is.LessThan(grille.min.z-.40f));
                Assert.That(tray.max.z,Is.GreaterThan(grille.max.z+.10f));
                Assert.That(tray.min.y,Is.EqualTo(furnishings["PART_CounterTop"].bounds.max.y).Within(.004f));
                if (capture)
                {
                    IEnumerator Inspect(Vector3 eye, Vector3 target, float fov, string name)
                    {
                        follow.SetFixedPose(eye,Quaternion.LookRotation(target-eye),fov);
                        yield return null;
                        yield return CaptureGameView(name);
                    }
                    yield return Inspect(new Vector3(.13f,1.58f,-.76f),new Vector3(0,1.17f,.48f),53f,"12-tray");
                    yield return Inspect(new Vector3(-2.35f,1.43f,-2.63f),new Vector3(-2.64f,.84f,-1.9f),46f,"13-radio");
                    yield return Inspect(new Vector3(2.16f,1.48f,-2.75f),new Vector3(2.55f,.83f,-1.90f),48f,"14-appliance");
                }
                Vector3 tradePosition = interior.Trade.InteractionPosition;
                tradePosition.y = player.GameObject.transform.position.y;
                yield return WalkTo(player, tradePosition);
                Vector3 beforeBarrier = player.GameObject.transform.position;
                for (int i = 0; i < 45; i++)
                {
                    player.Motor.MoveTowardsApproachWaypoint(new Vector3(0f, beforeBarrier.y, 2f), .04f, Step);
                    yield return null;
                }
                Assert.That(player.GameObject.transform.position.z, Is.LessThan(.3f),
                    "The full counter/partition must physically prevent reaching the clerk room.");
                player.Motor.Teleport(beforeBarrier);
                yield return AimAt(player, follow, interior.Trade.InteractionPosition);
                Assert.That(player.Interactor.ActiveInteractable, Is.SameAs(interior.Trade));
                int cash = GameSessionState.CashBalance;
                string[] inventory = InventorySnapshot();
                input.Press(keyboard.eKey, queueEventOnly: true);
                yield return null;
                input.Release(keyboard.eKey, queueEventOnly: true);
                yield return null;
                Assert.That(interior.Trade.IsOpen, Is.True,
                    "The opening E must leave the trade panel open.");
                Assert.That(interior.Trade.SelectedBranch, Is.EqualTo(PawnshopTradeBranch.None));
                Assert.That(interior.Trade.SelectBuy(), Is.True);
                Assert.That(interior.Trade.SelectedBranch, Is.EqualTo(PawnshopTradeBranch.Buy));
                var quote = WorldItemFoundScreen.For(player.Interactor);
                Assert.That(quote.IsPresenting, Is.False);
                AssertNoTransaction(cash, inventory);
                Assert.That(interior.Trade.SelectSell(), Is.True);
                Assert.That(interior.Trade.SelectedBranch, Is.EqualTo(PawnshopTradeBranch.Sell));
                Assert.That(interior.Trade.FeedbackKey, Is.Not.Empty);
                AssertNoTransaction(cash, inventory);
                if (capture) yield return CaptureGameView("06-empty-sell");
                Assert.That(interior.PauseMenu.Open(), Is.False,
                    "A full trade modal keeps one input owner.");
                input.Press(keyboard.escapeKey, queueEventOnly: true);
                yield return null;
                input.Release(keyboard.escapeKey, queueEventOnly: true);
                yield return null;
                Assert.That(interior.Trade.IsOpen, Is.False);
                Assert.That(player.Interactor.InputEnabled && player.Motor.InputEnabled, Is.True);
                Assert.That(BarMinigameModalLock.IsAnyLocked, Is.False);

                Assert.That(interior.Trade.Open(player.Interactor), Is.True);
                interior.Trade.enabled = false;
                yield return null;
                Assert.That(interior.Trade.IsOpen || BarMinigameModalLock.IsAnyLocked, Is.False,
                    "Disabling the owner releases its panel, cursor and input lock.");
                Assert.That(player.Interactor.InputEnabled && player.Motor.InputEnabled, Is.True);
                interior.Trade.enabled = true;
                Assert.That(interior.PauseMenu.Open(), Is.True);
                Assert.That(interior.PauseMenu.Cancel(), Is.True);
                yield return null;
                AssertNoTransaction(cash, inventory);

                var exitAction = interior.Exit.GetComponent<PlayerDoorActionTarget>();
                Assert.That(exitAction != null && exitAction.IsConfigured, Is.True);
                yield return WalkTo(player, exitAction.Plan.EntryRootPosition);
                yield return AimAt(player, follow, interior.Exit.InteractionPosition);
                Assert.That(player.Interactor.ActiveInteractable, Is.SameAs(interior.Exit));
                input.Press(keyboard.eKey, queueEventOnly: true);
                yield return null;
                input.Release(keyboard.eKey, queueEventOnly: true);
                yield return WaitFor(() => SceneManager.GetActiveScene().name == SceneIds.City &&
                    city != null && !city.IsDormant && !SceneTransitionService.IsTransitioning,
                    "The pawnshop exit did not restore its resident City.");
                Assert.That(Vector3.Distance(city.Player.GameObject.transform.position, site.ReturnWorld), Is.LessThan(.15f),
                    "Return keeps the measured height and the clear outward doorway position.");
                Assert.That(GameSessionState.IsReturningToCity, Is.False);
                Assert.That(BarMinigameModalLock.IsAnyLocked, Is.False);
                AssertNoTransaction(cash, inventory);
            }
            finally
            {
                if (interior != null && interior.Trade != null) interior.Trade.Close();
                if (follow != null) follow.ClearFixedPose();
                if (exteriorFollow != null) exteriorFollow.ClearFixedPose();
                input.TearDown();
                GameCursor.Release(cursor);
                GameInput.HandleApplicationFocus(previousFocus);
                Time.captureDeltaTime = previousStep;
                Time.timeScale = previousScale;
            }
        }

        private static Bounds BoundsOf(Transform model)
        {
            Renderer[] meshes = model.GetComponentsInChildren<Renderer>(true);
            Assert.That(meshes, Is.Not.Empty);
            Bounds bounds = meshes[0].bounds;
            foreach (Renderer mesh in meshes) bounds.Encapsulate(mesh.bounds);
            return bounds;
        }

        private static string[] InventorySnapshot() => GameSessionState.InventoryItems
            .Select(stack => stack.ItemId + ":" + stack.Count).OrderBy(value => value).ToArray();

        private static void AssertNoTransaction(int cash, string[] inventory)
        {
            Assert.That(GameSessionState.CashBalance, Is.EqualTo(cash));
            Assert.That(InventorySnapshot(), Is.EqualTo(inventory), "Opening or dismissing a trade must not change inventory.");
        }

        private static IEnumerator WalkTo(PlayerRuntime player, Vector3 target)
        {
            bool arrived = false;
            for (int frame = 0; frame < 180 && !arrived; frame++)
            {
                arrived = player.Motor.MoveTowardsApproachWaypoint(target, .045f, Step);
                yield return null;
            }
            Assert.That(arrived, Is.True, $"The real approach stalled at {player.GameObject.transform.position:F2}, target {target:F2}.");
        }

        private static IEnumerator AimAt(PlayerRuntime player, PlayerCameraFollow follow, Vector3 target)
        {
            Vector3 away = player.GameObject.transform.position - target;
            away.y = 0f;
            Vector3 eye = player.GameObject.transform.position + away.normalized * .7f + Vector3.up * 1.5f;
            follow.SetFixedPose(eye, Quaternion.LookRotation(target - eye), 60f);
            Physics.SyncTransforms();
            yield return null;
            yield return null;
        }

        private static IEnumerator CaptureGameView(string shot)
        {
            string path = Path.GetFullPath(Path.Combine("Captures", "Pawnshop", shot + ".png"));
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            if (Application.isBatchMode)
            {
                // The editor Game view may never repaint in batch. Render the active
                // scene camera for world frames; overlay menu shots require the Game view.
                if (shot.EndsWith("-placeholder",StringComparison.Ordinal)) yield break;
                Camera camera = Camera.main;
                var target = RenderTexture.GetTemporary(1280,720,24);
                var frame = new Texture2D(1280,720,TextureFormat.RGB24,false);
                RenderTexture oldTarget = camera.targetTexture, oldActive = RenderTexture.active;
                try
                {
                    camera.targetTexture = target;
                    camera.Render();
                    RenderTexture.active = target;
                    frame.ReadPixels(new Rect(0,0,1280,720),0,0);
                    frame.Apply();
                    File.WriteAllBytes(path,frame.EncodeToPNG());
                }
                finally
                {
                    camera.targetTexture = oldTarget;
                    RenderTexture.active = oldActive;
                    RenderTexture.ReleaseTemporary(target);
                    Object.Destroy(frame);
                }
                yield break;
            }
            DateTime previous = File.Exists(path) ? File.GetLastWriteTimeUtc(path) : DateTime.MinValue;
            ScreenCapture.CaptureScreenshot(path);
            yield return WaitFor(() => File.Exists(path) && File.GetLastWriteTimeUtc(path) > previous,
                "The actual Game View must finish writing the requested pawnshop frame.", 5f);
        }

        private static IEnumerator CaptureExteriorGameView(CityGameRoot city, int minuteOfDay, string shot, Action check = null)
        {
            // Direct City loading leaves the fresh clock stopped. Prepare its
            // presentation hour without advancing needs or starting traffic, then
            // restore that same stopped time before the physical entry scenario.
            int previousMinute = GameSessionState.GameMinuteOfDay;
            Assert.That(GameSessionState.IsGameTimeRunning, Is.False);
            Assert.That(GameSessionState.TryPrepareGameTimeAt(minuteOfDay), Is.True);
            try
            {
                city.DayNight.ApplyCurrentTime(true);
                city.Night.Atmosphere.RefreshImmediate();
                yield return null;
                yield return null;
                check?.Invoke();
                if (shot != null) yield return CaptureGameView(shot);
            }
            finally
            {
                Assert.That(GameSessionState.TryPrepareGameTimeAt(previousMinute), Is.True);
                city.DayNight.ApplyCurrentTime(true);
                city.Night.Atmosphere.RefreshImmediate();
            }
        }

        private static float[] AssertExteriorLighting(CityGameRoot city, Transform exterior)
        {
            string[] fixtures = { "PawnshopEntrance", "PawnshopSignLeft", "PawnshopSignRight", "PawnshopFacadeLeft", "PawnshopFacadeRight", "PawnshopFacadeRear" };
            Transform[] parts = exterior.GetComponentsInChildren<Transform>(true);
            var pool = city.Night.Atmosphere.StreetLightPool;
            Assert.That(pool.Count, Is.InRange(fixtures.Length, CityNightAtmosphere.MaximumRealtimeLights),
                "The fixed facade fixtures belong to the city's bounded lighting system.");
            Assert.That(exterior.GetComponentsInChildren<Light>(true), Is.Empty);
            var intensities = new float[fixtures.Length];
            for (int index = 0; index < fixtures.Length; index++)
            {
                string name = CityNightAtmosphere.IndustrialTaskLightPrefix + fixtures[index];
                Transform source = parts.Single(part => part.name == name);
                Light light = pool.SingleOrDefault(candidate => candidate.enabled &&
                    Vector3.Distance(candidate.transform.position, source.position) < .01f);
                Assert.That(light, Is.Not.Null, "The actual facade fitting must have a fixed light: " + name);
                Assert.That(light.type, Is.EqualTo(LightType.Spot));
                Assert.That(light.shadows, Is.EqualTo(LightShadows.Soft));
                Assert.That(light.range, Is.GreaterThanOrEqualTo(index <= 2 ? 7.9f : 14f));
                Assert.That(light.spotAngle, Is.GreaterThanOrEqualTo(145f),
                    "Broad facade spill and the sheltered entrance retain their own lenses.");
                Assert.That(light.color.g, Is.GreaterThanOrEqualTo(light.color.r), "The working facade light stays neutral.");
                Assert.That((uint)light.GetUniversalAdditionalLightData().renderingLayers, Is.EqualTo(1u));
                Assert.That(light.intensity, Is.GreaterThan(0f));
                intensities[index] = light.intensity;
            }
            return intensities;
        }

        private static IEnumerator WaitFor(Func<bool> ready, string message, float timeout = Timeout)
        {
            float deadline = Time.realtimeSinceStartup + timeout;
            while (!ready() && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(ready(), Is.True, message);
        }
    }
}
