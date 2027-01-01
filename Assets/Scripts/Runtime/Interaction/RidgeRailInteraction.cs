using UnityEngine;

namespace BarPromenade
{
    /// <summary>One public viewpoint. The trigger only advertises the action; the rail owns the dock.</summary>
    [DefaultExecutionOrder(365)]
    [DisallowMultipleComponent]
    internal sealed class RidgeRailInteraction : MonoBehaviour, IInteractable
    {
        private static readonly PlayerAnimatedInteractionDefinition Motion = new(
            PlayerDialogueActions.EnterClip, PlayerDialogueActions.ListenClip, PlayerDialogueActions.ExitClip,
            enterFrameCount: 18, enterFramesPerSecond: 17f, loopFrameCount: 48, loopFramesPerSecond: 24f,
            exitFrameCount: 18, exitFramesPerSecond: 20f);
        private const float ApproachHeight = .10f;
        private PlayerRuntime player;
        private PlayerAnimatedInteractionController controller;
        private PlayerCameraFollow follow;
        private Camera lens;
        private RidgeRailPose pose;
        private CityRailRestSpot rest;
        private bool active, framing;
        private HomeFixedCameraController apartment;
        private BoxCollider leaveTrigger;
        private Pose street;
        private float originalLens, yaw, pitch;

        public string PromptKey => active ? "interaction.ridge_rail_leave" : "interaction.ridge_rail_lean";
        public Vector3 InteractionPosition => rest.Feet;
        internal CityRailRestSpot Rest => rest;

        internal static RidgeRailInteraction Place(Transform parent, Vector3 foot, Vector3 facing, Vector3 top)
        {
            var host = new GameObject("Ridge rail viewpoint");
            host.transform.SetParent(parent, false);
            host.transform.SetPositionAndRotation(top, Quaternion.LookRotation(facing));
            var advert = host.AddComponent<BoxCollider>();
            advert.isTrigger = true;
            advert.size = new Vector3(.82f, .22f, .14f);
            var rail = host.AddComponent<RidgeRailInteraction>();
            rail.rest = CityRailRestSpot.AtLevelRail(foot, facing, top);
            return rail;
        }

        internal void BindBalcony(HomeInteriorRoot home)
        {
            Bind(home.Player, home.CameraFollow.Camera);
            apartment = home.FixedCamera;
            // Q borrows the smoking trigger. E belongs to the rail only
            // during the hold, never while approaching the balcony.
            leaveTrigger = GetComponent<BoxCollider>();
            leaveTrigger.enabled = false;
        }

        internal void Bind(PlayerRuntime hero, Camera view)
        {
            if (hero.GameObject == player.GameObject && view == lens && controller && follow) return;
            Cancel();
            player = hero;
            controller = hero.GameObject.GetComponent<PlayerAnimatedInteractionController>();
            lens = view;
            follow = view ? view.GetComponent<PlayerCameraFollow>() : null;
            pose = null;
        }

        public bool CanInteract(PlayerInteractor interactor)
        {
            if (!isActiveAndEnabled || !interactor || player.Interactor != interactor ||
                !interactor.InputEnabled || !controller || !controller.isActiveAndEnabled || !controller.IsInitialized ||
                !lens || !follow || !follow.isActiveAndEnabled || GameTimeScaleRuntime.IsPaused ||
                CounterMenuInput.IsBlockedByOtherUi()) return false;
            if (active) return controller.Phase == PlayerAnimatedInteractionPhase.Looping;
            if (controller.IsActive || !player.Motor.InputEnabled || !player.Motor.IsGrounded ||
                follow.PresentationSuspended || (apartment ? apartment.ActiveShotKind != HomeCameraShotKind.Balcony
                    : follow.FixedPoseActive) || follow.TargetLockActive ||
                follow.FreeAimActive) return false;
            Vector3 from = interactor.transform.position;
            Vector3 delta = from - (rest.Feet + Vector3.up * PlayerFactory.GroundedRootOffset);
            return Mathf.Abs(delta.y) <= ApproachHeight && Vector3.Dot(delta, rest.Facing) <= .18f &&
                delta.sqrMagnitude <= 1.3f * 1.3f && !Occupied() &&
                !Physics.Linecast(from + Vector3.up * .75f, rest.Feet + Vector3.up * .75f,
                    PlayerInteractor.InteractionLayerMask, QueryTriggerInteraction.Ignore);
        }

        private bool Occupied() => Physics.CheckCapsule(rest.Feet + Vector3.up * .4f,
            rest.Feet + Vector3.up * 1.40f, .35f, 1 << CityPedestrianCollision.LayerIndex,
            QueryTriggerInteraction.Collide);

        public void Interact(PlayerInteractor interactor)
        {
            if (!CanInteract(interactor)) return;
            if (active)
            {
                controller.RequestExit();
                return;
            }
            if (player.Visual is not Player3DCharacterPresentation body || body.IsClipActive ||
                !body.Registry.TryGetComponent(out NpcHandPose hands)) return;
            if (pose == null)
            {
                if (!PlayerDialogueActions.TryAttach(body.Registry)) return;
                pose = new RidgeRailPose(body.Registry, hands);
            }
            if (!pose.TryReserve(this)) return;

            var dock = Dock(rest);
            if (!controller.BeginPositioned(Motion, dock.Entry, dock.ActionHip, dock.Exit,
                    ApproachHeight, settleOnSupport: true))
            {
                pose.Release(this);
                return;
            }
            active = true;
            if (leaveTrigger) leaveTrigger.enabled = true;
            interactor.SetInteractionFilter(this, candidate => ReferenceEquals(candidate, this));
            controller.PhaseChanged += OnPhase;
        }

