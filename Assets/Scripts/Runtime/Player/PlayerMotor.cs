using UnityEngine;

namespace BarPromenade
{
    public sealed partial class PlayerMotor : MonoBehaviour
    {
        private const float MoveSpeed = 2.6f;
        private const float RunSpeed = 4.2f;
        internal bool HangoverRunRequested { get; private set; }
        private float AvailableRunSpeed => Mathf.Lerp(MoveSpeed, RunSpeed, GameSessionState.Hangover.SprintFraction);
        private const float BackwardMoveSpeed = 1.4f;
        private const float TurnSpeedDegreesPerSecond = 150f;
        private const float InteractionTurnSpeedDegrees = 540f;
        private const float Acceleration = 6.5f;
        private const float Deceleration = 11f;
        internal const float Gravity = 24f;
        private const float AirAcceleration = 1.5f;
        // Shared with the NPC stride tracker, so a passer-by and the hero
        // step to one measure.
        internal const float FootstepStride = 1.35f;
        internal const float RunFootstepStride = 1.58f;
        internal const float FootstepMinimumSpeedSquared = 0.36f;
        private const float FacingThresholdSquared = 0.0004f;
        private const float InteractionStallTimeoutSeconds = 1.5f;
        private const float InteractionProgressDistance = 0.0001f;
        private const float InteractionProgressDegrees = 0.05f;
        private const float DriftGroundBias = 0.001f;

        public const float InteractionPositionTolerance = 0.015f;
        public const float InteractionVerticalTolerance = 0.02f;
        public const float InteractionRotationToleranceDegrees = 0.5f;

        private CharacterController controller;
        private IWalkableArea walkableArea;

        // Temporarily bridge the separately authored walkable rectangles at a shared sill.
        internal IWalkableArea ExchangeWalkableArea(IWalkableArea area)
        {
            var previous = walkableArea;
            walkableArea = area;
            return previous;
        }
        private IPlayerFootstepSurface footstepSurface;
        private IPlayerMotionPresentation presentation;
        internal readonly PlayerPedestrianContact Passing = new();
        internal PlayerBalanceController PassingBalance;
        private float verticalSpeed;
        private float speedMultiplier = 1f;
        private float footstepDistance;
        private const double RunBreathDelay = 5d;
        private double runningSeconds;
        internal bool SustainedRun => runningSeconds >= RunBreathDelay;
        // The balance model's contribution: a root velocity carried
        // through the same constraint and controller as the player's own
        // motion, but never folded into next frame's momentum, so a wall
        // that stops the drift cannot fling him the other way.
        private Vector3 balanceDrift;
        private Vector3 externalPushDirection;
        private bool recoveringFromImpulse;
        private const float ImpulseGroundBraking = 5.8f;
        private float externalPushDistance;
        private float externalPushDuration;
        private float externalPushElapsed;
        private CityPedestrianVehicleTraffic roadTraffic;
        private IntoxicationStatusController roadFall;
        private Vector3 roadOrigin, roadExit, roadDirection;
        private Transform roadVehicle;
        private CityBumperImpact roadImpact;
        private float roadBraceRemaining, roadStall;
        private bool roadClear, roadFallPending;
        internal bool RoadContactClearing => roadTraffic != null && !roadClear;
        internal bool IsClearingFor(Transform driver) => RoadContactClearing && roadVehicle == driver;

        internal bool TryRoadPush(Vector3 exit, CityPedestrianVehicleTraffic traffic, IntoxicationStatusController fall,
            Transform vehicle, CityBumperImpact impact)
        {
            if (RoadContactClearing || !TryApplyExternalPush(impact.Direction, .14f, CityBumperImpact.CatchStepSeconds)) return false;
            ClearRoadContact();
            roadOrigin = transform.position;
            roadExit = exit;
            roadDirection = Vector3.ProjectOnPlane(exit - roadOrigin, Vector3.up).normalized;
            roadImpact = impact;
            roadBraceRemaining = CityBumperImpact.CatchStepSeconds;
            roadFallPending = impact.Knockdown;
            roadVehicle = vehicle;
            roadTraffic = traffic;
            roadFall = fall;
            SetRoadBrace(.2f);
            return true;
        }

        private void SetRoadBrace(float weight)
        {
            if (presentation is Player3DCharacterPresentation rig)
                rig.RoadBrace = transform.InverseTransformDirection(roadImpact.Direction) * weight;
        }

        private void ClearRoadContact()
        {
            if (roadTraffic != null) SetRoadBrace(0f);
            roadTraffic?.ReleaseExit(transform);
            roadTraffic = null;
            roadVehicle = null;
            roadFall = null;
            roadClear = roadFallPending = false;
            roadStall = roadBraceRemaining = 0f;
        }

        private Vector3 AdvanceRoadContact(float dt)
        {
            if (roadVehicle == null)
            {
                ClearRoadContact();
                return Vector3.zero;
            }
            if (roadBraceRemaining > 0f)
            {
                roadBraceRemaining = Mathf.Max(0f, roadBraceRemaining - dt);
                float phase = 1f - roadBraceRemaining / CityBumperImpact.CatchStepSeconds;
                SetRoadBrace(roadImpact.Knockdown ? Mathf.Lerp(.2f, 1f, phase) : Mathf.Sin(Mathf.PI * phase));
                return Vector3.zero;
            }
            if (roadFallPending)
            {
                roadFallPending = false;
                roadFall?.TryRoadFall(roadImpact.Direction);
            }
            SetRoadBrace(0f);
            if ((roadFall != null && roadFall.IsFalling) || !InputEnabled || dt <= 0f) return Vector3.zero;

            Vector3 feet = transform.position;
            Vector3 offset = Vector3.ProjectOnPlane(roadExit - feet, Vector3.up);
            if (!roadClear && (offset.sqrMagnitude < .06f * .06f || !roadTraffic.Blocks(feet, controller.radius + .22f)))
                roadClear = true;
            if (roadClear)
            {
                if (!roadTraffic.Blocks(roadOrigin, controller.radius) || (feet - roadExit).sqrMagnitude > 16f)
                    ClearRoadContact();
                return Vector3.zero;
            }

            Vector3 step = Vector3.ClampMagnitude(offset, 1.35f * dt);
            if (roadTraffic.FreeContactStep(transform, feet, feet + step, controller.radius, roadVehicle) &&
                !roadTraffic.BlocksEscapeSegment(feet, feet + step, controller.radius, roadVehicle))
            {
                transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(offset), 300f * dt);
                if (PlanarVelocity.sqrMagnitude > .01f) roadStall = 0f;
            }
            else step = Vector3.zero;
            roadStall += dt;
            if (roadStall >= .4f)
            {
                roadStall = 0f;
                if (roadTraffic.TryContactExit(transform, roadVehicle, walkableArea, feet, roadDirection, controller.radius, out var exit))
                {
                    roadExit = exit;
                    roadTraffic.ReserveExit(transform, exit, controller.radius);
                }
            }
            return step / dt;
        }
        private float balanceYawScale = 1f;
        private Vector3 momentumVelocity;
        private PlayerMotorContactSample lastContact;
        private bool sideHitThisMove;
        private Vector3 sideHitNormal;
        private Vector3 sideHitPoint;
        private bool interactionPoseMoveActive;
        private int doorStepFrame = -2;
        private int externalInteractionMotionFrame = -1;
        private float interactionPoseStallSeconds;
        private Vector3 lastInteractionPosePosition;
        private Quaternion lastInteractionPoseRotation;

        public bool InputEnabled { get; private set; } = true;
        private object movementConstraintOwner;
        private float ownedMoveScale = 1f, ownedTurnScale = 1f;
        private bool ownedFirearmWalking;
        private bool ownedSprintBlocked;
        private Transform ownedSpacingTarget;
        private float ownedMinimumSpacing;

