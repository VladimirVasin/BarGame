using System;
using System.Collections.Generic;
using UnityEngine;

namespace BarPromenade
{
    /// <summary>
    /// Produces the west/south mountain rim from the default coastal
    /// blueprint's stable perimeter yards. The plan owns every opening;
    /// materialisation only follows its already-split ridge strips.
    /// </summary>
    public static class CityMountainBoundaryPlanner
    {
        private const float BoundsTolerance = 0.01f;
        private const uint HeightSalt = 0x4D4F554Eu;
        private const uint DepthSalt = 0x52494447u;

        public static CityMountainBoundaryPlan Create(CityLayout layout)
        {
            if (layout == null)
            {
                throw new ArgumentNullException(nameof(layout));
            }

            if (!CityMountainBoundaryDefinition.TryResolve(
                    layout.BlueprintId,
                    out CityMountainBoundaryDefinition definition))
            {
                return CityMountainBoundaryPlan.Empty;
            }

            List<CitySurfaceDescriptor> westSouthSurfaces = GetAreaSurfaces(
                layout,
                CityMountainBoundaryDefinition.WestSouthAreaId);
            List<CitySurfaceDescriptor> westNorthSurfaces = GetAreaSurfaces(
                layout,
                CityMountainBoundaryDefinition.WestNorthAreaId);
            List<CitySurfaceDescriptor> southWestSurfaces = GetAreaSurfaces(
                layout,
                CityMountainBoundaryDefinition.SouthWestAreaId);
            List<CitySurfaceDescriptor> southEastSurfaces = GetAreaSurfaces(
                layout,
                CityMountainBoundaryDefinition.SouthEastAreaId);

            Rect westSouthBounds = Encapsulate(westSouthSurfaces);
            Rect westNorthBounds = Encapsulate(westNorthSurfaces);
            Rect southWestBounds = Encapsulate(southWestSurfaces);
            Rect southEastBounds = Encapsulate(southEastSurfaces);
            CityOpenAreaAccessDescriptor tunnelAccess = GetAccess(
                layout,
                CityMountainBoundaryDefinition.TunnelAccessId);

            CityMountainTunnelDescriptor tunnel = CreateTunnel(
                layout,
                southWestSurfaces,
                southWestBounds,
                tunnelAccess);

            var ridges = new List<CityMountainRidgeDescriptor>();
            CityMountainRidgeDescriptor westSouth = CreateLinearRidge(
                layout,
                "mountain-west-south",
                CityMountainBoundaryDefinition.WestSouthAreaId,
                CityMountainBoundarySide.West,
                new Vector2(westSouthBounds.xMin, westSouthBounds.yMin),
                new Vector2(westSouthBounds.xMin, westSouthBounds.yMax),
                Vector3.left,
                westSouthSurfaces,
                false);
            ridges.Add(westSouth);
            ridges.Add(CreateLinearRidge(
                layout,
                "mountain-west-north",
                CityMountainBoundaryDefinition.WestNorthAreaId,
                CityMountainBoundarySide.West,
                new Vector2(westNorthBounds.xMin, westNorthBounds.yMin),
                new Vector2(westNorthBounds.xMin, westNorthBounds.yMax),
                Vector3.left,
                westNorthSurfaces,
                true));

            Vector2 southWestStart = new Vector2(
                southWestBounds.xMin,
                southWestBounds.yMin);
            CityMountainRidgeDescriptor southWestBeforeTunnel =
                CreateHillsideRidge(
                    layout,
                    "mountain-south-west-before-tunnel",
                    CityMountainBoundaryDefinition.SouthWestAreaId,
                    CityTerraceTransportBank.West,
                    southWestStart,
                    new Vector2(
                        tunnel.PortalBounds.xMin,
                        southWestBounds.yMin),
                    southWestSurfaces);
            ridges.Add(southWestBeforeTunnel);

            CityMountainRidgeDescriptor southWestAfterTunnel =
                CreateLinearRidge(
                    layout,
                    "mountain-south-west-after-tunnel",
                    CityMountainBoundaryDefinition.SouthWestAreaId,
                    CityMountainBoundarySide.South,
                    new Vector2(
                        tunnel.PortalBounds.xMax,
                        southWestBounds.yMin),
                    new Vector2(
                        southWestBounds.xMax,
                        southWestBounds.yMin),
                    Vector3.back,
                    southWestSurfaces,
                    false);
            ridges.Add(southWestAfterTunnel);

            CityMountainRidgeDescriptor southEast = CreateHillsideRidge(
                layout,
                "mountain-south-east",
                CityMountainBoundaryDefinition.SouthEastAreaId,
                CityTerraceTransportBank.East,
                new Vector2(southEastBounds.xMin, southEastBounds.yMin),
                new Vector2(southEastBounds.xMax, southEastBounds.yMin),
                southEastSurfaces);
            ridges.Add(southEast);
            var quarter = CityHillsideQuarterPlan.ForLayout(layout);
            if (quarter.Links.Count > 0)
            {
                // The continuous south face and the old portal headland turn in
                // opposite directions. Each seam lies on one straight rock face.
                ridges.Add(CreateHillsideRidge(layout, "mountain-south-west-portal-shoulder",
                    CityMountainBoundaryDefinition.SouthWestAreaId, CityTerraceTransportBank.West,
                    southWestStart, new Vector2(tunnel.PortalBounds.xMin, southWestBounds.yMin),
                    southWestSurfaces, true));
                ridges.Add(CreateHillsideRidge(layout, CityMountainBoundaryDefinition.CemeteryRim,
                    CityMountainBoundaryDefinition.SouthEastAreaId, CityTerraceTransportBank.East,
                    new Vector2(southEastBounds.xMin, southEastBounds.yMin),
                    new Vector2(southEastBounds.xMax, southEastBounds.yMin), southEastSurfaces, true));
            }

            CityMountainRidgeDescriptor southWestJoin = CreateSouthWestJoin(
                layout,
                westSouth,
                southWestBeforeTunnel);
            ridges.Add(southWestJoin);

            CityMountainCornerClosureDescriptor southWestCornerClosure =
                CreateSouthWestCornerClosure(
                    layout,
                    westSouthSurfaces,
                    westSouthBounds,
                    southWestSurfaces,
                    southWestBounds,
                    southWestJoin);

            CityMountainRiverNotchDescriptor notch = CreateRiverCave(
                layout,
                southWestBounds,
                southEastBounds,
                southWestAfterTunnel,
                southEast);
            var plan = new CityMountainBoundaryPlan(
                definition,
                ridges,
                true,
                southWestCornerClosure,
                true,
                notch,
                true,
                tunnel);
            CityMountainBoundaryValidator.ValidateOrThrow(layout, plan);
            return plan;
        }

