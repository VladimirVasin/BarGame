using System;
using System.Collections.Generic;
using UnityEngine;

namespace BarPromenade
{
    /// <summary>
    /// The church keeps a level inhabited garden and uses its northern
    /// reserve as a planted earth slope into the adjoining yard. No height
    /// is changed outside the church's own land.
    /// </summary>
    public static class CityChurchGroundPlan
    {
        public const float FlatGardenDepth = 38f;
        public const float FenceHeight = 1.18f;
        public const float FenceThickness = 0.18f;
        public const float MaximumFenceSpan = 2.6f;
        private const float Tolerance = 0.001f;

        // The garden kit was authored against the church's north wall at
        // 19.325 m from the southern boundary. Its measured composition
        // follows that wall when a longer frontage moves the church axis.
        private const float AuthoredChurchNorthOffset = 19.325f;

        internal static Vector2 GetGardenOrigin(CityChurchPlan church)
        {
            return new Vector2(church.Grounds.xMin,
                church.ModelFootprint.yMax - AuthoredChurchNorthOffset);
        }

        internal static float GetFlatGardenNorthZ(
            CityLayout layout, string areaId)
        {
            var church = ChurchForArea(layout, areaId);
            return church != null ? GetGardenOrigin(church).y + FlatGardenDepth
                : GetGrounds(layout, areaId).yMin + FlatGardenDepth;
        }

        private static CityChurchPlan ChurchForArea(CityLayout layout, string areaId)
        {
            CityChurchPlan church = CityChurchPlanner.Create(layout);
            return church != null && string.Equals(church.AreaId, areaId,
                StringComparison.Ordinal) ? church : null;
        }

        public static Rect GetGrounds(CityLayout layout, string areaId)
        {
            if (layout == null)
            {
                throw new ArgumentNullException(nameof(layout));
            }

            Rect result = default;
            bool found = false;
            for (int index = 0; index < layout.Surfaces.Count; index++)
            {
                CitySurfaceDescriptor candidate = layout.Surfaces[index];
                if (candidate.Kind != CitySurfaceKind.ChurchGround ||
                    !string.Equals(candidate.AreaId, areaId,
                        StringComparison.Ordinal))
                {
                    continue;
                }

                Rect bounds = candidate.WorldBounds;
                result = found
                    ? Rect.MinMaxRect(
                        Mathf.Min(result.xMin, bounds.xMin),
                        Mathf.Min(result.yMin, bounds.yMin),
                        Mathf.Max(result.xMax, bounds.xMax),
                        Mathf.Max(result.yMax, bounds.yMax))
                    : bounds;
                found = true;
            }

            return result;
        }

        // Both terrain skins sample this edge repeatedly. Keep layout order
        // so points shared by two cells resolve to the same neighbour.
        internal static IReadOnlyList<CitySurfaceDescriptor> FindNorthGround(CityLayout layout, Rect grounds)
        {
            var north = new List<CitySurfaceDescriptor>();
            foreach (var candidate in layout.Surfaces)
                if (OnNorthEdge(candidate, grounds)) north.Add(candidate);
            return north.AsReadOnly();
        }

        private static bool OnNorthEdge(CitySurfaceDescriptor candidate, Rect grounds) =>
            candidate.Kind != CitySurfaceKind.ChurchGround && !candidate.IsWater &&
            Mathf.Abs(candidate.WorldBounds.yMin - grounds.yMax) <= Tolerance;

        internal static float SampleDatum(
            CityLayout layout,
            CitySurfaceDescriptor surface,
            Vector2 worldXZ)
        {
            CityChurchPlan church = ChurchForArea(layout, surface.AreaId);
            Rect grounds = church?.Grounds ?? GetGrounds(layout, surface.AreaId);
            float blendStart = (church != null ? GetGardenOrigin(church).y : grounds.yMin) + FlatGardenDepth;
            if (grounds.yMax <= blendStart ||
                worldXZ.y <= blendStart)
            {
                return surface.DatumY;
            }

            var north = church?.NorthGround ?? layout.Surfaces;
            for (int index = 0; index < north.Count; index++)
            {
                CitySurfaceDescriptor neighbour = north[index];
                if (church == null && !OnNorthEdge(neighbour, grounds)) continue;
                Rect bounds = neighbour.WorldBounds;
                if (worldXZ.x < bounds.xMin - Tolerance ||
                    worldXZ.x > bounds.xMax + Tolerance)
                {
                    continue;
                }

                var edge = new Vector2(worldXZ.x, grounds.yMax);
                float target = CityTerrainSurfacePlan.SampleTop(
                    layout, neighbour, edge) -
                    CityElevationPlan.GroundTopOffset;
                // Linear grading keeps a predictable walking slope. The
                // mesh owns an explicit row at the beginning of the grade.
                return Mathf.Lerp(surface.DatumY, target,
                    Mathf.InverseLerp(blendStart, grounds.yMax, worldXZ.y));
            }

            return surface.DatumY;
        }

