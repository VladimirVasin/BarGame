using System;
using UnityEngine;

namespace BarPromenade
{
    /// <summary>The existing dock visit owns the batch. This station owns the hook only between
    /// taking the controls and handing the same physical cage back to the trolley.</summary>
    [DefaultExecutionOrder(360)]
    public sealed partial class CityPortCraneStation : MonoBehaviour, IInteractable
    {
        private CityPortController port;
        private PlayerInteractor assigned;
        private long batch;
        private int unit, released = -1, assignedDay = -1;
        private bool attached, recovering, awaitingClear, aligningPickup;
        private Vector3 contact, velocity, sway;
        private Quaternion cargoRotation;
        private float yaw, radius, height, hoistDemand;
        private const float GripRadius = .34f, GripHeight = .25f;
        private const float ClearHeight = 4.65f;
        private const float HatchLoweringRadius = .55f;
        private const float PickupAssistRadius = 1.2f;
        private const float PickupAssistHeadroom = .75f;

        internal bool DrivesHook { get; private set; }
        internal bool OperatorRelieved => (rig && rig.IsActive) ||
            (departingHero && (departingHero.transform.position - transform.position).sqrMagnitude < .85f * .85f);
        internal event Action<long, int> LandedOnTrolley;
        internal Vector3 Contact => contact + sway;
        internal float HoistLever { get; private set; }
        internal float SlewLever { get; private set; }
        internal float DriveGain { get; private set; }
        internal bool Attached => attached;
        internal int ReleasedUnit => released;
        private Vector3 Centre => port.CraneBases[0].position;
        private bool Unloading => port.Snapshot.Stage == CityPortCycleStage.Unload;
        private bool CartReady => Unloading && port.Snapshot.CargoIndex == unit &&
            port.Snapshot.SecondsInCargo < CityPortCycle.UnhookedAtSeconds;
        private bool CanPick => Unloading && unit < CityPortCycle.CargoCount &&
            unit <= port.Snapshot.CargoIndex + (port.Snapshot.SecondsInCargo >= CityPortCycle.LandedAtSeconds || released == port.Snapshot.CargoIndex ? 1 : 0);

        internal static bool ShiftOpen => GameSessionState.IsGameTimeRunning &&
            CityPortCycle.IsPlayerShiftOpen(GameSessionState.GameTimeOfDayMinutes);
        private bool HasCurrentShift => assigned && assignedDay == GameSessionState.GameDayIndex && ShiftOpen;
        private bool ScheduledHandover => port.IsCalendarDriven &&
            GameSessionState.GameTimeOfDayMinutes >= CityPortCycle.ManualHandoverMinute;
        private bool AutomaticLiftInAir => Unloading && port.Snapshot.SecondsInCargo >= CityPortCycle.HookedAtSeconds &&
            port.Snapshot.SecondsInCargo < CityPortCycle.UnhookedAtSeconds;

        public string PromptKey
        {
            get
            {
                if (!rig) return AutomaticLiftInAir ? "interaction.port_crane_busy" : "interaction.port_crane";
                if (!DrivesHook) return "interaction.port_crane_wait";
                if (awaitingClear) return "interaction.port_crane_clear";
                if (attached) return HasCurrentShift ? "interaction.port_crane_land" : "interaction.port_crane_last";
                return CanPick ? "interaction.port_crane_pick" : "interaction.port_crane_wait";
            }
        }
        public Vector3 InteractionPosition => transform.position + Vector3.up * .9f;

        internal static CityPortCraneStation Build(CityPortController owner, Transform dock)
        {
            var station = dock.gameObject.AddComponent<CityPortCraneStation>();
            station.port = owner;
            // Imported anchors can have an FBX unit scale. Keep the discovery volume in world metres.
            var trigger = dock.gameObject.AddComponent<SphereCollider>();
            trigger.isTrigger = true;
            trigger.radius = .8f / dock.lossyScale.x;
            trigger.center = dock.InverseTransformVector(Vector3.up * .8f);
            return station;
        }

        internal void OfferTo(PlayerInteractor hero)
        {
            if (!hero || !ShiftOpen) return;
            assigned = hero;
            assignedDay = GameSessionState.GameDayIndex;
        }

        public bool CanInteract(PlayerInteractor hero) =>
            isActiveAndEnabled && hero && hero.InputEnabled &&
            !SceneTransitionService.IsTransitioning && !BarMinigameModalLock.IsAnyLocked &&
            (rig ? hero == operatorHero && rig.Phase == PlayerAnimatedInteractionPhase.Looping :
             hero == assigned && HasCurrentShift && !ScheduledHandover && !DrivesHook &&
             hero.GetComponent<PlayerAnimatedInteractionController>() is { IsActive: false });