        public static void ValidateOrThrow(
            CityLayout layout,
            CityMountainBoundaryPlan plan)
        {
            CityMountainBoundaryValidator.ValidateOrThrow(layout, plan);
        }

        private static CityMountainTunnelDescriptor CreateTunnel(
            CityLayout layout,
            IReadOnlyList<CitySurfaceDescriptor> surfaces,
            Rect areaBounds,
            CityOpenAreaAccessDescriptor access)
        {
            float halfWidth =
                CityMountainBoundaryDefinition.TunnelOpeningWidth * 0.5f;
            float centerX = Mathf.Clamp(
                access.Center.x,
                areaBounds.xMin + halfWidth,
                areaBounds.xMax - halfWidth);
            var portalXZ = new Vector2(centerX, areaBounds.yMin);
            float groundY = SampleAreaTop(layout, surfaces, portalXZ);
            float halfDepth =
                CityMountainBoundaryDefinition.TunnelPortalDepth * 0.5f;
            Rect portalBounds = Rect.MinMaxRect(
                centerX - halfWidth,
                portalXZ.y - halfDepth,
                centerX + halfWidth,
                portalXZ.y + halfDepth);
            Rect approachBounds = Rect.MinMaxRect(
                centerX - halfWidth,
                Mathf.Min(portalXZ.y, access.ApproachBounds.yMin),
                centerX + halfWidth,
                Mathf.Max(portalXZ.y, access.ApproachBounds.yMax));
            Vector3 portalGround = new Vector3(
                centerX,
                groundY,
                portalXZ.y);
            Vector3 axis = access.OutwardNormal.normalized;
            List<CityMountainTunnelSegmentDescriptor> segments =
                CreateTunnelSegments(portalGround, axis);
            return new CityMountainTunnelDescriptor(
                "mountain-south-tunnel-stub",
                access.Id,
                access.AreaId,
                portalGround,
                axis,
                portalBounds,
                approachBounds,
                CityMountainBoundaryDefinition.TunnelOpeningWidth,
                CityMountainBoundaryDefinition.TunnelOpeningHeight,
                CityMountainBoundaryDefinition.TunnelVisualDepth,
                CityMountainBoundaryDefinition.TunnelWalkableDepth,
                CityMountainBoundaryDefinition.TunnelDecisionDistance,
                CityMountainBoundaryDefinition.TunnelReturnDistance,
                CityMountainBoundaryDefinition.TunnelMapDisplayDepth,
                false,
                false,
                segments);
        }

