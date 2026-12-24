using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace BarPromenade
{
    /// <summary>
    /// Builds the shared low-poly models used by physical world items and the
    /// inventory preview. The five stocked supermarket products and the open
    /// refrigerator stew can and folded scarf come from passive Blender-authored
    /// Resources assets. The shared lighter also comes from its authored village
    /// pack; only keys retain their compact procedural model. Neither path creates colliders; owning systems add interaction geometry.
    /// </summary>
    public static class InventoryItemModelFactory
    {
        internal const string PotatoPieResourcePath = "RidgeKiosk/PotatoPie";

        private static readonly Color Metal =
            new Color(0.30f, 0.31f, 0.27f);
        private static readonly Color DeepRust =
            new Color(0.18f, 0.055f, 0.026f);
        private static readonly Vector3 PreviewAvailableSize =
            new Vector3(0.50f, 0.78f, 0.50f);

        public static Transform BuildPreviewModel(
            InventoryItemId itemId,
            Transform parent)
        {
            return Build(
                itemId,
                parent,
                PreviewAvailableSize,
                "Inventory Preview");
        }

        public static Transform BuildWorldModel(
            InventoryItemId itemId,
            Transform parent,
            Vector3 availableSize)
        {
            return Build(
                itemId,
                parent,
                availableSize,
                "World Item");
        }

        public static Transform BuildRefrigeratorModel(
            HomeRefrigeratorItemKind kind,
            Transform parent,
            Vector3 availableSize)
        {
            if (!HomeRefrigeratorInventoryAdapter.TryGetInventoryItem(
                    kind,
                    out InventoryItemId itemId))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(kind),
                    kind,
                    "A refrigerator model requires a supported item kind.");
            }

            return Build(
                itemId,
                parent,
                availableSize,
                "Home Refrigerator");
        }

        private static Transform Build(
            InventoryItemId itemId,
            Transform parent,
            Vector3 availableSize,
            string rootPrefix)
        {
            if (parent == null)
            {
                throw new ArgumentNullException(nameof(parent));
            }

            if (!IsPositiveFinite(availableSize))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(availableSize),
                    "Available model size must be positive and finite.");
            }

            if (PawnshopFindCatalog.TryGet(itemId, out _))
                return PawnshopFindCatalog.BuildModel(itemId, parent);

            switch (itemId)
            {
                case InventoryItemId.CobblerBoots:
                    var boots = Resources.Load<GameObject>("Player/CobblerPair");
                    var hero = Player3DResources.LoadPrefab().GetComponent<Player3DAssetRegistry>();
                    if (!boots || !hero) throw new InvalidOperationException("Missing cobbler display pair.");
                    Transform pair = CreateRoot(rootPrefix + " Cobbler boots",parent);
                    var copy = UnityEngine.Object.Instantiate(boots,pair,false);
                    foreach (var part in copy.GetComponentsInChildren<MeshRenderer>(true))
                        foreach (var binding in hero.MeshBindings)
                            if (part.name == "Pair" + binding.MeshName)
                            {
                                part.sharedMaterial = binding.Renderer.sharedMaterial;
                                var tint = new MaterialPropertyBlock();
                                tint.SetColor("_BaseColor",binding.BaseColor);
                                tint.SetColor("_Color",binding.BaseColor);
                                part.SetPropertyBlock(tint);
                                break;
                            }
                    return pair;
                case InventoryItemId.CigarettePack:
                    const string cigarettePackPath = "RidgeKiosk/KioskCigarettePack";
                    var cigarettePack = Resources.Load<GameObject>(cigarettePackPath);
                    if (!cigarettePack) throw new InvalidOperationException("Missing authored " + cigarettePackPath);
                    Transform pack = CreateRoot(rootPrefix + " Cigarette Pack", parent);
                    UnityEngine.Object.Instantiate(cigarettePack, pack, false);
                    return pack;
                case InventoryItemId.CassettePlayer:
                    const string cassettePlayerPath = "Pawnshop/Finds/CassettePlayer";
                    var cassettePlayer = Resources.Load<GameObject>(cassettePlayerPath);
                    if (!cassettePlayer) throw new InvalidOperationException("Missing authored " + cassettePlayerPath);
                    Transform playerBody = CreateRoot(rootPrefix + " Cassette Player", parent);
                    UnityEngine.Object.Instantiate(cassettePlayer, playerBody, false);
                    return playerBody;
                case InventoryItemId.HomeBills:
                    // Keep the imported unit conversion on the child when the presenter moves the wrapper.
                    const string billsPath = "City/HomeMailbox/HomeBills";
                    GameObject bills = Resources.Load<GameObject>(billsPath);
                    if (bills == null) throw new InvalidOperationException("Missing authored " + billsPath);
                    Transform envelope = CreateRoot(rootPrefix + " Home Bills", parent);
                    UnityEngine.Object.Instantiate(bills, envelope, false);
                    return envelope;
                case InventoryItemId.BreadHeel:
                    var bread = Resources.Load<GameObject>("City/StreetUtilities/BreadHeel");
                    if (!bread) throw new InvalidOperationException("Missing authored bread heel.");
                    return UnityEngine.Object.Instantiate(bread, parent, false).transform;
                case InventoryItemId.PotatoPirozhok:
                    var pastry = Resources.Load<GameObject>(PotatoPieResourcePath);
                    if (pastry == null) throw new InvalidOperationException("Missing authored " + PotatoPieResourcePath);
                    // Keep the FBX conversion on the child. Only its metre-space wrapper fits the shelf.
                    Transform pie = CreateRoot(rootPrefix + " Potato Pirozhok", parent);
                    UnityEngine.Object.Instantiate(pastry, pie, false);
                    pie.localScale = Vector3.one * Mathf.Min(1f,
                        Mathf.Min(availableSize.x / .155f, Mathf.Min(availableSize.y / .06f, availableSize.z / .095f)));
                    return pie;
                case InventoryItemId.ChestFlashlight:
                    GameObject flashlight = CombatFlashlightAssetProvider.CreateUnbound(parent);
                    CombatFlashlightAssetProvider.SetLensLit(CombatFlashlightAssetProvider.FindLensRenderer(flashlight), false);
                    // The passive model retains its imported metre scale; its
                    // authored bottom rests on the pickup's support surface.
                    flashlight.transform.localPosition = Vector3.up * .0555f;
                    return flashlight.transform;
                case InventoryItemId.WarehouseGateKey:
                    return WarehouseFishAssemblyAssets.CreateKey(parent).transform;
                case InventoryItemId.RottenFishTailCan:
                case InventoryItemId.RottenFishBellyCan:
                case InventoryItemId.RottenFishHeadCan:
                    return BuildWarehouseCan(itemId, parent, availableSize);
                case InventoryItemId.ApartmentKeys:
                    return BuildApartmentKeys(parent, rootPrefix);
                case InventoryItemId.Lighter:
                    return BuildLighter(parent, rootPrefix);
                case InventoryItemId.EmptyBeerCan:
                case InventoryItemId.EmptyWineBottle:
                case InventoryItemId.EmptyVodkaBottle:
                case InventoryItemId.EmptyHawthornBottle:
                case InventoryItemId.BeerCanLastSip:
                case InventoryItemId.WineBottleLastSip:
                    var foundDrink = VodkaBottleView.Create(parent, itemId);
                    DrinkContainerProfile profile = DrinkContainerCatalog.Get(itemId);
                    foundDrink.SetOpened(true);
                    foundDrink.SetRemaining(DrinkContainerCatalog.IsLastSip(itemId) ? 1f / profile.SipCount : 0f);
                    return foundDrink.transform;
                case InventoryItemId.BeerCan:
                case InventoryItemId.WineBottle:
                case InventoryItemId.HawthornTincture:
                case InventoryItemId.VodkaBottle:
                    Transform bottle = SupermarketProductModelResources.Instantiate(
                        itemId, parent, availableSize, rootPrefix);
                    VodkaBottleView bottleView = bottle.GetComponent<VodkaBottleView>();
                    bottleView.SetRemaining(rootPrefix == "Home Refrigerator" ? .2f :
                        rootPrefix == "Inventory Preview" ? (float)GameSessionState.DrinkPreviewRemainingMl(itemId) / DrinkContainerCatalog.Get(itemId).FullMl : 1f);
                    if (rootPrefix == "Inventory Preview") bottleView.SetOpened(GameSessionState.DrinkPreviewOpened(itemId));
                    return bottle;
                case InventoryItemId.ChickenEgg:
                    return SupermarketProductModelResources.Instantiate(
                        itemId, parent, availableSize, rootPrefix);
                case InventoryItemId.OpenStewCan:
                    return SupermarketProductModelResources.Instantiate(
                        itemId, parent, availableSize, rootPrefix);
                case InventoryItemId.ClosedStewCan:
                    return SupermarketProductModelResources.Instantiate(
                        itemId, parent, availableSize, rootPrefix);
                case InventoryItemId.InstantNoodles:
                    return SupermarketProductModelResources.Instantiate(
                        itemId, parent, availableSize, rootPrefix);
                case InventoryItemId.DayOldLoaf:
                    return SupermarketProductModelResources.Instantiate(
                        itemId, parent, availableSize, rootPrefix);
                case InventoryItemId.Scarf:
                    return PlayerScarfResources.CreateFolded(parent).transform;
                case InventoryItemId.FirewoodLog:
                    return VillageLifePropLibrary.Create(
                        VillageLifePropKind.Log,
                        parent,
                        rootPrefix + " Firewood Log").transform;
                case InventoryItemId.LodgeGroupPhotograph:
                    return VillageExpansionAssetProvider.LoadOrThrow().CreateAnchoredProp(
                        "SkiLodge", "LodgeGroupPhotograph",
                        rootPrefix + " Lodge Group Photograph", parent).transform;
                case InventoryItemId.CombatCrowbar:
                    return CombatAssetProvider.Create("Crowbar", parent).transform;
                case InventoryItemId.CombatPistol:
                    return CombatPistolAssetProvider.CreatePistol(parent).transform;
                case InventoryItemId.CombatShotgun:
                    return CombatShotgunAssetProvider.CreateShotgun(parent).transform;
                case InventoryItemId.LastCartridge:
                    Transform cartridge = CombatPistolAssetProvider.CreateCartridge(parent).transform;
                    if (rootPrefix == "Inventory Preview") cartridge.localScale = Vector3.one * 10f;
                    return cartridge;
                case InventoryItemId.CombatPistolAmmo:
                    return CombatPistolAssetProvider.CreateMagazine(parent).transform;
                case InventoryItemId.CombatShotgunAmmo:
                    return BuildShotgunAmmo(parent);
                default:
                    throw new ArgumentOutOfRangeException(
                        nameof(itemId),
                        itemId,
                        "An inventory model requires a concrete item ID.");
            }
        }

        private static Transform BuildWarehouseCan(InventoryItemId itemId, Transform parent, Vector3 availableSize)
        {
            Transform root = WarehouseArenaAssetProvider.Create(itemId.ToString(), parent,
                Vector3.zero, Quaternion.identity).transform;
            Bounds bounds = default;
            bool measured = false;
            foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                if (!renderer.enabled) continue;
                Matrix4x4 toRoot = root.worldToLocalMatrix * renderer.transform.localToWorldMatrix;
                Bounds local = renderer.localBounds;
                for (int corner = 0; corner < 8; corner++)
                {
                    Vector3 point = toRoot.MultiplyPoint3x4(local.center + Vector3.Scale(local.extents,
                        new Vector3((corner & 1) == 0 ? -1f : 1f, (corner & 2) == 0 ? -1f : 1f,
                            (corner & 4) == 0 ? -1f : 1f)));
                    if (!measured) { bounds = new Bounds(point, Vector3.zero); measured = true; }
                    else bounds.Encapsulate(point);
                }
            }
            if (!measured || bounds.size.x <= 0f || bounds.size.y <= 0f || bounds.size.z <= 0f)
                throw new InvalidOperationException("The rotten fish tin requires finite visible geometry.");
            float scale = Mathf.Min(1f, Mathf.Min(availableSize.x / bounds.size.x,
                Mathf.Min(availableSize.y / bounds.size.y, availableSize.z / bounds.size.z)));
            // Only the metre wrapper is fitted; the imported child's scale is untouched.
            root.localScale = Vector3.one * scale;
            root.localPosition = new Vector3(-bounds.center.x, -bounds.min.y, -bounds.center.z) * scale;
            return root;
        }

        private static Transform BuildShotgunAmmo(Transform parent)
        {
            var root = new GameObject("Shotgun ammunition").transform;
            root.SetParent(parent, false);
            for (int index = 0; index < 4; index++)
            {
                Transform shell = CombatShotgunAssetProvider.CreateShell(root).transform;
                shell.localPosition = new Vector3((index - 1.5f) * .025f, 0f, 0f);
                shell.localRotation = Quaternion.identity;
            }
            return root;
        }

        private static Transform BuildApartmentKeys(
            Transform parent,
            string rootPrefix)
        {
            Transform keys = CreateRoot(
                rootPrefix + " Apartment Keys",
                parent);
            Transform ring = CreateRoot("Apartment Key Ring", keys);
            const int segmentCount = 10;
            const float radius = 0.085f;
            Vector3 ringCenter = new Vector3(-0.095f, 0.25f, 0f);
            for (int index = 0; index < segmentCount; index++)
            {
                float angle = index * Mathf.PI * 2f / segmentCount;
                GameObject segment = CreateBox(
                    $"Apartment Key Ring Segment {index + 1}",
                    ring,
                    ringCenter + new Vector3(
                        Mathf.Cos(angle) * radius,
                        Mathf.Sin(angle) * radius,
                        0f),
                    new Vector3(0.060f, 0.020f, 0.026f),
                    new Color(0.55f, 0.62f, 0.60f));
                segment.transform.localRotation =
                    Quaternion.Euler(0f, 0f, angle * Mathf.Rad2Deg + 90f);
            }

            BuildKey(
                keys,
                "Apartment Brass Key",
                new Vector3(0.055f, 0.205f, -0.018f),
                -14f,
                new Color(0.62f, 0.48f, 0.20f));
            BuildKey(
                keys,
                "Apartment Steel Key",
                new Vector3(0.050f, 0.175f, 0.018f),
                18f,
                new Color(0.48f, 0.55f, 0.54f));
            CreateBox(
                "Apartment Key Worn Fob",
                keys,
                new Vector3(-0.13f, 0.25f, 0.035f),
                new Vector3(0.085f, 0.12f, 0.020f),
                new Color(0.38f, 0.15f, 0.10f));
            return keys;
        }

        private static void BuildKey(
            Transform parent,
            string name,
            Vector3 position,
            float angle,
            Color color)
        {
            Transform key = CreateRoot(name, parent);
            key.localPosition = position;
            key.localRotation = Quaternion.Euler(0f, 0f, angle);
            CreateBox(
                name + " Shaft",
                key,
                new Vector3(0.075f, 0f, 0f),
                new Vector3(0.19f, 0.030f, 0.026f),
                color);
            CreateBox(
                name + " Shoulder",
                key,
                new Vector3(-0.035f, 0f, 0f),
                new Vector3(0.055f, 0.065f, 0.026f),
                color);
            CreateBox(
                name + " Tooth A",
                key,
                new Vector3(0.125f, -0.025f, 0f),
                new Vector3(0.035f, 0.060f, 0.026f),
                color);
            CreateBox(
                name + " Tooth B",
                key,
                new Vector3(0.17f, -0.017f, 0f),
                new Vector3(0.026f, 0.044f, 0.026f),
                color);
        }

        private static Transform BuildLighter(
            Transform parent,
            string rootPrefix)
        {
            Transform lighter = VillageExpansionAssetProvider.LoadOrThrow().Create(
                "Lighter", rootPrefix + " Lighter", parent, parent.position, parent.rotation).transform;
            // The camera's minimum orthographic radius assumes a display-sized prop.
            // The world model and interaction use the measured pocket-size original.
            if (rootPrefix == "Inventory Preview") lighter.localScale = Vector3.one * 6f;
            return lighter;
        }

        private static Transform BuildVodkaBottle(
            Transform parent,
            Vector3 availableSize,
            string rootPrefix)
        {
            Transform bottle = CreateRoot(
                rootPrefix + " Vodka Bottle",
                parent);
            float totalHeight = Mathf.Min(
                0.54f,
                availableSize.y * 0.88f);
            float width = Mathf.Min(
                0.15f,
                Mathf.Min(
                    availableSize.x * 0.52f,
                    availableSize.z * 0.58f));
            const float floor = 0.012f;
            float bodyHeight = totalHeight * 0.63f;
            float shoulderHeight = totalHeight * 0.11f;
            float neckHeight = totalHeight * 0.18f;
            float capHeight = totalHeight * 0.08f;
            Color glass = new Color(0.48f, 0.61f, 0.55f);

            CreateCylinder(
                "Vodka Bottle Glass Body",
                bottle,
                new Vector3(0f, floor + bodyHeight * 0.5f, 0f),
                new Vector3(width, bodyHeight * 0.5f, width),
                glass);
            CreateCylinder(
                "Vodka Bottle Shoulder",
                bottle,
                new Vector3(
                    0f,
                    floor + bodyHeight + shoulderHeight * 0.5f,
                    0f),
                new Vector3(
                    width * 0.78f,
                    shoulderHeight * 0.5f,
                    width * 0.78f),
                new Color(0.56f, 0.66f, 0.59f));
            CreateCylinder(
                "Vodka Bottle Neck",
                bottle,
                new Vector3(
                    0f,
                    floor + bodyHeight + shoulderHeight +
                    neckHeight * 0.5f,
                    0f),
                new Vector3(
                    width * 0.38f,
                    neckHeight * 0.5f,
                    width * 0.38f),
                glass);
            CreateCylinder(
                "Vodka Bottle Metal Cap",
                bottle,
                new Vector3(
                    0f,
                    floor + totalHeight - capHeight * 0.5f,
                    0f),
                new Vector3(
                    width * 0.45f,
                    capHeight * 0.5f,
                    width * 0.45f),
                new Color(0.43f, 0.45f, 0.42f));
            CreateCylinder(
                "Vodka Bottle Liquid",
                bottle,
                new Vector3(0f, floor + bodyHeight * 0.17f, 0f),
                new Vector3(
                    width * 0.86f,
                    bodyHeight * 0.16f,
                    width * 0.86f),
                new Color(0.70f, 0.75f, 0.67f));
            CreateBox(
                "Vodka Bottle Paper Label",
                bottle,
                new Vector3(
                    0f,
                    floor + bodyHeight * 0.55f,
                    -width * 0.505f),
                new Vector3(
                    width * 0.78f,
                    bodyHeight * 0.38f,
                    0.010f),
                new Color(0.79f, 0.74f, 0.57f));
            CreateBox(
                "Vodka Bottle Label Stripe",
                bottle,
                new Vector3(
                    0f,
                    floor + bodyHeight * 0.57f,
                    -width * 0.515f),
                new Vector3(
                    width * 0.58f,
                    bodyHeight * 0.065f,
                    0.006f),
                new Color(0.22f, 0.32f, 0.43f));
            CreateBox(
                "Vodka Bottle Excise Strip",
                bottle,
                new Vector3(
                    width * 0.10f,
                    floor + bodyHeight + shoulderHeight +
                    neckHeight * 0.32f,
                    -width * 0.205f),
                new Vector3(
                    width * 0.16f,
                    neckHeight * 0.58f,
                    0.008f),
                new Color(0.64f, 0.36f, 0.21f));
            return bottle;
        }

        private static Transform BuildChickenEgg(
            Transform parent,
            Vector3 availableSize,
            string rootPrefix)
        {
            Transform eggRoot = CreateRoot(
                rootPrefix + " Chicken Egg",
                parent);
            float eggHeight = Mathf.Min(
                0.15f,
                availableSize.y * 0.62f);
            float eggWidth = Mathf.Min(
                0.105f,
                Mathf.Min(
                    availableSize.x * 0.42f,
                    availableSize.z * 0.42f));
            const float floor = 0.010f;
            float cartonWidth = Mathf.Min(
                0.20f,
                availableSize.x * 0.84f);
            float cartonDepth = Mathf.Min(
                0.16f,
                availableSize.z * 0.78f);
            float cartonHeight = Mathf.Min(
                0.045f,
                availableSize.y * 0.16f);

            CreateBox(
                "Chicken Egg Carton Base",
                eggRoot,
                new Vector3(0f, floor + cartonHeight * 0.25f, 0f),
                new Vector3(
                    cartonWidth,
                    cartonHeight * 0.5f,
                    cartonDepth),
                new Color(0.40f, 0.34f, 0.22f));
            CreateBox(
                "Chicken Egg Carton Left Flap",
                eggRoot,
                new Vector3(
                    -cartonWidth * 0.43f,
                    floor + cartonHeight * 0.67f,
                    0f),
                new Vector3(
                    cartonWidth * 0.16f,
                    cartonHeight,
                    cartonDepth),
                new Color(0.48f, 0.40f, 0.27f));
            CreateBox(
                "Chicken Egg Carton Right Flap",
                eggRoot,
                new Vector3(
                    cartonWidth * 0.43f,
                    floor + cartonHeight * 0.67f,
                    0f),
                new Vector3(
                    cartonWidth * 0.16f,
                    cartonHeight,
                    cartonDepth),
                new Color(0.48f, 0.40f, 0.27f));
            CreateLowPolyEgg(
                "Chicken Egg Shell",
                eggRoot,
                new Vector3(
                    0f,
                    floor + cartonHeight * 0.42f +
                    eggHeight * 0.5f,
                    0f),
                new Vector3(eggWidth, eggHeight, eggWidth),
                new Color(0.78f, 0.70f, 0.53f));
            CreateBox(
                "Chicken Egg Shell Speck",
                eggRoot,
                new Vector3(
                    -eggWidth * 0.19f,
                    floor + cartonHeight * 0.42f +
                    eggHeight * 0.59f,
                    -eggWidth * 0.43f),
                new Vector3(
                    eggWidth * 0.12f,
                    eggHeight * 0.06f,
                    0.006f),
                new Color(0.45f, 0.34f, 0.23f));
            return eggRoot;
        }

        private static Transform BuildOpenStewCan(
            Transform parent,
            Vector3 availableSize,
            string rootPrefix)
        {
            Transform can = CreateRoot(
                rootPrefix + " Open Stew Can",
                parent);
            float height = Mathf.Min(
                0.17f,
                availableSize.y * 0.58f);
            float diameter = Mathf.Min(
                0.21f,
                Mathf.Min(
                    availableSize.x * 0.65f,
                    availableSize.z * 0.67f));
            const float floor = 0.012f;
            float centerY = floor + height * 0.5f;

            CreateCylinder(
                "Open Stew Can Tin Body",
                can,
                new Vector3(0f, centerY, 0f),
                new Vector3(diameter, height * 0.5f, diameter),
                new Color(0.40f, 0.41f, 0.36f));
            CreateCylinder(
                "Open Stew Can Paper Label",
                can,
                new Vector3(0f, centerY, 0f),
                new Vector3(
                    diameter * 1.018f,
                    height * 0.31f,
                    diameter * 1.018f),
                new Color(0.51f, 0.25f, 0.12f));
            CreateBox(
                "Open Stew Can Label Mark",
                can,
                new Vector3(
                    0f,
                    centerY,
                    -diameter * 0.512f),
                new Vector3(
                    diameter * 0.58f,
                    height * 0.16f,
                    0.008f),
                new Color(0.69f, 0.60f, 0.35f));
            CreateCylinder(
                "Open Stew Can Top Rim",
                can,
                new Vector3(0f, floor + height + 0.008f, 0f),
                new Vector3(
                    diameter * 1.08f,
                    0.009f,
                    diameter * 1.08f),
                Metal);
            CreateCylinder(
                "Open Stew Can Visible Stew",
                can,
                new Vector3(0f, floor + height + 0.019f, 0f),
                new Vector3(
                    diameter * 0.86f,
                    0.007f,
                    diameter * 0.86f),
                new Color(0.34f, 0.16f, 0.07f));
            CreateStewChunks(can, diameter, floor + height + 0.032f);

            GameObject lid = CreateCylinder(
                "Open Stew Can Bent Lid",
                can,
                new Vector3(
                    0f,
                    floor + height + diameter * 0.29f,
                    diameter * 0.34f),
                new Vector3(
                    diameter * 0.92f,
                    0.007f,
                    diameter * 0.92f),
                new Color(0.48f, 0.50f, 0.47f));
            lid.transform.localRotation = Quaternion.Euler(58f, 0f, 0f);
            GameObject pullTab = CreateBox(
                "Open Stew Can Pull Tab",
                can,
                new Vector3(
                    0f,
                    floor + height + diameter * 0.34f,
                    diameter * 0.20f),
                new Vector3(
                    diameter * 0.24f,
                    0.012f,
                    diameter * 0.12f),
                DeepRust);
            pullTab.transform.localRotation =
                Quaternion.Euler(58f, 0f, 0f);
            return can;
        }

        private static Transform BuildClosedStewCan(
            Transform parent,
            Vector3 availableSize,
            string rootPrefix)
        {
            Transform can = CreateRoot(
                rootPrefix + " Closed Stew Can",
                parent);
            float height = Mathf.Min(
                0.17f,
                availableSize.y * 0.58f);
            float diameter = Mathf.Min(
                0.21f,
                Mathf.Min(
                    availableSize.x * 0.65f,
                    availableSize.z * 0.67f));
            const float floor = 0.012f;
            float centerY = floor + height * 0.5f;

            CreateCylinder(
                "Closed Stew Can Tin Body",
                can,
                new Vector3(0f, centerY, 0f),
                new Vector3(diameter, height * 0.5f, diameter),
                new Color(0.40f, 0.41f, 0.36f));
            CreateCylinder(
                "Closed Stew Can Paper Label",
                can,
                new Vector3(0f, centerY, 0f),
                new Vector3(
                    diameter * 1.018f,
                    height * 0.31f,
                    diameter * 1.018f),
                new Color(0.43f, 0.17f, 0.08f));
            CreateBox(
                "Closed Stew Can Meat Product Mark",
                can,
                new Vector3(0f, centerY, -diameter * 0.512f),
                new Vector3(
                    diameter * 0.62f,
                    height * 0.17f,
                    0.008f),
                new Color(0.73f, 0.62f, 0.33f));
            CreateCylinder(
                "Closed Stew Can Sealed Lid",
                can,
                new Vector3(0f, floor + height + 0.008f, 0f),
                new Vector3(
                    diameter * 1.08f,
                    0.010f,
                    diameter * 1.08f),
                new Color(0.48f, 0.50f, 0.47f));
            CreateCylinder(
                "Closed Stew Can Bottom Rim",
                can,
                new Vector3(0f, floor, 0f),
                new Vector3(
                    diameter * 1.06f,
                    0.008f,
                    diameter * 1.06f),
                Metal);
            CreateBox(
                "Closed Stew Can Pull Tab",
                can,
                new Vector3(
                    0f,
                    floor + height + 0.021f,
                    -diameter * 0.16f),
                new Vector3(
                    diameter * 0.24f,
                    0.012f,
                    diameter * 0.11f),
                DeepRust);
            return can;
        }

        private static Transform BuildInstantNoodles(
            Transform parent,
            Vector3 availableSize,
            string rootPrefix)
        {
            Transform packet = CreateRoot(
                rootPrefix + " Instant Noodles",
                parent);
            float width = Mathf.Min(0.34f, availableSize.x * 0.86f);
            float height = Mathf.Min(0.075f, availableSize.y * 0.20f);
            float depth = Mathf.Min(0.26f, availableSize.z * 0.78f);
            const float floor = 0.012f;

            CreateBox(
                "Instant Noodles Crumpled Packet",
                packet,
                new Vector3(0f, floor + height * 0.5f, 0f),
                new Vector3(width, height, depth),
                new Color(0.72f, 0.31f, 0.075f));
            CreateBox(
                "Instant Noodles Pale Label",
                packet,
                new Vector3(0f, floor + height + 0.004f, 0f),
                new Vector3(width * 0.68f, 0.008f, depth * 0.68f),
                new Color(0.78f, 0.70f, 0.45f));
            CreateBox(
                "Instant Noodles Chicken Stripe",
                packet,
                new Vector3(0f, floor + height + 0.009f, -depth * 0.10f),
                new Vector3(width * 0.55f, 0.006f, depth * 0.10f),
                new Color(0.38f, 0.16f, 0.055f));
            CreateBox(
                "Instant Noodles Left Crimp",
                packet,
                new Vector3(-width * 0.47f, floor + height * 0.5f, 0f),
                new Vector3(width * 0.07f, height * 1.12f, depth),
                new Color(0.54f, 0.19f, 0.045f));
            CreateBox(
                "Instant Noodles Right Crimp",
                packet,
                new Vector3(width * 0.47f, floor + height * 0.5f, 0f),
                new Vector3(width * 0.07f, height * 1.12f, depth),
                new Color(0.54f, 0.19f, 0.045f));
            return packet;
        }

        private static Transform BuildDayOldLoaf(
            Transform parent,
            Vector3 availableSize,
            string rootPrefix)
        {
            Transform loaf = CreateRoot(
                rootPrefix + " Day Old Loaf",
                parent);
            float width = Mathf.Min(0.34f, availableSize.x * 0.84f);
            float height = Mathf.Min(0.17f, availableSize.y * 0.38f);
            float depth = Mathf.Min(0.20f, availableSize.z * 0.68f);
            const float floor = 0.012f;

            CreateBox(
                "Day Old Loaf Dark Crust",
                loaf,
                new Vector3(0f, floor + height * 0.42f, 0f),
                new Vector3(width, height * 0.84f, depth),
                new Color(0.43f, 0.23f, 0.085f));
            CreateBox(
                "Day Old Loaf Raised Crust",
                loaf,
                new Vector3(0f, floor + height * 0.86f, 0f),
                new Vector3(width * 0.86f, height * 0.28f, depth * 0.92f),
                new Color(0.58f, 0.34f, 0.13f));
            CreateBox(
                "Day Old Loaf Cut End",
                loaf,
                new Vector3(-width * 0.505f, floor + height * 0.46f, 0f),
                new Vector3(0.009f, height * 0.70f, depth * 0.82f),
                new Color(0.69f, 0.54f, 0.31f));
            for (int index = 0; index < 3; index++)
            {
                GameObject score = CreateBox(
                    $"Day Old Loaf Score {index + 1}",
                    loaf,
                    new Vector3(
                        -width * 0.22f + index * width * 0.22f,
                        floor + height * 1.015f,
                        0f),
                    new Vector3(
                        width * 0.055f,
                        0.009f,
                        depth * 0.72f),
                    new Color(0.30f, 0.14f, 0.045f));
                score.transform.localRotation =
                    Quaternion.Euler(0f, 0f, -18f);
            }

            CreateBox(
                "Day Old Loaf Paper Band",
                loaf,
                new Vector3(width * 0.31f, floor + height * 0.50f, 0f),
                new Vector3(width * 0.19f, height * 1.02f, depth * 1.03f),
                new Color(0.55f, 0.49f, 0.35f));
            return loaf;
        }

        private static void CreateStewChunks(
            Transform parent,
            float diameter,
            float y)
        {
            Vector3 size = new Vector3(
                diameter * 0.19f,
                diameter * 0.07f,
                diameter * 0.17f);
            CreateBox(
                "Open Stew Can Meat Chunk 1",
                parent,
                new Vector3(-diameter * 0.18f, y, -diameter * 0.07f),
                size,
                new Color(0.43f, 0.22f, 0.10f));
            CreateBox(
                "Open Stew Can Meat Chunk 2",
                parent,
                new Vector3(diameter * 0.13f, y, diameter * 0.10f),
                size * 0.82f,
                new Color(0.48f, 0.25f, 0.11f));
            CreateBox(
                "Open Stew Can Fat Chunk",
                parent,
                new Vector3(
                    diameter * 0.12f,
                    y + 0.004f,
                    -diameter * 0.16f),
                size * 0.60f,
                new Color(0.64f, 0.49f, 0.27f));
        }

        private static GameObject CreateLowPolyEgg(
            string name,
            Transform parent,
            Vector3 position,
            Vector3 size,
            Color color)
        {
            const int sideCount = 8;
            float[] ringY =
            {
                -0.50f,
                -0.38f,
                -0.12f,
                0.16f,
                0.38f,
                0.50f
            };
            float[] ringRadius =
            {
                0.035f,
                0.33f,
                0.48f,
                0.43f,
                0.25f,
                0.018f
            };
            var vertices = new Vector3[ringY.Length * sideCount];
            var triangles = new int[(ringY.Length - 1) * sideCount * 6];
            int triangle = 0;
            for (int ring = 0; ring < ringY.Length; ring++)
            {
                for (int side = 0; side < sideCount; side++)
                {
                    float angle = side * Mathf.PI * 2f / sideCount;
                    vertices[ring * sideCount + side] = new Vector3(
                        Mathf.Cos(angle) * ringRadius[ring],
                        ringY[ring],
                        Mathf.Sin(angle) * ringRadius[ring]);
                    if (ring >= ringY.Length - 1)
                    {
                        continue;
                    }

                    int next = (side + 1) % sideCount;
                    int lower = ring * sideCount + side;
                    int lowerNext = ring * sideCount + next;
                    int upper = (ring + 1) * sideCount + side;
                    int upperNext = (ring + 1) * sideCount + next;
                    triangles[triangle++] = lower;
                    triangles[triangle++] = upper;
                    triangles[triangle++] = upperNext;
                    triangles[triangle++] = lower;
                    triangles[triangle++] = upperNext;
                    triangles[triangle++] = lowerNext;
                }
            }

            var mesh = new Mesh
            {
                name = "Inventory Shared Low Poly Egg",
                hideFlags = HideFlags.HideAndDontSave,
                vertices = vertices,
                triangles = triangles
            };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            mesh.UploadMeshData(true);

            GameObject egg = new GameObject(name);
            egg.transform.SetParent(parent, false);
            egg.transform.localPosition = position;
            egg.transform.localScale = size;
            MeshFilter filter = egg.AddComponent<MeshFilter>();
            filter.sharedMesh = mesh;
            MeshRenderer renderer = egg.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = RuntimePrimitiveFactory.DefaultMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.On;
            renderer.receiveShadows = true;
            RuntimePrimitiveFactory.SetColor(renderer, color);
            egg.AddComponent<RuntimeGeneratedMeshOwner>().Initialize(mesh);
            return egg;
        }

        private static Transform CreateRoot(
            string name,
            Transform parent)
        {
            Transform root = new GameObject(name).transform;
            root.SetParent(parent, false);
            return root;
        }

        private static GameObject CreateBox(
            string name,
            Transform parent,
            Vector3 position,
            Vector3 size,
            Color color)
        {
            return RuntimePrimitiveFactory.CreateBox(
                name,
                parent,
                position,
                size,
                color,
                false);
        }

        private static GameObject CreateCylinder(
            string name,
            Transform parent,
            Vector3 position,
            Vector3 size,
            Color color)
        {
            return RuntimePrimitiveFactory.CreateCylinder(
                name,
                parent,
                position,
                size,
                color,
                false);
        }

        private static bool IsPositiveFinite(Vector3 value)
        {
            return IsPositiveFinite(value.x) &&
                   IsPositiveFinite(value.y) &&
                   IsPositiveFinite(value.z);
        }

        private static bool IsPositiveFinite(float value)
        {
            return value > 0f &&
                   !float.IsNaN(value) &&
                   !float.IsInfinity(value);
        }
    }
}
