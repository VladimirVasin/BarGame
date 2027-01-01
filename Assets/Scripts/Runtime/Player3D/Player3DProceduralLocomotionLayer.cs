using System;
using UnityEngine;

namespace BarPromenade
{
    /// <summary>
    /// Everything the late procedural layer is asked to do this frame.
    /// Angles are degrees, lengths metres, plants <c>0..1</c>.
    /// </summary>
    internal readonly struct Player3DProceduralLayerInput
    {
        public Player3DProceduralLayerInput(
            bool enabled,
            float pelvisRollDegrees,
            float chestRollDegrees,
            float pelvisPitchDegrees,
            float leftArmOutwardDegrees,
            float leftArmForwardDegrees,
            float rightArmOutwardDegrees,
            float rightArmForwardDegrees,
            float crouchMetres,
            float plantLeft,
            float plantRight,
            float runBlend,
            bool hasRunClip,
            bool forwardGait,
            PlayerWallReachPose wallReach = default,
            float chestPitchDegrees = 0f,
            PlayerArmReachPose leftReach = default,
            PlayerArmReachPose rightReach = default,
            Vector2 leftFootOffsetLocal = default,
            Vector2 rightFootOffsetLocal = default,
            float leftFootYawDegrees = 0f,
            float rightFootYawDegrees = 0f,
            float leftFootLift = 0f,
            float rightFootLift = 0f,
            float mouthReachWeight = 0f,
            float gaitElbowFlexDegrees = 0f,
            float gaitHeadLiftDegrees = 0f, float turnLagDegrees = 0f, float templeWeight = 0f,
            float browWeight = 0f, float shoulderBrace = 0f, float glareSide = 0f,
            float shoulderLift = 0f, float wristFollow = 0f, float neckRoll = 0f, float eyeLead = 0f,
            float restYaw = 0f)
        {
            Enabled = enabled;
            MouthReachWeight = Mathf.Clamp01(mouthReachWeight);
            LeftFootOffsetLocal = leftFootOffsetLocal;
            RightFootOffsetLocal = rightFootOffsetLocal;
            LeftFootYawDegrees = leftFootYawDegrees;
            RightFootYawDegrees = rightFootYawDegrees;
            LeftFootLift = Mathf.Max(0f, leftFootLift);
            RightFootLift = Mathf.Max(0f, rightFootLift);
            PelvisRollDegrees = pelvisRollDegrees;
            ChestRollDegrees = chestRollDegrees;
            PelvisPitchDegrees = pelvisPitchDegrees;
            ChestPitchDegrees = chestPitchDegrees;
            LeftReach = leftReach;
            RightReach = rightReach;
            LeftArmOutwardDegrees = leftArmOutwardDegrees;
            LeftArmForwardDegrees = leftArmForwardDegrees;
            RightArmOutwardDegrees = rightArmOutwardDegrees;
            RightArmForwardDegrees = rightArmForwardDegrees;
            CrouchMetres = Mathf.Max(0f, crouchMetres);
            PlantLeft = Mathf.Clamp01(plantLeft);
            PlantRight = Mathf.Clamp01(plantRight);
            RunBlend = Mathf.Clamp01(runBlend);
            HasRunClip = hasRunClip;
            ForwardGait = forwardGait;
            WallReach = wallReach;
            GaitElbowFlexDegrees = gaitElbowFlexDegrees;
            GaitHeadLiftDegrees = gaitHeadLiftDegrees;
            TurnLagDegrees = turnLagDegrees;
            TempleWeight = Mathf.Clamp01(templeWeight);
            BrowWeight = Mathf.Clamp01(browWeight);
            GlareSide = Mathf.Clamp(glareSide, -1f, 1f);
            ShoulderBrace = Mathf.Clamp01(shoulderBrace);
            ShoulderLift = shoulderLift;
            WristFollow = wristFollow;
            NeckRoll = neckRoll;
            EyeLead = eyeLead;
            RestYaw = restYaw;
        }

        /// <summary>A hand reaching for a wall, if any.</summary>
        public PlayerWallReachPose WallReach { get; }

        /// <summary>
        /// Each hand reaching for something else — the ground he is
        /// falling toward, a knee — if it is. Where a wall and one of
        /// these want the same arm, the heavier reach wins.
        /// </summary>
        public PlayerArmReachPose LeftReach { get; }
        public PlayerArmReachPose RightReach { get; }

        /// <summary>
        /// The right hand up over the mouth, 0..1. The target is the
        /// layer's own to resolve — the mouth anchor it was bound with,
        /// read AFTER the body pose has leaned and crouched the torso —
        /// which is why this is a weight and not a world point.
        /// </summary>
        public float MouthReachWeight { get; }

        public static Player3DProceduralLayerInput Disabled => default;

        public bool Enabled { get; }
        public float PelvisRollDegrees { get; }
        public float ChestRollDegrees { get; }

        /// <summary>Forward pitch of the pelvis, degrees.</summary>
        public float PelvisPitchDegrees { get; }

        /// <summary>Forward pitch of the chest on top of the pelvis, degrees.</summary>
        public float ChestPitchDegrees { get; }
        public float GaitElbowFlexDegrees { get; }
        public float GaitHeadLiftDegrees { get; }
        public float TurnLagDegrees { get; }
        public float TempleWeight { get; }
        public float BrowWeight { get; }
        public float GlareSide { get; }
        public float ShoulderBrace { get; }
        public float ShoulderLift { get; }
        public float WristFollow { get; }
        public float NeckRoll { get; }
        public float EyeLead { get; }
        public float RestYaw { get; }

        /// <summary>
        /// Each arm's swing in the ACTOR's frame, degrees: out to the
        /// side (abduction, positive = away from the body's midline) and
        /// raised to the front. Both are zero for a hanging arm.
        /// </summary>
        public float LeftArmOutwardDegrees { get; }
        public float LeftArmForwardDegrees { get; }
        public float RightArmOutwardDegrees { get; }
        public float RightArmForwardDegrees { get; }
        public float CrouchMetres { get; }
        public float PlantLeft { get; }
        public float PlantRight { get; }
        public float RunBlend { get; }
        public bool HasRunClip { get; }
        public bool ForwardGait { get; }

        /// <summary>
        /// The drunk walk's disorder of each boot, applied only in a
        /// forward gait to a boot no step or lock owns: where it lands
        /// relative to the clip (hero frame, x right, y forward), how far
        /// its toes turn out (degrees about up), and how much higher it
        /// swings.
        /// </summary>
        public Vector2 LeftFootOffsetLocal { get; }
        public Vector2 RightFootOffsetLocal { get; }
        public float LeftFootYawDegrees { get; }
        public float RightFootYawDegrees { get; }
        public float LeftFootLift { get; }
        public float RightFootLift { get; }

        /// <summary>Whether the drunk walk asks anything of this boot.</summary>
        public bool HasGaitDisorder(int legIndex)
        {
            return legIndex == 0
                ? LeftFootOffsetLocal.sqrMagnitude > 0.00000001f ||
                  LeftFootLift > 0.00001f ||
                  Mathf.Abs(LeftFootYawDegrees) > 0.001f
                : RightFootOffsetLocal.sqrMagnitude > 0.00000001f ||
                  RightFootLift > 0.00001f ||
                  Mathf.Abs(RightFootYawDegrees) > 0.001f;
        }
    }

    /// <summary>
    /// What the late layer is asked to do on top of the authored Rise
    /// clip: the hands to the floor (or one to the knee), the lead boot
    /// stepping forward, a dip and a wobble of the pelvis, the head
    /// lifting, and — as he stands — the ordinary leg solve fading in.
    /// </summary>
    internal readonly struct Player3DRiseLayerInput
    {
        public Player3DRiseLayerInput(
            bool enabled,
            PlayerArmReachPose leftHand,
            PlayerArmReachPose rightHand,
            bool stepActive,
            FootSide stepSide,
            Vector3 stepWorldPosition,
            float stepLift,
            float stepWeight,
            float pelvisOffsetMetres,
            float pelvisRollDegrees,
            float pelvisPitchDegrees,
            float headLiftDegrees,
            float legsWeight,
            bool leftKneeActive = false,
            Vector3 leftKneeWorldPosition = default,
            float leftKneeWeight = 0f,
            bool rightKneeActive = false,
            Vector3 rightKneeWorldPosition = default,
            float rightKneeWeight = 0f,
            FootSide thighSide = FootSide.Right, float handOnThigh = 0f, float floorSupport = 0f, float headHold = 0f)
        {
            Enabled = enabled;
            FloorSupport = floorSupport;
            HeadHold = headHold;
            ThighSide = thighSide;
            HandOnThigh = handOnThigh;
            LeftHand = leftHand;
            RightHand = rightHand;
            LeftKneeActive = leftKneeActive;
            LeftKneeWorldPosition = leftKneeWorldPosition;
            LeftKneeWeight = Mathf.Clamp01(leftKneeWeight);
            RightKneeActive = rightKneeActive;
            RightKneeWorldPosition = rightKneeWorldPosition;
            RightKneeWeight = Mathf.Clamp01(rightKneeWeight);
            StepActive = stepActive;
            StepSide = stepSide;
            StepWorldPosition = stepWorldPosition;
            StepLift = Mathf.Max(0f, stepLift);
            StepWeight = Mathf.Clamp01(stepWeight);
            PelvisOffsetMetres = pelvisOffsetMetres;
            PelvisRollDegrees = pelvisRollDegrees;
            PelvisPitchDegrees = pelvisPitchDegrees;
            HeadLiftDegrees = headLiftDegrees;
            LegsWeight = Mathf.Clamp01(legsWeight);
        }

        public static Player3DRiseLayerInput Disabled => default;

        public bool Enabled { get; }
        public float FloorSupport { get; }
        public float HeadHold { get; }
        public FootSide ThighSide { get; }
        public float HandOnThigh { get; }
        public PlayerArmReachPose LeftHand { get; }
        public PlayerArmReachPose RightHand { get; }
        public bool StepActive { get; }
        public FootSide StepSide { get; }

        /// <summary>Where the stepping sole goes, world space, on the ground.</summary>
        public Vector3 StepWorldPosition { get; }
        public float StepLift { get; }
        public float StepWeight { get; }
        public float PelvisOffsetMetres { get; }
        public float PelvisRollDegrees { get; }
        public float PelvisPitchDegrees { get; }
        public float HeadLiftDegrees { get; }
        public float LegsWeight { get; }

        /// <summary>
        /// A crawl's knees: each thigh is aimed so the knee goes to its
        /// world point (on the floor, or arcing to its next spot), and
        /// the shin is laid flat behind it.
        /// </summary>
        public bool LeftKneeActive { get; }
        public Vector3 LeftKneeWorldPosition { get; }
        public float LeftKneeWeight { get; }
        public bool RightKneeActive { get; }
        public Vector3 RightKneeWorldPosition { get; }
        public float RightKneeWeight { get; }
    }

    /// <summary>
    /// The single late writer of the hero's bones after the clip.
    ///
    /// Every frame it puts back exactly what it wrote last time, captures
    /// the clip pose the graph just produced, and then, in this order:
    /// leans the pelvis, chest and arms (the status pose), probes the
    /// ground under each boot, lowers or lifts the pelvis so the lower
    /// boot can reach its surface, and solves each leg so its sole lands
    /// where the probe said the ground is — a tread, a kerb, a ramp, or
    /// the actor's own ground plane when nothing collidable is there.
    ///
    /// It replaces the presentation's symmetric knee bend and its shared
    /// "lowest sole to actor ground" pin: with both feet held by IK, a
    /// lowered pelvis bends the knees anatomically, and asymmetrically
    /// when the feet stand on different heights.
    /// </summary>
    internal sealed class Player3DProceduralLocomotionLayer : IDisposable
    {
        /// <summary>How long the legs take to fade in after a clip ends.</summary>
        public const float BlendInSeconds = 0.2f;

        /// <summary>The knee hint sits this far ahead of the shin joint.</summary>
        public const float KneeHintForward = 0.45f;
        public const float KneeHintUp = 0.05f;

        /// <summary>
        /// How far behind the elbow its bend hint sits, along the upper
        /// arm's calibrated back. Relative to the elbow, not the shoulder:
        /// an elbow already roughly back keeps its azimuth, one that is
        /// clearly forward is swung across.
        /// </summary>
        public const float ElbowHintBackMetres = 0.35f;

        /// <summary>The elbow's back is mostly behind and a little below the hanging arm.</summary>
        public const float ElbowBackShare = 0.85f;

        /// <summary>
        /// The hand over the mouth: the palm this far in front of the
        /// mouth anchor, a little to his right and down — a hand pressed
        /// to the mouth, not one hovering before the nose.
        /// </summary>
        public const float MouthReachForwardMetres = 0.05f;
        public const float MouthReachRightMetres = 0.02f;
        public const float MouthReachDownMetres = 0.01f;

        /// <summary>
        /// The elbow of the hand at the mouth is hinted well below and in
        /// front of the shoulder. The solver projects the hint onto the
        /// plane across the shoulder-to-mouth line, and that line runs up
        /// and inward: a hint out to the side and only a little down (the
        /// drinking arm's) lies almost along it and projects UPWARD — the
        /// elbow came out level with the shoulder like a salute. Down and
        /// forward projects down and forward, and the elbow lands in
        /// front of the sternum, a hand's width below the shoulder.
        /// </summary>
        public const float MouthElbowRightMetres = 0.05f;
        public const float MouthElbowForwardMetres = 0.20f;
        public const float MouthElbowDownMetres = 0.30f;

        /// <summary>A ramp tilts the sole at most this much.</summary>
        public const float MaximumSoleTiltDegrees = 18f;

        /// <summary>
        /// The head lift of the rise, shared down the neck. In-game check:
        /// a positive local-X turn on the imported neck and head bones
        /// pitches the face UP (the attention head's finding), so the lift
        /// is the positive turn.
        /// </summary>
        public const float HeadLiftSign = 1f;
        public const float HeadLiftNeckShare = 0.4f;
        public const float HeadLiftHeadShare = 0.6f;

        /// <summary>The lower back shares the torso's additive bend with the chest.</summary>
        public const float SpineBendShare = 0.4f;

        private static readonly Player3DProceduralLayerInput StandingRiseInput =
            new Player3DProceduralLayerInput(
                true,
                0f,
                0f,
                0f,
                0f,
                0f,
                0f,
                0f,
                0f,
                1f,
                1f,
                0f,
                false,
                false);