        /// <summary>Limits voluntary movement while keeping gravity and physical pushes alive.</summary>
        public bool SetOwnedMovementConstraint(object owner, float moveScale, float turnScale,
            Transform spacingTarget = null, float minimumSpacing = 0f, bool firearmWalking = false, bool sprintBlocked = false)
        {
            if (owner == null || (movementConstraintOwner != null && !ReferenceEquals(owner, movementConstraintOwner)))
                return false;
            movementConstraintOwner = owner;
            ownedMoveScale = Mathf.Clamp01(moveScale);
            ownedTurnScale = Mathf.Clamp01(turnScale);
            ownedSpacingTarget = spacingTarget;
            ownedMinimumSpacing = Mathf.Max(0f, minimumSpacing);
            ownedFirearmWalking = firearmWalking;
            ownedSprintBlocked = sprintBlocked;
            if (ownedTurnScale == 0f) targetYawVelocity = 0f;
            if (ownedMoveScale == 0f)
            {
                momentumVelocity = PlanarVelocity = Vector3.zero;
                // A committed action still receives already-owned physical pushes.
                footstepDistance = 0f;
            }
            return true;
        }

        public void ReleaseMovementConstraint(object owner)
        {
            if (owner == null || !ReferenceEquals(owner, movementConstraintOwner)) return;
            movementConstraintOwner = null;
            ownedMoveScale = ownedTurnScale = 1f;
            ownedFirearmWalking = false;
            ownedSprintBlocked = false;
            ownedSpacingTarget = null;
            ownedMinimumSpacing = 0f;
            targetYawVelocity = 0f;
        }

        internal void PreserveExternallyGuidedMotion() => externalInteractionMotionFrame = Time.frameCount;

        /// <summary>
        /// Grounded as of the player's own move this frame. The balance
        /// drift is a second, purely planar move whose collision flags
        /// would otherwise report "nothing below" and stall everything
        /// that asks — the model, the fall gate, the vertical speed.
        /// </summary>
        public bool IsGrounded =>
            controller != null &&
            (controller.isGrounded || groundedAfterMainMove);

        /// <summary>Non-mutating support preflight for a positioned interaction's finite direct approach.</summary>
        internal bool IsInteractionApproachSupported(Vector3 target)
        {
            if (controller == null || walkableArea == null) return controller != null;
            return walkableArea.Contains(target, controller.radius) &&
                (walkableArea.Constrain(transform.position, target, controller.radius) - target).sqrMagnitude <= .000001f;
        }

        private bool groundedAfterMainMove;
        public float SpeedMultiplier => speedMultiplier;
        public Vector3 PlanarVelocity { get; private set; }
        internal Vector3 RequestedPlanarVelocity { get; private set; }
        // Achieved self-propelled displacement, including braking but excluding
        // corrective steps, external pushes and capsule depenetration.
        internal Vector3 WalkingVelocity => momentumVelocity;
        internal float BalanceEffort { get; private set; }
        internal Vector3 BalanceDriftVelocity { get; private set; }
        public bool InteractionPoseMoveActive =>
            interactionPoseMoveActive;
        public bool InteractionPoseMoveStalled { get; private set; }
        private bool ScriptedPushActive => externalPushDuration > externalPushElapsed;
        public bool ExternalPushActive => ScriptedPushActive || recoveringFromImpulse;

        public void Initialize(
            IWalkableArea area,
            IPlayerMotionPresentation visual)
        {
            controller = GetComponent<CharacterController>();
            if (controller != null)
            {
                controller.minMoveDistance = 0f;
            }

            walkableArea = area;
            presentation = visual;
            BindSnowFootContacts(visual);
        }

        public void SetInputEnabled(bool enabled)
        {
            InputEnabled = enabled;
            if (!enabled) runningSeconds = 0f;
            if (enabled)
            {
                CancelInteractionPoseMove();
            }

            if (!enabled)
            {
                StopPlanarMotion();
            }
        }

        /// <summary>
        /// Hands the footstep to whatever the hero is standing ON, if the
        /// area has an opinion. A surface that answers owns the step - sound
        /// and effect both - so an area cannot accidentally double it. When
        /// none answers, <see cref="HeroFootstepGround"/> reads the stamped
        /// floor under the feet, and the plain footstep is the last resort.
        /// </summary>
        public void SetFootstepSurface(IPlayerFootstepSurface surface)
        {
            footstepSurface = surface;
            snowSurface = surface as IPlayerSnowSurface;
            if (snowSurface == null) ResetSnowMotion();
        }

        public void SetSpeedMultiplier(float multiplier)
        {
            speedMultiplier = Mathf.Clamp(multiplier, 0f, 2f);
        }

        /// <summary>The yaw axis the player is holding this frame.</summary>
        public float CurrentTurnInput { get; private set; }

        /// <summary>What the capsule met during its last move.</summary>
        public PlayerMotorContactSample LastContact => lastContact;

        internal bool TryApplyStreetImpulse(Vector3 velocityChange)
        {
            velocityChange.y = 0f;
            if (!isActiveAndEnabled || controller == null || !controller.enabled || !InputEnabled ||
                !IsGrounded || interactionPoseMoveActive || ExternalPushActive || SceneTransitionService.IsTransitioning ||
                GameTimeScaleRuntime.IsPaused || !IsFinite(velocityChange) || velocityChange.sqrMagnitude < .0001f) return false;
            momentumVelocity += velocityChange;
            recoveringFromImpulse = true;
            return true;
        }

        /// <summary>
        /// One short, linearly slowing shove in world space. Distance is its
        /// complete unobstructed travel, independent of frame length. The
        /// capsule and walkable area can stop it; refused travel is discarded.
        /// While it lasts, walking into the shove cannot cancel its contact.
        /// </summary>
        public bool TryApplyExternalPush(
            Vector3 worldDirection,
            float distance = 0.4f,
            float duration = 0.3f)
        {
            if (!isActiveAndEnabled ||
                controller == null || !controller.enabled ||
                !InputEnabled || !IsGrounded ||
                interactionPoseMoveActive || ExternalPushActive ||
                SceneTransitionService.IsTransitioning ||
                GameTimeScaleRuntime.IsPaused ||
                !IsFinite(worldDirection) ||
                !IsFinite(distance) || distance <= 0f ||
                !IsFinite(duration) || duration <= 0f)
            {
                return false;
            }

            worldDirection.y = 0f;
            float magnitude = worldDirection.magnitude;
            if (!IsFinite(magnitude) || magnitude <= 0.0001f)
            {
                return false;
            }

            externalPushDirection = worldDirection / magnitude;
            externalPushDistance = distance;
            externalPushDuration = duration;
            externalPushElapsed = 0f;
            momentumVelocity = RemoveMotionAgainstPush(momentumVelocity);
            return true;
        }

        /// <summary>
        /// The balance model's root velocity for the coming move, world
        /// planar metres per second. Applied through the walkable
        /// constraint and the controller like any other motion, and
        /// cleared once used — the balance controller sets it every frame.
        /// </summary>
        public void SetBalanceDrift(Vector3 worldPlanarVelocity)
        {
            worldPlanarVelocity.y = 0f;
            balanceDrift = IsFinite(worldPlanarVelocity)
                ? worldPlanarVelocity
                : Vector3.zero;
        }

        /// <summary>
        /// Scales the tank yaw while the hero is fighting for balance, so
        /// leaning into a fall with A/D recovers him instead of spinning
        /// him into the wall he is trying to catch.
        /// </summary>
        public void SetBalanceYawScale(float scale)
        {
            balanceYawScale = float.IsNaN(scale)
                ? 1f
                : Mathf.Clamp(scale, 0.2f, 1f);
        }

        /// <summary>
        /// The balance model's slow weave of the heading, degrees: the
        /// DIRECTION the walk is asked for is turned by this, not the
        /// hero's yaw, so a drunk walks a snaking line while facing the
        /// way he means to go. Zero sober, and the sober path is then
        /// bit for bit what it was.
        /// </summary>
        public void SetBalanceHeadingWeave(float degrees)
        {
            balanceHeadingWeaveDegrees = float.IsNaN(degrees) || float.IsInfinity(degrees)
                ? 0f
                : Mathf.Clamp(degrees, -45f, 45f);
        }

