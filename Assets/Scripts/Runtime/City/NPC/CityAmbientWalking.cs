using System;
using UnityEngine;

namespace BarPromenade
{
    /// <summary>Local walking and right of way for the collider-free street figures.</summary>
    internal sealed class CityAmbientWalking
    {
        internal const float Radius = .25f;
        private const float PassingOffset = .34f;
        private const float BodyMargin = .07f;
        private const float TightBodyMargin = .015f;
        private const float MaximumShoulder = .95f;
        private const float EncounterRange = 1.85f;
        private const float HeightTolerance = 1.1f;

        private readonly CityAmbientWalkPlan plan;
        internal int NodeCount => plan.Graph.Nodes.Count;
        internal readonly CityFootwayRouter Router;
        internal readonly CityFootwayDetours Detours;
        private readonly System.Collections.Generic.List<CityAmbientWalkPlan.Entry> nearby = new();
        private readonly RoadWalkableArea pavement;
        private readonly CityStreetSupportPlan streetSupport;
        private readonly CityPedestrianVehicleTraffic traffic;
        private Collider[] clearanceHits = new Collider[8];

        internal struct Route
        {
            public int Link, Direction;
            public float Along, Offset;
            public float DesiredOffset, NextProbe, Stopped;
            public int YieldTo, Blocker, HeroSide;
            public bool Backing, InPocket, Aligning, WaitingForRetreat, SurfaceBlocked, TightPassing, Kerb;
            internal CityFootwayTrip Trip;
            internal bool WaitingForTraffic;
            internal float CrossingWait;
            public bool IsChild;
            public CityWalkerLoad Cargo;

            public bool NeedsAlignment => Aligning && Mathf.Abs(Offset - DesiredOffset) > .02f;

            public Route(int link, int direction, float along, bool isChild = false) : this()
            {
                Link = link;
                Direction = direction;
                Along = along;
                IsChild = isChild;
            }
        }

        // Positive IDs are background leases, in arrival order. The hero and
        // physical residents have negative IDs and always get right of way.
        internal readonly struct Contact
        {
            public readonly int Id;
            public readonly Vector3 Feet;
            public readonly float Radius;
            public readonly Route Walk;

            public Contact(int id, Vector3 feet, float radius, Route walk = default)
            {
                Id = id;
                Feet = feet;
                Radius = radius;
                Walk = walk;
            }
        }

        internal CityAmbientWalking(CityAmbientWalkPlan plan, RoadWalkableArea pavement,
            CityStreetSupportPlan streetSupport = null, CityPedestrianVehicleTraffic traffic = null,
            IWalkableArea ground = null)
        {
            this.plan = plan;
            this.pavement = pavement;
            this.streetSupport = streetSupport;
            this.traffic = traffic;
            Router = new CityFootwayRouter(plan);
            Detours = new CityFootwayDetours(pavement, streetSupport, traffic, ground);
        }

