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
        private byte[][] streams;
        private IndexFormat format;
        private byte[] indices;
        private SubMeshDescriptor[] parts;
        private Bounds bounds;

        internal static CitySectorMesh Read(BinaryReader r)
        {
            var m = new CitySectorMesh { vertices = r.ReadInt32(), attributes = r.ReadArray<VertexAttributeDescriptor>() };
            m.streams = new byte[r.ReadInt32()][];
            for (int i = 0; i < m.streams.Length; i++) m.streams[i] = r.ReadArray<byte>();
            m.format = (IndexFormat)r.ReadInt32();
            m.indices = r.ReadArray<byte>(); m.parts = r.ReadArray<SubMeshDescriptor>(); m.bounds = r.ReadValue<Bounds>();
            return m;
        }

        internal Mesh Create(string name)
        {
            const MeshUpdateFlags flags = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices;
            var mesh = new Mesh { name = name };
            mesh.SetVertexBufferParams(vertices, attributes);
            for (int i = 0; i < streams.Length; i++)
                mesh.SetVertexBufferData(streams[i], 0, 0, streams[i].Length, i, flags);
            mesh.SetIndexBufferParams(indices.Length / (format == IndexFormat.UInt16 ? 2 : 4), format);
            mesh.SetIndexBufferData(indices, 0, 0, indices.Length, flags);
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