        private float balanceHeadingWeaveDegrees;

        internal uint TeleportVersion { get; private set; }

        public void Teleport(Vector3 position)
        {
            TeleportVersion++;
            ClearRoadContact();
            if (presentation is Player3DCharacterPresentation model) model.ResetStreetPose();
            Reposition(position);
        }

        private void Reposition(Vector3 position)
        {
            bool wasEnabled = controller != null && controller.enabled;
            if (controller != null)
            {
                controller.enabled = false;
            }

            transform.position = position;
            verticalSpeed = 0f;
            groundedAfterMainMove = false;
            ResetSnowMotion();
            ResetInteractionPoseMove();
            StopPlanarMotion();

            if (controller != null)
            {
                controller.enabled = wasEnabled;
                if (wasEnabled) CombatCorpseTraversal.NotifyColliderEnabled(controller);
            }
        }

        /// <summary>
        /// Puts the capsule at a planar position and heading without
        /// leaving the walkable area: the destination is constrained the
        /// way a move is, the height is kept, and what the constraint
        /// refused is returned so the caller can absorb it. Used to bring
        /// the root back under a body the ragdoll left lying elsewhere.
        /// </summary>
        public Vector3 TeleportPlanar(Vector3 planarPosition, float yawDegrees)
        {
            Vector3 current = transform.position;
            Vector3 desired = new Vector3(planarPosition.x, current.y, planarPosition.z);
            if (!IsFinite(desired))
            {
                return Vector3.zero;
            }

            float radius = controller != null ? controller.radius : 0f;
            Vector3 constrained = walkableArea != null
                ? walkableArea.Constrain(current, desired, radius)
                : desired;
            constrained.y = current.y;
            // A ragdoll rise aligns the capsule under the pelvis during the same road contact.
            if (roadFall != null && roadFall.IsFalling) Reposition(constrained);
            else Teleport(constrained);
            transform.rotation = Quaternion.Euler(0f, yawDegrees, 0f);
            Vector3 residual = desired - constrained;
            residual.y = 0f;
            return residual;
        }

        public void CancelInteractionPoseMove()
        {
            ResetInteractionPoseMove();
            StopPlanarMotion();
        }

        /// <summary>
        /// Moves the ordinary player rig to an authored interaction pose while
        /// player input is locked. The regular CharacterController, walkable
        /// constraint, facing, gait and footsteps remain in use, so this is a
        /// visible short approach rather than a hidden teleport.
        /// </summary>
        internal bool MoveTowardsSupportedInteractionPose(Vector3 target, Quaternion facing, float deltaTime,
            bool walkBackward = false)
        {
            // A sloped landing stops the capsule at its skin, sometimes a few mm off centre.
            // Only settle inside the ordinary planar contact tolerance on the same support.
            Vector3 here = transform.position;
            if (IsGrounded && PlanarDistance(here, target) <= InteractionPositionTolerance &&
                Mathf.Abs(here.y - target.y) <= .14f)
                target = here;
            return MoveTowardsInteractionPose(target, facing, deltaTime, walkBackward);
        }

        public bool MoveTowardsInteractionPose(
            Vector3 targetPosition,
            Quaternion targetRotation,
            float deltaTime,
            bool walkBackward = false)
        {
            ValidateInteractionPose(
                targetPosition,
                targetRotation,
                deltaTime);
            ClearExternalPush();
            if (!interactionPoseMoveActive)
            {
                interactionPoseStallSeconds = 0f;
                InteractionPoseMoveStalled = false;
                lastInteractionPosePosition = transform.position;
                lastInteractionPoseRotation = transform.rotation;
            }

            interactionPoseMoveActive = true;
            targetRotation = NormalizeRotation(targetRotation);

            Vector3 current = transform.position;
            Vector3 toTarget = targetPosition - current;
            toTarget.y = 0f;
            float distance = toTarget.magnitude;
            if (distance > 0.000001f)
            {
                WalkPlanarStep(targetPosition, deltaTime, walkBackward);
                return false;
            }

            float alignment = InteractionTurnSpeedDegrees;
            float rate = guideYaw;
            StopPlanarMotion();
            if (movementCamera)
            {
                float turn = Mathf.DeltaAngle(transform.eulerAngles.y, targetRotation.eulerAngles.y);
                guideYaw = Mathf.MoveTowards(rate, Mathf.Clamp(turn * 12f, -225f, 225f), 1150f * deltaTime);
                alignment = Mathf.Max(20f, Mathf.Abs(guideYaw));
                presentation?.SetMotion(new PlayerMotionSample(Vector3.zero, 0f,
                    Mathf.Clamp(guideYaw / 150f, -1f, 1f), snowBlend: SnowBlend));
            }
            transform.rotation = Quaternion.RotateTowards(
                transform.rotation,
                targetRotation,
                alignment * deltaTime);
            if (Quaternion.Angle(
                    transform.rotation,
                    targetRotation) <=
                InteractionRotationToleranceDegrees)
            {
                transform.rotation = targetRotation;
            }

            bool completed =
                PlanarDistance(
                    transform.position,
                    targetPosition) <=
                InteractionPositionTolerance &&
                Mathf.Abs(
                    transform.position.y - targetPosition.y) <=
                InteractionVerticalTolerance &&
                Quaternion.Angle(
                    transform.rotation,
                    targetRotation) <=
                InteractionRotationToleranceDegrees;
            if (completed)
            {
                interactionPoseMoveActive = false;
                interactionPoseStallSeconds = 0f;
                InteractionPoseMoveStalled = false;
            }
            else
            {
                RecordInteractionPoseProgress(deltaTime);
            }

            return completed;
        }

        /// <summary>
        /// Walks the rig towards an intermediate approach corner with the
        /// same constrained, visible gait as the pose move, completing as
        /// soon as the planar distance drops inside the arrival radius.
        /// Facing and height stay free: corners are passed through, not
        /// posed at, so the walk flows on into the next leg.
        /// </summary>
        public bool MoveTowardsApproachWaypoint(
            Vector3 targetPosition,
            float arrivalRadius,
            float deltaTime)
        {
            ValidateInteractionPose(
                targetPosition,
                Quaternion.identity,
                deltaTime);
            if (float.IsNaN(arrivalRadius) ||
                float.IsInfinity(arrivalRadius) ||
                arrivalRadius <= 0f)
            {
                throw new System.ArgumentOutOfRangeException(
                    nameof(arrivalRadius),
                    arrivalRadius,
                    "The arrival radius must be positive.");
            }

            ClearExternalPush();

            if (!interactionPoseMoveActive)
            {
                interactionPoseStallSeconds = 0f;
                InteractionPoseMoveStalled = false;
                lastInteractionPosePosition = transform.position;
                lastInteractionPoseRotation = transform.rotation;
            }

            interactionPoseMoveActive = true;
            if (PlanarDistance(transform.position, targetPosition) <=
                arrivalRadius)
            {
                interactionPoseStallSeconds = 0f;
                return true;
            }

            WalkPlanarStep(targetPosition, deltaTime);
            return false;
        }

