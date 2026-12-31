using System;
using UnityEngine;

namespace BarPromenade
{
    internal enum DoorStride { Push, Cross, Close, Leave }

    // Each doorway supplies its own path and ground clearances. The motor,
    // planted boot and reaching arm sample that path on the same clock.
    internal sealed class DoorPassageRig
    {
        private readonly PlayerRuntime player;
        private readonly Func<DoorStride, float, Pose> path;
        private readonly Func<Pose, Vector3, Vector3> footOffset;
        private readonly Player3DCharacterPresentation hero;
        private readonly Transform spine, chest, upperArm, wrist, leftBoot, rightBoot;
        private readonly NpcHeroUpperBodyPose.Binding contactPose;
        private readonly VillageWorkroomHandContacts hands;
        private Pose leftRest, rightRest;

        internal Transform SupportFoot { get; private set; }
        internal float GripError { get; private set; }
        internal VillageWorkroomHandContacts Hands => hands;

        internal DoorPassageRig(PlayerRuntime player, Func<DoorStride, float, Pose> path,
            Func<Pose, Vector3, Vector3> footOffset)
        {
            this.player = player;
            this.path = path;
            this.footOffset = footOffset;
            var rig = player.GameObject.GetComponentInChildren<Player3DAssetRegistry>();
            hero = (Player3DCharacterPresentation)player.Visual;
            leftBoot = rig.Anchors.LeftFoot;
            rightBoot = rig.Anchors.RightFoot;
            hands = new VillageWorkroomHandContacts(player.GameObject.transform, rig);
            contactPose = new NpcHeroUpperBodyPose.Binding(rig.ModelRoot);
            spine = CityPedestrianHandProps.FindSocket(rig.ModelRoot, "spine");
            chest = CityPedestrianHandProps.FindSocket(rig.ModelRoot, "chest");
            upperArm = CityPedestrianHandProps.FindSocket(rig.ModelRoot, "upper_arm.R");
            wrist = CityPedestrianHandProps.FindSocket(rig.ModelRoot, "hand.R");
        }

        internal void ClearSupport() => SupportFoot = null;

        internal void CaptureStance()
        {
            leftRest = RestPose(leftBoot);
            rightRest = RestPose(rightBoot);
        }

        private static float Ease(float value) => Mathf.SmoothStep(0f, 1f, value);

        private Pose RestPose(Transform foot)
        {
            Transform root = player.Motor.transform;
            Quaternion inverse = Quaternion.Inverse(root.rotation);
            return new Pose(inverse * (foot.position - root.position), inverse * foot.rotation);
        }

        private Pose Footprint(DoorStride stride, int contact, int count, Pose rest)
        {
            // Plant under the middle of the support interval. Gather both
            // feet at the end so the next turn starts on the same marks.
            float u = contact <= 0 ? 0f : contact >= count - 1 ? 1f : (contact + .5f) / count;
            Pose root = path(stride, u);
            Vector3 offset = footOffset(root, rest.position);
            return new Pose(root.position + root.rotation * offset, root.rotation * rest.rotation);
        }

        internal bool Guide(DoorStride stride, float u, int count, float dt, bool leftFirst, float sillHeight = 0f)
        {
            Pose root = path(stride, u);
            var motor = player.Motor;
            motor.StepWithDoor(root.position, root.rotation, dt);
            Vector3 error = root.position - motor.transform.position;
            error.y = 0f;
            if (motor.InteractionPoseMoveStalled || error.sqrMagnitude > .05f * .05f)
                return false;

            float phase = u * count;
            int step = Mathf.Min(count - 1, (int)phase);
            bool leftDown = (step % 2 == 0) == leftFirst;
            Pose support = Footprint(stride, step, count, leftDown ? leftRest : rightRest);
            Pose rest = leftDown ? rightRest : leftRest;
            Pose from = Footprint(stride, step - 1, count, rest);
            Pose to = Footprint(stride, step + 1, count, rest);
            float swing = Ease((phase - step - .06f) / .88f);
            float lift = Mathf.Sin(Mathf.PI * swing);
            Vector3 clearance = Vector3.up * (.082f + .45f * sillHeight) + motor.transform.right * (leftDown ? .060f : -.060f);
            var foot = new Pose(Vector3.Lerp(from.position, to.position, swing) + clearance * lift,
                Quaternion.Slerp(from.rotation, to.rotation, swing));
            SupportFoot = leftDown ? leftBoot : rightBoot;
            hero.Layer.GuideFeet(leftDown ? support : foot, leftDown ? foot : support, sillHeight);
            return true;
        }

        internal void Restore() => contactPose.Restore();

        internal void ApplyGrip(PlayerAnimatedInteractionController interaction, Vector3 target, float hand)
        {
            VillageWorkroomHandContacts.RefreshPresentation(player, interaction);
            contactPose.Capture();
            // Let the chest lead the wrist. The imported grip is offset from
            // the wrist, so turn the hand into the push before solving the arm.
            Transform actor = player.Motor.transform;
            Vector3 reach = Vector3.ProjectOnPlane(target - actor.position, Vector3.up);
            float twist = Mathf.DeltaAngle(28f, Vector3.SignedAngle(actor.forward, reach, Vector3.up));
            twist = Mathf.Clamp(twist, -55f, 55f) * hand;
            spine.rotation = Quaternion.AngleAxis(twist * .55f, Vector3.up) * spine.rotation;
            chest.rotation = Quaternion.AngleAxis(twist * .45f, Vector3.up) * chest.rotation;
            Vector3 delta = target - upperArm.position;
            float lean = Mathf.Clamp((delta.magnitude - .59f) * 153f, 0f, 32f);
            Vector3 bend = Vector3.Cross(upperArm.position - spine.position, delta);
            spine.rotation = Quaternion.AngleAxis(lean * hand, bend) * spine.rotation;
            Quaternion align = Quaternion.FromToRotation(hands.RightGrip.position - wrist.position,
                target - upperArm.position);
            wrist.rotation = Quaternion.Slerp(Quaternion.identity, align, hand) * wrist.rotation;
            hands.Apply(target, null, hand);
            GripError = Vector3.Distance(hands.RightGrip.position, target);
            contactPose.IncludeContactCorrections();
        }

    }
}
