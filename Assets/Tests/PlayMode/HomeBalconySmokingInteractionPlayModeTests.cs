using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.TestTools.Utils;

namespace BarPromenade.Tests.PlayMode
{
    public sealed class HomeBalconySmokingInteractionPlayModeTests
    {
        private const float TimeoutSeconds = 15f;
        private const float GuidedMoveSpeed = 2.6f;
        private const float GuidedStartOffset = 0.42f;
        private float previousTimeScale;
        private bool previousInputFocus;
        private HomeInteriorRoot home;
        private InputTestFixture inputFixture;
        private Keyboard keyboard;
        private bool[] initialRendererStates;
        private Quaternion lightingReturnCameraRotation;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            previousTimeScale = Time.timeScale;
            previousInputFocus = GameCursor.ApplicationFocused;
            Time.timeScale = 1f;
            inputFixture = new InputTestFixture();
            inputFixture.Setup();
            keyboard = InputSystem.AddDevice<Keyboard>();
            GameSessionState.EnterHome();
            GameSessionState.ResetDrinkingState();
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Time.timeScale = previousTimeScale;
            Scene homeScene =
                SceneManager.GetSceneByName(
                    SceneIds.HomeInterior);
            if (homeScene.IsValid() && homeScene.isLoaded)
            {
                Scene cleanup =
                    SceneManager.CreateScene(
                        "Home Smoking Test Cleanup");
                SceneManager.SetActiveScene(cleanup);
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
            GameInput.HandleApplicationFocus(previousInputFocus);

            GameSessionState.ResetDrinkingState();
            yield return null;
        }

        [UnityTest]
        [PrebuildSetup(typeof(HomeBalconyAssetsSetup))]
        public IEnumerator Smoking_SynchronizesFoleyThumbLipsAndVolumetricExhale()
        {
            yield return BeginLightingTest();
            Time.timeScale = 1f;
            var visual = (Player3DCharacterPresentation)home.Player.Visual;
            var face = (SkinnedMeshRenderer)visual.Registry.FaceAtlas.Renderer;
            int purse = face.sharedMesh.GetBlendShapeIndex("Face.Purse");
            Assert.That(purse, Is.GreaterThanOrEqualTo(0));
            NpcHandPose hands = visual.Registry.GetComponent<NpcHandPose>();
            var left = hands.Hands.Single(hand => hand.IsLeft);
            var thumb = left.Renderers.Single(part => part.name == "GEO_Thumb.L");
            int thumbCurl = CharacterJointDeformation.FindShape(thumb.sharedMesh, hands.ShapeName);

            yield return WaitForPresentedSmokingMoment(() => home.AnimatedInteraction.ClipProgress >= .245f);
            Assert.That(home.Smoking.LightingCueCount, Is.EqualTo(1), "The pack rustles once as it leaves the jacket.");
            yield return WaitForPresentedSmokingMoment(() => home.AnimatedInteraction.ClipProgress >= .399f);
            Assert.That(home.Smoking.LightingCueCount, Is.EqualTo(2), "The cigarette clears the pack with its own cue.");
            yield return WaitForPresentedSmokingMoment(() => home.AnimatedInteraction.ClipProgress >= .55f);
            Camera camera = Camera.main;
            Transform mouth = visual.Registry.Anchors.Mouth;
            float cameraBeforeLighting = Vector3.Distance(camera.transform.position, mouth.position);
            yield return WaitForPresentedSmokingMoment(() => home.AnimatedInteraction.ClipProgress >= .683f);
            float readyThumb = thumb.GetBlendShapeWeight(thumbCurl);
            float readyLips = face.GetBlendShapeWeight(purse);
            float fingers = hands.LeftGripWeight;

            yield return WaitForPresentedSmokingMoment(() => home.AnimatedInteraction.ClipProgress >= .716f);
            Assert.That(home.Smoking.LightingCueCount, Is.EqualTo(3));
            Assert.That(home.Smoking.LighterSparkVisible, Is.True);
            Assert.That(home.Smoking.IsCigaretteLit, Is.False);
            Assert.That(thumb.GetBlendShapeWeight(thumbCurl), Is.GreaterThan(readyThumb + 20f));
            Assert.That(hands.LeftGripWeight, Is.EqualTo(fingers).Within(.01f), "Only the thumb works the wheel.");
            Assert.That(face.GetBlendShapeWeight(purse), Is.GreaterThan(readyLips + 10f));
            AssertLightingVoice(RetroSfxId.BalconyLighterStrike, left.GripSocket.position);
            AreaCaptureFixture.CaptureCurrentCamera(Camera.main, "BalconySmokingVolumes", "01-spark");

            yield return WaitForPresentedSmokingMoment(() => home.AnimatedInteraction.ClipProgress >= .767f);
            Assert.That(thumb.GetBlendShapeWeight(thumbCurl), Is.EqualTo(readyThumb).Within(6f));
            Assert.That(face.GetBlendShapeWeight(purse), Is.LessThan(55f));
            Assert.That(home.Smoking.LightingCueCount, Is.EqualTo(3));
            yield return WaitForPresentedSmokingMoment(() => home.AnimatedInteraction.ClipProgress >= .824f);
            Assert.That(home.Smoking.LightingCueCount, Is.EqualTo(4));
            Assert.That(home.Smoking.LighterFlameVisible && home.Smoking.IsCigaretteLit, Is.True);
            Assert.That(thumb.GetBlendShapeWeight(thumbCurl), Is.GreaterThan(readyThumb + 20f));
            Assert.That(face.GetBlendShapeWeight(purse), Is.GreaterThan(90f));
            AssertLightingVoice(RetroSfxId.BalconyLighterIgnite, left.GripSocket.position);
            AssertLipContact();
            float cameraAtIgnition = Vector3.Distance(camera.transform.position, mouth.position);
            Assert.That(cameraAtIgnition, Is.LessThan(cameraBeforeLighting - .20f));
            AssertVisiblePaper(mouth, "Lips in the ignition close-up");
            AssertVisiblePaper(left.GripSocket.Find("BalconyLighter(Clone)/LighterFlame"), "Flame in the ignition close-up");
            AreaCaptureFixture.CaptureCurrentCamera(camera, "BalconySmokingVolumes", "02-ignition");

            var exhale = home.Smoking.ExhaleEffect;
            yield return WaitForPresentedSmokingMoment(() => exhale.ManualBurstCount == 1 &&
                home.AnimatedInteraction.NestedLoopActionClipProgress >= .318f);
            Assert.That(Vector3.Distance(camera.transform.position, mouth.position), Is.GreaterThan(cameraAtIgnition + .20f));
            Vector3 launchOrigin = exhale.Particles.transform.position;
            Vector3 launchAxis = exhale.Particles.transform.forward;
            var plume = new ParticleSystem.Particle[HomeBalconySmokingExhaleEffect.MaximumParticles];
            int count = exhale.Particles.GetParticles(plume);
            Assert.That(count, Is.EqualTo(6));
            for (int i = 0; i < count; i++)
            {
                Assert.That(Vector3.Dot(plume[i].velocity.normalized, launchAxis), Is.GreaterThan(.93f),
                    "Fresh smoke follows the mouth axis before the wind bends the plume.");
                Assert.That(plume[i].GetCurrentSize(exhale.Particles), Is.LessThan(.052f));
            }
            AreaCaptureFixture.CaptureCurrentCamera(camera, "BalconySmokingVolumes", "03-initial-jet");

            yield return WaitForPresentedSmokingMoment(() => home.Smoking.ExhaleEffect.ManualBurstCount == 1 &&
                home.AnimatedInteraction.NestedLoopActionClipProgress >= .57f);
            Assert.That(home.Smoking.LightingCueCount, Is.EqualTo(4));
            Assert.That(exhale.SmokeRenderer.sharedMaterial, Is.SameAs(CityNightResources.BalconySmokeMaterial));
            Assert.That(exhale.SmokeRenderer.renderMode, Is.EqualTo(ParticleSystemRenderMode.Mesh));
            AssertExhalePresentation();
            count = exhale.Particles.GetParticles(plume);
            float travelled = 0f;
            for (int i = 0; i < count; i++)
            {
                travelled = Mathf.Max(travelled, Vector3.Dot(plume[i].position - launchOrigin, launchAxis));
                Assert.That(plume[i].GetCurrentSize(exhale.Particles), Is.LessThan(.077f));
            }
            Assert.That(travelled, Is.GreaterThan(.14f), "The leading puff keeps moving away from the mouth.");
            AreaCaptureFixture.CaptureCurrentCamera(camera, "BalconySmokingVolumes", "04-exhale-volume");
            home.Smoking.enabled = false;
            Assert.That(exhale.Particles.particleCount, Is.Zero);
            Assert.That(visual.HasContextualFacialExpression, Is.False);
        }