        private StrideSupport stride;
        private BoxCollider streetTread;
        private bool trackStreet, streetTurning, streetRest, streetDescending;
        private float streetPhase, streetRun, streetSupportWeight, streetDip, dipRate;

        internal void ResetSupport()
        {
            stride = default;
            streetTread = null;
            trackStreet = false;
            streetDip = dipRate = 0f;
        }

        internal void TrackStreetSupport(float phase, float run, float weight, bool turning, bool rest, BoxCollider tread, bool descending)
        {
            streetTread = tread;
            streetDescending = descending;
            trackStreet = true;
            streetPhase = phase;
            streetRun = run;
            streetSupportWeight = weight;
            streetTurning = turning;
            streetRest = rest;
        }

        private void CommitStreetSupport(float dt, in Player3DProceduralLayerInput input)
        {
            if (!trackStreet || dt <= 0f) return;
#if UNITY_EDITOR
            using var cost = new PlayerGaitCost(false);
#endif
            trackStreet = false;
            if (stepActive || legs[0].Locked || legs[1].Locked)
            {
                // A corrective step owns both ankles. It does not remove
                // the staircase under the supporting hip.
                stride = default;
                streetDip = dipRate = 0f;
                return;
            }
            // Body pitch can displace a boot by centimetres at the end of a
            // long lever. Anchor the actual post-transfer foot that IK sees.
            stride.AdvanceStreet(actorRoot, legs[0].Foot, legs[1].Foot, legs[0].FootForward(),
                legs[1].FootForward(), legs[0].SoleUp(), legs[1].SoleUp(), streetPhase,
                streetRun, streetSupportWeight, dt, streetTurning, streetRest, streetTread, streetDescending, input);
        }

        internal void TrackSupport(Player3DLocomotionState state, float phase, float run, float weight, float delta)
        {
            streetTread = null;
            if (stepActive || legs[0].Locked || legs[1].Locked) ResetSupport();
            else stride.Advance(actorRoot, legs[0].Foot, legs[1].Foot, state, phase, run, weight, delta,
                registry != null && state == Player3DLocomotionState.Walk);
        }

        private readonly Leg[] legs = { new Leg(), new Leg() };
        private readonly Arm[] arms = { new Arm(), new Arm() };
        private readonly BoneLocalPose[] basePoses = new BoneLocalPose[19];
        private readonly FootGroundSample[] samples =
            { FootGroundSample.None, FootGroundSample.None };
        private readonly float[] plants = { 1f, 1f };

        private Player3DAssetRegistry registry;
        private Transform actorRoot;
        private Transform pelvis;
        private Transform spine;
        private Transform chest;
        private Transform leftUpperArm;
        private Transform leftClavicle, rightClavicle;
        private Transform rightUpperArm;
        private Transform neck;
        private Transform head;
        private Vector3 headLocalUp, headLocalRight;
        private Transform leftBrow, rightBrow;
        private NpcHandPose handAnatomy;
        private Transform mouth;
        private Player3DFootGroundProbe probe;
        private PlayerBootDeformation boots;
        private bool baseCaptured;
        private float ikBlend;
        private float groundedFootHeightOffset;
        private bool groundedOffsetCaptured;
        private float soleClearance;
        private bool soleClearanceCaptured;
        private float lastPelvisDrop;
        private float smoothedPlaneDelta;
        private bool hasSmoothedPlaneDelta;

        /// <summary>
        /// Bound to an actor root; the registry is optional (pedestrians
        /// bind bones found by name).
        /// </summary>
        public bool IsBound => actorRoot != null;
        public float IkBlend => ikBlend;
        public float LastPelvisDrop => lastPelvisDrop;

        /// <summary>
        /// The neutral lowest sole above the actor root — the legacy
        /// grounding contract, still the target when no surface is found.
        /// </summary>
        public bool HasGroundedFootHeightOffset => groundedOffsetCaptured;

        public float GroundedFootHeightOffset => groundedFootHeightOffset;

        /// <summary>
        /// How far the neutral sole floats above a probed floor (the
        /// controller's skin width in practice), or zero until a floor has
        /// been seen.
        /// </summary>
        public float SoleClearance => soleClearance * (1f - FittingWeight);

        // The standing preview rests on the measured floor. Keep the original
        // capsule clearance for locomotion when the wardrobe closes.
        internal float FittingWeight { get; set; }

        public bool HasSoleClearance => soleClearanceCaptured;

        public FootGroundSample GetSample(FootSide side)
        {
            return samples[(int)side];
        }

        public float GetPlant(FootSide side)
        {
            return plants[(int)side];
        }

        public bool IsFootLocked(FootSide side)
        {
            return legs[(int)side].Locked;
        }

        /// <summary>
        /// Where the layer last left this ankle after its solve — the
        /// position a lock must start from so a boot that was already
        /// solved onto its ground does not jump to the raw clip pose.
        /// </summary>
        public bool TryGetLastAnklePosition(FootSide side, out Vector3 position)
        {
            Leg leg = legs[(int)side];
            position = leg.LastAnklePosition;
            return leg.HasLastAnklePosition;
        }

        public void Bind(
            Player3DAssetRegistry assetRegistry,
            Transform actorFacingTransform,
            Transform pelvisBone,
            Transform chestBone,
            Transform leftUpperArmBone,
            Transform rightUpperArmBone,
            Transform leftThigh,
            Transform leftShin,
            Transform leftFoot,
            Transform rightThigh,
            Transform rightShin,
            Transform rightFoot,
            Player3DFootGroundProbe groundProbe)
        {
            Restore();
            ResetSupport();
            probe?.Dispose();
            registry = assetRegistry;
            handAnatomy = assetRegistry != null ? assetRegistry.GetComponent<NpcHandPose>() : null;
            boots = assetRegistry != null ? assetRegistry.GetComponent<PlayerBootDeformation>() : null;
            actorRoot = actorFacingTransform;
            pelvis = pelvisBone;
            spine = assetRegistry != null ? assetRegistry.Anchors.Spine : null;
            chest = chestBone;
            leftUpperArm = leftUpperArmBone;
            leftClavicle = leftUpperArm != null && leftUpperArm.parent != null &&
                leftUpperArm.parent.name == "clavicle.L" ? leftUpperArm.parent : null;
            rightUpperArm = rightUpperArmBone;
            rightClavicle = rightUpperArm != null && rightUpperArm.parent != null &&
                rightUpperArm.parent.name == "clavicle.R" ? rightUpperArm.parent : null;
            legs[0].Bind(leftThigh, leftShin, leftFoot);
            legs[1].Bind(rightThigh, rightShin, rightFoot);
            probe = groundProbe;
            ikBlend = 0f;
            groundedOffsetCaptured = false;
            soleClearanceCaptured = false;
            hasSmoothedPlaneDelta = false;
            lastPelvisDrop = 0f;
            samples[0] = FootGroundSample.None;
            samples[1] = FootGroundSample.None;
        }

        /// <summary>
        /// Measures the neutral rig: leg lengths, each boot's forward and
        /// sole-up in its own bone space, the lowest sole above the actor
        /// root, and — when a floor is under the boots — how far that sole
        /// floats above it. Call with the clip evaluated at its neutral
        /// pose and no procedural writes applied.
        /// </summary>
        public void Calibrate()
        {
            if (!IsBound)
            {
                return;
            }

            Vector3 actorForward = PlanarForward();
            for (int index = 0; index < legs.Length; index++)
            {
                Leg leg = legs[index];
                leg.Calibrate(actorForward);
                if (leg.IsComplete && TryGetSole((FootSide)index, out float sole))
                    leg.StandingAnkleHeight = Mathf.Max(0f, leg.Foot.position.y - sole);
            }
            ClearGroundHistory();

            Vector3 actorRight = Vector3.Cross(Vector3.up, actorForward);
            arms[0].Calibrate(actorRight, actorForward);
            arms[1].Calibrate(-actorRight, actorForward);

            groundedOffsetCaptured = false;
            soleClearanceCaptured = false;
            if (!TryGetLowestSole(out float lowestSole))
            {
                return;
            }

            groundedFootHeightOffset = lowestSole - actorRoot.position.y;
            groundedOffsetCaptured = true;
            CaptureSoleClearance(lowestSole);
        }

        /// <summary>The bus route puts the pedestrian root on its support.
        /// A body first sampled above the road can otherwise keep the whole
        /// cabin height as its shoe clearance after returning to the street.</summary>
        internal void UseRouteGroundReference()
        {
            soleClearance = probe != null && probe.HasSoleRenderers
                ? 0f : Mathf.Max(0f, groundedFootHeightOffset);
            soleClearanceCaptured = true;
            ClearGroundHistory();
        }

        private void ClearGroundHistory()
        {
            for (int i = 0; i < legs.Length; i++) legs[i].HasSmoothedTarget = false;
            hasSmoothedPlaneDelta = false;
        }

        internal bool TryGetRenderedSoleHeight(out float height)
        {
            height = 0f;
            return probe != null && probe.TryGetLowestSoleHeight(out height);
        }

        /// <summary>
        /// Puts every bone the layer wrote back to the clip pose. Safe to
        /// call when nothing was written.
        /// </summary>
        public void Restore()
        {
            if (!baseCaptured)
            {
                return;
            }

            for (int index = 0; index < basePoses.Length; index++)
            {
                basePoses[index].Restore();
            }

            baseCaptured = false;
        }

        /// <summary>Forgets the blend-in so the legs fade back in gently.</summary>
        public void ResetBlend()
        {
            ResetSupport();
            ikBlend = 0f;
            for (int index = 0; index < legs.Length; index++)
                legs[index].ResetHingeRoll();
        }

        /// <summary>
        /// Keeps what the layer wrote: the next <see cref="Restore"/> puts
        /// nothing back. For the moment the ragdoll takes the bones as
        /// they are — the brace pose, not the clip under it.
        /// </summary>
        public void ForgetBase()
        {
            baseCaptured = false;
        }

        /// <summary>
        /// Holds a boot's sole at a world position while it is planted
        /// (a balance step's stance foot). Released automatically when the
        /// target leaves the leg's reach.
        /// </summary>
        public void LockFoot(FootSide side, Vector3 worldSolePosition)
        {
            legs[(int)side].Lock(worldSolePosition);
        }

        public void ReleaseFoot(FootSide side)
        {
            legs[(int)side].Release(registry != null);
        }

        /// <summary>
        /// A recovery step in flight: this boot's ankle goes to the world
        /// XZ given, lifted by <paramref name="liftMetres"/> above where the
        /// ground would put it, at full solve weight whatever the clip's
        /// plant says — the balance model owns this foot until the step
        /// lands.
        /// </summary>
        public void SetStepTarget(
            FootSide side,
            Vector3 worldPosition,
            float liftMetres, float startAnkleY = 0f, float landingBlend = 1f)
        {
            stepStartAnkleY = startAnkleY;
            stepLandingBlend = landingBlend;
            stepActive = true;
            stepSide = side;
            stepWorldPosition = worldPosition;
            stepLift = Mathf.Max(0f, liftMetres);
        }

        public void ClearStepTarget()
        {
            stepActive = false;
            stepLift = 0f;
        }

        public bool HasStepTarget => stepActive;

        private bool stepActive;
        private FootSide stepSide;
        private Vector3 stepWorldPosition;
        private float stepStartAnkleY;
        private float stepLandingBlend;
        private float stepLift;

        /// <summary>
        /// The arm chains a wall hand can reach with. Optional: a rig
        /// without registered forearms simply never reaches.
        /// </summary>
        public void BindArms(
            Transform leftForearm,
            Transform leftHand,
            Transform rightForearm,
            Transform rightHand)
        {
            arms[0].Bind(leftUpperArm, leftForearm, leftHand);
            arms[1].Bind(rightUpperArm, rightForearm, rightHand);
        }

        /// <summary>The neck and head the rise lifts. Optional.</summary>
        public void BindHead(Transform neckBone, Transform headBone)
        {
            neck = neckBone;
            head = headBone;
            leftBrow = head != null ? NpcAttentionHeadLayer.FindBone(head, "face.brow.L") : null;
            rightBrow = head != null ? NpcAttentionHeadLayer.FindBone(head, "face.brow.R") : null;
            if (head != null)
            {
                headLocalUp = head.InverseTransformDirection(Vector3.up);
                headLocalRight = head.InverseTransformDirection(Vector3.Cross(Vector3.up, PlanarForward()));
            }
        }

        /// <summary>
        /// The mouth anchor the nausea's hand goes to. Optional: a rig
        /// without one never brings a hand up.
        /// </summary>
        public void BindMouth(Transform mouthAnchor)
        {
            mouth = mouthAnchor;
        }

        /// <summary>
        /// The reaching hands: the wall hand, and each hand's own target
        /// (the ground in a topple). Where two reaches want one arm the
        /// heavier one is solved. Runs after the legs so the shoulder it
        /// reaches from is where the lean put it.
        /// </summary>
        private void ApplyArmReaches(in Player3DProceduralLayerInput input)
        {
            PlayerArmReachPose wall = input.WallReach.ToArmReach();
            PlayerArmReachPose left = input.LeftReach;
            PlayerArmReachPose right = input.RightReach;
            if (wall.Active)
            {
                if (wall.RightHand)
                {
                    right = Heavier(wall, right);
                }
                else
                {
                    left = Heavier(wall, left);
                }
            }

            if (input.MouthReachWeight > 0.0001f && mouth != null)
            {
                right = Heavier(BuildMouthReach(input.MouthReachWeight), right);
            }

            // A spasm draws an already raised hand around from the brow to the temple.
            float headReach = Mathf.Lerp(input.BrowWeight, 1f, input.TempleWeight);
            if (headReach > 0f && !wall.Active && head != null && handAnatomy != null && arms[0].IsComplete)
                ApplyHeadContact(false, headReach * ikBlend, input.TempleWeight / headReach);
            else
                ApplyArmReach(left, false);
            ApplyArmReach(right, true);
        }

