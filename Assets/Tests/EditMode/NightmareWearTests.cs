using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace BarPromenade.Tests
{
    public sealed class NightmareWearTests
    {
        [Test]
        public void DreamUsesPairedMapsAndKeepsTheVillageAndClockIntact()
        {
            var root = new GameObject("Dream finish contract");
            try
            {
                var wear = new NightmareWear();
                var props = new MaterialPropertyBlock();
                var model = Object.Instantiate(Resources.Load<GameObject>("Home/OpeningNightmare3D"), root.transform);
                var sheets = new HashSet<string>();
                foreach (var part in model.GetComponentsInChildren<MeshRenderer>())
                {
                    var finish = part.name.Split('_')[1];
                    wear.Surface(part, finish);
                    part.GetPropertyBlock(props);
                    if (finish == "Glass")
                    {
                        Assert.That(part.sharedMaterial, Is.SameAs(CityNightResources.EmissiveMaterial));
                        continue;
                    }
                    if (finish is "Liquor" or "Wet" or "Ivory" or "Pitch" or "Hollow" or "Shadow"
                        or "Skin" or "Needles" or "ClockIron" || part.name == "GableClock_Oxide") continue;
                    var albedo = props.GetTexture("_BaseMap");
                    var response = props.GetTexture("_SceneMaterialResponse");
                    string key = albedo.name.Replace("Albedo", "");
                    Assert.That(part.sharedMaterial, Is.SameAs(VillageSurfaceAppearance.SharedMaterial));
                    Assert.That(albedo, Is.SameAs(Resources.Load<Texture2D>("Home/Nightmare/" + key + "Albedo")), part.name);
                    Assert.That(response.name, Is.EqualTo(key + "Response"));
                    Assert.That(response.width, Is.EqualTo(albedo.width));
                    Assert.That(response.mipmapCount, Is.GreaterThan(1));
                    Assert.That(response.isDataSRGB, Is.False);
                    sheets.Add(key);
                    if (part.name is "Rail_Bare" or "Lever_Bare")
                    {
                        Assert.That(key, Is.EqualTo("Grip"));
                        var uv = props.GetVector("_BaseMap_ST");
                        float x = part.name == "Rail_Bare" ? 1.14f : .08f;
                        Assert.That(x * uv.x + uv.z, Is.EqualTo(.5f).Within(.0001f));
                    }
                }
                Assert.That(sheets, Is.EquivalentTo(new[] { "Iron", "Grip", "Wood", "Upright", "Enamel",
                    "Rock", "Crust", "Render", "Wax", "Felt" }));

                var houses = VillageExpansionAssetProvider.LoadOrThrow();
                var original = houses.Create("WornHouseA", "Village", root.transform, Vector3.zero, Quaternion.identity,
                    includeCollision: false);
                // A clone omits the provider's per-renderer property blocks.
                var dream = houses.Create("WornHouseA", "Dream", root.transform, Vector3.zero, Quaternion.identity,
                    includeCollision: false);
                wear.DressBuilding(dream, 1);
                Texture Wall(GameObject house)
                {
                    house.transform.Find("TimberWalls").GetComponent<MeshRenderer>().GetPropertyBlock(props);
                    return props.GetTexture("_BaseMap");
                }
                Assert.That(Wall(original).name, Is.EqualTo("AbandonedWoodAlbedo"));
                Assert.That(Wall(dream).name, Is.EqualTo("UprightAlbedo"));
            }
            finally { Object.DestroyImmediate(root); }
        }
    }
}