        private static void AssertLightingVoice(RetroSfxId cue, Vector3 hand)
        {
            string clip = "RetroSfx_" + cue;
            var voice = RetroAudioService.Instance.GetComponentsInChildren<AudioSource>()
                .Single(source => source.clip != null && source.clip.name == clip);
            Assert.That(voice.spatialBlend, Is.GreaterThan(.7f));
            Assert.That(Vector3.Distance(voice.transform.position, hand), Is.LessThan(.14f));
        }

        private IEnumerator BeginLightingTest()
        {
            GameSessionState.BeginNewGame("balcony-smoking");
            Assert.That(GameSessionState.TryStartGameTimeAt(12 * 60), Is.True);
            GameSessionState.PrepareHomeArrival(HomeArrivalKind.Normal);
            GameSessionState.EnterHome();
            yield return LoadHome();
            home.Player.Motor.Teleport(home.transform.TransformPoint(home.SmokingPlan.EntryRootPosition));
            home.Player.GameObject.transform.rotation = home.transform.rotation * home.SmokingPlan.EntryRotation;
            Physics.SyncTransforms();
            yield return WaitForActiveSmoking();
            lightingReturnCameraRotation = home.CameraFollow.FixedBaseRotation;
            Assert.That(home.Smoking.BeginInteraction(), Is.True);
            yield return WaitForAnimatedPhase(PlayerAnimatedInteractionPhase.Entering);
        }

        [UnityTest]
        [PrebuildSetup(typeof(HomeBalconyAssetsSetup))]
        public IEnumerator Smoking_LightsAndDrawsWithLipContactThenBurnsToSafeExit()
        {
            yield return BeginLightingTest();
            Quaternion balconyRotation = lightingReturnCameraRotation;
            Time.timeScale = 2f;
            yield return WaitForPresentedSmokingMoment(() => home.AnimatedInteraction.ClipProgress >= .248f);
            Assert.That(home.Smoking.PackVisible, Is.True);
            AssertPalmSizedProp("BalconyCigarettePack", "PackBody", .074f);
            AssertRelaxedLeftWrist("BalconyCigarettePack", .004f);
            Assert.That(home.Smoking.CigaretteProp.activeSelf, Is.True);
            Assert.That(Vector3.Distance(home.Smoking.FilterEnd, home.Smoking.PackedFilter.position), Is.LessThan(.003f));
            AreaCaptureFixture.CaptureCurrentCamera(Camera.main, "BalconySmoking", "01-pack", 1280, 720);
            yield return WaitForPresentedSmokingMoment(() => home.AnimatedInteraction.ClipProgress >= .393f);
            Assert.That(home.Smoking.PackVisible && home.Smoking.CigaretteProp.activeSelf, Is.True);
            Assert.That(home.Smoking.IsCigaretteLit, Is.False);
            Assert.That(Vector3.Dot(home.Smoking.FilterEnd - home.Smoking.PackedFilter.position, Vector3.up),
                Is.InRange(.025f, .102f), "The filter must rise out of the open pack while still above the slot.");
            AreaCaptureFixture.CaptureCurrentCamera(Camera.main, "BalconySmoking", "02-extract", 1280, 720);
            yield return WaitForPresentedSmokingMoment(() => home.AnimatedInteraction.ClipProgress >= .475f);
            yield return AssertGentleHandLift(() => home.AnimatedInteraction.ClipProgress,
                HomeBalconySmokingTimeline.EnterDurationSeconds, .625f);
            Time.timeScale = 1f;
            yield return WaitForPresentedSmokingMoment(() => home.AnimatedInteraction.ClipProgress >= .719f);
            Assert.That(home.Smoking.LighterVisible, Is.True);
            AssertPalmSizedProp("BalconyLighter", "LighterBody", .054f);
            AssertRelaxedLeftWrist("BalconyLighter", .023f);
            Assert.That(home.Smoking.LighterSparkVisible, Is.True);
            Assert.That(home.Smoking.LighterFlameVisible, Is.False);
            Assert.That(home.Smoking.IsCigaretteLit, Is.False);
            AreaCaptureFixture.CaptureCurrentCamera(Camera.main, "BalconySmoking", "03-first-spark", 1280, 720);
            Time.timeScale = 2f;
            yield return WaitForPresentedSmokingMoment(() => home.AnimatedInteraction.ClipProgress >= .765f);
            Assert.That(home.Smoking.LighterFlameVisible || home.Smoking.IsCigaretteLit, Is.False);
            yield return WaitForPresentedSmokingMoment(() => home.AnimatedInteraction.ClipProgress >= .85f);
            Assert.That(home.Smoking.LighterFlameVisible && home.Smoking.IsCigaretteLit, Is.True);
            AssertPalmSizedProp("BalconyLighter", "LighterBody", .054f);
            AssertRelaxedLeftWrist("BalconyLighter", .023f);
            AssertLipContact();
            AreaCaptureFixture.CaptureCurrentCamera(Camera.main, "BalconySmoking", "04-retry-lit", 1280, 720);
            yield return WaitForPhaseCompletion(PlayerAnimatedInteractionPhase.Looping);
            Assert.That(home.Smoking.ExhaleEffect.ManualBurstCount, Is.Zero);
            yield return WaitForPresentedSmokingMoment(() =>
                home.Smoking.ExhaleEffect.ManualBurstCount == 1 &&
                home.AnimatedInteraction.NestedLoopActionClipProgress >= .42f);
            AssertExhalePresentation();
            AreaCaptureFixture.CaptureCurrentCamera(Camera.main, "BalconySmoking", "05-first-exhale", 1280, 720);
            Time.timeScale = 1f;
            Assert.That(home.Smoking.ExhaleEffect.ManualBurstCount, Is.EqualTo(1));

            Mouse mouse = InputSystem.AddDevice<Mouse>();
            mouse.MakeCurrent();
            GameInput.HandleApplicationFocus(true);
            yield return null;
            yield return null;
            yield return null;
            inputFixture.Set(mouse.delta, new Vector2(900f, 500f), queueEventOnly: true);
            yield return new WaitUntil(() => SmokingLookOffset().x > 7.8f, System.TimeSpan.FromSeconds(3),
                () => Assert.Fail("Mouse movement did not turn the smoking camera."));
            Vector2 look = SmokingLookOffset();
            Assert.That(look.x, Is.InRange(7.8f, HomeBalconySmokingInteraction.MaximumLookYaw + .01f));
            Assert.That(-look.y, Is.InRange(4.8f, HomeBalconySmokingInteraction.MaximumLookPitch + .01f));

            inputFixture.Press(keyboard.leftAltKey, queueEventOnly: true);
            yield return null;
            yield return null;
            inputFixture.Set(mouse.delta, new Vector2(-900f, -500f), queueEventOnly: true);
            yield return null;
            yield return null;
            Assert.That(SmokingLookOffset().x, Is.GreaterThan(7.8f), "Alt must leave the cursor available to the exit prompt.");
            inputFixture.Release(keyboard.leftAltKey, queueEventOnly: true);
            for (int frame = 0; frame < 4; frame++) yield return null;

            inputFixture.Set(mouse.delta, new Vector2(-900f, -500f), queueEventOnly: true);
            yield return new WaitUntil(() => SmokingLookOffset().x < -7.8f, System.TimeSpan.FromSeconds(3),
                () => Assert.Fail("Mouse movement did not turn the smoking camera the other way."));
            look = SmokingLookOffset();
            Assert.That(-look.x, Is.InRange(7.8f, HomeBalconySmokingInteraction.MaximumLookYaw + .01f));
            Assert.That(look.y, Is.InRange(4.8f, HomeBalconySmokingInteraction.MaximumLookPitch + .01f));
            inputFixture.Set(mouse.delta, new Vector2(8f, 5f) / .12f, queueEventOnly: true);

            Transform paper = home.Smoking.CigaretteProp.transform.Find("Paper");
            float earlyLength = GetLocalMeshSize(paper).y;
            Assert.That(earlyLength, Is.GreaterThan(.056f));
            AssertCigaretteGeometry();

            Time.timeScale = 2f;
            yield return WaitForPresentedSmokingMoment(() => home.Smoking.ActiveDrawDuration > 0f);
            yield return AssertGentleHandLift(() => home.AnimatedInteraction.NestedLoopActionClipProgress,
                home.Smoking.ActiveDrawDuration, .47f);
            yield return WaitForPresentedSmokingMoment(IsAtSmokingInhale);
            AssertLipContact();
            float firstDrawDuration = home.Smoking.ActiveDrawDuration;
            Assert.That(home.Smoking.ExhaleEffect.ManualBurstCount, Is.EqualTo(1));
            yield return WaitForPresentedSmokingMoment(() =>
                home.Smoking.ExhaleEffect.ManualBurstCount == 2 &&
                home.AnimatedInteraction.NestedLoopActionClipProgress >= .42f);
            AssertExhalePresentation();
            yield return WaitForPresentedSmokingMoment(() => !home.AnimatedInteraction.IsNestedLoopActionActive);
            yield return WaitForPresentedSmokingMoment(IsAtSmokingInhale);
            AssertLipContact();
            Assert.That(home.Smoking.ActiveDrawDuration, Is.Not.EqualTo(firstDrawDuration));
            Assert.That(home.Smoking.ExhaleEffect.ManualBurstCount, Is.EqualTo(2));
            float earlyProfileLength = GetLocalMeshSize(paper).y;
            AssertVisiblePaper(paper, "early draw");
            AreaCaptureFixture.CaptureCurrentCamera(Camera.main, "BalconySmoking", "06-deep-draw", 1280, 720);
            yield return WaitForPresentedSmokingMoment(() => home.Smoking.AshFlickCount == 1);
            AssertExitFlickOverAshtray(AssertPermanentAshtray());
            AssertVisibleAshFlecks();
            yield return new WaitForSeconds(.065f);
            AreaCaptureFixture.CaptureCurrentCamera(Camera.main, "BalconySmoking", "07-ash-flick", 1280, 720);

            Time.timeScale = 12f;
            yield return WaitForPresentedSmokingMoment(() => home.Smoking.Timeline.CigaretteBurnProgress >= .48f);
            Time.timeScale = 1f;
            float halfwayLength = GetLocalMeshSize(paper).y;
            Assert.That(halfwayLength, Is.InRange(.030f, .036f));
            AssertCigaretteGeometry();
            Assert.That(home.Smoking.ExitQueued, Is.False);

            Time.timeScale = 8f;
            yield return WaitForPresentedSmokingMoment(() => home.Smoking.Timeline.CigaretteBurnProgress >= .78f);
            Time.timeScale = 1f;
            Assert.That(home.Smoking.AshFlickCount, Is.GreaterThanOrEqualTo(2));
            yield return WaitForPresentedSmokingMoment(IsAtSmokingInhale);
            Assert.That(GetLocalMeshSize(paper).y, Is.LessThan(earlyProfileLength * .5f));
            AssertLipContact();
            AreaCaptureFixture.CaptureCurrentCamera(Camera.main, "BalconySmoking", "08-late-draw", 1280, 720);

            Time.timeScale = 12f;
            yield return new WaitUntil(() => home.AnimatedInteraction.Phase == PlayerAnimatedInteractionPhase.Exiting,
                System.TimeSpan.FromSeconds(20), () => Assert.Fail("An exhausted cigarette must exit through the authored flick."));
            Time.timeScale = 1f;
            Assert.That(home.Smoking.ExitQueued, Is.True);
            Assert.That(home.Smoking.Timeline.CigaretteBurnProgress, Is.EqualTo(1f));
            Assert.That(GetLocalMeshSize(paper).y, Is.EqualTo(HomeBalconySmokingInteraction.CigaretteStubPaperLength).Within(.0001f));
            AssertCigaretteGeometry();

            int ashFlicksBeforeExit = home.Smoking.AshFlickCount;
            yield return WaitForPresentedSmokingMoment(() => home.Smoking.AshFlickCount == ashFlicksBeforeExit + 1);
            AssertVisibleAshFlecks();
            AssertExitFlickOverAshtray(AssertPermanentAshtray());
            yield return new WaitForSeconds(.065f);
            AreaCaptureFixture.CaptureCurrentCamera(Camera.main, "BalconySmoking", "09-final-ash", 1280, 720);
            yield return WaitForCigaretteVisibility(false, PlayerAnimatedInteractionPhase.Exiting);
            AssertExitFlickOverAshtray(AssertPermanentAshtray());
            yield return WaitForPhaseCompletion(PlayerAnimatedInteractionPhase.Idle);
            Assert.That(home.Player.Motor.InputEnabled, Is.True);
            Assert.That(Quaternion.Angle(home.CameraFollow.FixedBaseRotation, balconyRotation), Is.LessThan(.01f));
            Assert.That(GetLocalMeshSize(paper).y, Is.EqualTo(HomeBalconySmokingInteraction.CigarettePaperLength).Within(.0001f));
        }

