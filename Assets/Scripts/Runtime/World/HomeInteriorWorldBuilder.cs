using System;
using System.Collections.Generic;
using UnityEngine;

namespace BarPromenade
{
    public static class HomeInteriorWorldBuilder
    {
        // The bed is layered, so it has no single "surface". The mattress is
        // the one the hero's weight actually lands on, both sitting on the
        // edge and lying down, and the bedding is kept clear of him rather
        // than left for him to sink through. Derived from the boxes below so
        // the number cannot drift away from the geometry.
        internal const float BedMattressCenterHeight = 0.47f;
        internal const float BedMattressThickness = 0.18f;
        internal const float BedMattressSurfaceHeight =
            BedMattressCenterHeight + (BedMattressThickness * 0.5f);

        // The bedding gives under his weight: the mattress top is a grid that
        // dents under the sleeper, and the sleeping hip target descends by the
        // same depth so he lies in the dent instead of hovering over it. The
        // bedside seat deliberately takes no dent — its hip height is pinned
        // by both boots on the floor, so a dent there could only open a gap.
        internal const float BedSleeperSinkDepth = 0.10f;
        internal const float BedPillowSinkDepth = 0.070f;

        // The pillow is not decoration: its rest top sits one pillow-dent
        // above where the sunken sleep pose puts the back of the hero's head,
        // so the head lies in the dented pillow rather than inside a rigid
        // one. It follows the clip; the clip never dodges it.
        internal const float BedPillowThickness = 0.14f;
        // Hero V2's continuous jacket reaches farther headward than the old
        // rigid torso. Keep the near pillow seam clear of that shoulder.
        internal const float BedPillowHeadwardOffset = 0.11f;
        internal const float BedPillowSurfaceHeight =
            HomeBedInteractionPlan.SleepingHipHeight -
            PlayerCharacterDimensions.SupineHeadSupportOffset +
            BedPillowSinkDepth;
        internal const float BedPillowCenterHeight =
            BedPillowSurfaceHeight - (BedPillowThickness * 0.5f);
        internal const float KitchenDressingSurfaceHeight = 1.03f;
        private const float CounterFrontLip = .04f;
        internal const float TableDressingSurfaceHeight = 0.83f;
        internal const float BookcaseDressingSurfaceHeight = 2.25f;
        internal const string BedOccluderId = "home.furniture.bed";
        internal const string KitchenLeftOccluderId =
            "home.furniture.kitchen.left";
        internal const string KitchenRightOccluderId =
            "home.furniture.kitchen.right";
        internal const string RefrigeratorOccluderId =
            "home.furniture.refrigerator";
        internal const string SofaOccluderId = "home.furniture.sofa";
        internal const string TableOccluderId = "home.furniture.table";
        internal const string BookcaseOccluderId =
            "home.furniture.bookcase";
        internal const string CameraJunkOccluderId =
            "home.furniture.camera-junk";

        private const float FurnitureMinimumVisibility = 0.23f;
        private const float InteractiveMinimumVisibility = 0.23f;

        private static readonly Color Floor =
            new Color(0.115f, 0.085f, 0.065f);
        private static readonly Color Wall =
            new Color(0.255f, 0.225f, 0.175f);
        private static readonly Color Ceiling =
            new Color(0.16f, 0.14f, 0.11f);
        private static readonly Color Trim =
            new Color(0.37f, 0.27f, 0.16f);
        private static readonly Color DarkWood =
            new Color(0.115f, 0.055f, 0.036f);
        private static readonly Color Fabric =
            new Color(0.14f, 0.20f, 0.18f);
        private static readonly Color DirtyLinen =
            new Color(0.43f, 0.39f, 0.29f);

        private static readonly Vector3 EntryDoorLampPosition =
            new Vector3(0f, 2.48f, -3.84f);

        public static Transform Build(
            Transform parent,
            HomeInteriorLayoutPlan plan)
        {
            return Build(
                parent,
                plan,
                null,
                null);
        }

        public static Transform Build(
            Transform parent,
            HomeInteriorLayoutPlan plan,
            HomeBalconyLayoutPlan balcony)
        {
            return Build(
                parent,
                plan,
                balcony,
                null);
        }

        public static Transform Build(
            Transform parent,
            HomeInteriorLayoutPlan plan,
            HomeBalconyLayoutPlan balcony,
            HomeExteriorContextPlan exterior)
        {
            return Build(
                parent,
                plan,
                balcony,
                exterior,
                out _);
        }

        public static Transform Build(
            Transform parent,
            HomeInteriorLayoutPlan plan,
            HomeBalconyLayoutPlan balcony,
            HomeExteriorContextPlan exterior,
            out CityNightWorldResult exteriorNight)
        {
            Transform result = null;
            CityNightWorldResult night = null;
            RuntimeComposition.RunSynchronously(BuildSteps(parent, plan, balcony, exterior,
                (built, lights) => { result = built; night = lights; }));
            exteriorNight = night;
            return result;
        }

