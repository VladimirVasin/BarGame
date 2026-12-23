using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using UnityEngine;

namespace BarPromenade
{
    public sealed class CityGroundTraversalPlan
    {
        internal CityGroundTraversalPlan(
            IList<Rect> groundRectangles,
            IList<Rect> connectorRectangles,
            IList<Vector2[]> groundPolygons = null,
            IList<Vector2[]> connectorPolygons = null)
        {
            GroundRectangles = new ReadOnlyCollection<Rect>(
                new List<Rect>(groundRectangles));
            ConnectorRectangles = new ReadOnlyCollection<Rect>(
                new List<Rect>(connectorRectangles));
            GroundPolygons = new ReadOnlyCollection<Vector2[]>(
                groundPolygons != null ? new List<Vector2[]>(groundPolygons) : new List<Vector2[]>());
            ConnectorPolygons = new ReadOnlyCollection<Vector2[]>(
                connectorPolygons != null ? new List<Vector2[]>(connectorPolygons) : new List<Vector2[]>());
        }

        public IReadOnlyList<Rect> GroundRectangles { get; }
        public IReadOnlyList<Rect> ConnectorRectangles { get; }
        public IReadOnlyList<Vector2[]> GroundPolygons { get; }
        public IReadOnlyList<Vector2[]> ConnectorPolygons { get; }
    }

    public static class CityGroundTraversalPlanner
    {
        public const float MaximumAgentRadius = 0.35f;

        private const float ConnectorMargin = 0.10f;
        internal const float ConnectorReach =
            (MaximumAgentRadius * 2f) + ConnectorMargin;

        public static CityGroundTraversalPlan CreatePlan(CityLayout layout)
        {
            if (layout == null)
            {
                throw new ArgumentNullException(nameof(layout));
            }

            layout.ValidateOrThrow();
            var eligibleByCell =
                new Dictionary<Vector2Int, CitySurfaceDescriptor>();
            var ground = new List<Rect>();
            var groundPolygons = new List<Vector2[]>();
            for (int index = 0; index < layout.Surfaces.Count; index++)
            {
                CitySurfaceDescriptor surface = layout.Surfaces[index];
                if (surface.Kind != CitySurfaceKind.BuildableGround &&
                    !surface.IsWalkable)
                {
                    continue;
                }

                eligibleByCell.Add(surface.Cell, surface);
                if (layout.RoadGeometry.HasReplannedGround(surface.Cell))
                    groundPolygons.AddRange(layout.RoadGeometry.GetGroundPolygons(surface.Cell));
                else AddRiverClippedGround(layout, surface, ground);
            }

            // The seacoast precinct draws real walkable ground over
            // cells the blueprint marks as water — the mol, the pier
            // and the mouth footbridge all carry a person out past the
            // waterline. A water cell is never walkable, so without
            // this the player is clamped at the water-cell boundary
            // and every deck is sealed behind an invisible box. The
            // open sea itself stays out.
            CitySeacoastPlanner.AppendWalkableFootprints(layout, ground);
            if (layout.EastCove is { } cove) cove.AppendWalkablePatches(groundPolygons);

            var connectors = new List<Rect>();
            var connectorPolygons = new List<Vector2[]>();
            CityRoadGroundBoundaryPlan roadGroundBoundaries =
                CityRoadGroundBoundaryPlanner.Create(layout);
            for (int index = 0;
                 index < roadGroundBoundaries.SafeConnections.Count;
                 index++)
            {
                CityRoadGroundBoundarySpan safe =
                    roadGroundBoundaries.SafeConnections[index];
                if (safe.UsesPhysicalGeometry)
                    connectorPolygons.Add(safe.CreateConnectorPolygon(ConnectorReach));
                else connectors.Add(safe.CreateConnector(ConnectorReach));
                AddParkLawnReach(layout, safe, connectors);
            }

            foreach (KeyValuePair<Vector2Int, CitySurfaceDescriptor> pair
                     in eligibleByCell)
            {
                AddGroundConnection(
                    layout,
                    pair.Key,
                    pair.Value.WorldBounds,
                    Vector2Int.right,
                    eligibleByCell,
                    connectors);
                AddGroundConnection(
                    layout,
                    pair.Key,
                    pair.Value.WorldBounds,
                    Vector2Int.up,
                    eligibleByCell,
                    connectors);
            }

            return new CityGroundTraversalPlan(ground, connectors, groundPolygons, connectorPolygons);
        }

        private static void AddRiverClippedGround(
            CityLayout layout,
            CitySurfaceDescriptor surface,
            ICollection<Rect> destination)
        {
            var patches = new List<Rect> { surface.WorldBounds };
            if (layout.River.IsEnabled)
            {
                for (int segmentIndex = 0;
                     segmentIndex < layout.River.Segments.Count;
                     segmentIndex++)
                {
                    Rect cut = layout.River.Segments[segmentIndex]
                        .WaterBounds;
                    if (!surface.WorldBounds.Overlaps(cut))
                    {
                        continue;
                    }

                    var next = new List<Rect>();
                    for (int patchIndex = 0;
                         patchIndex < patches.Count;
                         patchIndex++)
                    {
                        SubtractRectangle(patches[patchIndex], cut, next);
                    }

                    patches = next;
                }
            }

            CityCanneryPlan cannery = CityCanneryPlan.Create(layout);
            if (cannery != null)
            {
                Rect[] solids = { cannery.ProductionBounds,
                    cannery.World(Rect.MinMaxRect(-.25f,-7f,0f,7f)) };
                foreach (Rect solid in solids)
                {
                    var next = new List<Rect>();
                    foreach (Rect patch in patches) SubtractRectangle(patch,solid,next);
                    patches = next;
                }
            }
            for (int index = 0; index < patches.Count; index++)
            {
                destination.Add(patches[index]);
            }
        }

        internal static void SubtractRectangle(
            Rect source,
            Rect cut,
            ICollection<Rect> destination,
            bool preserveTraversalOverlap = false)
        {
            float xMin = Mathf.Max(source.xMin, cut.xMin);
            float xMax = Mathf.Min(source.xMax, cut.xMax);
            float zMin = Mathf.Max(source.yMin, cut.yMin);
            float zMax = Mathf.Min(source.yMax, cut.yMax);
            if (xMax <= xMin || zMax <= zMin)
            {
                destination.Add(source);
                return;
            }

            AddRect(destination, source.xMin, source.yMin, xMin, source.yMax);
            AddRect(destination, xMax, source.yMin, source.xMax, source.yMax);
            // A walk mask erodes each member rectangle by the body radius.
            // Keep the corner regions overlapping when subtracting a solid:
            // disjoint strips create invisible walls on the cut's extended
            // edges, even many metres away from the actual obstacle.
            float horizontalMin = preserveTraversalOverlap ? source.xMin : xMin;
            float horizontalMax = preserveTraversalOverlap ? source.xMax : xMax;
            AddRect(destination, horizontalMin, source.yMin, horizontalMax, zMin);
            AddRect(destination, horizontalMin, zMax, horizontalMax, source.yMax);
        }

        private static void AddRect(
            ICollection<Rect> destination,
            float xMin,
            float zMin,
            float xMax,
            float zMax)
        {
            if (xMax - xMin > 0.001f && zMax - zMin > 0.001f)
            {
                destination.Add(Rect.MinMaxRect(xMin, zMin, xMax, zMax));
            }
        }

        // A park region's lawn sits further inside its cells than the
        // fixed connector reach, so a gate span needs a strip that runs
        // from the seam all the way onto the lawn.
        private static void AddParkLawnReach(
            CityLayout layout,
            CityRoadGroundBoundarySpan span,
            ICollection<Rect> destination)
        {
            if (span.Surface.Kind != CitySurfaceKind.ParkGround ||
                !TryGetParkLawn(layout, span.Surface.Cell, out Rect lawn))
            {
                return;
            }

            Rect surface = span.Surface.WorldBounds;
            float inward = span.IsHorizontal
                ? Mathf.Sign(surface.center.y - span.FixedCoordinate)
                : Mathf.Sign(surface.center.x - span.FixedCoordinate);
            float lawnEdge = span.IsHorizontal
                ? (inward > 0f ? lawn.yMin : lawn.yMax)
                : (inward > 0f ? lawn.xMin : lawn.xMax);
            float depth = (lawnEdge - span.FixedCoordinate) * inward;
            if (depth <= ConnectorReach)
            {
                return;
            }

            float outerEdge =
                span.FixedCoordinate - (inward * ConnectorReach);
            float innerEdge = lawnEdge + (inward * ConnectorReach);
            destination.Add(span.IsHorizontal
                ? Rect.MinMaxRect(
                    span.MinimumCoordinate,
                    Mathf.Min(outerEdge, innerEdge),
                    span.MaximumCoordinate,
                    Mathf.Max(outerEdge, innerEdge))
                : Rect.MinMaxRect(
                    Mathf.Min(outerEdge, innerEdge),
                    span.MinimumCoordinate,
                    Mathf.Max(outerEdge, innerEdge),
                    span.MaximumCoordinate));
        }

        private static bool TryGetParkLawn(
            CityLayout layout,
            Vector2Int cell,
            out Rect lawn)
        {
            for (int index = 0;
                 index < layout.Park.Regions.Count;
                 index++)
            {
                CityParkRegionPlan region = layout.Park.Regions[index];
                if (region.ContainsCell(cell))
                {
                    lawn = region.WalkableBounds;
                    return true;
                }
            }

            lawn = default;
            return false;
        }

