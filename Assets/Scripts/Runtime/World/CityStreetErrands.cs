using System;
using System.Collections.Generic;
using UnityEngine;

namespace BarPromenade
{
    /// <summary>Scheduled household visits at surveyed, non-interactive street edges.
    /// One cast per activity and district. The clock, not visibility, owns the visit.</summary>
    [DefaultExecutionOrder(342)]
    internal sealed class CityStreetErrands : MonoBehaviour
    {
        internal sealed class Site
        {
            internal StreetErrand Kind;
            internal readonly List<Pose> Candidates = new();
            internal Pose Place;
            internal CityStreetVisit Visit;
            internal double LastPose = -1;
            internal bool Finished;
            internal bool Fitted;
            internal Transform Hinge;
            internal int SearchFrom;
            internal bool Showing => Visit != null && Visit.Root.gameObject.activeSelf;
        }

        private readonly List<Site> sites = new(10);
        private readonly List<Rect> platforms = new();
        private readonly Plane[] planes = new Plane[6];
        private CityGameRoot city;
        private CityStreetSupportPlan roads;
        private CityGroundSurfaceSystem ground;
        private float review;
        private int active;
        private Vector3 lastSurvey;
        private bool surveyed;
        internal IReadOnlyList<Site> Sites => sites;

        internal static void Install(CityGameRoot city, CityWorldResult world, bool lower, bool ridge)
        {
            if (!city.Layout.SpatialPlan.IsCompactCoastal) return;
            var owner = new GameObject("Street errands");
            owner.transform.SetParent(world.Root.transform, false);
            var life = owner.AddComponent<CityStreetErrands>();
            life.city = city;
            life.ground = world.Root.GetComponentInChildren<CityGroundSurfaceSystem>();
            life.roads = CityStreetSupportPlan.ForLayout(city.Layout);
            life.Survey(world, lower, ridge);
        }

        private void Add(StreetErrand kind, Vector3 origin, Vector3 forward)
        {
            if (forward.sqrMagnitude < .01f) return;
            Site site = null;
            foreach (var existing in sites)
                if (existing.Kind == kind) { site = existing; break; }
            if (site == null) { site = new Site { Kind = kind }; sites.Add(site); }
            if (site.Candidates.Count < 96)
                site.Candidates.Add(new Pose(origin, Quaternion.LookRotation(Vector3.ProjectOnPlane(forward, Vector3.up))));
        }

