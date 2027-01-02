using System;
using System.Collections.Generic;
using UnityEngine;

namespace BarPromenade
{
    /// <summary>Bounded, object-free residents on the actual pavement graph.
    /// Calendar samples can jump directly across days; routes are cached only
    /// by the finite resident/activity set, never by date or frame.</summary>
    public sealed class CityResidentWorld
    {
        public const float WalkingSpeed = .82f;
        private const double MetresPerGameMinute = WalkingSpeed / GameTimeState.GameMinutesPerRealSecond;
        private const int ActivityCount = (int)CityResidentActivity.Leisure + 1;
        private readonly CityPedestrianPlan plan;
        private readonly int[,] places = new int[CityResidentLifeRules.ResidentCount, ActivityCount];
        private readonly Route[,,] routes = new Route[CityResidentLifeRules.ResidentCount, ActivityCount, ActivityCount];
        private readonly Route[,] circuits = new Route[CityResidentLifeRules.ResidentCount, ActivityCount];
        private readonly List<int> routeNodes = new(), routeLinks = new();
        private readonly List<double> routeEnds = new();
        private readonly Dictionary<int, float[]> distances = new Dictionary<int, float[]>();
        private readonly Route[] retainedRoutes = new Route[CityResidentLifeRules.ResidentCount];
        private readonly double[] retainedAt = new double[CityResidentLifeRules.ResidentCount];
        private readonly double[] retainedActivity = new double[CityResidentLifeRules.ResidentCount];
        private readonly Vector3[] retainedPosition = new Vector3[CityResidentLifeRules.ResidentCount];
        private readonly Dictionary<int, Address> homeAddresses = new Dictionary<int, Address>();
        private readonly Dictionary<int, Address> workAddresses = new Dictionary<int, Address>();
        private readonly Dictionary<BuildingLot, double> homeApproachMinutes = new Dictionary<BuildingLot, double>();
        private readonly Address[] homeConnections = new Address[CityResidentLifeRules.ResidentCount];
        private readonly CityBuildingEntranceDescriptor[] workplaceByResident;
        private readonly CityResidentWorkday[] workdays;
        private readonly int[] workExitOrder;
        private readonly HashSet<int> publicLeisureNodes = new HashSet<int>();
        internal readonly struct DistrictVisit
        {
            internal readonly DistrictKioskCourtPlan Court;
            internal readonly int Slot, Gate, Window, Return;
            internal readonly double Departure;

            internal DistrictVisit(DistrictKioskCourtPlan court, int slot, int gate, int window, int returns, double departure)
            {
                Court = court; Slot = slot; Gate = gate; Window = window; Return = returns; Departure = departure;
            }
        }

        private readonly DistrictVisit[] districtVisits = new DistrictVisit[CityResidentLifeRules.ResidentCount];
        internal DistrictVisit DistrictKioskVisit(int resident) => districtVisits[resident];

        private readonly int[] kioskPlaces = new int[CityResidentLifeRules.ResidentCount];
        private readonly int[] kioskWaiting = new int[RidgeKioskCourtPlan.Capacity];
        internal int KioskEntryNode { get; private set; } = -1;
        internal int KioskWindowNode { get; private set; } = -1;
        private int kioskGateNode = -1;
        internal int KioskGateNode => kioskGateNode;
        private readonly int[] components;
        internal bool HasPavement => plan.Nodes.Count >= 2;
        public CityResidentJourneyDirector Journeys { get; internal set; }
        private readonly int seed;

