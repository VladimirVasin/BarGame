using System;
using System.Collections.Generic;
using UnityEngine;

namespace BarPromenade
{
    /// <summary>The worn outer path lives in the grass material itself. Its
    /// centre line also owns the change of footsteps on the sloping reserve.</summary>
    internal sealed class ChurchGardenTrail : FootstepGroundOverlay
    {
        private const float CoreRadius = .55f;
        private const float Feather = .48f;
        private CityLayout layout;
        private IReadOnlyList<Vector2> centres;
        private Rect bounds;

        internal void Configure(CityLayout city, IReadOnlyList<Vector2> route,
            CityTerrainMeshSource source, Renderer lawn)
        {
            layout = city;
            centres = route;
            bounds = new Rect(route[0], Vector2.zero);
            foreach (Vector2 p in route)
            {
                bounds.xMin = Mathf.Min(bounds.xMin, p.x);
                bounds.xMax = Mathf.Max(bounds.xMax, p.x);
                bounds.yMin = Mathf.Min(bounds.yMin, p.y);
                bounds.yMax = Mathf.Max(bounds.yMax, p.y);
            }
            bounds = Rect.MinMaxRect(bounds.xMin - 1.5f, bounds.yMin - 1.5f,
                bounds.xMax + 1.5f, bounds.yMax + 1.5f);
            RefineLawn(source);
            const CityCemeterySurfaceKind soil = CityCemeterySurfaceKind.Soil;
            HomeSurfaceRecipe recipe = CityCemeterySurfaceAppearance.GetRecipe(soil);
            Color tint = SurfaceAppearanceCore.CreateDisplayTint(
                new Color(.345f, .284f, .205f), recipe.AlbedoCompensation);
            GroundSurfaceAppearance.BlendShoulders(lawn, Feather,
                CityCemeterySurfaceAppearance.GetTexture(soil), tint, recipe, useContourDistance: true);
            Initialize(FootstepGroundKind.Soil, Array.Empty<RuntimeOrientedBox>());
        }

        private void OnEnable()
        {
            if (centres != null) Initialize(FootstepGroundKind.Soil, Array.Empty<RuntimeOrientedBox>());
        }

        public override bool IsActiveAt(Vector3 feet)
        {
            var p = new Vector2(feet.x, feet.z);
            if (!bounds.Contains(p) || Distance(p) > CoreRadius + Feather * .5f) return false;
            return CityTerrainSurfacePlan.TrySampleGroundTop(layout, p, out float y, out _) &&
                Mathf.Abs(y - feet.y) <= MaximumContactOffset;
        }

        private float Distance(Vector2 point)
        {
            float nearest = float.MaxValue;
            for (int i = 1; i < centres.Count; i++)
            {
                Vector2 edge = centres[i] - centres[i - 1];
                Vector2 delta = point - centres[i - 1];
                float t = Mathf.Clamp01(Vector2.Dot(delta, edge) / edge.sqrMagnitude);
                nearest = Mathf.Min(nearest, (delta - edge * t).sqrMagnitude);
            }
            return Mathf.Sqrt(nearest);
        }

        internal void AssignContour(Mesh mesh, IReadOnlyList<Vector3> vertices)
        {
            var contour = new List<Vector4>(vertices.Count);
            foreach (Vector3 vertex in vertices)
            {
                var p = new Vector2(vertex.x, vertex.z);
                float offset = bounds.Contains(p) ? Distance(p) - CoreRadius : 1f;
                contour.Add(new Vector4(offset, 0f, 0f, 0f));
            }
            mesh.SetUVs(GroundSurfaceCoordinates.Channel, contour);
        }

        // Keep the original terrain planes and continuous collider. Only split
        // long edges near the path so a narrow turn survives interpolation.
        // Both adjacent triangles test the same edge, including patch seams.
        private void RefineLawn(CityTerrainMeshSource source)
        {
            List<Vector3> vertices = source.Vertices;
            List<int> indices = source.Triangles;
            var midpoints = new Dictionary<(int, int), int>();
            int originalCount = indices.Count;
            for (int i = 0; i < originalCount; i += 3)
                Refine(i, indices[i], indices[i + 1], indices[i + 2]);

            void Refine(int index, int a, int b, int c)
            {
                float ab = SplitLength(a, b), bc = SplitLength(b, c), ca = SplitLength(c, a);
                if (ab == 0f && bc == 0f && ca == 0f) return;
                if (bc > ab && bc >= ca) (a, b, c) = (b, c, a);
                else if (ca > ab) (a, b, c) = (c, a, b);
                var key = a < b ? (a, b) : (b, a);
                if (!midpoints.TryGetValue(key, out int mid))
                {
                    mid = vertices.Count;
                    midpoints.Add(key, mid);
                    vertices.Add((vertices[a] + vertices[b]) * .5f);
                    source.Normals.Add((source.Normals[a] + source.Normals[b]).normalized);
                    source.Uvs.Add((source.Uvs[a] + source.Uvs[b]) * .5f);
                }
                indices[index] = a;
                indices[index + 1] = mid;
                indices[index + 2] = c;
                int other = indices.Count;
                indices.Add(mid);
                indices.Add(b);
                indices.Add(c);
                Refine(index, a, mid, c);
                Refine(other, mid, b, c);
            }

            float SplitLength(int a, int b)
            {
                Vector3 from = vertices[a], to = vertices[b];
                float length = (to - from).sqrMagnitude;
                if (length < .52f || Mathf.Max(from.x, to.x) < bounds.xMin ||
                    Mathf.Min(from.x, to.x) > bounds.xMax || Mathf.Max(from.z, to.z) < bounds.yMin ||
                    Mathf.Min(from.z, to.z) > bounds.yMax) return 0f;
                var p = new Vector2((from.x + to.x) * .5f, (from.z + to.z) * .5f);
                return Distance(p) < 1.2f + Mathf.Sqrt(length) * .5f ? length : 0f;
            }
        }
    }
}
