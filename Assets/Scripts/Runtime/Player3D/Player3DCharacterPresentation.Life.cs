using UnityEngine;

namespace BarPromenade
{
    internal enum RestGesture { Shift, Cuff, Neck, Hands, Breath, Collar, Chin, Fingers }

    public sealed partial class Player3DCharacterPresentation
    {
        private float restSeconds, restBlend, recoveryBreath, gradePitch, pivotLag, landingPulse;
        private float shoulderLift, wristFollow, neckRoll, restShift, eyeLead;
        private float gestureWeight, gestureTime;
        private int gestureIndex;
        private bool leftIdleGrip;
        private float RestGestureDelay => 4.2f + Mathf.Repeat(gestureIndex * 3.71f, 5.9f);
        private RestGesture Gesture => (RestGesture)(gestureIndex % 8);
        internal RestGesture CurrentRestGesture => Gesture;
        internal float RestGestureWeight => gestureWeight;

        private void ResetLifeMotion()
        {
            gestureTime = restSeconds = restBlend = recoveryBreath = gradePitch = pivotLag = landingPulse = 0f;
            shoulderLift = wristFollow = neckRoll = restShift = eyeLead = gestureWeight = 0f;
            ResetPocketWalk();
            ReleaseIdleGrip();
        }

        private void AdvanceLifeMotion(float dt, float free, float fatigue, float decay)
        {
            if (dt > 0f)
            {
                landingTime += dt;
                recoveryBreath = Mathf.MoveTowards(recoveryBreath, runBlend, dt * (runBlend > recoveryBreath ? .34f : .18f));
                float slope = 0f;
                if (LeftFootGround.HasSurface && RightFootGround.HasSurface)
                {
                    Vector3 line = leftFootBone.position - rightFootBone.position;
                    float along = Vector3.Dot(line, actorFacingTransform.forward);
                    slope = (LeftFootGround.HeelY - RightFootGround.HeelY) * along / (.04f + along * along);
                }
                gradePitch = Mathf.Lerp(gradePitch, Mathf.Clamp(slope * 12f, -3f, 6f) * locomotionBlend,
                    1f - Mathf.Exp(-7f * dt));
                pivotLag = Mathf.Lerp(pivotLag, Mathf.Clamp(turnIntent, -1f, 1f) * (7f + 3f * intoxicationAmount),
                    1f - Mathf.Exp(-11f * dt));

                bool quiet = planarSpeed < .04f && Mathf.Abs(turnIntent) < .04f && free > .9f &&
                    !HasSpeechFace && !HasContextualFacialExpression && !StreetHangover.Present &&
                    intoxicationAmount < .35f && !HasCarryPose && equipmentPoseOwner == null &&
                    GameSessionState.EquippedDrinkItem == InventoryItemId.None && !GameTimeScaleRuntime.IsPaused;
                restBlend = Mathf.MoveTowards(restBlend, quiet ? 1f : 0f, dt * (quiet ? 2f : 5f));
                if (quiet)
                {
                    restSeconds += dt;
                    gestureTime = Mathf.Clamp01((restSeconds - RestGestureDelay) / (Gesture == RestGesture.Breath ? 3.2f : 2.45f));
                    if (gestureTime >= 1f)
                    {
                        gestureIndex = (gestureIndex + 1) % 104;
                        restSeconds = gestureTime = 0f;
                    }
                }
                else if (restBlend <= 0f)
                {
                    if (gestureTime > 0f) gestureIndex = (gestureIndex + 1) % 104;
                    restSeconds = gestureTime = 0f;
                }
            }
            float u = gestureTime;
            gestureWeight = Mathf.SmoothStep(0f, 1f, Mathf.Min(u, 1f - u) * 3.4f) * restBlend * free;
            float shift = restBlend * Mathf.Sin(statusSwayPhase * .74f);
            float phase = statusSwayPhase * (1.22f + fatigue * .14f);
            float breath = Mathf.Sin(phase) * (.42f + .4f * decay) +
                recoveryBreath * Mathf.Sin(statusSwayPhase * 2.73f) * 2.1f;
            if (Gesture == RestGesture.Breath) breath += 3.2f * gestureWeight * Mathf.Sin(u * 6.28f);
            shoulderLift = free * (breath + .6f * shift);
            restShift = free * (shift * .85f + (Gesture == RestGesture.Shift ? gestureWeight * 2.6f : 0f));
            neckRoll = Gesture == RestGesture.Neck ? gestureWeight * 10f * Mathf.Sin(u * 6.28f) : 0f;
            eyeLead = free * (1f - attentionWeight) * (1.5f * Mathf.Sin(phase * .73f) + pivotLag * .5f + streetWeight * dynamics.Lead);
            wristFollow = free * (Mathf.Clamp(travelPitch * .85f, -4f, 4f) +
                locomotionBlend * Mathf.Sin(6.283185f * contactPhase - .92f) * (2.4f + 2f * runBlend));
            float land = Mathf.Clamp01(landingTime / .38f);
            landingPulse = landingStrength * Mathf.Sin(Mathf.PI * land) * (1f - land) * 1.65f;
        }

