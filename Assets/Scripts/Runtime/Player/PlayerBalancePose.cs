using UnityEngine;

namespace BarPromenade
{
    /// <summary>
    /// One recovery step for the presentation to draw: which boot, how far
    /// along, and where its sole is going in the hero's frame
    /// (<c>x</c> right, <c>y</c> forward, metres).
    /// </summary>
    public readonly struct PlayerBalanceStepPose
    {
        public PlayerBalanceStepPose(in BalanceStepCommand step)
        {
            Phase = step.Phase;
            Sequence = step.Sequence;
            Side = step.Side;
            Progress = step.Progress;
            FromLocal = step.From;
            ToLocal = step.To;
            Lift = step.Lift;
        }

        public static PlayerBalanceStepPose None => default;

        public bool Active => Phase == BalanceStepPhase.Swing;
        public BalanceStepPhase Phase { get; }
        public int Sequence { get; }
        public FootSide Side { get; }
        public float Progress { get; }
        public Vector2 FromLocal { get; }
        public Vector2 ToLocal { get; }
        public float Lift { get; }
    }

    internal enum SurfaceGesture { None, Brush, Rail, Brace, Catch, Sleeve }

    /// <summary>
    /// A hand reaching for a wall: where the palm goes and how hard it is
    /// holding on.
    /// </summary>
    public readonly struct PlayerWallReachPose
    {
        public PlayerWallReachPose(
            bool active,
            bool rightHand,
            Vector3 worldPosition,
            Vector3 worldNormal,
            float weight)
        {
            Active = active;
            RightHand = rightHand;
            WorldPosition = worldPosition;
            WorldNormal = worldNormal;
            Weight = Mathf.Clamp01(weight);
            Gesture = SurfaceGesture.None;
            Pressure = 0f;
            Curl = 0f;
        }

        public static PlayerWallReachPose None =>
            new PlayerWallReachPose(
                false,
                true,
                Vector3.zero,
                Vector3.forward,
                0f);

        public bool Active { get; }
        public bool RightHand { get; }

        /// <summary>Where the palm goes, world space.</summary>
        public Vector3 WorldPosition { get; }

        /// <summary>The wall's normal, pointing away from it toward the hero.</summary>
        public Vector3 WorldNormal { get; }
        public float Weight { get; }
        internal SurfaceGesture Gesture { get; }
        internal float Pressure { get; }
        internal float Curl { get; }
        internal bool Surface => Gesture != SurfaceGesture.None;

        internal PlayerWallReachPose(bool right, Vector3 point, Vector3 normal, float weight,
            SurfaceGesture gesture, float pressure, float curl)
            : this(true, right, point, normal, weight)
        {
            Gesture = gesture;
            Pressure = pressure;
            Curl = curl;
        }

        /// <summary>The same reach as the general arm target the layer solves.</summary>
        public PlayerArmReachPose ToArmReach()
        {
            return new PlayerArmReachPose(
                Active,
                RightHand,
                WorldPosition,
                WorldNormal,
                Weight);
        }
    }