        public CityResidentWorld(CityPedestrianPlan pedestrianPlan, CityLayout layout = null)
        {
            plan = pedestrianPlan ?? throw new ArgumentNullException(nameof(pedestrianPlan));
            seed = plan.PopulationSeed;
            components = CreateComponents();
            var homes = new List<int>();
            var work = new List<int>();
            var shops = new List<int>();
            var walks = new List<int>();
            var leisure = new List<int>(24);
            var hillHomes = new List<int>(8);
            var hillWalks = new List<int>(2);
            IReadOnlyList<CityBuildingEntranceDescriptor> workplaces = layout?.HasIndustrialShifts == true
                ? CityBuildingEntrancePlan.ForLayout(layout).Workplaces : Array.Empty<CityBuildingEntranceDescriptor>();
            if (layout != null)
            {
                foreach (BuildingLot lot in layout.BuildingLots)
                {
                    if (lot.IsPlayerHome) continue;
                    if (lot.IsOrdinaryBuilding && lot.District == CityDistrictKind.Residential)
                    {
                        var pose = CityBuildingPrototypePlacement.ResolveExpectedCityPose(lot);
                        Vector3 entrance = pose.TransformPoint(CityBuildingAssetProvider.GetExpectedEntranceThreshold(lot.BuildingVariant));
                        AddAddress(homes, homeAddresses, lot, lot.SidewalkArrivalPosition, entrance, 32);
                    }
                    else if (workplaces.Count == 0 && lot.HasFunctionalIndustrialPurpose)
                        AddAddress(work, workAddresses, lot, lot.SidewalkArrivalPosition, lot.DoorPosition, 12);
                    else if (lot.IsSupermarket) AddPlace(shops, lot.SidewalkArrivalPosition, 4);
                    else if (lot.IsBar) AddPlace(walks, lot.SidewalkArrivalPosition, 4);
                }
                var quarter = CityHillsideNeighborhoodPlan.ForLayout(layout);
                foreach (var house in quarter.SharedCourtBuildings)
                    AddHillHome(house);
                // Draw a few addresses across the entire rise instead of filling
                // the home pool with consecutive houses on the first street.
                for (int i = 1; i <= 4 && quarter.Buildings.Count > 0; i++)
                    AddHillHome(quarter.Buildings[(quarter.Buildings.Count - 1) * i / 4]);
                var passage = CityHillsideAccessPlan.ForLayout(layout).SharedCourt;
                if (passage != null)
                {
                    AddPlace(hillWalks, passage.RouteWorld[0], 2);
                    AddPlace(hillWalks, passage.RouteWorld[passage.RouteWorld.Count - 1], 2);
                }
                foreach (CityPedestrianLink link in plan.Links)
                {
                    if (leisure.Count >= 24) break;
                    if (link.Kind != CityPedestrianLinkKind.Sidewalk) continue;
                    int node = link.FirstNodeIndex;
                    if (plan.Nodes[node].IsCrosswalkEntry || plan.GetLinkIndices(node).Count > 2) continue;
                    Vector2 grid = layout.GetWorldGridCoordinate(plan.Nodes[node].Position);
                    if (link.Id.StartsWith("river-promenade:", StringComparison.Ordinal) ||
                        link.Id.StartsWith("coast:", StringComparison.Ordinal) ||
                        (layout.TryGetArea(Vector2Int.FloorToInt(grid), out CityAreaDefinition area) &&
                         area.Feature == CityAreaFeatureKind.CentralPark))
                    {
                        AddUnique(leisure, node);
                        publicLeisureNodes.Add(node);
                    }
                }
            }
            if (layout?.PlayerHome != null && CityBusStopWaitPlanner.TryFindNearestNode(plan,
                layout.PlayerHome.SidewalkArrivalPosition, out int playerHomeNode))
            {
                homes.Remove(playerHomeNode);
                hillHomes.Remove(playerHomeNode);
            }
            // Graph-only fixtures and nonstandard layouts retain a valid fallback.
            if (homes.Count == 0)
                for (int i = 0; i < plan.SpawnAnchors.Count && homes.Count < 32; i++)
                    AddUnique(homes, plan.SpawnAnchors[i].FirstNodeIndex);
            if (homes.Count == 0 && plan.Nodes.Count > 0) homes.Add(0);
            if (work.Count == 0) work.AddRange(homes);
            if (shops.Count == 0) shops.AddRange(homes);
            foreach (int home in homes) AddUnique(walks, home);
            for (int id = 0; id < CityResidentLifeRules.ResidentCount && homes.Count > 0; id++)
            {
                uint hash = Hash(id, seed);
                // The same residents keep their normal schedules and presentation
                // budget. A stable subset lives in the houses on the new streets.
                bool livesUphill = hillHomes.Count > 0 && id % 11 == 0;
                int home = livesUphill ? hillHomes[(int)((Hash(0, seed) + (uint)(id / 11)) % (uint)hillHomes.Count)] :
                    homes[(int)(hash % (uint)homes.Count)];
                if (CityResidentLifeRules.HasWorkSchedule(id) && workAddresses.Count > 0 &&
                    !HasConnectedAddress(home, work))
                {
                    // An isolated residential component cannot supply a work
                    // commute. Choose a real home in a component with a job.
                    for (int offset = 0; offset < homes.Count; offset++)
                    {
                        int alternate = homes[(int)((hash + (uint)offset) % (uint)homes.Count)];
                        if (!HasConnectedAddress(alternate, work)) continue;
                        home = alternate;
                        livesUphill = false;
                        break;
                    }
                }
                places[id, (int)CityResidentActivity.Home] = home;
                places[id, (int)CityResidentActivity.ReturningHome] = home;
                places[id, (int)CityResidentActivity.Work] = SelectConnected(work, home, hash >> 5);
                places[id, (int)CityResidentActivity.Shopping] = SelectConnected(shops, home, hash >> 10);
                places[id, (int)CityResidentActivity.Walking] = SelectConnected(
                    livesUphill && hillWalks.Count > 0 ? hillWalks : walks, home, hash >> 15);
                places[id, (int)CityResidentActivity.Leisure] = SelectConnected(
                    HasConnectedAddress(home, leisure) ? leisure : walks, home, hash >> 19);
                retainedActivity[id] = double.NaN;
            }
            if (workplaces.Count > 0)
            {
                workplaceByResident = new CityBuildingEntranceDescriptor[CityResidentLifeRules.ResidentCount];
                workdays = new CityResidentWorkday[CityResidentLifeRules.ResidentCount];
                workExitOrder = new int[CityResidentLifeRules.ResidentCount];
                var homeEntrances = new Dictionary<BuildingLot, CityBuildingEntranceDescriptor>();
                foreach (var entrance in CityBuildingEntrancePlan.ForLayout(layout).Entrances)
                {
                    double length = 0d;
                    for (int i = 1; i < entrance.Points.Count; i++)
                        length += Vector3.Distance(entrance.Points[i - 1], entrance.Points[i]);
                    homeApproachMinutes.Add(entrance.Lot, length / MetresPerGameMinute);
                    homeEntrances.Add(entrance.Lot, entrance);
                }
                AssignWorkplaces(workplaces, homeEntrances, layout, shops, walks, leisure);
            }
            if (layout != null)
            {
                AssignKioskLeisure();
                if (workdays != null) AssignDistrictKiosks(layout);
            }

            void AddHillHome(CityHillsideBuilding house)
            {
                if (house.Lot.IsPlayerHome) return;
                Vector2 court = house.CourtBounds.center;
                AddAddress(hillHomes, homeAddresses, house.Lot,
                    new Vector3(court.x, house.DoorWorld.y, court.y), house.ThresholdWorld, 8, hasEntranceRoute: true);
            }
        }

