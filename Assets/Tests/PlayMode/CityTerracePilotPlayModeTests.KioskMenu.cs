using System;
using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;

namespace BarPromenade.Tests.PlayMode
{
    public sealed class KioskMenuCaptureSetup : IPrebuildSetup
    {
        public const string CaptureEnvironment = "BAR_PROMENADE_KIOSK_MENU_CAPTURE";
        public void Setup()
        {
#if UNITY_EDITOR
            if (Environment.GetEnvironmentVariable(CaptureEnvironment) == "1")
                Type.GetType("BarPromenade.Editor.CityMapArtReferenceExport, BarPromenade.Editor", true)
                    .GetMethod("FocusGameViewForCapture", Type.EmptyTypes).Invoke(null, null);
#endif
        }
    }

    internal static class CompactShelfMenuAssertions
    {
        internal static void Check(SupermarketShelfShopView view, bool hasAction, string descriptionKey = null,
            bool kioskChoices = false)
        {
            view.GetPanelRects(out Rect card, out Rect balance);
            Assert.That(card.width, Is.InRange(180f, kioskChoices ? 370f : 320f));
            Assert.That(card.height, Is.InRange(40f, kioskChoices ? 135f : 105f));
            Assert.That(balance.width, Is.InRange(100f, 170f));
            Assert.That(balance.height, Is.InRange(16f, 28f));
            var canvas = RetroUiTheme.CalculateCanvas(Screen.width, Screen.height);
            Rect viewport = canvas.ViewportRect;
            Assert.That(card.xMin, Is.EqualTo(viewport.xMin + 6f).Within(.1f));
            Assert.That(card.yMax, Is.EqualTo(viewport.yMax - 6f).Within(.1f));
            Assert.That(balance.xMax, Is.EqualTo(viewport.xMax - 6f).Within(.1f));
            Assert.That(balance.yMin, Is.EqualTo(viewport.yMin + 6f).Within(.1f));
            Assert.That(card.Overlaps(balance), Is.False);
            Assert.That((card.width * card.height + balance.width * balance.height) /
                (viewport.width * viewport.height), Is.LessThan(kioskChoices ? .23f : .15f),
                "The common shop panels must leave most of the actual world view clear.");
            bool Blocks(Vector2 logical)
            {
                Vector2 screen = canvas.LogicalToScreen(logical);
                return view.ContainsPointerBlockingWorldSelection(new Vector2(screen.x, canvas.ScreenHeight - screen.y));
            }
            Assert.That(Blocks(card.center), Is.True);
            Assert.That(Blocks(balance.center), Is.True);
            Assert.That(Blocks(card.min + Vector2.one), Is.True);
            Assert.That(Blocks(balance.max - Vector2.one), Is.True,
                "Actual viewport corner panels remain clickable outside the centered640 canvas.");
            Assert.That(Blocks(new Vector2(350f, 52f)), Is.False,
                "An empty part of the former full-width header must allow world selection.");
            Assert.That(Blocks(new Vector2(580f, 320f)), Is.False,
                "An empty part of the former full-width footer must allow world selection.");
            Assert.That(view.TryGetActionRects(out Rect confirm, out Rect exit), Is.True);
            bool Inside(Rect button) => button.width > 0f && button.height > 0f &&
                card.Contains(new Vector2(button.xMin + .1f, button.yMin + .1f)) &&
                card.Contains(new Vector2(button.xMax - .1f, button.yMax - .1f));
            Assert.That(Inside(exit), Is.True, "Exit remains inside the visible compact card.");
            Assert.That(Blocks(exit.center), Is.True);
            if (hasAction)
            {
                Assert.That(Inside(confirm), Is.True);
                Assert.That(confirm.Overlaps(exit), Is.False);
                Assert.That(Blocks(confirm.center), Is.True);
            }
            else Assert.That(confirm.width * confirm.height, Is.Zero, "A silent seller has no hidden confirmation hit region.");
            Assert.That(view.TryGetNavigationRects(out Rect left, out Rect right), Is.True);
            Assert.That(left.width, Is.LessThanOrEqualTo(24f));
            Assert.That(left.height, Is.LessThanOrEqualTo(30f));
            Assert.That(Blocks(left.center) && Blocks(right.center), Is.True);
            if (kioskChoices)
            {
                Assert.That(Inside(left) && Inside(right), Is.True);
                Rect previous = left;
                for (int index = 0; index < 5; index++)
                {
                    Assert.That(view.TryGetChoiceRect(index, out Rect choice), Is.True);
                    Assert.That(Inside(choice) && Blocks(choice.center), Is.True);
                    Assert.That(choice.xMin, Is.GreaterThan(previous.xMax));
                    Assert.That(choice.xMax, Is.LessThan(right.xMin));
                    Assert.That(choice.yMin, Is.EqualTo(left.yMin));
                    previous = choice;
                }
                Assert.That(view.TryGetChoiceRect(5, out _), Is.False);
                Assert.That(exit.yMax, Is.LessThan(left.yMin));
            }
            else Assert.That(left.Overlaps(card) || left.Overlaps(balance) || right.Overlaps(card) || right.Overlaps(balance), Is.False);
            CheckDescription(view, descriptionKey);
        }

