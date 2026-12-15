using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace BarPromenade
{
    /// <summary>Partitions the existing visible terrain triangles, never adds
    /// a competing sheet. Collision keeps the original continuous terrain.
    /// The retained terrain keeps its layered material; the authored band
    /// owns only its original strip and coordinates.</summary>
    internal static class CityEastGroundTransition
    {
        private const float Epsilon = .00001f;
        private static readonly int BaseMap = Shader.PropertyToID("_BaseMap");
        private static readonly int BaseMapST = Shader.PropertyToID("_BaseMap_ST");
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        // Scene activation can unload a texture referenced only by a native
        // property block. Match the other surface recipes' managed resource
        // ownership so both submeshes retain their packaged albedo.
        private static Texture2D cachedTexture;

        internal static IEnumerable<CompositionStep> ApplySteps(Transform surfaces, CityLayout layout)
        {
            CityEastGroundTransitionPlan plan = CityEastGroundTransitionPlan.Create(layout);
            if (!plan.IsEnabled) yield break;
            if (cachedTexture == null)
                cachedTexture = Resources.Load<Texture2D>(CityEastGroundTransitionPlan.TextureResource);
            Texture2D texture = cachedTexture;
            if (texture == null) throw new InvalidOperationException("Missing packaged eastern ground transition.");
            Transform church = surfaces.Find(CityChurchGroundWorldBuilder.ObjectName);
            Transform yard = surfaces.Find(CityFringeYardGroundWorldBuilder.GenericGroundObjectName);
            var gardenMesh = new Source(church);
            var yardMesh = new Source(yard);
            IReadOnlyList<Vertex> seam = CreateSharedSeam(gardenMesh, yardMesh, plan);
            yield return new CompositionStep("fringe_ground_seam", .145f);
            Apply(church, gardenMesh, plan, texture,
                CityParkSurfaceAppearance.GetRecipe(CityParkSurfaceKind.Lawn).MetersPerTile, seam);
            yield return new CompositionStep("fringe_ground_garden", .147f);
            Apply(yard, yardMesh, plan, texture,
                CityFringeYardSurfaceAppearance.GetRecipe(CityFringeYardSurfaceKind.ForefieldGround).MetersPerTile, seam);
            surfaces.gameObject.AddComponent<CityEastGroundFootsteps>().Configure(layout, plan, FootstepGroundKind.Soil);
            surfaces.gameObject.AddComponent<CityEastGroundFootsteps>().Configure(layout, plan, FootstepGroundKind.Grass);
        }

        // Reading a Mesh channel copies it. Seam discovery and partitioning
        // consume the same immutable snapshot of each side of the join.
        private readonly struct Source
        {
            internal readonly Vector3[] Positions, Normals;
            internal readonly Vector2[] Uv;
            internal readonly int[] Indices;

            internal Source(Transform surface)
            {
                if (surface == null) throw new InvalidOperationException("Eastern ground transition needs both terrain owners.");
                Mesh mesh = surface.GetComponent<MeshFilter>().sharedMesh;
                Positions = mesh.vertices;
                Normals = mesh.normals;
                Uv = mesh.uv;
                Indices = mesh.triangles;
            }
        }

        private static void Apply(Transform surface, Source data, CityEastGroundTransitionPlan plan,
            Texture2D texture, float originalPitch, IReadOnlyList<Vertex> seam)
        {
            if (surface == null) throw new InvalidOperationException("Eastern ground transition needs both terrain owners.");
            MeshFilter filter = surface.GetComponent<MeshFilter>();
            Mesh source = filter.sharedMesh;
            Vector3[] sourceVertices = data.Positions, sourceNormals = data.Normals;
            Vector2[] sourceUvs = data.Uv;
            int[] sourceTriangles = data.Indices;
            var stitched = new List<Vertex>(11);
            var vertices = new List<Vector3>(sourceVertices.Length);
            var normals = new List<Vector3>(sourceVertices.Length);
            var uvs = new List<Vector2>(sourceVertices.Length);
            var ordinary = new List<int>(sourceTriangles.Length);
            var transition = new List<int>();
            var remaining = new List<Vertex>(7);
            var inside = new List<Vertex>(7);
            var outside = new List<Vertex>(7);
#if UNITY_EDITOR
            int bandFaces = 0, cutFaces = 0;
#endif
            for (int i = 0; i < sourceTriangles.Length; i += 3)
            {
                remaining.Clear();
                for (int corner = 0; corner < 3; corner++)
                {
                    int index = sourceTriangles[i + corner];
                    remaining.Add(new Vertex(sourceVertices[index], sourceNormals[index], sourceUvs[index]));
                }
                Vector3 center = (remaining[0].Position + remaining[1].Position + remaining[2].Position) / 3f;
                bool upward = (remaining[0].Normal.y + remaining[1].Normal.y + remaining[2].Normal.y) > .6f;
                // The church's old outer skirt is now an internal face.
                // Keep it in the original collider, never in the visible join.
                bool withinEast = center.x >= plan.Bounds.xMin && center.x <= plan.Bounds.xMax;
                if (withinEast && !upward && OnSeam(remaining[0], plan.SeamZ) &&
                    OnSeam(remaining[1], plan.SeamZ) && OnSeam(remaining[2], plan.SeamZ)) continue;
                // Measure the original triangle before inserting seam vertices.
                // The three-argument overload allocates a params array per triangle.
                float z0 = remaining[0].Position.z, z1 = remaining[1].Position.z, z2 = remaining[2].Position.z;
                float low = Mathf.Min(Mathf.Min(z0, z1), z2);
                float high = Mathf.Max(Mathf.Max(z0, z1), z2);
                if (withinEast && upward && low <= plan.SeamZ + Epsilon && high >= plan.SeamZ - Epsilon)
                    StitchSeam(remaining, seam, plan.SeamZ, stitched);
                if (!upward || high <= plan.Bounds.yMin || low >= plan.Bounds.yMax ||
                    center.x < plan.Bounds.xMin || center.x > plan.Bounds.xMax)
                {
                    Append(remaining, false);
                    continue;
                }
                // Both source owners end exactly at the common X bounds.
                // Clipping also handles a triangle straddling a strip edge;
                // interpolation retains its exact original ground plane.
                bool cutNear = low <= plan.Bounds.yMin + Epsilon;
                bool cutFar = high >= plan.Bounds.yMax - Epsilon;
#if UNITY_EDITOR
                bandFaces++;
                if (cutNear || cutFar) cutFaces++;
#endif
                if (cutNear)
                {
                    Split(remaining, plan.Bounds.yMin, true, inside, outside);
                    Append(outside, false);
                    remaining.Clear(); remaining.AddRange(inside);
                }
                if (cutFar)
                {
                    Split(remaining, plan.Bounds.yMax, false, inside, outside);
                    Append(outside, false);
                    Append(inside, true);
                }
                else Append(remaining, true);
            }
#if UNITY_EDITOR
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-bp-district-cpu") >= 0)
                Debug.Log($"Eastern join {surface.name} source {sourceTriangles.Length / 3}, band {bandFaces}, clipping {cutFaces}.");
#endif
            if (transition.Count == 0) throw new InvalidOperationException("Eastern terrain did not intersect its transition band.");
            var mesh = new Mesh { name = source.name + " Garden–Yard Transition",
                hideFlags = HideFlags.HideAndDontSave,
                indexFormat = vertices.Count > ushort.MaxValue ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.SetVertices(vertices); mesh.SetNormals(normals); mesh.SetUVs(0, uvs);
            if (surface.TryGetComponent(out ChurchGardenTrail trail)) trail.AssignContour(mesh, vertices);
            mesh.subMeshCount = 2;
            mesh.SetTriangles(ordinary, 0); mesh.SetTriangles(transition, 1);
            mesh.RecalculateBounds(); mesh.UploadMeshData(false);
            filter.sharedMesh = mesh;
            surface.gameObject.AddComponent<RuntimeGeneratedMeshOwner>().Initialize(mesh);

            Renderer renderer = surface.GetComponent<Renderer>();
            var original = new MaterialPropertyBlock(); renderer.GetPropertyBlock(original);
            original.SetVector(BaseMapST, new Vector4(1f, 1f, 0f, -plan.SeamZ / originalPitch));
            renderer.sharedMaterials = new[] { renderer.sharedMaterial, RuntimePrimitiveFactory.DefaultMaterial };
            renderer.SetPropertyBlock(null);
            renderer.SetPropertyBlock(original, 0);
            var blend = new MaterialPropertyBlock();
            blend.SetTexture(BaseMap, texture);
            blend.SetVector(BaseMapST, new Vector4(1f, 1f, 0f, 0f));
            blend.SetColor(BaseColor, Color.white); blend.SetColor(ColorId, Color.white);
            blend.SetFloat("_Smoothness", .0275f); blend.SetFloat("_Metallic", 0f);
            blend.SetFloat("_GroundCityClimate", 1f);
            blend.SetFloat("_GroundClampV", 1f);
            renderer.SetPropertyBlock(blend, 1);
            if (!CitySurfaceLibrary.TryGroundJointMaps(texture, out _, out Texture2D response))
                throw new InvalidOperationException("Eastern transition needs the published ground response.");
            GroundSurfaceAppearance.Apply(renderer, GroundSurfaceKind.Soil, texture, 1, response);

            void Append(List<Vertex> polygon, bool blended)
            {
                if (polygon.Count < 3) return;
                // Starting on the seam would discard collinear inserted
                // vertices as degenerate fan triangles and recreate the
                // very T-junction this shared edge removes.
                int origin = 0;
                for (int index = 1; index < polygon.Count; index++)
                    if (Mathf.Abs(polygon[index].Position.z - plan.SeamZ) >
                        Mathf.Abs(polygon[origin].Position.z - plan.SeamZ)) origin = index;
                for (int corner = 1; corner < polygon.Count - 1; corner++)
                {
                    Vertex a = polygon[origin], b = polygon[(origin + corner) % polygon.Count],
                        c = polygon[(origin + corner + 1) % polygon.Count];
                    if (Vector3.Cross(b.Position - a.Position, c.Position - a.Position).sqrMagnitude < 1e-12f) continue;
                    Add(a); Add(b); Add(c);
                }
                void Add(Vertex vertex)
                {
                    (blended ? transition : ordinary).Add(vertices.Count);
                    vertices.Add(vertex.Position); normals.Add(vertex.Normal);
                    uvs.Add(blended ? new Vector2(vertex.Position.x / CityEastGroundTransitionPlan.WorldRepeat,
                        (vertex.Position.z - plan.Bounds.yMin) / (2f * CityEastGroundTransitionPlan.HalfDepth)) : vertex.Uv);
                }
            }
        }

        private static bool OnSeam(Vertex vertex, float seamZ) =>
            Mathf.Abs(vertex.Position.z - seamZ) <= Epsilon;

        private static IReadOnlyList<Vertex> CreateSharedSeam(Source church, Source yard,
            CityEastGroundTransitionPlan plan)
        {
            List<SeamEdge> churchEdges = Collect(church), yardEdges = Collect(yard);
            var coordinates = new List<float>();
            foreach (SeamEdge edge in churchEdges) { coordinates.Add(edge.A.Position.x); coordinates.Add(edge.B.Position.x); }
            foreach (SeamEdge edge in yardEdges) { coordinates.Add(edge.A.Position.x); coordinates.Add(edge.B.Position.x); }
            coordinates.Sort();
            var result = new List<Vertex>();
            foreach (float x in coordinates)
            {
                if (result.Count > 0 && Mathf.Abs(result[result.Count - 1].Position.x - x) <= Epsilon) continue;
                if (!TrySample(churchEdges, x, out Vertex garden) || !TrySample(yardEdges, x, out Vertex field))
                    throw new InvalidOperationException("Eastern ground edge has no matching neighbour at X=" + x);
                // One exact XYZ is shared by both visible meshes. The original
                // colliders remain untouched; a geometric mismatch beyond the
                // established surface tolerance is a plan defect, not a seam fix.
                if (Mathf.Abs(garden.Position.y - field.Position.y) > .015f)
                    throw new InvalidOperationException($"Eastern shared edge departs from original collision at X={x:F5}; " +
                        $"gardenY={garden.Position.y:F6}, yardY={field.Position.y:F6}; " +
                        $"garden edge {DescribeEdge(churchEdges, x)}; yard edge {DescribeEdge(yardEdges, x)}");
                result.Add(new Vertex(new Vector3(x, field.Position.y, plan.SeamZ),
                    (garden.Normal + field.Normal).normalized, field.Uv));
            }
            if (result.Count < 2) throw new InvalidOperationException("Eastern ground needs a continuous shared edge.");
            return result;

            List<SeamEdge> Collect(Source data)
            {
                Vector3[] positions = data.Positions, normals = data.Normals;
                Vector2[] uv = data.Uv;
                int[] indices = data.Indices;
                var edges = new List<SeamEdge>();
                for (int index = 0; index < indices.Length; index += 3)
                {
                    if (normals[indices[index]].y + normals[indices[index + 1]].y + normals[indices[index + 2]].y <= .6f) continue;
                    for (int corner = 0; corner < 3; corner++)
                    {
                        int a = indices[index + corner], b = indices[index + (corner + 1) % 3];
                        if (Mathf.Abs(positions[a].z - plan.SeamZ) > Epsilon ||
                            Mathf.Abs(positions[b].z - plan.SeamZ) > Epsilon ||
                            Mathf.Min(positions[a].x, positions[b].x) < plan.Bounds.xMin - Epsilon ||
                            Mathf.Max(positions[a].x, positions[b].x) > plan.Bounds.xMax + Epsilon ||
                            Mathf.Abs(positions[a].x - positions[b].x) <= Epsilon) continue;
                        edges.Add(new SeamEdge(new Vertex(positions[a], normals[a], uv[a]),
                            new Vertex(positions[b], normals[b], uv[b])));
                    }
                }
                return edges;
            }
        }

        private static string DescribeEdge(IReadOnlyList<SeamEdge> edges, float x)
        {
            foreach (SeamEdge edge in edges)
                if (x >= Mathf.Min(edge.A.Position.x, edge.B.Position.x) - Epsilon &&
                    x <= Mathf.Max(edge.A.Position.x, edge.B.Position.x) + Epsilon)
                    return $"{edge.A.Position:F5}->{edge.B.Position:F5}";
            return "missing";
        }

        private static bool TrySample(IReadOnlyList<SeamEdge> edges, float x, out Vertex sample)
        {
            foreach (SeamEdge edge in edges)
            {
                float a = edge.A.Position.x, b = edge.B.Position.x;
                if (x < Mathf.Min(a, b) - Epsilon || x > Mathf.Max(a, b) + Epsilon) continue;
                sample = Vertex.Lerp(edge.A, edge.B, Mathf.Clamp01((x - a) / (b - a)));
                return true;
            }
            sample = default;
            return false;
        }

        private static void StitchSeam(List<Vertex> triangle, IReadOnlyList<Vertex> seam, float seamZ, List<Vertex> stitched)
        {
            if (!OnSeam(triangle[0], seamZ) && !OnSeam(triangle[1], seamZ) && !OnSeam(triangle[2], seamZ)) return;
            stitched.Clear();
            bool touched = false;
            for (int index = 0; index < triangle.Count; index++)
            {
                Vertex a = triangle[index], b = triangle[(index + 1) % triangle.Count];
                bool aOnSeam = OnSeam(a, seamZ), bOnSeam = OnSeam(b, seamZ);
                if (aOnSeam)
                {
                    touched = true;
                    foreach (Vertex shared in seam)
                        if (Mathf.Abs(shared.Position.x - a.Position.x) <= Epsilon)
                        { a = new Vertex(shared.Position, shared.Normal, a.Uv); break; }
                }
                stitched.Add(a);
                if (!aOnSeam || !bOnSeam) continue;
                bool forward = b.Position.x > a.Position.x;
                for (int ordinal = 0; ordinal < seam.Count; ordinal++)
                {
                    Vertex shared = seam[forward ? ordinal : seam.Count - 1 - ordinal];
                    if (shared.Position.x <= Mathf.Min(a.Position.x, b.Position.x) + Epsilon ||
                        shared.Position.x >= Mathf.Max(a.Position.x, b.Position.x) - Epsilon) continue;
                    float t = (shared.Position.x - a.Position.x) / (b.Position.x - a.Position.x);
                    stitched.Add(new Vertex(shared.Position, shared.Normal, Vector2.Lerp(a.Uv, b.Uv, t)));
                }
            }
            if (!touched) return;
            triangle.Clear(); triangle.AddRange(stitched);
        }

        private readonly struct SeamEdge
        {
            internal SeamEdge(Vertex a, Vertex b) { A = a; B = b; }
            internal Vertex A { get; }
            internal Vertex B { get; }
        }

        private static void Split(List<Vertex> source, float edge, bool keepAbove,
            List<Vertex> inside, List<Vertex> outside)
        {
            inside.Clear(); outside.Clear();
            if (source.Count == 0) return;
            Vertex previous = source[source.Count - 1];
            float previousDistance = (previous.Position.z - edge) * (keepAbove ? 1f : -1f);
            foreach (Vertex current in source)
            {
                float distance = (current.Position.z - edge) * (keepAbove ? 1f : -1f);
                if ((distance > Epsilon && previousDistance < -Epsilon) ||
                    (distance < -Epsilon && previousDistance > Epsilon))
                {
                    Vertex intersection = Vertex.Lerp(previous, current, previousDistance / (previousDistance - distance));
                    inside.Add(intersection); outside.Add(intersection);
                }
                if (distance >= -Epsilon) inside.Add(current);
                if (distance <= Epsilon) outside.Add(current);
                previous = current; previousDistance = distance;
            }
        }

        private readonly struct Vertex
        {
            internal Vertex(Vector3 position, Vector3 normal, Vector2 uv) { Position = position; Normal = normal; Uv = uv; }
            internal Vector3 Position { get; }
            internal Vector3 Normal { get; }
            internal Vector2 Uv { get; }
            internal static Vertex Lerp(Vertex a, Vertex b, float t) => new Vertex(
                Vector3.Lerp(a.Position, b.Position, t), Vector3.Lerp(a.Normal, b.Normal, t).normalized, Vector2.Lerp(a.Uv, b.Uv, t));
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetResource() => cachedTexture = null;
    }
}
