using System.Collections.Generic;
using UnityEngine;

namespace BarPromenade
{
    /// <summary>Cross-sections of the dry catchment below the cemetery's southern fence.</summary>
    public sealed class CityCemeteryRavinePlan
    {
        // Put samples on the shoulders and in the bed: even a narrow silt deposit
        // stays on the actual terrain when the swale turns behind the opposite bank.
        internal const int Rows = 34;
        private const float Pitch = 2f;
        private readonly CityLayout layout;
        private readonly CitySurfaceDescriptor yard;
        private readonly float cemeteryTop, cemeteryWest, cemeteryEast, cemeterySouth;
        private readonly bool hasInlandWall;
        private readonly float west, east, south;
        private readonly float[] columns;
        private readonly CityHillsideStreetRoute adjoiningHill;
        private readonly Rect hillBounds;

        public IReadOnlyList<Vector2> Outline { get; }
        public IReadOnlyList<Vector2> Channel { get; }
        internal int Columns => columns.Length;

        public static CityCemeteryRavinePlan Create(CityLayout layout)
        {
            if (layout == null || !layout.SpatialPlan.IsCompactCoastal) return null;
            CitySurfaceDescriptor yard = default;
            Rect cemetery = default;
            float top = 0f;
            foreach (CitySurfaceDescriptor surface in layout.Surfaces)
            {
                Rect bounds = surface.WorldBounds;
                if (surface.AreaId == CityMountainBoundaryDefinition.SouthEastAreaId &&
                    surface.Kind == CitySurfaceKind.OpenGround &&
                    (yard.WorldBounds.width == 0f || bounds.xMax > yard.WorldBounds.xMax))
                    yard = surface;
                if (surface.Kind != CitySurfaceKind.CemeteryGround) continue;
                cemetery = cemetery.width == 0f ? bounds : Rect.MinMaxRect(
                    Mathf.Min(cemetery.xMin, bounds.xMin), Mathf.Min(cemetery.yMin, bounds.yMin),
                    Mathf.Max(cemetery.xMax, bounds.xMax), Mathf.Max(cemetery.yMax, bounds.yMax));
                top = surface.PhysicalTopY;
            }
            return cemetery.width > 0f && yard.WorldBounds.width > 0f
                ? new CityCemeteryRavinePlan(layout, yard, cemetery, top) : null;
        }

        private CityCemeteryRavinePlan(CityLayout layout, CitySurfaceDescriptor yard, Rect cemetery, float top)
        {
            this.layout = layout;
            this.yard = yard;
            cemeteryTop = top;
            cemeteryWest = cemetery.xMin;
            cemeteryEast = cemetery.xMax;
            cemeterySouth = cemetery.yMin;
            hasInlandWall = layout.BlueprintId == CityBlueprintCatalog.DefaultBlueprintId;
            foreach (var route in CityHillsideStreetPlan.ForLayout(layout).Routes)
            {
                if (route.Bank != CityTerraceTransportBank.East) continue;
                adjoiningHill = route;
                hillBounds = CityHillsideNeighborhoodPlan.TerrainBounds(route);
                break;
            }
            west = yard.WorldBounds.xMax;
            east = cemeteryEast + RuntimeSceneSetup.CityFarClipPlane;
            south = cemeterySouth - RuntimeSceneSetup.CityFarClipPlane;
            var xs = new SortedSet<float> { west - 5f, west - 2f, west, east, cemetery.xMin, cemeteryEast };
            for (float x = west + Pitch; x < east; x += Pitch) xs.Add(x);
            columns = new float[xs.Count];
            xs.CopyTo(columns);
            var outline = new List<Vector2> { new(columns[0], south), new(east, south) };
            var channel = new List<Vector2>(columns.Length);
            for (int i = columns.Length - 1; i >= 0; i--)
            {
                float x = columns[i];
                outline.Add(new Vector2(x, NorthZ(x)));
            }
            foreach (float x in columns)
                if (!hasInlandWall || x <= cemeteryEast - 16f)
                    channel.Add(new Vector2(x, ChannelZ(x)));
            Outline = outline.AsReadOnly();
            Channel = channel.AsReadOnly();
        }

        private float NorthZ(float x) => cemeterySouth + .24f +
            34f * Mathf.SmoothStep(0f, 1f, (x - cemeteryEast) / 28f);

        private float ChannelZ(float x)
        {
            float reach = x - west;
            return cemeterySouth - 8f - .21f * reach - 2.25f * Mathf.Sin(reach * .09f);
        }

        internal float SiltDistance(Vector2 p) =>
            Mathf.Abs(p.y - ChannelZ(p.x)) - (.32f + .12f * Mathf.Sin((p.x - west) * .42f)) +
            1.4f * (1f - Mathf.SmoothStep(0f, 1f, (p.x - west) / 3f)) +
            (hasInlandWall ? 1.4f * Mathf.SmoothStep(0f, 1f, (p.x - cemeteryEast + 19f) / 5f) : 0f);

        internal float CemeterySoilDistance(Vector2 p) =>
            Mathf.Max(cemeterySouth - p.y, Mathf.Max(cemeteryWest - p.x, p.x - cemeteryEast));

