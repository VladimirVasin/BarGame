using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace BarPromenade.Tests.PlayMode
{
    public sealed partial class CityTerracePilotPlayModeTests
    {
        [UnityTest, Timeout(150000)]
        public IEnumerator LiveCity_StreetEncountersRespectSightPaceAndRelease()
        {
            var wary = new StreetEncounter();
            var late = new StreetEncounter();
            wary.Advance(.1f, StreetTemperament.Cautious, .6f, 3f, -.1f, 2.7f, 0f, .68f, 0f, 0f, false);
            late.Advance(.1f, StreetTemperament.Distracted, .6f, 3f, -.1f, 2.7f, 0f, .68f, 0f, 0f, false);
            Assert.That(wary.Margin, Is.GreaterThan(late.Margin));
            Assert.That(wary.PassingSide, Is.EqualTo(1));
            wary.Advance(.1f, StreetTemperament.Cautious, .6f, 1.4f, .19f, 3f, .52f, .68f, 0f, 0f, false);
            Assert.That(wary.Hesitating, Is.True);
            Assert.That(wary.PassingSide, Is.EqualTo(-1));
            for (int i = 0; i < 10; i++)
                wary.Advance(.1f, StreetTemperament.Cautious, .6f, 1f, -.15f, 2f, -.52f, .68f, 0f, 0f, false);
            Assert.That(wary.Hesitating, Is.False);
            Assert.That(wary.PassingSide, Is.EqualTo(-1), "Mirrored dodges must not oscillate.");
            late.Advance(.1f, StreetTemperament.Distracted, .6f, -1.8f, .30f, -4f, 0f, .68f, 0f, 0f, false);
            Assert.That(late.Looking && late.Margin > 0f, Is.True, "Overtaking on the right.");
            Assert.That(late.Brake, Is.Zero);

            Assert.That(GameSessionState.TryStartGameTimeAt(14 * 60), Is.True);
            yield return LoadProductionCity();
            var director = city.Pedestrians;
            var motor = city.Player.Motor;
            var plan = city.PedestrianPlan;
            var camera = city.Camera;
            var follow = camera.GetComponent<PlayerCameraFollow>();
            var original = new Pose(camera.transform.position, camera.transform.rotation);
            director.AutomaticUpdatesSuspended = true;
            director.enabled = false;
            director.enabled = true;
            follow.enabled = false;
            GameObject wall = null;
            try
            {
                var actor = director.Actors[0];
                CityPedestrianLink road = null;
                Vector3 centre = default, forward = default;
                foreach (var link in plan.Links)
                {
                    if (link.Kind != CityPedestrianLinkKind.Sidewalk) continue;
                    Vector3 a = plan.Nodes[link.FirstNodeIndex].Position;
                    Vector3 b = plan.Nodes[link.SecondNodeIndex].Position;
                    if (Mathf.Abs(b.y - a.y) > .15f || (b - a).sqrMagnitude < 36f) continue;
                    centre = (a + b) * .5f;
                    forward = Vector3.ProjectOnPlane(b - a, Vector3.up).normalized;
                    if (!city.World.WalkableArea.Contains(centre, .48f) ||
                        !city.World.WalkableArea.Contains(centre + forward * 2f, .36f) ||
                        Physics.CheckBox(centre + Vector3.up, new Vector3(.55f, .8f, 2.5f),
                            Quaternion.LookRotation(forward), Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
                    // A single-file strip triggers retreat to a turnout. This
                    // case needs a full shoulder along the actual surveyed path.
                    actor.PrepareSpawn(plan, new CityPedestrianSpawnAnchor("street pass", centre,
                        link.FirstNodeIndex, link.SecondNodeIndex), link.SecondNodeIndex,
                        CityResidentWorld.WalkingSpeed, 1f, 0f, 0, 31u);
                    if (actor.TryGetPassingFrame(out var mid, out var tangent) &&
                        (mid - centre).sqrMagnitude < .01f && Vector3.Dot(tangent, forward) > .998f &&
                        (actor.CanWalkPassingLane(.9f, 1.9f) || actor.CanWalkPassingLane(-.9f, 1.9f) ||
                         actor.CanWalkPassingLane(.73f, 1.9f, true, director.VehicleTraffic) ||
                         actor.CanWalkPassingLane(-.73f, 1.9f, true, director.VehicleTraffic)))
                    {
                        road = link;
                        break;
                    }
                    actor.ReleasePresentation(director.transform);
                }
                Assert.That(road, Is.Not.Null, "A level two-abreast sidewalk is required.");
                var model = CityPedestrianDefaultNpcBody.Create(actor.transform, DefaultNpcPopulation.PedestrianId(0),
                    CityPedestrianResources.LoadStreetClipDonor());
                var visual = model.gameObject.AddComponent<CityPedestrianPresentation>();
                visual.Initialize(model);
                int to = road.SecondNodeIndex;
                actor.BindPresentation(visual);
                actor.SetResidentDestination(to, director.Residents.DistancesTo(to));
                actor.transform.rotation = Quaternion.LookRotation(forward);
                motor.Teleport(centre + forward * 2.2f + Vector3.up * PlayerFactory.GroundedRootOffset);
                motor.transform.rotation = Quaternion.LookRotation(-forward);
                Physics.SyncTransforms();
                yield return null;
                var space = director.PersonalSpace;
                wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
                wall.transform.SetPositionAndRotation(centre + forward + Vector3.up, Quaternion.LookRotation(forward));
                wall.transform.localScale = new Vector3(2f, 2f, .1f);
                Physics.SyncTransforms();
                space.SetTravel(-forward * 3.5f);
                space.Advance(.1f);
                Assert.That(visual.CanSeeStreetHero, Is.False);
                Assert.That(visual.Pass.Margin, Is.Zero);
                wall.SetActive(false);
                Physics.SyncTransforms();
                for (int i = 0; i < 5; i++)
                {
                    space.Advance(FrameSeconds);
                    visual.UpdateStreetAttention(director.ResolveHeroFocus(), director);
                    visual.Advance(FrameSeconds, false);
                }
                Assert.That(visual.CanSeeStreetHero && visual.IsAttendingToHero, Is.True);
                Assert.That(visual.Pass.Brake, Is.GreaterThan(.3f));
                Assert.That(visual.Pass.Margin, Is.Positive);
                Assert.That(space.ActiveActor, Is.Null, "A sober pass cannot seize the body.");
                float brake = visual.Pass.Brake;
                using (GameTimeScaleRuntime.AcquirePause())
                {
                    space.SetTravel(Vector3.zero);
                    space.Advance(.3f);
                    Assert.That(visual.Pass.Brake, Is.EqualTo(brake));
                }

                Vector3 right = Vector3.Cross(Vector3.up, forward);
                Vector3 start = actor.Position;
                float greatestOffset = 0f;
                for (int frame = 0; frame < 36; frame++)
                {
                    director.Advance(FrameSeconds);
                    motor.MoveTowardsApproachWaypoint(centre - forward * 2f +
                        Vector3.up * PlayerFactory.GroundedRootOffset, .025f, FrameSeconds);
                    greatestOffset = Mathf.Max(greatestOffset, Mathf.Abs(Vector3.Dot(actor.Position - start, right)));
                    if (frame == 8 || frame == 16)
                    {
                        Vector3 target = (actor.Position + motor.transform.position) * .5f + Vector3.up;
                        Vector3 view = right * 3.3f + forward * 1.5f + Vector3.up * .7f;
                        if (Physics.Linecast(target, target + view, CityPedestrianCollision.NonPedestrianMask,
                            QueryTriggerInteraction.Ignore)) view -= right * 6.6f;
                        camera.transform.SetPositionAndRotation(target + view, Quaternion.LookRotation(-view));
                        yield return null;
                        if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
                            AreaCaptureFixture.CaptureCurrentCamera(camera, "StreetEncounter", "sober-" + frame, 1280, 720);
                    }
                }
                Assert.That(greatestOffset, Is.GreaterThan(.18f), "The resident actually steps aside.");
                Assert.That(Vector3.Dot(actor.Position - motor.transform.position, forward), Is.Positive,
                    $"The two physical bodies must pass. Walker {actor.Position}, hero {motor.transform.position}, " +
                    $"offset {greatestOffset}, retreat {actor.IsPassingRetreat}, state {actor.MotionState}.");
                motor.Teleport(centre + right * 7f + Vector3.up * PlayerFactory.GroundedRootOffset);
                director.Advance(FrameSeconds);
                Assert.That(visual.Pass.PassingSide, Is.Zero);
                Assert.That(visual.IsAttendingToHero, Is.False);
                Assert.That(actor.TargetNodeIndex, Is.EqualTo(to));
                Assert.That(space.PushCount, Is.Zero);
            }
            finally
            {
                if (wall) Object.Destroy(wall);
                camera.transform.SetPositionAndRotation(original.position, original.rotation);
                follow.enabled = true;
                director.AutomaticUpdatesSuspended = false;
            }
        }
    }
}
