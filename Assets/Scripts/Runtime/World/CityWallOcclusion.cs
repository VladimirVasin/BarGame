using System.Collections.Generic;
using UnityEngine;

namespace BarPromenade
{
    // The city is assembled at runtime. Only solid parts of loaded, opaque
    // facades may hide geometry. Never bridge two wings or a doorway.
    internal sealed class CityWallOcclusion : MonoBehaviour
    {
        private static readonly List<CityWallOcclusion> Sites = new();
        private static readonly Panel[] Panels = new Panel[24];
        private static int count;
        internal static int Version { get; private set; }
        private static Vector3 eye;
        private static float near;
        private Bounds[] solids;
        private Vector3 origin, right, forward;
        private bool placed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetSites() { Sites.Clear(); count = Version = 0; }

        internal static void Attach(CityBuildingAssetRegistry house)
        {
            // These match the facade prisms, including the vestibule cut,
            // residential arch and balcony recesses in city_building_parts.py.
            if (house.District != CityDistrictKind.Residential) return;
            var parts = house.ColliderBounds;
            var wall = house.gameObject.AddComponent<CityWallOcclusion>();
            wall.solids = new Bounds[parts.Count];
            for (int i = 0; i < parts.Count; i++) wall.solids[i] = parts[i];
        }

        internal static void AttachPub(Transform root)
        {
            // Actual masonry from bar_exterior.build_parts, in the door's
            // +X-outward frame. Do not assume a solid shopfront or roof.
            root.gameObject.AddComponent<CityWallOcclusion>().solids = new[]
            {
                new Bounds(new Vector3(-8.58f, 3.06f, 0f), new Vector3(.28f, 6.12f, 12f)),
                new Bounds(new Vector3(-4.29f, 3.06f, -5.99f), new Vector3(8.58f, 6.12f, .28f)),
                new Bounds(new Vector3(-4.29f, 3.06f, 5.99f), new Vector3(8.58f, 6.12f, .28f))
            };
        }

        private void OnEnable() { placed = false; Sites.Add(this); CityStreetDetail.Invalidate(); }
        private void OnDisable() { Sites.Remove(this); CityStreetDetail.Invalidate(); }

        internal static void Prepare(Camera camera)
        {
            Version++;
            eye = camera.transform.position;
            float slope = Mathf.Tan(camera.fieldOfView * .5f * Mathf.Deg2Rad);
            near = camera.nearClipPlane * Mathf.Sqrt(1f + slope * slope * (1f + camera.aspect * camera.aspect)) + .2f;
            count = 0;
            if (camera.orthographic) return;
            foreach (var site in Sites)
            {
                if (!site.placed)
                {
                    site.origin = site.transform.position;
                    site.right = site.transform.right;
                    site.forward = site.transform.forward;
                    site.placed = true;
                }
                if ((site.origin - eye).sqrMagnitude > 40f * 40f || site.solids == null) continue;
                foreach (Bounds box in site.solids)
                {
                    Vector3 p = box.center, e = box.extents;
                    Vector3 centre = site.origin + p.x * site.right + p.y * Vector3.up + p.z * site.forward;
                    AddFace(centre, site.forward, site.right, e.z, e.x, e.y);
                    AddFace(centre, site.right, site.forward, e.x, e.z, e.y);
                }
            }
        }

        private static void AddFace(Vector3 centre, Vector3 axis, Vector3 across, float depth, float width, float height)
        {
            if (width < .65f || height < .65f || depth < .12f) return;
            Vector3 offset = centre - eye;
            float z = Vector3.Dot(offset, axis);
            float distance = Mathf.Abs(z) - depth;
            if (distance < near || distance > 32f) return;
            // Prefer large nearby panels. Dropping a candidate can only cost
            // a missed cull. Inset the edges to exclude bevels and seams.
            float rank = width * height / offset.sqrMagnitude;
            int index = count;
            while (index > 0 && Panels[index - 1].Rank < rank) index--;
            if (index == Panels.Length) return;
            for (int i = Mathf.Min(count, Panels.Length - 1); i > index; i--) Panels[i] = Panels[i - 1];
            count = Mathf.Min(count + 1, Panels.Length);
            Panels[index] = new Panel(offset, z > 0f ? axis : -axis, across, distance + .08f,
                width - .12f, height - .12f, rank);
        }

        internal static int PanelCapacity => Panels.Length;

        internal static int CopyPanels(Unity.Collections.NativeArray<Panel> target)
        {
            Unity.Collections.NativeArray<Panel>.Copy(Panels, target, count);
            return count;
        }

        internal static bool Hidden(Bounds bounds)
        {
            Vector3 offset = bounds.center - eye;
            for (int i = 0; i < count; i++)
                if (Panels[i].Contains(offset, bounds.extents)) return true;
            return false;
        }

        // An AABB is hidden only if its nearest extreme is past the panel
        // and all eight corners lie inside each of the four edge planes.
        internal readonly struct Panel
        {
            private readonly Vector3 normal, left, right, bottom, top;
            private readonly float depth;
            internal readonly float Rank;

            internal Panel(Vector3 offset, Vector3 normal, Vector3 across, float depth,
                float halfWidth, float halfHeight, float rank)
            {
                this.normal = normal;
                this.depth = depth;
                Rank = rank;
                float x = Vector3.Dot(offset, across);
                left = across * depth - normal * (x - halfWidth);
                right = normal * (x + halfWidth) - across * depth;
                bottom = Vector3.up * depth - normal * (offset.y - halfHeight);
                top = normal * (offset.y + halfHeight) - Vector3.up * depth;
            }

            internal bool Contains(Vector3 delta, Vector3 extent) =>
                Minimum(normal, delta, extent) > depth && Minimum(left, delta, extent) > 0f &&
                Minimum(right, delta, extent) > 0f && Minimum(bottom, delta, extent) > 0f &&
                Minimum(top, delta, extent) > 0f;

            private static float Minimum(Vector3 n, Vector3 d, Vector3 e) =>
                Vector3.Dot(n, d) - Mathf.Abs(n.x) * e.x - Mathf.Abs(n.y) * e.y - Mathf.Abs(n.z) * e.z;
        }
    }
}
