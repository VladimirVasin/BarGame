using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Runtime.CompilerServices;
using UnityEngine;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace BarPromenade
{
    public static partial class CityWorldBuilder
    {
        internal static event Action<string, double> BuildBlockMeasured;
        private const float WorldChunkSize = 48f;
        private const float MinimumBuildingFoundationDepth = 0.32f;
        private const float ParkPlazaRadius = 4.25f;
        private const float ParkPlazaTopOffset = 0.10f;
        private const float ParkPlazaThickness = 0.16f;

        private static readonly Color ParkGrass =
            new Color(0.16f, 0.30f, 0.18f);
        private static readonly Color ParkPlaza =
            new Color(0.38f, 0.35f, 0.29f);
        private static readonly Color ParkTrunk =
            new Color(0.20f, 0.12f, 0.07f);
        private static readonly Color ParkCanopy =
            new Color(0.12f, 0.27f, 0.15f);
        private static readonly Color ParkBench =
            new Color(0.38f, 0.22f, 0.10f);
        private static readonly Color ParkHedge =
            new Color(0.10f, 0.24f, 0.13f);
        private static readonly Color HomeTrim = new Color(0.66f, 0.82f, 0.80f);
        private static readonly Color HomeDoor =
            new Color(0.08f, 0.20f, 0.22f);
        private static readonly Color HomeBalconyConcrete =
            new Color(0.27f, 0.31f, 0.30f);
        private static readonly Color HomeBalconyRail =
            new Color(0.18f, 0.25f, 0.25f);

        public static CityWorldResult Build(
            Transform parent,
            CityLayout layout,
            CityGenerationSettings settings,
            CityNightFixturePlan nightPlan = null)
        {
            CityWorldResult result = null;
            RuntimeComposition.RunSynchronously(BuildSteps(parent, layout,
                settings, nightPlan, value => result = value));
            return result;
        }

        internal static IEnumerator BuildSteps(
            Transform parent, CityLayout layout, CityGenerationSettings settings,
            CityNightFixturePlan nightPlan, Action<CityWorldResult> completed, bool separateRidge = false,
            CityDistrictStreamingPlan partition = null, bool ridgeOnly = false, CityBankStreaming banks = null,
            Camera streamingView = null, bool staged = false)
        {
            // A custom seed can lack a summit district and a baked archive.
            // It still has to yield and run CPU-only terrain work off-thread.
            bool background = staged || partition != null;
            if (parent == null)
            {
                throw new ArgumentNullException(nameof(parent));
            }

            if (layout == null)
            {
                throw new ArgumentNullException(nameof(layout));
            }

            if (settings == null)
            {
                throw new ArgumentNullException(nameof(settings));
            }

            if (ridgeOnly)
            {
                yield return BuildRidgeSteps(parent, layout, partition, completed, banks, streamingView);
                yield break;
            }

            layout.ValidateOrThrow();
            if (nightPlan == null)
            {
                nightPlan = CityLayoutCache.GetOrCreateNightPlan(layout);
            }

            Stopwatch blockTimer = Stopwatch.StartNew();
            Stopwatch blocksTotal = Stopwatch.StartNew();
            bool plansReused = CityWorldPlans.IsMemoised(layout);
            CityWorldPlans plans = CityWorldPlans.GetOrCreate(layout);
            CityArchShelterPlan archShelterPlan = plans.ArchShelter;
            CityFairPlan fairPlan = plans.Fair;

            Transform world = new GameObject("Generated City").transform;
            world.SetParent(parent, false);
            CityGroundSurfaceSystem groundSurface = CityGroundSurfaceSystem.Begin(world, talusLayout: layout);
            groundSurface.ReadSectorIndex(banks);
            CityTerraceDistrictPlan terraces = CityTerraceDistrictPlan.ForLayout(layout);
            Material emissiveMaterial = CityNightResources.EmissiveMaterial;
            RoadFencePlan fencePlan = plans.Fence;
            CityMountainBoundaryPlan mountainBoundaryPlan =
                plans.MountainBoundary;
            // Never memoised: the church, the port and the cannery add
            // their own rectangles to it while the world is built, so a
            // reused area would carry a previous entry's additions twice.
            RoadWalkableArea walkableArea =
                RoadWalkableArea.ForDistrict(
                    layout,
                    mountainBoundaryPlan);
            CityChurchPlan churchPlan = plans.Church;
            CityChurchCemeteryPassagePlan churchCemeteryPassagePlan =
                plans.ChurchCemeteryPassage;
            CityChurchCourtyardPlan churchCourtyardPlan =
                plans.ChurchCourtyard;
            CityFringeYardPlan fringeYardPlan = plans.FringeYard;
            CityCoastalInfrastructurePlan infrastructurePlan = plans.Infrastructure;
            CityLaundryPlan laundryPlan = plans.Laundry;
            CityResidentialCourtyardPlan residentialCourtyards = CityResidentialCourtyardPlan.ForLayout(layout);
            CityEastExitPlan eastExitPlan = plans.EastExit;
            CityCemeteryPlan cemeteryPlan = CityCemeteryPlanner.Create(layout, churchCemeteryPassagePlan);
            groundSurface.SetBuildingPerimeters(CityBuildingPerimeterPlan.ForLayout(layout, cemeteryPlan));
            groundSurface.SetResidentialCourtyards(residentialCourtyards);
            CityDecorationPlan decorationPlan =
                plans.GetDecoration(nightPlan, CitySectorArchive.CanRead(layout) ? null : walkableArea);
            CityPlaygroundLandscapePlan playLandscape = CityPlaygroundLandscapePlan.Create(
                layout, residentialCourtyards, decorationPlan.Descriptors);
            groundSurface.SetPlaygroundLandscape(playLandscape);
            // Planned before the ground pass: when the seacoast will
            // draw its own animated sea, the ground pass must not lay
            // the flat municipal slab under it.
            CitySeacoastPlan seacoastPlan = plans.Seacoast;
            CityLitterPlan litterPlan = plans.GetLitter(nightPlan);
            foreach (CityPlaygroundLandscapePlan.Site playground in playLandscape.Sites)
            {
                litterPlan = litterPlan.Exclude(CityRoadPolygon.Bounds(playground.Pad));
                if (playground.Connector.Length != 0)
                    litterPlan = litterPlan.Exclude(CityRoadPolygon.Bounds(playground.Connector));
                if (playground.Balance != null)
                    litterPlan = litterPlan.Exclude(playground.Balance.Footprint);
            }
            ReportBlock(
                "world_plans",
                blockTimer,
                GameLog.Field("reused", plansReused));
            yield return new CompositionStep("world_plans", 0.10f);
            blockTimer.Restart();
            Bounds bounds = default;
            GameObject parkLawn = null;
            CityCemeteryGroundExcavation cemeteryExcavation = null;
            yield return BuildGroundSteps(world, layout, fringeYardPlan, settings,
                seacoastPlan != null, DescribeBoundaryStreetFurniture(layout), background,
                (areaBounds, lawn, excavation) =>
                {
                    bounds = areaBounds;
                    parkLawn = lawn;
                    cemeteryExcavation = excavation;
                });
            ReportBlock("ground", blockTimer);
            yield return new CompositionStep("ground", 0.18f);
            blockTimer.Restart();
            CityTerrainSafetyWorldBuilder.Build(
                world,
                layout,
                archShelterPlan.IsEnabled
                    ? archShelterPlan.Placement.RailSuppressionFootprint
                    : (Rect?)null);
            if (background) yield return new CompositionStep("terrain_safety", .19f);
            GameObject mountainBoundaryRoot = null;
            foreach (var step in CityMountainBoundaryWorldBuilder.BuildSteps(
                world, layout, mountainBoundaryPlan, partition, false, banks,
                value => mountainBoundaryRoot = value))
            {
                blockTimer.Stop();
                yield return step;
                blockTimer.Start();
            }
            CityCemeteryRavinePlan ravine = CityCemeteryRavinePlan.Create(layout);
            if (ravine != null && mountainBoundaryRoot != null)
                CityMountainBoundaryMeshFactory.CreateCemeteryRavine(mountainBoundaryRoot.transform, ravine, banks, world);
            CityFringeYardWorldResult fringeYard =
                CityFringeYardWorldBuilder.Build(
                    world,
                    fringeYardPlan, ravine);
            ReportBlock("mountain_and_fringe", blockTimer);
            yield return new CompositionStep("mountain_and_fringe", 0.30f);
            blockTimer.Restart();
            // The block's sub-stages report under their own rows so the
            // split between planning, batching, the river's primitives,
            // the stairs and the fences is measurable; the block row
            // itself keeps its old meaning and its old timer.
            yield return BuildRoadsSteps(world, layout, fringeYardPlan, partition);
            Stopwatch subTimer = Stopwatch.StartNew();
            GameObject riverRoot = null;
            IReadOnlyList<Transform> riverQuayLampAnchors = null;
            foreach (var step in CityRiverWorldBuilder.BuildSteps(world, layout, mountainBoundaryPlan,
                (root, anchors) => { riverRoot = root; riverQuayLampAnchors = anchors; }))
            {
                if (partition == null) continue;
                subTimer.Stop();
                yield return step;
                subTimer.Start();
            }
            ReportBlock("roads_and_river/river", subTimer);
            if (background) yield return new CompositionStep("river", .38f);
            subTimer.Restart();
            BuildElevationStructures(world, layout);
            ReportBlock(
                "roads_and_river/stairs",
                subTimer,
                GameLog.Field(
                    "stairs",
                    layout.ElevationPlan.SignatureStairs.Count));
            if (background) yield return new CompositionStep("elevation_stairs", .39f);
            subTimer.Restart();
            RoadFenceWorldBuilder.Build(world, fencePlan);
            ReportBlock(
                "roads_and_river/fences",
                subTimer,
                GameLog.Field("segments", fencePlan.Segments.Count));
            CityEastExitWorldResult eastExit = null;
            yield return MeasureRoadSteps("roads_and_river/east_exit",
                CityEastExitWorldBuilder.BuildSteps(world, eastExitPlan, fringeYardPlan, result => eastExit = result),
                GameLog.Field("enabled", eastExitPlan.IsEnabled));
            if (background) yield return new CompositionStep("east_exit", .399f);
            subTimer.Restart();
            if (eastExitPlan.IsEnabled) CityEastDistanceWorldBuilder.Build(world, eastExitPlan);
            ReportBlock("roads_and_river/east_distance", subTimer);
            ReportBlock("roads_and_river", blockTimer);
            yield return new CompositionStep("roads_and_river", 0.40f);
            blockTimer.Restart();
            GameObject parkRoot = BuildPark(
                world,
                layout,
                parkLawn);
            GameObject districtPointOfInterestRoot =
                CityDistrictPointOfInterestWorldBuilder.Build(
                    world,
                    layout);
            ReportBlock("park_and_districts", blockTimer);
            yield return new CompositionStep("park_and_districts", 0.50f);
            blockTimer.Restart();
            if (cemeteryPlan != null)
            {
                CityCemeteryWorldBuilder.Build(world, cemeteryPlan);
            }

            GameObject churchCourtyardRoot =
                CityChurchCourtyardWorldBuilder.Build(
                    world,
                    churchCourtyardPlan);
            Transform churchOwner = banks != null && churchPlan != null
                ? banks.GeometryParent(world, churchPlan.BuildingColliderBounds) : world;
            ChurchEntrance church = CityChurchWorldBuilder.Build(
                churchOwner,
                churchPlan,
                walkableArea);
            ReportBlock("cemetery_and_church", blockTimer);
            yield return new CompositionStep("cemetery_and_church", 0.60f);
            blockTimer.Restart();

            if (seacoastPlan != null)
            {
                // Sub-rows as for roads_and_river: the shore's own
                // meshes, then each port owner, so a slow seacoast row
                // names its cause instead of hiding half a second.
                Stopwatch seacoastTimer = Stopwatch.StartNew();
                foreach (var step in CitySeacoastWorldBuilder.BuildSteps(world, seacoastPlan, layout))
                {
                    if (partition == null) continue;
                    blockTimer.Stop();
                    seacoastTimer.Stop();
                    yield return step;
                    blockTimer.Start();
                    seacoastTimer.Start();
                }
                ReportBlock("seacoast/shore", seacoastTimer);
                if (partition != null)
                {
                    blockTimer.Stop();
                    yield return new CompositionStep("seacoast_shore", .62f);
                    blockTimer.Start();
                }
                if (seacoastPlan.Port != null)
                {
                    seacoastTimer.Restart();
                    CityPortController port = CityPortController.Build(world, seacoastPlan.Port);
                    if (port.Plan.Access != null)
                    {
                        port.Plan.Access.ValidateOrThrow(layout);
                        GameObject serviceAccess = CityPortAssetProvider.Create("AccessRoad", port.transform);
                        serviceAccess.transform.position = port.Plan.Origin;
                        CityPortAssetProvider.RegisterAccessGround(serviceAccess);
                    }
                    ReportBlock("seacoast/port_controller", seacoastTimer);
                    seacoastTimer.Restart();
                    CityPortLighting.Build(port);
                    CityPortWater.Build(port);
                    ReportBlock("seacoast/port_lighting_and_water", seacoastTimer);
                    seacoastTimer.Restart();
                    if (partition != null)
                    {
                        blockTimer.Stop();
                        seacoastTimer.Stop();
                        yield return new CompositionStep("seacoast_port_setup", .642f);
                        seacoastTimer.Start();
                        blockTimer.Start();
                    }
                    foreach (var step in CityPortCrew.BuildSteps(port.transform, port))
                    {
                        if (partition == null) continue;
                        blockTimer.Stop();
                        seacoastTimer.Stop();
                        yield return step;
                        seacoastTimer.Start();
                        blockTimer.Start();
                    }
                    ReportBlock("seacoast/port_crew", seacoastTimer);
                    // The ship, shore equipment and crew share a timeline.
                    // Finish their contacts before yielding to audio synthesis.
                    if (partition != null)
                    {
                        blockTimer.Stop();
                        yield return new CompositionStep("seacoast_port", .65f);
                        blockTimer.Start();
                    }
                    seacoastTimer.Restart();
                    foreach (var step in CityPortSound.BuildSteps(port.transform, port, layout.Seed))
                    {
                        if (partition == null) continue;
                        blockTimer.Stop();
                        seacoastTimer.Stop();
                        yield return step;
                        seacoastTimer.Start();
                        blockTimer.Start();
                    }
                    ReportBlock("seacoast/port_sound", seacoastTimer);
                }
                // The lighthouse island stands off the dressed shore
                // only: presentation scenery at the edge of the fog,
                // fixed in world space, contributing nothing to
                // bounds, walkability or collision.
                seacoastTimer.Restart();
                CityLighthouseIslandPlan lighthouseIslandPlan =
                    CityLighthouseIslandPlanner.Create(
                        layout.Seed,
                        seacoastPlan);
                if (lighthouseIslandPlan != null)
                {
                    CityLighthouseIslandWorldBuilder.Build(
                        world,
                        lighthouseIslandPlan);
                }
                ReportBlock("seacoast/lighthouse", seacoastTimer);
                seacoastTimer.Restart();
                CityOffshoreBoatController.Build(world, layout.Seed,
                    seacoastPlan, lighthouseIslandPlan,
                    layout.BuildingMasses);
                ReportBlock("seacoast/offshore_boats", seacoastTimer);
            }

            var bars = new List<BarEntrance>(settings.BarCount);
            ReportBlock("seacoast", blockTimer);
            yield return new CompositionStep("seacoast", 0.68f);
            blockTimer.Restart();
            HomeEntrance playerHome = null;
            SupermarketEntrance supermarket = null;
            Stopwatch lotTimer = new Stopwatch();
            double lotsMs = 0d;
            double maxLotMs = 0d;
            int builtCount = 0;
            IReadOnlyList<BuildingLot> buildingMasses = layout.BuildingMasses;
            for (int i = 0; i < buildingMasses.Count; i++)
            {
                lotTimer.Restart();
                BuildingLot lot = buildingMasses[i];
                BuildBuilding(
                    banks != null && lot.HasBuilding ? banks.GeometryParent(world, lot.WorldBounds) : world,
                    layout,
                    lot,
                    layout.Seed,
                    emissiveMaterial,
                    walkableArea,
                    bars,
                    ref playerHome,
                    ref supermarket);
                lotTimer.Stop();
                double lotMs = lotTimer.Elapsed.TotalMilliseconds;
                lotsMs += lotMs;
                if (lotMs > maxLotMs)
                {
                    maxLotMs = lotMs;
                }

                if (buildingMasses[i].HasBuilding)
                {
                    builtCount++;
                }

                // A yield is where the frame budget may cut in, and a lot
                // costs about as much as the budget, so one yield per lot
                // meant one rendered frame of the half-built city per lot;
                // sixteen lots per yield keeps the bar moving on nine frames
                // instead of ~130.
                if ((i + 1) % 16 == 0 || i == buildingMasses.Count - 1)
                {
                    yield return new CompositionStep("buildings",
                        0.68f + 0.17f * (i + 1) / buildingMasses.Count);
                    blockTimer.Restart();
                }
            }

            GameLog.Debug(
                "city",
                "world_build_block",
                GameLog.Field("block", "buildings"),
                GameLog.Field("duration_ms", lotsMs),
                GameLog.Field("lot_count", layout.BuildingLots.Count),
                GameLog.Field("built_count", builtCount),
                GameLog.Field("max_lot_ms", maxLotMs));

            // This precinct measures and joins the two already placed
            // Nightlife facades, so it is built after the building pass but
            // before loose street dressing can obscure its clear lanes.
            CityArchShelterWorldResult archShelter =
                CityArchShelterWorldBuilder.Build(
                    world,
                    layout,
                    archShelterPlan);
            if (partition != null)
            {
                blockTimer.Stop();
                yield return new CompositionStep("street_arch_shelter", .853f);
                blockTimer.Start();
            }
            CityCafePlan cafePlan = CityCafePlan.Create(layout);
            MountainRoadCafeWorldResult cafe = null;
            MountainRoadTerminalSitePlan cafeSite = null;
            Collider cafeRainShelter = null;
            if (cafePlan != null)
            {
                foreach (var step in MountainRoadCafeWorldBuilder.BuildSteps(
                    banks?.GeometryParent(world, cafePlan.Bounds) ?? world, cafePlan.Cafe, value => cafe = value))
                {
                    if (partition == null) continue;
                    blockTimer.Stop();
                    yield return step;
                    blockTimer.Start();
                }
                cafe.Root.name = "City Diner";
                cafeSite = MountainRoadTerminalSitePlanner.CreateCafeSite(cafePlan.Cafe);
                MountainRoadTerminalSiteWorldBuilder.Build(cafe.Root.transform, cafeSite)
                    .Root.name = "Diner Entrance Furniture";
                walkableArea.Add(cafePlan.Bounds);
                walkableArea.Add(cafePlan.ApproachBounds);
                foreach (MountainRoadCafePartBinding part in cafe.Model.Parts)
                {
                    if (part.Role != "roof" || part.Renderer == null) continue;
                    MeshFilter mesh = part.Renderer.GetComponent<MeshFilter>();
                    if (mesh == null || mesh.sharedMesh == null) continue;
                    var shelter = part.Renderer.gameObject.AddComponent<MeshCollider>();
                    shelter.sharedMesh = mesh.sharedMesh;
                    shelter.convex = true;
                    shelter.isTrigger = true;
                    cafeRainShelter = shelter;
                    break;
                }
            }
            if (partition != null && cafePlan != null)
            {
                blockTimer.Stop();
                yield return new CompositionStep("street_diner_and_shelter", .855f);
                blockTimer.Start();
            }
            foreach (var step in CityFairWorldBuilder.BuildSteps(world, fairPlan, background))
            {
                blockTimer.Stop();
                yield return step;
                blockTimer.Start();
            }
            if (fairPlan.IsEnabled) walkableArea.Add(fairPlan.Bounds);
            ReportBlock("street_venues", blockTimer);
            yield return new CompositionStep("street_venues", .86f);
            blockTimer.Restart();

            CityCoastalInfrastructureWorldBuilder.Build(world, infrastructurePlan,
                partition == null ? null : partition.IsLower);
            CityWaterNetworkWorld.Build(world, CityWaterNetwork.ForLayout(layout,seacoastPlan,plans.FringeYard),
                partition == null ? null : partition.IsLower);
            ReportBlock("street_utilities", blockTimer);
            yield return new CompositionStep("street_utilities", .87f);
            blockTimer.Restart();
            CityLaundryWorldBuilder.Build(world, laundryPlan);
            blockTimer.Stop();
            yield return new CompositionStep("street_laundry", .871f);
            blockTimer.Start();
            CityDogParkWorldBuilder.Build(world, layout);
            DistrictParkingWorld.Build(world, layout);
            CityStaticCollisionBuilder.AddDogParkColliders(world, plans.DogPark);
            blockTimer.Stop();
            yield return new CompositionStep("street_court_parking", .873f);
            blockTimer.Start();
            GameObject residentialCourtyardRoot = null;
            foreach (var step in CityResidentialCourtyardWorldBuilder.BuildSteps(world, residentialCourtyards,
                built => residentialCourtyardRoot = built))
            {
                blockTimer.Stop();
                yield return step;
                blockTimer.Start();
            }
            CityResidentialCourtyardLife courtyardLife = residentialCourtyardRoot.AddComponent<CityResidentialCourtyardLife>();
            courtyardLife.Initialize(residentialCourtyards, residentialCourtyardRoot.transform);
            CityResidentialBank.Venues(world, layout, fairPlan, archShelterPlan, laundryPlan,
                plans.DogPark, residentialCourtyards, terraces);
            ReportBlock("street_courtyards", blockTimer);
            yield return new CompositionStep("street_courtyards", .88f);
            blockTimer.Restart();
            var railRests = CityRailRestSpot.AlongQuays(layout);
            CityTerracePilotWorld.Build(world, terraces, railRests);
            CityTerracePilotWorld.BuildServiceWalks(world, layout);
            ReportBlock("street_terraces", blockTimer);
            yield return new CompositionStep("street_terraces", .89f);
            blockTimer.Restart();
            // Compose under the common surface owner until the joint meshes,
            // grass and lighting have read both sides of the approaches.
            Transform ridge = world;
            if (partition == null && separateRidge && CityHillsideStreetPlan.ForLayout(layout).Routes.Count != 0)
            {
                ridge = new GameObject("Generated Ridge").transform;
                ridge.SetParent(world, false);
            }

            var kioskShelters = new List<Collider>(10);
            var hall = terraces.CityHall;
            Transform hallOwner = banks != null && hall != null
                ? banks.GeometryParent(world, hall.Footprint) : world;
            CityHallWorld.Build(hallOwner, hall, kioskShelters);
            if (CitySchoolPlan.ForLayout(layout) is { } school)
            {
                CitySchoolWorld.Build(world, school, kioskShelters);
                walkableArea.Add(school.Yard);
                walkableArea.Add(new Rect(school.Yard.xMin-1.1f,school.Origin.z-6f,1.3f,7f));
            }
            if (TheaterPlan.ForLayout(layout) is { } theater)
                TheaterWorld.Build(banks?.GeometryParent(world, theater.Reservation) ?? world, theater, kioskShelters);
            if (partition == null)
            {
                yield return BuildRidgeGroundAndHomes(ridge, layout, walkableArea,
                    home => playerHome = home ?? playerHome, false);
                yield return new CompositionStep("ridge_terrain_and_homes", 0.90f);
                yield return BuildRidgeDressingSteps(ridge, layout, kioskShelters, railRests);
            }

            CityResidentialEntranceLighting.Build(world);
            foreach (CityKioskSitePlan kiosk in CityKioskSites.ForLayout(layout).Sites)
            {
                if (partition != null && kiosk.IsRidge) continue;
                RidgeKioskWorld.Build(kiosk.IsRidge ? ridge : world, kiosk, true, out var shelters);
                kioskShelters.AddRange(shelters);
            }

            ReportBlock("kiosks_and_entrance_lighting", blockTimer);
            yield return new CompositionStep("kiosks_and_entrance_lighting", .92f);
            blockTimer.Restart();
            GameObject decorationRoot =
                CityDecorationWorldBuilder.Build(
                    world,
                    layout,
                    decorationPlan);
            CityParkFurnitureWorldBuilder.Build(world, layout, decorationPlan);
            var balanceStations = new List<CityPlaygroundBalanceStation>(4);
            foreach (CityPlaygroundLandscapePlan.Site playground in playLandscape.Sites)
                if (CityPlaygroundSwingBuilder.BuildBalanceStation(world, playground.Balance) is { } station)
                    balanceStations.Add(station);
            ReportBlock("street_dressing", blockTimer);
            yield return new CompositionStep("street_dressing", 0.94f);
            blockTimer.Restart();

            // Litter lies on what every dresser before it has drawn; the
            // plan itself was read with the other world plans.
            CityLitterWorldBuilder.Build(world, layout, litterPlan, banks);
            ReportBlock(
                "litter",
                blockTimer,
                GameLog.Field("parts", litterPlan.Parts.Count),
                GameLog.Field("triangles", litterPlan.TriangleCount));
            yield return new CompositionStep("litter", 0.955f);
            blockTimer.Restart();

            // The imported casting and jets share a frame with the water sheet.
            CityFountainWaterBuilder.Build(
                world,
                layout,
                decorationPlan);
            ReportBlock("fountain_water", blockTimer);
            yield return new CompositionStep("fountain_water", 0.97f);
            blockTimer.Restart();

            // Cloth is a live skinned sim and can never join a
            // combined batch, so the wind dressing builds with the
            // swing seats and the fountain water — after every static
            // dresser whose structures it hangs from.
            CityWindDressingPlan windDressingPlan =
                CityWindDressingPlanner.Create(
                    layout,
                    decorationPlan,
                    seacoastPlan,
                    cemeteryPlan,
                    fringeYardPlan);
            if (background) yield return new CompositionStep("wind_plan", .975f);
            GameObject windDressingRoot = null;
            foreach (var step in CityWindDressingWorldBuilder.BuildSteps(world, windDressingPlan,
                partition == null ? null : partition.IsLower, root => windDressingRoot = root))
                if (background) yield return step;

            var ridgeVegetation = CityRidgeVegetationPlan.ForLayout(layout);
            if (partition == null) ridgeVegetation.Build(ridge);
            walkableArea.ExcludePolygons(ridgeVegetation.Trunks);
            groundSurface.SetGrassContext(layout, seacoastPlan, decorations: decorationPlan);
            if (background) yield return new CompositionStep("wind_dressing", .98f);
            CityOpenAreaDecorationPlan openAreaDecorationPlan = null;
            GameObject openAreaDecorationRoot = null;
            yield return groundSurface.FinalizeSurfaceSteps(background, banks, streamingView, grade =>
            {
                openAreaDecorationPlan = CityOpenAreaDecorationPlanner.Create(layout, grade);
                openAreaDecorationRoot = CityOpenAreaWorldBuilder.Build(world, openAreaDecorationPlan, grade);
                CityResidentialCourtyardWorldBuilder.FitShelterFeet(residentialCourtyardRoot.transform,
                    residentialCourtyards, grade);
            });
            if (background) yield return new CompositionStep("ground_complete", .99f);
            yield return groundSurface.BuildSoilTreesAndLeavesSteps(lower: true, ridge: partition == null,
                cemetery: cemeteryPlan, walkable: walkableArea);
            completed(new CityWorldResult(
                world.gameObject,
                walkableArea,
                bars,
                playerHome,
                supermarket,
                churchPlan,
                churchCemeteryPassagePlan,
                churchCourtyardPlan,
                churchCourtyardRoot,
                church,
                fencePlan,
                parkRoot,
                districtPointOfInterestRoot,
                openAreaDecorationPlan,
                openAreaDecorationRoot,
                cemeteryPlan,
                cemeteryExcavation,
                seacoastPlan,
                decorationPlan,
                decorationRoot,
                riverRoot,
                riverQuayLampAnchors,
                mountainBoundaryPlan,
                mountainBoundaryRoot,
                fringeYardPlan,
                fringeYard,
                windDressingPlan,
                windDressingRoot,
                archShelterPlan,
                archShelter,
                eastExitPlan,
                eastExit,
                bounds,
                cafe,
                cafeSite,
                cafeRainShelter,
                residentialCourtyards,
                residentialCourtyardRoot, kioskShelters, ridge == world ? null : ridge.gameObject, railRests,
                balanceStations.AsReadOnly()));
            ReportBlock(
                "world_complete",
                blockTimer,
                GameLog.Field(
                    "blocks_total_ms",
                    blocksTotal.Elapsed.TotalMilliseconds));
            yield return new CompositionStep("world_complete", 1f);
        }

        private static IEnumerator BuildRidgeDressingSteps(Transform parent, CityLayout layout, List<Collider> rainShelters,
            List<CityRailRestSpot> railRests, CityBankStreaming banks = null)
        {
            Transform At(Rect footprint) => banks?.GeometryParent(parent, footprint) ?? parent;
            CityHillsideSiteDetails.Build(parent, layout);
            if (banks != null) yield return new CompositionStep("ridge_sites", .59f);
            RidgeRavineWorld.Build(parent, layout, rainShelters);
            if (banks != null) yield return new CompositionStep("ridge_ravine", .61f);
            CityHillsideFurnitureWorld.Build(parent, layout);
            if (banks != null) yield return new CompositionStep("ridge_furniture", .63f);
            Transform loft = CityPigeonLoftWorld.Build(parent, layout);
            var cobbler = CityCobblerSitePlan.ForLayout(layout);
            if (cobbler.IsEnabled)
            {
                CityCobblerWorld.Build(At(cobbler.Bounds), cobbler, true, out var shelter);
                if (shelter != null) rainShelters.Add(shelter);
            }

            if (RidgeBasketballPlan.ForLayout(layout) is { } basketball)
                RidgeBasketballCourt.Build(parent, layout, basketball);
            if (banks != null) yield return new CompositionStep("ridge_court", .65f);
            var glassReturn = CityGlassReturnSitePlan.ForLayout(layout);
            if (glassReturn.IsEnabled)
            {
                Transform pavilion = CityGlassReturnWorld.Build(At(CityGlassReturnSitePlan.LandReservation),
                    glassReturn, true, out var shelter);
                pavilion.GetComponent<CityGlassReturnWorker>().ConfigureCommute(
                    CityGlassReturnWorkerPlan.ForLayout(layout));
                if (shelter != null) rainShelters.Add(shelter);
            }

            if (loft != null)
                foreach (var collider in loft.GetComponentsInChildren<BoxCollider>())
                    if (collider.isTrigger && collider.name == "Pigeon loft rain shelter") rainShelters.Add(collider);

            CityRailRestSpot.AddRidgePorches(layout, railRests);
            if (banks != null) yield return new CompositionStep("ridge_porches", .67f);
            if (RidgeGaragePlan.ForLayout(layout) is { } garages)
                rainShelters.Add(RidgeGarageWorld.Build(At(garages.Bounds), garages, true, railRests));
            if (banks != null) yield return new CompositionStep("ridge_garages", .69f);
            if (RidgeCellarPlan.ForLayout(layout) is { } cellars)
                RidgeCellarWorld.Build(At(cellars.Bounds), layout, cellars, true);
            if (banks != null) yield return new CompositionStep("ridge_cellars", .71f);
            if (RidgeMotelPlan.ForLayout(layout) is { } motel)
                RidgeMotelWorld.Build(At(motel.Court), motel, rainShelters);
            RidgeParkingWorld.Build(parent, layout, true);
            if (banks != null) yield return new CompositionStep("ridge_parking", .73f);
            if (CityPawnshopPlan.TryCreate(layout, out var pawnshop))
            {
                CityPawnshopWorld.Build(At(pawnshop.Bounds), pawnshop, true, out var shelter);
                if (shelter != null) rainShelters.Add(shelter);
            }
        }

        // These builders yield only completed composition steps. Time each
        // MoveNext so rendering between steps stays out of the work totals.
        private static IEnumerator MeasureRoadSteps(string block, IEnumerator steps, GameLogField detail)
        {
            var timer = new Stopwatch();
            double peak = 0d;
            try
            {
                while (true)
                {
                    double previous = timer.Elapsed.TotalMilliseconds;
                    timer.Start();
                    bool pending = steps.MoveNext();
                    timer.Stop();
                    peak = Math.Max(peak, timer.Elapsed.TotalMilliseconds - previous);
                    if (!pending) break;
                    yield return steps.Current;
                }
            }
            finally { (steps as IDisposable)?.Dispose(); }
            ReportBlock(block, timer, detail, GameLog.Field("max_step_ms", peak));
            BuildBlockMeasured?.Invoke(block + "/peak_step", peak);
        }

        private static void ReportBlock(
            string block,
            Stopwatch timer,
            params GameLogField[] extra)
        {
            timer.Stop();
            double milliseconds = timer.Elapsed.TotalMilliseconds;
            BuildBlockMeasured?.Invoke(block, milliseconds);
            var fields = new GameLogField[2 + extra.Length];
            fields[0] = GameLog.Field("block", block);
            fields[1] = GameLog.Field(
                "duration_ms",
                milliseconds);
            Array.Copy(extra, 0, fields, 2, extra.Length);
            GameLog.Debug("city", "world_build_block", fields);
        }

        /// <summary>
        /// Street furniture standing on a precinct boundary. A shelter is
        /// set <c>RoadsidePoleOutsideRoadEdge</c> behind the kerb, so the
        /// one at the church corner lands on church land; the garden fence
        /// is planned in the ground pass, long before any stop exists, and
        /// used to run a post through the shelter and both rails across its
        /// bench. The footprints travel into the ground pass so a boundary
        /// run can open around them, the way the church's own gate opens.
        /// Grounding a stop reads the street surface plan and nothing
        /// physical, so asking for the plan this early is safe and the
        /// memo hands the same instance to the stop builder later.
        /// </summary>
        private static IReadOnlyList<Rect> DescribeBoundaryStreetFurniture(CityLayout layout)
        {
            return new List<Rect>(CityBusNetworkFurniture.Reservations(CityDistrictBusPlanner.Create(layout), layout));
        }

        private static IEnumerator BuildGroundSteps(
            Transform parent,
            CityLayout layout,
            CityFringeYardPlan fringeYardPlan,
            CityGenerationSettings settings,
            bool seacoastBuildsTheSea,
            IReadOnlyList<Rect> precinctBoundaryApertures,
            bool background,
            Action<Bounds, GameObject, CityCemeteryGroundExcavation> completed)
        {
            Transform surfaces = new GameObject("City Surfaces").transform;
            surfaces.SetParent(parent, false);
            var water = new List<Bounds>();
            float terrainBottom =
                layout.ElevationPlan.MinimumElevation - 0.32f;
            for (int index = 0; index < layout.Surfaces.Count; index++)
            {
                CitySurfaceDescriptor surface = layout.Surfaces[index];
                if (CityTerrainSurfacePlan.UsesContinuousTop(surface))
                {
                    continue;
                }

                bool isWater = surface.IsWater;
                float topY = surface.PhysicalTopY;
                float height = isWater
                    ? 0.10f
                    : Mathf.Max(0.32f, topY - terrainBottom);
                float centerY = isWater
                    ? surface.DatumY - 0.17f
                    : topY - height * 0.5f;
                List<Rect> patches = CreateSurfacePatches(
                    layout,
                    surface);
                for (int patchIndex = 0;
                     patchIndex < patches.Count;
                     patchIndex++)
                {
                    Rect patch = patches[patchIndex];
                    var bounds = new Bounds(
                        new Vector3(
                            patch.center.x,
                            centerY,
                            patch.center.y),
                        new Vector3(
                            patch.width,
                            height,
                            patch.height));
                    switch (surface.Kind)
                    {
                        case CitySurfaceKind.Water:
                            // The sea is drawn by
                            // CitySeacoastWorldBuilder, which gives it
                            // swell, a shore shelf and a foam line -
                            // the same hand-off the river already
                            // gets. The flat slab survives only where
                            // no precinct claims the water.
                            if (!(seacoastBuildsTheSea &&
                                  surface.Feature ==
                                  CityAreaFeatureKind.NorthWaterfront))
                            {
                                water.Add(bounds);
                            }

                            break;
                        case CitySurfaceKind.RiverWater:
                            break;
                    }
                }
            }

            yield return BuildDistrictGroundSteps(surfaces, layout, background);
            GameObject parkLawn = null;
            yield return CityTerrainSurfaceWorldBuilder.BuildTerrainSteps("Park Lawn", surfaces, layout,
                CitySurfaceKind.ParkGround, ParkGrass, false,
                CityParkSurfaceAppearance.GetRecipe(CityParkSurfaceKind.Lawn).MetersPerTile,
                null, null, background, lawn => parkLawn = FinishParkLawn(lawn));
            yield return new CompositionStep("park_ground", .13f);
            CityFringeYardGroundWorldResult fringeGround = default;
            yield return CityFringeYardGroundWorldBuilder.BuildSteps(surfaces, layout, fringeYardPlan,
                background, value => fringeGround = value);
            var groundTimer = Stopwatch.StartNew();
            GameObject churchGround = null;
            foreach (var step in CityChurchGroundWorldBuilder.BuildSteps(surfaces, layout,
                precinctBoundaryApertures, value => churchGround = value, background))
            {
                groundTimer.Stop();
                yield return step;
                groundTimer.Start();
            }
            ReportBlock("fringe_ground/church", groundTimer);
            yield return new CompositionStep("fringe_ground_church", .143f);
            groundTimer.Restart();
            foreach (var step in CityEastGroundTransition.ApplySteps(surfaces, layout))
            {
                groundTimer.Stop();
                yield return step;
                groundTimer.Start();
            }
            ReportBlock("fringe_ground/transition", groundTimer);
            groundTimer.Restart();
            CityGroundSurfaceSystem.Register(fringeGround.GenericGround, 0);
            CityGroundSurfaceSystem.Register(fringeGround.MountainGround, 0);
            CityGroundSurfaceSystem.Register(churchGround, 0);
            ReportBlock("fringe_ground/index", groundTimer);
            yield return new CompositionStep("fringe_ground", .15f);
            // The sand carries the seacoast's tide-banded sheet over
            // UVs baked at its metre pitch; the tint stays the flat
            // colour the map and the compensation were solved against.
            // Both skins are the most expensive sampling of the build; a
            // City-interior start primes them on a pool thread.
            CityLayoutCache.TryTakePrimedTerrainSource(
                layout,
                PrimedTerrainSourceKind.BeachVisual,
                out CityTerrainMeshSource primedBeach);
            CityLayoutCache.TryTakePrimedTerrainSource(
                layout,
                PrimedTerrainSourceKind.BeachCollision,
                out CityTerrainMeshSource primedBeachCollision);
            if (background && (primedBeach.IsEmpty || primedBeachCollision.IsEmpty))
            {
                float tile = CitySeacoastSurfaceAppearance.GetRecipe(CitySeacoastSurfaceKind.Sand).MetersPerTile;
                var sampled = Task.Run(() =>
                {
                    CityTerrainMeshSource visual = primedBeach.IsEmpty ? CityTerrainSurfaceWorldBuilder.CreateMeshSource(
                        layout, CitySurfaceKind.Beach, tile, null, null, false, CityBeachSandPlan.MeshPitch) : primedBeach;
                    CityTerrainMeshSource collision = primedBeachCollision.IsEmpty ? CityTerrainSurfaceWorldBuilder.CreateMeshSource(
                        layout, CitySurfaceKind.Beach, tile, null, null, false, CityBeachSandPlan.CollisionPitch) : primedBeachCollision;
                    return (visual, collision);
                });
                yield return sampled;
                (primedBeach, primedBeachCollision) = sampled.GetAwaiter().GetResult();
            }
            GameObject beach = CityTerrainSurfaceWorldBuilder.BuildWithSource(
                "Beach",
                surfaces,
                layout,
                CitySurfaceKind.Beach,
                CityExteriorAppearance.BeachSand,
                false,
                CitySeacoastSurfaceAppearance.GetRecipe(
                    CitySeacoastSurfaceKind.Sand).MetersPerTile,
                null,
                null,
                false,
                out CityTerrainMeshSource beachSource,
                primedBeach,
                primedBeachCollision);
            if (beach != null)
            {
                CitySeacoastSurfaceAppearance.ApplyCombined(
                    beach.GetComponent<Renderer>(),
                    CitySeacoastSurfaceKind.Sand,
                    CityExteriorAppearance.BeachSand);
                if (background) yield return new CompositionStep("beach_mesh", .16f);
                var sand = background ? Task.Run(() => SampleLooseBeachSand(layout, beachSource)) : null;
                if (sand != null) yield return sand;
                var (vertices, normals, grounds, depths, rain) = sand == null
                    ? SampleLooseBeachSand(layout, beachSource) : sand.GetAwaiter().GetResult();
                Mesh visual = beach.GetComponent<MeshFilter>().sharedMesh;
                visual.name = "Beach Loose Sand Mesh";
                visual.SetVertices(vertices);
                visual.SetNormals(normals);
                visual.RecalculateBounds();
                beach.AddComponent<CitySandTreading>().Initialize(layout, visual, grounds, depths, vertices, normals, rain);
                // The sand claimant answers first while it is attached;
                // the stamp is what a bare beach sounds like otherwise.
                FootstepGround.Stamp(beach, FootstepGroundKind.Sand);
                CityGroundSurfaceSystem.Register(beach, 0, dynamic: true);
            }
            yield return new CompositionStep("beach_ground", .17f);
            // The cemetery slab is built apart from the other
            // surfaces because it is the one ground in the city that
            // changes after the world is built: a dug grave is a
            // rectangle taken out of it and the slab comes back
            // without that rectangle. The excavation register that
            // owns those rebuilds rides on the surfaces root.
            GameObject cemeteryGround =
                CityCemeteryGroundWorldBuilder.Build(
                    surfaces,
                    layout,
                    null);
            CityCemeteryGroundExcavation cemeteryExcavation = cemeteryGround == null
                ? null
                : CityCemeteryGroundExcavation.Attach(
                    surfaces.gameObject,
                    layout,
                    cemeteryGround);
            BuildCombinedBoxesIfAny(
                "Water",
                surfaces,
                water,
                CityExteriorAppearance.Water);

            Rect footprint = layout.WorldXZBounds;
            float minimumY = layout.ElevationPlan.MinimumElevation - 0.5f;
            float maximumY = layout.ElevationPlan.MaximumElevation +
                             Mathf.Max(
                                 settings.MaximumBuildingHeight,
                                 settings.MaximumOrdinaryBuildingHeight) +
                             2f;
            completed(new Bounds(
                new Vector3(
                    footprint.center.x,
                    (minimumY + maximumY) * 0.5f,
                    footprint.center.y),
                new Vector3(
                    footprint.width,
                    maximumY - minimumY,
                    footprint.height)), parkLawn, cemeteryExcavation);
        }

        /// <summary>
        /// The park's continuous ground. It is the one terrain surface
        /// that does not use the city soil sheet: trodden turf on its
        /// own metre pitch, tinted with the green the flat lawn always
        /// had. Null when the layout has no park cells.
        /// </summary>
        /// <summary>
        /// The buildable ground, one mesh per district instead of one
        /// for the whole city. Every district's soil carries its own
        /// wear cast, so the four quadrants finally contribute to the
        /// art bible's grayscale and three-second reads instead of
        /// sharing one white-tinted sheet.
        ///
        /// Splitting costs three extra draws and no seam: the surfaces
        /// are cut on `26 m` cell edges, which are street centrelines,
        /// so every boundary between two districts' soil lies under the
        /// middle of a road. Any buildable ground that belongs to no
        /// district keeps the neutral sheet.
        /// </summary>
        private static (Vector3[] vertices, Vector3[] normals, float[] grounds, float[] depths, CityRainMesh rain)
            SampleLooseBeachSand(CityLayout layout, CityTerrainMeshSource source)
        {
            // Work on independent channels. Neither the fixed collider nor the
            // visual mesh is touched on the sampling thread.
            Vector3[] vertices = source.Vertices.ToArray();
            Vector3[] normals = source.Normals.ToArray();
            var grounds = new float[vertices.Length];
            var depths = new float[vertices.Length];
            // The surface bounds and the field constants are resolved once
            // per surface, not read back under every vertex.
            var beachBounds = new List<Rect>();
            var fields = new List<CityBeachSandPlan.Field>();
            foreach (CitySurfaceDescriptor surface in layout.Surfaces)
            {
                if (surface.Kind != CitySurfaceKind.Beach)
                    continue;
                beachBounds.Add(surface.WorldBounds);
                fields.Add(new CityBeachSandPlan.Field(
                    layout.ElevationPlan, surface));
            }

            for (int index = 0; index < vertices.Length; index++)
            {
                Vector3 vertex = vertices[index];
                grounds[index] = vertex.y;
                var point = new Vector2(vertex.x, vertex.z);
                for (int surfaceIndex = 0;
                     surfaceIndex < beachBounds.Count;
                     surfaceIndex++)
                {
                    Rect bounds = beachBounds[surfaceIndex];
                    if (point.x < bounds.xMin - 0.001f || point.x > bounds.xMax + 0.001f ||
                        point.y < bounds.yMin - 0.001f || point.y > bounds.yMax + 0.001f)
                        continue;
                    CityBeachSandPlan.Field field = fields[surfaceIndex];
                    depths[index] = field.SampleLooseDepth(point);
                    // Different terrain patches duplicate edge vertices.
                    // Analytic normals keep their loose skin continuous too.
                    // The loose skin's slope is the closed-form gradient of
                    // the depth field, tilting the sampled ground normal the
                    // way the four finite-difference taps used to: a rise
                    // of dDepth/dx leans the normal by -dDepth/dx.
                    if (depths[index] > 0f)
                    {
                        Vector2 gradient =
                            CityBeachSandPlan.SampleLooseDepthGradient(
                                in field,
                                point);
                        Vector3 normal = normals[index] / Mathf.Max(0.01f, normals[index].y);
                        normal.x -= gradient.x;
                        normal.z -= gradient.y;
                        normals[index] = normal.normalized;
                    }
                    break;
                }
                vertex.y += depths[index];
                vertices[index] = vertex;
            }
            var rain = new CityRainMesh(vertices, source.Triangles.ToArray(), CityBeachSandPlan.MaximumLooseDepth);
            return (vertices, normals, grounds, depths, rain);
        }

        private static IEnumerator BuildDistrictGroundSteps(
            Transform surfaces,
            CityLayout layout, bool background)
        {
            var parkingCuts = new List<Rect>();
            foreach (DistrictParkingPlan parking in DistrictParkingPlan.ForLayout(layout))
                parkingCuts.AddRange(parking.Surfaces);
            var districtAreaIds = new List<string>();
            for (int index = 0; index < layout.Districts.Count; index++)
            {
                CityDistrictDescriptor district = layout.Districts[index];
                if (district.Kind == CityDistrictKind.CentralPark ||
                    string.IsNullOrEmpty(district.AreaId) ||
                    districtAreaIds.Contains(district.AreaId))
                {
                    continue;
                }

                districtAreaIds.Add(district.AreaId);
                GameObject ground = null;
                yield return CityTerrainSurfaceWorldBuilder.BuildTerrainSteps($"Active Land ({district.AreaId})", surfaces,
                    layout, CitySurfaceKind.BuildableGround, Color.white, true, null, parkingCuts,
                    CityTerrainSurfaceAreaFilter.IncludeOnly(new[] { district.AreaId }), background, value => ground = value);
                if (ground == null)
                {
                    continue;
                }

                FootstepGround.Stamp(ground, FootstepGroundKind.Soil);
                // Build applies the neutral ground sheet itself, so the
                // district cast has to be written after it, not through
                // the colour argument it overwrites.
                CityExteriorAppearance.ApplyGroundSurface(
                    ground.GetComponent<Renderer>(),
                    CityExteriorAppearance.ResolveDistrictGroundTint(
                        CityDistrictPresentationPlanner
                            .GetProfile(district.Kind)
                            .Wear));
                CityGroundSurfaceSystem.Register(ground, 0);
                yield return new CompositionStep("district_soil", .12f);
            }

            yield return CityTerrainSurfaceWorldBuilder.BuildTerrainSteps(
                "Active Land",
                surfaces,
                layout,
                CitySurfaceKind.BuildableGround,
                Color.white,
                true,
                null,
                parkingCuts,
                CityTerrainSurfaceAreaFilter.Excluding(districtAreaIds), background, openLand =>
                {
                    FootstepGround.Stamp(openLand, FootstepGroundKind.Soil);
                    CityGroundSurfaceSystem.Register(openLand, 0);
                });
        }

        internal static GameObject BuildParkLawn(
            Transform parent,
            CityLayout layout)
        {
            GameObject lawn = CityTerrainSurfaceWorldBuilder.Build(
                "Park Lawn",
                parent,
                layout,
                CitySurfaceKind.ParkGround,
                ParkGrass,
                false,
                CityParkSurfaceAppearance
                    .GetRecipe(CityParkSurfaceKind.Lawn)
                    .MetersPerTile);
            return FinishParkLawn(lawn);
        }

        private static GameObject FinishParkLawn(GameObject lawn)
        {
            if (lawn != null)
            {
                FootstepGround.Stamp(lawn, FootstepGroundKind.Grass);
                CityParkSurfaceAppearance.ApplyCombined(
                    lawn.GetComponent<Renderer>(),
                    CityParkSurfaceKind.Lawn,
                    ParkGrass);
                CityGroundSurfaceSystem.Register(lawn, 0);
            }

            return lawn;
        }

        private static List<Rect> CreateSurfacePatches(
            CityLayout layout,
            CitySurfaceDescriptor surface)
        {
            return CityTerrainSurfaceWorldBuilder.CreateSurfacePatches(
                layout,
                surface);
        }

        private static IEnumerator BuildRoadsSteps(
            Transform parent,
            CityLayout layout,
            CityFringeYardPlan fringeYardPlan, CityDistrictStreamingPlan partition)
        {
            Transform roads = new GameObject("Road Network").transform;
            roads.SetParent(parent, false);
            Stopwatch subTimer = Stopwatch.StartNew();
            CityStreetSurfacePlan plan =
                CityStreetSurfacePlanner.Create(layout);
            ReportBlock(
                "roads_and_river/street_plan",
                subTimer,
                GameLog.Field("street_boxes", plan.StreetGeometry.Count),
                GameLog.Field("sidewalk_boxes", plan.SidewalkGeometry.Count),
                GameLog.Field(
                    "marking_boxes",
                    plan.CenterMarkingGeometry.Count +
                    plan.CrosswalkMarkingGeometry.Count));
            var surface = CityStreetSurfaceWorldBuilder.BuildSteps("Unified Street Surface", roads, layout, plan,
                include: partition == null ? null : partition.IncludeLowerStreet,
                incremental: partition != null);
            yield return MeasureRoadSteps("roads_and_river/street_surface", surface,
                GameLog.Field("patches", plan.SupportPlan.Patches.Count));
            if (partition != null) yield return new CompositionStep("street_surface", .365f);
            subTimer.Restart();
            CityBuildingEntranceWorldBuilder.Build(roads, layout);
            ReportBlock("roads_and_river/entrances", subTimer);
            if (partition != null) yield return new CompositionStep("street_entrances", .37f);
            subTimer.Restart();
            BuildOrientedSurfaceBoxesIfAny(
                "Road Center Markings",
                roads,
                plan.CenterMarkingGeometry,
                Color.white,
                false,
                CityExteriorAppearance.RoadMarkingTextureTileSize,
                CityExteriorAppearance.ApplyRoadMarkingSurface);
            BuildStreetRibbonMeshes("Curved Road Center Markings", roads, layout,
                plan.CurvedCenterMarkingRibbons, Color.white, false,
                CityExteriorAppearance.RoadMarkingTextureTileSize, CityExteriorAppearance.ApplyRoadMarkingSurface,
                FootstepGroundKind.None, false);
            var pawnshopPaint = CityPawnshopCrosswalkPlan.ForLayout(layout).Markings;
            var legacyCrossings = new List<RuntimeOrientedBox>(plan.CrosswalkMarkingGeometry.Count - pawnshopPaint.Count);
            var ridgeCrossings = partition == null ? null : new HashSet<RuntimeOrientedBox>(RidgeStopPaint(plan));
            // The planner appends the new imported paint after the unchanged legacy zebras.
            for (int i = 0; i < plan.CrosswalkMarkingGeometry.Count - pawnshopPaint.Count; i++)
            {
                var stripe = plan.CrosswalkMarkingGeometry[i];
                if (ridgeCrossings == null || !ridgeCrossings.Contains(stripe)) legacyCrossings.Add(stripe);
            }
            BuildStreetCrossingPaint(roads, legacyCrossings);
            if (partition == null)
                CityStreetSurfaceWorldBuilder.BuildPaint("Pawnshop Pedestrian Crossings", roads, pawnshopPaint);
            ReportBlock(
                "roads_and_river/markings",
                subTimer,
                GameLog.Field(
                    "boxes",
                    plan.CenterMarkingGeometry.Count +
                    plan.CrosswalkMarkingGeometry.Count));
            if (partition != null) yield return new CompositionStep("street_markings", .38f);
            subTimer.Restart();
            // Gutters and the flat open precincts pool separately but
            // draw as one sheet: the cemetery terrace and the church
            // ground are the only ground level enough for a
            // six-millimetre slab to lie true on - the fringe yards are
            // terrain since the landscape pass and pool nothing until
            // they carry a height model the planner can read.
            var puddles = new List<RuntimeOrientedBox>(
                CityPuddlePlanner.Create(plan, layout.Seed));
            puddles.AddRange(
                CityPuddlePlanner.CreateOpenGround(
                    layout,
                    layout.Seed,
                    fringeYardPlan));
            puddles.RemoveAll(puddle => CityTerraceSurfaceCuts.Reserves(layout, puddle.Center, .5f));
            double puddlePlanMs = subTimer.Elapsed.TotalMilliseconds;
            CityPuddleWorldBuilder.Build(roads, puddles);
            ReportBlock(
                "roads_and_river/puddles",
                subTimer,
                GameLog.Field("plan_ms", puddlePlanMs),
                GameLog.Field("patches", puddles.Count));
        }

        private static IEnumerable<RuntimeOrientedBox> RidgeStopPaint(CityStreetSurfacePlan plan)
        {
            foreach (var site in plan.StopCrossings)
                if (site.HillsideBank.HasValue)
                    foreach (var stripe in site.Stripes) yield return stripe;
        }

        private static void BuildStreetCrossingPaint(Transform root, IReadOnlyList<RuntimeOrientedBox> paint) =>
            BuildOrientedSurfaceBoxesIfAny("Pedestrian Crossings", root, paint, Color.white, false,
                CityExteriorAppearance.RoadMarkingTextureTileSize, CityExteriorAppearance.ApplyRoadMarkingSurface);

        private static void AddRoadGeometry(
            IDictionary<WorldChunkKey, RoadChunkGeometry> chunks,
            IReadOnlyList<Bounds> source,
            Action<RoadChunkGeometry, Bounds> add)
        {
            for (int index = 0; index < source.Count; index++)
            {
                Bounds bounds = source[index];
                WorldChunkKey key =
                    WorldChunkKey.FromPosition(bounds.center);
                if (!chunks.TryGetValue(
                        key,
                        out RoadChunkGeometry geometry))
                {
                    geometry = new RoadChunkGeometry();
                    chunks.Add(key, geometry);
                }

                add(geometry, bounds);
            }
        }

        private static void BuildElevationStructures(
            Transform parent,
            CityLayout layout)
        {
            if (layout.ElevationPlan.SignatureStairs.Count == 0)
            {
                return;
            }

            Transform root = new GameObject(
                "City Elevation Structures").transform;
            root.SetParent(parent, false);
            for (int index = 0;
                 index < layout.ElevationPlan.SignatureStairs.Count;
                 index++)
            {
                CityElevationStairDescriptor stair =
                    layout.ElevationPlan.SignatureStairs[index];
                CityElevationStairPlacement placement =
                    CityElevationStairPlacementPlanner.Create(
                        layout,
                        stair);
                CityExteriorStairWorldBuilder.Build(
                    root,
                    placement.ExteriorPlan);
                CityExteriorStairWorldBuilder.BuildGroundJoints(root, layout, stair, placement);
                CityExteriorStairWorldBuilder.BuildRails(
                    root,
                    new[]
                    {
                        placement.LowerInnerRail,
                        placement.UpperInnerRail
                    },
                    $"{stair.Id} Approach Guard Rails");
            }
        }

        internal static GameObject BuildPark(
            Transform parent,
            CityLayout layout,
            GameObject parkLawn)
        {
            CityParkPlan plan = layout?.Park;
            if (plan == null || !plan.IsEnabled)
            {
                return null;
            }

            Transform park = new GameObject("Central Park").transform;
            park.SetParent(parent, false);
            CityMiscAssetProvider miscProvider =
                CityMiscAssetProvider.LoadOrThrow();
            if (parkLawn != null)
            {
                parkLawn.transform.SetParent(park, false);
            }

            Rect bounds = plan.WalkableBounds;
            Vector3 center = new Vector3(
                bounds.center.x,
                plan.Center.y,
                bounds.center.y);
            for (int regionIndex = 0;
                 regionIndex < plan.Regions.Count;
                 regionIndex++)
            {
                CityParkRegionPlan region = plan.Regions[regionIndex];
                GameObject plaza =
                    CityTerrainSurfaceWorldBuilder.BuildConformingDisc(
                        $"Park Plaza {regionIndex + 1}",
                        park,
                        layout,
                        region.PlazaPosition,
                        ParkPlazaRadius,
                        ParkPlazaTopOffset,
                        ParkPlazaThickness,
                        ParkPlaza,
                        CityParkSurfaceAppearance
                            .GetRecipe(CityParkSurfaceKind.Plaza)
                            .MetersPerTile);
                CityParkSurfaceAppearance.ApplyCombined(
                    plaza.GetComponent<Renderer>(),
                    CityParkSurfaceKind.Plaza,
                    ParkPlaza);
                FootstepGround.Stamp(plaza, FootstepGroundKind.Stone);
                CityGroundSurfaceSystem.Register(plaza, 40);
            }

            var trunks = new List<RuntimeMeshPlacement>(
                plan.TreePositions.Count);
            var canopies = new List<RuntimeMeshPlacement>(
                plan.TreePositions.Count);
            Transform colliders =
                new GameObject("Park Tree Colliders").transform;
            colliders.SetParent(park, false);
            for (int index = 0;
                 index < plan.TreePositions.Count;
                 index++)
            {
                Vector3 position = plan.TreePositions[index];
                int variant = index %
                    CityMiscAssetProvider.GetVariantCount(
                        CityMiscKind.ParkTree);
                var form = new CityTreeForm(layout.Seed, position, variant);
                int treePartCount = CityMiscAssetProvider.GetPartCount(
                    CityMiscKind.ParkTree);
                for (int partIndex = 0;
                     partIndex < treePartCount;
                     partIndex++)
                {
                    CityMiscMeshPart part = miscProvider.GetPartOrThrow(
                        CityMiscKind.ParkTree,
                        variant,
                        partIndex);
                    if (part.Role == CityMiscMeshRole.Bark)
                    {
                        trunks.Add(new RuntimeMeshPlacement(part.Mesh, position, form.Rotation, form.Wood));
                    }
                    else if (part.Role == CityMiscMeshRole.Foliage)
                    {
                        canopies.Add(new RuntimeMeshPlacement(part.Mesh, position + Vector3.up * form.CrownLift,
                            form.Rotation, form.Crown));
                    }
                    else
                    {
                        throw new InvalidOperationException(
                            $"Unexpected park-tree role {part.Role}.");
                    }
                }

                GameObject colliderObject =
                    new GameObject($"Tree Collider {index + 1}");
                colliderObject.AddComponent<CitySoundTree>().Height = form.LeafHeight;
                colliderObject.transform.SetParent(colliders, false);
                colliderObject.transform.position =
                    position;
                colliderObject.transform.rotation = form.Rotation;
                BoxCollider collider =
                    colliderObject.AddComponent<BoxCollider>();
                collider.size = Vector3.Scale(new Vector3(.62f, 2.3f, .62f), form.Wood);
                collider.center = Vector3.up * (collider.size.y * .5f);
            }

            BuildParkSurfaceMeshesIfAny(
                "Imported Park Tree Trunks",
                park,
                trunks,
                CityParkSurfaceKind.Bark,
                ParkTrunk);
            BuildParkSurfaceMeshesIfAny(
                "Imported Park Tree Canopies",
                park,
                canopies,
                CityParkSurfaceKind.Foliage,
                ParkCanopy);

            var benchParts = new List<RuntimeMeshPlacement>(
                plan.Benches.Count);
            var replacementParts = new List<RuntimeMeshPlacement>(2);
            var repairMetalParts = new List<RuntimeMeshPlacement>(2);
            for (int index = 0;
                 index < plan.Benches.Count;
                 index++)
            {
                CityParkBenchDescriptor bench = plan.Benches[index];
                CityMiscKind kind = index % CityParkBenchPlanner.BenchCountPerRegion == 1
                    ? CityMiscKind.ParkBenchRepaired : CityMiscKind.ParkBench;
                int variant = kind == CityMiscKind.ParkBench ? index % 2 : 0;
                int partCount = CityMiscAssetProvider.GetPartCount(kind);
                for (int partIndex = 0; partIndex < partCount; partIndex++)
                {
                    CityMiscMeshPart part = miscProvider.GetPartOrThrow(kind, variant, partIndex);
                    List<RuntimeMeshPlacement> target = part.Surface == CityMiscSurfaceKind.PaintedMetal
                        ? repairMetalParts : part.Role == CityMiscMeshRole.Masonry
                            ? replacementParts : benchParts;
                    target.Add(new RuntimeMeshPlacement(part.Mesh, bench.Position, bench.Rotation));
                }
            }

            BuildParkSurfaceMeshesIfAny(
                "Imported Park Benches",
                park,
                benchParts,
                CityParkSurfaceKind.Timber,
                ParkBench);
            BuildParkSurfaceMeshesIfAny("Park Bench Replacement Boards", park,
                replacementParts, CityParkSurfaceKind.Timber, new Color(0.43f, 0.40f, 0.31f));
            BuildParkSurfaceMeshesIfAny("Park Bench Repair Plates", park,
                repairMetalParts, CityParkSurfaceKind.PaintedMetal, new Color(0.26f, 0.29f, 0.27f));
            CityStaticCollisionBuilder.AddParkBenchColliders(
                park,
                plan.Benches);
            if (layout.HasParkBoundaryHedges)
            {
                BuildParkHedges(park, plan);
            }
            return park.gameObject;
        }

        private static void BuildParkHedges(
            Transform parent,
            CityParkPlan plan)
        {
            List<Bounds> hedges = DescribeParkHedges(plan);
            BuildParkSurfaceBoxesIfAny(
                "Park Boundary Hedges",
                parent,
                hedges,
                CityParkSurfaceKind.Foliage,
                ParkHedge);
            CityStaticCollisionBuilder.AddColliderGroup(
                parent,
                "Park Hedge Colliders",
                hedges);
        }

        internal static List<Bounds> DescribeParkHedges(CityParkPlan plan)
        {
            var hedges = new List<Bounds>(plan.Regions.Count * 8);
            for (int index = 0; index < plan.Regions.Count; index++)
            {
                CityParkRegionPlan region = plan.Regions[index];
                Rect bounds = region.WalkableBounds;
                float gateWidth = region.Gates.Count > 0
                    ? region.Gates[0].Width
                    : 6f;
                float halfGate = gateWidth * 0.5f;
                AddHorizontalBoundaryParts(
                    hedges,
                    bounds.xMin,
                    bounds.xMax,
                    bounds.center.x,
                    bounds.yMin,
                    halfGate,
                    region.Center.y);
                AddHorizontalBoundaryParts(
                    hedges,
                    bounds.xMin,
                    bounds.xMax,
                    bounds.center.x,
                    bounds.yMax,
                    halfGate,
                    region.Center.y);
                AddVerticalBoundaryParts(
                    hedges,
                    bounds.yMin,
                    bounds.yMax,
                    bounds.center.y,
                    bounds.xMin,
                    halfGate,
                    region.Center.y);
                AddVerticalBoundaryParts(
                    hedges,
                    bounds.yMin,
                    bounds.yMax,
                    bounds.center.y,
                    bounds.xMax,
                    halfGate,
                    region.Center.y);
            }

            return hedges;
        }

        private static void AddHorizontalBoundaryParts(
            ICollection<Bounds> target,
            float minimum,
            float maximum,
            float gateCenter,
            float fixedZ,
            float halfGate,
            float elevation)
        {
            AddHorizontalBoundaryPart(
                target,
                minimum,
                gateCenter - halfGate,
                fixedZ,
                elevation);
            AddHorizontalBoundaryPart(
                target,
                gateCenter + halfGate,
                maximum,
                fixedZ,
                elevation);
        }

        private static void AddHorizontalBoundaryPart(
            ICollection<Bounds> target,
            float minimum,
            float maximum,
            float fixedZ,
            float elevation)
        {
            if (maximum <= minimum)
            {
                return;
            }

            target.Add(new Bounds(
                new Vector3(
                    (minimum + maximum) * 0.5f,
                    elevation + 0.58f,
                    fixedZ),
                new Vector3(maximum - minimum, 1.16f, 0.72f)));
        }

        private static void AddVerticalBoundaryParts(
            ICollection<Bounds> target,
            float minimum,
            float maximum,
            float gateCenter,
            float fixedX,
            float halfGate,
            float elevation)
        {
            AddVerticalBoundaryPart(
                target,
                minimum,
                gateCenter - halfGate,
                fixedX,
                elevation);
            AddVerticalBoundaryPart(
                target,
                gateCenter + halfGate,
                maximum,
                fixedX,
                elevation);
        }

        private static void AddVerticalBoundaryPart(
            ICollection<Bounds> target,
            float minimum,
            float maximum,
            float fixedX,
            float elevation)
        {
            if (maximum <= minimum)
            {
                return;
            }

            target.Add(new Bounds(
                new Vector3(
                    fixedX,
                    elevation + 0.58f,
                    (minimum + maximum) * 0.5f),
                new Vector3(0.72f, 1.16f, maximum - minimum)));
        }

        private static void BuildBuilding(
            Transform parent,
            CityLayout layout,
            BuildingLot lot,
            int citySeed,
            Material emissiveMaterial,
            RoadWalkableArea walkableArea,
            IList<BarEntrance> bars,
            ref HomeEntrance playerHome,
            ref SupermarketEntrance supermarket)
        {
            if (!lot.HasBuilding)
            {
                return;
            }

            Transform building = new GameObject(
                lot.IsBar
                    ? $"Bar {lot.BarId}"
                    : lot.IsPlayerHome
                        ? "Player Home"
                        : lot.IsSupermarket
                            ? "Supermarket"
                            : $"Building {lot.Cell.x}-{lot.Cell.y}").transform;
            building.SetParent(parent, false);

            float foundationDepth = ResolveBuildingFoundationDepth(
                layout,
                lot);

            if (lot.IsOrdinaryBuilding)
            {
                var registry = CityBuildingPrototypeWorldBuilder.BuildCity(
                    building,
                    lot,
                    citySeed,
                    foundationDepth,
                    layout, combineFootings: true);
                CityMetalWorkshop.Build(layout, lot, registry);
                CityFishCannerySign.BuildClock(layout, lot, registry);
                return;
            }

            if (lot.IsBar)
            {
                CitySpecialBuildingWorldBuilder
                    .BuildBarCityInfrastructure(
                        building,
                        lot,
                        foundationDepth);
                BuildBarFront(building, layout, lot, walkableArea, bars);
                return;
            }

            if (lot.IsSupermarket)
            {
                CitySpecialBuildingWorldBuilder
                    .BuildSupermarketCityInfrastructure(
                        building,
                        lot,
                        foundationDepth);
                BuildSupermarketFront(
                    building,
                    layout,
                    lot,
                    walkableArea,
                    ref supermarket);
                return;
            }

            if (lot.IsPlayerHome)
            {
                CitySpecialBuildingWorldBuilder
                    .BuildPlayerHomeCityInfrastructure(
                        building,
                        lot,
                        foundationDepth);
                var exterior = CityPlayerHomeExteriorWorldBuilder.BuildCity(
                    building,
                    lot);
                BuildHomeFront(
                    building,
                    layout,
                    lot,
                    exterior,
                    emissiveMaterial,
                    walkableArea,
                    ref playerHome);
                return;
            }

            CitySpecialBuildingWorldBuilder.BuildCity(
                building,
                lot,
                citySeed,
                foundationDepth);
            BuildWindowBands(building, lot, citySeed);

        }

        internal static float ResolveBuildingFoundationDepth(
            CityLayout layout,
            BuildingLot lot)
        {
            CitySurfaceDescriptor surface = default;
            bool found = false;
            for (int index = 0; index < layout.Surfaces.Count; index++)
            {
                if (layout.Surfaces[index].Cell != lot.Cell)
                {
                    continue;
                }

                surface = layout.Surfaces[index];
                found = true;
                break;
            }

            if (!found || !CityTerrainSurfacePlan.UsesContinuousTop(surface))
            {
                return MinimumBuildingFoundationDepth;
            }

            float halfWidth = lot.Size.x * 0.5f;
            float halfDepth = lot.Size.y * 0.5f;
            Vector2[] samples =
            {
                new Vector2(
                    lot.Center.x - halfWidth,
                    lot.Center.z - halfDepth),
                new Vector2(
                    lot.Center.x + halfWidth,
                    lot.Center.z - halfDepth),
                new Vector2(
                    lot.Center.x - halfWidth,
                    lot.Center.z + halfDepth),
                new Vector2(
                    lot.Center.x + halfWidth,
                    lot.Center.z + halfDepth)
            };
            float lowestTop = float.PositiveInfinity;
            if (lot.HasFacadeRotation)
                samples = lot.CreateCollisionPolygons()[0];
            for (int index = 0; index < samples.Length; index++)
            {
                lowestTop = Mathf.Min(
                    lowestTop,
                    CityTerrainSurfacePlan.SampleTop(
                        layout,
                        surface,
                        samples[index]));
            }

            float authoredBase = lot.Center.y +
                                 CityFacadeGrid.MassBaseElevation;
            return Mathf.Max(
                MinimumBuildingFoundationDepth,
                authoredBase - lowestTop + 0.16f);
        }

        private static void BuildWindowBands(
            Transform parent,
            BuildingLot lot,
            int citySeed)
        {
            int floorCount = CityFacadeGrid.ResolveFloorCount(lot.Height);
            for (int floor = 0; floor < floorCount; floor++)
            {
                float y = CityFacadeGrid.ResolveFloorCenterY(floor);
                if (!CityFacadeGrid.IsFloorWithinHeight(floor, lot.Height))
                {
                    break;
                }

                Vector3 frontPosition;
                Vector3 backPosition;
                Vector3 windowSize;
                if (lot.HasRoadFrontage)
                {
                    Vector3 frontage = ResolveFacadeDirection(lot);
                    bool frontageIsX = Mathf.Abs(frontage.x) > 0.5f;
                    float facadeDistance = frontageIsX
                        ? lot.Size.x * 0.5f + CityFacadeGrid.FacadeProudOffset
                        : lot.Size.y * 0.5f + CityFacadeGrid.FacadeProudOffset;
                    Vector3 facadeOffset = frontage * facadeDistance;
                    frontPosition =
                        lot.Center + facadeOffset + (Vector3.up * y);
                    backPosition =
                        lot.Center - facadeOffset + (Vector3.up * y);
                    windowSize = frontageIsX
                        ? new Vector3(
                            CityFacadeGrid.PaneThickness,
                            0.7f,
                            CityFacadeGrid.ResolveRowLength(lot.Size.y))
                        : new Vector3(
                            CityFacadeGrid.ResolveRowLength(lot.Size.x),
                            0.7f,
                            CityFacadeGrid.PaneThickness);
                }
                else
                {
                    frontPosition = lot.Center + new Vector3(
                        0f,
                        y,
                        -(lot.Size.y * 0.5f +
                          CityFacadeGrid.FacadeProudOffset));
                    backPosition = lot.Center + new Vector3(
                        0f,
                        y,
                        lot.Size.y * 0.5f + CityFacadeGrid.FacadeProudOffset);
                    windowSize = new Vector3(
                        CityFacadeGrid.ResolveRowLength(lot.Size.x),
                        0.7f,
                        CityFacadeGrid.PaneThickness);
                }

                if (ShouldBuildGenericFrontWindowRow(lot, y))
                {
                    BuildWindowRow(
                        parent,
                        "Front Windows",
                        frontPosition,
                        windowSize,
                        lot,
                        citySeed,
                        floor,
                        0);
                }

                BuildWindowRow(
                    parent,
                    "Back Windows",
                    backPosition,
                    windowSize,
                    lot,
                    citySeed,
                    floor,
                    1);
            }
        }

        internal static bool ShouldBuildGenericFrontWindowRow(
            BuildingLot lot,
            float centerY)
        {
            if (lot == null)
            {
                throw new ArgumentNullException(nameof(lot));
            }

            if (lot.IsSupermarket && centerY < 2.30f)
            {
                return false;
            }

            if (!lot.IsPlayerHome ||
                !PlayerHomeBalconyGeometry.SupportsThirdFloor(
                    lot.Height))
            {
                return true;
            }

            const float genericWindowHalfHeight = 0.35f;
            float openingBottom =
                PlayerHomeBalconyGeometry.ApartmentFloorElevation;
            float openingTop =
                PlayerHomeBalconyGeometry.ApartmentFloorElevation +
                Mathf.Max(
                    PlayerHomeBalconyGeometry.DoorHeight,
                    PlayerHomeBalconyGeometry.WindowCenterY +
                    PlayerHomeBalconyGeometry.WindowHeight * 0.5f);
            return centerY + genericWindowHalfHeight <=
                   openingBottom ||
                   centerY - genericWindowHalfHeight >=
                   openingTop;
        }

        private static void BuildWindowRow(
            Transform parent,
            string name,
            Vector3 position,
            Vector3 rowSize,
            BuildingLot lot,
            int citySeed,
            int floor,
            int side)
        {
            Transform row = new GameObject(name).transform;
            row.SetParent(parent, false);
            row.localPosition = position;

            bool runsAlongX = rowSize.x > rowSize.z;
            float rowLength = runsAlongX ? rowSize.x : rowSize.z;
            int paneCount = CityFacadeGrid.ResolvePaneCount(rowLength);
            float paneLength =
                CityFacadeGrid.ResolvePaneLength(rowLength, paneCount);
            float paneHeight = CityFacadeGrid.ResolvePaneHeight(lot);

            for (int pane = 0; pane < paneCount; pane++)
            {
                float offset = CityFacadeGrid.ResolvePaneOffset(
                    rowLength,
                    paneCount,
                    pane);
                Vector3 panePosition = runsAlongX
                    ? new Vector3(offset, 0f, 0f)
                    : new Vector3(0f, 0f, offset);
                Vector3 paneSize = runsAlongX
                    ? new Vector3(paneLength, paneHeight, rowSize.z)
                    : new Vector3(rowSize.x, paneHeight, paneLength);
                CityWindowFamily family =
                    CityExteriorAppearance.ResolveWindowFamily(
                        lot,
                        citySeed,
                        floor,
                        pane,
                        paneCount,
                        side,
                        out uint paneHash);

                GameObject paneObject;
                if (family == CityWindowFamily.Off)
                {
                    paneObject = RuntimePrimitiveFactory.CreateBox(
                        $"Window {floor}-{pane}",
                        row,
                        panePosition,
                        paneSize,
                        CityExteriorAppearance.WindowOff,
                        false);
                    CityWindowAppearance.ApplyDarkPane(
                        paneObject.GetComponent<Renderer>(),
                        paneHash);
                }
                else
                {
                    paneObject =
                        RuntimePrimitiveFactory.CreateMaterialBox(
                            $"Window {floor}-{pane}",
                            row,
                            panePosition,
                            paneSize,
                            CityWindowAppearance.ResolveLitMaterial(
                                family),
                            false);
                    CityWindowAppearance.ApplyLitPane(
                        paneObject.GetComponent<Renderer>(),
                        paneHash);
                }
            }
        }

        private static void BuildBarFront(
            Transform parent,
            CityLayout layout,
            BuildingLot lot,
            RoadWalkableArea walkableArea,
            IList<BarEntrance> bars)
        {
            Vector3 direction = new Vector3(
                lot.FrontageDirection.x,
                0f,
                lot.FrontageDirection.y);
            CityBarFacadeWorldBuilder.BuildCity(parent, lot);

            CityEntranceForecourtPlan apron = CityStreetSurfacePlanner.CreateEntranceForecourt(
                layout, lot, BarEntranceGeometry.WalkwayWidth);
            BuildEntranceForecourt("Bar Entrance Walkway",parent,apron);
            walkableArea.Add(apron.Footprint);

            GameObject entranceObject = new GameObject("Interactive Bar Entrance");
            entranceObject.transform.SetParent(parent, false);
            entranceObject.transform.position =
                lot.DoorPosition + (direction * 0.72f) + (Vector3.up * 0.82f);
            SphereCollider trigger = entranceObject.AddComponent<SphereCollider>();
            trigger.isTrigger = true;
            trigger.radius = 0.78f;
            BarEntrance entrance = entranceObject.AddComponent<BarEntrance>();
            entrance.Forecourt = apron;
            entrance.Configure(
                lot.BarId,
                lot.SidewalkArrivalPosition +
                (Vector3.up *
                 (CityStreetSurfacePlanner.SidewalkTop +
                  PlayerFactory.GroundedRootOffset)));
            PlayerDoorActionTarget doorAction =
                entranceObject.AddComponent<PlayerDoorActionTarget>();
            Vector3 doorDock =
                lot.DoorPosition +
                direction * 0.72f;
            doorDock.y =
                apron.SampleTop(doorDock) +
                PlayerFactory.GroundedRootOffset;
            doorAction.Configure(
                PlayerDoorActionPlan.CreateStationary(
                    entranceObject.transform.position,
                    doorDock,
                    -direction));
            doorAction.BindTravel(DoorView.BarIn, lot.DoorPosition - direction * .08f);
            bars.Add(entrance);
        }

        private static void BuildSupermarketFront(
            Transform parent,
            CityLayout layout,
            BuildingLot lot,
            RoadWalkableArea walkableArea,
            ref SupermarketEntrance supermarket)
        {
            Vector3 direction = new Vector3(
                lot.FrontageDirection.x,
                0f,
                lot.FrontageDirection.y);
            CitySupermarketFacadeWorldBuilder.BuildCity(parent, lot);

            CityEntranceForecourtPlan apron = CityStreetSurfacePlanner.CreateEntranceForecourt(
                layout, lot, SupermarketEntranceGeometry.WalkwayWidth);
            BuildEntranceForecourt("Supermarket Entrance Walkway",parent,apron);
            walkableArea.Add(apron.Footprint);

            GameObject entranceObject = new GameObject(
                "Interactive Supermarket Entrance");
            entranceObject.transform.SetParent(parent, false);
            entranceObject.transform.position =
                lot.DoorPosition +
                direction * 0.82f +
                Vector3.up * 0.82f;
            SphereCollider trigger =
                entranceObject.AddComponent<SphereCollider>();
            trigger.isTrigger = true;
            trigger.radius =
                SupermarketEntranceGeometry.InteractionTriggerRadius;
            supermarket =
                entranceObject.AddComponent<SupermarketEntrance>();
            supermarket.Configure(
                lot.SidewalkArrivalPosition +
                Vector3.up *
                (CityStreetSurfacePlanner.SidewalkTop +
                 PlayerFactory.GroundedRootOffset));
            PlayerDoorActionTarget doorAction =
                entranceObject.AddComponent<PlayerDoorActionTarget>();
            Vector3 doorDock =
                lot.DoorPosition +
                direction * 0.82f;
            doorDock.y =
                apron.SampleTop(doorDock) +
                PlayerFactory.GroundedRootOffset;
            doorAction.Configure(
                PlayerDoorActionPlan.CreateStationary(
                    entranceObject.transform.position,
                    doorDock,
                    -direction),
                SupermarketEntranceGeometry
                    .DoorApproachVerticalTolerance);
            doorAction.BindTravel(DoorView.MarketIn, lot.DoorPosition - direction * .05f);
        }

        private static void BuildHomeFront(
            Transform parent,
            CityLayout layout,
            BuildingLot lot,
            PlayerHomeExteriorAssetRegistry exterior,
            Material emissiveMaterial,
            RoadWalkableArea walkableArea,
            ref HomeEntrance playerHome)
        {
            Vector3 direction = new Vector3(
                lot.FrontageDirection.x,
                0f,
                lot.FrontageDirection.y);
            Vector3 tangent =
                new Vector3(-direction.z, 0f, direction.x);
            bool frontageIsX =
                Mathf.Abs(direction.x) > 0.5f;
            CityEntranceForecourtPlan apron = null;
            if (!layout.HasSummitHome)
            {
                apron = CityStreetSurfacePlanner.CreateEntranceForecourt(layout, lot, PlayerHomeEntranceGeometry.WalkwayWidth);
                BuildEntranceForecourt("Home Entrance Walkway", parent, apron);
                walkableArea.Add(apron.Footprint);
            }
            float EntranceTop(Vector3 point)
            {
                if (apron != null) return apron.SampleTop(point);
                return layout.SummitHome.TrySampleApproach(new Vector2(point.x, point.z), out float top)
                    ? top : lot.DoorPosition.y;
            }

            Vector3 mailboxBase =
                lot.DoorPosition +
                (direction * 1.05f) +
                (tangent * 1.35f);
            if (apron == null || apron.IsGraded) mailboxBase.y = EntranceTop(mailboxBase);
            HomeMailbox.Create(parent, mailboxBase, -tangent);
            CityStaticCollisionBuilder.AddHomeMailboxCollider(parent, mailboxBase, -tangent);
            BuildHomeAnchor(
                parent,
                lot,
                exterior,
                direction,
                tangent,
                frontageIsX,
                emissiveMaterial);

            GameObject entranceObject =
                new GameObject("Interactive Home Entrance");
            entranceObject.transform.SetParent(parent, false);
            entranceObject.transform.position =
                lot.DoorPosition +
                (direction * 0.72f) +
                (Vector3.up * 0.82f);
            SphereCollider trigger =
                entranceObject.AddComponent<SphereCollider>();
            trigger.isTrigger = true;
            trigger.radius = 0.78f;
            playerHome =
                entranceObject.AddComponent<HomeEntrance>();
            playerHome.Configure(
                lot.SidewalkArrivalPosition +
                (Vector3.up *
                 ((layout.HasSummitHome ? 0f : CityStreetSurfacePlanner.SidewalkTop) +
                  PlayerFactory.GroundedRootOffset)));
            PlayerDoorActionTarget doorAction =
                entranceObject.AddComponent<PlayerDoorActionTarget>();
            Vector3 doorDock =
                lot.DoorPosition +
                direction * 0.72f;
            doorDock.y =
                EntranceTop(doorDock) +
                PlayerFactory.GroundedRootOffset;
            doorAction.Configure(
                PlayerDoorActionPlan.CreateStationary(
                    entranceObject.transform.position,
                    doorDock,
                    -direction));
            Vector3 sill = lot.DoorPosition - direction * .07f + tangent * .10f;
            doorAction.BindTravel(DoorView.StreetIn, sill);
            doorAction.Shot.MountGrip(parent, sill, Quaternion.LookRotation(direction));
        }

        /// <summary>The digit on the hero's lit house-number plaque.</summary>
        public const string HomeHouseNumber = "7";

        /// <summary>
        /// The landmarks that make the hero's building findable: a recessed
        /// entrance lamp with the lit blue house
        /// number beside the door for street level, and a rooftop
        /// antenna mast with a red beacon for anywhere in the city.
        /// Every glow rides the night registry, so it dims by day with
        /// the rest of the city's electricity.
        /// </summary>
        private static void BuildHomeAnchor(
            Transform parent,
            BuildingLot lot,
            PlayerHomeExteriorAssetRegistry exterior,
            Vector3 direction,
            Vector3 tangent,
            bool frontageIsX,
            Material emissiveMaterial)
        {
            if (!exterior.TryGetAnchor("entrance_lamp_ceiling", out Transform ceiling))
                throw new InvalidOperationException("The Home entry fixture needs its authored soffit anchor.");
            Transform fixture = CityCoveredPassageAssetProvider.Create("PassageLamp", parent,
                parent.InverseTransformPoint(ceiling.position), lot.FacadeRotation, new Vector3(.42f, .9f, .9f));
            foreach (Renderer part in fixture.GetComponentsInChildren<Renderer>())
            {
                if (!part.name.EndsWith("__Lens", StringComparison.Ordinal)) continue;
                part.name = "Home Entrance Lamp";
                CityNightGlowRegistry.Register(part, new Color(2.7f, 2.9f, 2.55f));
            }

            // The shared atmosphere binds a fixed source to this existing lens.
            Transform source = new GameObject(CityNightAtmosphere.IndustrialTaskLightPrefix + "HomeEntrance").transform;
            source.SetParent(parent, true);
            source.position = CityResidentialCourtyardAssetProvider.FindPart(fixture, "ANCHOR_LightSource").position;
            source.rotation = Quaternion.LookRotation(Vector3.down + direction * .28f, direction);

            // The Soviet enamel plaque: deep blue, lit from within.
            Vector3 plaqueCenter =
                lot.DoorPosition +
                (direction * 0.10f) +
                (tangent * 1.18f) +
                (Vector3.up * 2.32f);
            RuntimePrimitiveFactory.CreateBox(
                "Home Number Plaque",
                parent,
                plaqueCenter,
                frontageIsX
                    ? new Vector3(0.07f, 0.52f, 0.42f)
                    : new Vector3(0.42f, 0.52f, 0.07f),
                new Color(0.07f, 0.11f, 0.30f),
                false);
            Color digitColor = new Color(1.05f, 1.12f, 1.30f);
            IReadOnlyList<SignSegmentRect> digit =
                CitySignLettering.Layout(
                    HomeHouseNumber,
                    0.24f,
                    0.34f,
                    1f);
            for (int index = 0; index < digit.Count; index++)
            {
                SignSegmentRect segment = digit[index];
                GameObject stroke = RuntimePrimitiveFactory.CreateBox(
                    "Home Number Digit Segment",
                    parent,
                    plaqueCenter +
                    (direction * 0.045f) +
                    (tangent * segment.Center.x) +
                    (Vector3.up * segment.Center.y),
                    frontageIsX
                        ? new Vector3(
                            0.03f,
                            segment.Size.y,
                            segment.Size.x)
                        : new Vector3(
                            segment.Size.x,
                            segment.Size.y,
                            0.03f),
                    digitColor,
                    emissiveMaterial,
                    false);
                CityNightGlowRegistry.Register(
                    stroke.GetComponent<Renderer>(),
                    digitColor);
            }

            // The rooftop beacon: a thin antenna mast with a red
            // aircraft lamp, readable from any street in the city.
            Vector3 mastBase = lot.Center + new Vector3(
                lot.Size.x * 0.30f,
                lot.Height + 0.62f,
                -lot.Size.y * 0.22f);
            RuntimePrimitiveFactory.CreateCylinder(
                "Home Beacon Mast",
                parent,
                mastBase + (Vector3.up * 1.70f),
                new Vector3(0.08f, 1.70f, 0.08f),
                HomeDoor,
                false);
            RuntimePrimitiveFactory.CreateBox(
                "Home Beacon Crossarm",
                parent,
                mastBase + (Vector3.up * 2.42f),
                new Vector3(0.66f, 0.05f, 0.05f),
                HomeDoor,
                false);

            // Big and hot enough to survive the city fog from blocks
            // away — the one red point on the skyline is the hero's.
            Color beaconColor = new Color(2.30f, 0.26f, 0.18f);
            GameObject beacon = RuntimePrimitiveFactory.CreateBox(
                "Home Roof Beacon",
                parent,
                mastBase + (Vector3.up * 3.52f),
                new Vector3(0.30f, 0.30f, 0.30f),
                beaconColor,
                emissiveMaterial,
                false);
            CityNightGlowRegistry.Register(
                beacon.GetComponent<Renderer>(),
                beaconColor);
        }

        internal static void BuildHomeBalconyFacade(
            Transform parent,
            BuildingLot lot,
            Material emissiveMaterial)
        {
            if (parent == null)
            {
                throw new ArgumentNullException(nameof(parent));
            }

            PlayerHomeBalconyGeometry.GetFrontageDirection(lot);
            if (!PlayerHomeBalconyGeometry.SupportsThirdFloor(
                    lot.Height))
            {
                return;
            }

            CreateHomeBalconyBox(
                "Home Balcony Slab",
                parent,
                lot,
                new Vector3(
                    PlayerHomeBalconyGeometry.HomeFacadeX +
                    PlayerHomeBalconyGeometry.BalconyDepth * 0.5f,
                    -PlayerHomeBalconyGeometry
                        .BalconySlabThickness * 0.5f,
                    PlayerHomeBalconyGeometry.BalconyCenterZ),
                new Vector3(
                    PlayerHomeBalconyGeometry.BalconyDepth,
                    PlayerHomeBalconyGeometry
                        .BalconySlabThickness,
                    PlayerHomeBalconyGeometry.BalconyWidth),
                HomeBalconyConcrete);

            BuildHomeBalconyOpening(
                parent,
                lot,
                "Home Balcony Door",
                PlayerHomeBalconyGeometry
                    .DoorHeight * 0.5f,
                PlayerHomeBalconyGeometry.DoorCenterZ,
                PlayerHomeBalconyGeometry.DoorWidth,
                PlayerHomeBalconyGeometry.DoorHeight,
                HomeDoor,
                null);
            BuildHomeBalconyOpening(
                parent,
                lot,
                "Home Balcony Window",
                PlayerHomeBalconyGeometry.WindowCenterY,
                PlayerHomeBalconyGeometry.WindowCenterZ,
                PlayerHomeBalconyGeometry.WindowWidth,
                PlayerHomeBalconyGeometry.WindowHeight,
                CityExteriorAppearance.HomeWindow,
                emissiveMaterial);
            BuildHomeBalconyOpeningFrame(
                parent,
                lot,
                "Home Balcony Door",
                PlayerHomeBalconyGeometry
                    .DoorHeight * 0.5f,
                PlayerHomeBalconyGeometry.DoorCenterZ,
                PlayerHomeBalconyGeometry.DoorWidth,
                PlayerHomeBalconyGeometry.DoorHeight,
                false);
            BuildHomeBalconyOpeningFrame(
                parent,
                lot,
                "Home Balcony Window",
                PlayerHomeBalconyGeometry.WindowCenterY,
                PlayerHomeBalconyGeometry.WindowCenterZ,
                PlayerHomeBalconyGeometry.WindowWidth,
                PlayerHomeBalconyGeometry.WindowHeight,
                true);
            BuildHomeBalconyRails(parent, lot);
        }

        private static void BuildHomeBalconyOpening(
            Transform parent,
            BuildingLot lot,
            string name,
            float centerY,
            float centerZ,
            float width,
            float height,
            Color color,
            Material sharedMaterial)
        {
            CreateHomeBalconyBox(
                name,
                parent,
                lot,
                new Vector3(
                    PlayerHomeBalconyGeometry.HomeFacadeX +
                    0.035f,
                    centerY,
                    centerZ),
                new Vector3(0.07f, height, width),
                color,
                sharedMaterial);
        }

        private static void BuildHomeBalconyOpeningFrame(
            Transform parent,
            BuildingLot lot,
            string name,
            float centerY,
            float centerZ,
            float width,
            float height,
            bool includeSill)
        {
            const float frameWidth = 0.12f;
            const float normalOffset = 0.09f;
            for (int side = -1; side <= 1; side += 2)
            {
                CreateHomeBalconyBox(
                    name + " Frame",
                    parent,
                    lot,
                    new Vector3(
                        PlayerHomeBalconyGeometry.HomeFacadeX +
                        normalOffset,
                        centerY,
                        centerZ +
                        side *
                        (width + frameWidth) * 0.5f),
                    new Vector3(
                        0.12f,
                        height + frameWidth * 2f,
                        frameWidth),
                    HomeTrim);
            }

            Vector3 horizontalSize = new Vector3(
                0.12f,
                frameWidth,
                width + frameWidth * 2f);
            CreateHomeBalconyBox(
                name + " Header",
                parent,
                lot,
                new Vector3(
                    PlayerHomeBalconyGeometry.HomeFacadeX +
                    normalOffset,
                    centerY +
                    (height + frameWidth) * 0.5f,
                    centerZ),
                horizontalSize,
                HomeTrim);
            if (!includeSill)
            {
                return;
            }

            CreateHomeBalconyBox(
                name + " Sill",
                parent,
                lot,
                new Vector3(
                    PlayerHomeBalconyGeometry.HomeFacadeX +
                    normalOffset,
                    centerY -
                    (height + frameWidth) * 0.5f,
                    centerZ),
                horizontalSize,
                HomeTrim);
            CreateHomeBalconyBox(
                name + " Mullion",
                parent,
                lot,
                new Vector3(
                    PlayerHomeBalconyGeometry.HomeFacadeX +
                    normalOffset + 0.01f,
                    centerY,
                    centerZ),
                new Vector3(
                    0.13f,
                    height,
                    frameWidth * 0.72f),
                HomeTrim);
        }

        private static void BuildHomeBalconyRails(
            Transform parent,
            BuildingLot lot)
        {
            float depth = PlayerHomeBalconyGeometry.BalconyDepth;
            float width = PlayerHomeBalconyGeometry.BalconyWidth;
            float halfWidth = width * 0.5f;
            float thickness = PlayerHomeBalconyGeometry.RailingThickness;
            float height = PlayerHomeBalconyGeometry.RailingHeight;
            float outerX =
                PlayerHomeBalconyGeometry.HomeFacadeX +
                depth -
                thickness * 0.5f;
            float topY = height - thickness * 0.5f;

            CreateHomeBalconyBox(
                "Home Balcony Front Rail",
                parent,
                lot,
                new Vector3(
                    outerX,
                    topY,
                    PlayerHomeBalconyGeometry.BalconyCenterZ),
                new Vector3(thickness, thickness, width),
                HomeBalconyRail);
            for (int post = 0; post < 5; post++)
            {
                float z =
                    PlayerHomeBalconyGeometry.BalconyCenterZ -
                    halfWidth +
                    thickness * 0.5f +
                    post *
                    (width - thickness) * 0.25f;
                CreateHomeBalconyPost(
                    parent,
                    lot,
                    outerX,
                    z,
                    "Home Balcony Front Post");
            }

            for (int side = -1; side <= 1; side += 2)
            {
                float z =
                    PlayerHomeBalconyGeometry.BalconyCenterZ +
                    side *
                    (halfWidth - thickness * 0.5f);
                CreateHomeBalconyBox(
                    side < 0
                        ? "Home Balcony Side Rail Left"
                        : "Home Balcony Side Rail Right",
                    parent,
                    lot,
                    new Vector3(
                        PlayerHomeBalconyGeometry.HomeFacadeX +
                        depth * 0.5f,
                        topY,
                        z),
                    new Vector3(depth, thickness, thickness),
                    HomeBalconyRail);
                CreateHomeBalconyPost(
                    parent,
                    lot,
                    PlayerHomeBalconyGeometry.HomeFacadeX +
                    depth * 0.52f,
                    z,
                    "Home Balcony Side Post");
            }
        }

        private static void CreateHomeBalconyPost(
            Transform parent,
            BuildingLot lot,
            float localX,
            float localZ,
            string name)
        {
            float thickness = PlayerHomeBalconyGeometry.RailingThickness;
            float height = PlayerHomeBalconyGeometry.RailingHeight;
            CreateHomeBalconyBox(
                name,
                parent,
                lot,
                new Vector3(localX, height * 0.5f, localZ),
                new Vector3(thickness, height, thickness),
                HomeBalconyRail);
        }

        private static void CreateHomeBalconyBox(
            string name,
            Transform parent,
            BuildingLot lot,
            Vector3 localPosition,
            Vector3 localSize,
            Color color,
            Material sharedMaterial = null)
        {
            Vector3 direction =
                PlayerHomeBalconyGeometry.GetFrontageDirection(
                    lot);
            Vector3 worldSize = Mathf.Abs(direction.x) > 0.5f
                ? localSize
                : new Vector3(
                    localSize.z,
                    localSize.y,
                    localSize.x);
            Vector3 worldPosition =
                PlayerHomeBalconyGeometry.ToCityWorld(
                    lot,
                    localPosition);
            if (sharedMaterial != null)
            {
                GameObject glowBox = RuntimePrimitiveFactory.CreateBox(
                    name,
                    parent,
                    worldPosition,
                    worldSize,
                    color,
                    sharedMaterial,
                    false);

                // The only material passed here is the emissive one, on
                // the hero's own lit balcony window: it follows the
                // night clock like every other electric glow.
                CityNightGlowRegistry.Register(
                    glowBox.GetComponent<Renderer>(),
                    color);
                return;
            }

            RuntimePrimitiveFactory.CreateBox(
                name,
                parent,
                worldPosition,
                worldSize,
                color,
                false);
        }

        private static void BuildHomeDoorFrame(
            Transform parent,
            Vector3 doorPosition,
            Vector3 direction,
            Vector3 tangent)
        {
            bool frontageIsX =
                Mathf.Abs(direction.x) > 0.5f;
            Vector3 verticalSize = frontageIsX
                ? new Vector3(0.18f, 2.38f, 0.16f)
                : new Vector3(0.16f, 2.38f, 0.18f);
            Vector3 headerSize = frontageIsX
                ? new Vector3(0.18f, 0.20f, 1.85f)
                : new Vector3(1.85f, 0.20f, 0.18f);
            for (int side = -1; side <= 1; side += 2)
            {
                RuntimePrimitiveFactory.CreateBox(
                    "Home Door Frame",
                    parent,
                    doorPosition +
                    (direction * 0.10f) +
                    (tangent * side * 0.78f) +
                    (Vector3.up * 1.16f),
                    verticalSize,
                    HomeTrim,
                    false);
            }

            RuntimePrimitiveFactory.CreateBox(
                "Home Door Header",
                parent,
                doorPosition +
                (direction * 0.10f) +
                (Vector3.up * 2.32f),
                headerSize,
                HomeTrim,
                false);
            GameObject porchLight = RuntimePrimitiveFactory.CreateBox(
                "Home Porch Light",
                parent,
                doorPosition +
                (direction * 0.18f) +
                (tangent * 1.16f) +
                (Vector3.up * 2.18f),
                new Vector3(0.28f, 0.38f, 0.28f),
                CityExteriorAppearance.HomeWindow * 1.35f,
                CityNightResources.EmissiveMaterial,
                false);
            CityNightGlowRegistry.Register(
                porchLight.GetComponent<Renderer>(),
                CityExteriorAppearance.HomeWindow * 1.35f);
        }

        private static Rect RectFromCenter(Vector3 center, float width, float depth)
        {
            return Rect.MinMaxRect(
                center.x - (width * 0.5f),
                center.z - (depth * 0.5f),
                center.x + (width * 0.5f),
                center.z + (depth * 0.5f));
        }

        private static Vector3 ResolveFacadeDirection(BuildingLot lot)
        {
            return lot.HasRoadFrontage
                ? new Vector3(
                    lot.FrontageDirection.x,
                    0f,
                    lot.FrontageDirection.y)
                : Vector3.back;
        }

        private static void BuildOrientedSurfaceBoxesIfAny(
            string name,
            Transform parent,
            IReadOnlyList<RuntimeOrientedBox> boxes,
            Color color,
            bool collider,
            float? xzPlanarUvTileSize,
            Action<Renderer> applyAppearance,
            FootstepGroundKind footstep = FootstepGroundKind.None)
        {
            if (boxes.Count == 0)
            {
                return;
            }

            GameObject surface =
                RuntimePrimitiveFactory.CreateCombinedOrientedBoxes(
                    name,
                    parent,
                    boxes,
                    color,
                    collider,
                    xzPlanarUvTileSize,
                    keepReadable: true);
            applyAppearance?.Invoke(surface.GetComponent<Renderer>());
            if (footstep != FootstepGroundKind.None)
            {
                FootstepGround.Stamp(surface, footstep);
            }
            CityGroundSurfaceSystem.Register(surface,
                footstep == FootstepGroundKind.Stone ? 30 : footstep == FootstepGroundKind.None ? 100 : 20,
                paint: footstep == FootstepGroundKind.None);
        }

        private static void BuildStreetRibbonMeshes(string name, Transform parent, CityLayout layout,
            IReadOnlyList<CityStreetRibbonDescriptor> ribbons, Color color, bool collision,
            float tileSize, Action<Renderer> applyAppearance, FootstepGroundKind footstep,
            bool roadCoordinates)
        {
            if (ribbons.Count == 0) return;
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            var uvs = new List<Vector2>();
            var coordinates = new List<Vector4>();
            foreach (CityStreetRibbonDescriptor ribbon in ribbons)
            {
                CityRoadPath path = layout.RoadGeometry.Get(ribbon.Edge);
                var boundaryCounts = new Dictionary<(Vector2, Vector2), int>();
                foreach (Vector2[] polygon in ribbon.Polygons)
                    for (int i = 0; i < polygon.Length; i++)
                    {
                        var key = RibbonEdgeKey(polygon[i], polygon[(i + 1) % polygon.Length]);
                        boundaryCounts.TryGetValue(key, out int count); boundaryCounts[key] = count + 1;
                    }
                foreach (Vector2[] polygon in ribbon.Polygons)
                {
                    var top = new Vector3[polygon.Length];
                    var bottom = new Vector3[polygon.Length];
                    for (int i = 0; i < polygon.Length; i++)
                    {
                        CityRoadProjection projection = path.Project(polygon[i]);
                        float height = (ribbon.FlatNode.HasValue ? layout.ElevationPlan.GetNodeElevation(ribbon.FlatNode.Value) :
                            layout.ElevationPlan.SampleRoadDatum(ribbon.Edge,
                                projection.DistanceAlong / path.Length)) + ribbon.TopOffset;
                        top[i] = new Vector3(polygon[i].x, height, polygon[i].y);
                        bottom[i] = top[i] - Vector3.up * ribbon.Thickness;
                    }
                    AppendRibbonFace(top, true, path, layout.RoadWidth, tileSize,
                        vertices, triangles, uvs, coordinates);
                    AppendRibbonFace(bottom, false, path, layout.RoadWidth, tileSize,
                        vertices, triangles, uvs, coordinates);
                    for (int i = 0; i < polygon.Length; i++)
                    {
                        int next = (i + 1) % polygon.Length;
                        if (boundaryCounts[RibbonEdgeKey(polygon[i], polygon[next])] != 1) continue;
                        AppendRibbonFace(new[] { top[i], top[next], bottom[next], bottom[i] }, false,
                            path, layout.RoadWidth, tileSize, vertices, triangles, uvs, coordinates);
                    }
                }
            }
            var mesh = new Mesh { name = name + " Ribbon Mesh" };
            if (vertices.Count > ushort.MaxValue) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(vertices); mesh.SetUVs(0, uvs); mesh.SetTriangles(triangles, 0);
            if (roadCoordinates) mesh.SetUVs(GroundSurfaceCoordinates.Channel, coordinates);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            var result = new GameObject(name);
            result.transform.SetParent(parent, false);
            result.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer renderer = result.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = RuntimePrimitiveFactory.DefaultMaterial;
            RuntimePrimitiveFactory.SetColor(renderer, color);
            applyAppearance(renderer);
            if (roadCoordinates) GroundSurfaceCoordinates.Enable(renderer);
            if (collision) result.AddComponent<MeshCollider>().sharedMesh = mesh;
            if (footstep != FootstepGroundKind.None) FootstepGround.Stamp(result, footstep);
            CityGroundSurfaceSystem.Register(result, footstep == FootstepGroundKind.Stone ? 30 :
                footstep == FootstepGroundKind.None ? 100 : 20, paint: footstep == FootstepGroundKind.None);
            result.AddComponent<RuntimeGeneratedMeshOwner>().Initialize(mesh);
            mesh.UploadMeshData(false);
        }

        private static (Vector2, Vector2) RibbonEdgeKey(Vector2 first, Vector2 second) =>
            first.x < second.x || (first.x == second.x && first.y < second.y)
                ? (first, second) : (second, first);

        private static void AppendRibbonFace(IReadOnlyList<Vector3> face, bool reverse,
            CityRoadPath path, float roadWidth, float tileSize,
            List<Vector3> vertices, List<int> triangles, List<Vector2> uvs, List<Vector4> coordinates)
        {
            int start = vertices.Count;
            float seed = GroundSurfaceCoordinates.Seed(new Vector3(path.Vertices[0].x, 0f, path.Vertices[0].y));
            foreach (Vector3 vertex in face)
            {
                vertices.Add(vertex); uvs.Add(new Vector2(vertex.x, vertex.z) / tileSize);
                CityRoadProjection projection = path.Project(new Vector2(vertex.x, vertex.z));
                coordinates.Add(new Vector4(projection.SignedLateral, projection.DistanceAlong,
                    roadWidth * .5f - CityStreetSurfacePlanner.SidewalkWidth, seed));
            }
            for (int i = 1; i < face.Count - 1; i++)
            {
                triangles.Add(start);
                triangles.Add(start + (reverse ? i + 1 : i));
                triangles.Add(start + (reverse ? i : i + 1));
            }
        }

        private static void BuildRoadSurfaceBoxesIfAny(
            string name,
            Transform parent,
            IReadOnlyList<Bounds> boxes,
            bool collider)
        {
            if (boxes.Count == 0)
            {
                return;
            }

            GameObject surface =
                RuntimePrimitiveFactory.CreateCombinedBoxes(
                    name,
                    parent,
                    boxes,
                    CityExteriorAppearance.Asphalt,
                    collider,
                    CityExteriorAppearance.RoadTextureTileSize, keepReadable: true);
            CityExteriorAppearance.ApplyRoadSurface(
                surface.GetComponent<Renderer>());
            FootstepGround.Stamp(surface, FootstepGroundKind.Concrete);
            CityGroundSurfaceSystem.Register(surface, 20);
        }

        private static void BuildSidewalkSurfaceBoxesIfAny(
            string name,
            Transform parent,
            IReadOnlyList<Bounds> boxes,
            bool collider)
        {
            if (boxes.Count == 0)
            {
                return;
            }

            GameObject surface =
                RuntimePrimitiveFactory.CreateCombinedBoxes(
                    name,
                    parent,
                    boxes,
                    Color.white,
                    collider,
                    CityExteriorAppearance.SidewalkTextureTileSize, keepReadable: true);
            CityExteriorAppearance.ApplySidewalkSurface(
                surface.GetComponent<Renderer>());
            FootstepGround.Stamp(surface, FootstepGroundKind.Stone);
            CityGroundSurfaceSystem.Register(surface, 30);
        }

        private static void BuildRoadMarkingBoxesIfAny(
            string name,
            Transform parent,
            IReadOnlyList<Bounds> boxes)
        {
            if (boxes.Count == 0)
            {
                return;
            }

            GameObject markings =
                RuntimePrimitiveFactory.CreateCombinedBoxes(
                    name,
                    parent,
                    boxes,
                    Color.white,
                    false,
                    CityExteriorAppearance.RoadMarkingTextureTileSize, keepReadable: true);
            CityExteriorAppearance.ApplyRoadMarkingSurface(
                markings.GetComponent<Renderer>());
            CityGroundSurfaceSystem.Register(markings, 100, paint: true);
        }

        private static void BuildEntranceForecourt(string name,Transform parent,CityEntranceForecourtPlan plan)
        {
            if(plan.IsGraded)CityEntranceForecourtWorldBuilder.Build(name,parent,plan);
            else BuildSidewalkBox(name,parent,plan.Bounds);
        }

        private static void BuildSidewalkBox(
            string name,
            Transform parent,
            Bounds bounds)
        {
            var boxes = new[] { bounds };
            BuildSidewalkSurfaceBoxesIfAny(
                name,
                parent,
                boxes,
                true);
        }

        /// <summary>
        /// One batched group of upright park objects - trunks, canopies,
        /// bench timbers, hedge runs - textured from the park's own
        /// packaged sheets. The mesh is unwrapped per face at the
        /// recipe's metre pitch, so a long hedge shows leaves along its
        /// whole length instead of one line of the sheet stretched flat.
        /// </summary>
        private static void BuildParkSurfaceBoxesIfAny(
            string name,
            Transform parent,
            IReadOnlyList<Bounds> boxes,
            CityParkSurfaceKind kind,
            Color color)
        {
            if (boxes.Count == 0)
            {
                return;
            }

            GameObject group = RuntimePrimitiveFactory.CreateCombinedBoxes(
                name,
                parent,
                boxes,
                color,
                false,
                CityParkSurfaceAppearance.GetRecipe(kind).MetersPerTile,
                CityParkSurfaceAppearance.GetUvMode(kind));
            CityParkSurfaceAppearance.ApplyCombined(
                group.GetComponent<Renderer>(),
                kind,
                color);
        }

        private static void BuildParkSurfaceMeshesIfAny(
            string name,
            Transform parent,
            IReadOnlyList<RuntimeMeshPlacement> placements,
            CityParkSurfaceKind kind,
            Color color)
        {
            if (placements.Count == 0)
            {
                return;
            }

            GameObject group = RuntimePrimitiveFactory.CreateCombinedMeshes(
                name,
                parent,
                placements,
                color,
                false,
                CityParkSurfaceAppearance.GetRecipe(kind).MetersPerTile,
                CityParkSurfaceAppearance.GetUvMode(kind));
            CityParkSurfaceAppearance.ApplyCombined(
                group.GetComponent<Renderer>(),
                kind,
                color);
        }

        private static void BuildParkSurfaceOrientedBoxesIfAny(
            string name,
            Transform parent,
            IReadOnlyList<RuntimeOrientedBox> boxes,
            CityParkSurfaceKind kind,
            Color color)
        {
            if (boxes.Count == 0)
            {
                return;
            }

            GameObject group =
                RuntimePrimitiveFactory.CreateCombinedOrientedBoxes(
                    name,
                    parent,
                    boxes,
                    color,
                    false,
                    CityParkSurfaceAppearance
                        .GetRecipe(kind)
                        .MetersPerTile,
                    CityParkSurfaceAppearance.GetUvMode(kind));
            CityParkSurfaceAppearance.ApplyCombined(
                group.GetComponent<Renderer>(),
                kind,
                color);
        }

        private static void BuildCombinedBoxesIfAny(
            string name,
            Transform parent,
            IReadOnlyList<Bounds> boxes,
            Color color,
            bool collider = false)
        {
            if (boxes.Count == 0)
            {
                return;
            }

            RuntimePrimitiveFactory.CreateCombinedBoxes(
                name,
                parent,
                boxes,
                color,
                collider);
        }

        private readonly struct WorldChunkKey
        {
            public WorldChunkKey(int x, int z)
            {
                X = x;
                Z = z;
            }

            public int X { get; }
            public int Z { get; }

            public static WorldChunkKey FromPosition(Vector3 position)
            {
                return new WorldChunkKey(
                    Mathf.FloorToInt(position.x / WorldChunkSize),
                    Mathf.FloorToInt(position.z / WorldChunkSize));
            }

            public static int Compare(
                WorldChunkKey left,
                WorldChunkKey right)
            {
                int zComparison = left.Z.CompareTo(right.Z);
                return zComparison != 0
                    ? zComparison
                    : left.X.CompareTo(right.X);
            }
        }

        private sealed class RoadChunkGeometry
        {
            public readonly List<Bounds> Streets = new List<Bounds>();
            public readonly List<Bounds> ParkPaths = new List<Bounds>();
            public readonly List<Bounds> Sidewalks = new List<Bounds>();
            public readonly List<Bounds> CenterMarkings =
                new List<Bounds>();
            public readonly List<Bounds> CrosswalkMarkings =
                new List<Bounds>();
        }
    }

    /// <summary>
    /// The plans the world builder draws before its first yield, kept per
    /// layout so a second entry into the same city reads them instead of
    /// planning them again. Every member is a pure function of the layout
    /// (the decoration and the litter also of the night plan) and is read,
    /// never written, by the builders and the world result.
    ///
    /// Not here on purpose: the walkable area, which the church, the port
    /// and the cannery extend while building; the cemetery, which reads the
    /// session's excavations; and everything planned after the first
    /// yield, which is not the cost this memo exists for.
    /// </summary>
    internal sealed class CityWorldPlans
    {
        private static ConditionalWeakTable<CityLayout, CityWorldPlans> plans =
            new ConditionalWeakTable<CityLayout, CityWorldPlans>();

        private CityNightFixturePlan decorationNightPlan;
        private CityDecorationPlan decoration;
        private bool bakedDecoration;
        private CityDecorationPlan litterDecoration;
        private CityLitterPlan litter;

        private CityWorldPlans(CityLayout layout)
        {
            // The same order the builder used to plan in. None of these
            // reads another's output except where it is passed in, so the
            // order changes no value; it is kept so a profile still reads
            // the same way.
            Layout = layout;
            ArchShelter = CityArchShelterPlanner.Create(layout);
            Fair = CityFairPlanner.Create(layout);
            Fence = RoadFencePlanner.CreatePlan(layout);
            MountainBoundary = CityMountainBoundaryPlanner.Create(layout);
            Church = CityChurchPlanner.Create(layout);
            ChurchCemeteryPassage =
                CityChurchCemeteryPassagePlanner.Create(
                    layout,
                    Church);
            ChurchCourtyard =
                CityChurchCourtyardPlanner.Create(
                    layout,
                    Church,
                    ChurchCemeteryPassage);
            FringeYard = CitySharedDressing.YardsFor(layout, MountainBoundary);
            Infrastructure = CityCoastalInfrastructurePlan.Create(layout, FringeYard);
            Seacoast = CitySeacoastPlanner.Create(layout);
            EastExit = CityEastExitPlanner.Create(layout);
            Laundry = CityLaundryPlan.ForLayout(layout);
            DogPark = CityDogParkPlan.ForLayout(layout);
            // Court and infill allocation finish before entrance routes reserve
            // the final paving; terrain-time reservations remain upstream-only.
            CityBuildingEntrancePlan.ForLayout(layout);
        }

        internal CityLayout Layout { get; }
        internal CityArchShelterPlan ArchShelter { get; }
        internal CityFairPlan Fair { get; }
        internal RoadFencePlan Fence { get; }
        internal CityMountainBoundaryPlan MountainBoundary { get; }
        internal CityChurchPlan Church { get; }
        internal CityChurchCemeteryPassagePlan ChurchCemeteryPassage { get; }
        internal CityChurchCourtyardPlan ChurchCourtyard { get; }
        internal CityFringeYardPlan FringeYard { get; }
        internal CityCoastalInfrastructurePlan Infrastructure { get; }
        internal CitySeacoastPlan Seacoast { get; }
        internal CityEastExitPlan EastExit { get; }
        internal CityLaundryPlan Laundry { get; }
        internal CityDogParkPlan DogPark { get; }

        internal static bool IsMemoised(CityLayout layout)
        {
            return plans.TryGetValue(layout, out _);
        }

        internal static CityWorldPlans GetOrCreate(CityLayout layout)
        {
            if (layout == null)
            {
                throw new ArgumentNullException(nameof(layout));
            }

            return plans.GetValue(layout, value => new CityWorldPlans(value));
        }

        /// <summary>
        /// The decoration plan is the one member with a second input. A
        /// caller that brings its own night plan instance gets decorations
        /// planned against that instance, so the fixtures the dressing
        /// avoids are the ones that will actually stand there.
        /// </summary>
        internal CityDecorationPlan GetDecoration(
            CityNightFixturePlan nightPlan, RoadWalkableArea walk = null)
        {
            if (nightPlan == null)
            {
                throw new ArgumentNullException(nameof(nightPlan));
            }

            if (!ReferenceEquals(decorationNightPlan, nightPlan))
            {
                if (walk == null && CitySectorArchive.CanRead(Layout) && CityLayoutCache.IsCanonicalNightPlan(Layout, nightPlan))
                {
                    decoration = CitySectorFixtures.ReadFurniture(Layout.Seed);
                    bakedDecoration = true;
                    decorationNightPlan = nightPlan;
                    return decoration;
                }
                var provisional = CityKioskSites.ForLayout(Layout).ReserveCourtFurniture(Layout,
                    CityDecorationPlanner.CreatePlan(Layout, Fence, nightPlan));
                var surveyed = CityStreetUtilitySites.Survey(Layout, provisional,
                    walk ?? RoadWalkableArea.ForDistrict(Layout, MountainBoundary), nightPlan);
                if (DistrictParkingPlan.ForLayout(Layout).Count != 0)
                {
                    var clear = new List<CityDecorationDescriptor>(surveyed.Count);
                    foreach (var item in surveyed.Descriptors)
                    {
                        bool groundFurniture = item.AnchorKind == CityDecorationAnchorKind.Roadside ||
                            item.AnchorKind == CityDecorationAnchorKind.BuildingFrontage;
                        if (!groundFurniture || !DistrictParkingPlan.Reserves(Layout, item.Position, .8f))
                            clear.Add(item);
                    }
                    surveyed = new CityDecorationPlan(surveyed.Seed, clear);
                }
                decoration = surveyed;
                bakedDecoration = false;
                decorationNightPlan = nightPlan;
            }

            return decoration;
        }

        /// <summary>
        /// The city-wide litter keeps off the decoration it was planned
        /// against, so it follows the decoration instance the same way the
        /// decoration follows its night plan. The catalog it reads is a
        /// cached asset; the prime warms it before leaving the main thread.
        /// </summary>
        internal CityLitterPlan GetLitter(CityNightFixturePlan nightPlan)
        {
            CityDecorationPlan current = GetDecoration(nightPlan);
            if (!ReferenceEquals(litterDecoration, current))
            {
                litter = bakedDecoration ? CitySharedDressing.ReadLitter() :
                    CityLitterPlanner.Create(Layout, nightPlan, Fence, current, Seacoast, ArchShelter, CityLitterCatalog.Load());
                litterDecoration = current;
            }

            return litter;
        }

        internal static void Reset()
        {
            plans = new ConditionalWeakTable<CityLayout, CityWorldPlans>();
        }
    }
}
