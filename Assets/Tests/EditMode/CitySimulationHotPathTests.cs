using NUnit.Framework;
using UnityEngine;

namespace BarPromenade.Tests.EditMode
{
    public sealed class CitySimulationHotPathTests
    {
        [Test]
        public void CanneryHair_DistantRefinementKeepsTimeAndResumesOnMotionZoomAndApproach()
        {
            var root = new GameObject("Cannery hair distance probe");
            VillageResidentPresentation actor = null;
            try
            {
                actor = CanneryWomanAssetProvider.Create(root.transform);
                var hair = actor.GetComponent<CanneryWomanPresentation>().Hair;
                var eye = new GameObject("Observer");
                eye.transform.SetParent(root.transform);
                var camera = eye.AddComponent<Camera>();
                camera.fieldOfView = 60f;
                camera.transform.position = actor.Head.position - Vector3.forward * 52f;
                double seconds = 3d;
                void Step() => hair.ApplyForObserver(seconds += 1d / 60d, false, false, default,
                    camera.transform.position, camera);
                Step();
                int resets = hair.ResetCount;
                int skipped = 0, sinceRefinement = 0;
                for (int i = 0; i < 36; i++)
                {
                    Step();
                    Assert.That(hair.LastStepSeconds, Is.EqualTo(1f / 60f).Within(.00001f));
                    Assert.That(hair.MaximumLengthError, Is.LessThan(.004f));
                    if (hair.LastSurfaceContactIterations == 0) { skipped++; sinceRefinement++; }
                    else sinceRefinement = 0;
                    Assert.That(sinceRefinement, Is.LessThan(5));
                }
                Assert.That(skipped, Is.Positive);
                actor.transform.position += Vector3.right * .04f;
                Step();
                Assert.That(hair.LastSurfaceContactIterations, Is.Positive);
                camera.fieldOfView = 10f;
                Step();
                Assert.That(hair.LastSurfaceContactIterations, Is.Positive);
                camera.fieldOfView = 60f;
                Step();
                camera.transform.position = actor.Head.position - Vector3.forward * 3f;
                Step();
                Assert.That(hair.LastSurfaceContactIterations, Is.Positive);
                Assert.That(hair.ResetCount, Is.EqualTo(resets));
                Assert.That(hair.LastStepSeconds, Is.EqualTo(1f / 60f).Within(.00001f));
            }
            finally
            {
                if (actor != null) actor.ReleaseAnimation();
                Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void CanneryReservation_PreservesContactsAcrossTurnsSlopesAndDecks()
        {
            const float radius = 1.25f;
            var body = new Bounds(new Vector3(.2f, .8f, -.5f), new Vector3(2f, 1.6f, 4.8f));
            var points = new System.Collections.Generic.List<Vector3>
            {
                new(102f, 6f, -48f), new(104f, 6f, -46f), new(105f, 6f, -43f)
            };
            Bounds bounds = CityCanneryTraffic.PointBounds(points);
            int hits = 0, misses = 0;
            foreach (float yaw in new[] { 0f, 31f, 90f, 139f })
            foreach (float height in new[] { 5f, 13f })
            for (int x = 97; x <= 110; x++)
            for (int z = -53; z <= -38; z++)
            {
                var hull = new CityTrafficHull(new Vector3(x, height, z), Quaternion.Euler(11f, yaw, 0f), body, .06f);
                bool expected = false;
                foreach (Vector3 point in points)
                    expected |= hull.ContainsCapsule(point - Vector3.up * radius, radius, radius * 2f);
                if (expected) hits++; else misses++;
                Assert.That(CityAmbientTraffic.BlocksTruckSweep(hull, points, radius, bounds), Is.EqualTo(expected));
            }
            Assert.That(hits, Is.Positive);
            Assert.That(misses, Is.Positive);
        }

        private static CityPedestrianPlan Pavement(System.Func<Vector2, float> height = null)
        {
            var nodes = new CityPedestrianNode[13];
            var links = new CityPedestrianLink[nodes.Length - 1];
            for (int i = 0; i < nodes.Length; i++)
            {
                nodes[i] = new CityPedestrianNode("node:" + i, new Vector3(0f, 100f, i * 3f), false);
                if (i == 0) continue;
                var path = i == 1 && height != null
                    ? new CityRoadPath(new[] { Vector2.zero, Vector2.up, Vector2.up * 3f }) : null;
                links[i - 1] = new CityPedestrianLink("link:" + i, i - 1, i,
                    CityPedestrianLinkKind.Sidewalk, path, height);
            }
            return new CityPedestrianPlan(7, 31, 29u, CityPedestrianPlanner.AgentRadius, nodes, links,
                new[] { new CityPedestrianSpawnAnchor("start", new Vector3(0f, 100f, .25f), 0, 1) },
                new[] { Rect.MinMaxRect(-1.4f, -1f, 1.4f, 38f) });
        }

        [Test]
        public void RouteIndex_PreservesExactJunctionsAndRetainedPrefixesAcrossTimeJumps()
        {
            var plan = Pavement();
            var world = new CityResidentWorld(plan);
            var route = world.BuildRoute(0, 12);
            var reference = CityResidentWorld.BuildRoute(plan, 0, 12, world.DistancesTo(12));
            Assert.That(route.Links.Length, Is.EqualTo(12));
            // A later route build must not overwrite this commuter's arrays.
            world.BuildRoute(9, 2);
            route.StartPrevious = reference.StartPrevious = 1;
            foreach (Vector3? prefix in new Vector3?[] { null, plan.Nodes[1].Position })
            foreach (bool returning in new[] { false, true })
            foreach (double travel in new[] { 33d, 6d, 6.00001d, 5.99999d, 0d, 1.5d, 14.25d, 40d })
            {
                Assert.That(world.SampleRoute(route, travel, prefix, returning, default, out var actual), Is.True);
                Assert.That(world.SampleRoute(reference, travel, prefix, returning, default, out var expected), Is.True);
                Assert.That(actual.Position, Is.EqualTo(expected.Position));
                Assert.That(actual.FromNode, Is.EqualTo(expected.FromNode));
                Assert.That(actual.ToNode, Is.EqualTo(expected.ToNode));
                Assert.That(actual.Destination, Is.EqualTo(expected.Destination));
            }
        }

        [Test]
        public void PassingSweep_SharesFiveHeightsAndRetestsNewObstaclesAndVerge()
        {
            var walker = new GameObject("Passing probe");
            var obstacle = new GameObject("Passing obstacle");
            try
            {
                int samples = 0;
                var plan = Pavement(_ => { samples++; return 100f; });
                var actor = walker.AddComponent<CityPedestrianActor>();
                actor.Initialize(CityPedestrianPlanner.CreateWalkableArea(plan), plan.AgentRadius);
                actor.PrepareSpawn(plan, plan.SpawnAnchors[0], 1, 1f, 1f, 0f, 0, 1u);
                samples = 0;
                var survey = actor.SurveyPassingLanes(1.2f, 1.3f);
                Assert.That(survey.CanWalk(0f), Is.True);
                Assert.That(survey.CanWalk(.9f), Is.True);
                Assert.That(survey.CanWalk(-.9f), Is.True);
                Assert.That(survey.CanWalk(1.3f), Is.False, "The support check still owns the pavement edge.");
                Assert.That(samples, Is.EqualTo(5));

                obstacle.transform.position = new Vector3(.9f, 100.8f, 1.3f);
                var box = obstacle.AddComponent<BoxCollider>();
                box.size = new Vector3(.15f, 1f, .1f);
                Physics.SyncTransforms();
                survey = actor.SurveyPassingLanes(1.2f, .9f);
                Assert.That(survey.CanWalk(.9f), Is.False);
                Assert.That(survey.CanWalk(-.9f), Is.True);
                box.enabled = false;
                Assert.That(actor.SurveyPassingLanes(1.2f, .9f).CanWalk(.9f), Is.True);
            }
            finally
            {
                Object.DestroyImmediate(obstacle);
                Object.DestroyImmediate(walker);
            }
        }

        [Test]
        public void VehicleCorridor_KeepsPredictedTurnsAndEscapeFromYieldingDriver()
        {
            var driver = new GameObject("Yielding car");
            try
            {
                var road = new CityPedestrianVehicleTraffic();
                var bounds = new Bounds(Vector3.up, new Vector3(2f, 2f, 4f));
                road.AddFootprint(Vector3.right * 80f, Quaternion.identity, bounds);
                road.AddFootprint(Vector3.left * 12f, Quaternion.identity, bounds);
                road.AddFootprint(Vector3.zero, Quaternion.Euler(7f, 40f, 0f), bounds, true, driver.transform);
                Vector3 from = Vector3.forward * 5f, to = -from;
                Assert.That(road.BlocksCrossing(from, to, .35f, .82f), Is.True);
                Assert.That(road.BlocksEscapeSegment(from, to, .35f), Is.True);
                Assert.That(road.BlocksEscapeSegment(from, to, .35f, driver.transform), Is.False);
                Assert.That(road.BlocksEscapeSegment(Vector3.zero, to, .35f), Is.False);
                Assert.That(road.BlocksCrossing(from + Vector3.up * 8f, to + Vector3.up * 8f, .35f, .82f), Is.False);
                Assert.That(road.PhysicallyBlocks(Vector3.zero, .35f), Is.False);
                Assert.That(road.Blocks(Vector3.zero, .35f), Is.True);
            }
            finally { Object.DestroyImmediate(driver); }
        }

        [Test]
        public void RainRay_RejectionRetainsObliqueDropsThatCanReachTheView()
        {
            Vector3 eye = new(37f, 18f, -28f);
            var behind = new Ray(eye + Vector3.up * 55f - Vector3.forward, Vector3.down);
            Assert.That(CityRainContactField.MayLandInView(behind, 79f, eye, Vector3.forward), Is.False);
            foreach (float pitch in new[] { -65f, -12f, 0f, 28f, 80f })
            foreach (float drift in new[] { -.35f, 0f, .35f })
            foreach (float distance in new[] { .151f, 4f, 25.99f })
            {
                Vector3 forward = Quaternion.Euler(pitch, 30f, 0f) * Vector3.forward;
                Vector3 direction = new Vector3(.08f, -1f, drift).normalized;
                Vector3 landing = eye + forward * distance;
                var ray = new Ray(landing - direction * 55f, direction);
                Assert.That(CityRainContactField.MayLandInView(ray, 79f, eye, forward), Is.True);
            }
        }

        [Test]
        public void RainMovingParts_KeepNearestSurfaceAndRefreshBetweenDropBatches()
        {
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var moving = GameObject.CreatePrimitive(PrimitiveType.Cube);
            try
            {
                using var index = new CityRainSurfaceIndex();
                index.Rebuild(floor.transform, null);
                moving.transform.position = Vector3.up * 2f;
                var ray = new Ray(Vector3.up * 5f, Vector3.down);
                index.BeginFrame();
                index.AddMoving(moving.transform, Vector3.zero, 4f);
                for (int i = 0; i < 2; i++)
                {
                    Assert.That(index.Trace(ray, 9f, out var near, spawning: true), Is.True);
                    Assert.That(near.Renderer, Is.SameAs(moving.GetComponent<Renderer>()));
                    Assert.That(near.Point.y, Is.EqualTo(2.5f).Within(.001f));
                }
                moving.transform.position += Vector3.right * 4f;
                Assert.That(index.Trace(ray, 9f, out var sound), Is.True);
                Assert.That(sound.Renderer, Is.SameAs(floor.GetComponent<Renderer>()));
                index.BeginFrame();
                index.AddMoving(moving.transform, Vector3.zero, 4f);
                Assert.That(index.Trace(ray, 9f, out var far, spawning: true), Is.True);
                Assert.That(far.Renderer, Is.SameAs(sound.Renderer));
            }
            finally
            {
                Object.DestroyImmediate(moving);
                Object.DestroyImmediate(floor);
            }
        }
    }
}
