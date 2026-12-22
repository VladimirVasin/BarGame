using NUnit.Framework;
using UnityEngine;

namespace BarPromenade.Tests.EditMode
{
    public sealed class CityFixedLightTests
    {
        [TestCase(0f)]
        [TestCase(18f)]
        [TestCase(90f)]
        [TestCase(165f)]
        public void Reach_ContainsEverySampledDirectionIncludingTheOuterRim(float angle)
        {
            const float range = 14f;
            Vector3 receiver = new Vector3(.2f, 1f, 10f);
            var planes = GeometryUtility.CalculateFrustumPlanes(
                Matrix4x4.Perspective(60f, 1f, .1f, 100f) * Matrix4x4.Scale(new Vector3(1, 1, -1)));
            for (int heading = 0; heading < 360; heading += 30)
            {
                var orientation = Quaternion.Euler(32f, heading, 17f);
                for (int azimuth = 0; azimuth < 360; azimuth += 15)
                {
                    float pitch = angle == 0f ? 155f : angle * .5f;
                    var ray = orientation * Quaternion.AngleAxis(azimuth, Vector3.forward) *
                        Quaternion.AngleAxis(pitch, Vector3.up) * Vector3.forward;
                    Vector3 anchor = receiver - ray * range;
                    var lamp = new CityFixedLight(anchor, orientation * Vector3.forward, range, angle);
                    Assert.That(lamp.Receivers.Contains(receiver), Is.True);
                    Assert.That(lamp.Receivers.Contains(anchor), Is.True);
                    Assert.That(lamp.Classify(planes), Is.EqualTo(CityFixedLight.Visibility.PotentialReceiver));
                }
            }
        }

        [Test]
        public void Wall_MustCoverTheEntireLitRegionToRejectAHiddenFixture()
        {
            var wall = new CityWallOcclusion.Panel(Vector3.forward * 5f, Vector3.forward, Vector3.right,
                5f, 2f, 2f, 1f);
            var anchor = Vector3.forward * 10f;
            var small = new CityFixedLight(anchor, Vector3.back, 1f, 65f);
            var reaching = new CityFixedLight(anchor, Vector3.back, 8f, 65f);
            var broad = new CityFixedLight(anchor, Vector3.up, 4f, 0f);
            Assert.That(wall.Contains(small.Receivers.center, small.Receivers.extents), Is.True);
            Assert.That(wall.Contains(reaching.Receivers.center, reaching.Receivers.extents), Is.False);
            Assert.That(wall.Contains(broad.Receivers.center, broad.Receivers.extents), Is.False);
        }

        [Test]
        public void Grid_IndexesTheWholeReachAndReusesStorageAcrossDistricts()
        {
            var grid = new CityLightGrid();
            Vector3 source = new Vector3(-18f, 0f, 8f);
            grid.Add(3, source, new Bounds(source, Vector3.one * 32f));
            grid.Add(5, source + Vector3.right, new Bounds(source, Vector3.one * 2f));
            grid.Add(10, Vector3.one * 90f, new Bounds(Vector3.one * 90f, Vector3.one));
            int[] ids = { 42, -1, -1, -1 };
            Assert.That(grid.Collect(new Vector3(0f, 0f, 8f), 3f, ids, 1), Is.EqualTo(3));
            Assert.That(ids, Is.EqualTo(new[] { 42, 3, 5, -1 }));
            grid.Clear();
            grid.Add(8, Vector3.zero, new Bounds(Vector3.zero, Vector3.one));
            Assert.That(grid.Collect(Vector3.zero, 1f, ids, 1), Is.EqualTo(2));
            Assert.That(ids[1], Is.EqualTo(8));
        }

        [Test]
        public void FixedSpot_KeepsOffscreenSourcesThatReachTheViewAndRestoresOnlyScheduledLights()
        {
            var host = new GameObject("City camera", typeof(Camera));
            var fixtures = new GameObject("Fixed fixtures", typeof(CityNightAtmosphere));
            try
            {
                var camera = host.GetComponent<Camera>();
                camera.aspect = 1f;
                camera.fieldOfView = 60f;
                CityRenderBudget.Install(camera);
                var budget = host.GetComponent<CityShadowBudget>();
                Light street = Spot(fixtures.transform, Vector3.left);
                Light outside = Spot(fixtures.transform, Vector3.right);
                Light timed = Spot(fixtures.transform, Vector3.right);
                Light beam = Spot(fixtures.transform, Vector3.right);
                NpcGlareSource.Bind(beam, fixtures.transform);
                timed.enabled = false;
                budget.Cache(new[] { street, outside, timed, beam }, host.scene, default);
                budget.Select(camera, 22f, 1, .016f);
                Assert.That(budget.FixedCount, Is.EqualTo(3));
                Assert.That(budget.LiveCount, Is.EqualTo(1));
                Assert.That(budget.FixedInView, Is.EqualTo(1));
                Assert.That(budget.FixedConeMisses, Is.EqualTo(1));
                Assert.That(street.enabled && beam.enabled, Is.True);
                Assert.That(outside.enabled, Is.False);
                budget.RestoreFixtures();
                Assert.That(outside.enabled, Is.True);
                Assert.That(timed.enabled, Is.False);
                Assert.That(outside.intensity, Is.EqualTo(3f));
                timed.enabled = true;
                beam.transform.SetPositionAndRotation(Vector3.forward * 2f, Quaternion.identity);
                budget.Select(camera, 22f, 2, .016f);
                Assert.That(budget.FixedConeMisses, Is.EqualTo(2), "The camera is still, the clock has advanced.");
                Assert.That(beam.enabled, Is.True);
                budget.Restore();
                Assert.That(timed.enabled, Is.True);
                camera.transform.LookAt(outside.transform.position);
                budget.Select(camera, 22f, 3, .016f);
                Assert.That(budget.FixedInView, Is.EqualTo(3));
                Assert.That(street.enabled && outside.enabled && timed.enabled, Is.True);
                budget.Restore();
            }
            finally
            {
                Object.DestroyImmediate(host);
                Object.DestroyImmediate(fixtures);
            }
        }

