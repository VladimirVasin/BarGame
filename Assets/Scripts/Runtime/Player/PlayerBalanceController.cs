using UnityEngine;

namespace BarPromenade
{
    /// <summary>
    /// Runs the balance model every frame ahead of the motor: gathers what
    /// the world did to the hero last frame (achieved velocity, the wall
    /// he touched, the slope under him, which boot the clip has down, the
    /// kerb ahead of the swinging one), advances the model, hands the root
    /// drift to the motor and the body pose to the presentation.
    ///
    /// It never writes a transform itself. The motor moves the capsule,
    /// the presentation moves the bones, and the status controller owns
    /// the fall the model can latch.
    /// </summary>
    [DefaultExecutionOrder(-10)]
    [DisallowMultipleComponent]
    public sealed class PlayerBalanceController : MonoBehaviour
    {
        public const float SurfaceProbeStartHeight = 0.35f;
        public const float SurfaceProbeDistance = 1f;
        /// <summary>Yaw keeps this much of its rate at full instability.</summary>
        public const float YawScaleAtFullInstability = 0.4f;

        /// <summary>
        /// The brace: where the hands go out for the ground as a topple
        /// passes the point a lunge can save. Each palm aims at the ground
        /// this far ahead of its shoulder along the fall, the shoulders
        /// this far either side of the root, probed from chest height; the
        /// hand on the far side of the fall commits less.
        /// </summary>
        public const float BraceReachAhead = 0.45f;
        public const float BraceShoulderHalfWidth = 0.22f;
        public const float BraceProbeHeight = 1.3f;
        public const float BraceProbeDistance = 1.6f;
        public const float BraceOffHandWeight = 0.7f;
        public const float BracePalmClearance = 0.02f;

        private static readonly RaycastHit[] Hits = new RaycastHit[16];

        private PlayerMotor motor;
        private IPlayerPresentation presentation;
        private IPlayerClipPresentation clipPresentation;
        private IPlayerBalancePresentation balancePresentation;
        private Player3DCharacterPresentation heroPresentation;
        private Player3DRagdollController ragdoll;
        private Transform root;
        private readonly PlayerSurfaceContact surface = new();
        private PlayerBalanceModel model;
        private float intoxication;
        private TravelInertia inertia;
        private TravelBalance travelBalance;
        private bool externalImpulse, steppedOver, tripped;
        private float climb;
        private bool fallsAllowedByLevel;
        private bool frozenByStatus;
        private bool handHolding;
        private PlayerArmReachPose leftBrace = PlayerArmReachPose.None;
        private PlayerArmReachPose rightBrace = PlayerArmReachPose.None;
        private bool initialized;
        private PlayerBalanceOutput lastOutput = PlayerBalanceOutput.Still;

        /// <summary>The wall hand as the presentation is drawing it.</summary>
        public PlayerWallReachPose WallReach => surface.Primary;

        /// <summary>The bracing hands as the presentation is drawing them.</summary>
        public PlayerArmReachPose LeftBrace => leftBrace;
        public PlayerArmReachPose RightBrace => rightBrace;

        /// <summary>The hand is on the wall and taking weight.</summary>
        public bool HandHolding => handHolding;

        public bool IsInitialized => initialized;
        public PlayerBalanceModel Model => model;
        public PlayerBalanceOutput Output => lastOutput;
        public float Instability => lastOutput.Instability;
        public float Intoxication => intoxication;

        /// <summary>The model advanced this frame (not frozen by a clip, a modal, a fall).</summary>
        public bool IsActive { get; private set; }

        // Forced events also use this footing gate. Only voluntary travel can
        // start a spontaneous fall, even if the stagger moves the capsule.
        internal bool Travelling { get; private set; }
        internal float HandSupport => surface.Strength;
        private Vector3 standingOrigin;
        private bool hasStandingOrigin;

        /// <summary>Level, grace, surface and footing allow a fall.</summary>
        public bool FallAllowedNow { get; private set; }

        /// <summary>Angle of the surface under the root, degrees.</summary>
        public float SurfaceAngleDegrees { get; private set; }

        /// <summary>A wall the hand could reach on the side he is tipping to.</summary>
        public bool WallWithinReach { get; private set; }

        /// <summary>World planar normal of that wall, pointing away from it.</summary>
        public Vector3 WallNormal { get; private set; }

        /// <summary>World point on that wall at reach height.</summary>
        public Vector3 WallPoint { get; private set; }

