using UnityEngine;

namespace BarPromenade
{
    public sealed partial class Player3DCharacterPresentation
    {
        // A stowed crowbar can leave its grip registered on the ordinary street
        // rig. Keep actual combat, switching, shoves and protective reaches exclusive.
        private bool AlcoholMotionFree => combatMotionOwner == null && (combatGripOwner == null ||
            combatGripOwner is CombatActor actor && actor && !actor.HasWeaponInHand && !actor.IsSwitchingWeapon &&
            combatGrip is { State: CombatArmSupportState.Free, IsRecoveryOwned: false,
                IsShoving: false, IsBalanceReaching: false });

        internal float BackRest { get; set; }
        internal Vector3 TravelResponse { get; set; }
        internal float MotionSickness { get; private set; }
        private Player3DAnatomicalPart struck;
        private float soreness, impactStrength, cough, excess, focusLapse;
        private float windedAfterFall, flinch, coughPulse, headDip, fold, afterSip;
        private Transform droppedItem;
        private float glanceRemaining;

        private Vector3? DroppedItemFocus()
        {
            if (!droppedItem || !droppedItem.gameObject.activeInHierarchy || !actorFacingTransform ||
                !AlcoholMotionFree || IsClipActive || HasCarryPose || equipmentPoseOwner != null ||
                nauseaPose.Active || vomitPose.Active || balancePose.BraceWeight > 0) return null;
            Vector3 point = droppedItem.position;
            Vector3 offset = point - actorFacingTransform.position;
            return offset.sqrMagnitude <= 16 && Vector3.Dot(actorFacingTransform.forward, offset) >= -.15f
                ? point : (Vector3?)null;
        }

        internal void RememberLanding(Player3DAnatomicalPart part, float speed, Transform dropped = null)
        {
            droppedItem = dropped;
            glanceRemaining = dropped ? 1.65f : 0;
            struck = part;
            impactStrength = AlcoholMotion.Smooth(1.1f, 5, speed);
            soreness = impactStrength > 0 ? 3.5f : 0;
            MotionSickness = Mathf.Max(MotionSickness, impactStrength);
        }

        internal void QueueCough()
        {
            if (GameSessionState.IntoxicationLevel > 60 && !GameSessionState.BlackoutPending)
                cough = 1.45f;
        }

        internal void RideMotion(float stress, float seconds)
        {
            MotionSickness = Mathf.MoveTowards(MotionSickness, Mathf.Clamp01(stress),
                seconds * (stress > MotionSickness ? .55f : .13f));
        }

        private void AdvanceAlcoholPose(float seconds, float weight)
        {
            float dose = intoxicationAmount;
            glanceRemaining = Mathf.Max(0, glanceRemaining - seconds);
            if (glanceRemaining <= 0 || dose <= 0 || GameSessionState.BlackoutPending) droppedItem = null;
            if (dose <= 0 && soreness <= 0 && cough <= 0 && MotionSickness <= 0 && excess <= 0)
            {
                headDip = windedAfterFall = flinch = coughPulse = fold = focusLapse = afterSip = 0;
                return;
            }
            if (dose <= 0 || GameSessionState.BlackoutPending)
                soreness = cough = MotionSickness = excess = 0;
            soreness = Mathf.Max(0, soreness - seconds);
            cough = Mathf.Max(0, cough - seconds);
            MotionSickness = Mathf.Max(0, MotionSickness - seconds * .067f);
            excess = Mathf.MoveTowards(excess, GameSessionState.BlackoutPending ? 0 :
                AlcoholMotion.Excess, seconds * 1.4f);
            float age = statusSwayPhase / 1.35f;
            float fresh = GameSessionState.DrinkingCourse.Fresh;
            float slow = dose * (1 - fresh);
            afterSip = GameSessionState.DrinkingCourse.AfterSip * weight * AlcoholMotion.Smooth(.6f, .9f, dose);
            float sleepy = AlcoholMotion.Pulse(age % 6.9f, 3.3f, 4.65f, 4.95f);
            float buckle = AlcoholMotion.Pulse(age % 5.7f, 1.4f, 1.82f, 2.48f);
            float ache = AlcoholMotion.Smooth(0, .46f, 3.5f - soreness) *
                AlcoholMotion.Smooth(0, 2.25f, soreness) * impactStrength;
            windedAfterFall = ache * weight;
            coughPulse = AlcoholMotion.Doublet(1.45f - cough - .56f) * weight;
            flinch = dose * weight * AlcoholMotion.Doublet(age % 17f - 12f) *
                AlcoholMotion.Smooth(.65f, .95f, dose);
            fold = excess * buckle * weight;
            headDip = (slow * 4 + excess * (5 + 14 * sleepy) - fresh * dose * 3) * weight;
            focusLapse = Mathf.Max(excess * sleepy, slow * AlcoholMotion.Pulse(age % 8.4f, 4, 4.62f, 4.88f));
        }