    /// <summary>
    /// What the balance model wants the body to show this frame. Carried
    /// from the balance controller to the presentation every frame; the
    /// presentation owns how it lands on the bones.
    /// </summary>
    public readonly struct PlayerBalancePose
    {
        public PlayerBalancePose(
            float weight,
            float leanRollDegrees,
            float leanPitchDegrees,
            float instability,
            float armReaction,
            float crouchMetres,
            PlayerBalanceStepPose step,
            PlayerWallReachPose wallReach,
            Vector2 leftFootLocal,
            Vector2 rightFootLocal,
            float torsoRollDegrees = 0f,
            float torsoPitchDegrees = 0f,
            BalancePhase phase = BalancePhase.Steady,
            float braceWeight = 0f,
            Vector2 fallAxisLocal = default,
            PlayerArmReachPose leftBrace = default,
            PlayerArmReachPose rightBrace = default,
            PlayerDrunkGaitPose gait = default,
            PlayerWallReachPose secondReach = default)
        {
            Phase = phase;
            Gait = gait;
            BraceWeight = Mathf.Clamp01(braceWeight);
            FallAxisLocal = fallAxisLocal;
            LeftBrace = leftBrace;
            RightBrace = rightBrace;
            Weight = Mathf.Clamp01(weight);
            LeanRollDegrees = leanRollDegrees;
            LeanPitchDegrees = leanPitchDegrees;
            Instability = Mathf.Clamp01(instability);
            ArmReaction = Mathf.Clamp01(armReaction);
            CrouchMetres = Mathf.Max(0f, crouchMetres);
            Step = step;
            WallReach = wallReach;
            SecondReach = secondReach;
            LeftFootLocal = leftFootLocal;
            RightFootLocal = rightFootLocal;
            TorsoRollDegrees = torsoRollDegrees;
            TorsoPitchDegrees = torsoPitchDegrees;
        }

        /// <summary>Neither balance corrections nor surface contact.</summary>
        public static PlayerBalancePose Neutral =>
            new PlayerBalancePose(
                0f,
                0f,
                0f,
                0f,
                0f,
                0f,
                PlayerBalanceStepPose.None,
                PlayerWallReachPose.None,
                PlayerBalanceModel.DefaultLeftFoot,
                PlayerBalanceModel.DefaultRightFoot);

        /// <summary>How much of the whole pose applies (<c>0..1</c>).</summary>
        public float Weight { get; }

        /// <summary>Pelvis roll toward the lean, degrees, positive right.</summary>
        public float LeanRollDegrees { get; }

        /// <summary>Pelvis pitch, degrees, positive forward.</summary>
        public float LeanPitchDegrees { get; }
        public float Instability { get; }
        public float ArmReaction { get; }
        public float CrouchMetres { get; }
        public PlayerBalanceStepPose Step { get; }
        public PlayerWallReachPose WallReach { get; }
        internal PlayerWallReachPose SecondReach { get; }
        internal PlayerWallReachPose SurfaceHand(bool right)
        {
            if (WallReach.Surface && WallReach.RightHand == right) return WallReach;
            return SecondReach.Surface && SecondReach.RightHand == right ? SecondReach : default;
        }

        // The watch and contextual actions can claim either hand between
        // the balance update and the late pose. Preserve the rest of the body.
        internal PlayerBalancePose WithFreeHands(bool left, bool right)
        {
            var primary = (WallReach.RightHand ? right : left) ? WallReach : default;
            var other = (SecondReach.RightHand ? right : left) ? SecondReach : default;
            if (primary.Active == WallReach.Active && other.Active == SecondReach.Active) return this;
            return new PlayerBalancePose(Weight, LeanRollDegrees, LeanPitchDegrees, Instability,
                ArmReaction, CrouchMetres, Step, primary.Active ? primary : other, LeftFootLocal,
                RightFootLocal, TorsoRollDegrees, TorsoPitchDegrees, Phase, BraceWeight, FallAxisLocal,
                LeftBrace, RightBrace, Gait, primary.Active ? other : default);
        }

        /// <summary>Where the model believes each sole is, hero frame.</summary>
        public Vector2 LeftFootLocal { get; }
        public Vector2 RightFootLocal { get; }

        /// <summary>
        /// The torso's hip-strategy whip, degrees off the legs, in the
        /// sense of the fall it fights: roll positive right, pitch
        /// positive forward.
        /// </summary>
        public float TorsoRollDegrees { get; }
        public float TorsoPitchDegrees { get; }
        public BalancePhase Phase { get; }

        /// <summary>How far the hands have gone out for the ground (<c>0..1</c>).</summary>
        public float BraceWeight { get; }

        /// <summary>Planar direction of the topple, hero frame (x right, y forward).</summary>
        public Vector2 FallAxisLocal { get; }

        /// <summary>Where each bracing hand goes, if it is going anywhere.</summary>
        public PlayerArmReachPose LeftBrace { get; }
        public PlayerArmReachPose RightBrace { get; }

        /// <summary>The drink's disorder of the walk: boot placements, lifts, toe-out, cadence.</summary>
        public PlayerDrunkGaitPose Gait { get; }
    }

