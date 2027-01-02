using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace BarPromenade.Tests.PlayMode
{
    public sealed partial class AreaCaptureFixture
    {
        [UnityTest, Explicit("Sealed door fittings, keyboard prompt and refusal at dawn.")]
        [PrebuildSetup(typeof(HomeInteriorCaptureAssetsSetup))]
        public IEnumerator HomeLockedDoor()
        {
            float previousStep = Time.captureDeltaTime;
            GameSessionState.BeginNewGame();
            GameSessionState.PrepareHomeArrival(HomeArrivalKind.Normal);
            GameSessionState.TryStartGameTimeAt(5 * 60 + 5);
            try
            {
                Time.captureDeltaTime = 1f / 30f;
                yield return SceneManager.LoadSceneAsync(SceneIds.HomeInterior, LoadSceneMode.Single);
                var home = Object.FindAnyObjectByType<HomeInteriorRoot>();
                yield return WaitHomeBalcony(() => home && home.IsInitialized &&
                    !SceneTransitionService.IsTransitioning, "locked door");
                Assert.That(AudioListener.volume, Is.Zero);
                var view = home.CameraFollow.Camera;
                var saved = new Pose(view.transform.position, view.transform.rotation);
                float lens = view.fieldOfView;
                try
                {
                    void Photo(string name, Vector3 eye, float height, float fov)
                    {
                        view.transform.position = home.Room.TransformPoint(eye);
                        view.transform.LookAt(home.Room.TransformPoint(new Vector3(.68f, height, .70f)));
                        view.fieldOfView = fov;
                        CaptureCurrentCamera(view, SceneIds.HomeInterior, "sealed-" + name);
                    }
                    Photo("approach", new Vector3(.05f, 1.58f, -1.59f), 1.14f, 59f);
                    Photo("shutter", new Vector3(1.42f, 1.72f, -.10f), 1.55f, 53f);
                    Photo("bars", new Vector3(-.23f, .86f, -.24f), .82f, 56f);
                }
                finally
                {
                    view.transform.SetPositionAndRotation(saved.position, saved.rotation);
                    view.fieldOfView = lens;
                }

                var target = home.LockedRoomDoor.GetComponent<PlayerDoorActionTarget>();
                var plan = target.Plan;
                home.Player.Motor.Teleport(plan.EntryRootPosition);
                home.Player.GameObject.transform.rotation = plan.EntryRotation;
                Physics.SyncTransforms();
                var prompt = home.InteractionPrompt;
                yield return WaitHomeBalcony(() => prompt.PromptKey == home.LockedRoomDoor.PromptKey &&
                    prompt.IsClickable, "locked room prompt");
                Assert.That(LocalizationService.ReadRussianCatalog()[prompt.PromptKey], Is.EqualTo("E — потянуть ручку / Q — открыть окошко"));
                Assert.That(prompt.GetDisplayedTextAt(Time.unscaledTime), Is.EqualTo(LocalizationService.Get(prompt.PromptKey)));
                Assert.That(prompt.TryInvokePrompt(), Is.True);
                Assert.That(target.IsPerforming, Is.True);
                yield return WaitHomeBalcony(() => home.AnimatedInteraction.Phase == PlayerAnimatedInteractionPhase.Looping,
                    "brace on middle bar");
                var probe = home.gameObject.AddComponent<WarehouseRefrigeratorPresentationProbe>();
                var skins = home.Player.GameObject.GetComponentsInChildren<SkinnedMeshRenderer>(true)
                    .Where(skin => !skin.forceMatrixRecalculationPerRender).ToArray();
                try
                {
                    foreach (var skin in skins) skin.forceMatrixRecalculationPerRender = true;
                    yield return AtWarehouseFridgePresentation(probe, () =>
                    {
                        var pose = new Pose(view.transform.position, view.transform.rotation);
                        var action = home.Player.GameObject.GetComponent<PlayerDoorActionController>();
                        Vector3 grip = home.Room.InverseTransformPoint(action.RightGrip.position);
                        try
                        {
                            view.transform.position = home.Room.TransformPoint(new Vector3(1.63f, 1.53f, .03f));
                            view.transform.LookAt(home.Room.TransformPoint(HomeLockedRoomPlan.HandlePosition));
                            CaptureCurrentCamera(view, SceneIds.HomeInterior, "sealed-grip");
                        }
                        finally
                        {
                            view.transform.SetPositionAndRotation(pose.position, pose.rotation);
                        }
                        Assert.That(Vector3.Distance(grip, HomeLockedRoomPlan.HandlePosition), Is.LessThan(.015f));
                        Assert.That(action.Braced, Is.True);
                    });
                }
                finally
                {
                    foreach (var skin in skins) skin.forceMatrixRecalculationPerRender = false;
                    Object.Destroy(probe);
                }
                yield return WaitHomeBalcony(() => prompt.PromptKey == home.LockedRoomDoor.LockedKey,
                    "missing key");
                Assert.That(SceneTransitionService.IsTransitioning, Is.False);
                Assert.That(home.Room.Find("Home Locked Room Collision").GetComponent<BoxCollider>().enabled, Is.True);
            }
            finally
            {
                Time.captureDeltaTime = previousStep;
                GameSessionState.BeginNewGame();
            }
        }

        [UnityTest, Explicit("Kitchen wall contact, sink lighting and refrigerator access.")]
        [PrebuildSetup(typeof(HomeInteriorCaptureAssetsSetup))]
        public IEnumerator HomeSinkLight()
        {
            float previousStep = Time.captureDeltaTime;
            GameSessionState.BeginNewGame();
            GameSessionState.PrepareHomeArrival(HomeArrivalKind.Normal);
            GameSessionState.TryStartGameTimeAt(5 * 60 + 18);
            try
            {
                Time.captureDeltaTime = 1f / 30f;
                yield return SceneManager.LoadSceneAsync(SceneIds.HomeInterior, LoadSceneMode.Single);
                var home = Object.FindAnyObjectByType<HomeInteriorRoot>();
                yield return WaitHomeBalcony(() => home && home.IsInitialized, "sink light");
                Assert.That(AudioListener.volume, Is.Zero);
                Bounds Part(string name) => home.Room.Find(name).GetComponent<Renderer>().bounds;
                float wall = Part("Home Back Wall").min.z;
                foreach (string name in new[]
                {
                    "Home Kitchen Counter Left", "Home Kitchen Counter Right",
                    "Home Kitchen Top Left", "Home Kitchen Top Right",
                    "Home Kitchen Wall Shelf", "Home Kitchen Upper 0 Back", "Home Kitchen Upper 1 Back",
                    "Home Kitchen Splashback Left", "Home Kitchen Splashback Right",
                    "Home Refrigerator/Home Refrigerator Cabinet Back"
                })
                    Assert.That(Part(name).max.z, Is.EqualTo(wall).Within(.002f), name);
                foreach (string name in new[] { "Home Kitchen Counter Left", "Home Kitchen Counter Right", "Home Refrigerator" })
                    Assert.That(home.Room.Find(name).GetComponent<BoxCollider>().bounds.max.z,
                        Is.EqualTo(wall).Within(.002f), name);
                Bounds shelf = Part("Home Kitchen Wall Shelf");
                Bounds housing = Part("Home Kitchen Task Fixture");
                Bounds lens = Part("Home Kitchen Task Diffuser");
                Bounds sink = Part("Home Sink");
                var top = Part("Home Kitchen Top Left");
                Assert.That(Part("Home Floor").size.x, Is.EqualTo(13.2f).Within(.01f));
                Assert.That(Part("Home Left Wall").max.x, Is.EqualTo(-8.08f).Within(.01f));
                Assert.That(top.min.x, Is.EqualTo(-7.85f).Within(.005f));
                Assert.That(sink.min.x - top.min.x, Is.GreaterThan(1.38f));
                Assert.That(Part("Home Kitchen Rack Rail -6.64").min.x - top.min.x, Is.GreaterThan(1.19f));
                Assert.That(top.max.y, Is.EqualTo(1.03f).Within(.002f));
                Assert.That(home.Room.Find("Home Kitchen Counter Left").GetComponent<BoxCollider>()
                    .bounds.Contains(new Vector3(-7.21f, .7f, 3.34f)), Is.True);
                Assert.That(Part("Home Bed Frame").min.x, Is.EqualTo(-8.06f).Within(.01f));
                Assert.That(home.Layout.WalkableBounds.Contains(new Vector2(-7.21f, 2.53f)), Is.True);
                Assert.That(housing.max.y, Is.EqualTo(shelf.min.y).Within(.001f));
                Assert.That(lens.max.y, Is.EqualTo(housing.min.y).Within(.001f));
                Assert.That(housing.min.x, Is.GreaterThan(Part("Home Kitchen Shelf Bracket -6.4").max.x));
                Assert.That(housing.max.x, Is.LessThan(Part("Home Kitchen Shelf Bracket -5.47").min.x));
                Assert.That(housing.min.z, Is.GreaterThan(shelf.min.z));
                Assert.That(housing.max.z, Is.LessThan(shelf.max.z));
                Assert.That(lens.center.x, Is.EqualTo(sink.center.x).Within(.01f));
                Light lamp = home.Atmosphere.KitchenLight;
                Assert.That(lamp.type, Is.EqualTo(LightType.Spot));
                Assert.That(Vector3.Distance(lens.center, lamp.transform.position), Is.LessThan(.02f));
                Assert.That(sink.IntersectRay(new Ray(lamp.transform.position, lamp.transform.forward),
                    out float hit) && hit < lamp.range, Is.True);
                Camera view = home.CameraFollow.Camera;
                Pose saved = new Pose(view.transform.position, view.transform.rotation);
                float lensBefore = view.fieldOfView;
                try
                {
                    void Photo(string name, Vector3 eye, Vector3 target)
                    {
                        view.transform.position = home.Room.TransformPoint(eye);
                        view.transform.LookAt(home.Room.TransformPoint(target));
                        view.fieldOfView = 65f;
                        CaptureCurrentCamera(view, SceneIds.HomeInterior, name);
                    }
                    Photo("sink-prep", new Vector3(-5.7f, 1.88f, 1.50f), new Vector3(-6.96f, 1.13f, 3.28f));
                    Photo("sink-west", new Vector3(-3.32f, 1.94f, -.6f), new Vector3(-7.16f, 1.04f, 1.14f));
                    Photo("sink-fridge", new Vector3(-5.8f, 1.44f, .94f), new Vector3(-5.56f, 1.58f, 3.05f));
                    Photo("sink-counter", new Vector3(-5.48f, 1.78f, 2.10f), new Vector3(-6.04f, 1.25f, 3.45f));
                    Photo("sink-top", new Vector3(-6.38f, 1.85f, 3.04f), new Vector3(-5.66f, 1.01f, 3.63f));
                    Photo("sink-stove", new Vector3(-3.96f, 1.65f, 2.28f), new Vector3(-3.68f, 1.14f, 3.49f));
                }
                finally
                {
                    view.transform.SetPositionAndRotation(saved.position, saved.rotation);
                    view.fieldOfView = lensBefore;
                }

                home.Player.Motor.Teleport(home.Room.TransformPoint(home.RefrigeratorPlan.ApproachPosition));
                Physics.SyncTransforms();
                yield return WaitHomeBalcony(() => home.InteractionPrompt.PromptKey == HomeRefrigeratorInteraction.OpenPromptKey
                    && home.InteractionPrompt.IsClickable, "refrigerator prompt");
                Assert.That(home.InteractionPrompt.TryInvokePrompt(), Is.True);
                yield return WaitHomeBalcony(() => home.RefrigeratorInteraction.Phase ==
                    HomeRefrigeratorInteractionPhase.Inspecting, "inspect shelves");
                CaptureCurrentCamera(view, SceneIds.HomeInterior, "sink-open");
                Assert.That(home.RefrigeratorInteraction.RequestClose(), Is.True);
                yield return WaitHomeBalcony(() => !home.RefrigeratorInteraction.OwnsInteraction, "fridge closed");
            }
            finally
            {
                Time.captureDeltaTime = previousStep;
                GameSessionState.BeginNewGame();
            }
        }

        [UnityTest, Explicit("Apartment furniture, its contact points and the balcony threshold.")]
        [PrebuildSetup(typeof(HomeInteriorCaptureAssetsSetup))]
        public IEnumerator HomeFurnitureFinishes()
        {
            float previousStep = Time.captureDeltaTime;
            GameSessionState.BeginNewGame();
            GameSessionState.PrepareHomeArrival(HomeArrivalKind.Normal);
            Assert.That(GameSessionState.TryStartGameTimeAt(12 * 60), Is.True);
            try
            {
                Time.captureDeltaTime = 1f / 30f;
                yield return SceneManager.LoadSceneAsync(SceneIds.HomeInterior, LoadSceneMode.Single);
                var home = Object.FindAnyObjectByType<HomeInteriorRoot>();
                Assert.That(home, Is.Not.Null);
                yield return WaitHomeBalcony(() => home.IsInitialized, "furnished apartment");
                Assert.That(home.Bed.BeginSleeping(), Is.True);
                yield return null;
                void Photo(string name, Vector3 eye, Vector3 aim, float lens)
                {
                    Camera camera = Camera.main;
                    var pose = new Pose(camera.transform.position, camera.transform.rotation);
                    float fov = camera.fieldOfView;
                    try
                    {
                        camera.transform.position = home.Room.TransformPoint(eye);
                        camera.transform.LookAt(home.Room.TransformPoint(aim), home.Room.up);
                        camera.fieldOfView = lens;
                        CaptureCurrentCamera(camera, SceneIds.HomeInterior, "furniture-" + name);
                    }
                    finally
                    {
                        camera.transform.SetPositionAndRotation(pose.position, pose.rotation);
                        camera.fieldOfView = fov;
                    }
                }
                var atlas = Resources.Load<Texture2D>("Home/Textures/HomeFurnitureFinishes");
                Assert.That(atlas, Is.Not.Null);
                var renderers = home.Room.GetComponentsInChildren<MeshRenderer>(true);
                void CheckFinishes()
                {
                    var block = new MaterialPropertyBlock();
                    foreach (string label in new[] { "Home Pillow", "Home Bed Mattress", "Home Sleeping Sofa Back",
                        "Home Kitchen Cabinet Pull 0", "Home Sink", "Home Refrigerator Shelf 1",
                        "Home Refrigerator Door Gasket Left", "Home Balcony Threshold",
                        "Home Balcony Folding Wood", "Home Balcony Outer Post", "Home Balcony Outer Rail Cap" })
                    {
                        var part = renderers.First(r => r.name == label);
                        part.GetPropertyBlock(block);
                        Assert.That(block.GetTexture("_BaseMap"), Is.SameAs(atlas), label);
                        Assert.That(block.GetVector("_BaseMap_ST"), Is.EqualTo(new Vector4(1, 1, 0, 0)), label);
                    }
                }
                CheckFinishes();
                Photo("head", new Vector3(-5.18f, 1.46f, -1.82f), new Vector3(-6.30f, .68f, -.91f), 61f);
                Assert.That(home.Bed.RequestWake(), Is.True);
                yield return WaitHomeBalcony(() => !home.Bed.OwnsActiveInteraction && home.Player.Motor.InputEnabled,
                    "leave bed after furniture close-up");
                double minutes = 13 * 60d - GameSessionState.GameTimeOfDayMinutes;
                if (minutes > 0) GameSessionState.AdvanceGameTime((float)(minutes / GameTimeState.GameMinutesPerRealSecond));
                home.DayNight.RefreshImmediate();
                yield return null;
                home.Player.Motor.Teleport(home.Room.TransformPoint(new Vector3(-3.60f, 0f, -.85f)));
                Photo("sofa", new Vector3(-4.66f, 1.52f, -1.79f), new Vector3(-6.28f, .62f, -.22f), 68f);
                home.Player.Motor.Teleport(home.Room.TransformPoint(home.RefrigeratorPlan.ApproachPosition));
                Physics.SyncTransforms();
                yield return null;
                Photo("sink", new Vector3(-5.48f, 1.70f, 1.38f), new Vector3(-6.00f, .97f, 2.88f), 65f);
                Assert.That(home.RefrigeratorInteraction.BeginInteraction(), Is.True);
                yield return WaitHomeBalcony(() => home.RefrigeratorInteraction.Phase == HomeRefrigeratorInteractionPhase.Inspecting, "inspect shelves");
                Photo("fridge", new Vector3(-4.48f, 1.51f, .87f), new Vector3(-4.66f, 1.13f, 2.94f), 66f);
                Assert.That(home.RefrigeratorInteraction.RequestClose(), Is.True);
                yield return WaitHomeBalcony(() => !home.RefrigeratorInteraction.OwnsInteraction, "fridge closed");
                Assert.That(home.BalconyDoor.IsClosed, Is.True);
                Photo("balcony", new Vector3(3.70f, 1.52f, -1.19f), new Vector3(5.63f, .93f, -.43f), 72f);
                Photo("rail", new Vector3(5.45f, 1.23f, -.28f), new Vector3(7.21f, .62f, -1.47f), 74f);
                AssertBalconyCapsuleCrossing(home, true);
                var player = home.Player.GameObject.transform;
                home.Player.Motor.Teleport(home.Room.TransformPoint(new Vector3(5.75f, .04f, -.50f)));
                Physics.SyncTransforms();
                player.GetComponent<CharacterController>().Move(home.Room.TransformDirection(Vector3.left * 1.4f));
                Assert.That(home.Room.InverseTransformPoint(player.position).x, Is.GreaterThan(5.15f));
                home.Player.Motor.Teleport(home.Layout.PlayerSpawn);
                var calendarAtlas = Resources.Load<Texture2D>("Home/Textures/HomeHouseholdFinishes");
                string[] witnesses = { "Home Day1 Folded Towel", "Day2 Table Bottle 0", "Day3 Sofa Foot Linen",
                    "Day4 Kitchen Spill", "Day5 Sofa Abandoned Duvet", "Day6 Sofa Dirty Sheet", "Day7 Sofa Crumpled Duvet" };
                var seat = renderers.First(r => r.name == "Home Bed Mattress");
                var state = new MaterialPropertyBlock();
                seat.GetPropertyBlock(state);
                Color clean = state.GetColor("_BaseColor");
                float previousWear = -1f;
                foreach (int level in new[] { 1, 2, 3, 4, 5, 6, 7, 4, 1 })
                {
                    Assert.That(home.DebugWindow.Open(), Is.True);
                    if (home.ApartmentDays.AppliedDayNumber != level)
                        Assert.That(home.DebugWindow.TrySetHomeAppearance(level), Is.True);
                    Assert.That(home.DebugWindow.Close(), Is.True);
                    yield return null;
                    Assert.That(home.ApartmentDays.AppliedDayNumber, Is.EqualTo(level));
                    CheckFinishes();
                    var witness = renderers.First(r => r.name == witnesses[level - 1]);
                    Assert.That(witness.gameObject.activeInHierarchy, Is.True, witness.name);
                    witness.GetPropertyBlock(state);
                    Assert.That(state.GetTexture("_BaseMap"), Is.SameAs(calendarAtlas), witness.name);
                    seat.GetPropertyBlock(state);
                    float wear = state.GetVector("_SurfaceDamageMode").x;
                    float t = (level - 1) / 6f;
                    Assert.That(wear, Is.EqualTo(t * (.82f + .18f * t)).Within(.001f));
                    if (level == 1) Assert.That(state.GetColor("_BaseColor"), Is.EqualTo(clean));
                    Assert.That(home.BalconyDoor.IsSealed, Is.EqualTo(level == 7));
                    AssertBalconyCapsuleCrossing(home, true);
                    if (wear > previousWear)
                    {
                        Photo("level-" + level, new Vector3(-2.05f,2.29f,-3.28f), new Vector3(-5.21f,.74f,.80f), 73f);
                        Photo("kitchen-" + level, new Vector3(-4.91f,1.78f,1.12f), new Vector3(-5.94f,.97f,2.88f), 66f);
                    }
                    if (level == 7)
                        Photo("sealed", new Vector3(3.70f, 1.52f, -1.19f), new Vector3(5.63f, .93f, -.43f), 72f);
                    previousWear = wear;
                }
                GameSessionState.CommitHomeSleepAppearance();
                Assert.That(GameSessionState.HomeAppearanceDayNumber, Is.EqualTo(1));
                Assert.That(home.DebugWindow.Open(), Is.True);
                Assert.That(home.DebugWindow.TrySetHomeAppearance(7), Is.True);
                Assert.That(home.DebugWindow.Close(), Is.True);
                Assert.That(GameSessionState.GameDayNumber, Is.EqualTo(1));
                Assert.That(home.ApartmentDays.AppliedDayNumber, Is.EqualTo(7));
                Assert.That(home.BalconyDoor.IsSealed, Is.True);
                CheckFinishes();
                yield return SceneManager.LoadSceneAsync(SceneIds.MainMenu, LoadSceneMode.Single);
            }
            finally
            {
                Time.captureDeltaTime = previousStep;
                GameSessionState.BeginNewGame();
            }
        }
    }
}
