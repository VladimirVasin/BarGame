using System;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BarPromenade
{
    /// <summary>
    /// Places the complete passive, collider-free supermarket exterior in
    /// City and in the bounded exterior reconstructed outside the Home.
    /// Gameplay collision, the entrance trigger and the street apron remain
    /// plan-owned. Only the rare Home boundary-crossing case uses the old
    /// clipped primitive silhouette because an imported mesh is never sheared.
    /// </summary>
    public static class CitySupermarketFacadeWorldBuilder
    {
        private static readonly Color FrameColor =
            new Color(0.46f, 0.49f, 0.38f);
        private static readonly Color DoorColor =
            new Color(0.10f, 0.13f, 0.11f);
        private static readonly Color CanopyColor =
            new Color(0.30f, 0.34f, 0.25f);
        private static readonly Color SignHousingColor =
            new Color(0.20f, 0.18f, 0.14f);
        private const float BladeCenterY = 4.05f;
        private const float BladeHeight = 3.05f;
        public const string SignWord = "ПРОДУКТЫ";
        public const string PrintedSignName = "Printed " + SignWord + " Sign";

        public static void BuildCity(
            Transform parent,
            BuildingLot lot)
        {
            Validate(parent, lot);
            BuildAuthored(
                parent,
                lot.DoorPosition,
                ResolveDirection(lot),
                "Supermarket Exterior");
        }

        public static void BuildHomeExterior(
            Transform parent,
            HomeExteriorContextPlan context,
            BuildingLot lot)
        {
            if (context == null)
            {
                throw new ArgumentNullException(nameof(context));
            }

            Validate(parent, lot);
            BuildAuthored(
                parent,
                PlayerHomeBalconyGeometry.ToHomeLocal(
                    context.PlayerHome,
                    lot.DoorPosition),
                PlayerHomeBalconyGeometry.ToHomeLocalDirection(
                    context.PlayerHome,
                    ResolveDirection(lot)),
                "Exterior Supermarket Model");
        }

        public static void BuildClippedLegacyHomeExterior(
            Transform parent,
            HomeExteriorContextPlan context,
            BuildingLot lot)
        {
            if (context == null)
            {
                throw new ArgumentNullException(nameof(context));
            }

            Validate(parent, lot);
            BuildClippedLegacy(
                parent,
                PlayerHomeBalconyGeometry.ToHomeLocal(
                    context.PlayerHome,
                    lot.DoorPosition),
                PlayerHomeBalconyGeometry.ToHomeLocalDirection(
                    context.PlayerHome,
                    ResolveDirection(lot)));
        }

        private static void BuildAuthored(
            Transform parent,
            Vector3 doorPosition,
            Vector3 direction,
            string objectName)
        {
            direction.y = 0f;
            direction.Normalize();

            GameObject prefab = SupermarketExteriorModelResources.LoadPrefab();
            if (prefab == null)
            {
                throw new InvalidOperationException(
                    "The supermarket exterior model is missing. Run " +
                    "tools/build-supermarket-exterior-3d-model.py through " +
                    "Blender, then Bar Promenade/Supermarket/Build Exterior " +
                    "Runtime Prefab.");
            }

            GameObject instance = Object.Instantiate(prefab, parent);
            instance.name = objectName;
            instance.transform.localPosition = doorPosition;
            instance.transform.localRotation =
                Quaternion.LookRotation(direction, Vector3.up);
            instance.transform.localScale = Vector3.one;

            SupermarketExteriorAssetRegistry registry =
                instance.GetComponent<SupermarketExteriorAssetRegistry>();
            if (registry == null)
            {
                throw new InvalidOperationException(
                    "The supermarket exterior prefab has no " +
                    "SupermarketExteriorAssetRegistry.");
            }

            if (!registry.TryGetAnchor(
                    "exterior_door",
                    out Transform doorAnchor))
            {
                throw new InvalidOperationException(
                    "The supermarket exterior has no exterior_door anchor.");
            }

            // Unity imports the FBX authoring root at 100 and its children at
            // 0.01. The anchor's measured world position is the stable value;
            // localPosition would move the shop by a factor of one hundred.
            Vector3 targetDoor = parent.TransformPoint(doorPosition);
            instance.transform.position += targetDoor - doorAnchor.position;
            CityRainDripEdge.Add(instance.transform, new Vector3(-4.54f, 4.09f, 7.76f),
                new Vector3(4.54f, 4.09f, 7.76f));
            CityRainRunoffSite.AddLocalOutlet(instance.transform, new Vector3(-7.705f, .237f, -5.72f), Vector3.down, .033f);
            CityRainRunoffSite.AddLocalOutlet(instance.transform, new Vector3(7.705f, .237f, -5.72f), Vector3.down, .033f);

            foreach (SupermarketExteriorPartBinding binding in registry.Parts)
            {
                Renderer renderer = binding?.Renderer;
                if (renderer == null)
                {
                    continue;
                }

                // Move the complete entrance assembly to the front of the
                // existing solid footprint. The two pulls stay on the rails.
                if (binding.SourceName is "Double Door And Transom Glass" or "Double Door Frame" or "Double Door Pulls")
                    renderer.transform.position += direction * .465f;

                if (!SupermarketExteriorSurfaceAppearance.TryResolveSheet(
                        binding.Sheet,
                        out SupermarketExteriorSurfaceKind surface))
                {
                    throw new InvalidOperationException(
                        $"The supermarket part '{binding.SourceName}' asks " +
                        $"for unknown sheet '{binding.Sheet}'.");
                }

                SupermarketExteriorSurfaceAppearance.Apply(
                    renderer,
                    surface, plinth: binding.SourceName == "Dark Brick Plinth");
                if (surface == SupermarketExteriorSurfaceKind.PrintedSign)
                {
                    Vector3 outward = instance.transform.forward;
                    Bounds bounds = renderer.bounds;
                    Vector3 streetRight = Vector3.Cross(outward, Vector3.up);
                    float width = Mathf.Abs(Vector3.Dot(bounds.size, streetRight));
                    float depth = Mathf.Abs(Vector3.Dot(bounds.size, outward));
                    BuildSignLights(instance.transform, bounds.center + outward * (depth * .5f),
                        outward, width, false);
                }
            }
        }

        private static void BuildClippedLegacy(
            Transform parent,
            Vector3 doorPosition,
            Vector3 direction)
        {
            const bool clipToHomeExterior = true;
            direction.y = 0f;
            direction.Normalize();
            Vector3 tangent = new Vector3(
                -direction.z,
                0f,
                direction.x);
            bool frontageIsX = Mathf.Abs(direction.x) > 0.5f;

            const float doorWidth = 1.90f;
            const float panelGap = 0.22f;
            float glassWidth =
                (SupermarketEntranceGeometry.StorefrontWidth -
                 doorWidth -
                 panelGap * 4f) *
                0.5f;
            float glassOffset =
                doorWidth * 0.5f +
                panelGap +
                glassWidth * 0.5f;

            CreateBox(
                "Supermarket Door",
                parent,
                doorPosition +
                direction * 0.055f +
                Vector3.up * 1.20f,
                CreateFacadeSize(
                    frontageIsX,
                    0.12f,
                    2.40f,
                    doorWidth),
                DoorColor,
                null,
                clipToHomeExterior);

            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 panelCenter =
                    doorPosition +
                    direction * 0.060f +
                    tangent * (side * glassOffset) +
                    Vector3.up * 1.18f;

                // The storefront panels are real glazing on the
                // supermarket window family: framed plain glass that
                // glows green at night and dies to dark glass by day
                // with every other lit window.
                CreateStorefrontGlass(
                    parent,
                    panelCenter,
                    CreateFacadeSize(
                        frontageIsX,
                        0.10f,
                        2.20f,
                        glassWidth),
                    clipToHomeExterior);

                float outerFrameOffset =
                    SupermarketEntranceGeometry.StorefrontWidth *
                    0.5f;
                CreateBox(
                    "Supermarket Storefront Post",
                    parent,
                    doorPosition +
                    direction * 0.105f +
                    tangent * (side * outerFrameOffset) +
                    Vector3.up * 1.22f,
                    CreateFacadeSize(
                        frontageIsX,
                        0.18f,
                        2.55f,
                        0.18f),
                    FrameColor,
                    null,
                    clipToHomeExterior);

                CreateBox(
                    "Supermarket Door Post",
                    parent,
                    doorPosition +
                    direction * 0.105f +
                    tangent *
                    (side * (doorWidth * 0.5f + panelGap * 0.5f)) +
                    Vector3.up * 1.22f,
                    CreateFacadeSize(
                        frontageIsX,
                        0.18f,
                        2.55f,
                        0.16f),
                    FrameColor,
                    null,
                    clipToHomeExterior);
            }

            CreateBox(
                "Supermarket Storefront Header",
                parent,
                doorPosition +
                direction * 0.105f +
                Vector3.up * 2.52f,
                CreateFacadeSize(
                    frontageIsX,
                    0.18f,
                    0.22f,
                    SupermarketEntranceGeometry.StorefrontWidth + 0.20f),
                FrameColor,
                null,
                clipToHomeExterior);

            CreateBox(
                "Supermarket Entrance Canopy",
                parent,
                doorPosition +
                direction * 0.58f +
                Vector3.up * 2.72f,
                CreateFacadeSize(
                    frontageIsX,
                    1.05f,
                    0.16f,
                    SupermarketEntranceGeometry.CanopyWidth),
                CanopyColor,
                null,
                clipToHomeExterior);

            BuildClippedSign(parent, doorPosition + direction * .22f + Vector3.up * 3.48f,
                direction, tangent, frontageIsX);

            BuildBladeSign(
                parent,
                doorPosition,
                direction,
                tangent,
                frontageIsX,
                clipToHomeExterior);
        }

        /// <summary>
        /// The projecting corner housing matches the unlettered blade on the imported facade.
        /// </summary>
        private static void BuildBladeSign(
            Transform parent,
            Vector3 doorPosition,
            Vector3 direction,
            Vector3 tangent,
            bool frontageIsX,
            bool clipToHomeExterior)
        {
            Vector3 bladeCenter =
                doorPosition +
                direction * 0.62f +
                tangent *
                (SupermarketEntranceGeometry.StorefrontWidth * 0.5f +
                 0.42f) +
                Vector3.up * BladeCenterY;

            CreateBox(
                "Supermarket Blade Sign Housing",
                parent,
                bladeCenter,
                frontageIsX
                    ? new Vector3(1.02f, BladeHeight, 0.18f)
                    : new Vector3(0.18f, BladeHeight, 1.02f),
                SignHousingColor,
                null,
                clipToHomeExterior);
            CreateBox(
                "Supermarket Blade Sign Bracket",
                parent,
                bladeCenter -
                direction * 0.44f +
                Vector3.up * (BladeHeight * 0.5f - 0.14f),
                frontageIsX
                    ? new Vector3(0.42f, 0.10f, 0.10f)
                    : new Vector3(0.10f, 0.10f, 0.42f),
                SignHousingColor,
                null,
                clipToHomeExterior);

        }

        private static void BuildClippedSign(Transform parent, Vector3 center, Vector3 outward,
            Vector3 streetRight, bool frontageIsX)
        {
            const float width = 6.05f, height = .90f, depth = .08f;
            Bounds original = new Bounds(center, CreateFacadeSize(frontageIsX, depth, height, width));
            if (!HomeExteriorViewBuilder.TryClipToExteriorHalfSpace(original, out Bounds clipped)) return;
            var registry = SupermarketExteriorModelResources.LoadPrefab().GetComponent<SupermarketExteriorAssetRegistry>();
            foreach (var part in registry.Parts)
            {
                if (part.SourceName != PrintedSignName) continue;
                var source = part.Renderer;
                Transform holder = new GameObject(PrintedSignName).transform;
                holder.SetParent(parent, false);
                holder.localPosition = clipped.center;
                holder.localRotation = Quaternion.LookRotation(outward);
                float visibleWidth = Mathf.Abs(Vector3.Dot(streetRight, clipped.size));
                holder.localScale = new Vector3(visibleWidth / width, 1f,
                    Mathf.Abs(Vector3.Dot(outward, clipped.size)) / depth);
                Renderer board = Object.Instantiate(source, holder, false);
                board.transform.localPosition = source.transform.position - source.bounds.center;
                board.transform.localRotation = source.transform.rotation;
                board.transform.localScale = source.transform.lossyScale;
                SupermarketExteriorSurfaceAppearance.Apply(board, SupermarketExteriorSurfaceKind.PrintedSign);
                var block = new MaterialPropertyBlock();
                board.GetPropertyBlock(block);
                float fraction = visibleWidth / width;
                float offset = .5f * (1f - fraction) + Vector3.Dot(clipped.center - center, streetRight) / width;
                block.SetVector("_BaseMap_ST", new Vector4(fraction, 1, offset, 0));
                board.SetPropertyBlock(block);
                BuildSignLights(parent, parent.TransformPoint(center + outward * (depth * .5f)),
                    parent.TransformDirection(outward), width, true);
                return;
            }
            throw new InvalidOperationException("Missing printed supermarket sign on the exterior prefab.");
        }

        private static void BuildSignLights(Transform parent, Vector3 face, Vector3 outward, float width, bool clip)
        {
            Vector3 streetRight = Vector3.Cross(outward, Vector3.up);
            foreach (int side in new[] { -1, 1 })
            {
                Vector3 target = face + streetRight * (side * width * .225f);
                Vector3 contact = target + Vector3.up * .61f - outward * .075f;
                if (clip && Mathf.Min(parent.InverseTransformPoint(contact).x,
                    parent.InverseTransformPoint(contact + outward * .90f).x) - .32f < HomeExteriorViewBuilder.ContextMinimumX)
                    continue;

                Transform fitting = new GameObject("Supermarket sign lamp " + (side < 0 ? "left" : "right")).transform;
                fitting.SetParent(parent, false);
                fitting.SetPositionAndRotation(contact, Quaternion.LookRotation(outward));
                Transform bracket = CityGlassReturnAssetProvider.CreateFloodlight(fitting).transform;
                // Extend only the wall bracket. The swivel and shielded head retain their native proportions.
                const float armScale = 2.6f;
                bracket.localPosition = Vector3.forward * (.18f * armScale);
                bracket.localScale = new Vector3(1f, 1f, armScale);
                Transform head = CityGlassReturnAssetProvider.FindPart(bracket, "MOVE_Head");
                head.SetParent(fitting, true);
                head.localScale = Vector3.one;
                head.rotation = Quaternion.LookRotation(target - head.position);
                var lens = CityGlassReturnAssetProvider.FindPart(head, "LampLens").GetComponent<Renderer>();
                CityNightGlowRegistry.Register(lens, SupermarketExteriorSurfaceAppearance.SignLampColor * 1.8f);
            }
        }

        private static void CreateStorefrontGlass(
            Transform parent,
            Vector3 position,
            Vector3 size,
            bool clipToHomeExterior)
        {
            Bounds bounds = new Bounds(position, size);
            if (clipToHomeExterior &&
                !HomeExteriorViewBuilder.TryClipToExteriorHalfSpace(
                    bounds,
                    out bounds))
            {
                return;
            }

            GameObject glass = RuntimePrimitiveFactory.CreateMaterialBox(
                "Supermarket Storefront Glass",
                parent,
                bounds.center,
                bounds.size,
                CityWindowAppearance.ResolveLitMaterial(
                    CityWindowFamily.Supermarket),
                false);
            CityWindowAppearance.ApplyPlainPane(
                glass.GetComponent<Renderer>());
        }

        private static Vector3 CreateFacadeSize(
            bool frontageIsX,
            float depth,
            float height,
            float width)
        {
            return frontageIsX
                ? new Vector3(depth, height, width)
                : new Vector3(width, height, depth);
        }

        private static void CreateBox(
            string name,
            Transform parent,
            Vector3 position,
            Vector3 size,
            Color color,
            Material material,
            bool clipToHomeExterior)
        {
            Bounds bounds = new Bounds(position, size);
            if (clipToHomeExterior &&
                !HomeExteriorViewBuilder.TryClipToExteriorHalfSpace(
                    bounds,
                    out bounds))
            {
                return;
            }

            if (material == null)
            {
                RuntimePrimitiveFactory.CreateBox(
                    name,
                    parent,
                    bounds.center,
                    bounds.size,
                    color,
                    false);
                return;
            }

            RuntimePrimitiveFactory.CreateBox(
                name,
                parent,
                bounds.center,
                bounds.size,
                color,
                material,
                false);
        }

        private static Vector3 ResolveDirection(BuildingLot lot)
        {
            return new Vector3(
                lot.FrontageDirection.x,
                0f,
                lot.FrontageDirection.y);
        }

        private static void Validate(
            Transform parent,
            BuildingLot lot)
        {
            if (parent == null)
            {
                throw new ArgumentNullException(nameof(parent));
            }

            if (lot == null)
            {
                throw new ArgumentNullException(nameof(lot));
            }

            if (!lot.IsSupermarket ||
                !lot.HasRoadFrontage)
            {
                throw new ArgumentException(
                    "A supermarket facade requires a supermarket lot " +
                    "with street frontage.",
                    nameof(lot));
            }

            CitySpecialBuildingWorldBuilder.ValidateSupermarket(lot);
        }
    }
}
