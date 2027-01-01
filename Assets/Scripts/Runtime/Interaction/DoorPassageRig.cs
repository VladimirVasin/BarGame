using System;
using UnityEngine;

namespace BarPromenade
{
    internal enum DoorStride { Push, Cross, Close, Leave }

    internal static class DoorHingeAudio
    {
        // The latch can rattle without moving the hinge. Chirp just once
        // as the weight comes on, and more quietly on the reverse stroke.
        internal static void Motion(float from, float to, Vector3 at, float volume = 1f)
        {
            if (from <= .055f && to > .055f)
                RetroAudio.PlayAt(RetroSfxId.DoorCreak, at, .62f * volume);
            else if (from >= .90f && to < .90f)
                RetroAudio.PlayAt(RetroSfxId.DoorCreak, at, .36f * volume);
        }
    }

    // A short reach uses the same free arm as a walk-through. Only undo
    // rotations still owned by this pass when the graph skips a sample.
    internal struct DoorArmBalance
    {
        private struct Joint
        {
            private Transform bone;
            private Quaternion before, after;

            internal void Capture(Transform joint)
            {
                bone = joint;
                before = joint.localRotation;
            }

            internal void Record() => after = bone.localRotation;

            internal void Restore()
            {
                if (bone && bone.localRotation.Equals(after)) bone.localRotation = before;
                bone = null;
            }
        }

        private Joint spine, collar, arm, elbow, wrist;
        internal bool Braced { get; private set; }

        internal void Restore()
        {
            spine.Restore();
            collar.Restore();
            arm.Restore();
            elbow.Restore();
            wrist.Restore();
            Braced = false;
        }

        internal void Reach(VillageWorkroomHandContacts hands, Transform actor, float weight,
            PlayerWallReachPose brace = default)
        {
            spine.Capture(hands.Spine);
            collar.Capture(hands.LeftUpperArm.parent);
            arm.Capture(hands.LeftUpperArm);
            elbow.Capture(hands.LeftForearm);
            wrist.Capture(hands.LeftHand);
            if (brace.Surface)
            {
                Vector3 lean = Vector3.Cross(brace.WorldNormal, Vector3.up);
                hands.Spine.rotation = Quaternion.AngleAxis(14f * brace.Weight, lean) * hands.Spine.rotation;
            }
            Pose(hands, actor, .28f * Mathf.Sin(weight * Mathf.PI), .50f * weight);
            Braced = brace.Surface && hands.Layer != null && hands.Layer.BraceDoor(brace, 1f);
            spine.Record();
            collar.Record();
            arm.Record();
            elbow.Record();
            wrist.Record();
        }

        internal static void Pose(VillageWorkroomHandContacts hands, Transform actor, float swing, float brace)
        {
            var upper = hands.LeftUpperArm;
            var forearm = hands.LeftForearm;
            upper.rotation = Quaternion.AngleAxis(13f * swing + 6f * brace, actor.right) *
                Quaternion.AngleAxis(-10f * brace, actor.forward) * upper.rotation;
            forearm.rotation = Quaternion.AngleAxis(5f * swing - 20f * brace, actor.right) * forearm.rotation;
        }
    }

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
        private Transform neck, head;
        private float counterSwing, balance;

