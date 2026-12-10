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
        public IEnumerator CityAmbientAdultMakesRoomOnBothDrunkStages()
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
                    if (candidate == null || !candidate.IsMoving || candidate.GreetingPartner != null) continue;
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
                var feet = walker.transform.position + walker.transform.forward * 1.65f;
                city.Player.Motor.Teleport(feet + Vector3.up * PlayerFactory.GroundedRootOffset);
                deadline = Time.realtimeSinceStartup + 4f;
                while ((personal.Focus.Body != walker || Mathf.Abs(walker.StreetShoulderTurn) < 1f) &&
                    Time.realtimeSinceStartup < deadline) yield return null;
                // Let both the path and the sampled spine advance at this stage.
                for (int frame = 0; frame < 3; frame++) yield return null;
                Assert.That(personal.Focus.Body, Is.SameAs(walker));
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

            // Walk into the same uncollided ambient body after the stronger pass.
            // Its walking owner must hold the route until the palm has sampled contact.
            int pushes = personal.PushCount;
            city.Player.Motor.Teleport(walker.transform.position + walker.transform.forward * .68f +
                Vector3.up * PlayerFactory.GroundedRootOffset);
            bool sawAmbientAction = false;
            deadline = Time.realtimeSinceStartup + 3f;
            while (personal.PushCount == pushes && Time.realtimeSinceStartup < deadline)
            {
                if (personal.IsHolding(walker))
                {
                    sawAmbientAction = true;
                    Assert.That(walker.AuthoredActionClip, Is.SameAs(walker.Registry.PersonalSpaceShoveClip));
                }
                yield return null;
            }
            Assert.That(sawAmbientAction, Is.True);
            Assert.That(personal.PushCount, Is.EqualTo(pushes + 1));
        }

        [Test]
        public void CityChildStreetCrossingNeedsAnIntersectingPath()
        {
            var path = new CityChildStreetEncounter.Path(Vector3.forward, .9f, true, false);
            Vector3 ahead = Vector3.forward * 2.5f;
            Assert.That(path.MeetsHero(ahead, Vector3.zero, false, false), Is.False);
            Assert.That(path.MeetsHero(ahead, Vector3.zero, true, false), Is.True);
            Assert.That(path.MeetsHero(ahead, Vector3.forward * .9f, true, false), Is.False);
            Assert.That(path.MeetsHero(ahead + Vector3.right * 1.2f, Vector3.zero, true, false), Is.False);
            var child = new CityChildStreetEncounter();
            for (int i = 0; i < 18; i++)
                child.Advance(path, ahead, Vector3.back, true, .1f);
            Assert.That(child.Waiting, Is.True, "Keep the path clear while the hero is walking through.");
            child.Advance(path, ahead, Vector3.zero, false, .05f);
            Assert.That(child.Waiting, Is.False, "Sobering to the quieter stage releases the stop.");
            var stairs = new CityChildStreetEncounter.Path(Vector3.forward, .9f, false, true);
            child.Advance(stairs, ahead, Vector3.back, true, .4f);
            Assert.That(child.Waiting, Is.False, "Pause only on a landing.");
        }

        [UnityTest]
        [Timeout(180000)]
        public IEnumerator CityStreetChildPassesAt75AndWaitsAt95()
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
            var encounter = city.Pedestrians.PersonalSpace;
            var away = city.Player.GameObject.transform.position;
            CityPedestrianPresentation child = null;
            CityChildStreetEncounter.Path path = default;
            int slot = -1;
            deadline = Time.realtimeSinceStartup + 30f;
            while (child == null && Time.realtimeSinceStartup < deadline)
            {
                for (int i = 0; i < CityAmbientPedestrians.MaximumActive; i++)
                {
                    if (!street.TryGetChildPath(i, out path) || !path.CanWait || path.Narrow) continue;
                    var body = street.GetWalkerBody(i);
                    if (!body.IsMoving || (body.transform.position - away).sqrMagnitude < 36f) continue;
                    child = body;
                    slot = i;
                    break;
                }
                if (child == null) yield return null;
            }
            Assert.That(child, Is.Not.Null, "A daytime child is walking on an ordinary flat path.");
            int pushes = encounter.PushCount;
            foreach (int level in new[] { 75, 95 })
            {
                Assert.That(street.TryGetChildPath(slot, out path), Is.True);
                GameSessionState.UpdateDrinkingProgress(level, DrinkId.RedWine, 4);
                Vector3 feet = child.transform.position + path.Forward * (level == 75 ? 1.65f : 2.35f);
                city.Player.Motor.Teleport(feet + Vector3.up * PlayerFactory.GroundedRootOffset);
                if (level == 95)
                {
                    var rail = new GameObject("Low fence across the predicted meeting");
                    rail.transform.SetPositionAndRotation((child.transform.position + feet) * .5f + Vector3.up * .32f,
                        Quaternion.LookRotation(path.Forward));
                    rail.AddComponent<BoxCollider>().size = new Vector3(1.6f, .15f, .08f);
                    Physics.SyncTransforms();
                    try
                    {
                        for (int frame = 0; frame < 3; frame++) yield return null;
                        Assert.That(encounter.Focus.Body, Is.Not.SameAs(child));
                    }
                    finally { Object.DestroyImmediate(rail); }
                }
                deadline = Time.realtimeSinceStartup + 4f;
                while ((encounter.Focus.Body != child || !child.AttentionFocus.HasValue) &&
                    Time.realtimeSinceStartup < deadline) yield return null;
                Assert.That(encounter.Focus.Body, Is.SameAs(child));
                Assert.That(child.AttentionFocus.HasValue, Is.True);
                Assert.That(child.AttentionFocus.Value.y, Is.LessThan(city.Player.GameObject.transform.position.y + .3f));
                Assert.That(encounter.CanSpeak(encounter.Focus), Is.False);
                Vector3 before = child.transform.position;
                if (level == 75)
                {
                    for (int frame = 0; frame < 4; frame++)
                    {
                        yield return null;
                        Assert.That(encounter.ChildPass.Waiting, Is.False);
                    }
                    Assert.That((child.transform.position - before).sqrMagnitude, Is.GreaterThan(.00001f));
                }
                else
                {
                    deadline = Time.realtimeSinceStartup + 3f;
                    while ((!encounter.ChildPass.Waiting || child.WalkWeight > .03f) &&
                        Time.realtimeSinceStartup < deadline) yield return null;
                    Assert.That(encounter.ChildPass.Waiting, Is.True);
                    Vector3 standing = child.transform.position;
                    yield return null;
                    Assert.That(child.transform.position, Is.EqualTo(standing));
                    Assert.That(child.IsMoving, Is.False);
                    Assert.That(child.WalkWeight, Is.LessThanOrEqualTo(.03f), "The weight has settled onto both feet.");
                }

                Vector3 centre = (child.transform.position + city.Player.GameObject.transform.position) * .5f;
                var camera = city.Camera;
                Vector3 oldEye = camera.transform.position;
                Quaternion oldRotation = camera.transform.rotation;
                try
                {
                    camera.transform.position = centre + Vector3.Cross(Vector3.up, path.Forward) * 2.6f +
                        path.Forward * .55f + Vector3.up * 1.45f;
                    camera.transform.LookAt(centre + Vector3.up * .85f);
                    CaptureCurrentCamera(camera, "CityChildPassing", "encounter-" + level, 960, 720);
                }
                finally { camera.transform.SetPositionAndRotation(oldEye, oldRotation); }

                if (level == 95)
                {
                    Vector3 standing = child.transform.position;
                    deadline = Time.realtimeSinceStartup + 4f;
                    while ((child.transform.position - standing).sqrMagnitude < .01f &&
                        Time.realtimeSinceStartup < deadline) yield return null;
                    Assert.That((child.transform.position - standing).sqrMagnitude, Is.GreaterThanOrEqualTo(.01f),
                        "A child goes around a hero who stays in the opening.");
                }
                Assert.That(encounter.IsHolding(child), Is.False);
                Assert.That(encounter.PushCount, Is.EqualTo(pushes));
                city.Player.Motor.Teleport(away);
                yield return null;
                yield return null;
                Assert.That(child.AttentionFocus, Is.Null);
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
                                Vector4 tile = properties.GetVector("_BaseMap_ST");
                                Assert.That(tile.z, Is.EqualTo(phase == 0 ? 0f : .5f));
                                Assert.That(tile.w, Is.EqualTo(.75f - .25f * (i / 2)));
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
