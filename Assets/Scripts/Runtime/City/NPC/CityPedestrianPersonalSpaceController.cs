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
        private Vector3 streetVelocity;
        private CityGameRoot city;
        internal bool Fallen { get; private set; }
        internal Vector3 ObstacleFeet { get; private set; }
        internal float ObstacleRadius { get; private set; }
        internal void SetTravel(Vector3 velocity) => streetVelocity = velocity;
        private readonly CharacterController heroCapsule;
        private Transform leftPalm, rightPalm;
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
        private float closingBudget;

        public CityPedestrianPersonalSpaceController(
            Transform playerTransform,
            IReadOnlyList<CityPedestrianActor> routeActors)
        {
            player = playerTransform;
            actors = routeActors;
            memory = new EncounterMemory[actors.Count];
            motor = player.GetComponent<PlayerMotor>();
            heroCapsule = player.GetComponent<CharacterController>();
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
            if (!player) { Reset(); return; }
            ObstacleFeet = player.position;
            ObstacleRadius = heroCapsule ? heroCapsule.radius : .32f;
            Fallen = false;
            if (city && city.IntoxicationStatus && city.IntoxicationStatus.TryGetFallenRoadHull(out var hull))
            {
                Fallen = true;
                ObstacleFeet = hull.Centre - Vector3.up * hull.LocalBounds.extents.y;
                ObstacleRadius = new Vector2(hull.LocalBounds.extents.x, hull.LocalBounds.extents.z).magnitude;
            }
            SelectEncounter(requested, deltaTime);

            // Once the arms have thrust, the walker recovers on planted feet even
            // if the impulse carries the hero out of reach or makes them stumble.
            bool recoveringShove = contactVisited && Reaction == CityPedestrianPersonalSpaceReaction.Shove;
            if (requested == CityPedestrianPersonalSpaceReaction.None || player == null ||
                SceneTransitionService.IsTransitioning || (!recoveringShove && !PlayerAvailable(requireGround: active.Body == null)))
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
                (!recoveringShove && !CityPedestrianPersonalSpaceRules.WithinReach(
                    active.Position, player.position, CityPedestrianPersonalSpaceRules.ReleaseDistance)) ||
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
                if (Quaternion.Angle(active.Root.rotation, facing) > 5f) return;
                if (Reaction == CityPedestrianPersonalSpaceReaction.Shove &&
                    towardPlayer.magnitude > CityPedestrianPersonalSpaceRules.PalmStanceDistance + .015f)
                {
                    float stride = Mathf.Min(deltaTime * 1.25f, closingBudget,
                        towardPlayer.magnitude - CityPedestrianPersonalSpaceRules.PalmStanceDistance);
                    Vector3 step = towardPlayer.normalized * stride;
                    Vector3 previous = active.Position;
                    bool moved = stride > .001f && ClearContact(active) && TryEncounterStep(active, step);
                    if (moved)
                    {
                        closingBudget -= stride;
                        active.Body.AdvanceTravelled(deltaTime, true, active.Position - previous);
                        return;
                    }
                    // Collision can stop the closing foot before the ideal stance.
                    if (towardPlayer.magnitude > CityPedestrianPersonalSpaceRules.ContactDistance)
                    {
                        EndEncounter();
                        return;
                    }
                }
                facingReady = true;
                active.Body.SetMoving(false, true);
                active.Body.ApplyAuthoredAction(clip, 0f, 1f);
                return;
            }

            float contactTime = CityPedestrianPersonalSpaceRules.ContactTime(Reaction);
            float next = Mathf.Min(clip.length,
                elapsed + deltaTime);
            bool contact = !contactVisited &&
                next >= contactTime;
            // Even a hitch must show the palm's contact sample before recovery.
            elapsed = contact ? contactTime : next;
            if (!active.Body.ApplyAuthoredAction(clip,
                    elapsed / clip.length,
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

            terminalPresented = elapsed >= clip.length;
        }

        public void Reset()
        {
            EndEncounter();
            cooldown = 0f;
            for (int i = 0; i < memory.Length; i++)
            {
                EndScolding(ref memory[i]);
                var body = ReadWalker(i).Body;
                if (body != null) body.ResetPass();
            }
            Focus = scoldSpeaker = currentScolder = default;
            streetVelocity = default;
            Fallen = false;
            System.Array.Clear(memory, 0, memory.Length);
        }

        private void TryBegin(CityPedestrianPersonalSpaceReaction requested)
        {
            Walker walker = Focus;
            float range = requested == CityPedestrianPersonalSpaceReaction.Shove
                ? CityPedestrianPersonalSpaceRules.ShoveDistance : CityPedestrianPersonalSpaceRules.GuardDistance;
            if (walker.Body == null || walker.IsChild || memory[walker.Slot].Gesture == requested ||
                !CityPedestrianPersonalSpaceRules.WithinReach(walker.Position, player.position, range)) return;

            var selected = requested == CityPedestrianPersonalSpaceReaction.Shove
                ? walker.Body.Registry.PersonalSpaceShoveClip : walker.Body.Registry.PersonalSpaceGuardClip;
            if (selected == null || walker.Actor != null && !walker.Actor.TryBeginPersonalSpaceReaction()) return;
            if (walker.Actor == null) walker.Body.SetMoving(false, true);
            memory[walker.Slot].Gesture = requested;
            walker.Body.StreetShoulderTurn = 0f;
            walker.Body.StreetPassingMargin = 0f;
            active = walker;
            Reaction = requested;
            clip = selected;
            if (requested == CityPedestrianPersonalSpaceReaction.Shove)
            {
                leftPalm = CityPedestrianHandProps.FindSocket(walker.Body.Registry.ModelRoot, "hand.L");
                rightPalm = CityPedestrianHandProps.FindSocket(walker.Body.Registry.ModelRoot, "hand.R");
            }
            elapsed = 0f;
            contactVisited = false;
            terminalPresented = false;
            facingReady = false;
            // The action's own endpoints are standing. Some roaming designs
            // retain a seated legacy idle, which must never enter this gesture.
            closingBudget = CityPedestrianPersonalSpaceRules.MaximumClosingStep;
            if (requested != CityPedestrianPersonalSpaceReaction.Shove ||
                CityPedestrianPersonalSpaceRules.WithinReach(walker.Position, player.position,
                    CityPedestrianPersonalSpaceRules.ContactDistance))
                active.Body.ApplyAuthoredAction(clip, 0f, 1f);
        }

        private void TryPush()
        {
            if (Reaction != CityPedestrianPersonalSpaceReaction.Shove ||
                CityPedestrianPersonalSpaceRules.ReactionFor(
                    GameSessionState.IntoxicationLevel) !=
                    CityPedestrianPersonalSpaceReaction.Shove ||
                !PlayerAvailable() ||
                !PalmWithinReach() || !ClearContact(active))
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

            if (!motor.TryApplyStreetImpulse(away * CityPedestrianPersonalSpaceRules.ShoveVelocityChange))
            {
                return;
            }

            PushCount++;
            balance.InjectPerturbation(new Vector2(
                Vector3.Dot(away, player.right),
                Vector3.Dot(away, player.forward)) *
                CityPedestrianPersonalSpaceRules.BalanceImpulse);
        }

        private bool PalmWithinReach()
        {
            if (CityPedestrianPersonalSpaceRules.WithinReach(active.Position, player.position,
                CityPedestrianPersonalSpaceRules.ContactDistance)) return true;
            // His balance drift can carry his root beyond the stance during the windup
            // while the extended hand still meets the surface of his capsule.
            return HandAtCapsule(leftPalm) && HandAtCapsule(rightPalm);
        }

        private bool HandAtCapsule(Transform palm)
        {
            if (palm == null || heroCapsule == null) return false;
            Vector3 offset = player.InverseTransformPoint(palm.position) - heroCapsule.center;
            float axisHalf = Mathf.Max(0f, heroCapsule.height * .5f - heroCapsule.radius);
            offset.y -= Mathf.Clamp(offset.y, -axisHalf, axisHalf);
            float reach = heroCapsule.radius + .06f;
            return offset.sqrMagnitude <= reach * reach;
        }

        private bool PlayerAvailable(bool requireGround = true)
        {
            return player != null && motor != null && motor.isActiveAndEnabled &&
                motor.InputEnabled && (!requireGround || motor.IsGrounded) &&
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
            Vector3 gap = (Fallen ? ObstacleFeet : player.position) - actor.Position;
            if (Fallen && !child) gap.y -= .95f;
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
                        distance, CityPedestrianCollision.NonPedestrianMask, QueryTriggerInteraction.Ignore)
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
                    active.Body.ResumeStreetWalk();
                }
                cooldown = CityPedestrianPersonalSpaceRules.CooldownSeconds;
            }

            active = default;
            clip = null;
            leftPalm = rightPalm = null;
            Reaction = CityPedestrianPersonalSpaceReaction.None;
        }
    }
}
