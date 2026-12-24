using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;

namespace BarPromenade
{
    /// <summary>One district's immutable source data and reusable output for opaque facade batches.</summary>
    internal sealed class CityFacadeMesh
    {
        private static readonly int Tint = Shader.PropertyToID("_BaseColor");
        private static readonly int TransformST = Shader.PropertyToID("_BaseMap_ST");
        private static readonly int Metallic = Shader.PropertyToID("_Metallic");
        private static readonly int Decks = Shader.PropertyToID("_FacadeDecks");
        private static readonly int FinishId = Shader.PropertyToID("_FacadeFinish");

        // One interleaved upload. Keep the original object position for mortar,
        // wear and runoff, even when a batch spans several rotated buildings.
        [StructLayout(LayoutKind.Sequential)]
        private struct Vertex
        {
            internal Vector3 Position, Normal;
            internal Vector2 UV;
            internal Vector4 Tint, Sheet, Finish, Source;
        }

        private static readonly VertexAttributeDescriptor[] Layout =
        {
            new(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
            new(VertexAttribute.Normal, VertexAttributeFormat.Float32, 3),
            new(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 2),
            new(VertexAttribute.TexCoord3, VertexAttributeFormat.Float32, 4),
            new(VertexAttribute.TexCoord4, VertexAttributeFormat.Float32, 4),
            new(VertexAttribute.TexCoord5, VertexAttributeFormat.Float32, 4),
            new(VertexAttribute.TexCoord6, VertexAttributeFormat.Float32, 4)
        };

        private sealed class SourceData
        {
            internal Vector3[] Positions, Normals;
            internal Vector2[] UVs;
            internal int[] Indices;
            internal ShadowData Shadow;
        }

        // Simplify once per imported part, before the lot transform. Snap only
        // vertices joined by short mesh edges. Reuse the same anchor across UV
        // seams; never bridge separate piers, balcony reveals or vestibules.
        private sealed class ShadowData
        {
            internal readonly List<Vector3> Positions = new(), Normals = new();
            internal readonly List<int> Indices = new();
            internal readonly float Scale;

            internal ShadowData(SourceData source, float scale)
            {
                Scale = scale;
                float limit = .022f / scale;
                float radius2 = limit * limit;
                var anchors = new Dictionary<Vector3, Vector3>();
                Vector3[] points = source.Positions;
                int[] indices = source.Indices;
                for (int i = 0; i < indices.Length; i += 3)
                {
                    Vector3 a = points[indices[i]], b = points[indices[i + 1]], c = points[indices[i + 2]];
                    Join(a, b);
                    Join(b, c);
                    Join(c, a);
                }

                // Keep normals for URP's normal bias. Unreferenced bevel
                // vertices and triangles have no storage in the uploaded mesh.
                var remap = new int[points.Length];
                for (int i = 0; i < indices.Length; i += 3)
                {
                    int a = indices[i], b = indices[i + 1], c = indices[i + 2];
                    Vector3 p = Snap(a), q = Snap(b), r = Snap(c);
                    if (p == q || q == r || p == r) continue;
                    Emit(a, p);
                    Emit(b, q);
                    Emit(c, r);
                }

                void Join(Vector3 a, Vector3 b)
                {
                    if ((a - b).sqrMagnitude > radius2) return;
                    bool fixedA = anchors.TryGetValue(a, out Vector3 first);
                    bool fixedB = anchors.TryGetValue(b, out Vector3 second);
                    if (fixedA && fixedB) return;
                    // Never move an anchor or extend a chain beyond the cap.
                    Vector3 anchor = fixedA ? first : fixedB ? second : (a + b) * .5f;
                    if ((a - anchor).sqrMagnitude > radius2 || (b - anchor).sqrMagnitude > radius2) return;
                    anchors[a] = anchors[b] = anchor;
                }

                Vector3 Snap(int i) => anchors.TryGetValue(points[i], out var p) ? p : points[i];

                void Emit(int i, Vector3 p)
                {
                    if (remap[i] == 0)
                    {
                        Positions.Add(p);
                        Normals.Add(source.Normals[i]);
                        remap[i] = Positions.Count;
                    }
                    Indices.Add(remap[i] - 1);
                }
            }
        }

        private readonly Dictionary<Mesh, SourceData> sources = new();
        private readonly List<Vertex> vertices = new();
        private readonly List<int> triangles = new();
        private readonly List<Vector3> shadowPositions = new(), shadowNormals = new();
        private readonly List<int> shadowTriangles = new();
        private bool completeShadow;
        private readonly bool linear = QualitySettings.activeColorSpace == ColorSpace.Linear;

        internal void Clear()
        {
            vertices.Clear();
            triangles.Clear();
            shadowPositions.Clear();
            shadowNormals.Clear();
            shadowTriangles.Clear();
            completeShadow = true;
        }

        internal bool Append(Mesh source, Matrix4x4 toBatch, MaterialPropertyBlock props, int layer,
            int bakeIndex, bool buildShadow)
        {
            if (!source || layer < 0 || props == null || !props.HasProperty(Tint) ||
                !props.HasProperty(Metallic)) return false;
            float determinant = toBatch.determinant;
            if (!float.IsFinite(determinant) || determinant <= 0f) return false;
            if (!sources.TryGetValue(source, out var data))
            {
                data = Read(source);
                sources.Add(source, data);
            }
            if (data == null) return false;

            // CityBuildingSurfaceAppearance writes sRGB via SetColor. A UV
            // channel reaches the shader verbatim, unlike a color property.
            // Opaque batches ignore tint alpha and read smoothness from the
            // response array. Reuse both channels without widening the vertex.
            Vector4 decks = props.GetVector(Decks);
            Color color = props.GetColor(Tint);
            color.a = decks.x;
            Vector4 st = props.HasProperty(TransformST) ? props.GetVector(TransformST) : new Vector4(1f, 1f, 0f, 0f);
            var vertex = new Vertex
            {
                Tint = linear ? color.linear : color,
                Sheet = new Vector4(layer, props.GetFloat(Metallic), decks.y, bakeIndex),
                Finish = props.GetVector(FinishId)
            };
            Matrix4x4 normalMatrix = toBatch.inverse.transpose;
            int first = vertices.Count;
            for (int i = 0; i < data.Positions.Length; i++)
            {
                Vector3 p = data.Positions[i], n = data.Normals[i];
                Vector2 uv = data.UVs[i];
                vertex.Position = toBatch.MultiplyPoint3x4(p);
                vertex.Normal = normalMatrix.MultiplyVector(n).normalized;
                vertex.UV = new Vector2(uv.x * st.x + st.z, uv.y * st.y + st.w);
                vertex.Source = new Vector4(p.x, p.y, p.z, Mathf.Abs(n.z) > Mathf.Abs(n.x) ? 1f : 0f);
                vertices.Add(vertex);
            }
            foreach (int index in data.Indices) triangles.Add(first + index);
            if (buildShadow && completeShadow)
            {
                Vector3 scale = toBatch.lossyScale;
                float maxScale = Mathf.Max(Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.y)), Mathf.Abs(scale.z));
                var shadow = data.Shadow ??= new ShadowData(data, maxScale);
                completeShadow = shadow.Indices.Count > 0 && maxScale <= shadow.Scale * 1.0001f;
                int offset = shadowPositions.Count;
                foreach (Vector3 p in shadow.Positions) shadowPositions.Add(toBatch.MultiplyPoint3x4(p));
                foreach (Vector3 n in shadow.Normals) shadowNormals.Add(normalMatrix.MultiplyVector(n).normalized);
                foreach (int index in shadow.Indices) shadowTriangles.Add(offset + index);
            }
            return true;
        }