        /// <summary>
        /// The right hand over the mouth, as a reach: the palm a few
        /// centimetres in front of the mouth anchor and turned to face
        /// it, the elbow hinted down and in front of the shoulder —
        /// because the calibrated elbow-back swung onto a target this
        /// high puts the elbow in the ribs or up like a wing. Resolved
        /// here, after the body pose, so the lean and the crouch that
        /// moved the mouth this frame are already in the anchor.
        /// </summary>
        private PlayerArmReachPose BuildMouthReach(float weight)
        {
            Vector3 forward = PlanarForward();
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            Vector3 target = mouth.position +
                             forward * MouthReachForwardMetres +
                             right * MouthReachRightMetres -
                             Vector3.up * MouthReachDownMetres;
            Arm arm = arms[1];
            Vector3 shoulder = arm.Upper != null ? arm.Upper.position : target;
            Vector3 elbowHint = shoulder +
                                right * MouthElbowRightMetres +
                                forward * MouthElbowForwardMetres -
                                Vector3.up * MouthElbowDownMetres;
            return new PlayerArmReachPose(
                true,
                true,
                target,
                forward,
                weight,
                elbowHintWorld: elbowHint);
        }

        // The bottle stays in the right hand. Sample the lips after the torso
        // and feet have moved so the left palm follows a stagger or a cough.
        internal void CoverMouthAfterSip(float weight)
        {
            if (!mouth || !arms[0].IsComplete || !handAnatomy) return;
            Vector3 forward = PlanarForward();
            Vector3 across = Vector3.Cross(Vector3.up, forward);
            Vector3 palm = mouth.position + forward * .058f - across * (.027f + .025f * (1 - weight));
            Vector3 elbow = arms[0].Upper.position - across * .18f + forward * .21f - Vector3.up * .27f;
            ApplyArmReach(new PlayerArmReachPose(true, false, palm, forward, weight,
                elbowHintWorld: elbow, fingerDirectionWorld: across + Vector3.up * .36f), false);
        }

        private static PlayerArmReachPose Heavier(
            in PlayerArmReachPose first,
            in PlayerArmReachPose second)
        {
            if (!second.Active)
            {
                return first;
            }

            if (!first.Active)
            {
                return second;
            }

            return second.Weight > first.Weight ? second : first;
        }

        /// <summary>
        /// One hand to its target: the palm goes to the point at the
        /// pose's weight, elbow hinted below and behind the shoulder by
        /// the pose's own amounts, palm turned to the surface.
        /// </summary>
        private void ApplyArmReach(in PlayerArmReachPose reach, bool rightArm)
        {
            if (!reach.Active || reach.Weight <= 0.0001f)
            {
                return;
            }

            Arm arm = arms[rightArm ? 1 : 0];
            if (!arm.IsComplete)
            {
                return;
            }

            Vector3 shoulder = arm.Upper.position;
            Vector3 target = PlayerWallContactRules.ClampToReach(
                shoulder,
                reach.WorldPosition,
                arm.Length);
            Vector3 normal = reach.WorldNormal.sqrMagnitude > 0.0001f
                ? reach.WorldNormal.normalized
                : Vector3.forward;
            if (reach.FingerDirectionWorld.HasValue && handAnatomy && reach.ElbowHintWorld.HasValue)
            {
                var frame = handAnatomy.GetAnatomicalFrame(!rightArm);
                Vector3 fingers = reach.FingerDirectionWorld.Value.normalized;
                Quaternion contact = frame.ResolveHandRotation(-normal, fingers);
                float weight = reach.Weight * ikBlend;
                Vector3 wrist = frame.ResolveHandPosition(reach.WorldPosition, contact);
                LimbTwoBoneIk.Solve(arm.Upper, arm.Forearm, arm.Hand, wrist, Quaternion.identity,
                    reach.ElbowHintWorld.Value, weight, .98f, false);
                Vector3 along = (arm.Hand.position - arm.Forearm.position).normalized;
                Vector3 distal = Vector3.RotateTowards(along, fingers, 38f * Mathf.Deg2Rad, 0f);
                TurnPalm(arm, frame, along, frame.ResolveHandRotation(-normal, distal), weight);
                return;
            }
            Vector3 palmNow = arm.PalmDirection();
            Quaternion handRotation = arm.Hand.rotation;
            if (palmNow.sqrMagnitude > 0.0001f)
            {
                handRotation = Quaternion.FromToRotation(palmNow, -normal) *
                               handRotation;
            }

            // The elbow points the way the upper arm's back will face
            // once the arm is swung onto its target by the least
            // rotation — the same rule as the knee: no twist asked of
            // the shoulder, and the actor's planar back (meaningless to
            // an arm on a lying body) never consulted.
            Vector3 elbowBack = Quaternion.FromToRotation(
                                    arm.Hand.position - shoulder,
                                    target - shoulder) *
                                arm.ElbowBack();
            Vector3 hint = reach.ElbowHintWorld ??
                           arm.Forearm.position +
                           elbowBack * ElbowHintBackMetres;
            LimbTwoBoneIk.Solve(
                arm.Upper,
                arm.Forearm,
                arm.Hand,
                target,
                handRotation,
                hint,
                reach.Weight * ikBlend,
                float.PositiveInfinity,
                true);
            if (!reach.ElbowHintWorld.HasValue)
            {
                // A reach that placed its own elbow is not then rolled
                // back toward the hanging arm's bend plane.
                AlignHingeRoll(arm.Upper, arm.Forearm, arm.Hand, arm.ElbowBack(), reach.Weight * ikBlend);
            }
        }

        /// <summary>The calibrated knee-forward direction of one leg, for probes.</summary>
        internal Vector3 DebugKneeForward(FootSide side)
        {
            return legs[(int)side].KneeForward();
        }

        /// <summary>The calibrated elbow-back direction of one arm, for probes.</summary>
        internal Vector3 DebugElbowBack(bool rightArm)
        {
            return arms[rightArm ? 1 : 0].ElbowBack();
        }

        private sealed class Arm
        {
            private Vector3 palmLocal = Vector3.forward;
            private Vector3 elbowBackLocal = Vector3.back;

            public Transform Upper { get; private set; }
            public Transform Forearm { get; private set; }
            public Transform Hand { get; private set; }
            public float Length { get; private set; }
            public bool IsComplete =>
                Upper != null && Forearm != null && Hand != null;

            public void Bind(Transform upper, Transform forearm, Transform hand)
            {
                Upper = upper;
                Forearm = forearm;
                Hand = hand;
                Length = 0f;
            }

            /// <summary>
            /// In the neutral pose the arms hang with the palms toward the
            /// body, so the palm direction is captured as the actor's
            /// inward side in the hand's own space; and the elbow's
            /// anatomical back — mostly behind, a little below — in the
            /// upper arm's, so it turns with the arm wherever it points.
            /// </summary>
            public void Calibrate(Vector3 inwardWorld, Vector3 actorForward)
            {
                if (!IsComplete)
                {
                    return;
                }

                Length = LimbTwoBoneIk.ChainLength(Upper, Forearm, Hand);
                palmLocal = Quaternion.Inverse(Hand.rotation) * inwardWorld;
                Vector3 back = -actorForward * ElbowBackShare +
                               Vector3.down * (1f - ElbowBackShare);
                elbowBackLocal = Quaternion.Inverse(Upper.rotation) *
                                 back.normalized;
            }

            public Vector3 PalmDirection()
            {
                return Hand != null
                    ? Hand.rotation * palmLocal
                    : Vector3.forward;
            }

            /// <summary>Where the elbow should point, in the upper arm's current frame.</summary>
            public Vector3 ElbowBack()
            {
                return Upper != null
                    ? Upper.rotation * elbowBackLocal
                    : Vector3.back;
            }
        }

        public void Apply(
            in Player3DProceduralLayerInput input,
            float deltaTime)
        {
            Restore();
            if (!input.Enabled || !IsBound)
            {
                ResetSupport();
                ikBlend = 0f;
                lastPelvisDrop = 0f;
                return;
            }

            float clampedDelta = Mathf.Max(0f, deltaTime);
            CaptureBase();
            ikBlend = Mathf.MoveTowards(
                ikBlend,
                1f,
                clampedDelta / BlendInSeconds);
            plants[0] = input.PlantLeft;
            plants[1] = input.PlantRight;

            ApplyBodyPose(input);
            CommitStreetSupport(clampedDelta, input);
            if (guidedStepFrame == Time.frameCount)
                ApplyGuidedStep();
            else
                ApplyLegs(input, clampedDelta);
            ApplyArmReaches(input);
        }

        /// <summary>
        /// The rise's late pass, on top of the authored Rise clip: the
        /// pelvis dips (a slump) and wobbles (the top), the head lifts,
        /// the lead boot is solved to its step target while he kneels,
        /// the ordinary leg solve fades in as he stands, and the hands go
        /// to the floor or the knee. No blend-in of its own — the clip
        /// owns the base and the weights come from the rise model.
        /// </summary>
        public void ApplyRise(in Player3DRiseLayerInput input, float deltaTime)
        {
            ResetSupport();
            Restore();
            if (!input.Enabled || !IsBound)
            {
                ikBlend = 0f;
                lastPelvisDrop = 0f;
                return;
            }

            CaptureBase();
            lastPelvisDrop = 0f;
            if (pelvis != null)
            {
                if (Mathf.Abs(input.PelvisOffsetMetres) > 0.00001f)
                {
                    pelvis.position += Vector3.up * input.PelvisOffsetMetres;
                    lastPelvisDrop = input.PelvisOffsetMetres;
                }

                RotateBone(pelvis, Vector3.forward, input.PelvisRollDegrees);
                RotateBone(pelvis, Vector3.right, -input.PelvisPitchDegrees);
            }

            if (input.HeadHold > 0f)
            {
                RotateBone(chest, Vector3.right, 7f * input.HeadHold);
                RotateBone(neck, Vector3.right, 9f * input.HeadHold);
            }
            if (Mathf.Abs(input.HeadLiftDegrees) > 0.00001f)
            {
                RotateBone(
                    neck,
                    Vector3.right,
                    HeadLiftSign * HeadLiftNeckShare * input.HeadLiftDegrees);
                RotateBone(
                    head,
                    Vector3.right,
                    HeadLiftSign * HeadLiftHeadShare * input.HeadLiftDegrees);
            }

            if (input.LegsWeight > 0.0001f)
            {
                // Standing: the boots find the floor under them as the
                // clip brings him up, at the model's weight.
                ikBlend = input.LegsWeight;
                plants[0] = 1f;
                plants[1] = 1f;
                ApplyLegs(
                    StandingRiseInput,
                    Mathf.Max(0f, deltaTime),
                    allowReachDip: false);
            }
            else if (input.StepActive && input.StepWeight > 0.0001f)
            {
                SolveRiseStep(input);
            }

            if (input.LeftKneeActive)
            {
                PlaceKnee(legs[0], input.LeftKneeWorldPosition, input.LeftKneeWeight);
            }

            if (input.RightKneeActive)
            {
                PlaceKnee(legs[1], input.RightKneeWorldPosition, input.RightKneeWeight);
            }

            ikBlend = 1f;
            if (input.FloorSupport > 0f && spine != null && chest != null)
            {
                // Lower the shoulders over the loaded palms while the pelvis
                // remains on its knees. Keep a little flexion in each elbow.
                float shortfall = Mathf.Max(ArmShortfall(arms[0], input.LeftHand),
                    ArmShortfall(arms[1], input.RightHand));
                float pitch = Mathf.Min(22f, Mathf.Rad2Deg * shortfall /
                    Mathf.Max(.15f, Vector3.Distance(spine.position, chest.position)));
                spine.rotation = Quaternion.AngleAxis(pitch * input.FloorSupport,
                    Vector3.Cross(Vector3.up, PlanarForward())) * spine.rotation;
            }
            ApplySupportHand(input, false);
            ApplySupportHand(input, true);
        }

        private static float ArmShortfall(Arm arm, in PlayerArmReachPose hand)
        {
            if (!arm.IsComplete || !hand.Active) return 0f;
            return hand.Weight * Mathf.Max(0f,
                Vector3.Distance(arm.Upper.position, hand.WorldPosition) - arm.Length * 0.92f);
        }

        internal void ApplyWakePoppy(BlackoutWakePoppy flower, Vector3 right, Vector3 forward)
        {
            Arm arm = arms[1];
            if (!baseCaptured || !arm.IsComplete || !handAnatomy || !head || !chest) return;
            Vector3 up = Vector3.up;
            float lift = flower.Lift, recoil = flower.Flinch, flick = flower.Fling;
            float weight = flower.ArmWeight;
            // Keep the stem above the jacket from the first glimpse of the pavement.
            // Only the left palm bears weight behind him during the failed sit-up.
            Vector3 low = Vector3.Lerp(chest.position, pelvis.position, .68f) +
                right * .26f + up * .13f + forward * .12f;
            Vector3 raised = arm.Upper.position + forward * (.39f + .07f * recoil) +
                up * (.065f - .048f * recoil) - right * .052f;
            Vector3 cast = arm.Upper.position + right * .52f + forward * .27f - up * .086f;
            Vector3 pinch = Vector3.Lerp(Vector3.Lerp(low, raised, lift), cast, flick);
            pinch += up * (.07f * Mathf.Sin(Mathf.PI * flick));
            Vector3 axis = (up - forward * (.14f + .16f * lift) + right * (.32f + flick - .47f * lift)).normalized;
            Pose contact = flower.Grip.ResolveCylinderPose(pinch, axis, -right - forward * (.25f - 1.25f * flick));
            Vector3 elbow = arm.Upper.position + right * (.29f + .13f * flick) - up * .35f + forward * .035f;
            Quaternion rest = arm.Hand.rotation;
            LimbTwoBoneIk.Solve(arm.Upper, arm.Forearm, arm.Hand,
                Vector3.Lerp(arm.Hand.position, contact.position, weight), Quaternion.identity,
                Vector3.Lerp(arm.Forearm.position, elbow, weight), 1f, .98f, false);
            AlignHingeRoll(arm.Upper, arm.Forearm, arm.Hand, arm.ElbowBack(), weight);
            arm.Hand.rotation = Quaternion.Slerp(rest, contact.rotation, weight);
            flower.Attach(forward);

            if (flower.Look > 0f)
            {
                Vector3 skullUp = head.TransformDirection(headLocalUp);
                Vector3 sight = Vector3.Cross(head.TransformDirection(headLocalRight), skullUp);
                Vector3 eyes = head.position + skullUp * .125f + sight * .10f;
                Vector3 target = (flower.Bloom - eyes).normalized;
                head.rotation = Quaternion.Slerp(Quaternion.identity,
                    Quaternion.FromToRotation(sight, target), flower.Look) * head.rotation;
            }
            head.rotation = Quaternion.AngleAxis(-23f * recoil, up) *
                Quaternion.AngleAxis(-12f * recoil, right) * head.rotation;
        }

