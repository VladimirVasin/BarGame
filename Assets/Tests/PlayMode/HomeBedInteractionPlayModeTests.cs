using System.Collections;
using System.Reflection;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;
using UnityEngine.SceneManagement;

namespace BarPromenade.Tests.PlayMode
{
    public sealed class HomeBedInteractionPlayModeTests
    {
        private const float TimeoutSeconds = 15f;
        private const float FastTimeScale = 20f;
        private static readonly bool CaptureSilentSleep =
            System.Environment.GetEnvironmentVariable("BP_CAPTURE_SILENT_SLEEP") == "1";
        private static float ReviewTimeScale => AreaCaptureFixture.CaptureHomeBedEnabled ? 1f : FastTimeScale;
        private const float GuidedMoveSpeed = 2.6f;
        private const float GuidedStartOffset = 0.22f;

        private InputTestFixture inputFixture;
        private Keyboard keyboard;
        private HomeInteriorRoot home;
        private float previousTimeScale;
        private Mesh bodyProbeMesh;
        private readonly List<Vector3> bodyProbeVertices =
            new List<Vector3>();
        private readonly HashSet<Renderer> bodyProbeRenderers =
            new HashSet<Renderer>();
        private readonly Dictionary<Renderer, bool> rendererBaseline =
            new Dictionary<Renderer, bool>();

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            SetSceneTransitionStateForTest(false);
            previousTimeScale = Time.timeScale;
            Time.timeScale = 1f;
            inputFixture = new InputTestFixture();
            inputFixture.Setup();
            keyboard = InputSystem.AddDevice<Keyboard>();
            GameSessionState.EnterHome();
            GameSessionState.ResetDrinkingState();
            GameSessionState.TrySetDebugHeroCorruptionLevel(1);
            GameSessionState.ResetEconomyState();
            GameSessionState.TrySetDebugGameDay(1);
            GameSessionState.TrySetDebugHomeAppearance(1);
            GameSessionState.UpdateFatigue(
                GameSessionState.DefaultFatigue);
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            AreaCaptureFixture.CompleteHomeBedScene();
            AreaCaptureFixture.CompleteHomeBedMotion("BedEnter");
            AreaCaptureFixture.CompleteHomeBedMotion("BedExit");
            SetSceneTransitionStateForTest(false);
            Time.timeScale = previousTimeScale;
            Scene homeScene =
                SceneManager.GetSceneByName(
                    SceneIds.HomeInterior);
            if (homeScene.IsValid() && homeScene.isLoaded)
            {
                Scene cleanupScene =
                    SceneManager.CreateScene(
                        "Home Bed Interaction Test Cleanup");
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

            if (keyboard != null && keyboard.added)
            {
                InputSystem.RemoveDevice(keyboard);
            }

            inputFixture?.TearDown();
            inputFixture = null;
            if (bodyProbeMesh != null)
            {
                Object.DestroyImmediate(bodyProbeMesh);
                bodyProbeMesh = null;
            }
            GameSessionState.ResetDrinkingState();
            GameSessionState.TrySetDebugHeroCorruptionLevel(1);
            GameSessionState.ResetEconomyState();
            GameSessionState.TrySetDebugGameDay(1);
            GameSessionState.TrySetDebugHomeAppearance(1);
            GameSessionState.UpdateFatigue(
                GameSessionState.DefaultFatigue);
            yield return null;
        }

        [UnityTest]
        public IEnumerator MidnightAndReentry_KeepManualApartmentPreset()
        {
            GameSessionState.BeginNewGame();
            GameSessionState.PrepareHomeArrival(HomeArrivalKind.Normal);
            Assert.That(GameSessionState.TryStartGameTimeAt(23 * 60), Is.True);
            Assert.That(GameSessionState.TrySetDebugGameDay(6), Is.True);
            yield return LoadHome();
            var dressing = home.Room.GetComponent<HomeApartmentDressing>();
            CheckAppearance(1);
            Assert.That(home.DebugWindow.TrySetHomeAppearance(6), Is.False);
            Assert.That(home.DebugWindow.Open(), Is.True);
            Assert.That(home.DebugWindow.TrySetHomeAppearance(6), Is.True);
            Assert.That(home.DebugWindow.Close(), Is.True);

            GameSessionState.AdvanceGameTime((float)(61d / GameTimeState.GameMinutesPerRealSecond));
            yield return null;
            yield return null;
            Assert.That(GameSessionState.GameDayNumber, Is.EqualTo(7));
            Assert.That(home.ApartmentDays.PendingDayNumber, Is.EqualTo(6));
            CheckAppearance(6);
            Assert.That(home.AlarmClock.DisplayedHour, Is.EqualTo(0));
            Assert.That(home.DebugWindow.Open(), Is.True);
            Assert.That(home.DebugWindow.Close(), Is.True);
            yield return null;
            CheckAppearance(6);

            // A cached Home resumes under the door transition, with no new Awake.
            ((IResidentArrival)home).Resume();
            CheckAppearance(6);
            Assert.That(home.DebugWindow.Open(), Is.True);
            Assert.That(home.DebugWindow.TrySetGameDayNumber(1), Is.True);
            CheckAppearance(6);
            Assert.That(home.DebugWindow.TrySetHomeAppearance(7), Is.True);
            Assert.That(home.DebugWindow.Close(), Is.True);
            CheckAppearance(7);
            GameSessionState.AdvanceGameTime(GameTimeState.RealSecondsPerGameDay);
            yield return null;
            CheckAppearance(7);
            Assert.That(home.DebugWindow.Open(), Is.True);
            Assert.That(home.DebugWindow.TrySetHomeAppearance(2), Is.True);
            Assert.That(home.DebugWindow.Close(), Is.True);
            CheckAppearance(2);

            void CheckAppearance(int day)
            {
                Assert.That(home.ApartmentDays.AppliedDayNumber, Is.EqualTo(day));
                Assert.That(dressing.AppliedDayNumber, Is.EqualTo(day));
                Assert.That(home.ApartmentDays.BalconyBarrier.IsSealed, Is.EqualTo(day == 7));
                Assert.That(home.AlarmClock.IsSurrealDisplayActive, Is.EqualTo(day == 7));
            }
        }