        internal static DialogueStagingPlan Dock(CityRailRestSpot rest)
        {
            Quaternion facing = Quaternion.LookRotation(rest.Facing);
            Vector3 ground = rest.Feet;
            Vector3 root = ground + Vector3.up * PlayerFactory.GroundedRootOffset;
            var entry = new PlayerAnimatedInteractionPose(root + facing * PlayerDialogueActions.EntryGroundOffset,
                facing, ground + facing * PlayerDialogueActions.EntryPelvisFromGround);
            var exit = new PlayerAnimatedInteractionPose(root + facing * PlayerDialogueActions.ExitGroundOffset,
                facing, ground + facing * PlayerDialogueActions.ExitPelvisFromGround);
            Vector3 actionHip = ground + facing * PlayerDialogueActions.ActionPelvisFromGround +
                RidgeRailPose.WeightTransfer(rest.Facing);
            return new DialogueStagingPlan(entry, actionHip, exit);
        }

        private void OnPhase(PlayerAnimatedInteractionPhase phase)
        {
            if (phase == PlayerAnimatedInteractionPhase.Looping)
                RetroAudio.PlayAt(RetroSfxId.RailTouch, rest.Feet + Vector3.up + rest.Facing * .42f);
            if (phase == PlayerAnimatedInteractionPhase.Exiting && framing && follow && !apartment)
                street = follow.ResolveReleasePose();
            if (phase == PlayerAnimatedInteractionPhase.Idle) Release();
        }

        private void LateUpdate()
        {
            if (!active) return;
            if (!controller || !controller.IsActive || !lens || !follow || !follow.isActiveAndEnabled)
            {
                Cancel();
                return;
            }
            var phase = controller.Phase;
            if (phase == PlayerAnimatedInteractionPhase.Positioning)
            {
                if (Occupied()) Cancel();
                return;
            }

            // The controller resamples the complete body even with a stopped clock.
            // Keep the same hand, boot and head contacts over that sample during pause.
            if (!framing)
            {
                street = new Pose(lens.transform.position, lens.transform.rotation);
                originalLens = lens.fieldOfView;
                yaw = 0f;
                pitch = apartment ? 10f : 23f;
                framing = true;
            }
            bool loop = phase == PlayerAnimatedInteractionPhase.Looping;
            if (loop && GameInput.CanRead(GameInputContext.Contextual) &&
                !CounterMenuInput.IsBlockedByOtherUi() && !follow.PresentationSuspended)
            {
                Vector2 look = follow.SampleOrbitInputDegrees(Time.unscaledDeltaTime, includeKeyboard: false);
                yaw = Mathf.Clamp(yaw + look.x, -80f, 80f);
                pitch = Mathf.Clamp(pitch + look.y, -25f, 78f);
            }
            float progress = loop ? 1f : phase == PlayerAnimatedInteractionPhase.Exiting
                ? 1f - controller.ClipProgress : controller.PhaseProgress;
            pose.Apply(this, rest, progress, yaw, pitch);
            if (!follow.PresentationSuspended) FrameShoulder(Mathf.SmoothStep(0f, 1f, progress));
        }

        private void FrameShoulder(float weight)
        {
            // Orbit into the shot instead of driving a straight chord through the hero.
            // At a steep downward angle the eye goes over the cap so the bottom is visible.
            Vector3 pivot = rest.Feet + Vector3.up * 1.57f;
            float down = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(30f, 74f, pitch));
            Quaternion bearing = Quaternion.LookRotation(rest.Facing) * Quaternion.Euler(0f, yaw, 0f);
            // Keep the shoulder on the same side of frame even when looking left.
            Vector3 eye = pivot + rest.Facing * Mathf.Lerp(.28f, .64f, down) +
                bearing * new Vector3(apartment ? -.40f : .40f, Mathf.Lerp(.10f, .26f, down), -.54f * (1f - down));
            Quaternion shot = bearing * Quaternion.Euler(pitch, 0f,
                -1.6f * Mathf.Sin(weight * Mathf.PI) - yaw * .012f);
            Quaternion rotation = Quaternion.Slerp(street.rotation, shot, weight);
            Vector3 offset = Vector3.Lerp(Quaternion.Inverse(street.rotation) * (street.position - pivot),
                Quaternion.Inverse(shot) * (eye - pivot), weight);
            Vector3 cameraPoint = weight > 0f
                ? follow.ConstrainContextualCamera(pivot, pivot + rotation * offset) : street.position;
            follow.SetFixedPose(cameraPoint, rotation, Mathf.Lerp(originalLens, 54f, weight));
        }

        private void OnDisable() => Cancel();

        private void Cancel()
        {
            if (!active) return;
            if (controller) controller.CancelActiveInteraction();
            Release();
        }

        private void Release()
        {
            if (!active) return;
            active = false;
            if (leaveTrigger) leaveTrigger.enabled = false;
            if (controller) controller.PhaseChanged -= OnPhase;
            if (player.Interactor) player.Interactor.SetInteractionFilter(this, null);
            pose.Release(this);
            if (framing && follow)
            {
                if (apartment) apartment.RestoreGameplayCamera();
                else follow.ReleaseFixedPoseToOrbit();
            }
            framing = false;
        }
    }
}