        public void Initialize(
            PlayerRuntime player,
            IWalkableArea area,
            int seed)
        {
            motor = player.Motor;
            presentation = player.Visual;
            clipPresentation = player.Visual as IPlayerClipPresentation;
            balancePresentation = player.Visual as IPlayerBalancePresentation;
            heroPresentation = player.Visual as Player3DCharacterPresentation;
            ragdoll = player.Ragdoll;
            root = player.GameObject != null
                ? player.GameObject.transform
                : transform;
            model = new PlayerBalanceModel(seed);
            gait = new PlayerDrunkGaitModel(seed ^ GaitSeedSalt);
            lastOutput = PlayerBalanceOutput.Still;
            initialized = true;
        }

        /// <summary>The drunk walk draws its own sequence beside the balance model's.</summary>
        public const int GaitSeedSalt = 0x6A17;

        private PlayerDrunkGaitModel gait;
        private PlayerDrunkGaitPose gaitPose;

        /// <summary>The drunk walk's disorder this frame (exactly none sober or frozen).</summary>
        public PlayerDrunkGaitPose GaitPose => gaitPose;
        public PlayerDrunkGaitModel Gait => gait;

        public void SetIntoxication(float normalized)
        {
            intoxication = Mathf.Clamp01(normalized);
        }

        /// <summary>The level is high enough that balance can be lost.</summary>
        public void SetFallsAllowedByLevel(bool allowed)
        {
            fallsAllowedByLevel = allowed;
        }

        /// <summary>The status controller owns the body (a fall is playing).</summary>
        public void SetFrozen(bool frozen)
        {
            frozenByStatus = frozen;
            if (frozen)
            {
                // Freeze on the spot rather than on the next update: the
                // status controller runs after this one, so the fall it
                // begins must not leave a frame of drift or lean behind.
                IsActive = false;
                FallAllowedNow = false;
                ClearSurface();
                leftBrace = PlayerArmReachPose.None;
                rightBrace = PlayerArmReachPose.None;
                if (motor != null)
                {
                    motor.SetBalanceDrift(Vector3.zero);
                    motor.SetBalanceYawScale(1f);
                    motor.SetBalanceHeadingWeave(0f);
                }

                gait?.Reset();
                gaitPose = PlayerDrunkGaitPose.None;
                balancePresentation?.SetBalance(PlayerBalancePose.Neutral);
            }
        }

        /// <summary>Whether the wall hand is taking weight this frame (slice 4).</summary>
        public void SetHandHolding(bool holding)
        {
            handHolding = holding;
        }

        public void ArmGrace(float seconds)
        {
            model?.ArmGrace(seconds);
        }

        public void Reseed(int seed)
        {
            ClearSurface();
            model = new PlayerBalanceModel(seed);
            gait = new PlayerDrunkGaitModel(seed ^ GaitSeedSalt);
            gaitPose = PlayerDrunkGaitPose.None;
            lastOutput = PlayerBalanceOutput.Still;
        }

        public void ResetModel()
        {
            ClearSurface();
            model?.Reset();
            lastOutput = PlayerBalanceOutput.Still;
            balancePresentation?.SetBalance(PlayerBalancePose.Neutral);
        }

        /// <summary>Debug and test seam: latch a fall on the next status update.</summary>
        public void DebugForceLoseBalance(float direction)
        {
            model?.ForceLoseBalance(direction);
            if (model != null)
            {
                lastOutput = model.Output;
            }
        }

        /// <summary>A shove in the hero's frame, metres per second.</summary>
        public void InjectPerturbation(Vector2 localVelocity)
        {
            // Explicit shoves retain the ordinary physical lunge. Ambient
            // sway, braking and turning cannot independently latch a fall.
            externalImpulse |= localVelocity.sqrMagnitude > 0;
            model?.InjectPerturbation(localVelocity);
        }

