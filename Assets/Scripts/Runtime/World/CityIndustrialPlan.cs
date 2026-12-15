using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace BarPromenade
{
    // Same survey from a street, a streamed bank and the Home balcony.
    internal sealed class CityIndustrialPlan
    {
        internal enum Quarter { Docks, OldWorks, Fabrication, Services, Dispatch }

        private static Quarter Region(Vector2Int cell) =>
            cell.y >= 9 && cell.x >= 2 ? Quarter.Docks :
            cell.y >= 8 ? Quarter.OldWorks : cell.y <= 1 ? Quarter.Dispatch :
            cell.x == 0 ? Quarter.Services : Quarter.Fabrication;

        internal static Color Tint(BuildingLot lot, Color paint)
        {
            Color wash = Region(lot.Cell) switch
            {
                Quarter.Docks => new Color(1.02f,1.09f,1.14f),
                Quarter.OldWorks => new Color(1.17f,1.015f,.91f),
                Quarter.Dispatch => new Color(.97f,1.01f,1.075f),
                Quarter.Services => new Color(1.11f,1.085f,.98f),
                _ => new Color(1,1.035f,1.01f)
            };
            return paint * wash;
        }

        internal sealed class Site
        {
            internal readonly BuildingLot Lot;
            internal readonly int Family, Opens;
            internal readonly Quarter Area;
            internal readonly Vector3 Bay;
            internal readonly string Worker;
            internal readonly uint Key;
            internal readonly bool RepairCases;
            internal Span Connection, Receiving;
            internal readonly CityIndustrialPurpose Purpose;

            internal Site(BuildingLot lot, uint key, int family, int opens, bool surveyed)
            {
                Lot = lot;
                Purpose = lot.IndustrialPurpose;
                Key = key;
                Family = family;
                Opens = opens;
                var cell = lot.Cell;
                Area = Region(cell);
                bool pilot = surveyed && cell.x is >= 1 and <= 3 && cell.y is >= 1 and <= 3;
                RepairCases = pilot ? cell.y == 1 : family == 2;
                // The selected metal hall already has its own machinist.
                if (pilot && Purpose != CityIndustrialPurpose.MetalWorkshop)
                    Worker = "works." + (RepairCases && Purpose == CityIndustrialPurpose.PackagingWorkshop
                        ? "Return" : Purpose.ToString());
                Vector3 envelope = CityBuildingAssetProvider.GetExpectedEnvelope(lot.District, lot.BuildingVariant);
                float z = envelope.z * .5f - .56f;
                Bay = Purpose switch
                {
                    CityIndustrialPurpose.DryWarehouse => new Vector3(-1.45f,.48f,z),
                    CityIndustrialPurpose.ColdStorage => new Vector3(-2.5f,.48f,z),
                    CityIndustrialPurpose.RepairWorkshop => new Vector3(3.87f,.32f,-1f),
                    CityIndustrialPurpose.MetalWorkshop => new Vector3(-4.8f,.48f,z),
                    CityIndustrialPurpose.PackagingWorkshop => new Vector3(-1.6f,.48f,z),
                    CityIndustrialPurpose.BoilerHouse => new Vector3(3.5f,.48f,z),
                    CityIndustrialPurpose.CompressorHouse => new Vector3(4.2f,.48f,z),
                    CityIndustrialPurpose.RepairGarage => new Vector3(-3.8f,.48f,z),
                    _ => throw new ArgumentOutOfRangeException(nameof(lot))
                };
            }

            internal bool Working(double minute) => minute >= Opens && minute < Opens + CityResidentWorkday.ShiftLength;
        }

        internal enum Cargo { None, Packing, Travelling, Receiving }

        internal sealed class Span
        {
            internal readonly Vector3 From, To;
            internal readonly bool Carrier;
            internal readonly int Opens, Closes;

            internal Span(Site a, Site b, Vector3 from, Vector3 to, bool carrier)
            {
                var pose = CityBuildingPrototypePlacement.ResolveExpectedCityPose(a.Lot);
                From = Quaternion.Inverse(pose.Rotation) * (from - pose.Position);
                To = Quaternion.Inverse(pose.Rotation) * (to - pose.Position);
                Carrier = carrier;
                Opens = Math.Max(a.Opens, b.Opens);
                Closes = Math.Min(a.Opens, b.Opens) + CityResidentWorkday.ShiftLength;
            }

            internal float Phase(double minute)
            {
                if (!Carrier || minute < Opens || minute >= Closes) return -1;
                double elapsed = minute - Opens;
                return Opens + (Math.Floor(elapsed / 6d) + 1d)*6d <= Closes ? (float)(elapsed%6d) : -1;
            }

            // One consignment, even if both yards are visible. The last
            // return of the day does not queue a load for a closed shift.
            internal Cargo Payload(double minute)
            {
                float t = Phase(minute);
                if (t < 0) return Cargo.None;
                if (t < .25f) return Cargo.Packing;
                if (t < 3) return Cargo.Travelling;
                if (t < 5) return Cargo.Receiving;
                return minute < Closes - 1 ? Cargo.Packing : Cargo.None;
            }

            // Two minutes per leg, with a dwell to lift and set down the reusable case.
            // Only complete circuits depart, including after a clock jump.
            internal float Journey(double minute)
            {
                float t = Phase(minute);
                return Mathf.SmoothStep(0,1,Mathf.InverseLerp(.5f,2.5f,t)) *
                       Mathf.SmoothStep(1,0,Mathf.InverseLerp(3.5f,5.5f,t));
            }
        }

        private static readonly ConditionalWeakTable<CityLayout, CityIndustrialPlan> Plans = new();
        internal static CityIndustrialPlan For(CityLayout layout) =>
            Plans.GetValue(layout, static city => new CityIndustrialPlan(city));

        internal readonly Dictionary<BuildingLot,Site> Sites = new();

        // Both attendance and machines must use the identical ordering, including the rear wing.
        internal static List<CityBuildingEntranceDescriptor> ShiftOrder(
            IReadOnlyList<CityBuildingEntranceDescriptor> workplaces, int seed)
        {
            var sorted = new List<CityBuildingEntranceDescriptor>(workplaces);
            sorted.Sort((a,b) =>
            {
                uint rankA = CityPedestrianStableHash.Combine(unchecked((uint)seed), CityPedestrianStableHash.String(a.WorkplaceId));
                uint rankB = CityPedestrianStableHash.Combine(unchecked((uint)seed), CityPedestrianStableHash.String(b.WorkplaceId));
                int order = rankA.CompareTo(rankB);
                return order != 0 ? order : string.CompareOrdinal(a.WorkplaceId,b.WorkplaceId);
            });
            return sorted;
        }

        internal static int Shift(int index) => (7 + index % 3) * 60;

        private CityIndustrialPlan(CityLayout layout)
        {
            var shifts = new Dictionary<BuildingLot,int>();
            if (layout.HasIndustrialShifts)
            {
                var sorted = ShiftOrder(CityBuildingEntrancePlan.ForLayout(layout).Workplaces, layout.Seed);
                for (int i = 0; i < sorted.Count; i++) shifts.Add(sorted[i].Lot,Shift(i));
            }

            var counts = new int[9];
            var grid = new Dictionary<Vector2Int,Site>();
            foreach (var lot in layout.BuildingMasses)
            {
                if (!lot.HasFunctionalIndustrialPurpose) continue;
                int type = (int)lot.IndustrialPurpose;
                uint key = CityLayoutGenerator.StableHash(layout.Seed,lot.Cell.x,lot.Cell.y,(uint)type,0x776F726Bu);
                int family = (counts[type]++ + (int)((uint)layout.Seed % 3) + type) % 3;
                var site = new Site(lot,key,family,shifts.TryGetValue(lot,out int start) ? start : 480,layout.HasIndustrialShifts);
                Sites.Add(lot,site);
                if (lot.HasRoadFrontage) grid.TryAdd(lot.Cell,site);
            }
            if (!layout.HasIndustrialShifts) return;
            // Surveyed non-street alleys. Never span a road, a staff frontage, or a generated alternative.
            Connect(3,4,3,3,true);
            Connect(3,2,4,2,false);
            Connect(3,6,2,6,false);
            Connect(0,7,0,8,false);
            Connect(3,8,4,8,false);

            void Connect(int x, int z, int x2, int z2, bool carrier)
            {
                var cell = new Vector2Int(x,z);
                var step = new Vector2Int(x2-x,z2-z);
                if (!grid.TryGetValue(cell,out Site a) || !grid.TryGetValue(cell+step,out Site b) ||
                    layout.HasRoad(RoadEdge.ForCellFrontage(cell,step)) ||
                    a.Lot.FrontageDirection == step || b.Lot.FrontageDirection == -step ||
                    a.Purpose != (carrier ? CityIndustrialPurpose.PackagingWorkshop : CityIndustrialPurpose.BoilerHouse) ||
                    (carrier && b.Purpose != CityIndustrialPurpose.DryWarehouse)) return;
                var axis = new Vector3(step.x,0,step.y);
                var side = Vector3.Cross(Vector3.up,axis);
                var pa = CityBuildingPrototypePlacement.ResolveExpectedCityPose(a.Lot).Position;
                var pb = CityBuildingPrototypePlacement.ResolveExpectedCityPose(b.Lot).Position;
                float along = (Vector3.Dot(pa,side)+Vector3.Dot(pb,side))*.5f;
                if (carrier) along = Vector3.Dot(pa,side);
                float y = Mathf.Max(pa.y,pb.y) + (carrier ? 3.89f : 3.66f);
                Vector3 End(Vector3 origin, BuildingLot lot, Vector3 direction)
                {
                    float length = step.x == 0 ? lot.Size.y : lot.Size.x;
                    return origin + direction*(length*.5f-.036f) + side*(along-Vector3.Dot(origin,side))
                           + Vector3.up*(y-origin.y);
                }
                var from = End(pa,a.Lot,axis);
                var to = End(pb,b.Lot,-axis);
                if (Vector3.Dot(to-from,axis) is > 2.8f and < 19f)
                    a.Connection = b.Receiving = new Span(a,b,from,to,carrier);
            }
        }
    }
}
