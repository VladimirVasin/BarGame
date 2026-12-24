using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace BarPromenade
{
    // Only surveyed gaps between blocks and inside hairpins. A rejected plot stays empty:
    // neither a walkable point nor the next available bit of pavement is a fallback.
    internal sealed class CityWatchPlan
    {
        internal readonly struct Site
        {
            internal readonly int Index;
            internal readonly Vector3 Position;
            internal readonly Quaternion Facing;
            internal readonly Rect Bounds, Clearance, GeneratorPad;
            internal static readonly Vector3 PadCenter = new(-.36f, -.055f, 1.91f);
            internal static readonly Vector3 PadSize = new(1.24f, .31f, .90f);
            internal bool Ridge => Position.z < -180f;

            internal Site(int index, float x, float y, float z, float yaw, bool tower)
            {
                Index = index;
                Position = new Vector3(x, y, z);
                Facing = Quaternion.Euler(0, yaw, 0);
                // Local +Z faces the street. Include the rear ladder, light arm, roof,
                // sentry at full extension and room to pass the fixed equipment.
                Bounds = Project(Position, Facing, tower ? 1.67f : 1.13f,
                    tower ? -1.90f : -1.03f, tower ? 1.67f : 1.08f);
                GeneratorPad = tower ? Project(Position + Facing * PadCenter, Facing,
                    PadSize.x * .5f, -PadSize.z * .5f, PadSize.z * .5f) : default;
                Clearance = Project(Position, Facing, tower ? 3.35f : 2.6f,
                    tower ? -3.8f : -2.6f, tower ? 4.35f : 3.4f);
            }

            private static Rect Project(Vector3 foot, Quaternion rotation, float halfWidth, float back, float front)
            {
                // All surveyed plots are cardinal.
                Vector3 a = foot + rotation * new Vector3(-halfWidth, 0, back);
                Vector3 b = foot + rotation * new Vector3(halfWidth, 0, front);
                return Rect.MinMaxRect(Mathf.Min(a.x,b.x), Mathf.Min(a.z,b.z), Mathf.Max(a.x,b.x), Mathf.Max(a.z,b.z));
            }
        }

        private static readonly Site[] TowerPlots =
        {
            new(0, -78, 5.14f, 119, 0, true),       // port street
            new(1, -129, 8.58f, -90, 0, true),      // western factories
            new(2, 52, 3.56f, 67, 0, true),         // park approach
            new(3, 156, 8.43f, -67, 180, true),     // eastern blocks
            new(4, -146, 26.76f, -281, -90, true),  // western switchback
            new(5, 26, 31.44f, -320, 0, true)       // ridge crossing
        };
        private static readonly Site[] PostPlots =
        {
            new(0, -104, 6.51f, 68, 0, false),
            new(1, -104, 7.11f, -15, 180, false),
            new(2, -52, 5.70f, -93, 180, false),
            new(3, 156, 7.68f, 42, 0, false),
            new(4, 6, 31.43f, -297, 180, false),
            new(5, -148, 17.63f, -231.5f, -90, false)
        };
        internal static int TowerSlots => TowerPlots.Length;
        internal static int PostSlots => PostPlots.Length;
        internal readonly Site[] Towers, Posts;
        internal readonly List<Rect> ClearGround = new();
        private static readonly ConditionalWeakTable<CityLayout, CityWatchPlan> Plans = new();
        internal static CityWatchPlan ForLayout(CityLayout layout) => Plans.GetValue(layout, l => new CityWatchPlan(l));
        internal static bool Applies(CityLayout layout) => layout != null && layout.SpatialPlan.IsCompactCoastal &&
            layout.Seed == GameSessionState.DefaultCitySeed && layout.BlueprintId == CityBlueprintCatalog.DefaultBlueprintId;

        private CityWatchPlan(CityLayout layout)
        {
            var east = CityEastExitPlanner.Create(layout);
            if (east.IsEnabled) ClearGround.AddRange(new CityEastWatchPlan(east).ClearGround);
            if (!Applies(layout))
            {
                Towers = Posts = Array.Empty<Site>();
                return;
            }
            var taken = Reservations(layout);
            Towers = Array.FindAll(TowerPlots, Accept);
            Posts = Array.FindAll(PostPlots, Accept);

            bool Accept(Site site)
            {
                if (!Vacant(site.Clearance, taken)) return false;
                taken.Add(site.Clearance);
                ClearGround.Add(Expand(site.Clearance, .95f));
                return true;
            }
        }

        internal static bool Vacant(Rect area, List<Rect> taken)
        {
            foreach (Rect other in taken)
                if (area.Overlaps(other)) return false;
            return true;
        }

        private static Rect Expand(Rect r, float margin) =>
            Rect.MinMaxRect(r.xMin - margin, r.yMin - margin, r.xMax + margin, r.yMax + margin);

        internal static List<Rect> Reservations(CityLayout layout)
        {
            var network = CityCoastalInfrastructurePlan.ForLayout(layout);
            var taken = new List<Rect>(network.SolidFootprints);
            // Includes bus platforms and queues, hillside properties, stairs, bridges,
            // footpaths, entrances, furniture and service yards before any planting.
            CityRidgeVegetationPlan.ReserveGround(layout, taken);
            foreach (var plant in CityRidgeVegetationPlan.ForLayout(layout).Plants) taken.Add(plant.Bounds);
            foreach (var patch in CityStreetSupportPlan.ForLayout(layout).Patches) taken.Add(patch.Bounds);
            foreach (var bend in CityHillsideStreetPlan.ForLayout(layout).SidewalkExtensions)
                foreach (var piece in bend.Pieces) taken.Add(CityRoadPolygon.Bounds(piece.Points));
            foreach (var path in layout.CourtyardPaths)
                foreach (var strip in path.Ribbon(1.5f)) taken.Add(CityRoadPolygon.Bounds(strip));
            foreach (var lot in layout.BuildingLots)
            {
                if (lot.HasBuilding)
                {
                    Bounds b = lot.WorldBounds;
                    taken.Add(Rect.MinMaxRect(b.min.x, b.min.z, b.max.x, b.max.z));
                }
                else if (!lot.IsOpenGround) taken.Add(layout.GetCellWorldBounds(lot.Cell));
            }
            var doors = CityBuildingEntrancePlan.ForLayout(layout);
            foreach (var entry in doors.Entrances) taken.AddRange(entry.Footprints);
            foreach (var entry in doors.Workplaces) taken.AddRange(entry.Footprints);
            foreach (var court in CityResidentialCourtyardPlan.ForLayout(layout).Courts) taken.Add(court.CommonBounds);
            foreach (var site in DistrictParkingPlan.ForLayout(layout)) taken.AddRange(site.Surfaces);
            if (RidgeParkingPlan.ForLayout(layout) is { } parking) taken.Add(parking.Entrance);
            if (RidgeMotelPlan.ForLayout(layout) is { } motel)
            {
                taken.Add(motel.Shell);
                taken.Add(motel.Office);
                taken.Add(motel.Gallery);
                taken.Add(motel.Stair);
            }
            foreach (var kiosk in CityKioskSites.ForLayout(layout).Sites)
            {
                taken.Add(kiosk.ReservedBounds);
                if (kiosk.DistrictCourt is { } court)
                    foreach (var floor in court.Floors) taken.Add(CityRoadPolygon.Bounds(floor));
            }
            taken.Add(layout.Park.WalkableBounds);
            taken.Add(CityFairGroundSitePlan.ForLayout(layout).Bounds);
            taken.Add(CityTerraceDistrictPlan.ForLayout(layout).ReservedBounds);
            taken.Add(CityLaundryPlan.ForLayout(layout).ReservationBounds);
            taken.Add(CityDogParkPlan.ForLayout(layout).ReservationBounds);
            if (TheaterPlan.ForLayout(layout) is { } theater) taken.Add(theater.Reservation);
            var scenery = CityWorldPlans.GetOrCreate(layout).GetDecoration(CityLayoutCache.GetOrCreateNightPlan(layout));
            foreach (var item in scenery.Descriptors)
                taken.Add(new Rect(item.Position.x - 1, item.Position.z - 1, 2, 2));
            // Project the whole span including its wind envelope. No overhead crossings.
            foreach (var wire in network.CableSpans)
            {
                Vector3 a = Vector3.Min(wire.Start, wire.End), b = Vector3.Max(wire.Start, wire.End);
                taken.Add(Expand(Rect.MinMaxRect(a.x,a.z,b.x,b.z), wire.WindSwing + .1f));
            }
            return taken;
        }

        internal bool Occupied(Vector2 point, float radius)
        {
            var area = new Rect(point - Vector2.one * radius, Vector2.one * (2 * radius));
            foreach (Site site in Towers)
                if (site.Bounds.Overlaps(area) || site.GeneratorPad.Overlaps(area)) return true;
            foreach (Site site in Posts)
                if (site.Bounds.Overlaps(area)) return true;
            return false;
        }
    }
}