        internal static System.Collections.IEnumerator BuildSteps(Transform parent, HomeInteriorLayoutPlan plan,
            HomeBalconyLayoutPlan balcony, HomeExteriorContextPlan exterior, Action<Transform, CityNightWorldResult> ready)
        {
            CityNightWorldResult exteriorNight = null;
            if (parent == null)
            {
                throw new ArgumentNullException(nameof(parent));
            }

            HomeInteriorLayoutValidator.ValidateOrThrow(plan);
            if (balcony != null)
            {
                HomeBalconyLayoutValidator.ValidateOrThrow(
                    plan,
                    balcony);
            }

            if (exterior != null && balcony == null)
            {
                throw new ArgumentException(
                    "A home exterior view requires a balcony layout.",
                    nameof(exterior));
            }

            HomeRefrigeratorPlan refrigeratorPlan =
                HomeRefrigeratorPlan.Create(plan);

            Transform room =
                new GameObject("Home Interior").transform;
            room.SetParent(parent, false);
            HomeApartmentDressing dressing = room.gameObject.AddComponent<HomeApartmentDressing>();
            HomeOcclusionRegistry occlusionRegistry =
                room.gameObject.AddComponent<HomeOcclusionRegistry>();
            BuildShell(room, plan, balcony);
            BuildPracticalFixtures(room);
            yield return new CompositionStep("entry", .1f);
            for (int index = 0;
                 index < plan.Furniture.Count;
                 index++)
            {
                HomeFurnitureKind kind =
                    plan.Furniture[index].Kind;
                if (kind == HomeFurnitureKind.Toilet ||
                    kind == HomeFurnitureKind.Shower ||
                    kind == HomeFurnitureKind.Sink)
                {
                    continue;
                }

                BuildFurniture(
                    room,
                    plan.Furniture[index],
                    refrigeratorPlan,
                    occlusionRegistry);
                yield return new CompositionStep("furniture", .3f);
            }

            HomeBathroomBuilder.Build(
                room,
                plan,
                occlusionRegistry);
            HomeBathroomMirrorOpeningBuilder.Build(room);
            yield return new CompositionStep("bathroom", .5f);
            if (balcony != null)
            {
                HomeBalconyWorldBuilder.Build(
                    room,
                    plan,
                    balcony,
                    occlusionRegistry);
            }

            if (exterior != null)
            {
                yield return HomeExteriorViewBuilder.BuildSteps(room, balcony, exterior,
                    !parent.gameObject.activeInHierarchy, (_, lights) => exteriorNight = lights);
            }

            yield return new CompositionStep("exterior", .7f);
            dressing.Build(plan, balcony, occlusionRegistry);

            Transform kitchenDiffuser = room.Find("Home Kitchen Task Diffuser");
            if (kitchenDiffuser != null && kitchenDiffuser.TryGetComponent(out Renderer taskRenderer))
            {
                taskRenderer.sharedMaterial = CityNightResources.EmissiveMaterial;
                RuntimePrimitiveFactory.SetColor(taskRenderer, new Color(1.62f, 1.50f, 1.29f));
                dressing.RefreshRegisteredSurface(taskRenderer);
                taskRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                taskRenderer.receiveShadows = false;
            }

            ready(room, exteriorNight);
        }

