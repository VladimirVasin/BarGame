using System.Collections.Generic;
using UnityEngine;

namespace BarPromenade
{
    public sealed partial class Player3DCharacterPresentation
    {
        // Recovery is composed after the clip, ground solve and attention.
        // A change of owner starts at the last visible pose AND velocity.
        private Transform[] recoveryBones;
        private RecoverySample[] visibleRecoveryPose;
        private RecoverySample[] previousRecoveryPose;
        private RecoverySample[] transitionRecoveryPose;
        private RecoverySample[] recoveryTargetPose;
        private RecoverySample[] handoffRecoveryPose;
        private bool recoveryTargetCaptured;
        private Vector3[] transitionLinearVelocity;
        private Vector3[] transitionAngularVelocity;
        private float visibleRecoveryDelta;
        private int visibleRecoverySamples;
        private float recoveryTransitionDuration;
        private float recoveryTransitionElapsed;
        private object recoveryClockOwner;
        private object recoverySampleClockOwner;
        private float recoverySampleClock;
        private Player3DRagdollController recoveryPhysics;
        private float recoveryPhysicsProgress;
        private readonly Vector3[] riseHandContacts = new Vector3[2];
        private readonly Vector3[] riseHandNormals = new Vector3[2];
        private readonly bool[] riseHandContactValid = new bool[2];
        private object contextualClockOwner;
        private int contextualClockFrame = -1;
        private float contextualClockDelta;

        private float PresentationDeltaTime => contextualClockOwner == null
            ? Time.deltaTime
            : contextualClockFrame == Time.frameCount ? contextualClockDelta : 0f;

        internal void AdvanceContextualPresentationClock(object owner, float seconds)
        {
            if (owner == null || (contextualClockOwner != null && !ReferenceEquals(contextualClockOwner, owner))) return;
            contextualClockOwner = owner;
            if (contextualClockFrame != Time.frameCount) contextualClockDelta = 0f;
            contextualClockFrame = Time.frameCount;
            contextualClockDelta += seconds;
        }

        internal void ReleaseContextualPresentationClock(object owner)
        {
            if (!ReferenceEquals(contextualClockOwner, owner)) return;
            contextualClockOwner = null;
            contextualClockFrame = -1;
            contextualClockDelta = 0f;
        }

        private struct RecoverySample
        {
            public Vector3 Position;
            public Quaternion Rotation;
            public Vector3 WorldPosition;
            public Quaternion WorldRotation;

            public static RecoverySample Read(Transform bone) => new RecoverySample
            {
                Position = bone.localPosition,
                Rotation = bone.localRotation,
                WorldPosition = bone.position,
                WorldRotation = bone.rotation
            };
        }

        private void EnsureRecoveryBones()
        {
            if (recoveryBones != null || registry == null) return;
            var unique = new HashSet<Transform>();
            foreach (Player3DMeshBinding binding in registry.MeshBindings)
            {
                Transform bone = binding != null ? binding.Bone : null;
                while (bone != null && bone != registry.ModelRoot)
                {
                    unique.Add(bone);
                    bone = bone.parent;
                }
            }
            var ordered = new List<Transform>(unique);
            ordered.Sort((a, b) => RecoveryDepth(a).CompareTo(RecoveryDepth(b)));
            recoveryBones = ordered.ToArray();
            visibleRecoveryPose = new RecoverySample[recoveryBones.Length];
            previousRecoveryPose = new RecoverySample[recoveryBones.Length];
            transitionRecoveryPose = new RecoverySample[recoveryBones.Length];
            recoveryTargetPose = new RecoverySample[recoveryBones.Length];
            transitionLinearVelocity = new Vector3[recoveryBones.Length];
            transitionAngularVelocity = new Vector3[recoveryBones.Length];
        }

        private static int RecoveryDepth(Transform bone)
        {
            int depth = 0;
            while (bone != null) { depth++; bone = bone.parent; }
            return depth;
        }

