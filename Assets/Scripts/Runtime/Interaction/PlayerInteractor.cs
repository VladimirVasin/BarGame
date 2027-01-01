using System;
using System.Collections.Generic;
using UnityEngine;

namespace BarPromenade
{
    public sealed class PlayerInteractor : MonoBehaviour
    {
        public const float InteractionRadius = 1.65f;
        private Collider[] overlapBuffer = new Collider[24];
        private readonly HashSet<IInteractable> seenInteractables = new HashSet<IInteractable>();
        private readonly List<IInteractable> candidateBuffer = new List<IInteractable>(16);

        // Filled in place every Update; the array-returning overload
        // would allocate one array per overlapped collider per frame.
        private readonly List<MonoBehaviour> behaviourBuffer =
            new List<MonoBehaviour>();
        private InteractionPromptView promptView;
        private IInteractable activeInteractable;
        private Func<bool> promptAction;
        private int inputRestoredFrame = -1;
        private readonly Dictionary<object, Func<IInteractable, bool>> interactionFilters =
            new Dictionary<object, Func<IInteractable, bool>>();
        private readonly HashSet<object> interactKeyOwners = new HashSet<object>();
        private bool legacyInteractKeyClaimed;

        /// <summary>A held world item can keep movement free while reserving compatible hand actions.</summary>
        public void SetInteractionFilter(object owner, Func<IInteractable, bool> filter)
        {
            if (owner == null) throw new ArgumentNullException(nameof(owner));
            if (filter == null) interactionFilters.Remove(owner);
            else interactionFilters[owner] = filter;
            if (activeInteractable != null && !PassesInteractionFilters(activeInteractable)) SetActive(null);
        }

        private bool PassesInteractionFilters(IInteractable candidate)
        {
            foreach (var filter in interactionFilters.Values) if (!filter(candidate)) return false;
            return true;
        }

        public bool InputEnabled { get; private set; } = true;

        /// <summary>
        /// Whether something else is reading the interact key right now.
        /// Narrower than <see cref="InputEnabled"/> on purpose: the nausea
        /// gauge borrows `E` while the hero keeps walking, and every system
        /// that treats a disabled interactor as "the hero is busy" — the
        /// balance model, the fall gate, the mutter — must keep running.
        /// The prompt hides while the key is claimed, because a prompt
        /// promising a door the key will not open is a lie.
        /// </summary>
        public bool InteractKeyClaimed => legacyInteractKeyClaimed || interactKeyOwners.Count > 0;

        public IInteractable ActiveInteractable => activeInteractable;
        internal Func<IInteractable, IInteractable> RestAction { get; set; }
        public InteractionPromptView PromptView => promptView;
        public static int InteractionLayerMask =>
            CityPedestrianCollision.NonPedestrianMask &
            CityBusCollision.NonBusMask;

        public void Initialize(InteractionPromptView view)
        {
            promptView = view;
            // Interaction speech uses the same head bubble and listener
            // distance as ambient speech in every scene root.
            promptView?.SetListener(transform);
            if (promptAction == null)
            {
                promptAction = TryInteractActive;
            }
        }

        public void SetInputEnabled(bool enabled)
        {
            if (enabled && !InputEnabled)
            {
                // A modal can close before this Update. Its confirmation
                // press still belongs to that modal for the whole frame.
                inputRestoredFrame = Time.frameCount;
            }

            InputEnabled = enabled;
            if (!enabled)
            {
                // Menus acquire their lock before pausing time. Preserve an
                // already spoken line through that capture; the shared facade
                // freezes it until input returns. Ordinary disable still clears.
                if (promptView == null || !promptView.IsSpeaking || !BarMinigameModalLock.IsAnyLocked)
                    promptView?.ClearFeedback();
                SetActive(null);
            }
        }

        /// <summary>
        /// Lends the interact key to another reader without disabling
        /// the interactor. Feedback lines stay: an answer already on the
        /// panel is not withdrawn because he is holding his mouth.
        /// </summary>
        public void SetInteractKeyClaimed(bool claimed)
        {
            legacyInteractKeyClaimed = claimed;
            if (claimed)
            {
                SetActive(null);
            }
        }

