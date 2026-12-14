using System;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BarPromenade.Tests.EditMode
{
    public sealed class CityWalkerLoadTests
    {
        [Test]
        public void ResidentLoadsStayPortableAndAmbientErrandsFollowTheHour()
        {
            for (int id = 0; id < CityResidentLifeRules.ResidentCount; ++id)
            {
                uint seed = CityWalkerErrands.Seed(614u, id);
                Assert.That(CityWalkerErrands.Resident(seed) is CityWalkerLoad.None or
                    CityWalkerLoad.Umbrella or CityWalkerLoad.Market or CityWalkerLoad.Work, Is.True);
                Assert.That(CityWalkerErrands.Resident(CityWalkerErrands.Seed(614u, id)),
                    Is.EqualTo(CityWalkerErrands.Resident(seed)));
            }
            Assert.That(CityWalkerErrands.Ambient(6, 360), Is.EqualTo(CityWalkerLoad.Work));
            Assert.That(CityWalkerErrands.Ambient(6, 720), Is.EqualTo(CityWalkerLoad.Paper));
            Assert.That(CityWalkerErrands.Ambient(6, 1040), Is.EqualTo(CityWalkerLoad.Market));
            Assert.That(CityWalkerErrands.Ambient(6, 1350), Is.EqualTo(CityWalkerLoad.Case));
        }

        [Test]
        public void ImportedLoadsKeepMetricRimsFloorContactsAndSharedFinishes()
        {
            var anchor = new GameObject("Street load test");
            try
            {
                foreach (CityWalkerLoad kind in Enum.GetValues(typeof(CityWalkerLoad)))
                {
                    if (kind == CityWalkerLoad.None) continue;
                    var item = new CityWalkerLoadModels(anchor.transform, kind, 38);
                    var renderers = item.Root.GetComponentsInChildren<MeshRenderer>();
                    Assert.That(renderers.Length, Is.GreaterThanOrEqualTo(2));
                    Assert.That(renderers.All(r => r.sharedMaterial != null), Is.True);
                    Assert.That(item.Root.GetComponentsInChildren<Collider>(), Is.Empty);
                    Bounds bounds = renderers[0].bounds;
                    foreach (var part in renderers) bounds.Encapsulate(part.bounds);
                    Assert.That(bounds.size.magnitude, Is.InRange(.30f, 2f), kind.ToString());
                    if (kind == CityWalkerLoad.Umbrella)
                    {
                        Assert.That(item.Canopy.position.y, Is.EqualTo(.77f).Within(.001f));
                        Assert.That(bounds.size.x, Is.EqualTo(.968f).Within(.016f));
                    }
                    if (kind == CityWalkerLoad.Board)
                        Assert.That(bounds.size.z, Is.EqualTo(1.28f).Within(.01f));
                    if (kind is CityWalkerLoad.Cycle or CityWalkerLoad.Cart)
                    {
                        Assert.That(bounds.min.y, Is.EqualTo(0f).Within(.005f));
                        item.Roll(.73f);
                        Assert.That(renderers.Min(r => r.bounds.min.y), Is.GreaterThan(-.15f));
                    }
                }
            }
            finally { Object.DestroyImmediate(anchor); }
        }
    }
}
