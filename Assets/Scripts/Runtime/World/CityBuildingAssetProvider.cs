using System;
using System.Collections.Generic;
using UnityEngine;

namespace BarPromenade
{
    [Serializable]
    public sealed class CityBuildingPrefabEntry
    {
        [SerializeField] private string stableId = string.Empty;
        [SerializeField] private CityDistrictKind district;
        [SerializeField] private GameObject prefab;

        public CityBuildingPrefabEntry(
            string configuredStableId,
            CityDistrictKind configuredDistrict,
            GameObject configuredPrefab)
        {
            stableId = configuredStableId ?? string.Empty;
            district = configuredDistrict;
            prefab = configuredPrefab;
        }

        public string StableId => stableId;
        public CityDistrictKind District => district;
        public GameObject Prefab => prefab;
    }

    /// <summary>
    /// Serialized Resources bridge to the passive district massing catalog. Runtime
    /// never loads the FBX directly; wrappers reference its imported meshes.
    /// </summary>
    [CreateAssetMenu(
        fileName = "CityBuildingAssetProvider",
        menuName = "Bar Promenade/City Building Asset Provider")]
    public sealed class CityBuildingAssetProvider : ScriptableObject
    {
        public const string ResourcePath =
            "City/CityBuildingAssetProvider";
        public const string ExpectedDesignId =
            "city_buildings_coastal_v4";
        public const int ExpectedPrototypeCount = 23;
        public const float EntranceClearWidth = 1.4f;
        public const float EntranceClearHeight = 2.4f;
        public const float EntranceDepth = 1.8f;

        private static readonly PrototypeSpec[] ExpectedPrototypes =
        {
            new PrototypeSpec("old-town-prototype-01", CityDistrictKind.OldTown, 14.0f, 13.5f, 13.4f),
            new PrototypeSpec("residential-prototype-01", CityDistrictKind.Residential, 11.602f, 11.602f, 13.4f),
            new PrototypeSpec("industrial-prototype-01", CityDistrictKind.Industrial, 14.0f, 13.5f, 8.6f),
            new PrototypeSpec("nightlife-prototype-01", CityDistrictKind.Nightlife, 12.5f, 12.0f, 15.8f),
            new PrototypeSpec("old-town-prototype-02", CityDistrictKind.OldTown, 15.5f, 11.5f, 15.8f),
            new PrototypeSpec("residential-prototype-02", CityDistrictKind.Residential, 15.5f, 11.5f, 15.8f),
            new PrototypeSpec("industrial-prototype-02", CityDistrictKind.Industrial, 15.5f, 11.5f, 7.8f),
            new PrototypeSpec("nightlife-prototype-02", CityDistrictKind.Nightlife, 15.5f, 11.5f, 12.8f),
            new PrototypeSpec("old-town-prototype-03", CityDistrictKind.OldTown, 15.0f, 14.0f, 12.8f),
            new PrototypeSpec("residential-prototype-03", CityDistrictKind.Residential, 15.0f, 14.0f, 12.8f),
            new PrototypeSpec("industrial-prototype-03", CityDistrictKind.Industrial, 15.0f, 14.0f, 8.4f),
            new PrototypeSpec("nightlife-prototype-03", CityDistrictKind.Nightlife, 15.0f, 14.0f, 15.8f),
            new PrototypeSpec("old-town-prototype-04", CityDistrictKind.OldTown, 15.5f, 11.5f, 15.8f),
            new PrototypeSpec("residential-prototype-04", CityDistrictKind.Residential, 15.5f, 11.5f, 15.8f),
            new PrototypeSpec("industrial-prototype-04", CityDistrictKind.Industrial, 15.5f, 11.5f, 7.8f),
            new PrototypeSpec("nightlife-prototype-04", CityDistrictKind.Nightlife, 15.5f, 11.5f, 12.8f),
            new PrototypeSpec("old-town-prototype-05", CityDistrictKind.OldTown, 10.0f, 6.0f, 10.0f),
            new PrototypeSpec("residential-prototype-05", CityDistrictKind.Residential, 10.0f, 6.0f, 10.0f),
            new PrototypeSpec("industrial-prototype-05", CityDistrictKind.Industrial, 10.0f, 6.0f, 6.0f),
            new PrototypeSpec("nightlife-prototype-05", CityDistrictKind.Nightlife, 10.0f, 6.0f, 10.0f),
            new PrototypeSpec("industrial-prototype-06", CityDistrictKind.Industrial, 14.0f, 13.5f, 8.4f),
            new PrototypeSpec("industrial-prototype-07", CityDistrictKind.Industrial, 14.0f, 13.5f, 6.6f),
            new PrototypeSpec("industrial-prototype-08", CityDistrictKind.Industrial, 15.5f, 11.5f, 7.8f),
        };

