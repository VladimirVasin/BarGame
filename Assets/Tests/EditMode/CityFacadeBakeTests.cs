using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace BarPromenade.Tests.EditMode
{
    public sealed class CityFacadeBakeTests
    {
        [Test]
        public void Window_TransfersOneWashAndReleasesItsRowWhenDistrictLeaves()
        {
            var owner = new GameObject("Facade lighting", typeof(CityBuildingAssetRegistry), typeof(Light));
            var registry = owner.GetComponent<CityBuildingAssetRegistry>();
            var source = owner.GetComponent<Light>();
            source.type = LightType.Spot;
            source.range = CityWindowLighting.MaximumFacadeRange;
            source.spotAngle = 160f;
            source.innerSpotAngle = 110f;
            source.intensity = .32f;
            try
            {
                int row = CityFacadeBake.Index(registry);
                Assert.That(row, Is.Positive);
                var pane = CityFacadeBake.Bind(registry, source, Vector3.right, Vector3.forward);
                pane.Present(true);
                Assert.That(source.enabled, Is.True);
                Assert.That(pane.Baked, Is.False);
                CityFacadeBake.SetMerged(row, true);
                CityFacadeBake.Flush();
                Assert.That(source.enabled, Is.False);
                Assert.That(pane.Baked, Is.True);
                var frames = (Texture2D)Shader.GetGlobalTexture("_CityPaneFrames");
                Assert.That(frames.GetPixel(0, row).a, Is.EqualTo(.32f).Within(.001f));
                pane.Present(false);
                Assert.That(frames.GetPixel(0, row).a, Is.Zero);
                Assert.That(source.enabled, Is.False);
                Assert.That(pane.Baked, Is.False);
                pane.Present(true);
                CityFacadeBake.SetMerged(row, false);
                Assert.That(source.enabled, Is.True);
                Assert.That(pane.Baked, Is.False);
                CityFacadeBake.Release(registry);
                Assert.That(frames.GetPixel(0, row), Is.EqualTo(Color.clear));
                Assert.That(CityFacadeBake.ActiveCount, Is.Zero);
                Assert.That(CityFacadeBake.Index(registry), Is.EqualTo(row));
            }
            finally
            {
                CityFacadeBake.Reset();
                Object.DestroyImmediate(owner);
            }
        }

        [Test]
        public void PlayerAssets_HaveReadableRidgeCollisionAndValidFacadePasses()
        {
            var model = Resources.Load<GameObject>(RidgeAddressDetails.ResourcePath);
            var wing = model.GetComponentsInChildren<MeshFilter>(true).First(item => item.name.StartsWith("ScreeWing__"));
            Assert.That(wing.sharedMesh.isReadable, Is.True);
            var shader = Resources.Load<Shader>("Shaders/CityFacadeArray");
            Assert.That(shader, Is.Not.Null);
            Assert.That(UnityEditor.ShaderUtil.ShaderHasError(shader), Is.False);
            var material = new Material(shader);
            try
            {
                foreach (string pass in new[] { "ForwardLit", "ShadowCaster", "DepthOnly", "DepthNormals", "MotionVectors" })
                    Assert.That(material.FindPass(pass), Is.GreaterThanOrEqualTo(0), pass);
            }
            finally { Object.DestroyImmediate(material); }
        }
    }
}
