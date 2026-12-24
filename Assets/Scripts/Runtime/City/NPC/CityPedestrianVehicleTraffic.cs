using System.Collections.Generic;
using UnityEngine;

namespace BarPromenade
{
    /// <summary>
    /// A frame-local snapshot of road occupancy shared by every walker. Future
    /// poses follow the vehicles' own roads; current bodies remain occupied
    /// until their tails pass, including while a driver waits for a walker.
    /// </summary>
    public sealed class CityPedestrianVehicleTraffic
    {
        public const float ClearancePadding = CityBusActor.ObstacleLateralPadding;
        private const float PathStep = .75f;
        private const float MinimumLookAhead = 12f;
        private const float MaximumLookAhead = 24f;
        private const float TruckLookAheadSeconds = 6f;
        private const float TruckSampleSeconds = .25f;
#if BP_GRAPHICS_BENCH
        private static readonly Unity.Profiling.ProfilerMarker ForecastMarker = new("City.VehicleForecast");
#endif

        private CityBusDirector buses;
        private CityCanneryController cannery;
        private LastRouteCarDriver car;
        private Bounds carBounds;
        private CityAmbientTraffic ambient;
        private readonly List<Footprint> footprints = new List<Footprint>(400);
        private Corridor[] corridors = new Corridor[CityBusDirector.MaximumActiveModels + AmbientTrafficRules.Capacity + 2];
        private int corridorCount;

        private readonly List<(Transform owner, Vector3 feet, float radius, bool crossing)> exits = new();
        private RaycastHit[] contactHits = new RaycastHit[12];
        private Collider[] contactOverlaps = new Collider[12];
        private IReadOnlyList<CityPedestrianActor> residents;
        internal CityAmbientPedestrians Street { private get; set; }

        public CityPedestrianVehicleTraffic(CityBusDirector buses = null,
            CityCanneryController cannery = null, LastRouteCarDriver car = null, CityAmbientTraffic ambient = null)
        {
            Bind(buses, cannery, car, ambient);
        }

        internal void Bind(CityBusDirector buses, CityCanneryController cannery, LastRouteCarDriver car, CityAmbientTraffic ambient)
        {
            this.buses = buses;
            this.cannery = cannery;
            this.car = car;
            this.ambient = ambient;
            // The driving car deliberately disables this collider. Cache its
            // shape once rather than treating that as an absent vehicle.
            BoxCollider collider = car != null ? car.GetComponent<BoxCollider>() : null;
            carBounds = collider != null ? new Bounds(collider.center, collider.size) : default;
        }