        private void AssignWorkplaces(IReadOnlyList<CityBuildingEntranceDescriptor> workplaces,
            Dictionary<BuildingLot, CityBuildingEntranceDescriptor> homeEntrances, CityLayout layout,
            List<int> shops, List<int> walks, List<int> leisure)
        {
            var nodes = new Dictionary<string, int>(workplaces.Count, StringComparer.Ordinal);
            for (int i = 0; i < plan.Nodes.Count; i++)
            {
                string id = plan.Nodes[i].Id;
                if (plan.IsPrivateWorkNode(i) && id.EndsWith(":inside", StringComparison.Ordinal)) nodes.Add(id, i);
            }
            var sorted = CityIndustrialPlan.ShiftOrder(workplaces, seed);
            var residents = new int[CityResidentLifeRules.ResidentCount];
            for (int id = 0; id < residents.Length; id++) residents[id] = id;
            Array.Sort(residents, (a, b) =>
            {
                int order = Hash(a, seed ^ 0x574F524B).CompareTo(Hash(b, seed ^ 0x574F524B));
                return order != 0 ? order : a.CompareTo(b);
            });
            for (int index = 0; index < sorted.Count; index++)
            {
                CityBuildingEntranceDescriptor site = sorted[index];
                if (!nodes.TryGetValue(site.InteriorNodeId, out int node))
                    throw new InvalidOperationException($"Workplace {site.WorkplaceId} has no pedestrian entrance.");
                workAddresses.Add(node, new Address(site.Lot, site.Threshold, node, EntranceFrontage(node)));
                int exit = 0;
                for (int i = index; i < residents.Length; i += sorted.Count)
                {
                    int resident = residents[i];
                    int home = Destination(resident, CityResidentActivity.Home);
                    if (components[home] != components[node])
                    {
                        Address address = Home(resident);
                        if (address.Building == null || !homeEntrances.TryGetValue(address.Building, out var homeEntrance))
                            throw new InvalidOperationException($"Resident {resident} at {plan.Nodes[home].Id} cannot reach {site.WorkplaceId}.");
                        home = ConnectHomeToPublicPavement(homeEntrance, components[node], layout);
                        homeConnections[resident] = new Address(address.Building, address.Entrance, home);
                        places[resident, (int)CityResidentActivity.Home] = home;
                        places[resident, (int)CityResidentActivity.ReturningHome] = home;
                        uint hash = Hash(resident, seed);
                        places[resident, (int)CityResidentActivity.Shopping] = SelectConnected(shops, home, hash >> 10);
                        places[resident, (int)CityResidentActivity.Walking] = SelectConnected(walks, home, hash >> 15);
                        places[resident, (int)CityResidentActivity.Leisure] = SelectConnected(
                            HasConnectedAddress(home, leisure) ? leisure : walks, home, hash >> 19);
                    }
                    workplaceByResident[resident] = site;
                    places[resident, (int)CityResidentActivity.Work] = node;
                    workExitOrder[resident] = exit++;
                    int shift = CityIndustrialPlan.Shift(index);
                    double minutes = DistancesTo(node)[home] / MetresPerGameMinute + HomeApproachMinutes(resident);
                    workdays[resident] = new CityResidentWorkday(shift, workExitOrder[resident], minutes, minutes);
                }
            }
        }

