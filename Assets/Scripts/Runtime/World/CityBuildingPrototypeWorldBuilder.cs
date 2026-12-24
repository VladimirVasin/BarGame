using System;
using System.Collections.Generic;
using UnityEngine;

namespace BarPromenade
{
    /// <summary>
    /// Runtime bridge from pure generated lots to the passive Blender
    /// prototype wrappers. The imported wrapper owns visible architecture;
    /// the generated lot remains authoritative for collision and navigation.
    /// </summary>
    internal static class CityBuildingPrototypeWorldBuilder
    {
        public const string PrototypeObjectName =
            "Blender Building Prototype";
        public const string LogicalCollisionObjectName = "Building Mass";
        public const string FoundationObjectName = "Prototype Foundation";

        private const float FoundationOverlap = 0.04f;
        internal const float FoundationHorizontalInset = 0.08f;

        private static CityBuildingAssetProvider provider;

        // Every instance is a copy of one catalog source prefab, so the
        // registry contract is proved on the source once per prefab, not on
        // every lot: the passive-hierarchy walk alone is nine
        // GetComponentsInChildren sweeps, ~1300 per City load when run per lot.
        private static readonly HashSet<GameObject> validatedSources =
            new HashSet<GameObject>();

        public static CityBuildingAssetRegistry BuildCity(
            Transform parent,
            BuildingLot lot,
            int citySeed,
            float logicalFoundationDepth,
            CityLayout layout = null, bool combineFootings = false)
        {
            ValidateBuildArguments(parent, lot, logicalFoundationDepth);
            CityBuildingAssetRegistry registry = InstantiatePrototype(
                parent,
                lot);
            CityBuildingPrototypePose pose =
                CityBuildingPrototypePlacement.ResolveCityPose(
                    lot,
                    registry);
            ApplyPose(registry.transform, pose);
            ApplyAppearance(registry, lot, citySeed, layout);
            CityResidentialFrontages.Build(registry, lot, citySeed, pose, layout);
            AddFacadeRunoff(registry.transform, lot);
            CityFacadeLife.Attach(registry, layout, lot);
            CityWatchKit.Dress(registry,layout,lot);
            CityGroundSurfaceSystem.RegisterFacade(registry, lot, citySeed);
            BuildFoundation(
                parent,
                registry,
                pose,
                lot,
                logicalFoundationDepth,
                FoundationObjectName, combineFootings);
            if (layout != null)
                CityStreetDetail.BindFacade(registry);
            BuildLogicalCollision(
                parent,
                lot,
                logicalFoundationDepth);
            CityCoveredPassageWorld.Build(parent, lot, citySeed, pose);
            return registry;
        }

        public static CityBuildingExteriorFit ClassifyHomeExterior(
            HomeExteriorContextPlan context,
            BuildingLot lot)
        {
            if (context == null)
            {
                throw new ArgumentNullException(nameof(context));
            }

            ValidateOrdinaryLot(lot);
            CityBuildingAssetRegistry registry = GetSourceRegistry(lot);
            CityBuildingPrototypePose cityPose =
                CityBuildingPrototypePlacement.ResolveCityPose(
                    lot,
                    registry);
            Bounds homeBounds = CityBuildingPrototypePlacement
                .ResolveHomeBounds(
                    context.PlayerHome,
                    cityPose,
                    registry.LocalBounds);
            return CityBuildingPrototypePlacement.ClassifyHomeBounds(
                homeBounds);
        }

        public static CityBuildingAssetRegistry BuildHomeExterior(
            Transform parent,
            HomeExteriorContextPlan context,
            BuildingLot lot,
            float foundationDepth)
        {
            if (context == null)
            {
                throw new ArgumentNullException(nameof(context));
            }

            ValidateBuildArguments(parent, lot, foundationDepth);
            CityBuildingAssetRegistry registry = InstantiatePrototype(
                parent,
                lot);
            CityBuildingPrototypePose cityPose =
                CityBuildingPrototypePlacement.ResolveCityPose(
                    lot,
                    registry);
            CityBuildingPrototypePose homePose =
                CityBuildingPrototypePlacement.ResolveHomePose(
                    context.PlayerHome,
                    cityPose);
            ApplyPose(registry.transform, homePose);
            ApplyAppearance(registry, lot, context.Layout.Seed, context.Layout);
            CityResidentialFrontages.Build(registry, lot, context.Layout.Seed, cityPose, context.Layout);
            AddFacadeRunoff(registry.transform, lot);
            CityGroundSurfaceSystem.RegisterFacade(registry, lot, context.Layout.Seed);
            CityFacadeLife.Attach(registry, context.Layout, lot);
            CityMetalWorkshop.Build(context.Layout, lot, registry);
            CityFishCannerySign.BuildClock(context.Layout, lot, registry);
            BuildFoundation(
                parent,
                registry,
                homePose,
                lot,
                foundationDepth,
                "Exterior " + FoundationObjectName);
            CityCoveredPassageWorld.Build(parent, lot, context.Layout.Seed, homePose);
            return registry;
        }

