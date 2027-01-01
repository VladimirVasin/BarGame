using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using UnityEngine.Rendering;

namespace BarPromenade
{
    public enum Player3DLocomotionState
    {
        Idle = 0,
        Walk = 1,
        WalkBack = 2,
        TurnLeft = 3,
        TurnRight = 4,
        Run = 5,
        StrafeLeft = 6,
        StrafeRight = 7,
        SnowWalk = 8,
        SnowWalkBackward = 9
    }

    /// <summary>
    /// Continuous world presentation for the modular player model. The
    /// CharacterController owns movement and facing; a manual PlayableGraph
    /// owns bone-only, in-place animation and deterministic clip sampling.
    /// </summary>
    [DefaultExecutionOrder(10)]
    [DisallowMultipleComponent]
    public sealed partial class Player3DCharacterPresentation :
        MonoBehaviour,
        IPlayerPresentation,
        IPlayerClipPresentation,
        IPlayerNauseaPresentation,
        IPlayerVomitPresentation,
        IPlayerBalancePresentation,
        IPlayerRisePresentation
    {
        public const float FullWalkSpeed = 2.6f;
        public const float FullRunSpeed = 4.2f;
        public const float FullWalkBackSpeed = 1.4f;

        // The Silent Hill head: how fast attention takes and releases
        // the head, how the turn is shared down the neck, and the sign
        // conventions of the imported bone axes.
        public const float AttentionBlendInSeconds = 0.22f;
        public const float AttentionBlendOutSeconds = 0.38f;
        public const float AttentionTurnSmoothTime = 0.16f;
        public const float AttentionHeadShare = 0.62f;
        public const float AttentionNeckShare = 0.38f;
        // In-game check: a positive local-X turn on the imported neck
        // and head bones pitches the face UP, so a look-down needs the
        // positive sign — the mirror of the wheel-roll lesson.
        public const float AttentionYawSign = 1f;
        public const float AttentionPitchSign = 1f;

        private const float LocomotionBlendInTime = 0.14f;
        private const float LocomotionBlendOutTime = 0.20f;
        private const float MotionThreshold = 0.05f;
        private const float StatusBlendSpeed = 4.5f;
        private const float BodyRadius = 0.32f;

        // How far maximum intoxication lowers the pelvis onto the
        // IK-held boots: the "heavy knees" of the old symmetric bend.
        private const float IntoxicationCrouchMetres = 0.03f;

        // The drunk holds his arms out for balance, tightrope fashion:
        // abduction (degrees out from the hanging arm) grows with the
        // SQUARE of the status level so a light buzz barely shows and
        // blind drunk is unmistakable, the balance model's reaction
        // raises them further at full instability, part of every degree
        // of spread is a raise to the front so the hands sit ahead of the
        // hips rather than in a stiff T, the arm on the side he is
        // falling AWAY from rises by this much per degree of lean, and
        // the ambient stagger hunts the hands forward and back against
        // each other. Neither arm goes above the shoulder line. The chest
        // counters part of the pelvis roll so the head stays nearer level
        // than the hips.
        private const float IntoxicationArmSpreadDegrees = 40f;
        private const float BalanceArmReactionDegrees = 45f;
        private const float ArmForwardRaiseFraction = 0.3f;
        private const float BalanceArmLeanCoupling = 0.8f;
        private const float IntoxicationArmHuntDegrees = 6f;
        private const float MaximumArmOutwardDegrees = 85f;
        private const float BalanceChestCounterRoll = -0.35f;

        // The arm on the side he leans toward drops, but never closes:
        // it keeps at least this much of the spread, so the tightrope is
        // still a tightrope when the torso whips and the lean is deep.
        private const float MinimumArmSpreadFraction = 0.5f;

        // Inertia of the balance pose. Every channel the model writes is
        // chased through a mass-spring-damper before it reaches a bone:
        // the arms fly out late and overshoot (the windmill of a man who
        // has just been thrown off balance), the lean follows the centre
        // of mass with a little lag rather than snapping to it, and a
        // crouch settles. Each filter is exactly inert at zero, so the
        // sober pose stays bit-for-bit still and a zero-delta re-apply
        // changes nothing.
        private const float ArmFilterOmega = 9f;
        private const float ArmFilterZeta = 0.45f;
        private const float LeanFilterOmega = 14f;
        private const float LeanFilterZeta = 0.8f;
        private const float CrouchFilterOmega = 10f;
        private const float CrouchFilterZeta = 1f;

        // The torso's hip-strategy whip lands on the chest through its
        // own spring, and the arms go with it: both come up as the torso
        // pitches either way (the flail of a man throwing his arms out),
        // and the arm on the side the torso rolls toward rises higher.
        private const float TorsoFilterOmega = 12f;
        private const float TorsoFilterZeta = 0.6f;
        private const float TorsoArmForwardCoupling = 0.6f;
        private const float TorsoArmLeanCoupling = 0.4f;

        // The rise's ground contacts: where the palms and the lead boot
        // meet the floor is probed, from this far above the point and
        // this far down, and a palm rests a hair above what it finds; a
        // hand on the knee sits this far above the shin joint.
        private const float RiseProbeHeight = 0.6f;
        private const float RiseProbeDistance = 1.6f;
        private const float RisePalmClearance = 0.02f;
        private const float RiseKneeHandLift = 0.05f;
        private static readonly RaycastHit[] RiseHits = new RaycastHit[16];

        // Turn-in-place engages only while the feet are effectively
        // stationary and the player is clearly holding a yaw input.
        private const float TurnInPlaceSpeedThreshold = 0.25f;
        private const float TurnInPlaceInputThreshold = 0.2f;

        // The authored Run loop is 18 frames at 24 fps.
        private const float FullRunCycleSeconds = 0.75f;

        // Locomotion mixer layout: input 0 is Idle, the gaits follow.
        private const int GaitCount = 9;
        private const int WalkGait = 0;
        private const int WalkBackGait = 1;
        private const int RunGait = 2;
        private const int TurnLeftGait = 3;
        private const int TurnRightGait = 4;

        private enum ClipOwner
        {
            None = 0,
            External,
            Fall
        }

        private readonly PlayerFacialAnimationState facialState =
            new PlayerFacialAnimationState();
        private readonly Player3DFaceAtlasPresenter faceAtlasPresenter =
            new Player3DFaceAtlasPresenter();
        private Player3DFaceDeformation faceDeformation;

        private Player3DAssetRegistry registry;
        private PlayerWardrobe pocketWardrobe;
        private PlayerBootDeformation bootDeformation;
        private PlayerCorruptionAppearance corruptionAppearance;
        public PlayerCorruptionAppearance CorruptionAppearance => corruptionAppearance;
        private Transform actorFacingTransform;
        private PlayableGraph graph;
        private AnimationMixerPlayable locomotionMixer;
        private AnimationLayerMixerPlayable layerMixer;
        private AnimationClipPlayable idlePlayable;
        private AnimationClipPlayable walkPlayable;
        private AnimationClipPlayable walkBackPlayable;
        private AnimationClipPlayable runPlayable;
        private AnimationClipPlayable turnLeftPlayable;
        private AnimationClipPlayable turnRightPlayable;
        private AnimationClipPlayable activeClipPlayable;
        private Player3DAnimationBinding idleBinding;
        private Player3DAnimationBinding walkBinding;
        private Player3DAnimationBinding walkBackBinding;
        private Player3DAnimationBinding runBinding;
        private Player3DAnimationBinding turnLeftBinding;
        private Player3DAnimationBinding turnRightBinding;
        private Player3DAnimationBinding activeClipBinding;
        private ClipOwner activeClipOwner;
        private float activeClipNormalizedTime;
        private Vector3 clipModelLocalPosition;
        private Quaternion clipModelLocalRotation;
        private Vector3 clipModelLocalScale;
        private bool clipSpatialStateCaptured;
        private readonly float[] targetGaitWeights = new float[GaitCount];
        private readonly float[] gaitWeights = new float[GaitCount];
        private readonly float[] gaitWeightVelocities = new float[GaitCount];
        private float locomotionBlend;
        private float runBlend;
        private float forwardGaitCyclesPerSecond;
        private float planarSpeed;
        private bool hasAuthoredRunClip;
        private float intoxicationTarget;
        private float intoxicationAmount;
        private float balanceLeanTarget;
        private float balanceLean;
        private float fallAmount;
        private float fallDirection = 1f;
        internal Vector3 RoadBrace { get; set; }
        private Vector3 fallAxisWorld = Vector3.right;
        private bool hasFallAxis;
        private float footPlantAmount = 1f;
        private float footPlantLeft = 1f;
        private float footPlantRight = 1f;
        private bool forwardGaitDominant;
        private float forwardGaitCycle;
        private float statusSwayPhase;
        private SecondOrderFilter leftArmOutwardFilter =
            new SecondOrderFilter(ArmFilterOmega, ArmFilterZeta);
        private SecondOrderFilter leftArmForwardFilter =
            new SecondOrderFilter(ArmFilterOmega, ArmFilterZeta);
        private SecondOrderFilter rightArmOutwardFilter =
            new SecondOrderFilter(ArmFilterOmega, ArmFilterZeta);
        private SecondOrderFilter rightArmForwardFilter =
            new SecondOrderFilter(ArmFilterOmega, ArmFilterZeta);
        private SecondOrderFilter leanRollFilter =
            new SecondOrderFilter(LeanFilterOmega, LeanFilterZeta);
        private SecondOrderFilter leanPitchFilter =
            new SecondOrderFilter(LeanFilterOmega, LeanFilterZeta);
        private SecondOrderFilter crouchFilter =
            new SecondOrderFilter(CrouchFilterOmega, CrouchFilterZeta);
        private SecondOrderFilter torsoRollFilter =
            new SecondOrderFilter(TorsoFilterOmega, TorsoFilterZeta);
        private SecondOrderFilter torsoPitchFilter =
            new SecondOrderFilter(TorsoFilterOmega, TorsoFilterZeta);
        private PlayerBalancePose balancePose = PlayerBalancePose.Neutral;
        private PlayerRisePose risePose = PlayerRisePose.None;
        private PlayerNauseaPose nauseaPose = PlayerNauseaPose.None;
        private PlayerVomitPose vomitPose = PlayerVomitPose.None;
        private bool mouthSoiled;
        private object contextualFaceOwner;
        private PlayerFacialExpression contextualFaceExpression;
        private float? contextualToothExposure;
        private bool ragdollPoseActive;
        private bool interactionHandoffLocked;
        private bool releaseInteractionHandoffAfterLateUpdate;
        private FacialBoneRest leftEye;
        private FacialBoneRest rightEye;
        private FacialBoneRest leftBrow;
        private FacialBoneRest rightBrow;
        private FacialBoneRest mouth;
        private Transform pelvisBone;
        private Transform chestBone;
        private Transform leftUpperArmBone;
        private Transform rightUpperArmBone;
        private Transform leftThighBone;
        private Transform rightThighBone;
        private Transform leftForearmBone;
        private Transform rightForearmBone;
        private Transform leftHandBone;
        private Transform rightHandBone;
        private Transform leftShinBone;
        private Transform rightShinBone;
        private Transform leftFootBone;
        private Transform rightFootBone;
        private CombatCorpseStepPose corpseStepPose;
        internal CombatCorpseStepPose CorpseStepPose => corpseStepPose;
        private Transform headBone;
        private Transform neckBone;
        private Vector3? attentionFocus;
        private float attentionWeight;
        private float attentionYaw;
        private float attentionPitch;
        private float attentionYawVelocity;
        private float attentionPitchVelocity;
        private Quaternion attentionHeadBase;
        private Quaternion attentionNeckBase;
        private bool attentionBaseCaptured;

        // The head-pitch probe's frame: the actor's forward and right as
        // the neck's parent and the head carried them in the imported
        // rest pose. Measuring between these instead of the bones' own
        // axes makes the rest pose read zero whatever way the rig's bone
        // axes point (the import lesson: a bone's local X is NOT the
        // anatomical right).
        private Vector3 headPitchProbeParentForward;
        private Vector3 headPitchProbeParentRight;
        private Vector3 headPitchProbeHeadForward;
        private bool headPitchProbeCaptured;
        private readonly Player3DProceduralLocomotionLayer layer =
            new Player3DProceduralLocomotionLayer();
        private PlayerFacialExpression visibleFacialExpression;

        public Player3DAssetRegistry Registry => registry;
        private readonly List<Renderer> accessoryRenderers = new List<Renderer>();
        private readonly List<Renderer> allRenderers = new List<Renderer>();
        public IReadOnlyList<Renderer> Renderers =>
            accessoryRenderers.Count > 0 ? allRenderers : registry != null
                ? registry.Renderers
                : Array.Empty<Renderer>();

        public void RegisterAccessoryRenderers(IReadOnlyList<Renderer> additions)
        {
            for (int index = 0; index < additions.Count; index++)
                if (additions[index] != null && !accessoryRenderers.Contains(additions[index]))
                {
                    additions[index].renderingLayerMask |= Rendering.HangoverLightHistory.HeroRenderingLayer;
                    accessoryRenderers.Add(additions[index]);
                }
            allRenderers.Clear();
            if (registry != null) allRenderers.AddRange(registry.Renderers);
            allRenderers.AddRange(accessoryRenderers);
        }

        public void UnregisterAccessoryRenderers(IReadOnlyList<Renderer> removals)
        {
            for (int index = 0; index < removals.Count; index++)
                if (accessoryRenderers.Remove(removals[index]) && removals[index] != null)
                    removals[index].renderingLayerMask &= ~Rendering.HangoverLightHistory.HeroRenderingLayer;
            allRenderers.Clear();
            if (registry != null) allRenderers.AddRange(registry.Renderers);
            allRenderers.AddRange(accessoryRenderers);
        }
        public Transform VisualRoot =>
            registry != null && registry.ModelRoot != null
                ? registry.ModelRoot
                : transform;
        public PlayerPresentationMetrics Metrics =>
            new PlayerPresentationMetrics(
                registry != null
                    ? registry.Metrics.CanonicalHeight
                    : 1.75f,
                BodyRadius,
                actorFacingTransform != null
                    ? actorFacingTransform
                    : transform,
                GetAnchorPosition(
                    registry != null
                        ? registry.Anchors.LeftFoot
                        : null),
                GetAnchorPosition(
                    registry != null
                        ? registry.Anchors.RightFoot
                        : null),
                footPlantAmount,
                fallAmount,
                fallDirection,
                hasFallAxis ? fallAxisWorld : (Vector3?)null);
        public bool InteractionHandoffLocked =>
            interactionHandoffLocked;
        public Player3DLocomotionState CurrentLocomotionState { get; private set; }
        public float LocomotionBlend => locomotionBlend;
        public float RunBlend => runBlend;
        public float ForwardGaitCyclesPerSecond =>
            forwardGaitCyclesPerSecond;
        public bool HasAuthoredRunClip => hasAuthoredRunClip;
        public float PlanarSpeed => planarSpeed;
        public float IntoxicationAmount => intoxicationAmount;
        public float BalanceLean => balanceLean;
        public float FallAmount => fallAmount;
        public float FallDirection => fallDirection;
        public bool RagdollPoseActive => ragdollPoseActive;

        /// <summary>Per-foot plant weights the late leg layer works from.</summary>
        public float LeftFootPlant => footPlantLeft;
        public float RightFootPlant => footPlantRight;

        /// <summary>The Walk clip's normalized time (<c>0..1</c>) while a forward gait leads; zero otherwise.</summary>
        public float ForwardGaitCycle => forwardGaitCycle;

        /// <summary>Whether Walk or Run leads the locomotion blend this frame.</summary>
        public bool ForwardGaitDominant => forwardGaitDominant;

        /// <summary>What the ground probe under each boot found this frame.</summary>
        public FootGroundSample LeftFootGround =>
            layer.GetSample(FootSide.Left);
        public FootGroundSample RightFootGround =>
            layer.GetSample(FootSide.Right);

        /// <summary>How far the leg solve has faded in (<c>0..1</c>).</summary>
        public float FootIkBlend => layer.IkBlend;

        /// <summary>The pelvis offset the leg layer applied this frame.</summary>
        internal BlackoutWakePoppy WakePoppy { get; set; }
        internal BlackoutBodyPose BlackoutPose { get; set; }
        private NpcHandPose hangoverHand;
        private bool idleGripCaptured;
        internal HangoverState StreetHangover { get; set; }
        internal bool CanHoldTemple => !IsClipActive && EquipmentPosePhysicsAllowed &&
            !interactionHandoffLocked && !HasCarryPose && combatGripOwner == null &&
            !balancePose.SurfaceHand(false).Active && balancePose.BraceWeight <= 0f &&
            balancePose.Phase != BalancePhase.Toppling && !nauseaPose.Active && !vomitPose.Active &&
            (equipmentPoseOwner == null || equipmentRightArmOnly);
        internal float HangoverGlare { get; set; }
        internal float HangoverGlareSide { get; set; }
        internal float WatchGlare { get; set; }
        internal float WatchGlareSide { get; set; }
        public float PelvisDrop => layer.LastPelvisDrop;

        /// <summary>Test seam: the late procedural layer itself, for diagnostics that read its per-foot state.</summary>
        internal Player3DProceduralLocomotionLayer Layer => layer;
        public PlayerFacialExpression CurrentFacialExpression =>
            visibleFacialExpression;
        public bool UsesFacialAtlas => faceAtlasPresenter.IsConfigured;
        public string ActiveClipName =>
            activeClipBinding != null
                ? activeClipBinding.ClipName
                : string.Empty;
        public bool IsClipActive => activeClipBinding != null;
        // Only the carried drink opts into ordinary balance under a scoped torso clip.
        // Seats, combat, medicine and positioned interactions keep their existing ownership.
        internal bool MobileDrink => scopedClipLocomotion &&
            scopedClipOwner is PlayerVodkaBottleController drink && drink.BalancesWhileDrinking;
        internal bool FightingFall => balancePose.Phase == BalancePhase.Toppling;
        internal float HandWithdrawal { get; private set; }

        public void Initialize(
            Transform facingTransform,
            Player3DAssetRegistry assetRegistry)
        {
            if (assetRegistry == null)
            {
                throw new ArgumentNullException(nameof(assetRegistry));
            }

            DestroyGraph();
            ClearSpeechFace();
            ClearContextualFacialExpression();
            registry = assetRegistry;
            pocketWardrobe = registry.GetComponent<PlayerWardrobe>();
            foreach (var part in registry.Renderers)
                if (part != null) part.renderingLayerMask |= Rendering.HangoverLightHistory.HeroRenderingLayer;
            corruptionAppearance = PlayerCorruptionAppearance.Ensure(registry);
            corruptionAppearance.ApplyLevel(GameSessionState.HeroCorruptionLevel);
            faceAtlasPresenter.Configure(registry.FaceAtlas);
            faceDeformation = new Player3DFaceDeformation(registry.FaceAtlas);
            actorFacingTransform = facingTransform != null
                ? facingTransform
                : transform;

            Animator animator = registry.Animator;
            if (animator == null)
            {
                throw new InvalidOperationException(
                    "The Player3D registry has no Animator.");
            }

            if (!TryResolveAnimation("Idle", out idleBinding) ||
                !TryResolveAnimation("Walk", out walkBinding) ||
                !TryResolveAnimation("WalkBack", out walkBackBinding) ||
                !TryResolveAnimation("Run", out runBinding) ||
                !TryResolveAnimation("SnowWalk", out snowWalkBinding) ||
                !TryResolveAnimation("SnowWalkBackward", out snowWalkBackwardBinding) ||
                !TryResolveAnimation("TurnLeft", out turnLeftBinding) ||
                !TryResolveAnimation("TurnRight", out turnRightBinding))
            {
                throw new InvalidOperationException(
                    "The Player3D registry requires the Idle, Walk, " +
                    "WalkBack, Run, SnowWalk, SnowWalkBackward, TurnLeft and TurnRight clips.");
            }

            hasAuthoredRunClip = true;

            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            animator.runtimeAnimatorController = null;
            ConfigureWorldRenderers();
            BuildGraph(animator);
            CaptureStatusBones();
            if (streetMotor) BindStreetMotion(streetMotor);
            torsoLookPose = new PlayerTorsoLookPose(registry.Anchors.Spine, registry.Anchors.Chest, actorFacingTransform);
            CaptureFacialBones();
            facialState.Reset();
            SetMotion(PlayerMotionSample.Stationary);
            ApplyLocomotionWeights(immediate: true);
            EvaluateGraph(0f);
            ApplyFacialExpression(PlayerFacialExpression.Neutral);
            corpseStepPose = new CombatCorpseStepPose(actorFacingTransform, pelvisBone,
                leftThighBone, leftShinBone, leftFootBone, rightThighBone, rightShinBone, rightFootBone);
            layer.Bind(
                registry,
                actorFacingTransform,
                pelvisBone,
                chestBone,
                leftUpperArmBone,
                rightUpperArmBone,
                leftThighBone,
                leftShinBone,
                leftFootBone,
                rightThighBone,
                rightShinBone,
                rightFootBone,
                Player3DFootGroundProbe.CreateForHero(
                    registry,
                    actorFacingTransform));
            layer.BindArms(
                GetPartBone(Player3DAnatomicalPart.LeftForearm),
                GetPartBone(Player3DAnatomicalPart.LeftHand),
                GetPartBone(Player3DAnatomicalPart.RightForearm),
                GetPartBone(Player3DAnatomicalPart.RightHand));
            layer.BindHead(neckBone, headBone);
            layer.BindMouth(registry.Anchors.Mouth);
            layer.Calibrate();
            bootDeformation = registry.GetComponent<PlayerBootDeformation>();
            bootDeformation?.BindPresentation(this);
        }

        public void SetMotion(in PlayerMotionSample motion)
        {
            Vector3 planarVelocity = motion.PlanarVelocity;
            planarVelocity.y = 0f;
            planarSpeed = planarVelocity.magnitude;
            forwardTravelSpeed = motion.SignedForwardSpeed;
            freeTravelIntent = motion.FreeTravel;
            rainExposure = motion.RainExposure;
            turnIntent = motion.TurnInput;
            sideStepSpeed = motion.TargetRelative ? Mathf.Abs(motion.SignedSideSpeed) : 0f;

            for (int index = 0; index < GaitCount; index++)
            {
                targetGaitWeights[index] = 0f;
            }

            // In a topple the root travels with the falling centre of
            // mass at up to a couple of metres a second. That is not a
            // walk: no gait is blended in under the lunge.
            bool toppling = balancePose.Phase == BalancePhase.Toppling ||
                            balancePose.Phase == BalancePhase.Fallen;
            Player3DLocomotionState state = Player3DLocomotionState.Idle;
            if (!interactionHandoffLocked && !toppling)
            {
                if (motion.TargetRelative && TrySetSideStepMotion(motion, out state))
                {
                    ApplySnowMotion(motion, ref state);
                    CurrentLocomotionState = state;
                    return;
                }
                bool turningInPlace =
                    planarSpeed < TurnInPlaceSpeedThreshold &&
                    Mathf.Abs(motion.TurnInput) >
                    TurnInPlaceInputThreshold;
                if (turningInPlace)
                {
                    bool turningLeft = motion.TurnInput < 0f;
                    targetGaitWeights[
                        turningLeft ? TurnLeftGait : TurnRightGait] = 1f;
                    state = turningLeft
                        ? Player3DLocomotionState.TurnLeft
                        : Player3DLocomotionState.TurnRight;
                }
                else if (motion.SignedForwardSpeed >= 0f)
                {
                    float forwardBlend = Mathf.Clamp01(
                        motion.SignedForwardSpeed / (streetMotor && streetMotor.UsesStreetGait ? PlayerLocomotionModel.Walk : FullWalkSpeed));
                    // A short first stride already transfers weight, even while
                    // the controller is still gathering speed.
                    if (motion.FreeTravel != FreeTravelIntent.None)
                        forwardBlend += .68f * forwardBlend * (1f - forwardBlend);
                    float requestedRunBlend = Mathf.Clamp01(
                        motion.RunBlend);
                    float visibleRunTarget =
                        forwardBlend * requestedRunBlend;
                    targetGaitWeights[WalkGait] =
                        forwardBlend - visibleRunTarget;
                    targetGaitWeights[RunGait] = visibleRunTarget;
                    if (visibleRunTarget >= MotionThreshold)
                    {
                        state = Player3DLocomotionState.Run;
                    }
                    else if (forwardBlend >= MotionThreshold)
                    {
                        state = Player3DLocomotionState.Walk;
                    }
                }
                else
                {
                    float blend = Mathf.Clamp01(
                        -motion.SignedForwardSpeed / FullWalkBackSpeed);
                    targetGaitWeights[WalkBackGait] = blend;
                    if (blend >= MotionThreshold)
                    {
                        state = Player3DLocomotionState.WalkBack;
                    }
                }
                ApplySnowMotion(motion, ref state);
            }

            CurrentLocomotionState = state;
        }

        public void SetInteractionHandoffLocked(bool locked)
        {
            if (!locked)
            {
                releaseInteractionHandoffAfterLateUpdate =
                    interactionHandoffLocked;
                return;
            }

            interactionHandoffLocked = true;
            ResetLifeMotion();
            ResetSupportPhase();
            CancelRecoveryPoseTransition();
            ResetTorsoLook();
            releaseInteractionHandoffAfterLateUpdate = false;
            planarSpeed = 0f;
            ResetGaitWeights();
            SetFootPlant(1f, 1f, 1f, false);
            CurrentLocomotionState = Player3DLocomotionState.Idle;
            facialState.Reset();
            ApplyLocomotionWeights(immediate: true);
            if (!IsClipActive && idlePlayable.IsValid())
            {
                idlePlayable.SetTime(0d);
                EvaluateGraph(0f);
            }

            ApplyFacialExpression(PlayerFacialExpression.Neutral);
        }

        public void SetIntoxication(float intensity)
        {
            intoxicationTarget = Mathf.Clamp01(intensity);
        }

        /// <summary>Keep a procedural interaction on its captured Idle0 support pose.</summary>
        public void SampleInteractionNeutralPose()
        {
            if (!interactionHandoffLocked || IsClipActive || !idlePlayable.IsValid()) return;
            // The handoff suppresses additive status, but the ordinary idle
            // clip still shifts the pelvis and knees. The action opts into a
            // fixed support pose before applying its own upper-body motion.
            idlePlayable.SetTime(0d);
            EvaluateGraph(0f);
        }

        public void SetBalancePose(float signedLean)
        {
            balanceLeanTarget = Mathf.Clamp(signedLean, -1f, 1f);
        }

        /// <summary>
        /// The balance model's pose for this frame: lean, arm reaction,
        /// crouch and any recovery step, applied additively over the clip
        /// in the late layer. Replaced every frame by the balance
        /// controller; a frozen or absent controller leaves it neutral.
        /// </summary>
        public void SetBalance(in PlayerBalancePose pose)
        {
            if (!risePose.Active && !ragdollPoseActive &&
                (balancePose.Phase == BalancePhase.Toppling) != (pose.Phase == BalancePhase.Toppling))
            {
                BeginRecoveryPoseTransition(0.24f);
            }
            if (pose.Weight <= 0f && balanceStepPhase != BalanceStepPhase.None)
                ReleaseBalanceStep();
            balancePose = pose;
        }

        public PlayerBalancePose BalancePose => balancePose;

        /// <summary>
        /// The rise model's pose for this frame: while it is active the
        /// late pass draws the rise's limbs on top of the Rise clip
        /// instead of the standing balance pose.
        /// </summary>
        public void SetRise(in PlayerRisePose pose)
        {
            if (!pose.Active) hasLandingFeet = false;
            if (risePose.Active && pose.Active && risePose.Stage != pose.Stage)
            {
                BeginRecoveryPoseTransition(0.22f);
            }
            if (!risePose.Active || !pose.Active || risePose.Route != pose.Route)
            {
                ResetRiseHandContacts();
            }
            risePose = pose;
        }

        public PlayerRisePose RisePose => risePose;

        /// <summary>
        /// The nausea's pose for this frame: the right hand up at the
        /// mouth and the hiccup's jerk, drawn over whatever else the body
        /// is doing. Pushed by the nausea controller every frame it has
        /// anything to say and set to <see cref="PlayerNauseaPose.None"/>
        /// when it has not; a None pose adds exactly nothing.
        /// </summary>
        public void SetNausea(in PlayerNauseaPose pose)
        {
            nauseaPose = pose;
        }

        public PlayerNauseaPose NauseaPose => nauseaPose;

        /// <summary>
        /// The bout's pose for this frame: how far the head is pitched
        /// down over the ground and how hard the stream runs, drawn over
        /// whatever else the body is doing — clips, handoffs and the
        /// rise included, because the stream keeps running through them.
        /// Pushed by the vomit controller every frame it has anything to
        /// say and set to <see cref="PlayerVomitPose.None"/> when it has
        /// not; a None pose adds exactly nothing.
        /// </summary>
        public void SetVomit(in PlayerVomitPose pose)
        {
            vomitPose = pose;
        }

        public PlayerVomitPose VomitPose => vomitPose;

        /// <summary>
        /// Whether the face wears its soiled twin: set once the first
        /// gush has been through the mouth and cleared when he cleans
        /// up. The face is re-applied at once so the cell changes in the
        /// same frame the flag flips, not on the next facial pass.
        /// </summary>
        public void SetMouthSoiled(bool soiled)
        {
            if (mouthSoiled == soiled)
            {
                return;
            }

            mouthSoiled = soiled;
            ReapplyFacialPose();
        }

        /// <summary>The soiled face is actually on screen: flagged AND drawn from an atlas.</summary>
        public bool IsMouthSoiledVisible =>
            mouthSoiled && faceAtlasPresenter.IsConfigured;

        public bool HasContextualFacialExpression => contextualFaceOwner != null;

        internal void SetActionJaw(float opening) => faceDeformation?.SetJaw(opening);

        internal void SetContextualMouth(object owner, float opening, float pucker)
        {
            if (owner != null && ReferenceEquals(contextualFaceOwner, owner) && !HasSpeechFace)
                faceDeformation?.SetMouth(opening, pucker);
        }

        /// <summary>
        /// Acquires or updates a facial override belonging to one interaction.
        /// The expression retains the dirt on the face.
        /// </summary>
        public bool TrySetContextualFacialExpression(
            object owner,
            PlayerFacialExpression expression,
            float? toothExposure = null)
        {
            if (owner == null || !isActiveAndEnabled ||
                !Enum.IsDefined(typeof(PlayerFacialExpression), expression) ||
                (contextualFaceOwner != null &&
                 !ReferenceEquals(contextualFaceOwner, owner)))
            {
                return false;
            }

            contextualFaceOwner = owner;
            contextualFaceExpression = expression;
            contextualToothExposure = toothExposure;
            ReapplyFacialPose();
            return true;
        }

        public void ReleaseContextualFacialExpression(object owner)
        {
            if (owner == null || !ReferenceEquals(contextualFaceOwner, owner))
            {
                return;
            }

            ClearContextualFacialExpression();
            ReapplyFacialPose();
        }

        private void ClearContextualFacialExpression()
        {
            contextualFaceOwner = null;
            contextualToothExposure = null;
            contextualFaceExpression = PlayerFacialExpression.Neutral;
        }

        public void SetFallPose(float signedDirection, float amount)
        {
            if (!Mathf.Approximately(signedDirection, 0f))
            {
                fallDirection = Mathf.Sign(signedDirection);
            }

            fallAmount = Mathf.Clamp01(amount);
            if (fallAmount <= 0f)
            {
                hasFallAxis = false;
            }
        }

        /// <summary>
        /// The world direction the body is falling in, for the shadow
        /// and anything else that reads <see cref="Metrics"/>; forgotten
        /// when the fall amount returns to zero.
        /// </summary>
        public void SetFallAxis(Vector3 worldPlanar)
        {
            worldPlanar.y = 0f;
            if (worldPlanar.sqrMagnitude <= 0.0001f)
            {
                hasFallAxis = false;
                return;
            }

            fallAxisWorld = worldPlanar.normalized;
            hasFallAxis = true;
        }

        /// <summary>
        /// The ragdoll takes the bones as the late layer left them THIS
        /// frame — the topple's lean, the arms out for the ground — not
        /// the clip under them. The current pose is re-applied with no
        /// time passing, the layer forgets what it wrote so nothing puts
        /// the clip back, and the ragdoll flag goes up without the
        /// restore <see cref="SetRagdollPoseActive"/> would do.
        /// </summary>
        internal void BeginRagdollPoseFromLatePose(bool preservePresentedPose = false)
        {
            if (ragdollPoseActive)
            {
                return;
            }

            // A firearm contact has already frozen the posed anatomy. Its newly
            // terminal rules must not resample away the hands/aim before physics.
            if (!preservePresentedPose) ReapplyLatePresentationPose();
            recoveryTargetCaptured = false;
            recoveryTransitionDuration = 0f;
            recoveryPhysics = null;
            layer.ForgetBase();
            ForgetCombatDamagePose();
            combatBodyMotion?.Forget();
            combatFootwork?.Forget();
            ForgetTorsoLook();
            corpseStepPose?.Forget();
            combatGrip?.Forget();
            combatWeapon?.Forget();
            ReleaseBalanceStep();
            attentionBaseCaptured = false;
            ragdollPoseActive = true;
            ragdollPoseSince = Time.time;
            risePose = PlayerRisePose.None;
            RestoreFacialBones();
            SetFootPlant(0.25f, 0.25f, 0.25f, false);
            ResetPoseFilters();
        }

        public void SetFallAnimation(
            PlayerFallAnimationPhase phase,
            float normalizedProgress)
        {
            if (ragdollPoseActive)
            {
                return;
            }

            if (phase == PlayerFallAnimationPhase.None)
            {
                if (activeClipOwner == ClipOwner.Fall)
                {
                    EndClip();
                }

                return;
            }

            string side = fallDirection < 0f ? "Left" : "Right";
            string clipName;
            switch (phase)
            {
                case PlayerFallAnimationPhase.Falling:
                    clipName = "Fall" + side;
                    break;
                case PlayerFallAnimationPhase.Down:
                    clipName = "Down" + side;
                    break;
                case PlayerFallAnimationPhase.Rising:
                    clipName = risePose.Stage == PlayerRiseStage.SeatedToCrawl || risePose.Stage == PlayerRiseStage.CrawlToSeat
                        ? "RiseSeatedToCrawl" + side
                        : (risePose.Route == PlayerRiseRoute.Seated ? "RiseSeated" : "Rise") + side;
                    break;
                default:
                    throw new ArgumentOutOfRangeException(
                        nameof(phase),
                        phase,
                        "Unknown player fall animation phase.");
            }

            if (activeClipBinding == null ||
                activeClipBinding.ClipName != clipName ||
                activeClipOwner != ClipOwner.Fall)
            {
                if (!BeginClip(clipName, ClipOwner.Fall))
                {
                    return;
                }
            }

            SampleActiveClip(normalizedProgress);
        }

        public void SetRagdollPoseActive(bool active)
        {
            if (ragdollPoseActive == active)
            {
                return;
            }

            RestoreEquipmentHeadPitch();
            equipmentHeadPitchOwner = null;
            RestoreCorpseStepPose();
            RestoreCombatSupportGrip();
            RestoreRecoveryPoseTransition();
            ResetTorsoLook();
            RestoreCombatFootwork();
            RestoreCombatDamagePose();
            RestoreCombatBodyMotion();
            layer.Restore();
            ragdollPoseActive = active;
            corpseStepPose?.Forget();
            if (active)
            {
                ClearEquipmentPose();
                ragdollPoseSince = Time.time;
                RestoreFacialBones();
                SetFootPlant(0.25f, 0.25f, 0.25f, false);
                ResetPoseFilters();
            }
            else
            {
                layer.ResetBlend();
                EvaluateGraph(0f);
            }
        }

        public bool HasClip(string clipName)
        {
            return TryResolveAnimation(clipName, out _);
        }

        public bool TryBeginClip(string clipName)
        {
            CancelRecoveryPoseTransition();
            CaptureClipSpatialState();
            if (BeginClip(clipName, ClipOwner.External))
            {
                return true;
            }

            ResetClipSpatialOffset();
            return false;
        }

        public void SampleActiveClip(float normalizedTime)
        {
            if (activeClipBinding == null ||
                !activeClipPlayable.IsValid())
            {
                throw new InvalidOperationException(
                    "No Player3D clip is active.");
            }

            float progress = Mathf.Clamp01(normalizedTime);
            activeClipNormalizedTime = progress;
            double sampleTime = activeClipBinding.Clip.length * progress;
            activeClipPlayable.SetTime(sampleTime);
            EvaluateGraph(0f);
            ApplyAuthoredClipFacialPose();
        }

        public void AlignActiveClipAnchor(Vector3 worldPelvisTarget)
        {
            if (!IsFinite(worldPelvisTarget))
            {
                throw new ArgumentException(
                    "The contextual pelvis target must be finite.",
                    nameof(worldPelvisTarget));
            }

            if (activeClipOwner != ClipOwner.External ||
                activeClipBinding == null ||
                registry == null ||
                registry.ModelRoot == null ||
                registry.Anchors.Pelvis == null)
            {
                throw new InvalidOperationException(
                    "An external Player3D clip with a validated pelvis " +
                    "anchor must be active before spatial alignment.");
            }

            CaptureClipSpatialState();
            registry.ModelRoot.position +=
                worldPelvisTarget -
                registry.Anchors.Pelvis.position;
        }

        public void ResetClipSpatialOffset()
        {
            if (!clipSpatialStateCaptured)
            {
                return;
            }

            if (registry != null && registry.ModelRoot != null)
            {
                registry.ModelRoot.localPosition =
                    clipModelLocalPosition;
                registry.ModelRoot.localRotation =
                    clipModelLocalRotation;
                registry.ModelRoot.localScale =
                    clipModelLocalScale;
            }

            clipSpatialStateCaptured = false;
        }

        public void EndClip()
        {
            ClearOwnedClipLocomotion();
            scopedClipOwner = null;
            if (!graph.IsValid() || activeClipBinding == null)
            {
                activeClipBinding = null;
                activeClipOwner = ClipOwner.None;
                activeClipNormalizedTime = 0f;
                ResetClipSpatialOffset();
                facialState.Reset();
                ApplyFacialExpression(PlayerFacialExpression.Neutral);
                return;
            }

            graph.Disconnect(layerMixer, 1);
            if (activeClipPlayable.IsValid())
            {
                graph.DestroyPlayable(activeClipPlayable);
            }

            activeClipPlayable = default;
            activeClipBinding = null;
            activeClipOwner = ClipOwner.None;
            activeClipNormalizedTime = 0f;
            layerMixer.SetInputWeight(0, 1f);
            layerMixer.SetInputWeight(1, 0f);
            ApplyLocomotionWeights(immediate: true);
            EvaluateGraph(0f);
            ResetClipSpatialOffset();
            facialState.Reset();
            ApplyFacialExpression(PlayerFacialExpression.Neutral);
        }

        private void ReleaseIdleGrip()
        {
            if (hangoverHand && hangoverHand.isActiveAndEnabled)
            {
                hangoverHand.SurfaceCurl(true, 0f);
                hangoverHand.SurfaceCurl(false, 0f);
            }
            if (leftIdleGrip && hangoverHand) hangoverHand.ReleaseGrip(this, true);
            leftIdleGrip = false;
            if (!idleGripCaptured) return;
            if (hangoverHand != null) hangoverHand.ReleaseGrip(this, false);
            idleGripCaptured = false;
        }

        private void Update()
        {
            ReleaseIdleGrip();
            if (!graph.IsValid() || OwnedAttentionPresentationFrozen)
            {
                return;
            }

            if (scopedPresentationFrozen)
            {
                EvaluateGraph(0f);
                return;
            }

            float deltaTime = Mathf.Max(0f, PresentationDeltaTime);
            if (!scopedPresentationFrozen && !IsClipActive && !interactionHandoffLocked &&
                !ragdollPoseActive && !risePose.Active && fallAmount <= .001f &&
                !SceneTransitionService.IsTransitioning && deltaTime > 0f &&
                corruptionAppearance != null && corruptionAppearance.AppliedLevel != GameSessionState.HeroCorruptionLevel)
                corruptionAppearance.ApplyLevel(GameSessionState.HeroCorruptionLevel);
            intoxicationAmount = Mathf.MoveTowards(
                intoxicationAmount,
                intoxicationTarget,
                StatusBlendSpeed * deltaTime);
            balanceLean = Mathf.MoveTowards(
                balanceLean,
                balanceLeanTarget,
                StatusBlendSpeed * deltaTime);

            AdvanceColdPose(deltaTime);

            if (ragdollPoseActive)
            {
                SetFootPlant(0.25f, 0.25f, 0.25f, false);
                return;
            }

            corpseStepPose?.Advance(deltaTime);

            if (!IsClipActive || scopedClipLocomotion)
            {
                ApplyLocomotionWeights(immediate: false);
                UpdateForwardGaitCadence();
                UpdateBackwardGaitCadence();
                UpdateSideStepCadence();
                AdvanceStreetMotion(deltaTime);
                EvaluateGraph(deltaTime);
                UpdateFootPlant();
            }
            else
            {
                if (StreetActive) ResetStreetPose();
                EvaluateGraph(0f);
                float clipPlant = Mathf.Lerp(1f, 0.35f, fallAmount);
                SetFootPlant(clipPlant, clipPlant, clipPlant, false);
            }
        }

        private void LateUpdate()
        {
            using var journalTiming = CombatTestRoot.MeasureJournalLatePose(this);
            if (OwnedAttentionPresentationFrozen) return;
            RestoreEquipmentHeadPitch();
            RestoreCorpseStepPose();
            RestoreCombatFirearm();
            float deltaTime = scopedPresentationFrozen ? 0f : PresentationDeltaTime;
            if (!ragdollPoseActive)
            {
                ApplyLatePose(deltaTime);
            }

            // The face is drawn under the ragdoll too: the physics has
            // the bones, but the wince and the closed eyes are the
            // atlas's, and a man on the floor with an idle face is wrong.
            if (scopedPresentationFrozen) ReapplyFacialPose();
            else ApplyFacialPose();
            if (!ragdollPoseActive)
            {
                ApplyAttentionPose(deltaTime);
                ApplySleepBodyPresentation();
                ApplyCombatBodyMotion();
                ApplyCombatDamagePose();
                ApplyCombatFootwork();
                ApplyTorsoLookPose();
                ApplyCombatFirearm();
                CompleteRecoveryPresentation(deltaTime);
                ConstrainCombatFootContacts();
                ApplyCorpseStepPose();
                ApplyCombatSupportGrip();
                CompleteCombatFirearmPresentation();
                CompleteFootwearPresentation();
                EmitSnowFootContacts();
                if (contactReady && deltaTime > 0f)
                {
                    contactReady = false;
                    OrdinaryFootContact?.Invoke(contactPhase < .5f);
                }
            }

            RememberRecoveryPose(deltaTime);
            AdvanceRecoveryPresentationClock(deltaTime);
            UpdateColdBreath();

            if (releaseInteractionHandoffAfterLateUpdate)
            {
                interactionHandoffLocked = false;
                releaseInteractionHandoffAfterLateUpdate = false;
            }
        }

        /// <summary>The way one knee bends, in the thigh's current frame: a probe seam.</summary>
        internal Vector3 DebugKneeForward(FootSide side)
        {
            return layer.DebugKneeForward(side);
        }

        /// <summary>The way one elbow points, in the upper arm's current frame: a probe seam.</summary>
        internal Vector3 DebugElbowBack(bool rightArm)
        {
            return layer.DebugElbowBack(rightArm);
        }

        /// <summary>
        /// How far the head is pitched down from the neck's parent, in
        /// degrees, POSITIVE with the face toward the ground: the probe
        /// for the bout's head-down. It is the signed angle from the
        /// parent's forward to the head's forward about the parent's
        /// right — each of those being the ACTOR's forward and right as
        /// that bone carried them in the imported rest pose, so the rest
        /// pose reads zero and the sign owes nothing to the rig's bone
        /// axes. Sign convention: a positive turn about the actor's
        /// right tips a forward vector DOWN (Euler(90,0,0) looks at the
        /// floor, the drunk-face probe's own check), and
        /// <c>Vector3.SignedAngle(from, to, axis)</c> is positive when
        /// that turn carries <c>from</c> onto <c>to</c> — so chin-down
        /// comes out positive. Zero when the bones are missing.
        /// </summary>
        internal float DebugHeadPitchDownDegrees
        {
            get
            {
                if (!headPitchProbeCaptured ||
                    headBone == null ||
                    neckBone == null ||
                    neckBone.parent == null)
                {
                    return 0f;
                }

                Transform parent = neckBone.parent;
                Vector3 axis = parent.TransformDirection(
                    headPitchProbeParentRight);
                Vector3 parentForward = Vector3.ProjectOnPlane(
                    parent.TransformDirection(headPitchProbeParentForward),
                    axis);
                Vector3 headForward = Vector3.ProjectOnPlane(
                    headBone.TransformDirection(headPitchProbeHeadForward),
                    axis);
                if (axis.sqrMagnitude <= 0.000001f ||
                    parentForward.sqrMagnitude <= 0.000001f ||
                    headForward.sqrMagnitude <= 0.000001f)
                {
                    return 0f;
                }

                return Vector3.SignedAngle(parentForward, headForward, axis);
            }
        }

        // Imported bone axes differ from the actor's axes. Reuse the rest-pose
        // calibration so a turn of the actual head also turns its field of focus.
        internal bool TryGetSightline(out Ray gaze)
        {
            if (headPitchProbeCaptured && headBone != null)
            {
                gaze = new Ray(headBone.position, headBone.TransformDirection(headPitchProbeHeadForward));
                return true;
            }
            gaze = default;
            return false;
        }

        private void CaptureHeadPitchProbeFrame()
        {
            headPitchProbeCaptured = false;
            if (headBone == null ||
                neckBone == null ||
                neckBone.parent == null ||
                actorFacingTransform == null)
            {
                return;
            }

            // Taken before the graph's first evaluation, with the bones in
            // the imported rest pose and the head looking along the actor.
            Transform parent = neckBone.parent;
            headPitchProbeParentForward = parent.InverseTransformDirection(
                actorFacingTransform.forward);
            headPitchProbeParentRight = parent.InverseTransformDirection(
                actorFacingTransform.right);
            headPitchProbeHeadForward = headBone.InverseTransformDirection(
                actorFacingTransform.forward);
            headPitchProbeCaptured = true;
        }

        internal void ReapplyLatePresentationPose()
        {
            // Match the real late pass: a contact freeze retains its completed
            // rig, including a blended continuation and its planted soles.
            if (OwnedAttentionPresentationFrozen) return;
            RestoreEquipmentHeadPitch();
            RestoreCorpseStepPose();
            RestoreCombatFirearm();
            // A deterministic seam for checks that run in batch mode, where
            // WaitForEndOfFrame is not dispatched. It reapplies the current
            // visible pose after the manual graph has evaluated without
            // advancing any presentation state a second time.
            if (!ragdollPoseActive)
            {
                ApplyLatePose(0f);
                ReapplyFacialPose();
                ApplyAttentionPose(0f);
                ApplySleepBodyPresentation();
                ApplyCombatBodyMotion();
                ApplyCombatDamagePose();
                ApplyCombatFootwork();
                ApplyTorsoLookPose();
                ApplyCombatFirearm();
                CompleteRecoveryPresentation(0f);
                ConstrainCombatFootContacts();
                ApplyCorpseStepPose();
                ApplyCombatSupportGrip();
                CompleteCombatFirearmPresentation();
                CompleteFootwearPresentation();
            }
        }

        private void CompleteFootwearPresentation()
        {
            // Leather flex follows the completed foot/shin transforms, including
            // combat contact samples made before the next rendered frame.
            bootDeformation?.ApplyPose();
            slippers?.Present();
        }

        internal void RestoreCorpseStepPose() => corpseStepPose?.Restore();

        internal void ResetCorpseStepPose()
        {
            if (ragdollPoseActive) corpseStepPose?.Forget();
            else corpseStepPose?.Reset();
        }

        private void ApplyCorpseStepPose()
        {
            // Optional combat and ordinary gait share this final lower-body
            // pass. Contextual endpoints, falls, crawl and rise retain ownership.
            bool allowed = !ragdollPoseActive && !interactionHandoffLocked && !risePose.Active && fallAmount <= .01f &&
                (!IsClipActive || scopedClipOwner is CombatActor actor && actor.CanPresentCorpseStep);
            if (!allowed) { corpseStepPose?.Forget(); return; }
            corpseStepPose?.Apply();
        }

        /// <summary>The late pass: the rise's limbs while a rise is on, the balance pose otherwise.</summary>
        private void ApplyLatePose(float deltaTime)
        {
            RestoreCorpseStepPose();
            RestoreCombatSupportGrip();
            RestoreRecoveryPoseTransition();
            RestoreTorsoLookPose();
            RestoreCombatFootwork();
            RestoreCombatDamagePose();
            RestoreCombatBodyMotion();
            leftPalmLoaded = rightPalmLoaded = false;
            if (balancePose.WallReach.Surface)
            {
                bool allow = SurfaceContactAllowed && balancePose.Phase != BalancePhase.Fallen;
                balancePose = balancePose.WithFreeHands(allow && SurfaceHandFree(false), allow && SurfaceHandFree(true));
            }
            ReleaseColdForProtectivePose();
            if (risePose.Active)
            {
                ResetSupportPhase();
                ApplyRisePose(deltaTime);
            }
            else
            {
                ApplyProceduralStatusPose(deltaTime);
            }
        }

        /// <summary>
        /// The same seam with the pose's inertia run forward by
        /// <paramref name="seconds"/>: the lean and arm filters settle
        /// onto the pose currently set, without the graph or the frame
        /// advancing. For checks that set a pose and want to read where
        /// it lands, not where the springs are on the way there.
        /// </summary>
        internal void SettleLatePresentationPose(float seconds)
        {
            RestoreCorpseStepPose();
            RestoreCombatFirearm();
            if (!ragdollPoseActive)
            {
                ApplyLatePose(Mathf.Max(0f, seconds));
                ReapplyFacialPose();
                ApplyAttentionPose(0f);
                ApplySleepBodyPresentation();
                ApplyCombatBodyMotion();
                ApplyCombatDamagePose();
                ApplyCombatFootwork();
                ApplyTorsoLookPose();
                ApplyCombatFirearm();
                CompleteRecoveryPresentation(0f);
                ConstrainCombatFootContacts();
                ApplyCorpseStepPose();
                ApplyCombatSupportGrip();
                CompleteCombatFirearmPresentation();
            }
        }

        private void OnDisable()
        {
            droppedItem = null;
            glanceRemaining = soreness = cough = excess = MotionSickness = 0;
            TravelResponse = default;
            BackRest = 0;
            ReleaseIdleGrip();
            RestoreEquipmentHeadPitch();
            equipmentHeadPitchOwner = null;
            ResetCorpseStepPose();
            ClearCombatSupportGrip(combatGripOwner);
            ResetTorsoLook();
            ClearCombatDamagePose();
            ClearCombatBodyMotion(combatMotionOwner);
            ClearSpeechFace();
            ClearCarryPose();
            ClearEquipmentPose();
            ResetColdPose();
            ClearRecoveryPresentation();
            ClearContextualFacialExpression();
            interactionHandoffLocked = false;
            releaseInteractionHandoffAfterLateUpdate = false;
            intoxicationTarget = 0f;
            intoxicationAmount = 0f;
            balanceLeanTarget = 0f;
            balanceLean = 0f;
            fallAmount = 0f;
            fallDirection = 1f;
            SetFootPlant(1f, 1f, 1f, false);
            balancePose = PlayerBalancePose.Neutral;
            risePose = PlayerRisePose.None;
            nauseaPose = PlayerNauseaPose.None;
            vomitPose = PlayerVomitPose.None;
            mouthSoiled = false;
            ResetPoseFilters();
            ragdollPoseActive = false;
            planarSpeed = 0f;
            ResetGaitWeights();
            CurrentLocomotionState = Player3DLocomotionState.Idle;
            facialState.Reset();
            RestoreAttentionPoseBase();
            attentionFocus = null;
            ownedAttentionOwner = null;
            ownedAttentionFocus = null;
            attentionWeight = 0f;
            attentionYaw = 0f;
            attentionPitch = 0f;
            attentionYawVelocity = 0f;
            attentionPitchVelocity = 0f;

            if (activeClipBinding != null)
            {
                EndClip();
            }

            if (graph.IsValid())
            {
                // A disabled presentation rests on the exact neutral
                // frame whichever way it got here: ending a clip used to
                // leave the idle loop at whatever phase it had reached,
                // so the resting pose depended on how long the scene had
                // been running.
                ApplyLocomotionWeights(immediate: true);
                if (idlePlayable.IsValid())
                {
                    idlePlayable.SetTime(0d);
                }

                EvaluateGraph(0f);
            }

            ResetFacialPresentation();
        }

        private void OnDestroy()
        {
            ResetCorpseStepPose();
            ClearCombatSupportGrip(combatGripOwner);
            ResetTorsoLook();
            ClearCombatDamagePose();
            ClearSpeechFace();
            layer.Dispose();
            faceAtlasPresenter.Reset();
            DestroyGraph();
        }

        private bool BeginClip(string clipName, ClipOwner owner)
        {
            if (!TryResolveAnimation(
                    clipName,
                    out Player3DAnimationBinding binding) ||
                !graph.IsValid())
            {
                return false;
            }

            // A higher-priority legacy/contextual owner revokes the optional lease.
            ClearOwnedClipLocomotion();
            scopedClipOwner = null;

            if (activeClipBinding != null)
            {
                graph.Disconnect(layerMixer, 1);
                if (activeClipPlayable.IsValid())
                {
                    graph.DestroyPlayable(activeClipPlayable);
                }
            }

            activeClipPlayable = AnimationClipPlayable.Create(
                graph,
                binding.Clip);
            activeClipPlayable.SetApplyFootIK(false);
            activeClipPlayable.SetApplyPlayableIK(false);
            activeClipPlayable.SetSpeed(0d);
            graph.Connect(activeClipPlayable, 0, layerMixer, 1);
            layerMixer.SetInputWeight(0, 0f);
            layerMixer.SetInputWeight(1, 1f);
            activeClipBinding = binding;
            activeClipOwner = owner;
            activeClipNormalizedTime = 0f;
            facialState.Reset();
            SampleActiveClip(0f);
            return true;
        }

        private bool TryResolveAnimation(
            string clipName,
            out Player3DAnimationBinding binding)
        {
            if (registry != null &&
                registry.TryGetAnimation(clipName, out binding) &&
                binding != null &&
                binding.Clip != null)
            {
                return true;
            }

            binding = null;
            return false;
        }

        private void BuildGraph(Animator animator)
        {
            graph = PlayableGraph.Create("Player3D Presentation");
            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            locomotionMixer = AnimationMixerPlayable.Create(
                graph,
                GaitCount + 1);
            layerMixer = AnimationLayerMixerPlayable.Create(graph, 2);
            idlePlayable = CreateLocomotionPlayable(idleBinding);
            walkPlayable = CreateLocomotionPlayable(walkBinding);
            walkBackPlayable = CreateLocomotionPlayable(walkBackBinding);
            runPlayable = CreateLocomotionPlayable(runBinding);
            turnLeftPlayable = CreateLocomotionPlayable(turnLeftBinding);
            turnRightPlayable = CreateLocomotionPlayable(turnRightBinding);
            graph.Connect(idlePlayable, 0, locomotionMixer, 0);
            graph.Connect(walkPlayable, 0, locomotionMixer, WalkGait + 1);
            graph.Connect(
                walkBackPlayable, 0, locomotionMixer, WalkBackGait + 1);
            graph.Connect(runPlayable, 0, locomotionMixer, RunGait + 1);
            graph.Connect(
                turnLeftPlayable, 0, locomotionMixer, TurnLeftGait + 1);
            graph.Connect(
                turnRightPlayable, 0, locomotionMixer, TurnRightGait + 1);
            BuildSnowGaits();
            BuildStreetMotion();
            locomotionMixer.SetInputWeight(0, 1f);
            for (int gait = 0; gait < GaitCount; gait++)
            {
                locomotionMixer.SetInputWeight(gait + 1, 0f);
            }

            layerMixer.SetInputWeight(0, 1f);
            layerMixer.SetInputWeight(1, 0f);

            AnimationPlayableOutput output =
                AnimationPlayableOutput.Create(
                    graph,
                    "Player3D Animator",
                    animator);
            output.SetSourcePlayable(layerMixer);
            graph.Play();
        }

        private AnimationClipPlayable CreateLocomotionPlayable(
            Player3DAnimationBinding binding)
        {
            AnimationClipPlayable playable = AnimationClipPlayable.Create(
                graph,
                binding.Clip);
            playable.SetApplyFootIK(false);
            playable.SetApplyPlayableIK(false);
            return playable;
        }

        private void ResetGaitWeights()
        {
            ResetStreetPose();
            for (int gait = 0; gait < GaitCount; gait++)
            {
                targetGaitWeights[gait] = 0f;
                gaitWeights[gait] = 0f;
                gaitWeightVelocities[gait] = 0f;
            }

            locomotionBlend = 0f;
            runBlend = 0f;
            forwardGaitWeightVelocity = 0f;
            forwardRunShare = 0f;
            forwardRunShareVelocity = 0f;
            forwardGaitCyclesPerSecond = 0f;
            ResetGaitTransition();
        }

        private void ApplyLocomotionWeights(bool immediate)
        {
            if (!locomotionMixer.IsValid())
            {
                runBlend = 0f;
                return;
            }

            float deltaTime = Mathf.Max(0f, PresentationDeltaTime);
            if (immediate) ResetGaitTransition();
            ApplyForwardGaitWeights(immediate, deltaTime);
            float total = ForwardGaitWeight;
            for (int gait = 0; gait < GaitCount; gait++)
            {
                if (gait == WalkGait || gait == RunGait) continue;
                gaitWeights[gait] = ApproachGaitWeight(gaitWeights[gait], targetGaitWeights[gait],
                    ref gaitWeightVelocities[gait], immediate, deltaTime);
                total += gaitWeights[gait];
            }

            // A crossfade briefly overlaps two gaits; scale the applied
            // weights (never the smoothed state) so the pose cannot
            // overshoot while idle fills whatever remains.
            float scale = total > 1f ? 1f / total : 1f;
            locomotionMixer.SetInputWeight(
                0,
                Mathf.Max(0f, 1f - (total * scale)));
            for (int gait = 0; gait < GaitCount; gait++)
            {
                float appliedWeight = gaitWeights[gait] * scale;
                locomotionMixer.SetInputWeight(
                    gait + 1,
                    appliedWeight);
                if (gait == RunGait)
                {
                    runBlend = appliedWeight;
                }
            }

            locomotionBlend = Mathf.Min(1f, total);
        }

        private void UpdateForwardGaitCadence()
        {
            if (!walkPlayable.IsValid() ||
                !runPlayable.IsValid() ||
                walkBinding == null ||
                walkBinding.Clip == null ||
                runBinding == null ||
                runBinding.Clip == null)
            {
                forwardGaitCyclesPerSecond = 0f;
                return;
            }

            float forwardWeight = ForwardGaitWeight;
            float visibleRunRatio = forwardWeight > 0.0001f
                ? forwardRunShare
                : 0f;
            // Shorten the particularly depleted man's stride without changing his
            // capsule speed. Feet keep a common phase through the run transition.
            float wear = corruptionAppearance != null ? corruptionAppearance.Severity : 0f;
            // Ease the first stride in with actual travel. Dividing by a tiny
            // mixer weight used to bring the boots to full cadence mid-start.
            float strideScale = Mathf.Lerp(.54f, 1f, Mathf.Clamp01(forwardWeight));
            float walkPlaybackSpeed = (1.22f + .09f * wear) * Mathf.Clamp01(
                Mathf.Max(0f, forwardTravelSpeed) / (FullWalkSpeed * strideScale));
            float walkCyclesPerSecond = walkPlaybackSpeed /
                                        Mathf.Max(
                                            0.0001f,
                                            walkBinding.Clip.length);
            // The drunk walk's half-steps run fast and slow; only the
            // walk's share of the cadence, never the run's, and exactly
            // one sober.
            walkCyclesPerSecond *= balancePose.Gait.CadenceMultiplier;
            float runCyclesPerSecond =
                (1f / FullRunCycleSeconds) *
                Mathf.Clamp01(planarSpeed / FullRunSpeed);
            float sharedCyclesPerSecond = Mathf.Lerp(
                walkCyclesPerSecond,
                runCyclesPerSecond,
                visibleRunRatio);
            float snowForwardWeight = gaitWeights[SnowWalkGait];
            float snowRatio = snowForwardWeight /
                Mathf.Max(0.0001f, forwardWeight + snowForwardWeight);
            sharedCyclesPerSecond = Mathf.Lerp(sharedCyclesPerSecond,
                planarSpeed / SnowCycleDistance, snowRatio);
            forwardGaitCyclesPerSecond = sharedCyclesPerSecond;

            // Both playables begin at normalized phase zero and receive the
            // same normalized phase delta every graph evaluation. Their
            // contact landmarks therefore stay aligned through Walk/Run
            // crossfades despite the different clip lengths.
            walkPlayable.SetSpeed((double)(
                sharedCyclesPerSecond * walkBinding.Clip.length));
            runPlayable.SetSpeed((double)(
                sharedCyclesPerSecond * runBinding.Clip.length));
            SynchronizeSnowGait(snowWalkPlayable, snowWalkBinding,
                walkPlayable, walkBinding, sharedCyclesPerSecond);
        }

        private void SetFootPlant(
            float combined,
            float left,
            float right,
            bool forwardGait)
        {
            footPlantAmount = combined;
            footPlantLeft = left;
            footPlantRight = right;
            forwardGaitDominant = forwardGait;
        }

        private void UpdateFootPlant()
        {
            UpdateOrdinaryFootPlant();
            ApplySnowFootPlant();
            PlantStreetFeet();
        }

        private void UpdateOrdinaryFootPlant()
        {
            if (TryApplySideStepFootPlant()) return;
            float forwardWeight = ForwardGaitWeight;
            float strongestOther = Mathf.Max(
                gaitWeights[WalkBackGait],
                Mathf.Max(
                    gaitWeights[TurnLeftGait],
                    gaitWeights[TurnRightGait]));
            if (forwardWeight > 0.0001f &&
                forwardWeight >= strongestOther)
            {
                float visibleRunRatio = forwardRunShare;
                forwardGaitCycle =
                    walkPlayable.IsValid() &&
                    walkBinding != null &&
                    walkBinding.Clip != null &&
                    walkBinding.Clip.length > 0.0001f
                        ? Mathf.Repeat(
                            (float)(walkPlayable.GetTime() / walkBinding.Clip.length),
                            1f)
                        : 0f;
                SampleFootPlants(
                    walkPlayable,
                    walkBinding,
                    0.68f,
                    false,
                    out float walkLeft,
                    out float walkRight);
                SampleFootPlants(
                    runPlayable,
                    runBinding,
                    hasAuthoredRunClip ? 0.42f : 0.68f,
                    hasAuthoredRunClip,
                    out float runLeft,
                    out float runRight);
                float left = Mathf.Lerp(
                    1f,
                    Mathf.Lerp(walkLeft, runLeft, visibleRunRatio),
                    locomotionBlend);
                float right = Mathf.Lerp(
                    1f,
                    Mathf.Lerp(walkRight, runRight, visibleRunRatio),
                    locomotionBlend);
                SetFootPlant(
                    PlayerFootPlacementRules.CombinedPlant(left, right),
                    left,
                    right,
                    true);
                return;
            }

            AnimationClipPlayable gaitPlayable = walkPlayable;
            Player3DAnimationBinding gaitBinding = walkBinding;
            float bestWeight = gaitWeights[WalkGait];
            if (gaitWeights[WalkBackGait] > bestWeight)
            {
                bestWeight = gaitWeights[WalkBackGait];
                gaitPlayable = walkBackPlayable;
                gaitBinding = walkBackBinding;
            }

            if (gaitWeights[RunGait] > bestWeight)
            {
                bestWeight = gaitWeights[RunGait];
                gaitPlayable = runPlayable;
                gaitBinding = runBinding;
            }

            if (gaitWeights[TurnLeftGait] > bestWeight)
            {
                bestWeight = gaitWeights[TurnLeftGait];
                gaitPlayable = turnLeftPlayable;
                gaitBinding = turnLeftBinding;
            }

            if (gaitWeights[TurnRightGait] > bestWeight)
            {
                gaitPlayable = turnRightPlayable;
                gaitBinding = turnRightBinding;
            }

            // Backpedal and turn-in-place clips do not share Walk's
            // left-first contact order, so both boots take the scalar
            // plant: the legs still ground themselves, but neither is
            // singled out as the stance foot.
            forwardGaitCycle = 0f;
            SampleFootPlants(
                gaitPlayable,
                gaitBinding,
                0.68f,
                false,
                out float otherLeft,
                out float otherRight);
            float symmetric = Mathf.Lerp(
                1f,
                PlayerFootPlacementRules.CombinedPlant(
                    otherLeft,
                    otherRight),
                locomotionBlend);
            SetFootPlant(symmetric, symmetric, symmetric, false);
        }

        /// <summary>
        /// Where each boot is in its contact cycle. Walk contacts the left
        /// heel at cycle zero and the right at one half; Run keeps the
        /// order with a short flight near .375/.875. The scalar the
        /// contact shadow reads is the larger of the two.
        /// </summary>
        private static void SampleFootPlants(
            AnimationClipPlayable playable,
            Player3DAnimationBinding binding,
            float minimumPlant,
            bool usesRunLandmarks,
            out float left,
            out float right)
        {
            if (!playable.IsValid() ||
                binding == null ||
                binding.Clip == null ||
                binding.Clip.length <= 0.0001f)
            {
                left = 1f;
                right = 1f;
                return;
            }

            float cycle = (float)(playable.GetTime() /
                                  binding.Clip.length);
            PlayerFootPlacementRules.FootPlantAmounts(
                cycle,
                usesRunLandmarks,
                minimumPlant,
                out left,
                out right);
        }

        /// <summary>
        /// Where the hero's head should look, in world space, or null
        /// for nothing. Set every frame by the attention controller;
        /// the presentation owns all smoothing and limits.
        /// </summary>
        public void SetAttentionFocus(Vector3? focus)
        {
            attentionFocus = focus;
        }

        public float AttentionWeight => attentionWeight;

        /// <summary>
        /// The Silent Hill head turn: an additive post-animation yaw
        /// and pitch shared between neck and head, eased in when a
        /// noticeable thing appears and eased back out when it is
        /// gone. Modal clips, interaction handoffs and the ragdoll own
        /// the whole body, so attention stands down for them.
        /// </summary>
        private void ApplyAttentionPose(float deltaTime)
        {
            ApplyHeadAttention(deltaTime);
            // Follow the final gaze, including on zero-time pose reapplication.
            if (restHeadContact && !risePose.Active && !IsClipActive && !interactionHandoffLocked)
                layer.PlaceRestHeadHand(Gesture, gestureTime, gestureWeight);
        }

        private void ApplyHeadAttention(float deltaTime)
        {
            RestoreAttentionPoseBase();
            bool headFree = registry != null &&
                            headBone != null &&
                            (FittingWeight <= .001f || HasOwnedAttention) &&
                            (!IsClipActive || MobileDrink || HasOwnedAttention) &&
                            !interactionHandoffLocked &&
                            !ragdollPoseActive &&
                            !risePose.Active;
            Vector3? focus = HasOwnedAttention ? ownedAttentionFocus : attentionFocus;
            if (headFree && !HasOwnedAttention && !focus.HasValue && droppedItem)
                focus = DroppedItemFocus();
            if (headFree && BlackoutPose.SkyDirection.sqrMagnitude > .5f)
                focus = headBone.position + BlackoutPose.SkyDirection * 100f;
            bool allowed = headFree && focus.HasValue && !MobileDrink && equipmentPoseOwner is not PlayerStreetSmokingController;
            // The bout's head-down is deliberately NOT under headFree: a
            // modal clip, an interaction handoff and the rise all keep
            // it, because the stream keeps running through them and the
            // mouth has to stay over the ground. Only the ragdoll is
            // out — there the joint drive owns the head. The same
            // capture/restore pair carries it: the base is taken after
            // the late pass (the rise's HeadLift included, so the two
            // add rather than accumulate) and EvaluateGraph restores it
            // before the graph writes the next frame.
            float vomitDown = registry != null &&
                              headBone != null &&
                              !ragdollPoseActive
                ? vomitPose.HeadDownDegrees
                : 0f;
            float vomitWeight = Mathf.Clamp01(
                vomitDown / HeroVomitRules.HeadDownDegrees);
            // The drunk head: the chin sinks, the head wanders and nods,
            // and it trails the body's lean — summed with the glance
            // under the same limits. Exactly still sober.
            IntoxicationHeadPose drunkHead = headFree
                ? headModel.Advance(
                    deltaTime,
                    intoxicationAmount,
                    lastModelRoll,
                    lastModelPitch)
                : IntoxicationHeadPose.None;
            if (!headFree)
            {
                headModel.Reset();
            }

            if (forcedDrunkHead.HasValue && headFree)
            {
                drunkHead = forcedDrunkHead.Value;
            }

            float weightTarget = allowed ? 1f : 0f;
            if (allowed)
            {
                PlayerAttentionRules.ResolveHeadAngles(
                    headBone.position,
                    actorFacingTransform.eulerAngles.y,
                    focus.Value,
                    out float targetYaw,
                    out float targetPitch);
                if (attentionWeight <= 0.001f)
                {
                    // A fresh glance starts on target instead of
                    // swinging in from wherever the head last looked.
                    attentionYaw = targetYaw;
                    attentionPitch = targetPitch;
                    attentionYawVelocity = 0f;
                    attentionPitchVelocity = 0f;
                }
                else if (deltaTime > 0f)
                {
                    attentionYaw = Mathf.SmoothDampAngle(
                        attentionYaw,
                        targetYaw,
                        ref attentionYawVelocity,
                        AttentionTurnSmoothTime * (1 + intoxicationAmount * .7f),
                        float.PositiveInfinity,
                        deltaTime);
                    attentionPitch = Mathf.SmoothDamp(
                        attentionPitch,
                        targetPitch,
                        ref attentionPitchVelocity,
                        AttentionTurnSmoothTime * (1 + intoxicationAmount * .7f),
                        float.PositiveInfinity,
                        deltaTime);
                }
            }

            if (deltaTime > 0f)
            {
                attentionWeight = Mathf.MoveTowards(
                    attentionWeight,
                    weightTarget,
                    deltaTime / (weightTarget > attentionWeight
                        ? AttentionBlendInSeconds * (1 + intoxicationAmount * .65f)
                        : AttentionBlendOutSeconds));
            }

            // The hiccup's jerk of the head: the chin comes up with the
            // chest, on the same shape. Nothing while the head is not his
            // to move.
            float hiccupHeadPitch = headFree
                ? nauseaPose.HiccupAmount *
                  PlayerNauseaRules.HiccupHeadPitchDegrees
                : 0f;
            if (attentionWeight <= 0.0001f &&
                drunkHead.IsNone &&
                hiccupHeadPitch <= 0.0001f &&
                vomitDown <= 0.0001f)
            {
                return;
            }

            // The glance's angles are in the rules' sense (yaw positive
            // right, pitch positive UP); the drunk head's pitch is
            // written chin-down, so it enters negated. They add before
            // the signs that map them onto the bones, under the glance's
            // own limits. The bout fades the glance's pitch out under it
            // (the weight itself keeps running, so the glance resumes
            // the moment the head comes back up) and its own chin-down
            // is added AFTER the clamp: inside it the drunk chin, already
            // near the limit, would eat the whole bout. Chin-down is a
            // negative pitch here, the same sense the drunk head enters.
            float yaw = Mathf.Clamp(
                attentionYaw * attentionWeight + drunkHead.YawDegrees,
                -PlayerAttentionRules.MaxHeadYawDegrees,
                PlayerAttentionRules.MaxHeadYawDegrees);
            float pitch = Mathf.Clamp(
                attentionPitch * attentionWeight * (1f - vomitWeight) -
                drunkHead.PitchDownDegrees +
                hiccupHeadPitch,
                -PlayerAttentionRules.MaxHeadDownPitchDegrees,
                PlayerAttentionRules.MaxHeadUpPitchDegrees);
            // The bout's chin-down travels beside the glance rather than
            // inside it: outside the clamp, and split between the neck
            // and the head by its own share, because a man being sick
            // bends his NECK - the glance's split (most of it in the
            // head) reads as a nod, not as a body folded over the ground.
            float vomitPitch = -vomitDown;
            float roll = Mathf.Clamp(
                drunkHead.RollDegrees,
                -DrunkHeadMaximumRollDegrees,
                DrunkHeadMaximumRollDegrees);
            yaw *= AttentionYawSign;
            pitch *= AttentionPitchSign;
            vomitPitch *= AttentionPitchSign;
            roll *= DrunkHeadRollSign;
            CaptureAttentionPoseBase();
            float leadShare = allowed ? .18f * (1f - attentionWeight) : 0f;
            if (neckBone != null)
            {
                neckBone.localRotation *= Quaternion.Euler(
                    pitch * AttentionNeckShare + vomitPitch * VomitNeckShare,
                    yaw * (AttentionNeckShare - leadShare),
                    roll * AttentionNeckShare);
            }

            if (headBone != null)
            {
                headBone.localRotation *= Quaternion.Euler(
                    pitch * AttentionHeadShare + vomitPitch * (1f - VomitNeckShare),
                    yaw * (AttentionHeadShare + leadShare),
                    roll * AttentionHeadShare);
            }
        }

        /// <summary>
        /// How much of the bout's chin-down the NECK takes; the head gets
        /// the rest. More than the glance gives the neck (0.38): being
        /// sick folds the neck over, and a head-heavy split reads as a
        /// nod at the floor rather than a body bent toward it.
        /// </summary>
        public const float VomitNeckShare = 0.55f;

        /// <summary>The head may tilt this far toward a shoulder.</summary>
        public const float DrunkHeadMaximumRollDegrees = 10f;

        /// <summary>
        /// Which way a positive roll about the neck and head bones' local
        /// forward tilts the head; pinned by the drunk-face probe, the
        /// way the pitch and yaw signs were.
        /// </summary>
        public const float DrunkHeadRollSign = 1f;

        private readonly IntoxicationHeadModel headModel =
            new IntoxicationHeadModel(HeadSeedSalt);
        private const int HeadSeedSalt = 0x4E0D;
        private float lastModelRoll;
        private float lastModelPitch;

        /// <summary>The drunk head's pose this frame, for probes.</summary>
        public IntoxicationHeadPose DrunkHeadPose => headModel.Pose;

        private IntoxicationHeadPose? forcedDrunkHead;

        /// <summary>A probe seam: pin the drunk head to a pose (null lets the model drive it again).</summary>
        internal void DebugForceDrunkHead(IntoxicationHeadPose? pose)
        {
            forcedDrunkHead = pose;
        }

        private void CaptureAttentionPoseBase()
        {
            attentionHeadBase = headBone != null
                ? headBone.localRotation
                : Quaternion.identity;
            attentionNeckBase = neckBone != null
                ? neckBone.localRotation
                : Quaternion.identity;
            attentionBaseCaptured = true;
        }

        private void RestoreAttentionPoseBase()
        {
            if (!attentionBaseCaptured)
            {
                return;
            }

            if (headBone != null)
            {
                headBone.localRotation = attentionHeadBase;
            }

            if (neckBone != null)
            {
                neckBone.localRotation = attentionNeckBase;
            }

            attentionBaseCaptured = false;
        }

        internal float FittingWeight
        {
            get => layer.FittingWeight;
            set => layer.FittingWeight = Mathf.Clamp01(value);
        }

        private void ApplyProceduralStatusPose(float deltaTime)
        {
            layer.Restore();
            bool enabled = registry != null &&
                           (!IsClipActive || MobileDrink) &&
                           !interactionHandoffLocked;
            if (!enabled)
            {
                ReleaseBalanceStep();
                ResetPoseFilters();
                layer.Apply(
                    Player3DProceduralLayerInput.Disabled,
                    deltaTime);
                return;
            }

            // A saving lunge can still succeed. Pull the hand clear of the lips
            // without releasing the object or committing a swallow during the reach.
            HandWithdrawal = Mathf.MoveTowards(HandWithdrawal, FightingFall ? 1f : 0f,
                deltaTime * (FightingFall ? 6f : 4f));
            SampleSupport(deltaTime);
            AdvanceTravelWeight(deltaTime);
            AdvanceGaitTransition(deltaTime);
            UpdateBalanceStep();

            // The ambient drunk idle: a slow pelvis/chest roll and spread
            // arms scaled by the status level, on the game clock so a
            // pinned test clock and the real game agree. The balance
            // model's lean (slice 3) lands on top of this additively.
            statusSwayPhase += Mathf.Max(0f, deltaTime) * 1.35f;
            float sway = Mathf.Sin(statusSwayPhase) *
                         intoxicationAmount * 5f;
            float stagger = Mathf.Cos(statusSwayPhase * 0.73f) *
                            intoxicationAmount;
            float lean = balanceLean * 13f;
            // Irreversible illness uses the same contact-aware body solve as the drink.
            // Cold sleeves, protected reaches and owned clips retain their hand targets.
            float decay = corruptionAppearance != null ? corruptionAppearance.Severity : 0f;
            float decayPose = decay * decay * (1f - fallAmount) *
                (1f - Mathf.Clamp01(balancePose.BraceWeight * balancePose.Weight));
            float decayTremor = Mathf.Sin(statusSwayPhase * 18.7f) * decayPose;

            // The balance model's lean lands on top: the pelvis rolls
            // toward the capture point, the chest counters a little so
            // the head stays nearer level.
            float modelWeight = balancePose.Weight;
            // The lean carries inertia: the pelvis follows the model's
            // centre of mass through a stiff, well-damped spring, so the
            // clamp letting go at the start of a topple reads as a body
            // continuing to tip, not as a jump to a new angle.
            float modelRoll = leanRollFilter.Advance(
                balancePose.LeanRollDegrees * modelWeight,
                deltaTime);
            float modelPitch = leanPitchFilter.Advance(
                balancePose.LeanPitchDegrees * modelWeight,
                deltaTime);
            // The hip strategy: the chest whips in the sense of the fall
            // the model is fighting, on its own spring.
            float torsoRoll = torsoRollFilter.Advance(
                balancePose.TorsoRollDegrees * modelWeight,
                deltaTime);
            float torsoPitch = torsoPitchFilter.Advance(
                balancePose.TorsoPitchDegrees * modelWeight,
                deltaTime);
            // Even one drink fully enables the balance model. Only a protective
            // brace or fall should take the body away from the hangover layer.
            float upright = (1f - fallAmount) * (1f - vomitPose.BraceWeight);
            float freeBody = upright * (1f - modelWeight);
            float symptomWeight = balancePose.Phase == BalancePhase.Toppling ? 0f :
                upright * (1f - balancePose.BraceWeight * modelWeight);
            float responsive = AlcoholMotionFree && !nauseaPose.Active &&
                !vomitPose.Active && !StreetHangover.Present && !GameSessionState.BlackoutPending ? symptomWeight : 0;
            AdvanceAlcoholPose(deltaTime, responsive);
            Vector3 travelReaction = TravelResponse * responsive;
            modelRoll += travelReaction.x * 5;
            modelPitch += travelReaction.y * 5;
            torsoPitch += headDip * .58f + coughPulse * 11 - flinch * 6 + fold * 14 + windedAfterFall * 7;
            float hangover = StreetHangover.Weight * symptomWeight;
            float wince = Mathf.Sin(StreetHangover.StepPulse * Mathf.PI);
            float strain = StreetHangover.Strain;
            float painWeight = CanHoldTemple ? symptomWeight : 0f;
            float ache = StreetHangover.VisualPressure * painWeight;
            float brace = StreetHangover.MigraineBrace * painWeight;
            float migraine = StreetHangover.MigraineFold * painWeight;
            float handAtTemple = StreetHangover.TempleHold * painWeight;
            float heavy = 1f - StreetHangover.Age / 60f;
            torsoPitch += hangover * (4f + 4f * heavy + 10f * strain + 6f * wince) + 2.4f * ache;
            torsoRoll += hangover * (2.5f * strain + 3f * wince);
            float exhale = StreetHangover.ReliefExhale * symptomWeight;
            torsoPitch += 34f * migraine + 5f * brace - 4f * exhale;
            modelPitch += 12f * migraine;
            torsoRoll -= 12f * migraine;
            var blackout = BlackoutPose;
            modelRoll += blackout.Lean * 19f;
            torsoRoll += blackout.Lean * 8f;
            modelPitch += blackout.Buckle * 15f;
            torsoPitch += blackout.Buckle * 16f;
            modelPitch += RoadBrace.z * 14f;
            modelRoll -= RoadBrace.x * 14f;
            lastModelRoll = modelRoll + torsoRoll;
            lastModelPitch = modelPitch + torsoPitch;

            // The arms go OUT, tightrope fashion: the status level spreads
            // them, the model's reaction throws them wider as the stagger
            // gets worse, a share of the spread is a raise to the front,
            // the arm away from the lean rises higher than the one over
            // it, and the ambient stagger hunts them forward and back
            // against each other. A hand reaching for a wall gives its
            // spread back as the reach takes hold, so the IK blends from
            // a hanging arm and not from a flung one. Every term is
            // exactly zero sober.
            float armSpread = intoxicationAmount * intoxicationAmount *
                              IntoxicationArmSpreadDegrees +
                              balancePose.ArmReaction * modelWeight *
                              BalanceArmReactionDegrees;
            // Only the model's roll steers the asymmetry: it is already
            // weight-gated, whereas the legacy scalar lean is not tied to
            // the status at all.
            float armLean = modelRoll * BalanceArmLeanCoupling +
                            torsoRoll * TorsoArmLeanCoupling;
            float armForward = armSpread * ArmForwardRaiseFraction +
                               Mathf.Abs(torsoPitch) * TorsoArmForwardCoupling;
            float armHunt = stagger * IntoxicationArmHuntDegrees;
            // The cold mask owns a closed hand-to-shoulder contact. Fade the
            // ambient arm spread out as it takes hold; protective reaches
            // release the mask and recover the ordinary balance pose.
            armSpread += blackout.Catch * 24f;
            armForward += blackout.Buckle * 21f;
            armSpread += RoadBrace.magnitude * 22f;
            armSpread *= 1f - coldArmWeight;
            armLean *= 1f - coldArmWeight;
            armForward *= 1f - coldArmWeight;
            armHunt *= 1f - coldArmWeight;
            float armFloor = armSpread * MinimumArmSpreadFraction;
            float leftArmOutward = Mathf.Clamp(
                armSpread + armLean,
                armFloor,
                MaximumArmOutwardDegrees);
            float rightArmOutward = Mathf.Clamp(
                armSpread - armLean,
                armFloor,
                MaximumArmOutwardDegrees);
            float leftArmForward = armForward + armHunt;
            float rightArmForward = armForward - armHunt + 17f * migraine;
            leftArmForward += decayTremor * 1.4f * (1f - coldArmWeight);
            rightArmForward -= decayTremor * 1.1f * (1f - coldArmWeight);
            PlayerWallReachPose wallReach = balancePose.WallReach;
            float leftContact = balancePose.SurfaceHand(false).Weight;
            float rightContact = balancePose.SurfaceHand(true).Weight;
            if (!wallReach.Surface && wallReach.Active)
            {
                if (wallReach.RightHand) rightContact = wallReach.Weight;
                else leftContact = wallReach.Weight;
            }
            float leftSwing = 1f - Mathf.Max(leftContact * modelWeight, handAtTemple);
            float rightSwing = 1f - rightContact * modelWeight;
            leftArmOutward *= leftSwing;
            leftArmForward *= leftSwing;
            rightArmOutward *= rightSwing;
            rightArmForward *= rightSwing;

            // A hand going out for the ground gives its swing back as the
            // brace takes hold, the wall hand's rule, so the IK blends
            // from a hanging arm and not from a flung one.
            float braceWeight = balancePose.BraceWeight * modelWeight;
            if (braceWeight > 0f)
            {
                if (balancePose.LeftBrace.Active)
                {
                    float free = 1f - balancePose.LeftBrace.Weight * modelWeight;
                    leftArmOutward *= free;
                    leftArmForward *= free;
                }

                if (balancePose.RightBrace.Active)
                {
                    float free = 1f - balancePose.RightBrace.Weight * modelWeight;
                    rightArmOutward *= free;
                    rightArmForward *= free;
                }
            }

            // The hand going up to the mouth gives its swing back the same
            // way, so the reach blends from a hanging arm. Its weight is
            // blended by the nausea model on the calendar clock; the swing
            // it takes over is on the game clock like every other arm term.
            float handToMouth = Mathf.Max(nauseaPose.HandWeight, vomitPose.WipeWeight);
            if (handToMouth > 0f)
            {
                rightArmOutward *= 1f - handToMouth;
                rightArmForward *= 1f - handToMouth;
            }

            // Doubled over being sick, both hands go to the knees and
            // the drunk spread gives way under them the same way. Only
            // while he stands: a man walking through a bout keeps his
            // arms for the walk. The knee targets themselves are built
            // below, after the balance brace has had first claim.
            float vomitBrace = vomitPose.BraceWeight *
                               (1f - Mathf.Clamp01(locomotionBlend));
            if (vomitBrace > 0f)
            {
                leftArmOutward *= 1f - vomitBrace;
                leftArmForward *= 1f - vomitBrace;
                rightArmOutward *= 1f - vomitBrace;
                rightArmForward *= 1f - vomitBrace;
            }

            // The arms have mass: each angle is chased through an
            // under-damped spring, so a reaction the model throws at them
            // arrives late, flies past and swings back — the windmill —
            // instead of the hands teleporting to the new angle.
            leftArmOutward = leftArmOutwardFilter.Advance(leftArmOutward, deltaTime);
            leftArmForward = leftArmForwardFilter.Advance(leftArmForward, deltaTime);
            rightArmOutward = rightArmOutwardFilter.Advance(rightArmOutward, deltaTime);
            rightArmForward = rightArmForwardFilter.Advance(rightArmForward, deltaTime);

            // The transition lives above the loaded gait. Upper-body owners
            // keep their contacts while the shared boot phase keeps advancing.
            float transitionFreedom = (1f - Mathf.Clamp01(modelWeight)) *
                (1f - Mathf.Max(carryWeight, equipmentWeight)) *
                (1f - Mathf.Max(handToMouth, vomitBrace)) * (1f - SnowBlend);
            float transitionPitch = 5.5f * gaitTransitionTorso.Value * transitionFreedom * (1f - coldBodyWeight);
            float transitionArms = gaitTransitionArms.Value * transitionFreedom * (1f - coldArmWeight);
            if (Mathf.Abs(transitionArms) > SecondOrderFilter.SnapEpsilon)
            {
                float phase = NormalizedGaitCycle(walkPlayable, walkBinding);
                float swing = 5f * Mathf.Cos((phase - .02f) * (2f * Mathf.PI)) * transitionArms;
                float spread = 2f * Mathf.Abs(transitionArms);
                leftArmForward -= swing;
                rightArmForward += swing;
                leftArmOutward += spread;
                rightArmOutward += spread;
            }

            float armFreedom = (1f - coldArmWeight) * (1f - Mathf.Max(carryWeight, equipmentWeight)) *
                (1f - handToMouth) * (combatGripOwner == null ? 1f : 0f);
            float freeArms = freeBody * armFreedom;
            float symptomArms = symptomWeight * armFreedom;
            float freeRight = symptomArms * (1f - rightContact);
            float tremor = freeRight * StreetHangover.HandWeight * (0.55f + .45f * heavy) *
                Mathf.Sin(statusSwayPhase * 28f);
            if (StreetHangover.NeedsDrink && rightContact <= 0f && freeRight > .95f && locomotionBlend < MotionThreshold &&
                GameSessionState.EquippedDrinkItem == InventoryItemId.None && !scopedPresentationFrozen)
            {
                // Once in a quiet interval the thumb holds the curled fingers still.
                float curl = Mathf.SmoothStep(0f, 1f, (Mathf.Sin(statusSwayPhase * .74f) - .55f) * 3f);
                if (curl > .001f)
                {
                    if (hangoverHand == null) hangoverHand = registry.GetComponent<NpcHandPose>();
                    idleGripCaptured = hangoverHand != null && hangoverHand.TryCaptureGrip(this, false, NpcHandGripKind.Cylindrical);
                    if (idleGripCaptured) hangoverHand.SetOwnedGrip(this, false, .47f * curl, .82f * curl);
                }
            }
            rightArmForward += tremor * 2.3f;
            rightArmOutward += tremor * .9f;
            leftArmForward += symptomArms * leftSwing * hangover * (strain * 15f + wince * 9f);

            // Heavy knees come from lowering the pelvis while both boots
            // are held by the leg solve, so they bend anatomically and
            // asymmetrically when the feet stand on different heights.
            float crouch = crouchFilter.Advance(
                intoxicationAmount * IntoxicationCrouchMetres + fold * .072f + windedAfterFall * .023f +
                balancePose.CrouchMetres * modelWeight +
                vomitPose.CrouchMetres + blackout.Buckle * .21f + .175f * migraine,
                deltaTime);

            // The bout's hands on the knees. The balance model's brace
            // (a hand going out for the ground he is falling toward) has
            // first claim on an arm; the knee takes the other.
            PlayerArmReachPose leftReach =
                modelWeight > 0f && balancePose.LeftBrace.Active
                    ? balancePose.LeftBrace
                    : BuildVomitKneeReach(false, vomitBrace);
            PlayerArmReachPose rightReach =
                modelWeight > 0f && balancePose.RightBrace.Active
                    ? balancePose.RightBrace
                    : BuildVomitKneeReach(true, vomitBrace);

            float browWeight = !leftReach.Active && leftContact <= 0f
                ? Mathf.Max(HangoverGlare * symptomArms, WatchGlare * freeArms) * painWeight * (1f - handAtTemple) : 0f;
            if (browWeight <= 0f && !leftReach.Active && symptomArms > .01f &&
                strain * hangover > .02f && leftContact <= 0f && handAtTemple <= 0f)
            {
                Transform facing = actorFacingTransform != null ? actorFacingTransform : transform;
                Vector3 ribs = registry.Anchors.Chest.position + facing.forward * .14f -
                    facing.right * .11f - Vector3.up * .12f;
                leftReach = new PlayerArmReachPose(true, false, ribs, -facing.forward,
                    strain * hangover * symptomArms, .12f, .04f);
            }

            // The drunk walk: the boots land wide, long or short and
            // turned out, the swinging one comes up higher, and the
            // pelvis rolls over the wide stance. Gated by the model's
            // weight like the rest of its pose.
            PlayerDrunkGaitPose gait = balancePose.Gait;
            // Only the unweighted boot swings out to catch him. The solver keeps a
            // planted boot and any model-owned corrective step on their live support.
            // Share the existing exhale phase with the cold breath effect.
            // Retain exact upper-body contacts during protected poses.
            float rest = combatGripOwner != null || leftReach.Active || rightReach.Active || balancePose.WallReach.Active ||
                browWeight > 0f ||
                handToMouth > 0f || !nauseaPose.IsNone || !vomitPose.IsNone ? 0f :
                freeBody * (1f - runBlend) * (1f - Mathf.Clamp01(blackout.Buckle + hangover));
            float tired = Mathf.InverseLerp(35f, PlayerNeedsRules.MaximumLevel, GameSessionState.FatigueLevel);
            float shoulderLead = 0f, supportBreath = 0f;
            if (!wallReach.Active && BackRest > 0 && AlcoholMotionFree && SurfaceContactAllowed)
            {
                float breath = AlcoholMotion.Excess * BackRest * Mathf.Sin(statusSwayPhase * 2.3f);
                torsoPitch -= BackRest * 9f + 1.5f * breath;
                crouch += .025f * BackRest;
                supportBreath = 3.5f * breath;
            }
            if (wallReach.Surface)
            {
                // Weight travels through the near shoulder. A frontal catch
                // loads both knees, a low rail draws the ribs over one hip.
                float effort = wallReach.Pressure * (1f + .25f * intoxicationAmount + .18f * tired);
                bool front = wallReach.Gesture == SurfaceGesture.Brace ||
                    wallReach.Gesture == SurfaceGesture.Catch && actorFacingTransform &&
                    Vector3.Dot(actorFacingTransform.forward, wallReach.WorldNormal) < -.68f;
                bool rail = wallReach.Gesture == SurfaceGesture.Rail;
                float side = wallReach.RightHand ? 1f : -1f;
                float low = rail ? Mathf.InverseLerp(1.15f, .72f,
                    wallReach.WorldPosition.y - actorFacingTransform.position.y) : 0f;
                torsoRoll += (front ? 0f : side * (7f + 5f * low)) * effort;
                torsoPitch += (front ? 9f : 3f + 12f * low) * effort;
                crouch += (front ? .041f : .009f + .04f * low) * effort;
                if (!front) shoulderLead = side * (rail ? 4f : 8f) * wallReach.Weight;
                if (intoxicationAmount > .6f && planarSpeed < .25f && AlcoholMotionFree)
                {
                    float leaning = AlcoholMotion.Smooth(.6f, 1f, intoxicationAmount) * effort;
                    float breath = AlcoholMotion.Excess * leaning * Mathf.Sin(statusSwayPhase * 2.3f);
                    if (!rail && !front) torsoRoll += side * 6f * leaning;
                    torsoPitch += 4f * leaning + 2.5f * breath;
                    supportBreath = 3.5f * breath;
                }
            }
            var pass = streetMotor ? streetMotor.Passing : null;
            if (pass == null || pass.Weight <= 0f || !pass.Partner || !SurfaceContactAllowed ||
                balancePose.BraceWeight > 0f || wallReach.Gesture is SurfaceGesture.Catch or SurfaceGesture.Brace ||
                leftReach.Active || rightReach.Active || equipmentPoseOwner != null)
                pass = null;
            float stepAside = 0f;
            if (pass != null)
            {
                float near = pass.RightHand ? 1f : -1f;
                stepAside = pass.Step;
                // Turn the exposed shoulder away and lean into the outside
                // step. At contact the other knee catches the forward load.
                shoulderLead += near * (pass.Reach * 22f - (pass.Tight ? 28f : 17f) * pass.Tuck);
                torsoRoll += stepAside * (7f + 5f * runBlend) - near * pass.Impact * 7f;
                torsoPitch += pass.Impact * 12f + pass.Tuck * 3f;
                crouch += .048f * pass.Impact + .018f * Mathf.Abs(stepAside);
                rest *= 1f - pass.Weight;
            }
            float motionFreedom = rest * freeArms * (1f - coldBodyWeight) * (1f - Mathf.Clamp01(ache + migraine));
            AdvanceLifeMotion(deltaTime, motionFreedom, tired, decay);
            restHeadContact = false;
            if (pass == null && !balancePose.WallReach.Active && !StreetHangover.Present && browWeight <= 0f)
                PlaceRestHands(ref leftReach, ref rightReach);
            float impact = freeBody * landingPulse;
            crouch += .115f * impact + restDip;
            modelPitch += 5f * impact + restPitch;
            float winded = motionFreedom * recoveryBreath * Mathf.InverseLerp(2.7f, .25f, planarSpeed);
            float breathBend = winded * (12f - 7f * inhale);
            torsoPitch += 8f * impact + motionFreedom * gradePitch + restBend + breathBend;
            crouch += winded * (.021f - .011f * inhale);
            // Keep the relaxed arms hanging as the ribs fold forward.
            leftArmForward += .8f * breathBend;
            rightArmForward += .8f * breathBend;
            leftArmOutward += 4f * winded;
            rightArmOutward += 4f * winded;
            float pendulum = Mathf.Cos(contactPhase * (2f * Mathf.PI)) * locomotionBlend *
                (tired * 3f + decay * 5f) * freeArms;
            leftArmForward += pendulum + 9f * impact * freeArms;
            rightArmForward += -pendulum + 9f * impact * freeArms;
            float exhaling = coldBodyWeight * coldModel.ExhaleEnvelope01;
            float strainPitch = rest * (2.6f * tired + 1.2f * coldBodyWeight + .65f * exhaling +
                (.32f + .22f * decay) * Mathf.Lerp(Mathf.Sin(statusSwayPhase * 1.26f), 0f, coldBodyWeight));
            if (stairDose > 0f && StreetActive)
            {
                // The shoulders recover after the loaded hip. At rest the
                // slow status clock carries the residual search for balance.
                float lag = Mathf.Cos(contactPhase * (2f * Mathf.PI) - .9f);
                float effort = stairDose * symptomWeight;
                float shift = effort * (Mathf.Sin(statusSwayPhase * 1.43f) * 3f +
                    lag * (matcher.OnStairs ? 4f + 2f * stairRun : 0f));
                sway += shift;
                torsoRoll -= shift * .84f;
                if (matcher.OnStairs)
                {
                    float catchWeight = .5f + .5f * Mathf.Cos(4f * Mathf.PI * contactPhase - .95f);
                    torsoPitch += effort * (stairDirection > 0f ? 3f + 4f * catchWeight :
                        (1f - 1.6f * catchWeight) * (4f + 6f * stairRun));
                    crouch += effort * catchWeight * .019f;
                }
                if (!leftReach.Active) leftArmForward -= shift * 1.7f * armFreedom * leftSwing;
                if (!rightReach.Active) rightArmForward += shift * 1.7f * armFreedom * rightSwing;
            }
            Vector2 catchStep = new Vector2(.16f, -.09f) * blackout.Catch;
            Vector2 leftCatch = blackout.Lean < 0f ? new Vector2(-catchStep.x, catchStep.y) * (1f - footPlantLeft) : Vector2.zero;
            Vector2 rightCatch = blackout.Lean > 0f ? catchStep * (1f - footPlantRight) : Vector2.zero;
            if (StairTravel && matcher.Descending && balancePose.Step.Phase != BalanceStepPhase.None)
            {
                // Support samples this lateral recovery only at touchdown.
                // The next riser still determines the length of the step.
                var step = balancePose.Step;
                float catchWidth = Mathf.Clamp(step.ToLocal.x - step.FromLocal.x, -.085f, .085f) * modelWeight;
                if (step.Side == FootSide.Left) leftCatch.x += catchWidth;
                else rightCatch.x += catchWidth;
            }
            if (pass != null)
            {
                // Only the swinging boot changes course.
                Vector2 step = new Vector2(.115f * stepAside, -.055f * pass.Impact);
                leftCatch += step * (1f - footPlantLeft);
                rightCatch += step * (1f - footPlantRight);
            }
            // Keep the arm springs running while a hand is busy. Only its
            // contribution fades, so the free arm follows the same lean throughout.
            var heldDrink = (scopedClipOwner ?? carryPoseOwner) as PlayerVodkaBottleController;
            var smoke = equipmentPoseOwner as PlayerStreetSmokingController;
            if (heldDrink != null || smoke != null)
            {
                float freeLeft = 1f - (heldDrink != null ? heldDrink.LeftHandContact : smoke.LeftHandContact);
                leftArmForward *= freeLeft;
                leftArmOutward *= freeLeft;
                rightArmForward = rightArmOutward = 0f;
            }

            float coverMouth = 0;
            if ((windedAfterFall > 0 || coughPulse > 0 || afterSip > 0) && pass == null && !balancePose.WallReach.Active &&
                browWeight <= 0 && handAtTemple <= 0)
                ApplyImpactReach(ref leftReach, ref rightReach, ref handAtTemple, ref coverMouth);
            float catchArms = responsive * (1f - coldArmWeight) * (1f - Mathf.Max(carryWeight, equipmentWeight)) *
                (1f - handToMouth) * (Mathf.Abs(travelReaction.x) * 6 +
                Mathf.Abs(travelReaction.y) * 4 + GameSessionState.DrinkingCourse.Fresh * intoxicationAmount * 5);
            if (!leftReach.Active && leftContact <= 0) leftArmOutward += catchArms;
            if (!rightReach.Active && rightContact <= 0) rightArmOutward += catchArms;
            // The fitting blends with the doors and uses the same planted idle
            // and hand ownership as free movement. No offsets survive a restore.
            float fitting = FittingWeight * freeArms;
            float breathLift = 0f, fittingShift = 0f;
            if (fitting > .001f)
            {
                float inhale = Mathf.Sin(statusSwayPhase * 1.16f);
                fittingShift = (1.85f + .36f * Mathf.Sin(statusSwayPhase * .53f)) * fitting;
                torsoPitch += (1.1f - .55f * inhale) * fitting;
                breathLift = (.55f * inhale - 1.15f) * fitting;
                leftArmForward += 2.8f * fitting;
                rightArmForward += 1.3f * fitting;
                if (hangoverHand && hangoverHand.isActiveAndEnabled)
                {
                    hangoverHand.SurfaceCurl(true, .18f * fitting);
                    hangoverHand.SurfaceCurl(false, .23f * fitting);
                }
            }
            layer.Apply(
                new Player3DProceduralLayerInput(
                    true,
                    lean + sway + modelRoll + gait.PelvisRollDegrees * modelWeight + restShift + fittingShift + 3f * stepAside,
                    (lean * -0.42f) + (sway * 0.55f) +
                    (modelRoll * BalanceChestCounterRoll) +
                    torsoRoll + travelRoll - (restShift + fittingShift) * .65f + decayPose * 2f + decayTremor * .22f,
                    modelPitch,
                    leftArmOutward,
                    leftArmForward,
                    rightArmOutward,
                    rightArmForward,
                    crouch,
                    footPlantLeft,
                    footPlantRight,
                    StairTravel ? stairRun : runBlend,
                    hasAuthoredRunClip,
                    forwardGaitDominant || restFootTurn != 0f,
                    wallReach.Surface ? default : wallReach,
                    // The hiccup snaps the chest BACK: a negative forward
                    // pitch on top of the hip strategy's own. The bout
                    // folds it FORWARD: doubled over, and jerked further
                    // with every heave and every push of the pump.
                    torsoPitch + travelPitch + transitionPitch + strainPitch + decayPose * 24f -
                    nauseaPose.HiccupAmount *
                    PlayerNauseaRules.HiccupChestPitchDegrees +
                    vomitPose.TorsoPitchDegrees,
                    leftReach,
                    rightReach,
                    gait.LeftFootOffsetLocal * modelWeight + leftCatch,
                    gait.RightFootOffsetLocal * modelWeight + rightCatch,
                    gait.LeftFootYawDegrees * modelWeight + restFootTurn + stepAside * 13f * (1f - footPlantLeft),
                    gait.RightFootYawDegrees * modelWeight + stepAside * 13f * (1f - footPlantRight),
                    gait.LeftFootLift * modelWeight + SwingLift(0f),
                    gait.RightFootLift * modelWeight + SwingLift(.5f),
                    handToMouth,
                    gaitElbowFlexDegrees: 13f * transitionArms + 6f * fitting,
                    gaitHeadLiftDegrees: restNod - 2f * fitting - headDip - 6 * coughPulse + 5 * flinch + 4f * winded + streetWeight * dynamics.HeadPitch + .6f * transitionPitch + 3f * exhale - blackout.Buckle * 11f -
                        rest * (1.6f * tired + 1.2f * decay + .75f * exhaling) -
                        13f * migraine - 8f * brace -
                        14f * Mathf.Max(0f, -balancePose.FallAxisLocal.y) * balancePose.BraceWeight * modelWeight,
                    turnLagDegrees: travelReaction.z * 4 + blackout.TurnLag * 14f + pivotLag * motionFreedom + shoulderLead,
                    templeWeight: handAtTemple, browWeight: browWeight,
                    shoulderBrace: Mathf.Max(.2f * ache, Mathf.Max(brace, .54f * migraine)),
                    glareSide: WatchGlare > HangoverGlare ? WatchGlareSide : HangoverGlareSide,
                    shoulderLift: shoulderLift + breathLift + supportBreath + 5f * (flinch + coughPulse), wristFollow: wristFollow,
                    neckRoll: neckRoll - 1.4f * fitting, eyeLead: eyeLead + (pass?.Look ?? 0f), restYaw: restYaw),
                deltaTime);
            if (coverMouth > 0) layer.CoverMouthAfterSip(coverMouth);
            // Follow the final planted pelvis, including the drop on a stair.
            ApplyPocketWalk(deltaTime, freeArms, leftReach.Active || rightReach.Active || coverMouth > 0, decayPose, pass);
            if (pass != null)
            {
                if (browWeight <= 0f && (pass.Tight || !pass.RightHand) && SurfaceHandFree(false) && !balancePose.SurfaceHand(false).Active)
                    layer.PlacePassingHand(true, pass);
                if ((pass.Tight || pass.RightHand) && SurfaceHandFree(true) && !balancePose.SurfaceHand(true).Active)
                    layer.PlacePassingHand(false, pass);
            }
            if (wallReach.Surface)
            {
                PlaceBalancePalm(wallReach);
                PlaceBalancePalm(balancePose.SecondReach);
            }
        }

        /// <summary>
        /// A palm braced on the thigh just above the knee for the bout of
        /// vomiting, at the brace's weight. The knee itself (the rise's
        /// target, on the shin bone's head) is out of an arm's reach with
        /// the torso folded twenty-odd degrees — the shoulder stays a
        /// good ninety centimetres above it — and an IK pulled past its
        /// reach read as arms hanging forward. Just over halfway down the
        /// thigh from the hip, a little ahead of the bone so the hand
        /// sits on the front of the leg, the arm reaches it straight and
        /// the body reads as propped on its legs. None with no weight or
        /// no shin.
        /// </summary>
        private PlayerArmReachPose BuildVomitKneeReach(bool rightHand, float weight)
        {
            Transform shin = rightHand ? rightShinBone : leftShinBone;
            if (shin == null || weight <= 0.0001f)
            {
                return PlayerArmReachPose.None;
            }

            Vector3 knee = shin.position;
            Vector3 hip = shin.parent != null
                ? shin.parent.position
                : knee + Vector3.up * 0.4f;
            Vector3 forward = actorFacingTransform != null
                ? actorFacingTransform.forward
                : transform.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude > 0.0001f)
            {
                forward.Normalize();
            }

            Vector3 palm = Vector3.Lerp(hip, knee, VomitBraceThighFraction) +
                           forward * VomitBraceForwardMetres +
                           Vector3.up * RiseKneeHandLift;
            return new PlayerArmReachPose(
                true,
                rightHand,
                palm,
                Vector3.up,
                weight,
                0.15f,
                0.05f);
        }

