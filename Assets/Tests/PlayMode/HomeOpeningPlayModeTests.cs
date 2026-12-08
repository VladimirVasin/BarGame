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
            inputFixture = null;
            yield return null;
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
                string loadingCapture = CaptureNewGameLoadingFrame("loading-start");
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
                        readyCapture = CaptureNewGameLoadingFrame("loading-ready");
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

        private static string CaptureNewGameLoadingFrame(string name)
        {
            string folder = System.Environment.GetEnvironmentVariable("BARGAME_CAPTURE_NEW_GAME_LOADING_DIR");
            if (string.IsNullOrEmpty(folder)) return null;
            Assert.That(Application.isBatchMode, Is.False,
                "IMGUI loading captures need a graphics-enabled Editor with visible Game View.");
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
            Assert.That(b.GetComponentsInChildren<VillageResidentPresentation>(), Has.Length.EqualTo(3));
            float branchSum = a.localPosition.z + b.localPosition.z;
            Transform wheel = a.parent.Find("Station bullwheel");
            Assert.That(wheel, Is.Not.Null);
            Assert.That(a.parent.GetComponentsInChildren<Transform>().Count(t => t.name.StartsWith("Guide roller")),Is.EqualTo(6));
            Quaternion startWheel = wheel.localRotation;
            float maxWheelTurn = 0f;
            float contact = float.PositiveInfinity, miss = 0f, visible = 0f;
            var frameView = Camera.main;
            HomeBedSceneCapture recording = null;
            Time.captureDeltaTime = 1f/24;
            if (System.Environment.GetEnvironmentVariable("BAR_PROMENADE_CAPTURE_CABIN") == "1")
            {
                recording = home.gameObject.AddComponent<HomeBedSceneCapture>();
                recording.Initialize(home,"cabin-party",fullRate:true);
            }
            try
            {
                for (int frame=0;frame<450 && dream.Phase == OpeningDreamPhase.Cabin;frame++)
                {
                    yield return null;
                    Assert.That(a.localPosition.z+b.localPosition.z, Is.EqualTo(branchSum).Within(.003f));
                    maxWheelTurn = Mathf.Max(maxWheelTurn,Quaternion.Angle(startWheel,wheel.localRotation));
                    if (frame%4 == 0)
                    {
                        foreach (var car in new[] { a,b })
                        {
                            Collider[] nearby = Physics.OverlapBox(car.TransformPoint(Vector3.up*1.59f),
                                new Vector3(1.02f,1.75f,1.14f),car.rotation,1<<car.gameObject.layer);
                            Assert.That(nearby.Any(c => c.name.StartsWith("Fence_")),Is.False,
                                $"Cabin intersects the fence at {car.localPosition}.");
                        }
                    }
                    Vector3 p = frameView.WorldToViewportPoint(party.FaceCentre);
                    if (party.Pouring && p.z>0 && p.x>.08f && p.x<.92f && p.y>.1f && p.y<.9f)
                    {
                        visible += Time.deltaTime;
                        contact = Mathf.Min(contact,party.KissDistance);
                        miss = Mathf.Max(miss,party.MissDistance);
                    }
                }
            }
            finally { if (recording) recording.Complete(); }
            TestContext.Out.WriteLine($"Visible pour {visible:F2}s, closest lips {contact:F3}m, glass miss {miss:F3}m");
            Assert.That(dream.Phase,Is.EqualTo(OpeningDreamPhase.Street));
            Assert.That(maxWheelTurn,Is.GreaterThan(165f));
            Assert.That(visible,Is.InRange(.5f,3.7f));
            Assert.That(contact,Is.LessThan(.09f));
            Assert.That(miss,Is.GreaterThan(.065f));
            Assert.That(party.Music.isPlaying,Is.False);
            Assert.That(home.AlarmClock.DisplayedTime,Is.EqualTo("05:00"));
            Assert.That(GameSessionState.IsGameTimeRunning,Is.False);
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
            Assert.That(menu.ConfirmSelection(), Is.True);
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
            CaptureNewGameFrame("cabin");
            Time.timeScale = 3;
            yield return new WaitForSeconds(4.5f);
            CaptureNewGameFrame("passing-cabin");
            yield return WaitUntil(() => dream.Phase == OpeningDreamPhase.Street, "Cabin did not reach its dock.");
            GameCursor.SetApplicationFocused(true); // Graphics-enabled batchmode has no focused Game View.
            keyboard.MakeCurrent();
            Time.timeScale = 1;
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
                yield return null;
                Assert.That(dream.StreetDistance, Is.EqualTo(held));
                Assert.That(field.Particles.time,Is.EqualTo(heldSnow));
            }
            CaptureNewGameFrame("street");
            yield return LookInDream(mouse,new Vector2(0,260));
            CaptureNewGameFrame("sky-workshop");
            yield return LookInDream(mouse,new Vector2(0,-260));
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
            yield return LookInDream(mouse,new Vector2(0,300));
            CaptureNewGameFrame("sky-last-houses");
            yield return LookInDream(mouse,new Vector2(0,-300));
            Hold(keyboard.sKey, true);
            yield return WaitUntil(() => dream.StreetDistance < 67, "Did not retreat beyond the audible area.");
            Hold(keyboard.sKey, false);
            yield return null;
            Assert.That(dream.DreamAlarm.volume, Is.Zero);
            yield return AreaCaptureFixture.CaptureOpeningSound(dream.DreamAlarm,"retreat",false);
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
            yield return AreaCaptureFixture.CaptureOpeningSound(dream.DreamAlarm,"door",true);
            AssertInOpeningFrame(Camera.main, dream.DoorHandle);
            CaptureNewGameFrame("door");
            inputFixture.Press(keyboard.eKey, queueEventOnly: true);
            yield return new WaitForSeconds(1.42f);
            Assert.That(Vector3.Distance(dream.DreamGrip,dream.DoorHandle),Is.LessThan(.045f));
            yield return new WaitForSeconds(1.48f);
            CaptureNewGameFrame("threshold");
            yield return WaitUntil(() => dream.Phase == OpeningDreamPhase.Fall, "Door did not lead into the fall.");
            Assert.That(snow.gameObject.activeInHierarchy, Is.False);
            Assert.That(dream.DreamBodyVisible,Is.False,"The dream body must disappear on the first fall frame.");
            var shaftSet = dream.DreamAlarm.transform.parent;
            int bedroomLayer = 1 << home.Room.Find("Home Back Wall").gameObject.layer;
            Assert.That(shaftSet.GetComponentsInChildren<Camera>(true),Is.Empty,
                "The shaft must never project a separate view of the apartment.");
            Assert.That(Camera.main.cullingMask & bedroomLayer,Is.Zero);
            Time.timeScale = 1;
            Time.captureDeltaTime = wakeFrame.RecordFall ? 1f/24f : 1f/60f;
            inputFixture.Set(mouse.delta,new Vector2(0,880),queueEventOnly:true);
            yield return WaitUntil(() => dream.FallDistance >= 1.25f, "The door did not drop away.");
            CaptureNewGameFrame("closing-skylight");
            inputFixture.Set(mouse.delta,new Vector2(0,-880),queueEventOnly:true);
            yield return WaitUntil(() => dream.FallDistance >= 23, "Corridor did not fall away.");
            CaptureNewGameFrame("shaft");
            yield return WaitUntil(() => dream.FallDistance >= 41.8f, "Missing side corridor.");
            CaptureNewGameFrame("side-corridor");
            if (!wakeFrame.RecordFall) Time.timeScale = 3;
            yield return WaitUntil(() => dream.FallDistance >= 125, "Missing empty lift.");
            CaptureNewGameFrame("empty-cage");
            yield return WaitUntil(() => dream.FallDistance >= 163f, "Missing folded passenger.");
            AssertInOpeningFrame(Camera.main, dream.FoldedHead);
            CaptureNewGameFrame("folded");
            yield return WaitUntil(() => dream.FallDistance >= 219, "Missing companion cage.");
            AssertInOpeningFrame(Camera.main, dream.CompanionHead);
            CaptureNewGameFrame("companion");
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
            yield return WaitUntil(() => dream.FallDistance >= 276, "The gate never opened.");
            CaptureNewGameFrame("gate");
            yield return WaitUntil(() => dream.FallDistance >= 383f, "Missing open inspection cage.");
            Assert.That(Camera.main.cullingMask & bedroomLayer,Is.Zero,
                "The apartment must stay out of the corridor shot through the last inspection cage.");
            Assert.That(dream.DreamBodyVisible,Is.False);
            Assert.That(dream.ImpactSpring.isPlaying,Is.False);
            CaptureNewGameFrame("inspection");
            yield return WaitUntil(() => dream.FallDistance >= 411f, "Missing sleeping body.");
            Assert.That(GameSessionState.GameTimeOfDayMinutes, Is.EqualTo(300d));
            Time.timeScale = 1;
            float beforeImpact = dream.FallDistance, beforeImpactTime = Time.time;
            CaptureNewGameFrame("sleeper");
            yield return WaitUntil(() => dream.FallDistance >= 432f,"The camera did not take the bedside shot.");
            Assert.That(Camera.main.cullingMask & bedroomLayer,Is.Not.Zero);
            float incomingSpeed = (dream.FallDistance-beforeImpact)/(Time.time-beforeImpactTime);
            Assert.That(dream.DreamBodyVisible,Is.True);
            Assert.That(dream.ImpactSpring.isPlaying,Is.False);
            Assert.That(leftSleeve.shadowCastingMode,Is.Not.EqualTo(ShadowCastingMode.ShadowsOnly));
            Assert.That(rightSleeve.shadowCastingMode,Is.Not.EqualTo(ShadowCastingMode.ShadowsOnly));
            AssertInOpeningFrame(Camera.main,dream.DreamPelvis);
            AssertInOpeningFrame(Camera.main,hero.Registry.Anchors.Head.position);
            CaptureNewGameFrame("bedside");
            yield return WaitUntil(() => dream.ImpactSpring.isPlaying,"Missing pre-impact sound.");
            Assert.That(dream.DistanceToBed,Is.InRange(2f,4.5f));
            yield return AreaCaptureFixture.CaptureOpeningSound(dream.ImpactSpring,"pre-impact",true,.03f,.28f);
            yield return WaitUntil(() => dream.DistanceToBed <= 2f,"Double stopped above the sleeper.");
            float slowDistance = dream.FallDistance, slowTime = Time.time;
            yield return WaitUntil(() => dream.DistanceToBed <= .6f,"Missing final approach.");
            float impactSpeed = (dream.FallDistance-slowDistance)/(Time.time-slowTime);
            Assert.That(impactSpeed, Is.EqualTo(.48f).Within(.04f));
            Assert.That(impactSpeed, Is.LessThan(incomingSpeed * .12f));
            Assert.That(dream.ImpactSpring.isPlaying, Is.True, "The stretched spring must carry to contact.");
            yield return WaitUntil(() => dream.Phase == OpeningDreamPhase.Contact, "Did not land on sleeper.");
            Assert.That(dream.Phase, Is.EqualTo(OpeningDreamPhase.Contact));
            float earlyFlight = wakeFrame.SpeedBetween(20,30);
            float middleFlight = wakeFrame.SpeedBetween(180,200);
            float lateFlight = wakeFrame.SpeedBetween(315,345);
            Assert.That(earlyFlight, Is.GreaterThan(15f));
            Assert.That(middleFlight, Is.GreaterThan(earlyFlight*1.8f));
            Assert.That(lateFlight, Is.GreaterThan(middleFlight+7f));
            // The same three metres of authored framing must last the same
            // time at the top, in the faster lower shaft and beside the bed.
            foreach (int from in new[] { 40, 123, 162, 272, 383, 430 })
                Assert.That(wakeFrame.SpeedBetween(from, from + 3), Is.EqualTo(2.5f).Within(.08f),
                    $"Focus at {from} metres was shortened by free-fall acceleration.");
            Assert.That(wakeFrame.SpeedBetween(225,255), Is.EqualTo(9f).Within(.1f), "Companion");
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
            float eyesOpened = Time.time;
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
            yield return WaitUntil(() => home.Sleep.Phase == HomeSleepPhase.Recovering,
                "The hero did not reach the supported seat.", 55f);
            CaptureNewGameFrame("recovering");
            yield return WaitUntil(() => home.Sleep.WaitingForStandUp, "Wake did not settle on the bed.", 75f);
            Assert.That(Time.time - eyesOpened, Is.GreaterThan(27f));
            CaptureNewGameFrame("awake");
            Assert.That(home.AlarmClock.IsRinging, Is.False);
            Assert.That(GameSessionState.GameTimeOfDayMinutes, Is.GreaterThan(300d));
            inputFixture.Release(keyboard.eKey, queueEventOnly: true);
            yield return null;
            yield return null;
            inputFixture.Press(keyboard.eKey, queueEventOnly: true);
            yield return WaitUntil(() => !home.Sleep.IsActive, "Fresh E must release the seated rig.");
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
                Assert.That(Vector3.Distance(home.CameraFollow.FixedBasePosition,
                    home.FixedCamera.ActiveShot.Position), Is.LessThan(.01f));
                AssertFreshStoryAppearance(home, hero);
                AssertWorldPresentationEnabled(home.Player);
                AssertNoTransformationCue(home);
                CaptureNewGameFrame("cancel-restored");
            }
        }

        private IEnumerator LookInDream(Mouse mouse, Vector2 delta)
        {
            inputFixture.Set(mouse.delta,delta,queueEventOnly:true);
            yield return new WaitForSeconds(.52f);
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
            Assert.That(home.BalconyDoor.IsOpen, Is.True);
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
                Assert.That(debugWindow.TrySetGameDayNumber(previewDay), Is.True);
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
            Assert.That(home.CameraFollow.FixedPoseActive, Is.True);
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
                home.CameraFollow.FixedBasePosition,
                Is.EqualTo(clockCameraPosition));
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
