using System.Collections.Generic;
using UnityEngine;

namespace BarPromenade
{
    /// <summary>Assigns authored road sections to their district and locates the approaches.</summary>
    internal sealed class CityDistrictStreamingPlan
    {
        // Preload before the summit view's 110 m far plane can see the other side.
        internal const float PreloadDistance = 135f;
        internal const float ReleaseDistance = 157f;
        // A passenger can cover the buffer faster than a walker. Hold both
        // payloads when the route will carry the seated hero through the seam.
        internal const float PassengerPreloadDistance = 215f;
        internal const float PassengerReleaseDistance = 238f;
        private readonly HashSet<CityStreetSupportPatch> ridgeStreet = new();
        // The resident road and skyline cover the view between the actual connections.
        // On foot this lead gives a runner several seconds at a stair or road mouth.
        private const float FootApproachDistance = 60f;
        private readonly List<Vector2> approaches = new();
        private readonly List<Vector2> platforms = new();
        private readonly float entranceZ;
        private readonly float tunnelCeiling;
        private readonly Rect tunnel;
        private readonly Rect riverMouth;
        private readonly float lowerBankBoundary;
        private readonly float ridgeBankBoundary;

        internal CityDistrictStreamingPlan(CityLayout layout)
        {
            float north = float.NegativeInfinity;
            float streetY = float.PositiveInfinity;
            foreach (CityHillsideStreetRoute route in CityHillsideStreetPlan.ForLayout(layout).Routes)
            {
                ridgeStreet.UnionWith(route.SurfacePatches);
                Vector3 mouth = layout.GetNodeWorldPosition(route.MouthNode);
                approaches.Add(new Vector2(mouth.x, mouth.z));
                if (route.Bank == CityTerraceTransportBank.East)
                {
                    // From the cemetery rail the outer toe is already in the foreground.
                    Rect terrain = CityHillsideNeighborhoodPlan.TerrainBounds(route);
                    approaches.Add(new Vector2(terrain.xMax, terrain.yMax));
                }
                north = Mathf.Max(north, mouth.z);
                streetY = Mathf.Min(streetY, mouth.y);
            }

            foreach (var link in CityHillsideQuarterPlan.ForLayout(layout).Links)
                ridgeStreet.UnionWith(link.SurfacePatches);
            entranceZ = north - layout.RoadWidth * .5f;
            tunnelCeiling = streetY - 2f;
            var mountain = CityMountainBoundaryPlanner.Create(layout);
            if (mountain.HasRiverCave) riverMouth = mountain.RiverCave.ApproachBounds;
            if (mountain.HasTunnel)
            {
                var portal = mountain.Tunnel;
                Rect approach = portal.ApproachBounds;
                tunnel = Rect.MinMaxRect(approach.xMin, portal.PortalGroundCenter.z - portal.VisualDepth,
                    approach.xMax, approach.yMax);
            }
            foreach (var walk in RidgeFootPlan.For(layout))
                approaches.Add(RidgeFootPlan.XZ(walk.Entrance));
            lowerBankBoundary = layout.River.Segments.Count == 0
                ? layout.MapWorldXZBounds.center.x
                : layout.River.Segments[0].WaterBounds.center.x;
            ridgeBankBoundary = CityHillsideQuarterPlan.ForLayout(layout).TerrainBounds.center.x;
        }

        internal void AddTransitApproaches(CityLayout layout, IReadOnlyList<CityBusPlan> lines)
        {
            foreach (var stair in CityHillsideAccessPlan.ForLayout(layout).Transfers)
            {
                Vector3 bottom = stair.RouteWorld[0];
                approaches.Add(new Vector2(bottom.x, bottom.z));
            }
            foreach (var line in lines)
                foreach (var stop in line.Stops)
                    if (Mathf.Abs(stop.ShelterPosition.z - entranceZ) <= PreloadDistance)
                        platforms.Add(new Vector2(stop.ShelterPosition.x, stop.ShelterPosition.z));
        }

        internal bool IsWestBank(Vector3 point, bool ridge) =>
            point.x < (ridge ? ridgeBankBoundary : lowerBankBoundary);

        internal bool IncludeRidgeStreet(CityStreetSupportPatch patch) => ridgeStreet.Contains(patch);
        internal bool IncludeLowerStreet(CityStreetSupportPatch patch) => !IncludeRidgeStreet(patch);

        // Positive towards the lower city. The separate tunnel floor remains
        // in the lower city even where it passes under the hillside in XZ.
        private bool UnderMountain(Vector3 point)
        {
            if (point.y >= tunnelCeiling) return false;
            Vector2 foot = new(point.x, point.z);
            return tunnel.Contains(foot) || riverMouth.Contains(foot);
        }

        internal float SignedDistance(Vector3 point) => UnderMountain(point)
            ? Mathf.Max(0f, point.z - entranceZ)
            : point.z - entranceZ;

        internal bool NeedsAdjacentDetail(Vector3 position, Vector3 ahead, bool passenger)
        {
            if (UnderMountain(position)) return false;
            if (passenger) return Mathf.Abs(SignedDistance(position)) <= PassengerPreloadDistance ||
                IsRidge(position) != IsRidge(ahead) || Mathf.Abs(SignedDistance(ahead)) <= PassengerPreloadDistance;
            var foot = new Vector2(position.x, position.z);
            foreach (var entry in approaches)
                if ((entry - foot).sqrMagnitude <= FootApproachDistance * FootApproachDistance) return true;
            foreach (var platform in platforms)
                if ((platform - foot).sqrMagnitude <= 12f * 12f) return true;
            return false;
        }

        internal bool IsRidge(Vector3 point) => SignedDistance(point) < 0f;
        internal bool IsLower(Vector3 point) => !IsRidge(point);
        internal bool AtStreetSeam(Vector3 point) =>
            !UnderMountain(point) && Mathf.Abs(point.z - entranceZ) <= 4f;
    }
}