        private void AssertVisibleAshFlecks()
        {
            ParticleSystem ash = home.Smoking.AshParticles;
            var rendered = ash.GetComponent<ParticleSystemRenderer>();
            Assert.That(rendered.renderMode, Is.EqualTo(ParticleSystemRenderMode.Mesh));
            var samples = new ParticleSystem.Particle[ash.main.maxParticles];
            int count = ash.GetParticles(samples);
            Assert.That(count, Is.GreaterThan(0), "A flick should release visible fragments before they land.");
            for (int index = 0; index < count; index++)
            {
                Vector3 viewport = Camera.main.WorldToViewportPoint(samples[index].position);
                Assert.That(samples[index].velocity.y, Is.LessThan(0f), "Ash falls as it leaves the burning tip.");
                Assert.That(viewport.x, Is.InRange(0f, 1f));
                Assert.That(viewport.y, Is.InRange(0f, 1f));
                Assert.That(viewport.z, Is.GreaterThan(Camera.main.nearClipPlane));
            }
        }

        private bool IsAtSmokingInhale() =>
            home.AnimatedInteraction.NestedLoopActionPhase == PlayerAnimatedInteractionPhase.Entering &&
            home.AnimatedInteraction.NestedLoopActionClipProgress is >= .54f and <= .675f;

        private IEnumerator AssertGentleHandLift(System.Func<float> progress, float duration, float contactProgress)
        {
            float previousTime = progress();
            Vector3 previous = home.Smoking.FilterEnd;
            float peakSpeed = 0f;
            float deadline = Time.realtimeSinceStartup + 8f;
            while (previousTime < contactProgress && Time.realtimeSinceStartup < deadline)
            {
                yield return new WaitForFixedUpdate();
                float currentTime = progress();
                float seconds = (currentTime - previousTime) * duration;
                if (seconds <= .0001f) continue;
                Vector3 current = home.Smoking.FilterEnd;
                peakSpeed = Mathf.Max(peakSpeed, Vector3.Distance(previous, current) / seconds);
                previous = current;
                previousTime = currentTime;
            }
            Assert.That(previousTime, Is.GreaterThanOrEqualTo(contactProgress));
            Assert.That(peakSpeed, Is.LessThan(1.15f), "The filter must approach the lips without a fast wrist swing.");
        }

        private void AssertLipContact()
        {
            var hero = (Player3DCharacterPresentation)home.Player.Visual;
            Transform mouth = hero.Registry.Anchors.Mouth;
            Vector3 insertion = mouth.position - home.Smoking.FilterEnd;
            Assert.That(Vector3.Dot(insertion, mouth.up), Is.GreaterThan(.002f), "The filter must pass the lip anchor.");
            Assert.That(Vector3.Distance(insertion, mouth.up * HomeBalconySmokingInteraction.FilterInsertionDepth),
                Is.LessThan(.008f), "The end of the filter must stay centred between the lips.");
            Assert.That(Vector3.Dot(home.Smoking.CigaretteProp.transform.up, mouth.up), Is.GreaterThan(.80f));
            Assert.That(hero.HasContextualFacialExpression, Is.True);
        }

        private void AssertExhalePresentation()
        {
            AssertContinuous3DPresentation(HomeBalconySmokingInteraction.ExhaleClip);
            HomeBalconySmokingExhaleEffect exhale = home.Smoking.ExhaleEffect;
            Assert.That(Vector3.Distance(exhale.MouthAnchor.position, home.Smoking.FilterEnd), Is.GreaterThan(.15f));
            Assert.That(exhale.Particles.particleCount, Is.InRange(12, HomeBalconySmokingExhaleEffect.BurstParticleCount));
            AssertExhaleParticleMotion(exhale);
        }