        private void ApplyHeadContact(bool right, float weight, float templeShare)
        {
            Arm arm = arms[right ? 1 : 0];
            AnatomicalHandFrame anatomy = handAnatomy.GetAnatomicalFrame(!right);
            Vector3 up = head.TransformDirection(headLocalUp);
            Vector3 side = head.TransformDirection(headLocalRight);
            Vector3 forward = Vector3.Cross(side, up);
            Vector3 outward = right ? side : -side;

            // In glare the fingers shade the near eyebrow. During a spasm they
            // run up the side of the head, with the heel of the palm below them.
            Vector3 brow = head.position + up * .144f + outward * .055f + forward * .135f;
            Vector3 temple = head.position + up * .130f + outward * .088f + forward * .080f;
            Quaternion shade = anatomy.ResolveHandRotation(-up - forward * .35f, up * .54f - outward);
            // The local skull radius at the outer brow points slightly behind the
            // face. Use that radius for pronation as the wrist comes to rest.
            Vector3 skullCentre = head.position + up * .130f + forward * .045f;
            Vector3 faceUp = up;
            if (templeShare > 0f && leftBrow != null && rightBrow != null && mouth != null)
            {
                Vector3 across = (rightBrow.position - leftBrow.position).normalized;
                Vector3 browCentre = (leftBrow.position + rightBrow.position) * .5f;
                faceUp = Vector3.ProjectOnPlane(browCentre - mouth.position, across).normalized;
                skullCentre = browCentre - Vector3.Cross(across, faceUp) * .09f;
            }
            Vector3 inward = Vector3.ProjectOnPlane(skullCentre - temple, faceUp).normalized;
            Quaternion hold = anatomy.ResolveHandRotation(inward, up + forward * .24f - outward * .16f);
            Quaternion contact = Quaternion.Slerp(shade, hold, templeShare);
            Vector3 palm = Vector3.Lerp(brow, temple, templeShare);
            // Carry the palm around the corner of the forehead as it turns inward.
            palm += (outward + forward) * (.028f * Mathf.Sin(Mathf.PI * templeShare));
            Vector3 target = Vector3.Lerp(arm.Hand.position, anatomy.ResolveHandPosition(palm, contact), weight);
            target += (outward * .09f + forward * .12f) * Mathf.Sin(Mathf.PI * weight);
            Vector3 elbow = arm.Upper.position + outward * Mathf.Lerp(.34f, .17f, templeShare)
                + forward * .25f - Vector3.up * Mathf.Lerp(.12f, .36f, templeShare);
            LimbTwoBoneIk.Solve(arm.Upper, arm.Forearm, arm.Hand, target, Quaternion.identity,
                Vector3.Lerp(arm.Forearm.position, elbow, weight), 1f, .98f, false);

            AlignHingeRoll(arm.Upper, arm.Forearm, arm.Hand, arm.ElbowBack(), weight);

            // Pronation belongs to the forearm. Carry the neutral wrist with it
            // and allow only a small bend towards the contact as the arm rises.
            Vector3 alongArm = (arm.Hand.position - arm.Forearm.position).normalized;
            Vector3 achievedPalm = arm.Hand.position + contact * anatomy.PalmCentreInHand;
            inward = Vector3.ProjectOnPlane(skullCentre - achievedPalm, faceUp).normalized;
            Vector3 normal = Vector3.Lerp(contact * anatomy.PalmNormalInHand, inward, templeShare);
            Vector3 fingers = contact * anatomy.FingerDirectionInHand;
            // Keep the fingertips tangent to the head even when the elbow cannot
            // reach its ideal hint. The forearm supplies the remaining pronation.
            // On a deep forward fold the wrist is still supported from below.
            // Keep the fingers rising along the temple as the brow tips down.
            Vector3 rising = Vector3.Slerp(fingers, Vector3.up, templeShare * .72f);
            Vector3 tangent = Vector3.ProjectOnPlane(rising, normal).normalized;
            Vector3 distal = Vector3.RotateTowards(alongArm, tangent,
                Mathf.Lerp(32f, 38f, templeShare) * Mathf.Deg2Rad, 0f);
            TurnPalm(arm, anatomy, alongArm, anatomy.ResolveHandRotation(normal, distal), weight);
        }

        internal void PlaceRestHeadHand(RestGesture gesture, float time, float amount)
        {
            Arm arm = arms[1];
            float weight = amount * ikBlend;
            if (!baseCaptured || !head || !mouth || !handAnatomy || !arm.IsComplete || weight < .001f) return;
            var anatomy = handAnatomy.GetAnatomicalFrame(false);
            Vector3 up = head.TransformDirection(headLocalUp);
            Vector3 right = head.TransformDirection(headLocalRight);
            Vector3 forward = Vector3.Cross(right, up);
            Vector3 front = PlanarForward();
            Vector3 outside = Vector3.Cross(Vector3.up, front);
            float brush = Mathf.Sin(18f * time) * weight;
            bool behind = gesture == RestGesture.ScratchNape;
            Vector3 palm, inward, fingers;
            if (behind)
            {
                // Reach behind the ear from above, with the elbow out in
                // front of the shoulder. The wrist must clear the collar.
                palm = head.position + .088f * right + (.13f + .012f * brush) * up - .048f * forward;
                inward = forward - .75f * right;
                fingers = -right - .45f * forward - .48f * up;
            }
            else if (gesture == RestGesture.RubNose)
            {
                // The bent index brushes the bridge. The palm stays below it.
                palm = mouth.position + .042f * right + .026f * forward - (.022f - .009f * brush) * up;
                inward = -forward - .5f * right;
                fingers = up - .62f * right - .18f * forward;
            }
            else
            {
                // The socket projects beyond the jaw. Bring the curled pads
                // under the lip while the heel of the palm stays below it.
                palm = mouth.position + (.035f + .006f * brush) * right + .003f * forward - .065f * up;
                inward = -forward - .65f * right + .38f * up;
                fingers = up - .92f * right - .28f * forward;
            }

            // Move the wrist through free space. Interpolating two independent
            // bone rotations would pull the forearm through the coat on entry.
            Quaternion contact = anatomy.ResolveHandRotation(inward, fingers);
            Vector3 wrist = anatomy.ResolveHandPosition(palm, contact);
            Vector3 arc = behind ? .285f * outside + .18f * front : .075f * outside + .268f * front;
            Vector3 target = Vector3.Lerp(arm.Hand.position, wrist, weight) + arc * Mathf.Sin(Mathf.PI * weight);
            Vector3 pole = arm.Upper.position + (behind
                ? .37f * outside + .22f * front + .075f * Vector3.up
                : .04f * outside + .24f * front - .36f * Vector3.up);
            LimbTwoBoneIk.Solve(arm.Upper, arm.Forearm, arm.Hand, target, Quaternion.identity,
                Vector3.Lerp(arm.Forearm.position, pole, weight), 1f, 1f, false);
            AlignHingeRoll(arm.Upper, arm.Forearm, arm.Hand, arm.ElbowBack(), weight);
            Vector3 along = (arm.Hand.position - arm.Forearm.position).normalized;
            Vector3 distal = Vector3.RotateTowards(along, fingers.normalized, 28f * Mathf.Deg2Rad, 0f);
            TurnPalm(arm, anatomy, along, anatomy.ResolveHandRotation(inward, distal), weight);
        }

        internal void ApplyPocketPosture(float amount, float rain)
        {
            float weight = amount * ikBlend;
            if (!baseCaptured || weight <= .0001f) return;

            // Curve mostly through the upper back. Keep the planted pelvis
            // upright and let the eyes see past the raised collar.
            float bend = (8f + 11f * rain) * weight;
            RotateBone(spine, Vector3.right, -.25f * bend);
            RotateBone(chest, Vector3.right, -.75f * bend);
            RotateBone(neck, Vector3.right, -(2f + 3f * rain) * weight);
            RotateBone(head, Vector3.right, (6f + 4f * rain) * weight);
            if (!leftClavicle || !rightClavicle) return;

            Vector3 forward = PlanarForward();
            float lift = (2f + 7f * rain) * weight;
            float round = (5f + 7f * rain) * weight;
            leftClavicle.rotation = Quaternion.AngleAxis(-lift, forward) *
                Quaternion.AngleAxis(round, Vector3.up) * leftClavicle.rotation;
            rightClavicle.rotation = Quaternion.AngleAxis(lift, forward) *
                Quaternion.AngleAxis(-round, Vector3.up) * rightClavicle.rotation;
        }

        internal void PlacePocketHand(bool left, Vector3 wrist, Vector3 elbow, Vector3 fingers,
            Vector3 normal, float amount)
        {
            Arm arm = arms[left ? 0 : 1];
            float weight = amount * ikBlend;
            if (!baseCaptured || !handAnatomy || !arm.IsComplete || weight <= .0001f) return;
            var anatomy = handAnatomy.GetAnatomicalFrame(left);
            LimbTwoBoneIk.Solve(arm.Upper, arm.Forearm, arm.Hand, wrist, Quaternion.identity,
                elbow, weight, .985f, false);
            Vector3 along = (arm.Hand.position - arm.Forearm.position).normalized;
            Vector3 distal = Vector3.RotateTowards(along, fingers.normalized, 51f * Mathf.Deg2Rad, 0f);
            TurnPalm(arm, anatomy, along, anatomy.ResolveHandRotation(normal, distal), weight);
        }

        internal void PlacePassingHand(bool left, PlayerPedestrianContact pass)
        {
            if (!baseCaptured || !handAnatomy || !handAnatomy.FreeForSurface(left)) return;
            Arm arm = arms[left ? 0 : 1];
            if (!arm.IsComplete) return;
            Vector3 forward = PlanarForward();
            Vector3 side = Vector3.Cross(Vector3.up, forward) * (left ? -1f : 1f);
            var shoulder = arm.Upper.position;
            var elbow = pass.Elbow;
            float reach = 0f;
            Vector3 point = default, normal = default;
            if (!pass.Tight && elbow && pass.Partner && pass.Partner.isActiveAndEnabled &&
                !pass.Partner.IsInBus && !pass.Partner.IsScolding && pass.Partner.AuthoredActionWeight <= 0f)
            {
                // Slide down the upper sleeve as the shoulders draw level.
                Vector3 upper = elbow.parent.position;
                Vector3 axis = elbow.position - upper;
                Vector3 centre = upper + axis * Mathf.Lerp(.27f, .56f, pass.Tuck);
                normal = Vector3.ProjectOnPlane(shoulder - centre, axis).normalized;
                point = centre + normal * .063f;
                Vector3 gap = point - shoulder;
                float armLength = LimbTwoBoneIk.ChainLength(arm.Upper, arm.Forearm, arm.Hand);
                if (normal.sqrMagnitude > .9f && Mathf.Abs(normal.y) < .83f)
                    reach = pass.Reach * Mathf.InverseLerp(-.22f, .015f, Vector3.Dot(gap, forward)) *
                        Mathf.InverseLerp(armLength + 1.25f, armLength + .05f, gap.magnitude);
            }
            float tuck = pass.Tuck * (1f - reach) * ikBlend;
            if (tuck > .001f)
            {
                Vector3 wrist = shoulder + forward * .235f - Vector3.up * .32f - side * .04f;
                Vector3 pole = shoulder + Vector3.down * .35f - forward * .22f + side * .08f;
                LimbTwoBoneIk.Solve(arm.Upper, arm.Forearm, arm.Hand, wrist, Quaternion.identity,
                    pole, tuck, .97f, false);
                var frame = handAnatomy.GetAnatomicalFrame(left);
                var along = (arm.Hand.position - arm.Forearm.position).normalized;
                TurnPalm(arm, frame, along, frame.ResolveHandRotation(-side, along), tuck);
            }
            if (reach > .001f)
                PlaceSurfaceHand(new PlayerWallReachPose(!left, point, normal, reach, SurfaceGesture.Sleeve, 0f, 0f));
        }

        // Called after both the leg solve and the coat's wrist path. The
        // anatomical contact is the skin of the palm, not the wrist pivot.
        internal bool PlaceSurfaceHand(in PlayerWallReachPose pose) =>
            baseCaptured && SolveSurfaceHand(pose, ikBlend);

        // DoorUse owns the clip even while locomotion is suspended. Its
        // caller captures and restores the arm and supplies the entire blend.
        internal bool BraceDoor(in PlayerWallReachPose pose, float load = 0f) =>
            IsBound && pose.Gesture == SurfaceGesture.Brace && SolveSurfaceHand(pose, 1f, load);

