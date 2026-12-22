using System;
using System.Collections.Generic;
using UnityEngine;

namespace BarPromenade
{
    public enum CityPedestrianMotionState
    {
        Dormant = 0,
        Walking,
        RouteEnded,

        /// <summary>Walking the graph toward a Route 01 wait slot.</summary>
        ApproachingStop,

        /// <summary>Standing on the pavement facing the carriageway.</summary>
        WaitingAtStop,

        /// <summary>Crossing the doorway into a reserved seat.</summary>
        Boarding,

        /// <summary>Seated; the passenger controller owns the pose.</summary>
        Riding,

        /// <summary>Crossing the doorway back onto a roadside dock.</summary>
        Alighting,

        /// <summary>Walking the graph toward a bench's own node.</summary>
        ApproachingBench,

        /// <summary>
        /// Scripted off-network walk from the bench's node to the seat
        /// slot, capsule released like a bus doorway crossing.
        /// </summary>
        WalkingToBenchSeat,

        /// <summary>Standing at the bench slot, about to sit down.</summary>
        WaitingAtBench,

        /// <summary>Seated on a street bench; the rest controller owns it.</summary>
        SittingOnBench,

        /// <summary>Scripted walk back onto the pavement network.</summary>
        ReturningFromBench,

        /// <summary>Standing at a scheduled destination until the next task.</summary>
        WaitingAtDestination
    }

    [RequireComponent(typeof(CharacterController))]
    [DisallowMultipleComponent]
    public sealed partial class CityPedestrianActor : MonoBehaviour
    {
        public const float CollisionHeight = 1.7f;
        public const float CollisionCenterHeight = 0.85f;
        public const float TurnSpeedDegrees = 360f;
        public const float CourtyardWalkingFacingAngle = 25f;

        /// <summary>
        /// A `1 m` sidewalk minus a `0.35 m` agent leaves this much room to
        /// either side of the lane centre. It is a shoulder-shift, not a way
        /// past: two walkers would need `0.70 m` of separation to pass, and
        /// the pavement does not have it.
        /// </summary>
        public const float MaximumLateralOffset = 0.15f;
        public const float LateralOffsetSpeed = 0.5f;
        public const float ArrivalRadius = 0.18f;
        public const float BlockedEscapeSeconds = 1.5f;
        public const float BlockedDisplacementFraction = 0.25f;

        /// <summary>
        /// Inside this range a walker heading for a stop leaves the graph and
        /// steps straight onto its wait slot. The slot sits on the same
        /// sidewalk lane as the node it came from, so the last few metres are
        /// ordinary pavement rather than a route.
        /// </summary>
        public const float DirectWaitSlotDistance = 7f;

        /// <summary>
        /// A doorway transfer is a short scripted walk, not a teleport. It
        /// runs at the design's own pace and gives up if the doorway cannot be
        /// reached in time, which returns the walker to the pavement.
        /// </summary>
        public const float TransferArrivalRadius = 0.12f;
        public const float TransferTurnSpeedDegrees = 540f;

        private readonly List<int> normalCandidates = new List<int>(4);
        private readonly List<int> crosswalkCandidates = new List<int>(2);
        private IWalkableArea walkableArea;
        private CityPedestrianPlan plan;
        private CityPedestrianPresentation presentation;
        private CharacterController characterController;
        private int previousNodeIndex = -1;
        private int targetNodeIndex = -1;
        private CityPedestrianLinkKind incomingLinkKind;
        private float agentRadius;
        private float speed;
        private float animationSpeed;
        private float animationPhase01;
        private int paletteVariant;
        private uint randomState;
        private bool isPrepared;
        private float lateralOffset;
        private float requestedLateralBias;
        private float requestedSpeedScale = 1f;
        private float blockedTime;
        private float nextBlockedLogTime;
        private float? forcedCrosswalkRoll;
        private Vector3? approachTarget;
        private IReadOnlyList<float> approachNodeDistances;
        private IReadOnlyList<float> residentNodeDistances;
        private Vector3? waitSlot, queueEntry;
        private Vector3 waitFacing = Vector3.forward;
        private IReadOnlyList<float> stopApproachNodeDistances;
        private Vector3 transferWaypoint;
        private Vector3 transferDestination;
        private Quaternion transferRotation = Quaternion.identity;
        private bool transferPassedWaypoint;
        private int benchNodeIndex = -1;
        private Vector3? benchApproachWaypoint;
        public bool IsInitialized { get; private set; }
        public bool IsSpawned => presentation != null;
        public bool IsYielding { get; private set; }
        public CityPedestrianMotionState MotionState { get; private set; } =
            CityPedestrianMotionState.Dormant;
        public CityPedestrianPresentation Presentation => presentation;

        /// <summary>Whether this walker is attending to the hero.</summary>
        public bool IsAttending => presentation != null && presentation.IsAttendingToHero;
        public bool IsPersonalSpaceReacting { get; private set; }
        private bool presentedEncounterStep;
        internal int SpawnGeneration { get; private set; }
        public bool HasPresentation => presentation != null;
        public bool CollisionEnabled =>
            characterController != null && characterController.enabled;
        public CharacterController CharacterController => characterController;
        public Vector3 Position => transform.position;
        public Vector3 LastDisplacement { get; private set; }
        private float lastMovementStep;
        internal Vector3 TrafficVelocity => lastMovementStep > 0f
            ? Vector3.ClampMagnitude(Vector3.ProjectOnPlane(LastDisplacement, Vector3.up) / lastMovementStep, speed)
            : Vector3.zero;
        public int PreviousNodeIndex => previousNodeIndex;
        public int TargetNodeIndex => targetNodeIndex;
        public int ResidentDestinationNode { get; private set; } = -1;
        public bool IsAtResidentDestination =>
            MotionState == CityPedestrianMotionState.WaitingAtDestination;
        public float AgentRadius => agentRadius;
        public string SpawnAnchorId { get; private set; } = string.Empty;
        public string DesignId => presentation != null &&
                                  presentation.Registry != null
            ? presentation.Registry.DesignId
            : string.Empty;
        public float MovementSpeed => speed;
        public float AnimationSpeed => animationSpeed;
        public bool RouteEnded =>
            MotionState == CityPedestrianMotionState.RouteEnded;

        /// <summary>
        /// True while this walker belongs to Route 01 rather than to ordinary
        /// roaming. The population director must not recycle it on distance
        /// and must not accelerate its simulation.
        /// </summary>
        public bool IsRouteBound =>
            MotionState == CityPedestrianMotionState.ApproachingStop ||
            MotionState == CityPedestrianMotionState.WaitingAtStop ||
            IsAttachedToVehicle;

        /// <summary>
        /// True from the first step through the doorway until the last step
        /// back out. The bus must treat such a walker as cargo, never as an
        /// obstacle to yield to.
        /// </summary>
        public bool IsAttachedToVehicle =>
            MotionState == CityPedestrianMotionState.Boarding ||
            MotionState == CityPedestrianMotionState.Riding ||
            MotionState == CityPedestrianMotionState.Alighting;

        public bool TransferCompleted { get; private set; }
        public int StopWaitNodeIndex { get; private set; } = -1;
        internal Vector3? QueueApproachTarget => MotionState == CityPedestrianMotionState.ApproachingStop ? queueEntry ?? waitSlot : null;
        public int CrosswalkDecisionCount { get; private set; }
        public int CrosswalksTaken { get; private set; }
        public Vector3 TravelDirection => IsWaitingToCross ? Vector3.zero : GetTravelDirection();
        public float LateralOffset => lateralOffset;
        public float BlockedTime => blockedTime;
        public int DetourCount { get; private set; }

