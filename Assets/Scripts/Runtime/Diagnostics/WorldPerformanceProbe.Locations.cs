#if BP_GRAPHICS_BENCH && !UNITY_EDITOR
using System;
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;

namespace BarPromenade
{
    internal sealed partial class WorldPerformanceProbe
    {
        private static void Require(bool value, string action)
        {
            if (!value) throw new InvalidOperationException(action);
        }

        private IEnumerator Route()
        {
            switch (route)
            {
                case "opening": case "sleep": case "poppy":
                    yield return Dream();
                    yield break;
                case "story": case "standard": case "endless": case "crane": case "lab":
                    yield return CombatRoute();
                    yield break;
                case "menu":
                    yield return Frames("menu_first", 240);
                    yield return Frames("menu_repeat", 420);
                    yield break;
                case "hall": case "pawn":
                    GameSessionState.BeginNewGame();
                    GameSessionState.TryStartGameTimeFromWake();
                    string room = route == "hall" ? SceneIds.CityHallInterior : SceneIds.PawnshopInterior;
                    Mark("Load");
                    if (route == "hall") GameSessionState.EnterCityHall();
                    else GameSessionState.EnterPawnshop();
                    yield return SceneManager.LoadSceneAsync(room);
                    yield return Arrive("Activate", room);
                    yield return Look();
                    yield return Walk();
                    yield break;
            }

            var location = route switch
            {
                "VillageNight" => NewGameLocation.AlpineVillage,
                "ring" => NewGameLocation.City,
                _ => (NewGameLocation)Enum.Parse(typeof(NewGameLocation), route)
            };
            int minute = route switch
            {
                "VillageNight" => 1200, "Church" => 630, "Bar" => 1260, "Ridge" => 1190, _ => 720
            };
            Mark("Load");
            Require(NewGameStartService.TryStart(location, minute), route);
            yield return Arrive("Load", NewGameLocationCatalog.SceneName(location));
            if (route == "ring")
            {
                yield return RoundTrip();
                yield break;
            }
            yield return Look();
            if (location == NewGameLocation.Home) yield return HomeViews();
            else yield return Walk();
            if (location is NewGameLocation.AlpineVillage or NewGameLocation.MountainRoad or
                NewGameLocation.Bar or NewGameLocation.Ridge)
            {
                Mark("live");
                double until = Now + 6;
                while (Now < until) yield return null;
            }
            if (location == NewGameLocation.Stairwell) yield return VisitHome();
            if (location is NewGameLocation.Home or NewGameLocation.Supermarket or NewGameLocation.City)
            {
                var inventory = FindAnyObjectByType<InventoryController>();
                var journal = FindAnyObjectByType<JournalController>();
                var pause = FindAnyObjectByType<PauseMenuController>();
                Require(inventory && inventory.Open(), "inventory");
                yield return Frames("inventory", 160);
                inventory.Close();
                yield return Frames("ui_gap", 18);
                Require(journal && journal.Open(), "journal");
                yield return Frames("journal", 160);
                journal.Close();
                yield return Frames("ui_gap", 18);
                Require(pause && pause.Open(), "pause");
                yield return Frames("pause", 160);
                pause.Cancel();
                yield return Frames("ui_back", 95);
            }
        }

        private IEnumerator Arrive(string name, string destination) =>
            WaitFor(name, () => Free && SceneManager.GetActiveScene().name == destination, 130);

        private IEnumerator Look()
        {
            yield return Frames("first", 32);
            var view = Camera.main;
            if (!view) view = FindAnyObjectByType<Camera>();
            yield return Frames("idle", 240);
            yield return Pan("pan1", view);
            yield return Pan("pan2", view);
            yield return Frames("settle", 100);
        }

        private IEnumerator Walk()
        {
            var keyboard = Keyboard.current;
            var motor = FindAnyObjectByType<PlayerMotor>();
            Require(keyboard != null && motor, "Walk devices");
            Vector3 origin = motor.transform.position;
            Mark("walk");
            foreach (Key key in new[] { Key.W, Key.D, Key.W })
            {
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(key));
                double until = Now + 1.05;
                while (Now < until) yield return null;
            }
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            yield return null;
            Debug.Log($"WORLD WALK {origin} => {motor.transform.position}");
            yield return Frames("after_walk", 150);
        }

