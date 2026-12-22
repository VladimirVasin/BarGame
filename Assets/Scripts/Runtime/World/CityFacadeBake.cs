using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace BarPromenade
{
    // The same recessed window repeats on every generated house. Bake its
    // unoccluded diffuse footprint once in wall space. Only the pane state
    // and projection frame differ between instances, including additive lots.
    internal static class CityFacadeBake
    {
        private const int Capacity = 1024, Size = 64;
        private static readonly Dictionary<CityBuildingAssetRegistry, int> Indices = new();
        private static readonly House[] Houses = new House[Capacity];
        private static readonly Stack<int> Available = new();
        private static Texture2D footprint, projections;
        private static bool dirty;
        internal static int ActiveCount { get; private set; }

        private sealed class House
        {
            internal readonly Pane[] Panes = new Pane[2];
            internal bool Merged;
        }

        internal sealed class Pane
        {
            private readonly Light inward;
            private readonly int x, row;
            private readonly Vector3 center;
            private bool requested, merged;
            private float strength;
            internal bool Baked { get; private set; }

            internal Pane(int index, int slot, Light light, Vector3 position, Vector3 normal, bool initial)
            {
                inward = light;
                row = index;
                x = slot * 2;
                center = position;
                merged = initial;
                projections.SetPixel(x + 1, row, new Color(normal.x, normal.y, normal.z, 0));
                dirty = true;
            }

            internal void SetMerged(bool value)
            {
                merged = value;
                if (inward) Present(requested);
            }

            internal void Present(bool enabled)
            {
                requested = enabled;
                if (inward.enabled != (enabled && !merged)) inward.enabled = enabled && !merged;
                bool active = enabled && merged;
                float intensity = active ? inward.intensity : 0f;
                if (active == Baked && intensity == strength) return;
                // Last sector and lighting owner may be destroyed in either order.
                if (!projections || Houses[row]?.Panes[x / 2] != this) return;
                if (active != Baked) ActiveCount += active ? 1 : -1;
                Baked = active;
                strength = intensity;
                projections.SetPixel(x, row, new Color(center.x, center.y, center.z, intensity));
                dirty = true;
            }
        }

        internal static int Index(CityBuildingAssetRegistry registry)
        {
            if (Indices.TryGetValue(registry, out int existing)) return existing;
            // Row zero is reserved for ordinary, fully realtime lighting.
            if (Indices.Count >= Capacity - 1 || !SystemInfo.SupportsTextureFormat(TextureFormat.RGBAFloat) ||
                !SystemInfo.SupportsTextureFormat(TextureFormat.RHalf)) return 0;
            int row = Available.Count > 0 ? Available.Pop() : Indices.Count + 1;
            Indices.Add(registry, row);
            Houses[row] = new House();
            return row;
        }

        internal static Pane Bind(CityBuildingAssetRegistry registry, Light inward, Vector3 center, Vector3 normal)
        {
            if (!Indices.TryGetValue(registry, out int row)) return null;
            House house = Houses[row];
            for (int slot = 0; slot < house.Panes.Length; slot++)
            {
                if (house.Panes[slot] != null) continue;
                if (!footprint) Bake(inward);
                return house.Panes[slot] = new Pane(row, slot, inward, center, normal, house.Merged);
            }
            return null;
        }

        internal static void SetMerged(int row, bool value)
        {
            var house = Houses[row];
            if (house == null || house.Merged == value) return;
            house.Merged = value;
            foreach (var pane in house.Panes) pane?.SetMerged(value);
        }

        private static void Bake(Light source)
        {
            projections = new Texture2D(4, Capacity, TextureFormat.RGBAFloat, false, true)
            {
                name = "City facade pane frames", filterMode = FilterMode.Point, hideFlags = HideFlags.HideAndDontSave
            };
            projections.SetPixels(new Color[4 * Capacity]);
            footprint = new Texture2D(Size, Size, TextureFormat.RHalf, false, true)
            {
                name = "City window diffuse", wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave
            };
            float outer = Mathf.Cos(source.spotAngle * .5f * Mathf.Deg2Rad);
            float inner = Mathf.Cos(source.innerSpotAngle * .5f * Mathf.Deg2Rad);
            float z = CityWindowLighting.FacadeSourceOffset;
            for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                float u = ((x + .5f) * 2f / Size - 1f) * source.range;
                float v = ((y + .5f) * 2f / Size - 1f) * source.range;
                float r2 = u * u + v * v + z * z;
                float cos = z / Mathf.Sqrt(r2);
                float d = r2 / (source.range * source.range);
                float spot = Mathf.Clamp01((cos - outer) / (inner - outer));
                float falloff = Mathf.Clamp01(1f - d * d) * spot;
                float irradiance = cos * falloff * falloff / r2;
                footprint.SetPixel(x, y, new Color(irradiance, 0, 0));
            }
            footprint.Apply(false, true);
            var color = source.color.linear;
            Shader.SetGlobalVector("_CityPaneTint", new Vector4(color.r, color.g, color.b, .5f / source.range));
            Shader.SetGlobalTexture("_CityPaneBake", footprint);
            Shader.SetGlobalTexture("_CityPaneFrames", projections);
            dirty = true;
        }

        internal static void Flush()
        {
            if (!dirty) return;
            projections.Apply(false, false);
            dirty = false;
        }

        internal static void Release(CityBuildingAssetRegistry registry)
        {
            if (ReferenceEquals(registry, null) || !Indices.Remove(registry, out int row)) return;
            SetMerged(row, false);
            Houses[row] = null;
            Available.Push(row);
            if (!projections) return;
            for (int x = 0; x < 4; x++) projections.SetPixel(x, row, Color.clear);
            dirty = true;
        }

        internal static void Reset()
        {
            if (footprint)
            {
                Shader.SetGlobalTexture("_CityPaneBake", null);
                Shader.SetGlobalTexture("_CityPaneFrames", null);
            }
            CoreUtils.Destroy(footprint);
            CoreUtils.Destroy(projections);
            projections = footprint = null;
            System.Array.Clear(Houses, 0, Capacity);
            Available.Clear();
            Indices.Clear();
            dirty = false;
            ActiveCount = 0;
        }
    }
}