        private void WalkPlanarStep(
            Vector3 targetPosition,
            float deltaTime,
            bool walkBackward = false)
        {
            Vector3 current = transform.position;
            Vector3 toTarget = targetPosition - current;
            toTarget.y = 0f;
            float distance = toTarget.magnitude;
            if (deltaTime <= 0f || distance <= 0.000001f)
            {
                StopPlanarMotion();
                RecordInteractionPoseProgress(deltaTime);
                return;
            }

            Vector3 travelFacing = walkBackward ? -toTarget : toTarget;
            UpdateSnowMotion(toTarget, deltaTime);
            Quaternion travelRotation = Quaternion.LookRotation(travelFacing.normalized, Vector3.up);
            float turn = Vector3.SignedAngle(transform.forward, travelFacing, Vector3.up);
            float maxTurn = TurnSpeedDegreesPerSecond;
            if (movementCamera)
            {
                guideYaw = Mathf.MoveTowards(guideYaw, Mathf.Clamp(turn * 9f, -180f, 180f), 950f * deltaTime);
                maxTurn = Mathf.Max(12f, Mathf.Abs(guideYaw));
            }
            transform.rotation = Quaternion.RotateTowards(transform.rotation, travelRotation, maxTurn * deltaTime);
            if (Quaternion.Angle(transform.rotation, travelRotation) > 15f)
            {
                float turningRate = guideYaw;
                StopPlanarMotion();
                guideYaw = turningRate;
                presentation?.SetMotion(new PlayerMotionSample(Vector3.zero, 0f,
                    movementCamera ? Mathf.Clamp(guideYaw / 150f,-1f,1f) : Mathf.Sign(turn), snowBlend: SnowBlend));
                RecordInteractionPoseProgress(deltaTime);
                return;
            }

            float approachSpeed = SnowSpeed(walkBackward ? BackwardMoveSpeed : MoveSpeed, walkBackward);
            if (movementCamera)
            {
                float cap = Mathf.Min(approachSpeed, Mathf.Sqrt(12f * distance));
                guideSpeed = Mathf.MoveTowards(guideSpeed, cap, deltaTime * 7.4f);
                approachSpeed = Mathf.Min(guideSpeed, cap);
            }
            float step = Mathf.Min(distance, approachSpeed * deltaTime);
            Vector3 desired =
                current + (toTarget / distance) * step;
            desired.y = current.y;
            MoveInteractionStep(desired, deltaTime, walkBackward);
        }

        // A hand on a swinging door steers the shoulders independently of the
        // feet. Keep the ordinary swept step, including lateral and reverse gait.
        internal void StepWithDoor(Vector3 target, Quaternion facing, float deltaTime)
        {
            ValidateInteractionPose(target, facing, deltaTime);
            if (deltaTime <= 0f) return;
            ClearExternalPush();
            interactionPoseMoveActive = true;
            doorStepFrame = Time.frameCount;
            float turn = Mathf.DeltaAngle(transform.eulerAngles.y, facing.eulerAngles.y);
            transform.rotation = facing;
            target.y = transform.position.y;
            Vector3 next = Vector3.MoveTowards(transform.position, target, MoveSpeed * deltaTime);
            MoveInteractionStep(next, deltaTime, false, turn / (150f * deltaTime));
        }

        private void MoveInteractionStep(Vector3 desired, float deltaTime, bool walkBackward, float? doorTurn = null)
        {
            Vector3 current = transform.position;
            Vector3 constrained = walkableArea == null
                ? desired
                : walkableArea.Constrain(
                    current,
                    desired,
                    controller != null ? controller.radius : 0f);
            Vector3 planarDelta = constrained - current;
            planarDelta.y = 0f;
            Vector3 before = transform.position;
            if (controller != null && controller.enabled)
            {
                controller.Move(planarDelta);
            }
            else
            {
                transform.position += planarDelta;
            }

            Vector3 displacement = transform.position - before;
            displacement.y = 0f;
            PlanarVelocity = deltaTime > 0.0001f
                ? displacement / deltaTime
                : Vector3.zero;
            momentumVelocity = PlanarVelocity;
            float speed = walkBackward ? -PlanarVelocity.magnitude : PlanarVelocity.magnitude;
            presentation?.SetMotion(doorTurn.HasValue
                ? new PlayerMotionSample(PlanarVelocity, Vector3.Dot(transform.forward, PlanarVelocity),
                    doorTurn.Value, signedSideSpeed: Vector3.Dot(transform.right, PlanarVelocity),
                    targetRelative: true, snowBlend: SnowBlend)
                : new PlayerMotionSample(PlanarVelocity, speed, 0f, snowBlend: SnowBlend));
            UpdateFootsteps(
                displacement,
                allowWhenInputDisabled: true);
            RecordInteractionPoseProgress(deltaTime);
        }

