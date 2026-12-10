using UnityEngine;

namespace BarPromenade
{
    // Each driver keeps its own wait. A predicted pedestrian can cause braking,
    // but only the current body can initiate a shove.
    internal sealed class CityRoadContact
    {
        private const float YieldSeconds = 1.25f;
        private const float CreepTravel = .14f;
        private float waited;
        private int nearestSlot, waitingFor;
        private Vector3 nearestFeet, waitPosition, waitSide;
        private float nearestTravel = float.PositiveInfinity;
        private bool sawWalker;
        private float nextAttempt;
        internal bool Creeping => waited >= YieldSeconds;

        internal void Begin(float delta, float speed, bool roadOpen)
        {
            if (!roadOpen || !sawWalker) Reset();
            else
            {
                // Give a crossing walker time while they make lateral progress.
                // A different pedestrian gets their own initial wait.
                if (nearestSlot != waitingFor || Vector3.Dot(nearestFeet - waitPosition, waitSide) > .25f)
                {
                    waited = 0f;
                    waitPosition = nearestFeet;
                    waitingFor = nearestSlot;
                }
                if (speed < .2f || Creeping) waited = Mathf.Min(YieldSeconds, waited + delta);
            }
            nearestTravel = float.PositiveInfinity;
            nextAttempt = Mathf.Max(0f, nextAttempt - delta);
            sawWalker = false;
        }

        internal void Reset()
        {
            waitingFor = int.MinValue;
            nearestTravel = float.PositiveInfinity;
            waited = nextAttempt = 0f;
            sawWalker = false;
        }

        internal float Travel(CityGameRoot city, Transform driver, Bounds bounds,
            CityRoadObstacleProbe.SamplePath path, Vector3 feet, float radius, int slot, float normalTravel)
        {
            sawWalker = true;
            if (normalTravel < nearestTravel)
            {
                nearestTravel = normalTravel;
                nearestFeet = feet;
                nearestSlot = slot;
                waitSide = driver.right * (Vector3.Dot(feet - driver.position, driver.right) < 0f ? -1f : 1f);
            }
            if (!Creeping || city?.Pedestrians?.VehicleTraffic == null) return normalTravel;
            // Refine the coarse traffic forecast over just the next creep step.
            // This checks the turning tail as well as the front bumper.
            for (int i = 0; i <= 4; i++)
            {
                float ahead = i * CreepTravel / 4f;
                path(ahead, out var point, out var forward);
                var hull = new CityTrafficHull(point, Quaternion.LookRotation(forward), bounds);
                if (!hull.ContainsCapsule(feet, radius + .055f)) continue;
                if (i <= 1 && nextAttempt <= 0f)
                {
                    if (TryDisplace(city, driver, hull, feet, radius, slot))
                        nextAttempt = .08f;
                    else nextAttempt = .24f;
                }
                return Mathf.Max(0f, ahead - CreepTravel / 4f);
            }
            return CreepTravel;
        }

        // -1 is the hero, nonnegative indices are residents, lower values are ambient slots.
        private static bool TryDisplace(CityGameRoot city, Transform driver, CityTrafficHull hull,
            Vector3 feet, float radius, int slot)
        {
            var street = city.Pedestrians;
            var traffic = street.VehicleTraffic;
            var resident = slot >= 0 ? street.Actors[slot] : null;
            var body = slot < -1 ? street.AmbientStreet.GetWalkerBody(-2 - slot) : resident?.Presentation;
            if (slot != -1 && (body == null || body.IsInBus || body.IsSeated || body.RoadContact.Active ||
                resident != null && (resident.IsAttachedToVehicle || resident.IsPersonalSpaceReacting))) return false;
            var motor = city.Player.Motor;
            if (slot == -1 && (city.BusRide != null && city.BusRide.State != CityBusRideState.Outside || !motor.InputEnabled || motor.ExternalPushActive || motor.InteractionPoseMoveActive))
                return false;
            Transform owner = slot == -1 ? motor.transform : resident != null ? resident.transform : body.transform;
            var right = hull.Rotation * Vector3.right;
            if (Vector3.Dot(feet - hull.Centre, right) < 0f) right = -right;
            if (!traffic.TryContactExit(owner, driver, city.PlayerWalkableArea, feet, right, radius, out var exit))
                return false;
            if (slot == -1)
            {
                if (!motor.TryRoadPush(exit, traffic, city.IntoxicationStatus)) return false;
            }
            else body.RoadContact.Start(feet, exit, owner, traffic, city.PlayerWalkableArea, driver);
            traffic.ReserveExit(owner, exit, radius);
            return true;
        }
    }

    // The interrupted route stays with its normal owner throughout the excursion.
    internal struct CityWalkerRoadContact
    {
        private Transform owner, sourceVehicle;
        private CityPedestrianVehicleTraffic traffic;
        private IWalkableArea ground;
        private Vector3 origin, exit;
        private float elapsed, stalled;
        private bool returning;
        internal bool Active => owner != null;
        internal Vector3 Origin => origin;

        internal void Start(Vector3 from, Vector3 to, Transform root, CityPedestrianVehicleTraffic vehicles,
            IWalkableArea surface, Transform driver = null)
        {
            sourceVehicle = driver;
            origin = from;
            exit = to;
            owner = root;
            ground = surface;
            traffic = vehicles;
        }

        internal bool Advance(float dt, float radius, CityPedestrianPresentation body, CharacterController controller = null)
        {
            if (!Active) return false;
            var feet = owner.position;
            elapsed += dt;
            Vector3 side = Vector3.ProjectOnPlane(exit - origin, Vector3.up);
            bool fell = side.sqrMagnitude > .85f * .85f;
            float weight = fell ? Mathf.SmoothStep(0f, 1f, elapsed / .4f) *
                (1f - Mathf.SmoothStep(0f, 1f, (elapsed - .85f) / .65f)) : 0f;
            returning = elapsed >= (fell ? 1.5f : .35f) && !traffic.Blocks(origin, radius) &&
                !traffic.BlocksEscapeSegment(feet, origin, radius);
            Vector3 target = returning ? origin : exit;
            Vector3 desired = Vector3.MoveTowards(feet, target, dt * (returning ? 1.3f : 3.8f));
            desired = ground.Constrain(feet, desired, radius);
            if (returning && traffic.Blocks(desired, radius)) desired = feet;
            if (!traffic.BlocksEscapeSegment(feet, desired, radius, returning ? null : sourceVehicle) &&
                traffic.FreeContactStep(owner, feet, desired, radius, returning ? null : sourceVehicle))
            {
                if (controller != null && controller.enabled) controller.Move(desired - feet);
                else owner.position = desired;
            }
            Vector3 moved = owner.position - feet;
            bool moving = moved.sqrMagnitude > .000001f;
            stalled = !moving && !returning && (target - feet).sqrMagnitude > .04f ? stalled + dt : 0f;
            if (stalled >= .4f)
            {
                stalled = 0f;
                if (traffic.TryContactExit(owner, sourceVehicle, ground, feet, side, radius, out var alternate))
                {
                    exit = alternate;
                    traffic.ReserveExit(owner, exit, radius);
                }
            }
            body.AdvanceTravelled(dt, moving, moved);
            if (fell) body.SampleRoadFall(side.normalized, weight);
            if (returning && Vector3.ProjectOnPlane(owner.position - origin, Vector3.up).sqrMagnitude < .025f * .025f)
                Clear();
            return true;
        }

        internal void Clear()
        {
            if (owner != null) traffic?.ReleaseExit(owner);
            this = default;
        }
    }
}