        [UnityTest]
        [PrebuildSetup(typeof(HeroAppearanceAssetsSetup))]
        public IEnumerator
            SleepMvp_AutomaticCutAndCleanup()
        {
            var timing = new PlayerAnimatedInteractionExitTiming(.3f, .35f, 4.2f);
            var timingDefinition = new PlayerAnimatedInteractionDefinition(
                "BedEnter", "BedSleepLoop", "BedExit", exitFrameCount: 72,
                exitFramesPerSecond: 12f);
            var timingTimeline = new PlayerAnimatedInteractionTimeline(timingDefinition);
            Assert.That(timingTimeline.BeginLooping(), Is.True);
            Assert.That(timingTimeline.RequestExitWithTiming(timing), Is.True);
            timingTimeline.Advance(.35f);
            Assert.That(timingTimeline.ClipProgress, Is.EqualTo(.3f).Within(.0001f));
            Assert.That(timingTimeline.PhaseProgress,
                Is.EqualTo(.35f / 4.55f).Within(.0001f));
            timingTimeline.Advance(2.1f);
            Assert.That(timingTimeline.ClipProgress, Is.EqualTo(.65f).Within(.0001f));
            timingTimeline.Advance(10f);
            Assert.That(timingTimeline.Phase, Is.EqualTo(PlayerAnimatedInteractionPhase.Exiting));
            Assert.That(timingTimeline.ClipProgress, Is.EqualTo(1f));
            timingTimeline.Advance(.01f);
            Assert.That(timingTimeline.Phase, Is.EqualTo(PlayerAnimatedInteractionPhase.Idle));

            var waitingTiming = new PlayerAnimatedInteractionExitTiming(.3f, .35f, 4.2f,
                .87f, 3f, 2.8f, waitForHoldRelease: true);
            Assert.That(timingTimeline.BeginLooping(), Is.True);
            Assert.That(timingTimeline.RequestExitWithTiming(waitingTiming), Is.True);
            timingTimeline.Advance(50f);
            Assert.That(timingTimeline.ReleaseExitHold(), Is.False, "The minimum recovery cannot be skipped.");
            timingTimeline.Advance(3f);
            timingTimeline.Advance(50f);
            Assert.That(timingTimeline.IsExitHoldActive, Is.True);
            Assert.That(timingTimeline.ClipProgress, Is.EqualTo(.87f).Within(.0001f));
            Assert.That(timingTimeline.ExitHoldProgress, Is.EqualTo(1f));
            Assert.That(timingTimeline.ReleaseExitHold(), Is.True);
            Assert.That(timingTimeline.ReleaseExitHold(), Is.False);
            Assert.That(timingTimeline.ClipProgress, Is.EqualTo(.87f).Within(.0001f));
            timingTimeline.Advance(1.4f);
            Assert.That(timingTimeline.ClipProgress, Is.EqualTo(.935f).Within(.0001f),
                "An indefinite wait must not consume or accelerate the later standing action.");
            timingTimeline.Advance(10f);
            timingTimeline.Advance(.01f);
            Assert.That(timingTimeline.Phase, Is.EqualTo(PlayerAnimatedInteractionPhase.Idle));
            var heldTiming = new PlayerAnimatedInteractionExitTiming(.3f, .35f, 4.2f, .87f, 3f, 2.8f);
            Assert.That(timingTimeline.BeginLooping(), Is.True);
            Assert.That(timingTimeline.RequestExitWithTiming(heldTiming), Is.True);
            timingTimeline.Advance(50f);
            Assert.That(timingTimeline.IsExitHoldActive, Is.True,
                "A hitch must expose the seated landmark before counting its hold.");
            Assert.That(timingTimeline.ClipProgress, Is.EqualTo(.87f).Within(.0001f));
            Assert.That(timingTimeline.ExitHoldProgress, Is.Zero.Within(.0001f));
            timingTimeline.Advance(1.5f);
            Assert.That(timingTimeline.ExitHoldProgress, Is.EqualTo(.5f).Within(.0001f));
            Assert.That(timingTimeline.ClipProgress, Is.EqualTo(.87f).Within(.0001f));
            timingTimeline.Advance(1.5f);
            Assert.That(timingTimeline.IsExitHoldActive, Is.False);
            timingTimeline.Advance(1.4f);
            Assert.That(timingTimeline.ClipProgress, Is.EqualTo(.935f).Within(.0001f),
                "The final standing motion has its own slower clock after the seated hold.");
            timingTimeline.Advance(10f);
            Assert.That(timingTimeline.ClipProgress, Is.EqualTo(1f));
            timingTimeline.Advance(.01f);
            Assert.That(timingTimeline.Phase, Is.EqualTo(PlayerAnimatedInteractionPhase.Idle));

            GameSessionState.TrySetDebugGameDay(1);
            Assert.That(GameSessionState.GameDayNumber, Is.EqualTo(1));
            yield return LoadHome();
            AudioClip staleSleepCue = home.Audio.GetClip(RetroSfxId.HomeSleepStartle);
            if (staleSleepCue != null) Object.DestroyImmediate(staleSleepCue);
            var originalHomeSurfaces = new Dictionary<Renderer, MaterialPropertyBlock>();
            var originalHomeMaterials = new Dictionary<Renderer, Material>();
            foreach (MeshRenderer renderer in home.Room.GetComponentsInChildren<MeshRenderer>(true))
            {
                var state = new MaterialPropertyBlock();
                renderer.GetPropertyBlock(state);
                Texture original = state.GetTexture("_BaseMap");
                if (original != null && original.name.StartsWith("Home", System.StringComparison.Ordinal))
                {
                    originalHomeSurfaces.Add(renderer, state);
                    originalHomeMaterials.Add(renderer, renderer.sharedMaterial);
                }
            }
            Assert.That(home.Sleep, Is.Not.Null);
            Assert.That(home.ApartmentDays.AppliedDayNumber, Is.EqualTo(1));
            Assert.That(home.ApartmentDays.BalconyBarrier.IsSealed, Is.False);
            AssertClosedBalcony();
            Assert.That(GameSessionState.HeroCorruptionLevel, Is.EqualTo(1));
            GameObject initialHero = home.Player.GameObject;
            GameSessionState.UpdateFatigue(67);
            double clockBefore = GameSessionState.GameTimeOfDayMinutes;
            bool hudBefore = home.IntoxicationHud.Visible;
            bool orbitBefore = home.CameraFollow.OrbitInputEnabled;
            bool motionBefore = home.CameraFollow.CinematicMotionEnabled;
            CaptureSleepFrame("00-before-sleep");
            Assert.That(home.Bed, Is.Not.Null);
            Assert.That(home.AnimatedInteraction, Is.Not.Null);
            Assert.That(
                home.Bed.Definition.EnterClipName,
                Is.EqualTo("BedEnter"));
            Assert.That(
                home.Bed.Definition.LoopClipName,
                Is.EqualTo("BedSleepLoop"));
            Assert.That(
                home.Bed.Definition.ExitClipName,
                Is.EqualTo("BedExit"));
            Assert.That(
                home.Bed.Definition.LoopFrameCount,
                Is.EqualTo(
                    HomeBedInteraction.SleepLoopFrameCount));
            Assert.That(
                home.Bed.Definition.LoopFramesPerSecond,
                Is.EqualTo(
                    HomeBedInteraction.SleepLoopFramesPerSecond));
            Assert.That(
                home.Bed.Definition
                    .GetLoopFrameExtraHoldSeconds(
                        HomeBedInteraction
                            .FullInhaleLoopFrameOffset),
                Is.EqualTo(
                    HomeBedInteraction
                        .FullInhaleExtraHoldSeconds));
            Assert.That(
                home.Bed.Definition
                    .GetLoopFrameExtraHoldSeconds(
                        HomeBedInteraction
                            .FullExhaleLoopFrameOffset),
                Is.EqualTo(
                    HomeBedInteraction
                        .FullExhaleExtraHoldSeconds));
            Assert.That(
                home.Bed.Definition.LoopDurationSeconds,
                Is.EqualTo(5d).Within(0.0001d));
            Assert.That(
                home.Bed.PromptKey,
                Is.EqualTo(HomeBedInteraction.SleepPromptKey));
            Transform surfaceClutter =
                home.Room.Find(
                    HomeBedInteraction.SurfaceClutterName);
            Assert.That(surfaceClutter, Is.Not.Null);
            Assert.That(surfaceClutter.gameObject.activeSelf, Is.True);

            Vector3 entryPosition =
                home.BedInteractionPlan.EntryRootPosition;
            Quaternion entryRotation =
                home.BedInteractionPlan.EntryRotation;
            Vector3 guidedStart =
                entryPosition + Vector3.right * GuidedStartOffset;
            home.Player.Motor.Teleport(guidedStart);
            home.Player.GameObject.transform.rotation =
                Quaternion.LookRotation(Vector3.right, Vector3.up);
            Physics.SyncTransforms();
            yield return WaitForActiveBed(home);

            yield return AreaCaptureFixture.BeginHomeBedScene(home, "sleep-wake");

            // The approach includes a real half-turn at the normal walking
            // turn rate; quarter-speed cannot finish inside this bounded wait.
            Time.timeScale = 1f;
            keyboard.MakeCurrent();
            inputFixture.Press(
                keyboard.eKey,
                queueEventOnly: true);
            yield return null;

            Assert.That(
                home.AnimatedInteraction.Phase,
                Is.EqualTo(
                    PlayerAnimatedInteractionPhase.Positioning));
            Assert.That(
                home.Player.Motor.InputEnabled,
                Is.False);
            Assert.That(
                home.Player.Interactor.InputEnabled,
                Is.False);
            Assert.That(surfaceClutter.gameObject.activeSelf, Is.False);
            AssertGuidedApproachPresentation(home);
            AssertBoundedGuidedStep(
                guidedStart,
                home.Player.GameObject.transform.position,
                entryPosition,
                Time.deltaTime);

            inputFixture.Release(
                keyboard.eKey,
                queueEventOnly: true);
            InputSystem.Update();
            inputFixture.Press(
                keyboard.dKey,
                queueEventOnly: true);
            InputSystem.Update();
            Assert.That(keyboard.dKey.isPressed, Is.True);

            bool madeGuidedProgress = false;
            bool sawSettledRenderFrame = false;
            int positioningFrames = 0;
            float positioningDeadline =
                Time.realtimeSinceStartup + (AreaCaptureFixture.CaptureHomeBedEnabled ? 30f : 3f);
            while (home.AnimatedInteraction.Phase ==
                       PlayerAnimatedInteractionPhase.Positioning &&
                   Time.realtimeSinceStartup < positioningDeadline)
            {
                AssertGuidedApproachPresentation(home);
                Vector3 previousPosition =
                    home.Player.GameObject.transform.position;
                float previousDistance =
                    PlanarDistance(previousPosition, entryPosition);
                yield return null;
                Vector3 currentPosition =
                    home.Player.GameObject.transform.position;
                AssertBoundedGuidedStep(
                    previousPosition,
                    currentPosition,
                    entryPosition,
                    Time.deltaTime);
                AssertOnGuidedSegment(
                    guidedStart,
                    entryPosition,
                    currentPosition);
                float currentDistance =
                    PlanarDistance(currentPosition, entryPosition);
                Assert.That(
                    currentDistance,
                    Is.LessThanOrEqualTo(previousDistance + 0.001f),
                    "WASD input must not redirect the scripted bed " +
                    "approach away from its entry point.");
                madeGuidedProgress |=
                    currentDistance + 0.0001f < previousDistance;
                if (home.AnimatedInteraction.Phase ==
                        PlayerAnimatedInteractionPhase.Positioning &&
                    home.Player.Visual.InteractionHandoffLocked &&
                    currentDistance < 0.001f &&
                    Quaternion.Angle(
                        home.Player.GameObject.transform.rotation,
                        entryRotation) < 0.01f)
                {
                    Assert.That(
                        home.Player.Visual.InteractionHandoffLocked,
                        Is.True,
                        "The exact entry pose must be held by the shared " +
                        "handoff lock for one rendered frame before 3D " +
                        "Entering begins.");
                    AssertGuidedApproachPresentation(home);
                    sawSettledRenderFrame = true;
                }

                positioningFrames++;
            }

            inputFixture.Release(
                keyboard.dKey,
                queueEventOnly: true);
            InputSystem.Update();
            Time.timeScale = 1f;
            Assert.That(
                home.AnimatedInteraction.Phase,
                Is.EqualTo(
                    PlayerAnimatedInteractionPhase.Entering));
            Assert.That(positioningFrames, Is.GreaterThan(1));
            Assert.That(madeGuidedProgress, Is.True);
            Assert.That(
                sawSettledRenderFrame,
                Is.True,
                "Positioning must expose one settled ordinary-rig frame " +
                "before the contextual clip begins.");
            AssertExactPose(
                home.Player.GameObject.transform,
                entryPosition,
                entryRotation);
            AssertContinuous3DPresentation(home, "BedEnter");

            Assert.That(home.Sleep.IsActive, Is.True);
            Assert.That(home.Sleep.Phase, Is.EqualTo(HomeSleepPhase.LyingDown));
            Assert.That(home.IntoxicationHud.Visible, Is.False);
            Assert.That(home.Bed.CanInteract(home.Player.Interactor), Is.False);
            Time.timeScale = 1f;
            yield return ObserveSleepEntry();
            Assert.That(home.Player.Motor.InputEnabled, Is.False);
            Assert.That(home.Player.Interactor.InputEnabled, Is.False);
            AssertContinuous3DPresentation(home, "BedSleepLoop");
            yield return WaitForSleepPhase(HomeSleepPhase.FaceHold);
            Time.timeScale = 1f;
            var hero = home.Player.Visual as Player3DCharacterPresentation;
            Assert.That(hero, Is.Not.Null);
            Assert.That(hero.CurrentFacialExpression, Is.EqualTo(PlayerFacialExpression.ClosedBlink));
            Assert.That(home.ApartmentDays.AppliedDayNumber, Is.EqualTo(1));
            Assert.That(GameSessionState.FatigueLevel, Is.EqualTo(67));
            AssertSleepingHeadToFootOrientation(home);
            AssertHeadRestsOnPillow(home);
            float holdStarted = Time.time - home.Sleep.PhaseElapsedSeconds;
            using (GameTimeScaleRuntime.AcquirePause())
            {
                float heldElapsed = home.Sleep.PhaseElapsedSeconds;
                Vector3 heldCamera = home.CameraFollow.FixedBasePosition;
                yield return new WaitForSecondsRealtime(.08f);
                Assert.That(home.Sleep.Phase, Is.EqualTo(HomeSleepPhase.FaceHold));
                Assert.That(home.Sleep.PhaseElapsedSeconds, Is.EqualTo(heldElapsed));
                Assert.That(home.CameraFollow.FixedBasePosition, Is.EqualTo(heldCamera));
                Assert.That(hero.CurrentFacialExpression, Is.EqualTo(PlayerFacialExpression.ClosedBlink));
                CaptureSleepFrame("01-sleeping-face");
            }
            Time.timeScale = 1f;
            yield return WaitForSleepPhase(HomeSleepPhase.Nightmare);
            Assert.That(Time.time - holdStarted,
                Is.GreaterThanOrEqualTo(HomeSleepController.FaceHoldSeconds - .03f));
            float nightmarePitchMinimum = hero.DebugHeadPitchDownDegrees;
            float nightmarePitchMaximum = nightmarePitchMinimum;
            bool capturedNightmare = false;
            while (home.Sleep.Phase == HomeSleepPhase.Nightmare)
            {
                hero.ReapplyLatePresentationPose();
                nightmarePitchMinimum = Mathf.Min(nightmarePitchMinimum, hero.DebugHeadPitchDownDegrees);
                nightmarePitchMaximum = Mathf.Max(nightmarePitchMaximum, hero.DebugHeadPitchDownDegrees);
                if (!capturedNightmare && home.Sleep.PhaseElapsedSeconds > .45f)
                {
                    capturedNightmare = true;
                    CaptureSleepFrame("01b-nightmare-tension");
                }
                yield return null;
            }
            Assert.That(nightmarePitchMaximum - nightmarePitchMinimum, Is.GreaterThan(.7f),
                "The bad dream must visibly animate the held production head before the montage.");
            yield return WaitForSleepPhase(HomeSleepPhase.Cut);
            Assert.That(Time.time - holdStarted,
                Is.GreaterThanOrEqualTo(HomeSleepController.FaceHoldSeconds - .03f),
                "The settled face must remain visible for three scaled seconds.");
            Assert.That(home.Sleep.IsScreenDark, Is.True);
            AudioClip accent = home.Audio.GetClip(RetroSfxId.HomeSleepStartle);
            Assert.That(accent, Is.Not.Null);
            Assert.That(accent, Is.Not.SameAs(staleSleepCue),
                "A lost generated bank entry must recover before the actual transformation request.");
            Assert.That(accent.length, Is.InRange(5f, 6f),
                "The transformation needs a sustained cue across the montage, not a momentary reveal tick.");
            AudioSource accentVoice = null;
            foreach (AudioSource source in home.Audio.GetComponentsInChildren<AudioSource>())
                if (source.clip == accent && source.isPlaying) accentVoice = source;
            Assert.That(accentVoice, Is.Not.Null,
                "The transformation sound must already play at the first covered montage frame.");
            Assert.That(accentVoice.spatialBlend, Is.Zero);
            Assert.That(accentVoice.volume, Is.GreaterThan(.5f));
            AssertSleepTransformationSignal(accent);
            Assert.That(GameSessionState.HomeSleepAppearanceActive, Is.False);
            Assert.That(GameSessionState.HeroCorruptionLevel, Is.EqualTo(1),
                "Closing the eyes and starting the cut must not commit decay before the covered handoff.");
            bool sawCoveredCommit = false;
            var montageLevels = new HashSet<int>();
            int previousMontageLevel = 1;
            float cutDeadline = Time.realtimeSinceStartup + (AreaCaptureFixture.CaptureHomeBedEnabled ? 30f : 6f);
            while (home.Sleep.Phase == HomeSleepPhase.Cut &&
                   Time.realtimeSinceStartup < cutDeadline)
            {
                int visibleLevel = hero.CorruptionAppearance.AppliedLevel;
                Assert.That(visibleLevel, Is.GreaterThanOrEqualTo(previousMontageLevel),
                    "Montage previews only move toward the final form.");
                previousMontageLevel = visibleLevel;
                if (!home.Sleep.IsScreenDark && montageLevels.Add(visibleLevel))
                {
                    Assert.That(GameSessionState.HeroCorruptionLevel, Is.EqualTo(1),
                        "Intermediate visible forms do not commit session decay ahead of the final covered handoff.");
                    hero.ReapplyLatePresentationPose();
                    CaptureSleepFrame("01c-montage-stage-" + visibleLevel);
                }
                if (!sawCoveredCommit && GameSessionState.HomeSleepAppearanceActive)
                {
                    sawCoveredCommit = true;
                    Assert.That(home.Sleep.IsScreenDark, Is.True,
                        "The hero and stairwell change under the dark cut.");
                    AssertSleepHeroCorruption(hero, initialHero);
                    Assert.That(GameSessionState.GameDayNumber, Is.EqualTo(1));
                    Assert.That(GameSessionState.FatigueLevel, Is.EqualTo(67));
                    Assert.That(home.AnimatedInteraction.Phase,
                        Is.EqualTo(PlayerAnimatedInteractionPhase.Looping));
                    Assert.That(hero.CurrentFacialExpression,
                        Is.EqualTo(PlayerFacialExpression.ClosedBlink));
                    Assert.That(home.CameraFollow.FixedBaseFieldOfView, Is.LessThan(40f),
                        "The covered commit retains the face camera until the startled reveal.");
                }
                yield return null;
            }
            Assert.That(sawCoveredCommit, Is.True);
            Assert.That(montageLevels, Is.EquivalentTo(new[] { 2, 3, 4, 5, 6, 7 }),
                "Each intermediate form must be visible within the finite montage, including clothing and hair changes.");
            Assert.That(home.Sleep.Phase, Is.EqualTo(HomeSleepPhase.Startle));
            Assert.That(home.Sleep.IsScreenDark, Is.False);
            Assert.That(home.ApartmentDays.AppliedDayNumber, Is.EqualTo(1));
            Assert.That(GameSessionState.HomeAppearanceDayNumber, Is.EqualTo(1));
            AssertSleepHeroCorruption(hero, initialHero);
            Assert.That(GameSessionState.GameDayNumber, Is.EqualTo(1));
            Assert.That(GameSessionState.GameTimeOfDayMinutes - clockBefore,
                Is.InRange(0d, 15d), "Sleep preserves the calendar.");
            Assert.That(home.Player.Motor.InputEnabled, Is.False);
            Assert.That(home.Player.Interactor.InputEnabled, Is.False);
            AssertContinuous3DPresentation(home, "BedSleepLoop");
            Assert.That(hero.CurrentFacialExpression, Is.EqualTo(PlayerFacialExpression.Horror));
            Assert.That(home.CameraFollow.FixedBaseFieldOfView, Is.EqualTo(38f).Within(.01f));
            Assert.That(accentVoice.isPlaying, Is.True,
                "The same continuous transformation cue must reach the corrupted-face reveal.");
            Assert.That(accentVoice.timeSamples, Is.GreaterThan(accent.frequency),
                "The reveal must not restart the cue after its montage lead-in.");
            using (GameTimeScaleRuntime.AcquirePause())
            {
                yield return null;
                float heldElapsed = home.Sleep.PhaseElapsedSeconds;
                int heldSamples = accentVoice.timeSamples;
                int heldContactCues = home.Sleep.BedAudio.ContactCueCount;
                int heldBreathCues = home.Sleep.BedAudio.BreathCueCount;
                yield return new WaitForSecondsRealtime(.08f);
                Assert.That(home.Sleep.PhaseElapsedSeconds, Is.EqualTo(heldElapsed));
                Assert.That(accentVoice.isPlaying, Is.False);
                Assert.That(accentVoice.timeSamples, Is.EqualTo(heldSamples).Within(512));
                Assert.That(home.Sleep.BedAudio.ContactCueCount, Is.EqualTo(heldContactCues));
                Assert.That(home.Sleep.BedAudio.BreathCueCount, Is.EqualTo(heldBreathCues));
                // Paused capture preserves the owned playback position.
                CaptureSleepFrame("02-startled-corrupted-face");
            }
            yield return WaitForSleepPhase(HomeSleepPhase.Waking);
            AssertContinuous3DPresentation(home, "BedExit");
            Assert.That(home.Sleep.IsCameraReturning, Is.False);
            AssertWakeFraming(hero.Registry.Anchors.Head, hero.Registry.Anchors.RightGrip);
            yield return WaitForSleepPhase(HomeSleepPhase.Recovering);
            AssertSeatedOnDoorSideEdge(home);
            Assert.That(home.Sleep.BedAudio.BreathCueCount, Is.GreaterThan(0),
                "Breathing follows the sleeping/waking body rather than a silent face close-up.");
            float recoveryStarted = Time.time - home.Bed.WakeRecoveryProgress * 3f;
            hero.ReapplyLatePresentationPose();
            float seatedPitch = hero.DebugHeadPitchDownDegrees;
            bool capturedRecovery = false;
            Vector3 previousCamera = home.CameraFollow.FixedBasePosition;
            float previousCameraStep = Time.deltaTime;
            using (GameTimeScaleRuntime.AcquirePause())
            {
                yield return null;
                float heldProgress = home.Bed.WakeRecoveryProgress;
                yield return new WaitForSecondsRealtime(.08f);
                Assert.That(home.Bed.WakeRecoveryProgress, Is.EqualTo(heldProgress));
                Assert.That(home.CameraFollow.FixedBasePosition, Is.EqualTo(previousCamera));
            }
            while (home.Sleep.Phase == HomeSleepPhase.Recovering)
            {
                hero.ReapplyLatePresentationPose();
                Assert.That(home.AnimatedInteraction.ClipProgress,
                    Is.EqualTo(HomeBedInteraction.WakeRecoveryClipProgress).Within(.0001f));
                if (home.Bed.WakeRecoveryProgress >= .38f) AssertSleepFaceCameraHeld(hero);
                Assert.That(home.Player.Motor.InputEnabled, Is.False);
                Assert.That(Vector3.Distance(previousCamera, home.CameraFollow.FixedBasePosition),
                    Is.LessThan(.1f + Mathf.Max(previousCameraStep, Time.deltaTime) * 10f),
                    "Face tracking must remain continuous during the seated recovery.");
                previousCamera = home.CameraFollow.FixedBasePosition;
                previousCameraStep = Time.deltaTime;
                if (!capturedRecovery && home.Bed.WakeRecoveryProgress > .40f)
                {
                    capturedRecovery = true;
                    Assert.That(hero.DebugHeadPitchDownDegrees - seatedPitch, Is.GreaterThan(14f),
                        "The seated recovery bows the head on the same held pose.");
                    AssertSeatedOnDoorSideEdge(home);
                    CaptureSleepFrame("02b-seated-recovery-gameplay");
                    AreaCaptureFixture.CaptureHomeBedFrame(home, "30-BedExit-recovery");
                }
                yield return null;
            }
            Assert.That(capturedRecovery, Is.True);
            Assert.That(Time.time - recoveryStarted, Is.GreaterThanOrEqualTo(2.95f));

            Assert.That(home.Sleep.Phase, Is.EqualTo(HomeSleepPhase.Returning));
            Assert.That(home.Sleep.IsCameraReturning, Is.True);
            Assert.That(home.AnimatedInteraction.IsActive, Is.True);
            AssertSeatedOnDoorSideEdge(home);
            Assert.That(home.Player.Motor.InputEnabled, Is.False,
                "Camera return must preserve the supported seat and its movement lock.");
            using (GameTimeScaleRuntime.AcquirePause())
            {
                yield return null;
                float heldElapsed = home.Sleep.PhaseElapsedSeconds;
                Vector3 heldCamera = home.CameraFollow.FixedBasePosition;
                yield return new WaitForSecondsRealtime(.08f);
                Assert.That(home.Sleep.PhaseElapsedSeconds, Is.EqualTo(heldElapsed));
                Assert.That(home.CameraFollow.FixedBasePosition, Is.EqualTo(heldCamera));
            }

            inputFixture.Press(keyboard.eKey, queueEventOnly: true);
            Time.timeScale = ReviewTimeScale;
            yield return AreaCaptureFixture.VerifyHomeBedCameraReturn(home);
            Assert.That(home.Bed.WakeRecoveryActive, Is.True);
            Assert.That(home.AnimatedInteraction.ClipProgress,
                Is.EqualTo(HomeBedInteraction.WakeRecoveryClipProgress).Within(.0001f));
            Assert.That(home.Sleep.Phase, Is.EqualTo(HomeSleepPhase.AwaitingStandUp));
            yield return null;
            yield return null;
            Assert.That(home.Player.Interactor.ActiveInteractable, Is.SameAs(home.Bed));
            Assert.That(home.Player.Interactor.PromptView.PromptKey, Is.EqualTo(HomeBedInteraction.StandPromptKey));
            Assert.That(home.Player.Motor.InputEnabled, Is.False);
            AssertSleepGameplayCamera();
            AssertSeatedOnDoorSideEdge(home);
            CaptureSleepFrame("02c-seated-default-await-E");
            hero.ReapplyLatePresentationPose();
            Player3DBoneAnchors idleAnchors = hero.Registry.Anchors;
            Vector3 idleLeftHand = idleAnchors.LeftGrip.position, idleRightHand = idleAnchors.RightGrip.position;
            Vector3 idleLeftFoot = idleAnchors.LeftFoot.position, idleRightFoot = idleAnchors.RightFoot.position;
            float idlePitchMinimum = hero.DebugHeadPitchDownDegrees, idlePitchMaximum = idlePitchMinimum;
            float idleWaitUntil = Time.time + (AreaCaptureFixture.CaptureHomeBedEnabled ? 5f : 30f);
            while (Time.time < idleWaitUntil)
            {
                hero.ReapplyLatePresentationPose();
                idlePitchMinimum = Mathf.Min(idlePitchMinimum, hero.DebugHeadPitchDownDegrees);
                idlePitchMaximum = Mathf.Max(idlePitchMaximum, hero.DebugHeadPitchDownDegrees);
                Assert.That(Vector3.Distance(idleAnchors.LeftGrip.position, idleLeftHand), Is.LessThan(.015f));
                Assert.That(Vector3.Distance(idleAnchors.RightGrip.position, idleRightHand), Is.LessThan(.015f));
                Assert.That(Vector3.Distance(idleAnchors.LeftFoot.position, idleLeftFoot), Is.LessThan(.005f));
                Assert.That(Vector3.Distance(idleAnchors.RightFoot.position, idleRightFoot), Is.LessThan(.005f));
                yield return null;
            }
            Assert.That(idlePitchMaximum - idlePitchMinimum, Is.GreaterThan(.7f),
                "Waiting for E must retain a visible breathing/head idle without moving support contacts.");
            Assert.That(home.Sleep.WaitingForStandUp, Is.True,
                "Neither elapsed time nor E held from before the prompt may stand the hero up.");
            Assert.That(home.AnimatedInteraction.ClipProgress,
                Is.EqualTo(HomeBedInteraction.WakeRecoveryClipProgress).Within(.0001f));
            inputFixture.Release(keyboard.eKey, queueEventOnly: true);
            yield return null;
            Time.timeScale = 1f;
            float standStarted = Time.time;
            inputFixture.Press(keyboard.eKey, queueEventOnly: true);
            yield return null;
            Assert.That(home.Sleep.Phase, Is.EqualTo(HomeSleepPhase.Waking));
            inputFixture.Release(keyboard.eKey, queueEventOnly: true);
            bool sawStandingTerminal = false;
            float standDeadline = Time.realtimeSinceStartup + (AreaCaptureFixture.CaptureHomeBedEnabled ? 30f : 5f);
            while (home.Sleep.IsActive && Time.realtimeSinceStartup < standDeadline)
            {
                AssertHandsClearActualBedding($"BedExit stand at {home.AnimatedInteraction.ClipProgress:P1}");
                AreaCaptureFixture.CaptureHomeBedMotionFrame(home, "BedExit", (float)Time.timeAsDouble);
                if (home.Sleep.IsActive)
                {
                    Assert.That(home.CameraFollow.FixedPoseActive, Is.True);
                    AssertWakeFraming(idleAnchors.Head);
                }
                if (home.AnimatedInteraction.ClipProgress >= 1f)
                {
                    sawStandingTerminal = true;
                    CaptureSleepFrame("02d-standing-default");
                }
                yield return null;
            }
            Assert.That(sawStandingTerminal, Is.True);
            Assert.That(Time.time - standStarted, Is.GreaterThanOrEqualTo(HomeBedInteraction.WakeStandSeconds - .1f));
            Assert.That(home.Sleep.Phase, Is.EqualTo(HomeSleepPhase.Idle));
            Assert.That(home.AnimatedInteraction.IsActive, Is.False);
            Assert.That(home.Bed.OwnsActiveInteraction, Is.False);
            AssertNoBedAudioPlaying();
            Assert.That(home.Player.Motor.InputEnabled, Is.True);
            Assert.That(home.Player.Interactor.InputEnabled, Is.True);
            Assert.That(home.IntoxicationHud.Visible, Is.EqualTo(hudBefore));
            Assert.That(home.CameraFollow.OrbitInputEnabled, Is.EqualTo(orbitBefore));
            Assert.That(home.CameraFollow.CinematicMotionEnabled, Is.EqualTo(motionBefore));
            Assert.That(BarMinigameModalLock.IsAnyLocked, Is.False);
            Assert.That(hero.HasContextualFacialExpression, Is.False);
            Assert.That(GameSessionState.FatigueLevel, Is.EqualTo(GameSessionState.DefaultFatigue));
            AssertSleepHeroCorruption(hero, initialHero);
            Assert.That(surfaceClutter.gameObject.activeSelf, Is.True);
            Assert.That(home.Player.ContactShadow.enabled, Is.True);
            AssertRigRendererState(home, true);
            AssertExactPose(home.Player.GameObject.transform,
                home.BedInteractionPlan.ExitRootPosition, home.BedInteractionPlan.ExitRotation);
            AssertSleepGameplayCamera();
            Assert.That(home.ApartmentDays.BalconyBarrier.IsSealed, Is.False);
            Assert.That(home.AlarmClock.IsSurrealDisplayActive, Is.False);
            Assert.That(home.DebugWindow.Open(), Is.True);
            Assert.That(home.DebugWindow.TrySetHomeAppearance(7), Is.True);
            Assert.That(home.DebugWindow.Close(), Is.True);
            CaptureSleepFrame("03-corrupted-room");
            AreaCaptureFixture.CompleteHomeBedMotion("BedExit");
            AreaCaptureFixture.CompleteHomeBedScene();
            Assert.That(home.ApartmentDays.BalconyBarrier.IsSealed, Is.True);
            Assert.That(home.ApartmentDays.BalconyBarrier.DoorCollider.enabled, Is.True);
            AssertClosedBalcony();
            CaptureBalconyBarrier();
            int replacedHomeSurfaces = 0;
            var uniqueDamageCharts = new HashSet<Vector4>();
            foreach (var entry in originalHomeSurfaces)
            {
                if (!entry.Key.gameObject.activeInHierarchy) continue;
                Texture original = entry.Value.GetTexture("_BaseMap");
                var actual = new MaterialPropertyBlock();
                entry.Key.GetPropertyBlock(actual);
                if (actual.GetVector("_SurfaceDamageMode").x <= 0f) continue;
                Assert.That(actual.GetTexture("_BaseMap"), Is.SameAs(original),
                    "The original repeatable microtexture must retain its UV scale; large damage uses an independent chart.");
                Assert.That(actual.GetVector("_BaseMap_ST"), Is.EqualTo(entry.Value.GetVector("_BaseMap_ST")));
                Assert.That(actual.GetTexture("_SurfaceDamageAtlas"), Is.Not.Null);
                Vector4 chart = actual.GetVector("_SurfaceDamageRect");
                Assert.That(chart.z, Is.GreaterThan(0f));
                Assert.That(chart.w, Is.GreaterThan(0f));
                uniqueDamageCharts.Add(chart);
                replacedHomeSurfaces++;
            }
            Assert.That(replacedHomeSurfaces, Is.GreaterThan(10),
                "Final Home deterioration must cover the room surfaces, not only loose clutter.");
            Assert.That(uniqueDamageCharts.Count, Is.GreaterThan(10),
                "Furniture and room planes must not all repeat one macro motif.");
            home.AlarmClock.RefreshDisplayPresentation();
            Assert.That(home.AlarmClock.IsSurrealDisplayActive, Is.True);
            Assert.That(home.AlarmClock.DisplayedHour > 23 || home.AlarmClock.DisplayedMinute > 59, Is.True);
            string impossibleReading = home.AlarmClock.DisplayedTime;
            double realClockBefore = GameSessionState.GameTimeOfDayMinutes;
            home.AlarmClock.RefreshDisplayPresentation(HomeAlarmClock.SurrealDisplayDwellSeconds + .01f);
            Assert.That(home.AlarmClock.DisplayedTime, Is.Not.EqualTo(impossibleReading));
            Assert.That(GameSessionState.GameTimeOfDayMinutes, Is.EqualTo(realClockBefore));
            CaptureSurrealClock();
            GameSessionState.UpdateFatigue(23);
            yield return null;
            yield return null;
            Assert.That(GameSessionState.FatigueLevel, Is.EqualTo(23),
                "A completed sleep must not keep resetting fatigue.");

            Assert.That(home.DebugWindow.Open(), Is.True);
            Assert.That(home.DebugWindow.TrySetHomeAppearance(1), Is.True);
            Assert.That(home.DebugWindow.Close(), Is.True);
            Assert.That(GameSessionState.HomeSleepAppearanceActive, Is.True);
            Assert.That(home.ApartmentDays.AppliedDayNumber, Is.EqualTo(1));
            Assert.That(home.ApartmentDays.BalconyBarrier.IsSealed, Is.False);
            Assert.That(home.ApartmentDays.BalconyBarrier.DoorCollider.enabled, Is.False);
            Assert.That(home.BalconyDoor.IsSealed, Is.False);
            Assert.That(home.BalconyDoor.IsClosed, Is.True);
            Assert.That(home.BalconyDoor.Panels, Has.Length.EqualTo(4));
            AssertClosedBalcony();
            AssertBalconySealWaitsForSafeReturn();
            foreach (var entry in originalHomeSurfaces)
            {
                var restored = new MaterialPropertyBlock();
                entry.Key.GetPropertyBlock(restored);
                Assert.That(restored.GetTexture("_BaseMap"), Is.SameAs(entry.Value.GetTexture("_BaseMap")));
                Assert.That(restored.GetColor("_BaseColor"), Is.EqualTo(entry.Value.GetColor("_BaseColor")));
                Assert.That(restored.GetFloat("_Smoothness"), Is.EqualTo(entry.Value.GetFloat("_Smoothness")));
                Assert.That(restored.GetVector("_SurfaceDamageMode").x, Is.Zero);
                Assert.That(entry.Key.sharedMaterial, Is.SameAs(originalHomeMaterials[entry.Key]));
            }
            home.AlarmClock.RefreshDisplayPresentation();
            Assert.That(home.AlarmClock.IsSurrealDisplayActive, Is.False);
            Assert.That(home.AlarmClock.DisplayedHour, Is.EqualTo(GameSessionState.GameHour));
            Assert.That(GameSessionState.HeroCorruptionLevel, Is.EqualTo(7),
                "Selecting the apartment day must not lower the hero's committed decay.");
            Assert.That(GameSessionState.TrySetDebugHeroCorruptionLevel(1), Is.True);
            yield return null;
            Assert.That(hero.CorruptionAppearance.AppliedLevel, Is.EqualTo(1));
            GameSessionState.UpdateFatigue(83);
            home.Player.Motor.Teleport(entryPosition);
            home.Player.GameObject.transform.rotation = entryRotation;
            Physics.SyncTransforms();
            yield return WaitForActiveBed(home);
            home.Bed.Interact(home.Player.Interactor);
            Assert.That(home.Sleep.IsActive, Is.True);
            Time.timeScale = ReviewTimeScale;
            yield return WaitForSleepPhase(HomeSleepPhase.FaceHold);
            Time.timeScale = 1f;
            yield return WaitForSleepPhase(HomeSleepPhase.Cut);
            float previewDeadline = Time.realtimeSinceStartup + 3f;
            while (hero.CorruptionAppearance.AppliedLevel < 3 && Time.realtimeSinceStartup < previewDeadline)
                yield return null;
            Assert.That(hero.CorruptionAppearance.AppliedLevel, Is.GreaterThanOrEqualTo(3));
            Assert.That(GameSessionState.HeroCorruptionLevel, Is.EqualTo(1));
            home.Sleep.enabled = false;
            yield return null;
            foreach (AudioSource source in home.Audio.GetComponentsInChildren<AudioSource>())
                if (source.clip == accent)
                    Assert.That(source.isPlaying, Is.False,
                        "Cancelling the montage must stop its sustained transformation cue.");
            Assert.That(home.Sleep.IsActive, Is.False);
            AssertNoBedAudioPlaying();
            Assert.That(home.Sleep.IsScreenDark, Is.False);
            Assert.That(home.AnimatedInteraction.IsActive, Is.False);
            Assert.That(GameSessionState.HomeSleepAppearanceActive, Is.False);
            Assert.That(GameSessionState.HeroCorruptionLevel, Is.EqualTo(1),
                "Interrupted sleep before the covered cut must not change the hero.");
            Assert.That(hero.CorruptionAppearance.AppliedLevel, Is.EqualTo(1));
            Assert.That(home.ApartmentDays.AppliedDayNumber, Is.EqualTo(1));
            Assert.That(GameSessionState.GameDayNumber, Is.EqualTo(1));
            Assert.That(GameSessionState.FatigueLevel, Is.EqualTo(83));
            Assert.That(home.Player.Motor.InputEnabled, Is.True);
            Assert.That(home.Player.Interactor.InputEnabled, Is.True);
            Assert.That(home.IntoxicationHud.Visible, Is.EqualTo(hudBefore));
            Assert.That(home.CameraFollow.OrbitInputEnabled, Is.EqualTo(orbitBefore));
            Assert.That(home.CameraFollow.CinematicMotionEnabled, Is.EqualTo(motionBefore));
            Assert.That(BarMinigameModalLock.IsAnyLocked, Is.False);
            Assert.That(hero.HasContextualFacialExpression, Is.False);
            Assert.That(home.Player.ContactShadow.enabled, Is.True);
            AssertRigRendererState(home, true);
            AssertSleepGameplayCamera();
        }