        /// <summary>How far down the thigh, hip to knee, the braced palm sits.</summary>
        public const float VomitBraceThighFraction = 0.55f;

        /// <summary>The palm sits this far ahead of the thigh bone: on the front of the leg.</summary>
        public const float VomitBraceForwardMetres = 0.05f;

        /// <summary>
        /// The rise's late pass: the rise model's hero-frame targets are
        /// turned into world contacts — each palm on the floor the probe
        /// finds ahead of its shoulder (or on the knee), the lead boot on
        /// the floor where it steps — and the layer draws them on top of
        /// the Rise clip.
        /// </summary>
        private void ApplyRisePose(float deltaTime)
        {
            layer.Restore();
            if (registry == null || actorFacingTransform == null)
            {
                layer.ApplyRise(Player3DRiseLayerInput.Disabled, deltaTime);
                return;
            }

            Vector3 forward = actorFacingTransform.forward;
            forward.y = 0f;
            forward = forward.sqrMagnitude > 0.0001f
                ? forward.normalized
                : Vector3.forward;
            Vector3 right = Vector3.Cross(Vector3.up, forward);

            if (risePose.Stage == PlayerRiseStage.Crawling)
            {
                ApplyCrawlPose(deltaTime, right, forward);
                return;
            }

            ResetCrawlContacts();
            PlayerArmReachPose leftHand = RiseHandTarget(
                false,
                risePose.LeftHandWeight,
                risePose.LeftHandOffsetLocal,
                risePose.LeftHandLift,
                right,
                forward);
            PlayerArmReachPose rightHand = RiseHandTarget(
                true,
                risePose.RightHandWeight,
                risePose.RightHandOffsetLocal,
                risePose.RightHandLift,
                right,
                forward);
            PlayerRiseStepPose step = risePose.Step;
            Vector3 stepWorld = Vector3.zero;
            if (step.Active)
            {
                stepWorld = actorFacingTransform.position +
                            right * step.TargetLocal.x +
                            forward * step.TargetLocal.y;
                stepWorld.y = ProbeRiseFloor(stepWorld, out _);
            }

            // Adapt the authored support to the actual floor: lower the
            // hips until the resting knee reaches its probed contact.
            float supportDrop = RestingKneeDrop();
            if (hasLandingFeet && risePose.Route == PlayerRiseRoute.Seated)
                supportDrop = Mathf.Max(supportDrop, SeatedSupportDrop());
            layer.ApplyRise(
                new Player3DRiseLayerInput(
                    true,
                    leftHand,
                    rightHand,
                    step.Active,
                    step.Side,
                    stepWorld,
                    step.Lift,
                    step.Weight,
                    risePose.PelvisOffsetMetres - supportDrop,
                    risePose.PelvisRollDegrees,
                    risePose.PelvisPitchDegrees,
                    risePose.HeadLiftDegrees,
                    risePose.LegsWeight,
                    floorSupport: PalmSupportWeight(),
                    thighSide: risePose.KneeSide,
                    handOnThigh: risePose.HandOnKneeWeight, headHold: risePose.HeadHold),
                deltaTime);
            if (WakePoppy != null && WakePoppy.Posing)
                layer.ApplyWakePoppy(WakePoppy, right, forward);
        }

