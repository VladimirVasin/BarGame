using System;
using System.Collections.Generic;
using UnityEngine;

namespace BarPromenade
{
    public enum CityBusMotionState
    {
        Dormant = 0,
        Entering,
        Cruising,
        ApproachingStop,
        Yielding,
        Dwelling,
        RouteEnded
    }

    [RequireComponent(typeof(BoxCollider), typeof(Rigidbody))]
    [DisallowMultipleComponent]
    public sealed partial class CityBusActor : MonoBehaviour
    {
        private readonly HashSet<string> servedStopIds =
            new HashSet<string>(StringComparer.Ordinal);
        private struct ServiceHold
        {
            internal object Owner;
            internal CityBusPassengerDoor? Door;
            internal Vector2 Aisle;
            internal float Elapsed;
        }
        private readonly List<ServiceHold> serviceHolds = new List<ServiceHold>(CabinCapacity);
        private readonly List<CabinOccupant> occupants =
            new List<CabinOccupant>(CabinCapacity);

        // Eight individual seats and two places on the rear bench.
        public const int SeatCount = 10;
        public const int StandingPlaceStart = SeatCount;
        public const int StandingPlaceCount = 3;
        public const int CabinCapacity = SeatCount + StandingPlaceCount;

        // Seat 07 (index 6) is opposite the driver and belongs to the hero.
        public const int PlayerSeatIndex = 6;
        public const int MaximumNpcOccupants = CabinCapacity - 1;

        // Logical cabin slots use a stable preference order. Window and rear
        // seats fill first, then the three individual standing rail stations.
        private static readonly int[] OrderedNpcPlaces =
        {
            2, 4, 1, 3, 8, 0, 5, 9, 7,
            StandingPlaceStart, StandingPlaceStart + 1, StandingPlaceStart + 2
        };

        public static IReadOnlyList<int> NpcPlaceIndices { get; } = Array.AsReadOnly(OrderedNpcPlaces);
        public static IReadOnlyList<int> NpcSeatIndices { get; } =
            new System.Collections.ObjectModel.ReadOnlyCollection<int>(
                new ArraySegment<int>(OrderedNpcPlaces, 0, SeatCount - 1));

        public static int NpcSlotForPlace(int placeIndex) => Array.IndexOf(OrderedNpcPlaces, placeIndex);
        public static bool IsStandingPlace(int placeIndex) =>
            placeIndex >= StandingPlaceStart && placeIndex < CabinCapacity;

        public const float CruiseSpeed = 7.5f;
        public const float Acceleration = 1.8f;
        public const float ServiceDeceleration = 2.35f;
        public const float EmergencyDeceleration = 5.25f;
        public const float ObstacleStopPadding = 0.38f;
        public const float ObstacleLateralPadding = 0.20f;
        public const float DoorTransitionDuration = 0.70f;
        public const float DwellDuration = 10f;

        /// <summary>
        /// A service hold freezes the dwell timer, and the door timeline is
        /// sampled from that timer. A hold can only be acquired while the
        /// doors are already fully open, so one that is never released
        /// strands the bus at a stop with its doors **wide open** — not shut.
        /// Stating that precisely matters: an earlier version of this comment
        /// claimed the opposite and sent an investigation of genuinely shut
        /// doors chasing hold leaks for hours. Each transfer has its own
        /// clock, including the longer walk through the alternate door.
        /// An expired hold is broken and reported rather than left to strand the
        /// route for the rest of the session.
        /// </summary>
        public const float MaximumServiceHoldDuration = DwellDuration + 5f;

        /// <summary>
        /// A route bus is never legitimately motionless this long short of a
        /// stop, so past this it reports itself once instead of standing there
        /// silently.
        /// </summary>
        public const float ApproachStallReportSeconds = 2f;
        public const float MinimumDwellDuration = DwellDuration;
        public const float MaximumDwellDuration = DwellDuration;
        public const float EnteringTravelDistance = 5f;
        public const int EngineSampleRate = 22050;
        public const float EngineIdlePitch = 0.72f;
        public const float EngineMaximumPitch = 1.16f;
        public const float EngineIdleVolume = 0.32f;
        public const float EngineMaximumVolume = 0.52f;

        internal const float DistanceTolerance = 0.02f;
        private const float ObstacleProbeStep = 0.65f;
        private const int MaximumObstacleProbeLinkDepth = 8;
        private const uint RandomFallbackSeed = 0xA341316Cu;
        private CityBusPlan plan;
        private CityBusTimetable timetable;
        private CityRoadVehicleFeedback roadFeedback;
        private float obstacleBrakeRate;
        private readonly CityRoadObstacleProbe roadObstacleProbe = new CityRoadObstacleProbe();
        private CityRoadObstacleProbe.SamplePath sampleRoadAhead;
        internal bool IsHeldByObstacle => IsYielding && speed < .08f;
        internal bool RoadFeedbackAudible { get; set; } = true;
        private CityBusPresentation presentation;
        private BoxCollider bodyCollider;
        private Rigidbody rigidBody;
        private CityBusAudio audioPresentation;
        private Bounds localVisualBounds;
        private Bounds roadObstacleBounds;
        private CityBusDimensions dimensions;
        private int currentLinkIndex = -1;
        private int loopBoundaryLinkIndex = -1;
        private int currentStopIndex = -1;
        internal int LastServedStopIndex { get; private set; } = -1;
        private float distanceAlongLink;
        private float speed;
        private float distanceSinceSpawn;
        private float dwellElapsed;
        private float dwellDuration;
        private float pendingTravel;
        private uint randomState;
        private bool isPrepared;

