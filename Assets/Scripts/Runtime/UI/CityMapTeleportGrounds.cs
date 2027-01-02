using System;
using System.Collections.Generic;
using UnityEngine;

namespace BarPromenade
{
    /// <summary>
    /// The city's answer to "can the player stand here".
    ///
    /// The mask, not the colliders, is the real boundary of the city, and it
    /// is tested one rectangle at a time - so a point the authored gate says
    /// is inside can still fall in a hole the river cut. Where that happens
    /// the nearest legal point is used, and its height re-sampled, rather
    /// than dropping the player in.
    ///
    /// The mask cuts exact pilot building solids. Other obstacle footprints
    /// are also checked here so the lattice cannot offer buildings or
    /// courtyard fixtures as destinations.
    /// </summary>
    public sealed class CityMapCityTeleportGround : ICityMapTeleportGround
    {
        private readonly CityLayout layout;
        private readonly CityTerraceDistrictPlan terraces;
        private readonly CityHillsideQuarterPlan quarter;
        private readonly RidgeRavinePlan ruin;
        private readonly TheaterPlan theater;
        private readonly RidgeMotelPlan motel;
        private readonly RidgeGaragePlan garage;
        private readonly List<Rect> obstacleFootprints;
        private readonly Rect chainedArchPlatform;
        private readonly IReadOnlyList<CityKioskSitePlan> kiosks;
        private readonly List<Vector2[]> polygonBuildingObstacles = new List<Vector2[]>();
        private RoadWalkableArea walkableArea;

        public CityMapCityTeleportGround(CityLayout layout)
        {
            this.layout = layout ??
                          throw new ArgumentNullException(nameof(layout));
            terraces = CityTerraceDistrictPlan.ForLayout(layout);
            quarter = CityHillsideQuarterPlan.ForLayout(layout);
            ruin = RidgeRavinePlan.ForLayout(layout);
            if (ruin != null) polygonBuildingObstacles.AddRange(ruin.Solids);
            if (RidgeCellarPlan.ForLayout(layout) is { } cellars)
            {
                polygonBuildingObstacles.AddRange(cellars.Solids);
                polygonBuildingObstacles.Add(cellars.LaneLampBase);
            }
            theater = TheaterPlan.ForLayout(layout);
            if (theater != null)
                polygonBuildingObstacles.Add(CityRoadPolygon.Rectangle(theater.Footprint));
            motel = RidgeMotelPlan.ForLayout(layout);
            garage = RidgeGaragePlan.ForLayout(layout);
            foreach (var wall in CityHillsideAccessPlan.ForLayout(layout).PassageWalls)
                polygonBuildingObstacles.Add(CityRoadPolygon.Rectangle(wall));
            var courtyardCells = new HashSet<Vector2Int>();
            foreach (CityCourtyardBlock block in layout.CourtyardBlocks)
                courtyardCells.Add(block.Cell);
            var arch = CityArchShelterPlanner.Create(layout);
            if (arch.IsEnabled) chainedArchPlatform = arch.ChainedArea;
            obstacleFootprints = CollectObstacleFootprints(layout, courtyardCells, arch);
            kiosks = CityKioskSites.ForLayout(layout).Sites;
            if (RidgeParkingPlan.ForLayout(layout) is { } parking)
            {
                foreach (Rect curb in parking.Curbs) polygonBuildingObstacles.Add(CityRoadPolygon.Rectangle(curb));
                foreach (var lamp in parking.Lamps)
                {
                    Bounds b = CityStaticCollisionBuilder.CreateLowerPoleBounds(lamp.Position);
                    polygonBuildingObstacles.Add(CityRoadPolygon.Rectangle(Rect.MinMaxRect(b.min.x, b.min.z, b.max.x, b.max.z)));
                }
                Vector3 car = parking.ParkedPosition(RidgeParkingPlan.OccupiedBay);
                polygonBuildingObstacles.Add(CityRoadPolygon.Rectangle(new Rect(car.x - 1.04f, car.z - 2.522f, 2.08f, 5.044f)));
            }
            foreach (DistrictParkingPlan site in DistrictParkingPlan.ForLayout(layout))
            {
                foreach (Rect curb in site.Curbs) obstacleFootprints.Add(curb);
                foreach (var lamp in site.Lamps)
                {
                    Bounds pole = CityStaticCollisionBuilder.CreateLowerPoleBounds(lamp.Position);
                    obstacleFootprints.Add(Rect.MinMaxRect(pole.min.x, pole.min.z, pole.max.x, pole.max.z));
                }
            }
            foreach (CityKioskSitePlan kiosk in kiosks)
            {
                polygonBuildingObstacles.Add(kiosk.Footprint);
                if (kiosk is RidgeKioskSitePlan { Court: { } court })
                    polygonBuildingObstacles.AddRange(court.Solids);
            }
            foreach (var building in CityHillsideNeighborhoodPlan.ForLayout(layout).AllBuildings)
                polygonBuildingObstacles.AddRange(building.Lot.CreateCollisionPolygons());
            if (CityPawnshopPlan.TryCreate(layout, out var pawnshop))
                polygonBuildingObstacles.Add(pawnshop.Footprint);
            foreach (var walk in RidgeFootPlan.For(layout)) polygonBuildingObstacles.AddRange(walk.Rails);
            polygonBuildingObstacles.AddRange(CityPawnshopDescentPlan.ForLayout(layout).SolidPolygons);
            polygonBuildingObstacles.AddRange(CityPigeonLoftPlan.ForLayout(layout).SolidPolygons);
            polygonBuildingObstacles.AddRange(CityGlassReturnSitePlan.ForLayout(layout).SolidPolygons);
            if (CemeteryEngravingWorkshop.ForLayout(layout) is { } workshop)
            {
                obstacleFootprints.Add(workshop.Footprint);
                obstacleFootprints.Add(workshop.OutsideRack);
            }
            polygonBuildingObstacles.AddRange(CityCobblerSitePlan.ForLayout(layout).SolidPolygons);
            if (CitySchoolPlan.ForLayout(layout) is { } school) obstacleFootprints.Add(school.Yard);
            foreach (BuildingLot lot in layout.BuildingMasses)
                if (lot.HasBuilding && (lot.HasFacadeRotation || courtyardCells.Contains(lot.Cell)))
                    polygonBuildingObstacles.AddRange(lot.CreateCollisionPolygons());
        }