        private static void BuildShell(
            Transform room,
            HomeInteriorLayoutPlan plan,
            HomeBalconyLayoutPlan balcony)
        {
            float halfDepth = plan.RoomSize.y * 0.5f;
            Rect shell = plan.RoomBounds;
            float wallThickness =
                PlayerHomeBalconyGeometry.WallThickness;
            FootstepGround.Stamp(
                HomeSurfacePrimitives.CreateBox(
                    "Home Floor",
                    room,
                    new Vector3(shell.center.x, -0.08f, shell.center.y),
                    new Vector3(
                        plan.RoomSize.x,
                        0.16f,
                        plan.RoomSize.y),
                    Floor,
                    HomeSurfaceKind.PlankFloor,
                    SurfaceProjection.BoxXZ),
                FootstepGroundKind.Wood);
            GameObject ceiling =
                HomeSurfacePrimitives.CreateBox(
                    "Home Ceiling",
                    room,
                    new Vector3(
                        shell.center.x,
                        plan.RoomHeight + 0.04f,
                        0f),
                    new Vector3(
                        plan.RoomSize.x +
                        wallThickness * 2f,
                        0.16f,
                        plan.RoomSize.y +
                        wallThickness * 2f),
                    Ceiling,
                    HomeSurfaceKind.CeilingPlaster,
                    SurfaceProjection.BoxXZ,
                    false);
            Renderer ceilingRenderer =
                ceiling.GetComponent<Renderer>();
            ceilingRenderer.shadowCastingMode =
                UnityEngine.Rendering
                    .ShadowCastingMode.Off;
            ceilingRenderer.receiveShadows = false;
            HomeSurfacePrimitives.CreateBox(
                "Home Back Wall",
                room,
                new Vector3(
                    shell.center.x,
                    plan.RoomHeight * 0.5f,
                    halfDepth),
                new Vector3(
                    plan.RoomSize.x,
                    plan.RoomHeight,
                    wallThickness),
                Wall,
                HomeSurfaceKind.Wallpaper,
                SurfaceProjection.BoxXY);
            HomeSurfacePrimitives.CreateBox(
                "Home Left Wall",
                room,
                new Vector3(
                    shell.xMin,
                    plan.RoomHeight * 0.5f,
                    0f),
                new Vector3(
                    wallThickness,
                    plan.RoomHeight,
                    plan.RoomSize.y),
                Wall,
                HomeSurfaceKind.Wallpaper,
                SurfaceProjection.BoxZY);
            if (balcony == null)
            {
                HomeSurfacePrimitives.CreateBox(
                    "Home Right Wall",
                    room,
                    new Vector3(
                        shell.xMax,
                        plan.RoomHeight * 0.5f,
                        0f),
                    new Vector3(
                        wallThickness,
                        plan.RoomHeight,
                        plan.RoomSize.y),
                    Wall,
                    HomeSurfaceKind.Wallpaper,
                    SurfaceProjection.BoxZY);
            }
            else
            {
                BuildBalconyFacadeWall(
                    room,
                    plan,
                    balcony,
                    halfDepth,
                    wallThickness);
                CreateExteriorReturnWall("Home South Exterior Return Wall", room,
                    PlayerHomeBalconyGeometry.HomeFacadeX, -halfDepth, plan.RoomHeight,
                    PlayerHomeBalconyGeometry.BalconyDepth + .65f, wallThickness);
            }
            HomeSurfacePrimitives.CreateBox(
                "Home Entry Wall Left",
                room,
                new Vector3(
                    (shell.xMin - 1.30f) * 0.5f,
                    plan.RoomHeight * 0.5f,
                    -halfDepth),
                new Vector3(
                    -1.30f - shell.xMin,
                    plan.RoomHeight,
                    wallThickness),
                Wall,
                HomeSurfaceKind.Wallpaper,
                SurfaceProjection.BoxXY);
            HomeSurfacePrimitives.CreateBox(
                "Home Entry Wall Right",
                room,
                new Vector3(
                    (shell.xMax + 1.30f) * 0.5f,
                    plan.RoomHeight * 0.5f,
                    -halfDepth),
                new Vector3(
                    shell.xMax - 1.30f,
                    plan.RoomHeight,
                    wallThickness),
                Wall,
                HomeSurfaceKind.Wallpaper,
                SurfaceProjection.BoxXY);
            HomeSurfacePrimitives.CreateBox(
                "Home Entry Lintel",
                room,
                new Vector3(
                    0f,
                    (plan.RoomHeight + 2.64f) * 0.5f,
                    -halfDepth),
                new Vector3(
                    2.60f,
                    plan.RoomHeight - 2.64f,
                    wallThickness),
                Trim,
                HomeSurfaceKind.Wallpaper,
                SurfaceProjection.BoxXY);
            const float entryOpeningHalfWidth = 1.30f;
            const float exitDoorWidth = ApartmentEntranceDoor.FrameWidth;
            const float exitDoorHeight = ApartmentEntranceDoor.FrameHeight;
            const float entryLintelBottom = 2.64f;
            float sideInfillWidth =
                entryOpeningHalfWidth -
                exitDoorWidth * 0.5f;
            float sideInfillCenter =
                exitDoorWidth * 0.5f +
                sideInfillWidth * 0.5f;
            HomeSurfacePrimitives.CreateBox(
                "Home Entry Wall Left Door Infill",
                room,
                new Vector3(
                    -sideInfillCenter,
                    entryLintelBottom * 0.5f,
                    -halfDepth),
                new Vector3(
                    sideInfillWidth,
                    entryLintelBottom,
                    wallThickness),
                Wall,
                HomeSurfaceKind.Wallpaper,
                SurfaceProjection.BoxXY);
            HomeSurfacePrimitives.CreateBox(
                "Home Entry Wall Right Door Infill",
                room,
                new Vector3(
                    sideInfillCenter,
                    entryLintelBottom * 0.5f,
                    -halfDepth),
                new Vector3(
                    sideInfillWidth,
                    entryLintelBottom,
                    wallThickness),
                Wall,
                HomeSurfaceKind.Wallpaper,
                SurfaceProjection.BoxXY);
            HomeSurfacePrimitives.CreateBox(
                "Home Entry Door Transom Infill",
                room,
                new Vector3(
                    0f,
                    exitDoorHeight +
                    (entryLintelBottom -
                     exitDoorHeight) *
                    0.5f,
                    -halfDepth),
                new Vector3(
                    exitDoorWidth,
                    entryLintelBottom -
                    exitDoorHeight,
                    wallThickness),
                Wall,
                HomeSurfaceKind.Wallpaper,
                SurfaceProjection.BoxXY);
            // No collider - the hero stands on the boards beneath - so the
            // rug tells the footstep about itself by footprint.
            FootstepGroundOverlay.AddForPrimitiveBox(
                HomeSurfacePrimitives.CreateBox(
                    "Home Entry Rug",
                    room,
                    new Vector3(0f, 0.015f, -2.65f),
                    new Vector3(1.55f, 0.03f, 1.35f),
                    new Color(0.22f, 0.075f, 0.065f),
                    HomeSurfaceKind.Rug,
                    SurfaceProjection.BoxXZ,
                    false),
                FootstepGroundKind.Carpet);
            ApartmentEntranceDoor.Create(room, new Vector3(0f, 0f, -halfDepth), "Home Entrance Door");
        }

        private static void BuildBalconyFacadeWall(
            Transform room,
            HomeInteriorLayoutPlan plan,
            HomeBalconyLayoutPlan balcony,
            float halfDepth,
            float wallThickness)
        {
            float facadeX =
                PlayerHomeBalconyGeometry.HomeFacadeX;
            float windowMinimum =
                balcony.WindowCenter.z -
                balcony.WindowSize.z * 0.5f;
            float windowMaximum =
                balcony.WindowCenter.z +
                balcony.WindowSize.z * 0.5f;
            float doorMinimum =
                balcony.DoorCenter.z -
                balcony.DoorSize.z * 0.5f;
            float doorMaximum =
                balcony.DoorCenter.z +
                balcony.DoorSize.z * 0.5f;

            CreateFacadePier(
                "Home Right Wall South Pier",
                room,
                facadeX,
                -halfDepth,
                windowMinimum,
                plan.RoomHeight,
                wallThickness);
            CreateFacadePier(
                "Home Right Wall Middle Pier",
                room,
                facadeX,
                windowMaximum,
                doorMinimum,
                plan.RoomHeight,
                wallThickness);
            CreateFacadePier(
                "Home Right Wall North Pier",
                room,
                facadeX,
                doorMaximum,
                halfDepth,
                plan.RoomHeight,
                wallThickness);

            float windowBottom =
                balcony.WindowCenter.y -
                balcony.WindowSize.y * 0.5f;
            float windowTop =
                balcony.WindowCenter.y +
                balcony.WindowSize.y * 0.5f;
            CreateFacadeHorizontalSegment(
                "Home Right Wall Window Sill",
                room,
                facadeX,
                balcony.WindowCenter.z,
                windowBottom,
                balcony.WindowSize.z,
                wallThickness);
            CreateFacadeHorizontalSegment(
                "Home Right Wall Window Lintel",
                room,
                facadeX,
                balcony.WindowCenter.z,
                plan.RoomHeight - windowTop,
                balcony.WindowSize.z,
                wallThickness,
                windowTop);
            CreateFacadeHorizontalSegment(
                "Home Right Wall Door Lintel",
                room,
                facadeX,
                balcony.DoorCenter.z,
                plan.RoomHeight - balcony.DoorSize.y,
                balcony.DoorSize.z,
                wallThickness,
                balcony.DoorSize.y);

        }

