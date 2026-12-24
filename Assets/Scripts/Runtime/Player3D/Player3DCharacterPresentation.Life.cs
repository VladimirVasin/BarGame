using UnityEngine;

namespace BarPromenade
{
    internal enum RestGesture
    {
        Shift, Cuff, Neck, Hands, Breath, Collar, Chin, Fingers,
        GlanceLeft, GlanceRight, LookDown, Sway, ShoulderRoll, Rock, Shrug,
        Survey, LookBackLeft, LookBackRight, RelaxKnee, TurnBoot, Slouch,
        Straighten, ScratchNape, RubNose, AdjustJacket
    }

    public sealed partial class Player3DCharacterPresentation
    {
        private float restSeconds, restBlend, recoveryBreath, gradePitch, pivotLag, landingPulse;
        private float recoverySeconds, breathPhase, inhale;
        private float shoulderLift, wristFollow, neckRoll, restShift, eyeLead;
        private float gestureWeight, gestureTime;
        private float restYaw, restNod, restBend, restDip, restFootTurn, restPitch;
        private float quietSeconds, gestureDuration, gestureSide, gestureScale;
        private uint gestureSeed = 0x27d4eb2d, played, lastGesture, penultimate, thirdLast;
        private bool glanceLead, restHeadContact;
        private bool leftIdleGrip;
        private float RestGestureDelay { get; set; }
        private RestGesture Gesture { get; set; }
        internal CityLayout IdleCityLayout { private get; set; }
        internal RestGesture CurrentRestGesture => Gesture;
        internal float RestGestureWeight => gestureWeight;
        internal float RecoveryBreath => recoveryBreath;

        private static bool NeedsRestHands(RestGesture gesture) =>
            gesture is RestGesture.Cuff or RestGesture.Hands or RestGesture.Collar or RestGesture.Chin
                or RestGesture.Fingers or RestGesture.ScratchNape or RestGesture.RubNose or RestGesture.AdjustJacket;

        private static bool LooksAround(RestGesture gesture) =>
            gesture is RestGesture.GlanceLeft or RestGesture.GlanceRight or RestGesture.Survey
                or RestGesture.LookBackLeft or RestGesture.LookBackRight;

        // Check the sweep only when choosing a gesture. A river or the coast
        // never becomes a target, including under the hero on a bridge.
        private bool NearWater()
        {
            if (IdleCityLayout == null) return false;
            var origin = actorFacingTransform.position;
            if (IdleCityLayout.IsWater(origin)) return true;
            for (int angle = -60; angle <= 60; angle += 30)
            {
                var direction = Quaternion.AngleAxis(angle, Vector3.up) * actorFacingTransform.forward;
                for (int metres = 2; metres <= 16; metres *= 2)
                    if (IdleCityLayout.IsWater(origin + direction * metres)) return true;
            }
            return false;
        }

        private float NextRestSample()
        {
            gestureSeed = unchecked(gestureSeed * 1664525u + 1013904223u);
            return (gestureSeed >> 8) * (1f / 16777216f);
        }

        // A small shuffle bag local to this rig. No game RNG, frame polling
        // for targets or scene scans. Keep the last three out across refills.
        private void ScheduleRestGesture()
        {
            const int count = (int)RestGesture.AdjustJacket + 1;
            bool first = quietSeconds < 3f;
            RestGestureDelay = first ? 3.2f + 2.5f * NextRestSample() :
                2.8f + (quietSeconds < 40f ? 4f : 8f) * NextRestSample();
            float at = quietSeconds + RestGestureDelay;
            bool canLook = !attentionFocus.HasValue && attentionWeight < .01f && !NearWater();
            uint eligible = 0;
            for (int i = 0; i < count; i++)
            {
                var g = (RestGesture)i;
                if (!canLook && LooksAround(g)) continue;
                if (at < 8f && g is not (RestGesture.Shift or RestGesture.GlanceLeft or RestGesture.GlanceRight
                    or RestGesture.LookDown or RestGesture.Sway or RestGesture.Shrug or RestGesture.Breath)) continue;
                if (at < 20f && i >= (int)RestGesture.Survey) continue;
                eligible |= 1u << i;
            }
            eligible &= ~(lastGesture | penultimate | thirdLast);
            if ((eligible & ~played) == 0) played &= ~eligible;
            int choices = 0;
            for (int i = 0; i < count; i++)
            {
                if ((eligible & ~played & (1u << i)) == 0) continue;
                choices++;
                if (NextRestSample() * choices < 1f) Gesture = (RestGesture)i;
            }
            gestureSide = NextRestSample() < .5f ? -1f : 1f;
            gestureScale = .84f + .16f * NextRestSample();
            gestureDuration = Gesture switch
            {
                RestGesture.GlanceLeft or RestGesture.GlanceRight => 1.35f,
                RestGesture.LookBackLeft or RestGesture.LookBackRight or RestGesture.Breath => 3.2f,
                RestGesture.Survey or RestGesture.Sway => 4.1f,
                _ => 2.45f
            } * (.91f + .21f * NextRestSample());
        }

