using UnityEngine;

namespace BarPromenade
{
    public enum NarrativeInteractionPhase { Idle, Positioning, Framing, Reading, Attempting, Outcome, Exiting, Activity }

    /// <summary>One owner of an inspection's rig, camera, pages, optional reply and input.</summary>
    [DefaultExecutionOrder(310)]
    [DisallowMultipleComponent]
    public sealed class NarrativeInteractionController : MonoBehaviour
    {
        private readonly BarMinigameModalLock modal = new BarMinigameModalLock();
        private readonly ContextualCameraDirector director = new ContextualCameraDirector();
        private PlayerInteractor listener;
        private PlayerAnimatedInteractionController animation;
        private PlayerCameraFollow follow;
        private InteractionPromptView view;
        private bool ownsAnimation, cameraStarted, exitingAnimation, confirmArmed;
        private int pageFrame, animationFinishedFrame;
        private bool completed;
        private bool playerPrepared;
        private float attemptElapsed;
        private float attemptSeconds;
        private bool inspectionAttempt;
        private bool activityStarted;
        public bool SelectedAnswerYes { get; private set; }
        public NarrativeInteraction Target { get; private set; }
        public NarrativeInteractionPhase Phase { get; private set; }
        public bool IsActive => Phase != NarrativeInteractionPhase.Idle;
        public int PageIndex { get; private set; }
        public NarrativePage CurrentPage => Target != null && PageIndex < Target.Definition.Pages.Count
            ? Target.Definition.Pages[PageIndex] : default;
        public ContextualCameraDirector CameraDirector => director;
        public string LastFailureReason { get; private set; } = string.Empty;

        public static NarrativeInteractionController For(PlayerInteractor interactor)
        {
            if (interactor == null) return null;
            var controller = interactor.GetComponent<NarrativeInteractionController>();
            return controller != null ? controller : interactor.gameObject.AddComponent<NarrativeInteractionController>();
        }

        public bool Begin(NarrativeInteraction target, PlayerInteractor interactor)
        {
            LastFailureReason = string.Empty;
            if (IsActive || IsPausedFor(target) || !isActiveAndEnabled || target == null || interactor == null ||
                !target.CanInteract(interactor) || BarMinigameModalLock.IsAnyLocked)
            { LastFailureReason = "Inspection admission refused"; return false; }
            var registry = interactor.GetComponentInChildren<Player3DAssetRegistry>();
            animation = interactor.GetComponent<PlayerAnimatedInteractionController>();
            follow = Camera.main != null ? Camera.main.GetComponent<PlayerCameraFollow>() : null;
            view = interactor.PromptView;
            if (registry == null ||
                animation == null || !animation.IsInitialized || !animation.isActiveAndEnabled ||
                animation.IsActive || follow == null || view == null || !view.isActiveAndEnabled || view.HasHeldPage ||
                !PlayerDialogueActions.TryAttach(registry))
            { LastFailureReason = "Hero, camera, animation bank or lower UI unavailable"; return false; }
            if (!modal.TryCaptureAndDisable(interactor, follow, FindAnyObjectByType<IntoxicationHudView>()))
            { LastFailureReason = "Another modal owns input"; return false; }
            listener = interactor; Target = target; PageIndex = 0;
            attemptElapsed = attemptSeconds = 0f; inspectionAttempt = false; SelectedAnswerYes = false;
            LastFailureReason = string.Empty;
            Phase = NarrativeInteractionPhase.Positioning;
            ownsAnimation = cameraStarted = exitingAnimation = confirmArmed = activityStarted = false;
            completed = false;
            animationFinishedFrame = -1;
            GameCursor.Capture(this, CursorLockMode.None, false);
            try
            {
                playerPrepared = true;
                target.PreparePlayer(interactor);
                NarrativeStagingPlan staging = target.Staging;
                ownsAnimation = animation.BeginPositioned(PlayerDialogueActions.CreateListeningDefinition(),
                    staging.Entry, staging.ActionHip, staging.Exit, staging.InitialVerticalTolerance);
                if (!ownsAnimation)
                {
                    LastFailureReason = "Positioned Begin rejected; height delta=" +
                        Mathf.Abs(interactor.transform.position.y - staging.Entry.RootPosition.y).ToString("F3") +
                        ", tolerance=" + staging.InitialVerticalTolerance.ToString("F3");
                    RestoreImmediate(); return false;
                }
                target.SetSession(this);
                return true;
            }
            catch { RestoreImmediate(); throw; }
        }