        public void Refresh(IReadOnlyList<CityPedestrianActor> walkers = null, Vector3? ambientOrigin = null)
        {
#if BP_GRAPHICS_BENCH
            using var measured = ForecastMarker.Auto();
#endif
            residents = walkers;
            ClearFootprints();
            bool anyWalker = ambientOrigin.HasValue;
            float diameter = CityAmbientPedestrians.ReleaseRadius * 2f;
            Bounds neighbourhood = anyWalker
                ? new Bounds(ambientOrigin.Value, new Vector3(diameter, 8f, diameter)) : default;
            if (walkers != null)
                for (int i = 0; i < walkers.Count; i++)
                {
                    var walker = walkers[i];
                    if (!walker.IsSpawned || walker.IsAttachedToVehicle) continue;
                    if (!anyWalker) neighbourhood = new Bounds(walker.Position, Vector3.zero);
                    else neighbourhood.Encapsulate(walker.Position);
                    if (walker.IsYieldingToVehicle) neighbourhood.Encapsulate(walker.VehicleReturnPosition);
                    anyWalker = true;
                }
            // Include the entire bus path, hull, a walker's capsule and the five-metre
            // refuge search. No distant bus can intersect a query outside this envelope.
            const float walkerMargin = 8f;
            for (int i = 0; buses != null && buses.isActiveAndEnabled && i < buses.VehicleCount; i++)
            {
                CityBusDirector line = buses.GetVehicle(i);
                CityBusActor bus = line != null && line.isActiveAndEnabled ? line.Actor : null;
                if (bus == null || !bus.isActiveAndEnabled || !bus.OccupiesRoad || bus.BodyCollider == null) continue;
                float range = MaximumLookAhead + bus.LocalVisualBounds.center.magnitude + bus.LocalVisualBounds.extents.magnitude + walkerMargin;
                if (walkers != null && (!anyWalker || neighbourhood.SqrDistance(bus.Position) > range * range)) continue;
                Bounds bounds = new Bounds(bus.BodyCollider.center, bus.BodyCollider.size);
                Quaternion rotation = bus.Rotation;
                AddFootprint(bus.Position, rotation, bounds);
                if (bus.MotionState == CityBusMotionState.Dwelling ||
                    bus.MotionState == CityBusMotionState.RouteEnded || bus.IsHeldByVehicle) continue;
                float reach = Mathf.Clamp(bus.GetRequiredStoppingDistance() + bus.Speed + 2f,
                    MinimumLookAhead, MaximumLookAhead);
                Transform driver = bus.transform;
                for (float ahead = PathStep; ahead < reach + PathStep; ahead += PathStep)
                {
                    bus.SampleAhead(Mathf.Min(ahead, reach), out Vector3 point, out Vector3 forward);
                    AddFootprint(point, Rotation(forward, rotation), bounds, predicted: true, yieldingVehicle: driver);
                }
            }

            if (cannery != null && cannery.isActiveAndEnabled && cannery.IsInitialized &&
                cannery.HasSpawnedTruck && cannery.Truck != null)
            {
                Bounds bounds = new Bounds(CityCanneryTruckDimensions.BodyCenter,
                    CityCanneryTruckDimensions.BodySize);
                AddFootprint(cannery.Truck.position, cannery.Truck.rotation, bounds);
                if (cannery.Snapshot.IsDriving)
                {
                    int trip = CityCanneryTraffic.TripIndex(cannery.Snapshot.Stage);
                    for (float ahead = TruckSampleSeconds;
                         ahead <= TruckLookAheadSeconds; ahead += TruckSampleSeconds)
                    {
                        CityFishSupplySnapshot future = cannery.Cycle.Sample(cannery.WorkingSeconds + ahead);
                        if (!future.IsDriving || CityCanneryTraffic.TripIndex(future.Stage) != trip) break;
                        CityPortTruckPose pose = cannery.TruckPose(future);
                        // The route supplies the body's rotation even in reverse.
                        AddFootprint(pose.RearAxle, pose.Rotation, bounds, predicted: true);
                    }
                }
            }

            for (int i = 0; ambient != null && ambient.isActiveAndEnabled && i < ambient.Count; i++)
            {
                var sedan = ambient.GetCar(i);
                Transform driver = sedan.Driver.transform;
                driver.GetPositionAndRotation(out Vector3 position, out Quaternion rotation);
                AddFootprint(position, rotation, sedan.Bounds);
                float reach = Mathf.Min(MaximumLookAhead, sedan.VehicleClearance);
                for (float ahead = PathStep; ahead <= reach; ahead += PathStep)
                {
                    sedan.Plan.Path.Sample(sedan.Driver.Distance + ahead, out var point, out var forward);
                    AddFootprint(point, Rotation(forward, rotation), sedan.Bounds, predicted: true, yieldingVehicle: driver);
                }
            }

            if (car == null || !car.isActiveAndEnabled || carBounds.size.sqrMagnitude <= 0f) return;
            car.transform.GetPositionAndRotation(out Vector3 carPosition, out Quaternion carRotation);
            AddFootprint(carPosition, carRotation, carBounds);
            if (!car.IsDriving || car.Model == null || car.HasArrived) return;
            LastRouteCarDriveModel model = car.Model;
            float stopping = car.Speed * car.Speed / (2f * model.Profile.Braking);
            float carReach = Mathf.Min(model.Path.Length - car.Distance,
                Mathf.Clamp(stopping + car.Speed + 2f, MinimumLookAhead, MaximumLookAhead));
            for (float ahead = PathStep; ahead < carReach + PathStep && carReach > 0f; ahead += PathStep)
            {
                model.Path.Sample(car.Distance + Mathf.Min(ahead, carReach),
                    out Vector3 point, out Vector3 forward);
                AddFootprint(point, Rotation(forward, carRotation), carBounds, predicted: true);
            }
        }