        internal static void CheckDescription(SupermarketShelfShopView view, string descriptionKey, bool requirePaint = false)
        {
            if (string.IsNullOrEmpty(descriptionKey)) return;
            Assert.That(view.TryGetDescriptionRect(out Rect rect), Is.True);
            var style = (GUIStyle)typeof(SupermarketShelfShopView).GetField("descriptionStyle",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(view);
            if (style == null)
            {
                Assert.That(requirePaint, Is.False, "The native UI frame must initialize the actual description style.");
                return;
            }
            Assert.That(style.wordWrap, Is.True, "Catalog descriptions must wrap inside the compact card.");
            float needed = style.CalcHeight(new GUIContent(LocalizationService.Get(descriptionKey)), rect.width);
            Assert.That(needed, Is.LessThanOrEqualTo(rect.height + .5f),
                descriptionKey + " needs its complete second line inside the actual draw rectangle.");
        }
    }

    public sealed partial class CityTerracePilotPlayModeTests
    {
        [UnityTest]
        public IEnumerator LiveCity_RidgeKioskSideWindowKeepsMenuOnRefusedTalk()
        {
            yield return LoadProductionCity();
            if (!GameSessionState.IsGameTimeRunning) GameSessionState.TryStartGameTimeAt(720);
            var station = city.World.RidgeRoot.transform.Find("Ridge Kiosk").GetComponent<RidgeKioskStation>();
            var hero = city.Player.Interactor;
            var animation = hero.GetComponent<PlayerAnimatedInteractionController>();
            var motor = city.Player.Motor;
            var follow = city.Camera.GetComponent<PlayerCameraFollow>();
            var hud = UnityEngine.Object.FindAnyObjectByType<IntoxicationHudView>();
            bool hudWasVisible = hud.Visible;
            try
            {
                // From the side the jamb hides the seller's head, but the hatch is in reach.
                motor.Teleport(station.transform.TransformPoint(new Vector3(1.8f, PlayerFactory.GroundedRootOffset, 1.60f)));
                Physics.SyncTransforms();
                Vector3 eye = hero.transform.position + Vector3.up * 1.5f;
                Assert.That(Physics.Linecast(eye, station.Vendor.Actor.Head.position, out var hit, ~0,
                    QueryTriggerInteraction.Ignore), Is.True);
                Assert.That(hit.collider.name, Is.EqualTo("Window jamb"));
                Assert.That(station.CanReach(hero), Is.True);
                Assert.That(station.Vendor.CanInteract(hero), Is.True);

                // Stand on the apron for the staged walk, and refuse its first attempt.
                motor.Teleport(station.transform.TransformPoint(new Vector3(1f, PlayerFactory.GroundedRootOffset, 2.22f)));
                Physics.SyncTransforms();
                Assert.That(station.Menu.Open(station, hero), Is.True);
                yield return null; yield return null;
                var menuPosition = follow.FixedBasePosition;
                animation.enabled = false;
                Assert.That(station.Menu.ConfirmSelection(), Is.False);
                Assert.That(station.Menu.IsVisible && BarMinigameModalLock.IsAnyLocked, Is.True);
                Assert.That(station.Menu.SelectedFocus, Is.EqualTo(RidgeKioskFocus.Vendor));
                Assert.That(Vector3.Distance(follow.FixedBasePosition, menuPosition), Is.LessThan(.025f));
                Assert.That(hero.InputEnabled || motor.InputEnabled || hud.Visible, Is.False);
                animation.enabled = true;
                yield return null; yield return null;
                Assert.That(station.Menu.ConfirmSelection(), Is.True);
                Assert.That(station.Vendor.Session.IsActive, Is.True);
                Assert.That(station.Menu.IsOpen, Is.False);
                station.Vendor.Session.RestoreImmediate();
                Assert.That(BarMinigameModalLock.IsAnyLocked, Is.False);
                Assert.That(hero.InputEnabled && motor.InputEnabled, Is.True);
                Assert.That(hud.Visible, Is.EqualTo(hudWasVisible));
            }
            finally
            {
                animation.enabled = true;
                station.Menu.Close();
                station.Vendor.Session.RestoreImmediate();
            }
        }

