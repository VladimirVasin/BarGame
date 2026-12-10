using System.Collections.Generic;
using UnityEngine;

namespace BarPromenade
{
    /// <summary>
    /// One brief encounter at a time, owned and advanced by the population
    /// director. Only ordinary Walking actors can lend their presentation.
    /// </summary>
    public sealed partial class CityPedestrianPersonalSpaceController
    {
        private readonly Transform player;
        private readonly IReadOnlyList<CityPedestrianActor> actors;
        private readonly PlayerMotor motor;
        private readonly PlayerBalanceController balance;
        private readonly PlayerInteractor interactor;
        private readonly Player3DCharacterPresentation hero;
        private readonly Player3DRagdollController ragdoll;
        private RaycastHit[] obstructionHits = new RaycastHit[16];
        private Walker active;
        private AnimationClip clip;
        private float elapsed;
        private float cooldown;
        private bool contactVisited;
        private bool terminalPresented;
        private bool facingReady;

        public CityPedestrianPersonalSpaceController(
            Transform playerTransform,
            IReadOnlyList<CityPedestrianActor> routeActors)
        {
            player = playerTransform;
            actors = routeActors;
            memory = new EncounterMemory[actors.Count];
            motor = player.GetComponent<PlayerMotor>();
            balance = player.GetComponent<PlayerBalanceController>();
            interactor = player.GetComponent<PlayerInteractor>();
            hero = player.GetComponentInChildren<Player3DCharacterPresentation>(true);
            ragdoll = player.GetComponentInChildren<Player3DRagdollController>(true);
        }

        public CityPedestrianActor ActiveActor => active.Actor;
        public CityPedestrianPersonalSpaceReaction Reaction { get; private set; }
        public int PushCount { get; private set; }
        public float Elapsed => elapsed;

        /// <summary>
        /// The one hero gate the street shares: on his feet, in control,
        /// not falling, not in a modal, not mid-transition. The insult
        /// controller asks this rather than keeping a second copy of the
        /// same eleven conditions.
        /// </summary>
        public bool IsHeroAvailable => PlayerAvailable();

        /// <summary>Chest-height line of sight from a walker to the hero,
        /// the same ray the palm is refused without.</summary>
        public bool HasClearSightTo(CityPedestrianActor actor)
        {
            return actor != null && player != null && ClearContact(new Walker(0, actor.SpawnGeneration, actor, actor.Presentation));
        }

        public void Advance(float deltaTime)
        {
            if (float.IsNaN(deltaTime) || float.IsInfinity(deltaTime) ||
                deltaTime <= 0f || GameTimeScaleRuntime.IsPaused)
            {
                return;
            }

            cooldown = Mathf.Max(0f, cooldown - deltaTime);
            var requested = CityPedestrianPersonalSpaceRules.ReactionFor(GameSessionState.IntoxicationLevel);
            if (requested == CityPedestrianPersonalSpaceReaction.None && Focus.Body == null &&
                active.Body == null && !hasEncounterMemory) return;
            SelectEncounter(requested, deltaTime);

            if (requested == CityPedestrianPersonalSpaceReaction.None || !PlayerAvailable())
            {
                EndEncounter();
                return;
            }

            if (active.Body == null)
            {
                if (cooldown <= 0f && !motor.ExternalPushActive)
                {
                    TryBegin(requested);
                }

                return;
            }

            if (!IsLive(active) || active.Actor != null && !active.Actor.IsPersonalSpaceReacting ||
                !CityPedestrianPersonalSpaceRules.WithinReach(
                    active.Position, player.position,
                    CityPedestrianPersonalSpaceRules.ReleaseDistance) ||
                requested != Reaction || terminalPresented)
            {
                EndEncounter();
                return;
            }

            Vector3 towardPlayer = player.position - active.Position;
            towardPlayer.y = 0f;
            Quaternion facing = Quaternion.LookRotation(towardPlayer);
            // Finish the small ordinary turn before the hand leaves the body.
            // Once contact has happened, the arm recovers in the same direction.
            if (!contactVisited)
            {
                active.Root.rotation = Quaternion.RotateTowards(
                    active.Root.rotation, facing,
                    CityPedestrianActor.TurnSpeedDegrees * deltaTime);
            }

            if (!facingReady)
            {
                facingReady = Quaternion.Angle(active.Root.rotation, facing) <= 5f;
                return;
            }

            float next = Mathf.Min(CityPedestrianPersonalSpaceRules.Duration,
                elapsed + deltaTime);
            bool contact = !contactVisited &&
                next >= CityPedestrianPersonalSpaceRules.ContactTime;
            // Even a hitch must show the palm's contact sample before recovery.
            elapsed = contact ? CityPedestrianPersonalSpaceRules.ContactTime : next;
            if (!active.Body.ApplyAuthoredAction(clip,
                    elapsed / CityPedestrianPersonalSpaceRules.Duration,
                    1f))
            {
                EndEncounter();
                return;
            }

            if (contact)
            {
                contactVisited = true;
                TryPush();
            }

            terminalPresented = elapsed >= CityPedestrianPersonalSpaceRules.Duration;
        }

        public void Reset()
        {
            EndEncounter();
            cooldown = 0f;
            ClearEncounterPose(Focus);
            childPass = default;
            Focus = speaking = default;
            passingMargin = 0f;
            hasEncounterMemory = false;
            System.Array.Clear(memory, 0, memory.Length);
        }