        private int ConnectHomeToPublicPavement(CityBuildingEntranceDescriptor entrance, int component, CityLayout layout)
        {
            // The old nearest node can be a detached courtyard loop. Keep the
            // house and use the actual paved approach's other end instead.
            Vector3 end = entrance.Points[entrance.Points.Count - 1];
            int nearest = -1;
            float best = CityBusStopWaitPlanner.MaximumNodeDistance * CityBusStopWaitPlanner.MaximumNodeDistance;
            for (int index = 0; index < plan.Nodes.Count; index++)
            {
                if (components[index] != component || plan.IsPrivateWorkNode(index)) continue;
                Vector3 node = plan.Nodes[index].Position;
                float distance = (node - end).sqrMagnitude;
                if (distance >= best) continue;
                int steps = Mathf.Max(1, Mathf.CeilToInt(Mathf.Sqrt(distance) / .45f));
                bool supported = true;
                for (int step = 0; step <= steps; step++)
                {
                    Vector3 point = Vector3.Lerp(end, node, step / (float)steps);
                    if (CityStreetSurfacePlanner.TrySamplePublicSidewalkTop(layout,
                        new Vector2(point.x, point.z), out float top) && Mathf.Abs(top - point.y) <= .28f) continue;
                    supported = false;
                    break;
                }
                if (!supported) continue;
                nearest = index;
                best = distance;
            }
            if (nearest < 0)
                throw new InvalidOperationException($"Home {entrance.Lot.Cell} has no connected pavement near {end:F3} in component {component}.");
            return nearest;
        }

        internal void EstimateWorkCommutes(CityResidentTransitPlanner transit)
        {
            if (workdays == null) return;
            for (int id = 0; id < workdays.Length; id++)
            {
                int home = Destination(id, CityResidentActivity.Home);
                int work = Destination(id, CityResidentActivity.Work);
                float outbound = transit.EstimateWorkTripSeconds(home, work);
                transit.Plan(work, home, out float inbound);
                double approach = HomeApproachMinutes(id);
                workdays[id] = new CityResidentWorkday(workdays[id].ShiftStart, workExitOrder[id],
                    outbound * GameTimeState.GameMinutesPerRealSecond + approach,
                    inbound * GameTimeState.GameMinutesPerRealSecond + approach);
            }
        }

        private double HomeApproachMinutes(int resident)
        {
            BuildingLot home = Home(resident).Building;
            return home != null && homeApproachMinutes.TryGetValue(home, out double minutes) ? minutes : 0d;
        }

        public CityResidentWorkday? Workday(int resident) => workdays?[resident];
        public CityBuildingEntranceDescriptor WorkEntrance(int resident) => workplaceByResident?[resident];

        private void AssignKioskLeisure()
        {
            var nodes = new int[RidgeKioskCourtPlan.Capacity];
            Array.Fill(nodes, -1);
            Array.Fill(kioskWaiting, -1);
            for (int node = 0; node < plan.Nodes.Count; node++)
            {
                string id = plan.Nodes[node].Id;
                if (!id.StartsWith(RidgeKioskCourtPlan.NodePrefix, StringComparison.Ordinal)) continue;
                if (id == RidgeKioskCourtPlan.NodePrefix + "entry") KioskEntryNode = node;
                else if (id == RidgeKioskCourtPlan.NodePrefix + "window") KioskWindowNode = node;
                else
                    for (int place = 0; place < nodes.Length; place++)
                    {
                        if (id == RidgeKioskCourtPlan.PlaceId(place)) { nodes[place] = node; break; }
                        if (id == RidgeKioskCourtPlan.WaitingId(place)) { kioskWaiting[place] = node; break; }
                    }
            }
            if (KioskEntryNode < 0 || KioskWindowNode < 0 ||
                Array.IndexOf(kioskWaiting, -1) >= 0 || Array.IndexOf(nodes, -1) >= 0) return;
            foreach (int index in plan.GetLinkIndices(KioskEntryNode))
            {
                var link = plan.Links[index];
                if (link.Kind != CityPedestrianLinkKind.HomeEntrance || link.SecondNodeIndex != KioskEntryNode) continue;
                kioskGateNode = link.FirstNodeIndex;
                break;
            }
            if (kioskGateNode < 0) return;
            IReadOnlyList<float> distance = DistancesTo(KioskEntryNode);
            var candidates = new List<(int id, float distance, uint rank)>();
            for (int id = 0; id < CityResidentLifeRules.ResidentCount; id++)
            {
                if (!CityResidentLifeRules.HasWorkSchedule(id) || DefaultNpcPopulation.IsWomanPedestrian(id)) continue;
                float home = distance[Destination(id, CityResidentActivity.Home)];
                float work = distance[Destination(id, CityResidentActivity.Work)];
                if (!float.IsFinite(home) || !float.IsFinite(work)) continue;
                candidates.Add((id, home * .7f + work * .3f, Hash(id, seed)));
            }
            candidates.Sort((a, b) => a.distance != b.distance ? a.distance.CompareTo(b.distance) : a.rank.CompareTo(b.rank));
            for (int place = 0; place < Math.Min(nodes.Length, candidates.Count); place++)
            {
                int id = candidates[place].id;
                kioskPlaces[id] = place + 1;
                places[id, (int)CityResidentActivity.Leisure] = nodes[place];
                publicLeisureNodes.Add(nodes[place]);
            }
        }