        /// <summary>Independent readers release only their own key claim, preserving other activities.</summary>
        public void SetOwnedInteractKeyClaim(object owner, bool claimed)
        {
            if (owner == null) throw new ArgumentNullException(nameof(owner));
            if (claimed)
            {
                interactKeyOwners.Add(owner);
                SetActive(null);
            }
            else if (interactKeyOwners.Remove(owner)) inputRestoredFrame = Time.frameCount;
        }

        public bool ShowFeedback(
            string localizationKey,
            float durationSeconds)
        {
            return promptView != null &&
                   promptView.ShowFeedback(
                       localizationKey,
                       durationSeconds);
        }

        /// <summary>
        /// The same line with runtime values composed into it, for the
        /// handful of answers that have to carry a number — a wage, a
        /// price, a count.
        /// </summary>
        public bool ShowFormattedFeedback(
            string localizationKey,
            float durationSeconds,
            params object[] arguments)
        {
            return promptView != null &&
                   promptView.ShowFormattedFeedback(
                       localizationKey,
                       durationSeconds,
                       arguments);
        }

        /// <summary>
        /// A line somebody says to him, displayed only above that speaker's
        /// head. The two calls above remain instant, silent bottom feedback.
        /// </summary>
        public bool ShowSpokenFeedback(
            string localizationKey,
            float durationSeconds,
            in NpcSpeaker speaker)
        {
            return promptView != null &&
                   promptView.ShowSpokenFeedback(
                       localizationKey,
                       durationSeconds,
                       speaker);
        }

        public bool ShowFormattedSpokenFeedback(
            string localizationKey,
            float durationSeconds,
            in NpcSpeaker speaker,
            params object[] arguments)
        {
            return promptView != null &&
                   promptView.ShowFormattedSpokenFeedback(
                       localizationKey,
                       durationSeconds,
                       speaker,
                       arguments);
        }

        private void Update()
        {
            if (!InputEnabled ||
                DebugFreeCamera.BlocksWorldInput ||
                InteractKeyClaimed ||
                SceneTransitionService.IsTransitioning)
            {
                SetActive(null);
                return;
            }

            SetActive(FindClosestInteractable());
            if (Time.frameCount == inputRestoredFrame) return;
            if (WasInteractPressed()) TryInteractActive();
            else if (activeInteractable != null && GameInput.AlternateInteractPressed)
            {
                if (activeInteractable is IAlternateInteraction choice) TryInteract(choice.Alternate);
                else if (activeInteractable is IContextualInteractionOverride { PrimaryOverride: not null })
                    TryInteract(activeInteractable);
            }
            else if (activeInteractable != null && RestAction != null && GameInput.HomeRestPressed &&
                !GameInputDevice.UsingGamepad && GameCursor.ApplicationFocused)
                TryInteract(RestAction(activeInteractable));
        }

        private bool TryInteractActive() =>
            TryInteract((activeInteractable as IContextualInteractionOverride)?.PrimaryOverride ?? activeInteractable);

        private bool TryInteract(IInteractable target)
        {
            if (!InputEnabled ||
                DebugFreeCamera.BlocksWorldInput ||
                InteractKeyClaimed ||
                SceneTransitionService.IsTransitioning ||
                (promptView != null &&
                 promptView.IsFeedbackVisible) ||
                target == null ||
                (target is UnityEngine.Object unityObject &&
                 unityObject == null) ||
                !PassesInteractionFilters(target) ||
                !target.CanInteract(this))
            {
                return false;
            }

            var smoking = GetComponent<PlayerStreetSmokingController>();
            if (smoking != null && smoking.TryPrepareInteraction(target)) return true;
            var bottle = GetComponent<PlayerVodkaBottleController>();
            if (bottle != null && bottle.TryPrepareInteraction(target)) return true;
            var crowbar = GetComponent<PlayerCrowbarCombatController>();
            if (crowbar != null && crowbar.TryPrepareInteraction(target)) return true;
            target.Interact(this);
            return true;
        }

        internal void ResumeAfterSmoking(IInteractable target)
        {
            if (!InputEnabled || InteractKeyClaimed || SceneTransitionService.IsTransitioning) return;
            var closest = FindClosestInteractable();
            if ((target == closest || closest is IAlternateInteraction choice && target == choice.Alternate ||
                target == RestAction?.Invoke(closest)) &&
                target.CanInteract(this))
                target.Interact(this);
        }