        private void ApplyImpactReach(ref PlayerArmReachPose left, ref PlayerArmReachPose right,
            ref float temple, ref float coverMouth)
        {
            if (!EquipmentPosePhysicsAllowed || interactionHandoffLocked || IsClipActive || !hangoverHand ||
                equipmentPoseOwner != null || !actorFacingTransform || !pelvisBone) return;
            bool carryingDrink = carryPoseOwner is PlayerVodkaBottleController drink &&
                drink.Phase == PlayerVodkaBottleController.BottlePhase.Carrying && drink.BalancesWhileDrinking;
            if (HasCarryPose && !carryingDrink) return;

            // The right hand may still hold the bottle. Bring the free palm across
            // the lips only after lowering, without taking a grip or moving the prop.
            float cover = Mathf.Max(coughPulse, afterSip);
            if (cover > 0 && windedAfterFall < .01f && !left.Active && !balancePose.SurfaceHand(false).Active &&
                SurfaceHandFree(false) && registry.Anchors.Mouth)
            {
                coverMouth = cover;
                return;
            }
            if (carryingDrink) return;
            float weight = windedAfterFall;
            if (weight <= .001f) return;
            if (struck == Player3DAnatomicalPart.Head)
            {
                if (!left.Active && !balancePose.SurfaceHand(false).Active && balancePose.BraceWeight <= 0 &&
                    SurfaceHandFree(false))
                    temple = Mathf.Max(temple, weight);
                return;
            }
            bool useLeft = struck is Player3DAnatomicalPart.RightUpperArm or Player3DAnatomicalPart.RightForearm
                or Player3DAnatomicalPart.LeftShin or Player3DAnatomicalPart.LeftThigh or Player3DAnatomicalPart.LeftFoot;
            if ((useLeft ? left : right).Active || !SurfaceHandFree(!useLeft)) return;
            Vector3 front = actorFacingTransform.forward;
            Vector3 side = actorFacingTransform.right * (useLeft ? -1 : 1);
            Vector3 target, fingers = -side, normal = front;
            switch (struck)
            {
                case Player3DAnatomicalPart.LeftUpperArm:
                case Player3DAnatomicalPart.RightUpperArm:
                    target = (useLeft ? rightUpperArmBone : leftUpperArmBone).position + front * .115f;
                    break;
                case Player3DAnatomicalPart.LeftForearm:
                case Player3DAnatomicalPart.RightForearm:
                    target = (useLeft ? rightForearmBone : leftForearmBone).position + front * .105f;
                    break;
                case Player3DAnatomicalPart.Torso:
                case Player3DAnatomicalPart.LowerTorso:
                case Player3DAnatomicalPart.Pelvis:
                    target = pelvisBone.position + side * .16f - front * .155f + Vector3.up * .14f;
                    normal = -front;
                    break;
                default:
                    if (useLeft) left = BuildVomitKneeReach(false, weight);
                    else right = BuildVomitKneeReach(true, weight);
                    return;
            }
            Vector3 pole = chestBone.position + side * .33f - Vector3.up * .32f + front * .08f;
            var reach = new PlayerArmReachPose(true, !useLeft, target, normal, weight,
                elbowHintWorld: pole, fingerDirectionWorld: fingers);
            if (useLeft) left = reach;
            else right = reach;
        }
    }
}