        public bool Confirm()
        {
            if ((Phase != NarrativeInteractionPhase.Reading && Phase != NarrativeInteractionPhase.Outcome) ||
                Paused || Time.frameCount <= pageFrame ||
                !GameInput.CanRead(GameInputContext.Menu)) return false;
            if (Target.Definition.IsSilent) { Cancel(); completed = true; return true; }
            if (Phase == NarrativeInteractionPhase.Outcome) { Cancel(); return true; }
            if (PageIndex + 1 == Target.Definition.Pages.Count && Target.Confirmation != null)
            {
                if (!SelectedAnswerYes) { Cancel(); return true; }
                BeginAttempt(Target.Confirmation.AttemptSeconds, false);
            }
            else if (PageIndex + 1 == Target.Definition.Pages.Count) { Cancel(); completed = true; }
            else { PageIndex++; ShowPage(); }
            return true;
        }

        public bool SelectAnswer(bool yes)
        {
            if (Paused || Phase != NarrativeInteractionPhase.Reading || Target.Confirmation == null ||
                !view.SelectHeldAnswer(this, yes)) return false;
            SelectedAnswerYes = yes; return true;
        }

        private bool ChooseAnswer(bool yes) => SelectAnswer(yes) && Confirm();

        public void Cancel()
        {
            completed = false;
            if (!IsActive || Phase == NarrativeInteractionPhase.Exiting) return;
            EndActivity();
            if (Target != null) Target.SampleAttempt(0f);
            if (view != null) view.ReleaseHeldPage(this);
            Phase = NarrativeInteractionPhase.Exiting;
            GameCursor.Capture(this, CursorLockMode.None, false);
            if (ownsAnimation && animation != null && animation.Phase == PlayerAnimatedInteractionPhase.Positioning)
                animation.CancelActiveInteraction();
            AdvanceExit();
        }