        private float PalmSupportWeight()
        {
            if (risePose.Route != PlayerRiseRoute.AllFours) return 0f;
            switch (risePose.Stage)
            {
                case PlayerRiseStage.Stirring: return hasLandingFeet ? 1f : 0f;
                case PlayerRiseStage.PushingUp: return hasLandingFeet ? 1f : Mathf.SmoothStep(0f, 1f, risePose.StageProgress);
                case PlayerRiseStage.Kneeling: return 1f - risePose.HandOnKneeWeight;
                default: return 0f;
            }
        }

        /// <summary>
        /// How far the hips must come down for the knee that rests on the
        /// floor to reach it, in the stages where a knee rests: both while
        /// he pushes up onto all fours, the trailing one through the
        /// half-kneel, fading out as the standing leg solve takes over.
        /// </summary>
        private float RestingKneeDrop()
        {
            float weight;
            bool left;
            bool rightSide;
            switch (risePose.Stage)
            {
                case PlayerRiseStage.Stirring when hasLandingFeet && risePose.Route == PlayerRiseRoute.AllFours:
                case PlayerRiseStage.PushingUp:
                    weight = hasLandingFeet ? 1f : Mathf.Clamp01((risePose.StageProgress - 0.3f) / 0.7f);
                    left = true;
                    rightSide = true;
                    break;
                case PlayerRiseStage.Kneeling:
                    weight = risePose.Route == PlayerRiseRoute.Seated
                        ? Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((risePose.StageProgress - 0.4f) / 0.6f))
                        : 1f;
                    left = risePose.KneeSide != FootSide.Left;
                    rightSide = risePose.KneeSide != FootSide.Right;
                    break;
                case PlayerRiseStage.Standing:
                    weight = 1f - risePose.LegsWeight;
                    left = risePose.KneeSide != FootSide.Left;
                    rightSide = risePose.KneeSide != FootSide.Right;
                    break;
                default:
                    return 0f;
            }

