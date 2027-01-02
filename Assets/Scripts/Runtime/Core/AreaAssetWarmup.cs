using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace BarPromenade
{
    /// <summary>Warms the shared startup assets and the direct exits from the active scene.</summary>
    public static class AreaAssetWarmup
    {
        private static readonly Dictionary<string, Object> Held = new();
        private static readonly HashSet<string> WantedPaths = new();
        private static readonly HashSet<string> AttemptedPaths = new();
        private static readonly List<(string Path, Type Type)> Assets = new();
        private static readonly List<string> Plans = new();
        private static IReadOnlyList<string> menuPaths;
        private static int nextAsset;
        private static int nextPlan;
        private static string priorityScene;
        private static ResourceRequest inFlight;
        private static string inFlightPath;
        private static AsyncOperation cleanup;
        private static float cleanupAfter;

        public static int HeldCount => Held.Count;
        public static int InFlightCount => inFlight != null ? 1 : 0;
        internal static bool CleanupPending => cleanupAfter != float.PositiveInfinity ||
            (cleanup != null && !cleanup.isDone);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Held.Clear();
            WantedPaths.Clear();
            AttemptedPaths.Clear();
            Assets.Clear();
            Plans.Clear();
            nextAsset = 0;
            nextPlan = 0;
            priorityScene = null;
            inFlight = null;
            inFlightPath = null;
            cleanup = null;
            cleanupAfter = float.PositiveInfinity;
        }

        public static IReadOnlyList<string> CollectMenuWarmupPaths()
        {
            var paths = new List<string>
            {
                Player3DResources.PrefabResourcePath,
                HomeInteriorModelLibrary.ResourcePath
            };
            var pooled = CityPedestrianResources.CollectPooledPrefabResourcePaths(
                CityPedestrianPopulationProfile.City.PoolSize);
            for (int index = 0; index < pooled.Count; index++)
            {
                string path = pooled[index];
                if (!paths.Contains(path)) paths.Add(path);
            }
            paths.Add(CityBusResources.PrefabResourcePath);
            return paths;
        }

        internal static void BeginFromMenu()
        {
            PlayerShaderWarmup.Prioritize(priorityScene ?? SceneIds.MainMenu);
            SetScope(SceneIds.MainMenu);
            // A destination selected before the first menu update owns the warmup slot.
            Prime(priorityScene ?? SceneIds.HomeInterior, "start_menu");
            SceneTransitionService.EnsureInstance();
        }

        internal static void Prioritize(string sceneName)
        {
            PlayerShaderWarmup.Prioritize(sceneName);
            priorityScene = sceneName;
        }

        internal static void DestinationReady(string sceneName)
        {
            priorityScene = null;
            PlayerShaderWarmup.Prioritize(sceneName);
            if (sceneName == SceneIds.MainMenu) return;
            SetScope(sceneName);
            SceneTransitionService.EnsureInstance();
        }

        internal static void NoteEviction() => cleanupAfter = Time.realtimeSinceStartup + 3f;

        private static void SetScope(string sceneName)
        {
            WantedPaths.Clear();
            Assets.Clear();
            Plans.Clear();
            nextAsset = 0;
            nextPlan = 0;
            if (sceneName == SceneIds.MainMenu)
            {
                menuPaths ??= CollectMenuWarmupPaths();
                foreach (string path in menuPaths)
                    AddAsset(path, path == HomeInteriorModelLibrary.ResourcePath
                        ? typeof(HomeInteriorModelLibrary) : typeof(GameObject));
            }
            else
            {
                foreach (string neighbor in LocationNeighbors.Of(sceneName))
                {
                    if (!LocationResidency.IsResident(neighbor))
                        AddLocation(neighbor);
                }

                if (sceneName != SceneIds.City && LocationNeighbors.IsGameplay(sceneName) &&
                    !LocationResidency.IsResident(SceneIds.City) && !Plans.Contains(SceneIds.City))
                    AddLocation(SceneIds.City);

                CityLayoutCache.RetainNeighborPlans(sceneName);
            }

            AttemptedPaths.IntersectWith(WantedPaths);
            if (Held.Count != 0)
            {
                var released = new List<string>();
                foreach (string path in Held.Keys)
                    if (!WantedPaths.Contains(path)) released.Add(path);
                foreach (string path in released) Held.Remove(path);
                if (released.Count != 0) NoteEviction();
            }
        }

        private static void AddLocation(string sceneName)
        {
            switch (sceneName)
            {
                case SceneIds.City:
                    AddAsset(CityArchShelterTea.RadioClipPath, typeof(AudioClip));
                    AddAsset(CityRolePortrait.City, typeof(GameObject));
                    AddAsset(CityRolePortrait.Wardrobe, typeof(GameObject));
                    Plans.Add(sceneName);
                    AddAsset(CityLaundryController.PressmanPath, typeof(GameObject));
                    AddAsset(CityGlassReturnWorker.SorterPath, typeof(GameObject));
                    AddAsset(ParkRivalPose.ModelPath, typeof(GameObject));
                    AddAsset(ParkRivalPose.ClothPath, typeof(Texture2D));
                    AddAsset(LastRouteFerrymanPortrait.ModelPath, typeof(GameObject));
                    menuPaths ??= CollectMenuWarmupPaths();
                    for (int index = 2; index < menuPaths.Count; index++)
                        AddAsset(menuPaths[index], typeof(GameObject));
                    break;
                case SceneIds.BarInterior:
                    AddAsset(BarModelResources.InteriorPrefabResourcePath, typeof(GameObject));
                    AddAsset(BarModelResources.ServicePropsPrefabResourcePath, typeof(GameObject));
                    break;
                case SceneIds.SupermarketInterior:
                    AddAsset(SupermarketInteriorAssetRegistry.PrefabResourcePath, typeof(GameObject));
                    break;
                case SceneIds.StairwellInterior:
                    AddAsset(StairwellInteriorModelLibrary.ResourcePath, typeof(StairwellInteriorModelLibrary));
                    break;
                case SceneIds.HomeInterior:
                    AddAsset(HomeInteriorModelLibrary.ResourcePath, typeof(HomeInteriorModelLibrary));
                    break;
                case SceneIds.ChurchInterior:
                    AddAsset(CityRolePortrait.Parish, typeof(GameObject));
                    AddAsset(CityRolePortrait.Wardrobe, typeof(GameObject));
                    AddAsset(ChurchInteriorLayoutPlanner.ModelResourcePath, typeof(GameObject));
                    break;
                case SceneIds.TheaterInterior:
                    AddAsset(TheaterWorld.InteriorResource, typeof(GameObject));
                    AddAsset(CityRolePortrait.Theatre, typeof(GameObject));
                    AddAsset(CityRolePortrait.Wardrobe, typeof(GameObject));
                    AddAsset(TheaterKeeper.ModelPath, typeof(GameObject));
                    AddAsset(TheaterKeeper.ClothPath, typeof(Texture2D));
                    AddAsset(CityArchShelterResidentProvider.ResourcePath, typeof(CityArchShelterResidentProvider));
                    break;
                case SceneIds.CityHallInterior:
                    AddAsset(CityRolePortrait.Hall, typeof(GameObject));
                    AddAsset(CityHallWorld.InteriorResource, typeof(GameObject));
                    AddAsset(CityHallOffices.PlanPath, typeof(TextAsset));
                    foreach (string model in CityHallOffices.Models)
                        AddAsset(CityHallOffices.Folder + model, typeof(GameObject));
                    AddAsset(DefaultNpcCatalog.OrdinaryWorkerResourcePath, typeof(GameObject));
                    AddAsset(DefaultNpcCatalog.OrdinaryWomanResourcePath, typeof(GameObject));
                    AddAsset(PlayerDialogueActions.ResourcePath, typeof(GameObject));
                    AddAsset(CityHallClerk.Model, typeof(GameObject));
                    AddAsset(CityHallClerk.Clothing, typeof(Texture2D));
                    break;
                case SceneIds.PawnshopInterior:
                    AddAsset(PawnshopInteriorWorldBuilder.ResourcePath, typeof(GameObject));
                    break;
                case SceneIds.MountainRoad:
                    Plans.Add(sceneName);
                    AddAsset(LastRouteFerrymanPortrait.ModelPath, typeof(GameObject));
                    AddAsset(MountainRoadStructureDetails.ResourcePath, typeof(GameObject));
                    break;
                case SceneIds.AlpineVillage:
                    Plans.Add(sceneName);
                    AddAsset(VillageAssetProvider.ResourcePath, typeof(VillageAssetProvider));
                    break;
                case SceneIds.MothersHouseInterior:
                    AddAsset(MothersHouseInteriorLayoutPlanner.ModelResourcePath, typeof(GameObject));
                    break;
                case SceneIds.CombatTest:
                    AddAsset(WarehouseArenaAssetProvider.ResourceFolder + "CombatWarehouse3D", typeof(TextAsset));
                    break;
            }
        }

        private static void AddAsset(string path, Type type)
        {
            if (WantedPaths.Add(path)) Assets.Add((path, type));
        }

        private static void CollectCompletedRequest()
        {
            if (inFlight != null && inFlight.isDone)
            {
                if (!WantedPaths.Contains(inFlightPath)) NoteEviction();
                else if (inFlight.asset != null) Held[inFlightPath] = inFlight.asset;
                else GameLog.Warning("scene", "asset_warmup_missing", GameLog.Field("path", inFlightPath));
                inFlight = null;
                inFlightPath = null;
            }
        }

        // While the area screen owns the transition, Advance can finish the
        // last menu request but cannot start a neighbour load. Release only
        // assets already evicted by the new scope, before the first playable frame.
        internal static IEnumerator FinishMenuCleanup()
        {
            if (inFlight != null) yield return inFlight;
            CollectCompletedRequest();
            if (cleanup != null && !cleanup.isDone) yield return cleanup;
            if (cleanupAfter != float.PositiveInfinity) yield return StartCleanup();
            cleanup = null;
        }

        private static AsyncOperation StartCleanup()
        {
            cleanupAfter = float.PositiveInfinity;
            cleanup = Resources.UnloadUnusedAssets();
            cleanup.priority = -1;
            return cleanup;
        }

        internal static void Advance()
        {
            PlayerShaderWarmup.Advance();
            CollectCompletedRequest();
            if (SceneTransitionService.IsTransitioning)
            {
                string requested = priorityScene;
                priorityScene = null;
                if (requested != null && !LocationResidency.IsResident(requested))
                    Prime(requested, "confirmed_destination");
                return;
            }

            if (!Application.isBatchMode && !GameCursor.ApplicationFocused) return;
            if (nextPlan < Plans.Count) Prime(Plans[nextPlan++], "nearby_location");

            if (inFlight != null) return;
            if (cleanup != null)
            {
                if (!cleanup.isDone) return;
                cleanup = null;
            }

            while (nextAsset < Assets.Count)
            {
                (string path, Type type) = Assets[nextAsset++];
                if (!AttemptedPaths.Add(path)) continue;
                inFlight = Resources.LoadAsync(path, type);
                inFlightPath = path;
                if (inFlight != null) inFlight.priority = -1;
                return;
            }

            if (Time.realtimeSinceStartup >= cleanupAfter) StartCleanup();
        }

        private static void Prime(string sceneName, string trigger)
        {
            int seed = GameSessionState.CitySeed;
            if (sceneName == SceneIds.City || sceneName == SceneIds.HomeInterior)
            {
                CityBlueprint blueprint = CityBlueprintCatalog.Resolve(GameSessionState.CityBlueprintId);
                CityGenerationSettings settings = CityGenerationSettings.Default;
                if (sceneName == SceneIds.HomeInterior)
                    CityLayoutCache.PrimeHomePlans(blueprint, settings, seed, trigger);
                else if (SceneManager.GetActiveScene().name == SceneIds.StairwellInterior &&
                         blueprint.Id == CityBlueprintCatalog.DefaultBlueprintId)
                    // The porch needs street, bus and pedestrian routes first.
                    // Use the shared planner slot while the hero walks to the door.
                    CityLayoutCache.PrimeMapPlans(blueprint, settings, seed);
                else
                    CityLayoutCache.PrimeCityPlans(blueprint, settings, seed, trigger);
            }
            else if (AreaSceneCatalog.TryGetArea(sceneName, out GameAreaId area))
            {
                CityLayoutCache.PrimeForeignAreaPlan(area, seed);
            }
        }
    }
}
