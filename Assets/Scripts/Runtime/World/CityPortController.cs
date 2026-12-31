using System;
using System.Collections.Generic;
using UnityEngine;

namespace BarPromenade
{
    /// <summary>
    /// Reconstructs the complete harbour visit from the session clock. Imported
    /// pivots own the moving geometry; one finite set of cages changes custody
    /// from the hold to a hook, the trolley and the enclosed cold store.
    /// </summary>
    public sealed partial class CityPortController : MonoBehaviour
    {
        private const float HookClearanceHeight = 8f;
        private const int MooringSegments = 6;
        private readonly Transform[] hatches = new Transform[2];
        private readonly Quaternion[] hatchClosed = new Quaternion[2];
        private Transform eastHead, eastFeed, eastHeel, eastHoist, eastWinch, eastLeft, eastRight;
        public Transform EastTrolley { get; private set; }
        public float EastCartProgress { get; private set; }
        public bool EastReturning { get; private set; }
        private Collider eastCollider;
        private Transform leftLever;
        private Transform rightLever;
        private Vector3 hookLoadOffset;
        private readonly Vector3[] cargoLiftOffsets = new Vector3[CityPortCycle.CargoCount];
        private Transform hoistRope;
        private Transform craneHead;
        private Transform headFeed;
        private Transform boomHeel;
        private Transform winchRope;
        private readonly Transform[,] mooringRopes = new Transform[4, MooringSegments];
        private readonly Transform[] vesselMooring = new Transform[2];
        private readonly Transform[] dockMooring = new Transform[2];
        private Vector3 trolleyLoadOffset;
        private Vector3 trolleyOperatorOffset;
        private Collider trolleyCollider;
        private Vector3[] trolleyRoute;
        private float[] trolleyTurnCosts;
        private float trolleyRouteLength;
        internal List<Texture2D> PavingLightCookies { get; } = new(5);
        private CityWaterWaveProfile waves;
        private float lastWaveTime;

        public CityPortPlan Plan { get; private set; }
        public CityPortCycleSnapshot Snapshot { get; private set; }
        public Transform Dock { get; private set; }
        public Transform Vessel { get; private set; }
        public Transform[] CraneBases { get; private set; }
        public Transform[] Booms { get; private set; }
        public Transform[] Hooks { get; private set; }
        public Transform[] Cargo { get; private set; }
        public Transform Trolley { get; private set; }
        public float TrolleySpeed { get; private set; }
        public float TrolleyOperatorSpeed { get; private set; }
        public bool WaitingForStoreAccess { get; private set; }
        public bool IsTrolleyReversing => Snapshot.CargoStage == CityPortCargoStage.Return;
        /// <summary>Seconds within a cargo slot at which the actual operator
        /// crosses the warehouse exit on his return to the quay.</summary>
        public double DockWorkerStoreExitAtSeconds { get; private set; }
        /// <summary>The next loaded trolley's leading edge enters the same
        /// warehouse; calculated from the imported trolley and its route.</summary>
        public double TrolleyStoreEntryAtSeconds { get; private set; }
        public double ElapsedSeconds { get; private set; }
        public bool AutoAdvance { get; set; } = true;

        public static CityPortController Build(Transform parent, CityPortPlan plan)
        {
            if (parent == null) throw new ArgumentNullException(nameof(parent));
            if (plan == null) throw new ArgumentNullException(nameof(plan));
            var root = new GameObject("Working Fishing Port");
            root.transform.SetParent(parent, false);
            var controller = root.AddComponent<CityPortController>();
            controller.Initialize(plan);
            return controller;
        }