        /// <summary>
        /// Detach the contextual graph without presenting an intermediate
        /// neutral pose. Preserve world-space bones while restoring the model
        /// origin, so the next owner captures the ordinary spatial baseline.
        /// </summary>
        internal void EndClipForHandoff(bool fromSeat = false)
        {
            EnsureRecoveryBones();
            if (recoveryBones != null)
            {
                if (handoffRecoveryPose == null) handoffRecoveryPose = new RecoverySample[recoveryBones.Length];
                for (int i = 0; i < recoveryBones.Length; i++)
                    handoffRecoveryPose[i] = RecoverySample.Read(recoveryBones[i]);
            }
            EndClip();
            interactionHandoffLocked = false;
            releaseInteractionHandoffAfterLateUpdate = false;
            if (recoveryBones == null) return;
            // The cache is ordered parent first, so restoring a child cannot
            // be undone by a later parent restoration.
            for (int i = 0; i < recoveryBones.Length; i++)
            {
                RecoverySample sample = handoffRecoveryPose[i];
                // A seat moves ModelRoot away from the grounded capsule.
                // Put that displacement on the dynamic pelvis, never on an
                // unanimated armature parent that could retain it after rising.
                if (!fromSeat || recoveryBones[i].IsChildOf(pelvisBone))
                    recoveryBones[i].SetPositionAndRotation(sample.WorldPosition, sample.WorldRotation);
                visibleRecoveryPose[i] = RecoverySample.Read(recoveryBones[i]);
            }
            visibleRecoverySamples = 1;
            visibleRecoveryDelta = 0f;
            recoverySampleClockOwner = null;
            recoverySampleClock = 0f;
        }

        // Equipment IK runs after the ordinary recovery sample. Refine the
        // visible pose during a lunge without advancing its velocity clock twice.
        internal void RefreshFallContacts()
        {
            if (!FightingFall || visibleRecoverySamples == 0 || PresentationDeltaTime <= 0f) return;
            for (int i = 0; i < recoveryBones.Length; i++)
                visibleRecoveryPose[i] = RecoverySample.Read(recoveryBones[i]);
        }

        private void RememberRecoveryPose(float deltaTime)
        {
            if (recoverySampleClockOwner != null && OwnsClip(recoverySampleClockOwner)) return;
            EnsureRecoveryBones();
            if (recoveryBones == null || deltaTime <= 0f) return;
            for (int i = 0; i < recoveryBones.Length; i++)
            {
                previousRecoveryPose[i] = visibleRecoveryPose[i];
                visibleRecoveryPose[i] = RecoverySample.Read(recoveryBones[i]);
            }
            visibleRecoveryDelta = deltaTime;
            visibleRecoverySamples = Mathf.Min(2, visibleRecoverySamples + 1);
        }

        internal void RememberOwnedRecoveryPose(object owner, float clock)
        {
            if (!OwnsClip(owner)) return;
            EnsureRecoveryBones();
            if (recoveryBones == null) return;
            bool sameOwner = ReferenceEquals(recoverySampleClockOwner, owner);
            bool advanced = sameOwner && clock > recoverySampleClock + .000001f;
            if (!sameOwner) visibleRecoverySamples = 0;
            for (int i = 0; i < recoveryBones.Length; i++)
            {
                if (advanced) previousRecoveryPose[i] = visibleRecoveryPose[i];
                visibleRecoveryPose[i] = RecoverySample.Read(recoveryBones[i]);
            }
            if (advanced)
            {
                visibleRecoveryDelta = clock - recoverySampleClock;
                visibleRecoverySamples = Mathf.Min(2, visibleRecoverySamples + 1);
            }
            else if (!sameOwner) visibleRecoverySamples = 1;
            recoverySampleClockOwner = owner;
            recoverySampleClock = clock;
        }

        internal void ClearOwnedRecoveryPoseClock(object owner, bool preservePresentedPose = false)
        {
            if (!ReferenceEquals(recoverySampleClockOwner, owner)) return;
            recoverySampleClockOwner = null;
            recoverySampleClock = 0f;
            if (!preservePresentedPose) visibleRecoverySamples = 0;
        }

