#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace BarPromenade.Tests.PlayMode
{
    public sealed partial class CityTerracePilotPlayModeTests
    {
        [UnityTest]
        public IEnumerator LiveCity_FootwaysAcrossTheBank()
        {
            yield return LoadProductionCity();
            var graph = city.PedestrianPlan;
            var walks = city.AmbientPedestrians.WalkPlan;
            var pavement = CityPedestrianPlanner.CreateWalkableArea(graph);
            var support = CityStreetSupportPlan.ForLayout(city.Layout);
            var movement = new CityAmbientWalking(walks, pavement, support,
                new CityPedestrianVehicleTraffic(), city.PlayerWalkableArea);
            var survey = new CityFootwaySurvey(graph, i => walks.Allows(i, false, CityWalkerLoad.None));
            Debug.Log("Footways ambient " + survey);
            Debug.Log("Footways ends " + string.Join(", ", survey.Ends.Select(n => graph.Nodes[n].Id)));
            var corner = new Vector3(175.1f, 9.3f, -53.4f);
            city.EnsureDistrictAt(corner);
            Physics.SyncTransforms();
            var issues = survey.Check(walks, pavement, support, true);
            Debug.Log($"Footway probes {issues.Count} candidates " + string.Join(", ", issues.Take(24)
                .Select(p => $"{p.Reason} {walks.LinkId(p.Link)} {p.Position:F2}")));
            int west = Index("sidewalk:12:4:13:4:side:-1:0");
            int south = Index("sidewalk:13:3:13:4:side:1:0:court:a");
            WalkTurn(west, south);
            WalkTurn(south, west);
            var journey = new CityFootwayTrip(graph.Nodes.Count);
            int junction = graph.Links[west].SecondNodeIndex;
            Assert.That(movement.Router.Find(journey, junction, west, false, CityWalkerLoad.None, 1u), Is.True);
            Assert.That(journey.Distance, Is.GreaterThan(150f), "Long walks must leave the block.");
            Debug.Log($"Footways long journey {journey.Distance:F1} m");
            for (int i = 0; i < graph.Links.Count; i++)
            {
                if (walks.Crossing(i)) Assert.That(walks.AllowsChild(i), Is.False, walks.LinkId(i));
                if (walks.IsStair(i)) Assert.That(walks.Allows(i, false, CityWalkerLoad.Cart), Is.False, walks.LinkId(i));
                if (graph.Links[i].IsPrivateEntrance) Assert.That(walks.Length(i), Is.Zero);
                if (survey.Component[i] >= 0 && survey.Component[i] != survey.Largest)
                    Debug.Log("Footways detached " + walks.LinkId(i));
            }
            Assert.That(survey.Metres.Count, Is.EqualTo(1), survey.ToString());

            int Index(string id) => Enumerable.Range(0, graph.Links.Count).Single(i => walks.LinkId(i) == id);

            void WalkTurn(int start, int finish)
            {
                var trip = new CityFootwayTrip(graph.Nodes.Count);
                trip.Reset(city.Player.GameObject.transform);
                Assert.That(movement.Router.Find(trip, graph.Links[start].SecondNodeIndex, start, false,
                    CityWalkerLoad.None, 42, graph.Links[finish].FirstNodeIndex), Is.True);
                float along = walks.Length(start) - 2.5f;
                Vector3 feet = walks.Sample(start, along, out _);
                var route = new CityAmbientWalking.Route(start, 1, along) { Trip = trip };
                var none = System.Array.Empty<CityAmbientWalking.Contact>();
                for (int frame = 0; frame < 500; frame++)
                {
                    Vector3 previous = feet;
                    movement.Advance(ref route, 21, previous, .82f, .05f, none, 0, out feet, out _);
                    Assert.That(Vector3.ProjectOnPlane(previous - feet, Vector3.up).magnitude, Is.LessThan(.06f));
                    Assert.That(feet.y, Is.InRange(8.9f, 9.8f));
                    if (route.Link == finish && route.Along < walks.Length(finish) - 2f) return;
                }
                Assert.Fail($"02-03 {walks.LinkId(start)} stopped at {feet:F3} on {walks.LinkId(route.Link)}");
            }
        }

        [Test]
        public void Footways_RejoinDisconnectedPavingOnlyAcrossSupportedGround()
        {
            var origin = new Vector3(5000f, 50f, 5000f);
            CityPedestrianNode Node(string id, float x) => new(id, origin + Vector3.right * x, false);
            var strip = new Rect(origin.x - 7f, origin.z - 2f, 16f, 4f);
            var graph = new CityPedestrianPlan(1, 2, 3u, .35f,
                new[] { Node("a", -6), Node("b", 0), Node("c", 1), Node("d", 7) },
                new[] { new CityPedestrianLink("approach", 0, 1, CityPedestrianLinkKind.Sidewalk),
                    new CityPedestrianLink("onward", 2, 3, CityPedestrianLinkKind.Sidewalk) },
                System.Array.Empty<CityPedestrianSpawnAnchor>(), new[] { strip });
            var walks = new CityAmbientWalkPlan(graph);
            var open = new RoadWalkableArea(new[] { strip });
            var gap = new RoadWalkableArea(new[] { strip });
            gap.Exclude(new Rect(origin.x + .4f, origin.z - 2f, .2f, 4f));
            Assert.That(Walk(open), Is.EqualTo(1), "Rejoin across a missing link.");
            Assert.That(Walk(gap), Is.EqualTo(0), "No connection over a void.");

            int Walk(RoadWalkableArea area)
            {
                var motion = new CityAmbientWalking(walks, area);
                var route = new CityAmbientWalking.Route(0, 1, 6f) { Trip = new CityFootwayTrip(graph.Nodes.Count) };
                Vector3 feet = origin;
                for (int i = 0; i < 110 && route.Link == 0; ++i)
                {
                    Vector3 from = feet;
                    motion.Advance(ref route, 1, from, 1f, .05f, System.Array.Empty<CityAmbientWalking.Contact>(),
                        0, out feet, out _);
                    Assert.That(Vector3.Distance(feet, from), Is.LessThan(.065f));
                    Assert.That(area.Contains(feet, CityAmbientWalking.Radius), Is.True);
                }
                return route.Link;
            }
        }

        [UnityTest]
        public IEnumerator LiveCity_FootwaysLocalObstacle()
        {
            var start = new Vector3(0, 4, 0);
            var area = new RoadWalkableArea(new[] { new Rect(-1f, -2f, 10f, 4f) });
            var detours = new CityFootwayDetours(area, null, null, null);
            var path = new CityFootwayBypass();
            Vector3 goal = start + Vector3.right * 3f;
            Assert.That(detours.Find(path, start, goal, .35f, false), Is.True);
            Assert.That(path.Count, Is.EqualTo(1));
            yield return null;
            var pole = new GameObject("Footway probe");
            try
            {
                pole.transform.position = start + new Vector3(1.5f, .85f, 0);
                var obstacle = pole.AddComponent<BoxCollider>();
                obstacle.size = new Vector3(.32f, 1.7f, .32f);
                Physics.SyncTransforms();
                Assert.That(detours.Find(path, start, goal, .35f, false), Is.True);
                Assert.That(path.Count, Is.GreaterThan(1));
                Assert.That(path.Points[0], Is.EqualTo(goal));
                Assert.That(path.Points.Take(path.Count).Any(p => Mathf.Abs(p.z) > .5f), Is.True);
                yield return null;
                obstacle.size = new Vector3(.32f, 1.7f, 8f);
                Physics.SyncTransforms();
                Assert.That(detours.Find(path, start, goal, .35f, false), Is.False);
            }
            finally { Object.Destroy(pole); }
        }
    }
}
#endif
