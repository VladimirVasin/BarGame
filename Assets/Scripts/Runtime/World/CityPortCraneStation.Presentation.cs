using System;
using UnityEngine;

namespace BarPromenade
{
    public sealed partial class CityPortCraneStation
    {
        private PlayerAnimatedInteractionController rig;
        private PlayerInteractor operatorHero;
        private PlayerInteractor departingHero;
        private NpcHandPose fingers;
        private Hand left, right;
        private Camera lens;
        private PlayerCameraFollow follow;
        private IDisposable cameraLease;
        private Pose originalCamera;
        private float originalFov;
        private bool leaving;

        private readonly struct Hand
        {
            private readonly Transform upper, lower, wrist, lever;
            private readonly AnatomicalHandFrame anatomy;
            internal Hand(Player3DAssetRegistry body, NpcHandPose pose, Transform grip, bool left)
            {
                upper = Bone(left ? Player3DAnatomicalPart.LeftUpperArm : Player3DAnatomicalPart.RightUpperArm);
                lower = Bone(left ? Player3DAnatomicalPart.LeftForearm : Player3DAnatomicalPart.RightForearm);
                wrist = Bone(left ? Player3DAnatomicalPart.LeftHand : Player3DAnatomicalPart.RightHand);
                lever = grip;
                anatomy = pose.GetAnatomicalFrame(left);
                Transform Bone(Player3DAnatomicalPart part) => body.TryGetPart(part, out var binding) ? binding.Bone : null;
            }
            internal bool Ready => upper && lower && wrist && lever;
            internal void Apply(bool isLeft, float weight)
            {
                Vector3 side = isLeft ? Vector3.left : Vector3.right;
                Pose target = anatomy.ResolveCylinderPose(lever.position, lever.up, -side);
                LimbTwoBoneIk.Solve(upper, lower, wrist, target.position, target.rotation,
                    upper.position + side * .29f - Vector3.up * .36f, weight, .99f, true);
            }
        }

        private void BeginControls(PlayerInteractor hero)
        {
            var controller = hero.GetComponent<PlayerAnimatedInteractionController>();
            var body = hero.GetComponentInChildren<Player3DAssetRegistry>();
            lens = Camera.main;
            if (!controller || !controller.IsInitialized || !body || !lens ||
                !lens.TryGetComponent(out follow) || follow.PresentationSuspended ||
                !body.TryGetComponent(out fingers) || !PlayerDialogueActions.TryAttach(body)) return;
            Transform crane = port.CraneBases[0];
            left = new Hand(body, fingers, CityPortAssetProvider.FindPart(crane.gameObject, "ANCHOR_ControlLeft"), true);
            right = new Hand(body, fingers, CityPortAssetProvider.FindPart(crane.gameObject, "ANCHOR_ControlRight"), false);
            if (!left.Ready || !right.Ready ||
                !fingers.TryCaptureGrip(this, true, NpcHandGripKind.Cylindrical, exclusive: true) ||
                !fingers.TryCaptureGrip(this, false, NpcHandGripKind.Cylindrical, exclusive: true))
            {
                ReleaseGrips();
                return;
            }
            Vector3 ground = transform.position;
            var quay = CityPortAssetProvider.FindPart(port.Dock.gameObject, "COL_Quay").GetComponent<Collider>();
            if (quay.Raycast(new Ray(ground + Vector3.up * .3f, Vector3.down), out RaycastHit hit, .65f))
                ground.y = hit.point.y;
            Quaternion facing = port.transform.rotation;
            var entry = new PlayerAnimatedInteractionPose(ground + facing * PlayerDialogueActions.EntryGroundOffset +
                Vector3.up * PlayerFactory.GroundedRootOffset, facing, ground + facing * PlayerDialogueActions.EntryPelvisFromGround);
            var exit = new PlayerAnimatedInteractionPose(ground + facing * PlayerDialogueActions.ExitGroundOffset +
                Vector3.up * PlayerFactory.GroundedRootOffset, facing, ground + facing * PlayerDialogueActions.ExitPelvisFromGround);
            if (!controller.BeginPositioned(PlayerDialogueActions.CreateListeningDefinition(), entry,
                ground + facing * PlayerDialogueActions.ActionPelvisFromGround, exit,
                CityBenchSitInteraction.ApproachVerticalTolerance, settleOnSupport: true))
            {
                ReleaseGrips();
                return;
            }
            operatorHero = hero;
            rig = controller;
            leaving = false;
            hero.SetInteractionFilter(this, candidate => ReferenceEquals(candidate, this));
            controller.InteractionCompleted += RestoreControls;
        }

        private void LateUpdate()
        {
            if (!rig || !rig.IsActive || !lens || GameTimeScaleRuntime.IsPaused) return;
            var phase = rig.Phase;
            if (phase == PlayerAnimatedInteractionPhase.Positioning) return;
            if (cameraLease == null)
            {
                originalCamera = new Pose(lens.transform.position, lens.transform.rotation);
                originalFov = lens.fieldOfView;
                cameraLease = follow.SuspendPresentation();
                GameCursor.Capture(this, CursorLockMode.Locked, false);
            }
            float weight = phase == PlayerAnimatedInteractionPhase.Entering ? rig.PhaseProgress :
                phase == PlayerAnimatedInteractionPhase.Exiting ? 1f - rig.PhaseProgress : 1f;
            weight = Mathf.SmoothStep(0f, 1f, weight);
            left.Apply(true, weight);
            right.Apply(false, weight);
            fingers.SetOwnedGrip(this, true, weight);
            fingers.SetOwnedGrip(this, false, weight);

            // Elevated three-quarter view keeps both hatches, the hook and the landing in frame.
            Vector3 eye = port.Plan.World(new Vector3(1.6f, 16.5f, -14.5f));
            Vector3 aim = port.Plan.World(new Vector3(-.7f, 3.9f, -.5f));
            if (DrivesHook) aim = Vector3.Lerp(aim, Contact, .12f);
            Quaternion shot = Quaternion.LookRotation(aim - eye, Vector3.up);
            lens.transform.SetPositionAndRotation(Vector3.Lerp(originalCamera.position, eye, weight),
                Quaternion.Slerp(originalCamera.rotation, shot, weight));
            lens.fieldOfView = Mathf.Lerp(originalFov, 56f, weight);
        }

        private void LeaveControls()
        {
            if (!rig || leaving) return;
            leaving = true;
            recovering = DrivesHook;
            if (rig.Phase == PlayerAnimatedInteractionPhase.Looping && rig.RequestExit()) return;
            CancelControls();
        }

        private void CancelControls()
        {
            if (rig && rig.IsActive) rig.CancelActiveInteraction();
            RestoreControls();
        }

        private void ReleaseGrips()
        {
            if (!fingers) return;
            fingers.ReleaseGrip(this, true);
            fingers.ReleaseGrip(this, false);
            fingers = null;
        }

        private void RestoreControls()
        {
            if (rig) rig.InteractionCompleted -= RestoreControls;
            rig = null;
            if (operatorHero)
            {
                operatorHero.SetInteractionFilter(this, null);
                departingHero = operatorHero;
            }
            operatorHero = null;
            ReleaseGrips();
            if (cameraLease != null)
            {
                if (lens)
                {
                    lens.transform.SetPositionAndRotation(originalCamera.position, originalCamera.rotation);
                    lens.fieldOfView = originalFov;
                }
                cameraLease.Dispose();
                cameraLease = null;
            }
            GameCursor.Release(this);
            leaving = false;
            recovering = DrivesHook;
        }
    }
}