        private void AssignDistrictKiosks(CityLayout layout)
        {
            var nodes = new Dictionary<string, int>();
            for (int i = 0; i < plan.Nodes.Count; i++)
                if (DistrictKioskCourtPlan.IsNode(plan.Nodes[i].Id))
                    nodes.Add(plan.Nodes[i].Id, i);
            foreach (var site in CityKioskSites.ForLayout(layout).Sites)
            {
                if (site.DistrictCourt is not { } court || !nodes.TryGetValue(court.Node("gate"), out int gate)) continue;
                int window = nodes[court.Node("window")];
                int returns = court.Residential ? -1 : nodes[court.Node("return")];
                var distancesToCourt = DistancesTo(gate);
                var candidates = new List<(int Id, float Score, double Arrival)>();
                for (int id = 0; id < CityResidentLifeRules.ResidentCount; id++)
                {
                    if (kioskPlaces[id] != 0 || districtVisits[id].Court != null ||
                        DefaultNpcPopulation.IsWomanPedestrian(id)) continue;
                    float home = distancesToCourt[Destination(id, CityResidentActivity.Home)];
                    float work = distancesToCourt[Destination(id, CityResidentActivity.Work)];
                    if (!float.IsFinite(home) || !float.IsFinite(work)) continue;
                    double arrival = workdays[id].Release + work / MetresPerGameMinute;
                    if (arrival >= 19.5d * 60d) continue;
                    candidates.Add((id, court.Residential ? home + .15f * work : work + .12f * home, arrival));
                }
                candidates.Sort((a, b) =>
                {
                    int order = a.Score.CompareTo(b.Score);
                    return order != 0 ? order : a.Id.CompareTo(b.Id);
                });
                int count = Math.Min(court.Capacity, candidates.Count);
                // Nearest homes/workplaces choose the cast. Time of actual shift release orders the arrivals.
                candidates.Sort(0, count, Comparer<(int Id, float Score, double Arrival)>.Create((a, b) =>
                {
                    int order = a.Arrival.CompareTo(b.Arrival);
                    return order != 0 ? order : a.Id.CompareTo(b.Id);
                }));
                for (int slot = 0; slot < count; slot++)
                {
                    var candidate = candidates[slot];
                    double departure = court.Residential
                        ? (slot == 2 ? 20 * 60 + 26 : 21 * 60 + 20 + slot * 23)
                        : candidate.Arrival + (slot == 0 ? 33 : slot == 1 ? 73 : 59);
                    int place = nodes[court.PlaceNode(slot)];
                    districtVisits[candidate.Id] = new DistrictVisit(court, slot, gate, window, returns, departure);
                    places[candidate.Id, (int)CityResidentActivity.Leisure] = place;
                    publicLeisureNodes.Add(place);
                }
            }
        }

        internal int KioskPlace(int resident) => kioskPlaces[resident] - 1;
        internal int KioskWaitingNode(int place) => kioskWaiting[place];

        internal bool HasEnteredKioskRoute(int node) => node >= 0 && node != kioskGateNode &&
            plan.Nodes[node].Id.StartsWith(RidgeKioskCourtPlan.NodePrefix, StringComparison.Ordinal);

        internal float KioskApproachLimit(Route route, Vector3? prefix, int destination)
        {
            const float visibleWalkInMetres = 28f;
            float prefixLength = prefix.HasValue ? PrefixLength(route, prefix.Value) : 0f;
            float courtLeg = DistancesTo(destination)[kioskGateNode];
            return Mathf.Max(0f, prefixLength + route.Length - courtLeg - visibleWalkInMetres);
        }

        public readonly struct Address
        {
            public readonly BuildingLot Building;
            public readonly Vector3 Entrance;
            public readonly int PavementNode;
            public readonly int FrontageNode;
            internal Address(BuildingLot building, Vector3 entrance, int node, int frontage = -1)
            {
                Building = building;
                Entrance = entrance;
                PavementNode = node;
                FrontageNode = frontage < 0 ? node : frontage;
            }
        }

        public Address Home(int resident) => homeConnections[resident].Building != null ? homeConnections[resident] :
            AddressAt(homeAddresses, Destination(resident, CityResidentActivity.Home));
        internal int HomeFrontage(int resident) => Home(resident).FrontageNode;
        public Address Workplace(int resident) => AddressAt(workAddresses, Destination(resident, CityResidentActivity.Work));

        private Address AddressAt(Dictionary<int, Address> addresses, int node)
        {
            if (addresses.TryGetValue(node, out Address address)) return address;
            return HasPavement ? new Address(null, plan.Nodes[node].Position, node) : new Address(null, Vector3.zero, -1);
        }

        private void AddAddress(List<int> nodes, Dictionary<int, Address> addresses, BuildingLot lot,
            Vector3 approach, Vector3 entrance, int maximum, bool hasEntranceRoute = false)
        {
            if (nodes.Count >= maximum || !CityBusStopWaitPlanner.TryFindNearestNode(plan, approach, out int node)) return;
            AddUnique(nodes, node);
            if (!addresses.ContainsKey(node))
                addresses.Add(node, new Address(lot, entrance, node, hasEntranceRoute ? EntranceFrontage(node) : node));
        }

