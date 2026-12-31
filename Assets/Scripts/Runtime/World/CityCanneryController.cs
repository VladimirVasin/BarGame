using System;
using System.Collections.Generic;
using UnityEngine;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace BarPromenade
{
    /// <summary>One truck and one finite production batch in the ordinary City scene.</summary>
    [DefaultExecutionOrder(100)]
    public sealed partial class CityCanneryController : MonoBehaviour
    {
#if BP_GRAPHICS_BENCH
        private static readonly Unity.Profiling.ProfilerMarker TrafficMarker = new("City.CanneryTraffic");
        private static readonly Unity.Profiling.ProfilerMarker SensorMarker = new("City.CannerySensor");
        private static readonly Unity.Profiling.ProfilerMarker ScheduleMarker = new("City.CannerySchedule");
        private static readonly Unity.Profiling.ProfilerMarker PortMarker = new("City.CanneryPort");
        private static readonly Unity.Profiling.ProfilerMarker TruckMarker = new("City.CanneryTruck");
        private static readonly Unity.Profiling.ProfilerMarker CargoMarker = new("City.CanneryCargo");
        private static readonly Unity.Profiling.ProfilerMarker CrewMarker = new("City.CanneryCrew");
        private static readonly Unity.Profiling.ProfilerMarker WakeMarker = new("City.CanneryWake");
        private static readonly Unity.Profiling.ProfilerMarker FactoryPoseMarker = new("City.CanneryFactoryPose");
        private static readonly Unity.Profiling.ProfilerMarker DriverPoseMarker = new("City.CanneryDriverPose");
        private static readonly Unity.Profiling.ProfilerMarker SeatFitMarker = new("City.CannerySeatFit");
        private static readonly Unity.Profiling.ProfilerMarker BenchFitMarker = new("City.CanneryBenchFit");
        private static readonly Unity.Profiling.ProfilerMarker HairMarker = new("City.CanneryHair");
#endif
        private CityPortController port;
        private Transform hero;
        private Transform factory, equipment, lift, leftDoor, rightDoor, seamer, retortDoor;
        private readonly Transform[] wheels = new Transform[4];
        private readonly Transform[] fish = new Transform[CityFishSupplyCycle.HandlingUnits];
        private readonly Transform[] cases = new Transform[CityFishSupplyCycle.HandlingUnits];
        private readonly Vector3[] cargoSlots = new Vector3[CityFishSupplyCycle.HandlingUnits];
        private readonly Quaternion[] wheelRest = new Quaternion[4];
        private readonly Dictionary<string, Transform> anchors = new Dictionary<string, Transform>();
        private Quaternion liftRest, leftDoorRest, rightDoorRest;
        private Quaternion retortDoorRest;
        private Vector3 liftDock, leftDoorDock, rightDoorDock, seamerDock, retortDoorDock;
        private Transform tray, basket, trolley, preparationFish, forks, retortRam;
        private Vector3 forksDock, ramDock;
        private const int MaximumObstacleScratchSize = 256;
        private Collider[] obstacles = new Collider[64];
        private float movementRate = 1f;
        private float waveTime;
        private bool previousPortAutoAdvance, previousPortSupplyDriven, portSupplyBound;
        public bool AutoAdvance { get; set; } = true;
        public bool IsBlocked { get; private set; }
        public string LastObstacleName { get; private set; }
        public bool IsInitialized { get; private set; }
        public CityCanneryPlan Plan { get; private set; }
        public CityCanneryTruckRoute Route { get; private set; }
        public CityFishSupplyCycle Cycle { get; private set; }
        public CityCanneryTraffic Traffic { get; private set; }
        public CityFishSupplySnapshot Snapshot { get; private set; }
        public CityCanneryProductionSnapshot Production => Snapshot.Production;
        public Transform Truck { get; private set; }
        public Transform Factory => factory;
        public Transform Equipment => equipment;
        public Transform TailLift => lift;
        public double WorkingSeconds { get; private set; }
        public int WorkerCount => workers == null ? 0 : workers.Length;
        public bool WorkerHandsMatch { get; private set; }

        public static CityCanneryController Build(Transform parent, CityLayout layout,
            CityPortController port, Transform hero)
        {
            CityCanneryController result = null;
            RuntimeComposition.RunSynchronously(
                BuildSteps(parent, layout, port, hero, value => result = value).GetEnumerator());
            return result;
        }

        internal static IEnumerable<CompositionStep> BuildSteps(Transform parent, CityLayout layout,
            CityPortController port, Transform hero, Action<CityCanneryController> completed, CityWorldResult world = null)
        {
            CityCanneryPlan plan = CityCanneryPlan.Create(layout);
            if (plan == null || port == null || port.Plan.Access == null)
            {
                completed(null);
                yield break;
            }

            var timer = Stopwatch.StartNew();
            var route = CityLayoutCache.GetOrCreateCanneryRoute(layout, plan, port.Plan.Access);
            ReportCanneryPhase("equipment_route", timer);
            yield return new CompositionStep("district_population_route", .86f);

            // Keep clips and parked workers on their lifetime owner. The last
            // step alone binds live voices, collision and the port clock.
            var host = new GameObject("Working Fish Cannery");
            host.transform.SetParent(parent, false);
            var result = host.AddComponent<CityCanneryController>();
            try
            {
                timer.Restart();
                foreach (var step in result.CreateSoundClips(layout.Seed))
                {
                    timer.Stop();
                    yield return step;
                    timer.Start();
                }
                ReportCanneryPhase("sound_clips", timer);
                yield return new CompositionStep("district_population_audio", .87f);
                foreach (var step in result.PrepareWorkers()) yield return step;

                // The same builder also runs to completion during a synchronous
                // scene load. Never race an outstanding request with Instantiate.
                CityCanneryAssetProvider.LoadTemplate("Equipment");
                yield return new CompositionStep("district_population_equipment_load", .876f);
                result.Route = route;
                result.PrepareEquipment(layout, plan, port, hero);
                yield return new CompositionStep("district_population_equipment", .877f);
                result.Initialize(layout, world);
                completed(result);
            }
            finally
            {
                if (host != null && !result.IsInitialized)
                {
                    if (Application.isPlaying) Destroy(host); else DestroyImmediate(host);
                }
            }
        }

        private void PrepareEquipment(CityLayout layout, CityCanneryPlan plan, CityPortController source, Transform player)
        {
            Stopwatch phaseTimer = Stopwatch.StartNew();
            Plan = plan; port = source; hero = player; deliveryLayout = layout;
            // The site builder owns the passive shell, including the Home vista.
            // This owner adds only the working parts and the shared delivery vehicle.
            factory = new GameObject("Cannery Process").transform;
            factory.SetParent(transform, false);
            factory.gameObject.SetActive(false);
            factory.SetPositionAndRotation(plan.Origin, plan.Rotation);
            equipment = CityCanneryAssetProvider.Create("Equipment", factory).transform;
            ReportCanneryPhase("equipment_model", phaseTimer);
            foreach (Transform part in equipment.GetComponentsInChildren<Transform>(true))
                if (part.name.StartsWith("ANCHOR_", StringComparison.Ordinal)) anchors[part.name.Substring(7)] = part;
            CacheStoreAnchors();
            ReportCanneryPhase("equipment_anchors", phaseTimer);
            Cycle = new CityFishSupplyCycle(Travel(CityCanneryTruckLeg.PortToFactory),
                Travel(CityCanneryTruckLeg.FactoryReverse), Travel(CityCanneryTruckLeg.FactoryToShop),
                Travel(CityCanneryTruckLeg.ShopToFactory), Travel(CityCanneryTruckLeg.PortArrive),
                Travel(CityCanneryTruckLeg.PortReverse), Travel(CityCanneryTruckLeg.FactoryToPort),
                Route.InitialFactoryToPortDuration, port.DockWorkerStoreExitAtSeconds, port.TrolleyStoreEntryAtSeconds,
                CreateInspectionRoutes());
            ReportCanneryPhase("equipment_cycle", phaseTimer);
        }

        private void Initialize(CityLayout layout, CityWorldResult world)
        {
            var phaseTimer = Stopwatch.StartNew();
            factory.gameObject.SetActive(true);
            Truck = CityCanneryAssetProvider.Create("Truck", transform).transform;
            Traffic=new CityCanneryTraffic(this,GetComponentInParent<CityGameRoot>()?.Bus);
            CacheDeliverySidewalks(layout);
            CreateLocalTrolleys();
            ReportCanneryPhase("truck_and_trolleys", phaseTimer);
            tray = CityCanneryAssetProvider.Create("CanTray", factory).transform;
            basket = CityCanneryAssetProvider.Create("RetortBasket", factory).transform;
            for (int i = 0; i < fish.Length; i++)
            {
                fish[i] = CityCanneryAssetProvider.Create("Pallet", transform).transform;
                fish[i].name = "Fish handling unit " + i;
                cases[i] = CityCanneryAssetProvider.Create("CartonStack", transform).transform;
                cases[i].name = "Finished handling unit " + i;
                CreateInspectionBox(i);
                // Fill the nose first; unload in reverse order so later units
                // never need to pass through an already parked pallet.
                int slot = 4 - i / 2 * 2 + i % 2;
                cargoSlots[i] = Truck.InverseTransformPoint(Require(Truck, "ANCHOR_TruckCargo" + slot).position);
            }
            lift = Require(Truck, "MOVE_TailLift");
            leftDoor = Require(Truck, "MOVE_TruckRearDoorLeft");
            rightDoor = Require(Truck, "MOVE_TruckRearDoorRight");
            liftDock = Truck.InverseTransformPoint(lift.position);
            leftDoorDock = Truck.InverseTransformPoint(leftDoor.position);
            rightDoorDock = Truck.InverseTransformPoint(rightDoor.position);
            liftRest = Quaternion.Inverse(Truck.rotation) * lift.rotation;
            CreateLiftMechanism();
            leftDoorRest = Quaternion.Inverse(Truck.rotation) * leftDoor.rotation;
            rightDoorRest = Quaternion.Inverse(Truck.rotation) * rightDoor.rotation;
            string[] wheelNames = { "FL", "FR", "RL", "RR" };
            for (int i = 0; i < 4; i++)
            {
                wheels[i] = Require(Truck, "MOVE_Wheel" + wheelNames[i]);
                wheelRest[i] = Quaternion.Inverse(Truck.rotation) * wheels[i].rotation;
            }
            seamer = Require(equipment, "MOVE_SeamerHead");
            preparationFish = Require(equipment, "MOVE_PreparationFish");
            retortRam=Require(equipment,"MOVE_RetortRam");
            ramDock=factory.InverseTransformPoint(retortRam.position);
            retortDoor = Require(equipment, "MOVE_RetortDoor");
            seamerDock = factory.InverseTransformPoint(seamer.position);
            retortDoorDock = factory.InverseTransformPoint(retortDoor.position);
            retortDoorRest = Quaternion.Inverse(factory.rotation) * retortDoor.rotation;
            ReportCanneryPhase("handling_units", phaseTimer);
            BindWorkers();
            ReportCanneryPhase("workers", phaseTimer);
            CreateDriverRest();
            CreateFactoryLife();
            FactoryConversation = gameObject.AddComponent<CityCanneryConversationController>();
            FactoryConversation.Initialize(this, hero, layout.Seed);
            CreateVisualDetails();
            CreateSounds();
            CreateTruckLights();
            CreateFactoryServiceLight();
            CreateShopReceivingDoor();
            previousPortAutoAdvance = port.AutoAdvance;
            previousPortSupplyDriven = port.IsSupplyDriven;
            portSupplyBound = true;
            port.AutoAdvance = false;
            port.IsSupplyDriven = true;
            CreatePresentation(world ?? GetComponentInParent<CityGameRoot>()?.World);
            ReportCanneryPhase("life_and_presentation", phaseTimer);
            IsInitialized = true;
            ApplyScheduled(CityFishSupplySession.AdvanceScheduled(Cycle, 1f, double.PositiveInfinity));
        }

        private static void ReportCanneryPhase(string phase, Stopwatch timer)
        {
            GameLog.Debug("city", "cannery_phase",
                GameLog.Field("phase", phase),
                GameLog.Field("duration_ms", timer.ElapsedMilliseconds));
            timer.Restart();
        }

        private double Travel(CityCanneryTruckLeg leg)
        {
            bool reverse = leg == CityCanneryTruckLeg.FactoryReverse || leg == CityCanneryTruckLeg.PortReverse;
            return Math.Max(2d, Route.Length(leg) / (reverse ? 1.1d : 3d));
        }

        private void Update()
        {
#if BP_GRAPHICS_BENCH && !UNITY_EDITOR
            using var updateCost = new GraphicCosts.Scope(GraphicCosts.Work.Cannery);
#endif
            if (!IsInitialized) return;
            // The scheduled sample refreshes both owners after advancing.
            if (!AutoAdvance || !GameSessionState.IsGameTimeRunning || GameTimeScaleRuntime.IsPaused)
            {
                RefreshPresentation();
                return;
            }
            LifeSeconds += Time.deltaTime;
            bool started = CityFishSupplySession.HasStarted;
#if BP_GRAPHICS_BENCH
            using (TrafficMarker.Auto())
#if !UNITY_EDITOR
            using (new GraphicCosts.Scope(GraphicCosts.Work.Reservation))
#endif
#endif
                IsBlocked = started && !Traffic.TryAcquire(Snapshot);
#if BP_GRAPHICS_BENCH
            using (SensorMarker.Auto())
#if !UNITY_EDITOR
            using (new GraphicCosts.Scope(GraphicCosts.Work.Sensor))
#endif
#endif
                if (started && !IsBlocked)
                    IsBlocked = ((Snapshot.IsDriving || Snapshot.IsTransfer) && DetectObstacle()) ||
                        DetectInspectionObstacle();
            movementRate = Mathf.MoveTowards(movementRate, IsBlocked ? 0f : 1f, Time.deltaTime * 1.5f);
            // Stop at the sensor boundary; easing is used when setting off again.
            if (IsBlocked) movementRate = 0;
            waveTime = Time.timeSinceLevelLoad;
            double scheduled;
#if BP_GRAPHICS_BENCH
            using (ScheduleMarker.Auto())
#if !UNITY_EDITOR
            using (new GraphicCosts.Scope(GraphicCosts.Work.Schedule))
#endif
#endif
                scheduled = CityFishSupplySession.AdvanceScheduled(Cycle, IsBlocked ? 0f : Snapshot.IsDriving ? movementRate : 1f,
                    double.PositiveInfinity);
            ApplyAt(scheduled, useSchedule: true, live: true);
        }

        public void ApplyAt(double seconds) => ApplyAt(seconds, useSchedule: false);

        private void ApplyScheduled(double seconds) => ApplyAt(seconds, useSchedule: true);

        private void ApplyAt(double seconds, bool useSchedule, bool live = false)
        {
            WorkingSeconds = seconds;
            Snapshot = Cycle.Sample(seconds);
            bool calendar = useSchedule && CityFishSupplySession.UsesCalendar;
            if (calendar && Snapshot.Batch == GameSessionState.GameDayIndex && Snapshot.Stage <= CityFishSupplyStage.LoadFish)
                Snapshot = Snapshot.WithPortLots(CityFishSupplySession.Shift.Stored(CityFishSupplySession.ShiftSeconds) / PortShift.LotSize);
            port.ForcePresentation = ForcePresentation;
            double portSeconds = useSchedule ? CityFishSupplySession.VesselSeconds(Snapshot.PortSeconds) : Snapshot.PortSeconds;
#if BP_GRAPHICS_BENCH
            using (PortMarker.Auto())
#if !UNITY_EDITOR
            using (new GraphicCosts.Scope(GraphicCosts.Work.Port))
#endif
#endif
                port.ApplyAt(portSeconds, waveTime, Snapshot.DockWorkerWaitingForPortAccess && !calendar, calendar);
#if BP_GRAPHICS_BENCH
            using (TruckMarker.Auto())
#if !UNITY_EDITOR
            using (new GraphicCosts.Scope(GraphicCosts.Work.Truck))
#endif
#endif
            {
                CityPortTruckPose pose = TruckPose(Snapshot);
                Truck.GetPositionAndRotation(out Vector3 axle, out Quaternion rotation);
                if (!axle.Equals(pose.RearAxle) || !rotation.Equals(pose.Rotation))
                    Truck.SetPositionAndRotation(pose.RearAxle, pose.Rotation);
                UpdatePresentationVisibility();
            }
            ApplyPresentation(live);
        }

        public CityPortTruckPose TruckPose(CityFishSupplySnapshot state)
        {
            switch (state.Stage)
            {
                case CityFishSupplyStage.FactoryToPort: return state.Batch == 0
                    ? Route.SampleInitialFactoryToPort(state.Progress)
                    : Route.Sample(CityCanneryTruckLeg.FactoryToPort, state.Progress);
                case CityFishSupplyStage.PortToFactory: return Route.Sample(CityCanneryTruckLeg.PortToFactory, state.Progress);
                case CityFishSupplyStage.FactoryReturnReverse:
                case CityFishSupplyStage.FactoryReverse: return Route.Sample(CityCanneryTruckLeg.FactoryReverse, state.Progress);
                case CityFishSupplyStage.FactoryToShop: return Route.Sample(CityCanneryTruckLeg.FactoryToShop, state.Progress);
                case CityFishSupplyStage.ShopToFactory: return Route.Sample(CityCanneryTruckLeg.ShopToFactory, state.Progress);
                case CityFishSupplyStage.PortArrive: return Route.Sample(CityCanneryTruckLeg.PortArrive, state.Progress);
                case CityFishSupplyStage.PortReverse: return Route.Sample(CityCanneryTruckLeg.PortReverse, state.Progress);
                case CityFishSupplyStage.UnloadShop: return Route.Sample(CityCanneryTruckLeg.FactoryToShop, 1);
                case CityFishSupplyStage.LoadFish: return Route.PortLoadingPose;
                default: return Route.Sample(CityCanneryTruckLeg.FactoryReverse, 1);
            }
        }

        public bool DetectObstacle()
        {
            if(Snapshot.IsTransfer)
            {
                LastObstacleName=null;
                // The hidden worker/cart pose is intentionally not animated.
                // A hero outside the whole handling volume cannot occupy it.
                if(hero==null||workers==null||!TruckPresentationActive) return false;
                Vector3 worker=workers[4].transform.position;
                Vector3 relative=hero.position-worker;
                bool nearWorker=Mathf.Abs(relative.y)<1.6f&&new Vector2(relative.x,relative.z).sqrMagnitude<.95f*.95f;
                relative=hero.position-trolley.position;
                bool nearCart=Mathf.Abs(relative.y)<1.2f&&new Vector2(relative.x,relative.z).sqrMagnitude<1.1f*1.1f;
                if(nearWorker||nearCart) { LastObstacleName=hero.name; return true; }
                return false;
            }
            // Follow the curved rear-axle path when looking ahead. A straight
            // box beyond the nose would see buildings outside a legal turn.
            double lookAhead = Math.Min(.7d, Math.Max(0,Snapshot.Duration-Snapshot.Seconds-.001d));
            CityPortTruckPose next = TruckPose(Cycle.Sample(WorkingSeconds+lookAhead));
            Vector3 center = next.RearAxle + next.Rotation * CityCanneryTruckDimensions.BodyCenter;
            Collider obstacle = FindTruckObstacle(center, new Vector3(
                CityCanneryTruckDimensions.HalfWidth + .03f,CityCanneryTruckDimensions.BodyHalfExtents.y,
                (CityCanneryTruckDimensions.Front - CityCanneryTruckDimensions.Rear) * .5f + .03f),
                next.Rotation, Truck.position.y);
            LastObstacleName = obstacle != null ? obstacle.name : null;
            return obstacle != null;
        }

        // Both live traffic and debug placement require a complete answer.
        // Retain a bounded scratch array for ordinary density; a full final
        // buffer cannot prove clearance after filtering our own/low bodies.
        internal Collider FindTruckObstacle(Vector3 center, Vector3 halfExtents,
            Quaternion rotation, float groundY)
        {
            int count = Physics.OverlapBoxNonAlloc(center, halfExtents, obstacles,
                rotation, ~0, QueryTriggerInteraction.Ignore);
            while (count == obstacles.Length && obstacles.Length < MaximumObstacleScratchSize)
            {
                Array.Resize(ref obstacles, Math.Min(obstacles.Length * 2, MaximumObstacleScratchSize));
                count = Physics.OverlapBoxNonAlloc(center, halfExtents, obstacles,
                    rotation, ~0, QueryTriggerInteraction.Ignore);
            }
            Collider[] hits = count == obstacles.Length
                ? Physics.OverlapBox(center, halfExtents, rotation, ~0, QueryTriggerInteraction.Ignore)
                : obstacles;
            int scratchCount = count;
            if (hits != obstacles) count = hits.Length;
            try
            {
                for (int i = 0; i < count; i++)
                {
                    Collider hit = hits[i];
                    if (hit == null || hit.transform.IsChildOf(transform) || hit.bounds.max.y < groundY + .45f) continue;
                    return hit;
                }
                return null;
            }
            finally
            {
                Array.Clear(obstacles, 0, scratchCount);
            }
        }

        private static Transform Require(Transform root, string name)
        {
            foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
                if (child.name == name) return child;
            throw new InvalidOperationException("Cannery model is missing " + name);
        }
        private static float Ease(float value) => Mathf.SmoothStep(0, 1, Mathf.Clamp01(value));
        private static Vector3 Blend(Vector3 a, Vector3 b, float t) => Vector3.Lerp(a, b, Ease(t));

        private void OnDestroy()
        {
            RestorePresentation();
            if (portSupplyBound && port != null)
            {
                port.IsSupplyDriven = previousPortSupplyDriven;
                port.AutoAdvance = previousPortAutoAdvance;
            }
            RestoreShopReceivingDoor();
            Traffic?.Release();
            DestroySounds();
        }
    }
}