        private static void AddGroundConnection(
            CityLayout layout,
            Vector2Int cell,
            Rect ground,
            Vector2Int direction,
            IReadOnlyDictionary<Vector2Int, CitySurfaceDescriptor>
                eligibleByCell,
            ICollection<Rect> destination)
        {
            Vector2Int neighbourCell = cell + direction;
            if (!eligibleByCell.TryGetValue(
                    neighbourCell,
                out CitySurfaceDescriptor neighbour) ||
                layout.HasRoad(
                    RoadEdge.ForCellFrontage(cell, direction)))
            {
                return;
            }

            CitySurfaceDescriptor surface = eligibleByCell[cell];
            Rect other = neighbour.WorldBounds;
            if (direction.x != 0)
            {
                float minimum = Mathf.Max(ground.yMin, other.yMin);
                float maximum = Mathf.Min(ground.yMax, other.yMax);
                if (maximum <= minimum)
                {
                    return;
                }

                float boundary = (ground.xMax + other.xMin) * 0.5f;
                if (!CityRoadGroundBoundaryPlanner.IsGroundBoundarySafe(
                        layout,
                        surface,
                        neighbour,
                        false,
                        boundary,
                        minimum,
                        maximum))
                {
                    return;
                }

                destination.Add(Rect.MinMaxRect(
                    boundary - ConnectorReach,
                    minimum,
                    boundary + ConnectorReach,
                    maximum));
                return;
            }

            float xMinimum = Mathf.Max(ground.xMin, other.xMin);
            float xMaximum = Mathf.Min(ground.xMax, other.xMax);
            if (xMaximum <= xMinimum)
            {
                return;
            }

            float zBoundary = (ground.yMax + other.yMin) * 0.5f;
            if (!CityRoadGroundBoundaryPlanner.IsGroundBoundarySafe(
                    layout,
                    surface,
                    neighbour,
                    true,
                    zBoundary,
                    xMinimum,
                    xMaximum))
            {
                return;
            }

            destination.Add(Rect.MinMaxRect(
                xMinimum,
                zBoundary - ConnectorReach,
                xMaximum,
                zBoundary + ConnectorReach));
        }

    }

    public sealed class RoadWalkableArea : IWalkableArea
    {
        private const float BoundaryEpsilon = 0.0001f;

        private readonly List<Rect> rectangles = new List<Rect>();
        private readonly List<Rect> exclusions = new List<Rect>();
        private readonly List<Vector2[]> polygonExclusions = new List<Vector2[]>();
        private readonly List<Rect> exclusionBounds = new List<Rect>();
        private PolygonArea.PolygonSpatialIndex exclusionIndex;
        private readonly List<int> nearbyExclusions = new List<int>();
        private readonly ReadOnlyCollection<Rect> readOnlyRectangles;
        private readonly List<Vector2[]> polygons = new List<Vector2[]>();
        private PolygonArea polygonArea;
        private bool polygonAreaDirty = true;
        private SpatialNode[] spatialNodes = Array.Empty<SpatialNode>();
        private int spatialRoot = -1;
        private bool spatialIndexDirty = true;
        private float residentRadius = -1f, ambientRadius = -1f;
        private SpatialBounds[] residentStrips, ambientStrips;
        private int lastStrip = -1;
        private CityTerraceDistrictWalkableArea terraceDistrict;

        public RoadWalkableArea()
        {
            readOnlyRectangles = rectangles.AsReadOnly();
        }

        public RoadWalkableArea(IEnumerable<Rect> xzRectangles)
            : this()
        {
            if (xzRectangles == null)
            {
                throw new ArgumentNullException(nameof(xzRectangles));
            }

            foreach (Rect rectangle in xzRectangles)
            {
                Add(rectangle);
            }
        }

        public IReadOnlyList<Rect> Rectangles => readOnlyRectangles;

        public static RoadWalkableArea FromLayout(CityLayout layout)
        {
            return ForDistrict(layout, CityMountainBoundaryPlanner.Create(layout));
        }

        internal const string ArchiveFile = "walkable.bin";

        internal static RoadWalkableArea ForDistrict(CityLayout layout, CityMountainBoundaryPlan mountain)
        {
            if (!CitySectorArchive.CanRead(layout)) return FromLayout(layout, mountain);
            // Each district can extend its own copy with local doors and temporary obstacles.
            var area = new RoadWalkableArea();
            using var input = CitySectorArchive.Open(ArchiveFile);
            area.rectangles.AddRange(input.ReadArray<Rect>());
            area.exclusions.AddRange(input.ReadArray<Rect>());
            ReadPolygons(area.polygons);
            ReadPolygons(area.polygonExclusions);
            foreach (Vector2[] cut in area.polygonExclusions)
                area.exclusionBounds.Add(CityRoadPolygon.Bounds(cut));
            area.AttachTerraceDistrict(layout);
            return area;

            void ReadPolygons(List<Vector2[]> polygons)
            {
                int count = input.ReadInt32();
                for (int i = 0; i < count; i++) polygons.Add(input.ReadArray<Vector2>());
            }
        }

#if UNITY_EDITOR
        internal void WriteBaked(BinaryWriter writer)
        {
            writer.WriteArray(rectangles.ToArray());
            writer.WriteArray(exclusions.ToArray());
            WritePolygons(polygons);
            WritePolygons(polygonExclusions);

            void WritePolygons(List<Vector2[]> items)
            {
                writer.Write(items.Count);
                foreach (var polygon in items) writer.WriteArray(polygon);
            }
        }
#endif