        private static void CreateExteriorReturnWall(
            string name,
            Transform room,
            float facadeX,
            float z,
            float roomHeight,
            float depth,
            float wallThickness)
        {
            HomeSurfacePrimitives.CreateBox(
                name,
                room,
                new Vector3(
                    facadeX + depth * 0.5f,
                    roomHeight * 0.5f,
                    z),
                new Vector3(
                    depth,
                    roomHeight,
                    wallThickness),
                Wall,
                HomeSurfaceKind.Concrete,
                SurfaceProjection.BoxXY,
                false);
        }

        private static void CreateFacadePier(
            string name,
            Transform room,
            float facadeX,
            float minimumZ,
            float maximumZ,
            float roomHeight,
            float wallThickness)
        {
            float depth = maximumZ - minimumZ;
            if (depth <= 0f)
            {
                return;
            }

            HomeSurfacePrimitives.CreateBox(
                name,
                room,
                new Vector3(
                    facadeX,
                    roomHeight * 0.5f,
                    (minimumZ + maximumZ) * 0.5f),
                new Vector3(
                    wallThickness,
                    roomHeight,
                    depth),
                Wall,
                HomeSurfaceKind.Wallpaper,
                SurfaceProjection.BoxZY);
        }

        private static void CreateFacadeHorizontalSegment(
            string name,
            Transform room,
            float facadeX,
            float centerZ,
            float height,
            float depth,
            float wallThickness,
            float bottom = 0f)
        {
            if (height <= 0f)
            {
                return;
            }

            HomeSurfacePrimitives.CreateBox(
                name,
                room,
                new Vector3(
                    facadeX,
                    bottom + height * 0.5f,
                    centerZ),
                new Vector3(
                    wallThickness,
                    height,
                    depth),
                Wall,
                HomeSurfaceKind.Wallpaper,
                SurfaceProjection.BoxZY);
        }

        private static void BuildPracticalFixtures(
            Transform room)
        {
            Vector3 mainBulb =
                HomeInteriorAtmosphere.MainEmitterPosition;
            HomeAuthoredVisualFactory.CreateCylinder(
                "Home Main Lamp Shade",
                room,
                mainBulb + Vector3.up * 0.31f,
                new Vector3(0.58f, 0.11f, 0.58f),
                new Color(0.105f, 0.07f, 0.045f),
                false);
            HomeAuthoredVisualFactory.CreateCylinder(
                "Home Main Lamp Socket",
                room,
                mainBulb + Vector3.up * 0.17f,
                new Vector3(0.11f, 0.07f, 0.11f),
                new Color(0.075f, 0.055f, 0.040f),
                false);
            GameObject bulb = HomeAuthoredVisualFactory.CreateCylinder(
                "Home Main Dirty Bulb",
                room,
                mainBulb,
                new Vector3(0.22f, 0.12f, 0.22f),
                new Color(3.20f, 1.45f, 0.38f),
                CityNightResources.EmissiveMaterial,
                false);
            AddPracticalHalo(
                bulb.transform,
                "Home Main Bulb Halo",
                0.32f,
                0.74f,
                new Color(1f, 0.58f, 0.24f, 0.12f),
                new Color(0.78f, 0.30f, 0.08f, 0.035f));
            HomeAuthoredVisualFactory.CreateCylinder(
                "Home Main Lamp Wire",
                room,
                new Vector3(
                    mainBulb.x,
                    HomeInteriorLayoutPlanner.RoomHeight - 0.105f,
                    mainBulb.z),
                new Vector3(0.028f, 0.075f, 0.028f),
                new Color(0.045f, 0.038f, 0.032f),
                false);
            HomeAuthoredVisualFactory.CreateCylinder(
                "Home Main Lamp Ceiling Rose",
                room,
                new Vector3(
                    mainBulb.x,
                    HomeInteriorLayoutPlanner.RoomHeight - 0.05f,
                    mainBulb.z),
                new Vector3(0.22f, 0.055f, 0.22f),
                new Color(0.075f, 0.055f, 0.040f),
                false);

            HomeAuthoredVisualFactory.CreateBox(
                "Home Bathroom Cold Fixture",
                room,
                HomeInteriorAtmosphere.BathroomEmitterPosition +
                new Vector3(0f, 0.04f, 0.065f),
                new Vector3(1.00f, 0.18f, 0.10f),
                new Color(0.14f, 0.17f, 0.16f),
                false);
            Color coldTubeColor = new Color(1.35f, 2.40f, 2.20f);
            GameObject coldTube = HomeAuthoredVisualFactory.CreateBox(
                "Home Bathroom Cold Tube",
                room,
                HomeInteriorAtmosphere.BathroomEmitterPosition,
                new Vector3(0.80f, 0.09f, 0.035f),
                coldTubeColor,
                CityNightResources.EmissiveMaterial,
                false);
            CityLightHalo bathroomHalo = AddPracticalHalo(
                coldTube.transform,
                "Home Bathroom Tube Halo",
                0.38f,
                0.82f,
                new Color(0.55f, 0.82f, 0.80f, 0.10f),
                new Color(0.20f, 0.52f, 0.52f, 0.028f));
            HomeBathroomLightFixture fixture =
                coldTube.AddComponent<HomeBathroomLightFixture>();
            fixture.Initialize(
                coldTube.GetComponent<Renderer>(),
                bathroomHalo,
                coldTubeColor);

            BuildEntryDoorLamp(room);
        }