        public bool Blocks(Vector3 point, float radius)
        {
            float clearance = Mathf.Max(0f, radius) + ClearancePadding;
            for (int i = 0; i < corridorCount; i++)
            {
                ref readonly Corridor corridor = ref corridors[i];
                if (!corridor.MayBlock(point, clearance)) continue;
                for (int j = corridor.Start; j < corridor.End; j++)
                    if (footprints[j].Blocks(point, clearance)) return true;
            }
            return false;
        }

        internal bool PhysicallyBlocks(Vector3 point, float radius)
        {
            float clearance = Mathf.Max(0f, radius) + ClearancePadding;
            for (int i = 0; i < corridorCount; i++)
            {
                if (!corridors[i].MayBlock(point, clearance)) continue;
                Footprint body = footprints[corridors[i].Start];
                if (!body.Predicted && body.Blocks(point, clearance)) return true;
            }
            return false;
        }

        internal bool BlocksCrossing(Vector3 from, Vector3 to, float radius, float walkerSpeed)
        {
            float clearance = Mathf.Max(0f, radius) + ClearancePadding;
            if (IntersectsCorridor(from, to, clearance, false, null)) return true;

            // The daily walker needs several seconds to clear both lanes. Only
            // an actual decision at a kerb needs this longer prediction; ordinary
            // street avoidance continues to use the shorter frame snapshot.
            float length = Vector3.Distance(from, to);
            float seconds = Mathf.Min(20f, (length + clearance) / Mathf.Max(.35f, walkerSpeed) + .5f);
            Vector3 middle = (from + to) * .5f;
            const float spacing = 1.5f;
            for (int i = 0; ambient != null && ambient.isActiveAndEnabled && i < ambient.Count; i++)
            {
                var sedan = ambient.GetCar(i);
                float reach = Mathf.Min(sedan.Driver.Model.Profile.CruiseSpeed * seconds,
                    sedan.Driver.Model.HoldDistance - sedan.Driver.Distance);
                float broad = reach + length + sedan.Bounds.extents.magnitude;
                if ((sedan.Position - middle).sqrMagnitude > broad * broad) continue;
                for (float d = MinimumLookAhead; d < reach + spacing; d += spacing)
                {
                    sedan.Plan.Path.Sample(sedan.Driver.Distance + Mathf.Min(d, reach), out var point, out var direction);
                    if (new Footprint(point, Rotation(direction, sedan.Driver.transform.rotation), sedan.Bounds)
                        .IntersectsSegment(from, to, clearance)) return true;
                }
            }
            for (int i = 0; buses != null && buses.isActiveAndEnabled && i < buses.VehicleCount; i++)
            {
                var bus = buses.GetVehicle(i).Actor;
                if (bus == null || !bus.OccupiesRoad || bus.MotionState == CityBusMotionState.Dwelling ||
                    bus.MotionState == CityBusMotionState.RouteEnded || bus.IsHeldByVehicle) continue;
                float reach = Mathf.Min(CityBusActor.CruiseSpeed * seconds,
                    bus.Speed * seconds + .5f * CityBusActor.Acceleration * seconds * seconds);
                Bounds bounds = bus.LocalVisualBounds;
                float broad = reach + length * .5f + bounds.center.magnitude + bounds.extents.magnitude + clearance;
                if ((bus.Position - middle).sqrMagnitude > broad * broad) continue;
                for (float d = MinimumLookAhead; d < reach + spacing; d += spacing)
                {
                    bus.SampleAhead(Mathf.Min(d, reach), out var point, out var direction);
                    if (new Footprint(point, Rotation(direction, bus.Rotation), bounds).IntersectsSegment(from, to, clearance))
                        return true;
                }
            }
            if (car != null && car.isActiveAndEnabled && car.IsDriving && car.Model != null && !car.HasArrived)
            {
                var model = car.Model;
                float reach = Mathf.Min(model.Path.Length - car.Distance, model.Profile.CruiseSpeed * seconds);
                float broad = reach + length + carBounds.extents.magnitude + clearance;
                if ((car.transform.position - middle).sqrMagnitude <= broad * broad)
                    for (float d = MinimumLookAhead; d < reach + spacing; d += spacing)
                    {
                        model.Path.Sample(car.Distance + Mathf.Min(d, reach), out var point, out var direction);
                        if (new Footprint(point, Rotation(direction, car.transform.rotation), carBounds).IntersectsSegment(from, to, clearance))
                            return true;
                    }
            }
            if (cannery != null && cannery.isActiveAndEnabled && cannery.IsInitialized &&
                cannery.HasSpawnedTruck && cannery.Snapshot.IsDriving)
            {
                int trip = CityCanneryTraffic.TripIndex(cannery.Snapshot.Stage);
                var bounds = new Bounds(CityCanneryTruckDimensions.BodyCenter, CityCanneryTruckDimensions.BodySize);
                for (float t = TruckLookAheadSeconds; t <= seconds; t += TruckSampleSeconds)
                {
                    var future = cannery.Cycle.Sample(cannery.WorkingSeconds + t);
                    if (!future.IsDriving || CityCanneryTraffic.TripIndex(future.Stage) != trip) break;
                    var pose = cannery.TruckPose(future);
                    if (new Footprint(pose.RearAxle, pose.Rotation, bounds).IntersectsSegment(from, to, clearance)) return true;
                }
            }
            return false;
        }

