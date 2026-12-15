using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace BarPromenade
{
    /// <summary>The closed mainland road and its visible municipal boundary.</summary>
    public sealed class CityEastExitPlan
    {
        internal CityEastExitPlan() { }
        internal CityEastExitPlan(CityLayout layout, Rect yard, Rect northYard)
        {
            IsEnabled = true;
            Layout = layout;
            YardBounds = yard;
            NorthYardBounds = northYard;
            float axisZ = yard.yMin + layout.NodeSpacing.y * .5f;
            float streetX = yard.xMin;
            float gateX = yard.xMin + CheckpointSetback;
            if (!layout.ElevationPlan.TrySampleSurface(new Vector2(streetX, axisZ),
                CitySurfaceRole.RoadTop, out float entryTop, out _))
                throw new InvalidOperationException("The eastern approach must meet the city asphalt edge.");
            float gateTop = CityEastExitPlanner.RawGroundTop(layout,
                new Vector2(gateX, axisZ)) + RoadSurfaceLift;
            ApproachStart = new Vector3(streetX, entryTop, axisZ);
            CheckpointPosition = new Vector3(gateX, gateTop, axisZ);
            RoadProfile = CityEastRoadProfile.Load();
            // The panorama is a fixed-metre asset. Anchor its measured gate to
            // the checkpoint, independently of the compact utility-yard width.
            RoadEnd = CheckpointPosition - RoadProfile.Sample(RoadProfile.GateX);
            Vector3 authoredGate = RoadProfile.Sample(RoadProfile.GateX) + RoadEnd;
            if (Vector3.Distance(authoredGate, CheckpointPosition) > .01f)
                throw new InvalidOperationException("The authored eastern road must join the unchanged checkpoint datum.");
            RealRoadEnd = RoadEnd + RoadProfile.Sample(RoadProfile.RealEndX);
            RoadBounds = Rect.MinMaxRect(streetX, axisZ - 4f, yard.xMax, axisZ + 4f);
            RoadGroundCuts = CreateRoadGroundCuts();
            StreetOpening = Rect.MinMaxRect(streetX - layout.RoadWidth,
                RoadBounds.yMin, streetX, RoadBounds.yMax);
            ClearanceBounds = Rect.MinMaxRect(streetX, axisZ - 11f, yard.xMax, axisZ + 8f);
            // The three visible fence runs close the same outboard land the
            // walk mask excludes, including approaches from church and beach.
            ClosedGroundBounds = Rect.MinMaxRect(gateX - FenceThickness * .5f,
                yard.yMin - FenceThickness * .5f, yard.xMax + .25f,
                northYard.yMax + FenceThickness * .5f);
            BoothPosition = new Vector3(gateX - 2f, gateTop - RoadSurfaceLift, axisZ - 7f);
            BoothBounds = new Rect(BoothPosition.x - 1.5f, BoothPosition.z - 1.7f, 3f, 3.4f);
            BoothPad = new Rect(BoothPosition.x - 3.5f, BoothPosition.z - 3f, 7f, 6f);
            LampPosition = new Vector3(gateX - 4f, gateTop - RoadSurfaceLift, axisZ - 4.4f);
            Swale = new CityEastSwalePlan(this);
            Relief = new CityEastReliefPlan(this);
            // The back of the cemetery, not the wider church lawn, sets the
            // alignment. Keep the entire buried course level with the post.
            Rect cemetery = CityEastExitPlanner.BoundsFor(layout, "cemetery");
            var turn = new Vector2(cemetery.xMax, yard.yMin);
            float baseY = CheckpointPosition.y - RoadSurfaceLift;
            float endZ = cemetery.yMin - MountainEmbedLength;
            InlandClosedBounds = Rect.MinMaxRect(turn.x - FenceThickness * .5f,
                endZ, ClosedGroundBounds.xMax, turn.y);
            var fences = new List<CityEastExitFence>();
            AddFence(fences, new Vector2(gateX, yard.yMin), new Vector2(gateX, axisZ - 4.4f), baseY);
            AddFence(fences, new Vector2(gateX, axisZ + 3f), new Vector2(gateX, northYard.yMax));
            AddFence(fences, new Vector2(gateX, yard.yMin), turn, baseY);
            // Yard landscaping ends at the bend. Keep the new bays in the
            // shared wall survey, outside the yard's ground sampling domain.
            AddFence(fences, turn, new Vector2(turn.x, endZ), baseY);
            AddFence(fences, new Vector2(gateX, northYard.yMax), new Vector2(yard.xMax, northYard.yMax));
            AddFence(fences, new Vector2(yard.xMax - .12f, axisZ + 4.5f),
                new Vector2(yard.xMax - .12f, northYard.yMax));
            Fences = new ReadOnlyCollection<CityEastExitFence>(fences);
            if (layout.EastCove is { } cove)
            {
                // Follow the back of the sand until it actually meets the tide.
                // Keep the entire public beach on the north side of the wall.
                float start = northYard.xMax, end = cove.WalkableEndX;
                float back = cove.WalkableSouthZ;
                if (Mathf.Abs(back - northYard.yMax) > .01f || Mathf.Abs(start - cove.Bounds.xMin) > .01f)
                    throw new InvalidOperationException("The east wall must meet the head of the cove.");
                // Sampling the first 7 m of sand resolves street paving, which
                // itself requests the exit. Resolve heights after plan publication.
                beachPanels = new Lazy<IReadOnlyList<CityEastExitFence>>(() =>
                {
                    var shore = new List<CityEastExitFence>();
                    int count = Mathf.CeilToInt((end - start) / 3.8f);
                    Vector3 point = new Vector3(start, SampleGroundTop(new Vector2(start, back)), back);
                    for (int i = 1; i <= count; i++)
                    {
                        float x = Mathf.Lerp(start, end, i / (float)count);
                        var next = new Vector3(x, cove.SampleHeight(new Vector2(x, back)), back);
                        shore.Add(new CityEastExitFence(point, next));
                        point = next;
                    }
                    return shore.AsReadOnly();
                });
                ShoreFootprint = Rect.MinMaxRect(start, back - FenceThickness * .5f,
                    end + FenceThickness * .5f, back + FenceThickness * .5f);
                // Intact concrete ends at the tip. Outside the sand, fit each
                // fractured slab to the submerged shelf, including its buried toe.
                var wreck = new List<CityEastExitFence>();
                var a = new Vector3(end, cove.SampleHeight(new Vector2(end, back)), back);
                for (int i = 1; i <= 5; i++)
                {
                    float z = back + i * 4f;
                    var b = new Vector3(end, cove.SampleHeight(new Vector2(end, z)), z);
                    wreck.Add(new CityEastExitFence(a,b));
                    a = b;
                }
                SeaWall = wreck.AsReadOnly();
            }
        }

        public const float RoadSurfaceLift = .035f;
        // Keep the booth silhouette readable from the street with the normal
        // third-person camera and the city's existing exponential fog.
        public const float CheckpointSetback = 12f;
        public const float CheckpointApronLength = 5f;
        public const float StreetGradeBlendLength = 4f;
        public const float FenceThickness = .47f;
        public const float WallHeight = 4.265f;
        internal const float MountainEmbedLength = 24f;
        public Rect InlandClosedBounds { get; }
        public Rect ShoreFootprint { get; }
        private readonly Lazy<IReadOnlyList<CityEastExitFence>> beachPanels;
        public IReadOnlyList<CityEastExitFence> ShoreWall => beachPanels?.Value ?? Array.Empty<CityEastExitFence>();
        public IReadOnlyList<CityEastExitFence> SeaWall { get; } = Array.Empty<CityEastExitFence>();
        public bool IsEnabled { get; }
        public bool Enabled => IsEnabled;
        internal CityLayout Layout { get; }
        public Vector3 ApproachStart { get; }
        public Vector3 CheckpointPosition { get; }
        public Vector3 RoadEnd { get; }
        public Vector3 RealRoadEnd { get; }
        public CityEastRoadProfile RoadProfile { get; }
        public IReadOnlyList<Rect> RoadGroundCuts { get; } = Array.Empty<Rect>();
        public Vector3 RoadAxis => Vector3.right;
        public Rect RoadBounds { get; }
        public Rect StreetOpening { get; }
        public Rect ClearanceBounds { get; }
        public Rect ClosedGroundBounds { get; }
        public Rect YardBounds { get; }
        public Rect NorthYardBounds { get; }
        public Rect BoothBounds { get; }
        public Rect BoothPad { get; }
        public Vector3 BoothPosition { get; }
        public Vector3 LampPosition { get; }
        public CityEastSwalePlan Swale { get; }
        public CityEastReliefPlan Relief { get; }
        public IReadOnlyList<CityEastExitFence> Fences { get; } = Array.Empty<CityEastExitFence>();

        public float SampleRoadTop(float x)
        {
            if (x > CheckpointPosition.x)
                return SampleRoadCenter(x).y;
            // The stop apron is level; the approach absorbs the existing
            // yard elevation before the booth and the closed gate.
            return Mathf.Lerp(ApproachStart.y, CheckpointPosition.y,
                Mathf.InverseLerp(YardBounds.xMin, CheckpointPosition.x - CheckpointApronLength, x));
        }

        public float SampleRoadTop(float x, float z)
        {
            if (x > CheckpointPosition.x)
            {
                Vector3 center = SampleRoadCenter(x);
                return center.y - Mathf.Abs(z - center.z) * RoadProfile.CrossfallAt(x - RoadEnd.x);
            }
            // Carry the street's longitudinal slope across the mouth of the
            // side road, then ease it out before the level checkpoint apron.
            float blend = 1f - Mathf.InverseLerp(ApproachStart.x,
                ApproachStart.x + StreetGradeBlendLength, x);
            if (blend <= 0f) return SampleRoadTop(x);
            Layout.ElevationPlan.TrySampleSurface(new Vector2(ApproachStart.x, z),
                CitySurfaceRole.RoadTop, out float streetTop, out _);
            return SampleRoadTop(x) + (streetTop - ApproachStart.y) * blend;
        }

        internal float ApplyGroundTop(Vector2 point, float original)
        {
            if (!IsEnabled || point.x < YardBounds.xMin || point.x > YardBounds.xMax ||
                point.y < YardBounds.yMin || point.y > NorthYardBounds.yMax) return original;
            float roadWeight = 1f - Mathf.SmoothStep(0f, 1f,
                Mathf.InverseLerp(4f, 7f, Mathf.Abs(point.y - CheckpointPosition.z)));
            float top = Mathf.Lerp(original, SampleRoadTop(point.x, point.y) - RoadSurfaceLift, roadWeight);
            float dx = Mathf.Max(BoothPad.xMin - point.x, 0f, point.x - BoothPad.xMax);
            float dz = Mathf.Max(BoothPad.yMin - point.y, 0f, point.y - BoothPad.yMax);
            float padWeight = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(Mathf.Max(dx, dz) / 2f));
            float surface = Mathf.Lerp(top, BoothPosition.y, padWeight) +
                Swale.SampleOffset(point) + Relief.SampleOffset(point);
            if (point.x <= RoadEnd.x + RoadProfile.FlatEndX) return surface;
            // The valley road descends together with its surrounding earth.
            // Restrict the blend to the closed side and feather before the
            // church/beach boundaries, whose accessible returns stay intact.
            Vector3 road = SampleRoadCenter(point.x);
            float lateral = Mathf.Abs(point.y - road.z);
            float widthWeight = 1f - Mathf.SmoothStep(0f, 1f,
                Mathf.InverseLerp(RoadProfile.GroundFlatHalfWidth, RoadProfile.GroundBlendHalfWidth, lateral));
            float startWeight = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(
                RoadEnd.x + RoadProfile.FlatEndX, RealRoadEnd.x, point.x));
            float boundaryWeight = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, 4f,
                Mathf.Min(point.y - YardBounds.yMin, NorthYardBounds.yMax - point.y)));
            return Mathf.Lerp(surface, road.y - RoadProfile.GroundLift,
                widthWeight * startWeight * boundaryWeight);
        }

        public Vector3 SampleRoadCenter(float worldX)
        {
            if (worldX <= CheckpointPosition.x)
                return new Vector3(worldX, SampleRoadTop(worldX), CheckpointPosition.z);
            return RoadEnd + RoadProfile.Sample(worldX - RoadEnd.x);
        }

        public float SampleRoadGroundHalfWidth(float worldX) => Mathf.Lerp(4f, 5f,
            Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(RoadEnd.x + RoadProfile.FlatEndX, RealRoadEnd.x, worldX)));

        public float SampleRoadGroundTop(float worldX, float worldZ)
        {
            if (worldX <= CheckpointPosition.x) return SampleRoadTop(worldX, worldZ) - RoadSurfaceLift;
            Vector3 center = SampleRoadCenter(worldX);
            float blend = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(
                RoadEnd.x + RoadProfile.FlatEndX, RealRoadEnd.x, worldX));
            float edge = Mathf.Clamp01(Mathf.Abs(worldZ - center.z) / SampleRoadGroundHalfWidth(worldX));
            return center.y - RoadProfile.GroundLift -
                (RoadProfile.OuterShoulderOffset - RoadProfile.GroundLift) * edge * blend;
        }

        private IReadOnlyList<Rect> CreateRoadGroundCuts()
        {
            var cuts = new List<Rect> { Rect.MinMaxRect(ApproachStart.x, CheckpointPosition.z - 4f,
                CheckpointPosition.x, CheckpointPosition.z + 4f) };
            float cutEnd = Mathf.Min(YardBounds.xMax, RoadEnd.x);
            int count = Mathf.CeilToInt((cutEnd - CheckpointPosition.x) / 4f);
            for (int i = 0; i < count; i++)
            {
                float ax = Mathf.Lerp(CheckpointPosition.x, cutEnd, i / (float)count);
                float bx = Mathf.Lerp(CheckpointPosition.x, cutEnd, (i + 1f) / count);
                Vector3 a = SampleRoadCenter(ax), b = SampleRoadCenter(bx);
                float halfWidth = Mathf.Max(SampleRoadGroundHalfWidth(ax), SampleRoadGroundHalfWidth(bx));
                // The decorative road may turn beyond this yard, but its
                // physical terrain cut must retain the shared garden/beach
                // edges. In particular the church seam still has two owners.
                float lower = Mathf.Max(YardBounds.yMin + .25f, Mathf.Min(a.z, b.z) - halfWidth);
                float upper = Mathf.Min(NorthYardBounds.yMax - .25f, Mathf.Max(a.z, b.z) + halfWidth);
                if (upper > lower) cuts.Add(Rect.MinMaxRect(ax, lower, bx, upper));
            }
            return new ReadOnlyCollection<Rect>(cuts);
        }

        public float SampleGroundTop(Vector2 point) => ApplyGroundTop(point,
            CityEastExitPlanner.RawGroundTop(Layout, point));

        private void AddFence(ICollection<CityEastExitFence> fences, Vector2 start, Vector2 end,
            float? level = null)
        {
            int count = Mathf.Max(1, Mathf.CeilToInt(Vector2.Distance(start, end) / 4f));
            for (int i = 0; i < count; i++)
            {
                Vector2 a = Vector2.Lerp(start, end, i / (float)count);
                Vector2 b = Vector2.Lerp(start, end, (i + 1f) / count);
                fences.Add(new CityEastExitFence(new Vector3(a.x, level ?? SampleGroundTop(a), a.y),
                    new Vector3(b.x, level ?? SampleGroundTop(b), b.y)));
            }
        }
    }

    public readonly struct CityEastExitFence
    {
        internal CityEastExitFence(Vector3 start, Vector3 end) { Start = start; End = end; }
        public Vector3 Start { get; }
        public Vector3 End { get; }
    }

    public static class CityEastExitPlanner
    {
        private static readonly ConditionalWeakTable<CityLayout, CityEastExitPlan> Plans =
            new ConditionalWeakTable<CityLayout, CityEastExitPlan>();
        public static CityEastExitPlan Create(CityLayout layout)
        {
            if (layout == null) throw new ArgumentNullException(nameof(layout));
            return Plans.GetValue(layout, CreateUncached);
        }

        private static CityEastExitPlan CreateUncached(CityLayout layout)
        {
            if (layout.BlueprintId != CityBlueprintCatalog.DefaultBlueprintId)
                return new CityEastExitPlan();
            Rect yard = BoundsFor(layout, "yard-east");
            Rect north = BoundsFor(layout, "yard-north-east");
            var plan = new CityEastExitPlan(layout, yard, north);
            // Validate the metres the authored road actually occupies. The
            // compact yard loses its roadside inset from the declared area;
            // its usable width need not retain the old 70-metre cell budget.
            if (plan.RealRoadEnd.x > yard.xMax - 1f || yard.height < 30f ||
                Mathf.Abs(yard.yMax - north.yMin) > .01f ||
                plan.RoadBounds.yMin <= yard.yMin || plan.BoothPad.yMin <= yard.yMin ||
                plan.CheckpointPosition.x <= plan.ApproachStart.x +
                    CityEastExitPlan.CheckpointApronLength + CityEastExitPlan.StreetGradeBlendLength)
                throw new InvalidOperationException($"The eastern road needs its contiguous north-of-church yards: " +
                    $"yard={yard}, north={north}, real road end={plan.RealRoadEnd}, booth pad={plan.BoothPad}.");
            return plan;
        }

        internal static Rect BoundsFor(CityLayout layout, string areaId)
        {
            Rect result = default;
            bool found = false;
            foreach (CitySurfaceDescriptor surface in layout.Surfaces)
            {
                if (surface.AreaId != areaId) continue;
                // A curved-ground source spans the whole cell so its mesh can
                // subtract the road. That source envelope is not usable yard:
                // using it here would shift the checkpoint onto the street.
                if (layout.RoadGeometry.HasReplannedGround(surface.Cell))
                {
                    foreach (Vector2[] polygon in layout.RoadGeometry.GetGroundPolygons(surface.Cell))
                        Include(CityRoadPolygon.Bounds(polygon));
                }
                else Include(surface.WorldBounds);
            }
            if (!found) throw new InvalidOperationException("Missing eastern yard " + areaId);
            return result;

            void Include(Rect r)
            {
                result = found ? Rect.MinMaxRect(Mathf.Min(result.xMin, r.xMin),
                    Mathf.Min(result.yMin, r.yMin), Mathf.Max(result.xMax, r.xMax),
                    Mathf.Max(result.yMax, r.yMax)) : r;
                found = true;
            }
        }

        // Bypass the eastern grade while constructing its immutable plan.
        internal static float RawGroundTop(CityLayout layout, Vector2 point)
        {
            foreach (CitySurfaceDescriptor surface in layout.Surfaces)
            {
                Rect bounds = surface.WorldBounds;
                if (surface.IsWater || point.x < bounds.xMin - .01f || point.x > bounds.xMax + .01f ||
                    point.y < bounds.yMin - .01f || point.y > bounds.yMax + .01f) continue;
                return CityTerrainSurfacePlan.SampleContinuousDatum(layout.ElevationPlan,
                    surface.Cell, point, surface.DatumY) + CityElevationPlan.GroundTopOffset;
            }
            if (layout.ElevationPlan.TrySampleSurface(point, CitySurfaceRole.RoadTop,
                out float road, out _)) return road;
            throw new InvalidOperationException("Eastern ground sample leaves authored land: " + point);
        }
    }
}
