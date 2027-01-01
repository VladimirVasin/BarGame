using System;
using UnityEngine;

namespace BarPromenade
{
    [DisallowMultipleComponent]
    public sealed class HomeBedInteraction :
        MonoBehaviour,
        IInteractable, IAlternateInteraction
    {
        public const string SleepPromptKey = "interaction.home_sofa";
        internal const string EdgeSeatId = "home-sofa-edge";
        internal CityBenchSitInteraction EdgeSeat { get; private set; }
        private BoxCollider standTrigger;
        private bool edgeCleared;
        internal bool Resting { get; private set; }

        internal bool LieAwake()
        {
            if (!BeginPositionedSleep()) return false;
            Resting = true;
            return true;
        }
        IInteractable IAlternateInteraction.Alternate => EdgeSeat;
        public const string WakePromptKey = "interaction.wake";
        public const string StandPromptKey = "interaction.stand_up";
        public const string SurfaceClutterName =
            "Home Bed Crumpled Shirt";
        public const int SleepLoopFrameCount = 16;
        public const float SleepLoopFramesPerSecond = 4f;
        // Both are 12 fps. Five seconds leaves time for two supported pelvis
        // steps before reclining; the six-second wake also lowers each leg.
        public const int BedEnterFrameCount = 60;
        public const int BedExitFrameCount = 72;
        public const float BedTransitionFramesPerSecond = 12f;
        // Holds apply at the end of a frame. Rest after the long exhale,
        // with the short catch between the two chest keys at .32 and .43.
        public const int FullExhaleLoopFrameOffset = 14;
        public const float FullExhaleExtraHoldSeconds = 0.75f;
        public const int FullInhaleLoopFrameOffset = 5;
        public const float FullInhaleExtraHoldSeconds = 0.25f;
        public const float AbruptWakeClipSplit = 0.3f;
        public const float AbruptWakeStartSeconds = 0.35f;
        public const float AbruptWakeRemainingSeconds = 4.2f;
        public const float WakeRecoveryClipProgress = .87f;
        public const float WakeRecoveryHoldSeconds = 3f;
        public const float OpeningWakeRecoverySeconds = 7.4f;
        public const float WakeStandSeconds = 2.8f;
        public const float NormalWakeStartSeconds = 1.4f;

        private PlayerAnimatedInteractionController controller;
        private PlayerMotor motor;
        private Transform playerRoot;
        private GameObject surfaceClutter;
        private bool surfaceClutterWasActive;
        private bool ownsActiveInteraction;
        private HomeBedInteractionPlan plan;
        private PlayerAnimatedInteractionDefinition definition;
        private HomeSleepController sleepPresentation;
        private Player3DCharacterPresentation heroPresentation;
        private bool ownsWakeFace;
        private bool wakeFaceSettled;
        private bool startledWake;
        private bool slowWake;
        private float bedsideSeconds;
        private PlayerFacialExpression wakeExpression;

        internal void UseSlowWake() => slowWake = true;

        public string PromptKey =>
            sleepPresentation != null && sleepPresentation.WaitingForStandUp
                ? StandPromptKey :
            ownsActiveInteraction &&
            controller != null &&
            controller.Phase ==
            PlayerAnimatedInteractionPhase.Looping
                ? Resting ? StandPromptKey : WakePromptKey
                : !EdgeSeat || GameInputDevice.UsingGamepad ? "interaction.sleep" : SleepPromptKey;
        public Vector3 InteractionPosition =>
            plan.InteractionPosition;
        public PlayerAnimatedInteractionController Controller =>
            controller;
        public PlayerAnimatedInteractionDefinition Definition =>
            definition;
        public HomeBedInteractionPlan Plan => plan;

        /// <summary>
        /// Whether the shared controller's current interaction is this
        /// bed's. The mattress deformer keys its body weight off this, so
        /// smoking on the balcony cannot dent the bed.
        /// </summary>
        public bool OwnsActiveInteraction => ownsActiveInteraction;
        public bool WakeRecoveryActive => startledWake && ownsActiveInteraction &&
            controller != null && controller.IsExitHoldActive;
        public float WakeRecoveryProgress => startledWake && controller != null
            ? controller.ExitHoldProgress : 0f;

        public void Initialize(
            PlayerRuntime player,
            PlayerAnimatedInteractionController
                interactionController,
            HomeBedInteractionPlan interactionPlan,
            GameObject bedSurfaceClutter = null)
        {
            if (player.GameObject == null)
            {
                throw new ArgumentException(
                    "The bed interaction requires a player.",
                    nameof(player));
            }

            if (interactionController == null)
            {
                throw new ArgumentNullException(
                    nameof(interactionController));
            }

            if (controller != null)
            {
                CancelOwnedInteraction();
                controller.PhaseChanged -= HandlePhaseChanged;
                controller.InteractionCompleted -=
                    HandleInteractionCompleted;
            }

            controller = interactionController;
            motor = player.Motor;
            heroPresentation = player.Visual as Player3DCharacterPresentation;
            playerRoot = player.GameObject.transform;
            plan = interactionPlan;
            surfaceClutter = bedSurfaceClutter;
            surfaceClutterWasActive =
                surfaceClutter != null &&
                surfaceClutter.activeSelf;
            definition =
                new PlayerAnimatedInteractionDefinition(
                    "BedEnter",
                    "BedSleepLoop",
                    "BedExit",
                    enterFrameCount: BedEnterFrameCount,
                    enterFramesPerSecond:
                        BedTransitionFramesPerSecond,
                    loopFrameCount: SleepLoopFrameCount,
                    loopFramesPerSecond:
                        SleepLoopFramesPerSecond,
                    exitFrameCount: BedExitFrameCount,
                    exitFramesPerSecond:
                        BedTransitionFramesPerSecond,
                    loopFrameExtraHoldSeconds:
                        CreateSleepLoopFrameHolds());
            controller.PhaseChanged += HandlePhaseChanged;
            controller.InteractionCompleted +=
                HandleInteractionCompleted;
            InstallEdgeSeat(player);
        }

        private void InstallEdgeSeat(PlayerRuntime player)
        {
            var home = GetComponentInParent<HomeInteriorRoot>(true);
            if (!home || !heroPresentation) return;
            // Advertise only the bed on approach. Once seated, the chair
            // controller's own filter and E prompt take over at the same dock.
            if (!EdgeSeat)
            {
                var edge = new GameObject("Home Sofa Edge");
                edge.transform.SetParent(transform, false);
                standTrigger = edge.AddComponent<BoxCollider>();
                standTrigger.isTrigger = true;
                standTrigger.enabled = false;
                EdgeSeat = edge.AddComponent<CityBenchSitInteraction>();
                EdgeSeat.SeatedChanged += OnEdgeSeated;
            }
            standTrigger.size = plan.TriggerSize;
            var surface = plan.SeatHipPosition;
            surface.y = HomeInteriorWorldBuilder.BedMattressSurfaceHeight;
            var edgeSeat = new CityBenchSeat(EdgeSeatId, surface, plan.TriggerSize.z,
                HomeBedInteractionPlan.DoorSideSeatInset * 2f, 0f, plan.EntryFacingDirection,
                sitPromptKey: "interaction.sit_sofa", frontApproachOnly: true);
            EdgeSeat.Initialize(player, controller, new CityBenchSitPlan(edgeSeat));
            if (!EdgeSeat.TryGetComponent<HomeDiningSeatView>(out _))
                EdgeSeat.gameObject.AddComponent<HomeDiningSeatView>().Initialize(
                    home.Room, EdgeSeat, heroPresentation, home.CameraFollow, sofa: true);
        }

        private void OnEdgeSeated(CityBenchSitInteraction seat, bool seated)
        {
            if (standTrigger) standTrigger.enabled = seated;
        }

        public bool CanInteract(PlayerInteractor interactor)
        {
            if (interactor == null ||
                !isActiveAndEnabled ||
                controller == null ||
                !controller.IsInitialized ||
                !controller.isActiveAndEnabled ||
                playerRoot == null ||
                Mathf.Abs(playerRoot.position.y -
                          plan.EntryRootPosition.y) >
                    PlayerMotor.InteractionVerticalTolerance ||
                SceneTransitionService.IsTransitioning)
            {
                return false;
            }

            if (sleepPresentation != null && sleepPresentation.IsActive)
                return sleepPresentation.WaitingForStandUp && WakeRecoveryActive;

            PlayerAnimatedInteractionPhase phase =
                controller.Phase;
            return phase ==
                   PlayerAnimatedInteractionPhase.Idle ||
                   (ownsActiveInteraction &&
                    phase ==
                    PlayerAnimatedInteractionPhase.Looping);
        }

        public void Interact(PlayerInteractor interactor)
        {
            if (!CanInteract(interactor))
            {
                return;
            }

            if (sleepPresentation != null && sleepPresentation.WaitingForStandUp)
            {
                sleepPresentation.TryStandUp();
                return;
            }

            if (ownsActiveInteraction &&
                controller.Phase ==
                PlayerAnimatedInteractionPhase.Looping)
            {
                RequestWake();
                return;
            }

            if (sleepPresentation != null)
                sleepPresentation.TryBegin();
            else
                BeginPositionedSleep();
        }

        public void BindSleepPresentation(HomeSleepController presentation)
        {
            sleepPresentation = presentation;
        }

        public bool BeginPositionedSleep()
        {
            return CanBeginOwnedInteraction() && BeginOwnedInteraction(false);
        }

        public bool BeginSleeping()
        {
            if (!CanBeginOwnedInteraction())
            {
                return false;
            }

            return BeginOwnedInteraction(true);
        }

        public bool RequestWake()
        {
            return RequestWake(1f);
        }

        public bool RequestWake(float durationMultiplier)
        {
            if (slowWake)
            {
                float scale = durationMultiplier;
                wakeExpression = PlayerFacialExpression.ClosedBlink;
                return BeginWake(wakeExpression, new PlayerAnimatedInteractionExitTiming(
                    AbruptWakeClipSplit, 5.6f * scale, 6.6f * scale,
                    WakeRecoveryClipProgress, 1.35f * scale, 2.25f * scale));
            }
            return ownsActiveInteraction &&
                   controller != null &&
                   controller.Phase ==
                   PlayerAnimatedInteractionPhase.Looping &&
                   controller.RequestExit(durationMultiplier);
        }

        public bool RequestAbruptWake()
        {
            return BeginWake(PlayerFacialExpression.Watchful,
                new PlayerAnimatedInteractionExitTiming(AbruptWakeClipSplit,
                    AbruptWakeStartSeconds, AbruptWakeRemainingSeconds));
        }

        /// <summary>The same authored wake pauses at its supported, feet-down seated landmark.</summary>
        public bool RequestStartledWake() => RequestSeatedWake(true);

        public bool RequestSeatedWake(bool startled)
        {
            // Transfer .57 s from the seated shuffle to the right-arm push.
            // The .87 hold still starts at .92 + 3.5 * .57 / .7 = 3.77 s.
            return startled
                ? RequestSeatedWake(.92f, 3.5f, WakeRecoveryHoldSeconds)
                : RequestSeatedWake(NormalWakeStartSeconds, AbruptWakeRemainingSeconds, WakeRecoveryHoldSeconds);
        }

        public bool RequestOpeningNightmareRise() => RequestSeatedWake(2.6f, 7.8f, OpeningWakeRecoverySeconds);

        private bool RequestSeatedWake(float firstSeconds, float remainingSeconds, float holdSeconds)
        {
            if (!ownsActiveInteraction || controller == null ||
                controller.Phase != PlayerAnimatedInteractionPhase.Looping)
                return false;
            bool accepted = controller.RequestExitWithTiming(
                new PlayerAnimatedInteractionExitTiming(AbruptWakeClipSplit, firstSeconds, remainingSeconds,
                    WakeRecoveryClipProgress, holdSeconds, WakeStandSeconds, waitForHoldRelease: true));
            if (accepted) startledWake = true;
            return accepted;
        }

        public bool RequestStandUpFromRecovery(bool allowEarlyRelease = false) => startledWake && ownsActiveInteraction &&
            controller != null && controller.ReleaseExitHold(allowEarlyRelease);

        private bool BeginWake(PlayerFacialExpression expression,
            PlayerAnimatedInteractionExitTiming timing)
        {
            if (!ownsActiveInteraction || controller == null ||
                controller.Phase != PlayerAnimatedInteractionPhase.Looping ||
                heroPresentation == null ||
                !heroPresentation.TrySetContextualFacialExpression(
                    this, expression))
                return false;

            ownsWakeFace = true;
            wakeFaceSettled = false;
            startledWake = false;
            bool accepted = controller.RequestExitWithTiming(timing);
            if (!accepted) ReleaseWakeFace();
            return accepted;
        }

        private void Update()
        {
            if (slowWake && ownsActiveInteraction)
            {
                bedsideSeconds += Time.deltaTime;
                float t = ownsWakeFace ? controller.ClipProgress : 0f;
                float seated = ownsWakeFace ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.80f, .86f, t)) *
                    (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.87f, .91f, t))) : 0f;
                heroPresentation.TrySetSleepBodyPresentation(this, 0f, 0f, bedsideSeconds, seatedIdle01: seated);
                if (!ownsWakeFace) return;
                // Heavy eyelids, a false start, squeeze during the rub, then refocus.
                PlayerFacialExpression expression = t switch
                {
                    < .009f => PlayerFacialExpression.ClosedBlink,
                    < .024f => PlayerFacialExpression.HalfBlink,
                    < .041f => PlayerFacialExpression.ClosedBlink,
                    < .085f => PlayerFacialExpression.HalfBlink,
                    < .160f => PlayerFacialExpression.Neutral,
                    < .252f => PlayerFacialExpression.ClosedBlink,
                    < .288f => PlayerFacialExpression.HalfBlink,
                    _ => PlayerFacialExpression.Neutral
                };
                if (expression != wakeExpression && heroPresentation.TrySetContextualFacialExpression(this, expression))
                    wakeExpression = expression;
                return;
            }
            if (ownsWakeFace && !wakeFaceSettled && controller != null &&
                controller.Phase == PlayerAnimatedInteractionPhase.Exiting &&
                controller.PhaseProgress >= AbruptWakeStartSeconds /
                    (AbruptWakeStartSeconds + AbruptWakeRemainingSeconds))
                wakeFaceSettled = heroPresentation.TrySetContextualFacialExpression(
                    this, PlayerFacialExpression.Neutral);
        }

        private bool BeginOwnedInteraction(bool startSleeping)
        {
            surfaceClutterWasActive =
                surfaceClutter != null &&
                surfaceClutter.activeSelf;
            Vector3 previousPosition = playerRoot.position;
            Quaternion previousRotation = playerRoot.rotation;
            bool accepted;
            try
            {
                if (startSleeping)
                {
                    motor?.Teleport(plan.EntryRootPosition);
                    playerRoot.rotation = plan.EntryRotation;
                    Physics.SyncTransforms();
                    accepted = controller.BeginLooping(
                        definition,
                        plan.EntryHipPosition,
                        plan.ActionHipPosition,
                        plan.PelvisTransition);
                }
                else
                {
                    accepted = controller.BeginPositioned(
                        definition,
                        new PlayerAnimatedInteractionPose(
                            plan.EntryRootPosition,
                            plan.EntryRotation,
                            plan.EntryHipPosition),
                        plan.ActionHipPosition,
                        new PlayerAnimatedInteractionPose(
                            plan.ExitRootPosition,
                            plan.ExitRotation,
                            plan.ExitHipPosition),
                        plan.PelvisTransition);
                }
            }
            catch
            {
                if (startSleeping)
                {
                    motor?.Teleport(previousPosition);
                    playerRoot.rotation = previousRotation;
                    Physics.SyncTransforms();
                }

                throw;
            }

            if (!accepted)
            {
                if (startSleeping)
                {
                    motor?.Teleport(previousPosition);
                    playerRoot.rotation = previousRotation;
                    Physics.SyncTransforms();
                }

                return false;
            }

            ownsActiveInteraction = true;
            HandlePhaseChanged(controller.Phase);
            return true;
        }

        private bool CanBeginOwnedInteraction()
        {
            return isActiveAndEnabled &&
                   controller != null &&
                   controller.IsInitialized &&
                   controller.isActiveAndEnabled &&
                   controller.Phase ==
                   PlayerAnimatedInteractionPhase.Idle &&
                   playerRoot != null &&
                   !SceneTransitionService.IsTransitioning;
        }

        private static float[] CreateSleepLoopFrameHolds()
        {
            var holds = new float[SleepLoopFrameCount];
            holds[FullExhaleLoopFrameOffset] =
                FullExhaleExtraHoldSeconds;
            holds[FullInhaleLoopFrameOffset] =
                FullInhaleExtraHoldSeconds;
            return holds;
        }

        private void OnDisable()
        {
            if (EdgeSeat) EdgeSeat.enabled = false;
            CancelOwnedInteraction();
        }

        private void OnEnable()
        {
            if (EdgeSeat) EdgeSeat.enabled = true;
        }

        private void OnDestroy()
        {
            if (EdgeSeat) EdgeSeat.SeatedChanged -= OnEdgeSeated;
            CancelOwnedInteraction();
            if (controller != null)
            {
                controller.PhaseChanged -= HandlePhaseChanged;
                controller.InteractionCompleted -=
                    HandleInteractionCompleted;
            }
        }

        private void HandlePhaseChanged(
            PlayerAnimatedInteractionPhase phase)
        {
            if (phase == PlayerAnimatedInteractionPhase.Entering && EdgeSeat && EdgeSeat.OwnsActiveInteraction)
            {
                edgeCleared = surfaceClutter && surfaceClutter.activeSelf;
                if (edgeCleared) surfaceClutter.SetActive(false);
            }
            else if (phase == PlayerAnimatedInteractionPhase.Idle && edgeCleared)
            {
                edgeCleared = false;
                if (surfaceClutter) surfaceClutter.SetActive(true);
            }
            if (!ownsActiveInteraction)
            {
                return;
            }

            if (surfaceClutter != null)
            {
                surfaceClutter.SetActive(
                    phase ==
                    PlayerAnimatedInteractionPhase.Idle &&
                    surfaceClutterWasActive);
            }

            if (phase ==
                PlayerAnimatedInteractionPhase.Idle)
            {
                ReleaseWakeFace();
                Resting = false;
                ownsActiveInteraction = false;
            }
        }

        private void HandleInteractionCompleted()
        {
            if (!ownsActiveInteraction)
            {
                return;
            }

            if (!Resting) GameSessionState.ResetFatigueAfterSleep();
        }

        private void CancelOwnedInteraction()
        {
            ReleaseWakeFace();
            if (!ownsActiveInteraction)
            {
                return;
            }

            controller?.CancelActiveInteraction();
            Resting = false;
            ownsActiveInteraction = false;
            RestoreSurfaceClutter();
        }

        private void ReleaseWakeFace()
        {
            if (slowWake && heroPresentation) heroPresentation.ReleaseSleepBodyPresentation(this);
            slowWake = false;
            bedsideSeconds = 0f;
            if (ownsWakeFace) heroPresentation?.ReleaseContextualFacialExpression(this);
            ownsWakeFace = false;
            wakeFaceSettled = false;
            startledWake = false;
        }

        private void RestoreSurfaceClutter()
        {
            if (surfaceClutter != null)
            {
                surfaceClutter.SetActive(
                    surfaceClutterWasActive);
            }
        }
    }
}