        private int EntranceFrontage(int node)
        {
            // Entrance links point from the public pavement toward their house.
            // A split may reuse an existing public node at the junction.
            for (int visited = 0; visited < plan.Nodes.Count; visited++)
            {
                int parent = node;
                foreach (int index in plan.GetLinkIndices(node))
                {
                    CityPedestrianLink link = plan.Links[index];
                    if (link.IsPrivateEntrance && link.SecondNodeIndex == node)
                    {
                        parent = link.FirstNodeIndex;
                        break;
                    }
                }
                if (parent == node) break;
                node = parent;
            }
            return node;
        }

        public CityResidentLifeSample Schedule(int resident, int day, double minute)
        {
            if (workdays != null)
                return CityResidentLifeRules.EvaluateWorkday(resident, day, minute, seed, workdays[resident], KioskPlace(resident),
                    districtVisits[resident].Court != null ? districtVisits[resident].Departure : null);
            return kioskPlaces[resident] == 0
                ? CityResidentLifeRules.Evaluate(resident, day, minute, seed)
                : CityResidentLifeRules.EvaluateKioskRegular(resident, KioskPlace(resident), day, minute, seed);
        }

        public int Destination(int resident, CityResidentActivity activity) => places[resident, (int)activity];
        public IReadOnlyList<float> DistancesTo(int node)
        {
            if (!distances.TryGetValue(node, out float[] result))
            {
                result = CityBusStopWaitPlanner.CreateNodeDistances(plan, node);
                distances.Add(node, result);
            }
            return result;
        }

        public bool TrySample(int resident, int day, double minute, out StreetSample sample)
        {
            sample = default;
            if (plan.Nodes.Count < 2) return false;
            if (Journeys != null) return Journeys.TrySample(resident, day * 1440d + minute, out sample);
            CityResidentLifeSample schedule = Schedule(resident, day, minute);
            int destination = Destination(resident, schedule.Activity);
            double now = day * 1440d + minute;
            Route route;
            double elapsed;
            Vector3? retainedStart = null;
            if (retainedRoutes[resident] != null && retainedActivity[resident] == schedule.StartedAt && now >= retainedAt[resident])
            {
                route = retainedRoutes[resident];
                elapsed = now - retainedAt[resident];
                retainedStart = retainedPosition[resident];
            }
            else
            {
                route = routes[resident, (int)schedule.Activity, (int)schedule.PreviousActivity];
                if (route == null)
                {
                    route = BuildRoute(Destination(resident, schedule.PreviousActivity), destination);
                    routes[resident, (int)schedule.Activity, (int)schedule.PreviousActivity] = route;
                }
                elapsed = Math.Max(0d, now - schedule.StartedAt);
            }
            bool outdoor = schedule.Activity == CityResidentActivity.Walking || schedule.Activity == CityResidentActivity.Shopping;
            double travelled = elapsed * MetresPerGameMinute;
            float prefix = retainedStart.HasValue ? PrefixLength(route, retainedStart.Value) : 0f;
            double initialLength = prefix + route.Length;
            bool returning = false;
            if (travelled >= initialLength)
            {
                if (schedule.Activity == CityResidentActivity.Leisure)
                    return TrySampleLeisure(destination, schedule, out sample);
                if (!outdoor) return false;
                Route circuit = circuits[resident, (int)schedule.Activity];
                if (circuit == null)
                {
                    circuit = BuildRoute(HomeFrontage(resident), destination);
                    circuits[resident, (int)schedule.Activity] = circuit;
                }
                if (circuit.Length <= .001f) return false;
                // Finish the actual delayed leg first, then resume the full
                // public frontage circuit. Repeated recycling cannot shorten it.
                bool startsAtPublic = route.Nodes[route.Nodes.Length - 1] == destination;
                double phase = (travelled - initialLength + (startsAtPublic ? circuit.Length : 0d)) % (2d * circuit.Length);
                returning = phase >= circuit.Length;
                travelled = returning ? 2d * circuit.Length - phase : phase;
                route = circuit; prefix = 0f; retainedStart = null;
            }
            return SampleRoute(route, travelled, retainedStart, returning, schedule, out sample);
        }

        internal bool TrySampleLeisure(int node, CityResidentLifeSample schedule, out StreetSample sample)
        {
            if (publicLeisureNodes.Contains(node))
            {
                string id = plan.Nodes[node].Id;
                bool courtPlace = id.StartsWith(RidgeKioskCourtPlan.NodePrefix, StringComparison.Ordinal) ||
                    DistrictKioskCourtPlan.IsNode(id);
                foreach (int index in plan.GetLinkIndices(node))
                {
                    CityPedestrianLink link = plan.Links[index];
                    if (link.Kind != CityPedestrianLinkKind.Sidewalk && !courtPlace) continue;
                    sample = new StreetSample(plan.Nodes[node].Position, link.Other(node), node, node, schedule, atLeisureDestination: true);
                    return true;
                }
            }
            sample = default;
            return false;
        }

