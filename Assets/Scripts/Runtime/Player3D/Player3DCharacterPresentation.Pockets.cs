using UnityEngine;

namespace BarPromenade
{
    public sealed partial class Player3DCharacterPresentation
    {
        private FreeTravelIntent freeTravelIntent;
        private float pocketTime, leftPocketFill, rightPocketFill;
        private float rainExposure, pocketRain, pocketReturnDelay;
        internal float PocketFill(bool left) => left ? leftPocketFill : rightPocketFill;
        internal float PocketWeight => Mathf.SmoothStep(0f, 1f, pocketTime);

        private void ResetPocketWalk()
        {
            pocketTime = leftPocketFill = rightPocketFill = pocketRain = pocketReturnDelay = 0f;
        }

        private void ApplyPocketWalk(float dt, float armFreedom, bool reaching, float decayPose)
        {
            // A real contact, fall or equipped item owns the arm immediately.
            // A voluntary change of pace can play the complete withdrawal.
            if (reaching || freeTravelIntent == FreeTravelIntent.None || !hangoverHand ||
                !hangoverHand.isActiveAndEnabled || !pelvisBone || !registry.Anchors.Spine ||
                HasCarryPose || equipmentPoseOwner != null || combatGripOwner != null ||
                combatMotionOwner != null || balancePose.WallReach.Active ||
                !nauseaPose.IsNone || !vomitPose.IsNone || fallAmount > .001f || risePose.Active ||
                GameSessionState.EquippedDrinkItem != InventoryItemId.None ||
                StreetHangover.Present || armFreedom < .68f || HasContextualFacialExpression ||
                hangoverHand.LeftGripWeight > .001f || hangoverHand.RightGripWeight > .001f)
            {
                ResetPocketWalk();
                return;
            }

            bool sprint = freeTravelIntent == FreeTravelIntent.Sprint;
            bool moving = freeTravelIntent == FreeTravelIntent.Walk &&
                Mathf.Abs(forwardTravelSpeed) > .24f && runBlend < .09f && intoxicationAmount < .35f;
            if (dt > 0f)
            {
                // Draw up against the rain faster than we relax under cover.
                float rate = rainExposure > pocketRain ? 4.6f : 3.2f;
                pocketRain = Mathf.Lerp(pocketRain, rainExposure, 1f - Mathf.Exp(-rate * dt));
                // Keep resting hands tucked at a stop or on a turn. Start to
                // withdraw before an idle action actually takes the wrists.
                bool needsHands = Gesture == RestGesture.Cuff || Gesture == RestGesture.Hands ||
                    Gesture == RestGesture.Collar || Gesture == RestGesture.Chin || Gesture == RestGesture.Fingers;
                bool preparing = needsHands && restSeconds + .58f >= RestGestureDelay;
                pocketReturnDelay = StreetActive && (sprint || runBlend > .11f) ? .45f : Mathf.Max(0f, pocketReturnDelay - dt);
                bool hold = !sprint && !preparing && pocketReturnDelay <= 0f && (moving || pocketTime > .54f);
                pocketTime = Mathf.MoveTowards(pocketTime, hold ? 1f : 0f,
                    dt / (hold ? .82f : sprint ? (StreetActive ? .36f : .27f) : .55f));
            }
            leftPocketFill = rightPocketFill = 0f;
            if (pocketTime <= 0f) return;

            Vector3 across = (rightThighBone.position - leftThighBone.position).normalized;
            Vector3 up = (registry.Anchors.Spine.position - pelvisBone.position).normalized;
            Vector3 forward = Vector3.Cross(across, up).normalized;
            float freedom = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.68f, .97f, armFreedom));
            // Illness already rounds the spine. Keep some room for rain even
            // at the last appearance stage, then solve wrists from the new shoulders.
            layer.ApplyPocketPosture(PocketWeight * freedom * (1f - .66f * decayPose), pocketRain);
            // The left hand precedes the right, with the order reversed on exit.
            Place(true, Mathf.Clamp01(pocketTime / .82f));
            Place(false, Mathf.Clamp01((pocketTime - .18f) / .82f));

            void Place(bool left, float t)
            {
                if (t <= 0f) return;
                // First raise the fingers above the welt. The fingertips open
                // the pleat just ahead of the palm. Reverse this path on exit.
                float approach = Mathf.SmoothStep(0f, 1f, t / .61f);
                float slide = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.54f, 1f, t));
                float outside = 1f - slide;
                float fill = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.55f, .94f, t)) * freedom;
                if (left) leftPocketFill = fill;
                else rightPocketFill = fill;
                Vector3 side = left ? -across : across;
                // The lower M-65 pockets are centred at 0.955 m with staggered
                // flaps. Thread the hand behind the outer edge, cuff still out.
                Vector3 wrist = pelvisBone.position + side * (.123f + .082f * outside) +
                    up * ((left ? .152f : .164f) + .14f * outside) +
                    forward * (.091f + .083f * outside * outside);
                Vector3 pole = pelvisBone.position + side * .29f - forward * .19f + up * .26f;
                Vector3 fingers = -up * .94f - side * .21f - forward * .12f;
                layer.PlacePocketHand(left, wrist, pole, fingers, -forward - side * .45f, approach * freedom);
            }
        }
    }
}
