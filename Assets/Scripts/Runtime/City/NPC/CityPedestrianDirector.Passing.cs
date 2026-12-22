using UnityEngine;

namespace BarPromenade
{
    public sealed partial class CityPedestrianDirector
    {
        // Look up one short flight ahead, before two shoulders touch. The spatial
        // index caps this radius at its cell size and returns slots in stable order.
        private const float PassingLookAhead = CityPedestrianSpatialIndex.CellSize;
        private const float HalfLane = .43f;
        private const float FullLane = .9f;
        private const float BodyMargin = .05f;
        private const float ObstacleLookAhead = 1.2f;

        private struct PassingWidth
        {
            public int From, To;
            public Vector3 Centre;
            public double RecheckAt;
            public float Left, Right;
            public bool CentreClear;
            public bool SidesMeasured;
            public float ObstacleLane;
            public int EncounterPlusOne;
            public string EncounterSpawn;
        }

        private PassingWidth[] passingWidths;
        private double passingClock;
#if BP_GRAPHICS_BENCH
        private static readonly Unity.Profiling.ProfilerMarker PassingMarker = new("City.ResidentPassing");
#endif

        private void SetEncounterMovement(CityPedestrianActor actor, int slot)
        {
#if BP_GRAPHICS_BENCH
            using var measured = PassingMarker.Auto();
#endif
            actor.SetAvoidance(1f, 0f);
            actor.SetPassingLane(0f, false);
            if (!actor.IsSpawned || actor.IsAttachedToVehicle || actor.IsPassingRetreat ||
                actor.IsYieldingToVehicle || actor.IsPersonalSpaceReacting) return;

            bool fallen = personalSpace.Fallen;
            Vector3 heroFeet = fallen ? personalSpace.ObstacleFeet : player.position;
            Vector3 feet = actor.Position;
            float heroDistance = PlanarSquaredDistance(feet, heroFeet);
            var pass = actor.Presentation.Pass;
            float extraRoom = personalSpace.PassingMargin(actor.Presentation);
            float heroRange = extraRoom > 0f ? 4.5f : PassingLookAhead;
            if (!actor.TryGetPassingFrame(out Vector3 centre, out Vector3 travel)) return;
            int nearby = pedestrianIndex.Query(feet, PassingLookAhead);
            Vector3 right = Vector3.Cross(Vector3.up, travel);
            ref var memory = ref passingWidths[slot];
            int retained = memory.EncounterPlusOne - 1;
            float retainedRange = PassingLookAhead + FullLane;
            if (retained >= 0 && (!actors[retained].IsSpawned ||
                actors[retained].SpawnAnchorId != memory.EncounterSpawn ||
                PlanarSquaredDistance(feet, actors[retained].Position) > retainedRange * retainedRange))
                retained = -1;
            if (heroDistance > heroRange * heroRange && nearby <= 1 && retained < 0)
            {
                memory.EncounterPlusOne = 0;
                memory.EncounterSpawn = null;
                SetObstacleMovement(actor, slot, centre);
                return;
            }
            var heroBody = GetPlayerController();
            if (heroDistance <= heroRange * heroRange &&
                (actor.Presentation.CanSeeStreetHero || !HasResidentLife ||
                 actor.MotionState != CityPedestrianMotionState.Walking || heroDistance < .8f * .8f) &&
                (fallen ? Mathf.Abs(heroFeet.y - feet.y) <= .8f :
                    VerticalCapsulesOverlap(feet, CityPedestrianActor.CollisionHeight, player,
                        heroBody, CityPedestrianActor.CollisionHeight, CollisionActivationPadding)))
            {
                bool stationary = fallen || smoothedPlayerVelocity.sqrMagnitude < .20f * .20f;
                float padding = stationary && heroBody != null
                    ? Mathf.Max(BodyMargin, actor.CharacterController.skinWidth + heroBody.skinWidth) : BodyMargin;
                float clearance = actor.AgentRadius + (fallen ? personalSpace.ObstacleRadius :
                    heroBody != null ? heroBody.radius : .32f) + padding;
                Vector3 delta = heroFeet - feet;
                float along = Vector3.Dot(delta, travel);
                // Also yield to the hero catching up from behind. Once abreast,
                // hold the same shoulder until their bodies have cleared each other.
                bool catchingUp = Vector3.Dot(smoothedPlayerVelocity, travel) > actor.MovementSpeed;
                // A fast lateral crossing calls for braking before a lane
                // change would carry the walker into the runner's path.
                if (pass.Brake > 0f) actor.SetAvoidance(1f - pass.Brake, 0f);
                if ((along >= -clearance || catchingUp || pass.PassingSide != 0) &&
                    Mathf.Abs(Vector3.Dot(delta, right)) < clearance + FullLane)
                {
                    if (!fallen && actor.StalledWhilePassing && heroDistance < (clearance + .15f) * (clearance + .15f) &&
                        actor.TryBeginPassingRetreat(player, clearance)) return;
                    GiveWayTo(actor, slot, centre, right, player, along, clearance,
                        allowRetreat: !stationary, canUseEdge: !fallen && (stationary || pass.PassingSide != 0), extraRoom: extraRoom,
                        preferredSide: pass.PassingSide, obstacle: heroFeet);
                    actor.LimitPace(1f - pass.Brake);
                    // The closest body in the same shoulder still has priority
                    // when two walkers are both yielding to the hero.
                    for (int n = 0; n < nearby; n++)
                    {
                        var leader = actors[pedestrianIndex.GetActorIndex(n)];
                        if (leader == actor) continue;
                        Vector3 offset = leader.Position - feet;
                        if (Mathf.Abs(offset.y) > .65f) continue;
                        float ahead = Vector3.Dot(offset, travel);
                        float gap = actor.AgentRadius + leader.AgentRadius + BodyMargin;
                        if (ahead <= .03f || ahead > gap + .55f || Mathf.Abs(Vector3.Dot(offset, right)) > gap) continue;
                        float leadPace = Mathf.Max(0f, Vector3.Dot(leader.TrafficVelocity, travel)) /
                            Mathf.Max(.1f, actor.MovementSpeed);
                        actor.LimitPace(Mathf.Max(leadPace, Mathf.InverseLerp(gap, gap + .55f, ahead)));
                    }
                    return;
                }
            }

            int encounter = -1;
            float nearest = float.PositiveInfinity, pace = 1f - pass.Brake;
            // A shoulder step can put the same peer just outside the broad-phase
            // radius. Retain that encounter until the bodies clear, rather than
            // alternating a passing lane with a return to the centre every frame.
            bool pending = retained >= 0;
            for (int i = 0; i < nearby || pending; i++)
            {
                int otherSlot = i < nearby ? pedestrianIndex.GetActorIndex(i) : retained;
                if (otherSlot == retained) pending = false;
                var other = actors[otherSlot];
                if (other == actor || !VerticalCapsulesOverlap(feet, CityPedestrianActor.CollisionHeight,
                        other.transform, other.CharacterController, CityPedestrianActor.CollisionHeight, CollisionActivationPadding))
                    continue;
                Vector3 delta = other.Position - feet;
                float along = Vector3.Dot(delta, travel);
                float clearance = actor.AgentRadius + other.AgentRadius + BodyMargin;
                float lateralRange = clearance + FullLane + (otherSlot == retained ? FullLane : 0f);
                if (along < -clearance || Mathf.Abs(Vector3.Dot(delta, right)) > lateralRange) continue;
                bool walking = !other.IsPassingRetreat && !other.IsAtResidentDestination &&
                    other.TryGetPassingFrame(out _, out Vector3 otherTravel) && Vector3.Dot(travel, otherTravel) > .35f;
                if (walking)
                {
                    if (along > 0f && along < PedestrianAvoidanceDistance &&
                        Mathf.Abs(Vector3.Dot(delta, right)) < clearance)
                        pace = Mathf.Min(pace, other.IsYielding ? 0f : Mathf.Max(.18f,
                            Vector3.Dot(other.TrafficVelocity, travel) / Mathf.Max(.1f, actor.MovementSpeed)));
                    continue;
                }
                float distance = delta.x * delta.x + delta.z * delta.z;
                if (distance >= nearest) continue;
                nearest = distance;
                encounter = otherSlot;
            }
            actor.SetAvoidance(pace, 0f);
            memory.EncounterPlusOne = encounter + 1;
            memory.EncounterSpawn = encounter >= 0 ? actors[encounter].SpawnAnchorId : null;
            if (encounter < 0)
            {
                SetObstacleMovement(actor, slot, centre);
                return;
            }
            var peer = actors[encounter];
            float bodyGap = actor.AgentRadius + peer.AgentRadius + BodyMargin;
            Vector3 peerOffset = peer.Position - feet;
            float longitudinal = Vector3.Dot(peerOffset, travel);
            bool hold = Mathf.Abs(longitudinal) < bodyGap + .17f &&
                Mathf.Abs(Vector3.Dot(peerOffset, right)) < bodyGap;
            if (!peer.IsPassingRetreat && !peer.IsAtResidentDestination && !actor.IsAtResidentDestination &&
                peer.TryGetPassingFrame(out Vector3 otherCentre, out Vector3 peerTravel) &&
                Vector3.Dot(travel, peerTravel) < -.5f)
            {
                // Both choose their right (or, together, their left). Their two
                // physical shoulders fit even when a whole body-width to one side does not.
                var own = MeasureWidth(actor, slot, centre);
                var theirs = MeasureWidth(peer, encounter, otherCentre);
                int sign = own.Right >= HalfLane && theirs.Right >= HalfLane ? 1 :
                    own.Left >= HalfLane && theirs.Left >= HalfLane ? -1 : 0;
                if (sign != 0)
                {
                    actor.SetPassingLane(sign * HalfLane, hold);
                    return;
                }
            }

            // A stationary worker on a narrow path can also make room. Otherwise
            // the same slot always yields first, so neither side waits for its mirror.
            if (peer.IsPassingRetreat)
                // A turnout may border the guest's next leg at a corner. Let
                // the guest walk around that parked body; a second retreat
                // would make both wait for each other to finish first.
                GiveWayTo(actor, slot, centre, right, peer.transform, longitudinal, bodyGap, false, true);
            else if (actor.IsAtResidentDestination || slot > encounter ||
                    !peer.TryGetPassingFrame(out _, out _))
                GiveWayTo(actor, slot, centre, right, peer.transform, longitudinal, bodyGap,
                    canUseEdge: peer.IsAtResidentDestination);
            else if (hold)
                actor.SetPassingLane(actor.LateralOffset, true);
        }

