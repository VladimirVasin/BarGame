using System.Collections.Generic;
using UnityEngine;

namespace BarPromenade
{
    /// <summary>The wild beach turns inland beside the last service yard and returns as a low outer bank.</summary>
    public readonly struct CityEastCovePlan
    {
        private const float Throat = 30f;
        private const float Across = 152f;
        private const float OutlinePitch = 1f;
        private readonly CityLayout layout;
        private readonly CitySurfaceDescriptor yard;
        private readonly float waterY;

        internal CitySurfaceDescriptor Beach { get; }
        public Rect Bounds { get; }
        public float WalkableSouthZ => Beach.WorldBounds.yMin;
        public float WalkableEndX { get; }

        private CityEastCovePlan(CityLayout layout, CitySurfaceDescriptor beach,
            CitySurfaceDescriptor yard, CitySurfaceDescriptor sea)
        {
            this.layout = layout;
            this.yard = yard;
            Beach = beach;
            waterY = sea.PhysicalTopY;
            float rim = beach.WorldBounds.xMax;
            Bounds = Rect.MinMaxRect(rim, beach.WorldBounds.yMax - 90f, rim + Across,
                beach.WorldBounds.yMax + Across);
            WalkableEndX = rim;
            // The first bank narrows to a point against the back of the beach.
            float low = rim, high = rim + Throat;
            for (int iteration = 0; iteration < 16; iteration++)
            {
                float x = (low + high) * .5f;
                if (ShoreZ(x) > beach.WorldBounds.yMin) low = x;
                else high = x;
            }
            WalkableEndX = (low + high) * .5f;
        }

        public static bool TryCreate(CityLayout layout, out CityEastCovePlan cove)
        {
            cove = default;
            if (layout == null || !layout.SpatialPlan.IsCompactCoastal) return false;
            CitySurfaceDescriptor sand = default, yard = default, water = default;
            foreach (CitySurfaceDescriptor surface in layout.Surfaces)
            {
                if (surface.Cell.x != 16) continue;
                if (surface.Cell.y == 12 && surface.Kind == CitySurfaceKind.Beach) sand = surface;
                if (surface.Cell.y == 11) yard = surface;
                if (surface.Cell.y == 13 && surface.IsWater) water = surface;
            }
            if (sand.WorldBounds.width == 0f || yard.WorldBounds.width == 0f ||
                water.WorldBounds.width == 0f) return false;
            cove = new CityEastCovePlan(layout, sand, yard, water);
            return true;
        }

        // One smooth tongue of sand, its sheltered hollow and the opposite bank.
        // Offsets are relative to the physical sand/sea joint of the last beach cell.
        internal float ShoreOffset(float x)
            => OffsetAtDistance(x - Bounds.xMin);

        internal static float OffsetAtDistance(float dx)
        {
            if (dx <= Throat) return -40f * Mathf.SmoothStep(0f, 1f, dx / Throat);
            const float farSpit = 51f;
            if (dx <= farSpit) return -40f + 31f * Mathf.SmoothStep(0f, 1f, (dx - Throat) / (farSpit - Throat));
            return -9f - 8f * Mathf.SmoothStep(0f, 1f, (dx - farSpit) / 40f);
        }

        public float ShoreZ(float x) => Beach.WorldBounds.yMax + ShoreOffset(x);

        public float SampleHeight(Vector2 point)
        {
            float dx = point.x - Bounds.xMin;
            float inland = ShoreZ(point.x) - point.y;
            float shoreTop = waterY + .32f;
            float farBank = Mathf.SmoothStep(0f, 1f, (dx - 12f) / 28f);
            // The sea shelf rolls continuously under the surface. The distant bank
            // is mostly beach ridge and drops in and out of the sea fog.
            float slope = Mathf.Lerp(.225f, .14f, farBank);
            float dune = Mathf.Sin(point.x * .21f + point.y * .14f) * .13f +
                         Mathf.Sin(point.x * .08f - point.y * .19f) * .10f;
            float dry = Mathf.Max(inland, 0f);
            float bankHeight = Mathf.Lerp(5.4f, 1.9f, farBank);
            float bank = bankHeight * (1f - Mathf.Exp(-slope * dry / bankHeight));
            // A short steep sand face beside the fence backs the walkable beach.
            float back = Mathf.SmoothStep(0f, 1f, (WalkableSouthZ - point.y) / 2.4f) *
                         Mathf.SmoothStep(0f, 1f, dry / 4f) * (1f - farBank);
            float natural = shoreTop + bank + back * 1.9f + dune * Mathf.SmoothStep(0f, 1f, dry / 5f) +
                            Mathf.Min(0f, inland) * slope;
            if (dx >= 7f) return natural;

            // Exact incoming profiles at the old cell border, including the yard
            // above the sand and the underwater tangent beyond the old waterline.
            var edge = new Vector2(Bounds.xMin, point.y - ShoreOffset(point.x));
            float oldTop;
            if (edge.y < WalkableSouthZ)
            {
                edge.y = Mathf.Max(edge.y, yard.WorldBounds.yMin);
                oldTop = CityTerrainSurfacePlan.SampleTop(layout, yard, edge);
            }
            else if (edge.y > Beach.WorldBounds.yMax)
                oldTop = CitySeacoastSeaLayout.SampleSeabedTop(layout, Beach, edge);
            else
                oldTop = CityTerrainSurfacePlan.SampleTop(layout, Beach, edge);
            return Mathf.Lerp(oldTop, natural, Mathf.SmoothStep(0f, 1f, dx / 7f));
        }

        public Vector2[] SandOutline() => Outline(Bounds.xMax, Bounds.yMin, false);
        public Vector2[] WaterOutline() => Outline(Bounds.xMax, Bounds.yMax, true);
        public Vector2[] WalkableOutline() => Outline(WalkableEndX, WalkableSouthZ, false);

        private Vector2[] Outline(float end, float straightZ, bool water)
        {
            int spans = Mathf.CeilToInt((end - Bounds.xMin) / OutlinePitch);
            var points = new List<Vector2>(spans + 3);
            points.Add(new Vector2(Bounds.xMin, straightZ));
            if (Mathf.Abs(ShoreZ(end) - straightZ) > .001f)
                points.Add(new Vector2(end, straightZ));
            for (int i = spans; i >= 0; --i)
            {
                float x = Mathf.Min(end, Bounds.xMin + i * OutlinePitch);
                points.Add(new Vector2(x, ShoreZ(x)));
            }
            if (water) points.Reverse();
            return points.ToArray();
        }

        internal void AppendWalkablePatches(List<Vector2[]> destination)
        {
            // Overlap the old walk rectangle so its agent-radius inset doesn't
            // create an invisible wall on the former grid boundary.
            float west = Bounds.xMin - CityGroundTraversalPlanner.ConnectorReach;
            for (float east = Bounds.xMin; west < WalkableEndX; east = Mathf.Min(east + OutlinePitch, WalkableEndX))
            {
                bool tip = east == WalkableEndX;
                Vector2 a = new Vector2(west, WalkableSouthZ);
                Vector2 b = new Vector2(east, WalkableSouthZ);
                Vector2 d = new Vector2(west, ShoreZ(west));
                destination.Add(tip ? new[] { a, b, d } :
                    new[] { a, b, new Vector2(east, ShoreZ(east)), d });
                west = east;
            }
        }
    }
}