        [Test, Category("CityShaderStates")]
        public void StreetRadius_WithholdsOnlyUnreachableCookiesAndRestoresBeforeOtherViews()
        {
            var host = new GameObject("Street camera", typeof(Camera));
            var fixtures = new GameObject("Fixed fixtures", typeof(CityNightAtmosphere));
            var site = new GameObject("Site");
            try
            {
                var camera = host.GetComponent<Camera>();
                camera.aspect = 16f / 9f;
                camera.fieldOfView = 60f;
                camera.farClipPlane = 96f;
                CityRenderBudget.Install(camera);
                var budget = host.GetComponent<CityShadowBudget>();
                var corner = new Vector3(72f, 0f, 90f);
                var fixedSpot = Spot(fixtures.transform, -corner);
                var liveSpot = Spot(site.transform, -corner);
                var spill = Spot(site.transform, -corner);
                var timed = Spot(site.transform, -corner);
                var plain = Spot(site.transform, -corner);
                var lamps = new[] { fixedSpot, liveSpot, spill, timed, plain };
                foreach (var lamp in lamps)
                {
                    lamp.transform.position = corner;
                    if (lamp != plain) lamp.cookie = Texture2D.whiteTexture;
                }
                spill.range = 22f;
                timed.enabled = false;
                budget.Cache(lamps, host.scene, default);
                budget.Select(camera, 22f, 1, .016f);
                Assert.That(fixedSpot.enabled && liveSpot.enabled, Is.True, "No street depth pass.");
                var radial = CityStreetViewRange.Install(camera);
                budget.Select(camera, 22f, 2, .016f);
                Assert.That(budget.CookieCulled, Is.EqualTo(2));
                Assert.That(fixedSpot.enabled || liveSpot.enabled, Is.False);
                Assert.That(spill.enabled && plain.enabled, Is.True);
                budget.RestoreFixtures();
                Assert.That(fixedSpot.enabled && liveSpot.enabled, Is.True);
                Assert.That(timed.enabled, Is.False);
                Assert.That(liveSpot.cookie, Is.SameAs(Texture2D.whiteTexture));

                // Same eye and culling matrix. A live source can move into reach.
                liveSpot.transform.position = new Vector3(48f, 0f, 90f);
                budget.Select(camera, 22f, 3, .016f);
                Assert.That(budget.CookieCulled, Is.EqualTo(1));
                Assert.That(liveSpot.enabled, Is.True);
                radial.enabled = false;
                budget.Select(camera, 22f, 4, .016f);
                Assert.That(fixedSpot.enabled, Is.True);
                radial.enabled = true;
                budget.Select(camera, 22f, 5, .016f);
                Assert.That(fixedSpot.enabled, Is.False);
                // EditMode does not dispatch OnDisable on a runtime-only MonoBehaviour.
                const System.Reflection.BindingFlags lifecycle =
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                typeof(CityShadowBudget).GetMethod("OnDisable", lifecycle).Invoke(budget, null);
                Assert.That(fixedSpot.enabled, Is.True);
                Assert.That(budget.CookieCulled, Is.Zero);
                Assert.That(timed.enabled, Is.False);
            }
            finally
            {
                Object.DestroyImmediate(host);
                Object.DestroyImmediate(fixtures);
                Object.DestroyImmediate(site);
            }
        }

        private static Light Spot(Transform parent, Vector3 axis)
        {
            var lamp = new GameObject("Fixture").AddComponent<Light>();
            lamp.transform.SetParent(parent, false);
            lamp.transform.SetPositionAndRotation(new Vector3(12f, 0f, 10f), Quaternion.LookRotation(axis));
            lamp.type = LightType.Spot;
            lamp.range = 9f;
            lamp.spotAngle = 24f;
            lamp.intensity = 3f;
            return lamp;
        }
    }
}
