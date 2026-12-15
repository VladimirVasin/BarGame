using System;
using System.Collections.Generic;
using UnityEngine;

namespace BarPromenade
{
    // Survey in City metres. The Blender generator consumes these cross sections too.
    // Right is the offset to the coping, looking from the zebra towards the staircase.
    internal sealed class RidgeFootPlan
    {
        internal readonly struct Section
        {
            internal readonly Vector3 Center, Left, Right;
            internal Section(float x, float y, float z, float dx, float dy, float dz, float recess = 0f)
            {
                Center = new Vector3(x, y, z);
                Right = Center + new Vector3(dx, dy, dz);
                Left = Center - new Vector3(dx, dy, dz + recess);
            }
        }

        private static readonly RidgeFootPlan[] Walks =
        {
            new("FoundryWalk", "transfer-west", false,
                new Section(-83.24f, 7.2875f, -160f, -1.05f, .057f, 0f),
                new Section(-83.24f, 7.44f, -162.8f, -1.05f, 0f, .41f),
                new Section(-85.3f, 7.59f, -164.9f, -.65f, 0f, .85f),
                new Section(-94.8f, 8.19f, -170.4f, -.29f, 0f, 1.05f),
                new Section(-97.95f, 8.26f, -170.4f, 0f, 0f, 1.05f)),
            new("FoundryReturn", "transfer-west", true,
                new Section(-111.08f, 10.3791f, -185f, 1.05f, .057f, 0f),
                new Section(-111.08f, 10.49f, -183.55f, 1.05f, 0f, -.71f),
                new Section(-107.8f, 10.74f, -182.68f, .14f, 0f, -1.05f),
                new Section(-100.05f, 11.0369f, -182.68f, 0f, 0f, -1.05f)),
            new("GardenWalk", "transfer-east", false,
                new Section(124.8f, 8.1347f, -160f, -1.1f, -.060f, 0f),
                new Section(124.8f, 8.28f, -164.2f, -1.1f, 0f, .44f),
                new Section(120f, 8.54f, -169.25f, -.71f, 0f, .89f),
                new Section(111f, 9.12f, -174.4f, -.31f, 0f, 1.13f),
                new Section(108.8f, 9.16f, -174.4f, 0f, 0f, 1.13f, 1.92f),
                new Section(104.2f, 9.16f, -174.4f, 0f, 0f, 1.13f, 1.92f),
                new Section(102f, 9.2f, -174.4f, 0f, 0f, 1.13f),
                new Section(96f, 9.48f, -176f, 0f, 0f, 1.14f),
                new Section(87f, 9.7742f, -173.87f, .12f, 0f, .97f),
                new Section(85.05f, 9.7742f, -173.87f, 0f, 0f, .75f))
        };

        internal static RidgeFootPlan[] For(CityLayout layout) =>
            layout.BlueprintId == GameSessionState.DefaultCityBlueprintId && layout.Seed == GameSessionState.DefaultCitySeed
                ? Walks : Array.Empty<RidgeFootPlan>();

        internal const string BenchId = "ridge-garden-walk-bench";
        internal static readonly Vector3 Seat = new(106.5f, 9.16f, -176.51f);
        internal readonly string Name, Stair;
        internal readonly bool Upper;
        internal readonly Section[] Sections;
        internal readonly List<Vector2[]> Paving = new(), Rails = new();
        internal readonly List<Rect> Reservations = new();
        internal Vector3 Entrance => Sections[0].Center;
        internal Vector3 End => Sections[^1].Center;
        internal Vector3 Junction => End + Vector3.right * (Upper ? 1.05f : -1.05f);
        internal Rect Bounds { get; }

        private RidgeFootPlan(string name, string stair, bool upper, params Section[] sections)
        {
            Name = name;
            Stair = stair;
            Upper = upper;
            Sections = sections;
            Rect bounds = new(XZ(Entrance), Vector2.zero);
            for (int i = 1; i < sections.Length; i++)
            {
                Section a = sections[i - 1], b = sections[i];
                Vector2[] polygon = CityRoadPolygon.CounterClockwise(new[] { XZ(a.Left), XZ(a.Right), XZ(b.Right), XZ(b.Left) });
                Paving.Add(polygon);
                Rect patch = CityRoadPolygon.Bounds(polygon);
                bounds = Rect.MinMaxRect(Mathf.Min(bounds.xMin, patch.xMin), Mathf.Min(bounds.yMin, patch.yMin),
                    Mathf.Max(bounds.xMax, patch.xMax), Mathf.Max(bounds.yMax, patch.yMax));
                Reservations.Add(Rect.MinMaxRect(patch.xMin - .34f, patch.yMin - .34f, patch.xMax + .34f, patch.yMax + .34f));
                AddRail(XZ(a.Left), XZ(b.Left));
                AddRail(XZ(a.Right), XZ(b.Right));
            }
            Bounds = bounds;
        }

        private void AddRail(Vector2 a, Vector2 b)
        {
            Vector2 side = Vector2.Perpendicular(b - a).normalized * .065f;
            Rails.Add(CityRoadPolygon.CounterClockwise(new[] { a - side, b - side, b + side, a + side }));
        }

        internal bool TrySampleTop(Vector2 point, out float y)
        {
            y = 0f;
            if (!CityTerracePilotPlan.Inside(Bounds, point.x, point.y)) return false;
            for (int i = 1; i < Sections.Length; i++)
            {
                Section a = Sections[i - 1], b = Sections[i];
                if (Triangle(point, a.Left, a.Right, b.Right, out y) ||
                    Triangle(point, a.Left, b.Right, b.Left, out y)) return true;
            }
            return false;
        }