        private void Survey(CityWorldResult world, bool lower, bool ridge)
        {
            var layout = city.Layout;
            foreach (var (line, stop, _, _, _) in CityBusNetworkFurniture.Platforms(city.BusPlans))
            {
                platforms.Add(CityBusPlatformClearance.ShelterReservation(stop.ShelterPosition, stop.Forward, stop.RoadsideForward));
                platforms.Add(CityBusPlatformClearance.PassengerAccess(stop.Position, stop.Forward, stop.ShelterPosition, stop.RoadsideForward));
                platforms.Add(CityBusPlatformClearance.PavementApproach(stop.Position, stop.Forward, stop.RoadsideForward));
                platforms.Add(CityBusStopWaitPlanner.QueueApron(line, stop, layout));
            }
            if (ridge)
            {
                // The open bay already contains a loose wheel and a moped on its
                // stand. Work at the actual fork, never on a substitute wheel.
                if (RidgeGaragePlan.ForLayout(layout) is { } garage)
                {
                    Transform hinge = null;
                    foreach (var roof in world.KioskRainShelters)
                        if (roof && roof.name == "Garage workshop rain shelter")
                            hinge = roof.transform.parent.Find("Workshop hinge");
                    sites.Add(new Site { Kind = StreetErrand.Garage, Fitted = true,
                        Hinge = hinge,
                        Place = new Pose(garage.Origin + CityStreetVisit.Fork, Quaternion.identity) });
                }
                foreach (var house in CityHillsideNeighborhoodPlan.ForLayout(layout).Buildings)
                {
                    if (house.Lot.IsPlayerHome || house.OnSummitStreet || house.SideOpeningSegment >= 0) continue;
                    var direction = house.StreetContactWorld - house.DoorWorld;
                    if (direction.sqrMagnitude < 1f) continue;
                    var kind = house.Bank == CityTerraceTransportBank.West ? StreetErrand.WestSteps : StreetErrand.EastSteps;
                    // Leave the centre of the approach and the through pavement clear.
                    var side = Vector3.Cross(Vector3.up, direction).normalized;
                    foreach (var sign in new[] { -1, 1 })
                    {
                        Add(kind, house.DoorWorld + direction * .42f + side * (sign * .87f), -direction);
                        Add(kind, house.DoorWorld + direction * .18f + side * (sign * 1.45f), -direction);
                    }
                }
            }
            if (!lower) return;
            // Carry the stool out from a real vestibule, and use the opposite
            // service wall for laundry. The full walk is surveyed in Fit().
            foreach (var lot in layout.BuildingLots)
            {
                if (!CityResidentialBank.Applies(layout, lot)) continue;
                var pose = CityBuildingPrototypePlacement.ResolveExpectedCityPose(lot);
                var entry = pose.TransformPoint(CityBuildingAssetProvider.GetExpectedEntranceThreshold(lot.BuildingVariant));
                var across = Vector3.Cross(Vector3.up,lot.FacadeForward);
                // Start on the solid side of the vestibule. The through
                // house keeps its entire passage and the strip to its jamb.
                foreach (int sign in new[] { -1, 1 })
                {
                    if (lot.BuildingVariant == 3 && sign > 0) continue;
                    Add(StreetErrand.Stool, entry + lot.FacadeForward * 1.39f + across * (sign * 1.23f), lot.FacadeForward);
                }
                if (lot.BuildingVariant != 0 && lot.BuildingVariant != 1) continue;
                var shell = CityBuildingAssetProvider.GetExpectedEnvelope(lot.District,lot.BuildingVariant);
                // Five rear bays. The rack fits between reveals, clear of
                // both sills and the service grille at the end of the wall.
                foreach (int sign in new[] { 1, -1 })
                    Add(StreetErrand.Linen, pose.TransformPoint(new Vector3(sign*shell.x*.1f,0,-shell.z*.5f-1.53f)),
                        lot.FacadeForward);
            }
            foreach (var court in CityResidentialCourtyardPlan.ForLayout(layout).Courts)
            {
                foreach (var prop in court.Props)
                {
                    if (prop.Kind == CityResidentialCourtyardPropKind.EntranceCanopy)
                        Add(StreetErrand.Chair, prop.World(new Vector3(-1.17f, 0f, 1.96f)), -prop.Forward);
                    if (prop.Kind == CityResidentialCourtyardPropKind.UtilityShelter)
                        Add(StreetErrand.Table, prop.World(new Vector3(-.98f, 0f, 2.65f)), -prop.Forward);
                }
                Vector3 along = (court.WallEnd - court.WallStart).normalized;
                Rect open = court.OpenCenterBounds;
                Vector3 centre = new(open.center.x, court.CommonCenter.y, open.center.y);
                // A four-metre court accommodates a table lengthways. The
                // service shed itself is sometimes on a raised foundation.
                Add(StreetErrand.Table, centre, along);
                Add(StreetErrand.Table, centre, court.GroupForward);
                Add(StreetErrand.Table, centre + along * 1.03f, court.GroupForward);
                Add(StreetErrand.Rug, centre, along);
                Add(StreetErrand.Rug, centre, court.GroupForward);
                Add(StreetErrand.Dog, centre + along * .67f, court.GroupForward);
            }
            foreach (var court in layout.CourtyardBlocks)
            {
                Vector3 axis = court.Primary.FacadeForward;
                Vector3 cross = Vector3.Cross(Vector3.up, axis);
                foreach (float lane in new[] { 0f, -1.5f, 1.5f })
                {
                    Add(StreetErrand.Table, court.CourtCenter + cross * lane, axis);
                    Add(StreetErrand.Table, court.CourtCenter + axis * lane, cross);
                    Add(StreetErrand.Chair, court.CourtCenter + cross * lane, -axis);
                    Add(StreetErrand.Rug, court.CourtCenter + axis * lane, cross);
                    Add(StreetErrand.Rug, court.CourtCenter + cross * lane, axis);
                }
            }
            // The glazed workshop faces a different street from its door.
            if (CityMetalWorkshop.Select(layout) is { } workshop)
                foreach (float x in new[] { -8.64f, -9.38f, -10.21f, -11.07f })
                foreach (float z in new[] { .36f, 2.74f, -2.72f })
                    Add(StreetErrand.Cart, workshop.Center + workshop.FacadeRotation * new Vector3(x, 0f, z),
                        workshop.FacadeForward);
            // Loading strip along the outer kerb, clear of the central walk-in
            // gap, lamps, vehicle aisle and unloading stand.
            foreach (var lot in DistrictParkingPlan.ForLayout(layout))
                if (lot.District == CityDistrictKind.Industrial)
                    foreach (float z in new[] { -3.49f, 3.49f })
                        Add(StreetErrand.Cart, lot.Point(-5.12f, z), lot.Rotation * Vector3.forward);
            foreach (var lot in layout.BuildingLots)
            {
                bool shop = lot.IsSupermarket;
                if (!shop && lot.IndustrialPurpose != CityIndustrialPurpose.MetalWorkshop) continue;
                Vector3 normal = shop ? new Vector3(lot.FrontageDirection.x, 0, lot.FrontageDirection.y) : lot.FacadeForward;
                Vector3 right = Vector3.Cross(Vector3.up, normal);
                var task = shop ? StreetErrand.Groceries : StreetErrand.Cart;
                // The shop's walk is 4.8 m wide. Keep the central path to the door open.
                foreach (float sign in new[] { -1f, 1f })
                {
                    Vector3 along = right * sign;
                    foreach (float depth in new[] { 1.12f, 1.81f, 2.6f, 3.55f, 4.55f })
                    {
                        Vector3 front = lot.DoorPosition + normal * depth;
                        if (shop) Add(task, front + along * 1.52f, -normal);
                        Add(task, front + along * 3.55f, along);
                        Add(task, front + along * 5.28f, along);
                    }
                    foreach (float offset in new[] { 3.52f, 5.32f, 7.27f })
                    foreach (float depth in new[] { -.48f, -.99f, -1.68f })
                        Add(task, lot.SidewalkArrivalPosition + along * offset + normal * depth, along);
                }
            }
            foreach (var kiosk in CityKioskSites.ForLayout(layout).Sites)
                if (!kiosk.IsRidge)
                    foreach (float depth in new[] { .4f, .08f, .74f, 1.12f })
                    foreach (float offset in new[] { 1.02f, -1.02f, 1.56f, 2.20f })
                        Add(StreetErrand.Coins, kiosk.Approach + kiosk.Rotation * new Vector3(offset, 0f, depth),
                            kiosk.Rotation * Vector3.back);
            if (world.DecorationPlan != null)
                foreach (var prop in world.DecorationPlan.Descriptors)
                    if (prop.Kind == CityDecorationKind.RoadsideDumpsterAndUtility)
                    {
                        // Keep the lid interaction and its approach in the middle free.
                        Vector3 flank = Vector3.Cross(Vector3.up, prop.Forward) * 1.08f;
                        Vector3 front = prop.Position + prop.Forward * 1.26f;
                        Add(StreetErrand.Salvage, front + flank, -prop.Forward);
                        Add(StreetErrand.Salvage, front - flank, -prop.Forward);
                    }
            if (layout.River != null)
                foreach (var rail in CityRailRestSpot.AlongQuays(layout))
                {
                    // Retain the central rest slot and the two walking lanes behind it.
                    Add(StreetErrand.Quay, rail.Feet + rail.RailRight * 2.35f, rail.Facing);
                    Add(StreetErrand.Quay, rail.Feet - rail.RailRight * 2.35f - rail.Facing * .24f, rail.Facing);
                    Add(StreetErrand.Dog, rail.Feet - rail.RailRight * 2.45f - rail.Facing * .55f, rail.RailRight);
                }
        }

