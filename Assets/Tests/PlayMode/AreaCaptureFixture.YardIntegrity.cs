using System;
using System.Collections.Generic;
using System.Linq;
using BarPromenade.Tests.Infrastructure;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;

namespace BarPromenade.Tests.PlayMode
{
    public sealed partial class AreaCaptureFixture
    {
        // Batches have released their CPU copies. Read only this small, final vertex stream in tests.
        private static IEnumerable<Vector3> PlacedVertices(MeshFilter filter)
        {
            Mesh mesh = filter.sharedMesh;
            const VertexAttribute attribute = VertexAttribute.Position;
            Assert.That(mesh.GetVertexAttributeFormat(attribute), Is.EqualTo(VertexAttributeFormat.Float32));
            int stream = mesh.GetVertexAttributeStream(attribute);
            int stride = mesh.GetVertexBufferStride(stream);
            int offset = mesh.GetVertexAttributeOffset(attribute);
            var bytes = new byte[mesh.vertexCount * stride];
            using (var buffer = mesh.GetVertexBuffer(stream)) buffer.GetData(bytes);
            Matrix4x4 pose = filter.transform.localToWorldMatrix;
            for (int i = 0; i < mesh.vertexCount; i++, offset += stride)
                yield return pose.MultiplyPoint3x4(new Vector3(BitConverter.ToSingle(bytes, offset),
                    BitConverter.ToSingle(bytes, offset + 4), BitConverter.ToSingle(bytes, offset + 8)));
        }

        private static bool GroundSector(Collider c) =>
            c is MeshCollider && c.name.StartsWith("Ground sector", StringComparison.Ordinal);

