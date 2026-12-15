using System.Collections;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace BarPromenade.Tests.PlayMode
{
    public sealed partial class CombatTestPlayModeTests
    {
        private readonly List<string> pistolGeometryIssues = new List<string>();

        [Category("CombatMigrationPending")]
        [Ignore("Migration pending: this scenario has not been adapted to current zombie and warehouse contracts.")]
        [UnityTest]
        public IEnumerator Range_UnfocusedPistolCarryKeepsBothArmsWalkingAndCanAim()
        {
            var input = new InputTestFixture();
            Keyboard keyboard = null;
            Mouse mouse = null;
            PistolCameraContinuityProbe probe = null;
            try
            {
                input.Setup();
                keyboard = InputSystem.AddDevice<Keyboard>();
                mouse = InputSystem.AddDevice<Mouse>();
                yield return SceneManager.LoadSceneAsync(SceneIds.MainMenu, LoadSceneMode.Single);
                Assert.That(CombatTestStartService.TryStart(CombatWeaponId.Pistol), Is.True);
                yield return AwaitSelectedCombatRange();
                PlacePair(8f);
                root.SendMessage("OnApplicationFocus", true);
                GameInput.HandleApplicationFocus(true);
                Assert.That(root.SetOpponentFocus(false), Is.True);
                root.AutomaticSimulation = true;
                for (int frame = 0; frame < 30; frame++) yield return null;
                yield return CapturePistolNearViews("ordinary-idle");
                AssertPistolOrdinaryIdle();

                var visual = (Player3DCharacterPresentation)root.Player.Visual;
                var hands = root.Hero.GetComponentInChildren<NpcHandPose>();
                input.Press(keyboard.wKey, queueEventOnly: true);
                for (int frame = 0; frame < 18; frame++) yield return null;
                Assert.That(visual.CurrentLocomotionState, Is.EqualTo(Player3DLocomotionState.Walk),
                    WalkingDiagnostic("Pistol W without focus", root.Hero.transform.position));
                Vector3 start = root.Hero.transform.position;
                Transform left = CityPedestrianHandProps.FindSocket(root.Hero.DamageRigRoot, "upper_arm.L");
                Transform right = CityPedestrianHandProps.FindSocket(root.Hero.DamageRigRoot, "upper_arm.R");
                Assert.That(left != null && right != null, Is.True);
                Quaternion leftStart = left.localRotation, rightStart = right.localRotation;
                float leftSwing = 0f, rightSwing = 0f, gripError = 0f;
                int samples = 0;
                bool ordinaryWalk = true;
                var legs = new WalkingLegProbe(root.Hero);
                probe = root.gameObject.AddComponent<PistolCameraContinuityProbe>();
                probe.Sample = () =>
                {
                    samples++;
                    leftSwing = Mathf.Max(leftSwing, Quaternion.Angle(leftStart, left.localRotation));
                    rightSwing = Mathf.Max(rightSwing, Quaternion.Angle(rightStart, right.localRotation));
                    gripError = Mathf.Max(gripError,
                        Vector3.Distance(root.Hero.Weapon.transform.position, hands.CylinderCentre(false)));
                    ordinaryWalk &= !visual.OwnsClip(root.Hero) && visual.OwnsCarryPose(root.Hero) &&
                        !root.Hero.Pistol.AimRequested && hands.LeftGripWeight == 0f && hands.RightGripWeight > .99f;
                    legs.Sample();
                };
                for (int frame = 0; frame < 48; frame++)
                {
                    yield return null;
                    if (frame == 12 || frame == 30)
                        yield return CaptureFocusGameView("pistol-free-walk-" + frame);
                }
                probe.Sample = null;
                Assert.That(samples, Is.GreaterThanOrEqualTo(40));
                Assert.That(ordinaryWalk, Is.True, "Free walking must keep the ordinary gait and a one-handed grip.");
                Assert.That(leftSwing, Is.GreaterThan(2f), "The left arm must swing through the walking cycle.");
                Assert.That(rightSwing, Is.GreaterThan(2f), "The armed right arm must swing through the walking cycle.");
                Assert.That(gripError, Is.LessThan(.001f), "The moving palm must retain the pistol every completed frame.");
                Assert.That(Vector3.Distance(start, root.Hero.transform.position), Is.GreaterThan(.25f));
                legs.AssertMoving(2f, "The same walk must animate the legs and both arms.");

                input.Release(keyboard.wKey, queueEventOnly: true);
                for (int frame = 0; frame < 40; frame++) yield return null;
                AssertPistolOrdinaryIdle();

                var transitionFrames = new List<PistolTransitionFrame>();
                var armBones = new Transform[6];
                string[] armNames = { "upper_arm.L", "forearm.L", "hand.L", "upper_arm.R", "forearm.R", "hand.R" };
                for (int index = 0; index < armBones.Length; index++)
                {
                    armBones[index] = CityPedestrianHandProps.FindSocket(root.Hero.DamageRigRoot, armNames[index]);
                    Assert.That(armBones[index], Is.Not.Null, armNames[index]);
                }
                probe.Sample = () => transitionFrames.Add(ReadPistolTransitionFrame(armBones, hands));
                yield return null;
                PistolTransitionFrame idle = transitionFrames[transitionFrames.Count - 1];
                int shotsBeforeRaise = root.Hero.Pistol.ShotSequence;
                int queuedInputFrame = Time.frameCount;
                input.Press(mouse.rightButton, queueEventOnly: true);
                yield return WaitFor(() => probe.CompletedFrame > queuedInputFrame,
                    "The queued aim input needs a completed gameplay frame.");
                Assert.That(root.Hero.Pistol.AimRequested, Is.True,
                    $"Completed aim input: held={mouse.rightButton.isPressed}, body={root.Hero.PistolBodyAvailable}, " +
                    $"gameplay={GameInput.CanRead(GameInputContext.Gameplay)}, freeCamera={root.CameraFollow.FreeAimActive}.");
                queuedInputFrame = Time.frameCount;
                input.Press(mouse.leftButton, queueEventOnly: true);
                yield return WaitFor(() => probe.CompletedFrame > queuedInputFrame,
                    "The early trigger needs a completed gameplay frame.");
                input.Release(mouse.leftButton, queueEventOnly: true);
                Assert.That(root.Hero.Pistol.ShotSequence, Is.EqualTo(shotsBeforeRaise),
                    "An early raise trigger must be rejected rather than deferred.");
                Assert.That(root.PistolCrosshairExpansion, Is.Zero,
                    "A rejected raise trigger cannot animate the crosshair.");
                for (int frame = 0; frame < 39; frame++)
                {
                    yield return null;
                    if (frame == 5) yield return CaptureFocusGameView("pistol-aim-enter-middle");
                }
                Assert.That(root.Hero.Pistol.IsAiming && root.CameraFollow.FreeAimActive, Is.True);
                Assert.That(visual.OwnsClip(root.Hero), Is.True);
                Assert.That(visual.OwnsCarryPose(root.Hero), Is.False);
                Assert.That(root.Hero.PistolSupportError, Is.LessThan(.02f));
                Assert.That(root.Hero.PistolVisualAimProgress, Is.EqualTo(1f).Within(.0001f));
                PistolTransitionFrame aimed = transitionFrames[transitionFrames.Count - 1];
                AssertPistolTransitionFrames(transitionFrames, armNames, "Idle to aim");
                AssertPistolCameraHasIntermediateFrames(transitionFrames, idle.Camera, aimed.Camera, "Idle to aim");
                yield return CaptureFocusGameView("pistol-free-walk-to-aim");

                transitionFrames.Clear();
                yield return null;
                input.Release(mouse.rightButton, queueEventOnly: true);
                for (int frame = 0; frame < 60; frame++)
                {
                    yield return null;
                    if (frame == 6) yield return CaptureFocusGameView("pistol-aim-exit-middle");
                }
                AssertPistolTransitionFrames(transitionFrames, armNames, "Aim to idle");
                AssertPistolCameraHasIntermediateFrames(transitionFrames, aimed.Camera,
                    transitionFrames[transitionFrames.Count - 1].Camera, "Aim to idle");
                Assert.That(root.Hero.PistolVisualAimProgress, Is.Zero);

                // A tap never reaches aim, and reversing an unfinished lower
                // must retain the last rendered camera, joints and grip weight.
                transitionFrames.Clear();
                yield return null;
                input.Press(mouse.rightButton, queueEventOnly: true);
                for (int frame = 0; frame < 2; frame++) yield return null;
                Assert.That(root.Hero.PistolVisualAimProgress, Is.InRange(.01f, .99f));
                input.Release(mouse.rightButton, queueEventOnly: true);
                for (int frame = 0; frame < 40; frame++) yield return null;
                AssertPistolTransitionFrames(transitionFrames, armNames, "Short aim tap");
                AssertPistolOrdinaryIdle();

                transitionFrames.Clear();
                yield return null;
                input.Press(mouse.rightButton, queueEventOnly: true);
                for (int frame = 0; frame < 6; frame++) yield return null;
                Assert.That(root.Hero.PistolVisualAimProgress, Is.InRange(.1f, .9f));
                input.Release(mouse.rightButton, queueEventOnly: true);
                for (int frame = 0; frame < 3; frame++) yield return null;
                Assert.That(root.Hero.PistolVisualAimProgress, Is.InRange(.01f, .9f));
                input.Press(mouse.rightButton, queueEventOnly: true);
                for (int frame = 0; frame < 40; frame++) yield return null;
                AssertPistolTransitionFrames(transitionFrames, armNames, "Reverse unfinished aim");
                Assert.That(root.Hero.PistolVisualAimProgress, Is.EqualTo(1f).Within(.0001f));
                Assert.That(hands.LeftGripWeight, Is.EqualTo(CombatPistolAssetProvider.SupportGripWeight).Within(.001f));
                Assert.That(root.Hero.PistolSupportError, Is.LessThan(.02f));
                AssertPistolCameraShotReady("Reversed aim endpoint");
                probe.Sample = null;

                // Keep the verified aim and move the passive target aside so
                // accepted shots exercise the HUD without a body hit-stop.
                root.Opponent.ResetActor(root.Opponent.transform.position + Vector3.right * 4f,
                    root.Opponent.transform.forward);
                for (int frame = 0; frame < 30; frame++) yield return null;
                AssertPistolCameraShotReady("Crosshair shot");
                Assert.That(root.PistolCrosshairExpansion, Is.Zero);
                yield return CaptureFocusGameView("pistol-crosshair-rest");
                int shots = root.Hero.Pistol.ShotSequence;
                queuedInputFrame = Time.frameCount;
                input.Press(mouse.leftButton, queueEventOnly: true);
                yield return WaitFor(() => probe.CompletedFrame > queuedInputFrame,
                    "The accepted trigger needs a completed gameplay frame.");
                input.Release(mouse.leftButton, queueEventOnly: true);
                Assert.That(root.Hero.Pistol.ShotSequence, Is.EqualTo(shots + 1));
                Assert.That(root.PistolCrosshairExpansion, Is.GreaterThan(0f),
                    "A committed shot must start its crosshair impulse in the same live frame.");
                float pausedExpansion = root.PistolCrosshairExpansion;
                Assert.That(root.PauseMenu.Open(), Is.True);
                root.Tick(.8f);
                for (int frame = 0; frame < 3; frame++) yield return null;
                Assert.That(root.PistolCrosshairExpansion, Is.EqualTo(pausedExpansion).Within(.0001f),
                    "Pause must hold the impulse clock while its HUD is hidden.");
                Assert.That(root.PauseMenu.Cancel(), Is.True);
                yield return WaitFor(() => GameInput.CanRead(GameInputContext.Gameplay), "Pause did not release the crosshair impulse.");
                yield return null;
                Assert.That(root.PistolCrosshairExpansion, Is.GreaterThan(0f), "The held impulse must resume with aiming after pause.");
                root.AutomaticSimulation = false;
                yield return CaptureFocusGameView("pistol-crosshair-shot-impulse");
                root.AutomaticSimulation = true;
                for (int frame = 0; frame < 30; frame++) yield return null;
                Assert.That(root.PistolCrosshairExpansion, Is.Zero, "The crosshair must settle back to its original size.");
                Assert.That(root.Hero.Pistol.ShotSequence, Is.EqualTo(shots + 1), "Holding a button cannot replay its trigger.");
                yield return CaptureFocusGameView("pistol-crosshair-recovered");
                queuedInputFrame = Time.frameCount;
                input.Press(mouse.leftButton, queueEventOnly: true);
                yield return WaitFor(() => probe.CompletedFrame > queuedInputFrame,
                    "The second trigger needs a completed gameplay frame.");
                queuedInputFrame = Time.frameCount;
                input.Release(mouse.leftButton, queueEventOnly: true);
                Assert.That(root.Hero.Pistol.ShotSequence, Is.EqualTo(shots + 2));
                yield return WaitFor(() => probe.CompletedFrame > queuedInputFrame,
                    "The trigger release must be consumed before releasing the other mouse button.");
                Assert.That(root.PistolCrosshairExpansion, Is.GreaterThan(0f));
                queuedInputFrame = Time.frameCount;
                input.Release(mouse.rightButton, queueEventOnly: true);
                yield return WaitFor(() => probe.CompletedFrame > queuedInputFrame,
                    "Releasing aim needs a completed gameplay frame.");
                Assert.That(root.PistolCrosshairExpansion, Is.Zero, "Hiding aim must clear a live impulse immediately.");
                for (int frame = 0; frame < 60; frame++) yield return null;
                yield return CapturePistolNearViews("ordinary-idle-after-aim");
                AssertPistolOrdinaryIdle();
            }
            finally
            {
                if (root != null) root.AutomaticSimulation = false;
                if (probe != null) Object.DestroyImmediate(probe);
                if (mouse != null && mouse.added) InputSystem.RemoveDevice(mouse);
                if (keyboard != null && keyboard.added) InputSystem.RemoveDevice(keyboard);
                GameInput.HandleApplicationFocus(true);
                input.TearDown();
            }
        }

        private PistolTransitionFrame ReadPistolTransitionFrame(Transform[] armBones, NpcHandPose hands)
        {
            var rotations = new Quaternion[armBones.Length];
            for (int index = 0; index < armBones.Length; index++) rotations[index] = armBones[index].localRotation;
            Ray centre = root.CameraFollow.Camera.ViewportPointToRay(new Vector3(.5f, .5f, 0f));
            return new PistolTransitionFrame
            {
                Camera = ReadPistolCameraFrame(), Seconds = Time.deltaTime,
                ArmRotations = rotations, LeftHand = armBones[2].position, RightHand = armBones[5].position,
                LeftGrip = hands.LeftGripWeight, VisualAim = root.Hero.PistolVisualAimProgress,
                PalmError = Vector3.Distance(root.Hero.Weapon.transform.position, hands.CylinderCentre(false)),
                CentreRayError = Vector3.Angle(centre.direction, root.Hero.PistolAimIntentPoint - centre.origin)
            };
        }

        private static void AssertPistolTransitionFrames(List<PistolTransitionFrame> frames, string[] armNames, string context)
        {
            Assert.That(frames.Count, Is.GreaterThan(2), context + " needs completed LateUpdate samples.");
            string reportDirectory = Path.Combine(Directory.GetCurrentDirectory(), "TestResults");
            Directory.CreateDirectory(reportDirectory);
            using (var report = new StreamWriter(Path.Combine(reportDirectory, "pistol-" + context.Replace(' ', '-') + ".csv")))
            {
                report.WriteLine("frame,seconds,visualAim,leftGrip,cameraStep,leftWristStep,rightWristStep,leftUpperAngle,leftForearmAngle,leftHandAngle,rightUpperAngle,rightForearmAngle,rightHandAngle,cameraX,cameraY,cameraZ,cameraAngle,fieldOfView");
                for (int index = 1; index < frames.Count; index++)
                {
                    PistolTransitionFrame previous = frames[index - 1], current = frames[index];
                    report.Write(System.FormattableString.Invariant($"{current.Camera.Frame},{current.Seconds:F6},{current.VisualAim:F6},{current.LeftGrip:F6},{Vector3.Distance(current.Camera.Position, previous.Camera.Position):F6},{Vector3.Distance(current.LeftHand, previous.LeftHand):F6},{Vector3.Distance(current.RightHand, previous.RightHand):F6}"));
                    for (int bone = 0; bone < armNames.Length; bone++)
                        report.Write(System.FormattableString.Invariant($",{Quaternion.Angle(current.ArmRotations[bone], previous.ArmRotations[bone]):F6}"));
                    report.Write(System.FormattableString.Invariant($",{current.Camera.Position.x:F6},{current.Camera.Position.y:F6},{current.Camera.Position.z:F6},{Quaternion.Angle(current.Camera.Rotation, previous.Camera.Rotation):F6},{current.Camera.FieldOfView:F6}"));
                    report.WriteLine();
                }
            }
            for (int index = 1; index < frames.Count; index++)
            {
                PistolTransitionFrame previous = frames[index - 1], current = frames[index];
                float seconds = Mathf.Max(CombatTestRoot.SimulationStep, current.Seconds);
                string at = context + ", completed frame " + current.Camera.Frame;
                Assert.That(current.Camera.Camera, Is.SameAs(previous.Camera.Camera), at);
                Assert.That(current.Camera.FollowEnabled, Is.True, at);
                Assert.That(Vector3.Distance(current.Camera.Position, previous.Camera.Position), Is.LessThan(.01f + 18f * seconds),
                    at + ": camera position must travel rather than snap.");
                Assert.That(Quaternion.Angle(current.Camera.Rotation, previous.Camera.Rotation), Is.LessThan(.1f + 150f * seconds), at);
                Assert.That(Mathf.Abs(current.Camera.FieldOfView - previous.Camera.FieldOfView), Is.LessThan(.01f + 100f * seconds),
                    at + ": FOV must blend with the camera.");
                for (int bone = 0; bone < armNames.Length; bone++)
                    Assert.That(Quaternion.Angle(current.ArmRotations[bone], previous.ArmRotations[bone]),
                        Is.LessThan(.5f + 1100f * seconds), at + ": " + armNames[bone] + " must retain the visible pose.");
                Assert.That(Vector3.Distance(current.LeftHand, previous.LeftHand), Is.LessThan(.005f + 8f * seconds), at + ": left wrist.");
                Assert.That(Vector3.Distance(current.RightHand, previous.RightHand), Is.LessThan(.005f + 8f * seconds), at + ": right wrist.");
                Assert.That(Mathf.Abs(current.LeftGrip - previous.LeftGrip), Is.LessThan(.001f + 14f * seconds), at + ": left grip.");
                Assert.That(Mathf.Abs(current.VisualAim - previous.VisualAim), Is.LessThan(.001f + 8f * seconds),
                    at + ": reversing cannot restart the visible raise or lower.");
                Assert.That(current.PalmError, Is.LessThan(.001f), at + ": the pistol must remain in the right palm.");
                if (current.Camera.FreeAim && current.Camera.AimRequested)
                    Assert.That(current.CentreRayError, Is.LessThan(.05f),
                        at + ": the aim intent must use the displayed intermediate camera ray.");
            }
        }

        private static void AssertPistolCameraHasIntermediateFrames(List<PistolTransitionFrame> frames,
            PistolCameraFrame start, PistolCameraFrame end, string context)
        {
            Assert.That(Vector3.Distance(start.Position, end.Position), Is.GreaterThan(.1f), context + " must change the framing.");
            int intermediate = 0;
            foreach (PistolTransitionFrame frame in frames)
                if (Vector3.Distance(frame.Camera.Position, start.Position) > .01f &&
                    Vector3.Distance(frame.Camera.Position, end.Position) > .01f) intermediate++;
            Assert.That(intermediate, Is.GreaterThan(2), context + " must show several intermediate camera positions.");
        }

        private struct PistolTransitionFrame
        {
            public PistolCameraFrame Camera;
            public float Seconds, LeftGrip, VisualAim, PalmError, CentreRayError;
            public Quaternion[] ArmRotations;
            public Vector3 LeftHand, RightHand;
        }

        private static readonly CombatWeaponId[] AimedMovementWeapons =
            { CombatWeaponId.Pistol, CombatWeaponId.Shotgun };
        private const float AimedWalkSpeed = 2.21f, AimedBackwardSpeed = 1.19f;

        [Category("CurrentCombat")]
        [UnityTest]
        public IEnumerator Range_InexperiencedFirearmAimKeepsMuzzleReticleAndShotTogether(
            [ValueSource(nameof(AimedMovementWeapons))] CombatWeaponId weapon)
        {
            var input = new InputTestFixture();
            Keyboard keyboard = null;
            Mouse mouse = null;
            PistolCameraContinuityProbe probe = null;
            GameObject panel = null;
            try
            {
                input.Setup();
                keyboard = InputSystem.AddDevice<Keyboard>();
                mouse = InputSystem.AddDevice<Mouse>();
                yield return SceneManager.LoadSceneAsync(SceneIds.MainMenu, LoadSceneMode.Single);
                Assert.That(CombatTestStartService.TryStart(weapon), Is.True);
                yield return AwaitSelectedCombatRange();
                PrepareInexperiencedFirearmZombieRange();
                root.SendMessage("OnApplicationFocus", true);
                GameInput.HandleApplicationFocus(true);
                Assert.That(root.SetOpponentFocus(false), Is.True);
                root.AutomaticSimulation = true;
                input.Press(mouse.rightButton, queueEventOnly: true);
                for (int frame = 0; frame < 40; frame++) yield return null;
                Camera camera = root.CameraFollow.Camera;
                float pitch = Mathf.DeltaAngle(0f, camera.transform.eulerAngles.x);
                input.Set(mouse.delta, new Vector2(-300f, pitch / .14f), queueEventOnly: true);
                yield return null;
                input.Set(mouse.delta, Vector2.zero, queueEventOnly: true);
                for (int frame = 0; frame < 60; frame++) yield return null;

                // An isolated collider gives the displaced reticle a known first
                // surface without adding a visible prop or a body hit-stop.
                panel = new GameObject("Test aim panel");
                panel.transform.SetPositionAndRotation(camera.transform.position + camera.transform.forward * 8f,
                    camera.transform.rotation);
                panel.AddComponent<BoxCollider>().size = new Vector3(8f, 8f, .1f);
                Physics.SyncTransforms();
                for (int frame = 0; frame < 40; frame++) yield return null;
                AssertPistolCameraShotReady("Inexperienced " + weapon + " aim");
                Quaternion acceptedView = camera.transform.rotation, acceptedHeading = root.Hero.transform.rotation;
                Vector2 firstOffset = root.Hero.FirearmAimOffsetDegrees;
                Vector2 previousOffset = firstOffset;
                float previousPoseClock = root.Hero.JournalPoseClock, maximumAimSpeed = 0f;
                Vector3 firstMuzzleForward = root.Hero.PistolMuzzle.forward;
                float offsetSpan = 0f, muzzleSpan = 0f, cameraDrift = 0f, headingDrift = 0f;
                float reticleError = 0f, surfaceError = 0f, supportError = 0f, cacheError = 0f;
                bool reticleAvailable = true;
                string missingReticleState = null;
                int samples = 0;
                probe = root.gameObject.AddComponent<PistolCameraContinuityProbe>();
                probe.Sample = () =>
                {
                    samples++;
                    Vector2 offset = root.Hero.FirearmAimOffsetDegrees;
                    float poseClock = root.Hero.JournalPoseClock;
                    float simulatedSeconds = poseClock - previousPoseClock;
                    if (simulatedSeconds > .0001f)
                        maximumAimSpeed = Mathf.Max(maximumAimSpeed,
                            Vector2.Distance(previousOffset, offset) / simulatedSeconds);
                    previousOffset = offset;
                    previousPoseClock = poseClock;
                    offsetSpan = Mathf.Max(offsetSpan, Vector2.Distance(firstOffset, offset));
                    muzzleSpan = Mathf.Max(muzzleSpan, Vector3.Angle(firstMuzzleForward, root.Hero.PistolMuzzle.forward));
                    cameraDrift = Mathf.Max(cameraDrift, Quaternion.Angle(acceptedView, camera.transform.rotation));
                    headingDrift = Mathf.Max(headingDrift, Quaternion.Angle(acceptedHeading, root.Hero.transform.rotation));
                    supportError = Mathf.Max(supportError, root.Hero.PistolSupportError);
                    bool available = root.TryGetFirearmCrosshairPoint(out Vector3 point);
                    reticleAvailable &= available;
                    if (!available)
                    {
                        missingReticleState ??= $"frame={Time.frameCount}, initialized={root.IsInitialized}, " +
                            $"hero focused={root.Hero.CombatFocused}, aim requested={root.Hero.Firearm.AimRequested}, " +
                            $"free camera={root.CameraFollow.FreeAimActive}, muzzle available={root.Hero.FirearmAimingMuzzle != null}";
                        return;
                    }
                    Transform muzzle = root.Hero.IsShotgun ? root.Hero.ShotgunMuzzle(root.Hero.Shotgun.NextBarrel) : root.Hero.PistolMuzzle;
                    reticleError = Mathf.Max(reticleError, Vector3.Angle(muzzle.forward, point - muzzle.position));
                    Vector3 localPoint = panel.transform.InverseTransformPoint(point);
                    surfaceError = Mathf.Max(surfaceError, Mathf.Abs(localPoint.z + .05f));
                    reticleAvailable &= root.TryGetFirearmCrosshairPoint(out Vector3 repeated);
                    cacheError = Mathf.Max(cacheError, Vector3.Distance(point, repeated));
                };
                for (int frame = 0; frame < 90; frame++) yield return null;
                probe.Sample = null;
                Assert.That(samples, Is.GreaterThanOrEqualTo(85), "Observe completed gameplay poses, not unsampled rule offsets.");
                Assert.That(offsetSpan, Is.GreaterThan(.15f), "A stopped inexperienced hero keeps breathing and trembling.");
                Assert.That(maximumAimSpeed, Is.LessThan(3f),
                    "Ordinary hand drift must travel smoothly on the simulation clock, without the old rapid tremor.");
                Assert.That(muzzleSpan, Is.GreaterThan(.1f), "The live world weapon must move with the aim offset.");
                Assert.That(cameraDrift, Is.LessThan(.03f), "Hand sway cannot rotate the player's accepted view.");
                Assert.That(headingDrift, Is.LessThan(.03f), "Hand sway cannot continually turn the hero's feet.");
                Assert.That(reticleAvailable, Is.True, "Every completed free-aim pose must expose its reticle. " + missingReticleState);
                Assert.That(reticleError, Is.LessThan(.05f), "The reticle follows the final physical firing barrel.");
                Assert.That(surfaceError, Is.LessThan(.005f), "The reticle stops on the first world surface.");
                Assert.That(cacheError, Is.LessThan(.000001f), "Two queries of the same completed pose must agree.");
                Assert.That(supportError, Is.LessThan(.025f), "Aim motion must retain both physical hand contacts.");
                Assert.That(root.Opponent.FirearmAimOffsetDegrees, Is.EqualTo(Vector2.zero), "The hero's tremor cannot leak to another actor.");
                string prefix = weapon.ToString().ToLowerInvariant() + "-inexperienced";
                float restingGap = root.FirearmCrosshairSpread;
                Assert.That(root.Hero.FirearmAimMovementAmount, Is.Zero.Within(.0001f));
                PrepareInexperiencedFirearmCapture();
                yield return CaptureFocusGameView(prefix + "-rest");

                Vector3 strafeStart = root.Hero.transform.position, acceptedRight = camera.transform.right;
                input.Press(keyboard.dKey, queueEventOnly: true);
                float strafeElapsed = 0f;
                float strafeDeadline = Time.realtimeSinceStartup + 3f;
                while (Time.realtimeSinceStartup < strafeDeadline &&
                    Vector3.ProjectOnPlane(root.Hero.transform.position - strafeStart, Vector3.up).magnitude < .65f)
                {
                    yield return null;
                    if (GameInput.CanRead(GameInputContext.Gameplay)) strafeElapsed += Time.deltaTime;
                }
                Assert.That(root.Hero.FirearmAimMovementAmount, Is.GreaterThan(.95f),
                    "Actual aimed walking must expand the shared movement accuracy envelope.");
                float movingGap = root.FirearmCrosshairSpread;
                Assert.That(movingGap, Is.GreaterThan(restingGap + 2f),
                    "The moving crosshair must be visibly wider before any shot is fired.");
                Assert.That(root.PistolCrosshairExpansion, Is.Zero,
                    "Movement cannot manufacture the separate shot impulse.");
                root.AutomaticSimulation = false;
                PrepareInexperiencedFirearmCapture();
                yield return CaptureFocusGameView(prefix + "-moving-crosshair");
                root.AutomaticSimulation = true;
                int releaseFrame = Time.frameCount;
                input.Release(keyboard.dKey, queueEventOnly: true);
                yield return WaitFor(() => probe.CompletedFrame > releaseFrame, "The strafe release needs a completed gameplay frame.");
                Vector3 travel = Vector3.ProjectOnPlane(root.Hero.transform.position - strafeStart, Vector3.up);
                Assert.That(travel.magnitude, Is.GreaterThan(.25f));
                Assert.That(Vector3.Angle(travel, Vector3.ProjectOnPlane(acceptedRight, Vector3.up)), Is.LessThan(1f),
                    "Movement uses the camera heading while the hands drift independently.");
                yield return WaitFor(() => root.Player.Motor.PlanarVelocity.magnitude <= .05f,
                    "The movement settling clock must start after the live motor stops.");
                root.AutomaticSimulation = false;
                AdvanceInexperiencedAimStillness(120);
                Assert.That(root.Hero.FirearmAimMovementAmount, Is.InRange(.2f, .8f),
                    "One stationary simulated second must only partly narrow the movement crosshair.");
                Assert.That(root.FirearmCrosshairSpread, Is.GreaterThan(restingGap).And.LessThan(movingGap));
                PrepareInexperiencedFirearmCapture();
                yield return CaptureFocusGameView(prefix + "-settling-crosshair");

                // A second real movement interrupts the first wait. The new
                // stationary period must start over rather than inherit it.
                root.AutomaticSimulation = true;
                input.Press(keyboard.aKey, queueEventOnly: true);
                yield return WaitFor(() => root.Player.Motor.PlanarVelocity.magnitude > .2f &&
                    root.Hero.FirearmAimMovementAmount > .95f, "Moving again must restore the wide crosshair.");
                input.Release(keyboard.aKey, queueEventOnly: true);
                releaseFrame = Time.frameCount;
                yield return WaitFor(() => probe.CompletedFrame > releaseFrame && root.Player.Motor.PlanarVelocity.magnitude <= .05f,
                    "The repeated movement must finish through the live motor.");
                root.AutomaticSimulation = false;
                AdvanceInexperiencedAimStillness(120);
                float partiallySettled = root.Hero.FirearmAimMovementAmount;
                float partiallySettledGap = root.FirearmCrosshairSpread;
                Assert.That(partiallySettled, Is.InRange(.2f, .8f),
                    "Repeated movement must restart two continuous stationary seconds.");

                Quaternion beforeLook = camera.transform.rotation;
                int lookFrame = Time.frameCount;
                root.CameraFollow.RotateYaw(2f);
                yield return WaitFor(() => probe.CompletedFrame > lookFrame, "Camera look needs its real LateUpdate.");
                Assert.That(Quaternion.Angle(beforeLook, camera.transform.rotation), Is.GreaterThan(1f));
                Assert.That(root.Hero.FirearmAimMovementAmount, Is.EqualTo(partiallySettled).Within(.0001f),
                    "Camera look alone cannot restart movement settling.");

                float stationaryClock = root.Hero.JournalPoseClock;
                Assert.That(root.PauseMenu.Open(), Is.True);
                root.Tick(2f);
                for (int frame = 0; frame < 3; frame++) yield return null;
                Assert.That(root.Hero.JournalPoseClock, Is.EqualTo(stationaryClock));
                Assert.That(root.Hero.FirearmAimMovementAmount, Is.EqualTo(partiallySettled).Within(.0001f),
                    "Paused time cannot help the crosshair finish narrowing.");
                Assert.That(root.FirearmCrosshairSpread, Is.EqualTo(partiallySettledGap).Within(.0001f));
                Assert.That(root.PauseMenu.Cancel(), Is.True);
                yield return WaitFor(() => GameInput.CanRead(GameInputContext.Gameplay), "Pause did not release movement settling.");

                Vector3 retainedIntent = root.Hero.PistolAimIntentPoint;
                root.Hero.SetPistolAim(false);
                root.Hero.SetPistolAim(true, retainedIntent);
                Assert.That(root.Hero.FirearmAimMovementAmount, Is.EqualTo(partiallySettled).Within(.0001f),
                    "Quickly releasing and reacquiring aim cannot bypass the stationary wait.");
                AdvanceInexperiencedAimStillness(108);
                Assert.That(root.Hero.FirearmAimMovementAmount, Is.GreaterThan(.0001f),
                    "The crosshair must remain wider before two stationary simulated seconds.");
                Assert.That(root.FirearmCrosshairSpread, Is.GreaterThan(restingGap),
                    "The drawn crosshair must retain its final extra pixel until stationary settling completes.");
                AdvanceInexperiencedAimStillness(12);
                Assert.That(root.Hero.FirearmAimMovementAmount, Is.Zero.Within(.0001f),
                    "Two continuous stationary simulated seconds restore normal accuracy.");
                Assert.That(root.FirearmCrosshairSpread, Is.EqualTo(restingGap).Within(.0001f),
                    "The same movement state must restore the normal HUD gap.");
                PrepareInexperiencedFirearmCapture();
                yield return CaptureFocusGameView(prefix + "-settled-crosshair");
                AssertPistolCameraShotReady($"Settled inexperienced {weapon} shot; supplied mouse current={Mouse.current == mouse}, " +
                    $"RMB held={mouse.rightButton.isPressed}, application focused={Application.isFocused}, movement focused={GameInput.MovementFocused}, " +
                    $"body available={root.Hero.PistolBodyAvailable}, grounded={root.Hero.IsBodyGrounded}, knocked down={root.Hero.IsKnockedDown}, " +
                    $"phase={root.Hero.State.Phase}, strafe time={strafeElapsed:F3}, distance={travel.magnitude:F3}");

                // Commit from an actual completed rig pose, then advance only one
                // flight step: no later recoil pose may steer the emitted shot.
                root.AutomaticSimulation = false;
                Transform firingMuzzle = root.Hero.IsShotgun ? root.Hero.ShotgunMuzzle(root.Hero.Shotgun.NextBarrel) : root.Hero.PistolMuzzle;
                Vector3 origin = firingMuzzle.position, forward = firingMuzzle.forward;
                int rounds = root.Hero.Firearm.Rounds, shots = root.Hero.Firearm.ShotSequence;
                Assert.That(root.Hero.RequestPistolShot(), Is.True);
                Assert.That(root.Hero.CommitPistolShot(root.Projectiles), Is.True);
                Assert.That(root.Projectiles.LastPosition, Is.EqualTo(origin));
                Assert.That(root.Hero.Firearm.ShotSequence, Is.EqualTo(shots + 1));
                Assert.That(root.Hero.Firearm.Rounds, Is.EqualTo(rounds - 1));
                root.Tick(CombatTestRoot.SimulationStep);
                Vector3 flight = root.Projectiles.LastPosition - origin;
                Assert.That(flight.magnitude, Is.GreaterThan(1f), "A committed shot starts a real ballistic flight.");
                Assert.That(Vector3.Angle(forward, flight), Is.LessThan(weapon == CombatWeaponId.Shotgun
                    ? ShotgunSettings.Prototype.SpreadHalfAngleDegrees + .05f : .05f),
                    "The emitted bullet or pellet cone follows the muzzle before recoil.");

                acceptedView = camera.transform.rotation;
                float peakRecoil = 0f, peakReaction = 0f;
                supportError = cameraDrift = reticleError = 0f;
                reticleAvailable = true;
                probe.Sample = () =>
                {
                    peakRecoil = Mathf.Max(peakRecoil, Vector3.Angle(forward, root.Hero.PistolMuzzle.forward));
                    peakReaction = Mathf.Max(peakReaction, root.Hero.FirearmShotReaction);
                    supportError = Mathf.Max(supportError, root.Hero.PistolSupportError);
                    cameraDrift = Mathf.Max(cameraDrift, Quaternion.Angle(acceptedView, camera.transform.rotation));
                    bool available = root.TryGetFirearmCrosshairPoint(out Vector3 point);
                    reticleAvailable &= available;
                    if (available)
                    {
                        Transform muzzle = root.Hero.IsShotgun ? root.Hero.ShotgunMuzzle(root.Hero.Shotgun.NextBarrel) : root.Hero.PistolMuzzle;
                        reticleError = Mathf.Max(reticleError, Vector3.Angle(muzzle.forward, point - muzzle.position));
                    }
                };
                root.AutomaticSimulation = true;
                for (int frame = 0; frame < 120; frame++)
                {
                    yield return null;
                    if (frame == 2)
                    {
                        root.AutomaticSimulation = false;
                        System.Action recoilSample = probe.Sample;
                        probe.Sample = null;
                        PrepareInexperiencedFirearmCapture();
                        yield return CaptureFocusGameView(prefix + "-recoil");
                        yield return CaptureInexperiencedFirearmNearPose(prefix + "-recoil-near");
                        probe.Sample = recoilSample;
                        root.AutomaticSimulation = true;
                    }
                }
                probe.Sample = null;
                Assert.That(peakRecoil, Is.GreaterThan(3f), "The shot must visibly knock the live muzzle off its pre-shot direction.");
                Assert.That(peakReaction, Is.GreaterThan(.2f), "The same rig must flinch at its own shot.");
                Assert.That(root.Hero.FirearmShotReaction, Is.LessThan(.01f), "The bodily reaction settles on active simulation time.");
                Assert.That(cameraDrift, Is.LessThan(.03f), "Even a strong recoil leaves accepted camera look stable.");
                Assert.That(supportError, Is.LessThan(.025f), "Recoil and recovery preserve the supporting palm.");
                Assert.That(reticleAvailable, Is.True);
                Assert.That(reticleError, Is.LessThan(.05f), "During recoil the reticle still describes the actual barrel.");
                AssertPistolCameraShotReady("Recovered inexperienced " + weapon + " aim");
                PrepareInexperiencedFirearmCapture();
                yield return CaptureFocusGameView(prefix + "-recovered");
                root.AutomaticSimulation = false;
                yield return CaptureInexperiencedFirearmNearPose(prefix + "-recovered-near");
                root.AutomaticSimulation = true;

                int triggerFrame = Time.frameCount;
                input.Press(mouse.leftButton, queueEventOnly: true);
                yield return WaitFor(() => probe.CompletedFrame > triggerFrame, "The second trigger needs a completed gameplay frame.");
                input.Release(mouse.leftButton, queueEventOnly: true);
                Assert.That(root.Hero.Firearm.ShotSequence, Is.EqualTo(shots + 2), "A fresh live input can fire after recovery.");
                Vector2 pausedOffset = root.Hero.FirearmAimOffsetDegrees;
                float pausedReaction = root.Hero.FirearmShotReaction;
                Assert.That(root.PauseMenu.Open(), Is.True);
                root.Tick(.8f);
                for (int frame = 0; frame < 3; frame++) yield return null;
                Assert.That(root.Hero.FirearmAimOffsetDegrees, Is.EqualTo(pausedOffset), "Pause freezes the hand-motion clock.");
                Assert.That(root.Hero.FirearmShotReaction, Is.EqualTo(pausedReaction).Within(.0001f), "Pause freezes the shot reaction clock.");
                input.Release(mouse.rightButton, queueEventOnly: true);
                yield return null;
                Assert.That(root.PauseMenu.Cancel(), Is.True);
                yield return WaitFor(() => GameInput.CanRead(GameInputContext.Gameplay), "Pause did not release gameplay input.");
                input.Press(mouse.rightButton, queueEventOnly: true);
                for (int frame = 0; frame < 45; frame++) yield return null;
                Assert.That(root.Hero.FirearmAimOffsetDegrees.magnitude, Is.GreaterThan(.01f), "Reacquiring aim resumes live sway.");

                Assert.That(root.Hero.TryReloadPistol(), Is.True);
                Assert.That(root.Hero.Firearm.AimRequested, Is.True, "Reload can retain the player's held aim request.");
                yield return WaitFor(() => !root.Hero.Firearm.ReloadPending, "The held-aim reload did not complete.");
                for (int frame = 0; frame < 45; frame++) yield return null;
                Assert.That(root.Hero.FirearmAimRecoveryDegrees, Is.EqualTo(Vector2.zero),
                    "A completed reload cannot resurrect the previous shot's frozen hand correction.");
                AssertPistolCameraShotReady("Inexperienced " + weapon + " aim after reload");
                triggerFrame = Time.frameCount;
                input.Press(mouse.leftButton, queueEventOnly: true);
                yield return WaitFor(() => probe.CompletedFrame > triggerFrame, "The post-reload trigger needs a completed gameplay frame.");
                input.Release(mouse.leftButton, queueEventOnly: true);
                Assert.That(root.Hero.Firearm.ShotSequence, Is.EqualTo(shots + 3));
                yield return WaitFor(() => root.Hero.FirearmAimRecoveryDegrees.sqrMagnitude > .0001f,
                    "A fresh shot must begin a new imperfect hand correction on active simulation time.");
                Assert.That(root.Hero.TryReloadPistol(), Is.True);
                Assert.That(root.Hero.Firearm.AimRequested, Is.True);
                yield return WaitFor(() => !root.Hero.Firearm.ReloadPending, "Reload from an active hand correction did not complete.");
                for (int frame = 0; frame < 45; frame++) yield return null;
                Assert.That(root.Hero.FirearmAimRecoveryDegrees, Is.EqualTo(Vector2.zero),
                    "Keeping aim held through reload cannot suspend and then resurrect an active shot correction.");

                Assert.That(root.SetOpponentFocus(true), Is.True);
                Vector3 focusedIntent = root.Hero.PistolAimIntentPoint;
                Assert.That(root.SetOpponentFocus(false), Is.True);
                Assert.That(root.Hero.PistolAimIntentPoint, Is.EqualTo(focusedIntent),
                    "Leaving focus retains its accepted intent without applying the current drift twice.");
                Assert.That(root.Hero.FirearmAimRecoveryDegrees, Is.EqualTo(Vector2.zero), "Releasing focused aim clears the hand correction.");
                Assert.That(root.Hero.Firearm.AimRequested || root.Player.Motor.MovementTargetActive ||
                    root.Player.Motor.MovementBasisActive || root.CameraFollow.FreeAimActive, Is.False);
                root.ResetRound();
                Assert.That(root.Hero.FirearmAimOffsetDegrees, Is.EqualTo(Vector2.zero), "Round reset clears the previous hand-motion state.");
                Assert.That(root.Hero.FirearmAimMovementAmount, Is.Zero, "Round reset clears the previous movement accuracy envelope.");
                Assert.That(root.Hero.FirearmAimRecoveryDegrees, Is.EqualTo(Vector2.zero), "Round reset clears raw hand correction even without an aim lease.");
                Assert.That(root.Hero.FirearmShotReaction, Is.Zero, "Round reset clears the previous bodily shot reaction.");
                Assert.That(root.Hero.Firearm.AimRequested || root.Player.Motor.MovementBasisActive, Is.False);
                input.Release(mouse.rightButton, queueEventOnly: true);
                yield return null;

                // End on a fresh live correction, so disable proves cleanup of
                // the internal motion rather than only hiding an aim property.
                root.AutomaticSimulation = false;
                root.Opponent.ResetActor(new Vector3(6.5f, PlayerFactory.GroundedRootOffset, 6.5f), Vector3.back);
                Physics.SyncTransforms();
                root.Hero.SetPistolAim(true, root.Hero.transform.position + root.Hero.transform.forward * 20f + Vector3.up * 1.35f);
                root.Tick(.6f);
                Assert.That(root.Hero.RequestPistolShot(), Is.True);
                Assert.That(root.Hero.CommitPistolShot(root.Projectiles), Is.True);
                root.Tick(.05f);
                Assert.That(root.Hero.FirearmAimRecoveryDegrees.sqrMagnitude, Is.GreaterThan(.0001f));
                root.Hero.enabled = false;
                Assert.That(root.Hero.FirearmAimRecoveryDegrees, Is.EqualTo(Vector2.zero), "Disable clears the active hand-correction owner.");
                Assert.That(root.Hero.FirearmAimOffsetDegrees, Is.EqualTo(Vector2.zero));
                Assert.That(root.Hero.FirearmAimMovementAmount, Is.Zero, "Disable clears the movement accuracy owner.");
                Assert.That(root.Hero.FirearmShotReaction, Is.Zero, "Disable clears the bodily shot-reaction owner.");
                TestContext.Out.WriteLine($"{weapon}: live offset span={offsetSpan:F3} degrees; recoil={peakRecoil:F3} degrees; reaction={peakReaction:F3}.");
                LogAssert.NoUnexpectedReceived();
            }
            finally
            {
                if (root != null) root.AutomaticSimulation = false;
                if (probe != null) Object.DestroyImmediate(probe);
                if (panel != null) Object.DestroyImmediate(panel);
                if (mouse != null && mouse.added) InputSystem.RemoveDevice(mouse);
                if (keyboard != null && keyboard.added) InputSystem.RemoveDevice(keyboard);
                GameInput.HandleApplicationFocus(true);
                input.TearDown();
            }
        }

        private void PrepareInexperiencedFirearmZombieRange()
        {
            Assert.That(root.Mode, Is.EqualTo(CombatTestMode.Standard));
            Assert.That(root.Player.Visual, Is.InstanceOf<Player3DCharacterPresentation>());
            Assert.That(root.Opponent.IsZombie, Is.True,
                "Aim verification retains the current production zombie, never a retired human duel opponent.");
            Assert.That(root.Opponent.Weapon, Is.Null);
            Assert.That(root.Opponent.State.Settings, Is.EqualTo(MeleeCombatSettings.ZombieUnarmed));
            // Target mode pauses only autonomous pursuit. The real unarmed
            // zombie, rig, hurtboxes and focus handoffs remain in the scene.
            root.SetSparring(false);
            Assert.That(root.Sparring, Is.False);
            root.Hero.ResetActor(Vector3.up * PlayerFactory.GroundedRootOffset, Vector3.forward);
            root.Opponent.ResetActor(new Vector3(6.5f, PlayerFactory.GroundedRootOffset, 6.5f), Vector3.back);
            // ResetActor restores the hero's combat stance. Acquire and release
            // the real focus lease so both hero and camera leave it together.
            Assert.That(root.SetOpponentFocus(true), Is.True);
            Assert.That(root.SetOpponentFocus(false), Is.True);
            Assert.That(root.Hero.CombatFocused || root.CameraFollow.TargetLockActive, Is.False,
                "The arranged hero and camera must both start outside target focus.");
            IFirearmState firearm = root.Hero.Firearm;
            Assert.That(firearm, Is.Not.Null);
            Assert.That(firearm.AddReserveRounds(firearm.ReserveCapacity), Is.EqualTo(firearm.ReserveCapacity));
            Physics.SyncTransforms();
        }

        private void AdvanceInexperiencedAimStillness(int substeps)
        {
            Assert.That(root.AutomaticSimulation, Is.False);
            Assert.That(root.Player.Motor.PlanarVelocity.magnitude, Is.LessThanOrEqualTo(.05f));
            for (int step = 0; step < substeps; step++)
            {
                float previousMovement = root.Hero.FirearmAimMovementAmount;
                float previousGap = root.FirearmCrosshairSpread;
                root.Tick(CombatTestRoot.SimulationStep);
                Assert.That(root.Hero.FirearmAimMovementAmount, Is.LessThanOrEqualTo(previousMovement + .000001f),
                    "Continuous stillness must narrow movement accuracy smoothly and monotonically.");
                Assert.That(root.FirearmCrosshairSpread, Is.LessThanOrEqualTo(previousGap + .000001f),
                    "The HUD gap must follow the same narrowing envelope.");
            }
        }

        private void PrepareInexperiencedFirearmCapture()
        {
            ((Player3DCharacterPresentation)root.Player.Visual).ReapplyLatePresentationPose();
            var hands = root.Hero.GetComponentInChildren<NpcHandPose>();
            Assert.That(Vector3.Distance(root.Hero.Weapon.transform.position, hands.CylinderCentre(false)), Is.LessThan(.001f),
                "The captured weapon must remain in the actual right palm after the final pose is reapplied.");
            Assert.That(root.Hero.PistolSupportError, Is.LessThan(.025f),
                "The captured supporting palm must retain the final weapon contact.");
        }

        private IEnumerator CaptureInexperiencedFirearmNearPose(string name)
        {
            Camera camera = root.CameraFollow.Camera;
            Transform actor = root.Hero.transform;
            Vector3 originalPosition = camera.transform.position;
            Quaternion originalRotation = camera.transform.rotation;
            float originalFieldOfView = camera.fieldOfView;
            bool followEnabled = root.CameraFollow.enabled;
            try
            {
                root.CameraFollow.enabled = false;
                camera.fieldOfView = 45f;
                Vector3 target = root.Hero.Ragdoll.PhysicsController.ChestBody.position + actor.forward * .28f + actor.up * .12f;
                Vector3 eye = actor.position + actor.right * 1.5f + actor.forward * 1.1f + actor.up * 1.6f;
                camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(target - eye, actor.up));
                yield return null;
                PrepareInexperiencedFirearmCapture();
                string path = Path.Combine(Directory.GetCurrentDirectory(), "Captures", SceneIds.CombatTest, name + ".png");
                LogAssert.Expect(LogType.Log, "Area capture wrote " + path);
                AreaCaptureFixture.CaptureCurrentCamera(camera, SceneIds.CombatTest, name);
            }
            finally
            {
                root.CameraFollow.enabled = followEnabled;
                camera.fieldOfView = originalFieldOfView;
                camera.transform.SetPositionAndRotation(originalPosition, originalRotation);
            }
        }

        [Category("CombatMigrationPending")]
        [Ignore("Migration pending: this scenario has not been adapted to current zombie and warehouse contracts.")]
        [UnityTest]
        public IEnumerator Range_PistolAimMovesInAllDirectionsWithoutChangingAim(
            [ValueSource(nameof(AimedMovementWeapons))] CombatWeaponId weapon)
        {
            var input = new InputTestFixture();
            Keyboard keyboard = null;
            Mouse mouse = null;
            PistolCameraContinuityProbe probe = null;
            try
            {
                input.Setup();
                keyboard = InputSystem.AddDevice<Keyboard>();
                mouse = InputSystem.AddDevice<Mouse>();
                yield return SceneManager.LoadSceneAsync(SceneIds.MainMenu, LoadSceneMode.Single);
                Assert.That(CombatTestStartService.TryStart(weapon), Is.True);
                yield return AwaitSelectedCombatRange();
                Assert.That(root.HeroWeapon, Is.EqualTo(weapon));
                foreach (string clipName in CombatAssetProvider.FirearmWalkClipNames)
                {
                    AnimationClip clip = CombatAssetProvider.LoadFirearmWalkClip(clipName);
                    Assert.That(clip.isLooping, Is.True, clipName + " must retain its authored loop after import.");
                    Assert.That(clip.length, Is.EqualTo(1f).Within(.01f), clipName + " must retain its one-second authored cycle.");
                    Assert.That(clip.events, Is.Empty, clipName + " must not introduce animation events.");
                }
                PlacePair(8f);
                root.SendMessage("OnApplicationFocus", true);
                GameInput.HandleApplicationFocus(true);
                Assert.That(root.SetOpponentFocus(false), Is.True);
                root.AutomaticSimulation = true;
                for (int frame = 0; frame < 12; frame++) yield return null;
                Assert.That(root.Player.Motor.MovementBasisActive, Is.False);
                yield return VerifyPistolWalkingAimHandoffs(input, keyboard, mouse);
                // Full-speed handoffs traverse farther than the former shuffles.
                // Begin the rate measurement in the open arena after that proof.
                PlacePair(8f);
                Assert.That(root.SetOpponentFocus(false), Is.True);

                input.Press(mouse.rightButton, queueEventOnly: true);
                for (int frame = 0; frame < 40; frame++) yield return null;
                Camera camera = root.CameraFollow.Camera;
                // Look into the open western sector, away from the passive opponent
                // and eastern obstacle. Close-surface reach limits are a separate contract.
                // A world-axis implementation or accidental opponent lock must fail this route.
                float pitch = Mathf.DeltaAngle(0f, camera.transform.eulerAngles.x);
                input.Set(mouse.delta, new Vector2(-300f, pitch / .14f), queueEventOnly: true);
                yield return null;
                input.Set(mouse.delta, Vector2.zero, queueEventOnly: true);
                for (int frame = 0; frame < 40; frame++) yield return null;
                AssertPistolCameraShotReady("Moving aim entry");
                Assert.That(root.CameraFollow.FreeAimActive && root.Player.Motor.MovementBasisActive, Is.True);
                Assert.That(root.IsOpponentFocused || root.Player.Motor.MovementTargetActive, Is.False);

                probe = root.gameObject.AddComponent<PistolCameraContinuityProbe>();
                Key[][] directions =
                {
                    new[] { Key.W, Key.LeftShift }, new[] { Key.S }, new[] { Key.A }, new[] { Key.D },
                    new[] { Key.W, Key.D, Key.LeftShift }, new[] { Key.W, Key.A },
                    new[] { Key.S, Key.D }, new[] { Key.S, Key.A }
                };
                Vector2[] axes =
                {
                    Vector2.up, Vector2.down, Vector2.left, Vector2.right,
                    Vector2.one, new Vector2(-1f, 1f), new Vector2(1f, -1f), -Vector2.one
                };
                string[] labels =
                    { "forward-shift", "backward", "left", "right", "forward-right-shift", "forward-left", "backward-right", "backward-left" };
                var visual = (Player3DCharacterPresentation)root.Player.Visual;
                string capturePrefix = weapon == CombatWeaponId.Shotgun ? "shotgun" : "pistol";
                for (int direction = 0; direction < directions.Length; direction++)
                {
                    InputSystem.QueueStateEvent(keyboard, new KeyboardState(directions[direction]));
                    // The contract is the attained walking pace after ordinary acceleration,
                    // rather than the first few frames of a new input direction.
                    for (int frame = 0; frame < 32; frame++) yield return null;
                    Vector3 start = root.Hero.transform.position;
                    Quaternion view = camera.transform.rotation;
                    Vector3 forward = Vector3.ProjectOnPlane(camera.transform.forward, Vector3.up).normalized;
                    Vector3 right = Vector3.Cross(Vector3.up, forward);
                    var legs = new WalkingLegProbe(root.Hero);
                    float viewDrift = 0f, aimError = 0f, supportError = 0f, maximumRunBlend = 0f;
                    float minimumSpeed = float.PositiveInfinity, maximumSpeed = 0f;
                    Vector2 axis = axes[direction].normalized;
                    float expectedForwardSpeed = axis.y * (axis.y < 0f ? AimedBackwardSpeed : AimedWalkSpeed);
                    Vector3 expectedVelocity = forward * expectedForwardSpeed + right * (axis.x * AimedWalkSpeed);
                    bool keptAim = true, keptFirearmWalk = true;
                    int samples = 0;
                    probe.Sample = () =>
                    {
                        samples++;
                        legs.Sample();
                        viewDrift = Mathf.Max(viewDrift, Quaternion.Angle(view, camera.transform.rotation));
                        aimError = Mathf.Max(aimError, root.Hero.PistolAimErrorDegrees);
                        supportError = Mathf.Max(supportError, root.Hero.PistolSupportError);
                        maximumRunBlend = Mathf.Max(maximumRunBlend, visual.RunBlend);
                        float speed = root.Player.Motor.PlanarVelocity.magnitude;
                        minimumSpeed = Mathf.Min(minimumSpeed, speed);
                        maximumSpeed = Mathf.Max(maximumSpeed, speed);
                        keptFirearmWalk &= root.Hero.UsesFirearmWalkLocomotion && root.Hero.Footwork.UsesFirearmWalkClips;
                        keptAim &= root.Hero.Firearm.IsAiming && root.Hero.PistolAimAligned &&
                            root.CameraFollow.FreeAimActive && root.Player.Motor.MovementBasisActive;
                        if (direction >= 4 && (samples == 7 || samples == 19))
                            CaptureFirearmWalkingFeet(capturePrefix + "-aim-" + labels[direction] + "-feet-" + (samples - 1));
                    };
                    for (int frame = 0; frame < 24; frame++)
                    {
                        yield return null;
                        if (frame == 12 && direction >= 2 && direction < 4)
                            yield return CaptureFocusGameView(capturePrefix + "-aim-move-" + labels[direction]);
                    }
                    probe.Sample = null;
                    Vector3 travel = root.Hero.transform.position - start;
                    string context = weapon + " aim " + labels[direction];
                    PlayerMotorContactSample contact = root.Player.Motor.LastContact;
                    string movementEvidence = $"{context}: start={start:F3}, end={root.Hero.transform.position:F3}, " +
                        $"requested={root.Player.Motor.RequestedPlanarVelocity:F3}, actual={root.Player.Motor.PlanarVelocity:F3}, " +
                        $"wall={contact.HasSideCollision}, refused={contact.HasAreaRefusal}, push={contact.ConstraintPush:F3}, dt={Time.deltaTime:F4}.";
                    Assert.That(samples, Is.GreaterThanOrEqualTo(20), context);
                    Assert.That(Vector3.Distance(root.Player.Motor.RequestedPlanarVelocity, expectedVelocity),
                        Is.LessThan(.01f), "Aiming must request its reduced directional walking pace. " + movementEvidence);
                    Assert.That(minimumSpeed, Is.EqualTo(expectedVelocity.magnitude).Within(.08f),
                        "The visible hero must attain the reduced aimed walking speed. " + movementEvidence);
                    Assert.That(maximumSpeed, Is.EqualTo(expectedVelocity.magnitude).Within(.08f),
                        "Diagonal input must retain the normalized directional cap. " + movementEvidence);
                    Assert.That(keptFirearmWalk, Is.True,
                        context + ": the dedicated firearm walking clips must drive the legs beneath the held aim.");
                    Assert.That(maximumRunBlend, Is.LessThanOrEqualTo(.001f),
                        context + ": holding Shift while aiming must retain walking without a run blend.");
                    if (axes[direction].y != 0f)
                        Assert.That(Vector3.Dot(travel, forward) * axes[direction].y, Is.GreaterThan(.2f),
                            WalkingDiagnostic(context, start));
                    if (axes[direction].x != 0f)
                        Assert.That(Vector3.Dot(travel, right) * axes[direction].x, Is.GreaterThan(.2f),
                            WalkingDiagnostic(context, start));
                    if (axes[direction].y == 0f)
                        Assert.That(Mathf.Abs(Vector3.Dot(travel, forward)), Is.LessThan(.08f),
                            context + ": A/D must strafe rather than walk an arc.");
                    if (axes[direction].x == 0f)
                        Assert.That(Mathf.Abs(Vector3.Dot(travel, right)), Is.LessThan(.08f),
                            context + ": W/S must use the accepted horizontal camera direction.");
                    Assert.That(viewDrift, Is.LessThan(.03f), context + ": WASD cannot change camera yaw or pitch.");
                    Assert.That(keptAim, Is.True, context + ": every completed frame must keep a usable aim.");
                    Assert.That(aimError, Is.LessThanOrEqualTo(CombatActor.MaximumPistolAimErrorDegrees), context);
                    Assert.That(supportError, Is.LessThan(weapon == CombatWeaponId.Shotgun ? .025f : .02f),
                        context + ": the left palm must support the firearm.");
                    legs.AssertMoving(2f, context + ": both legs must walk beneath the aimed firearm.");
                    InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                    for (int frame = 0; frame < 24; frame++) yield return null;
                }

                // A short directional sample missed the reported fall after two
                // seconds. Cross that deadline in both directions without hits.
                Quaternion sustainedView = camera.transform.rotation;
                foreach (Key side in new[] { Key.A, Key.D })
                {
                    InputSystem.QueueStateEvent(keyboard, new KeyboardState(side));
                    Vector3 start = root.Hero.transform.position;
                    for (int frame = 0; frame < 132; frame++)
                    {
                        yield return null;
                        AssertPistolMovementHasNoImpactRecovery("Sustained aimed " + side);
                        Assert.That(root.CameraFollow.FreeAimActive && root.Player.Motor.MovementBasisActive, Is.True);
                        Assert.That(Quaternion.Angle(sustainedView, camera.transform.rotation), Is.LessThan(.03f));
                    }
                    Assert.That(Vector3.Distance(start, root.Hero.transform.position), Is.GreaterThan(1f));
                }
                foreach (Key direction in new[] { Key.A, Key.D, Key.W, Key.S, Key.A, Key.D })
                {
                    InputSystem.QueueStateEvent(keyboard, new KeyboardState(direction));
                    for (int frame = 0; frame < 6; frame++)
                    {
                        yield return null;
                        AssertPistolMovementHasNoImpactRecovery("Rapid aimed direction " + direction);
                        Assert.That(Quaternion.Angle(sustainedView, camera.transform.rotation), Is.LessThan(.03f));
                    }
                }
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                for (int frame = 0; frame < 24; frame++) yield return null;

                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.D));
                for (int frame = 0; frame < 8; frame++) yield return null;
                PistolCameraFrame beforeLook = ReadPistolCameraFrame();
                input.Set(mouse.delta, new Vector2(80f, -10f), queueEventOnly: true);
                yield return null;
                input.Set(mouse.delta, Vector2.zero, queueEventOnly: true);
                for (int frame = 0; frame < 32; frame++) yield return null;
                PistolCameraFrame afterLook = ReadPistolCameraFrame();
                Assert.That(Mathf.DeltaAngle(beforeLook.Rotation.eulerAngles.y, afterLook.Rotation.eulerAngles.y),
                    Is.EqualTo(12.8f).Within(.1f), "Mouse yaw must remain live and be consumed once while strafing.");
                Assert.That(Mathf.DeltaAngle(beforeLook.Rotation.eulerAngles.x, afterLook.Rotation.eulerAngles.x),
                    Is.EqualTo(1.4f).Within(.1f), "Mouse pitch must remain live while strafing.");
                Assert.That(Vector3.Distance(beforeLook.HeroPosition, afterLook.HeroPosition), Is.GreaterThan(.25f));
                AssertPistolCameraShotReady("Mouse look during " + weapon + " walk");
                Assert.That(root.Hero.PistolSupportError, Is.LessThan(weapon == CombatWeaponId.Shotgun ? .025f : .02f));
                yield return CaptureFocusGameView(capturePrefix + "-aim-move-mouse-look");
                int shots = root.Hero.Firearm.ShotSequence;
                int triggerFrame = Time.frameCount;
                input.Press(mouse.leftButton, queueEventOnly: true);
                yield return WaitFor(() => probe.CompletedFrame > triggerFrame, "The moving trigger needs a completed frame.");
                input.Release(mouse.leftButton, queueEventOnly: true);
                Assert.That(root.Hero.Firearm.ShotSequence, Is.EqualTo(shots + 1), "The hero must be able to fire while walking sideways.");
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                input.Release(mouse.rightButton, queueEventOnly: true);
                for (int frame = 0; frame < 40; frame++) yield return null;
                Assert.That(root.CameraFollow.FreeAimActive || root.Player.Motor.MovementBasisActive, Is.False);
                Vector3 turnStart = root.Hero.transform.position;
                Quaternion facing = root.Hero.transform.rotation;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.D));
                for (int frame = 0; frame < 16; frame++) yield return null;
                Assert.That(Quaternion.Angle(facing, root.Hero.transform.rotation), Is.GreaterThan(20f),
                    "Releasing RMB must restore the ordinary D turn.");
                Assert.That(Vector3.Distance(turnStart, root.Hero.transform.position), Is.LessThan(.02f),
                    "The restored ordinary D turn must not retain aim strafing.");
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                yield return null;

                // Point the stopped hero toward open floor so the run cap is
                // measured away from the square edge, retaining the live owner release.
                Vector3 centreDirection = Vector3.ProjectOnPlane(-root.Hero.transform.position, Vector3.up);
                root.Hero.transform.rotation = Quaternion.LookRotation(
                    centreDirection.sqrMagnitude > .0004f ? centreDirection : Vector3.back);
                Physics.SyncTransforms();
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W, Key.LeftShift));
                for (int frame = 0; frame < 108; frame++) yield return null;
                Assert.That(root.Hero.Firearm.AimRequested || root.Player.Motor.MovementBasisActive, Is.False);
                Assert.That(root.Player.Motor.RequestedPlanarVelocity.magnitude, Is.EqualTo(PlayerLocomotionModel.Run).Within(.01f),
                    "Releasing aim must restore ordinary Shift running.");
                Assert.That(root.Player.Motor.PlanarVelocity.magnitude, Is.EqualTo(PlayerLocomotionModel.Run).Within(.08f),
                    "The released aim sprint must attain the ordinary running cap.");
                Assert.That(visual.RunBlend, Is.GreaterThan(.95f),
                    "The ordinary run animation must return after aim releases its sprint restriction.");
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                for (int frame = 0; frame < 32; frame++) yield return null;

                input.Press(mouse.rightButton, queueEventOnly: true);
                for (int frame = 0; frame < 40; frame++) yield return null;
                Assert.That(root.Player.Motor.MovementBasisActive, Is.True);
                Assert.That(root.PauseMenu.Open(), Is.True);
                for (int frame = 0; frame < 3; frame++) yield return null;
                Assert.That(root.Player.Motor.MovementBasisActive || root.CameraFollow.FreeAimActive ||
                    root.Hero.Firearm.AimRequested, Is.False, "Pause must release the aim movement owner.");
                input.Release(mouse.rightButton, queueEventOnly: true);
                yield return null;
                Assert.That(root.PauseMenu.Cancel(), Is.True);
                yield return WaitFor(() => GameInput.CanRead(GameInputContext.Gameplay), "Pause did not release aiming input.");
                input.Press(mouse.rightButton, queueEventOnly: true);
                for (int frame = 0; frame < 40; frame++) yield return null;
                Assert.That(root.Player.Motor.MovementBasisActive, Is.True);
                root.ResetRound();
                Assert.That(root.Player.Motor.MovementBasisActive || root.CameraFollow.FreeAimActive ||
                    root.Hero.Firearm.AimRequested, Is.False, "Round reset must clear the previous aim movement owner immediately.");
                input.Release(mouse.rightButton, queueEventOnly: true);
                yield return null;
                LogAssert.NoUnexpectedReceived();
            }
            finally
            {
                if (root != null) root.AutomaticSimulation = false;
                if (probe != null) Object.DestroyImmediate(probe);
                if (mouse != null && mouse.added) InputSystem.RemoveDevice(mouse);
                if (keyboard != null && keyboard.added) InputSystem.RemoveDevice(keyboard);
                GameInput.HandleApplicationFocus(true);
                input.TearDown();
            }
        }

        [Category("CombatMigrationPending")]
        [Ignore("Migration pending: this scenario has not been adapted to current zombie and warehouse contracts.")]
        [UnityTest]
        public IEnumerator Range_FirearmAimDirectionChangesKeepLegsWithinAuthoredAnatomy(
            [ValueSource(nameof(AimedMovementWeapons))] CombatWeaponId weapon)
        {
            var input = new InputTestFixture();
            Keyboard keyboard = null;
            Mouse mouse = null;
            PistolCameraContinuityProbe probe = null;
            try
            {
                input.Setup();
                keyboard = InputSystem.AddDevice<Keyboard>();
                mouse = InputSystem.AddDevice<Mouse>();
                yield return SceneManager.LoadSceneAsync(SceneIds.MainMenu, LoadSceneMode.Single);
                Assert.That(CombatTestStartService.TryStart(weapon), Is.True);
                yield return AwaitSelectedCombatRange();
                PlacePair(8f);
                // Keep this continuous switching route in the open western sector,
                // away from the separate eastern obstacle's collision contract.
                root.Hero.ResetActor(new Vector3(-3f, PlayerFactory.GroundedRootOffset, 0f), Vector3.forward);
                Physics.SyncTransforms();
                root.SendMessage("OnApplicationFocus", true);
                GameInput.HandleApplicationFocus(true);
                Assert.That(root.SetOpponentFocus(false), Is.True);
                root.AutomaticSimulation = true;
                input.Press(mouse.rightButton, queueEventOnly: true);
                for (int frame = 0; frame < 60; frame++) yield return null;
                AssertPistolCameraShotReady("Rapid direction entry");
                var visual = (Player3DCharacterPresentation)root.Player.Visual;
                probe = root.gameObject.AddComponent<PistolCameraContinuityProbe>();
                yield return VerifySteadyFirearmWalking(input, keyboard, mouse, probe, weapon);
                var anatomy = new FirearmWalkAnatomyProbe(root.Hero, visual.Registry);
                var cadence = new FirearmWalkCadenceProbe(root.Hero);
                var temporal = new FirearmWalkTemporalProbe(root.Hero);
                Camera camera = root.CameraFollow.Camera;
                Quaternion view = camera.transform.rotation;
                Vector3 forward = Vector3.ProjectOnPlane(camera.transform.forward, Vector3.up).normalized;
                Vector3 right = Vector3.Cross(Vector3.up, forward);
                Key[][] directions =
                {
                    new[] { Key.W }, new[] { Key.D }, new[] { Key.S }, new[] { Key.A },
                    new[] { Key.D }, new[] { Key.A }, new[] { Key.W, Key.D }, new[] { Key.S, Key.A },
                    new[] { Key.W, Key.A }, new[] { Key.S, Key.D }, new[] { Key.W, Key.D }, new[] { Key.S, Key.A }
                };
                Vector2[] axes =
                {
                    Vector2.up, Vector2.right, Vector2.down, Vector2.left, Vector2.right, Vector2.left,
                    Vector2.one, -Vector2.one, new Vector2(-1f, 1f), new Vector2(1f, -1f), Vector2.one, -Vector2.one
                };
                string[] labels =
                {
                    "forward", "right", "backward", "left", "right-reversal", "left-reversal",
                    "forward-right", "backward-left", "forward-left", "backward-right", "forward-right-return", "backward-left-return"
                };
                string capturePrefix = weapon == CombatWeaponId.Shotgun ? "shotgun" : "pistol";
                bool keptAim = true, keptHealthyWalk = true;
                float maximumAimError = 0f, maximumRunBlend = 0f, maximumCameraDrift = 0f;
                for (int direction = 0; direction < directions.Length; direction++)
                {
                    int samples = 0;
                    string context = weapon + " aimed direction change to " + labels[direction];
                    cadence.BeginDirection(context, direction > 0);
                    probe.Sample = () =>
                    {
                        samples++;
                        anatomy.Sample(context, samples);
                        cadence.Sample(samples);
                        temporal.Sample(context, samples, false);
                        maximumAimError = Mathf.Max(maximumAimError, root.Hero.PistolAimErrorDegrees);
                        maximumRunBlend = Mathf.Max(maximumRunBlend, visual.RunBlend);
                        maximumCameraDrift = Mathf.Max(maximumCameraDrift, Quaternion.Angle(view, camera.transform.rotation));
                        keptAim &= root.Hero.Firearm.IsAiming && root.Hero.PistolAimAligned &&
                            root.CameraFollow.FreeAimActive && root.Player.Motor.MovementBasisActive;
                        keptHealthyWalk &= root.Hero.State.Phase == MeleePhase.Ready && root.Hero.UsesFirearmWalkLocomotion &&
                            root.Hero.Footwork.UsesFirearmWalkClips && root.Hero.ReceivedImpactCount == 0 &&
                            !root.Hero.IsKnockedDown && !root.Hero.IsRagdollActive && !root.Hero.IsWeaponDropped &&
                            !root.Hero.ImpactMotion.IsActive && !root.Hero.Footwork.RecoveryEpisodeActive;
                        if (direction > 0 && samples == 12)
                            CaptureFirearmWalkingFeet(capturePrefix + "-aim-direction-change-" + labels[direction]);
                    };
                    var held = new Key[directions[direction].Length + 1];
                    directions[direction].CopyTo(held, 0);
                    held[held.Length - 1] = Key.LeftShift;
                    InputSystem.QueueStateEvent(keyboard, new KeyboardState(held));
                    // Each new command begins at the previous direction's attained
                    // cap and then carries a full 90/180-degree braking and transfer.
                    for (int frame = 0; frame < 48; frame++) yield return null;
                    probe.Sample = null;
                    Vector2 axis = axes[direction].normalized;
                    Vector3 expected = forward * (axis.y * (axis.y < 0f ? AimedBackwardSpeed : AimedWalkSpeed)) +
                        right * (axis.x * AimedWalkSpeed);
                    Assert.That(samples, Is.GreaterThanOrEqualTo(40), context);
                    Assert.That(Vector3.Distance(root.Player.Motor.RequestedPlanarVelocity, expected), Is.LessThan(.01f), context);
                    Assert.That(Vector3.Distance(root.Player.Motor.PlanarVelocity, expected), Is.LessThan(.08f),
                        context + ": every following switch must start from full walking speed. " + WalkingDiagnostic(context, root.Hero.transform.position));
                    anatomy.AssertWithinAuthoredAnatomy();
                    cadence.AssertDirection();
                    Assert.That(keptAim && keptHealthyWalk, Is.True, context + ": a direction change must keep aim and healthy walking.");
                    Assert.That(maximumAimError, Is.LessThanOrEqualTo(CombatActor.MaximumPistolAimErrorDegrees), context);
                    Assert.That(maximumRunBlend, Is.LessThanOrEqualTo(.001f), context + ": Shift must remain blocked while aiming.");
                    Assert.That(maximumCameraDrift, Is.LessThan(.03f), context);
                    AssertPistolMovementHasNoImpactRecovery(context);
                }
                cadence.AssertContinuousWalk();
                temporal.ReportExtrema("Rendered direction changes");
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                input.Release(mouse.rightButton, queueEventOnly: true);
                yield return null;
                LogAssert.NoUnexpectedReceived();
            }
            finally
            {
                if (root != null) root.AutomaticSimulation = false;
                if (probe != null) Object.DestroyImmediate(probe);
                if (mouse != null && mouse.added) InputSystem.RemoveDevice(mouse);
                if (keyboard != null && keyboard.added) InputSystem.RemoveDevice(keyboard);
                GameInput.HandleApplicationFocus(true);
                input.TearDown();
            }
        }

        private IEnumerator VerifySteadyFirearmWalking(InputTestFixture input, Keyboard keyboard, Mouse mouse,
            PistolCameraContinuityProbe probe, CombatWeaponId weapon)
        {
            string context = weapon + " steady aimed walking";
            string prefix = weapon == CombatWeaponId.Shotgun ? "shotgun" : "pistol";
            var visual = (Player3DCharacterPresentation)root.Player.Visual;
            var anatomy = new FirearmWalkAnatomyProbe(root.Hero, visual.Registry);
            var cadence = new FirearmWalkCadenceProbe(root.Hero);
            var temporal = new FirearmWalkTemporalProbe(root.Hero);
            cadence.BeginDirection(context, false);
            Vector3 expected = Vector3.ProjectOnPlane(root.CameraFollow.Camera.transform.forward, Vector3.up).normalized * AimedWalkSpeed;
            int samples = 0;
            float maximumRunBlend = 0f, maximumAimError = 0f, maximumSupportError = 0f;
            bool keptAim = true;
            Vector3 preShotMuzzleForward = Vector3.zero, preShotCameraOffset = Vector3.zero;
            Quaternion preShotCameraRotation = Quaternion.identity;
            float preShotFieldOfView = 0f;
            probe.Sample = () =>
            {
                samples++;
                anatomy.Sample(context, samples);
                cadence.Sample(samples);
                temporal.Sample(context, samples, true);
                maximumRunBlend = Mathf.Max(maximumRunBlend, visual.RunBlend);
                maximumAimError = Mathf.Max(maximumAimError, root.Hero.PistolAimErrorDegrees);
                maximumSupportError = Mathf.Max(maximumSupportError, root.Hero.PistolSupportError);
                keptAim &= root.Hero.Firearm.IsAiming && root.Hero.PistolAimAligned && root.Hero.UsesFirearmWalkLocomotion &&
                    root.Hero.Footwork.UsesFirearmWalkClips && root.CameraFollow.FreeAimActive && root.Player.Motor.MovementBasisActive;
                preShotMuzzleForward = root.Hero.PistolMuzzle.forward;
                preShotCameraRotation = root.CameraFollow.Camera.transform.rotation;
                preShotCameraOffset = root.CameraFollow.Camera.transform.position - root.Hero.transform.position;
                preShotFieldOfView = root.CameraFollow.Camera.fieldOfView;
                if (samples == 42 || samples == 44 || samples == 46 || samples == 48)
                    CaptureFirearmWalkingFeet(prefix + "-aim-steady-walk-" + samples);
            };
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W, Key.LeftShift));
            for (int frame = 0; frame < 90; frame++)
            {
                yield return null;
                AssertPistolMovementHasNoImpactRecovery(context);
            }
            probe.Sample = null;
            Assert.That(samples, Is.GreaterThanOrEqualTo(85), context);
            Assert.That(Vector3.Distance(root.Player.Motor.RequestedPlanarVelocity, expected), Is.LessThan(.01f), context);
            Assert.That(Vector3.Distance(root.Player.Motor.PlanarVelocity, expected), Is.LessThan(.08f), context);
            anatomy.AssertWithinAuthoredAnatomy();
            cadence.AssertDirection();
            temporal.AssertSmoothSteadyContacts();
            temporal.ReportExtrema($"Rendered steady aim walk; max aim error={maximumAimError:F5}/{CombatActor.MaximumPistolAimErrorDegrees:F1} deg; " +
                $"max support error={maximumSupportError:F6}/0.003 m", true);
            temporal.AssertSteadyPelvis();
            temporal.AssertSteadyMuzzle();
            Assert.That(keptAim, Is.True, context);
            Assert.That(maximumAimError, Is.LessThanOrEqualTo(CombatActor.MaximumPistolAimErrorDegrees), context);
            Assert.That(maximumSupportError, Is.LessThanOrEqualTo(.003f), context + ": the actual palm must retain the firearm support contact.");
            Assert.That(maximumRunBlend, Is.LessThanOrEqualTo(.001f), context);

            // Stabilizing the walking grip must preserve the real trigger and
            // visible muzzle recoil, while the free-aim camera follows the root.
            int shots = root.Hero.Firearm.ShotSequence, rounds = root.Hero.Firearm.Rounds;
            float peakRecoil = 0f, sampledShotElapsed = -1f, triggerWait = 0f;
            float cameraAngle = 0f, cameraOffsetError = 0f, fieldOfViewError = 0f;
            bool triggerReleased = false;
            probe.Sample = () =>
            {
                var camera = root.CameraFollow.Camera;
                cameraAngle = Mathf.Max(cameraAngle, Quaternion.Angle(preShotCameraRotation, camera.transform.rotation));
                cameraOffsetError = Mathf.Max(cameraOffsetError,
                    Vector3.Distance(preShotCameraOffset, camera.transform.position - root.Hero.transform.position));
                fieldOfViewError = Mathf.Max(fieldOfViewError, Mathf.Abs(preShotFieldOfView - camera.fieldOfView));
                if (root.Hero.Firearm.ShotSequence != shots + 1) return;
                sampledShotElapsed = root.Hero.Firearm.ShotElapsed;
                if (sampledShotElapsed <= .1f)
                    peakRecoil = Mathf.Max(peakRecoil, Vector3.Angle(preShotMuzzleForward, root.Hero.PistolMuzzle.forward));
            };
            input.Press(mouse.leftButton, queueEventOnly: true);
            while (triggerWait < .5f && sampledShotElapsed < .1f)
            {
                yield return null;
                triggerWait += Time.deltaTime;
                AssertPistolMovementHasNoImpactRecovery(context + " moving shot");
                if (!triggerReleased && root.Hero.Firearm.ShotSequence > shots)
                {
                    input.Release(mouse.leftButton, queueEventOnly: true);
                    triggerReleased = true;
                }
            }
            probe.Sample = null;
            if (!triggerReleased) input.Release(mouse.leftButton, queueEventOnly: true);
            Assert.That(root.Hero.Firearm.ShotSequence, Is.EqualTo(shots + 1), context + ": one live moving trigger.");
            Assert.That(root.Hero.Firearm.Rounds, Is.EqualTo(rounds - 1), context + ": the moving shot spends one round.");
            Assert.That(sampledShotElapsed, Is.GreaterThanOrEqualTo(.1f), context + ": sample the completed firing peak.");
            Assert.That(peakRecoil, Is.GreaterThan(5f), context + ": final presented muzzle recoil in the first 0.1 seconds.");
            Assert.That(cameraAngle, Is.LessThan(.03f), context + ": firing retains free-aim camera rotation.");
            Assert.That(cameraOffsetError, Is.LessThan(.003f), context + ": firing retains the camera offset from the moving root.");
            Assert.That(fieldOfViewError, Is.LessThan(.001f), context + ": firing retains the camera field of view.");
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            input.Release(mouse.rightButton, queueEventOnly: true);
            int settleFrames = 0;
            float settleSeconds = 0f;
            bool released = false;
            while (settleSeconds < 1f)
            {
                yield return null;
                settleFrames++;
                settleSeconds += Time.deltaTime;
                AssertPistolMovementHasNoImpactRecovery("Steady walking owner release");
                if (settleFrames >= 32 && root.Player.Motor.PlanarVelocity.magnitude < .035f &&
                    !root.CameraFollow.FreeAimActive && !root.Player.Motor.MovementBasisActive &&
                    !root.Hero.Firearm.IsAiming && !root.Hero.UsesFirearmWalkLocomotion)
                { released = true; break; }
            }
            Assert.That(released, Is.True, "Release stopped aiming before restoring the original direction-change route.");
            PlacePair(8f);
            root.Hero.ResetActor(new Vector3(-3f, PlayerFactory.GroundedRootOffset, 0f), Vector3.forward);
            Physics.SyncTransforms();
            yield return VerifyFocusedSteadyFirearmWalking(input, keyboard, mouse, probe, weapon);
            PlacePair(8f);
            root.Hero.ResetActor(new Vector3(-3f, PlayerFactory.GroundedRootOffset, 0f), Vector3.forward);
            Physics.SyncTransforms();
            Assert.That(root.SetOpponentFocus(false), Is.True);
            input.Press(mouse.rightButton, queueEventOnly: true);
            for (int frame = 0; frame < 60; frame++) yield return null;
            AssertPistolCameraShotReady("Original direction-change route entry");
        }

        private IEnumerator VerifyFocusedSteadyFirearmWalking(InputTestFixture input, Keyboard keyboard, Mouse mouse,
            PistolCameraContinuityProbe probe, CombatWeaponId weapon)
        {
            string context = weapon + " focused steady aimed walking";
            Assert.That(root.IsOpponentFocused, Is.True, context);
            input.Press(mouse.rightButton, queueEventOnly: true);
            for (int frame = 0; frame < 60; frame++) yield return null;
            int samples = 0, settledSamples = 0;
            float maximumAimError = 0f, maximumSupportError = 0f, maximumRunBlend = 0f;
            bool keptFocusedAim = true;
            var visual = (Player3DCharacterPresentation)root.Player.Visual;
            probe.Sample = () =>
            {
                samples++;
                if (samples < 30 || Mathf.Abs(root.Player.Motor.PlanarVelocity.magnitude - AimedWalkSpeed) > .05f) return;
                settledSamples++;
                maximumAimError = Mathf.Max(maximumAimError, root.Hero.PistolAimErrorDegrees);
                maximumSupportError = Mathf.Max(maximumSupportError, root.Hero.PistolSupportError);
                maximumRunBlend = Mathf.Max(maximumRunBlend, visual.RunBlend);
                keptFocusedAim &= root.IsOpponentFocused && root.Hero.Firearm.IsAiming &&
                    root.Hero.PistolAimAligned && root.Hero.UsesFirearmWalkLocomotion && root.Hero.Footwork.UsesFirearmWalkClips;
            };
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W));
            for (int frame = 0; frame < 90; frame++)
            {
                yield return null;
                AssertPistolMovementHasNoImpactRecovery(context);
            }
            probe.Sample = null;
            string report = $"{context}: settled final samples={settledSamples}, " +
                $"max aim error={maximumAimError:F6}/0.6 deg, max support error={maximumSupportError:F6}/0.003 m.";
            LogAssert.Expect(LogType.Log, report);
            Debug.Log(report);
            Assert.That(settledSamples, Is.GreaterThanOrEqualTo(50), report);
            Assert.That(keptFocusedAim, Is.True, context);
            Assert.That(root.Player.Motor.RequestedPlanarVelocity.magnitude, Is.EqualTo(AimedWalkSpeed).Within(.01f), context);
            Assert.That(root.Player.Motor.PlanarVelocity.magnitude, Is.EqualTo(AimedWalkSpeed).Within(.08f), context);
            Assert.That(maximumAimError, Is.LessThanOrEqualTo(.6f), report);
            Assert.That(maximumSupportError, Is.LessThanOrEqualTo(.003f), report);
            Assert.That(maximumRunBlend, Is.LessThanOrEqualTo(.001f), context);
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            input.Release(mouse.rightButton, queueEventOnly: true);
            int settleFrames = 0;
            float settleSeconds = 0f;
            bool released = false;
            while (settleSeconds < 1f)
            {
                yield return null;
                settleFrames++;
                settleSeconds += Time.deltaTime;
                AssertPistolMovementHasNoImpactRecovery(context + " release");
                if (settleFrames >= 32 && root.Player.Motor.PlanarVelocity.magnitude < .035f &&
                    !root.Hero.Firearm.IsAiming && !root.Hero.UsesFirearmWalkLocomotion)
                { released = true; break; }
            }
            Assert.That(released, Is.True, context + ": stop and lower the firearm before restoring the continuous route.");
        }

        private sealed class FirearmWalkTemporalProbe
        {
            // At 60 Hz the old cubic stride can travel about .60 m/s in its
            // touchdown frame. The C2 endpoint patch brings that below .40;
            // allow rendered IK up to .55 while source validation owns true
            // endpoint acceleration. A short patch is not linear in time.
            private const float MaximumTouchdownSpeed = .55f, MaximumEndpointFrameSeconds = .0175f;
            private const float MaximumSteadyPelvisAmplitude = .02f, MaximumSteadyPelvisSpeed = .18f;
            private const float MaximumSteadyMuzzleAmplitude = .012f, MaximumSteadyMuzzleSpeed = .10f;
            private readonly CombatActor actor;
            private readonly Transform pelvis, rightShoulder;
            private readonly Transform[] soles, knees;
            private readonly List<Frame> history = new List<Frame>(4);
            private readonly int initialSequence;
            private int previousSequence, checkedContacts;
            private float seconds, previousContactSeconds = -1f;
            private float touchdownSpeed, endpointAcceleration, soleSpeed, kneeSpeed, soleAcceleration;
            private string touchdownEvidence, endpointEvidence, soleSpeedEvidence, kneeSpeedEvidence, accelerationEvidence;
            private string steadyContactEvidence;
            private int entryPelvisSamples, steadyPelvisSamples;
            private float entryPelvisMinimum, entryPelvisMaximum, entryPelvisSpeed, entryPreviousHeight, entryPreviousSeconds;
            private float steadyPelvisMinimum = float.PositiveInfinity, steadyPelvisMaximum = float.NegativeInfinity, steadyPelvisSpeed;
            private string steadyLowEvidence, steadyHighEvidence, steadyPelvisSpeedEvidence, entryPelvisSpeedEvidence;
            private float steadyMuzzleMinimum = float.PositiveInfinity, steadyMuzzleMaximum = float.NegativeInfinity, steadyMuzzleSpeed;
            private Frame steadyMuzzleLowFrame, steadyMuzzleHighFrame;
            private string steadyMuzzleLowEvidence, steadyMuzzleHighEvidence, steadyMuzzleSpeedEvidence;

            private struct Frame
            {
                public float Seconds, Speed, PelvisHeight, RootHeight, AimError, SupportError, AimLever;
                public int Number, Sample, TransferSequence;
                public Vector3 LeftSole, RightSole, LeftKnee, RightKnee, MuzzleLocal;
                public Quaternion AimMotionRotation;
                public Vector3 Sole(int side) => side == 0 ? LeftSole : RightSole;
                public Vector3 Knee(int side) => side == 0 ? LeftKnee : RightKnee;
                public override string ToString() => $"frame={Number}, sample={Sample}, transfer={TransferSequence}, time={Seconds:F6}, speed={Speed:F4}, " +
                    $"pelvisAboveRoot={PelvisHeight:F6}, rootHeight={RootHeight:F6}, " +
                    $"muzzleLocal={MuzzleLocal:F6}, aimError={AimError:F6}, supportError={SupportError:F6}, aimLever={AimLever:F6}, " +
                    $"soles={LeftSole:F6}/{RightSole:F6}, knees={LeftKnee:F6}/{RightKnee:F6}";
            }

            public FirearmWalkTemporalProbe(CombatActor actor)
            {
                this.actor = actor;
                pelvis = FindAnatomicalBone(actor, "pelvis");
                rightShoulder = FindAnatomicalBone(actor, "upper_arm.R");
                entryPreviousHeight = entryPelvisMinimum = entryPelvisMaximum = pelvis.position.y - actor.transform.position.y;
                soles = new[] { FindAnatomicalBone(actor, "foot.L"), FindAnatomicalBone(actor, "foot.R") };
                knees = new[] { FindAnatomicalBone(actor, "shin.L"), FindAnatomicalBone(actor, "shin.R") };
                previousSequence = initialSequence = actor.Footwork.FirearmWalkTransferSequence;
            }

            public void Sample(string context, int sample, bool steadyForward)
            {
                if (Time.deltaTime <= .000001f) return;
                seconds += Time.deltaTime;
                var current = new Frame
                {
                    Seconds = seconds, Speed = actor.AchievedPlanarVelocity.magnitude, Number = Time.frameCount, Sample = sample,
                    TransferSequence = actor.Footwork.FirearmWalkTransferSequence,
                    PelvisHeight = pelvis.position.y - actor.transform.position.y, RootHeight = actor.transform.position.y,
                    MuzzleLocal = actor.transform.InverseTransformPoint(actor.PistolMuzzle.position),
                    AimError = actor.PistolAimErrorDegrees, SupportError = actor.PistolSupportError,
                    AimMotionRotation = Quaternion.FromToRotation(actor.PistolAimIntentPoint - rightShoulder.position,
                        actor.PistolAimPoint - rightShoulder.position),
                    AimLever = Vector3.Distance(rightShoulder.position, actor.PistolMuzzle.position),
                    LeftSole = soles[0].position, RightSole = soles[1].position,
                    LeftKnee = knees[0].position, RightKnee = knees[1].position
                };
                if (steadyForward) MeasurePelvis(context, current);
                if (history.Count > 0)
                {
                    Frame previous = history[history.Count - 1];
                    float dt = current.Seconds - previous.Seconds;
                    for (int side = 0; side < 2; side++)
                    {
                        string evidence = $"{context}, side={side}; previous[{previous}], current[{current}]";
                        float footVelocity = Vector3.Distance(current.Sole(side), previous.Sole(side)) / dt;
                        float kneeVelocity = Vector3.Distance(current.Knee(side), previous.Knee(side)) / dt;
                        if (footVelocity > soleSpeed) { soleSpeed = footVelocity; soleSpeedEvidence = evidence; }
                        if (kneeVelocity > kneeSpeed) { kneeSpeed = kneeVelocity; kneeSpeedEvidence = evidence; }
                        if (history.Count < 2) continue;
                        Frame before = history[history.Count - 2];
                        float acceleration = Acceleration(before, previous, current, side).magnitude;
                        if (acceleration > soleAcceleration)
                        { soleAcceleration = acceleration; accelerationEvidence = evidence + $", before[{before}]"; }
                    }
                }
                int sequence = actor.Footwork.FirearmWalkTransferSequence;
                if (sequence != previousSequence)
                {
                    float interval = seconds - previousContactSeconds;
                    float naturalInterval = .8f / AimedWalkSpeed;
                    bool left = actor.Footwork.JournalLeftSupport, right = actor.Footwork.JournalRightSupport;
                    bool natural = previousContactSeconds >= 0f && Mathf.Abs(interval - naturalInterval) <= .04f;
                    bool qualified = history.Count == 4 && QualifiedWindow(current);
                    if (steadyForward)
                        steadyContactEvidence += $"sequence={sequence}, interval={interval:F5}, natural={natural}, " +
                            $"qualified={qualified}, support={left}/{right}, current[{current}]; ";
                    if (steadyForward && sequence == previousSequence + 1 && sequence > initialSequence + 1 &&
                        natural && left != right && qualified)
                        MeasureEndpoint(context, current, left ? 0 : 1);
                    previousContactSeconds = seconds;
                    previousSequence = sequence;
                }
                if (history.Count == 4) history.RemoveAt(0);
                history.Add(current);
            }

            private void MeasurePelvis(string context, Frame current)
            {
                entryPelvisSamples++;
                entryPelvisMinimum = Mathf.Min(entryPelvisMinimum, current.PelvisHeight);
                entryPelvisMaximum = Mathf.Max(entryPelvisMaximum, current.PelvisHeight);
                float entrySpeed = Mathf.Abs(current.PelvisHeight - entryPreviousHeight) / (current.Seconds - entryPreviousSeconds);
                if (entrySpeed > entryPelvisSpeed)
                {
                    entryPelvisSpeed = entrySpeed;
                    entryPelvisSpeedEvidence = $"{context}, previousHeight={entryPreviousHeight:F6}, previousTime={entryPreviousSeconds:F6}; current[{current}]";
                }
                entryPreviousHeight = current.PelvisHeight;
                entryPreviousSeconds = current.Seconds;
                // Exclude acceleration and the initial partial step from the
                // steady body-height contract; retain them in entry diagnostics.
                if (current.Sample < 30 || current.TransferSequence < initialSequence + 2 ||
                    Mathf.Abs(current.Speed - AimedWalkSpeed) > .05f) return;
                steadyPelvisSamples++;
                if (current.PelvisHeight < steadyPelvisMinimum)
                { steadyPelvisMinimum = current.PelvisHeight; steadyLowEvidence = $"{context}, current[{current}]"; }
                if (current.PelvisHeight > steadyPelvisMaximum)
                { steadyPelvisMaximum = current.PelvisHeight; steadyHighEvidence = $"{context}, current[{current}]"; }
                if (current.MuzzleLocal.x < steadyMuzzleMinimum)
                {
                    steadyMuzzleMinimum = current.MuzzleLocal.x;
                    steadyMuzzleLowFrame = current;
                    steadyMuzzleLowEvidence = $"{context}, current[{current}]";
                }
                if (current.MuzzleLocal.x > steadyMuzzleMaximum)
                {
                    steadyMuzzleMaximum = current.MuzzleLocal.x;
                    steadyMuzzleHighFrame = current;
                    steadyMuzzleHighEvidence = $"{context}, current[{current}]";
                }
                if (history.Count == 0) return;
                Frame previous = history[history.Count - 1];
                if (previous.Sample < 30 || previous.TransferSequence < initialSequence + 2 ||
                    Mathf.Abs(previous.Speed - AimedWalkSpeed) > .05f) return;
                float speed = Mathf.Abs(current.PelvisHeight - previous.PelvisHeight) / (current.Seconds - previous.Seconds);
                if (speed > steadyPelvisSpeed)
                {
                    steadyPelvisSpeed = speed;
                    steadyPelvisSpeedEvidence = $"{context}, previous[{previous}], current[{current}]";
                }
                float muzzleSpeed = Mathf.Abs(current.MuzzleLocal.x - previous.MuzzleLocal.x) / (current.Seconds - previous.Seconds);
                float motionAllowance = AimMotionTravelAllowance(previous, current) / (current.Seconds - previous.Seconds);
                float residualSpeed = Mathf.Max(0f, muzzleSpeed - motionAllowance);
                if (residualSpeed > steadyMuzzleSpeed)
                {
                    steadyMuzzleSpeed = residualSpeed;
                    steadyMuzzleSpeedEvidence = $"{context}, raw={muzzleSpeed:F6} m/s, aim allowance={motionAllowance:F6} m/s; previous[{previous}], current[{current}]";
                }
            }

            private static float AimMotionTravelAllowance(Frame previous, Frame current) =>
                Quaternion.Angle(previous.AimMotionRotation, current.AimMotionRotation) * Mathf.Deg2Rad *
                Mathf.Max(previous.AimLever, current.AimLever);

            private bool QualifiedWindow(Frame current)
            {
                Frame previous = history[0];
                foreach (Frame frame in history)
                {
                    if (Mathf.Abs(frame.Speed - AimedWalkSpeed) > .05f) return false;
                    if (frame.Seconds != previous.Seconds && frame.Seconds - previous.Seconds > MaximumEndpointFrameSeconds) return false;
                    previous = frame;
                }
                return Mathf.Abs(current.Speed - AimedWalkSpeed) <= .05f &&
                    current.Seconds - previous.Seconds <= MaximumEndpointFrameSeconds;
            }

            private void MeasureEndpoint(string context, Frame current, int side)
            {
                Frame a = history[0], b = history[1], c = history[2], d = history[3];
                float landedSpeed = Vector3.Distance(current.Sole(side), d.Sole(side)) / (current.Seconds - d.Seconds);
                if (landedSpeed > touchdownSpeed || touchdownEvidence == null)
                {
                    touchdownSpeed = landedSpeed;
                    touchdownEvidence = $"{context}, side={side}, touchdown speed={landedSpeed:F4} m/s, " +
                        $"dt={current.Seconds - d.Seconds:F6}; previous[{d}], contact[{current}]";
                }
                Vector3 first = Acceleration(a, b, c, side), last = Acceleration(b, c, d, side);
                float firstTime = (a.Seconds + 2f * b.Seconds + c.Seconds) * .25f;
                float lastTime = (b.Seconds + 2f * c.Seconds + d.Seconds) * .25f;
                Vector3 slope = (last - first) / (lastTime - firstTime);
                Vector3 start = last + slope * (d.Seconds - lastTime);
                Vector3 end = last + slope * (current.Seconds - lastTime);
                Vector3 change = end - start;
                float fraction = change.sqrMagnitude > .000001f ? Mathf.Clamp01(-Vector3.Dot(start, change) / change.sqrMagnitude) : 0f;
                float estimate = (start + change * fraction).magnitude;
                checkedContacts++;
                if (estimate <= endpointAcceleration && endpointEvidence != null) return;
                endpointAcceleration = estimate;
                endpointEvidence = $"{context}, side={side}, endpoint={estimate:F3} m/s², " +
                    $"contact bracket={d.Seconds:F6}..{current.Seconds:F6}, preAccelerations={first:F6}/{last:F6}, " +
                    $"bracketAccelerations={start:F6}/{end:F6}; a[{a}], b[{b}], c[{c}], d[{d}], contact[{current}]";
            }

            private static Vector3 Acceleration(Frame a, Frame b, Frame c, int side)
            {
                Vector3 before = (b.Sole(side) - a.Sole(side)) / (b.Seconds - a.Seconds);
                Vector3 after = (c.Sole(side) - b.Sole(side)) / (c.Seconds - b.Seconds);
                return (after - before) / ((c.Seconds - a.Seconds) * .5f);
            }

            public void AssertSmoothSteadyContacts()
            {
                Assert.That(checkedContacts, Is.GreaterThanOrEqualTo(2),
                    "Measure at least two full-speed ordinary touchdowns after the partial first step. " + steadyContactEvidence);
                Assert.That(touchdownSpeed, Is.LessThanOrEqualTo(MaximumTouchdownSpeed),
                    "The real walking sole must ease into stationary support. " + touchdownEvidence);
            }

            public void AssertSteadyPelvis()
            {
                Assert.That(steadyPelvisSamples, Is.GreaterThanOrEqualTo(40),
                    "Measure body height after two transfers at full aimed walking speed. " + DescribePelvis());
                Assert.That(steadyPelvisMaximum - steadyPelvisMinimum, Is.LessThanOrEqualTo(MaximumSteadyPelvisAmplitude),
                    "Steady aimed walking must keep vertical body travel within two centimetres. " + DescribePelvis());
                Assert.That(steadyPelvisSpeed, Is.LessThanOrEqualTo(MaximumSteadyPelvisSpeed),
                    "The final presented body must not hop between otherwise valid foot poses. " + DescribePelvis());
            }

            private string DescribePelvis() =>
                $"pelvis whole window including entry: amplitude={entryPelvisMaximum - entryPelvisMinimum:F5} m, vertical speed={entryPelvisSpeed:F5} m/s " +
                $"({entryPelvisSpeedEvidence}); settled samples={steadyPelvisSamples}, height={steadyPelvisMinimum:F5}..{steadyPelvisMaximum:F5} m, " +
                $"amplitude={steadyPelvisMaximum - steadyPelvisMinimum:F5} m, vertical speed={steadyPelvisSpeed:F5} m/s; " +
                $"low[{steadyLowEvidence}], high[{steadyHighEvidence}], fastest[{steadyPelvisSpeedEvidence}]";

            public void AssertSteadyMuzzle()
            {
                Assert.That(steadyPelvisSamples, Is.GreaterThanOrEqualTo(40),
                    "Measure the actual muzzle after two transfers at full aimed walking speed. " + DescribeMuzzle());
                float aimAllowance = AimMotionTravelAllowance(steadyMuzzleLowFrame, steadyMuzzleHighFrame);
                Assert.That(steadyMuzzleMaximum - steadyMuzzleMinimum, Is.LessThanOrEqualTo(MaximumSteadyMuzzleAmplitude + aimAllowance),
                    "Body transfers retain the lateral hold apart from the measured angular movement of the hands. " + DescribeMuzzle());
                Assert.That(steadyMuzzleSpeed, Is.LessThanOrEqualTo(MaximumSteadyMuzzleSpeed),
                    "Body transfers cannot add rapid lateral shaking beyond the measured angular hand motion. " + DescribeMuzzle());
            }

            private string DescribeMuzzle() =>
                $"settled muzzle samples={steadyPelvisSamples}, actor-local lateral range={steadyMuzzleMinimum:F6}..{steadyMuzzleMaximum:F6} m, " +
                $"amplitude={steadyMuzzleMaximum - steadyMuzzleMinimum:F6}/{MaximumSteadyMuzzleAmplitude:F3} m + " +
                $"aim allowance={AimMotionTravelAllowance(steadyMuzzleLowFrame, steadyMuzzleHighFrame):F6} m, " +
                $"residual lateral speed={steadyMuzzleSpeed:F6}/{MaximumSteadyMuzzleSpeed:F2} m/s; " +
                $"low[{steadyMuzzleLowEvidence}], high[{steadyMuzzleHighEvidence}], fastest[{steadyMuzzleSpeedEvidence}]";

            public void ReportExtrema(string label, bool log = false)
            {
                string report = $"{label}: steady touchdown={touchdownSpeed:F4} m/s across {checkedContacts} contacts ({touchdownEvidence}); " +
                $"endpoint acceleration extrapolation (diagnostic only)={endpointAcceleration:F3} m/s² ({endpointEvidence}); " +
                $"peak sole speed={soleSpeed:F3} m/s ({soleSpeedEvidence}); peak knee speed={kneeSpeed:F3} m/s ({kneeSpeedEvidence}); " +
                $"peak sole acceleration={soleAcceleration:F3} m/s² ({accelerationEvidence}). " +
                (entryPelvisSamples > 0 ? DescribePelvis() + "; " + DescribeMuzzle() : string.Empty);
                TestContext.WriteLine(report);
                if (!log) return;
                LogAssert.Expect(LogType.Log, report);
                Debug.Log(report);
            }
        }

        private sealed class FirearmWalkCadenceProbe
        {
            // The authored 1.6 m cycle contains two transfers: at the 2.21 m/s
            // aimed cap, a complete step normally lasts .362 s. Render timing may
            // shorten that to .20 s; a turn may need one earlier touchdown.
            private const float AuthoredTransferTravel = .8f, MinimumFullTransferInterval = .20f;
            private readonly CombatActor actor;
            private readonly List<string> transfers = new List<string>();
            private Vector3 previousRoot;
            private int previousSequence, directionTransfers, totalTransfers, directionChanges, shortIntervals;
            private float elapsed, directionElapsed, distance, directionDistance;
            private float previousTransferTime = -1f, previousTransferFrameSeconds;
            private float shortestInterval;
            private string context, shortestEvidence;
            private bool directionChanged;

            public FirearmWalkCadenceProbe(CombatActor actor)
            {
                this.actor = actor;
                previousRoot = actor.transform.position;
                previousSequence = actor.Footwork.FirearmWalkTransferSequence;
            }

            public void BeginDirection(string context, bool changed)
            {
                this.context = context;
                directionChanged = changed;
                if (changed) directionChanges++;
                directionTransfers = shortIntervals = 0;
                directionElapsed = directionDistance = 0f;
                shortestInterval = float.PositiveInfinity;
                shortestEvidence = null;
                transfers.Clear();
            }

            public void Sample(int sample)
            {
                float seconds = Time.deltaTime;
                elapsed += seconds;
                directionElapsed += seconds;
                Vector3 current = actor.transform.position;
                float travel = Vector3.ProjectOnPlane(current - previousRoot, Vector3.up).magnitude;
                distance += travel;
                directionDistance += travel;
                previousRoot = current;
                int sequence = actor.Footwork.FirearmWalkTransferSequence;
                int completed = sequence - previousSequence;
                Assert.That(completed, Is.GreaterThanOrEqualTo(0), context + ": continuous walking must retain its transfer sequence.");
                previousSequence = sequence;
                if (completed == 0) return;
                directionTransfers += completed;
                totalTransfers += completed;
                string evidence = $"frame={Time.frameCount}, sample={sample}, time={elapsed:F3} s, dt={seconds:F3} s, " +
                    $"completed={completed}, root={current:F3}, supports={actor.Footwork.JournalLeftSupport}/{actor.Footwork.JournalRightSupport}";
                transfers.Add(evidence);
                if (previousTransferTime >= 0f && completed == 1)
                {
                    float interval = elapsed - previousTransferTime;
                    // Completion is observed after a frame, so allow the two
                    // endpoint frames rather than assuming a fixed frame rate.
                    float observedMinimum = MinimumFullTransferInterval - seconds - previousTransferFrameSeconds;
                    if (interval < observedMinimum) shortIntervals++;
                    if (interval < shortestInterval)
                    {
                        shortestInterval = interval;
                        shortestEvidence = $"interval={interval:F3} s, allowed={observedMinimum:F3} s; " + evidence;
                    }
                }
                // Several completions in one short frame imply short intervals
                // even when an alternating support flag would hide them.
                if (completed > 1 && seconds < MinimumFullTransferInterval)
                    shortIntervals += completed - 1;
                previousTransferTime = elapsed;
                previousTransferFrameSeconds = seconds;
            }

            public void AssertDirection()
            {
                // A carried partial phase may land once, and a changed command
                // may spend one additional transfer to keep the old support safe.
                int phaseBudget = Mathf.FloorToInt((directionDistance + .025f) / AuthoredTransferTravel) +
                    1 + (directionChanged ? 1 : 0);
                string evidence = $"{context}: {directionTransfers} transfers/{directionElapsed:F3} s over {directionDistance:F3} m, " +
                    $"short intervals={shortIntervals}, total={totalTransfers}/{elapsed:F3} s over {distance:F3} m. " +
                    shortestEvidence + " Contacts: " + string.Join("; ", transfers);
                Assert.That(directionTransfers, Is.GreaterThan(0), "The measured walking phase must actually transfer a foot. " + evidence);
                Assert.That(directionTransfers, Is.LessThanOrEqualTo(phaseBudget),
                    "Steady walking must retain its authored cadence after one possible turn correction. " + evidence);
                Assert.That(shortIntervals, Is.LessThanOrEqualTo(directionChanged ? 1 : 0),
                    "A turn may hurry one touchdown; it must not hurry every following step. " + evidence);
                AssertContinuousWalk();
            }

            public void AssertContinuousWalk()
            {
                // Count the initial partial step once across the whole route;
                // per-phase rounding must not conceal sustained rapid stepping.
                int budget = Mathf.FloorToInt((distance + .025f) / AuthoredTransferTravel) + 1 + directionChanges;
                Assert.That(totalTransfers, Is.LessThanOrEqualTo(budget),
                    $"{context}: {totalTransfers} completed transfers/{elapsed:F3} s over {distance:F3} m, " +
                    $"budget={budget} with one initial partial step and {directionChanges} possible turn corrections.");
            }
        }

        private sealed class FirearmWalkAnatomyProbe
        {
            // These authored limits are checked by build-combat-firearm-walk-3d-model.py;
            // allow five degrees/.025 m for rendered IK and import interpolation.
            private const float MaximumHipSwing = 70f, MaximumHipAbduction = 50f, MaximumPelvisLowering = .205f;
            private const float MinimumFootSeparation = .155f, MinimumKneeSeparation = .06f, BentKneeReserve = .018f;
            private readonly CombatActor actor;
            private readonly Transform pelvis;
            private readonly Transform[] hips = new Transform[2], knees = new Transform[2], feet = new Transform[2];
            private readonly Vector3[] restThigh = new Vector3[2], restLateral = new Vector3[2];
            private readonly float[] legLengths = new float[2];
            private readonly float neutralPelvisHeight, maximumFootSpread;
            private float hipSwing, hipAbduction, pelvisLowering, footSpread, reachError;
            private float minimumFootSeparation = float.PositiveInfinity, minimumKneeSeparation = float.PositiveInfinity;
            private string worstContext, closestFeetContext, closestKneesContext;
            private string closestFeetPose, closestKneesPose, maximumReachPose;

            public FirearmWalkAnatomyProbe(CombatActor actor, Player3DAssetRegistry registry)
            {
                this.actor = actor;
                pelvis = registry.Anchors.Pelvis;
                neutralPelvisHeight = pelvis.position.y - actor.transform.position.y;
                GameObject prefab = Resources.Load<GameObject>("Player/Player3DV2");
                var rest = prefab.GetComponentInChildren<Player3DAssetRegistry>(true);
                Transform restPelvis = rest.Anchors.Pelvis;
                Player3DAnatomicalPart[] parts =
                {
                    Player3DAnatomicalPart.LeftThigh, Player3DAnatomicalPart.LeftShin, Player3DAnatomicalPart.LeftFoot,
                    Player3DAnatomicalPart.RightThigh, Player3DAnatomicalPart.RightShin, Player3DAnatomicalPart.RightFoot
                };
                for (int side = 0; side < 2; side++)
                {
                    int start = side * 3;
                    hips[side] = Bone(registry, parts[start]); knees[side] = Bone(registry, parts[start + 1]);
                    feet[side] = Bone(registry, parts[start + 2]);
                    Transform hip = Bone(rest, parts[start]), knee = Bone(rest, parts[start + 1]), foot = Bone(rest, parts[start + 2]);
                    legLengths[side] = Vector3.Distance(hip.position, knee.position) + Vector3.Distance(knee.position, foot.position);
                    restThigh[side] = restPelvis.InverseTransformDirection(knee.position - hip.position).normalized;
                    Vector3 restForward = Vector3.ProjectOnPlane(restPelvis.InverseTransformDirection(prefab.transform.forward), restThigh[side]).normalized;
                    restLateral[side] = Vector3.Cross(restThigh[side], restForward).normalized;
                }
                maximumFootSpread = Vector3.Distance(Bone(rest, Player3DAnatomicalPart.LeftThigh).position,
                    Bone(rest, Player3DAnatomicalPart.RightThigh).position) +
                    (legLengths[0] + legLengths[1]) * Mathf.Sin(MaximumHipAbduction * Mathf.Deg2Rad);
            }

            private static Transform Bone(Player3DAssetRegistry registry, Player3DAnatomicalPart part)
            {
                Assert.That(registry.TryGetPart(part, out Player3DAnatomicalPartBinding binding), Is.True, "The original rig must register " + part);
                Assert.That(binding.Bone, Is.Not.Null, "The original rig must retain " + part);
                return binding.Bone;
            }

            public void Sample(string context, int sample)
            {
                float spread = Vector3.ProjectOnPlane(feet[0].position - feet[1].position, Vector3.up).magnitude;
                if (spread > footSpread) { footSpread = spread; worstContext = context; }
                float feetDistance = Vector3.Distance(feet[0].position, feet[1].position);
                if (feetDistance < minimumFootSeparation)
                {
                    minimumFootSeparation = feetDistance;
                    closestFeetContext = context;
                    closestFeetPose = DescribePose(sample);
                }
                float kneeDistance = Vector3.Distance(knees[0].position, knees[1].position);
                if (kneeDistance < minimumKneeSeparation)
                {
                    minimumKneeSeparation = kneeDistance;
                    closestKneesContext = context;
                    closestKneesPose = DescribePose(sample);
                }
                pelvisLowering = Mathf.Max(pelvisLowering, neutralPelvisHeight - (pelvis.position.y - actor.transform.position.y));
                for (int side = 0; side < 2; side++)
                {
                    Vector3 thigh = pelvis.InverseTransformDirection(knees[side].position - hips[side].position).normalized;
                    hipSwing = Mathf.Max(hipSwing, Vector3.Angle(restThigh[side], thigh));
                    hipAbduction = Mathf.Max(hipAbduction, Mathf.Abs(Mathf.Asin(Mathf.Clamp(Vector3.Dot(thigh, restLateral[side]), -1f, 1f))) * Mathf.Rad2Deg);
                    float reach = Vector3.Distance(hips[side].position, feet[side].position) - (legLengths[side] - BentKneeReserve);
                    if (reach > reachError)
                    {
                        reachError = reach;
                        maximumReachPose = $"{context}, side={(side == 0 ? "left" : "right")}, chain={legLengths[side]:F3} m, " +
                            DescribePose(sample);
                    }
                }
            }

            private string DescribePose(int sample)
            {
                Transform frame = actor.transform;
                return $"frame={Time.frameCount}, sample={sample}, root={frame.position:F3}, " +
                    $"pelvisLocal={frame.InverseTransformPoint(pelvis.position):F3}, " +
                    $"leftHipLocal={frame.InverseTransformPoint(hips[0].position):F3}, rightHipLocal={frame.InverseTransformPoint(hips[1].position):F3}, " +
                    $"leftKneeLocal={frame.InverseTransformPoint(knees[0].position):F3}, rightKneeLocal={frame.InverseTransformPoint(knees[1].position):F3}, " +
                    $"leftSoleLocal={frame.InverseTransformPoint(feet[0].position):F3}, rightSoleLocal={frame.InverseTransformPoint(feet[1].position):F3}.";
            }

            public void AssertWithinAuthoredAnatomy()
            {
                string evidence = $"{worstContext}: spread={footSpread:F3}/{maximumFootSpread:F3} m, " +
                    $"hipSwing={hipSwing:F1}, hipAbduction={hipAbduction:F1}, pelvisLowering={pelvisLowering:F3} m, reachError={reachError:F3} m.";
                Assert.That(minimumFootSeparation, Is.GreaterThanOrEqualTo(MinimumFootSeparation),
                    $"{closestFeetContext}: changing take must not cross the boots; foot separation={minimumFootSeparation:F3} m. {closestFeetPose}");
                Assert.That(minimumKneeSeparation, Is.GreaterThanOrEqualTo(MinimumKneeSeparation),
                    $"{closestKneesContext}: changing take must retain knee clearance; knee separation={minimumKneeSeparation:F3} m. {closestKneesPose}");
                Assert.That(footSpread, Is.LessThanOrEqualTo(maximumFootSpread), "Direction changes must not open a near split. " + evidence);
                Assert.That(hipSwing, Is.LessThanOrEqualTo(MaximumHipSwing), "The hip must retain the authored walking swing. " + evidence);
                Assert.That(hipAbduction, Is.LessThanOrEqualTo(MaximumHipAbduction), "The hip must retain the authored lateral reach. " + evidence);
                Assert.That(pelvisLowering, Is.LessThanOrEqualTo(MaximumPelvisLowering), "The pelvis must not collapse to reach a stale foot. " + evidence);
                Assert.That(reachError, Is.LessThanOrEqualTo(.01f),
                    "The original leg lengths must retain the authored bent-knee reserve. " + evidence + " " + maximumReachPose);
            }
        }

        private void CaptureFirearmWalkingFeet(string shot)
        {
            var cameraObject = new GameObject("Test aimed walking feet camera");
            try
            {
                Camera observer = cameraObject.AddComponent<Camera>();
                observer.enabled = false;
                observer.CopyFrom(root.CameraFollow.Camera);
                observer.enabled = false;
                observer.targetTexture = null;
                Transform hero = root.Hero.transform;
                observer.transform.position = hero.position - hero.forward * 3f + hero.right * 3f + Vector3.up * 1.5f;
                observer.transform.LookAt(hero.position + Vector3.up * .85f);
                observer.fieldOfView = 45f;
                string path = Path.Combine(Directory.GetCurrentDirectory(), "Captures", SceneIds.CombatTest, shot + ".png");
                LogAssert.Expect(LogType.Log, "Area capture wrote " + path);
                AreaCaptureFixture.CaptureCurrentCamera(observer, SceneIds.CombatTest, shot);
            }
            finally
            {
                Object.DestroyImmediate(cameraObject);
            }
        }

        private IEnumerator VerifyPistolWalkingAimHandoffs(InputTestFixture input, Keyboard keyboard, Mouse mouse)
        {
            Transform left = FindAnatomicalBone(root.Hero, "foot.L");
            Transform right = FindAnatomicalBone(root.Hero, "foot.R");
            float leftGrounded = left.position.y, rightGrounded = right.position.y;
            var visual = (Player3DCharacterPresentation)root.Player.Visual;
            for (int handoff = 0; handoff < 2; handoff++)
            {
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W, Key.A));
                float lift = 0f;
                for (int frame = 0; frame < 90; frame++)
                {
                    yield return null;
                    AssertPistolMovementHasNoImpactRecovery("Ordinary walking before aim handoff");
                    lift = Mathf.Max(left.position.y - leftGrounded, right.position.y - rightGrounded);
                    if (!visual.OwnsClip(root.Hero) && lift > .065f) break;
                }
                Assert.That(visual.OwnsClip(root.Hero), Is.False, "RMB must interrupt the ordinary walking rig.");
                Assert.That(lift, Is.GreaterThan(.065f),
                    "The actual presented ankle must be above the .055 m support tolerance before RMB.");
                Assert.That(root.Player.Motor.PlanarVelocity.magnitude, Is.GreaterThan(.1f));
                input.Press(mouse.rightButton, queueEventOnly: true);
                for (int frame = 0; frame < 40; frame++)
                {
                    yield return null;
                    AssertPistolMovementHasNoImpactRecovery("Walking/turning into aimed movement");
                }
                Assert.That(root.CameraFollow.FreeAimActive && root.Player.Motor.MovementBasisActive, Is.True);
                if (handoff == 0)
                {
                    // A raised incoming ankle also needs to land when input stops;
                    // ordinary settling must not open a physical recovery episode.
                    InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                    int settleFrames = 0;
                    float settleSeconds = 0f;
                    bool settled = false;
                    while (settleSeconds < 1f)
                    {
                        yield return null;
                        settleSeconds += Time.deltaTime;
                        settleFrames++;
                        AssertPistolMovementHasNoImpactRecovery("Aim handoff ordinary foot settle");
                        if (settleFrames >= 32 && root.Player.Motor.PlanarVelocity.magnitude < .035f &&
                            !root.Hero.Footwork.TransferringFoot && root.Hero.Footwork.JournalLeftSupport &&
                            root.Hero.Footwork.JournalRightSupport)
                        {
                            settled = true;
                            break;
                        }
                    }
                    Assert.That(settled, Is.True,
                        "Both presented feet must stop and regain support within one second without an impact recovery. " +
                        root.Hero.Footwork.SupportDiagnostics);
                    InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W, Key.A));
                    for (int frame = 0; frame < 12; frame++) yield return null;
                }
                input.Release(mouse.rightButton, queueEventOnly: true);
                // Keep W+A held through lowering and the next raised-ankle entry.
                for (int frame = 0; frame < 40; frame++)
                {
                    yield return null;
                    AssertPistolMovementHasNoImpactRecovery("Lower pistol while walking/turning");
                }
                Assert.That(root.Player.Motor.MovementBasisActive, Is.False);
            }
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            for (int frame = 0; frame < 24; frame++) yield return null;
        }

        private void AssertPistolMovementHasNoImpactRecovery(string context)
        {
            CombatActor hero = root.Hero;
            Assert.That(hero.ReceivedImpactCount, Is.Zero, context + ": the passive opponent has not hit the hero.");
            Assert.That(hero.State.Phase, Is.EqualTo(MeleePhase.Ready), context);
            Assert.That(hero.IsKnockedDown || hero.IsRagdollActive || hero.IsWeaponDropped || hero.ImpactMotion.IsActive ||
                hero.ImpactMotion.WantsKnockdown || hero.Footwork.CatchStepActive || hero.Footwork.RecoveryEpisodeActive,
                Is.False, context + ": ordinary foot transfer cannot invent an impact recovery. " + DescribeImpactRecoveryGate(hero));
            Assert.That(hero.ImpactMotion.RecoverySequence, Is.Zero, context);
            Assert.That(hero.Footwork.CatchStepCount, Is.Zero, context);
        }

        [Category("CombatMigrationPending")]
        [Ignore("Migration pending: this scenario has not been adapted to current zombie and warehouse contracts.")]
        [UnityTest]
        public IEnumerator Range_PistolAimedStepUsesLiveInputAndKeepsFreeAim()
        {
            var input = new InputTestFixture();
            Keyboard keyboard = null;
            Mouse mouse = null;
            PistolCameraContinuityProbe probe = null;
            var captureOwners = new Dictionary<Behaviour, bool>();
            try
            {
                input.Setup();
                keyboard = InputSystem.AddDevice<Keyboard>();
                mouse = InputSystem.AddDevice<Mouse>();
                yield return SceneManager.LoadSceneAsync(SceneIds.MainMenu, LoadSceneMode.Single);
                Assert.That(CombatTestStartService.TryStart(CombatWeaponId.Pistol), Is.True);
                yield return AwaitSelectedCombatRange();
                PlacePair(8f);
                root.SendMessage("OnApplicationFocus", true);
                GameInput.HandleApplicationFocus(true);
                Assert.That(root.SetOpponentFocus(false), Is.True);
                root.AutomaticSimulation = true;
                for (int frame = 0; frame < 12; frame++) yield return null;

                // Free carry remains ordinary walking: Space alone does not acquire
                // the combat stance, spend breath or start a hidden step.
                int carrySequence = root.Hero.State.AttackSequence;
                float carryStamina = root.Hero.State.Stamina;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Space));
                for (int frame = 0; frame < 6; frame++) yield return null;
                Assert.That(root.Hero.State.Phase, Is.EqualTo(MeleePhase.Ready));
                Assert.That(root.Hero.State.AttackSequence, Is.EqualTo(carrySequence));
                Assert.That(root.Hero.State.Stamina, Is.EqualTo(carryStamina).Within(.001f));
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                yield return null;

                input.Press(mouse.rightButton, queueEventOnly: true);
                for (int frame = 0; frame < 40; frame++) yield return null;
                Camera camera = root.CameraFollow.Camera;
                float pitch = Mathf.DeltaAngle(0f, camera.transform.eulerAngles.x);
                input.Set(mouse.delta, new Vector2(-300f, pitch / .14f), queueEventOnly: true);
                yield return null;
                input.Set(mouse.delta, Vector2.zero, queueEventOnly: true);
                for (int frame = 0; frame < 40; frame++) yield return null;
                AssertPistolCameraShotReady("Aimed step entry");
                int shots = root.Hero.Pistol.ShotSequence;
                int rounds = root.Hero.Pistol.Rounds;
                var settings = root.Hero.State.Settings;
                var hands = root.Hero.GetComponentInChildren<NpcHandPose>();
                Transform leftUpper = FindAnatomicalBone(root.Hero, "upper_arm.L");
                Transform leftForearm = FindAnatomicalBone(root.Hero, "forearm.L");
                Transform leftHand = FindAnatomicalBone(root.Hero, "hand.L");
                Transform leftGrip = ((Player3DCharacterPresentation)root.Player.Visual).Registry.Anchors.LeftGrip;
                Transform pistolSupport = CombatPistolAssetProvider.FindAnchor(root.Hero.Weapon, "SupportGrip");
                Key[][] steps =
                {
                    new[] { Key.Space }, new[] { Key.Space, Key.W },
                    new[] { Key.Space, Key.A }, new[] { Key.Space, Key.D },
                    new[] { Key.Space, Key.S }, new[] { Key.Space, Key.W, Key.D }
                };
                Vector2[] axes = { Vector2.down, Vector2.up, Vector2.left, Vector2.right, Vector2.down, Vector2.up };
                var capturePoses = new PistolStepCapturePose[2];
                probe = root.gameObject.AddComponent<PistolCameraContinuityProbe>();
                for (int step = 0; step < steps.Length; step++)
                {
                    Vector3 start = root.Hero.transform.position;
                    Quaternion acceptedView = camera.transform.rotation;
                    Vector3 cameraForward = Vector3.ProjectOnPlane(camera.transform.forward, Vector3.up).normalized;
                    Vector3 forward = Vector3.ProjectOnPlane(root.Hero.transform.forward, Vector3.up).normalized;
                    Assert.That(Vector3.Angle(forward, cameraForward), Is.LessThan(10f),
                        "Before Space, the settled hero must face the camera aim, allowing shoulder parallax.");
                    Vector3 right = Vector3.Cross(Vector3.up, forward);
                    Vector3 expectedDirection = forward * axes[step].y + right * axes[step].x;
                    float stamina = root.Hero.State.Stamina;
                    int sequence = root.Hero.State.AttackSequence;
                    var legs = new WalkingLegProbe(root.Hero);
                    int samples = 0;
                    float viewDrift = 0f, aimError = 0f, supportError = 0f, visualAimDeviation = 0f;
                    bool keptAim = true, aligned = true;
                    string rejectedFrame = null;
                    // The graph restores its authored pose during Update; only
                    // the completed LateUpdate pose includes the firearm IK.
                    probe.Sample = () =>
                    {
                        if (root.Hero.State.Phase != MeleePhase.Step) return;
                        samples++;
                        legs.Sample();
                        float frameViewDrift = Quaternion.Angle(acceptedView, camera.transform.rotation);
                        float frameAimError = root.Hero.PistolAimErrorDegrees;
                        float frameSupportError = root.Hero.PistolSupportError;
                        float frameVisualDeviation = Mathf.Abs(root.Hero.PistolVisualAimProgress - 1f);
                        bool frameKeptAim = root.CameraFollow.FreeAimActive && root.Hero.Pistol.AimRequested;
                        bool frameAligned = root.Hero.PistolAimAligned;
                        viewDrift = Mathf.Max(viewDrift, frameViewDrift);
                        aimError = Mathf.Max(aimError, frameAimError);
                        supportError = Mathf.Max(supportError, frameSupportError);
                        visualAimDeviation = Mathf.Max(visualAimDeviation, frameVisualDeviation);
                        keptAim &= frameKeptAim;
                        aligned &= frameAligned;
                        if (rejectedFrame == null && (!frameKeptAim || !frameAligned || frameViewDrift >= .03f ||
                            frameAimError > CombatActor.MaximumPistolAimErrorDegrees || frameSupportError >= .02f ||
                            frameVisualDeviation > .001f))
                        {
                            Pose socket = hands.GetSocketPose(true, pistolSupport.position, pistolSupport.up, pistolSupport.forward);
                            Vector3 gripOffset = Quaternion.Inverse(leftHand.rotation) * (leftGrip.position - leftHand.position);
                            Vector3 wrist = socket.position - socket.rotation * gripOffset;
                            Vector3 offset = wrist - leftUpper.position;
                            float chainLength = Vector3.Distance(leftUpper.position, leftForearm.position) +
                                Vector3.Distance(leftForearm.position, leftHand.position);
                            float horizontal = Vector3.ProjectOnPlane(offset, root.Hero.transform.up).magnitude;
                            float vertical = Vector3.Dot(offset, root.Hero.transform.up);
                            rejectedFrame = $"Step={step}, frame={Time.frameCount}, sample={samples}, error={frameAimError}, " +
                                $"support={frameSupportError}, target={root.Hero.PistolAimPoint}, " +
                                $"muzzle={root.Hero.PistolMuzzle.position}, forward={root.Hero.PistolMuzzle.forward}, " +
                                $"view={camera.transform.eulerAngles}, drift={frameViewDrift}, " +
                                $"visualAim={root.Hero.PistolVisualAimProgress}, keptAim={frameKeptAim}, aligned={frameAligned}, " +
                                $"leftWrist={wrist.ToString("F6")}, leftShoulder={leftUpper.position.ToString("F6")}, " +
                                $"leftDistance={offset.magnitude:F6}, leftChainLength={chainLength:F6}, " +
                                $"leftReach98={chainLength * .98f:F6}, leftReach999={chainLength * .999f:F6}, " +
                                $"leftHorizontal={horizontal:F6}, leftVertical={vertical:F6}. ";
                        }
                        if (samples == 10 && (step == 0 || step == 2))
                            capturePoses[step == 0 ? 0 : 1] = new PistolStepCapturePose(root.Hero);
                    };
                    InputSystem.QueueStateEvent(keyboard, new KeyboardState(steps[step]));
                    yield return null;
                    Assert.That(root.Hero.State.Phase, Is.EqualTo(MeleePhase.Step), "A fresh aimed Space must start one step.");
                    Assert.That(root.Hero.State.AttackSequence, Is.EqualTo(sequence + 1));
                    Assert.That(root.Hero.State.Stamina, Is.EqualTo(stamina - settings.StepCost).Within(.001f));
                    Assert.That(root.Hero.Body.enabled, Is.True, "A pistol step uses the same capsule as the crowbar step.");
                    Assert.That(Vector3.Angle(root.Hero.StepDirection, expectedDirection), Is.LessThan(.05f),
                        "Space/W/S/A/D and the diagonal tie must use the settled hero's aim heading.");
                    // Retain Space, release only the directional key: the committed
                    // metre must belong to the step rather than ordinary WASD travel.
                    InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Space));
                    int frames = 1;
                    float acceptedYaw = camera.transform.eulerAngles.y, acceptedPitch = camera.transform.eulerAngles.x;
                    while (root.Hero.State.Phase == MeleePhase.Step && frames < 60)
                    {
                        if (step == steps.Length - 1 && frames == 6)
                            input.Set(mouse.delta, new Vector2(80f, -10f), queueEventOnly: true);
                        yield return null;
                        frames++;
                        if (step == steps.Length - 1 && frames == 7)
                        {
                            input.Set(mouse.delta, Vector2.zero, queueEventOnly: true);
                            Assert.That(Mathf.DeltaAngle(acceptedYaw, camera.transform.eulerAngles.y),
                                Is.EqualTo(12.8f).Within(.1f), "Mouse yaw must remain live during committed step travel.");
                            Assert.That(Mathf.DeltaAngle(acceptedPitch, camera.transform.eulerAngles.x),
                                Is.EqualTo(1.4f).Within(.1f), "Mouse pitch must remain live during committed step travel.");
                            acceptedView = camera.transform.rotation;
                        }
                        Assert.That(root.Hero.IsKnockedDown || root.Hero.IsRagdollActive || root.Hero.IsWeaponDropped ||
                            root.Hero.ImpactMotion.IsActive, Is.False, "An unhit aimed step cannot invent a fall or lose the pistol.");
                        Assert.That(root.Hero.State.IsAttacking || root.Hero.State.IsCharging || root.Hero.State.HasBufferedAttack,
                            Is.False, "Space cannot start or buffer a melee attack with the pistol.");
                        Assert.That(root.Hero.Pistol.ShotSequence, Is.EqualTo(shots));
                        Assert.That(root.Hero.Pistol.Rounds, Is.EqualTo(rounds));
                        Assert.That(root.Hero.ReceivedImpactCount, Is.Zero);
                        Assert.That(Vector3.Angle(root.Hero.StepDirection, expectedDirection), Is.LessThan(.05f),
                            "Mouse look cannot redirect already committed step travel.");
                    }
                    probe.Sample = null;
                    string context = rejectedFrame ?? $"Step={step}. ";
                    Assert.That(samples, Is.GreaterThanOrEqualTo(20), context + "Sample the whole completed step.");
                    Assert.That(viewDrift, Is.LessThan(.03f), context +
                        "A step keeps camera yaw/pitch unless the player supplies mouse look.");
                    Assert.That(keptAim, Is.True, context + "Held RMB keeps free aim through every completed step frame.");
                    Assert.That(visualAimDeviation, Is.LessThanOrEqualTo(.001f), context +
                        "Stepping cannot lower and raise the pistol again.");
                    Assert.That(aligned, Is.True, context + "The completed pistol pose must follow the live camera during stepping.");
                    Assert.That(aimError, Is.LessThanOrEqualTo(CombatActor.MaximumPistolAimErrorDegrees), context);
                    Assert.That(supportError, Is.LessThan(.02f), context + "The left palm must keep supporting the pistol.");
                    Assert.That(root.Hero.State.Phase, Is.EqualTo(MeleePhase.Ready));
                    Assert.That(root.Hero.State.StepElapsed, Is.EqualTo(settings.StepDurationSeconds).Within(.001f));
                    Assert.That(frames / 60f, Is.EqualTo(settings.StepDurationSeconds).Within(2f / 60f),
                        "The live pistol step must use the existing crowbar step clock.");
                    Vector3 travel = root.Hero.transform.position - start;
                    Assert.That(Vector3.Dot(travel, expectedDirection), Is.EqualTo(settings.StepDistance).Within(.045f));
                    Assert.That(Vector3.ProjectOnPlane(travel, expectedDirection).magnitude, Is.LessThan(.045f));
                    Assert.That(root.Hero.StepTravelBlocked, Is.False, "This route stays in the open western sector.");
                    legs.AssertMoving(2f, "The pistol step must move both legs on the production rig.");
                    for (int frame = 0; frame < 18; frame++) yield return null;
                    Assert.That(root.Hero.State.Phase, Is.EqualTo(MeleePhase.Ready), "Holding Space cannot repeat the step.");
                    Assert.That(root.Hero.State.AttackSequence, Is.EqualTo(sequence + 1));
                    Assert.That(root.Hero.State.Stamina, Is.GreaterThanOrEqualTo(stamina - settings.StepCost - .001f));
                    InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                    yield return null;
                }
                AssertPistolCameraShotReady("Aimed step exit");
                Assert.That(root.Projectiles.SpawnCount, Is.Zero);
                input.Release(mouse.rightButton, queueEventOnly: true);
                yield return null;
                LogAssert.NoUnexpectedReceived();

                // All live input/clock/contact checks have finished. Replay only
                // their recorded render poses, allowing a real skinning frame.
                root.AutomaticSimulation = false;
                foreach (Behaviour owner in new Behaviour[]
                    { root.Player.Motor, (Player3DCharacterPresentation)root.Player.Visual, root.CameraFollow })
                {
                    captureOwners.Add(owner, owner.enabled);
                    owner.enabled = false;
                }
                using (GameTimeScaleRuntime.AcquirePause())
                {
                    for (int pose = 0; pose < capturePoses.Length; pose++)
                    {
                        capturePoses[pose].Restore();
                        Physics.SyncTransforms();
                        yield return null;
                        CaptureInertiaFrame(root.Hero, pose == 0 ? "pistol-aim-step-back" : "pistol-aim-step-left", 10);
                    }
                }
            }
            finally
            {
                if (root != null) root.AutomaticSimulation = false;
                if (probe != null) Object.DestroyImmediate(probe);
                foreach (var owner in captureOwners)
                    if (owner.Key != null) owner.Key.enabled = owner.Value;
                if (mouse != null && mouse.added) InputSystem.RemoveDevice(mouse);
                if (keyboard != null && keyboard.added) InputSystem.RemoveDevice(keyboard);
                GameInput.HandleApplicationFocus(true);
                input.TearDown();
            }
        }

        private sealed class PistolStepCapturePose
        {
            private readonly Transform actorRoot;
            private readonly Pose rootPose;
            private readonly Transform[] transforms;
            private readonly Vector3[] positions, scales;
            private readonly Quaternion[] rotations;
            private readonly SkinnedMeshRenderer[] skins;
            private readonly float[][] shapeWeights;
            private readonly Rigidbody weaponBody;

            public PistolStepCapturePose(CombatActor actor)
            {
                actorRoot = actor.transform;
                rootPose = new Pose(actorRoot.position, actorRoot.rotation);
                transforms = actor.DamageRigRoot.GetComponentsInChildren<Transform>(true);
                positions = new Vector3[transforms.Length];
                rotations = new Quaternion[transforms.Length];
                scales = new Vector3[transforms.Length];
                for (int i = 0; i < transforms.Length; i++)
                {
                    positions[i] = transforms[i].localPosition;
                    rotations[i] = transforms[i].localRotation;
                    scales[i] = transforms[i].localScale;
                }
                skins = actor.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                shapeWeights = new float[skins.Length][];
                for (int i = 0; i < skins.Length; i++)
                {
                    shapeWeights[i] = new float[skins[i].sharedMesh.blendShapeCount];
                    for (int shape = 0; shape < shapeWeights[i].Length; shape++)
                        shapeWeights[i][shape] = skins[i].GetBlendShapeWeight(shape);
                }
                weaponBody = actor.Weapon.GetComponent<Rigidbody>();
            }

            public void Restore()
            {
                actorRoot.SetPositionAndRotation(rootPose.position, rootPose.rotation);
                for (int i = 0; i < transforms.Length; i++)
                {
                    transforms[i].SetLocalPositionAndRotation(positions[i], rotations[i]);
                    transforms[i].localScale = scales[i];
                }
                for (int i = 0; i < skins.Length; i++)
                    for (int shape = 0; shape < shapeWeights[i].Length; shape++)
                        skins[i].SetBlendShapeWeight(shape, shapeWeights[i][shape]);
                weaponBody.position = weaponBody.transform.position;
                weaponBody.rotation = weaponBody.transform.rotation;
            }
        }

        [Category("CombatMigrationPending")]
        [Ignore("Migration pending: this scenario has not been adapted to current zombie and warehouse contracts.")]
        [UnityTest]
        public IEnumerator Range_PistolWinningAndCorpseShotsKeepTheLiveFreeAimCamera()
        {
            var input = new InputTestFixture();
            Keyboard keyboard = null;
            Mouse mouse = null;
            PistolCameraContinuityProbe probe = null;
            try
            {
                input.Setup();
                keyboard = InputSystem.AddDevice<Keyboard>();
                mouse = InputSystem.AddDevice<Mouse>();
                yield return SceneManager.LoadSceneAsync(SceneIds.MainMenu, LoadSceneMode.Single);
                Assert.That(CombatTestStartService.TryStart(CombatWeaponId.Pistol), Is.True);
                yield return AwaitSelectedCombatRange();
                PlacePair(6f);
                root.SendMessage("OnApplicationFocus", true);
                Assert.That(root.SetOpponentFocus(false), Is.True);
                root.AutomaticSimulation = true;
                input.Press(mouse.rightButton, queueEventOnly: true);
                yield return null;

                Collider head = FindPistolCameraTarget(Player3DAnatomicalPart.Head);
                yield return AimPistolCameraAt(input, mouse, head);
                AssertPistolCameraShotReady("Standing head");
                Assert.That(root.CameraFollow.FreeAimActive, Is.True);

                var frames = new List<PistolCameraFrame>();
                probe = root.gameObject.AddComponent<PistolCameraContinuityProbe>();
                probe.Sample = () => frames.Add(ReadPistolCameraFrame());
                yield return null;
                yield return CaptureFocusGameView("pistol-camera-winning-aim");
                yield return FirePistolAndCheckContinuousCamera(input, mouse, frames, "Winning head shot");
                Assert.That(root.RoundFinished && root.Opponent.State.IsDefeated, Is.True);
                Assert.That(root.Opponent.LastImpact.Location.Region, Is.EqualTo(MeleeBodyRegion.Head));
                yield return CaptureFocusGameView("pistol-camera-winning-contact");

                // Keep RMB held throughout the finished-round freeze and the
                // body's settling. No manual Tick or camera Snap hides a frame.
                for (int step = 0; step < 250 && !root.Opponent.Ragdoll.IsSettled; step++)
                    yield return new WaitForFixedUpdate();
                Assert.That(root.Opponent.Ragdoll.IsSettled, Is.True);
                // Input System is configured for dynamic updates, so queue
                // mouse events from that phase after the fixed-step wait.
                yield return null;
                Collider torso = FindPistolCameraTarget(Player3DAnatomicalPart.Torso);
                Vector3 corpsePoint = torso.transform.TransformPoint(((BoxCollider)torso).center);
                // The regression is the camera lease during the real corpse
                // contact/freeze. Inject a physical bullet above the settled
                // torso, avoiding unrelated downward arm-aim reach limits.
                yield return FirePistolAndCheckContinuousCamera(input, mouse, frames, "Corpse shot", corpsePoint);
                Assert.That(root.RoundFinished && root.Opponent.State.IsDefeated, Is.True);
                Assert.That(root.Opponent.State.Health, Is.Zero);
                Assert.That(root.Opponent.LastImpact.HealthBefore, Is.Zero);
                yield return CaptureFocusGameView("pistol-camera-corpse-contact");
            }
            finally
            {
                if (root != null) root.AutomaticSimulation = false;
                if (probe != null) Object.DestroyImmediate(probe);
                if (mouse != null && mouse.added) InputSystem.RemoveDevice(mouse);
                if (keyboard != null && keyboard.added) InputSystem.RemoveDevice(keyboard);
                input.TearDown();
            }
        }

        private Collider FindPistolCameraTarget(Player3DAnatomicalPart part)
        {
            foreach (var shape in root.Opponent.Ragdoll.PhysicsController.AnatomicalColliders)
                if (shape.Value == part) return shape.Key;
            Assert.Fail("The camera regression requires the live opponent's " + part + " collider.");
            return null;
        }

        private IEnumerator AimPistolCameraAt(InputTestFixture input, Mouse mouse, Collider target)
        {
            Camera camera = root.CameraFollow.Camera;
            // The shoulder moves around the root as yaw changes, so converge
            // using actual input and the next completed camera pose each time.
            for (int frame = 0; frame < 12; frame++)
            {
                Vector3 localCenter = target is CapsuleCollider capsule ? capsule.center :
                    target is BoxCollider box ? box.center : ((SphereCollider)target).center;
                Vector3 centre = target.transform.TransformPoint(localCenter);
                Vector3 angles = Quaternion.LookRotation(centre - camera.transform.position, Vector3.up).eulerAngles;
                float yaw = Mathf.DeltaAngle(camera.transform.eulerAngles.y, angles.y);
                float pitch = Mathf.DeltaAngle(0f, camera.transform.eulerAngles.x);
                float desiredPitch = Mathf.DeltaAngle(0f, angles.x);
                input.Set(mouse.delta, new Vector2(yaw / .16f, (pitch - desiredPitch) / .14f), queueEventOnly: true);
                yield return null;
            }
            input.Set(mouse.delta, Vector2.zero, queueEventOnly: true);
            for (int frame = 0; frame < 40; frame++) yield return null;
        }

        private void AssertPistolCameraShotReady(string context)
        {
            Assert.That(root.Hero.Firearm.CanFire && root.Hero.PistolAimAligned, Is.True,
                $"{context}: canFire={root.Hero.Firearm.CanFire}, aim={root.Hero.Firearm.AimRequested}, " +
                $"raise={root.Hero.Firearm.AimProgress:F3}, error={root.Hero.PistolAimErrorDegrees:F3}, " +
                $"target={root.Hero.PistolAimPoint:F3}, view={root.CameraFollow.Camera.transform.eulerAngles:F3}.");
        }

        private IEnumerator FirePistolAndCheckContinuousCamera(InputTestFixture input, Mouse mouse,
            List<PistolCameraFrame> frames, string context, Vector3? corpsePoint = null)
        {
            Assert.That(frames, Is.Not.Empty);
            PistolCameraFrame before = frames[frames.Count - 1];
            int start = frames.Count, impacts = root.Opponent.ReceivedImpactCount, spawns = root.Projectiles.SpawnCount;
            float frozenBefore = root.HitStopSecondsConsumed;
            if (corpsePoint.HasValue)
                Assert.That(root.Projectiles.TrySpawn(root.Hero, corpsePoint.Value + Vector3.up * .8f,
                    Vector3.down * CombatProjectilePool.MuzzleSpeed, root.Hero.Pistol.ShotSequence + 1), Is.True);
            else
            {
                input.Press(mouse.leftButton, queueEventOnly: true);
                yield return null;
                input.Release(mouse.leftButton, queueEventOnly: true);
            }
            for (int frame = 0; frame < 90 && root.Opponent.ReceivedImpactCount == impacts; frame++)
                yield return null;
            Assert.That(root.Projectiles.SpawnCount, Is.EqualTo(spawns + 1), context + " must use one physical bullet.");
            Assert.That(root.Opponent.ReceivedImpactCount, Is.EqualTo(impacts + 1), context + " must physically hit the opponent.");
            for (int frame = 0; frame < 60; frame++) yield return null;
            Assert.That(root.HitStopSecondsConsumed, Is.GreaterThan(frozenBefore), context + " must traverse the real hitstop.");
            for (int index = start; index < frames.Count; index++)
            {
                PistolCameraFrame current = frames[index];
                string at = context + ", completed frame " + current.Frame;
                Assert.That(current.Camera, Is.SameAs(before.Camera), at);
                Assert.That(current.FollowEnabled && current.FreeAim && current.AimRequested, Is.True,
                    at + ": held RMB must retain the same live camera and aim through contact/freeze.");
                Assert.That(current.AimProgress, Is.EqualTo(1f).Within(.0001f), at + ": the pistol must not restart its raise.");
                Assert.That(Vector3.Distance(current.HeroPosition, before.HeroPosition), Is.LessThan(.001f), at);
                Assert.That(Vector3.Distance(current.Position, before.Position), Is.LessThan(.003f), at + ": no shoulder recenter.");
                Assert.That(Quaternion.Angle(current.Rotation, before.Rotation), Is.LessThan(.02f), at + ": no view kick.");
                Assert.That(current.FieldOfView, Is.EqualTo(before.FieldOfView).Within(.001f), at);
            }
        }

        private PistolCameraFrame ReadPistolCameraFrame()
        {
            Camera camera = root.CameraFollow.Camera;
            return new PistolCameraFrame
            {
                Frame = Time.frameCount, Camera = camera, Position = camera.transform.position,
                Rotation = camera.transform.rotation, FieldOfView = camera.fieldOfView,
                HeroPosition = root.Hero.transform.position, FollowEnabled = root.CameraFollow.enabled,
                FreeAim = root.CameraFollow.FreeAimActive, AimRequested = root.Hero.Firearm.AimRequested,
                AimProgress = root.Hero.Firearm.AimProgress
            };
        }

        private struct PistolCameraFrame
        {
            public int Frame;
            public Camera Camera;
            public Vector3 Position, HeroPosition;
            public Quaternion Rotation;
            public float FieldOfView, AimProgress;
            public bool FollowEnabled, FreeAim, AimRequested;
        }

        [Category("CombatMigrationPending")]
        [Ignore("Migration pending: this scenario has not been adapted to current zombie and warehouse contracts.")]
        [UnityTest]
        public IEnumerator Range_PistolSurfaceImpactsStayOnTheHitObjectUntilReset()
        {
            var input = new InputTestFixture();
            Keyboard keyboard = null;
            Mouse mouse = null;
            try
            {
                input.Setup();
                keyboard = InputSystem.AddDevice<Keyboard>();
                mouse = InputSystem.AddDevice<Mouse>();
                yield return SceneManager.LoadSceneAsync(SceneIds.MainMenu, LoadSceneMode.Single);
                Assert.That(CombatTestStartService.TryStart(CombatWeaponId.Pistol), Is.True);
                yield return AwaitSelectedCombatRange();
                yield return VerifyPistolSurfaceImpacts();
                LogAssert.NoUnexpectedReceived();
            }
            finally
            {
                if (root != null) root.AutomaticSimulation = false;
                if (keyboard != null && keyboard.added) InputSystem.RemoveDevice(keyboard);
                if (mouse != null && mouse.added) InputSystem.RemoveDevice(mouse);
                input.TearDown();
            }
        }

        [Category("CombatMigrationPending")]
        [Ignore("Migration pending: this scenario has not been adapted to current zombie and warehouse contracts.")]
        [UnityTest]
        public IEnumerator Range_PistolSelectionProjectileFlightReloadAndResetUseTheLiveDuel()
        {
            pistolGeometryIssues.Clear();
            var input = new InputTestFixture();
            Keyboard keyboard = null;
            Mouse mouse = null;
            try
            {
                input.Setup();
                keyboard = InputSystem.AddDevice<Keyboard>();
                mouse = InputSystem.AddDevice<Mouse>();
                yield return SceneManager.LoadSceneAsync(SceneIds.MainMenu, LoadSceneMode.Single);
                var menu = Object.FindAnyObjectByType<StartMenuRoot>();
                Assert.That(menu, Is.Not.Null);
                Assert.That(menu.OpenDebugMenu(), Is.True);
                Assert.That(menu.SelectOption(StartMenuOption.CombatTest), Is.True);
                Assert.That(menu.ConfirmSelection(), Is.True);
                Assert.That(menu.IsChoosingCombatWeapon, Is.True);
                Assert.That(menu.SelectCombatOption(CombatPreparationOption.Pistol), Is.True);
                Assert.That(menu.ConfirmSelection(), Is.True);
                Assert.That(menu.SelectedCombatWeapon, Is.EqualTo(CombatWeaponId.Pistol));
                Assert.That(menu.SelectedCombatLoadout,
                    Is.EqualTo(new CombatLoadoutSelection(CombatWeaponId.Crowbar, CombatWeaponId.Pistol)));
                Assert.That(menu.SelectCombatOption(CombatPreparationOption.Start), Is.True);
                Assert.That(menu.ConfirmSelection(), Is.True);
                yield return AwaitSelectedCombatRange();
                Assert.That(root.HeroWeapon, Is.EqualTo(CombatWeaponId.Pistol));
                Assert.That(root.Hero.IsPistol, Is.True);
                Assert.That(root.Opponent.IsPistol, Is.False, "The opponent retains its original crowbar.");
                Assert.That(root.Hero.Weapon.name, Does.Contain("Pistol"));
                AssertPistolMechanicalAudioClips();

                // Interactive play enables the journal by default; batch mode
                // must opt in to exercise the same late-frame snapshot path.
                string journalFolder = Path.Combine(Directory.GetCurrentDirectory(), "TestResults", "Test pistol duel diagnostics");
                root.SetDuelLogging(true, journalFolder);
                DuelJournal journal = root.JournalForDiagnostics;
                Assert.That(journal.Enabled, Is.True);
                root.CaptureJournalFrame();

                PlacePair(6f);
                root.Hero.SetPistolAim(true);
                Assert.That(root.Hero.RequestPistolShot(), Is.True, "A fresh trigger is resolved on the next completed simulation pose.");
                root.Tick(CombatTestRoot.SimulationStep);
                Assert.That(root.Hero.Pistol.Rounds, Is.EqualTo(8), "An early raise request cannot spend a round.");
                Assert.That(root.Projectiles.SpawnCount, Is.Zero);
                Assert.That(root.Casings.EjectionCount + root.Casings.PendingCount, Is.Zero,
                    "A rejected raise trigger cannot queue a spent case.");
                root.Tick(root.Hero.Pistol.Settings.RaiseSeconds);
                Assert.That(root.Hero.Pistol.CanFire, Is.True);
                Assert.That(root.Projectiles.SpawnCount, Is.Zero, "Finishing the raise cannot replay its rejected trigger.");
                Assert.That(root.Hero.State.IsBlocking, Is.False, "Pistol aim never becomes the crowbar guard.");
                Vector3 chest = root.Opponent.Ragdoll.PhysicsController.ChestBody.position;
                Vector3 muzzle = root.Hero.PistolMuzzle.position;
                Vector3 muzzleForward = root.Hero.PistolMuzzle.forward;
                AssertPistolAimAligned("The raised gun's actual muzzle must face the opponent's chest");
                Assert.That(root.Hero.PistolSupportError, Is.LessThan(.02f));
                yield return CapturePistolNearViews("aim");
                yield return CaptureFocusGameView("pistol-01-aim");
                root.CameraFollow.Snap();
                Pose aimedCamera = new Pose(root.CameraFollow.Camera.transform.position, root.CameraFollow.Camera.transform.rotation);
                Vector3 stationaryHero = root.Hero.transform.position;
                Vector3 stationaryOpponent = root.Opponent.transform.position;

                float health = root.Opponent.State.Health;
                Assert.That(root.Hero.RequestPistolShot(), Is.True);
                Assert.That(root.Projectiles.SpawnCount, Is.Zero, "Input queues a trigger; the final simulation pose owns its origin.");
                Assert.That(root.Hero.Pistol.Rounds, Is.EqualTo(8));
                root.Tick(CombatTestRoot.SimulationStep);
                Assert.That(root.Hero.Pistol.Rounds, Is.EqualTo(7));
                Assert.That(root.Projectiles.SpawnCount, Is.EqualTo(1));
                Assert.That(root.Projectiles.ActiveCount, Is.EqualTo(1));
                Assert.That(root.Casings.EjectionCount, Is.Zero, "The accepted shot must precede its physical ejection beat.");
                Assert.That(root.Casings.PendingCount, Is.EqualTo(1));
                Assert.That(root.Opponent.State.Health, Is.EqualTo(health), "A new projectile cannot hit its distant target on the spawn substep.");
                yield return null;
                AssertStablePistolCamera(aimedCamera, "Firing from a stationary target-locked pose cannot kick the camera");
                float pausedSlide = root.Hero.PistolSlideBack;
                Assert.That(root.PauseMenu.Open(), Is.True);
                root.Tick(.8f);
                yield return null;
                Assert.That(root.Casings.PendingCount, Is.EqualTo(1), "Pause freezes the accepted case before its ejection beat.");
                Assert.That(root.Casings.EjectionCount, Is.Zero);
                Assert.That(root.Casings.EjectionSoundCount + root.Casings.ContactSoundCount, Is.Zero,
                    "A paused pending case cannot schedule ejection or floor-contact audio.");
                Assert.That(root.Hero.PistolSlideBack, Is.EqualTo(pausedSlide));
                Assert.That(root.PauseMenu.Cancel(), Is.True);
                yield return WaitFor(() => GameInput.CanRead(GameInputContext.Gameplay), "Pause did not release the accepted shot.");
                Vector3 origin = root.Projectiles.LastPosition;
                root.Tick(CombatTestRoot.SimulationStep);
                Assert.That(Vector3.Distance(origin, root.Projectiles.LastPosition), Is.InRange(1f, 3f),
                    "The next substep advances the actual bullet at its finite prototype speed.");
                Assert.That(root.Opponent.State.Health, Is.EqualTo(health));
                Assert.That(root.Projectiles.VisibleTrailCount, Is.EqualTo(1));
                yield return CaptureFocusGameView("pistol-02-fired");
                for (int tick = 0; tick < 8 && root.Projectiles.ActiveCount > 0; tick++)
                    root.Tick(CombatTestRoot.SimulationStep);
                Assert.That(root.Projectiles.ActiveCount, Is.Zero);
                Assert.That(root.Projectiles.ImpactCount, Is.EqualTo(1));
                Assert.That(root.Opponent.ReceivedImpactCount, Is.EqualTo(1),
                    $"origin={origin:F4}, forward={muzzleForward:F4}, chest={chest:F4}, " +
                    $"lastPosition={root.Projectiles.LastPosition:F4}, worldOrBodyImpact={root.Projectiles.LastImpactPoint:F4}");
                Assert.That(root.Opponent.State.Health, Is.LessThan(health));
                Assert.That(root.Opponent.LastImpact.Kind, Is.EqualTo(CombatImpactKind.Projectile));
                Assert.That(Vector3.Distance(root.Hero.transform.position, stationaryHero), Is.LessThan(.001f));
                Assert.That(Vector3.Distance(root.Opponent.transform.position, stationaryOpponent), Is.LessThan(.001f));
                yield return null;
                AssertStablePistolCamera(aimedCamera, "An outgoing body contact cannot shake or reframe the stationary shooter's camera");
                Assert.That(root.Opponent.LastImpact.Impulse.magnitude, Is.GreaterThanOrEqualTo(18f));
                Assert.That(root.BloodEffects.ProjectileWoundCountFor(root.Opponent), Is.EqualTo(1),
                    "The actual body contact leaves a persistent hole on the original skin.");
                Assert.That(root.Projectiles.SurfaceEffects.EmissionCount, Is.Zero,
                    "An anatomical contact must retain its blood response without adding a world-surface effect.");
                Assert.That(root.Projectiles.SurfaceEffects.HoleCount, Is.Zero);
                Assert.That(root.Projectiles.VisibleTrailCount, Is.GreaterThan(0),
                    "The swept flight must remain visible after the tiny physical bullet is retired.");
                yield return CaptureFocusGameView("pistol-impact-contact");
                root.Tick(.12f);
                yield return CaptureFocusGameView("pistol-impact-reaction");
                root.Tick(.5f);
                Assert.That(root.Projectiles.SpawnCount, Is.EqualTo(1), "Advancing the duel cannot repeat a trigger request.");
                Assert.That(root.Casings.EjectionCount, Is.EqualTo(1), "Only the accepted shot ejects one actual case.");
                Assert.That(root.Casings.EjectionSoundCount, Is.EqualTo(1));
                Assert.That(root.Casings.PendingCount, Is.Zero);
                Assert.That(root.Casings.ActiveCount, Is.EqualTo(1));
                Assert.That(root.Casings.LastEjectionVelocity.sqrMagnitude, Is.GreaterThan(.1f));
                yield return CaptureFocusGameView("pistol-03-impact");
                root.Tick(2f);
                Assert.That(root.Casings.ContactSoundCount, Is.GreaterThan(0),
                    "A real spent case schedules a metallic contact sound when it reaches the floor.");
                int oldBleedTail = root.BloodEffects.BleedingDropCountFor(root.Opponent);
                root.Tick(.3f);
                Assert.That(root.BloodEffects.ProjectileWoundCountFor(root.Opponent), Is.EqualTo(1));
                Assert.That(root.BloodEffects.BleedingDropCountFor(root.Opponent), Is.GreaterThan(oldBleedTail),
                    "A living bullet wound keeps bleeding after the former finite impact tail.");
                yield return CapturePistolWoundNearView(root.Opponent, "pistol-npc-torso-wound-persistent");

                yield return VerifyPistolSurfaceImpacts();

                PlacePair(6f);
                Vector3 ballisticOrigin = new Vector3(-2f, 2f, -2f);
                Assert.That(root.Projectiles.TrySpawn(root.Hero, ballisticOrigin,
                    Vector3.right * CombatProjectilePool.MuzzleSpeed, root.Hero.Pistol.ShotSequence), Is.True);
                float flightSeconds = CombatTestRoot.SimulationStep * 3f;
                root.Tick(flightSeconds);
                Assert.That(root.Projectiles.ActiveCount, Is.EqualTo(1));
                Assert.That(root.Projectiles.LastPosition.y,
                    Is.EqualTo(ballisticOrigin.y - .5f * CombatProjectilePool.Gravity * flightSeconds * flightSeconds).Within(.0001f),
                    "The physical projectile accumulates gravity during its elapsed flight.");

                // The real keyboard route must make R reload, keeping the existing
                // reset button/API independent from the newly assigned key.
                root.ResetRound();
                PlacePairWithReloadReserve(6f);
                root.Hero.SetPistolAim(true);
                root.Tick(.25f);
                Assert.That(root.Hero.RequestPistolShot(), Is.True);
                root.Tick(CombatTestRoot.SimulationStep);
                input.Press(keyboard.rKey, queueEventOnly: true);
                root.AutomaticSimulation = true;
                yield return null;
                root.AutomaticSimulation = false;
                input.Release(keyboard.rKey, queueEventOnly: true);
                InputSystem.Update();
                Assert.That(root.Hero.Pistol.IsReloading, Is.True, "R starts the magazine action instead of resetting the duel.");
                Assert.That(root.Hero.Pistol.Rounds, Is.EqualTo(7));
                AdvancePistolReloadTo(.27f);
                AssertPistolReloadAudio(1, RetroSfxId.PistolMagazineLatch);
                AdvancePistolReloadTo(.55f);
                AssertPistolReloadAudio(2, RetroSfxId.PistolMagazineRemove);
                float reloadProgress = root.Hero.Pistol.ReloadProgress;
                Assert.That(reloadProgress, Is.GreaterThan(0f));
                AssertPistolMagazineContact("The removed magazine is visible in the original left hand");
                Assert.That(root.Hero.PistolMagazineSeated, Is.False);
                Transform removedMagazine = root.Hero.PistolMagazineTransform;
                Vector3 pausedCase = root.Casings.LastPosition;
                int pausedCaseContacts = root.Casings.ContactSoundCount;
                yield return CapturePistolNearViews("reload");
                yield return CaptureFocusGameView("pistol-04-reload");
                Assert.That(root.PauseMenu.Open(), Is.True);
                root.Tick(.8f);
                yield return null;
                Assert.That(root.Hero.Pistol.ReloadProgress, Is.EqualTo(reloadProgress));
                Assert.That(root.Hero.Pistol.Rounds, Is.EqualTo(7));
                AssertPistolReloadAudio(2, RetroSfxId.PistolMagazineRemove);
                Assert.That(root.Casings.ContactSoundCount, Is.EqualTo(pausedCaseContacts));
                Assert.That(root.Hero.PistolMagazineTransform, Is.SameAs(removedMagazine));
                AssertPistolMagazineContact("Pause retains the visible magazine handoff");
                Assert.That(root.Casings.LastPosition, Is.EqualTo(pausedCase), "Pause freezes the already ejected case too.");
                Assert.That(root.PauseMenu.Cancel(), Is.True);
                yield return WaitFor(() => GameInput.CanRead(GameInputContext.Gameplay), "Pause did not release pistol gameplay.");
                Assert.That(root.SetOpponentFocus(false), Is.True);
                Assert.That(root.Hero.Pistol.IsReloading, Is.True, "Reloading remains available outside combat focus.");
                Assert.That(root.Hero.Pistol.Rounds, Is.EqualTo(7));
                int reloadSpawns = root.Projectiles.SpawnCount;
                Assert.That(root.Hero.RequestPistolShot(), Is.True);
                root.Tick(CombatTestRoot.SimulationStep);
                Assert.That(root.Projectiles.SpawnCount, Is.EqualTo(reloadSpawns));
                Assert.That(root.Hero.Pistol.Rounds, Is.EqualTo(7));
                AdvancePistolReloadTo(.76f);
                AssertPistolReloadAudio(3, RetroSfxId.PistolMagazineStow);
                Assert.That(root.Hero.PistolMagazineInHand, Is.False, "The stowed old magazine cannot remain floating in the left palm.");
                Assert.That(removedMagazine.gameObject.activeInHierarchy, Is.False);
                AdvancePistolReloadTo(.95f);
                AssertPistolReloadAudio(4, RetroSfxId.PistolMagazineDraw);
                AssertPistolMagazineContact("A replacement magazine is actually carried by the left hand");
                AdvancePistolReloadTo(1.2f);
                AssertPistolReloadAudio(5, RetroSfxId.PistolMagazineInsert);
                AdvancePistolReloadTo(1.31f);
                AssertPistolReloadAudio(6, RetroSfxId.PistolMagazineSeat);
                Assert.That(root.Hero.PistolMagazineSeated, Is.True);
                Assert.That(root.Hero.PistolMagazineInHand, Is.False);
                Assert.That(root.Hero.Pistol.Rounds, Is.EqualTo(7), "Seating the visible magazine cannot commit ammunition early.");
                AdvancePistolReloadTo(1.5f);
                AssertPistolReloadAudio(7, RetroSfxId.PistolSlidePull);
                Assert.That(root.Hero.PistolSlideBack, Is.GreaterThan(.95f));
                AssertPistolSlidePullContact("The same left hand racks the actual moving slide");
                yield return CapturePistolNearViews("reload-rack");
                AdvancePistolReloadTo(1.61f);
                AssertPistolReloadAudio(8, RetroSfxId.PistolSlideRelease);
                Assert.That(root.Hero.PistolSlideBack, Is.LessThan(.01f));
                Assert.That(root.Hero.Pistol.Rounds, Is.EqualTo(7));
                root.Tick(.3f);
                AssertPistolReloadAudio(9, RetroSfxId.PistolReady);
                Assert.That(root.Hero.Pistol.Rounds, Is.EqualTo(8));
                Assert.That(root.Hero.Pistol.IsReloading, Is.False);
                Assert.That(root.Projectiles.SpawnCount, Is.EqualTo(reloadSpawns), "Reload completion cannot release an old trigger.");
                Assert.That(root.SetOpponentFocus(true), Is.True);

                root.Hero.SetPistolAim(true);
                root.Tick(.25f);
                Assert.That(root.Hero.RequestPistolShot(), Is.True);
                root.Tick(.5f);
                Assert.That(root.Hero.Pistol.Rounds, Is.EqualTo(7));
                Assert.That(root.Hero.TryReloadPistol(), Is.True);
                root.Opponent.ResetActor(root.Hero.transform.position + root.Hero.transform.forward * 1.1f,
                    -root.Hero.transform.forward);
                Physics.SyncTransforms();
                Assert.That(root.Opponent.TryAttack(), Is.True);
                root.Tick(.8f);
                Assert.That(root.Hero.State.Health, Is.LessThan(MeleeCombatSettings.Crowbar.MaxHealth),
                    "The original opponent's real crowbar contact interrupts the magazine action.");
                Assert.That(root.Hero.Pistol.IsReloading, Is.False);
                Assert.That(root.Hero.Pistol.Rounds, Is.EqualTo(7), "An interrupted magazine action cannot refill its ammunition.");
                Assert.That(root.Hero.Pistol.ReloadPending, Is.True, "An interrupted handoff retains its physical magazine stage.");
                float interruptedReload = root.Hero.Pistol.ReloadElapsed;
                bool interruptedMagazine = root.Hero.Pistol.MagazineAttached;
                int interruptedReloadCues = root.Hero.PistolReloadCueCount;
                RetroSfxId interruptedCue = root.Hero.LastPistolReloadCue;
                Assert.That(interruptedReloadCues, Is.InRange(10, 17),
                    "The interrupted exchange must have only its already crossed physical sound beats.");

                if (!root.Hero.IsKnockedDown)
                    Assert.That(root.Hero.TryBeginKnockdown(root.Hero.LastImpact, Vector3.zero, Vector3.zero), Is.True);
                Assert.That(root.Hero.IsWeaponDropped, Is.True, "A pistol is released on a living fall without a crowbar support solver.");
                Assert.That(root.Hero.Pistol.Rounds, Is.EqualTo(7));
                Assert.That(root.Hero.Pistol.ReloadElapsed, Is.EqualTo(interruptedReload));
                AssertPistolReloadAudio(interruptedReloadCues, interruptedCue);
                yield return FinishIsolatedRecovery(root.Hero, "The pistol owner must recover without completing a suspended reload.");
                Assert.That(root.Hero.Pistol.ReloadPending, Is.True);
                Assert.That(root.Hero.Pistol.ReloadElapsed, Is.EqualTo(interruptedReload));
                GameObject droppedPistol = root.Hero.Weapon;
                Assert.That(root.Hero.EquipRecoveredWeapon(), Is.True);
                Assert.That(root.Hero.Weapon, Is.SameAs(droppedPistol));
                Assert.That(root.Hero.Pistol.MagazineAttached, Is.EqualTo(interruptedMagazine));
                Assert.That(root.Hero.Pistol.ReloadElapsed, Is.EqualTo(interruptedReload));
                root.Hero.SetPistolAim(true);
                root.Tick(.3f);
                int interruptedSpawns = root.Projectiles.SpawnCount;
                int interruptedCases = root.Casings.EjectionCount;
                Assert.That(root.Hero.RequestPistolShot(), Is.True);
                root.Tick(CombatTestRoot.SimulationStep);
                Assert.That(root.Projectiles.SpawnCount, Is.EqualTo(interruptedSpawns), "A recovered gun with an unfinished exchange cannot fire.");
                Assert.That(root.Casings.EjectionCount, Is.EqualTo(interruptedCases));
                Assert.That(root.Hero.TryReloadPistol(), Is.True);
                Assert.That(root.Hero.Pistol.ReloadElapsed, Is.EqualTo(interruptedReload), "Resume continues the same exchange instead of replaying magazine removal.");
                root.Tick(.05f);
                Assert.That(root.Hero.Pistol.ReloadElapsed, Is.EqualTo(interruptedReload),
                    "The recovery blend holds the retained clock before its next physical handoff.");
                AssertPistolReloadAudio(interruptedReloadCues, interruptedCue);
                root.Tick(root.Hero.Pistol.Settings.ReloadSeconds - interruptedReload + .2f);
                AssertPistolReloadAudio(18, RetroSfxId.PistolReady);
                Assert.That(root.Hero.Pistol.Rounds, Is.EqualTo(8));
                Assert.That(root.Hero.Pistol.ReloadPending || root.Hero.Pistol.IsReloading, Is.False);
                Assert.That(root.Hero.PistolMagazineSeated, Is.True);
                root.ResetRound();
                Assert.That(root.Hero.IsWeaponDropped || root.Hero.IsKnockedDown, Is.False);
                Assert.That(root.Hero.Pistol.Rounds, Is.EqualTo(8));
                Assert.That(root.Hero.PistolMagazineSeated, Is.True);
                Assert.That(root.Hero.PistolMagazineInHand || root.Hero.Pistol.ReloadPending, Is.False);
                Assert.That(root.Hero.PistolSlideBack, Is.Zero);
                Assert.That(root.Casings.EjectionCount + root.Casings.ActiveCount + root.Casings.PendingCount, Is.Zero);
                Assert.That(root.Casings.EjectionSoundCount + root.Casings.ContactSoundCount, Is.Zero);
                AssertPistolReloadAudio(0, RetroSfxId.None);

                Assert.That(root.Projectiles.TrySpawn(root.Hero, new Vector3(-2f, 2f, -2f),
                    Vector3.right * 250f, root.Hero.Pistol.ShotSequence), Is.True);
                Assert.That(root.Projectiles.ActiveCount, Is.EqualTo(1));
                root.ResetRound();
                Assert.That(root.HeroWeapon, Is.EqualTo(CombatWeaponId.Pistol));
                Assert.That(root.Hero.Pistol.Rounds, Is.EqualTo(8));
                Assert.That(root.Projectiles.ActiveCount, Is.Zero, "Reset removes every old projectile before restoring the selected loadout.");
                Assert.That(root.Opponent.State.Health, Is.EqualTo(MeleeCombatSettings.Crowbar.MaxHealth));
                Assert.That(root.IsOpponentFocused, Is.True);

                // Keep the diagnostic trigger/result rounds inside the journal's
                // bounded retention window; the additional anatomy resets go first.
                yield return VerifyPistolHeadshotPresentation();
                yield return VerifyFreePistolAim(input, mouse);
                yield return VerifyPistolAimGeometryAndTriggerBoundaries(input, mouse);
                yield return VerifyPistolCarryAndWinnerInput(input, mouse, keyboard);

                Assert.That(CombatTestStartService.ReturnToPreparation(root.Hero.LoadoutSelection), Is.True);
                yield return WaitFor(() => SceneManager.GetActiveScene().name == SceneIds.MainMenu &&
                    !SceneTransitionService.IsTransitioning, "Combat preparation did not reopen.");
                yield return WaitFor(() => journal.Completion.IsCompleted, "Pistol journal did not close with its scene.");
                Assert.That(journal.LastError, Is.Null);
                AssertPistolJournalSnapshots(journalFolder, journal.SessionId);
                menu = Object.FindAnyObjectByType<StartMenuRoot>();
                Assert.That(menu.IsChoosingCombatWeapon, Is.True);
                Assert.That(menu.SelectedCombatWeapon, Is.EqualTo(CombatWeaponId.Pistol));
                Assert.That(menu.SelectedCombatLoadout,
                    Is.EqualTo(new CombatLoadoutSelection(CombatWeaponId.Crowbar, CombatWeaponId.Pistol)));
                Assert.That(menu.SelectCombatOption(CombatPreparationOption.Crowbar), Is.True);
                Assert.That(menu.ConfirmSelection(), Is.True);
                Assert.That(menu.SelectedCombatWeapon, Is.EqualTo(CombatWeaponId.Crowbar),
                    "The weapon row chooses the first held weapon while all three remain carried.");
                Assert.That(menu.SelectCombatOption(CombatPreparationOption.Start), Is.True);
                Assert.That(menu.ConfirmSelection(), Is.True);
                yield return AwaitSelectedCombatRange();
                Assert.That(root.HeroWeapon, Is.EqualTo(CombatWeaponId.Crowbar));
                Assert.That(root.Hero.IsPistol || root.Opponent.IsPistol, Is.False);
                PlacePair(1.1f);
                Assert.That(root.Hero.TryAttack(), Is.True, "Choosing the crowbar retains its original attack path.");
                root.Tick(MeleeCombatSettings.Crowbar.WindupSeconds + MeleeCombatSettings.Crowbar.ActiveSeconds + .05f);
                Assert.That(root.Opponent.ReceivedImpactCount, Is.EqualTo(1));
                Assert.That(root.Opponent.LastImpact.Kind, Is.EqualTo(CombatImpactKind.Weapon));
                float crowbarHealth = root.Opponent.State.Health;
                input.Press(keyboard.rKey, queueEventOnly: true);
                root.AutomaticSimulation = true;
                yield return null;
                root.AutomaticSimulation = false;
                input.Release(keyboard.rKey, queueEventOnly: true);
                InputSystem.Update();
                Assert.That(root.Opponent.State.Health, Is.EqualTo(crowbarHealth), "R cannot reset a crowbar round after becoming the reload key.");
                LogAssert.NoUnexpectedReceived();
                Assert.That(pistolGeometryIssues, Is.Empty, string.Join("\n", pistolGeometryIssues));
            }
            finally
            {
                if (root != null)
                {
                    root.AutomaticSimulation = false;
                    root.SetDuelLogging(false);
                }
                if (keyboard != null && keyboard.added) InputSystem.RemoveDevice(keyboard);
                if (mouse != null && mouse.added) InputSystem.RemoveDevice(mouse);
                input.TearDown();
            }
        }

        private IEnumerator VerifyPistolHeadshotPresentation()
        {
            root.ResetRound();
            PlacePair(6f);
            Assert.That(root.SetOpponentFocus(false), Is.True);
            root.Hero.SetPistolAim(true, root.Hero.transform.position + Vector3.forward * 30f + Vector3.up * 12f);
            root.Tick(.25f);
            Vector3 aim = root.Hero.PistolMuzzle.forward;
            Vector3 slideRest = PistolSlideLocalPosition();
            Assert.That(root.Hero.RequestPistolShot(), Is.True);
            root.Tick(CombatTestRoot.SimulationStep);
            root.Tick(.04f);
            Assert.That(Vector3.Angle(aim, root.Hero.PistolMuzzle.forward), Is.GreaterThan(12f),
                "The final constrained gun pose must retain the strong authored firing kick.");
            Assert.That(CombatPistolAssetProvider.FindAnchor(root.Hero.Weapon, "MuzzleFlash").gameObject.activeSelf, Is.True,
                "A four-substep render interval must still show the accepted shot's flash.");
            Assert.That(root.Hero.PistolSlideBack, Is.GreaterThan(.7f));
            Assert.That(Vector3.Distance(slideRest, PistolSlideLocalPosition()), Is.GreaterThan(.015f),
                "The visible authored slide must translate relative to the fixed frame, not merely report a recoil fraction.");
            Assert.That(root.Casings.EjectionCount, Is.EqualTo(1));
            Assert.That(root.Casings.LastShotSequence, Is.EqualTo(root.Hero.Pistol.ShotSequence));
            Assert.That(Vector3.Distance(root.Casings.LastEjectionPosition, root.Hero.PistolEjectionPort.position), Is.LessThan(.12f),
                "The case is born at the moving authored ejection port during the kick.");
            yield return CapturePistolNearViews("fire-peak");
            yield return CaptureFocusGameView("pistol-fire-peak-game");
            root.Tick(.45f);
            Assert.That(root.Hero.PistolAimAligned, Is.True, "The gun recovers to its original aimed line.");
            Assert.That(root.Hero.PistolSlideBack, Is.LessThan(.001f));
            Assert.That(Vector3.Distance(slideRest, PistolSlideLocalPosition()), Is.LessThan(.001f));
            Assert.That(root.Casings.EjectionCount, Is.EqualTo(1), "The returning slide cannot eject the same case twice.");
            yield return CapturePistolNearViews("fire-recovered");
            foreach (bool rear in new[] { false, true })
            {
                root.ResetRound();
                PlacePair(4f);
                Collider headShape = null;
                foreach (var shape in root.Opponent.Ragdoll.PhysicsController.AnatomicalColliders)
                    if (shape.Value == Player3DAnatomicalPart.Head) { headShape = shape.Key; break; }
                Assert.That(headShape, Is.Not.Null);
                Vector3 target = headShape.bounds.center;
                Vector3 direction = root.Opponent.transform.forward * (rear ? 1f : -1f);
                Assert.That(root.Projectiles.TrySpawn(root.Hero, target - direction * .8f,
                    direction * CombatProjectilePool.MuzzleSpeed, root.Hero.Pistol.ShotSequence), Is.True);
                root.Tick(CombatTestRoot.SimulationStep);
                Assert.That(root.Opponent.LastImpact.Location.Region, Is.EqualTo(MeleeBodyRegion.Head));
                Assert.That(root.Opponent.LastImpact.Location.Side, Is.EqualTo(rear ? MeleeHitSide.Rear : MeleeHitSide.Front));
                Assert.That(root.Opponent.State.Health, Is.Zero, "One head contact is lethal from full health.");
                Assert.That(root.Opponent.ReceivedImpactCount, Is.EqualTo(1));
                Assert.That(root.Opponent.IsRagdollActive, Is.True, "Physics owns the live headshot pose on the contact tick.");
                Assert.That(root.Opponent.IsWeaponDropped, Is.True);
                Assert.That(root.Projectiles.ActiveCount, Is.Zero);
                Assert.That(root.Projectiles.VisibleTrailCount, Is.EqualTo(1),
                    "Round completion clears flight, but the killing shot still gets rendered.");
                Assert.That(root.BloodEffects.ActiveDropCount, Is.GreaterThan(26));
                Assert.That(root.BloodEffects.ProjectileWoundCountFor(root.Opponent), Is.EqualTo(1));
                Assert.That(root.HeadEffects.DetachedSectorCountFor(root.Opponent), Is.GreaterThan(0));
                Assert.That(root.HeadEffects.RetainedSectorCountFor(root.Opponent), Is.GreaterThan(0));
                yield return CaptureFocusGameView(rear ? "pistol-headshot-rear-contact" : "pistol-headshot-front-contact");
                if (!rear) yield return CapturePistolWoundNearView(root.Opponent, "pistol-npc-head-wound-contact");
                root.Tick(.35f);
                for (int frame = 0; frame < 24; frame++) yield return null;
                yield return CaptureFocusGameView(rear ? "pistol-headshot-rear-fall" : "pistol-headshot-front-fall");
                Assert.That(root.Opponent.ReceivedImpactCount, Is.EqualTo(1), "The visual tail cannot repeat damage.");
                Assert.That(root.BloodEffects.ProjectileWoundCountFor(root.Opponent), Is.EqualTo(1),
                    "The original wound stays recorded while the surviving head cut owns its bleeding source.");
                Assert.That(root.HeadEffects.DetachedSectorCountFor(root.Opponent), Is.GreaterThan(0));
                if (!rear) yield return VerifyPersistentPistolAftermath();
                root.ResetRound();
                AssertPistolWoundsReset();
                Assert.That(root.Projectiles.VisibleTrailCount, Is.Zero, "Reset clears retained traces immediately.");
                Assert.That(root.Opponent.IsRagdollActive, Is.False);
                Assert.That(root.Opponent.State.IsDefeated, Is.False);
            }

            PlacePair(4f);
            root.Hero.SetPistolAim(true);
            root.Tick(.25f);
            Transform hand = CityPedestrianHandProps.FindSocket(root.Hero.DamageRigRoot, "hand.R");
            Vector3 liveHand = hand.position;
            Collider heroHead = null;
            foreach (var shape in root.Hero.Ragdoll.PhysicsController.AnatomicalColliders)
                if (shape.Value == Player3DAnatomicalPart.Head) { heroHead = shape.Key; break; }
            Assert.That(heroHead, Is.Not.Null);
            Assert.That(root.Projectiles.TrySpawn(root.Opponent, heroHead.bounds.center + Vector3.forward * .8f,
                Vector3.back * CombatProjectilePool.MuzzleSpeed, 1), Is.True);
            root.Tick(CombatTestRoot.SimulationStep);
            Assert.That(root.Hero.State.IsDefeated && root.Hero.IsRagdollActive, Is.True);
            Assert.That(Vector3.Distance(hand.position, liveHand), Is.LessThan(.025f),
                "An aimed hero hands the exact visible arm pose to physics, without reevaluating defeated aim.");
            yield return CaptureFocusGameView("pistol-hero-headshot-contact");
            Assert.That(root.BloodEffects.ProjectileWoundCountFor(root.Hero), Is.EqualTo(1));
            yield return CapturePistolWoundNearView(root.Hero, "pistol-hero-head-wound-contact");
            root.Tick(2f);
            int heroBleedTail = root.BloodEffects.BleedingDropCountFor(root.Hero);
            root.Tick(.3f);
            Assert.That(root.Hero.IsRagdollActive, Is.True);
            Assert.That(root.BloodEffects.ProjectileWoundCountFor(root.Hero), Is.EqualTo(1));
            Assert.That(root.BloodEffects.BleedingDropCountFor(root.Hero), Is.GreaterThanOrEqualTo(heroBleedTail));
            Assert.That(root.BloodEffects.BleedingPressureFor(root.Hero), Is.GreaterThan(0f),
                "The hero's open head cut retains finite pulsating flow after its initial burst.");

            root.ResetRound();
            AssertPistolWoundsReset();
            PlacePair(4f);
            var fall = new CombatImpact(root.Hero, root.Opponent, 1, root.Opponent.transform.position,
                Vector3.back, Vector3.forward, 100f, 100f, MeleeHitResult.Hit);
            Assert.That(root.Opponent.TryBeginKnockdown(fall, Vector3.forward * .3f, Vector3.right * .4f), Is.True);
            for (int frame = 0; frame < 40; frame++) yield return null;
            Collider fallenHead = null;
            foreach (var shape in root.Opponent.Ragdoll.PhysicsController.AnatomicalColliders)
                if (shape.Value == Player3DAnatomicalPart.Head) { fallenHead = shape.Key; break; }
            Assert.That(fallenHead, Is.Not.Null);
            Vector3 fallenPelvis = root.Opponent.Ragdoll.PelvisBody.position;
            Assert.That(root.Projectiles.TrySpawn(root.Hero, fallenHead.bounds.center + Vector3.forward * .8f,
                Vector3.back * CombatProjectilePool.MuzzleSpeed, 1), Is.True);
            root.Tick(CombatTestRoot.SimulationStep);
            Assert.That(root.Opponent.State.IsDefeated && root.Opponent.IsRagdollActive, Is.True);
            Assert.That(root.Opponent.IsKnockedDown, Is.False, "The existing fall is terminal rather than recoverable.");
            Assert.That(Vector3.Distance(root.Opponent.Ragdoll.PelvisBody.position, fallenPelvis), Is.LessThan(.025f),
                "A fallen headshot cannot replay a standing defeat pose.");
            yield return CaptureFocusGameView("pistol-fallen-headshot-contact");
            root.ResetRound();
            AssertPistolWoundsReset();
        }

        private IEnumerator VerifyPersistentPistolAftermath()
        {
            root.Tick(10.1f);
            Assert.That(root.RoundFinished && root.Opponent.IsRagdollActive, Is.True);
            int beyondOldPool = root.BloodEffects.BleedingDropCountFor(root.Opponent);
            float initialAge = root.BloodEffects.BleedingAgeFor(root.Opponent);
            float initialPressure = root.BloodEffects.BleedingPressureFor(root.Opponent);
            root.Tick(.5f);
            Assert.That(root.BloodEffects.BleedingDropCountFor(root.Opponent), Is.GreaterThanOrEqualTo(beyondOldPool));
            Assert.That(root.BloodEffects.BleedingAgeFor(root.Opponent), Is.GreaterThan(initialAge));
            Assert.That(root.BloodEffects.BleedingPressureFor(root.Opponent), Is.GreaterThan(0f).And.LessThanOrEqualTo(initialPressure),
                "The finite bleed clock continues after the result while pressure gradually falls; a pulse trough may emit no drops.");
            Assert.That(root.BloodEffects.ProjectileWoundCountFor(root.Opponent), Is.EqualTo(1));
            Assert.That(root.BloodEffects.BleedCount, Is.GreaterThan(0));
            int pausedDrops = root.BloodEffects.BleedingDropCountFor(root.Opponent);
            Assert.That(root.PauseMenu.Open(), Is.True);
            root.Tick(.8f);
            for (int frame = 0; frame < 8; frame++) yield return null;
            Assert.That(root.BloodEffects.BleedingDropCountFor(root.Opponent), Is.EqualTo(pausedDrops),
                "Pause freezes continuing wound emission even after the round result.");
            Assert.That(root.BloodEffects.ProjectileWoundCountFor(root.Opponent), Is.EqualTo(1));
            Assert.That(root.PauseMenu.Cancel(), Is.True);
            yield return WaitFor(() => GameInput.CanRead(GameInputContext.Gameplay), "Pause did not release the continuing wound.");

            // Caller-clock ticks above advance blood, not PhysX. Wait for the
            // terminal body's actual fixed-step settle before proving wake-up.
            for (int frame = 0; frame < 250 && !root.Opponent.Ragdoll.IsSettled; frame++)
                yield return new WaitForFixedUpdate();
            Assert.That(root.Opponent.Ragdoll.IsSettled, Is.True, "The old corpse must come to physical rest before the new shot.");
            Assert.That(root.Opponent.Ragdoll.PhysicsController.IsFrozen, Is.True);
            yield return CapturePistolWoundNearView(root.Opponent, "pistol-npc-head-wound-aftermath");

            Collider torso = null;
            foreach (var shape in root.Opponent.Ragdoll.PhysicsController.AnatomicalColliders)
                if (shape.Value == Player3DAnatomicalPart.Torso) { torso = shape.Key; break; }
            Assert.That(torso, Is.Not.Null);
            Vector3 pelvis = root.Opponent.Ragdoll.PelvisBody.position;
            float heroHealth = root.Hero.State.Health;
            int impacts = root.Opponent.ReceivedImpactCount;
            float ageBeforeShot = root.BloodEffects.BleedingAgeFor(root.Opponent);
            float supplyBeforeShot = root.BloodEffects.RemainingBloodFractionFor(root.Opponent);
            Assert.That(root.Projectiles.TrySpawn(root.Hero, torso.bounds.center + Vector3.up * .6f,
                Vector3.down * CombatProjectilePool.MuzzleSpeed, root.Hero.Pistol.ShotSequence + 1), Is.True);
            root.Tick(CombatTestRoot.SimulationStep);
            Assert.That(root.Opponent.ReceivedImpactCount, Is.EqualTo(impacts + 1),
                "A deliberate new shot can still contact the defeated physical body.");
            Assert.That(root.RoundFinished && root.Opponent.State.IsDefeated && root.Opponent.IsRagdollActive, Is.True);
            Assert.That(root.Opponent.State.Health, Is.Zero);
            Assert.That(root.Hero.State.Health, Is.EqualTo(heroHealth));
            Assert.That(root.Opponent.LastImpact.HealthBefore, Is.Zero);
            Assert.That(root.Opponent.LastImpact.HealthAfter, Is.Zero);
            Assert.That(root.Opponent.LastImpact.Impulse.magnitude, Is.GreaterThanOrEqualTo(18f));
            Assert.That(Vector3.Distance(pelvis, root.Opponent.Ragdoll.PelvisBody.position), Is.LessThan(.025f),
                "A corpse receives the new impulse from its live pose without snapping to Ready or defeat entry.");
            Assert.That(root.BloodEffects.ProjectileWoundCountFor(root.Opponent), Is.EqualTo(2),
                "A distinct corpse contact adds a torso hole while retaining the head injury record.");
            Assert.That(root.BloodEffects.BleedingAgeFor(root.Opponent), Is.InRange(ageBeforeShot, ageBeforeShot + .025f),
                "A new wound cannot restart the body's bleed clock.");
            Assert.That(root.BloodEffects.RemainingBloodFractionFor(root.Opponent), Is.LessThanOrEqualTo(supplyBeforeShot),
                "The contact burst spends the same remaining supply.");
            root.Tick(.2f);
            yield return new WaitForFixedUpdate();
            yield return null;
            Assert.That(root.Opponent.Ragdoll.MaximumBodySpeed, Is.GreaterThan(.05f),
                "The postmortem shot wakes the existing ragdoll and imparts physical movement.");
            float ageWithBothWounds = root.BloodEffects.BleedingAgeFor(root.Opponent);
            float supplyWithBothWounds = root.BloodEffects.RemainingBloodFractionFor(root.Opponent);
            root.Tick(.5f);
            Assert.That(root.BloodEffects.BleedingAgeFor(root.Opponent), Is.GreaterThan(ageWithBothWounds));
            Assert.That(root.BloodEffects.RemainingBloodFractionFor(root.Opponent), Is.LessThanOrEqualTo(supplyWithBothWounds),
                "Both wounds share the pulse and remaining supply rather than multiplying or renewing it.");
            Assert.That(root.Opponent.State.Health, Is.Zero);
            yield return CapturePistolWoundNearView(root.Opponent, "pistol-npc-postmortem-torso-wound", 1);
        }

        private void AssertPistolWoundsReset()
        {
            foreach (CombatActor actor in new[] { root.Hero, root.Opponent })
            {
                Assert.That(root.BloodEffects.ProjectileWoundCountFor(actor), Is.Zero);
                Assert.That(root.BloodEffects.BleedingDropCountFor(actor), Is.Zero);
                Assert.That(root.BloodEffects.WoundCountFor(actor), Is.Zero);
                foreach (SkinnedMeshRenderer skin in actor.DamageRigRoot.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                    if (skin.name.StartsWith("Projectile Wounds__", System.StringComparison.Ordinal))
                        Assert.That(skin.enabled, Is.False, "Reset hides the retained hole overlay on both original rigs.");
            }
            Assert.That(root.BloodEffects.BleedCount, Is.Zero);
            Assert.That(root.BloodEffects.ActiveDropCount, Is.Zero);
            Assert.That(root.BloodEffects.StainCount, Is.Zero);
        }

        private IEnumerator VerifyFreePistolAim(InputTestFixture input, Mouse mouse)
        {
            root.SetSparring(false);
            PlacePair(6f);
            root.SendMessage("OnApplicationFocus", true);
            Assert.That(root.SetOpponentFocus(false), Is.True);
            root.AutomaticSimulation = true;
            input.Press(mouse.rightButton, queueEventOnly: true);
            yield return null;
            Assert.That(root.Hero.Pistol.AimRequested, Is.True, "RMB raises the pistol without reacquiring the opponent.");
            Assert.That(root.CameraFollow.FreeAimActive, Is.True);
            Assert.That(root.IsOpponentFocused || root.CameraFollow.TargetLockActive || root.Player.Motor.MovementTargetActive, Is.False);
            root.Tick(.3f);
            Assert.That(root.Hero.Pistol.CanFire, Is.True);
            Assert.That(((Player3DCharacterPresentation)root.Player.Visual).OwnsClip(root.Hero), Is.True);

            Camera camera = root.CameraFollow.Camera;
            float yaw = camera.transform.eulerAngles.y;
            float pitch = camera.transform.eulerAngles.x;
            input.Set(mouse.delta, new Vector2(180f, -35f), queueEventOnly: true);
            yield return null;
            Assert.That(Mathf.DeltaAngle(yaw, camera.transform.eulerAngles.y), Is.EqualTo(28.8f).Within(.1f),
                "The simulation and LateUpdate must consume a mouse delta only once.");
            Assert.That(Mathf.DeltaAngle(pitch, camera.transform.eulerAngles.x), Is.EqualTo(4.9f).Within(.1f));
            root.Tick(.5f);
            AssertPistolAimAligned("A settled free aim must pass the same gate used by shot commit");
            Assert.That(root.Hero.PistolSupportError, Is.LessThan(.02f));
            yield return CaptureFocusGameView("pistol-05-free-aim");

            // Both ends of the gun can be past a thin wall; clearance must
            // include the reach from the body, not just the weapon's own length.
            Vector3 chest = root.Hero.Ragdoll.PhysicsController.ChestBody.position;
            Vector3 grip = root.Hero.Weapon.transform.position;
            Vector3 clearAimPoint = root.Hero.PistolAimIntentPoint;
            var barrier = new GameObject("Test close aiming wall");
            var shape = barrier.AddComponent<BoxCollider>();
            shape.size = new Vector3(.3f, .3f, .015f);
            barrier.transform.SetPositionAndRotation(Vector3.Lerp(chest, grip, .5f), Quaternion.LookRotation(grip - chest));
            Physics.SyncTransforms();
            try
            {
                Assert.That(root.Projectiles.MuzzleIsClear(root.Hero, root.Hero.PistolMuzzle.position), Is.False);
                // Keep the accepted distant target: a fresh camera ray would
                // select this newly inserted barrier as a different aim point.
                root.Hero.SetPistolAim(true, clearAimPoint);
                Assert.That(root.Hero.RequestPistolShot(), Is.True);
                root.Tick(CombatTestRoot.SimulationStep);
                Assert.That(root.Hero.Pistol.Rounds, Is.EqualTo(8), "A held gun beyond the wall must not spend a round.");
                Assert.That(root.Projectiles.SpawnCount, Is.Zero, "A held gun beyond the wall must not spawn a bullet through it.");
            }
            finally { Object.DestroyImmediate(barrier); }

            input.Press(mouse.leftButton, queueEventOnly: true);
            input.Set(mouse.delta, new Vector2(1125f, 0f), queueEventOnly: true);
            yield return null;
            Assert.That(root.Hero.Pistol.Rounds, Is.EqualTo(8), "A half-turn cannot fire through the old body facing.");
            Assert.That(root.Projectiles.SpawnCount, Is.Zero);
            root.Tick(1.5f);
            yield return null;
            Assert.That(root.Projectiles.SpawnCount, Is.Zero, "Settling with LMB held must not release a deferred shot.");
            input.Release(mouse.leftButton, queueEventOnly: true);
            yield return null;

            // Fire on the same frame as another mouse turn: the shot must use
            // that accepted look, rather than the preceding rendered frame.
            float health = root.Opponent.State.Health;
            float acceptedYaw = camera.transform.eulerAngles.y + 45f * .16f;
            float acceptedPitch = camera.transform.eulerAngles.x;
            input.Press(mouse.leftButton, queueEventOnly: true);
            input.Set(mouse.delta, new Vector2(45f, 0f), queueEventOnly: true);
            yield return null;
            Assert.That(root.Hero.Pistol.Rounds, Is.EqualTo(7));
            Assert.That(root.Projectiles.SpawnCount, Is.EqualTo(1));
            Assert.That(root.Projectiles.ActiveCount, Is.EqualTo(1));
            Assert.That(Mathf.DeltaAngle(acceptedYaw, camera.transform.eulerAngles.y), Is.EqualTo(0f).Within(.02f));
            Assert.That(Mathf.DeltaAngle(acceptedPitch, camera.transform.eulerAngles.x), Is.EqualTo(0f).Within(.02f),
                "The shot keeps the player's accepted pitch instead of adding camera recoil.");
            Assert.That(Mathf.DeltaAngle(0f, camera.transform.eulerAngles.z), Is.EqualTo(0f).Within(.02f));
            Vector3 position = root.Projectiles.LastPosition;
            Vector3 shotForward = (root.Hero.PistolAimIntentPoint - position).normalized;
            root.Tick(CombatTestRoot.SimulationStep);
            Assert.That(Vector3.Dot((root.Projectiles.LastPosition - position).normalized, shotForward), Is.GreaterThan(.99f));
            root.Tick(.1f);
            Assert.That(root.Opponent.State.Health, Is.EqualTo(health), "Free aiming away from the opponent must not auto-target it.");
            input.Release(mouse.leftButton, queueEventOnly: true);
            yield return null;

            Assert.That(root.PauseMenu.Open(), Is.True);
            yield return null;
            Assert.That(root.CameraFollow.FreeAimActive || root.Hero.Pistol.AimRequested, Is.False);
            Assert.That(GameCursor.GameplayMouseInputAllowed, Is.False);
            Assert.That(Cursor.lockState, Is.EqualTo(CursorLockMode.None));
            Assert.That(Cursor.visible, Is.True);
            input.Release(mouse.rightButton, queueEventOnly: true);
            yield return null;
            Assert.That(root.PauseMenu.Cancel(), Is.True);
            yield return WaitFor(() => GameInput.CanRead(GameInputContext.Gameplay), "Pause did not release free aiming.");
            Assert.That(root.Projectiles.SpawnCount, Is.EqualTo(1));

            input.Press(mouse.rightButton, queueEventOnly: true);
            yield return null;
            Assert.That(root.CameraFollow.FreeAimActive, Is.True);
            root.SendMessage("OnApplicationFocus", false);
            yield return null;
            Assert.That(root.CameraFollow.FreeAimActive || root.Hero.Pistol.AimRequested, Is.False);
            Assert.That(GameCursor.GameplayMouseInputAllowed, Is.False);
            Assert.That(Cursor.lockState, Is.EqualTo(CursorLockMode.None));
            Assert.That(Cursor.visible, Is.True);
            root.SendMessage("OnApplicationFocus", true);
            yield return null;
            Assert.That(root.Hero.Pistol.AimRequested, Is.False, "Returning focus with RMB held must wait for its release.");
            input.Release(mouse.rightButton, queueEventOnly: true);
            yield return null;
            input.Press(mouse.rightButton, queueEventOnly: true);
            yield return null;
            Assert.That(root.CameraFollow.FreeAimActive, Is.True);
            Assert.That(root.SetOpponentFocus(true), Is.True);
            Assert.That(root.CameraFollow.FreeAimActive, Is.False);
            Assert.That(root.CameraFollow.TargetLockActive, Is.True);
            Assert.That(GameCursor.GameplayMouseInputAllowed, Is.True,
                "Target focus retains the shared ordinary gameplay cursor capture.");
            Assert.That(Cursor.visible, Is.False);
            input.Release(mouse.rightButton, queueEventOnly: true);
            yield return null;
            root.AutomaticSimulation = false;
            root.SetSparring(true);
        }

        private IEnumerator VerifyPistolAimGeometryAndTriggerBoundaries(InputTestFixture input, Mouse mouse)
        {
            root.AutomaticSimulation = false;
            PlacePair(6f);
            Assert.That(root.SetOpponentFocus(false), Is.True);
            Assert.That(root.Hero.CombatFocused, Is.False);
            Vector3[] targets =
            {
                new Vector3(.75f, .2f, 0f),
                new Vector3(1f, 1.35f, 0f),
                new Vector3(4f, 1.35f, 0f),
                new Vector3(20f, 1.35f, 0f)
            };
            string[] names = { "close low", "close level", "mid range", "far range" };
            for (int index = 0; index < targets.Length; index++)
            {
                root.Hero.SetPistolAim(true, targets[index]);
                Assert.That(root.Hero.PistolAimIntentPoint, Is.EqualTo(targets[index]), names[index]);
                if (index == 0)
                {
                    for (int step = 0; step < 10; step++)
                    {
                        root.Tick(.025f);
                        ((Player3DCharacterPresentation)root.Player.Visual).ReapplyLatePresentationPose();
                        AssertPistolArmsClearBody($"Pistol raise step {step + 1}");
                    }
                    root.Tick(.95f);
                }
                else root.Tick(1.2f);
                AssertPistolAimAligned(names[index]);
                Assert.That(root.Hero.PistolSupportError, Is.LessThan(.02f), names[index]);
                int spawns = root.Projectiles.SpawnCount, rounds = root.Hero.Pistol.Rounds;
                Assert.That(root.Hero.RequestPistolShot(), Is.True);
                root.Tick(CombatTestRoot.SimulationStep);
                Assert.That(root.Projectiles.SpawnCount, Is.EqualTo(spawns + 1), names[index]);
                Assert.That(root.Hero.Pistol.Rounds, Is.EqualTo(rounds - 1), names[index]);
            }

            yield return VerifyPistolTriggerStepBoundaries();

            // Use the player's RMB and mouse path as well as explicit aim points.
            // The old single-pass shoulder correction stayed over five degrees
            // away from this nearby floor point even after the body had settled.
            PlacePair(6f);
            Assert.That(root.SetOpponentFocus(false), Is.True);
            Assert.That(root.Hero.CombatFocused, Is.False);
            root.AutomaticSimulation = true;
            input.Press(mouse.rightButton, queueEventOnly: true);
            yield return null;
            Assert.That(root.Hero.Pistol.AimRequested && root.CameraFollow.FreeAimActive, Is.True);
            // Flush RMB before queuing another full mouse state; otherwise the
            // LMB event can replace the still-pending RMB press with released.
            input.Press(mouse.leftButton, queueEventOnly: true);
            yield return null;
            root.AutomaticSimulation = false;
            Assert.That(root.Projectiles.SpawnCount, Is.Zero, "An early mouse trigger must be rejected during the raise.");
            root.Tick(.4f);
            root.AutomaticSimulation = true;
            yield return null;
            Assert.That(root.Projectiles.SpawnCount, Is.Zero, "Holding the early trigger cannot fire when the raise completes.");
            input.Release(mouse.leftButton, queueEventOnly: true);
            yield return null;
            yield return VerifyMouseAimAtNearbyFloor(input, mouse);
            root.AutomaticSimulation = true;
            input.Release(mouse.rightButton, queueEventOnly: true);
            yield return null;
            root.AutomaticSimulation = false;
            root.Hero.SetPistolAim(false);
            for (int step = 0; step < 10; step++)
            {
                root.Tick(.025f);
                ((Player3DCharacterPresentation)root.Player.Visual).ReapplyLatePresentationPose();
                AssertPistolArmsClearBody($"Pistol lower step {step + 1}");
            }
            root.ResetRound();
        }

        private IEnumerator VerifyPistolTriggerStepBoundaries()
        {
            PlacePairWithReloadReserve(6f);
            root.Opponent.ResetActor(Vector3.left * 6f + Vector3.up * PlayerFactory.GroundedRootOffset, Vector3.right);
            Physics.SyncTransforms();
            Assert.That(root.SetOpponentFocus(false), Is.True);
            Assert.That(root.Hero.CombatFocused, Is.False);
            root.Hero.SetPistolAim(true, new Vector3(0f, 1.35f, 20f));
            Assert.That(root.Hero.PistolAimIntentPoint, Is.EqualTo(new Vector3(0f, 1.35f, 20f)));
            float step = CombatTestRoot.SimulationStep;
            root.Tick(root.Hero.Pistol.Settings.RaiseSeconds - step);
            Assert.That(root.Hero.Pistol.IsRaising, Is.True);
            Assert.That(root.Hero.RequestPistolShot(), Is.True);
            root.Tick(step);
            Assert.That(root.Projectiles.SpawnCount, Is.EqualTo(1), "The current substep's completed raise must be visible to commit.");
            Assert.That(root.Hero.Pistol.Rounds, Is.EqualTo(7));

            root.Tick(root.Hero.Pistol.Settings.FireCooldownSeconds - step);
            Assert.That(root.Hero.Pistol.CooldownRemaining, Is.GreaterThan(0f));
            Assert.That(root.Hero.RequestPistolShot(), Is.True);
            root.Tick(step);
            Assert.That(root.Projectiles.SpawnCount, Is.EqualTo(2), "The current substep's expired cooldown must be visible to commit.");
            Assert.That(root.Hero.Pistol.Rounds, Is.EqualTo(6));

            Assert.That(root.Hero.RequestPistolShot(), Is.True);
            root.Tick(step);
            Assert.That(root.Projectiles.SpawnCount, Is.EqualTo(2));
            Assert.That(root.Hero.Pistol.Rounds, Is.EqualTo(6));
            root.Tick(.6f);
            Assert.That(root.Projectiles.SpawnCount, Is.EqualTo(2), "A rejected cooldown request cannot wait for a later ready step.");
            Assert.That(root.Casings.EjectionCount, Is.EqualTo(2));
            for (int remaining = root.Hero.Pistol.Rounds; remaining > 0; remaining--)
            {
                Assert.That(root.Hero.RequestPistolShot(), Is.True);
                root.Tick(.5f);
                Assert.That(root.Hero.Pistol.Rounds, Is.EqualTo(remaining - 1));
            }
            Assert.That(root.Projectiles.SpawnCount, Is.EqualTo(8));
            Assert.That(root.Casings.EjectionCount, Is.EqualTo(8));
            Assert.That(root.Casings.PendingCount, Is.Zero);
            Assert.That(root.Hero.PistolSlideBack, Is.EqualTo(1f).Within(.001f),
                "The final accepted round leaves the actual slide locked open.");
            Vector3 emptySlide = PistolSlideLocalPosition();
            Assert.That(root.Hero.RequestPistolShot(), Is.True);
            root.Tick(.2f);
            Assert.That(root.Projectiles.SpawnCount, Is.EqualTo(8));
            Assert.That(root.Casings.EjectionCount, Is.EqualTo(8), "An empty trigger cannot emit a spent case.");
            Assert.That(root.Casings.PendingCount, Is.Zero);
            float emptySlideDrift = Vector3.Distance(PistolSlideLocalPosition(), emptySlide);
            Assert.That(emptySlideDrift, Is.LessThan(.00001f),
                $"An empty trigger must retain the locked slide; actual drift={emptySlideDrift:R} m.");
            Assert.That(root.PauseMenu.Open(), Is.True);
            root.Tick(.8f);
            yield return null;
            emptySlideDrift = Vector3.Distance(PistolSlideLocalPosition(), emptySlide);
            Assert.That(emptySlideDrift, Is.LessThan(.00001f),
                $"Pause must retain the locked slide; actual drift={emptySlideDrift:R} m.");
            Assert.That(root.Casings.EjectionCount, Is.EqualTo(8));
            Assert.That(root.PauseMenu.Cancel(), Is.True);
            yield return WaitFor(() => GameInput.CanRead(GameInputContext.Gameplay), "Pause did not release the empty pistol.");
            Assert.That(root.Hero.TryReloadPistol(), Is.True);
            AdvancePistolReloadTo(1.5f);
            Assert.That(root.Hero.PistolSlideBack, Is.GreaterThan(.95f));
            AssertPistolSlidePullContact("An empty reload racks the same locked-open slide");
            Assert.That(root.Hero.Pistol.Rounds, Is.Zero);
            root.Tick(.11f);
            Assert.That(root.Hero.PistolSlideBack, Is.LessThan(.01f));
            Assert.That(root.Hero.Pistol.Rounds, Is.Zero, "Releasing the empty slide cannot refill before the action completes.");
            root.Tick(.25f);
            Assert.That(root.Hero.Pistol.Rounds, Is.EqualTo(8));
            Assert.That(root.Casings.EjectionCount, Is.EqualTo(8), "Magazine exchange and racking do not manufacture fired cases.");
        }

        private Vector3 PistolSlideLocalPosition() => root.Hero.Weapon.transform.InverseTransformPoint(
            CombatPistolAssetProvider.FindAnchor(root.Hero.Weapon, "Slide").position);

        private void AdvancePistolReloadTo(float targetElapsed)
        {
            Assert.That(targetElapsed, Is.LessThan(root.Hero.Pistol.Settings.ReloadSeconds));
            // Root ticks include hitstop; the authored reload clock advances
            // only on live steps, including when its own outgoing bullet lands.
            for (int step = 0; step < 360 && root.Hero.Pistol.ReloadElapsed + .000001f < targetElapsed; step++)
            {
                Assert.That(root.Hero.Pistol.IsReloading, Is.True, "The requested magazine stage was interrupted.");
                root.Tick(CombatTestRoot.SimulationStep);
            }
            Assert.That(root.Hero.Pistol.ReloadElapsed,
                Is.InRange(targetElapsed - .000001f, targetElapsed + CombatTestRoot.SimulationStep + .000001f),
                "The live magazine clock must reach its requested phase with bounded work.");
        }

        private void AssertPistolReloadAudio(int expectedCount, RetroSfxId expectedCue)
        {
            Assert.That(root.Hero.PistolReloadCueCount, Is.EqualTo(expectedCount),
                "Only newly crossed live magazine/slide beats may schedule a reload sound.");
            Assert.That(root.Hero.LastPistolReloadCue, Is.EqualTo(expectedCue));
        }

        private static void AssertPistolMechanicalAudioClips()
        {
            RetroAudioService audio = RetroAudioService.Instance;
            Assert.That(audio, Is.Not.Null);
            var cues = new[]
            {
                RetroSfxId.PistolMagazineLatch, RetroSfxId.PistolMagazineRemove,
                RetroSfxId.PistolMagazineStow, RetroSfxId.PistolMagazineDraw,
                RetroSfxId.PistolMagazineInsert, RetroSfxId.PistolMagazineSeat,
                RetroSfxId.PistolSlidePull, RetroSfxId.PistolSlideRelease,
                RetroSfxId.PistolReady, RetroSfxId.PistolCasingEject, RetroSfxId.PistolCasingBounce
            };
            foreach (RetroSfxId cue in cues)
            {
                int variants = RetroSfxLibrary.GetDefinition(cue).VariantCount;
                for (int variant = 0; variant < variants; variant++)
                {
                    AudioClip clip = audio.GetClip(cue, variant);
                    Assert.That(clip, Is.Not.Null, $"The shared audio owner must generate {cue} variant {variant}.");
                    var samples = new float[clip.samples * clip.channels];
                    Assert.That(clip.GetData(samples, 0), Is.True);
                    float peak = 0f;
                    bool finite = true;
                    foreach (float sample in samples)
                    {
                        finite &= float.IsFinite(sample);
                        peak = Mathf.Max(peak, Mathf.Abs(sample));
                    }
                    Assert.That(finite, Is.True, $"{cue} variant {variant} must contain finite PCM.");
                    Assert.That(peak, Is.GreaterThan(.001f), $"{cue} variant {variant} cannot be a silent mechanical placeholder.");
                }
            }
        }

        private void AssertPistolMagazineContact(string context)
        {
            Assert.That(root.Hero.PistolMagazineInHand, Is.True, context);
            Transform magazine = root.Hero.PistolMagazineTransform;
            Assert.That(magazine, Is.Not.Null, context);
            Assert.That(magazine.gameObject.activeInHierarchy && magazine.IsChildOf(root.Hero.transform), Is.True, context);
            bool visible = false;
            foreach (Renderer renderer in magazine.GetComponentsInChildren<Renderer>())
                visible |= renderer.enabled && renderer.bounds.size.sqrMagnitude > .0001f;
            Assert.That(visible, Is.True, "Magazine exchange requires actual authored geometry, not an empty contact transform.");
            Vector3 grip = CombatPistolAssetProvider.FindAnchor(magazine.gameObject, "Grip").position;
            Vector3 palm = root.Hero.GetComponentInChildren<NpcHandPose>().CylinderCentre(true);
            Assert.That(Vector3.Distance(grip, palm), Is.LessThan(.004f), context);
        }

        private void AssertPistolSlidePullContact(string context)
        {
            Assert.That(root.Hero.PistolSlidePull, Is.Not.Null, context);
            Vector3 palm = root.Hero.GetComponentInChildren<NpcHandPose>().CylinderCentre(true);
            Assert.That(Vector3.Distance(root.Hero.PistolSlidePull.position, palm), Is.LessThan(.004f), context);
        }

        private IEnumerator VerifyMouseAimAtNearbyFloor(InputTestFixture input, Mouse mouse)
        {
            Assert.That(root.CameraFollow.FreeAimActive, Is.True);
            Camera camera = root.CameraFollow.Camera;
            float yaw = camera.transform.eulerAngles.y;
            float pitch = Mathf.DeltaAngle(0f, camera.transform.eulerAngles.x);
            input.Set(mouse.delta, new Vector2(Mathf.DeltaAngle(yaw, 90f) / .16f, (pitch - 55f) / .14f), queueEventOnly: true);
            root.AutomaticSimulation = true;
            yield return null;
            root.AutomaticSimulation = false;
            root.Tick(1.2f);
            root.AutomaticSimulation = true;
            yield return null;
            root.AutomaticSimulation = false;
            Vector3 target = root.Hero.PistolAimPoint;
            Assert.That(target.y, Is.LessThan(.2f), "Mouse aiming down must select the actual nearby floor.");
            Assert.That(Vector3.Distance(target, root.Hero.transform.position), Is.InRange(.5f, 2f));
            AssertPistolAimAligned("Mouse aim at the nearby floor must converge after settling");
            Assert.That(root.Hero.PistolSupportError, Is.LessThan(.02f));
            var hands = root.Hero.GetComponentInChildren<NpcHandPose>();
            float gripForward = Vector3.Dot(hands.CylinderCentre(false) - root.Hero.transform.position,
                root.Hero.transform.forward);
            Assert.That(gripForward, Is.GreaterThanOrEqualTo(.30f),
                $"Low aim must keep the grip ahead of the torso; forward={gripForward:F4}m.");
            yield return CapturePistolNearViews(root.RoundFinished ? "winner-aim-low" : "aim-low");

            int spawns = root.Projectiles.SpawnCount, rounds = root.Hero.Pistol.Rounds;
            int impacts = root.Projectiles.ImpactCount;
            bool finished = root.RoundFinished;
            float opponentHealth = root.Opponent.State.Health;
            Pose stationaryCamera = new Pose(camera.transform.position, camera.transform.rotation);
            Vector3 stationaryRoot = root.Hero.transform.position;
            input.Press(mouse.leftButton, queueEventOnly: true);
            root.AutomaticSimulation = true;
            yield return null;
            root.AutomaticSimulation = false;
            Assert.That(root.Projectiles.SpawnCount, Is.EqualTo(spawns + 1));
            Assert.That(root.Hero.Pistol.Rounds, Is.EqualTo(rounds - 1));
            root.Tick(.04f);
            yield return null;
            Assert.That(Vector3.Distance(root.Hero.transform.position, stationaryRoot), Is.LessThan(.001f));
            AssertStablePistolCamera(stationaryCamera, "The free mouse aim stays fixed through the arm and slide firing peak");
            root.Tick(.16f);
            Assert.That(root.Projectiles.ImpactCount, Is.EqualTo(impacts + 1));
            Assert.That(Vector3.Distance(root.Projectiles.LastImpactPoint, target), Is.LessThan(.15f));
            root.Tick(.5f);
            root.AutomaticSimulation = true;
            yield return null;
            Assert.That(root.Projectiles.SpawnCount, Is.EqualTo(spawns + 1), "Holding LMB after a floor shot cannot repeat it.");
            Assert.That(root.RoundFinished, Is.EqualTo(finished));
            Assert.That(root.Opponent.State.Health, Is.EqualTo(opponentHealth));
            input.Release(mouse.leftButton, queueEventOnly: true);
            yield return null;
            root.AutomaticSimulation = false;
        }

        private void AssertStablePistolCamera(Pose expected, string context)
        {
            Transform camera = root.CameraFollow.Camera.transform;
            Assert.That(Quaternion.Angle(expected.rotation, camera.rotation), Is.LessThan(.02f), context);
            Assert.That(Vector3.Distance(expected.position, camera.position), Is.LessThan(.003f), context);
        }

        private void AssertPistolAimAligned(string context)
        {
            // A coroutine resumes before LateUpdate. Measure the completed
            // firearm pose used by Present/commit, not the graph-only interim pose.
            ((Player3DCharacterPresentation)root.Player.Visual).ReapplyLatePresentationPose();
            string detail = $"{context}: error={root.Hero.PistolAimErrorDegrees:F3}, " +
                $"origin={root.Hero.PistolMuzzle.position:F4}, forward={root.Hero.PistolMuzzle.forward:F4}, target={root.Hero.PistolAimPoint:F4}";
            Assert.That(root.Hero.PistolAimAligned, Is.True, detail);
            Assert.That(root.Hero.PistolAimErrorDegrees, Is.LessThanOrEqualTo(CombatActor.MaximumPistolAimErrorDegrees), detail);
            AssertPistolWrist(context, 35f);
            AssertPistolWrist(context, 45f, true);
            AssertPistolHandsClear(context);
            AssertPistolArmsClearBody(context);
        }

        private void AssertPistolWrist(string context, float maximumBend, bool isLeft = false)
        {
            var hands = root.Hero.GetComponentInChildren<NpcHandPose>();
            NpcHandPose.HandBinding binding = null;
            foreach (NpcHandPose.HandBinding hand in hands.Hands)
                if (hand.IsLeft == isLeft) binding = hand;
            Assert.That(binding, Is.Not.Null);
            // Remove the palm's depth offset to recover the actual hand length,
            // independently of source/FBX bone axes and their handedness.
            Vector3 distal = Vector3.ProjectOnPlane(hands.CylinderCentre(isLeft) - binding.Hand.position,
                hands.PalmNormal(isLeft)).normalized;
            string side = isLeft ? "left" : "right";
            Transform forearm = CityPedestrianHandProps.FindSocket(root.Hero.DamageRigRoot, isLeft ? "forearm.L" : "forearm.R");
            Assert.That(forearm, Is.Not.Null);
            float bend = Vector3.Angle(binding.Hand.position - forearm.position, distal);
            Assert.That(Vector3.Dot(distal, root.Hero.PistolMuzzle.forward), Is.GreaterThan(.99f),
                context + $": the barrel must follow the {side} hand's length.");
            if (!(bend < maximumBend))
                RecordPistolGeometryIssue(context + $": {side} wrist bends {bend:F2} degrees; limit={maximumBend:F2}.");
        }

        private sealed class PistolHandSurface
        {
            public string Name;
            public Vector3[] Vertices;
            public int[] Triangles;
            public Bounds Bounds;
            public Vector3 ShoulderSeamOrigin, ShoulderSeamAxis;
            public float ShoulderSeamAllowance;
        }

        private static Vector3 pistolEdgeIntersection;

        private void AssertPistolHandsClear(string context)
        {
            // Anchor contact alone cannot detect fingers passing through the
            // other palm. Check the visible, skinned hand geometry as rendered.
            var sides = new[] { new List<PistolHandSurface>(), new List<PistolHandSurface>() };
            var scratch = new Mesh();
            try
            {
                var hands = root.Hero.GetComponentInChildren<NpcHandPose>();
                foreach (NpcHandPose.HandBinding hand in hands.Hands)
                foreach (SkinnedMeshRenderer skin in hand.Renderers)
                    sides[hand.IsLeft ? 0 : 1].Add(BakePistolSurface(skin, scratch));
            }
            finally { Object.DestroyImmediate(scratch); }
            Assert.That(sides[0].Count, Is.EqualTo(6));
            Assert.That(sides[1].Count, Is.EqualTo(6));
            foreach (PistolHandSurface left in sides[0])
            foreach (PistolHandSurface right in sides[1])
                AssertPistolSurfacesClear(left, right, context);
        }

        private void AssertPistolArmsClearBody(string context)
        {
            var arms = new List<PistolHandSurface>();
            var body = new List<PistolHandSurface>();
            var scratch = new Mesh();
            try
            {
                var registry = ((Player3DCharacterPresentation)root.Player.Visual).Registry;
                foreach (Player3DMeshBinding binding in registry.MeshBindings)
                {
                    bool lowerArm = binding.BodyGroup == "LeftLowerArm" || binding.BodyGroup == "RightLowerArm";
                    bool upperArm = binding.BodyGroup == "LeftUpperArm" || binding.BodyGroup == "RightUpperArm";
                    if (!lowerArm && !upperArm && binding.BodyGroup != "Body") continue;
                    Renderer renderer = binding.Renderer;
                    if (renderer == null || !renderer.enabled || !renderer.gameObject.activeInHierarchy || renderer.forceRenderingOff)
                        continue;
                    Assert.That(renderer, Is.InstanceOf<SkinnedMeshRenderer>(), "Visible hero surfaces must use the world rig.");
                    PistolHandSurface surface = BakePistolSurface((SkinnedMeshRenderer)renderer, scratch);
                    if (upperArm)
                    {
                        Transform shoulder = CityPedestrianHandProps.FindSocket(root.Hero.DamageRigRoot, binding.BoneName);
                        Transform elbow = CityPedestrianHandProps.FindSocket(root.Hero.DamageRigRoot,
                            binding.AnatomicalSide == "Left" ? "forearm.L" : "forearm.R");
                        Assert.That(shoulder, Is.Not.Null);
                        Assert.That(elbow, Is.Not.Null);
                        surface.ShoulderSeamOrigin = shoulder.position;
                        surface.ShoulderSeamAxis = (elbow.position - shoulder.position).normalized;
                        surface.ShoulderSeamAllowance = .10f;
                    }
                    (lowerArm || upperArm ? arms : body).Add(surface);
                }
            }
            finally { Object.DestroyImmediate(scratch); }
            Assert.That(arms.Count, Is.GreaterThan(0), "Visible forearms and hands must be measured.");
            Assert.That(body.Count, Is.GreaterThan(0), "Visible torso surfaces must be measured.");
            // Preserve only the natural shoulder attachment; the rest of each
            // upper arm, and every forearm/cuff/hand triangle, must clear the body.
            foreach (PistolHandSurface arm in arms)
            foreach (PistolHandSurface torso in body)
                AssertPistolSurfacesClear(arm, torso, context);
        }

        private static PistolHandSurface BakePistolSurface(SkinnedMeshRenderer skin, Mesh scratch)
        {
            skin.BakeMesh(scratch, true);
            Vector3[] vertices = scratch.vertices;
            var bounds = new Bounds();
            for (int i = 0; i < vertices.Length; i++)
            {
                vertices[i] = skin.transform.TransformPoint(vertices[i]);
                if (i == 0) bounds = new Bounds(vertices[i], Vector3.zero);
                else bounds.Encapsulate(vertices[i]);
            }
            return new PistolHandSurface
            {
                Name = skin.name, Vertices = vertices,
                Triangles = scratch.triangles, Bounds = bounds
            };
        }

        private void AssertPistolSurfacesClear(PistolHandSurface left, PistolHandSurface right, string context)
        {
            if (!left.Bounds.Intersects(right.Bounds)) return;
            for (int l = 0; l < left.Triangles.Length; l += 3)
            {
                if (IsPistolShoulderSeam(left, l)) continue;
                Vector3 a = left.Vertices[left.Triangles[l]], b = left.Vertices[left.Triangles[l + 1]],
                    c = left.Vertices[left.Triangles[l + 2]];
                for (int r = 0; r < right.Triangles.Length; r += 3)
                {
                    if (IsPistolShoulderSeam(right, r)) continue;
                    Vector3 d = right.Vertices[right.Triangles[r]], e = right.Vertices[right.Triangles[r + 1]],
                        f = right.Vertices[right.Triangles[r + 2]];
                    if (PistolHandEdgeCrosses(a, b, d, e, f) || PistolHandEdgeCrosses(b, c, d, e, f) ||
                        PistolHandEdgeCrosses(c, a, d, e, f) || PistolHandEdgeCrosses(d, e, a, b, c) ||
                        PistolHandEdgeCrosses(e, f, a, b, c) || PistolHandEdgeCrosses(f, d, a, b, c))
                    {
                        Vector3 leftCentroid = (a + b + c) / 3f, rightCentroid = (d + e + f) / 3f;
                        float leftProjection = Vector3.Dot(leftCentroid - left.ShoulderSeamOrigin, left.ShoulderSeamAxis);
                        float rightProjection = Vector3.Dot(rightCentroid - right.ShoulderSeamOrigin, right.ShoulderSeamAxis);
                        RecordPistolGeometryIssue($"{context}: visible surfaces intersect: {left.Name} / {right.Name}; " +
                            $"triangles={l / 3}/{r / 3}, centroids={leftCentroid:F5}/{rightCentroid:F5}, " +
                            $"edgeBarycentricAndTime={pistolEdgeIntersection:F8}, " +
                            $"seamProjection={leftProjection:F5}/{rightProjection:F5}, " +
                            $"seamAllowance={left.ShoulderSeamAllowance:F3}/{right.ShoulderSeamAllowance:F3}.");
                        return;
                    }
                }
            }
        }

        private void RecordPistolGeometryIssue(string issue)
        {
            Transform frame = root.Hero.transform;
            string detail = issue + $" hero={frame.position:F4}, yaw={frame.eulerAngles.y:F2}";
            foreach (string side in new[] { "R", "L" })
            {
                foreach (string joint in new[] { "upper_arm", "forearm", "hand" })
                {
                    Transform bone = CityPedestrianHandProps.FindSocket(root.Hero.DamageRigRoot, joint + "." + side);
                    detail += bone != null ? $" {joint}.{side}Local={frame.InverseTransformPoint(bone.position):F4}"
                        : $" {joint}.{side}=missing";
                }
            }
            detail += $" target={root.Hero.PistolAimPoint:F4}, targetLocal={frame.InverseTransformPoint(root.Hero.PistolAimPoint):F4}, " +
                $"muzzle={root.Hero.PistolMuzzle.position:F4}, muzzleLocal={frame.InverseTransformPoint(root.Hero.PistolMuzzle.position):F4}, " +
                $"muzzleForward={root.Hero.PistolMuzzle.forward:F4}.";
            pistolGeometryIssues.Add(detail);
            LogAssert.Expect(LogType.Warning, detail);
            Debug.LogWarning(detail);
        }

        private static bool IsPistolShoulderSeam(PistolHandSurface surface, int triangle)
        {
            if (surface.ShoulderSeamAllowance <= 0f) return false;
            Vector3 centroid = (surface.Vertices[surface.Triangles[triangle]] +
                surface.Vertices[surface.Triangles[triangle + 1]] +
                surface.Vertices[surface.Triangles[triangle + 2]]) / 3f;
            return Vector3.Dot(centroid - surface.ShoulderSeamOrigin, surface.ShoulderSeamAxis) < surface.ShoulderSeamAllowance;
        }

        private static bool PistolHandEdgeCrosses(Vector3 start, Vector3 end, Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 edge = end - start, ab = b - a, ac = c - a;
            Vector3 cross = Vector3.Cross(edge, ac);
            float determinant = Vector3.Dot(ab, cross);
            if (Mathf.Abs(determinant) < 1e-10f) return false;
            float inverse = 1f / determinant;
            Vector3 fromA = start - a;
            float u = Vector3.Dot(fromA, cross) * inverse;
            if (u < 0f || u > 1f) return false;
            Vector3 q = Vector3.Cross(fromA, ab);
            float v = Vector3.Dot(edge, q) * inverse;
            if (v < 0f || u + v > 1f) return false;
            float t = Vector3.Dot(ac, q) * inverse;
            // Surface contact is allowed; an edge must enter the other mesh.
            float endpointTolerance = .00002f / Mathf.Max(edge.magnitude, .00002f);
            bool crosses = t > endpointTolerance && t < 1f - endpointTolerance;
            if (crosses) pistolEdgeIntersection = new Vector3(u, v, t);
            return crosses;
        }

        private IEnumerator VerifyPistolCarryAndWinnerInput(InputTestFixture input, Mouse mouse, Keyboard keyboard)
        {
            PlacePairWithReloadReserve(6f);
            Assert.That(root.SetOpponentFocus(false), Is.True);
            root.Tick(.6f);
            for (int frame = 0; frame < 24; frame++) yield return null;
            AssertPistolOrdinaryIdle();
            yield return CapturePistolNearViews("idle-free");

            // Win with the same live projectiles used in play, then exercise
            // the winner rather than silently starting another duel.
            Assert.That(root.SetOpponentFocus(true), Is.True);
            root.Hero.SetPistolAim(true);
            root.Tick(.3f);
            for (int shot = 0; shot < 8 && !root.RoundFinished; shot++)
            {
                Assert.That(root.Hero.RequestPistolShot(), Is.True);
                root.Tick(.5f);
            }
            Assert.That(root.RoundFinished, Is.True);
            Assert.That(root.Hero.State.IsDefeated, Is.False);
            Assert.That(root.Opponent.State.Health, Is.Zero);
            root.Tick(2f);
            for (int frame = 0; frame < 24; frame++) yield return null;
            Assert.That(root.Hero.CombatFocused || root.CameraFollow.TargetLockActive, Is.False);
            AssertPistolOrdinaryIdle();
            yield return CapturePistolNearViews("idle-winner");

            int rounds = root.Hero.Pistol.Rounds;
            Assert.That(rounds, Is.LessThan(8));
            input.Press(keyboard.rKey, queueEventOnly: true);
            root.AutomaticSimulation = true;
            yield return null;
            input.Release(keyboard.rKey, queueEventOnly: true);
            yield return null;
            root.AutomaticSimulation = false;
            Assert.That(root.Hero.Pistol.IsReloading, Is.True, "R must still reload after victory.");
            int reloadSpawns = root.Projectiles.SpawnCount;
            Assert.That(root.Hero.RequestPistolShot(), Is.True);
            root.Tick(CombatTestRoot.SimulationStep);
            Assert.That(root.Projectiles.SpawnCount, Is.EqualTo(reloadSpawns), "A winner cannot fire during reload.");
            Assert.That(root.Hero.Pistol.Rounds, Is.EqualTo(rounds));
            root.Tick(.9f);
            float progress = root.Hero.Pistol.ReloadProgress;
            Assert.That(progress, Is.GreaterThan(0f));
            yield return CapturePistolNearViews("winner-reload");
            Assert.That(root.PauseMenu.Open(), Is.True);
            root.Tick(.8f);
            Assert.That(root.Hero.Pistol.ReloadProgress, Is.EqualTo(progress));
            Assert.That(root.PauseMenu.Cancel(), Is.True);
            yield return WaitFor(() => GameInput.CanRead(GameInputContext.Gameplay), "Pause did not release the pistol winner.");
            root.Tick(1.2f);
            Assert.That(root.Hero.Pistol.Rounds, Is.EqualTo(8));

            root.AutomaticSimulation = true;
            input.Press(mouse.rightButton, queueEventOnly: true);
            yield return null;
            Assert.That(root.CameraFollow.FreeAimActive, Is.True, "The winner must retain mouse aiming.");
            float yaw = root.CameraFollow.Camera.transform.eulerAngles.y;
            input.Set(mouse.delta, new Vector2(80f, -10f), queueEventOnly: true);
            yield return null;
            Assert.That(Mathf.DeltaAngle(yaw, root.CameraFollow.Camera.transform.eulerAngles.y), Is.EqualTo(12.8f).Within(.1f));
            root.Tick(.6f);
            root.AutomaticSimulation = false;
            Assert.That(root.Hero.Pistol.IsAiming, Is.True);
            Assert.That(root.Hero.PistolSupportError, Is.LessThan(.02f), "The winner's left palm must support the held pistol.");
            yield return CapturePistolNearViews("winner-aim");
            root.AutomaticSimulation = true;
            int spawned = root.Projectiles.SpawnCount;
            input.Press(mouse.leftButton, queueEventOnly: true);
            yield return null;
            root.AutomaticSimulation = false;
            Assert.That(root.Hero.Pistol.Rounds, Is.EqualTo(7));
            Assert.That(root.Projectiles.SpawnCount, Is.EqualTo(spawned + 1));
            Assert.That(root.Projectiles.ActiveCount, Is.EqualTo(1));
            Vector3 bullet = root.Projectiles.LastPosition;
            root.Tick(CombatTestRoot.SimulationStep);
            Assert.That(root.Projectiles.ActiveCount, Is.EqualTo(1), "Finished-round ticks cannot clear a new bullet.");
            Assert.That(Vector3.Distance(bullet, root.Projectiles.LastPosition), Is.GreaterThan(1f));
            root.Tick(.15f);
            Assert.That(root.RoundFinished, Is.True);
            Assert.That(root.Opponent.State.Health, Is.Zero, "Free shooting cannot revive or restart the defeated opponent.");
            input.Release(mouse.leftButton, queueEventOnly: true);
            root.AutomaticSimulation = true;
            yield return null;
            yield return VerifyMouseAimAtNearbyFloor(input, mouse);
            root.AutomaticSimulation = true;
            input.Release(mouse.rightButton, queueEventOnly: true);
            yield return null;
            root.AutomaticSimulation = false;
            root.Tick(.4f);
            for (int frame = 0; frame < 24; frame++) yield return null;
            AssertPistolOrdinaryIdle();
            root.ResetRound();
            Assert.That(root.RoundFinished, Is.False);
            Assert.That(root.Hero.Pistol.Rounds, Is.EqualTo(8));
            Assert.That(root.Projectiles.ActiveCount, Is.Zero);
        }

        private void AssertPistolOrdinaryIdle()
        {
            var visual = (Player3DCharacterPresentation)root.Player.Visual;
            visual.ReapplyLatePresentationPose();
            Assert.That(visual.OwnsClip(root.Hero), Is.False, "The ordinary presentation owns the idle body.");
            Assert.That(visual.OwnsCarryPose(root.Hero), Is.True);
            Assert.That(visual.CurrentLocomotionState, Is.EqualTo(Player3DLocomotionState.Idle));
            Assert.That(root.Hero.CombatFocused || root.Hero.Pistol.AimRequested || root.Hero.Pistol.ReloadPending, Is.False);
            var hands = root.Hero.GetComponentInChildren<NpcHandPose>();
            Assert.That(Vector3.Distance(root.Hero.Weapon.transform.position, hands.CylinderCentre(false)), Is.LessThan(.001f));
            Assert.That(Vector3.Angle(root.Hero.Weapon.transform.up, hands.CylinderAxis(false)), Is.LessThan(.1f),
                "The pistol's handle must follow the ordinary right palm orientation.");
            Assert.That(hands.RightGripWeight, Is.EqualTo(1f));
            Assert.That(hands.LeftGripWeight, Is.Zero);

            var bones = new List<Transform> { visual.Registry.Anchors.Pelvis, visual.Registry.Anchors.Spine, visual.Registry.Anchors.Chest };
            foreach (string joint in new[] { "upper_arm.L", "forearm.L", "hand.L", "upper_arm.R", "forearm.R", "hand.R" })
                bones.Add(CityPedestrianHandProps.FindSocket(root.Hero.DamageRigRoot, joint));
            var actual = new Pose[bones.Count];
            for (int index = 0; index < bones.Count; index++)
            {
                Assert.That(bones[index], Is.Not.Null, "Ordinary idle must expose both arms and the torso.");
                actual[index] = new Pose(bones[index].localPosition, bones[index].localRotation);
            }

            // Save the visible candidate first. Removing only the carry layer
            // then samples the shared ordinary graph at the exact same clock,
            // including its idle breath, rather than comparing to a rigid pose.
            Assert.That(visual.UpdateCarryPose(root.Hero, 0f, 0f), Is.True);
            visual.ReapplyLatePresentationPose();
            for (int index = 0; index < bones.Count; index++)
            {
                Transform bone = bones[index];
                Assert.That(Vector3.Distance(actual[index].position, bone.localPosition), Is.LessThan(.0005f),
                    bone.name + ": an unaimed pistol must retain the ordinary idle joint position.");
                Assert.That(Quaternion.Angle(actual[index].rotation, bone.localRotation), Is.LessThan(.1f),
                    bone.name + ": an unaimed pistol must retain the ordinary idle joint rotation.");
            }
        }

        [System.Serializable]
        private sealed class PistolJournalRecord
        {
            public string @event;
            public PistolJournalData data;
        }

        [System.Serializable]
        private sealed class PistolJournalData
        {
            public int actor;
            public int request;
            public int rounds;
            public string grip;
            public string reason;
            public float aim_error_degrees;
        }

        private static void AssertPistolJournalSnapshots(string folder, string session)
        {
            bool heroState = false, heroPresentation = false, opponentArm = false, opponentGrip = false;
            bool pistolState = false;
            var requests = new HashSet<int>();
            var terminals = new Dictionary<int, int>();
            var rejectionReasons = new HashSet<string>();
            int results = 0;
            foreach (string path in Directory.GetFiles(folder, "duel.ndjson", SearchOption.AllDirectories))
            {
                if (!Path.GetDirectoryName(path).Contains(session)) continue;
                foreach (string line in File.ReadAllLines(path))
                {
                    PistolJournalRecord record = JsonUtility.FromJson<PistolJournalRecord>(line);
                    if (record.@event == "round_result") results++;
                    if (record.data.actor == 1)
                    {
                        Assert.That(record.@event, Is.Not.EqualTo("arm_snapshot").And.Not.EqualTo("grip_snapshot"),
                            "A pistol has no crowbar support solver to measure.");
                        heroState |= record.@event == "state";
                        if (record.@event == "pistol_state")
                        {
                            pistolState = true;
                            Assert.That(record.data.rounds, Is.InRange(0, 8));
                        }
                        if (record.@event == "pistol_shot_requested")
                        {
                            Assert.That(record.data.request, Is.GreaterThan(0));
                            Assert.That(requests.Add(record.data.request), Is.True, "Every trigger needs its own diagnostic request.");
                        }
                        if (record.@event is "pistol_fired" or "pistol_shot_rejected")
                        {
                            Assert.That(record.data.request, Is.GreaterThan(0));
                            terminals.TryGetValue(record.data.request, out int count);
                            terminals[record.data.request] = count + 1;
                            if (record.@event == "pistol_shot_rejected")
                            {
                                Assert.That(record.data.reason, Is.Not.Null.And.Not.Empty);
                                rejectionReasons.Add(record.data.reason);
                            }
                            else Assert.That(record.data.aim_error_degrees, Is.LessThanOrEqualTo(CombatActor.MaximumPistolAimErrorDegrees));
                        }
                        if (record.@event == "presentation")
                        {
                            heroPresentation = true;
                            Assert.That(record.data.grip, Is.EqualTo("None"));
                        }
                    }
                    if (record.data.actor == 2)
                    {
                        opponentArm |= record.@event == "arm_snapshot";
                        opponentGrip |= record.@event == "grip_snapshot";
                    }
                }
            }
            Assert.That(heroState && heroPresentation && opponentArm && opponentGrip, Is.True,
                "The same journal must retain pistol state/pose and the opponent's crowbar measurements.");
            Assert.That(pistolState, Is.True, "Pistol snapshots must expose the state behind accepted and rejected triggers.");
            Assert.That(requests, Is.Not.Empty);
            CollectionAssert.AreEquivalent(requests, terminals.Keys, "Every requested trigger must finish with a shot or a rejection.");
            foreach (int request in requests)
                Assert.That(terminals[request], Is.EqualTo(1), $"Trigger {request} must have exactly one terminal outcome.");
            foreach (string reason in new[] { "raising", "cooldown", "reloading", "aim_unaligned", "muzzle_blocked" })
                Assert.That(rejectionReasons, Does.Contain(reason), "The deliberately rejected trigger must retain its exact reason.");
            Assert.That(results, Is.EqualTo(1), "Post-victory input cannot publish the duel result again.");
        }

        private IEnumerator AwaitSelectedCombatRange()
        {
            yield return WaitFor(() =>
            {
                root = Object.FindAnyObjectByType<CombatTestRoot>();
                return root != null && root.IsInitialized && !SceneTransitionService.IsTransitioning &&
                    GameInput.CanRead(GameInputContext.Gameplay);
            }, "The selected combat loadout did not initialize.");
            root.AutomaticSimulation = false;
        }

        private void CapturePistolHandContact(Camera camera, string name)
        {
            ((Player3DCharacterPresentation)root.Player.Visual).ReapplyLatePresentationPose();
            var hands = root.Hero.GetComponentInChildren<NpcHandPose>();
            Transform grip = CombatPistolAssetProvider.FindAnchor(root.Hero.Weapon, "Grip");
            Assert.That(Vector3.Distance(grip.position, hands.CylinderCentre(false)), Is.LessThan(.001f));
            Assert.That(hands.RightGripWeight, Is.EqualTo(1f));
            foreach (NpcHandPose.HandBinding binding in hands.Hands)
                if (!binding.IsLeft)
                    foreach (SkinnedMeshRenderer skin in binding.Renderers)
                        Assert.That(skin.GetBlendShapeWeight(skin.sharedMesh.GetBlendShapeIndex(hands.ShapeName)), Is.EqualTo(100f));
                else if (root.Hero.Pistol.IsAiming)
                {
                    Assert.That(root.Hero.PistolSupportError, Is.LessThan(.02f), "The left hand must keep physical support at the pistol.");
                    float expectedClosure = CombatPistolAssetProvider.SupportGripWeight * (1f - .12f * root.Hero.FirearmShotReaction);
                    Assert.That(hands.LeftGripWeight, Is.EqualTo(expectedClosure).Within(.001f));
                    foreach (SkinnedMeshRenderer skin in binding.Renderers)
                        Assert.That(skin.GetBlendShapeWeight(skin.sharedMesh.GetBlendShapeIndex(hands.ShapeName)),
                            Is.EqualTo(hands.LeftGripWeight * 100f).Within(.001f));
                }
            if (root.Hero.Pistol.IsAiming && !root.Hero.Pistol.IsReloading)
            {
                AssertPistolWrist(name, 35f);
                AssertPistolWrist(name, 45f, true);
                AssertPistolHandsClear(name);
                AssertPistolArmsClearBody(name);
            }
            string path = Path.Combine(Directory.GetCurrentDirectory(), "Captures", SceneIds.CombatTest, name + ".png");
            LogAssert.Expect(LogType.Log, "Area capture wrote " + path);
            AreaCaptureFixture.CaptureCurrentCamera(camera, SceneIds.CombatTest, name);
            Assert.That(Vector3.Distance(grip.position, hands.CylinderCentre(false)), Is.LessThan(.001f));
        }

        private IEnumerator VerifyPistolSurfaceImpacts()
        {
            GameObject obstacle = null;
            try
            {
                // A 15 mm collider is crossed within a single 120 Hz step. A sampled
                // end-position overlap would miss it; the projectile must sweep its path.
                root.ResetRound();
                AssertPistolWoundsReset();
                PlacePair(6f);
                obstacle = CreatePistolSurfaceObstacle();
                var surfaceEffects = root.Projectiles.SurfaceEffects;
                Assert.That(surfaceEffects.HoleCount + surfaceEffects.ActiveParticleCount + surfaceEffects.EmissionCount, Is.Zero,
                    "Round reset removes the previous surface presentation.");
                Physics.SyncTransforms();
                Assert.That(root.Projectiles.TrySpawn(root.Hero, new Vector3(-2f, 1.1f, -2f),
                    Vector3.right * 250f, root.Hero.Pistol.ShotSequence), Is.True);
                root.Tick(CombatTestRoot.SimulationStep);
                Assert.That(root.Projectiles.ImpactCount, Is.EqualTo(1));
                Assert.That(root.Projectiles.ActiveCount, Is.Zero);
                Assert.That(Mathf.Abs(root.Projectiles.LastImpactPoint.x), Is.LessThan(.025f));
                Assert.That(root.Opponent.ReceivedImpactCount, Is.Zero, "A world contact cannot damage the unrelated opponent.");
                Assert.That(root.Projectiles.VisibleTrailCount, Is.EqualTo(1));
                Assert.That(Vector3.Distance(root.Projectiles.LastTrailEnd, root.Projectiles.LastImpactPoint), Is.LessThan(.001f),
                    "The visible streak ends at the first actual surface rather than crossing the wall.");
                Assert.That(surfaceEffects.EmissionCount, Is.EqualTo(1), "One swept contact emits one world impact.");
                Assert.That(surfaceEffects.ActiveParticleCount, Is.GreaterThan(0), "The contact must have a visible impact burst.");
                Assert.That(surfaceEffects.HoleCount, Is.EqualTo(1), "The contacted concrete keeps a bullet hole.");
                Assert.That(surfaceEffects.TryGetHole(0, out Vector3 wallHolePoint, out Vector3 wallHoleNormal), Is.True);
                Assert.That(Vector3.Distance(wallHolePoint, root.Projectiles.LastImpactPoint), Is.LessThan(.02f));
                Assert.That(Vector3.Dot(wallHoleNormal, Vector3.left), Is.GreaterThan(.99f),
                    "The wall hole must face the struck left surface rather than the camera or world up.");
                root.Tick(.04f);
                CapturePistolSurfaceImpact("pistol-world-wall-contact", wallHolePoint, wallHoleNormal);
                int pausedTrails = root.Projectiles.VisibleTrailCount;
                int pausedParticles = surfaceEffects.ActiveParticleCount;
                float pausedSurfaceSeconds = surfaceEffects.SimulationSeconds;
                Assert.That(root.PauseMenu.Open(), Is.True);
                root.Tick(.2f);
                for (int frame = 0; frame < 8; frame++) yield return null;
                Assert.That(root.Projectiles.VisibleTrailCount, Is.EqualTo(pausedTrails), "Pause freezes retained flight streaks.");
                Assert.That(surfaceEffects.ActiveParticleCount, Is.EqualTo(pausedParticles), "Pause freezes the world impact burst.");
                Assert.That(surfaceEffects.SimulationSeconds, Is.EqualTo(pausedSurfaceSeconds).Within(.0001f));
                Assert.That(surfaceEffects.HoleCount, Is.EqualTo(1), "Pause must retain the surface hole.");
                Assert.That(root.PauseMenu.Cancel(), Is.True);
                yield return WaitFor(() => GameInput.CanRead(GameInputContext.Gameplay), "Pause did not release the bullet trail.");
                for (int frame = 0; frame < 10; frame++) yield return null;
                Assert.That(root.Projectiles.VisibleTrailCount, Is.Zero, "The completed streak must fade without another simulation tick.");
                root.Tick(.5f);
                Assert.That(surfaceEffects.ActiveParticleCount, Is.Zero, "The brief contact burst expires on the live simulation clock.");
                Assert.That(surfaceEffects.HoleCount, Is.EqualTo(1), "The bullet hole persists after its contact burst has gone.");
                CapturePistolSurfaceImpact("pistol-world-wall-persistent", wallHolePoint, wallHoleNormal);
                Vector3 localHolePoint = obstacle.transform.InverseTransformPoint(wallHolePoint);
                Vector3 localHoleNormal = obstacle.transform.InverseTransformDirection(wallHoleNormal);
                obstacle.transform.position += new Vector3(.35f, .15f, .2f);
                obstacle.transform.rotation = Quaternion.Euler(0f, 45f, 0f);
                Physics.SyncTransforms();
                root.Tick(CombatTestRoot.SimulationStep);
                Assert.That(surfaceEffects.TryGetHole(0, out Vector3 movedHolePoint, out Vector3 movedHoleNormal), Is.True);
                Assert.That(Vector3.Distance(movedHolePoint, obstacle.transform.TransformPoint(localHolePoint)), Is.LessThan(.001f),
                    "The hole follows the same contacted object when it moves.");
                Assert.That(Vector3.Dot(movedHoleNormal, obstacle.transform.TransformDirection(localHoleNormal)), Is.GreaterThan(.999f),
                    "The hole's surface direction follows the object's rotation.");
                Assert.That(surfaceEffects.EmissionCount, Is.EqualTo(1), "Presentation updates cannot emit another impact.");
                Object.DestroyImmediate(obstacle);
                obstacle = null;
                root.Tick(CombatTestRoot.SimulationStep);
                Assert.That(surfaceEffects.HoleCount, Is.Zero, "Removing the contacted object also removes its retained hole.");

                Assert.That(root.Projectiles.TrySpawn(root.Hero, new Vector3(-2.35f, .8f, -2.35f),
                    Vector3.down * CombatProjectilePool.MuzzleSpeed, root.Hero.Pistol.ShotSequence), Is.True);
                root.Tick(CombatTestRoot.SimulationStep);
                Assert.That(surfaceEffects.EmissionCount, Is.EqualTo(2));
                Assert.That(surfaceEffects.HoleCount, Is.EqualTo(1));
                Assert.That(surfaceEffects.ActiveParticleCount, Is.GreaterThan(0));
                Assert.That(surfaceEffects.TryGetHole(0, out Vector3 floorHolePoint, out Vector3 floorHoleNormal), Is.True);
                Assert.That(Mathf.Abs(floorHolePoint.y), Is.LessThan(.02f));
                Assert.That(Vector3.Dot(floorHoleNormal, Vector3.up), Is.GreaterThan(.99f),
                    "The authored floor uses its own upward contact normal.");
                Assert.That(root.Opponent.ReceivedImpactCount, Is.Zero);
                root.Tick(.04f);
                CapturePistolSurfaceImpact("pistol-world-floor-contact", floorHolePoint, floorHoleNormal);

                root.ResetRound();
                Assert.That(surfaceEffects.HoleCount + surfaceEffects.ActiveParticleCount + surfaceEffects.EmissionCount, Is.Zero,
                    "Round reset clears both persistent holes and any live surface impact burst.");
            }
            finally
            {
                if (obstacle != null) Object.DestroyImmediate(obstacle);
            }
        }

        private GameObject CreatePistolSurfaceObstacle()
        {
            MeshFilter floor = null;
            foreach (MeshFilter mesh in root.GetComponentsInChildren<MeshFilter>())
                if (mesh.name.StartsWith("Collision_Floor", System.StringComparison.Ordinal)) { floor = mesh; break; }
            Assert.That(floor, Is.Not.Null, "The test reuses the arena's authored concrete mesh.");
            var obstacle = new GameObject("Test bullet obstacle");
            obstacle.transform.position = new Vector3(0f, 1.1f, -2f);
            Vector3 size = new Vector3(.015f, 1f, 1f);
            obstacle.AddComponent<BoxCollider>().size = size;
            var surface = new GameObject("Test concrete surface");
            surface.transform.SetParent(obstacle.transform, false);
            surface.AddComponent<MeshFilter>().sharedMesh = floor.sharedMesh;
            surface.AddComponent<MeshRenderer>().sharedMaterial = floor.GetComponent<MeshRenderer>().sharedMaterial;
            Bounds bounds = floor.sharedMesh.bounds;
            Vector3 scale = new Vector3(size.x / bounds.size.x, size.y / bounds.size.y, size.z / bounds.size.z);
            surface.transform.localScale = scale;
            surface.transform.localPosition = -Vector3.Scale(bounds.center, scale);
            return obstacle;
        }

        private void CapturePistolSurfaceImpact(string name, Vector3 point, Vector3 normal)
        {
            Camera camera = root.CameraFollow.Camera;
            Vector3 originalPosition = camera.transform.position;
            Quaternion originalRotation = camera.transform.rotation;
            float originalFieldOfView = camera.fieldOfView, originalNearPlane = camera.nearClipPlane;
            bool followEnabled = root.CameraFollow.enabled;
            try
            {
                root.CameraFollow.enabled = false;
                Vector3 up = Vector3.ProjectOnPlane(Mathf.Abs(normal.y) > .9f ? Vector3.forward : Vector3.up, normal).normalized;
                Vector3 side = Vector3.Cross(normal, up).normalized;
                Vector3 eye = point + normal * .48f + side * .07f;
                camera.fieldOfView = 42f;
                camera.nearClipPlane = .015f;
                camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(point - eye, up));
                string path = Path.Combine(Directory.GetCurrentDirectory(), "Captures", SceneIds.CombatTest, name + ".png");
                LogAssert.Expect(LogType.Log, "Area capture wrote " + path);
                AreaCaptureFixture.CaptureCurrentCamera(camera, SceneIds.CombatTest, name);
            }
            finally
            {
                root.CameraFollow.enabled = followEnabled;
                camera.fieldOfView = originalFieldOfView;
                camera.nearClipPlane = originalNearPlane;
                camera.transform.SetPositionAndRotation(originalPosition, originalRotation);
            }
        }

        private IEnumerator CapturePistolWoundNearView(CombatActor actor, string name, int index = 0)
        {
            Camera camera = root.CameraFollow.Camera;
            Vector3 originalPosition = camera.transform.position;
            Quaternion originalRotation = camera.transform.rotation;
            float originalFieldOfView = camera.fieldOfView, originalNearPlane = camera.nearClipPlane;
            bool followEnabled = root.CameraFollow.enabled;
            try
            {
                root.CameraFollow.enabled = false;
                yield return null;
                Vector3 point, direction;
                bool fracturedHead = index == 0 && root.HeadEffects.DetachedSectorCountFor(actor) > 0;
                if (fracturedHead)
                {
                    Transform head = root.HeadEffects.HeadFrameFor(actor);
                    Assert.That(head, Is.Not.Null, "The surviving cut follows the original physical head bone.");
                    if (!root.HeadEffects.TryGetRetainedTarget(actor, out point)) point = head.position;
                    direction = (point - head.position).normalized;
                    if (direction.sqrMagnitude < .9f) direction = Vector3.up;
                    Assert.That(root.HeadEffects.BrainFragmentCountFor(actor), Is.GreaterThan(0));
                    foreach (SkinnedMeshRenderer skin in actor.DamageRigRoot.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                        if (CombatHeadDestruction.IsSuppressed(skin))
                            Assert.That(skin.enabled, Is.False, "The destroyed original head does not draw over its surviving cut.");
                }
                else
                {
                    Assert.That(root.BloodEffects.TryGetProjectileWound(actor, index, out point, out direction), Is.True,
                        "The close view uses the wound's current skinned surface after any ragdoll movement.");
                    bool visibleSkin = false;
                    foreach (SkinnedMeshRenderer skin in actor.DamageRigRoot.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                    {
                        if (!skin.name.StartsWith("Projectile Wounds__", System.StringComparison.Ordinal) || !skin.enabled) continue;
                        visibleSkin = true;
                        Assert.That(skin.sharedMesh, Is.Not.Null);
                        Assert.That(skin.sharedMesh.vertexCount, Is.GreaterThan(0));
                        Assert.That(skin.bones, Is.Not.Empty);
                        foreach (Transform bone in skin.bones)
                            Assert.That(bone != null && bone.IsChildOf(actor.DamageRigRoot), Is.True,
                                "The hole must deform with the original actor rather than a detached proxy.");
                    }
                    Assert.That(visibleSkin, Is.True, "The persistent wound has a live visible skinned overlay.");
                }
                Assert.That(direction.sqrMagnitude, Is.GreaterThan(.9f));
                Vector3 normal = direction.normalized;
                Vector3 side = Vector3.Cross(normal, Mathf.Abs(normal.y) > .9f ? Vector3.forward : Vector3.up).normalized;
                Vector3 eye = point + normal * .42f + side * .07f;
                Vector3 cameraUp = Vector3.ProjectOnPlane(Mathf.Abs(normal.y) > .9f ? Vector3.forward : Vector3.up, normal).normalized;
                camera.fieldOfView = 34f;
                camera.nearClipPlane = .015f;
                camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(point - eye, cameraUp));
                string path = Path.Combine(Directory.GetCurrentDirectory(), "Captures", SceneIds.CombatTest, name + ".png");
                LogAssert.Expect(LogType.Log, "Area capture wrote " + path);
                AreaCaptureFixture.CaptureCurrentCamera(camera, SceneIds.CombatTest, name);
            }
            finally
            {
                root.CameraFollow.enabled = followEnabled;
                camera.fieldOfView = originalFieldOfView;
                camera.nearClipPlane = originalNearPlane;
                camera.transform.SetPositionAndRotation(originalPosition, originalRotation);
            }
        }

        private IEnumerator CapturePistolNearViews(string action)
        {
            Camera camera = root.CameraFollow.Camera;
            Transform actor = root.Hero.transform;
            Vector3 originalPosition = camera.transform.position;
            Quaternion originalRotation = camera.transform.rotation;
            float originalFieldOfView = camera.fieldOfView;
            bool followEnabled = root.CameraFollow.enabled;
            Vector3 target = root.Hero.Ragdoll.PhysicsController.ChestBody.position + actor.forward * .15f + actor.up * .06f;
            try
            {
                root.CameraFollow.enabled = false;
                camera.fieldOfView = 45f;
                Vector3 front = actor.position + actor.forward * 1.9f + actor.up * 1.45f;
                camera.transform.SetPositionAndRotation(front, Quaternion.LookRotation(target - front, actor.up));
                yield return null;
                CapturePistolHandContact(camera, "pistol-" + action + "-front");
                Vector3 side = actor.position + actor.right * 1.7f + actor.forward * .25f + actor.up * 1.45f;
                camera.transform.SetPositionAndRotation(side, Quaternion.LookRotation(target - side, actor.up));
                yield return null;
                CapturePistolHandContact(camera, "pistol-" + action + "-side");
                if (root.Hero.Pistol.IsAiming && !root.Hero.Pistol.IsReloading)
                {
                    Vector3 hands = CombatPistolAssetProvider.FindAnchor(root.Hero.Weapon, "Grip").position;
                    Vector3 eye = hands + actor.forward * .6f + actor.right * .28f + actor.up * .16f;
                    camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(hands - eye, actor.up));
                    yield return null;
                    CapturePistolHandContact(camera, "pistol-" + action + "-hands");
                }
            }
            finally
            {
                root.CameraFollow.enabled = followEnabled;
                camera.fieldOfView = originalFieldOfView;
                camera.transform.SetPositionAndRotation(originalPosition, originalRotation);
            }
        }
    }

    // CameraFollow runs at order 100. Sample after its real LateUpdate;
    // WaitForEndOfFrame does not resume reliably in batch-mode tests.
    [DefaultExecutionOrder(20000)]
    public sealed class PistolCameraContinuityProbe : MonoBehaviour
    {
        public System.Action Sample;
        public int CompletedFrame { get; private set; } = -1;
        private void LateUpdate()
        {
            CompletedFrame = Time.frameCount;
            Sample?.Invoke();
        }
    }
}