        [SerializeField] private CityBuildingPrefabEntry[] entries =
            Array.Empty<CityBuildingPrefabEntry>();
        [SerializeField] private string designId = string.Empty;
        [SerializeField] private string buildSignature = string.Empty;

        public IReadOnlyList<CityBuildingPrefabEntry> Entries => entries;
        public string DesignId => designId;
        public string BuildSignature => buildSignature;

        public bool HasCompletePrefabs
        {
            get
            {
                try
                {
                    ValidateOrThrow();
                    return true;
                }
                catch (InvalidOperationException)
                {
                    return false;
                }
            }
        }

        public static CityBuildingAssetProvider Load()
        {
            return Resources.Load<CityBuildingAssetProvider>(ResourcePath);
        }

        public static CityBuildingAssetProvider LoadOrThrow()
        {
            CityBuildingAssetProvider provider = Load();
            if (provider == null)
            {
                throw new InvalidOperationException(
                    $"Missing City building provider at Resources/" +
                    $"{ResourcePath}.");
            }

            provider.ValidateOrThrow();
            return provider;
        }

        public static string GetExpectedStableId(int index)
        {
            return GetExpectedPrototype(index).StableId;
        }

        public static CityDistrictKind GetExpectedDistrict(int index)
        {
            return GetExpectedPrototype(index).District;
        }

        public static Vector3 GetExpectedEnvelope(int index)
        {
            PrototypeSpec prototype = GetExpectedPrototype(index);
            return new Vector3(
                prototype.FrontageWidth,
                prototype.Height,
                prototype.Depth);
        }

        public static Vector3 GetExpectedEnvelope(
            CityDistrictKind district)
        {
            for (int index = 0; index < ExpectedPrototypes.Length; index++)
            {
                PrototypeSpec prototype = ExpectedPrototypes[index];
                if (prototype.District == district)
                {
                    return new Vector3(
                        prototype.FrontageWidth,
                        prototype.Height,
                        prototype.Depth);
                }
            }

            throw new ArgumentOutOfRangeException(
                nameof(district),
                district,
                "Only ordinary urban districts own prototypes.");
        }

        public static int GetVariantCount(CityDistrictKind district)
        {
            int count = 0;
            for (int index = 0; index < ExpectedPrototypes.Length; index++)
                if (ExpectedPrototypes[index].District == district) count++;
            if (count == 0) throw new ArgumentOutOfRangeException(nameof(district));
            return count;
        }

        // Catalog order is a serialized asset contract: the original twenty
        // indices stay fixed while district-specific additions append at the end.
        public static int GetExpectedVariantIndex(int prototypeIndex)
        {
            CityDistrictKind district = GetExpectedDistrict(prototypeIndex);
            int variant = 0;
            for (int index = 0; index < prototypeIndex; index++)
                if (ExpectedPrototypes[index].District == district) variant++;
            return variant;
        }

        public static CityIndustrialPurpose GetExpectedIndustrialPurpose(int variantIndex)
        {
            if (variantIndex < 0 || variantIndex >= GetVariantCount(CityDistrictKind.Industrial))
                throw new ArgumentOutOfRangeException(nameof(variantIndex));
            return (CityIndustrialPurpose)(variantIndex + 1);
        }

        public static Vector3 GetExpectedEnvelope(CityDistrictKind district, int variantIndex)
        {
            return GetExpectedEnvelope(GetPrototypeIndex(district, variantIndex));
        }

        public static IReadOnlyList<Bounds> GetExpectedCollisionBounds(
            CityDistrictKind district, int variantIndex)
        {
            IReadOnlyList<Bounds> solids = GetMassBounds(district, variantIndex);
            if (district == CityDistrictKind.Residential)
            {
                Vector3 envelope = GetExpectedEnvelope(district, variantIndex);
                float front = envelope.z * .5f - 1.2f;
                foreach (float center in new[] { -envelope.x * .28f, envelope.x * .28f })
                {
                    float x = center - .48f;
                    solids = CutBalconyVolume(solids, Solid(x - .36f, 2.8f, front - .40f, x + .36f, 4.96f, front));
                    solids = CutBalconyVolume(solids, Solid(x - .55f, 2.8f, front - 1.65f, x + 1.65f, 4.96f, front - .40f));
                }
                return solids;
            }
            return district == CityDistrictKind.Industrial
                ? CityIndustrialEntranceGeometry.Cut(solids, variantIndex)
                : solids;
        }

