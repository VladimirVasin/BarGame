using System;
using UnityEngine;

namespace BarPromenade
{
    [DefaultExecutionOrder(310)]
    internal sealed partial class HomePeephole : MonoBehaviour, IInteractable
    {
        private readonly BarMinigameModalLock modal = new();
        private HomeInteriorRoot home;
        private PlayerAnimatedInteractionController actor;
        private GameObject stage;
        private RuntimeComposition preparation;
        private StairwellWorldResult landing;
        private bool afterSleep, leaving;
        private int began;
        private Camera view;
        private IDisposable cameraLoan;
        private Pose previousPose;
        private float previousLens, previousFar;
        private const float YawLimit = 14f, PitchLimit = 9f;
        private Quaternion lensAxis;
        private Vector2 look, targetLook;
        private bool acceptMouse;
        private float muffle, dryGain, dryCutoff;
        private bool ownsMix;

        public string PromptKey => home.Exit.PromptKey;
        public Vector3 InteractionPosition => transform.position;
        internal bool Viewing { get; private set; }

        internal void Initialize(HomeInteriorRoot root)
        {
            home = root;
            actor = home.AnimatedInteraction;
            InstallEyepiece();
        }

        public bool CanInteract(PlayerInteractor interactor) =>
            isActiveAndEnabled && home && home.Exit && home.Player.Interactor == interactor &&
            interactor.InputEnabled && home.Exit.CanInteract(interactor) && !BarMinigameModalLock.IsAnyLocked &&
            !home.CameraFollow.PresentationSuspended && !home.InteractionPrompt.HasHeldPage;

        public void Interact(PlayerInteractor interactor)
        {
            if (!CanInteract(interactor)) return;
            var registry = interactor.GetComponentInChildren<Player3DAssetRegistry>();
            if (!PlayerDialogueActions.TryAttach(registry)) return;
            contact ??= new ContactPose(registry);
            var pose = NarrativeStagingPlan.Standing(Dock, Quaternion.LookRotation(-mount.forward), default, default);
            if (!modal.TryCaptureAndDisable(interactor, home.CameraFollow, home.IntoxicationHud)) return;
            try
            {
                if (!actor.BeginPositioned(PlayerDialogueActions.CreateListeningDefinition(1.32f, .92f),
                        pose.Entry, pose.ActionHip, pose.Exit))
                {
                    modal.Restore();
                    return;
                }
                began = Time.frameCount;
                leaving = false;
                seatedTime = 0f;
                GameCursor.Capture(this, CursorLockMode.Locked, false);
                PrepareLanding();
            }
            catch { Release(); throw; }
        }

        private void PrepareLanding()
        {
            bool broken = GameSessionState.HomeSleepAppearanceActive;
            if (stage && afterSleep == broken) return;
            DiscardLanding();
            afterSleep = broken;
            stage = new GameObject("Peephole Landing");
            stage.SetActive(false);
            stage.transform.SetParent(home.transform, false);
            // Keep the preview clear of the flat, its mirror and the surrounding city slice.
            stage.transform.localPosition = Vector3.down * 64f;
            preparation = new RuntimeComposition(StairwellWorldBuilder.BuildSteps(stage.transform,
                StairwellLayoutPlanner.Generate(broken), result => landing = result, landingOnly: true));
        }

