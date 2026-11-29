using System;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using UnityEngine;

namespace BarPromenade
{
    // Desktop players seek individual compressed records. The index contains no
    // asset references that would pull the rest of a district into memory.
    internal static class CitySectorArchive
    {
        internal const int Version = 6;
        internal const string Folder = "CitySectors";
        internal static string DirectoryPath { get; private set; }
        internal static bool Available { get; private set; }
#if UNITY_EDITOR
        internal static string OutputDirectory;
#endif
        [Serializable]
        internal sealed class Catalog
        {
            public int version, seed;
            public string blueprint;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Initialize()
        {
            DirectoryPath = Path.Combine(Application.streamingAssetsPath, Folder);
            string file = Path.Combine(DirectoryPath, "catalog.json");
            Available = false;
            if (!File.Exists(file)) return;
            Catalog catalog = JsonUtility.FromJson<Catalog>(File.ReadAllText(file));
            Available = catalog != null && catalog.version == Version &&
                catalog.blueprint == GameSessionState.DefaultCityBlueprintId && catalog.seed == GameSessionState.DefaultCitySeed;

        }

        internal static bool CanRead(CityLayout layout) => Available && layout != null && layout.UsesBakedSectors
#if UNITY_EDITOR
            && OutputDirectory == null
#endif
            ;

        internal static T[] ReadArray<T>(this BinaryReader reader) where T : unmanaged
        {
            int count = reader.ReadInt32();
            if (count < 0 || count > (typeof(T) == typeof(byte) ? 128 * 1024 * 1024 : 4000000)) throw new InvalidDataException("Invalid City sector array size.");
            var result = new T[count];
            ReadFully(reader, MemoryMarshal.AsBytes(result.AsSpan()));
            return result;
        }

        internal static T ReadValue<T>(this BinaryReader reader) where T : unmanaged
        {
            Span<T> value = stackalloc T[1];
            ReadFully(reader, MemoryMarshal.AsBytes(value));
            return value[0];
        }

        private static void ReadFully(BinaryReader reader, Span<byte> span)
        {
            while (!span.IsEmpty)
            {
                int read = reader.BaseStream.Read(span);
                if (read == 0) throw new EndOfStreamException();
                span = span.Slice(read);
            }
        }

#if UNITY_EDITOR
        internal static void WriteValue<T>(this BinaryWriter writer, T value) where T : unmanaged
        {
            Span<T> data = stackalloc T[1];
            data[0] = value;
            writer.BaseStream.Write(MemoryMarshal.AsBytes(data));
        }

        internal static void WriteArray<T>(this BinaryWriter writer, T[] data) where T : unmanaged
        {
            writer.Write(data.Length);
            writer.BaseStream.Write(MemoryMarshal.AsBytes(data.AsSpan()));
        }
#endif

        internal static BinaryReader Open(string file, long offset = 0)
        {
            var stream = File.OpenRead(Path.Combine(DirectoryPath, file));
            stream.Position = offset;
            return new BinaryReader(new BufferedStream(new DeflateStream(stream, CompressionMode.Decompress), 64 * 1024));
        }

#if UNITY_EDITOR
        internal static void WriteRecord(Stream file, Action<BinaryWriter> write)
        {
            using var compressed = new DeflateStream(file, System.IO.Compression.CompressionLevel.Fastest, true);
            using var writer = new BinaryWriter(compressed);
            write(writer);
        }
#endif
    }
}