        internal bool SampleRoute(Route route, double travelled, Vector3? retainedStart, bool returning,
            CityResidentLifeSample schedule, out StreetSample sample)
        {
            sample = default;
            float prefix = retainedStart.HasValue ? PrefixLength(route, retainedStart.Value) : 0f;
            if (prefix > .001f && travelled < prefix)
            {
                Vector3 position = SamplePrefix(route, retainedStart.Value, (float)travelled, prefix);
                sample = new StreetSample(position, route.StartPrevious, route.Nodes[0], route.Nodes[route.Nodes.Length - 1], schedule);
                return true;
            }
            if (route.Nodes.Length < 2) return false;
            travelled = Math.Max(0d, travelled - prefix);
            int first = route.FirstLink(ref travelled);
            for (int i = first; i < route.Links.Length; i++)
            {
                CityPedestrianLink link = plan.Links[route.Links[i]];
                float lengthOfLink = LinkLength(link);
                if (travelled > lengthOfLink && i < route.Links.Length - 1) { travelled -= lengthOfLink; continue; }
                int from = route.Nodes[i], to = route.Nodes[i + 1];
                float fraction = Mathf.Clamp01((float)(travelled / Math.Max(.001f, lengthOfLink)));
                Vector3 position = Vector3.Lerp(plan.Nodes[from].Position, plan.Nodes[to].Position, fraction);
                if (link.Path != null)
                {
                    bool forward = from == link.FirstNodeIndex;
                    Vector2 point = link.Path.SampleDistance((forward ? fraction : 1f - fraction) * link.Path.Length).Position;
                    position.x = point.x; position.z = point.y;
                    if (link.PathHeightSampler != null) position.y = link.PathHeightSampler(point);
                }
                sample = new StreetSample(position, returning ? to : from, returning ? from : to,
                    returning ? route.Nodes[0] : route.Nodes[route.Nodes.Length - 1], schedule);
                return true;
            }
            return false;
        }

        /// <summary>Continue from the real actor after a bus, a rest or a
        /// collision delay; the background never rewinds to its planned start.</summary>
        public void Retain(int resident, CityPedestrianActor actor, int day, double minute)
        {
            if (actor.TargetNodeIndex < 0 || actor.PreviousNodeIndex < 0 || actor.IsAttachedToVehicle) return;
            if (Journeys != null)
            {
                Journeys.RetainWalk(resident, actor, day * 1440d + minute);
                return;
            }
            CityResidentLifeSample schedule = Schedule(resident, day, minute);
            int goal = actor.ResidentDestinationNode >= 0 ? actor.ResidentDestinationNode : Destination(resident, schedule.Activity);
            Route remaining = BuildRoute(actor.TargetNodeIndex, goal);
            remaining.StartPrevious = actor.PreviousNodeIndex;
            retainedRoutes[resident] = remaining;
            retainedPosition[resident] = actor.Position;
            retainedAt[resident] = day * 1440d + minute;
            retainedActivity[resident] = schedule.StartedAt;
        }

        internal Route BuildRoute(int start, int goal) =>
            BuildRoute(plan, start, goal, DistancesTo(goal), routeNodes, routeLinks, routeEnds);

        // One-off route requests outside the resident world do not need a
        // distance index or share the live simulation's construction buffers.
        internal static Route BuildRoute(CityPedestrianPlan plan, int start, int goal, IReadOnlyList<float> distance,
            CityAmbientWalkPlan children = null) =>
            BuildRoute(plan, start, goal, distance, new List<int>(), new List<int>(), null, children);

        private static Route BuildRoute(CityPedestrianPlan plan, int start, int goal, IReadOnlyList<float> distance,
            List<int> nodes, List<int> links, List<double> ends, CityAmbientWalkPlan children = null)
        {
            nodes.Clear();
            links.Clear();
            ends?.Clear();
            nodes.Add(start);
            int current = start;
            float total = 0f;
            double accumulated = 0d;
            for (int guard = 0; current != goal && guard < plan.Nodes.Count; guard++)
            {
                int best = -1;
                float cost = float.PositiveInfinity;
                var choices = plan.GetLinkIndices(current);
                for (int i = 0; i < choices.Count; i++)
                {
                    int linkIndex = choices[i];
                    if (children != null && !children.Allows(linkIndex, true, CityWalkerLoad.None)) continue;
                    CityPedestrianLink link = plan.Links[linkIndex];
                    int other = link.Other(current);
                    float next = LinkLength(plan, link) + distance[other];
                    if (next < cost) { cost = next; best = linkIndex; }
                }
                if (best < 0 || float.IsPositiveInfinity(cost)) break;
                CityPedestrianLink selected = plan.Links[best];
                current = selected.Other(current);
                float length = LinkLength(plan, selected);
                nodes.Add(current);
                links.Add(best);
                total += length;
                accumulated += length;
                ends?.Add(accumulated);
            }
            return new Route(nodes.ToArray(), links.ToArray(), total, links.Count >= 8 ? ends?.ToArray() : null);
        }

