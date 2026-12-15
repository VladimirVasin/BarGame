using System;
using UnityEngine;

namespace BarPromenade
{
    /// <summary>Contacts layered over the production grounded settle, breathing idle and return clips.</summary>
    internal sealed class RidgeRailPose
    {
        private readonly Transform spine, chest, head;
        private readonly Side left, right;
        private readonly NpcHandPose fingers;

        internal RidgeRailPose(Player3DAssetRegistry body, NpcHandPose hands)
        {
            fingers = hands;
            spine = body.Anchors.Spine;
            chest = body.Anchors.Chest;
            head = body.Anchors.Head;
            left = new Side(body, hands, true);
            right = new Side(body, hands, false);
        }

        internal bool TryReserve(RidgeRailInteraction owner)
        {
            if (!fingers.TryCaptureGrip(owner, true, NpcHandGripKind.Cylindrical, exclusive: true)) return false;
            if (fingers.TryCaptureGrip(owner, false, NpcHandGripKind.Cylindrical, exclusive: true)) return true;
            fingers.ReleaseGrip(owner, true);
            return false;
        }

        internal void Release(RidgeRailInteraction owner)
        {
            if (!fingers) return;
            fingers.ReleaseGrip(owner, true);
            fingers.ReleaseGrip(owner, false);
        }

        internal static Vector3 WeightTransfer(Vector3 forward) => forward * .105f - Vector3.up * .052f;

        internal void Apply(RidgeRailInteraction owner, CityRailRestSpot rest, float progress, float yaw, float pitch)
        {
            float weight = Mathf.SmoothStep(0f, 1f, progress);
            if (weight > 0f)
            {
                // Pelvis travel comes from BeginPositioned. Undo only that displacement
                // at each boot, while the knees absorb the load and the back rounds.
                Vector3 travel = WeightTransfer(rest.Facing) * weight;
                left.Plant(rest.Facing, travel);
                right.Plant(rest.Facing, travel);
                spine.rotation = Quaternion.AngleAxis(16f * weight, rest.RailRight) * spine.rotation;
                chest.rotation = Quaternion.AngleAxis(9f * weight, rest.RailRight) * chest.rotation;
                float glance = Mathf.Clamp(pitch * .72f - 25f, -33f, 20f);
                head.rotation = Quaternion.AngleAxis(yaw * .65f * weight, Vector3.up) *
                    Quaternion.AngleAxis(glance * weight, rest.RailRight) * head.rotation;
            }
            // The left palm bears weight just before the right; release in reverse order.
            fingers.SetOwnedGrip(owner, true, left.Reach(rest, progress, .02f) * .18f);
            fingers.SetOwnedGrip(owner, false, right.Reach(rest, progress, .12f) * .18f);
        }

        private readonly struct Side
        {
            private readonly Transform upper, elbow, hand, foot;
            private readonly AnatomicalHandFrame palm;
            private readonly float sign;

            internal Side(Player3DAssetRegistry body, NpcHandPose hands, bool left)
            {
                sign = left ? -1f : 1f;
                palm = hands.GetAnatomicalFrame(left);
                upper = Bone(left ? Player3DAnatomicalPart.LeftUpperArm : Player3DAnatomicalPart.RightUpperArm);
                elbow = Bone(left ? Player3DAnatomicalPart.LeftForearm : Player3DAnatomicalPart.RightForearm);
                hand = Bone(left ? Player3DAnatomicalPart.LeftHand : Player3DAnatomicalPart.RightHand);
                foot = left ? body.Anchors.LeftFoot : body.Anchors.RightFoot;
                Transform Bone(Player3DAnatomicalPart part) => body.TryGetPart(part, out var joint)
                    ? joint.Bone : throw new InvalidOperationException("Missing hero joint " + part);
            }

            internal void Plant(Vector3 forward, Vector3 travel)
            {
                Transform knee = foot.parent;
                LimbTwoBoneIk.Solve(knee.parent, knee, foot, foot.position - travel, foot.rotation,
                    knee.position + forward * .4f);
            }

            internal float Reach(CityRailRestSpot rest, float progress, float delay)
            {
                float t = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(delay, delay + .68f, progress));
                if (t <= 0f) return 0f;
                Vector3 side = rest.RailRight * sign;
                Quaternion rotation = palm.ResolveHandRotation(Vector3.down, rest.Facing - side * .12f);
                Vector3 contact = rest.RailTop + side * .27f + Vector3.up * .019f;
                // Lift the fingers above the rail before settling them on its far side.
                float arc = 4f * t * (1f - t);
                Vector3 wrist = Vector3.Lerp(hand.position, palm.ResolveHandPosition(contact, rotation), t) +
                    (Vector3.up * .24f - rest.Facing * .11f) * arc;
                Vector3 pole = upper.position + side * .32f - Vector3.up * .30f - rest.Facing * .36f;
                LimbTwoBoneIk.Solve(upper, elbow, hand, wrist, Quaternion.Slerp(hand.rotation, rotation, t),
                    pole, Mathf.SmoothStep(0f, 1f, t * 3f), .99f, true);
                return Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.8f, 1f, t));
            }
        }
    }
}