        [UnityTest]
        public IEnumerator
            Bed_SceneTransitionCancelsPositioningWithoutFurtherMovement()
        {
            yield return LoadHome();
            home.Bed.BindSleepPresentation(null);

            Vector3 entryPosition =
                home.BedInteractionPlan.EntryRootPosition;
            Vector3 startPosition =
                entryPosition + Vector3.right * 0.42f;
            home.Player.Motor.Teleport(startPosition);
            home.Player.GameObject.transform.rotation =
                Quaternion.LookRotation(Vector3.right, Vector3.up);
            Physics.SyncTransforms();
            yield return WaitForActiveBed(home);

            home.Bed.Interact(home.Player.Interactor);
            Assert.That(
                home.AnimatedInteraction.Phase,
                Is.EqualTo(
                    PlayerAnimatedInteractionPhase.Positioning));
            yield return null;

            Assert.That(
                home.AnimatedInteraction.Phase,
                Is.EqualTo(
                    PlayerAnimatedInteractionPhase.Positioning));
            Assert.That(home.Player.Motor.InteractionPoseMoveActive, Is.True);
            Vector3 positionAtTransition =
                home.Player.GameObject.transform.position;

            SetSceneTransitionStateForTest(true);
            yield return null;

            Assert.That(
                home.AnimatedInteraction.Phase,
                Is.EqualTo(PlayerAnimatedInteractionPhase.Idle));
            Assert.That(home.AnimatedInteraction.IsActive, Is.False);
            Assert.That(home.Player.Motor.InteractionPoseMoveActive, Is.False);
            Assert.That(home.Player.Motor.InteractionPoseMoveStalled, Is.False);
            Assert.That(home.Player.Visual.InteractionHandoffLocked, Is.False);
            Assert.That(home.Player.Motor.InputEnabled, Is.True);
            Assert.That(home.Player.Interactor.InputEnabled, Is.True);
            Assert.That(
                PlanarDistance(
                    home.Player.GameObject.transform.position,
                    positionAtTransition),
                Is.LessThan(0.0001f));

            yield return null;
            Assert.That(
                PlanarDistance(
                    home.Player.GameObject.transform.position,
                    positionAtTransition),
                Is.LessThan(0.0001f),
                "A cancelled Positioning move must not resume while the " +
                "scene transition flag remains active.");
            Assert.That(home.Player.Visual.InteractionHandoffLocked, Is.False);
            SetSceneTransitionStateForTest(false);
        }