        private void GiveWayTo(CityPedestrianActor actor, int slot, Vector3 centre, Vector3 right,
            Transform priority, float along, float clearance, bool allowRetreat = true, bool canUseEdge = false,
            float extraRoom = 0f, int preferredSide = 0, Vector3? obstacle = null)
        {
            var room = MeasureWidth(actor, slot, centre);
            Vector3 target = obstacle ?? priority.position;
            float theirSide = Vector3.Dot(target - centre, right);
            // Prefer moving away from their track. On a turn one side may end
            // against a railing, so try the other when it leaves a larger gap.
            bool goRight = room.Right + .01f - theirSide >= room.Left + theirSide;
            if (preferredSide > 0 && room.Right - theirSide >= clearance) goRight = true;
            if (preferredSide < 0 && room.Left + theirSide >= clearance) goRight = false;
            float offset = goRight ? room.Right : -room.Left;
            if (extraRoom > 0f)
            {
                int sign = goRight ? 1 : -1;
                float preferred = theirSide + sign * (clearance + extraRoom);
                if (Mathf.Abs(preferred) <= FullLane && Mathf.Abs(preferred - theirSide) > Mathf.Abs(offset - theirSide) &&
                    actor.CanWalkPassingLane(preferred, ObstacleLookAhead, true)) offset = preferred;
                if (Mathf.Abs(offset - theirSide) < clearance + extraRoom)
                    actor.SetAvoidance(extraRoom > .2f ? .62f : .88f, 0f);
            }
            float separation = Mathf.Abs(offset - theirSide);
            // During a slow pass the capsule itself enforces contact. Start
            // moving forward once the actual lane clears, while still easing
            // toward the wider target requested for the shoulders.
            bool slowEdge = canUseEdge && (!obstacle.HasValue || !allowRetreat);
            float forwardGap = slowEdge ? clearance - .045f : clearance;
            bool edge = false;
            bool kerb = false;
            if (separation < clearance && canUseEdge && !actor.IsCrossingRoad)
            {
                int side = goRight ? 1 : -1;
                for (int attempt = 0; attempt < 2; attempt++, side = -side)
                {
                    float candidate = theirSide + side * (clearance + .01f);
                    if (Mathf.Abs(candidate) > FullLane || !actor.CanWalkPassingLane(candidate, ObstacleLookAhead, true)) continue;
                    offset = candidate;
                    separation = Mathf.Abs(offset - theirSide);
                    edge = true;
                    actor.SetAvoidance(.72f, 0f);
                    break;
                }
                if (!edge && TryKerbLane(actor, theirSide, clearance + .01f, goRight ? 1 : -1, out float lane))
                {
                    offset = lane;
                    separation = Mathf.Abs(offset - theirSide);
                    edge = kerb = true;
                    actor.SetAvoidance(.72f, 0f);
                }
                if (!edge && slowEdge)
                {
                    side = goRight ? 1 : -1;
                    for (int attempt = 0; attempt < 2; attempt++, side = -side)
                    {
                        float candidate = theirSide + side * (forwardGap + .005f);
                        if (Mathf.Abs(candidate) > FullLane || !actor.CanWalkPassingLane(candidate, ObstacleLookAhead, true)) continue;
                        offset = candidate;
                        separation = Mathf.Abs(offset - theirSide);
                        edge = true;
                        actor.SetAvoidance(.72f, 0f);
                        break;
                    }
                }
            }
            bool close = Mathf.Abs(along) <= clearance + .23f;
            // Opposing walkers negotiate paired half-lanes above. Here the
            // priority body's actual track needs a complete capsule gap; a
            // nominal half-lane alone cannot clear a centred hero.
            if (allowRetreat && separation < clearance &&
                actor.TryBeginPassingRetreat(priority, clearance)) return;
            bool hold = close && Mathf.Abs(Vector3.Dot(target - actor.Position, right)) < forwardGap;
            if (preferredSide != 0) actor.Presentation.AlignPass(offset - theirSide);
            actor.SetPassingLane(offset, hold, edge, kerb);
        }