        public static RoadWalkableArea FromLayout(
            CityLayout layout,
            CityMountainBoundaryPlan mountainPlan)
        {
            if (layout == null)
            {
                throw new ArgumentNullException(nameof(layout));
            }

            if (mountainPlan == null)
            {
                throw new ArgumentNullException(nameof(mountainPlan));
            }

            var area = new RoadWalkableArea();
            foreach (RoadEdge edge in layout.RoadEdges)
            {
                if (!layout.RoadGeometry.IsCurved(edge)) area.Add(layout.GetRoadRect(edge));
                else
                {
                    area.AddPolygons(layout.RoadGeometry.Get(edge).Ribbon(layout.GetTravelWidth(edge)));
                    float half = layout.GetTravelWidth(edge) * .5f;
                    foreach (Vector2Int node in new[] { edge.A, edge.B })
                    {
                        if (layout.RoadGeometry.TryGetJunction(node, out _)) continue;
                        Vector3 position = layout.GetNodeWorldPosition(node);
                        area.Add(new Rect(position.x - half, position.z - half, half * 2f, half * 2f));
                    }
                }
            }
            foreach (CityRoadJunction junction in layout.RoadGeometry.Junctions)
                area.AddPolygons(junction.RoadPolygons);
            if (layout.SpatialPlan.IsCompactCoastal)
            {
                // Compact City widens walking ground beyond the retained
                // traffic corridor. Use its actual polygons rather than a
                // second road-width estimate; the courtyard selection avoids
                // the crosswalk/driveway route-planning cycle.
                CityStreetSurfacePlan pavement = CityStreetSurfacePlanner.CreateCourtyardPaving(layout);
                foreach (Rect rectangle in pavement.SidewalkWalkableRectangles) area.Add(rectangle);
                area.AddPolygons(pavement.CurvedSidewalkPolygons);
            }
            CityGroundTraversalPlan groundTraversal =
                CityGroundTraversalPlanner.CreatePlan(layout);
            area.AddPolygons(groundTraversal.GroundPolygons);
            area.AddPolygons(groundTraversal.ConnectorPolygons);
            foreach (CityMountainRidgeDescriptor ridge in mountainPlan.Ridges)
                if (ridge.HeadlandVerge != null) area.AddPolygons(ridge.HeadlandWalkableTriangles());
            for (int index = 0;
                 index < groundTraversal.GroundRectangles.Count;
                 index++)
            {
                area.Add(groundTraversal.GroundRectangles[index]);
            }

            for (int index = 0;
                 index < groundTraversal.ConnectorRectangles.Count;
                 index++)
            {
                area.Add(groundTraversal.ConnectorRectangles[index]);
            }

            if (layout.Park.IsEnabled)
            {
                for (int regionIndex = 0;
                     regionIndex < layout.Park.Regions.Count;
                     regionIndex++)
                {
                    area.Add(
                        layout.Park.Regions[regionIndex].WalkableBounds);
                }
            }

            if (layout.River.IsEnabled)
            {
                for (int promenadeIndex = 0;
                     promenadeIndex < layout.River.Promenades.Count;
                     promenadeIndex++)
                {
                    CityRiverPromenadeDescriptor promenade =
                        layout.River.Promenades[promenadeIndex];
                    area.Add(promenade.Bounds);
                    float seamX = promenade.WestBank
                        ? promenade.Bounds.xMin
                        : promenade.Bounds.xMax;
                    float halfConnector =
                        CityGroundTraversalPlanner.ConnectorReach;
                    area.Add(Rect.MinMaxRect(
                        seamX - halfConnector,
                        promenade.Bounds.yMin,
                        seamX + halfConnector,
                        promenade.Bounds.yMax));
                }

                for (int landingIndex = 0;
                     landingIndex < layout.River.Landings.Count;
                     landingIndex++)
                {
                    CityRiverLandingDescriptor landing =
                        layout.River.Landings[landingIndex];
                    area.Add(landing.StairBounds);
                    area.Add(landing.PlatformBounds);
                }

                if (mountainPlan.HasRiverCave)
                {
                    // The cave approaches ABUT the city promenades at the
                    // fringe line. Abutting rects do not union for a
                    // non-zero radius (a point must sit radius-inside one
                    // single rect), so without a bridging seam the walk
                    // south clamps 0.32 m short of the line — an invisible
                    // wall exactly where the new area begins. Same idiom
                    // as the promenade↔road seam strip above.
                    float caveSeamReach =
                        CityGroundTraversalPlanner.ConnectorReach;
                    Rect westApproach =
                        mountainPlan.RiverCave.WestPromenadeBounds;
                    Rect eastApproach =
                        mountainPlan.RiverCave.EastPromenadeBounds;
                    area.Add(westApproach);
                    area.Add(eastApproach);
                    area.Add(Rect.MinMaxRect(
                        westApproach.xMin,
                        westApproach.yMax - caveSeamReach,
                        westApproach.xMax,
                        westApproach.yMax + caveSeamReach));
                    area.Add(Rect.MinMaxRect(
                        eastApproach.xMin,
                        eastApproach.yMax - caveSeamReach,
                        eastApproach.xMax,
                        eastApproach.yMax + caveSeamReach));

                    // The sloped forefield shoulders flanking the banks
                    // are real collidered ground continuous with the
                    // fringe yards - without them in the mask the whole
                    // promenade extension had an invisible wall along
                    // its outer edge, sealing the walk from the
                    // embankment onto the yards' land. Each shoulder
                    // needs its own seams: to the promenade beside it
                    // and to the yard ground it abuts.
                    Rect approach =
                        mountainPlan.RiverCave.ApproachBounds;
                    Rect westShoulder = Rect.MinMaxRect(
                        approach.xMin,
                        approach.yMin,
                        mountainPlan.RiverCave.WestBankBounds.xMin,
                        approach.yMax);
                    Rect eastShoulder = Rect.MinMaxRect(
                        mountainPlan.RiverCave.EastBankBounds.xMax,
                        approach.yMin,
                        approach.xMax,
                        approach.yMax);
                    area.Add(westShoulder);
                    area.Add(eastShoulder);
                    AddVerticalSeam(
                        area,
                        westShoulder.xMax,
                        approach.yMin,
                        approach.yMax,
                        caveSeamReach);
                    AddVerticalSeam(
                        area,
                        westShoulder.xMin,
                        approach.yMin,
                        approach.yMax,
                        caveSeamReach);
                    AddVerticalSeam(
                        area,
                        eastShoulder.xMin,
                        approach.yMin,
                        approach.yMax,
                        caveSeamReach);
                    AddVerticalSeam(
                        area,
                        eastShoulder.xMax,
                        approach.yMin,
                        approach.yMax,
                        caveSeamReach);
                    area.Add(Rect.MinMaxRect(
                        westShoulder.xMin,
                        westShoulder.yMax - caveSeamReach,
                        westShoulder.xMax,
                        westShoulder.yMax + caveSeamReach));
                    area.Add(Rect.MinMaxRect(
                        eastShoulder.xMin,
                        eastShoulder.yMax - caveSeamReach,
                        eastShoulder.xMax,
                        eastShoulder.yMax + caveSeamReach));
                }
            }

            if (mountainPlan.HasTunnel)
            {
                AddTunnelWalkableCorridor(area, mountainPlan.Tunnel);
            }

            for (int accessIndex = 0;
                 accessIndex < layout.OpenAreaAccesses.Count;
                 accessIndex++)
            {
                CityOpenAreaAccessDescriptor access =
                    layout.OpenAreaAccesses[accessIndex];
                if (area.Contains(
                        access.Center,
                        CityGroundTraversalPlanner.MaximumAgentRadius))
                {
                    area.Add(access.ApproachBounds);
                }
            }

            for (int pointIndex = 0;
                 pointIndex < layout.DistrictPointsOfInterest.Count;
                 pointIndex++)
            {
                CityDistrictPointOfInterestDescriptor point =
                    layout.DistrictPointsOfInterest[pointIndex];
                if (point.Kind == CityDistrictPointOfInterestKind.IndustrialCannery)
                {
                    CityCanneryPlan cannery = CityCanneryPlan.Create(layout);
                    if (cannery != null)
                    {
                        foreach (Rect rect in cannery.PublicRectangles) area.Add(rect);
                        area.Add(cannery.StreetOpening);
                    }
                    else area.Add(point.PublicBounds);
                }
                else area.Add(point.PublicBounds);
                for (int accessIndex = 0;
                     accessIndex < point.Accesses.Count;
                     accessIndex++)
                {
                    CityDistrictPointOfInterestAccessDescriptor access =
                        point.Accesses[accessIndex];
                    if (area.Contains(
                            access.Center,
                            CityGroundTraversalPlanner
                                .MaximumAgentRadius))
                    {
                        area.Add(access.ApproachBounds);
                    }
                }
            }

            for (int stairIndex = 0;
                 stairIndex < layout.ElevationPlan.SignatureStairs.Count;
                 stairIndex++)
            {
                CityElevationStairPlacement placement =
                    CityElevationStairPlacementPlanner.Create(
                        layout,
                        layout.ElevationPlan.SignatureStairs[stairIndex]);
                area.Add(placement.GroundCutFootprint);
            }

            CityEastExitPlan eastExit = CityEastExitPlanner.Create(layout);
            if (eastExit.IsEnabled)
            {
                area.Add(eastExit.RoadBounds);
                // The public forefield is one continuous piece of real land.
                // Cell-sized street connectors alone leave radius holes at
                // their T-junctions with the ground-cell connectors. Cover
                // this entire visible approach, then cut the actual solids.
                area.Add(Rect.MinMaxRect(eastExit.ApproachStart.x - CityGroundTraversalPlanner.ConnectorReach,
                    eastExit.YardBounds.yMin, eastExit.CheckpointPosition.x,
                    eastExit.NorthYardBounds.yMax));
                // Contains erodes each rectangle by the agent radius. Two
                // touching asphalt footprints therefore need the same overlap
                // connector as the city's other traversable ground seams.
                AddVerticalSeam(area, eastExit.ApproachStart.x,
                    eastExit.RoadBounds.yMin, eastExit.RoadBounds.yMax,
                    CityGroundTraversalPlanner.ConnectorReach);
                area.Exclude(eastExit.ClosedGroundBounds);
                area.Exclude(eastExit.InlandClosedBounds);
                if (eastExit.ShoreFootprint.width > 0f) area.Exclude(eastExit.ShoreFootprint);
                area.Exclude(eastExit.BoothBounds);
            }
            var courtyardCells = new HashSet<Vector2Int>();
            foreach (CityCourtyardBlock block in layout.CourtyardBlocks)
                courtyardCells.Add(block.Cell);
            foreach (BuildingLot lot in layout.BuildingMasses)
                if (lot.HasBuilding && (lot.HasFacadeRotation || courtyardCells.Contains(lot.Cell)))
                    area.ExcludePolygons(lot.CreateCollisionPolygons());
            if (layout.SpatialPlan.IsCompactCoastal)
                foreach (Rect footprint in CityCoastalInfrastructurePlan.ForLayout(layout).SolidFootprints)
                    area.Exclude(footprint);
            CityLaundryPlan laundry = CityLaundryPlan.ForLayout(layout);
            if (laundry.IsEnabled)
            {
                foreach (Rect floor in laundry.WalkableFootprints) area.Add(floor);
                foreach (Rect solid in laundry.SolidFootprints) area.Exclude(solid);
            }
            CityDogParkPlan dogPark = CityDogParkPlan.ForLayout(layout);
            if (dogPark.IsEnabled)
            {
                foreach (Rect floor in dogPark.WalkableFootprints) area.Add(floor);
                foreach (Rect solid in dogPark.SolidFootprints) area.Exclude(solid);
            }
            foreach (Bounds solid in CityResidentialCourtyardPlan.ForLayout(layout).CollisionBounds)
                area.Exclude(Rect.MinMaxRect(solid.min.x, solid.min.z, solid.max.x, solid.max.z));
            // Streets, courts and earth form one union before capsule erosion.
            // Adjoining soil is physical terrain, not an invisible road fence.
            area.AddPolygons(CityHillsideGroundPlan.ForLayout(layout).WalkablePolygons);
            if (RidgeGaragePlan.ForLayout(layout) is { } garage)
            {
                area.Add(garage.Shell); area.Add(garage.Stair);
                area.Add(garage.Apron); area.Add(garage.UpperPath);
            }
            var hillsideStreets = CityHillsideStreetPlan.ForLayout(layout).Routes;
            foreach (CityHillsideStreetRoute route in hillsideStreets)
                area.AddPolygons(route.WalkablePolygons);
            if (hillsideStreets.Count != 0)
            {
                // Curbside shelters stand on surveyed ground outside the switchback
                // pavement. Admit their reserved aprons so a full player capsule
                // can leave the footway, reach the bench and return to either door.
                // Upstream routing already owns their XZ footprint. The final
                // grounding pass only rebases the poles against the built street.
                var service = CityDistrictBusPlanner.CreateRoadRouting(layout);
                foreach (var stop in CityBusNetworkFurniture.Stops(service))
                {
                    if (stop.RoadEdge.A != stop.RoadEdge.B) continue;
                    area.Add(CityBusPlatformClearance.PassengerAccess(stop.Position, stop.Forward,
                        stop.ShelterPosition, stop.RoadsideForward));
                }
            }
            var quarter = CityHillsideQuarterPlan.ForLayout(layout);
            area.ExcludePolygons(quarter.ExposedRavinePolygons);
            foreach (var link in quarter.Links)
                area.AddPolygons(new[] { CityRoadPolygon.Rectangle(link.Bounds) });
            var hillsideAccess = CityHillsideAccessPlan.ForLayout(layout);
            foreach (var stair in hillsideAccess.Shortcuts) area.Add(stair.Bounds);
            foreach (var wall in hillsideAccess.PassageWalls) area.Exclude(wall);
            foreach (var stair in hillsideAccess.Passages)
            {
                foreach (Rect piece in stair.WalkableBounds) area.Add(piece);
                if (stair.Id != RidgePassagePlan.Gallery) continue;
                var bench = RidgePassageWorld.Bench(stair);
                area.Exclude(new Rect(bench.x - .95f, bench.z - .35f, 1.9f, .70f));
            }
            if (hillsideAccess.GableCourt is { } gable)
                foreach (Rect piece in gable.WalkableBounds) area.Add(piece);
            foreach (var stair in CityServiceStairPlan.Lowland(layout))
                foreach (Rect piece in stair.WalkableBounds) area.Add(piece);
            foreach (var walk in RidgeFootPlan.For(layout))
            {
                area.AddPolygons(walk.Paving);
                area.ExcludePolygons(walk.Rails);
            }
            foreach (var stair in hillsideAccess.Transfers) area.Add(stair.Bounds);
            if (hillsideAccess.SharedCourt != null)
                foreach (Rect piece in hillsideAccess.SharedCourt.WalkableBounds) area.Add(piece);
            foreach (CityHillsideBuilding building in CityHillsideNeighborhoodPlan.ForLayout(layout).AllBuildings)
            {
                // Both halves of the entrance share their full-width seam. The
                // last courts lie beyond the road ribbons' spatial envelope.
                area.AddPolygons(new[] { CityRoadPolygon.Rectangle(building.ApproachBounds),
                    CityRoadPolygon.Rectangle(building.CourtBounds) });
                area.ExcludePolygons(building.EntryRailFootprints);
            }
            foreach (CityKioskSitePlan kiosk in CityKioskSites.ForLayout(layout).Sites)
            {
                // Eroded mask members must overlap by a capsule diameter.
                // The overlap is on the existing paved sidewalk at the same height.
                area.AddPolygons(kiosk.WalkableApronPolygons);
                area.ExcludePolygons(new[] { kiosk.Footprint });
                if (kiosk.DistrictCourt is { } districtCourt)
                {
                    area.AddPolygons(districtCourt.Floors);
                    area.AddPolygons(new[] { districtCourt.Entrance });
                    foreach (Rect solid in districtCourt.Obstacles) area.Exclude(solid);
                }
                if (kiosk is RidgeKioskSitePlan { Court: { } court } ridgeKiosk)
                {
                    foreach (Rect floor in court.WalkableFloors) area.Add(floor);
                    area.ExcludePolygons(court.Solids);
                    if (ridgeKiosk.StreetLampFootprint is { } pole) area.Exclude(pole);
                }
            }
            if (RidgeRavinePlan.ForLayout(layout) is { } ruin)
            {
                area.AddPolygons(ruin.Floors);
                area.ExcludePolygons(ruin.Solids);
            }
            if (RidgeCellarPlan.ForLayout(layout) is { } cellars)
                area.ExcludePolygons(new[] { cellars.LaneLampBase });
            if (TheaterPlan.ForLayout(layout) is { } theater) area.Exclude(theater.Footprint);
            if (RidgeMotelPlan.ForLayout(layout) is { } motel)
            {
                area.Add(motel.Court);
                area.Exclude(motel.Shell);
                area.Exclude(motel.Office);
            }
            if (RidgeParkingPlan.ForLayout(layout) is { } parking)
            {
                area.Add(parking.SurfaceBounds);
                foreach (var curb in parking.Curbs) area.Exclude(curb);
                foreach (var lamp in parking.Lamps)
                {
                    var pole = CityStaticCollisionBuilder.CreateLowerPoleBounds(lamp.Position);
                    area.Exclude(Rect.MinMaxRect(pole.min.x, pole.min.z, pole.max.x, pole.max.z));
                }
                Vector3 car = parking.ParkedPosition(RidgeParkingPlan.OccupiedBay);
                area.Exclude(new Rect(car.x - 1.04f, car.z - 2.522f, 2.08f, 5.044f));
            }
            foreach (DistrictParkingPlan site in DistrictParkingPlan.ForLayout(layout))
            {
                foreach (var floor in site.Surfaces) area.Add(floor);
                foreach (var curb in site.Curbs) area.Exclude(curb);
                foreach (var lamp in site.Lamps)
                {
                    Bounds pole = CityStaticCollisionBuilder.CreateLowerPoleBounds(lamp.Position);
                    area.Exclude(Rect.MinMaxRect(pole.min.x, pole.min.z, pole.max.x, pole.max.z));
                }
            }
            if (CityPawnshopPlan.TryCreate(layout, out var pawnshop))
                area.ExcludePolygons(new[] { pawnshop.Footprint });
            area.ExcludePolygons(CityGlassReturnSitePlan.ForLayout(layout).SolidPolygons);
            area.ExcludePolygons(CityCobblerSitePlan.ForLayout(layout).SolidPolygons);
            // Final furniture samples the completed earth; never make its raw
            // level-pad recipe depend on this mask. Oriented footprints keep
            // the sit/stand and utility docks clear beside diagonal benches.
            area.ExcludePolygons(CityHillsideFurniturePlan.ForLayout(layout).SolidPolygons);
            var benchTerrace=CityPawnshopBenchTerracePlan.ForLayout(layout);
            var pawnshopDescent=CityPawnshopDescentPlan.ForLayout(layout);
            if(pawnshopDescent.IsEnabled)
            {
                area.AddPolygons(pawnshopDescent.SurfacePolygons);
                area.ExcludePolygons(pawnshopDescent.SolidPolygons);
            }
            if(benchTerrace.IsEnabled)
            {
                area.AddPolygons(benchTerrace.Footprints);
                area.ExcludePolygons(benchTerrace.DecorationSolidPolygons);
            }
            area.ExcludePolygons(CityHillsideBenchPocketPlan.ForLayout(layout).SolidPolygons);
            area.AttachTerraceDistrict(layout);
            return area;
        }

