using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace BarPromenade
{
    internal static class CitySectorFixtures
    {
        internal const string Lights = "night-fixtures.bin";
        internal const string HillsideLights = "ridge-fixtures.bin";
        internal const string Furniture = "street-fixtures.bin";

        internal static CityNightFixturePlan ReadNight(string file = Lights)
        {
            using var r = CitySectorArchive.Open(file);
            int count = r.ReadInt32();
            var lamps = new List<StreetLampDescriptor>(count);
            for (int i = 0; i < count; i++)
                lamps.Add(new StreetLampDescriptor(r.ReadValue<RoadEdge>(), r.ReadSingle(), (StreetLampSide)r.ReadInt32(),
                    r.ReadValue<Vector3>(), r.ReadValue<Vector3>(), ReadPoint(r), (StreetLampPurpose)r.ReadInt32()));
            return new CityNightFixturePlan(lamps, r.ReadArray<TrafficSignalDescriptor>());
        }

        internal static CityDecorationPlan ReadFurniture(int seed)
        {
            using var r = CitySectorArchive.Open(Furniture);
            int count = r.ReadInt32();
            var parts = new List<CityDecorationDescriptor>(count);
            for (int i = 0; i < count; i++)
                parts.Add(new CityDecorationDescriptor(r.ReadString(), (CityDecorationKind)r.ReadInt32(),
                    (CityDecorationAnchorKind)r.ReadInt32(), (CityDistrictKind)r.ReadInt32(), r.ReadValue<Vector2Int>(),
                    r.ReadValue<Vector3>(), r.ReadValue<Vector3>(), r.ReadInt32(), (CityDecorationPalette)r.ReadInt32(),
                    (CityDecorationVisibilityTier)r.ReadInt32(), (CityDecorationCollisionTier)r.ReadInt32(), r.ReadBoolean(), ReadPoint(r)));
            return new CityDecorationPlan(seed, parts);
        }

        private static Vector3? ReadPoint(BinaryReader r) => r.ReadBoolean() ? r.ReadValue<Vector3>() : (Vector3?)null;

#if UNITY_EDITOR
        internal static void WriteNight(BinaryWriter w, CityNightFixturePlan night)
        {
            w.Write(night.StreetLamps.Count);
            foreach (var lamp in night.StreetLamps)
            {
                w.WriteValue(lamp.Edge); w.Write(lamp.EdgeT); w.Write((int)lamp.Side);
                w.WriteValue(lamp.Position); w.WriteValue(lamp.Forward); WritePoint(w, lamp.LightTarget);
                w.Write((int)lamp.Purpose);
            }
            w.WriteArray(night.TrafficSignals.ToArray());
        }

        internal static void WriteFurniture(BinaryWriter w, CityDecorationPlan decoration)
        {
            w.Write(decoration.Descriptors.Count);
            foreach (var d in decoration.Descriptors)
            {
                w.Write(d.StableId); w.Write((int)d.Kind); w.Write((int)d.AnchorKind); w.Write((int)d.District);
                w.WriteValue(d.LotCell); w.WriteValue(d.Position); w.WriteValue(d.Forward); w.Write(d.Variant);
                w.Write((int)d.Palette); w.Write((int)d.VisibilityTier); w.Write((int)d.CollisionTier);
                w.Write(d.HasFixedSupportPlane); WritePoint(w, d.PublicApproach);
            }
        }
        private static void WritePoint(BinaryWriter w, Vector3? point)
        {
            w.Write(point.HasValue);
            if (point.HasValue) w.WriteValue(point.Value);
        }
#endif
    }

    public sealed partial class CityBuildingEntrancePlan
    {
        internal const string BakedFile = "entrances.bin";
        private static CityBuildingEntrancePlan ReadBaked(CityLayout layout)
        {
            using var r = CitySectorArchive.Open(BakedFile);
            return new CityBuildingEntrancePlan(layout, ReadDoors(), ReadDoors());

            List<CityBuildingEntranceDescriptor> ReadDoors()
            {
                int count = r.ReadInt32();
                var doors = new List<CityBuildingEntranceDescriptor>(count);
                for (int i = 0; i < count; i++)
                {
                    BuildingLot lot = layout.BuildingMasses[r.ReadInt32()];
                    var threshold = r.ReadValue<Vector3>();
                    var outward = r.ReadValue<Vector3>();
                    string job = r.ReadString();
                    var points = r.ReadArray<Vector3>();
                    int strips = r.ReadInt32();
                    var paving = new List<CityEntranceForecourtPlan>(strips);
                    for (int j = 0; j < strips; j++)
                        paving.Add(new CityEntranceForecourtPlan(r.ReadArray<Vector3>(), r.ReadArray<Vector3>(),
                            r.ReadInt32(), r.ReadInt32(), r.ReadBoolean()));
                    doors.Add(new CityBuildingEntranceDescriptor(lot, threshold, outward, points, paving,
                        job.Length == 0 ? null : job));
                }
                return doors;
            }
        }

#if UNITY_EDITOR
        internal void WriteBaked(CityLayout layout, BinaryWriter w)
        {
            var lots = layout.BuildingMasses.ToList();
            foreach (var doors in new[] { Entrances, Workplaces })
            {
                w.Write(doors.Count);
                foreach (var d in doors)
                {
                    w.Write(lots.IndexOf(d.Lot)); w.WriteValue(d.Threshold); w.WriteValue(d.Outward);
                    w.Write(d.WorkplaceId ?? ""); w.WriteArray(d.Points.ToArray()); w.Write(d.Paving.Count);
                    foreach (var strip in d.Paving)
                    {
                        w.WriteArray(strip.Top.ToArray()); w.WriteArray(strip.Bottom.ToArray());
                        w.Write(strip.Rows); w.Write(strip.Columns); w.Write(strip.IsGraded);
                    }
                }
            }
        }
#endif
    }

    public sealed partial class CityResidentialCourtyardPlan
    {
        internal const string BakedFile = "courts.bin";
        private static CityResidentialCourtyardPlan ReadBaked(CityLayout layout)
        {
            // Ground queries made after this point must see the same completed doorway plan.
            CityBuildingEntrancePlan.ForLayout(layout);
            using var r = CitySectorArchive.Open(BakedFile);
            int count = r.ReadInt32();
            var courts = new List<CityResidentialCourtyardDescriptor>(count);
            for (int i = 0; i < count; i++)
            {
                var cell = r.ReadValue<Vector2Int>();
                var block = layout.CourtyardBlocks.First(b => b.Cell == cell);
                var variant = (CityResidentialCourtyardVariant)r.ReadInt32();
                int service = r.ReadInt32(), propCount = r.ReadInt32();
                var props = new List<CityResidentialCourtyardPropDescriptor>(propCount);
                for (int j = 0; j < propCount; j++)
                {
                    string id = r.ReadString();
                    var kind = (CityResidentialCourtyardPropKind)r.ReadInt32();
                    Dimensions(kind, out var size, out var centre);
                    props.Add(new CityResidentialCourtyardPropDescriptor(id, kind, r.ReadValue<Vector3>(),
                        r.ReadValue<Quaternion>(), size, centre, Collision(kind), r.ReadSingle(), r.ReadSingle()));
                }
                int surfaces = r.ReadInt32();
                var covers = new List<CityResidentialCourtyardSurfaceDescriptor>(surfaces);
                for (int j = 0; j < surfaces; j++)
                    covers.Add(new CityResidentialCourtyardSurfaceDescriptor(r.ReadString(),
                        (CityResidentialCourtyardSurfaceKind)r.ReadInt32(), r.ReadArray<Vector2>(), r.ReadBoolean(), r.ReadBoolean()));
                courts.Add(new CityResidentialCourtyardDescriptor(layout, block, variant, props, covers, r.ReadArray<Vector3>(),
                    service < 0 ? null : props[service], r.ReadValue<Vector3>(), r.ReadValue<Vector3>(), r.ReadValue<Rect>(),
                    r.ReadValue<Vector3>(), r.ReadValue<Vector3>(), r.ReadArray<Vector3>(), r.ReadArray<Vector3>(),
                    r.ReadValue<Vector3>(), r.ReadArray<Vector2>()));
            }
            return new CityResidentialCourtyardPlan(courts, ReadSite(), ReadSite(), ReadSite(), ReadSite());

            CityCourtyardPlaygroundSite ReadSite()
            {
                if (!r.ReadBoolean()) return null;
                var cell = r.ReadValue<Vector2Int>();
                var position = r.ReadValue<Vector3>();
                var rotation = r.ReadValue<Quaternion>();
                var join = r.ReadValue<Vector3>();
                var bounds = r.ReadValue<Rect>();
                bool slide = r.ReadBoolean(), bridge = r.ReadBoolean(), seesaw = r.ReadBoolean(), trail = r.ReadBoolean();
                var balance = r.ReadBoolean() ? new CityPlaygroundBalancePlan(r.ReadValue<Vector3>(), r.ReadValue<Quaternion>(),
                    r.ReadValue<Vector3>(), r.ReadValue<Vector3>(), r.ReadValue<Rect>(), r.ReadBoolean()) : null;
                return new CityCourtyardPlaygroundSite(cell, position, rotation, join, bounds, slide, bridge, seesaw, trail, balance);
            }
        }

#if UNITY_EDITOR
        internal void WriteBaked(BinaryWriter w)
        {
            w.Write(Courts.Count);
            foreach (var c in Courts)
            {
                w.WriteValue(c.Cell); w.Write((int)c.Variant); w.Write(c.Props.ToList().IndexOf(c.ServiceProp));
                w.Write(c.Props.Count);
                foreach (var p in c.Props)
                {
                    w.Write(p.StableId); w.Write((int)p.Kind); w.WriteValue(p.Position); w.WriteValue(p.Rotation);
                    w.Write(p.StandPosition.y); w.Write(p.MaximumSupportContactError);
                }
                w.Write(c.Surfaces.Count);
                foreach (var s in c.Surfaces)
                {
                    w.Write(s.StableId); w.Write((int)s.Kind); w.WriteArray(s.Polygon.ToArray());
                    w.Write(s.IsSheltered); w.Write(s.IsCommonGround);
                }
                w.WriteArray(c.CarryRoute.ToArray()); w.WriteValue(c.GroupPosition); w.WriteValue(c.GroupForward);
                w.WriteValue(c.GroupBounds); w.WriteValue(c.WallStart); w.WriteValue(c.WallEnd);
                w.WriteArray(c.ConnectionPath.ToArray()); w.WriteArray(c.CirculationSpine.ToArray());
                w.WriteValue(c.CommonCenter); w.WriteArray(c.OpenCenterPolygon.ToArray());
            }
            foreach (var site in new[] { Playground, SlidePlayground, BridgePlayground, SeesawPlayground })
            {
                w.Write(site != null);
                if (site == null) continue;
                w.WriteValue(site.Cell); w.WriteValue(site.Position); w.WriteValue(site.Rotation); w.WriteValue(site.RouteJoin);
                w.WriteValue(site.Footprint); w.Write(site.HasSlide); w.Write(site.HasBridge); w.Write(site.HasSeesaw);
                w.Write(site.SteppingTrail); w.Write(site.Balance != null);
                if (site.Balance == null) continue;
                var b = site.Balance;
                w.WriteValue(b.Position); w.WriteValue(b.Rotation); w.WriteValue(b.RouteJoin);
                w.WriteValue(b.Branch); w.WriteValue(b.Footprint); w.Write(b.Block);
            }
        }
#endif
    }
}
