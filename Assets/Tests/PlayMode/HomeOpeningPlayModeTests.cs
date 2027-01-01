using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace BarPromenade.Tests.PlayMode
{
    public sealed class HomeOpeningPlayModeTests
    {
        private const float TimeoutSeconds = 20f;
        private InputTestFixture inputFixture;
        private Keyboard keyboard;
        private float previousTimeScale, previousCaptureStep;
        private bool previousFocus;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            previousTimeScale = Time.timeScale;
            previousCaptureStep = Time.captureDeltaTime;
            previousFocus = GameCursor.ApplicationFocused;
            Time.timeScale = 1f;
            inputFixture = new InputTestFixture();
            inputFixture.Setup();
            GameInputDevice.Initialize();
            keyboard = InputSystem.AddDevice<Keyboard>();
            GameSessionState.BeginNewGame();
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            AreaCaptureFixture.CompleteHomeBedScene();
            Time.timeScale = previousTimeScale;
            Time.captureDeltaTime = previousCaptureStep;
            GameCursor.SetApplicationFocused(previousFocus);
            MainMenuRoot.ClearLegacyOpeningRequest();
            GameSessionState.BeginNewGame();
            Scene active = SceneManager.GetActiveScene();
            if (active.IsValid() &&
                (active.name == SceneIds.MainMenu ||
                 active.name == SceneIds.HomeInterior ||
                 active.name == SceneIds.DoorTransition ||
                 active.name == SceneIds.StairwellInterior ||
                 active.name == SceneIds.City))
            {
                Scene cleanup = SceneManager.CreateScene(
                    "Home Opening Test Cleanup");
                SceneManager.SetActiveScene(cleanup);
                AsyncOperation unload =
                    SceneManager.UnloadSceneAsync(active);
                if (unload != null)
                {
                    while (!unload.isDone)
                    {
                        yield return null;
                    }
                }
            }

            if (keyboard != null && keyboard.added)
            {
                InputSystem.RemoveDevice(keyboard);
            }

            inputFixture?.TearDown();
            GameInputDevice.Initialize();
            inputFixture = null;
            yield return null;
        }

        [UnityTest]
        public IEnumerator SleepingSofa_HoldsUntilStanding() =>
            CheckSleepingSofa(HomeArrivalKind.DebugSleep);

        [UnityTest]
        public IEnumerator SleepingSofa_HoldsAfterClock() =>
            CheckSleepingSofa(HomeArrivalKind.OpeningSleep);

        private IEnumerator CheckSleepingSofa(HomeArrivalKind arrival)
        {
            GameInput.HandleApplicationFocus(true);
            GameSessionState.PrepareHomeArrival(arrival);
            yield return SceneManager.LoadSceneAsync(SceneIds.HomeInterior, LoadSceneMode.Single);
            var home = Object.FindAnyObjectByType<HomeInteriorRoot>();
            Assert.That(home.Arrival, Is.EqualTo(arrival));
            home.CameraFollow.Camera.aspect = 16f / 9f;
            Time.captureDeltaTime = 1f / 30f;
            if (home.Opening != null)
            {
                home.Opening.Timeline.Advance(HomeOpeningTimeline.LockedClockSeconds);
                yield return null;
                Assert.That(home.Opening.Phase, Is.EqualTo(HomeOpeningPhase.AwaitingWake));
            }
            else
            {
                yield return WaitUntil(() => ReferenceEquals(home.Player.Interactor.ActiveInteractable, home.Bed),
                    "Missing wake prompt");
                Assert.That(home.Bed.PromptKey, Is.EqualTo(HomeBedInteraction.WakePromptKey));
            }
            yield return null;
            Camera camera = home.CameraFollow.Camera;
            var shot = new Pose(camera.transform.position, camera.transform.rotation);
            float lens = camera.fieldOfView;
            Assert.That(home.Layout.TryGetFurniture(HomeFurnitureKind.Bed, out var sofa), Is.True);
            void InFrame(Vector3 world)
            {
                Vector3 viewport = camera.WorldToViewportPoint(world);
                Assert.That(viewport.z, Is.Positive);
                Assert.That(viewport.x, Is.InRange(.025f, .975f), world.ToString());
                Assert.That(viewport.y, Is.InRange(.025f, .975f), world.ToString());
            }
            void CheckSofa()
            {
                for (int i = 0; i < 8; i++)
                    InFrame(home.Room.TransformPoint(new Vector3((i & 1) == 0 ? sofa.Bounds.xMin : sofa.Bounds.xMax,
                        (i & 2) == 0 ? 0f : sofa.Height, (i & 4) == 0 ? sofa.Bounds.yMin : sofa.Bounds.yMax)));
            }
            var rig = ((Player3DCharacterPresentation)home.Player.Visual).Registry;
            var head = rig.Anchors.Head;
            Transform leftKnee = rig.AnatomicalParts.First(p => p.Part == Player3DAnatomicalPart.LeftShin).Bone;
            Transform rightKnee = rig.AnatomicalParts.First(p => p.Part == Player3DAnatomicalPart.RightShin).Bone;
            Transform left = head.Find("face.eye.L"), right = head.Find("face.eye.R");
            Assert.That(left && right, Is.True);
            Vector3 face = (left.position + right.position) * .5f;
            Vector3 eyes = camera.WorldToViewportPoint(face);
            Assert.That(eyes.x, Is.InRange(.16f, .40f));
            Assert.That(eyes.y, Is.InRange(.34f, .74f));
            Assert.That(eyes.z * 2f * Mathf.Tan(lens * .5f * Mathf.Deg2Rad), Is.GreaterThan(1f),
                "Start wide before moving in to the face.");
            InFrame(leftKnee.position);
            InFrame(rightKnee.position);
            var elbow = rig.AnatomicalParts.First(p => p.Part == Player3DAnatomicalPart.LeftForearm).Bone;
            var wrist = rig.AnatomicalParts.First(p => p.Part == Player3DAnatomicalPart.LeftHand).Bone;
            Transform slipperL = home.Room.Find("LeftSlipper"), slipperR = home.Room.Find("RightSlipper");
            float highestElbow = 0, closestWrist = float.PositiveInfinity;
            bool rightFirst = false, bothDown = false, halfBlink = false, pause = false;
            Vector3 dockL = slipperL.position, dockR = slipperR.position;
            float leftSlide = 0f, rightSlide = 0f, drift = 0f;
            Vector2 gathered = default, firstPush = default, secondPush = default;
            float highestAnkleAfterPush = 0f;
            var skin = (SkinnedMeshRenderer)rig.FaceAtlas.Renderer;
            int jaw = skin.sharedMesh.GetBlendShapeIndex("Face.Jaw");
            float lowJaw = 100f, highJaw = 0f;
            Assert.That(elbow.position.y - rig.Anchors.Pelvis.position.y, Is.LessThan(.10f));
            bool capture = System.Environment.GetEnvironmentVariable("BARGAME_CAPTURE_SLEEPING_SOFA") == "1";
            if (capture) Assert.That(AudioListener.volume, Is.Zero);
            Vector3 first = shot.position;
            int sample = 0;
            float peakStep = 0f, peakTurn = 0f, peakLens = 0f;
            void Sample()
            {
                Vector3 eye = camera.transform.position;
                peakStep = Mathf.Max(peakStep, Vector3.Distance(shot.position, eye));
                peakTurn = Mathf.Max(peakTurn, Quaternion.Angle(shot.rotation, camera.transform.rotation));
                peakLens = Mathf.Max(peakLens, Mathf.Abs(lens - camera.fieldOfView));
                shot = new Pose(eye, camera.transform.rotation);
                lens = camera.fieldOfView;
            }
            // Read the frame after the last rig and accessory pass, including in
            // batch where the coroutine resumes before LateUpdate.
            var probe = home.gameObject.AddComponent<HomeBathroomPresentationProbe>();
            probe.Observe = () =>
            {
                var phase = home.AnimatedInteraction.Phase;
                if (capture && sample % (phase == PlayerAnimatedInteractionPhase.Looping ? 24 : 6) == 0)
                    AreaCaptureFixture.CaptureCurrentCamera(camera, "SofaOperator", $"{arrival}-{sample:0000}", 768, 432);
                sample++;
                float l = Vector3.Distance(rig.Anchors.LeftFoot.position, slipperL.position);
                float r = Vector3.Distance(rig.Anchors.RightFoot.position, slipperR.position);
                if (phase == PlayerAnimatedInteractionPhase.Idle)
                    drift = Mathf.Max(drift, Mathf.Max(l, r));
                if (phase == PlayerAnimatedInteractionPhase.Looping)
                {
                    highestElbow = Mathf.Max(highestElbow, elbow.position.y - rig.Anchors.Pelvis.position.y);
                    float mouth = skin.GetBlendShapeWeight(jaw);
                    lowJaw = Mathf.Min(lowJaw, mouth);
                    highJaw = Mathf.Max(highJaw, mouth);
                }
                if (phase == PlayerAnimatedInteractionPhase.Exiting)
                {
                    float t = home.AnimatedInteraction.ClipProgress;
                    var expression = ((Player3DCharacterPresentation)home.Player.Visual).CurrentFacialExpression;
                    halfBlink |= t < .08f && expression == PlayerFacialExpression.HalfBlink;
                    if (t > .17f && t < .245f && expression == PlayerFacialExpression.ClosedBlink)
                        closestWrist = Mathf.Min(closestWrist, Vector3.Distance(wrist.position, left.position));
                    // Measure before either leg drops to a slipper. Positive X
                    // crosses the front seam of the sofa towards the room.
                    if (t >= .307f && t <= .55f)
                    {
                        Vector2 feet = new Vector2(rig.Anchors.RightFoot.position.x, rig.Anchors.LeftFoot.position.x);
                        if (t < .317f) gathered = feet;
                        if (t > .41f && t < .435f) firstPush = feet;
                        if (t > .542f) secondPush = feet;
                    }
                    if (t > .55f && t < .86f)
                        highestAnkleAfterPush = Mathf.Max(highestAnkleAfterPush,
                            Mathf.Max(rig.Anchors.RightFoot.position.y, rig.Anchors.LeftFoot.position.y));
                    if (t > .68f && t < .74f)
                        rightSlide = Mathf.Max(rightSlide, -slipperR.InverseTransformPoint(rig.Anchors.RightFoot.position).z);
                    if (t > .80f && t < .86f)
                        leftSlide = Mathf.Max(leftSlide, -slipperL.InverseTransformPoint(rig.Anchors.LeftFoot.position).z);
                    rightFirst |= t < .78f && r < .15f && l > .26f;
                    bothDown |= rightFirst && t < .875f && l < .15f && r < .15f;
                    pause |= bothDown && home.AnimatedInteraction.IsExitHoldActive;
                }
            };
            bool exiting = false;
            // Wake from opposite ends of the continuous camera move.
            int wakeFrame = home.Opening == null ? 430 : 57;
            Vector3 firstRetreat = default;
            for (int frame = 0; frame < wakeFrame + 610 && home.AnimatedInteraction.IsActive; frame++)
            {
                Sample();
                Assert.That(home.CameraFollow.FixedPoseActive, Is.True);
                InFrame(head.position);
                if (home.AnimatedInteraction.Phase == PlayerAnimatedInteractionPhase.Exiting &&
                    home.AnimatedInteraction.ClipProgress > .54f) CheckSofa();
                exiting |= home.AnimatedInteraction.Phase == PlayerAnimatedInteractionPhase.Exiting;
                if (frame <= wakeFrame)
                {
                    Vector3 midpoint = (left.position + right.position) * .5f;
                    InFrame(midpoint);
                    Vector3 offset = shot.position - midpoint;
                    if (frame == 0) firstRetreat = offset;
                    if (frame == 420)
                        Assert.That(firstRetreat.magnitude - offset.magnitude, Is.GreaterThan(.8f));
                    if (frame < 57)
                    {
                        Assert.That(Vector3.Dot(offset, home.Room.forward), Is.GreaterThan(.64f),
                            "The wide view should stay on the foot side of the sofa.");
                        Vector3 bearing = home.Room.InverseTransformDirection(camera.transform.forward);
                        float turnToHead = Mathf.Atan2(-bearing.z, -bearing.x) * Mathf.Rad2Deg;
                        Assert.That(turnToHead, Is.InRange(15f, 29f),
                            "Look along the sofa towards the bedside clock.");
                        Assert.That(camera.WorldToViewportPoint(midpoint).x, Is.InRange(.16f, .4f),
                            "Keep the sleeping face clear of the frame edge.");
                        InFrame(rig.Anchors.Pelvis.position);
                        InFrame(leftKnee.position);
                        InFrame(rightKnee.position);
                    }
                    if (frame == wakeFrame)
                    {
                        Assert.That(peakStep, Is.LessThan(.016f), "Sleeping camera moved too far in one frame.");
                        Assert.That(peakTurn, Is.LessThan(.7f), "Sleeping camera panned too quickly.");
                    }
                }
                if (frame == 57)
                    Assert.That(Vector3.Distance(first, shot.position), Is.GreaterThan(.09f),
                        "The operator must already be moving beside the sleeping hero.");
                if (frame == wakeFrame)
                {
                    if (home.Opening != null) Assert.That(home.Opening.TryWake(), Is.True);
                    else inputFixture.Press(keyboard.eKey, queueEventOnly: true);
                }
                if (frame == wakeFrame + 1)
                {
                    if (home.Opening == null) inputFixture.Release(keyboard.eKey, queueEventOnly: true);
                    else
                    {
                        Assert.That(home.Opening.Phase, Is.EqualTo(HomeOpeningPhase.AlarmRinging));
                        // The alarm uses real time, independent of the captured animation step.
                        home.Opening.Timeline.Advance(HomeOpeningTimeline.WakeAlarmSeconds);
                    }
                }
                yield return null;
            }
            if (!home.Opening) Assert.That(highJaw - lowJaw, Is.GreaterThan(4f), "Face must breathe with the body");
            Assert.That(firstPush.x - gathered.x, Is.GreaterThan(.25f), "Right leg leads the first push");
            Assert.That(firstPush.y, Is.EqualTo(gathered.y).Within(.035f), "Left heel waits on the cushion");
            Assert.That(secondPush.y - firstPush.y, Is.GreaterThan(.25f), "Left leg follows on the second push");
            Assert.That(secondPush.x, Is.EqualTo(firstPush.x).Within(.035f), "Right foot waits beyond the seam");
            Assert.That(highestAnkleAfterPush, Is.LessThan(home.BedInteractionPlan.SeatHipPosition.y),
                "Feet should descend from the edge without gathering back up");
            Assert.That(Mathf.Min(leftSlide, rightSlide), Is.GreaterThan(.17f), "Enter from behind the strap");
            Assert.That(highestElbow, Is.LessThan(.10f), "Elbow floated above the sofa");
            Assert.That(halfBlink, Is.True);
            Assert.That(closestWrist, Is.LessThan(.16f), "Rub the closed eye");
            Assert.That(rightFirst && bothDown && pause, Is.True, "Right foot, left foot, then a seated pause");
            Assert.That(exiting, Is.True, $"Wake stalled at {home.Opening?.Phase}, {home.AnimatedInteraction.Phase}");
            Assert.That(home.AnimatedInteraction.Phase, Is.EqualTo(PlayerAnimatedInteractionPhase.Idle));
            yield return null;
            Assert.That(home.CameraFollow.FixedPoseActive, Is.False);
            Assert.That(home.Player.Motor.InputEnabled, Is.True);
            Assert.That(home.CameraFollow.WalkingAroundSofa, Is.True);
            Transform hero = home.Player.Motor.transform;
            Vector3 stood = hero.position;
            for (int frame = 0; frame < 95; frame++)
            {
                Sample();
                InFrame(head.position);
                Vector3 eye = camera.transform.position;
                Assert.That(HomeLockedRoomPlan.CollisionBounds.Contains(new Vector2(eye.x, eye.z)), Is.False,
                    $"Operator entered the sealed room at {eye}");
                if (frame == 15) inputFixture.Press(keyboard.wKey, queueEventOnly: true);
                if (frame == 40) inputFixture.Release(keyboard.wKey, queueEventOnly: true);
                yield return null;
            }
            probe.Observe = null;
            Assert.That(drift, Is.LessThan(.16f), "Both slippers follow the stride");
            Assert.That(home.CameraFollow.WalkingAroundSofa, Is.False);
            Assert.That(Vector3.Distance(stood, hero.position), Is.GreaterThan(.4f));
            Assert.That(Vector3.Dot(camera.transform.forward, hero.forward), Is.GreaterThan(.88f));
            Assert.That(peakStep, Is.LessThan(.24f), "Cut while taking the shoulder.");
            Assert.That(peakTurn, Is.LessThan(9f), "Pan jumped.");
            Assert.That(peakLens, Is.LessThan(1.5f), "Lens jumped.");
            // Observe a full weight shift after the operator's last step.
            Vector3 shoulder = hero.position + Vector3.up * 1.45f;
            Assert.That(camera.WorldToViewportPoint(shoulder).z, Is.InRange(1.03f, 1.17f));
            Pose rest = new Pose(camera.transform.position, camera.transform.rotation);
            for (int frame = 0; frame < 125; frame++)
            {
                yield return null;
                Assert.That(Vector3.Distance(camera.transform.position, rest.position), Is.LessThan(.03f),
                    "The stationary operator is still swaying sideways.");
                Assert.That(Quaternion.Angle(camera.transform.rotation, rest.rotation), Is.LessThan(.42f),
                    "Keep the horizon quiet at rest.");
            }
            var wardrobe = rig.GetComponent<PlayerWardrobe>();
            wardrobe.SetSlot("boots", HeroOutfit.Sneakers);
            yield return null;
            Assert.That(Vector3.Distance(slipperL.position, dockL), Is.LessThan(.005f));
            Assert.That(Vector3.Distance(slipperR.position, dockR), Is.LessThan(.005f));
            wardrobe.SetSlot("boots", null);
            yield return null;
            Assert.That(Vector3.Distance(slipperL.position, rig.Anchors.LeftFoot.position), Is.LessThan(.16f));
            Assert.That(Vector3.Distance(slipperR.position, rig.Anchors.RightFoot.position), Is.LessThan(.16f));
        }

        [UnityTest]
        public IEnumerator NewGame_LoadingScreenCoversCompositionUntilDestinationReady()
        {
            yield return SceneManager.LoadSceneAsync(SceneIds.MainMenu, LoadSceneMode.Single);
            StartMenuRoot menu = Object.FindAnyObjectByType<StartMenuRoot>();
            Assert.That(menu, Is.Not.Null);
            bool previousAudioPause = AudioListener.pause;
            int previousRenderInterval = UnityEngine.Rendering.OnDemandRendering.renderFrameInterval;
            bool ready = false;
            HomeInteriorRoot readyHome = null;
            System.Action<string> onReady = scene =>
            {
                if (scene != SceneIds.HomeInterior) return;
                ready = true;
                readyHome = Object.FindAnyObjectByType<HomeInteriorRoot>();
                Assert.That(readyHome, Is.Not.Null);
                Assert.That(readyHome.IsInitialized, Is.True,
                    "DestinationReady must not expose a partially composed Home.");
                Assert.That(SceneTransitionService.IsTransitioning, Is.False);
                Assert.That(GameTimeScaleRuntime.IsPaused, Is.False);
                Assert.That(AudioListener.pause, Is.EqualTo(previousAudioPause));
                Assert.That(GameSessionState.IsGameTimeRunning, Is.False);
                Assert.That(GameSessionState.GameTimeOfDayMinutes, Is.EqualTo(300d));
            };
            SceneTransitionService.DestinationReady += onReady;
            try
            {
                Assert.That(menu.ConfirmSelection(), Is.True);
                Assert.That(menu.ConfirmSelection(), Is.False,
                    "Repeated confirmation must not start a second loading transaction.");
                Assert.That(SceneTransitionService.IsTransitioning, Is.True);
                AreaLoadingRoot overlay = Object.FindAnyObjectByType<AreaLoadingRoot>();
                Assert.That(overlay, Is.Not.Null,
                    "The loading screen must exist in the same frame as the New Game click.");
                Assert.That(overlay.IsBound && overlay.IsNewGameLoading, Is.True);
                Assert.That(overlay.DisplayedProgress, Is.Zero);
                Assert.That(overlay.Camera, Is.Null);
                Assert.That(overlay.HasArtwork, Is.False);
                string loadingCapture = CaptureOpeningGameView("loading-start","BARGAME_CAPTURE_NEW_GAME_LOADING_DIR");
                string readyCapture = null;
                float lastProgress = 0f;
                bool sawCompleteCover = false;
                float deadline = Time.realtimeSinceStartup + 60f;
                while (SceneTransitionService.IsTransitioning && Time.realtimeSinceStartup < deadline)
                {
                    Assert.That(overlay, Is.Not.Null,
                        "The loading screen must survive scene activation and world composition.");
                    Assert.That(overlay.isActiveAndEnabled, Is.True);
                    Assert.That(overlay.DisplayedProgress, Is.InRange(lastProgress, 1f));
                    lastProgress = overlay.DisplayedProgress;
                    HomeInteriorRoot composingHome = Object.FindAnyObjectByType<HomeInteriorRoot>();
                    if (composingHome != null && !composingHome.IsInitialized)
                        Assert.That(lastProgress, Is.LessThan(1f));
                    if (CompositionDriver.IsComposing)
                    {
                        Assert.That(GameTimeScaleRuntime.IsPaused, Is.True);
                        Assert.That(AudioListener.pause, Is.True);
                    }
                    if (!sawCompleteCover && lastProgress == 1f)
                    {
                        sawCompleteCover = true;
                        Assert.That(composingHome, Is.Not.Null);
                        Assert.That(composingHome.IsInitialized, Is.True);
                        readyCapture = CaptureOpeningGameView("loading-ready","BARGAME_CAPTURE_NEW_GAME_LOADING_DIR");
                    }
                    Assert.That(ready, Is.False);
                    yield return null;
                }
                Assert.That(SceneTransitionService.IsTransitioning, Is.False,
                    "The loading transaction did not finish.");
                Assert.That(ready, Is.True);
                Assert.That(sawCompleteCover, Is.True,
                    "The finished destination needs one rendered frame beneath the completed loading screen.");
                Assert.That(readyHome.Arrival, Is.EqualTo(HomeArrivalKind.NewGameSleep));
                Assert.That(readyHome.Opening.IsNewGameProfile, Is.True);
                Assert.That(readyHome.Sleep.PlayingOpeningDream, Is.True);
                Assert.That(readyHome.Player.Interactor.InputEnabled, Is.False,
                    "The street owns input while the real hero sleeps.");
                Assert.That(readyHome.Player.Motor.InputEnabled, Is.False);
                Assert.That(readyHome.AlarmClock.DisplayedTime, Is.EqualTo("05:00"));
                Assert.That(GameTimeScaleRuntime.IsPaused, Is.False);
                Assert.That(AudioListener.pause, Is.EqualTo(previousAudioPause));
                Assert.That(UnityEngine.Rendering.OnDemandRendering.renderFrameInterval,
                    Is.EqualTo(previousRenderInterval));
                yield return null;
                Assert.That(Object.FindAnyObjectByType<AreaLoadingRoot>(), Is.Null);
                if (loadingCapture != null)
                {
                    deadline = Time.realtimeSinceStartup + TimeoutSeconds;
                    while ((!System.IO.File.Exists(loadingCapture) || !System.IO.File.Exists(readyCapture)) &&
                           Time.realtimeSinceStartup < deadline)
                        yield return null;
                    Assert.That(System.IO.File.Exists(loadingCapture), Is.True, loadingCapture);
                    Assert.That(System.IO.File.Exists(readyCapture), Is.True, readyCapture);
                }
            }
            finally
            {
                SceneTransitionService.DestinationReady -= onReady;
            }
        }

        private static string CaptureOpeningGameView(string name, string folderVariable)
        {
            string folder = System.Environment.GetEnvironmentVariable(folderVariable);
            if (string.IsNullOrEmpty(folder)) return null;
            Assert.That(Application.isBatchMode, Is.False,
                "IMGUI captures need a graphics-enabled Editor with visible Game View.");
            Assert.That(SystemInfo.graphicsDeviceType,
                Is.Not.EqualTo(UnityEngine.Rendering.GraphicsDeviceType.Null));
            System.IO.Directory.CreateDirectory(folder);
            string path = System.IO.Path.GetFullPath(System.IO.Path.Combine(folder,
                name + "-" + System.Guid.NewGuid().ToString("N") + ".png"));
            ScreenCapture.CaptureScreenshot(path);
            return path;
        }

        [UnityTest]
        public IEnumerator NewGame_CabinsClearFenceAndPassTheParty()
        {
            yield return SceneManager.LoadSceneAsync(SceneIds.MainMenu, LoadSceneMode.Single);
            Assert.That(Object.FindAnyObjectByType<StartMenuRoot>().ConfirmSelection(), Is.True);
            HomeInteriorRoot home = null;
            yield return WaitForNewGameHome(value => home = value);
            var dream = home.Sleep.OpeningDream;
            var a = dream.ArrivingCar;
            var b = dream.DescendingCar;
            var party = dream.PassingParty;
            Assert.That(b.GetComponentsInChildren<AudioSource>(true).Any(source =>
                source.clip && source.clip.name == "bar_theme"),Is.False,"The passing cabin has only diegetic sound effects.");
            Transform wrist = CityPedestrianHandProps.FindSocket(party.StandingPassenger.ModelRoot,"hand.L");
            Transform elbow = wrist.parent, shoulder = elbow.parent;
            Assert.That(b.GetComponentsInChildren<VillageResidentPresentation>(true), Has.Length.EqualTo(3));
            float branchSum = a.localPosition.z + b.localPosition.z;
            float? previousZ = b.localPosition.z;
            float minPassSpeed = float.PositiveInfinity, maxPassSpeed = 0;
            bool measuredMidspan = false;
            Transform wheel = a.parent.Find("Sliding return carriage/Station bullwheel");
            Transform weight = a.parent.Find("Guided counterweight");
            Vector3 restingWeight = weight.localPosition, bottleStart = party.LooseBottle.localPosition;
            float maxBraceError = 0, braceSeconds = 0;
            float fingersOpen = 0, stretchedCheek = 0, visibleNapes = 0;
            Assert.That(b.Find("Cage_Oxide"),Is.Not.Null);
            Assert.That(a.Find("Cage_Oxide"),Is.Null);
            var napes = b.Find("Cage_Wax").GetComponent<Renderer>();
            var manFace = b.GetComponentsInChildren<Transform>(true).Single(t => t.name == "Drinker face");
            float nearFaces = 0, maxRoll = 0, maxWeightLift = 0, rolled = 0, rideDuration = 0;
            var span = a.parent.Find("Loaded rope span");
            Assert.That(span.GetComponentInChildren<MeshRenderer>(),Is.Not.Null);
            var mouse = InputSystem.AddDevice<Mouse>();
            mouse.MakeCurrent();
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
#if UNITY_EDITOR
            InputSystem.settings.editorInputBehaviorInPlayMode =
                InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
#endif
            float autoYaw = 0, manualYaw = 0;
            const float sampleStep = 1f/24;
            var arrivals = new[] { a,b };
            Assert.That(wheel, Is.Not.Null);
            Assert.That(a.parent.GetComponentsInChildren<Transform>().Count(t => t.name.StartsWith("Guide roller")),Is.EqualTo(10));
            Assert.That(a.localPosition.z,Is.LessThan(-195f));
            Quaternion startWheel = wheel.localRotation;
            float maxWheelTurn = 0f;
            float contact = float.PositiveInfinity, miss = 0f, visible = 0f;
            var frameView = Camera.main;
            GameCursor.SetApplicationFocused(true);
            var entryForward = a.parent.forward;
            HomeBedSceneCapture recording = null;
            Time.captureDeltaTime = sampleStep;
            if (System.Environment.GetEnvironmentVariable("BAR_PROMENADE_CAPTURE_CABIN") == "1")
            {
                recording = home.gameObject.AddComponent<HomeBedSceneCapture>();
                recording.Initialize(home,"cabin-party",fullRate:true);
            }
            try
            {
                for (int frame=0;frame<1760 && dream.Phase == OpeningDreamPhase.Cabin;frame++)
                {
                    yield return null;
                    Assert.That(a.localPosition.z+b.localPosition.z, Is.EqualTo(branchSum).Within(.003f));
                    rideDuration += Time.deltaTime;
                    float gap = b.localPosition.z-a.localPosition.z;
                    if (gap is < 34 and > 18)
                    {
                        Assert.That(Vector3.Angle(frameView.transform.forward,entryForward),Is.LessThan(.35f));
                        Assert.That(frameView.fieldOfView,Is.EqualTo(65f).Within(.1f));
                    }
                    if (gap is <= 18 and > -14)
                    {
                        Vector3 rear = napes.bounds.center;
                        AimWithMouse(mouse,a.parent,Vector3.Lerp(party.FaceCentre,rear,Mathf.InverseLerp(-1,-7,gap)));
                    }
                    if (Mathf.Abs(gap)<35 && previousZ.HasValue)
                    {
                        float speed = (previousZ.Value-b.localPosition.z)/Time.deltaTime;
                        minPassSpeed = Mathf.Min(minPassSpeed,speed);
                        maxPassSpeed = Mathf.Max(maxPassSpeed,speed);
                    }
                    previousZ = b.localPosition.z;
                    maxRoll = Mathf.Max(maxRoll,Vector3.Angle(b.up,b.parent.up));
                    maxWeightLift = Mathf.Max(maxWeightLift,weight.localPosition.y-restingWeight.y);
                    rolled = Mathf.Max(rolled,party.LooseBottle.localPosition.x-bottleStart.x);
                    Assert.That(wheel.parent.localPosition.z,Is.EqualTo(restingWeight.y-weight.localPosition.y).Within(.002f));
                    if (frame == 709)
                    {
                        Vector3 hold = a.position, loose = party.LooseBottle.position;
                        using (GameTimeScaleRuntime.AcquirePause())
                        {
                            yield return null;
                            yield return null;
                            Assert.That(a.position,Is.EqualTo(hold));
                            Assert.That(party.LooseBottle.position,Is.EqualTo(loose));
                        }
                        // LateUpdate resumes after the next sample. Start a fresh pair of frames.
                        previousZ = null;
                    }
                    if (!measuredMidspan && gap <= 0)
                    {
                        measuredMidspan = true;
                        Assert.That(span.localScale.y,Is.GreaterThan(1.65f));
                        // The jaw and the rendered span intersect at the loaded knot.
                        const float midZ = -146.5f;
                        float u = (a.localPosition.z+157f)/21f;
                        float rest = 3.4f+(-91f-a.localPosition.z)*1.7f/31f;
                        Vector3 jaw = a.parent.InverseTransformPoint(a.TransformPoint(Vector3.up*3.3f));
                        Assert.That(a.localPosition.z,Is.EqualTo(midZ).Within(3.5f));
                        Assert.That(jaw.y,Is.EqualTo(rest-1.575f*u*(1-u)*span.localScale.y).Within(.025f));
                    }
                    if (frame == 1600)
                    {
                        GameCursor.SetApplicationFocused(true);
                        autoYaw = frameView.transform.eulerAngles.y;
                        inputFixture.Set(mouse.delta,new Vector2(450,0),queueEventOnly:true);
                    }
                    if (frame == 1634)
                    {
                        manualYaw = frameView.transform.eulerAngles.y;
                        Assert.That(Mathf.DeltaAngle(autoYaw,manualYaw),Is.InRange(39,51));
                    }
                    if (frame == 1692)
                        Assert.That(Mathf.Abs(Mathf.DeltaAngle(manualYaw,frameView.transform.eulerAngles.y)),Is.LessThan(2));
                    if (frame is 64 or 520 or 699 or 736 or 749 or 758 or 770 or 792 or 814 or 914 or 1050 or 1565)
                        CaptureNewGameFrame("ravine-"+frame);
                    if (party.IsBraced && Mathf.Abs(gap)<4)
                    {
                        braceSeconds += Time.deltaTime;
                        if (party.FingerClosure < .10f) fingersOpen += Time.deltaTime;
                        Assert.That(Vector3.Dot(elbow.position-shoulder.position,b.up),Is.LessThan(0));
                        float bend = Vector3.Angle(shoulder.position-elbow.position,wrist.position-elbow.position);
                        Assert.That(bend,Is.InRange(30f,158f),"The standing passenger braces with a bent elbow.");
                        maxBraceError = Mathf.Max(maxBraceError,Vector3.Distance(party.HandOnRail,party.RailContact));
                    }
                    maxWheelTurn = Mathf.Max(maxWheelTurn,Quaternion.Angle(startWheel,wheel.localRotation));
                    if (frame%4 == 0)
                    {
                        foreach (var car in arrivals)
                        {
                            Collider[] nearby = Physics.OverlapBox(car.TransformPoint(Vector3.up*1.59f),
                                new Vector3(1.02f,1.75f,1.14f),car.rotation,1<<car.gameObject.layer);
                            Assert.That(nearby.Any(c => c.name.StartsWith("Fence_")),Is.False,
                                $"Cabin intersects the fence at {car.localPosition}.");
                        }
                    }
                    Vector3 p = frameView.WorldToViewportPoint(party.FaceCentre);
                    bool framed = p.z>0 && p.x>.08f && p.x<.92f && p.y>.1f && p.y<.9f;
                    if (framed && Mathf.Abs(gap)<4f) nearFaces += Time.deltaTime;
                    if (framed && party.CheekSpan > .10f && Mathf.Abs(gap)<6f)
                    {
                        stretchedCheek += Time.deltaTime;
                        Assert.That(b.InverseTransformPoint(manFace.position).z,Is.GreaterThan(-.91f),
                            "The man's face must stay in front of the rear boards as the kiss opens.");
                    }
                    if (gap < -2 && gap > -10)
                    {
                        Vector3 back = napes.bounds.center;
                        Vector3 onScreen = frameView.WorldToViewportPoint(back);
                        if (Vector3.Dot((frameView.transform.position-back).normalized,-b.forward)>.55f &&
                            onScreen.z>0 && onScreen.x>.1f && onScreen.x<.9f && onScreen.y>.1f && onScreen.y<.9f)
                            visibleNapes += Time.deltaTime;
                    }
                    if (party.Pouring && framed)
                    {
                        visible += Time.deltaTime;
                        contact = Mathf.Min(contact,party.KissDistance);
                        miss = Mathf.Max(miss,party.MissDistance);
                    }
                }
            }
            finally { if (recording) recording.Complete(); }
            TestContext.Out.WriteLine($"Ride {rideDuration:F2}s, pass speed {minPassSpeed:F3}–{maxPassSpeed:F3}m/s, faces {nearFaces:F2}s, roll {maxRoll:F1}°, weight {maxWeightLift:F2}m, grip error {maxBraceError:F3}m. Visible pour {visible:F2}s, closest lips {contact:F3}m, glass miss {miss:F3}m");
            Assert.That(dream.Phase,Is.EqualTo(OpeningDreamPhase.Street));
            Assert.That(maxWheelTurn,Is.GreaterThan(165f));
            Assert.That(rideDuration,Is.InRange(71f,72.4f));
            Assert.That(measuredMidspan,Is.True);
            Assert.That(minPassSpeed,Is.GreaterThan(1.5f),"The cage must carry its travelling speed through the pass.");
            Assert.That(maxPassSpeed-minPassSpeed,Is.LessThan(.015f),"The haul rope must run evenly from approach to departure.");
            Assert.That(nearFaces,Is.InRange(2f,2.6f));
            Assert.That(braceSeconds,Is.GreaterThan(2f));
            Assert.That(fingersOpen,Is.GreaterThan(1.8f),"Fingers open while the fused palm holds the rail.");
            Assert.That(stretchedCheek,Is.GreaterThan(1.8f),"The cheek remains joined across a visible gap.");
            Assert.That(visibleNapes,Is.GreaterThan(1f),"The rear boards come into view before the fog.");
            Assert.That(maxBraceError,Is.LessThan(.025f),"The braced hand must reach the measured rail.");
            Assert.That(maxRoll,Is.InRange(10f,13f));
            Assert.That(maxWeightLift,Is.InRange(.22f,.26f));
            Assert.That(weight.localPosition,Is.EqualTo(restingWeight));
            Assert.That(rolled,Is.InRange(.88f,.94f));
            OpeningNightmareStage.GetSkyFrame(frameView,out _,out _,out float atExit);
            Vector3 stopped = a.position;
            yield return new WaitForSeconds(2.8f);
            OpeningNightmareStage.GetSkyFrame(frameView,out _,out _,out float settled);
            Assert.That(settled-atExit,Is.GreaterThan(.035f));
            Assert.That(Vector3.Distance(a.position,stopped),Is.LessThan(.03f));
            // Watch the return run from the same spot where the player steps off.
            var localLook = a.parent.InverseTransformDirection(frameView.transform.forward);
            float turnBack = Mathf.DeltaAngle(Mathf.Atan2(localLook.x,localLook.z)*Mathf.Rad2Deg,180);
            float lookLevel = -Mathf.Asin(localLook.y)*Mathf.Rad2Deg;
            yield return LookInDream(mouse,new Vector2(turnBack*10,lookLevel*10));
            yield return new WaitForSeconds(7f);
            Assert.That(a.localPosition.z,Is.LessThan(-98));
            CaptureNewGameFrame("ravine-departure");
            using (GameTimeScaleRuntime.AcquirePause())
            {
                Vector3 held = a.position;
                yield return null;
                yield return null;
                Assert.That(a.position,Is.EqualTo(held));
            }
            yield return new WaitForSeconds(21f);
            Assert.That(a.localPosition.z,Is.LessThan(-145));
            Assert.That(b.localPosition.z,Is.LessThan(-145));
            Assert.That(a.localPosition.z+b.localPosition.z,Is.EqualTo(branchSum).Within(.003f));
            CaptureNewGameFrame("ravine-empty-platform");
            Assert.That(visible,Is.InRange(1.4f,3.7f));
            Assert.That(contact,Is.LessThan(.09f));
            Assert.That(miss,Is.GreaterThan(.065f));
            Assert.That(home.AlarmClock.DisplayedTime,Is.EqualTo("05:00"));
            Assert.That(GameSessionState.IsGameTimeRunning,Is.False);
        }

        [UnityTest]
        public IEnumerator NewGame_PrologueInkJoinsFineSnowUnderMouseLook()
        {
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
#if UNITY_EDITOR
            InputSystem.settings.editorInputBehaviorInPlayMode =
                InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
#endif
            yield return SceneManager.LoadSceneAsync(SceneIds.MainMenu,LoadSceneMode.Single);
            Assert.That(Object.FindAnyObjectByType<StartMenuRoot>().ConfirmSelection(),Is.True);
            HomeInteriorRoot home = null;
            yield return WaitForNewGameHome(value => home = value);
            var dream = home.Sleep.OpeningDream;
            var mouse = InputSystem.AddDevice<Mouse>();
            mouse.MakeCurrent();
            GameCursor.SetApplicationFocused(true);
            for (int step = 0; step < 300 && dream.Phase == OpeningDreamPhase.Cabin; ++step)
                dream.Advance(.25f);
            Assert.That(dream.Phase,Is.EqualTo(OpeningDreamPhase.Street));
            var title = dream.ArrivingCar.parent.Find("Snow from the prologue title");
            CaptureOpeningGameView("prologue","BARGAME_CAPTURE_PROLOGUE_DIR");
            var titleRenderer = title.GetComponent<MeshRenderer>();
            var ink = title.GetComponent<MeshFilter>().sharedMesh;
            float titleStep = Time.captureDeltaTime;
            Time.captureDeltaTime = 1f/30f;
            yield return new WaitForSeconds(2.72f);
            Assert.That(dream.ChapterTitleRemaining,Is.EqualTo(1f));
            Assert.That(titleRenderer.enabled,Is.False);
            var field = dream.ArrivingCar.parent.GetComponentInChildren<CityRainField>();
            var particles = field.Particles;
            var buffer = new ParticleSystem.Particle[particles.main.maxParticles+ink.vertexCount/4];
            float ambientMin = field.Profile.QuietSizeRange.x;
            Assert.That(particles.sizeOverLifetime.x.constant,Is.EqualTo(1f));
            Assert.That(particles.sizeOverLifetime.y.constant,Is.EqualTo(1f));
            Assert.That(particles.sizeOverLifetime.z.constant,Is.EqualTo(1.5f));
            float largestInkOnScreen = 0f, largestInkInMetres = 0f;
            bool sawValleySnow = false;
            for (int frame = 0; frame <= 32; ++frame)
            {
                CaptureOpeningGameView($"prologue-{frame:D2}","BARGAME_CAPTURE_PROLOGUE_DIR");
                var camera = home.CameraFollow.Camera;
                int count = particles.GetParticles(buffer);
                float lens = 2f*Mathf.Tan(camera.fieldOfView*.5f*Mathf.Deg2Rad);
                for (int n = 0; n < count; ++n)
                {
                    var flake = buffer[n];
                    Vector3 screen = camera.WorldToViewportPoint(flake.position);
                    if (screen.z <= camera.nearClipPlane || screen.x < 0 || screen.x > 1 || screen.y < 0 || screen.y > 1) continue;
                    if (flake.startSize >= ambientMin)
                    {
                        sawValleySnow = true;
                        continue;
                    }
                    Vector3 size = flake.GetCurrentSize3D(particles);
                    largestInkInMetres = Mathf.Max(largestInkInMetres,size.x);
                    float diameter = size.magnitude*field.RainRenderer.mesh.bounds.extents.magnitude;
                    largestInkOnScreen = Mathf.Max(largestInkOnScreen,diameter/(screen.z*lens));
                }
                if (frame == 11)
                {
                    Assert.That(dream.ChapterTitleRemaining,Is.InRange(.25f,.75f));
                    Assert.That(titleRenderer.enabled,Is.True);
                    var drawn = ink.GetSubMesh(0);
                    int corner = ((drawn.indexStart+drawn.indexCount)/6-1)*4;
                    Vector3 before = title.TransformPoint(ink.vertices[corner]);
                    var viewportBefore = Camera.main.WorldToViewportPoint(before);
                    inputFixture.Set(mouse.delta,new Vector2(115,0),queueEventOnly:true);
                    yield return null;
                    yield return null;
                    Vector3 after = title.TransformPoint(ink.vertices[corner]);
                    Assert.That(Vector3.Distance(before,after),Is.LessThan(.12f),"Released ink followed the panning camera.");
                    Assert.That(Mathf.Abs(Camera.main.WorldToViewportPoint(after).x-viewportBefore.x),
                        Is.GreaterThan(.045f),"Mouse look must move airborne ink across the screen.");
                    inputFixture.Set(mouse.delta,new Vector2(-115,0),queueEventOnly:true);
                }
                yield return new WaitForSeconds(.085f);
            }
            Time.captureDeltaTime = titleStep;
            Assert.That(titleRenderer.enabled,Is.False);
            Assert.That(sawValleySnow,Is.True,"Full-size valley snow should still be visible as the title breaks.");
            Assert.That(largestInkInMetres,Is.InRange(.0007f,.00145f),"Only the ink should break into fine powder.");
            Assert.That(largestInkOnScreen,Is.LessThan(.025f));
            Assert.That(dream.ChapterTitleRemaining,Is.Zero);
            var score = dream.ArrivingCar.parent.GetComponentInChildren<PrologueNightmareMusicPlayer>();
            if (Resources.Load<AudioClip>(PrologueNightmareMusicPlayer.ResourcePath))
            {
                yield return WaitUntil(() => score.Source.isPlaying && score.NormalizedGain == 1f,
                    "The prologue score did not reach its playback level.");
                Assert.That(score.Source.volume,Is.EqualTo(.60f).Within(.001f));
            }
        }

        [Test]
        public void DeviceHintsFollowInputAndCraneWorksWithoutMouse()
        {
            GameCursor.SetApplicationFocused(true);
            Gamepad pad = InputSystem.AddDevice<Gamepad>();
            var mouse = InputSystem.AddDevice<Mouse>();
            inputFixture.Press(keyboard.jKey);
            string keyboardHint = LocalizationService.Get("interaction.stand_up");
            Assert.That(keyboardHint, Does.StartWith("E "));
            inputFixture.Set(pad.leftStick, new Vector2(.06f, 0f));
            Assert.That(GameInputDevice.UsingGamepad, Is.False);
            inputFixture.Set(pad.leftStick, Vector2.left);
            Assert.That(LocalizationService.Get("interaction.stand_up"), Does.StartWith("A "));
            inputFixture.Set(mouse.delta, new Vector2(4f, 1f));
            Assert.That(LocalizationService.Get("interaction.stand_up"), Is.EqualTo(keyboardHint));
            InputSystem.RemoveDevice(mouse);
            InputSystem.RemoveDevice(keyboard);
            inputFixture.Set(pad.rightStick, Vector2.up);
            inputFixture.Press(pad.rightTrigger);
            GameInput.ReadDockCrane(.1f, out var axes, out float hoist, out bool grip);
            Assert.That(axes.x, Is.LessThan(-.9f));
            Assert.That(hoist, Is.GreaterThan(0f));
            Assert.That(grip, Is.True);
            Assert.That(GameInput.ReadNightmareLook(.1f).y, Is.GreaterThan(0f));
            Assert.That(GameInput.SingingHeld, Is.True);
            Assert.That(LocalizationService.Get("interaction.port_crane_pick"), Does.Contain("RT"));
            inputFixture.Press(pad.buttonEast);
            Assert.That(GameInput.WasPressed(GameInputAction.PuzzleExit, GameInputContext.Contextual), Is.True);
            InputSystem.RemoveDevice(pad);
            Assert.That(LocalizationService.Get("interaction.stand_up"), Is.EqualTo(keyboardHint));
            var playStation = InputSystem.AddDevice<UnityEngine.InputSystem.DualShock.DualShockGamepad>();
            inputFixture.Press(playStation.buttonSouth);
            Assert.That(LocalizationService.Get("interaction.stand_up"), Does.StartWith("× "));
            Assert.That(LocalizationService.Get("interaction.port_crane_pick"), Does.Contain("R2"));
            keyboard = InputSystem.AddDevice<Keyboard>();
            inputFixture.Press(keyboard.eKey);
            Assert.That(LocalizationService.Get("interaction.stand_up"), Is.EqualTo(keyboardHint));
        }

        [UnityTest]
        public IEnumerator NewGame_CablewayToSleepingBodyAndStand()
        {
            // The test fixture restores the previous Input System in TearDown.
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
#if UNITY_EDITOR
            InputSystem.settings.editorInputBehaviorInPlayMode =
                InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
#endif
            yield return SceneManager.LoadSceneAsync(SceneIds.MainMenu, LoadSceneMode.Single);
            var menu = Object.FindAnyObjectByType<StartMenuRoot>();
            GameSessionState.TrySetDebugHeroCorruptionLevel(7);
            Gamepad pad = InputSystem.AddDevice<Gamepad>();
            inputFixture.Press(pad.buttonSouth, queueEventOnly: true);
            yield return null;
            inputFixture.Release(pad.buttonSouth, queueEventOnly: true);
            HomeInteriorRoot home = null;
            yield return WaitForNewGameHome(value => home = value);
            var dream = home.Sleep.OpeningDream;
            var hero = (Player3DCharacterPresentation)home.Player.Visual;
            Assert.That(dream.Phase, Is.EqualTo(OpeningDreamPhase.Cabin));
            Assert.That(dream.ArmLevel, Is.EqualTo(7));
            Assert.That(GameSessionState.IsGameTimeRunning, Is.False);
            Assert.That(GameSessionState.GameTimeOfDayMinutes, Is.EqualTo(300d));
            Assert.That(home.AlarmClock.DisplayedTime, Is.EqualTo("05:00"));
            AssertFreshStoryAppearance(home, hero);
            var wakeFrame = home.gameObject.AddComponent<OpeningWakeFrameProbe>();
            wakeFrame.Home = home;
            wakeFrame.Hero = hero;
            Assert.That(dream.DreamAlarm.volume, Is.Zero);
            var mouse = InputSystem.AddDevice<Mouse>();
            mouse.MakeCurrent();
            AudioSource valleyHum = dream.ArrivingCar.parent.GetComponent<AudioSource>();
            Assert.That(valleyHum.clip.name,Is.EqualTo("OpeningValleyHum"));
            Assert.That(valleyHum.loop && valleyHum.isPlaying,Is.True);
            var score = dream.ArrivingCar.parent.GetComponentInChildren<PrologueNightmareMusicPlayer>();
            Assert.That(score.ActiveClip,Is.EqualTo(Resources.Load<AudioClip>(PrologueNightmareMusicPlayer.ResourcePath)));
            Assert.That(score.Source.isPlaying,Is.False);
            Assert.That(dream.ChapterTitleRemaining,Is.Zero);
            Assert.That(valleyHum.outputAudioMixerGroup,Is.EqualTo(GameAudioMixer.GetGroup(GameAudioGroup.AmbienceBeds)));
            Assert.That(OpeningNightmareStage.ArrivalDarkness(Camera.main),Is.GreaterThan(.98f));
            Time.timeScale = 3;
            yield return WaitUntil(() => OpeningNightmareStage.ArrivalDarkness(Camera.main) < .72f,"Cabin did not emerge from black.");
            CaptureNewGameFrame("cabin-centre");
            using (GameTimeScaleRuntime.AcquirePause())
            {
                float held = OpeningNightmareStage.ArrivalDarkness(Camera.main);
                yield return null;
                yield return null;
                Assert.That(OpeningNightmareStage.ArrivalDarkness(Camera.main),Is.EqualTo(held));
            }
            yield return WaitUntil(() => OpeningNightmareStage.ArrivalDarkness(Camera.main) < .35f,"Reveal stopped short of the cabin walls.");
            CaptureNewGameFrame("cabin-widening");
            yield return WaitUntil(() => OpeningNightmareStage.ArrivalDarkness(Camera.main) == 0f,"Corners stayed dark.");
            CaptureNewGameFrame("cabin");
            Assert.That(valleyHum.isPlaying,Is.True);
            float outdoorVolume = valleyHum.volume;
            Assert.That(outdoorVolume,Is.InRange(.05f,.20f));
            yield return WaitUntil(() => dream.PassingParty.Pouring,"The party never came alongside.",45f);
            Assert.That(dream.ChapterTitleRemaining,Is.Zero);
            Assert.That(score.Source.isPlaying,Is.False);
            CaptureNewGameFrame("passing-cabin");
            yield return WaitUntil(() => dream.Phase == OpeningDreamPhase.Street, "Cabin did not reach its dock.");
            GameCursor.SetApplicationFocused(true); // Graphics-enabled batchmode has no focused Game View.
            keyboard.MakeCurrent();
            Time.timeScale = 1;
            Assert.That(dream.ChapterTitleRemaining,Is.EqualTo(1f),"The full title should cut in on alighting.");
            var title = dream.ArrivingCar.parent.Find("Snow from the prologue title");
            var strike = title.GetComponent<AudioSource>();
            var titleStrikeClip = strike.clip;
            Assert.That(strike.isPlaying && strike.clip.name == "OpeningStationStrike",Is.True);
            Assert.That(strike.outputAudioMixerGroup,Is.EqualTo(GameAudioMixer.GetGroup(GameAudioGroup.SfxGameplay)));
            Assert.That(LocalizationService.Get("opening.chapter.prologue"),Is.EqualTo("Пролог"));
            CaptureOpeningGameView("prologue","BARGAME_CAPTURE_PROLOGUE_DIR");
            if (score.ActiveClip)
            {
                Assert.That(score.Source.isPlaying && score.Source.loop,Is.True);
                Assert.That(home.Music.IsPlaybackSuppressed,Is.True);
                Assert.That(score.Source.outputAudioMixerGroup,Is.EqualTo(GameAudioMixer.MusicGroup));
                Assert.That(score.ToneFilter.cutoffFrequency,Is.InRange(4000f,6500f));
                Assert.That(score.GetComponent<AudioReverbFilter>().decayTime,Is.GreaterThan(2f));
            }
            Transform village = dream.DreamAlarm.transform.parent;
            var eclipseLamp = village.Find("Eclipse over the valley").GetComponent<Light>();
            Assert.That(eclipseLamp.transform.localPosition,Is.EqualTo(OpeningNightmareStage.EclipseCentre));
            float AirGlow() => OpeningNightmareStage.ValleyGlow(village.InverseTransformPoint(Camera.main.transform.position));
            float stationGlow = AirGlow();
            Assert.That(stationGlow,Is.InRange(.2f,.4f));
            CaptureNewGameFrame("valley-station");
            var walkingBody = dream.DreamAlarm.transform.parent.Find("Dreamer").GetComponent<Player3DAssetRegistry>();
            var field = dream.DreamAlarm.transform.parent.GetComponentInChildren<CityRainField>();
            Assert.That(field.Kind, Is.EqualTo(CityPrecipitationKind.Blizzard));
            var snow = field.RainRenderer;
            Assert.That(snow.sharedMaterial, Is.SameAs(HomeUrineResources.Liquid));
            Assert.That(snow.mesh, Is.SameAs(HomeUrineResources.Mesh("Droplet")));
            Assert.That(field.Particles.shape.position.y, Is.Zero);
            Assert.That(field.Particles.velocityOverLifetime.y.constantMin, Is.EqualTo(-field.Profile.FallSpeedRange.y));
            Assert.That(field.Particles.velocityOverLifetime.y.constantMax, Is.EqualTo(-field.Profile.FallSpeedRange.x));
            Assert.That(field.Particles.particleCount, Is.Positive);
            var leftSleeve = walkingBody.MeshBindings.First(b => b.MeshName == "CLO_JacketSleeve.L").Renderer;
            var rightSleeve = walkingBody.MeshBindings.First(b => b.MeshName == "CLO_JacketSleeve.R").Renderer;
            Assert.That(leftSleeve.shadowCastingMode,Is.EqualTo(ShadowCastingMode.ShadowsOnly));
            Assert.That(rightSleeve.shadowCastingMode,Is.EqualTo(ShadowCastingMode.ShadowsOnly));
            float startX = dream.StreetPosition.x, startTime = Time.time;
            Hold(keyboard.dKey, true);
            yield return new WaitForSeconds(.30f);
            float launchSpeed = (dream.StreetPosition.x-startX)/(Time.time-startTime);
            Assert.That(launchSpeed,Is.InRange(.12f,1.22f),"The first step should push gradually into motion.");
            Assert.That(dream.UpperBodyLag.x,Is.LessThan(-.05f),"The shoulders and hands should trail the feet on launch.");
            CaptureNewGameFrame("street-launch");
            yield return WaitUntil(() => dream.StreetPosition.x > .88f,"Could not step sideways off the centreline.");
            Hold(keyboard.dKey, false);
            float releasedX = dream.StreetPosition.x;
            yield return new WaitForSeconds(.30f);
            Assert.That(dream.UpperBodyLag.x,Is.GreaterThan(.04f),"The body should carry through braking.");
            yield return new WaitForSeconds(.78f);
            Assert.That(dream.StreetPosition.x-releasedX,Is.InRange(.32f,.78f),"Releasing the key should carry the body a short distance.");
            float settledX = dream.StreetPosition.x;
            yield return new WaitForSeconds(.35f);
            Assert.That(dream.StreetPosition.x,Is.EqualTo(settledX).Within(.035f));
            Assert.That(Mathf.Abs(dream.UpperBodyLag.x),Is.LessThan(.06f));
            Time.timeScale = 3;
            Hold(keyboard.aKey, true);
            yield return WaitUntil(() => dream.StreetPosition.x < .06f,"Could not return across the deck.");
            Hold(keyboard.aKey, false);
            Assert.That(dream.StreetDistance, Is.EqualTo(0).Within(.22f));
            yield return LookInDream(mouse,new Vector2(0,-800));
            Assert.That(dream.DreamBodyVisible,Is.True);
            AssertInOpeningFrame(Camera.main,dream.DreamFoot);
            CaptureNewGameFrame("boots-on-deck");
            yield return LookInDream(mouse,new Vector2(0,800));
            yield return LookInDream(mouse,new Vector2(310,48));
            float snowBefore = field.Particles.time;
            yield return new WaitForSeconds(.32f);
            Assert.That(field.Particles.time, Is.Not.EqualTo(snowBefore));
            CaptureNewGameFrame("rising-drops");
            yield return LookInDream(mouse,new Vector2(-310,-48));
            Assert.That(GameSessionState.GameTimeOfDayMinutes, Is.EqualTo(300d));
            Assert.That(hero.CurrentFacialExpression, Is.EqualTo(PlayerFacialExpression.ClosedBlink));
            Hold(keyboard.wKey, true);
            Assert.That(GameInput.ReadModalMovement().y, Is.Positive, "The queued keyboard must reach the modal movement owner.");
            yield return WaitUntil(() => dream.StreetDistance > 4f,"Could not reach steady walking pace.");
            float previousStep = Time.captureDeltaTime;
            try
            {
                // Saving the two GPU readbacks can otherwise advance the next frame
                // past the short interval in which the feet still travel forward.
                Time.captureDeltaTime = 1f / (60f * Time.timeScale);
                float cruiseZ = dream.StreetDistance, cruiseTime = Time.time;
                yield return new WaitForSeconds(.8f);
                Assert.That((dream.StreetDistance-cruiseZ)/(Time.time-cruiseTime),Is.InRange(1.9f,2.65f));
                CaptureNewGameFrame("street-stride");
                if (System.Environment.GetEnvironmentVariable("BAR_PROMENADE_CAPTURE_OPENING_SNOW") == "1")
                {
                    snow.forceRenderingOff = true;
                    try { AreaCaptureFixture.CaptureCurrentCamera(Camera.main,"NewGame","street-without-flakes"); }
                    finally { snow.forceRenderingOff = false; }
                }
                Hold(keyboard.wKey,false);
                Hold(keyboard.sKey,true);
                float reversingZ = dream.StreetDistance;
                yield return new WaitForSeconds(.18f);
                Assert.That(dream.StreetDistance,Is.GreaterThan(reversingZ+.07f),"Reversal must first unload the forward step.");
                yield return WaitUntil(() => dream.StreetDistance < reversingZ-.2f,"Could not reverse the stride.");
            }
            finally { Time.captureDeltaTime = previousStep; }
            Hold(keyboard.sKey,false);
            Hold(keyboard.wKey,true);
            inputFixture.Set(mouse.delta,new Vector2(410,0),queueEventOnly:true);
            yield return null;
            yield return null;
            CaptureNewGameFrame("street-turn");
            yield return LookInDream(mouse,new Vector2(-410,0));
            if (System.Environment.GetEnvironmentVariable("BAR_PROMENADE_CAPTURE_OPENING_SNOW") == "1")
            {
                float previousDelta = Time.captureDeltaTime;
                try
                {
                    Time.captureDeltaTime = 1f/(24f*Time.timeScale);
                    for (int frame=0;frame<120;frame++)
                    {
                        yield return null;
                        AreaCaptureFixture.CaptureCurrentCamera(Camera.main,"NewGame/Snow",$"{frame:D3}",960,540);
                    }
                }
                finally { Time.captureDeltaTime = previousDelta; }
            }
            yield return WaitUntil(() => dream.StreetDistance >= 25.5f,"Did not reach the side passage.",60);
            Hold(keyboard.wKey,false);
            Hold(keyboard.dKey,true);
            yield return WaitUntil(() => dream.StreetPosition.x > 3.15f,"The gap between snowbanks is blocked.");
            Hold(keyboard.dKey,false);
            Hold(keyboard.wKey,true);
            yield return WaitUntil(() => dream.StreetDistance >= 28f,"Could not walk behind the drift.");
            Hold(keyboard.wKey,false);
            CaptureNewGameFrame("service-yard");
            Hold(keyboard.aKey,true);
            yield return WaitUntil(() => dream.StreetPosition.x < .08f,"Could not rejoin the street.");
            Hold(keyboard.aKey,false);
            Hold(keyboard.wKey,true);
            yield return WaitUntil(() => dream.StreetDistance > 37, "Forward walking did not reach the workshop.", 60f);
            Hold(keyboard.wKey, false);
            yield return null;
            Assert.That(dream.DreamAlarm.volume, Is.Zero);
            Assert.That(dream.TrackCount,Is.GreaterThan(5));
            yield return AreaCaptureFixture.CaptureOpeningSound(dream.DreamAlarm,"workshop",false);
            using (GameTimeScaleRuntime.AcquirePause())
            {
                float held = dream.StreetDistance;
                yield return null; // HomeSleepController applies the pause in LateUpdate.
                Assert.That(field.Particles.isPaused, Is.True);
                float heldSnow = field.Particles.time;
                float heldCorona = OpeningNightmareStage.CoronaPhase;
                yield return null;
                Assert.That(dream.StreetDistance, Is.EqualTo(held));
                Assert.That(field.Particles.time,Is.EqualTo(heldSnow));
                Assert.That(OpeningNightmareStage.CoronaPhase,Is.EqualTo(heldCorona));
            }
            CaptureNewGameFrame("street");
            float workshopGlow = AirGlow();
            Assert.That(workshopGlow,Is.GreaterThan(stationGlow+.12f));
            yield return LookInDream(mouse,new Vector2(0,310));
            AssertEclipseAboveGable(dream);
            CaptureNewGameFrame("sky-workshop");
            if (System.Environment.GetEnvironmentVariable("BAR_PROMENADE_CAPTURE_ECLIPSE") == "1")
            {
                float previousDelta = Time.captureDeltaTime;
                try
                {
                    Time.captureDeltaTime = 1f/(12f*Time.timeScale);
                    for (int frame=0;frame<72;frame++)
                    {
                        yield return null;
                        AreaCaptureFixture.CaptureCurrentCamera(Camera.main,"NewGame/Eclipse",$"{frame:D3}",960,540);
                    }
                }
                finally { Time.captureDeltaTime = previousDelta; }
            }
            yield return LookInDream(mouse,new Vector2(0,-310));
            Hold(keyboard.wKey, true);
            yield return WaitUntil(() => dream.StreetDistance >= 39.7f,"Did not reach the workshop yard.");
            Hold(keyboard.wKey,false);
            Hold(keyboard.aKey,true);
            yield return WaitUntil(() => dream.StreetPosition.x < -3.25f,"The workshop courtyard entrance is blocked.");
            Hold(keyboard.aKey,false);
            Hold(keyboard.wKey,true);
            yield return WaitUntil(() => dream.StreetDistance >= 46.7f,"Could not circle the workshop chair.");
            Hold(keyboard.wKey,false);
            CaptureNewGameFrame("chair-from-yard");
            Hold(keyboard.dKey,true);
            yield return WaitUntil(() => dream.StreetPosition.x >= -.07f,"The courtyard exit is blocked.");
            Hold(keyboard.dKey,false);
            Hold(keyboard.wKey,true);
            yield return WaitUntil(() => dream.StreetDistance >= 66, "Did not reach the last houses.",60);
            Assert.That(dream.DreamAlarm.volume, Is.Zero);
            yield return WaitUntil(() => dream.StreetDistance >= 79, "Did not reach the churn.");
            Hold(keyboard.wKey, false);
            yield return null;
            Assert.That(dream.DreamAlarm.volume, Is.GreaterThan(.15f));
            yield return AreaCaptureFixture.CaptureOpeningSound(dream.DreamAlarm,"churn",true);
            float lastHouseGlow = AirGlow();
            Assert.That(lastHouseGlow,Is.GreaterThan(workshopGlow+.20f));
            yield return LookInDream(mouse,new Vector2(0,620));
            AssertEclipseAboveGable(dream);
            CaptureNewGameFrame("sky-last-houses");
            yield return LookInDream(mouse,new Vector2(0,-620));
            CaptureNewGameFrame("valley-last-houses");
            Hold(keyboard.sKey, true);
            yield return WaitUntil(() => dream.StreetDistance < 67, "Did not retreat beyond the audible area.");
            Hold(keyboard.sKey, false);
            yield return null;
            Assert.That(dream.DreamAlarm.volume, Is.Zero);
            yield return AreaCaptureFixture.CaptureOpeningSound(dream.DreamAlarm,"retreat",false);
            Assert.That(AirGlow(),Is.LessThan(lastHouseGlow-.03f),"Retreat must take the player back into the dimmer valley.");
            Hold(keyboard.wKey, true);
            yield return WaitUntil(() => dream.StreetDistance >= 84.5f,"Did not reach the gable clock.");
            Hold(keyboard.wKey,false);
            yield return LookInDream(mouse,new Vector2(0,195));
            var clockGlass = dream.DreamAlarm.transform.parent.Find("GableClock_Glass").GetComponent<Renderer>();
            AssertInOpeningFrame(Camera.main,clockGlass.bounds.center);
            Assert.That(home.AlarmClock.DisplayedTime,Is.EqualTo("05:00"));
            CaptureNewGameFrame("gable-clock");
            yield return LookInDream(mouse,new Vector2(0,-195));
            Hold(keyboard.wKey,true);
            yield return WaitUntil(() => home.InteractionPrompt.PromptKey == "interaction.lodge_door.open",
                "Did not reach mother's door.", 60f);
            Hold(keyboard.wKey, false);
            Assert.That(GameSessionState.IsGameTimeRunning, Is.False);
            Assert.That(home.Opening.TryWake(), Is.False);
            Assert.That(dream.AlarmProximity, Is.GreaterThan(.99f));
            Assert.That(valleyHum.isPlaying,Is.True);
            Assert.That(valleyHum.volume,Is.InRange(.01f,outdoorVolume*.4f));
            yield return AreaCaptureFixture.CaptureOpeningSound(dream.DreamAlarm,"door",true);
            AssertInOpeningFrame(Camera.main, dream.DoorHandle);
            CaptureNewGameFrame("door");
            Assert.That(dream.ChapterTitleRemaining,Is.Zero);
            Time.timeScale = 1;
            // The door uses game time and the score fades in real time. Keep both clocks together.
            Time.captureDeltaTime = 0f;
            inputFixture.Press(keyboard.eKey, queueEventOnly: true);
            yield return new WaitForSeconds(1.42f);
            Assert.That(Vector3.Distance(dream.DreamGrip,dream.DoorHandle),Is.LessThan(.045f));
            yield return new WaitForSeconds(1.48f);
            CaptureNewGameFrame("threshold");
            Assert.That(valleyHum.isPlaying,Is.False);
            if (score.ActiveClip)
            {
                Assert.That(score.NormalizedGain,Is.EqualTo(1f));
                yield return WaitUntil(() => score.NormalizedGain is > .1f and < .9f,"No audible fade after opening the door.");
                Assert.That(dream.Phase,Is.EqualTo(OpeningDreamPhase.Threshold));
            }
            yield return WaitUntil(() => dream.Phase == OpeningDreamPhase.Fall, "Door did not lead into the fall.");
            Assert.That(score.Source.isPlaying,Is.False);
            Assert.That(snow.gameObject.activeInHierarchy, Is.False);
            Assert.That(dream.DreamBodyVisible,Is.False,"The dream body must disappear on the first fall frame.");
            var shaftSet = dream.DreamAlarm.transform.parent;
            int bedroomLayer = 1 << home.Room.Find("Home Back Wall").gameObject.layer;
            Assert.That(shaftSet.GetComponentsInChildren<Camera>(true),Is.Empty,
                "The shaft must never project a separate view of the apartment.");
            Assert.That(Camera.main.cullingMask & bedroomLayer,Is.Zero);
            Time.timeScale = 1;
            Time.captureDeltaTime = wakeFrame.RecordFall ? 1f/24f : 1f/60f;
            IEnumerator WatchStation(float depth, Vector3 bearing)
            {
                float deadline = Time.realtimeSinceStartup + TimeoutSeconds;
                while (dream.FallDistance < depth)
                {
                    Assert.That(Time.realtimeSinceStartup,Is.LessThan(deadline),"Fall did not reach "+depth);
                    Assert.That(dream.Phase,Is.EqualTo(OpeningDreamPhase.Fall));
                    Vector3 look = Camera.main.transform.position+shaftSet.TransformDirection(bearing);
                    AimWithMouse(mouse,shaftSet,look,.3f);
                    yield return null;
                }
            }
            inputFixture.Set(mouse.delta,new Vector2(0,880),queueEventOnly:true);
            yield return WaitUntil(() => dream.FallDistance >= 1.25f, "The door did not drop away.");
            CaptureNewGameFrame("closing-skylight");
            inputFixture.Set(mouse.delta,new Vector2(0,-1460),queueEventOnly:true);
            yield return WaitUntil(() => dream.FallDistance >= 23, "Corridor did not fall away.");
            CaptureNewGameFrame("shaft");
            Assert.That(eclipseLamp.enabled,Is.False,"The closed shaft cuts off the eclipse light.");
            yield return WatchStation(41.8f,new Vector3(7,-.7f,.1f));
            CaptureNewGameFrame("side-corridor");
            yield return null; // Consume the final queued mouse delta.
            var corridorLook = Camera.main.transform.forward;
            yield return WaitUntil(() => dream.FallDistance >= 116f,"Did not pass the residential landings.");
            Assert.That(Vector3.Angle(Camera.main.transform.forward,corridorLook),Is.LessThan(.35f),
                "The corridor must stay on the player's last bearing.");
            yield return WatchStation(125f,new Vector3(2.4f,-1.8f,2.1f));
            CaptureNewGameFrame("empty-cage");
            yield return WatchStation(163f,new Vector3(-1.9f,-1.4f,1.2f));
            CaptureNewGameFrame("folded");
            AssertInOpeningFrame(Camera.main,dream.FoldedHead);
            yield return WatchStation(219f,new Vector3(2.5f,.9f,1.2f));
            CaptureNewGameFrame("companion");
            AssertInOpeningFrame(Camera.main,dream.CompanionHead);
            using (GameTimeScaleRuntime.AcquirePause())
            {
                float held = dream.FallDistance;
                yield return null;
                yield return null;
                Assert.That(dream.FallDistance, Is.EqualTo(held));
            }
            var forward = Camera.main.transform.forward;
            yield return LookInDream(mouse,new Vector2(-850,180));
            Assert.That(Vector3.Angle(forward, Camera.main.transform.forward), Is.GreaterThan(35f),
                "The player must be able to turn away from the companion cage.");
            CaptureNewGameFrame("look-back");
            inputFixture.Set(mouse.delta,new Vector2(850,-180),queueEventOnly:true);
            float cageOffset = dream.CompanionHead.y-Camera.main.transform.position.y;
            yield return WaitUntil(() => dream.FallDistance >= 264, "Companion never crossed the lit strip.");
            Assert.That(dream.CompanionHead.y-Camera.main.transform.position.y, Is.EqualTo(cageOffset).Within(.12f));
            yield return WatchStation(276f,new Vector3(2.5f,.6f,1.2f));
            CaptureNewGameFrame("gate");
            yield return WatchStation(383f,new Vector3(-1.7f,-3.1f,.6f));
            Assert.That(Camera.main.cullingMask & bedroomLayer,Is.Zero,
                "The apartment must stay out of the corridor shot through the last inspection cage.");
            Assert.That(dream.DreamBodyVisible,Is.False);
            Assert.That(dream.ImpactSpring.isPlaying,Is.False);
            CaptureNewGameFrame("inspection");
            yield return WaitUntil(() => dream.FallDistance >= 411f, "Missing sleeping body.");
            Assert.That(GameSessionState.GameTimeOfDayMinutes, Is.EqualTo(300d));
            Time.timeScale = 1;
            CaptureNewGameFrame("sleeper");
            yield return WaitUntil(() => dream.FallDistance >= 432f,"The camera did not take the bedside shot.");
            Assert.That(Camera.main.cullingMask & bedroomLayer,Is.Not.Zero);
            Assert.That(dream.DreamBodyVisible,Is.True);
            Assert.That(dream.ImpactSpring.isPlaying,Is.False);
            Assert.That(leftSleeve.shadowCastingMode,Is.Not.EqualTo(ShadowCastingMode.ShadowsOnly));
            Assert.That(rightSleeve.shadowCastingMode,Is.Not.EqualTo(ShadowCastingMode.ShadowsOnly));
            AssertInOpeningFrame(Camera.main,dream.DreamPelvis);
            AssertInOpeningFrame(Camera.main,hero.Registry.Anchors.Head.position);
            CaptureNewGameFrame("bedside");
            yield return WaitUntil(() => dream.ImpactSpring.isPlaying,"Missing pre-impact sound.");
            Assert.That(dream.DistanceToBed,Is.InRange(8f,11f));
            yield return AreaCaptureFixture.CaptureOpeningSound(dream.ImpactSpring,"pre-impact",true,.01f,.12f);
            yield return WaitUntil(() => dream.Phase == OpeningDreamPhase.Contact, "Did not land on sleeper.");
            Assert.That(dream.Phase, Is.EqualTo(OpeningDreamPhase.Contact));
            float earlyFlight = wakeFrame.SpeedBetween(20,30);
            float middleFlight = wakeFrame.SpeedBetween(180,200);
            float lateFlight = wakeFrame.SpeedBetween(315,345);
            Assert.That(earlyFlight, Is.GreaterThan(15f));
            Assert.That(middleFlight, Is.GreaterThan(earlyFlight*1.8f));
            Assert.That(lateFlight, Is.GreaterThan(middleFlight+7f));
            foreach (int from in new[] { 40, 123, 162, 218, 272, 335, 383, 413 })
            {
                float ballistic = Mathf.Sqrt(144f+12f*(from+1.5f));
                Assert.That(wakeFrame.SpeedBetween(from,from+3),Is.EqualTo(ballistic).Within(.6f),
                    $"The fall must carry through {from} m without braking.");
            }
            float finalSpeed = wakeFrame.SpeedBetween(444,449);
            Assert.That(finalSpeed/Mathf.Sqrt(144f+12f*446.5f),Is.InRange(.095f,.105f));
            Assert.That(10f/wakeFrame.SpeedBetween(439,449),Is.InRange(1.30f,1.40f),
                "Give the bedside merge time to read while the double is moving.");
            Assert.That(dream.FallDistance, Is.InRange(449f,453f));
            Assert.That(GameSessionState.IsGameTimeRunning, Is.False);
            Assert.That(dream.DreamBodyVisible,Is.False);
            AssertInOpeningFrame(Camera.main,hero.Registry.Anchors.Head.position);
            AssertInOpeningFrame(Camera.main,hero.Registry.Anchors.RightGrip.position);
            Assert.That(dream.ImpactSpring.isPlaying,Is.False);
            Assert.That(Vector3.Distance(dream.DreamPelvis,hero.Registry.Anchors.Pelvis.position),Is.LessThan(.012f));
            Assert.That(Vector3.Distance(dream.DreamGrip,hero.Registry.Anchors.RightGrip.position),Is.LessThan(.012f));
            CaptureNewGameFrame("contact");
            yield return WaitUntil(() => wakeFrame.SawFirstOpenFrame, "The sleeping rig did not open its eyes.");
            Assert.That(wakeFrame.LandedAsleepWithAlarm, Is.True);
            Assert.That(wakeFrame.ClockOrEyesChangedEarly, Is.False);
            Assert.That(wakeFrame.StartMinute, Is.EqualTo(300d));
            Assert.That(wakeFrame.EyeInFrame.x,Is.InRange(.05f,.95f));
            Assert.That(wakeFrame.EyeInFrame.y,Is.InRange(.05f,.95f));
            Assert.That(wakeFrame.EyeInFrame.z,Is.GreaterThan(.15f));
            Assert.That(wakeFrame.FirstExpression, Is.EqualTo(PlayerFacialExpression.Horror));
            Assert.That(home.Sleep.OpeningDream, Is.Null);
            Assert.That(OpeningNightmareStage.TryGetFold(Camera.main, out _), Is.False);
            Assert.That(GameSessionState.GameDayNumber, Is.EqualTo(1));
            Assert.That(GameSessionState.GameHour, Is.EqualTo(5));
            Assert.That(GameSessionState.GameMinute, Is.Zero);
            Assert.That(home.AlarmClock.DisplayedTime, Is.EqualTo("05:00"));
            AssertFreshStoryAppearance(home, hero);
            CaptureNewGameFrame("eyes-open");
            yield return WaitUntil(() => wakeFrame.SawFirstLook, "Missing recoil on the pillow.");
            Assert.That(hero.ActiveClipName, Is.EqualTo("BedSleepLoop"));
            Assert.That(wakeFrame.GuardTravel,
                Is.GreaterThan(.08f), "The free hand must draw in independently of the moving chest.");
            CaptureNewGameFrame("recoil");
            yield return WaitUntil(() => wakeFrame.SawReturnLook, "Missing second look.");
            Assert.That(wakeFrame.LookAngle, Is.GreaterThan(16f));
            CaptureNewGameFrame("listen");
            yield return WaitUntil(() => home.AnimatedInteraction.Phase == PlayerAnimatedInteractionPhase.Exiting,
                "The sleeper never released the protective pose.");
            Assert.That(wakeFrame.ReleasedWristDistance, Is.LessThan(.09f));
            Assert.That(home.Sleep.WakeWriting, Is.Null);
            yield return WaitUntil(() => home.Sleep.Phase == HomeSleepPhase.Recovering,
                "The hero did not reach the supported seat.", 55f);
            var writing = home.Sleep.WakeWriting;
            Camera seatedCamera = home.CameraFollow.Camera;
            Pose seatedShot = new Pose(seatedCamera.transform.position, seatedCamera.transform.rotation);
            float seatedFov = seatedCamera.fieldOfView;
            Assert.That(writing, Is.Not.Null);
            Assert.That(writing.Strike.clip, Is.SameAs(titleStrikeClip));
            Assert.That(writing.Strike.isPlaying, Is.True);
            Assert.That(writing.Strike.outputAudioMixerGroup, Is.EqualTo(GameAudioMixer.GetGroup(GameAudioGroup.SfxGameplay)));
            Assert.That(home.Room.InverseTransformPoint(writing.Strike.transform.position).x,
                Is.LessThan(home.BedInteractionPlan.SeatHipPosition.x));
            Assert.That(LocalizationService.Get("opening.wall.day"), Is.EqualTo("День 1"));
            Assert.That(LocalizationService.Get("opening.wall.work"), Is.EqualTo("Я должен добраться до работы"));
            CaptureNewGameFrame("recovering");
            Assert.That(home.Sleep.WaitingForStandUp, Is.True, "The supported seat must already accept input.");
            yield return null;
            Assert.That(home.InteractionPrompt.PromptKey, Is.EqualTo("interaction.stand_up"));
            CaptureNewGameFrame("awake");
            Assert.That(home.Sleep.WakeWriting, Is.SameAs(writing));
            Assert.That(writing.Scattering, Is.False);
            inputFixture.Set(mouse.delta, new Vector2(190, -70), queueEventOnly: true);
            for (int frame = 0; frame < 5; ++frame)
            {
                yield return null;
                Assert.That(Vector3.Distance(seatedCamera.transform.position, seatedShot.position), Is.LessThan(.0001f));
                Assert.That(Quaternion.Angle(seatedCamera.transform.rotation, seatedShot.rotation), Is.LessThan(.01f));
                Assert.That(seatedCamera.fieldOfView, Is.EqualTo(seatedFov).Within(.001f));
            }
            AssertWakeInkInFrame(Camera.main, writing.Strike.GetComponent<MeshRenderer>());
            Assert.That(home.AlarmClock.IsRinging, Is.False);
            Assert.That(GameSessionState.GameTimeOfDayMinutes, Is.GreaterThan(300d));
            inputFixture.Release(keyboard.eKey, queueEventOnly: true);
            yield return null;
            yield return null;
            Assert.That(home.Bed.WakeRecoveryProgress, Is.LessThan(1f));
            Assert.That(home.InteractionPrompt.GetDisplayedTextAt(Time.unscaledTime), Does.StartWith("E "));
            inputFixture.Press(pad.buttonSouth, queueEventOnly: true);
            yield return WaitUntil(() => writing.Scattering, "The first south-button press must start the rise.");
            Assert.That(LocalizationService.Get("interaction.stand_up"), Does.StartWith("A "));
            yield return new WaitForSeconds(.43f);
            CaptureNewGameFrame("wall-roaches");
            yield return new WaitForSeconds(.58f);
            CaptureNewGameFrame("wall-running");
            yield return WaitUntil(() => !home.Sleep.IsActive, "Fresh action must release the seated rig.");
            yield return WaitUntil(() => home.Sleep.WakeWriting == null, "The last insect never left the wall.");
            Assert.That(home.Player.Motor.InputEnabled, Is.True);
            Assert.That(BarMinigameModalLock.IsAnyLocked, Is.False);
            AssertFreshStoryAppearance(home, hero);
        }

        [UnityTest]
        public IEnumerator NewGame_CancelledIntroRestoresModalAndCameraWithoutCorruption()
        {
            Assert.That(GameSessionState.TryPrepareGameTimeAt(NewGameStartService.StoryStartMinuteOfDay), Is.True);
            GameSessionState.PrepareHomeArrival(HomeArrivalKind.NewGameSleep);
            yield return SceneManager.LoadSceneAsync(SceneIds.HomeInterior, LoadSceneMode.Single);
            HomeInteriorRoot home = null;
            yield return WaitForNewGameHome(value => home = value);
            Assert.That(home.Opening.IsNewGameProfile, Is.True);
            Assert.That(home.Opening.Phase, Is.EqualTo(HomeOpeningPhase.AwaitingWake));
            Assert.That(home.Opening.TryStand(), Is.False);
            var hero = home.Player.Visual as Player3DCharacterPresentation;
            Assert.That(hero, Is.Not.Null);
            using (GameTimeScaleRuntime.AcquirePause())
            {
                yield return null;
                home.Opening.Cancel();
                yield return null;
                Assert.That(home.Opening.Phase, Is.EqualTo(HomeOpeningPhase.Complete));
                Assert.That(home.Sleep.IsActive, Is.False);
                Assert.That(home.Sleep.IsNormalOpening, Is.False);
                Assert.That(home.AnimatedInteraction.IsActive, Is.False);
                Assert.That(home.Player.Motor.InputEnabled, Is.True);
                Assert.That(home.Player.Interactor.InputEnabled, Is.True);
                Assert.That(home.IntoxicationHud.Visible, Is.True);
                Assert.That(BarMinigameModalLock.IsAnyLocked, Is.False);
                Assert.That(GameSessionState.IsGameTimeRunning, Is.True,
                    "Cancellation leaves ordinary Home gameplay with its prepared 05:00 clock running.");
                Assert.That(GameSessionState.GameTimeOfDayMinutes, Is.EqualTo(300d));
                Assert.That(home.Opening.TryWake(), Is.False);
                Assert.That(home.Opening.TryStand(), Is.False);
                Assert.That(home.CameraFollow.FixedPoseActive, Is.False);
                Assert.That(home.CameraFollow.FollowFieldOfView, Is.EqualTo(62f));
                AssertFreshStoryAppearance(home, hero);
                AssertWorldPresentationEnabled(home.Player);
                AssertNoTransformationCue(home);
                CaptureNewGameFrame("cancel-restored");
            }
        }

        private void AimWithMouse(Mouse mouse, Transform village, Vector3 target, float fraction = 1f)
        {
            var view = Camera.main.transform;
            Vector3 current = village.InverseTransformDirection(view.forward);
            Vector3 wanted = village.InverseTransformDirection((target-view.position).normalized);
            float yaw = Mathf.DeltaAngle(Mathf.Atan2(current.x,current.z)*Mathf.Rad2Deg,
                Mathf.Atan2(wanted.x,wanted.z)*Mathf.Rad2Deg);
            float pitch = (Mathf.Asin(wanted.y)-Mathf.Asin(current.y))*Mathf.Rad2Deg;
            inputFixture.Set(mouse.delta,new Vector2(yaw,pitch)*(10f*fraction),queueEventOnly:true);
        }

        private IEnumerator LookInDream(Mouse mouse, Vector2 delta)
        {
            inputFixture.Set(mouse.delta,delta,queueEventOnly:true);
            yield return new WaitForSeconds(.52f);
        }

        private static void AssertEclipseAboveGable(OpeningNightmareStage dream)
        {
            var camera = Camera.main;
            Transform village = dream.DreamAlarm.transform.parent;
            var eye = village.InverseTransformPoint(camera.transform.position);
            Vector4 disc = OpeningNightmareStage.EclipseDisc(eye);
            Vector3 direction = disc;
            Assert.That(Vector3.Angle(direction,Vector3.up),Is.InRange(7,54));
            Assert.That(disc.w,Is.InRange(.10f,.21f));
            AssertInOpeningFrame(camera,village.TransformPoint(OpeningNightmareStage.EclipseCentre));
            Assert.That(OpeningNightmareStage.EclipseCentre.x,Is.EqualTo(0f),"The eclipse shares the gable's axis.");
            Assert.That(OpeningNightmareStage.EclipseCentre.z,Is.InRange(0f,3.62f),"The eclipse is vertically above the roof.");
        }

        private void Hold(KeyControl key, bool pressed)
        {
            inputFixture.Set(key, pressed ? 1f : 0f, queueEventOnly: true);
            InputSystem.Update();
        }

        private static IEnumerator WaitForNewGameHome(System.Action<HomeInteriorRoot> result)
        {
            HomeInteriorRoot home = null;
            float deadline = Time.realtimeSinceStartup + 60f;
            while (Time.realtimeSinceStartup < deadline)
            {
                home = Object.FindAnyObjectByType<HomeInteriorRoot>();
                if (home != null && home.IsInitialized && home.Opening != null && home.Sleep != null &&
                    home.Sleep.PlayingOpeningDream) break;
                yield return null;
            }
            Assert.That(home, Is.Not.Null);
            Assert.That(home.IsInitialized, Is.True);
            Assert.That(home.Opening, Is.Not.Null);
            Assert.That(home.Sleep.PlayingOpeningDream, Is.True, "The story did not initialize its cableway dream.");
            result(home);
        }

        private static void AssertFreshStoryAppearance(HomeInteriorRoot home, Player3DCharacterPresentation hero)
        {
            Assert.That(GameSessionState.GameDayNumber, Is.EqualTo(1));
            Assert.That(GameSessionState.HomeAppearanceDayNumber, Is.EqualTo(1));
            Assert.That(GameSessionState.HeroCorruptionLevel, Is.EqualTo(1));
            Assert.That(hero.CorruptionAppearance.AppliedLevel, Is.EqualTo(1));
            Assert.That(home.ApartmentDays.AppliedDayNumber, Is.EqualTo(1));
            Assert.That(home.ApartmentDays.BalconyBarrier.IsSealed, Is.False);
            Assert.That(home.ApartmentDays.BalconyBarrier.DoorCollider.enabled, Is.False);
            Assert.That(home.BalconyDoor.IsClosed, Is.True);
            Assert.That(home.BalconyDoor.Panels, Has.Length.EqualTo(4));
            foreach (BoxCollider panel in home.BalconyDoor.PanelColliders)
                Assert.That(home.Room.InverseTransformPoint(panel.bounds.max).x,
                    Is.LessThan(PlayerHomeBalconyGeometry.HomeFacadeX + .10f));
        }

        private static void AssertInOpeningFrame(Camera camera, Vector3 contact)
        {
            Vector3 point = camera.WorldToViewportPoint(contact);
            Assert.That(point.z, Is.GreaterThan(camera.nearClipPlane));
            Assert.That(point.x, Is.InRange(.04f,.96f));
            Assert.That(point.y, Is.InRange(.04f,.96f));
        }

        private static void AssertWakeInkInFrame(Camera camera, MeshRenderer ink)
        {
            const int width = 480, height = 270;
            var target = RenderTexture.GetTemporary(width, height, 24);
            var frame = new Texture2D(width, height, TextureFormat.RGB24, false);
            var previousTarget = camera.targetTexture;
            var previousActive = RenderTexture.active;
            Color32[] Read()
            {
                camera.Render();
                RenderTexture.active = target;
                frame.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                return frame.GetPixels32();
            }
            try
            {
                camera.targetTexture = target;
                ink.forceRenderingOff = true;
                var plain = Read();
                ink.forceRenderingOff = false;
                var lettered = Read();
                int lit = 0;
                for (int i = 0; i < plain.Length; ++i)
                    if (lettered[i].r > plain[i].r + 35 && lettered[i].g > plain[i].g + 35) ++lit;
                Assert.That(lit, Is.GreaterThan(600), "The camera must draw readable ink on the actual wall while waiting for E.");
            }
            finally
            {
                ink.forceRenderingOff = false;
                camera.targetTexture = previousTarget;
                RenderTexture.active = previousActive;
                RenderTexture.ReleaseTemporary(target);
                Object.DestroyImmediate(frame);
            }
        }

        private static void CaptureNewGameFrame(string name)
        {
            if (System.Environment.GetEnvironmentVariable("BAR_PROMENADE_CAPTURE_NEW_GAME") == "1")
                AreaCaptureFixture.CaptureCurrentCamera(Camera.main, "NewGame", name);
        }

        private static void AssertNoTransformationCue(HomeInteriorRoot home)
        {
            AudioClip cue = home.Audio.GetClip(RetroSfxId.HomeSleepStartle);
            if (cue == null) return;
            foreach (AudioSource voice in home.Audio.GetComponentsInChildren<AudioSource>(true))
                Assert.That(voice.clip == cue && voice.isPlaying, Is.False,
                    "An ordinary new-game wake must not play the corruption cue.");
        }

        [UnityTest]
        public IEnumerator
            HomeDebug_AfterWakePreviewsEverySelectedDayAndOffersCitySkip()
        {
            MainMenuRoot.RequestLegacyOpening();
            AsyncOperation load = SceneManager.LoadSceneAsync(
                SceneIds.MainMenu,
                LoadSceneMode.Single);
            Assert.That(load, Is.Not.Null);
            while (!load.isDone)
            {
                yield return null;
            }

            HomeInteriorRoot home = null;
            yield return WaitUntil(
                () =>
                {
                    home = Object.FindAnyObjectByType<
                        HomeInteriorRoot>();
                    return home != null &&
                           home.IsInitialized &&
                           home.Opening != null &&
                           home.DebugCityMapShortcut != null;
                },
                "The startup Home did not install its debug City shortcut.");

            yield return WaitUntil(
                () => home.Opening.Phase ==
                      HomeOpeningPhase.AwaitingWake,
                "The startup Home did not reach the Wake Up menu.");

            Assert.That(BarMinigameModalLock.IsAnyLocked, Is.True);
            Assert.That(GameSessionState.IsGameTimeRunning, Is.False);
            Assert.That(
                GameSessionState.DebugCityMapOnArrivalRequested,
                Is.False);

            yield return PressAndRelease(keyboard.f9Key);

            MinigameDebugWindow debugWindow = home.GetComponentInChildren<
                MinigameDebugWindow>();
            HomeApartmentDayController dayController = home.GetComponentInChildren<
                HomeApartmentDayController>();
            Assert.That(debugWindow, Is.Not.Null);
            Assert.That(dayController, Is.Not.Null);
            Assert.That(debugWindow.IsOpen, Is.False,
                "F9 must not interrupt the opening or start its clock.");
            Assert.That(home.DebugCityMapShortcut.KeyboardShortcutEnabled, Is.False);
            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(SceneIds.HomeInterior));
            Assert.That(GameSessionState.IsGameTimeRunning, Is.False);
            Assert.That(debugWindow.TrySetGameDayNumber(7), Is.False);
            Assert.That(home.Opening.TryWake(), Is.True);
            yield return WaitUntil(
                () => home.Opening.Phase == HomeOpeningPhase.Complete &&
                      !HomeApartmentDayController.IsHomeBusy(home),
                "The ordinary wake did not restore Home debug access.");

            yield return PressAndRelease(keyboard.f9Key);
            Assert.That(debugWindow.IsOpen, Is.True);
            Assert.That(dayController.AppliedDayNumber, Is.EqualTo(1));
            double clockBeforePreview = GameSessionState.GameTimeOfDayMinutes;
            int hungerBeforePreview = GameSessionState.HungerLevel;
            int fatigueBeforePreview = GameSessionState.FatigueLevel;
            Vector3 positionBeforePreview = home.Player.GameObject.transform.position;
            foreach (int previewDay in new[] { 7, 3, 1 })
            {
                Assert.That(debugWindow.TrySetHomeAppearance(previewDay), Is.True);
                Assert.That(GameSessionState.GameDayNumber, Is.EqualTo(1));
                Assert.That(dayController.AppliedDayNumber, Is.EqualTo(previewDay));
                Assert.That(GameSessionState.GameTimeOfDayMinutes,
                    Is.EqualTo(clockBeforePreview));
                Assert.That(GameSessionState.HungerLevel, Is.EqualTo(hungerBeforePreview));
                Assert.That(GameSessionState.FatigueLevel, Is.EqualTo(fatigueBeforePreview));
                Assert.That(home.Player.GameObject.transform.position,
                    Is.EqualTo(positionBeforePreview));
                Assert.That(debugWindow.IsOpen, Is.True);
            }

            Assert.That(debugWindow.TrySkipHomeToCityMap(), Is.True);
            Assert.That(debugWindow.IsOpen, Is.False);

            CityGameRoot city = null;
            yield return WaitUntil(
                () =>
                {
                    city = Object.FindAnyObjectByType<CityGameRoot>();
                    return SceneManager.GetActiveScene().name ==
                           SceneIds.City &&
                           city != null &&
                           city.IsInitialized &&
                           !SceneTransitionService.IsTransitioning &&
                           city.Map != null &&
                           city.Map.IsOpen;
                },
                "The Home debug button did not open the City debug map.",
                timeoutSeconds: 90f);

            Assert.That(city.Map.DebugTeleportEnabled, Is.True);
            Assert.That(
                GameSessionState.DebugCityMapOnArrivalRequested,
                Is.False,
                "The map-open request must be consumed exactly once.");
            Assert.That(GameSessionState.IsGameTimeRunning, Is.True);
            Assert.That(GameSessionState.GameHour, Is.EqualTo(6));
            Assert.That(
                GameSessionState.ReturnKind,
                Is.EqualTo(CityReturnKind.None));
            Assert.That(
                GameSessionState.CashBalance,
                Is.EqualTo(GameSessionState.DefaultCash));
            Assert.That(
                GameSessionState.HasInventoryItem(
                    InventoryItemId.ApartmentKeys),
                Is.True);
            Assert.That(
                GameSessionState.HasInventoryItem(
                    InventoryItemId.Lighter),
                Is.True);
            Assert.That(
                Object.FindAnyObjectByType<HomeInteriorRoot>(),
                Is.Null);

            Vector3 actual =
                city.Player.GameObject.transform.position;
            Vector3 expected =
                city.World.PlayerHome.ReturnPosition;
            Assert.That(
                Vector2.Distance(
                    new Vector2(actual.x, actual.z),
                    new Vector2(expected.x, expected.z)),
                Is.LessThan(0.05f));
        }

        [UnityTest]
        public IEnumerator
            DirectHomeLoad_RemainsNormalAndKeepsClockAsRoomDressing()
        {
            Assert.That(
                GameSessionState.TryStartGameTimeFromWake(),
                Is.True);
            GameSessionState.AdvanceGameTime((float)(360f / GameTimeState.GameMinutesPerRealSecond));
            Assert.That(GameSessionState.GameHour, Is.EqualTo(12));
            Assert.That(GameSessionState.GameMinute, Is.Zero);

            AsyncOperation load = SceneManager.LoadSceneAsync(
                SceneIds.HomeInterior,
                LoadSceneMode.Single);
            Assert.That(load, Is.Not.Null);
            while (!load.isDone)
            {
                yield return null;
            }

            HomeInteriorRoot home = null;
            yield return WaitUntil(
                () =>
                {
                    home = Object.FindAnyObjectByType<
                        HomeInteriorRoot>();
                    return home != null && home.IsInitialized;
                },
                "The normal Home interior did not initialize.");

            Assert.That(
                home.Arrival,
                Is.EqualTo(HomeArrivalKind.Normal));
            Assert.That(home.Opening, Is.Null);
            Assert.That(home.AlarmClock, Is.Not.Null);
            Assert.That(home.AlarmClock.IsInitialized, Is.True);
            Assert.That(home.AlarmClock.IsRinging, Is.False);
            Assert.That(
                home.AlarmClock.DisplayedTime,
                Is.EqualTo(
                    $"{GameSessionState.GameHour:00}:" +
                    $"{GameSessionState.GameMinute:00}"));
            Assert.That(
                home.AlarmClock.IsFollowingSessionTime,
                Is.True);
            Assert.That(
                home.AlarmClock.DisplayedHour,
                Is.EqualTo(GameSessionState.GameHour));
            Assert.That(
                home.AlarmClock.DisplayedMinute,
                Is.EqualTo(GameSessionState.GameMinute));
            Assert.That(home.AlarmClock.DisplayVisible, Is.True);
            Assert.That(
                Vector3.Distance(
                    home.AlarmClock.transform.position,
                    home.Room.TransformPoint(
                        home.AlarmClockPlan.ClockPosition)),
                Is.LessThan(0.0001f));
            Vector3 spawnOffset = home.Player.GameObject.transform.position - home.Layout.PlayerSpawn;
            Assert.That(Vector3.ProjectOnPlane(spawnOffset, Vector3.up).magnitude, Is.LessThan(.001f));
            Assert.That(Mathf.Abs(spawnOffset.y), Is.LessThanOrEqualTo(PlayerFactory.GroundedRootOffset));
            Assert.That(home.Player.Motor.InputEnabled, Is.True);
            Assert.That(
                home.Player.Interactor.InputEnabled,
                Is.True);
            Assert.That(
                home.AnimatedInteraction.Phase,
                Is.EqualTo(
                    PlayerAnimatedInteractionPhase.Idle));
        }

        [UnityTest]
        public IEnumerator
            ExternalSleepCancellation_FromMenuRestoresInputAndClockDressing()
        {
            MainMenuRoot.RequestLegacyOpening();
            AsyncOperation load = SceneManager.LoadSceneAsync(
                SceneIds.MainMenu,
                LoadSceneMode.Single);
            Assert.That(load, Is.Not.Null);
            while (!load.isDone)
            {
                yield return null;
            }

            HomeInteriorRoot home = null;
            yield return WaitUntil(
                () =>
                {
                    home = Object.FindAnyObjectByType<
                        HomeInteriorRoot>();
                    return home != null &&
                           home.IsInitialized &&
                           home.Opening != null;
                },
                "The opening did not initialize its clock hold.");

            Assert.That(
                home.Opening.Phase,
                Is.EqualTo(HomeOpeningPhase.ClockHold));
            Assert.That(
                home.AlarmClock.DisplayedTime,
                Is.EqualTo("05:59"));
            home.Opening.Timeline.Advance(
                HomeOpeningTimeline.LockedClockSeconds);
            yield return null;
            Assert.That(
                home.Opening.Phase,
                Is.EqualTo(HomeOpeningPhase.AwaitingWake));
            Assert.That(home.Opening.Timeline.MenuVisible, Is.True);
            Assert.That(
                home.AlarmClock.DisplayedTime,
                Is.EqualTo("05:59"));
            Assert.That(home.AlarmClock.IsRinging, Is.False);
            home.AlarmClock.SetDisplayVisible(false);
            Assert.That(home.AlarmClock.DisplayVisible, Is.False);

            Assert.That(
                home.AnimatedInteraction.CancelActiveInteraction(),
                Is.True);
            yield return null;

            Assert.That(
                home.Opening.Phase,
                Is.EqualTo(HomeOpeningPhase.Complete));
            Assert.That(home.Opening.enabled, Is.False);
            Assert.That(home.AlarmClock.IsRinging, Is.False);

            // Once the opening lets go, the clock FOLLOWS session time -
            // so pinning the literal "05:59" here was racing it, and lost
            // the moment the session ticked over to 06:00. What the
            // restored dressing actually promises is that the clock is
            // showing the session's own time, which is what this reads.
            // GameTimeRuntime runs at execution order -1000, so the minute
            // read here is exactly the one the clock synced to this frame.
            Assert.That(
                home.AlarmClock.IsFollowingSessionTime,
                Is.True,
                "A cancelled sleep must hand the clock back to the " +
                "session.");
            Assert.That(
                home.AlarmClock.DisplayedTime,
                Is.EqualTo(
                    $"{GameSessionState.GameHour:00}:" +
                    $"{GameSessionState.GameMinute:00}"));
            Assert.That(home.AlarmClock.DisplayVisible, Is.True);
            Assert.That(home.Player.Motor.InputEnabled, Is.True);
            Assert.That(
                home.Player.Interactor.InputEnabled,
                Is.True);
            Assert.That(home.IntoxicationHud.Visible, Is.True);
            Assert.That(
                home.AnimatedInteraction.Phase,
                Is.EqualTo(
                    PlayerAnimatedInteractionPhase.Idle));
            Assert.That(home.CameraFollow.FixedPoseActive, Is.False);
            Assert.That(home.FixedCamera.ActiveShot.IsInHoldArea(home.Player.GameObject.transform.position), Is.True,
                "Restoring the camera selects the gameplay shot for the current position.");

            home.Opening.enabled = true;
            yield return null;
            Assert.That(
                home.Opening.enabled,
                Is.False,
                "A completed opening must remain inert when re-enabled.");
            Assert.That(home.AlarmClock.IsRinging, Is.False);
            Assert.That(BarMinigameModalLock.IsAnyLocked, Is.False);
        }

        [UnityTest]
        public IEnumerator
            ExternalSleepCancellation_DuringWakeAlarmStopsRing()
        {
            MainMenuRoot.RequestLegacyOpening();
            AsyncOperation load = SceneManager.LoadSceneAsync(
                SceneIds.MainMenu,
                LoadSceneMode.Single);
            Assert.That(load, Is.Not.Null);
            while (!load.isDone)
            {
                yield return null;
            }

            HomeInteriorRoot home = null;
            yield return WaitUntil(
                () =>
                {
                    home = Object.FindAnyObjectByType<
                        HomeInteriorRoot>();
                    return home != null &&
                           home.IsInitialized &&
                           home.Opening != null;
                },
                "The opening did not initialize its alarm hold.");

            home.Opening.Timeline.Advance(
                HomeOpeningTimeline.LockedClockSeconds);
            yield return null;
            Assert.That(
                home.Opening.Phase,
                Is.EqualTo(HomeOpeningPhase.AwaitingWake));
            Assert.That(home.AlarmClock.IsRinging, Is.False);

            Vector3 clockCameraPosition =
                home.CameraFollow.FixedBasePosition;
            Assert.That(home.Opening.TryWake(), Is.True);
            Assert.That(
                home.Opening.Phase,
                Is.EqualTo(HomeOpeningPhase.AlarmRinging));
            Assert.That(home.AlarmClock.IsRinging, Is.True);
            Assert.That(
                home.AlarmClock.DisplayedTime,
                Is.EqualTo("06:00"));
            Assert.That(
                home.AlarmClock.IsFollowingSessionTime,
                Is.True);
            GameSessionState.AdvanceGameTime((float)(1f / GameTimeState.GameMinutesPerRealSecond));
            yield return null;
            Assert.That(
                home.AlarmClock.DisplayedTime,
                Is.EqualTo("06:01"));
            Assert.That(
                home.AnimatedInteraction.Phase,
                Is.EqualTo(
                    PlayerAnimatedInteractionPhase.Looping));
            Assert.That(
                Vector3.Distance(home.CameraFollow.FixedBasePosition, clockCameraPosition),
                Is.LessThan(.1f), "Ringing must continue the operator's movement.");
            Assert.That(home.Opening.IsCameraTransitioning, Is.False);

            home.AlarmClock.SetDisplayVisible(false);
            Assert.That(
                home.AnimatedInteraction.CancelActiveInteraction(),
                Is.True);
            yield return null;

            Assert.That(
                home.Opening.Phase,
                Is.EqualTo(HomeOpeningPhase.Complete));
            Assert.That(home.Opening.enabled, Is.False);
            Assert.That(home.AlarmClock.IsRinging, Is.False);
            Assert.That(
                home.AlarmClock.DisplayedTime,
                Is.EqualTo("06:01"));
            Assert.That(GameSessionState.IsGameTimeRunning, Is.True);
            Assert.That(
                home.AlarmClock.IsFollowingSessionTime,
                Is.True);
            Assert.That(home.AlarmClock.DisplayVisible, Is.True);
            Assert.That(home.Player.Motor.InputEnabled, Is.True);
            Assert.That(
                home.Player.Interactor.InputEnabled,
                Is.True);
            Assert.That(home.IntoxicationHud.Visible, Is.True);
            Assert.That(
                home.AnimatedInteraction.Phase,
                Is.EqualTo(
                    PlayerAnimatedInteractionPhase.Idle));
            Assert.That(BarMinigameModalLock.IsAnyLocked, Is.False);
        }

        private IEnumerator PressAndRelease(ButtonControl button)
        {
            inputFixture.Press(button, queueEventOnly: true);
            yield return null;
            inputFixture.Release(button, queueEventOnly: true);
            yield return null;
        }

        private static void AssertWorldPresentationEnabled(
            PlayerRuntime player)
        {
            // Session equipment rides `Visual.Renderers` (the scarf, since
            // 4ff4f116) but draws only while it is worn: its visibility
            // answers to the inventory, not to the wake. The world
            // contract here is the hero's own body.
            PlayerScarfController scarf =
                player.GameObject.GetComponent<PlayerScarfController>();
            Player3DCharacterPresentation hero = player.Visual as Player3DCharacterPresentation;
            PlayerWardrobe wardrobe = hero != null && hero.Registry != null
                ? hero.Registry.GetComponent<PlayerWardrobe>() : null;
            IReadOnlyList<Renderer> equipment =
                scarf != null && scarf.Presentation != null
                    ? scarf.Presentation.Renderers
                    : System.Array.Empty<Renderer>();
            Assert.That(player.Visual.Renderers, Is.Not.Empty);
            int bodyRendererCount = 0;
            for (int index = 0;
                 index < player.Visual.Renderers.Count;
                 index++)
            {
                Renderer renderer = player.Visual.Renderers[index];
                if (IsEquipmentRenderer(equipment, renderer))
                {
                    Assert.That(
                        renderer.enabled || !scarf.Presentation.IsEquipped,
                        Is.True,
                        $"Worn equipment renderer {index} was hidden.");
                    continue;
                }

                // Covered anatomy is intentionally hidden by the worn outfit:
                // e.g. GEO_Foot.L/R belong under hero_boots. This is the same
                // logical contract ConfigureWorldRenderers applies, independent
                // of any temporary presentation visibility lease.
                bool expected = wardrobe == null || !wardrobe.IsConfigured || wardrobe.IsRendererWorn(renderer);
                if (expected) bodyRendererCount++;
                Assert.That(
                    renderer.enabled,
                    Is.EqualTo(expected),
                    $"World player renderer '{renderer.name}' disagrees with the worn outfit.");
            }

            Assert.That(
                bodyRendererCount,
                Is.GreaterThan(0),
                "The hero's body must have renderers of its own.");
            Assert.That(player.ContactShadow.enabled, Is.True);
            Assert.That(
                player.PresentationVisibility.IsHidden,
                Is.False);
        }

        private static bool IsEquipmentRenderer(
            IReadOnlyList<Renderer> equipment,
            Renderer renderer)
        {
            for (int index = 0; index < equipment.Count; index++)
            {
                if (ReferenceEquals(equipment[index], renderer))
                {
                    return true;
                }
            }

            return false;
        }

        private static IEnumerator WaitUntil(
            System.Func<bool> predicate,
            string failureMessage,
            float timeoutSeconds = TimeoutSeconds)
        {
            float deadline =
                Time.realtimeSinceStartup + timeoutSeconds;
            while (!predicate() &&
                   Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }

            Assert.That(predicate(), Is.True, failureMessage);
        }
    }

    // Observe the rendered pose immediately after the sleep director and before the next
    // calendar Update, even when the editor schedules multiple fixed ticks in a frame.
    [DefaultExecutionOrder(360)]
    public sealed class OpeningWakeFrameProbe : MonoBehaviour
    {
        internal HomeInteriorRoot Home;
        internal Player3DCharacterPresentation Hero;
        internal bool LandedAsleepWithAlarm, ClockOrEyesChangedEarly, SawFirstOpenFrame;
        internal double StartMinute;
        internal Vector3 EyeInFrame;
        internal PlayerFacialExpression FirstExpression;

        internal readonly bool RecordFall = System.Environment.GetEnvironmentVariable("BAR_PROMENADE_CAPTURE_OPENING_FLIGHT") == "1";
        // Interpolate metre crossings between rendered positions so a slow frame or
        // a change in the test runner's time scale cannot bias the speed comparison.
        private readonly float[] fallCrossings = new float[454];
        private float lastDepth, fallSeconds;
        internal float SpeedBetween(int from, int to)
        {
            Assert.That(fallCrossings[to], Is.GreaterThan(fallCrossings[from]));
            return (to-from)/(fallCrossings[to]-fallCrossings[from]);
        }

        internal bool SawFirstLook, SawReturnLook;
        internal float GuardTravel, LookAngle, ReleasedWristDistance = float.PositiveInfinity;
        private Vector3 restingWrist, restingWristWorld;
        private Quaternion firstLook;

        private int frameIndex;
        private void LateUpdate()
        {
            var dream = Home.Sleep.OpeningDream;
            if (dream != null && dream.FallDistance > lastDepth)
            {
                float depth = dream.FallDistance;
                int lastMark = Mathf.Min(Mathf.FloorToInt(depth), fallCrossings.Length-1);
                for (int mark = Mathf.FloorToInt(lastDepth)+1; mark <= lastMark; mark++)
                    fallCrossings[mark] = fallSeconds + Time.deltaTime*(mark-lastDepth)/(depth-lastDepth);
                fallSeconds += Time.deltaTime;
                lastDepth = depth;
            }
            if (RecordFall && !GameTimeScaleRuntime.IsPaused &&
                (dream?.Phase >= OpeningDreamPhase.Fall || Home.Sleep.Phase == HomeSleepPhase.OpeningContact ||
                GameSessionState.IsGameTimeRunning))
                AreaCaptureFixture.CaptureCurrentCamera(Camera.main,"NewGame/Flight",$"{frameIndex++:D4}",960,540);
            if (!GameSessionState.IsGameTimeRunning)
            {
                ClockOrEyesChangedEarly |= GameSessionState.GameTimeOfDayMinutes != 300d ||
                    Hero.CurrentFacialExpression != PlayerFacialExpression.ClosedBlink ||
                    Home.AlarmClock.DisplayedTime != "05:00";
                LandedAsleepWithAlarm |= Home.Sleep.Phase == HomeSleepPhase.OpeningContact &&
                    Home.Sleep.OpeningDream == null && Home.AlarmClock.IsRinging;
                return;
            }
            if (SawFirstOpenFrame)
            {
                // The interaction samples the base clip in Update; the protective
                // hand and searching head are the rig's final LateUpdate pose.
                if (Home.Sleep.Phase == HomeSleepPhase.OpeningAftershock)
                {
                    var anchors = Hero.Registry.Anchors;
                    float t = Home.Sleep.PhaseElapsedSeconds;
                    if (!SawFirstLook && t >= 1.95f)
                    {
                        GuardTravel = Vector3.Distance(anchors.Chest.TransformPoint(restingWrist), anchors.LeftGrip.position);
                        firstLook = anchors.Head.rotation;
                        SawFirstLook = true;
                    }
                    if (!SawReturnLook && t >= 4.35f)
                    {
                        LookAngle = Quaternion.Angle(firstLook, anchors.Head.rotation);
                        SawReturnLook = true;
                    }
                    if (t >= 7f) ReleasedWristDistance = Vector3.Distance(restingWristWorld, anchors.LeftGrip.position);
                }
                if (Home.Sleep.WaitingForStandUp) enabled = false;
                return;
            }
            EyeInFrame = Camera.main.WorldToViewportPoint(Hero.Registry.Anchors.Head.position);
            StartMinute = GameSessionState.GameTimeOfDayMinutes;
            FirstExpression = Hero.CurrentFacialExpression;
            restingWristWorld = Hero.Registry.Anchors.LeftGrip.position;
            restingWrist = Hero.Registry.Anchors.Chest.InverseTransformPoint(restingWristWorld);
            SawFirstOpenFrame = true;
        }
    }
}
