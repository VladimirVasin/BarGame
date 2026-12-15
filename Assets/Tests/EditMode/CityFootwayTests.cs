using NUnit.Framework;
using UnityEngine;

namespace BarPromenade.Tests.EditMode
{
    public sealed class CityFootwayTests
    {
        [Test]
        public void City_PublicFootwaysAndTurns()
        {
            int seed = GameSessionState.DefaultCitySeed;
            var layout = CityLayoutGenerator.Generate(CityBlueprintCatalog.Default, CityGenerationSettings.Default, seed);
            var graph = CityPedestrianPlanner.Create(layout, seed);
            var plan = new CityAmbientWalkPlan(graph, layout, CityDistrictBusPlanner.Create(layout));
            var publicWays = new CityFootwaySurvey(graph, i => CityAmbientWalkPlan.IsPublic(graph.Links[i]));
            var ambient = new CityFootwaySurvey(graph, i => plan.Allows(i, false, CityWalkerLoad.None));
            Debug.Log("Footways public " + publicWays);
            Debug.Log("Footways ambient " + ambient);
            Assert.That(ambient.Metres.Count, Is.EqualTo(1));
            Assert.That(ambient.Total, Is.EqualTo(publicWays.Total).Within(.1f));
            Assert.That(ambient.ByKind[(int)CityPedestrianLinkKind.Sidewalk], Is.GreaterThan(13000));
            for (int i = 0; i < graph.Links.Count; i++)
            {
                var link = graph.Links[i];
                if (link.IsPrivateEntrance) Assert.That(plan.Length(i), Is.Zero, link.Id);
                if (plan.Crossing(i)) Assert.That(plan.AllowsChild(i), Is.False, link.Id);
                if (plan.IsStair(i))
                {
                    Assert.That(plan.Allows(i, false, CityWalkerLoad.Cart), Is.False, link.Id);
                    Assert.That(plan.Allows(i, false, CityWalkerLoad.Cycle), Is.False, link.Id);
                }
                if (link.Kind == CityPedestrianLinkKind.Turn)
                    Assert.That(plan.Length(i), Is.Positive, link.Id);
            }
        }
    }
}
