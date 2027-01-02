using System;
using System.Collections.Generic;
using UnityEngine;

namespace BarPromenade
{
    /// <summary>The fair's aisles join the west street. Shared pavement and
    /// entrance plans carry each participant from there into a different house.</summary>
    internal sealed class CityFairHomeRoutes
    {
        private readonly CityFairPlan fair;
        private readonly CityBuildingEntrancePlan entrances;
        private readonly CityStreetSupportPlan streets;
        private readonly CityWalkingPath[] homes;
        internal readonly Vector3 Gate;

        internal CityFairHomeRoutes(CityFairPlan fair, int count)
        {
            this.fair = fair;
            CityLayout layout = fair.Layout;
            entrances = CityBuildingEntrancePlan.ForLayout(layout);
            streets = CityStreetSurfacePlanner.Create(layout).SupportPlan;
            Gate = Ground(new Vector3(fair.Bounds.xMin - .4f, 0f, fair.CenterPathNorth.z));
            homes = CityHomeFootpaths.Create(layout, Gate, count, Ground);
        }

        internal CityWalkingPath Home(int index) => homes[index];

        internal void Assign(int night, int[] order)
        {
            var random = new System.Random(unchecked(fair.Layout.Seed * 397 ^ night));
            for (int i = 0; i < order.Length; i++)
            {
                int j = random.Next(i + 1);
                order[i] = order[j];
                order[j] = i;
            }
        }

        internal CityWalkingPath ToGate(int slot, Vector3 origin)
        {
            var path = new List<Vector3> { origin };
            int vendorCount = fair.Stalls.Length;
            int child = slot - vendorCount - fair.AdultPositions.Length;
            if (slot < vendorCount)
            {
                // Walk sideways from behind the counter between its legs and the rear shelf.
                var stall = fair.Stalls[slot];
                float side = Mathf.Sign(fair.Bounds.center.x - stall.Position.x);
                GroundLeg(path, origin + Vector3.right * side * 1.95f);
            }
            if (child == 2)
                GroundLeg(path, new Vector3(fair.Bounds.xMax - .80f, 0f, origin.z));
            bool south = child == 1 || child < 0 && origin.z < fair.BoundaryZ;
            float lane = (south ? fair.CenterPathSouth.z : fair.CenterPathNorth.z) + (slot % 3 - 1) * .36f;
            GroundLeg(path, new Vector3(path[path.Count - 1].x, 0f, lane));
            GroundLeg(path, new Vector3(Gate.x, 0f, lane));
            GroundLeg(path, Gate);
            return new CityWalkingPath(path);
        }

        private void GroundLeg(List<Vector3> points, Vector3 goal)
        {
            Vector3 from = points[points.Count - 1];
            int steps = Mathf.Max(1, Mathf.CeilToInt(Vector2.Distance(new Vector2(from.x, from.z),
                new Vector2(goal.x, goal.z)) / .45f));
            for (int i = 1; i <= steps; i++) Add(points, Ground(Vector3.Lerp(from, goal, i / (float)steps)));
        }

        private Vector3 Ground(Vector3 point)
        {
            var xz = new Vector2(point.x, point.z);
            if (!entrances.TrySampleTop(xz, out point.y) && !streets.TrySampleTop(xz, out point.y, out _))
                point.y = fair.SampleGroundY(point);
            return point;
        }

        private static void Add(List<Vector3> points, Vector3 point)
        {
            if ((points[points.Count - 1] - point).sqrMagnitude > .000001f) points.Add(point);
        }
    }
}
