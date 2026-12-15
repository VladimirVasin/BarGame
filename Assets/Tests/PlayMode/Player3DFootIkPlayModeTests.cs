using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace BarPromenade.Tests.PlayMode
{
    /// <summary>
    /// The hero's per-foot leg-IK layer against real colliders: a flat
    /// floor keeps the legacy grounding band, a kerb under one boot lifts
    /// that boot alone, a render-only tread on the <c>FootProbe</c> layer
    /// is a floor for the boots but not for the controller, and the late
    /// layer reapplies to the same pose.
    ///
    /// The hero stands still (the motor is disabled) on a cube whose top
    /// face is <c>y = 0</c>, with its root at
    /// <see cref="PlayerFactory.GroundedRootOffset"/>. The clock is pinned
    /// so every frame count below is a duration.
    /// </summary>
    public sealed partial class Player3DFootIkPlayModeTests
    {
        private const float PinnedFrameSeconds = 1f / 60f;
        private const float GroundTopY = 0f;
        private const float KerbHeight = 0.06f;
        private const float BlockHeight = 0.10f;
        private const float SoleTolerance = 0.005f;
        private const float RaisedSoleTolerance = 0.015f;
        private const float StepFootprint = 0.6f;

        private GameObject groundObject;
        private GameObject cameraObject;
        private GameObject playerObject;
        private GameObject stepObject;
        private PlayerRuntime player;
        private Player3DCharacterPresentation presentation;
        private Player3DAssetRegistry registry;
        private Mesh bakedFootMesh;
        private readonly List<Vector3> bakedFootVertices =
            new List<Vector3>();

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            Time.captureDeltaTime = PinnedFrameSeconds;

            groundObject = GameObject.CreatePrimitive(PrimitiveType.Cube);
            groundObject.name = "Foot IK Test Ground";
            groundObject.transform.position =
                new Vector3(0f, GroundTopY - 0.1f, 0f);
            groundObject.transform.localScale = new Vector3(8f, 0.2f, 8f);

            cameraObject = new GameObject("Foot IK Test Camera");
            Camera camera = cameraObject.AddComponent<Camera>();
            camera.enabled = false;

            player = PlayerFactory.Create(
                null,
                Vector3.up * PlayerFactory.GroundedRootOffset,
                camera,
                null,
                null);
            playerObject = player.GameObject;
            player.Motor.enabled = false;
            Assert.That(
                player.Visual,
                Is.TypeOf<Player3DCharacterPresentation>());
            presentation = (Player3DCharacterPresentation)player.Visual;
            registry = presentation.Registry;
            Assert.That(registry, Is.Not.Null);
            Assert.That(registry.Anchors.LeftFoot, Is.Not.Null);
            Assert.That(registry.Anchors.RightFoot, Is.Not.Null);
            Assert.That(registry.Anchors.Pelvis, Is.Not.Null);
            bakedFootMesh = new Mesh
            {
                name = "Foot IK Test Bake Mesh"
            };

            Physics.SyncTransforms();
            yield return null;
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (stepObject != null)
            {
                Object.Destroy(stepObject);
            }

            if (playerObject != null)
            {
                Object.Destroy(playerObject);
            }

            if (cameraObject != null)
            {
                Object.Destroy(cameraObject);
            }

            if (groundObject != null)
            {
                Object.Destroy(groundObject);
            }

            if (bakedFootMesh != null)
            {
                Object.Destroy(bakedFootMesh);
            }

            Time.captureDeltaTime = 0f;
            yield return null;
            yield return null;
        }

        [UnityTest]
        public IEnumerator FlatGround_KeepsNeutralSolesOnTheFloor()
        {
            yield return Frames(30);
            presentation.ReapplyLatePresentationPose();

            float leftSole = GetLowestVisibleMeshY(registry, "foot.L");
            float rightSole = GetLowestVisibleMeshY(registry, "foot.R");
            float floorBand = GroundTopY +
                              PlayerFactory.GroundedRootOffset +
                              SoleTolerance;
            Assert.That(
                leftSole,
                Is.InRange(GroundTopY - SoleTolerance, floorBand),
                "The idle left sole must rest on the probed floor, " +
                "floating at most the controller's skin width.");
            Assert.That(
                rightSole,
                Is.InRange(GroundTopY - SoleTolerance, floorBand),
                "The idle right sole must rest on the probed floor, " +
                "floating at most the controller's skin width.");
            Assert.That(
                presentation.LeftFootGround.HasSurface,
                Is.True,
                "The left heel ray must find the floor collider.");
            Assert.That(
                presentation.RightFootGround.HasSurface,
                Is.True,
                "The right heel ray must find the floor collider.");
            Assert.That(
                presentation.LeftFootGround.HeelY,
                Is.EqualTo(GroundTopY).Within(0.01f));
            Assert.That(
                presentation.RightFootGround.HeelY,
                Is.EqualTo(GroundTopY).Within(0.01f));
            Assert.That(
                presentation.FootIkBlend,
                Is.GreaterThanOrEqualTo(0.99f),
                "Half a second of idle must fade the leg solve fully in.");
        }

        [UnityTest]
        public IEnumerator FlatGround_WalkKeepsABootPlantedEveryFrame()
        {
            PlayerBootDeformation footwear = registry.GetComponent<PlayerBootDeformation>();
            Assert.That(footwear, Is.Not.Null);
            presentation.SetMotion(new PlayerMotionSample(
                Vector3.forward *
                Player3DCharacterPresentation.FullWalkSpeed,
                Player3DCharacterPresentation.FullWalkSpeed,
                0f));
            yield return WaitForLocomotionBlend(0.99f, 180);
            Assert.That(
                presentation.CurrentLocomotionState,
                Is.EqualTo(Player3DLocomotionState.Walk));

            const int SampleFrames = 70;
            const float PlantedBand = 0.008f;
            float firstLowerSole = float.NaN;
            float lowestLowerSole = float.PositiveInfinity;
            float highestLowerSole = float.NegativeInfinity;
            float greatestForefootRoll = 0f;
            float greatestSupportFlex = 0f;
            bool sawLeftSupport = false;
            bool sawRightSupport = false;
            for (int frame = 0; frame < SampleFrames; frame++)
            {
                yield return null;
                presentation.ReapplyLatePresentationPose();
                foreach (PlayerBootDeformation.FootBinding foot in footwear.Bindings)
                    foreach (PlayerBootDeformation.ShapeBinding shape in foot.Shapes)
                        greatestForefootRoll = Mathf.Max(greatestForefootRoll,
                            (15f * shape.Renderer.GetBlendShapeWeight(shape.Toe15) +
                             30f * shape.Renderer.GetBlendShapeWeight(shape.Toe30) +
                             45f * shape.Renderer.GetBlendShapeWeight(shape.Toe45)) / 100f);
                float lowerSole = Mathf.Min(
                    GetLowestVisibleMeshY(registry, "foot.L"),
                    GetLowestVisibleMeshY(registry, "foot.R"));
                if (frame == 0)
                {
                    firstLowerSole = lowerSole;
                }

                lowestLowerSole = Mathf.Min(lowestLowerSole, lowerSole);
                highestLowerSole = Mathf.Max(highestLowerSole, lowerSole);

                float cycle = presentation.ForwardGaitCycle;
                float legPhase = Mathf.Repeat(cycle, .5f);
                if (legPhase >= .18f && legPhase <= .32f)
                {
                    bool left = cycle < .5f;
                    Transform ankle = left ? registry.Anchors.LeftFoot : registry.Anchors.RightFoot;
                    Transform knee = ankle.parent;
                    Transform hip = knee.parent;
                    float flex = Vector3.Angle(knee.position - hip.position, ankle.position - knee.position);
                    greatestSupportFlex = Mathf.Max(greatestSupportFlex, flex);
                    sawLeftSupport |= left;
                    sawRightSupport |= !left;
                }
            }

            Assert.That(float.IsNaN(firstLowerSole), Is.False);
            Assert.That(
                lowestLowerSole,
                Is.GreaterThanOrEqualTo(firstLowerSole - PlantedBand),
                "The planted boot must not sink below its first-frame " +
                "floor contact through the walk cycle.");
            Assert.That(
                highestLowerSole,
                Is.LessThanOrEqualTo(firstLowerSole + PlantedBand),
                "The walk must keep a visible boot planted in every " +
                "sampled pose; the lower sole may not float.");
            Assert.That(
                lowestLowerSole,
                Is.GreaterThanOrEqualTo(GroundTopY - SoleTolerance),
                "No sole may pass through the probed floor.");
            Assert.That(greatestForefootRoll, Is.GreaterThan(.5f),
                "The actual walking presentation must bend the forefoot during a supported roll.");
            Assert.That(sawLeftSupport && sawRightSupport, Is.True, "Sample the middle of both support phases.");
            Assert.That(greatestSupportFlex, Is.LessThanOrEqualTo(32f),
                "The support knee should extend as the hero passes over the boot.");
        }

        [UnityTest]
        public IEnumerator CheckWatch_FromPocketsWorksStoppedAndWalking()
        {
            var input = new InputTestFixture();
            bool focused = GameInput.MovementFocused;
            input.Setup();
            try
            {
                var keyboard = InputSystem.AddDevice<Keyboard>();
                GameInput.HandleApplicationFocus(true);
                GameInput.ReadMovement();
                groundObject.transform.localScale = new Vector3(12f, .2f, 48f);
                Physics.SyncTransforms();
                var camera = cameraObject.GetComponent<Camera>();
                var follow = cameraObject.AddComponent<PlayerCameraFollow>();
                follow.Initialize(camera, playerObject.transform, false);
                var watch = playerObject.GetComponent<PlayerWatchController>();
                var capture = playerObject.AddComponent<WatchLateCapture>();
                player.Motor.enabled = true;
                for (int i = 0; i < 6; ++i) yield return null;

                foreach (bool walking in new[] { false, true })
                {
                    Time.captureDeltaTime = PinnedFrameSeconds;
                    InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W));
                    for (int i = 0; i < 260 && presentation.PocketWeight < 1f; ++i) yield return null;
                    if (!walking)
                    {
                        InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                        for (int i = 0; i < 40; ++i) yield return null;
                    }
                    Assert.That(player.Motor.PlanarVelocity.magnitude > .1f, Is.EqualTo(walking));
                    Assert.That(presentation.PocketFill(true), Is.EqualTo(1f));
                    Assert.That(presentation.PocketFill(false), Is.EqualTo(1f));
                    // The watch uses unscaled time, independent of the pinned gait clock.
                    Time.captureDeltaTime = 0f;
                    InputSystem.QueueStateEvent(keyboard, walking
                        ? new KeyboardState(Key.W, Key.H) : new KeyboardState(Key.H));
                    yield return null;
                    InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                    Assert.That(player.Motor.InputEnabled, Is.False, "One H press should take both hands.");
                    Assert.That(presentation.PocketWeight, Is.Zero);
                    double deadline = Time.unscaledTimeAsDouble + PlayerWatchController.TransitionSeconds + 1d;
                    while (!watch.IsOpen && Time.unscaledTimeAsDouble < deadline) yield return null;
                    Assert.That(watch.IsOpen, Is.True, $"Walking={walking}, progress={watch.Progress}");
                    Assert.That(watch.CuffAmount, Is.EqualTo(1f));
                    Assert.That(watch.DisplayedMinute, Is.EqualTo(GameSessionState.GameMinuteOfDay));
                    // Update restores the arm. Read the final camera and wrist in LateUpdate.
                    Vector3 dial = default;
                    capture.Pending = () => dial = camera.WorldToViewportPoint(watch.Dial.position);
                    yield return null;
                    Assert.That(dial.x, Is.InRange(.24f, .55f));
                    Assert.That(dial.y, Is.InRange(.12f, .43f));
                    Assert.That(dial.z, Is.GreaterThan(camera.nearClipPlane));

                    InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.H));
                    yield return null;
                    InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                    deadline = Time.unscaledTimeAsDouble + PlayerWatchController.TransitionSeconds + 1d;
                    while (!player.Motor.InputEnabled && Time.unscaledTimeAsDouble < deadline) yield return null;
                    Assert.That(player.Motor.InputEnabled && player.Interactor.InputEnabled, Is.True);
                    Assert.That(follow.PresentationSuspended, Is.False);
                    Assert.That(watch.CuffAmount, Is.Zero);
                    Assert.That(presentation.PocketWeight, Is.Zero);
                }
            }
            finally
            {
                input.TearDown();
                GameInput.HandleApplicationFocus(focused);
            }
        }

        [UnityTest, Explicit("Measure free walking on the actual controller and inspect both jacket contacts.")]
        public IEnumerator StreetWalk_EasesToSpeedAndFreesPocketsForRunning()
        {
            var fixture = new InputTestFixture();
            bool focused = GameInput.MovementFocused;
            var camera = cameraObject.GetComponent<Camera>();
            var oldAmbient = RenderSettings.ambientMode;
            var oldLight = RenderSettings.ambientLight;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = Color.gray;
            var key = new GameObject("Street walk key").AddComponent<Light>();
            key.type = LightType.Directional;
            key.transform.rotation = Quaternion.Euler(40f, 153f, 0f);
            key.intensity = 1.8f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.gray;
            camera.fieldOfView = 38f;
            groundObject.transform.localScale = new Vector3(12f, .2f, 48f);
            Physics.SyncTransforms();
            var motor = player.Motor;
            var panels = new Dictionary<SkinnedMeshRenderer, Mesh>();
            foreach (var part in registry.MeshBindings)
                if ((part.MeshName.StartsWith("CLO_JacketPocketHip.") || part.MeshName.StartsWith("CLO_JacketFlapHip.")) &&
                    part.Renderer is SkinnedMeshRenderer skin)
                    panels.Add(skin, skin.sharedMesh);
            fixture.Setup();
            try
            {
                var keys = InputSystem.AddDevice<Keyboard>();
                GameInput.HandleApplicationFocus(true);
                GameInput.ReadMovement();
                motor.enabled = true;
                for (int i = 0; i < 6; i++) yield return null;
                Assert.That(motor.IsGrounded, Is.True);
                Assert.That(panels.Count, Is.EqualTo(4));
                InputSystem.QueueStateEvent(keys, new KeyboardState(Key.W));
                float previous = 0f;
                for (int frame = 1; frame <= 238; frame++)
                {
                    yield return null;
                    if (frame <= 180) Assert.That(presentation.PocketWeight, Is.Zero);
                    float speed = motor.PlanarVelocity.magnitude;
                    Assert.That(speed, Is.GreaterThanOrEqualTo(previous - .01f));
                    previous = speed;
                    if (frame % 12 == 0)
                    {
                        Debug.Log($"Street start {frame}: {speed:F3} m/s, gait {presentation.LocomotionBlend:F2}, pockets {presentation.PocketWeight:F2}.");
                        if (frame == 12) Assert.That(speed, Is.InRange(.32f, .66f));
                        if (frame == 24) Assert.That(speed, Is.InRange(1.1f, 1.55f));
                        if (frame == 36) Assert.That(speed, Is.InRange(1.96f, 2.37f));
                        if (frame == 60) Assert.That(speed, Is.EqualTo(2.6f).Within(.02f));
                    }
                    if (frame == 12 || frame == 27 || frame == 42 || frame == 72)
                        Shot("walk-" + frame, new Vector3(1.55f, .18f, 2.77f));
                    if (frame == 207) Shot("entry", new Vector3(.64f, .19f, .91f));
                    if (frame == 233) Shot("side", new Vector3(-1.11f, .12f, .55f));
                    if (frame == 234) Shot("right", new Vector3(1.12f, .11f, .55f));
                    if (frame == 235) Shot("back", new Vector3(.69f, .32f, -2.84f));
                }
                AssertTucked();
                float atRelease = playerObject.transform.position.z;
                InputSystem.QueueStateEvent(keys, new KeyboardState());
                for (int frame = 1; frame <= 42; ++frame)
                {
                    yield return null;
                    float speed = motor.PlanarVelocity.magnitude;
                    Assert.That(speed, Is.LessThanOrEqualTo(previous + .01f));
                    previous = speed;
                    if (frame == 12) Assert.That(speed, Is.InRange(.62f, 1.22f));
                }
                Assert.That(motor.PlanarVelocity.magnitude, Is.LessThan(.01f));
                float coast = playerObject.transform.position.z - atRelease;
                Debug.Log($"Street release {coast:F3} m.");
                Assert.That(coast, Is.InRange(.32f, .49f));
                Shot("pause", new Vector3(-.16f, .13f, 1.05f));
                foreach (var panel in panels)
                {
                    var active = panel.Key.sharedMesh;
                    Assert.That(active, Is.Not.SameAs(panel.Value), panel.Key.name);
                    Vector3[] relaxed = panel.Value.vertices, tucked = active.vertices;
                    Assert.That(tucked.Length, Is.EqualTo(relaxed.Length));
                    var bones = panel.Key.bones;
                    Matrix4x4 pose = bones[0].localToWorldMatrix * active.bindposes[0];
                    float extension = 0f;
                    int pinned = 0;
                    for (int i = 0; i < tucked.Length; i++)
                    {
                        if (tucked[i] == relaxed[i]) ++pinned;
                        extension = Mathf.Max(extension, Vector3.Dot(playerObject.transform.forward,
                            pose.MultiplyVector(tucked[i] - relaxed[i])));
                    }
                    Debug.Log($"Loaded panel {panel.Key.name}: {extension:F3} m.");
                    Assert.That(extension, Is.InRange(.04f, .079f));
                    if (panel.Key.name.StartsWith("CLO_JacketPocketHip."))
                        Assert.That(pinned, Is.GreaterThanOrEqualTo(6),
                            "The sewn rear edge must stay attached to the jacket.");
                }
                AssertTucked();
                InputSystem.QueueStateEvent(keys, new KeyboardState(Key.W, Key.LeftShift));
                for (int frame = 1; frame <= 78; ++frame)
                {
                    yield return null;
                    if (frame == 9)
                    {
                        Assert.That(presentation.PocketWeight, Is.InRange(.1f, .88f));
                        Shot("withdraw", new Vector3(.43f, .16f, 2.36f));
                    }
                    if (frame == 21) Assert.That(presentation.PocketWeight, Is.Zero);
                }
                Assert.That(motor.PlanarVelocity.magnitude, Is.EqualTo(4.2f).Within(.03f));
                Shot("sprint", new Vector3(1.26f, .14f, 2.97f));
                foreach (var panel in panels)
                    Assert.That(panel.Key.sharedMesh, Is.SameAs(panel.Value), panel.Key.name + " must relax.");
                InputSystem.QueueStateEvent(keys, new KeyboardState(Key.W));
                for (int frame = 0; frame < 105; ++frame) yield return null;
                Assert.That(presentation.PocketWeight, Is.Zero);
                for (int frame = 0; frame < 175; ++frame) yield return null;
                AssertTucked();
                presentation.SetInteractionHandoffLocked(true);
                Assert.That(presentation.PocketWeight, Is.Zero);
                presentation.SetInteractionHandoffLocked(false);
                motor.SetInputEnabled(false);
                Assert.That(motor.PlanarVelocity, Is.EqualTo(Vector3.zero));
            }
            finally
            {
                motor.enabled = false;
                Object.Destroy(key.gameObject);
                RenderSettings.ambientMode = oldAmbient;
                RenderSettings.ambientLight = oldLight;
                fixture.TearDown();
                GameInput.HandleApplicationFocus(focused);
            }

            void Shot(string name, Vector3 offset)
            {
                presentation.ReapplyLatePresentationPose();
                var centre = registry.Anchors.Pelvis.position + Vector3.up * .18f;
                camera.transform.SetPositionAndRotation(centre + offset, Quaternion.LookRotation(-offset));
                AreaCaptureFixture.CaptureCurrentCamera(camera, "StreetWalk", name, 720, 560);
            }
        }

        private void AssertTucked()
        {
            presentation.ReapplyLatePresentationPose();
            Assert.That(presentation.PocketWeight, Is.EqualTo(1f).Within(.001f));
            foreach (bool left in new[] { true, false })
            {
                Assert.That(registry.TryGetPart(left ? Player3DAnatomicalPart.LeftHand :
                    Player3DAnatomicalPart.RightHand, out var hand), Is.True);
                Vector3 at = playerObject.transform.InverseTransformDirection(
                    hand.Bone.position - registry.Anchors.Pelvis.position);
                Debug.Log($"Street wrist left={left}: {at:F3}.");
                Assert.That(at.x * (left ? -1f : 1f), Is.InRange(.097f, .148f));
                Assert.That(at.y, Is.InRange(.125f, .194f));
                Assert.That(at.z, Is.InRange(.053f, .13f));
            }
        }

        [UnityTest, Explicit("Compare the walking silhouette in dry air, rain and shelter.")]
        public IEnumerator PocketGait_FollowsRainAndRelaxesUnderCover()
        {
            var fixture = new InputTestFixture();
            var motor = player.Motor;
            var camera = cameraObject.GetComponent<Camera>();
            var priorFilm = HeroRain.State;
            bool focused = GameInput.MovementFocused;
            var weather = new GameObject("Pocket walk weather");
            var field = weather.AddComponent<CityRainField>();
            var key = weather.AddComponent<Light>();
            key.type = LightType.Directional;
            key.transform.rotation = Quaternion.Euler(38f, 133f, 0f);
            key.intensity = 2f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.gray;
            camera.fieldOfView = 38f;
            groundObject.transform.localScale = new Vector3(12f, .2f, 72f);
            Physics.SyncTransforms();
            fixture.Setup();
            try
            {
                field.Initialize(playerObject.transform, RuntimePrimitiveFactory.DefaultMaterial, GameSessionState.CitySeed);
                field.RainRenderer.enabled = false; // Compare silhouettes without streaks over the face.
                motor.BindStreetRain(field);
                var keys = InputSystem.AddDevice<Keyboard>();
                GameInput.HandleApplicationFocus(true);
                GameInput.ReadMovement();
                motor.enabled = true;
                for (int i = 0; i < 6; ++i) yield return null;
                InputSystem.QueueStateEvent(keys, new KeyboardState(Key.W));
                for (int i = 0; i < 240; ++i) yield return null;

                var names = new[] { "dry", "drizzle", "rain", "downpour", "shelter" };
                var levels = new[] { 0f, CityEternalRainShaper.DrizzleIntensity, GameWeatherRules.LightRainIntensity,
                    GameWeatherRules.HeavyRainIntensity, GameWeatherRules.HeavyRainIntensity };
                var reach = new float[levels.Length];
                for (int i = 0; i < levels.Length; ++i)
                {
                    field.SetIntensity(levels[i]);
                    field.SetSheltered(i == levels.Length - 1);
                    // Compare complete strides after the weather response has settled.
                    for (int frame = 0; frame < 98; ++frame)
                    {
                        yield return null;
                        if (frame < 49) continue;
                        presentation.ReapplyLatePresentationPose();
                        reach[i] += Vector3.Dot(registry.Anchors.Head.position - registry.Anchors.Pelvis.position,
                            playerObject.transform.forward) / 49f;
                    }
                    AssertTucked();
                    Debug.Log($"Pocket gait {names[i]}: head forward {reach[i]:F3} m.");
                    Profile(names[i], new Vector3(-2.05f, .08f, .51f));
                    if (i == 3)
                    {
                        Profile("collar", new Vector3(-1.16f, .06f, 1.22f));
                        Profile("opposite", new Vector3(1.57f, .09f, .58f));
                    }
                }
                Assert.That(reach[1], Is.GreaterThan(reach[0] + .003f));
                Assert.That(reach[2], Is.GreaterThan(reach[1] + .006f));
                Assert.That(reach[3], Is.GreaterThan(reach[2] + .018f));
                Assert.That(reach[4], Is.EqualTo(reach[0]).Within(.012f), "A roof relieves the hunch even in a wet coat.");
                field.SetSheltered(false);
                InputSystem.QueueStateEvent(keys, new KeyboardState(Key.W, Key.LeftShift));
                for (int frame = 0; frame < 36; ++frame) yield return null;
                Assert.That(presentation.PocketWeight, Is.Zero);
                Profile("running", new Vector3(-2.05f, .08f, .51f));
            }
            finally
            {
                motor.enabled = false;
                motor.BindStreetRain(null);
                HeroRain.Set(priorFilm);
                Object.Destroy(weather);
                fixture.TearDown();
                GameInput.HandleApplicationFocus(focused);
            }

            void Profile(string name, Vector3 offset)
            {
                presentation.ReapplyLatePresentationPose();
                var centre = registry.Anchors.Pelvis.position + Vector3.up * .34f;
                camera.transform.SetPositionAndRotation(centre + offset, Quaternion.LookRotation(-offset));
                AreaCaptureFixture.CaptureCurrentCamera(camera, "PocketGait", name, 720, 560);
            }
        }

        [UnityTest]
        public IEnumerator TravellingRig_HoldsMidstanceAndReleasesForRest()
        {
            const float speed = Player3DCharacterPresentation.FullWalkSpeed;
            groundObject.transform.localScale = new Vector3(12f, .2f, 32f);
            Physics.SyncTransforms();
            Vector3 advance = Vector3.forward * (speed * PinnedFrameSeconds);
            presentation.SetMotion(new PlayerMotionSample(Vector3.forward * speed, speed, 0f));
            int contacts = 0, frames = 0;
            bool? lastLeft = null;
            float worstSlide = 0f;
            int previousSupport = -1;
            Vector3 planted = default;
            presentation.OrdinaryFootContact += CheckPlant;
            try
            {
                for (int frame = 0; frame < 125; frame++)
                {
                    playerObject.transform.position += advance;
                    yield return null;
                    presentation.ReapplyLatePresentationPose();
                    float phase = presentation.ForwardGaitCycle;
                    float legPhase = Mathf.Repeat(phase, .5f);
                    if (frame < 32 || legPhase < .16f || legPhase > .32f)
                    {
                        previousSupport = -1;
                        continue;
                    }
                    int support = phase < .5f ? 0 : 1;
                    Transform foot = support == 0 ? registry.Anchors.LeftFoot : registry.Anchors.RightFoot;
                    Vector3 ankle = Vector3.ProjectOnPlane(foot.position, Vector3.up);
                    if (support != previousSupport) planted = ankle;
                    else
                    {
                        frames++;
                        worstSlide = Mathf.Max(worstSlide, Vector3.Distance(ankle, planted));
                    }
                    previousSupport = support;
                }
                Debug.Log($"Ordinary travel: {contacts} contacts, worst support displacement {worstSlide:F4}m.");
                Assert.That(frames, Is.GreaterThan(12));
                Assert.That(contacts, Is.InRange(5, 7));
                Assert.That(worstSlide, Is.LessThan(.045f));
                presentation.SetMotion(PlayerMotionSample.Stationary);
                yield return null;
                int atRest = contacts;
                for (int i = 0; i < 25; ++i) yield return null;
                Assert.That(contacts, Is.EqualTo(atRest));
                presentation.Land(8f);
                presentation.SettleLatePresentationPose(.12f);
                Vector3 pelvis = registry.Anchors.Pelvis.position;
                presentation.ReapplyLatePresentationPose();
                Assert.That(Vector3.Distance(pelvis, registry.Anchors.Pelvis.position), Is.LessThan(.002f));
                presentation.SettleLatePresentationPose(.48f);
                Assert.That(registry.Anchors.Pelvis.position.y - pelvis.y, Is.GreaterThan(.035f));
            }
            finally { presentation.OrdinaryFootContact -= CheckPlant; }

            void CheckPlant(bool left)
            {
                Assert.That(left, Is.Not.EqualTo(lastLeft));
                lastLeft = left;
                contacts++;
            }
        }

        [UnityTest]
        public IEnumerator Kerb_LeadingFootRestsOnTheKerbTopWhileTheOtherStaysOnTheFloor()
        {
            yield return Frames(30);
            stepObject = CreateStepUnderLeftFoot(
                "Foot IK Test Kerb",
                KerbHeight,
                renderOnly: false);
            Physics.SyncTransforms();

            // The planted target follows the probe at 0.6 m/s, so a
            // 0.06 m kerb takes six frames; forty leaves margin.
            yield return Frames(40);
            presentation.ReapplyLatePresentationPose();

            AssertLeftFootRaised(KerbHeight);
        }

        [UnityTest]
        public IEnumerator Tread_FootProbeLayerColliderIsSeenByTheFootButNotTheController()
        {
            yield return Frames(30);
            // Exactly what the stair builders do: a render-only primitive
            // from the factory, then a tread collider on the probe layer.
            stepObject = CreateStepUnderLeftFoot(
                "Foot IK Test Tread",
                KerbHeight,
                renderOnly: true);
            BoxCollider tread = FootProbeSurface.AddTreadCollider(stepObject);
            Physics.SyncTransforms();
            yield return Frames(40);

            Assert.That(
                tread != null,
                Is.True,
                "AddTreadCollider must leave a live collider on a " +
                "render-only primitive. The factory removes the " +
                "primitive's own BoxCollider with a deferred Destroy, so a " +
                "doomed collider found by GetComponent in the same frame " +
                "must not be the one returned.");
            Assert.That(
                tread.enabled,
                Is.True,
                "The tread collider must be enabled for the foot probes.");
            Assert.That(
                tread.gameObject.layer,
                Is.EqualTo(FootProbeSurface.LayerIndex),
                "The tread's probe collider must live on the FootProbe layer.");
            Assert.That(
                tread.transform.parent,
                Is.EqualTo(stepObject.transform),
                "The probe collider is a child of the visible tread, which " +
                "keeps its own layer for the cameras.");
            Assert.That(
                LayerMask.LayerToName(FootProbeSurface.LayerIndex),
                Is.EqualTo(FootProbeSurface.LayerName));
            Assert.That(
                Physics.GetIgnoreLayerCollision(
                    playerObject.layer,
                    FootProbeSurface.LayerIndex),
                Is.True,
                "The walking hero's layer must not collide with treads.");

            // A tread is a trigger on the FootProbe layer: the foot probes
            // ask for triggers (QueryTriggerInteraction.Collide) and see it;
            // every obstacle sweep in the project passes Ignore and must not.
            Assert.That(
                tread.isTrigger,
                Is.True,
                "A tread collider must be a trigger so obstacle sweeps " +
                "that ignore triggers never see it.");
            Vector3 leftAnkle = registry.Anchors.LeftFoot.position;
            Vector3 rayOrigin = new Vector3(leftAnkle.x, 0.5f, leftAnkle.z);
            Assert.That(
                TryFindTreadHit(
                    rayOrigin,
                    QueryTriggerInteraction.Collide,
                    out float treadHitY),
                Is.True,
                "A default-mask ray that accepts triggers, as the foot " +
                "probes do, must see the tread under the left boot.");
            Assert.That(
                treadHitY,
                Is.EqualTo(GroundTopY + KerbHeight).Within(0.005f),
                "The ray must land on the tread's top face.");
            Assert.That(
                TryFindTreadHit(
                    rayOrigin,
                    QueryTriggerInteraction.Ignore,
                    out _),
                Is.False,
                "A ray that ignores triggers, as every obstacle sweep " +
                "does, must not see the tread.");

            presentation.ReapplyLatePresentationPose();
            AssertLeftFootRaised(KerbHeight);
        }

        [UnityTest]
        public IEnumerator Descent_LowerFootReachesDownAndPelvisDrops()
        {
            // The pelvis follows the LOWER foot, and here the lower foot
            // is the one still on the floor, so the capsule and the pelvis
            // stay where the clip put them while the left leg folds up
            // onto the block. What is asserted is that folding: each sole
            // on its own surface, both knees forward, the raised knee bent
            // more, and no pelvis excursion beyond the layer's lift cap.
            yield return Frames(30);
            presentation.ReapplyLatePresentationPose();
            float neutralPelvisY = registry.Anchors.Pelvis.position.y;

            stepObject = CreateStepUnderLeftFoot(
                "Foot IK Test Block",
                BlockHeight,
                renderOnly: false);
            Physics.SyncTransforms();
            yield return Frames(40);
            presentation.ReapplyLatePresentationPose();

            AssertLeftFootRaised(BlockHeight);
            float pelvisLowering =
                neutralPelvisY - registry.Anchors.Pelvis.position.y;
            Assert.That(
                pelvisLowering,
                Is.InRange(-0.02f, PlayerFootPlacementRules.DefaultPelvisMaximumLift),
                "With one boot on a block the pelvis must stay with the " +
                "lower boot: no drop past the lift cap and no rise beyond " +
                "the idle sway.");
        }

        [UnityTest]
        public IEnumerator ReapplyLatePresentationPose_IsIdempotentWithProbes()
        {
            yield return Frames(30);
            stepObject = CreateStepUnderLeftFoot(
                "Foot IK Test Kerb",
                KerbHeight,
                renderOnly: false);
            Physics.SyncTransforms();
            yield return Frames(40);

            presentation.ReapplyLatePresentationPose();
            Vector3 pelvisBefore = registry.Anchors.Pelvis.position;
            Vector3 leftFootBefore = registry.Anchors.LeftFoot.position;
            Vector3 rightFootBefore = registry.Anchors.RightFoot.position;
            float leftSoleBefore = GetLowestVisibleMeshY(registry, "foot.L");
            float rightSoleBefore = GetLowestVisibleMeshY(registry, "foot.R");

            presentation.ReapplyLatePresentationPose();

            const float Tolerance = 0.0005f;
            Assert.That(
                Vector3.Distance(
                    registry.Anchors.Pelvis.position,
                    pelvisBefore),
                Is.LessThan(Tolerance),
                "Reapplying the late pose must not accumulate a pelvis " +
                "offset.");
            Assert.That(
                Vector3.Distance(
                    registry.Anchors.LeftFoot.position,
                    leftFootBefore),
                Is.LessThan(Tolerance),
                "Reapplying the late pose must solve the left leg to the " +
                "same ankle.");
            Assert.That(
                Vector3.Distance(
                    registry.Anchors.RightFoot.position,
                    rightFootBefore),
                Is.LessThan(Tolerance),
                "Reapplying the late pose must solve the right leg to the " +
                "same ankle.");
            Assert.That(
                GetLowestVisibleMeshY(registry, "foot.L"),
                Is.EqualTo(leftSoleBefore).Within(Tolerance));
            Assert.That(
                GetLowestVisibleMeshY(registry, "foot.R"),
                Is.EqualTo(rightSoleBefore).Within(Tolerance));
        }

        private bool TryFindTreadHit(
            Vector3 origin,
            QueryTriggerInteraction triggerInteraction,
            out float hitY)
        {
            hitY = float.NaN;
            RaycastHit[] hits = Physics.RaycastAll(
                origin,
                Vector3.down,
                1f,
                Physics.DefaultRaycastLayers,
                triggerInteraction);
            for (int index = 0; index < hits.Length; index++)
            {
                if (hits[index].collider != null &&
                    hits[index].collider.transform.IsChildOf(
                        stepObject.transform))
                {
                    hitY = hits[index].point.y;
                    return true;
                }
            }

            return false;
        }

        private static IEnumerator Frames(int count)
        {
            for (int frame = 0; frame < count; frame++)
            {
                yield return null;
            }
        }

        private IEnumerator WaitForLocomotionBlend(
            float minimumBlend,
            int maximumFrames)
        {
            int frame = 0;
            while (presentation.LocomotionBlend < minimumBlend &&
                   frame < maximumFrames)
            {
                yield return null;
                frame++;
            }

            Assert.That(
                presentation.LocomotionBlend,
                Is.GreaterThanOrEqualTo(minimumBlend),
                "The locomotion crossfade did not reach the requested " +
                "weight in time.");
        }

        /// <summary>
        /// A box whose top is <paramref name="height"/> above the floor,
        /// under the LEFT boot only: it reaches from just short of the
        /// midline between the ankles outward past the left boot, and far
        /// enough fore and aft to catch both the heel and the toe ray.
        /// </summary>
        private GameObject CreateStepUnderLeftFoot(
            string name,
            float height,
            bool renderOnly)
        {
            Transform actor = playerObject.transform;
            Vector3 forward = actor.forward;
            forward.y = 0f;
            forward.Normalize();
            Vector3 right = actor.right;
            right.y = 0f;
            right.Normalize();

            Vector3 leftAnkle = registry.Anchors.LeftFoot.position;
            Vector3 rightAnkle = registry.Anchors.RightFoot.position;
            float lateral = Vector3.Dot(leftAnkle - rightAnkle, right);
            Assert.That(
                Mathf.Abs(lateral),
                Is.GreaterThan(0.12f),
                "The idle stance must separate the boots enough for a " +
                "one-boot step.");
            float side = Mathf.Sign(lateral);
            float inwardReach = Mathf.Min(0.12f, Mathf.Abs(lateral) * 0.45f);
            Vector3 centre = leftAnkle +
                             right * (side * (StepFootprint * 0.5f - inwardReach)) +
                             forward * 0.08f;
            centre.y = GroundTopY + height * 0.5f;
            Vector3 size = new Vector3(StepFootprint, height, StepFootprint);
            Quaternion rotation = Quaternion.LookRotation(forward, Vector3.up);

            GameObject step;
            if (renderOnly)
            {
                step = RuntimePrimitiveFactory.CreateBox(
                    name,
                    null,
                    centre,
                    size,
                    new Color(0.55f, 0.52f, 0.48f),
                    false);
            }
            else
            {
                step = GameObject.CreatePrimitive(PrimitiveType.Cube);
                step.name = name;
                step.transform.position = centre;
                step.transform.localScale = size;
            }

            step.transform.rotation = rotation;
            return step;
        }

        private void AssertLeftFootRaised(float stepHeight)
        {
            float stepTop = GroundTopY + stepHeight;
            float leftSole = GetLowestVisibleMeshY(registry, "foot.L");
            float rightSole = GetLowestVisibleMeshY(registry, "foot.R");
            Assert.That(
                leftSole,
                Is.InRange(
                    stepTop - SoleTolerance,
                    stepTop +
                    PlayerFactory.GroundedRootOffset +
                    RaisedSoleTolerance),
                "The left sole must rest on the step top.");
            Assert.That(
                rightSole,
                Is.InRange(
                    GroundTopY - SoleTolerance,
                    GroundTopY +
                    PlayerFactory.GroundedRootOffset +
                    RaisedSoleTolerance),
                "The right sole must stay on the floor.");

            FootGroundSample leftGround = presentation.LeftFootGround;
            FootGroundSample rightGround = presentation.RightFootGround;
            Assert.That(leftGround.HasSurface, Is.True);
            Assert.That(rightGround.HasSurface, Is.True);
            Assert.That(
                leftGround.HeelY,
                Is.EqualTo(stepTop).Within(0.01f),
                "The left heel ray must land on the step top.");
            Assert.That(
                rightGround.HeelY,
                Is.EqualTo(GroundTopY).Within(0.01f),
                "The right heel ray must still land on the floor.");

            Transform leftThigh = GetPartBone(Player3DAnatomicalPart.LeftThigh);
            Transform leftShin = GetPartBone(Player3DAnatomicalPart.LeftShin);
            Transform leftFoot = GetPartBone(Player3DAnatomicalPart.LeftFoot);
            Transform rightThigh = GetPartBone(Player3DAnatomicalPart.RightThigh);
            Transform rightShin = GetPartBone(Player3DAnatomicalPart.RightShin);
            Transform rightFoot = GetPartBone(Player3DAnatomicalPart.RightFoot);
            Assert.That(leftThigh, Is.Not.Null);
            Assert.That(leftShin, Is.Not.Null);
            Assert.That(leftFoot, Is.Not.Null);
            Assert.That(rightThigh, Is.Not.Null);
            Assert.That(rightShin, Is.Not.Null);
            Assert.That(rightFoot, Is.Not.Null);

            Vector3 actorForward = playerObject.transform.forward;
            actorForward.y = 0f;
            actorForward.Normalize();
            Assert.That(
                KneeForwardOffset(leftThigh, leftShin, leftFoot, actorForward),
                Is.GreaterThan(0f),
                "The raised left knee must bend forward, never backward.");
            // The standing leg is the authored idle leg, untouched by the
            // solve because its boot already rests on the floor; the
            // authored relaxed knee sits a few millimetres BEHIND the
            // hip-ankle line, so only a real backward bend is a failure.
            Assert.That(
                KneeForwardOffset(rightThigh, rightShin, rightFoot, actorForward),
                Is.GreaterThan(-0.01f),
                "The standing right knee must not bend backward.");
            Assert.That(
                KneeAngleDegrees(leftThigh, leftShin, leftFoot),
                Is.LessThan(KneeAngleDegrees(rightThigh, rightShin, rightFoot)),
                "The leg on the step must bend more at the knee than the " +
                "leg on the floor.");
        }

        private static float KneeForwardOffset(
            Transform thigh,
            Transform shin,
            Transform foot,
            Vector3 actorForward)
        {
            Vector3 midpoint = 0.5f * (thigh.position + foot.position);
            return Vector3.Dot(shin.position - midpoint, actorForward);
        }

        /// <summary>Interior angle at the knee: <c>180</c> is a straight leg.</summary>
        private static float KneeAngleDegrees(
            Transform thigh,
            Transform shin,
            Transform foot)
        {
            return Vector3.Angle(
                thigh.position - shin.position,
                foot.position - shin.position);
        }

        private Transform GetPartBone(Player3DAnatomicalPart part)
        {
            return registry.TryGetPart(part, out var binding) &&
                   binding != null
                ? binding.Bone
                : null;
        }

        private float GetLowestVisibleMeshY(
            Player3DAssetRegistry assetRegistry,
            params string[] boneNames)
        {
            bool filterByBone = boneNames != null && boneNames.Length > 0;
            float lowestY = float.PositiveInfinity;
            for (int index = 0;
                 index < assetRegistry.MeshBindings.Count;
                 index++)
            {
                Player3DMeshBinding binding =
                    assetRegistry.MeshBindings[index];
                if (binding == null ||
                    (filterByBone &&
                     !ContainsBoneName(boneNames, binding.BoneName)) ||
                    binding.Renderer == null ||
                    !binding.Renderer.enabled ||
                    !(binding.Renderer is SkinnedMeshRenderer renderer))
                {
                    continue;
                }

                bakedFootMesh.Clear(false);
                renderer.BakeMesh(bakedFootMesh, true);
                bakedFootVertices.Clear();
                bakedFootMesh.GetVertices(bakedFootVertices);
                for (int vertexIndex = 0;
                     vertexIndex < bakedFootVertices.Count;
                     vertexIndex++)
                {
                    Vector3 worldVertex = renderer.transform.TransformPoint(
                        bakedFootVertices[vertexIndex]);
                    lowestY = Mathf.Min(lowestY, worldVertex.y);
                }
            }

            Assert.That(
                float.IsPositiveInfinity(lowestY),
                Is.False,
                filterByBone
                    ? "The production registry must expose visible meshes " +
                      "for " + string.Join(", ", boneNames) + "."
                    : "The production registry must expose visible meshes.");
            return lowestY;
        }

        private static bool ContainsBoneName(
            IReadOnlyList<string> boneNames,
            string candidate)
        {
            for (int index = 0; index < boneNames.Count; index++)
            {
                if (boneNames[index] == candidate)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