        private void Initialize(CityPortPlan plan)
        {
            Plan = plan;
            Dock = Create("Dock");
            Dock.position = plan.Origin;
            CityPortAssetProvider.ApplyYardWear(Dock);
            ServiceProps.Place(Dock, "Buoy", new Vector3(-17.876f, 1.846f, -3.675f), 90f);
            CityIndustrialLife.Refrigeration(Dock, true);
            for (int i = 0; i < 4; i++)
                CityRainRunoffSite.AddInlet(Dock, Dock.TransformPoint(new Vector3(12.2f + i * 1.63f,
                    CityPortPlan.DeckHeight + .025f, -26.9f)), Dock.forward, .76f, .126f);
            CityRainRunoffSite.AddLocalOutlet(Dock, new Vector3(-7.78f, 1.537f, -19.506f),
                new Vector3(0f, -.11f, -.26f), .055f);
            CityRainRunoffSite.AddLocalOutlet(Dock, new Vector3(3.78f, 1.537f, -19.506f),
                new Vector3(0f, -.11f, -.26f), .055f);
            Vessel = Create("Trawler");
            Trolley = Create("Trolley");
            EastTrolley = Create("Trolley");
            eastCollider = EastTrolley.GetComponent<Collider>();
            trolleyCollider = Trolley.GetComponent<Collider>();
            trolleyLoadOffset = AnchorOffset(Trolley, "ANCHOR_Load");
            trolleyOperatorOffset = AnchorOffset(Trolley, "ANCHOR_Handle") - Vector3.forward * .48f;
            trolleyOperatorOffset.y = 0f;
            trolleyRoute = new[]
            {
                plan.LandingLocal(0),
                new Vector3(0f, CityPortPlan.DeckHeight, -10.5f),
                new Vector3(0f, CityPortPlan.DeckHeight, -14f),
                new Vector3(-2.3f, CityPortPlan.DeckHeight, -14f),
                new Vector3(-2.3f, CityPortPlan.DeckHeight, -17.5f),
                plan.WarehouseDropLocal
            };
            for (int segment = 1; segment < trolleyRoute.Length; segment++)
                trolleyRouteLength += Vector3.Distance(trolleyRoute[segment - 1],
                    trolleyRoute[segment]);
            trolleyTurnCosts = new float[trolleyRoute.Length - 2];
            for (int corner = 1; corner < trolleyRoute.Length - 1; corner++)
            {
                Vector3 before = trolleyRoute[corner] - trolleyRoute[corner - 1];
                Vector3 after = trolleyRoute[corner + 1] - trolleyRoute[corner];
                float cost = Vector3.Angle(before, after) * Mathf.Deg2Rad * trolleyOperatorOffset.magnitude;
                trolleyTurnCosts[corner - 1] = cost;
                trolleyRouteLength += cost;
            }
            MeasureStoreDoorCrossings();
            CraneBases = new[] { Create("CraneBase"), Create("CraneBase") };
            CraneBases[0].position = plan.World(plan.CraneBaseLocal(0));
            leftLever = Part(CraneBases[0], "LeverLeft");
            rightLever = Part(CraneBases[0], "LeverRight");
            Booms = new[] { Create("CraneBoom"), Create("CraneBoom") };
            craneHead = Part(CraneBases[0], "CraneHead");
            headFeed = Part(CraneBases[0], "ANCHOR_HoistFeed");
            boomHeel = Part(Booms[0], "ANCHOR_Heel");
            winchRope = Create("RopeSegment");
            Hooks = new[] { Create("Hook"), Create("Hook") };
            CraneBases[1].position = plan.World(plan.CraneBaseLocal(1));
            eastHead = Part(CraneBases[1], "CraneHead");
            eastFeed = Part(CraneBases[1], "ANCHOR_HoistFeed");
            eastHeel = Part(Booms[1], "ANCHOR_Heel");
            eastLeft = Part(CraneBases[1], "LeverLeft");
            eastRight = Part(CraneBases[1], "LeverRight");
            eastWinch = Create("RopeSegment");
            eastHoist = Create("RopeSegment");
            hookLoadOffset = AnchorOffset(Hooks[0], "ANCHOR_Load");
            hoistRope = Create("RopeSegment");
            for (int end = 0; end < 2; end++)
            {
                string hatch = end == 0 ? "HatchB" : "HatchA";
                hatches[end] = Part(Vessel, hatch);
                hatchClosed[end] = hatches[end].localRotation;
                string cleat = end == 0 ? "ANCHOR_MoorBow" : "ANCHOR_MoorStern";
                vesselMooring[end] = Part(Vessel, cleat);
                dockMooring[end] = Part(Dock, cleat);
            }
            for (int line = 0; line < 4; line++)
            for (int segment = 0; segment < MooringSegments; segment++)
                mooringRopes[line, segment] = Create("RopeSegment");

            Cargo = new Transform[CityPortCycle.CargoCount];
            for (int index = 0; index < Cargo.Length; index++)
            {
                Cargo[index] = Create("Cargo");
                Cargo[index].name = "Port Cargo " + index.ToString("D2");
                cargoLiftOffsets[index] = AnchorOffset(Cargo[index], "ANCHOR_Lift");
            }
            CraneWork = CityPortCraneStation.Build(this, Part(CraneBases[1], "ANCHOR_Ladder"));
            waves = CitySeaResources.CreateWaveProfile();
            ApplyAt(CityFishSupplySession.VesselSeconds(CityFishSupplySession.WorkingSeconds), Time.timeSinceLevelLoad,
                scheduled: CityFishSupplySession.UsesCalendar);
        }

