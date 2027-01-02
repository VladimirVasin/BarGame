using System;
using System.Collections.Generic;
using UnityEngine;

namespace BarPromenade
{
    internal static class CityHomeFootpaths
    {
        internal static CityWalkingPath[] Create(CityLayout layout, Vector3 Gate, int count,
            Func<Vector3,Vector3> Ground, CityAmbientWalkPlan children = null)
        {
            void GroundLeg(List<Vector3> path, Vector3 target)
            {
                Vector3 from = path[path.Count-1];
                int steps = Mathf.Max(1,Mathf.CeilToInt(Vector3.Distance(from,target)/.45f));
                for (int i=1; i<=steps; i++) Add(path,Ground(Vector3.Lerp(from,target,i/(float)steps)));
            }
            CityPedestrianPlan graph = children?.Graph ?? CityLayoutCache.GetOrCreatePedestrianPlan(layout, layout.Seed);
            if (!CityBusStopWaitPlanner.TryFindNearestNode(graph, Gate, out int start))
                throw new InvalidOperationException("The gate has no street access.");
            float[] distances = CityBusStopWaitPlanner.CreateNodeDistances(graph, start, children);
            var candidates = new List<CityBuildingEntranceDescriptor>(CityBuildingEntrancePlan.ForLayout(layout).Entrances);
            candidates.Sort((a, b) => (a.Threshold - Gate).sqrMagnitude.CompareTo((b.Threshold - Gate).sqrMagnitude));

            var nearest = new List<(float length, int node, CityBuildingEntranceDescriptor house)>(count + 1);
            foreach (var house in candidates)
            {
                if (house.Lot.IsPlayerHome) continue;
                if (nearest.Count == count && Vector3.Distance(house.Threshold, Gate) > nearest[count - 1].length) break;
                Vector3 pavement = house.Points[house.Points.Count - 1];
                int node = PavementNode(layout, graph, distances, pavement);
                if (node < 0) continue;
                float length = Vector3.Distance(Gate, graph.Nodes[start].Position) + distances[node]
                    + Vector3.Distance(graph.Nodes[node].Position, pavement);
                for (int i = 1; i < house.Points.Count; i++) length += Vector3.Distance(house.Points[i - 1], house.Points[i]);
                int at = nearest.Count;
                while (at > 0 && nearest[at - 1].length > length) at--;
                if (at >= count) continue;
                nearest.Insert(at, (length, node, house));
                if (nearest.Count > count) nearest.RemoveAt(count);
            }
            // Same-side households may share an entrance. Never bridge a disconnected road.
            if (children != null) count = nearest.Count;
            var homes = new CityWalkingPath[count];
            if (nearest.Count != count)
                throw new InvalidOperationException("Every participant requires a separate reachable residential doorway.");
            for (int h = 0; h < count; h++)
            {
                var (_, node, house) = nearest[h];
                // One distance field serves all houses. Trace back from the door
                // to the gate, then traverse those links in the reverse order.
                var route = CityResidentWorld.BuildRoute(graph, node, start, distances, children);
                var points = new List<Vector3> { Gate };
                GroundLeg(points, graph.Nodes[start].Position);
                for (int i = route.Links.Length - 1; i >= 0; i--)
                {
                    CityPedestrianLink link = graph.Links[route.Links[i]];
                    Vector3 a = graph.Nodes[route.Nodes[i + 1]].Position;
                    Vector3 b = graph.Nodes[route.Nodes[i]].Position;
                    if (link.Path == null) { Add(points, b); continue; }
                    bool forward = link.FirstNodeIndex == route.Nodes[i + 1];
                    int steps = Mathf.Max(1, Mathf.CeilToInt(link.Path.Length / .5f));
                    for (int step = 1; step <= steps; step++)
                    {
                        float t = step / (float)steps;
                        Vector2 xz = link.Path.SampleDistance(link.Path.Length * (forward ? t : 1f - t)).Position;
                        float y = link.PathHeightSampler?.Invoke(xz) ?? Mathf.Lerp(a.y, b.y, t);
                        Add(points, new Vector3(xz.x, y, xz.y));
                    }
                }
                for (int i = house.Points.Count - 1; i > 0; i--) GroundLeg(points, house.Points[i]);
                Add(points, house.Threshold);
                Add(points, house.Threshold - house.Outward * (CityBuildingAssetProvider.EntranceDepth - .35f));
                homes[h] = new CityWalkingPath(points);
            }
            return homes;
        }

        private static int PavementNode(CityLayout layout, CityPedestrianPlan graph, float[] distances, Vector3 pavement)
        {
            int best = -1;
            float nearest = CityBusStopWaitPlanner.MaximumNodeDistance * CityBusStopWaitPlanner.MaximumNodeDistance;
            for (int i = 0; i < distances.Length; i++)
            {
                if (float.IsInfinity(distances[i]) || graph.IsPrivateWorkNode(i)) continue;
                Vector3 node = graph.Nodes[i].Position;
                float squared = (node - pavement).sqrMagnitude;
                if (squared >= nearest) continue;
                int samples = Mathf.Max(1, Mathf.CeilToInt(Mathf.Sqrt(squared) / .45f));
                bool paved = true;
                for (int step = 1; step <= samples; step++)
                {
                    Vector3 point = Vector3.Lerp(pavement, node, step / (float)samples);
                    if (CityStreetSurfacePlanner.TrySamplePublicSidewalkTop(layout, new Vector2(point.x, point.z),
                        out float y) && Mathf.Abs(y - point.y) < .30f) continue;
                    paved = false;
                    break;
                }
                if (paved) { best = i; nearest = squared; }
            }
            return best;
        }

        private static void Add(List<Vector3> points, Vector3 point)
        {
            if ((points[points.Count - 1] - point).sqrMagnitude > .000001f) points.Add(point);
        }
    }
}
