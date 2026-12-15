using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace BarPromenade
{
    /// <summary>
    /// Materialises the church-yard plan exclusively from Blender-authored
    /// City misc and garden meshes. The ground builder owns continuous grass;
    /// paths, furniture and planting use imported presentation.
    /// </summary>
    public static class CityChurchCourtyardWorldBuilder
    {
        public const string RootName = "Church Courtyard";
        public const float SurfaceTopAboveGround = 0.012f;
        public const float AuthoredSurfaceHeight = 0.04f;

        private static readonly Color Stone =
            new Color(0.40f, 0.39f, 0.35f);
        private static readonly Color Gravel =
            new Color(0.37f, 0.34f, 0.29f);
        private static readonly Color Lawn =
            new Color(0.20f, 0.29f, 0.18f);
        private static readonly Color Foliage =
            new Color(0.14f, 0.30f, 0.16f);
        private static readonly Color Bark =
            new Color(0.22f, 0.14f, 0.08f);
        private static readonly Color Timber =
            new Color(0.35f, 0.22f, 0.12f);
        private static readonly Color Iron =
            new Color(0.16f, 0.17f, 0.15f);
        private static readonly Color BedStone =
            new Color(0.42f, 0.42f, 0.38f);
        private static readonly Color Flowers =
            new Color(0.48f, 0.22f, 0.24f);

        public static GameObject Build(
            Transform parent,
            CityChurchCourtyardPlan plan)
        {
            if (parent == null)
            {
                throw new ArgumentNullException(nameof(parent));
            }

            if (plan == null)
            {
                return null;
            }

            CityMiscAssetProvider provider =
                CityMiscAssetProvider.LoadOrThrow();
            Transform root = new GameObject(RootName).transform;
            root.SetParent(parent, false);

            int styleCount = (int)BatchStyle.Flowers + 1;
            var batches = new List<RuntimeMeshPlacement>[styleCount];
            for (int index = 0; index < styleCount; index++)
            {
                batches[index] = new List<RuntimeMeshPlacement>();
            }

            IReadOnlyList<CityChurchCourtyardSurfaceDescriptor> visibleSurfaces =
                CreateVisibleSurfaces(plan);
            for (int index = 0; index < visibleSurfaces.Count; index++)
            {
                AppendSurface(provider, plan, visibleSurfaces[index], batches);
            }

            for (int index = 0; index < plan.Fixtures.Count; index++)
            {
                if ((int)plan.Fixtures[index].Kind <= (int)CityChurchCourtyardFixtureKind.Tree &&
                    plan.Fixtures[index].Kind != CityChurchCourtyardFixtureKind.Bench)
                    AppendFixture(provider, plan.Fixtures[index], batches);
            }

            for (int index = 0; index < styleCount; index++)
            {
                List<RuntimeMeshPlacement> placements = batches[index];
                if (placements.Count == 0)
                {
                    continue;
                }

                BatchStyle style = (BatchStyle)index;
                Color color = ResolveColor(style);
                GameObject batch = RuntimePrimitiveFactory.CreateCombinedMeshes(
                    $"Church Courtyard {style}",
                    root,
                    placements,
                    color,
                    false,
                    ResolveTileSize(style),
                    ResolveUvMode(style),
                    keepReadable: style == BatchStyle.Stone ||
                        style == BatchStyle.Gravel || style == BatchStyle.Lawn);
                ApplyAppearance(batch.GetComponent<Renderer>(), style, color);
                if (style == BatchStyle.Stone || style == BatchStyle.Gravel ||
                    style == BatchStyle.Lawn)
                {
                    FootstepGround.Stamp(batch, style == BatchStyle.Lawn
                        ? FootstepGroundKind.Grass : FootstepGroundKind.Stone);
                    CityGroundSurfaceSystem.Register(batch, 40, paint: true);
                }
            }

            BuildGardenModels(root, plan);
            BuildCollision(root, plan);
            AddPavingFootsteps(root, plan);
            return root.gameObject;
        }

        /// <summary>
        /// The paving is render-only over the continuous lawn collider, so
        /// a boot on the flags would hear grass: every non-lawn surface is
        /// a stone footstep overlay at the ground top.
        /// </summary>
        private static void AddPavingFootsteps(
            Transform root,
            CityChurchCourtyardPlan plan)
        {
            var paving = new List<RuntimeOrientedBox>();
            foreach (CityChurchCourtyardSurfaceDescriptor surface in plan.Surfaces)
            {
                if (surface.Kind == CityChurchCourtyardSurfaceKind.Lawn)
                {
                    continue;
                }

                Rect bounds = surface.Bounds;
                paving.Add(new RuntimeOrientedBox(
                    new Vector3(
                        bounds.center.x,
                        plan.GroundTopY,
                        bounds.center.y),
                    Quaternion.identity,
                    new Vector3(bounds.width, 0.024f, bounds.height)));
            }

            if (paving.Count > 0)
            {
                root.gameObject.AddComponent<FootstepGroundOverlay>()
                    .Initialize(FootstepGroundKind.Stone, paving);
            }
        }

        /// <summary>
        /// The plan's route strips and furniture pads may overlap to keep their
        /// navigation and reservation bounds connected. Presentation gives each
        /// square metre to the first surface so their coplanar tops never fight.
        /// The separate door threshold owns its footprint before the paving;
        /// grass already belongs to the continuous ground mesh.
        /// </summary>
        internal static IReadOnlyList<CityChurchCourtyardSurfaceDescriptor>
            CreateVisibleSurfaces(CityChurchCourtyardPlan plan)
        {
            if (plan == null)
            {
                throw new ArgumentNullException(nameof(plan));
            }

            var visible = new List<CityChurchCourtyardSurfaceDescriptor>();
            var door = new Vector3(
                plan.ForecourtBounds.xMax,
                plan.GroundTopY,
                plan.ForecourtBounds.center.y);
            var occupied = new List<Rect>
            {
                CityChurchWorldBuilder.GetDoorThresholdBounds(door)
            };
            for (int surfaceIndex = 0;
                 surfaceIndex < plan.Surfaces.Count;
                 surfaceIndex++)
            {
                CityChurchCourtyardSurfaceDescriptor surface =
                    plan.Surfaces[surfaceIndex];
                if (surface.Kind == CityChurchCourtyardSurfaceKind.Lawn)
                {
                    continue;
                }

                var patches = new List<Rect> { surface.Bounds };
                for (int cutIndex = 0;
                     cutIndex < occupied.Count && patches.Count > 0;
                     cutIndex++)
                {
                    CityTerrainSurfaceWorldBuilder.SubtractFromPatches(
                        patches, occupied[cutIndex], surface.Bounds);
                }

                for (int patchIndex = 0; patchIndex < patches.Count; patchIndex++)
                {
                    visible.Add(new CityChurchCourtyardSurfaceDescriptor(
                        surface.Id,
                        surface.Kind,
                        patches[patchIndex],
                        surface.ReservesPassage));
                }

                occupied.Add(surface.Bounds);
            }

            return visible;
        }

        private static void BuildGardenModels(Transform root, CityChurchCourtyardPlan plan)
        {
            ChurchGardenModelProvider provider = ChurchGardenModelProvider.Load();
            for (int i = 0; i < plan.Fixtures.Count; i++)
            {
                CityChurchCourtyardFixtureDescriptor fixture = plan.Fixtures[i];
                if ((int)fixture.Kind <= (int)CityChurchCourtyardFixtureKind.Tree &&
                    fixture.Kind != CityChurchCourtyardFixtureKind.Bench) continue;
                ChurchGardenAssetKind kind;
                switch (fixture.Kind)
                {
                    case CityChurchCourtyardFixtureKind.Bench:
                        kind = ChurchGardenAssetKind.Bench; break;
                    case CityChurchCourtyardFixtureKind.Fountain:
                        kind = ChurchGardenAssetKind.FountainStone; break;
                    case CityChurchCourtyardFixtureKind.Statue:
                        kind = ChurchGardenAssetKind.MaryStatue; break;
                    case CityChurchCourtyardFixtureKind.PottingLedge:
                        kind = ChurchGardenAssetKind.StonePottingLedge; break;
                    case CityChurchCourtyardFixtureKind.PotSmall:
                        kind = ChurchGardenAssetKind.PotSmall; break;
                    case CityChurchCourtyardFixtureKind.PotLarge:
                        kind = ChurchGardenAssetKind.PotLarge; break;
                    case CityChurchCourtyardFixtureKind.Hedge:
                        kind = ChurchGardenAssetKind.HedgeSegment; break;
                    case CityChurchCourtyardFixtureKind.Uplight:
                        kind = ChurchGardenAssetKind.GardenUplight; break;
                    case CityChurchCourtyardFixtureKind.GatePier:
                        kind = ChurchGardenAssetKind.GatePier; break;
                    case CityChurchCourtyardFixtureKind.ServiceBoard:
                        kind = ChurchGardenAssetKind.ServiceBoard; break;
                    case CityChurchCourtyardFixtureKind.WateringRack:
                        kind = ChurchGardenAssetKind.WateringRack; break;
                    case CityChurchCourtyardFixtureKind.PerennialBed:
                        kind = ChurchGardenAssetKind.PerennialBed; break;
                    default: throw new ArgumentOutOfRangeException();
                }
                GameObject model = provider.Instantiate(kind, root,
                    fixture.GroundPosition, fixture.Rotation.eulerAngles.y);
                model.name = fixture.Id;
                model.transform.localScale = Vector3.Scale(model.transform.localScale, fixture.Scale);
                if (fixture.Kind == CityChurchCourtyardFixtureKind.ServiceBoard)
                    MountServiceNotice(model.transform);
                if (fixture.Kind == CityChurchCourtyardFixtureKind.Uplight)
                    model.AddComponent<ChurchGardenUplight>().Initialize(fixture.Variant == 1);
                if (fixture.Kind != CityChurchCourtyardFixtureKind.Fountain) continue;
                GameObject water = provider.Instantiate(
                    ChurchGardenAssetKind.FountainWater, model.transform, Vector3.zero);
                GameObject stream = provider.Instantiate(
                    ChurchGardenAssetKind.FountainStream, model.transform, Vector3.zero);
                model.AddComponent<ChurchGardenFountain>().Initialize(water, stream);
            }

            // Six measured pipe shoes under the facade outlets. The middle
            // outlet clears the central buttress towards the altar.
            Vector3 centre = new Vector3(plan.GardenOrigin.x + CityChurchPlanner.StreetSetback +
                CityChurchPlanner.ModelLength * .5f, plan.GroundTopY, plan.ForecourtBounds.center.y);
            for (int side = -1; side <= 1; side += 2)
            {
                for (int segment = -1; segment <= 1; segment++)
                {
                    Vector3 position = centre + new Vector3(segment * 7.8f, 0f, side * 6.55f);
                    provider.Instantiate(ChurchGardenAssetKind.DrainChannel, root, position);
                    if (segment == 0) position.x += .72f;
                    provider.Instantiate(ChurchGardenAssetKind.DrainShoe, root, position,
                        side > 0 ? 0f : 180f);
                }
            }
        }

        internal static void MountServiceNotice(Transform board)
        {
            // The paper face is at +101.5 mm. TMP's ink faces local -Z.
            var sheet = new GameObject("Service hours", typeof(RectTransform));
            sheet.transform.SetParent(board, false);
            sheet.transform.localPosition = new Vector3(0f, 1.42f, .105f);
            sheet.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            var label = sheet.AddComponent<TextMeshPro>();
            label.font = CemeteryPlaqueFont.Get();
            label.text = string.Format(LocalizationService.Get("church.service_notice"),
                TimeOfDay(ChurchServiceTime.NoonStart), TimeOfDay(ChurchServiceTime.NoonEnd),
                TimeOfDay(ChurchServiceTime.EveningStart), TimeOfDay(ChurchServiceTime.EveningEnd));
            label.color = new Color(.12f, .096f, .064f);
            label.alignment = TextAlignmentOptions.Center;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.rectTransform.sizeDelta = new Vector2(.666f, .437f);
            label.enableAutoSizing = true;
            label.fontSizeMin = .53f;
            label.fontSizeMax = .95f;
            label.lineSpacing = 3f;

            static string TimeOfDay(int minute) => $"{minute / 60:00}:{minute % 60:00}";
        }

        public static void AppendBenchSeats(
            CityChurchCourtyardPlan plan,
            ICollection<CityBenchSeat> target)
        {
            if (target == null)
            {
                throw new ArgumentNullException(nameof(target));
            }

            if (plan == null)
            {
                return;
            }

            for (int index = 0; index < plan.Fixtures.Count; index++)
            {
                CityChurchCourtyardFixtureDescriptor fixture =
                    plan.Fixtures[index];
                if (fixture.Kind != CityChurchCourtyardFixtureKind.Bench)
                {
                    continue;
                }

                target.Add(new CityBenchSeat(
                    fixture.Id,
                    fixture.GroundPosition + Vector3.up * ChurchGardenModelProvider.BenchSeatHeight,
                    ChurchGardenModelProvider.BenchSeatWidth,
                    ChurchGardenModelProvider.BenchSeatDepth,
                    plan.GroundTopY,
                    fixture.Rotation * Vector3.forward));
            }
        }

        private static void AppendSurface(
            CityMiscAssetProvider provider,
            CityChurchCourtyardPlan plan,
            CityChurchCourtyardSurfaceDescriptor surface,
            IReadOnlyList<List<RuntimeMeshPlacement>> batches)
        {
            int variant = (int)surface.Kind;
            CityMiscMeshPart part = provider.GetPartOrThrow(
                CityMiscKind.ChurchCourtyardSurface,
                variant,
                0);
            Rect bounds = surface.Bounds;
            batches[(int)ResolveSurfaceStyle(surface.Kind)].Add(
                new RuntimeMeshPlacement(
                    part.Mesh,
                    new Vector3(
                        bounds.center.x,
                        plan.GroundTopY + SurfaceTopAboveGround -
                        AuthoredSurfaceHeight,
                        bounds.center.y),
                    Quaternion.identity,
                    new Vector3(bounds.width, 1f, bounds.height)));
        }

        private static void AppendFixture(
            CityMiscAssetProvider provider,
            CityChurchCourtyardFixtureDescriptor fixture,
            IReadOnlyList<List<RuntimeMeshPlacement>> batches)
        {
            CityMiscKind kind = ResolveKind(fixture.Kind);
            int partCount = CityMiscAssetProvider.GetPartCount(kind);
            for (int index = 0; index < partCount; index++)
            {
                CityMiscMeshPart part = provider.GetPartOrThrow(
                    kind,
                    fixture.Variant,
                    index);
                BatchStyle style = ResolveFixtureStyle(
                    fixture.Kind,
                    part.Role);
                batches[(int)style].Add(new RuntimeMeshPlacement(
                    part.Mesh,
                    fixture.GroundPosition,
                    fixture.Rotation,
                    fixture.Scale));
            }
        }

        private static void BuildCollision(
            Transform root,
            CityChurchCourtyardPlan plan)
        {
            var blockers = new List<RuntimeOrientedBox>(plan.Fixtures.Count);
            for (int index = 0; index < plan.Fixtures.Count; index++)
            {
                CityChurchCourtyardFixtureDescriptor fixture =
                    plan.Fixtures[index];
                Rect bounds = fixture.BlockerBounds;
                float height = ResolveCollisionHeight(fixture.Kind);
                blockers.Add(new RuntimeOrientedBox(
                    new Vector3(
                        bounds.center.x,
                        plan.GroundTopY + height * 0.5f,
                        bounds.center.y),
                    Quaternion.identity,
                    new Vector3(bounds.width, height, bounds.height)));
            }

            if (blockers.Count == 0)
            {
                return;
            }

            GameObject collision =
                RuntimePrimitiveFactory.CreateCombinedOrientedBoxes(
                    "Church Courtyard Collision",
                    root,
                    blockers,
                    Color.black,
                    true);
            Renderer renderer = collision.GetComponent<Renderer>();
            if (renderer != null)
            {
                renderer.enabled = false;
            }
        }

        private static CityMiscKind ResolveKind(
            CityChurchCourtyardFixtureKind kind)
        {
            switch (kind)
            {
                case CityChurchCourtyardFixtureKind.Shrub:
                    return CityMiscKind.ChurchCourtyardShrub;
                case CityChurchCourtyardFixtureKind.FlowerBed:
                    return CityMiscKind.ChurchCourtyardFlowerBed;
                case CityChurchCourtyardFixtureKind.Bench:
                    return CityMiscKind.CemeteryBench;
                case CityChurchCourtyardFixtureKind.Tree:
                    return CityMiscKind.ParkTree;
                default:
                    throw new ArgumentOutOfRangeException(nameof(kind));
            }
        }

        private static BatchStyle ResolveSurfaceStyle(
            CityChurchCourtyardSurfaceKind kind)
        {
            switch (kind)
            {
                case CityChurchCourtyardSurfaceKind.Stone:
                    return BatchStyle.Stone;
                case CityChurchCourtyardSurfaceKind.Gravel:
                    return BatchStyle.Gravel;
                case CityChurchCourtyardSurfaceKind.Lawn:
                    return BatchStyle.Lawn;
                default:
                    throw new ArgumentOutOfRangeException(nameof(kind));
            }
        }

        private static BatchStyle ResolveFixtureStyle(
            CityChurchCourtyardFixtureKind kind,
            CityMiscMeshRole role)
        {
            if (kind == CityChurchCourtyardFixtureKind.Tree)
            {
                return role == CityMiscMeshRole.Bark
                    ? BatchStyle.Bark
                    : BatchStyle.Foliage;
            }

            if (kind == CityChurchCourtyardFixtureKind.Bench)
            {
                return role == CityMiscMeshRole.Timber
                    ? BatchStyle.Timber
                    : BatchStyle.Iron;
            }

            if (kind == CityChurchCourtyardFixtureKind.FlowerBed)
            {
                if (role == CityMiscMeshRole.Masonry)
                {
                    return BatchStyle.BedStone;
                }

                return role == CityMiscMeshRole.Residential
                    ? BatchStyle.Flowers
                    : BatchStyle.Foliage;
            }

            return BatchStyle.Foliage;
        }

        private static float ResolveCollisionHeight(
            CityChurchCourtyardFixtureKind kind)
        {
            switch (kind)
            {
                case CityChurchCourtyardFixtureKind.Shrub:
                    return 0.82f;
                case CityChurchCourtyardFixtureKind.FlowerBed:
                    return 0.34f;
                case CityChurchCourtyardFixtureKind.Bench:
                    return 1.30f;
                case CityChurchCourtyardFixtureKind.Tree:
                    return 2.75f;
                case CityChurchCourtyardFixtureKind.Fountain:
                    return 0.74f;
                case CityChurchCourtyardFixtureKind.Statue:
                    return 1.65f;
                case CityChurchCourtyardFixtureKind.PottingLedge:
                    return 0.65f;
                case CityChurchCourtyardFixtureKind.PotSmall:
                    return 0.24f;
                case CityChurchCourtyardFixtureKind.PotLarge:
                    return 0.42f;
                case CityChurchCourtyardFixtureKind.Hedge:
                    return 0.8f;
                case CityChurchCourtyardFixtureKind.Uplight:
                    return 0.22f;
                case CityChurchCourtyardFixtureKind.GatePier:
                    return 1.708f;
                case CityChurchCourtyardFixtureKind.ServiceBoard:
                    return 1.92f;
                case CityChurchCourtyardFixtureKind.WateringRack:
                    return 1.41f;
                case CityChurchCourtyardFixtureKind.PerennialBed:
                    return .56f;
                default:
                    throw new ArgumentOutOfRangeException(nameof(kind));
            }
        }

        private static Color ResolveColor(BatchStyle style)
        {
            switch (style)
            {
                case BatchStyle.Stone:
                    return Stone;
                case BatchStyle.Gravel:
                    return Gravel;
                case BatchStyle.Lawn:
                    return Lawn;
                case BatchStyle.Foliage:
                    return Foliage;
                case BatchStyle.Bark:
                    return Bark;
                case BatchStyle.Timber:
                    return Timber;
                case BatchStyle.Iron:
                    return Iron;
                case BatchStyle.BedStone:
                    return BedStone;
                case BatchStyle.Flowers:
                    return Flowers;
                default:
                    throw new ArgumentOutOfRangeException(nameof(style));
            }
        }

        private static float ResolveTileSize(BatchStyle style)
        {
            switch (style)
            {
                case BatchStyle.Stone:
                    return CityParkSurfaceAppearance.GetRecipe(
                        CityParkSurfaceKind.Plaza).MetersPerTile;
                case BatchStyle.Gravel:
                    return CityCemeterySurfaceAppearance.GetRecipe(
                        CityCemeterySurfaceKind.Gravel).MetersPerTile;
                case BatchStyle.Lawn:
                    return CityParkSurfaceAppearance.GetRecipe(
                        CityParkSurfaceKind.Lawn).MetersPerTile;
                case BatchStyle.Bark:
                    return CityParkSurfaceAppearance.GetRecipe(
                        CityParkSurfaceKind.Bark).MetersPerTile;
                case BatchStyle.Timber:
                    return CityParkSurfaceAppearance.GetRecipe(
                        CityParkSurfaceKind.Timber).MetersPerTile;
                case BatchStyle.Iron:
                    return CityParkSurfaceAppearance.GetRecipe(
                        CityParkSurfaceKind.PaintedMetal).MetersPerTile;
                case BatchStyle.BedStone:
                    return CityParkSurfaceAppearance.GetRecipe(
                        CityParkSurfaceKind.Stone).MetersPerTile;
                case BatchStyle.Flowers:
                case BatchStyle.Foliage:
                    return CityParkSurfaceAppearance.GetRecipe(
                        CityParkSurfaceKind.Foliage).MetersPerTile;
                default:
                    throw new ArgumentOutOfRangeException(nameof(style));
            }
        }

        private static RuntimeWorldUvMode ResolveUvMode(BatchStyle style)
        {
            return style == BatchStyle.Stone ||
                   style == BatchStyle.Gravel ||
                   style == BatchStyle.Lawn
                ? RuntimeWorldUvMode.XZPlanar
                : RuntimeWorldUvMode.BoxProjected;
        }

        private static void ApplyAppearance(
            Renderer renderer,
            BatchStyle style,
            Color color)
        {
            switch (style)
            {
                case BatchStyle.Gravel:
                    CityCemeterySurfaceAppearance.ApplyCombined(
                        renderer,
                        CityCemeterySurfaceKind.Gravel,
                        color);
                    return;
                case BatchStyle.Stone:
                    CityParkSurfaceAppearance.ApplyCombined(
                        renderer,
                        CityParkSurfaceKind.Plaza,
                        color);
                    return;
                case BatchStyle.Lawn:
                    CityParkSurfaceAppearance.ApplyCombined(
                        renderer,
                        CityParkSurfaceKind.Lawn,
                        color);
                    return;
                case BatchStyle.Bark:
                    CityParkSurfaceAppearance.ApplyCombined(
                        renderer,
                        CityParkSurfaceKind.Bark,
                        color);
                    return;
                case BatchStyle.Timber:
                    CityParkSurfaceAppearance.ApplyCombined(
                        renderer,
                        CityParkSurfaceKind.Timber,
                        color);
                    return;
                case BatchStyle.Iron:
                    CityParkSurfaceAppearance.ApplyCombined(
                        renderer,
                        CityParkSurfaceKind.PaintedMetal,
                        color);
                    return;
                case BatchStyle.BedStone:
                    CityParkSurfaceAppearance.ApplyCombined(
                        renderer,
                        CityParkSurfaceKind.Stone,
                        color);
                    return;
                case BatchStyle.Flowers:
                case BatchStyle.Foliage:
                    CityParkSurfaceAppearance.ApplyCombined(
                        renderer,
                        CityParkSurfaceKind.Foliage,
                        color);
                    return;
                default:
                    throw new ArgumentOutOfRangeException(nameof(style));
            }
        }

        private enum BatchStyle
        {
            Stone = 0,
            Gravel = 1,
            Lawn = 2,
            Foliage = 3,
            Bark = 4,
            Timber = 5,
            Iron = 6,
            BedStone = 7,
            Flowers = 8
        }
    }
}