        internal bool Advance(ref Route walk, int encounter, Vector3 feet, float speed, float delta,
            Contact[] contacts, int count, out Vector3 position, out Vector3 facing, float extraHeroRoom = 0f, Vector3? fleeFrom = null,
            StreetEncounter pass = default, bool heroVisible = true)
        {
            if (walk.Trip != null && walk.Trip.Bypass.Count > 0)
            {
                if (!fleeFrom.HasValue)
                    return AdvanceBypass(ref walk, encounter, feet, speed * delta, delta, contacts, count, out position, out facing);
                walk.Trip.Bypass.Clear();
            }
            walk.NextProbe -= delta;
            if (walk.WaitingForTraffic)
            {
                walk.CrossingWait += delta;
                // Two walkers at opposite kerbs can occupy each other's exit.
                // Leave by a different legal route without entering the road.
                if (walk.CrossingWait >= 6f && walk.Trip?.Next >= 0 && plan.Crossing(walk.Trip.Next))
                {
                    walk.Trip.Avoid(walk.Trip.Next);
                    walk.NextProbe = 0f;
                }
                if (walk.NextProbe <= 0f) walk.WaitingForTraffic = false;
            }
            else walk.CrossingWait = 0f;
            if (walk.NextProbe <= 0f || pass.PassingSide != walk.HeroSide)
            {
                walk.HeroSide = pass.PassingSide;
                ChooseMotion(ref walk, encounter, feet, contacts, count, extraHeroRoom, fleeFrom.HasValue,
                    heroVisible || walk.IsChild);
                walk.NextProbe = .16f;
            }
            if (walk.Kerb && traffic != null && traffic.Blocks(feet, Radius))
            {
                walk.DesiredOffset = 0f;
                walk.SurfaceBlocked = true;
            }

            bool holdProgress = walk.InPocket || walk.WaitingForRetreat || walk.NeedsAlignment;
            int direction = walk.Backing ? -walk.Direction : walk.Direction;
            float end = direction > 0 ? plan.Length(walk.Link) : 0f;
            if (!holdProgress && Mathf.Abs(end - walk.Along) < .02f)
            {
                if (walk.WaitingForTraffic && walk.NextProbe > 0f && walk.SurfaceBlocked)
                {
                    position = feet;
                    plan.Sample(walk.Link, walk.Along, out var heading);
                    facing = direction * heading;
                    return false;
                }
                if (Continue(ref walk, encounter, direction, feet, out bool connected, fleeFrom, speed))
                    direction = walk.Backing ? -walk.Direction : walk.Direction;
                else if (!connected && !walk.Backing && !fleeFrom.HasValue)
                {
                    if (walk.Trip != null && !plan.Crossing(walk.Link) && !plan.IsStair(walk.Link))
                    {
                        if (FindBypass(ref walk, feet, true)) walk.SurfaceBlocked = true;
                        else TurnAround(ref walk);
                    }
                    else walk.Direction = -direction;
                    direction = walk.Direction;
                }
                else
                    walk.SurfaceBlocked = true;
            }

            plan.Sample(walk.Link, walk.Along, out Vector3 axis);
            facing = axis * direction;
            float lateral = Mathf.MoveTowards(walk.Offset, walk.DesiredOffset, delta * (fleeFrom.HasValue ? 1.8f : .9f));
            float stride = speed * delta;
            float next = Mathf.Clamp(walk.Along + direction * stride * (1f - pass.Brake), 0f, plan.Length(walk.Link));
            position = feet;
            bool moving = (!holdProgress && !walk.SurfaceBlocked &&
                    TryStep(ref walk, next, lateral, feet, stride * 1.22f, encounter, contacts, count, out position)) ||
                TryStep(ref walk, walk.Along, lateral, feet, stride, encounter, contacts, count, out position);
            if (moving) facing = CityPedestrianPassingGround.PassingFacing(facing, position - feet);
            walk.Stopped = moving ? 0f : walk.Stopped + delta;
            bool noProgress = walk.Trip != null && walk.Trip.Stuck(direction > 0 ? walk.Along : plan.Length(walk.Link) - walk.Along,
                delta, holdProgress || walk.Backing || walk.Blocker != 0 || walk.WaitingForTraffic ||
                plan.Crossing(walk.Link) || pass.Brake > .5f || fleeFrom.HasValue);
            if (noProgress) walk.Stopped = Mathf.Max(walk.Stopped, walk.Trip.TriedBypass ? 2.6f : .7f);
            if (!fleeFrom.HasValue && !walk.WaitingForTraffic && !walk.Backing && !walk.InPocket &&
                !walk.WaitingForRetreat && walk.Blocker == 0 && !plan.Crossing(walk.Link) && pass.Brake < .9f &&
                walk.Stopped > .65f && (walk.Trip == null || walk.Trip.Bypass.Count == 0))
            {
                if (walk.Trip != null && !plan.IsStair(walk.Link) && Detours.Available &&
                    !walk.Trip.TriedBypass)
                {
                    walk.Trip.TriedBypass = true;
                    FindBypass(ref walk, feet, false);
                }
                if (walk.Stopped > 2.5f && (walk.Trip == null || walk.Trip.Bypass.Count == 0))
                    TurnAround(ref walk);
            }
            else if (moving && walk.Trip != null) walk.Trip.TriedBypass = false;
            return moving;
        }

        internal void ReleaseCrossing(Transform owner) => traffic?.ReleaseExit(owner, crossing: true);

        private bool Touches(int index, int node)
        {
            var link = plan.Graph.Links[index];
            return link.FirstNodeIndex == node || link.SecondNodeIndex == node;
        }

        private static void TurnAround(ref Route walk)
        {
            walk.Trip?.Avoid(walk.Link);
            walk.Direction = -walk.Direction;
            walk.NextProbe = walk.Stopped = 0;
            walk.SurfaceBlocked = false;
        }