        internal static Vector3 RecoveryAngularVelocity(Quaternion from, Quaternion to, float dt)
        {
            Quaternion delta = to * Quaternion.Inverse(from);
            if (delta.w < 0f) delta = new Quaternion(-delta.x, -delta.y, -delta.z, -delta.w);
            Vector3 vector = new Vector3(delta.x, delta.y, delta.z);
            float sine = vector.magnitude;
            // At duel substeps a small rotation can have w rounded to exactly
            // one. Its vector still carries the velocity that acos would lose.
            return dt > 0f && sine > .0000001f && IsFinite(vector)
                ? vector * (2f * Mathf.Atan2(sine, delta.w) / (sine * dt)) : Vector3.zero;
        }

        internal static Quaternion BlendRecoveryRotation(Quaternion source, Quaternion target,
            Vector3 angularVelocity, float elapsed, float blend)
        {
            Quaternion rotation = Quaternion.Slerp(source, target, blend);
            // Decay the retained velocity alongside the source contribution.
            // Slerping an extrapolated source can cross 180 degrees relative to
            // the target and reverse the chosen interpolation arc mid-return.
            return angularVelocity.sqrMagnitude > .000001f
                ? Quaternion.AngleAxis(angularVelocity.magnitude * elapsed * (1f - blend) * Mathf.Rad2Deg,
                    angularVelocity.normalized) * rotation : rotation;
        }

        internal bool RestorePresentedBalancePose()
        {
            if (visibleRecoverySamples == 0 || visibleRecoveryDelta <= 0f || visibleRecoveryDelta > 0.1f)
                return false;
            // The motor can already have moved this frame. Restoring local
            // bone frames retains that travel and the last visible swing.
            for (int i = 0; i < recoveryBones.Length; i++)
                recoveryBones[i].SetLocalPositionAndRotation(visibleRecoveryPose[i].Position, visibleRecoveryPose[i].Rotation);
            return true;
        }

        internal bool TryGetPresentedBoneVelocity(Transform bone, out Vector3 linear, out Vector3 angular)
        {
            linear = angular = Vector3.zero;
            if (recoveryBones == null || visibleRecoverySamples < 2 ||
                visibleRecoveryDelta <= 0f || visibleRecoveryDelta > 0.1f) return false;
            for (int i = 0; i < recoveryBones.Length; i++)
            {
                if (recoveryBones[i] != bone) continue;
                linear = (visibleRecoveryPose[i].WorldPosition - previousRecoveryPose[i].WorldPosition) /
                         visibleRecoveryDelta;
                angular = RecoveryAngularVelocity(previousRecoveryPose[i].WorldRotation,
                    visibleRecoveryPose[i].WorldRotation, visibleRecoveryDelta);
                return IsFinite(linear) && IsFinite(angular);
            }
            return false;
        }

        internal bool TryGetPresentedBonePose(Transform bone, out Pose pose)
        {
            pose = default;
            if (recoveryBones == null || visibleRecoverySamples == 0) return false;
            for (int i = 0; i < recoveryBones.Length; i++)
            {
                if (recoveryBones[i] != bone) continue;
                pose = new Pose(visibleRecoveryPose[i].WorldPosition, visibleRecoveryPose[i].WorldRotation);
                return true;
            }
            return false;
        }

        internal void BeginRecoveryPoseTransition(float duration = 0.32f)
        {
            recoveryClockOwner = null;
            EnsureRecoveryBones();
            if (recoveryBones == null || visibleRecoverySamples == 0) return;
            recoveryTransitionDuration = Mathf.Max(0.08f, duration);
            recoveryTransitionElapsed = 0f;
            for (int i = 0; i < recoveryBones.Length; i++)
            {
                transitionRecoveryPose[i] = visibleRecoveryPose[i];
                bool moving = visibleRecoverySamples >= 2 && visibleRecoveryDelta > 0f;
                transitionLinearVelocity[i] = moving
                    ? (visibleRecoveryPose[i].Position - previousRecoveryPose[i].Position) / visibleRecoveryDelta
                    : Vector3.zero;
                transitionAngularVelocity[i] = moving
                    ? Vector3.ClampMagnitude(RecoveryAngularVelocity(previousRecoveryPose[i].Rotation,
                        visibleRecoveryPose[i].Rotation, visibleRecoveryDelta), 8f)
                    : Vector3.zero;
            }
        }

