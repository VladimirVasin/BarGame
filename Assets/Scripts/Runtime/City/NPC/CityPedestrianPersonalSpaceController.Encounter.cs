using System;
using UnityEngine;

namespace BarPromenade
{
    public sealed partial class CityPedestrianPersonalSpaceController
    {
        internal readonly struct Walker
        {
            public readonly int Slot, Generation;
            public readonly CityPedestrianActor Actor;
            public readonly CityPedestrianPresentation Body;
            public bool IsChild => Actor == null && Body != null && DefaultNpcCatalog.IsStreetChild(Body.Registry.DesignId);
            public Transform Root => Actor != null ? Actor.transform : Body.transform;
            public Vector3 Position => Root.position;

            public Walker(int slot, int generation, CityPedestrianActor actor, CityPedestrianPresentation body)
            {
                Slot = slot;
                Generation = generation;
                Actor = actor;
                Body = body;
            }
        }

        private struct EncounterMemory
        {
            public int Generation;
            public bool Spoke, Entered;
            public CityPedestrianPersonalSpaceReaction Gesture;
            public uint Visit;
            public float VoiceRoll;
            public Walker Scolder;
            public float ScoldSeconds;
        }

        private CityAmbientPedestrians ambient;
        private CityLayout layout;
        private EncounterMemory[] memory;
        internal Walker Focus { get; private set; }
        private Walker scoldSpeaker;
        internal Walker SpeakerCandidate => scoldSpeaker.Body != null ? scoldSpeaker : Focus;
        private CityDistrictKind district;
        private bool hasEncounterMemory;
        internal float PassingMargin(CityPedestrianPresentation body) => body != null ? body.StreetPassingMargin : 0f;

        internal bool IsHolding(CityPedestrianPresentation body) => body != null && (active.Body == body || body.IsScolding);

        internal void BindAmbient(CityAmbientPedestrians street, CityLayout cityLayout)
        {
            ambient = street;
            layout = cityLayout;
            Array.Resize(ref memory, actors.Count + CityAmbientPedestrians.MaximumActive);
        }

        private Walker ReadWalker(int slot)
        {
            if (slot < actors.Count)
            {
                var actor = actors[slot];
                if (actor == null || !actor.IsSpawned) return default;
                return new Walker(slot, actor.SpawnGeneration, actor, actor.Presentation);
            }
            int index = slot - actors.Count;
            if (ambient == null || !ambient.TryGetWalker(index, out _, out _, out int generation)) return default;
            return new Walker(slot, generation, null, ambient.GetWalkerBody(index));
        }

        private bool Eligible(Walker walker)
        {
            var body = walker.Body;
            if (!body.isActiveAndEnabled || body.IsSeated || body.RoadContact.Active) return false;
            var actor = walker.Actor;
            if (actor != null)
                return actor.isActiveAndEnabled && actor.MotionState == CityPedestrianMotionState.Walking &&
                    !actor.IsPassingRetreat && !actor.IsYieldingToVehicle;
            return ambient.EncounterAdult(walker.Slot - actors.Count, out _) == body;
        }

        internal bool IsLive(Walker walker)
        {
            if (walker.Body == null || !walker.Body.isActiveAndEnabled) return false;
            Walker current = ReadWalker(walker.Slot);
            return current.Body == walker.Body && current.Generation == walker.Generation &&
                Eligible(walker);
        }

        internal bool HasSpoken(CityPedestrianActor actor)
        {
            for (int i = 0; i < actors.Count; i++)
                if (actors[i] == actor && actor != null && actor.IsSpawned)
                    return memory[i].Generation == actor.SpawnGeneration && memory[i].Spoke;
            return false;
        }

        internal void MarkSpoken(Walker walker)
        {
            memory[walker.Slot].Spoke = true;
        }