        public void Interact(PlayerInteractor hero)
        {
            if (!CanInteract(hero)) return;
            if (rig) LeaveControls();
            else if (!AutomaticLiftInAir) BeginControls(hero);
        }

        // PortEventTime includes the FIFO warehouse-door waits. Clamp the shared supply
        // clock before logical landing, even when a long frame would cross the whole trip.
        private bool GatesSupply => DrivesHook && (awaitingClear || unit < CityPortCycle.CargoCount);
        private double LocalLimit => CityPortCycle.UnloadStartSeconds +
            (awaitingClear ? released : unit) * CityPortCycle.CargoDurationSeconds +
            (awaitingClear ? CityPortCycle.UnhookedAtSeconds : CityPortCycle.LandedAtSeconds) - .001d;
        internal double PortTimeLimit => GatesSupply
            ? batch * CityPortCycle.CycleDurationSeconds + LocalLimit : double.PositiveInfinity;
        internal double SupplyTimeLimit(CityFishSupplyCycle cycle) =>
            GatesSupply ? cycle.PortEventTime(LocalLimit, batch) : double.PositiveInfinity;

        private void TakeHook()
        {
            var state = port.Snapshot;
            if (state.Stage > CityPortCycleStage.Unload) return;
            int next = 0;
            if (Unloading)
            {
                // Let an NPC finish a lift already in the air.
                if (AutomaticLiftInAir) return;
                next = state.CargoIndex + (state.SecondsInCargo >= CityPortCycle.UnhookedAtSeconds ? 1 : 0);
            }
            if (next >= CityPortCycle.CargoCount) return;
            batch = state.CycleIndex;
            unit = next;
            released = -1;
            DrivesHook = true;
            recovering = attached = false;
            velocity = sway = Vector3.zero;
            SetContact(port.AutomaticHook);
        }

        private void SetContact(Vector3 value)
        {
            contact = value;
            Vector3 offset = value - Centre;
            yaw = Mathf.Atan2(offset.x, offset.z) * Mathf.Rad2Deg;
            radius = new Vector2(offset.x, offset.z).magnitude;
            height = value.y;
        }

        private void Update()
        {
            if (!rig && !DrivesHook) return;
            if (rig && (!rig.isActiveAndEnabled || !rig.IsActive || SceneTransitionService.IsTransitioning))
                CancelControls();
            if (GameTimeScaleRuntime.IsPaused || PauseMenuController.IsAnyPaused || !GameSessionState.IsGameTimeRunning) return;
            if (rig && !leaving && (ScheduledHandover || !HasCurrentShift && !attached))
            {
                operatorHero.ShowFeedback(ScheduledHandover ? "interaction.port_crane_handover" : "interaction.port_crane_hours", 3f);
                LeaveControls();
            }
            if (rig && GameInput.WasPressed(GameInputAction.PuzzleExit, GameInputContext.Contextual)) LeaveControls();
            if (rig && rig.Phase == PlayerAnimatedInteractionPhase.Looping && !recovering && !DrivesHook)
                TakeHook();
            if (!DrivesHook) return;
            if (port.Snapshot.CycleIndex != batch || port.Snapshot.Stage > CityPortCycleStage.Unload)
            {
                ResetHook();
                if (rig) LeaveControls();
                return;
            }
            float dt = Mathf.Min(Time.deltaTime, .12f);
            if (recovering) RecoverHook(dt);
            else if (rig && rig.Phase == PlayerAnimatedInteractionPhase.Looping)
            {
                GameInput.ReadDockCrane(dt, out Vector2 axes, out float wheel, out bool grip);
                if (aligningPickup && axes == Vector2.zero && wheel == 0f)
                    AlignPickup(dt);
                else
                {
                    aligningPickup = false;
                    MoveHook(axes, wheel, dt);
                }
                if (grip && !TryGrip())
                    operatorHero.ShowFeedback(attached ? CartReady ? "interaction.port_crane_align" : "interaction.port_crane_cart" :
                        CanPick ? "interaction.port_crane_loop" : "interaction.port_crane_wait", 1.2f);
            }
        }