        /// <summary>A combat transition uses the same clock for contacts and final presentation.</summary>
        internal void SetOwnedRecoveryPoseClock(object owner, float elapsed)
        {
            if (!OwnsClip(owner) || recoveryTransitionDuration <= 0f) return;
            recoveryClockOwner = owner;
            recoveryTransitionElapsed = Mathf.Clamp(elapsed, 0f, recoveryTransitionDuration);
        }

        internal void SetRecoveryPhysicsBlend(Player3DRagdollController physics, float progress)
        {
            recoveryPhysics = physics;
            recoveryPhysicsProgress = Mathf.Clamp01(progress);
        }

        private bool hasLandingFeet;
        private Vector3 landingLeftAnkle, landingRightAnkle;

        internal Vector3? CaptureLandingFeet()
        {
            hasLandingFeet = leftFootBone != null && rightFootBone != null;
            if (!hasLandingFeet) return null;
            landingLeftAnkle = leftFootBone.position;
            landingRightAnkle = rightFootBone.position;
            return (landingLeftAnkle + landingRightAnkle) * .5f;
        }

        private void ApplyLandingFeet()
        {
            if (!hasLandingFeet || !risePose.Active) return;
            bool seated = risePose.Route == PlayerRiseRoute.Seated;
            float p = risePose.StageProgress;
            float weight;
            float gather;
            switch (risePose.Stage)
            {
                case PlayerRiseStage.Stirring:
                    weight = Mathf.SmoothStep(0f, 1f, p * 2f);
                    gather = seated ? 0f : p * .5f;
                    break;
                case PlayerRiseStage.PushingUp:
                    gather = .5f + .5f * p;
                    weight = 1f - Mathf.SmoothStep(0f, 1f, p);
                    break;
                case PlayerRiseStage.SittingUp:
                    weight = 1f;
                    gather = p;
                    break;
                case PlayerRiseStage.Seated:
                    weight = gather = 1f;
                    break;
                case PlayerRiseStage.Kneeling when seated:
                case PlayerRiseStage.SeatedToCrawl:
                    gather = 1f;
                    weight = 1f - Mathf.SmoothStep(0f, 1f, p * 3f);
                    break;
                default:
                    return;
            }
            if (weight <= .0001f) return;
            PlaceLandingFoot(FootSide.Left, leftFootBone, landingLeftAnkle, gather, weight, seated);
            PlaceLandingFoot(FootSide.Right, rightFootBone, landingRightAnkle, gather, weight, seated);
        }

        private void PlaceLandingFoot(FootSide side, Transform foot, Vector3 landing,
            float gather, float weight, bool seated)
        {
            // The first leg draws in before the other releases its landing spot.
            float start = side == risePose.KneeSide ? 0f :
                .18f + .08f * (corruptionAppearance != null ? corruptionAppearance.Severity : 0f);
            float t = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(start, 1f, gather));
            Vector3 target = Vector3.Lerp(landing, foot.position, t);
            // The gathering heel clears the ground. The trailing foot stays
            // planted until the body transfers its load, including after a hitch.
            if (!seated && side == risePose.KneeSide)
                target.y += .046f * Mathf.Sin(t * Mathf.PI);
            float floor = ProbeRiseFloor(target, out _);
            // The trailing toe bears weight until the knees have come under
            // the body. The leading boot may lift as its knee folds.
            layer.SolveLandingFoot(side, target, floor, weight, seated || side != risePose.KneeSide);
        }