        private static List<CityMountainTunnelSegmentDescriptor>
            CreateTunnelSegments(Vector3 portalGround, Vector3 axis)
        {
            int segmentCount = Mathf.RoundToInt(
                CityMountainBoundaryDefinition.TunnelVisualDepth /
                CityMountainBoundaryDefinition.TunnelSegmentLength);
            int straightSegmentCount = Mathf.RoundToInt(
                CityMountainBoundaryDefinition.TunnelStraightDepth /
                CityMountainBoundaryDefinition.TunnelSegmentLength);
            var result = new List<CityMountainTunnelSegmentDescriptor>(
                segmentCount);
            Vector3 cursor = portalGround;
            for (int index = 0; index < segmentCount; index++)
            {
                float startDistance =
                    index * CityMountainBoundaryDefinition.TunnelSegmentLength;
                float endDistance = startDistance +
                                    CityMountainBoundaryDefinition
                                        .TunnelSegmentLength;
                float westBendDegrees = index < straightSegmentCount
                    ? 0f
                    : (index - straightSegmentCount + 1) *
                      CityMountainBoundaryDefinition
                          .TunnelBendDegreesPerSegment;
                Vector3 forward = Quaternion.AngleAxis(
                        westBendDegrees,
                        Vector3.up) *
                    axis;
                forward.y = 0f;
                forward.Normalize();
                Vector3 end = cursor +
                              forward * CityMountainBoundaryDefinition
                                  .TunnelSegmentLength;
                result.Add(new CityMountainTunnelSegmentDescriptor(
                    $"mountain-south-tunnel-segment-{index:00}",
                    startDistance,
                    endDistance,
                    cursor,
                    end,
                    endDistance <=
                    CityMountainBoundaryDefinition.TunnelPhysicalDepth +
                    BoundsTolerance));
                cursor = end;
            }

            return result;
        }

        private static CityMountainRidgeDescriptor CreateHillsideRidge(CityLayout layout, string id, string area,
            CityTerraceTransportBank bank, Vector2 start, Vector2 end, IReadOnlyList<CitySurfaceDescriptor> surfaces,
            bool otherHalf = false)
        {
            CityHillsideStreetRoute road = null;
            foreach (CityHillsideStreetRoute candidate in CityHillsideStreetPlan.ForLayout(layout).Routes)
                if (candidate.Bank == bank) road = candidate;
            if (road == null) return CreateLinearRidge(layout, id, area, CityMountainBoundarySide.South,
                start, end, Vector3.back, surfaces, false);

            Rect land = CityHillsideNeighborhoodPlan.TerrainBounds(road);
            var quarter = CityHillsideQuarterPlan.ForLayout(layout);
            Rect saddle = quarter.TerrainBounds;
            bool connected = quarter.Links.Count != 0;
            bool west = bank == CityTerraceTransportBank.West;
            var corners = new List<Vector2>();
            if (!otherHalf)
            {
                corners.Add(start);
                if (start.x < land.xMin) corners.Add(new Vector2(land.xMin, start.y));
                if (!connected || west) corners.Add(new Vector2(land.xMin, land.yMax - 12f));
                if (connected && !west)
                {
                    corners.Add(new Vector2(land.xMin, saddle.yMax));
                    corners.Add(new Vector2(saddle.center.x, saddle.yMax));
                }
                else
                {
                    corners.Add(new Vector2(land.xMin, land.yMin + 8f));
                    corners.Add(new Vector2(land.xMin + 8f, land.yMin));
                    if (connected)
                    {
                        corners.Add(new Vector2(land.xMax, land.yMin));
                        corners.Add(new Vector2(saddle.center.x, land.yMin));
                    }
                }
            }
            if (connected && otherHalf)
            {
                if (west)
                {
                    corners.Add(new Vector2(saddle.center.x, saddle.yMax));
                    corners.Add(new Vector2(land.xMax, saddle.yMax));
                }
                else
                {
                    corners.Add(new Vector2(saddle.center.x, land.yMin));
                    corners.Add(new Vector2(land.xMin, land.yMin));
                }
            }
            if (!connected || otherHalf)
            {
                if (!connected || !west)
                {
                    corners.Add(new Vector2(land.xMax - 8f, land.yMin));
                    corners.Add(new Vector2(land.xMax, land.yMin + 8f));
                }
                if (west)
                {
                    // The separate road tunnel still owns its original corridor.
                    float clearX = end.x - CityMountainBoundaryDefinition.RidgeMaximumDepth - 2f;
                    corners.Add(new Vector2(land.xMax, land.yMax - 30f));
                    corners.Add(new Vector2(clearX, land.yMax - 14f));
                    corners.Add(new Vector2(clearX, end.y));
                }
                else
                {
                    corners.Add(new Vector2(land.xMax, land.yMax - 12f));
                    if (end.x > land.xMax) corners.Add(new Vector2(land.xMax, end.y));
                }
                corners.Add(end);
            }
            var toes = new List<Vector2> { corners[0] };
            for (int i = 1; i < corners.Count; i++)
            {
                Vector2 a = corners[i - 1], b = corners[i];
                var stops = new SortedSet<float> { 1f };
                int count = Mathf.CeilToInt(Vector2.Distance(a, b) / CityMountainBoundaryDefinition.RidgeStationSpacing);
                for (int step = 1; step < count; step++) stops.Add(step / (float)count);
                // Include break lines in the actual soil profile, so interpolation
                // across a ridge mesh never floats over a level street shoulder.
                if (Mathf.Abs(b.y - a.y) > .01f)
                {
                    for (int lane = 0; lane < CityHillsideStreetRoute.LaneCount; lane++)
                    for (int side = -1; side <= 1; side += 2)
                    {
                        float t = (road.GetLaneZ(lane) + side * 5f - a.y) / (b.y - a.y);
                        if (t > 0f && t < 1f) stops.Add(t);
                    }
                }
                foreach (float t in stops)
                {
                    Vector2 point = Vector2.Lerp(a, b, t);
                    if ((point - toes[toes.Count - 1]).sqrMagnitude > .0005f) toes.Add(point);
                }
            }

            var stations = new List<CityMountainRidgeStation>(toes.Count);
            float entryHeight = 0f;
            for (int i = 0; i < toes.Count; i++)
            {
                Vector2 point = toes[i];
                if (!CityMountainBoundaryValidator.TrySampleAreaTop(layout, area, point, out float y))
                    throw new InvalidOperationException($"Mountain ridge {id} has no ground at {point}.");
                Vector3 outside = connected && Mathf.Abs(point.x - saddle.center.x) < .001f &&
                    Mathf.Abs(point.y - saddle.yMax) < .001f ? Vector3.forward : Vector3.back;
                if (i > 0 && i + 1 < toes.Count)
                {
                    Vector2 along = ((point - toes[i - 1]).normalized + (toes[i + 1] - point).normalized).normalized;
                    outside = new Vector3(along.y, 0f, -along.x);
                }
                float taper = 1f;
                if (id == CityMountainBoundaryDefinition.CemeteryRim)
                {
                    taper = Mathf.SmoothStep(0f, 1f, (end.y - point.y) / CityMountainBoundaryDefinition.RavineFadeLength);
                    if (i == toes.Count - 1)
                    {
                        Vector2 tangent = (point - toes[i - 1]).normalized;
                        outside = new Vector3(tangent.y, 0f, -tangent.x);
                    }
                }
                float height = taper < 1f
                    ? Mathf.Lerp(CityMountainBoundaryDefinition.RavineTipHeight, entryHeight, taper * taper)
                    : ResolveHeight(layout.Seed, point);
                if (taper == 1f) entryHeight = height;
                stations.Add(CreateStation(layout.Seed, $"{id}-station-{i:00}", point, y, height, outside, taper));
            }
            return new CityMountainRidgeDescriptor(id, area, CityMountainBoundarySide.South, stations, false);
        }