        private static void BuildEntryDoorLamp(Transform room)
        {
            Transform lamp =
                new GameObject("Home Entry Door Lamp").transform;
            lamp.SetParent(room, false);
            lamp.localPosition = EntryDoorLampPosition;

            HomeAuthoredVisualFactory.CreateBox(
                "Home Entry Door Lamp Housing",
                lamp,
                Vector3.zero,
                new Vector3(0.34f, 0.14f, 0.065f),
                new Color(0.065f, 0.052f, 0.036f),
                false);
            HomeAuthoredVisualFactory.CreateBox(
                "Home Entry Door Lamp Hood",
                lamp,
                new Vector3(0f, 0.085f, 0.028f),
                new Vector3(0.30f, 0.035f, 0.12f),
                new Color(0.052f, 0.043f, 0.032f),
                false);

            GameObject glow = HomeAuthoredVisualFactory.CreateBox(
                "Home Entry Door Lamp Glow",
                lamp,
                new Vector3(0f, -0.005f, 0.052f),
                new Vector3(0.22f, 0.075f, 0.025f),
                new Color(2.45f, 1.18f, 0.28f),
                CityNightResources.EmissiveMaterial,
                false);
            Renderer glowRenderer = glow.GetComponent<Renderer>();
            glowRenderer.shadowCastingMode =
                UnityEngine.Rendering.ShadowCastingMode.Off;
            glowRenderer.receiveShadows = false;

            AddPracticalHalo(
                glow.transform,
                "Home Entry Door Lamp Halo",
                0.14f,
                0.29f,
                new Color(1f, 0.55f, 0.18f, 0.105f),
                new Color(0.74f, 0.25f, 0.055f, 0.025f));
        }

        private static CityLightHalo AddPracticalHalo(
            Transform emitter,
            string haloName,
            float innerSize,
            float outerSize,
            Color innerColor,
            Color outerColor)
        {
            GameObject haloObject = new GameObject(haloName);
            haloObject.transform.SetParent(emitter.parent, false);
            haloObject.transform.localPosition =
                emitter.localPosition;
            CityLightHalo halo =
                haloObject.AddComponent<CityLightHalo>();
            halo.Initialize(
                CityNightResources.AtmosphereMaterial,
                innerSize,
                outerSize,
                innerColor,
                outerColor);
            return halo;
        }

        private static void BuildFurniture(
            Transform room,
            HomeFurnitureFootprint furniture,
            HomeRefrigeratorPlan refrigeratorPlan,
            HomeOcclusionRegistry occlusionRegistry)
        {
            Rect bounds = furniture.Bounds;
            Vector3 center = new Vector3(
                bounds.center.x,
                0f,
                bounds.center.y);
            switch (furniture.Kind)
            {
                case HomeFurnitureKind.Television:
                case HomeFurnitureKind.Armchair:
                case HomeFurnitureKind.SideTable:
                case HomeFurnitureKind.HallRack:
                case HomeFurnitureKind.WasteBin:
                case HomeFurnitureKind.Radiator:
                    // The passive model shares meshes by finish. Collision stays per item.
                    var solid = new GameObject(furniture.Id);
                    solid.transform.SetParent(room, false);
                    var body = solid.AddComponent<BoxCollider>();
                    body.center = furniture.Center;
                    body.size = new Vector3(bounds.width, furniture.Height, bounds.height);
                    if (furniture.Kind == HomeFurnitureKind.Television)
                    {
                        var receiver = solid.AddComponent<BoxCollider>();
                        receiver.center = new Vector3(bounds.center.x - .035f, .9535f, -3.462f);
                        receiver.size = new Vector3(.806f, .707f, .548f);
                    }
                    break;
                case HomeFurnitureKind.Bed:
                    BuildBed(
                        room,
                        center,
                        bounds,
                        occlusionRegistry);
                    break;
                case HomeFurnitureKind.Kitchen:
                    BuildKitchen(
                        room,
                        bounds,
                        refrigeratorPlan,
                        occlusionRegistry);
                    break;
                case HomeFurnitureKind.Sofa:
                    BuildSofa(
                        room,
                        center,
                        bounds,
                        occlusionRegistry);
                    break;
                case HomeFurnitureKind.Table:
                    BuildTable(
                        room,
                        center,
                        bounds,
                        occlusionRegistry);
                    break;
                case HomeFurnitureKind.Wardrobe:
                    var wardrobe = HomeWardrobeInteraction.Build(room, center, furniture);
                    RegisterFurnitureGroup(occlusionRegistry, "home.furniture.wardrobe",
                        new List<GameObject> { wardrobe.gameObject });
                    break;
                case HomeFurnitureKind.Bookcase:
                    BuildBookcase(
                        room,
                        center,
                        bounds,
                        occlusionRegistry);
                    break;
                case HomeFurnitureKind.CameraCornerJunk:
                    BuildCameraCornerJunk(
                        room,
                        center,
                        bounds,
                        occlusionRegistry);
                    break;
            }
        }

