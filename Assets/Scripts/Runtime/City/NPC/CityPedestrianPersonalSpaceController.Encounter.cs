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
            public bool Gestured, Spoke, Entered, ChildMet;
            public uint Visit;
            public float VoiceRoll;
        }

        private CityAmbientPedestrians ambient;
        private CityLayout layout;
        private EncounterMemory[] memory;
        internal Walker Focus { get; private set; }
        private Walker speaking;
        private CityChildStreetEncounter childPass;
        internal CityChildStreetEncounter ChildPass => childPass;
        private CityDistrictKind district;
        private float passingMargin, noticeDistance;
        internal bool AdmitsHeroGlance(CityPedestrianPresentation body)
        {
            if (Focus.Body != body) return true;
            float range = noticeDistance + (body.IsAttendingToHero ? .35f : 0f);
            return (player.position - Focus.Position).sqrMagnitude <= range * range;
        }

        private bool hasEncounterMemory;
        internal float PassingMargin(CityPedestrianPresentation body) =>
            body != null && body == Focus.Body ? passingMargin : 0f;

        internal bool IsHolding(CityPedestrianPresentation body) => body != null && active.Body == body;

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
            speaking = walker;
        }

        internal void ReleaseSpeaker() => speaking = default;

        internal bool CanSpeak(Walker walker)
        {
            if (walker.IsChild || !IsLive(walker) || memory[walker.Slot].Spoke ||
                !walker.Body.IsAttendingToHero || !CityPedestrianInsultRules.MaySpeak(walker.Body.Registry.DesignId) ||
                !CityPedestrianPersonalSpaceRules.WithinReach(walker.Position, player.position, CityPedestrianInsultRules.SpeakDistance) ||
                !CityPedestrianInsultRules.IsFacing(walker.Root.forward, walker.Position, player.position)) return false;
            float chance = district == CityDistrictKind.Nightlife ? .18f :
                district == CityDistrictKind.Residential ? .24f : .42f;
            return (layout == null || memory[walker.Slot].VoiceRoll < chance) && ClearContact(walker);
        }

        private void SelectEncounter(CityPedestrianPersonalSpaceReaction reaction, float delta)
        {
            Walker previous = Focus;
            Walker best = default;
            CityChildStreetEncounter.Path bestChildPath = default;
            bool strong = reaction == CityPedestrianPersonalSpaceReaction.Shove;
            float bestScore = float.PositiveInfinity;
            bool speakingHere = IsLive(speaking) && CityPedestrianPersonalSpaceRules.WithinReach(
                speaking.Position, player.position, CityPedestrianInsultRules.ReleaseDistance);
            bool available = reaction != CityPedestrianPersonalSpaceReaction.None && PlayerAvailable();
            hasEncounterMemory = false;
            for (int i = 0; i < memory.Length; i++)
            {
                Walker candidate = ReadWalker(i);
                ref EncounterMemory state = ref memory[i];
                if (candidate.Body == null || candidate.Generation != state.Generation)
                {
                    state = new EncounterMemory { Generation = candidate.Generation };
                    if (candidate.Body == null) continue;
                }

                Vector3 offset = player.position - candidate.Position;
                float height = Mathf.Abs(offset.y);
                offset.y = 0f;
                float distance = offset.sqrMagnitude;
                if (distance > CityPedestrianPersonalSpaceRules.ReleaseDistance * CityPedestrianPersonalSpaceRules.ReleaseDistance)
                    state.Gestured = false;
                if (distance > CityPedestrianInsultRules.ReleaseDistance * CityPedestrianInsultRules.ReleaseDistance)
                {
                    state.Spoke = state.Entered = state.ChildMet = false;
                    continue;
                }
                hasEncounterMemory |= state.Entered || state.ChildMet;
                if (!available || height > CityPedestrianPersonalSpaceRules.MaximumHeightDifference ||
                    distance < .0001f ||
                    candidate.Body.GreetingPartner != null || candidate.Body.RespondingToGust) continue;
                if (active.Body != null && candidate.Body != active.Body ||
                    speakingHere && candidate.Body != speaking.Body) continue;

                Vector3 facing = candidate.Root.forward;
                float speed = candidate.Actor != null ? candidate.Actor.MovementSpeed : .82f;
                CityChildStreetEncounter.Path childPath = default;
                if (candidate.IsChild)
                {
                    bool continuing = candidate.Body == previous.Body && candidate.Generation == previous.Generation;
                    if (state.ChildMet && !continuing || !candidate.Body.isActiveAndEnabled ||
                        candidate.Body.RoadContact.Active ||
                        !ambient.TryGetChildPath(i - actors.Count, out childPath) ||
                        !childPath.MeetsHero(offset, motor.PlanarVelocity, strong, continuing && childPass.Waiting))
                        continue;
                    facing = childPath.Forward;
                    speed = childPath.Speed;
                }
                else if (!Eligible(candidate) || Vector3.Dot(facing, offset.normalized) < -.1f) continue;

                // Prefer the walker in the hero's path over someone alongside it.
                Vector3 relative = motor.PlanarVelocity - facing * speed;
                float approach = Mathf.Clamp(-Vector3.Dot(offset, relative) /
                    Mathf.Max(.01f, relative.sqrMagnitude), 0f, 1f);
                float miss = (offset + relative * approach).sqrMagnitude;
                float score = distance + 2f * miss;
                if (distance <= CityPedestrianPersonalSpaceRules.GuardDistance * CityPedestrianPersonalSpaceRules.GuardDistance)
                    score -= 16f;
                if (candidate.Body == previous.Body) score -= .35f;
                if (score >= bestScore || !ClearContact(candidate)) continue;
                best = candidate;
                bestChildPath = childPath;
                bestScore = score;
            }

            if (previous.Body != best.Body || previous.Generation != best.Generation)
            {
                ClearEncounterPose(previous);
                childPass = default;
            }
            Focus = best;
            passingMargin = 0f;
            if (best.Body == null) return;

            ref EncounterMemory encounter = ref memory[best.Slot];
            if (best.IsChild)
            {
                hasEncounterMemory = encounter.ChildMet = true;
                Vector3 offset = player.position - best.Position;
                childPass.Advance(bestChildPath, offset, motor.PlanarVelocity, strong, delta);
                passingMargin = strong ? .27f : .12f;
                best.Body.StreetShoulderTurn = childPass.Turn;
                best.Body.SetAttentionFocus(childPass.WatchFeet ? player.position + Vector3.up * .14f : (Vector3?)null);
                return;
            }
            if (!encounter.Entered)
            {
                hasEncounterMemory = encounter.Entered = true;
                uint key = CityPedestrianStableHash.Combine((uint)best.Slot, (uint)best.Generation);
                encounter.VoiceRoll = CityPedestrianStableHash.ToUnitFloat(CityPedestrianStableHash.Combine(
                    key ^ (uint)(layout?.Seed ?? 0), ++encounter.Visit));
            }

            district = CityDistrictKind.Residential;
            if (layout != null && layout.TryGetArea(Vector2Int.FloorToInt(layout.GetWorldGridCoordinate(best.Position)), out var area))
                district = area.Archetype;
            noticeDistance = district == CityDistrictKind.Nightlife ? 2.1f :
                district == CityDistrictKind.OldTown || district == CityDistrictKind.CentralPark ? 3.6f : 3.1f;
            if (!strong) noticeDistance -= .45f;
            Vector3 gap = player.position - best.Position;
            float lateral = Vector3.Dot(gap, best.Root.right);
            Vector3 walkVelocity = best.Root.forward * (best.Actor != null ? best.Actor.MovementSpeed : .82f);
            bool closing = Vector3.Dot(gap, walkVelocity - motor.PlanarVelocity) > 0f;
            bool crossing = closing && Vector3.Dot(gap, best.Root.forward) >= 0f &&
                Mathf.Abs(lateral) <= 1.1f && gap.sqrMagnitude <= noticeDistance * noticeDistance;
            if (crossing && active.Body == null)
            {
                passingMargin = strong ? .27f : .09f;
                if (district == CityDistrictKind.Industrial || district == CityDistrictKind.CentralPark) passingMargin += .05f;
                float turn = strong ? 26f : 8f;
                float fade = Mathf.Clamp01((noticeDistance - gap.magnitude) / .65f);
                best.Body.StreetShoulderTurn = (lateral >= 0f ? -turn : turn) * fade;
            }
            else best.Body.StreetShoulderTurn = 0f;
        }

        private static void ClearEncounterPose(Walker walker)
        {
            if (walker.Body == null) return;
            walker.Body.StreetShoulderTurn = 0f;
            if (walker.IsChild) walker.Body.SetAttentionFocus(null);
        }
    }
}