        private Transform Create(string name) =>
            CityPortAssetProvider.Create(name, transform).transform;

        private static Transform Part(Transform root, string name) =>
            CityPortAssetProvider.FindPart(root.gameObject, name);

        private static Vector3 AnchorOffset(Transform root, string name) =>
            root.InverseTransformPoint(Part(root, name).position);

        public CityPortCraneStation CraneWork { get; private set; }
        internal Vector3 PickupContact(int index) => Vessel.TransformPoint(CargoHoldLocal(index)) +
            Vessel.rotation * cargoLiftOffsets[index];
        internal Vector3 DropContact(int index) => Plan.World(Plan.LandingLocal(0)) +
            TrolleyRotation(0f) * (trolleyLoadOffset + cargoLiftOffsets[index]);
        internal Vector3 EastPark => ParkedHook(1);
        internal Vector3 VisibleEastContact => Hooks[1].position + hookLoadOffset;
        internal float CageLiftHeight => cargoLiftOffsets[1].y;
        internal Vector3 EastDrop
        {
            get
            {
                SampleTrolleyRoute(0, out Vector3 point, out Quaternion rotation, true);
                return point + rotation * (trolleyLoadOffset + cargoLiftOffsets[1]);
            }
        }

        public bool IsSupplyDriven { get; set; }
        internal bool IsCalendarDriven { get; private set; }

        private void Update()
        {
            if (!AutoAdvance) { RefreshPresentation(); return; }
            if (GameSessionState.IsGameTimeRunning && !GameTimeScaleRuntime.IsPaused)
                lastWaveTime = Time.timeSinceLevelLoad;
            double seconds = CityFishSupplySession.UsesCalendar
                ? CityFishSupplySession.VesselSeconds(0)
                : CityFishSupplySession.Advance(1f);
            ApplyAt(seconds, lastWaveTime, scheduled: CityFishSupplySession.UsesCalendar);
        }

        public void ApplyAt(double seconds, float waveTime, bool waitingForStoreAccess = false, bool scheduled = false)
        {
            IsCalendarDriven = scheduled;
            Snapshot = CityPortCycle.Sample(seconds);
            WaitingForStoreAccess = waitingForStoreAccess;
            ElapsedSeconds = seconds;
            lastWaveTime = waveTime;
            UpdatePresentationVisibility();
            ApplyPresentation();
        }

        /// <summary>The finite set of cages fits below the two open hatch apertures.</summary>
        public static Vector3 CargoHoldLocal(int index)
        {
            if (index < 0 || index >= CityPortCycle.CargoCount)
                throw new ArgumentOutOfRangeException(nameof(index));
            return new Vector3((index / 2 - 1) * 1.35f, -.5f, index % 2 == 0 ? 4f : -4f);
        }

