using System;
using System.Collections.Generic;
using UnityEngine;

namespace BarPromenade
{
    /// <summary>Fixed fittings on the surveyed decks, walls and paving. City and
    /// the view from Home use the same address, meshes and attachment points.</summary>
    internal static class RidgeAddressDetails
    {
        internal const string ResourcePath = "City/Hillside/RidgeAddresses";
        internal const string SiteRoot = "Ridge address details";
        private static readonly Dictionary<string, List<MeshFilter>> Pieces = new(StringComparer.Ordinal);
        private static GameObject template;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Clear()
        {
            template = null;
            Pieces.Clear();
        }

        private static void Load()
        {
            Clear();
            template = Resources.Load<GameObject>(ResourcePath);
            if (!template) throw new InvalidOperationException("Missing Ridge address fittings");
            foreach (var item in template.GetComponentsInChildren<MeshFilter>(true))
            {
                int split = item.name.IndexOf("__", StringComparison.Ordinal);
                if (split <= 0) throw new InvalidOperationException("Missing Ridge finish on " + item.name);
                string key = item.name.Substring(0, split);
                if (!Pieces.TryGetValue(key, out var list)) Pieces.Add(key, list = new List<MeshFilter>(3));
                list.Add(item);
            }
        }

        // Keep the FBX unit conversion and axis transform. Only the chosen
        // meshes are placed, without cloning unused sibling fittings or physics.
        private static void Place(Transform parent, string key, Vector3 position, Quaternion rotation)
        {
            if (!template) Load();
            foreach (var item in Pieces[key])
            {
                var part = new GameObject(item.name);
                var node = part.transform;
                node.SetParent(parent, false);
                node.SetPositionAndRotation(position + rotation * item.transform.position, rotation * item.transform.rotation);
                node.localScale = item.transform.lossyScale;
                part.AddComponent<MeshFilter>().sharedMesh = item.sharedMesh;
                CityHillsideSiteDetails.Bind(part.AddComponent<MeshRenderer>());
            }
        }

        internal static Transform FootWalk(Transform parent, RidgeFootPlan walk, bool physical)
        {
            var root = new GameObject(walk.Name).transform;
            root.SetParent(parent, false);
            FootstepGround.Stamp(root.gameObject, FootstepGroundKind.Stone);
            Place(root, walk.Name, walk.Entrance, Quaternion.identity);
            if (physical)
                foreach (var filter in root.GetComponentsInChildren<MeshFilter>())
                    filter.gameObject.AddComponent<MeshCollider>().sharedMesh = filter.sharedMesh;
            Place(root, walk.Name + "Repairs", walk.Entrance, Quaternion.identity);
            Place(root, walk.Name + "Guard", walk.Entrance, Quaternion.identity);
            if (!physical) return root;

            var sections = walk.Sections;
            for (int i = 1; i < sections.Length; i++)
            {
                Guard(sections[i - 1].Left, sections[i].Left);
                Guard(sections[i - 1].Right, sections[i].Right);
            }
            Vector3 edge = (sections[^2].Right + sections[^1].Right) * .5f;
            Vector3 outward = Vector3.Cross(Vector3.up, walk.End - sections[^2].Center).normalized;
            CityRainRunoffSite.AddOutlet(root, edge + outward * .31f - Vector3.up * .42f, Vector3.down, .078f);
            return root;

            void Guard(Vector3 start, Vector3 end)
            {
                Vector3 axis = end - start;
                CityTerracePilotWorld.Box(root, "Parapet", (start + end) * .5f + Vector3.up * .46f,
                    new Vector3(.13f, .98f, axis.magnitude), Quaternion.LookRotation(axis));
            }
        }