        private bool FindBypass(ref Route walk, Vector3 feet, bool deadEnd)
        {
            if (!Detours.Available || walk.Cargo is CityWalkerLoad.Cycle or CityWalkerLoad.Cart) return false;
            var path = walk.Trip.Bypass;
            int link = walk.Link;
            int direction = walk.Direction;
            float along = Mathf.Clamp(walk.Along + direction * 3f, 0, plan.Length(link));
            if (deadEnd)
            {
                // Only bridge a real gap to a nearby forward public pavement.
                // Never use this to bypass a forbidden branch or a traffic hold.
                if (walk.IsChild) return false;
                plan.CollectEntries(feet, 6f, nearby);
                Vector3 forward = plan.Sample(link, walk.Along, out var tangent);
                float best = 36;
                int selected = -1;
                foreach (var entry in nearby)
                {
                    Vector3 delta = entry.Position - feet;
                    if (entry.Link == link || entry.Link == walk.Trip.Ban || plan.IsPlaygroundLink(entry.Link) ||
                        Mathf.Abs(delta.y) > .45f || Vector3.Dot(entry.Position - forward, tangent * direction) <= .2f ||
                        delta.sqrMagnitude >= best) continue;
                    best = delta.sqrMagnitude;
                    selected = entry.Link;
                    along = entry.Distance;
                }
                if (selected < 0) return false;
                link = selected;
                plan.Sample(link, along, out var next);
                if (Vector3.Dot(next, tangent) < 0) direction *= -1;
            }
            else if (Mathf.Abs(walk.Along - along) < .9f && walk.Trip.Next >= 0)
            {
                int next = walk.Trip.Next;
                plan.GetContinuations(link, direction, out int node);
                if (!Touches(next, node) || plan.Crossing(next) || plan.IsStair(next)) return false;
                link = next;
                direction = plan.DirectionFrom(link, node);
                along = direction > 0 ? Mathf.Min(2f, plan.Length(link)) : Mathf.Max(0, plan.Length(link) - 2f);
            }
            path.Rejoin = link;
            path.Direction = direction;
            return Detours.Find(path, feet, plan.Sample(link, along, out _), Radius, !walk.IsChild);
        }

        private bool AdvanceBypass(ref Route walk, int encounter, Vector3 feet, float stride, float delta,
            Contact[] contacts, int count, out Vector3 position, out Vector3 facing)
        {
            var path = walk.Trip.Bypass;
            Vector3 target = path.Target;
            Vector3 step = Vector3.MoveTowards(feet, target, stride);
            plan.Sample(walk.Link, walk.Along, out var axis);
            facing = axis * walk.Direction;
            position = feet;
            if (!ClearsContacts(feet, step, encounter, contacts, count) ||
                !Detours.Step(feet, step, Radius, !walk.IsChild, out position))
            {
                position = feet;
                if ((path.Stalled += delta) > 1f)
                {
                    path.Clear();
                    walk.NextProbe = 0;
                    walk.Along = plan.ProjectDistance(walk.Link, feet);
                    Vector3 centre = plan.Sample(walk.Link, walk.Along, out var tangent);
                    walk.Offset = Vector3.Dot(feet - centre, Vector3.Cross(Vector3.up, tangent));
                }
                return false;
            }
            path.Stalled = 0;
            Vector3 move = Vector3.ProjectOnPlane(position - feet, Vector3.up);
            if (move.sqrMagnitude > 1e-8f) facing = move.normalized;
            if (PlanarSquared(position - target) < .0004f && --path.Count == 0)
            {
                if (walk.Link != path.Rejoin) walk.Trip.Enter(walk.Link, path.Rejoin, plan.Length(walk.Link));
                walk = new Route(path.Rejoin, path.Direction, plan.ProjectDistance(path.Rejoin, position), walk.IsChild)
                    { Trip = walk.Trip, Cargo = walk.Cargo };
            }
            return move.sqrMagnitude > 1e-8f;
        }