        internal Mesh FinishShadow()
        {
            if (!completeShadow || shadowTriangles.Count == 0 || shadowTriangles.Count >= triangles.Count) return null;
            var mesh = new Mesh
            {
                name = "City facade shadow",
                indexFormat = shadowPositions.Count > ushort.MaxValue ? IndexFormat.UInt32 : IndexFormat.UInt16
            };
            mesh.SetVertices(shadowPositions);
            mesh.SetNormals(shadowNormals);
            mesh.SetIndices(shadowTriangles, MeshTopology.Triangles, 0);
            mesh.UploadMeshData(true);
            return mesh;
        }

        internal Mesh Finish()
        {
            if (triangles.Count == 0) return null;
            var mesh = new Mesh
            {
                name = "City facade batch",
                indexFormat = vertices.Count > ushort.MaxValue ? IndexFormat.UInt32 : IndexFormat.UInt16
            };
            mesh.SetVertexBufferParams(vertices.Count, Layout);
            mesh.SetVertexBufferData(vertices, 0, 0, vertices.Count, 0, MeshUpdateFlags.DontRecalculateBounds);
            mesh.SetIndices(triangles, MeshTopology.Triangles, 0, false);
            mesh.RecalculateBounds();
            mesh.UploadMeshData(true);
            return mesh;
        }