        private bool SolveSurfaceHand(in PlayerWallReachPose pose, float blend, float load = 0f)
        {
            if (!pose.Surface || !handAnatomy || pose.Weight <= .0001f) return false;
            bool left = !pose.RightHand;
            Arm arm = arms[left ? 0 : 1];
            if (!arm.IsComplete || !handAnatomy.FreeForSurface(left)) return false;
            var frame = handAnatomy.GetAnatomicalFrame(left);
            Vector3 normal = pose.WorldNormal;
            Vector3 forward = PlanarForward();
            Vector3 side = Vector3.Cross(Vector3.up, forward) * (left ? -1f : 1f);
            bool rail = pose.Gesture == SurfaceGesture.Rail;
            bool sleeve = pose.Gesture == SurfaceGesture.Sleeve;
            float front = sleeve ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.2f, .85f, -Vector3.Dot(forward, normal))) :
                pose.Gesture == SurfaceGesture.Brace ? 1f : 0f;
            float progress = pose.Weight * blend;
            float arc = 4f * progress * (1f - progress);
            var collar = left ? leftClavicle : rightClavicle;
            if (collar)
            {
                var raise = Quaternion.AngleAxis((left ? -1f : 1f) * (rail ? -5f : 6f) * progress, forward);
                var lead = Quaternion.AngleAxis((left ? 1f : -1f) * (8f + 6f * front) * progress, Vector3.up);
                collar.rotation = lead * raise * collar.rotation;
            }
            Vector3 fingers = rail ? forward + side * .6f :
                Vector3.Lerp(forward + Vector3.up * .90f, Vector3.up + side * (sleeve ? -.20f : .23f), front);
            fingers = Vector3.ProjectOnPlane(fingers, normal).normalized;
            if (fingers.sqrMagnitude < .5f) fingers = Vector3.ProjectOnPlane(Vector3.up, normal).normalized;
            Quaternion contact = frame.ResolveHandRotation(-normal, fingers);
            var palm = pose.WorldPosition + normal * (handAnatomy.PalmThickness(left) + .0015f);
            Vector3 destination = frame.ResolveHandPosition(palm, contact);
            // A deep reveal can put the panel just past a straight elbow.
            // Shift the shoulder around the spine, keeping the planted stance
            // and the lengths of both arm bones. Solve the latch arm last.
            if (load > 0f && spine)
            {
                Vector3 shoulderArm = arm.Upper.position - spine.position;
                Vector3 wristArm = destination - spine.position;
                float reach = .96f * LimbTwoBoneIk.ChainLength(arm.Upper, arm.Forearm, arm.Hand);
                float divisor = 2f * shoulderArm.magnitude * wristArm.magnitude;
                if (divisor > .001f && (shoulderArm - wristArm).sqrMagnitude > reach * reach)
                {
                    float cosine = (shoulderArm.sqrMagnitude + wristArm.sqrMagnitude - reach * reach) / divisor;
                    float angle = Vector3.Angle(shoulderArm, wristArm) -
                        Mathf.Acos(Mathf.Clamp(cosine, -1f, 1f)) * Mathf.Rad2Deg;
                    spine.rotation = Quaternion.AngleAxis(Mathf.Clamp(angle, 0f, 16f) * load * progress,
                        Vector3.Cross(shoulderArm, wristArm)) * spine.rotation;
                }
            }
            Vector3 shoulder = arm.Upper.position;
            Vector3 pole = shoulder + Vector3.down * (rail ? .19f : sleeve ? .43f : .36f) -
                forward * (.38f - .30f * front) + side * (.12f + (sleeve ? .11f : .20f) * front);
            if (sleeve)
                destination = Vector3.MoveTowards(shoulder, destination,
                    .969f * LimbTwoBoneIk.ChainLength(arm.Upper, arm.Forearm, arm.Hand));
            // Lift over the lip first. During withdrawal the same clearance
            // keeps the fingertips off the side of the rail and coat.
            Vector3 clearance = rail
                ? normal * .115f + Vector3.up * .035f - side * .04f + forward * .10f
                : normal * .052f + Vector3.up * .055f;
            Vector3 wrist = Vector3.Lerp(arm.Hand.position, destination, progress) + arc * clearance;
            LimbTwoBoneIk.Solve(arm.Upper, arm.Forearm, arm.Hand, wrist, Quaternion.identity,
                pole, Mathf.SmoothStep(0f, 1f, progress * 3f), .978f, false);
            var axis = (arm.Hand.position - arm.Forearm.position).normalized;
            TurnPalm(arm, frame, axis, contact, Mathf.SmoothStep(0f, 1f, progress * 1.15f));
            if (sleeve)
            {
                // As a moving shoulder rolls away, let the fingertips peel
                // back rather than fold the wrist to preserve a planar seal.
                Vector3 distal = arm.Hand.rotation * frame.FingerDirectionInHand;
                Vector3 safe = Vector3.RotateTowards(axis, distal, 73f * Mathf.Deg2Rad, 0f);
                arm.Hand.rotation = Quaternion.FromToRotation(distal, safe) * arm.Hand.rotation;
            }
            // Open on approach. Only the fingers beyond a cap curl around it.
            if (rail) handAnatomy.SurfaceCurl(left, pose.Curl * Mathf.SmoothStep(0f, 1f,
                Mathf.InverseLerp(.77f, 1f, progress)));
            // Feedback for the next simulation tick. A fully animated arm can
            // still fall short of a low cap or slip around the end of a wall.
            Vector3 actual = arm.Hand.position + arm.Hand.rotation * frame.PalmCentreInHand;
            return progress >= .90f && (actual - palm).sqrMagnitude < .025f * .025f &&
                Vector3.Dot(arm.Hand.rotation * frame.PalmNormalInHand, -normal) > .85f;
        }

        private static void TurnPalm(Arm arm, AnatomicalHandFrame anatomy, Vector3 alongArm, Quaternion wrist, float weight)
        {
            Vector3 fromPalm = Vector3.ProjectOnPlane(arm.Hand.rotation * anatomy.PalmNormalInHand, alongArm);
            Vector3 toPalm = Vector3.ProjectOnPlane(wrist * anatomy.PalmNormalInHand, alongArm);
            float twist = Vector3.SignedAngle(fromPalm, toPalm, alongArm) * weight;
            arm.Forearm.rotation = Quaternion.AngleAxis(twist, alongArm) * arm.Forearm.rotation;
            arm.Hand.rotation = Quaternion.Slerp(arm.Hand.rotation, wrist, weight);
        }

        private void ApplySupportHand(in Player3DRiseLayerInput input, bool right)
        {
            PlayerArmReachPose hand = right ? input.RightHand : input.LeftHand;
            if (!hand.Active) return;
            FootSide side = right ? FootSide.Right : FootSide.Left;
            Leg leg = legs[(int)side];
            float transfer = side == input.ThighSide ? input.HandOnThigh : 0f;
            if (input.HeadHold > 0f && head != null && handAnatomy != null && arms[right ? 1 : 0].IsComplete)
            {
                if (input.HeadHold < 1f) ApplyArmReach(hand, right);
                ApplyHeadContact(right, input.HeadHold, 1f);
                return;
            }
            if (transfer > 0f && leg.IsComplete)
            {
                // Follow the loaded leg after the pelvis and boot have been solved.
                Vector3 thigh = Vector3.Lerp(leg.Thigh.position, leg.Shin.position, 0.7f);
                Vector3 top = Vector3.ProjectOnPlane(Vector3.up, leg.Shin.position - leg.Thigh.position);
                if (top.sqrMagnitude < 0.01f) top = PlanarForward();
                top.Normalize();
                Vector3 point = Vector3.Lerp(hand.WorldPosition, thigh + top * 0.065f, transfer);
                hand = new PlayerArmReachPose(true, right, point,
                    Vector3.Slerp(hand.WorldNormal, top, transfer), hand.Weight);
            }
            ApplyArmReach(hand, right);
        }

        /// <summary>
        /// A crawling knee: the thigh is turned from the hip so the knee
        /// points at its spot (the thigh's length decides where it lands;
        /// the presentation brings the hips down so that is on the
        /// floor), and the shin is laid flat behind it along the floor,
        /// trailing.
        /// </summary>
        private void PlaceKnee(Leg leg, Vector3 kneeWorld, float weight)
        {
            if (!leg.IsComplete || weight <= 0.0001f)
            {
                return;
            }

            // A thigh has one length: aimed at a spot nearer the hip than
            // that, the knee would overshoot it — into the floor. The
            // spot's HEIGHT is what matters (the floor, or the arc over
            // it), so the spot is pushed out along its own planar
            // direction until the thigh reaches it at that height; a
            // spot the hips are too high for is taken straight below.
            Vector3 hip = leg.Thigh.position;
            float thighLength = Vector3.Distance(hip, leg.Shin.position);
            Vector3 planar = kneeWorld - hip;
            planar.y = 0f;
            float vertical = hip.y - kneeWorld.y;
            if (vertical >= thighLength * 0.98f)
            {
                kneeWorld = new Vector3(hip.x, hip.y - thighLength, hip.z);
            }
            else
            {
                float needed = Mathf.Sqrt(Mathf.Max(0f, thighLength * thighLength - vertical * vertical));
                Vector3 direction = planar.sqrMagnitude > 0.000001f
                    ? planar.normalized
                    : PlanarForwardStatic(leg);
                kneeWorld = new Vector3(
                    hip.x + direction.x * needed,
                    kneeWorld.y,
                    hip.z + direction.z * needed);
            }

            AimBone(leg.Thigh, leg.Shin.position, kneeWorld, weight);
            float shinLength = Vector3.Distance(leg.Shin.position, leg.Foot.position);
            Vector3 back = -PlanarForward();
            Vector3 footTarget = leg.Shin.position + back * shinLength;
            AimBone(leg.Shin, leg.Foot.position, footTarget, weight);
        }

        /// <summary>The way the leg's kneecap points, flattened: where a knee with no planar spot goes.</summary>
        private static Vector3 PlanarForwardStatic(Leg leg)
        {
            Vector3 forward = leg.KneeForward();
            forward.y = 0f;
            return forward.sqrMagnitude > 0.0001f ? forward.normalized : Vector3.forward;
        }

        /// <summary>Turns a bone from its pivot by the least rotation that carries <paramref name="endNow"/> onto the ray to <paramref name="target"/>, blended.</summary>
        private static void AimBone(Transform joint, Vector3 endNow, Vector3 target, float weight)
        {
            Vector3 from = endNow - joint.position;
            Vector3 to = target - joint.position;
            if (from.sqrMagnitude < 0.000001f || to.sqrMagnitude < 0.000001f)
            {
                return;
            }

            Quaternion delta = Quaternion.FromToRotation(from, to);
            joint.rotation = Quaternion.Slerp(Quaternion.identity, delta, Mathf.Clamp01(weight)) *
                             joint.rotation;
        }

        /// <summary>The lead boot to its step target, arcing by the lift.</summary>
        private void SolveRiseStep(in Player3DRiseLayerInput input)
        {
            Leg leg = legs[(int)input.StepSide];
            if (!leg.IsComplete)
            {
                return;
            }

            Vector3 target = input.StepWorldPosition + Vector3.up * (leg.StandingAnkleHeight + input.StepLift);
            SolveRiseAnkle(leg, target, input.StepWeight);
        }

        // Door guidance supplies world ankle targets and the extra height the
        // capsule can gain on a sill while the trailing foot is still below.
        private int guidedStepFrame = -1;
        private Pose guidedLeft, guidedRight;
        private float guidedSillHeight;

        internal void GuideFeet(Pose left, Pose right, float sillHeight = 0f)
        {
            guidedSillHeight = sillHeight;
            guidedLeft = left;
            guidedRight = right;
            guidedStepFrame = Time.frameCount;
        }

        private void ApplyGuidedStep()
        {
            // Yield at the hips before locking a knee on a long stride.
            float drop = Mathf.Max(RequiredDrop(legs[0], guidedLeft.position),
                RequiredDrop(legs[1], guidedRight.position));
            lastPelvisDrop = -Mathf.Clamp(drop, 0f, .085f + guidedSillHeight);
            pelvis.position += Vector3.up * lastPelvisDrop;
            for (int i = 0; i < legs.Length; i++)
            {
                Leg leg = legs[i];
                Pose goal = i == 0 ? guidedLeft : guidedRight;
                leg.Foot.rotation = goal.rotation;
                SolveRiseAnkle(leg, goal.position, 1f, keepBootRotation: true);
            }
        }

        private static float RequiredDrop(Leg leg, Vector3 target)
        {
            Vector3 offset = leg.Thigh.position - target;
            float reach = leg.Length * .985f;
            return offset.y - Mathf.Sqrt(Mathf.Max(0f, reach * reach - offset.x * offset.x - offset.z * offset.z));
        }

        internal void SolveLandingFoot(FootSide side, Vector3 target, float floor, float weight, bool grounded)
        {
            Leg leg = legs[(int)side];
            if (!leg.IsComplete) return;
            if (TryGetSole(side, out float sole))
            {
                float groundedAnkle = floor + leg.Foot.position.y - sole;
                target.y = grounded ? groundedAnkle : Mathf.Max(target.y, groundedAnkle);
            }
            SolveRiseAnkle(leg, target, weight, keepBootRotation: true);
        }

        private void SolveRiseAnkle(Leg leg, Vector3 target, float weight, bool keepBootRotation = false)
        {
            Vector3 hip = leg.Thigh.position;
            float reach = Mathf.Max(
                leg.Length * PlayerFootPlacementRules.DefaultReachFraction,
                Vector3.Distance(hip, leg.Foot.position));
            Vector3 clamped = ClampToReach(hip, target, reach);
            Vector3 hint = KneeHint(leg, hip, clamped);
            Quaternion thighBefore = leg.Thigh.rotation;
            Vector3 thighAxisBefore = leg.Shin.position - leg.Thigh.position;
            Quaternion shinBefore = leg.Shin.rotation;
            Vector3 shinAxisBefore = leg.Foot.position - leg.Shin.position;
            LimbTwoBoneIk.Solve(
                leg.Thigh,
                leg.Shin,
                leg.Foot,
                clamped,
                leg.Foot.rotation,
                hint,
                weight,
                float.PositiveInfinity,
                keepBootRotation);
            PreserveLegTwist(leg, thighBefore, thighAxisBefore, shinBefore, shinAxisBefore);
            AlignHingeRoll(leg.Thigh, leg.Shin, leg.Foot, leg.KneeForward(),
                weight, continuousLeg: leg);
        }

        /// <summary>
        /// A two-bone positional solution does not determine either bone's
        /// rotation about its own length. Near a straight knee the hint's
        /// bend plane can reverse, spinning the mesh while both joints
        /// barely move. Transport both authored frames by the shortest
        /// swing onto their solved axes; retain the solved knee/ankle
        /// positions and the boot's world rotation. Anatomical hip roll is
        /// then aligned relative to that stable authored frame.
        /// </summary>
        private static void PreserveLegTwist(
            Leg leg,
            Quaternion thighBefore,
            Vector3 thighAxisBefore,
            Quaternion shinBefore,
            Vector3 shinAxisBefore)
        {
            Vector3 solvedThighAxis = leg.Shin.position - leg.Thigh.position;
            Vector3 solvedShinAxis = leg.Foot.position - leg.Shin.position;
            if (thighAxisBefore.sqrMagnitude < 0.000001f ||
                solvedThighAxis.sqrMagnitude < 0.000001f ||
                shinAxisBefore.sqrMagnitude < 0.000001f ||
                solvedShinAxis.sqrMagnitude < 0.000001f)
            {
                return;
            }

            Quaternion footWorld = leg.Foot.rotation;
            Quaternion shinWorld = leg.Shin.rotation;
            leg.Thigh.rotation = Quaternion.FromToRotation(thighAxisBefore, solvedThighAxis) * thighBefore;
            leg.Shin.rotation = shinWorld;
            leg.Shin.rotation = Quaternion.FromToRotation(shinAxisBefore, solvedShinAxis) * shinBefore;
            leg.Foot.rotation = footWorld;
        }

        /// <summary>
        /// A knee is a hinge: the shin folds in the thigh's own sagittal
        /// plane, the kneecap facing the way the shin bends away from
        /// straight. The two-bone solve aims the thigh and the shin
        /// independently, so a foot pulled off to the side can leave the
        /// shin swung ROUND the thigh — a knee turned ninety degrees,
        /// which the ragdoll's hinge then snaps back. This rolls the
        /// upper bone about its own length until its bend reference
        /// (the kneecap, the elbow's back) faces the lower bone's fold,
        /// holding the lower bone's world rotation so the tip stays put:
        /// the twist becomes rotation in the hip or the shoulder, where
        /// a body has it. Nothing to do while the joint is nearly
        /// straight.
        /// </summary>
        private static void AlignHingeRoll(
            Transform upper,
            Transform lower,
            Transform tip,
            Vector3 bendReference,
            float weight,
            Leg continuousLeg = null)
        {
            if (upper == null || lower == null || tip == null || weight <= 0.0001f)
            {
                continuousLeg?.ResetHingeRoll();
                return;
            }

            Vector3 axis = lower.position - upper.position;
            if (axis.sqrMagnitude < 0.000001f)
            {
                continuousLeg?.ResetHingeRoll();
                return;
            }

            axis.Normalize();
            // The lower bone folds AWAY from the reference: the shin goes
            // back behind the kneecap, the forearm forward of the elbow.
            Vector3 fold = -Vector3.ProjectOnPlane(tip.position - lower.position, axis);
            Vector3 facing = Vector3.ProjectOnPlane(bendReference, axis);
            if (fold.magnitude < HingeAlignMinimumFoldMetres ||
                facing.sqrMagnitude < 0.000001f)
            {
                continuousLeg?.ResetHingeRoll();
                return;
            }

            // A tiny fold has an ill-conditioned plane. Let that plane take
            // ownership continuously, instead of enabling a full hip twist
            // on the first frame that crosses the minimum bend.
            float alignment = continuousLeg != null ? Mathf.SmoothStep(0f, 1f,
                Mathf.InverseLerp(HingeAlignMinimumFoldMetres,
                    HingeAlignFullFoldMetres, fold.magnitude)) : 1f;
            float roll = Vector3.SignedAngle(facing, fold, axis);
            // SignedAngle switches from +180 to -180 on the same smooth
            // path. Those rotations agree only at full weight: blending
            // them independently makes a partially folded hip jump sides.
            // Keep the raw angle on the leg's continuous branch first.
            if (continuousLeg != null)
                roll = continuousLeg.UnwrapHingeRoll(roll);
            roll *= Mathf.Clamp01(weight) * alignment;
            if (Mathf.Abs(roll) < 0.01f)
            {
                return;
            }

            Quaternion lowerWorld = lower.rotation;
            upper.rotation = Quaternion.AngleAxis(roll, axis) * upper.rotation;
            lower.rotation = lowerWorld;
        }

        /// <summary>Below this fold off straight a hinge has no plane to align to.</summary>
        public const float HingeAlignMinimumFoldMetres = 0.02f;

        /// <summary>A stable fold at which the anatomical hip roll applies fully.</summary>
        public const float HingeAlignFullFoldMetres = 0.06f;

        /// <summary>
        /// Where the knee should point: the way the kneecap will face
        /// once the thigh has been swung to aim the leg at its target by
        /// the least rotation — not the way it faces now, and not the
        /// actor's forward. A hint fixed in the world makes the solver
        /// TWIST the femur to reach it; a leg swung far to the side was
        /// being screwed half a turn in the hip, the mesh with it, and
        /// read as a backward knee. Aiming the hint along the kneecap
        /// asks for no twist at all, and a knee authored backward is
        /// still swung across by the solver's side guard.
        /// </summary>
        private static Vector3 KneeHint(Leg leg, Vector3 hip, Vector3 target)
        {
            Vector3 kneecap = Quaternion.FromToRotation(
                                  leg.Foot.position - hip,
                                  target - hip) *
                              leg.KneeForward();
            return leg.Shin.position +
                   kneecap * KneeHintForward +
                   Vector3.up * KneeHintUp;
        }

        public void Dispose()
        {
            Restore();
            probe?.Dispose();
            probe = null;
            registry = null;
            actorRoot = null;
        }

        private void ApplyBodyPose(in Player3DProceduralLayerInput input)
        {
            // Keep the authored horizontal pelvis anchor: rotations only.
            // Procedural translation here would move the whole scale-100
            // imported rig by a hundred times the intended metres.
            // Roll about the spine chain's local forward is a lean to the
            // RIGHT for a positive angle, as the contract says. Its local
            // right, though, points to the hero's LEFT on the imported
            // rig (measured: +10° about it moved the head 11 cm BACK), so
            // the forward pitch is the negative turn.
            RotateBone(pelvis, Vector3.forward, input.PelvisRollDegrees);
            RotateBone(pelvis, Vector3.right, -input.PelvisPitchDegrees);
            // Spread the same total bend across the lower back and ribcage.
            // Pedestrians with no registered spine keep their original
            // single-chest presentation. Both spine bones share the pelvis's
            // imported local-axis convention.
            float lowerShare = spine != null ? SpineBendShare : 0f;
            RotateBone(spine, Vector3.forward, input.ChestRollDegrees * lowerShare);
            RotateBone(spine, Vector3.right, -input.ChestPitchDegrees * lowerShare);
            RotateBone(chest, Vector3.forward, input.ChestRollDegrees * (1f - lowerShare));
            RotateBone(chest, Vector3.right, -input.ChestPitchDegrees * (1f - lowerShare));

            if (chest != null && head != null && Mathf.Abs(input.TurnLagDegrees) > .01f)
            {
                // Ribcage trails the change in facing while the gaze finds the turn first.
                float lag = input.TurnLagDegrees * ikBlend;
                chest.rotation = Quaternion.AngleAxis(-lag, Vector3.up) * chest.rotation;
                head.rotation = Quaternion.AngleAxis(lag * 1.32f, Vector3.up) * head.rotation;
            }

            // The arms swing in the actor's frame, never the bone's. An
            // imported upper-arm bone's local axes sit at whatever roll
            // Blender gave them — measured on the V2 rig, no local axis
            // is the abduction axis, and a turn about local forward sent
            // both hands backward and into the ribs. Abduction is a turn
            // about the actor's planar forward through the shoulder; a
            // raise to the front is a turn about the actor's right. Both
            // fade in with the layer's own blend so the arms do not snap
            // out on the first frame after a clip hands the body back.
            Vector3 forward = PlanarForward();
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            if (Mathf.Abs(input.ShoulderLift) > .001f && leftClavicle && rightClavicle)
            {
                Quaternion raise = Quaternion.AngleAxis(input.ShoulderLift * ikBlend, forward);
                leftClavicle.rotation = Quaternion.Inverse(raise) * leftClavicle.rotation;
                rightClavicle.rotation = raise * rightClavicle.rotation;
            }
            if (Mathf.Abs(input.WristFollow) > .001f && arms[0].Hand && arms[1].Hand)
            {
                Quaternion follow = Quaternion.AngleAxis(input.WristFollow * ikBlend, right);
                arms[0].Hand.rotation = follow * arms[0].Hand.rotation;
                arms[1].Hand.rotation = Quaternion.Inverse(follow) * arms[1].Hand.rotation;
            }
            if (chest && input.RestYaw != 0f)
                chest.rotation = Quaternion.AngleAxis(input.RestYaw * ikBlend, Vector3.up) * chest.rotation;
            if (head && (input.NeckRoll != 0f || input.EyeLead != 0f))
            {
                float neckShare = neck && input.RestYaw != 0f ? .38f * input.EyeLead : 0f;
                if (neckShare != 0f)
                    neck.rotation = Quaternion.AngleAxis(neckShare * ikBlend, Vector3.up) * neck.rotation;
                head.rotation = Quaternion.AngleAxis(input.NeckRoll * ikBlend, forward) *
                    Quaternion.AngleAxis((input.EyeLead - neckShare) * ikBlend, Vector3.up) * head.rotation;
            }
            float shield = input.BrowWeight * (1f - input.TempleWeight) * ikBlend;
            if (shield > 0f && head != null)
            {
                head.rotation = Quaternion.AngleAxis(-22f * input.GlareSide * shield, Vector3.up) *
                    Quaternion.AngleAxis(10f * shield, right) * head.rotation;
                Transform shoulder = input.GlareSide > 0f ? rightClavicle : leftClavicle;
                float lift = input.GlareSide > 0f ? 12f : -12f;
                if (shoulder != null)
                    shoulder.rotation = Quaternion.AngleAxis(lift * shield, forward) * shoulder.rotation;
            }
            if (input.ShoulderBrace > 0f && leftClavicle != null)
                leftClavicle.rotation = Quaternion.AngleAxis(-15f * input.ShoulderBrace * ikBlend, forward) *
                    leftClavicle.rotation;
            SwingArm(
                leftUpperArm,
                forward,
                right,
                -1f,
                input.LeftArmOutwardDegrees * ikBlend,
                input.LeftArmForwardDegrees * ikBlend);
            SwingArm(
                rightUpperArm,
                forward,
                right,
                1f,
                input.RightArmOutwardDegrees * ikBlend,
                input.RightArmForwardDegrees * ikBlend);
            if (Mathf.Abs(input.GaitElbowFlexDegrees) > .001f)
            {
                FlexGaitElbow(arms[0], input.GaitElbowFlexDegrees * ikBlend);
                FlexGaitElbow(arms[1], input.GaitElbowFlexDegrees * ikBlend);
            }
            if (head != null && Mathf.Abs(input.GaitHeadLiftDegrees) > .001f)
                head.rotation = Quaternion.AngleAxis(-input.GaitHeadLiftDegrees, right) * head.rotation;
        }

        private static void FlexGaitElbow(Arm arm, float degrees)
        {
            if (!arm.IsComplete) return;
            Vector3 upper = arm.Forearm.position - arm.Upper.position;
            Vector3 lower = arm.Hand.position - arm.Forearm.position;
            // Follow the sampled bend plane so the wrist keeps its lateral
            // clearance instead of twisting around a bind-pose axis.
            Vector3 hinge = Vector3.Cross(upper, lower);
            if (hinge.sqrMagnitude < 1e-8f) return;
            float bend = Vector3.Angle(upper, lower);
            float delta = Mathf.Clamp(bend + degrees, 0f, 110f) - bend;
            arm.Forearm.rotation = Quaternion.AngleAxis(delta, hinge.normalized) * arm.Forearm.rotation;
        }

        /// <summary>
        /// Turns an upper arm about world axes through its own pivot.
        /// A hanging arm turned by a positive angle about the actor's
        /// forward moves toward the actor's right (left-handed
        /// <see cref="Quaternion.AngleAxis"/>), so the left arm's outward
        /// is the negative turn; a positive turn about the actor's right
        /// swings a hanging arm backward, so the raise is the negative
        /// turn for both. The raise goes on FIRST, while the arm still
        /// hangs, and the abduction turns the raised arm about the very
        /// axis the raise moved it along — so the hands keep their
        /// forward reach whatever the spread, instead of the raise
        /// degenerating into a roll of the arm once it is out wide.
        /// </summary>
        private static void SwingArm(
            Transform upper,
            Vector3 actorForward,
            Vector3 actorRight,
            float outwardSign,
            float outwardDegrees,
            float forwardDegrees)
        {
            if (upper == null)
            {
                return;
            }

            if (Mathf.Abs(forwardDegrees) > 0.00001f)
            {
                upper.rotation =
                    Quaternion.AngleAxis(-forwardDegrees, actorRight) *
                    upper.rotation;
            }

            if (Mathf.Abs(outwardDegrees) > 0.00001f)
            {
                upper.rotation =
                    Quaternion.AngleAxis(
                        outwardDegrees * outwardSign,
                        actorForward) *
                    upper.rotation;
            }
        }

        /// <param name="allowReachDip">
        /// Whether a boot that cannot reach its target may bring the hips
        /// down to it. False through a rise: the Rise clip and the rise
        /// model own the pelvis there, and a half-kneeling boot is out of
        /// reach by design.
        /// </param>
        private void ApplyLegs(
            in Player3DProceduralLayerInput input,
            float deltaTime,
            bool allowReachDip = true)
        {
            lastPelvisDrop = 0f;
            if (pelvis == null)
            {
                return;
            }

            if (!groundedOffsetCaptured)
            {
                Calibrate();
                if (!groundedOffsetCaptured)
                {
                    return;
                }
            }

            float rootY = actorRoot.position.y;
            float fallbackSole = rootY + groundedFootHeightOffset;
            Vector3 actorForward = PlanarForward();

            // The existing rays run before baking authored footwear, so this frame's
            // heel/toe roll is measured from this frame's support and completed clip.
            for (int index = 0; index < legs.Length; index++)
            {
                Leg leg = legs[index];
                if (!leg.IsComplete || probe == null)
                {
                    samples[index] = FootGroundSample.None;
                    continue;
                }

                Vector3 contact = stepActive && stepSide == (FootSide)index ? stepWorldPosition :
                    leg.Locked ? leg.LockPosition : leg.Foot.position + stride.Offset(index);
                samples[index] = probe.Probe(contact, leg.FootForward(), rootY);
                if (leg.Locked && !samples[index].HasSurface) leg.Release(registry != null);
            }
            boots?.ApplyPose(samples[0], samples[1]);

            // The clip's own lowest sole is the reference every lift is
            // measured from: the planted boot has none, the swinging boot
            // keeps however much the animator gave it.
            bool anySole = false;
            float referenceSole = float.PositiveInfinity;
            for (int index = 0; index < legs.Length; index++)
            {
                Leg leg = legs[index];
                leg.Prepared = false;
                if (!leg.IsComplete)
                {
                    continue;
                }

                leg.SoleY = TryGetSole((FootSide)index, out float soleY)
                    ? soleY
                    : leg.Foot.position.y;
                referenceSole = Mathf.Min(referenceSole, leg.SoleY);
                anySole = true;
            }

            if (!anySole)
            {
                return;
            }

            if (!soleClearanceCaptured)
            {
                CaptureSoleClearance(referenceSole);
            }

            for (int index = 0; index < legs.Length; index++)
            {
                Leg leg = legs[index];
                if (!leg.IsComplete)
                {
                    samples[index] = FootGroundSample.None;
                    continue;
                }

                float plant = plants[index];
                Vector3 anklePosition = leg.Foot.position;
                FootGroundSample sample = samples[index];
                // A balance step supplies its own swing arc over this contact.
                // The underlying Walk clip may still have this same foot raised.
                bool balanceFoot = leg.Locked || (stepActive && stepSide == (FootSide)index);
                float lift = balanceFoot ? 0f : PlayerFootPlacementRules.ClipLift(leg.SoleY, referenceSole);
                float baseSole = sample.HasSurface
                    ? PlayerFootPlacementRules.TargetSoleHeight(
                        PlayerFootPlacementRules.SupportHeight(
                            sample.Kind,
                            sample.HeelY,
                            sample.ToeY,
                            plant),
                        SoleClearance,
                        0f)
                    : fallbackSole;
                if (sample.HasSurface && leg.HasSmoothedTarget && !(streetTread && stride.Load(index) > .55f))
                {
                    // Probe flicker at a tread nosing must not kick a
                    // planted boot; a swinging boot follows freely. Only
                    // the SURFACE is smoothed — the clip's own lift rides
                    // on top unfiltered, or the swing would lag the clip.
                    //
                    // And it is smoothed relative to the ACTOR ROOT, never
                    // in the world. The capsule carries the body down a
                    // stair flight at more than a metre a second; a world
                    // height chasing at the planted rate reads that descent
                    // as ground sinking under a planted boot and falls half
                    // a metre behind in one flight. Both deltas then went
                    // positive, the pelvis pinned at its lift cap, and the
                    // hero came down the stairwell with his boots in the
                    // air and his knees folded double. Held above the root,
                    // his own descent passes through untouched and only a
                    // real change under the foot — a nosing, a kerb — is
                    // rate-limited.
                    baseSole = Mathf.MoveTowards(
                        rootY + leg.SmoothedSoleAboveRoot,
                        baseSole,
                        PlayerFootPlacementRules.MaximumTargetStep(
                            plant,
                            deltaTime));
                }

                float targetSole = baseSole + lift;
                leg.SmoothedSoleAboveRoot = baseSole - rootY;
                leg.HasSmoothedTarget = sample.HasSurface;
                leg.TargetBoneY = targetSole + (anklePosition.y - leg.SoleY);
                leg.Delta = targetSole - leg.SoleY;
                leg.ClipFootRotation = leg.Foot.rotation;
                leg.Prepared = true;
            }

            // The pelvis follows the ground the CAPSULE stands on, not
            // whichever boot found the lower tread. On a floor the two are
            // the same number to the last decimal — both boots probe the
            // surface under him — but on a stair flight the boots straddle
            // two or three risers while the controller walks one hidden
            // ramp, and following the lower boot dives the hips a quarter
            // of a metre ahead of the footfall every step.
            float pelvisDrop;
            if (probe != null &&
                probe.TryProbeActorGround(
                    actorRoot.position,
                    out float actorGroundY,
                    out _))
            {
                float planeDelta = PlayerFootPlacementRules.PelvisPlaneDelta(
                    actorGroundY,
                    SoleClearance,
                    referenceSole);
                // Rate-limited like a boot's own surface, and for the same
                // reason: the ray reads the ground under the capsule's
                // CENTRE, which crosses a kerb's edge a few frames after
                // the controller has already stepped the body up onto it.
                // Raw, that pair of frames would drop the hips a whole kerb
                // and snap them back. The term is measured against the clip
                // plane, which rides the root, so a ramp under him is
                // already a constant here and nothing filters the descent.
                if (hasSmoothedPlaneDelta)
                {
                    planeDelta = Mathf.MoveTowards(
                        smoothedPlaneDelta,
                        planeDelta,
                        PlayerFootPlacementRules.MaximumTargetStep(
                            1f,
                            deltaTime));
                }

                smoothedPlaneDelta = planeDelta;
                hasSmoothedPlaneDelta = true;
                pelvisDrop = PlayerFootPlacementRules.PelvisDrop(
                    planeDelta,
                    planeDelta,
                    input.RunBlend,
                    input.HasRunClip);
            }
            else
            {
                // Nothing walkable under him — a pedestrian bound without a
                // probe, a body over a gap — so the boots are all there is.
                float leftDelta = legs[0].Prepared ? legs[0].Delta : legs[1].Delta;
                float rightDelta = legs[1].Prepared ? legs[1].Delta : legs[0].Delta;
                hasSmoothedPlaneDelta = false;
                pelvisDrop = PlayerFootPlacementRules.PelvisDrop(
                    leftDelta,
                    rightDelta,
                    input.RunBlend,
                    input.HasRunClip);
            }

            // The reach is measured from the hip the GROUND has moved, not
            // from the crouched one: a drunk's squat and his reach for a
            // boot he has thrown wide are two separate demands on the hips
            // and they add, exactly as they did before the ground term
            // existed. Measuring after the crouch would quietly make the
            // deeper of the two the whole answer.
            float reachHipDrop = pelvisDrop;
            pelvisDrop -= input.CrouchMetres;
            // A boot out of its leg's reach from where the hips have just
            // been put brings the hips down to it — a wide drunk stance is
            // a squat, a tread below the flight's ramp is a reach — never
            // the sole up off the ground.
            if (allowReachDip)
            {
                float dip = ReachShortfall(input, actorForward, streetTread ? pelvisDrop : reachHipDrop);
                if (stride.Street)
                {
                    // Damp the extra reach alone. Surface changes, step ownership
                    // and the authored rise and fall of the stride stay separate.
                    if (deltaTime > 0f)
                        streetDip = Mathf.SmoothDamp(streetDip, dip, ref dipRate, .062f, 1.1f, deltaTime);
                    dip = streetDip;
                }
                // A retreating tread can leave leg reach before toe-off,
                // especially on a sprint. Release the trailing boot rather
                // than pulling the hips below the standing knee envelope.
                pelvisDrop -= dip;
                if (streetTread)
                    pelvisDrop = Mathf.Max(pelvisDrop, rootY + .63f - pelvis.position.y);
            }
            lastPelvisDrop = pelvisDrop;
            if (Mathf.Abs(pelvisDrop) > 0.00001f)
            {
                pelvis.position += Vector3.up * pelvisDrop;
            }

            for (int index = 0; index < legs.Length; index++)
            {
                Leg leg = legs[index];
                if (!leg.Prepared)
                {
                    continue;
                }

                bool stepping = stepActive && stepSide == (FootSide)index;
                // The drunk walk's boot is placed by the layer through
                // its whole cycle, swing and stance alike; the sober
                // boot keeps the clip's swing untouched as before.
                bool disordered = input.ForwardGait &&
                                  !stepping &&
                                  !leg.Locked &&
                                  input.HasGaitDisorder(index);
                float weight = stepping
                    ? ikBlend
                    : PlayerFootPlacementRules.IkWeight(
                        ikBlend,
                        input.RunBlend,
                        plants[index]);
                if (disordered || streetTread)
                {
                    weight = Mathf.Max(weight, ikBlend);
                }

                if (weight <= 0.0001f)
                {
                    continue;
                }

                Vector3 footPosition = leg.Foot.position;
                Vector3 target = new Vector3(
                    footPosition.x,
                    leg.TargetBoneY,
                    footPosition.z);
                Vector3 planted = stride.Offset(index);
                if (samples[index].HasSurface)
                {
                    // The last fraction of a horizontal correction can outlive
                    // toe-off. Fade the vertical solve with pressure on the
                    // sole, independently of that residual horizontal offset.
                    if (stride.Street)
                        weight = Mathf.Lerp(weight, ikBlend, stride.Load(index));
                    if (planted.sqrMagnitude > .0000001f)
                    {
                        target += planted;
                        if (!stride.Street) weight = ikBlend;
                    }
                }
                float gaitYaw = samples[index].HasSurface ? stride.Yaw(index) : 0f;
                if (stepping)
                {
                    // The balance model owns this boot: it goes where the
                    // recovery step says, arcing over the ground the probe
                    // found there.
                    target.x = stepWorldPosition.x;
                    target.z = stepWorldPosition.z;
                    target.y = Mathf.Lerp(stepStartAnkleY, target.y, stepLandingBlend) + stepLift;
                }
                else if (leg.Locked)
                {
                    target.x = leg.LockPosition.x;
                    target.z = leg.LockPosition.z;
                }
                else if (disordered)
                {
                    Vector2 offsetLocal = index == 0
                        ? input.LeftFootOffsetLocal
                        : input.RightFootOffsetLocal;
                    Vector3 offsetWorld =
                        Vector3.Cross(Vector3.up, actorForward) * offsetLocal.x +
                        actorForward * offsetLocal.y;
                    // On stairs the solver already applied the bounded
                    // horizontal offset before sampling the tread.
                    if (!streetTread || !stride.Street)
                    {
                        target.x += offsetWorld.x;
                        target.z += offsetWorld.z;
                    }
                    target.y += index == 0 ? input.LeftFootLift : input.RightFootLift;
                    gaitYaw += index == 0 ? input.LeftFootYawDegrees : input.RightFootYawDegrees;
                }

                if (!stepping &&
                    !leg.Locked &&
                    !leg.Releasing &&
                    !disordered && planted.sqrMagnitude < .0000001f && Mathf.Abs(gaitYaw) < .001f &&
                    Mathf.Abs(target.y - footPosition.y) < 0.001f)
                {
                    // The clip already has this boot where the ground is:
                    // leave the authored leg alone rather than re-solving
                    // it into a fractionally different knee.
                    leg.LastAnklePosition = footPosition;
                    leg.HasLastAnklePosition = true;
                    continue;
                }

                Vector3 hip = leg.Thigh.position;
                // Never pull a target closer than the clip's own extension:
                // the authored idle stands almost straight, and a clamp to
                // 98 % of the chain would float every stance boot.
                float reach = Mathf.Max(
                    leg.Length * PlayerFootPlacementRules.DefaultReachFraction,
                    Vector3.Distance(hip, footPosition));
                Vector3 clamped = ClampToReach(hip, target, reach);
                if (leg.Locked && clamped != target)
                {
                    // The stance foot has been carried out of reach; let it
                    // go rather than drag the hip after it.
                    leg.Release(registry != null);
                    target = new Vector3(
                        footPosition.x,
                        leg.TargetBoneY,
                        footPosition.z);
                }

                // A released support returns to the moving clip from its
                // last solved contact. Dropping the lock must not teleport
                // a boot from a wide catching step back below the pelvis.
                bool releasing = !stepping && !leg.Locked && leg.Releasing;
                if (releasing)
                    target = leg.BlendReleasedTarget(target, deltaTime);
                clamped = ClampToReach(hip, target, reach);
                if (streetTread && (releasing || stepping || clamped != target))
                {
                    // A corrective step or release may cross another riser
                    // after the initial probe. Check the final footprint once.
                    var support = probe.Probe(clamped, leg.FootForward(), rootY);
                    if (support.HasSurface)
                    {
                        float floor = Mathf.Max(support.HeelY, support.ToeY) + SoleClearance;
                        float ankleHeight = footPosition.y - pelvisDrop - leg.SoleY;
                        clamped.y = Mathf.Max(clamped.y, floor + ankleHeight);
                        clamped = ClampToReach(hip, clamped, reach);
                    }
                }

                Quaternion footRotation = leg.ClipFootRotation;
                if (Mathf.Abs(gaitYaw) > 0.001f)
                {
                    // The toes turn out about up, before any ramp tilt.
                    footRotation = Quaternion.AngleAxis(gaitYaw, Vector3.up) * footRotation;
                }

                FootGroundSample sample = samples[index];
                if (sample.HasSurface &&
                    sample.Kind == FootSurfaceKind.Ramp)
                {
                    Vector3 soleUp = leg.SoleUp();
                    Quaternion tilt = Quaternion.FromToRotation(
                        soleUp,
                        sample.Normal);
                    tilt.ToAngleAxis(out float tiltAngle, out Vector3 tiltAxis);
                    if (tiltAngle > 180f)
                    {
                        tiltAngle -= 360f;
                    }

                    tilt = Quaternion.AngleAxis(
                        Mathf.Clamp(
                            tiltAngle,
                            -MaximumSoleTiltDegrees,
                            MaximumSoleTiltDegrees),
                        tiltAxis);
                    footRotation = Quaternion.Slerp(
                        footRotation,
                        tilt * footRotation,
                        plants[index]);
                }

                Vector3 hint = KneeHint(leg, hip, clamped);
                Quaternion thighBefore = leg.Thigh.rotation;
                Vector3 thighAxisBefore = leg.Shin.position - leg.Thigh.position;
                Quaternion shinBefore = leg.Shin.rotation;
                Vector3 shinAxisBefore = leg.Foot.position - leg.Shin.position;
                LimbTwoBoneIk.Solve(
                    leg.Thigh,
                    leg.Shin,
                    leg.Foot,
                    clamped,
                    footRotation,
                    hint,
                    weight,
                    float.PositiveInfinity,
                    true);
                // Pedestrians bind this layer without the hero registry;
                // their established leg contract is independent of recovery.
                if (registry != null)
                {
                    PreserveLegTwist(leg, thighBefore, thighAxisBefore, shinBefore, shinAxisBefore);
                }
                AlignHingeRoll(leg.Thigh, leg.Shin, leg.Foot, leg.KneeForward(),
                    weight, continuousLeg: registry != null ? leg : null);
                leg.LastAnklePosition = leg.Foot.position;
                leg.HasLastAnklePosition = true;
            }
            if (stride.Street && !stepActive && deltaTime > 0f)
            {
#if UNITY_EDITOR
                using var soleCost = new PlayerGaitCost(false);
#endif
                for (int i = 0; i < legs.Length; i++)
                {
                    Leg leg = legs[i];
                    if (!leg.Prepared || !samples[i].HasSurface || leg.Locked || leg.Releasing) continue;
                    var residual = stride.Residual(i, leg.Foot, samples[i].HeelY);
                    if (residual.sqrMagnitude > .00000004f) AdjustFootContact(leg, residual);
                }
            }
            CloseFootwearSoles();
        }

        private void AdjustFootContact(Leg leg, Vector3 offset)
        {
            Vector3 hip = leg.Thigh.position;
            Vector3 footPosition = leg.Foot.position;
            float reach = Mathf.Max(leg.Length * PlayerFootPlacementRules.DefaultReachFraction,
                Vector3.Distance(hip, footPosition));
            Vector3 target = ClampToReach(hip, footPosition + offset, reach);
            Quaternion thighBefore = leg.Thigh.rotation;
            Vector3 thighAxisBefore = leg.Shin.position - hip;
            Quaternion shinBefore = leg.Shin.rotation;
            Vector3 shinAxisBefore = footPosition - leg.Shin.position;
            LimbTwoBoneIk.Solve(leg.Thigh, leg.Shin, leg.Foot, target,
                leg.Foot.rotation, KneeHint(leg, hip, target), 1f,
                float.PositiveInfinity, true);
            PreserveLegTwist(leg, thighBefore, thighAxisBefore, shinBefore, shinAxisBefore);
            AlignHingeRoll(leg.Thigh, leg.Shin, leg.Foot, leg.KneeForward(),
                1f, continuousLeg: leg);
            leg.LastAnklePosition = leg.Foot.position;
            leg.HasLastAnklePosition = true;
        }

        private void CloseFootwearSoles()
        {
            if (boots == null || probe == null) return;
            if (ikBlend <= .001f)
            {
                boots.ApplyPose();
                return;
            }

            // Keep the completed, already blended gait's sole height. Updating
            // the authored flex must not move that contact after the leg solve.
            for (int index = 0; index < legs.Length; index++)
            {
                Leg leg = legs[index];
                leg.HasFootwearSole = leg.Prepared && samples[index].HasSurface &&
                    probe.TryGetSoleHeight((FootSide)index,
                        out leg.FootwearSoleY, applyFootwearPose: false);
            }

            // Moving the ankle can finish the existing contact fade. Re-bake
            // that composed sole before the next bounded correction.
            for (int pass = 0; pass < 3; pass++)
            {
                boots.ApplyPose(samples[0], samples[1]);
                bool corrected = false;
                for (int index = 0; index < legs.Length; index++)
                {
                    Leg leg = legs[index];
                    if (!leg.HasFootwearSole || !probe.TryGetSoleHeight((FootSide)index,
                        out float soleY, applyFootwearPose: false)) continue;
                    float difference = leg.FootwearSoleY - soleY;
                    if (Mathf.Abs(difference) <= .0001f) continue;

                    AdjustFootContact(leg, Vector3.up * difference);
                    corrected = true;
                }
                if (!corrected) break;
            }
            boots.ApplyPose(samples[0], samples[1]);
        }

        /// <summary>
        /// How far the hips must come down for a boot to reach its target:
        /// the largest shortfall of any leg whose target lies beyond its
        /// reach from the hip the pelvis drop has ALREADY moved (a hip
        /// lifted onto a kerb has to answer for the foot still on the road
        /// below it).
        ///
        /// A boot the drunk walk has thrown wide or long counts whatever
        /// its phase — that stance is a squat and was tuned as one. A sober
        /// boot counts by its plant instead, so the leg carrying the weight
        /// brings the hips to its tread while the one still swinging down a
        /// flight reaches as far as its leg goes and no further. Following
        /// a swinging boot is how a body ends up diving a whole riser ahead
        /// of its own footfall.
        /// </summary>
        private float ReachShortfall(
            in Player3DProceduralLayerInput input,
            Vector3 actorForward,
            float pelvisDrop)
        {
            float shortfall = 0f;
            Vector3 right = Vector3.Cross(Vector3.up, actorForward);
            float lowestPlant = Mathf.Min(plants[0], plants[1]);
            float highestPlant = Mathf.Max(plants[0], plants[1]);
            for (int index = 0; index < legs.Length; index++)
            {
                Leg leg = legs[index];
                bool stepping = stepActive && stepSide == (FootSide)index;
                if (!leg.Prepared || stepping || leg.Locked)
                {
                    continue;
                }

                bool disordered = input.ForwardGait &&
                                  input.HasGaitDisorder(index);
                float weight = disordered
                    ? 1f
                    : PlayerFootPlacementRules.StanceWeight(
                        plants[index],
                        lowestPlant,
                        highestPlant);
                if (!stride.Street && weight <= 0.0001f && stride.Offset(index).sqrMagnitude < .0000001f) continue;

                Vector3 offsetWorld = samples[index].HasSurface ? stride.Offset(index) : Vector3.zero;
                // Stair disorder is already part of the support anchor.
                // Only the loaded boot can pull the pelvis down a riser.
                if (stride.Street && (!disordered || streetTread)) weight = stride.Load(index);
                else if (offsetWorld.sqrMagnitude > .0000001f) weight = 1f;
                if (disordered && !(streetTread && stride.Street))
                {
                    Vector2 offsetLocal = index == 0
                        ? input.LeftFootOffsetLocal
                        : input.RightFootOffsetLocal;
                    offsetWorld += right * offsetLocal.x +
                                  actorForward * offsetLocal.y;
                }

                Vector3 hip = leg.Thigh.position;
                Vector3 ankle = leg.Foot.position;
                Vector3 planar = new Vector3(
                    ankle.x + offsetWorld.x - hip.x,
                    0f,
                    ankle.z + offsetWorld.z - hip.z);
                float reach = Mathf.Max(
                    leg.Length * PlayerFootPlacementRules.DefaultReachFraction,
                    Vector3.Distance(hip, ankle));
                shortfall = Mathf.Max(
                    shortfall,
                    weight * PlayerFootPlacementRules.ReachShortfall(
                        planar.magnitude,
                        hip.y + pelvisDrop - leg.TargetBoneY,
                        reach));
            }

            return Mathf.Max(0f, shortfall);
        }

        private void CaptureBase()
        {
            basePoses[0] = new BoneLocalPose(pelvis);
            basePoses[1] = new BoneLocalPose(chest);
            basePoses[2] = new BoneLocalPose(leftUpperArm);
            basePoses[3] = new BoneLocalPose(rightUpperArm);
            basePoses[4] = new BoneLocalPose(legs[0].Thigh);
            basePoses[5] = new BoneLocalPose(legs[0].Shin);
            basePoses[6] = new BoneLocalPose(legs[0].Foot);
            basePoses[7] = new BoneLocalPose(legs[1].Thigh);
            basePoses[8] = new BoneLocalPose(legs[1].Shin);
            basePoses[9] = new BoneLocalPose(legs[1].Foot);
            basePoses[10] = new BoneLocalPose(arms[0].Forearm);
            basePoses[11] = new BoneLocalPose(arms[0].Hand);
            basePoses[12] = new BoneLocalPose(arms[1].Forearm);
            basePoses[13] = new BoneLocalPose(arms[1].Hand);
            basePoses[14] = new BoneLocalPose(neck);
            basePoses[15] = new BoneLocalPose(head);
            basePoses[16] = new BoneLocalPose(spine);
            basePoses[17] = new BoneLocalPose(leftClavicle);
            basePoses[18] = new BoneLocalPose(rightClavicle);
            baseCaptured = true;
        }

        private void CaptureSoleClearance(float lowestSole)
        {
            if (probe == null)
            {
                return;
            }

            float rootY = actorRoot.position.y;
            float highestSurface = float.NegativeInfinity;
            for (int index = 0; index < legs.Length; index++)
            {
                Leg leg = legs[index];
                if (!leg.IsComplete)
                {
                    continue;
                }

                FootGroundSample sample = probe.Probe(
                    leg.Foot.position,
                    leg.FootForward(),
                    rootY);
                if (sample.HasSurface)
                {
                    highestSurface = Mathf.Max(highestSurface, sample.HeelY);
                }
            }

            if (float.IsNegativeInfinity(highestSurface))
            {
                return;
            }

            soleClearance = Mathf.Max(0f, lowestSole - highestSurface);
            soleClearanceCaptured = true;
        }

        private bool TryGetSole(FootSide side, out float soleY)
        {
            if (probe != null && probe.TryGetSoleHeight(side, out soleY))
            {
                return true;
            }

            soleY = 0f;
            return false;
        }

        private bool TryGetLowestSole(out float lowestSole)
        {
            if (probe != null && probe.TryGetLowestSoleHeight(out lowestSole))
            {
                return true;
            }

            lowestSole = float.PositiveInfinity;
            for (int index = 0; index < legs.Length; index++)
            {
                Transform foot = legs[index].Foot;
                if (foot != null)
                {
                    lowestSole = Mathf.Min(lowestSole, foot.position.y);
                }
            }

            return !float.IsPositiveInfinity(lowestSole);
        }

        private Vector3 PlanarForward()
        {
            Vector3 forward = actorRoot != null
                ? actorRoot.forward
                : Vector3.forward;
            forward.y = 0f;
            return forward.sqrMagnitude > 0.0001f
                ? forward.normalized
                : Vector3.forward;
        }

        private static void RotateBone(
            Transform bone,
            Vector3 localAxis,
            float degrees)
        {
            if (bone != null && Mathf.Abs(degrees) > 0.00001f)
            {
                bone.localRotation *= Quaternion.AngleAxis(
                    degrees,
                    localAxis);
            }
        }

        private static Vector3 ClampToReach(
            Vector3 hip,
            Vector3 target,
            float reach)
        {
            Vector3 offset = target - hip;
            if (reach <= 0f || offset.sqrMagnitude <= reach * reach)
            {
                return target;
            }

            return hip + offset.normalized * reach;
        }

        private sealed class Leg
        {
            private Vector3 footForwardLocal = Vector3.forward;
            private Vector3 soleUpLocal = Vector3.up;
            private Vector3 kneeForwardLocal = Vector3.forward;
            private bool hasHingeRoll;
            private float unwrappedHingeRoll;

            public Transform Thigh { get; private set; }
            public Transform Shin { get; private set; }
            public Transform Foot { get; private set; }
            public float Length { get; private set; }
            public float StandingAnkleHeight;
            public bool IsComplete =>
                Thigh != null && Shin != null && Foot != null;

            public bool Locked { get; private set; }
            public Vector3 LockPosition { get; private set; }
            public Vector3 LastAnklePosition;
            public bool HasLastAnklePosition;
            private Vector3 releasedFrom;
            private float releaseElapsed = ReleaseSeconds;
            private const float ReleaseSeconds = 0.24f;
            public bool Releasing => releaseElapsed < ReleaseSeconds;

            public float SoleY;
            public float TargetBoneY;
            public float Delta;
            public float FootwearSoleY;
            public bool HasFootwearSole;

            /// <summary>
            /// The smoothed surface target, held above the ACTOR ROOT so
            /// the body's own descent is never mistaken for ground moving
            /// under the boot.
            /// </summary>
            public float SmoothedSoleAboveRoot;
            public bool HasSmoothedTarget;
            public bool Prepared;
            public Quaternion ClipFootRotation;

            public void Bind(Transform thigh, Transform shin, Transform foot)
            {
                Thigh = thigh;
                Shin = shin;
                Foot = foot;
                Length = 0f;
                Locked = false;
                releaseElapsed = ReleaseSeconds;
                HasSmoothedTarget = false;
                Prepared = false;
                ResetHingeRoll();
            }

            public void Calibrate(Vector3 actorForward)
            {
                if (!IsComplete)
                {
                    return;
                }

                Length = LimbTwoBoneIk.ChainLength(Thigh, Shin, Foot);
                Quaternion inverse = Quaternion.Inverse(Foot.rotation);
                footForwardLocal = inverse * actorForward;
                soleUpLocal = inverse * Vector3.up;
                kneeForwardLocal = Quaternion.Inverse(Thigh.rotation) *
                                   actorForward;
                ResetHingeRoll();
            }

            public void ResetHingeRoll()
            {
                hasHingeRoll = false;
            }

            public float UnwrapHingeRoll(float roll)
            {
                unwrappedHingeRoll = hasHingeRoll
                    ? unwrappedHingeRoll + Mathf.DeltaAngle(unwrappedHingeRoll, roll)
                    : roll;
                hasHingeRoll = true;
                return unwrappedHingeRoll;
            }

            /// <summary>
            /// The way the knee bends, in the thigh's current frame: the
            /// actor's forward while he stands, up when the thigh is
            /// horizontal, wherever the thigh carries it when he lies.
            /// </summary>
            public Vector3 KneeForward()
            {
                return Thigh != null
                    ? Thigh.rotation * kneeForwardLocal
                    : Vector3.forward;
            }

            public Vector3 FootForward()
            {
                return Foot != null
                    ? Foot.rotation * footForwardLocal
                    : Vector3.forward;
            }

            public Vector3 SoleUp()
            {
                return Foot != null
                    ? Foot.rotation * soleUpLocal
                    : Vector3.up;
            }

            public void Lock(Vector3 worldPosition)
            {
                Locked = true;
                LockPosition = worldPosition;
                releaseElapsed = ReleaseSeconds;
            }

            public void Release(bool smooth = false)
            {
                if (Locked && smooth && HasLastAnklePosition)
                {
                    releasedFrom = LastAnklePosition;
                    releaseElapsed = 0f;
                }
                Locked = false;
            }

            public Vector3 BlendReleasedTarget(Vector3 target, float deltaTime)
            {
                releaseElapsed = Mathf.Min(ReleaseSeconds, releaseElapsed + Mathf.Max(0f, deltaTime));
                float t = Mathf.SmoothStep(0f, 1f, releaseElapsed / ReleaseSeconds);
                target.x = Mathf.Lerp(releasedFrom.x, target.x, t);
                target.z = Mathf.Lerp(releasedFrom.z, target.z, t);
                return target;
            }
        }

        private readonly struct BoneLocalPose
        {
            private readonly Transform bone;
            private readonly Vector3 localPosition;
            private readonly Quaternion localRotation;

            public BoneLocalPose(Transform boneToCapture)
            {
                bone = boneToCapture;
                localPosition = bone != null
                    ? bone.localPosition
                    : Vector3.zero;
                localRotation = bone != null
                    ? bone.localRotation
                    : Quaternion.identity;
            }

            public void Restore()
            {
                if (bone == null)
                {
                    return;
                }

                bone.localPosition = localPosition;
                bone.localRotation = localRotation;
            }
        }
    }
}