        [UnityTest, PrebuildSetup(typeof(KioskMenuCaptureSetup))]
        public IEnumerator LiveCity_EatsTwoKioskPiesFromInventory()
        {
            var input = new InputTestFixture();
            input.Setup();
            bool previousFocus = GameInput.MovementFocused;
            try
            {
                Mouse mouse = InputSystem.AddDevice<Mouse>();
                mouse.MakeCurrent();
                yield return LoadProductionCity();
                GameInput.HandleApplicationFocus(true);
                Time.captureDeltaTime = .1f;
                var player = city.Player;
                var inventory = city.Inventory;
                var eating = player.GameObject.GetComponent<PlayerPieEatingController>();
                var station = city.World.RidgeRoot.transform.Find("Ridge Kiosk").GetComponentInChildren<RidgeKioskStation>();
                var menu = station.Menu;
                var receipt = WorldItemFoundScreen.For(player.Interactor);
                var site = CityKioskSites.ForLayout(city.Layout).Sites.First(x => x.IsRidge);
                player.Motor.Teleport(site.Approach + Vector3.up * PlayerFactory.GroundedRootOffset);
                Physics.SyncTransforms();
                yield return null;
                Assert.That(GameSessionState.IsInventoryItemEquipped(InventoryItemId.Scarf), Is.False);
                const InventoryItemId pie = InventoryItemId.PotatoPirozhok;
                GameSessionState.UpdateNeeds(17, GameSessionState.StressLevel);
                Assert.That(menu.Open(station, player.Interactor), Is.True);
                Assert.That(menu.Select((int)RidgeKioskFocus.Pie), Is.True);
                for (int purchase = 0; purchase < 2; purchase++)
                {
                    yield return null;
                    yield return null;
                    Assert.That(menu.ConfirmSelection(), Is.True);
                    yield return WaitForKiosk(() => receipt.IsShowing, "Pie receipt did not appear.");
                    Assert.That(receipt.Dismiss(), Is.True);
                    yield return WaitForKiosk(() => !receipt.IsPresenting, "Pie receipt did not close.");
                }
                menu.Close();
                for (int remaining = 2; remaining > 0; remaining--)
                {
                    Assert.That(inventory.Open(), Is.True);
                    inventory.SelectItem(GameSessionState.InventoryItems.ToList().FindIndex(stack => stack.ItemId == pie));
                    yield return null;
                    yield return null;
                    Assert.That(inventory.SelectedStack.Count, Is.EqualTo(remaining));
                    Assert.That(inventory.CanUseSelected, Is.True, $"Eat disabled with {remaining} left, " +
                        $"hunger={GameSessionState.HungerLevel}, grounded={player.Motor.IsGrounded}, " +
                        $"head={Player3DHeadVisibility.IsHeadDrawn(((Player3DCharacterPresentation)player.Visual).Registry)}, " +
                        $"context={player.GameObject.GetComponent<PlayerAnimatedInteractionController>().IsActive}.");
                    if (Application.isBatchMode)
                        Assert.That(inventory.UseSelected(), Is.True);
                    else
                    {
                        var canvas = RetroUiTheme.CalculateCanvas(Screen.width, Screen.height);
                        Vector2 point = canvas.LogicalToScreen(new Vector2(560f, 243f));
                        foreach (ushort buttons in new ushort[] { 0, 1, 0 })
                        {
                            InputSystem.QueueStateEvent(mouse, new MouseState {
                                position = new Vector2(point.x, Screen.height - point.y), buttons = buttons });
                            yield return null;
                            yield return null;
                        }
                    }
                    yield return WaitForKiosk(() => !inventory.IsOpen, "Clicking Eat did not close the inventory.");
                    yield return WaitForKiosk(() => eating.BitesPresented == 1, "Pie did not reach first bite.");
                    Assert.That(GameSessionState.HungerLevel, Is.Zero);
                    yield return WaitForKiosk(() => player.Motor.InputEnabled, "Eating did not release movement.");
                    Assert.That(eating.BitesPresented, Is.EqualTo(3));
                    Assert.That(GameSessionState.GetInventoryItemCount(pie), Is.EqualTo(remaining - 1));
                }
            }
            finally
            {
                GameInput.HandleApplicationFocus(previousFocus);
                input.TearDown();
            }
        }