        private static void AddFacadeRunoff(Transform model, BuildingLot lot)
        {
            // Lower cap of the two rainwater runs on the prototype's front elevation.
            Vector3 envelope = CityBuildingAssetProvider.GetExpectedEnvelope(lot.District, lot.BuildingVariant);
            float x = envelope.x * .5f - .18f;
            float front = envelope.z * .5f - (lot.District == CityDistrictKind.Residential ? 1.2f : 0f);
            var outward = new Vector3(0f, -1f, .17f);
            CityRainRunoffSite.AddLocalOutlet(model, new Vector3(-x, .197f, front + .039f), outward, .027f);
            CityRainRunoffSite.AddLocalOutlet(model, new Vector3(x, .197f, front + .039f), outward, .027f);
        }

        private static CityBuildingAssetRegistry InstantiatePrototype(
            Transform parent,
            BuildingLot lot)
        {
            GameObject source = Provider.GetPrefabOrThrow(lot.District, lot.BuildingVariant);
            ValidateSourceOnce(source, lot.District);
            GameObject instance = UnityEngine.Object.Instantiate(
                source,
                parent,
                false);
            instance.name = PrototypeObjectName;
            CityBuildingAssetRegistry registry =
                instance.GetComponent<CityBuildingAssetRegistry>();
            if (registry == null)
            {
                throw new InvalidOperationException(
                    $"City building prefab for {lot.District} lost its " +
                    "registry.");
            }

            return registry;
        }

        internal static CityBuildingAssetRegistry GetSourceRegistry(
            BuildingLot lot)
        {
            return GetSourceRegistry(
                Provider.GetPrefabOrThrow(lot.District, lot.BuildingVariant),
                lot.District);
        }

        private static CityBuildingAssetRegistry GetSourceRegistry(
            GameObject source,
            CityDistrictKind district)
        {
            CityBuildingAssetRegistry registry =
                source.GetComponent<CityBuildingAssetRegistry>();
            if (registry == null)
            {
                throw new InvalidOperationException(
                    $"City building prefab for {district} lost its " +
                    "registry.");
            }

            return registry;
        }

        private static void ValidateSourceOnce(
            GameObject source,
            CityDistrictKind district)
        {
            if (validatedSources.Contains(source))
            {
                return;
            }

            // A failed source stays out of the set so a later build reports
            // the same fault instead of trusting a prefab that never passed.
            GetSourceRegistry(source, district).ValidateOrThrow();
            validatedSources.Add(source);
        }

        private static CityBuildingAssetProvider Provider
        {
            get
            {
                if (provider == null)
                {
                    provider = CityBuildingAssetProvider.LoadOrThrow();
                }

                return provider;
            }
        }

        private static void ApplyPose(
            Transform target,
            CityBuildingPrototypePose pose)
        {
            target.localPosition = pose.Position;
            target.localRotation = pose.Rotation;
            target.localScale = Vector3.one;
        }

