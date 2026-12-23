using UnityEngine;

namespace BarPromenade
{
    public sealed partial class CombatActor
    {
        private PlayerLastCartridge cartridgeAction;
        internal bool LoadingLastCartridge => cartridgeAction && cartridgeAction.enabled;
        internal bool CanLoadLastCartridge => cartridgeAction && !LoadingLastCartridge &&
            !IsSwitchingWeapon && !interaction.IsActive && CanHandleCartridge;
        internal bool CanHandleCartridge => isActiveAndEnabled && !State.IsDefeated && !IsRestrained &&
            !IsRagdollActive && !IsKnockedDown && !IsBodyGrounded && BodyDamage.CanUseLeftHand &&
            BodyDamage.CanUseRightHand && GameSessionState.HasInventoryItem(InventoryItemId.LastCartridge) &&
            GameSessionState.HasInventoryItem(InventoryItemId.CombatPistol) &&
            CarriedFirearm(CombatWeaponId.Pistol) is PistolState pistol && pistol.CanLoadSingleRound &&
            CarriedWeaponLocation(CombatWeaponId.Pistol) != CombatWeaponCarryLocation.Dropped;

        internal void PrepareLastCartridge()
        {
            if (cartridgeAction) return;
            var model = CombatPistolAssetProvider.CreateCartridge(transform);
            model.SetActive(false);
            hero.RegisterAccessoryRenderers(model.GetComponentsInChildren<Renderer>(true));
            cartridgeAction = gameObject.AddComponent<PlayerLastCartridge>();
            cartridgeAction.Prepare(this, interaction, handPose, pistolArmBones, model);
        }

        internal bool QueueLastCartridge(PlayerRuntime player, PlayerCameraFollow camera) =>
            CanLoadLastCartridge && cartridgeAction.Queue(player, camera);

        internal void CancelLastCartridge()
        {
            if (LoadingLastCartridge) cartridgeAction.Cancel();
        }

        internal void PoseCartridgeSlide(float back)
        {
            if (!IsPistol || !pistolSlide || !Weapon) return;
            pistolSlide.position = Weapon.transform.TransformPoint(pistolSlideRestPosition -
                Vector3.forward * (PistolSlideTravel * back));
        }
    }

    // The ordinary carry controller owns drawing. Only the stationary upper-body
    // action that follows borrows the rig and the gameplay input lease.
    [DefaultExecutionOrder(365), DisallowMultipleComponent]
    internal sealed class PlayerLastCartridge : MonoBehaviour
    {
        private CombatActor actor;
        private PlayerAnimatedInteractionController interaction;
        private PlayerRuntime player;
        private PlayerCameraFollow follow;
        private NpcHandPose hands;
        private Transform[] arms;
        private readonly Quaternion[] original = new Quaternion[6];
        private GameObject round;
        private bool posed, playing, terminal, focused;
        private float wait, time;
        private System.Action restore;
        private System.IDisposable cameraLoan;
        private Camera view;
        private Pose wide;
        private float lens;
        private const float Duration = 2.55f;
        internal float Elapsed => time;
        internal GameObject Round => round;

        internal void Prepare(CombatActor owner, PlayerAnimatedInteractionController controller,
            NpcHandPose pose, Transform[] bones, GameObject prop)
        {
            enabled = false;
            actor = owner;
            interaction = controller;
            hands = pose;
            arms = bones;
            round = prop;
            restore = Restore;
        }

        internal bool Queue(PlayerRuntime runtime, PlayerCameraFollow camera)
        {
            if (!camera || !runtime.Motor.IsGrounded || !GameCursor.ApplicationFocused ||
                SceneTransitionService.IsTransitioning || !round || !interaction ||
                !GameSessionState.TrySetInventoryItemEquipped(InventoryItemId.CombatPistol, true)) return false;
            player = runtime;
            follow = camera;
            time = wait = 0;
            terminal = false;
            player.Motor.SetOwnedMovementConstraint(this, 0, 0);
            player.Interactor.SetOwnedInteractKeyClaim(this, true);
            enabled = true;
            return true;
        }