        private void PlaceRestHands(ref PlayerArmReachPose left, ref PlayerArmReachPose right)
        {
            if (gestureWeight <= .001f || left.Active || right.Active || !chestBone || !actorFacingTransform) return;
            Vector3 f = actorFacingTransform.forward, r = actorFacingTransform.right, up = Vector3.up;
            Vector3 centre = chestBone.position + f * .26f;
            float brush = Mathf.Sin(gestureTime * 23f);
            float curl = 0f;
            switch (Gesture)
            {
                case RestGesture.Cuff:
                    Vector3 cuff = centre + .038f * f - .09f * up + .04f * r;
                    left = Reach(false, cuff, up, r + .38f * f);
                    right = Reach(true, cuff - .123f * r + .056f * up + .019f * brush * r,
                        up, -r + .12f * f);
                    curl = .4f;
                    break;
                case RestGesture.Hands:
                    centre += .049f * f - .021f * up;
                    Vector3 slide = (.65f * up + .76f * f);
                    left = Reach(false, centre - .021f * r + .023f * brush * slide, -r, slide);
                    right = Reach(true, centre + .021f * r - .023f * brush * slide, r, slide);
                    curl = .14f;
                    break;
                case RestGesture.Collar:
                    right = Reach(true, neckBone.position + f * .145f + r * .086f + up * (.016f * brush - .016f),
                        f, up - .24f * r);
                    curl = .62f;
                    break;
                case RestGesture.Chin:
                    right = Reach(true, registry.Anchors.Mouth.position + f * .036f - up * .046f +
                        r * (.043f + .014f * brush), (f - .3f * up).normalized, up - .61f * r);
                    curl = .34f;
                    break;
                case RestGesture.Fingers:
                    curl = .32f + .2f * brush;
                    break;
            }
            if (curl <= 0f || !hangoverHand || !hangoverHand.isActiveAndEnabled) return;
            if (hangoverHand.RightGripWeight <= .001f || idleGripCaptured)
            {
                idleGripCaptured = hangoverHand.TryCaptureGrip(this, false, NpcHandGripKind.Cylindrical);
                if (idleGripCaptured) hangoverHand.SetOwnedGrip(this, false, curl * gestureWeight, curl * gestureWeight * .76f);
            }
            if (Gesture == RestGesture.Hands && (hangoverHand.LeftGripWeight <= .001f || leftIdleGrip))
            {
                leftIdleGrip = hangoverHand.TryCaptureGrip(this, true, NpcHandGripKind.Cylindrical);
                if (leftIdleGrip) hangoverHand.SetOwnedGrip(this, true, curl * gestureWeight);
            }

            PlayerArmReachPose Reach(bool isRight, Vector3 point, Vector3 normal, Vector3 fingers)
            {
                Vector3 outside = r * (isRight ? 1f : -1f);
                Vector3 pole = chestBone.position + outside * .31f - up * .34f + f * .14f;
                return new PlayerArmReachPose(true, isRight, point + outside * (.09f * (1f - gestureWeight)),
                    normal, gestureWeight, elbowHintWorld: pole, fingerDirectionWorld: fingers);
            }
        }
    }
}