        /// <summary>
        /// What the ragdoll starts with when the model has latched a
        /// fall: the topple's motion in world space — the centre of
        /// mass's velocity (dipping along the lean), the body's rotation
        /// about the edge of the boots' support, and the axis and pivot
        /// of that rotation.
        /// </summary>
        public PlayerRagdollHandoff BuildRagdollHandoff()
        {
            Vector3 forward = Planar(root.forward, Vector3.forward);
            Vector3 right = Planar(root.right, Vector3.right);
            Vector2 axis = lastOutput.FallAxis;
            Vector3 axisWorld = right * axis.x + forward * axis.y;
            if (axisWorld.sqrMagnitude <= 0.0001f)
            {
                axisWorld = right * lastOutput.FallDirection;
            }

            axisWorld.Normalize();
            Vector2 velocity = lastOutput.FallVelocity;
            Vector3 planar = right * velocity.x + forward * velocity.y;
            float lean = Mathf.Clamp(lastOutput.FallLeanDegrees, 0f, 80f);
            Vector3 linear = planar +
                             Vector3.down *
                             (planar.magnitude * Mathf.Tan(lean * Mathf.Deg2Rad));
            Vector3 angular = Vector3.Cross(Vector3.up, axisWorld) *
                              lastOutput.FallAngularVelocity;
            Vector2 centre = lastOutput.CentreOfPressure;
            Vector3 pivot = root.position + right * centre.x + forward * centre.y;
            return new PlayerRagdollHandoff(
                linear,
                angular,
                axisWorld,
                pivot,
                lastOutput.FallDirection);
        }