        private static IEnumerator WaitForPresentedSmokingMoment(System.Func<bool> condition)
        {
            float deadline = Time.realtimeSinceStartup + 20f;
            do
            {
                // Fixed-update continuations observe the previous frame after its late rig contacts.
                yield return new WaitForFixedUpdate();
            }
            while (!condition() && Time.realtimeSinceStartup < deadline);
            Assert.That(condition(), Is.True, "The smoking moment was not presented.");
        }

        private void AssertPalmSizedProp(string rootName, string bodyName, float bodyHeight)
        {
            var presentation = (Player3DCharacterPresentation)home.Player.Visual;
            Transform grip = presentation.Registry.Anchors.LeftGrip;
            var prop = grip.Find(rootName + "(Clone)");
            Assert.That(prop, Is.Not.Null);
            Vector3 vertical = prop.Find("SOCKET_Top").position - prop.Find("SOCKET_Grip").position;
            Assert.That(Vector3.Dot(vertical.normalized, Vector3.up), Is.GreaterThan(.985f),
                "The prop must stay upright in the hand.");
            Transform body = prop.Find(bodyName);
            Assert.That(body, Is.Not.Null);
            Vector3 bounds = body.GetComponent<MeshFilter>().sharedMesh.bounds.size;
            Vector3 extent = new Vector3(
                body.TransformVector(Vector3.right * bounds.x).magnitude,
                body.TransformVector(Vector3.up * bounds.y).magnitude,
                body.TransformVector(Vector3.forward * bounds.z).magnitude);
            Assert.That(Mathf.Max(extent.x, extent.y, extent.z), Is.EqualTo(bodyHeight).Within(.004f));
        }

        private void AssertRelaxedLeftWrist(string rootName, float contactTolerance)
        {
            var hero = (Player3DCharacterPresentation)home.Player.Visual;
            var hands = hero.Registry.GetComponent<NpcHandPose>();
            Assert.That(hero.Registry.TryGetPart(Player3DAnatomicalPart.LeftForearm, out var forearm), Is.True);
            Assert.That(hero.Registry.TryGetPart(Player3DAnatomicalPart.LeftHand, out var wrist), Is.True);
            Vector3 forearmAxis = (wrist.Bone.position - forearm.Bone.position).normalized;
            Assert.That(Vector3.Dot(forearmAxis, hands.AnatomicalFingerDirection(true)), Is.GreaterThan(.35f),
                "The left hand must continue the forearm without folding sharply at the wrist.");
            Transform propContact = hero.Registry.Anchors.LeftGrip.Find(rootName + "(Clone)/SOCKET_Grip");
            Assert.That(Vector3.Distance(propContact.position, hands.AnatomicalCylinderCentre(true)),
                Is.LessThan(contactTolerance), "Held props must remain seated against the palm.");
        }

        private static void AssertVisiblePaper(Transform paper, string shot)
        {
            Camera camera = Camera.main;
            Vector3 position = camera.WorldToViewportPoint(paper.position);
            Assert.That(position.x, Is.InRange(.04f, .96f), shot);
            Assert.That(position.y, Is.InRange(.04f, .96f), shot);
            Assert.That(position.z, Is.GreaterThan(camera.nearClipPlane), shot);
        }

        private Vector2 SmokingLookOffset()
        {
            var timeline = home.Smoking.Timeline;
            Quaternion authored = home.transform.rotation *
                home.SmokingPlan.EvaluateCamera(timeline.PresentationElapsedSeconds).Rotation *
                Quaternion.Euler(timeline.CameraDrift.LocalEulerAngles);
            Vector3 local = (Quaternion.Inverse(authored) * home.CameraFollow.FixedBaseRotation).eulerAngles;
            return new Vector2(Mathf.DeltaAngle(0f, local.y), Mathf.DeltaAngle(0f, local.x));
        }

        [UnityTest]
        public IEnumerator Smoking_ClickableExitQueuesAtCalmFrameAndRestores()
        {
            yield return LoadHome();
            Assert.That(home.SmokingPlan, Is.Not.Null);
            Assert.That(home.Smoking, Is.Not.Null);
            Assert.That(home.SmokingMusic, Is.Not.Null);
            Assert.That(home.Smoking.IsInitialized, Is.True);
            Assert.That(home.Smoking.CigaretteProp, Is.Not.Null);
            Assert.That(
                home.Smoking.CigaretteProp.activeSelf,
                Is.False);
            AssertCigaretteGeometry();
            Transform ashtray = AssertPermanentAshtray();
            Player3DCharacterPresentation playerPresentation =
                (Player3DCharacterPresentation)home.Player.Visual;
            HomeBalconySmokingExhaleEffect exhale =
                home.Smoking.ExhaleEffect;
            Assert.That(exhale, Is.Not.Null);
            Assert.That(exhale.IsInitialized, Is.True);
            Assert.That(
                exhale.MouthAnchor,
                Is.SameAs(
                    playerPresentation.Registry.Anchors.Mouth));
            Assert.That(exhale.Particles, Is.Not.Null);
            Assert.That(exhale.SmokeRenderer, Is.Not.Null);
            Assert.That(
                exhale.Particles.transform.parent,
                Is.SameAs(exhale.transform),
                "The world-space plume must not inherit the FBX mouth " +
                "bone's 100x hierarchy scale.");
            Assert.That(
                exhale.Particles.main.simulationSpace,
                Is.EqualTo(ParticleSystemSimulationSpace.World));
            Assert.That(
                exhale.Particles.main.maxParticles,
                Is.EqualTo(
                    HomeBalconySmokingExhaleEffect.MaximumParticles));
            Assert.That(
                exhale.LoopDurationSeconds,
                Is.EqualTo(6f).Within(0.0001f));
            Assert.That(
                exhale.BurstTimeSeconds,
                Is.EqualTo(16f / HomeBalconySmokingPlan.BalconyRestFramesPerSecond).Within(0.0001f));
            Assert.That(
                exhale.SmokeRenderer.sharedMaterial,
                Is.SameAs(CityNightResources.BalconySmokeMaterial));
            Assert.That(exhale.IsEmissionCycleActive, Is.False);
            Assert.That(exhale.Particles.particleCount, Is.Zero);
            Assert.That(
                home.Smoking.Definition.EnterClipName,
                Is.EqualTo("BalconyLight"));
            Assert.That(
                home.Smoking.Definition.LoopClipName,
                Is.EqualTo("BalconySmokeRest"));
            Assert.That(
                home.Smoking.Definition.ExitClipName,
                Is.EqualTo("SmokeExit"));

            Vector3 entryPosition =
                home.transform.TransformPoint(
                    home.SmokingPlan.EntryRootPosition);
            Quaternion entryRotation =
                home.transform.rotation *
                home.SmokingPlan.EntryRotation;
            Vector3 guidedStart =
                home.transform.TransformPoint(
                    home.SmokingPlan.EntryRootPosition +
                    Vector3.back * GuidedStartOffset);
            home.Player.Motor.Teleport(guidedStart);
            home.Player.GameObject.transform.rotation =
                home.transform.rotation *
                Quaternion.LookRotation(Vector3.left, Vector3.up);
            Physics.SyncTransforms();
            yield return WaitForActiveSmoking();
            Assert.That(
                home.Smoking.CanInteract(
                    home.Player.Interactor),
                Is.True);

            Vector3 balconyCameraPosition =
                home.CameraFollow.FixedBasePosition;
            Quaternion balconyCameraRotation =
                home.CameraFollow.FixedBaseRotation;

            Time.timeScale = 0.25f;
            keyboard.MakeCurrent();
            inputFixture.Press(
                keyboard.eKey,
                queueEventOnly: true);
            yield return null;

            Assert.That(home.Smoking.OwnsInteraction, Is.True);
            Assert.That(
                home.AnimatedInteraction.Phase,
                Is.EqualTo(
                    PlayerAnimatedInteractionPhase.Positioning));
            Assert.That(home.Player.Motor.InputEnabled, Is.False);
            Assert.That(home.Player.Interactor.InputEnabled, Is.False);
            Assert.That(
                home.InteractionPrompt.PromptKey,
                Is.Empty);
            AssertGuidedApproachPresentation();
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
                keyboard.wKey,
                queueEventOnly: true);
            inputFixture.Press(
                keyboard.dKey,
                queueEventOnly: true);
            InputSystem.Update();
            Assert.That(keyboard.wKey.isPressed, Is.True);
            Assert.That(keyboard.dKey.isPressed, Is.True);