        private IInteractable FindClosestInteractable()
        {
            Vector3 origin = transform.position + Vector3.up * .8f;
            int count = Physics.OverlapSphereNonAlloc(
                origin,
                InteractionRadius,
                overlapBuffer,
                InteractionLayerMask,
                QueryTriggerInteraction.Collide);
            // A full NonAlloc result may omit the winning action. Retain a
            // larger scratch array, with a complete fallback for dense areas.
            while (count == overlapBuffer.Length && overlapBuffer.Length < 192)
            {
                Array.Resize(ref overlapBuffer, overlapBuffer.Length * 2);
                count = Physics.OverlapSphereNonAlloc(origin, InteractionRadius, overlapBuffer,
                    InteractionLayerMask, QueryTriggerInteraction.Collide);
            }
            Collider[] overlaps = count == overlapBuffer.Length
                ? Physics.OverlapSphere(origin, InteractionRadius, InteractionLayerMask, QueryTriggerInteraction.Collide)
                : overlapBuffer;
            if (overlaps != overlapBuffer) count = overlaps.Length;
            IInteractable closest = null;
            float closestDistance = float.PositiveInfinity;

            for (int i = 0; i < count; i++)
            {
                Collider candidateCollider = overlaps[i];
                if (candidateCollider == null ||
                    candidateCollider.transform.IsChildOf(transform))
                {
                    continue;
                }

                candidateCollider.GetComponentsInParent(
                    true,
                    behaviourBuffer);
                List<MonoBehaviour> behaviours = behaviourBuffer;
                for (int j = 0; j < behaviours.Count; j++)
                {
                    if (!(behaviours[j] is IInteractable candidate) ||
                        !seenInteractables.Add(candidate) ||
                        !PassesInteractionFilters(candidate) || !candidate.CanInteract(this))
                    {
                        continue;
                    }

                    float distance = (
                        candidate.InteractionPosition - transform.position).sqrMagnitude;
                    candidateBuffer.Add(candidate);
                    if (distance < closestDistance ||
                        (distance == closestDistance && ReferenceEquals(candidate, activeInteractable)))
                    {
                        closestDistance = distance;
                        closest = candidate;
                    }
                }
            }

            object group = (closest as IPrioritizedInteractable)?.InteractionPriorityGroup;
            if (group != null)
            {
                int bestPriority = ((IPrioritizedInteractable)closest).InteractionPriority;
                for (int index = 0; index < candidateBuffer.Count; index++)
                {
                    IInteractable candidate = candidateBuffer[index];
                    if (!(candidate is IPrioritizedInteractable ranked) ||
                        !ReferenceEquals(group, ranked.InteractionPriorityGroup)) continue;
                    float distance = (candidate.InteractionPosition - transform.position).sqrMagnitude;
                    int priority = ranked.InteractionPriority;
                    if (priority > bestPriority || (priority == bestPriority &&
                        (distance < closestDistance ||
                         (distance == closestDistance && ReferenceEquals(candidate, activeInteractable)))))
                    {
                        bestPriority = priority;
                        closestDistance = distance;
                        closest = candidate;
                    }
                }
            }
            candidateBuffer.Clear();
            seenInteractables.Clear();
            behaviourBuffer.Clear();
            Array.Clear(overlapBuffer, 0, overlapBuffer.Length);
            return closest;
        }

        private void SetActive(IInteractable interactable)
        {
            activeInteractable = interactable;
            if (promptView == null)
            {
                return;
            }

            promptView.SetPrompt(
                interactable == null
                    ? string.Empty
                    : interactable.PromptKey,
                interactable == null ? null : promptAction);
        }

        private static bool WasInteractPressed()
        {
            return GameInput.WasPressed(
                GameInputAction.Interact, GameInputContext.Contextual);
        }

        /// <summary>
        /// Whether the interact key is down this frame — the same three
        /// bindings <see cref="WasInteractPressed"/> reads, so a reader
        /// that borrows the key cannot drift from the key itself.
        /// </summary>
        public static bool IsInteractHeld()
        {
            return GameInput.IsHeld(GameInputAction.Interact);
        }
    }
}