        [UnityTest]
        public IEnumerator
            Bed_ProgrammaticSleepStartsInLoopAndWakeRestoresPlayer()
        {
            yield return LoadHome();

            Transform surfaceClutter =
                home.Room.Find(
                    HomeBedInteraction.SurfaceClutterName);
            Assert.That(surfaceClutter, Is.Not.Null);
            Assert.That(surfaceClutter.gameObject.activeSelf, Is.True);

            Assert.That(home.Bed.BeginSleeping(), Is.True);

            Assert.That(
                home.AnimatedInteraction.Phase,
                Is.EqualTo(
                    PlayerAnimatedInteractionPhase.Looping));
            Assert.That(
                home.AnimatedInteraction.FrameIndex,
                Is.EqualTo(
                    home.Bed.Definition.LoopStartFrame));
            Assert.That(
                home.Player.GameObject.transform.position,
                Is.EqualTo(
                    home.BedInteractionPlan
                        .EntryRootPosition));
            Assert.That(
                Quaternion.Angle(
                    home.Player.GameObject.transform.rotation,
                    home.BedInteractionPlan.EntryRotation),
                Is.LessThan(0.001f));
            Assert.That(
                home.Player.Motor.InputEnabled,
                Is.False);
            Assert.That(
                home.Player.Interactor.InputEnabled,
                Is.True);
            Assert.That(
                home.Bed.PromptKey,
                Is.EqualTo(HomeBedInteraction.WakePromptKey));
            Assert.That(
                ((IPlayerClipPresentation)home.Player.Visual)
                    .ActiveClipName,
                Is.EqualTo("BedSleepLoop"));
            Assert.That(home.Player.ContactShadow.enabled, Is.True);
            AssertRigRendererState(home, true);
            Assert.That(surfaceClutter.gameObject.activeSelf, Is.False);
            Assert.That(
                home.Bed.BeginSleeping(),
                Is.False,
                "The bed must not replace an interaction it already owns.");
            yield return null;
            AssertSleepingHeadToFootOrientation(home);
            AssertBodyRestsOnMattress(
                home,
                "BedSleepLoop",
                true,
                SleepBeddingGive);
            AssertHeadRestsOnPillow(home);

            Assert.That(home.Bed.RequestWake(), Is.True);
            Assert.That(
                home.AnimatedInteraction.Phase,
                Is.EqualTo(
                    PlayerAnimatedInteractionPhase.Exiting));
            Assert.That(
                home.AnimatedInteraction.ExitDurationMultiplier,
                Is.EqualTo(1f),
                "An ordinary bed wake must retain its base duration.");
            Assert.That(
                home.AnimatedInteraction.ExitDurationSeconds,
                Is.EqualTo(
                    home.Bed.Definition.ExitFrameCount /
                    (double)home.Bed.Definition.ExitFramesPerSecond)
                    .Within(0.0001d));
            Assert.That(
                home.Player.Interactor.InputEnabled,
                Is.False);
            Assert.That(home.Bed.RequestWake(), Is.False);

            int seatedExitFrame =
                home.Bed.Definition.ExitStartFrame +
                Mathf.CeilToInt(
                    HomeBedInteractionPlan.ExitSeatArrivalProgress *
                    home.Bed.Definition.ExitFrameCount);
            yield return WaitForAnimationFrame(
                home,
                seatedExitFrame);
            yield return null;
            AssertSeatedOnDoorSideEdge(home);

            Time.timeScale = FastTimeScale;
            yield return WaitForPhase(
                home,
                PlayerAnimatedInteractionPhase.Idle);
            Time.timeScale = 1f;
            yield return null;

            Assert.That(
                home.Player.Motor.InputEnabled,
                Is.True);
            Assert.That(
                home.Player.Interactor.InputEnabled,
                Is.True);
            Assert.That(
                home.Bed.PromptKey,
                Is.EqualTo(HomeBedInteraction.SleepPromptKey));
            Assert.That(home.Player.ContactShadow.enabled, Is.True);
            AssertRigRendererState(home, true);
            Assert.That(surfaceClutter.gameObject.activeSelf, Is.True);
        }

