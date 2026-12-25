using System;
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace BarPromenade.Tests.PlayMode
{
    public sealed class CityStreetChildAssetsSetup : IPrebuildSetup
    {
        public void Setup()
        {
#if UNITY_EDITOR
            const string assembly = ", BarPromenade.Editor";
            Type.GetType("BarPromenade.Editor.CityFairChildActionAssetSetup" + assembly, true)
                .GetMethod("BuildOrThrow", Type.EmptyTypes).Invoke(null, null);
            Type.GetType("BarPromenade.Editor.CityStreetChildAssetSetup" + assembly, true)
                .GetMethod("BuildGirlsOrThrow", Type.EmptyTypes).Invoke(null, null);
#endif
        }
    }

    public sealed partial class AreaCaptureFixture
    {
        [UnityTest]
        [Timeout(180000)]
        public IEnumerator CityAmbientAdultNoticesHeroBesidePathAndClosesForShove()
        {
            GameSessionState.BeginNewGame();
            GameSessionState.PrepareHomeReturn();
            GameSessionState.TryStartGameTimeAt(12 * 60);
            yield return SceneManager.LoadSceneAsync(SceneIds.City, LoadSceneMode.Single);
            var city = Object.FindAnyObjectByType<CityGameRoot>();
            Assert.That(city, Is.Not.Null);
            float deadline = Time.realtimeSinceStartup + TimeoutSeconds * 2f;
            while (!city.IsInitialized && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(city.IsInitialized, Is.True);
            var street = city.AmbientPedestrians;
            var personal = city.Pedestrians.PersonalSpace;
            CityPedestrianPresentation walker = null;
            deadline = Time.realtimeSinceStartup + 15f;
            while (walker == null && Time.realtimeSinceStartup < deadline)
            {
                for (int i = 0; i < CityAmbientPedestrians.MaximumActive; i++)
                {
                    var candidate = street.EncounterAdult(i, out _);
                    if (candidate == null || !candidate.PrefersShove || !candidate.IsMoving || candidate.GreetingPartner != null) continue;
                    walker = candidate;
                    break;
                }
                if (walker == null) yield return null;
            }
            Assert.That(walker, Is.Not.Null);
            Assert.That(walker.Registry.PersonalSpaceGuardClip, Is.Not.Null);
            Assert.That(walker.Registry.PersonalSpaceShoveClip, Is.Not.Null);
            float mild = 0f;
            foreach (int level in new[] { 75, 100 })
            {
                GameSessionState.UpdateDrinkingProgress(level, DrinkId.RedWine, 4);
                var feet = walker.transform.position - walker.transform.forward * 1.65f + walker.transform.right * .1f;
                city.Player.Motor.Teleport(feet + Vector3.up * PlayerFactory.GroundedRootOffset);
                deadline = Time.realtimeSinceStartup + 4f;
                yield return null;
                while ((Mathf.Abs(walker.StreetShoulderTurn) < 1f || personal.PassingMargin(walker) <= mild) &&
                    Time.realtimeSinceStartup < deadline) yield return null;

                float room = personal.PassingMargin(walker);
                Assert.That(room, Is.GreaterThan(mild));
                Assert.That(Mathf.Abs(walker.StreetShoulderTurn), Is.GreaterThan(1f));
                if (level == 75) mild = room;
                Vector3 centre = (walker.transform.position + city.Player.GameObject.transform.position) * .5f;
                Camera camera = city.Camera;
                Vector3 eye = centre + walker.transform.right * 2.6f + walker.transform.forward + Vector3.up * 1.55f;
                Vector3 oldEye = camera.transform.position;
                Quaternion oldRotation = camera.transform.rotation;
                try
                {
                    camera.transform.position = eye;
                    camera.transform.LookAt(centre + Vector3.up * 1.05f);
                    CaptureCurrentCamera(camera, "CityDrunkEncounter", "passing-" + level, 960, 720);
                }
                finally { camera.transform.SetPositionAndRotation(oldEye, oldRotation); }
            }

            // Enter beside the walker, outside arm’s reach. The player stays still.
            int pushes = personal.PushCount;
            city.Player.Motor.Teleport(walker.transform.position + walker.transform.forward * 1.23f +
                Vector3.up * PlayerFactory.GroundedRootOffset);
            Vector3 beforePush = city.Player.GameObject.transform.position;
            Vector3 beforeStep = walker.transform.position;
            bool sawAmbientAction = false;
            float furthestSample = 0f;
            float gapAtSample = 0f;
            bool readyAtSample = false;
            deadline = Time.realtimeSinceStartup + 8f;
            while (personal.PushCount == pushes && Time.realtimeSinceStartup < deadline)
            {
                if (personal.IsHolding(walker) && walker.AuthoredActionClip != null)
                {
                    sawAmbientAction = true;
                    if (personal.Elapsed >= furthestSample)
                    {
                        furthestSample = personal.Elapsed;
                        gapAtSample = Vector3.Distance(city.Player.Motor.transform.position, walker.transform.position);
                        readyAtSample = personal.IsHeroAvailable;
                    }
                    Assert.That(walker.AuthoredActionClip, Is.SameAs(walker.Registry.PersonalSpaceShoveClip));
                }
                yield return null;
            }
            Assert.That(sawAmbientAction, Is.True, $"Walker {walker.transform.position}, hero {city.Player.Motor.transform.position}, " +
                $"hero ready {personal.IsHeroAvailable}, focus {personal.Focus.Body}, held {personal.IsHolding(walker)}, pushes {personal.PushCount}");
            Assert.That(personal.PushCount, Is.EqualTo(pushes + 1),
                $"Last clip sample {furthestSample:F3}s, distance {gapAtSample:F3} m, hero ready {readyAtSample}, " +
                $"stage {GameSessionState.IntoxicationLevel}, walker travel {Vector3.Distance(beforeStep, walker.transform.position):F3} m.");
            Assert.That(Vector3.Distance(beforeStep, walker.transform.position), Is.GreaterThan(.2f));
            Vector3 away = Vector3.ProjectOnPlane(beforePush - walker.transform.position, Vector3.up).normalized;
            deadline = Time.realtimeSinceStartup + 2f;
            while (Vector3.Dot(city.Player.GameObject.transform.position - beforePush, away) < .18f &&
                Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(Vector3.Dot(city.Player.GameObject.transform.position - beforePush, away), Is.GreaterThanOrEqualTo(.18f));
            Assert.That(personal.IsHolding(walker), Is.True, "The shover remains planted as the hero recoils.");
        }

        [UnityTest]
        [Timeout(180000)]
        public IEnumerator CityAdultScoldsAndBacksAwayFacingTheHero()
        {
            GameSessionState.BeginNewGame();
            GameSessionState.PrepareHomeReturn();
            GameSessionState.TryStartGameTimeAt(12 * 60);
            yield return SceneManager.LoadSceneAsync(SceneIds.City, LoadSceneMode.Single);
            var city = Object.FindAnyObjectByType<CityGameRoot>();
            float deadline = Time.realtimeSinceStartup + TimeoutSeconds * 2f;
            while (!city.IsInitialized && Time.realtimeSinceStartup < deadline) yield return null;
            var street = city.AmbientPedestrians;
            CityPedestrianPresentation body = null;
            deadline = Time.realtimeSinceStartup + 25f;
            while (!body && Time.realtimeSinceStartup < deadline)
            {
                for (int i = 0; i < CityAmbientPedestrians.MaximumActive; i++)
                {
                    var next = street.EncounterAdult(i, out _);
                    if (next != null && !next.PrefersShove && next.IsMoving && next.GreetingPartner == null)
                    { body = next; break; }
                }
                if (!body) yield return null;
            }
            Assert.That(body, Is.Not.Null, "An argumentative adult is walking in the daytime cast.");
            Vector3 start = body.transform.position, forward = body.transform.forward;
            var motor = city.Player.Motor;
            var home = motor.transform.position;
            int pushes = city.Pedestrians.PersonalSpace.PushCount;
            GameSessionState.UpdateDrinkingProgress(96, DrinkId.RedWine, 4);
            motor.Teleport(start - forward * 1.45f + Vector3.up * PlayerFactory.GroundedRootOffset);
            bool spoke = false;
            deadline = Time.realtimeSinceStartup + 8f;
            while (Time.realtimeSinceStartup < deadline)
            {
                spoke |= city.PedestrianInsults.ActivePresentation == body;
                if (spoke && body.IsScolding && Vector3.Dot(body.transform.position - start, forward) > .32f) break;
                yield return null;
            }
            Assert.That(spoke, Is.True, "Its own street bubble opened.");
            Assert.That(body.IsScolding, Is.True);
            Assert.That(Vector3.Dot(body.transform.position - start, forward), Is.GreaterThan(.32f));
            Assert.That(Vector3.Dot(body.transform.forward, -forward), Is.GreaterThan(.82f));
            Assert.That(city.Pedestrians.PersonalSpace.PushCount, Is.EqualTo(pushes));
            var camera = city.Camera;
            var eye = camera.transform.position;
            var rotation = camera.transform.rotation;
            try
            {
                Vector3 middle = (body.transform.position + motor.transform.position) * .5f;
                camera.transform.position = middle - body.transform.right * 2.4f + body.transform.forward * .65f + Vector3.up * 2f;
                camera.transform.LookAt(middle + Vector3.up);
                CaptureCurrentCamera(camera, "CityStreetReactions", "backstep", 960, 720);
            }
            finally { camera.transform.SetPositionAndRotation(eye, rotation); }
            motor.Teleport(home + Vector3.back * 8f);
            yield return null;
            yield return null;
            Assert.That(body.IsScolding, Is.False);
        }

        [TestCase(-2, 0f)]
        [TestCase(3, .65f)]
        [TestCase(7, -.45f)]
        public void FleeingChildPassesAnotherWalkerOnClearSide(int blockerId, float blockerSpeed)
        {
            Vector3 origin = new Vector3(5000, 50, 5000);
            var strip = Rect.MinMaxRect(origin.x - 1.65f, origin.z - 8f, origin.x + 1.65f, origin.z + 8f);
            var plan = new CityPedestrianPlan(1, 2, 3u, .35f,
                new[] { new CityPedestrianNode("s", origin + Vector3.back * 7f, false),
                    new CityPedestrianNode("n", origin + Vector3.forward * 7f, false) },
                new[] { new CityPedestrianLink("pavement", 0, 1, CityPedestrianLinkKind.Sidewalk) },
                Array.Empty<CityPedestrianSpawnAnchor>(), new[] { strip });
            var graph = new CityAmbientWalkPlan(plan);
            var pavement = new RoadWalkableArea(new[] { strip });
            var motion = new CityAmbientWalking(graph, pavement);
            var run = new CityAmbientWalking.Route(0, 1, 5f, true);
            Vector3 feet = graph.Sample(0, run.Along, out _);
            var people = new CityAmbientWalking.Contact[2];
            Vector3 other = origin;
            float widest = 0f;
            for (int i = 0; i < 120 && feet.z < other.z + 1f; i++)
            {
                other += Vector3.forward * (blockerSpeed * .05f);
                people[0] = new CityAmbientWalking.Contact(blockerId, other, .30f,
                    new CityAmbientWalking.Route(0, blockerSpeed >= 0f ? 1 : -1, 7f));
                people[1] = new CityAmbientWalking.Contact(-4, other + Vector3.right * .74f, .30f);
                motion.Advance(ref run, 5, feet, 2.2f, .05f, people, 2, out feet, out _, .12f, origin + Vector3.back * 4f);
                widest = Mathf.Max(widest, origin.x - feet.x);
                foreach (var peer in people)
                    Assert.That(Vector3.Distance(feet, peer.Feet), Is.GreaterThan(.54f));
                Assert.That(pavement.Contains(feet, CityAmbientWalking.Radius), Is.True);
            }
            Assert.That(widest, Is.GreaterThan(.55f));
            Assert.That(feet.z - other.z, Is.GreaterThanOrEqualTo(1f));
        }

        [UnityTest]
        [Timeout(180000)]
        public IEnumerator CityStreetChildRunsFromHeroAtBothStages()
        {
            GameSessionState.BeginNewGame();
            GameSessionState.PrepareHomeReturn();
            GameSessionState.TryStartGameTimeAt(12 * 60);
            yield return SceneManager.LoadSceneAsync(SceneIds.City, LoadSceneMode.Single);
            var city = Object.FindAnyObjectByType<CityGameRoot>();
            Assert.That(city, Is.Not.Null);
            float deadline = Time.realtimeSinceStartup + TimeoutSeconds * 2f;
            while (!city.IsInitialized && Time.realtimeSinceStartup < deadline) yield return null;
            var street = city.AmbientPedestrians;
            var motor = city.Player.Motor;
            Vector3 home = motor.transform.position;
            int slot = -1;
            deadline = Time.realtimeSinceStartup + 30f;
            while (slot < 0 && Time.realtimeSinceStartup < deadline)
            {
                for (int i = 0; i < CityAmbientPedestrians.MaximumActive; i++)
                {
                    var body = street.GetWalkerBody(i);
                    if (body == null || !DefaultNpcCatalog.IsStreetChild(body.Registry.DesignId) ||
                        !body.IsMoving || street.GetPlaygroundPhase(i) != CityPlaygroundVisit.Phase.None ||
                        (body.transform.position - home).sqrMagnitude < 36f) continue;
                    slot = i;
                    break;
                }
                if (slot < 0) yield return null;
            }
            Assert.That(slot, Is.GreaterThanOrEqualTo(0));
            var child = street.GetWalkerBody(slot);
            int pushes = city.Pedestrians.PersonalSpace.PushCount;
            foreach (int level in new[] { 75, 95 })
            {
                GameSessionState.UpdateDrinkingProgress(level, DrinkId.RedWine, 4);
                Vector3 before = child.transform.position;
                Vector3 forward = child.transform.forward;
                Vector3 heroFeet = before + forward * (level == 75 ? -2.1f : 2.7f);
                motor.Teleport(heroFeet + Vector3.up * PlayerFactory.GroundedRootOffset);
                Vector3 away = Vector3.ProjectOnPlane(before - heroFeet, Vector3.up).normalized;
                deadline = Time.realtimeSinceStartup + 4f;
                while ((!street.ChildFleeing(slot) || Vector3.Dot(child.transform.position - before, away) < .6f) &&
                    Time.realtimeSinceStartup < deadline) yield return null;
                Assert.That(street.ChildFleeing(slot), Is.True);
                Assert.That(child.ChildRunning, Is.True);
                Assert.That(Vector3.Dot(child.transform.position - before, away), Is.GreaterThanOrEqualTo(.6f));
                Assert.That(city.Pedestrians.PersonalSpace.IsHolding(child), Is.False);
                Assert.That(city.Pedestrians.PersonalSpace.PushCount, Is.EqualTo(pushes));
                Camera camera = city.Camera;
                Vector3 oldEye = camera.transform.position;
                Quaternion oldRotation = camera.transform.rotation;
                try
                {
                    var centre = (child.transform.position + heroFeet) * .5f;
                    camera.transform.position = centre + Vector3.Cross(Vector3.up, forward) * 4.3f + Vector3.up * 1.65f;
                    camera.transform.LookAt(centre + Vector3.up * .9f);
                    CaptureCurrentCamera(camera, "CityChildFlight", "flight-" + level, 960, 720);
                }
                finally { camera.transform.SetPositionAndRotation(oldEye, oldRotation); }
                motor.Teleport(home);
                yield return null;
                yield return null;
                Assert.That(street.ChildFleeing(slot), Is.False);
            }
        }

        [UnityTest]
        [Timeout(240000)]
        [PrebuildSetup(typeof(CityStreetChildAssetsSetup))]
        [Explicit("Review the live street child stride in City.")]
        public IEnumerator CityAmbientChildren()
        {
            GameSessionState.BeginNewGame();
            GameSessionState.PrepareHomeReturn();
            Assert.That(GameSessionState.TryStartGameTimeAt(12 * 60), Is.True);
            AsyncOperation load = SceneManager.LoadSceneAsync(SceneIds.City, LoadSceneMode.Single);
            CityGameRoot city = null;
            float deadline = Time.realtimeSinceStartup + TimeoutSeconds * 2f;
            while (Time.realtimeSinceStartup < deadline)
            {
                city = Object.FindAnyObjectByType<CityGameRoot>();
                if (load.isDone && city != null && city.IsInitialized && !CompositionDriver.IsComposing) break;
                yield return null;
            }
            Assert.That(city != null && city.IsInitialized && !CompositionDriver.IsComposing, Is.True,
                "City did not finish composing before the scene deadline.");

            CityAmbientPedestrians ambient = city.AmbientPedestrians;
            CityAmbientWalkPlan walkPlan = ambient.WalkPlan;
            bool stair = false, excluded = false;
            for (int i = 0; i < city.PedestrianPlan.Links.Count; ++i)
            {
                if (walkPlan.Length(i) <= 0f) continue;
                stair |= walkPlan.IsStair(i) && walkPlan.AllowsChild(i);
                excluded |= !walkPlan.AllowsChild(i);
            }
            Assert.That(stair && excluded, Is.True, "The child graph includes stairs and preserves the quiet places.");

            var looks = new HashSet<string>();
            for (int i = 0; i < DefaultNpcPopulation.AmbientChildCount; ++i)
            {
                var assignment = DefaultNpcPopulation.GetAssignment(DefaultNpcPopulation.AmbientChildId(i));
                Assert.That(assignment.ModelId, Is.EqualTo(i % 2 == 0
                    ? DefaultNpcCatalog.StreetChild : DefaultNpcCatalog.StreetGirl));
                Assert.That(looks.Add(assignment.FaceId), Is.True);
            }
            CityPedestrianPresentation walkingChild = null;
            var children = new HashSet<string>();
            deadline = Time.realtimeSinceStartup + 25f;
            while (Time.realtimeSinceStartup < deadline && (walkingChild == null || children.Count < 2))
            {
                int activeChildren = 0;
                for (int slot = 0; slot < CityAmbientPedestrians.MaximumActive; slot++)
                {
                    CityPedestrianPresentation body = ambient.GetWalkerBody(slot);
                    if (body == null || !DefaultNpcCatalog.IsStreetChild(body.Registry.DesignId)) continue;
                    activeChildren++;
                    Assert.That(body.IsRestingAtRail || body.IsInBus || body.AuthoredActionClip != null, Is.False);
                    Assert.That(body.Registry.WalkClip.name, Is.EqualTo("FairChildStreetWalk"));
                    Assert.That(body.Registry.SitClip, Is.Null);
                    Assert.That(body.GetComponentsInChildren<Collider>(true), Is.Empty);
                    children.Add(body.Registry.GetComponent<CityPedestrianDefaultNpcBody>().CharacterId);
                    if (body.Registry.DesignId == DefaultNpcCatalog.StreetGirl && body.IsMoving && body.WalkWeight > .95f)
                        walkingChild = body;
                }
                Assert.That(activeChildren, Is.LessThanOrEqualTo(CityAmbientPedestrians.MaximumActiveChildren));
                Assert.That(ambient.ActiveCount, Is.LessThanOrEqualTo(CityAmbientPedestrians.MaximumActive));
                if (walkingChild != null && !walkingChild.isActiveAndEnabled) walkingChild = null;
                if (walkingChild == null || children.Count < 2) yield return null;
            }
            Assert.That(children.Count, Is.GreaterThanOrEqualTo(2));
            Assert.That(walkingChild, Is.Not.Null);

            Camera camera = city.Camera;
            Vector3 savedPosition = camera.transform.position;
            Quaternion savedRotation = camera.transform.rotation;
            float savedFov = camera.fieldOfView;
            PlayerCameraFollow follow = camera.GetComponent<PlayerCameraFollow>();
            bool wasFollowing = follow != null && follow.enabled;
            if (follow != null) follow.enabled = false;
            try
            {
                using (GameTimeScaleRuntime.AcquirePause())
                {
                    Transform child = walkingChild.transform;
                    Vector3 focus = child.position + child.up * .65f;
                    camera.fieldOfView = 40f;
                    camera.transform.SetPositionAndRotation(focus + child.right * 2.9f + child.forward * 1.5f + child.up * .25f,
                        Quaternion.LookRotation(-child.right * 2.9f - child.forward * 1.5f - child.up * .25f));
                    walkingChild.ConfigureCycle(1f, .0f);
                    walkingChild.Advance(0f, true, true);
                    float low = walkingChild.Registry.PelvisAnchor.position.y;
                    ChildFrame("01-live-weight-transfer");
                    walkingChild.ConfigureCycle(1f, .25f);
                    walkingChild.Advance(0f, true, true);
                    Assert.That(walkingChild.Registry.PelvisAnchor.position.y - low, Is.GreaterThan(.015f));
                    ChildFrame("02-live-spring");
                    for (int frame = 0; frame < 16; frame++) walkingChild.Advance(.025f, false);
                    Assert.That(walkingChild.WalkWeight, Is.EqualTo(0f).Within(.0001f));
                    ambient.enabled = false;
                    Assert.That(ambient.ActiveCount, Is.Zero);
                    Assert.That(walkingChild.gameObject.activeSelf, Is.False);

                    AnimationClip walkClip = walkingChild.Registry.WalkClip;
                    for (int i = 1; i < DefaultNpcPopulation.AmbientChildCount; i += 2)
                    {
                        var girl = CityPedestrianFactory.CreateAmbientPresentation(ambient.transform,
                            DefaultNpcPopulation.AmbientChildId(i));
                        try
                        {
                            girl.transform.SetPositionAndRotation(child.position, child.rotation);
                            girl.gameObject.SetActive(true);
                            Assert.That(girl.Registry.WalkClip, Is.SameAs(walkClip));
                            var face = System.Array.Find(girl.Registry.Animator.GetComponentsInChildren<SkinnedMeshRenderer>(),
                                renderer => renderer.name == CityFairChildAssetProvider.FaceRendererName);
                            Assert.That(face, Is.Not.Null);
                            var properties = new MaterialPropertyBlock();
                            for (int phase = 0; phase < 2; phase++)
                            {
                                girl.ConfigureCycle(1f, phase == 0 ? .12f : .98f);
                                girl.Advance(0f, true, true);
                                face.GetPropertyBlock(properties);
                                Assert.That(properties.HasVector("_BaseMap_ST"), Is.False);
                                Assert.That(properties.GetTexture("_BaseMap").height, Is.EqualTo(1));
                                float Weight(string shape) => face.GetBlendShapeWeight(
                                    CharacterJointDeformation.FindShape(face.sharedMesh, "Girl." + shape));
                                Assert.That(Weight("Blink"), Is.EqualTo(phase == 0 ? 0f : 100f));
                                Assert.That(Weight("Broad"), Is.EqualTo(i / 2 == 1 ? 100f : 0f));
                                Assert.That(Weight("Taper"), Is.EqualTo(i / 2 == 2 ? 100f : 0f));
                                ChildFrame($"outfit-{i / 2 + 1}-phase-{phase + 1}");
                            }
                        }
                        finally
                        {
                            girl.gameObject.SetActive(false);
                            Object.Destroy(girl.gameObject);
                        }
                    }
                }
            }
            finally
            {
                if (follow != null) follow.enabled = wasFollowing;
                camera.fieldOfView = savedFov;
                camera.transform.SetPositionAndRotation(savedPosition, savedRotation);
            }

            void ChildFrame(string frame) => CaptureCurrentCamera(camera, "CityAmbientChildren", frame, 960, 720);
        }

        [UnityTest]
        [Timeout(150000)]
        [Explicit("Observe both street populations on a normal walk from the home door.")]
        public IEnumerator CityAmbientStreet()
        {
            float oldDelta = Time.captureDeltaTime;
            Time.captureDeltaTime = .05f;
            try
            {
                GameSessionState.BeginNewGame();
                GameSessionState.PrepareHomeReturn();
                Assert.That(GameSessionState.TryStartGameTimeAt(12 * 60), Is.True);
                AsyncOperation load = SceneManager.LoadSceneAsync(SceneIds.City, LoadSceneMode.Single);
                CityGameRoot city = null;
                float deadline = Time.realtimeSinceStartup + TimeoutSeconds * 2f;
                while (Time.realtimeSinceStartup < deadline)
                {
                    city = Object.FindAnyObjectByType<CityGameRoot>();
                    if (load.isDone && city != null && city.IsInitialized && !CompositionDriver.IsComposing) break;
                    yield return null;
                }
                Assert.That(city != null && city.IsInitialized && !CompositionDriver.IsComposing, Is.True);
                AssertRidgeEntrySupports(city);
                CaptureReportedHouse(city);
                AssertAndCaptureGlassPaving(city);
                Assert.That(city.AmbientPedestrians.ActiveCount, Is.InRange(1, 6));
                Assert.That(city.AmbientPedestrians.GetComponentsInChildren<Collider>(true), Is.Empty);
                var workers = new HashSet<int>();
                for (int id = 0; id < CityResidentLifeRules.ResidentCount; id++)
                    if (At(id, CityResidentActivity.Work, city.Pedestrians.Residents.Workplace(id).PavementNode))
                        workers.Add(id);
                Assert.That(workers, Is.Not.Empty);
                CityPedestrianPlan plan = city.PedestrianPlan;
                Transform hero = city.Player.GameObject.transform;
                Assert.That(CityBusStopWaitPlanner.TryFindNearestNode(plan, hero.position, out int start), Is.True);
                CityBusStopWaitPoint platform = null;
                float score = float.PositiveInfinity;
                foreach (CityBusStopWaitPlan line in city.LineWaitPlans)
                foreach (CityBusStopWaitPoint stop in line.WaitPoints)
                {
                    if (!stop.IsReachableFrom(start)) continue;
                    float candidate = Mathf.Abs(stop.NodeDistances[start] - 60f);
                    if (candidate >= score) continue;
                    platform = stop;
                    score = candidate;
                }
                Assert.That(platform, Is.Not.Null);
                var route = CityResidentWorld.BuildRoute(plan, start, platform.PedestrianNodeIndex, platform.NodeDistances);
                Debug.Log($"CityAmbientStreet route: {route.Length:F1} m, {platform.StopId}, {city.AmbientPedestrians.ActiveCount} ambient at the door.");
                var points = new List<Vector3> { plan.Nodes[start].Position };
                for (int i = 0; i < route.Links.Length; i++)
                {
                    CityPedestrianLink link = plan.Links[route.Links[i]];
                    Vector3 from = plan.Nodes[route.Nodes[i]].Position;
                    Vector3 to = plan.Nodes[route.Nodes[i + 1]].Position;
                    if (link.Path != null)
                    {
                        int steps = Mathf.CeilToInt(link.Path.Length / 2f);
                        for (int step = 1; step < steps; step++)
                        {
                            float fraction = (float)step / steps;
                            float along = link.FirstNodeIndex == route.Nodes[i] ? fraction : 1f - fraction;
                            Vector2 point = link.Path.SampleDistance(along * link.Path.Length).Position;
                            points.Add(new Vector3(point.x, Mathf.Lerp(from.y, to.y, fraction), point.y));
                        }
                    }
                    points.Add(to);
                }

                var residents = new HashSet<int>();
                var background = new HashSet<int>();
                var women = new HashSet<int>();
                yield return Walk("day");
                AdvanceResidentLifeClockTo(18 * 60);
                points.Reverse();
                yield return Walk("evening");
                int total = residents.Count + background.Count;
                float share = (float)women.Count / total;
                Debug.Log($"CityAmbientStreet combined: permanent={residents.Count}, ambient={background.Count}, women={women.Count}/{total} ({share:P0})");
                Assert.That(background.Count, Is.GreaterThanOrEqualTo(4));
                Assert.That(women.Count, Is.InRange(1, total - 1), "Both men and women are encountered on the walk.");

                AdvanceResidentLifeClockTo(19 * 60 + 55);
                yield return null;
                yield return null;
                workers.RemoveWhere(id => !At(id, CityResidentActivity.Leisure,
                    city.Pedestrians.Residents.Destination(id, CityResidentActivity.Leisure)));
                Assert.That(workers, Is.Not.Empty, "Workers arrived at their own leisure destinations and stayed there.");
                AdvanceResidentLifeClockTo(23 * 60 + 55);
                yield return null;
                yield return null;
                workers.RemoveWhere(id => !At(id, CityResidentActivity.Home, city.Pedestrians.Residents.Home(id).PavementNode));
                Assert.That(workers, Is.Not.Empty, "The same workers reached their homes through the calendar.");

                city.AmbientPedestrians.enabled = false;
                Assert.That(city.AmbientPedestrians.ActiveCount, Is.Zero);
                Assert.That(city.Pedestrians.LogicalResidentCount, Is.EqualTo(CityResidentLifeRules.ResidentCount));
                yield return PassAtReportedHouse(city);

                IEnumerator Walk(string period)
                {
                    int tick = 0;
                    bool captured = false;
                    Vector3 kerb = plan.Nodes[platform.PedestrianNodeIndex].Position;
                    for (int point = 0; point < points.Count; point++)
                    {
                        bool reached = false;
                        for (int step = 0; step < 180 && !reached; step++)
                        {
                            reached = city.Player.Motor.MoveTowardsApproachWaypoint(points[point], .24f, Time.deltaTime);
                            yield return null;
                            if (++tick % 4 != 0) continue;
                            Assert.That(city.Pedestrians.ActiveCount + city.AmbientPedestrians.ActiveCount,
                                Is.LessThanOrEqualTo(CityAmbientPedestrians.MaximumStreetBodies));
                            Assert.That(city.AmbientPedestrians.ActiveCount, Is.LessThanOrEqualTo(12));
                            int visible = 0;
                            foreach (CityPedestrianActor actor in city.Pedestrians.Actors)
                            {
                                if (!actor.IsSpawned || actor.IsAttachedToVehicle || !InView(actor.Position)) continue;
                                int resident = city.Pedestrians.ResidentIndex(actor);
                                if (resident < 0) continue;
                                residents.Add(resident);
                                if (DefaultNpcPopulation.IsWomanPedestrian(resident)) women.Add(resident);
                                visible++;
                            }
                            for (int slot = 0; slot < CityAmbientPedestrians.MaximumActive; slot++)
                            {
                                if (!city.AmbientPedestrians.TryGetWalker(slot, out Vector3 feet, out bool woman, out int encounter))
                                    continue;
                                Assert.That(Vector3.Distance(feet, kerb), Is.GreaterThan(1.25f));
                                if (!InView(feet)) continue;
                                background.Add(encounter);
                                if (woman) women.Add(-encounter);
                                visible++;
                            }
                            if (!captured && visible >= 2)
                            {
                                CaptureCurrentCamera(city.Camera, "CityAmbientStreet", period, 1280, 720);
                                captured = true;
                            }
                        }
                        Assert.That(reached, Is.True, $"The hero can walk to pavement waypoint {point} at {points[point]} from {hero.position}.");
                    }
                    city.Player.Motor.CancelInteractionPoseMove();
                    if (!captured) CaptureCurrentCamera(city.Camera, "CityAmbientStreet", period, 1280, 720);
                }

                bool At(int id, CityResidentActivity activity, int node)
                {
                    CityResidentJourneyState state = city.ResidentJourneys.GetState(id);
                    return state.Phase == CityResidentJourneyPhase.AtDestination &&
                        state.Activity == activity && state.CurrentNode == node;
                }

                bool InView(Vector3 feet)
                {
                    if ((feet - hero.position).sqrMagnitude > 26f * 26f || city.Visibility.CanChangeAmbientBodyAt(feet))
                        return false;
                    Vector3 chest = feet + Vector3.up * 1.1f;
                    Vector3 view = city.Camera.WorldToViewportPoint(chest);
                    return view.z > 0f && view.x > 0f && view.x < 1f && view.y > 0f && view.y < 1f &&
                        !Physics.Linecast(city.Camera.transform.position, chest, CityPedestrianCollision.NonPedestrianMask,
                            QueryTriggerInteraction.Ignore);
                }
            }
            finally { Time.captureDeltaTime = oldDelta; }
        }

        private static IEnumerator PassAtReportedHouse(CityGameRoot city)
        {
            CityPedestrianPlan plan = city.PedestrianPlan;
            CityPedestrianLink apron = null;
            foreach (CityPedestrianLink link in plan.Links)
                if (link.Id == "hill:East:house:22:-5:apron:walk") { apron = link; break; }
            Assert.That(apron, Is.Not.Null, "Reproduce the entrance from the reported block.");
            Assert.That(apron.Kind, Is.EqualTo(CityPedestrianLinkKind.HomeEntrance));
            var ambient = new CityAmbientWalkPlan(plan, city.Layout, city.BusPlans);
            foreach (int link in plan.GetLinkIndices(apron.FirstNodeIndex))
                if (plan.Links[link].Kind == CityPedestrianLinkKind.HomeEntrance)
                    Assert.That(ambient.Length(link), Is.Zero);

            var host = new GameObject("Ridge Entrance Passing Check");
            city.Pedestrians.AutomaticUpdatesSuspended = true;
            city.Pedestrians.ReleaseResidentPresentationsForTimeJump();
            var director = host.AddComponent<CityPedestrianDirector>();
            director.AutomaticUpdatesSuspended = true;
            try
            {
                var pavement = CityPedestrianPlanner.CreateWalkableArea(plan);
                var actors = new CityPedestrianActor[2];
                var bodies = new CityPedestrianPresentation[actors.Length];
                for (int i = 0; i < actors.Length; i++)
                {
                    var owner = new GameObject("Resident " + i);
                    owner.transform.SetParent(host.transform, false);
                    owner.layer = CityPedestrianCollision.LayerIndex;
                    actors[i] = owner.AddComponent<CityPedestrianActor>();
                    actors[i].Initialize(pavement, plan.AgentRadius);
                    bodies[i] = CityPedestrianFactory.CreateAmbientPresentation(host.transform,
                        DefaultNpcPopulation.PedestrianId(i == 0 ? 187 : 66));
                }
                var observer = new GameObject("Entrance Check Observer");
                observer.transform.SetParent(host.transform, false);
                observer.transform.position = plan.Nodes[apron.FirstNodeIndex].Position + Vector3.right * 6f;
                director.Initialize(plan, actors, bodies, observer.transform, host.transform, () => false);
                for (int i = 0; i < actors.Length; i++)
                {
                    Vector2 xz = apron.Path.SampleDistance(apron.Path.Length * (i == 0 ? .18f : .82f)).Position;
                    var feet = new Vector3(xz.x, apron.PathHeightSampler(xz), xz.y);
                    int target = i == 0 ? apron.SecondNodeIndex : apron.FirstNodeIndex;
                    var anchor = new CityPedestrianSpawnAnchor("entrance:" + i, feet, apron.FirstNodeIndex, apron.SecondNodeIndex);
                    actors[i].PrepareSpawn(plan, anchor, target, CityResidentWorld.WalkingSpeed, 1f, 0f, 0, (uint)(i + 1));
                    actors[i].BindPresentation(bodies[i]);
                    actors[i].SetResidentDestination(target, CityBusStopWaitPlanner.CreateNodeDistances(plan, target));
                }
                Physics.SyncTransforms();
                int steps = Mathf.CeilToInt((apron.Path.Length / CityResidentWorld.WalkingSpeed + 6f) / .05f);
                for (int i = 0; i < steps && (!actors[0].IsAtResidentDestination || !actors[1].IsAtResidentDestination); i++)
                    director.Advance(.05f);
                Assert.That(actors[0].IsAtResidentDestination && actors[1].IsAtResidentDestination, Is.True,
                    $"Both residents must clear the real entrance. {Describe(actors[0])}; {Describe(actors[1])}.");
                yield return null;

                string Describe(CityPedestrianActor actor) =>
                    $"{actor.MotionState} {actor.Position:F2} toward {plan.Nodes[actor.ResidentDestinationNode].Position:F2}" +
                    $", last step {actor.LastDisplacement:F3}, blocked {actor.BlockedTime:F2}, detours {actor.DetourCount}";
            }
            finally
            {
                director.Shutdown();
                Object.Destroy(host);
                city.Pedestrians.AutomaticUpdatesSuspended = false;
            }
        }

        private static void CaptureReportedHouse(CityGameRoot city)
        {
            foreach (CityHillsideBuilding house in CityHillsideNeighborhoodPlan.ForLayout(city.Layout).AllBuildings)
            {
                if (house.Lot.Cell != new Vector2Int(22, -5)) continue;
                Vector3 eye = house.StreetContactWorld + new Vector3(-6f, 2.1f, -3f);
                Vector3 target = new Vector3(house.CourtBounds.center.x, house.ThresholdWorld.y + .7f, house.CourtBounds.center.y);
                CaptureStreetDetail(city, "ridge-entry", eye, target, 62f);
                return;
            }
            Assert.Fail("The reported Ridge entrance must exist in the default layout.");
        }

        private static void CaptureStreetDetail(CityGameRoot city, string name, Vector3 eye, Vector3 target, float fov)
        {
            Transform camera = city.Camera.transform;
            Pose previous = new Pose(camera.position, camera.rotation);
            float previousFov = city.Camera.fieldOfView;
            try
            {
                camera.SetPositionAndRotation(eye, Quaternion.LookRotation(target - eye));
                city.Camera.fieldOfView = fov;
                CaptureCurrentCamera(city.Camera, "CityAmbientStreet", name, 1280, 720);
            }
            finally
            {
                camera.SetPositionAndRotation(previous.position, previous.rotation);
                city.Camera.fieldOfView = previousFov;
            }
        }
    }
}