        private void ApplyVessel(float waveTime)
        {
            float approach = 1f;
            Quaternion rotation;
            if (Snapshot.Stage == CityPortCycleStage.Approach)
            {
                approach = Ease(Snapshot.StageProgress);
                rotation = Plan.SampleVesselRotation(approach);
            }
            else if (Snapshot.Stage == CityPortCycleStage.Depart)
            {
                float depart = Ease(Snapshot.StageProgress);
                approach = 1f - depart;
                rotation = Plan.SampleDepartureRotation(depart);
            }
            else if (Snapshot.Stage == CityPortCycleStage.Idle)
            {
                approach = 0f;
                rotation = Plan.SampleVesselRotation(0f);
            }
            else rotation = Plan.SampleVesselRotation(1f);

            Vector3 position = Plan.World(Plan.SampleVesselPosition(approach));
            Vector3 forward = rotation * Vector3.forward;
            Vector3 right = rotation * Vector3.right;
            float fore = Height(position + forward * 6f, waveTime);
            float aft = Height(position - forward * 6f, waveTime);
            float port = Height(position - right * 2f, waveTime);
            float starboard = Height(position + right * 2f, waveTime);
            float seaMotion = 1f - Ease(Mathf.InverseLerp(.75f, 1f, approach));
            // Lines hold the berthed hull level, with only a small vertical give.
            position.y += (fore + aft + port + starboard) * .25f * Mathf.Lerp(.08f, 1f, seaMotion);
            float pitch = -Mathf.Atan2(fore - aft, 12f) * Mathf.Rad2Deg * seaMotion;
            float roll = Mathf.Atan2(starboard - port, 4f) * Mathf.Rad2Deg * seaMotion;
            Vessel.SetPositionAndRotation(position, rotation * Quaternion.Euler(pitch, 0f, roll));
            Vessel.gameObject.SetActive(Snapshot.VesselPresent);
        }

        private float Height(Vector3 position, float time) =>
            CityWaterWaveModel.SampleHeight(waves, position.x, position.z, time);

        private void ApplyHatches()
        {
            float open = 0f;
            if (Snapshot.Stage == CityPortCycleStage.Prepare) open = Ease(Snapshot.StageProgress);
            else if (Snapshot.Stage == CityPortCycleStage.Unload) open = 1f;
            else if (Snapshot.Stage == CityPortCycleStage.Secure) open = 1f - Ease(Snapshot.StageProgress);
            for (int index = 0; index < hatches.Length; index++)
                hatches[index].localRotation = hatchClosed[index] * Quaternion.Euler(0f, 0f, -95f * open);
        }

        internal double EastTime => IsCalendarDriven && CityFishSupplySession.Shift.East > 0
            ? CityFishSupplySession.ShiftSeconds - CityFishSupplySession.Shift.CartStart : double.PositiveInfinity;

        private void ApplyTrolley()
        {
            float progress = 0f;
            double motionDuration = 0d;
            if (Snapshot.Stage == CityPortCycleStage.Unload)
            {
                double t = Snapshot.SecondsInCargo;
                if (t >= CityPortCycle.StoredAtSeconds)
                {
                    motionDuration = CityPortCycle.CargoDurationSeconds - CityPortCycle.StoredAtSeconds;
                    progress = 1f - (float)((t - CityPortCycle.StoredAtSeconds) / motionDuration);
                }
                else if (t >= CityPortCycle.UnhookedAtSeconds)
                {
                    motionDuration = CityPortCycle.StoredAtSeconds - CityPortCycle.UnhookedAtSeconds;
                    progress = (float)((t - CityPortCycle.UnhookedAtSeconds) / motionDuration);
                }
            }
            Trolley.SetPositionAndRotation(TrolleyPosition(progress), TrolleyRotation(progress));
            double cartTime = EastTime;
            EastReturning = cartTime >= 18 && cartTime < 36;
            EastCartProgress = Mathf.Clamp01((float)(EastReturning ? 2 - cartTime / 18 : cartTime / 18));
            if (cartTime >= 36) EastCartProgress = 0;
            SampleTrolleyRoute(EastCartProgress, out Vector3 eastPoint, out Quaternion eastRotation, true);
            EastTrolley.SetPositionAndRotation(eastPoint, eastRotation);
            TrolleySpeed = 0f;
            TrolleyOperatorSpeed = 0f;
            if (motionDuration > 0d && !WaitingForStoreAccess)
            {
                float offset = .01f / (float)motionDuration;
                TrolleySpeed = Vector3.Distance(TrolleyPosition(progress - offset),
                    TrolleyPosition(progress + offset)) / .02f;
                Vector3 before = TrolleyPosition(progress - offset) +
                    TrolleyRotation(progress - offset) * trolleyOperatorOffset;
                Vector3 after = TrolleyPosition(progress + offset) +
                    TrolleyRotation(progress + offset) * trolleyOperatorOffset;
                TrolleyOperatorSpeed = Vector3.Distance(before, after) / .02f;
            }
        }