        private static CityMountainRidgeDescriptor CreateLinearRidge(
            CityLayout layout,
            string stableId,
            string sourceAreaId,
            CityMountainBoundarySide side,
            Vector2 start,
            Vector2 end,
            Vector3 outwardNormal,
            IReadOnlyList<CitySurfaceDescriptor> surfaces,
            bool taperNorthEnd)
        {
            float length = Vector2.Distance(start, end);
            int segmentCount = Mathf.Max(
                1,
                Mathf.CeilToInt(
                    length /
                    CityMountainBoundaryDefinition.RidgeStationSpacing));
            var stations = new List<CityMountainRidgeStation>(
                segmentCount + 1);
            for (int index = 0; index <= segmentCount; index++)
            {
                float amount = index / (float)segmentCount;
                Vector2 worldXZ = Vector2.Lerp(start, end, amount);
                float baseY = SampleAreaTop(layout, surfaces, worldXZ);
                float height = ResolveHeight(layout.Seed, worldXZ);
                if (taperNorthEnd && amount > 0.70f)
                {
                    float taper = Mathf.InverseLerp(0.70f, 1f, amount);
                    height = Mathf.Lerp(
                        height,
                        CityMountainBoundaryDefinition.NorthTaperHeight,
                        Mathf.SmoothStep(0f, 1f, taper));
                }

                stations.Add(CreateStation(
                    layout.Seed,
                    $"{stableId}-station-{index:00}",
                    worldXZ,
                    baseY,
                    height,
                    outwardNormal));
            }

            int landStationCount = stations.Count;
            List<Vector3> verge = taperNorthEnd && layout.SpatialPlan.IsCompactCoastal
                ? AppendBeachHeadland(layout, stableId, stations, surfaces) : null;

            return new CityMountainRidgeDescriptor(
                stableId, sourceAreaId, side, stations, false, landStationCount, verge);
        }

