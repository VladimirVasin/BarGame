using BarPromenade.Rendering;
using NUnit.Framework;
using UnityEngine;

namespace BarPromenade.Tests.EditMode
{
    public sealed class CityStaticLightingTests
    {
        [Test]
        public void FixtureDepth_ExpiresLocallyAcrossSectorEdgesAndAfterRelocation()
        {
            var owner = new GameObject("Fixed mast", typeof(Light));
            try
            {
                var light = owner.GetComponent<Light>();
                Vector3 position = new(-21f, 4f, -2f);
                owner.transform.position = position;
                light.range = 9f;
                var source = new CityWindowShadowCache.FixedSource(light, CityWindowShadowCache.Fixture.Street);
                ulong initial = source.Stamp(position, 9f);
                Vector3 other = new(125f, 4f, 30f);
                CityShadowFootprint.Invalidate(new Bounds(other, Vector3.one * 8f));
                Assert.That(source.Stamp(position, 9f), Is.EqualTo(initial));
                ulong relocated = source.Stamp(other, 9f);
                // A wall touches the eastern rim at x = -12, on a cell edge.
                CityShadowFootprint.Invalidate(new Bounds(new Vector3(-11f, 0f, -2f), Vector3.one * 2f));
                Assert.That(source.Stamp(position, 9f), Is.GreaterThan(initial));
                Assert.That(source.Stamp(other, 9f), Is.EqualTo(relocated));
                CityShadowFootprint.Invalidate(new Bounds(other, Vector3.one));
                Assert.That(source.Stamp(other, 9f), Is.GreaterThan(relocated));
                ulong local = source.Stamp(position, 9f);
                CityShadowFootprint.Invalidate(new Bounds(other, Vector3.one * 500f));
                Assert.That(source.Stamp(position, 9f), Is.GreaterThan(local));
            }
            finally { Object.DestroyImmediate(owner); }
        }

        [Test]
        public void ClippedDepth_RequiresIdenticalViewZoomAndShadowDistance()
        {
            var eye = new Vector3(8f, 1.7f, 2f);
            var projection = Matrix4x4.Perspective(60f, 1.6f, .1f, 150f);
            var view = new CityWindowShadowCache.ShadowView(projection, eye, 22f);
            Assert.That(view.Matches(new CityWindowShadowCache.ShadowView(projection, eye, 22f)), Is.True);
            Assert.That(view.Matches(new CityWindowShadowCache.ShadowView(projection, eye + Vector3.right * .001f, 22f)), Is.False);
            Assert.That(view.Matches(new CityWindowShadowCache.ShadowView(projection, eye, 21f)), Is.False);
            projection.m00 *= 2f;
            Assert.That(view.Matches(new CityWindowShadowCache.ShadowView(projection, eye, 22f)), Is.False);
        }

        [Test]
        public void LightSupport_PacksFixedConeAndSkipsOnlyTrailingEmptySlots()
        {
            var owner = new GameObject("Street shaft", typeof(Light));
            try
            {
                var light = owner.GetComponent<Light>();
                light.type = LightType.Spot;
                light.range = 8f;
                light.spotAngle = 90f;
                light.innerSpotAngle = 45f;
                var shape = new SceneLocalLightSource.Shape(light);
                Assert.That(shape.Position.w, Is.EqualTo(1f / 64f));
                Assert.That(shape.Direction.w, Is.EqualTo(Mathf.Cos(45f * Mathf.Deg2Rad)).Within(1e-6f));
                Assert.That(shape.ConeScale, Is.EqualTo(1f / (Mathf.Cos(22.5f * Mathf.Deg2Rad) - shape.Direction.w)).Within(1e-5f));
                var planes = new Vector4[SceneLocalLightSource.MaximumClipPlanes];
                var blockers = new Bounds[SceneLocalLightSource.MaximumBlockers];
                var source = new SceneLocalLightSource(light, default, Vector4.zero, 1f, false, planes, blockers, shape);
                source.GetSupportCounts(out int clips, out int solids, out bool perPixel);
                Assert.That((clips, solids, perPixel), Is.EqualTo((0, 0, true)));
                planes[1] = new Vector4(1, 0, 0, -1);
                blockers[2] = new Bounds(Vector3.zero, Vector3.one);
                source.GetSupportCounts(out clips, out solids, out perPixel);
                Assert.That((clips, solids, perPixel), Is.EqualTo((2, 3, true)));
                var moving = new SceneLocalLightSource(light, default, Vector4.zero);
                moving.GetSupportCounts(out clips, out solids, out perPixel);
                Assert.That((clips, solids, perPixel), Is.EqualTo((0, 0, false)));
                Assert.That(moving.FixedShape.Prepared, Is.False);
            }
            finally { Object.DestroyImmediate(owner); }
        }
    }
}