        public GameAreaId Area => GameAreaId.City;

        public bool TryResolveStandingPosition(
            Vector2 worldXZ,
            out Vector3 standingPosition)
        {
            standingPosition = default;
            if (!CityTerracePilotPlan.Finite(worldXZ.x) || !CityTerracePilotPlan.Finite(worldXZ.y))
                return false;
            if (CityWatchPlan.Applies(layout) &&
                CityWatchPlan.ForLayout(layout).Occupied(worldXZ, CityGroundTraversalPlanner.MaximumAgentRadius)) return false;
            CityEastExitPlan eastExit = CityEastExitPlanner.Create(layout);
            if (eastExit.IsEnabled && (eastExit.ClosedGroundBounds.Contains(worldXZ) ||
                eastExit.InlandClosedBounds.Contains(worldXZ) ||
                eastExit.ShoreFootprint.Contains(worldXZ) || eastExit.BoothBounds.Contains(worldXZ))) return false;
            float radius = CityGroundTraversalPlanner.MaximumAgentRadius;
            // Closed flats and the passage share a roof. Do not project a click
            // through a party wall onto the public stair or the street behind it.
            foreach (var wall in CityHillsideAccessPlan.ForLayout(layout).PassageWalls)
                if (wall.Contains(worldXZ)) return false;
            // A chart click in the cut must never borrow the height of the
            // buried rock or silently snap to a road on the other bank.
            if (ruin?.ContainsFloor(worldXZ) == true)
                return TryRavineStanding(worldXZ, null, out standingPosition);
            if (quarter.IsExposedRavine(worldXZ, radius) || CitySoilTrees.BlocksArrival(layout, worldXZ, radius)) return false;
            var probe = new Vector3(worldXZ.x, 0f, worldXZ.y);
            RoadWalkableArea mask = EnsureWalkableArea();
            // These supported courts replace their old ground. A rejected
            // edge or gap must never fall through to terrain below the slab.
            if (theater != null && theater.Footprint.Contains(worldXZ)) return false;
            if (motel != null && motel.Court.Contains(worldXZ))
                return TryMotelStanding(worldXZ, null, out standingPosition);
            if (garage != null && (garage.Shell.Contains(worldXZ) || garage.Stair.Contains(worldXZ)))
                return TryGarageStanding(worldXZ, null, out standingPosition);
            if (terraces.ContainsFootprint(worldXZ))
            {
                // An unhinted 2D lattice point has one deterministic default:
                // the highest authored standing surface. Named arrivals below
                // use their explicit Y instead.
                if (!terraces.TrySampleStandingTop(worldXZ, 0f, out float terraceTop) ||
                    IsInsideObstacle(worldXZ)) return false;
                standingPosition = new Vector3(worldXZ.x,
                    terraceTop + PlayerFactory.GroundedRootOffset, worldXZ.y);
                return mask.Contains(standingPosition, radius);
            }
            if (TryResolveSurfaceTop(worldXZ, out float probeTop))
                probe.y = probeTop + PlayerFactory.GroundedRootOffset;
            Vector3 candidate = mask.Contains(probe, radius)
                ? probe
                : mask.ClosestPoint(probe, radius);
            var landing = new Vector2(candidate.x, candidate.z);
            if (quarter.IsExposedRavine(landing, radius) || CitySoilTrees.BlocksArrival(layout, landing, radius) || IsInsideObstacle(landing) ||
                !TryResolveSurfaceTop(landing, out float top))
            {
                return false;
            }

            standingPosition = new Vector3(
                landing.x,
                top + PlayerFactory.GroundedRootOffset,
                landing.y);
            return mask.Contains(standingPosition, radius);
        }