        private void FinishRestGesture()
        {
            if (gestureTime > 0f)
            {
                thirdLast = penultimate;
                penultimate = lastGesture;
                lastGesture = 1u << (int)Gesture;
                played |= lastGesture;
            }
            restSeconds = gestureTime = RestGestureDelay = 0f;
        }

        private void ResetLifeMotion()
        {
            FinishRestGesture();
            quietSeconds = restBlend = recoveryBreath = gradePitch = pivotLag = landingPulse = 0f;
            recoverySeconds = breathPhase = inhale = 0f;
            shoulderLift = wristFollow = neckRoll = restShift = eyeLead = gestureWeight = 0f;
            restYaw = restNod = restBend = restDip = restFootTurn = restPitch = 0f;
            glanceLead = restHeadContact = false;
            ResetPocketWalk();
            ReleaseIdleGrip();
        }

        private void AdvanceRunBreath(float dt)
        {
            const float duration = 7f;
            if (streetMotor && streetMotor.SustainedRun) recoverySeconds = duration;
            else recoverySeconds = Mathf.Max(0f, recoverySeconds - dt);
            if (recoverySeconds <= 0f)
            {
                breathPhase = inhale = recoveryBreath = 0f;
                return;
            }

            // Let the last braking step finish before the deep exhale.
            // Keep one continuous rhythm as the ribs, shoulders and jaw settle.
            float effort = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(recoverySeconds / (duration - 1.1f)));
            recoveryBreath = Mathf.MoveTowards(recoveryBreath, effort, dt * 2.2f);
            breathPhase = Mathf.Repeat(breathPhase + dt * Mathf.Lerp(.32f, 1.16f, effort), 1f);
            // A quick intake, then a longer release. Each cycle has a soft crest.
            float rise = Mathf.Lerp(.46f, .33f, effort);
            inhale = Mathf.SmoothStep(0f, 1f, breathPhase < rise
                ? breathPhase / rise : (1f - breathPhase) / (1f - rise));
        }

        private void AdvanceLifeMotion(float dt, float free, float fatigue, float decay)
        {
            if (dt > 0f)
            {
                landingTime += dt;
                AdvanceRunBreath(dt);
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

                bool quiet = FittingWeight <= .001f && recoveryBreath < .15f && planarSpeed < .04f && Mathf.Abs(turnIntent) < .04f && free > .9f &&
                    freeTravelIntent is not (FreeTravelIntent.Walk or FreeTravelIntent.Sprint) &&
                    !IsClipActive && !interactionHandoffLocked && torsoLookOwner == null && combatMotionOwner == null &&
                    (!streetMotor || !streetMotor.isActiveAndEnabled ||
                        streetMotor.IsGrounded && freeTravelIntent == FreeTravelIntent.Rest) &&
                    !HasSpeechFace && !HasContextualFacialExpression && !StreetHangover.Present &&
                    intoxicationAmount < .35f && !HasCarryPose && equipmentPoseOwner == null &&
                    GameSessionState.EquippedDrinkItem == InventoryItemId.None && !GameTimeScaleRuntime.IsPaused;
                restBlend = Mathf.MoveTowards(restBlend, quiet ? 1f : 0f, dt * (quiet ? 2f : 5f));
                if (quiet)
                {
                    if (RestGestureDelay <= 0f) ScheduleRestGesture();
                    quietSeconds += dt;
                    restSeconds += dt;
                    gestureTime = Mathf.Clamp01((restSeconds - RestGestureDelay) / gestureDuration);
                    if (gestureTime >= 1f) FinishRestGesture();
                }
                else
                {
                    quietSeconds = 0f;
                    if (restBlend <= 0f || free < .68f || HasSpeechFace || HasContextualFacialExpression)
                        FinishRestGesture();
                }
            }
            float u = gestureTime;
            gestureWeight = Mathf.SmoothStep(0f, 1f, Mathf.Min(u, 1f - u) * 3.4f) * restBlend * free;
            float shift = restBlend * Mathf.Sin(statusSwayPhase * .74f);
            float phase = statusSwayPhase * (1.22f + fatigue * .14f);
            float breath = Mathf.Sin(phase) * (.42f + .4f * decay) +
                recoveryBreath * (7.5f * inhale - 1.5f);
            if (Gesture == RestGesture.Breath) breath += 3.2f * gestureWeight * Mathf.Sin(u * 6.28f);
            shoulderLift = free * (breath + .6f * shift);
            restShift = free * (shift * .85f + (Gesture == RestGesture.Shift ? gestureWeight * 2.6f : 0f));
            neckRoll = Gesture == RestGesture.Neck ? gestureWeight * 10f * Mathf.Sin(u * 6.28f) : 0f;
            eyeLead = free * (1f - attentionWeight) * (1.5f * Mathf.Sin(phase * .73f) + pivotLag * .5f + streetWeight * dynamics.Lead);
            ShapeRestGesture(u, fatigue);
            wristFollow = free * (Mathf.Clamp(travelPitch * .85f, -4f, 4f) +
                locomotionBlend * Mathf.Sin(6.283185f * contactPhase - .92f) * (2.4f + 2f * runBlend));
            float land = Mathf.Clamp01(landingTime / .38f);
            landingPulse = landingStrength * Mathf.Sin(Mathf.PI * land) * (1f - land) * 1.65f;
        }