        private void ChooseMotion(ref Route walk, int encounter, Vector3 feet, Contact[] contacts, int count, float extraHeroRoom, bool fleeing, bool heroVisible)
        {
            Vector3 centre = plan.Sample(walk.Link, walk.Along, out Vector3 axis);
            Vector3 travel = axis * walk.Direction;
            Vector3 right = Vector3.Cross(Vector3.up, axis);
            if (fleeing && ChooseEscapeLane(ref walk, encounter, feet, centre, travel, right, contacts, count)) return;
            Contact peer = fleeing ? default : FindEncounter(walk, encounter, feet, travel, contacts, count, extraHeroRoom, heroVisible);
            bool finishAlignment = walk.Aligning && walk.YieldTo == peer.Id;
            walk.Backing = walk.InPocket = walk.Aligning = walk.WaitingForRetreat = false;
            walk.SurfaceBlocked = false;
            walk.TightPassing = false;
            walk.Blocker = peer.Id;
            if (peer.Id == 0)
            {
                walk.YieldTo = 0;
                if (Fits(walk, feet, 0f, .55f)) walk.DesiredOffset = 0f;
                else if (!TryFindShoulder(walk, feet, 0f, .20f, .55f, out walk.DesiredOffset))
                {
                    if (!fleeing && TryFindShoulder(walk, feet, 0f, .35f, .55f, out walk.DesiredOffset, kerb: true)) walk.Kerb = true;
                    else { walk.DesiredOffset = walk.Offset; walk.SurfaceBlocked = true; }
                }
                return;
            }

            if (walk.YieldTo == 0 && peer.Id > 0 && !peer.Walk.Backing && peer.Walk.YieldTo == 0)
            {
                plan.Sample(peer.Walk.Link, peer.Walk.Along, out Vector3 peerAxis);
                if (Vector3.Dot(travel, peerAxis * peer.Walk.Direction) < -.5f)
                {
                    var self = new Contact(encounter, feet, Radius, walk);
                    // Both walkers must be able to reach their shoulder from
                    // where they are now, even when they meet off centre.
                    for (int side = 1; side >= -1; side -= 2)
                    {
                        float offset = side * walk.Direction * PassingOffset;
                        if (!Fits(walk, feet, offset, .55f, peer) ||
                            !Fits(peer.Walk, peer.Feet, side * peer.Walk.Direction * PassingOffset, .55f, self))
                            continue;
                        walk.DesiredOffset = offset;
                        return;
                    }
                }
            }

            if (peer.Id > encounter)
            {
                walk.YieldTo = 0;
                float ahead = Vector3.Dot(peer.Feet - feet, travel);
                float room = Radius + peer.Radius + BodyMargin + .18f;
                // Following a retreating walker at the same pace closes the
                // space they need to change sides, even if both are moving.
                walk.WaitingForRetreat = peer.Walk.YieldTo == encounter &&
                    (peer.Walk.Backing || peer.Walk.NeedsAlignment) && ahead >= 0f && ahead < room;
                walk.DesiredOffset = !walk.WaitingForRetreat && Fits(walk, feet, 0f, .55f, peer) ? 0f : walk.Offset;
                return;
            }

            float peerSide = Vector3.Dot(peer.Feet - centre, right);
            float longitudinal = Vector3.Dot(peer.Feet - feet, travel);
            float separation = Radius + peer.Radius + BodyMargin + .025f;
            walk.YieldTo = peer.Id;
            bool canPass = peer.Id == -1 && extraHeroRoom > 0f &&
                TryFindShoulder(walk, feet, peerSide, separation + extraHeroRoom, .55f, out walk.DesiredOffset, peer);
            if (!canPass) canPass = TryFindShoulder(walk, feet, peerSide, separation, .55f, out walk.DesiredOffset, peer);
            if (!canPass && peer.Id < 0)
            {
                float tight = Radius + peer.Radius + TightBodyMargin + .025f;
                canPass = TryFindShoulder(walk, feet, peerSide, tight, .55f, out walk.DesiredOffset, peer, TightBodyMargin);
                walk.TightPassing = canPass;
                if (!canPass && !(walk.IsChild && extraHeroRoom > 0f) &&
                    TryFindShoulder(walk, feet, peerSide, separation, .55f, out walk.DesiredOffset, peer, kerb: true))
                    canPass = walk.Kerb = true;
            }
            if (canPass)
            {
                // If the open shoulder is across the peer's track, finish
                // changing sides before using up the gap opened by backing.
                bool crossingTrack = (walk.Offset - peerSide) * (walk.DesiredOffset - peerSide) <= 0f;
                walk.Aligning = finishAlignment || crossingTrack && Mathf.Abs(longitudinal) < separation + .3f;
                return;
            }
            walk.InPocket = TryFindShoulder(walk, feet, peerSide, separation, 0f, out walk.DesiredOffset, peer);
            if (walk.InPocket) return;

            walk.Backing = longitudinal >= 0f;
            walk.DesiredOffset = walk.Offset;
            walk.SurfaceBlocked = !Fits(walk, feet, walk.Offset, walk.Backing ? -.4f : .4f, peer, kerb: walk.Kerb);
        }

