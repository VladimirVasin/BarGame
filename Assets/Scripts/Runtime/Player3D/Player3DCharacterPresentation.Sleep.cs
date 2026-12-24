using UnityEngine;

namespace BarPromenade
{
    public sealed partial class Player3DCharacterPresentation
    {
        private object sleepBodyOwner;
        private float sleepNightmare, sleepRecovery, sleepStartle, sleepSeatedIdle, sleepBodySeconds;
        private bool sleepBodyApplied, openingAftershock, sleepCurlApplied;
        private Quaternion sleepChestBase, sleepNeckBase, sleepHeadBase;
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

        private void ApplySleepBodyPresentation()
        {
            RestoreSleepBodyPresentation();
            if (!isActiveAndEnabled || ragdollPoseActive || !IsClipActive) return;
            // The free hand relaxes across both sleeping seams, including a
            // direct debug wake. Never curl a palm bearing the seated load.
            float tClip = activeClipNormalizedTime;
            float curl = ActiveClipName switch
            {
                "BedEnter" => .09f * Mathf.SmoothStep(0f, 1f, (tClip - .80f) / .20f),
                "BedSleepLoop" => .09f + .055f * WakeGesture(tClip, .18f, .46f, .51f, .83f)
                    + .22f * sleepNightmare + .29f * sleepStartle,
                "BedExit" => .09f * (1f - Mathf.SmoothStep(0f, 1f, tClip / .13f)),
                _ => 0f
            };
            if (curl > 0f && hangoverHand && hangoverHand.isActiveAndEnabled && hangoverHand.FreeForSurface(true))
            {
                hangoverHand.SurfaceCurl(true, curl);
                sleepCurlApplied = true;
            }
            if (sleepBodyOwner == null ||
                (!openingAftershock && sleepNightmare + sleepRecovery + sleepStartle + sleepSeatedIdle <= .00001f)) return;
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
            chestBone.rotation = Quaternion.AngleAxis(chestPitch, right) * chestBone.rotation;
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

            // Solve both wrists from their targets after moving the chest.
            LimbTwoBoneIk.Solve(leftUpperArmBone, leftForearmBone, leftHandBone,
                leftTarget, leftRotation, leftHint);
            LimbTwoBoneIk.Solve(rightUpperArmBone, rightForearmBone, rightHandBone,
                rightTarget, rightRotation, rightHint);
        }

        private static float WakeGesture(float time, float onset, float peak, float release, float end) =>
            Mathf.SmoothStep(0, 1, Mathf.InverseLerp(onset, peak, time)) *
            (1f - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(release, end, time)));

        private void RestoreSleepBodyPresentation()
        {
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
