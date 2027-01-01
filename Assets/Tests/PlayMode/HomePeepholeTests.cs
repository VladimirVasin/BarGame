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
        private static float ReadMix(string parameter)
        {
            Assert.That(GameAudioMixer.Mixer.GetFloat(parameter, out float value), Is.True);
            return value;
        }

        private static Vector3[] SampleCloth(SkinnedMeshRenderer strip)
        {
            var baked = new Mesh();
            try
            {
                strip.BakeMesh(baked);
                return baked.vertices;
            }
            finally { Object.Destroy(baked); }
        }

        [UnityTest, PrebuildSetup(typeof(HomeInteriorCaptureAssetsSetup))]
        public IEnumerator HomeInspectionFlap_QRevealsAndReseals_EStillLocked()
        {
            var input = new InputTestFixture();
            input.Setup();
            var keyboard = InputSystem.AddDevice<Keyboard>();
            var mouse = InputSystem.AddDevice<Mouse>();
            bool focused = GameCursor.ApplicationFocused;
            float previousDelta = Time.captureDeltaTime;
            try
            {
                Time.captureDeltaTime = 1f / 24f;
                GameSessionState.BeginNewGame();
                GameSessionState.TryStartGameTimeAt(5 * 60 + 5);
                GameSessionState.PrepareHomeArrival(HomeArrivalKind.Normal);
                GameSessionState.EnterHome();
                yield return SceneManager.LoadSceneAsync(SceneIds.HomeInterior);
                var home = Object.FindAnyObjectByType<HomeInteriorRoot>();
                GameCursor.SetApplicationFocused(true);
                var camera = home.CameraFollow.Camera;
                var player = home.Player;
                var door = home.LockedRoomDoor;
                var flap = door.Inspection;
                var score = home.GetComponentInChildren<HomeInspectionMusicPlayer>(true);
                Assert.That(score.ActiveClip, Is.Not.Null);
                Assert.That(score.ActiveClip.loadType, Is.EqualTo(AudioClipLoadType.Streaming));
                Assert.That(score.ActiveClip.channels, Is.EqualTo(2));
                Assert.That(score.Source.loop, Is.True);
                Assert.That(score.NormalizedGain, Is.Zero);
                Assert.That(home.Music.IsPlaybackSuppressed, Is.False);
                var plan = door.GetComponent<PlayerDoorActionTarget>().Plan;
                player.Motor.Teleport(plan.EntryRootPosition);
                player.GameObject.transform.rotation = plan.EntryRotation;
                Physics.SyncTransforms();
                home.CameraFollow.RotateYaw(Mathf.DeltaAngle(camera.transform.eulerAngles.y, 0f));
                home.CameraFollow.Snap();
                yield return null;
                yield return null;
                Assert.That(player.Interactor.ActiveInteractable, Is.SameAs(door));
                Assert.That(flap.Revealed, Is.False);
                float dryGain = ReadMix(HomeToiletUnderwaterEffect.GainParameter);
                float dryCutoff = ReadMix(HomeToiletUnderwaterEffect.CutoffParameter);
                float near = camera.nearClipPlane;
                var probe = home.gameObject.AddComponent<PeepholePoseProbe>();
                int step = 0;
                float worst = 0f;
                bool fadingOut = false, fadingIn = false, overlap = false;
                float[] times = { .28f, .455f, .65f, .785f, .827f, .93f };
                probe.Sample = () =>
                {
                    if (home.AnimatedInteraction.Phase != PlayerAnimatedInteractionPhase.Entering) return;
                    float t = home.AnimatedInteraction.PhaseProgress;
                    if (t < .37f)
                        fadingOut |= home.Music.IsPlaybackSuppressed && score.NormalizedGain == 0f;
                    if (t >= .37f && t < .54f)
                        fadingIn |= score.NormalizedGain > 0f && score.NormalizedGain < 1f;
                    overlap |= home.Music.NormalizedGain > .001f && score.NormalizedGain > .001f;
                    if (t >= .29f && t <= .54f)
                        worst = Mathf.Max(worst, Vector3.Distance(flap.Hand.position, flap.Grip));
                    if (step < times.Length && t >= times[step]) Capture("entry-" + step++);
                };
                input.Press(keyboard.qKey, queueEventOnly: true);
                yield return null;
                input.Release(keyboard.qKey, queueEventOnly: true);
                for (int i = 0; i < 260 && !flap.Viewing; ++i) yield return null;
                probe.Sample = null;
                yield return null;
                Assert.That(flap.Viewing && flap.Revealed, Is.True);
                Assert.That(home.Music.IsPlaybackSuppressed, Is.True);
                Assert.That(fadingOut, Is.True, "Home must yield while reaching for the bolt");
                Assert.That(fadingIn, Is.True, $"No rise during hinge swing. At reveal {score.PlaybackState}, " +
                    $"gain {score.NormalizedGain}, clip {score.ActiveClip.loadState}, Home {home.Music.PlaybackState}");
                Assert.That(overlap, Is.False);
                Assert.That(score.NormalizedGain, Is.EqualTo(1f).Within(.001f));
                Assert.That(ReadMix(HomeToiletUnderwaterEffect.GainParameter), Is.EqualTo(dryGain).Within(.1f));
                Assert.That(ReadMix(HomeToiletUnderwaterEffect.CutoffParameter), Is.EqualTo(dryCutoff).Within(1f));
                Assert.That(player.Motor.InputEnabled || player.Interactor.InputEnabled, Is.False);
                Assert.That(home.Room.Find("Home Locked Room Collision").GetComponent<BoxCollider>().enabled, Is.True);
                Capture("portrait");
                Transform body = home.Room.Find("Bedroom behind shutter/Suspension");
                var lamp = body.parent.Find("Home Locked Room Interior Shade").GetComponent<Light>();
                var window = body.parent.Find("Curtain light").GetComponent<Light>();
                Assert.That(lamp.isActiveAndEnabled && lamp.intensity > 0f && lamp.type == LightType.Point, Is.True);
                Assert.That(window.isActiveAndEnabled && window.intensity > 0f && window.shadows == LightShadows.Soft, Is.True);
                Assert.That((camera.cullingMask & (1 << lamp.gameObject.layer)), Is.Not.Zero);
                Transform eye = body.Find("Neck/Eye");
                Transform hair = body.Find("Neck/Loose hair");
                Assert.That(hair.GetComponentsInChildren<MeshRenderer>().Length, Is.GreaterThanOrEqualTo(3));
                var pelvis = body.Find("Pelvis");
                var legs = pelvis.Find("Legs");
                var gauze = body.parent.Find("Home Locked Room Interior BodyGauze").GetComponent<SkinnedMeshRenderer>();
                var skins = body.parent.GetComponentsInChildren<SkinnedMeshRenderer>();
                foreach (var skin in skins)
                {
                    Assert.That(skin.sharedMesh.bindposes.Length, Is.EqualTo(4));
                    CollectionAssert.AreEqual(new[] { body.parent, body, pelvis, legs }, skin.bones);
                }
                var strips = Array.FindAll(skins, s => s.name.StartsWith("Home Locked Room Interior Web", StringComparison.Ordinal));
                Assert.That(strips.Length, Is.EqualTo(2));
                foreach (var strip in strips)
                {
                    // A section spans one eighth of a ribbon. Stale indices can
                    // instead connect unrelated ribbons across the bedroom.
                    var vertices = SampleCloth(strip);
                    var triangles = strip.sharedMesh.triangles;
                    float longest = 0f;
                    for (int i = 0; i < triangles.Length; i++)
                    {
                        int next = i % 3 == 2 ? i - 2 : i + 1;
                        longest = Mathf.Max(longest, Vector3.Distance(vertices[triangles[i]], vertices[triangles[next]]));
                    }
                    Assert.That(longest, Is.LessThan(.45f), strip.name);
                }
                var rest = body.localRotation;
                var left = new Vector3[strips.Length][];
                var previousHead = eye.parent.localRotation;
                var restingChest = body.localPosition;
                var previousChest = restingChest;
                var previousPelvis = pelvis.localRotation;
                var previousLegs = legs.localRotation;
                float chestStep = 0f, pelvisStep = 0f, legStep = 0f;
                var restingWrap = SampleCloth(gauze);
                float footTravel = 0f;
                float headStep = 0f, hairLag = 0f;
                float minimumOpening = 1f, swing = 0f;
                for (int i = 0; i < 65; i++)
                {
                    minimumOpening = Mathf.Min(minimumOpening, eye.localScale.y);
                    swing = Mathf.Max(swing, Quaternion.Angle(body.localRotation, rest));
                    headStep = Mathf.Max(headStep, Quaternion.Angle(previousHead, eye.parent.localRotation));
                    previousHead = eye.parent.localRotation;
                    chestStep = Mathf.Max(chestStep, Vector3.Distance(previousChest, body.localPosition));
                    pelvisStep = Mathf.Max(pelvisStep, Quaternion.Angle(previousPelvis, pelvis.localRotation));
                    legStep = Mathf.Max(legStep, Quaternion.Angle(previousLegs, legs.localRotation));
                    previousChest = body.localPosition;
                    previousPelvis = pelvis.localRotation;
                    previousLegs = legs.localRotation;
                    if (i >= 10 && i <= 16)
                    {
                        // A rigid swing would leave the feet fixed in the chest's frame.
                        var wrap = SampleCloth(gauze);
                        var undoSwing = Quaternion.Inverse(body.localRotation);
                        for (int v = 0; v < wrap.Length; ++v)
                        {
                            if (restingWrap[v].y > .6f) continue;
                            var relative = undoSwing * (wrap[v] - body.localPosition);
                            var initial = Quaternion.Inverse(rest) * (restingWrap[v] - restingChest);
                            footTravel = Mathf.Max(footTravel, Vector3.Distance(initial, relative));
                        }
                    }
                    hairLag = Mathf.Max(hairLag, Quaternion.Angle(hair.localRotation, Quaternion.identity));
                    if (i == 19)
                        for (int s = 0; s < strips.Length; s++) left[s] = SampleCloth(strips[s]);
                    if (i == 52)
                    {
                        for (int s = 0; s < strips.Length; s++)
                        {
                            var right = SampleCloth(strips[s]);
                            var weights = strips[s].sharedMesh.boneWeights;
                            float wall = 0f, inner = 0f, middle = 0f;
                            bool pinned = false;
                            for (int v = 0; v < weights.Length; v++)
                            {
                                float travel = Vector3.Distance(left[s][v], right[v]);
                                var w = weights[v];
                                float pin = w.boneIndex0 == 0 ? w.weight0 : w.boneIndex1 == 0 ? w.weight1 :
                                    w.boneIndex2 == 0 ? w.weight2 : 0f;
                                if (Mathf.Abs(pin - .5f) < .001f) middle = Mathf.Max(middle, travel);
                                if (pin < .001f) inner = Mathf.Max(inner, travel);
                                if (pin > .999f) { pinned = true; wall = Mathf.Max(wall, travel); }
                            }
                            Assert.That(pinned && wall < .001f, Is.True, strips[s].name);
                            Assert.That(inner, Is.GreaterThan(.06f));
                            Assert.That(middle, Is.GreaterThan(.02f));
                        }
                    }
                    if ((i >= 10 && i <= 16) || i == 19 || i == 45) Capture("motion-" + i);
                    yield return null;
                }
                Assert.That(minimumOpening, Is.LessThan(.15f));
                Assert.That(swing, Is.GreaterThan(.5f));
                Assert.That(headStep, Is.GreaterThan(8f));
                Assert.That(chestStep, Is.GreaterThan(.04f));
                Assert.That(pelvisStep, Is.GreaterThan(5f));
                Assert.That(legStep, Is.GreaterThan(5f));
                Assert.That(footTravel, Is.GreaterThan(.06f));
                Assert.That(hairLag, Is.GreaterThan(3f));
                var pose = new Pose(camera.transform.position, camera.transform.rotation);
                Assert.That(Vector3.Distance(pose.position, home.Room.TransformPoint(HomeLockedRoomPlan.Lens)), Is.LessThan(.001f));
                input.Set(mouse.delta, new Vector2(320, 190), queueEventOnly: true);
                for (int i = 0; i < 10; i++) yield return null;
                Capture("pan");
                Assert.That(Quaternion.Angle(pose.rotation, camera.transform.rotation), Is.InRange(2f, 18f));
                input.Press(keyboard.qKey, queueEventOnly: true);
                yield return null;
                input.Release(keyboard.qKey, queueEventOnly: true);
                for (int i = 0; i < 120 && !player.Interactor.InputEnabled; ++i) yield return null;
                yield return null;
                Assert.That(flap.Revealed || flap.Viewing || BarMinigameModalLock.IsAnyLocked, Is.False);
                Assert.That(home.Music.IsPlaybackSuppressed, Is.False);
                Assert.That(camera.nearClipPlane, Is.EqualTo(near));
                Assert.That(player.Motor.InputEnabled && player.Interactor.InputEnabled, Is.True);
                Capture("returned");
                Assert.That(lamp.isActiveAndEnabled || window.isActiveAndEnabled, Is.False);
                Assert.That(score.NormalizedGain, Is.Zero);
                Assert.That(home.Music.NormalizedGain, Is.GreaterThan(0f));
                Assert.That(score.FollowInteractionClock || home.Music.FollowInteractionClock, Is.False);
                // A second look must start closed, including in the last apartment preset.
                Assert.That(home.DebugWindow.Open(), Is.True);
                Assert.That(home.DebugWindow.TrySetHomeAppearance(7), Is.True);
                Assert.That(home.DebugWindow.Close(), Is.True);
                yield return null;
                yield return null;
                yield return null;
                input.Press(keyboard.qKey, queueEventOnly: true);
                yield return null;
                input.Release(keyboard.qKey, queueEventOnly: true);
                for (int i = 0; i < 260 && !flap.Viewing; ++i) yield return null;
                Assert.That(flap.Viewing && flap.Revealed, Is.True);
                Capture("late");
                Assert.That(home.Music.IsPlaybackSuppressed, Is.True);
                flap.enabled = false;
                Assert.That(home.Music.IsPlaybackSuppressed, Is.False);
                Assert.That(flap.Revealed || home.InteractionPrompt.HasHeldPage ||
                    BarMinigameModalLock.IsAnyLocked || home.CameraFollow.PresentationSuspended, Is.False);
                Assert.That(camera.nearClipPlane, Is.EqualTo(near));
                flap.enabled = true;
                yield return null;
                yield return null;
                input.Press(keyboard.eKey, queueEventOnly: true);
                yield return null;
                input.Release(keyboard.eKey, queueEventOnly: true);
                for (int i = 0; i < 150 && home.InteractionPrompt.PromptKey != door.LockedKey; ++i) yield return null;
                Assert.That(home.InteractionPrompt.PromptKey, Is.EqualTo(door.LockedKey));
                Assert.That(flap.Revealed, Is.False);
                Assert.That(step, Is.EqualTo(times.Length));
                Assert.That(worst, Is.LessThan(.015f), "Hand lost the shutter grip");

                void Capture(string label)
                {
                    if (Environment.GetEnvironmentVariable("BP_FLAP_FRAMES") != "1") return;
                    Assert.That(AudioListener.volume, Is.Zero);
                    AreaCaptureFixture.CaptureCurrentCamera(camera, "Tooling/HomeFlap", label, 1280, 720);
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