    /// <summary>
    /// A hand reaching for something — a wall, the ground: where the palm
    /// goes, which way it faces, and how hard the arm is committed to it.
    /// </summary>
    public readonly struct PlayerArmReachPose
    {
        public PlayerArmReachPose(
            bool active,
            bool rightHand,
            Vector3 worldPosition,
            Vector3 worldNormal,
            float weight,
            float elbowDropMetres = 0.3f,
            float elbowBackMetres = 0.2f,
            Vector3? elbowHintWorld = null,
            Vector3? fingerDirectionWorld = null)
        {
            Active = active;
            RightHand = rightHand;
            WorldPosition = worldPosition;
            WorldNormal = worldNormal;
            Weight = Mathf.Clamp01(weight);
            ElbowDropMetres = elbowDropMetres;
            ElbowBackMetres = elbowBackMetres;
            ElbowHintWorld = elbowHintWorld;
            FingerDirectionWorld = fingerDirectionWorld;
        }

        public static PlayerArmReachPose None => default;

        public bool Active { get; }
        public bool RightHand { get; }

        /// <summary>Where the palm goes, world space.</summary>
        public Vector3 WorldPosition { get; }

        /// <summary>The surface normal at the palm, pointing toward the hero.</summary>
        public Vector3 WorldNormal { get; }
        public float Weight { get; }

        /// <summary>Where the elbow is hinted: this far below and behind the shoulder.</summary>
        public float ElbowDropMetres { get; }
        public float ElbowBackMetres { get; }

        /// <summary>
        /// An explicit world point for the elbow, when the reach knows
        /// better than the arm's calibrated back — a hand up at the face,
        /// where "behind the hanging arm" swung onto the target points the
        /// elbow into the ribs. Null keeps the wall and brace rule.
        /// </summary>
        public Vector3? ElbowHintWorld { get; }

        /// <summary>For measured palm contacts, the axis toward the fingertips.</summary>
        public Vector3? FingerDirectionWorld { get; }
    }

    /// <summary>A presentation that can draw the balance model's pose.</summary>
    public interface IPlayerBalancePresentation
    {
        void SetBalance(in PlayerBalancePose pose);
    }