        /// <summary>
        /// Asks this walker to make room without stopping: a speed scale for
        /// queueing behind someone slower, and a shoulder-shift bias where
        /// `+1` leans to its own right.
        /// </summary>
        public void SetAvoidance(float speedScale, float lateralBias)
        {
            requestedSpeedScale = IsFinite(speedScale)
                ? Mathf.Clamp01(speedScale)
                : 1f;
            requestedLateralBias = IsFinite(lateralBias)
                ? Mathf.Clamp(lateralBias, -1f, 1f)
                : 0f;
        }

        /// <summary>Assigns an ordinary street destination. Bus and bench
        /// ownership retain priority; resuming the graph resumes this task.</summary>
        public void SetResidentDestination(int node, IReadOnlyList<float> distances)
        {
            if (plan == null || node < 0 || node >= plan.Nodes.Count)
                throw new ArgumentOutOfRangeException(nameof(node));
            if (distances == null || distances.Count != plan.Nodes.Count)
                throw new ArgumentException("Destination distances must cover the pedestrian graph.", nameof(distances));

            residentNodeDistances = distances;
            if (ResidentDestinationNode == node) return;
            ResidentDestinationNode = node;
            if (MotionState == CityPedestrianMotionState.WaitingAtDestination)
            {
                MotionState = CityPedestrianMotionState.Walking;
                blockedTime = 0f;
                IsYielding = false;
            }
        }

        internal void SettleAtSpawnedDestination()
        {
            if (!IsSpawned || MotionState != CityPedestrianMotionState.Walking || targetNodeIndex < 0 ||
                targetNodeIndex != ResidentDestinationNode ||
                (Position - plan.Nodes[targetNodeIndex].Position).sqrMagnitude > ArrivalRadius * ArrivalRadius)
                throw new InvalidOperationException("A settled resident must spawn on their destination.");

            ReachTargetNode();
        }

        public void ClearResidentDestination()
        {
            ResidentDestinationNode = -1;
            residentNodeDistances = null;
            if (MotionState == CityPedestrianMotionState.WaitingAtDestination)
            {
                MotionState = CityPedestrianMotionState.Walking;
                blockedTime = 0f;
                IsYielding = false;
            }
        }

        public void Initialize(
            IWalkableArea allowedWalkableArea,
            float pedestrianRadius)
        {
            if (IsInitialized)
            {
                throw new InvalidOperationException(
                    "The city pedestrian actor is already initialized.");
            }

            walkableArea = allowedWalkableArea ??
                throw new ArgumentNullException(nameof(allowedWalkableArea));
            if (!IsFinite(pedestrianRadius) || pedestrianRadius <= 0f)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(pedestrianRadius));
            }

