using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using Stopwatch = System.Diagnostics.Stopwatch;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BarPromenade
{
    public sealed partial class CityGameRoot
    {
        private static readonly CityNightFixturePlan EmptyNightPlan = new(
            new List<StreetLampDescriptor>(), new List<TrafficSignalDescriptor>());

        private static readonly Unity.Profiling.ProfilerMarker PublishGeometryMarker = new("City.PublishGeometry");
        private static readonly Unity.Profiling.ProfilerMarker PublishRainMarker = new("City.PublishRain");
        private static readonly Unity.Profiling.ProfilerMarker PublishSoundMarker = new("City.PublishSound");
        private CityDistrictStreamingPlan districtPlan;
        private CityDistrictBackdrop backdrop;
        private DistrictWalkableArea districtWalkableArea;
        private CityDistrict lowerDistrict, ridgeDistrict, activeDistrict, buildingDistrict;
        private RuntimeComposition districtBuild;
        private Action<CompositionStep> reportDistrictStep;
        private string districtBuildPhase;
        internal string SlowestDistrictBuildPhase { get; private set; }
        internal double SlowestDistrictBuildMilliseconds { get; private set; }
        internal event Action<string, double> DistrictFrameMeasured;
        internal event Action<string> DistrictStepReached;
        private CityStreetSurfacePlan streetSurface;
        private CityMapCityTeleportGround arrivalGround;
        private PlayerCameraFollow cityFollow;
        private InteractionPromptView cityPrompt;
        private float nextDistrictCheck;
        private CityFogField cityFog;
        private IBoardGameMatch savedChess, savedDraughts;
        private IBoardGameMatch RestoreParkMatch(CityBoardGameKind kind) =>
            kind == CityBoardGameKind.Chess ? savedChess : savedDraughts;

        private GameObject RidgeScope
        {
            get
            {
                Transform root = ridgeDistrict?.Root ?? (buildingDistrict?.Ridge == true ? buildingDistrict.Root : null);
                return root != null ? root.gameObject : lowerDistrict?.World?.RidgeRoot;
            }
        }

        internal IWalkableArea PlayerWalkableArea => districtWalkableArea != null
            ? districtWalkableArea : World.WalkableArea;

        internal int PendingLowerTerrain => lowerDistrict?.Banks?.PendingTerrainCount ?? 0;

        internal bool LowerDistrictReady => lowerDistrict?.Lighting != null;
        internal bool RidgeDistrictReady => ridgeDistrict?.Lighting != null;

        private sealed class CityDistrict
        {
            internal readonly bool Ridge;
            internal readonly Transform Root;
            internal CityWorldResult World;
            internal CityNightWorldResult Night;
            internal CityLightingPresentation Lighting;
            internal GameObject Stops;
            internal IReadOnlyList<CityBenchSitInteraction> BenchSits;
            internal CityBenchNpcRestController BenchRests;
            internal IReadOnlyList<CityStreetUtilityInteraction> StreetUtilities;
            internal IReadOnlyList<Collider> Shelters;
            internal CityRainDripEdge[] DripEdges;
            internal CitySoundscapePlan Sounds;
            internal CityBankStreaming Banks;

            internal CityDistrict(bool ridge, Transform root)
            {
                Ridge = ridge;
                Root = root != null ? root : new GameObject(ridge ? "Ridge district" : "Lower city district").transform;
            }
        }

        private bool WantsRidgeArrival(Vector3? fallback = null)
        {
            if (SessionCheckpointService.IsRestoringScene(SceneName))
                return districtPlan.IsRidge(SessionCheckpointService.ResolvePlayerSpawn(SceneName, Layout.StandingSpawnPosition));
            if (GameSessionState.TryGetCityReturnKind(out CityReturnKind kind))
                return kind == CityReturnKind.PlayerHome || kind == CityReturnKind.Pawnshop;
            if (NewGameStartService.PendingCityLocation is { } location)
                return location == NewGameLocation.Ridge;
            if (AreaTravelService.PendingRequest is { } request)
                return request.HasArrivalPosition && districtPlan.IsRidge(request.ArrivalPosition);
            return districtPlan.IsRidge(fallback ?? Layout.StandingSpawnPosition);
        }

        private IEnumerator BuildDistrictSteps(CityDistrict district)
        {
            if (districtPlan != null) district.Banks = new CityBankStreaming(Layout, districtPlan, district.Ridge,
                backdrop == null ? null : (cell, ready) => backdrop.SectorReady(district.Ridge, cell, ready));
            if (!district.Ridge && district.Root != transform) district.Root.SetParent(transform, false);
            if (districtPlan != null && !district.Ridge)
            {
                CityBlueprint blueprint = CityBlueprintCatalog.Resolve(Layout.BlueprintId);
                CityGenerationSettings settings = CityGenerationSettings.Default;
                var ready = CityLayoutCache.WaitForPrimedPlans(blueprint, settings, Layout.Seed);
                if (ready != null) yield return ready;
                CityLayoutCache.GetOrGenerate(blueprint, settings, Layout.Seed);
            }
            CityNightFixturePlan lamps = district.Ridge ? EmptyNightPlan : CityLayoutCache.GetOrCreateNightPlan(Layout);
            yield return CityWorldBuilder.BuildSteps(district.Root, Layout, CityGenerationSettings.Default,
                lamps, value => district.World = value, separateRidge: districtPlan == null,
                partition: districtPlan, ridgeOnly: district.Ridge, banks: district.Banks,
                streamingView: IsInitialized ? Camera : null, staged: stagedComposition);
            // Geometry has all its final door aprons and trunk cutouts. The
            // composition awaits this CPU-only work before exposing the area.
            yield return Task.Run(district.World.WalkableArea.PrepareDistrictQueries);
            district.Night = CityNightWorldBuilder.Build(district.Root, lamps, district.World.Bars,
                eastExit: district.World.EastExitPlan,
                cityLayout: districtPlan == null || district.Ridge ? Layout : null);
        }

        private IEnumerator AttachRidgeScene(CityDistrict district, bool useSceneAsset)
        {
            if (useSceneAsset)
            {
                var loaded = new TaskCompletionSource<bool>();
                ridgeLoad = SceneManager.LoadSceneAsync(SceneIds.CityRidge, LoadSceneMode.Additive)
                    ?? throw new InvalidOperationException("CityRidge is missing from Build Settings.");
                ridgeLoad.completed += _ => loaded.TrySetResult(true);
                yield return loaded.Task;
                ridgeLoad = null;
                ridgeScene = SceneManager.GetSceneByName(SceneIds.CityRidge);
            }
            else
            {
                ridgeScene = SceneManager.CreateScene(SceneIds.CityRidge);
            }

            if (!ridgeScene.isLoaded) throw new InvalidOperationException("CityRidge did not load.");
            GameObject scope = district.Ridge ? district.Root.gameObject : district.World.RidgeRoot;
            scope.transform.SetParent(null, true);
            SceneManager.MoveGameObjectToScene(scope, ridgeScene);
        }

        private void UpdateDistrictStreaming()
        {
#if BP_GRAPHICS_BENCH && !UNITY_EDITOR
            using var cost = new GraphicCosts.Scope(GraphicCosts.Work.DistrictStreaming);
#endif
            if (SceneTransitionService.IsTransitioning || GameTimeScaleRuntime.IsPaused) return;
            double bankBudget = CityBankStreaming.FrameBudgetMilliseconds;
            long bankDeadline = Stopwatch.GetTimestamp() + (long)(bankBudget * Stopwatch.Frequency / 1000d);

            Vector3 position = Player.GameObject.transform.position;
            var ride = BusRide;
            bool aboard = ride != null && ride.IsPassengerAboard;
            Vector3 ahead = aboard ? ride.SectorLookAhead : position;
            bool needAdjacent = backdrop == null || districtPlan.NeedsAdjacentDetail(position, ahead, aboard);
            if (districtBuild != null && (buildingDistrict.Ridge == districtPlan.IsRidge(position) || needAdjacent))
                // Production of adjacent terrain is interruptible at completed
                // chunks. Use the existing shared deadline for the banks, and
                // coalesce cheap chunks instead of costing a full frame each.
                AdvanceDistrictBuild(bankBudget);
            activeDistrict?.Banks?.Update(position, Camera, ahead, aboard, bankDeadline);
            CityDistrict neighbor = activeDistrict == ridgeDistrict ? lowerDistrict : ridgeDistrict;
            neighbor?.Banks?.Update(position, Camera, ahead, aboard, bankDeadline);
            BindBankRain();
            if (Time.unscaledTime < nextDistrictCheck) return;
            nextDistrictCheck = Time.unscaledTime + .1f;
            float distance = districtPlan.SignedDistance(position);
            bool onRidge = distance < 0f;
            var here = onRidge ? ridgeDistrict : lowerDistrict;
            var opposite = onRidge ? lowerDistrict : ridgeDistrict;
            if (here == null)
            {
                if (backdrop == null) EnsureDistrictAt(position);
                else if (districtBuild == null) StartDistrictBuild(onRidge);
                return;
            }

            float preload = aboard ? CityDistrictStreamingPlan.PassengerPreloadDistance : CityDistrictStreamingPlan.PreloadDistance;
            float release = aboard ? CityDistrictStreamingPlan.PassengerReleaseDistance : CityDistrictStreamingPlan.ReleaseDistance;
            float viewReach = here.Banks.ViewReach(Camera);
            float cameraDistance = districtPlan.SignedDistance(Camera.transform.position);
            float visibleDistance = Mathf.Sign(distance) * cameraDistance;
            float travelDistance = Mathf.Sign(distance) * districtPlan.SignedDistance(ahead);
            preload = Mathf.Max(preload, viewReach + (CityDistrictStreamingPlan.ReleaseDistance -
                CityDistrictStreamingPlan.PreloadDistance));
            release = Mathf.Max(release, preload + CityDistrictStreamingPlan.ReleaseDistance -
                CityDistrictStreamingPlan.PreloadDistance);
            float nearest = Mathf.Min(Mathf.Abs(distance), Mathf.Min(travelDistance, visibleDistance));
            if (needAdjacent && nearest <= preload && opposite == null && districtBuild == null)
                StartDistrictBuild(!onRidge);
            // A turn of the camera can request work, but cannot spend an entire
            // district's construction budget in one frame. Only physical contact
            // with the transition needs the adjoining road immediately.
            if (backdrop == null && districtBuild != null && opposite == null && districtPlan.AtStreetSeam(position))
                AdvanceDistrictBuild(double.PositiveInfinity);

            SelectDistrict(here);
            if (nearest > release && opposite != null)
                ReleaseDistrict(opposite);
        }

        internal void EnsureDistrictAt(Vector3 position)
        {
            if (districtPlan != null) EnsureDistrict(districtPlan.IsRidge(position));
            PrepareBankArrival(position);
        }

        internal void PrepareBankArrival(Vector3 position)
        {
            if (lowerDistrict?.Banks != null)
                RuntimeComposition.RunSynchronously(lowerDistrict.Banks.PrepareArrivalSteps(position, Camera));
            if (ridgeDistrict?.Banks != null)
                RuntimeComposition.RunSynchronously(ridgeDistrict.Banks.PrepareArrivalSteps(position, Camera));
            BindBankRain();
        }

        internal IEnumerator PreloadBankSteps(Vector3 origin, float searchRadius)
        {
            if (lowerDistrict?.Banks != null)
                yield return lowerDistrict.Banks.PreloadArrivalSteps(origin, Camera, searchRadius);
            if (ridgeDistrict?.Banks != null)
                yield return ridgeDistrict.Banks.PreloadArrivalSteps(origin, Camera, searchRadius);
        }

        private void SuspendBanks(bool suspended)
        {
            lowerDistrict?.Banks?.SetSuspended(suspended);
            ridgeDistrict?.Banks?.SetSuspended(suspended);
            buildingDistrict?.Banks?.SetSuspended(suspended);
        }

        internal Scene ReadyBankSceneAt(Vector3 position) =>
            (districtPlan?.IsRidge(position) == true ? ridgeDistrict : lowerDistrict)
                ?.Banks?.ReadySceneAt(position) ?? default;

        private void EnsureDistrict(bool ridge)
        {
            if ((ridge ? ridgeDistrict : lowerDistrict) != null) return;
            if (districtBuild == null) StartDistrictBuild(ridge);
            AdvanceDistrictBuild(double.PositiveInfinity);
        }

        private void StartDistrictBuild(bool ridge)
        {
            buildingDistrict = new CityDistrict(ridge, null);
            districtBuild = new RuntimeComposition(BuildAndBindDistrict(buildingDistrict));
            reportDistrictStep ??= step =>
            {
                districtBuildPhase = step.Phase;
                DistrictStepReached?.Invoke(step.Phase);
            };
            districtBuildPhase = "district_start";
            SlowestDistrictBuildPhase = null;
            SlowestDistrictBuildMilliseconds = 0d;
        }

        private IEnumerator BuildAndBindDistrict(CityDistrict district)
        {
            if (district.Ridge)
            {
                yield return AttachRidgeScene(district, false);
                yield return new CompositionStep("ridge_scene", .01f);
            }
            yield return BuildDistrictSteps(district);
            yield return BindDistrictSteps(district);
            yield return new CompositionStep("district_lighting_ready", .99f);
            if (Soundscape != null)
                foreach (var step in Soundscape.PrepareDistrictLoops(district.Sounds)) yield return step;
            yield return district.Banks.PrepareVisibleSteps(Player.GameObject.transform.position, Camera);
            CityRainSurfaceIndex.PreparedDistrict rain = null;
            if (Rain.Contacts != null && Rain.Intensity > .005f)
            {
                rain = new CityRainSurfaceIndex.PreparedDistrict();
                var ridge = RidgeScope;
                yield return Rain.Contacts.PrepareBankSteps(district.Banks, ridge != null ? ridge.transform : null, rain);
            }
            using (PublishGeometryMarker.Auto())
            {
                district.Banks.PublishGeometry(Player.GameObject.transform.position, Camera);
                if (district.Ridge) ridgeDistrict = district;
                else lowerDistrict = district;
                backdrop?.DetailReady(district.Ridge, true);
            }
            using (PublishRainMarker.Auto())
            {
                RefreshDistrictRain();
                if (rain != null && Rain.Contacts != null)
                    Rain.Contacts.InstallDistrict(rain, district.Ridge ? 2 : 0);
            }
            districtBuildPhase = "district_publish";
        }

        private void AdvanceDistrictBuild(double budget)
        {
            long started = Stopwatch.GetTimestamp();
            bool pending = districtBuild.AdvanceFrame(reportDistrictStep, budget);
            double milliseconds = (Stopwatch.GetTimestamp() - started) * 1000d / Stopwatch.Frequency;
            DistrictFrameMeasured?.Invoke(districtBuildPhase, milliseconds);
            if (milliseconds > SlowestDistrictBuildMilliseconds)
            {
                SlowestDistrictBuildMilliseconds = milliseconds;
                SlowestDistrictBuildPhase = districtBuildPhase;
            }

            if (pending) return;
            districtBuild.Dispose();
            districtBuild = null;
            buildingDistrict = null;
        }

        private void SelectDistrict(CityDistrict district)
        {
            if (district == null || activeDistrict == district) return;
            activeDistrict?.Lighting?.Reflection?.Rearm();
            activeDistrict = district;
            World = district.World;
            Night = district.Night;
            Lighting = district.Lighting;
            BusStops = district.Stops;
            BenchSits = district.BenchSits;
            BenchRests = district.BenchRests;
            StreetUtilities = district.StreetUtilities;
            district.World.Root.GetComponent<CityWindField>()?.BindWeather(Weather);
        }

        private void RefreshDistrictRain()
        {
            var shelters = new List<Collider>();
            if (lowerDistrict?.Shelters != null) shelters.AddRange(lowerDistrict.Shelters);
            if (ridgeDistrict?.Shelters != null) shelters.AddRange(ridgeDistrict.Shelters);
            Rain.SetLocalShelters(shelters);
            using (PublishSoundMarker.Auto()) RefreshDistrictSounds();
            GameObject ridge = RidgeScope;
            Rain.Contacts?.BindDistrict(ridge != null ? ridge.transform : null, Cannery?.Truck,
                lowerDistrict?.DripEdges, ridgeDistrict?.DripEdges);
            BindBankRain();
        }

        private void BindBankRain()
        {
            var contacts = Rain?.Contacts;
            if (contacts == null) return;
            BindGeometry(0, lowerDistrict?.Banks, true);
            BindGeometry(1, lowerDistrict?.Banks, false);
            BindGeometry(2, ridgeDistrict?.Banks, true);
            BindGeometry(3, ridgeDistrict?.Banks, false);

            void BindGeometry(int index, CityBankStreaming banks, bool western) =>
                contacts.BindBankGeometry(index, banks?.GeometryRoot(western), banks?.GeometryRevision(western) ?? 0,
                    banks?.RainSectors(western));
        }

        private void RefreshDistrictSounds()
        {
            var low = lowerDistrict?.Sounds;
            var high = ridgeDistrict?.Sounds;
            if (low == null && high == null) return;
            SoundscapePlan = low != null && high != null ? CitySoundscapePlanner.Merge(low, high) : low ?? high;
            var swings = lowerDistrict?.World?.PlaygroundSwings;
            if (Soundscape == null)
                Soundscape = CitySoundscapeDirector.Create(transform, SoundscapePlan, Camera.transform, Layout,
                    DryingYardBabushkas, WeighbridgeNeedle, swings, () => Night.NightFactor);
            else
                Soundscape.SetLoadedDistricts(SoundscapePlan, DryingYardBabushkas, WeighbridgeNeedle, swings);
        }

        private void ReleaseDistrict(CityDistrict district)
        {
            backdrop?.DetailReady(district.Ridge, false);
            district.Banks?.Dispose();
            AmbientPedestrians?.ReleaseRailRests(district.World);
            DayNight.SetDistrictNight(district.Ridge, null);
            if (!district.Ridge) Cannery?.RestorePresentation();
            district.Root.gameObject.SetActive(false);
            if (district.Ridge)
            {
                Pedestrians.ConfigureKioskCourt(null);
                ridgeDistrict = null;
                UnloadRidge(ridgeScene);
                ridgeScene = default;
            }
            else
            {
                Pedestrians.ConfigureDistrictCourt(null, true);
                Pedestrians.ConfigureDistrictCourt(null, false);
                Pedestrians.ConfigureVehicleTraffic(Bus, null, null, AmbientTraffic);
                AmbientTraffic.BindFerryman(null);
                Rain.Contacts?.BindFerryman(null);
                DebugWindow.BindCannery(null);
                Player.Motor.SetFootstepSurface(null);
                YardWheelchair = null;
                DryingYardBabushkas = null;
                CourtyardResidents = null;
                ArchShelterPresentation = null;
                ArchShelterConversations = null;
                CemeteryMourner = null;
                CemeteryWatchman = null;
                CemeteryRavens = null;
                CityRavenRoosts = null;
                EastGuards = null;
                EastWatch = null;
                SeacoastFisherman = null;
                ParkChessPlayer = null;
                ParkCheckersPlayer = null;
                ParkChessSetMen = null;
                ParkChessLamp = null;
                ParkQuarrel = null;
                ChurchGardenPot = null;
                SurfSound = null;
                Cannery = null;
                LastRouteCar = null;
                LastRouteFerryman = null;
                Ride = null;
                TunnelTravel = null;
                TunnelLighting = null;
                TunnelShelter = null;
                Gravedigging = null;
                GraveWork = null;
                savedChess = BoardGames?.GetMatch(CityBoardGameKind.Chess);
                savedDraughts = BoardGames?.GetMatch(CityBoardGameKind.Draughts);
                BoardGames = null;
                CafeMenu = null;
                CafeSeatView = null;
                CafeConversation = null;
                Destroy(district.Root.gameObject);
                lowerDistrict = null;
            }
            RefreshDistrictRain();
            activeDistrict?.World.Root.GetComponent<CityWindField>()?.BindWeather(Weather);
            AreaAssetWarmup.NoteEviction();
        }

        private sealed class DistrictWalkableArea : IWalkableArea
        {
            private readonly CityGameRoot city;

            internal DistrictWalkableArea(CityGameRoot city) => this.city = city;

            public bool Contains(Vector3 position, float radius = 0f) =>
                GetArea(position)?.Contains(position, radius) ?? OnResidentRoad(position, radius);

            public Vector3 Constrain(Vector3 currentPosition, Vector3 desiredPosition, float radius = 0f) =>
                GetArea(desiredPosition)?.Constrain(currentPosition, desiredPosition, radius) ??
                (OnResidentRoad(desiredPosition, radius) ? desiredPosition : currentPosition);

            private bool OnResidentRoad(Vector3 position, float radius) =>
                city.backdrop?.HasRoadContact(city.districtPlan.IsRidge(position), position, radius) == true;

            private RoadWalkableArea GetArea(Vector3 point) => (city.districtPlan.IsRidge(point)
                ? city.ridgeDistrict : city.lowerDistrict)?.World.WalkableArea;
        }
    }
}
