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
        private int assignedDay = -1;
        private bool attached, recovering, awaitingClear, aligning, gripRequested;
        private Vector3 contact, velocity, sway;
        private Quaternion cargoRotation;
        private float yaw, radius, height, hoistDemand;
        private const float ContactTolerance = .025f;
        private const float ClearHeight = 6.9f;
        private const float HatchLoweringRadius = .55f;
        private const float AssistRadius = 1.2f;
        private const float HoistSpeed = 3.3f;

        internal bool DrivesHook { get; private set; }
        internal event Action<long, int> LandedOnTrolley;
        internal Vector3 Contact => contact + sway;
        internal float HoistLever { get; private set; }
        internal float SlewLever { get; private set; }
        internal float DriveGain { get; private set; }
        internal bool Attached => attached;
        internal Quaternion LoadRotation => cargoRotation;
        private Vector3 Centre => port.CraneBases[1].position;
        private Vector3 GripTarget => attached ? port.EastDrop : port.PickupContact(1);
        private bool InReach(Vector3 target) => FlatDistance(Contact, target) <= AssistRadius;
        private static ref PortShift Shift => ref CityFishSupplySession.Shift;
        private static double Now => CityFishSupplySession.ShiftSeconds;
        private bool Unloading => port.Snapshot.Stage == CityPortCycleStage.Unload;
        private bool CartReady => Unloading && Shift.CartReady(Now);
        private bool CanPick => Unloading && Shift.CanTake(Now);
        internal static bool ShiftOpen => GameSessionState.IsGameTimeRunning &&
            CityPortCycle.IsPlayerShiftOpen(GameSessionState.GameTimeOfDayMinutes) &&
            !Shift.Finished(Now) && (Now < 0 || Shift.CanTake(Now) || Shift.Reserved);
        private bool HasCurrentShift => assigned && assignedDay == GameSessionState.GameDayIndex && ShiftOpen;

        public string PromptKey
        {
            get
            {
                if (!rig) return "interaction.port_crane";
                if (!DrivesHook) return "interaction.port_crane_wait";
                if (awaitingClear) return "interaction.port_crane_clear";
                if (!attached && !CanPick) return "interaction.port_crane_wait";
                if (!GameInputDevice.UsingGamepad)
                {
                    if (aligning) return "interaction.port_crane_lowering";
                    Vector3 target = GripTarget;
                    if (radius > FlatDistance(Centre, target) + AssistRadius) return "interaction.port_crane_shorten";
                    if (!InReach(target)) return attached ? "interaction.port_crane_align" : "interaction.port_crane_loop";
                }
                if (attached && !CartReady) return "interaction.port_crane_cart";
                if (attached) return HasCurrentShift ? "interaction.port_crane_land" : "interaction.port_crane_last";
                return "interaction.port_crane_pick";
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
            Shift.Joined = true;
            assignedDay = GameSessionState.GameDayIndex;
        }

        public bool CanInteract(PlayerInteractor hero) =>
            isActiveAndEnabled && hero && hero.InputEnabled &&
            !SceneTransitionService.IsTransitioning && !BarMinigameModalLock.IsAnyLocked &&
            (rig ? hero == operatorHero && rig.Phase == PlayerAnimatedInteractionPhase.Looping :
             hero == assigned && HasCurrentShift && port.IsCalendarDriven && !DrivesHook &&
             hero.GetComponent<PlayerAnimatedInteractionController>() is { IsActive: false });

        public void Interact(PlayerInteractor hero)
        {
            if (!CanInteract(hero)) return;
            if (!rig) BeginControls(hero);
            else if (GameInputDevice.UsingGamepad) LeaveControls();
            else gripRequested = true;
        }

        private void TakeHook()
        {
            DrivesHook = true;
            recovering = attached = false;
            velocity = sway = Vector3.zero;
            SetContact(port.EastPark);
        }

        private void SetContact(Vector3 value)
        {
            contact = value;
            Vector3 offset = value - Centre;
            yaw = Mathf.Acos(Mathf.Clamp(offset.z / Mathf.Max(.001f, new Vector2(offset.x, offset.z).magnitude), -1f, 1f)) * Mathf.Rad2Deg;
            radius = new Vector2(offset.x, offset.z).magnitude;
            height = value.y;
        }

        private void Update()
        {
            if (!rig && !DrivesHook) return;
            if (rig && (!rig.isActiveAndEnabled || !rig.IsActive || SceneTransitionService.IsTransitioning))
                CancelControls();
            if (GameTimeScaleRuntime.IsPaused || PauseMenuController.IsAnyPaused || !GameSessionState.IsGameTimeRunning) return;
            if (rig && !leaving && (exitQueued || !HasCurrentShift || !port.IsCalendarDriven ||
                GameInput.WasPressed(GameInputAction.PuzzleExit, GameInputContext.Contextual)))
                LeaveControls();
            if (rig && rig.Phase == PlayerAnimatedInteractionPhase.Looping && !DrivesHook && !leaving)
                TakeHook();
            if (!DrivesHook) return;
            if (assignedDay != GameSessionState.GameDayIndex || !port.IsCalendarDriven ||
                port.Snapshot.Stage > CityPortCycleStage.Unload && Now >= 0)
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
                // A held direction into the stop is harmless. Reversing or trimming takes over.
                bool overrideAim = axes.y != 0f || wheel != 0f || (attached ? axes.x < 0f : axes.x > 0f);
                if (!aligning && (grip || gripRequested)) TryGrip();
                gripRequested = false;
                if (aligning && !overrideAim) AlignHook(dt);
                else
                {
                    aligning = false;
                    MoveHook(axes, wheel, dt);
                }
            }
        }

        internal void MoveHook(Vector2 axes, float wheel, float dt)
        {
            if (!DrivesHook || recovering || dt <= 0f) return;
            Vector3 from = contact;
            float clear = port.Plan.Origin.y + ClearHeight;
            // Hold the outbound control to hoist first. Releasing it also stops the hoist.
            bool clearing = awaitingClear || height < clear && (yaw < 90f ? axes.x > 0f : axes.x < 0f);
            if (clearing) axes = Vector2.zero;
            // The two jibs turn outboard, never through each other's working sector.
            float nextYaw = Mathf.Clamp(yaw + axes.x * 42f * dt, 0f, 180f);
            float nextRadius = Mathf.Clamp(radius + axes.y * 2.3f * dt, 3.5f, 7.4f);
            Vector3 planar = Centre + Quaternion.Euler(0, nextYaw, 0) * Vector3.forward * nextRadius;
            Vector3 pick = port.PickupContact(1);
            Vector3 drop = port.EastDrop;
            bool overHold = (attached || CanPick) && FlatDistance(planar, pick) < HatchLoweringRadius;
            bool overCart = (CartReady || awaitingClear) && FlatDistance(planar, drop) < .6f;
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
                overHold = (attached || CanPick) && FlatDistance(contact, pick) < HatchLoweringRadius;
                overCart = (CartReady || awaitingClear) && FlatDistance(contact, drop) < .6f;
                floor = overHold ? pick.y : overCart ? drop.y : clear;
            }
            float top = Centre.y + CityPortPlan.PivotHeight + Mathf.Sqrt(CityPortPlan.BoomLength * CityPortPlan.BoomLength - radius * radius) - .78f;
            if (clearing)
            {
                hoistDemand = 0f;
                height = Mathf.MoveTowards(height, clear, dt * HoistSpeed);
                if (height >= clear) awaitingClear = false;
            }
            else
            {
                // Reverse immediately even after a long scroll.
                if (wheel * hoistDemand < 0f) hoistDemand = 0f;
                hoistDemand = Mathf.Clamp(hoistDemand + wheel * .55f, -10f, 10f);
                float lift = Mathf.Clamp(hoistDemand, -HoistSpeed * dt, HoistSpeed * dt);
                height = Mathf.Clamp(height + lift, floor, top);
                hoistDemand = Mathf.Abs(height - from.y - lift) > .01f ? 0f : hoistDemand - lift;
            }
            contact.y = height;
            UpdateMotion(from, axes, dt);
        }

        private void UpdateMotion(Vector3 from, Vector2 axes, float dt)
        {
            Vector3 motion = (contact - from) / dt;
            Vector3 goal = attached ? Vector3.ClampMagnitude(-Vector3.ProjectOnPlane(motion, Vector3.up) * .032f, .085f) : Vector3.zero;
            sway = Vector3.SmoothDamp(sway, goal, ref velocity, .19f, 1f, dt);
            HoistLever = Mathf.Clamp(motion.y / HoistSpeed, -1f, 1f);
            SlewLever = axes.x != 0f ? axes.x : axes.y;
            DriveGain = Mathf.Clamp01(motion.magnitude / 1.2f);
            if (attached) cargoRotation = Quaternion.RotateTowards(cargoRotation, port.EastTrolley.rotation, dt * 75f);
        }

        internal bool TryGrip()
        {
            if (!DrivesHook || awaitingClear ||
                (!attached && !recovering && !HasCurrentShift)) return false;
            if (attached ? !CartReady : !CanPick) return false;
            Vector3 target = GripTarget;
            if (!InReach(target)) return false;
            if (Vector3.Distance(Contact, target) <= ContactTolerance)
                CompleteGrip(target);
            else
            {
                if (recovering) return false;
                aligning = true;
                hoistDemand = 0f;
            }
            return true;
        }

        private void AlignHook(float dt)
        {
            if (dt <= 0f) return;
            if (!HasCurrentShift || (attached ? !CartReady : !CanPick))
            {
                aligning = false;
                return;
            }

            // Centre above the opening before lowering. Only the physical contact earns a delivery.
            Vector3 target = GripTarget;
            Vector3 from = contact;
            float horizontal = FlatDistance(from, target);
            float clear = port.Plan.Origin.y + ClearHeight;
            Vector3 destination = horizontal <= ContactTolerance ? target :
                horizontal >= HatchLoweringRadius && from.y < clear
                    ? new Vector3(from.x, clear, from.z)
                    : new Vector3(target.x, from.y, target.z);
            SetContact(Vector3.MoveTowards(from, destination, HoistSpeed * dt));
            UpdateMotion(from, Vector2.zero, dt);
            if (Vector3.Distance(Contact, target) <= ContactTolerance)
                CompleteGrip(target);
        }

        private void CompleteGrip(Vector3 target)
        {
            RetroAudio.PlayAt(RetroSfxId.HookLock, target);
            SetContact(target);
            aligning = false;
            sway = velocity = Vector3.zero;
            hoistDemand = 0f;
            if (!attached)
            {
                if (!Shift.TryReserve(Now)) return;
                attached = true;
                cargoRotation = port.Vessel.rotation;
            }
            else
            {
                if (!Shift.TryLand(Now, !recovering && HasCurrentShift)) return;
                attached = false;
                awaitingClear = true;
                LandedOnTrolley?.Invoke(assignedDay, Shift.East - 1);
                if (!Shift.CanTake(Now) && rig) LeaveControls();
            }
        }

        private static float FlatDistance(Vector3 a, Vector3 b)
        {
            float x = a.x - b.x, z = a.z - b.z;
            return Mathf.Sqrt(x * x + z * z);
        }

        // Clear a released load or finish a suspended one without crediting
        // an automatic delivery to the departing player.
        private void RecoverHook(float dt)
        {
            Vector3 destination = attached ? port.EastDrop : port.EastPark;
            float clear = port.Plan.Origin.y + ClearHeight;
            if (FlatDistance(contact, destination) > .03f)
            {
                if (contact.y < clear - .02f) destination = new Vector3(contact.x, clear, contact.z);
                else
                {
                    float nextYaw = Mathf.MoveTowards(yaw, attached ? 180f : 0f, 42f * dt);
                    float nextRadius = Mathf.MoveTowards(radius, FlatDistance(destination, Centre), 2.3f * dt);
                    destination = Centre + Quaternion.Euler(0f, nextYaw, 0f) * Vector3.forward * nextRadius;
                    destination.y = clear;
                }
            }
            else if (attached && !CartReady) destination.y = clear;
            SetContact(Vector3.MoveTowards(contact, destination, 3.5f * dt));
            sway = Vector3.MoveTowards(sway, Vector3.zero, dt);
            if (attached)
            {
                cargoRotation = Quaternion.RotateTowards(cargoRotation, port.EastTrolley.rotation, dt * 75f);
                if (CartReady && Vector3.Distance(Contact, port.EastDrop) < .025f) TryGrip();
            }
            else if (Vector3.Distance(contact, port.EastPark) < .025f) ResetHook();
        }

        private void ResetHook()
        {
            if (attached && assignedDay == GameSessionState.GameDayIndex) Shift.Abandon();
            DrivesHook = recovering = attached = awaitingClear = aligning = gripRequested = false;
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