        public bool IsInitialized { get; private set; }
        public bool IsSpawned => presentation != null;
        internal bool RunsWithoutModel { get; set; }
        internal bool HasRoutePhase => isPrepared && (RunsWithoutModel || IsSpawned);
        internal bool WaitingForRoadEntry { get; set; }
        internal bool OccupiesRoad => HasRoutePhase && !WaitingForRoadEntry;
        public bool IsYielding { get; private set; }
        private CityBusBlockerKind blockingRoadUser;
        internal bool IsHeldByVehicle => MotionState == CityBusMotionState.Yielding && speed < .02f &&
            blockingRoadUser is CityBusBlockerKind.BusBody or CityBusBlockerKind.AmbientCar or CityBusBlockerKind.CanneryTruck;
        internal bool IsHeldByAmbientCar => IsHeldByVehicle && blockingRoadUser == CityBusBlockerKind.AmbientCar;
        public bool IsBraking { get; private set; }
        public CityBusMotionState MotionState { get; private set; } =
            CityBusMotionState.Dormant;
        public CityBusPresentation Presentation => presentation;
        public BoxCollider BodyCollider => bodyCollider;
        public Rigidbody RigidBody => rigidBody;
        public CityBusAudio AudioPresentation => audioPresentation;
        public AudioSource EngineAudioSource =>
            audioPresentation != null
                ? audioPresentation.ExteriorEngineSource
                : null;
        public AudioSource InteriorEngineAudioSource =>
            audioPresentation != null
                ? audioPresentation.InteriorEngineSource
                : null;
        public Vector3 Position => transform.position;
        public Quaternion Rotation => transform.rotation;
        public Vector3 TravelDirection => transform.forward;
        public float Speed => speed;
        public int CurrentLinkIndex => currentLinkIndex;
        public float DistanceAlongLink => distanceAlongLink;
        public int CurrentStopIndex => currentStopIndex;
        public CityBusStopDescriptor CurrentStop =>
            plan != null &&
            currentStopIndex >= 0 &&
            currentStopIndex < plan.Stops.Count
                ? plan.Stops[currentStopIndex]
                : null;
        public float DwellElapsed => dwellElapsed;
        public float CurrentDwellDuration => dwellDuration;
        public int DwellCount { get; private set; }
        public int ServiceOrdinal => DwellCount;
        public event Action<int> ServiceStarted;
        internal float CirculationSpeedFactor { get; set; } = 1f;
        public bool DoorsFullyOpen =>
            MotionState == CityBusMotionState.Dwelling &&
            presentation != null &&
            presentation.DriverDoorSample.DoorPhase ==
                CityBusDoorPhase.Open &&
            presentation.DoorOpenness >= 0.9999f;
        public bool HasServiceHold => serviceHolds.Count > 0;
        public bool HasPassenger => occupants.Count > 0;
        public int OccupantCount => occupants.Count;
        public int NpcOccupantCount => CountOccupants(false);
        public bool HasPlayerPassenger => CountOccupants(true) > 0;

        public string SpawnAnchorId { get; private set; } = string.Empty;
        public Bounds LocalVisualBounds => localVisualBounds;
        public Bounds WorldBodyBounds => CreateWorldBounds(
            transform.position,
            transform.rotation,
            localVisualBounds);

        public void Initialize(
            Bounds fullVisualBounds,
            CityBusDimensions busDimensions, bool deferAudio = false)
        {
            if (IsInitialized)
            {
                throw new InvalidOperationException(
                    "The city bus actor is already initialized.");
            }

            ValidateBounds(fullVisualBounds, nameof(fullVisualBounds));
            ValidateDimensions(busDimensions);
            localVisualBounds = fullVisualBounds;
            sampleRoadAhead = SampleAhead;
            dimensions = busDimensions;
            bodyCollider = GetComponent<BoxCollider>();
            bodyCollider.enabled = false;
            bodyCollider.isTrigger = false;
            bodyCollider.center = new Vector3(
                0f,
                dimensions.Height * 0.5f,
                0f);
            bodyCollider.size = new Vector3(
                dimensions.Width,
                dimensions.Height,
                dimensions.Length);
            // Low roadside walls can clear the chassis while sitting below a mirror.
            roadObstacleBounds = new Bounds(bodyCollider.center, bodyCollider.size);

            rigidBody = GetComponent<Rigidbody>();
            rigidBody.isKinematic = true;
            rigidBody.useGravity = false;
            rigidBody.detectCollisions = false;
            rigidBody.interpolation = RigidbodyInterpolation.Interpolate;
            rigidBody.collisionDetectionMode =
                CollisionDetectionMode.ContinuousSpeculative;
            rigidBody.constraints = RigidbodyConstraints.FreezeRotationZ;
            if (!deferAudio) InitializeEngineAudio();
            IsInitialized = true;
        }

        public void PrepareSpawn(
            CityBusPlan busPlan,
            CityBusSpawnAnchor anchor,
            uint behaviorSeed)
        {
            if (!IsInitialized)
            {
                throw new InvalidOperationException(
                    "Initialize the city bus actor before spawning it.");
            }

            if (isPrepared || presentation != null)
            {
                throw new InvalidOperationException(
                    "The city bus actor already owns a spawn state.");
            }

            plan = busPlan ?? throw new ArgumentNullException(nameof(busPlan));
            if (anchor == null)
            {
                throw new ArgumentNullException(nameof(anchor));
            }

            if (anchor.LinkIndex < 0 ||
                anchor.LinkIndex >= plan.Links.Count)
            {
                throw new ArgumentOutOfRangeException(nameof(anchor));
            }

            if (plan.OrderedLinkIndices.Count == 0)
            {
                throw new InvalidOperationException(
                    "A city bus spawn requires one ordered route loop.");
            }

            plan.GetNextOrderedLinkIndex(anchor.LinkIndex);

            CityBusRouteLink link = plan.Links[anchor.LinkIndex];
            if (!IsFinite(anchor.DistanceAlongLink) ||
                anchor.DistanceAlongLink < -DistanceTolerance ||
                anchor.DistanceAlongLink > link.Length + DistanceTolerance)
            {
                throw new ArgumentOutOfRangeException(nameof(anchor));
            }

            timetable = CityBusTimetable.ForPlan(plan);
            currentLinkIndex = anchor.LinkIndex;
            loopBoundaryLinkIndex = plan.OrderedLinkIndices[0];
            distanceAlongLink = Mathf.Clamp(
                anchor.DistanceAlongLink,
                0f,
                link.Length);
            randomState = behaviorSeed != 0u
                ? behaviorSeed
                : RandomFallbackSeed;
            SpawnAnchorId = anchor.Id;
            speed = 0f;
            distanceSinceSpawn = 0f;
            dwellElapsed = 0f;
            dwellDuration = 0f;
            currentStopIndex = -1;
            LastServedStopIndex = -1;
            servedStopIds.Clear();
            DwellCount = 0;
            IsYielding = false;
            IsBraking = false;
            MotionState = CityBusMotionState.Entering;
            isPrepared = true;
            SetPose(anchor.Position, anchor.Forward);
        }

        public void BindPresentation(
            CityBusPresentation pooledPresentation)
        {
            if (!isPrepared || plan == null)
            {
                throw new InvalidOperationException(
                    "Prepare the city bus spawn before binding its model.");
            }

            if (presentation != null)
            {
                throw new InvalidOperationException(
                    "The city bus actor already owns a presentation.");
            }

            if (pooledPresentation == null ||
                !pooledPresentation.IsInitialized)
            {
                throw new ArgumentException(
                    "A bound city bus presentation must be initialized.",
                    nameof(pooledPresentation));
            }

            presentation = pooledPresentation;
            Transform visual = presentation.transform;
            visual.SetParent(transform, false);
            visual.localPosition = Vector3.zero;
            visual.localRotation = Quaternion.identity;
            visual.localScale = Vector3.one;
            presentation.ResetForPool();
            presentation.gameObject.SetActive(true);
            if (audioPresentation == null) InitializeEngineAudio();
            audioPresentation.BindPresentation(presentation);
            if (roadFeedback == null)
            {
                roadFeedback = gameObject.AddComponent<CityRoadVehicleFeedback>();
                roadFeedback.Initialize(true, 4f + FleetVehicleIndex % 3, Vector3.up + Vector3.forward * (dimensions.Length * .4f));
            }
            rigidBody.position = transform.position;
            rigidBody.rotation = transform.rotation;
            rigidBody.detectCollisions = true;
            bodyCollider.enabled = true;
            StartEngineAudio();
            if (currentStopIndex >= 0)
            {
                var sample = CityBusDriverDoorTimeline.SampleDwell(dwellElapsed, dwellDuration, DoorTransitionDuration);
                audioPresentation.RestoreDoorPhase(sample.DoorPhase);
                presentation.SetDriverDoorSample(sample);
            }
        }

