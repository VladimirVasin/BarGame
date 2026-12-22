using System;
using System.Buffers;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using BarPromenade.Rendering;
using UnityEngine;
using UnityEngine.Rendering;

namespace BarPromenade
{
    // A static road sector covers up to 48 metres and contains many
    // independently finished submeshes. A lamp only needs the depth inside
    // its own reach. Give Unity smaller bounds and one opaque pass per cell.
    internal sealed class CityGroundShadow
    {
        private static readonly VertexAttributeDescriptor[] Layout =
        {
            new(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
            new(VertexAttribute.Normal, VertexAttributeFormat.Float32, 3)
        };

        [StructLayout(LayoutKind.Sequential)]
        private readonly struct Vertex
        {
            internal readonly Vector3 Position, Normal;
        }

        private readonly List<Vertex> vertices;
        private readonly List<int> triangles;
        private Bounds bounds;

        private CityGroundShadow(int expected)
        {
            vertices = new List<Vertex>(expected / 3);
            triangles = new List<int>(expected);
        }

        // Runs on the archive reader. Weld only exact positions AND normals
        // (URP's normal bias needs the latter). Never clip a triangle at a
        // cell edge. Include the complete overhang in the culling bounds.
        internal static CityGroundShadow[] Partition(int vertexCount, ReadOnlyMemory<byte> stream, ReadOnlyMemory<byte> indices,
            IndexFormat format, SubMeshDescriptor[] parts, Bounds bounds)
        {
            // Tiny lots and exceptional coastal meshes keep their original
            // caster. Bound temporary work on every reader, including retries.
            if (parts.Length < 2 || vertexCount < 768 || vertexCount > 3 * 32768 ||
                stream.Length % vertexCount != 0) return null;
            int stride = stream.Length / vertexCount;
            bool wide = format == IndexFormat.UInt32;
            if (stride < 24 || indices.Length != vertexCount * (wide ? 4 : 2)) return null;
            int end = 0;
            foreach (var part in parts)
            {
                if (part.topology != MeshTopology.Triangles || part.indexStart != end ||
                    part.baseVertex != 0 || part.indexCount <= 0 || part.indexCount % 3 != 0 ||
                    part.indexCount > vertexCount - end) return null;
                end += part.indexCount;
            }
            if (end != vertexCount) return null;

            // The number of depth draws can never exceed the source slots.
            // Use the longer axis for thin roads and both axes for dense areas.
            Vector3 centre = bounds.center;
            int axis = bounds.size.x >= bounds.size.z ? 0 : 2;
            int count = parts.Length >= 5 ? 4 : vertexCount >= 3072 ? 2 : 1;
            var cells = new CityGroundShadow[count];
            // A single open-addressed table per worker operation. Entries
            // encode a local vertex index plus the cell's two low bits.
            int size = 1;
            while (size < vertexCount * 2) size <<= 1;
            int[] entries = ArrayPool<int>.Shared.Rent(size);
            try
            {
                Array.Clear(entries, 0, size);
                for (int i = 0; i < vertexCount; i += 3)
                {
                    int a = Index(i), b = Index(i + 1), c = Index(i + 2);
                    if ((uint)a >= vertexCount || (uint)b >= vertexCount || (uint)c >= vertexCount) return null;
                    var first = Read(a);
                    var second = Read(b);
                    var third = Read(c);
                    Vector3 middle = (first.Position + second.Position + third.Position) * (1f / 3f);
                    int id = count > 1 && middle[axis] >= centre[axis] ? 1 : 0;
                    if (count == 4 && middle[2 - axis] >= centre[2 - axis]) id += 2;
                    var cell = cells[id] ??= new CityGroundShadow(vertexCount / count);
                    cell.Emit(first, id, entries, size - 1);
                    cell.Emit(second, id, entries, size - 1);
                    cell.Emit(third, id, entries, size - 1);
                }
            }
            finally { ArrayPool<int>.Shared.Return(entries); }
            return cells;

            int Index(int i) => wide ? BitConverter.ToInt32(indices.Span.Slice(i * 4)) : BitConverter.ToUInt16(indices.Span.Slice(i * 2));
            Vertex Read(int i) => MemoryMarshal.Read<Vertex>(stream.Span.Slice(i * stride));
        }

        private void Emit(Vertex point, int cell, int[] entries, int mask)
        {
            int slot = HashCode.Combine(point.Position.x, point.Position.y, point.Position.z,
                point.Normal.x, point.Normal.y, point.Normal.z, cell) & mask;
            while (entries[slot] != 0)
            {
                int key = entries[slot] - 1;
                int index = key >> 2;
                if ((key & 3) == cell && vertices[index].Position.Equals(point.Position) &&
                    vertices[index].Normal.Equals(point.Normal))
                {
                    triangles.Add(index);
                    return;
                }
                slot = (slot + 1) & mask;
            }
            entries[slot] = ((vertices.Count << 2) | cell) + 1;
            triangles.Add(vertices.Count);
            if (vertices.Count == 0) bounds = new Bounds(point.Position, Vector3.zero);
            else bounds.Encapsulate(point.Position);
            vertices.Add(point);
        }

        // Only archived, immutable sectors qualify. Excavated cemetery plots,
        // sand, wind, skinned meshes and movable objects retain their live pass.
        internal static void Attach(MeshRenderer surface, Material[] materials, CityGroundShadow[] cells)
        {
            if (surface.shadowCastingMode != ShadowCastingMode.On || materials.Length == 0) return;
            var ground = GroundSurfaceAppearance.SharedMaterial;
            foreach (Material material in materials)
                if (!material || material.shader != ground.shader || material.IsKeywordEnabled("_ALPHATEST_ON") ||
                    !material.GetShaderPassEnabled("ShadowCaster") || material.GetFloat("_Cull") != ground.GetFloat("_Cull"))
                    return;
            if (cells == null)
            {
                surface.gameObject.AddComponent<CityFixedShadowCaster>();
                return;
            }

            foreach (var cell in cells)
                cell?.Publish(surface, ground);
            surface.shadowCastingMode = ShadowCastingMode.Off;
        }

        private void Publish(MeshRenderer surface, Material ground)
        {
            var mesh = new Mesh
            {
                name = "Static ground depth",
                indexFormat = vertices.Count > ushort.MaxValue ? IndexFormat.UInt32 : IndexFormat.UInt16
            };
            mesh.SetVertexBufferParams(vertices.Count, Layout);
            mesh.SetVertexBufferData(vertices, 0, 0, vertices.Count, 0, MeshUpdateFlags.DontRecalculateBounds);
            mesh.SetIndices(triangles, MeshTopology.Triangles, 0, false);
            var part = mesh.GetSubMesh(0);
            part.bounds = bounds;
            mesh.SetSubMesh(0, part, MeshUpdateFlags.DontRecalculateBounds);
            mesh.bounds = bounds;
            mesh.UploadMeshData(true);
            var node = new GameObject(mesh.name) { layer = surface.gameObject.layer };
            node.AddComponent<RuntimeGeneratedMeshOwner>().Initialize(mesh);
            node.transform.SetParent(surface.transform, false);
            node.AddComponent<MeshFilter>().sharedMesh = mesh;
            var caster = node.AddComponent<MeshRenderer>();
            caster.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
            caster.sharedMaterial = ground;
            caster.renderingLayerMask = surface.renderingLayerMask;
            caster.receiveShadows = false;
            caster.motionVectorGenerationMode = MotionVectorGenerationMode.Camera;
            caster.reflectionProbeUsage = ReflectionProbeUsage.Off;
            caster.lightProbeUsage = LightProbeUsage.Off;
            node.AddComponent<CityFixedShadowCaster>();
        }
    }
}