        private CityPedestrianLink PrefixLink(Route route)
        {
            foreach (int index in plan.GetLinkIndices(route.Nodes[0]))
                if (plan.Links[index].Other(route.Nodes[0]) == route.StartPrevious) return plan.Links[index];
            return null;
        }
        internal float PrefixLength(Route route, Vector3 start)
        {
            CityPedestrianLink link = PrefixLink(route);
            if (link?.Path == null) return Vector3.Distance(start, plan.Nodes[route.Nodes[0]].Position);
            float along = link.Path.Project(new Vector2(start.x, start.z)).DistanceAlong;
            return route.Nodes[0] == link.SecondNodeIndex ? link.Path.Length - along : along;
        }
        private Vector3 SamplePrefix(Route route, Vector3 start, float travelled, float length)
        {
            CityPedestrianLink link = PrefixLink(route);
            if (link?.Path == null) return Vector3.Lerp(start, plan.Nodes[route.Nodes[0]].Position, travelled / length);
            float along = link.Path.Project(new Vector2(start.x, start.z)).DistanceAlong;
            bool forward = route.Nodes[0] == link.SecondNodeIndex;
            Vector2 point = link.Path.SampleDistance(along + (forward ? travelled : -travelled)).Position;
            float height = link.PathHeightSampler != null ? link.PathHeightSampler(point) : Mathf.Lerp(start.y, plan.Nodes[route.Nodes[0]].Position.y, travelled / length);
            return new Vector3(point.x, height, point.y);
        }

        private bool HasConnectedAddress(int home, List<int> candidates)
        {
            foreach (int node in candidates)
                if (node != home && components[node] == components[home]) return true;
            return false;
        }

        private int SelectConnected(List<int> candidates, int home, uint hash)
        {
            for (int i = 0; i < candidates.Count; i++)
            {
                int candidate = candidates[(int)((hash + (uint)i) % (uint)candidates.Count)];
                if (components[candidate] == components[home] && candidate != home) return candidate;
            }
            foreach (int link in plan.GetLinkIndices(home)) return plan.Links[link].Other(home);
            return home;
        }
        private void AddPlace(List<int> list, Vector3 position, int maximum)
        {
            if (list.Count >= maximum) return;
            if (CityBusStopWaitPlanner.TryFindNearestNode(plan, position, out int node)) AddUnique(list, node);
        }
        private static void AddUnique(List<int> list, int node) { if (!list.Contains(node)) list.Add(node); }
        private float LinkLength(CityPedestrianLink link) => LinkLength(plan, link);
        private static float LinkLength(CityPedestrianPlan plan, CityPedestrianLink link) => link.Path?.Length ??
            Vector3.ProjectOnPlane(plan.Nodes[link.FirstNodeIndex].Position - plan.Nodes[link.SecondNodeIndex].Position, Vector3.up).magnitude;
        private int[] CreateComponents()
        {
            var result = new int[plan.Nodes.Count];
            for (int i = 0; i < result.Length; i++) result[i] = -1;
            var queue = new Queue<int>();
            int component = 0;
            for (int root = 0; root < result.Length; root++)
            {
                if (result[root] >= 0) continue;
                result[root] = component++; queue.Enqueue(root);
                while (queue.Count > 0)
                {
                    int node = queue.Dequeue();
                    foreach (int index in plan.GetLinkIndices(node))
                    {
                        int other = plan.Links[index].Other(node);
                        if (result[other] >= 0) continue;
                        result[other] = result[node]; queue.Enqueue(other);
                    }
                }
            }
            return result;
        }
        private static uint Hash(int id, int seed) => CityPedestrianStableHash.Combine(unchecked((uint)seed), unchecked((uint)id + 0xC171u));
        internal sealed class Route
        {
            public readonly int[] Nodes, Links;
            public readonly float Length;
            public int StartPrevious;
            private readonly double[] ends;

            public Route(int[] nodes, int[] links, float length, double[] ends = null)
            {
                Nodes = nodes;
                Links = links;
                Length = length;
                StartPrevious = nodes[0];
                this.ends = ends;
            }

            // Search from absolute travel, including after a time jump or on
            // a return leg. At an exact junction the incoming link still owns it.
            internal int FirstLink(ref double travelled)
            {
                if (ends == null) return 0;
                int lo = 0, hi = ends.Length - 1;
                while (lo < hi)
                {
                    int mid = (lo + hi) >> 1;
                    if (travelled > ends[mid]) lo = mid + 1;
                    else hi = mid;
                }
                if (lo > 0) travelled -= ends[lo - 1];
                return lo;
            }
        }
        public readonly struct StreetSample
        {
            public readonly Vector3 Position;
            public readonly int FromNode, ToNode, Destination;
            public readonly CityResidentLifeSample Schedule;
            internal readonly bool AtLeisureDestination;
            public StreetSample(Vector3 position, int from, int to, int destination, CityResidentLifeSample schedule,
                bool atLeisureDestination = false)
            {
                Position = position;
                FromNode = from;
                ToNode = to;
                Destination = destination;
                Schedule = schedule;
                AtLeisureDestination = atLeisureDestination;
            }
        }
    }
}