        internal static void ApplyAppearance(
            CityBuildingAssetRegistry registry,
            BuildingLot lot,
            int citySeed, CityLayout layout = null)
        {
            Color facade = CityExteriorAppearance
                .CreateNightFacadeColor(lot);
            // Both columns share one wall plane and repeat at the same pitch.
            // Read the last actual slab so shorter houses never shade an empty bay.
            Vector4 decks = default;
            for (int i = 0; i < registry.BalconySlots.Count; i++)
            {
                Vector3 underside = registry.BalconySlots[i].LocalDeckBounds.min;
                if (underside.y > decks.y) decks = new Vector4(underside.z, underside.y, 0, 0);
            }
            Vector4 finish = default;
            if (lot.District is CityDistrictKind.Residential or CityDistrictKind.Industrial)
            {
                var plan = CityDistrictPresentationPlanner.Create(citySeed, lot.Cell.x, lot.Cell.y, lot.District);
                finish = new Vector4(registry.FrontageWidth * .5f, (plan.Wear.VariationKey % 4093) / 4093f,
                    (plan.Frontage.VariationKey % 4093) / 4093f, 0f);
            }
            int family = -1;
            if (ResidentialAddress.Applies(lot))
            {
                var address = new ResidentialAddress(lot, citySeed);
                facade = address.Tint(facade);
                if (CityResidentialBank.Applies(layout, lot))
                {
                    family = address.Family;
                    facade *= CityResidentialBank.Area(lot.Cell) switch
                    {
                        CityResidentialBank.Zone.North => new Color(.91f,1.06f,1.15f),
                        CityResidentialBank.Zone.Terraces => new Color(1.03f,1.06f,.95f),
                        CityResidentialBank.Zone.Market => new Color(1.11f,1.025f,.92f),
                        _ => new Color(.91f,.955f,.95f)
                    };
                }
            }
            else if (lot.HasFunctionalIndustrialPurpose) facade = CityIndustrialPlan.Tint(lot, facade);
            for (int index = 0; index < registry.Parts.Count; index++)
            {
                CityBuildingPartBinding binding = registry.Parts[index];
                if (binding.Role == CityBuildingMeshRole.WindowGlass)
                {
                    continue;
                }
                if (binding.Role == CityBuildingMeshRole.TaskLightLens)
                {
                    // A lamp's visible lens belongs to the shared electric
                    // glow owner, while its housing keeps the physical steel
                    // response. One material and property block retain the
                    // always-burning daylight floor without per-lot materials.
                    Renderer lens = binding.Renderer;
                    lens.sharedMaterial = CityNightResources.EmissiveMaterial;
                    lens.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    lens.receiveShadows = false;
                    lens.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
                    lens.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
                    Color litColor = CityNightAtmosphere.GetIndustrialTaskLightColor(lot.IndustrialPurpose) * 3f;
                    litColor.a = 1f;
                    CityNightGlowRegistry.Register(lens, litColor);
                    continue;
                }

                if (!CityBuildingSurfaceAppearance.TryResolveSurface(
                        lot.District,
                        binding.SurfaceKind,
                        out CityBuildingSurfaceKind surface))
                {
                    throw new InvalidOperationException(
                        $"City building '{registry.StableId}' has " +
                        $"unsupported surface '{binding.SurfaceKind}'.");
                }

                if (finish.x > 0f)
                {
                    float kind = binding.Role switch
                    {
                        CityBuildingMeshRole.FacadePrimary => 1,
                        CityBuildingMeshRole.Plinth => 2,
                        CityBuildingMeshRole.WindowFrame => 3,
                        CityBuildingMeshRole.EquipmentSteel or CityBuildingMeshRole.Metal => 4,
                        CityBuildingMeshRole.FacadeSecondary => 5,
                        _ => 0
                    };
                    finish.w = lot.District == CityDistrictKind.Industrial ? -kind : kind;
                    if (family >= 0 && kind == 1) finish.w += .1f * (family + 1);
                }
                CityBuildingSurfaceAppearance.Apply(
                    binding.Renderer,
                    lot.District,
                    surface,
                    ResolveSurfaceTint(surface, facade),
                    lot.IndustrialPurpose, finish, decks);
            }

            CityBuildingWindowSlotAppearance.Apply(
                GetRenderer(registry, CityBuildingMeshRole.WindowGlass),
                registry,
                lot,
                citySeed);
        }

        private static Color ResolveSurfaceTint(
            CityBuildingSurfaceKind surface,
            Color facade)
        {
            switch (surface)
            {
                case CityBuildingSurfaceKind.FacadePrimary:
                case CityBuildingSurfaceKind.Plinth:
                    return facade;
                case CityBuildingSurfaceKind.FacadeSecondary:
                    return Color.Lerp(facade, Color.white, 0.22f);
                case CityBuildingSurfaceKind.Roof:
                    return CityExteriorAppearance.Darken(facade, 0.065f);
                case CityBuildingSurfaceKind.Metal:
                    return CityExteriorAppearance.Darken(facade, 0.20f);
                case CityBuildingSurfaceKind.WindowFrame:
                    return new Color(0.055f, 0.065f, 0.067f);
                case CityBuildingSurfaceKind.CargoTimber:
                case CityBuildingSurfaceKind.EquipmentConcrete:
                case CityBuildingSurfaceKind.EquipmentSteel:
                    return Color.white;
                default:
                    throw new ArgumentOutOfRangeException(
                        nameof(surface),
                        surface,
                        null);
            }
        }

