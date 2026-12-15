using System;
using System.Collections.Generic;
using UnityEngine;

namespace BarPromenade
{
    /// <summary>Background journeys reuse the street graph and its authored pavement heights.</summary>
    internal sealed class CityAmbientWalkPlan
    {
        private const float CellSize = 16f;
        private const float EntrySpacing = 3.5f;
        private const float PlatformClearance = 2.5f;
        private readonly CityPedestrianPlan streets;
        internal CityPedestrianPlan Graph => streets;
        private readonly float[] lengths;
        private readonly bool[] steps;
        private readonly bool[] busy;
        private readonly bool[] childLinks;
        private readonly bool[] playgroundLinks;
        private readonly Dictionary<Vector2Int, List<Entry>> cells = new Dictionary<Vector2Int, List<Entry>>();

        internal readonly struct Entry
        {
            public readonly int Link;
            public readonly float Distance;
            public readonly Vector3 Position;

            public Entry(int link, float distance, Vector3 position)
            {
                Link = link;
                Distance = distance;
                Position = position;
            }
        }

        public CityAmbientWalkPlan(CityPedestrianPlan streets, CityLayout layout = null,
            IReadOnlyList<CityBusPlan> busPlans = null, IReadOnlyList<Rect> childExclusions = null,
            string playgroundRoutePrefix = null, string slideRoutePrefix = null, string bridgeRoutePrefix = null,
            string seesawRoutePrefix = null)
        {
            this.streets = streets;
            lengths = new float[streets.Links.Count];
            steps = new bool[lengths.Length];
            busy = new bool[lengths.Length];
            childLinks = new bool[lengths.Length];
            playgroundLinks = new bool[lengths.Length];
            var platforms = new List<Vector3>();
            var publicEntrances = new List<Vector3>();
            if (layout != null)
            {
                if (busPlans != null)
                    foreach (var platform in CityBusNetworkFurniture.Platforms(busPlans))
                        platforms.Add(CityBusStopWaitPlanner.StandingPosition(platform.line, platform.stop, layout));
                foreach (BuildingLot lot in layout.BuildingLots)
                    if (lot.IsSupermarket || lot.IsBar) publicEntrances.Add(lot.SidewalkArrivalPosition);
            }

            for (int index = 0; index < lengths.Length; index++)
            {
                CityPedestrianLink link = streets.Links[index];
                bool stair = link.Kind == CityPedestrianLinkKind.Stair;
                bool playground = link.Kind == CityPedestrianLinkKind.Courtyard &&
                    (playgroundRoutePrefix != null && link.Id.StartsWith(playgroundRoutePrefix, StringComparison.Ordinal) ||
                     slideRoutePrefix != null && link.Id.StartsWith(slideRoutePrefix, StringComparison.Ordinal) ||
                     bridgeRoutePrefix != null && link.Id.StartsWith(bridgeRoutePrefix, StringComparison.Ordinal) ||
                     seesawRoutePrefix != null && link.Id.StartsWith(seesawRoutePrefix, StringComparison.Ordinal));
                if (!IsPublic(link)) continue;

                Vector3 first = streets.Nodes[link.FirstNodeIndex].Position;
                Vector3 last = streets.Nodes[link.SecondNodeIndex].Position;
                float length = link.Path?.Length ?? Vector2.Distance(Xz(first), Xz(last));
                if (length < .0001f) continue;
                // A curb is a step, not a ramp. Very short surveyed slices must
                // remain in the topology even if they take less than one stride.
                float rise = Mathf.Abs(first.y - last.y);
                steps[index] = stair || rise > .20f && rise > .22f * length;

                lengths[index] = length;
                playgroundLinks[index] = playground;
                childLinks[index] = link.Kind != CityPedestrianLinkKind.Crosswalk && !TouchesChildExclusion(link.Path, first, last, childExclusions);
                // Arrivals use open pavements. Stair flights and their landings
                // are connected travel, including the final join to the sidewalk.
                if (steps[index] || link.Kind == CityPedestrianLinkKind.Crosswalk) continue;
                Vector3 middle = Sample(index, length * .5f, out _);
                busy[index] = link.Id.StartsWith("coast", StringComparison.Ordinal) ||
                    link.Id.StartsWith("river-promenade:", StringComparison.Ordinal) ||
                    (layout != null &&
                     layout.TryGetArea(Vector2Int.FloorToInt(layout.GetWorldGridCoordinate(middle)), out CityAreaDefinition area) &&
                     (area.Feature == CityAreaFeatureKind.CentralPark || area.Feature == CityAreaFeatureKind.NorthWaterfront)) ||
                    NearEntrance(middle, publicEntrances);
                if (link.Kind != CityPedestrianLinkKind.Sidewalk && !playground ||
                    length < (playground ? 1.6f : 5f)) continue;
                int count = Mathf.Max(1, Mathf.FloorToInt(length / EntrySpacing));
                for (int i = 0; i < count; i++)
                {
                    float distance = length * (i + .5f) / count;
                    Vector3 position = Sample(index, distance, out _);
                    // Reserve only the arrival zone. A bus platform never cuts
                    // the through lane in half.
                    if (NearPlatform(position, platforms)) continue;
                    Vector2Int cell = CellAt(position);
                    if (!cells.TryGetValue(cell, out List<Entry> entries))
                        cells.Add(cell, entries = new List<Entry>());
                    entries.Add(new Entry(index, distance, position));
                }
            }
        }