        private void Update()
        {
            if (!IsActive) return;
            if (Target == null || !Target.isActiveAndEnabled || Target.SubjectRoot == null ||
                !Target.SubjectRoot.gameObject.activeInHierarchy || listener == null || !listener.isActiveAndEnabled ||
                animation == null || !animation.isActiveAndEnabled || follow == null || !follow.isActiveAndEnabled ||
                view == null || !view.isActiveAndEnabled || SceneTransitionService.IsTransitioning)
            { RestoreImmediate(); return; }
            if (Paused) return;
            if (GameInput.WasPressed(GameInputAction.Cancel, GameInputContext.Menu)) Cancel();
            switch (Phase)
            {
                case NarrativeInteractionPhase.Positioning:
                    if (!animation.IsActive)
                    { LastFailureReason = "Positioned approach did not reach the authored standing pose"; RestoreImmediate(); return; }
                    if (animation.Phase == PlayerAnimatedInteractionPhase.Entering || animation.Phase == PlayerAnimatedInteractionPhase.Looping)
                    {
                        cameraStarted = director.BeginObject(follow, Target.SubjectRoot, Target.Staging.FocusBounds,
                            listener.transform, Target.Staging.CameraSideHint, Target.Staging.CameraMode,
                            Target.Staging.CameraFront, Target.Staging.MaximumCameraHeight, Target.Staging.AuthoredFocusBoundsOnly,
                            Target.Staging.CameraTransition, Target.PlayerToHide);
                        if (!cameraStarted)
                        { LastFailureReason = "Object framing rejected: " + director.LastRejectedShotReason; Cancel(); return; }
                        Phase = NarrativeInteractionPhase.Framing;
                    }
                    break;
                case NarrativeInteractionPhase.Framing:
                    if (director.IsSettled && animation.Phase == PlayerAnimatedInteractionPhase.Looping)
                    {
                        if (Target.Activity != null)
                        {
                            activityStarted = true;
                            if (!Target.Activity.BeginActivity(listener))
                            { LastFailureReason = "World activity admission refused"; Cancel(); break; }
                            Phase = NarrativeInteractionPhase.Activity;
                        }
                        else if (Target.InspectionAttemptSeconds > 0f) BeginAttempt(Target.InspectionAttemptSeconds, true);
                        else ShowPage();
                    }
                    break;
                case NarrativeInteractionPhase.Activity:
                    Target.Activity.TickActivity(Time.deltaTime);
                    GameCursor.Capture(this, CursorLockMode.None, Target.Activity.ActivityCursorVisible);
                    if (Target.Activity.IsActivityComplete) { Cancel(); completed = true; }
                    break;
                case NarrativeInteractionPhase.Reading:
                case NarrativeInteractionPhase.Outcome:
                    if (!Target.Definition.IsSilent && !view.IsHeldBy(this)) { RestoreImmediate(); return; }
                    if (Time.frameCount > pageFrame)
                    {
                        bool choice = Phase == NarrativeInteractionPhase.Reading && Target.Confirmation != null &&
                            PageIndex + 1 == Target.Definition.Pages.Count;
                        GameInputAction confirmAction = choice ? GameInputAction.Confirm : GameInputAction.Interact;
                        if (!confirmArmed) confirmArmed = !GameInput.IsHeld(confirmAction, GameInputContext.Menu);
                        if (choice && GameInput.ReadMenuSelectionDelta(GameInputContext.Menu) != 0)
                            SelectAnswer(!SelectedAnswerYes);
                        if (confirmArmed && GameInput.WasPressed(confirmAction, GameInputContext.Menu)) Confirm();
                    }
                    break;
                case NarrativeInteractionPhase.Attempting:
                    attemptElapsed += Time.deltaTime;
                    Target.SampleAttempt(Mathf.Clamp01(attemptElapsed / attemptSeconds));
                    if (attemptElapsed >= attemptSeconds)
                    {
                        Target.SampleAttempt(0f);
                        if (inspectionAttempt) ShowPage();
                        else ShowOutcome();
                    }
                    break;
                case NarrativeInteractionPhase.Exiting:
                    AdvanceExit();
                    break;
            }
            if (IsActive && Phase != NarrativeInteractionPhase.Exiting && !animation.IsActive) RestoreImmediate();
        }

        private void BeginAttempt(float seconds, bool beforeFirstPage)
        {
            view.ReleaseHeldPage(this); GameCursor.Capture(this, CursorLockMode.None, false);
            inspectionAttempt = beforeFirstPage; attemptSeconds = seconds;
            Phase = NarrativeInteractionPhase.Attempting;
            attemptElapsed = 0f; Target.SampleAttempt(0f);
        }

        private void ShowPage()
        {
            if (Target.Definition.IsSilent)
            {
                Phase = NarrativeInteractionPhase.Reading; pageFrame = Time.frameCount;
                confirmArmed = false; GameCursor.Capture(this, CursorLockMode.None, false);
                return;
            }
            NarrativePage page = CurrentPage;
            bool thought = page.Kind == NarrativePageKind.HeroThought && !page.Compact &&
                string.IsNullOrWhiteSpace(page.AttributionKey);
            string heading = page.Compact || thought ? null : !string.IsNullOrWhiteSpace(page.AttributionKey)
                ? page.AttributionKey : "narrative.page.document";
            string controls = PageIndex + 1 < Target.Definition.Pages.Count ? "narrative.controls.next" : "narrative.controls.close";
            if (PageIndex + 1 == Target.Definition.Pages.Count && !string.IsNullOrWhiteSpace(Target.CompletionActionKey))
            {
                controls = Target.CompletionActionKey;
                thought = false;
            }
            bool confirmation = PageIndex + 1 == Target.Definition.Pages.Count && Target.Confirmation != null;
            bool held = confirmation
                ? view.TryHoldConfirmation(this, page.TextKey, Target.Confirmation.YesKey, Target.Confirmation.NoKey, ChooseAnswer,
                    requiresRunningGameTime: Target.Definition.RequiresRunningGameTime)
                : view.TryHoldPage(this, page.TextKey, heading, thought ? null : controls, Confirm, compact: page.Compact,
                    textOnly: thought,
                    requiresRunningGameTime: Target.Definition.RequiresRunningGameTime);
            if (!held) { Cancel(); return; }
            SelectedAnswerYes = false;
            Phase = NarrativeInteractionPhase.Reading; pageFrame = Time.frameCount;
            confirmArmed = false; GameCursor.Capture(this, CursorLockMode.None, true);
        }