        private static IReadOnlyList<Bounds> CutBalconyVolume(IReadOnlyList<Bounds> solids, Bounds cut)
        {
            // Match the disjoint floor, ceiling, sides, back and front in city_building_parts.py.
            var result = new List<Bounds>(solids.Count + 5);
            foreach (Bounds solid in solids)
            {
                Vector3 low = solid.min, high = solid.max;
                Vector3 a = Vector3.Max(low, cut.min), b = Vector3.Min(high, cut.max);
                if (b.x - a.x < .00001f || b.y - a.y < .00001f || b.z - a.z < .00001f)
                {
                    result.Add(solid);
                    continue;
                }
                Add(low.x, low.y, low.z, high.x, a.y, high.z);
                Add(low.x, b.y, low.z, high.x, high.y, high.z);
                Add(low.x, a.y, low.z, a.x, b.y, high.z);
                Add(b.x, a.y, low.z, high.x, b.y, high.z);
                Add(a.x, a.y, low.z, b.x, b.y, a.z);
                Add(a.x, a.y, b.z, b.x, b.y, high.z);
            }
            return result;

            void Add(float x, float y, float z, float endX, float endY, float endZ)
            {
                if (endX - x > .00001f && endY - y > .00001f && endZ - z > .00001f)
                    result.Add(Solid(x, y, z, endX, endY, endZ));
            }
        }

        private static IReadOnlyList<Bounds> GetMassBounds(CityDistrictKind district, int variantIndex)
        {
            Bounds[] solids = GetSilhouetteBounds(district, variantIndex);
            return district == CityDistrictKind.Residential ? CutEntrance(solids, variantIndex) : solids;
        }

        // The distant shell needs the wings and through passage, without cuts for individual doors.
        internal static Bounds[] GetSilhouetteBounds(CityDistrictKind district, int variantIndex)
        {
            Vector3 envelope = GetExpectedEnvelope(district, variantIndex);
            float halfWidth = envelope.x * .5f;
            float halfDepth = envelope.z * .5f;
            float front = halfDepth - (district == CityDistrictKind.Residential ? 1.2f : 0f);
            float bodyTop = GetExpectedBodyTop(district, variantIndex);
            if (variantIndex == 3)
            {
                float clearance = GetExpectedPassageBounds(district, variantIndex).size.y;
                return new[] { Solid(-halfWidth, 0f, -halfDepth, -1.8f, clearance, front),
                    Solid(1.8f, 0f, -halfDepth, halfWidth, clearance, front),
                    Solid(-halfWidth, clearance, -halfDepth, halfWidth, bodyTop, front) };
            }
            return variantIndex == 2
                ? new[] { Solid(-halfWidth, 0f, 0f, halfWidth, bodyTop, front),
                    Solid(-halfWidth, 0f, -halfDepth, -halfWidth + 5f, bodyTop, 0f) }
                : new[] { Solid(-halfWidth, 0f, -halfDepth, halfWidth, bodyTop, front) };
        }

        public static bool HasExpectedEntrance(CityDistrictKind district) =>
            district == CityDistrictKind.Residential || district == CityDistrictKind.Industrial;

        public static float GetExpectedEntranceDepth(CityDistrictKind district) =>
            district == CityDistrictKind.Industrial ? CityIndustrialEntranceGeometry.Depth : EntranceDepth;

        public static Vector3 GetExpectedEntranceThreshold(CityDistrictKind district, int variantIndex) =>
            district == CityDistrictKind.Industrial
                ? CityIndustrialEntranceGeometry.Threshold(variantIndex)
                : GetExpectedEntranceThreshold(variantIndex);

        public static Vector3 GetExpectedEntranceThreshold(int variantIndex)
        {
            Vector3 envelope = GetExpectedEnvelope(CityDistrictKind.Residential, variantIndex);
            return new Vector3(variantIndex == 3 ? -3.6f : 0f, 0f, envelope.z * .5f - 1.2f);
        }

        public static Vector3 EntranceOutward => Vector3.forward;

        private static IReadOnlyList<Bounds> CutEntrance(IReadOnlyList<Bounds> solids, int variantIndex)
        {
            Vector3 threshold = GetExpectedEntranceThreshold(variantIndex);
            float left = threshold.x - EntranceClearWidth * .5f;
            float right = threshold.x + EntranceClearWidth * .5f;
            float back = threshold.z - EntranceDepth;
            var result = new List<Bounds>(solids.Count + 3);
            foreach (Bounds solid in solids)
            {
                Vector3 low = solid.min, high = solid.max;
                if (high.x <= left || low.x >= right || high.z <= back || low.y >= EntranceClearHeight)
                { result.Add(solid); continue; }
                if (low.x < left) result.Add(Solid(low.x, low.y, low.z, left, high.y, high.z));
                if (high.x > right) result.Add(Solid(right, low.y, low.z, high.x, high.y, high.z));
                float a = Mathf.Max(left, low.x), b = Mathf.Min(right, high.x);
                if (low.z < back) result.Add(Solid(a, low.y, low.z, b, high.y, back));
                result.Add(Solid(a, EntranceClearHeight, back, b, high.y, high.z));
            }
            return result;
        }

