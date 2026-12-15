using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace BarPromenade
{
    // The two triangles, missing stair cells and porch breaks are shared by
    // placement, rendering and physics. Sampling never constructs a Unity mesh.
    internal sealed class CityHillsideGroundGrid
    {
        internal enum Surface : byte { Cut, Earth, Concrete }
        internal const float MinimumFoundationDepth = .9f;
        internal const float FoundationEmbedDepth = .25f;

        private static readonly ConditionalWeakTable<CityLayout, CityHillsideGroundGrid[]> Cached = new();
        private static readonly ConditionalWeakTable<CityLayout, CityHillsideGroundGrid[]> Finished = new();
        private readonly float[] x, z, heights;
        private readonly Surface[] surfaces;
        internal CityHillsideStreetRoute Road { get; }
        internal CityLayout Layout { get; }
        internal int Columns => x.Length;
        internal int Rows => z.Length;

        internal static IReadOnlyList<CityHillsideGroundGrid> ForLayout(CityLayout layout) =>
            Cached.GetValue(layout, CreateBanks);

        // The bus and frontage surveys consume the original earth. Only the
        // finished surface can depend on a site chosen around those reservations.
        internal static IReadOnlyList<CityHillsideGroundGrid> ForSurface(CityLayout layout) =>
            Finished.GetValue(layout, value => CitySectorArchive.CanRead(value) ? ReadBanks(value, FinishedFile) : CreateBanks(value,
                RidgeKioskSitePlan.TryCreate(value, out var kiosk) ? kiosk.Court : null, RidgeParkingPlan.ForLayout(value), Cached.GetValue(value, CreateBanks)));

        internal const string BaselineFile = "ridge-survey.bin", FinishedFile = "ridge-grade.bin";

        private static CityHillsideGroundGrid[] CreateBanks(CityLayout layout) => CitySectorArchive.CanRead(layout)
            ? ReadBanks(layout, BaselineFile) : CreateBanks(layout, null, null, null);

        private static CityHillsideGroundGrid[] ReadBanks(CityLayout layout, string file)
        {
            using var r = CitySectorArchive.Open(file);
            var roads = CityHillsideStreetPlan.ForLayout(layout).Routes;
            var result = new CityHillsideGroundGrid[roads.Count];
            for (int i = 0; i < roads.Count; i++) result[i] = new CityHillsideGroundGrid(layout, roads[i], r);
            return result;
        }

        private CityHillsideGroundGrid(CityLayout layout, CityHillsideStreetRoute road, System.IO.BinaryReader r)
        {
            Layout = layout; Road = road;
            x = r.ReadArray<float>(); z = r.ReadArray<float>(); heights = r.ReadArray<float>(); surfaces = r.ReadArray<Surface>();
        }
#if UNITY_EDITOR
        internal static void WriteBanks(System.IO.BinaryWriter w, IReadOnlyList<CityHillsideGroundGrid> grids)
        {
            for (int i = 0; i < grids.Count; i++)
            {
                var g = grids[i];
                w.WriteArray(g.x); w.WriteArray(g.z); w.WriteArray(g.heights); w.WriteArray(g.surfaces);
            }
        }
#endif

        private static CityHillsideGroundGrid[] CreateBanks(CityLayout layout, RidgeKioskCourtPlan kioskCourt,
            RidgeParkingPlan parking, CityHillsideGroundGrid[] baseline)
        {
            if (baseline != null && kioskCourt == null && parking == null) return baseline;
            var roads = CityHillsideStreetPlan.ForLayout(layout).Routes;
            var grids = new CityHillsideGroundGrid[roads.Count];
            var buildings = CityHillsideNeighborhoodPlan.ForLayout(layout).AllBuildings;
            for (int i = 0; i < roads.Count; i++)
            {
                var houses = new List<CityHillsideBuilding>();
                Rect bounds = CityHillsideNeighborhoodPlan.TerrainBounds(roads[i]);
                var garage = baseline == null || roads[i].Bank != CityTerraceTransportBank.West ? null : RidgeGaragePlan.ForLayout(layout);
                if (baseline != null && garage == null && !(kioskCourt?.Overlaps(bounds) ?? false) && !(parking?.Bounds.Overlaps(bounds) ?? false)) { grids[i] = baseline[i]; continue; }
                foreach (var house in buildings)
                    if (house.Bank == roads[i].Bank &&
                        (bounds.Overlaps(house.FoundationBounds) || bounds.Overlaps(house.ApproachBounds) || bounds.Overlaps(house.CourtBounds)))
                        houses.Add(house);
                grids[i] = new CityHillsideGroundGrid(layout, roads[i], houses, kioskCourt, parking, garage);
            }
            return grids;
        }

        private CityHillsideGroundGrid(CityLayout layout, CityHillsideStreetRoute road, List<CityHillsideBuilding> houses,
            RidgeKioskCourtPlan kioskCourt, RidgeParkingPlan parking, RidgeGaragePlan garage)
        {
            Layout = layout;
            Road = road;
            Rect bounds = CityHillsideNeighborhoodPlan.TerrainBounds(road);
            var xs = new SortedSet<float>();
            var zs = new SortedSet<float>();
            var cellars = road.Bank == CityTerraceTransportBank.East ? RidgeCellarPlan.ForLayout(layout) : null;
            cellars?.AddGradeBreaks(xs, zs);
            var pads = CityHillsideFurniturePlan.GroundPads(layout);
            var ramps = CityHillsideFurniturePlan.GroundRamps(layout);
            var seams = CityHillsideGroundSeamPlan.ForLayout(layout);
            var talus = CityMountainTalusPlan.ForLayout(layout);
            for (float at = bounds.xMin; at < bounds.xMax; at += 3f) xs.Add(at);
            for (float at = bounds.yMin; at < bounds.yMax; at += 3f) zs.Add(at);
            AddBreaks(bounds);
            foreach (var house in houses)
            {
                AddBreaks(house.FoundationBounds);
                AddBreaks(house.CourtBounds);
                AddBreaks(house.ApproachBounds);
            }
            var cuts = new List<Rect>();
            var access = CityHillsideAccessPlan.ForLayout(layout);
            foreach (var stair in access.Shortcuts)
                if (stair.Bank == road.Bank) { cuts.Add(stair.Bounds); AddBreaks(stair.Bounds); }
            if (access.GableCourt is { } gable && gable.Bank == road.Bank)
                foreach (Rect piece in gable.WalkableBounds) { cuts.Add(piece); AddBreaks(piece); }
            foreach (var stair in access.Passages)
                if (stair.Bank == road.Bank)
                    foreach (Rect piece in stair.WalkableBounds) { cuts.Add(piece); AddBreaks(piece); }
            foreach (var stair in access.Transfers)
                if (stair.Bank == road.Bank)
                {
                    // The lower apron spans the seam onto the existing city ground.
                    Rect cut = stair.Bounds;
                    cut.yMax = Mathf.Min(cut.yMax, bounds.yMax);
                    cuts.Add(cut);
                    AddBreaks(cut);
                }
            for (int i = 0; i < CityHillsideStreetRoute.LaneCount; i++)
            {
                zs.Add(road.GetLaneZ(i) - CityHillsideStreetRoute.OuterHalfWidth);
                zs.Add(road.GetLaneZ(i) + CityHillsideStreetRoute.OuterHalfWidth);
            }
            if (garage != null)
            {
                cuts.Add(garage.Shell); cuts.Add(garage.Stair);
                AddBreaks(garage.Shell); AddBreaks(garage.Stair);
                AddBreaks(garage.Apron); AddBreaks(garage.UpperPath);
                xs.Add(garage.Bounds.xMin - 1.25f); xs.Add(garage.Bounds.xMax + 1.25f);
                foreach (var flight in garage.Flights)
                {
                    zs.Add(garage.Origin.z + flight.Start.z);
                    zs.Add(garage.Origin.z + flight.End.z);
                }
                zs.Add(garage.Origin.z + .55f);
            }
            RidgeFootPlan.AddSeamBreaks(layout, bounds, xs);
            foreach (var walk in RidgeFootPlan.For(layout))
                if (walk.Bounds.Overlaps(bounds))
                    foreach (var section in walk.Sections)
                    {
                        xs.Add(section.Center.x);
                        if (section.Center.z < bounds.yMax) zs.Add(section.Center.z);
                    }
            CityHillsideGroundPlan.AddPadBreaks(bounds, pads, xs, zs);
            CityHillsideGroundPlan.AddRampBreaks(bounds, ramps, xs, zs);
            kioskCourt?.AddGradeBreaks(bounds, xs, zs);
            parking?.AddGradeBreaks(bounds, xs, zs);
            seams.AddBreaks(bounds, xs, zs);
            talus.AddBreaks(bounds, xs, zs);
            x = new float[xs.Count]; xs.CopyTo(x);
            z = new float[zs.Count]; zs.CopyTo(z);
            heights = new float[Columns * Rows];
            surfaces = new Surface[(Columns - 1) * (Rows - 1)];
            for (int row = 0; row < Rows; row++)
            for (int col = 0; col < Columns; col++)
            {
                var p = new Vector2(x[col], z[row]);
                float bank = CityHillsideNeighborhoodPlan.SampleBank(layout, road, p);
                float developed = CityHillsideNeighborhoodPlan.ApplyFoundationLevels(road, p, bank, houses);
                float verge = seams.LimitFoundationAtVerge(p, bank, developed);
                float ground = CityHillsideGroundPlan.ApplyRamps(p,
                    CityHillsideGroundPlan.ApplyPads(p, seams.Apply(p, verge), pads), ramps);
                ground = RidgeFootPlan.Grade(layout, p, ground);
                ground = talus.ApplyHeight(p, ground);
                ground = kioskCourt?.Grade(p, ground) ?? ground;
                ground = parking?.Grade(p, ground) ?? ground;
                ground = cellars?.Grade(p, ground) ?? ground;
                heights[row * Columns + col] = garage?.Grade(p, ground) ?? ground;
                if (col + 1 == Columns || row + 1 == Rows) continue;
                var center = new Vector2((p.x + x[col + 1]) * .5f, (p.y + z[row + 1]) * .5f);
                surfaces[row * (Columns - 1) + col] = Classify(center);
            }

            RidgeFootPlan.JoinVerges(layout, talus, x, z, heights);

            Surface Classify(Vector2 p)
            {
                foreach (Rect cut in cuts) if (cut.Contains(p)) return Surface.Cut;
                if (garage?.IsPaved(p) == true) return Surface.Concrete;
                foreach (var house in houses) if (house.TrySampleApproach(p, out _)) return Surface.Concrete;
                return Surface.Earth;
            }
            void AddBreaks(Rect area)
            {
                if (!bounds.Overlaps(area) && area != bounds) return;
                xs.Add(Mathf.Clamp(area.xMin, bounds.xMin, bounds.xMax));
                xs.Add(Mathf.Clamp(area.xMax, bounds.xMin, bounds.xMax));
                zs.Add(Mathf.Clamp(area.yMin, bounds.yMin, bounds.yMax));
                zs.Add(Mathf.Clamp(area.yMax, bounds.yMin, bounds.yMax));
            }
        }

        internal Vector3 Vertex(int col, int row) =>
            new Vector3(x[col], heights[row * Columns + col], z[row]);

        internal float FoundationDepth(CityHillsideBuilding house) =>
            FoundationDepth(house.FoundationBounds, house.ThresholdWorld.y);

        internal float FoundationDepth(Rect footprint, float top)
        {
            if (!footprint.Overlaps(Rect.MinMaxRect(x[0], z[0], x[Columns - 1], z[Rows - 1])))
                return MinimumFoundationDepth;
            float lowest = top;
            // Enclosing grid vertices conservatively bound each terrain triangle
            // beneath the plinth, including the verge's lowered shoulder.
            int firstCol = Cell(x, footprint.xMin), lastCol = Cell(x, footprint.xMax) + 1;
            int firstRow = Cell(z, footprint.yMin), lastRow = Cell(z, footprint.yMax) + 1;
            for (int row = firstRow; row <= lastRow; row++)
            for (int col = firstCol; col <= lastCol; col++)
                lowest = Mathf.Min(lowest, heights[row * Columns + col]);
            return Mathf.Max(MinimumFoundationDepth, top - lowest + FoundationEmbedDepth);
        }

        internal Surface CellSurface(int col, int row) => surfaces[row * (Columns - 1) + col];

        internal void AppendCellTriangles(List<int> faces, int col, int row)
        {
            int a = row * Columns + col, b = a + Columns;
            faces.Add(a); faces.Add(b); faces.Add(a + 1);
            faces.Add(a + 1); faces.Add(b); faces.Add(b + 1);
        }

        internal bool IsEarth(Vector2 point) => point.x >= x[0] && point.x <= x[Columns - 1] &&
            point.y >= z[0] && point.y <= z[Rows - 1] && CellSurface(Cell(x, point.x), Cell(z, point.y)) == Surface.Earth;

        internal bool TryHeight(Vector2 point, out float top)
        {
            top = 0f;
            if (point.x < x[0] || point.x > x[Columns - 1] || point.y < z[0] || point.y > z[Rows - 1]) return false;
            int col = Cell(x, point.x), row = Cell(z, point.y);
            if (CellSurface(col, row) == Surface.Cut)
            {
                // At a cut edge the adjacent uncut cell still owns its shared side.
                bool onLeft = col > 0 && point.x == x[col];
                bool onBottom = row > 0 && point.y == z[row];
                if (onLeft && CellSurface(col - 1, row) != Surface.Cut) col--;
                else if (onBottom && CellSurface(col, row - 1) != Surface.Cut) row--;
                else if (onLeft && onBottom && CellSurface(col - 1, row - 1) != Surface.Cut) { col--; row--; }
                else return false;
            }
            top = Height(col, row, Mathf.InverseLerp(x[col], x[col + 1], point.x),
                Mathf.InverseLerp(z[row], z[row + 1], point.y));
            return true;
        }

        // A clipped piecewise-linear surface peaks at a rectangle corner or at an
        // endpoint of the cell diagonal inside the rectangle. This catches narrow
        // porch and switchback ridges falling between the regular clearance probes.
        internal bool ReachesAbove(Rect rect, float limit)
        {
            if (rect.xMin > x[Columns - 1] || rect.xMax < x[0] || rect.yMin > z[Rows - 1] || rect.yMax < z[0])
                return false;
            int firstCol = Cell(x, rect.xMin), lastCol = Cell(x, rect.xMax);
            int firstRow = Cell(z, rect.yMin), lastRow = Cell(z, rect.yMax);
            for (int row = firstRow; row <= lastRow; row++)
            for (int col = firstCol; col <= lastCol; col++)
            {
                if (CellSurface(col, row) == Surface.Cut) continue;
                float u0 = Mathf.InverseLerp(x[col], x[col + 1], rect.xMin);
                float u1 = Mathf.InverseLerp(x[col], x[col + 1], rect.xMax);
                float v0 = Mathf.InverseLerp(z[row], z[row + 1], rect.yMin);
                float v1 = Mathf.InverseLerp(z[row], z[row + 1], rect.yMax);
                if (Height(col, row, u0, v0) > limit || Height(col, row, u1, v0) > limit ||
                    Height(col, row, u0, v1) > limit || Height(col, row, u1, v1) > limit) return true;
                float lo = Mathf.Max(v0, 1f - u1), hi = Mathf.Min(v1, 1f - u0);
                if (lo <= hi && (Height(col, row, 1f - lo, lo) > limit ||
                                 Height(col, row, 1f - hi, hi) > limit)) return true;
            }
            return false;
        }

        private float Height(int col, int row, float u, float v)
        {
            int a = row * Columns + col, b = a + Columns;
            float left = heights[a], right = heights[a + 1], far = heights[b], opposite = heights[b + 1];
            return u + v <= 1f ? left + (right - left) * u + (far - left) * v :
                opposite + (far - opposite) * (1f - u) + (right - opposite) * (1f - v);
        }

        private static int Cell(float[] axis, float value)
        {
            int found = Array.BinarySearch(axis, value);
            return Mathf.Clamp(found >= 0 ? found : ~found - 1, 0, axis.Length - 2);
        }
    }
}