        private static List<Vector3> AppendBeachHeadland(CityLayout layout, string ridgeId,
            List<CityMountainRidgeStation> stations, IReadOnlyList<CitySurfaceDescriptor> yardSurfaces)
        {
            // Follow the actual west sand and sea cells. The first two turns wrap
            // the exposed yard and pavement corner before the rock meets the beach.
            CitySurfaceDescriptor beach = default, sea = default;
            foreach (var surface in layout.Surfaces)
            {
                if (surface.Feature != CityAreaFeatureKind.NorthWaterfront || surface.Cell.x != 0) continue;
                if (surface.Kind == CitySurfaceKind.Beach) beach = surface;
                if (surface.Kind == CitySurfaceKind.Water) sea = surface;
            }
            if (beach.Kind != CitySurfaceKind.Beach || sea.Kind != CitySurfaceKind.Water)
                throw new InvalidOperationException("The western cape requires the adjoining shore cells.");

            Rect sand = beach.WorldBounds;
            float shore = sea.WorldBounds.yMin;
            CityMountainRidgeStation root = stations[stations.Count - 1];
            Vector3 road = layout.GetNodeWorldPosition(beach.Cell);
            float halfRoad = layout.RoadWidth * .5f;
            float sidewalk = CityStreetSurfacePlanner.GetPublicSidewalkOuterDistance(layout);
            int rootIndex = stations.Count - 1;
            Add(root.WorldXZ.x + .6f, road.z + sidewalk + .6f, root.BaseY - .35f, 10.6f, 22f, .30f);
            Add(road.x - sidewalk - 3.6f, road.z + sidewalk + 4.5f, root.BaseY - .8f, 10.9f, 23f, .34f);
            AddSand(.95f, Mathf.Lerp(sand.yMin, shore, .48f), 10.2f, 24f, .28f);
            AddSand(.75f, Mathf.Lerp(sand.yMin, shore, .72f), 11f, 22f, .18f);
            AddSand(1.6f, shore, 9.8f, 20f, .23f);

            // A broad shoulder turns towards the bay. Both flanks narrow and
            // the last entire section sits below the swell, hiding its end cap.
            AddSea(3f, 7f, 6.3f, 17.5f, .34f);
            AddSea(7.2f, 13f, 4.8f, 14f, .52f);
            AddSea(12.6f, 17.8f, 2.3f, 9.4f, .63f);
            AddSea(14.7f, 21.3f, .75f, 5.2f, .53f);
            AddSea(16f, 23.5f, -1.35f, 2.4f, .46f);

            // Give the surveyed footprint a small overlap with its neighbours.
            // The drawn surface follows their actual mesh edges.
            const float overlap = .18f;
            float roadY = road.y + CityStreetSurfacePlanner.RoadTop - .06f;
            var verge = new List<Vector3> { new Vector3(road.x - halfRoad + overlap, roadY, road.z + halfRoad - overlap) };
            List<Vector3> yardEdge = CreateBoundarySamples(layout, yardSurfaces,
                new Vector2(road.x - halfRoad, root.WorldXZ.y), root.WorldXZ, true);
            foreach (Vector3 edge in yardEdge)
                verge.Add(edge + new Vector3(0f, -.035f, -overlap));
            for (int i = rootIndex; i <= rootIndex + 3; i++)
            {
                var station = stations[i];
                verge.Add(station.HeadlandVergeContact);
            }
            float beachX = sand.xMin + overlap;
            float firstSandZ = stations[rootIndex + 3].WorldXZ.y;
            int intervals = Mathf.CeilToInt((firstSandZ - sand.yMin) / .5f);
            for (int i = 0; i <= intervals; i++)
            {
                float z = Mathf.Lerp(firstSandZ, sand.yMin, i / (float)intervals);
                var point = new Vector2(beachX, z);
                float top = CityTerrainSurfacePlan.SampleTopWithoutMountainTalus(layout, beach, point);
                verge.Add(new Vector3(beachX, top - .035f, z));
            }
            verge.Add(new Vector3(beachX, roadY, sand.yMin - overlap));
            return verge;

            void AddSand(float offsetX, float z, float height, float depth, float north)
            {
                float x = sand.xMin + offsetX;
                float top = CityTerrainSurfacePlan.SampleTopWithoutMountainTalus(layout, beach, new Vector2(x, z));
                Add(x, z, top - .33f, height, depth, north);
            }

            void AddSea(float offsetX, float distance, float crestAboveSea, float depth, float north)
            {
                var toe = new Vector2(sand.xMin + offsetX, shore + distance);
                float bottom = CitySeacoastSeaLayout.SampleSeabedTop(layout, beach, toe) - .35f;
                Add(toe.x, toe.y, bottom, sea.PhysicalTopY + crestAboveSea - bottom, depth, north);
            }

            void Add(float x, float z, float baseY, float height, float width, float north)
            {
                var point = new Vector2(x, z);
                var outward = new Vector3(-Mathf.Sqrt(1f - north * north), 0f, north);
                stations.Add(new CityMountainRidgeStation($"{ridgeId}-station-{stations.Count:00}",
                    point, baseY, baseY + height, outward, width, unchecked((int)StableHash(layout.Seed, point, DepthSalt))));
            }
        }