        private bool ChooseEscapeLane(ref Route walk, int encounter, Vector3 feet, Vector3 centre,
            Vector3 travel, Vector3 right, Contact[] contacts, int count)
        {
            Contact blocker = default;
            float nearest = 2.7f;
            for (int i = 0; i < count; i++)
            {
                var peer = contacts[i];
                if (peer.Id == 0 || peer.Id == encounter || Mathf.Abs(feet.y - peer.Feet.y) > HeightTolerance) continue;
                float ahead = Vector3.Dot(peer.Feet - feet, travel);
                float gap = Radius + peer.Radius + BodyMargin;
                float side = Vector3.Dot(peer.Feet - centre, right);
                bool clearing = walk.YieldTo == peer.Id;
                if (ahead < (clearing ? -gap : -.05f) || ahead > nearest ||
                    Mathf.Abs(side) > gap && Mathf.Abs(side - walk.Offset) > gap && !clearing) continue;
                blocker = peer;
                nearest = ahead;
            }
            if (blocker.Id == 0) return false;

            float room = Radius + blocker.Radius + BodyMargin + .05f;
            float obstacleSide = Vector3.Dot(blocker.Feet - centre, right);
            int firstSide = walk.YieldTo == blocker.Id && Mathf.Abs(walk.DesiredOffset - obstacleSide) >= room - .02f
                ? (walk.DesiredOffset >= obstacleSide ? 1 : -1) : (walk.Offset >= obstacleSide ? 1 : -1);
            walk.YieldTo = walk.Blocker = blocker.Id;
            walk.Backing = walk.InPocket = walk.Aligning = walk.WaitingForRetreat = walk.TightPassing = false;
            float aheadDistance = Mathf.Clamp(nearest + room, .45f, 2.7f);
            float aheadAlong = Mathf.Clamp(walk.Along + aheadDistance * walk.Direction, 0f, plan.Length(walk.Link));
            for (int n = 0; n < 6; n++)
            {
                int side = (n & 1) == 0 ? firstSide : -firstSide;
                float lane = obstacleSide + side * (room + n / 2 * .16f);
                if (Mathf.Abs(lane) > 1.35f) continue;
                Vector3 shoulder = Point(walk.Link, walk.Along, lane);
                Vector3 beyond = Point(walk.Link, aheadAlong, lane);
                if (!ClearsContacts(feet, shoulder, encounter, contacts, count) ||
                    !ClearsContacts(shoulder, beyond, encounter, contacts, count) ||
                    !Fits(walk, feet, lane, aheadDistance)) continue;
                walk.DesiredOffset = lane;
                walk.Aligning = nearest < room + .35f && Mathf.Abs(walk.Offset - obstacleSide) < room - .02f;
                walk.SurfaceBlocked = false;
                return true;
            }
            walk.DesiredOffset = walk.Offset;
            walk.SurfaceBlocked = true;
            return true;
        }

        private static bool ClearsContacts(Vector3 from, Vector3 to, int encounter, Contact[] contacts, int count)
        {
            for (int i = 0; i < count; i++)
                if (contacts[i].Id != encounter && !ClearsBody(from, to, contacts[i], BodyMargin)) return false;
            return true;
        }

        private Contact FindEncounter(Route walk, int encounter, Vector3 feet, Vector3 travel,
            Contact[] contacts, int count, float extraHeroRoom, bool heroVisible)
        {
            Contact nearest = default;
            float best = float.PositiveInfinity;
            Vector3 right = Vector3.Cross(Vector3.up, travel);
            for (int i = 0; i < count; i++)
            {
                Contact peer = contacts[i];
                if (peer.Id == 0 || peer.Id == encounter) continue;
                Vector3 offset = peer.Feet - feet;
                float gap = Radius + peer.Radius + BodyMargin;
                if (Mathf.Abs(offset.y) > HeightTolerance) continue;
                float distance = PlanarSquared(offset);
                if (peer.Id == -1 && !heroVisible && distance > gap * gap) continue;
                if (peer.Id == walk.Blocker && walk.Stopped >= .24f && distance < (gap + .1f) * (gap + .1f))
                    return peer;
                float along = Vector3.Dot(offset, travel);
                if (along < -gap - .05f && !(peer.Id == -1 && walk.HeroSide != 0) ||
                    Mathf.Abs(Vector3.Dot(offset, right)) > gap + (walk.Kerb ? 1.1f : PassingOffset))
                    continue;
                if (peer.Id == walk.YieldTo && distance < 7f * 7f) return peer;
                float range = peer.Id == -1 && extraHeroRoom > 0f ? 4.5f : EncounterRange;
                if (distance >= best || distance >= range * range) continue;
                if (peer.Id > 0 && !peer.Walk.Backing)
                {
                    plan.Sample(peer.Walk.Link, peer.Walk.Along, out Vector3 peerAxis);
                    if (Vector3.Dot(travel, peerAxis * peer.Walk.Direction) > .5f) continue;
                }
                nearest = peer;
                best = distance;
            }
            return nearest;
        }

