using System;
using UnityEngine;

namespace BarPromenade
{
    internal sealed partial class CityMilitaryDuty
    {
        // Only patrol objectives are authored. Bind them to public sidewalk
        // nodes once. Curved pavement, stair heights and diversions continue
        // to come from the city graph, never from a direct line between goals.
        private sealed class Patrol
        {
            internal readonly int Link, Direction;
            internal readonly int[] Nodes;
            internal readonly Vector3[] Targets;
            internal readonly float[] Distance = new float[2];
            internal readonly Vector3[] Position = new Vector3[2];
            internal readonly Quaternion Facing;

            internal Patrol(CityGameRoot city, int region)
            {
                var layout = city.Layout;
                var graph = city.PedestrianPlan;
                Vector3 park = layout.Park.Center;
                Vector3 store = layout.Supermarket.SidewalkArrivalPosition;
                Vector3 bar = layout.LowerResidentialLot.SidewalkArrivalPosition;
                foreach (var lot in layout.BuildingLots)
                    if (lot.IsBar) { bar = lot.SidewalkArrivalPosition; break; }
                Targets = region switch
                {
                    0 => new[] { new Vector3(-100, 0, 155), new Vector3(-68, 5, 114), new Vector3(-114, 8, -146),
                        new Vector3(-30, 0, 25), new Vector3(-15, 0, 149) },
                    1 => new[] { bar, store, new Vector3(135, 8, -58), new Vector3(60, 0, -64) },
                    2 => new[] { new Vector3(121, 13, 57), park + new Vector3(47, 0, 46),
                        park + new Vector3(-19, 0, -48), park + new Vector3(53, 0, -36) },
                    4 => new[] { new Vector3(-92, 7, -104), bar, park, new Vector3(-112, 6, 48) },
                    5 => new[] { new Vector3(143, 7, -70), store, new Vector3(76, 0, 94), park },
                    6 => new[] { new Vector3(-103, 33, -319), new Vector3(39, 40, -366),
                        new Vector3(93, 30, -271), new Vector3(-78, 30, -270) },
                    _ => new[] { new Vector3(50, 40, -357), new Vector3(-43, 40, -363), new Vector3(-98, 35, -325),
                        new Vector3(-87, 30, -263), new Vector3(95, 30, -270) }
                };
                Nodes = new int[Targets.Length];
                var scores = new float[Targets.Length];
                Array.Fill(scores, float.PositiveInfinity);
                Link = -1;
                float spawnScore = float.PositiveInfinity;
                for (int i = 0; i < graph.Links.Count; i++)
                {
                    var link = graph.Links[i];
                    if (link.Kind != CityPedestrianLinkKind.Sidewalk || !CityAmbientWalkPlan.IsPublic(link) ||
                        link.Id.StartsWith("hill:", StringComparison.Ordinal) != (region == 3 || region == 6)) continue;
                    Vector3 a = graph.Nodes[link.FirstNodeIndex].Position;
                    Vector3 b = graph.Nodes[link.SecondNodeIndex].Position;
                    for (int j = 0; j < Targets.Length; j++)
                    {
                        float first = (Targets[j] - a).sqrMagnitude, second = (Targets[j] - b).sqrMagnitude;
                        if (Mathf.Min(first, second) >= scores[j]) continue;
                        scores[j] = Mathf.Min(first, second);
                        Nodes[j] = first < second ? link.FirstNodeIndex : link.SecondNodeIndex;
                    }
                    float length = link.Path?.Length ?? Vector3.ProjectOnPlane(b - a, Vector3.up).magnitude;
                    if (length < 5f) continue;
                    Vector3 center = Sample(length * .5f);
                    float score = (Targets[0] - center).sqrMagnitude;
                    if (score >= spawnScore) continue;
                    int sign = (Targets[1] - a).sqrMagnitude < (Targets[1] - b).sqrMagnitude ? -1 : 1;
                    float leader = length * .5f + .95f * sign, partner = length * .5f - .95f * sign;
                    Vector3 front = Sample(leader), back = Sample(partner);
                    if (!Clear(front) || !Clear(back) || NearPlatform(city, center)) continue;
                    Link = i;
                    Direction = sign;
                    Distance[0] = leader;
                    Distance[1] = partner;
                    Position[0] = front;
                    Position[1] = back;
                    Facing = Quaternion.LookRotation(Vector3.ProjectOnPlane(front - back, Vector3.up));
                    spawnScore = score;

                    Vector3 Sample(float along)
                    {
                        var line = Vector3.Lerp(a, b, along / length);
                        if (link.Path == null) return line;
                        var p = link.Path.SampleDistance(along).Position;
                        return new Vector3(p.x, link.PathHeightSampler?.Invoke(p) ?? line.y, p.y);
                    }
                }
                if (Link < 0) throw new InvalidOperationException("No clear pavement for patrol " + region);
            }

            internal static bool NearPlatform(CityGameRoot city, Vector3 feet)
            {
                for (int l = 0; l < city.BusPlans.Count; l++)
                {
                    var stops = city.BusPlans[l].Stops;
                    for (int i = 0; i < stops.Count; i++)
                        if ((feet - stops[i].ShelterPosition).sqrMagnitude < 81f) return true;
                }
                return false;
            }

            internal static bool Clear(Vector3 feet) => !Physics.CheckCapsule(feet + Vector3.up * .34f,
                feet + Vector3.up * 1.4f, .27f, ~0, QueryTriggerInteraction.Ignore);
        }

        private Patrol[] pairs;
        private float nextShiftCheck;

