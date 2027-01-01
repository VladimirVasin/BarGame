using UnityEngine;

namespace BarPromenade
{
    public sealed partial class Player3DCharacterPresentation
    {
        private object sleepBodyOwner;
        private Transform sleepingEye;
        private float sleepNightmare, sleepRecovery, sleepStartle, sleepSeatedIdle, sleepBodySeconds;
        private bool sleepBodyApplied, openingAftershock, sleepCurlApplied;
        private Quaternion sleepChestBase, sleepNeckBase, sleepHeadBase;
        private Quaternion restingWrist;
        private Quaternion sleepLeftUpperBase, sleepLeftForearmBase, sleepLeftHandBase;
        private Quaternion sleepRightUpperBase, sleepRightForearmBase, sleepRightHandBase;

        /// <summary>The shared bed clock supplies time and envelopes; this layer never advances an action.</summary>
        public bool TrySetSleepBodyPresentation(object owner, float nightmare01, float recovery01,
            float elapsedSeconds, float startle01 = 0f, float seatedIdle01 = 0f, bool openingAftershock = false)
        {
            if (owner == null || !isActiveAndEnabled || registry == null || headBone == null ||
                neckBone == null || chestBone == null || ragdollPoseActive ||
                !float.IsFinite(nightmare01) || !float.IsFinite(recovery01) ||
                !float.IsFinite(elapsedSeconds) || !float.IsFinite(startle01) || !float.IsFinite(seatedIdle01) ||
                (sleepBodyOwner != null && !ReferenceEquals(sleepBodyOwner, owner))) return false;
            sleepBodyOwner = owner;
            this.openingAftershock = openingAftershock;
            sleepNightmare = Mathf.Clamp01(nightmare01);
            sleepRecovery = Mathf.Clamp01(recovery01);
            sleepStartle = Mathf.Clamp01(startle01);
            sleepSeatedIdle = Mathf.Clamp01(seatedIdle01);
            sleepBodySeconds = Mathf.Max(0f, elapsedSeconds);
            return true;
        }

        public void ReleaseSleepBodyPresentation(object owner)
        {
            if (owner == null || !ReferenceEquals(sleepBodyOwner, owner)) return;
            RestoreSleepBodyPresentation();
            sleepBodyOwner = null;
            openingAftershock = false;
            sleepNightmare = sleepRecovery = sleepStartle = sleepSeatedIdle = sleepBodySeconds = 0f;
        }