        public CityBusPresentation ReleasePresentation(Transform poolRoot) =>
            ReleasePresentation(poolRoot, preserveRoute: false);

        internal CityBusPresentation ReleasePresentation(Transform poolRoot, bool preserveRoute)
        {
            if (HasPassenger)
            {
                throw new InvalidOperationException(
                    "Release every city bus passenger before pooling its " +
                    "presentation.");
            }

            bodyCollider.enabled = false;
            rigidBody.detectCollisions = false;
            StopEngineAudio();
            roadFeedback?.ResetPlayback();
            roadObstacleProbe.Reset();
            CityBusPresentation released = presentation;
            presentation = null;
            if (released != null)
            {
                released.ResetForPool();
                released.gameObject.SetActive(false);
                released.transform.SetParent(poolRoot, false);
                released.transform.localPosition = Vector3.zero;
                released.transform.localRotation = Quaternion.identity;
                released.transform.localScale = Vector3.one;
            }

            if (!preserveRoute) ResetSpawnState();
            return released;
        }

        /// <summary>
        /// Freezes the open dwell while a transfer is in flight. The hold is
        /// shared: a boarding walker must not silently disable the hero's own
        /// board prompt, so every owner holds independently and the doors
        /// resume only once the last one lets go.
        /// </summary>
        public bool TryAcquireServiceHold(object owner)
        {
            if (owner == null ||
                MotionState != CityBusMotionState.Dwelling ||
                !DoorsFullyOpen)
            {
                return false;
            }

            if (IndexOfHold(owner) < 0)
            {
                serviceHolds.Add(new ServiceHold { Owner = owner });
            }

            return true;
        }

        internal bool CanUsePassengerDoor(object owner, CityBusPassengerDoor door, int place = PlayerSeatIndex)
            => TryGetFreeAisle(owner, door, place, out _);

        internal bool TryAcquireDoorHold(object owner, CityBusPassengerDoor door, int place = PlayerSeatIndex)
        {
            if (!TryGetFreeAisle(owner, door, place, out var aisle)) return false;
            int index = IndexOfHold(owner);
            var hold = new ServiceHold { Owner = owner, Door = door, Aisle = aisle };
            if (index < 0) serviceHolds.Add(hold);
            else if (!serviceHolds[index].Door.HasValue) serviceHolds[index] = hold;
            return true;
        }

        private bool TryGetFreeAisle(object owner, CityBusPassengerDoor door, int place, out Vector2 aisle)
        {
            aisle = default;
            if (owner == null || !DoorsFullyOpen) return false;
            var registry = presentation.Registry;
            var target = CityBusRidePlan.PlaceAnchor(registry, place);
            var threshold = door == CityBusPassengerDoor.Front ? registry.FrontDoorEntryAnchor : registry.RearDoorEntryAnchor;
            if (!target || !threshold) return false;
            Vector3 forward = TravelDirection;
            float entry = Vector3.Dot(threshold.position - Position, forward);
            float end = Vector3.Dot(target.position - Position, forward);
            aisle = new Vector2(Mathf.Min(entry, end), Mathf.Max(entry, end));
            // The centre aisle admits one body across. Opposite doors can run
            // together when the two walks leave room between their endpoints.
            const float clearance = 2f * CityPedestrianPlanner.AgentRadius;
            foreach (var hold in serviceHolds)
            {
                if (!hold.Door.HasValue) continue;
                if (ReferenceEquals(hold.Owner, owner))
                {
                    if (hold.Door != door) return false;
                    continue;
                }
                if (hold.Door == door || (aisle.x < hold.Aisle.y + clearance &&
                                          aisle.y > hold.Aisle.x - clearance)) return false;
            }
            return true;
        }

        public bool ReleaseServiceHold(object owner)
        {
            int index = owner != null ? IndexOfHold(owner) : -1;
            if (index < 0)
            {
                return false;
            }

            serviceHolds.RemoveAt(index);
            return true;
        }

        /// <summary>
        /// Attaches the hero to his reserved seat `07`.
        /// </summary>
        public bool TryAttachPassenger(object owner)
        {
            bool attached = TryAttachOccupant(owner, true, out _);
            if (attached)
            {
                UpdateEngineAudio(0f);
            }

            return attached;
        }

        public bool TryAttachNpcPassenger(object owner, out int placeIndex)
        {
            return TryAttachOccupant(owner, false, out placeIndex);
        }

        public bool TryAttachNpcPassengerAtPlace(object owner, int placeIndex)
        {
            return placeIndex >= 0 && placeIndex < CabinCapacity && placeIndex != PlayerSeatIndex &&
                TryAttachOccupant(owner, false, out _, placeIndex);
        }

        public bool TryAttachNpcPassengerAtSeat(object owner, int seatIndex)
        {
            return seatIndex < SeatCount && TryAttachNpcPassengerAtPlace(owner, seatIndex);
        }

        public bool TransferNpcPlace(object currentOwner, object newOwner, int place)
        {
            if (currentOwner == null || newOwner == null) return false;
            int index = IndexOfOccupant(currentOwner);
            if (index < 0 || occupants[index].IsPlayer || occupants[index].PlaceIndex != place) return false;
            if (ReferenceEquals(currentOwner, newOwner)) return true;
            if (IndexOfOccupant(newOwner) >= 0) return false;
            occupants[index] = new CabinOccupant(newOwner, place, false);
            return true;
        }

        public bool ReleasePassenger(object owner)
        {
            int index = owner != null ? IndexOfOccupant(owner) : -1;
            if (index < 0)
            {
                return false;
            }

            bool wasPlayer = occupants[index].IsPlayer;
            occupants.RemoveAt(index);
            if (wasPlayer)
            {
                UpdateEngineAudio(0f);
            }

            return true;
        }

        public bool IsOccupant(object owner)
        {
            return owner != null && IndexOfOccupant(owner) >= 0;
        }

        public bool HoldsService(object owner)
        {
            return owner != null && IndexOfHold(owner) >= 0;
        }

        public bool TryGetOccupantPlaceIndex(object owner, out int placeIndex)
        {
            int index = owner != null ? IndexOfOccupant(owner) : -1;
            placeIndex = index >= 0 ? occupants[index].PlaceIndex : -1;
            return index >= 0;
        }

        public bool TryGetOccupantSeatIndex(object owner, out int seatIndex)
        {
            if (TryGetOccupantPlaceIndex(owner, out seatIndex) && seatIndex < SeatCount) return true;
            seatIndex = -1;
            return false;
        }

