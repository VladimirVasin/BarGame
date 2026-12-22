using System.IO;
using System.Linq;
using System.Threading.Tasks;
using BarPromenade.Rendering;
using NUnit.Framework;
using Unity.Collections;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace BarPromenade.Tests.EditMode
{
    public sealed class CityGroundShadowTests
    {
        [Test]
        public void Archive_SplitsDepthByReachWithoutLosingSeamsOrColourSlots()
        {
            var owner = new GameObject("Terrain sector", typeof(MeshFilter), typeof(MeshRenderer));
            var source = new Mesh();
            try
            {
                // Four coatings covering the same boundary. A triangle may
                // cross the partition. Equal positions with different normal
                // bias must remain separate in the resulting shadow geometry.
                const int perSlot = 768;
                var vertices = new Vector3[4 * perSlot];
                var normals = new Vector3[vertices.Length];
                for (int i = 0; i < vertices.Length; i += 3)
                {
                    float side = i % 6 == 0 ? 1 : -1;
                    vertices[i] = new Vector3(12 * side, 0, 0);
                    vertices[i + 1] = new Vector3(-side, 0, 0);
                    vertices[i + 2] = new Vector3(12 * side, 0, side);
                    normals[i] = normals[i + 1] = normals[i + 2] = i < 2 * perSlot ? Vector3.up : Vector3.right;
                }
                source.vertices = vertices;
                source.normals = normals;
                source.subMeshCount = 4;
                for (int i = 0; i < 4; i++)
                    source.SetTriangles(Enumerable.Range(i * perSlot, perSlot).ToArray(), i);
                var renderer = owner.GetComponent<MeshRenderer>();
                owner.GetComponent<MeshFilter>().sharedMesh = source;
                renderer.sharedMaterials = Enumerable.Repeat(GroundSurfaceAppearance.SharedMaterial, 4).ToArray();
                using var buffer = new MemoryStream();
                using var writer = new BinaryWriter(buffer);
                CitySectorMesh.Write(writer, source);
                writer.Flush();
                buffer.Position = 0;
                using var reader = new BinaryReader(buffer);
                var record = CitySectorMesh.Read(reader, transient: true);
                var groups = record.PrepareGroundShadows();
                var restored = record.Create("Pooled ground test");
                try
                {
                    Assert.That(restored.vertexCount, Is.EqualTo(vertices.Length));
                    Assert.That(restored.GetIndexCount(0), Is.EqualTo(perSlot));
                    Assert.That(restored.GetIndexCount(3), Is.EqualTo(perSlot));
                    Assert.That(restored.vertices, Is.EqualTo(vertices));
                    Assert.That(restored.normals, Is.EqualTo(normals));
                }
                finally { Object.DestroyImmediate(restored); }
                Assert.That(groups, Has.Length.EqualTo(2));
                CityGroundShadow.Attach(renderer, renderer.sharedMaterials, groups);

                Assert.That(renderer.shadowCastingMode, Is.EqualTo(ShadowCastingMode.Off));
                Assert.That(owner.GetComponent<MeshFilter>().sharedMesh, Is.SameAs(source));
                Assert.That(renderer.sharedMaterials, Has.Length.EqualTo(4));
                var proxies = owner.GetComponentsInChildren<CityFixedShadowCaster>();
                Assert.That(proxies, Has.Length.EqualTo(2));
                foreach (var proxy in proxies)
                {
                    Assert.That(proxy.GetComponent<Collider>(), Is.Null);
                    Assert.That(proxy.GetComponent<MeshRenderer>().shadowCastingMode,
                        Is.EqualTo(ShadowCastingMode.ShadowsOnly));
                    var depth = proxy.GetComponent<MeshFilter>().sharedMesh;
                    Assert.That(depth.subMeshCount, Is.EqualTo(1));
                    Assert.That(depth.vertexCount, Is.EqualTo(6));
                    Assert.That(depth.GetIndexCount(0), Is.EqualTo(vertices.Length / 2));
                    Assert.That(depth.bounds.size.x, Is.EqualTo(13f).Within(.0001f));
                    using var view = MeshUtility.AcquireReadOnlyMeshData(depth);
                    using var bias = new NativeArray<Vector3>(6, Allocator.Temp);
                    view[0].GetNormals(bias);
                    Assert.That(bias.ToArray().Count(n => n == Vector3.up), Is.EqualTo(3));
                    Assert.That(bias.ToArray().Count(n => n == Vector3.right), Is.EqualTo(3));
                }
            }
            finally
            {
                Object.DestroyImmediate(owner);
                Object.DestroyImmediate(source);
            }
        }

        [Test]
        public void TerrainReadiness_OnlyStartsSelectedWorkAndJoinsItOnArrival()
        {
            int started = 0, placed = 0;
            var signal = new TaskCompletionSource<bool>();
            var pieces = Enumerable.Range(0, 80).Select(_ => new CityBankStreaming.TerrainPiece(
                () => { started++; return signal.Task; }, () => placed++)).ToArray();
            Assert.That(pieces.Any(piece => piece.Ready), Is.False);
            Assert.That(started, Is.Zero);
            var nearest = pieces[7];
            Assert.That(nearest.Start(), Is.SameAs(nearest.Start()));
            Assert.That(nearest.Ready, Is.False);
            signal.SetResult(true);
            Assert.That(pieces.Count(piece => piece.Ready), Is.EqualTo(1));
            nearest.Place();
            // Immediate physical arrival may construct a cold record inline.
            pieces[12].Place();
            Assert.That(placed, Is.EqualTo(2));
            Assert.That(started, Is.EqualTo(1));
        }

        [Test]
        public void FixedLamp_DepthIncludesTheWholeSpotBeforeReuse()
        {
            var offset = new Vector3(6f, 3f, 0f);
            Assert.That(offset.magnitude + 16.5f, Is.GreaterThan(22f));
            Assert.That(CityWindowShadowCache.SpotInside(offset, Vector3.down, 105f, 16.5f, 22f), Is.True);
            Assert.That(CityWindowShadowCache.SpotInside(offset, Vector3.right, 105f, 16.5f, 22f), Is.False);
            Assert.That(CityWindowShadowCache.SpotInside(offset, Vector3.down, 165f, 22f, 22f), Is.False);
            Assert.That(CityWindowShadowCache.SpotInside(Vector3.up * 24f, Vector3.down, 45f, 10f, 22f), Is.False);
        }

        [Test]
        public void FacadeSwap_InvalidatesOnlyOverlappingDepthAndRejectsExpiredHistory()
        {
            uint version = CityWindowShadowCache.Revision;
            CityWindowShadowCache.Invalidate(new Bounds(Vector3.right * 9f, Vector3.one * 2f));
            Assert.That(CityWindowShadowCache.Untouched(version, Vector3.zero, 8f), Is.False);
            Assert.That(CityWindowShadowCache.Untouched(version, Vector3.zero, 7f), Is.True);
            Assert.That(CityWindowShadowCache.Untouched(CityWindowShadowCache.Revision, Vector3.zero, 8f), Is.True);
            for (int i = 0; i < 64; i++)
                CityWindowShadowCache.Invalidate(new Bounds(Vector3.left * 50f, Vector3.one));
            Assert.That(CityWindowShadowCache.Untouched(version, Vector3.zero, 8f), Is.False);
        }
    }
}