        private void Update()
        {
            if (!initialized || motor == null || model == null)
            {
                return;
            }

            bool frozen =
                frozenByStatus ||
                motor.InteractionPoseMoveActive ||
                !motor.InputEnabled ||
                SceneTransitionService.IsTransitioning ||
                BarMinigameModalLock.IsAnyLocked ||
                (presentation != null && presentation.InteractionHandoffLocked) ||
                (clipPresentation != null && clipPresentation.IsClipActive &&
                 (heroPresentation == null || !heroPresentation.MobileDrink)) ||
                (ragdoll != null && ragdoll.IsActive);
            if (frozen)
            {
                if (IsActive && !GameTimeScaleRuntime.IsPaused && !model.LostBalance)
                    ResetModel();
                IsActive = false;
                FallAllowedNow = false;
                ClearSurface();
                leftBrace = PlayerArmReachPose.None;
                rightBrace = PlayerArmReachPose.None;
                motor.SetBalanceDrift(Vector3.zero);
                motor.SetBalanceYawScale(1f);
                motor.SetBalanceHeadingWeave(0f);
                gait?.Reset();
                gaitPose = PlayerDrunkGaitPose.None;
                balancePresentation?.SetBalance(PlayerBalancePose.Neutral);
                return;
            }

            IsActive = true;
            Vector3 forward = Planar(root.forward, Vector3.forward);
            Vector3 right = Planar(root.right, Vector3.right);

            SurfaceAngleDegrees = SampleSurface(root, out Vector3 downhill, out bool supportsFall);
            bool grounded = motor.IsGrounded;
            FallAllowedNow = fallsAllowedByLevel &&
                             grounded &&
                             model.GraceSeconds <= 0f &&
                             supportsFall;

            Vector3 walking = motor.WalkingVelocity;
            float threshold = Travelling ? .035f : .075f;
            Travelling = grounded && walking.sqrMagnitude > threshold * threshold;
            bool resting = !Travelling && grounded && !model.LostBalance;
            if (!resting) hasStandingOrigin = false;
            else if (!hasStandingOrigin || (root.position - standingOrigin).sqrMagnitude > .81f)
            {
                standingOrigin = root.position;
                hasStandingOrigin = true;
            }
            Vector2 velocity = ToLocal(walking, right, forward);
            Vector2 slope = ToLocal(downhill, right, forward) *
                            Mathf.Tan(SurfaceAngleDegrees * Mathf.Deg2Rad);
            PlayerMotorContactSample contact = motor.LastContact;
            Vector2 contactNormal = contact.HasWall
                ? ToLocal(contact.Normal, right, forward)
                : Vector2.zero;

            float plantLeft = 1f;
            float plantRight = 1f;
            float runBlend = 0f;
            float kerbRise = 0f;
            if (heroPresentation != null)
            {
                plantLeft = heroPresentation.LeftFootPlant;
                plantRight = heroPresentation.RightFootPlant;
                runBlend = heroPresentation.RunBlend;
                kerbRise = KerbRiseAhead(plantLeft, plantRight);
            }

            float pressure = GameSessionState.FallPressure;
            surface.Advance(motor, heroPresentation, forward, right, lastOutput, Time.deltaTime, intoxication, resting, pressure);
            climb = motor.StairTread ? Vector3.Dot(walking.normalized, motor.StairTread.transform.forward) :
                SurfaceAngleDegrees > PlayerBalanceRules.MaximumBalanceSurfaceAngle ? -Vector3.Dot(walking.normalized, downhill) : 0;
            // Some clips retain a partial plant for both boots. Use the
            // relative swing selected by KerbRiseAhead, once per edge.
            steppedOver = Mathf.Abs(climb) <= .18f && kerbRise >= PlayerBalanceRules.TripRiseThreshold;
            handHolding = surface.Loaded;
            if (heroPresentation != null) heroPresentation.BackRest = surface.BackRest;
            WallNormal = surface.SupportNormal;
            WallWithinReach = WallNormal.sqrMagnitude > .5f && surface.Primary.Pressure > 0f;
            WallPoint = WallWithinReach ? surface.Primary.WorldPosition : default;
            Vector2 wallNormal = WallWithinReach
                ? ToLocal(WallNormal, right, forward)
                : Vector2.zero;

            var input = new PlayerBalanceInput(
                intoxication,
                velocity,
                motor.CurrentTurnInput,
                runBlend,
                grounded,
                slope,
                contact.HasSideCollision || contact.HasAreaRefusal,
                contactNormal,
                plantLeft,
                plantRight,
                kerbRise,
                FallAllowedNow && (externalImpulse || model.Phase == BalancePhase.Toppling),
                WallWithinReach,
                wallNormal,
                handHolding && WallWithinReach,
                surface.Strength, resting, surface.Catching);
            if (!grounded || model.LostBalance || model.GraceSeconds > 0f)
                ClearInertia();
            else
            {
                Vector2 impulse = inertia.Sample(walking, forward, intoxication, Time.deltaTime);
                float support = 1f - surface.Strength * Mathf.Max(0, Vector2.Dot(impulse.normalized, -wallNormal));
                if (heroPresentation != null)
                    heroPresentation.TravelResponse = new Vector3(inertia.Lean.x, inertia.Lean.y, inertia.Pivot) * support;
                if (FallAllowedNow && Travelling) model.InjectPerturbation(impulse);
            }
            int beforeStumbles = model.Stumbles;
            model.SetTravelPressure(pressure);
            model.Advance(Time.deltaTime, input);
            tripped = model.Stumbles != beforeStumbles;
            externalImpulse = false;
            lastOutput = model.Output;
            UpdateBrace(right, forward);

            // The drunk walk runs on the Walk clip's own cycle, which the
            // presentation reports a frame behind; it draws nothing sober.
            gaitPose = gait != null
                ? gait.Advance(
                    Time.deltaTime,
                    intoxication,
                    heroPresentation != null ? heroPresentation.ForwardGaitCycle : 0f,
                    heroPresentation != null && heroPresentation.ForwardGaitDominant,
                    heroPresentation != null && heroPresentation.StairTravel ? .4f * runBlend : runBlend,
                    heroPresentation != null ? heroPresentation.LocomotionBlend : 0f, pressure)
                : PlayerDrunkGaitPose.None;

            Vector2 drift = lastOutput.DriftVelocity;
            Vector3 worldDrift = right * drift.x + forward * drift.y;
            if (resting && Time.deltaTime > 0f)
            {
                // Allow one small catch, without wandering across the room at idle.
                Vector3 offset = Vector3.ProjectOnPlane(root.position - standingOrigin, Vector3.up);
                float radius = Mathf.Max(.16f, offset.magnitude);
                worldDrift = (Vector3.ClampMagnitude(offset + worldDrift * Time.deltaTime, radius) - offset) / Time.deltaTime;
            }
            motor.SetBalanceDrift(worldDrift);
            motor.SetBalanceYawScale(
                Mathf.Lerp(
                    1f,
                    YawScaleAtFullInstability,
                    lastOutput.Instability));
            // The model's slow weave of the heading bends the line he
            // walks without turning him: the desired velocity, not the yaw.
            motor.SetBalanceHeadingWeave(lastOutput.HeadingWeaveDegrees);

            BalanceStepCommand step = lastOutput.Step;
            var pose = new PlayerBalancePose(
                intoxication > 0f ? 1f : 0f,
                lastOutput.LeanRollDegrees,
                lastOutput.LeanPitchDegrees,
                lastOutput.Instability,
                lastOutput.ArmReaction,
                lastOutput.CrouchMetres,
                new PlayerBalanceStepPose(step),
                surface.Primary,
                lastOutput.LeftFoot,
                lastOutput.RightFoot,
                lastOutput.TorsoReactionDegrees.x,
                lastOutput.TorsoReactionDegrees.y,
                lastOutput.Phase,
                lastOutput.BraceWeight,
                lastOutput.FallAxis,
                leftBrace,
                rightBrace,
                gaitPose,
                surface.Secondary);
            balancePresentation?.SetBalance(pose);
        }

