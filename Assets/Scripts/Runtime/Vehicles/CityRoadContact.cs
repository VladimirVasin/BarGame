using UnityEngine;

namespace BarPromenade
{
    internal readonly struct CityBumperImpact
    {
        internal const float CatchStepSeconds = .26f;
        internal readonly Vector3 Direction;
        internal readonly bool Knockdown;

        internal CityBumperImpact(CityTrafficHull hull, Vector3 feet, float radius, float speed)
        {
            var local = Quaternion.Inverse(hull.Rotation) * (feet - hull.Centre);
            var size = hull.LocalBounds.extents;
            float across = Mathf.Abs(local.x) / Mathf.Max(.1f, size.x);
            bool front = local.z >= size.z - radius;
            Vector3 outward = local.x >= 0f ? Vector3.right : Vector3.left;
            float corner = Mathf.InverseLerp(.48f, .95f, across);
            Vector3 normal = front ? Vector3.Lerp(Vector3.forward, outward, corner * .78f) : outward;
            Direction = Vector3.ProjectOnPlane(hull.Rotation * normal, Vector3.up).normalized;
            Knockdown = front && across < Mathf.Lerp(.48f, .84f, Mathf.Clamp01(speed / 2f));
        }
    }

    // Each driver keeps its own wait. A predicted pedestrian can cause braking,
    // but only the current body can initiate a shove.
    internal sealed class CityRoadContact
    {
        private const float YieldSeconds = 7f;
        private const float CreepTravel = .14f;
        private float waited;
        private int nearestSlot, waitingFor;
        private Vector3 nearestFeet, waitPosition, waitSide;
        private float nearestTravel = float.PositiveInfinity;
        private bool sawWalker;
        private float nextAttempt;
        private float approachSpeed;
        private PlayerMotor hitHero;
        private CityPedestrianPresentation hitWalker;
        private Transform holdingVehicle;
        internal bool Holding => hitHero != null && hitHero.IsClearingFor(holdingVehicle) ||
                                 hitWalker != null && hitWalker.RoadContact.IsClearingFor(holdingVehicle);
        internal bool Creeping => waited >= YieldSeconds;

        internal void Begin(float delta, float speed, bool roadOpen)
        {
            approachSpeed = speed;
            if (!roadOpen || !sawWalker) ResetWait();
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
            hitHero = null;
            hitWalker = null;
            holdingVehicle = null;
            ResetWait();
        }