        public bool IsSeatOccupied(int seatIndex) =>
            seatIndex >= 0 && seatIndex < SeatCount && IsPlaceOccupied(seatIndex);

        public bool IsPlaceOccupied(int placeIndex)
        {
            for (int index = 0; index < occupants.Count; index++)
            {
                if (occupants[index].PlaceIndex == placeIndex) return true;
            }
            return false;
        }

        private bool TryAttachOccupant(object owner, bool isPlayer, out int placeIndex, int requestedPlace = -1)
        {
            placeIndex = -1;
            if (owner == null || !IsSpawned) return false;

            int existing = IndexOfOccupant(owner);
            if (existing >= 0)
            {
                CabinOccupant occupant = occupants[existing];
                if (occupant.IsPlayer != isPlayer ||
                    requestedPlace >= 0 && requestedPlace != occupant.PlaceIndex) return false;
                placeIndex = occupant.PlaceIndex;
                return true;
            }

            if (isPlayer || requestedPlace >= 0)
            {
                int requested = isPlayer ? PlayerSeatIndex : requestedPlace;
                if (IsPlaceOccupied(requested)) return false;
                placeIndex = requested;
            }
            else
            {
                foreach (int candidate in OrderedNpcPlaces)
                {
                    if (IsPlaceOccupied(candidate)) continue;
                    placeIndex = candidate;
                    break;
                }
                if (placeIndex < 0) return false;
            }

            occupants.Add(new CabinOccupant(owner, placeIndex, isPlayer));
            return true;
        }

        private int CountOccupants(bool player)
        {
            int count = 0;
            for (int index = 0; index < occupants.Count; index++)
            {
                if (occupants[index].IsPlayer == player)
                {
                    count++;
                }
            }

            return count;
        }

        private int IndexOfOccupant(object owner)
        {
            for (int index = 0; index < occupants.Count; index++)
            {
                if (ReferenceEquals(occupants[index].Owner, owner))
                {
                    return index;
                }
            }

            return -1;
        }

        private int IndexOfHold(object owner)
        {
            for (int index = 0; index < serviceHolds.Count; index++)
            {
                if (ReferenceEquals(serviceHolds[index].Owner, owner))
                {
                    return index;
                }
            }

            return -1;
        }

        private readonly struct CabinOccupant
        {
            public CabinOccupant(object owner, int placeIndex, bool isPlayer)
            {
                Owner = owner;
                PlaceIndex = placeIndex;
                IsPlayer = isPlayer;
            }

            public object Owner { get; }
            public int PlaceIndex { get; }
            public bool IsPlayer { get; }
        }

        public void Advance(
            float deltaTime,
            CityBusObstacleState obstacles,
            float nightFactor,
            float rainIntensity = 0f)
        {
            if (!HasRoutePhase) return;

            float safeDeltaTime = SanitizeDeltaTime(deltaTime);
            if (presentation && presentation.DriverPresentation)
                presentation.DriverPresentation.HeroCrossing = !HasPlayerPassenger &&
                    MotionState != CityBusMotionState.Dwelling &&
                    obstacles.Kind is CityBusBlockerKind.Player or CityBusBlockerKind.PlayerPrediction;
            presentation?.SetNightFactor(nightFactor);
            presentation?.AdvanceWipers(rainIntensity, safeDeltaTime);
            if (MotionState == CityBusMotionState.Dwelling)
            {
                roadFeedback?.ResetPlayback();
                AdvanceDwell(safeDeltaTime);
                return;
            }

            if (MotionState == CityBusMotionState.RouteEnded)
            {
                roadFeedback?.ResetPlayback();
                presentation?.SetHornReach(0f);
                IsYielding = false;
                IsBraking = true;
                speed = 0f;
                ApplyDriverDoorSample(default);
                presentation?.SetMotion(
                    0f,
                    0f,
                    0f,
                    0f,
                    true,
                    safeDeltaTime);
                if (IsSpawned) audioPresentation.SyncPhysicalAnchors();
                UpdateEngineAudio(safeDeltaTime);
                return;
            }

            AdvanceMotion(safeDeltaTime, obstacles);
        }

        public float GetRequiredStoppingDistance()
        {
            return speed <= 0f
                ? ObstacleStopPadding
                : (speed * speed) /
                  (2f * EmergencyDeceleration) +
                  ObstacleStopPadding;
        }

        internal float GetComfortableStoppingDistance() =>
            CityRoadBraking.LookAhead(speed, ServiceDeceleration) + ObstacleStopPadding;

        internal CityRoadObstacleProbe.SamplePath ContactPath => sampleRoadAhead;

        internal void AccumulateRoadObstacle(float lookAhead, ref CityBusObstacleState nearest)
        {
            if (!IsSpawned) return;
            var hit = roadObstacleProbe.Find(sampleRoadAhead, transform, roadObstacleBounds,
                Mathf.Min(lookAhead, nearest.ForwardClearance), out float clearance);
            if (hit != null && clearance < nearest.ForwardClearance)
                nearest = new CityBusObstacleState(true, clearance, CityBusBlockerKind.RoadObstacle, hit.bounds.center, collider: hit);
        }

        public bool TryGetPathObstacleClearance(
            Vector3 targetPosition,
            float targetRadius,
            float lookAheadDistance,
            out float clearance)
        {
            ProbeSamples samples = default;
            return TryGetPathObstacleClearance(targetPosition, targetRadius, lookAheadDistance,
                ref samples, out clearance);
        }

        // The reservation sweeps the same route for many body points. Within
        // this synchronous call, route, bus pose, probe limit and step are
        // identical. Keep no sample validity across calls, even in one frame.
        private readonly Vector3[] sweepPositions = new Vector3[96];

        internal bool TryGetSweepObstacleClearance(List<Vector3> points, float radius, float lookAhead,
            bool firstHitOnly, out float clearance, out Vector3 nearest)
        {
            var samples = new ProbeSamples(sweepPositions);
            float reach = lookAhead + LocalVisualBounds.size.magnitude + radius;
            Vector3 position = Position;
            clearance = float.PositiveInfinity;
            nearest = default;
            foreach (Vector3 point in points)
            {
                if ((point - position).sqrMagnitude > reach * reach) continue;
                samples.Cursor = 0;
                if (!TryGetPathObstacleClearance(point, radius, lookAhead, ref samples, out float candidate) ||
                    candidate >= clearance) continue;
                nearest = point;
                clearance = candidate;
                if (firstHitOnly || candidate == 0f) break;
            }
            return clearance < float.PositiveInfinity;
        }

        private struct ProbeSamples
        {
            private readonly Vector3[] points;
            private int count;
            internal int Cursor;

            internal ProbeSamples(Vector3[] storage)
            {
                points = storage;
                count = Cursor = 0;
            }

            internal Vector3 At(CityBusRouteLink link, float distance)
            {
                if (Cursor < count) return points[Cursor++];
                EvaluateLink(link, distance, out Vector3 point, out _);
                // Longer probes still sample the complete ordered route.
                if (points != null && count < points.Length)
                {
                    points[count++] = point;
                    Cursor++;
                }
                return point;
            }
        }