            bool madeGuidedProgress = false;
            int positioningFrames = 0;
            float positioningDeadline =
                Time.realtimeSinceStartup + TimeoutSeconds;
            while (home.AnimatedInteraction.Phase ==
                       PlayerAnimatedInteractionPhase.Positioning &&
                   Time.realtimeSinceStartup < positioningDeadline)
            {
                AssertGuidedApproachPresentation();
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
                    "WASD input must not redirect the scripted smoking " +
                    "approach away from its entry point.");
                madeGuidedProgress |=
                    currentDistance + 0.0001f < previousDistance;
                positioningFrames++;
            }

            inputFixture.Release(
                keyboard.wKey,
                queueEventOnly: true);
            inputFixture.Release(
                keyboard.dKey,
                queueEventOnly: true);
            InputSystem.Update();
            Time.timeScale = 1f;

            Assert.That(
                home.AnimatedInteraction.Phase,
                Is.EqualTo(
                    PlayerAnimatedInteractionPhase.Entering),
                $"Position {home.Player.GameObject.transform.position:F3}, entry {entryPosition:F3}, " +
                $"angle {Quaternion.Angle(home.Player.GameObject.transform.rotation, entryRotation):F1}°.");
            Assert.That(positioningFrames, Is.GreaterThan(1));
            Assert.That(madeGuidedProgress, Is.True);
            AssertExactPose(
                home.Player.GameObject.transform,
                entryPosition,
                entryRotation);
            AssertContinuous3DPresentation("BalconyLight");
            Assert.That(
                home.Smoking.CigaretteProp.activeSelf,
                Is.False,
                "The cigarette must remain hidden until the entering " +
                "hand reaches its authored extraction frame.");
            Assert.That(
                home.InteractionPrompt.PromptKey,
                Is.EqualTo(
                    HomeBalconySmokingInteraction
                        .StopSmokingPromptKey));
            Assert.That(
                Vector3.Angle(
                    home.Player.GameObject.transform.forward,
                    home.transform.TransformDirection(
                        Vector3.right)),
                Is.LessThan(0.01f));
            Assert.That(
                home.Smoking.Timeline.CameraDriftBlend,
                Is.EqualTo(0f),
                "Camera drift must begin at zero instead of cutting into " +
                "the captured Balcony shot.");

            Time.timeScale = 4f;
            yield return WaitForCigaretteVisibility(
                true,
                PlayerAnimatedInteractionPhase.Entering);
            int revealLocalFrame =
                home.AnimatedInteraction.FrameIndex -
                home.Smoking.Definition.EnterStartFrame;
            Assert.That(
                revealLocalFrame,
                Is.InRange(
                    HomeBalconySmokingInteraction
                        .CigaretteRevealEnterLocalFrame,
                    HomeBalconySmokingInteraction
                        .CigaretteRevealEnterLocalFrame + 1));

            Time.timeScale = 12f;
            yield return WaitForPhaseCompletion(
                PlayerAnimatedInteractionPhase.Looping);
            Time.timeScale = 1f;
            yield return WaitForPresentedSmokingMoment(() => exhale.ManualBurstCount == 1 &&
                !home.AnimatedInteraction.IsNestedLoopActionActive);

            AssertContinuous3DPresentation("BalconySmokeRest");
            Assert.That(home.Smoking.CigaretteProp.activeSelf, Is.True);
            Assert.That(exhale.IsManualBurstMode, Is.True);
            Assert.That(exhale.ManualBurstCount, Is.EqualTo(1));
            AssertCigaretteGeometry();
            Camera camera = Camera.main;
            Assert.That(camera, Is.Not.Null);
            Assert.That(
                Vector3.Angle(
                    home.Player.GameObject.transform.up,
                    Vector3.up),
                Is.LessThan(0.1f),
                "The continuous smoking rig must remain upright in world " +
                "space throughout its loop.");
            Assert.That(
                Vector3.Angle(camera.transform.up, Vector3.up),
                Is.LessThan(5f),
                "The close shoulder camera must retain a nearly level horizon.");
            AssertAnimatedCharacterFacesCity(
                playerPresentation.Registry);
            Vector3 actionHipWorld =
                playerPresentation.Registry.Anchors.Pelvis.position;
            Vector3 cityFacingWorld =
                actionHipWorld +
                home.transform.TransformDirection(Vector3.right);
            Vector3 actionHipViewport =
                camera.WorldToViewportPoint(actionHipWorld);
            Assert.That(actionHipViewport.z, Is.GreaterThan(0f));
            Assert.That(
                actionHipViewport.x,
                Is.InRange(0.12f, 0.46f),
                "The cityward close-camera framing must leave the hero " +
                "safely visible on the left side across supported desktop " +
                "aspects.");
            Vector3 cityFacingViewport =
                camera.WorldToViewportPoint(cityFacingWorld);
            Assert.That(
                cityFacingViewport.z,
                Is.GreaterThan(0f));
            Assert.That(
                cityFacingViewport.x,
                Is.InRange(0f, 1f),
                "The one-metre cityward probe must remain inside the " +
                "close shot instead of panning beyond the frame.");
            Assert.That(
                cityFacingViewport.x,
                Is.GreaterThan(actionHipViewport.x),
                "Home-local +X must project screen-right in the close " +
                "smoking shot for the unmirrored source profile.");
            Assert.That(
                home.CameraFollow.FixedBaseFieldOfView,
                Is.EqualTo(
                        HomeBalconySmokingPlan.CameraFieldOfView)
                    .Within(0.01f));
            HomeBalconySmokingCameraPose authoredCamera = home.SmokingPlan.EvaluateCamera(
                home.Smoking.Timeline.PresentationElapsedSeconds);
            Vector3 staticSmokingCameraPosition = home.transform.TransformPoint(authoredCamera.Position);
            Quaternion staticSmokingCameraRotation = home.transform.rotation * authoredCamera.Rotation;
            Assert.That(
                Vector3.Dot(
                    staticSmokingCameraRotation * Vector3.forward,
                    home.transform.TransformDirection(Vector3.right)),
                Is.GreaterThan(0.9f),
                "The initial shoulder view must look substantially into the city.");
            HomeBalconySmokingCameraDriftSample drift =
                home.Smoking.Timeline.CameraDrift;
            Assert.That(
                Vector3.Distance(
                    home.CameraFollow.FixedBasePosition,
                    staticSmokingCameraPosition +
                    staticSmokingCameraRotation *
                    drift.LocalPosition),
                Is.LessThan(0.0001f),
                "Smoking drift must be layered in the close camera's " +
                "local space on top of the authored target position.");
            Assert.That(
                PreciseQuaternionAngleDegrees(
                    home.CameraFollow.FixedBaseRotation,
                    staticSmokingCameraRotation *
                        Quaternion.Euler(drift.LocalEulerAngles)),
                Is.LessThan(0.001f),
                "Smoking drift must be layered over the authored target " +
                "rotation without changing its base path.");
            AssertDriftWithinAuthoredBounds(drift);

            Vector3 firstDriftingPosition =
                home.CameraFollow.FixedBasePosition;
            Quaternion firstDriftingRotation =
                home.CameraFollow.FixedBaseRotation;
            float driftDeadline =
                Time.realtimeSinceStartup + 0.75f;
            while (Time.realtimeSinceStartup < driftDeadline &&
                    (Vector3.Distance(
                        home.CameraFollow.FixedBasePosition,
                        firstDriftingPosition) < 0.00025f ||
                    PreciseQuaternionAngleDegrees(
                        home.CameraFollow.FixedBaseRotation,
                        firstDriftingRotation) < 0.002f))
            {
                yield return null;
            }