        private void MeasureStoreDoorCrossings()
        {
            float frontReach=float.NegativeInfinity;
            foreach(MeshFilter mesh in Trolley.GetComponentsInChildren<MeshFilter>(true))
                foreach(Vector3 vertex in mesh.sharedMesh.vertices)
                    frontReach=Mathf.Max(frontReach,Trolley.InverseTransformPoint(mesh.transform.TransformPoint(vertex)).z);
            if(float.IsNegativeInfinity(frontReach))
                throw new InvalidOperationException("The port trolley needs its imported geometry to measure store access.");
            DockWorkerStoreExitAtSeconds = FindStoreDoorCrossing(true, trolleyOperatorOffset);
            TrolleyStoreEntryAtSeconds = FindStoreDoorCrossing(false, Vector3.forward * frontReach);
        }

        private double FindStoreDoorCrossing(bool exiting,Vector3 contactOffset)
        {
            double start=exiting ? CityPortCycle.StoredAtSeconds : CityPortCycle.UnhookedAtSeconds;
            double end=exiting ? CityPortCycle.CargoDurationSeconds : CityPortCycle.StoredAtSeconds;
            double low=start,high=end;
            for(int iteration=0;iteration<32;iteration++)
            {
                double middle=(low+high)*.5d;
                float progress=(float)((middle-start)/(end-start));
                SampleTrolleyRoute(exiting ? 1f-progress : progress,out Vector3 position,out Quaternion rotation);
                float contactZ=(position+rotation*contactOffset).z;
                bool crossed=exiting ? contactZ>=Plan.WarehouseBounds.yMax : contactZ<=Plan.WarehouseBounds.yMax;
                if(crossed) high=middle; else low=middle;
            }
            return high;
        }

        private Vector3 TrolleyPosition(float progress)
        {
            SampleTrolleyRoute(progress, out Vector3 position, out _);
            return position;
        }

        private Quaternion TrolleyRotation(float progress)
        {
            // An empty cart is pulled backward; its arrival orientation is
            // already the orientation needed by the next loaded departure.
            SampleTrolleyRoute(progress, out _, out Quaternion rotation);
            return rotation;
        }

        private void SampleTrolleyRoute(float progress, out Vector3 position, out Quaternion rotation, bool east = false)
        {
            Vector3[] points = trolleyRoute;
            float remaining = Mathf.Clamp01(progress) * trolleyRouteLength;
            for (int segment = 1; segment < points.Length; segment++)
            {
                Vector3 from = segment == 1 && east ? Plan.LandingLocal(1) : points[segment - 1];
                Vector3 delta = points[segment] - from;
                float length = delta.magnitude;
                Quaternion heading = Quaternion.LookRotation(delta, Vector3.up);
                if (remaining <= length || segment == points.Length - 1)
                {
                    position = Plan.World(Vector3.Lerp(from, points[segment], Ease(remaining / length)));
                    rotation = heading;
                    return;
                }
                remaining -= length;
                Quaternion nextHeading = Quaternion.LookRotation(points[segment + 1] - points[segment], Vector3.up);
                float turnCost = trolleyTurnCosts[segment - 1];
                if (remaining <= turnCost && turnCost > .0001f)
                {
                    position = Plan.World(points[segment]);
                    rotation = Quaternion.Slerp(heading, nextHeading, Ease(remaining / turnCost));
                    return;
                }
                remaining -= turnCost;
            }
            position = Plan.World(points[points.Length - 1]);
            rotation = Quaternion.LookRotation(points[points.Length - 1] - points[points.Length - 2]);
        }

        private Vector3 BerthCargoPosition(int index) => Plan.World(Plan.VesselBerthLocal +
            Plan.SampleVesselRotation(1f) * CargoHoldLocal(index));

        private Vector3 ParkedHook(int index)
        {
            Vector3 position = BerthCargoPosition(index);
            position.y = Plan.Origin.y + HookClearanceHeight;
            return position;
        }

        private Vector3 RaisedLanding()
        {
            Vector3 position = Plan.World(Plan.LandingLocal(0));
            position.y = Plan.Origin.y + HookClearanceHeight;
            return position;
        }