        private static Renderer GetRenderer(
            CityBuildingAssetRegistry registry,
            CityBuildingMeshRole role)
        {
            if (!registry.TryGetRenderer(role, out Renderer renderer))
            {
                throw new InvalidOperationException(
                    $"City building '{registry.StableId}' lost its {role} " +
                    "renderer.");
            }

            return renderer;
        }

        private static void BuildFoundation(
            Transform parent,
            CityBuildingAssetRegistry registry,
            CityBuildingPrototypePose pose,
            BuildingLot lot,
            float foundationDepth,
            string name, bool combineFootings = false)
        {
            // The player's surveyed shell is a solid 13 x 12 m body with a
            // contextual exterior door. Ordinary apartment wings and their
            // recessed entrance probes belong only to their own prototype.
            if (!lot.IsPlayerHome && (lot.BuildingVariant > 0 || CityBuildingAssetProvider.HasExpectedEntrance(lot.District)))
            {
                // Lowland plinths share one finish per lot. Keep the individual
                // boxes for the ridge's profiled joints and Home's cutaway.
                List<Bounds> boxes = combineFootings && registry.ColliderBounds.Count > 1
                    ? new List<Bounds>(registry.ColliderBounds.Count) : null;
                for (int index = 0; index < registry.ColliderBounds.Count; index++)
                {
                    Bounds solid = registry.ColliderBounds[index];
                    if (solid.min.y >= .1f) continue;
                    Bounds box = FoundationBounds(solid, foundationDepth);
                    if (boxes != null) boxes.Add(box);
                    else BuildFooting(parent, lot, box, pose, name + " " + index);
                }
                if (boxes?.Count == 1)
                {
                    BuildFooting(parent, lot, boxes[0], pose, name);
                }
                else if (boxes != null && boxes.Count > 1)
                {
                    Color facade = CityExteriorAppearance.CreateNightFacadeColor(lot);
                    var footing = RuntimePrimitiveFactory.CreateCombinedBoxes(name, parent, boxes, facade,
                        RuntimePrimitiveFactory.DefaultMaterial, false, keepReadable: true);
                    footing.transform.SetLocalPositionAndRotation(pose.Position, pose.Rotation);
                    CityBuildingSurfaceAppearance.Apply(footing.GetComponent<Renderer>(), lot.District,
                        CityBuildingSurfaceKind.Plinth, facade, lot.IndustrialPurpose);
                }
                return;
            }
            BuildFooting(parent, lot, FoundationBounds(registry.LocalBounds, foundationDepth), pose, name);
        }

        private static Bounds FoundationBounds(Bounds visibleBounds, float foundationDepth)
        {
            float top = visibleBounds.min.y + FoundationOverlap;
            float bottom = visibleBounds.min.y - foundationDepth;
            return new Bounds(new Vector3(visibleBounds.center.x, (bottom + top) * .5f, visibleBounds.center.z),
                new Vector3(Mathf.Max(.1f, visibleBounds.size.x - 2f * FoundationHorizontalInset), top - bottom,
                    Mathf.Max(.1f, visibleBounds.size.z - 2f * FoundationHorizontalInset)));
        }

        private static void BuildFooting(Transform parent, BuildingLot lot, Bounds box,
            CityBuildingPrototypePose pose, string name)
        {
            Color facade = CityExteriorAppearance
                .CreateNightFacadeColor(lot);
            GameObject foundation = RuntimePrimitiveFactory.CreateBox(
                name,
                parent,
                pose.TransformPoint(box.center),
                box.size,
                facade,
                RuntimePrimitiveFactory.DefaultMaterial,
                false);
            foundation.transform.localRotation = pose.Rotation;
            CityBuildingSurfaceAppearance.Apply(
                foundation.GetComponent<Renderer>(),
                lot.District,
                CityBuildingSurfaceKind.Plinth,
                facade,
                lot.IndustrialPurpose);
        }