        private bool TryGetPathObstacleClearance(Vector3 targetPosition, float targetRadius,
            float lookAheadDistance, ref ProbeSamples samples, out float clearance)
        {
            clearance = float.PositiveInfinity;
            if (!HasRoutePhase ||
                currentLinkIndex < 0 ||
                currentLinkIndex >= plan.Links.Count ||
                !IsFinite(targetRadius) ||
                targetRadius < 0f)
            {
                return false;
            }

            float bodyCenterY = transform.position.y +
                                (dimensions.Height * 0.5f);
            if (Mathf.Abs(targetPosition.y - bodyCenterY) >
                (dimensions.Height * 0.5f) + targetRadius)
            {
                return false;
            }

            CityBusRouteLink link = plan.Links[currentLinkIndex];
            float halfWidth = dimensions.Width * 0.5f;
            float halfLength = dimensions.Length * 0.5f;
            float lateralLimit = halfWidth + targetRadius +
                                 ObstacleLateralPadding;
            float probeLimit = Mathf.Max(0f, lookAheadDistance) +
                               halfLength + targetRadius;
            // Every sampled point is at most probeLimit metres along the road
            // from here. Reject faraway vehicles and walkers before sampling.
            float reach = probeLimit + lateralLimit + DistanceTolerance;
            Vector3 planarOffset = targetPosition - Position;
            if (planarOffset.x * planarOffset.x + planarOffset.z * planarOffset.z > reach * reach)
                return false;
            bool found = false;
            float remainingOnCurrent = Mathf.Max(
                0f,
                link.Length - distanceAlongLink);
            float currentProbeLength = Mathf.Min(
                remainingOnCurrent,
                probeLimit);
            ProbeLinkForObstacle(
                link,
                distanceAlongLink,
                distanceAlongLink + currentProbeLength,
                0f,
                targetPosition,
                targetRadius,
                lateralLimit,
                halfLength,
                ref samples,
                ref found,
                ref clearance);

            float remainingProbe = probeLimit - currentProbeLength;
            if (remainingProbe > DistanceTolerance &&
                remainingOnCurrent <= currentProbeLength +
                    DistanceTolerance)
            {
                ProbeOrderedLinksForObstacle(
                    currentLinkIndex,
                    currentProbeLength,
                    remainingProbe,
                    targetPosition,
                    targetRadius,
                    lateralLimit,
                    halfLength,
                    0,
                    ref samples,
                    ref found,
                    ref clearance);
            }

            return found && clearance <= lookAheadDistance;
        }

        private void ProbeOrderedLinksForObstacle(
            int precedingLinkIndex,
            float cumulativeDistance,
            float remainingProbe,
            Vector3 targetPosition,
            float targetRadius,
            float lateralLimit,
            float halfLength,
            int depth,
            ref ProbeSamples samples,
            ref bool found,
            ref float clearance)
        {
            if (depth >= MaximumObstacleProbeLinkDepth ||
                remainingProbe <= DistanceTolerance ||
                precedingLinkIndex < 0 ||
                precedingLinkIndex >= plan.Links.Count)
            {
                return;
            }

            int linkIndex =
                plan.GetNextOrderedLinkIndex(precedingLinkIndex);
            CityBusRouteLink link = plan.Links[linkIndex];
            float linkProbeLength = Mathf.Min(
                link.Length,
                remainingProbe);
            ProbeLinkForObstacle(
                link,
                0f,
                linkProbeLength,
                cumulativeDistance,
                targetPosition,
                targetRadius,
                lateralLimit,
                halfLength,
                ref samples,
                ref found,
                ref clearance);
            if (link.Length > DistanceTolerance &&
                remainingProbe > link.Length + DistanceTolerance)
            {
                ProbeOrderedLinksForObstacle(
                    linkIndex,
                    cumulativeDistance + link.Length,
                    remainingProbe - link.Length,
                    targetPosition,
                    targetRadius,
                    lateralLimit,
                    halfLength,
                    depth + 1,
                    ref samples,
                    ref found,
                    ref clearance);
            }
        }

        private static void ProbeLinkForObstacle(
            CityBusRouteLink link,
            float startDistance,
            float endDistance,
            float cumulativeDistance,
            Vector3 targetPosition,
            float targetRadius,
            float lateralLimit,
            float halfLength,
            ref ProbeSamples samples,
            ref bool found,
            ref float clearance)
        {
            float clampedStart = Mathf.Clamp(
                startDistance,
                0f,
                link.Length);
            float clampedEnd = Mathf.Clamp(
                endDistance,
                clampedStart,
                link.Length);
            float probeDistance = clampedStart;
            while (true)
            {
                Vector3 point = samples.At(link, probeDistance);
                Vector3 offset = targetPosition - point;
                offset.y = 0f;
                if (offset.sqrMagnitude <=
                    lateralLimit * lateralLimit)
                {
                    float pathDistance = cumulativeDistance +
                        (probeDistance - clampedStart);
                    float candidate = Mathf.Max(
                        0f,
                        pathDistance - halfLength - targetRadius);
                    clearance = Mathf.Min(clearance, candidate);
                    found = true;
                }

                if (probeDistance >= clampedEnd - DistanceTolerance)
                {
                    break;
                }

                probeDistance = Mathf.Min(
                    clampedEnd,
                    probeDistance + ObstacleProbeStep);
            }
        }

        public float GetClosestPlanarBodyDistance(Vector3 worldPosition)
        {
            return GetClosestPlanarBodyDistance(
                worldPosition,
                transform.position,
                transform.rotation,
                localVisualBounds);
        }

        public static float GetClosestPlanarBodyDistance(
            Vector3 worldPosition,
            Vector3 bodyPosition,
            Quaternion bodyRotation,
            Bounds localBounds)
        {
            Vector3 local = Quaternion.Inverse(bodyRotation) *
                (worldPosition - bodyPosition);
            Vector3 minimum = localBounds.min;
            Vector3 maximum = localBounds.max;
            float nearestX = Mathf.Clamp(local.x, minimum.x, maximum.x);
            float nearestZ = Mathf.Clamp(local.z, minimum.z, maximum.z);
            float deltaX = local.x - nearestX;
            float deltaZ = local.z - nearestZ;
            return Mathf.Sqrt((deltaX * deltaX) + (deltaZ * deltaZ));
        }