        private void Update()
        {
            float rainExposure = UpdateRain();
            HangoverRunRequested = false;
            // A manually clocked contextual approach may already have moved
            // this frame before the ordinary motor's Update. Keep that motion
            // sample for the gait instead of overwriting it with stationary.
            if (interactionPoseMoveActive && externalInteractionMotionFrame == Time.frameCount) return;
            RequestedPlanarVelocity = BalanceDriftVelocity = Vector3.zero;
            BalanceEffort = 0;
            if (controller == null || !controller.enabled)
            {
                // The street shot bridges two solid walls on its authored path.
                // Keep the previous guided step for the character graph.
                if (interactionPoseMoveActive && doorStepFrame == Time.frameCount - 1 &&
                    SceneTransitionService.Guides(this)) return;
                StopPlanarMotion();
                return;
            }

            bool isTransitioning =
                SceneTransitionService.IsTransitioning && !SceneTransitionService.Guides(this);
            if (isTransitioning)
            {
                ResetInteractionPoseMove();
                StopPlanarMotion();
            }

            else if (interactionPoseMoveActive)
            {
                UpdateVerticalMotion();
                // Door guidance runs after the motor. Preserve its step until
                // the character graph has sampled it on the next Update.
                if (doorStepFrame == Time.frameCount - 1 || SceneTransitionService.Guides(this)) return;
                PlanarVelocity = Vector3.zero;
                presentation?.SetMotion(StationaryMotion);
                return;
            }

            // Combat owns this short freeze; retain the earned momentum without
            // advancing locomotion, pushes or turning during hit-stop or pause.
            if (OwnedMovementFrozen || (MovementTargetActive && inertialTargetMovement &&
                (movementTargetFrozen || GameTimeScaleRuntime.IsPaused))) return;

            // A gameplay view supplies the ordinary walking basis. Target
            // locks, owned actions and free aim retain their own authority.
            if (GameTimeScaleRuntime.IsPaused) return;
            Vector2 input = InputEnabled && !isTransitioning && !RoadContactClearing
                ? ReadMovement()
                : Vector2.zero;
            bool targetRelative = MovementTargetActive;
            bool basisRelative = !targetRelative && MovementBasisActive;
            bool directionalMovement = targetRelative || basisRelative;
            bool previousGait = newGait;
            newGait = movementCamera && movementCamera.Camera && InputEnabled && !isTransitioning &&
                !directionalMovement && movementConstraintOwner == null && !RoadContactClearing &&
                !ScriptedPushActive && !recoveringFromImpulse;
            if (!newGait && previousGait) ResetSteering();
            Vector3 inputHeading = ResolveWalkingInput(input);
            bool advancing = steering ? input.sqrMagnitude > .0001f : input.y > .01f;
            Vector3 snowDirection = steering ? inputHeading : transform.forward * input.y;
            if (directionalMovement)
            {
                Vector3 forward = targetRelative ? MovementTargetForward() : movementBasisForward;
                snowDirection = forward * input.y + Vector3.Cross(Vector3.up, forward) * input.x;
            }
            UpdateSnowMotion(snowDirection, Time.deltaTime);
            bool wantsSprint = InputEnabled && !isTransitioning && !ownedSprintBlocked && IsSprintRequested();
            bool sprintRequested = wantsSprint && !InDeepSnow && SnowBlend <= 0f;
            if (movementConstraintOwner is Object unityOwner && unityOwner == null)
            {
                movementConstraintOwner = null;
                ownedMoveScale = ownedTurnScale = 1f;
                ownedFirearmWalking = false;
                ownedSprintBlocked = false;
                ownedSpacingTarget = null;
                ownedMinimumSpacing = 0f;
            }
            stairTread = null;
            if (IsGrounded && InputEnabled && !isTransitioning && !directionalMovement &&
                movementConstraintOwner == null && !RoadContactClearing && !ScriptedPushActive &&
                !recoveringFromImpulse && SnowBlend <= 0f)
                StairWalkableSurface.TryTread(transform.position, out stairTread);
            float turnInput, yawDelta;
            Vector3 desiredPlanarVelocity;
            if (targetRelative)
                desiredPlanarVelocity = ResolveTargetMovement(input, sprintRequested,
                    InputEnabled && !isTransitioning && GameInput.CanRead(GameInputContext.Movement),
                    out yawDelta, out turnInput);
            else if (basisRelative)
            {
                targetYawVelocity = 0f;
                movementTargetFrozen = false;
                yawDelta = turnInput = 0f;
                desiredPlanarVelocity = ResolveDirectionalMovement(input, movementBasisForward, sprintRequested);
            }
            else if (newGait)
            {
                targetYawVelocity = 0f;
                movementTargetFrozen = false;
                desiredPlanarVelocity = FreeMovement(input, inputHeading, sprintRequested && advancing,
                    Time.deltaTime, out yawDelta, out turnInput);
            }
            else
            {
                targetYawVelocity = 0f;
                movementTargetFrozen = false;
                turnInput = input.x * ownedTurnScale;
                yawDelta = turnInput * TurnSpeedDegreesPerSecond *
                    speedMultiplier * balanceYawScale * Time.deltaTime;
                transform.Rotate(0f, yawDelta, 0f);
                float desiredSpeed = input.y >= 0f
                    ? input.y * SnowSpeed(sprintRequested ? AvailableRunSpeed : MoveSpeed)
                    : input.y * SnowSpeed(BackwardMoveSpeed, true);
                Vector3 heading = Mathf.Abs(balanceHeadingWeaveDegrees) > 0.0001f
                    ? Quaternion.AngleAxis(balanceHeadingWeaveDegrees, Vector3.up) * transform.forward
                    : transform.forward;
                var pace = new StairPace(stairTread, input.y < 0f ? -heading : heading);
                desiredPlanarVelocity = heading * (pace.Active ? StairGoal(pace, input.y, sprintRequested) :
                    desiredSpeed * speedMultiplier * ownedMoveScale);
            }
            CurrentTurnInput = turnInput;
            // Capture intent before alcohol, terrain and trajectory limits.
            float effort = steering || directionalMovement ? Mathf.Clamp01(input.magnitude) : input.y;
            BalanceEffort = wantsSprint && advancing ? 2f * effort : effort;
            // Tank steering rotates the already-earned forward momentum with
            // the actor. Otherwise changing the velocity direction would
            // consume the same bounded acceleration that raises its speed;
            // at the canonical yaw rate a running arc could never reach the
            // run cap and would visibly skid out of its Run gait. The
            // momentum is the player's own achieved motion; the balance
            // drift moves the capsule in a second, separate move below and
            // is never re-integrated here.
            bool airborne = !IsGrounded;
            Vector3 steeredPlanarVelocity = newGait || recoveringFromImpulse || airborne || basisRelative || targetRelative && inertialTargetMovement
                ? momentumVelocity
                : Quaternion.AngleAxis(yawDelta, Vector3.up) * momentumVelocity;
            Vector3 roadWalk = roadTraffic != null ? AdvanceRoadContact(Time.deltaTime) : Vector3.zero;
            if (RoadContactClearing)
            {
                desiredPlanarVelocity = steeredPlanarVelocity = roadWalk;
                directionalMovement = true;
            }
            else if (roadTraffic != null && roadTraffic.Blocks(
                transform.position + desiredPlanarVelocity * Time.deltaTime, controller.radius + .22f))
            {
                // Holding forward cannot steer back under the turning rear axle.
                // The player can still move along the verge or away from the road.
                desiredPlanarVelocity -= roadDirection * Mathf.Min(0f, Vector3.Dot(desiredPlanarVelocity, roadDirection));
                steeredPlanarVelocity -= roadDirection * Mathf.Min(0f, Vector3.Dot(steeredPlanarVelocity, roadDirection));
            }
            if (ScriptedPushActive)
            {
                desiredPlanarVelocity =
                    RemoveMotionAgainstPush(desiredPlanarVelocity);
                steeredPlanarVelocity =
                    RemoveMotionAgainstPush(steeredPlanarVelocity);
            }

            RequestedPlanarVelocity = desiredPlanarVelocity;
            // Without ground friction, releasing the keys retains world-space
            // velocity. Deliberate air control can only change it gradually.
            float velocityChangeRate = airborne
                ? (desiredPlanarVelocity.sqrMagnitude > FacingThresholdSquared ? AirAcceleration * ownedMoveScale : 0f)
                : GetVelocityChangeRate(steeredPlanarVelocity, desiredPlanarVelocity);
            if (recoveringFromImpulse && !airborne) velocityChangeRate = Mathf.Min(velocityChangeRate, ImpulseGroundBraking);
            // The ordinary gait has its own weight transfer. Combat, snow,
            // traffic, external pushes and flight keep their existing limits.
            bool streetTravel = !airborne && !recoveringFromImpulse && !ScriptedPushActive &&
                !directionalMovement && movementConstraintOwner == null && SnowBlend <= 0f &&
                InputEnabled && !isTransitioning;
            bool passing = streetTravel && !RoadContactClearing && Passing.Bound &&
                GameInput.CanRead(GameInputContext.Movement) && !BarMinigameModalLock.IsAnyLocked;
            if (passing)
                desiredPlanarVelocity = Passing.Guide(controller, walkableArea, desiredPlanarVelocity,
                    steeredPlanarVelocity, Time.deltaTime);
            else Passing.Clear();
            Vector3 inertialPlanarVelocity = streetTravel && newGait
                ? StepMomentum(steeredPlanarVelocity, desiredPlanarVelocity, Time.deltaTime)
                : streetTravel ? AdvanceStreetVelocity(steeredPlanarVelocity, desiredPlanarVelocity, Time.deltaTime)
                : Vector3.MoveTowards(steeredPlanarVelocity, desiredPlanarVelocity, velocityChangeRate * Time.deltaTime);
            // A corner or a late reversal can bypass the approach sample.
            // Keep earned momentum within the flight's running envelope.
            if (stairTread)
            {
                var pace = new StairPace(stairTread, inertialPlanarVelocity.normalized);
                if (pace.Active)
                    inertialPlanarVelocity = Vector3.ClampMagnitude(inertialPlanarVelocity, pace.RunSpeed * StairSpeedScale);
            }
            Vector3 current = transform.position;
            Vector3 requestedStep = LimitOwnedApproach(current, inertialPlanarVelocity * Time.deltaTime);
            // Slide before the map constraint, then sweep the resolved
            // displacement against every neighbour before moving the capsule.
            Vector3 desired = current + (passing ? Passing.Limit(current, requestedStep, true) : requestedStep);
            Vector3 constrained = walkableArea == null
                ? desired
                : walkableArea.Constrain(current, desired, controller.radius);
            Vector3 constraintPush = desired - constrained;
            constraintPush.y = 0f;

            UpdateVerticalSpeed();

            sideHitThisMove = false;
            Vector3 before = transform.position;
            Vector3 planarDelta = constrained - current;
            planarDelta.y = 0f;
            if (passing) planarDelta = Passing.Limit(current, planarDelta);
            CollisionFlags flags = CollisionFlags.None;
            // Move(Vector3.zero) during inventory or pause clears ground
            // contact. Keep the last simulated support for modal handoffs.
            if (Time.deltaTime > 0f)
            {
                controller.Move(planarDelta + (Vector3.up * verticalSpeed * Time.deltaTime));
                flags = controller.collisionFlags;
                groundedAfterMainMove = controller.isGrounded;
                if (passing) Passing.Finish(transform.position, inertialPlanarVelocity, PassingBalance);
                if (airborne && groundedAfterMainMove)
                {
                    if (snowFootPresentation != null) snowFootPresentation.Land(-verticalSpeed);
                    if (InputEnabled && verticalSpeed < -3.5f)
                    {
                        float force = Mathf.InverseLerp(2f, 7f, -verticalSpeed);
                        RetroAudio.PlayAt(RetroSfxId.LandWeight, transform.position, force);
                        if (CityContactAir.Live && HeroFootstepGround.TryResolve(
                            transform.position - Vector3.up * PlayerFactory.GroundedRootOffset, transform, out var ground, out var at))
                        {
                            if (ground == FootstepGroundKind.Puddle) CityContactAir.Foot(at, 6f);
                            if (ground == FootstepGroundKind.Soil)
                                CityContactAir.Dust(at, Vector3.up * .2f, .16f + .19f * force, 7);
                        }
                    }
                }
            }

            float inverseDelta = Time.deltaTime > 0.0001f ? 1f / Time.deltaTime : 0f;
            Vector3 momentumDisplacement = transform.position - before;
            momentumDisplacement.y = 0f;
            // Area recovery and native overlap resolution can move the capsule
            // farther than its own step, or opposite to it. That correction
            // restores contact and must not become next frame's propulsion.
            momentumDisplacement = ExtractLocomotionDisplacement(
                momentumDisplacement, desired - current);
            if (Time.deltaTime > 0f)
            {
                momentumVelocity = momentumDisplacement * inverseDelta;
                if (newGait && (airborne || momentumVelocity.sqrMagnitude < inertialPlanarVelocity.sqrMagnitude*.3f))
                    speedModel = default;
                if (recoveringFromImpulse && ((momentumVelocity - desiredPlanarVelocity).sqrMagnitude <= .0025f ||
                    momentumVelocity.sqrMagnitude <= .0025f)) recoveringFromImpulse = false;
            }

            Vector3 driftDisplacement = Vector3.zero;
            Vector3 drift = balanceDrift;
            balanceDrift = Vector3.zero;
            if (drift.sqrMagnitude > 0.000001f && Time.deltaTime > 0f)
            {
                driftDisplacement = MoveConstrainedDrift(
                    drift * Time.deltaTime,
                    ref constraintPush,
                    ref flags);
            }

            Vector3 pushDisplacement = Vector3.zero;
            BalanceDriftVelocity = driftDisplacement * inverseDelta;
            if (ScriptedPushActive && Time.deltaTime > 0f)
            {
                Vector3 pushDirection = externalPushDirection;
                Vector3 pushDelta = AdvanceExternalPush(Time.deltaTime);
                pushDisplacement = MoveConstrainedDrift(
                    pushDelta,
                    ref constraintPush,
                    ref flags);
                if (Vector3.Dot(pushDisplacement, pushDirection) + 0.0001f <
                    pushDelta.magnitude)
                {
                    // An obstruction ends the contact, rather than storing
                    // a tail that could escape if the obstacle moves away.
                    ClearExternalPush();
                }
            }

            lastContact = PlayerMotorContactSample.From(
                flags,
                sideHitThisMove,
                sideHitNormal,
                sideHitPoint,
                constraintPush);

            Vector3 planarVelocity = momentumDisplacement + driftDisplacement +
                                     pushDisplacement;
            PlanarVelocity = planarVelocity * inverseDelta;
            float signedForwardSpeed =
                Vector3.Dot(PlanarVelocity, transform.forward);
            float runBlend = CalculateRunBlend(signedForwardSpeed);
            presentation?.SetMotion(new PlayerMotionSample(
                PlanarVelocity,
                signedForwardSpeed,
                turnInput,
                runBlend,
                directionalMovement ? Vector3.Dot(PlanarVelocity, transform.right) : 0f,
                directionalMovement, SnowBlend,
                !streetTravel || !IsGrounded || !GameInput.CanRead(GameInputContext.Movement) ? FreeTravelIntent.None :
                sprintRequested && advancing ? FreeTravelIntent.Sprint :
                advancing || Mathf.Abs(input.y) > .01f ? FreeTravelIntent.Walk : FreeTravelIntent.Rest,
                rainExposure));
            HangoverRunRequested = sprintRequested && advancing && IsGrounded &&
                momentumDisplacement.sqrMagnitude > .000001f && !RoadContactClearing && !ownedFirearmWalking;
            UpdateRunBreath(runBlend, Time.deltaTime);
            UpdateFootsteps(planarVelocity, runBlend: runBlend);
        }