        internal Transform SupportFoot { get; private set; }
        internal bool Braced { get; private set; }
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
            // Counter the travelling leg, opening the elbow a little on the
            // backswing. Both offsets meet at zero between authored strides.
            float reach = Ease(Vector3.Distance(from.position, to.position) / .82f);
            float pivot = Ease(Quaternion.Angle(from.rotation, to.rotation) / 75f);
            counterSwing = (leftFirst ? -1f : 1f) * Mathf.Sin(Mathf.PI * phase) * (.2f + .4f * reach);
            balance = Mathf.Sin(Mathf.PI * u) * (stride == DoorStride.Close ? .60f : .47f);
            // Roll the boot just clear of the floor for a pivot. Keep the
            // full high step when stepping over a raised balcony threshold.
            float height = sillHeight > 0f ? .082f + .45f * sillHeight
                : Mathf.Lerp(.022f, .062f, Mathf.Max(reach, .6f * pivot));
            float width = sillHeight > 0f ? .06f : Mathf.Lerp(.018f, .06f, pivot);
            Vector3 clearance = Vector3.up * height + motor.transform.right * (leftDown ? width : -width);
            var foot = new Pose(Vector3.Lerp(from.position, to.position, swing) + clearance * lift,
                Quaternion.Slerp(from.rotation, to.rotation, swing));
            SupportFoot = leftDown ? leftBoot : rightBoot;
            hero.Layer.GuideFeet(leftDown ? support : foot, leftDown ? foot : support, sillHeight);
            return true;
        }

        internal void Restore()
        {
            Braced = false;
            contactPose.Restore();
        }

        internal void FollowStride()
        {
            contactPose.Capture();
            DoorArmBalance.Pose(hands, player.Motor.transform, counterSwing, balance);
            contactPose.IncludeContactCorrections();
        }

        private PlayerFacialExpression? heldExpression;

        internal void EndListen()
        {
            Restore();
            if (hero && heldExpression.HasValue) hero.ReleaseContextualFacialExpression(this);
            heldExpression = null;
        }

        internal void Listen(PlayerDoorActionTarget handle, float weight, float glance, float lookDown,
            float breath, float beat, float inhale, float sigh)
        {
            if (!head)
            {
                neck = CityPedestrianHandProps.FindSocket(chest, "neck");
                head = CityPedestrianHandProps.FindSocket(neck, "head");
            }
            contactPose.Capture();
            Transform actor = player.Motor.transform;
            // Turn from the neck first. The shoulder follows just enough
            // to keep the wrist in reach without disturbing the planted feet.
            Vector3 target = handle.HandlePosition;
            float turn = glance * weight;
            float dip = (2.2f * sigh - 1.6f * breath) * weight;
            spine.rotation = Quaternion.AngleAxis(14f + dip, actor.right) * spine.rotation;
            // The ribs lead the shrug. Let the nearer shoulder fall a
            // little further on the exhale, then re-solve both contacts.
            float expansion = (inhale - .85f * sigh) * weight;
            chest.rotation = Quaternion.AngleAxis(-5f * turn, Vector3.up) *
                Quaternion.AngleAxis(-3.3f * expansion, actor.right) * chest.rotation;
            var leftCollar = hands.LeftUpperArm.parent;
            var rightCollar = upperArm.parent;
            leftCollar.rotation = Quaternion.AngleAxis(-9f * expansion, actor.forward) * leftCollar.rotation;
            rightCollar.rotation = Quaternion.AngleAxis(6f * expansion, actor.forward) * rightCollar.rotation;
            neck.rotation = Quaternion.AngleAxis(-12f * turn, Vector3.up) * neck.rotation;
            head.rotation = Quaternion.AngleAxis(-20f * turn + 4f * sigh, Vector3.up) *
                Quaternion.AngleAxis((12f * lookDown + 3f * sigh - breath - 10f) * weight, actor.right) *
                Quaternion.AngleAxis(-4f * turn, actor.forward) * head.rotation;
            hands.Apply(target, null, 1f);
            Braced = hero.Layer.BraceDoor(handle.Support(1f));
            GripError = Vector3.Distance(hands.RightGrip.position, target);
            contactPose.IncludeContactCorrections();

            // One deliberate, long blink. A slow district load must not
            // repeat it. Speech and any other facial owner retain priority.
            if (hero.HasSpeechFace) return;
            var expression = beat switch
            {
                >= .69f and < 1.40f => PlayerFacialExpression.ClosedBlink,
                >= .51f and < 1.64f => PlayerFacialExpression.HalfBlink,
                >= -.74f and < 2.32f => PlayerFacialExpression.Tense,
                _ => PlayerFacialExpression.Neutral
            };
            if (heldExpression != expression && hero.TrySetContextualFacialExpression(this, expression))
                heldExpression = expression;
            float exhale = Ease((beat - .67f) / .42f) - Ease((beat - 1.71f) / .63f);
            hero.SetContextualMouth(this, 32f * exhale, 26f * weight * (1f - exhale));
        }

        internal void ApplyGrip(PlayerAnimatedInteractionController interaction, Vector3 target, float hand,
            PlayerWallReachPose brace = default, float load = 0f)
        {
            VillageWorkroomHandContacts.RefreshPresentation(player, interaction);
            contactPose.Capture();
            // Let the chest lead the wrist. The imported grip is offset from
            // the wrist, so turn the hand into the push before solving the arm.
            Transform actor = player.Motor.transform;
            Vector3 reach = Vector3.ProjectOnPlane(target - actor.position, Vector3.up);
            float twist = Mathf.DeltaAngle(28f, Vector3.SignedAngle(actor.forward, reach, Vector3.up));
            twist = Mathf.Clamp(twist, -55f, 55f) * hand * (1f - .6f * brace.Weight) * (1f - load);
            if (brace.Surface)
            {
                // Preserve the approach pose across the change of actors.
                // Shift from pressure normal to the panel to the line of travel.
                Vector3 bendAxis = Vector3.Lerp(actor.right, Vector3.Cross(brace.WorldNormal, Vector3.up), load);
                spine.rotation = Quaternion.AngleAxis((10f + 4f * load) * brace.Weight, bendAxis) * spine.rotation;
            }
            spine.rotation = Quaternion.AngleAxis(twist * .55f, Vector3.up) * spine.rotation;
            chest.rotation = Quaternion.AngleAxis(twist * .45f, Vector3.up) * chest.rotation;
            Vector3 delta = target - upperArm.position;
            float lean = Mathf.Clamp((delta.magnitude - .59f) * 153f, 0f, 32f);
            Vector3 bend = Vector3.Cross(upperArm.position - spine.position, delta);
            spine.rotation = Quaternion.AngleAxis(lean * hand, bend) * spine.rotation;
            DoorArmBalance.Pose(hands, player.Motor.transform, counterSwing, .26f * hand + balance);
            Braced = brace.Surface && hero.Layer.BraceDoor(brace, load);
            Quaternion align = Quaternion.FromToRotation(hands.RightGrip.position - wrist.position,
                target - upperArm.position);
            wrist.rotation = Quaternion.Slerp(Quaternion.identity, align, hand) * wrist.rotation;
            hands.Apply(target, null, hand);
            GripError = Vector3.Distance(hands.RightGrip.position, target);
            contactPose.IncludeContactCorrections();
        }

    }
}