        public float Length(int link) => lengths[link];
        public string LinkId(int link) => streets.Links[link].Id;
        internal static bool IsPublic(CityPedestrianLink link) => !link.IsPrivateEntrance &&
            !link.Id.StartsWith("ridge-kiosk-court:", StringComparison.Ordinal);

        public bool IsStair(int link) => steps[link];
        internal bool Crossing(int link) => streets.Links[link].Kind == CityPedestrianLinkKind.Crosswalk;
        internal bool Allows(int link, bool child, CityWalkerLoad cargo) =>
            lengths[link] > 0f && (!child || childLinks[link]) &&
            (!steps[link] || cargo is not (CityWalkerLoad.Cart or CityWalkerLoad.Cycle));

        internal int CrossingExit(int linkIndex, int node)
        {
            for (int depth = 0; depth < 4; depth++)
            {
                node = streets.Links[linkIndex].Other(node);
                if (streets.Nodes[node].IsCrosswalkEntry) break;
                int next = -1;
                foreach (int link in streets.GetLinkIndices(node))
                    if (link != linkIndex && Crossing(link)) { next = link; break; }
                if (next < 0) break;
                linkIndex = next;
            }
            return node;
        }
        public bool AllowsChild(int link) => childLinks[link];
        internal bool IsPlaygroundLink(int link) => playgroundLinks[link];
        public bool IsBusy(int link) => busy[link];
        public int LaneLimit(int link) => busy[link] && lengths[link] >= 14f ? 2 : 1;

        public void CollectEntries(Vector3 center, float radius, List<Entry> buffer)
        {
            buffer.Clear();
            Vector2Int first = CellAt(center - Vector3.one * radius);
            Vector2Int last = CellAt(center + Vector3.one * radius);
            for (int x = first.x; x <= last.x; x++)
            for (int y = first.y; y <= last.y; y++)
                if (cells.TryGetValue(new Vector2Int(x, y), out List<Entry> entries))
                    buffer.AddRange(entries);
        }

        public IReadOnlyList<int> GetContinuations(int linkIndex, int direction, out int node)
        {
            CityPedestrianLink link = streets.Links[linkIndex];
            node = direction > 0 ? link.SecondNodeIndex : link.FirstNodeIndex;
            return streets.GetLinkIndices(node);
        }

        public int DirectionFrom(int link, int node) => streets.Links[link].FirstNodeIndex == node ? 1 : -1;

        public float ProjectDistance(int linkIndex, Vector3 position)
        {
            CityPedestrianLink link = streets.Links[linkIndex];
            if (link.Path != null) return link.Path.Project(Xz(position)).DistanceAlong;
            Vector2 from = Xz(streets.Nodes[link.FirstNodeIndex].Position);
            Vector2 direction = (Xz(streets.Nodes[link.SecondNodeIndex].Position) - from).normalized;
            return Mathf.Clamp(Vector2.Dot(Xz(position) - from, direction), 0f, lengths[linkIndex]);
        }

        public Vector3 Sample(int linkIndex, float distance, out Vector3 tangent)
        {
            CityPedestrianLink link = streets.Links[linkIndex];
            Vector3 first = streets.Nodes[link.FirstNodeIndex].Position;
            Vector3 last = streets.Nodes[link.SecondNodeIndex].Position;
            float fraction = Mathf.Clamp01(distance / lengths[linkIndex]);
            if (link.Path == null)
            {
                tangent = Vector3.ProjectOnPlane(last - first, Vector3.up).normalized;
                return Vector3.Lerp(first, last, fraction);
            }
            CityRoadSample sample = link.Path.SampleDistance(distance);
            tangent = new Vector3(sample.Tangent.x, 0f, sample.Tangent.y);
            return new Vector3(sample.Position.x, link.PathHeightSampler != null
                ? link.PathHeightSampler(sample.Position) : Mathf.Lerp(first.y, last.y, fraction), sample.Position.y);
        }

        private static bool NearPlatform(Vector3 position, List<Vector3> platforms)
        {
            foreach (Vector3 platform in platforms)
                if (Mathf.Abs(platform.y - position.y) < 1.6f &&
                    (Xz(position) - Xz(platform)).sqrMagnitude < PlatformClearance * PlatformClearance) return true;
            return false;
        }

        private static bool TouchesChildExclusion(CityRoadPath path, Vector3 first, Vector3 last,
            IReadOnlyList<Rect> exclusions)
        {
            if (exclusions == null) return false;
            Rect bounds = path?.Bounds ?? Rect.MinMaxRect(Mathf.Min(first.x, last.x), Mathf.Min(first.z, last.z),
                Mathf.Max(first.x, last.x), Mathf.Max(first.z, last.z));
            // Include lateral manoeuvres around the centreline.
            const float margin = 1f;
            bounds = Rect.MinMaxRect(bounds.xMin - margin, bounds.yMin - margin,
                bounds.xMax + margin, bounds.yMax + margin);
            foreach (Rect exclusion in exclusions)
                if (exclusion.Overlaps(bounds)) return true;
            return false;
        }

        private static bool NearEntrance(Vector3 point, List<Vector3> entrances)
        {
            foreach (Vector3 entrance in entrances)
                if ((point - entrance).sqrMagnitude < 18f * 18f) return true;
            return false;
        }

        private static Vector2 Xz(Vector3 position) => new Vector2(position.x, position.z);
        private static Vector2Int CellAt(Vector3 position) =>
            new Vector2Int(Mathf.FloorToInt(position.x / CellSize), Mathf.FloorToInt(position.z / CellSize));
    }
}
