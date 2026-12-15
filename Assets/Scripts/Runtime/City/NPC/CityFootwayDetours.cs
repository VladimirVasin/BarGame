using UnityEngine;

namespace BarPromenade
{
    // Waypoints belong to a pooled actor. The search scratch space is shared
    // by all walkers in one City and never retained in a route.
    internal sealed class CityFootwayBypass
    {
        internal readonly Vector3[] Points = new Vector3[40];
        internal int Count, Rejoin, Direction;
        internal float Stalled;
        internal Vector3 Target => Points[Count - 1];
        internal void Clear() { Count = 0; Stalled = 0f; }
    }

    internal sealed class CityFootwayDetours
    {
        private const float Spacing = .4f;
        private const int Half = 16, Side = Half * 2 + 1, Limit = 96;
        private readonly Vector3[] points = new Vector3[Side * Side];
        private readonly int[] parent = new int[Side * Side];
        private readonly int[] open = new int[Limit * 4 + 1];
        private readonly float[] priority = new float[Side * Side];
        private readonly int[] depth = new int[Side * Side];
        private readonly RoadWalkableArea pavement;
        private readonly IWalkableArea ground;
        private readonly CityStreetSupportPlan streets;
        private readonly CityPedestrianVehicleTraffic traffic;
        private int lastSearch = -1;
        internal bool Available => lastSearch != Time.frameCount;

        internal CityFootwayDetours(RoadWalkableArea pavement, CityStreetSupportPlan streets,
            CityPedestrianVehicleTraffic traffic, IWalkableArea ground)
        {
            this.pavement = pavement;
            this.streets = streets;
            this.traffic = traffic;
            this.ground = ground;
        }

        // A nearby XZ match alone is never enough, especially under the terraces.
        // Outside the lane require the actual public ground and a supporting floor.
        internal bool Step(Vector3 from, Vector3 desired, float radius, bool allowSoil, out Vector3 feet)
        {
            feet = desired;
            var point = new Vector2(desired.x, desired.z);
            bool lane = pavement.Contains(desired, radius);
            if (!lane && (!allowSoil || ground == null || !ground.Contains(desired, radius))) return false;
            if (streets != null && streets.TrySampleTop(point, out float top, out var kind))
            {
                if (kind != FootstepGroundKind.Stone && kind != FootstepGroundKind.Soil) return false;
                feet.y = top;
            }
            else if (ground != null)
            {
                if (!Physics.Raycast(desired + Vector3.up * .32f, Vector3.down, out var hit, .64f,
                    CityPedestrianCollision.NonPedestrianMask, QueryTriggerInteraction.Ignore) ||
                    hit.normal.y < .87f) return false;
                var floor = hit.collider.GetComponentInParent<FootstepGround>();
                if (floor == null) return false;
                var surface = floor.ResolveKind(hit.triangleIndex);
                if (surface is not (FootstepGroundKind.Soil or FootstepGroundKind.Grass or FootstepGroundKind.Stone)
                    && !(lane && surface == FootstepGroundKind.Wood)) return false;
                feet.y = hit.point.y;
            }
            if (Mathf.Abs(feet.y - desired.y) > .21f || Mathf.Abs(from.y - feet.y) > .205f ||
                traffic != null && traffic.Blocks(feet, radius)) return false;
            int mask = CityPedestrianCollision.NonPedestrianMask;
            Vector3 low = Vector3.up * (radius + .09f), high = Vector3.up * (1.7f - radius);
            if (Physics.CheckCapsule(feet + low, feet + high, radius, mask, QueryTriggerInteraction.Ignore)) return false;
            Vector3 move = feet - from;
            return move.sqrMagnitude < 1e-8f || !Physics.CapsuleCast(from + low, from + high, radius,
                move.normalized, move.magnitude, mask, QueryTriggerInteraction.Ignore);
        }

        private bool Segment(Vector3 from, Vector3 to, float radius, bool allowSoil, out Vector3 last)
        {
            last = from;
            int n = Mathf.Max(1, Mathf.CeilToInt(Vector3.Distance(from, to) / .20f));
            for (int i = 1; i <= n; ++i)
                if (!Step(last, Vector3.Lerp(from, to, i / (float)n), radius, allowSoil, out last)) return false;
            return true;
        }

        internal bool Find(CityFootwayBypass path, Vector3 start, Vector3 goal, float radius, bool allowSoil)
        {
            path.Clear();
            if (!Available || (start - goal).sqrMagnitude > Half * Half * Spacing * Spacing ||
                (start - goal).sqrMagnitude < .01f) return false;
            lastSearch = Time.frameCount;
            if (Segment(start, goal, radius, allowSoil, out Vector3 end))
            {
                path.Points[path.Count++] = end;
                return true;
            }
            System.Array.Fill(parent, -1);
            int origin = Side * Half + Half;
            points[origin] = start;
            parent[origin] = origin;
            depth[origin] = 0;
            open[0] = origin;
            int count = 1;
            for (int round = 0; round < Limit && count > 0; round++)
            {
                int pick = 0;
                for (int i = 1; i < count; i++)
                    if (priority[open[i]] < priority[open[pick]]) pick = i;
                int at = open[pick];
                open[pick] = open[--count];
                Vector3 current = points[at];
                if (at != origin && (current - goal).sqrMagnitude < 2.25f &&
                    Segment(current, goal, radius, allowSoil, out end))
                {
                    path.Points[path.Count++] = end;
                    for (; at != origin; at = parent[at]) path.Points[path.Count++] = points[at];
                    return true;
                }
                if (depth[at] >= path.Points.Length - 2) continue;
                for (int d = 0; d < 4; d++)
                {
                    int x = at % Side + (d == 0 ? 1 : d == 1 ? -1 : 0);
                    int z = at / Side + (d == 2 ? 1 : d == 3 ? -1 : 0);
                    if ((uint)x >= Side || (uint)z >= Side) continue;
                    int next = x + Side * z;
                    if (parent[next] >= 0) continue;
                    Vector3 target = start + new Vector3(x - Half, 0, z - Half) * Spacing;
                    target.y = current.y;
                    if (!Segment(current, target, radius, allowSoil, out points[next])) continue;
                    parent[next] = at;
                    depth[next] = depth[at] + 1;
                    priority[next] = depth[next] * Spacing + Vector3.Distance(points[next], goal) * 1.3f;
                    open[count++] = next;
                }
            }
            return false;
        }
    }
}