        private static Vector3 Half(StreetErrand kind) => kind switch
        {
            StreetErrand.Stool => new(.53f, .84f, 1.06f),
            StreetErrand.Linen => new(.73f, .84f, 1.33f),
            StreetErrand.Rug => new(.47f, .84f, 2.44f),
            StreetErrand.Chair => new(.55f, .84f, 1.54f),
            StreetErrand.Table => new(.51f, .84f, 1.72f),
            StreetErrand.Cart => new(.42f, .84f, 1.92f),
            StreetErrand.Dog => new(.67f, .84f, 1.85f),
            StreetErrand.Quay => new(1.55f, .84f, .36f),
            StreetErrand.Coins => new(.33f, .84f, .35f),
            StreetErrand.Groceries => new(.38f, .84f, .48f),
            _ => new(.46f, .84f, .56f)
        };

        private bool Fit(StreetErrand kind, Pose place, out Pose result)
        {
            result = place;
            Vector3 half = Half(kind);
            Vector3 reach = place.rotation * (Vector3.forward * half.z);
            Vector3 across = place.rotation * (Vector3.right * half.x);
            if (!Floor(place.position, out var centre, out var up)) return false;
            if (kind is StreetErrand.Stool or StreetErrand.Linen && Mathf.Abs(centre.y - place.position.y) > .20f)
                return false;
            // Compare each foot to the local *plane*, not a horizontal slice
            // through the middle of a sloping walk. Reject steps and kerbs.
            if (up.y < .992f) return false;
            result.position = centre;
            result.rotation = Quaternion.FromToRotation(Vector3.up, up) * place.rotation;
            var area = new Rect(centre.x, centre.z, 0, 0);
            for (int i = 0; i < 4; i++)
            {
                Vector3 corner = centre + (i < 2 ? reach : -reach) + ((i & 1) == 0 ? across : -across);
                if (!Floor(corner, out var edge, out _) || Mathf.Abs(Vector3.Dot(edge - centre, up)) > .065f) return false;
                area.xMin = Mathf.Min(area.xMin, corner.x); area.xMax = Mathf.Max(area.xMax, corner.x);
                area.yMin = Mathf.Min(area.yMin, corner.z); area.yMax = Mathf.Max(area.yMax, corner.z);
            }
            foreach (var reserved in platforms) if (area.Overlaps(reserved)) return false;
            if (kind is StreetErrand.Stool or StreetErrand.Linen)
            {
                // Check the actual soles and the load in addition to the
                // bounding corners. A kerb or a tuft can lie between them.
                float start = kind == StreetErrand.Stool ? -.8f : -.95f;
                float end = kind == StreetErrand.Stool ? .7f : 1.25f;
                for (int j=0;j<=5;j++)
                for (int side=-1;side<=1;side+=2)
                {
                    var p = centre + result.rotation * new Vector3(.163f*side,0,Mathf.Lerp(start,end,j*.2f));
                    if (!Floor(p,out var support,out _) || Mathf.Abs(p.y-support.y) > .019f) return false;
                    if (kind == StreetErrand.Stool && j >= 3 && ground && ground.CanGrowGrassAt(new Vector2(p.x,p.z)))
                        return false;
                }
            }
            return !Physics.CheckBox(centre + up, half, result.rotation,
                CityPedestrianCollision.NonPedestrianMask, QueryTriggerInteraction.Ignore);
        }