        private bool TryFindShoulder(Route walk, Vector3 feet, float blockerSide, float gap, float lookAhead,
            out float offset, Contact peer = default, float margin = BodyMargin, bool kerb = false)
        {
            // Keep a working shoulder and probe intermediate widths on both
            // sides. A kerb or a post can rule out the nominal offset alone.
            offset = walk.DesiredOffset;
            if (kerb && (traffic == null || streetSupport == null || plan.IsStair(walk.Link) ||
                plan.Crossing(walk.Link))) return false;
            if (Mathf.Abs(offset - blockerSide) >= gap && Fits(walk, feet, offset, lookAhead, peer, margin, kerb)) return true;
            int preferred = blockerSide > walk.Offset ? -1 : blockerSide < walk.Offset ? 1 : walk.Direction;
            if (peer.Id == -1 && walk.HeroSide != 0) preferred = walk.Direction * walk.HeroSide;
            for (int probe = 0; probe < 7; probe++)
            {
                float distance = gap + probe * (kerb ? .20f : .12f);
                for (int side = preferred, attempt = 0; attempt < 2; attempt++, side = -side)
                {
                    offset = blockerSide + side * distance;
                    if (Mathf.Abs(offset) <= (kerb ? 1.65f : MaximumShoulder) &&
                        Fits(walk, feet, offset, lookAhead, peer, margin, kerb)) return true;
                }
            }
            offset = 0f;
            return false;
        }

        private bool Fits(Route walk, Vector3 feet, float offset, float lookAhead,
            Contact peer = default, float margin = BodyMargin, bool kerb = false)
        {
            Vector3 current = Point(walk.Link, walk.Along, offset);
            Vector3 centre = Point(walk.Link, walk.Along, 0f);
            bool returning = walk.Kerb && Mathf.Abs(offset) < Mathf.Abs(walk.Offset);
            if (!ClearsBody(feet, current, peer, margin) || !CanTraverse(feet, current, centre, kerb || returning, returning))
                return false;
            if (lookAhead == 0f) return true;
            float ahead = Mathf.Clamp(walk.Along + lookAhead * walk.Direction, 0f, plan.Length(walk.Link));
            return CanTraverse(current, Point(walk.Link, ahead, offset), centre, kerb);
        }

        private bool TryStep(ref Route walk, float along, float offset, Vector3 feet, float stride,
            int encounter, Contact[] contacts, int count, out Vector3 position)
        {
            position = feet;
            Vector3 target = Point(walk.Link, along, offset);
            Vector2 moved = Vector2.MoveTowards(new Vector2(feet.x, feet.z), new Vector2(target.x, target.z), stride);
            Vector3 next = new Vector3(moved.x, feet.y, moved.y);
            float progress = plan.ProjectDistance(walk.Link, next);
            Vector3 centre = plan.Sample(walk.Link, progress, out Vector3 axis);
            next.y = centre.y;
            if (PlanarSquared(next - feet) < .0000001f || !TryFooting(next, centre, walk.Kerb,
                Mathf.Abs(offset) < Mathf.Abs(walk.Offset), out next))
                return false;
            bool wheels = walk.Cargo is CityWalkerLoad.Cart or CityWalkerLoad.Cycle;
            Vector3 ahead = axis * walk.Direction;
            if (wheels && !FitsWheels(next, ahead, walk.Cargo))
            {
                walk.SurfaceBlocked = true;
                return false;
            }
            Vector3 load = walk.Cargo == CityWalkerLoad.Cart ? ahead*.67f :
                ahead*.35f + Vector3.Cross(Vector3.up, ahead)*.37f;
            for (int i = 0; i < count; i++)
            {
                Contact peer = contacts[i];
                if (peer.Id == encounter) continue;
                if (wheels && !ClearsBody(feet + load, next + load, peer, BodyMargin))
                {
                    walk.Blocker = peer.Id;
                    return false;
                }
                float margin = walk.TightPassing && peer.Id == walk.YieldTo ? TightBodyMargin : BodyMargin;
                if (!ClearsBody(feet, next, peer, margin))
                {
                    walk.Blocker = peer.Id;
                    return false;
                }
            }

            position = next;
            walk.Along = progress;
            walk.Offset = Vector3.Dot(next - centre, Vector3.Cross(Vector3.up, axis));
            if (walk.Kerb && Mathf.Abs(walk.Offset) < .2f) walk.Kerb = false;
            return true;
        }

        internal static bool ClearsBody(Vector3 from, Vector3 to, Contact peer, float margin)
        {
            if (peer.Id == 0 || Mathf.Abs(to.y - peer.Feet.y) > HeightTolerance) return true;
            Vector3 offset = from - peer.Feet;
            Vector3 step = to - from;
            float toward = -(offset.x * step.x + offset.z * step.z);
            // A peer that has already stepped inside our margin can still
            // be cleared by a step whose distance only increases.
            if (toward <= 0f) return true;
            float closest = Mathf.Min(1f, toward / PlanarSquared(step));
            float gap = Radius + peer.Radius + margin;
            return PlanarSquared(offset + step * closest) >= gap * gap;
        }