        public static int GetExpectedBalconyFloorCount(float height)
        {
            int floors = 0;
            for (int floor = 1; floor <= 4; floor++)
                if (floor * 2.8f + 2.2f < height - 1.2f) floors++;
            return floors;
        }

        public static float GetExpectedBodyTop(CityDistrictKind district, int variantIndex)
        {
            Vector3 envelope = GetExpectedEnvelope(district, variantIndex);
            return envelope.y - (district == CityDistrictKind.Industrial && variantIndex == 0 ? 2f : 1.2f);
        }

        public static Bounds GetExpectedPassageBounds(CityDistrictKind district, int variantIndex)
        {
            Vector3 envelope = GetExpectedEnvelope(district, variantIndex);
            if (variantIndex != 3) return new Bounds();
            float clearance = district == CityDistrictKind.Industrial ? 4.2f : 3.2f;
            float frontRecess = district == CityDistrictKind.Residential ? 1.2f : 0f;
            return new Bounds(new Vector3(0f, clearance * .5f, -frontRecess * .5f),
                new Vector3(3.6f, clearance, envelope.z - frontRecess));
        }

        public static IReadOnlyList<Bounds> GetExpectedGroundCollisionBounds(
            CityDistrictKind district, int variantIndex)
        {
            // Lot allocation, traffic and the map building silhouette use the
            // outer mass. Staff navigation adds the interior as a private spur.
            IReadOnlyList<Bounds> solids = GetMassBounds(district, variantIndex);
            if (variantIndex != 3 && district != CityDistrictKind.Residential) return solids;
            var ground = new List<Bounds>(2);
            for (int index = 0; index < solids.Count; index++)
            {
                // Only floor-seated solids block the walking plane. Bounds
                // centre/extent roundoff must never turn a lintel into a wall.
                if (solids[index].min.y < .1f) ground.Add(solids[index]);
            }
            return ground;
        }

        private static Bounds Solid(float minX, float minY, float minZ,
            float maxX, float maxY, float maxZ)
        {
            var minimum = new Vector3(minX, minY, minZ);
            var maximum = new Vector3(maxX, maxY, maxZ);
            return new Bounds((minimum + maximum) * .5f, maximum - minimum);
        }

        private static int GetPrototypeIndex(CityDistrictKind district, int variantIndex)
        {
            if (variantIndex < 0 || variantIndex >= GetVariantCount(district))
            {
                throw new ArgumentOutOfRangeException(nameof(variantIndex));
            }

            int variant = 0;
            for (int index = 0; index < ExpectedPrototypes.Length; index++)
            {
                if (ExpectedPrototypes[index].District == district)
                {
                    if (variant == variantIndex) return index;
                    variant++;
                }
            }

            throw new ArgumentOutOfRangeException(nameof(district));
        }

        public static bool IsSha256(string value)
        {
            if (string.IsNullOrWhiteSpace(value) || value.Length != 64)
            {
                return false;
            }

            for (int index = 0; index < value.Length; index++)
            {
                char character = value[index];
                bool isHex = character >= '0' && character <= '9' ||
                    character >= 'a' && character <= 'f';
                if (!isHex)
                {
                    return false;
                }
            }

            return true;
        }

        public bool TryGetPrefab(
            CityDistrictKind district,
            out GameObject prefab)
        {
            for (int index = 0; index < entries.Length; index++)
            {
                CityBuildingPrefabEntry entry = entries[index];
                if (entry != null && entry.District == district &&
                    entry.Prefab != null)
                {
                    prefab = entry.Prefab;
                    return true;
                }
            }

            prefab = null;
            return false;
        }

        public GameObject GetPrefabOrThrow(CityDistrictKind district)
        {
            if (!TryGetPrefab(district, out GameObject prefab))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(district),
                    district,
                    "No City building prototype is bound for this district.");
            }