        private static void AddTunnelWalkableCorridor(
            RoadWalkableArea area,
            CityMountainTunnelDescriptor tunnel)
        {
            if (tunnel.WalkableDepth <= 0f)
            {
                return;
            }

            Vector3 axis = tunnel.Axis;
            axis.y = 0f;
            axis.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, axis).normalized;
            float halfWidth = tunnel.OpeningWidth * 0.5f;
            float seamReach = CityGroundTraversalPlanner.ConnectorReach;
            Vector3 start = tunnel.PortalGroundCenter - axis * seamReach;
            Vector3 end = tunnel.PortalGroundCenter +
                          axis * tunnel.WalkableDepth;
            Vector3 firstLeft = start - right * halfWidth;
            Vector3 firstRight = start + right * halfWidth;
            Vector3 lastLeft = end - right * halfWidth;
            Vector3 lastRight = end + right * halfWidth;
            area.Add(Rect.MinMaxRect(
                Mathf.Min(
                    Mathf.Min(firstLeft.x, firstRight.x),
                    Mathf.Min(lastLeft.x, lastRight.x)),
                Mathf.Min(
                    Mathf.Min(firstLeft.z, firstRight.z),
                    Mathf.Min(lastLeft.z, lastRight.z)),
                Mathf.Max(
                    Mathf.Max(firstLeft.x, firstRight.x),
                    Mathf.Max(lastLeft.x, lastRight.x)),
                Mathf.Max(
                    Mathf.Max(firstLeft.z, firstRight.z),
                    Mathf.Max(lastLeft.z, lastRight.z))));
        }

        private static void AddVerticalSeam(
            RoadWalkableArea area,
            float x,
            float zMin,
            float zMax,
            float reach)
        {
            area.Add(Rect.MinMaxRect(
                x - reach,
                zMin,
                x + reach,
                zMax));
        }

        public void Add(Rect xzRectangle)
        {
            float xMin = Mathf.Min(xzRectangle.xMin, xzRectangle.xMax);
            float xMax = Mathf.Max(xzRectangle.xMin, xzRectangle.xMax);
            float zMin = Mathf.Min(xzRectangle.yMin, xzRectangle.yMax);
            float zMax = Mathf.Max(xzRectangle.yMin, xzRectangle.yMax);
            if (!IsFinite(xMin) || !IsFinite(xMax) ||
                !IsFinite(zMin) || !IsFinite(zMax) ||
                xMax <= xMin || zMax <= zMin)
            {
                throw new ArgumentException(
                    "Walkable rectangles must have finite positive dimensions.",
                    nameof(xzRectangle));
            }

            var pieces = new List<Rect> { Rect.MinMaxRect(xMin, zMin, xMax, zMax) };
            foreach (Rect exclusion in exclusions)
            {
                var next = new List<Rect>();
                foreach (Rect piece in pieces)
                    CityGroundTraversalPlanner.SubtractRectangle(piece, exclusion, next, true);
                pieces = next;
            }
            foreach (Rect piece in pieces)
            {
                if (!TouchesPolygonExclusion(piece)) rectangles.Add(piece);
                else AddPolygonWithExclusions(CityRoadPolygon.Rectangle(piece));
            }
            spatialIndexDirty = true;
            polygonAreaDirty = true;
        }

        public void AddPolygons(IEnumerable<Vector2[]> footprints)
        {
            if (footprints == null) throw new ArgumentNullException(nameof(footprints));
            foreach (Vector2[] polygon in footprints)
            {
                if (polygon == null || polygon.Length < 3) throw new ArgumentException("A walkable polygon needs three vertices.");
                AddPolygonWithExclusions((Vector2[])polygon.Clone());
            }
            polygonAreaDirty = true;
        }

        public void ExcludePolygons(IEnumerable<Vector2[]> footprints)
        {
            if (footprints == null) throw new ArgumentNullException(nameof(footprints));
            foreach (Vector2[] footprint in footprints)
            {
                if (footprint == null || footprint.Length < 3)
                    throw new ArgumentException("An exclusion polygon needs three vertices.", nameof(footprints));
                Vector2[] cut = CityRoadPolygon.CounterClockwise((Vector2[])footprint.Clone());
                foreach (Vector2 point in cut)
                    if (!IsFinite(point.x) || !IsFinite(point.y))
                        throw new ArgumentException("An exclusion polygon must have finite vertices.", nameof(footprints));
                polygonExclusions.Add(cut);
                Rect bounds = CityRoadPolygon.Bounds(cut);
                exclusionBounds.Add(bounds);
                exclusionIndex = null;
                var retainedRectangles = new List<Rect>();
                var sourcePolygons = new List<Vector2[]>(polygons);
                foreach (Rect rectangle in rectangles)
                    if (bounds.Overlaps(rectangle)) sourcePolygons.Add(CityRoadPolygon.Rectangle(rectangle));
                    else retainedRectangles.Add(rectangle);
                rectangles.Clear(); rectangles.AddRange(retainedRectangles);
                polygons.Clear();
                foreach (Vector2[] polygon in sourcePolygons)
                    if (bounds.Overlaps(CityRoadPolygon.Bounds(polygon)))
                        polygons.AddRange(CityRoadPolygon.Subtract(polygon, cut));
                    else polygons.Add(polygon);
            }
            spatialIndexDirty = true;
            polygonAreaDirty = true;
        }

