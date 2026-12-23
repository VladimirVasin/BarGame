using System.Runtime.CompilerServices;
using UnityEngine;

namespace BarPromenade
{
    /// <summary>North-facing entrance between the metal and packing workshops west of the river.</summary>
    internal sealed class TheaterPlan
    {
        internal const string Id = "city-theater";
        internal readonly Vector3 Threshold;
        internal readonly Rect Footprint, Apron, Reservation;
        private static readonly ConditionalWeakTable<CityLayout, TheaterPlan> Sites = new();

        internal static TheaterPlan ForLayout(CityLayout layout) =>
            layout != null && layout.BlueprintId == CityBlueprintCatalog.DefaultBlueprintId && layout.ElevationPlan != null && layout.Seed == GameSessionState.DefaultCitySeed
                ? Sites.GetValue(layout, city => new TheaterPlan(city)) : null;

        private TheaterPlan(CityLayout layout)
        {
            // The two industrial lots have their own street entrances on the south and east.
            // The infill shares the level of the north pavement at the T junction.
            const float x = -22f, front = -110.5f;
            float top = layout.ElevationPlan.GetNodeElevation(new Vector2Int(5,2)) + CityStreetSurfacePlanner.SidewalkTop;
            Threshold = new Vector3(x, top, front);
            Footprint = new Rect(x - 7.5f, front - 15f, 15f, 15f);
            Apron = new Rect(x - 1.8f, front, 3.6f, 1.5f);
            Reservation = new Rect(x - 8f, front - 15.4f, 16f, 16.9f);
        }

        internal Vector3 Arrival => Threshold + new Vector3(0, PlayerFactory.GroundedRootOffset, 1.18f);
        internal PlayerDoorActionPlan DoorAction => DoorAt(Threshold);
        internal static PlayerDoorActionPlan DoorAt(Vector3 origin) => PlayerDoorActionPlan.CreateStationary(
            origin + new Vector3(.16f, 1.05f, .19f),
            origin + new Vector3(-.10f, PlayerFactory.GroundedRootOffset, .80f), Vector3.back);
    }
}