        private void Update()
        {
            if (!modal.IsLocked) return;
            if (!actor || !actor.IsActive || !home || !home.Exit || !home.Exit.isActiveAndEnabled ||
                SceneTransitionService.IsTransitioning)
            {
                Release();
                return;
            }
            if (ownsMix && !AudioListener.pause) UpdateMix();
            if (leaving) return;
            if (GameTimeScaleRuntime.IsPaused || !GameCursor.ApplicationFocused)
            {
                acceptMouse = false;
                return;
            }
            if (Time.frameCount > began && (GameInput.AlternateInteractPressed ||
                GameInput.WasPressed(GameInputAction.Cancel, GameInputContext.Contextual)))
            {
                Close();
                return;
            }
            try
            {
                if (preparation != null)
                {
                    if (preparation.AdvanceFrame(null)) return;
                    preparation.Dispose();
                    preparation = null;
                    foreach (var collider in stage.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
                    foreach (var rail in stage.GetComponentsInChildren<StairwellHandrail>(true)) rail.enabled = false;
                }
                if (Viewing) LookAround();
                else if (actor.Phase == PlayerAnimatedInteractionPhase.Looping && seatedTime >= .23f) Show();
            }
            catch { Release(); throw; }
        }

        private void Show()
        {
            if (!home.InteractionPrompt.TryHoldPage(this, "interaction.peephole_exit", null, null,
                    Close, textOnly: true))
            {
                Close();
                return;
            }
            Viewing = true;
            stage.SetActive(true);
            if (!stage.TryGetComponent<StairwellInteriorAtmosphere>(out _))
                stage.AddComponent<StairwellInteriorAtmosphere>().InitializePeephole(afterSleep);
            var door = landing.ApartmentDoor;
            lensAxis = door.rotation * Quaternion.Euler(0f, -90f, 0f);
            look = targetLook = Vector2.zero;
            acceptMouse = false;
            view.transform.position = door.TransformPoint(new Vector3(-.10f, mount.localPosition.y, 0f));
            view.fieldOfView = 128f;
            view.farClipPlane = 15f;
            ApplyLook();
            ownsMix = GameAudioMixer.EarGain.TryGetDry(out dryGain) &&
                GameAudioMixer.EarCutoff.TryGetDry(out dryCutoff);
        }

        private void UpdateMix()
        {
            // Let the room recede as he listens. Recover within the step back.
            float next = Mathf.MoveTowards(muffle, leaving ? 0f : 1f, Time.deltaTime / (leaving ? .28f : .85f));
            if (next == muffle) return;
            muffle = next;
            float amount = Mathf.SmoothStep(0f, 1f, muffle);
            GameAudioMixer.EarGain.Set(GameAudioMixer.EarEffect.Peephole, dryGain - 9f * amount);
            GameAudioMixer.EarCutoff.Set(GameAudioMixer.EarEffect.Peephole,
                Mathf.Exp(Mathf.Lerp(Mathf.Log(Mathf.Max(20f, dryCutoff)), Mathf.Log(2400f), amount)));
        }

        private void LookAround()
        {
            // Discard the cursor warp on entry and when focus returns.
            if (acceptMouse)
            {
                Vector2 delta = GameInput.ReadContextualMouseDelta() * .09f;
                targetLook.x = Mathf.Clamp(targetLook.x + delta.x, -YawLimit, YawLimit);
                targetLook.y = Mathf.Clamp(targetLook.y - delta.y, -PitchLimit, PitchLimit);
            }
            acceptMouse = true;
            float dt = Mathf.Min(.05f, Time.deltaTime);
            look = Vector2.Lerp(look, targetLook, 1f - Mathf.Exp(-16f * dt));
            ApplyLook();
        }

        private void ApplyLook()
        {
            // Pivot at the glass. The eye can favour one side but cannot leave the door.
            view.transform.rotation = lensAxis * Quaternion.Euler(5f + look.y, look.x, 0f);
            home.CameraFollow.PeepholeLook = new Vector2(look.x / YawLimit, look.y / PitchLimit);
        }

        private bool Close()
        {
            leaving = true;
            LeaveLens();
            if (!actor.RequestExit()) Release();
            return true;
        }

        private void LeaveLens()
        {
            if (home && home.InteractionPrompt) home.InteractionPrompt.ReleaseHeldPage(this);
            if (!Viewing) return;
            Viewing = false;
            if (home && home.CameraFollow) home.CameraFollow.PeepholeLook = null;
            if (stage) stage.SetActive(false);
            if (view) view.farClipPlane = previousFar;
        }

        private void RestoreView()
        {
            LeaveLens();
            contact?.Restore();
            if (cameraLoan == null) return;
            if (view)
            {
                view.transform.SetPositionAndRotation(previousPose.position, previousPose.rotation);
                view.fieldOfView = previousLens;
                view.farClipPlane = previousFar;
            }
            cameraLoan.Dispose();
            cameraLoan = null;
        }

        private void Release()
        {
            if (ownsMix)
            {
                GameAudioMixer.EarGain.Set(GameAudioMixer.EarEffect.Peephole, null);
                GameAudioMixer.EarCutoff.Set(GameAudioMixer.EarEffect.Peephole, null);
                ownsMix = false;
                muffle = 0f;
            }
            if (!modal.IsLocked) return;
            RestoreView();
            if (preparation != null) DiscardLanding();
            if (actor && actor.IsActive) actor.CancelActiveInteraction();
            GameCursor.Release(this);
            modal.Restore();
        }

        private void DiscardLanding()
        {
            preparation?.Dispose();
            preparation = null;
            if (stage) Destroy(stage);
            stage = null;
            landing = null;
        }

        private void OnDisable()
        {
            Release();
            DiscardLanding();
        }
    }
}
