using System;
using System.Buffers;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Rendering;

namespace BarPromenade
{
    internal sealed class CityHillsideMeshPair
    {
        internal CitySectorMesh Ground, Cuts;

        internal static Task<CityHillsideMeshPair> Read(CityLayout layout, string file)
        {
            if (!CitySectorArchive.CanRead(layout)) return null;
            return Task.Run(() =>
            {
                using var reader = CitySectorArchive.Open(file);
                var pair = new CityHillsideMeshPair { Ground = CitySectorMesh.Read(reader) };
                if (reader.ReadBoolean()) pair.Cuts = CitySectorMesh.Read(reader);
                return pair;
            });
        }

#if UNITY_EDITOR
        internal static void Save(string file, Mesh ground, Mesh cuts)
        {
            if (CitySectorArchive.OutputDirectory == null) return;
            using var output = File.Create(Path.Combine(CitySectorArchive.OutputDirectory, file));
            CitySectorArchive.WriteRecord(output, writer =>
            {
                CitySectorMesh.Write(writer, ground);
                writer.Write(cuts != null);
                if (cuts != null) CitySectorMesh.Write(writer, cuts);
            });
        }
#endif
    }

    // Identical interleaved vertex streams retain UV channels, talus and joint
    // finishes. Disk reads and inflation need no Unity objects.
    internal sealed class CitySectorMesh
    {
        private int vertices;
        private VertexAttributeDescriptor[] attributes;
        // Only single-use terrain uploads borrow storage. No unbounded
        // shared pool for the exceptional large records near the river.
        private static readonly ArrayPool<byte> Buffers = ArrayPool<byte>.Create(2 * 1024 * 1024, 2);
        private bool borrowed;
        private ArraySegment<byte>[] streams;
        private IndexFormat format;
        private ArraySegment<byte> indices;
        private SubMeshDescriptor[] parts;
        private Bounds bounds;

        // The ground archive interleaves position and normal first. Other
        // layouts still render the original mesh through Unity's shadow pass.
        internal CityGroundShadow[] PrepareGroundShadows()
        {
            if (vertices <= 0 || streams.Length != 1 || streams[0].Count % vertices != 0 ||
                attributes.Length < 2 || !Has(0, VertexAttribute.Position) || !Has(1, VertexAttribute.Normal))
                return null;
            return CityGroundShadow.Partition(vertices, streams[0].AsMemory(), indices.AsMemory(), format, parts, bounds);

            bool Has(int i, VertexAttribute semantic) =>
                attributes[i].attribute == semantic && attributes[i].stream == 0 &&
                attributes[i].dimension == 3 && attributes[i].format == VertexAttributeFormat.Float32;
        }

        internal static CitySectorMesh Read(BinaryReader r, bool transient = false)
        {
            var m = new CitySectorMesh { vertices = r.ReadInt32(), attributes = r.ReadArray<VertexAttributeDescriptor>(), borrowed = transient };
            m.streams = new ArraySegment<byte>[r.ReadInt32()];
            try
            {
                for (int i = 0; i < m.streams.Length; i++) m.streams[i] = m.ReadBuffer(r);
                m.format = (IndexFormat)r.ReadInt32();
                m.indices = m.ReadBuffer(r);
                m.parts = r.ReadArray<SubMeshDescriptor>();
                m.bounds = r.ReadValue<Bounds>();
                return m;
            }
            catch
            {
                m.ReleaseBuffers();
                throw;
            }
        }

        private ArraySegment<byte> ReadBuffer(BinaryReader reader)
        {
            int length = reader.ReadInt32();
            if ((uint)length > 128 * 1024 * 1024) throw new InvalidDataException("Invalid City mesh buffer size.");
            byte[] buffer = borrowed ? Buffers.Rent(length) : new byte[length];
            try
            {
                int offset = 0;
                while (offset < length)
                {
                    int read = reader.BaseStream.Read(buffer, offset, length - offset);
                    if (read == 0) throw new EndOfStreamException();
                    offset += read;
                }
                return new ArraySegment<byte>(buffer, 0, length);
            }
            catch
            {
                if (borrowed) Buffers.Return(buffer);
                throw;
            }
        }

        internal static void Skip(BinaryReader reader) => Read(reader, transient: true).ReleaseBuffers();

        private void ReleaseBuffers()
        {
            if (!borrowed) return;
            foreach (var stream in streams)
                if (stream.Array != null) Buffers.Return(stream.Array);
            if (indices.Array != null) Buffers.Return(indices.Array);
            streams = null;
            indices = default;
            borrowed = false;
        }

        internal Mesh Create(string name)
        {
            const MeshUpdateFlags flags = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices;
            var mesh = new Mesh { name = name };
            try
            {
                mesh.SetVertexBufferParams(vertices, attributes);
                for (int i = 0; i < streams.Length; i++)
                    mesh.SetVertexBufferData(streams[i].Array, 0, 0, streams[i].Count, i, flags);
                mesh.SetIndexBufferParams(indices.Count / (format == IndexFormat.UInt16 ? 2 : 4), format);
                mesh.SetIndexBufferData(indices.Array, 0, 0, indices.Count, flags);
            }
            finally { ReleaseBuffers(); }
            mesh.subMeshCount = parts.Length;
            for (int i = 0; i < parts.Length; i++) mesh.SetSubMesh(i, parts[i], flags);
            mesh.bounds = bounds;
            return mesh;
        }

#if UNITY_EDITOR
        internal static void Write(BinaryWriter w, Mesh mesh)
        {
            using var data = Mesh.AcquireReadOnlyMeshData(mesh);
            var buffers = data[0];
            w.Write(mesh.vertexCount); w.WriteArray(mesh.GetVertexAttributes()); w.Write(buffers.vertexBufferCount);
            for (int i = 0; i < buffers.vertexBufferCount; i++) w.WriteArray(buffers.GetVertexData<byte>(i).ToArray());
            w.Write((int)mesh.indexFormat); w.WriteArray(buffers.GetIndexData<byte>().ToArray());
            var parts = new SubMeshDescriptor[mesh.subMeshCount];
            for (int i = 0; i < parts.Length; i++) parts[i] = mesh.GetSubMesh(i);
            w.WriteArray(parts); w.WriteValue(mesh.bounds);
        }
#endif
    }
}