        private static void BuildBed(
            Transform room,
            Vector3 center,
            Rect bounds,
            HomeOcclusionRegistry occlusionRegistry)
        {
            Vector3 roomCenter = center;
            // Keep authored sleep meshes and clips in their measured frame;
            // rotate the entire contact arrangement together toward the room.
            center = Vector3.zero;
            const float depthScale = HomeBedInteractionPlan.FurnitureDepthScale;
            bounds = new Rect(-HomeBedInteractionPlan.FurnitureLength * .5f,
                -HomeBedInteractionPlan.FurnitureDepth * .5f,
                HomeBedInteractionPlan.FurnitureLength, HomeBedInteractionPlan.FurnitureDepth);
            var parts = new List<GameObject>();
            parts.Add(HomeSurfacePrimitives.CreateBox(
                "Home Bed Frame",
                room,
                center + (Vector3.up * 0.22f),
                new Vector3(
                    bounds.width,
                    0.38f,
                    bounds.height),
                DarkWood,
                HomeSurfaceKind.DarkWood,
                SurfaceProjection.BoxXZ));
            parts.Add(HomeSurfacePrimitives.CreateBox(
                "Home Sleeping Sofa Back", room,
                center + new Vector3(0f, 0.80f, 0.755f * depthScale),
                new Vector3(bounds.width, 0.56f, 0.16f * depthScale), Fabric,
                HomeSurfaceKind.Upholstery, SurfaceProjection.BoxXY));
            foreach (float side in new[] { -1f, 1f })
                parts.Add(HomeSurfacePrimitives.CreateBox(
                    side < 0f ? "Home Sleeping Sofa Arm Left" : "Home Sleeping Sofa Arm Right",
                    room, center + new Vector3(side * 1.235f, 0.60f, 0f),
                    new Vector3(0.08f, 0.60f, bounds.height), Fabric,
                    HomeSurfaceKind.Upholstery, SurfaceProjection.BoxZY));
            // The mattress and pillow are deformable grids, not primitive
            // boxes: their tops dent under the sleeping hero and slowly
            // refill after he gets up. The pillow also owns its filled
            // rest profile; both surfaces retain shared bed occlusion.
            parts.Add(
                HomeBedDeformableSurfaceFactory
                    .CreateDeformableSurface(
                        "Home Bed Mattress",
                        room,
                        center +
                        (Vector3.up * BedMattressCenterHeight),
                        new Vector3(
                            bounds.width - 0.16f,
                            BedMattressThickness,
                            bounds.height - 0.18f * depthScale),
                        DirtyLinen,
                        HomeSurfaceKind.BedLinen,
                        SurfaceProjection.BoxXZ,
                        BedSleeperSinkDepth));
            // Shoved against the wall side and down toward the foot, clear of
            // where he lies. An unmade bed still reads; a blanket under the
            // sleeper would only read as a body sunk into it.
            GameObject blanket = HomeSurfacePrimitives.CreateBox(
                "Home Bed Crooked Blanket",
                room,
                center +
                new Vector3(0.45f, 0.60f, 0.44f),
                new Vector3(
                    bounds.width * 0.45f,
                    0.12f,
                    bounds.height * 0.18f),
                new Color(0.17f, 0.255f, 0.23f),
                HomeSurfaceKind.Upholstery,
                SurfaceProjection.BoxXZ,
                false);
            parts.Add(blanket);
            blanket.transform.localRotation =
                Quaternion.Euler(0f, 0f, -2f);
            // The filled crown cups the back of the head while the near
            // seam leaves the Hero V2 jacket and shoulder free to rise.
            parts.Add(
                HomeBedDeformableSurfaceFactory
                    .CreateDeformableSurface(
                        "Home Pillow",
                        room,
                        center +
                        new Vector3(
                            -bounds.width * 0.28f - BedPillowHeadwardOffset,
                            BedPillowCenterHeight,
                            0f),
                        new Vector3(
                            0.62f,
                            BedPillowThickness,
                            1.05f * depthScale),
                        new Color(0.47f, 0.43f, 0.34f),
                        HomeSurfaceKind.BedLinen,
                        SurfaceProjection.BoxXZ,
                        BedPillowSinkDepth));
            Quaternion furnitureRotation = HomeBedInteractionPlan.FurnitureRotation;
            foreach (GameObject part in parts)
            {
                part.transform.localPosition = roomCenter + furnitureRotation * part.transform.localPosition;
                part.transform.localRotation = furnitureRotation * part.transform.localRotation;
            }
            RegisterFurnitureGroup(occlusionRegistry, BedOccluderId, parts);
        }

