using System.Runtime.CompilerServices;
using System.IO;
using System.Linq;
using UnityEngine;

namespace BarPromenade
{
    public sealed partial class CityLaundryPlan
    {
        internal const string ArchiveFile = "laundry.bin";

        private static CityLaundryPlan ReadPlacement()
        {
            using var r = CitySectorArchive.Open(ArchiveFile);
            return r.ReadBoolean() ? new CityLaundryPlan(r.ReadValue<Vector2Int>(), r.ReadValue<Vector3>(),
                r.ReadValue<Quaternion>(), r.ReadValue<Vector3>()) : Absent;
        }

#if UNITY_EDITOR
        internal void WritePlacement(BinaryWriter w)
        {
            w.Write(IsEnabled);
            if (!IsEnabled) return;
            w.WriteValue(Cell); w.WriteValue(Position); w.WriteValue(Rotation);
            w.WriteValue(AccessPath[AccessPath.Count - 1]);
        }
#endif
    }

    public sealed partial class CityDogParkPlan
    {
        internal const string ArchiveFile = "dog-park.bin";

        private static CityDogParkPlan ReadPlacement()
        {
            using var r = CitySectorArchive.Open(ArchiveFile);
            return r.ReadBoolean() ? new CityDogParkPlan(r.ReadValue<Vector2Int>(), r.ReadValue<Vector3>(),
                r.ReadValue<Quaternion>(), r.ReadValue<Vector3>()) : Absent;
        }

#if UNITY_EDITOR
        internal void WritePlacement(BinaryWriter w)
        {
            w.Write(IsEnabled);
            if (!IsEnabled) return;
            w.WriteValue(Cell); w.WriteValue(Position); w.WriteValue(Rotation);
            w.WriteValue(AccessPath[AccessPath.Count - 1]);
        }
#endif
    }

    public sealed partial class CityCoastalInfrastructurePlan
    {
        internal const string ArchiveFile = "infrastructure.bin";

        private static CityCoastalInfrastructurePlan ReadBaked()
        {
            using var r = CitySectorArchive.Open(ArchiveFile);
            var facilities = new CityCoastalFacility[r.ReadInt32()];
            for (int i = 0; i < facilities.Length; i++)
                facilities[i] = new CityCoastalFacility(r.ReadString(), r.ReadString(), r.ReadValue<Vector3>(),
                    r.ReadValue<Vector3>(), r.ReadValue<Quaternion>());
            var poles = r.ReadArray<Vector3>();
            var spans = r.ReadArray<CityCoastalCableSpan>();
            var solids = r.ReadArray<Rect>();
            var inlets = r.ReadArray<Vector3>();
            var forwards = r.ReadArray<Vector3>();
            var services = new CityElectricalServiceConnection[r.ReadInt32()];
            for (int i = 0; i < services.Length; i++)
                services[i] = new CityElectricalServiceConnection(r.ReadString(), r.ReadValue<Vector3>(), r.ReadValue<Vector3>(),
                    r.ReadValue<Quaternion>(), ReadSupplier(), r.ReadBoolean(), r.ReadValue<Quaternion>());
            return new CityCoastalInfrastructurePlan(facilities, poles, spans, solids, inlets, forwards, services);

            string ReadSupplier()
            {
                string id = r.ReadString();
                return id.Length == 0 ? null : id;
            }
        }

#if UNITY_EDITOR
        internal void WriteBaked(BinaryWriter w)
        {
            w.Write(Facilities.Count);
            foreach (var f in Facilities)
            {
                w.Write(f.StableId); w.Write(f.Assembly); w.WriteValue(f.Position);
                w.WriteValue(f.Size); w.WriteValue(f.Rotation);
            }
            w.WriteArray(Poles.ToArray()); w.WriteArray(CableSpans.ToArray()); w.WriteArray(SolidFootprints.ToArray());
            w.WriteArray(FacadeInlets.ToArray()); w.WriteArray(PoleForwards.ToArray());
            w.Write(ServiceConnections.Count);
            foreach (var s in ServiceConnections)
            {
                w.Write(s.StableId); w.WriteValue(s.Start); w.WriteValue(s.End); w.WriteValue(s.Rotation);
                w.Write(s.SuppliedById ?? string.Empty); w.Write(s.IsExisting); w.WriteValue(s.SourceRotation);
            }
        }
#endif
    }

    internal static class CitySharedDressing
    {
        internal const string YardsFile = "fringe.bin";
        internal const string LitterFile = "litter.bin";

        internal static CityLitterPlan ReadLitter()
        {
            var items = CityLitterCatalog.Load().Items.ToDictionary(item => item.Name);
            using var r = CitySectorArchive.Open(LitterFile);
            var parts = new CityLitterPart[r.ReadInt32()];
            for (int i = 0; i < parts.Length; i++)
                parts[i] = new CityLitterPart(r.ReadString(), items[r.ReadString()], r.ReadValue<CityLitterZone>(),
                    r.ReadValue<CityDistrictKind>(), r.ReadValue<Vector2Int>(), r.ReadInt32(), r.ReadValue<Vector3>(),
                    r.ReadValue<Quaternion>(), r.ReadSingle(), r.ReadValue<Rect>());
            return new CityLitterPlan(parts);
        }

        private static readonly ConditionalWeakTable<CityLayout, CityFringeYardPlan> Yards = new();

