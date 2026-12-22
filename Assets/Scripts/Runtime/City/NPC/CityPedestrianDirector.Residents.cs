using System;
using System.Collections.Generic;
using UnityEngine;

namespace BarPromenade
{
    public sealed partial class CityPedestrianDirector
    {
        private static readonly Unity.Profiling.ProfilerMarker ResidentSimulationMarker = new Unity.Profiling.ProfilerMarker("City.ResidentLife");
#if BP_GRAPHICS_BENCH
        private static readonly Unity.Profiling.ProfilerMarker SpawnMarker = new("City.ResidentSpawn");
#endif
        private readonly CityPedestrianSpatialIndex pedestrianIndex = new CityPedestrianSpatialIndex();
        private readonly Dictionary<CityPedestrianPresentation, int> residentIds = new Dictionary<CityPedestrianPresentation, int>();
        private Func<int, CityPedestrianPresentation> createResidentPresentation;
        private int[] actorResidents = Array.Empty<int>();
        private double[] actorActivityStarts = Array.Empty<double>();
        private CityResidentWorld residentWorld;
        private int residentCursor;
        private float residentSpawnTime;
        private readonly float[] blockedResidentsUntil = new float[CityResidentLifeRules.ResidentCount];
        private readonly bool[] presentedAtSearch = new bool[CityResidentLifeRules.ResidentCount];
        public bool HasResidentLife => createResidentPresentation != null;
        public CityResidentWorld Residents => residentWorld;
        public int LogicalResidentCount => HasResidentLife ? CityResidentLifeRules.ResidentCount : 0;
        private CityResidentJourneyDirector journeys;
        private RidgeKioskCourtLife kioskCourt;
        private CityBusDirector residentFleet;
        internal CityAltitudeVisibility StreetVisibility { get; set; }
        internal CityAmbientPedestrians AmbientStreet { get; set; }

        internal bool CanChangeStreetBodyAt(Vector3 feet) =>
            StreetVisibility == null || StreetVisibility.CanChangeBodyAt(feet);

        public void ConfigureResidentJourneys(CityResidentJourneyDirector director)
        {
            journeys = director ?? throw new ArgumentNullException(nameof(director));
        }

        internal void ConfigureKioskCourt(RidgeKioskCourtLife court) => kioskCourt = court;
        private DistrictKioskCourtLife residentialCourt, industrialCourt;

        internal void ConfigureDistrictCourt(DistrictKioskCourtLife court, bool residential)
        {
            if (residential) residentialCourt = court;
            else industrialCourt = court;
        }

        private DistrictKioskCourtLife DistrictCourtFor(CityResidentWorld.DistrictVisit visit)
            => visit.Court == null ? null : visit.Court.Residential ? residentialCourt : industrialCourt;

        internal bool IsNearKioskCourt => kioskCourt != null && kioskCourt.IsNear(player.position);

        public void ReleaseResidentPresentationsForTimeJump()
        {
            personalSpace?.Reset();
            ReleaseAllActors();
        }

        private void InitializeResidentLife(Func<int, CityPedestrianPresentation> factory)
        {
            createResidentPresentation = factory;
            if (factory == null) return;
            actorResidents = new int[actors.Count];
            actorActivityStarts = new double[actors.Count];
            for (int i = 0; i < actorResidents.Length; i++) actorResidents[i] = -1;
            residentWorld = new CityResidentWorld(plan);
            spawnCooldown = .1f;
        }

        public void ConfigureResidentPlaces(CityLayout layout)
        {
            if (!HasResidentLife) return;
            if (ActiveCount != 0) throw new InvalidOperationException("Resident places must be configured before presentation starts.");
            residentWorld = new CityResidentWorld(plan, layout);
        }

        /// <summary>Called only beneath the composition overlay, one body per
        /// yielded construction step. Near residents then exist before reveal.</summary>
        public bool WarmResidentPopulation()
        {
            if (!HasResidentLife || ActiveCount >= CurrentActiveLimit) return false;
            for (int retry = 0; retry < MaximumSpawnProbes; retry++)
                if (TrySpawnResident(true)) return true;
            return false;
        }