        // Called once by the status owner, after its modal and level gates.
        internal void AdvanceTravelBalance(float dt)
        {
            if (!IsActive || !motor || !motor.isActiveAndEnabled || !motor.IsGrounded ||
                motor.ExternalPushActive || motor.RoadContactClearing || motor.OwnedMovementFrozen ||
                model.LostBalance || model.Phase == BalancePhase.Toppling)
            {
                travelBalance = default;
                return;
            }
            Vector3 walk = motor.WalkingVelocity;
            float speed = walk.magnitude;
            bool moving = speed > (Travelling ? .035f : .075f);
            float value = travelBalance.Advance(GameSessionState.FallPressure, dt, GameSessionState.AlcoholLoad,
                FallAllowedNow && fallsAllowedByLevel, moving, speed, motor.BalanceEffort, motor.CurrentTurnInput,
                surface.Strength, surface.BackRest, climb, motor.InDeepSnow, steppedOver, tripped);
            GameSessionState.FallPressure = value;
            if (value < TravelBalance.Limit) return;
            model.LoseTravelBalance(ToLocal(walk, root.right, root.forward));
            lastOutput = model.Output;
        }

        private void ClearInertia()
        {
            inertia = default;
            if (heroPresentation != null) heroPresentation.TravelResponse = default;
        }

        /// <summary>
        /// The hands go out for the ground as the topple passes the lean
        /// a lunge can still save: each palm aims at the floor ahead of
        /// its own shoulder along the fall, where a ray from chest height
        /// finds a surface, the hand
        /// on the side he is going commits fully and the other less.
        /// </summary>
        private void UpdateBrace(Vector3 right, Vector3 forward)
        {
            float weight = lastOutput.BraceWeight;
            if (weight <= 0f)
            {
                leftBrace = PlayerArmReachPose.None;
                rightBrace = PlayerArmReachPose.None;
                return;
            }

            Vector2 axis = lastOutput.FallAxis;
            Vector3 fallWorld = right * axis.x + forward * axis.y;
            fallWorld = fallWorld.sqrMagnitude > 0.0001f
                ? fallWorld.normalized
                : right;
            float sideBias = Mathf.Abs(axis.x) > 0.15f ? axis.x :
                (lastOutput.Step.Side == FootSide.Right ? 0.15f : -0.15f);
            bool rightSide = sideBias > 0f;
            // In a backward fall turn toward the nearer shoulder. A hand far
            // behind both shoulders cannot take weight.
            float backward = Mathf.Clamp01(-axis.y);
            fallWorld = (fallWorld + right * (rightSide ? 1f : -1f) * backward * 0.65f).normalized;
            float following = Mathf.SmoothStep(0f, BraceOffHandWeight,
                Mathf.InverseLerp(0.20f, 1f, weight)) * (1f - backward * 0.7f);
            bool covered = surface.Primary.Active;
            leftBrace = covered && (!surface.Primary.RightHand || surface.Secondary.Active)
                ? PlayerArmReachPose.None : ProbeBrace(
                false,
                fallWorld,
                right,
                rightSide ? following : weight);
            rightBrace = covered && (surface.Primary.RightHand || surface.Secondary.Active)
                ? PlayerArmReachPose.None : ProbeBrace(
                true,
                fallWorld,
                right,
                rightSide ? weight : following);
        }