        private Vector3 HookContact()
        {
            int cargo = Snapshot.CargoIndex;
            if (Snapshot.Stage != CityPortCycleStage.Unload) return ParkedHook(0);
            Vector3 raisedPick = ParkedHook(cargo);
            Vector3 pick = PickupContact(cargo);
            Vector3 raisedLanding = RaisedLanding();
            Vector3 landing = DropContact(cargo);
            float t = Ease(Snapshot.CargoStageProgress);
            switch (Snapshot.CargoStage)
            {
                case CityPortCargoStage.LowerHook: return Vector3.Lerp(raisedPick, pick, t);
                case CityPortCargoStage.Hoist: return Vector3.Lerp(pick, raisedPick, t);
                case CityPortCargoStage.Slew: return Slew(raisedPick, raisedLanding, t);
                case CityPortCargoStage.LowerLoad: return Vector3.Lerp(raisedLanding, landing, t);
                case CityPortCargoStage.Unhook:
                    return Vector3.Lerp(landing, raisedLanding,
                        Ease((float)((Snapshot.SecondsInCargo - 26d) / 2d)));
                case CityPortCargoStage.Trolley: return raisedLanding;
                case CityPortCargoStage.Return:
                    int next = IsCalendarDriven ? 0 : cargo + 1;
                    return Slew(ParkedHook(next < CityPortCycle.CargoCount ? next : 0),
                        raisedLanding, 1f - t);
                default: return raisedPick;
            }
        }

        private Vector3 Slew(Vector3 from, Vector3 to, float progress)
        {
            Vector3 center = Plan.World(Plan.CraneBaseLocal(0));
            Vector3 a = Vector3.ProjectOnPlane(from - center, Vector3.up);
            Vector3 b = Vector3.ProjectOnPlane(to - center, Vector3.up);
            float angle = Vector3.SignedAngle(a, b, Vector3.up);
            if (angle > 179f) angle -= 360f;
            Vector3 radial = Quaternion.AngleAxis(angle * progress, Vector3.up) * a.normalized;
            return center + radial * Mathf.Lerp(a.magnitude, b.magnitude, progress) +
                Vector3.up * (to.y - center.y);
        }

        private void ApplyCrane()
        {
            Vector3 contact = HookContact();
            Hooks[0].SetPositionAndRotation(SuspendedContact() - hookLoadOffset, Quaternion.identity);
            Vector3 pivot = Plan.World(Plan.CraneBaseLocal(0) + Vector3.up * CityPortPlan.PivotHeight);
            Vector3 reach = contact - pivot;
            reach.y = 0f;
            float height = Mathf.Sqrt(Mathf.Max(.01f,
                CityPortPlan.BoomLength * CityPortPlan.BoomLength - reach.sqrMagnitude));
            Vector3 tip = pivot + reach + Vector3.up * height;
            craneHead.rotation = Quaternion.LookRotation(reach.normalized, Vector3.up);
            Booms[0].SetPositionAndRotation(pivot, Quaternion.LookRotation(tip - pivot, Vector3.up));
            SetSegment(winchRope, headFeed.position, boomHeel.position);
            SetSegment(hoistRope, tip, Hooks[0].position);
            // The imported grip anchors are children of these levers. Crew
            // contacts sample them after actuation, including the return stroke.
            float hoist = 0f, slew = 0f;
            if (Snapshot.Stage == CityPortCycleStage.Unload)
            {
                float pulse = Mathf.Sin(Mathf.PI * Snapshot.CargoStageProgress);
                switch (Snapshot.CargoStage)
                {
                    case CityPortCargoStage.LowerHook: hoist = 14f * pulse; break;
                    case CityPortCargoStage.Hoist: hoist = -18f * pulse; break;
                    case CityPortCargoStage.Slew: slew = -18f * pulse; break;
                    case CityPortCargoStage.LowerLoad: hoist = 16f * pulse; break;
                    case CityPortCargoStage.Return: hoist = -12f * pulse; slew = 14f * pulse; break;
                }
            }
            leftLever.localRotation = Quaternion.Euler(hoist, 0f, 0f);
            rightLever.localRotation = Quaternion.Euler(slew, 0f, 0f);

            Vector3 east = CraneWork.DrivesHook ? CraneWork.Contact : EastPark;
            Hooks[1].SetPositionAndRotation(east - hookLoadOffset, Quaternion.identity);
            pivot = CraneBases[1].position + Vector3.up * CityPortPlan.PivotHeight;
            reach = Vector3.ProjectOnPlane(east - pivot, Vector3.up);
            height = Mathf.Sqrt(Mathf.Max(.01f, CityPortPlan.BoomLength * CityPortPlan.BoomLength - reach.sqrMagnitude));
            tip = pivot + reach + Vector3.up * height;
            eastHead.rotation = Quaternion.LookRotation(reach, Vector3.up);
            Booms[1].SetPositionAndRotation(pivot, Quaternion.LookRotation(tip - pivot, Vector3.up));
            SetSegment(eastWinch, eastFeed.position, eastHeel.position);
            SetSegment(eastHoist, tip, Hooks[1].position);
            eastLeft.localRotation = Quaternion.Euler(14f * CraneWork.HoistLever, 0f, 0f);
            eastRight.localRotation = Quaternion.Euler(18f * CraneWork.SlewLever, 0f, 0f);
        }