        internal bool WarmKioskPopulation()
        {
            if (!HasResidentLife || !IsNearAnyCourt || ActiveCount >= CurrentActiveLimit) return false;
            for (int retry = 0; retry < MaximumSpawnProbes; retry++)
                if (TrySpawnResident(allowNear: true, settledKioskOnly: true)) return true;
            return false;
        }

        public int ResidentIndex(CityPedestrianActor actor)
        {
            for (int i = 0; i < actors.Count; i++) if (actors[i] == actor) return HasResidentLife ? actorResidents[i] : -1;
            return -1;
        }

        private bool IsNearAnyCourt => IsNearKioskCourt ||
            residentialCourt && residentialCourt.IsNear(player.position) ||
            industrialCourt && industrialCourt.IsNear(player.position);

        internal int ResidentAtSlot(int slot) => HasResidentLife ? actorResidents[slot] : -1;

        internal bool HasKioskVisit(int slot)
        {
            int resident = ResidentAtSlot(slot);
            return resident >= 0 && kioskCourt != null &&
                kioskCourt.HasVisit(resident, GameSessionState.GameDayIndex, GameSessionState.GameTimeOfDayMinutes);
        }

        private void AdvanceResidentLife(float deltaTime, bool warming)
        {
            if (deltaTime <= 0f && !warming) return;
            residentSpawnTime += deltaTime;
            RefreshPlayerTravel(deltaTime);
            personalSpace.Advance(deltaTime);
            pedestrianIndex.Rebuild(actors);
            Vector3 playerPosition = player.position;
            Vector3 heroHead = ResolveHeroFocus();
            int day = GameSessionState.GameDayIndex;
            double minute = GameSessionState.GameTimeOfDayMinutes;
            int active = ActiveCount;
            int limit = CurrentActiveLimit;
            for (int i = 0; i < actors.Count; i++)
            {
                CityPedestrianActor actor = actors[i];
                if (!actor.IsSpawned) continue;
                int resident = actorResidents[i];
                bool followsResidentSchedule = resident >= 0 && !actor.IsRouteBound && !actor.IsYieldingToVehicle;
                bool visitingKiosk = followsResidentSchedule && kioskCourt != null &&
                    kioskCourt.AdvanceResident(actor, resident, deltaTime, day, minute);
                if (followsResidentSchedule && !visitingKiosk)
                {
                    var placement = residentWorld.DistrictKioskVisit(resident);
                    var district = DistrictCourtFor(placement);
                    visitingKiosk = district && district.AdvanceVisitor(actor, resident, placement, deltaTime, day, minute);
                }
                if (followsResidentSchedule && !visitingKiosk)
                {
                    CityResidentLifeSample schedule = journeys == null ? residentWorld.Schedule(resident, day, minute) : default;
                    // Change goals at schedule boundaries. Public out-and-back
                    // walks reverse only after physically reaching their end.
                    if (journeys != null)
                    {
                        var leg = journeys.GetState(resident);
                        if (leg.Phase == CityResidentJourneyPhase.Walking && actor.IsAtResidentDestination &&
                            actor.ResidentDestinationNode == leg.DestinationNode)
                        {
                            journeys.MarkWalkArrived(resident);
                            leg = journeys.GetState(resident);
                        }
                        if (leg.DestinationNode >= 0 && actor.ResidentDestinationNode != leg.DestinationNode)
                            actor.SetResidentDestination(leg.DestinationNode, residentWorld.DistancesTo(leg.DestinationNode));
                    }
                    else if (actorActivityStarts[i] != schedule.StartedAt)
                    {
                        actorActivityStarts[i] = schedule.StartedAt;
                        int goal = residentWorld.Destination(resident, schedule.Activity);
                        actor.SetResidentDestination(goal, residentWorld.DistancesTo(goal));
                    }
                    else if (actor.IsAtResidentDestination && IsPublicResidentActivity(schedule.Activity))
                    {
                        int home = residentWorld.HomeFrontage(resident);
                        int publicGoal = residentWorld.Destination(resident, schedule.Activity);
                        int goal = actor.ResidentDestinationNode == home ? publicGoal : home;
                        if (goal != actor.ResidentDestinationNode)
                            actor.SetResidentDestination(goal, residentWorld.DistancesTo(goal));
                    }
                }
                Vector3 feet = actor.Position;
                float squaredDistance = PlanarSquaredDistance(feet, playerPosition);
                bool ordinaryWalk = (actor.MotionState == CityPedestrianMotionState.Walking ||
                    actor.MotionState == CityPedestrianMotionState.WaitingAtDestination) && !actor.IsPersonalSpaceReacting &&
                    !actor.IsYieldingToVehicle;
                bool offscreen = ordinaryWalk && squaredDistance >= 225f && StreetVisibility != null &&
                    StreetVisibility.CanChangeAmbientBodyAt(feet);
                actor.Presentation.SetStreetDetail(squaredDistance, !ordinaryWalk, offscreen);
                bool holdsKioskPosition = visitingKiosk && actor.IsAtResidentDestination;
                if (!holdsKioskPosition) SetEncounterMovement(actor, i);
                actor.Advance(deltaTime, attentionCandidate: heroHead, vehicleTraffic: vehicleTraffic,
                    holdResidentDestination: holdsKioskPosition, attentionStreet: this);
                feet = actor.Position;
                pedestrianIndex.Update(i, feet, actor.IsSpawned && !actor.IsAttachedToVehicle);
                squaredDistance = PlanarSquaredDistance(feet, playerPosition);
                // Arrival never makes somebody vanish within view. Distant
                // excess/finished visits retire under the existing fog contract.
                bool hidden = squaredDistance >= MinimumConnectedSpawnDistance * MinimumConnectedSpawnDistance;
                bool indoors = false;
                if (resident >= 0 && actor.IsAtResidentDestination)
                {
                    if (journeys != null) indoors = IsIndoorDestination(journeys.GetState(resident));
                    else
                    {
                        var activity = residentWorld.Schedule(resident, day, minute).Activity;
                        indoors = !IsPublicResidentActivity(activity) && activity != CityResidentActivity.Leisure;
                    }
                }
                bool activityOwned = actor.IsRouteBound || actor.IsPersonalSpaceReacting || actor.IsYieldingToVehicle ||
                    (actor.MotionState != CityPedestrianMotionState.Walking &&
                     actor.MotionState != CityPedestrianMotionState.WaitingAtDestination &&
                     actor.MotionState != CityPedestrianMotionState.RouteEnded);
                bool atWork = indoors && journeys != null &&
                    journeys.GetState(resident).Activity == CityResidentActivity.Work &&
                    StreetVisibility != null && StreetVisibility.CanChangeWorkBodyAt(feet, residentWorld.WorkEntrance(resident));
                if (!activityOwned && (atWork || (squaredDistance > DespawnDistance * DespawnDistance ||
                    hidden && (indoors || active > limit)) && CanChangeStreetBodyAt(feet)))
                {
                    ReleaseActor(i);
                    active--;
                }
            }
            kioskCourt?.AdvanceSpeech(deltaTime, day, minute);
            spawnCooldown = Mathf.Max(0f, spawnCooldown - deltaTime);
            if (spawnCooldown <= 0f && active < GetEffectivePopulationLimit())
            {
                bool spawned = TrySpawnResident(false);
                spawnCooldown = spawned ? .4f : 1f;
            }
        }