        [UnityTest]
        public IEnumerator
            Bed_SleepAndWakeNeverPushTheHeroThroughTheMattress()
        {
            yield return LoadHome();

            Assert.That(home.Bed.BeginSleeping(), Is.True);
            yield return null;

            // The loop is the pose the player stares at, so it is held to
            // resting on the mattress rather than merely clearing it.
            for (int frame = 0; frame < 12; frame++)
            {
                AssertBodyRestsOnMattress(
                    home,
                    "BedSleepLoop",
                    true,
                    SleepBeddingGive);
                AssertHeadRestsOnPillow(home);
                yield return null;
            }

            Assert.That(home.Bed.RequestWake(), Is.True);

            // Follow the entire exit, including both legs leaving the bed.
            // Only actual posed vertices over the mattress count: a boot
            // correctly resting outside its edge must not fail an AABB test.
            yield return ObserveBedTransition(
                PlayerAnimatedInteractionPhase.Exiting,
                PlayerAnimatedInteractionPhase.Idle,
                false);
        }

        [UnityTest]
        public IEnumerator
            Bed_MattressDentsUnderTheSleeperAndSlowlyRecovers()
        {
            yield return LoadHome();
            home.Bed.BindSleepPresentation(null);
            Assert.That(home.BedSurface, Is.Not.Null);

            float restTop =
                HomeInteriorWorldBuilder.BedMattressSurfaceHeight;
            float sink =
                HomeInteriorWorldBuilder.BedSleeperSinkDepth;
            Vector3 hip = home.BedInteractionPlan.ActionHipPosition;
            HomeBedDeformableSurface mattressSurface =
                FindBedSurface("Home Bed Mattress");
            HomeBedDeformableSurface pillowSurface =
                FindBedSurface("Home Pillow");
            Vector3[] pillowRestVertices = pillowSurface.Mesh.vertices;
            AssertPillowHasVolume(pillowSurface, pillowRestVertices);
            AreaCaptureFixture.CaptureHomeBedFrame(home, "00-rest");

            Assert.That(
                home.BedSurface.GetSurfaceHeight(hip),
                Is.EqualTo(restTop).Within(0.002f),
                "Before anyone lies down the surface must be flat.");

            home.Player.Motor.Teleport(
                home.BedInteractionPlan.EntryRootPosition);
            home.Player.GameObject.transform.rotation =
                home.BedInteractionPlan.EntryRotation;
            Physics.SyncTransforms();
            yield return WaitForActiveBed(home);
            home.Bed.Interact(home.Player.Interactor);
            yield return WaitForPhase(
                home, PlayerAnimatedInteractionPhase.Entering);
            Time.timeScale = 2f;
            yield return ObserveBedTransition(
                PlayerAnimatedInteractionPhase.Entering,
                PlayerAnimatedInteractionPhase.Looping);

            // Observe one complete breathing cycle after the real lie-down;
            // this also lets the soft surfaces reach their loaded shape.
            float sleepDeadline = Time.time +
                (float)home.Bed.Definition.LoopDurationSeconds;
            while (Time.time < sleepDeadline)
            {
                yield return null;
                AssertBodyRestsOnMattress(
                    home, "BedSleepLoop", true, SleepBeddingGive);
                AssertHeadRestsOnPillow(home);
                AssertPillowKeepsItsBaseAndThickness(
                    pillowSurface, pillowRestVertices);
            }
            AreaCaptureFixture.CaptureHomeBedFrame(home, "20-sleep");

            Player3DCharacterPresentation presentation =
                home.Player.Visual as Player3DCharacterPresentation;
            Assert.That(presentation, Is.Not.Null);

            // V2's deepest supine part is a boot. The spine lifts the torso
            // above it, so each footprint must meet its own visible underside.
            Assert.That(
                presentation.Registry.TryGetPart(
                    Player3DAnatomicalPart.Torso,
                    out Player3DAnatomicalPartBinding torso),
                Is.True);
            Assert.That(
                home.BedSurface.GetSurfaceHeight(
                    torso.Renderer.bounds.center),
                Is.EqualTo(Mathf.Max(restTop - sink,
                    torso.Renderer.bounds.min.y)).Within(0.005f),
                "Under the sleeper's torso the mattress must meet its " +
                "actual underside, independently of the deeper boot dent.");
            Assert.That(
                home.BedSurface.GetSurfaceHeight(hip),
                Is.LessThan(restTop - 0.02f),
                "and the dent must still be clearly visible under his " +
                "hips at the torso's skirt.");

            // The model is not the picture: read the actual mesh, so a
            // broken write path cannot hide behind green model asserts.
            Vector3[] meshVertices =
                mattressSurface.Mesh.vertices;
            float lowestTopVertex = float.PositiveInfinity;
            for (int index = 0;
                 index < mattressSurface.TopVertexCount;
                 index++)
            {
                lowestTopVertex = Mathf.Min(
                    lowestTopVertex,
                    meshVertices[index].y);
            }

            Assert.That(
                lowestTopVertex,
                Is.EqualTo(
                    (HomeInteriorWorldBuilder.BedMattressThickness *
                     0.5f) - sink)
                    .Within(0.006f),
                "The rendered mesh itself must carry the dent, not just " +
                "the model behind it.");
            Vector3 headSupportPoint = AssertHeadRestsOnPillow(home);
            Assert.That(
                pillowSurface.SampleRestWorldHeight(headSupportPoint) -
                    home.BedSurface.GetSurfaceHeight(headSupportPoint),
                Is.GreaterThan(0.01f),
                "The pillow must be dented under the sleeping head.");
            Assert.That(
                MaximumVertexDisplacement(
                    pillowRestVertices, pillowSurface.Mesh.vertices),
                Is.GreaterThan(0.01f),
                "The visible pillow mesh must compress under the head.");

            Assert.That(home.Bed.RequestWake(), Is.True);
            yield return ObserveBedTransition(
                PlayerAnimatedInteractionPhase.Exiting,
                PlayerAnimatedInteractionPhase.Idle);
            AreaCaptureFixture.CaptureHomeBedFrame(home, "40-standing");

            // The dent refills on its own slow spring after he is up.
            float recoveryDeadline = Time.time + 2.5f;
            while (Time.time < recoveryDeadline)
            {
                yield return null;
                AssertPillowKeepsItsBaseAndThickness(
                    pillowSurface, pillowRestVertices);
            }

            Assert.That(
                home.BedSurface.GetSurfaceHeight(hip),
                Is.EqualTo(restTop).Within(0.002f),
                "The dent must have refilled within a couple of " +
                "seconds of the hero standing up.");

            Vector3[] restedVertices = mattressSurface.Mesh.vertices;
            float lowestRestedTopVertex = float.PositiveInfinity;
            for (int index = 0;
                 index < mattressSurface.TopVertexCount;
                 index++)
            {
                lowestRestedTopVertex = Mathf.Min(
                    lowestRestedTopVertex,
                    restedVertices[index].y);
            }

            Assert.That(
                lowestRestedTopVertex,
                Is.EqualTo(
                    HomeInteriorWorldBuilder.BedMattressThickness *
                    0.5f)
                    .Within(0.003f),
                "and the rendered mesh must be flat again once the " +
                "dent has refilled.");
            Assert.That(
                MaximumVertexDisplacement(
                    pillowRestVertices, pillowSurface.Mesh.vertices),
                Is.LessThan(0.003f),
                "The pillow must recover its authored convex shape after waking.");
            Assert.That(home.Player.Motor.InputEnabled, Is.True);
            AssertExactPose(
                home.Player.GameObject.transform,
                home.BedInteractionPlan.ExitRootPosition,
                home.BedInteractionPlan.ExitRotation);
            AreaCaptureFixture.CaptureHomeBedFrame(home, "41-recovered");
            Time.timeScale = 1f;
            yield return AreaCaptureFixture.CaptureHomeBedOpening(home);
        }

        [UnityTest]
        public IEnumerator
            Bed_CancelledSleepLetsTheDentRecover()
        {
            yield return LoadHome();
            Assert.That(home.BedSurface, Is.Not.Null);
            Vector3 hip = home.BedInteractionPlan.ActionHipPosition;
            float restTop =
                HomeInteriorWorldBuilder.BedMattressSurfaceHeight;

            Assert.That(home.Bed.BeginSleeping(), Is.True);
            yield return null;
            Assert.That(
                home.BedSurface.GetSurfaceHeight(hip),
                Is.LessThan(restTop - 0.03f));

            home.AnimatedInteraction.CancelActiveInteraction();
            Assert.That(
                home.AnimatedInteraction.Phase,
                Is.EqualTo(PlayerAnimatedInteractionPhase.Idle));

            Time.timeScale = FastTimeScale;
            float recoveryDeadline = Time.time + 2.5f;
            while (Time.time < recoveryDeadline)
            {
                yield return null;
            }

            Assert.That(
                home.BedSurface.GetSurfaceHeight(hip),
                Is.EqualTo(restTop).Within(0.002f),
                "An abandoned sleep must not leave a permanent dent.");
        }

        [UnityTest]
        public IEnumerator
            Bed_FatigueResetsOnlyAfterCompletedWake()
        {
            yield return LoadHome();

            GameSessionState.UpdateFatigue(67);
            Assert.That(home.Bed.BeginSleeping(), Is.True);
            Assert.That(
                home.AnimatedInteraction.Phase,
                Is.EqualTo(PlayerAnimatedInteractionPhase.Looping));
            Assert.That(GameSessionState.FatigueLevel, Is.EqualTo(67));

            Assert.That(home.Bed.RequestWake(), Is.True);
            Assert.That(
                home.AnimatedInteraction.Phase,
                Is.EqualTo(PlayerAnimatedInteractionPhase.Exiting));
            Assert.That(
                GameSessionState.FatigueLevel,
                Is.EqualTo(67),
                "Requesting wake must not reset fatigue before the exit " +
                "animation completes.");

            Time.timeScale = FastTimeScale;
            yield return WaitForPhase(
                home,
                PlayerAnimatedInteractionPhase.Idle);
            Time.timeScale = 1f;
            yield return null;

            Assert.That(
                GameSessionState.FatigueLevel,
                Is.EqualTo(GameSessionState.DefaultFatigue));

            GameSessionState.UpdateFatigue(83);
            Assert.That(home.Bed.BeginSleeping(), Is.True);
            Assert.That(home.Bed.RequestWake(), Is.True);
            Assert.That(
                home.AnimatedInteraction.Phase,
                Is.EqualTo(PlayerAnimatedInteractionPhase.Exiting));

            home.Bed.enabled = false;
            yield return null;

            Assert.That(
                home.AnimatedInteraction.Phase,
                Is.EqualTo(PlayerAnimatedInteractionPhase.Idle));
            Assert.That(
                GameSessionState.FatigueLevel,
                Is.EqualTo(83),
                "Cancelling an exiting bed interaction must not count as " +
                "a completed sleep.");
        }

        private HomeBedDeformableSurface FindBedSurface(string objectName)
        {
            Transform surfaceObject = home.Room.Find(objectName);
            Assert.That(surfaceObject, Is.Not.Null, objectName);
            HomeBedDeformableSurface surface =
                surfaceObject.GetComponent<HomeBedDeformableSurface>();
            Assert.That(surface, Is.Not.Null, objectName);
            return surface;
        }