        public bool BlocksEscapeSegment(Vector3 from, Vector3 to, float radius, Transform yieldingVehicle = null) =>
            IntersectsCorridor(from, to, Mathf.Max(0f, radius) + ClearancePadding, true, yieldingVehicle);

        private bool IntersectsCorridor(Vector3 from, Vector3 to, float clearance, bool escaping, Transform yieldingVehicle)
        {
            Vector3 min = Vector3.Min(from, to), max = Vector3.Max(from, to);
            for (int i = 0; i < corridorCount; i++)
            {
                ref readonly Corridor corridor = ref corridors[i];
                if (!corridor.MayIntersect(min, max, clearance)) continue;
                for (int j = corridor.Start; j < corridor.End; j++)
                {
                    Footprint footprint = footprints[j];
                    // A waiting driver's own future tail does not wall off
                    // an escape. A crossing must clear all occupied poses.
                    if (escaping && (yieldingVehicle != null && footprint.YieldingVehicle == yieldingVehicle &&
                        footprint.Predicted || footprint.Blocks(from, clearance))) continue;
                    if (footprint.IntersectsSegment(from, to, clearance)) return true;
                }
            }
            return false;
        }

        public Vector3 EscapeDirection(Vector3 point)
        {
            float nearest = float.PositiveInfinity;
            Vector3 direction = Vector3.right;
            for (int i = 0; i < footprints.Count; i++)
            {
                Footprint footprint = footprints[i];
                if (!footprint.OverlapsHeight(point)) continue;
                Vector3 local = footprint.InverseRotation * (point - footprint.Position);
                Vector3 relative = local - footprint.Bounds.center;
                float dx = Mathf.Max(0f, Mathf.Abs(relative.x) - footprint.Bounds.extents.x);
                float dz = Mathf.Max(0f, Mathf.Abs(relative.z) - footprint.Bounds.extents.z);
                // The small centre term resolves overlapping samples to the
                // nearby piece of a bend, rather than its first distant pose.
                float distance = dx * dx + dz * dz + relative.sqrMagnitude * .0001f;
                if (distance >= nearest) continue;
                nearest = distance;
                direction = footprint.Rotation * (relative.x < 0f ? Vector3.left : Vector3.right);
            }
            direction.y = 0f;
            return direction.sqrMagnitude > .0001f ? direction.normalized : Vector3.right;
        }