        private static bool IsPublicResidentActivity(CityResidentActivity activity) =>
            activity == CityResidentActivity.Walking || activity == CityResidentActivity.Shopping;

        private static bool IsIndoorDestination(CityResidentJourneyState state) =>
            state.Phase == CityResidentJourneyPhase.AtDestination && state.Activity != CityResidentActivity.Leisure;

        private bool TrySpawnResident(bool allowNear, bool settledKioskOnly = false)
        {
#if BP_GRAPHICS_BENCH
            using var measured = SpawnMarker.Auto();
#endif
            if (!CanUseStreetSlot()) return false;
            int slot = FindAvailableActorIndex();
            if (slot < 0) return false;
            int best = -1;
            uint bestPriority = uint.MaxValue;
            CityResidentWorld.StreetSample chosen = default;
            float minimumSquared = allowNear ? 4f * 4f : MinimumConnectedSpawnDistance * MinimumConnectedSpawnDistance;
            int day = GameSessionState.GameDayIndex;
            double minute = GameSessionState.GameTimeOfDayMinutes;
            bool nearCourt = IsNearAnyCourt;
            bool chosenAtCourt = false;
            bool chosenLeavingWork = false;
            Vector3 eye = player.position;
            SnapshotPresentedResidents();
            for (int offset = 0; offset < CityResidentLifeRules.ResidentCount; offset++)
            {
                int id = (residentCursor + offset) % CityResidentLifeRules.ResidentCount;
                if (blockedResidentsUntil[id] > residentSpawnTime || presentedAtSearch[id]) continue;
                var district = DistrictCourtFor(residentWorld.DistrictKioskVisit(id));
                bool ridgeRegular = kioskCourt != null && residentWorld.KioskPlace(id) >= 0;
                bool kioskRegular = ridgeRegular || district;
                if (settledKioskOnly && !kioskRegular) continue;
                if (!residentWorld.TrySample(id, day, minute, out CityResidentWorld.StreetSample sample)) continue;
                float distance = PlanarSquaredDistance(sample.Position, eye);
                if (distance > MaximumSpawnDistance * MaximumSpawnDistance) continue;
                bool kioskVisitor = kioskRegular && sample.Schedule.Activity == CityResidentActivity.Leisure;
                bool atCourt = kioskVisitor && sample.AtLeisureDestination;
                if (settledKioskOnly && !atCourt) continue;
                if (kioskRegular && !atCourt &&
                    (ridgeRegular ? kioskCourt.IsCourtFloor(sample.Position) : district.OnFloor(sample.Position))) continue;
                float minimum = atCourt && allowNear ? 0f : kioskVisitor ? 4f * 4f : minimumSquared;
                bool leavingWork = distance < minimum && plan.IsPrivateWorkNode(sample.FromNode) &&
                    journeys != null && journeys.IsLeavingWork(id) && StreetVisibility != null &&
                    StreetVisibility.CanChangeWorkBodyAt(sample.Position, residentWorld.WorkEntrance(id));
                if (!leavingWork && distance < minimum) continue;
                // A losing candidate cannot displace the already validated one.
                // Preserve work exits, court precedence and the first equal rank.
                uint priority = CityResidentLifeRules.StreetPriority(id, day, plan.PopulationSeed);
                if (nearCourt) priority = priority / 4u + (atCourt ? 0u : kioskVisitor ? 0x40000000u : 0x80000000u);
                if (best >= 0 && (leavingWork == chosenLeavingWork ? priority >= bestPriority : !leavingWork)) continue;
                if (!allowNear && !leavingWork)
                {
                    bool closeVisit = kioskVisitor && distance < minimumSquared && StreetVisibility != null;
                    if (closeVisit ? !StreetVisibility.CanChangeAmbientBodyAt(sample.Position) : !CanChangeStreetBodyAt(sample.Position)) continue;
                }
                if (!HasResidentClearance(sample, atCourt)) continue;
                best = id;
                chosen = sample;
                bestPriority = priority;
                chosenAtCourt = atCourt;
                chosenLeavingWork = leavingWork;
            }
            if (best < 0) return false;
            Physics.SyncTransforms();
            if (!IsCollisionActivationSafe(chosen.Position, plan.AgentRadius, actors[slot]))
            { blockedResidentsUntil[best] = residentSpawnTime + 5f; residentCursor = (best + 1) % CityResidentLifeRules.ResidentCount; return false; }
            CityPedestrianPresentation body = AcquireResidentPresentation(best);
            if (body == null) return false;
            var anchor = new CityPedestrianSpawnAnchor("resident:" + best, chosen.Position, chosen.FromNode, chosen.ToNode);
            initialApproachCompleted[slot] = true;
            if (!TryBindSpawn(slot, anchor, chosen.ToNode, unchecked((uint)best + plan.StableSeed), body)) return false;
            actorResidents[slot] = best;
            actorActivityStarts[slot] = chosen.Schedule.StartedAt;
            CityPedestrianActor actor = actors[slot];
            actor.SetResidentDestination(chosen.Destination, residentWorld.DistancesTo(chosen.Destination));
            if (chosenAtCourt)
            {
                actor.SettleAtSpawnedDestination();
                var placement = residentWorld.DistrictKioskVisit(best);
                var district = DistrictCourtFor(placement);
                if (district) district.Restore(actor, best, placement, day * 1440d + minute, chosen.Schedule);
                else kioskCourt.RestoreVisitorAtTable(actor, best, day, chosen.Schedule);
            }
            residentCursor = (best + 1) % CityResidentLifeRules.ResidentCount;
            return true;
        }

