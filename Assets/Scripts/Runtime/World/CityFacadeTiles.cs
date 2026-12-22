using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace BarPromenade
{
    // One pair for all loaded banks. Original 1024 maps remain available at
    // street level. At distance start colour at mip 1, keep the complete
    // physical response chain. Copy compressed blocks directly on the GPU.
    internal static class CityFacadeTiles
    {
        internal const string ShaderName = "Bar Promenade/City Facade Array";
        private const int Size = 512, Capacity = 24;
        private static readonly Dictionary<(Texture, Texture), int> Layers = new();
        private static Texture2DArray albedo, response;
        private static int owners;
        internal static Material Material { get; private set; }
        internal static int Count => Layers.Count;
        internal static long Bytes { get; private set; }

        internal static void Retain() => owners++;
        internal static void Release()
        {
            if (owners > 0 && --owners == 0) Reset();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            CityFacadeBake.Reset();
            if (Material) CitySurfaceLibrary.ReleaseFacadeMaterial(Material);
            CoreUtils.Destroy(Material);
            CoreUtils.Destroy(albedo);
            CoreUtils.Destroy(response);
            Material = null;
            albedo = response = null;
            owners = 0;
            Bytes = 0;
            Layers.Clear();
        }

        internal static int Layer(Material source, MaterialPropertyBlock block)
        {
            if (block.GetTexture("_BaseMap") is not Texture2D pigment ||
                block.GetTexture("_SceneMaterialResponse") is not Texture2D relief) return -1;
            if (Layers.TryGetValue((pigment, relief), out int layer)) return layer;
            if (Layers.Count == Capacity || !Accept(pigment, Size * 2) || !Accept(relief, Size)) return -1;
            if (!Material && !Create(source, pigment, relief)) return -1;
            if (!Compatible(pigment, albedo) || !Compatible(relief, response)) return -1;
            layer = Layers.Count;
            for (int mip = 0; mip < albedo.mipmapCount; mip++)
            {
                Graphics.CopyTexture(pigment, 0, mip + 1, albedo, layer, mip);
                Graphics.CopyTexture(relief, 0, mip, response, layer, mip);
            }
            Layers.Add((pigment, relief), layer);
            return layer;
        }

        private static bool Accept(Texture2D map, int size) =>
            map.width == size && map.height == size && map.format == TextureFormat.BC7 &&
            map.wrapMode == TextureWrapMode.Repeat && map.activeMipmapLimit == 0 &&
            map.mipmapCount == (size == Size ? 10 : 11);

        private static bool Compatible(Texture2D map, Texture2DArray array) =>
            map.graphicsFormat == array.graphicsFormat && map.filterMode == array.filterMode &&
            map.anisoLevel == array.anisoLevel && map.mipMapBias == array.mipMapBias;

        private static bool Create(Material source, Texture2D pigment, Texture2D relief)
        {
            const CopyTextureSupport required = CopyTextureSupport.Basic | CopyTextureSupport.DifferentTypes;
            if (!SystemInfo.supports2DArrayTextures || SystemInfo.maxTextureArraySlices < Capacity ||
                (SystemInfo.copyTextureSupport & required) != required) return false;
            long bytes = 0;
            for (int size = Size; size > 0; size >>= 1)
            {
                int blocks = (size + 3) / 4;
                bytes += blocks * blocks * 16L * Capacity * 2;
            }
            var manifest = CitySurfaceLibrary.Manifest;
            if (manifest.estimated_gpu_bytes + bytes > manifest.gpu_budget_bytes) return false;
            Shader shader = Resources.Load<Shader>("Shaders/CityFacadeArray");
            if (!shader || !shader.isSupported) return false;
            var shared = new Material(source)
            {
                shader = shader, name = "City facade array", hideFlags = HideFlags.HideAndDontSave,
                enableInstancing = false
            };
            if (!CitySurfaceLibrary.RegisterFacadeMaterial(shared))
            {
                CoreUtils.Destroy(shared);
                return false;
            }
            albedo = CreateArray(pigment, "City facade pigments");
            response = CreateArray(relief, "City facade response");
            shared.SetTexture("_FacadeAlbedoArray", albedo);
            shared.SetTexture("_FacadeResponseArray", response);
            shared.SetFloat("_SceneResponseStrength", 1f);
            shared.SetFloat("_SceneNormalStrength", 0f);
            Material = shared;
            Bytes = bytes;
            return true;
        }

        private static Texture2DArray CreateArray(Texture2D source, string label)
        {
            var array = new Texture2DArray(Size, Size, Capacity, source.graphicsFormat,
                UnityEngine.Experimental.Rendering.TextureCreationFlags.MipChain)
            {
                name = label, wrapMode = TextureWrapMode.Repeat, filterMode = source.filterMode,
                anisoLevel = source.anisoLevel, mipMapBias = source.mipMapBias, hideFlags = HideFlags.HideAndDontSave
            };
            array.Apply(false, true);
            return array;
        }
    }
}
