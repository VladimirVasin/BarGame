using System;
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace BarPromenade.Tests.PlayMode
{
    // The interaction and its contact corrections run after the test coroutine.
    [DefaultExecutionOrder(990)]
    internal sealed class PeepholePoseProbe : MonoBehaviour
    {
        internal Action Sample;
        private void LateUpdate() => Sample?.Invoke();
    }

    public sealed class HomePeepholeTests
    {
        [UnityTest]
        public IEnumerator HomePeephole_QLooksAndReturns_EOpens()
        {
            var input = new InputTestFixture();
            input.Setup();
            var keyboard = InputSystem.AddDevice<Keyboard>();
            var mouse = InputSystem.AddDevice<Mouse>();
            bool focused = GameCursor.ApplicationFocused;
            float previousDelta = Time.captureDeltaTime;
            try
            {
                Time.captureDeltaTime = 1f / 30f;
                GameSessionState.BeginNewGame();
                GameSessionState.TryStartGameTimeAt(12 * 60);
                GameSessionState.PrepareHomeArrival(HomeArrivalKind.Normal);
                GameSessionState.EnterHome();
                yield return SceneManager.LoadSceneAsync(SceneIds.HomeInterior);
                var home = Object.FindAnyObjectByType<HomeInteriorRoot>();
                GameCursor.SetApplicationFocused(true);
                var camera = home.CameraFollow.Camera;
                var player = home.Player;
                var eye = home.Exit.Peephole;
                var head = player.GameObject.GetComponentInChildren<Player3DAssetRegistry>().Anchors.Head;
                var leftEye = head.Find("face.eye.L");
                var rightEye = head.Find("face.eye.R");
                var probe = eye.gameObject.AddComponent<PeepholePoseProbe>();
                var door = home.Room.Find("Home Entrance Door/Home Exit Door");
                var glass = door.parent.Find("Home Entry Door Peephole/Eyepiece Glass").GetComponent<Renderer>();
                Assert.That(glass.enabled && glass.gameObject.activeInHierarchy, Is.True);
                Assert.That(Vector3.Distance(glass.bounds.center, eye.LensPoint), Is.LessThan(.003f));
                var closed = door.rotation;
                var dock = home.Exit.GetComponent<PlayerDoorActionTarget>().Plan;
                player.Motor.Teleport(dock.EntryRootPosition + Vector3.forward * .65f);
                player.GameObject.transform.rotation = dock.EntryRotation;
                Physics.SyncTransforms();
                home.CameraFollow.RotateYaw(Mathf.DeltaAngle(camera.transform.eulerAngles.y, 180f));
                home.CameraFollow.Snap();
                yield return null;
                yield return null;
                Assert.That(player.Interactor.ActiveInteractable, Is.SameAs(home.Exit));
                Assert.That(home.InteractionPrompt.GetDisplayedTextAt(Time.unscaledTime),
                    Is.EqualTo("E — открыть дверь / Q — дверной глазок"));
                float far = camera.farClipPlane;
                float dryGain = ReadMix(HomeToiletUnderwaterEffect.GainParameter);
                float dryCutoff = ReadMix(HomeToiletUnderwaterEffect.CutoffParameter);
                Capture("approach");

                for (int pass = 0; pass < 3; pass++)
                {
                    if (pass == 2) GameSessionState.CommitHomeSleepAppearance();
                    input.Press(keyboard.qKey, queueEventOnly: true);
                    int step = 0;
                    Vector3 left = default, right = default;
                    probe.Sample = () =>
                    {
                        left = leftEye.position;
                        right = rightEye.position;
                        var action = home.AnimatedInteraction;
                        if (eye.Viewing) return;
                        if (step == 0 && action.Phase == PlayerAnimatedInteractionPhase.Entering && action.PhaseProgress > .36f ||
                            step == 1 && eye.Braced ||
                            step == 2 && action.Phase == PlayerAnimatedInteractionPhase.Looping)
                        {
                            if (pass == 0) Capture("reach-" + step);
                            ++step;
                        }
                    };
                    for (int frame = 0; frame < 180 && !eye.Viewing; ++frame) yield return null;
                    input.Release(keyboard.qKey, queueEventOnly: true);
                    yield return null;
                    Assert.That(eye.Viewing && home.InteractionPrompt.IsHeldBy(eye), Is.True);
                    Assert.That(step, Is.EqualTo(3), "Both palms must plant before the view changes");
                    Assert.That(eye.Braced, Is.True);
                    Assert.That(Vector3.Distance(player.Motor.transform.position,
                        eye.Dock + Vector3.up * PlayerFactory.GroundedRootOffset), Is.LessThan(.03f));
                    Assert.That(Vector3.Distance(left, eye.LensPoint), Is.LessThan(.018f),
                        $"Left eye {left:F4}, lens {eye.LensPoint:F4}");
                    Assert.That(Vector3.Distance(right, eye.LensPoint), Is.GreaterThan(.06f));
                    Assert.That(player.Motor.InputEnabled || player.Interactor.InputEnabled, Is.False);
                    Assert.That(SceneTransitionService.IsTransitioning, Is.False);
                    Assert.That(door.rotation, Is.EqualTo(closed));
                    var landing = home.transform.Find("Peephole Landing/Apartment Stairwell");
                    Assert.That(landing.Find("Corrupted Cat Stone Relief") != null, Is.EqualTo(pass == 2));
                    Assert.That(landing.Find("Stairwell Labyrinth"), Is.Null);
                    Assert.That(camera.transform.forward.x, Is.LessThan(-.95f));
                    Assert.That(home.CameraFollow.PeepholeLook, Is.EqualTo(Vector2.zero));
                    Assert.That(camera.fieldOfView, Is.EqualTo(128f));
                    Assert.That(ReadMix(HomeToiletUnderwaterEffect.GainParameter), Is.GreaterThan(dryGain - 1f));
                    if (pass != 1) Capture(pass == 0 ? "landing" : "after-sleep");

                    var centre = camera.transform.rotation;
                    var pivot = camera.transform.position;
                    float sign = pass == 1 ? -1f : 1f;
                    input.Set(mouse.delta, new Vector2(480f, -320f) * sign, queueEventOnly: true);
                    yield return null;
                    Assert.That(Quaternion.Angle(centre, camera.transform.rotation), Is.InRange(.1f, 14f));
                    for (int frame = 0; frame < 16; frame++) yield return null;
                    var angles = camera.transform.eulerAngles;
                    Assert.That(Mathf.DeltaAngle(centre.eulerAngles.y, angles.y), Is.EqualTo(sign * 14f).Within(.15f));
                    Assert.That(Mathf.DeltaAngle(centre.eulerAngles.x, angles.x), Is.EqualTo(sign * 9f).Within(.15f));
                    Assert.That(camera.transform.position, Is.EqualTo(pivot));
                    Assert.That(eye.Braced, Is.True);
                    Assert.That(Vector3.Distance(left, eye.LensPoint), Is.LessThan(.018f));
                    Assert.That(door.rotation, Is.EqualTo(closed));
                    Assert.That(ReadMix(HomeToiletUnderwaterEffect.GainParameter), Is.InRange(dryGain - 8f, dryGain - 1f));
                    for (int frame = 0; frame < 12; frame++) yield return null;
                    Assert.That(ReadMix(HomeToiletUnderwaterEffect.GainParameter), Is.EqualTo(dryGain - 9f).Within(.1f));
                    Assert.That(ReadMix(HomeToiletUnderwaterEffect.CutoffParameter), Is.EqualTo(2400f).Within(1f));
                    Capture(pass == 0 ? "stairs" : pass == 1 ? "ceiling" : "after-sleep-stairs");

                    input.Press(keyboard.eKey, queueEventOnly: true);
                    yield return null;
                    input.Release(keyboard.eKey, queueEventOnly: true);
                    yield return null;
                    Assert.That(eye.Viewing, Is.True);
                    probe.Sample = null;
                    if (pass == 1)
                    {
                        eye.enabled = false;
                        eye.enabled = true;
                    }
                    else
                    {
                        input.Press(keyboard.qKey, queueEventOnly: true);
                        yield return null;
                        input.Release(keyboard.qKey, queueEventOnly: true);
                        for (int frame = 0; frame < 3; frame++) yield return null;
                        if (pass == 0) probe.Sample = () => Capture("withdraw");
                        yield return null;
                        probe.Sample = null;
                        Assert.That(ReadMix(HomeToiletUnderwaterEffect.GainParameter), Is.InRange(dryGain - 8f, dryGain - 1f));
                    }
                    for (int frame = 0; frame < 90 && !player.Interactor.InputEnabled; ++frame) yield return null;
                    yield return null;
                    Assert.That(eye.Viewing || home.InteractionPrompt.HasHeldPage || BarMinigameModalLock.IsAnyLocked, Is.False);
                    Assert.That(player.Motor.InputEnabled && player.Interactor.InputEnabled, Is.True);
                    Assert.That(camera.farClipPlane, Is.EqualTo(far));
                    Assert.That(home.CameraFollow.PeepholeLook, Is.Null);
                    Assert.That(eye.Braced, Is.False);
                    Assert.That(ReadMix(HomeToiletUnderwaterEffect.GainParameter), Is.EqualTo(dryGain).Within(.1f));
                    Assert.That(ReadMix(HomeToiletUnderwaterEffect.CutoffParameter), Is.EqualTo(dryCutoff).Within(1f));
                    Assert.That(camera.transform.position.y, Is.GreaterThan(0f));
                    Assert.That(player.Interactor.ActiveInteractable, Is.SameAs(home.Exit));
                }

                Assert.That(GameSessionState.TrySetDebugGameDay(2), Is.True);
                input.Press(keyboard.eKey, queueEventOnly: true);
                yield return null;
                input.Release(keyboard.eKey, queueEventOnly: true);
                Assert.That(SceneTransitionService.IsTransitioning, Is.True);
                for (int frame = 0; frame < 900 && SceneTransitionService.IsTransitioning; ++frame) yield return null;
                Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(SceneIds.StairwellInterior));
                Assert.That(SceneTransitionService.IsTransitioning, Is.False);

                static float ReadMix(string parameter)
                {
                    Assert.That(GameAudioMixer.Mixer.GetFloat(parameter, out float value), Is.True);
                    return value;
                }

                void Capture(string name)
                {
                    if (Environment.GetEnvironmentVariable("BP_PEEPHOLE_FRAMES") != "1") return;
                    Assert.That(AudioListener.volume, Is.Zero);
                    AreaCaptureFixture.CaptureCurrentCamera(camera, "Tooling/Peephole", name);
                }
            }
            finally
            {
                Time.captureDeltaTime = previousDelta;
                GameCursor.SetApplicationFocused(focused);
                input.TearDown();
                GameSessionState.BeginNewGame();
            }
        }
    }
}