        private void CompleteRecoveryPresentation(float deltaTime)
        {
            if (ragdollPoseActive) return;
            if (recoveryPhysics != null && recoveryPhysics.IsRecovering)
            {
                // Blend the COMPLETE target, including its IK, once. The
                // hands cannot get ahead of a still-frozen chest.
                recoveryPhysics.ApplyRecoveryBlend(recoveryPhysicsProgress);
            }
            ApplyLandingFeet();
            if (recoveryTransitionDuration <= 0f || recoveryBones == null) return;
            float elapsed = Mathf.Min(recoveryTransitionDuration, recoveryTransitionElapsed +
                (recoveryClockOwner != null ? 0f : Mathf.Max(0f, deltaTime)));
            float t = Mathf.Clamp01(elapsed / recoveryTransitionDuration);
            float blend = t * t * t * (t * (t * 6f - 15f) + 10f);
            for (int i = 0; i < recoveryBones.Length; i++)
            {
                Transform bone = recoveryBones[i];
                if (recoveryClockOwner != null) recoveryTargetPose[i] = RecoverySample.Read(bone);
                RecoverySample source = transitionRecoveryPose[i];
                bone.localPosition = Vector3.Lerp(source.Position +
                    transitionLinearVelocity[i] * elapsed, bone.localPosition, blend);
                bone.localRotation = BlendRecoveryRotation(source.Rotation, bone.localRotation,
                    transitionAngularVelocity[i], elapsed, blend);
            }
            recoveryTargetCaptured = recoveryClockOwner != null;
        }

        private void RestoreRecoveryPoseTransition()
        {
            if (!recoveryTargetCaptured) return;
            for (int i = 0; i < recoveryBones.Length; i++)
            {
                if (recoveryBones[i] == null) continue;
                recoveryBones[i].SetLocalPositionAndRotation(recoveryTargetPose[i].Position, recoveryTargetPose[i].Rotation);
            }
            recoveryTargetCaptured = false;
        }

        private void AdvanceRecoveryPresentationClock(float deltaTime)
        {
            if (recoveryClockOwner != null) return;
            if (recoveryTransitionDuration <= 0f || deltaTime <= 0f) return;
            if (recoveryTransitionElapsed >= recoveryTransitionDuration)
            {
                recoveryTransitionDuration = 0f;
                return;
            }
            recoveryTransitionElapsed = Mathf.Min(recoveryTransitionDuration,
                recoveryTransitionElapsed + deltaTime);
        }

        private void ClearRecoveryPresentation()
        {
            RestoreRecoveryPoseTransition();
            recoveryClockOwner = null;
            recoveryPhysics = null;
            hasLandingFeet = false;
            recoverySampleClockOwner = null;
            recoveryTransitionDuration = 0f;
            visibleRecoverySamples = 0;
            ResetRiseHandContacts();
        }

        internal void CancelRecoveryPoseTransition()
        {
            RestoreRecoveryPoseTransition();
            recoveryClockOwner = null;
            recoveryTransitionDuration = 0f;
            recoveryPhysics = null;
            ResetRiseHandContacts();
        }

        private void ResetRiseHandContacts()
        {
            riseHandContactValid[0] = riseHandContactValid[1] = false;
        }

        /// <summary>The same final composition as LateUpdate, with an explicit test clock.</summary>
        internal void DebugAdvanceRecoveryPresentation(float deltaTime)
        {
            if (!ragdollPoseActive)
            {
                if (!IsClipActive)
                {
                    ApplyLocomotionWeights(immediate: false);
                    EvaluateGraph(deltaTime);
                }
                ApplyLatePose(deltaTime);
                ApplyFacialPose();
                ApplyAttentionPose(deltaTime);
                ApplyCombatBodyMotion();
                ApplyCombatDamagePose();
                ApplyCombatFootwork();
                ApplyTorsoLookPose();
                ApplyCombatFirearm();
                CompleteRecoveryPresentation(deltaTime);
                ApplyCombatSupportGrip();
                CompleteCombatFirearmPresentation();
            }
            RememberRecoveryPose(deltaTime);
            AdvanceRecoveryPresentationClock(deltaTime);
        }
    }
}