        private bool Floor(Vector3 point, out Vector3 result, out Vector3 up)
        {
            result = point;
            up = Vector3.up;
            if (!Physics.Raycast(point + Vector3.up * .81f, Vector3.down, out var hit, 1.98f,
                CityPedestrianCollision.NonPedestrianMask, QueryTriggerInteraction.Ignore) || hit.normal.y < .973f) return false;
            result = hit.point;
            up = hit.normal;
            return !roads.TrySampleTop(new Vector2(point.x, point.z), out float road, out var kind) ||
                kind != FootstepGroundKind.Concrete || Mathf.Abs(road - hit.point.y) > .38f;
        }

        private void LateUpdate()
        {
            if (!city || !city.IsInitialized || city.IsDormant || !GameSessionState.IsGameTimeRunning ||
                GameTimeScaleRuntime.IsPaused || !city.Camera) return;
            Vector3 eye = city.Camera.transform.position;
            double minutes = GameSessionState.GameTimeOfDayMinutes;
            int day = GameSessionState.GameDayIndex;
            double now = (day * 1440d + minutes) / GameTimeState.GameMinutesPerRealSecond;
            review -= Time.deltaTime;
            bool survey = review <= 0f;
            bool arrival = !surveyed || (lastSurvey - eye).sqrMagnitude > 16f*16f;
            if (survey)
            {
                surveyed = true;
                lastSurvey = eye;
                review = .36f;
                GeometryUtility.CalculateFrustumPlanes(city.Camera, planes);
            }
            int builds = 1;
            foreach (var site in sites)
            {
                if (!site.Showing && !survey) continue;
                var clock = CityStreetDay.At(site.Kind, city.Layout.Seed, day, minutes);
                if (!site.Showing)
                {
                    if (!clock.Present || active >= 3 || builds == 0) continue;
                    if (site.Kind == StreetErrand.Stool && GameWeatherRules.EvaluateCurrent().RainIntensity > .48f) continue;
                    if (!Choose(site, eye, 6)) continue;
                    if (!arrival && (eye - site.Place.position).sqrMagnitude < 24f*24f && InView(site)) continue;
                    if (site.Visit == null) { site.Visit = new CityStreetVisit(transform, site.Kind, site.Hinge); builds--; }
                    site.Finished = false;
                    site.Visit.Root.gameObject.SetActive(true);
                    active++;
                }
                float sqr = (eye - site.Place.position).sqrMagnitude;
                // A watched pair stays beside its set-down load until the viewer turns away.
                site.Finished |= !clock.Present;
                if (survey && (sqr > 54f*54f || (site.Finished && (sqr > 26f*26f || !InView(site)))))
                {
                    site.Visit.Root.gameObject.SetActive(false);
                    if (site.Hinge) site.Hinge.localRotation = Quaternion.identity;
                    active--;
                    continue;
                }
                if (now >= site.LastPose && now - site.LastPose < (sqr > 625f ? .16f : sqr > 144f ? .066f : .025f)) continue;
                site.LastPose = now;
                site.Visit.Sample(site.Place, site.Finished ? 56f : clock.Second, (float)(now % 3600d));
            }
        }

