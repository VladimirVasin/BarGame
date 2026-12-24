using System;
using UnityEngine;

namespace BarPromenade
{
    /// <summary>
    /// The Ferryman answers the way the cat does: a two-choice menu -
    /// "Поговорить" or "Взаимодействовать" - and the second one asks a
    /// question before it does anything.
    ///
    /// It is the cat's flow with the cat's one requirement removed. The cat
    /// wanted a tin; what the Ferryman asks for is an answer, and an answer
    /// is not something the player carries, so the definition declares no
    /// inventory requirement and the shared controller skips every
    /// inventory step for it. Nothing here can take, refund or complain
    /// about an item.
    ///
    /// Saying yes is not reversible on the leg it starts. He gets off the
    /// bonnet and into the car, and from then on <see cref="CanInteract"/>
    /// is false: there is nobody on the bonnet to talk to any more.
    ///
    /// **He will not drive a man in the state of the last two stages.**
    /// The menu opens as it always does and the small talk is unchanged;
    /// the second option answers with one line and closes, the way the cat
    /// answers a hero with no tin. See
    /// <see cref="LastRouteFerrymanRideRules"/> for the rule and the
    /// registry row behind it.
    ///
    /// **One component, both ends of the road.** The island asks "уехать из
    /// города?" and the terrace by the cafe asks "вернуться в город?", from a
    /// different pool of small talk and a different seeded stream, and that is
    /// the whole difference between them. It is deliberately not two classes:
    /// which way the car is pointing is the scene's business, and the beat -
    /// draw a line, open the menu, watch for his boots hitting the ground,
    /// close it - is the same beat either way.
    /// </summary>
    [DefaultExecutionOrder(10)]
    [DisallowMultipleComponent]
    public sealed class LastRouteFerrymanInteraction :
        MonoBehaviour,
        IInteractable,
        IInventoryTargetInteractionHandler
    {
        public const string DefaultPromptKey = "interaction.ferryman";

        /// <summary>"Уехать из города?" - the whole interaction, on the
        /// island.</summary>
        public const string LeaveConfirmationPromptKey =
            "lastroute.ferryman.confirm.leave";

        /// <summary>And "Вернуться в город?" at the other end of the same
        /// road.</summary>
        public const string ReturnConfirmationPromptKey =
            "lastroute.ferryman.confirm.return";

        /// <summary>A shade longer than the watchman's three seconds, as
        /// with the fisherman: the lines are short but meant to sit.
        /// </summary>
        public const float ResponseDurationSeconds = 3.4f;

        private Vector3 standPosition;
        private string[] repertoire;
        private string confirmationKey;
        private string refusalKey;
        private uint quipState;
        private int lastLineIndex = -1;
        private NpcSpeaker speaker = NpcSpeaker.None;
        private bool isInitialized;
        private bool ownsExecution;
        private LastRouteFerrymanPresentation presentation;
        private InventoryTargetInteractionController targetInteraction;
        private InventoryTargetInteractionDefinition interactionDefinition;

        public string PromptKey => DefaultPromptKey;
        public Vector3 InteractionPosition => standPosition;
        public bool IsInitialized => isInitialized;
        public bool OwnsExecution => ownsExecution;

        /// <summary>The last line index served, for tests and logs; -1
        /// before he has said anything.</summary>
        public int LastLineIndex => lastLineIndex;

        public InventoryTargetInteractionDefinition Definition =>
            interactionDefinition;

        /// <summary>
        /// Whether the road is closed to the hero as he stands right now.
        /// Read off his level and nothing else, so it answers the same in
        /// a test as it does on the island.
        /// </summary>
        public static bool IsRefusingToDrive =>
            LastRouteFerrymanRideRules.RefusesToDrive(
                GameSessionState.IntoxicationLevel);

        /// <summary>
        /// Whichever pool he is speaking from, whichever question is on the
        /// second line, and the stream that pool walks - all three chosen
        /// together, in <see cref="LastRouteFerrymanVoice"/>, because they
        /// have to agree. The stream in particular is passed in rather than
        /// derived from the seed here: the two pools must not march in step
        /// off one seed, or the same ordinal answer comes up at both ends of
        /// the road on the same visit.
        /// </summary>
        public void Initialize(
            Vector3 configuredStandPosition,
            LastRouteFerrymanPresentation ferrymanPresentation,
            InventoryTargetInteractionController interactionController,
            string[] lineKeys,
            string confirmationPromptKey,
            string refusalLineKey,
            uint quipStream)
        {
            if (ferrymanPresentation == null)
            {
                throw new ArgumentNullException(
                    nameof(ferrymanPresentation));
            }

            if (interactionController == null ||
                !interactionController.IsInitialized)
            {
                throw new ArgumentException(
                    "The Ferryman needs an initialized target interaction " +
                    "controller.",
                    nameof(interactionController));
            }

            if (lineKeys == null || lineKeys.Length == 0)
            {
                throw new ArgumentException(
                    "The Ferryman has no lines to speak.",
                    nameof(lineKeys));
            }

            if (string.IsNullOrEmpty(confirmationPromptKey))
            {
                throw new ArgumentException(
                    "The Ferryman's menu has to ask something.",
                    nameof(confirmationPromptKey));
            }

            if (string.IsNullOrEmpty(refusalLineKey))
            {
                throw new ArgumentException(
                    "The Ferryman has to have a way of saying no.",
                    nameof(refusalLineKey));
            }

            standPosition = configuredStandPosition;
            repertoire = lineKeys;
            confirmationKey = confirmationPromptKey;
            refusalKey = refusalLineKey;
            quipState = quipStream;
            lastLineIndex = -1;
            presentation = ferrymanPresentation;
            targetInteraction = interactionController;
            interactionDefinition = BuildDefinition(repertoire[0]);
            isInitialized = true;
        }

        private InventoryTargetInteractionDefinition BuildDefinition(
            string talkResponseKey)
        {
            return BuildDefinition(
                talkResponseKey,
                confirmationKey,
                refusalKey,
                speaker,
                GameSessionState.IntoxicationLevel);
        }

        /// <summary>
        /// What his menu offers a hero at this level. Pure and static so
        /// the drunk branch can be read off without a player, a scene or a
        /// modal panel to hold it.
        ///
        /// His line is the one thing here somebody says out loud, so it
        /// carries him with it: the shared menu controller serves the
        /// stairwell cat too, and that line is the hero's own thought
        /// rather than the cat talking. His refusal is the second such
        /// line and travels the same way.
        ///
        /// Whether he is refusing is decided when the menu OPENS and
        /// stands for as long as it is open. Nothing can raise the level
        /// while a modal panel holds the world, so the only drift possible
        /// is the hero sobering under an already open menu - and then the
        /// road is his again the next time he asks.
        /// </summary>
        public static InventoryTargetInteractionDefinition BuildDefinition(
            string talkResponseKey,
            string confirmationPromptKey,
            string refusalLineKey,
            in NpcSpeaker responseSpeaker,
            int intoxicationLevel)
        {
            return InventoryTargetInteractionDefinition.WithoutRequirement(
                talkResponseKey,
                confirmationPromptKey,
                ResponseDurationSeconds,
                responseSpeaker,
                LastRouteFerrymanRideRules.RefusesToDrive(intoxicationLevel)
                    ? refusalLineKey
                    : null);
        }

        /// <summary>
        /// His actual head anchors the overhead answer and positional
        /// voice; the declared tone and earshot belong to this speaker.
        /// </summary>
        public void AttachSpeaker(in NpcSpeaker value)
        {
            speaker = value;
        }

        public bool CanInteract(PlayerInteractor interactor)
        {
            return isInitialized &&
                   isActiveAndEnabled &&
                   interactor != null &&
                   interactor.isActiveAndEnabled &&
                   interactor.InputEnabled &&
                   targetInteraction != null &&
                   !targetInteraction.IsOpen &&
                   presentation != null &&
                   presentation.IsWaiting &&
                   !ownsExecution &&
                   !SceneTransitionService.IsTransitioning;
        }

        public void Interact(PlayerInteractor interactor)
        {
            TryOpen(interactor);
        }

        public bool TryOpen(PlayerInteractor interactor)
        {
            if (!CanInteract(interactor))
            {
                return false;
            }

            // The line is drawn when the menu opens, because the shared
            // controller captures the whole definition at that moment. A
            // player who opens the menu and backs out therefore burns one
            // draw - invisible against a pool of twelve that never repeats
            // itself twice running, and the alternative is a talk option
            // that shows the same line every time.
            lastLineIndex = LastRouteFerrymanQuips.NextIndex(
                ref quipState,
                lastLineIndex,
                repertoire);
            if (presentation.Portrait != null) presentation.Portrait.StopPrompt = interactor.PromptView;
            interactionDefinition = BuildDefinition(
                repertoire[lastLineIndex]);
            return targetInteraction.Open(
                interactor,
                interactionDefinition,
                this);
        }

        public bool TryPrepareInventoryInteraction()
        {
            // The refusal is read again rather than trusted from the
            // definition: this is the last gate before he is committed to
            // the drive, and a man who will not drive must not be carried
            // into it by a stale snapshot.
            return isInitialized &&
                   isActiveAndEnabled &&
                   !IsRefusingToDrive &&
                   !ownsExecution &&
                   presentation != null &&
                   presentation.IsWaiting &&
                   targetInteraction != null &&
                   targetInteraction.IsExecuting;
        }

        public void BeginInventoryInteraction()
        {
            if (!isInitialized ||
                presentation == null ||
                !presentation.TryBeginBoarding())
            {
                throw new InvalidOperationException(
                    "The Ferryman could not get off the bonnet.");
            }

            ownsExecution = true;
        }

        public void CancelInventoryInteractionPreparation()
        {
            // Idempotent by construction: nothing is reserved before
            // BeginInventoryInteraction, and after it he is already moving
            // and does not come back.
            ownsExecution = false;
        }

        private void Update()
        {
            if (!ownsExecution ||
                presentation == null ||
                !presentation.HasLeftTheBonnet)
            {
                return;
            }

            // His boots are on the ground. Nothing is said about it - him
            // getting off that bonnet IS the answer - so the menu closes.
            //
            // It closes HERE, and not seven seconds later when he finally
            // shuts his door, because the rest of it is a walk round a car
            // and the player should be watching it rather than holding a
            // dialogue open through it. The beat that had to be owned was
            // the answer, and the answer is over the moment he moves.
            ownsExecution = false;
            targetInteraction.CompleteExecution();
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
            if (targetInteraction == null ||
                !targetInteraction.CloseForHandler(this))
            {
                CancelInventoryInteractionPreparation();
            }

            isInitialized = false;
        }
    }
}