        private IEnumerator ObserveBedTransition(
            PlayerAnimatedInteractionPhase phase,
            PlayerAnimatedInteractionPhase completedPhase,
            bool capture = true)
        {
            bool entering = phase == PlayerAnimatedInteractionPhase.Entering;
            int startFrame = entering
                ? home.Bed.Definition.EnterStartFrame
                : home.Bed.Definition.ExitStartFrame;
            int frameCount = entering
                ? home.Bed.Definition.EnterFrameCount
                : home.Bed.Definition.ExitFrameCount;
            float[] checkpoints = entering
                ? new[] { 0f, 0.22f, 0.30f, 0.375f, 0.45f, 0.545f, 0.62f, 0.78f, 0.98f }
                : new[] { 0f, 0.30f, 0.375f, 0.445f, 0.515f, 0.58f, 0.71f, 0.84f, 0.98f };
            int nextCheckpoint = 0;
            int sampledFrames = 0;
            HomeBedDeformableSurface pillow = FindBedSurface("Home Pillow");
            var pillowRest = new Vector3[pillow.VertexCount];
            pillow.CopyBaseVertices(pillowRest);
            var presentation = home.Player.Visual as Player3DCharacterPresentation;
            Assert.That(presentation, Is.Not.Null);
            string clip = entering ? "BedEnter" : "BedExit";
            bool fixedMotion = capture && AreaCaptureFixture.CaptureHomeBedEnabled;
            float previousCaptureStep = Time.captureDeltaTime;
            if (fixedMotion)
                Time.captureDeltaTime = 1f / (24f * Mathf.Max(0.001f, Time.timeScale));
            double motionStartedAt = Time.timeAsDouble;
            // Saving two camera views must not advance the clip past its
            // short support changes. The longer wall timeout is capture-only.
            float deadline = Time.realtimeSinceStartup + (fixedMotion ? 90f : TimeoutSeconds);
            try
            {
                if (capture) AreaCaptureFixture.CaptureHomeBedMotionFrame(home, clip, 0f);
                while (home.AnimatedInteraction.Phase == phase &&
                       Time.realtimeSinceStartup < deadline)
                {
                    yield return null;
                    if (home.AnimatedInteraction.Phase != phase)
                    {
                        break;
                    }

                    float progress = Mathf.Clamp01(
                        (home.AnimatedInteraction.FrameIndex - startFrame) /
                        (float)frameCount);
                    if (capture) AreaCaptureFixture.CaptureHomeBedMotionFrame(
                        home, clip, (float)(Time.timeAsDouble - motionStartedAt));
                    AssertContinuous3DPresentation(home, clip);
                    Assert.That(
                        Vector3.Dot(home.Room.InverseTransformPoint(
                            presentation.Registry.Anchors.Pelvis.position) -
                            home.BedInteractionPlan.ActionHipPosition,
                            home.BedInteractionPlan.HeadToFootAxis),
                        Is.EqualTo(0f).Within(0.015f),
                        $"{clip} must keep the pelvis opposite the middle of the " +
                        "bed instead of sliding toward the pillow or foot end.");
                    AssertPosedVerticesClearMattress($"{clip} at {progress:P0}");
                    AssertPillowKeepsItsBaseAndThickness(pillow, pillowRest);
                    if (capture && nextCheckpoint < checkpoints.Length &&
                        progress >= checkpoints[nextCheckpoint])
                    {
                        AreaCaptureFixture.CaptureHomeBedFrame(
                            home,
                            $"{(entering ? 10 : 30)}-{clip}-{nextCheckpoint:00}");
                        nextCheckpoint++;
                    }
                    sampledFrames++;
                }

                Assert.That(home.AnimatedInteraction.Phase, Is.EqualTo(completedPhase));
                Assert.That(sampledFrames, Is.GreaterThan(4),
                    "The complete transition must expose intermediate posed frames.");
                if (fixedMotion)
                    Assert.That(sampledFrames, Is.GreaterThanOrEqualTo(frameCount),
                        "Motion review must include every authored frame, not sparse key poses.");
                if (capture) AreaCaptureFixture.CaptureHomeBedMotionFrame(
                    home, clip, (float)(Time.timeAsDouble - motionStartedAt));
            }
            finally
            {
                Time.captureDeltaTime = previousCaptureStep;
                if (capture) AreaCaptureFixture.CompleteHomeBedMotion(clip);
            }
            yield return null;
        }

        private IEnumerator ObserveSleepEntry()
        {
            float previousCaptureStep = Time.captureDeltaTime;
            Time.captureDeltaTime = 1f / 24f;
            double started = Time.timeAsDouble;
            float deadline = Time.realtimeSinceStartup + 60f;
            int sampled = 0, supportSamples = 0;
            Vector3 plantedRightGrip = default;
            var hero = (Player3DCharacterPresentation)home.Player.Visual;
            try
            {
                while (home.AnimatedInteraction.Phase == PlayerAnimatedInteractionPhase.Entering &&
                       Time.realtimeSinceStartup < deadline)
                {
                    yield return null;
                    if (home.AnimatedInteraction.Phase != PlayerAnimatedInteractionPhase.Entering) break;
                    float progress = home.AnimatedInteraction.ClipProgress;
                    AssertHandsClearActualBedding($"BedEnter at {progress:P1}");
                    if (CaptureSilentSleep && supportSamples == 0 && progress >= .685f)
                        CaptureSleepFrame("00b-brace");
                    if (progress >= .685f && progress <= .84f)
                    {
                        Vector3 grip = hero.Registry.Anchors.RightGrip.position;
                        if (supportSamples++ == 0) plantedRightGrip = grip;
                        // The authored 15 mm limit is checked before import. The
                        // runtime sweep allows 1 mm of interpolation reserve.
                        Assert.That(Vector3.Distance(grip, plantedRightGrip), Is.LessThanOrEqualTo(.016f),
                            $"The bearing palm must stay planted while the torso lowers onto the bed, at {progress:P1}.");
                    }
                    AreaCaptureFixture.CaptureHomeBedMotionFrame(home, "BedEnter", (float)(Time.timeAsDouble - started));
                    sampled++;
                }
                Assert.That(home.AnimatedInteraction.Phase, Is.EqualTo(PlayerAnimatedInteractionPhase.Looping));
                Assert.That(sampled, Is.GreaterThan(80), "The support sweep must sample the complete clip, including its recline.");
                Assert.That(supportSamples, Is.GreaterThan(10), "The recline support must be checked throughout its held interval.");
                Assert.That(home.Sleep.BedAudio.ContactCueCount, Is.GreaterThanOrEqualTo(5),
                    "Sitting, shifting weight and reclining must produce their own contact cues.");
                Assert.That(home.Sleep.BedAudio.ContactCueCount, Is.LessThanOrEqualTo(12),
                    "A held clip sample must not replay contact sounds every frame.");
            }
            finally
            {
                Time.captureDeltaTime = previousCaptureStep;
                AreaCaptureFixture.CompleteHomeBedMotion("BedEnter");
            }
        }

        private void AssertHandsClearActualBedding(string context)
        {
            var presentation = home.Player.Visual as Player3DCharacterPresentation;
            Assert.That(presentation, Is.Not.Null);
            HomeBedDeformableSurface mattress = FindBedSurface("Home Bed Mattress");
            Transform back = home.Room.Find("Home Sleeping Sofa Back");
            Assert.That(back, Is.Not.Null);
            Renderer backRenderer = back.GetComponentInChildren<Renderer>();
            Assert.That(backRenderer, Is.Not.Null);
            Bounds backInterior = backRenderer.bounds;
            backInterior.Expand(-.008f);
            bodyProbeRenderers.Clear();
            int inspected = 0;
            foreach (Player3DMeshBinding binding in presentation.Registry.MeshBindings)
            {
                string bone = binding?.BoneName;
                if (string.IsNullOrEmpty(bone) || !(bone.StartsWith("hand.", System.StringComparison.Ordinal) ||
                    bone.StartsWith("forearm.", System.StringComparison.Ordinal))) continue;
                Renderer renderer = binding.Renderer;
                if (renderer == null || !renderer.enabled || !renderer.gameObject.activeInHierarchy ||
                    !bodyProbeRenderers.Add(renderer) || !ReadPosedVertices(renderer)) continue;
                inspected++;
                foreach (Vector3 localVertex in bodyProbeVertices)
                {
                    Vector3 vertex = renderer.transform.TransformPoint(localVertex);
                    Assert.That(backInterior.Contains(vertex), Is.False,
                        $"{context}: {binding.MeshName} crosses the actual sofa back at {vertex:F3}.");
                    Vector2 local = mattress.WorldToLocalPlanar(vertex);
                    if (Mathf.Abs(local.x) >= mattress.SizeX * .5f - .015f ||
                        Mathf.Abs(local.y) >= mattress.SizeZ * .5f - .015f) continue;
                    float surface = home.BedSurface.GetSurfaceHeight(vertex);
                    Assert.That(vertex.y, Is.GreaterThanOrEqualTo(surface - .004f),
                        $"{context}: {binding.MeshName} penetrates the live bedding by {surface - vertex.y:F3}m at {vertex:F3}.");
                }
            }
            Assert.That(inspected, Is.GreaterThanOrEqualTo(4), "Both hands and forearms must participate in the contact sweep.");
        }

        private void AssertPosedVerticesClearMattress(
            string context,
            bool requireContact = false,
            float give = WakeBeddingGive)
        {
            var presentation = home.Player.Visual as Player3DCharacterPresentation;
            Assert.That(presentation, Is.Not.Null);
            bodyProbeRenderers.Clear();
            HomeBedDeformableSurface mattress = FindBedSurface("Home Bed Mattress");
            // Soft goods can give locally. Use the deepest permitted support
            // plane; the live contact/indent assertions check the held pose.
            float supportY = HomeInteriorWorldBuilder.BedMattressSurfaceHeight -
                HomeInteriorWorldBuilder.BedSleeperSinkDepth;
            float minimumY = supportY - give;
            float lowestBody = float.PositiveInfinity;
            string lowestBodyMesh = "none";
            foreach (Player3DMeshBinding binding in presentation.Registry.MeshBindings)
            {
                Renderer renderer = binding?.Renderer;
                if (renderer == null || !renderer.enabled ||
                    !renderer.gameObject.activeInHierarchy ||
                    !bodyProbeRenderers.Add(renderer))
                {
                    continue;
                }

                if (!ReadPosedVertices(renderer))
                {
                    continue;
                }

                float lowest = float.PositiveInfinity;
                float worldMinimum = float.PositiveInfinity;
                Vector3 lowestPoint = Vector3.zero;
                foreach (Vector3 localVertex in bodyProbeVertices)
                {
                    Vector3 vertex = renderer.transform.TransformPoint(localVertex);
                    worldMinimum = Mathf.Min(worldMinimum, vertex.y);
                    Vector2 mattressPoint = mattress.WorldToLocalPlanar(vertex);
                    const float edgeInset = 0.025f;
                    if (Mathf.Abs(mattressPoint.x) < mattress.SizeX * 0.5f - edgeInset &&
                        Mathf.Abs(mattressPoint.y) < mattress.SizeZ * 0.5f - edgeInset)
                    {
                        if (vertex.y < lowest)
                        {
                            lowest = vertex.y;
                            lowestPoint = vertex;
                        }
                    }
                }
                Assert.That(lowest, Is.GreaterThan(minimumY),
                    $"{context}: posed {binding.MeshName} reaches {lowest:F3} m " +
                    $"over the mattress at {lowestPoint:F3}, below its compressed " +
                    $"support limit at {minimumY:F3} m. Whole-mesh posed minimum=" +
                    $"{worldMinimum:F3}, renderer AABB minimum={renderer.bounds.min.y:F3}.");
                if (lowest < lowestBody)
                {
                    lowestBody = lowest;
                    lowestBodyMesh = binding.MeshName;
                }
            }
            if (requireContact)
            {
                Assert.That(lowestBody, Is.LessThan(supportY + 0.05f),
                    $"{context}: the lowest posed mesh over the mattress is " +
                    $"{lowestBodyMesh} at {lowestBody:F3} m, above the allowed " +
                    $"contact gap over its compressed support at {supportY:F3} m.");
            }
        }

        private bool ReadPosedVertices(Renderer renderer)
        {
            bodyProbeVertices.Clear();
            if (renderer is SkinnedMeshRenderer skinned)
            {
                bodyProbeMesh ??= new Mesh { name = "Home bed posed-body test probe" };
                bodyProbeMesh.Clear(false);
                skinned.BakeMesh(bodyProbeMesh, true);
                bodyProbeMesh.GetVertices(bodyProbeVertices);
            }
            else
            {
                MeshFilter filter = renderer.GetComponent<MeshFilter>();
                if (filter?.sharedMesh == null)
                {
                    return false;
                }
                filter.sharedMesh.GetVertices(bodyProbeVertices);
            }
            return bodyProbeVertices.Count > 0;
        }

        private static void AssertPillowHasVolume(
            HomeBedDeformableSurface pillow,
            Vector3[] rest)
        {
            float low = float.PositiveInfinity;
            float high = float.NegativeInfinity;
            for (int index = 0; index < pillow.TopVertexCount; index++)
            {
                low = Mathf.Min(low, rest[index].y);
                high = Mathf.Max(high, rest[index].y);
            }
            Assert.That(high - low, Is.GreaterThan(0.06f),
                "An unloaded pillow must have a visibly rounded crown and shoulders.");
            Assert.That(pillow.Thickness, Is.GreaterThanOrEqualTo(0.12f));
        }

        private void AssertPillowKeepsItsBaseAndThickness(
            HomeBedDeformableSurface pillow,
            Vector3[] rest)
        {
            Vector3[] current = pillow.Mesh.vertices;
            float maximumBaseMovement = 0f;
            for (int index = pillow.TopVertexCount; index < current.Length; index++)
            {
                maximumBaseMovement = Mathf.Max(maximumBaseMovement,
                    Vector3.Distance(current[index], rest[index]));
            }
            Assert.That(maximumBaseMovement, Is.LessThan(0.0001f),
                "Compression must keep the authored lower pillow shell seated.");
            float minimumThickness = float.PositiveInfinity;
            for (int index = 0; index < pillow.TopVertexCount; index++)
            {
                Vector3 vertex = current[index];
                // A closed lens intentionally tapers to a seam at its edge.
                if (Mathf.Abs(vertex.x) < pillow.SizeX * 0.35f &&
                    Mathf.Abs(vertex.z) < pillow.SizeZ * 0.35f)
                {
                    minimumThickness = Mathf.Min(minimumThickness,
                        vertex.y - pillow.SampleRestBottomHeight(vertex.x, vertex.z));
                }
            }
            Assert.That(minimumThickness, Is.InRange(0.012f, pillow.Thickness),
                "The loaded crown must retain stuffing above its lower shell.");
            HomeBedDeformableSurface mattress = FindBedSurface("Home Bed Mattress");
            Vector2 mattressPoint = mattress.WorldToLocalPlanar(pillow.transform.position);
            float mattressY = mattress.RestTopWorldY -
                home.BedSurface.MattressModel.SampleDepth(mattressPoint.x, mattressPoint.y);
            float pillowBottomY = pillow.transform.TransformPoint(
                new Vector3(0f, pillow.SampleRestBottomHeight(0f, 0f), 0f)).y;
            Assert.That(pillowBottomY, Is.LessThanOrEqualTo(mattressY + 0.003f),
                "The pillow's base must remain in contact with the mattress below it.");
        }