        // Only residents who will actually step down near the hero need a street
        // slot. Riders staying on the vehicle have a cabin presentation of their own.
        private bool CanUseStreetSlot()
        {
            if (journeys == null || residentFleet == null) return true;
            int free = actors.Count - ActiveCount;
            if (free <= 0) return false;
            int needed = 0;
            for (int i = 0; i < residentFleet.VehicleCount; i++)
            {
                var bus = residentFleet.GetVehicle(i);
                if (bus.Actor == null || !bus.Actor.HasRoutePhase) continue;
                for (int slot = 0; slot < CityBusActor.MaximumNpcOccupants; slot++)
                {
                    int id = journeys.RiderAt(i, slot);
                    if (id < 0) continue;
                    int stop = journeys.GetState(id).ExitStop;
                    if (stop < 0 || PlanarSquaredDistance(player.position, bus.Plan.Stops[stop].Position) >
                        CityBusDirector.MaximumSpawnDistance * CityBusDirector.MaximumSpawnDistance) continue;
                    if (bus.EstimatedSecondsToStop(stop) <= 30d && ++needed >= free) return false;
                }
            }
            return true;
        }

        private int ReclaimHiddenStreetSlot()
        {
            float farthest = CityBusDirector.FogHiddenDistance * CityBusDirector.FogHiddenDistance;
            int chosen = -1;
            for (int i = 0; i < actors.Count; i++)
            {
                var walker = actors[i];
                if (!walker.IsSpawned || walker.IsPersonalSpaceReacting || walker.IsYieldingToVehicle ||
                    (walker.MotionState != CityPedestrianMotionState.Walking &&
                     walker.MotionState != CityPedestrianMotionState.WaitingAtDestination)) continue;
                float distance = PlanarSquaredDistance(walker.Position, player.position);
                if (distance <= farthest || !CanChangeStreetBodyAt(walker.Position)) continue;
                farthest = distance;
                chosen = i;
            }
            if (chosen >= 0) ReleaseActor(chosen);
            return chosen;
        }