        private void ResetWait()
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
                // A scripted pose, a fall or a modal cannot yield to a bumper.
                // Keep the normal stopping gap until the hero can move again.
                if (slot == -1 && city != null && (!city.Player.Motor.InputEnabled ||
                    city.Player.Motor.InteractionPoseMoveActive || city.Player.Motor.RoadContactClearing))
                    waited = 0f;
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
                if (i <= 1 && nextAttempt <= 0f && !Holding && waitingFor == slot)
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
        private bool TryDisplace(CityGameRoot city, Transform driver, CityTrafficHull hull,
            Vector3 feet, float radius, int slot)
        {
            var street = city.Pedestrians;
            var traffic = street.VehicleTraffic;
            var resident = slot >= 0 ? street.Actors[slot] : null;
            var body = slot < -1 ? street.AmbientStreet.GetWalkerBody(-2 - slot) : resident?.Presentation;
            if (slot != -1 && (body == null || body.IsInBus || body.IsSeated || body.RoadContact.Active ||
                resident != null && (resident.IsAttachedToVehicle || resident.IsPersonalSpaceReacting))) return false;
            var motor = city.Player.Motor;
            if (slot == -1 && (city.BusRide != null && city.BusRide.State != CityBusRideState.Outside || !motor.InputEnabled || motor.RoadContactClearing || motor.ExternalPushActive || motor.InteractionPoseMoveActive))
                return false;
            Transform owner = slot == -1 ? motor.transform : resident != null ? resident.transform : body.transform;
            var right = hull.Rotation * Vector3.right;
            if (Vector3.Dot(feet - hull.Centre, right) < 0f) right = -right;
            if (!traffic.TryContactExit(owner, driver, city.PlayerWalkableArea, feet, right, radius, out var exit))
                return false;
            var impact = new CityBumperImpact(hull, feet, radius, approachSpeed);
            if (slot == -1)
            {
                if (!motor.TryRoadPush(exit, traffic, city.IntoxicationStatus, driver, impact)) return false;
                hitHero = motor;
                hitWalker = null;
            }
            else
            {
                body.RoadContact.Start(feet, exit, owner, traffic, city.PlayerWalkableArea, driver, impact);
                hitWalker = body;
                hitHero = null;
            }
            RetroAudio.PlayAt(RetroSfxId.Bumper, feet + Vector3.up * .7f, Mathf.Clamp(approachSpeed * .28f, .32f, 1f));
            holdingVehicle = driver;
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
        private CityBumperImpact impact;
        private bool returning, reachedExit;
        private Transform supportFoot;
        private Vector3 supportPoint;
        internal float BodyRadius(float standingRadius) =>
            Clearing && impact.Knockdown && elapsed < 1.55f ? standingRadius + .8f : standingRadius;
        internal bool Clearing => Active && !reachedExit;
        internal bool IsClearingFor(Transform driver) => Clearing && sourceVehicle == driver;
        internal bool Active => owner != null;
        internal Vector3 Origin => origin;

        internal void Start(Vector3 from, Vector3 to, Transform root, CityPedestrianVehicleTraffic vehicles,
            IWalkableArea surface, Transform driver, CityBumperImpact contact)
        {
            impact = contact;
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
            if (elapsed == 0f)
            {
                var left = body.Registry.LeftFoot;
                var right = body.Registry.RightFoot;
                if (left != null && right != null)
                {
                    supportFoot = Vector3.Dot(left.position - right.position, impact.Direction) < 0f ? left : right;
                    supportPoint = supportFoot.position;
                }
            }
            elapsed += dt;
            Vector3 side = Vector3.ProjectOnPlane(exit - origin, Vector3.up);
            const float standAt = 1.55f;
            float walkAt = impact.Knockdown ? standAt : CityBumperImpact.CatchStepSeconds;
            bool reacting = elapsed < walkAt;
            float brace = Mathf.Clamp01(elapsed / CityBumperImpact.CatchStepSeconds);
            float weight = impact.Knockdown
                ? Mathf.SmoothStep(0f, 1f, elapsed / .42f) * (1f - Mathf.SmoothStep(0f, 1f, (elapsed - .85f) / .70f))
                : .22f * Mathf.Sin(Mathf.PI * brace);
            returning = reachedExit && !traffic.Blocks(origin, radius) && !traffic.BlocksEscapeSegment(feet, origin, radius);
            Vector3 target = reacting ? origin + impact.Direction * (.14f * brace) : returning ? origin : exit;
            Vector3 desired = Vector3.MoveTowards(feet, target, dt * (reacting ? .55f : 1.35f));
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
            if (!reacting && !returning && Vector3.ProjectOnPlane(exit - owner.position, Vector3.up).sqrMagnitude < .04f * .04f)
                reachedExit = true;
            Vector3 planar = Vector3.ProjectOnPlane(moved, Vector3.up);
            if (planar.sqrMagnitude > .000001f && (!reacting || !impact.Knockdown))
                owner.rotation = Quaternion.RotateTowards(owner.rotation, Quaternion.LookRotation(planar), (reacting ? 120f : 300f) * dt);
            stalled = !reacting && !moving && !returning && (target - feet).sqrMagnitude > .04f ? stalled + dt : 0f;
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
            if (reacting || elapsed - dt < walkAt)
                body.SampleRoadFall(impact.Direction, weight, supportFoot, supportPoint, 1f - Mathf.SmoothStep(0f, 1f, brace));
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