        private bool TouchesPolygonExclusion(Rect bounds)
        {
            foreach (Rect cut in exclusionBounds)
                if (bounds.Overlaps(cut)) return true;
            return false;
        }

        private void AddPolygonWithExclusions(Vector2[] polygon)
        {
            var pieces = new List<Vector2[]> { polygon };
            for (int i = 0; i < polygonExclusions.Count; i++)
            {
                var next = new List<Vector2[]>();
                foreach (Vector2[] piece in pieces)
                    if (CityRoadPolygon.Bounds(piece).Overlaps(exclusionBounds[i]))
                        next.AddRange(CityRoadPolygon.Subtract(piece, polygonExclusions[i]));
                    else next.Add(piece);
                pieces = next;
            }
            polygons.AddRange(pieces);
        }

        private void EnsureExclusionIndex()
        {
            if (exclusionIndex != null || polygonExclusions.Count == 0) return;
            exclusionIndex = new PolygonArea.PolygonSpatialIndex(exclusionBounds.ToArray());
            nearbyExclusions.Capacity = exclusionBounds.Count;
        }

        // Called only with exclusive access to an unpublished district. The
        // first pedestrian may ask for a polygon even if the player's spawn
        // and every preceding containment test hit a rectangle.
        internal void PrepareDistrictQueries()
        {
            EnsureExclusionIndex();
            EnsureSpatialIndex();
            EnsurePolygonArea();
        }

        private bool IsPolygonExcluded(Vector2 point, float radius)
        {
            if (polygonExclusions.Count == 0) return false;
            EnsureExclusionIndex();
            exclusionIndex.Collect(QueryBounds(point, radius), nearbyExclusions);
            float squared = Mathf.Max(0f, radius - BoundaryEpsilon);
            squared *= squared;
            foreach (int index in nearbyExclusions)
            {
                Rect bounds = exclusionBounds[index];
                bounds.xMin -= radius; bounds.xMax += radius;
                bounds.yMin -= radius; bounds.yMax += radius;
                if (point.x < bounds.xMin || point.x > bounds.xMax ||
                    point.y < bounds.yMin || point.y > bounds.yMax) continue;
                Vector2[] polygon = polygonExclusions[index];
                if (CityRoadPolygon.Contains(polygon, point)) return true;
                for (int i = 0; i < polygon.Length; i++)
                {
                    Vector2 first = polygon[i], last = polygon[(i + 1) % polygon.Length];
                    Vector2 delta = last - first;
                    float amount = delta.sqrMagnitude > .000001f
                        ? Mathf.Clamp01(Vector2.Dot(point - first, delta) / delta.sqrMagnitude) : 0f;
                    if ((point - first - delta * amount).sqrMagnitude < squared) return true;
                }
            }
            return false;
        }

        private static Rect QueryBounds(Vector2 point, float reach)
        {
            // Allow rounding when converting between expanded rectangles and expanded queries.
            float padding = .001f + (Mathf.Abs(point.x) + Mathf.Abs(point.y) + reach) * .000001f;
            return new Rect(point - Vector2.one * (reach + padding), Vector2.one * (2f * (reach + padding)));
        }

        internal void Exclude(Rect footprint)
        {
            exclusions.Add(footprint);
            var pieces = new List<Rect>();
            foreach (Rect rectangle in rectangles)
                CityGroundTraversalPlanner.SubtractRectangle(rectangle, footprint, pieces, true);
            rectangles.Clear();
            rectangles.AddRange(pieces);
            spatialIndexDirty = true;
            polygonAreaDirty = true;
        }

        public bool Contains(Vector3 position, float radius = 0f)
        {
            ValidateRadius(radius);
            return terraceDistrict != null && terraceDistrict.IsNear(position, radius)
                ? terraceDistrict.Contains(position, radius) : ContainsBase(position, radius);
        }

        internal void AttachTerraceDistrict(CityLayout layout)
        {
            CityTerraceDistrictPlan terraces = CityTerraceDistrictPlan.ForLayout(layout);
            if (terraces.IsEnabled)
                terraceDistrict = new CityTerraceDistrictWalkableArea(layout, terraces, this);
        }

        internal void PreparePedestrianStrips(float resident, float ambient)
        {
            ValidateRadius(resident);
            ValidateRadius(ambient);
            residentRadius = resident;
            ambientRadius = ambient;
            spatialIndexDirty = true;
        }

        // A successful ground probe can still require a terrace sweep for height
        // and contact. On flat ground Constrain would only repeat Contains.
        internal Vector3 ConstrainContainedStep(Vector3 from, Vector3 to, float radius) =>
            terraceDistrict != null && terraceDistrict.IntersectsMove(from, to, radius)
                ? terraceDistrict.Constrain(from, to, radius) : to;

        internal bool ContainsBase(Vector3 position, float radius = 0f)
        {
            ValidateRadius(radius);
            if (!IsFinite(position.x) || !IsFinite(position.z)) return false;
            if (IsPolygonExcluded(new Vector2(position.x, position.z), radius)) return false;
            EnsureSpatialIndex();
            var strips = radius == residentRadius ? residentStrips : radius == ambientRadius ? ambientStrips : null;
            if (strips != null && lastStrip >= 0 && strips[lastStrip].Contains(position.x, position.z, BoundaryEpsilon))
                return true;
            return (spatialRoot >= 0 &&
                   Contains(
                       spatialRoot,
                       position.x,
                       position.z,
                       radius,
                       strips)) || ContainsPolygons(position, radius);
        }

        private bool Contains(
            int nodeIndex,
            float x,
            float z,
            float radius,
            SpatialBounds[] strips)
        {
            SpatialNode node = spatialNodes[nodeIndex];
            if (!node.Bounds.Contains(x, z, BoundaryEpsilon))
            {
                return false;
            }

            if (node.IsLeaf)
            {
                if (strips != null)
                {
                    if (!strips[node.RectangleIndex].Contains(x, z, BoundaryEpsilon)) return false;
                    lastStrip = node.RectangleIndex;
                    return true;
                }
                return Contains(
                    rectangles[node.RectangleIndex],
                    x,
                    z,
                    radius);
            }

            return Contains(node.LeftChild, x, z, radius, strips) ||
                   Contains(node.RightChild, x, z, radius, strips);
        }

        public Vector3 Constrain(
            Vector3 currentPosition,
            Vector3 desiredPosition,
            float radius = 0f)
        {
            ValidateRadius(radius);
            if (terraceDistrict != null && terraceDistrict.IntersectsMove(currentPosition, desiredPosition, radius))
                return terraceDistrict.Constrain(currentPosition, desiredPosition, radius);
            if (Contains(desiredPosition, radius))
            {
                return desiredPosition;
            }

            var xOnly = new Vector3(
                desiredPosition.x,
                desiredPosition.y,
                currentPosition.z);
            var zOnly = new Vector3(
                currentPosition.x,
                desiredPosition.y,
                desiredPosition.z);
            bool canMoveX = Contains(xOnly, radius);
            bool canMoveZ = Contains(zOnly, radius);
            if (canMoveX && canMoveZ)
            {
                return (xOnly - desiredPosition).sqrMagnitude <=
                       (zOnly - desiredPosition).sqrMagnitude
                    ? xOnly
                    : zOnly;
            }

            if (canMoveX)
            {
                return xOnly;
            }

            if (canMoveZ)
            {
                return zOnly;
            }

            EnsurePolygonArea();
            if (polygonArea != null && polygonArea.Contains(new Vector2(currentPosition.x, currentPosition.z), radius))
            {
                Vector3 projected = ClosestPoint(desiredPosition, radius, currentPosition);
                float requested = new Vector2(desiredPosition.x - currentPosition.x,
                    desiredPosition.z - currentPosition.z).magnitude;
                if (Contains(projected, radius) && new Vector2(projected.x - currentPosition.x,
                    projected.z - currentPosition.z).magnitude <= requested + BoundaryEpsilon) return projected;
            }

            var stationary = new Vector3(
                currentPosition.x,
                desiredPosition.y,
                currentPosition.z);
            if (Contains(stationary, radius))
            {
                return stationary;
            }

            return ClosestPoint(desiredPosition, radius, stationary);
        }

        public Vector3 ClosestPoint(Vector3 position, float radius = 0f)
        {
            ValidateRadius(radius);
            if (terraceDistrict != null)
                return terraceDistrict.ClosestPoint(position, radius);
            return ClosestPoint(position, radius, position);
        }

        internal Vector3 ClosestPointBase(Vector3 position, float radius) => ClosestPoint(position, radius, position);

        private Vector3 ClosestPoint(
            Vector3 position,
            float radius,
            Vector3 fallback)
        {
            if (!IsFinite(position.x) ||
                !IsFinite(position.y) ||
                !IsFinite(position.z))
            {
                return ClosestPointLinear(position, radius, fallback);
            }

            EnsureSpatialIndex();

            bool found = false;
            float bestDistance = float.PositiveInfinity;
            Vector3 best = fallback;
            int bestRectangleIndex = int.MaxValue;
            if (spatialRoot >= 0) FindClosestPoint(
                spatialRoot,
                position,
                radius,
                ref found,
                ref bestDistance,
                ref bestRectangleIndex,
                ref best);
            if (bestDistance == 0f) return best;
            EnsurePolygonArea();
            if (polygonArea != null && polygonArea.TryClosest(
                new Vector2(position.x, position.z), radius, bestDistance, out Vector2 polygonPoint) &&
                !IsPolygonExcluded(polygonPoint, radius) && !IsRectangleExcluded(polygonPoint, radius))
                return new Vector3(polygonPoint.x, position.y, polygonPoint.y);
            return found ? best : fallback;
        }

