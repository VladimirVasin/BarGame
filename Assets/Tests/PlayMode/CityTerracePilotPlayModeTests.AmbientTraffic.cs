using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace BarPromenade.Tests.PlayMode
{
    public sealed partial class CityTerracePilotPlayModeTests
    {
        [UnityTest, Timeout(180000), Category("GridTransfer")]
        public IEnumerator CityPower_VehicleLightsStayOnDuringOutage()
        {
            Assert.That(GameSessionState.TryStartGameTimeAt(120), Is.True);
            yield return LoadProductionCity();
            city.EnsureDistrictAt(LastRouteCarPlan.Create(city.Layout).Position);
            yield return null;
            Assert.That(CityPowerGrid.Room, Is.Zero);
            Assert.That(city.Cannery.ServiceWorkLight.intensity, Is.Zero);
            var cabin = city.LastRouteCar.GetComponentInParent<LastRouteCarCabinLight>();
            cabin.ForceOccupiedForTests(true);
            Assert.That(cabin.CabinLamp.enabled && cabin.CabinLamp.intensity > 0f, Is.True);

            var traffic = city.AmbientTraffic;
            traffic.AutoAdvance = false;
            var car = traffic.GetCar(0);
            var camera = city.Camera;
            camera.GetComponent<PlayerCameraFollow>().enabled = false;
            Frame(car.Driver.transform, new Vector3(-2.5f, 1.5f, 6f), .9f);
            for (int i = 0; i < 12; i++) traffic.Advance(.05f);
            Assert.That(car.Beams.All(l => l.enabled && l.intensity > 0f), Is.True);
            var halos = car.Driver.GetComponentsInChildren<CityLightHalo>();
            Assert.That(halos.Length, Is.EqualTo(2));
            Assert.That(halos.All(h => h.IntensityFactor > 0f), Is.True);
            Capture("sedan");

            var line = city.Bus.GetVehicle(0);
            line.AutomaticUpdatesSuspended = true;
            if (!line.Actor.IsSpawned) line.Actor.BindPresentation(line.GetOrCreatePresentation());
            var bus = line.Actor.Presentation;
            bus.SetNightFactor(1f);
            Assert.That(bus.HeadlightLights.Count, Is.EqualTo(2));
            Assert.That(bus.CabinLights.Count, Is.EqualTo(2));
            foreach (var light in bus.HeadlightLights.Concat(bus.CabinLights))
                Assert.That(light.enabled && light.intensity > 0f, Is.True, light.name);
            Frame(line.Actor.transform, new Vector3(-3f, 2f, 9f), 1.5f);
            Capture("bus");

            void Frame(Transform vehicle, Vector3 offset, float height)
            {
                city.EnsureDistrictAt(vehicle.position);
                Vector3 eye = vehicle.position + vehicle.rotation * offset;
                camera.transform.SetPositionAndRotation(eye,
                    Quaternion.LookRotation(vehicle.position + Vector3.up * height - eye));
                city.Visibility.Refresh(true);
            }

            void Capture(string name)
            {
                if (System.Environment.GetEnvironmentVariable("BARGAME_CAPTURE_TRAFFIC_LIGHTS") == "1" &&
                    SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
                    AreaCaptureFixture.CaptureCurrentCamera(camera, "TrafficOutage", name, 960, 540);
            }
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator RoadContact_HeroClearsSedanAndBusOnTheirLane()
        {
            Assert.That(GameSessionState.TryStartGameTimeAt(14 * 60), Is.True);
            yield return LoadProductionCity();
            var traffic = city.AmbientTraffic;
            var sedan = traffic.GetCar(1);
            var bus = city.Bus.GetVehicle(2);
            var hero = city.Player.Motor;
            var keyboard = InputSystem.AddDevice<Keyboard>();
            bool capture = System.Environment.GetEnvironmentVariable("BARGAME_CAPTURE_BUMPER") == "1";
            Time.captureDeltaTime = .10f;
            try
            {
                // Exclude vehicle-to-vehicle queues from these pedestrian-only cases.
                foreach (var other in city.BusVehicles)
                {
                    if (other == bus) continue;
                    other.AutomaticUpdatesSuspended = true;
                    other.PrepareForDetachedTravel();
                    other.Actor.WaitingForRoadEntry = true;
                }
                var issues = new System.Collections.Generic.List<string>();
                foreach (bool testBus in new[] { false, true })
                foreach (bool holdForward in new[] { false, true })
                {
                    Vector3 crossing, heading;
                    float start;
                    if (testBus)
                    {
                        // Only a pedestrian may occupy this reproduction. The sedan has
                        // just traversed this same junction, alongside the live fleet.
                        traffic.gameObject.SetActive(false);
                        PlaceBus(bus, "bus:junction:9:1:right-wide:8:1:9:0:route-02:84", 12f);
                        if (!bus.Actor.IsSpawned) bus.Actor.BindPresentation(bus.GetOrCreatePresentation());
                        bus.Actor.SampleAhead(1.4f, out crossing, out heading);
                        start = bus.DistanceAlongLoop;
                    }
                    else
                    {
                        float at = sedan.Plan.Path.FindNearestDistance(new Vector3(78f, 6.8f, -134f));
                        start = sedan.Plan.Length + Mathf.Repeat(at - 8f, sedan.Plan.Length);
                        sedan.Driver.Begin(sedan.Plan.Path, sedan.Profile, 0f, start);
                        sedan.Plan.Path.Sample(start + 1.4f, out crossing, out heading);
                    }
                    // Place the feet against a known future bumper face, including on the bend.
                    // A walker on the road centreline can meet the turning corner well before the nose.
                    var bounds = testBus ? bus.Actor.LocalVisualBounds : sedan.Bounds;
                    var bumper = bounds.center + Vector3.forward * (bounds.extents.z + .38f);
                    if (holdForward) bumper.x += bounds.extents.x * .86f;
                    bumper.y = 0f;
                    crossing += Quaternion.LookRotation(heading) * bumper;
                    hero.Teleport(crossing + Vector3.up * PlayerFactory.GroundedRootOffset);
                    hero.transform.rotation = Quaternion.LookRotation(-heading);
                    Physics.SyncTransforms();
                    bool pushed = false, fell = false, recovered = false;
                    float travel = 0f;
                    int impactFrame = -1;
                    Vector3 contactFeet = default;
                    bool leftLane = false;
                    float contactDistance = 0f;
                    Vector3 localContact = default;
                    for (int frame = 0; frame < 780; frame++)
                    {
                        yield return null;
                        if (hero.ExternalPushActive && !pushed)
                        {
                            pushed = true;
                            impactFrame = frame;
                            contactFeet = hero.transform.position;
                            var vehicle = testBus ? bus.Actor.transform : sedan.Driver.transform;
                            localContact = vehicle.InverseTransformPoint(contactFeet) - bounds.center;
                            contactDistance = testBus ? bus.DistanceAlongLoop : sedan.Driver.Distance;
                            if (holdForward) InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W));
                        }
                        if (capture && pushed && (frame == impactFrame || frame == impactFrame + 2 || frame == impactFrame + 7 || frame == impactFrame + 25))
                        {
                            var cam = city.Camera.transform;
                            var eye = cam.position;
                            var rotation = cam.rotation;
                            var target = crossing + Vector3.up;
                            cam.position = target + Vector3.Cross(Vector3.up, heading) * 4f + heading * 1.7f + Vector3.up;
                            cam.LookAt(target);
                            try { AreaCaptureFixture.CaptureCurrentCamera(city.Camera, "Bumper", $"hero-{testBus}-{holdForward}-{frame-impactFrame}", 640, 360); }
                            finally { cam.SetPositionAndRotation(eye, rotation); }
                        }
                        if (!fell && city.IntoxicationStatus.IsFalling)
                            Assert.That(Vector3.ProjectOnPlane(hero.transform.position - contactFeet, Vector3.up).magnitude,
                                Is.LessThan(.45f), "The fall starts at the bumper.");
                        fell |= city.IntoxicationStatus.IsFalling;
                        if (pushed && !leftLane && !hero.RoadContactClearing)
                        {
                            leftLane = true;
                            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                        }
                        if (fell && !city.IntoxicationStatus.IsFalling && hero.InputEnabled)
                        {
                            recovered = true;
                            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                        }
                        travel = testBus ? Mathf.Repeat(bus.DistanceAlongLoop - start, bus.Plan.LoopLength) :
                            Mathf.Repeat(sedan.Driver.Distance - start, sedan.Plan.Length);
                        if (pushed && hero.RoadContactClearing)
                            Assert.That(Mathf.Abs((testBus ? bus.DistanceAlongLoop : sedan.Driver.Distance) - contactDistance),
                                Is.LessThan(.12f), "The driver waits while the pedestrian is down or stepping clear.");
                        var hull = testBus ? new CityTrafficHull(bus.Actor.Position, bus.Actor.Rotation,
                            bus.Actor.LocalVisualBounds) : new CityTrafficHull(sedan.Position, sedan.Driver.transform.rotation, sedan.Bounds);
                        Assert.That(hull.ContainsCapsule(hero.transform.position, .22f), Is.False,
                            "Vehicle entered the hero capsule at frame " + frame + " bus=" + testBus);
                        if (leftLane && travel > 19f) break;
                    }
                    if (!(pushed && leftLane && (holdForward ? !fell : recovered) && travel > 19f))
                    {
                        var feet = hero.transform.position;
                        var actor = bus.Actor;
                        var driver = testBus ? actor.transform : sedan.Driver.transform;
                        var vehicles = city.Pedestrians.VehicleTraffic;
                        bool refuge = vehicles.TryContactExit(hero.transform, driver, city.PlayerWalkableArea, feet,
                            driver.right, .32f, out var exit);
                        var outward = feet + driver.right * .15f;
                        bool geometryBlocked = vehicles.BlocksEscapeSegment(feet, outward, .32f, driver);
                        bool solidBlocked = !vehicles.FreeContactStep(hero.transform, feet, outward, .32f, driver);
                        var physical = CityBusObstacleState.Clear;
                        actor.AccumulateRoadObstacle(12f, ref physical);
                        issues.Add($"bus={testBus}, W={holdForward}, pushed={pushed}, fell={fell}, recovered={recovered}, " +
                            $"travel={travel:F2}, hero={feet:F2}, grounded={hero.IsGrounded}, input={hero.InputEnabled}, " +
                            $"clearing={hero.RoadContactClearing}, leftLane={leftLane}, contact={localContact}, extents={bounds.extents}, geometry={geometryBlocked}, solid={solidBlocked}, refuge={refuge} {exit:F2}, bumper={actor.GetClosestPlanarBodyDistance(feet):F3}, " +
                            $"bus spawned={actor.IsSpawned}, service hold={actor.HasServiceHold}, " +
                            $"road={physical.RoadCollider?.name} {physical.ForwardClearance}, car={sedan.PhysicalBlocker?.name}, " +
                            $"bus state={DescribeTraffic(bus)}");
                    }
                }
                Assert.That(issues, Is.Empty, string.Join("\n", issues));
            }
            finally { InputSystem.RemoveDevice(keyboard); }
        }

        [UnityTest]
        public IEnumerator LiveCity_AmbientPassByReusesDriverAndClearsRoad()
        {
            Assert.That(GameSessionState.TryStartGameTimeAt(14 * 60), Is.True);
            yield return LoadProductionCity();
            var traffic = city.AmbientTraffic;
            traffic.AutoAdvance = false;
            Time.timeScale = 0f;
            city.Player.Motor.SetInputEnabled(false);
            city.Camera.GetComponent<PlayerCameraFollow>().enabled = false;
            Vector3 hero = city.Player.GameObject.transform.position;
            Assert.That(traffic.Count, Is.EqualTo(AmbientTrafficRules.CirculatingCapacity));

            AdvanceSeconds(CityAmbientTraffic.MinimumPassByDelay - .25f);
            Assert.That(traffic.Count, Is.EqualTo(AmbientTrafficRules.CirculatingCapacity), "Respect the first interval.");
            var car = AwaitPassBy();
            var carObject = car.Driver.gameObject;
            Assert.That(Vector3.Distance(hero, car.Position), Is.InRange(CityAmbientCarPlan.PassByMinimumEntry,
                CityAmbientCarPlan.PassByMaximumEntry));
            Assert.That(car.Plan.CanWaitOutsideJunction(car.Driver.Distance), Is.True);
            Assert.That(car.Person.IsDriving, Is.True);
            Assert.That(car.Person.GetComponent<DefaultNpcAppearance>().AppearanceKey,
                Is.EqualTo(DefaultNpcPopulation.AmbientDriverId(AmbientTrafficRules.CirculatingCapacity)));
            Assert.That(carObject.GetComponent<BoxCollider>().enabled, Is.True);
            for (int i = 0; i < traffic.Count - 1; i++)
                Assert.That(car.Hull.Overlaps(traffic.GetCar(i).Hull), Is.False);
            city.Pedestrians.VehicleTraffic.Refresh();
            Assert.That(city.Pedestrians.VehicleTraffic.PhysicallyBlocks(car.Hull.Centre, .35f), Is.True);

            float distance = car.Driver.Distance;
            traffic.AutoAdvance = true;
            yield return null;
            yield return null;
            Assert.That(car.Driver.Distance, Is.EqualTo(distance), "Pause holds a live pass-by.");
            traffic.AutoAdvance = false;

            float closest = float.PositiveInfinity;
            bool captured = false;
            for (float elapsed = 0f; elapsed < 90f && carObject.activeSelf; elapsed += .25f)
            {
                AdvanceSeconds(.25f);
                closest = Mathf.Min(closest, Vector3.Distance(hero, car.Position));
                if (captured || closest > CityAmbientCarPlan.PassByNearRadius ||
                    SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) continue;
                captured = true;
                Transform camera = city.Camera.transform;
                var originalView = new Pose(camera.position, camera.rotation);
                car.Plan.Path.Sample(car.Driver.Distance + 7f, out var lane, out var forward);
                Vector3 eye = lane + Vector3.up * 2f - Vector3.Cross(Vector3.up, forward).normalized * 1.2f;
                camera.SetPositionAndRotation(eye, Quaternion.LookRotation(car.Position + Vector3.up * .8f - eye));
                Time.timeScale = 1f;
                for (int frame = 0; frame < 4; frame++)
                {
                    traffic.Advance(.05f);
                    yield return null;
                }
                AreaCaptureFixture.CaptureCurrentCamera(city.Camera, "AmbientPassBy", "pass", 1280, 720);
                Time.timeScale = 0f;
                camera.SetPositionAndRotation(originalView.position, originalView.rotation);
                yield return null;
            }
            Assert.That(closest, Is.LessThan(CityAmbientCarPlan.PassByNearRadius + 1f), "Drive near the hero before leaving.");
            Assert.That(carObject.activeSelf, Is.False, "The sedan must leave the traffic simulation outside its radius.");
            Assert.That(Vector3.Distance(hero, car.Position), Is.GreaterThan(CityAmbientCarPlan.PassByReleaseRadius));
            Assert.That(traffic.Count, Is.EqualTo(AmbientTrafficRules.CirculatingCapacity));
            Assert.That(car.Beams.All(beam => !beam.enabled), Is.True);
            Assert.That(car.Audio.OwnedSources.All(source => !source.isPlaying), Is.True);

            AdvanceSeconds(CityAmbientTraffic.MinimumPassByDelay - .25f);
            Assert.That(traffic.Count, Is.EqualTo(AmbientTrafficRules.CirculatingCapacity), "Respect the interval after release.");
            Assert.That(AwaitPassBy(), Is.SameAs(car), "Reuse the same sedan and permanently assigned driver.");

            void AdvanceSeconds(float seconds)
            {
                for (float elapsed = 0f; elapsed < seconds; elapsed += .25f)
                {
                    traffic.Advance(.25f);
                    Physics.SyncTransforms();
                }
            }

            CityAmbientTraffic.Car AwaitPassBy()
            {
                for (float elapsed = 0f; elapsed < CityAmbientTraffic.MaximumPassByDelay &&
                    traffic.Count < AmbientTrafficRules.Capacity; elapsed += .25f) AdvanceSeconds(.25f);
                Assert.That(traffic.Count, Is.EqualTo(AmbientTrafficRules.Capacity), "Expected a clear approach near " + hero);
                return traffic.GetCar(traffic.Count - 1);
            }
        }

        [UnityTest]
        [Category("CityTrafficPassage")]
        public IEnumerator LiveCity_AmbientTrafficClearsEastSlopeJunctionQueue()
        {
            Assert.That(GameSessionState.TryStartGameTimeAt(14 * 60), Is.True);
            yield return LoadProductionCity();
            var traffic = city.AmbientTraffic;
            Assert.That(traffic.Count, Is.EqualTo(AmbientTrafficRules.CirculatingCapacity));
            traffic.AutoAdvance = false;
            // Freeze unrelated schedules; advance the real four traffic actors
            // explicitly, including physics occupancy after every safety step.
            Time.timeScale = 0f;
            city.Player.Motor.SetInputEnabled(false);
            city.Player.Motor.Teleport(new Vector3(72f, 6.3f, -145f));
            var southCar = traffic.GetCar(1);
            var northCar = traffic.GetCar(2);
            var southBus = city.Bus.GetVehicle(3);
            var northBus = city.Bus.GetVehicle(4);
            // Recorded 2026-11-15: route 02 waits behind car 1, route 03
            // behind car 2, at the foot of the eastern hillside. Rewind the
            // queues to their approaches so both directions must clear their turns.
            float southApproach = PlaceCar(southCar, new Vector3(78.10502f, 6.83802f, -133.7672f));
            float northApproach = PlaceCar(northCar, new Vector3(78.051216f, 6.978259f, -147.432114f));
            const float initialQueueGap = 2.5f;
            PlaceBus(southBus, "bus:junction:9:1:right-wide:8:1:9:0:route-02:84", 16.66601f, southApproach + initialQueueGap);
            PlaceBus(northBus, "bus-route:default-coastal:route-03:link:4", 21.26222f, northApproach + initialQueueGap);
            Physics.SyncTransforms();
            float southTravel = 0f, northTravel = 0f, southBusTravel = 0f, northBusTravel = 0f;
            foreach (var bus in new[] { southBus, northBus })
            {
                var obstacle = CityBusObstacleState.Clear;
                traffic.AccumulateObstacle(bus.Actor, 18f, ref obstacle);
                Assert.That(obstacle.MustStop, Is.True, "Reproduce the actual queued bus: " + bus.Plan.RouteId);
                Assert.That(obstacle.ForwardClearance, Is.LessThan(4f));
            }
            Debug.Log("East slope traffic reproduction: south=" + southCar.Position.ToString("F3") +
                "; north=" + northCar.Position.ToString("F3"));
            var buses = new[] { southBus, northBus };
            for (int tick = 0; tick < 1200; tick++)
            {
                float southBefore = southCar.Driver.Distance, northBefore = northCar.Driver.Distance;
                float southBusBefore = southBus.DistanceAlongLoop, northBusBefore = northBus.DistanceAlongLoop;
                traffic.Advance(.05f);
                Physics.SyncTransforms();
                southBus.Advance(.05f);
                northBus.Advance(.05f);
                Physics.SyncTransforms();
                southTravel += Mathf.Repeat(southCar.Driver.Distance - southBefore, southCar.Plan.Length);
                northTravel += Mathf.Repeat(northCar.Driver.Distance - northBefore, northCar.Plan.Length);
                southBusTravel += Mathf.Repeat(southBus.DistanceAlongLoop - southBusBefore, southBus.Plan.LoopLength);
                northBusTravel += Mathf.Repeat(northBus.DistanceAlongLoop - northBusBefore, northBus.Plan.LoopLength);
                Assert.That(southCar.Hull.Overlaps(northCar.Hull), Is.False, "Sedans must pass without contact.");
                foreach (var bus in buses)
                {
                    var hull = new CityTrafficHull(bus.Actor.Position, bus.Actor.Rotation, bus.Actor.LocalVisualBounds);
                    Assert.That(southCar.Hull.Overlaps(hull), Is.False, "South sedan/bus contact: " + bus.Plan.RouteId + "; tick=" + tick);
                    Assert.That(northCar.Hull.Overlaps(hull), Is.False, "North sedan/bus contact: " + bus.Plan.RouteId + "; tick=" + tick);
                }
                if (tick % 100 == 0)
                {
                    Debug.Log("East slope queue progress: south=" + southTravel.ToString("F2") +
                        "; north=" + northTravel.ToString("F2") +
                        "; holds=" + southCar.Driver.Model.HoldDistance + "/" + northCar.Driver.Model.HoldDistance +
                        "; physical=" + southCar.PhysicalBlocker?.name + "/" + northCar.PhysicalBlocker?.name +
                        "; cars=" + southCar.Position.ToString("F2") + "/" + northCar.Position.ToString("F2") +
                        "; buses=" + southBus.Actor.Position.ToString("F2") + "/" + northBus.Actor.Position.ToString("F2"));
                    yield return null;
                }
            }
            Assert.That(southTravel, Is.GreaterThan(southApproach + 12f), "South queue leader must clear the junction.");
            Assert.That(northTravel, Is.GreaterThan(northApproach + 12f), "North queue leader must clear the junction. " +
                $"02: {DescribeTraffic(southBus)}. 03: {DescribeTraffic(northBus)}.");
            Assert.That(southBusTravel, Is.GreaterThan(southApproach + 12f), "Route 02 must resume.");
            Assert.That(northBusTravel, Is.GreaterThan(northApproach + 12f), "Route 03 must resume.");

            float PlaceCar(CityAmbientTraffic.Car car, Vector3 recordedRearPoint)
            {
                float nearest = car.Plan.Path.FindNearestDistance(recordedRearPoint);
                car.Plan.Path.Sample(nearest, out _, out var direction);
                Vector3 rear = car.Bounds.center - Vector3.forward * car.Bounds.extents.z;
                Vector3 rootPosition = recordedRearPoint - Quaternion.LookRotation(direction) * rear;
                float at = car.Plan.Length + Mathf.Repeat(car.Plan.Path.FindNearestDistance(rootPosition), car.Plan.Length);
                for (float rewind = 30f; rewind <= 120f; rewind += 1f)
                {
                    if (!car.Plan.CanWaitOutsideJunction(at - rewind)) continue;
                    car.Driver.Begin(car.Plan.Path, car.Driver.Model.Profile, 0f, at - rewind);
                    Debug.Log("Queue safe approach " + car.Plan.RouteId + ": " + rewind + " m before recorded jam.");
                    return rewind;
                }
                Assert.Fail("No safe approach before the recorded junction: " + car.Plan.RouteId);
                return 0f;
            }

        }

        [UnityTest]
        [Category("CityTrafficPassage")]
        public IEnumerator LiveCity_Route03ClearsSedanAndRoute02AtWorksJunction()
        {
            Assert.That(GameSessionState.TryStartGameTimeAt(14 * 60), Is.True);
            yield return LoadProductionCity();
            var traffic = city.AmbientTraffic;
            var sedan = traffic.GetCar(2);
            var turning = city.Bus.GetVehicle(2);
            var through = city.Bus.GetVehicle(5);
            Time.timeScale = 0f;
            traffic.AutoAdvance = false;
            city.Player.Motor.SetInputEnabled(false);
            city.Player.Motor.Teleport(new Vector3(29.1f, 4.1f, -124.9f));

            // Restore the occupied junction as recorded, including the leading sedan.
            var recordedCentre = new Vector3(22.443903f, 4.8f, -128.553329f);
            float nearest = sedan.Plan.Path.FindNearestDistance(recordedCentre);
            sedan.Plan.Path.Sample(nearest, out _, out var heading);
            var axle = recordedCentre - Quaternion.LookRotation(heading) * sedan.Bounds.center;
            float entry = sedan.Plan.Length + Mathf.Repeat(sedan.Plan.Path.FindNearestDistance(axle), sedan.Plan.Length);
            sedan.Driver.Begin(sedan.Plan.Path, sedan.Profile, 0f, entry);
            PlaceBus(turning, "bus:road:7:2:7:1:route-02:80", 14.08599f);
            PlaceBus(through, "bus-route:default-coastal:route-03:link:9", .3086215f);
            Physics.SyncTransforms();
            float turnStart = turning.DistanceAlongLoop, throughStart = through.DistanceAlongLoop;
            // Someone is crossing immediately beyond the seam. Both queues
            // must wait safely, then make progress once that lane is clear.
            sedan.Plan.Path.Sample(entry + 11f, out var crossing, out var crossingHeading);
            var hero = city.Player.Motor;
            hero.Teleport(crossing + Vector3.up * PlayerFactory.GroundedRootOffset);
            Physics.SyncTransforms();
            for (int tick = 0; tick < 1300; tick++)
            {
                traffic.Advance(.05f);
                Physics.SyncTransforms();
                through.Advance(.05f);
                turning.Advance(.05f);
                Physics.SyncTransforms();
                var a = new CityTrafficHull(turning.Actor.Position, turning.Actor.Rotation, turning.Actor.LocalVisualBounds);
                var b = new CityTrafficHull(through.Actor.Position, through.Actor.Rotation, through.Actor.LocalVisualBounds);
                Assert.That(a.Overlaps(b) || a.Overlaps(sedan.Hull) || b.Overlaps(sedan.Hull), Is.False,
                    "Vehicle bodies touched at step " + tick);
                Assert.That(sedan.Hull.ContainsCapsule(hero.transform.position, .35f) ||
                    a.ContainsCapsule(hero.transform.position, .35f) || b.ContainsCapsule(hero.transform.position, .35f),
                    Is.False, "The pedestrian must stay clear of all three bodies.");
                if (tick == 199)
                {
                    Assert.That(sedan.Driver.Distance - entry, Is.GreaterThan(1f), "Cross the first surface seam.");
                    Assert.That(sedan.Driver.Speed, Is.LessThan(.05f), "Stop for the crossing pedestrian.");
                    hero.Teleport(crossing + Vector3.Cross(Vector3.up, crossingHeading) * 4f +
                        Vector3.up * PlayerFactory.GroundedRootOffset);
                    Physics.SyncTransforms();
                }
                if (tick % 100 == 0) yield return null;
                if (sedan.Driver.Distance - entry > 22f && turning.DistanceAlongLoop - turnStart > 22f &&
                    through.DistanceAlongLoop - throughStart > 22f) yield break;
            }
            Assert.Fail("Queue did not clear. Sedan " + sedan.Position + " physical blocker " + sedan.PhysicalBlocker?.name +
                ", route 02 " + DescribeTraffic(turning) + ", route 03 " + DescribeTraffic(through));
        }

        [UnityTest]
        [Category("CityTrafficPassage")]
        public IEnumerator LiveCity_OpposingBusesWaitOutsideTheWholeTurn()
        {
            yield return LoadProductionCity();
            Time.timeScale = 0f;
            var route02 = city.Bus.GetVehicle(2);
            var route03 = city.Bus.GetVehicle(5);
            var traffic = city.AmbientTraffic;
            traffic.AutoAdvance = false;
            city.Player.Motor.SetInputEnabled(false);
            const string turn02 = "bus:junction:9:1:right-wide:8:1:9:0:route-02:84";
            const string turn03 = "bus-route:default-coastal:route-03:link:4";
            const float sharedTurn02 = 20f;
            const float sharedTurn03 = 36f;
            // Use the remaining physical crossing of the revised paths at the east slope.
            // Start upstream, then repeat with 03 already entering while 02 is still away.
            foreach (var approach in new[] {
                (rewind02: 30f, rewind03: 30f, distant: false, timeJump: false),
                (rewind02: 45f, rewind03: 3f, distant: true, timeJump: false),
                (rewind02: 0f, rewind03: 0f, distant: false, timeJump: true) })
            {
                city.Player.Motor.Teleport(approach.distant ? new Vector3(0f, 5f, 180f) : new Vector3(72f, 6.3f, -145f));
                if (approach.timeJump)
                {
                    // A clock jump can put both timetable phases inside the recorded
                    // conflict. Only one may occupy the street until it is clear.
                    SeekDetached(route02, turn02, sharedTurn02);
                    SeekDetached(route03, turn03, sharedTurn03);
                    CityBusDirector.RejoinTrafficAfterTimeJump(city.BusVehicles);
                    Assert.That(route02.Actor.OccupiesRoad, Is.True);
                    Assert.That(route03.Actor.OccupiesRoad, Is.False);
                }
                else
                {
                    PlaceBus(route02, turn02, sharedTurn02, approach.rewind02);
                    PlaceBus(route03, turn03, sharedTurn03, approach.rewind03);
                }
                Physics.SyncTransforms();
                float start02 = route02.DistanceAlongLoop, start03 = route03.DistanceAlongLoop;
                bool cleared02 = false, cleared03 = false;
                var first = approach.distant ? route02 : route03;
                var second = approach.distant ? route03 : route02;
                for (int tick = 0; tick < 1400; tick++)
                {
                    traffic.Advance(.05f);
                    first.Advance(.05f);
                    second.Advance(.05f);
                    Physics.SyncTransforms();
                    if (route02.Actor.OccupiesRoad && route03.Actor.OccupiesRoad)
                        Assert.That(route02.Actor.TrafficHullAt(0).Overlaps(route03.Actor.TrafficHullAt(0)), Is.False,
                            "Bus bodies touched at step " + tick);
                    cleared02 = TravelFrom(route02, start02) > approach.rewind02 + 24f;
                    cleared03 = TravelFrom(route03, start03) > approach.rewind03 + 24f;
                    if (approach.distant && cleared02) Assert.That(cleared03, Is.True, "The bus already in the turn must clear first.");
                    if (cleared02 && cleared03) break;
                    if (tick % 100 == 0) yield return null;
                }
                if (!cleared02 || !cleared03)
                    Assert.Fail($"Both buses must pass. Approach={approach}, 02={DescribeTraffic(route02)}, 03={DescribeTraffic(route03)}");
                Assert.That(route02.Actor.IsSpawned, Is.EqualTo(!approach.distant));
                Assert.That(route03.Actor.IsSpawned, Is.EqualTo(!approach.distant));
            }

            static float TravelFrom(CityBusDirector bus, float start)
            {
                float travel = bus.DistanceAlongLoop - start;
                return travel < -bus.Plan.LoopLength * .5f ? travel + bus.Plan.LoopLength : travel;
            }

            static void SeekDetached(CityBusDirector bus, string linkId, float along)
            {
                bus.PrepareForDetachedTravel();
                int index = Enumerable.Range(0, bus.Plan.Links.Count).Single(i => bus.Plan.Links[i].Id == linkId);
                var timetable = CityBusTimetable.ForPlan(bus.Plan);
                double target = timetable.TimeAt(index, along);
                bus.AdvanceDetached(CityBusTimetable.Wrap(target - bus.CapturePhase().Phase, timetable.Duration), false);
            }
        }

        private static string DescribeTraffic(CityBusDirector bus)
        {
            var obstacle = bus.ResolveObstacleState();
            return $"{bus.Actor.Position} {bus.Actor.MotionState}, {obstacle.Kind} {obstacle.RoadCollider?.name ?? obstacle.Id}" +
                $"[{obstacle.Index}] at {obstacle.ForwardClearance:F2} m";
        }

        [UnityTest]
        public IEnumerator LiveCity_TrafficClearsRecordedRoadContacts()
        {
            yield return LoadProductionCity();
            Time.timeScale = 0f;
            var cases = new[] {
                (line: 1, link: "bus:road:3:11:2:11:route-01:54", along: 5.1742f),
                (line: 3, link: "bus:junction:13:2:left:12:2:13:3:route-02:9", along: 5.8576f),
                (line: 3, link: "bus:junction:13:4:left:13:3:12:4:route-02:13", along: 2.6284f)
            };
            var barrier = new GameObject("Test lane barrier").AddComponent<BoxCollider>();
            barrier.size = new Vector3(.5f, 1.5f, .5f);
            foreach (var site in cases)
            {
                var line = city.Bus.GetVehicle(site.line);
                PlaceBus(line, site.link, site.along);
                var bus = line.Actor;
                if (!bus.IsSpawned) bus.BindPresentation(line.GetOrCreatePresentation());
                Vector3 start = bus.Position;
                bus.SampleAhead(.6f, out var near, out var forward);
                barrier.transform.position = near + Quaternion.LookRotation(forward) * bus.LocalVisualBounds.center;
                barrier.enabled = true;
                Physics.SyncTransforms();
                var blocked = CityBusObstacleState.Clear;
                bus.AccumulateRoadObstacle(4f, ref blocked);
                Assert.That(blocked.RoadCollider, Is.SameAs(barrier), site.link);
                Assert.That(blocked.ForwardClearance, Is.Zero, site.link + " must stop for a solid in the lane.");
                for (int tick = 0; tick < 160; tick++)
                {
                    blocked = CityBusObstacleState.Clear;
                    bus.AccumulateRoadObstacle(4f, ref blocked);
                    bus.Advance(.05f, blocked, 0f);
                }
                Assert.That(bus.Position, Is.EqualTo(start), site.link);
                barrier.enabled = false;
                if (site.line == 1)
                {
                    // Force a sedan probe through the real carriageway, as at a sharp
                    // change of grade. Prove it intersects the active drivable mesh.
                    var sedan = city.AmbientTraffic.GetCar(0);
                    var road = Physics.RaycastAll(near + Vector3.up * 2f, Vector3.down, 4f)
                        .First(hit => hit.collider.TryGetComponent<CityTrafficRoadSurface>(out _));
                    Vector3 sunken = road.point - Vector3.up * .8f;
                    Quaternion rotation = Quaternion.LookRotation(forward);
                    Assert.That(sedan.ObstacleProbe.Overlap(sedan.Driver.transform, sedan.Bounds, sunken,
                        rotation, ignoreRoadUsers: true), Is.Null, "Wheel support inside the sedan sensor.");
                    barrier.transform.position = road.point + Vector3.up * .6f;
                    barrier.enabled = true;
                    Physics.SyncTransforms();
                    Assert.That(sedan.ObstacleProbe.Overlap(sedan.Driver.transform, sedan.Bounds, sunken,
                        rotation, ignoreRoadUsers: true), Is.SameAs(barrier), "A solid sharing the road contact.");
                    barrier.enabled = false;
                }
                var obstacle = CityBusObstacleState.Clear;
                for (int tick = 0; tick < 160 && Vector3.Distance(start, bus.Position) < 8f; tick++)
                {
                    obstacle = CityBusObstacleState.Clear;
                    bus.AccumulateRoadObstacle(4f, ref obstacle);
                    bus.Advance(.05f, obstacle, 0f);
                }
                Assert.That(Vector3.Distance(start, bus.Position), Is.GreaterThanOrEqualTo(8f),
                    site.link + " at " + bus.Position + " blocked by " + obstacle.RoadCollider?.name);
            }
        }

        private static void PlaceBus(CityBusDirector bus, string linkId, float along, float approach = 0f)
        {
            int index = Enumerable.Range(0, bus.Plan.Links.Count).Single(i => bus.Plan.Links[i].Id == linkId);
            along -= approach;
            while (along < 0f)
            {
                var order = bus.Plan.OrderedLinkIndices;
                int slot = Enumerable.Range(0, order.Count).Single(i => order[i] == index);
                index = order[(slot + order.Count - 1) % order.Count];
                along += bus.Plan.Links[index].Length;
            }
            // Manual safety steps run while physics time is paused. Inspect
            // the current pose rather than a previous interpolated frame.
            bus.Actor.RigidBody.interpolation = RigidbodyInterpolation.None;
            bus.Actor.ApplyDetachedPhase(new CityBusTimetable.Sample(index, along, 0f, -1, 0f, -1), 0);
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator LiveCity_AmbientTrafficSharesRoadsAndKeepsEveryBusPlatformAccessible()
        {
            Assert.That(GameSessionState.TryStartGameTimeAt(14 * 60), Is.True);
            yield return LoadProductionCity();
            var traffic = city.AmbientTraffic;
            Assert.That(traffic, Is.Not.Null);
            Assert.That(traffic.Count, Is.EqualTo(AmbientTrafficRules.CirculatingCapacity));
            traffic.AutoAdvance = false;
            for (int i = 0; i < traffic.Count; i++)
            {
                var actor = traffic.GetCar(i);
                Assert.That(actor.Driver.GetComponent<BoxCollider>().enabled, Is.True);
                Assert.That(actor.Driver.GetComponent<Rigidbody>().isKinematic, Is.True);
                Assert.That(actor.Driver.GetComponentInChildren<LastRouteCarSeatInteraction>(), Is.Null);
                Assert.That(actor.Person.IsDriving, Is.True);
                foreach (var part in actor.Registry.Bindings)
                    if (part.Role == "headlight")
                    {
                        Assert.That(part.Renderer.sharedMaterial.shader.isSupported, Is.True, "The lens shader must render.");
                        var block = new MaterialPropertyBlock();
                        part.Renderer.GetPropertyBlock(block);
                        Assert.That(block.GetColor("_BaseColor"), Is.EqualTo(LastRouteCarHeadlights.LensColor));
                    }
                actor.Plan.Path.Sample(actor.Plan.Length, out var a, out var f);
                actor.Plan.Path.Sample(actor.Plan.Length * 2f, out var b, out var g);
                Assert.That(Vector3.Distance(a, b), Is.LessThan(.08f), actor.Plan.RouteId + " circuit seam");
                Assert.That(Vector3.Dot(f, g), Is.GreaterThan(.99f));
            }

            var car = traffic.GetCar(0);
            float startDistance = -1f;
            Vector3 direction = Vector3.forward;
            // City streets are split into short road/junction links. Find a straight
            // corridor across those seams rather than requiring one very long link.
            for (float d = car.Plan.Length + 12f; d < car.Plan.Length * 2f - 25f; d += 4f)
            {
                car.Plan.Path.Sample(d, out var p, out var f);
                car.Plan.Path.Sample(d + 18f, out var q, out var g);
                if (Vector3.Dot(f, g) < .998f || Vector3.Distance(p, q) < 17.95f) continue;
                if (car.Plan.KeepJunctionExitClear(d, d + 11f) < d + 5f) continue;
                bool clear = true;
                for (int i = 1; i < traffic.Count; i++)
                    if (Vector3.Distance(p, traffic.GetCar(i).Position) < 40f) clear = false;
                for (int i = 0; i < city.Bus.VehicleCount; i++)
                    if (Vector3.Distance(p, city.Bus.GetVehicle(i).Actor.Position) < 40f) clear = false;
                if (clear) { startDistance = d; direction = f; break; }
            }
            Assert.That(startDistance, Is.Positive, "A clear public straight for the crossing reproduction.");
            car.Driver.Begin(car.Plan.Path, car.Driver.Model.Profile, 0f, startDistance);
            car.Plan.Path.Sample(startDistance + 18f, out var crossing, out _);
            city.Player.Motor.SetInputEnabled(false);
            city.Player.Motor.Teleport(crossing + Vector3.up * PlayerFactory.GroundedRootOffset);
            Physics.SyncTransforms();
            float initial = car.Driver.Distance;
            float brakeVolume = 0f, glance = 0f;
            for (int tick = 0; tick < 240; tick++)
            {
                traffic.Advance(.05f);
                brakeVolume = Mathf.Max(brakeVolume, car.Feedback.BrakeVolume);
                glance = Mathf.Max(glance, car.Person.StreetGlanceWeight);
                if (tick % 4 == 0) yield return null;
            }
            Assert.That(glance, Is.GreaterThan(.5f), "The first crossing draws the driver's eye.");
            Assert.That(car.Person.StreetGlanceWeight, Is.Zero, "The driver returns to the road during a long hold.");
            Assert.That(brakeVolume, Is.Positive, "Obstruction braking drives the road friction sound.");
            Assert.That(car.Feedback.BrakeVolume, Is.Zero, "A stationary sedan no longer sounds as if its tyres are moving.");
            Assert.That(car.Driver.Distance - initial, Is.GreaterThan(4f), "Sedan never left its entry: " + car.Position +
                "; physical=" + car.PhysicalBlocker?.name + "; hold=" + car.Driver.Model.HoldDistance + "; at=" + initial);
            Assert.That(car.Driver.Speed, Is.LessThan(.05f), "The sedan must stop before the hero.");
            Assert.That(car.Hull.ContainsCapsule(city.Player.GameObject.transform.position, .35f), Is.False);
            int firstCues = car.Feedback.HornCount;
            Assert.That(firstCues, Is.Positive, "A continuously blocked sedan must signal after braking.");
            bool pressed = false;
            float waiting = car.Driver.Distance;
            for (int tick = 0; tick < 420; tick++)
            {
                traffic.Advance(.05f);
                if (!pressed && car.Feedback.HornReach >= .99f)
                {
                    yield return null;
                    var rig = car.Person.Rig;
                    var hand = rig.HandPose.GetAnatomicalFrame(false);
                    var palm = rig.RightHand.position + rig.RightHand.rotation * hand.PalmCentreInHand;
                    var hub = car.Registry.SteeringWheelPivot.position + car.Driver.SteeringWheelDriverSide * .016f;
                    Assert.That(Vector3.Distance(palm, hub), Is.LessThan(.025f), "The horn cue has a palm contact on the pad.");
                    Assert.That(car.Person.LeftGripDistance, Is.LessThan(.025f), "The other hand keeps its grip.");
                    if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
                    {
                        var shot = city.Camera.transform;
                        var previous = new Pose(shot.position, shot.rotation);
                        Vector3 view = car.Driver.transform.forward * 2.4f + Vector3.up * .8f;
                        shot.SetPositionAndRotation(hub + view, Quaternion.LookRotation(-view));
                        AreaCaptureFixture.CaptureCurrentCamera(city.Camera, "AmbientTraffic", "horn-contact", 1280, 720);
                        shot.SetPositionAndRotation(previous.position, previous.rotation);
                    }
                    pressed = true;
                }
                if (tick % 8 == 0) yield return null;
            }
            Assert.That(pressed, Is.True, "The hand must finish reaching the horn during a repeated cue.");
            Assert.That(car.Feedback.HornCount, Is.GreaterThan(firstCues));
            Assert.That(car.Driver.Distance, Is.EqualTo(waiting).Within(.06f), "No collision bypass after prolonged waiting.");
            Debug.Log("Ambient traffic: real hero held the sedan beyond the ride timeout.");

            var cameraFollow = city.Camera.GetComponent<PlayerCameraFollow>();
            cameraFollow.enabled = false;
            yield return TrafficFrame("day", 14 * 60);
            yield return TrafficFrame("night", 23 * 60);
            AdvanceRidgeClock(14 * 60);
            cameraFollow.enabled = true;

            city.Player.Motor.Teleport(crossing + Vector3.Cross(Vector3.up, direction).normalized * 4f +
                Vector3.up * PlayerFactory.GroundedRootOffset);
            Physics.SyncTransforms();
            for (int tick = 0; tick < 100; tick++)
            {
                traffic.Advance(.05f);
                if (tick % 4 == 0) yield return null;
            }
            Assert.That(car.Driver.Distance, Is.GreaterThan(waiting + 3f), "The sedan must resume when the person clears its lane.");
            Assert.That(car.Feedback.HornReach, Is.Zero, "The hand returns to the wheel once the lane clears.");

            float paused = car.Driver.Distance;
            Time.timeScale = 0f;
            traffic.AutoAdvance = true;
            for (int frame = 0; frame < 4; frame++) yield return null;
            Assert.That(car.Driver.Distance, Is.EqualTo(paused));
            Time.timeScale = 1f;

            // Verify the bus uses the new obstacle contributor, then restore the car.
            traffic.AutoAdvance = false;
            var bus = city.Bus.GetVehicle(0).Actor;
            bus.SampleAhead(10f, out var busAhead, out _);
            float saved = car.Driver.Distance;
            car.Driver.Begin(car.Plan.Path, car.Driver.Model.Profile, 0f,
                car.Plan.Length + Mathf.Repeat(car.Plan.Path.FindNearestDistance(busAhead), car.Plan.Length));
            var obstacle = CityBusObstacleState.Clear;
            traffic.AccumulateObstacle(bus, 35f, ref obstacle);
            Assert.That(obstacle.MustStop, Is.True, "The bus must see a sedan in its lane.");
            Assert.That(traffic.BlocksTruckSweep(new System.Collections.Generic.List<Vector3> { car.Hull.Centre }, 1.25f), Is.True);
            car.Driver.Begin(car.Plan.Path, car.Driver.Model.Profile, 0f, saved);
            Physics.SyncTransforms();
            city.Pedestrians.VehicleTraffic.Refresh();
            Assert.That(city.Pedestrians.VehicleTraffic.Blocks(car.Position, .35f), Is.True);
            float dormant = car.Driver.Distance;
            Assert.That(city.EnterDormant(), Is.True);
            for (int frame = 0; frame < 3; frame++) yield return null;
            Assert.That(car.Driver.Distance, Is.EqualTo(dormant));
            city.ResumeFromDormant();
            traffic.AutoAdvance = true;
            city.Player.Motor.SetInputEnabled(true);
            Debug.Log("Ambient traffic: bus/truck/walker occupancy, pause and dormancy checked; auditing every platform.");
            yield return VerifyEveryBusStopCanBeBoardedFromThePublicPavement();

            IEnumerator TrafficFrame(string name, int minute)
            {
                AdvanceRidgeClock(minute);
                Vector3 target = car.Position + Vector3.up * .9f;
                Vector3 view = -car.Driver.transform.right * 2f + car.Driver.transform.forward * 6f + Vector3.up * 1.4f;
                city.Camera.transform.SetPositionAndRotation(target + view, Quaternion.LookRotation(-view));
                for (int frame = 0; frame < 20; frame++) { traffic.Advance(.05f); yield return null; }
                if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
                {
                    AreaCaptureFixture.CaptureCurrentCamera(city.Camera, "AmbientTraffic", name, 1280, 720);
                    if (name == "night") VerifyRoadLight();
                }
            }

            void VerifyRoadLight()
            {
                var lensPose = new Pose(city.Camera.transform.position, city.Camera.transform.rotation);
                Vector3 eye = car.Position - car.Driver.transform.forward * 2f +
                    car.Driver.transform.right * 6f + Vector3.up * 5f;
                car.Plan.Path.Sample(car.Driver.Distance + car.Bounds.max.z + 4f, out var target, out _);
                city.Camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(target - eye));
                Texture2D lit = null, dark = null;
                try
                {
                    foreach (var beam in car.Beams) Assert.That(beam.enabled, Is.True);
                    AreaCaptureFixture.CaptureCurrentCamera(city.Camera, "AmbientTraffic", "night-road-lit", 1280, 720);
                    foreach (var beam in car.Beams) beam.enabled = false;
                    AreaCaptureFixture.CaptureCurrentCamera(city.Camera, "AmbientTraffic", "night-road-unlit", 1280, 720);
                    lit = Read("night-road-lit"); dark = Read("night-road-unlit");
                    float brightest = 0f;
                    for (float ahead = 2f; ahead <= 7f; ahead += 1f)
                    {
                        car.Plan.Path.Sample(car.Driver.Distance + car.Bounds.max.z + ahead, out var road, out _);
                        Vector3 uv = city.Camera.WorldToViewportPoint(road + Vector3.up * .015f);
                        Assert.That(uv.z, Is.Positive);
                        int x = Mathf.Clamp(Mathf.RoundToInt(uv.x * lit.width), 4, lit.width - 5);
                        int y = Mathf.Clamp(Mathf.RoundToInt(uv.y * lit.height), 4, lit.height - 5);
                        float difference = 0f;
                        for (int dx = -4; dx <= 4; dx++)
                        for (int dy = -4; dy <= 4; dy++)
                            difference += lit.GetPixel(x + dx, y + dy).grayscale - dark.GetPixel(x + dx, y + dy).grayscale;
                        brightest = Mathf.Max(brightest, difference / 81f);
                    }
                    Assert.That(brightest, Is.GreaterThan(.04f), "The actual road must receive visible light, beyond the glowing lenses.");
                    Debug.Log("Ambient traffic: dipped headlights illuminate the physical road; A/B frames checked.");
                }
                finally
                {
                    foreach (var beam in car.Beams) beam.enabled = true;
                    city.Camera.transform.SetPositionAndRotation(lensPose.position, lensPose.rotation);
                    if (lit != null) Object.DestroyImmediate(lit);
                    if (dark != null) Object.DestroyImmediate(dark);
                }

                Texture2D Read(string shot)
                {
                    var texture = new Texture2D(2, 2);
                    texture.LoadImage(System.IO.File.ReadAllBytes(System.IO.Path.Combine(
                        System.IO.Directory.GetCurrentDirectory(), "Captures", "AmbientTraffic", shot + ".png")));
                    return texture;
                }
            }
        }
    }
}
