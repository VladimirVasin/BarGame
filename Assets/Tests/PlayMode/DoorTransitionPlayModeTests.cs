using System;
using System.Collections;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace BarPromenade.Tests.PlayMode
{
    public sealed class DoorTransitionPlayModeTests
    {
        private const string RootName =
            "[Bar Promenade] Door Transition Runtime";
        private const float TimeoutSeconds = 15f;

        [UnityTest]
        [PrebuildSetup(typeof(StairwellAuthoredAssetsSetup))]
        public IEnumerator DirectLoad_IsIdleUntilExplicitInitialization()
        {
            Assert.That(
                Application.CanStreamedLevelBeLoaded(
                    SceneIds.DoorTransition),
                Is.True,
                "DoorTransition must be enabled in Build Settings.");

            DoorTransitionRoot root = null;
            yield return LoadSceneAndWaitForRoot(
                foundRoot => root = foundRoot);

            Assert.That(
                SceneManager.GetActiveScene().name,
                Is.EqualTo(SceneIds.DoorTransition));
            Assert.That(root, Is.Not.Null);
            Assert.That(CountExactRoots(), Is.EqualTo(1));
            Assert.That(root.IsInitialized, Is.False);
            Assert.That(root.IsComplete, Is.False);
            Assert.That(root.Camera, Is.Null);
            Assert.That(root.DoorPivot, Is.Null);
            Assert.That(root.HandlePivot, Is.Null);
            Assert.That(
                UnityEngine.Object.FindObjectsByType<CityGameRoot>(
                    FindObjectsInactive.Include),
                Is.Empty);
            Assert.That(
                UnityEngine.Object.FindObjectsByType<BarInteriorRoot>(
                    FindObjectsInactive.Include),
                Is.Empty);

            GameObject existingCameraObject =
                new GameObject("Existing Scene Camera");
            Camera existingCamera = existingCameraObject.AddComponent<Camera>();
            existingCamera.tag = "MainCamera";
            Assert.That(existingCamera.GetComponent<AudioListener>(), Is.Null);
            Assert.That(
                RuntimeSceneSetup.EnsureDoorTransition(),
                Is.SameAs(existingCamera));
            AudioListener originalListener =
                AssertSingleActiveCameraListener(existingCamera);

            root.Initialize(DoorTransitionDirection.EnterBar);
            yield return null;

            Assert.That(root.IsInitialized, Is.True);
            Assert.That(
                GameAudioMixer.CurrentProfile,
                Is.EqualTo(GameAudioProfile.DoorTransition));
            Assert.That(root.IsComplete, Is.False);
            Assert.That(
                root.Direction,
                Is.EqualTo(DoorTransitionDirection.EnterBar));
            Assert.That(root.Camera, Is.Not.Null);
            Assert.That(root.Camera, Is.SameAs(existingCamera));
            Assert.That(root.Camera, Is.SameAs(Camera.main));
            Assert.That(
                root.Camera.transform.IsChildOf(root.transform),
                Is.True);
            Assert.That(
                root.Camera.clearFlags,
                Is.EqualTo(CameraClearFlags.SolidColor));
            Assert.That(root.Camera.backgroundColor, Is.EqualTo(Color.black));
            Assert.That(
                root.Camera.farClipPlane,
                Is.EqualTo(
                    RuntimeSceneSetup.DoorTransitionFarClipPlane)
                    .Within(0.01f));
            Assert.That(
                root.Camera
                    .GetUniversalAdditionalCameraData()
                    .renderPostProcessing,
                Is.False);
            Assert.That(RenderSettings.fog, Is.False);
            Assert.That(root.DoorPivot, Is.Not.Null);
            Assert.That(root.HandlePivot, Is.Not.Null);
            Assert.That(root.OpeningRenderer, Is.Not.Null);
            Assert.That(root.OpeningRenderer.sprite, Is.Not.Null);
            Assert.That(
                root.OpeningRenderer.color,
                Is.EqualTo(Color.black));
            Assert.That(
                root.OpeningRenderer.gameObject.name,
                Is.EqualTo("Black Door Opening"));
            Assert.That(
                root.OpeningRenderer.transform.localScale.x,
                Is.GreaterThanOrEqualTo(1.82f));
            Assert.That(
                root.OpeningRenderer.transform.localScale.y,
                Is.GreaterThanOrEqualTo(2.86f));
            Assert.That(
                root.DoorPivot.IsChildOf(root.transform),
                Is.True);
            Assert.That(
                root.HandlePivot.IsChildOf(root.DoorPivot),
                Is.True);
            Assert.That(
                root.CurrentPose.BlackOpacity,
                Is.EqualTo(1f).Within(0.0001f));
            Assert.That(root.CurrentPose.DoorOpen, Is.Zero);

            Renderer[] renderers =
                root.GetComponentsInChildren<Renderer>(true);
            Assert.That(renderers, Is.Not.Empty);
            Assert.That(root.ShotId, Is.EqualTo("BarIn"));
            Assert.That(root.DoorPivot.localPosition.x, Is.EqualTo(.725f).Within(.001f));
            Assert.That(root.HandlePivot.localPosition.y, Is.EqualTo(1.13f).Within(.001f));
            Assert.That(root.HandlePivot.childCount, Is.Positive);

            Assert.That(
                root.GetComponentsInChildren<Collider>(true),
                Is.Empty,
                "The door vignette must remain presentation-only.");

            AudioListener[] listeners =
                UnityEngine.Object.FindObjectsByType<AudioListener>(
                    FindObjectsInactive.Include);
            Assert.That(listeners, Has.Length.EqualTo(1));
            Assert.That(
                listeners[0].gameObject,
                Is.SameAs(root.Camera.gameObject));
            Assert.That(
                AssertSingleActiveCameraListener(root.Camera),
                Is.SameAs(originalListener));

            int presentationCount = root.transform.childCount;
            Camera originalCamera = root.Camera;
            root.Initialize(DoorTransitionDirection.ExitBar);

            Assert.That(
                root.Direction,
                Is.EqualTo(DoorTransitionDirection.EnterBar),
                "Repeated initialization must not rebuild or retheme " +
                "an active presentation.");
            Assert.That(root.Camera, Is.SameAs(originalCamera));
            Assert.That(
                root.transform.childCount,
                Is.EqualTo(presentationCount));

            // Reusing a disabled listener must repair it without unpausing the
            // game, unmuting test/player output or leaving a second listener.
            originalListener.enabled = false;
            AudioListener extraListener = new GameObject("Stale Scene Listener")
                .AddComponent<AudioListener>();
            bool previousPause = AudioListener.pause;
            float previousVolume = AudioListener.volume;
            try
            {
                AudioListener.pause = true;
                Assert.That(
                    RuntimeSceneSetup.EnsureDoorTransition(),
                    Is.SameAs(originalCamera));
                Assert.That(extraListener.enabled, Is.False);
                Assert.That(
                    AssertSingleActiveCameraListener(originalCamera),
                    Is.SameAs(originalListener));
                Assert.That(
                    RuntimeSceneSetup.EnsureDoorTransition(),
                    Is.SameAs(originalCamera));
                Assert.That(
                    AssertSingleActiveCameraListener(originalCamera),
                    Is.SameAs(originalListener));
                Assert.That(AudioListener.pause, Is.True);
                Assert.That(AudioListener.volume, Is.EqualTo(previousVolume));
            }
            finally
            {
                AudioListener.pause = previousPause;
            }

            LogAssert.Expect(LogType.Log,
                new Regex(@"Area capture wrote .*authored-door-enter\.png"));
            AreaCaptureFixture.CaptureCurrentCamera(root.Camera,
                SceneIds.DoorTransition, "authored-door-enter");
            yield return root.Play();

            Vector3 openLeaf = Vector3.ProjectOnPlane(
                root.HandlePivot.position - root.DoorPivot.position, Vector3.up);
            Assert.That(
                Vector3.Dot(openLeaf.normalized, Vector3.back),
                Is.GreaterThan(0.95f),
                "The door leaf must swing toward the camera/player.");

            // A Single scene load must discard both old listeners. The next
            // scene then owns one fresh camera/listener, with no persistent tail.
            yield return LoadSceneAndWaitForRoot(foundRoot => root = foundRoot);
            Assert.That(originalCamera == null, Is.True);
            Assert.That(originalListener == null, Is.True);
            Assert.That(extraListener == null, Is.True);
            root.Initialize(DoorTransitionDirection.ExitBar);
            yield return null;
            LogAssert.Expect(LogType.Log,
                new Regex(@"Area capture wrote .*authored-door-exit\.png"));
            AreaCaptureFixture.CaptureCurrentCamera(root.Camera,
                SceneIds.DoorTransition, "authored-door-exit");
            AssertSingleActiveCameraListener(root.Camera);
            Assert.That(
                UnityEngine.Object.FindObjectsByType<AudioListener>(
                    FindObjectsInactive.Include),
                Has.Length.EqualTo(1));
            LogAssert.NoUnexpectedReceived();
        }

        [UnityTest]
        public IEnumerator Catalog_AllDoorSidesHaveMovingHardwareAndMeasuredLeaves()
        {
            DoorTransitionRoot root = null;
            yield return LoadSceneAndWaitForRoot(found => root = found);
            var ids = new System.Collections.Generic.HashSet<string>();
            foreach (DoorView view in Enum.GetValues(typeof(DoorView)))
            {
                var shot = DoorShot.Get(view);
                Assert.That(ids.Add(shot.Resource), Is.True);
                if (!root) root = new GameObject(RootName).AddComponent<DoorTransitionRoot>();
                root.Initialize(shot.id.EndsWith("In", StringComparison.Ordinal)
                    ? DoorTransitionDirection.EnterBar : DoorTransitionDirection.ExitBar, shot, null, 0f);
                yield return null;
                Assert.That(root.ShotId, Is.EqualTo(view.ToString()));
                Assert.That(root.GetComponentInChildren<Collider>(), Is.Null);
                var grip = root.HandlePivot.GetComponentInChildren<Renderer>();
                Assert.That(grip, Is.Not.Null);
                Vector3 point = root.DoorPivot.parent.TransformPoint(shot.grip);
                Assert.That(Vector3.Distance(grip.bounds.ClosestPoint(point), point), Is.LessThan(.01f), shot.id);
                float height = 0f;
                foreach (var part in root.DoorPivot.GetComponentsInChildren<Renderer>())
                    height = Mathf.Max(height, part.bounds.size.y);
                Assert.That(height, Is.EqualTo(shot.height - .036f).Within(.006f), shot.id);
                float eye = root.Camera.transform.localPosition.y;
                float press = DoorTransitionTimeline.DoorOpenStartTime;
                root.ApplyPose(DoorTransitionTimeline.Evaluate(press));
                Assert.That(root.CurrentPose.DoorOpen, Is.Zero, shot.id);
                Assert.That(root.Camera.transform.localPosition.y, Is.LessThan(eye - .02f), shot.id);
                Assert.That(root.Camera.fieldOfView, Is.LessThan(shot.lens), shot.id);
                root.ApplyPose(DoorTransitionTimeline.Evaluate(Mathf.Lerp(press, shot.finish, .1f)));
                Assert.That(root.CurrentPose.HandleTurn, Is.EqualTo(1f).Within(.001f), shot.id);
                root.ApplyPose(DoorTransitionTimeline.Evaluate(Mathf.Lerp(press, shot.finish, .5f)));
                Assert.That(root.CurrentPose.DoorOpen, Is.InRange(.32f, .43f), shot.id);
                Assert.That(root.CurrentPose.HandleTurn, Is.Zero, shot.id);
                foreach (float time in new[] { .24f, .76f })
                {
                    root.ApplyPose(DoorTransitionTimeline.Evaluate(time));
                    if (Environment.GetEnvironmentVariable("BP_DOOR_REVIEW") == "1")
                    {
                        string name = shot.id + (time < .3f ? "-latch" : "-swing");
                        LogAssert.Expect(LogType.Log, new Regex("Area capture wrote .*" + name));
                        AreaCaptureFixture.CaptureCurrentCamera(root.Camera, "DoorReview", name, 640, 360);
                    }
                }
                Assert.That(Quaternion.Angle(root.DoorPivot.localRotation, Quaternion.identity), Is.GreaterThan(10f));
                Assert.That(Vector3.Distance(point, grip.bounds.center), Is.GreaterThan(.1f), shot.id);
                UnityEngine.Object.Destroy(root.gameObject);
                yield return null;
            }
        }

        private static AudioListener AssertSingleActiveCameraListener(
            Camera camera)
        {
            AudioListener[] cameraListeners = camera.GetComponents<AudioListener>();
            Assert.That(cameraListeners, Has.Length.EqualTo(1));
            Assert.That(cameraListeners[0].isActiveAndEnabled, Is.True);
            AudioListener[] activeListeners = Array.FindAll(
                UnityEngine.Object.FindObjectsByType<AudioListener>(),
                listener => listener.isActiveAndEnabled);
            Assert.That(activeListeners, Has.Length.EqualTo(1));
            Assert.That(activeListeners[0], Is.SameAs(cameraListeners[0]));
            return cameraListeners[0];
        }

        private static IEnumerator LoadSceneAndWaitForRoot(
            Action<DoorTransitionRoot> capture)
        {
            AsyncOperation operation = SceneManager.LoadSceneAsync(
                SceneIds.DoorTransition,
                LoadSceneMode.Single);
            Assert.That(operation, Is.Not.Null);

            float deadline =
                Time.realtimeSinceStartup + TimeoutSeconds;
            while (!operation.isDone &&
                   Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }

            Assert.That(
                operation.isDone,
                Is.True,
                "Timed out loading DoorTransition.");

            deadline = Time.realtimeSinceStartup + TimeoutSeconds;
            while (Time.realtimeSinceStartup < deadline)
            {
                Scene scene = SceneManager.GetActiveScene();
                DoorTransitionRoot root = FindExactRoot(scene);
                if (scene.name == SceneIds.DoorTransition &&
                    root != null)
                {
                    capture(root);
                    yield break;
                }

                yield return null;
            }

            Assert.Fail(
                $"Scene '{SceneIds.DoorTransition}' did not create " +
                $"exact root '{RootName}'.");
        }

        private static DoorTransitionRoot FindExactRoot(Scene scene)
        {
            if (!scene.IsValid() || !scene.isLoaded)
            {
                return null;
            }

            GameObject[] roots = scene.GetRootGameObjects();
            for (int index = 0; index < roots.Length; index++)
            {
                if (roots[index].name == RootName)
                {
                    return roots[index]
                        .GetComponent<DoorTransitionRoot>();
                }
            }

            return null;
        }

        private static int CountExactRoots()
        {
            Scene scene = SceneManager.GetActiveScene();
            int count = 0;
            GameObject[] roots = scene.GetRootGameObjects();
            for (int index = 0; index < roots.Length; index++)
            {
                if (roots[index].name == RootName)
                {
                    count++;
                }
            }

            return count;
        }
    }
}
