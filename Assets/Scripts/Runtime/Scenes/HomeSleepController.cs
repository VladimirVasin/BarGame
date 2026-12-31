using System;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BarPromenade
{
    public enum HomeSleepPhase { Idle, LyingDown, FaceHold, Nightmare, Cut, Startle, Waking, Recovering, Returning, AwaitingStandUp, OpeningSleep, OpeningContact, OpeningAftershock }

    /// <summary>Owns the ordinary bed's finite camera sequence; the shared action owns the rig.</summary>
    [DefaultExecutionOrder(350)]
    [DisallowMultipleComponent]
    public sealed class HomeSleepController : MonoBehaviour
    {
        public const float PushSeconds = 2.5f;
        public const float FaceHoldSeconds = 3f;
        public const float NightmareSeconds = 1.2f;
        public const float CutSeconds = 2.1f;
        public const float MontageLeadSeconds = .1f;
        public const float MontageBeatSeconds = .3f;
        public const int MontageBeatCount = 6;
        public const float StartleSeconds = .65f;
        private const float OpeningAftershockSeconds = 7.2f;
        public const float CameraReturnSeconds = 6.8f;
        public const float FaceCameraDistanceScale = .96f;
        private const float CutCommitSeconds = 1.92f;
        private readonly BarMinigameModalLock modal = new BarMinigameModalLock();
        private readonly ContextualCameraDirector cameraDirector = new ContextualCameraDirector();
        private readonly HomeSleepAudioCue.Sequence bedAudio = new HomeSleepAudioCue.Sequence();
        private HomeInteriorRoot home;
        private HomeApartmentDressing wearPreview;
        private Transform head;
        private Player3DCharacterPresentation hero;
        private float elapsed;
        private float wakeElapsed;
        private float seatedIdleElapsed, idleExitElapsed;
        private int cutFrame;
        private bool cameraAcquired;
        private bool committed;
        private bool ownsFace;
        private PlayerFacialExpression appliedFace;
        private int montageStartLevel, montageBeat;
        private bool montageBeatRevealed;
        private bool wakeCompleted;
        private bool cameraReturned;
        private Func<IInteractable, bool> standUpFilter;
        private Vector3 trackedFace, faceVelocity, wakeStartOffset, wakeStartUp, wakeFocusOffset;
        private bool faceTrackingInitialized;
        private bool normalOpening;
        internal OpeningNightmareStage OpeningDream { get; private set; }
        internal OpeningWakeWriting WakeWriting { get; private set; }
        private IDisposable seatedCameraHold;
        private bool finishingAlarm;

        public HomeSleepPhase Phase { get; private set; }
        public bool IsActive => Phase != HomeSleepPhase.Idle;
        public HomeSleepAudioCue.Sequence BedAudio => bedAudio;
        public float PhaseElapsedSeconds => elapsed;
        public bool IsCameraReturning => cameraAcquired && cameraDirector.IsReturning;
        public bool WaitingForStandUp => Phase == HomeSleepPhase.AwaitingStandUp ||
            (Phase == HomeSleepPhase.Recovering && normalOpening && seatedCameraHold != null);
        public bool PlayingOpeningDream => Phase == HomeSleepPhase.OpeningSleep && cameraAcquired;
        public bool IsNormalOpening => normalOpening && IsActive;
        private PlayerFacialExpression AwakeExpression => normalOpening
            ? PlayerFacialExpression.Neutral : PlayerFacialExpression.Tense;
        public bool IsScreenDark
        {
            get
            {
                if (Phase != HomeSleepPhase.Cut) return false;
                float montage = elapsed - MontageLeadSeconds;
                if (montage < 0f || montage >= MontageBeatCount * MontageBeatSeconds) return true;
                float beat = montage % MontageBeatSeconds;
                return beat < .055f || beat >= .28f;
            }
        }

        public void Initialize(HomeInteriorRoot root)
        {
            if (home != null && home.AnimatedInteraction != null)
                home.AnimatedInteraction.InteractionCompleted -= HandleBedCompleted;
            home = root != null ? root : throw new ArgumentNullException(nameof(root));
            hero = home.Player.Visual as Player3DCharacterPresentation;
            head = hero != null ? hero.Registry.Anchors.Head : null;
            if (head == null) throw new InvalidOperationException("Sleep requires the production hero's head anchor.");
            home.Bed.BindSleepPresentation(this);
            standUpFilter = candidate => ReferenceEquals(candidate, home.Bed);
            home.AnimatedInteraction.InteractionCompleted += HandleBedCompleted;
        }

        public bool TryBegin() => Begin(false);
        public bool TryBeginOpening() => Begin(true);

        private bool Begin(bool opening)
        {
            if (!isActiveAndEnabled || IsActive || home == null || head == null || home.Bed == null ||
                SceneTransitionService.IsTransitioning ||
                !modal.TryCaptureAndDisable(home.Player.Interactor, home.CameraFollow,
                    home.IntoxicationHud, BarMinigameModalLockOptions.FullscreenWithPause)) return false;
            normalOpening = opening;
            Phase = opening ? HomeSleepPhase.OpeningSleep : HomeSleepPhase.LyingDown;
            elapsed = 0f;
            wakeElapsed = 0f;
            seatedIdleElapsed = idleExitElapsed = 0f;
            bedAudio.Reset();
            faceTrackingInitialized = false;
            wakeFocusOffset = Vector3.zero;
            faceVelocity = Vector3.zero;
            committed = cameraAcquired = false;
            ownsFace = false;
            wakeCompleted = false;
            cameraReturned = false;
            montageStartLevel = Mathf.Max(GameSessionState.HeroCorruptionLevel,
                hero.CorruptionAppearance.AppliedLevel);
            montageBeat = -1;
            montageBeatRevealed = false;
            try
            {
                if (opening ? home.Bed.BeginSleeping() : home.Bed.BeginPositionedSleep())
                {
                    if (!opening) return true;
                    OpeningDream = new OpeningNightmareStage(home, cameraDirector, hero.Registry.Anchors);
                    cameraAcquired = OpeningDream.Begin();
                    if (cameraAcquired && SetFace(PlayerFacialExpression.ClosedBlink))
                    {
                        home.Player.Interactor.SetInputEnabled(false);
                        return true;
                    }
                    Restore(true);
                    return false;
                }
                Restore(false);
                return false;
            }
            catch
            {
                Restore(true);
                throw;
            }
        }

        private void LateUpdate()
        {
            if (!IsActive && WakeWriting == null) return;
            bool paused = PauseMenuController.IsAnyPaused || GameTimeScaleRuntime.IsPaused;
            if (WakeWriting != null && !WakeWriting.Tick(Time.deltaTime, paused)) ClearWakeWriting();
            if (!IsActive) return;
            if (home == null || head == null || home.Bed == null || !home.Bed.isActiveAndEnabled ||
                SceneTransitionService.IsTransitioning ||
                (!home.Bed.OwnsActiveInteraction && !wakeCompleted))
            { Restore(true); return; }
            HomeSleepAudioCue.SetPaused(home.Audio, this, paused);
            OpeningDream?.SetPaused(paused);
            if (paused) return;
            float dt = Time.deltaTime;
            if (wakeCompleted)
            {
                Restore(false);
                return;
            }
            bedAudio.Tick(home, this, Phase, normalOpening, wakeElapsed);
            switch (Phase)
            {
                case HomeSleepPhase.OpeningSleep:
                    elapsed += dt;
                    if (OpeningDream.Phase == OpeningDreamPhase.Contact)
                    {
                        if (!LandOnSleeper()) Restore(true);
                    }
                    else OpeningDream.Advance(dt);
                    break;
                case HomeSleepPhase.OpeningContact:
                    elapsed += dt;
                    if (!UpdateFaceCamera(dt, waking: true)) { Restore(true); return; }
                    if (elapsed < .36f) break;
                    if (!SetFace(PlayerFacialExpression.Horror) ||
                        hero.CurrentFacialExpression != PlayerFacialExpression.Horror ||
                        !GameSessionState.TryStartPreparedGameTime()) { Restore(true); return; }
                    Phase = HomeSleepPhase.OpeningAftershock;
                    elapsed = wakeElapsed = 0f;
                    break;
                case HomeSleepPhase.OpeningAftershock:
                    wakeElapsed += dt;
                    elapsed = wakeElapsed;
                    if (finishingAlarm && wakeElapsed >= .38f) StopOpeningAlarm();
                    var expression = wakeElapsed < .9f ? PlayerFacialExpression.Horror :
                        wakeElapsed < 2.75f ? PlayerFacialExpression.Tense :
                        wakeElapsed < 2.88f ? PlayerFacialExpression.ClosedBlink : PlayerFacialExpression.Watchful;
                    if (!SetFace(expression) || !SetBody(0f, 0f, wakeElapsed, openingAftershock: true) ||
                        !UpdateFaceCamera(dt, waking: true)) { Restore(true); return; }
                    if (wakeElapsed >= OpeningAftershockSeconds)
                    {
                        if (!home.Bed.RequestOpeningNightmareRise()) { Restore(true); return; }
                        Phase = HomeSleepPhase.Waking;
                        elapsed = 0f;
                    }
                    break;
                case HomeSleepPhase.LyingDown:
                    if (home.AnimatedInteraction.Phase == PlayerAnimatedInteractionPhase.Positioning) return;
                    if (!UpdateFaceCamera(dt)) { Restore(true); return; }
                    if (cameraDirector.IsSettled && home.AnimatedInteraction.Phase == PlayerAnimatedInteractionPhase.Looping)
                    {
                        if (!SetFace(PlayerFacialExpression.ClosedBlink)) { Restore(true); return; }
                        Phase = HomeSleepPhase.FaceHold; elapsed = 0f;
                    }
                    break;
                case HomeSleepPhase.FaceHold:
                    if (!UpdateFaceCamera(dt)) { Restore(true); return; }
                    elapsed += dt;
                    if (elapsed >= FaceHoldSeconds)
                    { Phase = HomeSleepPhase.Nightmare; elapsed = 0f; }
                    break;
                case HomeSleepPhase.Nightmare:
                    elapsed += dt;
                    float tension = elapsed / NightmareSeconds;
                    float nightmare = Mathf.SmoothStep(0f, 1f, tension / .62f) *
                        (1f - .7f * Mathf.SmoothStep(0f, 1f, (tension - .78f) / .22f));
                    if (!SetBody(nightmare, 0f, elapsed) || !UpdateFaceCamera(dt)) { Restore(true); return; }
                    if (elapsed >= NightmareSeconds)
                    {
                        Phase = HomeSleepPhase.Cut; elapsed = 0f; cutFrame = Time.frameCount;
                        HomeSleepAudioCue.Trigger(home.Audio, this);
                    }
                    break;
                case HomeSleepPhase.Cut:
                    // At least one actually rendered dark frame precedes the atomic handoff,
                    // even if a hitch crosses the complete nominal cut duration.
                    if (Time.frameCount <= cutFrame) return;
                    elapsed += dt;
                    float nextBeat = MontageLeadSeconds + (montageBeat + 1) * MontageBeatSeconds;
                    float reveal = MontageLeadSeconds + montageBeat * MontageBeatSeconds + .08f;
                    if (montageBeat >= 0 && !montageBeatRevealed && elapsed >= reveal)
                    {
                        // The frame after a hitch must reveal this form before
                        // the next covered stage can replace it.
                        elapsed = reveal;
                        montageBeatRevealed = true;
                    }
                    else if (montageBeat < MontageBeatCount - 1 && elapsed >= nextBeat)
                    {
                        // Even a hitch presents every authored stage under a
                        // covered boundary, rather than skipping to the last.
                        montageBeat++;
                        montageBeatRevealed = false;
                        elapsed = nextBeat;
                        if (montageBeat == 0) wearPreview = home.Room.GetComponent<HomeApartmentDressing>();
                        if (wearPreview) wearPreview.PreviewSleepWear((montageBeat + 1f) / MontageBeatCount);
                        int level = montageStartLevel + Mathf.CeilToInt(
                            (HeroCorruptionRules.LastLevel - montageStartLevel) *
                            ((montageBeat + 1f) / MontageBeatCount));
                        if (hero.CorruptionAppearance.AppliedLevel != level)
                        {
                            hero.CorruptionAppearance.ApplyLevel(level);
                            hero.TrySetContextualFacialExpression(this, appliedFace);
                        }
                    }
                    if (!SetBody(.3f * (1f - Mathf.Clamp01(elapsed / CutCommitSeconds)), 0f,
                            NightmareSeconds + elapsed) || !UpdateFaceCamera(dt))
                    { Restore(true); return; }
                    if (!committed && elapsed >= CutCommitSeconds)
                    {
                        if (!home.ApartmentDays.CommitSleepAppearance(home.Bed)) { Restore(true); return; }
                        committed = true;
                        wearPreview = null;
                        // Keep a committed dark frame before revealing the waking room.
                        elapsed = CutCommitSeconds;
                        return;
                    }
                    if (committed && elapsed >= CutSeconds)
                    {
                        Phase = HomeSleepPhase.Startle; elapsed = 0f;
                        wakeStartOffset = cameraDirector.CurrentShotPose.position - trackedFace;
                        wakeStartUp = cameraDirector.CurrentShotPose.up;
                        if (!SetFace(PlayerFacialExpression.Horror) || !SetBody(0f, 0f, 0f))
                        { Restore(true); return; }
                    }
                    break;
                case HomeSleepPhase.Startle:
                    elapsed += dt;
                    float startle = Mathf.SmoothStep(0f, 1f, elapsed / .10f) *
                        (1f - Mathf.SmoothStep(0f, 1f, (elapsed - .14f) / (StartleSeconds - .14f)));
                    if (!SetBody(0f, 0f, elapsed, startle) || !UpdateFaceCamera(dt, waking: true))
                    { Restore(true); return; }
                    if (elapsed >= StartleSeconds)
                    {
                        if (!home.Bed.RequestStartledWake()) { Restore(true); return; }
                        SetFace(AwakeExpression);
                        Phase = HomeSleepPhase.Waking; elapsed = wakeElapsed = 0f;
                    }
                    break;
                case HomeSleepPhase.Waking:
                case HomeSleepPhase.Recovering:
                    wakeElapsed += dt;
                    if (finishingAlarm && wakeElapsed >= .38f) StopOpeningAlarm();
                    if (home.Bed.WakeRecoveryActive)
                    {
                        Phase = HomeSleepPhase.Recovering;
                        float recovery = home.Bed.WakeRecoveryProgress;
                        float recoverySeconds = normalOpening ? HomeBedInteraction.OpeningWakeRecoverySeconds :
                            HomeBedInteraction.WakeRecoveryHoldSeconds;
                        elapsed = recovery * recoverySeconds;
                        float envelope = Mathf.SmoothStep(0f, 1f, recovery / .24f) *
                            (1f - Mathf.SmoothStep(0f, 1f, (recovery - .53f) / .47f));
                        if (!SetBody(0f, envelope, wakeElapsed)) { Restore(true); return; }
                        SetFace(recovery > .30f && recovery < .30f + .32f / recoverySeconds
                            ? PlayerFacialExpression.ClosedBlink : AwakeExpression);
                    }
                    else
                    {
                        Phase = HomeSleepPhase.Waking;
                        elapsed = wakeElapsed;
                        if (cameraReturned)
                        {
                            seatedIdleElapsed += dt;
                            idleExitElapsed += dt;
                            if (!SetBody(0f, 0f, seatedIdleElapsed,
                                seatedIdle: 1f - Mathf.SmoothStep(0f, 1f, idleExitElapsed / .35f)))
                            { Restore(true); return; }
                        }
                        else if (!SetBody(0f, 0f, wakeElapsed)) { Restore(true); return; }
                    }
                    if (!cameraReturned)
                    {
                        if (seatedCameraHold == null && !UpdateFaceCamera(dt, waking: true))
                        { Restore(true); return; }
                        if (normalOpening && home.Bed.WakeRecoveryActive && seatedCameraHold == null)
                        {
                            seatedCameraHold = home.CameraFollow.SuspendPresentation();
                            WakeWriting = new OpeningWakeWriting(home);
                            home.Player.Interactor.SetInteractionFilter(this, standUpFilter);
                            home.Player.Interactor.SetInputEnabled(true);
                        }
                        if (home.Bed.WakeRecoveryActive && home.Bed.WakeRecoveryProgress >= 1f)
                        {
                            if (normalOpening)
                            {
                                Phase = HomeSleepPhase.AwaitingStandUp;
                                elapsed = 0f;
                                break;
                            }
                            HomeCameraShot destination = home.FixedCamera.ActiveShot;
                            Pose rest = new Pose(destination.Position, destination.Rotation);
                            if (!cameraDirector.BeginExitToFixedShot(
                                    rest, destination.FieldOfView, destination.Focus))
                            { Restore(true); return; }
                            Phase = HomeSleepPhase.Returning;
                            elapsed = 0f;
                        }
                    }
                    break;
                case HomeSleepPhase.Returning:
                    elapsed += dt;
                    if (!UpdateSeatedIdle(dt)) { Restore(true); return; }
                    cameraDirector.Tick(dt);
                    if (cameraDirector.IsFinished)
                    {
                        cameraAcquired = false;
                        cameraReturned = true;
                        // Hold the authored sofa composition until the hero finishes standing.
                        home.Player.Interactor.SetInteractionFilter(this, standUpFilter);
                        home.Player.Interactor.SetInputEnabled(true);
                        Phase = HomeSleepPhase.AwaitingStandUp;
                        elapsed = 0f;
                    }
                    break;
                case HomeSleepPhase.AwaitingStandUp:
                    if (!UpdateSeatedIdle(dt)) { Restore(true); return; }
                    break;
            }
        }

        public bool TryStandUp()
        {
            if (!WaitingForStandUp || !GameInput.CanRead(GameInputContext.Contextual) ||
                !home.Bed.RequestStandUpFromRecovery(allowEarlyRelease: normalOpening)) return false;
            WakeWriting?.Scatter();
            ReleaseSeatedCamera();
            if (normalOpening && cameraAcquired)
            {
                // Start the operator's retreat exactly on the held title frame.
                Camera lens = home.CameraFollow.Camera;
                Pose held = new Pose(lens.transform.position, lens.transform.rotation);
                float fov = lens.fieldOfView;
                cameraDirector.RestoreImmediate();
                cameraAcquired = false;
                cameraReturned = true;
                home.CameraFollow.SetFixedPose(held.position, held.rotation, fov);
            }
            home.CameraFollow.BeginSofaShot(home, fromSeat: true);
            home.Player.Interactor.SetInputEnabled(false);
            idleExitElapsed = 0f;
            SetFace(AwakeExpression);
            Phase = HomeSleepPhase.Waking;
            return true;
        }

        private bool LandOnSleeper()
        {
            if (GameSessionState.IsGameTimeRunning) return false;
            trackedFace = head.position + Vector3.up * .065f;
            faceTrackingInitialized = true;
            wakeStartOffset = OpeningDream.ContactPose.position - trackedFace;
            wakeFocusOffset = OpeningDream.ContactFocus - trackedFace;
            wakeStartUp = OpeningDream.ContactPose.rotation * Vector3.up;
            home.BedSurface?.PressMattressAtWake(hero.Registry.Anchors.RightGrip.position);
            OpeningDream.HandOffRing();
            finishingAlarm = true;
            OpeningDream.Dispose();
            OpeningDream = null;
            Phase = HomeSleepPhase.OpeningContact;
            elapsed = wakeElapsed = 0f;
            return true;
        }

        private void StopOpeningAlarm()
        {
            if (finishingAlarm && home != null) home.AlarmClock?.StopRinging();
            finishingAlarm = false;
        }

        public void CancelOpening() { if (normalOpening && IsActive) Restore(true); }

        private void HandleBedCompleted()
        {
            if (Phase == HomeSleepPhase.Waking || Phase == HomeSleepPhase.Recovering)
                wakeCompleted = true;
        }

        private bool SetFace(PlayerFacialExpression expression)
        {
            if (ownsFace && appliedFace == expression) return true;
            if (hero == null || !hero.TrySetContextualFacialExpression(this, expression)) return false;
            ownsFace = true;
            appliedFace = expression;
            return true;
        }

        private bool SetBody(float nightmare, float recovery, float seconds, float startle = 0f,
            float seatedIdle = 0f, bool openingAftershock = false) => hero != null && hero.TrySetSleepBodyPresentation(
                this, nightmare, recovery, seconds, startle, seatedIdle, openingAftershock);

        private bool UpdateSeatedIdle(float dt)
        {
            seatedIdleElapsed += dt;
            float blink = seatedIdleElapsed % 4.7f;
            return SetBody(0f, 0f, seatedIdleElapsed,
                    seatedIdle: Mathf.SmoothStep(0f, 1f, seatedIdleElapsed / .6f)) &&
                SetFace(blink >= 3.2f && blink < 3.34f
                    ? PlayerFacialExpression.ClosedBlink : AwakeExpression);
        }

        private bool UpdateFaceCamera(float dt, bool waking = false)
        {
            Vector3 footward = home.Room.TransformDirection(home.BedInteractionPlan.HeadToFootAxis).normalized;
            Vector3 roomSide = home.Room.right;
            // Pull back after the gasp so the hand is visible before it takes weight.
            float pull = (Phase == HomeSleepPhase.Startle ? Mathf.Min(elapsed, StartleSeconds)
                : StartleSeconds + wakeElapsed) - .16f;
            float reframe = !waking ? 0f : SmoothCameraProgress(normalOpening ? wakeElapsed / 6.4f : pull / .85f);
            Vector3 target = head.position + Vector3.up * .065f;
            Transform mouth = hero.Registry.Anchors.Mouth;
            if (waking && mouth != null)
                target = Vector3.Lerp(target, mouth.position + Vector3.up * .065f, reframe);
            if (!faceTrackingInitialized)
            {
                trackedFace = target;
                faceTrackingInitialized = true;
            }
            trackedFace = Vector3.SmoothDamp(trackedFace, target, ref faceVelocity,
                waking ? .045f : .12f, Mathf.Infinity, dt);
            Vector3 focus = trackedFace;
            Vector3 position = focus + (Vector3.up * .53f + roomSide * .23f + footward * .04f) *
                FaceCameraDistanceScale;
            // The ordinary sleep has time for one quiet step away and back
            // before the nightmare. Keep the entry and wake contacts unchanged.
            if (Phase == HomeSleepPhase.FaceHold)
            {
                float t = Mathf.Clamp01(elapsed / FaceHoldSeconds);
                float retreat = Mathf.Sin(Mathf.PI * t);
                float slide = Mathf.Sin(Mathf.PI * Mathf.InverseLerp(.14f, 1f, t));
                position += (roomSide * .055f + Vector3.up * .035f) * (retreat * retreat)
                    + footward * (.035f * slide * slide);
            }
            Pose pose = new Pose(position, Quaternion.LookRotation(focus - position, -footward));
            float fov = 38f;
            if (waking)
            {
                Vector3 offset = Vector3.Lerp(wakeStartOffset,
                    roomSide + Vector3.up * .13f + footward * .13f, reframe);
                position = trackedFace + offset;
                focus = trackedFace + wakeFocusOffset * (1f - reframe);
                fov = Mathf.Lerp(normalOpening ? OpeningNightmareStage.ContactFov : 38f, 42f, reframe);
                if (!normalOpening)
                {
                    // Keep the lens steady across the two pushes and boot landings.
                    // Return to the face during the first seated breath.
                    float wide = reframe *
                        (1f - SmoothCameraProgress(home.Bed.WakeRecoveryProgress / .36f));
                    Vector3 seat = home.Room.TransformPoint(home.BedInteractionPlan.SeatHipPosition);
                    Vector3 framing = seat + Vector3.up * .18f;
                    position = Vector3.Lerp(position, framing + roomSide * 2.38f +
                        Vector3.up * .66f - footward * .86f, wide);
                    focus = Vector3.Lerp(focus, framing, wide);
                    fov = Mathf.Lerp(fov, 45f, wide);
                }
                else if (wakeElapsed > OpeningAftershockSeconds - 1.2f)
                {
                    float push = SmoothCameraProgress((wakeElapsed - OpeningAftershockSeconds + 1.2f) / 2f);
                    float seated = home.AnimatedInteraction.Phase == PlayerAnimatedInteractionPhase.Exiting
                        ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.28f,
                            HomeBedInteractionPlan.ExitSeatArrivalProgress, home.AnimatedInteraction.ClipProgress)) : 0f;
                    // The titles need space above his shoulders only once he is sitting.
                    position += (roomSide * 1.65f + Vector3.up * .24f) * push;
                    focus += (footward * .28f - Vector3.up * .18f) * (push - seated);
                    focus += Vector3.up * (.32f * seated);
                    fov = Mathf.Lerp(fov, 48f, push);
                }
                // Preserve the precise dream contact, then sidestep towards the
                // pillow. Settle again before the writing attaches to the wall.
                if (normalOpening)
                {
                    float close = SmoothCameraProgress(wakeElapsed / 1.7f) *
                        (1f - SmoothCameraProgress((wakeElapsed - 3.4f) / 2.6f));
                    focus = Vector3.Lerp(focus, trackedFace, close);
                    position = Vector3.Lerp(position, trackedFace + roomSide * .43f + Vector3.up * .38f, close);
                    fov = Mathf.Lerp(fov, 34f, close);
                    float move = Mathf.Sin(Mathf.PI * reframe);
                    position -= footward * (.20f * move);
                    position += Vector3.up * ((.045f + .012f * Mathf.Sin(wakeElapsed * 3f)) * move);
                }
                pose = new Pose(position, Quaternion.LookRotation(focus - position,
                    Vector3.Slerp(wakeStartUp, Vector3.up, reframe)));
            }
            else if (Phase == HomeSleepPhase.LyingDown)
            {
                // First reveal the supported body, then approach the face as
                // the shoulders settle. Both moves fit the existing BedEnter.
                Vector3 bed = home.Room.TransformPoint(home.BedInteractionPlan.ActionHipPosition);
                Vector3 mediumFocus = bed + Vector3.up * .24f;
                Vector3 mediumPosition = bed + roomSide * 2.42f + Vector3.up * 1.05f - footward * .72f;
                float close = home.AnimatedInteraction.Phase == PlayerAnimatedInteractionPhase.Looping
                    ? 1f : SmoothCameraProgress((home.AnimatedInteraction.ClipProgress - .72f) / .28f);
                focus = Vector3.Lerp(mediumFocus, focus, close);
                position = Vector3.Lerp(mediumPosition, position, close);
                pose = new Pose(position, Quaternion.LookRotation(focus - position,
                    Vector3.Slerp(Vector3.up, -footward, close)));
                fov = Mathf.Lerp(50f, fov, close);
            }
            if (!cameraAcquired)
            {
                cameraAcquired = cameraDirector.BeginAuthored(home.CameraFollow, head,
                    home.Player.GameObject.transform, pose, fov, focus, PushSeconds, CameraReturnSeconds, true, .035f);
                if (!cameraAcquired) return false;
            }
            if (!cameraDirector.TrySetAuthoredShot(pose, fov, focus,
                    sightSubject: head, nearClipPlane: .035f)) return false;
            cameraDirector.Tick(dt);
            return true;
        }

        private static float SmoothCameraProgress(float progress)
        {
            float t = Mathf.Clamp01(progress);
            return t * t * t * (t * (t * 6f - 15f) + 10f);
        }

        private void OnGUI()
        {
            if (Event.current.type != EventType.Repaint) return;
            OpeningDream?.DrawChapterTitle();
            if (Phase != HomeSleepPhase.Cut) return;
            int depth = GUI.depth;
            Color color = GUI.color;
            // Keep the translucent pause card above the covered handoff.
            GUI.depth = PauseMenuController.IsAnyPaused ? -290 : int.MinValue;
            GUI.color = IsScreenDark ? Color.black : new Color(.75f, .82f, .78f, .16f);
            GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.color = color;
            GUI.depth = depth;
        }

        private void ReleaseSeatedCamera()
        {
            seatedCameraHold?.Dispose();
            seatedCameraHold = null;
        }

        private void ClearWakeWriting()
        {
            WakeWriting?.Dispose();
            WakeWriting = null;
        }

        private void Restore(bool cancelBed)
        {
            ReleaseSeatedCamera();
            if (cancelBed || WakeWriting?.Scattering == false) ClearWakeWriting();
            if (home != null) HomeSleepAudioCue.Stop(home.Audio, this);
            bedAudio.Reset();
            if (!IsActive) return;
            bool resumeAwake = normalOpening && !GameSessionState.IsGameTimeRunning &&
                !SceneTransitionService.IsTransitioning && SceneManager.GetActiveScene().name == SceneIds.HomeInterior;
            Phase = HomeSleepPhase.Idle;
            wakeCompleted = false;
            elapsed = 0f;
            hero?.ReleaseSleepBodyPresentation(this);
            hero?.ReleaseContextualFacialExpression(this);
            ownsFace = false;
            if (wearPreview) wearPreview.PreviewSleepWear(0f);
            wearPreview = null;
            if (!committed && hero != null && hero.CorruptionAppearance != null)
                hero.CorruptionAppearance.ApplyLevel(GameSessionState.HeroCorruptionLevel);
            if (cancelBed && home != null && home.Bed != null && home.Bed.OwnsActiveInteraction)
                home.AnimatedInteraction.CancelActiveInteraction();
            // Cancellation into ordinary Home can start the clock only after the
            // sleeping action has actually released the hero to his awake face.
            if (resumeAwake && hero != null && hero.isActiveAndEnabled &&
                hero.CurrentFacialExpression != PlayerFacialExpression.ClosedBlink)
                GameSessionState.TryStartPreparedGameTime();
            if (home != null) home.Player.Interactor.SetInteractionFilter(this, null);
            if (cameraAcquired) cameraDirector.RestoreImmediate();
            cameraAcquired = false;
            OpeningDream?.Dispose();
            OpeningDream = null;
            StopOpeningAlarm();
            modal.Restore();
            if (home != null && home.FixedCamera != null) home.FixedCamera.RestoreGameplayCamera();
        }

        private void OnDisable() => Restore(true);
        private void OnDestroy()
        {
            if (home != null && home.AnimatedInteraction != null)
                home.AnimatedInteraction.InteractionCompleted -= HandleBedCompleted;
            Restore(true);
        }
    }
}