        /// <summary>
        /// Transparent iron closes only the existing street frontage outside
        /// its one aperture and true unsupported map edges. The north seam
        /// has adjoining ground, and the cemetery owns its own south fence.
        /// </summary>
        public static IReadOnlyList<CityChurchGroundFenceSpan> CreateFenceSpans(
            CityLayout layout,
            CityChurchPlan church,
            IReadOnlyList<Rect> boundaryApertures = null)
        {
            var spans = new List<CityChurchGroundFenceSpan>();
            if (church == null)
            {
                return spans;
            }

            Rect grounds = church.Grounds;
            float halfAccess = church.Access.Width * 0.5f;
            // Set the end posts outside the measured clear aperture.
            float postInset = FenceThickness * 0.5f;
            // The west line is the precinct boundary along a street, so
            // street furniture can legitimately stand on it: bus shelter 27
            // straddles it, and the fence used to run straight through the
            // shelter with a post inside it and both rails across the bench.
            // Every such footprint opens the run the same way the church's
            // own gate does. This is not a second way in - the shelter's
            // own back wall stands on the frontage side and closes the
            // boundary where the iron steps aside - so the garden keeps
            // exactly one west entrance.
            var gaps = new List<Vector2>
            {
                new Vector2(
                    church.Access.Center.z - halfAccess - postInset,
                    church.Access.Center.z + halfAccess + postInset)
            };
            AppendBoundaryGaps(
                gaps,
                boundaryApertures,
                grounds.xMin + postInset,
                postInset);
            gaps.Sort((first, second) => first.x.CompareTo(second.x));
            float cursor = grounds.yMin;
            for (int index = 0; index < gaps.Count; index++)
            {
                Vector2 gap = gaps[index];
                // A shelter footprint is street furniture, not a church
                // measurement: it can sit wholly north or south of this
                // precinct. Clamped to the run, an outside one opens
                // nothing rather than dragging the run past its corner.
                if (gap.y <= grounds.yMin || gap.x >= grounds.yMax)
                {
                    continue;
                }

                float opening = Mathf.Max(gap.x, grounds.yMin);
                if (opening > cursor)
                {
                    AppendFence(layout, church, spans,
                        new Vector2(grounds.xMin + postInset, cursor),
                        new Vector2(grounds.xMin + postInset, opening));
                }

                cursor = Mathf.Max(
                    cursor,
                    Mathf.Min(gap.y, grounds.yMax));
            }

            if (cursor < grounds.yMax)
            {
                AppendFence(layout, church, spans,
                    new Vector2(grounds.xMin + postInset, cursor),
                    new Vector2(grounds.xMin + postInset, grounds.yMax));
            }

            // The city wall closes the lawn at the cemetery line. The strip
            // beyond it keeps its soil but no longer carries a second railing.
            var boundary = CityEastExitPlanner.Create(layout);
            for (int index = 0; index < layout.Surfaces.Count; index++)
            {
                CitySurfaceDescriptor surface = layout.Surfaces[index];
                if (surface.Kind != CitySurfaceKind.ChurchGround ||
                    !string.Equals(surface.AreaId, church.AreaId,
                        StringComparison.Ordinal))
                {
                    continue;
                }

                Rect bounds = surface.WorldBounds;
                if (boundary.IsEnabled && boundary.InlandClosedBounds.Contains(bounds.center))
                    continue;
                if (!HasNeighbour(layout, surface.Cell + Vector2Int.right) &&
                    !layout.HasRoad(RoadEdge.ForCellFrontage(
                        surface.Cell, Vector2Int.right)))
                {
                    AppendFence(layout, church, spans,
                        new Vector2(bounds.xMax - postInset, bounds.yMin),
                        new Vector2(bounds.xMax - postInset, bounds.yMax));
                }

                if (!HasNeighbour(layout, surface.Cell + Vector2Int.down) &&
                    !layout.HasRoad(RoadEdge.ForCellFrontage(
                        surface.Cell, Vector2Int.down)))
                {
                    AppendFence(layout, church, spans,
                        new Vector2(bounds.xMin, bounds.yMin + postInset),
                        new Vector2(bounds.xMax, bounds.yMin + postInset));
                }
            }

            return spans;
        }

