using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace BarPromenade.Tests.PlayMode
{
    public sealed class HomeInteriorPresentationPlayModeTests
    {
        private const float TimeoutSeconds = 15f;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            GameSessionState.BeginNewGame();
            GameSessionState.TrySetDebugGameDay(3);
            GameSessionState.TrySetDebugHomeAppearance(3);
            GameSessionState.EnterHome();
            GameSessionState.ResetDrinkingState();
            GameSessionState.ResetEconomyState();
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Scene homeScene =
                SceneManager.GetSceneByName(
                    SceneIds.HomeInterior);
            if (homeScene.IsValid() && homeScene.isLoaded)
            {
                Scene cleanupScene =
                    SceneManager.CreateScene(
                        "Home Presentation Test Cleanup");
                SceneManager.SetActiveScene(cleanupScene);
                AsyncOperation unload =
                    SceneManager.UnloadSceneAsync(homeScene);
                if (unload != null)
                {
                    while (!unload.isDone)
                    {
                        yield return null;
                    }
                }
            }

            GameSessionState.BeginNewGame();
            yield return null;
        }

        [UnityTest]
        [PrebuildSetup(typeof(HomeInteriorCaptureAssetsSetup))]
        public IEnumerator DiningCorner_WallpaperMeetsWithoutOverlap()
        {
            GameSessionState.TryStartGameTimeAt(5 * 60 + 32);
            Assert.That(GameSessionState.TrySetDebugHomeAppearance(7), Is.True);
            yield return SceneManager.LoadSceneAsync(SceneIds.HomeInterior, LoadSceneMode.Single);
            var home = Object.FindAnyObjectByType<HomeInteriorRoot>();
            Assert.That(home.ApartmentDays.AppliedDayNumber, Is.EqualTo(7));
            Bounds west = home.Room.Find("Home Locked Room West Wall").GetComponent<Renderer>().bounds;
            Bounds front = home.Room.Find("Home Locked Room Front Left").GetComponent<Renderer>().bounds;
            Bounds solid = home.Room.Find("Home Locked Room Collision").GetComponent<BoxCollider>().bounds;
            Assert.That(west.min.z, Is.EqualTo(front.max.z).Within(.0001f),
                "The runs must meet behind the wallpaper without a gap or double faces.");
            Assert.That(west.min.x, Is.EqualTo(front.min.x).Within(.0001f));
            Assert.That(front.min.x, Is.EqualTo(solid.min.x).Within(.0001f));
            Assert.That(front.min.z, Is.EqualTo(solid.min.z).Within(.0001f));

            if (System.Environment.GetEnvironmentVariable("BARGAME_CAPTURE_HOME_CORNER") != "1") yield break;
            home.Player.Motor.Teleport(home.Room.TransformPoint(
                new Vector3(-2.9f, PlayerFactory.GroundedRootOffset, -1f)));
            home.Player.GameObject.transform.rotation = Quaternion.Euler(0f, -30f, 0f);
            home.CameraFollow.SetCinematicMotionEnabled(false);
            home.CameraFollow.RotatePitch(-home.CameraFollow.CurrentOrbitPitch);
            foreach (int yaw in new[] { -34, -30, -26 })
            {
                home.CameraFollow.RotateYaw(yaw - home.CameraFollow.WalkingYaw);
                home.CameraFollow.Snap();
                yield return null;
                AreaCaptureFixture.CaptureCurrentCamera(home.CameraFollow.Camera, "HomeCorner", $"view{yaw}", 1280, 720);
            }
        }

        [UnityTest]
        [Category("HomeCameraComposition")]
        public IEnumerator
            HomeScene_ShoulderViewReturnsFromBathroomWithAtmosphere()
        {
            AsyncOperation load =
                SceneManager.LoadSceneAsync(
                    SceneIds.HomeInterior,
                    LoadSceneMode.Single);
            Assert.That(load, Is.Not.Null);
            while (!load.isDone)
            {
                yield return null;
            }

            HomeInteriorRoot home = null;
            float deadline =
                Time.realtimeSinceStartup + TimeoutSeconds;
            while (Time.realtimeSinceStartup < deadline)
            {
                home =
                    Object.FindAnyObjectByType<
                        HomeInteriorRoot>();
                if (home != null && home.IsInitialized)
                {
                    break;
                }

                yield return null;
            }

            Assert.That(home, Is.Not.Null);
            Assert.That(home.IsInitialized, Is.True);
            Assert.That(home.PauseMenu, Is.Not.Null);
            Assert.That(home.PauseMenu.IsInitialized, Is.True);
            Assert.That(home.Inventory, Is.Not.Null);
            Assert.That(home.Inventory.IsInitialized, Is.True);
            Assert.That(
                GameAudioMixer.CurrentProfile,
                Is.EqualTo(GameAudioProfile.Home));
            Assert.That(home.Atmosphere, Is.Not.Null);
            Assert.That(home.Atmosphere.IsInitialized, Is.True);
            Assert.That(
                home.Atmosphere.PracticalLights,
                Has.Count.EqualTo(HomeInteriorAtmosphere.MaximumPracticalLights));
            Assert.That(
                home.Atmosphere.BathroomSpillLight,
                Is.Not.Null);
            Renderer exitDoorRenderer = AssertRequiredObject(
                home.Room,
                "Home Exit Door").GetComponent<Renderer>();
            Assert.That(exitDoorRenderer, Is.Not.Null);
            Light bathroomSpillLight =
                home.Atmosphere.BathroomSpillLight;
            Assert.That(
                bathroomSpillLight.cullingMask &
                (1 << exitDoorRenderer.gameObject.layer),
                Is.Not.EqualTo(0));
            Assert.That(
                Vector3.Distance(
                    bathroomSpillLight.transform.position,
                    exitDoorRenderer.bounds.center),
                Is.LessThan(bathroomSpillLight.range));
            Vector3 exitDoorDirection =
                (exitDoorRenderer.bounds.center -
                 bathroomSpillLight.transform.position).normalized;
            Assert.That(
                Vector3.Angle(
                    bathroomSpillLight.transform.forward,
                    exitDoorDirection),
                Is.LessThan(
                    bathroomSpillLight.innerSpotAngle * 0.5f),
                "The apartment exit must remain inside the spill's " +
                "full-strength inner cone.");
            Assert.That(
                bathroomSpillLight.transform.localPosition.x,
                Is.InRange(
                    home.Layout.BathroomDoorway.xMin,
                    home.Layout.BathroomDoorway.xMax));
            Assert.That(
                bathroomSpillLight.transform.localPosition.z,
                Is.GreaterThan(home.Layout.BathroomBounds.yMin),
                "The spill source must sit inside the bathroom threshold.");
            Assert.That(
                bathroomSpillLight.color.b,
                Is.GreaterThan(bathroomSpillLight.color.r));
            Assert.That(
                bathroomSpillLight.shadows,
                Is.EqualTo(LightShadows.Hard));
            Assert.That(RenderSettings.fog, Is.False);

            Transform toiletBowl = AssertRequiredObject(
                home.Room,
                "Home Bathroom Toilet Bowl");
            Transform toiletCistern = AssertRequiredObject(
                home.Room,
                "Home Bathroom Toilet Cistern");
            Assert.That(
                toiletCistern.position.x,
                Is.GreaterThan(toiletBowl.position.x + 0.25f),
                "The toilet cistern must back onto the right-hand wall.");
            Assert.That(
                toiletCistern.GetComponent<Renderer>().bounds.size.z,
                Is.GreaterThan(
                    toiletCistern.GetComponent<Renderer>().bounds.size.x),
                "The toilet cistern must run parallel to the right-hand wall.");
            AssertRequiredObject(
                home.Room,
                "Home Bathroom Shower Tray");
            AssertRequiredObject(
                home.Room,
                "Home Bathroom Cracked Mirror");
            AssertRequiredObject(
                home.Room,
                "Day2 Table Bottle 0");
            AssertRequiredObject(
                home.Room,
                "Home Old Radio");
            AssertEntryWallSealed(home);
            AssertFurnitureOcclusionCoverage(home);
            Transform mainEmitter = AssertRequiredObject(
                home.Room,
                "Home Main Dirty Bulb");
            Transform bathroomEmitter = AssertRequiredObject(
                home.Room,
                "Home Bathroom Cold Tube");
            HomeBathroomLightFixture bathroomFixture =
                bathroomEmitter.GetComponent<
                    HomeBathroomLightFixture>();
            Assert.That(bathroomFixture, Is.Not.Null);
            Assert.That(bathroomFixture.IsInitialized, Is.True);
            Assert.That(
                home.Atmosphere.BathroomFlicker,
                Is.Not.Null);
            Assert.That(
                home.Atmosphere.BathroomFlicker.Fixture,
                Is.SameAs(bathroomFixture));
            Assert.That(
                home.Atmosphere.BathroomFlicker.BathroomLight,
                Is.SameAs(home.Atmosphere.PracticalLights[1]));
            Assert.That(
                home.Atmosphere.BathroomFlicker.SpillLight,
                Is.SameAs(bathroomSpillLight));
            Assert.That(
                home.Soundscape.BoundBathroomFlicker,
                Is.SameAs(home.Atmosphere.BathroomFlicker),
                "The composed Home root must bind each visual flicker " +
                "edge to the bathroom crackle source.");
            AssertPracticalEmitter(
                mainEmitter,
                home.Atmosphere.PracticalLights[0],
                0.08f);
            AssertPracticalEmitter(
                bathroomEmitter,
                home.Atmosphere.PracticalLights[1],
                0.45f);
            AssertPracticalHalo(
                home.Room,
                "Home Main Bulb Halo");
            AssertPracticalHalo(
                home.Room,
                "Home Bathroom Tube Halo");
            AssertRestingOn(
                home.Room,
                "Home Scarred Table",
                "Day2 Table Bottle 0");
            AssertRestingOn(
                home.Room,
                "Home Kitchen Top Left",
                "Day2 Kitchen Plate 0");
            AssertRestingOn(
                home.Room,
                "Home Battered Cabinet",
                "Home Old Radio");

            Transform bathroomWall = AssertRequiredObject(
                home.Room,
                "Home Bathroom West Wall");
            Collider bathroomWallCollider =
                bathroomWall.GetComponent<Collider>();
            Assert.That(bathroomWallCollider, Is.Not.Null);
            Assert.That(bathroomWallCollider.enabled, Is.True);
            Transform bathroomDoor = AssertRequiredObject(
                home.Room,
                "Home Bathroom Door Ajar");
            Collider bathroomDoorCollider =
                bathroomDoor.GetComponent<Collider>();
            Assert.That(bathroomDoorCollider, Is.Not.Null);
            Assert.That(bathroomDoorCollider.enabled, Is.True);
            Physics.SyncTransforms();
            Assert.That(
                bathroomDoorCollider.bounds.min.x -
                home.Layout.BathroomDoorway.xMin,
                Is.GreaterThan(0.74f),
                "The solid ajar door must still leave controller-width " +
                "clearance through the left side of the doorway.");
            for (int sample = 0; sample < 3; sample++)
            {
                float z = 0.28f + sample * 0.36f;
                Assert.That(
                    Physics.CheckCapsule(
                        new Vector3(2.10f, 0.35f, z),
                        new Vector3(2.10f, 1.41f, z),
                        0.31f,
                        ~0,
                        QueryTriggerInteraction.Ignore),
                    Is.False,
                    "The open side of the bathroom doorway must remain " +
                    "traversable by the player capsule.");
            }
            Transform bottle = AssertRequiredObject(
                home.Room,
                "Day2 Table Bottle 0");
            Assert.That(
                bottle.GetComponent<Collider>(),
                Is.Null,
                "Narrative clutter must not become a movement blocker.");

            Camera camera = Camera.main;
            Assert.That(camera, Is.Not.Null);
            Assert.That(
                camera.GetUniversalAdditionalCameraData()
                    .renderPostProcessing,
                Is.True);
            Assert.That(
                Object.FindObjectsByType<Camera>(
                    FindObjectsInactive.Exclude),
                Has.Length.EqualTo(1));
            Assert.That(
                Object.FindObjectsByType<AudioListener>(
                    FindObjectsInactive.Exclude),
                Has.Length.EqualTo(1));
            Assert.That(home.CameraFollow.FixedPoseActive, Is.False);
            Assert.That(home.FixedCamera.ActiveShotKind, Is.EqualTo(HomeCameraShotKind.MainRoom));
            Assert.That(home.Player.Visual, Is.TypeOf<Player3DCharacterPresentation>());
            Assert.That(home.Player.Motor.CameraRelativeWalking, Is.False);
            home.CameraFollow.SetCinematicMotionEnabled(false);
            home.CameraFollow.Snap();
            Vector3 mainPosition = camera.transform.position;
            Assert.That(home.CameraFollow.FollowFieldOfView, Is.EqualTo(62f));
            Assert.That(
                home.Layout.TryGetFurniture(
                    HomeFurnitureKind.Bookcase,
                    out HomeFurnitureFootprint cornerBookcase),
                Is.True);
            Assert.That(
                cornerBookcase.Bounds.Contains(
                    new Vector2(
                        mainPosition.x,
                        mainPosition.z)),
                Is.False,
                "The lower entrance camera must stand clear of the bookcase.");
            Transform cornerBookcaseModel = AssertRequiredObject(
                home.Room,
                "Home Battered Cabinet");
            Collider cornerBookcaseCollider =
                cornerBookcaseModel.GetComponent<Collider>();
            Assert.That(cornerBookcaseCollider, Is.Not.Null);
            Assert.That(cornerBookcaseCollider.enabled, Is.True);
            CharacterController playerController =
                home.Player.GameObject
                    .GetComponent<CharacterController>();
            Assert.That(playerController, Is.Not.Null);
            Assert.That(
                cornerBookcaseCollider.bounds.size.y,
                Is.GreaterThan(
                    playerController.stepOffset +
                    playerController.skinWidth),
                "The foreground bookcase must remain a real movement blocker.");
            Assert.That(
                cornerBookcaseCollider.bounds.Contains(mainPosition),
                Is.False,
                "The lower fixed camera must not sit inside the bookcase.");
            AssertPlayerVisible(camera, home.Player.GameObject.transform);
            // The player can turn around to look at the entry fixtures.
            home.CameraFollow.RotateYaw(180f - home.CameraFollow.WalkingYaw);
            home.CameraFollow.RotatePitch(-14f - home.CameraFollow.CurrentOrbitPitch);
            home.CameraFollow.Snap();
            AssertEntryDoorLamp(
                home,
                camera,
                exitDoorRenderer);
            home.CameraFollow.RotateYaw(-home.CameraFollow.WalkingYaw);
            home.CameraFollow.RotatePitch(13f - home.CameraFollow.CurrentOrbitPitch);
            home.CameraFollow.Snap();
            foreach (var (position, zone) in new[]
            {
                (new Vector3(cornerBookcase.Bounds.xMax + playerController.radius + .02f, .12f, -2.25f),
                    HomeCameraShotKind.HomeSofa),
                (new Vector3(-4.85f, .12f, 1.80f), HomeCameraShotKind.HomeKitchen),
                (home.Layout.PlayerSpawn, HomeCameraShotKind.MainRoom)
            })
            {
                home.Player.Motor.Teleport(position);
                yield return null;
                yield return null;
                Assert.That(home.FixedCamera.ActiveShotKind, Is.EqualTo(zone));
                Assert.That(home.CameraFollow.FixedPoseActive, Is.False);
                home.CameraFollow.Snap();
                AssertPlayerVisible(camera, home.Player.GameObject.transform);
                Assert.That(Physics.CheckSphere(camera.transform.position, .08f, ~0,
                    QueryTriggerInteraction.Ignore), Is.False);
            }
            AssertForegroundBookcaseOcclusionContract(home, cornerBookcaseCollider);

            Quaternion playerHeading = home.Player.GameObject.transform.rotation;
            home.Player.Motor.Teleport(
                new Vector3(2.40f, 0.12f, 1.30f));
            yield return null;

            Assert.That(
                home.FixedCamera.ActiveShotKind,
                Is.EqualTo(HomeCameraShotKind.Bathroom));
            Assert.That(
                home.CameraFollow.FixedBaseFieldOfView,
                Is.EqualTo(78f).Within(0.001f));
            AssertEmitterVisible(camera, bathroomEmitter);
            AssertPlayerPresentationInFrame(
                camera,
                home.Player.Visual,
                requireWholeBody: false);
            Assert.That(
                Vector3.Distance(
                    camera.transform.position,
                    home.CameraFollow.FixedBasePosition),
                Is.LessThan(0.001f));
            AssertPlayerVisible(camera, home.Player.GameObject.transform);
            Quaternion bathroomRotation =
                home.CameraFollow.FixedFocusedRotation;
            Assert.That(
                Quaternion.Angle(playerHeading,
                    home.Player.GameObject.transform.rotation),
                Is.LessThan(0.01f),
                "The bathroom cut must preserve the hero's tank-control heading.");
            Assert.That(
                Physics.CheckSphere(
                    camera.transform.position,
                    0.08f,
                    ~0,
                    QueryTriggerInteraction.Ignore),
                Is.False,
                "The bathroom fixed-camera anchor must not intersect geometry.");

            home.CameraFollow.RotateYaw(120f);
            yield return null;
            Assert.That(
                Vector3.Distance(
                    camera.transform.position,
                    home.CameraFollow.FixedBasePosition),
                Is.LessThan(0.001f));
            Assert.That(
                Quaternion.Angle(
                    camera.transform.rotation,
                    bathroomRotation),
                Is.LessThan(0.01f));

            home.Player.Motor.Teleport(
                home.Layout.PlayerSpawn);
            yield return null;

            Assert.That(
                home.FixedCamera.ActiveShotKind,
                Is.EqualTo(HomeCameraShotKind.MainRoom));
            Assert.That(home.CameraFollow.FixedPoseActive, Is.False);
            Assert.That(camera.fieldOfView, Is.EqualTo(62f).Within(.1f));
            AssertPlayerVisible(camera, home.Player.GameObject.transform);
            LogAssert.NoUnexpectedReceived();
        }

        private static void AssertRestingOn(
            Transform root,
            string supportName,
            string itemName,
            float tolerance = 0.04f)
        {
            Renderer support =
                AssertRequiredObject(
                    root,
                    supportName)
                    .GetComponent<Renderer>();
            Renderer item =
                AssertRequiredObject(
                    root,
                    itemName)
                    .GetComponent<Renderer>();
            Assert.That(support, Is.Not.Null);
            Assert.That(item, Is.Not.Null);
            float separation =
                item.bounds.min.y -
                support.bounds.max.y;
            Assert.That(
                separation,
                Is.InRange(-tolerance, tolerance),
                $"'{itemName}' must rest on '{supportName}' instead of " +
                "floating or intersecting deeply.");
        }

        private static void AssertForegroundBookcaseOcclusionContract(
            HomeInteriorRoot home,
            Collider blockingCollider)
        {
            Assert.That(home.OcclusionRegistry, Is.Not.Null);
            Assert.That(home.PlayerOcclusion, Is.Not.Null);
            Assert.That(home.PlayerOcclusion.IsInitialized, Is.True);
            Assert.That(
                home.OcclusionRegistry.TryGetGroup(
                    "home.furniture.bookcase",
                    out HomeOccluderGroup group),
                Is.True);

            Assert.That(
                group.Kind,
                Is.EqualTo(HomeOccluderKind.FurnitureBlocker));
            Assert.That(group.Renderers, Is.Not.Empty);
            Assert.That(blockingCollider, Is.Not.Null);
            Assert.That(blockingCollider.enabled, Is.True);
            Assert.That(
                blockingCollider.gameObject.activeInHierarchy,
                Is.True,
                "Visual cutaway must not alter the blocking geometry.");
            for (int index = 0;
                 index < group.Renderers.Count;
                 index++)
            {
                Assert.That(
                    group.Renderers[index].sharedMaterial,
                    Is.SameAs(HomeOcclusionResources.DitherMaterial));
            }
            Assert.That(home.PlayerOcclusion.GetVisibility(group), Is.EqualTo(1f));
        }

        private static void AssertFurnitureOcclusionCoverage(
            HomeInteriorRoot home)
        {
            Assert.That(
                home.OcclusionRegistry.TryGetGroup(
                    "home.furniture.bed",
                    out HomeOccluderGroup sleepingSofaGroup),
                Is.True);
            Renderer sofaLaundry =
                AssertRequiredObject(
                    home.Room,
                    "Day3 Sofa Foot Linen")
                    .GetComponent<Renderer>();
            Assert.That(sofaLaundry, Is.Not.Null);
            Assert.That(
                sleepingSofaGroup.Renderers,
                Does.Contain(sofaLaundry),
                "Laundry left on the sleeping sofa must reveal with its shared bed group.");

            Assert.That(
                home.OcclusionRegistry.TryGetGroup(
                    "home.furniture.alarm-clock",
                    out HomeOccluderGroup alarmGroup),
                Is.True);
            Assert.That(
                alarmGroup.Kind,
                Is.EqualTo(HomeOccluderKind.FurnitureBlocker));
            string[] opaquePartNames =
            {
                "Home Alarm Clock Nightstand",
                "Home Alarm Clock Nightstand Top",
                "Home Alarm Clock Nightstand Handle",
                "Alarm Clock Body",
                "Alarm Clock Face",
                "Alarm Clock Snooze"
            };
            for (int index = 0;
                 index < opaquePartNames.Length;
                 index++)
            {
                Renderer renderer =
                    AssertRequiredObject(
                        home.Room,
                        opaquePartNames[index])
                        .GetComponent<Renderer>();
                Assert.That(renderer, Is.Not.Null);
                Assert.That(
                    alarmGroup.Renderers,
                    Does.Contain(renderer));
                Assert.That(
                    renderer.sharedMaterial,
                    Is.SameAs(HomeOcclusionResources.DitherMaterial));
            }

            Renderer displaySegment =
                AssertRequiredObject(
                    home.Room,
                    "Alarm Clock Digit 0 Segment 0")
                    .GetComponent<Renderer>();
            Assert.That(displaySegment, Is.Not.Null);
            for (int index = 0;
                 index < alarmGroup.Renderers.Count;
                 index++)
            {
                Assert.That(
                    alarmGroup.Renderers[index],
                    Is.Not.SameAs(displaySegment),
                    "Emissive clock digits must remain outside the cutaway.");
            }
            Assert.That(
                displaySegment.sharedMaterial,
                Is.Not.SameAs(HomeOcclusionResources.DitherMaterial));
        }

        private static void AssertEntryWallSealed(
            HomeInteriorRoot home)
        {
            Renderer leftWall =
                AssertRequiredObject(
                    home.Room,
                    "Home Entry Wall Left")
                    .GetComponent<Renderer>();
            Renderer leftInfill =
                AssertRequiredObject(
                    home.Room,
                    "Home Entry Wall Left Door Infill")
                    .GetComponent<Renderer>();
            Renderer door =
                AssertRequiredObject(
                    home.Room,
                    "Home Entry Door Frame")
                    .GetComponent<Renderer>();
            Renderer rightInfill =
                AssertRequiredObject(
                    home.Room,
                    "Home Entry Wall Right Door Infill")
                    .GetComponent<Renderer>();
            Renderer rightWall =
                AssertRequiredObject(
                    home.Room,
                    "Home Entry Wall Right")
                    .GetComponent<Renderer>();
            Renderer transom =
                AssertRequiredObject(
                    home.Room,
                    "Home Entry Door Transom Infill")
                    .GetComponent<Renderer>();
            Renderer lintel =
                AssertRequiredObject(
                    home.Room,
                    "Home Entry Lintel")
                    .GetComponent<Renderer>();

            AssertBoundsMeet(
                leftWall.bounds.max.x,
                leftInfill.bounds.min.x);
            AssertBoundsMeet(
                leftInfill.bounds.max.x,
                door.bounds.min.x);
            AssertBoundsMeet(
                door.bounds.max.x,
                rightInfill.bounds.min.x);
            AssertBoundsMeet(
                rightInfill.bounds.max.x,
                rightWall.bounds.min.x);
            AssertBoundsMeet(
                door.bounds.max.y,
                transom.bounds.min.y);
            AssertBoundsMeet(
                transom.bounds.max.y,
                lintel.bounds.min.y);
            Assert.That(
                leftInfill.GetComponent<Collider>(),
                Is.Not.Null);
            Assert.That(
                rightInfill.GetComponent<Collider>(),
                Is.Not.Null);
            Assert.That(
                transom.GetComponent<Collider>(),
                Is.Not.Null);
            Assert.That(
                door.GetComponent<Collider>(),
                Is.Null);
            Assert.That(
                home.transform.Find("Home Exit Header"),
                Is.Null,
                "The old emissive exit header must not intrude into the " +
                "main-camera frame.");
        }

        private static void AssertBoundsMeet(
            float first,
            float second)
        {
            Assert.That(
                first,
                Is.EqualTo(second)
                    .Within(0.002f),
                "The entry shell must not leave a visible gap.");
        }

        private static void AssertPracticalEmitter(
            Transform emitter,
            Light light,
            float maximumDistance)
        {
            Renderer renderer = emitter.GetComponent<Renderer>();
            Assert.That(renderer, Is.Not.Null);
            Assert.That(
                renderer.sharedMaterial,
                Is.SameAs(CityNightResources.EmissiveMaterial));
            var properties = new MaterialPropertyBlock();
            renderer.GetPropertyBlock(properties);
            Color hdrColor = properties.GetColor(
                Shader.PropertyToID("_BaseColor"));
            Assert.That(
                Mathf.Max(
                    hdrColor.r,
                    Mathf.Max(hdrColor.g, hdrColor.b)),
                Is.GreaterThan(1.10f),
                $"'{emitter.name}' must exceed the Home Bloom threshold.");
            Assert.That(
                Vector3.Distance(
                    emitter.position,
                    light.transform.position),
                Is.LessThanOrEqualTo(maximumDistance),
                $"'{light.name}' must originate at its visible fixture.");
        }

        private static void AssertEntryDoorLamp(
            HomeInteriorRoot home,
            Camera camera,
            Renderer exitDoorRenderer)
        {
            Transform lamp = AssertRequiredObject(
                home.Room,
                "Home Entry Door Lamp");
            Transform housing = AssertRequiredObject(
                lamp,
                "Home Entry Door Lamp Housing");
            Transform hood = AssertRequiredObject(
                lamp,
                "Home Entry Door Lamp Hood");
            Transform glow = AssertRequiredObject(
                lamp,
                "Home Entry Door Lamp Glow");
            Transform haloTransform = AssertRequiredObject(
                lamp,
                "Home Entry Door Lamp Halo");

            Assert.That(lamp.parent, Is.SameAs(home.Room));
            Assert.That(
                lamp.GetComponentsInChildren<Collider>(true),
                Is.Empty,
                "The small wall fixture must not block the player.");
            Assert.That(
                home.Atmosphere.GetComponentsInChildren<Light>(true),
                Has.Length.EqualTo(
                    HomeInteriorAtmosphere.MaximumRealtimeLights));

            Renderer housingRenderer =
                housing.GetComponent<Renderer>();
            Renderer hoodRenderer = hood.GetComponent<Renderer>();
            Renderer glowRenderer = glow.GetComponent<Renderer>();
            Assert.That(housingRenderer, Is.Not.Null);
            Assert.That(hoodRenderer, Is.Not.Null);
            Assert.That(glowRenderer, Is.Not.Null);
            Assert.That(
                glowRenderer.sharedMaterial,
                Is.SameAs(CityNightResources.EmissiveMaterial));
            var properties = new MaterialPropertyBlock();
            glowRenderer.GetPropertyBlock(properties);
            Color hdrColor = properties.GetColor(
                Shader.PropertyToID("_BaseColor"));
            Assert.That(
                Mathf.Max(
                    hdrColor.r,
                    Mathf.Max(hdrColor.g, hdrColor.b)),
                Is.GreaterThan(1.10f),
                "The entry lamp must cross the Home bloom threshold.");

            CityLightHalo halo =
                haloTransform.GetComponent<CityLightHalo>();
            Assert.That(halo, Is.Not.Null);
            Assert.That(halo.IsVisible, Is.True);
            Assert.That(
                halo.HaloRenderer.sharedMaterial,
                Is.SameAs(CityNightResources.AtmosphereMaterial));

            Light entryDoorLight = home.Atmosphere.EntryDoorLight;
            Assert.That(entryDoorLight, Is.Not.Null);
            Assert.That(entryDoorLight.enabled, Is.True);
            Assert.That(
                entryDoorLight.type,
                Is.EqualTo(LightType.Spot));
            Assert.That(
                entryDoorLight.intensity,
                Is.GreaterThanOrEqualTo(8f));
            Assert.That(
                entryDoorLight.color.r,
                Is.GreaterThan(entryDoorLight.color.g));
            Assert.That(
                entryDoorLight.color.g,
                Is.GreaterThan(entryDoorLight.color.b));
            Assert.That(
                Vector3.Distance(
                    entryDoorLight.transform.position,
                    glowRenderer.bounds.center),
                Is.LessThanOrEqualTo(0.12f),
                "The real light must originate at the visible door lamp.");

            Vector3 doorDirection =
                (exitDoorRenderer.bounds.center -
                 entryDoorLight.transform.position).normalized;
            Assert.That(
                Vector3.Distance(
                    entryDoorLight.transform.position,
                    exitDoorRenderer.bounds.center),
                Is.LessThan(entryDoorLight.range));
            Assert.That(
                Vector3.Angle(
                    entryDoorLight.transform.forward,
                    doorDirection),
                Is.LessThan(entryDoorLight.spotAngle * 0.5f),
                "The door must sit inside the lamp's cone.");

            Vector3 floorPoolCenter =
                home.Room.TransformPoint(
                    new Vector3(0f, 0.05f, -2.75f));
            Vector3 floorPoolDirection =
                (floorPoolCenter -
                 entryDoorLight.transform.position).normalized;
            Assert.That(
                Vector3.Distance(
                    entryDoorLight.transform.position,
                    floorPoolCenter),
                Is.LessThan(entryDoorLight.range));
            Assert.That(
                Vector3.Angle(
                    entryDoorLight.transform.forward,
                    floorPoolDirection),
                Is.LessThan(entryDoorLight.innerSpotAngle * 0.5f),
                "The lamp must cast a visible pool onto the entry floor.");

            Bounds fixtureBounds = housingRenderer.bounds;
            fixtureBounds.Encapsulate(hoodRenderer.bounds);
            fixtureBounds.Encapsulate(glowRenderer.bounds);
            Renderer transomRenderer = AssertRequiredObject(
                    home.Room,
                    "Home Entry Door Transom Infill")
                .GetComponent<Renderer>();
            Assert.That(transomRenderer, Is.Not.Null);
            Assert.That(
                fixtureBounds.center.x,
                Is.EqualTo(exitDoorRenderer.bounds.center.x)
                    .Within(0.01f),
                "The entry lamp must stay centered over the door.");
            Assert.That(
                fixtureBounds.size.x,
                Is.LessThanOrEqualTo(0.35f),
                "The entry lamp must remain a compact object, not a header.");
            Assert.That(
                fixtureBounds.min.y,
                Is.GreaterThan(exitDoorRenderer.bounds.max.y + 0.05f));
            Assert.That(
                fixtureBounds.max.y,
                Is.LessThanOrEqualTo(
                    transomRenderer.bounds.max.y + 0.002f));

            float minX = float.PositiveInfinity;
            float minY = float.PositiveInfinity;
            float maxX = float.NegativeInfinity;
            float maxY = float.NegativeInfinity;
            GameObject validationCameraObject =
                new GameObject("Home Entry Lamp Validation Camera");
            Camera validationCamera =
                validationCameraObject.AddComponent<Camera>();
            validationCamera.CopyFrom(camera);
            validationCamera.enabled = false;
            validationCamera.transform.SetPositionAndRotation(
                camera.transform.position,
                camera.transform.rotation);
            validationCamera.aspect = 16f / 9f;
            try
            {
                for (int corner = 0; corner < 8; corner++)
                {
                    Vector3 world = fixtureBounds.center + new Vector3(
                        (corner & 1) == 0
                            ? -fixtureBounds.extents.x
                            : fixtureBounds.extents.x,
                        (corner & 2) == 0
                            ? -fixtureBounds.extents.y
                            : fixtureBounds.extents.y,
                        (corner & 4) == 0
                            ? -fixtureBounds.extents.z
                            : fixtureBounds.extents.z);
                    Vector3 viewport =
                        validationCamera.WorldToViewportPoint(world);
                    Assert.That(viewport.z, Is.GreaterThan(0f));
                    minX = Mathf.Min(minX, viewport.x);
                    minY = Mathf.Min(minY, viewport.y);
                    maxX = Mathf.Max(maxX, viewport.x);
                    maxY = Mathf.Max(maxY, viewport.y);
                }
            }
            finally
            {
                Object.DestroyImmediate(validationCameraObject);
            }

            Assert.That(minX, Is.GreaterThanOrEqualTo(0.02f));
            Assert.That(minY, Is.GreaterThanOrEqualTo(0.02f));
            Assert.That(
                maxX,
                Is.LessThanOrEqualTo(0.97f),
                "The compact lamp must not intrude into the right frame edge.");
            Assert.That(
                maxY,
                Is.LessThanOrEqualTo(0.97f),
                "The compact lamp must not intrude into the top frame edge.");
        }

        private static void AssertPracticalHalo(
            Transform root,
            string haloName)
        {
            CityLightHalo halo =
                AssertRequiredObject(root, haloName)
                    .GetComponent<CityLightHalo>();
            Assert.That(halo, Is.Not.Null);
            Assert.That(halo.IsVisible, Is.True);
            Assert.That(
                halo.HaloRenderer.sharedMaterial,
                Is.SameAs(CityNightResources.AtmosphereMaterial));
        }

        private static void AssertEmitterVisible(
            Camera camera,
            Transform emitter)
        {
            Vector3 viewport =
                camera.WorldToViewportPoint(emitter.position);
            Assert.That(viewport.z, Is.GreaterThan(0f));
            Assert.That(viewport.x, Is.InRange(0.05f, 0.95f));
            Assert.That(viewport.y, Is.InRange(0.05f, 0.95f));
        }

        /// <param name="requireWholeBody">
        /// True where the shot is composed to hold a standing man whole.
        /// In the bathroom doorway, the player passes directly below
        /// the camera. Allow a close crop while keeping the head visible.
        /// </param>
        private static void AssertPlayerPresentationInFrame(
            Camera camera,
            IPlayerPresentation presentation,
            bool requireWholeBody = true)
        {
            Assert.That(presentation, Is.Not.Null);
            Assert.That(presentation.Renderers, Is.Not.Empty);
            Bounds bounds = default;
            bool hasBounds = false;
            for (int index = 0;
                 index < presentation.Renderers.Count;
                 index++)
            {
                Renderer renderer = presentation.Renderers[index];
                if (renderer == null || !renderer.enabled)
                {
                    continue;
                }

                if (!hasBounds)
                {
                    bounds = renderer.bounds;
                    hasBounds = true;
                }
                else
                {
                    bounds.Encapsulate(renderer.bounds);
                }
            }

            Assert.That(hasBounds, Is.True);
            float minX = float.PositiveInfinity;
            float minY = float.PositiveInfinity;
            float maxX = float.NegativeInfinity;
            float maxY = float.NegativeInfinity;
            for (int corner = 0; corner < 8; corner++)
            {
                Vector3 world = bounds.center + new Vector3(
                    (corner & 1) == 0
                        ? -bounds.extents.x
                        : bounds.extents.x,
                    (corner & 2) == 0
                        ? -bounds.extents.y
                        : bounds.extents.y,
                    (corner & 4) == 0
                        ? -bounds.extents.z
                        : bounds.extents.z);
                Vector3 viewport = camera.WorldToViewportPoint(
                    world);
                Assert.That(viewport.z, Is.GreaterThan(0f));
                minX = Mathf.Min(minX, viewport.x);
                minY = Mathf.Min(minY, viewport.y);
                maxX = Mathf.Max(maxX, viewport.x);
                maxY = Mathf.Max(maxY, viewport.y);
            }

            Assert.That(minX, Is.GreaterThanOrEqualTo(0.02f));
            Assert.That(maxX, Is.LessThanOrEqualTo(0.98f));
            Assert.That(maxY, Is.LessThanOrEqualTo(0.98f));
            if (requireWholeBody)
            {
                Assert.That(minY, Is.GreaterThanOrEqualTo(0.02f));
            }
            else
            {
                // Half of him, at least, and the half with his head in it.
                Assert.That(
                    maxY - Mathf.Max(minY, 0f),
                    Is.GreaterThan(0.5f * (maxY - minY)),
                    "A close shot may cut his boots, not most of him.");
            }

            float width = maxX - minX;
            float height = maxY - minY;
            Assert.That(width, Is.GreaterThan(0.005f));
            Assert.That(height, Is.GreaterThan(0.01f));
            Assert.That(
                height / width,
                Is.GreaterThan(1.05f),
                "The standing 3D hero must remain recognizably upright " +
                "in every authored Home shot.");
        }

        private static Transform AssertRequiredObject(
            Transform root,
            string objectName)
        {
            Transform[] transforms =
                root.GetComponentsInChildren<Transform>(true);
            for (int index = 0; index < transforms.Length; index++)
            {
                if (transforms[index].name == objectName)
                {
                    return transforms[index];
                }
            }

            Assert.Fail(
                $"Required home presentation object '{objectName}' was not built.");
            return null;
        }

        private static void AssertPlayerVisible(
            Camera camera,
            Transform player)
        {
            Vector3 viewport =
                camera.WorldToViewportPoint(
                    player.position + Vector3.up);
            Assert.That(viewport.z, Is.GreaterThan(0f));
            Assert.That(
                viewport.x,
                Is.InRange(0.05f, 0.95f));
            Assert.That(
                viewport.y,
                Is.InRange(0.08f, 0.94f));
        }

    }
}