        internal Vector2 SectionPoint(int column, int row)
        {
            float x = columns[column];
            float bed = ChannelZ(x);
            float north = NorthZ(x);
            float z = row switch
            {
                0 => north,
                1 => Mathf.Lerp(north, bed, .16f),
                2 => Mathf.Lerp(yard.WorldBounds.yMax, Mathf.Lerp(north, bed, .50f), Mathf.Clamp01((x - west) / 4f)),
                3 => Mathf.Lerp(north, bed + 1.4f, .85f),
                4 => bed + 1.4f, 5 => bed + .66f, 6 => bed, 7 => bed - .66f,
                8 => bed - 1.5f,
                9 => Mathf.Lerp(yard.WorldBounds.yMin, bed - 3.5f, Mathf.Clamp01((x - west) / 4f)),
                10 => bed - 6.5f, 11 => bed - 10f,
                _ => Mathf.Lerp(bed - 10f, south, (row - 11f) / (Rows - 12f))
            };
            return new Vector2(x, z);
        }

        public float SampleTop(Vector2 point)
        {
            float x = point.x, z = point.y, reach = x - west;
            float bed = ChannelZ(x);
            float floor = cemeteryTop - 2.25f - 1.65f * Mathf.Clamp01(reach / 62f);
            float cross = z - bed;
            float farBank = Mathf.SmoothStep(0f, 1f, -cross / 13f);
            float undulation = Mathf.Sin(reach * .16f + cross * .07f) + .45f * Mathf.Cos(reach * .31f);
            float height = cross >= 0f
                ? Mathf.Lerp(floor, cemeteryTop - .035f, Mathf.SmoothStep(0f, 1f, cross / (NorthZ(x) - bed)))
                : floor + farBank * (5.5f + 1.7f * undulation);
            // Beyond the fence the surveyed street benches already gain nearly
            // ten metres. Carry that elevation sideways into a broad, turning
            // earth shoulder; the receding bedrock only breaks its outer skin.
            if (adjoiningHill != null && z < hillBounds.yMax && x < hillBounds.xMax + 82f)
            {
                float inland = hillBounds.yMax - z;
                float foot = CityHillsideNeighborhoodPlan.SampleBank(layout, adjoiningHill,
                    new Vector2(Mathf.Min(x, hillBounds.xMax), z));
                float outside = x - hillBounds.xMax;
                float reachAcross = 61f + 8f * Mathf.Sin(inland * .046f);
                float bankWeight = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Max(0f, outside) / reachAcross);
                float spine = 9.5f + 3.5f * Mathf.Sin(inland * .068f - .42f);
                float fromSpine = (outside - spine) / 12f;
                float width = Mathf.Exp(-.52f * fromSpine * fromSpine);
                float rise = .70f + 12.5f * Mathf.Pow(Mathf.Clamp01(inland / 100f), 1.55f);
                float shoulder = foot + width * rise * Mathf.SmoothStep(0f, 1f, outside / 4f);
                shoulder += .22f * Mathf.Sin(inland * .13f + outside * .17f) * Mathf.Clamp01(outside / 5f);
                float fit = farBank * Mathf.SmoothStep(0f, 1f, inland / 3f) * bankWeight;
                height = Mathf.Lerp(height, shoulder, fit);
                if (outside <= 0f) height = Mathf.Min(height, foot - .18f);
            }
            // Raise the channel's eastern head into a spur. Its near lip meets
            // cemetery soil at grade, then overtakes the level concrete and
            // wire. Keep the old drainage and distant hill outside the spur.
            float depth = cemeterySouth - z;
            if (hasInlandWall && depth > 0f && depth < 78f)
            {
                float across = x - cemeteryEast;
                float crest = 3f * Mathf.Sin(depth * .12f) - 5f;
                float width = 21f + 6f * Mathf.Sin(depth * .053f);
                float weight = (1f - Mathf.SmoothStep(0f, 1f,
                    (Mathf.Abs(across - crest) - 5f) / width)) *
                    (1f - Mathf.SmoothStep(0f, 1f, (depth - 40f) / 38f));
                float rise = Mathf.SmoothStep(0f, 1f, depth / 32f);
                float shoulder = cemeteryTop - .035f + rise * (16f + 1.6f * undulation);
                height = Mathf.Lerp(height, Mathf.Max(height, shoulder), weight);
            }
            // The lower service strip owns its surveyed east edge. Under the
            // intersection the soil runs just beneath the fixed pavement deck.
            float yardBlend = Mathf.Clamp01(1f - reach / 5f);
            Rect bounds = yard.WorldBounds;
            if (yardBlend > 0f && z >= bounds.yMin && z <= bounds.yMax)
            {
                var seam = new Vector2(Mathf.Min(x, bounds.xMax), z);
                float contact = CityTerrainSurfacePlan.SampleTop(layout, yard, seam);
                height = Mathf.Lerp(height, contact, yardBlend);
            }
            if (reach <= layout.RoadWidth * .5f && z >= bounds.yMax &&
                CityStreetSupportPlan.ForLayout(layout).TrySampleTop(point, out float paving, out _))
                height = Mathf.Min(height, paving - .075f);
            // A short buried margin closes the oblique sightline along the
            // yard slab. Only the outward, visible join reaches its exact top.
            return height - .30f * Mathf.Clamp01(-reach / 1.25f);
        }
    }
}