        private void AdvanceMotion(
            float deltaTime,
            CityBusObstacleState obstacles)
        {
            if (deltaTime <= 0f)
            {
                presentation?.SetMotion(
                    0f,
                    speed,
                    0f,
                    ResolveSteeringAngle(),
                    false,
                    0f);
                return;
            }

            float speedLimit = timetable.SpeedLimitAt(
                currentLinkIndex, distanceAlongLink, CirculationSpeedFactor);
            bool approachingStop = TryGetNextStop(
                out int stopIndex,
                out float stopDistance);
            float distanceToStop = approachingStop
                ? Mathf.Max(0f, stopDistance - distanceAlongLink)
                : float.PositiveInfinity;
            if (approachingStop &&
                distanceToStop <= DistanceTolerance &&
                speed <= DistanceTolerance)
            {
                BeginDwell(stopIndex);
                presentation?.SetMotion(
                    0f,
                    0f,
                    0f,
                    0f,
                    true,
                    deltaTime);
                return;
            }

            if (approachingStop)
            {
                speedLimit = Mathf.Min(
                    speedLimit,
                    Mathf.Sqrt(
                        2f * ServiceDeceleration * distanceToStop));
            }

            blockingRoadUser = obstacles.Kind;
            float safeTravel = obstacles.MustStop
                ? Mathf.Max(0f, obstacles.ForwardClearance - ObstacleStopPadding)
                : float.PositiveInfinity;
            float obstacleLimit = CityRoadBraking.SpeedLimit(safeTravel, speed, ServiceDeceleration);
            IsYielding = obstacles.MustStop && safeTravel <= GetComfortableStoppingDistance() + .25f;
            bool obstacleBraking = obstacles.MustStop && obstacleLimit <= speedLimit && obstacleLimit < speed;
            float previousSpeed = speed;
            if (obstacleBraking)
                speed = CityRoadBraking.Apply(speed, obstacleLimit, safeTravel, ServiceDeceleration,
                    EmergencyDeceleration, deltaTime, ref obstacleBrakeRate);
            else
            {
                obstacleBrakeRate = 0f;
                float target = Mathf.Min(speedLimit, obstacleLimit);
                speed = Mathf.MoveTowards(speed, target, (target < speed ? ServiceDeceleration : Acceleration) * deltaTime);
            }

            IsBraking = speed < previousSpeed - 0.0001f || IsYielding;
            float travel = (previousSpeed + speed) * .5f * deltaTime;
            if (pendingTravel + travel > safeTravel)
            {
                pendingTravel = Mathf.Min(safeTravel, pendingTravel);
                travel = Mathf.Max(0f, safeTravel - pendingTravel);
                speed = 0f;
                IsBraking = IsYielding = true;
                obstacleBraking = previousSpeed > 0f;
            }

            float travelled = MoveAlongRoute(
                travel,
                approachingStop ? stopIndex : -1,
                approachingStop ? stopDistance : float.PositiveInfinity);
            distanceSinceSpawn += travelled;
            if (IsSpawned) roadObstacleProbe.Travel(travelled);
            if (MotionState != CityBusMotionState.Dwelling &&
                MotionState != CityBusMotionState.RouteEnded)
            {
                MotionState = IsYielding
                    ? CityBusMotionState.Yielding
                    : approachingStop
                        ? CityBusMotionState.ApproachingStop
                        : distanceSinceSpawn < EnteringTravelDistance
                            ? CityBusMotionState.Entering
                            : CityBusMotionState.Cruising;
            }

            // After the state refresh, so the stall diagnostic reads the
            // frame's actual motion state instead of last frame's.
            ReportApproachStall(
                travelled,
                travel,
                deltaTime,
                approachingStop,
                stopIndex,
                stopDistance,
                obstacles);

            if (MotionState == CityBusMotionState.RouteEnded)
            {
                ApplyDriverDoorSample(default);
            }
            else if (MotionState != CityBusMotionState.Dwelling)
            {
                CityBusDriverDoorSample driverDoor = approachingStop
                    ? CityBusDriverDoorTimeline.SampleApproach(
                        Mathf.Max(0f, distanceToStop - travelled),
                        speed)
                    : default;
                ApplyDriverDoorSample(driverDoor);
            }
            if (IsSpawned && roadFeedback != null)
            {
                bool hornAllowed = MotionState == CityBusMotionState.Yielding &&
                    (obstacleBraking || speed < .08f) && obstacles.AllowsHorn &&
                    presentation.DriverDoorSample.RightHandButtonBlend < .01f;
                roadFeedback.Advance(deltaTime, previousSpeed, (previousSpeed - speed) / deltaTime,
                    obstacleBraking, hornAllowed, RoadFeedbackAudible);
                presentation.SetHornReach(roadFeedback.HornReach);
            }
            presentation?.SetMotion(
                travelled,
                speed,
                (speed - previousSpeed) / deltaTime,
                ResolveSteeringAngle(),
                IsBraking,
                deltaTime);
            if (IsSpawned) audioPresentation.SyncPhysicalAnchors();
            UpdateEngineAudio(deltaTime);
        }

        // Consume even sub-centimetre travel this frame. Only the link guard
        // can defer travel, and a service stop always cancels the remainder.
        private float MoveAlongRoute(
            float travel,
            int nextStopIndex,
            float nextStopDistance)
        {
            pendingTravel = Mathf.Max(0f, pendingTravel + Mathf.Max(0f, travel));
            float totalTravelled = 0f;
            int guard = 0;
            while (pendingTravel > 0f && guard++ < 8)
            {
                CityBusRouteLink link = CurrentLink;
                float targetDistance = nextStopIndex >= 0
                    ? Mathf.Min(nextStopDistance, link.Length)
                    : link.Length;
                float remainingOnLink = Mathf.Max(
                    0f,
                    targetDistance - distanceAlongLink);
                float step = Mathf.Min(pendingTravel, remainingOnLink);
                distanceAlongLink = step >= remainingOnLink ? targetDistance : distanceAlongLink + step;
                pendingTravel -= step;
                totalTravelled += step;
                EvaluateLink(
                    link,
                    distanceAlongLink,
                    out Vector3 position,
                    out Vector3 forward);
                SetPose(position, forward);

                if (nextStopIndex >= 0 &&
                    distanceAlongLink >=
                    nextStopDistance - DistanceTolerance)
                {
                    // Arrived: nothing carried over may leak into the dwell or
                    // into the first frame of the next link.
                    pendingTravel = 0f;
                    BeginDwell(nextStopIndex);
                    return totalTravelled;
                }

                if (distanceAlongLink < link.Length)
                {
                    break;
                }

                if (!SelectNextLink())
                {
                    pendingTravel = 0f;
                    MotionState = CityBusMotionState.RouteEnded;
                    speed = 0f;
                    return totalTravelled;
                }

                TryGetNextStop(out nextStopIndex, out nextStopDistance);
            }

            return totalTravelled;
        }

        private void BeginDwell(int stopIndex)
        {
            roadFeedback?.ResetPlayback();
            presentation?.SetHornReach(0f);
            obstacleBrakeRate = 0f;
            CityBusStopDescriptor stop = plan.Stops[stopIndex];
            currentStopIndex = stopIndex;
            LastServedStopIndex = stopIndex;
            servedStopIds.Add(GetStopServiceKey(stop));
            DwellCount++;
            dwellElapsed = 0f;
            dwellDuration = Mathf.Lerp(
                MinimumDwellDuration,
                MaximumDwellDuration,
                NextRandom01());
            speed = 0f;
            IsYielding = false;
            IsBraking = true;
            MotionState = CityBusMotionState.Dwelling;
            ApplyDriverDoorSample(
                CityBusDriverDoorTimeline.SampleDwell(
                    0f,
                    dwellDuration,
                    DoorTransitionDuration));
            EndStall("arrived_at_stop");
            ServiceStarted?.Invoke(stopIndex);
        }