        private static float MaximumVertexDisplacement(Vector3[] rest, Vector3[] current)
        {
            Assert.That(current.Length, Is.EqualTo(rest.Length));
            float maximum = 0f;
            for (int index = 0; index < rest.Length; index++)
            {
                maximum = Mathf.Max(maximum, Vector3.Distance(rest[index], current[index]));
            }
            return maximum;
        }

        /// <summary>
        /// The complaint this exists for is "he sinks into the bed". Nothing
        /// grounds the rig while a contextual clip owns it, so the only proof
        /// is to look at where the visible meshes actually are.
        /// </summary>
        // Measure posed geometry: rotated AABBs extend below the boots even
        // when their real vertices remain supported. Bedding still allows the
        // same bounded compression as the Blender bed support validator.
        private const float SleepBeddingGive = 0.01f;
        private const float WakeBeddingGive = 0.03f;

        private void AssertBodyRestsOnMattress(
            HomeInteriorRoot home,
            string context,
            bool requireContact,
            float give)
        {
            Assert.That(home, Is.SameAs(this.home));
            AssertPosedVerticesClearMattress(context, requireContact, give);
        }

        private Vector3 AssertHeadRestsOnPillow(
            HomeInteriorRoot home)
        {
            Player3DCharacterPresentation presentation =
                home.Player.Visual as Player3DCharacterPresentation;
            Assert.That(presentation, Is.Not.Null);
            Assert.That(
                presentation.Registry.TryGetPart(
                    Player3DAnatomicalPart.Head,
                    out Player3DAnatomicalPartBinding head),
                Is.True);

            Assert.That(home.BedSurface, Is.Not.Null);
            HomeBedDeformableSurface pillow = FindBedSurface("Home Pillow");
            Vector3 supportPoint = new Vector3(0f, float.PositiveInfinity, 0f);
            int measuredMeshes = 0;
            foreach (Player3DMeshBinding binding in presentation.Registry.MeshBindings)
            {
                Renderer renderer = binding?.Renderer;
                if (renderer == null ||
                    (renderer != head.Renderer && binding.MeshName != "GEO_HairBack"))
                {
                    continue;
                }
                Assert.That(ReadPosedVertices(renderer), Is.True, binding.MeshName);
                Vector3 lowestPoint = new Vector3(0f, float.PositiveInfinity, 0f);
                foreach (Vector3 localVertex in bodyProbeVertices)
                {
                    Vector3 point = renderer.transform.TransformPoint(localVertex);
                    if (point.y < lowestPoint.y)
                    {
                        lowestPoint = point;
                    }
                }
                Assert.That(pillow.ContainsPlanar(lowestPoint), Is.True,
                    $"{binding.MeshName}'s posed underside at {lowestPoint:F3} " +
                    "must remain over the pillow footprint.");
                float liveHeight = home.BedSurface.GetSurfaceHeight(lowestPoint);
                Assert.That(lowestPoint.y, Is.GreaterThan(liveHeight - 0.03f),
                    $"{binding.MeshName}'s posed underside at {lowestPoint:F3} " +
                    $"must ride on its local deformed pillow at {liveHeight:F3} m; " +
                    $"renderer AABB minimum={renderer.bounds.min.y:F3} m.");
                if (lowestPoint.y < supportPoint.y)
                {
                    supportPoint = lowestPoint;
                }
                measuredMeshes++;
            }
            Assert.That(measuredMeshes, Is.EqualTo(2),
                "Both the actual head and back-of-head hair must carry the support check.");
            float supportHeight = home.BedSurface.GetSurfaceHeight(supportPoint);
            Assert.That(supportPoint.y, Is.LessThan(supportHeight + 0.03f),
                $"The head's lowest posed point at {supportPoint:F3} must rest on " +
                $"the local pillow at {supportHeight:F3} m without an air gap.");
            return supportPoint;
        }

        private static void AssertSleepingHeadToFootOrientation(
            HomeInteriorRoot home)
        {
            Player3DCharacterPresentation presentation =
                home.Player.Visual as Player3DCharacterPresentation;
            Assert.That(presentation, Is.Not.Null);
            Player3DBoneAnchors anchors =
                presentation.Registry.Anchors;
            Vector3 feet =
                (anchors.LeftFoot.position + anchors.RightFoot.position) *
                0.5f;
            Vector3 headToFeet = feet - anchors.Head.position;
            Vector3 headToFootAxis =
                home.BedInteractionPlan.HeadToFootAxis.normalized;

            Assert.That(
                Vector3.Dot(headToFeet.normalized, headToFootAxis),
                Is.GreaterThan(0.90f),
                "The sleeping 3D rig must put its head at the pillow end " +
                "and its feet at the open end of the bed.");
            Assert.That(
                Vector3.Dot(
                    anchors.Head.position - anchors.Pelvis.position,
                    headToFootAxis),
                Is.LessThan(-0.35f),
                "The sleeping head must remain headboard-side of the hips.");
            Assert.That(
                Vector3.Dot(
                    feet - anchors.Pelvis.position,
                    headToFootAxis),
                Is.GreaterThan(0.30f),
                "The sleeping feet must remain foot-side of the hips.");
        }

        private static void AssertSeatedOnDoorSideEdge(
            HomeInteriorRoot home)
        {
            Player3DCharacterPresentation presentation =
                home.Player.Visual as Player3DCharacterPresentation;
            Assert.That(presentation, Is.Not.Null);
            Player3DBoneAnchors anchors =
                presentation.Registry.Anchors;

            Assert.That(
                Vector3.Distance(
                    anchors.Pelvis.position,
                    home.BedInteractionPlan.SeatHipPosition),
                Is.LessThan(0.035f),
                "Wake must settle the pelvis on the door-side bed edge " +
                "before the standing phase begins.");
            Assert.That(
                anchors.Head.position.y,
                Is.GreaterThan(
                    anchors.Pelvis.position.y +
                    presentation.Registry.Metrics.CanonicalHeight * 0.33f),
                "The waypoint must present an upright seated body, not " +
                "slide the lying pose across the mattress.");
        }

        private IEnumerator WaitForSleepPhase(HomeSleepPhase phase)
        {
            bool sawBoots = false, sawPush = false;
            Vector3 planted = default;
            float initialChestHeight = 0f, lift = 0f;
            float deadline = Time.realtimeSinceStartup + (AreaCaptureFixture.CaptureHomeBedEnabled ? 45f :
                CaptureSilentSleep ? 12f : 5f);
            while (home.Sleep.Phase != phase && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
                if (home.AnimatedInteraction.Phase == PlayerAnimatedInteractionPhase.Exiting)
                {
                    float progress = home.AnimatedInteraction.ClipProgress;
                    AssertHandsClearActualBedding($"BedExit at {progress:P1}");
                    if (phase == HomeSleepPhase.Recovering && progress >= .115f && progress <= .21f)
                    {
                        var anchors = ((Player3DCharacterPresentation)home.Player.Visual).Registry.Anchors;
                        if (!sawPush)
                        {
                            planted = anchors.RightGrip.position;
                            initialChestHeight = anchors.Chest.position.y;
                            sawPush = true;
                            CaptureSleepFrame("02a-palm");
                        }
                        Assert.That(Vector3.Distance(planted, anchors.RightGrip.position), Is.LessThan(.016f),
                            $"The right palm must stay planted during the push at {progress:P1}.");
                        AssertWakeFraming(anchors.Head, anchors.RightGrip);
                        float rise = anchors.Chest.position.y - initialChestHeight;
                        if (lift < .12f && rise >= .12f) CaptureSleepFrame("02a-push");
                        lift = Mathf.Max(lift, rise);
                    }
                    if (phase == HomeSleepPhase.Recovering && progress >= .70f && progress <= .82f)
                    {
                        var anchors = ((Player3DCharacterPresentation)home.Player.Visual).Registry.Anchors;
                        AssertWakeFraming(anchors.Head, anchors.LeftGrip, anchors.RightGrip, anchors.LeftFoot, anchors.RightFoot);
                        if (!sawBoots) CaptureSleepFrame("02a-boots");
                        sawBoots = true;
                    }
                    AreaCaptureFixture.CaptureHomeBedMotionFrame(home, "BedExit", (float)Time.timeAsDouble);
                }
            }
            Assert.That(home.Sleep.Phase, Is.EqualTo(phase));
            if (phase == HomeSleepPhase.Recovering)
            {
                Assert.That(lift, Is.GreaterThan(.08f), "The chest must rise over the planted right palm.");
                Assert.That(sawBoots, Is.True);
            }
        }

        private void AssertSleepGameplayCamera()
        {
            if (!home.Sleep.IsActive)
            {
                Assert.That(home.CameraFollow.FixedPoseActive, Is.False);
                Assert.That(home.CameraFollow.FollowFieldOfView, Is.EqualTo(62f));
                return;
            }
            HomeCameraShot shot = home.FixedCamera.ActiveShot;
            Assert.That(Vector3.Distance(home.CameraFollow.FixedBasePosition, shot.Position),
                Is.LessThan(.001f));
            Assert.That(Quaternion.Angle(home.CameraFollow.FixedBaseRotation, shot.Rotation),
                Is.LessThan(.01f));
            Assert.That(home.CameraFollow.FixedBaseFieldOfView,
                Is.EqualTo(shot.FieldOfView).Within(.001f));
        }

        private static void AssertWakeFraming(params Transform[] anchors)
        {
            Camera camera = Camera.main;
            foreach (Transform anchor in anchors)
            {
                Vector3 point = camera.WorldToViewportPoint(anchor.position);
                Assert.That(point.z, Is.GreaterThan(camera.nearClipPlane));
                Assert.That(point.x, Is.InRange(.03f, .97f), anchor.name);
                Assert.That(point.y, Is.InRange(.03f, .97f), anchor.name);
            }
        }

        private void AssertSleepFaceCameraHeld(Player3DCharacterPresentation hero)
        {
            Assert.That(home.Sleep.IsCameraReturning, Is.False,
                "The first supported recovery stays focused before the camera returns while seated.");
            Assert.That(home.CameraFollow.FixedBaseFieldOfView, Is.InRange(38f - .01f, 42f + .01f));
            Vector3 toHead = hero.Registry.Anchors.Head.position - home.CameraFollow.FixedBasePosition;
            Assert.That(toHead.magnitude, Is.InRange(.65f, 1.35f),
                "Face focus must give the head and shoulders breathing room while tracking their movement.");
            Assert.That(Vector3.Angle(home.CameraFollow.FixedBaseRotation * Vector3.forward, toHead),
                Is.LessThan(15f), "The face stays near frame centre throughout the wake.");
            Vector3 toMouth = hero.Registry.Anchors.Mouth.position - home.CameraFollow.FixedBasePosition;
            Assert.That(Vector3.Angle(home.CameraFollow.FixedBaseRotation * Vector3.forward, toMouth),
                Is.LessThan(15f), "The registered face remains inside the close-up as the head rises.");
        }

        private static void AssertSleepTransformationSignal(AudioClip clip)
        {
            var samples = new float[clip.samples * clip.channels];
            Assert.That(clip.GetData(samples, 0), Is.True);
            // Separate late windows catch a long file with only an audible
            // first transient followed by a nearly silent exponential tail.
            foreach (float start in new[] { .2f, 1.2f, 2.2f, 3.2f })
            {
                int begin = Mathf.FloorToInt(start * clip.frequency) * clip.channels;
                int end = Mathf.Min(samples.Length, begin + clip.frequency * clip.channels / 2);
                double energy = 0d;
                for (int i = begin; i < end; i++) energy += samples[i] * samples[i];
                Assert.That(System.Math.Sqrt(energy / (end - begin)), Is.GreaterThan(.06d),
                    "The ominous texture must remain audible after " + start + " seconds.");
            }
        }

        private void AssertClosedBalcony()
        {
            Transform actor = home.Player.GameObject.transform;
            Vector3 saved = actor.position;
            Quaternion facing = actor.rotation;
            try
            {
                home.Player.Motor.Teleport(home.Room.TransformPoint(new Vector3(
                    4.25f, PlayerFactory.GroundedRootOffset, -.5f)));
                Physics.SyncTransforms();
                actor.GetComponent<CharacterController>().Move(home.Room.TransformDirection(Vector3.right * 1.4f));
                float localX = home.Room.InverseTransformPoint(actor.position).x;
                Assert.That(localX, Is.LessThan(4.85f), "The closed door stops the real hero capsule.");
            }
            finally
            {
                home.Player.Motor.Teleport(saved);
                actor.rotation = facing;
                Physics.SyncTransforms();
            }
        }