        private bool Continue(ref Route walk, int encounter, int direction, Vector3 feet, out bool connected, Vector3? fleeFrom, float speed)
        {
            plan.Sample(walk.Link, walk.Along, out Vector3 incoming);
            incoming *= direction;
            int best = -1, nextDirection = 1;
            float bestScore = float.NegativeInfinity, bestOffset = 0f;
            bool bestKerb = false;
            connected = false;
            bool keepLane = walk.YieldTo != 0 || walk.Kerb;
            var neighbours = plan.GetContinuations(walk.Link, direction, out int node);
            CityFootwayTrip trip = walk.Trip;
            int preferred = -1;
            if (trip != null && !walk.Backing && !fleeFrom.HasValue)
            {
                if (trip.Next >= 0 && !Touches(trip.Next, node)) trip.Clear();
                if (trip.Next < 0 && (!plan.Crossing(walk.Link) || plan.Graph.Nodes[node].IsCrosswalkEntry))
                {
                    uint seed = CityPedestrianStableHash.Combine((uint)encounter, (uint)++trip.Serial);
                    if (trip.Goal < 0 || trip.Goal == node ||
                        !Router.Find(trip, node, walk.Link, walk.IsChild, walk.Cargo, seed, trip.Goal))
                        Router.Find(trip, node, walk.Link, walk.IsChild, walk.Cargo, seed);
                }
                preferred = trip.Next;
            }
            walk.WaitingForTraffic = false;
            for (int i = 0; i < neighbours.Count; i++)
            {
                int link = neighbours[i];
                if (link == walk.Link || !plan.Allows(link, walk.IsChild, walk.Cargo) ||
                    trip != null && link == trip.Ban && !walk.Backing ||
                    plan.Crossing(link) && !plan.Crossing(walk.Link) && (preferred != link || walk.Backing))
                    continue;
                connected = true;
                int candidateDirection = plan.DirectionFrom(link, node);
                float distance = candidateDirection > 0 ? 0f : plan.Length(link);
                plan.Sample(link, distance, out Vector3 axis);
                float score = Vector3.Dot(incoming, axis * candidateDirection);
                if (fleeFrom.HasValue)
                    score += 4f * Vector3.Dot((feet - fleeFrom.Value).normalized, axis * candidateDirection);
                else if (walk.IsChild && !walk.Backing && !plan.IsPlaygroundLink(walk.Link) && plan.IsPlaygroundLink(link))
                    score += 2.1f;
                uint choice = CityPedestrianStableHash.Combine((uint)encounter, (uint)node);
                if (!walk.Backing && (choice & 3u) == 0 && plan.IsStair(link) && !plan.IsStair(walk.Link)) score += 1.15f;
                if (link == preferred) score += 8f;
                if (score <= bestScore || !TryJoin(link, distance + candidateDirection * .32f, feet, keepLane, walk.Kerb,
                    out float offset, out bool kerb)) continue;
                best = link;
                bestScore = score;
                bestOffset = offset;
                bestKerb = kerb;
                nextDirection = candidateDirection;
            }
            if (best < 0) return false;
            if (trip != null && plan.Crossing(best) && !plan.Crossing(walk.Link) && traffic != null)
            {
                int exit = plan.CrossingExit(best, node);
                Vector3 target = plan.Graph.Nodes[exit].Position;
                if (traffic.BlocksCrossing(feet, target, Radius, speed) ||
                    !traffic.ExitAvailable(trip.Owner, target, Radius) || !HasClearance(target))
                {
                    walk.WaitingForTraffic = true;
                    return false;
                }
                traffic.ReserveExit(trip.Owner, target, Radius, crossing: true);
            }
            if (trip != null && plan.Crossing(walk.Link) && !plan.Crossing(best))
                traffic?.ReleaseExit(trip.Owner, crossing: true);
            trip?.Enter(walk.Link, best, plan.Length(walk.Link));
            // A short link can end before the yielding walker has made
            // enough room. Keep the encounter and the intended direction
            // while backing across that join.
            if (!keepLane) walk = new Route(best, nextDirection, 0f, walk.IsChild) { Cargo = walk.Cargo, Trip = trip };
            walk.Link = best;
            walk.CrossingWait = 0f;
            walk.Direction = walk.Backing ? -nextDirection : nextDirection;
            walk.Along = plan.ProjectDistance(best, feet);
            Vector3 centre = plan.Sample(best, walk.Along, out Vector3 tangent);
            walk.Offset = Vector3.Dot(feet - centre, Vector3.Cross(Vector3.up, tangent));
            walk.DesiredOffset = bestOffset;
            walk.Kerb = bestKerb;
            walk.SurfaceBlocked = false;
            walk.NextProbe = keepLane ? 0f : .16f;
            return true;
        }

