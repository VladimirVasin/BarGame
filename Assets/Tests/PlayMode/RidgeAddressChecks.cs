using NUnit.Framework;
using UnityEngine;

namespace BarPromenade.Tests.PlayMode
{
    internal static class RidgeAddressChecks
    {
        internal static void Verify(CityGameRoot city)
        {
            Transform ridge = city.World.RidgeRoot.transform;
            Transform sites = ridge.Find(RidgeAddressDetails.SiteRoot);
            Assert.That(sites, Is.Not.Null);
            Assert.That(sites.GetComponentsInChildren<Collider>(true), Is.Empty,
                "Applied facade and paving finishes must preserve the surveyed routes.");
            foreach (var piece in sites.GetComponentsInChildren<MeshRenderer>(true))
                Assert.That(piece.sharedMaterial, Is.Not.Null, piece.name);

            var home = city.Layout.SummitHome;
            Bounds grille = RendererAt(sites, "DoorGrate__SteelDark").bounds;
            Assert.That(grille.size.x, Is.EqualTo(1.058f).Within(.01f), "FBX to world metres");
            Assert.That(grille.max.y, Is.EqualTo(home.ThresholdWorld.y + .012f).Within(.003f));
            Assert.That(grille.center.z, Is.EqualTo(home.ThresholdWorld.z + .581f).Within(.003f));
            Assert.That(RendererAt(sites, "MotelTextiles__Fabric").bounds.size.y, Is.InRange(7.2f, 7.32f));
            Assert.That(RendererAt(sites, "GarageRepairs__SteelDark").bounds.max.y,
                Is.LessThan(RidgeGaragePlan.ForLayout(city.Layout).Origin.y + RidgeGaragePlan.RoofHeight));
            Assert.That(RendererAt(sites, "RockShelf__Rock").bounds.size.y, Is.GreaterThan(.5f));
            Assert.That(RendererAt(sites, "FeedingBoards__Timber").bounds.max.y,
                Is.EqualTo(CityPigeonLoftPlan.ForLayout(city.Layout).Origin.y + 2.011f).Within(.005f));
            Assert.That(RendererAt(ridge, "Ridge courtyard basketball/Net/CourtTwine__Tare").bounds.size.y,
                Is.InRange(.36f, .4f));

            int roofs = 0, galleries = 0;
            // Streamed bank geometry can already be in its own scene.
            foreach (var model in Object.FindObjectsByType<CityBuildingAssetRegistry>(FindObjectsInactive.Include))
            {
                Transform building = model.transform.parent;
                if (!building) continue;
                if (!building.Find("VentStacks__Roof") && !building.Find("LouvreHood__Roof")) continue;
                roofs++;
                Assert.That(building.Find("PlinthVent__SteelDark") || building.Find("PatchedVent__SteelDark"), Is.True);
                if (building.Find("ReedBlind__Timber")) galleries++;
            }
            Assert.That(roofs, Is.GreaterThanOrEqualTo(CityHillsideNeighborhoodPlan.ForLayout(city.Layout).Buildings.Count));
            Assert.That(galleries, Is.Positive);

            static MeshRenderer RendererAt(Transform parent, string path)
            {
                Transform node = parent.Find(path);
                Assert.That(node, Is.Not.Null, path);
                return node.GetComponent<MeshRenderer>();
            }
        }
    }
}