        private bool ContainsPolygons(Vector3 position, float radius)
        {
            EnsurePolygonArea();
            var point = new Vector2(position.x, position.z);
            return polygonArea != null && polygonArea.Contains(point, radius) && !IsRectangleExcluded(point, radius);
        }

        private bool IsRectangleExcluded(Vector2 point, float radius)
        {
            foreach (Rect exclusion in exclusions)
            {
                Vector2 nearest = new Vector2(Mathf.Clamp(point.x, exclusion.xMin, exclusion.xMax),
                    Mathf.Clamp(point.y, exclusion.yMin, exclusion.yMax));
                if (exclusion.Contains(point) || (nearest - point).sqrMagnitude < radius * radius) return true;
            }
            return false;
        }

        private void EnsurePolygonArea()
        {
            if (!polygonAreaDirty) return;
            polygonAreaDirty = false;
            if (polygons.Count == 0) { polygonArea = null; return; }
            var merged = new List<Vector2[]>(polygons.Count + rectangles.Count);
            merged.AddRange(polygons);
            Rect bounds = CityRoadPolygon.Bounds(polygons[0]);
            foreach (Vector2[] polygon in polygons)
            {
                Rect next = CityRoadPolygon.Bounds(polygon);
                bounds = Rect.MinMaxRect(Mathf.Min(bounds.xMin, next.xMin), Mathf.Min(bounds.yMin, next.yMin),
                    Mathf.Max(bounds.xMax, next.xMax), Mathf.Max(bounds.yMax, next.yMax));
            }
            bounds.xMin -= 1f; bounds.xMax += 1f; bounds.yMin -= 1f; bounds.yMax += 1f;
            foreach (Rect rect in rectangles) if (bounds.Overlaps(rect)) merged.Add(CityRoadPolygon.Rectangle(rect));
            polygonArea = new PolygonArea(merged);
        }

        // Erode the union boundary, not each ribbon quad: its shared miter seams
        // carry a whole body and must never become invisible navigation walls.
        private sealed class PolygonArea
        {
            private readonly List<Vector2[]> pieces;
            private readonly List<(Vector2 A, Vector2 B)> boundary = new List<(Vector2, Vector2)>();
            private readonly PolygonSpatialIndex pieceIndex;
            private readonly PolygonSpatialIndex boundaryIndex;
            private readonly List<int> nearbyPieces;
            private readonly List<int> nearbyBoundary = new List<int>();
            private readonly (int Start, int Count, float Radius)[] insetCache;
            private readonly Vector2[] insetVertices;
            private readonly List<Vector2> clipA, clipB;
            public PolygonArea(List<Vector2[]> pieces)
            {
                this.pieces = pieces;
                var pieceBounds = new Rect[pieces.Count];
                var unboundedPieces = new bool[pieces.Count];
                // Each half-plane can add at most one vertex to a convex piece.
                // Keep only the last exact radius per piece, filled on demand.
                insetCache = new (int, int, float)[pieces.Count];
                int vertexCapacity = 0, scratchCapacity = 0;
                var directions = new List<Vector2>(8);
                for (int p = 0; p < pieces.Count; p++)
                {
                    pieceBounds[p] = ConservativePieceBounds(pieces[p], directions, out unboundedPieces[p]);
                    insetCache[p] = (vertexCapacity, 0, -1f);
                    vertexCapacity += 2 * pieces[p].Length;
                    scratchCapacity = Math.Max(scratchCapacity, 2 * pieces[p].Length);
                }
                insetVertices = new Vector2[vertexCapacity];
                clipA = new List<Vector2>(scratchCapacity);
                clipB = new List<Vector2>(scratchCapacity);
                pieceIndex = new PolygonSpatialIndex(pieceBounds, unboundedPieces);
                nearbyPieces = new List<int>(pieces.Count);
                var cuts = new List<float>(16);
                for (int p = 0; p < pieces.Count; p++)
                for (int e = 0; e < pieces[p].Length; e++)
                {
                    Vector2 a = pieces[p][e], b = pieces[p][(e + 1) % pieces[p].Length], delta = b - a;
                    if (delta.sqrMagnitude < .000001f) continue;
                    float length = delta.magnitude;
                    cuts.Clear();
                    cuts.Add(0f);
                    cuts.Add(1f);
                    pieceIndex.Collect(SegmentBounds(a, b, BoundaryEpsilon), nearbyPieces);
                    foreach (int other in nearbyPieces)
                    {
                        if (other == p) continue;
                        Vector2[] polygon = pieces[other];
                        for (int q = 0; q < polygon.Length; q++)
                        {
                            Vector2 c = polygon[q], d = polygon[(q + 1) % polygon.Length], span = d - c;
                            float spanLength = span.magnitude;
                            if (spanLength < .001f) continue;
                            float denominator = CityRoadPolygon.Cross(delta, span);
                            // Cut endpoints that differ by float roundoff are
                            // still the same physical seam. Cross products have
                            // square-metre units, so compare line distances and
                            // allow endpoint error in metres on both segments.
                            if (Mathf.Abs(CityRoadPolygon.Cross(delta, c - a)) <= BoundaryEpsilon * length &&
                                Mathf.Abs(CityRoadPolygon.Cross(delta, d - a)) <= BoundaryEpsilon * length)
                            {
                                float t = Vector2.Dot(c - a, delta) / delta.sqrMagnitude;
                                float u = Vector2.Dot(d - a, delta) / delta.sqrMagnitude;
                                if (t > 0f && t < 1f) cuts.Add(t);
                                if (u > 0f && u < 1f) cuts.Add(u);
                            }
                            else if (Mathf.Abs(denominator) > .000001f * length * spanLength)
                            {
                                float t = CityRoadPolygon.Cross(c - a, span) / denominator;
                                float u = CityRoadPolygon.Cross(c - a, delta) / denominator;
                                float endpointMargin = BoundaryEpsilon / spanLength;
                                if (t > 0f && t < 1f && u >= -endpointMargin && u <= 1f + endpointMargin) cuts.Add(t);
                            }
                        }
                    }
                    cuts.Sort();
                    Vector2 outward = new Vector2(delta.y, -delta.x).normalized;
                    for (int i = 1; i < cuts.Count; i++)
                    {
                        if ((cuts[i] - cuts[i - 1]) * length < BoundaryEpsilon) continue;
                        Vector2 first = a + delta * cuts[i - 1], last = a + delta * cuts[i];
                        Vector2 probe = (first + last) * .5f + outward * .003f;
                        bool covered = pieceIndex.ContainsPoint(probe, pieces, p, true);
                        if (!covered) boundary.Add((first, last));
                    }
                }
                var boundaryBounds = new Rect[boundary.Count];
                for (int edge = 0; edge < boundary.Count; edge++)
                    boundaryBounds[edge] = SegmentBounds(boundary[edge].A, boundary[edge].B, 0f);
                boundaryIndex = new PolygonSpatialIndex(boundaryBounds);
                nearbyBoundary.Capacity = boundary.Count;
            }
            private static bool ContainsTight(Vector2[] polygon, Vector2 point)
            {
                for (int i = 0; i < polygon.Length; i++)
                    if (CityRoadPolygon.Cross(polygon[(i + 1) % polygon.Length] - polygon[i], point - polygon[i]) < -.000001f) return false;
                return true;
            }
            public bool Contains(Vector2 point, float radius)
            {
                if (!pieceIndex.ContainsPoint(point, pieces, -1, false)) return false;
                float squared = Mathf.Max(0f, radius - BoundaryEpsilon); squared *= squared;
                if (squared == 0f) return true;
                boundaryIndex.Collect(new Rect(point - Vector2.one * radius, Vector2.one * (radius * 2f)), nearbyBoundary);
                foreach (int index in nearbyBoundary)
                {
                    var edge = boundary[index];
                    if ((Nearest(point, edge.A, edge.B) - point).sqrMagnitude < squared) return false;
                }
                return true;
            }
            public bool TryClosest(Vector2 position, float radius, float best, out Vector2 result)
            {
                result = position;
                if (Contains(position, radius)) return true;
                // Rectangles win ties. Expand until even the edge of the query
                // cannot beat the current answer, with a full fallback for remote points.
                int bestPiece = -1;
                for (float reach = 1f; ; reach *= 8f)
                {
                    bool scanAll = reach > 64f;
                    if (!scanAll) pieceIndex.Collect(QueryBounds(position, reach), nearbyPieces);
                    int candidates = scanAll ? pieces.Count : nearbyPieces.Count;
                    for (int slot = 0; slot < candidates; slot++)
                    {
                        int piece = scanAll ? slot : nearbyPieces[slot];
                        if (pieceIndex.DistanceSquared(piece, position) > best) continue;
                        var inset = Inset(piece, radius, out int start, out int count);
                        if (count < 3) continue;
                        for (int i = 0; i < count; i++)
                        {
                            Vector2 candidate = Nearest(position, inset[start + i], inset[start + (i + 1) % count]);
                            float distance = (candidate - position).sqrMagnitude;
                            // Grid traversal can visit equal candidates in reverse source order.
                            if ((distance < best || distance == best && piece < bestPiece) &&
                                Contains(candidate, radius))
                            { bestPiece = piece; best = distance; result = candidate; }
                        }
                    }
                    if (scanAll || best <= reach * reach) return bestPiece >= 0;
                }
            }

            private IReadOnlyList<Vector2> Inset(int piece, float radius, out int start, out int count)
            {
                var cached = insetCache[piece];
                start = cached.Start;
                count = cached.Count;
                if (cached.Radius == radius) return insetVertices;
                Vector2[] polygon = pieces[piece];
                IReadOnlyList<Vector2> inset = polygon;
                for (int i = 0; i < polygon.Length && inset.Count >= 3; i++)
                {
                    Vector2 a = polygon[i], b = polygon[(i + 1) % polygon.Length];
                    Vector2 inward = new Vector2(-(b - a).y, (b - a).x).normalized * radius;
                    List<Vector2> destination = (i & 1) == 0 ? clipA : clipB;
                    CityRoadPolygon.ClipInto(inset, a + inward, b + inward, destination);
                    inset = destination;
                }
                count = inset.Count;
                if (count > polygon.Length * 2)
                {
                    // Preserve every edge even for irregular inputs exceeding the convex bound.
                    start = 0;
                    return inset;
                }
                for (int i = 0; i < count; i++) insetVertices[start + i] = inset[i];
                insetCache[piece] = (start, count, radius);
                return insetVertices;
            }
            private static Vector2 Nearest(Vector2 point, Vector2 a, Vector2 b)
            {
                Vector2 delta = b - a;
                return a + delta * Mathf.Clamp01(Vector2.Dot(point - a, delta) / Mathf.Max(.000001f, delta.sqrMagnitude));
            }