        internal bool ExitAvailable(Transform owner, Vector3 point, float radius)
        {
            if (Street && !Street.ClearOfPatrol(owner, point, radius)) return false;
            foreach (var entry in exits)
                if (entry.owner != owner && entry.owner != null && Near(entry.feet, entry.radius)) return false;
            for (int i = 0; residents != null && i < residents.Count; i++)
            {
                var person = residents[i];
                if (person.IsSpawned && !person.IsAttachedToVehicle && person.transform != owner &&
                    Near(person.Position, person.AgentRadius)) return false;
            }
            for (int i = 0; Street != null && i < CityAmbientPedestrians.MaximumActive; i++)
                if (Street.TryGetWalker(i, out var feet, out _, out _) && Street.GetWalkerBody(i).transform != owner &&
                    Near(feet, CityAmbientWalking.Radius)) return false;
            return true;

            bool Near(Vector3 feet, float otherRadius)
            {
                float gap = radius + otherRadius + .12f;
                return Mathf.Abs(feet.y - point.y) < 1.5f &&
                    (new Vector2(feet.x - point.x, feet.z - point.z)).sqrMagnitude < gap * gap;
            }
        }

        internal void ReserveExit(Transform owner, Vector3 feet, float radius, bool crossing = false)
        {
            ReleaseExit(owner, crossing);
            exits.Add((owner, feet, radius, crossing));
        }

        internal void ReleaseExit(Transform owner, bool crossing = false)
        {
            for (int i = exits.Count - 1; i >= 0; i--)
                if (exits[i].owner == null || exits[i].owner == owner && exits[i].crossing == crossing)
                    exits.RemoveAt(i);
        }

        internal bool TryContactExit(Transform owner, Transform driver, IWalkableArea area,
            Vector3 from, Vector3 outward, float radius, out Vector3 exit)
        {
            exit = from;
            if (area == null) return false;
            outward = Vector3.ProjectOnPlane(outward, Vector3.up).normalized;
            for (float distance = .5f; distance <= 6f; distance += .5f)
                for (int i = 0; i < 6; i++)
                {
                    float angle = i switch { 0 => 0f, 1 => 180f, 2 => 45f, 3 => -45f, 4 => 135f, _ => -135f };
                    Vector3 axis = Quaternion.AngleAxis(angle, Vector3.up) * outward;
                    Vector3 target = from + axis * distance;
                    if (Blocks(target, radius + .22f) || BlocksEscapeSegment(from, target, radius, driver) ||
                        !ExitAvailable(owner, target, radius)) continue;
                    // Validate the continuous ground path, including its grade. Endpoints
                    // alone admit the far side of a wall or the street below a bridge.
                    int steps = Mathf.CeilToInt(distance / .2f);
                    Vector3 previous = from;
                    bool supported = true;
                    for (int j = 1; j <= steps; j++)
                    {
                        Vector3 next = Vector3.Lerp(from, target, (float)j / steps);
                        next.y = previous.y;
                        var actual = area.Constrain(previous, next, radius);
                        if (!area.Contains(actual, radius) || Mathf.Abs(actual.y - previous.y) > .28f ||
                            Vector3.ProjectOnPlane(actual - next, Vector3.up).sqrMagnitude > .0001f)
                        { supported = false; break; }
                        previous = actual;
                    }
                    if (!supported || !FreeContactStep(owner, from, previous, radius, driver)) continue;
                    exit = previous;
                    return true;
                }
            return false;
        }