        private void TryBegin(CityPedestrianPersonalSpaceReaction requested)
        {
            Walker walker = Focus;
            float range = requested == CityPedestrianPersonalSpaceReaction.Shove
                ? CityPedestrianPersonalSpaceRules.ShoveDistance : CityPedestrianPersonalSpaceRules.GuardDistance;
            if (walker.Body == null || walker.IsChild || memory[walker.Slot].Gestured ||
                !CityPedestrianPersonalSpaceRules.WithinReach(walker.Position, player.position, range)) return;

            var selected = requested == CityPedestrianPersonalSpaceReaction.Shove
                ? walker.Body.Registry.PersonalSpaceShoveClip : walker.Body.Registry.PersonalSpaceGuardClip;
            if (selected == null || walker.Actor != null && !walker.Actor.TryBeginPersonalSpaceReaction()) return;
            if (walker.Actor == null) walker.Body.SetMoving(false, true);
            memory[walker.Slot].Gestured = true;
            walker.Body.StreetShoulderTurn = 0f;
            passingMargin = 0f;
            active = walker;
            Reaction = requested;
            clip = selected;
            elapsed = 0f;
            contactVisited = false;
            terminalPresented = false;
            facingReady = false;
            // The action's own endpoints are standing. Some roaming designs
            // retain a seated legacy idle, which must never enter this gesture.
            active.Body.ApplyAuthoredAction(clip, 0f, 1f);
        }

        private void TryPush()
        {
            if (Reaction != CityPedestrianPersonalSpaceReaction.Shove ||
                CityPedestrianPersonalSpaceRules.ReactionFor(
                    GameSessionState.IntoxicationLevel) !=
                    CityPedestrianPersonalSpaceReaction.Shove ||
                !PlayerAvailable() ||
                !CityPedestrianPersonalSpaceRules.WithinReach(
                    active.Position, player.position,
                    CityPedestrianPersonalSpaceRules.ContactDistance) ||
                !ClearContact(active))
            {
                return;
            }

            Vector3 away = player.position - active.Position;
            away.y = 0f;
            away.Normalize();
            if (Vector3.Dot(active.Root.forward, away) < 0.94f)
            {
                // The hero can sidestep the palm while the body finishes turning.
                return;
            }

            if (!motor.TryApplyExternalPush(away,
                    CityPedestrianPersonalSpaceRules.ShoveMetres,
                    CityPedestrianPersonalSpaceRules.ShoveSeconds))
            {
                return;
            }

            PushCount++;
            balance.InjectPerturbation(new Vector2(
                Vector3.Dot(away, player.right),
                Vector3.Dot(away, player.forward)) *
                CityPedestrianPersonalSpaceRules.BalanceImpulse);
        }

        private bool PlayerAvailable()
        {
            return player != null && motor != null && motor.isActiveAndEnabled &&
                motor.InputEnabled && motor.IsGrounded &&
                !motor.InteractionPoseMoveActive &&
                balance != null && balance.isActiveAndEnabled && balance.IsActive &&
                balance.Model != null && balance.Model.Phase != BalancePhase.Toppling &&
                balance.Model.Phase != BalancePhase.Fallen &&
                !SceneTransitionService.IsTransitioning &&
                !GameTimeScaleRuntime.IsPaused && !BarMinigameModalLock.IsAnyLocked &&
                (interactor == null || interactor.InputEnabled) &&
                (hero == null || (!hero.InteractionHandoffLocked && !hero.IsClipActive)) &&
                (ragdoll == null || !ragdoll.IsActive);
        }

        private bool ClearContact(Walker actor)
        {
            bool child = actor.IsChild;
            Vector3 gap = player.position - actor.Position;
            float distance = gap.magnitude;
            if (distance <= .0001f) return false;
            Vector3 direction = gap / distance;
            int count;
            do
            {
                // An open gap between railings can admit a sight ray and still
                // separate the two paths. Check the child's body clearance.
                count = child
                    ? Physics.CapsuleCastNonAlloc(actor.Position + Vector3.up * .31f,
                        actor.Position + Vector3.up * 1.03f, .19f, direction, obstructionHits,
                        distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                    : Physics.RaycastNonAlloc(actor.Position + Vector3.up * 1.25f, direction,
                        obstructionHits, distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                if (count < obstructionHits.Length) break;
                System.Array.Resize(ref obstructionHits, obstructionHits.Length * 2);
            } while (true);

            for (int index = 0; index < count; index++)
            {
                Transform hit = obstructionHits[index].transform;
                if (hit != null && !hit.IsChildOf(player) &&
                    !hit.IsChildOf(actor.Root))
                {
                    return false;
                }
            }

            return true;
        }

        private void EndEncounter()
        {
            if (active.Body != null)
            {
                // Touch only the same lease. A released body may already belong to another walker.
                if (active.Actor != null && active.Actor.SpawnGeneration == active.Generation)
                    active.Actor.EndPersonalSpaceReaction();
                else if (active.Actor == null && ambient != null &&
                    ambient.TryGetWalker(active.Slot - actors.Count, out _, out _, out int generation) &&
                    generation == active.Generation && !active.Body.RoadContact.Active)
                {
                    active.Body.ClearAuthoredAction();
                    active.Body.SetMoving(true, true);
                }
                cooldown = CityPedestrianPersonalSpaceRules.CooldownSeconds;
            }

            active = default;
            clip = null;
            Reaction = CityPedestrianPersonalSpaceReaction.None;
        }
    }
}