            private static Rect SegmentBounds(Vector2 a, Vector2 b, float padding) =>
                Rect.MinMaxRect(Mathf.Min(a.x, b.x) - padding, Mathf.Min(a.y, b.y) - padding,
                    Mathf.Max(a.x, b.x) + padding, Mathf.Max(a.y, b.y) + padding);

            private static Rect ConservativePieceBounds(Vector2[] polygon, List<Vector2> directions, out bool unbounded)
            {
                Rect bounds = CityRoadPolygon.Bounds(polygon);
                unbounded = CityRoadPolygon.Area(polygon) <= .00001f;
                if (unbounded) return bounds;
                // Contains allows one millimetre outside every edge, while
                // ContainsTight allows 1e-6 square metres of cross product.
                // At an acute vertex their intersections can extend farther
                // than one millimetre outside the raw AABB. Bound that reach
                // conservatively; keep ill-conditioned pieces in the fallback.
                directions.Clear();
                float edgeReach = .001f;
                for (int edge = 0; edge < polygon.Length; edge++)
                {
                    Vector2 delta = polygon[(edge + 1) % polygon.Length] - polygon[edge];
                    float length = delta.magnitude;
                    if (length == 0f) continue;
                    directions.Add(delta / length);
                    edgeReach = Mathf.Max(edgeReach, .000001f / length);
                }
                if (directions.Count < 3) { unbounded = true; return bounds; }
                float padding = edgeReach;
                for (int edge = 0; edge < directions.Count; edge++)
                {
                    float cosine = Mathf.Clamp(Vector2.Dot(directions[edge],
                        directions[(edge + 1) % directions.Count]), -1f, 1f);
                    float denominator = Mathf.Sqrt((1f + cosine) * .5f);
                    if (denominator <= .000001f) { unbounded = true; return bounds; }
                    padding = Mathf.Max(padding, edgeReach / denominator);
                }
                padding += .0002f;
                if (!IsFinite(padding) || padding > PolygonSpatialIndex.CellSize)
                { unbounded = true; return bounds; }
                return Rect.MinMaxRect(bounds.xMin - padding, bounds.yMin - padding,
                    bounds.xMax + padding, bounds.yMax + padding);
            }

            internal sealed class PolygonSpatialIndex
            {
                internal const float CellSize = 16f;
                private const int MaximumQueryCells = 256;
                private readonly Rect[] bounds;
                private readonly bool[] unbounded;
                private readonly Dictionary<Vector2Int, List<int>> cells = new Dictionary<Vector2Int, List<int>>();
                private readonly List<int> fallback = new List<int>();
                private readonly int[] seen;
                private int queryStamp;

                internal PolygonSpatialIndex(Rect[] bounds, bool[] unbounded = null)
                {
                    this.bounds = bounds;
                    this.unbounded = unbounded ?? new bool[bounds.Length];
                    seen = new int[bounds.Length];
                    for (int index = 0; index < bounds.Length; index++)
                    {
                        Rect rect = bounds[index];
                        Vector2Int first = Cell(rect.min), last = Cell(rect.max);
                        if (this.unbounded[index] || CellCount(first, last) > MaximumQueryCells)
                        { fallback.Add(index); continue; }
                        for (int x = first.x; x <= last.x; x++)
                            for (int y = first.y; y <= last.y; y++)
                            {
                                var key = new Vector2Int(x, y);
                                if (!cells.TryGetValue(key, out List<int> items))
                                { items = new List<int>(); cells.Add(key, items); }
                                items.Add(index);
                            }
                    }
                }

                internal bool ContainsPoint(Vector2 point, List<Vector2[]> polygons, int excluded, bool tight)
                {
                    if (cells.TryGetValue(Cell(point), out List<int> candidates))
                        foreach (int index in candidates)
                            if (index != excluded && ContainsInclusive(bounds[index], point) &&
                                (tight ? ContainsTight(polygons[index], point) : CityRoadPolygon.Contains(polygons[index], point)))
                                return true;
                    foreach (int index in fallback)
                        if (index != excluded && (unbounded[index] || ContainsInclusive(bounds[index], point)) &&
                            (tight ? ContainsTight(polygons[index], point) : CityRoadPolygon.Contains(polygons[index], point)))
                            return true;
                    return false;
                }

                internal float DistanceSquared(int index, Vector2 point) => unbounded[index]
                    ? 0f : SpatialBounds.FromRect(bounds[index]).SquaredDistance(point.x, point.y);

                internal void Collect(Rect query, List<int> result)
                {
                    result.Clear();
                    if (!IsFinite(query.xMin) || !IsFinite(query.xMax) ||
                        !IsFinite(query.yMin) || !IsFinite(query.yMax))
                    {
                        for (int index = 0; index < bounds.Length; index++) result.Add(index);
                        return;
                    }
                    if (queryStamp == int.MaxValue) { Array.Clear(seen, 0, seen.Length); queryStamp = 0; }
                    int stamp = ++queryStamp;
                    Vector2Int first = Cell(query.min), last = Cell(query.max);
                    if (CellCount(first, last) > MaximumQueryCells)
                    {
                        for (int index = 0; index < bounds.Length; index++)
                            if (unbounded[index] || OverlapsInclusive(bounds[index], query)) result.Add(index);
                        return;
                    }
                    for (int x = first.x; x <= last.x; x++)
                        for (int y = first.y; y <= last.y; y++)
                            if (cells.TryGetValue(new Vector2Int(x, y), out List<int> candidates))
                                foreach (int index in candidates)
                                    if (seen[index] != stamp)
                                    {
                                        seen[index] = stamp;
                                        if (OverlapsInclusive(bounds[index], query)) result.Add(index);
                                    }
                    foreach (int index in fallback)
                        if (unbounded[index] || OverlapsInclusive(bounds[index], query)) result.Add(index);
                }

                private static Vector2Int Cell(Vector2 point) =>
                    new Vector2Int(Mathf.FloorToInt(point.x / CellSize), Mathf.FloorToInt(point.y / CellSize));

                private static long CellCount(Vector2Int first, Vector2Int last) =>
                    ((long)last.x - first.x + 1) * ((long)last.y - first.y + 1);

                private static bool ContainsInclusive(Rect rect, Vector2 point) =>
                    point.x >= rect.xMin && point.x <= rect.xMax && point.y >= rect.yMin && point.y <= rect.yMax;

                private static bool OverlapsInclusive(Rect a, Rect b) =>
                    a.xMin <= b.xMax && a.xMax >= b.xMin && a.yMin <= b.yMax && a.yMax >= b.yMin;
            }
        }

        private void FindClosestPoint(
            int nodeIndex,
            Vector3 position,
            float radius,
            ref bool found,
            ref float bestDistance,
            ref int bestRectangleIndex,
            ref Vector3 best)
        {
            SpatialNode node = spatialNodes[nodeIndex];
            float lowerBound = node.Bounds.SquaredDistance(
                position.x,
                position.z);
            if (found &&
                (lowerBound > bestDistance ||
                 (lowerBound == bestDistance &&
                  node.MinimumRectangleIndex >= bestRectangleIndex)))
            {
                return;
            }

            if (node.IsLeaf)
            {
                TryClosestPoint(
                    node.RectangleIndex,
                    position,
                    radius,
                    ref found,
                    ref bestDistance,
                    ref bestRectangleIndex,
                    ref best);
                return;
            }

            int firstChild = node.LeftChild;
            int secondChild = node.RightChild;
            SpatialNode firstNode = spatialNodes[firstChild];
            SpatialNode secondNode = spatialNodes[secondChild];
            float firstDistance = firstNode.Bounds.SquaredDistance(
                position.x,
                position.z);
            float secondDistance = secondNode.Bounds.SquaredDistance(
                position.x,
                position.z);
            if (secondDistance < firstDistance ||
                (secondDistance == firstDistance &&
                 secondNode.MinimumRectangleIndex <
                 firstNode.MinimumRectangleIndex))
            {
                firstChild = node.RightChild;
                secondChild = node.LeftChild;
            }

            FindClosestPoint(
                firstChild,
                position,
                radius,
                ref found,
                ref bestDistance,
                ref bestRectangleIndex,
                ref best);
            FindClosestPoint(
                secondChild,
                position,
                radius,
                ref found,
                ref bestDistance,
                ref bestRectangleIndex,
                ref best);
        }

        private void TryClosestPoint(
            int rectangleIndex,
            Vector3 position,
            float radius,
            ref bool found,
            ref float bestDistance,
            ref int bestRectangleIndex,
            ref Vector3 best)
        {
            Rect rectangle = rectangles[rectangleIndex];
            float xMin = rectangle.xMin + radius;
            float xMax = rectangle.xMax - radius;
            float zMin = rectangle.yMin + radius;
            float zMax = rectangle.yMax - radius;
            if (xMin > xMax || zMin > zMax)
            {
                return;
            }

            var candidate = new Vector3(
                Mathf.Clamp(position.x, xMin, xMax),
                position.y,
                Mathf.Clamp(position.z, zMin, zMax));
            float distance = (candidate - position).sqrMagnitude;
            if ((!found && distance >= bestDistance) ||
                (found &&
                 (distance > bestDistance ||
                  (distance == bestDistance &&
                   rectangleIndex >= bestRectangleIndex))))
            {
                return;
            }

            found = true;
            bestDistance = distance;
            bestRectangleIndex = rectangleIndex;
            best = candidate;
        }