        internal static CityFringeYardPlan YardsFor(CityLayout layout, CityMountainBoundaryPlan mountains) =>
            CitySectorArchive.CanRead(layout) ? Yards.GetValue(layout, ReadYards) : CityFringeYardPlanner.Create(layout, mountains);

        internal static bool IsBakedYard(CityLayout layout, CityFringeYardPlan plan) =>
            Yards.TryGetValue(layout, out var archived) && ReferenceEquals(archived, plan);

        private static CityFringeYardPlan ReadYards(CityLayout layout)
        {
            using var r = CitySectorArchive.Open(YardsFile);
            var yards = new CityFringeYardDescriptor[r.ReadInt32()];
            var accesses = layout.OpenAreaAccesses.ToDictionary(a => a.Id);
            for (int i = 0; i < yards.Length; i++)
            {
                string id = r.ReadString(), area = r.ReadString();
                var kind = r.ReadValue<CityFringeYardKind>();
                Rect bounds = r.ReadValue<Rect>(), traversal = r.ReadValue<Rect>();
                var access = accesses[r.ReadString()];
                var parts = new CityFringeYardPartDescriptor[r.ReadInt32()];
                for (int j = 0; j < parts.Length; j++)
                    parts[j] = new CityFringeYardPartDescriptor(r.ReadString(), area, r.ReadValue<CityFringeYardPartKind>(),
                        r.ReadValue<CityFringeYardStyle>(), r.ReadValue<Vector3>(), r.ReadValue<Quaternion>(),
                        r.ReadValue<Vector3>(), r.ReadBoolean(), r.ReadString());
                yards[i] = new CityFringeYardDescriptor(id, area, kind, bounds, access, traversal, parts);
            }
            bool hasTunnel = r.ReadBoolean();
            var tunnel = hasTunnel ? new CityTunnelForecourtDescriptor(r.ReadString(), r.ReadString(), r.ReadString(),
                r.ReadString(), r.ReadValue<Vector3>(), r.ReadValue<Vector3>(), r.ReadValue<Vector3>(), r.ReadValue<Rect>(),
                r.ReadValue<Rect>(), r.ReadSingle(), r.ReadSingle(), r.ReadBoolean()) : default;
            var lamps = new CityFringeYardPracticalDescriptor[r.ReadInt32()];
            for (int i = 0; i < lamps.Length; i++)
                lamps[i] = new CityFringeYardPracticalDescriptor(r.ReadString(), r.ReadString(), r.ReadValue<CityFringeYardKind>(),
                    r.ReadValue<CityFringeYardPracticalKind>(), r.ReadValue<Vector3>(), r.ReadValue<Vector3>(),
                    r.ReadValue<Vector3>(), r.ReadValue<Color>());
            return new CityFringeYardPlan(yards, hasTunnel, tunnel, lamps);
        }

#if UNITY_EDITOR
        internal static void WriteLitter(BinaryWriter w, CityLitterPlan plan)
        {
            w.Write(plan.Parts.Count);
            foreach (var part in plan.Parts)
            {
                w.Write(part.Id); w.Write(part.Item.Name); w.WriteValue(part.Zone); w.WriteValue(part.District);
                w.WriteValue(part.Cell); w.Write(part.Surface); w.WriteValue(part.Position); w.WriteValue(part.Rotation);
                w.Write(part.Scale); w.WriteValue(part.Footprint);
            }
        }

        internal static void WriteYards(BinaryWriter w, CityFringeYardPlan plan)
        {
            w.Write(plan.Yards.Count);
            foreach (var yard in plan.Yards)
            {
                w.Write(yard.StableId); w.Write(yard.AreaId); w.WriteValue(yard.Kind); w.WriteValue(yard.AreaBounds);
                w.WriteValue(yard.TraversalBounds); w.Write(yard.Access.Id); w.Write(yard.Parts.Count);
                foreach (var part in yard.Parts)
                {
                    w.Write(part.StableId); w.WriteValue(part.Kind); w.WriteValue(part.Style); w.WriteValue(part.Center);
                    w.WriteValue(part.Rotation); w.WriteValue(part.Size); w.Write(part.BlocksMovement); w.Write(part.SurfaceRunId);
                }
            }
            w.Write(plan.HasTunnelForecourt);
            if (plan.HasTunnelForecourt)
            {
                var t = plan.TunnelForecourt;
                w.Write(t.StableId); w.Write(t.AreaId); w.Write(t.TargetAccessId); w.Write(t.TunnelStableId);
                w.WriteValue(t.StreetAnchor); w.WriteValue(t.PortalAnchor); w.WriteValue(t.Axis); w.WriteValue(t.ApproachBounds);
                w.WriteValue(t.DriveClearBounds); w.Write(t.ApproachWidth); w.Write(t.DriveClearWidth); w.Write(t.HasPhysicalGate);
            }
            w.Write(plan.Practicals.Count);
            foreach (var lamp in plan.Practicals)
            {
                w.Write(lamp.StableId); w.Write(lamp.AreaId); w.WriteValue(lamp.YardKind); w.WriteValue(lamp.Kind);
                w.WriteValue(lamp.Position); w.WriteValue(lamp.Forward); w.WriteValue(lamp.LensSize); w.WriteValue(lamp.LitColor);
            }
        }
#endif
    }
}