        internal static void MountainFoot(Transform parent, CityMountainBoundaryPlan mountain)
        {
            // Stay on the outside of both wing walls and leave the two towpaths continuous.
            for (int side = -1; side <= 1; side += 2)
            {
                if (mountain.HasTunnel)
                {
                    var tunnel = mountain.Tunnel;
                    var basePoint = tunnel.PortalGroundCenter;
                    float half = tunnel.OpeningWidth * .5f;
                    Rock(basePoint + new Vector3(side * (half + 3.8f), -.18f, .87f), side * 14f);
                    Vector3 grate = basePoint + new Vector3(side * (half - .92f), .004f, 1.65f);
                    Place(parent, "WingDrain", grate, Quaternion.identity);
                    CityRainRunoffSite.AddInlet(parent, grate, Vector3.forward, .63f, .13f);
                }
                if (mountain.HasRiverCave)
                {
                    var cave = mountain.RiverCave;
                    float x = side < 0 ? cave.ApproachBounds.xMin : cave.ApproachBounds.xMax;
                    float y = side < 0 ? cave.WestMouthBankY : cave.EastMouthBankY;
                    Rock(new Vector3(x + side * 2.17f, y - .23f, cave.ApproachBounds.yMin + .74f), -side * 22f);
                }
            }

            void Rock(Vector3 basePoint, float turn)
            {
                var foot = new GameObject("Portal scree").transform;
                foot.SetParent(parent, false);
                Place(foot, "ScreeWing", basePoint, Quaternion.Euler(0, turn, 0));
                foreach (var mesh in foot.GetComponentsInChildren<MeshFilter>())
                    mesh.gameObject.AddComponent<MeshCollider>().sharedMesh = mesh.sharedMesh;
            }
        }

        internal static void House(Transform parent, CityLayout layout, CityHillsideBuilding house, CityBuildingAssetRegistry building)
        {
            var lot = house.Lot;
            var address = new ResidentialAddress(lot, layout.Seed);
            var facing = lot.FacadeRotation;
            bool east = house.Bank == CityTerraceTransportBank.East;
            Vector3 size = CityBuildingAssetProvider.GetExpectedEnvelope(lot.District, lot.BuildingVariant);
            float front = size.z * .5f - 1.2f;
            float side = (address.Key & 1) == 0 ? 1f : -1f;
            // The through-house entry is on the left pier. Its opposite
            // plinth and the brick return inside the arch are uninterrupted.
            bool passage = lot.BuildingVariant == 3;
            float grille = (passage ? 1f : side) * (size.x * .28f + .31f);
            Place(parent, address.Family == 1 ? "PatchedVent" : "PlinthVent",
                building.transform.TransformPoint(new Vector3(grille, 0f, front + .035f)), facing);
            float service = passage ? 1.12f : -side * 1.42f;
            Place(parent, (address.Key & 4) == 0 ? "TwinFuses" : "ServiceBox",
                house.ThresholdWorld + facing * (Vector3.right * service), facing);
            if (house.HasGlazedBay && address.Family != 0)
                Place(parent, "Banding", house.ThresholdWorld, facing);

            // Sit behind the front cornice, clear of the rear stairhead,
            // the west clerestory and the side drains. The L-shaped shell
            // has its full width only on the positive-Z half of the roof.
            float top = CityBuildingAssetProvider.GetExpectedBodyTop(lot.District, lot.BuildingVariant) + .18f;
            var roof = new Vector3(east ? side * size.x * .23f : .54f, top, front - .68f);
            if (!east && roof.z < 2.83f) roof.x = -size.x * .5f + 1.05f;
            Place(parent, address.Family == 2 ? "VentStacks" : "LouvreHood", building.transform.TransformPoint(roof), facing);

            // The common residential kit already owns one stack of repaired
            // balconies. Work only on the other stack and keep the first
            // landing, flower boxes, laundry and smoker docks free.
            var lines = CityBalconyWashPlan.ForLayout(layout);
            int floors = building.BalconySlots.Count / 2;
            foreach (var deck in building.BalconySlots)
            {
                Bounds bounds = deck.LocalDeckBounds;
                if (deck.Floor < 2 || bounds.center.x * side <= 0 ||
                    (building.RailFlowerBoxMask & (1UL << deck.DoorSlotId)) != 0 ||
                    (building.GroundedWindowMask & (3UL << deck.DoorSlotId)) != 0) continue;
                uint household = address.Household(0, deck.Floor, side > 0 ? 1 : 0);
                Vector3 rail = building.transform.TransformPoint(new Vector3(bounds.center.x, bounds.max.y, bounds.max.z));
                if (!CityResidentialFrontages.ClearsLaundry(rail + Vector3.up, lines)) continue;
                if (!east)
                {
                    string screen = (household % 3) switch { 0 => "PineScreen", 1 => "RibbedScreen", _ => "EnamelScreen" };
                    Place(parent, screen, rail, facing);
                }
                else
                {
                    if (deck.Floor == floors)
                    {
                        float nose = side < 0 ? .55f : .25f;
                        Place(parent, "ReedBlind", rail + facing * new Vector3(-.41f, 2.55f, nose), facing);
                    }
                    if ((household & 2) != 0 || deck.Floor == 2)
                        Place(parent, "WindowBox", rail + facing * new Vector3(.39f, 0f, .115f), facing);
                }
            }
        }