        private static SourceData Read(Mesh source)
        {
            if (source.vertexCount == 0 || source.subMeshCount != 1 || source.GetTopology(0) != MeshTopology.Triangles ||
                source.GetIndexCount(0) == 0 || source.GetIndexCount(0) % 3 != 0 ||
                !Channel(source, VertexAttribute.Position, 3) || !Channel(source, VertexAttribute.Normal, 3) ||
                !Channel(source, VertexAttribute.TexCoord0, 2)) return null;
            SourceData data;
            try
            {
#if UNITY_EDITOR
                using var view = UnityEditor.MeshUtility.AcquireReadOnlyMeshData(source);
                data = Decode(view[0]);
#else
                if (source.isReadable)
                {
                    using var view = Mesh.AcquireReadOnlyMeshData(source);
                    data = Decode(view[0]);
                }
                else data = ReadBuffers(source);
#endif
            }
            catch (Exception error) when (error is UnityException or InvalidOperationException or ArgumentException)
            {
                // A device without mesh readback keeps the original renderer.
                return null;
            }
            foreach (int i in data.Indices)
                if ((uint)i >= (uint)data.Positions.Length) return null;
            for (int i = 0; i < data.Positions.Length; i++)
                if (!float.IsFinite(data.Positions[i].sqrMagnitude) || !float.IsFinite(data.Normals[i].sqrMagnitude) ||
                    !float.IsFinite(data.UVs[i].sqrMagnitude)) return null;
            return data;
        }

        private static bool Channel(Mesh mesh, VertexAttribute attribute, int dimension) =>
            mesh.HasVertexAttribute(attribute) && mesh.GetVertexAttributeDimension(attribute) >= dimension &&
            mesh.GetVertexAttributeFormat(attribute) is VertexAttributeFormat.Float32 or VertexAttributeFormat.Float16;

        private static SourceData Decode(Mesh.MeshData data)
        {
            using var positions = new NativeArray<Vector3>(data.vertexCount, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
            using var normals = new NativeArray<Vector3>(data.vertexCount, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
            using var uv = new NativeArray<Vector2>(data.vertexCount, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
            using var indices = new NativeArray<int>(data.GetSubMesh(0).indexCount, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
            data.GetVertices(positions);
            data.GetNormals(normals);
            data.GetUVs(0, uv);
            data.GetIndices(indices, 0, true);
            return new SourceData { Positions = positions.ToArray(), Normals = normals.ToArray(),
                UVs = uv.ToArray(), Indices = indices.ToArray() };
        }

#if !UNITY_EDITOR
        // GPU-only FBX. Read each required stream just once per unique mesh,
        // including when all three attributes share the same interleaved data.
        private static SourceData ReadBuffers(Mesh mesh)
        {
            var streams = new byte[mesh.vertexBufferCount][];
            var positions = new AttributeReader(mesh, VertexAttribute.Position, streams);
            var normals = new AttributeReader(mesh, VertexAttribute.Normal, streams);
            var uv = new AttributeReader(mesh, VertexAttribute.TexCoord0, streams);
            var part = mesh.GetSubMesh(0);
            var data = new SourceData { Positions = new Vector3[mesh.vertexCount], Normals = new Vector3[mesh.vertexCount],
                UVs = new Vector2[mesh.vertexCount], Indices = new int[part.indexCount] };
            for (int i = 0; i < data.Positions.Length; i++)
            {
                data.Positions[i] = positions.Read3(i);
                data.Normals[i] = normals.Read3(i);
                data.UVs[i] = uv.Read2(i);
            }
            byte[] elements = ReadBytes(mesh.GetIndexBuffer());
            bool wide = mesh.indexFormat == IndexFormat.UInt32;
            for (int i = 0; i < data.Indices.Length; i++)
            {
                int index = part.indexStart + i;
                data.Indices[i] = part.baseVertex + (wide ? BitConverter.ToInt32(elements, index * 4) :
                    BitConverter.ToUInt16(elements, index * 2));
            }
            return data;
        }

        private static byte[] ReadBytes(GraphicsBuffer buffer)
        {
            if (buffer == null) throw new InvalidOperationException("Missing facade mesh buffer.");
            using (buffer)
            {
                var bytes = new byte[checked(buffer.count * buffer.stride)];
                buffer.GetData(bytes);
                return bytes;
            }
        }

        private readonly struct AttributeReader
        {
            private readonly int offset, stride, width;
            private readonly byte[] data;

            internal AttributeReader(Mesh mesh, VertexAttribute attribute, byte[][] streams)
            {
                int stream = mesh.GetVertexAttributeStream(attribute);
                data = streams[stream] ??= ReadBytes(mesh.GetVertexBuffer(stream));
                stride = mesh.GetVertexBufferStride(stream);
                offset = mesh.GetVertexAttributeOffset(attribute);
                width = mesh.GetVertexAttributeFormat(attribute) == VertexAttributeFormat.Float32 ? 4 : 2;
            }

            private float Value(int at) => width == 4 ? BitConverter.ToSingle(data, at) :
                Mathf.HalfToFloat(BitConverter.ToUInt16(data, at));

            internal Vector2 Read2(int i)
            {
                int at = offset + stride * i;
                return new Vector2(Value(at), Value(at + width));
            }

            internal Vector3 Read3(int i)
            {
                int at = offset + stride * i;
                return new Vector3(Value(at), Value(at + width), Value(at + width * 2));
            }
        }
#endif
    }
}
