#if BP_GRAPHICS_BENCH && !UNITY_EDITOR
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;

namespace BarPromenade
{
    internal sealed partial class WorldPerformanceProbe
    {
        private IEnumerator Dream()
        {
            if (route == "sleep")
            {
                GameSessionState.BeginNewGame("audit-sleep");
                GameSessionState.TryStartGameTimeAt(7 * 60);
                GameSessionState.PrepareHomeArrival(HomeArrivalKind.Normal);
                GameSessionState.EnterHome();
                Mark("sleep_load");
                yield return SceneManager.LoadSceneAsync(SceneIds.HomeInterior);
                var home = FindAnyObjectByType<HomeInteriorRoot>();
                yield return WaitFor("sleep_ready", () => home && home.IsInitialized && Free);
                home.Player.Motor.Teleport(home.BedInteractionPlan.EntryRootPosition + Vector3.right * .22f);
                home.Player.GameObject.transform.rotation = Quaternion.LookRotation(Vector3.right, Vector3.up);
                Physics.SyncTransforms();
                yield return Frames("sleep_before", 48);
                Require(home.Sleep.TryBegin(), "Sleep refused");
                yield return WaitFor("sleep_lie", () => home.Sleep.Phase == HomeSleepPhase.FaceHold, 30);
                yield return WaitFor("sleep_face", () => home.Sleep.Phase == HomeSleepPhase.Nightmare, 15);
                yield return WaitFor("sleep_nightmare", () => home.Sleep.Phase == HomeSleepPhase.Cut, 15);
                yield return WaitFor("sleep_montage", () => home.Sleep.Phase == HomeSleepPhase.Startle, 15);
                Require(GameSessionState.HomeSleepAppearanceActive && home.ApartmentDays.AppliedDayNumber == 7,
                    "Seventh apartment state");
                yield return WaitFor("sleep_startle", () => home.Sleep.Phase == HomeSleepPhase.Waking, 15);
                yield return WaitFor("sleep_recover", () => home.Sleep.Phase == HomeSleepPhase.Returning, 45);
                yield return WaitFor("sleep_return", () => home.Sleep.WaitingForStandUp, 30);
                yield return Frames("sleep_seated", 60);
                Require(home.Sleep.TryStandUp(), "Stand refused");
                yield return WaitFor("sleep_stand", () => !home.Sleep.IsActive, 20);
                yield return Frames("sleep_after", 120);
                yield break;
            }

            var background = InputSystem.settings.backgroundBehavior;
            bool oldFocus = GameCursor.ApplicationFocused;
            var keyboard = InputSystem.AddDevice<Keyboard>();
            var mouse = InputSystem.AddDevice<Mouse>();
            void SelectControls()
            {
                if (Keyboard.current != keyboard) keyboard.MakeCurrent();
                if (Mouse.current != mouse) mouse.MakeCurrent();
                if (!GameCursor.ApplicationFocused) GameCursor.SetApplicationFocused(true);
            }
            try
            {
                InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
                SelectControls();
                InputSystem.onAfterUpdate += SelectControls;
                yield return route == "opening" ? Prologue(keyboard) : Blackout(keyboard);
            }
            finally
            {
                InputSystem.onAfterUpdate -= SelectControls;
                InputSystem.RemoveDevice(mouse);
                InputSystem.RemoveDevice(keyboard);
                InputSystem.settings.backgroundBehavior = background;
                GameCursor.SetApplicationFocused(oldFocus);
            }
        }

        private IEnumerator Prologue(Keyboard keyboard)
        {
            var menu = FindAnyObjectByType<StartMenuRoot>();
            Mark("opening_load");
            Require(menu && menu.ConfirmSelection(), "Story start refused");
            yield return Arrive(phase, SceneIds.HomeInterior);
            var home = FindAnyObjectByType<HomeInteriorRoot>();
            yield return WaitFor("opening_set", () => home && home.IsInitialized && home.Sleep &&
                home.Sleep.PlayingOpeningDream, 20);
            var story = home.Sleep.OpeningDream;
            yield return WaitFor("opening_cabin", () => story.Phase == OpeningDreamPhase.Street, 140);
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W));
            yield return WaitFor("opening_street", () => story.StreetDistance > 37f, 48);
            yield return WaitFor("opening_street_far", () => home.InteractionPrompt.PromptKey ==
                "interaction.lodge_door.open", 60);
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            Require(story.TryOpenDoor(), "Lodge door");
            yield return WaitFor("opening_threshold", () => story.Phase == OpeningDreamPhase.Fall, 22);
            yield return WaitFor("opening_fall", () => story.Phase == OpeningDreamPhase.Contact, 50);
            yield return WaitFor("opening_contact", () => home.Sleep.Phase == HomeSleepPhase.OpeningAftershock, 15);
            yield return WaitFor("opening_startle", () => home.Sleep.Phase == HomeSleepPhase.Waking, 24);
            yield return WaitFor("opening_recover", () => home.Sleep.Phase == HomeSleepPhase.AwaitingStandUp, 45);
            yield return Frames("opening_seated", 60);
            Require(home.Sleep.TryStandUp(), "Opening stand");
            yield return WaitFor("opening_stand", () => !home.Sleep.IsActive, 20);
            yield return Frames("opening_after", 120);
        }

        private IEnumerator Blackout(Keyboard keyboard)
        {
            GameSessionState.BeginNewGame();
            GameSessionState.SetCitySeed(7311);
            GameSessionState.EnterBar(CityBar.DefaultHomeBarId);
            GameSessionState.TryStartGameTimeAt(23 * 60 + 58);
            Mark("poppy_bar_load");
            yield return SceneManager.LoadSceneAsync(SceneIds.BarInterior);
            var bar = FindAnyObjectByType<BarInteriorRoot>();
            Require(bar && bar.IsInitialized, "Bar not ready");
            bar.ArrivalPresentation?.Skip();
            GameSessionState.UpdateDrinkingProgress(119, DrinkId.Vodka, 4);
            Require(GameSessionState.TryOrderDrink(DrinkId.LightBeer, out var order).Succeeded &&
                GameSessionState.TryConsumeOrderedDrinkPortion(order, 1) && GameSessionState.BlackoutPending,
                "Blackout threshold");
            yield return WaitFor("poppy_counter", () => AlcoholBlackout.CrossingScene ||
                AlcoholBlackout.CompletedCuts > 0, 28);
            yield return WaitFor("poppy_city_load", () => AlcoholBlackout.CompletedCuts >= 1, 150);
            yield return WaitFor("poppy_street_1", () => AlcoholBlackout.CompletedCuts >= 2, 85);
            yield return WaitFor("poppy_street_2", () => AlcoholBlackout.FieldSeconds >= 0, 100);
            Require(AlcoholBlackout.FieldCamera && AlcoholBlackout.CompletedCuts == 3, "Poppy field");
            yield return WaitFor("poppy_field", () => AlcoholBlackout.FieldSeconds < 0, 48);
            var status = FindAnyObjectByType<IntoxicationStatusController>();
            yield return WaitFor("poppy_wake", () => status && AlcoholBlackout.IsStreetWake(status) &&
                !AlcoholBlackout.HoldsStreetStart(status) && status.Rise?.WaitingForStand == true, 65);
            Mark("poppy_stand");
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.E));
            yield return null;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            yield return WaitFor("poppy_stand", () => !GameSessionState.BlackoutPending, 30);
            Require(SceneManager.GetActiveScene().name == SceneIds.City && GameSessionState.IsHungover, "Street wake");
            yield return Frames("poppy_after", 180);
        }
    }
}
#endif