            Assert.That(
                Vector3.Distance(
                    home.CameraFollow.FixedBasePosition,
                    firstDriftingPosition),
                Is.GreaterThanOrEqualTo(0.00025f),
                "The close smoking camera must continue drifting during " +
                "the persistent loop.");
            Assert.That(
                PreciseQuaternionAngleDegrees(
                    home.CameraFollow.FixedBaseRotation,
                    firstDriftingRotation),
                Is.GreaterThanOrEqualTo(0.002f),
                "The close smoking camera must keep a subtle rotational " +
                "sway instead of becoming static.");
            Vector3 localCameraOffset =
                Quaternion.Inverse(staticSmokingCameraRotation) *
                (home.CameraFollow.FixedBasePosition -
                 staticSmokingCameraPosition);
            Assert.That(
                Mathf.Abs(localCameraOffset.x),
                Is.LessThanOrEqualTo(
                    HomeBalconySmokingCameraDrift
                        .LateralAmplitudeMeters +
                    0.0001f));
            Assert.That(
                Mathf.Abs(localCameraOffset.y),
                Is.LessThanOrEqualTo(
                    HomeBalconySmokingCameraDrift
                        .VerticalAmplitudeMeters +
                    0.0001f));
            Assert.That(
                Mathf.Abs(localCameraOffset.z),
                Is.LessThanOrEqualTo(
                    HomeBalconySmokingCameraDrift
                        .DepthAmplitudeMeters +
                    0.0001f));
            Assert.That(
                home.SmokingMusic.NormalizedGain,
                Is.EqualTo(1f).Within(0.001f));

            Time.timeScale = 4f;
            yield return WaitForExhaleBurst();
            yield return WaitForExhaleSmokeToClear();
            yield return WaitForExhaleBurst();
            Assert.That(exhale.Particles.main.loop, Is.False);
            Assert.That(exhale.Particles.emission.burstCount, Is.Zero);
            Assert.That(exhale.ManualBurstCount, Is.GreaterThanOrEqualTo(2));
            // Queue the exit before the separate draw has returned to rest.
            Time.timeScale = 1f;
            Assert.That(home.AnimatedInteraction.IsNestedLoopActionActive, Is.True);
            bool hadPlumeAtExitRequest = exhale.Particles.particleCount > 0;
            Assert.That(
                home.InteractionPrompt.IsClickable,
                Is.True);
            Assert.That(
                home.InteractionPrompt.TryInvokePrompt(),
                Is.True);
            Assert.That(home.Smoking.ExitQueued, Is.True);
            Assert.That(
                home.InteractionPrompt.PromptKey,
                Is.Empty);
            Assert.That(
                home.AnimatedInteraction.Phase,
                Is.EqualTo(
                    PlayerAnimatedInteractionPhase.Looping));
            Assert.That(
                home.SmokingMusic.NormalizedGain,
                Is.EqualTo(1f).Within(0.001f));

            yield return WaitForAnimatedPhase(
                PlayerAnimatedInteractionPhase.Exiting);
            Assert.That(exhale.IsEmissionCycleActive, Is.False);
            Assert.That(exhale.Particles.isEmitting, Is.False);
            Assert.That(hadPlumeAtExitRequest, Is.True, "The queued exit starts during a live exhalation.");
            AssertContinuous3DPresentation("SmokeExit");
            Assert.That(home.Smoking.CigaretteProp.activeSelf, Is.True);
            Time.timeScale = 4f;
            yield return WaitForCigaretteVisibility(
                false,
                PlayerAnimatedInteractionPhase.Exiting);
            int hideLocalFrame =
                home.AnimatedInteraction.FrameIndex -
                home.Smoking.Definition.ExitStartFrame;
            Assert.That(
                hideLocalFrame,
                Is.InRange(
                    HomeBalconySmokingInteraction
                        .CigaretteHideExitLocalFrame,
                    HomeBalconySmokingInteraction
                        .CigaretteHideExitLocalFrame + 1));
            AssertExitFlickOverAshtray(ashtray);
            Time.timeScale = 12f;
            yield return WaitForPhaseCompletion(
                PlayerAnimatedInteractionPhase.Idle);
            Time.timeScale = 1f;
            yield return null;

            Assert.That(home.Smoking.OwnsInteraction, Is.False);
            Assert.That(home.Smoking.ExitQueued, Is.False);
            Assert.That(home.Smoking.CigaretteProp.activeSelf, Is.False);
            Assert.That(ashtray.gameObject.activeInHierarchy, Is.True);
            Assert.That(AssertPermanentAshtray(), Is.SameAs(ashtray));
            Assert.That(exhale.IsEmissionCycleActive, Is.False);
            Assert.That(exhale.Particles.particleCount, Is.Zero);
            Assert.That(exhale.Particles.IsAlive(true), Is.False);
            Assert.That(home.Player.Motor.InputEnabled, Is.True);
            Assert.That(home.Player.Interactor.InputEnabled, Is.True);
            for (int index = 0;
                 index < home.Player.Visual.Renderers.Count;
                 index++)
            {
                Renderer renderer =
                    home.Player.Visual.Renderers[index];
                Assert.That(renderer.enabled, Is.EqualTo(initialRendererStates[index]), renderer.name);
            }
            Assert.That(home.Player.ContactShadow.enabled, Is.True);
            Assert.That(
                ((IPlayerClipPresentation)home.Player.Visual)
                    .IsClipActive,
                Is.False);
            // The theme leaves through the shared rule fade, and that fade
            // runs on UNSCALED time - so the timeScale 12 above hurried the
            // animation to Idle without touching it, and the gain was still
            // on its way down. Wait for the fade the mix actually owns
            // instead of assuming the exit clip outlasts it.
            float fadeDeadline = Time.realtimeSinceStartup +
                                 MusicMix.FadeOutSeconds + 2f;
            while (home.SmokingMusic.IsRuleFadeOutActive &&
                   Time.realtimeSinceStartup < fadeDeadline)
            {
                yield return null;
            }

