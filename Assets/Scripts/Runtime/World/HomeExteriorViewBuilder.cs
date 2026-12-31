using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace BarPromenade
{
    /// <summary>
    /// Rebuilds a bounded, collider-free view of the player's real seeded
    /// street in Home coordinates. It deliberately creates no city gameplay
    /// root, player, camera, entrance or realtime street-light pool.
    /// </summary>
    public static class HomeExteriorViewBuilder
    {
        public const float ExteriorMinimumX =
            PlayerHomeBalconyGeometry.HomeFacadeX +
            PlayerHomeBalconyGeometry.WallThickness *
            0.5f +
            0.01f;
        // Scenery surrounds the house; the facade plane above still owns
        // indoor rain protection, the stop and live pedestrian eligibility.
        public const float ContextMinimumX = PlayerHomeBalconyGeometry.HomeFacadeX -
            HomeExteriorContextPlanner.ViewRadius;
        private const float StreetLampExteriorClearance =
            0.90f;
        private const float TrafficSignalExteriorClearance =
            0.65f;

        private static readonly Color TerminalHaze =
            new Color(0.050f, 0.073f, 0.071f);
        private static readonly Color TerminalHazeSide =
            new Color(0.042f, 0.061f, 0.060f);

        public static Transform Build(
            Transform parent,
            HomeBalconyLayoutPlan balcony,
            HomeExteriorContextPlan context)
        {
            return Build(
                parent,
                balcony,
                context,
                out _);
        }

        public static Transform Build(
            Transform parent,
            HomeBalconyLayoutPlan balcony,
            HomeExteriorContextPlan context,
            out CityNightWorldResult night)
        {
            Transform result = null;
            CityNightWorldResult lights = null;
            RuntimeComposition.RunSynchronously(BuildSteps(parent, balcony, context, false,
                (view, fixtures) => { result = view; lights = fixtures; }));
            night = lights;
            return result;
        }

        internal static System.Collections.IEnumerator BuildSteps(Transform parent,
            HomeBalconyLayoutPlan balcony, HomeExteriorContextPlan context, bool background,
            Action<Transform, CityNightWorldResult> ready)
        {
            if (parent == null)
            {
                throw new ArgumentNullException(nameof(parent));
            }

            if (balcony == null)
            {
                throw new ArgumentNullException(nameof(balcony));
            }

            if (context == null)
            {
                throw new ArgumentNullException(nameof(context));
            }

            Transform root =
                new GameObject("Home Exterior View").transform;
            root.SetParent(parent, false);
            CityGroundSurfaceSystem ground = CityGroundSurfaceSystem.Begin(root, collision: false);

            BuildTerminalEnvironment(root, balcony, context);
            BuildRoads(root, context);
            yield return new CompositionStep("street", .52f);
            yield return BuildBuildings(root, context);
            if (context.Layout.HasSummitHome)
                yield return BuildSummitNeighborhood(root, context, ground);
            BuildKiosks(root, context);
            CityDistrictPointOfInterestWorldBuilder
                .BuildHomeExterior(root, context);
            CityDecorationWorldBuilder.BuildHomeExterior(
                root,
                context,
                context.NearbyDecorations);
            yield return new CompositionStep("decoration", .58f);
            CityCoastalInfrastructureWorldBuilder.BuildHomeExterior(root, context);
            CityWaterNetworkWorld.Build(root, CityWaterNetwork.ForLayout(context.Layout), home: context);
            CityLaundryWorldBuilder.BuildHomeExterior(root, context);
            CityBalconyWashWorld.Build(root, CityBalconyWashPlan.ForLayout(context.Layout), context.PlayerHome);
            CityResidentialCourtyardPlan courtyards = CityResidentialCourtyardPlan.ForLayout(context.Layout);
            CityResidentialCourtyardWorldBuilder.BuildHomeExterior(root, courtyards, context);
            CityResidentialEntranceLighting.Build(root);
            var poles = BuildHomeBusStop(root, context);
            yield return new CompositionStep("courtyard", .62f);
            var night = BuildNightFixtures(root, context);
            night.BusStopPoles = poles;
            ground.SetBuildingPerimeters(CityBuildingPerimeterPlan.ForLayout(context.Layout), context);
            ground.SetResidentialCourtyards(courtyards, context);
            CityPlaygroundLandscapePlan playgrounds = CityPlaygroundLandscapePlan.Create(
                context.Layout, courtyards, context.NearbyDecorations);
            ground.SetPlaygroundLandscape(playgrounds);
            foreach (CityPlaygroundLandscapePlan.Site site in playgrounds.Sites)
                CityPlaygroundSwingBuilder.BuildBalanceStation(root, site.Balance, context);
            ground.SetGrassContext(context.Layout, home: context);
            yield return ground.FinalizeSurfaceSteps(background);
            yield return ground.BuildSoilTreesAndLeavesSteps(lower: !context.Layout.HasSummitHome,
                ridge: context.Layout.HasSummitHome);
            // The retained exterior is presentation only. Shared fixture
            // builders and imported kits may carry collision components;
            // this owner keeps the entire view passive.
            foreach (Collider collider in root.GetComponentsInChildren<Collider>(true))
                collider.enabled = false;
            ready(root, night);
        }

        private static System.Collections.IEnumerator BuildSummitNeighborhood(Transform parent,
            HomeExteriorContextPlan context, CityGroundSurfaceSystem ground)
        {
            // The same terrain cuts, stairs and domestic frontages seen outside the
            // apartment. Assemble in the city's frame, then place under the balcony.
            var frame = new GameObject("Summit street from home").transform;
            // Staging can cross rendered frames. Keep the frame owned by the
            // hidden destination even before its final city-to-room transform.
            if (!parent.gameObject.activeInHierarchy) frame.SetParent(parent.parent, false);
            var home = context.PlayerHome;
            float radius = HomeExteriorContextPlanner.ViewRadius;
            var window = new Rect(home.DoorPosition.x - radius, home.DoorPosition.z - radius, radius * 2f, radius * 2f);
            CityHillsideQuarterGround.Build(frame, context.Layout, window);
            yield return new CompositionStep("hillside", .53f);
            foreach (var grid in CityHillsideGroundGrid.ForSurface(context.Layout))
                if (window.Overlaps(CityHillsideNeighborhoodPlan.TerrainBounds(grid.Road)))
                    CityHillsideNeighborhoodWorld.BuildGround(frame, grid, window);
            var district = CityHillsideNeighborhoodPlan.ForLayout(context.Layout);
            var paving = Resources.Load<GameObject>(CityTerracePilotWorld.ResourceFolder + "TerraceCourt");
            foreach (var house in district.AllBuildings)
            {
                if (!window.Overlaps(house.FoundationBounds) && !window.Overlaps(house.ApproachBounds)) continue;
                if (!house.Lot.IsPlayerHome)
                    CityHillsideNeighborhoodWorld.BuildHouse(frame, context.Layout, house);
                if (district.SharedCourtBuildings.Contains(house))
                    CityHillsideHousePresentation.BuildApron(frame, paving, house);
                yield return new CompositionStep("frontage", .54f);
            }
            CityTerracePilotWorld.BuildHillsideShortcuts(frame, CityHillsideAccessPlan.ForLayout(context.Layout), window);
            RidgeRavineWorld.Build(frame, context.Layout, window: window);
            yield return new CompositionStep("ravine", .55f);
            CityHillsideSiteDetails.Build(frame, context.Layout, window);
            CityRidgeVegetationPlan.ForLayout(context.Layout).Build(frame, window);
            CityHillsideFurnitureWorld.Build(frame, context.Layout, window);
            if (RidgeCellarPlan.ForLayout(context.Layout) is { } cellars && window.Overlaps(cellars.Bounds))
                RidgeCellarWorld.Build(frame, context.Layout, cellars, false);
            if (RidgeGaragePlan.ForLayout(context.Layout) is { } garages && window.Overlaps(garages.Bounds))
                RidgeGarageWorld.Build(frame, garages, false);
            if (RidgeMotelPlan.ForLayout(context.Layout) is { } motel && window.Overlaps(motel.Court))
                RidgeMotelWorld.Build(frame, motel);
            CityPigeonLoftWorld.Build(frame, context.Layout, false, window);
            if (CityPawnshopPlan.TryCreate(context.Layout, out var pawnshop) && window.Overlaps(pawnshop.Bounds))
                CityPawnshopWorld.Build(frame, pawnshop, false);
            yield return new CompositionStep("ridge", .56f);
            HomeSummitOutlook.Build(frame, context, window);
            CityWatchKit.BuildOutlook(frame, context.Layout, window);
            frame.SetParent(parent, false);
            frame.localPosition = PlayerHomeBalconyGeometry.ToHomeLocal(home, Vector3.zero);
            frame.localRotation = Quaternion.LookRotation(PlayerHomeBalconyGeometry.ToHomeLocalDirection(home, Vector3.forward));
            ground.RegisterGrassScenery(frame);
        }

        private static void BuildKiosks(Transform parent, HomeExteriorContextPlan context)
        {
            float radius = HomeExteriorContextPlanner.ViewRadius;
            Vector3 home = context.PlayerHome.DoorPosition;
            var window = new Rect(home.x - radius, home.z - radius, radius * 2f, radius * 2f);
            Transform frame = null;
            foreach (CityKioskSitePlan site in CityKioskSites.ForLayout(context.Layout).Sites)
            {
                if (!window.Overlaps(site.ReservedBounds)) continue;
                if (frame == null) frame = new GameObject("Street kiosks from home").transform;
                RidgeKioskWorld.Build(frame, site, false);
            }
            if (RidgeParkingPlan.ForLayout(context.Layout) is { } parking && window.Overlaps(parking.Bounds))
            {
                if (frame == null) frame = new GameObject("Street kiosks from home").transform;
                RidgeParkingWorld.Build(frame, context.Layout, false);
            }
            if (frame == null) return;
            frame.SetParent(parent, false);
            frame.localPosition = PlayerHomeBalconyGeometry.ToHomeLocal(context.PlayerHome, Vector3.zero);
            frame.localRotation = Quaternion.LookRotation(
                PlayerHomeBalconyGeometry.ToHomeLocalDirection(context.PlayerHome, Vector3.forward));
        }

        private static Transform BuildHomeBusStop(
            Transform parent,
            HomeExteriorContextPlan context)
        {
            CityBusStopDescriptor stop = context.HomeBusStop;
            if (stop == null)
            {
                return null;
            }

            Vector3 localShelter = PlayerHomeBalconyGeometry.ToHomeLocal(
                context.PlayerHome,
                stop.ShelterPosition);

            if (!context.Layout.HasSummitHome) localShelter = ClipStopToExterior(localShelter);

            Transform root = new GameObject("Home Bus Stops").transform;
            root.SetParent(parent, false);
            CityBusStopWorldBuilder.BuildLocalStop(
                root,
                stop,
                localShelter,
                PlayerHomeBalconyGeometry.ToHomeLocalDirection(
                    context.PlayerHome,
                    stop.Forward),
                PlayerHomeBalconyGeometry.ToHomeLocalDirection(
                    context.PlayerHome,
                    stop.RoadsideForward),
                false, context.HomeBusNumber);
            return root;
        }

        private static void BuildTerminalEnvironment(
            Transform parent,
            HomeBalconyLayoutPlan balcony,
            HomeExteriorContextPlan context)
        {
            float radius =
                HomeExteriorContextPlanner.ViewRadius;
            float facadeX =
                PlayerHomeBalconyGeometry.HomeFacadeX;
            float groundWidth = radius * 2.5f;
            CityHomeGroundWorldBuilder.Build(parent, context);
            if (context.Layout.HasSummitHome) return; // The actual descending city and sky form the horizon.

            float horizonX = facadeX + radius + 22f;
            float horizonHeight = 25f;
            float horizonY =
                balcony.StreetGroundY +
                horizonHeight * 0.5f;
            CreateExteriorBox(
                "Home Exterior Terminal Haze",
                parent,
                new Bounds(
                    new Vector3(
                        horizonX,
                        horizonY,
                        0f),
                    new Vector3(
                        0.75f,
                        horizonHeight,
                        groundWidth + 10f)),
                TerminalHaze,
                CityNightResources.EmissiveMaterial);
            CreateExteriorBox(
                "Home Exterior Terminal Haze South",
                parent,
                new Bounds(
                    new Vector3(
                        facadeX,
                        horizonY,
                        -groundWidth * 0.5f),
                    new Vector3(
                        (radius + 22f) * 2f,
                        horizonHeight,
                        0.75f)),
                TerminalHazeSide,
                CityNightResources.EmissiveMaterial);
            CreateExteriorBox(
                "Home Exterior Terminal Haze North",
                parent,
                new Bounds(
                    new Vector3(
                        facadeX,
                        horizonY,
                        groundWidth * 0.5f),
                    new Vector3(
                        (radius + 22f) * 2f,
                        horizonHeight,
                        0.75f)),
                TerminalHazeSide,
                CityNightResources.EmissiveMaterial);
        }

        private static void BuildRoads(
            Transform parent,
            HomeExteriorContextPlan context)
        {
            CityStreetSurfacePlan plan =
                CityStreetSurfacePlanner.Create(context.Layout);
            var nearbyRoadRectangles = new List<Rect>(
                context.NearbyRoads.Count);
            for (int index = 0;
                 index < context.NearbyRoads.Count;
                 index++)
            {
                Rect road = context.Layout.GetRoadRect(context.NearbyRoads[index]);
                float reach = context.Layout.SpatialPlan.IsCompactCoastal ?
                    CityStreetSurfacePlanner.PublicSidewalkWidth - CityStreetSurfacePlanner.SidewalkWidth : 0f;
                nearbyRoadRectangles.Add(Rect.MinMaxRect(road.xMin - reach, road.yMin - reach,
                    road.xMax + reach, road.yMax + reach));
            }

            if (context.Layout.HasSummitHome)
            {
                foreach (var link in CityHillsideQuarterPlan.ForLayout(context.Layout).Links)
                    nearbyRoadRectangles.Add(link.Bounds);
                foreach (var road in CityHillsideStreetPlan.ForLayout(context.Layout).Routes)
                    foreach (var patch in road.SurfacePatches)
                        if (patch.Kind == CityStreetSupportKind.Asphalt && RectContainsContext(patch.Bounds))
                            nearbyRoadRectangles.Add(patch.Bounds);
                bool RectContainsContext(Rect r)
                {
                    var door = context.PlayerHome.DoorPosition;
                    float dx = Mathf.Clamp(door.x, r.xMin, r.xMax) - door.x;
                    float dz = Mathf.Clamp(door.z, r.yMin, r.yMax) - door.z;
                    return dx * dx + dz * dz <= HomeExteriorContextPlanner.ViewRadius * HomeExteriorContextPlanner.ViewRadius;
                }
            }
            CityStreetSurfaceWorldBuilder.Build("Home Exterior Unified Street", parent, context.Layout, plan, context);
            CityBuildingEntranceWorldBuilder.Build(parent, context.Layout, context);
            foreach (BuildingLot lot in context.NearbyLots)
                if (lot.IsBar || (lot.IsPlayerHome && !context.Layout.HasSummitHome) || lot.IsSupermarket)
                    CityEntranceForecourtWorldBuilder.Build("Home Exterior Entrance " + lot.Cell, parent,
                        CityStreetSurfacePlanner.CreateEntranceForecourt(context.Layout, lot, 3f), context);
            var centerMarkings = new List<Bounds>();
            var crosswalkMarkings = new List<Bounds>();
            var pawnshopMarkings = CityPawnshopCrosswalkPlan.ForLayout(context.Layout).Markings;
            AddHomeLocalStreetGeometry(
                plan.CenterMarkings,
                nearbyRoadRectangles,
                context,
                centerMarkings);
            AddHomeLocalStreetGeometry(
                plan.CrosswalkMarkings,
                nearbyRoadRectangles,
                context,
                crosswalkMarkings,
                plan.CrosswalkMarkings.Count - pawnshopMarkings.Count);

            BuildRoadMarkingBoxesIfAny(
                "Home Exterior Road Center Markings",
                parent,
                centerMarkings);
            BuildRoadMarkingBoxesIfAny(
                "Home Exterior Pedestrian Crossings",
                parent,
                crosswalkMarkings);
            var importedPaint = new List<RuntimeOrientedBox>(pawnshopMarkings.Count);
            foreach (var stripe in pawnshopMarkings)
                if ((stripe.Center - context.PlayerHome.DoorPosition).sqrMagnitude <=
                    HomeExteriorContextPlanner.ViewRadius * HomeExteriorContextPlanner.ViewRadius)
                    importedPaint.Add(stripe);
            if (importedPaint.Count > 0)
            {
                // The imported patch keeps its City-metre UVs while this frame
                // places it under the passive Home exterior's shared compositor.
                var frame = new GameObject("Home Exterior Pawnshop Crossing Frame").transform;
                frame.SetParent(parent, false);
                frame.localPosition = PlayerHomeBalconyGeometry.ToHomeLocal(context.PlayerHome, Vector3.zero);
                frame.localRotation = Quaternion.LookRotation(PlayerHomeBalconyGeometry.ToHomeLocalDirection(
                    context.PlayerHome, Vector3.forward));
                CityStreetSurfaceWorldBuilder.BuildPaint("Home Exterior Pawnshop Pedestrian Crossings", frame, importedPaint);
            }
        }

        private static void AddHomeLocalStreetGeometry(
            IReadOnlyList<Bounds> source,
            IReadOnlyList<Rect> nearbyRoadRectangles,
            HomeExteriorContextPlan context,
            ICollection<Bounds> target,
            int maximumCount = int.MaxValue)
        {
            for (int index = 0; index < source.Count && index < maximumCount; index++)
            {
                Bounds cityBounds = source[index];
                if (context.Layout.HasSummitHome &&
                    (cityBounds.ClosestPoint(context.PlayerHome.DoorPosition) - context.PlayerHome.DoorPosition).sqrMagnitude >
                    HomeExteriorContextPlanner.ViewRadius * HomeExteriorContextPlanner.ViewRadius) continue;
                if (!TouchesAnyRoad(
                        cityBounds,
                        nearbyRoadRectangles))
                {
                    continue;
                }

                var localBounds = new Bounds(
                    PlayerHomeBalconyGeometry.ToHomeLocal(
                        context.PlayerHome,
                        cityBounds.center),
                    PlayerHomeBalconyGeometry.ToHomeLocalSize(
                        context.PlayerHome,
                        cityBounds.size));
                if (TryClipToExteriorHalfSpace(
                        localBounds,
                        out Bounds exteriorBounds))
                {
                    target.Add(exteriorBounds);
                }
            }
        }

        private static bool TouchesAnyRoad(
            Bounds bounds,
            IReadOnlyList<Rect> roadRectangles)
        {
            for (int index = 0;
                 index < roadRectangles.Count;
                 index++)
            {
                Rect road = roadRectangles[index];
                if (bounds.max.x >= road.xMin &&
                    bounds.min.x <= road.xMax &&
                    bounds.max.z >= road.yMin &&
                    bounds.min.z <= road.yMax)
                {
                    return true;
                }
            }

            return false;
        }

        private static System.Collections.IEnumerator BuildBuildings(
            Transform parent,
            HomeExteriorContextPlan context)
        {
            Transform buildings =
                new GameObject(
                    "Home Exterior Building Silhouettes")
                    .transform;
            buildings.SetParent(parent, false);
            for (int index = 0;
                 index < context.NearbyLots.Count;
                 index++)
            {
                yield return new CompositionStep("neighbour", .53f);
                BuildingLot lot =
                    context.NearbyLots[index];
                if (lot.IsPlayerHome)
                {
                    continue;
                }

                if (lot.IsBar || lot.IsSupermarket)
                {
                    float foundationDepth = CityWorldBuilder
                        .ResolveBuildingFoundationDepth(
                            context.Layout,
                            lot);
                    CityBuildingExteriorFit specialFit =
                        CitySpecialBuildingWorldBuilder
                            .ClassifyHomeExterior(
                                context,
                                lot,
                                foundationDepth);
                    if (specialFit == CityBuildingExteriorFit.Hidden)
                    {
                        continue;
                    }

                    if (specialFit == CityBuildingExteriorFit.Full)
                    {
                        Transform specialBuilding = new GameObject(
                            lot.IsBar
                                ? $"Exterior Bar {lot.BarId}"
                                : "Exterior Supermarket")
                            .transform;
                        specialBuilding.SetParent(buildings, false);
                        if (lot.IsBar)
                        {
                            CitySpecialBuildingWorldBuilder
                                .BuildBarHomeInfrastructure(
                                    specialBuilding,
                                    context,
                                    lot,
                                    foundationDepth);
                            CityBarFacadeWorldBuilder.BuildHomeExterior(
                                specialBuilding,
                                context,
                                lot);
                        }
                        else if (lot.IsSupermarket)
                        {
                            CitySpecialBuildingWorldBuilder
                                .BuildSupermarketHomeInfrastructure(
                                    specialBuilding,
                                    context,
                                    lot,
                                    foundationDepth);
                            CitySupermarketFacadeWorldBuilder
                                .BuildHomeExterior(
                                    specialBuilding,
                                    context,
                                    lot);
                        }

                        continue;
                    }

                    // Crossing special shells retain the clipped legacy
                    // silhouette below. A non-readable imported mesh must
                    // never be sheared at the retained context boundary.
                }

                if (lot.IsOrdinaryBuilding)
                {
                    CityBuildingExteriorFit fit =
                        CityBuildingPrototypeWorldBuilder
                            .ClassifyHomeExterior(context, lot);
                    if (fit == CityBuildingExteriorFit.Hidden)
                    {
                        continue;
                    }

                    if (fit == CityBuildingExteriorFit.Full)
                    {
                        Transform prototypeBuilding = new GameObject(
                            $"Exterior Building {lot.Cell.x}-{lot.Cell.y}")
                            .transform;
                        prototypeBuilding.SetParent(buildings, false);
                        CityBuildingPrototypeWorldBuilder
                            .BuildHomeExterior(
                                prototypeBuilding,
                                context,
                                lot,
                                CityWorldBuilder
                                    .ResolveBuildingFoundationDepth(
                                        context.Layout,
                                        lot));
                        continue;
                    }

                    // A fixed-metre, non-readable Blender mesh is never
                    // sheared at the context boundary. Only this rare crossing
                    // case retains the existing bounds-clipped silhouette.
                }

                Vector3 cityCenter =
                    lot.Center +
                    Vector3.up *
                    (lot.Height * 0.5f +
                     CityFacadeGrid.MassBaseElevation);
                Vector3 localCenter =
                    PlayerHomeBalconyGeometry.ToHomeLocal(
                        context.PlayerHome,
                        cityCenter);
                Vector3 localSize =
                    PlayerHomeBalconyGeometry.ToHomeLocalSize(
                        context.PlayerHome,
                        new Vector3(
                            lot.Size.x,
                            lot.Height,
                            lot.Size.y));
                Color facade =
                    CityExteriorAppearance
                        .CreateNightFacadeColor(lot);
                if (ResidentialAddress.Applies(lot)) facade = new ResidentialAddress(lot, context.Layout.Seed).Tint(facade);
                if (!TryClipToExteriorHalfSpace(
                        new Bounds(
                            localCenter,
                            localSize),
                        out Bounds exteriorMass))
                {
                    continue;
                }

                Transform building =
                    new GameObject(
                        lot.IsBar
                            ? $"Exterior Bar {lot.BarId}"
                            : lot.IsSupermarket
                                ? "Exterior Supermarket"
                                : $"Exterior Building {lot.Cell.x}-{lot.Cell.y}")
                        .transform;
                building.SetParent(buildings, false);
                GameObject mass =
                    RuntimePrimitiveFactory.CreateBox(
                        "Exterior Building Mass",
                        building,
                        exteriorMass.center,
                        exteriorMass.size,
                        facade,
                        RuntimePrimitiveFactory.DefaultMaterial,
                        false);
                CityFacadeAppearance.Apply(
                    mass.GetComponent<Renderer>(),
                    lot,
                    context.Layout.Seed,
                    facade,
                    CreateExteriorPlacement(
                        context,
                        lot,
                        localCenter,
                        exteriorMass));

                Vector3 roofCenter =
                    PlayerHomeBalconyGeometry.ToHomeLocal(
                        context.PlayerHome,
                        lot.Center +
                        Vector3.up *
                        (lot.Height + 0.22f));
                Vector3 roofSize =
                    PlayerHomeBalconyGeometry.ToHomeLocalSize(
                        context.PlayerHome,
                        new Vector3(
                            lot.Size.x + 0.35f,
                            0.28f,
                            lot.Size.y + 0.35f));
                if (TryClipToExteriorHalfSpace(
                        new Bounds(
                            roofCenter,
                            roofSize),
                        out Bounds exteriorRoof))
                {
                    Color roofColor =
                        CityExteriorAppearance.Darken(
                            facade,
                            0.055f);
                    GameObject roof =
                        RuntimePrimitiveFactory.CreateBox(
                            "Exterior Roof",
                            building,
                            exteriorRoof.center,
                            exteriorRoof.size,
                            roofColor,
                            RuntimePrimitiveFactory.DefaultMaterial,
                            false);
                    CityFacadeAppearance.ApplyRoof(
                        roof.GetComponent<Renderer>(),
                        roofColor);
                }
                if (lot.IsSupermarket)
                {
                    // The full fixed-metre authored shop is never sheared at
                    // the Home boundary. This retained primitive storefront
                    // is already bounds-clipped and exists only for the rare
                    // crossing silhouette.
                    CitySupermarketFacadeWorldBuilder
                        .BuildClippedLegacyHomeExterior(
                            building,
                            context,
                            lot);
                }
                else
                {
                    BuildWindowBands(
                        building,
                        context,
                        lot);
                }
                // A crossing pub keeps this clipped legacy silhouette only.
                // Stretch-clipping a pitched authored roof or chimney would
                // visibly deform it at the retained context boundary.
            }
        }

        /// <summary>
        /// Restates a City lot's facade placement in Home-local terms.
        /// <para>
        /// Two things move between the frames and both have to be undone here.
        /// <see cref="PlayerHomeBalconyGeometry.ToHomeLocal"/> rebuilds the
        /// world on the home's own frontage axis, so a lot whose windows face
        /// along X may end up with its bay run along local Z or local X
        /// depending on which way the home itself faces. And
        /// <see cref="TryClipToExteriorHalfSpace"/> trims the mass on one
        /// side, which shifts where the bay grid starts without changing its
        /// pitch. Height is untouched by both, so the floor phase carries over
        /// unchanged.
        /// </para>
        /// </summary>
        internal static CityFacadePlacement CreateExteriorPlacement(
            HomeExteriorContextPlan context,
            BuildingLot lot,
            Vector3 unclippedLocalCenter,
            Bounds clippedLocalBounds)
        {
            bool homeFrontageAlongX = Mathf.Abs(
                PlayerHomeBalconyGeometry
                    .GetFrontageDirection(context.PlayerHome)
                    .x) > 0.5f;
            bool localUsesZ =
                CityFacadeGrid.FrontageRunsAlongX(lot) ==
                homeFrontageAlongX;
            float uCenterOffset = localUsesZ
                ? clippedLocalBounds.center.z - unclippedLocalCenter.z
                : clippedLocalBounds.center.x - unclippedLocalCenter.x;
            return new CityFacadePlacement(
                localUsesZ
                    ? CityFacadeProjection.BoxZY
                    : CityFacadeProjection.BoxXY,
                uCenterOffset,
                CityFacadeGrid.MassBaseElevation);
        }

        private static void BuildWindowBands(
            Transform parent,
            HomeExteriorContextPlan context,
            BuildingLot lot)
        {
            var fittings = ResidentialAddress.Applies(lot) ? new ResidentialFrontage(parent, true) : null;
            int floorCount =
                CityFacadeGrid.ResolveFloorCount(lot.Height);
            for (int floor = 0;
                 floor < floorCount;
                 floor++)
            {
                float y =
                    CityFacadeGrid.ResolveFloorCenterY(floor);
                if (!CityFacadeGrid.IsFloorWithinHeight(
                        floor,
                        lot.Height))
                {
                    break;
                }

                Vector3 frontPosition;
                Vector3 backPosition;
                Vector3 rowSize;
                if (lot.HasRoadFrontage)
                {
                    Vector3 frontage = new Vector3(
                        lot.FrontageDirection.x,
                        0f,
                        lot.FrontageDirection.y);
                    bool frontageIsX =
                        Mathf.Abs(frontage.x) > 0.5f;
                    float facadeDistance =
                        frontageIsX
                            ? lot.Size.x * 0.5f +
                              CityFacadeGrid.FacadeProudOffset
                            : lot.Size.y * 0.5f +
                              CityFacadeGrid.FacadeProudOffset;
                    Vector3 offset =
                        frontage * facadeDistance;
                    frontPosition =
                        lot.Center +
                        offset +
                        Vector3.up * y;
                    backPosition =
                        lot.Center -
                        offset +
                        Vector3.up * y;
                    rowSize =
                        frontageIsX
                            ? new Vector3(
                                CityFacadeGrid.PaneThickness,
                                0.7f,
                                CityFacadeGrid.ResolveRowLength(
                                    lot.Size.y))
                            : new Vector3(
                                CityFacadeGrid.ResolveRowLength(
                                    lot.Size.x),
                                0.7f,
                                CityFacadeGrid.PaneThickness);
                }
                else
                {
                    frontPosition =
                        lot.Center +
                        new Vector3(
                            0f,
                            y,
                            -(lot.Size.y * 0.5f +
                              CityFacadeGrid.FacadeProudOffset));
                    backPosition =
                        lot.Center +
                        new Vector3(
                            0f,
                            y,
                            lot.Size.y * 0.5f +
                            CityFacadeGrid.FacadeProudOffset);
                    rowSize = new Vector3(
                        CityFacadeGrid.ResolveRowLength(lot.Size.x),
                        0.7f,
                        CityFacadeGrid.PaneThickness);
                }

                if (!lot.IsSupermarket || floor > 0)
                {
                    BuildWindowRow(
                        parent,
                        context,
                        lot,
                        frontPosition,
                        rowSize,
                        floor,
                        0, fittings);
                }
                BuildWindowRow(
                    parent,
                    context,
                    lot,
                    backPosition,
                    rowSize,
                    floor,
                    1, fittings);
            }
            fittings?.Finish();
        }

        private static void BuildWindowRow(
            Transform parent,
            HomeExteriorContextPlan context,
            BuildingLot lot,
            Vector3 cityPosition,
            Vector3 cityRowSize,
            int floor,
            int side, ResidentialFrontage frontage)
        {
            bool runsAlongX =
                cityRowSize.x > cityRowSize.z;
            float rowLength =
                runsAlongX
                    ? cityRowSize.x
                    : cityRowSize.z;
            int paneCount =
                CityFacadeGrid.ResolvePaneCount(rowLength);
            float paneLength =
                CityFacadeGrid.ResolvePaneLength(
                    rowLength,
                    paneCount);
            float paneHeight =
                CityFacadeGrid.ResolvePaneHeight(lot);

            for (int pane = 0;
                 pane < paneCount;
                 pane++)
            {
                float offset =
                    CityFacadeGrid.ResolvePaneOffset(
                        rowLength,
                        paneCount,
                        pane);
                Vector3 panePosition =
                    cityPosition +
                    (runsAlongX
                        ? new Vector3(offset, 0f, 0f)
                        : new Vector3(0f, 0f, offset));
                Vector3 paneSize =
                    runsAlongX
                        ? new Vector3(
                            paneLength,
                            paneHeight,
                            cityRowSize.z)
                        : new Vector3(
                            cityRowSize.x,
                            paneHeight,
                            paneLength);
                Vector3 localPosition =
                    PlayerHomeBalconyGeometry.ToHomeLocal(
                        context.PlayerHome,
                        panePosition);
                Vector3 localSize =
                    PlayerHomeBalconyGeometry.ToHomeLocalSize(
                        context.PlayerHome,
                        paneSize);
                if (!TryClipToExteriorHalfSpace(
                        new Bounds(
                            localPosition,
                            localSize),
                        out Bounds exteriorPane))
                {
                    continue;
                }

                if (frontage != null && floor == 1)
                {
                    var address = new ResidentialAddress(lot, context.Layout.Seed);
                    if (pane == address.Key % paneCount)
                    {
                        Vector3 outward = cityPosition - lot.Center;
                        outward.y = 0;
                        outward = PlayerHomeBalconyGeometry.ToHomeLocalDirection(context.PlayerHome, outward.normalized);
                        // This clipped proxy has a solid pane. Its inner half
                        // supplies the backing, its outer half holds the insert.
                        Vector3 across = Vector3.Cross(Vector3.up, outward);
                        float width = Mathf.Abs(Vector3.Dot(exteriorPane.size, across));
                        float depth = Mathf.Abs(Vector3.Dot(exteriorPane.extents, outward));
                        Vector3 backing = exteriorPane.center;
                        CityResidentialFrontages.AddWindow(frontage, (int)(address.Household(side, floor, pane) % 4),
                            backing, outward, new Vector2(width, exteriorPane.size.y), depth);
                        exteriorPane.center = backing - outward * (depth * .5f);
                        exteriorPane.size -= new Vector3(Mathf.Abs(outward.x), 0f, Mathf.Abs(outward.z)) * depth;
                    }
                }
                CityWindowFamily family =
                    CityExteriorAppearance.ResolveWindowFamily(
                        lot,
                        context.Layout.Seed,
                        floor,
                        pane,
                        paneCount,
                        side,
                        out uint paneHash);

                GameObject paneObject;
                if (family == CityWindowFamily.Off)
                {
                    paneObject = RuntimePrimitiveFactory.CreateBox(
                        $"Exterior Window {floor}-{side}-{pane}",
                        parent,
                        exteriorPane.center,
                        exteriorPane.size,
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
                            $"Exterior Window {floor}-{side}-{pane}",
                            parent,
                            exteriorPane.center,
                            exteriorPane.size,
                            CityWindowAppearance.ResolveLitMaterial(
                                family),
                            false);
                    CityWindowAppearance.ApplyLitPane(
                        paneObject.GetComponent<Renderer>(),
                        paneHash);
                }
            }
        }

        private static CityNightWorldResult BuildNightFixtures(
            Transform parent,
            HomeExteriorContextPlan context)
        {
            var lamps =
                new List<StreetLampDescriptor>(
                    context.NearbyStreetLamps.Count);
            for (int index = 0;
                 index <
                 context.NearbyStreetLamps.Count;
                 index++)
            {
                StreetLampDescriptor source =
                    context.NearbyStreetLamps[index];
                Vector3 localPosition =
                    PlayerHomeBalconyGeometry
                        .ToHomeLocal(
                            context.PlayerHome,
                            source.Position);
                if (localPosition.x -
                    StreetLampExteriorClearance <
                    ContextMinimumX)
                {
                    continue;
                }

                lamps.Add(new StreetLampDescriptor(
                    source.Edge,
                    source.EdgeT,
                    source.Side,
                    localPosition,
                    PlayerHomeBalconyGeometry
                        .ToHomeLocalDirection(
                            context.PlayerHome,
                            source.Forward),
                    source.LightTarget.HasValue ? PlayerHomeBalconyGeometry.ToHomeLocal(
                        context.PlayerHome, source.LightTarget.Value) : (Vector3?)null, source.Purpose));
            }

            var signals =
                new List<TrafficSignalDescriptor>(
                    context.NearbyTrafficSignals.Count);
            for (int index = 0;
                 index <
                 context.NearbyTrafficSignals.Count;
                 index++)
            {
                TrafficSignalDescriptor source =
                    context.NearbyTrafficSignals[index];
                Vector3 localPosition =
                    PlayerHomeBalconyGeometry
                        .ToHomeLocal(
                            context.PlayerHome,
                            source.Position);
                if (localPosition.x -
                    TrafficSignalExteriorClearance <
                    ContextMinimumX)
                {
                    continue;
                }

                signals.Add(new TrafficSignalDescriptor(
                    source.IntersectionNode,
                    source.PairIndex,
                    localPosition,
                    PlayerHomeBalconyGeometry
                        .ToHomeLocalDirection(
                            context.PlayerHome,
                            source.Forward),
                    source.BlinkPhase01));
            }

            var fixturePlan =
                new CityNightFixturePlan(
                    lamps,
                    signals);
            CityNightWorldResult result =
                CityNightWorldBuilder.Build(
                    parent,
                    fixturePlan,
                    Array.Empty<BarEntrance>(),
                    // Passive scenery never participates in Home physics;
                    // fixture blockers must not obstruct balcony movement.
                    buildCollision: false);
            result.Root.name =
                "Home Exterior Night Fixtures";
            return result;
        }

        /// <summary>
        /// How far past the facade the composed stop's anchor is held. Its
        /// shelter is `4.65 m` across and turns with the lane, so a little
        /// over half that clears the wall whichever way it faces.
        /// </summary>
        public const float BusStopFacadeClearance = 2.70f;

        /// <summary>
        /// Holds a composed bus stop in the exterior half-space.
        ///
        /// The plan picks the stop that BELONGS to this home, by distance
        /// to its door, and that is the right question for it to answer -
        /// but the stop that belongs to the home can sit against the
        /// block's own footprint, and converted into the flat's local
        /// frame it then lands behind the facade. Drawn there it is a bus
        /// shelter inside the bedroom. The home stop retains its facade
        /// clearance independently of the scenery that surrounds the house.
        /// </summary>
        public static Vector3 ClipStopToExterior(Vector3 localShelter)
        {
            localShelter.x = Mathf.Max(
                localShelter.x,
                ExteriorMinimumX + BusStopFacadeClearance);
            return localShelter;
        }

        internal static bool TryClipToExteriorHalfSpace(
            Bounds source,
            out Bounds clipped)
        {
            Vector3 maximum = source.max;
            if (maximum.x <= ContextMinimumX)
            {
                clipped = default;
                return false;
            }

            Vector3 minimum = source.min;
            minimum.x =
                Mathf.Max(
                    minimum.x,
                    ContextMinimumX);
            clipped = new Bounds();
            clipped.SetMinMax(
                minimum,
                maximum);
            return true;
        }

        private static void CreateExteriorGroundBox(
            string name,
            Transform parent,
            Bounds bounds)
        {
            if (!TryClipToExteriorHalfSpace(
                    bounds,
                    out Bounds exteriorBounds))
            {
                return;
            }

            Bounds[] boxes = { exteriorBounds };
            GameObject surface =
                RuntimePrimitiveFactory.CreateCombinedBoxes(
                    name,
                    parent,
                    boxes,
                    Color.white,
                    false,
                    CityExteriorAppearance.GroundTextureTileSize, keepReadable: true);
            CityExteriorAppearance.ApplyGroundSurface(
                surface.GetComponent<Renderer>());
            CityGroundSurfaceSystem.Register(surface, 0);
        }

        private static void CreateExteriorBox(
            string name,
            Transform parent,
            Bounds bounds,
            Color color,
            Material material)
        {
            if (!TryClipToExteriorHalfSpace(
                    bounds,
                    out Bounds exteriorBounds))
            {
                return;
            }

            RuntimePrimitiveFactory.CreateBox(
                name,
                parent,
                exteriorBounds.center,
                exteriorBounds.size,
                color,
                material,
                false);
        }

        /// <summary>
        /// The reconstructed view repeats City's park walk on the same
        /// sheet at the same metre pitch, so a path seen from the
        /// balcony is the surface the player walks on down there.
        /// </summary>
        private static void BuildParkPathBoxesIfAny(
            string name,
            Transform parent,
            IReadOnlyList<Bounds> boxes)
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
                    CityExteriorAppearance.ParkPath,
                    false,
                    CityParkSurfaceAppearance
                        .GetRecipe(CityParkSurfaceKind.Path)
                        .MetersPerTile, keepReadable: true);
            CityParkSurfaceAppearance.ApplyCombined(
                surface.GetComponent<Renderer>(),
                CityParkSurfaceKind.Path,
                CityExteriorAppearance.ParkPath);
            CityGroundSurfaceSystem.Register(surface, 40);
        }

        private static void BuildRoadSurfaceBoxesIfAny(
            string name,
            Transform parent,
            IReadOnlyList<Bounds> boxes,
            HomeExteriorContextPlan context,
            IReadOnlyList<RuntimeOrientedBox> cityGeometry)
        {
            if (boxes.Count == 0)
            {
                return;
            }

            var oriented = new List<RuntimeOrientedBox>(boxes.Count);
            foreach (Bounds box in boxes)
                oriented.Add(new RuntimeOrientedBox(box.center, Quaternion.identity, box.size));
            GameObject surface =
                RuntimePrimitiveFactory.CreateCombinedOrientedBoxes(
                    name,
                    parent,
                    oriented,
                    CityExteriorAppearance.Asphalt,
                    false,
                    CityExteriorAppearance.RoadTextureTileSize,
                    keepReadable: true);
            Renderer renderer = surface.GetComponent<Renderer>();
            CityExteriorAppearance.ApplyRoadSurface(renderer);
            Mesh mesh = surface.GetComponent<MeshFilter>().sharedMesh;
            GroundSurfaceCoordinates.AssignBoxes(mesh, cityGeometry,
                CityStreetSurfacePlanner.SidewalkWidth,
                point => PlayerHomeBalconyGeometry.ToCityWorld(context.PlayerHome, point));
            GroundSurfaceCoordinates.Enable(renderer);
            CityGroundSurfaceSystem.Register(surface, 20);
            mesh.UploadMeshData(true);
        }

        private static void BuildSidewalkSurfaceBoxesIfAny(
            string name,
            Transform parent,
            IReadOnlyList<Bounds> boxes)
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
                    false,
                    CityExteriorAppearance.SidewalkTextureTileSize, keepReadable: true);
            CityExteriorAppearance.ApplySidewalkSurface(
                surface.GetComponent<Renderer>());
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
    }
}