        private static void AppendBoundaryGaps(
            ICollection<Vector2> gaps,
            IReadOnlyList<Rect> apertures,
            float fenceLineX,
            float margin)
        {
            if (apertures == null)
            {
                return;
            }

            for (int index = 0; index < apertures.Count; index++)
            {
                Rect aperture = apertures[index];
                if (aperture.xMin > fenceLineX ||
                    aperture.xMax < fenceLineX)
                {
                    continue;
                }

                gaps.Add(new Vector2(
                    aperture.yMin - margin,
                    aperture.yMax + margin));
            }
        }

        private static bool HasNeighbour(CityLayout layout, Vector2Int cell)
        {
            for (int index = 0; index < layout.Surfaces.Count; index++)
            {
                if (layout.Surfaces[index].Cell == cell)
                {
                    return true;
                }
            }

            return false;
        }

        private static void AppendFence(
            CityLayout layout,
            CityChurchPlan church,
            ICollection<CityChurchGroundFenceSpan> destination,
            Vector2 first,
            Vector2 second)
        {
            float length = Vector2.Distance(first, second);
            if (length <= Tolerance)
            {
                return;
            }

            int count = Mathf.CeilToInt(length / MaximumFenceSpan);
            for (int index = 0; index < count; index++)
            {
                Vector2 start = Vector2.Lerp(first, second, index / (float)count);
                Vector2 end = Vector2.Lerp(first, second, (index + 1f) / count);
                Vector3 firstGround = GroundPoint(layout, church, start);
                Vector3 secondGround = GroundPoint(layout, church, end);
                destination.Add(new CityChurchGroundFenceSpan(
                    firstGround,
                    secondGround,
                    FenceTop(layout, church, firstGround),
                    FenceTop(layout, church, secondGround)));
            }
        }

        private static float FenceTop(
            CityLayout layout,
            CityChurchPlan church,
            Vector3 ground)
        {
            float baseY = ground.y;
            if (ground.x - church.Grounds.xMin <= FenceThickness &&
                layout.ElevationPlan.TrySampleSurface(
                    new Vector2(church.Grounds.xMin, ground.z),
                    CitySurfaceRole.SidewalkTop,
                    out float streetTop,
                    out _))
            {
                baseY = Mathf.Max(baseY, streetTop);
            }

            return baseY + FenceHeight;
        }

        private static Vector3 GroundPoint(
            CityLayout layout,
            CityChurchPlan church,
            Vector2 point)
        {
            for (int index = 0; index < layout.Surfaces.Count; index++)
            {
                CitySurfaceDescriptor surface = layout.Surfaces[index];
                Rect bounds = surface.WorldBounds;
                if (surface.Kind == CitySurfaceKind.ChurchGround &&
                    point.x >= bounds.xMin - Tolerance &&
                    point.x <= bounds.xMax + Tolerance &&
                    point.y >= bounds.yMin - Tolerance &&
                    point.y <= bounds.yMax + Tolerance)
                {
                    return new Vector3(point.x,
                        CityTerrainSurfacePlan.SampleTop(layout, surface, point),
                        point.y);
                }
            }

            return new Vector3(point.x, church.GroundTopY, point.y);
        }
    }

    public readonly struct CityChurchGroundFenceSpan
    {
        internal CityChurchGroundFenceSpan(
            Vector3 first,
            Vector3 second,
            float firstTopY,
            float secondTopY)
        {
            First = first;
            Second = second;
            FirstTopY = firstTopY;
            SecondTopY = secondTopY;
        }

        public Vector3 First { get; }
        public Vector3 Second { get; }
        public float FirstTopY { get; }
        public float SecondTopY { get; }
    }
}
