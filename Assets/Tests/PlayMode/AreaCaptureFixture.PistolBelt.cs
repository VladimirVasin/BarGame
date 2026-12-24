using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace BarPromenade.Tests.PlayMode
{
    public sealed partial class AreaCaptureFixture
    {
        [UnityTest, Explicit("Inspect the chest belt during the real draw, wardrobe changes and mirror sync.")]
        public IEnumerator PistolBeltFollowsOutfit()
        {
            bool focused = GameCursor.ApplicationFocused;
            float delta = Time.captureDeltaTime;
            HomeInteriorRoot home = null;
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
                GameInput.HandleApplicationFocus(true);
                Time.captureDeltaTime = 1f / 30f;
                var player = home.Player;
                var controller = player.GameObject.GetComponent<PlayerCrowbarCombatController>();
                yield return WaitForCorruptedStairwell(() => controller.Actor, "No pistol actor");
                var actor = controller.Actor;
                var wardrobe = ((Player3DCharacterPresentation)player.Visual).Registry.GetComponent<PlayerWardrobe>();
                var dock = actor.CarryMount(CombatWeaponId.Pistol);
                var gun = actor.CarriedWeapon(CombatWeaponId.Pistol);
                Assert.That(gun.transform.parent, Is.SameAs(dock));
                AssertRig(dock.parent, null);

                player.Motor.Teleport(new Vector3(2.075f, .12f, 2.78f));
                yield return ScarfFrames(12);
                var mirror = home.BathroomMirror;
                Assert.That(mirror.IsActive, Is.True);
                var camera = Camera.main;
                Assert.That(GameSessionState.TrySetInventoryItemEquipped(InventoryItemId.CombatPistol, true), Is.True);
                yield return WaitForCorruptedStairwell(() => actor.IsSwitchingWeapon, "Draw never started");
                AssertRig(dock.parent, "Bare");
                yield return WaitForCorruptedStairwell(() => actor.HasWeaponInHand && !actor.IsSwitchingWeapon,
                    "Pistol did not reach the hand");
                yield return CaptureHeroAppearanceFrame(camera, "belt-mirror");
                var reflected = mirror.Twin.Anchors.Chest.Find("PistolHolster");
                Assert.That(reflected, Is.Not.Null);
                Assert.That(reflected.localPosition, Is.EqualTo(dock.parent.localPosition));
                AssertRig(reflected, "Bare");
                home.FixedCamera.enabled = false;
                home.CameraFollow.enabled = false;
                // The close-up lens takes over the gameplay cursor as well.
                // Without it the combat controller suspends all carry updates.
                GameCursor.Capture(this, CursorLockMode.Locked, false, 0);
                Assert.That(GameCursor.GameplayMouseInputAllowed, Is.True);
                Transform hero = player.GameObject.transform;
                hero.rotation = Quaternion.Euler(0, 180, 0);
                foreach (var state in new[] { (false, false), (true, false), (true, true), (false, true) })
                {
                    var (shirt, jacket) = state;
                    wardrobe.SetSlot("shirt", shirt ? "hero_shirt" : null);
                    wardrobe.SetSlot("jacket", jacket ? "hero_jacket" : null);
                    yield return ScarfFrames(3);
                    Assert.That(wardrobe.GetEquippedItem("shirt") != null, Is.EqualTo(shirt));
                    string fit = jacket ? null : shirt ? "Shirt" : "Bare";
                    AssertRig(dock.parent, fit);
                    AssertRig(reflected, fit);
                    Assert.That(gun.transform.IsChildOf(dock), Is.False);
                    Assert.That(gun.GetComponentsInChildren<MeshRenderer>().Any(Visible), Is.True);
                    AimHeroAppearance(camera, hero, new Vector3(-.32f, 1.40f, .90f), 1.32f);
                    yield return CaptureHeroAppearanceFrame(camera, "belt-" + (shirt ? "shirt" : "bare") +
                        (jacket ? "-jacket" : ""));
                }
                wardrobe.SetSlot("jacket", null);
                Assert.That(GameSessionState.TrySetInventoryItemEquipped(InventoryItemId.CombatPistol, false), Is.True);
                yield return WaitForCorruptedStairwell(() => !actor.IsSwitchingWeapon && gun.transform.parent == dock,
                    "Pistol did not return to the same dock");
                yield return null;
                AssertRig(dock.parent, "Bare");
                AssertRig(reflected, "Bare");
                Assert.That(gun.GetComponentsInChildren<MeshRenderer>().Any(Visible), Is.True);
                Assert.That(gun.transform.localPosition, Is.EqualTo(Vector3.zero));
                yield return CaptureHeroAppearanceFrame(camera, "belt-stowed");
                wardrobe.SetSlot("shirt", "hero_shirt");
                yield return ScarfFrames(3);
                AssertRig(dock.parent, "Shirt");
                AssertRig(reflected, "Shirt");
                yield return CaptureHeroAppearanceFrame(camera, "belt-stowed-shirt");
                hero.rotation = Quaternion.identity;
                AimHeroAppearance(camera, hero, new Vector3(.35f, 1.54f, -.83f), 1.32f);
                yield return CaptureHeroAppearanceFrame(camera, "belt-back");
                var visual = (Player3DCharacterPresentation)player.Visual;
                foreach (string gait in new[] { "Walk", "Run" })
                {
                    Assert.That(visual.TryBeginClip(gait), Is.True);
                    try
                    {
                        visual.SampleActiveClip(.2f);
                        yield return CaptureHeroAppearanceFrame(camera, "belt-" + gait);
                    }
                    finally { visual.EndClip(); }
                }
            }
            finally
            {
                GameCursor.Release(this);
                GameInput.HandleApplicationFocus(focused);
                Time.captureDeltaTime = delta;
                GameSessionState.BeginNewGame();
            }
            yield return SceneManager.LoadSceneAsync(SceneIds.MainMenu, LoadSceneMode.Single);

            static bool Visible(MeshRenderer part) =>
                part.enabled && part.gameObject.activeInHierarchy && !part.forceRenderingOff;

            static void AssertRig(Transform root, string fit)
            {
                var parts = root.GetComponentsInChildren<MeshRenderer>(true);
                Assert.That(parts.Any(p => p.name.StartsWith("Pocket") && Visible(p)), Is.EqualTo(fit != null));
                foreach (string layer in new[] { "Bare", "Shirt" })
                {
                    var band = parts.Single(p => p.name == layer + "__Leather");
                    Assert.That(Visible(band), Is.EqualTo(fit == layer), layer);
                    if (fit == layer)
                    {
                        var mesh = band.GetComponent<MeshFilter>().sharedMesh;
                        var size = Vector3.Scale(mesh.bounds.size, band.transform.lossyScale);
                        Assert.That(size.magnitude, Is.InRange(.42f, .59f), "Imported chest belt metres");
                    }
                }
            }
        }
    }
}