        private bool TryJoin(int link, float along, Vector3 feet, bool keepLane, bool leavingKerb, out float offset, out bool kerb)
        {
            kerb = false;
            if (keepLane)
            {
                bool allowKerb = leavingKerb && !plan.IsStair(link);
                Vector3 centre = plan.Sample(link, Mathf.Clamp(along, 0f, plan.Length(link)), out Vector3 tangent);
                float lateral = Vector3.Dot(feet - centre, Vector3.Cross(Vector3.up, tangent));
                if (Mathf.Abs(lateral) <= (allowKerb ? 1.65f : MaximumShoulder) &&
                    CanTraverse(feet, Point(link, along, lateral), centre, allowKerb))
                {
                    offset = lateral;
                    kerb = allowKerb;
                    return true;
                }
            }
            offset = 0f;
            if (CanTraverse(feet, Point(link, along, 0f))) return true;
            for (int i = 1; i <= 4; i++)
            for (int side = 1; side >= -1; side -= 2)
            {
                offset = side * i * .18f;
                if (CanTraverse(feet, Point(link, along, offset))) return true;
            }
            return false;
        }

        private bool CanTraverse(Vector3 from, Vector3 to, Vector3 centre = default, bool kerb = false, bool returning = false)
        {
            int steps = Mathf.Max(1, Mathf.CeilToInt(Vector3.Distance(from, to) / .2f));
            for (int step = 1; step <= steps; step++)
                if (!TryFooting(Vector3.Lerp(from, to, step / (float)steps), centre, kerb, returning, out _)) return false;
            return true;
        }

        private Vector3 Point(int link, float along, float offset)
        {
            Vector3 centre = plan.Sample(link, Mathf.Clamp(along, 0f, plan.Length(link)), out Vector3 axis);
            return centre + Vector3.Cross(Vector3.up, axis) * offset;
        }

        internal bool TryEncounterStep(ref Route walk, int encounter, Vector3 from, Vector3 step,
            Contact[] contacts, int count, out Vector3 next)
        {
            next = from + step;
            float along = plan.ProjectDistance(walk.Link, next);
            Vector3 centre = plan.Sample(walk.Link, along, out Vector3 axis);
            next.y = centre.y;
            if (!TryFooting(next, centre, false, false, out next)) return false;
            for (int i = 0; i < count; i++)
                if (contacts[i].Id != encounter && !ClearsBody(from, next, contacts[i], TightBodyMargin))
                    return false;
            walk.Along = along;
            walk.Offset = Vector3.Dot(next - centre, Vector3.Cross(Vector3.up, axis));
            walk.NextProbe = 0f;
            return true;
        }

        internal bool FitsWheels(Vector3 feet, Vector3 forward, CityWalkerLoad cargo)
        {
            if (cargo == CityWalkerLoad.Cart) return HasClearance(feet + forward*.64f) &&
                HasClearance(feet + forward*.85f);
            Vector3 axle = feet + Vector3.Cross(Vector3.up,forward)*.37f;
            return HasClearance(axle - forward*.36f) && HasClearance(axle + forward*.55f);
        }

        internal bool HasClearance(Vector3 feet) => TryFooting(feet, default, false, false, out _);

        private bool TryFooting(Vector3 desired, Vector3 centre, bool kerb, bool returning, out Vector3 feet)
        {
            feet = desired;
            if (!pavement.Contains(feet, Radius) && (!kerb || !CityPedestrianPassingGround.TryKerb(
                streetSupport, traffic, centre, desired, Radius, returning, out feet))) return false;
            Vector3 lower = feet + Vector3.up * (Radius + .08f), upper = feet + Vector3.up * 1.43f;
            int count;
            while ((count = Physics.OverlapCapsuleNonAlloc(lower, upper, Radius, clearanceHits,
                       CityPedestrianCollision.NonPedestrianMask, QueryTriggerInteraction.Ignore)) == clearanceHits.Length)
                Array.Resize(ref clearanceHits, clearanceHits.Length * 2);
            for (int i = 0; i < count; i++)
                if (!(clearanceHits[i] is CharacterController)) return false;
            return true;
        }

        private static float PlanarSquared(Vector3 offset) => offset.x * offset.x + offset.z * offset.z;
    }
}