        public bool TryClampArrival(Vector3 arrival, out Vector3 destination)
        {
            destination = default;
            if (!CityTerracePilotPlan.Finite(arrival)) return false;
            var requested = new Vector2(arrival.x, arrival.z);
            if (CityWatchPlan.Applies(layout) &&
                CityWatchPlan.ForLayout(layout).Occupied(requested, CityGroundTraversalPlanner.MaximumAgentRadius)) return false;
            if (quarter.IsExposedRavine(requested, CityGroundTraversalPlanner.MaximumAgentRadius)) return false;
            if (ruin?.ContainsFloor(requested) == true)
                return TryRavineStanding(requested, arrival.y, out destination);
            if (theater != null && theater.Footprint.Contains(requested)) return false;
            if (motel != null && motel.Court.Contains(requested))
                return TryMotelStanding(requested, arrival.y, out destination);
            if (garage != null && (garage.Shell.Contains(requested) || garage.Stair.Contains(requested)))
                return TryGarageStanding(requested, arrival.y, out destination);
            if (terraces.ContainsFootprint(requested))
            {
                // At a stacked crossing, XZ identifies two destinations. Keep
                // the authored height; do not fall back to a different floor
                // or a remote street if the selected contact is unsupported.
                float radius = CityGroundTraversalPlanner.MaximumAgentRadius;
                if (!terraces.TryResolveStandingSurface(requested, arrival.y, radius, out var contact) ||
                    IsInsideObstacle(requested)) return false;
                destination = new Vector3(arrival.x,
                    contact.Height + PlayerFactory.GroundedRootOffset, arrival.z);
                return EnsureWalkableArea().Contains(destination, radius);
            }
            // A map marker may name a building centre and carry the lot's
            // old datum. Even an XZ inside the mask needs obstacle and height
            // validation; the mask also contains the ground beneath buildings.
            if (TryResolveStandingPosition(requested, out destination))
            {
                return true;
            }

            // Authored deck arrivals over water have no terrain sample.
            // Retain that existing fallback only for unobstructed walkable
            // XZ; ordinary land and building markers never trust their old Y.
            if (EnsureWalkableArea().Contains(arrival, CityGroundTraversalPlanner.MaximumAgentRadius) &&
                !terraces.ContainsFootprint(requested) && !IsInsideObstacle(requested) &&
                !TryResolveSurfaceTop(requested, out _))
            {
                destination = arrival;
                return true;
            }

            // Keep an occupied marker reachable from outside. Search actual
            // streets, not an arbitrary offset that can enter a neighbouring
            // building or retain the height of a different part of the slope.
            float bestDistance = float.PositiveInfinity;
            bool found = false;
            foreach (RoadEdge edge in layout.RoadEdges)
            {
                CityRoadProjection projection = layout.RoadGeometry.Get(edge).Project(requested);
                if (!TryResolveStandingPosition(projection.Position, out Vector3 candidate))
                    continue;
                float distance = (new Vector2(candidate.x, candidate.z) - requested).sqrMagnitude;
                if (distance >= bestDistance) continue;
                bestDistance = distance;
                destination = candidate;
                found = true;
            }

            return found;
        }

        private bool TryRavineStanding(Vector2 point, float? rootY, out Vector3 destination)
        {
            destination = default;
            float radius = CityGroundTraversalPlanner.MaximumAgentRadius;
            if (quarter.IsExposedRavine(point, radius) || IsInsideObstacle(point) ||
                !ruin.TryArrivalTop(point, rootY, radius, out float top)) return false;
            destination = new Vector3(point.x, top + PlayerFactory.GroundedRootOffset, point.y);
            return EnsureWalkableArea().Contains(destination, radius);
        }

        private bool TryMotelStanding(Vector2 point, float? rootY, out Vector3 destination)
        {
            destination = default;
            float radius = CityGroundTraversalPlanner.MaximumAgentRadius;
            if (!motel.TryMapTop(point, rootY, radius, out float top) || IsInsideObstacle(point)) return false;
            destination = new Vector3(point.x, top + PlayerFactory.GroundedRootOffset, point.y);
            return EnsureWalkableArea().Contains(destination, radius);
        }

