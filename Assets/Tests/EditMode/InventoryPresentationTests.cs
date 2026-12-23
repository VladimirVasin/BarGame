using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace BarPromenade.Tests.EditMode
{
    public sealed class InventoryPresentationTests
    {
        [TestCase(InventoryItemId.ApartmentKeys)]
        [TestCase(InventoryItemId.CombatPistol)]
        [TestCase(InventoryItemId.Lighter)]
        [TestCase(InventoryItemId.BeerCan)]
        [TestCase(InventoryItemId.WineBottle)]
        [TestCase(InventoryItemId.VodkaBottle)]
        [TestCase(InventoryItemId.ChickenEgg)]
        [TestCase(InventoryItemId.OpenStewCan)]
        [TestCase(InventoryItemId.ClosedStewCan)]
        [TestCase(InventoryItemId.InstantNoodles)]
        [TestCase(InventoryItemId.DayOldLoaf)]
        [TestCase(InventoryItemId.PotatoPirozhok)]
        [TestCase(InventoryItemId.Scarf)]
        [TestCase(InventoryItemId.FirewoodLog)]
        [TestCase(InventoryItemId.LodgeGroupPhotograph)]
        public void ItemIcon_HasVisiblePointFilteredPixels(
            InventoryItemId itemId)
        {
            Texture2D icon = InventoryIconLibrary.GetIcon(itemId);

            Assert.That(icon, Is.Not.Null);
            Assert.That(icon.width, Is.EqualTo(32));
            Assert.That(icon.height, Is.EqualTo(32));
            Assert.That(icon.filterMode, Is.EqualTo(FilterMode.Point));
            Color32[] pixels = icon.GetPixels32();
            bool hasVisiblePixel = false;
            for (int index = 0; index < pixels.Length; index++)
            {
                if (pixels[index].a > 0)
                {
                    hasVisiblePixel = true;
                    break;
                }
            }

            Assert.That(
                hasVisiblePixel,
                Is.True,
                $"{itemId} must have a visible icon silhouette.");
        }

        [Test]
        public void HeroPortrait_FramesOnlyTheHeadInTheStagePortrait()
        {
            GameSessionState.BeginNewGame();
            Texture2D portrait = Resources.Load<Texture2D>(
                InventoryIconLibrary.HeroPortraitResourcePath);

            Assert.That(portrait, Is.Not.Null);
            Assert.That(
                InventoryIconLibrary.GetHeroPortrait(),
                Is.SameAs(portrait));
            Assert.That(portrait.width, Is.EqualTo(192));
            Assert.That(portrait.height, Is.EqualTo(256));
            Assert.That(
                InventoryIconLibrary.HeroPortraitUv,
                Is.EqualTo(new Rect(0f, .125f, 1f, .75f)));
            Assert.That(portrait.filterMode, Is.EqualTo(FilterMode.Point));
            Assert.That(portrait.wrapMode, Is.EqualTo(TextureWrapMode.Clamp));

            string assetPath = AssetDatabase.GetAssetPath(portrait);
            Assert.That(
                assetPath,
                Is.EqualTo(
                    "Assets/Resources/Player/Corruption/Portrait1.png"));
            TextureImporter importer =
                AssetImporter.GetAtPath(assetPath) as TextureImporter;
            Assert.That(importer, Is.Not.Null);
            Assert.That(
                importer.textureType,
                Is.EqualTo(TextureImporterType.Default));
            Assert.That(importer.sRGBTexture, Is.True);
            Assert.That(
                importer.alphaSource,
                Is.EqualTo(TextureImporterAlphaSource.FromInput));
            Assert.That(importer.alphaIsTransparency, Is.True);
            Assert.That(importer.mipmapEnabled, Is.False);
            Assert.That(importer.npotScale, Is.EqualTo(TextureImporterNPOTScale.None));
            Assert.That(
                importer.textureCompression,
                Is.EqualTo(TextureImporterCompression.Uncompressed));
        }

        [TestCase(InventoryItemId.ApartmentKeys)]
        [TestCase(InventoryItemId.Lighter)]
        [TestCase(InventoryItemId.BeerCan)]
        [TestCase(InventoryItemId.WineBottle)]
        [TestCase(InventoryItemId.VodkaBottle)]
        [TestCase(InventoryItemId.ChickenEgg)]
        [TestCase(InventoryItemId.OpenStewCan)]
        [TestCase(InventoryItemId.ClosedStewCan)]
        [TestCase(InventoryItemId.InstantNoodles)]
        [TestCase(InventoryItemId.DayOldLoaf)]
        [TestCase(InventoryItemId.PotatoPirozhok)]
        [TestCase(InventoryItemId.Scarf)]
        [TestCase(InventoryItemId.FirewoodLog)]
        [TestCase(InventoryItemId.LodgeGroupPhotograph)]
        public void PreviewModel_HasFiniteGeometryAndNoColliders(
            InventoryItemId itemId)
        {
            GameObject owner = new GameObject(
                "Inventory Presentation Test Owner");
            try
            {
                Transform model =
                    InventoryItemModelFactory.BuildPreviewModel(
                        itemId,
                        owner.transform);
                Renderer[] renderers =
                    model.GetComponentsInChildren<Renderer>(true);

                Assert.That(model.parent, Is.EqualTo(owner.transform));
                Assert.That(renderers, Is.Not.Empty);
                Assert.That(
                    model.GetComponentsInChildren<Collider>(true),
                    Is.Empty);
                Bounds bounds = renderers[0].bounds;
                for (int index = 1; index < renderers.Length; index++)
                {
                    bounds.Encapsulate(renderers[index].bounds);
                }

                AssertPositiveFinite(bounds.size.x, "width");
                AssertPositiveFinite(bounds.size.y, "height");
                AssertPositiveFinite(bounds.size.z, "depth");
            }
            finally
            {
                Object.DestroyImmediate(owner);
            }
        }

        [Test]
        public void PreviewPose_CoversEveryCatalogueItem()
        {
            // Three screens hold an item up now - the inventory portrait, the
            // refrigerator shelf and a find on the floor. An item missing
            // from the table would not fail: it would quietly stand at
            // identity in one screen and correctly in another.
            foreach (InventoryItemDefinition item in
                InventoryItemCatalog.All)
            {
                Assert.That(
                    InventoryItemPreviewPoses.TryGet(
                        item.Id,
                        out InventoryItemPreviewPose pose),
                    Is.True,
                    $"{item.Id} has no authored held pose.");
                Assert.That(
                    Quaternion.Dot(pose.BaseRotation, pose.BaseRotation),
                    Is.EqualTo(1f).Within(0.0001f));
                Assert.That(pose.InspectionScale, Is.InRange(0.5f, 3f));
            }

            Assert.That(
                InventoryItemPreviewPoses.All,
                Has.Count.EqualTo(InventoryItemCatalog.All.Count));
            Assert.That(
                () => InventoryItemPreviewPoses.Get(InventoryItemId.None),
                Throws.TypeOf<System.ArgumentOutOfRangeException>());
        }

        [Test]
        public void PreviewModel_RejectsMissingItem()
        {
            GameObject owner = new GameObject(
                "Invalid Inventory Presentation Test Owner");
            try
            {
                Assert.That(
                    () => InventoryItemModelFactory.BuildPreviewModel(
                        InventoryItemId.None,
                        owner.transform),
                    Throws.TypeOf<System.ArgumentOutOfRangeException>());
            }
            finally
            {
                Object.DestroyImmediate(owner);
            }
        }

        private static void AssertPositiveFinite(
            float value,
            string dimension)
        {
            Assert.That(value, Is.GreaterThan(0f), dimension);
            Assert.That(float.IsNaN(value), Is.False, dimension);
            Assert.That(float.IsInfinity(value), Is.False, dimension);
        }
    }
}