        private Vector3 ClosestPointLinear(
            Vector3 position,
            float radius,
            Vector3 fallback)
        {
            bool found = false;
            float bestDistance = float.PositiveInfinity;
            Vector3 best = fallback;

            for (int index = 0; index < rectangles.Count; index++)
            {
                Rect rectangle = rectangles[index];
                float xMin = rectangle.xMin + radius;
                float xMax = rectangle.xMax - radius;
                float zMin = rectangle.yMin + radius;
                float zMax = rectangle.yMax - radius;
                if (xMin > xMax || zMin > zMax)
                {
                    continue;
                }

                var candidate = new Vector3(
                    Mathf.Clamp(position.x, xMin, xMax),
                    position.y,
                    Mathf.Clamp(position.z, zMin, zMax));
                float distance = (candidate - position).sqrMagnitude;
                if (distance >= bestDistance)
                {
                    continue;
                }

                found = true;
                bestDistance = distance;
                best = candidate;
            }

            return found ? best : fallback;
        }

        private void EnsureSpatialIndex()
        {
            if (!spatialIndexDirty)
            {
                return;
            }

            int rectangleCount = rectangles.Count;
            lastStrip = -1;
            if (residentRadius >= 0f)
            {
                // Precompute the usable sidewalk widths once per geometry version.
                // Moving bodies and vehicle casts always stay with the current step.
                residentStrips = BuildStrips(residentRadius);
                ambientStrips = BuildStrips(ambientRadius);
            }
            if (rectangleCount == 0)
            {
                spatialNodes = Array.Empty<SpatialNode>();
                spatialRoot = -1;
                spatialIndexDirty = false;
                return;
            }

            var rectangleIndices = new int[rectangleCount];
            for (int index = 0; index < rectangleCount; index++)
            {
                rectangleIndices[index] = index;
            }

            spatialNodes = new SpatialNode[(rectangleCount * 2) - 1];
            var comparer = new RectangleCenterComparer(rectangles);
            int nextNodeIndex = 0;
            spatialRoot = BuildSpatialNode(
                rectangleIndices,
                0,
                rectangleCount,
                comparer,
                ref nextNodeIndex);
            spatialIndexDirty = false;
        }

        private SpatialBounds[] BuildStrips(float radius)
        {
            var strips = new SpatialBounds[rectangles.Count];
            for (int i = 0; i < strips.Length; i++)
            {
                Rect rect = rectangles[i];
                float left = rect.xMin + radius, right = rect.xMax - radius;
                float bottom = rect.yMin + radius, top = rect.yMax - radius;
                strips[i] = left <= right && bottom <= top
                    ? new SpatialBounds(left, right, bottom, top)
                    : new SpatialBounds(float.PositiveInfinity, float.NegativeInfinity,
                        float.PositiveInfinity, float.NegativeInfinity);
            }
            return strips;
        }

        private int BuildSpatialNode(
            int[] rectangleIndices,
            int start,
            int count,
            RectangleCenterComparer comparer,
            ref int nextNodeIndex)
        {
            int nodeIndex = nextNodeIndex++;
            if (count == 1)
            {
                int rectangleIndex = rectangleIndices[start];
                spatialNodes[nodeIndex] = SpatialNode.CreateLeaf(
                    SpatialBounds.FromRect(rectangles[rectangleIndex]),
                    rectangleIndex);
                return nodeIndex;
            }

            GetCenterExtents(
                rectangleIndices,
                start,
                count,
                out float xMin,
                out float xMax,
                out float zMin,
                out float zMax);
            comparer.SortByX = xMax - xMin >= zMax - zMin;
            Array.Sort(rectangleIndices, start, count, comparer);

            int leftCount = count / 2;
            int leftChild = BuildSpatialNode(
                rectangleIndices,
                start,
                leftCount,
                comparer,
                ref nextNodeIndex);
            int rightChild = BuildSpatialNode(
                rectangleIndices,
                start + leftCount,
                count - leftCount,
                comparer,
                ref nextNodeIndex);
            spatialNodes[nodeIndex] = SpatialNode.CreateBranch(
                spatialNodes[leftChild],
                leftChild,
                spatialNodes[rightChild],
                rightChild);
            return nodeIndex;
        }

        private void GetCenterExtents(
            int[] rectangleIndices,
            int start,
            int count,
            out float xMin,
            out float xMax,
            out float zMin,
            out float zMax)
        {
            Rect first = rectangles[rectangleIndices[start]];
            xMin = RectangleCenterComparer.CenterX(first);
            xMax = xMin;
            zMin = RectangleCenterComparer.CenterZ(first);
            zMax = zMin;

            int end = start + count;
            for (int index = start + 1; index < end; index++)
            {
                Rect rectangle = rectangles[rectangleIndices[index]];
                float centerX = RectangleCenterComparer.CenterX(rectangle);
                float centerZ = RectangleCenterComparer.CenterZ(rectangle);
                xMin = Mathf.Min(xMin, centerX);
                xMax = Mathf.Max(xMax, centerX);
                zMin = Mathf.Min(zMin, centerZ);
                zMax = Mathf.Max(zMax, centerZ);
            }
        }

        private static bool Contains(
            Rect rectangle,
            float x,
            float z,
            float radius)
        {
            float xMin = rectangle.xMin + radius;
            float xMax = rectangle.xMax - radius;
            float zMin = rectangle.yMin + radius;
            float zMax = rectangle.yMax - radius;
            return xMin <= xMax &&
                   zMin <= zMax &&
                   x >= xMin - BoundaryEpsilon &&
                   x <= xMax + BoundaryEpsilon &&
                   z >= zMin - BoundaryEpsilon &&
                   z <= zMax + BoundaryEpsilon;
        }

        private static void ValidateRadius(float radius)
        {
            if (!IsFinite(radius) || radius < 0f)
            {
                throw new ArgumentOutOfRangeException(nameof(radius));
            }
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        private readonly struct SpatialBounds
        {
            public SpatialBounds(
                float xMin,
                float xMax,
                float zMin,
                float zMax)
            {
                XMin = xMin;
                XMax = xMax;
                ZMin = zMin;
                ZMax = zMax;
            }

            public float XMin { get; }

            public float XMax { get; }

            public float ZMin { get; }

            public float ZMax { get; }

            public static SpatialBounds FromRect(Rect rectangle)
            {
                return new SpatialBounds(
                    rectangle.xMin,
                    rectangle.xMax,
                    rectangle.yMin,
                    rectangle.yMax);
            }

            public static SpatialBounds Encapsulate(
                SpatialBounds first,
                SpatialBounds second)
            {
                return new SpatialBounds(
                    Mathf.Min(first.XMin, second.XMin),
                    Mathf.Max(first.XMax, second.XMax),
                    Mathf.Min(first.ZMin, second.ZMin),
                    Mathf.Max(first.ZMax, second.ZMax));
            }

            public bool Contains(float x, float z, float epsilon)
            {
                return x >= XMin - epsilon &&
                       x <= XMax + epsilon &&
                       z >= ZMin - epsilon &&
                       z <= ZMax + epsilon;
            }

            public float SquaredDistance(float x, float z)
            {
                float deltaX = x < XMin
                    ? XMin - x
                    : x > XMax
                        ? x - XMax
                        : 0f;
                float deltaZ = z < ZMin
                    ? ZMin - z
                    : z > ZMax
                        ? z - ZMax
                        : 0f;
                return (deltaX * deltaX) + (deltaZ * deltaZ);
            }
        }

        private readonly struct SpatialNode
        {
            private SpatialNode(
                SpatialBounds bounds,
                int leftChild,
                int rightChild,
                int rectangleIndex,
                int minimumRectangleIndex)
            {
                Bounds = bounds;
                LeftChild = leftChild;
                RightChild = rightChild;
                RectangleIndex = rectangleIndex;
                MinimumRectangleIndex = minimumRectangleIndex;
            }

            public SpatialBounds Bounds { get; }

            public int LeftChild { get; }

            public int RightChild { get; }

            public int RectangleIndex { get; }

            public int MinimumRectangleIndex { get; }

            public bool IsLeaf => RectangleIndex >= 0;

            public static SpatialNode CreateLeaf(
                SpatialBounds bounds,
                int rectangleIndex)
            {
                return new SpatialNode(
                    bounds,
                    -1,
                    -1,
                    rectangleIndex,
                    rectangleIndex);
            }

            public static SpatialNode CreateBranch(
                SpatialNode left,
                int leftChild,
                SpatialNode right,
                int rightChild)
            {
                return new SpatialNode(
                    SpatialBounds.Encapsulate(left.Bounds, right.Bounds),
                    leftChild,
                    rightChild,
                    -1,
                    Math.Min(
                        left.MinimumRectangleIndex,
                        right.MinimumRectangleIndex));
            }
        }

        private sealed class RectangleCenterComparer : IComparer<int>
        {
            private readonly List<Rect> source;

            public RectangleCenterComparer(List<Rect> source)
            {
                this.source = source;
            }

            public bool SortByX { get; set; }

            public int Compare(int firstIndex, int secondIndex)
            {
                Rect first = source[firstIndex];
                Rect second = source[secondIndex];
                float firstCenter = SortByX
                    ? CenterX(first)
                    : CenterZ(first);
                float secondCenter = SortByX
                    ? CenterX(second)
                    : CenterZ(second);
                int comparison = firstCenter.CompareTo(secondCenter);
                return comparison != 0
                    ? comparison
                    : firstIndex.CompareTo(secondIndex);
            }

            public static float CenterX(Rect rectangle)
            {
                return (rectangle.xMin * 0.5f) +
                       (rectangle.xMax * 0.5f);
            }

            public static float CenterZ(Rect rectangle)
            {
                return (rectangle.yMin * 0.5f) +
                       (rectangle.yMax * 0.5f);
            }
        }
    }
}
