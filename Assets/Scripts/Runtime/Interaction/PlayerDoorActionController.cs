using System;
using System.Collections.Generic;
using UnityEngine;

namespace BarPromenade
{
    /// <summary>
    /// Travel commits on the visible grip. Local attempts (e.g. locked
    /// doors) still complete their full recovery before reporting a result.
    /// </summary>
    [DefaultExecutionOrder(300)]
    [DisallowMultipleComponent]
    public sealed class PlayerDoorActionController : MonoBehaviour
    {
        public const int EnterFrameCount = 6;
        public const int LoopFrameCount = 2;
        public const int ExitFrameCount = 6;
        public const float TransitionFramesPerSecond = 12f;
        public const float LoopFramesPerSecond = 8f;

        private PlayerAnimatedInteractionController interaction;
        private PlayerAnimatedInteractionDefinition definition;
        private UnityEngine.Object activeOwner;
        private Action completion;
        private int loopPresentedFrame = -1;
        private float loopElapsedSeconds;
        private bool ownsAction;
        private VillageWorkroomHandContacts hands;
        private DoorArmBalance freeArm;
        private PlayerDoorActionTarget travel, locked;
        private Vector3? lockedGrip;
        internal bool ShotOwnsGrip { get; set; }
        internal bool Braced => freeArm.Braced;
        private ResourceRequest preparation;
        private bool attempted;
        public bool AtHandle { get; private set; }
        public Transform RightGrip => hands?.RightGrip;

        public bool IsInitialized { get; private set; }
        public bool IsPlaying => ownsAction;
        public PlayerDoorActionPlan ActivePlan { get; private set; }
        public PlayerAnimatedInteractionDefinition Definition => definition;

        public bool IsOwnedBy(UnityEngine.Object owner)
        {
            return owner != null &&
                   ownsAction &&
                   activeOwner == owner;
        }

        public void Initialize(
            PlayerAnimatedInteractionController
                animatedInteraction)
        {
            if (animatedInteraction == null)
            {
                throw new ArgumentNullException(
                    nameof(animatedInteraction));
            }

            CancelActiveAction();
            if (interaction != null)
            {
                interaction.PhaseChanged -= HandlePhaseChanged;
                interaction.InteractionCompleted -=
                    HandleInteractionCompleted;
            }

            interaction = animatedInteraction;
            definition = new PlayerAnimatedInteractionDefinition(
                "DoorUseEnter",
                "DoorUseLoop",
                "DoorUseExit",
                enterFrameCount: EnterFrameCount,
                enterFramesPerSecond: TransitionFramesPerSecond,
                loopFrameCount: LoopFrameCount,
                loopFramesPerSecond: LoopFramesPerSecond,
                exitFrameCount: ExitFrameCount,
                exitFramesPerSecond: TransitionFramesPerSecond);
            interaction.PhaseChanged += HandlePhaseChanged;
            interaction.InteractionCompleted +=
                HandleInteractionCompleted;
            IsInitialized = true;
        }

        public bool CanBegin(UnityEngine.Object owner)
        {
            return owner != null &&
                   isActiveAndEnabled &&
                   IsInitialized &&
                   interaction != null &&
                   interaction.isActiveAndEnabled &&
                   interaction.Phase ==
                       PlayerAnimatedInteractionPhase.Idle &&
                   !ownsAction &&
                   !SceneTransitionService.IsTransitioning;
        }

        public bool TryBegin(
            UnityEngine.Object owner,
            PlayerDoorActionPlan plan,
            Action completed)
        {
            return TryBegin(
                owner,
                plan,
                PlayerMotor.InteractionVerticalTolerance,
                completed);
        }

        public bool TryBegin(
            UnityEngine.Object owner,
            PlayerDoorActionPlan plan,
            float initialVerticalTolerance,
            Action completed,
            IReadOnlyList<Vector3> approachWaypoints = null,
            int approachWaypointCount = 0)
        {
            if (completed == null)
            {
                throw new ArgumentNullException(nameof(completed));
            }

            plan.Validate(nameof(plan));
            if (float.IsNaN(initialVerticalTolerance) ||
                float.IsInfinity(initialVerticalTolerance) ||
                initialVerticalTolerance < 0f)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(initialVerticalTolerance));
            }

            if (!CanBegin(owner))
            {
                return false;
            }

            activeOwner = owner;
            ownsAction = true;
            completion = completed;
            ActivePlan = plan;
            loopPresentedFrame = -1;
            bool accepted;
            try
            {
                accepted = interaction.BeginPositioned(
                    definition,
                    plan.EntryPose,
                    plan.ActionHipPosition,
                    plan.ExitPose,
                    initialVerticalTolerance,
                    approachWaypoints,
                    approachWaypointCount,
                    approachWaypointCount > 0 ? .03f : PlayerAnimatedInteractionController.ApproachWaypointArrivalRadius);
            }
            catch
            {
                ClearOwnership();
                throw;
            }

            if (!accepted)
            {
                ClearOwnership();
            }

