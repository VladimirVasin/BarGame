using System.Collections.Generic;
using UnityEngine;

namespace BarPromenade
{
    internal static class RidgePassagePlan
    {
        internal const string House = "west-through-house";
        internal const string Gallery = "east-open-gallery";
        internal const string Steps = "east-court-steps";

        internal static bool EastRest(CityLayout layout, out Vector3 foot, out Vector3 facing, out Vector3 top)
        {
            facing = Vector3.forward;
            foreach (var stair in CityHillsideAccessPlan.ForLayout(layout).Passages)
                if (stair.Id == Gallery)
                {
                    var bay = stair.Floors[2];
                    top = bay.Center + facing * (bay.Size.y * .5f - .06f) + Vector3.up * 1.05f;
                    foot = top - facing * .53f - Vector3.up * 1.05f;
                    return true;
                }
            foot = top = default;
            return false;
        }
    }

    public sealed partial class CityHillsideShortcut
    {
        internal static CityHillsideShortcut Passage(CityHillsideStreetRoute street, string id, List<Rect> walls)
        {
            bool gallery = id == RidgePassagePlan.Gallery;
            bool house = id == RidgePassagePlan.House;
            int lower = gallery ? 1 : 2;
            float north = street.GetLaneZ(lower) - CityHillsideStreetRoute.OuterHalfWidth;
            float south = street.GetLaneZ(lower + 1) + CityHillsideStreetRoute.OuterHalfWidth;
            float center = house ? -91f : gallery ? 100f : 100.8f;
            const float run = CityTerracePilotPlan.FlightRun;
            float offset = gallery ? run + GableWidth : 0f;
            float start = center - offset, finish = center + offset;
            float bottom = street.SampleLaneTop(lower, start) + Curb;
            float rise = street.SampleLaneTop(lower + 1, finish) + Curb - bottom;
            var stair = new CityHillsideShortcut(street.Bank, lower, id, new Vector3(start, bottom, north));
            float apron = (north - south - (gallery ? GableWidth : 3f)) * .5f - run;
            stair.Flat(Vector3.back, apron, GableWidth);
            if (gallery)
            {
                float step = rise * .25f;
                stair.FlightRun(Vector3.back, 1, step, 0f, GableWidth);
                stair.Turn(Vector3.back, Vector3.right, GableWidth);
                stair.FlightRun(Vector3.right, 1, step, 0f, GableWidth);
                // Extend the platform on both sides of the through lane for the lookout and seat.
                stair.AddFloor(stair.Cursor + Vector3.right * (GableWidth * .5f),
                    new Vector2(GableWidth, GableWidth + 3.6f));
                stair.route.Add(stair.Cursor + Vector3.right * GableWidth);
                stair.FlightRun(Vector3.right, 1, step, 0f, GableWidth);
                stair.Turn(Vector3.right, Vector3.back, GableWidth);
                stair.FlightRun(Vector3.back, 1, step, 0f, GableWidth);
            }
            else
            {
                stair.FlightRun(Vector3.back, 2, rise * .5f, 3f, GableWidth);
                if (house)
                    foreach (int sign in new[] { -1, 1 })
                        walls.Add(new Rect(center + (sign < 0 ? -6f : GableWidth * .5f),
                            south + 2f, 6f - GableWidth * .5f, north - south - 4f));
            }
            stair.Flat(Vector3.back, apron, GableWidth);
            return stair;
        }
    }
}