        private void Update()
        {
            Unpose();
            if (!actor || !actor.CanHandleCartridge || !follow || !interaction || !player.Motor.IsGrounded ||
                SceneTransitionService.IsTransitioning || GameSessionState.BlackoutPending ||
                !GameCursor.ApplicationFocused || GameSessionState.RightHandItem != InventoryItemId.CombatPistol)
            { Cancel(); return; }
            if (PauseMenuController.IsAnyPaused || GameTimeScaleRuntime.IsPaused) return;
            if (!playing)
            {
                wait += Time.deltaTime;
                if (wait > 5f || interaction.IsActive) { Cancel(); return; }
                if (!actor.IsPistol || !actor.HasWeaponInHand || !actor.CanBeginStandingInspection ||
                    follow.PresentationSuspended || !follow.Camera ||
                    actor.CarryingInLeft || actor.PistolVisualAimProgress > 0 ||
                    !interaction.TryBeginGroundedSequence(follow, restore, continuingClipOwner: actor)) return;
                focused = actor.CombatFocused;
                playing = true;
                actor.YieldPistolAim();
                view = follow.Camera;
                wide = new Pose(view.transform.position, view.transform.rotation);
                lens = view.fieldOfView;
                cameraLoan = follow.SuspendPresentation();
                return;
            }
            if (!actor.IsPistol || !actor.HasWeaponInHand || actor.IsSwitchingWeapon ||
                !interaction.OwnsStationaryAction(this)) { Cancel(); return; }
            if (!GameInput.CanRead(GameInputContext.Contextual)) return;
            if (terminal)
            {
                GameSessionState.TryLoadLastCartridge(actor);
                Cancel();
                return;
            }
            float before = time;
            time = Mathf.Min(Duration, time + Time.deltaTime);
            if (before < 1.83f && time >= 1.83f)
                RetroAudio.PlayAt(RetroSfxId.PistolSlideRelease, actor.PistolMuzzle.position, .65f);
        }

        private float Ease(float from, float to) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(from, to, time));

        private void LateUpdate()
        {
            if (!playing || !actor || !actor.IsPistol || !actor.HasWeaponInHand) return;
            for (int i = 0; i < arms.Length; i++) original[i] = arms[i].localRotation;
            posed = true;
            Vector3 up = transform.up, side = transform.right, forward = transform.forward;
            Vector3 shoulders = (arms[0].position + arms[3].position) * .5f;
            float raise = Ease(.06f, .64f) * (1 - Ease(1.97f, Duration));
            var rotation = transform.rotation * Quaternion.Euler(-6, -31, -8);
            Vector3 grip = shoulders + forward * .37f + side * .05f - up * .24f;
            Reach(0, grip, rotation * Vector3.up, rotation * Vector3.left, raise);
            actor.BindPairedPistolGrip();
            var gun = actor.Weapon.transform;
            float shut = Ease(1.73f, 1.83f);
            actor.PoseCartridgeSlide(Mathf.Lerp(actor.PistolSlideBack, 1f, Ease(.26f, .52f)) * (1 - shut));

            // Follow the moving weapon in metres. The hand fetches the round at
            // the jacket, holds it over the open port, then clears the slide.
            Vector3 pocket = shoulders - side * .135f + forward * .19f - up * .34f;
            Vector3 over = gun.TransformPoint(new Vector3(.004f, .19f, .014f));
            Vector3 feed = gun.TransformPoint(new Vector3(.002f, .125f, .014f));
            float lift = Ease(.58f, 1.15f), seat = Ease(1.15f, 1.39f);
            Vector3 pinch = Vector3.Lerp(pocket, over, lift) + up * (.24f * lift * (1 - lift));
            pinch = Vector3.Lerp(pinch, feed, seat);
            pinch += (gun.up * .09f - side * .10f) * Ease(1.43f, 1.73f);
            // The left thumb is on the primer end. Fingers reach across the
            // slide from the left, with the back of the hand facing upward.
            Vector3 axis = -Vector3.Slerp(forward, gun.forward, lift);
            Vector3 distal = Quaternion.AngleAxis(Mathf.Lerp(22, 4, lift), axis) *
                Vector3.Cross(axis, up).normalized;
            Vector3 palm = Vector3.Cross(axis, distal).normalized;
            float reach = Ease(.1f, .5f) * (1 - Ease(1.79f, 2.34f));
            Reach(3, pinch - distal * .032f - axis * .03f, axis, palm, reach);
            hands.SetGrip(true, Ease(.34f, .55f) * (1 - Ease(1.39f, 1.55f)), NpcHandGripKind.Cartridge);
            bool visible = time >= .55f && time < 1.82f;
            if (round.activeSelf != visible) round.SetActive(visible);
            if (visible)
            {
                Vector3 actualAxis = hands.CylinderAxis(true);
                Vector3 actualTip = hands.CylinderCentre(true) + actualAxis * .03f +
                    Vector3.Cross(hands.PalmNormal(true), actualAxis) * .032f;
                float release = Ease(1.36f, 1.47f);
                Vector3 chamber = gun.TransformPoint(new Vector3(0, .088f, .014f + shut * .026f));
                round.transform.SetPositionAndRotation(Vector3.Lerp(actualTip, chamber, release),
                    Quaternion.LookRotation(Vector3.Slerp(-actualAxis, gun.forward, release), gun.up));
            }
            FrameHands(shoulders + forward * .405f + side * .05f - up * .117f);
            terminal = time >= Duration;
        }