        private static void InspectYardGeometry(CityGameRoot city, LocationIntegrity audit)
        {
            var plan = city.World.OpenAreaDecorationPlan;
            var site = plan.HomeYardSite.Value;
            var root = city.World.OpenAreaDecorationRoot;
            var geometry = root.GetComponentsInChildren<MeshFilter>(true)
                .Where(f => f.name.StartsWith("Imported Open Area Chunk", StringComparison.Ordinal))
                .SelectMany(PlacedVertices).ToArray();
            Assert.That(geometry, Is.Not.Empty);
            var proxies = root.GetComponentsInChildren<BoxCollider>(true).Where(c => c.enabled && !c.isTrigger).ToList();
            var parts = plan.Descriptors.ToDictionary(p => p.StableId.Substring("home-yard-".Length), p => p.Bounds);
            foreach (var part in plan.Descriptors)
            {
                if (part.Kind == CityOpenAreaDecorationKind.YardSandpit)
                    audit.Check(site.GroundBounds.Contains(new Vector2(part.Bounds.min.x, part.Bounds.min.z)) &&
                        part.Bounds.max.x <= site.GroundBounds.xMax + .001f && part.Bounds.max.z <= site.GroundBounds.yMax + .001f,
                        part.StableId, part.Bounds.center, "sandpit extends outside reserved yard");
                int match = proxies.FindIndex(c => Vector3.Distance(c.bounds.center, part.Bounds.center) < .003f);
                bool small = part.Kind == CityOpenAreaDecorationKind.YardBottle ||
                             part.Kind == CityOpenAreaDecorationKind.YardChildToy;
                audit.Check((match < 0) == small, part.StableId, part.Bounds.center, small ? "small object blocks" : "missing solid");
                if (match < 0) continue;
                audit.Box(part.StableId, part.Bounds, proxies[match].bounds);
                proxies.RemoveAt(match);
            }
            foreach (var extra in proxies) audit.Check(false, extra.name, extra.bounds.center, "unowned solid");

            // Resolve each foot separately, including the four small wheels. A planted leg cannot
            // compensate for a lifted one and the seat itself must meet both supports.
            foreach (string id in new[] { "tree-trunk", "bench-leg-a", "bench-leg-b-repair", "bench-bottle",
                "carpet-frame-post-a", "carpet-frame-post-b", "sandpit-edge-a", "sandpit-edge-b",
                "sandpit-edge-c", "sandpit-edge-d", "dead-lamp-post", "bin-body" })
            {
                Bounds b = parts[id];
                var points = geometry.Where(p => Mathf.Abs(p.x - b.center.x) <= b.extents.x + .002f &&
                    Mathf.Abs(p.z - b.center.z) <= b.extents.z + .002f && p.y < b.min.y + .17f).ToArray();
                Foot(id, points);
                if (id.StartsWith("bench-leg", StringComparison.Ordinal))
                {
                    var head = geometry.Where(p => Mathf.Abs(p.x - b.center.x) <= b.extents.x + .002f &&
                        Mathf.Abs(p.z - b.center.z) <= b.extents.z + .002f && p.y < b.max.y + .04f).ToArray();
                    var seat = parts["bench-seat"];
                    float underside = geometry.Where(p => Mathf.Abs(p.x - seat.center.x) > .85f &&
                        Mathf.Abs(p.x - seat.center.x) < .93f && Mathf.Abs(p.z - seat.center.z) < .27f &&
                        Mathf.Abs(p.y - seat.center.y) < .07f).Min(p => p.y);
                    audit.Offset(id + " seat joint", b.center, head.Max(p => p.y) - underside, LocationIntegrity.Joint);
                }
            }
            var toy = parts["sandpit-toy"];
            for (int i = 0; i < 4; i++)
            {
                Vector3 wheel = toy.center + new Vector3((i & 1) == 0 ? -.085f : .085f, 0f, (i & 2) == 0 ? -.09f : .09f);
                Foot("toy wheel " + i, geometry.Where(p =>
                    Mathf.Abs(p.x - wheel.x) < .04f && Mathf.Abs(p.z - wheel.z) < .04f && p.y < toy.min.y + .04f).ToArray());
            }
            var surface = city.World.Root.GetComponent<CityGroundSurfaceSystem>();
            foreach (var id in new[] { "bench-seat", "bench-bottle", "sandpit-toy" })
            {
                Bounds b = parts[id];
                if (id == "sandpit-toy")
                    b = new Bounds(parts["sandpit-edge-a"].center + Vector3.forward * 1.01f, new Vector3(2.2f, 0f, 2.2f));
                for (int i = 0; i <= 6; i++)
                for (int j = 0; j <= 6; j++)
                {
                    Vector2 point = new Vector2(Mathf.Lerp(b.min.x, b.max.x, i / 6f), Mathf.Lerp(b.min.z, b.max.z, j / 6f));
                    audit.Check(!surface.CanGrowGrassAt(point), id, new Vector3(point.x, b.min.y, point.y), "grass can grow through model");
                }
            }
            var light = plan.YardSpotlight.Value;
            var mount = root.transform.Find("Home Yard Spotlight");
            var bracket = mount.GetComponentsInChildren<MeshFilter>().Single(f => f.name.StartsWith("Imported Spotlight Wall Mount"));
            float depth = PlacedVertices(bracket).Min(v => Vector3.Dot(v - mount.position, mount.forward));
            var back = mount.position + depth * mount.forward;
            audit.Offset("spotlight plate", back, Vector3.Distance(back,
                light.MountPosition - light.FacadeNormal * HomeYardSpotlightPlanner.MountProudOffset), LocationIntegrity.Joint);
            audit.Support("spotlight wall", back, mount.forward, c => !c.transform.IsChildOf(root.transform),
                LocationIntegrity.Proxy, .35f);
            Debug.Log($"INTEGRITY yard {site.GroundBounds}, ring {site.RingCenter:F3}, radius {site.RingRadius:F3}");

            void Foot(string id, Vector3[] points)
            {
                if (points.Length == 0)
                {
                    audit.Check(false, id, site.RingCenter, "no visible foot");
                    return;
                }
                // A sloping base can have a different low point in every quadrant.
                float x = (points.Min(p => p.x) + points.Max(p => p.x)) * .5f;
                float z = (points.Min(p => p.z) + points.Max(p => p.z)) * .5f;
                foreach (var corner in points.GroupBy(p => (p.x > x, p.z > z)))
                    audit.Support(id, corner.OrderBy(p => p.y).First(), Vector3.up, GroundSector);
            }
        }
    }
}