        internal void MoveHook(Vector2 axes, float wheel, float dt)
        {
            if (!DrivesHook || recovering || dt <= 0f) return;
            Vector3 from = contact;
            float nextYaw = yaw + axes.x * 42f * dt;
            float nextRadius = Mathf.Clamp(radius + axes.y * 2.3f * dt, 2.65f, 7.4f);
            Vector3 planar = Centre + Quaternion.Euler(0, nextYaw, 0) * Vector3.forward * nextRadius;
            Vector3 pick = unit < CityPortCycle.CargoCount ? port.PickupContact(unit) : contact;
            Vector3 drop = port.DropContact(Mathf.Min(unit, CityPortCycle.CargoCount - 1));
            bool overHold = CanPick && FlatDistance(planar, pick) < HatchLoweringRadius;
            bool overCart = (CartReady || awaitingClear) && FlatDistance(planar, drop) < .6f;
            float clear = port.Plan.Origin.y + ClearHeight;
            float floor = overHold ? pick.y : overCart ? drop.y : clear;
            // A low cage cannot be dragged sideways through the hatch coaming.
            if (height >= floor - .015f)
            {
                yaw = nextYaw;
                radius = nextRadius;
                contact.x = planar.x;
                contact.z = planar.z;
            }
            else
            {
                overHold = CanPick && FlatDistance(contact, pick) < HatchLoweringRadius;
                overCart = (CartReady || awaitingClear) && FlatDistance(contact, drop) < .6f;
                floor = overHold ? pick.y : overCart ? drop.y : clear;
            }
            float top = Centre.y + 4f + Mathf.Sqrt(CityPortPlan.BoomLength * CityPortPlan.BoomLength - radius * radius) - .78f;
            hoistDemand = Mathf.Clamp(hoistDemand + wheel * .55f, -10f, 10f);
            float lift = Mathf.Clamp(hoistDemand, -3.3f * dt, 3.3f * dt);
            height = Mathf.Clamp(height + lift, floor, top);
            contact.y = height;
            if (awaitingClear && height >= drop.y + .65f) awaitingClear = false;
            hoistDemand = Mathf.Abs(height - from.y - lift) > .01f ? 0f : hoistDemand - lift;
            Vector3 motion = (contact - from) / dt;
            Vector3 goal = attached ? Vector3.ClampMagnitude(-Vector3.ProjectOnPlane(motion, Vector3.up) * .032f, .085f) : Vector3.zero;
            sway = Vector3.SmoothDamp(sway, goal, ref velocity, .19f, 1f, dt);
            HoistLever = Mathf.Clamp(motion.y / 3.3f, -1f, 1f);
            SlewLever = axes.x != 0f ? axes.x : axes.y;
            DriveGain = Mathf.Clamp01(motion.magnitude / 1.2f);
            if (attached) cargoRotation = Quaternion.RotateTowards(cargoRotation, port.Trolley.rotation, dt * 75f);
        }

        internal bool TryGrip()
        {
            if (!DrivesHook || awaitingClear || unit >= CityPortCycle.CargoCount ||
                (!attached && !recovering && !HasCurrentShift)) return false;
            if (attached ? !CartReady : !CanPick) return false;
            Vector3 target = attached ? port.DropContact(unit) : port.PickupContact(unit);
            float horizontal = FlatDistance(Contact, target);
            if (horizontal <= GripRadius && Mathf.Abs(Contact.y - target.y) <= GripHeight)
            {
                CompleteGrip(target);
                return true;
            }

            // The click can pick up from just above the hatch. Align the empty hook
            // clear of the coaming before lowering onto the actual lifting loop.
            if (attached || recovering || horizontal > PickupAssistRadius ||
                Contact.y > Mathf.Max(port.Plan.Origin.y + ClearHeight, target.y) + PickupAssistHeadroom)
                return false;
            aligningPickup = true;
            hoistDemand = 0f;
            return true;
        }

        private void AlignPickup(float dt)
        {
            if (!CanPick || !HasCurrentShift)
            {
                aligningPickup = false;
                return;
            }
            Vector3 target = port.PickupContact(unit);
            Vector3 from = contact;
            float horizontal = FlatDistance(from, target);
            float clear = port.Plan.Origin.y + ClearHeight;
            Vector3 destination = horizontal <= .025f ? target :
                horizontal >= HatchLoweringRadius && from.y < clear
                    ? new Vector3(from.x, clear, from.z)
                    : new Vector3(target.x, from.y, target.z);
            SetContact(Vector3.MoveTowards(from, destination, 3.3f * dt));
            if (dt > 0f)
            {
                HoistLever = Mathf.Clamp((contact.y - from.y) / (3.3f * dt), -1f, 1f);
                SlewLever = 0f;
                DriveGain = contact != from ? 1f : 0f;
            }
            if ((contact - target).sqrMagnitude <= .025f * .025f)
                CompleteGrip(target);
        }