        private void UpdateRunBreath(float runBlend, float deltaTime)
        {
            if (deltaTime <= 0f) return;
            if (!InputEnabled || RoadContactClearing || GameSessionState.Hangover.Present ||
                !IsGrounded || !GameInput.CanRead(GameInputContext.Movement))
            {
                runningSeconds = 0f;
                return;
            }
            // Count uninterrupted forward sprinting above walking speed.
            // A held key against a wall or coasting on release earns no time.
            if (HangoverRunRequested && runBlend > 0f)
            {
                runningSeconds = System.Math.Min(RunBreathDelay, runningSeconds + deltaTime);
                return;
            }
            if (SustainedRun && presentation is Player3DCharacterPresentation body &&
                body.Registry && body.ColdBodyWeight <= 0f && !body.IsClipActive)
                RetroAudio.PlayAt(GameSessionState.FatigueLevel >= 65 || GameSessionState.HungerLevel >= 75 ||
                    GameSessionState.IntoxicationLevel >= 50 || GameSessionState.StressLevel >= 70
                    ? RetroSfxId.DeepBreath : RetroSfxId.RunBreath, body.Registry.Anchors.Mouth.position);
            runningSeconds = 0f;
        }

        private Vector3 MoveConstrainedDrift(
            Vector3 delta,
            ref Vector3 constraintPush,
            ref CollisionFlags flags)
        {
            Vector3 start = transform.position;
            Vector3 desired = start + delta;
            Vector3 constrained = walkableArea == null
                ? desired
                : walkableArea.Constrain(start, desired, controller.radius);
            Vector3 refused = desired - constrained;
            refused.y = 0f;
            constraintPush += refused;
            Vector3 constrainedDelta = constrained - start;
            constrainedDelta.y = 0f;
            constrainedDelta = Passing.Limit(start, constrainedDelta);
            // Each extra planar move retains the main move's ground contact.
            controller.Move(constrainedDelta + Vector3.down * DriftGroundBias);
            flags |= controller.collisionFlags;
            groundedAfterMainMove |= controller.isGrounded;
            Vector3 displacement = transform.position - start;
            displacement.y = 0f;
            return displacement;
        }

        private Vector3 RemoveMotionAgainstPush(Vector3 velocity)
        {
            float alongPush = Vector3.Dot(velocity, externalPushDirection);
            return alongPush < 0f
                ? velocity - externalPushDirection * alongPush
                : velocity;
        }

        private Vector3 AdvanceExternalPush(float deltaTime)
        {
            float before = Mathf.Clamp01(
                externalPushElapsed / externalPushDuration);
            externalPushElapsed = Mathf.Min(
                externalPushDuration,
                externalPushElapsed + deltaTime);
            float after = Mathf.Clamp01(
                externalPushElapsed / externalPushDuration);
            // Integral of v(t) = 2d/T * (1 - t/T), including the final
            // partial frame. Even a frame longer than T travels at most d.
            float travel = externalPushDistance *
                           (after - before) * (2f - before - after);
            return externalPushDirection * travel;
        }

        private void ClearExternalPush()
        {
            recoveringFromImpulse = false;
            externalPushDirection = Vector3.zero;
            externalPushDistance = 0f;
            externalPushDuration = 0f;
            externalPushElapsed = 0f;
        }

        private void UpdateVerticalMotion()
        {
            UpdateVerticalSpeed();
            controller.Move(Vector3.up * verticalSpeed * Time.deltaTime);
        }

        private void UpdateVerticalSpeed()
        {
            if (IsGrounded && verticalSpeed < 0f)
            {
                verticalSpeed = -2f;
            }
            else
            {
                verticalSpeed -= Gravity * Time.deltaTime;
            }
        }