        private void FrameHands(Vector3 centre)
        {
            if (!view || !follow || DebugFreeCamera.IsAnyActive) return;
            float blend = Ease(.04f, .86f) * (1 - Ease(1.86f, Duration));
            Vector3 offset = transform.rotation * new Vector3(.47f, .26f, -.15f);
            Vector3 position = centre + Vector3.Slerp(wide.position - centre, offset, blend);
            position = Vector3.Lerp(position, follow.ConstrainContextualCamera(centre, position), blend);
            Vector3 direction = centre - position;
            if (direction.sqrMagnitude < .001f) return;
            Quaternion look = Quaternion.LookRotation(direction, transform.up) *
                Quaternion.Euler(0, 0, -2.5f * blend + Ease(1.72f, 1.85f));
            view.transform.SetPositionAndRotation(position, Quaternion.Slerp(wide.rotation, look, blend));
            float fit = 2 * Mathf.Atan(.145f / direction.magnitude) * Mathf.Rad2Deg;
            view.fieldOfView = Mathf.Lerp(lens, Mathf.Clamp(fit, 32f, 70f), blend);
        }

        private void Reach(int root, Vector3 target, Vector3 axis, Vector3 palm, float weight)
        {
            if (weight <= 0) return;
            bool left = root == 3;
            var hand = arms[root + 2];
            Quaternion delta = Quaternion.LookRotation(axis, palm) *
                Quaternion.Inverse(Quaternion.LookRotation(hands.CylinderAxis(left), hands.PalmNormal(left)));
            Vector3 centre = hands.CylinderCentre(left);
            Vector3 wrist = target + delta * (hand.position - centre);
            // Aim the elbow along the forearm that would give a straight wrist.
            // Use the measured hand, since the two bind frames are mirrored.
            var elbow = arms[root + 1];
            Vector3 lengthAxis = Vector3.ProjectOnPlane(centre - hand.position, hands.PalmNormal(left)).normalized;
            Vector3 hint = wrist - delta * lengthAxis * Vector3.Distance(elbow.position, hand.position);
            Quaternion before = hand.rotation;
            LimbTwoBoneIk.Solve(arms[root], elbow, hand, wrist, delta * before, hint, weight, .995f, true);

            // IK blends world rotations independently during entry and return.
            // Bound the relative bend then too, before attaching either prop.
            Vector3 fingers = hand.rotation * Quaternion.Inverse(before) * lengthAxis;
            Vector3 forearm = (hand.position - elbow.position).normalized;
            const float limit = 32f * Mathf.Deg2Rad;
            if (Vector3.Dot(fingers, forearm) < Mathf.Cos(limit))
                hand.rotation = Quaternion.FromToRotation(fingers,
                    Vector3.RotateTowards(forearm, fingers, limit, 0)) * hand.rotation;
        }

        private void Unpose()
        {
            if (!posed) return;
            posed = false;
            for (int i = 0; i < arms.Length; i++)
                if (arms[i]) arms[i].localRotation = original[i];
        }

        internal void Cancel()
        {
            if (playing && interaction) interaction.EndStationaryAction(restore);
            if (enabled) Restore();
        }

        private void Restore()
        {
            Unpose();
            if (cameraLoan != null)
            {
                if (view && !DebugFreeCamera.IsAnyActive)
                {
                    view.transform.SetPositionAndRotation(wide.position, wide.rotation);
                    view.fieldOfView = lens;
                }
                cameraLoan.Dispose();
                cameraLoan = null;
            }
            if (round) round.SetActive(false);
            if (player.Motor) player.Motor.ReleaseMovementConstraint(this);
            if (player.Interactor) player.Interactor.SetOwnedInteractKeyClaim(this, false);
            if (playing && actor)
            {
                if (hands) hands.SetGrip(true, 0);
                actor.PoseCartridgeSlide(actor.PistolSlideBack);
                actor.RestoreStandingInspectionFocus(focused);
            }
            playing = false;
            player = default;
            enabled = false;
        }

        private void OnDisable()
        {
            if (playing && interaction) interaction.EndStationaryAction(restore);
            if (player.Motor) Restore();
        }
    }
}