        internal static void BuildLogicalCollision(
            Transform parent,
            BuildingLot lot,
            float foundationDepth)
        {
            if (lot.IsOrdinaryBuilding && (lot.BuildingVariant > 0 || CityBuildingAssetProvider.HasExpectedEntrance(lot.District)))
            {
                CityBuildingPrototypePose pose =
                    CityBuildingPrototypePlacement.ResolveExpectedCityPose(lot);
                IReadOnlyList<Bounds> solids = CityBuildingAssetProvider
                    .GetExpectedCollisionBounds(lot.District, lot.BuildingVariant);
                for (int index = 0; index < solids.Count; index++)
                {
                    float extension = solids[index].min.y >= .1f
                        ? 0f : foundationDepth;
                    var part = new GameObject(LogicalCollisionObjectName + " " + index);
                    part.transform.SetParent(parent, false);
                    part.transform.localPosition = pose.TransformPoint(
                        solids[index].center - Vector3.up * extension * 0.5f);
                    part.transform.localRotation = pose.Rotation;
                    BoxCollider body = part.AddComponent<BoxCollider>();
                    body.size = solids[index].size + Vector3.up * extension;
                }
                if (lot.District == CityDistrictKind.Residential)
                {
                    Vector3 threshold = CityBuildingAssetProvider.GetExpectedEntranceThreshold(lot.BuildingVariant);
                    const float floorThickness = .12f;
                    var floor = new GameObject("Residential Vestibule Floor");
                    floor.transform.SetParent(parent, false);
                    floor.transform.localPosition = pose.TransformPoint(threshold -
                        Vector3.forward * CityBuildingAssetProvider.EntranceDepth * .5f - Vector3.up * floorThickness * .5f);
                    floor.transform.localRotation = pose.Rotation;
                    floor.AddComponent<BoxCollider>().size = new Vector3(CityBuildingAssetProvider.EntranceClearWidth,
                        floorThickness, CityBuildingAssetProvider.EntranceDepth);
                    FootstepGround.Stamp(floor, FootstepGroundKind.Stone);
                }
                if (lot.District == CityDistrictKind.Industrial)
                {
                    Vector3 threshold = CityIndustrialEntranceGeometry.Threshold(lot.BuildingVariant);
                    for (int section = 0; section < 2; section++)
                    {
                        Rect floorBounds = CityIndustrialEntranceGeometry.Floor(threshold, section);
                        const float thickness = .12f;
                        var floor = new GameObject("Industrial Vestibule Floor " + section);
                        floor.transform.SetParent(parent, false);
                        floor.transform.localPosition = pose.TransformPoint(new Vector3(
                            floorBounds.center.x, -thickness * .5f, floorBounds.center.y));
                        floor.transform.localRotation = pose.Rotation;
                        floor.AddComponent<BoxCollider>().size = new Vector3(floorBounds.width, thickness, floorBounds.height);
                        FootstepGround.Stamp(floor, FootstepGroundKind.Stone);
                    }
                }
                return;
            }
            var collisionObject = new GameObject(
                LogicalCollisionObjectName);
            Transform collision = collisionObject.transform;
            collision.SetParent(parent, false);
            collision.localPosition = lot.Center +
                Vector3.up *
                (lot.Height * 0.5f +
                 CityFacadeGrid.MassBaseElevation -
                 foundationDepth * 0.5f);
            BoxCollider collider = collisionObject.AddComponent<BoxCollider>();
            if (lot.HasFacadeRotation)
            {
                collision.localRotation = lot.FacadeRotation;
                collider.size = new Vector3(
                    lot.FrontageDirection.x != 0 ? lot.Size.y : lot.Size.x,
                    lot.Height + foundationDepth,
                    lot.FrontageDirection.x != 0 ? lot.Size.x : lot.Size.y);
            }
            else collider.size = new Vector3(lot.Size.x,
                lot.Height + foundationDepth, lot.Size.y);
        }

        private static void ValidateBuildArguments(
            Transform parent,
            BuildingLot lot,
            float foundationDepth)
        {
            if (parent == null)
            {
                throw new ArgumentNullException(nameof(parent));
            }

            ValidateOrdinaryLot(lot);
            if (foundationDepth <= 0f ||
                float.IsNaN(foundationDepth) ||
                float.IsInfinity(foundationDepth))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(foundationDepth));
            }
        }

        private static void ValidateOrdinaryLot(BuildingLot lot)
        {
            if (lot == null || !lot.IsOrdinaryBuilding)
            {
                throw new ArgumentException(
                    "Blender district prototypes only replace ordinary " +
                    "City buildings.",
                    nameof(lot));
            }
        }

        [RuntimeInitializeOnLoadMethod(
            RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetCachedResources()
        {
            provider = null;
            validatedSources.Clear();
        }
    }
}