        [UnityTest, PrebuildSetup(typeof(KioskMenuCaptureSetup)), Timeout(240000)]
        public IEnumerator LiveCity_KioskMenuUsesOneEntryAndFiveFocusedTargets()
        {
            var input = new InputTestFixture(); input.Setup();
            var keyboard = InputSystem.AddDevice<Keyboard>(); keyboard.MakeCurrent();
            var mouse = InputSystem.AddDevice<Mouse>();
            bool previousFocus = GameInput.MovementFocused;
            var cursorOwner = new object();
            bool capture = Environment.GetEnvironmentVariable(KioskMenuCaptureSetup.CaptureEnvironment) == "1";
            RidgeKioskMenuController activeMenu = null;
            WorldItemFoundScreen receipt = null;
            try
            {
                GameCursor.Capture(cursorOwner, CursorLockMode.Locked, false, 0);
                if (capture) Assert.That(Application.isBatchMode, Is.False, "The review includes the real menu UI.");
                yield return LoadProductionCity();
                GameInput.HandleApplicationFocus(true);
                var hero = city.Player.Interactor;
                var motor = city.Player.Motor;
                var follow = city.Camera.GetComponent<PlayerCameraFollow>();
                receipt = WorldItemFoundScreen.For(hero);
                Assert.That(receipt && receipt.IsInitialized, Is.True);
                if (!GameSessionState.IsGameTimeRunning) GameSessionState.TryStartGameTimeAt(720);
                city.Weather.enabled = false;
                follow.SetOrbitInputEnabled(false);
                var sites = CityKioskSites.ForLayout(city.Layout).Sites;
                Assert.That(sites.Count, Is.EqualTo(3));
                InventoryItemId?[] order = { null, InventoryItemId.PotatoPirozhok, InventoryItemId.BeerCan,
                    InventoryItemId.VodkaBottle, InventoryItemId.CigarettePack };
                const int cigaretteIndex = (int)RidgeKioskFocus.Cigarettes;
                int siteIndex = 0;
                foreach (var site in sites)
                {
                    Transform kiosk = (site.IsRidge ? city.World.RidgeRoot : city.World.Root).transform.Find(
                        site.IsRidge ? "Ridge Kiosk" : "Kiosk " + site.StableId);
                    var station = kiosk.GetComponentInChildren<RidgeKioskStation>();
                    Assert.That(station, Is.Not.Null);
                    var pack = station.Offers[cigaretteIndex - 1];
                    Assert.That(pack.ItemId, Is.EqualTo(InventoryItemId.CigarettePack));
                    Assert.That(pack.TryGetWorldBounds(out Bounds packBounds), Is.True);
                    Assert.That(packBounds.size.y, Is.EqualTo(.087f).Within(.001f));
                    Assert.That(packBounds.min.y, Is.EqualTo(pack.transform.position.y).Within(.001f));
                    activeMenu = station.Menu;
                    Assert.That(activeMenu, Is.Not.Null);
                    motor.Teleport(site.Approach + Vector3.up * PlayerFactory.GroundedRootOffset);
                    hero.transform.rotation = Quaternion.LookRotation(-kiosk.forward);
                    Vector3 eye = site.Approach + site.Rotation * new Vector3(.37f, 1.53f, .65f);
                    follow.SetFixedPose(eye, Quaternion.LookRotation(station.InteractionPosition - eye), 59f);
                    var previousCamera = new Pose(follow.FixedBasePosition, follow.FixedBaseRotation);
                    float previousFov = follow.FixedBaseFieldOfView;
                    var previousFixedFocus = new FixedCameraFocus(12f, 8f, .8f, .3f);
                    follow.SetFixedFocus(previousFixedFocus);
                    Vector3 feet = hero.transform.position;
                    Physics.SyncTransforms();
                    yield return null; yield return null;
                    Assert.That(hero.ActiveInteractable, Is.SameAs(station));
                    Assert.That(kiosk.GetComponentsInChildren<MonoBehaviour>(true).OfType<IInteractable>()
                        .Where(action => action.CanInteract(hero)).Distinct().ToArray(), Is.EqualTo(new IInteractable[] { station }),
                        "Goods and the seller must not compete with the one window entry.");
                    foreach (Vector3 target in station.Offers.Select(offer => offer.InteractionPosition)
                        .Prepend(station.Vendor.Actor.Head.position))
                    {
                        follow.SetFixedPose(eye, Quaternion.LookRotation(target - eye), 59f);
                        yield return null; yield return null;
                        Assert.That(hero.ActiveInteractable, Is.SameAs(station), "Looking at a sample or seller still selects the single kiosk entry.");
                    }
                    follow.SetFixedPose(previousCamera.position, previousCamera.rotation, previousFov);
                    follow.SetFixedFocus(previousFixedFocus);

                    input.Press(keyboard.eKey);
                    yield return null; yield return null;
                    Assert.That(activeMenu.IsOpen, Is.True);
                    Assert.That(activeMenu.SelectedIndex, Is.Zero);
                    Assert.That(activeMenu.SelectedItemId, Is.Null);
                    Assert.That(activeMenu.IsReceiptOpen, Is.False);
                    Assert.That(station.Vendor.HasDialogue && station.Vendor.Session.IsActive, Is.False,
                        "Opening E cannot start a conversation or purchase.");
                    input.Release(keyboard.eKey);
                    yield return null; yield return null;
                    Assert.That(hero.InputEnabled || motor.InputEnabled, Is.False);
                    Assert.That(city.Player.PresentationVisibility.RenderersHidden, Is.False,
                        "This menu does not replace or hide the production hero.");
                    CompactShelfMenuAssertions.Check(activeMenu.View, station.Vendor.HasDialogue, kioskChoices: true);
                    Assert.That(activeMenu.View.TryGetNavigationRects(out Rect initialLeft, out Rect initialRight), Is.True);
                    Assert.That(activeMenu.View.TryGetChoiceRect(3, out Rect initialVodka), Is.True);
                    if (capture && site.IsRidge)
                    {
                        yield return CaptureShopMenuFrame("01-vendor");
                        CheckKioskChoiceLabels(activeMenu);
                    }
                    for (int selected = 1; selected < order.Length; selected++)
                    {
                        input.Press(keyboard.rightArrowKey); yield return null;
                        input.Release(keyboard.rightArrowKey); yield return null;
                        Assert.That(activeMenu.SelectedIndex, Is.EqualTo(selected));
                        Assert.That(activeMenu.SelectedItemId, Is.EqualTo(order[selected]));
                        CompactShelfMenuAssertions.Check(activeMenu.View, true, activeMenu.SelectedOffer.DescriptionLocalizationKey, kioskChoices: true);
                        Assert.That(activeMenu.View.TryGetNavigationRects(out Rect left, out Rect right), Is.True);
                        Assert.That(left, Is.EqualTo(initialLeft));
                        Assert.That(right, Is.EqualTo(initialRight));
                        Assert.That(activeMenu.View.TryGetChoiceRect(3, out Rect vodka), Is.True);
                        Assert.That(vodka, Is.EqualTo(initialVodka));
                        Vector3 focus = city.Camera.WorldToViewportPoint(activeMenu.SelectedFocusPosition);
                        Assert.That(focus.z, Is.GreaterThan(city.Camera.nearClipPlane));
                        Assert.That(focus.x, Is.InRange(.1f, .9f));
                        Assert.That(focus.y, Is.InRange(.12f, .88f));
                        Assert.That(Vector3.Distance(hero.transform.position, feet), Is.LessThan(.025f),
                            "Switching focus must not relocate the hero.");
                        if (capture && site.IsRidge)
                        {
                            yield return CaptureShopMenuFrame("0" + (selected + 1) + "-focus-" + selected);
                            CompactShelfMenuAssertions.CheckDescription(activeMenu.View, activeMenu.SelectedOffer.DescriptionLocalizationKey, true);
                        }
                    }
                    Assert.That(activeMenu.MoveSelection(1), Is.True);
                    Assert.That(activeMenu.SelectedIndex, Is.Zero);
                    if (!station.Vendor.HasDialogue)
                    {
                        CompactShelfMenuAssertions.Check(activeMenu.View, false, kioskChoices: true);
                        Assert.That(activeMenu.ConfirmSelection(), Is.False);
                        Assert.That(activeMenu.IsOpen, Is.True, "A silent vendor remains a selectable view without new speech.");
                    }

                    siteIndex++;
                    int purchaseIndex = site.IsRidge ? cigaretteIndex : siteIndex;
                    activeMenu.Select(purchaseIndex);
                    yield return null; yield return null;
                    if (capture && site.IsRidge)
                    {
                        Assert.That(GameCursor.ApplicationFocused, Is.True);
                        Assert.That(GameInput.CanRead(GameInputContext.Menu), Is.True);
                        Assert.That(Mouse.current, Is.SameAs(mouse));
                        int cashBeforeSelection = GameSessionState.CashBalance;
                        yield return ClickKioskChoice(mouse, activeMenu, initialVodka, 3);
                        yield return ClickKioskChoice(mouse, activeMenu, initialLeft, 2);
                        Assert.That(GameSessionState.CashBalance, Is.EqualTo(cashBeforeSelection));
                        Assert.That(activeMenu.IsReceiptOpen, Is.False);
                        Assert.That(activeMenu.View.TryGetChoiceRect(purchaseIndex, out Rect purchaseChoice), Is.True);
                        yield return ClickKioskChoice(mouse, activeMenu, purchaseChoice, purchaseIndex);
                    }
                    InventoryItemId item = order[purchaseIndex].Value;
                    int cash = GameSessionState.CashBalance, count = GameSessionState.GetInventoryItemCount(item);
                    Assert.That(SupermarketProductCatalog.TryGetOffer(RetailStock.RidgeKiosk, item, out var offer), Is.True);
                    if (item == InventoryItemId.CigarettePack) Assert.That(offer.Price, Is.EqualTo(8));
                    input.Press(keyboard.eKey); yield return null;
                    input.Release(keyboard.eKey); yield return null;
                    Assert.That(activeMenu.IsReceiptOpen && receipt.IsPresenting, Is.True);
                    Assert.That(activeMenu.View.TryGetActionRects(out _, out _), Is.False,
                        "Only the shared receipt exposes actions while it owns the screen.");
                    Assert.That(activeMenu.View.TryGetChoiceRect(0, out _), Is.False);
                    Assert.That(activeMenu.ConfirmSelection(), Is.False, "Only one sale is permitted per receipt.");
                    Assert.That(GameSessionState.CashBalance, Is.EqualTo(cash - offer.Price));
                    Assert.That(GameSessionState.GetInventoryItemCount(item), Is.EqualTo(count + 1));
                    Assert.That(activeMenu.Select(0), Is.False, "The receipt owns navigation until it closes.");
                    yield return WaitForKiosk(() => receipt.IsShowing, "The shared 3D receipt did not settle.");
                    if (capture && site.IsRidge) yield return CaptureShopMenuFrame("06-cigarettes-receipt");
                    Assert.That(receipt.Dismiss(), Is.True);
                    Assert.That(activeMenu.ConfirmSelection(), Is.False);
                    yield return WaitForKiosk(() => !receipt.IsPresenting, "Closing the receipt did not return to the kiosk.");
                    yield return null; yield return null;
                    Assert.That(activeMenu.IsOpen && BarMinigameModalLock.IsAnyLocked, Is.True);
                    Assert.That(activeMenu.SelectedIndex, Is.EqualTo(purchaseIndex));
                    CompactShelfMenuAssertions.Check(activeMenu.View, true, activeMenu.SelectedOffer.DescriptionLocalizationKey, kioskChoices: true);
                    Assert.That(GameSessionState.CashBalance, Is.EqualTo(cash - offer.Price));
                    Assert.That(GameSessionState.GetInventoryItemCount(item), Is.EqualTo(count + 1));

                    input.Press(keyboard.escapeKey); yield return null;
                    input.Release(keyboard.escapeKey); yield return null; yield return null;
                    Assert.That(activeMenu.IsOpen || BarMinigameModalLock.IsAnyLocked || city.PauseMenu.IsOpen, Is.False);
                    Assert.That(hero.InputEnabled && motor.InputEnabled, Is.True);
                    Assert.That(Vector3.Distance(follow.FixedBasePosition, previousCamera.position), Is.LessThan(.001f));
                    Assert.That(Quaternion.Angle(follow.FixedBaseRotation, previousCamera.rotation), Is.LessThan(.01f));
                    Assert.That(follow.FixedBaseFieldOfView, Is.EqualTo(previousFov).Within(.001f));
                    Assert.That(follow.FixedFocus, Is.EqualTo(previousFixedFocus));
                    Assert.That(activeMenu.Open(station, hero), Is.True);
                    Assert.That(activeMenu.SelectedIndex, Is.Zero, "Every fresh visit starts on the seller.");
                    activeMenu.enabled = false;
                    Assert.That(activeMenu.IsOpen || BarMinigameModalLock.IsAnyLocked, Is.False);
                    Assert.That(hero.InputEnabled && motor.InputEnabled, Is.True);
                    activeMenu.enabled = true;
                    follow.ClearFixedFocus(); follow.ClearFixedPose();
                }

                var ridge = city.World.RidgeRoot.transform.Find("Ridge Kiosk").GetComponentInChildren<RidgeKioskStation>();
                motor.Teleport(CityKioskSites.ForLayout(city.Layout).Sites.Single(site => site.IsRidge).Approach +
                    Vector3.up * PlayerFactory.GroundedRootOffset);
                Physics.SyncTransforms(); yield return null;
                activeMenu = ridge.Menu;
                Assert.That(activeMenu.Open(ridge, hero), Is.True);
                yield return null; yield return null;
                Assert.That(activeMenu.ConfirmSelection(), Is.True);
                Assert.That(activeMenu.IsOpen, Is.False);
                Assert.That(ridge.Vendor.Session.IsActive, Is.True, "The existing staged dialogue takes ownership after the menu releases it.");
                yield return WaitForKiosk(() => ridge.Vendor.Session.IsChoosing, "The existing conversation did not reach its choice.");
                if (capture) yield return CaptureShopMenuFrame("07-existing-vendor-dialogue");
                ridge.Vendor.Session.RestoreImmediate();
                yield return null; yield return null;
                Assert.That(BarMinigameModalLock.IsAnyLocked, Is.False);
                Assert.That(hero.InputEnabled && motor.InputEnabled, Is.True);
                Assert.That(receipt.IsPresenting, Is.False);
            }
            finally
            {
                if (receipt && receipt.IsPresenting) receipt.Abandon();
                if (activeMenu) activeMenu.Close();
                if (city)
                {
                    foreach (var vendor in city.World.Root.GetComponentsInChildren<RidgeKioskVendor>().Concat(
                                 city.World.RidgeRoot.GetComponentsInChildren<RidgeKioskVendor>()))
                        vendor.Session?.RestoreImmediate();
                    city.Camera.GetComponent<PlayerCameraFollow>().ClearFixedPose();
                }
                GameCursor.Release(cursorOwner);
                GameInput.HandleApplicationFocus(previousFocus);
                input.TearDown();
            }
        }

