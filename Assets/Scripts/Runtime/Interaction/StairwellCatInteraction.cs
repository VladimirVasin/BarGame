using System;
using UnityEngine;

namespace BarPromenade
{
    [DefaultExecutionOrder(260)] // After the positioned clip's pelvis correction.
    [DisallowMultipleComponent]
    public sealed class StairwellCatInteraction :
        MonoBehaviour,
        IInteractable,
        IInventoryTargetInteractionHandler
    {
        public const string DefaultPromptKey = "interaction.cat";
        public const string ResponsePromptKey =
            "stairwell.cat.placeholder";
        public const string FeedConfirmationPromptKey =
            "stairwell.cat.feed.confirm";
        public const string MissingStewResponsePromptKey =
            "stairwell.cat.feed.missing";
        public const float ResponseDurationSeconds = 2.5f;

        private Transform stairwellRoot;
        private PlayerRuntime player;
        private StairwellCatActor cat;
        private PlayerAnimatedInteractionController
            animatedInteraction;
        private InventoryTargetInteractionController
            targetInteraction;
        private StairwellCatFeedingPlan feedingPlan;
        private Vector3 interactionPosition;
        private InventoryTargetInteractionDefinition
            interactionDefinition;
        private PlayerAnimatedInteractionDefinition
            playerFeedingDefinition;
        private bool isInitialized;
        private bool ownsExecution;
        private bool ownsPlayerPresentation;
        private bool ownsCatPreparation;
        private bool ownsCatFeeding;
        private bool catFeedingStarted;
        private bool exitRequested;
        private bool exitPhaseObserved;
        private Transform feedingCanProp;
        private Transform offerShoulder, offerElbow, offerWrist;
        private Vector3 offerBase;

        public string PromptKey => DefaultPromptKey;
        public Vector3 InteractionPosition =>
            interactionPosition;
        public bool IsInitialized => isInitialized;
        public bool IsFeedingPrepared => ownsCatPreparation;
        public bool OwnsExecution => ownsExecution;
        public InventoryTargetInteractionDefinition Definition =>
            interactionDefinition;
        public PlayerAnimatedInteractionDefinition
            PlayerFeedingDefinition => playerFeedingDefinition;
        public Transform FeedingCanProp => feedingCanProp;

        public void Initialize(
            Transform authoredStairwellRoot,
            Vector3 authoredWorldInteractionPosition,
            PlayerRuntime playerRuntime,
            StairwellCatActor catActor,
            PlayerAnimatedInteractionController
                animationController,
            InventoryTargetInteractionController
                interactionController,
            StairwellCatFeedingPlan authoredFeedingPlan)
        {
            if (isInitialized)
            {
                throw new InvalidOperationException(
                    "The stairwell cat interaction is already initialized.");
            }

            if (authoredStairwellRoot == null)
            {
                throw new ArgumentNullException(
                    nameof(authoredStairwellRoot));
            }

            if (playerRuntime.GameObject == null ||
                playerRuntime.Motor == null ||
                playerRuntime.Interactor == null)
            {
                throw new ArgumentException(
                    "The cat interaction requires an initialized player.",
                    nameof(playerRuntime));
            }

            if (catActor == null || !catActor.IsInitialized)
            {
                throw new ArgumentException(
                    "The cat interaction requires an initialized cat.",
                    nameof(catActor));
            }

            if (animationController == null ||
                !animationController.IsInitialized)
            {
                throw new ArgumentException(
                    "The cat interaction requires an initialized player " +
                    "animation controller.",
                    nameof(animationController));
            }

            if (interactionController == null ||
                !interactionController.IsInitialized)
            {
                throw new ArgumentException(
                    "The cat interaction requires an initialized target " +
                    "interaction controller.",
                    nameof(interactionController));
            }

            stairwellRoot = authoredStairwellRoot;
            player = playerRuntime;
            cat = catActor;
            animatedInteraction = animationController;
            targetInteraction = interactionController;
            feedingPlan = authoredFeedingPlan;
            interactionPosition =
                authoredWorldInteractionPosition;
            interactionDefinition =
                new InventoryTargetInteractionDefinition(
                    new InventoryItemRequirement(
                        InventoryItemId.OpenStewCan),
                    ResponsePromptKey,
                    FeedConfirmationPromptKey,
                    MissingStewResponsePromptKey,
                    ResponseDurationSeconds);
            playerFeedingDefinition =
                new PlayerAnimatedInteractionDefinition(
                    "CatFeedEnter",
                    "CatFeedLoop",
                    "CatFeedExit",
                    enterFrameCount: 24,
                    enterFramesPerSecond: 12f,
                    loopFrameCount: 16,
                    loopFramesPerSecond: 6f,
                    exitFrameCount: 24,
                    exitFramesPerSecond: 12f);
            RebuildFeedingCanProp();
            animatedInteraction.PhaseChanged +=
                HandlePlayerAnimationPhaseChanged;
            isInitialized = true;
        }

        public bool CanInteract(PlayerInteractor interactor)
        {
            return isInitialized &&
                   interactor != null &&
                   interactor == player.Interactor &&
                   interactor.isActiveAndEnabled &&
                   interactor.InputEnabled &&
                   isActiveAndEnabled &&
                   targetInteraction != null &&
                   !targetInteraction.IsOpen &&
                   animatedInteraction != null &&
                   !animatedInteraction.IsActive &&
                   cat != null &&
                   !cat.IsFeeding &&
                   !cat.IsFeedingPrepared &&
                   !ownsPlayerPresentation &&
                   !ownsCatPreparation &&
                   !ownsCatFeeding &&
                   !ownsExecution &&
                   !SceneTransitionService.IsTransitioning &&
                   IsPlayerAtReachableEntryHeight();
        }

        public void Interact(PlayerInteractor interactor)
        {
            TryOpen(interactor);
        }

        /// <summary>
        /// True while the cat is asking to be fed at all. Before the
        /// calendar opens the quest — the whole of the first day — he
        /// is just a cat on a rail: looking at him gives the one line
        /// he has always given, and there is no tin, no menu and no
        /// requirement anywhere near him.
        ///
        /// This is not only about the offer being tidy. The tin is
        /// consumed the frame he puts his head in it, and completing
        /// the quest silently fails while it is not active — so a
        /// feeding allowed on day one would eat the can and leave the
        /// hero locked in his own stairwell on day two with nothing to
        /// feed the cat.
        /// </summary>
        public static bool IsFeedingOffered =>
            GameSessionState.IsQuestActive(QuestId.FeedTheCat);

        public bool TryOpen(PlayerInteractor interactor)
        {
            if (!CanInteract(interactor))
            {
                return false;
            }

            if (!IsFeedingOffered)
            {
                interactor.ShowFeedback(
                    ResponsePromptKey,
                    ResponseDurationSeconds);
                return false;
            }

            return targetInteraction.Open(
                interactor,
                interactionDefinition,
                this);
        }

        public bool TryPrepareInventoryInteraction()
        {
            if (!isInitialized ||
                !isActiveAndEnabled ||
                targetInteraction == null ||
                !targetInteraction.IsExecuting ||
                ownsPlayerPresentation ||
                ownsCatPreparation ||
                ownsCatFeeding ||
                ownsExecution ||
                !animatedInteraction.isActiveAndEnabled ||
                animatedInteraction.IsActive ||
                cat.IsFeeding ||
                cat.IsFeedingPrepared ||
                !IsPlayerAtReachableEntryHeight())
            {
                return false;
            }

            Vector3 worldActionHip = stairwellRoot.TransformPoint(
                feedingPlan.ActionHipLocalPosition);
            if (!animatedInteraction.TryPrepare(
                    playerFeedingDefinition,
                    CreateWorldEntryPose(),
                    worldActionHip,
                    CreateWorldExitPose()))
            {
                return false;
            }

            if (!cat.TryPrepareFeeding())
            {
                return false;
            }

            ownsCatPreparation = true;
            return true;
        }

        public void BeginInventoryInteraction()
        {
            if (!ownsCatPreparation ||
                !cat.IsFeedingPrepared ||
                targetInteraction == null ||
                !targetInteraction.IsExecuting)
            {
                throw new InvalidOperationException(
                    "The cat feeding presentation was not prepared.");
            }

            Transform playerTransform = player.GameObject.transform;
            Vector3 previousPosition = playerTransform.position;
            Quaternion previousRotation = playerTransform.rotation;
            ownsExecution = true;
            ownsPlayerPresentation = true;
            catFeedingStarted = false;
            exitRequested = false;
            exitPhaseObserved = false;
            try
            {
                bool began = animatedInteraction.BeginPositioned(
                    playerFeedingDefinition,
                    CreateWorldEntryPose(),
                    stairwellRoot.TransformPoint(
                        feedingPlan.ActionHipLocalPosition),
                    CreateWorldExitPose());
                if (!began)
                {
                    throw new InvalidOperationException(
                        "The player feeding animation could not begin.");
                }
            }
            catch
            {
                CancelOwnedPresentation();
                player.Motor.Teleport(previousPosition);
                playerTransform.rotation = previousRotation;
                Physics.SyncTransforms();
                throw;
            }
        }

        private PlayerAnimatedInteractionPose CreateWorldEntryPose()
        {
            return new PlayerAnimatedInteractionPose(
                stairwellRoot.TransformPoint(
                    feedingPlan.EntryRootLocalPosition),
                stairwellRoot.rotation *
                    feedingPlan.EntryLocalRotation,
                stairwellRoot.TransformPoint(
                    feedingPlan.EntryHipLocalPosition));
        }

        private PlayerAnimatedInteractionPose CreateWorldExitPose()
        {
            return new PlayerAnimatedInteractionPose(
                stairwellRoot.TransformPoint(
                    feedingPlan.ExitRootLocalPosition),
                stairwellRoot.rotation *
                    feedingPlan.ExitLocalRotation,
                stairwellRoot.TransformPoint(
                    feedingPlan.ExitHipLocalPosition));
        }

        private bool IsPlayerAtReachableEntryHeight()
        {
            if (stairwellRoot == null || player.GameObject == null)
            {
                return false;
            }

            float playerLocalY = stairwellRoot.InverseTransformPoint(
                player.GameObject.transform.position).y;
            return Mathf.Abs(playerLocalY -
                             feedingPlan.EntryRootLocalPosition.y) <=
                   PlayerMotor.InteractionVerticalTolerance;
        }

        public void CancelInventoryInteractionPreparation()
        {
            CancelOwnedPresentation();
        }

        private void Update()
        {
            if (!ownsExecution ||
                !catFeedingStarted ||
                cat.IsFeeding ||
                exitRequested ||
                animatedInteraction.Phase !=
                    PlayerAnimatedInteractionPhase.Looping)
            {
                return;
            }

            ownsCatFeeding = false;
            exitRequested = true;
            if (!animatedInteraction.RequestExit())
            {
                exitRequested = false;
                targetInteraction.AbortExecution();
            }
        }

        private void HandlePlayerAnimationPhaseChanged(
            PlayerAnimatedInteractionPhase phase)
        {
            if (!ownsExecution)
            {
                return;
            }

            if (phase == PlayerAnimatedInteractionPhase.Entering)
            {
                SetFeedingCanVisible(true);
                return;
            }

            if (phase == PlayerAnimatedInteractionPhase.Looping)
            {
                if (!cat.BeginPreparedFeeding())
                {
                    targetInteraction.AbortExecution();
                    return;
                }

                ownsCatPreparation = false;
                ownsCatFeeding = true;
                catFeedingStarted = true;
                // The cat has its head in the tin: nothing after this
                // can un-feed it, so the tin stops being refundable at
                // the same instant the quest it was kept for is done.
                targetInteraction.CommitRequirement();
                GameSessionState.TryCompleteQuest(
                    QuestId.FeedTheCat);
                return;
            }

            if (phase == PlayerAnimatedInteractionPhase.Exiting)
            {
                if (!exitRequested)
                {
                    targetInteraction.AbortExecution();
                    return;
                }

                exitPhaseObserved = true;
                return;
            }

            if (phase != PlayerAnimatedInteractionPhase.Idle)
            {
                return;
            }

            SetFeedingCanVisible(false);

            if (!exitPhaseObserved)
            {
                targetInteraction.AbortExecution();
                return;
            }

            ownsExecution = false;
            ownsPlayerPresentation = false;
            ownsCatPreparation = false;
            ownsCatFeeding = false;
            catFeedingStarted = false;
            exitRequested = false;
            exitPhaseObserved = false;
            targetInteraction.CompleteExecution();
        }

        private void CancelOwnedPresentation()
        {
            bool cancelPlayer = ownsPlayerPresentation;
            bool cancelCatFeeding = ownsCatFeeding;
            bool cancelCatPreparation = ownsCatPreparation;

            ownsExecution = false;
            ownsPlayerPresentation = false;
            ownsCatPreparation = false;
            ownsCatFeeding = false;
            catFeedingStarted = false;
            exitRequested = false;
            exitPhaseObserved = false;
            SetFeedingCanVisible(false);

            if (cancelPlayer && animatedInteraction != null)
            {
                animatedInteraction.CancelActiveInteraction();
            }

            if (cat == null)
            {
                return;
            }

            if (cancelCatFeeding)
            {
                cat.CancelFeeding();
            }

            if (cancelCatPreparation)
            {
                cat.CancelFeedingPreparation();
            }
        }

        private void OnDisable()
        {
            if (targetInteraction == null ||
                !targetInteraction.CloseForHandler(this))
            {
                CancelInventoryInteractionPreparation();
            }
        }

        private void OnDestroy()
        {
            if (animatedInteraction != null)
            {
                animatedInteraction.PhaseChanged -=
                    HandlePlayerAnimationPhaseChanged;
            }

            if (targetInteraction == null ||
                !targetInteraction.CloseForHandler(this))
            {
                CancelInventoryInteractionPreparation();
            }

            ReleaseFeedingCanProp();
            isInitialized = false;
        }

        private void RebuildFeedingCanProp()
        {
            ReleaseFeedingCanProp();
            if (!(player.Visual is Player3DCharacterPresentation visual))
            {
                return;
            }

            Transform grip = visual.Registry != null
                ? visual.Registry.Anchors.LeftGrip
                : null;
            if (grip == null)
            {
                throw new InvalidOperationException(
                    "The Player 3D cat-feeding presentation requires " +
                    "the serialized left grip anchor.");
            }

            if (cat.Anchors.IsFaust)
            {
                Transform Bone(Player3DAnatomicalPart part) =>
                    visual.Registry.TryGetPart(part, out var binding) && binding.Bone
                        ? binding.Bone
                        : throw new InvalidOperationException($"Missing feeding arm bone {part}.");
                offerShoulder = Bone(Player3DAnatomicalPart.LeftUpperArm);
                offerElbow = Bone(Player3DAnatomicalPart.LeftForearm);
                offerWrist = Bone(Player3DAnatomicalPart.LeftHand);

                // Faust's neck is lower than the original CatFeed offer.
                // Keep the tin steady through the dip and chewing frames.
                // The food sits 84 mm above its bottom. The lid peels away
                // from the face and the near edge just clears the chest.
                var rig = cat.Anchors;
                Vector3 dippedMuzzle = rig.HeadPivot.localPosition +
                    Quaternion.Euler(StairwellCatPoseRules.FeedingPitchDegrees, 0, 0) *
                    rig.MuzzleAnchor.localPosition;
                offerBase = dippedMuzzle + new Vector3(0f, -.084f, .03f);
            }

            feedingCanProp = InventoryItemModelFactory.BuildWorldModel(
                InventoryItemId.OpenStewCan,
                grip,
                Vector3.one * 0.12f);
            feedingCanProp.name = "Player Cat Feeding Can";
            feedingCanProp.localPosition = Vector3.zero;
            feedingCanProp.localRotation = Quaternion.identity;
            feedingCanProp.localScale = InverseScale(grip.lossyScale);
            feedingCanProp.gameObject.SetActive(false);
        }

        private void LateUpdate()
        {
            if (!ownsExecution || !feedingCanProp || !offerWrist || !feedingCanProp.gameObject.activeSelf)
                return;
            float t = animatedInteraction.ClipProgress;
            float weight = animatedInteraction.Phase switch
            {
                PlayerAnimatedInteractionPhase.Entering => Mathf.InverseLerp(.34f, .85f, t),
                PlayerAnimatedInteractionPhase.Looping => 1f,
                PlayerAnimatedInteractionPhase.Exiting => Mathf.InverseLerp(.46f, 0f, t),
                _ => 0f
            };
            var seat = cat.Anchors.ModelRoot;
            var wrist = offerWrist.position + seat.TransformPoint(offerBase) - feedingCanProp.position;
            weight = Mathf.SmoothStep(0f, 1f, weight);
            LimbTwoBoneIk.Solve(offerShoulder, offerElbow, offerWrist, wrist, offerWrist.rotation,
                offerElbow.position, weight, LimbTwoBoneIk.DefaultReachFraction, true);
            feedingCanProp.rotation = Quaternion.Slerp(feedingCanProp.parent.rotation, seat.rotation, weight);
        }

        private static Vector3 InverseScale(Vector3 scale)
        {
            const float minimumAxis = 0.0001f;
            if (Mathf.Abs(scale.x) < minimumAxis ||
                Mathf.Abs(scale.y) < minimumAxis ||
                Mathf.Abs(scale.z) < minimumAxis)
            {
                throw new InvalidOperationException(
                    "The feeding-can grip must have a non-zero world " +
                    "scale.");
            }

            // Unity's Blender/FBX bone hierarchy carries a 100x transform
            // scale even though the skinned character renders in metres.
            // Cancel it at the prop root so the authored tin stays
            // tin-sized in the scene.
            return new Vector3(
                1f / scale.x,
                1f / scale.y,
                1f / scale.z);
        }

        private void SetFeedingCanVisible(bool visible)
        {
            if (feedingCanProp != null &&
                feedingCanProp.gameObject.activeSelf != visible)
            {
                feedingCanProp.gameObject.SetActive(visible);
            }
        }

        private void ReleaseFeedingCanProp()
        {
            if (feedingCanProp == null)
            {
                return;
            }

            if (Application.isPlaying)
            {
                Destroy(feedingCanProp.gameObject);
            }
            else
            {
                DestroyImmediate(feedingCanProp.gameObject);
            }

            feedingCanProp = null;
        }
    }
}
