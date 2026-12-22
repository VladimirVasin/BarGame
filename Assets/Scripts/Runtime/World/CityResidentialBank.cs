using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace BarPromenade
{
    // Survey bands of the compact eastern bank. Do not reinterpret legacy
    // districts, upper streets or the park as ordinary lower housing.
    internal static class CityResidentialBank
    {
        internal enum Zone { North, Terraces, Market, Foot }
        internal const string RootName = "East bank fittings";
        private static readonly Dictionary<string, MeshFilter> Parts = new(StringComparer.Ordinal);
        private static Material finish;

        internal static bool Applies(CityLayout layout, BuildingLot lot) =>
            layout != null && layout.SpatialPlan.IsCompactCoastal && ResidentialAddress.Applies(lot) &&
            lot.Cell.x >= 7 && lot.Cell.x <= 12 && lot.Cell.y >= 0 && lot.Cell.y < 12;

        internal static Zone Area(Vector2Int cell) => (Zone)(3 - cell.y / 3);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset() { Parts.Clear(); finish = null; }

        internal static MeshFilter Source(string name)
        {
            if (!finish)
            {
                Parts.Clear();
                var pack = Resources.Load<GameObject>("Housing/ResidentialBank");
                foreach (var f in pack.GetComponentsInChildren<MeshFilter>(true)) Parts.Add(f.name, f);
                finish = Resources.Load<Material>("Housing/Frontage");
            }
            return Parts[name];
        }

        // Shared shell and landmark meshes stay on the GPU just once. Small,
        // address-specific parts are batched with the existing window furniture.
        internal static Transform Place(Transform parent, string module, Vector3 position,
            Quaternion rotation, Vector3? scale = null)
        {
            MeshFilter source = Source(module);
            var node = new GameObject(module).transform;
            node.SetParent(parent, false);
            node.localPosition = position;
            node.localRotation = rotation;
            var model = new GameObject("Joinery").transform;
            model.SetParent(node, false);
            model.localScale = Vector3.Scale(source.transform.lossyScale, scale ?? Vector3.one);
            model.localRotation = source.transform.rotation;
            model.gameObject.AddComponent<MeshFilter>().sharedMesh = source.sharedMesh;
            var renderer = model.gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = finish;
            if (module.StartsWith("Hood", System.StringComparison.Ordinal) || module is "Drain" or "Patch")
                CityStreetDetail.BindShadow(renderer);
            if (module == "Lilac")
                CitySurfaceLibrary.ApplyWind(renderer, CityWindGeometry.Shrub, CityWindField.MaximumShrubTravel);
            // Whitelist the passive court and venue fittings. This same pack also
            // supplies moving errands, facade pieces and independently shaded drains.
            if (module is "Edging" or "Buggy" or "Tread" or "Leads" or "WashPipe" or "Caddy" or
                "StallTies" or "Chalk" or "Toy" or "Clips" or "Mend" or "PipeShoe")
                CityCourtyardLod.Register(parent, node, new Vector2Int(
                    Mathf.FloorToInt(position.x / 20f), Mathf.FloorToInt(position.z / 20f)));
            return node;
        }

        internal static void House(CityBuildingAssetRegistry model, CityLayout layout, BuildingLot lot,
            ResidentialAddress address, CityBuildingPrototypePose pose)
        {
            if (!Applies(layout, lot)) return;
            var shell = Place(model.transform, "House" + lot.BuildingVariant + address.Family,
                Vector3.zero, Quaternion.identity);
            shell.name = RootName;
            var entry = model.LocalEntranceThreshold;
            var threshold = pose.TransformPoint(entry);
            bool canopy = lot.BuildingVariant == 3; // beneath the first deck
            foreach (var prop in CityResidentialCourtyardPlan.ForLayout(layout).Props)
                if (prop.Kind == CityResidentialCourtyardPropKind.EntranceCanopy &&
                    (threshold - prop.Position).sqrMagnitude < .64f) { canopy = true; break; }
            if (!canopy)
                Place(shell, "Hood" + (int)Area(lot.Cell), entry + Vector3.up * 2.88f, Quaternion.identity);
            // The enamel backing is part of the house. TMP reads from its
            // local -Z, towards the street on the positive Z side of the wall.
            int number = (lot.Cell.y * 6 + lot.Cell.x - 7) * 2 + (lot.BuildingVariant == 4 ? 2 : 1);
            var host = new GameObject("House number");
            host.transform.SetParent(shell,false);
            bool passage = lot.BuildingVariant == 3;
            host.transform.localPosition = entry + new Vector3(passage ? 1.345f : 1.535f,1.985f,.073f);
            host.transform.localRotation = Quaternion.LookRotation(Vector3.back);
            var label = host.AddComponent<TextMeshPro>();
            label.font = CemeteryPlaqueFont.Get();
            label.text = number.ToString(System.Globalization.CultureInfo.InvariantCulture);
            label.fontSize = passage ? 1.66f : 2.18f;
            label.alignment = TextAlignmentOptions.Center;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.rectTransform.sizeDelta = new Vector2(passage ? .296f : .391f,.268f);
            label.color = new Color(.77f,.78f,.68f);
            host.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        internal static void Rooms(ResidentialFrontage kit, CityBuildingAssetRegistry model, ResidentialAddress address,
            CityBuildingWindowSlot furnished)
        {
            int count = 0;
            foreach (var pane in model.WindowSlots)
            {
                if (pane.Side != "Rear" || pane == furnished || pane.Floor < 1 ||
                    (model.GroundedWindowMask & (1UL << pane.Uv2SlotId)) != 0) continue;
                uint key = address.Household(pane);
                if (key % 3 == 0) continue;
                // Inside the existing 12 mm recess. The window keeps its own
                // light mask, frame, outdoor reflectance and dark intervals.
                string part = key % 7 == 1 ? "Screen" : key % 2 == 0 ? "Blind" : "Drape";
                kit.Add(part, pane.LocalCenter + Vector3.back * .024f, Vector3.back,
                    new Vector3(.87f,.91f,.06f));
                if (++count == 3) break;
            }
            foreach (var deck in model.BalconySlots)
            {
                if (deck.Floor < 3 || (model.GroundedWindowMask & (3UL << deck.DoorSlotId)) != 0) continue;
                uint choice = address.Household(0,deck.Floor,deck.DoorSlotId);
                if (choice % 3 == 0) continue;
                var b = deck.LocalDeckBounds;
                kit.Add(choice % 2 == 0 ? "Airer" : "Cupboard",
                    new Vector3(b.center.x + .71f, b.max.y, b.center.z-.11f), deck.LocalOutward, Vector3.one);
                break;
            }
        }

        // Use the final height field, including baked slopes. Kerb repairs and
        // drain covers follow the path plane. Planting stays on eligible soil.
        internal static void Ground(Transform parent, CityLayout layout, CityGrassSurface surface, List<Vector2[]> solids)
        {
            var root = new GameObject("Residential court edges").transform;
            root.SetParent(parent,false);
            int buggies = 0;
            foreach (var court in layout.CourtyardBlocks)
            {
                if (!Applies(layout,court.Primary)) continue;
                Vector3 along = Vector3.Cross(Vector3.up,court.Primary.FacadeForward);
                Vector3 normal = court.Primary.FacadeForward;
                var zone = Area(court.Cell);
                var route = court.Route.Vertices;
                if (route.Count >= 2 && (zone == Zone.Terraces || zone == Zone.Foot))
                    Inset(route[0],route[1],zone == Zone.Terraces ? "Drain" : "Patch");
                for (int j = 0; j < 12; ++j)
                {
                    Vector3 probe = court.CourtCenter + along * ((j%2==0?1:-1)*(1.77f + j/4*1.32f))
                        + normal * ((j%4<2 ? 1 : -1)*1.42f);
                    Vector2 xz = new(probe.x,probe.z);
                    if (!surface.TrySample(xz,out var foot,out var up,out _) || up.y < .998f) continue;
                    var rotation = Quaternion.FromToRotation(Vector3.up,up) * court.Primary.FacadeRotation;
                    if (!Soil(-.64f,0) || !Soil(.64f,0) || !Soil(0,.38f)) continue;
                    if (buggies < 2 && zone == Zone.Market && Soil(0,-.49f) && Soil(0,.49f) &&
                        Soil(.28f,.46f) && Soil(-.28f,.46f) && Soil(.28f,-.46f) && Soil(-.28f,-.46f))
                    {
                        var buggy = Place(root,"Buggy",foot+Vector3.up*.008f,rotation);
                        var collider = buggy.gameObject.AddComponent<BoxCollider>();
                        collider.size = new Vector3(.47f,.77f,.82f);
                        collider.center = new Vector3(0,.387f,.045f);
                        var outline = new Vector2[4];
                        for (int i=0;i<4;i++)
                        {
                            var corner=buggy.TransformPoint((i<2?-1:1)*.235f,0,i==0||i==3?-.365f:.455f);
                            outline[i]=new Vector2(corner.x,corner.z);
                        }
                        solids.Add(CityRoadPolygon.CounterClockwise(outline));
                        buggies++;
                    }
                    else
                    {
                        Place(root,"Edging",foot,rotation);
                        Place(root,"Lilac",foot+rotation*new Vector3(-.24f,0,.28f),rotation);
                    }
                    break;

                    bool Soil(float x,float z)
                    {
                        var p = foot + rotation * new Vector3(x,0,z);
                        return surface.TrySampleFootprint(new Vector2(p.x,p.z),out var sample) &&
                            Mathf.Abs(sample.y-p.y)<.025f;
                    }
                }
            }
            foreach (var link in layout.CourtyardConnections)
            {
                if (!Applies(layout,link.First.Primary) || !Applies(layout,link.Second.Primary)) continue;
                var route = link.Path.Vertices;
                for (int i=1; i<route.Count; ++i)
                    if ((route[i]-route[i-1]).sqrMagnitude>9)
                        Inset(route[i-1],route[i], i%2==0 ? "Patch" : "Drain");
            }

            void Inset(Vector2 a, Vector2 b, string module)
            {
                Vector2 mid = (a+b)*.5f;
                var pos = new Vector3(mid.x,0,mid.y);
                if (!surface.TryLeafFloor(pos,out float y,out var up,out _) || up.y < .98f) return;
                pos.y=y+.003f;
                Quaternion rotation = Quaternion.FromToRotation(Vector3.up,up) *
                    Quaternion.LookRotation(new Vector3(b.x-a.x,0,b.y-a.y));
                for(int i=0;i<4;i++)
                {
                    var corner = pos + rotation * new Vector3(i<2?-.38f:.38f,0,i%2==0?-.21f:.21f);
                    if (!surface.TryLeafFloor(corner,out float top,out _,out _) ||
                        Mathf.Abs(top+.003f-corner.y)>.004f) return;
                }
                var fitted = Place(root,module,pos,rotation);
                if (module=="Drain") CityRainRunoffSite.AddInlet(fitted,pos,fitted.forward,.31f,.167f);
            }
        }

        internal static void Venues(Transform parent, CityLayout layout,
            CityFairPlan fair, CityArchShelterPlan arch, CityLaundryPlan laundry, CityDogParkPlan dogs,
            CityResidentialCourtyardPlan courts, CityTerraceDistrictPlan terraces)
        {
            if (!layout.SpatialPlan.IsCompactCoastal) return;
            var root = new GameObject("East bank venues").transform;
            root.SetParent(parent, false);
            if (dogs.IsEnabled)
                Place(root, "Leads", dogs.World(new Vector3(1.56f,1.205f,4.94f)), dogs.Rotation);
            if (laundry.IsEnabled)
                Place(root, "WashPipe", laundry.World(new Vector3(2.87f,1.61f,.12f)), laundry.Rotation);
            if (fair.IsEnabled)
                foreach (var stall in fair.Stalls) Place(root,"StallTies",stall.Position,stall.Rotation);
            foreach (var kiosk in CityKioskSites.ForLayout(layout).Sites)
                if (kiosk.DistrictCourt is { Residential: true } court)
                    Place(root,"Caddy",court.Point(-5.38f,-.926f) + Vector3.up * .75f,kiosk.Rotation);
            foreach (var poi in layout.DistrictPointsOfInterest)
            {
                if (!CityDistrictPointOfInterestWorldBuilder.TryDescribeBenchSeat(poi,out var seat)) continue;
                var facing = Quaternion.LookRotation(seat.FaceDirection);
                bool drying = poi.Kind == CityDistrictPointOfInterestKind.ResidentialDryingYard;
                var offset = new Vector3(seat.SeatWidth*.5f - .23f, drying ? 0f : -.029f, 0f);
                Place(root, drying ? "Clips" : "Mend", seat.SeatTopCenter + facing * offset, facing);
            }
            foreach (var lot in DistrictParkingPlan.ForLayout(layout))
                if (lot.District == CityDistrictKind.Residential)
                    for (int i = 0; i < 4; i+=2)
                    {
                        float z = DistrictParkingPlan.BayZ(i);
                        var forward = lot.Point(-.21f,z) - lot.Point(-1.21f,z);
                        foreach (float side in new[] { -.73f, .73f })
                            Place(root,"Tread",lot.Point(-.71f,z+side),Quaternion.LookRotation(forward));
                    }
            if (arch.IsEnabled)
            {
                var p = arch.Placement;
                var shoe = Place(root,"PipeShoe",new Vector3(p.CommonFacadeFootprint.xMax-.47f, p.EastSurfaceY+1.16f,
                    p.CommonFacadeFootprint.yMax),Quaternion.identity);
                CityRainRunoffSite.AddLocalOutlet(shoe,new Vector3(0,-1.04f,.292f),new Vector3(0,-1,1),.046f);
            }
            if (terraces.IsEnabled)
            {
                var landing = terraces.EastLandingBounds;
                var inlet = Place(root,"Drain",new Vector3(landing.center.x,terraces.LowerPassEndWorld.y+.004f,landing.center.y),
                    Quaternion.Euler(0,90,0));
                CityRainRunoffSite.AddInlet(inlet,inlet.position,inlet.forward,.308f,.166f);
            }
            if (HomeYardSitePlanner.TryCreate(layout,out var yard))
                Place(root,"Drain",yard.RingCenter + Vector3.right * (yard.RingRadius * .48f) + Vector3.up*.006f,
                    Quaternion.LookRotation(yard.NeighbourFacadeNormal));
            Play(courts.Playground);
            Play(courts.SlidePlayground);
            Play(courts.BridgePlayground);
            Play(courts.SeesawPlayground);

            void Play(CityCourtyardPlaygroundSite site)
            {
                if (site == null) return;
                Place(root,"Chalk",site.Position + site.Rotation*new Vector3(-.65f,.009f,-.42f),site.Rotation);
                Place(root,"Toy",site.Position + site.Rotation*new Vector3(-1.04f,.01f,.26f),site.Rotation);
            }
        }
    }
}