        private static void CheckKioskChoiceLabels(RidgeKioskMenuController menu)
        {
            IWorldShelfChoiceMenu choices = menu;
            var style = (GUIStyle)typeof(SupermarketShelfShopView).GetField("choiceStyle",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(menu.View);
            Assert.That(style, Is.Not.Null);
            for (int index = 0; index < choices.ChoiceCount; index++)
            {
                Assert.That(menu.View.TryGetChoiceRect(index, out Rect button), Is.True);
                string label = LocalizationService.Get(choices.GetChoiceNameKey(index));
                Assert.That(style.CalcSize(new GUIContent(label)).x, Is.LessThanOrEqualTo(button.width - 2f), label);
            }
        }

        private static IEnumerator ClickKioskChoice(Mouse mouse, RidgeKioskMenuController menu, Rect button, int expectedIndex)
        {
            RetroUiCanvas canvas = RetroUiTheme.CalculateCanvas(Screen.width, Screen.height);
            Vector2 pixel = canvas.LogicalToScreen(button.center);
            Vector2 position = new Vector2(pixel.x, Screen.height - pixel.y);
            foreach (ushort buttons in new ushort[] { 0, 1, 0 })
            {
                InputSystem.QueueStateEvent(mouse, new MouseState { position = position, buttons = buttons });
                yield return null;
                int revision = menu.View.PaintRevision;
                yield return WaitForKiosk(() => menu.View.PaintRevision != revision, "The kiosk did not paint the pointer state.");
            }
            yield return WaitForKiosk(() => menu.SelectedIndex == expectedIndex, "The kiosk click did not change the world focus.");
        }

        internal static IEnumerator CaptureShopMenuFrame(string name)
        {
            string path = Path.GetFullPath(Path.Combine("Captures", "KioskMenu", name + ".png"));
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            DateTime before = File.Exists(path) ? File.GetLastWriteTimeUtc(path) : DateTime.MinValue;
            ScreenCapture.CaptureScreenshot(path);
            yield return WaitForKiosk(() => File.Exists(path) && File.GetLastWriteTimeUtc(path) > before &&
                new FileInfo(path).Length > 1000, "The real Game view did not capture kiosk menu " + name);
        }
    }
}