        internal bool CanSpeak(Walker walker)
        {
            if (walker.IsChild || !IsLive(walker) || memory[walker.Slot].Spoke ||
                (!walker.Body.IsScolding && !walker.Body.IsAttendingToHero) || !CityPedestrianInsultRules.MaySpeak(walker.Body.Registry.DesignId) ||
                !CityPedestrianPersonalSpaceRules.WithinReach(walker.Position, player.position, CityPedestrianInsultRules.SpeakDistance) ||
                !CityPedestrianInsultRules.IsFacing(walker.Root.forward, walker.Position, player.position)) return false;
            float chance = district == CityDistrictKind.Nightlife ? .18f :
                district == CityDistrictKind.Residential ? .24f : .42f;
            return (walker.Body.IsScolding || layout == null || memory[walker.Slot].VoiceRoll < chance) && ClearContact(walker);
        }

        private void SelectEncounter(CityPedestrianPersonalSpaceReaction reaction, float delta)
        {
            var previous = Focus;
            Focus = scoldSpeaker = default;
            bool strong = reaction == CityPedestrianPersonalSpaceReaction.Shove;
            bool available = reaction != CityPedestrianPersonalSpaceReaction.None &&
                !SceneTransitionService.IsTransitioning && player != null;
            bool canRetreat = strong && available && PlayerAvailable(requireGround: false);
            float bestScore = float.PositiveInfinity, speakerDistance = float.PositiveInfinity;
            hasEncounterMemory = false;
            for (int i = 0; i < memory.Length; i++)
            {
                Walker walker = ReadWalker(i);
                ref EncounterMemory state = ref memory[i];
                if (walker.Body == null || walker.Generation != state.Generation)
                {
                    EndScolding(ref state);
                    state = new EncounterMemory { Generation = walker.Generation };
                }
                if (walker.Body == null || walker.IsChild) continue;
                var body = walker.Body;
                body.StreetPassingMargin = body.StreetShoulderTurn = 0f;
                if (player == null) { EndScolding(ref state); continue; }
                Vector3 gap = player.position - walker.Position;
                float height = Mathf.Abs(gap.y);
                gap.y = 0f;
                float distance = gap.sqrMagnitude;
                if (distance > CityPedestrianPersonalSpaceRules.ReleaseDistance * CityPedestrianPersonalSpaceRules.ReleaseDistance ||
                    reaction == CityPedestrianPersonalSpaceReaction.None)
                    state.Gesture = CityPedestrianPersonalSpaceReaction.None;
                if (distance > CityPedestrianInsultRules.ReleaseDistance * CityPedestrianInsultRules.ReleaseDistance)
                    state.Spoke = state.Entered = false;
                hasEncounterMemory |= state.Entered;
                bool retreating = state.Scolder.Body != null;
                float outerRadius = retreating ? CityPedestrianInsultRules.ReleaseDistance : 3.6f;
                if (!available || distance > outerRadius * outerRadius || height > .8f || !Eligible(walker) ||
                    body.GreetingPartner != null || body.RespondingToGust)
                {
                    EndScolding(ref state);
                    continue;
                }

                var areaKind = CityDistrictKind.Residential;
                if (layout != null && layout.TryGetArea(Vector2Int.FloorToInt(layout.GetWorldGridCoordinate(walker.Position)), out var area))
                    areaKind = area.Archetype;
                float radius = areaKind == CityDistrictKind.Nightlife ? 2.1f :
                    areaKind == CityDistrictKind.OldTown || areaKind == CityDistrictKind.CentralPark ? 3.6f : 3.1f;
                if (!strong) radius -= .45f;
                if ((!retreating && distance > radius * radius) || !ClearContact(walker))
                {
                    EndScolding(ref state);
                    continue;
                }
                if (!state.Entered)
                {
                    hasEncounterMemory = state.Entered = true;
                    uint key = CityPedestrianStableHash.Combine((uint)i, (uint)walker.Generation);
                    state.VoiceRoll = CityPedestrianStableHash.ToUnitFloat(CityPedestrianStableHash.Combine(
                        key ^ (uint)(layout?.Seed ?? 0), ++state.Visit));
                }
                if (strong && !body.PrefersShove)
                {
                    if (canRetreat && active.Body != body && distance > .0001f &&
                        (retreating || walker.Actor == null || walker.Actor.TryBeginPersonalSpaceReaction()))
                    {
                        state.Scolder = walker;
                        AdvanceScolding(ref state, gap, delta);
                        if (!state.Spoke && distance < speakerDistance && CanSpeak(walker))
                        {
                            scoldSpeaker = walker;
                            speakerDistance = distance;
                        }
                    }
                    else EndScolding(ref state);
                    continue;
                }
                EndScolding(ref state);
                if (active.Body != body)
                {
                    float side = Vector3.Dot(gap, walker.Root.right) >= 0f ? -1f : 1f;
                    body.StreetShoulderTurn = side * (strong ? 26f : 8f);
                    body.StreetPassingMargin = (strong ? .27f : .09f) +
                        (areaKind == CityDistrictKind.Industrial || areaKind == CityDistrictKind.CentralPark ? .05f : 0f);
                }

                float score = distance - (body == previous.Body ? .06f : 0f);
                if (state.Gesture == reaction) score += 16f;
                if (height > CityPedestrianPersonalSpaceRules.MaximumHeightDifference) continue;
                if (score >= bestScore) continue;
                bestScore = score;
                Focus = walker;
                district = areaKind;
            }
        }

