using System.Collections.Generic;
using UnityEngine;

namespace BarPromenade
{
    // A crossing has two intervals in route metres. A waiting bus must stay
    // outside the entire sweep, including where the other bus will leave it.
    internal sealed class CityBusConflictZones
    {
        private const float SampleSpacing = 1f;
        internal const float BodyPadding = .12f;
        private const float GridSize = 12f;

        private readonly struct Interval
        {
            private readonly float start, length, lap;

            internal Interval(int first, int last, Survey route)
            {
                // Include the unsampled metre at each end, also across the lap seam.
                start = (first - 1) * route.Spacing;
                length = (last - first + 2) * route.Spacing;
                lap = route.Plan.LoopLength;
            }

            internal float DistanceToEntry(float station)
            {
                float inside = Mathf.Repeat(station - start, lap);
                return inside <= length ? 0f : lap - inside;
            }
            internal float Length => length;
        }

        private sealed class Survey
        {
            internal readonly CityBusPlan Plan;
            internal readonly float Spacing, Radius;
            internal readonly CityTrafficHull[] Hulls;
            internal readonly Dictionary<Vector2Int, List<int>> Grid = new Dictionary<Vector2Int, List<int>>();

            internal Survey(CityBusDirector bus)
            {
                Plan = bus.Plan;
                int count = Mathf.CeilToInt(Plan.LoopLength / SampleSpacing);
                Spacing = Plan.LoopLength / count;
                Bounds bounds = bus.Actor.LocalVisualBounds;
                Radius = bounds.extents.magnitude + BodyPadding;
                Hulls = new CityTrafficHull[count];
                float start = 0f;
                int slot = 0;
                var link = Plan.Links[Plan.OrderedLinkIndices[slot]];
                for (int i = 0; i < count; i++)
                {
                    float station = i * Spacing;
                    while (station >= start + link.Length && slot + 1 < Plan.OrderedLinkIndices.Count)
                    {
                        start += link.Length;
                        link = Plan.Links[Plan.OrderedLinkIndices[++slot]];
                    }
                    CityBusActor.EvaluateLink(link, station - start, out var point, out var heading);
                    var hull = new CityTrafficHull(point, Quaternion.LookRotation(heading), bounds, BodyPadding);
                    Hulls[i] = hull;
                    var cell = Cell(hull.Centre);
                    if (!Grid.TryGetValue(cell, out var stations)) Grid.Add(cell, stations = new List<int>());
                    stations.Add(i);
                }
            }

            private static Vector2Int Cell(Vector3 p) =>
                new Vector2Int(Mathf.FloorToInt(p.x / GridSize), Mathf.FloorToInt(p.z / GridSize));

            internal void FindContacts(Survey other, HashSet<Vector2Int> contacts)
            {
                float reach = Radius + other.Radius;
                for (int i = 0; i < Hulls.Length; i++)
                {
                    var hull = Hulls[i];
                    Vector3 forward = hull.Rotation * Vector3.forward;
                    var lo = Cell(hull.Centre - Vector3.one * reach);
                    var hi = Cell(hull.Centre + Vector3.one * reach);
                    for (int x = lo.x; x <= hi.x; x++)
                    for (int z = lo.y; z <= hi.y; z++)
                    {
                        if (!other.Grid.TryGetValue(new Vector2Int(x, z), out var stations)) continue;
                        foreach (int j in stations)
                        {
                            if (this == other)
                            {
                                int delta = Mathf.Abs(j - i);
                                if (Mathf.Min(delta, Hulls.Length - delta) * Spacing <= reach) continue;
                            }
                            var candidate = other.Hulls[j];
                            // Buses following the same lane keep their physical following gap.
                            if (Vector3.Dot(forward, candidate.Rotation * Vector3.forward) > .9f) continue;
                            if (hull.Overlaps(candidate)) contacts.Add(new Vector2Int(i, j));
                        }
                    }
                }
            }
        }

        private readonly List<(Interval Own, Interval Other)>[,] zones;

        internal CityBusConflictZones(CityBusDirector[] fleet)
        {
            int lines = fleet.Length / CityBusDirector.VehiclesPerLine;
            zones = new List<(Interval, Interval)>[lines, lines];
            var routes = new Survey[lines];
            for (int b = 0; b < lines; b++)
            {
                var bus = fleet[b * CityBusDirector.VehiclesPerLine];
                if (bus.Plan.IsEmpty) continue;
                routes[b] = new Survey(bus);
                for (int a = 0; a <= b; a++)
                    if (routes[a] != null) BuildPair(a, b, routes[a], routes[b]);
            }
        }

        private void BuildPair(int a, int b, Survey first, Survey second)
        {
            zones[a, b] = new List<(Interval, Interval)>();
            if (a != b) zones[b, a] = new List<(Interval, Interval)>();
            var contacts = new HashSet<Vector2Int>();
            first.FindContacts(second, contacts);
            var pending = new Stack<Vector2Int>();
            foreach (var seed in new List<Vector2Int>(contacts))
            {
                if (!contacts.Remove(seed)) continue;
                Vector2Int lo = seed, hi = seed;
                pending.Push(seed);
                while (pending.Count > 0)
                {
                    var at = pending.Pop();
                    lo = Vector2Int.Min(lo, at);
                    hi = Vector2Int.Max(hi, at);
                    // Adjacent pairs of overlapping footprints form one manoeuvre.
                    // Keep unwrapped coordinates while joining the ends of either lap.
                    for (int dx = -1; dx <= 1; dx++)
                    for (int dy = -1; dy <= 1; dy++)
                    {
                        var next = new Vector2Int(at.x + dx, at.y + dy);
                        var key = new Vector2Int(Wrap(next.x, first.Hulls.Length), Wrap(next.y, second.Hulls.Length));
                        if (contacts.Remove(key)) pending.Push(next);
                    }
                }
                var firstRange = new Interval(lo.x, hi.x, first);
                var secondRange = new Interval(lo.y, hi.y, second);
                zones[a, b].Add((firstRange, secondRange));
                if (a != b) zones[b, a].Add((secondRange, firstRange));
            }
        }

        private static int Wrap(int index, int count) => (index % count + count) % count;

        internal float HoldDistance(int ownLine, float station, int otherLine, float otherStation,
            float approach, bool otherHasPriority, out float exit)
        {
            float hold = float.PositiveInfinity;
            exit = 0f;
            foreach (var zone in zones[ownLine, otherLine])
            {
                float entry = zone.Own.DistanceToEntry(station);
                if (entry <= 0f || entry > approach) continue;
                float otherEntry = zone.Other.DistanceToEntry(otherStation);
                if (otherEntry == 0f || otherHasPriority && otherEntry <= approach)
                {
                    hold = Mathf.Min(hold, entry);
                    exit = Mathf.Max(exit, entry + zone.Own.Length);
                }
            }
            return hold;
        }

        internal bool BothInside(int a, float first, int b, float second)
        {
            foreach (var zone in zones[a, b])
                if (zone.Own.DistanceToEntry(first) == 0f && zone.Other.DistanceToEntry(second) == 0f) return true;
            return false;
        }
    }
}