        private PlayerArmReachPose ProbeBrace(
            bool rightHand,
            Vector3 fallWorld,
            Vector3 right,
            float weight)
        {
            Vector3 shoulder = root.position +
                               Vector3.up * BraceProbeHeight +
                               right * (rightHand ? BraceShoulderHalfWidth : -BraceShoulderHalfWidth);
            Vector3 start = shoulder + fallWorld * BraceReachAhead;
            Vector3 point = default;
            Vector3 normal = Vector3.up;
            RaycastHit[] hits = Hits;
            // Sample below the soles too: the capsule can ride a little high
            // on level ground, and the next stair tread can be lower.
            int count = Physics.RaycastNonAlloc(
                start,
                Vector3.down,
                hits,
                BraceProbeDistance,
                Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore);
            if (count == hits.Length)
            {
                hits = Physics.RaycastAll(start, Vector3.down, BraceProbeDistance,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                count = hits.Length;
            }
            float closest = float.PositiveInfinity;
            for (int index = 0; index < count; index++)
            {
                RaycastHit hit = hits[index];
                if (hit.collider == null ||
                    hit.collider.transform.IsChildOf(root) ||
                    hit.normal.y <= 0.001f ||
                    hit.distance >= closest)
                {
                    continue;
                }

                closest = hit.distance;
                point = hit.point;
                normal = hit.normal.normalized;
            }

            if (float.IsPositiveInfinity(closest)) return PlayerArmReachPose.None;

            return new PlayerArmReachPose(
                true,
                rightHand,
                point + normal * BracePalmClearance,
                normal,
                weight,
                0.15f,
                0.05f);
        }

        private void OnDisable()
        {
            ClearSurface();
            IsActive = false;
            if (motor != null)
            {
                motor.SetBalanceDrift(Vector3.zero);
                motor.SetBalanceYawScale(1f);
            }

            balancePresentation?.SetBalance(PlayerBalancePose.Neutral);
        }

        internal static float SampleSurface(
            Transform actor,
            out Vector3 downhill,
            out bool supportsFall)
        {
            downhill = Vector3.zero;
            Vector3 origin = actor.position +
                             Vector3.up * SurfaceProbeStartHeight;
            RaycastHit[] surfaceHits = Hits;
            int count = Physics.RaycastNonAlloc(
                origin,
                Vector3.down,
                Hits,
                SurfaceProbeDistance,
                Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore);
            if (count == Hits.Length)
            {
                // A saturated buffer cannot identify the nearest support.
                surfaceHits = Physics.RaycastAll(origin, Vector3.down, SurfaceProbeDistance,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                count = surfaceHits.Length;
            }
            float closest = float.PositiveInfinity;
            Vector3 normal = Vector3.up;
            Collider support = null;
            for (int index = 0; index < count; index++)
            {
                RaycastHit hit = surfaceHits[index];
                if (hit.collider == null ||
                    hit.collider.transform.IsChildOf(actor) ||
                    hit.normal.y <= 0.001f ||
                    hit.distance >= closest)
                {
                    continue;
                }

                closest = hit.distance;
                normal = hit.normal.normalized;
                support = hit.collider;
            }

            float angle = Vector3.Angle(normal, Vector3.up);
            supportsFall = support != null && (angle <= PlayerBalanceRules.MaximumBalanceSurfaceAngle ||
                                               support.TryGetComponent<StairWalkableSurface>(out _));
            if (angle > 0.5f)
            {
                downhill = Vector3.ProjectOnPlane(normal, Vector3.up);
                downhill = downhill.sqrMagnitude > 0.000001f
                    ? downhill.normalized
                    : Vector3.zero;
            }

            return angle;
        }

        private float KerbRiseAhead(float plantLeft, float plantRight)
        {
            FootSide swing = plantLeft <= plantRight
                ? FootSide.Left
                : FootSide.Right;
            FootGroundSample swingSample = swing == FootSide.Left
                ? heroPresentation.LeftFootGround
                : heroPresentation.RightFootGround;
            FootGroundSample stanceSample = swing == FootSide.Left
                ? heroPresentation.RightFootGround
                : heroPresentation.LeftFootGround;
            if (!swingSample.HasSurface || !stanceSample.HasSurface)
            {
                return 0f;
            }

            return Mathf.Max(0f, swingSample.ToeY - stanceSample.HeelY);
        }

        private void ClearSurface()
        {
            ClearInertia();
            surface.Clear();
            travelBalance = default;
            externalImpulse = false;
            if (heroPresentation != null) heroPresentation.BackRest = 0f;
            Travelling = hasStandingOrigin = false;
            handHolding = WallWithinReach = false;
            WallNormal = WallPoint = Vector3.zero;
        }

        private static Vector2 ToLocal(
            Vector3 world,
            Vector3 right,
            Vector3 forward)
        {
            return new Vector2(
                Vector3.Dot(world, right),
                Vector3.Dot(world, forward));
        }

        private static Vector3 Planar(Vector3 value, Vector3 fallback)
        {
            value.y = 0f;
            return value.sqrMagnitude > 0.000001f
                ? value.normalized
                : fallback;
        }
    }
}