        private static Vector3 ExtractLocomotionDisplacement(Vector3 actual, Vector3 requested)
        {
            requested.y = 0f;
            if (Vector3.Dot(actual, requested) <= 0f) return Vector3.zero;
            return Vector3.ClampMagnitude(actual, requested.magnitude);
        }

        // Parameterise the curve by achieved speed. A wall, a reversal or
        // a short key tap cannot leave a charged acceleration timer behind.
        private static Vector3 AdvanceStreetVelocity(Vector3 current, Vector3 target, float seconds)
        {
            if (seconds <= 0f) return current;
            if (current == target) return target;
            float goal = target.magnitude;
            // Midpoint sampling keeps the same take-off on long frames. The
            // substeps advance velocity only, never the controller or input.
            int steps = Mathf.Clamp(Mathf.CeilToInt(seconds * 60f), 1, 12);
            float dt = seconds / steps;
            for (int i = 0; i < steps; ++i)
            {
                float speed = current.magnitude;
                bool reversing = Vector3.Dot(current, target) < 0f;
                bool braking = reversing || speed > goal;
                float rate = Rate(speed, braking);
                float halfway = speed + (braking ? -.5f : .5f) * dt * rate;
                current = Vector3.MoveTowards(current, reversing ? Vector3.zero : target,
                    Rate(halfway, braking) * dt);
                if (current == target) break;
            }
            return current;

            float Rate(float speed, bool braking)
            {
                if (braking)
                    return Mathf.Lerp(3.6f, Deceleration, Mathf.SmoothStep(0f, 1f, speed / MoveSpeed));
                float fraction = Mathf.Clamp01(speed / Mathf.Max(goal, .1f));
                // Give the first foot time to take the load, then lengthen
                // the step and ease into cruising speed without a hard cut.
                float peak = Mathf.Lerp(4.65f, Acceleration, Mathf.InverseLerp(MoveSpeed, RunSpeed, goal));
                return Mathf.Lerp(1.55f, peak, 4f * fraction * (1f - fraction));
            }
        }

        private static float GetVelocityChangeRate(
            Vector3 currentVelocity,
            Vector3 desiredVelocity)
        {
            if (desiredVelocity.sqrMagnitude <=
                FacingThresholdSquared)
            {
                return Deceleration;
            }

            if (currentVelocity.sqrMagnitude >
                    FacingThresholdSquared &&
                Vector3.Dot(currentVelocity, desiredVelocity) <= 0f)
            {
                return Deceleration;
            }

            return desiredVelocity.sqrMagnitude <
                   currentVelocity.sqrMagnitude
                ? Deceleration
                : Acceleration;
        }

        private float CalculateRunBlend(float signedForwardSpeed)
        {
            if (signedForwardSpeed <= 0f || InDeepSnow || SnowBlend > 0f)
            {
                return 0f;
            }

            if (stairTread)
            {
                var pace = new StairPace(stairTread, PlanarVelocity.normalized);
                if (pace.Active) return pace.Blend(signedForwardSpeed, StairSpeedScale);
            }

            float walkCap = (newGait ? PlayerLocomotionModel.Walk : MoveSpeed) * speedMultiplier;
            float runCap = (newGait ? PlayerLocomotionModel.Run : RunSpeed) * speedMultiplier;
            if (runCap <= walkCap + Mathf.Epsilon)
            {
                return 0f;
            }

            return Mathf.InverseLerp(
                walkCap,
                runCap,
                signedForwardSpeed);
        }

        private void StopPlanarMotion()
        {
            Passing.Clear();
            ResetSteering();
            ClearExternalPush();
            RequestedPlanarVelocity = BalanceDriftVelocity = Vector3.zero;
            BalanceEffort = 0;
            PlanarVelocity = Vector3.zero;
            momentumVelocity = Vector3.zero;
            targetYawVelocity = 0f;
            movementTargetFrozen = false;
            CurrentTurnInput = 0f;
            balanceDrift = Vector3.zero;
            lastContact = default;
            footstepDistance = 0f;
            runningSeconds = 0f;
            presentation?.SetMotion(StationaryMotion);
        }

        private void OnDisable()
        {
            ClearRoadContact();
            verticalSpeed = 0f;
            groundedAfterMainMove = false;
            ResetSnowMotion();
            ResetInteractionPoseMove();
            StopPlanarMotion();
        }

        private void OnControllerColliderHit(ControllerColliderHit hit)
        {
            // Walls only: floors and ceilings are the controller's own
            // business. The flattest side normal of the move wins so a
            // graze along a kerb face does not masquerade as the wall he
            // is leaning on.
            if (hit == null ||
                hit.collider == null ||
                hit.collider.isTrigger ||
                Mathf.Abs(hit.normal.y) >= 0.5f)
            {
                return;
            }

            if (!sideHitThisMove ||
                Mathf.Abs(hit.normal.y) < Mathf.Abs(sideHitNormal.y))
            {
                sideHitThisMove = true;
                sideHitNormal = hit.normal;
                sideHitPoint = hit.point;
            }
        }

        private void RecordInteractionPoseProgress(float deltaTime)
        {
            bool progressed =
                PlanarDistance(
                    transform.position,
                    lastInteractionPosePosition) >=
                InteractionProgressDistance ||
                Quaternion.Angle(
                    transform.rotation,
                    lastInteractionPoseRotation) >=
                InteractionProgressDegrees;
            interactionPoseStallSeconds = progressed
                ? 0f
                : interactionPoseStallSeconds + deltaTime;
            lastInteractionPosePosition = transform.position;
            lastInteractionPoseRotation = transform.rotation;
            if (interactionPoseStallSeconds <
                InteractionStallTimeoutSeconds)
            {
                return;
            }

            InteractionPoseMoveStalled = true;
            interactionPoseMoveActive = false;
            StopPlanarMotion();
        }

        private void ResetInteractionPoseMove()
        {
            guideSpeed = guideYaw = 0f;
            interactionPoseMoveActive = false;
            interactionPoseStallSeconds = 0f;
            InteractionPoseMoveStalled = false;
        }

        private void UpdateFootsteps(
            Vector3 planarDisplacement,
            bool allowWhenInputDisabled = false,
            float runBlend = 0f)
        {
            float stride = Mathf.Lerp(
                FootstepStride,
                RunFootstepStride,
                Mathf.Clamp01(runBlend));
            stride = Mathf.Lerp(stride, SnowFootstepStride, SnowBlend);
            if (SnowBlend > .5f && snowFootPresentation != null)
            {
                // The authored snow contacts own both sound and kickup.
                // Keep the ordinary distance clock ready for the exit.
                footstepDistance = 0f;
                return;
            }
            if (!IsGrounded || (!InputEnabled && !allowWhenInputDisabled) ||
                SceneTransitionService.IsTransitioning ||
                PlanarVelocity.sqrMagnitude <
                (stairTread ? .01f : Mathf.Lerp(FootstepMinimumSpeedSquared, .01f, SnowBlend)))
            {
                footstepDistance = Mathf.Min(
                    footstepDistance,
                    stride * 0.35f);
                return;
            }

            footstepDistance += planarDisplacement.magnitude;
            if (footstepDistance < stride)
            {
                return;
            }

            footstepDistance %= stride;
            // The hangover is a gameplay clock. Keep its distance budget independent
            // of animation cadence, missed frames and the presentation being enabled.
            if (!allowWhenInputDisabled && GameSessionState.PlantHangoverFoot() &&
                snowFootPresentation != null && snowFootPresentation.Registry)
                RetroAudio.PlayAt(RetroSfxId.HomeBedGasp, snowFootPresentation.Registry.Anchors.Mouth.position, .56f);
            if (snowFootPresentation == null || !snowFootPresentation.isActiveAndEnabled ||
                snowFootPresentation.IsClipActive)
                EmitFootstep(transform.position, runBlend);
        }