        private void SetObstacleMovement(CityPedestrianActor actor, int slot, Vector3 centre)
        {
            if (actor.IsAtResidentDestination) return;
            var room = MeasureWidth(actor, slot, centre, false);
            ref var width = ref passingWidths[slot];
            if (room.CentreClear)
            {
                width.ObstacleLane = 0f;
                return;
            }
            // Keep the chosen shoulder until the centre corridor is clear, so
            // approaching a prop does not alternate between left and right.
            float lane = width.ObstacleLane;
            if (lane > 0f && room.Right < lane || lane < 0f && room.Left < -lane) lane = 0f;
            if (lane == 0f)
                lane = room.Right > 0f ? room.Right : -room.Left;
            width.ObstacleLane = lane;
            if (lane != 0f) actor.SetPassingLane(lane, false);
            else if (TryKerbLane(actor, 0f, .35f, 1, out lane))
                actor.SetPassingLane(lane, false, true, true);
        }

        private bool TryKerbLane(CityPedestrianActor actor, float blockerSide, float gap, int preferred, out float offset)
        {
            offset = 0f;
            if (vehicleTraffic == null || plan.TerraceLayout == null || actor.IsCrossingRoad) return false;
            var survey = actor.SurveyPassingLanes(ObstacleLookAhead);
            if (survey == null) return false;
            for (int i = 0; i < 6; i++)
            for (int side = preferred, attempt = 0; attempt < 2; attempt++, side = -side)
            {
                float candidate = blockerSide + side * (gap + i * .20f);
                if (Mathf.Abs(candidate) > 1.65f || !survey.CanWalk(candidate, true, vehicleTraffic))
                    continue;
                offset = candidate;
                return true;
            }
            return false;
        }

