using UnityEngine;

namespace BarPromenade.Rendering
{
    // The static depth of a fixture depends only on masonry within its reach.
    // A light and a changed caster that intersect always share at least one
    // bucket. Wrapping the coordinates can cause an extra bake, never a miss.
    internal readonly struct CityShadowFootprint
    {
        private const int Width = 128, Mask = Width - 1, MaximumSide = 16;
        private const float Cell = 12f;
        private static readonly ulong[] Revisions = new ulong[Width * Width];
        private static ulong revision, global;
        private readonly int left, right, bottom, top;

        internal CityShadowFootprint(Bounds bounds)
        {
            Vector3 min = bounds.min, max = bounds.max;
            left = Mathf.FloorToInt(min.x / Cell);
            right = Mathf.FloorToInt(max.x / Cell);
            bottom = Mathf.FloorToInt(min.z / Cell);
            top = Mathf.FloorToInt(max.z / Cell);
        }

        private bool Large => (uint)(right - left) >= MaximumSide || (uint)(top - bottom) >= MaximumSide;

        // Expire unknown owners and outsize terrain as a whole. Load and
        // teardown can publish a bank while another district has live tiles.
        internal static void InvalidateAll() => global = ++revision;

        internal static void Invalidate(Bounds world)
        {
            var area = new CityShadowFootprint(world);
            if (area.Large) { InvalidateAll(); return; }
            ulong current = ++revision;
            for (int z = area.bottom; z <= area.top; z++)
            for (int x = area.left; x <= area.right; x++)
                Revisions[(z & Mask) * Width + (x & Mask)] = current;
        }

        internal ulong Stamp
        {
            get
            {
                if (Large) return revision;
                ulong newest = global;
                for (int z = bottom; z <= top; z++)
                for (int x = left; x <= right; x++)
                {
                    ulong value = Revisions[(z & Mask) * Width + (x & Mask)];
                    if (value > newest) newest = value;
                }
                return newest;
            }
        }
    }
}