        private bool TryGarageStanding(Vector2 point, float? elevation, out Vector3 destination)
        {
            destination = default;
            float radius = CityGroundTraversalPlanner.MaximumAgentRadius;
            if (!garage.SafeArrival(point, elevation, radius, out float top) || IsInsideObstacle(point)) return false;
            destination = new Vector3(point.x, top + PlayerFactory.GroundedRootOffset, point.y);
            return EnsureWalkableArea().Contains(destination, radius);
        }

        /// <summary>
        /// Authored replacement surfaces take precedence, then roads and
        /// terrain. A terrace owns its height even where old ground remains
        /// underneath its retaining mass.
        /// </summary>
        private bool TryResolveSurfaceTop(Vector2 worldXZ, out float top)
        {
            if (theater != null && theater.Apron.Contains(worldXZ))
            {
                top = theater.Threshold.y;
                return true;
            }
            if (ruin?.ContainsFloor(worldXZ) == true)
                return ruin.TryArrivalTop(worldXZ, null, CityGroundTraversalPlanner.MaximumAgentRadius, out top);
            if (RidgeParkingPlan.ForLayout(layout) is { } parking && parking.SurfaceBounds.Contains(worldXZ))
            { top = parking.SurfaceTop(worldXZ.y - parking.Origin.z); return true; }
            foreach (DistrictParkingPlan site in DistrictParkingPlan.ForLayout(layout))
                if (site.TryTop(worldXZ, out top)) return true;
            if (CityCobblerSitePlan.ForLayout(layout).TrySampleFloor(worldXZ, out top)) return true;
            if(CityPawnshopDescentPlan.ForLayout(layout).TrySampleTop(worldXZ,out top)) return true;
            if(CityPawnshopBenchTerracePlan.ForLayout(layout).TrySampleTop(worldXZ,out top)) return true;
            foreach (CityKioskSitePlan kiosk in kiosks)
                if (kiosk.TrySampleApronTop(worldXZ, out top) || kiosk.DistrictCourt?.Contains(worldXZ) == true ||
                    kiosk is RidgeKioskSitePlan { Court: { } court } && court.TrySurface(worldXZ, out top)) return true;
            if (terraces.ContainsFootprint(worldXZ))
                return terraces.TrySampleStandingTop(worldXZ, 0f, out top);
            foreach (var walk in CityServiceStairPlan.Lowland(layout))
                if (walk.TrySampleTop(worldXZ, out top)) return true;
            foreach (var walk in RidgeFootPlan.For(layout))
                if (walk.TrySampleTop(worldXZ, out top)) return true;
            foreach (CityHillsideShortcut stair in CityHillsideAccessPlan.ForLayout(layout).AllStairs)
                if (stair.TrySampleTop(worldXZ, out top)) return true;
            foreach (CityHillsideBuilding building in CityHillsideNeighborhoodPlan.ForLayout(layout).AllBuildings)
                if (building.TrySampleApproach(worldXZ, out top)) return true;
            CityFairPlan fair = CityFairPlanner.Create(layout);
            if (fair.IsEnabled && fair.Bounds.Contains(worldXZ))
            {
                top = fair.SampleGroundY(new Vector3(worldXZ.x, 0f, worldXZ.y));
                return true;
            }
            CityEastExitPlan eastExit = CityEastExitPlanner.Create(layout);
            if (eastExit.IsEnabled && eastExit.RoadBounds.Contains(worldXZ))
            {
                top = eastExit.SampleRoadTop(worldXZ.x, worldXZ.y);
                return true;
            }
            if (CityStreetSupportPlan.ForLayout(layout).TrySampleTop(worldXZ, out top, out _))
                return true;
            if (CityHillsideGroundPlan.ForLayout(layout).TrySampleTop(worldXZ, out top))
                return true;
            if (layout.ElevationPlan != null &&
                layout.ElevationPlan.TrySampleSurface(
                    worldXZ,
                    CitySurfaceRole.RoadTop,
                    out float roadTop,
                    out _))
            {
                top = roadTop;
                return true;
            }

            if (CityTerrainSurfacePlan.TrySampleGroundTop(
                    layout,
                    worldXZ,
                    out float groundTop,
                    out CitySurfaceDescriptor surface) &&
                !surface.IsWater)
            {
                top = groundTop;
                return true;
            }

            top = 0f;
            return false;
        }