        private bool HasResidentClearance(CityResidentWorld.StreetSample sample, bool atCourt)
        {
            // Authored standing places only need capsule clearance. Street traffic
            // still gets room to walk and pass before it reaches the tables.
            float separation = atCourt ? 2f * plan.AgentRadius + CollisionActivationPadding : profile.MinimumPeerSeparation;
            int laneCount = 0, destinationCount = 0;
            int localCount = AmbientStreet != null ? AmbientStreet.CountNear(sample.Position) : 0;
            for (int i = 0; i < actors.Count; i++)
            {
                CityPedestrianActor other = actors[i];
                if (!other.IsSpawned || other.IsAttachedToVehicle) continue;
                Vector3 feet = other.Position;
                if (!atCourt && CityAmbientPedestrians.OnSameStretch(feet, sample.Position) &&
                    ++localCount >= CityAmbientPedestrians.LocalStreetLimit) return false;
                if (other.ResidentDestinationNode == sample.Destination && ++destinationCount >= 3) return false;
                if (PlanarSquaredDistance(feet, sample.Position) < separation * separation) return false;
                if ((other.PreviousNodeIndex == sample.FromNode && other.TargetNodeIndex == sample.ToNode) ||
                    (other.PreviousNodeIndex == sample.ToNode && other.TargetNodeIndex == sample.FromNode)) laneCount++;
            }
            return laneCount < profile.MaximumWalkersPerStreetLane;
        }

        // Snapshot only for the synchronous candidate search. Rebuild after
        // every handoff, including two consecutive spawns under the overlay.
        private void SnapshotPresentedResidents()
        {
            Array.Clear(presentedAtSearch, 0, presentedAtSearch.Length);
            for (int i = 0; i < actorResidents.Length; i++)
                if (actorResidents[i] >= 0 && actors[i].IsSpawned) presentedAtSearch[actorResidents[i]] = true;
        }

        private bool IsResidentPresented(int id)
        {
            for (int i = 0; i < actorResidents.Length; i++)
                if (actorResidents[i] == id && actors[i].IsSpawned) return true;
            return false;
        }