        private bool TryEncounterStep(Walker walker, Vector3 step)
        {
            if (walker.Actor == null) return ambient.TryEncounterStep(walker.Slot - actors.Count, step);
            return (ambient == null || ambient.ClearsAmbientBodies(walker.Position, step, walker.Actor.AgentRadius)) &&
                walker.Actor.TryEncounterStep(step);
        }

        private void AdvanceScolding(ref EncounterMemory state, Vector3 gap, float delta)
        {
            Walker walker = state.Scolder;
            float distance = gap.magnitude;
            Vector3 toward = gap / distance;
            walker.Root.rotation = Quaternion.RotateTowards(walker.Root.rotation, Quaternion.LookRotation(toward),
                CityPedestrianActor.TurnSpeedDegrees * delta);
            Vector3 before = walker.Position;
            if (Vector3.Dot(walker.Root.forward, toward) > .85f &&
                distance < CityPedestrianPersonalSpaceRules.StandOffDistance)
            {
                float stride = Mathf.Min(.68f * delta, .1f, CityPedestrianPersonalSpaceRules.StandOffDistance - distance);
                Vector3 back = -toward * stride;
                if (!TryEncounterStep(walker, back))
                {
                    Vector3 side = walker.Root.right * stride * .65f;
                    if (!TryEncounterStep(walker, back * .65f + side))
                        TryEncounterStep(walker, back * .65f - side);
                }
            }
            state.ScoldSeconds += delta;
            walker.Body.AdvanceScolding(player.position + Vector3.up * 1.5f,
                state.ScoldSeconds, delta, walker.Position - before);
        }

        private void EndScolding(ref EncounterMemory state)
        {
            Walker walker = state.Scolder;
            if (walker.Body == null) return;
            state.Scolder = default;
            state.ScoldSeconds = 0f;
            var current = ReadWalker(walker.Slot);
            if (current.Generation != walker.Generation || current.Body != walker.Body) return;
            walker.Body.EndScolding();
            if (walker.Actor != null) walker.Actor.EndPersonalSpaceReaction();
        }

        internal bool ChildSeesHero(int index)
        {
            if (SceneTransitionService.IsTransitioning) return false;
            var walker = ReadWalker(actors.Count + index);
            return Mathf.Abs(player.position.y - walker.Position.y) <= 1.55f && ClearContact(walker);
        }
    }
}