        private bool IsInsideObstacle(Vector2 worldXZ)
        {
            if (chainedArchPlatform.Contains(worldXZ) &&
                GameSessionState.CalendarAppearanceDayNumber >= CityArchShelterPlan.ChainDay) return true;
            float radius = CityGroundTraversalPlanner.MaximumAgentRadius;
            foreach (Vector2[] polygon in polygonBuildingObstacles)
            {
                if (CityRoadPolygon.Contains(polygon, worldXZ)) return true;
                for (int edge = 0; edge < polygon.Length; edge++)
                {
                    Vector2 a = polygon[edge], delta = polygon[(edge + 1) % polygon.Length] - a;
                    float along = delta.sqrMagnitude > .000001f
                        ? Mathf.Clamp01(Vector2.Dot(worldXZ - a, delta) / delta.sqrMagnitude) : 0f;
                    if ((worldXZ - a - delta * along).sqrMagnitude < radius * radius) return true;
                }
            }
            for (int index = 0; index < obstacleFootprints.Count; index++)
            {
                if (obstacleFootprints[index].Contains(worldXZ))
                {
                    return true;
                }
            }

            return false;
        }

        private RoadWalkableArea EnsureWalkableArea()
        {
            // Built on first use, not in the constructor: it is the same
            // mask CityWorldBuilder makes, and building it costs a full
            // layout validation nobody needs unless a teleport happens.
            if (walkableArea == null)
            {
                walkableArea = RoadWalkableArea.FromLayout(layout);
                walkableArea.ExcludePolygons(CityRidgeVegetationPlan.ForLayout(layout).Trunks);
                // The fair straddles the absent road strip between its two
                // lots, which no cell ground covers; the world admits that
                // ground after the buildings, and so must the chart.
                CityFairPlan fair = CityFairPlanner.Create(layout);
                if (fair.IsEnabled)
                {
                    walkableArea.Add(fair.Bounds);
                }
            }

            return walkableArea;
        }

        private static List<Rect> CollectObstacleFootprints(
            CityLayout layout, ISet<Vector2Int> courtyardCells, CityArchShelterPlan archShelter)
        {
            float radius = CityGroundTraversalPlanner.MaximumAgentRadius;
            var footprints = new List<Rect>(
                layout.BuildingMasses.Count + 8);
            for (int index = 0; index < layout.BuildingMasses.Count; index++)
            {
                BuildingLot lot = layout.BuildingMasses[index];
                if (!lot.HasBuilding || lot.HasFacadeRotation || courtyardCells.Contains(lot.Cell))
                {
                    continue;
                }

                foreach (Rect footprint in lot.CreateCollisionFootprints())
                    footprints.Add(Expand(footprint, radius));
            }

            foreach (var stop in CityBusNetworkFurniture.Stops(CityDistrictBusPlanner.CreateRoadRouting(layout)))
                footprints.Add(Expand(CityBusStopWorldBuilder.DescribeFurnitureFootprint(stop), radius));

            CityChurchPlan church = CityChurchPlanner.Create(layout);
            CityEastExitPlan eastExit = CityEastExitPlanner.Create(layout);
            if (eastExit.IsEnabled)
            {
                footprints.Add(Expand(eastExit.BoothBounds, radius));
                foreach (CityEastExitDressingSolid solid in CityEastExitDressingPlan.Create(eastExit).Solids)
                    footprints.Add(Expand(solid.Footprint, radius));
                foreach (CityEastLitterPart part in CityEastLitterPlan.Create(eastExit).Parts)
                    if (part.Item.Solid) footprints.Add(Expand(part.Footprint, radius));
                foreach (CityEastTreePart tree in CityEastTreePlan.Create(eastExit).Parts)
                    footprints.Add(Expand(tree.TrunkFootprint, radius));
            }
            // The city-wide litter's crates, buckets, tyres and wrecked
            // bicycles block the same way; a memo hit once the world is built.
            foreach (CityLitterPart part in CityWorldPlans.GetOrCreate(layout)
                         .GetLitter(CityLayoutCache.GetOrCreateNightPlan(layout)).Parts)
                if (part.Item.Solid) footprints.Add(Expand(part.Footprint, radius));
            if (church != null)
            {
                footprints.Add(Expand(church.ModelFootprint, radius));
                CityChurchCemeteryPassagePlan passage =
                    CityChurchCemeteryPassagePlanner.Create(
                        layout,
                        church);
                CityChurchCourtyardPlan courtyard =
                    CityChurchCourtyardPlanner.Create(
                        layout,
                        church,
                        passage);
                if (courtyard != null)
                {
                    for (int index = 0;
                         index < courtyard.Fixtures.Count;
                         index++)
                    {
                        footprints.Add(Expand(
                            courtyard.Fixtures[index].BlockerBounds,
                            radius));
                    }
                }
            }

            CityFairPlan fair = CityFairPlanner.Create(layout);
            if (fair.IsEnabled)
                foreach (Rect obstacle in fair.Obstacles)
                    footprints.Add(Expand(obstacle, radius));

            if (archShelter.IsEnabled)
            {
                for (int index = 0;
                     index < archShelter.Props.Count;
                     index++)
                {
                    CityArchShelterPropDescriptor prop =
                        archShelter.Props[index];
                    if (prop.BlocksMovement)
                    {
                        footprints.Add(Expand(
                            ToXZRect(prop.Bounds),
                            radius));
                    }
                }

                // Teleport ground is cached across day changes. Reserve the final furnishings.
                foreach (var cover in archShelter.Covers)
                    footprints.Add(Expand(ToXZRect(cover.Bounds), radius));

                // The authored residents are deliberately colliderless, but
                // a map arrival still must not materialize inside one of
                // their silhouettes. The sleeper is already protected by
                // the bedding footprint; keeping this small stance reserve
                // also covers both people warming themselves at the barrel.
                for (int index = 0;
                     index < archShelter.NpcAnchors.Count;
                     index++)
                {
                    Vector3 position =
                        archShelter.NpcAnchors[index].Position;
                    var stance = Rect.MinMaxRect(
                        position.x - 0.32f,
                        position.z - 0.32f,
                        position.x + 0.32f,
                        position.z + 0.32f);
                    footprints.Add(Expand(stance, radius));
                }
            }

            return footprints;
        }