        private static void BuildKitchen(
            Transform room,
            Rect bounds,
            HomeRefrigeratorPlan refrigeratorPlan,
            HomeOcclusionRegistry occlusionRegistry)
        {
            const float refrigeratorGap = 0.035f;
            Rect footprint = refrigeratorPlan.Footprint;
            Rect leftCounter = Rect.MinMaxRect(
                bounds.xMin,
                bounds.yMin,
                footprint.xMin - refrigeratorGap,
                bounds.yMax);
            Rect rightCounter = Rect.MinMaxRect(
                footprint.xMax + refrigeratorGap,
                bounds.yMin,
                bounds.xMax,
                bounds.yMax);
            List<GameObject> leftParts =
                BuildKitchenCounterSection(
                room,
                "Left",
                leftCounter);
            List<GameObject> rightParts =
                BuildKitchenCounterSection(
                room,
                "Right",
                rightCounter);
            leftParts.Add(HomeSurfacePrimitives.CreateBox(
                "Home Sink",
                room,
                new Vector3(
                    // Locate the bowl from the fixed fridge end, in the authored cutout.
                    leftCounter.xMax - .78988f,
                    1.01f,
                    leftCounter.center.y - CounterFrontLip * .5f),
                new Vector3(
                    Mathf.Min(0.85f, leftCounter.width - 0.16f),
                    0.18f,
                    0.55f),
                new Color(0.32f, 0.38f, 0.36f),
                HomeSurfaceKind.Enamel,
                SurfaceProjection.BoxXZ,
                false));
            RegisterFurnitureGroup(
                occlusionRegistry,
                KitchenLeftOccluderId,
                leftParts);
            RegisterFurnitureGroup(
                occlusionRegistry,
                KitchenRightOccluderId,
                rightParts);

            HomeRefrigeratorView refrigerator =
                HomeRefrigeratorWorldBuilder.Build(
                room,
                refrigeratorPlan);
            RegisterRefrigerator(
                occlusionRegistry,
                refrigerator);
        }

        private static List<GameObject> BuildKitchenCounterSection(
            Transform room,
            string sectionName,
            Rect section)
        {
            var parts = new List<GameObject>();
            if (section.width <= 0.05f ||
                section.height <= 0.05f)
            {
                return parts;
            }

            Vector3 center = new Vector3(
                section.center.x,
                0.48f,
                section.center.y);
            parts.Add(HomeSurfacePrimitives.CreateBox(
                $"Home Kitchen Counter {sectionName}",
                room,
                center,
                new Vector3(
                    section.width,
                    0.92f,
                    section.height),
                new Color(0.16f, 0.18f, 0.16f),
                HomeSurfaceKind.WornLaminate,
                SurfaceProjection.BoxXY));
            parts.Add(HomeSurfacePrimitives.CreateBox(
                $"Home Kitchen Top {sectionName}",
                room,
                // The lip projects into the aisle only. Keep both ends clear
                // of the fridge door sweep and the return wall.
                new Vector3(center.x, 0.98f, center.z - CounterFrontLip * .5f),
                new Vector3(
                    section.width,
                    0.10f,
                    section.height + CounterFrontLip),
                Trim,
                HomeSurfaceKind.WornLaminate,
                SurfaceProjection.BoxXZ,
                false));
            return parts;
        }

        private static void BuildSofa(
            Transform room,
            Vector3 center,
            Rect bounds,
            HomeOcclusionRegistry occlusionRegistry)
        {
            var parts = new List<GameObject>();
            parts.Add(HomeSurfacePrimitives.CreateBox(
                "Home Sofa Base",
                room,
                center + (Vector3.up * 0.35f),
                new Vector3(
                    bounds.width,
                    0.56f,
                    bounds.height),
                Fabric,
                HomeSurfaceKind.Upholstery,
                SurfaceProjection.BoxXY));
            parts.Add(HomeSurfacePrimitives.CreateBox(
                "Home Sofa Back",
                room,
                center +
                new Vector3(
                    bounds.width * 0.38f,
                    0.94f,
                    0f),
                new Vector3(
                    0.25f,
                    1.08f,
                    bounds.height),
                Fabric,
                HomeSurfaceKind.Upholstery,
                SurfaceProjection.BoxZY));
            parts.Add(HomeSurfacePrimitives.CreateBox(
                "Home Sofa Sunken Cushion",
                room,
                center +
                new Vector3(
                    -bounds.width * 0.08f,
                    0.67f,
                    0f),
                new Vector3(
                    bounds.width * 0.70f,
                    0.16f,
                    bounds.height * 0.78f),
                new Color(0.18f, 0.235f, 0.20f),
                HomeSurfaceKind.Upholstery,
                SurfaceProjection.BoxXZ,
                false));
            parts.Add(HomeAuthoredVisualFactory.CreateBox(
                "Home Sofa Tear",
                room,
                center +
                new Vector3(
                    -bounds.width * 0.43f,
                    0.75f,
                    bounds.height * 0.18f),
                new Vector3(0.025f, 0.36f, 0.48f),
                new Color(0.33f, 0.25f, 0.16f),
                false));
            RegisterFurnitureGroup(
                occlusionRegistry,
                SofaOccluderId,
                parts);
        }

        private static void BuildTable(
            Transform room,
            Vector3 center,
            Rect bounds,
            HomeOcclusionRegistry occlusionRegistry)
        {
            var parts = new List<GameObject>();
            parts.Add(HomeSurfacePrimitives.CreateBox(
                "Home Scarred Table",
                room,
                center + (Vector3.up * 0.78f),
                new Vector3(
                    bounds.width,
                    0.10f,
                    bounds.height),
                Trim,
                HomeSurfaceKind.WornLaminate,
                SurfaceProjection.BoxXZ));
            parts.Add(HomeSurfacePrimitives.CreateBox(
                "Home Dining Table Base",
                room,
                center +
                new Vector3(
                    0f,
                    0.365f,
                    0f),
                new Vector3(1.27f, 0.73f, 1.02f),
                DarkWood,
                HomeSurfaceKind.DarkWood,
                SurfaceProjection.BoxXY,
                false));
            // Keep the void under the table traversable by seated knees.
            for (int x = -1; x <= 1; x += 2)
                for (int z = -1; z <= 1; z += 2)
                {
                    var leg = new GameObject("Home Dining Table Leg Collision");
                    leg.transform.SetParent(room, false);
                    leg.transform.localPosition = center + new Vector3(x * 0.59f, 0.365f, z * 0.465f);
                    leg.AddComponent<BoxCollider>().size = new Vector3(0.09f, 0.73f, 0.09f);
                }
            RegisterFurnitureGroup(
                occlusionRegistry,
                TableOccluderId,
                parts);
        }

