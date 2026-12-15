using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using BarPromenade.Tests.Infrastructure;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;

namespace BarPromenade.Tests.PlayMode
{
    public sealed partial class AreaCaptureFixture
    {
        [UnityTest, Timeout(480000)]
        [Explicit("Measured contacts, solid boundaries and round trips in City. Review the addressed views.")]
        public IEnumerator CityLocationIntegrity() => CaptureCityLocalAcceptance(InspectCity);

        private static IEnumerator InspectCity(CityGameRoot city)
        {
            var audit = new LocationIntegrity();
            int interval = OnDemandRendering.renderFrameInterval;
            var motor = city.Player.Motor;
            var world = city.World;
            var yard = world.OpenAreaDecorationPlan;
            var site = yard.HomeYardSite.Value;
            var center = site.RingCenter;
            var frames = new List<Shot>();
            try
            {
                OnDemandRendering.renderFrameInterval = 12;
                yield return Stage("yard", Yard());
                yield return Stage("wheelchair", ReviewBarYardCircuit(city));
                yield return Stage("seat", Sit());
                yield return Stage("street joints", Joints());
                yield return Stage("streets", Streets());
                yield return Stage("residential", Housing());
                yield return Stage("river", River());
                yield return Stage("coast", WalkRentalReturn(city, world.SeacoastPlan));
                yield return Stage("work", Work());
                yield return Stage("ridge", Ridge());
                yield return Stage("edge", Edge());
                yield return Stage("views", Views());
            }
            finally
            {
                motor.CancelInteractionPoseMove();
                OnDemandRendering.renderFrameInterval = interval;
                CityWetSurfaceRegistry.SetImmediate(0f);
                Debug.Log($"INTEGRITY seed={city.Layout.Seed} samples={audit.Samples} findings={audit.Issues.Count}");
                foreach (string issue in audit.Issues) Debug.Log("INTEGRITY FINDING " + issue);
            }
            Assert.That(audit.Issues, Is.Empty, string.Join("\n", audit.Issues.Take(20)));

            // Finish independent areas even when a specific route is broken. Never swallow a failed check.
            IEnumerator Stage(string name, IEnumerator check)
            {
                Debug.Log("INTEGRITY checking " + name);
                int failures = audit.Issues.Count;
                using var release = check as IDisposable;
                while (true)
                {
                    bool more;
                    try { more = check.MoveNext(); }
                    catch (Exception error)
                    {
                        audit.Check(false, name, motor.transform.position, error.ToString());
                        break;
                    }
                    if (!more) break;
                    if (check.Current is IEnumerator child)
                        yield return Stage(name + "/step", child);
                    else yield return check.Current;
                }
                Debug.Log($"INTEGRITY finished {name} findings={audit.Issues.Count - failures}");
            }

            IEnumerator Yard()
            {
                InspectYardGeometry(city, audit);
                float radius = site.RingRadius * .56f;
                // Each side must be a real two-way walk, not merely reachable XZ points.
                foreach (int side in new[] { -1, 1 })
                {
                    var path = new List<Vector3>();
                    for (int i = 0; i <= 8; i++)
                    {
                        float a = Mathf.PI * i / 8f;
                        path.Add(center + new Vector3(side * Mathf.Sin(a), 0f, Mathf.Cos(a)) * radius);
                    }
                    yield return RoundTrip("tree " + side, path);
                }
                foreach (var part in yard.Descriptors.Where(d =>
                    d.Kind == CityOpenAreaDecorationKind.YardBottle || d.Kind == CityOpenAreaDecorationKind.YardChildToy ||
                    d.StableId.EndsWith("-bench-seat") || d.StableId.EndsWith("-carpet-frame-header") ||
                    d.StableId.EndsWith("-bin-body") || d.StableId.EndsWith("-dead-lamp-post")))
                {
                    Vector3 target = part.Bounds.center;
                    float distance = part.Kind == CityOpenAreaDecorationKind.YardDeadLamp ? 4.1f :
                        part.Kind == CityOpenAreaDecorationKind.YardCarpetFrame ? 3.2f : 2.1f;
                    if (part.Kind == CityOpenAreaDecorationKind.YardCarpetFrame) target.y -= .78f;
                    Vector3 eye = FindLocalDetailEye(city, target, center - target, distance);
                    frames.Add(Shot.At(part.StableId, eye, target, 66f));
                }
                var light = yard.YardSpotlight.Value;
                var yardEye = FindLocalDetailEye(city, center, Vector3.left, 2.7f);
                frames.Add(Shot.At("yard-light", yardEye, light.MountPosition));
            }

            IEnumerator Sit()
            {
                var seat = city.BenchSits.Single(s => s.Plan.Id == CityBenchSitPlan.HomeYardBenchId);
                var plan = seat.Plan;
                var face = Vector3.ProjectOnPlane(center - plan.FloorPosition, Vector3.up).normalized;
                Assert.That(Vector3.Dot(face, plan.EntryRotation * Vector3.forward), Is.GreaterThan(.99f));
                var start = plan.EntryRootPosition + plan.ApproachDirection * .65f;
                motor.Teleport(start);
                yield return null;
                yield return WalkChurchGardenLeg(motor, plan.EntryRootPosition - Vector3.up * PlayerFactory.GroundedRootOffset, "approach bench");
                Assert.That(seat.CanInteract(city.Player.Interactor), Is.True);
                seat.Interact(city.Player.Interactor);
                for (int i = 0; i < 120 && !seat.IsSeated; i++) yield return null;
                Assert.That(seat.IsSeated, Is.True);
                Assert.That(seat.RequestExit(), Is.True);
                for (int i = 0; i < 120 && seat.OwnsActiveInteraction; i++) yield return null;
                Assert.That(seat.OwnsActiveInteraction, Is.False);
                Assert.That(Vector3.Distance(motor.transform.position, plan.EntryRootPosition), Is.LessThan(.09f));
                motor.SetInputEnabled(false);
                yield return WalkChurchGardenLeg(motor, start - Vector3.up * PlayerFactory.GroundedRootOffset, "leave bench");
            }

            IEnumerator Joints()
            {
                var system = world.Root.GetComponent<CityGroundSurfaceSystem>();
                AssertCityStreetJointCoverage(city, system);
                foreach (var sector in system.GetComponentsInChildren<MeshCollider>(true))
                {
                    if (!sector.enabled || !sector.name.StartsWith("Ground sector", StringComparison.Ordinal)) continue;
                    var visible = sector.GetComponent<MeshFilter>();
                    audit.Check(visible != null && sector.sharedMesh != null && visible.sharedMesh == sector.sharedMesh,
                        sector.name, sector.bounds.center, "render and collision surfaces differ");
                }
                yield break;
            }

            IEnumerator Streets()
            {
                var survey = CityVerticalTraversalAudit.Create(city.Layout);
                Assert.That(survey.Transitions, Is.Not.Empty);
                Assert.That(survey.RoadReachableCells, Is.Not.Empty);
                // The raw terrain graph includes closed boundaries. Preserve the candidates separately
                // from confirmed failures on public paths, as in CityAuditProbeTests.RunE.
                foreach (var transition in survey.Transitions.Where(t => !t.IsAuthorized))
                    Debug.Log($"INTEGRITY terrain candidate {transition.Classification} {transition.Kind} " +
                        $"{transition.AreaId} cell={transition.Cell} {transition.StartWorldXZ:F2} to " +
                        $"{transition.EndWorldXZ:F2} delta={transition.MaximumStepDelta:F3} m");
                foreach (var defect in survey.Defects.Where(d => d.Type == CityVerticalTraversalDefectType.DisconnectedFromRoad))
                    audit.Check(false, defect.AreaId, city.Layout.GetGridWorldPosition(defect.Cell), "disconnected from road");
                foreach (var line in city.BusPlans)
                foreach (var stop in line.Stops)
                {
                    Assert.That(localAcceptanceStreets.TryGetStopCrossing(stop.Id, out var zebra), Is.True, stop.Id);
                    foreach (Vector3 point in zebra.WalkPath)
                        ProbeLane(stop.Id, point, .12f);
                }
                foreach (var gate in city.Layout.Park.Gates)
                {
                    var normal = gate.OutwardNormal;
                    var passage = new[] { gate.Center + normal * 1.3f, gate.Center, gate.Center - normal * 1.3f };
                    for (int i = 0; i < passage.Length; i++)
                        if (localAcceptanceStreets.SupportPlan.TrySampleTop(new Vector2(passage[i].x, passage[i].z),
                            out float top, out _)) passage[i].y = top;
                    yield return RoundTrip("park " + gate.Id, passage);
                }
            }

            IEnumerator Housing()
            {
                var courts = world.ResidentialCourtyards.Courts;
                Assert.That(courts, Is.Not.Empty);
                foreach (var court in courts)
                {
                    foreach (var point in court.ConnectionPath.Concat(court.CirculationSpine).Distinct())
                        ProbeLane(court.StableId, point, .15f);
                    var gate = court.CirculationSpine[0];
                    // Check the stored route against the physical pavement, without regrading the probe.
                    ProbeLane(court.StableId + " pavement", gate, LocationIntegrity.Floor);
                    if (court.CirculationSpine.Count > 1)
                    {
                        var next = court.CirculationSpine[1];
                        Vector3 inside = Vector3.MoveTowards(gate, next, 1f);
                        var xz = new Vector2(inside.x, inside.z);
                        if (CityBuildingEntrancePlan.TrySampleCachedTop(city.Layout, xz, out float top) ||
                            TryReplanningSurfaceTop(city.Layout, localAcceptanceStreets, xz, out top)) inside.y = top;
                        yield return RoundTrip(court.StableId + " gate", new[] { gate, inside });
                    }
                    foreach (var prop in court.Props)
                    {
                        if (prop.Kind != CityResidentialCourtyardPropKind.UtilityShelter) continue;
                        Transform shelter = world.ResidentialCourtyardRoot.transform.Find(prop.StableId);
                        var steel = shelter.GetComponentsInChildren<MeshFilter>(true)
                            .Single(f => f.name.StartsWith("UtilityBoltedSupports", StringComparison.Ordinal));
                        var feet = PlacedVertices(steel).Select(v => (world: v, local: shelter.InverseTransformPoint(v)))
                            .Where(p => p.local.y < .15f).ToArray();
                        for (int foot = 0; foot < 4; foot++)
                        for (int corner = 0; corner < 4; corner++)
                        {
                            // The underside is inset 9 mm from the 190 mm plate's outer bevel.
                            float x = ((foot & 1) == 0 ? -1.12f : 1.12f) + ((corner & 1) == 0 ? -.086f : .086f);
                            float z = ((foot & 2) == 0 ? -.49f : .49f) + ((corner & 2) == 0 ? -.086f : .086f);
                            var near = feet.Where(p => Mathf.Abs(p.local.x - x) < .012f && Mathf.Abs(p.local.z - z) < .012f)
                                .OrderBy(p => p.local.y).ToArray();
                            string label = prop.StableId + " foot " + foot + "/" + corner;
                            if (near.Length == 0) audit.Check(false, label, prop.World(new Vector3(x, 0, z)), "missing foot");
                            else audit.Support(label, near[0].world, Vector3.up, GroundSector);
                        }
                    }
                }
                var buildings = UnityEngine.Object.FindObjectsByType<CityBuildingAssetRegistry>();
                foreach (var lot in city.Layout.BuildingLots.Where(l => l.IsOrdinaryBuilding && l.HasRoadFrontage))
                {
                    var front = lot.DoorPosition + Vector3.up * CityFacadeGrid.MassBaseElevation;
                    var registry = buildings.FirstOrDefault(r => r.District == lot.District &&
                        Vector3.Distance(r.FrontAnchor.position, front) <= .02f);
                    audit.Check(registry != null, "building " + lot.Cell, front, "missing facade");
                    if (registry == null) continue;
                    var pose = CityBuildingPrototypePlacement.ResolveCityPose(lot, registry);
                    Bounds expected = CityBuildingPrototypePlacement.TransformBounds(registry.LocalBounds, pose);
                    Bounds actual = registry.Parts[0].Renderer.bounds;
                    foreach (var part in registry.Parts) actual.Encapsulate(part.Renderer.bounds);
                    audit.Box("building " + lot.Cell, actual, expected);
                }
                yield return RoundTrip("court", courts.First(c => c.ConnectionPath.Count > 1).ConnectionPath);
            }

            IEnumerator River()
            {
                Transform river = world.RiverRoot.transform;
                AssertRiverConstructionKit(city, river);
                AssertRiverRoutes(city, river);
                var bridge = city.Layout.River.Bridges.Single(b => b.Definition.Role == CityBridgeRole.ParkFootbridge);
                Rect span = bridge.SpanBounds;
                float y = bridge.AverageY + CityStreetSurfacePlanner.RoadTop;
                yield return RoundTrip("timber", new[] { new Vector3(span.xMin - .6f, y, span.center.y),
                    new Vector3(span.xMax + .6f, y, span.center.y) });
            }

            IEnumerator Work()
            {
                var plant = CityCanneryPlan.Create(city.Layout);
                Vector3 Aisle(float z) => plant.World(new Vector3(-1.1f,
                    Mathf.Abs(z) > 7f ? CityCanneryPlan.YardTop : CityCanneryPlan.FloorTop, z));
                frames.Add(Shot.At("cannery-aisle", Aisle(-8) + Vector3.up * EyeHeight, Aisle(-2) + Vector3.up));
                yield return RoundTrip("cannery", new[] { Aisle(-8), Aisle(0), Aisle(8) });
                var road = world.PortPlan.Access;
                var shoulder = new List<Vector3>();
                foreach (var sample in road.RoadSamples)
                {
                    Vector3 point = road.World(sample.center + sample.right * (sample.halfWidth - .65f));
                    if (road.TrySampleTop(new Vector2(point.x, point.z), out float top)) point.y = top;
                    ProbeLane("port road", point, .1f);
                    shoulder.Add(point);
                }
                yield return RoundTrip("port road", shoulder);
            }

            IEnumerator Ridge()
            {
                var hill = CityHillsideAccessPlan.ForLayout(city.Layout);
                Assert.That(hill.Passages, Is.Not.Empty);
                foreach (var stair in hill.AllStairs)
                    foreach (var floor in stair.Floors) ProbeLane(stair.Id, floor.Center, .2f);
                foreach (var stair in hill.Passages)
                {
                    var route = stair.RouteWorld;
                    frames.Add(Shot.At(stair.Id, route[0] + Vector3.up * EyeHeight, route[1] + Vector3.up));
                    yield return RoundTrip(stair.Id, route);
                }
            }

            IEnumerator Edge()
            {
                foreach (var yardEdge in world.FringeYardPlan.Yards)
                {
                    Vector3 at = yardEdge.Access.Center, outward = yardEdge.Access.OutwardNormal;
                    frames.Add(Shot.At(yardEdge.StableId, at - outward * 1.5f + Vector3.up * EyeHeight,
                        at + outward * 4f));
                    yield return RoundTrip(yardEdge.StableId, new[] { at - outward * 1.2f, at + outward * 1.2f });
                }
                var east = world.EastExitPlan;
                Assert.That(east.IsEnabled, Is.True);
                var end = east.CheckpointPosition - east.RoadAxis * 2f;
                frames.Add(Shot.At("east-post", end - east.RoadAxis * 4 + Vector3.up * EyeHeight, east.CheckpointPosition + Vector3.up));
                yield return RoundTrip("east", new[] { east.ApproachStart, end });
            }

            IEnumerator Views()
            {
                var joints = new List<Shot>();
                AddCityJointAuditShots(city, joints);
                frames.AddRange(joints.Where(s => s.Name.StartsWith("ground-joints-audit-", StringComparison.Ordinal)));
                foreach (bool rain in new[] { false, true })
                {
                    if (rain)
                    {
                        GameSessionState.AdvanceGameTime((float)((22 * 60 - GameSessionState.GameTimeOfDayMinutes) /
                            GameTimeState.GameMinutesPerRealSecond));
                        city.DayNight.ApplyCurrentTime(true);
                        city.Rain.SetIntensity(1f);
                        CityWetSurfaceRegistry.SetImmediate(1f);
                    }
                    foreach (Shot shot in frames)
                    {
                        motor.Teleport(shot.Position - Vector3.up * (EyeHeight - PlayerFactory.GroundedRootOffset));
                        PoseLocalAcceptanceCamera(city, shot.Position, shot.Target, shot.FieldOfView);
                        city.Visibility.Refresh(true);
                        for (int i = 0; i < 4; i++) yield return null;
                        CaptureCurrentCamera(city.Camera, "CityIntegrity", (rain ? "rain-" : "day-") + shot.Name, 960, 540);
                    }
                }
            }

            void ProbeLane(string id, Vector3 point, float range)
            {
                audit.Check(world.WalkableArea.Contains(point, motor.GetComponent<CharacterController>().radius),
                    id, point, "outside hero mask");
                bool At(Vector3 p, out RaycastHit hit) => audit.Surface(p, Vector3.up, range,
                    c => range <= LocationIntegrity.Floor ? GroundSector(c) :
                        !c.transform.IsChildOf(motor.transform) && !c.GetComponentInParent<DefaultNpcAppearance>(), out hit);
                var delta = new Vector3(.0014f, 0f, .0014f);
                if (At(point, out _) || At(point + delta, out var a) && At(point - delta, out var b) &&
                    Mathf.Abs(a.point.y - b.point.y) <= LocationIntegrity.Floor)
                {
                    audit.Check(true, id, point, string.Empty);
                    return;
                }
                var nearby = Physics.RaycastAll(point + Vector3.up * 1.5f, Vector3.down, 3f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                audit.Check(false, id, point, $"no floor within {range:F3} m, hits " +
                    string.Join(", ", nearby.Select(h => $"{h.collider.name}@{h.point.y:F4}")));
            }

            IEnumerator RoundTrip(string id, IReadOnlyList<Vector3> path)
            {
                Assert.That(path.Count, Is.GreaterThan(1), id);
                Debug.Log("INTEGRITY walking " + id);
                motor.Teleport(path[0] + Vector3.up * PlayerFactory.GroundedRootOffset);
                Physics.SyncTransforms();
                yield return null;
                try
                {
                    for (int i = 1; i < 2 * path.Count - 1; i++)
                    {
                        int k = i < path.Count ? i : 2 * path.Count - 2 - i;
                        Vector3 goal = path[k] + Vector3.up * PlayerFactory.GroundedRootOffset;
                        bool reached = false;
                        int steps = 65 + Mathf.CeilToInt(Vector3.Distance(goal, motor.transform.position) * 8f);
                        for (int step = 0; step < steps && !reached; step++)
                        {
                            reached = motor.MoveTowardsApproachWaypoint(goal, .07f, Time.deltaTime);
                            if (motor.InteractionPoseMoveStalled) break;
                            yield return null;
                        }
                        Vector3 at = motor.transform.position;
                        if (!reached || Mathf.Abs(at.y - goal.y) > .32f)
                        {
                            Vector3 delta = Vector3.ProjectOnPlane(goal - at, Vector3.up).normalized;
                            var hits = Physics.CapsuleCastAll(at + Vector3.up * .38f, at + Vector3.up * 1.35f,
                                motor.GetComponent<CharacterController>().radius, delta, 1f, Physics.DefaultRaycastLayers,
                                QueryTriggerInteraction.Ignore);
                            audit.Check(false, id, at, $"blocked or wrong floor toward {goal:F3} " +
                                string.Join(", ", hits.Select(h => h.collider.name)));
                            yield break;
                        }
                    }
                }
                finally { motor.CancelInteractionPoseMove(); }
            }
        }
    }
}
