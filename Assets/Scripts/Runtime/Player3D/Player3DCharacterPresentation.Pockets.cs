using UnityEngine;

namespace BarPromenade
{
    public sealed partial class Player3DCharacterPresentation
    {
        private FreeTravelIntent freeTravelIntent;
        private float pocketTime, leftPocketFill, rightPocketFill;
        private const float PocketWalkDelay = 3f;
        private float rainExposure, pocketRain, walkingSeconds;
        private bool pocketsSettled;
        internal bool BareFeet => pocketWardrobe && pocketWardrobe.IsConfigured &&
            (pocketWardrobe.HasAppearanceLease || pocketWardrobe.GetEquippedItem("boots") == null);

        internal RetroSfxId ClothingStep(bool wet)
        {
            if (!pocketWardrobe || pocketWardrobe.HasAppearanceLease) return RetroSfxId.None;
            return ClothingStep(pocketWardrobe.GetEquippedItem("jacket") != null,
                pocketWardrobe.GetEquippedItem("shirt") != null,
                pocketWardrobe.GetEquippedItem("trousers"), wet, pocketRain > .32f);
        }

        internal static RetroSfxId ClothingStep(bool jacket, bool shirt, string trousers, bool wet, bool raining)
        {
            if (jacket)
                return raining ? RetroSfxId.RainSleeve : wet ? RetroSfxId.WetCloth : RetroSfxId.JacketStep;
            if (shirt) return wet || raining ? RetroSfxId.WetCloth : RetroSfxId.ShirtMove;
            if (trousers == null || trousers == "hero_briefs") return RetroSfxId.None;
            return wet || raining ? RetroSfxId.WetCloth : RetroSfxId.DenimMove;
        }

        internal float PocketFill(bool left) => left ? leftPocketFill : rightPocketFill;
        internal float PocketWeight => Mathf.SmoothStep(0f, 1f, pocketTime);

        internal bool SurfaceContactAllowed => isActiveAndEnabled && hangoverHand && hangoverHand.isActiveAndEnabled &&
            (!IsClipActive || MobileDrink) && !interactionHandoffLocked && !risePose.Active && !ragdollPoseActive &&
            fallAmount <= .001f && (!HasCarryPose || carryPoseOwner is PlayerVodkaBottleController) &&
            combatMotionOwner == null && (combatGripOwner == null || intoxicationAmount > 0 && AlcoholMotionFree) &&
            nauseaPose.IsNone && vomitPose.IsNone &&
            (!HasContextualFacialExpression || contextualFaceOwner is PlayerStreetSmokingController) &&
            !OwnedAttentionPresentationFrozen && !scopedPresentationFrozen;

        private bool leftPalmLoaded, rightPalmLoaded;
        internal bool PalmLoaded(bool right) => right ? rightPalmLoaded : leftPalmLoaded;

        private void PlaceBalancePalm(in PlayerWallReachPose pose)
        {
            if (!pose.Surface) return;
            bool touching = layer.PlaceSurfaceHand(pose);
            if (pose.RightHand) rightPalmLoaded = touching;
            else leftPalmLoaded = touching;
        }

        internal PlayerHandEquipmentController HandEquipment { get; set; }

        internal bool SurfaceHandFree(bool right) =>
            (!HandEquipment || (right ? !HandEquipment.Passing : !HandEquipment.HasLeft)) &&
            (equipmentPoseOwner == null || !right && (equipmentRightArmOnly ||
                equipmentPoseOwner is PlayerStreetSmokingController smoke &&
                smoke.Phase != PlayerStreetSmokingController.SmokingPhase.Lighting)) &&
            ((scopedClipOwner ?? carryPoseOwner) is not PlayerVodkaBottleController drink ||
             !right && drink.LeftHandContact <= .001f) &&
            (right || StreetHangover.TempleHold <= .001f) &&
            hangoverHand.FreeForSurface(!right);

        private void ResetPocketWalk()
        {
            pocketTime = leftPocketFill = rightPocketFill = pocketRain = walkingSeconds = 0f;
            pocketsSettled = false;
        }