        private void ShowOutcome()
        {
            // An explicitly authored silent outcome uses the same lower page;
            // the closed prop remains framed until the player dismisses it.
            if (!view.TryHoldPage(this, Target.Confirmation.ReplyKey, null,
                "narrative.controls.close", Confirm, compact: true,
                requiresRunningGameTime: Target.Definition.RequiresRunningGameTime)) { Cancel(); return; }
            Phase = NarrativeInteractionPhase.Outcome; pageFrame = Time.frameCount;
            confirmArmed = false; GameCursor.Capture(this, CursorLockMode.None, true);
        }

        private void AdvanceExit()
        {
            if (cameraStarted && !director.IsReturning && !director.IsFinished) director.BeginExit();
            if (ownsAnimation && animation != null && animation.IsActive)
            {
                if (!exitingAnimation && animation.Phase == PlayerAnimatedInteractionPhase.Looping)
                    exitingAnimation = animation.RequestExitWithPoseTransition(1f, PlayerDialogueActions.ExitPlaybackSeconds);
                return;
            }
            if (animationFinishedFrame < 0) animationFinishedFrame = Time.frameCount;
        }

        private void LateUpdate()
        {
            if (!IsActive || Paused) return;
            if (cameraStarted)
            {
                director.Tick(Time.deltaTime);
                if (Phase != NarrativeInteractionPhase.Exiting &&
                    (director.IsFinished || director.IsSettled && !director.CurrentShotIsClear))
                { LastFailureReason = "Object shot lost: " + director.LastRejectedShotReason; Cancel(); return; }
            }
            if (Phase == NarrativeInteractionPhase.Exiting && animationFinishedFrame >= 0 &&
                Time.frameCount > animationFinishedFrame && (!cameraStarted || director.IsFinished)) Restore(true);
        }

        public void RestoreImmediate() => Restore(false);

        private void Restore(bool allowCompletion)
        {
            if (!IsActive && !modal.IsLocked) return;
            NarrativeInteraction completedTarget = allowCompletion && completed ? Target : null;
            PlayerInteractor completedListener = listener;
            completed = false;
            if (Target != null) Target.SampleAttempt(0f);
            EndActivity();
            Phase = NarrativeInteractionPhase.Idle;
            if (view != null) view.ReleaseHeldPage(this);
            if (ownsAnimation && animation != null) animation.CancelActiveInteraction();
            ownsAnimation = false;
            director.RestoreImmediate(); cameraStarted = false;
            GameCursor.Release(this);
            try
            {
                if (playerPrepared)
                {
                    playerPrepared = false;
                    if (Target != null) Target.RestorePlayer(listener);
                }
            }
            finally
            {
                modal.Restore();
                Target = null; listener = null; animation = null; follow = null; view = null;
            }
            if (completedTarget != null && completedTarget.isActiveAndEnabled &&
                completedListener != null && completedListener.isActiveAndEnabled && !SceneTransitionService.IsTransitioning)
                completedTarget.Complete(completedListener);
        }

        private bool Paused => IsPausedFor(Target);
        private void EndActivity()
        {
            if (!activityStarted) return;
            activityStarted = false;
            // A faulty optional adapter must not strand the shared camera/input lease.
            try { Target?.Activity?.EndActivity(); }
            catch (System.Exception exception) { Debug.LogException(exception); }
        }
        private static bool IsPausedFor(NarrativeInteraction target) =>
            PauseMenuController.IsAnyPaused || GameTimeScaleRuntime.IsPaused ||
            (target == null || target.Definition == null || target.Definition.RequiresRunningGameTime) &&
            !GameSessionState.IsGameTimeRunning;
        private void OnDisable() => RestoreImmediate();
        private void OnDestroy() => RestoreImmediate();
    }
}
