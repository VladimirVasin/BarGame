using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace BarPromenade
{
    public static partial class CityWorldBuilder
    {
        private static IEnumerator BuildRidgeSteps(Transform parent, CityLayout layout,
            CityDistrictStreamingPlan partition, Action<CityWorldResult> completed, CityBankStreaming banks,
            Camera streamingView)
        {
            var root = new GameObject("Generated Ridge").transform;
            root.SetParent(parent, false);
            CityGroundSurfaceSystem ground = CityGroundSurfaceSystem.Begin(root, talusLayout: layout);
            ground.ReadSectorIndex(banks);
            var streets = CityStreetSurfacePlanner.Create(layout);
            yield return RuntimeComposition.Range(CityStreetSurfaceWorldBuilder.BuildSteps(
                "Ridge Street Surface", root, layout, streets,
                include: partition.IncludeRidgeStreet, incremental: true), .10f, .22f);
            // These stripes already follow the measured asphalt. Keep them with the Ridge
            // road even when its surface comes from a previously baked sector mesh.
            CityStreetSurfaceWorldBuilder.BuildPaint("Ridge Bus Stop Crossings", root,
                new List<RuntimeOrientedBox>(RidgeStopPaint(streets)), projectOntoGround: false);
            CityStreetSurfaceWorldBuilder.BuildPaint("Pawnshop Pedestrian Crossings", root,
                CityPawnshopCrosswalkPlan.ForLayout(layout).Markings);
            yield return new CompositionStep("ridge_streets", .22f);

            CityMountainBoundaryPlan mountain = CityMountainBoundaryPlanner.Create(layout);
            GameObject mountainRoot = null;
            foreach (var step in CityMountainBoundaryWorldBuilder.BuildSteps(
                root, layout, mountain, partition, true, banks, value => mountainRoot = value))
                yield return step;
            yield return new CompositionStep("ridge_boundary", .27f);
            RoadWalkableArea walkable = RoadWalkableArea.ForDistrict(layout, mountain);
            HomeEntrance home = null;
            yield return BuildRidgeGroundAndHomes(root, layout, walkable, value => home = value, true, banks);
            yield return new CompositionStep("ridge_terrain_and_homes", .57f);

            var shelters = new List<Collider>();
            var railRests = new List<CityRailRestSpot>();
            yield return BuildRidgeDressingSteps(root, layout, shelters, railRests, banks);
            foreach (var kiosk in CityKioskSites.ForLayout(layout).Sites)
                if (kiosk.IsRidge)
                {
                    Transform owner = banks?.GeometryParent(root, kiosk.ReservedBounds) ?? root;
                    RidgeKioskWorld.Build(owner, kiosk, true, out var kioskShelters);
                    shelters.AddRange(kioskShelters);
                }
            yield return new CompositionStep("ridge_shops", .76f);
            CityCoastalInfrastructureWorldBuilder.Build(root, CityCoastalInfrastructurePlan.ForLayout(layout), partition.IsRidge);
            yield return new CompositionStep("ridge_coast", .79f);
            CityWaterNetworkWorld.Build(root, CityWaterNetwork.ForLayout(layout), partition.IsRidge);
            yield return new CompositionStep("ridge_water", .81f);
            CityBalconyWashWorld.Build(root, CityBalconyWashPlan.ForLayout(layout), include: partition.IsRidge);
            CityResidentialEntranceLighting.Build(root);
            yield return new CompositionStep("ridge_entrances", .84f);
            var vegetation = CityRidgeVegetationPlan.ForLayout(layout);
            if (banks == null)
                vegetation.Build(root);
            else
                foreach (var plant in vegetation.Plants) banks.AddPlant(root, plant);
            walkable.ExcludePolygons(vegetation.Trunks);
            yield return new CompositionStep("ridge_dressing", .88f);

            ground.SetGrassContext(layout);
            yield return ground.FinalizeSurfaceSteps(true, banks, streamingView);
            yield return new CompositionStep("ridge_surface", .99f);
            ground.BuildSoilTreesAndLeaves(lower: false, ridge: true);
            completed(new CityWorldResult(root.gameObject, home, walkable, shelters, layout, mountain, mountainRoot, railRests));
            yield return new CompositionStep("ridge_complete", 1f);
        }

        private static IEnumerator BuildRidgeGroundAndHomes(Transform parent, CityLayout layout,
            RoadWalkableArea walkable, Action<HomeEntrance> completed, bool incremental, CityBankStreaming banks = null)
        {
            var quarter = CityHillsideMeshPair.Read(layout, CityHillsideQuarterGround.GroundFile);
            yield return CityHillsideNeighborhoodWorld.BuildSteps(parent, layout, incremental, banks);
            HomeEntrance home = null;
            if (layout.HasSummitHome)
            {
                var bars = new List<BarEntrance>();
                SupermarketEntrance supermarket = null;
                Transform owner = banks?.GeometryParent(parent, layout.PlayerHome.WorldBounds) ?? parent;
                BuildBuilding(owner, layout, layout.PlayerHome, layout.Seed, CityNightResources.EmissiveMaterial,
                    walkable, bars, ref home, ref supermarket);
            }
            if (incremental) yield return new CompositionStep("ridge_home", .50f);
            if (quarter != null) yield return quarter;
            CityHillsideQuarterGround.Build(parent, layout, baked: quarter?.GetAwaiter().GetResult());
            completed(home);
        }
    }
}