        private void OnOrdinaryFootContact(bool left)
        {
            var rig = snowFootPresentation;
            if (!isActiveAndEnabled || !IsGrounded || SnowBlend > .5f || GameTimeScaleRuntime.IsPaused ||
                (!InputEnabled && !interactionPoseMoveActive) || SceneTransitionService.IsTransitioning ||
                PlanarVelocity.sqrMagnitude < .01f || rig == null || !rig.Registry || rig.IsClipActive) return;
            Transform foot = left ? rig.Registry.Anchors.LeftFoot : rig.Registry.Anchors.RightFoot;
            Vector3 sole = foot.position;
            var sample = left ? rig.LeftFootGround : rig.RightFootGround;
            sole.y = sample.HasSurface ? sample.HeelY : transform.position.y - PlayerFactory.GroundedRootOffset;
            if (CityLeafField.HasContactListeners) CityLeafField.Footfall(foot, sole, PlanarVelocity);
            if (CarriesWater) LeavePrint(sole, left);
            EmitFootstep(sole, rig.RunBlend);
        }

        private void EmitFootstep(Vector3 at, float runBlend)
        {
            if (footstepSurface != null &&
                footstepSurface.TryPlayFootstep(at, runBlend))
            {
                return;
            }

            // No claimant, or one that declined: the floor the builders
            // stamped says what the step is, and only ground nobody
            // stamped keeps the plain footstep.
            bool barefoot = presentation is Player3DCharacterPresentation rig && rig.BareFeet;
            if (HeroFootstepGround.TryPlay(at, transform, barefoot, speed: PlanarVelocity.magnitude))
            {
                return;
            }

            RetroAudio.PlayAt(barefoot ? RetroSfxId.BareHard : RetroSfxId.Footstep, at);
        }

        private static void ValidateInteractionPose(
            Vector3 targetPosition,
            Quaternion targetRotation,
            float deltaTime)
        {
            if (!IsFinite(targetPosition))
            {
                throw new System.ArgumentException(
                    "The interaction target position must be finite.",
                    nameof(targetPosition));
            }

            if (!IsFinite(targetRotation) ||
                QuaternionMagnitudeSquared(targetRotation) <= 0.000001f)
            {
                throw new System.ArgumentException(
                    "The interaction target rotation must be finite and " +
                    "non-zero.",
                    nameof(targetRotation));
            }

            if (!IsFinite(deltaTime) || deltaTime < 0f)
            {
                throw new System.ArgumentOutOfRangeException(
                    nameof(deltaTime),
                    deltaTime,
                    "Delta time must be finite and non-negative.");
            }
        }

        private static Quaternion NormalizeRotation(Quaternion value)
        {
            float inverseMagnitude =
                1f / Mathf.Sqrt(QuaternionMagnitudeSquared(value));
            return new Quaternion(
                value.x * inverseMagnitude,
                value.y * inverseMagnitude,
                value.z * inverseMagnitude,
                value.w * inverseMagnitude);
        }

        private static float QuaternionMagnitudeSquared(Quaternion value)
        {
            return value.x * value.x +
                   value.y * value.y +
                   value.z * value.z +
                   value.w * value.w;
        }

        private static float PlanarDistance(
            Vector3 first,
            Vector3 second)
        {
            first.y = 0f;
            second.y = 0f;
            return Vector3.Distance(first, second);
        }

        private static bool IsFinite(Vector3 value)
        {
            return IsFinite(value.x) &&
                   IsFinite(value.y) &&
                   IsFinite(value.z);
        }

        private static bool IsFinite(Quaternion value)
        {
            return IsFinite(value.x) &&
                   IsFinite(value.y) &&
                   IsFinite(value.z) &&
                   IsFinite(value.w);
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) &&
                   !float.IsInfinity(value);
        }

        /// <summary>
        /// WASD only (the arrow keys belong to the camera orbit) or the
        /// left stick, as two independent channels: X is yaw, Y is
        /// travel. Shared with the fall, which reads the same keys
        /// relative to the camera while he lies.
        /// </summary>
        private static Vector2 ReadMovement()
        {
            return PlayerDirectionalInput.ReadRaw();
        }

        /// <summary>
        /// A move made for him while his input is off: a crawl on all
        /// fours, whose yaw and world velocity the rise model decides.
        /// Goes through the walkable area and the controller like any
        /// other move, with the drift's hair of downward push so the
        /// capsule keeps its ground; touches neither the momentum nor
        /// the read-back velocity, which belong to his own walking.
        /// </summary>
        public void ApplyDownedMove(
            Vector3 worldPlanarVelocity,
            float yawDeltaDegrees,
            float deltaTime)
        {
            if (controller == null || deltaTime <= 0f)
            {
                return;
            }

            if (Mathf.Abs(yawDeltaDegrees) > 0.00001f)
            {
                transform.Rotate(0f, yawDeltaDegrees, 0f);
            }

            Vector3 velocity = worldPlanarVelocity;
            velocity.y = 0f;
            if (velocity.sqrMagnitude < 0.00000001f)
            {
                return;
            }

            Vector3 current = transform.position;
            Vector3 desired = current + velocity * deltaTime;
            Vector3 constrained = walkableArea == null
                ? desired
                : walkableArea.Constrain(current, desired, controller.radius);
            Vector3 delta = constrained - current;
            delta.y = 0f;
            controller.Move(delta + Vector3.down * DriftGroundBias);
        }

        private static bool IsSprintRequested()
        {
            return GameInput.IsHeld(
                GameInputAction.Sprint, GameInputContext.Movement);
        }
    }

    /// <summary>
    /// What the capsule met during one move: a wall it touched sideways, or
    /// a walkable-area boundary that refused part of the motion (the
    /// interiors have no wall colliders, only a rectangle). Either is a
    /// wall to the balance model.
    /// </summary>
    public readonly struct PlayerMotorContactSample
    {
        public PlayerMotorContactSample(
            bool hasSideCollision,
            bool hasAreaRefusal,
            Vector3 normal,
            Vector3 point,
            Vector3 constraintPush,
            CollisionFlags flags)
        {
            HasSideCollision = hasSideCollision;
            HasAreaRefusal = hasAreaRefusal;
            Normal = normal;
            Point = point;
            ConstraintPush = constraintPush;
            Flags = flags;
        }

        public static PlayerMotorContactSample From(
            CollisionFlags flags,
            bool sideHit,
            Vector3 sideNormal,
            Vector3 sidePoint,
            Vector3 constraintPush)
        {
            bool hasSideCollision =
                sideHit || (flags & CollisionFlags.Sides) != 0;
            bool hasAreaRefusal = constraintPush.sqrMagnitude > 0.000004f;
            Vector3 normal = Vector3.zero;
            if (sideHit)
            {
                normal = sideNormal;
                normal.y = 0f;
            }
            else if (hasAreaRefusal)
            {
                normal = -constraintPush;
            }

            if (normal.sqrMagnitude > 0.000001f)
            {
                normal.Normalize();
            }

            return new PlayerMotorContactSample(
                hasSideCollision,
                hasAreaRefusal,
                normal,
                sideHit ? sidePoint : Vector3.zero,
                constraintPush,
                flags);
        }

        /// <summary>The controller reported a sideways collision.</summary>
        public bool HasSideCollision { get; }

        /// <summary>The walkable area clamped the desired motion.</summary>
        public bool HasAreaRefusal { get; }

        /// <summary>Planar normal pointing away from the wall, or zero.</summary>
        public Vector3 Normal { get; }

        /// <summary>World contact point of a physical side hit, or zero.</summary>
        public Vector3 Point { get; }

        /// <summary>Metres of motion the area refused this frame.</summary>
        public Vector3 ConstraintPush { get; }
        public CollisionFlags Flags { get; }

        public bool HasWall =>
            (HasSideCollision || HasAreaRefusal) &&
            Normal.sqrMagnitude > 0.5f;
    }
}