        internal static void BridgeSide(Transform parent, bool summit, Vector3 start, Vector3 end,
            Quaternion grade, float width, int side)
        {
            var facing = side > 0 ? grade : grade * Quaternion.Euler(0f, 180f, 0f);
            for (int i = 0; i < 3; i++)
            {
                Vector3 edge = Vector3.Lerp(start, end, (i + .5f) / 3f) + Vector3.forward * (side * width * .5f);
                Place(parent, summit ? "CastSpout" : "BracedSpout", edge, facing);
                CityRainRunoffSite.AddLocalOutlet(parent, edge + facing * new Vector3(0, -.705f, .33f),
                    facing * new Vector3(0, -1f, .08f), .067f);
            }
        }

        internal static void Tree(Transform frame)
        {
            // Same scaling and position as the trunk, no unplanned footprint.
            Place(frame, "TreeRoots", frame.position, frame.rotation);
        }

        internal static void Sites(Transform parent, CityLayout layout, Rect? retained)
        {
            var root = new GameObject(SiteRoot).transform;
            root.SetParent(parent, false);
            bool Visible(Rect area) => !retained.HasValue || retained.Value.Overlaps(area);
            var straight = Quaternion.identity;
            if (RidgeGaragePlan.ForLayout(layout) is { } garage && Visible(garage.Bounds))
                Place(root, "GarageRepairs", garage.Origin, straight);
            if (RidgeMotelPlan.ForLayout(layout) is { } motel && Visible(motel.Court))
            {
                Place(root, "MotelTextiles", motel.Origin, straight);
                Place(root, "LeftLuggage", motel.Origin, straight);
            }
            if (RidgeCellarPlan.ForLayout(layout) is { } cellar && Visible(cellar.Bounds))
                Place(root, "CellarVents", cellar.Origin, straight);
            if (RidgeRavinePlan.ForLayout(layout) is { } house && Visible(house.Bounds))
                Place(root, "RavinePipe", house.Origin, straight);
            var loft = CityPigeonLoftPlan.ForLayout(layout);
            if (loft.IsEnabled && Visible(loft.Courtyard.Bounds))
            {
                Place(root, "LoftTools", loft.Origin, loft.Rotation);
                Place(root, "FeedingBoards", loft.Origin, loft.Rotation);
            }
            if (CityPawnshopPlan.TryCreate(layout, out var shop) && Visible(shop.Bounds))
                Place(root, "PawnshopVents", shop.Origin, shop.Rotation);
            var terrace = CityPawnshopBenchTerracePlan.ForLayout(layout);
            if (terrace.IsEnabled && Visible(terrace.Bounds))
                Place(root, "BenchNosing", terrace.Flight.Start, straight);
            if (RidgeParkingPlan.ForLayout(layout) is { } parking && Visible(parking.Bounds))
                Place(root, "ParkingWear", parking.Origin, straight);
            if (RidgeKioskSitePlan.TryCreate(layout, out var kiosk) && Visible(kiosk.ReservedBounds))
            {
                Place(root, "ApronMend", kiosk.Origin + Vector3.forward * 2.87f, straight);
                if (kiosk.Court != null)
                {
                    Place(root, "WornWalk", kiosk.Origin + new Vector3(2.49f, 0f, -2.52f), straight);
                    Place(root, "WornWalk", kiosk.Origin + new Vector3(-.12f, 0f, -6.57f), straight);
                }
            }
            if (layout.HasSummitHome && Visible(layout.SummitHome.ApproachBounds))
                HomeWalk(root, layout, kiosk);
            Ravine(root, layout, retained);
        }

