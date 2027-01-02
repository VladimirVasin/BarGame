using System;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BarPromenade
{
    /// <summary>Starts a fresh session at a place, without performing a journey.</summary>
    public static class NewGameStartService
    {
        public const int MorningMinuteOfDay = 5 * 60;
        public const int StoryStartMinuteOfDay = 5 * 60;

        private static NewGameLocation pendingLocation = NewGameLocation.Count;
        private static string pendingOperationId = string.Empty;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            pendingLocation = NewGameLocation.Count;
            pendingOperationId = string.Empty;
        }

        public static bool TryStart(NewGameLocation location) => TryStart(location, MorningMinuteOfDay);

        /// <summary>The story clock stays at 05:00 until the sleeper wakes.</summary>
        public static bool TryStartStory()
        {
            if (SceneTransitionService.IsTransitioning ||
                SceneManager.GetActiveScene().name != SceneIds.MainMenu ||
                !Application.CanStreamedLevelBeLoaded(SceneIds.HomeInterior)) return false;

            ResetStatics();
            GameSessionState.BeginNewGame();
            GameSessionState.EnterHome();
            GameSessionState.PrepareHomeArrival(HomeArrivalKind.NewGameSleep);
            if (!GameSessionState.TryPrepareGameTimeAt(StoryStartMinuteOfDay) ||
                !SceneTransitionService.RequestCoveredLoad(SceneIds.HomeInterior))
            {
                GameSessionState.BeginNewGame("story_start_rejected");
                return false;
            }

            GameLog.Info("session", "new_game_story_selected",
                GameLog.Field("scene", SceneIds.HomeInterior),
                GameLog.Field("operation_id", SceneTransitionService.CurrentOperationId));
            return true;
        }

        public static bool TryStart(NewGameLocation location, int minuteOfDay)
        {
            // Availability is checked before any fresh-session or clock mutation.
            if (!NewGameLocationCatalog.IsAvailableAt(location, minuteOfDay) ||
                SceneTransitionService.IsTransitioning ||
                SceneManager.GetActiveScene().name != SceneIds.MainMenu)
                return false;

            string scene = NewGameLocationCatalog.SceneName(location);
            bool isArea = AreaSceneCatalog.TryGetArea(scene, out GameAreaId area);
            if (!Application.CanStreamedLevelBeLoaded(scene) ||
                (isArea && !Application.CanStreamedLevelBeLoaded(SceneIds.AreaLoading)))
                return false;

            // A real lot gives the bar its stable ID and an exterior
            // door to return to. The fallback interior ID has no city door.
            BuildingLot bar = location == NewGameLocation.Bar ? FindStartingBar() : null;
            if (location == NewGameLocation.Bar && bar == null)
                return false;

            ResetStatics();
            GameSessionState.BeginNewGame();
            // Reserve each unique source without charging or auto-equipping.
            // The pawnshop source also enables its specific street interaction.
            GameSessionState.TryCollectWorldItem(
                StairwellLabyrinthPuzzles.FlashlightSourceId, InventoryItemId.ChestFlashlight);
            GameSessionState.TryCollectWorldItem(
                GameSessionState.PawnshopPistolStock, InventoryItemId.CombatPistol);
            GameSessionState.PrepareDebugPistol();
            PrepareInteriorContext(location, bar);
            GameSessionState.TryStartGameTimeAt(minuteOfDay);

            bool accepted = isArea
                ? AreaTravelService.Request(area)
                : SceneTransitionService.RequestLoad(scene);
            if (!accepted)
            {
                // Failed confirmation leaves the launch card with a stopped,
                // fresh session, including any entry-dependent quest state.
                GameSessionState.BeginNewGame("new_game_start_rejected");
                return false;
            }

            if (scene == SceneIds.City || location == NewGameLocation.Bar ||
                location == NewGameLocation.SkiLodge)
            {
                pendingLocation = location;
                pendingOperationId = SceneTransitionService.CurrentOperationId;
            }

            GameLog.Info("session", "new_game_location_selected",
                GameLog.Field("location", location.ToString()),
                GameLog.Field("scene", scene),
                GameLog.Field("operation_id", SceneTransitionService.CurrentOperationId));
            return true;
        }

        private static void PrepareInteriorContext(NewGameLocation location, BuildingLot bar)
        {
            switch (location)
            {
                case NewGameLocation.Home:
                    GameSessionState.EnterHome();
                    GameSessionState.PrepareHomeArrival(HomeArrivalKind.DebugSleep);
                    break;
                case NewGameLocation.Stairwell:
                    GameSessionState.EnterHome();
                    GameSessionState.PrepareStairwellArrival(StairwellArrivalKind.StreetDoor);
                    break;
                case NewGameLocation.Bar:
                    GameSessionState.EnterBar(bar.BarId);
                    break;
                case NewGameLocation.Supermarket:
                    GameSessionState.EnterSupermarket();
                    break;
                case NewGameLocation.CityHall:
                    GameSessionState.EnterCityHall();
                    break;
                case NewGameLocation.Theater:
                    GameSessionState.EnterTheater();
                    break;
                case NewGameLocation.Church:
                    GameSessionState.EnterChurch();
                    break;
                case NewGameLocation.MothersHouse:
                    GameSessionState.EnterMothersHouse();
                    break;
            }
        }

        private static BuildingLot FindStartingBar()
        {
            // The same city the launch will compose, so the memo the City
            // root reads is already warm when the bar door opens onto it.
            CityLayout layout = CityLayoutCache.GetLayoutForBarSelection(
                CityBlueprintCatalog.Resolve(GameSessionState.DefaultCityBlueprintId),
                CityGenerationSettings.Default, GameSessionState.DefaultCitySeed);
            BuildingLot nearest = null;
            float nearestDistance = float.PositiveInfinity;
            Vector3 origin = layout.PlayerHome?.SidewalkArrivalPosition ?? layout.SpawnWorldPosition;
            foreach (BuildingLot lot in layout.BuildingLots)
            {
                if (!lot.IsBar || string.IsNullOrEmpty(lot.BarId)) continue;
                float distance = (lot.SidewalkArrivalPosition - origin).sqrMagnitude;
                if (distance >= nearestDistance) continue;
                nearest = lot;
                nearestDistance = distance;
            }
            return nearest;
        }

        /// <summary>
        /// Resolve the launch position from the world just composed, before
        /// its default area-arrival branch can choose the south tunnel.
        /// Authored decks retain their actual floor height rather than a
        /// chart coordinate being resampled as surrounding terrain.
        /// </summary>
        internal static bool TryConsumeCityArrival(
            CityLayout layout, CityWorldResult world,
            out NewGameLocation location, out Vector3 position, out Vector3 forward)
        {
            location = pendingLocation;
            position = Vector3.zero;
            forward = Vector3.forward;
            if (PendingCityLocation == null || !TryConsumeArrival(location)) return false;

            switch (location)
            {
                case NewGameLocation.City:
                    if (world.Supermarket == null || layout.Supermarket == null)
                        throw new InvalidOperationException("The lower city start needs the supermarket sidewalk.");
                    position = world.Supermarket.ReturnPosition;
                    forward = CityWaterNetwork.ForLayout(layout).StartStreetFacing(layout.Supermarket,position);
                    break;
                case NewGameLocation.Ridge:
                    if (world.PlayerHome != null && layout.PlayerHome != null)
                    {
                        position = world.PlayerHome.ReturnPosition;
                        forward = CityWaterNetwork.ForLayout(layout).StartStreetFacing(layout.PlayerHome,position);
                    }
                    else
                    {
                        position = layout.StandingSpawnPosition;
                    }
                    break;
                case NewGameLocation.Docks:
                    CityPortPlan port = world.PortPlan ??
                        throw new InvalidOperationException("The new-game docks need the working port.");
                    position = port.ArrivalWorld;
                    forward = new Vector3(10f, 0f, 5f).normalized;
                    break;
                case NewGameLocation.Cannery:
                    CityCanneryPlan cannery = CityCanneryPlan.Create(layout) ??
                        throw new InvalidOperationException("The new-game factory needs the cannery.");
                    // The public corridor beside the production floor is
                    // separate from both the truck and the worker routes.
                    position = cannery.World(new Vector3(-1.1f,
                        CityCanneryPlan.FloorTop + PlayerFactory.GroundedRootOffset, -1.3f));
                    forward = -cannery.Right;
                    break;
            }
            return true;
        }

        private static bool IsCurrentOperation => !string.IsNullOrEmpty(pendingOperationId) &&
            string.Equals(pendingOperationId, SceneTransitionService.CurrentOperationId, StringComparison.Ordinal);

        internal static NewGameLocation? PendingCityLocation => IsCurrentOperation &&
            NewGameLocationCatalog.SceneName(pendingLocation) == SceneIds.City ? pendingLocation : null;

        internal static bool TryConsumeArrival(NewGameLocation location)
        {
            if (pendingLocation != location || !IsCurrentOperation ||
                SceneManager.GetActiveScene().name != NewGameLocationCatalog.SceneName(location))
                return false;
            ResetStatics();
            return true;
        }
    }
}