        private Vector3 SuspendedContact()
        {
            Vector3 contact = HookContact();
            if (Snapshot.CargoStage != CityPortCargoStage.Slew)
                return contact;
            // A small cable swing follows the slew and settles completely
            // before lowering. Absolute sampling preserves pause/seek and
            // the exact hook-to-cage contact without a physics simulation.
            float t = Snapshot.CargoStageProgress;
            float envelope = Mathf.Sin(Mathf.PI * t);
            float swing = .09f * envelope * envelope * Mathf.Sin(3f * Mathf.PI * t);
            Vector3 radial = contact - Plan.World(Plan.CraneBaseLocal(0));
            radial.y = 0f;
            return contact + Vector3.Cross(Vector3.up, radial.normalized) * swing;
        }

        private bool cargoAsleep;

        private void ApplyCargo()
        {
            // The cart's motion sleeps with its distant presentation. Disable
            // its body in that state; approach applies the current pose before
            // restoring collision. Cargo uses its own finite active hosts.
            // Hand-operated lifts keep their physical contacts on every tick.
            bool sleep = !ShorePresentationActive && !VesselPresentationActive && !CraneWork.DrivesHook;
            if (sleep && cargoAsleep) return;
            cargoAsleep = sleep;
            trolleyCollider.enabled = eastCollider.enabled = ShorePresentationActive;
            bool unloading = Snapshot.Stage == CityPortCycleStage.Unload;
            bool completed = (int)Snapshot.Stage > (int)CityPortCycleStage.Unload;
            for (int index = 0; index < Cargo.Length; index++)
            {
                bool stored = completed || (unloading && (index < Snapshot.CargoIndex ||
                    (index == Snapshot.CargoIndex && Snapshot.SecondsInCargo >= CityPortCycle.StoredAtSeconds)));
                if (IsCalendarDriven)
                {
                    // One active cage per lane and one on the outbound east cart.
                    if (index == 2)
                    {
                        bool riding = EastTime < 18 && ShorePresentationActive;
                        Cargo[2].gameObject.SetActive(riding);
                        if (riding) Cargo[2].SetPositionAndRotation(EastTrolley.TransformPoint(trolleyLoadOffset), EastTrolley.rotation);
                        continue;
                    }
                    if (index == 1)
                    {
                        bool visibleEast = VesselPresentationActive && Snapshot.VesselPresent && !completed &&
                            (CraneWork.Attached || CityFishSupplySession.Shift.CanTake(CityFishSupplySession.ShiftSeconds)
                             || !unloading);
                        Cargo[1].gameObject.SetActive(visibleEast);
                        if (visibleEast)
                        {
                            Quaternion pose = CraneWork.Attached ? CraneWork.LoadRotation : Vessel.rotation;
                            Vector3 lift = CraneWork.Attached ? CraneWork.Contact : PickupContact(1);
                            Cargo[1].SetPositionAndRotation(lift - pose * cargoLiftOffsets[1], pose);
                        }
                        continue;
                    }
                    stored |= unloading && CityFishSupplySession.ShiftSeconds >=
                        CityFishSupplySession.Shift.WestLimit * PortShift.Interval;
                }
                // The delivery point is inside the opaque cold store. A cage
                // leaves presentation only there; its count remains in Snapshot.
                if (stored)
                {
                    if (ShorePresentationActive) Cargo[index].SetPositionAndRotation(
                        Plan.World(Plan.WarehouseDropLocal) + Vector3.up * trolleyLoadOffset.y,
                        TrolleyRotation(1f));
                    Cargo[index].gameObject.SetActive(false);
                    continue;
                }
                bool onShore = unloading && index == Snapshot.CargoIndex &&
                    Snapshot.SecondsInCargo >= CityPortCycle.HookedAtSeconds;
                bool visible = Snapshot.VesselPresent && (onShore ? ShorePresentationActive : VesselPresentationActive);
                Cargo[index].gameObject.SetActive(visible);
                if (!visible) continue;
                Vector3 position = Vessel.TransformPoint(CargoHoldLocal(index));
                Quaternion rotation = Vessel.rotation;
                if (unloading && index == Snapshot.CargoIndex &&
                    Snapshot.SecondsInCargo >= CityPortCycle.HookedAtSeconds)
                {
                    Quaternion landingRotation = TrolleyRotation(0f);
                    if (Snapshot.SecondsInCargo >= CityPortCycle.LandedAtSeconds)
                    {
                        rotation = Trolley.rotation;
                        position = Trolley.TransformPoint(trolleyLoadOffset);
                    }
                    else
                    {
                        if (Snapshot.CargoStage == CityPortCargoStage.Slew)
                            rotation = Quaternion.Slerp(Vessel.rotation, landingRotation,
                                Ease(Snapshot.CargoStageProgress));
                        else if (Snapshot.CargoStage == CityPortCargoStage.LowerLoad)
                            rotation = landingRotation;
                        position = SuspendedContact() - rotation * cargoLiftOffsets[index];
                    }
                }
                Cargo[index].SetPositionAndRotation(position, rotation);
            }
        }

