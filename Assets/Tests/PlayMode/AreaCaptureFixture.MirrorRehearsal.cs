using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace BarPromenade.Tests.PlayMode
{
    public sealed partial class AreaCaptureFixture
    {
        [UnityTest, Explicit("Review the actual sink keys, passive pistol transfer and first-person reflection.")]
        public IEnumerator MirrorRehearsalReturnsPistol()
        {
            bool focused = GameCursor.ApplicationFocused;
            float delta = Time.captureDeltaTime;
            HomeInteriorRoot home = null;
            var input = new InputTestFixture();
            Keyboard keyboard = null;
            Mouse mouse = null;
            try
            {
                GameSessionState.BeginNewGame();
                GameSessionState.EnterHome();
                GameSessionState.Outfit = default;
                Assert.That(GameSessionState.TryCollectWorldItem(GameSessionState.PawnshopPistolStock,
                    InventoryItemId.CombatPistol), Is.True);
                GameSessionState.PrepareDebugPistol();
                yield return LoadScarfScene<HomeInteriorRoot>(SceneIds.HomeInterior,
                    value => value.IsInitialized, value => home = value);
                input.Setup();
                GameInput.HandleApplicationFocus(true);
                keyboard = InputSystem.AddDevice<Keyboard>();
                mouse = InputSystem.AddDevice<Mouse>();
                yield return null;
                GameInput.ReadMovement();
                Time.captureDeltaTime = 1f / 24f;
                var player = home.Player;
                var controller = player.GameObject.GetComponent<PlayerCrowbarCombatController>();
                yield return WaitForCorruptedStairwell(() => controller.Actor, "Missing actor");
                var actor = controller.Actor;
                var visual = (Player3DCharacterPresentation)player.Visual;
                var wardrobe = visual.Registry.GetComponent<PlayerWardrobe>();
                var dock = actor.CarryMount(CombatWeaponId.Pistol);
                var gun = actor.CarriedWeapon(CombatWeaponId.Pistol);
                var ammo = actor.CarriedFirearm(CombatWeaponId.Pistol);
                var before = (ammo.Rounds, ammo.ReserveRounds, ammo.ShotSequence);
                var scene = home.Rehearsal;
                player.Motor.Teleport(new Vector3(2.075f, .12f, 2.78f));
                yield return ScarfFrames(10);
                Assert.That(home.TeethBrushing.PrimaryOverride, Is.Null);
                Assert.That(GameSessionState.TrySetInventoryItemEquipped(InventoryItemId.CombatPistol, true), Is.True);
                yield return WaitForCorruptedStairwell(() => actor.HasWeaponInHand && !actor.IsSwitchingWeapon, "Draw failed");
                Assert.That(home.TeethBrushing.PrimaryOverride, Is.Null);
                Assert.That(GameSessionState.TrySetInventoryItemEquipped(InventoryItemId.CombatPistol, false), Is.True);
                yield return WaitForCorruptedStairwell(() => !actor.IsSwitchingWeapon && gun.transform.parent == dock, "Stow failed");
                yield return ScarfFrames(5);
                Assert.That(player.Interactor.ActiveInteractable, Is.SameAs(home.TeethBrushing));
                Assert.That(home.TeethBrushing.PrimaryOverride, Is.SameAs(scene));
                wardrobe.SetSlot("jacket", "hero_jacket");
                Assert.That(home.TeethBrushing.PrimaryOverride, Is.Null);
                wardrobe.SetSlot("jacket", null);
                for (int run = 0; run < 2; run++)
                {
                    if (run == 1) wardrobe.SetSlot("shirt", "hero_shirt");
                    yield return ScarfFrames(6);
                    yield return WaitForCorruptedStairwell(() => home.InteractionPrompt.PromptKey == scene.PromptKey &&
                        !home.InteractionPrompt.IsFeedbackVisible, "Rehearsal prompt missing");
                    yield return Tap(Key.E);
                    Assert.That(scene.OwnsBathroomInteraction, Is.True,
                        $"E run {run}, brush={home.TeethBrushing.OwnsBathroomInteraction}, " +
                        $"key={home.InteractionPrompt.PromptKey}, active={player.Interactor.ActiveInteractable}, " +
                        $"clip={visual.ActiveClipName}, ready={scene.CanInteract(player.Interactor)}");
                    yield return WaitForCorruptedStairwell(() => visual.OwnsClip(scene), "Approach failed");
                    yield return ScarfFrames(64);
                    Assert.That(home.BathroomMirror.IsActive, Is.True);
                    Assert.That(player.Interactor.InputEnabled, Is.False);
                    yield return CaptureHeroAppearanceFrame(Camera.main, "rehearsal-rest-" + run);
                    var anchors = visual.Registry.Anchors;
                    Vector3 idleLeft = anchors.Chest.InverseTransformPoint(anchors.LeftGrip.position);
                    var reflectedHands = home.BathroomMirror.Twin.GetComponent<NpcHandPose>();
                    for (int attempt = 0; attempt < (run == 0 ? 3 : 1); attempt++)
                    {
                        input.Press(mouse.leftButton, queueEventOnly: true);
                        yield return null;
                        input.Release(mouse.leftButton, queueEventOnly: true);
                        yield return WaitForCorruptedStairwell(() => gun.transform.parent == visual.Registry.Anchors.RightGrip,
                            "Gun never reached the palm");
                        Assert.That(actor.HasWeaponInHand, Is.False, "Combat must not own the prop");
                        for (int frame = 0; frame < (attempt == 1 ? 35 : 61); frame++)
                        {
                            yield return null;
                            Assert.That(Vector3.Distance(anchors.Chest.TransformPoint(idleLeft), anchors.LeftGrip.position),
                                Is.LessThan(.025f), "The free arm must stay down during the draw and aim");
                        }
                        // The next Update samples the low carry clip again. Measure the IK result in
                        // the very frame the mirror renders, after the bathroom's LateUpdate.
                        yield return CaptureHeroAppearanceFrame(Camera.main, "rehearsal-aim-" + run + "-" + attempt, () =>
                        {
                            Assert.That(reflectedHands.LeftGripWeight, Is.Zero);
                            Assert.That(reflectedHands.RightGripWeight, Is.EqualTo(1f));
                            Assert.That(Vector3.Distance(anchors.Chest.TransformPoint(idleLeft), anchors.LeftGrip.position),
                                Is.LessThan(.025f));
                            Assert.That(gun.transform.position.y, Is.GreaterThan(anchors.LeftGrip.position.y + .28f));
                            Assert.That(Vector3.Dot(gun.transform.forward, player.GameObject.transform.forward), Is.GreaterThan(.90f));
                        });
                        if (run == 1) { scene.enabled = false; break; }
                        if (attempt == 0)
                        {
                            input.Press(mouse.rightButton, queueEventOnly: true);
                            yield return null;
                            input.Release(mouse.rightButton, queueEventOnly: true);
                        }
                        if (attempt == 2) yield return Tap(Key.E);
                        yield return WaitForCorruptedStairwell(() => gun.transform.parent == dock, "No return");
                        yield return ScarfFrames(16);
                    }
                    yield return WaitForCorruptedStairwell(() => !scene.OwnsBathroomInteraction, "Exit failed");
                    Assert.That(gun.transform.parent, Is.SameAs(dock));
                    Assert.That(visual.OwnsClip(scene), Is.False);
                    Assert.That(visual.OwnsEquipmentPose(scene), Is.False);
                    Assert.That(reflectedHands.RightGripWeight, Is.Zero);
                    Assert.That(player.Interactor.InputEnabled, Is.True);
                    Assert.That((ammo.Rounds, ammo.ReserveRounds, ammo.ShotSequence), Is.EqualTo(before));
                }
                scene.enabled = true;
                yield return ScarfFrames(5);
                Assert.That(home.TeethBrushing.PrimaryOverride, Is.SameAs(scene));
                yield return Tap(Key.Q);
                Assert.That(home.TeethBrushing.OwnsBathroomInteraction, Is.True);
                Assert.That(scene.OwnsBathroomInteraction, Is.False);
                home.TeethBrushing.enabled = false;
            }
            finally
            {
                input.TearDown();
                GameInput.HandleApplicationFocus(focused);
                Time.captureDeltaTime = delta;
                GameSessionState.BeginNewGame();
            }
            yield return SceneManager.LoadSceneAsync(SceneIds.MainMenu, LoadSceneMode.Single);

            IEnumerator Tap(Key key)
            {
                input.Press(keyboard[key], queueEventOnly: true);
                yield return null;
                Assert.That(keyboard[key].isPressed, Is.True, key.ToString());
                input.Release(keyboard[key], queueEventOnly: true);
                yield return null;
            }
        }
    }
}