    /// <summary>
    /// What the rise model wants the body to show this frame on top of
    /// the authored Rise clip: the hands on the floor (or one on the
    /// knee), the boot stepping forward, a dip and a wobble of the pelvis,
    /// the head lifting, and how much of the standing leg solve applies.
    /// Hand offsets are hero-frame metres from each shoulder's ground
    /// point; the presentation finds the floor under them.
    /// </summary>
    public readonly struct PlayerRisePose
    {
        public PlayerRisePose(
            bool active,
            PlayerRiseStage stage,
            float leftHandWeight,
            Vector2 leftHandOffsetLocal,
            float rightHandWeight,
            Vector2 rightHandOffsetLocal,
            bool handOnKnee,
            FootSide kneeSide,
            PlayerRiseStepPose step,
            float pelvisOffsetMetres,
            float pelvisRollDegrees,
            float pelvisPitchDegrees,
            float headLiftDegrees,
            float legsWeight,
            float leftHandLift = 0f,
            float rightHandLift = 0f,
            float stageProgress = 0f,
            bool slumpActive = false,
            PlayerCrawlLimb leftHandCrawl = default,
            PlayerCrawlLimb rightHandCrawl = default,
            PlayerCrawlLimb leftKneeCrawl = default,
            PlayerCrawlLimb rightKneeCrawl = default,
            PlayerRiseRoute route = PlayerRiseRoute.AllFours,
            float handOnKneeWeight = -1f, float headHold = 0f)
        {
            Active = active;
            Stage = stage;
            Route = route;
            HeadHold = headHold;
            LeftHandLift = Mathf.Max(0f, leftHandLift);
            RightHandLift = Mathf.Max(0f, rightHandLift);
            StageProgress = Mathf.Clamp01(stageProgress);
            SlumpActive = slumpActive;
            LeftHandCrawl = leftHandCrawl;
            RightHandCrawl = rightHandCrawl;
            LeftKneeCrawl = leftKneeCrawl;
            RightKneeCrawl = rightKneeCrawl;
            LeftHandWeight = Mathf.Clamp01(leftHandWeight);
            LeftHandOffsetLocal = leftHandOffsetLocal;
            RightHandWeight = Mathf.Clamp01(rightHandWeight);
            RightHandOffsetLocal = rightHandOffsetLocal;
            HandOnKneeWeight = handOnKneeWeight < 0f
                ? (handOnKnee ? 1f : 0f)
                : Mathf.Clamp01(handOnKneeWeight);
            HandOnKnee = HandOnKneeWeight > 0f;
            KneeSide = kneeSide;
            Step = step;
            PelvisOffsetMetres = pelvisOffsetMetres;
            PelvisRollDegrees = pelvisRollDegrees;
            PelvisPitchDegrees = pelvisPitchDegrees;
            HeadLiftDegrees = headLiftDegrees;
            LegsWeight = Mathf.Clamp01(legsWeight);
        }

        public static PlayerRisePose None => default;

        /// <summary>The rise model's output as the presentation wants it.</summary>
        public static PlayerRisePose FromOutput(in PlayerRiseOutput output)
        {
            // Done is the held terminal rise frame, including its last
            // wobble. The owner clears this pose after the locomotion handback.
            bool active = output.Stage >= PlayerRiseStage.Stirring;
            return new PlayerRisePose(
                active,
                output.Stage,
                output.LeftHandWeight,
                output.LeftHandOffsetLocal,
                output.RightHandWeight,
                output.RightHandOffsetLocal,
                output.HandOnKnee,
                output.KneeSide,
                output.Step,
                output.PelvisOffsetMetres,
                output.WobbleLeanDegrees.x,
                output.WobbleLeanDegrees.y,
                output.HeadLiftDegrees,
                output.LegsWeight,
                output.LeftHandLift,
                output.RightHandLift,
                output.StageProgress,
                output.SlumpActive,
                output.LeftHandCrawl,
                output.RightHandCrawl,
                output.LeftKneeCrawl,
                output.RightKneeCrawl,
                output.Route,
                output.HandOnKneeWeight, output.HeadHold);
        }

        /// <summary>How far each hand is held off the floor, metres (a crawl's swinging hand).</summary>
        public float LeftHandLift { get; }
        public float RightHandLift { get; }

        /// <summary>How far through the current stage (<c>0..1</c>), and whether a slump is on.</summary>
        public float StageProgress { get; }
        public bool SlumpActive { get; }

        /// <summary>The crawl's four contacts (planted or swinging, and how far through the swing).</summary>
        public PlayerCrawlLimb LeftHandCrawl { get; }
        public PlayerCrawlLimb RightHandCrawl { get; }
        public PlayerCrawlLimb LeftKneeCrawl { get; }
        public PlayerCrawlLimb RightKneeCrawl { get; }

        public bool Active { get; }
        public PlayerRiseStage Stage { get; }
        public PlayerRiseRoute Route { get; }
        public float HeadHold { get; }
        public float LeftHandWeight { get; }
        public Vector2 LeftHandOffsetLocal { get; }
        public float RightHandWeight { get; }
        public Vector2 RightHandOffsetLocal { get; }
        public bool HandOnKnee { get; }
        public float HandOnKneeWeight { get; }
        public FootSide KneeSide { get; }
        public PlayerRiseStepPose Step { get; }

        /// <summary>A dip of the pelvis below the clip, metres (never positive).</summary>
        public float PelvisOffsetMetres { get; }
        public float PelvisRollDegrees { get; }
        public float PelvisPitchDegrees { get; }
        public float HeadLiftDegrees { get; }
        public float LegsWeight { get; }
    }

    /// <summary>A presentation that can draw the rise model's pose.</summary>
    public interface IPlayerRisePresentation
    {
        void SetRise(in PlayerRisePose pose);
    }
}
