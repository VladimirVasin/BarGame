using System;
using UnityEngine;

namespace BarPromenade
{
    // Per-body route, retained by its pool slot. The stack runs from the
    // destination back to the next junction. Replanning never moves the body.
    internal sealed class CityFootwayTrip
    {
        private readonly int[] links;
        private readonly int[] recent = new int[8];
        private int count, cursor;
        internal int Goal = -1, Ban = -1, Serial;
        internal float BanMetres;
        internal float Distance { get; set; }
        internal int Next => count > 0 ? links[count - 1] : -1;
        internal Transform Owner;
        internal readonly CityFootwayBypass Bypass = new CityFootwayBypass();
        internal bool TriedBypass;
        private float furthest, withoutProgress;

        internal bool Stuck(float progress, float delta, bool yielding)
        {
            if (yielding || progress > furthest + .15f)
            {
                furthest = progress;
                withoutProgress = 0f;
            }
            else withoutProgress += delta;
            return withoutProgress > 2f;
        }
        internal CityFootwayTrip(int nodes) { links = new int[nodes]; Reset(null); }

        internal void Reset(Transform owner)
        {
            Owner = owner;
            Bypass.Clear();
            TriedBypass = false;
            Clear();
            Goal = Ban = -1;
            furthest = withoutProgress = BanMetres = Distance = 0;
            Serial = cursor = 0;
            Array.Fill(recent, -1);
        }

        internal void Avoid(int link)
        {
            furthest = withoutProgress = 0;
            Ban = link;
            BanMetres = 32f;
            Clear();
        }

        internal void Clear() => count = 0;
        internal void Push(int link) => links[count++] = link;
        internal bool Recent(int link) => Array.IndexOf(recent, link) >= 0;
        internal void Enter(int previous, int link, float metres)
        {
            if (Next == link) count--;
            else Clear();
            furthest = withoutProgress = 0;
            if (previous >= 0)
            {
                int repeats = 0;
                foreach (int other in recent) if (other == previous) ++repeats;
                if (repeats >= 2)
                {
                    Avoid(previous);
                    Goal = -1;
                }
                recent[cursor++ % recent.Length] = previous;
            }
            TriedBypass = false;
            if (previous != Ban && link != Ban && (BanMetres -= metres) <= 0) Ban = -1;
        }
    }

    // One indexed heap for the City. Only a junction, new trip or blocked leg
    // requests a search. No per-frame path lists or city-wide physics scans.
    internal sealed class CityFootwayRouter
    {
        private readonly CityAmbientWalkPlan plan;
        private readonly CityPedestrianPlan graph;
        private readonly float[] cost, length;
        private readonly int[] heap, slot, via;
        private int size;

        internal CityFootwayRouter(CityAmbientWalkPlan plan)
        {
            this.plan = plan;
            graph = plan.Graph;
            int n = graph.Nodes.Count;
            cost = new float[n]; length = new float[n];
            heap = new int[n]; slot = new int[n]; via = new int[n];
        }

        internal bool Find(CityFootwayTrip trip, int start, int incoming, bool child,
            CityWalkerLoad cargo, uint seed, int destination = -1, bool resident = false)
        {
            trip.Clear();
            if (start == destination) return false;
            Array.Fill(cost, float.PositiveInfinity);
            Array.Fill(slot, -1);
            size = 0;
            cost[start] = length[start] = 0;
            Enqueue(start);
            int best = -1;
            float score = float.PositiveInfinity;
            float range = (seed % 8) switch {
                0 when child || graph.Links[incoming].Kind == CityPedestrianLinkKind.Courtyard => 25 + seed / 8 % 46,
                1 when !child => 300 + seed / 8 % 201,
                2 or 3 when !child => 150 + seed / 8 % 151,
                _ => 60 + seed / 8 % 91 };
            while (size > 0)
            {
                int node = Pop();
                if (node == destination) { best = node; break; }
                if (destination < 0 && node != start)
                {
                    var last = graph.Links[via[node]];
                    if (last.Kind == CityPedestrianLinkKind.Sidewalk || last.Kind == CityPedestrianLinkKind.Courtyard)
                    {
                        float deviation = Mathf.Abs(length[node] - range) + cost[node] - length[node];
                        float displacement = (graph.Nodes[node].Position - graph.Nodes[start].Position).magnitude;
                        deviation += Mathf.Max(0f, range * .45f - displacement);
                        deviation += (CityPedestrianStableHash.Combine(seed, (uint)node) & 255u) * .035f;
                        if (child && plan.IsPlaygroundLink(via[node])) deviation -= 25f;
                        if (deviation < score) { best = node; score = deviation; }
                    }
                    if (cost[node] > range + 36f) break;
                }
                var links = graph.GetLinkIndices(node);
                for (int j = 0; j < links.Count; j++)
                {
                    int index = links[j];
                    if (index == trip.Ban || node == start && index == incoming) continue;
                    var link = graph.Links[index];
                    int other = link.Other(node);
                    if (slot[other] == -2 || !resident && !plan.Allows(index, child, cargo) ||
                        resident && plan.IsStair(index) && cargo is CityWalkerLoad.Cart or CityWalkerLoad.Cycle) continue;
                    float metres = plan.Length(index);
                    if (resident && metres <= 0)
                        metres = link.Path?.Length ?? Vector3.Distance(graph.Nodes[node].Position,graph.Nodes[other].Position);
                    float next = cost[node] + metres + (trip.Recent(index) ? 12f : 0f);
                    if (next >= cost[other]) continue;
                    cost[other] = next;
                    length[other] = length[node] + metres;
                    via[other] = index;
                    Enqueue(other);
                }
            }
            if (best < 0) return false;
            trip.Goal = best;
            trip.Distance = length[best];
            for (int node = best; node != start; node = graph.Links[via[node]].Other(node))
                trip.Push(via[node]);
            return true;
        }

        private void Enqueue(int node)
        {
            int i = slot[node];
            if (i < 0) i = size++;
            while (i > 0)
            {
                int parent = (i - 1) / 2;
                if (cost[heap[parent]] <= cost[node]) break;
                slot[heap[i] = heap[parent]] = i;
                i = parent;
            }
            heap[i] = node;
            slot[node] = i;
        }

        private int Pop()
        {
            int root = heap[0], last = heap[--size];
            slot[root] = -2;
            if (size == 0) return root;
            int i = 0;
            while (i * 2 + 1 < size)
            {
                int child = i * 2 + 1;
                if (child + 1 < size && cost[heap[child + 1]] < cost[heap[child]]) child++;
                if (cost[last] <= cost[heap[child]]) break;
                slot[heap[i] = heap[child]] = i;
                i = child;
            }
            heap[i] = last;
            slot[last] = i;
            return root;
        }
    }
}