        private void ApplyPocketWalk(float dt, float armFreedom, bool reaching, float decayPose,
            PlayerPedestrianContact pass)
        {
            // A real contact, fall or equipped item owns the arm immediately.
            // A voluntary change of pace can play the complete withdrawal.
            if (pocketWardrobe != null && pocketWardrobe.GetEquippedItem("jacket") == null ||
                reaching || freeTravelIntent == FreeTravelIntent.None || !hangoverHand ||
                !hangoverHand.isActiveAndEnabled || !pelvisBone || !registry.Anchors.Spine ||
                HasCarryPose || equipmentPoseOwner != null || combatGripOwner != null ||
                combatMotionOwner != null || balancePose.WallReach.Active && !balancePose.WallReach.Surface ||
                !nauseaPose.IsNone || !vomitPose.IsNone || fallAmount > .001f || risePose.Active ||
                GameSessionState.RightHandItem != InventoryItemId.None ||
                StreetHangover.Present || armFreedom < .68f || HasContextualFacialExpression ||
                hangoverHand.LeftGripWeight > .001f || hangoverHand.RightGripWeight > .001f)
            {
                ResetPocketWalk();
                return;
            }

            bool sprint = freeTravelIntent == FreeTravelIntent.Sprint;
            bool walking = freeTravelIntent == FreeTravelIntent.Walk &&
                forwardTravelSpeed > .0001f && runBlend < .09f && intoxicationAmount < .35f;
            if (dt > 0f)
            {
                // Draw up against the rain faster than we relax under cover.
                float rate = rainExposure > pocketRain ? 4.6f : 3.2f;
                pocketRain = Mathf.Lerp(pocketRain, rainExposure, 1f - Mathf.Exp(-rate * dt));
                // Keep resting hands tucked at a stop or on a turn. Start to
                // withdraw before an idle action actually takes the wrists.
                bool preparing = RestGestureDelay > 0f && NeedsRestHands(Gesture) && restSeconds + .58f >= RestGestureDelay;
                if (sprint || preparing || runBlend > .11f || intoxicationAmount >= .35f)
                    pocketsSettled = false;
                // Only the part of a long frame *after* three seconds counts
                // towards insertion. A blocked walk cannot bank this time.
                float remaining = PocketWalkDelay - walkingSeconds;
                walkingSeconds = walking && !preparing ? Mathf.Min(PocketWalkDelay, walkingSeconds + dt) : 0f;
                bool hold = pocketsSettled || walkingSeconds >= PocketWalkDelay;
                float step = hold && !pocketsSettled ? Mathf.Max(0f, dt - remaining) : dt;
                bool wasTucked = pocketTime >= .64f;
                pocketTime = Mathf.MoveTowards(pocketTime, hold ? 1f : 0f,
                    step / (hold ? .82f : sprint ? (StreetActive ? .36f : .27f) : .55f));
                if (wasTucked != (pocketTime >= .64f) && pocketWardrobe && !pocketWardrobe.HasAppearanceLease)
                    RetroAudio.PlayAt(RetroSfxId.Pocket, pelvisBone.position);
                if (pocketTime >= 1f) pocketsSettled = true;
            }
            leftPocketFill = rightPocketFill = 0f;
            if (pocketTime <= 0f) return;

            Vector3 across = (rightThighBone.position - leftThighBone.position).normalized;
            Vector3 up = (registry.Anchors.Spine.position - pelvisBone.position).normalized;
            Vector3 forward = Vector3.Cross(across, up).normalized;
            float freedom = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.68f, .97f, armFreedom));
            // Illness already rounds the spine. Keep some room for rain even
            // at the last appearance stage, then solve wrists from the new shoulders.
            // Withdraw through the pocket opening before the brow reach settles.
            float leftOut = Mathf.Max(balancePose.SurfaceHand(false).Weight, WatchGlare);
            float rightOut = balancePose.SurfaceHand(true).Weight;
            if (pass != null)
            {
                float takeOut = Mathf.Max(pass.Tuck, pass.Reach);
                if (!pass.RightHand || pass.Tight) leftOut = Mathf.Max(leftOut, takeOut);
                if (pass.RightHand || pass.Tight) rightOut = Mathf.Max(rightOut, takeOut);
            }
            float tucked = 1f - .5f * (leftOut + rightOut);
            layer.ApplyPocketPosture(tucked * PocketWeight * freedom * (1f - .66f * decayPose), pocketRain);
            // The left hand precedes the right, with the order reversed on exit.
            Place(true, Mathf.Clamp01(pocketTime / .82f) * (1f - Mathf.Clamp01(leftOut * 1.8f)));
            Place(false, Mathf.Clamp01((pocketTime - .18f) / .82f) * (1f - Mathf.Clamp01(rightOut * 1.8f)));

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