            return prefab;
        }

        public bool TryGetPrefab(CityDistrictKind district, int variantIndex, out GameObject prefab)
        {
            string expectedId = GetExpectedStableId(GetPrototypeIndex(district, variantIndex));
            for (int index = 0; index < entries.Length; index++)
            {
                CityBuildingPrefabEntry entry = entries[index];
                if (entry != null && entry.District == district && entry.Prefab != null &&
                    string.Equals(entry.StableId, expectedId, StringComparison.Ordinal))
                {
                    prefab = entry.Prefab;
                    return true;
                }
            }

            prefab = null;
            return false;
        }

        public GameObject GetPrefabOrThrow(CityDistrictKind district, int variantIndex)
        {
            if (!TryGetPrefab(district, variantIndex, out GameObject prefab))
            {
                throw new InvalidOperationException($"Missing {district} massing variant {variantIndex}.");
            }

            return prefab;
        }

        public void Configure(
            CityBuildingPrefabEntry[] configuredEntries,
            string configuredDesignId,
            string configuredBuildSignature)
        {
            entries = configuredEntries ??
                Array.Empty<CityBuildingPrefabEntry>();
            designId = configuredDesignId ?? string.Empty;
            buildSignature = configuredBuildSignature ?? string.Empty;
        }

        public void ValidateOrThrow()
        {
            if (!string.Equals(
                    designId,
                    ExpectedDesignId,
                    StringComparison.Ordinal) ||
                !IsSha256(buildSignature) ||
                entries == null ||
                entries.Length != ExpectedPrototypeCount)
            {
                throw new InvalidOperationException(
                    "The City building provider source contract is stale.");
            }

            var seenPrefabs = new HashSet<GameObject>();
            for (int index = 0; index < ExpectedPrototypeCount; index++)
            {
                PrototypeSpec expected = ExpectedPrototypes[index];
                CityBuildingPrefabEntry entry = entries[index];
                if (entry == null || entry.Prefab == null ||
                    !string.Equals(
                        entry.StableId,
                        expected.StableId,
                        StringComparison.Ordinal) ||
                    entry.District != expected.District ||
                    !seenPrefabs.Add(entry.Prefab))
                {
                    throw new InvalidOperationException(
                        $"City building provider entry {index} drifted.");
                }

                CityBuildingAssetRegistry registry =
                    entry.Prefab.GetComponent<CityBuildingAssetRegistry>();
                int variantIndex = GetExpectedVariantIndex(index);
                Bounds expectedRoof = CityBuildingPrototypePlacement
                    .GetExpectedRoofAttachmentBounds(expected.District, variantIndex);
                if (registry == null ||
                    !string.Equals(
                        registry.StableId,
                        entry.StableId,
                        StringComparison.Ordinal) ||
                    registry.District != entry.District ||
                    !string.Equals(
                        registry.DesignId,
                        designId,
                        StringComparison.Ordinal) ||
                    !string.Equals(
                        registry.BuildSignature,
                        buildSignature,
                        StringComparison.Ordinal) ||
                    (Vector3.Distance(
                        registry.RoofAttachmentBounds.center,
                        expectedRoof.center) > 0.003f ||
                    Vector3.Distance(
                        registry.RoofAttachmentBounds.size,
                        expectedRoof.size) > 0.003f))
                {
                    throw new InvalidOperationException(
                        $"City building prefab '{entry.StableId}' is stale.");
                }

                registry.ValidateOrThrow();
                IReadOnlyList<Bounds> collision = GetExpectedCollisionBounds(expected.District, variantIndex);
                if (registry.ColliderBounds.Count != collision.Count)
                {
                    throw new InvalidOperationException($"City building '{entry.StableId}' collision count drifted.");
                }

                for (int solid = 0; solid < collision.Count; solid++)
                {
                    if (Vector3.Distance(registry.ColliderBounds[solid].center, collision[solid].center) > .003f ||
                        Vector3.Distance(registry.ColliderBounds[solid].size, collision[solid].size) > .003f)
                    {
                        throw new InvalidOperationException($"City building '{entry.StableId}' collision geometry drifted.");
                    }
                }
            }
        }

        private static PrototypeSpec GetExpectedPrototype(int index)
        {
            if (index < 0 || index >= ExpectedPrototypes.Length)
            {
                throw new ArgumentOutOfRangeException(nameof(index));
            }

            return ExpectedPrototypes[index];
        }

        private readonly struct PrototypeSpec
        {
            public PrototypeSpec(
                string stableId,
                CityDistrictKind district,
                float frontageWidth,
                float depth,
                float height)
            {
                StableId = stableId;
                District = district;
                FrontageWidth = frontageWidth;
                Depth = depth;
                Height = height;
            }

            public string StableId { get; }
            public CityDistrictKind District { get; }
            public float FrontageWidth { get; }
            public float Depth { get; }
            public float Height { get; }
        }
    }
}