        private PassingWidth MeasureWidth(CityPedestrianActor actor, int slot, Vector3 centre,
            bool requireSides = true)
        {
            ref var width = ref passingWidths[slot];
            bool current = width.RecheckAt > passingClock && width.From == actor.PreviousNodeIndex &&
                width.To == actor.TargetNodeIndex && (width.Centre - centre).sqrMagnitude < .20f * .20f;
            if (current && (!requireSides || width.SidesMeasured)) return width;
            var survey = actor.SurveyPassingLanes(ObstacleLookAhead, requireSides ? FullLane + .001f : 0f);
            if (survey == null) return default;
            if (!current)
            {
                if (width.From != actor.PreviousNodeIndex || width.To != actor.TargetNodeIndex)
                    width.ObstacleLane = 0f;
                width.SidesMeasured = false;
                width.CentreClear = survey.CanWalk(0f);
                width.Left = width.Right = 0f;
            }
            width.From = actor.PreviousNodeIndex;
            width.To = actor.TargetNodeIndex;
            width.Centre = centre;
            // The overlay publishes a whole group together. Stagger only
            // its first repeat, never the initial probe or a route change.
            width.RecheckAt = passingClock + (width.RecheckAt == 0d ? .18f * ((slot % 12 + 1) / 12f) : .18f);
            if (requireSides || !width.CentreClear)
            {
                width.Right = Available(1f);
                width.Left = Available(-1f);
                width.SidesMeasured = true;
            }
            return width;

            float Available(float sign)
            {
                const float increment = .15f;
                for (int step = 6; step >= 1; step--)
                {
                    float clear = step * increment;
                    if (!survey.CanWalk(sign * clear)) continue;
                    if (step == 6) return clear;
                    float limit = clear + increment;
                    // Resolve narrow remaining strips between the coarse probes.
                    for (int refine = 0; refine < 4; refine++)
                    {
                        float width = (clear + limit) * .5f;
                        if (survey.CanWalk(sign * width)) clear = width;
                        else limit = width;
                    }
                    return clear;
                }
                return 0f;
            }
        }
    }
}
