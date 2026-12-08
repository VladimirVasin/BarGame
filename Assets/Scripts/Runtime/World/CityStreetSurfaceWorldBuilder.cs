using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace BarPromenade
{
    /// <summary>One street source, with typed material regions. Only imported
    /// Blender topology is deformed; every top and skirt uses the support plan.</summary>
    internal static class CityStreetSurfaceWorldBuilder
    {
        private const string ResourcePath = "City/StreetProfile/CityStreetProfile3D";
        private const float CurbRadius = .012f;
        private static Topology patchTopology, stripTopology, curbTopology;

        internal static void Build(string name, Transform parent, CityLayout layout,
            CityStreetSurfacePlan street, HomeExteriorContextPlan home) =>
            RuntimeComposition.RunSynchronously(BuildSteps(name, parent, layout, street, home));

        internal static IEnumerator BuildSteps(string name, Transform parent, CityLayout layout,
            CityStreetSurfacePlan street, HomeExteriorContextPlan home = null,
            Predicate<CityStreetSupportPatch> include = null, bool incremental = false)
        {
            EnsureTopology();
            CityStreetSupportPlan plan = CityStreetSupportPlan.FromStreetPlan(layout, street);
            CityTerraceDistrictPlan terraces = CityTerraceDistrictPlan.ForLayout(layout);
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var road = new List<Vector4>();
            var colors = new List<Color>();
            var triangles = new[] { new List<int>(), new List<int>(), new List<int>() };
            var frames = new List<(RoadEdge edge, CityRoadPath path)>();
            foreach (RoadEdge edge in layout.RoadEdges)
                if (layout.GetPathKind(edge) == CityPathKind.Street) frames.Add((edge, layout.RoadGeometry.Get(edge)));
            int processed = 0;
            foreach (CityStreetSupportPatch patch in plan.Patches)
            {
                if (include != null && !include(patch)) continue;
                if (home != null && !InHomeRange(patch.Bounds, home)) continue;
                if (incremental && ++processed % 32 == 0)
                    yield return new CompositionStep("street_support_patches", .36f);
                int slot = (int)patch.Kind;
                float tile = patch.Kind == CityStreetSupportKind.Asphalt ? CityExteriorAppearance.RoadTextureTileSize :
                    patch.Kind == CityStreetSupportKind.Sidewalk ? CityExteriorAppearance.SidewalkTextureTileSize :
                    CityParkSurfaceAppearance.GetRecipe(CityParkSurfaceKind.Path).MetersPerTile;
                CityRoadPath frame = patch.RoadFrame;
                bool junction = false;
                if (patch.Kind == CityStreetSupportKind.Asphalt)
                {
                    float nearest = float.PositiveInfinity;
                    if (patch.Edge.HasValue) frame = layout.RoadGeometry.Get(patch.Edge.Value);
                    foreach (var candidate in frames)
                    {
                        if (patch.Edge.HasValue || patch.RoadFrame != null) break;
                        float distance = candidate.path.Project(patch.Bounds.center).DistanceSquared;
                        if (distance >= nearest) continue;
                        nearest = distance; frame = candidate.path;
                    }
                    junction = patch.FlatNode.HasValue || (!patch.Edge.HasValue &&
                        Mathf.Abs(patch.Bounds.width - layout.RoadWidth) < .02f &&
                        Mathf.Abs(patch.Bounds.height - layout.RoadWidth) < .02f);
                }
                IReadOnlyList<Vector3> contour = patch.TopVertices;
                float signedArea = 0f;
                for (int i = 0; i < contour.Count; i++)
                {
                    Vector3 a = contour[i], b = contour[(i + 1) % contour.Count];
                    signedArea += a.x * b.z - b.x * a.z;
                }
                Vector3 curbA = default, curbB = default;
                int curbCount = 0;
                int topStart = vertices.Count;
                if (patch.IsSupport)
                for (int i = 1; i < contour.Count - 1; i++)
                    AppendFace(contour[0], contour[i], contour[i + 1]);
                int topEnd = vertices.Count;
                for (int i = 0; i < contour.Count; i++)
                {
                    Vector3 a = contour[i], b = contour[(i + 1) % contour.Count];
                    if (signedArea < 0f) { Vector3 swap = a; a = b; b = swap; }
                    AppendStrip(a, b, patch.Thickness);
                }
                if (curbCount is 1 or 2)
                for (int i = topStart; i < topEnd; i++)
                {
                    // UV0 keeps City metres through Home's rotation and clipping.
                    Vector2 xz = uvs[i] * tile;
                    road[i] = new Vector4(curbA.z - curbA.x * xz.x - curbA.y * xz.y,
                        curbA.y * xz.x - curbA.x * xz.y,
                        curbCount == 2 ? -1f - (curbB.z - curbB.x * xz.x - curbB.y * xz.y) : -4097f,
                        curbB.y * xz.x - curbB.x * xz.y);
                }

                void AppendFace(Vector3 a, Vector3 b, Vector3 c)
                {
                    // Imported SurfacePatch is CCW in XZ, hence normal +Y.
                    if (Vector3.Cross(c - a, b - a).y < 0f) { Vector3 swap = b; b = c; c = swap; }
                    Vector3 normal = Vector3.Cross(c - a, b - a).normalized;
                    if (normal.y < .00001f) return;
                    var polygon = new List<Vector3>(3) { a, b, c };
                    if (home != null) polygon = ClipHome(polygon, home);
                    if (polygon.Count < 3) return;
                    Rect bounds = Rect.MinMaxRect(Mathf.Min(a.x, Mathf.Min(b.x, c.x)), Mathf.Min(a.z, Mathf.Min(b.z, c.z)),
                        Mathf.Max(a.x, Mathf.Max(b.x, c.x)), Mathf.Max(a.z, Mathf.Max(b.z, c.z)));
                    if (CityTerraceSurfaceCuts.Overlaps(terraces, bounds))
                        foreach (Vector3[] face in CityTerraceSurfaceCuts.Outside(polygon, terraces)) AppendPolygon(face, normal);
                    else AppendPolygon(polygon, normal);
                }

                void AppendPolygon(IReadOnlyList<Vector3> polygon, Vector3 normal)
                {
                    for (int fan = 1; fan < polygon.Count - 1; fan++)
                    {
                        Vector3 first = polygon[0], second = polygon[fan], third = polygon[fan + 1];
                        int offset = vertices.Count;
                        foreach (Vector3 coefficient in patchTopology.Vertices)
                            AddVertex(first + (second - first) * coefficient.x + (third - first) * coefficient.z, normal);
                        foreach (int index in patchTopology.Indices) triangles[slot].Add(offset + index);
                    }
                }

                void AppendStrip(Vector3 a, Vector3 b, float depth)
                {
                    if (depth <= .00001f || (b - a).sqrMagnitude < .0000001f) return;
                    if (home != null)
                    {
                        float ax = PlayerHomeBalconyGeometry.ToHomeLocal(home.PlayerHome, a).x;
                        float bx = PlayerHomeBalconyGeometry.ToHomeLocal(home.PlayerHome, b).x;
                        if (ax < HomeExteriorViewBuilder.ContextMinimumX && bx < HomeExteriorViewBuilder.ContextMinimumX) return;
                        if ((ax < HomeExteriorViewBuilder.ContextMinimumX) != (bx < HomeExteriorViewBuilder.ContextMinimumX))
                        {
                            Vector3 intersection = Vector3.Lerp(a, b, (HomeExteriorViewBuilder.ContextMinimumX - ax) / (bx - ax));
                            if (ax < HomeExteriorViewBuilder.ContextMinimumX) a = intersection; else b = intersection;
                        }
                    }
                    Rect bounds = Rect.MinMaxRect(Mathf.Min(a.x, b.x) - .001f, Mathf.Min(a.z, b.z) - .001f,
                        Mathf.Max(a.x, b.x) + .001f, Mathf.Max(a.z, b.z) + .001f);
                    if (CityTerraceSurfaceCuts.Overlaps(terraces, bounds))
                    {
                        foreach (Vector2 interval in CityTerraceSurfaceCuts.OutsideIntervals(a, b, terraces))
                            AppendStripPart(Vector3.Lerp(a, b, interval.x), Vector3.Lerp(a, b, interval.y), depth);
                    }
                    else AppendStripPart(a, b, depth);
                }

                void AppendStripPart(Vector3 a, Vector3 b, float depth)
                {
                    Vector3 normal = Vector3.Cross(b - a, Vector3.down).normalized;
                    if (patch.Kind == CityStreetSupportKind.Sidewalk && patch.IsSupport &&
                        depth > CurbRadius && IsRaisedRoadFacing(a, b, normal))
                    {
                        // The supporting convex top uses affine distances to its street edges.
                        // Terrace clipping can return several intervals on the same line.
                        Vector3 line = new Vector3(normal.x, normal.z, Vector3.Dot(normal, a));
                        if ((line - curbA).sqrMagnitude > .000001f && (line - curbB).sqrMagnitude > .000001f)
                        {
                            if (curbCount == 0) curbA = line;
                            else if (curbCount == 1) curbB = line;
                            curbCount++;
                        }
                        Vector3 up = Vector3.Cross((b - a).normalized, normal).normalized;
                        int start = vertices.Count;
                        foreach (Vector3 coefficient in curbTopology.Vertices)
                        {
                            Vector3 point = Vector3.LerpUnclamped(a, b, coefficient.x) +
                                (Vector3.up * coefficient.y - normal * coefficient.z) * CurbRadius;
                            Vector3 curved = (up * (1f + coefficient.y) - normal * coefficient.z).normalized;
                            AddVertex(point, curved, true, -coefficient.y * CurbRadius, normal);
                        }
                        foreach (int index in curbTopology.Indices) triangles[slot].Add(start + index);
                        Vector3 rim = (normal - Vector3.up) * CurbRadius;
                        AppendStraight(a + rim, b + rim, depth - CurbRadius, true);
                        return;
                    }
                    AppendStraight(a, b, depth, false);

                    void AppendStraight(Vector3 left, Vector3 right, float height, bool curved)
                    {
                        int offset = vertices.Count;
                        foreach (Vector3 coefficient in stripTopology.Vertices)
                            AddVertex(Vector3.LerpUnclamped(left, right, coefficient.x) + Vector3.up * (coefficient.y * height),
                                normal, curved, CurbRadius - coefficient.y * height, normal);
                        foreach (int index in stripTopology.Indices) triangles[slot].Add(offset + index);
                    }
                }

                bool IsRaisedRoadFacing(Vector3 a, Vector3 b, Vector3 normal)
                {
                    // Ordinary inner patch joins keep the exact original
                    // topology. Only a verified public curb above asphalt
                    // receives a facing. Skip mouths and transitional slopes.
                    Vector3 one = Vector3.Lerp(a, b, .24f), two = Vector3.Lerp(a, b, .76f);
                    return AboveRoad(one) && AboveRoad(two);

                    bool AboveRoad(Vector3 point)
                    {
                        Vector3 outside = point + normal * .028f;
                        if (!plan.TrySampleTop(new Vector2(outside.x, outside.z), out float roadTop,
                            out FootstepGroundKind kind) || kind != FootstepGroundKind.Concrete) return false;
                        float drop = point.y - roadTop;
                        return drop >= .035f && drop <= .12f;
                    }
                }

                void AddVertex(Vector3 point, Vector3 normal, bool wrap = false, float depth = 0f, Vector3 outward = default)
                {
                    Vector3 local = home == null ? point : PlayerHomeBalconyGeometry.ToHomeLocal(home.PlayerHome, point);
                    vertices.Add(local);
                    normals.Add(home == null ? normal : PlayerHomeBalconyGeometry.ToHomeLocalDirection(home.PlayerHome, normal));
                    Vector2 texturePoint = wrap ? new Vector2(point.x + outward.x * depth, point.z + outward.z * depth) :
                        Mathf.Abs(normal.y) > .5f ? new Vector2(point.x, point.z) :
                        Mathf.Abs(normal.x) > .5f ? new Vector2(point.z, point.y) : new Vector2(point.x, point.y);
                    uvs.Add(texturePoint / tile);
                    Vector2 xz = new Vector2(point.x, point.z);
                    if (wrap)
                        road.Add(new Vector4(0, outward.z * xz.x - outward.x * xz.y, -4097, 0));
                    else if (frame != null)
                    {
                        CityRoadProjection projection = frame.Project(new Vector2(point.x, point.z));
                        road.Add(new Vector4(projection.SignedLateral, projection.DistanceAlong,
                            junction ? 0f : street.CarriagewayWidth * .5f,
                            GroundSurfaceCoordinates.Seed(new Vector3(frame.Vertices[0].x, 0f, frame.Vertices[0].y))));
                    }
                    else road.Add(Vector4.zero);
                    colors.Add(Color.white);
                }
            }
            if (vertices.Count == 0) yield break;
            var mesh = new Mesh { name = name + " Mesh", indexFormat = vertices.Count > ushort.MaxValue ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.SetVertices(vertices); mesh.SetNormals(normals); mesh.SetUVs(0, uvs);
            mesh.SetUVs(GroundSurfaceCoordinates.Channel, road); mesh.SetColors(colors);
            mesh.subMeshCount = 3;
            for (int i = 0; i < triangles.Length; i++) mesh.SetTriangles(triangles[i], i, false);
            mesh.RecalculateBounds();
            var result = new GameObject(name); result.transform.SetParent(parent, false);
            result.AddComponent<MeshFilter>().sharedMesh = mesh;
            result.AddComponent<RuntimeGeneratedMeshOwner>().Initialize(mesh);
            MeshRenderer renderer = result.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = new[] { RuntimePrimitiveFactory.DefaultMaterial, RuntimePrimitiveFactory.DefaultMaterial, RuntimePrimitiveFactory.DefaultMaterial };
            CityExteriorAppearance.ApplyRoadSurface(renderer, 0);
            GroundSurfaceCoordinates.Enable(renderer, 0);
            CityExteriorAppearance.ApplySidewalkSurface(renderer, 1);
            CityParkSurfaceAppearance.ApplyCombined(renderer, CityParkSurfaceKind.Path, CityExteriorAppearance.ParkPath, 2);
            CityGroundSurfaceSystem.Register(renderer, new[] {
                new CityGroundSurfaceRegion(FootstepGroundKind.Concrete, 20, carriageway: true),
                new CityGroundSurfaceRegion(FootstepGroundKind.Stone, 30),
                new CityGroundSurfaceRegion(FootstepGroundKind.Soil, 20) });
            // The compositor creates the sole physical surface. Avoid cooking
            // temporary colliders which it would immediately replace.
        }

        /// <summary>Deforms the existing Blender patch topology into paint. The
        /// shared ground compositor clips it onto real support, including grade breaks.</summary>
        internal static GameObject BuildPaint(string name, Transform parent, IReadOnlyList<RuntimeOrientedBox> stripes,
            bool projectOntoGround = true)
        {
            if (stripes.Count == 0) return null;
            EnsureTopology();
            var vertices = new List<Vector3>(stripes.Count * patchTopology.Vertices.Length * 2);
            var normals = new List<Vector3>(vertices.Capacity);
            var uvs = new List<Vector2>(vertices.Capacity);
            var triangles = new List<int>(stripes.Count * patchTopology.Indices.Length * 2);
            float tile = CityExteriorAppearance.RoadMarkingTextureTileSize;
            foreach (RuntimeOrientedBox stripe in stripes)
            {
                Vector3 half = stripe.Size * .5f;
                Vector3 a = stripe.Center + stripe.Rotation * new Vector3(-half.x, half.y, -half.z);
                Vector3 b = stripe.Center + stripe.Rotation * new Vector3(half.x, half.y, -half.z);
                Vector3 c = stripe.Center + stripe.Rotation * new Vector3(half.x, half.y, half.z);
                Vector3 d = stripe.Center + stripe.Rotation * new Vector3(-half.x, half.y, half.z);
                Face(a, b, c); Face(a, c, d);
            }
            var mesh = new Mesh { name = name + " Mesh", indexFormat = vertices.Count > ushort.MaxValue ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.SetVertices(vertices); mesh.SetNormals(normals); mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0); mesh.RecalculateBounds();
            var host = new GameObject(name); host.transform.SetParent(parent, false);
            host.AddComponent<MeshFilter>().sharedMesh = mesh;
            host.AddComponent<RuntimeGeneratedMeshOwner>().Initialize(mesh);
            var renderer = host.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = RuntimePrimitiveFactory.DefaultMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            CityExteriorAppearance.ApplyRoadMarkingSurface(renderer);
            if (projectOntoGround) CityGroundSurfaceSystem.Register(host, 100, paint: true);
            return host;

            void Face(Vector3 a, Vector3 b, Vector3 c)
            {
                Vector3 normal = Vector3.Cross(c - a, b - a).normalized;
                int start = vertices.Count;
                foreach (Vector3 coefficient in patchTopology.Vertices)
                {
                    Vector3 point = a + (b - a) * coefficient.x + (c - a) * coefficient.z;
                    vertices.Add(point); normals.Add(normal); uvs.Add(new Vector2(point.x, point.z) / tile);
                }
                foreach (int index in patchTopology.Indices) triangles.Add(start + index);
            }
        }

        private static bool InHomeRange(Rect bounds, HomeExteriorContextPlan home)
        {
            Vector3 anchor = home.PlayerHome.DoorPosition;
            float dx = Mathf.Max(0f, Mathf.Max(bounds.xMin - anchor.x, anchor.x - bounds.xMax));
            float dz = Mathf.Max(0f, Mathf.Max(bounds.yMin - anchor.z, anchor.z - bounds.yMax));
            return dx * dx + dz * dz <= HomeExteriorContextPlanner.ViewRadius * HomeExteriorContextPlanner.ViewRadius;
        }

        internal static List<Vector3> ClipHome(IReadOnlyList<Vector3> polygon, HomeExteriorContextPlan home)
        {
            var result = new List<Vector3>();
            Vector3 previous = polygon[polygon.Count - 1];
            float previousDistance = PlayerHomeBalconyGeometry.ToHomeLocal(home.PlayerHome, previous).x - HomeExteriorViewBuilder.ContextMinimumX;
            foreach (Vector3 current in polygon)
            {
                float distance = PlayerHomeBalconyGeometry.ToHomeLocal(home.PlayerHome, current).x - HomeExteriorViewBuilder.ContextMinimumX;
                if ((distance >= 0f) != (previousDistance >= 0f))
                    result.Add(Vector3.Lerp(previous, current, previousDistance / (previousDistance - distance)));
                if (distance >= 0f) result.Add(current);
                previous = current; previousDistance = distance;
            }
            return result;
        }

        private static void EnsureTopology()
        {
            if (patchTopology != null) return;
            GameObject model = Resources.Load<GameObject>(ResourcePath);
            if (model == null) throw new InvalidOperationException("Missing Blender street profile: " + ResourcePath);
            foreach (MeshFilter filter in model.GetComponentsInChildren<MeshFilter>(true))
            {
                if (filter.name == "SurfacePatch") patchTopology = new Topology(filter, new Vector3(1f, 0f, 1f));
                else if (filter.name == "BoundaryStrip") stripTopology = new Topology(filter, new Vector3(1f, 1f, 0f));
                else if (filter.name == "SoftCurbFacing") curbTopology = new Topology(filter, Vector3.one);
            }
            if (patchTopology == null || stripTopology == null || curbTopology == null)
                throw new InvalidOperationException("Street profile needs top, boundary and curb topology.");
        }

        private sealed class Topology
        {
            internal readonly Vector3[] Vertices;
            internal readonly int[] Indices;
            internal Topology(MeshFilter filter, Vector3 expectedSize)
            {
                Vertices = filter.sharedMesh.vertices; Indices = filter.sharedMesh.triangles;
                Bounds bounds = new Bounds(filter.transform.TransformPoint(Vertices[0]), Vector3.zero);
                for (int i = 0; i < Vertices.Length; i++)
                { Vertices[i] = filter.transform.TransformPoint(Vertices[i]); bounds.Encapsulate(Vertices[i]); }
                if ((bounds.size - expectedSize).sqrMagnitude > .000001f)
                    throw new InvalidOperationException("Imported street topology is not in metres: " + filter.name + " " + bounds);
                for (int i = 0; i < Indices.Length; i += 3)
                {
                    Vector3 normal = Vector3.Cross(Vertices[Indices[i + 1]] - Vertices[Indices[i]], Vertices[Indices[i + 2]] - Vertices[Indices[i]]);
                    if ((filter.name == "SurfacePatch" && normal.y <= 0f) ||
                        (filter.name == "BoundaryStrip" && normal.z >= 0f) ||
                        (filter.name == "SoftCurbFacing" && (normal.y <= 0f || normal.z >= 0f)))
                        throw new InvalidOperationException("Inverted imported street topology: " + filter.name);
                }
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset() { patchTopology = null; stripTopology = null; curbTopology = null; }
    }
}