        private static bool Triangle(Vector2 p, Vector3 a, Vector3 b, Vector3 c, out float y)
        {
            Vector2 u = XZ(b - a), v = XZ(c - a), d = p - XZ(a);
            float det = u.x * v.y - u.y * v.x;
            float s = (d.x * v.y - d.y * v.x) / det, t = (u.x * d.y - u.y * d.x) / det;
            y = a.y + (b.y - a.y) * s + (c.y - a.y) * t;
            return s >= -.0001f && t >= -.0001f && s + t <= 1.0001f;
        }

        // The yard and bank triangulate separately. Between these shared stations
        // even extra vertices from a yard tile or a porch must lie on the same chord.
        internal const float Seam = -168f;
        private const float Pitch = 2f;

        // The west edge also carries the long bevel from the seafront corner.
        // The intervening carriageways keep their own support triangles.
        internal static bool AtScree(float x) => x is >= -156f and < -152f or >= 44f and < 48f;

        internal static bool AtVerge(float x) =>
            x is >= -156f and <= -135f or >= -125f and <= -121f or
                >= 147f and <= 151f or >= 161f and <= 165f;

        internal static void JoinVerges(CityLayout layout, CityMountainTalusPlan talus, float[] xs, float[] zs, float[] heights)
        {
            if (For(layout).Length == 0 || zs[^1] != Seam) return;
            int last = (zs.Length - 1) * xs.Length;
            for (int col = 0; col < xs.Length; col++)
            {
                float x = xs[col];
                if (!AtVerge(x)) continue;
                foreach (var yard in layout.Surfaces)
                {
                    if (yard.AreaId is not ("yard-south-west" or "yard-south-east") ||
                        x < yard.WorldBounds.xMin || x > yard.WorldBounds.xMax) continue;
                    var point = new Vector2(x, Seam);
                    float level = talus.ApplyHeight(point, CityTerrainSurfacePlan.SampleTopWithoutRigidSupports(layout, yard, point));
                    float rise = level - heights[last + col];
                    heights[last + col] = level;
                    // Carry the corner up the raw bank instead of a cliff behind the seam.
                    if (x < -135f)
                        for (int row = zs.Length - 2; row >= 0 && zs[row] > Seam - 8f; row--)
                            heights[row * xs.Length + col] += rise * Mathf.SmoothStep(0, 1,
                                Mathf.InverseLerp(Seam - 8f, Seam, zs[row]));
                    break;
                }
            }
        }

        internal static void AddSeamBreaks(CityLayout layout, Rect bounds, ICollection<float> xs)
        {
            if (bounds.yMin > Seam || bounds.yMax < Seam || For(layout).Length == 0) return;
            for (float x = Mathf.Ceil(bounds.xMin * 2f) * .5f; x < bounds.xMax; x += .5f)
                if (x > bounds.xMin && (AtScree(x) || (x == Mathf.Floor(x) && AtVerge(x)) ||
                    x == 48f || x == 182f)) xs.Add(x);
            foreach (var walk in For(layout))
            {
                if (walk.Upper) continue;
                float first = Mathf.Floor((walk.Bounds.xMin - 6f) / Pitch) * Pitch;
                float last = Mathf.Ceil((walk.Bounds.xMax + 6f) / Pitch) * Pitch;
                for (float x = first; x <= last; x += Pitch)
                    if (x > bounds.xMin && x < bounds.xMax) xs.Add(x);
            }
        }

        internal static float Grade(CityLayout layout, Vector2 p, float ground)
        {
            if (p.y >= -161.8f || p.y <= -184.5f) return ground;
            if (Mathf.Abs(p.y - Seam) > .001f) return Shoulder(layout, p, ground);
            float x = Mathf.Floor(p.x / Pitch) * Pitch;
            return Mathf.Lerp(Shoulder(layout, new Vector2(x, Seam), ground),
                Shoulder(layout, new Vector2(x + Pitch, Seam), ground), (p.x - x) / Pitch);
        }

        private static float Shoulder(CityLayout layout, Vector2 p, float ground)
        {
            float weight = 0f, target = ground;
            foreach (var walk in For(layout))
            {
                if (p.x < walk.Bounds.xMin - 6f || p.x > walk.Bounds.xMax + 6f ||
                    p.y < walk.Bounds.yMin - 6f || p.y > walk.Bounds.yMax + 6f) continue;
                for (int i = 1; i < walk.Sections.Length; i++)
                {
                    Vector3 a = walk.Sections[i - 1].Center, b = walk.Sections[i].Center;
                    Vector2 span = XZ(b - a);
                    float t = Mathf.Clamp01(Vector2.Dot(p - XZ(a), span) / span.sqrMagnitude);
                    Vector3 near = Vector3.Lerp(a, b, t);
                    float distance = Vector2.Distance(p, XZ(near));
                    float w = Mathf.InverseLerp(5.8f, 1.35f, distance);
                    if (w <= weight) continue;
                    weight = w;
                    target = near.y - (walk.Stair == "transfer-east" ? .56f : 1.12f);
                }
            }
            return Mathf.Lerp(ground, target, weight * Mathf.InverseLerp(-161.8f, -165f, p.y) *
                Mathf.InverseLerp(-184.5f, -182f, p.y));
        }

        internal static Vector2 XZ(Vector3 p) => new(p.x, p.z);
    }
}