            if (weight <= 0.0001f)
            {
                return 0f;
            }

            float drop = float.PositiveInfinity;
            if (left && leftShinBone != null)
            {
                drop = Mathf.Min(drop, KneeHeightAboveRest(leftShinBone));
            }

            if (rightSide && rightShinBone != null)
            {
                drop = Mathf.Min(drop, KneeHeightAboveRest(rightShinBone));
            }

            return float.IsPositiveInfinity(drop) ? 0f : Mathf.Max(0f, drop) * weight;
        }

        private float KneeHeightAboveRest(Transform knee)
        {
            float floor = ProbeRiseFloor(knee.position, out _);
            return knee.position.y - floor - PlayerRiseRules.CrawlKneeClearanceMetres;
        }

        private float SeatedSupportDrop()
        {
            float weight;
            switch (risePose.Stage)
            {
                case PlayerRiseStage.Stirring:
                case PlayerRiseStage.SittingUp:
                case PlayerRiseStage.Seated:
                    weight = 1f;
                    break;
                case PlayerRiseStage.Kneeling:
                case PlayerRiseStage.SeatedToCrawl:
                    weight = 1f - Mathf.SmoothStep(0f, 1f, risePose.StageProgress * 3f);
                    break;
                case PlayerRiseStage.CrawlToSeat:
                    weight = Mathf.SmoothStep(0f, 1f, (risePose.StageProgress - .66f) * 3f);
                    break;
                default:
                    return 0f;
            }
            var anchors = registry.Anchors;
            Vector3 pelvis = anchors.Pelvis.position;
            float upright = (anchors.Chest.position - pelvis).normalized.y;
            float clearance = Mathf.Lerp(PlayerCharacterDimensions.SupinePelvisSupportOffset,
                PlayerCharacterDimensions.SeatedPelvisSupportOffset, upright);
            return weight * Mathf.Max(0f, pelvis.y - ProbeRiseFloor(pelvis, out _) - clearance);
        }

        /// <summary>One contact of the crawl: where it holds the floor, and whether it was swinging last frame.</summary>
        private struct CrawlContact
        {
            public Vector3 World;
            public bool Valid;
            public bool WasSwinging;
        }

        private const int CrawlLeftHand = 0;
        private const int CrawlRightHand = 1;
        private const int CrawlLeftKnee = 2;
        private const int CrawlRightKnee = 3;
        private readonly CrawlContact[] crawlContacts = new CrawlContact[4];
        private float crawlHipDrop;

        private void ResetCrawlContacts()
        {
            for (int index = 0; index < crawlContacts.Length; index++)
            {
                crawlContacts[index] = default;
            }

            crawlHipDrop = 0f;
        }

        /// <summary>
        /// How far the hips must come down for an arm to reach a hand
        /// spot: the shoulder must be no further from it than the arm is
        /// long (a hair under, so the elbow keeps a bend).
        /// </summary>
        private static float HandHipDrop(Transform upper, Transform forearm, Transform hand, Vector3 handPoint)
        {
            if (upper == null || forearm == null || hand == null)
            {
                return 0f;
            }

            float length = LimbTwoBoneIk.ChainLength(upper, forearm, hand) * 0.96f;
            Vector3 planar = handPoint - upper.position;
            planar.y = 0f;
            float reach = Mathf.Min(planar.magnitude, length * 0.98f);
            float allowed = Mathf.Sqrt(Mathf.Max(0f, length * length - reach * reach));
            float needed = upper.position.y - handPoint.y;
            return Mathf.Max(0f, needed - allowed);
        }

        /// <summary>
        /// The crawl: each hand and knee is a contact planted in the WORLD
        /// — it holds its spot while the body crawls over it — and, when
        /// its turn comes, swings in an arc to its next spot a reach ahead
        /// of its shoulder or hip and plants there. The hips come down so
        /// the planted knee rests on the floor; the thighs are aimed at
        /// the knees and the shins trail flat behind.
        /// </summary>
        private void ApplyCrawlPose(float deltaTime, Vector3 right, Vector3 forward)
        {
            Vector3 leftHandPoint = CrawlLimbTarget(
                CrawlLeftHand,
                risePose.LeftHandCrawl,
                leftUpperArmBone,
                registry.Anchors.LeftGrip != null ? registry.Anchors.LeftGrip.position : leftUpperArmBone.position,
                new Vector2(-PlayerRiseRules.CrawlHandSideMetres, PlayerRiseRules.CrawlHandReachMetres),
                PlayerRiseRules.CrawlHandLiftMetres,
                0f,
                right,
                forward,
                out Vector3 leftNormal);
            Vector3 rightHandPoint = CrawlLimbTarget(
                CrawlRightHand,
                risePose.RightHandCrawl,
                rightUpperArmBone,
                registry.Anchors.RightGrip != null ? registry.Anchors.RightGrip.position : rightUpperArmBone.position,
                new Vector2(PlayerRiseRules.CrawlHandSideMetres, PlayerRiseRules.CrawlHandReachMetres),
                PlayerRiseRules.CrawlHandLiftMetres,
                0f,
                right,
                forward,
                out Vector3 rightNormal);
            Vector3 leftKneePoint = CrawlLimbTarget(
                CrawlLeftKnee,
                risePose.LeftKneeCrawl,
                leftThighBone,
                leftShinBone.position,
                new Vector2(-PlayerRiseRules.CrawlKneeSideMetres, PlayerRiseRules.CrawlKneeReachMetres),
                PlayerRiseRules.CrawlKneeLiftMetres,
                PlayerRiseRules.CrawlKneeClearanceMetres,
                right,
                forward,
                out _);
            Vector3 rightKneePoint = CrawlLimbTarget(
                CrawlRightKnee,
                risePose.RightKneeCrawl,
                rightThighBone,
                rightShinBone.position,
                new Vector2(PlayerRiseRules.CrawlKneeSideMetres, PlayerRiseRules.CrawlKneeReachMetres),
                PlayerRiseRules.CrawlKneeLiftMetres,
                PlayerRiseRules.CrawlKneeClearanceMetres,
                right,
                forward,
                out _);

            // The hips come down until the planted knee, aimed at its spot,
            // lands on it (the thigh's length decides the hip height over
            // a knee that far ahead) and until the planted hands can reach
            // theirs (this rig's arms do not reach the floor from the
            // clip's all-fours shoulders), settling there rather than
            // dropping at once.
            float drop = 0f;
            if (!risePose.LeftKneeCrawl.Swinging)
            {
                drop = Mathf.Max(drop, KneeHipDrop(leftThighBone, leftShinBone, leftKneePoint));
            }

            if (!risePose.RightKneeCrawl.Swinging)
            {
                drop = Mathf.Max(drop, KneeHipDrop(rightThighBone, rightShinBone, rightKneePoint));
            }

            if (!risePose.LeftHandCrawl.Swinging)
            {
                drop = Mathf.Max(drop, HandHipDrop(leftUpperArmBone, leftForearmBone, leftHandBone, leftHandPoint));
            }

            if (!risePose.RightHandCrawl.Swinging)
            {
                drop = Mathf.Max(drop, HandHipDrop(rightUpperArmBone, rightForearmBone, rightHandBone, rightHandPoint));
            }

            drop = Mathf.Min(drop, PlayerRiseRules.CrawlMaximumHipDropMetres);
            crawlHipDrop = Mathf.MoveTowards(
                crawlHipDrop,
                drop,
                Mathf.Max(0f, deltaTime) * PlayerRiseRules.CrawlHipDropRateMetresPerSecond);
            drop = crawlHipDrop;

            layer.ApplyRise(
                new Player3DRiseLayerInput(
                    true,
                    new PlayerArmReachPose(true, false, leftHandPoint + leftNormal * RisePalmClearance, leftNormal, 1f),
                    new PlayerArmReachPose(true, true, rightHandPoint + rightNormal * RisePalmClearance, rightNormal, 1f),
                    false,
                    FootSide.Right,
                    Vector3.zero,
                    0f,
                    0f,
                    risePose.PelvisOffsetMetres - drop,
                    risePose.PelvisRollDegrees,
                    risePose.PelvisPitchDegrees,
                    risePose.HeadLiftDegrees,
                    0f,
                    true,
                    leftKneePoint,
                    1f,
                    true,
                    rightKneePoint,
                    1f),
                deltaTime);
        }

        /// <summary>
        /// Where one crawling limb goes this frame. Planted, it is the
        /// world point it holds (taken where the limb is on the crawl's
        /// first frame, else where its last swing landed). Swinging, it
        /// arcs from that point to its next spot — the reference bone's
        /// ground point plus the reach, followed as the body moves — with
        /// the lift over the middle of the swing.
        /// </summary>
        private Vector3 CrawlLimbTarget(
            int index,
            in PlayerCrawlLimb limb,
            Transform reference,
            Vector3 currentWorld,
            Vector2 reachLocal,
            float lift,
            float restClearance,
            Vector3 right,
            Vector3 forward,
            out Vector3 normal)
        {
            ref CrawlContact contact = ref crawlContacts[index];
            Vector3 origin = reference != null ? reference.position : currentWorld;
            Vector3 destination = origin + right * reachLocal.x + forward * reachLocal.y;
            destination.y = ProbeRiseFloor(destination, out normal) + restClearance;
            if (!contact.Valid)
            {
                Vector3 here = currentWorld;
                here.y = ProbeRiseFloor(here, out _) + restClearance;
                contact.World = here;
                contact.Valid = true;
                contact.WasSwinging = false;
            }

            if (limb.Swinging)
            {
                contact.WasSwinging = true;
                float eased = Mathf.SmoothStep(0f, 1f, limb.Progress);
                Vector3 point = Vector3.Lerp(contact.World, destination, eased);
                point.y += lift * Mathf.Sin(limb.Progress * Mathf.PI);
                return point;
            }

            if (contact.WasSwinging)
            {
                // Landed: this is the spot it holds from now on.
                contact.World = destination;
                contact.WasSwinging = false;
            }

            normal = Vector3.up;
            return contact.World;
        }

        /// <summary>
        /// How far the hips must come down for a thigh aimed at
        /// <paramref name="kneePoint"/> to land its knee there: the hip
        /// must be exactly a thigh's length from the point.
        /// </summary>
        private static float KneeHipDrop(Transform thigh, Transform shin, Vector3 kneePoint)
        {
            if (thigh == null || shin == null)
            {
                return 0f;
            }

            float length = Vector3.Distance(thigh.position, shin.position);
            Vector3 planar = kneePoint - thigh.position;
            planar.y = 0f;
            float reach = Mathf.Min(planar.magnitude, length * 0.98f);
            float allowed = Mathf.Sqrt(Mathf.Max(0f, length * length - reach * reach));
            float needed = thigh.position.y - kneePoint.y;
            return Mathf.Max(0f, needed - allowed);
        }

        private PlayerArmReachPose RiseHandTarget(
            bool rightHand,
            float weight,
            Vector2 offsetLocal,
            float lift,
            Vector3 right,
            Vector3 forward)
        {
            if (weight <= 0.0001f)
            {
                return PlayerArmReachPose.None;
            }

            int index = rightHand ? 1 : 0;
            Transform hand = rightHand ? rightHandBone : leftHandBone;
            Vector3 point = hand != null ? hand.position : actorFacingTransform.position;
            float authoredHeight = point.y;
            bool placingPalm = risePose.Route == PlayerRiseRoute.AllFours &&
                               risePose.Stage == PlayerRiseStage.PushingUp;
            bool plantedFromTuck = hasLandingFeet && risePose.Route == PlayerRiseRoute.AllFours &&
                (risePose.Stage == PlayerRiseStage.Stirring || placingPalm);
            Transform shoulder = rightHand ? rightUpperArmBone : leftUpperArmBone;
            if ((placingPalm || plantedFromTuck) && shoulder != null && !riseHandContactValid[index])
            {
                // Gather under the shoulder while rolling onto the knees. A
                // palm left at the side-lying reach is too far away to load.
                Vector3 underShoulder = shoulder.position + right * offsetLocal.x + forward * offsetLocal.y;
                point = Vector3.Lerp(point, underShoulder, plantedFromTuck ? 1f : Mathf.SmoothStep(0f, 1f,
                    Mathf.InverseLerp(0f, 0.55f, risePose.StageProgress)));
            }
            point.y = ProbeRiseFloor(point, out Vector3 normal);
            bool gathering = risePose.Stage == PlayerRiseStage.Stirring ||
                             (placingPalm && risePose.StageProgress < 0.55f) ||
                             risePose.Stage == PlayerRiseStage.SeatedToCrawl ||
                             risePose.Stage == PlayerRiseStage.CrawlToSeat ||
                             (risePose.Stage == PlayerRiseStage.SittingUp && risePose.StageProgress < 0.7f);
            if (gathering && !plantedFromTuck)
            {
                // An authored hand in transit has not planted yet. Preserve
                // its lift instead of dragging it along the floor through
                // the roll from lying, or the turn out of the seated pose.
                riseHandContactValid[index] = false;
                float clearance = Mathf.Max(RisePalmClearance, authoredHeight - point.y);
                if (placingPalm)
                    clearance = Mathf.Lerp(clearance, RisePalmClearance,
                        Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.26f, 0.55f, risePose.StageProgress)));
                if (risePose.Stage == PlayerRiseStage.SittingUp)
                    clearance = Mathf.Lerp(clearance, RisePalmClearance,
                        Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.55f, 0.7f, risePose.StageProgress)));
                return new PlayerArmReachPose(true, rightHand,
                    point + normal * clearance,
                    normal, weight, 0.15f, 0.05f);
            }
            if (!riseHandContactValid[index])
            {
                riseHandContacts[index] = point;
                riseHandNormals[index] = normal;
                riseHandContactValid[index] = true;
            }
            point = riseHandContacts[index];
            normal = riseHandNormals[index];
            return new PlayerArmReachPose(
                true,
                rightHand,
                point + normal * (RisePalmClearance + Mathf.Max(0f, lift)),
                normal,
                weight,
                0.15f,
                0.05f);
        }

        /// <summary>The floor under a point: its height and normal, or the root's ground when nothing is found.</summary>
        private float ProbeRiseFloor(Vector3 point, out Vector3 normal)
        {
            normal = Vector3.up;
            float floor = actorFacingTransform.position.y;
            int count = Physics.RaycastNonAlloc(
                point + Vector3.up * RiseProbeHeight,
                Vector3.down,
                RiseHits,
                RiseProbeDistance,
                Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore);
            float closest = float.PositiveInfinity;
            for (int index = 0; index < count; index++)
            {
                RaycastHit hit = RiseHits[index];
                if (hit.collider == null ||
                    hit.collider.transform.IsChildOf(actorFacingTransform) ||
                    hit.normal.y <= 0.001f ||
                    hit.distance >= closest)
                {
                    continue;
                }

                closest = hit.distance;
                floor = hit.point.y;
                normal = hit.normal.normalized;
            }

            return floor;
        }

        /// <summary>
        /// Every pose filter back to rest at zero: the body a clip or the
        /// ragdoll hands back starts from the clip's own pose, not from
        /// wherever the arms were flying when the layer was switched off.
        /// </summary>
        private void ResetPoseFilters()
        {
            HandWithdrawal = 0f;
            ResetSupportPhase();
            landingStrength = 0f;
            ResetLifeMotion();
            ResetTravelWeight();
            ResetGaitTransition();
            leftArmOutwardFilter.Reset();
            leftArmForwardFilter.Reset();
            rightArmOutwardFilter.Reset();
            rightArmForwardFilter.Reset();
            leanRollFilter.Reset();
            leanPitchFilter.Reset();
            crouchFilter.Reset();
            torsoRollFilter.Reset();
            torsoPitchFilter.Reset();
        }

        private int balanceStepSequence;
        private BalanceStepPhase balanceStepPhase;

        private Vector3 balanceSwingStart;
        private float previousSwingProgress;

        private void UpdateBalanceStep()
        {
            PlayerBalanceStepPose step = balancePose.Step;
            // Descending feet already have a landing on each tread. Fold
            // the catch into that stance instead of running a second swing.
            if (step.Phase == BalanceStepPhase.None || balancePose.Weight <= 0f ||
                actorFacingTransform == null || (StairTravel && matcher.Descending))
            {
                if (balanceStepPhase != BalanceStepPhase.None) ReleaseBalanceStep();
                return;
            }

            Vector3 forward = Vector3.ProjectOnPlane(actorFacingTransform.forward, Vector3.up).normalized;
            if (forward == Vector3.zero) forward = Vector3.forward;
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            bool entered = balanceStepSequence != step.Sequence || balanceStepPhase != step.Phase;
            balanceStepSequence = step.Sequence;
            balanceStepPhase = step.Phase;
            if (step.Active)
            {
                if (entered)
                {
                    // Lock the stance where the previous solve actually left it.
                    FootSide stance = step.Side == FootSide.Left ? FootSide.Right : FootSide.Left;
                    layer.ReleaseFoot(step.Side);
                    if (layer.TryGetLastAnklePosition(stance, out Vector3 position))
                        layer.LockFoot(stance, position);
                    else
                    {
                        Transform bone = stance == FootSide.Left ? leftFootBone : rightFootBone;
                        if (bone != null) layer.LockFoot(stance, bone.position);
                    }
                }

                // A lunge can redirect the same swing with its clock reset. Start
                // both the horizontal motion and its arc at the visible ankle.
                if (entered || step.Progress < previousSwingProgress)
                {
                    Transform foot = step.Side == FootSide.Left ? leftFootBone : rightFootBone;
                    if (TryGetPresentedBonePose(foot, out Pose ankle))
                    {
                        balanceSwingStart = ankle.position;
                    }
                    else if (!layer.TryGetLastAnklePosition(step.Side, out balanceSwingStart))
                    {
                        balanceSwingStart = foot != null ? foot.position :
                            actorFacingTransform.position + right * step.FromLocal.x + forward * step.FromLocal.y;
                    }
                }
                previousSwingProgress = step.Progress;
                float swing = Mathf.SmoothStep(0f, 1f, step.Progress);
                Vector3 landing = actorFacingTransform.position + right * step.ToLocal.x + forward * step.ToLocal.y;
                layer.SetStepTarget(step.Side, Vector3.Lerp(balanceSwingStart, landing, swing),
                    Mathf.Sin(step.Progress * Mathf.PI) * step.Lift, balanceSwingStart.y, swing);
                return;
            }

            if (entered)
            {
                // Only FinishStep can issue Landed. Losing the ground,
                // sobering up or handing the rig off never plants a boot.
                layer.ClearStepTarget();
                layer.ReleaseFoot(FootSide.Left);
                layer.ReleaseFoot(FootSide.Right);
                Vector2 local = step.ToLocal;
                layer.LockFoot(step.Side, actorFacingTransform.position + right * local.x + forward * local.y);
            }

            float plant = step.Side == FootSide.Left ? footPlantLeft : footPlantRight;
            if (plant < 0.5f) layer.ReleaseFoot(step.Side);
        }

        private void ReleaseBalanceStep()
        {
            layer.ClearStepTarget();
            layer.ReleaseFoot(FootSide.Left);
            layer.ReleaseFoot(FootSide.Right);
            balanceStepPhase = BalanceStepPhase.None;
        }

        private void CaptureStatusBones()
        {
            hangoverHand = registry.GetComponent<NpcHandPose>();
            pelvisBone = registry.Anchors.Pelvis;
            chestBone = registry.Anchors.Chest;
            headBone = registry.Anchors.Head;
            neckBone = GetPartBone(Player3DAnatomicalPart.Neck);
            CaptureHeadPitchProbeFrame();
            leftUpperArmBone = GetPartBone(
                Player3DAnatomicalPart.LeftUpperArm);
            rightUpperArmBone = GetPartBone(
                Player3DAnatomicalPart.RightUpperArm);
            leftThighBone = GetPartBone(
                Player3DAnatomicalPart.LeftThigh);
            rightThighBone = GetPartBone(
                Player3DAnatomicalPart.RightThigh);
            leftForearmBone = GetPartBone(
                Player3DAnatomicalPart.LeftForearm);
            rightForearmBone = GetPartBone(
                Player3DAnatomicalPart.RightForearm);
            leftHandBone = GetPartBone(
                Player3DAnatomicalPart.LeftHand);
            if (leftForearmBone && leftHandBone)
                restingWrist = Quaternion.Inverse(leftForearmBone.rotation) * leftHandBone.rotation;
            rightHandBone = GetPartBone(
                Player3DAnatomicalPart.RightHand);
            leftShinBone = GetPartBone(
                Player3DAnatomicalPart.LeftShin);
            rightShinBone = GetPartBone(
                Player3DAnatomicalPart.RightShin);
            leftFootBone = registry.Anchors.LeftFoot != null
                ? registry.Anchors.LeftFoot
                : GetPartBone(Player3DAnatomicalPart.LeftFoot);
            rightFootBone = registry.Anchors.RightFoot != null
                ? registry.Anchors.RightFoot
                : GetPartBone(Player3DAnatomicalPart.RightFoot);
        }

        private Transform GetPartBone(Player3DAnatomicalPart part)
        {
            return registry.TryGetPart(part, out var binding) &&
                   binding != null
                ? binding.Bone
                : null;
        }

        private void CaptureFacialBones()
        {
            leftEye = CaptureBone("face.eye.L");
            rightEye = CaptureBone("face.eye.R");
            leftBrow = CaptureBone("face.brow.L");
            rightBrow = CaptureBone("face.brow.R");
            mouth = CaptureBone("face.mouth");
        }

        private FacialBoneRest CaptureBone(string boneName)
        {
            IReadOnlyList<Player3DMeshBinding> bindings =
                registry.MeshBindings;
            for (int index = 0; index < bindings.Count; index++)
            {
                Player3DMeshBinding binding = bindings[index];
                if (binding != null &&
                    binding.BoneName == boneName &&
                    binding.Bone != null)
                {
                    return new FacialBoneRest(binding.Bone);
                }
            }

            return default;
        }

        private void ApplyFacialPose()
        {
            // The fall's clips no longer own the face: the moment does —
            // the wince of the floor, the blank of the lie, the strain of
            // the push-up — read from what the presentation already
            // holds, so the drink's faces and the fall's are one thing.
            if (IsClipActive && activeClipOwner != ClipOwner.Fall)
            {
                if (SeatedIdle && UsesFacialAtlas && !HasContextualFacialExpression && !HasSpeechFace)
                {
                    ApplyFacialExpression(facialState.Advance(PresentationDeltaTime, true, intoxicationAmount, CurrentFacialMood));
                    return;
                }
                ApplyAuthoredClipFacialPose();
                return;
            }

            bool allowIdleExpressions =
                !interactionHandoffLocked &&
                locomotionBlend < MotionThreshold &&
                intoxicationAmount < PlayerFacialAnimationState.DrowsyLevel &&
                Mathf.Abs(balanceLean) < 0.001f &&
                fallAmount <= 0.001f &&
                !ragdollPoseActive &&
                !risePose.Active;
            float modelWeight = balancePose.Weight;
            PlayerFacialMood mood = PlayerFacialMoodRules.Resolve(
                new PlayerFacialMoodContext(
                    intoxicationAmount,
                    modelWeight > 0f ? balancePose.Phase : BalancePhase.Steady,
                    balancePose.BraceWeight * modelWeight,
                    balancePose.Instability * modelWeight,
                    ragdollPoseActive,
                    ragdollPoseActive ? Time.time - ragdollPoseSince : 0f,
                    risePose.Active,
                    risePose.Stage,
                    risePose.StageProgress,
                    risePose.SlumpActive,
                    nauseaPose.Active ? nauseaPose.HandWeight : 0f,
                    vomitPose.Flow));
            PlayerFacialExpression expression = facialState.Advance(
                PresentationDeltaTime,
                allowIdleExpressions,
                intoxicationAmount,
                mood);

            ApplyFacialExpression(HangoverExpression(expression));
        }

        private PlayerFacialExpression HangoverExpression(PlayerFacialExpression expression)
        {
            if (risePose.Active || ragdollPoseActive || vomitPose.Active)
                return expression;
            if (StreetHangover.Present && CanHoldTemple && StreetHangover.MigraineFold > .48f)
                return PlayerFacialExpression.Grimace;
            if (WatchGlare > .24f || StreetHangover.Present &&
                (HangoverGlare > .24f || StreetHangover.StepPulse > .32f || StreetHangover.MigraineBrace > .28f))
                return PlayerFacialExpression.HalfBlink;
            return expression;
        }

        /// <summary>The mood the face is being asked for this frame, for probes.</summary>
        public PlayerFacialMood CurrentFacialMood =>
            PlayerFacialMoodRules.Resolve(
                new PlayerFacialMoodContext(
                    intoxicationAmount,
                    balancePose.Weight > 0f ? balancePose.Phase : BalancePhase.Steady,
                    balancePose.BraceWeight * balancePose.Weight,
                    balancePose.Instability * balancePose.Weight,
                    ragdollPoseActive,
                    ragdollPoseActive ? Time.time - ragdollPoseSince : 0f,
                    risePose.Active,
                    risePose.Stage,
                    risePose.StageProgress,
                    risePose.SlumpActive,
                    nauseaPose.Active ? nauseaPose.HandWeight : 0f,
                    vomitPose.Flow));

        private float ragdollPoseSince;

        private void ReapplyFacialPose()
        {
            if (IsClipActive)
            {
                ApplyAuthoredClipFacialPose();
                return;
            }

            ApplyFacialExpression(HangoverExpression(facialState.CurrentExpression));
        }

        private void ApplyAuthoredClipFacialPose()
        {
            if (HasContextualFacialExpression)
            {
                ApplyFacialExpression(contextualFaceExpression);
                return;
            }

            // Legacy clips already own their keyed face bones. Atlas faces
            // use the same authored priority through optional clip keys.
            if (!UsesFacialAtlas)
            {
                visibleFacialExpression = ReadLegacyFacialExpression();
                return;
            }

            PlayerFacialExpression expression =
                PlayerFacialExpression.Neutral;
            activeClipBinding?.TryGetFacialExpression(
                activeClipNormalizedTime,
                out expression);
            visibleFacialExpression = expression;
            ApplyFacialExpression(expression);
        }

        private PlayerFacialExpression ReadLegacyFacialExpression()
        {
            float eyeScale = Mathf.Min(
                leftEye.ScaleYFactor,
                rightEye.ScaleYFactor);
            if (eyeScale <= 0.16f)
            {
                return PlayerFacialExpression.ClosedBlink;
            }

            bool tense =
                leftBrow.RotationDeltaDegrees >= 7f ||
                rightBrow.RotationDeltaDegrees >= 7f ||
                mouth.ScaleXFactor <= 0.92f;
            if (tense)
            {
                return PlayerFacialExpression.Tense;
            }

            if (eyeScale >= 1.09f)
            {
                return PlayerFacialExpression.Watchful;
            }

            return eyeScale < 0.90f
                ? PlayerFacialExpression.HalfBlink
                : PlayerFacialExpression.Neutral;
        }

        private void ApplyFacialExpression(
            PlayerFacialExpression expression)
        {
            if (HasContextualFacialExpression)
            {
                expression = contextualFaceExpression;
            }
            else if (WakePoppy != null && WakePoppy.Recoiling)
            {
                expression = PlayerFacialExpression.Grimace;
            }
            else if (!IsClipActive && corruptionAppearance != null && corruptionAppearance.AppliedLevel >= 4 &&
                expression == PlayerFacialExpression.Neutral)
            {
                expression = corruptionAppearance.AppliedLevel >= 6
                    ? PlayerFacialExpression.Tense : PlayerFacialExpression.Watchful;
            }

            bool freeFace = !HasContextualFacialExpression && !HasSpeechFace && !IsClipActive &&
                !interactionHandoffLocked && !ragdollPoseActive && !risePose.Active &&
                expression == PlayerFacialExpression.Neutral;
            // Watchful moves the painted pupils. Start the glance before the neck
            // has accumulated enough weight to carry the full head turn.
            bool glance = freeFace && (glanceLead || attentionFocus.HasValue && attentionWeight < .56f);
            if (glance) expression = PlayerFacialExpression.Watchful;
            visibleFacialExpression = expression;
            // The soiled twin rides every atlas face the same way; the
            // binding falls back to the clean cell where an atlas has no
            // twin, so an older atlas simply never shows the mess.
            // Clip expression keys cannot overwrite a dialogue's mouth/brow frame.
            if (HasSpeechFace && ApplySpeechFacePose()) return;
            faceDeformation?.Apply(expression, contextualToothExposure);
            if (freeFace && !glance)
                faceDeformation?.ApplyBreathing(recoveryBreath * (.24f + .76f * inhale),
                    Mathf.Clamp01(Mathf.Abs(eyeLead) * .23f));
            if (!HasContextualFacialExpression && !IsClipActive && !interactionHandoffLocked &&
                !ragdollPoseActive && !risePose.Active && !StreetHangover.Present && intoxicationAmount > 0 &&
                expression is PlayerFacialExpression.Neutral or PlayerFacialExpression.Slack or
                    PlayerFacialExpression.Glazed or PlayerFacialExpression.Drowsy or PlayerFacialExpression.Watchful)
                faceDeformation?.ApplyAlcohol(intoxicationAmount, focusLapse, coughPulse + flinch,
                    Mathf.Max(afterSip, nauseaPose.IsNone ? 0 : nauseaPose.HandWeight));
            float lidLead = expression == PlayerFacialExpression.HalfBlink &&
                facialState.CurrentExpression == expression && !HasContextualFacialExpression && !IsClipActive &&
                !interactionHandoffLocked && !ragdollPoseActive && !risePose.Active && !StreetHangover.Present &&
                AlcoholMotionFree ? facialState.LidLead * AlcoholMotion.Smooth(.35f, .85f, intoxicationAmount) : 0;
            if (faceAtlasPresenter.Apply(expression, IsMouthSoiledVisible, corruptionAppearance?.FaceTexture, lidLead))
            {
                return;
            }

            RestoreFacialBones();

            switch (expression)
            {
                case PlayerFacialExpression.HalfBlink:
                    leftEye.ScaleY(0.48f);
                    rightEye.ScaleY(0.48f);
                    break;
                case PlayerFacialExpression.ClosedBlink:
                    leftEye.ScaleY(0.08f);
                    rightEye.ScaleY(0.08f);
                    break;
                case PlayerFacialExpression.Watchful:
                    leftEye.ScaleY(1.18f);
                    rightEye.ScaleY(1.18f);
                    leftBrow.RotateZ(-5f);
                    rightBrow.RotateZ(5f);
                    break;
                case PlayerFacialExpression.Tense:
                    leftEye.ScaleY(0.72f);
                    rightEye.ScaleY(0.72f);
                    leftBrow.RotateZ(12f);
                    rightBrow.RotateZ(-12f);
                    mouth.ScaleX(0.82f);
                    break;
                // Bone-faced registries use the same shapes as the atlas.
                case PlayerFacialExpression.Drowsy:
                    leftEye.ScaleY(0.4f);
                    rightEye.ScaleY(0.4f);
                    leftBrow.RotateZ(4f);
                    rightBrow.RotateZ(-4f);
                    break;
                case PlayerFacialExpression.Glazed:
                    leftEye.ScaleY(1.0f);
                    rightEye.ScaleY(0.8f);
                    break;
                case PlayerFacialExpression.Slack:
                    leftEye.ScaleY(0.7f);
                    rightEye.ScaleY(0.7f);
                    leftBrow.RotateZ(-6f);
                    rightBrow.RotateZ(-2f);
                    mouth.ScaleX(0.9f);
                    break;
                case PlayerFacialExpression.Grimace:
                    leftEye.ScaleY(0.45f);
                    rightEye.ScaleY(0.45f);
                    leftBrow.RotateZ(15f);
                    rightBrow.RotateZ(-15f);
                    mouth.ScaleX(0.78f);
                    break;
            }
        }

        private void ResetFacialPresentation()
        {
            visibleFacialExpression = PlayerFacialExpression.Neutral;
            faceDeformation?.Apply(visibleFacialExpression);
            if (!faceAtlasPresenter.Apply(visibleFacialExpression, IsMouthSoiledVisible, corruptionAppearance?.FaceTexture))
            {
                RestoreFacialBones();
            }
        }

        private void RestoreFacialBones()
        {
            leftEye.Restore();
            rightEye.Restore();
            leftBrow.Restore();
            rightBrow.Restore();
            mouth.Restore();
        }

        private void ConfigureWorldRenderers()
        {
            PlayerWardrobe wardrobe = registry.GetComponent<PlayerWardrobe>();
            IReadOnlyList<Renderer> renderers = registry.Renderers;
            for (int index = 0; index < renderers.Count; index++)
            {
                Renderer renderer = renderers[index];
                if (renderer == null)
                {
                    continue;
                }

                renderer.enabled = wardrobe == null || !wardrobe.IsConfigured || wardrobe.IsRendererWorn(renderer);
                renderer.shadowCastingMode = ShadowCastingMode.On;
                renderer.receiveShadows = true;
                if (renderer is SkinnedMeshRenderer skinnedRenderer)
                {
                    // Context clips are imported from a separate FBX, so the
                    // model FBX cannot bake their lying/falling poses into
                    // its renderer bounds. Recalculate them while animated
                    // to keep every modular body part visible.
                    skinnedRenderer.updateWhenOffscreen = true;
                }
            }
        }

        private void CaptureClipSpatialState()
        {
            if (clipSpatialStateCaptured ||
                registry == null ||
                registry.ModelRoot == null)
            {
                return;
            }

            Transform modelRoot = registry.ModelRoot;
            clipModelLocalPosition = modelRoot.localPosition;
            clipModelLocalRotation = modelRoot.localRotation;
            clipModelLocalScale = modelRoot.localScale;
            clipSpatialStateCaptured = true;
        }

        private void EvaluateGraph(float deltaTime)
        {
            RestoreEquipmentHeadPitch();
            RestoreSleepBodyPresentation();
            RestoreCorpseStepPose();
            RestoreCombatFirearm();
            RestoreCombatSupportGrip();
            RestoreRecoveryPoseTransition();
            RestoreTorsoLookPose();
            RestoreCombatFootwork();
            // Both additive layers come off before the graph writes the
            // frame: restoring them in LateUpdate instead would roll the
            // freshly evaluated head/neck animation back to a stale base
            // and freeze it for as long as the additive stays engaged.
            RestoreCombatDamagePose();
            RestoreCombatBodyMotion();
            layer.Restore();
            RestoreAttentionPoseBase();
            RestoreActionWeight();
            if (graph.IsValid())
            {
                SampleColdPose();
                SampleCarryPose();
                SampleEquipmentPose();
                graph.Evaluate(Mathf.Max(0f, deltaTime));
                if (StreetActive && (!IsClipActive || MobileDrink))
                {
                    inertia.Apply(streetChange, deltaTime);
                    streetChange = false;
                }
                ApplyActionWeight();
                if (IsClipActive) RestSleepingArm();
                PublishSecondaryMotionClock();
            }
        }

        private void DestroyGraph()
        {
            ResetStreetPose();
            streetTakes = null;
            matcher = null;
            inertia = null;
            RestoreActionWeight();
            ResetTorsoLook();
            torsoLookPose = null;
            ResetCorpseStepPose();
            corpseStepPose = null;
            SecondaryMotionBakeRuntime.Release(registry);
            scopedClipOwner = null;
            ClearSideStepGaits();
            ClearSnowGaits();
            DisposeOwnedClipMasks();
            DisposeCarryGraph();
            DisposeEquipmentGraph();
            DisposeColdGraph();
            layer.Restore();
            RestoreAttentionPoseBase();
            ResetClipSpatialOffset();
            if (graph.IsValid())
            {
                graph.Destroy();
            }

            activeClipPlayable = default;
            activeClipBinding = null;
            activeClipOwner = ClipOwner.None;
        }

        private static bool IsFinite(Vector3 value)
        {
            return !float.IsNaN(value.x) &&
                   !float.IsInfinity(value.x) &&
                   !float.IsNaN(value.y) &&
                   !float.IsInfinity(value.y) &&
                   !float.IsNaN(value.z) &&
                   !float.IsInfinity(value.z);
        }

        private Vector3 GetAnchorPosition(Transform anchor)
        {
            return anchor != null
                ? anchor.position
                : actorFacingTransform != null
                    ? actorFacingTransform.position
                    : transform.position;
        }

        private readonly struct FacialBoneRest
        {
            private readonly Transform bone;
            private readonly Vector3 localPosition;
            private readonly Quaternion localRotation;
            private readonly Vector3 localScale;

            public FacialBoneRest(Transform transformToCapture)
            {
                bone = transformToCapture;
                localPosition = bone.localPosition;
                localRotation = bone.localRotation;
                localScale = bone.localScale;
            }

            public void Restore()
            {
                if (bone == null)
                {
                    return;
                }

                bone.localPosition = localPosition;
                bone.localRotation = localRotation;
                bone.localScale = localScale;
            }

            public float ScaleXFactor =>
                bone != null && Mathf.Abs(localScale.x) > 0.0001f
                    ? bone.localScale.x / localScale.x
                    : 1f;

            public float ScaleYFactor =>
                bone != null && Mathf.Abs(localScale.y) > 0.0001f
                    ? bone.localScale.y / localScale.y
                    : 1f;

            public float RotationDeltaDegrees =>
                bone != null
                    ? Quaternion.Angle(localRotation, bone.localRotation)
                    : 0f;

            public void ScaleX(float factor)
            {
                if (bone != null)
                {
                    bone.localScale = new Vector3(
                        localScale.x * factor,
                        localScale.y,
                        localScale.z);
                }
            }

            public void ScaleY(float factor)
            {
                if (bone != null)
                {
                    bone.localScale = new Vector3(
                        localScale.x,
                        localScale.y * factor,
                        localScale.z);
                }
            }

            public void RotateZ(float degrees)
            {
                if (bone != null)
                {
                    bone.localRotation = localRotation *
                        Quaternion.AngleAxis(degrees, Vector3.forward);
                }
            }
        }
    }
}