        private static Rect ToXZRect(Bounds bounds)
        {
            return Rect.MinMaxRect(
                bounds.min.x,
                bounds.min.z,
                bounds.max.x,
                bounds.max.z);
        }

        private static Rect Expand(Rect bounds, float amount)
        {
            return Rect.MinMaxRect(
                bounds.xMin - amount,
                bounds.yMin - amount,
                bounds.xMax + amount,
                bounds.yMax + amount);
        }
    }

    /// <summary>
    /// The mountain road's answer to the same question, and the reason the
    /// map needs one per area at all.
    ///
    /// Height is exact here rather than sampled: the road IS its centreline
    /// samples, the plateau is one flat slab and the tunnel throat is the
    /// portal's own floor, so an arrival can be placed on the real surface
    /// instead of on a guess about terrain.
    /// </summary>
    public sealed class CityMapMountainRoadTeleportGround
        : ICityMapTeleportGround
    {
        private const float Epsilon = 0.0001f;

        private readonly MountainRoadPlan plan;
        private readonly MountainRoadWalkableArea walkableArea;

        public CityMapMountainRoadTeleportGround(MountainRoadPlan plan)
            : this(new MountainRoadWalkableArea(plan))
        {
        }

        public CityMapMountainRoadTeleportGround(
            MountainRoadWalkableArea area)
        {
            walkableArea = area ??
                           throw new ArgumentNullException(nameof(area));
            plan = area.Plan;
        }

        public GameAreaId Area => GameAreaId.MountainRoad;

        public bool TryResolveStandingPosition(
            Vector2 worldXZ,
            out Vector3 standingPosition)
        {
            standingPosition = default;
            float radius = CityGroundTraversalPlanner.MaximumAgentRadius;
            var probe = new Vector3(worldXZ.x, 0f, worldXZ.y);
            Vector3 candidate = walkableArea.Contains(probe, radius)
                ? probe
                : walkableArea.ClosestPoint(probe, radius);
            var landing = new Vector2(candidate.x, candidate.z);

            // ClosestPoint answers with the plan's own spawn when nothing
            // takes the point at this radius, and its plateau answer steps
            // in from an edge by an approximation that a corner can leave
            // just outside. The answer is re-tested at the FULL radius the
            // motor itself enforces rather than trusted: a square whose only
            // access is a hair outside the mask is not a destination, and
            // its neighbour usually is.
            if (!walkableArea.Contains(
                    new Vector3(landing.x, 0f, landing.y),
                    radius))
            {
                return false;
            }

            standingPosition = new Vector3(
                landing.x,
                ResolveSurfaceTop(landing) +
                PlayerFactory.GroundedRootOffset,
                landing.y);
            return true;
        }

        /// <summary>
        /// Route and plateau height is always re-derived. A mountain
        /// landmark is authored at whatever height suited the prop - a cafe
        /// sign, a cableway cable - and its own Y is no promise about the
        /// apron underneath it.
        /// </summary>
        public bool TryClampArrival(Vector3 arrival, out Vector3 destination)
        {
            return TryResolveStandingPosition(
                new Vector2(arrival.x, arrival.z),
                out destination);
        }

        private float ResolveSurfaceTop(Vector2 worldXZ)
        {
            if (plan.Plateau.Contains(worldXZ))
            {
                return plan.Plateau.Center.y;
            }

            MountainRoadTunnelDescriptor tunnel = plan.Tunnel;
            Vector2 portal = new Vector2(
                tunnel.PortalGroundCenter.x,
                tunnel.PortalGroundCenter.z);
            Vector2 axis = new Vector2(
                tunnel.OutwardAxis.x,
                tunnel.OutwardAxis.z).normalized;
            var right = new Vector2(axis.y, -axis.x);
            Vector2 delta = worldXZ - portal;
            float along = Vector2.Dot(delta, axis);
            if (along <= Epsilon &&
                along >= -tunnel.PhysicalDepth - Epsilon &&
                Mathf.Abs(Vector2.Dot(delta, right)) <=
                tunnel.OpeningWidth * 0.5f + Epsilon)
            {
                return tunnel.PortalGroundCenter.y;
            }

            return ResolveRouteTop(worldXZ);
        }

        private float ResolveRouteTop(Vector2 worldXZ)
        {
            IReadOnlyList<MountainRoadRouteSample> samples =
                plan.Route.Samples;
            float bestDistance = float.PositiveInfinity;
            float bestTop = samples[0].Position.y;
            for (int index = 1; index < samples.Count; index++)
            {
                MountainRoadRouteSample first = samples[index - 1];
                MountainRoadRouteSample second = samples[index];
                var a = new Vector2(first.Position.x, first.Position.z);
                var b = new Vector2(second.Position.x, second.Position.z);
                Vector2 ab = b - a;
                float denominator = ab.sqrMagnitude;
                float t = denominator <= Epsilon
                    ? 0f
                    : Mathf.Clamp01(
                        Vector2.Dot(worldXZ - a, ab) / denominator);
                float distance =
                    (Vector2.Lerp(a, b, t) - worldXZ).sqrMagnitude;
                if (distance >= bestDistance)
                {
                    continue;
                }

                bestDistance = distance;
                bestTop = Mathf.Lerp(
                    first.Position.y,
                    second.Position.y,
                    t);
            }

            return bestTop;
        }
    }