        // Correct the sampled arm before exposing even the first frame to a
        // camera. The sofa runs along room +Z. Aim each segment along the seam
        // separately so a near-straight elbow cannot flip to the other IK pole.
        private void RestSleepingArm()
        {
            float t = activeClipNormalizedTime;
            float weight = ActiveClipName switch
            {
                "BedEnter" => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.84f, .983f, t)),
                "BedSleepLoop" => 1f,
                "BedExit" => 1f - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.055f, .163f, t)),
                _ => 0f
            };
            if (weight <= 0f || !leftHandBone || !leftUpperArmBone || !leftForearmBone) return;
            Vector3 hip = pelvisBone.position;
            Vector3 elbow = hip + new Vector3(-.292f, .018f, -.18f);
            Vector3 wrist = hip + new Vector3(-.275f, .003f, .102f);
            Aim(leftUpperArmBone, leftForearmBone, elbow, weight);
            Aim(leftForearmBone, leftHandBone, wrist, weight);
            RestSleepingWrist(weight);

            static void Aim(Transform joint, Transform tip, Vector3 target, float amount)
            {
                Quaternion swing = Quaternion.FromToRotation(tip.position - joint.position, target - joint.position);
                joint.rotation = Quaternion.Slerp(Quaternion.identity, swing, amount) * joint.rotation;
            }
        }

        private void RestSleepingWrist(float weight)
        {
            if (!hangoverHand) return;
            // Roll the radius and the watch with the hand. Rest on the little
            // finger edge, thumb up, with a slight bend towards the thigh.
            var palm = hangoverHand.GetAnatomicalFrame(true);
            Vector3 axis = (leftHandBone.position - leftForearmBone.position).normalized;
            Vector3 inward = Vector3.ProjectOnPlane(Vector3.right - .22f * Vector3.up, axis).normalized;
            Vector3 neutral = leftForearmBone.rotation * (restingWrist * palm.PalmNormalInHand);
            float roll = Vector3.SignedAngle(Vector3.ProjectOnPlane(neutral, axis), inward, axis);
            leftForearmBone.rotation = Quaternion.AngleAxis(roll * weight, axis) * leftForearmBone.rotation;
            Quaternion relaxed = palm.ResolveHandRotation(inward, axis + .07f * inward);
            leftHandBone.rotation = Quaternion.Slerp(leftHandBone.rotation, relaxed, weight);
        }

        private void ApplySleepBodyPresentation()
        {
            RestoreSleepBodyPresentation();
            if (!isActiveAndEnabled || ragdollPoseActive || !IsClipActive) return;
            slippers?.GuideFeet(ActiveClipName, activeClipNormalizedTime);
            bool slow = sleepBodyOwner is HomeBedInteraction;
            bool loop = ActiveClipName == "BedSleepLoop";
            bool exit = ActiveClipName == "BedExit";
            float tClip = activeClipNormalizedTime;
            float rub = slow && exit ? WakeGesture(tClip, .073f, .168f, .246f, .307f) : 0f;
            float inhale = loop ? WakeGesture(tClip, 0f, .32f, .43f, .79f) : 0f;
            if (loop && (slow || sleepBodyOwner == null))
                faceDeformation?.ApplyBreathing(.14f + .8f * inhale, 0f);
            const float restingCurl = .24f;
            float curl = ActiveClipName switch
            {
                "BedEnter" => restingCurl * Mathf.SmoothStep(0f, 1f, (tClip - .80f) / .20f),
                "BedSleepLoop" => restingCurl + .055f * WakeGesture(tClip, .18f, .46f, .51f, .83f)
                    + .22f * sleepNightmare + .29f * sleepStartle,
                "BedExit" => restingCurl * (1f - Mathf.SmoothStep(0, 1, tClip / .13f)) + .42f * rub,
                _ => 0f
            };
            if (curl > 0f && hangoverHand && hangoverHand.isActiveAndEnabled && hangoverHand.FreeForSurface(true))
            {
                hangoverHand.SurfaceCurl(true, curl);
                sleepCurlApplied = true;
            }
            if (!(slow && (loop || exit && tClip < .31f)) && !openingAftershock &&
                sleepNightmare + sleepRecovery + sleepStartle + sleepSeatedIdle <= .00001f) return;
            sleepChestBase = chestBone.localRotation;
            sleepNeckBase = neckBone.localRotation;
            sleepHeadBase = headBone.localRotation;
            sleepLeftUpperBase = LocalRotation(leftUpperArmBone);
            sleepLeftForearmBase = LocalRotation(leftForearmBone);
            sleepLeftHandBase = LocalRotation(leftHandBone);
            sleepRightUpperBase = LocalRotation(rightUpperArmBone);
            sleepRightForearmBase = LocalRotation(rightForearmBone);
            sleepRightHandBase = LocalRotation(rightHandBone);
            sleepBodyApplied = true;

            Vector3 leftTarget = leftHandBone != null ? leftHandBone.position : Vector3.zero;
            Vector3 rightTarget = rightHandBone != null ? rightHandBone.position : Vector3.zero;
            Quaternion leftRotation = leftHandBone != null ? leftHandBone.rotation : Quaternion.identity;
            Quaternion rightRotation = rightHandBone != null ? rightHandBone.rotation : Quaternion.identity;
            Vector3 leftHint = leftForearmBone != null ? leftForearmBone.position : Vector3.zero;
            Vector3 rightHint = rightForearmBone != null ? rightForearmBone.position : Vector3.zero;
            Transform frame = actorFacingTransform != null ? actorFacingTransform : transform;
            Vector3 right = headPitchProbeCaptured && neckBone.parent != null
                ? neckBone.parent.TransformDirection(headPitchProbeParentRight).normalized : frame.right;
            Vector3 forward = headPitchProbeCaptured && neckBone.parent != null
                ? neckBone.parent.TransformDirection(headPitchProbeParentForward).normalized : frame.forward;
            Vector3 up = Vector3.Cross(forward, right).normalized;

            float breath = Mathf.Sin(sleepBodySeconds * 4.2f);
            float shudder = Mathf.Sin(sleepBodySeconds * 18f);
            float idleChest = 0f, idlePitch = 0f, idleYaw = 0f, idleRoll = 0f;
            if (sleepSeatedIdle > .00001f)
            {
                // A small, slower seated breath over the exact held BedExit
                // landmark. The caller eases this envelope and owns its clock;
                // no local timer, lower-body pose or extra action is advanced.
                float cycle = sleepBodySeconds * 1.85f + .32f * Mathf.Sin(sleepBodySeconds * .81f);
                idleChest = sleepSeatedIdle * .85f * Mathf.Sin(cycle);
                idlePitch = sleepSeatedIdle * (1.5f + .7f * Mathf.Sin(cycle - .55f));
                idleYaw = sleepSeatedIdle * 1.3f * Mathf.Sin(sleepBodySeconds * .71f);
                idleRoll = sleepSeatedIdle * .1f * Mathf.Sin(sleepBodySeconds * .93f);
            }
            float chestPitch = sleepNightmare * (.8f + .45f * breath + .45f * shudder) +
                sleepRecovery * (3.5f + 1.1f * breath) + sleepStartle * 3.5f + idleChest;
            // Every term lifts/tucks the lying head rather than throwing its
            // occiput backwards into the pillow. Seated recovery bows forward.
            float pitch = sleepNightmare * (2.4f + .9f * shudder) + sleepStartle * 7f +
                sleepRecovery * (19f + .8f * Mathf.Sin(sleepBodySeconds * 4.2f - .7f)) + idlePitch;
            float yaw = sleepNightmare * (3f + Mathf.Sin(sleepBodySeconds * 12.5f)) -
                sleepStartle * 4f + sleepRecovery * 4f + idleYaw;
            float roll = sleepNightmare * .65f * Mathf.Sin(sleepBodySeconds * 15.3f) + idleRoll;
            // On the pillow: recoil, protect the ribs with the free hand, search
            // one side of the room then the other, finally let the arm fall back.
            // The pelvis, legs and opposite palm retain the sampled bed contacts.
            float guard = 0f;
            if (openingAftershock)
            {
                float t = sleepBodySeconds;
                float flinch = WakeGesture(t, 0f, .18f, .36f, .95f);
                guard = WakeGesture(t, .20f, 1.05f, 4.65f, 6.9f);
                float search = 24f * WakeGesture(t, .85f, 1.68f, 2.65f, 3.52f)
                    - 17f * WakeGesture(t, 3.05f, 3.85f, 4.95f, 6.25f);
                float secondBreath = WakeGesture(t, 3.9f, 4.85f, 5.1f, 6.7f);
                chestPitch += 7f * flinch + 2.5f * guard + 2f * secondBreath;
                pitch += 10f * flinch + 5f * guard;
                yaw += search;
                roll -= 4f * guard;
            }
            // Let a turn finish across the loop seam. Shoulders follow the cheek
            // with a delay, while the pelvis and the loaded right palm stay put.
            float shift = 0f;
            if (slow && (loop || exit))
            {
                float time = Mathf.Repeat(sleepBodySeconds, 23f);
                float settle = loop ? 1f : 1f - Mathf.SmoothStep(0f, 1f, tClip / .115f);
                float look = WakeGesture(time, 2.4f, 4.9f, 7.1f, 9.6f)
                    - .72f * WakeGesture(time, 13.1f, 15.6f, 17.2f, 20.9f);
                shift = (WakeGesture(time, 2.9f, 5.2f, 6.6f, 9.3f)
                    - .7f * WakeGesture(time, 13.6f, 15.8f, 16.9f, 20.5f)) * settle;
                yaw += 11f * look * settle;
                if (exit)
                {
                    shift += WakeGesture(tClip, .025f, .065f, .074f, .13f);
                    yaw += 8f * WakeGesture(tClip, .018f, .053f, .06f, .12f) - 5f * rub;
                    pitch += 4f * rub;
                }
                chestPitch += .8f * inhale + 1.5f * Mathf.Abs(shift);
                roll -= 3f * shift;
            }
            chestBone.rotation = Quaternion.AngleAxis(6f * shift, up) *
                Quaternion.AngleAxis(chestPitch, right) * chestBone.rotation;
            if (guard > 0f)
            {
                Vector3 ribs = Vector3.Lerp(chestBone.position, neckBone.position, .32f) +
                    forward * .16f - right * .07f;
                leftTarget = Vector3.Lerp(leftTarget, ribs, guard);
            }
            Quaternion neckTurn = Quaternion.AngleAxis(pitch * .55f, right) *
                Quaternion.AngleAxis(yaw * .5f, up) * Quaternion.AngleAxis(roll * .5f, forward);
            neckBone.rotation = neckTurn * neckBone.rotation;
            Quaternion headTurn = Quaternion.AngleAxis(pitch * .45f, right) *
                Quaternion.AngleAxis(yaw * .5f, up) * Quaternion.AngleAxis(roll * .5f, forward);
            headBone.rotation = headTurn * headBone.rotation;

            if (rub > 0f && hangoverHand)
            {
                if (!sleepingEye) sleepingEye = headBone.Find("face.eye.L");
                Vector3 normal = headBone.TransformDirection(headPitchProbeHeadForward);
                float sweep = Mathf.Sin(Mathf.InverseLerp(.168f, .246f, tClip) * 4f * Mathf.PI);
                Vector3 lid = sleepingEye.position + normal * .039f + right * (.013f * sweep - .009f)
                    - up * (.016f + .005f * sweep);
                var palm = hangoverHand.GetAnatomicalFrame(true);
                Quaternion touch = palm.ResolveHandRotation(-normal, up + .6f * right);
                float arc = 4f * rub * (1f - rub);
                leftTarget = Vector3.Lerp(leftTarget, palm.ResolveHandPosition(lid, touch), rub)
                    + (forward * .19f - right * .052f) * arc;
                leftRotation = Quaternion.Slerp(leftRotation, touch, rub);
                Vector3 elbow = leftUpperArmBone.position - right * .18f - up * .25f + forward * .29f;
                leftHint = Vector3.Lerp(leftHint, elbow, rub);
            }
            // Solve both wrists from their targets after moving the chest.
            LimbTwoBoneIk.Solve(leftUpperArmBone, leftForearmBone, leftHandBone,
                leftTarget, leftRotation, leftHint);
            // The breathing pass can change the elbow pole after the clip sample.
            if (loop && guard == 0f && leftForearmBone && leftHandBone) RestSleepingWrist(1f);
            LimbTwoBoneIk.Solve(rightUpperArmBone, rightForearmBone, rightHandBone,
                rightTarget, rightRotation, rightHint);
        }

        private static float WakeGesture(float time, float onset, float peak, float release, float end) =>
            Mathf.SmoothStep(0, 1, Mathf.InverseLerp(onset, peak, time)) *
            (1f - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(release, end, time)));

        private void RestoreSleepBodyPresentation()
        {
            slippers?.RestoreLegs();
            if (sleepCurlApplied)
            {
                if (hangoverHand && hangoverHand.isActiveAndEnabled) hangoverHand.SurfaceCurl(true, 0f);
                sleepCurlApplied = false;
            }
            if (sleepBodyApplied)
            {
                SetLocalRotation(chestBone, sleepChestBase);
                SetLocalRotation(neckBone, sleepNeckBase);
                SetLocalRotation(headBone, sleepHeadBase);
                SetLocalRotation(leftUpperArmBone, sleepLeftUpperBase);
                SetLocalRotation(leftForearmBone, sleepLeftForearmBase);
                SetLocalRotation(leftHandBone, sleepLeftHandBase);
                SetLocalRotation(rightUpperArmBone, sleepRightUpperBase);
                SetLocalRotation(rightForearmBone, sleepRightForearmBase);
                SetLocalRotation(rightHandBone, sleepRightHandBase);
                sleepBodyApplied = false;
            }
            // OnDisable already samples its neutral graph through this seam.
            if (!isActiveAndEnabled)
            {
                sleepBodyOwner = null;
                openingAftershock = false;
                sleepNightmare = sleepRecovery = sleepStartle = sleepSeatedIdle = sleepBodySeconds = 0f;
            }
        }

        private static Quaternion LocalRotation(Transform bone) => bone != null ? bone.localRotation : Quaternion.identity;
        private static void SetLocalRotation(Transform bone, Quaternion value) { if (bone != null) bone.localRotation = value; }
    }
}