            agentRadius = pedestrianRadius;
            characterController = GetComponent<CharacterController>();
            characterController.enabled = false;
            characterController.height = CollisionHeight;
            characterController.radius = agentRadius;
            characterController.center = new Vector3(
                0f,
                CollisionCenterHeight,
                0f);
            characterController.minMoveDistance = 0f;
            characterController.stepOffset = 0.2f;
            IsInitialized = true;
        }

        public void PrepareSpawn(
            CityPedestrianPlan pedestrianPlan,
            CityPedestrianSpawnAnchor anchor,
            int firstTargetNodeIndex,
            float movementSpeed,
            float cycleSpeed,
            float cyclePhase01,
            int visualPaletteVariant,
            uint behaviorSeed)
        {
            if (!IsInitialized)
            {
                throw new InvalidOperationException(
                    "Initialize the city pedestrian actor first.");
            }

            if (isPrepared || presentation != null)
            {
                throw new InvalidOperationException(
                    "The city pedestrian actor already owns a spawn state.");
            }

            plan = pedestrianPlan ??
                throw new ArgumentNullException(nameof(pedestrianPlan));
            if (anchor == null)
            {
                throw new ArgumentNullException(nameof(anchor));
            }

            if (firstTargetNodeIndex != anchor.FirstNodeIndex &&
                firstTargetNodeIndex != anchor.SecondNodeIndex)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(firstTargetNodeIndex));
            }

            if (!IsFinite(movementSpeed) || movementSpeed <= 0f ||
                !IsFinite(cycleSpeed) || cycleSpeed <= 0f ||
                !IsFinite(cyclePhase01))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(movementSpeed),
                    "Spawn motion values must be finite and positive.");
            }

            characterController.enabled = false;
            transform.position = anchor.Position;
            previousNodeIndex = firstTargetNodeIndex == anchor.FirstNodeIndex
                ? anchor.SecondNodeIndex
                : anchor.FirstNodeIndex;
            targetNodeIndex = firstTargetNodeIndex;
            incomingLinkKind = CityPedestrianLinkKind.Sidewalk;
            foreach (int index in plan.GetLinkIndices(previousNodeIndex))
            {
                var link = plan.Links[index];
                if (link.Other(previousNodeIndex) != targetNodeIndex) continue;
                SetWalkingLeg(previousNodeIndex, targetNodeIndex, link.Kind);
                if (crossingExit >= 0 && Vector3.Distance(Position, plan.Nodes[previousNodeIndex].Position) > ArrivalRadius)
                    crossingCommitted = true; // A resident restored in the carriageway continues to the opposite kerb.
                break;
            }
            speed = movementSpeed;
            animationSpeed = cycleSpeed;
            animationPhase01 = Mathf.Repeat(cyclePhase01, 1f);
            paletteVariant = visualPaletteVariant;
            randomState = behaviorSeed != 0u
                ? behaviorSeed
                : 0xA341316Cu;
            SpawnGeneration++;
            SpawnAnchorId = anchor.Id;
            MotionState = CityPedestrianMotionState.Walking;
            IsYielding = false;
            LastDisplacement = Vector3.zero;
            CrosswalkDecisionCount = 0;
            CrosswalksTaken = 0;
            isPrepared = true;
            FaceTargetImmediately();
        }

        public void BindPresentation(
            CityPedestrianPresentation pooledPresentation)
        {
            if (!isPrepared || plan == null)
            {
                throw new InvalidOperationException(
                    "Prepare a spawn before binding its presentation.");
            }

            if (presentation != null)
            {
                throw new InvalidOperationException(
                    "The city pedestrian actor already owns a presentation.");
            }

            if (pooledPresentation == null ||
                !pooledPresentation.IsInitialized)
            {
                throw new ArgumentException(
                    "A bound presentation must be initialized.",
                    nameof(pooledPresentation));
            }

            presentation = pooledPresentation;
            Transform visual = presentation.transform;
            visual.SetParent(transform, false);
            visual.localPosition = Vector3.zero;
            visual.localRotation = Quaternion.identity;
            visual.localScale = Vector3.one;
            // The pooled movement root stays unscaled; its character carries the assigned stature.
            var defaultBody = presentation.GetComponent<CityPedestrianDefaultNpcBody>();
            var proportions = defaultBody != null && defaultBody.Character != null
                ? defaultBody.Character.GetComponent<DefaultNpcBodyShape>() : null;
            float statureRatio = proportions != null ? proportions.HeightRatio : 1f;
            characterController.height = CollisionHeight * statureRatio;
            characterController.center = Vector3.up * (CollisionCenterHeight * statureRatio);
            presentation.Registry.ApplyPaletteVariant(paletteVariant);
            presentation.gameObject.SetActive(true);
            presentation.ConfigureCycle(animationSpeed, animationPhase01);
            presentation.Advance(0f, true, true);
            characterController.enabled = true;
        }

        public CityPedestrianPresentation ReleasePresentation(
            Transform poolRoot)
        {
            EndPersonalSpaceReaction();
            if (characterController != null)
            {
                characterController.enabled = false;
            }

            CityPedestrianPresentation released = presentation;
            presentation = null;
            if (released != null)
            {
                released.ClearAttention();
                released.ClearSeat();
                released.SetMoving(false);
                released.gameObject.SetActive(false);
                released.transform.SetParent(poolRoot, false);
                released.transform.localPosition = Vector3.zero;
                released.transform.localRotation = Quaternion.identity;
                released.transform.localScale = Vector3.one;
            }

            ResetSpawnState();
            return released;
        }

        /// <summary>
        /// Moves this walker and resolves the glance from the resulting body
        /// facing. <paramref name="attentionCandidate"/> is the hero's head.
        /// </summary>
        public void Advance(
            float deltaTime,
            bool shouldYield = false,
            Vector3? initialApproachTarget = null,
            IReadOnlyList<float> initialApproachNodeDistances = null,
            Vector3? attentionCandidate = null,
            CityPedestrianVehicleTraffic vehicleTraffic = null,
            bool holdResidentDestination = false,
            CityPedestrianDirector attentionStreet = null)
        {
            if (!IsSpawned)
            {
                return;
            }

            float safeDeltaTime = SanitizeDeltaTime(deltaTime);
            lastMovementStep = safeDeltaTime;
            approachTarget = initialApproachTarget;
            approachNodeDistances = initialApproachNodeDistances;
            LastDisplacement = Vector3.zero;
            if (presentation.RoadContact.Active)
            {
                Vector3 from = Position;
                presentation.RoadContact.Advance(safeDeltaTime, agentRadius, presentation, characterController);
                LastDisplacement = Position - from;
                blockedTime = 0f;
                IsYielding = true;
                return;
            }
            if (WaitForCrossingGap(safeDeltaTime, vehicleTraffic))
            {
                IsYielding = true;
                blockedTime = 0f;
                approachTarget = null;
                approachNodeDistances = null;
                UpdateAttention();
                if (safeDeltaTime > 0f) presentation.Advance(safeDeltaTime, false);
                return;
            }
            bool retreatFromKerb = steppingOffKerb && vehicleTraffic != null &&
                vehicleTraffic.Blocks(Position, agentRadius) && !vehicleTraffic.PhysicallyBlocks(Position, agentRadius);
            if (retreatFromKerb) SetPassingLane(0f, true);
            if (!retreatFromKerb && AdvanceVehicleYield(safeDeltaTime, vehicleTraffic, out bool vehicleMoving))
            {
                IsYielding = IsYieldingToVehicle;
                blockedTime = 0f;
                approachTarget = null;
                approachNodeDistances = null;
                UpdateAttention();
                if (safeDeltaTime > 0f) presentation.AdvanceTravelled(safeDeltaTime, vehicleMoving, LastDisplacement);
                return;
            }
            if (IsPersonalSpaceReacting)
            {
                // An intentional stop must not trigger the jam/detour timer.
                IsYielding = false;
                blockedTime = 0f;
                approachTarget = null;
                approachNodeDistances = null;
                UpdateAttention();
                if (!presentedEncounterStep && !presentation.IsScolding) presentation.Advance(safeDeltaTime, false, true);
                presentedEncounterStep = false;
                return;
            }

            bool roaming = MotionState == CityPedestrianMotionState.Walking ||
                MotionState == CityPedestrianMotionState.ApproachingStop ||
                MotionState == CityPedestrianMotionState.ApproachingBench;
            bool transferring =
                MotionState == CityPedestrianMotionState.Boarding ||
                MotionState == CityPedestrianMotionState.Alighting ||
                MotionState ==
                CityPedestrianMotionState.WalkingToBenchSeat ||
                MotionState ==
                CityPedestrianMotionState.ReturningFromBench;
            IsYielding = shouldYield && roaming;
            bool moving = false;
            if (transferring)
            {
                // The passenger controller owns the doorway. Ordinary
                // avoidance and the walkable area do not apply inside a bus.
                moving = AdvanceTransfer(safeDeltaTime);
                if (TransferCompleted &&
                    MotionState ==
                    CityPedestrianMotionState.WalkingToBenchSeat)
                {
                    MotionState =
                        CityPedestrianMotionState.WaitingAtBench;
                    blockedTime = 0f;
                }
                else if (TransferCompleted &&
                         MotionState ==
                         CityPedestrianMotionState.ReturningFromBench)
                {
                    int resumeNode = benchNodeIndex;
                    benchNodeIndex = -1;
                    ResumeRoaming(resumeNode);
                }
            }
            // A local activity at a reserved spot owns the standing position and
            // facing. Other walkers still see this capsule and make room for it.
            else if (!holdResidentDestination && AdvancePassingRetreat(safeDeltaTime, vehicleTraffic, out bool retreatMoving))
            {
                moving = retreatMoving;
                IsYielding = true;
                blockedTime = 0f;
            }
            else if (roaming && !holdResidentDestination && footTrip?.Bypass.Count > 0)
            {
                if (!IsYielding) moving = FollowBypass(safeDeltaTime);
            }
            else if (!holdResidentDestination && (HasPassingRequest || returningToLaneCentre) &&
                     TryAdvancePassingLane(safeDeltaTime, shouldYield, vehicleTraffic, out bool passingMoving))
            {
                moving = passingMoving;
                IsYielding = (shouldYield || holdPassingProgress) && !moving;
            }
            else if (!IsYielding && roaming)
            {
                moving = AdvanceWalking(safeDeltaTime);
            }
            else if (IsYielding)
            {
                // A yield that never clears is a deadlock, not courtesy.
                blockedTime += safeDeltaTime;
            }

            if (blockedTime >= BlockedEscapeSeconds && roaming && !holdResidentDestination)
            {
                if (footways == null || !TryRecoverFootway()) TakeDetour();
            }

            approachTarget = null;
            approachNodeDistances = null;
            UpdateAttention();
            presentation.AdvanceTravelled(
                safeDeltaTime,
                moving || ((roaming || transferring) && !IsYielding && safeDeltaTime <= 0f),
                LastDisplacement);

            void UpdateAttention() => presentation.UpdateStreetAttention(attentionCandidate,
                IsAttachedToVehicle || holdResidentDestination ? null : attentionStreet);
        }

        /// <summary>
        /// Lend a grounded walking actor to one brief personal-space gesture.
        /// </summary>
        internal bool TryBeginPersonalSpaceReaction()
        {
            if (!IsSpawned || !isActiveAndEnabled ||
                MotionState != CityPedestrianMotionState.Walking ||
                IsPersonalSpaceReacting || IsYieldingToVehicle || presentation.RoadContact.Active)
            {
                return false;
            }

            IsPersonalSpaceReacting = true;
            blockedTime = 0f;
            LastDisplacement = Vector3.zero;
            presentation.SetMoving(false, true);
            return true;
        }

        internal bool TryEncounterStep(Vector3 step)
        {
            Vector3 from = Position;
            Vector3 to = walkableArea.Constrain(from, from + step, agentRadius);
            if (!CanWalkVehicleSegment(from, to)) return false;
            if (CollisionEnabled) characterController.Move(to - from);
            else transform.position = to;
            presentedEncounterStep = Vector3.Dot(Position - from, step) > step.sqrMagnitude * .5f;
            return presentedEncounterStep;
        }

        internal void EndPersonalSpaceReaction()
        {
            if (!IsPersonalSpaceReacting)
            {
                return;
            }

            presentedEncounterStep = false;
            IsPersonalSpaceReacting = false;
            blockedTime = 0f;
            if (IsSpawned && MotionState == CityPedestrianMotionState.Walking)
            {
                presentation.ResumeStreetWalk();
            }

            presentation?.ClearAuthoredAction();
        }

        /// <summary>Route guidance toward a Route 01 wait slot.</summary>
        public bool BeginStopApproach(
            int waitNodeIndex,
            Vector3 slotPosition,
            Vector3 facing,
            IReadOnlyList<float> waitNodeDistances, Vector3? entry = null)
        {
            if (!IsSpawned ||
                (MotionState != CityPedestrianMotionState.Walking &&
                 MotionState != CityPedestrianMotionState.WaitingAtDestination) ||
                waitNodeIndex < 0 ||
                IsPersonalSpaceReacting ||
                IsYieldingToVehicle ||
                targetNodeIndex < 0 ||
                plan == null ||
                waitNodeDistances == null ||
                waitNodeDistances.Count != plan.Nodes.Count ||
                float.IsPositiveInfinity(waitNodeDistances[targetNodeIndex]))
            {
                return false;
            }

            StopWaitNodeIndex = waitNodeIndex;
            stopApproachNodeDistances = waitNodeDistances;
            waitSlot = slotPosition;
            Vector3 toSlot = slotPosition - Position;
            toSlot.y = 0f;
            queueEntry = toSlot.sqrMagnitude > .025f * .025f ? entry : null;
            Vector3 planarFacing = facing;
            planarFacing.y = 0f;
            waitFacing = planarFacing.sqrMagnitude > 0.0001f
                ? planarFacing.normalized
                : transform.forward;
            MotionState = CityPedestrianMotionState.ApproachingStop;
            blockedTime = 0f;
            return true;
        }

        /// <summary>
        /// Returns a stop-bound walker to ordinary roaming without moving it.
        /// </summary>
        public void CancelStopApproach()
        {
            if (MotionState != CityPedestrianMotionState.ApproachingStop &&
                MotionState != CityPedestrianMotionState.WaitingAtStop)
            {
                return;
            }

            presentation?.ClearBusArrival();
            StopWaitNodeIndex = -1;
            stopApproachNodeDistances = null;
            waitSlot = null;
            queueEntry = null;
            blockedTime = 0f;
            MotionState = targetNodeIndex >= 0
                ? CityPedestrianMotionState.Walking
                : CityPedestrianMotionState.RouteEnded;
        }

        /// <summary>
        /// Sends this walker to a free bench. It walks the graph toward
        /// the bench's own node with the same guidance as the Route 01
        /// stop approach; reaching that node hands over to a short
        /// scripted off-network walk onto the seat slot, because the
        /// pavement network ends at the kerb and a bench does not stand
        /// on it.
        /// </summary>
        public bool BeginBenchApproach(
            int benchNode,
            Vector3 slotPosition,
            Vector3 facing,
            IReadOnlyList<float> benchNodeDistances, Vector3? approachWaypoint = null)
        {
            if (!IsSpawned ||
                MotionState != CityPedestrianMotionState.Walking ||
                targetNodeIndex < 0 ||
                IsPersonalSpaceReacting ||
                IsYieldingToVehicle ||
                plan == null ||
                benchNode < 0 ||
                benchNode >= plan.Nodes.Count ||
                benchNodeDistances == null ||
                benchNodeDistances.Count != plan.Nodes.Count ||
                float.IsPositiveInfinity(
                    benchNodeDistances[targetNodeIndex]))
            {
                return false;
            }

            benchNodeIndex = benchNode;
            benchApproachWaypoint = approachWaypoint;
            stopApproachNodeDistances = benchNodeDistances;
            waitSlot = slotPosition;
            Vector3 planarBenchFacing = facing;
            planarBenchFacing.y = 0f;
            waitFacing = planarBenchFacing.sqrMagnitude > 0.0001f
                ? planarBenchFacing.normalized
                : transform.forward;
            MotionState = CityPedestrianMotionState.ApproachingBench;
            blockedTime = 0f;
            return true;
        }

        /// <summary>
        /// Returns a bench-bound walker to ordinary roaming. A walker
        /// caught mid-crossing is put back on the bench's own node
        /// first, so it never resumes outside the walkable network.
        /// </summary>
        public void CancelBenchActivity()
        {
            if (MotionState ==
                CityPedestrianMotionState.WalkingToBenchSeat ||
                MotionState == CityPedestrianMotionState.WaitingAtBench)
            {
                if (plan != null &&
                    benchNodeIndex >= 0 &&
                    benchNodeIndex < plan.Nodes.Count)
                {
                    transform.position =
                        plan.Nodes[benchNodeIndex].Position;
                }

                ResumeRoaming(benchNodeIndex);
                benchNodeIndex = -1;
                return;
            }

            if (MotionState !=
                CityPedestrianMotionState.ApproachingBench)
            {
                return;
            }

            benchNodeIndex = -1;
            stopApproachNodeDistances = null;
            waitSlot = null;
            blockedTime = 0f;
            MotionState = targetNodeIndex >= 0
                ? CityPedestrianMotionState.Walking
                : CityPedestrianMotionState.RouteEnded;
        }

        /// <summary>
        /// Drops the arrived walker onto the bench: the presentation
        /// takes the seated pose on the anchor and the root plants at
        /// the seat, exactly as a bus seat does.
        /// </summary>
        public bool BeginBenchSit(
            Vector3 seatPosition,
            Quaternion seatRotation,
            Transform seatAnchor,
            CityPedestrianSeatedRide seatedRide,
            Vector3? floorPosition = null)
        {
            if (!IsSpawned || MotionState != CityPedestrianMotionState.WaitingAtBench) return false;

            // The authored seat and its ground come from the same placed bench.
            // Establish the neutral root before solving contact against the plank.
            var previous = new Pose(transform.position, transform.rotation);
            transform.SetPositionAndRotation(floorPosition ?? seatPosition, seatRotation);
            bool bound = floorPosition.HasValue
                ? presentation.TrySeat(seatAnchor, seatedRide, Vector3.up, floorPosition.Value, seatRotation * Vector3.forward)
                : presentation.TrySeat(seatAnchor, seatedRide);
            if (!bound)
            {
                transform.SetPositionAndRotation(previous.position, previous.rotation);
                return false;
            }
            if (characterController != null) characterController.enabled = false;
            blockedTime = 0f;
            MotionState = CityPedestrianMotionState.SittingOnBench;
            presentation.SynchronizeSeatContact();
            return true;
        }

        /// <summary>
        /// Stands the sitter up at the bench slot and walks it back to
        /// the bench's node the same scripted way it came, before
        /// ordinary roaming resumes on the network.
        /// </summary>
        public bool StandUpFromBench(Vector3 standPosition)
        {
            if (MotionState != CityPedestrianMotionState.SittingOnBench ||
                plan == null ||
                benchNodeIndex < 0 ||
                benchNodeIndex >= plan.Nodes.Count)
            {
                return false;
            }

            presentation.ClearSeat();
            transform.position = standPosition;
            transferWaypoint = benchApproachWaypoint ?? standPosition;
            transferDestination = plan.Nodes[benchNodeIndex].Position;
            Vector3 back = transferDestination - standPosition;
            back.y = 0f;
            transferRotation = back.sqrMagnitude > 0.0001f
                ? Quaternion.LookRotation(back.normalized, Vector3.up)
                : transform.rotation;
            transferPassedWaypoint = false;
            TransferCompleted = false;
            blockedTime = 0f;
            MotionState = CityPedestrianMotionState.ReturningFromBench;
            return true;
        }

        private void BeginBenchSeatCrossing()
        {
            if (characterController != null)
            {
                characterController.enabled = false;
            }

            transferDestination = waitSlot ?? transform.position;
            transferWaypoint = benchApproachWaypoint ?? transferDestination;
            transferRotation = Quaternion.LookRotation(
                waitFacing,
                Vector3.up);
            transferPassedWaypoint = false;
            TransferCompleted = false;
            stopApproachNodeDistances = null;
            waitSlot = null;
            blockedTime = 0f;
            MotionState = CityPedestrianMotionState.WalkingToBenchSeat;
        }

        /// <summary>
        /// Starts a scripted doorway transfer through
        /// <paramref name="waypoint"/> to <paramref name="destination"/>. The
        /// capsule is released for the crossing: a bus floor is not walkable
        /// area, and the doorway is narrower than the lateral room the
        /// pavement avoidance assumes.
        /// </summary>
        public bool BeginTransfer(
            bool boarding,
            Vector3 waypoint,
            Vector3 destination,
            Quaternion destinationRotation,
            Vector3? secondWaypoint = null,
            Vector3? thirdWaypoint = null,
            Vector3? fourthWaypoint = null)
        {
            if (!IsSpawned || IsYieldingToVehicle)
            {
                return false;
            }

            if (boarding)
            {
                if (MotionState != CityPedestrianMotionState.WaitingAtStop &&
                    MotionState != CityPedestrianMotionState.ApproachingStop)
                {
                    return false;
                }
            }
            else if (MotionState != CityPedestrianMotionState.Riding)
            {
                return false;
            }

            transferWaypoint = waypoint;
            transferStopCount = 0;
            transferStopIndex = 0;
            if (secondWaypoint.HasValue) remainingTransferStops[transferStopCount++] = secondWaypoint.Value;
            if (thirdWaypoint.HasValue) remainingTransferStops[transferStopCount++] = thirdWaypoint.Value;
            if (fourthWaypoint.HasValue) remainingTransferStops[transferStopCount++] = fourthWaypoint.Value;
            transferDestination = destination;
            transferRotation = destinationRotation;
            transferPassedWaypoint = false;
            TransferCompleted = false;
            blockedTime = 0f;
            waitSlot = null;
            if (characterController != null)
            {
                characterController.enabled = false;
            }

            presentation.BeginBusTransfer();
            MotionState = boarding
                ? CityPedestrianMotionState.Boarding
                : CityPedestrianMotionState.Alighting;
            return true;
        }

        private readonly Vector3[] remainingTransferStops = new Vector3[3];
        private int transferStopIndex, transferStopCount;

        internal bool BeginStandingRide(Transform floor, Transform grip, Vector3 up, bool preloaded)
        {
            var expected = preloaded ? CityPedestrianMotionState.Walking : CityPedestrianMotionState.Boarding;
            if (!IsSpawned || IsYieldingToVehicle || MotionState != expected ||
                !presentation.TryStandInBus(floor, grip, up)) return false;
            if (characterController != null) characterController.enabled = false;
            waitSlot = null;
            stopApproachNodeDistances = null;
            blockedTime = 0f;
            TransferCompleted = false;
            MotionState = CityPedestrianMotionState.Riding;
            return true;
        }

        /// <summary>
        /// Hands the seated pose to the passenger controller. The walker stops
        /// simulating: its root is late-synchronised to the actor-local seat
        /// pose every frame, exactly as the hero's is.
        /// </summary>
        public bool BeginRide(
            Transform seatAnchor,
            CityPedestrianSeatedRide seatedRide,
            Vector3? surfaceUp = null, Vector3? floor = null, Vector3? facing = null)
        {
            if (!IsSpawned ||
                MotionState != CityPedestrianMotionState.Boarding ||
                !BindPassengerSeat(seatAnchor, seatedRide, surfaceUp, floor, facing))
            {
                return false;
            }

            if (characterController != null)
            {
                characterController.enabled = false;
            }

            TransferCompleted = false;
            MotionState = CityPedestrianMotionState.Riding;
            return true;
        }

        /// <summary>
        /// Seats a freshly activated walker that is already aboard. A bus
        /// spawns with passengers in it the same way it spawns with a driver:
        /// they were never on this pavement, so there is no doorway crossing
        /// to play and no transfer to complete.
        /// </summary>
        public bool BeginSeatedRide(
            Transform seatAnchor,
            CityPedestrianSeatedRide seatedRide,
            Vector3? surfaceUp = null, Vector3? floor = null, Vector3? facing = null)
        {
            if (!IsSpawned || IsYieldingToVehicle ||
                MotionState != CityPedestrianMotionState.Walking ||
                !BindPassengerSeat(seatAnchor, seatedRide, surfaceUp, floor, facing))
            {
                return false;
            }

            if (characterController != null)
            {
                characterController.enabled = false;
            }

            waitSlot = null;
            stopApproachNodeDistances = null;
            blockedTime = 0f;
            TransferCompleted = false;
            MotionState = CityPedestrianMotionState.Riding;
            return true;
        }

        private bool BindPassengerSeat(Transform anchor, CityPedestrianSeatedRide ride, Vector3? normal,
            Vector3? floor, Vector3? facing) => floor.HasValue
            ? presentation.TrySeat(anchor, ride, normal ?? transform.up, floor.Value, facing ?? transform.forward)
            : presentation.TrySeat(anchor, ride, normal ?? transform.up);

        /// <summary>
        /// Places this walker back on the pavement and resumes ordinary
        /// roaming from the stop's own graph node.
        /// </summary>
        public void ResumeRoaming(int fromNodeIndex)
        {
            if (presentation != null)
            {
                presentation.ClearSeat();
            }

            StopWaitNodeIndex = -1;
            stopApproachNodeDistances = null;
            waitSlot = null;
            transferPassedWaypoint = false;
            TransferCompleted = false;
            blockedTime = 0f;
            lateralOffset = 0f;
            if (fromNodeIndex >= 0 && plan != null &&
                fromNodeIndex < plan.Nodes.Count)
            {
                ClearCrossing();
                previousNodeIndex = -1;
                targetNodeIndex = fromNodeIndex;
                incomingLinkKind = CityPedestrianLinkKind.Sidewalk;
            }

            if (characterController != null && IsSpawned)
            {
                characterController.enabled = true;
            }

            MotionState = targetNodeIndex >= 0
                ? CityPedestrianMotionState.Walking
                : CityPedestrianMotionState.RouteEnded;
            FaceTargetImmediately();
        }

        /// <summary>
        /// Moves the world root while riding. The gameplay hierarchy is never
        /// reparented, so a pooled or deactivated bus slot cannot disable a
        /// passenger.
        /// </summary>
        public void SetRidePose(Vector3 position, Quaternion rotation)
        {
            if (MotionState != CityPedestrianMotionState.Riding)
            {
                return;
            }

            transform.SetPositionAndRotation(position, rotation);
            presentation.SynchronizeSeatContact();
        }

        private bool AdvanceTransfer(float deltaTime)
        {
            if (deltaTime <= 0f || TransferCompleted)
            {
                return false;
            }

            Vector3 current = transform.position;
            Vector3 target = transferPassedWaypoint
                ? transferDestination
                : transferWaypoint;
            Vector3 offset = target - current;
            float distance = offset.magnitude;
            bool busTransfer = MotionState == CityPedestrianMotionState.Boarding || MotionState == CityPedestrianMotionState.Alighting;
            // Reach the sill before turning into the aisle or stepping down.
            // The looser bench arrival radius would cut the corner below the deck.
            if (distance <= (busTransfer ? .001f : TransferArrivalRadius))
            {
                if (!transferPassedWaypoint)
                {
                    if (busTransfer && transferStopIndex < transferStopCount)
                    {
                        transferWaypoint = remainingTransferStops[transferStopIndex++];
                        return true;
                    }
                    transferPassedWaypoint = true;
                    return true;
                }

                transform.position = transferDestination;
                transform.rotation = transferRotation;
                TransferCompleted = true;
                return false;
            }

            Vector3 direction = offset / distance;
            float step = Mathf.Min(speed * deltaTime, distance);
            transform.position = current + (direction * step);
            Vector3 planar = direction;
            planar.y = 0f;
            if (planar.sqrMagnitude > 0.0001f)
            {
                transform.rotation = Quaternion.RotateTowards(
                    transform.rotation,
                    Quaternion.LookRotation(planar.normalized, Vector3.up),
                    TransferTurnSpeedDegrees * deltaTime);
            }

            LastDisplacement = transform.position - current;
            return true;
        }

        internal void ForceNextCrosswalkRoll(float roll)
        {
            forcedCrosswalkRoll = Mathf.Clamp01(roll);
        }

        private bool AdvanceWalking(float deltaTime)
        {
            if (deltaTime <= 0f || targetNodeIndex < 0)
            {
                return false;
            }

            Vector3 current = transform.position;
            bool directToWaitSlot = TryGetDirectWaitSlot(current, out Vector3 slot);
            Vector3 target = directToWaitSlot
                ? slot
                : plan.Nodes[targetNodeIndex].Position;
            Vector3 planarOffset = target - current;
            planarOffset.y = 0f;
            float distance = planarOffset.magnitude;
            CityPedestrianLink curvedLink = null;
            bool curvedWalking = !directToWaitSlot && TryGetCurvedWalkingLink(out curvedLink);
            // Courtyard corners can sit close to a real wall. Reach the knot
            // before selecting the next leg instead of rounding it early.
            // Stop inside the reserved slot: the street's ordinary arrival
            // tolerance can leave the waiter's shoulder in the through footway.
            bool workEntrance = curvedLink?.Kind == CityPedestrianLinkKind.WorkEntrance;
            bool followsPrecisePath = workEntrance || curvedLink?.Kind == CityPedestrianLinkKind.Courtyard;
            float arrivalRadius = directToWaitSlot || followsPrecisePath
                ? 0.025f : incomingLinkKind == CityPedestrianLinkKind.Stair ? .055f : ArrivalRadius;
            if (distance <= arrivalRadius)
            {
                if (directToWaitSlot)
                {
                    ArriveAtWaitSlot();
                    return false;
                }

                ReachTargetNode();
                return false;
            }

            Vector3 direction = planarOffset / distance;
            // Steer at a point offset across the lane rather than at the node
            // itself, so making room is ordinary steering and the walker
            // re-centres on its own once the way is clear.
            Vector3 right = new Vector3(direction.z, 0f, -direction.x);
            lateralOffset = Mathf.MoveTowards(
                lateralOffset,
                requestedLateralBias * MaximumLateralOffset,
                LateralOffsetSpeed * deltaTime);
            float shoulder = directToWaitSlot ? lateralOffset * Mathf.Clamp01(distance) : lateralOffset;
            Vector3 steerOffset =
                (target + (right * shoulder)) - current;
            steerOffset.y = 0f;
            float steerDistance = steerOffset.magnitude;
            Vector3 steerDirection = steerDistance > 0.0001f
                ? steerOffset / steerDistance
                : direction;
            if (!curvedWalking)
                transform.rotation = Quaternion.RotateTowards(
                    transform.rotation,
                    Quaternion.LookRotation(steerDirection, Vector3.up),
                    TurnSpeedDegrees * deltaTime);
            float step = speed * requestedSpeedScale * deltaTime;
            float intended = Mathf.Min(step, steerDistance);
            float heightAmount = Mathf.Min(1f, intended / distance);
            Vector3 desired = current + (steerDirection * intended);
            desired.y = Mathf.Lerp(current.y, target.y, heightAmount);
            if (curvedWalking)
            {
                CityRoadPath path = curvedLink.Path;
                bool forward = targetNodeIndex == curvedLink.SecondNodeIndex;
                float along = ProjectWalkingPoint(path, new Vector2(current.x, current.z));
                float next = Mathf.Clamp(along + (forward ? step : -step), 0f, path.Length);
                CityRoadSample sample = path.SampleDistance(next);
                Vector2 tangent = sample.Tangent * (forward ? 1f : -1f);
                Vector2 laneRight = new Vector2(tangent.y, -tangent.x);
                float pathLateralOffset = workEntrance ? 0f : lateralOffset;
                if (curvedLink.Kind == CityPedestrianLinkKind.Courtyard)
                    pathLateralOffset *= Mathf.Clamp01(forward ? path.Length - next : next);
                Vector2 point = sample.Position + laneRight * pathLateralOffset;
                Vector2 currentXZ = new Vector2(current.x, current.z);
                float stride = step;
                if (followsPrecisePath)
                {
                    Vector2 requested = point - currentXZ;
                    stride = 0f;
                    if (requested.sqrMagnitude > 0.0000001f)
                    {
                        // At a courtyard corner, turn before stepping into the
                        // next leg. Shoulder steering is part of that direction.
                        Vector3 facing = new Vector3(requested.x, 0f, requested.y).normalized;
                        transform.rotation = Quaternion.RotateTowards(transform.rotation,
                            Quaternion.LookRotation(facing, Vector3.up), TurnSpeedDegrees * deltaTime);
                        float angle = Vector3.Angle(transform.forward, facing);
                        stride = step * Mathf.SmoothStep(0f, 1f,
                            Mathf.Clamp01(1f - angle / CourtyardWalkingFacingAngle));
                    }
                }
                else
                {
                    steerDirection = new Vector3(tangent.x, 0f, tangent.y);
                    transform.rotation = Quaternion.RotateTowards(transform.rotation,
                        Quaternion.LookRotation(steerDirection, Vector3.up), TurnSpeedDegrees * deltaTime);
                }
                // Collision can hold the capsule above the sampled pavement.
                // Correct its height separately so that gap never consumes the stride.
                Vector2 moved = Vector2.MoveTowards(currentXZ, point, stride);
                float pathHeight = curvedLink.PathHeightSampler != null
                    ? curvedLink.PathHeightSampler(followsPrecisePath ? moved : point)
                    : Mathf.Lerp(plan.Nodes[curvedLink.FirstNodeIndex].Position.y,
                        plan.Nodes[curvedLink.SecondNodeIndex].Position.y, next / path.Length);
                desired = new Vector3(moved.x,
                    followsPrecisePath ? pathHeight : Mathf.MoveTowards(current.y, pathHeight, step), moved.y);
                intended = Vector2.Distance(currentXZ, moved);
            }
            Vector3 constrained = walkableArea.Constrain(
                current,
                desired,
                agentRadius);
            if (followsPrecisePath && curvedLink.PathHeightSampler != null)
                constrained.y = constrained.x == desired.x && constrained.z == desired.z
                    ? desired.y : curvedLink.PathHeightSampler(new Vector2(constrained.x, constrained.z));
            if (CollisionEnabled)
            {
                characterController.Move(constrained - current);
            }
            else
            {
                transform.position = constrained;
            }

            LastDisplacement = transform.position - current;
            Vector3 travelled = LastDisplacement;
            travelled.y = 0f;
            // Wanting to move and not moving is the signal that matters: a
            // walker pressed against a prop and one nose to nose with another
            // walker look identical from here, and both need the same way out.
            if (intended > 0.0001f &&
                travelled.magnitude < intended * BlockedDisplacementFraction)
            {
                blockedTime += deltaTime;
            }
            else
            {
                blockedTime = 0f;
            }

            Vector3 remaining = transform.position - target;
            remaining.y = 0f;
            if (remaining.magnitude <= arrivalRadius)
            {
                if (directToWaitSlot)
                {
                    ArriveAtWaitSlot();
                }
                else
                {
                    ReachTargetNode();
                }
            }

            return LastDisplacement.sqrMagnitude > 0.000001f;
        }

        private bool TryGetCurvedWalkingLink(out CityPedestrianLink link)
        {
            link = null;
            if (previousNodeIndex < 0 || targetNodeIndex < 0) return false;
            IReadOnlyList<int> indices = plan.GetLinkIndices(previousNodeIndex);
            for (int i = 0; i < indices.Count; i++)
            {
                CityPedestrianLink candidate = plan.Links[indices[i]];
                if (candidate.Path != null && candidate.Other(previousNodeIndex) == targetNodeIndex)
                {
                    link = candidate;
                    return true;
                }
            }
            return false;
        }

        private void ReachTargetNode()
        {
            int reachedNode = targetNodeIndex;
            if (reachedNode == crossingExit) ClearCrossing();
            if (MotionState == CityPedestrianMotionState.ApproachingBench &&
                reachedNode == benchNodeIndex)
            {
                BeginBenchSeatCrossing();
                return;
            }

            bool goingToStop = MotionState == CityPedestrianMotionState.ApproachingStop;
            if (goingToStop && reachedNode == StopWaitNodeIndex)
            {
                // Both ends now refer to this sidewalk. The last metres into
                // the recessed waiting place no longer belong to a crosswalk.
                SetWalkingLeg(reachedNode, reachedNode, CityPedestrianLinkKind.Sidewalk);
                return;
            }
            if (goingToStop || MotionState == CityPedestrianMotionState.Walking &&
                ResidentDestinationNode >= 0 && residentNodeDistances != null)
            {
                if (!goingToStop && reachedNode == ResidentDestinationNode)
                {
                    MotionState = CityPedestrianMotionState.WaitingAtDestination;
                    blockedTime = 0f;
                    lateralOffset = 0f;
                    IsYielding = false;
                    return;
                }

                // A destination can be a dead end or lie behind the walker.
                // Unlike roaming, use every link, including the one just
                // traversed, and measure curved links by their physical path.
                int destinationLink = SelectDestinationLink(reachedNode,
                    goingToStop ? stopApproachNodeDistances : residentNodeDistances);
                if (destinationLink < 0)
                {
                    targetNodeIndex = -1;
                    MotionState = CityPedestrianMotionState.RouteEnded;
                    return;
                }

                CityPedestrianLink next = plan.Links[destinationLink];
                SetWalkingLeg(reachedNode, next.Other(reachedNode), next.Kind);
                return;
            }

            normalCandidates.Clear();
            crosswalkCandidates.Clear();
            IReadOnlyList<int> linkIndices =
                plan.GetLinkIndices(reachedNode);
            for (int index = 0; index < linkIndices.Count; index++)
            {
                int linkIndex = linkIndices[index];
                CityPedestrianLink link = plan.Links[linkIndex];
                int other = link.Other(reachedNode);
                if (other == previousNodeIndex || link.IsPrivateEntrance)
                {
                    continue;
                }

                if (link.Kind == CityPedestrianLinkKind.Crosswalk)
                {
                    crosswalkCandidates.Add(linkIndex);
                }
                else
                {
                    normalCandidates.Add(linkIndex);
                }
            }

            int selectedLink = -1;
            bool canChooseCrosswalk =
                incomingLinkKind != CityPedestrianLinkKind.Crosswalk &&
                crosswalkCandidates.Count > 0;
            if (canChooseCrosswalk)
            {
                CrosswalkDecisionCount++;
                bool takeCrosswalk = NextCrosswalkRoll() <
                                     CityPedestrianPlanner
                                         .CrosswalkChoiceProbability;
                if (takeCrosswalk || normalCandidates.Count == 0)
                {
                    selectedLink = SelectCandidate(crosswalkCandidates);
                    CrosswalksTaken++;
                }
            }

            if (selectedLink < 0 && normalCandidates.Count > 0)
            {
                selectedLink = SelectCandidate(normalCandidates);
            }

            if (selectedLink < 0 && crosswalkCandidates.Count > 0)
            {
                selectedLink = SelectCandidate(crosswalkCandidates);
            }

            if (selectedLink < 0)
            {
                targetNodeIndex = -1;
                MotionState = CityPedestrianMotionState.RouteEnded;
                return;
            }

            CityPedestrianLink selected = plan.Links[selectedLink];
            SetWalkingLeg(reachedNode, selected.Other(reachedNode), selected.Kind);
        }

        private int SelectDestinationLink(int reachedNode, IReadOnlyList<float> distances)
        {
            if (footTrip?.Next >= 0 && footTrip.Goal == FootwayGoal)
            {
                int next = footTrip.Next;
                var link = plan.Links[next];
                if (link.FirstNodeIndex == reachedNode || link.SecondNodeIndex == reachedNode)
                {
                    footTrip.Enter(-1, next, 0);
                    return next;
                }
                footTrip.Clear();
            }
            int selected = -1;
            float bestDistance = float.PositiveInfinity;
            IReadOnlyList<int> links = plan.GetLinkIndices(reachedNode);
            for (int index = 0; index < links.Count; index++)
            {
                CityPedestrianLink link = plan.Links[links[index]];
                int other = link.Other(reachedNode);
                float remaining = distances[other];
                if (!IsFinite(remaining)) continue;
                Vector3 offset = plan.Nodes[other].Position - plan.Nodes[reachedNode].Position;
                offset.y = 0f;
                float distance = (link.Path?.Length ?? offset.magnitude) + remaining;
                if (distance < bestDistance - .0001f)
                {
                    bestDistance = distance;
                    selected = links[index];
                }
            }

            return selected;
        }

        private bool TryGetDirectWaitSlot(Vector3 current, out Vector3 slot)
        {
            slot = default;
            if (MotionState != CityPedestrianMotionState.ApproachingStop ||
                !waitSlot.HasValue || incomingLinkKind == CityPedestrianLinkKind.Crosswalk ||
                previousNodeIndex != StopWaitNodeIndex && targetNodeIndex != StopWaitNodeIndex)
            {
                return false;
            }

            Vector3 offset = waitSlot.Value - current;
            offset.y = 0f;
            if ((previousNodeIndex != StopWaitNodeIndex || targetNodeIndex != StopWaitNodeIndex) && offset.sqrMagnitude >
                DirectWaitSlotDistance * DirectWaitSlotDistance)
            {
                return false;
            }

            // Reach the mouth of the reserved branch before turning off the pavement.
            // The diagonal from the sidewalk node can cross the shelter's solid pole.
            slot = queueEntry ?? waitSlot.Value;
            return true;
        }

        private void ArriveAtWaitSlot()
        {
            if (queueEntry.HasValue)
            {
                queueEntry = null;
                blockedTime = 0f;
                return;
            }
            MotionState = CityPedestrianMotionState.WaitingAtStop;
            blockedTime = 0f;
            lateralOffset = 0f;
            if (waitFacing.sqrMagnitude > 0.0001f)
            {
                transform.rotation = Quaternion.LookRotation(
                    waitFacing,
                    Vector3.up);
            }
        }

        // Backtrack only after trying a local bypass. A scheduled actor can
        // already have an alternative path queued from the previous junction.
        private void TakeDetour()
        {
            float blockedSeconds = blockedTime;
            blockedTime = 0f;
            lateralOffset = 0f;
            if (previousNodeIndex < 0 || targetNodeIndex < 0)
            {
                return;
            }

            int reached = targetNodeIndex;
            int reversed = previousNodeIndex;
            if (GameLog.IsVerbose && Time.unscaledTime >= nextBlockedLogTime)
            {
                nextBlockedLogTime = Time.unscaledTime + 15f;
                Vector3 feet = Position;
                GameLog.Debug("pedestrian", "route_blocked",
                    GameLog.Field("spawn", SpawnAnchorId), GameLog.Field("state", MotionState.ToString()),
                    GameLog.Field("from", plan.Nodes[previousNodeIndex].Id), GameLog.Field("to", plan.Nodes[targetNodeIndex].Id),
                    GameLog.Field("x", feet.x), GameLog.Field("y", feet.y), GameLog.Field("z", feet.z),
                    GameLog.Field("blocked_s", blockedSeconds), GameLog.Field("yielding", IsYielding));
            }
            bool onRoad = IsCrossingRoad;
            ClearCrossing();
            SetWalkingLeg(reached, reversed, incomingLinkKind);
            if (onRoad && crossingExit >= 0) crossingCommitted = true;
            DetourCount++;
            FaceTargetImmediately();
        }

        private int SelectCandidate(IReadOnlyList<int> candidates)
        {
            int preferredCount = 0;
            for (int index = 0; index < candidates.Count; index++)
            {
                CityPedestrianLink link = plan.Links[candidates[index]];
                int other = link.Other(targetNodeIndex);
                if (plan.GetLinkIndices(other).Count > 1)
                {
                    preferredCount++;
                }
            }

            if ((MotionState == CityPedestrianMotionState.ApproachingStop ||
                 MotionState ==
                 CityPedestrianMotionState.ApproachingBench) &&
                stopApproachNodeDistances != null &&
                waitSlot.HasValue)
            {
                return SelectClosestCandidate(
                    candidates,
                    preferredCount > 0,
                    waitSlot.Value,
                    stopApproachNodeDistances);
            }

            if (approachTarget.HasValue)
            {
                return SelectClosestCandidate(
                    candidates,
                    preferredCount > 0,
                    approachTarget.Value,
                    approachNodeDistances);
            }

            int selectableCount = preferredCount > 0
                ? preferredCount
                : candidates.Count;
            int selection = Mathf.FloorToInt(
                NextRandom01() * selectableCount);
            for (int index = 0; index < candidates.Count; index++)
            {
                CityPedestrianLink link = plan.Links[candidates[index]];
                int other = link.Other(targetNodeIndex);
                if (preferredCount > 0 &&
                    plan.GetLinkIndices(other).Count <= 1)
                {
                    continue;
                }

                if (selection-- == 0)
                {
                    return candidates[index];
                }
            }

            return candidates[0];
        }

        private int SelectClosestCandidate(
            IReadOnlyList<int> candidates,
            bool preferConnectedNodes,
            Vector3 target,
            IReadOnlyList<float> nodeDistances)
        {
            int selectedLink = -1;
            float selectedGraphDistance = float.PositiveInfinity;
            float selectedDistance = float.PositiveInfinity;
            bool hasGraphDistances =
                nodeDistances != null &&
                nodeDistances.Count == plan.Nodes.Count;
            for (int index = 0; index < candidates.Count; index++)
            {
                CityPedestrianLink link = plan.Links[candidates[index]];
                int other = link.Other(targetNodeIndex);
                if (preferConnectedNodes &&
                    plan.GetLinkIndices(other).Count <= 1)
                {
                    continue;
                }

                Vector3 position = plan.Nodes[other].Position;
                float deltaX = position.x - target.x;
                float deltaZ = position.z - target.z;
                float distance = (deltaX * deltaX) +
                                 (deltaZ * deltaZ);
                Vector3 leg = position - plan.Nodes[targetNodeIndex].Position;
                leg.y = 0f;
                float graphDistance = hasGraphDistances
                    ? (link.Path?.Length ?? leg.magnitude) + nodeDistances[other]
                    : float.PositiveInfinity;
                if (selectedLink < 0 ||
                    graphDistance < selectedGraphDistance - 0.0001f ||
                    (Mathf.Abs(
                         graphDistance - selectedGraphDistance) <= 0.0001f &&
                     distance < selectedDistance))
                {
                    selectedGraphDistance = graphDistance;
                    selectedDistance = distance;
                    selectedLink = candidates[index];
                }
            }

            return selectedLink >= 0 ? selectedLink : candidates[0];
        }

        private float NextCrosswalkRoll()
        {
            if (forcedCrosswalkRoll.HasValue)
            {
                float result = forcedCrosswalkRoll.Value;
                forcedCrosswalkRoll = null;
                return result;
            }

            return NextRandom01();
        }

        private float NextRandom01()
        {
            randomState ^= randomState << 13;
            randomState ^= randomState >> 17;
            randomState ^= randomState << 5;
            return CityPedestrianStableHash.ToUnitFloat(randomState);
        }

        private void FaceTargetImmediately()
        {
            Vector3 direction = GetTravelDirection();
            if (direction.sqrMagnitude > 0.0001f)
            {
                transform.rotation = Quaternion.LookRotation(
                    direction,
                    Vector3.up);
            }
        }

        private Vector3 GetTravelDirection()
        {
            if (plan == null || targetNodeIndex < 0 || IsAtResidentDestination)
            {
                return Vector3.zero;
            }

            Vector3 direction =
                plan.Nodes[targetNodeIndex].Position - transform.position;
            direction.y = 0f;
            return direction.sqrMagnitude > 0.0001f
                ? direction.normalized
                : Vector3.zero;
        }

        private void ResetSpawnState()
        {
            footTrip?.Reset(null);
            SetPassingLane(0f, false);
            returningToLaneCentre = steppingOffKerb = false;
            ResetPassingRetreat();
            ResetVehicleYield();
            ClearCrossing();
            projectedPath = null;
            plan = null;
            previousNodeIndex = -1;
            targetNodeIndex = -1;
            incomingLinkKind = CityPedestrianLinkKind.Sidewalk;
            speed = 0f;
            animationSpeed = 0f;
            animationPhase01 = 0f;
            paletteVariant = 0;
            randomState = 0u;
            isPrepared = false;
            lateralOffset = 0f;
            requestedLateralBias = 0f;
            requestedSpeedScale = 1f;
            blockedTime = 0f;
            nextBlockedLogTime = 0f;
            forcedCrosswalkRoll = null;
            approachTarget = null;
            approachNodeDistances = null;
            ResidentDestinationNode = -1;
            residentNodeDistances = null;
            stopApproachNodeDistances = null;
            waitSlot = null;
            queueEntry = null;
            waitFacing = Vector3.forward;
            transferPassedWaypoint = false;
            transferRotation = Quaternion.identity;
            TransferCompleted = false;
            benchNodeIndex = -1;
            benchApproachWaypoint = null;
            StopWaitNodeIndex = -1;
            SpawnAnchorId = string.Empty;
            presentedEncounterStep = false;
            IsPersonalSpaceReacting = false;
            MotionState = CityPedestrianMotionState.Dormant;
            IsYielding = false;
            LastDisplacement = Vector3.zero;
            CrosswalkDecisionCount = 0;
            CrosswalksTaken = 0;
            DetourCount = 0;
        }

        private static float SanitizeDeltaTime(float deltaTime)
        {
            return IsFinite(deltaTime)
                ? Mathf.Max(0f, deltaTime)
                : 0f;
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }
    }
}
