#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEngine;

namespace BarPromenade
{
    // For the Scene view and focused tests only. Count each undirected arc once,
    // along the actual centreline (including grades), never by tile or lane width.
    internal sealed class CityFootwaySurvey
    {
        internal readonly int[] Component;
        internal readonly List<float> Metres = new List<float>();
        internal readonly List<int> Ends = new List<int>();
        internal readonly float[] ByKind = new float[Enum.GetValues(typeof(CityPedestrianLinkKind)).Length];
        internal int Largest { get; private set; } = -1;
        internal float Total { get; private set; }
        internal float OutsideLargest => Largest < 0 ? 0 : Total - Metres[Largest];

        internal CityFootwaySurvey(CityPedestrianPlan graph, Func<int, bool> allowed)
        {
            Component = new int[graph.Links.Count];
            Array.Fill(Component, -1);
            var pending = new Queue<int>();
            var degree = new int[graph.Nodes.Count];
            for (int i = 0; i < Component.Length; i++)
            {
                if (Component[i] >= 0 || !allowed(i)) continue;
                int group = Metres.Count;
                Component[i] = group;
                pending.Enqueue(i);
                float metres = 0;
                while (pending.Count > 0)
                {
                    int index = pending.Dequeue();
                    CityPedestrianLink link = graph.Links[index];
                    float length = Length(graph, link);
                    metres += length;
                    ByKind[(int)link.Kind] += length;
                    Visit(link.FirstNodeIndex);
                    Visit(link.SecondNodeIndex);
                }
                Metres.Add(metres);
                Total += metres;
                if (Largest < 0 || metres > Metres[Largest]) Largest = group;

                void Visit(int node)
                {
                    if (++degree[node] > 1) return;
                    foreach (int next in graph.GetLinkIndices(node))
                        if (Component[next] < 0 && allowed(next))
                        {
                            Component[next] = group;
                            pending.Enqueue(next);
                        }
                }
            }
            for (int i = 0; i < degree.Length; i++)
                if (degree[i] == 1) Ends.Add(i);
        }

        internal static float Length(CityPedestrianPlan graph, CityPedestrianLink link)
        {
            Vector3 previous = graph.Nodes[link.FirstNodeIndex].Position;
            Vector3 end = graph.Nodes[link.SecondNodeIndex].Position;
            if (link.Path == null) return Vector3.Distance(previous, end);
            float length = 0;
            for (int i = 1; i < link.Path.Vertices.Count; i++)
            {
                Vector2 p = link.Path.Vertices[i];
                Vector3 next = i == link.Path.Vertices.Count - 1 ? end : new Vector3(p.x,
                    link.PathHeightSampler?.Invoke(p) ?? Mathf.Lerp(previous.y, end.y,
                        1f / (link.Path.Vertices.Count - i)), p.y);
                length += Vector3.Distance(previous, next);
                previous = next;
            }
            return length;
        }

        // Sample the whole public strip, not just its endpoints. A projected
        // centreline may be blocked even where another shoulder is usable.
        internal readonly struct Finding
        {
            internal readonly int Link;
            internal readonly Vector3 Position;
            internal readonly string Reason;
            internal Finding(int link, Vector3 point, string reason)
            { Link = link; Position = point; Reason = reason; }
        }

        internal List<Finding> Check(CityAmbientWalkPlan plan, RoadWalkableArea area,
            CityStreetSupportPlan support, bool live)
        {
            var issues = new List<Finding>();
            const float radius = CityPedestrianPlanner.AgentRadius;
            for (int link = 0; link < Component.Length; link++)
            {
                if (Component[link] < 0 || plan.Length(link) <= 0) continue;
                int count = Mathf.CeilToInt(plan.Length(link) / radius);
                Vector3 last = plan.Sample(link, 0, out _);
                for (int i = 0; i <= count; ++i)
                {
                    Vector3 point = plan.Sample(link, plan.Length(link) * i / count, out var tangent);
                    string reason = null;
                    if (!area.Contains(point, radius)) reason = "capsule";
                    else if (!plan.IsStair(link) && Mathf.Abs(point.y - last.y) > .24f) reason = "step";
                    else if (plan.LinkId(link).StartsWith("sidewalk:", StringComparison.Ordinal) &&
                        (!support.TrySampleTop(new Vector2(point.x, point.z), out float y, out _) ||
                         Mathf.Abs(y - point.y) > .22f)) reason = "support";
                    else if (live && Blocked(point))
                    {
                        Vector3 right = Vector3.Cross(Vector3.up, tangent) * .45f;
                        if (Closed(point + right) && Closed(point - right)) reason = "obstacle";
                    }
                    if (reason != null)
                    {
                        issues.Add(new Finding(link, point, reason));
                        break;
                    }
                    last = point;
                }
            }
            return issues;

            bool Closed(Vector3 p) => !area.Contains(p, radius) || Blocked(p);
            bool Blocked(Vector3 p) => Physics.CheckCapsule(p + Vector3.up * (radius + .1f),
                p + Vector3.up * 1.35f, radius, CityPedestrianCollision.NonPedestrianMask, QueryTriggerInteraction.Ignore);
        }

        public override string ToString() => $"{Total:F1} m, {Metres.Count} components, {OutsideLargest:F1} m outside largest, " +
            $"{Ends.Count} ends, sidewalks {ByKind[0]:F1} m, turns {ByKind[1]:F1} m, crossings {ByKind[2]:F1} m, " +
            $"courts {ByKind[3]:F1} m, stairs {ByKind[5]:F1} m";
    }
}
#endif