        private CityPedestrianPresentation AcquireResidentPresentation(int id)
        {
            foreach (KeyValuePair<CityPedestrianPresentation, int> entry in residentIds)
                if (entry.Value == id) return IsPresentationInUse(entry.Key) ? null : entry.Key;
            if (!MakeRoomInBodyCache()) return null;
            CityPedestrianPresentation result = createResidentPresentation(id);
            try
            {
                if (kioskCourt != null && residentWorld.KioskPlace(id) >= 0) kioskCourt.PrepareVisitorPresentation(result);
                var placement = residentWorld.DistrictKioskVisit(id);
                DistrictCourtFor(placement)?.PrepareVisitorPresentation(result);
            }
            catch
            {
                CityPedestrianResources.DestroyObject(result.gameObject);
                throw;
            }
            result.transform.SetParent(poolRoot, false);
            presentationPool.Add(result); residentIds.Add(result, id);
            return result;
        }

        private bool MakeRoomInBodyCache()
        {
            if (presentationPool.Count < profile.PoolSize) return true;
            for (int i = 0; i < presentationPool.Count; i++)
            {
                var spare = presentationPool[i];
                if (IsPresentationInUse(spare)) continue;
                presentationPool.RemoveAt(i);
                residentIds.Remove(spare);
                spare.Shutdown();
                CityPedestrianResources.DestroyObject(spare.gameObject);
                return true;
            }
            return false;
        }

        private CityPedestrianPresentation AcquireTransitResident(Vector3 position, uint hash)
        {
            int day = GameSessionState.GameDayIndex;
            double minute = GameSessionState.GameTimeOfDayMinutes;
            SnapshotPresentedResidents();
            for (int offset = 0; offset < CityResidentLifeRules.ResidentCount; offset++)
            {
                int id = (int)((hash + (uint)offset) % CityResidentLifeRules.ResidentCount);
                if (presentedAtSearch[id] || !residentWorld.TrySample(id, day, minute, out CityResidentWorld.StreetSample sample)) continue;
                if (PlanarSquaredDistance(position, sample.Position) > 14f * 14f) continue;
                CityPedestrianPresentation body = AcquireResidentPresentation(id);
                if (body != null && CanRideBus(body)) return body;
            }
            return null;
        }

        private void BindResidentIdentity(int slot, CityPedestrianPresentation body)
        {
            if (!HasResidentLife || !residentIds.TryGetValue(body, out int id)) return;
            actorResidents[slot] = id;
            AmbientStreet?.DressResident(body, actors[slot], id);
            journeys?.SetStreetPresented(id, true);
            CityResidentLifeSample schedule = residentWorld.Schedule(id, GameSessionState.GameDayIndex, GameSessionState.GameTimeOfDayMinutes);
            actorActivityStarts[slot] = schedule.StartedAt;
            int goal = journeys != null ? journeys.GetState(id).DestinationNode : residentWorld.Destination(id, schedule.Activity);
            if (goal >= 0) actors[slot].SetResidentDestination(goal, residentWorld.DistancesTo(goal));
        }

        internal void RetainPresentedJourneys()
        {
            if (journeys == null) return;
            int day = GameSessionState.GameDayIndex;
            double minute = GameSessionState.GameTimeOfDayMinutes;
            for (int i = 0; i < actors.Count; i++)
                if (actorResidents[i] >= 0 && actors[i] != null && actors[i].IsSpawned)
                    residentWorld.Retain(actorResidents[i], actors[i], day, minute);
        }

        private void RetainResident(int slot)
        {
            if (!HasResidentLife || actorResidents[slot] < 0) return;
            int resident = actorResidents[slot];
            if (resident >= 0)
            {
                kioskCourt?.ReleaseResident(resident, actors[slot]);
                var placement = residentWorld.DistrictKioskVisit(resident);
                DistrictCourtFor(placement)?.ReleaseResident(actors[slot], placement);
            }
            residentWorld.Retain(actorResidents[slot], actors[slot], GameSessionState.GameDayIndex, GameSessionState.GameTimeOfDayMinutes);
            journeys?.SetStreetPresented(actorResidents[slot], false);
            actorResidents[slot] = -1;
        }
    }
}