        public float MooringProgress(int line)
        {
            if (line < 0 || line >= 4) throw new ArgumentOutOfRangeException(nameof(line));
            int dock = line < 2 ? line : 1 - line % 2;
            if (Snapshot.Stage == CityPortCycleStage.Moor)
                return Ease(Mathf.InverseLerp(dock == 0 ? 2f : 23f,
                    dock == 0 ? 4f : 25f, (float)Snapshot.SecondsInStage));
            if (Snapshot.Stage == CityPortCycleStage.Unmoor)
                return 1f - Ease(Mathf.InverseLerp(dock == 0 ? 18f : 1.5f,
                    dock == 0 ? 19.5f : 3f, (float)Snapshot.SecondsInStage));
            return (int)Snapshot.Stage >= (int)CityPortCycleStage.Prepare &&
                (int)Snapshot.Stage <= (int)CityPortCycleStage.Secure ? 1f : 0f;
        }

        private void ApplyMoorings()
        {
            for (int line = 0; line < 4; line++)
            {
                float progress = MooringProgress(line);
                int ship = line % 2;
                int dock = line < 2 ? ship : 1 - ship;
                Vector3 start = dockMooring[dock].position;
                Vector3 end = Vector3.Lerp(start, vesselMooring[ship].position, progress);
                Vector3 previous = start;
                for (int segment = 0; segment < MooringSegments; segment++)
                {
                    float t = (segment + 1f) / MooringSegments;
                    Vector3 next = Vector3.Lerp(start, end, t) -
                        Vector3.up * (Mathf.Sin(t * Mathf.PI) * .18f * progress);
                    SetSegment(mooringRopes[line, segment], previous, next);
                    previous = next;
                }
            }
        }

        private static void SetSegment(Transform segment, Vector3 start, Vector3 end)
        {
            Vector3 direction = end - start;
            float length = direction.magnitude;
            segment.gameObject.SetActive(length > .005f);
            if (length <= .005f) return;
            segment.SetPositionAndRotation(start, Quaternion.LookRotation(direction, Vector3.up));
            segment.localScale = new Vector3(1f, 1f, length);
        }

        private static float Ease(float progress) => Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(progress));
    }
}