        internal void ApplyDetachedPhase(CityBusTimetable.Sample sample, int ordinal, string reason = "detached_timetable")
        {
            EndStall(reason);
            currentLinkIndex = sample.Link;
            distanceAlongLink = sample.Along;
            currentStopIndex = sample.Stop;
            LastServedStopIndex = sample.LastStop;
            DwellCount = ordinal;
            dwellElapsed = sample.Dwell;
            dwellDuration = currentStopIndex >= 0 ? DwellDuration : 0f;
            speed = sample.Speed;
            pendingTravel = 0f;
            distanceSinceSpawn = EnteringTravelDistance;
            IsYielding = false;
            IsBraking = currentStopIndex >= 0;
            MotionState = currentStopIndex >= 0 ? CityBusMotionState.Dwelling : CityBusMotionState.Cruising;
            servedStopIds.Clear();
            if (sample.LastStop >= 0)
                servedStopIds.Add(GetStopServiceKey(plan.Stops[sample.LastStop]));
            EvaluateLink(CurrentLink, distanceAlongLink, out var position, out var forward);
            SetPose(position, forward);
        }

        internal void NotifyDetachedService(int stopIndex) => ServiceStarted?.Invoke(stopIndex);

        private void AdvanceDwell(float deltaTime)
        {
            if (!HasServiceHold)
            {
                dwellElapsed = Mathf.Min(
                    dwellDuration,
                    dwellElapsed + deltaTime);
            }
            else
            {
                // Overlapping passengers can keep this stop busy longer than
                // any single crossing. Expire only the owner that stopped responding.
                int expired = 0;
                for (int i = serviceHolds.Count - 1; i >= 0; i--)
                {
                    var hold = serviceHolds[i];
                    hold.Elapsed += deltaTime;
                    if (hold.Elapsed < MaximumServiceHoldDuration) serviceHolds[i] = hold;
                    else { serviceHolds.RemoveAt(i); expired++; }
                }
                if (expired > 0)
                    GameLog.Warning("bus", "service_hold_expired", GameLog.Field("stop_index", currentStopIndex),
                        GameLog.Field("owners", expired), GameLog.Field("occupants", occupants.Count));
            }

            ApplyDriverDoorSample(
                CityBusDriverDoorTimeline.SampleDwell(
                    dwellElapsed,
                    dwellDuration,
                    DoorTransitionDuration));
            presentation?.SetMotion(
                0f,
                0f,
                0f,
                0f,
                true,
                deltaTime);
            if (IsSpawned) audioPresentation.SyncPhysicalAnchors();
            UpdateEngineAudio(deltaTime);
            if (dwellElapsed < dwellDuration)
            {
                return;
            }

            currentStopIndex = -1;
            dwellElapsed = 0f;
            dwellDuration = 0f;
            IsBraking = false;
            ApplyDriverDoorSample(default);
            MotionState = distanceSinceSpawn < EnteringTravelDistance
                ? CityBusMotionState.Entering
                : CityBusMotionState.Cruising;
        }

        private bool TryGetNextStop(
            out int selectedStopIndex,
            out float selectedDistance)
        {
            selectedStopIndex = -1;
            selectedDistance = float.PositiveInfinity;
            IReadOnlyList<int> stopIndices =
                plan.GetStopIndices(currentLinkIndex);
            for (int index = 0; index < stopIndices.Count; index++)
            {
                int stopIndex = stopIndices[index];
                CityBusStopDescriptor stop = plan.Stops[stopIndex];
                if (stop.DistanceAlongLink <
                        distanceAlongLink - DistanceTolerance ||
                    servedStopIds.Contains(GetStopServiceKey(stop)) ||
                    stop.DistanceAlongLink >= selectedDistance)
                {
                    continue;
                }

                selectedStopIndex = stopIndex;
                selectedDistance = stop.DistanceAlongLink;
            }

            return selectedStopIndex >= 0;
        }

        private bool SelectNextLink()
        {
            if (currentLinkIndex < 0 ||
                currentLinkIndex >= plan.Links.Count)
            {
                currentLinkIndex = -1;
                return false;
            }

            CityBusRouteLink current = plan.Links[currentLinkIndex];
            int selected =
                plan.GetNextOrderedLinkIndex(currentLinkIndex);
            if (selected < 0 || selected >= plan.Links.Count)
            {
                currentLinkIndex = -1;
                throw new InvalidOperationException(
                    "A fixed city bus loop references an unknown " +
                    "successor link.");
            }

            if (plan.Links[selected].FromNodeIndex !=
                current.ToNodeIndex)
            {
                currentLinkIndex = -1;
                throw new InvalidOperationException(
                    "The ordered city bus loop contains a disconnected " +
                    "successor.");
            }

            if (selected == loopBoundaryLinkIndex)
            {
                servedStopIds.Clear();
                LastServedStopIndex = -1;
            }

            currentLinkIndex = selected;
            distanceAlongLink = 0f;
            return true;
        }

        private float ResolveSteeringAngle()
        {
            if (currentLinkIndex < 0 || currentLinkIndex >= plan.Links.Count)
            {
                return 0f;
            }

            float lookAhead = Mathf.Max(
                0.75f,
                dimensions.Wheelbase * 0.35f);
            SampleAhead(lookAhead, out _, out Vector3 futureForward);
            return Vector3.SignedAngle(
                transform.forward,
                futureForward,
                Vector3.up);
        }

        internal const float TrafficProbeStep = .5f;
        private readonly List<CityTrafficHull> trafficPath = new List<CityTrafficHull>(64);

        // Reused by every vehicle and pedestrian query until this bus moves.
        internal CityTrafficHull TrafficHullAt(int step)
        {
            while (trafficPath.Count <= step)
            {
                SampleAhead(trafficPath.Count * TrafficProbeStep, out var point, out var heading);
                trafficPath.Add(new CityTrafficHull(point, Quaternion.LookRotation(heading), LocalVisualBounds));
            }
            return trafficPath[step];
        }

        internal bool TryGetBodyClearance(CityTrafficHull other, float lookAhead, out float clearance)
        {
            int steps = Mathf.CeilToInt(lookAhead / TrafficProbeStep);
            for (int i = 0; i <= steps; i++)
                if (TrafficHullAt(i).Overlaps(other))
                {
                    clearance = Mathf.Max(0f, (i - 1) * TrafficProbeStep);
                    return true;
                }
            clearance = float.PositiveInfinity;
            return false;
        }