        private static void HomeWalk(Transform root, CityLayout layout, RidgeKioskSitePlan kiosk)
        {
            var home = layout.SummitHome;
            var facing = home.Lot.FacadeRotation;
            Place(root, "PlinthVent", home.ThresholdWorld + facing * new Vector3(3.9f, 0f, .14f), facing);
            Place(root, "DoorGrate", home.ThresholdWorld + facing * (Vector3.forward * .581f), facing);
            Place(root, "WornWalk", home.ThresholdWorld + facing * (Vector3.forward * 1.394f), Quaternion.Euler(0, 86, 0));

            // The crossing from platform 03-04 to the house, kiosk and
            // parking apron follows the pavement grade on the house side.
            float homeX = home.StreetContactWorld.x;
            float start = kiosk != null ? kiosk.Origin.x : homeX;
            var parking = RidgeParkingPlan.ForLayout(layout);
            if (parking != null) start = Mathf.Min(start, parking.Origin.x);
            foreach (var stop in CityBusNetworkFurniture.Stops(CityDistrictBusPlanner.CreateRoadRouting(layout)))
                if (stop.RoadEdge.A == stop.RoadEdge.B && stop.TargetKind == CityBusStopTargetKind.PlayerHome)
                    start = Mathf.Min(start, stop.ShelterPosition.x);
            var street = CityStreetSupportPlan.ForLayout(layout);
            int count = Mathf.Clamp(Mathf.CeilToInt((homeX - start) / 3.22f), 1, 18);
            for (int i = 0; i < count; i++)
            {
                float x = Mathf.Lerp(start, homeX, (i + .5f) / count);
                float z = home.StreetContactWorld.z - .091f + .19f * Mathf.Sin(i * 2.05f);
                if (!Paving(x, z, out float y) || !Paving(x - .88f, z, out float left) ||
                    !Paving(x + .88f, z, out float right) ||
                    Mathf.Abs(y - (left + right) * .5f) > .005f) continue;
                Quaternion slope = Quaternion.FromToRotation(Vector3.right, new Vector3(1.76f, right - left, 0));
                Place(root, i % 4 == 1 ? "AsphaltFill" : "WornWalk", new Vector3(x, y, z), slope);
            }

            bool Paving(float x, float z, out float top)
            {
                Vector2 point = new(x, z);
                if (parking == null || !parking.SurfaceBounds.Contains(point))
                    return street.TrySampleTop(point, out top, out _);
                top = parking.SurfaceTop(z - parking.Origin.z);
                return true;
            }
        }

        private static void Ravine(Transform root, CityLayout layout, Rect? retained)
        {
            var grid = CityHillsideQuarterGroundGrid.ForLayout(layout);
            for (int i = 0; i < 8; i++)
            {
                float z = -337.4f + i * 3.18f;
                bool west = i % 3 != 1;
                var section = CityHillsideQuarterRavine.At(z);
                // Stay on the narrow benches of the actual bent rock mesh.
                float x = Mathf.Lerp(section.y, section.z, west ? .181f : .754f);
                var p = new Vector2(x, z);
                if (retained.HasValue && !retained.Value.Contains(p)) continue;
                if (!grid.TryHeight(p, out float y) ||
                    !grid.TryHeight(p - Vector2.up * .62f, out float back) ||
                    !grid.TryHeight(p + Vector2.up * .62f, out float fore)) continue;
                var slope = Quaternion.FromToRotation(Vector3.forward, new Vector3(0f, fore - back, 1.24f));
                Place(root, "RockShelf", new Vector3(x, y - .122f, z), slope * Quaternion.Euler(0, west ? 90 : -90, 0));
            }
        }

        internal static void Court(Transform root, Transform net, Vector3 board, RidgeBasketballPlan plan,
            Func<Vector3, Vector3> floor)
        {
            Place(root, "CourtScuffs", board, Quaternion.identity);
            Place(net, "CourtTwine", net.position, Quaternion.identity);
            // Paint short runs on the surveyed asphalt, not a second slab.
            // The original throw line and all physical contacts stay put.
            for (int side = -1; side <= 1; side += 2)
            {
                for (int i = 0; i < 5; i++) Mark(side * 1.096f, -.923f - i * .563f, 90f);
                Mark(side * .826f, -3.318f, 0f);
            }
            for (int i = -3; i <= 3; i++)
            {
                float a = i * .426f;
                Mark(1.075f * Mathf.Sin(a), -3.32f - 1.075f * Mathf.Cos(a), -a * Mathf.Rad2Deg);
            }

            void Mark(float dx, float dz, float yaw)
            {
                var p = new Vector3(plan.Wall.x + dx, 0f, plan.Wall.y + dz);
                var axis = Quaternion.Euler(0, yaw, 0) * Vector3.right * .24f;
                var along = floor(p + axis) - floor(p - axis);
                var facing = Vector3.Cross(along, Vector3.up);
                Place(root, "CourtChalk", floor(p), Quaternion.LookRotation(facing, Vector3.Cross(facing, along)));
            }
        }
    }
}
