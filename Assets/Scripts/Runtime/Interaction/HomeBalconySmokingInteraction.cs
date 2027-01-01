using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace BarPromenade
{
    /// <summary>
    /// Owns the modal balcony-smoking vignette: docking, clip playback,
    /// queued safe-frame exit, mouth-synchronized exhale smoke, drifting
    /// camera push-in and the scene-local music fade.
    /// </summary>
    [DefaultExecutionOrder(260)]
    [DisallowMultipleComponent]
    public sealed partial class HomeBalconySmokingInteraction :
        MonoBehaviour,
        IInteractable, IAlternateInteraction
    {
        public const string SmokePromptKey =
            "interaction.home_railing";
        internal RidgeRailInteraction Rail { get; private set; }
        IInteractable IAlternateInteraction.Alternate => Rail;
        public const string StopSmokingPromptKey =
            "interaction.stop_smoking";
        public const float ExitInputDebounceSeconds = 0.12f;

        public const int CigaretteRevealEnterLocalFrame = 11;
        private const int CigarettePinchEnterLocalFrame = 29;
        public const int CigaretteHideExitLocalFrame = 8;
        public const float CigaretteGripBlendFrames = 3f;
        internal const float MaximumLookYaw = 8f;
        internal const float MaximumLookPitch = 5f;
        private const float LookDegreesPerPixel = .12f;
        private const float LookResponse = 18f;
        internal const float CigaretteBaseY = -.005f;
        internal const float CigaretteFilterLength = .020f;
        internal const float CigarettePaperLength = .064f;
        internal const float CigaretteStubPaperLength = .004f;
        internal const float CigaretteDiameter = .008f;
        internal const float CigaretteEmberLength = .004f;
        private const float FreshAshLength = .001f;

        private readonly BarMinigameModalLock modalLock =
            new BarMinigameModalLock();

        private HomeInteriorRoot home;
        private HomeBalconySmokingPlan plan;
        private PlayerAnimatedInteractionDefinition definition;
        private PlayerAnimatedInteractionController controller;
        private HomeSmokingMusicPlayer music;
        private HomeBalconySmokingTimeline timeline;
        private Transform playerRoot;
        private Vector3 cameraStartPosition;
        private Quaternion cameraStartRotation;
        private float cameraStartFieldOfView;
        private Vector3 cameraControlPosition;
        private Vector2 targetLook;
        private Vector2 cameraLook;
        private bool ownsLookCursor;
        private int lookResumeFrame;
        private bool ownsInteraction;
        private bool exitQueued;
        private bool exitInputArmed;
        private float exitInputArmTime;
        private bool cameraPathCaptured;
        private Func<bool> exitPromptAction;
        private GameObject cigaretteProp;
        private Transform cigarettePaper;
        private Transform cigaretteEmber;
        private Transform cigaretteAsh;
        private Vector3 paperMetreScale;
        private Vector3 ashMetreScale;
        private float displayedBurnProgress;
        private float burnProgressAtAshFlick;
        private HomeBalconySmokingExhaleEffect exhaleEffect;
        private NpcHandPose handPose;
        private bool ownsSmokingGrip;
        private float cigaretteGripWeight;

        public bool IsInitialized { get; private set; }
        public bool OwnsInteraction => ownsInteraction;
        public bool ExitQueued => exitQueued;
        public HomeBalconySmokingPlan Plan => plan;
        public HomeBalconySmokingTimeline Timeline => timeline;
        public PlayerAnimatedInteractionDefinition Definition =>
            definition;
        public GameObject CigaretteProp => cigaretteProp;
        public NpcHandPose HandPose => handPose;
        public float CigaretteGripWeight => cigaretteGripWeight;
        public HomeBalconySmokingExhaleEffect ExhaleEffect =>
            exhaleEffect;
        public string PromptKey
        {
            get
            {
                if (!ownsInteraction)
                {
                    return GameInputDevice.UsingGamepad ? "interaction.smoke" : SmokePromptKey;
                }

                return exitQueued ||
                       controller == null ||
                       controller.Phase ==
                       PlayerAnimatedInteractionPhase.Positioning ||
                       controller.Phase ==
                       PlayerAnimatedInteractionPhase.Exiting
                    ? string.Empty
                    : StopSmokingPromptKey;
            }
        }

        public Vector3 InteractionPosition =>
            home != null && plan != null
                ? home.transform.TransformPoint(
                    plan.DockRootPosition)
                : transform.position;

        public void Initialize(
            HomeInteriorRoot homeRoot,
            HomeBalconySmokingPlan smokingPlan,
            HomeSmokingMusicPlayer musicPlayer)
        {
            if (homeRoot == null)
            {
                throw new ArgumentNullException(nameof(homeRoot));
            }

            if (smokingPlan == null)
            {
                throw new ArgumentNullException(nameof(smokingPlan));
            }

            ValidateHome(homeRoot);
            CancelOwnedInteraction();
            if (controller != null)
            {
                controller.PhaseChanged -=
                    HandleAnimatedPhaseChanged;
            }

            home = homeRoot;
            plan = smokingPlan;
            controller = home.AnimatedInteraction;
            music = musicPlayer;
            playerRoot = home.Player.GameObject.transform;
            definition = plan.CreateAnimationDefinition();
            RebuildSmokingPresentation();
            timeline = new HomeBalconySmokingTimeline();
            exitPromptAction = RequestExit;
            controller.PhaseChanged +=
                HandleAnimatedPhaseChanged;
            if (!Rail)
            {
                // Leave the south hand clear of the ashtray. This is the
                // same measured stance and hand separation as the ridge.
                Vector3 top = plan.AshtrayPosition + Vector3.forward * .52f;
                Vector3 feet = new Vector3(top.x - .53f, 0f, top.z);
                Rail = RidgeRailInteraction.Place(transform, home.transform.TransformPoint(feet),
                    home.transform.right, home.transform.TransformPoint(top));
            }
            Rail.BindBalcony(home);
            IsInitialized = true;
        }

        public bool CanInteract(PlayerInteractor interactor)
        {
            if (!IsInitialized ||
                !isActiveAndEnabled ||
                interactor == null ||
                interactor != home.Player.Interactor ||
                ownsInteraction ||
                SceneTransitionService.IsTransitioning ||
                BarMinigameModalLock.IsAnyLocked ||
                controller == null ||
                !controller.IsInitialized ||
                !controller.isActiveAndEnabled ||
                controller.IsActive ||
                exhaleEffect == null ||
                !exhaleEffect.IsInitialized ||
                !exhaleEffect.isActiveAndEnabled ||
                playerRoot == null ||
                handPose == null ||
                !handPose.isActiveAndEnabled)
            {
                return false;
            }

            Vector3 localRootPosition =
                home.transform.InverseTransformPoint(
                    playerRoot.position);
            return plan.CanInteractAt(localRootPosition);
        }

        public void Interact(PlayerInteractor interactor)
        {
            if (CanInteract(interactor))
            {
                BeginInteraction();
            }
        }

        public bool BeginInteraction()
        {
            PlayerInteractor interactor =
                home != null ? home.Player.Interactor : null;
            if (!CanInteract(interactor) ||
                !modalLock.TryCaptureAndDisable(
                    interactor,
                    home.CameraFollow,
                    home.IntoxicationHud,
                    BarMinigameModalLockOptions.Fullscreen))
            {
                return false;
            }

            Vector3 previousPosition = playerRoot.position;
            Quaternion previousRotation = playerRoot.rotation;
            try
            {
                ownsSmokingGrip = handPose.TryCaptureGrip(this, false, NpcHandGripKind.Cigarette);
                if (!ownsSmokingGrip || !handPose.TryCaptureGrip(this, true, NpcHandGripKind.Cylindrical))
                {
                    RestoreFailedBegin(previousPosition, previousRotation);
                    return false;
                }
                cigaretteGripWeight = 0f;
                Vector3 entryRootWorldPosition =
                    home.transform.TransformPoint(
                        plan.EntryRootPosition);
                Quaternion entryWorldRotation =
                    home.transform.rotation *
                    plan.EntryRotation;
                Vector3 exitRootWorldPosition =
                    home.transform.TransformPoint(
                        plan.ExitRootPosition);
                Quaternion exitWorldRotation =
                    home.transform.rotation *
                    plan.ExitRotation;

                Vector3 actionHipWorld =
                    home.transform.TransformPoint(
                        plan.ActionHipPosition);
                ownsInteraction = true;
                exitQueued = false;
                exitInputArmed = false;
                if (!controller.BeginPositioned(
                        definition,
                        new PlayerAnimatedInteractionPose(
                            entryRootWorldPosition,
                            entryWorldRotation,
                            home.transform.TransformPoint(
                                plan.EntryHipPosition)),
                        actionHipWorld,
                        new PlayerAnimatedInteractionPose(
                            exitRootWorldPosition,
                            exitWorldRotation,
                            home.transform.TransformPoint(
                                plan.ExitHipPosition))))
                {
                    RestoreFailedBegin(
                        previousPosition,
                        previousRotation);
                    return false;
                }

                ApplyPresentation();
                return true;
            }
            catch
            {
                timeline?.Reset();
                controller?.CancelActiveInteraction();
                RestoreFailedBegin(
                    previousPosition,
                    previousRotation);
                throw;
            }
        }

        /// <summary>
        /// Accepts the second interaction immediately, but starts the exit
        /// clip only when the loop reaches a calm bridge frame.
        /// </summary>
        public bool RequestExit()
        {
            if (!ownsInteraction ||
                exitQueued ||
                controller == null ||
                (controller.Phase !=
                    PlayerAnimatedInteractionPhase.Entering &&
                 controller.Phase !=
                    PlayerAnimatedInteractionPhase.Looping))
            {
                return false;
            }

            exitQueued = true;
            ApplyPrompt();
            TryBeginSafeExit();
            return true;
        }

        private void Update()
        {
            if (!ownsInteraction)
            {
                return;
            }

            UpdateExitInputArm();
            if (exitInputArmed &&
                !exitQueued &&
                WasExitPressed())
            {
                RequestExit();
            }

            TryBeginSafeExit();
            RefreshCigaretteVisibility();
            RefreshSmokingGrip();
            timeline.Advance(controller != null && controller.IsWaitingForMouthAccess ? 0f : Time.deltaTime);
            RefreshCigaretteLength();
            if (!exitQueued && timeline.CigaretteBurnProgress >= 1f)
                RequestExit();
            UpdateSmokingBeats();
            UpdateCameraLook();
            ApplyPresentation();
        }

        private void LateUpdate()
        {
            if (ownsInteraction)
            {
                if (home.ExteriorAtmosphere != null)
                    exhaleEffect.ApplyBalconyWind(home.ExteriorAtmosphere.CurrentWindVelocity);
                RefreshSmokingGrip();
                ApplyLightingAndDrawContacts();
                ApplyAshFlick();
                ApplyCamera(timeline.CameraBlend);
            }
        }

        private void OnEnable()
        {
            if (Rail) Rail.enabled = true;
        }

        private void OnDisable()
        {
            if (Rail) Rail.enabled = false;
            CancelOwnedInteraction();
            ReleaseSmokingGrip();
            exhaleEffect?.StopAndClear();
        }

        private void OnDestroy()
        {
            CancelOwnedInteraction();
            if (controller != null)
            {
                controller.PhaseChanged -=
                    HandleAnimatedPhaseChanged;
            }

            exhaleEffect?.StopAndClear();
            ReleaseCigaretteProp();
            ReleaseLightingProps();
        }

        private void CaptureCameraPath()
        {
            PlayerCameraFollow cameraFollow = home.CameraFollow;
            cameraStartPosition =
                cameraFollow.FixedBasePosition;
            cameraStartRotation =
                cameraFollow.FixedBaseRotation;
            cameraStartFieldOfView =
                cameraFollow.FixedBaseFieldOfView;
            Vector3 cameraTargetPosition = home.transform.TransformPoint(plan.EvaluateCamera(0d).Position);
            cameraControlPosition = Vector3.Lerp(
                    cameraStartPosition,
                    cameraTargetPosition,
                    0.52f) +
                home.transform.up * 0.22f +
                cameraStartRotation * Vector3.right * 0.06f;
            cameraPathCaptured = true;
        }

        private void ApplyPresentation()
        {
            if (!ownsInteraction || timeline == null)
            {
                return;
            }

            ApplyCamera(timeline.CameraBlend);
            if (timeline.Phase ==
                PlayerAnimatedInteractionPhase.Exiting)
            {
                // Leaving the vignette is a music change like any other, so
                // the theme goes out through the shared rule instead of the
                // shorter camera-restore ramp.
                music?.BeginRuleFadeOut();
            }
            else
            {
                music?.ApplyNormalizedGain(timeline.MusicGain);
            }

            ApplyPrompt();
        }

        private void ApplyCamera(float blend)
        {
            if (!cameraPathCaptured ||
                timeline == null ||
                home?.CameraFollow == null)
            {
                return;
            }

            float amount = Mathf.Clamp01(blend);
            float remaining = 1f - amount;
            HomeBalconySmokingCameraPose shot = plan.EvaluateCamera(timeline.PresentationElapsedSeconds);
            Vector3 cameraTargetPosition = home.transform.TransformPoint(shot.Position);
            Quaternion cameraTargetRotation = home.transform.rotation * shot.Rotation;
            Vector3 basePosition =
                remaining * remaining * cameraStartPosition +
                2f * remaining * amount * cameraControlPosition +
                amount * amount * cameraTargetPosition;
            Quaternion baseRotation = Quaternion.Slerp(
                cameraStartRotation,
                cameraTargetRotation,
                amount);
            float ashFraming = AshFramingWeight();
            if (ashFraming > 0f)
            {
                // Keep the shot on the same side of the hero as the tray.
                // A tilt alone leaves the last flick behind the shoulder.
                Vector3 ashCamera = home.transform.TransformPoint(plan.EntryRootPosition + new Vector3(.18f, 1.53f, -.92f));
                basePosition = Vector3.Lerp(basePosition, ashCamera, ashFraming);
                Vector3 aboveAshtray = home.transform.TransformPoint(plan.AshtrayPosition) + home.transform.up * .15f;
                Quaternion ashRotation = Quaternion.LookRotation(aboveAshtray - basePosition, home.transform.up);
                baseRotation = Quaternion.Slerp(baseRotation, ashRotation, ashFraming);
            }
            HomeBalconySmokingCameraDriftSample drift =
                timeline.CameraDrift;
            Vector3 position =
                basePosition +
                baseRotation * drift.LocalPosition;
            Quaternion rotation =
                baseRotation *
                Quaternion.Euler(drift.LocalEulerAngles) *
                Quaternion.Euler(cameraLook.y * amount, cameraLook.x * amount, 0f);
            home.CameraFollow.SetFixedPose(
                position,
                rotation,
                Mathf.Lerp(
                    cameraStartFieldOfView,
                    HomeBalconySmokingPlan.CameraFieldOfView,
                    amount));
        }

        private void UpdateCameraLook()
        {
            Keyboard keys = Keyboard.current;
            bool pointer = keys != null && (keys.leftAltKey.isPressed || keys.rightAltKey.isPressed);
            bool canAdjustShot = timeline.Phase == PlayerAnimatedInteractionPhase.Entering ||
                timeline.Phase == PlayerAnimatedInteractionPhase.Looping;
            bool canLook = canAdjustShot && !pointer &&
                GameInput.CanRead(GameInputContext.Contextual) && GameCursor.ApplicationFocused;
            if (canLook != ownsLookCursor)
            {
                ownsLookCursor = canLook;
                if (canLook) GameCursor.Capture(this, CursorLockMode.Locked, false);
                else GameCursor.Release(this);
                // The cursor warp may reach the input system on the following frame.
                lookResumeFrame = Time.frameCount + 1;
            }
            if (ownsLookCursor && Time.frameCount > lookResumeFrame)
            {
                Vector2 delta = GameInput.ReadContextualMouseDelta() * LookDegreesPerPixel;
                targetLook.x = Mathf.Clamp(targetLook.x + delta.x, -MaximumLookYaw, MaximumLookYaw);
                targetLook.y = Mathf.Clamp(targetLook.y - delta.y, -MaximumLookPitch, MaximumLookPitch);
            }

            if (canAdjustShot)
                cameraLook = Vector2.Lerp(cameraLook, targetLook, 1f - Mathf.Exp(-LookResponse * Time.deltaTime));
        }

        private void ApplyPrompt()
        {
            if (home?.InteractionPrompt == null)
            {
                return;
            }

            bool showExit =
                ownsInteraction &&
                !exitQueued &&
                controller != null &&
                (controller.Phase ==
                    PlayerAnimatedInteractionPhase.Entering ||
                 controller.Phase ==
                    PlayerAnimatedInteractionPhase.Looping);
            home.InteractionPrompt.SetPrompt(
                showExit ? StopSmokingPromptKey : string.Empty,
                showExit ? exitPromptAction : null);
        }

        private void UpdateExitInputArm()
        {
            if (exitInputArmed ||
                Time.unscaledTime < exitInputArmTime ||
                IsExitHeld())
            {
                return;
            }

            exitInputArmed = true;
        }

        private bool TryBeginSafeExit()
        {
            if (!exitQueued ||
                controller == null ||
                controller.Phase !=
                    PlayerAnimatedInteractionPhase.Looping ||
                controller.IsNestedLoopActionActive ||
                TryGetAshFlick(out _, out _))
            {
                return false;
            }

            int localLoopFrame =
                controller.FrameIndex -
                definition.LoopStartFrame;
            return HomeBalconySmokingTimeline
                       .IsSafeExitLoopFrame(localLoopFrame) &&
                   controller.RequestExit();
        }

        private void HandleAnimatedPhaseChanged(
            PlayerAnimatedInteractionPhase phase)
        {
            if (!ownsInteraction)
            {
                return;
            }

            switch (phase)
            {
                case PlayerAnimatedInteractionPhase.Entering:
                    RefreshCigaretteVisibility();
                    exhaleEffect?.StopAndClear();
                    BeginAnimatedPresentation();
                    break;
                case PlayerAnimatedInteractionPhase.Looping:
                    RefreshCigaretteVisibility();
                    timeline.EnterLooping();
                    TryBeginSafeExit();
                    break;
                case PlayerAnimatedInteractionPhase.Exiting:
                    RefreshCigaretteVisibility();
                    exhaleEffect?.StopEmitting();
                    timeline.BeginExit();
                    ApplyPrompt();
                    break;
                case PlayerAnimatedInteractionPhase.Idle:
                    CompleteOwnedInteraction();
                    break;
            }
        }

        private void BeginAnimatedPresentation()
        {
            home.FixedCamera.ReapplyActiveShot();
            if (home.FixedCamera.ActiveShotKind !=
                HomeCameraShotKind.Balcony)
            {
                Debug.LogError(
                    "The smoking entry point must select the Home " +
                    "balcony camera shot.",
                    this);
                CancelOwnedInteraction();
                return;
            }

            CaptureCameraPath();
            if (!timeline.Begin())
            {
                Debug.LogError(
                    "The smoking presentation timeline could not begin.",
                    this);
                CancelOwnedInteraction();
                return;
            }

            exitInputArmed = false;
            exitInputArmTime =
                Time.unscaledTime +
                ExitInputDebounceSeconds;
            music?.BeginFromStart();
            ApplyPresentation();
        }

        private void CompleteOwnedInteraction()
        {
            if (!ownsInteraction)
            {
                return;
            }

            ownsInteraction = false;
            RestoreOwnedState();
        }

        private void CancelOwnedInteraction()
        {
            bool hadOwnership =
                ownsInteraction || modalLock.IsLocked || ownsSmokingGrip;
            if (!hadOwnership)
            {
                return;
            }

            ownsInteraction = false;
            controller?.CancelActiveInteraction();
            RestoreOwnedState();
        }

        private void RestoreOwnedState()
        {
            exitQueued = false;
            exitInputArmed = false;
            cameraPathCaptured = false;
            timeline?.Reset();
            SetCigaretteVisible(false);
            ResetLightingAndDraw();
            ResetAshFlick();
            burnProgressAtAshFlick = 0f;
            RefreshCigaretteLength(force: true);
            targetLook = cameraLook = Vector2.zero;
            if (ownsLookCursor) GameCursor.Release(this);
            ownsLookCursor = false;
            ReleaseSmokingGrip();
            exhaleEffect?.StopAndClear();
            music?.BeginRuleFadeOut();
            home?.InteractionPrompt?.SetPrompt(string.Empty);
            modalLock.Restore();
            home?.FixedCamera?.RestoreGameplayCamera();
        }

        private void RestoreFailedBegin(
            Vector3 previousPosition,
            Quaternion previousRotation)
        {
            ownsInteraction = false;
            cameraPathCaptured = false;
            SetCigaretteVisible(false);
            ResetLightingAndDraw();
            ReleaseSmokingGrip();
            exhaleEffect?.StopAndClear();
            if (home?.Player.Motor != null)
            {
                home.Player.Motor.Teleport(previousPosition);
            }

            if (playerRoot != null)
            {
                playerRoot.rotation = previousRotation;
            }

            music?.StopImmediate();
            modalLock.Restore();
            home?.FixedCamera?.RestoreGameplayCamera();
        }

        private static bool WasExitPressed()
        {
            return GameInput.WasPressed(
                GameInputAction.Interact, GameInputContext.Menu);
        }

        private static bool IsExitHeld()
        {
            return GameInput.IsHeld(
                GameInputAction.Interact, GameInputContext.Contextual);
        }

        private static void ValidateHome(
            HomeInteriorRoot homeRoot)
        {
            if (homeRoot.Player.GameObject == null ||
                homeRoot.Player.Motor == null ||
                homeRoot.Player.Interactor == null ||
                homeRoot.CameraFollow == null ||
                homeRoot.FixedCamera == null ||
                homeRoot.AnimatedInteraction == null ||
                homeRoot.InteractionPrompt == null)
            {
                throw new ArgumentException(
                    "Balcony smoking requires an initialized Home " +
                    "player, camera and interaction stack.",
                    nameof(homeRoot));
            }
        }

        private void RebuildSmokingPresentation()
        {
            ReleaseCigaretteProp();
            ReleaseLightingProps();
            handPose = null;
            exhaleEffect =
                GetComponent<HomeBalconySmokingExhaleEffect>();
            exhaleEffect?.StopAndClear();
            if (exhaleEffect != null)
            {
                exhaleEffect.enabled = false;
            }

            if (!(home.Player.Visual is Player3DCharacterPresentation visual))
            {
                return;
            }

            handPose = visual.Registry != null ? visual.Registry.GetComponent<NpcHandPose>() : null;
            if (handPose == null)
                throw new InvalidOperationException("Balcony smoking requires the shared authored hand-pose catalog.");
            // Resolve the authored finger shapes before taking input.
            handPose.PrepareGrip(false, NpcHandGripKind.Cigarette);
            handPose.PrepareGrip(true, NpcHandGripKind.Cylindrical);

            Transform socket = visual.Registry != null
                ? visual.Registry.Anchors.RightCigarette
                : null;
            if (socket == null)
            {
                throw new InvalidOperationException(
                    "The Player 3D smoking presentation requires the " +
                    "serialized SOCKET_Cigarette.R anchor.");
            }

            Transform mouth = visual.Registry != null
                ? visual.Registry.Anchors.Mouth
                : null;
            if (mouth == null)
            {
                throw new InvalidOperationException(
                    "The Player 3D smoking presentation requires the " +
                    "serialized SOCKET_Mouth anchor.");
            }

            cigaretteProp = new GameObject("Player Smoking Cigarette");
            cigaretteProp.transform.SetParent(socket, false);
            cigaretteProp.transform.localScale =
                InverseScale(socket.lossyScale);
            var paperShape = new Vector3(.0065f, .035f, .0065f);
            var shortShape = new Vector3(.007f, .002f, .007f);
            cigarettePaper = CreateCigarettePart("Paper", "Paper", paperShape, new Color(.97f, .95f, .88f));
            paperMetreScale = MetreScale(cigarettePaper);
            Transform filter = CreateCigarettePart("Paper", "Filter", paperShape, new Color(.66f, .40f, .20f));
            SetCigarettePart(filter, paperMetreScale, CigaretteDiameter, CigaretteBaseY, CigaretteFilterLength);
            cigaretteEmber = CreateCigarettePart("Ember", "Ember", shortShape, ColdEmberColor);
            cigaretteAsh = CreateCigarettePart("Ember", "Ash", shortShape, new Color(.40f, .37f, .34f));
            ashMetreScale = MetreScale(cigaretteAsh);
            displayedBurnProgress = 0f;
            RefreshCigaretteLength(force: true);
            PrepareAshFlick(visual.Registry);
            PrepareLightingAndDraw(visual, mouth);
            cigaretteProp.SetActive(false);

            if (exhaleEffect == null)
            {
                exhaleEffect = gameObject.AddComponent<
                    HomeBalconySmokingExhaleEffect>();
            }
            else
            {
                exhaleEffect.enabled = true;
            }

            exhaleEffect.Initialize(mouth, definition, directedPlume: true);
            exhaleEffect.EnableManualBurstMode();
        }

        internal static Vector3 InverseScale(Vector3 scale)
        {
            const float minimumAxis = 0.0001f;
            if (Mathf.Abs(scale.x) < minimumAxis ||
                Mathf.Abs(scale.y) < minimumAxis ||
                Mathf.Abs(scale.z) < minimumAxis)
            {
                throw new InvalidOperationException(
                    "The cigarette socket must have a non-zero world " +
                    "scale.");
            }

            // Unity's Blender/FBX bone hierarchy carries a 100x transform
            // scale even though the skinned character renders in metres.
            // Cancel it at the prop root so the authored millimetre geometry
            // remains millimetre-sized in the scene.
            return new Vector3(
                1f / scale.x,
                1f / scale.y,
                1f / scale.z);
        }

        private void RefreshCigaretteVisibility()
        {
            if (controller == null || definition == null)
            {
                SetCigaretteVisible(false);
                return;
            }

            bool visible;
            switch (controller.Phase)
            {
                case PlayerAnimatedInteractionPhase.Entering:
                    visible =
                        controller.FrameIndex -
                        definition.EnterStartFrame >=
                        CigaretteRevealEnterLocalFrame;
                    break;
                case PlayerAnimatedInteractionPhase.Looping:
                    visible = true;
                    break;
                case PlayerAnimatedInteractionPhase.Exiting:
                    visible =
                        controller.FrameIndex -
                        definition.ExitStartFrame <
                        CigaretteHideExitLocalFrame;
                    break;
                default:
                    visible = false;
                    break;
            }

            SetCigaretteVisible(visible);
        }

        private Transform CreateCigarettePart(string shape, string name, Vector3 dimensions, Color color, Material material = null)
            => CreateCigarettePart(cigaretteProp.transform, shape, name, dimensions, color, material);

        internal static Transform CreateCigarettePart(Transform parent, string shape, string name,
            Vector3 dimensions, Color color, Material material = null)
        {
            Transform part = HomeAuthoredVisualFactory.CreateCylinder(shape, parent,
                Vector3.zero, dimensions, color, material, collider: false).transform;
            part.name = name;
            return part;
        }

        internal static Vector3 MetreScale(Transform part)
        {
            Vector3 size = part.GetComponent<MeshFilter>().sharedMesh.bounds.size;
            return new Vector3(1f / size.x, 1f / size.y, 1f / size.z);
        }

        internal static void SetCigarettePart(Transform part, Vector3 metreScale, float diameter, float startY, float length)
        {
            part.localScale = Vector3.Scale(metreScale, new Vector3(diameter, length, diameter));
            part.localPosition = Vector3.up * (startY + length * .5f);
        }

        private void RefreshCigaretteLength(bool force = false)
        {
            float progress = timeline?.CigaretteBurnProgress ?? 0f;
            if (cigarettePaper == null || (!force && progress == displayedBurnProgress))
                return;
            displayedBurnProgress = progress;
            float length = Mathf.Lerp(CigarettePaperLength, CigaretteStubPaperLength, progress);
            float paperStart = CigaretteBaseY + CigaretteFilterLength;
            SetCigarettePart(cigarettePaper, paperMetreScale, CigaretteDiameter, paperStart, length);
            float emberStart = paperStart + length;
            SetCigarettePart(cigaretteEmber, ashMetreScale, CigaretteDiameter, emberStart, CigaretteEmberLength);
            float ashLength = FreshAshLength + Mathf.Min(.007f, (progress - burnProgressAtAshFlick) * .020f);
            SetCigarettePart(cigaretteAsh, ashMetreScale, CigaretteDiameter, emberStart + CigaretteEmberLength, ashLength);
        }

        /// <summary>Reconcile the owned authored finger shape after the shared body-clip sampling.</summary>
        public void RefreshSmokingGrip()
        {
            if (!ownsInteraction || !ownsSmokingGrip || handPose == null || controller == null || definition == null) return;
            float weight = 0f;
            switch (controller.Phase)
            {
                case PlayerAnimatedInteractionPhase.Entering:
                    float enterFrame = controller.ClipProgress * definition.EnterFrameCount;
                    weight = SmoothGrip(Mathf.InverseLerp(CigarettePinchEnterLocalFrame - CigaretteGripBlendFrames,
                        CigarettePinchEnterLocalFrame, enterFrame));
                    break;
                case PlayerAnimatedInteractionPhase.Looping:
                    weight = 1f;
                    break;
                case PlayerAnimatedInteractionPhase.Exiting:
                    float exitFrame = controller.ClipProgress * definition.ExitFrameCount;
                    weight = 1f - SmoothGrip(Mathf.InverseLerp(CigaretteHideExitLocalFrame,
                        CigaretteHideExitLocalFrame + CigaretteGripBlendFrames, exitFrame));
                    // Keep the released shape at zero until clip teardown.
                    // Restoring a captured nonzero prior grip here would let
                    // the remaining exit samples erase it before cleanup.
                    break;
            }
            if (!handPose.SetOwnedGrip(this, false, weight))
            {
                // Another explicit contact took the hand; cleanup must not
                // restore over that owner's selected shape or weight.
                ownsSmokingGrip = false;
                cigaretteGripWeight = 0f;
                CancelOwnedInteraction();
                return;
            }
            cigaretteGripWeight = weight;
        }

        private void ReleaseSmokingGrip()
        {
            if (ownsSmokingGrip && handPose != null) handPose.ReleaseGrip(this, false);
            if (handPose != null) handPose.ReleaseGrip(this, true);
            ownsSmokingGrip = false;
            cigaretteGripWeight = 0f;
        }

        private static float SmoothGrip(float value) => value * value * (3f - 2f * value);

        private void SetCigaretteVisible(bool visible) => SetPropVisible(cigaretteProp, visible);

        private void ReleaseCigaretteProp()
        {
            ReleaseSmokingGrip();
            DestroyPresentationProp(cigaretteProp);
            cigaretteProp = null;
        }

        private static void DestroyPresentationProp(GameObject prop)
        {
            if (prop == null) return;
            if (Application.isPlaying) Destroy(prop);
            else DestroyImmediate(prop);
        }
    }
}