        // Reserve the models and routes during composition. Hand over whole pairs
        // out of sight, away from crossings, without respawning them on the hero.
        private void RefreshShift(bool initial)
        {
            if (!initial && seconds < nextShiftCheck) return;
            bool relief = GameSessionState.GameTimeOfDayMinutes < CityPowerSchedule.Restore;
            nextShiftCheck = seconds + .35f;
            for (int i = regularPairs; i < pairs.Length; i++)
            {
                int first = i * 2;
                if (soldiers[first].Root.gameObject.activeSelf == relief) continue;
                if (!initial && (!CanChange(soldiers[first]) || !CanChange(soldiers[first + 1]))) continue;
                PatrolCount += relief ? 1 : -1;
                for (int j = first; j <= first + 1; j++)
                {
                    Transform member = soldiers[j].Root;
                    if (!relief)
                    {
                        city.AmbientPedestrians.Movement.ReleaseCrossing(member);
                        NpcFootstepSources.Unregister(member);
                    }
                    member.gameObject.SetActive(relief);
                    if (relief) NpcFootstepSources.Register(member);
                }
            }

            bool CanChange(Soldier man)
            {
                Vector3 feet = man.Root.position;
                if ((city.Player.GameObject.transform.position - feet).sqrMagnitude < 18f * 18f) return false;
                if (!city.Visibility.CanChangeAmbientBodyAt(feet)) return false;
                var plan = city.AmbientPedestrians.WalkPlan;
                if (plan.Crossing(man.Walk.Link) || plan.IsStair(man.Walk.Link)) return false;
                return !relief || (Patrol.Clear(feet) &&
                    city.AmbientPedestrians.ClearsAmbientBodies(feet, Vector3.zero, CityAmbientWalking.Radius));
            }
        }

        internal int Collect(CityAmbientWalking.Contact[] contacts, int offset)
        {
            for (int i = 0; i < soldiers.Length; i++)
            {
                Soldier man = soldiers[i];
                if (!man.Root.gameObject.activeSelf) continue;
                man.ContactSlot = offset;
                int id = i < pairs.Length * 2 ? man.Encounter : -man.Encounter;
                contacts[offset++] = new CityAmbientWalking.Contact(id, man.Root.position,
                    CityAmbientWalking.Radius, man.Walk);
            }
            return offset;
        }

        internal bool ClearOfPatrol(Transform owner, Vector3 point, float radius)
        {
            float gap = radius + CityAmbientWalking.Radius + .12f;
            foreach (var man in soldiers)
            {
                if (!man.Root.gameObject.activeSelf) continue;
                Vector3 d = man.Root.position - point;
                if (owner != man.Root && Mathf.Abs(d.y) < 1.5f && d.x * d.x + d.z * d.z < gap * gap)
                    return false;
            }
            return true;
        }

        private void March(CityAmbientPedestrians street, CityAmbientWalking.Contact[] contacts,
            int count, int first, Patrol pair, float delta)
        {
            var plan = street.WalkPlan;
            for (int j = 0; j < 2; j++)
            {
                Soldier man = soldiers[first + j];
                Soldier partner = soldiers[first + 1 - j];
                Vector3 feet = man.Root.position;
                float gap = Vector3.Distance(feet, partner.Root.position);
                ref var walk = ref man.Walk;
                // Rejoin at the next shared objective after a split crossing.
                if (j == 1 && gap > 10f) man.Goal = partner.Goal;
                int goal = pair.Nodes[man.Goal];
                bool free = !plan.Crossing(walk.Link) && !plan.IsStair(walk.Link) && !walk.Backing &&
                    walk.Trip.Bypass.Count == 0 && !walk.WaitingForTraffic && !walk.Kerb;
                man.Speed = 0f;
                if (free && (plan.Graph.Nodes[goal].Position - feet).sqrMagnitude < 1.1f)
                {
                    man.Inspection = pair.Targets[man.Goal];
                    man.Goal = (man.Goal + 1) % pair.Nodes.Length;
                    goal = pair.Nodes[man.Goal];
                    man.Stop = Patrol.NearPlatform(city, feet) ? 0 : j == 0 ? 3.9f : 2.1f;
                }
                if (walk.Trip.Goal != goal)
                {
                    walk.Trip.Clear();
                    walk.Trip.Goal = goal;
                }

                float speed = j == 0 ? 1.14f : Mathf.Clamp(1.14f + .32f * (gap - 1.9f), .63f, 1.4f);
                if (free)
                {
                    man.Stop -= delta;
                    // The leader can wait at a corner, never on a zebra. Keep
                    // moving if a passing manoeuvre or a detour separates them.
                    if (man.Stop > 0)
                    {
                        // Never hold the pavement against passengers, civilians
                        // or the hero. A quiet pause is interruptible throughout.
                        for (int k = 0; k < count; k++)
                        {
                            int id = contacts[k].Id;
                            if (id != 0 && id != man.Encounter && id != partner.Encounter &&
                                (feet - contacts[k].Feet).sqrMagnitude < 5.29f) { man.Stop = 0; break; }
                        }
                        if (man.Stop > 0 && walk.Blocker == 0) continue;
                    }
                    if (j == 0 && gap > 3.5f && man.Goal == partner.Goal)
                        speed = .74f;
                }
                if (!street.Movement.Advance(ref walk, man.Encounter, feet, speed, delta, contacts, count,
                        out var next, out var forward)) continue;
                man.Root.SetPositionAndRotation(next, Quaternion.RotateTowards(man.Root.rotation,
                    Quaternion.LookRotation(forward), 210f * delta));
                man.Speed = Vector3.Distance(next, feet) / delta;
                contacts[man.ContactSlot] = new CityAmbientWalking.Contact(man.Encounter, next, CityAmbientWalking.Radius, walk);
            }
        }
    }
}