        private void AssertBalconySealWaitsForSafeReturn()
        {
            HomeBalconyCorruptionBarrier barrier = home.ApartmentDays.BalconyBarrier;
            Vector3 saved = home.Player.GameObject.transform.position;
            try
            {
                home.Player.Motor.Teleport(home.Room.TransformPoint(new Vector3(
                    5.6f, PlayerFactory.GroundedRootOffset, -.5f)));
                barrier.RefreshAppearance(7);
                Assert.That(barrier.IsSealPending, Is.True);
                Assert.That(barrier.IsSealed, Is.False, "A debug change cannot strand the hero outdoors.");
                Assert.That(barrier.DoorCollider.enabled, Is.False);
                home.Player.Motor.Teleport(home.Room.TransformPoint(new Vector3(
                    4.25f, PlayerFactory.GroundedRootOffset, -.5f)));
                barrier.RefreshAppearance(7);
                Assert.That(barrier.IsSealed, Is.True);
            }
            finally
            {
                barrier.RefreshAppearance(1);
                home.Player.Motor.Teleport(saved);
                Physics.SyncTransforms();
            }
        }

        private void CaptureBalconyBarrier()
        {
            if (!AreaCaptureFixture.CaptureHomeBedEnabled) return;
            Camera camera = Camera.main;
            Pose saved = new Pose(camera.transform.position, camera.transform.rotation);
            float fov = camera.fieldOfView;
            try
            {
                camera.transform.position = home.Room.TransformPoint(new Vector3(2.25f, 1.8f, -2.3f));
                Vector3 focus = home.Room.TransformPoint(new Vector3(4.98f, 1.18f, -.5f));
                camera.transform.rotation = Quaternion.LookRotation(focus - camera.transform.position);
                camera.fieldOfView = 58f;
                CaptureSleepFrame("03b-sealed-balcony");
            }
            finally { camera.transform.SetPositionAndRotation(saved.position, saved.rotation); camera.fieldOfView = fov; }
        }

        private void AssertSleepHeroCorruption(Player3DCharacterPresentation hero, GameObject initialHero)
        {
            Assert.That(home.Player.GameObject, Is.SameAs(initialHero),
                "The covered swap changes the same production hero, never a replacement body.");
            Assert.That(GameSessionState.HeroCorruptionLevel, Is.EqualTo(7));
            Assert.That(GameSessionState.HeroCorruptionDose,
                Is.GreaterThanOrEqualTo(HeroCorruptionRules.MinimumDoseForLevel(7)));
            Assert.That(hero.CorruptionAppearance.AppliedLevel, Is.EqualTo(7),
                "The maximum must already be applied while the contextual wake clip still owns the rig.");
            int changedSurfaces = 0;
            int longHairSurfaces = 0;
            var properties = new MaterialPropertyBlock();
            foreach (Player3DMeshBinding binding in hero.Registry.MeshBindings)
            {
                if (binding.Renderer is SkinnedMeshRenderer skin)
                {
                    int shape = CharacterJointDeformation.FindShape(skin.sharedMesh, "HeroCorruption");
                    if (shape >= 0)
                    {
                        Assert.That(skin.GetBlendShapeWeight(shape), Is.EqualTo(100f).Within(.01f),
                            binding.MeshName + " must use the maximum body shape before wake.");
                        changedSurfaces++;
                    }
                    int hairShape = CharacterJointDeformation.FindShape(skin.sharedMesh, "HeroHairLong");
                    if (hairShape >= 0)
                    {
                        Assert.That(skin.GetBlendShapeWeight(hairShape), Is.EqualTo(100f).Within(.01f));
                        longHairSurfaces++;
                    }
                }
                if (binding.MeshName == "CLO_JacketBody")
                {
                    binding.Renderer.GetPropertyBlock(properties);
                    Assert.That(properties.GetTexture("_BaseMap"), Is.SameAs(
                        Resources.Load<Texture2D>("Player/Corruption/Clothing7")),
                        "The waking hero must already wear the maximum authored grime/fraying atlas.");
                }
            }
            Assert.That(changedSurfaces, Is.GreaterThan(0));
            Assert.That(longHairSurfaces, Is.GreaterThan(0));
        }

        private void AssertNoBedAudioPlaying()
        {
            var bedClips = new HashSet<AudioClip>();
            foreach (RetroSfxId id in new[] { RetroSfxId.HomeSleepStartle, RetroSfxId.HomeBedCloth,
                RetroSfxId.HomeBedSettle, RetroSfxId.HomeBedCreak, RetroSfxId.HomeBedInhale,
                RetroSfxId.HomeBedExhale, RetroSfxId.HomeBedGasp })
                bedClips.Add(home.Audio.GetClip(id));
            foreach (AudioSource source in home.Audio.GetComponentsInChildren<AudioSource>())
                if (source.clip != null && bedClips.Contains(source.clip))
                    Assert.That(source.isPlaying, Is.False, "Completing/cancelling bed use releases every owned bed voice.");
        }

        private static void CaptureSleepFrame(string name)
        {
            if (CaptureSilentSleep)
            {
                Assert.That(AudioListener.volume, Is.Zero);
                AreaCaptureFixture.CaptureCurrentCamera(Camera.main, "HomeSleepSilent", name, 768, 432);
                return;
            }
            if (AreaCaptureFixture.CaptureHomeBedEnabled)
                AreaCaptureFixture.CaptureCurrentCamera(Camera.main, "HomeSleep", name);
        }

        private void CaptureSurrealClock()
        {
            if (!AreaCaptureFixture.CaptureHomeBedEnabled) return;
            Camera camera = Camera.main;
            Vector3 position = camera.transform.position;
            Quaternion rotation = camera.transform.rotation;
            float fov = camera.fieldOfView;
            try
            {
                Transform clock = home.AlarmClock.transform;
                camera.transform.position = clock.TransformPoint(new Vector3(0f, .10f, -.6f));
                camera.transform.rotation = Quaternion.LookRotation(clock.position - camera.transform.position);
                camera.fieldOfView = 40f;
                CaptureSleepFrame("03a-surreal-clock");
            }
            finally { camera.transform.SetPositionAndRotation(position, rotation); camera.fieldOfView = fov; }
        }

        private IEnumerator LoadHome()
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

            home = null;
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
            // Wardrobe keeps alternate anatomy and garment variants hidden.
            // The action must preserve that settled authored visibility.
            yield return null;
            rendererBaseline.Clear();
            foreach (Renderer renderer in home.Player.Visual.Renderers)
                rendererBaseline.Add(renderer, renderer.enabled);
        }

        private static IEnumerator WaitForActiveBed(
            HomeInteriorRoot home)
        {
            float deadline =
                Time.realtimeSinceStartup + 2f;
            while (!ReferenceEquals(
                       home.Player.Interactor
                           .ActiveInteractable,
                       home.Bed) &&
                   Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }

            Assert.That(
                home.Player.Interactor.ActiveInteractable,
                Is.SameAs(home.Bed));
        }

        private static void SetSceneTransitionStateForTest(bool value)
        {
            PropertyInfo property = typeof(SceneTransitionService).GetProperty(
                nameof(SceneTransitionService.IsTransitioning),
                BindingFlags.Public | BindingFlags.Static);
            Assert.That(property, Is.Not.Null);
            MethodInfo setter = property.GetSetMethod(true);
            Assert.That(setter, Is.Not.Null);
            setter.Invoke(null, new object[] { value });
        }

        private static IEnumerator WaitForPhase(
            HomeInteriorRoot home,
            PlayerAnimatedInteractionPhase expected)
        {
            float deadline =
                Time.realtimeSinceStartup + 3f;
            while (home.AnimatedInteraction.Phase != expected &&
                   Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }

            Assert.That(
                home.AnimatedInteraction.Phase,
                Is.EqualTo(expected));
        }

        private static IEnumerator WaitForAnimationFrame(
            HomeInteriorRoot home,
            int minimumFrame)
        {
            float deadline = Time.realtimeSinceStartup +
                (float)home.AnimatedInteraction.ExitDurationSeconds + 1f;
            while (home.AnimatedInteraction.FrameIndex < minimumFrame &&
                   home.AnimatedInteraction.Phase ==
                       PlayerAnimatedInteractionPhase.Exiting &&
                   Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }

            Assert.That(
                home.AnimatedInteraction.Phase,
                Is.EqualTo(PlayerAnimatedInteractionPhase.Exiting));
            Assert.That(
                home.AnimatedInteraction.FrameIndex,
                Is.GreaterThanOrEqualTo(minimumFrame));
        }

        private IEnumerator WaitForPhaseCompletion(
            HomeInteriorRoot home,
            PlayerAnimatedInteractionPhase expected)
        {
            PlayerAnimatedInteractionPhase activePhase =
                expected == PlayerAnimatedInteractionPhase.Looping
                    ? PlayerAnimatedInteractionPhase.Entering
                    : PlayerAnimatedInteractionPhase.Exiting;
            float deadline =
                Time.realtimeSinceStartup + 3f;
            while (home.AnimatedInteraction.Phase != expected &&
                   Time.realtimeSinceStartup < deadline)
            {
                Assert.That(
                    home.AnimatedInteraction.Phase,
                    Is.EqualTo(activePhase));
                AssertContinuous3DPresentation(
                    home,
                    activePhase ==
                        PlayerAnimatedInteractionPhase.Entering
                        ? "BedEnter"
                        : "BedExit");
                yield return null;
            }

            Assert.That(
                home.AnimatedInteraction.Phase,
                Is.EqualTo(expected));
            if (expected != PlayerAnimatedInteractionPhase.Idle)
            {
                AssertContinuous3DPresentation(
                    home,
                    "BedSleepLoop");
            }
        }

        private void AssertGuidedApproachPresentation(
            HomeInteriorRoot home)
        {
            Assert.That(
                home.AnimatedInteraction.Phase,
                Is.EqualTo(
                    PlayerAnimatedInteractionPhase.Positioning));
            Assert.That(home.Player.ContactShadow.enabled, Is.True);
            AssertRigRendererState(home, true);
            Assert.That(
                ((IPlayerClipPresentation)home.Player.Visual)
                    .IsClipActive,
                Is.False);
        }

        private void AssertContinuous3DPresentation(
            HomeInteriorRoot home,
            string expectedClip)
        {
            Assert.That(home.Player.ContactShadow.enabled, Is.True);
            AssertRigRendererState(home, true);
            IPlayerClipPresentation clips =
                (IPlayerClipPresentation)home.Player.Visual;
            Assert.That(clips.IsClipActive, Is.True);
            Assert.That(clips.ActiveClipName, Is.EqualTo(expectedClip));
        }

        private static void AssertBoundedGuidedStep(
            Vector3 previous,
            Vector3 current,
            Vector3 target,
            float deltaTime)
        {
            float step = PlanarDistance(previous, current);
            Assert.That(
                step,
                Is.LessThanOrEqualTo(
                    GuidedMoveSpeed * Mathf.Max(0f, deltaTime) +
                    0.005f),
                "The authored approach must advance by a bounded walk " +
                "step instead of teleporting.");
            Assert.That(
                PlanarDistance(current, target),
                Is.LessThanOrEqualTo(
                    PlanarDistance(previous, target) + 0.001f));
        }

        private static void AssertOnGuidedSegment(
            Vector3 start,
            Vector3 end,
            Vector3 current)
        {
            start.y = 0f;
            end.y = 0f;
            current.y = 0f;
            Vector3 segment = end - start;
            float progress = Vector3.Dot(
                current - start,
                segment) / segment.sqrMagnitude;
            Vector3 closest = start +
                segment * Mathf.Clamp01(progress);
            Assert.That(progress, Is.InRange(-0.01f, 1.01f));
            Assert.That(
                Vector3.Distance(current, closest),
                Is.LessThan(0.01f),
                "Movement input must not steer the player away from the " +
                "authored entry segment.");
        }

        private static void AssertExactPose(
            Transform root,
            Vector3 expectedPosition,
            Quaternion expectedRotation)
        {
            Assert.That(
                Vector3.Distance(root.position, expectedPosition),
                Is.LessThan(0.001f));
            Assert.That(
                Quaternion.Angle(root.rotation, expectedRotation),
                Is.LessThan(0.001f));
        }

        private static void AssertPlanarPosition(
            Vector3 actual,
            Vector3 expected)
        {
            Assert.That(
                PlanarDistance(actual, expected),
                Is.LessThan(0.001f));
        }

        private void AssertRigRendererState(
            HomeInteriorRoot home,
            bool expected)
        {
            for (int index = 0;
                 index < home.Player.Visual.Renderers.Count;
                 index++)
            {
                Renderer renderer = home.Player.Visual.Renderers[index];
                Assert.That(rendererBaseline.TryGetValue(renderer, out bool baseline), Is.True,
                    $"The rig gained an unregistered renderer '{renderer.name}'.");
                Assert.That(renderer.enabled, Is.EqualTo(expected && baseline),
                    $"Rig renderer '{renderer.name}' changed its authored visibility.");
            }
        }

        private static float PlanarDistance(
            Vector3 first,
            Vector3 second)
        {
            first.y = 0f;
            second.y = 0f;
            return Vector3.Distance(first, second);
        }
    }
}