        // Used only when two lines approach the same intersection. Follow the
        // actual bent road, including its elevation, instead of projecting a ray.
        internal void SampleAhead(float metres, out Vector3 position, out Vector3 forward)
        {
            int index = currentLinkIndex;
            float distance = distanceAlongLink + metres;
            for (int i = 0; i < plan.OrderedLinkIndices.Count && distance > plan.Links[index].Length; i++)
            {
                distance -= plan.Links[index].Length;
                index = plan.GetNextOrderedLinkIndex(index);
            }
            EvaluateLink(plan.Links[index], distance, out position, out forward);
        }

        private CityBusRouteLink CurrentLink => plan.Links[currentLinkIndex];

        private void SetPose(Vector3 position, Vector3 forward)
        {
            Quaternion rotation = forward.sqrMagnitude > 0.0001f
                ? Quaternion.LookRotation(forward.normalized, Vector3.up)
                : transform.rotation;
            trafficPath.Clear();
            transform.SetPositionAndRotation(position, rotation);
            if (IsSpawned)
            {
                rigidBody.position = position;
                rigidBody.rotation = rotation;
            }
        }

        internal static void EvaluateLink(
            CityBusRouteLink link,
            float distance,
            out Vector3 position,
            out Vector3 forward)
        {
            IReadOnlyList<CityBusPathSample> samples = link.MotionSamples;
            if (samples.Count == 0)
            {
                position = Vector3.zero;
                forward = Vector3.forward;
                return;
            }

            float clamped = Mathf.Clamp(distance, 0f, link.Length);

            // Use the true interval for every pose and obstacle query. Adding
            // the stop tolerance here clamps the first 2 cm of every segment
            // to its start and then skips them on the next frame.
            int low = 1;
            int high = samples.Count - 1;
            while (low < high)
            {
                int middle = (low + high) >> 1;
                if (clamped > samples[middle].Distance)
                {
                    low = middle + 1;
                }
                else
                {
                    high = middle;
                }
            }

            if (samples.Count > 1)
            {
                int index = low;
                CityBusPathSample second = samples[index];
                CityBusPathSample first = samples[index - 1];
                float span = second.Distance - first.Distance;
                float t = span > 0f
                    ? Mathf.Clamp01((clamped - first.Distance) / span)
                    : 0f;
                position = Vector3.Lerp(
                    first.Position,
                    second.Position,
                    t);
                forward = Vector3.Lerp(
                    first.Forward,
                    second.Forward,
                    t);
                if (forward.sqrMagnitude <= 0.0001f)
                {
                    forward = second.Forward;
                }

                forward = forward.sqrMagnitude > 0.0001f
                    ? forward.normalized
                    : Vector3.forward;
                return;
            }

            CityBusPathSample last = samples[samples.Count - 1];
            position = last.Position;
            forward = last.Forward;
            forward = forward.sqrMagnitude > 0.0001f
                ? forward.normalized
                : Vector3.forward;
        }

        private void ResetSpawnState()
        {
            EndStall("route_reset");
            plan = null;
            timetable = null;
            roadObstacleProbe.Reset();
            obstacleBrakeRate = 0f;
            currentLinkIndex = -1;
            loopBoundaryLinkIndex = -1;
            currentStopIndex = -1;
            LastServedStopIndex = -1;
            distanceAlongLink = 0f;
            speed = 0f;
            distanceSinceSpawn = 0f;
            dwellElapsed = 0f;
            dwellDuration = 0f;
            pendingTravel = 0f;
            randomState = 0u;
            isPrepared = false;
            WaitingForRoadEntry = false;
            serviceHolds.Clear();
            occupants.Clear();
            servedStopIds.Clear();
            DwellCount = 0;
            SpawnAnchorId = string.Empty;
            IsYielding = false;
            IsBraking = false;
            MotionState = CityBusMotionState.Dormant;
        }

        private void InitializeEngineAudio()
        {
            audioPresentation = GetComponent<CityBusAudio>();
            if (audioPresentation == null)
            {
                audioPresentation = gameObject.AddComponent<CityBusAudio>();
            }

            audioPresentation.Initialize(dimensions);
        }

        private void StartEngineAudio()
        {
            if (audioPresentation == null)
            {
                return;
            }

            audioPresentation.BeginPlayback(
                Mathf.Clamp01(speed / CruiseSpeed),
                HasPlayerPassenger);
        }

        private void UpdateEngineAudio(float deltaTime)
        {
            if (audioPresentation == null || !IsSpawned)
            {
                return;
            }

            audioPresentation.UpdateEngine(
                Mathf.Clamp01(speed / CruiseSpeed),
                HasPlayerPassenger,
                deltaTime);
        }

        private void StopEngineAudio()
        {
            if (audioPresentation == null)
            {
                return;
            }

            audioPresentation.Stop();
        }

        private void ApplyDriverDoorSample(
            CityBusDriverDoorSample sample)
        {
            if (!IsSpawned) return;
            presentation.SetDriverDoorSample(sample);
            audioPresentation?.ApplyDoorSample(
                sample,
                HasPlayerPassenger);
        }

        private uint NextRandomUInt()
        {
            randomState ^= randomState << 13;
            randomState ^= randomState >> 17;
            randomState ^= randomState << 5;
            if (randomState == 0u)
            {
                randomState = RandomFallbackSeed;
            }

            return randomState;
        }

        private static string GetStopServiceKey(
            CityBusStopDescriptor stop)
        {
            return !string.IsNullOrEmpty(stop.SourceDecorationId)
                ? stop.SourceDecorationId
                : stop.Id;
        }

        private float NextRandom01()
        {
            return CityPedestrianStableHash.ToUnitFloat(NextRandomUInt());
        }

        private static Bounds CreateWorldBounds(
            Vector3 position,
            Quaternion rotation,
            Bounds localBounds)
        {
            Vector3 extents = localBounds.extents;
            Vector3 worldExtents =
                Absolute(rotation * Vector3.right) * extents.x +
                Absolute(rotation * Vector3.up) * extents.y +
                Absolute(rotation * Vector3.forward) * extents.z;
            return new Bounds(
                position + (rotation * localBounds.center),
                worldExtents * 2f);
        }

        private static Vector3 Absolute(Vector3 value)
        {
            return new Vector3(
                Mathf.Abs(value.x),
                Mathf.Abs(value.y),
                Mathf.Abs(value.z));
        }

        private static void ValidateBounds(Bounds bounds, string name)
        {
            Vector3 size = bounds.size;
            if (!IsFinite(size.x) ||
                !IsFinite(size.y) ||
                !IsFinite(size.z) ||
                size.x <= 0f || size.y <= 0f || size.z <= 0f)
            {
                throw new ArgumentOutOfRangeException(name);
            }
        }

        private static void ValidateDimensions(CityBusDimensions value)
        {
            if (!IsFinite(value.Length) || value.Length <= 0f ||
                !IsFinite(value.Width) || value.Width <= 0f ||
                !IsFinite(value.Height) || value.Height <= 0f ||
                !IsFinite(value.Wheelbase) || value.Wheelbase <= 0f ||
                !IsFinite(value.WheelRadius) || value.WheelRadius <= 0f)
            {
                throw new ArgumentOutOfRangeException(nameof(value));
            }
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
