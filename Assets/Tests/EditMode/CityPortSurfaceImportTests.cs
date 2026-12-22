using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace BarPromenade.Tests.EditMode
{
    public sealed class CityPortSurfaceImportTests
    {
        [Test]
        public void TerraceSteel_SharesMapsAndKeepsIndependentHighlightAndReflectionOwnership()
        {
            var root = new GameObject("Terrace steel finishes");
            try
            {
                MeshRenderer Add(string name, string role = "SteelDark")
                {
                    var part = new GameObject(name).AddComponent<MeshRenderer>();
                    part.transform.SetParent(root.transform, false);
                    part.sharedMaterial = CityPortAssetProvider.GetSurfaceMaterial(role);
                    return part;
                }

                var rail = Add("TerraceRail__SteelDark");
                var flight = Add("TerraceFlight__SteelDark");
                var steel = Add("Frame__Steel", "Steel");
                var tinted = Add("Private__SteelDark");
                var block = new MaterialPropertyBlock();
                block.SetColor("_BaseColor", Color.red);
                tinted.SetPropertyBlock(block);
                Material source = rail.sharedMaterial;
                Assert.That(CitySurfaceLibrary.ApplyHierarchy(root.transform), Is.EqualTo(4));
                Assert.That(CitySurfaceLibrary.ApplyHierarchy(root.transform), Is.Zero);
                Material finish = rail.sharedMaterial;
                Assert.That(finish, Is.SameAs(flight.sharedMaterial));
                Assert.That(finish, Is.Not.SameAs(steel.sharedMaterial));
                Assert.That(finish, Is.Not.SameAs(source));
                Assert.That(finish.GetColor("_BaseColor"), Is.EqualTo(source.GetColor("_BaseColor")));
                Assert.That(finish.GetTexture("_BaseMap"), Is.SameAs(Resources.Load<Texture2D>("City/Surfaces/PortPaintedSteelAlbedo")));
                Assert.That(finish.GetTexture("_SceneMaterialResponse"), Is.SameAs(Resources.Load<Texture2D>("City/Surfaces/PortPaintedSteelResponse")));
                Assert.That(finish.GetFloat("_SceneResponseStrength"), Is.EqualTo(1f));
                Assert.That(finish.GetFloat("_SceneNormalStrength"), Is.EqualTo(.65f));

                using var metal = new CityMetalAppearance();
                metal.InitializeExterior(root.transform);
                float original = finish.GetFloat("_ClearCoatSmoothness");
                void Reflect(Renderer part, bool active) =>
                    CityReflectionController.SetSurfaceReflection(part, -1, original, active, block);
                Reflect(rail, true);
                Assert.That(flight.sharedMaterial, Is.SameAs(finish));
                metal.Prepare(true);
                var reflected = rail.sharedMaterial;
                Assert.That(reflected.GetFloat("_ClearCoatMask"), Is.EqualTo(.14f));
                Assert.That(reflected.GetFloat("_ClearCoatSmoothness"), Is.EqualTo(-.21f));
                Assert.That(flight.sharedMaterial.GetFloat("_ClearCoatSmoothness"), Is.EqualTo(.21f));
                Reflect(flight, true);
                Assert.That(flight.sharedMaterial, Is.SameAs(reflected));
                Assert.That(rail.HasPropertyBlock() || flight.HasPropertyBlock(), Is.False);
                Reflect(rail, false);
                metal.Restore();
                Assert.That(rail.sharedMaterial, Is.SameAs(finish));
                Assert.That(flight.sharedMaterial.GetFloat("_ClearCoatSmoothness"), Is.LessThan(0f));
                Reflect(flight, false);
                Assert.That(flight.sharedMaterial, Is.SameAs(finish));
                Assert.That(rail.HasPropertyBlock() || flight.HasPropertyBlock(), Is.False);
                tinted.GetPropertyBlock(block);
                Assert.That(block.GetColor("_BaseColor"), Is.EqualTo(Color.red));
                Assert.That(block.GetTexture("_BaseMap"), Is.SameAs(finish.GetTexture("_BaseMap")));
            }
            finally { Object.DestroyImmediate(root); }
        }

        [TestCase("PortConcreteAlbedo.png", true)]
        [TestCase("PortTimberAlbedo.png", true)]
        [TestCase("PortWarehousePlasterAlbedo.png", true)]
        [TestCase("PortPaintedSteelAlbedo.png", false)]
        public void Surface_UsesSelectedWindowsFormatWithoutChangingSampling(
            string filename, bool compressed)
        {
            string path = "Assets/Resources/City/Port/Textures/" + filename;
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            Texture2D texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            Assert.That(importer, Is.Not.Null, path);
            Assert.That(texture, Is.Not.Null, path);
            Assert.That(texture.width, Is.EqualTo(512), path);
            Assert.That(texture.height, Is.EqualTo(512), path);
            Assert.That(texture.mipmapCount, Is.EqualTo(10), path);
            Assert.That(importer.sRGBTexture, Is.True, path);
            Assert.That(importer.mipmapEnabled, Is.True, path);
            Assert.That(importer.isReadable, Is.False, path);
            Assert.That(importer.filterMode, Is.EqualTo(FilterMode.Bilinear), path);
            Assert.That(importer.wrapMode, Is.EqualTo(TextureWrapMode.Repeat), path);
            Assert.That(importer.anisoLevel, Is.EqualTo(4), path);

            TextureImporterPlatformSettings standalone =
                importer.GetPlatformTextureSettings("Standalone");
            if (compressed)
            {
                Assert.That(standalone.overridden, Is.True, path);
                Assert.That(standalone.maxTextureSize, Is.EqualTo(512), path);
                Assert.That(standalone.format, Is.EqualTo(TextureImporterFormat.BC7), path);
                Assert.That(standalone.textureCompression,
                    Is.EqualTo(TextureImporterCompression.CompressedHQ), path);
                Assert.That(standalone.compressionQuality, Is.EqualTo(100), path);
                Assert.That(standalone.crunchedCompression, Is.False, path);
                // Check Unity's imported resource, not only its requested policy.
                Assert.That(texture.format, Is.EqualTo(TextureFormat.BC7), path);
            }
            else
            {
                Assert.That(standalone.overridden, Is.False, path);
                Assert.That(importer.textureCompression,
                    Is.EqualTo(TextureImporterCompression.Uncompressed), path);
                Assert.That(texture.format, Is.Not.EqualTo(TextureFormat.BC7), path);
            }
        }
    }
}
