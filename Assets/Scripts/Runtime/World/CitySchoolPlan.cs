using System.Runtime.CompilerServices;
using UnityEngine;

namespace BarPromenade
{
    public sealed class CitySchoolPlan
    {
        private static readonly ConditionalWeakTable<CityLayout, CitySchoolPlan> Plans = new();
        private static readonly CitySchoolPlan Absent = new();
        public static readonly Vector2Int Address = new(9, 4);
        public readonly Vector3 Origin;
        public readonly Quaternion Rotation = Quaternion.LookRotation(Vector3.left);
        public readonly Rect Yard, Main, Gym;
        public readonly Vector3 Street;
        public Vector3 World(float x, float z, float y = 0) => Origin + Rotation * new Vector3(x,y,z);
        private CitySchoolPlan() { }
        private CitySchoolPlan(BuildingLot lot)
        {
            Street = lot.SidewalkArrivalPosition;
            Origin = new Vector3(lot.Center.x, Street.y + CityElevationPlan.GroundTopOffset + .035f, lot.Center.z);
            Yard = new Rect(Origin.x-8.2f, Origin.z-8.2f,16.4f,16.4f);
            Main = new Rect(Origin.x+1.9f, Origin.z-7.5f,5.6f,15f);
            Gym = new Rect(Origin.x-4.45f, Origin.z+4.1f,6.35f,3.4f);
        }
        public static CitySchoolPlan ForLayout(CityLayout layout)
        {
            if (!layout.SpatialPlan.IsCompactCoastal) return null;
            var plan = Plans.GetValue(layout, static city =>
            {
                foreach (var lot in city.BuildingLots) if (lot.IsSchool) return new CitySchoolPlan(lot);
                return Absent;
            });
            return plan == Absent ? null : plan;
        }
        internal static BuildingLot Lot(CityGenerationSettings settings, Vector3 origin, Vector2Int cell)
        {
            Vector3 center = CityLayoutGenerator.GetLotCenter(settings,origin,cell);
            Vector3 road = new(origin.x + settings.GetCoordinateOffset(cell).x,0,center.z);
            settings.Blueprint.TryGetArea(cell, out var area);
            return new BuildingLot(cell,center,new Vector2(16.4f,16.4f),10.94f,Color.white,area.Id,
                area.Archetype,CityLandUseKind.School,false,false,false,string.Empty,Vector2Int.left,
                center + Vector3.left * 8,road,road + Vector3.right *
                (settings.RoadWidth*.5f-CityStreetSurfacePlanner.SidewalkWidth*.5f));
        }
        public float Grade(Vector2 point, float ground)
        {
            float edge = Mathf.Max(Mathf.Abs(point.x-Origin.x),Mathf.Abs(point.y-Origin.z));
            return Mathf.Lerp(Origin.y-.025f,ground,Mathf.SmoothStep(0,1,(edge-8.2f)/.8f));
        }
    }
}