            Assert.That(
                home.SmokingMusic.IsRuleFadeOutActive,
                Is.False,
                "The smoking theme never finished its fade-out.");
            Assert.That(
                home.SmokingMusic.NormalizedGain,
                Is.EqualTo(0f));
            Assert.That(
                home.CameraFollow.FixedBaseFieldOfView,
                Is.EqualTo(70f).Within(0.01f));
            Assert.That(
                Vector3.Distance(
                    home.CameraFollow.FixedBasePosition,
                    balconyCameraPosition),
                Is.LessThan(0.001f),
                "Completing smoking must restore the exact captured " +
                "Balcony camera position after the drift fades out.");
            Assert.That(
                Quaternion.Angle(
                    home.CameraFollow.FixedBaseRotation,
                    balconyCameraRotation),
                Is.LessThan(0.01f),
                "Completing smoking must restore the exact captured " +
                "Balcony camera rotation after the drift fades out.");
            Assert.That(
                home.FixedCamera.ActiveShotKind,
                Is.EqualTo(HomeCameraShotKind.Balcony));
            AssertExactPose(
                home.Player.GameObject.transform,
                home.transform.TransformPoint(
                    home.SmokingPlan.ExitRootPosition),
                home.transform.rotation *
                    home.SmokingPlan.ExitRotation);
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
            initialRendererStates = new bool[home.Player.Visual.Renderers.Count];
            for (int index = 0; index < initialRendererStates.Length; index++)
                initialRendererStates[index] = home.Player.Visual.Renderers[index].enabled;
        }

        private IEnumerator WaitForAnimatedPhase(
            PlayerAnimatedInteractionPhase expected)
        {
            float deadline =
                Time.realtimeSinceStartup + 5f;
            while (home.AnimatedInteraction.Phase != expected &&
                   Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }

            Assert.That(
                home.AnimatedInteraction.Phase,
                Is.EqualTo(expected));
        }

        private IEnumerator WaitForActiveSmoking()
        {
            float deadline =
                Time.realtimeSinceStartup + 2f;
            while (!ReferenceEquals(
                       home.Player.Interactor.ActiveInteractable,
                       home.Smoking) &&
                   Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }

            Assert.That(
                home.Player.Interactor.ActiveInteractable,
                Is.SameAs(home.Smoking));
        }

        private IEnumerator WaitForPhaseCompletion(
            PlayerAnimatedInteractionPhase expected)
        {
            PlayerAnimatedInteractionPhase activePhase =
                expected == PlayerAnimatedInteractionPhase.Looping
                    ? PlayerAnimatedInteractionPhase.Entering
                    : PlayerAnimatedInteractionPhase.Exiting;
            float deadline =
                Time.realtimeSinceStartup + 5f;
            while (home.AnimatedInteraction.Phase != expected &&
                   Time.realtimeSinceStartup < deadline)
            {
                Assert.That(
                    home.AnimatedInteraction.Phase,
                    Is.EqualTo(activePhase));
                AssertContinuous3DPresentation(
                    activePhase ==
                        PlayerAnimatedInteractionPhase.Entering
                        ? "BalconyLight"
                        : "SmokeExit");
                yield return null;
            }

            Assert.That(
                home.AnimatedInteraction.Phase,
                Is.EqualTo(expected));
            if (expected != PlayerAnimatedInteractionPhase.Idle)
            {
                AssertContinuous3DPresentation("BalconySmokeRest");
            }
        }

        private IEnumerator WaitForExhaleBurst()
        {
            HomeBalconySmokingExhaleEffect exhale =
                home.Smoking.ExhaleEffect;
            float deadline =
                Time.realtimeSinceStartup + 12f;
            while (exhale.Particles.particleCount == 0 &&
                   home.AnimatedInteraction.Phase ==
                       PlayerAnimatedInteractionPhase.Looping &&
                   Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }

            Assert.That(
                home.AnimatedInteraction.Phase,
                Is.EqualTo(PlayerAnimatedInteractionPhase.Looping));
            Assert.That(exhale.IsManualBurstMode, Is.True);
            Assert.That(
                exhale.Particles.particleCount,
                Is.GreaterThanOrEqualTo(7),
                "The separate exhale begins with a visible puff.");
            AssertExhaleParticleMotion(exhale);
        }

        private IEnumerator WaitForExhaleSmokeToClear()
        {
            HomeBalconySmokingExhaleEffect exhale =
                home.Smoking.ExhaleEffect;
            float deadline =
                Time.realtimeSinceStartup + 2f;
            while (exhale.Particles.particleCount > 0 &&
                   home.AnimatedInteraction.Phase ==
                       PlayerAnimatedInteractionPhase.Looping &&
                   Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }

            Assert.That(
                home.AnimatedInteraction.Phase,
                Is.EqualTo(PlayerAnimatedInteractionPhase.Looping));
            Assert.That(
                exhale.Particles.particleCount,
                Is.Zero,
                "The plume must dissipate before the next smoking loop " +
                "burst.");
        }

        private void AssertExhaleParticleMotion(
            HomeBalconySmokingExhaleEffect exhale)
        {
            Transform mouth = exhale.MouthAnchor;
            Vector3 expectedEmitterPosition =
                mouth.position +
                mouth.up.normalized *
                HomeBalconySmokingExhaleEffect.MouthForwardOffset;
            Assert.That(
                Vector3.Distance(
                    exhale.Particles.transform.position,
                    expectedEmitterPosition),
                Is.LessThan(0.035f));
            Assert.That(
                Vector3.Dot(
                    exhale.Particles.transform.forward,
                    mouth.up.normalized),
                Is.GreaterThan(0.99f));

            var samples = new ParticleSystem.Particle[
                HomeBalconySmokingExhaleEffect.MaximumParticles];
            int count = exhale.Particles.GetParticles(samples);
            Assert.That(count, Is.GreaterThan(0));
            Vector3 averageVelocity = Vector3.zero;
            for (int index = 0; index < count; index++)
            {
                averageVelocity += samples[index].velocity;
            }

            averageVelocity /= count;
            Vector3 cityDirection =
                home.transform.TransformDirection(Vector3.right);
            Assert.That(
                Vector3.Dot(
                    averageVelocity,
                    cityDirection.normalized),
                Is.GreaterThan(0.10f),
                "The exhaled smoke must travel outward toward the city.");
        }

        private IEnumerator WaitForCigaretteVisibility(
            bool expectedVisible,
            PlayerAnimatedInteractionPhase expectedPhase)
        {
            float deadline =
                Time.realtimeSinceStartup + 3f;
            while (home.Smoking.CigaretteProp.activeSelf !=
                       expectedVisible &&
                   home.AnimatedInteraction.Phase == expectedPhase &&
                   Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }

            Assert.That(
                home.AnimatedInteraction.Phase,
                Is.EqualTo(expectedPhase),
                "The cigarette visibility marker must be presented " +
                "inside its authored animation phase.");
            Assert.That(
                home.Smoking.CigaretteProp.activeSelf,
                Is.EqualTo(expectedVisible));
        }

        private void AssertCigaretteGeometry()
        {
            Transform prop = home.Smoking.CigaretteProp.transform;
            Player3DCharacterPresentation presentation =
                (Player3DCharacterPresentation)home.Player.Visual;
            Assert.That(
                prop.parent,
                Is.SameAs(
                    presentation.Registry.Anchors.RightCigarette));
            Assert.That(prop.localPosition, Is.EqualTo(Vector3.zero));
            Assert.That(prop.localRotation, Is.EqualTo(Quaternion.identity));

            Transform paper = prop.Find("Paper");
            Transform ember = prop.Find("Ember");
            Assert.That(paper, Is.Not.Null);
            Assert.That(ember, Is.Not.Null);
            Transform filter = prop.Find("Filter");
            float diameter = HomeBalconySmokingInteraction.CigaretteDiameter;
            float expectedLength = Mathf.Lerp(HomeBalconySmokingInteraction.CigarettePaperLength,
                HomeBalconySmokingInteraction.CigaretteStubPaperLength, home.Smoking.Timeline.CigaretteBurnProgress);
            Assert.That(filter.localPosition.y - GetLocalMeshSize(filter).y * .5f,
                Is.EqualTo(HomeBalconySmokingInteraction.CigaretteBaseY).Within(.0001f),
                "Shortening the paper must leave the finger and mouth contact fixed.");
            Assert.That(paper.localPosition.y - GetLocalMeshSize(paper).y * .5f,
                Is.EqualTo(filter.localPosition.y + GetLocalMeshSize(filter).y * .5f).Within(.0001f));

            Assert.That(
                GetLocalMeshSize(paper),
                Is.EqualTo(new Vector3(diameter, expectedLength, diameter))
                    .Using(Vector3ComparerWithEqualsOperator.Instance));
            Assert.That(
                GetLocalMeshSize(ember),
                Is.EqualTo(new Vector3(diameter, HomeBalconySmokingInteraction.CigaretteEmberLength, diameter))
                    .Using(Vector3ComparerWithEqualsOperator.Instance));
            AssertWorldMeshSize(
                paper,
                new Vector3(diameter, expectedLength, diameter));
            AssertWorldMeshSize(
                ember,
                new Vector3(diameter, HomeBalconySmokingInteraction.CigaretteEmberLength, diameter));
            Assert.That(paper.localPosition.y, Is.GreaterThan(0f));
            Assert.That(ember.localPosition.y, Is.GreaterThan(0f));
            float paperTip =
                paper.localPosition.y + GetLocalMeshSize(paper).y * .5f;
            float emberBase =
                ember.localPosition.y - GetLocalMeshSize(ember).y * .5f;
            Assert.That(emberBase, Is.EqualTo(paperTip).Within(0.0001f));
            Assert.That(
                ember.localPosition.y,
                Is.GreaterThan(paper.localPosition.y));
        }

        private Transform AssertPermanentAshtray()
        {
            Transform ashtray =
                home.Balcony.Find("Home Balcony Ashtray");
            Assert.That(ashtray, Is.Not.Null);
            Assert.That(ashtray.gameObject.activeSelf, Is.True);
            Assert.That(ashtray.gameObject.activeInHierarchy, Is.True);
            Assert.That(
                ashtray.localPosition,
                Is.EqualTo(home.SmokingPlan.AshtrayPosition)
                    .Using(Vector3ComparerWithEqualsOperator.Instance));
            Assert.That(
                ashtray.GetComponentsInChildren<Collider>(true),
                Is.Empty,
                "The permanent rail ashtray must remain visual-only.");

            Renderer[] renderers =
                ashtray.GetComponentsInChildren<Renderer>(true);
            Assert.That(renderers, Has.Length.EqualTo(3));
            for (int index = 0; index < renderers.Length; index++)
            {
                Assert.That(
                    renderers[index].sharedMaterial,
                    Is.SameAs(RuntimePrimitiveFactory.DefaultMaterial),
                    "The ashtray must reuse the shared primitive material.");
            }

            Transform body =
                ashtray.Find("Home Balcony Ashtray Body");
            Transform railCap =
                home.Balcony.Find("Home Balcony Outer Rail Cap");
            Assert.That(body, Is.Not.Null);
            Assert.That(railCap, Is.Not.Null);
            Renderer bodyRenderer = body.GetComponent<Renderer>();
            Renderer railRenderer = railCap.GetComponent<Renderer>();
            Assert.That(bodyRenderer, Is.Not.Null);
            Assert.That(railRenderer, Is.Not.Null);
            Assert.That(
                bodyRenderer.bounds.min.y,
                Is.EqualTo(railRenderer.bounds.max.y).Within(0.001f),
                "The ashtray base must rest directly on the outer rail cap.");
            return ashtray;
        }

        private void AssertExitFlickOverAshtray(Transform ashtray)
        {
            Transform ember =
                home.Smoking.CigaretteProp.transform.Find("Ember");
            Transform basin =
                ashtray.Find("Home Balcony Ashtray Basin");
            Assert.That(ember, Is.Not.Null);
            Assert.That(basin, Is.Not.Null);

            Bounds dishBounds = basin.GetComponent<Renderer>().bounds;
            Vector3 emberPosition = ember.position;
            Assert.That(
                emberPosition.x,
                Is.InRange(dishBounds.min.x, dishBounds.max.x),
                "The exit flick's ember must remain over the ashtray width.");
            Assert.That(
                emberPosition.z,
                Is.InRange(dishBounds.min.z, dishBounds.max.z),
                "The exit flick's ember must remain over the ashtray depth.");
            float heightAboveBasin =
                emberPosition.y -
                basin.GetComponent<Renderer>().bounds.max.y;
            Assert.That(
                heightAboveBasin,
                Is.InRange(0.04f, 0.24f),
                "The ashtray must sit directly below the authored exit " +
                "flick, not elsewhere on the rail.");
        }

        private void AssertAnimatedCharacterFacesCity(
            Player3DAssetRegistry registry)
        {
            Renderer head = FindPlayerRenderer(registry, "GEO_Head");
            Renderer visibleFace = FindPlayerRenderer(
                registry,
                registry.HasFaceAtlas
                    ? "GEO_FaceSurface"
                    : "GEO_Nose");
            Vector3 headToFace = Vector3.ProjectOnPlane(
                visibleFace.bounds.center - head.bounds.center,
                home.transform.up);
            Assert.That(
                headToFace.sqrMagnitude,
                Is.GreaterThan(0.0001f));
            Vector3 cityFacing =
                home.transform.TransformDirection(Vector3.right);
            Assert.That(
                Vector3.Dot(
                    headToFace.normalized,
                    cityFacing.normalized),
                Is.GreaterThan(0.95f),
                "The sampled smoking rig's visible face must point " +
                "toward the Home-local +X city direction, not merely " +
                "leave the gameplay root facing that way.");
        }

        private static Renderer FindPlayerRenderer(
            Player3DAssetRegistry registry,
            string meshName)
        {
            for (int index = 0;
                 index < registry.MeshBindings.Count;
                 index++)
            {
                Player3DMeshBinding binding =
                    registry.MeshBindings[index];
                if (binding.MeshName == meshName)
                {
                    return binding.Renderer;
                }
            }

            Assert.Fail($"Missing Player 3D renderer '{meshName}'.");
            return null;
        }

        private static Vector3 GetLocalMeshSize(Transform part)
        {
            MeshFilter filter = part.GetComponent<MeshFilter>();
            Assert.That(filter, Is.Not.Null);
            Assert.That(filter.sharedMesh, Is.Not.Null);
            Vector3 scale = part.localScale;
            scale = new Vector3(
                Mathf.Abs(scale.x),
                Mathf.Abs(scale.y),
                Mathf.Abs(scale.z));
            return Vector3.Scale(
                filter.sharedMesh.bounds.size,
                scale);
        }

        private static void AssertWorldMeshSize(
            Transform part,
            Vector3 expected)
        {
            MeshFilter filter = part.GetComponent<MeshFilter>();
            Assert.That(filter, Is.Not.Null);
            Assert.That(filter.sharedMesh, Is.Not.Null);
            Vector3 meshSize = filter.sharedMesh.bounds.size;
            Vector3 actual = new Vector3(
                part.TransformVector(Vector3.right * meshSize.x).magnitude,
                part.TransformVector(Vector3.up * meshSize.y).magnitude,
                part.TransformVector(Vector3.forward * meshSize.z).magnitude);
            Assert.That(
                actual.x,
                Is.EqualTo(expected.x).Within(0.0001f),
                "Cigarette world-space diameter was multiplied by the " +
                "imported socket scale.");
            Assert.That(
                actual.y,
                Is.EqualTo(expected.y).Within(0.0001f),
                "Cigarette world-space length was multiplied by the " +
                "imported socket scale.");
            Assert.That(
                actual.z,
                Is.EqualTo(expected.z).Within(0.0001f),
                "Cigarette world-space diameter was multiplied by the " +
                "imported socket scale.");
        }

        private void AssertGuidedApproachPresentation()
        {
            Assert.That(
                home.AnimatedInteraction.Phase,
                Is.EqualTo(
                    PlayerAnimatedInteractionPhase.Positioning));
            Assert.That(home.Player.ContactShadow.enabled, Is.True);
            Assert.That(home.Smoking.CigaretteProp.activeSelf, Is.False);
            Assert.That(
                home.Smoking.ExhaleEffect.IsEmissionCycleActive,
                Is.False);
            Assert.That(
                home.Smoking.ExhaleEffect.Particles.particleCount,
                Is.Zero);
            for (int index = 0;
                 index < home.Player.Visual.Renderers.Count;
                 index++)
            {
                Renderer renderer =
                    home.Player.Visual.Renderers[index];
                Assert.That(renderer.enabled, Is.EqualTo(initialRendererStates[index]), renderer.name);
            }
            Assert.That(
                ((IPlayerClipPresentation)home.Player.Visual)
                    .IsClipActive,
                Is.False);
        }

        private void AssertContinuous3DPresentation(
            string expectedClip)
        {
            Assert.That(home.Player.ContactShadow.enabled, Is.True);
            for (int index = 0;
                 index < home.Player.Visual.Renderers.Count;
                 index++)
            {
                Renderer renderer = home.Player.Visual.Renderers[index];
                Assert.That(renderer.enabled, Is.EqualTo(initialRendererStates[index]), renderer.name);
            }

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

        private static float PlanarDistance(
            Vector3 first,
            Vector3 second)
        {
            first.y = 0f;
            second.y = 0f;
            return Vector3.Distance(first, second);
        }

        private static float PreciseQuaternionAngleDegrees(
            Quaternion first,
            Quaternion second)
        {
            Quaternion delta =
                Quaternion.Inverse(first) * second;
            float sinHalfAngle = new Vector3(
                delta.x,
                delta.y,
                delta.z).magnitude;
            float cosHalfAngle = Mathf.Abs(delta.w);
            return 2f * Mathf.Atan2(
                       sinHalfAngle,
                       cosHalfAngle) *
                   Mathf.Rad2Deg;
        }

        private static void AssertDriftWithinAuthoredBounds(
            HomeBalconySmokingCameraDriftSample drift)
        {
            Assert.That(
                Mathf.Abs(drift.LocalPosition.x),
                Is.LessThanOrEqualTo(
                    HomeBalconySmokingCameraDrift
                        .LateralAmplitudeMeters +
                    0.000001f));
            Assert.That(
                Mathf.Abs(drift.LocalPosition.y),
                Is.LessThanOrEqualTo(
                    HomeBalconySmokingCameraDrift
                        .VerticalAmplitudeMeters +
                    0.000001f));
            Assert.That(
                Mathf.Abs(drift.LocalPosition.z),
                Is.LessThanOrEqualTo(
                    HomeBalconySmokingCameraDrift
                        .DepthAmplitudeMeters +
                    0.000001f));
            Assert.That(
                Mathf.Abs(drift.LocalEulerAngles.x),
                Is.LessThanOrEqualTo(
                    HomeBalconySmokingCameraDrift
                        .PitchAmplitudeDegrees +
                    0.000001f));
            Assert.That(
                Mathf.Abs(drift.LocalEulerAngles.y),
                Is.LessThanOrEqualTo(
                    HomeBalconySmokingCameraDrift
                        .YawAmplitudeDegrees +
                    0.000001f));
            Assert.That(
                Mathf.Abs(drift.LocalEulerAngles.z),
                Is.LessThanOrEqualTo(
                    HomeBalconySmokingCameraDrift
                        .RollAmplitudeDegrees +
                    0.000001f));
        }
    }
}