        private void ShapeRestGesture(float u, float fatigue)
        {
            restYaw = restNod = restBend = restDip = restFootTurn = restPitch = 0f;
            glanceLead = false;
            if (gestureWeight <= 0f) return;
            float weight = gestureWeight * gestureScale;
            float side = gestureSide * weight;
            float wave = Mathf.Sin(u * (2f * Mathf.PI));
            float look = weight * (1f - attentionWeight);
            if (LooksAround(Gesture))
            {
                // Pupils move first, then the neck and finally the ribs.
                glanceLead = u < .16f && !attentionFocus.HasValue;
                float direction = Gesture switch
                {
                    RestGesture.Survey => gestureSide * Mathf.SmoothStep(1f, -1f, (u - .37f) / .27f),
                    RestGesture.GlanceLeft or RestGesture.LookBackLeft => -1f,
                    _ => 1f
                };
                bool deep = Gesture is RestGesture.LookBackLeft or RestGesture.LookBackRight;
                float sweep = direction * look;
                eyeLead += sweep * (deep ? 45f : Gesture == RestGesture.Survey ? 32f : 23f) *
                    Mathf.SmoothStep(0f, 1f, (u - .055f) / .18f);
                restYaw = sweep * (deep ? 17f : 5f) * Mathf.SmoothStep(0f, 1f, (u - .14f) / .21f);
                restNod = -3.5f * look;
                return;
            }
            switch (Gesture)
            {
                case RestGesture.LookDown: restNod = -19f * look; restBend = 3f * weight; break;
                case RestGesture.Sway: restShift += 3.7f * side * wave; neckRoll -= side * wave * 2f; break;
                case RestGesture.ShoulderRoll: shoulderLift += 6f * weight * wave; restBend = -3f * weight; break;
                case RestGesture.Rock: restPitch = 3.5f * weight * wave; restDip = .009f * weight; break;
                case RestGesture.Shrug: shoulderLift += 5f * weight; neckRoll += 3f * side; break;
                case RestGesture.RelaxKnee: restDip = .028f * weight; restShift += 3.4f * side; break;
                case RestGesture.TurnBoot: restShift += 2.4f * weight; restFootTurn = -8f * weight; break;
                case RestGesture.Slouch: restBend = (6f + 3f * fatigue) * weight; restNod = -5f * look; break;
                case RestGesture.Straighten: restBend = -5f * weight; shoulderLift += 2f * weight; break;
                case RestGesture.ScratchNape: neckRoll = 8f * look; restNod = -8f * look; break;
                case RestGesture.RubNose: restNod = -6f * look; break;
                case RestGesture.AdjustJacket: restBend = 4f * weight; shoulderLift -= 3f * weight; break;
            }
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
                    curl = .67f;
                    break;
                case RestGesture.Fingers:
                    curl = .32f + .2f * brush;
                    break;
                case RestGesture.ScratchNape:
                    curl = .44f;
                    break;
                case RestGesture.RubNose:
                    curl = .49f;
                    break;
                case RestGesture.AdjustJacket:
                    Vector3 hem = pelvisBone.position + .18f * f + (.14f + .035f * brush) * up;
                    left = Reach(false, hem - .13f * r, -f, -up);
                    right = Reach(true, hem + .13f * r, -f, -up);
                    curl = .6f;
                    break;
            }
            if (curl <= 0f || !hangoverHand || !hangoverHand.isActiveAndEnabled) return;
            if (hangoverHand.RightGripWeight <= .001f || idleGripCaptured)
            {
                idleGripCaptured = hangoverHand.TryCaptureGrip(this, false, NpcHandGripKind.Cylindrical);
                if (idleGripCaptured) hangoverHand.SetOwnedGrip(this, false, curl * gestureWeight, curl * gestureWeight * .76f);
                restHeadContact = idleGripCaptured && Gesture is RestGesture.Chin or RestGesture.ScratchNape or RestGesture.RubNose;
            }
            if (Gesture is RestGesture.Hands or RestGesture.AdjustJacket && (hangoverHand.LeftGripWeight <= .001f || leftIdleGrip))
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