    /// <summary>
    /// The village's teleport ground.
    ///
    /// Simpler than the mountain's, because the village has one shared height
    /// contract: <c>AlpineVillageTerrainSampler.SampleHeight</c> answers for
    /// the lane, the shelves and the slope between them, and it is the same
    /// function the ground mesh was built from. So a landed square stands on
    /// exactly the surface the player can see, with no per-feature special
    /// case to keep in step.
    /// </summary>
    public sealed class CityMapAlpineVillageTeleportGround
        : ICityMapTeleportGround
    {
        /// <summary>
        /// How far back along a place's own route a CHARTED arrival stands.
        ///
        /// The chart carries each plot's `DoorDockPosition`, and a dock is an
        /// interaction pose - `1.1 m` from the threshold, facing it - not a
        /// place to be put down. Arriving on one at the house at the top of
        /// the lane left the hero nose to the door with `1.26 m` of ground in
        /// front of him; he holds forward, the wall takes his whole planar
        /// velocity, and because the gait is weighted by ACHIEVED speed the
        /// walk cycle simply stops. It reads as the animation breaking.
        ///
        /// Standing back along the route the place is reached by fixes it
        /// with no new geometry: the path is authored, it is trodden ground,
        /// and its envelope is already validated clear of every rotated plot
        /// footprint - so this is also the one landing that cannot drop him
        /// inside the spoil heap or the source bowl, which the mask has
        /// permitted ever since the bowl was opened.
        /// </summary>
        public const float ChartedArrivalStandoff = 2.5f;

        /// <summary>
        /// How close a request has to be to a dock to be read as that place
        /// rather than as a bare coordinate.
        ///
        /// Deliberately far tighter than it needs to be for a chart point,
        /// which carries the dock VERBATIM and lands at zero distance. The
        /// number is set by its nearest neighbour instead: the adit's raven
        /// roost is anchored `1.2 m` off the mouth against the dock's `1.1`,
        /// so anything approaching `0.1` would quietly move a bird.
        /// </summary>
        private const float ChartedDockTolerance = 0.02f;

        private readonly AlpineVillagePlan plan;
        private readonly AlpineVillageWalkableArea walkableArea;
        private IReadOnlyList<AlpineVillagePathDescriptor> paths;

        public CityMapAlpineVillageTeleportGround(AlpineVillagePlan plan)
            : this(new AlpineVillageWalkableArea(plan))
        {
        }

        public CityMapAlpineVillageTeleportGround(
            AlpineVillageWalkableArea area)
        {
            walkableArea = area ??
                           throw new ArgumentNullException(nameof(area));
            plan = area.Plan;
        }

        public GameAreaId Area => GameAreaId.AlpineVillage;

        public bool TryResolveStandingPosition(
            Vector2 worldXZ,
            out Vector3 standingPosition)
        {
            standingPosition = default;
            float radius = CityGroundTraversalPlanner.MaximumAgentRadius;
            worldXZ = StandBackFromChartedPlace(worldXZ);
            var probe = new Vector3(worldXZ.x, 0f, worldXZ.y);
            Vector3 candidate = walkableArea.Contains(probe, radius)
                ? probe
                : walkableArea.ClosestPoint(probe, radius);
            var landing = new Vector2(candidate.x, candidate.z);

            // Re-tested at the FULL radius the motor enforces rather than
            // trusted: a square whose only access is a hair outside the mask
            // is not a destination, and its neighbour usually is.
            if (!walkableArea.Contains(
                    new Vector3(landing.x, 0f, landing.y),
                    radius))
            {
                return false;
            }

            standingPosition = new Vector3(
                landing.x,
                AlpineVillageTerrainSampler.SampleHeight(plan, landing) +
                PlayerFactory.GroundedRootOffset,
                landing.y);
            return true;
        }

        /// <summary>
        /// The height is always re-derived, never taken from the arrival. A
        /// village point is authored at whatever height suited the thing it
        /// names - a door threshold, a cable centre - and that is no promise
        /// about the ground under it.
        /// </summary>
        public bool TryClampArrival(Vector3 arrival, out Vector3 destination)
        {
            return TryResolveStandingPosition(
                new Vector2(arrival.x, arrival.z),
                out destination);
        }

        /// <summary>
        /// Turns a request that names a PLACE into a request that names the
        /// ground you look at it from. A bare coordinate is returned
        /// untouched, which is what keeps the roost planner and every other
        /// caller measuring exactly the point they asked about.
        /// </summary>
        private Vector2 StandBackFromChartedPlace(Vector2 worldXZ)
        {
            AlpineVillagePlotDescriptor place = FindChartedPlace(worldXZ);
            if (place == null)
            {
                return worldXZ;
            }

            paths ??= AlpineVillagePathPlanner.Create(plan);
            Vector2 routeEnd = RouteEnd(place);
            for (int index = 0; index < paths.Count; index++)
            {
                AlpineVillagePathDescriptor path = paths[index];
                var end = new Vector2(path.End.x, path.End.z);
                if (Vector2.Distance(end, routeEnd) > ChartedDockTolerance)
                {
                    continue;
                }

                // Back along the route the place is reached by, never past
                // where that route began: the summit's own path is only
                // `0.9 m` long, and overshooting it would put the arrival on
                // ground that has nothing to do with the house.
                var start = new Vector2(path.Start.x, path.Start.z);
                Vector2 back = start - end;
                float length = back.magnitude;
                if (length <= 0.001f)
                {
                    return worldXZ;
                }

                return end + back / length *
                    Mathf.Min(ChartedArrivalStandoff, length);
            }

            return worldXZ;
        }

        /// <summary>
        /// Where the route to a charted place actually arrives.
        ///
        /// For every building that is the plan's door dock - the same point
        /// the chart carries - because that is where its trodden path ends.
        /// The spring is the exception: its plot carries a generic dock in
        /// front of a footprint nobody walks up to, and since the water was
        /// traced its spur has ended on the brook's own approach, the clear
        /// ground in front of the stone catch. Matching the generic dock
        /// against the path ends found no route at all, and an arrival
        /// with no route was put down on the dock itself, with no room to
        /// walk out of - the very thing the standoff exists to prevent.
        /// </summary>
        private Vector2 RouteEnd(AlpineVillagePlotDescriptor place)
        {
            Vector3 end =
                place.Kind == AlpineVillagePlotKind.Spring &&
                plan.Brook != null
                    ? plan.Brook.ApproachPosition
                    : place.DoorDockPosition;
            return new Vector2(end.x, end.z);
        }

        private AlpineVillagePlotDescriptor FindChartedPlace(Vector2 worldXZ)
        {
            for (int index = 0; index < plan.Plots.Count; index++)
            {
                AlpineVillagePlotDescriptor plot = plan.Plots[index];
                var dock = new Vector2(
                    plot.DoorDockPosition.x,
                    plot.DoorDockPosition.z);
                if (Vector2.Distance(dock, worldXZ) <= ChartedDockTolerance)
                {
                    return plot;
                }
            }

            return null;
        }
    }
}