        private static CityMountainRidgeDescriptor CreateSouthWestJoin(
            CityLayout layout,
            CityMountainRidgeDescriptor west,
            CityMountainRidgeDescriptor south)
        {
            CityMountainRidgeStation westEndpoint = west.Stations[0];
            CityMountainRidgeStation southEndpoint = south.Stations[0];
            Vector2 start = westEndpoint.WorldXZ;
            Vector2 end = southEndpoint.WorldXZ;
            int segmentCount = Mathf.Max(
                2,
                Mathf.CeilToInt(
                    Vector2.Distance(start, end) /
                    CityMountainBoundaryDefinition.RidgeStationSpacing));
            var stations = new List<CityMountainRidgeStation>(
                segmentCount + 1);
            for (int index = 0; index <= segmentCount; index++)
            {
                float amount = index / (float)segmentCount;
                Vector2 worldXZ = Vector2.Lerp(start, end, amount);
                float baseY = Mathf.Lerp(
                    westEndpoint.BaseY,
                    southEndpoint.BaseY,
                    amount);
                Vector3 outward = Vector3.Lerp(
                    westEndpoint.OutwardNormal,
                    southEndpoint.OutwardNormal,
                    amount).normalized;
                stations.Add(CreateStation(
                    layout.Seed,
                    $"mountain-south-west-join-station-{index:00}",
                    worldXZ,
                    baseY,
                    ResolveHeight(layout.Seed, worldXZ),
                    outward));
            }

            return new CityMountainRidgeDescriptor(
                "mountain-south-west-join",
                string.Empty,
                CityMountainBoundarySide.West,
                stations,
                true);
        }

        private static CityMountainCornerClosureDescriptor
            CreateSouthWestCornerClosure(
                CityLayout layout,
                IReadOnlyList<CitySurfaceDescriptor> westSurfaces,
                Rect westBounds,
                IReadOnlyList<CitySurfaceDescriptor> southSurfaces,
                Rect southBounds,
                CityMountainRidgeDescriptor join)
        {
            if (join.Stations.Count != 3)
            {
                throw new InvalidOperationException(
                    "The south-west corner apron requires one middle " +
                    "join station.");
            }

            Vector3 roadNode = layout.GetNodeWorldPosition(Vector2Int.zero);
            float halfRoad = layout.RoadWidth * 0.5f;
            var roadCornerXZ = new Vector2(
                roadNode.x - halfRoad,
                roadNode.z - halfRoad);
            List<Vector3> westBoundarySamples = CreateBoundarySamples(
                layout,
                westSurfaces,
                join.Stations[0].WorldXZ,
                new Vector2(westBounds.xMax, westBounds.yMin),
                true);
            List<Vector3> southBoundarySamples = CreateBoundarySamples(
                layout,
                southSurfaces,
                new Vector2(southBounds.xMin, southBounds.yMax),
                join.Stations[join.Stations.Count - 1].WorldXZ,
                false);
            westBoundarySamples[0] = join.Stations[0].Toe;
            southBoundarySamples[southBoundarySamples.Count - 1] =
                join.Stations[join.Stations.Count - 1].Toe;
            return new CityMountainCornerClosureDescriptor(
                CityMountainCornerClosureDescriptor.SouthWestStableId,
                new Vector2Int(-1, -1),
                join.StableId,
                CityMountainBoundaryDefinition.WestSouthAreaId,
                CityMountainBoundaryDefinition.SouthWestAreaId,
                westBoundarySamples,
                new Vector3(
                    roadCornerXZ.x,
                    roadNode.y + CityStreetSurfacePlanner.RoadTop,
                    roadCornerXZ.y),
                southBoundarySamples,
                join.Stations[1].Toe);
        }

        private static List<Vector3> CreateBoundarySamples(
            CityLayout layout,
            IReadOnlyList<CitySurfaceDescriptor> surfaces,
            Vector2 start,
            Vector2 end,
            bool sampleXAxis)
        {
            CitySurfaceDescriptor surface = FindSurfaceContainingEdge(
                surfaces,
                start,
                end);
            float startCoordinate = sampleXAxis ? start.x : start.y;
            float endCoordinate = sampleXAxis ? end.x : end.y;
            float minimum = Mathf.Min(startCoordinate, endCoordinate);
            float maximum = Mathf.Max(startCoordinate, endCoordinate);
            Rect cellBounds = layout.SpatialPlan.GetCellBounds(surface.Cell);
            float cellMinimum = sampleXAxis
                ? layout.ElevationPlan.WorldOrigin.x + cellBounds.xMin
                : layout.ElevationPlan.WorldOrigin.z + cellBounds.yMin;
            float spacing = sampleXAxis ? cellBounds.width : cellBounds.height;
            float halfRoad = layout.ElevationPlan.RoadWidth * 0.5f;
            List<float> coordinates =
                CityTerrainSurfaceWorldBuilder.CreateAxisCoordinates(
                    minimum,
                    maximum,
                    cellMinimum + halfRoad,
                    cellMinimum + spacing - halfRoad,
                    Array.Empty<float>());
            var result = new List<Vector3>(coordinates.Count);
            bool reverse = startCoordinate > endCoordinate;
            for (int index = 0; index < coordinates.Count; index++)
            {
                int coordinateIndex = reverse
                    ? coordinates.Count - 1 - index
                    : index;
                float coordinate = coordinates[coordinateIndex];
                var worldXZ = sampleXAxis
                    ? new Vector2(coordinate, start.y)
                    : new Vector2(start.x, coordinate);
                result.Add(new Vector3(
                    worldXZ.x,
                    CityTerrainSurfacePlan.SampleTopWithoutMountainTalus(
                        layout,
                        surface,
                        worldXZ),
                    worldXZ.y));
            }

            return result;
        }