        internal bool FreeContactStep(Transform owner, Vector3 from, Vector3 to, float radius, Transform driver = null)
        {
            Vector3 delta = to - from;
            float length = delta.magnitude;
            if (length < .0001f) return true;
            Vector3 bottom = from + Vector3.up * (radius + .18f);
            Vector3 top = from + Vector3.up * (1.65f - radius);
            int count;
            while ((count = Physics.CapsuleCastNonAlloc(bottom, top, radius, delta / length, contactHits,
                length, ~0, QueryTriggerInteraction.Ignore)) == contactHits.Length)
                System.Array.Resize(ref contactHits, count * 2);
            for (int i = 0; i < count; i++) if (Obstacle(contactHits[i].collider)) return false;
            while ((count = Physics.OverlapCapsuleNonAlloc(bottom + delta, top + delta, radius,
                contactOverlaps, ~0, QueryTriggerInteraction.Ignore)) == contactOverlaps.Length)
                System.Array.Resize(ref contactOverlaps, count * 2);
            for (int i = 0; i < count; i++) if (Obstacle(contactOverlaps[i])) return false;
            return true;

            bool Obstacle(Collider collider) => !collider.transform.IsChildOf(owner) &&
                (driver == null || !collider.transform.IsChildOf(driver));
        }

        internal void ClearFootprints()
        {
            footprints.Clear();
            corridorCount = 0;
        }

        internal void AddFootprint(Vector3 position, Quaternion rotation, Bounds bounds, bool predicted = false,
            Transform yieldingVehicle = null)
        {
            // Each physical body starts a run, followed by that vehicle's predictions.
            // A prediction alone is also valid, but never counts as a physical body.
            if (!predicted || corridorCount == 0)
            {
                if (corridorCount == corridors.Length)
                    System.Array.Resize(ref corridors, corridorCount * 2);
                corridors[corridorCount++] = new Corridor { Start = footprints.Count, Min = position, Max = position };
            }
            var body = new Footprint(position, rotation, bounds, predicted, yieldingVehicle);
            footprints.Add(body);
            ref Corridor corridor = ref corridors[corridorCount - 1];
            corridor.End = footprints.Count;
            corridor.Min = Vector3.Min(corridor.Min, position);
            corridor.Max = Vector3.Max(corridor.Max, position);
            corridor.Reach = Mathf.Max(corridor.Reach, body.Reach);
            corridor.Steep |= body.Steep;
        }

        // Distance to the sample envelope is a lower bound on distance to every
        // sample. Only point queries use the radial rejection in Footprint.Blocks.
        private struct Corridor
        {
            public int Start, End;
            public Vector3 Min, Max;
            public float Reach;
            public bool Steep;

            public readonly bool MayIntersect(Vector3 min, Vector3 max, float clearance)
            {
                // Segment clipping combines vehicle-local XZ with world height.
                // For |up.y| >= .9, tilt projects at most half the vertical
                // displacement into XZ. Bound both the hull and walker, and
                // leave steeper poses to the exact clipping test.
                if (Steep) return true;
                float reach = 2f * (Reach + clearance) + CityPedestrianActor.CollisionHeight + .01f;
                return min.x <= Max.x + reach && max.x >= Min.x - reach &&
                    min.z <= Max.z + reach && max.z >= Min.z - reach;
            }

            public readonly bool MayBlock(Vector3 point, float clearance)
            {
                float dx = point.x - Mathf.Clamp(point.x, Min.x, Max.x);
                float dz = point.z - Mathf.Clamp(point.z, Min.z, Max.z);
                float radius = Reach + clearance;
                return dx * dx + dz * dz <= radius * radius;
            }
        }

        private static Quaternion Rotation(Vector3 forward, Quaternion fallback) =>
            forward.sqrMagnitude > .0001f ? Quaternion.LookRotation(forward, Vector3.up) : fallback;

