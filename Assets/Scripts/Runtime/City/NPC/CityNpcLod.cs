using System;
using System.Collections.Generic;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace BarPromenade
{
    /// <summary>
    /// A far skin is a subset of the imported wardrobe. CPU snapshots and GPU
    /// templates read the same subset, including the surviving morph deltas.
    /// Never touch the authoritative meshes used by hands, shoes or physics.
    /// </summary>
    internal static class CityNpcLod
    {
        private const int MaxParts = 512, MaxVertices = 262144;
        private static readonly Dictionary<Mesh, Mesh> Parts = new();
        private const int ReadbackLimit = 24 * 1024 * 1024;
        private static readonly Dictionary<Mesh, CityStreetWardrobe.Part> Channels = new();
        private static int vertices, users;
        internal static long RetainedBytes { get; private set; }
        internal static int PartCount => Channels.Count;

        internal static bool Cached(Mesh source, bool far) =>
            source && Channels.ContainsKey(far && Parts.TryGetValue(source, out var lod) ? lod : source);

        internal static CityStreetWardrobe.Part Read(Mesh source)
        {
            if (Channels.TryGetValue(source, out var entry)) return entry;
            entry = new CityStreetWardrobe.Part(source);
            if (users > 0 && Channels.Count < MaxParts * 2 && RetainedBytes + entry.Bytes <= ReadbackLimit)
            {
                RetainedBytes += entry.Bytes;
                Channels.Add(source, entry);
            }
            return entry;
        }

        // FBX stores each piece about its own origin. A boot and its shaft can
        // reference the same foot through different bind matrices. Translate
        // a whole piece into a previous piece's frame wherever possible.
        // Directions and morph deltas need no translation. The original rig
        // and all skin weights remain intact, including multi-joint sleeves.
        internal sealed class Palette<T>
        {
            private readonly Dictionary<T, int> first = new();
            private readonly List<Matrix4x4> poses = new();
            private readonly List<int> next = new();
            private readonly HashSet<(T, Matrix4x4)> original = new();
            internal bool Expanded => poses.Count > original.Count;
            internal int Saved => Mathf.Max(0, original.Count - poses.Count);

            internal void Clear()
            {
                first.Clear();
                poses.Clear();
                next.Clear();
                original.Clear();
            }

            internal bool TryOffset(T joint, Matrix4x4 bind, out Vector3 offset)
            {
                offset = default;
                if (!first.TryGetValue(joint, out int known)) return false;
                var previous = poses[known];
                Vector3 candidate = previous.inverse.MultiplyPoint3x4(bind.GetColumn(3));
                if (!Matches(previous * Matrix4x4.Translate(candidate), bind)) return false;
                offset = candidate;
                return true;
            }

            internal int Add(T joint, Matrix4x4 source, Vector3 offset, out Matrix4x4 pose)
            {
                original.Add((joint, source));
                pose = source * Matrix4x4.Translate(-offset);
                if (!first.TryGetValue(joint, out int index)) index = -1;
                for (int row = index; row >= 0; row = next[row])
                    if (Matches(poses[row], pose)) return row;
                next.Add(index);
                first[joint] = poses.Count;
                poses.Add(pose);
                return poses.Count - 1;
            }

            private static bool Matches(Matrix4x4 a, Matrix4x4 b)
            {
                for (int i = 0; i < 16; i++)
                    if (Mathf.Abs(a[i] - b[i]) > .00001f) return false;
                return true;
            }
        }

        internal static void Retain() => users++;

        internal static void Release()
        {
            // Subsystem registration can reset the cache before disposing
            // a surviving scene lease when domain reload is disabled.
            if (users > 0 && --users == 0) Reset();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            foreach (var pair in Parts)
            {
                if (pair.Value == pair.Key || !pair.Value) continue;
                if (Application.isPlaying) Object.Destroy(pair.Value);
                else Object.DestroyImmediate(pair.Value);
            }
            Parts.Clear();
            Channels.Clear();
            RetainedBytes = 0;
            users = vertices = 0;
        }

        internal static Mesh Geometry(SkinnedMeshRenderer part)
        {
            var source = part.sharedMesh;
            if (Parts.TryGetValue(source, out var cached)) return cached;
            int count = source.vertexCount;
            if (count < 48 || count > 4096 || Parts.Count >= MaxParts || vertices + count > MaxVertices ||
                source.GetIndexCount(0) > count * 9 || source.blendShapeCount > 32)
                return source;
            string name = part.name;
            // Keep facial contours, movable locks, grip contours and the entire foot contact patch.
            if (name is "GEO_FaceSurface" or "HAIR_Chin" || name.StartsWith("GEO_Hand", StringComparison.Ordinal) ||
                name.StartsWith("CLO_Glove", StringComparison.Ordinal) ||
                name.StartsWith("GEO_Foot", StringComparison.Ordinal) ||
                name.Contains("Sole"))
            {
                Parts.Add(source, source);
                return source;
            }
            var result = Reduce(source);
            Parts.Add(source, result);
            if (result != source) vertices += result.vertexCount;
            return result;
        }

        private static Mesh Reduce(Mesh mesh)
        {
            var points = mesh.vertices;
            var triangles = mesh.triangles;
            var uv = mesh.uv;
            var normals = mesh.normals;
            int size = points.Length;
            var edges = new int[triangles.Length];
            var first = new int[size];
            // A vertex on a split UV chart or open contour has an incomplete
            // fan and is locked. Each pass contracts only independent vertices,
            // retaining one endpoint's exact position, skin and UV.
            var target = new int[size];
            var locked = new bool[size];
            int removed = 0, length = triangles.Length;
            float span = mesh.bounds.size.magnitude;
            float maxEdge = span * .15f;
            float planeError = span * .012f;
            for (int v = 0; v < size; v++) target[v] = v;
            for (int pass = 0; pass < 2; pass++)
            {
                Array.Fill(first, -1);
                Array.Clear(locked, 0, size);
                for (int i = 0; i < length; i++)
                {
                    int v = triangles[i];
                    edges[i] = first[v];
                    first[v] = i;
                }
                int prior = removed;
                for (int v = 0; v < size; v++)
                {
                    if (locked[v] || first[v] < 0) continue;
                    int candidate = -1, degree = 0;
                    float best = maxEdge * maxEdge;
                    for (int i = first[v]; i >= 0; i = edges[i])
                    {
                        int a = triangles[Next(i)];
                        float distance = (points[a] - points[v]).sqrMagnitude;
                        if (distance > 0f && distance < best && Vector3.Dot(normals[a], normals[v]) > .8f)
                        {
                            candidate = a;
                            best = distance;
                        }
                        degree++;
                    }
                    if (candidate < 0 || degree < 4 || degree > 12 || !CanFold(v, candidate)) continue;
                    target[v] = candidate;
                    removed++;
                    for (int i = first[v]; i >= 0; i = edges[i])
                    {
                        locked[triangles[Next(i)]] = true;
                        locked[triangles[Previous(i)]] = true;
                    }
                }
                if (prior == removed) break;
                int write = 0;
                for (int i = 0; i < length; i += 3)
                {
                    int a = target[triangles[i]], b = target[triangles[i + 1]], c = target[triangles[i + 2]];
                    if (a == b || b == c || a == c) continue;
                    triangles[write++] = a;
                    triangles[write++] = b;
                    triangles[write++] = c;
                }
                length = write;
            }
            if (removed == 0 || length == 0) return mesh;
            int[] keep = new int[size - removed], remap = new int[size];
            int count = 0;
            for (int i = 0; i < size; i++)
                if (target[i] == i)
                {
                    keep[count] = i;
                    remap[i] = count++;
                }
            for (int i = 0; i < length; i++) triangles[i] = remap[triangles[i]];
            var result = new Mesh
            {
                name = "Street LOD " + mesh.name,
                vertices = Pick(points),
                normals = Pick(normals),
                uv = Pick(uv),
                bindposes = mesh.bindposes
            };
            if (mesh.HasVertexAttribute(VertexAttribute.Tangent)) result.tangents = Pick(mesh.tangents);
            result.SetTriangles(triangles, 0, length, 0);
            using var counts = mesh.GetBonesPerVertex();
            using var weights = mesh.GetAllBoneWeights();
            using var compact = new NativeArray<byte>(count, Allocator.Temp);
            using var influences = new NativeArray<BoneWeight1>(weights.Length, Allocator.Temp);
            int src = 0, dst = 0;
            var packed = compact;
            var entries = influences;
            for (int i = 0; i < size; i++)
            {
                int n = counts[i];
                if (target[i] == i)
                {
                    packed[remap[i]] = (byte)n;
                    for (int k = 0; k < n; k++) entries[dst++] = weights[src + k];
                }
                src += n;
            }
            result.SetBoneWeights(compact, influences.GetSubArray(0, dst));
            if (mesh.blendShapeCount > 0)
            {
                var dp = new Vector3[size];
                var dn = new Vector3[size];
                var dt = new Vector3[size];
                for (int i = 0; i < mesh.blendShapeCount; i++)
                {
                    mesh.GetBlendShapeFrameVertices(i, 0, dp, dn, dt);
                    result.AddBlendShapeFrame(mesh.GetBlendShapeName(i), mesh.GetBlendShapeFrameWeight(i, 0),
                        Pick(dp), Pick(dn), Pick(dt));
                }
            }
            return result;

            T[] Pick<T>(T[] data)
            {
                var subset = new T[keep.Length];
                for (int i = 0; i < keep.Length; i++) subset[i] = data[keep[i]];
                return subset;
            }

            bool CanFold(int v, int end)
            {
                int deleted = 0, sharedNeighbours = 0;
                for (int i = first[v]; i >= 0; i = edges[i])
                {
                    int a = triangles[Next(i)], b = triangles[Previous(i)];
                    int reverse = 0;
                    for (int j = first[v]; j >= 0; j = edges[j])
                        if (triangles[Previous(j)] == a) reverse++;
                    if (reverse != 1) return false;
                    // A third shared neighbour would create a duplicate edge.
                    int visited = 0;
                    for (int j = first[end]; j >= 0; j = edges[j])
                    {
                        if (++visited > 16) return false;
                        if (triangles[Next(j)] != a && triangles[Previous(j)] != a) continue;
                        sharedNeighbours++;
                        break;
                    }
                    if (a == end || b == end) { deleted++; continue; }
                    Vector3 edge = points[b] - points[a];
                    Vector3 before = Vector3.Cross(edge, points[v] - points[a]);
                    Vector3 after = Vector3.Cross(edge, points[end] - points[a]);
                    float facing = Vector3.Dot(before, after);
                    if (facing <= 0f || facing * facing < .75f * before.sqrMagnitude * after.sqrMagnitude ||
                        Mathf.Abs(Vector3.Dot(before.normalized, points[end] - points[v])) > planeError) return false;
                    Vector2 ab = uv[b] - uv[a], av = uv[v] - uv[a], ae = uv[end] - uv[a];
                    float area = ab.x * av.y - ab.y * av.x;
                    if (area != 0f && area * (ab.x * ae.y - ab.y * ae.x) <= 0f) return false;
                }
                return deleted == 2 && sharedNeighbours == 2;
            }

            static int Next(int i) => i % 3 == 2 ? i - 2 : i + 1;
            static int Previous(int i) => i % 3 == 0 ? i + 2 : i - 1;
        }
    }
}