        private static CitySurfaceDescriptor FindSurfaceContainingEdge(
            IReadOnlyList<CitySurfaceDescriptor> surfaces,
            Vector2 start,
            Vector2 end)
        {
            for (int index = 0; index < surfaces.Count; index++)
            {
                CitySurfaceDescriptor surface = surfaces[index];
                Rect bounds = surface.WorldBounds;
                if (ContainsInclusive(bounds, start) &&
                    ContainsInclusive(bounds, end))
                {
                    return surface;
                }
            }

            throw new InvalidOperationException(
                "A mountain corner boundary left its source terrain.");
        }

        private static bool ContainsInclusive(Rect bounds, Vector2 point)
        {
            return point.x >= bounds.xMin - BoundsTolerance &&
                   point.x <= bounds.xMax + BoundsTolerance &&
                   point.y >= bounds.yMin - BoundsTolerance &&
                   point.y <= bounds.yMax + BoundsTolerance;
        }

        private static CityMountainRiverNotchDescriptor CreateRiverCave(
            CityLayout layout,
            Rect southWestBounds,
            Rect southEastBounds,
            CityMountainRidgeDescriptor westRidge,
            CityMountainRidgeDescriptor eastRidge)
        {
            if (!layout.River.IsEnabled || layout.River.Segments.Count == 0)
            {
                throw new InvalidOperationException(
                    "The default mountain boundary requires its river.");
            }

            CityRiverSegmentDescriptor southRiver =
                layout.River.Segments[0];
            CityRiverPromenadeDescriptor westPromenade = default;
            CityRiverPromenadeDescriptor eastPromenade = default;
            bool hasWestPromenade = false;
            bool hasEastPromenade = false;
            for (int index = 0;
                 index < layout.River.Promenades.Count;
                 index++)
            {
                CityRiverPromenadeDescriptor promenade =
                    layout.River.Promenades[index];
                if (promenade.WestBank)
                {
                    westPromenade = promenade;
                    hasWestPromenade = true;
                }
                else
                {
                    eastPromenade = promenade;
                    hasEastPromenade = true;
                }
            }

            if (!hasWestPromenade || !hasEastPromenade)
            {
                throw new InvalidOperationException(
                    "The river cave requires both promenade banks.");
            }

            float mountainLineZ = Mathf.Min(
                southWestBounds.yMin,
                southEastBounds.yMin);
            Rect approach = Rect.MinMaxRect(
                southWestBounds.xMax,
                mountainLineZ,
                southEastBounds.xMin,
                southRiver.WaterBounds.yMin);
            Rect waterApproach = Rect.MinMaxRect(
                southRiver.WaterBounds.xMin,
                mountainLineZ,
                southRiver.WaterBounds.xMax,
                southRiver.WaterBounds.yMin);
            float portalHalfDepth =
                CityMountainBoundaryDefinition.RiverCavePortalDepth * 0.5f;
            Rect mouth = Rect.MinMaxRect(
                southRiver.WaterBounds.xMin,
                mountainLineZ - portalHalfDepth,
                southRiver.WaterBounds.xMax,
                mountainLineZ + portalHalfDepth);
            Rect throatWater = Rect.MinMaxRect(
                southRiver.WaterBounds.xMin,
                mountainLineZ -
                CityMountainBoundaryDefinition.RiverCaveThroatDepth,
                southRiver.WaterBounds.xMax,
                mountainLineZ);
            Rect westBank = Rect.MinMaxRect(
                westPromenade.Bounds.xMin,
                mountainLineZ,
                southRiver.WaterBounds.xMin,
                southRiver.WaterBounds.yMin);
            Rect eastBank = Rect.MinMaxRect(
                southRiver.WaterBounds.xMax,
                mountainLineZ,
                eastPromenade.Bounds.xMax,
                southRiver.WaterBounds.yMin);
            Rect westPromenadeApproach = Rect.MinMaxRect(
                westPromenade.Bounds.xMin,
                mountainLineZ,
                westPromenade.Bounds.xMax,
                southRiver.WaterBounds.yMin);
            Rect eastPromenadeApproach = Rect.MinMaxRect(
                eastPromenade.Bounds.xMin,
                mountainLineZ,
                eastPromenade.Bounds.xMax,
                southRiver.WaterBounds.yMin);
            CityMountainRidgeStation westStation =
                westRidge.Stations[westRidge.Stations.Count - 1];
            CityMountainRidgeStation eastStation = eastRidge.Stations[0];
            return new CityMountainRiverNotchDescriptor(
                "mountain-south-river-cave",
                approach,
                waterApproach,
                mouth,
                throatWater,
                westBank,
                eastBank,
                westPromenadeApproach,
                eastPromenadeApproach,
                Vector3.back,
                southRiver.SouthWaterY,
                westPromenade.SouthY,
                westStation.BaseY,
                eastPromenade.SouthY,
                eastStation.BaseY,
                CityMountainBoundaryDefinition.RiverCaveOpeningHeight,
                CityMountainBoundaryDefinition.RiverCaveThroatDepth,
                westStation.PeakY,
                eastStation.PeakY);
        }