        private readonly struct Footprint
        {
            public readonly Vector3 Position;
            public readonly Quaternion Rotation;
            public readonly Quaternion InverseRotation;
            public readonly Bounds Bounds;
            public readonly bool Predicted, Steep;
            public readonly Transform YieldingVehicle;
            private readonly float minimumY;
            private readonly float maximumY;
            public readonly float Reach;

            public Footprint(Vector3 position, Quaternion rotation, Bounds bounds, bool predicted = false, Transform yieldingVehicle = null)
            {
                YieldingVehicle = yieldingVehicle;
                Predicted = predicted;
                Position = position;
                Rotation = rotation;
                InverseRotation = Quaternion.Inverse(rotation);
                Bounds = bounds;
                Vector3 center = position + rotation * bounds.center;
                Vector3 half = bounds.extents;
                float up = Mathf.Abs((rotation * Vector3.up).y);
                Steep = up < .9f;
                float vertical = Mathf.Abs((rotation * Vector3.right).y) * half.x +
                    up * half.y +
                    Mathf.Abs((rotation * Vector3.forward).y) * half.z;
                minimumY = center.y - vertical;
                maximumY = center.y + vertical;
                Reach = bounds.center.magnitude + half.magnitude;
            }

            public bool OverlapsHeight(Vector3 point) =>
                point.y <= maximumY && point.y + CityPedestrianActor.CollisionHeight >= minimumY;

            public bool Blocks(Vector3 point, float clearance)
            {
                if (!OverlapsHeight(point)) return false;
                Vector3 offset = point - Position;
                float expandedReach = Reach + clearance;
                if (offset.x * offset.x + offset.z * offset.z > expandedReach * expandedReach) return false;
                Vector3 local = InverseRotation * offset;
                float dx = Mathf.Max(0f, Mathf.Abs(local.x - Bounds.center.x) - Bounds.extents.x);
                float dz = Mathf.Max(0f, Mathf.Abs(local.z - Bounds.center.z) - Bounds.extents.z);
                return dx * dx + dz * dz <= clearance * clearance;
            }

            public bool IntersectsSegment(Vector3 from, Vector3 to, float clearance)
            {
                Vector3 localFrom = InverseRotation * (from - Position);
                Vector3 localTo = InverseRotation * (to - Position);
                Vector3 delta = localTo - localFrom;
                Vector3 minimum = Bounds.min;
                Vector3 maximum = Bounds.max;
                float enter = 0f, exit = 1f;
                if (!Clip(localFrom.x, delta.x, minimum.x - clearance, maximum.x + clearance, ref enter, ref exit) ||
                    !Clip(localFrom.z, delta.z, minimum.z - clearance, maximum.z + clearance, ref enter, ref exit)) return false;
                if (!Clip(from.y, to.y - from.y, minimumY - CityPedestrianActor.CollisionHeight, maximumY,
                        ref enter, ref exit)) return false;

                // The broad box has square corners. The capsule expands those corners
                // into arcs: a foot outside an arc must be able to walk past the bumper.
                Vector3 a = localFrom + delta * enter;
                Vector3 b = localFrom + delta * exit;
                Vector2 da = CornerOffset(a);
                Vector2 db = CornerOffset(b);
                float r2 = clearance * clearance;
                if (da.sqrMagnitude <= r2 || db.sqrMagnitude <= r2) return true;
                // Endpoints outside different arcs cross one of the flat side strips.
                if (da.x * db.x <= 0f || da.y * db.y <= 0f) return true;
                Vector2 segment = db - da;
                float length2 = segment.sqrMagnitude;
                float t = length2 > 0f ? Mathf.Clamp01(-Vector2.Dot(da, segment) / length2) : 0f;
                return (da + t * segment).sqrMagnitude <= r2;

                Vector2 CornerOffset(Vector3 point) => new Vector2(
                    point.x - Mathf.Clamp(point.x, minimum.x, maximum.x),
                    point.z - Mathf.Clamp(point.z, minimum.z, maximum.z));
            }

            private static bool Clip(float origin, float delta, float minimum, float maximum,
                ref float enter, ref float exit)
            {
                if (Mathf.Abs(delta) < .00001f) return origin >= minimum && origin <= maximum;
                float first = (minimum - origin) / delta;
                float last = (maximum - origin) / delta;
                if (first > last) { float swap = first; first = last; last = swap; }
                enter = Mathf.Max(enter, first);
                exit = Mathf.Min(exit, last);
                return enter <= exit;
            }
        }
    }
}