            if (accepted && owner is PlayerDoorActionTarget local && local.Shot == null &&
                local.TryGetComponent<LockedDoorInteraction>(out var door))
            {
                locked = local;
                lockedGrip = door.HandlePosition;
                hands ??= new VillageWorkroomHandContacts(transform, GetComponentInChildren<Player3DAssetRegistry>());
            }
            if (accepted && owner is PlayerDoorActionTarget target && target.Shot != null)
            {
                travel = target;
                hands ??= new VillageWorkroomHandContacts(transform, GetComponentInChildren<Player3DAssetRegistry>());
                if (target.Shot.id is not (nameof(DoorView.FlatOut) or nameof(DoorView.FlatIn)
                    or nameof(DoorView.StreetOut) or nameof(DoorView.StreetIn)
                    or nameof(DoorView.BarIn) or nameof(DoorView.BarOut)))
                    preparation = Resources.LoadAsync<GameObject>(target.Shot.Resource);
            }
            return accepted;
        }

        public bool Cancel(UnityEngine.Object owner)
        {
            if (owner == null ||
                !ownsAction ||
                activeOwner != owner)
            {
                return false;
            }

            return CancelActiveAction();
        }

        private void Update()
        {
            if (!ownsAction ||
                interaction == null ||
                interaction.Phase !=
                    PlayerAnimatedInteractionPhase.Looping ||
                loopPresentedFrame < 0 ||
                Time.frameCount <= loopPresentedFrame)
            {
                return;
            }

            if (travel && (!attempted || (AtHandle && SceneTransitionService.Guides(interaction.Actor.Motor)))) return;
            loopElapsedSeconds += Mathf.Max(0f, Time.deltaTime);
            if (loopElapsedSeconds < definition.LoopDurationSeconds)
            {
                return;
            }

            interaction.RequestExit();
        }

        private void LateUpdate()
        {
            freeArm.Restore();
            if ((!travel && !locked) || !ownsAction ||
                (SceneTransitionService.IsTransitioning && !SceneTransitionService.Guides(interaction.Actor.Motor))) return;
            bool loop = interaction.Phase == PlayerAnimatedInteractionPhase.Looping;
            bool exiting = interaction.Phase == PlayerAnimatedInteractionPhase.Exiting;
            if (!loop && !exiting && interaction.Phase != PlayerAnimatedInteractionPhase.Entering) return;
            VillageWorkroomHandContacts.RefreshPresentation(interaction.Actor, interaction);
            float weight = loop ? 1f : Mathf.SmoothStep(0f, 1f, interaction.PhaseProgress);
            if (exiting) weight = 1f - weight;
            if (ShotOwnsGrip) return;
            // The off hand finds purchase a fraction before the lever comes
            // down. A locked leaf carries the weight but never starts a swing.
            float pressure = Mathf.SmoothStep(0f, 1f, weight / .87f);
            if (weight > 0f)
                freeArm.Reach(hands, transform, weight, (travel ? travel : locked).Support(pressure));
            if (!travel)
            {
                if (lockedGrip.HasValue && weight > 0f) hands.Apply(lockedGrip, null, weight);
                return;
            }
            // Keep a small gap until the measured contact sample, including
            // the rare cold load that lasts beyond the approach.
            bool ready = loop && (preparation == null || preparation.isDone);
            Vector3 contact = travel.HandlePosition;
            if (!ready && !attempted)
                contact -= travel.Plan.EntryFacingDirection * .035f;
            hands.Apply(contact, null, weight);
            if (!ready || attempted) return;

            // Only the actual grip may start travel. A refused request returns
            // through DoorUseExit, just like a locked door. Never fire twice.
            attempted = true;
            var commit = completion;
            completion = null;
            if ((preparation != null && !preparation.asset) || (RightGrip.position - travel.HandlePosition).sqrMagnitude > .000225f)
            {
                Debug.LogError($"Door contact failed at {travel.Shot.id}: {RightGrip.position} / {travel.HandlePosition}");
                return;
            }
            AtHandle = true;
            SceneTransitionService.AtDoorContact(travel.Shot, (GameObject)preparation?.asset, commit);
        }

        private void OnDisable()
        {
            CancelActiveAction();
        }

        private void OnDestroy()
        {
            CancelActiveAction();
            if (interaction != null)
            {
                interaction.PhaseChanged -= HandlePhaseChanged;
                interaction.InteractionCompleted -=
                    HandleInteractionCompleted;
            }
        }

        private void HandlePhaseChanged(
            PlayerAnimatedInteractionPhase phase)
        {
            if (!ownsAction)
            {
                return;
            }

            if (phase == PlayerAnimatedInteractionPhase.Looping)
            {
                loopPresentedFrame = Time.frameCount;
                loopElapsedSeconds = 0f;
            }
            else if (phase == PlayerAnimatedInteractionPhase.Idle)
            {
                ClearOwnership();
            }
        }

        private void HandleInteractionCompleted()
        {
            if (!ownsAction)
            {
                return;
            }

            Action acceptedCompletion = completion;
            ClearOwnership();
            acceptedCompletion?.Invoke();
        }

        private bool CancelActiveAction()
        {
            if (!ownsAction)
            {
                return false;
            }

            ClearOwnership();
            interaction?.CancelActiveInteraction();
            return true;
        }

        private void ClearOwnership()
        {
            freeArm.Restore();
            travel = locked = null;
            lockedGrip = null;
            ShotOwnsGrip = false;
            preparation = null;
            attempted = AtHandle = false;
            activeOwner = null;
            ownsAction = false;
            completion = null;
            ActivePlan = default;
            loopPresentedFrame = -1;
            loopElapsedSeconds = 0f;
        }
    }
}