        private void CompleteGrip(Vector3 target)
        {
            RetroAudio.PlayAt(RetroSfxId.HookLock, target);
            SetContact(target);
            aligningPickup = false;
            sway = velocity = Vector3.zero;
            hoistDemand = 0f;
            if (!attached)
            {
                attached = true;
                cargoRotation = port.Vessel.rotation;
            }
            else
            {
                attached = false;
                released = unit++;
                awaitingClear = true;
                LandedOnTrolley?.Invoke(batch, released);
                if (unit == CityPortCycle.CargoCount || !HasCurrentShift)
                {
                    recovering = true;
                    assigned = null;
                    if (rig) LeaveControls();
                }
            }
        }

        private static float FlatDistance(Vector3 a, Vector3 b)
        {
            float x = a.x - b.x, z = a.z - b.z;
            return Mathf.Sqrt(x * x + z * z);
        }

        internal bool TryPoseCargo(int index, out Vector3 lift, out Quaternion rotation)
        {
            lift = default;
            rotation = Quaternion.identity;
            if (!DrivesHook || port.Snapshot.CycleIndex != batch) return false;
            if (index == released && Unloading && index == port.Snapshot.CargoIndex &&
                port.Snapshot.SecondsInCargo < CityPortCycle.LandedAtSeconds)
            {
                lift = port.DropContact(index);
                rotation = port.Trolley.rotation;
                return true;
            }
            if (index != unit || !Unloading) return false;
            lift = attached ? Contact : port.PickupContact(index);
            rotation = attached ? cargoRotation : port.Vessel.rotation;
            return true;
        }

        // The relief operator finishes an interrupted lift from its actual pose.
        // Only an empty hook may merge back onto the autonomous choreography.
        private void RecoverHook(float dt)
        {
            if (awaitingClear)
            {
                Vector3 clear = port.DropContact(released) + Vector3.up * .72f;
                SetContact(Vector3.MoveTowards(contact, clear, 3f * dt));
                awaitingClear = contact.y < clear.y - .03f;
                HoistLever = DriveGain = 1f;
                return;
            }
            bool mustFinish = attached || (Unloading && unit == port.Snapshot.CargoIndex &&
                port.Snapshot.SecondsInCargo >= CityPortCycle.HookedAtSeconds);
            Vector3 destination;
            Vector3 previous = contact;
            if (mustFinish && unit < CityPortCycle.CargoCount)
            {
                destination = attached ? port.DropContact(unit) : port.PickupContact(unit);
                if (FlatDistance(contact, destination) > .03f)
                {
                    float cruise = port.Plan.Origin.y + ClearHeight + 1f;
                    if (contact.y < cruise - .02f) destination = new Vector3(contact.x, cruise, contact.z);
                    else
                    {
                        Vector3 offset = Vector3.ProjectOnPlane(destination - Centre, Vector3.up);
                        float nextYaw = Mathf.MoveTowardsAngle(yaw, Mathf.Atan2(offset.x, offset.z) * Mathf.Rad2Deg, 42f * dt);
                        float nextRadius = Mathf.MoveTowards(radius, offset.magnitude, 2.3f * dt);
                        destination = Centre + Quaternion.Euler(0f, nextYaw, 0f) * Vector3.forward * nextRadius;
                        destination.y = cruise;
                    }
                }
                else if (attached && !CartReady) destination.y = port.Plan.Origin.y + ClearHeight + 1f;
            }
            else destination = port.AutomaticHook;
            SetContact(Vector3.MoveTowards(contact, destination, 3.5f * dt));
            sway = Vector3.MoveTowards(sway, Vector3.zero, dt);
            if (attached) cargoRotation = Quaternion.RotateTowards(cargoRotation, port.Trolley.rotation, dt * 75f);
            DriveGain = Vector3.Distance(previous, contact) > .001f ? 1f : 0f;
            if (mustFinish) TryGrip();
            else if (Vector3.Distance(contact, destination) < .025f &&
                (released < 0 || port.Snapshot.CargoIndex != released ||
                 port.Snapshot.SecondsInCargo >= CityPortCycle.UnhookedAtSeconds))
                ResetHook();
        }

        private void ResetHook()
        {
            DrivesHook = recovering = attached = awaitingClear = aligningPickup = false;
            released = -1;
            hoistDemand = DriveGain = HoistLever = SlewLever = 0f;
        }

        private void OnDisable()
        {
            CancelControls();
            assigned = null;
            ResetHook();
        }
    }
}