        private static void BuildBookcase(
            Transform room,
            Vector3 center,
            Rect bounds,
            HomeOcclusionRegistry occlusionRegistry)
        {
            Vector3 roomCenter = center;
            center = Vector3.zero;
            bounds = new Rect(-0.325f, -0.55f, 0.65f, 1.10f);
            var parts = new List<GameObject>();
            parts.Add(HomeSurfacePrimitives.CreateBox(
                "Home Battered Cabinet",
                room,
                center +
                Vector3.up *
                (BookcaseDressingSurfaceHeight * 0.5f),
                new Vector3(
                    bounds.width,
                    BookcaseDressingSurfaceHeight,
                    bounds.height),
                DarkWood,
                HomeSurfaceKind.DarkWood,
                SurfaceProjection.BoxXY));
            for (int shelf = 0; shelf < 2; shelf++)
            {
                parts.Add(HomeSurfacePrimitives.CreateBox(
                    $"Home Cabinet Shelf {shelf + 1}",
                    room,
                    center +
                    new Vector3(
                        -0.05f,
                        0.46f + shelf * 0.62f,
                        -bounds.height * 0.43f),
                    new Vector3(
                        bounds.width * 0.72f,
                        0.10f,
                        0.08f),
                    Trim,
                    HomeSurfaceKind.WornLaminate,
                    SurfaceProjection.BoxXY,
                    false));
            }

            Quaternion furnitureRotation = Quaternion.Euler(0f, -90f, 0f);
            foreach (GameObject part in parts)
            {
                part.transform.localPosition = roomCenter + furnitureRotation * part.transform.localPosition;
                part.transform.localRotation = furnitureRotation * part.transform.localRotation;
            }
            RegisterFurnitureGroup(occlusionRegistry, BookcaseOccluderId, parts);
        }

        private static void BuildCameraCornerJunk(
            Transform room,
            Vector3 center,
            Rect bounds,
            HomeOcclusionRegistry occlusionRegistry)
        {
            var parts = new List<GameObject>();
            parts.Add(HomeSurfacePrimitives.CreateBox(
                "Home Camera Corner Junk Base",
                room,
                center + Vector3.up * 0.22f,
                new Vector3(
                    bounds.width,
                    0.44f,
                    bounds.height),
                new Color(0.10f, 0.055f, 0.035f),
                HomeSurfaceKind.DarkWood,
                SurfaceProjection.BoxXZ));
            parts.Add(HomeSurfacePrimitives.CreateBox(
                "Home Camera Corner Broken Wardrobe Door",
                room,
                center +
                new Vector3(0.10f, 0.50f, 0.18f),
                new Vector3(
                    bounds.width * 0.78f,
                    0.12f,
                    bounds.height * 0.68f),
                new Color(0.19f, 0.105f, 0.060f),
                HomeSurfaceKind.DarkWood,
                SurfaceProjection.BoxXZ,
                false));
            parts.Add(HomeAuthoredVisualFactory.CreateBox(
                "Home Camera Corner Suitcase",
                room,
                center +
                new Vector3(0.22f, 0.69f, -0.36f),
                new Vector3(0.72f, 0.24f, 0.62f),
                new Color(0.16f, 0.12f, 0.075f),
                false));
            parts.Add(HomeSurfacePrimitives.CreateBox(
                "Home Camera Corner Old Coat",
                room,
                center +
                new Vector3(-0.24f, 0.86f, 0.38f),
                new Vector3(0.78f, 0.10f, 0.72f),
                new Color(0.105f, 0.14f, 0.13f),
                HomeSurfaceKind.Upholstery,
                SurfaceProjection.BoxXZ,
                false));
            RegisterFurnitureGroup(
                occlusionRegistry,
                CameraJunkOccluderId,
                parts);
        }

        private static void RegisterFurnitureGroup(
            HomeOcclusionRegistry registry,
            string id,
            List<GameObject> parts)
        {
            if (registry == null || parts == null || parts.Count == 0)
            {
                return;
            }

            registry.Register(
                id,
                HomeOccluderKind.FurnitureBlocker,
                FurnitureMinimumVisibility,
                parts.ToArray());
        }

        private static void RegisterRefrigerator(
            HomeOcclusionRegistry registry,
            HomeRefrigeratorView refrigerator)
        {
            if (registry == null || refrigerator == null)
            {
                return;
            }

            Renderer[] descendants =
                refrigerator.GetComponentsInChildren<Renderer>(true);
            var renderers = new List<Renderer>(descendants.Length);
            Transform haloRoot = refrigerator.InteriorHalo != null
                ? refrigerator.InteriorHalo.transform
                : null;
            for (int index = 0; index < descendants.Length; index++)
            {
                Renderer renderer = descendants[index];
                if (renderer == refrigerator.InteriorLightStrip ||
                    // Shelf items leave the cabinet for inspection/pickup and
                    // retain their own glass/liquid shaders and clipping.
                    renderer.GetComponentInParent<HomeRefrigeratorItemView>() != null ||
                    (haloRoot != null &&
                     renderer.transform.IsChildOf(haloRoot)))
                {
                    continue;
                }

                renderers.Add(renderer);
            }

            if (renderers.Count == 0)
            {
                return;
            }

            registry.Register(
                RefrigeratorOccluderId,
                HomeOccluderKind.InteractiveProtected,
                InteractiveMinimumVisibility,
                renderers.ToArray());
        }
    }
}