        private static CityMountainRidgeStation CreateStation(
            int citySeed,
            string stableId,
            Vector2 worldXZ,
            float baseY,
            float height,
            Vector3 outwardNormal,
            float taper = 1f)
        {
            uint hash = StableHash(citySeed, worldXZ, DepthSalt);
            float depthAmount = (hash & 0xFFFFu) / 65535f;
            float depth = Mathf.Lerp(
                CityMountainBoundaryDefinition.RidgeMinimumDepth,
                CityMountainBoundaryDefinition.RidgeMaximumDepth,
                depthAmount);
            return new CityMountainRidgeStation(
                stableId,
                worldXZ,
                baseY,
                baseY + height,
                outwardNormal.normalized,
                taper < 1f ? Mathf.Lerp(CityMountainBoundaryDefinition.RavineTipDepth, depth, Mathf.Sqrt(taper)) : depth,
                unchecked((int)hash));
        }

        private static float ResolveHeight(int citySeed, Vector2 worldXZ)
        {
            uint hash = StableHash(citySeed, worldXZ, HeightSalt);
            float amount = (hash & 0xFFFFu) / 65535f;
            return Mathf.Lerp(
                CityMountainBoundaryDefinition.RidgeMinimumHeight,
                CityMountainBoundaryDefinition.RidgeMaximumHeight,
                amount);
        }

        private static List<CitySurfaceDescriptor> GetAreaSurfaces(
            CityLayout layout,
            string areaId)
        {
            var result = new List<CitySurfaceDescriptor>();
            for (int index = 0; index < layout.Surfaces.Count; index++)
            {
                CitySurfaceDescriptor surface = layout.Surfaces[index];
                if (string.Equals(
                        surface.AreaId,
                        areaId,
                        StringComparison.Ordinal) &&
                    surface.Kind == CitySurfaceKind.OpenGround)
                {
                    result.Add(surface);
                }
            }

            if (result.Count == 0)
            {
                throw new InvalidOperationException(
                    $"Mountain boundary area '{areaId}' has no ground.");
            }

            return result;
        }

        private static CityOpenAreaAccessDescriptor GetAccess(
            CityLayout layout,
            string accessId)
        {
            for (int index = 0;
                 index < layout.OpenAreaAccesses.Count;
                 index++)
            {
                CityOpenAreaAccessDescriptor access =
                    layout.OpenAreaAccesses[index];
                if (string.Equals(
                        access.Id,
                        accessId,
                        StringComparison.Ordinal))
                {
                    return access;
                }
            }

            throw new InvalidOperationException(
                $"Mountain tunnel access '{accessId}' is missing.");
        }

        private static Rect Encapsulate(
            IReadOnlyList<CitySurfaceDescriptor> surfaces)
        {
            Rect bounds = surfaces[0].WorldBounds;
            for (int index = 1; index < surfaces.Count; index++)
            {
                Rect next = surfaces[index].WorldBounds;
                bounds = Rect.MinMaxRect(
                    Mathf.Min(bounds.xMin, next.xMin),
                    Mathf.Min(bounds.yMin, next.yMin),
                    Mathf.Max(bounds.xMax, next.xMax),
                    Mathf.Max(bounds.yMax, next.yMax));
            }

            return bounds;
        }

        private static float SampleAreaTop(
            CityLayout layout,
            IReadOnlyList<CitySurfaceDescriptor> surfaces,
            Vector2 worldXZ)
        {
            for (int index = 0; index < surfaces.Count; index++)
            {
                CitySurfaceDescriptor surface = surfaces[index];
                Rect bounds = surface.WorldBounds;
                if (worldXZ.x < bounds.xMin - BoundsTolerance ||
                    worldXZ.x > bounds.xMax + BoundsTolerance ||
                    worldXZ.y < bounds.yMin - BoundsTolerance ||
                    worldXZ.y > bounds.yMax + BoundsTolerance)
                {
                    continue;
                }

                return CityTerrainSurfacePlan.SampleTopWithoutMountainTalus(
                    layout,
                    surface,
                    worldXZ);
            }

            throw new InvalidOperationException(
                $"Mountain station {worldXZ} has no source ground.");
        }

        private static uint StableHash(
            int seed,
            Vector2 worldXZ,
            uint salt)
        {
            unchecked
            {
                int x = Mathf.RoundToInt(worldXZ.x * 10f);
                int z = Mathf.RoundToInt(worldXZ.y * 10f);
                uint value = (uint)seed ^ salt;
                value = (value ^ (uint)x) * 16777619u;
                value = (value ^ (uint)z) * 16777619u;
                value ^= value >> 16;
                value *= 0x7FEB352Du;
                value ^= value >> 15;
                return value;
            }
        }
    }
}