        private bool InView(Site site) => GeometryUtility.TestPlanesAABB(planes,
            new Bounds(site.Place.position + Vector3.up, new Vector3(5f, 2.5f, 5f)));

        internal bool Choose(Site site, Vector3 eye, int budget = int.MaxValue)
        {
            if (site.Fitted) return (site.Place.position - eye).sqrMagnitude < 38f*38f;
            for (int i = 0; i < site.Candidates.Count && budget > 0; i++)
            {
                Pose pose = site.Candidates[site.SearchFrom];
                site.SearchFrom = (site.SearchFrom + 1) % site.Candidates.Count;
                if ((pose.position - eye).sqrMagnitude > 38f*38f) continue;
                budget--;
                if (!Fit(site.Kind, pose, out var fitted)) continue;
                bool clear = true;
                foreach (var other in sites)
                    if (other.Fitted && Conflicts(fitted, site.Kind, other.Place, other.Kind))
                    { clear = false; break; }
                if (!clear) continue;
                site.Place = fitted;
                site.Fitted = true;
                return true;
            }
            return false;
        }

        private static bool Conflicts(Pose a, StreetErrand first, Pose b, StreetErrand second)
        {
            Vector3 sizeA = Half(first), sizeB = Half(second);
            float clearance = Mathf.Max(sizeA.x, sizeA.z) + Mathf.Max(sizeB.x, sizeB.z) + .36f;
            return (a.position - b.position).sqrMagnitude < clearance * clearance;
        }
    }
}
