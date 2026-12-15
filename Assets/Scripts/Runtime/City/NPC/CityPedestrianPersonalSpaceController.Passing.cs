using UnityEngine;

namespace BarPromenade
{
    public sealed partial class CityPedestrianPersonalSpaceController
    {
        internal void BindPassing(bool enabled)
        {
            if (!motor || !enabled && motor.Passing.Street != this) return;
            motor.Passing.Clear();
            motor.Passing.Street = enabled ? this : null;
        }

        internal void CollectNeighbours(PlayerPedestrianContact pass, Vector3 origin)
        {
            if (Fallen || city && city.BusRide != null && city.BusRide.State != CityBusRideState.Outside) return;
            for (int i = 0; i < memory.Length; i++)
            {
                var walker = ReadWalker(i);
                var body = walker.Body;
                if (!body || !body.isActiveAndEnabled || body.IsInBus || body.RoadContact.Active) continue;
                var actor = walker.Actor;
                if (actor && actor.MotionState != CityPedestrianMotionState.Walking &&
                    !actor.IsAtResidentDestination) continue;
                var gap = walker.Position - origin;
                if (gap.sqrMagnitude > 25f || Mathf.Abs(gap.y) > .52f) continue;
                // The authored guard, traffic, carrying, a child's flight and
                // a rail rest keep control of the NPC even at shoulder range.
                bool free = !walker.IsChild && !IsHolding(body) && !body.IsRestingAtRail && body.StreetCargo == CityWalkerLoad.None &&
                    !body.RespondingToGust && !body.GreetingPartner && body.AuthoredActionWeight <= 0f &&
                    Eligible(walker) && (!actor || !actor.IsPersonalSpaceReacting && !actor.IsCrossingRoad);
                if (!ClearContact(walker)) continue;
                Vector3 velocity = actor ? actor.TrafficVelocity :
                    body.IsMoving ? body.transform.forward * .82f : Vector3.zero;
                pass.Consider(walker, actor ? actor.AgentRadius : CityAmbientWalking.Radius, velocity, free);
            }
        }

        internal bool SafePassingStep(Vector3 from, Vector3 to, float width)
        {
            if (city && city.Pedestrians?.VehicleTraffic != null &&
                city.Pedestrians.VehicleTraffic.BlocksEscapeSegment(from, to, width)) return false;
            // Never choose an assisted step off the pavement onto asphalt.
            if (streets == null || !streets.TrySampleTop(new Vector2(from.x, from.z),
                FootstepGroundKind.Stone, out float top) || Mathf.Abs(top - from.y) > .3f) return true;
            return streets.TrySampleTop(new Vector2(to.x, to.z), out var end, out var kind) &&
                kind != FootstepGroundKind.Concrete && Mathf.Abs(end - top) < .28f;
        }

        internal void OnPassingContact(Walker walker, Vector3 away, float weight)
        {
            if (!IsLive(walker) || IsHolding(walker.Body) || !ClearContact(walker)) return;
            ref var state = ref memory[walker.Slot];
            if (state.Generation != walker.Generation || state.RecoverySeconds > 0f) return;
            walker.Body.BrushShoulder(away, weight);
            state.Recovery = away * Mathf.Lerp(.035f, .24f, weight);
            state.RecoverySeconds = Mathf.Lerp(.19f, .40f, weight);
        }

        private void RecoverStep(Walker walker, ref EncounterMemory state, float dt)
        {
            float fraction = Mathf.Min(1f, dt / state.RecoverySeconds);
            Vector3 step = state.Recovery * fraction;
            state.Recovery -= step;
            state.RecoverySeconds = Mathf.Max(0f, state.RecoverySeconds - dt);
            var actor = walker.Actor;
            Vector3 before = walker.Position;
            if (IsHolding(walker.Body) || actor && (actor.IsCrossingRoad || actor.IsPersonalSpaceReacting) ||
                !SafePassingStep(walker.Position, walker.Position + step, actor ? actor.AgentRadius : CityAmbientWalking.Radius) ||
                !TryEncounterStep(walker, step))
                state.RecoverySeconds = 0f;
            walker.Body.PassingDisplacement = walker.Position - before;
        }
    }
}