        private IEnumerator HomeViews()
        {
            var home = FindAnyObjectByType<HomeInteriorRoot>();
            var b = home.Layout.BathroomBounds;
            Vector3 bathroom = new Vector3(b.xMin + .64f, PlayerFactory.GroundedRootOffset, b.yMin + 1.1f);
            home.Player.Motor.Teleport(bathroom);
            home.FixedCamera.ReapplyActiveShot();
            home.DayNight.RefreshImmediate();
            yield return Frames("bath_enter", 20);
            yield return Frames("bath", 200);
            var c = home.BalconyLayout.BalconyCameraActivationBounds.center;
            home.Player.Motor.Teleport(new Vector3(c.x, PlayerFactory.GroundedRootOffset, c.y));
            home.FixedCamera.ReapplyActiveShot();
            home.DayNight.RefreshImmediate();
            yield return Frames("balcony_enter", 20);
            yield return Frames("balcony", 200);
            home.Player.Motor.Teleport(bathroom);
            home.FixedCamera.ReapplyActiveShot();
            yield return Frames("bath_back", 40);
            for (int day = 1; day <= 7; day++)
            {
                string phaseName = "home_day_" + day;
                Mark(phaseName);
                Require(home.DebugWindow.Open(), "Day selection");
                if (home.ApartmentDays.AppliedDayNumber != day) home.DebugWindow.TrySetHomeAppearance(day);
                home.DebugWindow.Close();
                Require(home.ApartmentDays.AppliedDayNumber == day, phaseName);
                yield return Frames(phaseName, 110);
            }
        }

        private IEnumerator VisitHome()
        {
            var original = FindAnyObjectByType<StairwellInteriorRoot>();
#if SURFACE_CACHE
            var scope = Rendering.InteriorSurfaceCacheGi.Current;
            int contributors = scope ? scope.ContributorCount : 0;
#endif
            Mark("door_home");
            Require(SceneTransitionService.RequestDoorLoad(SceneIds.HomeInterior,
                DoorTransitionDirection.EnterApartment), phase);
            yield return Arrive(phase, SceneIds.HomeInterior);
            yield return Frames("visit_home", 210);
#if SURFACE_CACHE
            Require(!Rendering.InteriorSurfaceCacheGi.Current, "Dormant GI owner");
#endif
            Mark("door_stair");
            Require(SceneTransitionService.RequestDoorLoad(SceneIds.StairwellInterior,
                DoorTransitionDirection.ExitApartment), phase);
            GameSessionState.PrepareStairwellArrival(StairwellArrivalKind.ApartmentDoor);
            yield return Arrive(phase, SceneIds.StairwellInterior);
            yield return Frames("return_stair", 240);
            Require(original == FindAnyObjectByType<StairwellInteriorRoot>(), "Resident replaced");
#if SURFACE_CACHE
            if (SystemInfo.supportsComputeShaders)
            {
                Require(scope && scope == Rendering.InteriorSurfaceCacheGi.Current &&
                    contributors > 0 && scope.ContributorCount == contributors &&
                    scope.IsForCamera(original.CameraFollow.Camera), "Resume GI");
                Debug.Log($"WORLD GI resumed contributors={contributors}");
            }
#endif
        }

        private IEnumerator RoundTrip()
        {
            yield return Frames("city_ready", 80);
            for (int i = 0; i < 2; i++)
            {
                Mark("door_in" + i);
                Require(SceneTransitionService.RequestDoorLoad(SceneIds.CityHallInterior,
                    DoorTransitionDirection.EnterBuilding), phase);
                GameSessionState.EnterCityHall();
                yield return Arrive(phase, SceneIds.CityHallInterior);
                yield return Frames("hall" + i, 220);
                Mark("door_out" + i);
                Require(SceneTransitionService.RequestDoorLoad(SceneIds.City,
                    DoorTransitionDirection.ExitBuilding), phase);
                GameSessionState.PrepareCityHallReturn();
                yield return Arrive(phase, SceneIds.City);
                yield return Frames("back" + i, 220);
            }
            int index = 0;
            foreach (var area in new[] { GameAreaId.MountainRoad, GameAreaId.AlpineVillage,
                         GameAreaId.MountainRoad, GameAreaId.City })
            {
                string tag = $"area_{area}_{index++}";
                Mark(tag);
                Require(AreaTravelService.Request(area), tag);
                yield return Arrive(tag, AreaSceneCatalog.GetSceneName(area));
                yield return Frames("ready_" + tag, 170);
            }
        }
    }
}
#endif
