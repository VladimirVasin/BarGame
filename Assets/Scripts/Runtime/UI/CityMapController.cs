using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace BarPromenade
{
    /// <summary>
    /// The map's own catalogue of marked places. The first four mirror the
    /// layout's district lots one-to-one: <see cref="CityDistrictPointOfInterestKind"/>
    /// is a lot-reservation contract (bus stops, walkable ground, terrain,
    /// fences all hang off it) and is never extended for a map label. The
    /// rest are named places the map reads from their world plans.
    /// Declaration order is the legend order.
    /// </summary>
    public enum CityMapPointOfInterestKind
    {
        OldTownWaterworksCourt = 0,
        ResidentialDryingYard = 1,
        IndustrialCannery = 2,
        NightlifeLastRouteIsland = 3,
        Fair = 4,
        EasternPost = 5,
        Docks = 6,
        ArchShelter = 7,
        Church = 8,
        Cafe = 9,
        Laundry = 10,
        DogPark = 11,
        TerraceCourts = 12,
        TerraceUnderpass = 13,
        TerraceLowerCourt = 14,
        TerraceShortcut = 15,
        TerraceLanding = 16,
        ResidentialSummit = 17,
        IndustrialSummit = 18, // Stable key for the western approach.
        UpperSharedCourt = 19,
        UpperCourtBridge = 20,
        UpperSummitBridge = 21,
        RidgeKiosk = 22,
        Pawnshop = 23,
        PawnshopDescent = 24,
        PigeonLoft = 25,
        GlassReturn = 26,
        Cobbler = 27,
        Parking = 28,
        RidgeGarage = 29,
        RidgeGarageRoof = 30,
        WorkshopWalk = 31, CulvertWalk = 32, GableWalk = 33, RidgeMotel = 34, RavineHouse = 35,
        RidgeCellars = 36, CityHall = 37,
        ThroughHouse = 38, LaundryGallery = 39, CourtSteps = 40, Theater = 41, Engraver = 42, School = 43
    }

    public readonly struct CityMapPointOfInterest
    {
        /// <summary>A district lot: the marker sits on the lot's centre.</summary>
        internal CityMapPointOfInterest(
            string stableId,
            CityMapPointOfInterestKind kind,
            CityDistrictKind district,
            Vector2Int lotCell,
            Vector3 worldPosition)
        {
            StableId = stableId ?? string.Empty;
            Kind = kind;
            District = district;
            HasLotCell = true;
            LotCell = lotCell;
            WorldPosition = worldPosition;
            HasFootprint = false;
            Footprint = default;
        }

        /// <summary>
        /// A named place without a lot of its own. The position is where
        /// the XYZ teleport lands, so it must be a standable root position.
        /// </summary>
        internal CityMapPointOfInterest(
            string stableId,
            CityMapPointOfInterestKind kind,
            CityDistrictKind district,
            Vector3 worldPosition,
            Rect footprint = default,
            bool hasFootprint = false)
        {
            StableId = stableId ?? string.Empty;
            Kind = kind;
            District = district;
            HasLotCell = false;
            LotCell = default;
            WorldPosition = worldPosition;
            HasFootprint = hasFootprint;
            Footprint = footprint;
        }

        public string StableId { get; }
        public CityMapPointOfInterestKind Kind { get; }
        public CityDistrictKind District { get; }

        /// <summary>Only the four district lots answer a lot-cell lookup.</summary>
        public bool HasLotCell { get; }
        public Vector2Int LotCell { get; }
        public Vector3 WorldPosition { get; }

        /// <summary>
        /// Open ground the map paints as a public place (world XZ: x = X,
        /// y = Z). Only a place squeezed between drawn lots needs one.
        /// </summary>
        public bool HasFootprint { get; }
        public Rect Footprint { get; }

        public static CityMapPointOfInterestKind FromDistrictKind(
            CityDistrictPointOfInterestKind kind)
        {
            switch (kind)
            {
                case CityDistrictPointOfInterestKind.OldTownWaterworksCourt:
                    return CityMapPointOfInterestKind.OldTownWaterworksCourt;
                case CityDistrictPointOfInterestKind.ResidentialDryingYard:
                    return CityMapPointOfInterestKind.ResidentialDryingYard;
                case CityDistrictPointOfInterestKind.IndustrialCannery:
                    return CityMapPointOfInterestKind.IndustrialCannery;
                case CityDistrictPointOfInterestKind.NightlifeLastRouteIsland:
                    return CityMapPointOfInterestKind.NightlifeLastRouteIsland;
                default:
                    throw new ArgumentOutOfRangeException(
                        nameof(kind),
                        kind,
                        "Unsupported district point of interest kind.");
            }
        }
    }

    /// <summary>
    /// An open precinct the debug teleport can send the player to. The
    /// lake, the cemetery, the beach and the yards carry no building lot,
    /// so they are the one part of the city the lot-indexed selection
    /// cannot reach; this is their entry in that selection.
    ///
    /// The arrival point is the precinct's own authored street approach
    /// stepped a stride inside, because that gate is the only way in that
    /// the walkable mask actually admits.
    /// </summary>
    public readonly struct CityMapAreaTarget
    {
        internal CityMapAreaTarget(
            int selectionIndex,
            CityMapAreaRegion region,
            Vector2Int cell,
            Vector3 arrivalPosition,
            Vector3 arrivalFacing)
        {
            SelectionIndex = selectionIndex;
            Region = region;
            Cell = cell;
            ArrivalPosition = arrivalPosition;
            ArrivalFacing = arrivalFacing;
        }

        /// <summary>
        /// Where this precinct sits in the map's one selection index
        /// space, after the building lots. The target carries it so the
        /// view never has to work it back out.
        /// </summary>
        public int SelectionIndex { get; }

        public CityMapAreaRegion Region { get; }

        /// <summary>The access cell, which is what the teleport logs.</summary>
        public Vector2Int Cell { get; }

        public Vector3 ArrivalPosition { get; }

        // CityOpenAreaAccessDescriptor.OutwardNormal already points from
        // the street INTO the precinct, so this is used as-is: negating it
        // would land the player facing back at the kerb.
        public Vector3 ArrivalFacing { get; }
    }

    [DisallowMultipleComponent]
    public sealed partial class CityMapController : MonoBehaviour
    {
        private const float MountainMapPadding = 2f;

        private enum CommandType
        {
            ToggleMap,
            SelectMapObject,
            ConfirmDebugTeleport,
            ToggleMapPointInspection,
            SelectMapPoint,
            ConfirmMapPointTeleport,
            ConfirmMapPointTravel,
            ConfirmMapPointDoorEntry
        }

        private readonly struct PendingCommand
        {
            public PendingCommand(
                CommandType type,
                int barIndex = -1,
                int direction = 0)
            {
                Type = type;
                BarIndex = barIndex;
                Direction = direction;
            }

            public CommandType Type { get; }
            public int BarIndex { get; }
            public int Direction { get; }
        }

        private readonly List<BuildingLot> bars = new List<BuildingLot>();
        private readonly List<CityMapPointOfInterest> pointsOfInterest =
            new List<CityMapPointOfInterest>();
        private readonly Queue<PendingCommand> pendingCommands =
            new Queue<PendingCommand>();

        private readonly List<CityMapAreaTarget> mapAreaTargets =
            new List<CityMapAreaTarget>();

        // IMGUI asks for the same labels on every event. All bar markers
        // share the city bar name, regardless of their return IDs.
        private string[] mapObjectLabelCache;
        private string barLabel;
        private string[] busStopLabelCache;
        private int[] barMapObjectIndexCache;

        private IReadOnlyList<CityMapAreaRegion> areaRegions =
            Array.Empty<CityMapAreaRegion>();

        private PlayerRuntime player;
        private PlayerCameraFollow cameraFollow;
        private IntoxicationHudView intoxicationHud;
        private readonly BarMinigameModalLock modalLock =
            new BarMinigameModalLock();
        private int inputUnlockFrame;
        private long openedTimestamp;

        public bool IsInitialized { get; private set; }
        public bool IsOpen { get; private set; }
        public CityLayout Layout { get; private set; }
        public IReadOnlyList<BuildingLot> Bars => bars;
        public IReadOnlyList<CityMapPointOfInterest> PointsOfInterest =>
            pointsOfInterest;
        public CityMapBusOverlay BusOverlay { get; private set; } =
            CityMapBusOverlay.Empty;

        /// <summary>
        /// Every blueprint area as the map draws it. Built once from the
        /// layout, because the outlines and gates never move.
        /// </summary>
        public IReadOnlyList<CityMapAreaRegion> AreaRegions =>
            areaRegions;

        /// <summary>
        /// The open precincts a debug teleport can reach, in one index
        /// space with the building lots: a selection index at or past
        /// <see cref="MapObjects"/>.Count addresses this list instead.
        /// Appending rather than interleaving is deliberate - every lot
        /// index stays exactly what it was.
        /// </summary>
        public IReadOnlyList<CityMapAreaTarget> MapAreaTargets =>
            mapAreaTargets;

        /// <summary>
        /// The built boat station, or null on a blueprint without a lake.
        /// The map borrows the world's own plan so the pier and the hut it
        /// draws stand exactly where the player will find them.
        /// </summary>
        public CitySeacoastPlan SeacoastPlan { get; private set; }
        public CityMountainBoundaryPlan MountainBoundaryPlan
        {
            get;
            private set;
        } = CityMountainBoundaryPlan.Empty;
        public Rect DisplayWorldXZBounds { get; private set; }
        public IReadOnlyList<BuildingLot> MapObjects =>
            Layout?.BuildingLots ?? Array.Empty<BuildingLot>();
        public BuildingLot PlayerHome => Layout?.PlayerHome;
        public BuildingLot Supermarket => Layout?.Supermarket;
        public int SelectedMapObjectIndex { get; private set; } = -1;
        public bool DebugTeleportEnabled { get; private set; }
        public BuildingLot SelectedMapObject =>
            SelectedMapObjectIndex >= 0 &&
            SelectedMapObjectIndex < MapObjects.Count
                ? MapObjects[SelectedMapObjectIndex]
                : null;
        public CityMapView View { get; private set; }
        public Vector3 PlayerWorldPosition =>
            player.GameObject == null
                ? Vector3.zero
                : player.GameObject.transform.position;
        public Vector3 PlayerForward =>
            player.GameObject == null
                ? Vector3.forward
                : player.GameObject.transform.forward;

        public void Initialize(
            CityLayout layout,
            PlayerRuntime playerRuntime,
            PlayerCameraFollow follow,
            IntoxicationHudView hud)
        {
            Initialize(
                layout,
                playerRuntime,
                follow,
                hud,
                null);
        }

        public void Initialize(
            CityLayout layout,
            PlayerRuntime playerRuntime,
            PlayerCameraFollow follow,
            IntoxicationHudView hud,
            CityBusPlan busPlan,
            CityMountainBoundaryPlan mountainBoundaryPlan = null,
            CitySeacoastPlan seacoastPlan = null)
        {
            RuntimeComposition.RunSynchronously(InitializeSteps(layout, playerRuntime, follow, hud,
                CityMapBusOverlayBuilder.Create(busPlan), mountainBoundaryPlan, seacoastPlan, 1f));
        }

        public void InitializeNetwork(CityLayout layout, PlayerRuntime playerRuntime, PlayerCameraFollow follow,
            IntoxicationHudView hud, IReadOnlyList<CityBusPlan> plans, CityMountainBoundaryPlan mountainBoundaryPlan = null,
            CitySeacoastPlan seacoastPlan = null, CityPedestrianPlan footways = null)
        {
            RuntimeComposition.RunSynchronously(InitializeNetworkSteps(layout, playerRuntime, follow, hud,
                plans, mountainBoundaryPlan, seacoastPlan, footways, 1f));
        }

        // Bind the complete network before the first illustration check. A
        // missing network invalidates the geography and repeats map setup on
        // the first City tab selection in the mountains.
        internal IEnumerator InitializeNetworkSteps(CityLayout layout, PlayerRuntime playerRuntime,
            PlayerCameraFollow follow, IntoxicationHudView hud, IReadOnlyList<CityBusPlan> plans,
            CityMountainBoundaryPlan mountainBoundaryPlan, CitySeacoastPlan seacoastPlan,
            CityPedestrianPlan footways, float progress)
        {
            var overlay = CityMapBusOverlayBuilder.CreateNetwork(plans, layout, footways);
            yield return new CompositionStep("map_routes", progress);
            yield return InitializeSteps(layout, playerRuntime, follow, hud, overlay,
                mountainBoundaryPlan, seacoastPlan, progress);
        }

        private IEnumerator InitializeSteps(CityLayout layout, PlayerRuntime playerRuntime, PlayerCameraFollow follow,
            IntoxicationHudView hud, CityMapBusOverlay overlay, CityMountainBoundaryPlan mountainBoundaryPlan,
            CitySeacoastPlan seacoastPlan, float progress)
        {
            IsInitialized = false;
            Layout = layout ?? throw new ArgumentNullException(nameof(layout));
            player = playerRuntime;
            cameraFollow = follow;
            intoxicationHud = hud;
            BusOverlay = overlay;
            areaRegions = CityMapAreaOverlayBuilder.Create(Layout);
            CollectMapAreaTargets();
            SeacoastPlan = seacoastPlan;
            MountainBoundaryPlan = mountainBoundaryPlan ??
                                   CityMountainBoundaryPlan.Empty;
            DisplayWorldXZBounds = CreateDisplayWorldXZBounds(
                Layout.MapWorldXZBounds,
                MountainBoundaryPlan);
            currentAreaGround = null;
            ResetTeleportLattice();
            mapObjectLabelCache = null;
            barLabel = null;
            busStopLabelCache = null;
            barMapObjectIndexCache = null;

            bars.Clear();
            for (int index = 0; index < Layout.BuildingLots.Count; index++)
            {
                BuildingLot lot = Layout.BuildingLots[index];
                if (lot.IsBar)
                {
                    bars.Add(lot);
                }
            }

            bars.Sort(CompareBarLots);
            CollectPointsOfInterest();
            yield return new CompositionStep("map_areas", progress);
            yield return AppendNamedPlaces(progress);
            SelectedMapObjectIndex = -1;
            RebuildMapPointCatalogs();
            yield return new CompositionStep("map_points", progress);

            View = GetComponent<CityMapView>();
            if (View == null)
            {
                View = gameObject.AddComponent<CityMapView>();
            }

            yield return CityMapArtResources.PrepareBinding(this, progress);
            View.InitializePrepared(this);
            IsInitialized = true;
            GameLog.Info(
                "map",
                "initialized",
                GameLog.Field("bar_count", bars.Count),
                GameLog.Field(
                    "point_of_interest_count",
                    pointsOfInterest.Count),
                GameLog.Field("bus_route_count", BusOverlay.Lines.Count),
                GameLog.Field(
                    "bus_stop_count",
                    BusOverlay.Stops.Count));
        }

        internal static Rect CreateDisplayWorldXZBounds(
            Rect layoutBounds,
            CityMountainBoundaryPlan mountainBoundaryPlan)
        {
            if (mountainBoundaryPlan == null ||
                !mountainBoundaryPlan.IsEnabled)
            {
                return layoutBounds;
            }

            float minimumX = layoutBounds.xMin;
            float minimumZ = layoutBounds.yMin;
            for (int index = 0;
                 index < mountainBoundaryPlan.Ridges.Count;
                 index++)
            {
                Rect ridgeBounds = mountainBoundaryPlan.Ridges[index].XZBounds;
                minimumX = Mathf.Min(
                    minimumX,
                    ridgeBounds.xMin - MountainMapPadding);
                minimumZ = Mathf.Min(
                    minimumZ,
                    ridgeBounds.yMin - MountainMapPadding);
            }

            if (mountainBoundaryPlan.HasRiverCave)
            {
                Rect approachBounds =
                    mountainBoundaryPlan.RiverCave.ApproachBounds;
                minimumX = Mathf.Min(
                    minimumX,
                    approachBounds.xMin - MountainMapPadding);
                minimumZ = Mathf.Min(
                    minimumZ,
                    approachBounds.yMin - MountainMapPadding);
            }

            if (mountainBoundaryPlan.HasTunnel)
            {
                Rect tunnelBounds =
                    CityMapView.CreateMountainTunnelThroatBounds(
                        mountainBoundaryPlan.Tunnel);
                minimumX = Mathf.Min(
                    minimumX,
                    tunnelBounds.xMin - MountainMapPadding);
                minimumZ = Mathf.Min(
                    minimumZ,
                    tunnelBounds.yMin - MountainMapPadding);
            }

            // Mountains belong only to the west and south. Keeping these two
            // maxima exact prevents their map presentation from inventing a
            // northern or eastern boundary while still giving the physical
            // outer feet enough room to remain legible.
            return Rect.MinMaxRect(
                minimumX,
                minimumZ,
                layoutBounds.xMax,
                layoutBounds.yMax);
        }

        public void Initialize(
            CityLayout layout,
            CityDecorationPlan decorationPlan,
            PlayerRuntime playerRuntime,
            PlayerCameraFollow follow,
            IntoxicationHudView hud)
        {
            _ = decorationPlan;
            Initialize(
                layout,
                playerRuntime,
                follow,
                hud);
        }

        public void Initialize(
            CityLayout layout,
            CityDecorationPlan decorationPlan,
            CityBusPlan busPlan,
            PlayerRuntime playerRuntime,
            PlayerCameraFollow follow,
            IntoxicationHudView hud)
        {
            _ = decorationPlan;
            Initialize(
                layout,
                playerRuntime,
                follow,
                hud,
                busPlan);
        }

        public bool Open()
        {
            if (!IsInitialized ||
                IsOpen ||
                SceneTransitionService.IsTransitioning ||
                AreaTravelService.IsTraveling)
            {
                return false;
            }

            // The tabs are charted the first time the map is looked at,
            // before the lock is taken so a failure here holds nothing.
            EnsureAreasConfigured();
            if (!modalLock.TryCaptureAndDisable(
                    player.Interactor,
                    cameraFollow,
                    intoxicationHud))
            {
                return false;
            }

            inputUnlockFrame = Time.frameCount + 1;
            IsOpen = true;
            openedTimestamp = Stopwatch.GetTimestamp();
            RetroAudio.Play(RetroSfxId.MapOpen);
            GameLog.Info(
                "map",
                "opened",
                GameLog.Field(
                    "player_x",
                    PlayerWorldPosition.x),
                GameLog.Field(
                    "player_z",
                    PlayerWorldPosition.z));
            return true;
        }

        public bool Close()
        {
            return Close(true, "user");
        }

        private bool Close(
            bool playSound,
            string reason)
        {
            if (!IsOpen)
            {
                return false;
            }

            IsOpen = false;
            ResetMapPointInspection();
            modalLock.Restore();

            if (playSound)
            {
                RetroAudio.Play(RetroSfxId.UiCancel);
            }

            GameLog.Info(
                "map",
                "closed",
                GameLog.Field("reason", reason),
                GameLog.Field(
                    "open_duration_ms",
                    GetOpenDurationMilliseconds()));
            openedTimestamp = 0L;
            return true;
        }

        public int FindBarIndex(string barId)
        {
            for (int index = 0; index < bars.Count; index++)
            {
                if (string.Equals(
                    bars[index].BarId,
                    barId,
                    StringComparison.Ordinal))
                {
                    return index;
                }
            }

            return -1;
        }

        public string GetBarLabel(int barIndex)
        {
            if (!IsValidBarIndex(barIndex))
            {
                return string.Empty;
            }

            return barLabel ??= LocalizationService.Get(CityBar.DisplayNameKey);
        }

        /// <summary>
        /// The bar's index in the shared map-object selection space.
        /// Cached: the view asks per bar per IMGUI event, and a linear
        /// lot scan there is O(bars x lots) per event for a value fixed
        /// at Initialize.
        /// </summary>
        public int GetBarMapObjectIndex(int barIndex)
        {
            if (!IsValidBarIndex(barIndex))
            {
                return -1;
            }

            if (barMapObjectIndexCache == null ||
                barMapObjectIndexCache.Length != bars.Count)
            {
                barMapObjectIndexCache = new int[bars.Count];
                for (int index = 0; index < bars.Count; index++)
                {
                    barMapObjectIndexCache[index] =
                        FindMapObjectIndex(bars[index]);
                }
            }

            return barMapObjectIndexCache[barIndex];
        }

        public string GetPointOfInterestLabel(int pointOfInterestIndex)
        {
            if (pointOfInterestIndex < 0 ||
                pointOfInterestIndex >= pointsOfInterest.Count)
            {
                return string.Empty;
            }

            CityMapPointOfInterest point = pointsOfInterest[pointOfInterestIndex];
            if (point.Kind == CityMapPointOfInterestKind.RidgeKiosk)
            {
                if (point.StableId == "residential-kiosk") return LocalizationService.Get("map.poi.residential_kiosk");
                if (point.StableId == "industrial-kiosk") return LocalizationService.Get("map.poi.industrial_kiosk");
            }
            return TryGetPointOfInterestLocalizationKey(
                    point.Kind,
                    out string key)
                ? LocalizationService.Get(key)
                : string.Empty;
        }

        public string GetSupermarketLabel()
        {
            return LocalizationService.Get("map.supermarket");
        }

        public string GetBusStopLabel(int busStopIndex)
        {
            if (busStopIndex < 0 ||
                busStopIndex >= BusOverlay.Stops.Count)
            {
                return string.Empty;
            }

            if (busStopLabelCache == null ||
                busStopLabelCache.Length != BusOverlay.Stops.Count)
            {
                busStopLabelCache =
                    new string[BusOverlay.Stops.Count];
            }

            return busStopLabelCache[busStopIndex] ??=
                BuildBusStopLabel(busStopIndex);
        }

        private string BuildBusStopLabel(int busStopIndex)
        {
            CityMapBusStopMarker marker =
                BusOverlay.Stops[busStopIndex];
            string label = string.IsNullOrEmpty(marker.LabelLocalizationKey) ? string.Empty :
                LocalizationService.Get(marker.LabelLocalizationKey);
            return string.IsNullOrEmpty(label) || label == marker.LabelLocalizationKey
                ? marker.Label.DescriptionPrefix
                : $"{marker.Label.DescriptionPrefix} · {label}";
        }

        public string GetMapObjectLabel(int mapObjectIndex)
        {
            if (!IsValidMapObjectIndex(mapObjectIndex))
            {
                return string.Empty;
            }

            if (mapObjectLabelCache == null ||
                mapObjectLabelCache.Length != MapSelectionCount)
            {
                mapObjectLabelCache = new string[MapSelectionCount];
            }

            return mapObjectLabelCache[mapObjectIndex] ??=
                BuildMapObjectLabel(mapObjectIndex);
        }

        private string BuildMapObjectLabel(int mapObjectIndex)
        {
            if (TryGetAreaTarget(
                    mapObjectIndex,
                    out CityMapAreaTarget area))
            {
                // Five yards share one name, so the precinct is stamped
                // with its gate cell the way an anonymous lot is.
                return string.Format(
                    LocalizationService.Get("map.area_at"),
                    LocalizationService.Get(area.Region.LocalizationKey),
                    area.Cell.x,
                    area.Cell.y);
            }

            BuildingLot lot = MapObjects[mapObjectIndex];
            if (lot.IsBar)
            {
                return GetBarLabel(FindBarIndex(lot.BarId));
            }

            if (lot.IsPlayerHome)
            {
                return LocalizationService.Get("map.home");
            }

            if (lot.IsSupermarket)
            {
                return GetSupermarketLabel();
            }

            int pointOfInterestIndex = FindPointOfInterestIndex(lot.Cell);
            return pointOfInterestIndex >= 0
                ? GetPointOfInterestLabel(pointOfInterestIndex)
                : string.Format(
                    LocalizationService.Get("map.object"),
                    lot.Cell.x,
                    lot.Cell.y);
        }

        public int FindMapObjectIndex(BuildingLot lot)
        {
            if (lot == null)
            {
                return -1;
            }

            for (int index = 0; index < MapObjects.Count; index++)
            {
                if (ReferenceEquals(MapObjects[index], lot))
                {
                    return index;
                }
            }

            return -1;
        }

        public bool SetDebugTeleportEnabled(bool enabled)
        {
            if (DebugTeleportEnabled == enabled)
            {
                return false;
            }

            DebugTeleportEnabled = enabled;
            SelectedMapObjectIndex = -1;
            // Leaving debug mode used to take the point inspector with it,
            // on the grounds that the inspector was a debug tool that should
            // not outlive the switch which armed it. It no longer is one -
            // the inspector owns its own teleport and its own gate - so
            // toggling debug mode in the F9 window has no business closing a
            // mode it does not own. The two modes are simply independent
            // now: debug mode picks whole lots and precincts, the inspector
            // picks exact points and squares.

            GameLog.Info(
                "map",
                "debug_teleport_mode_changed",
                GameLog.Field("enabled", enabled));
            return true;
        }

        public bool SelectMapObject(int mapObjectIndex)
        {
            if (!DebugTeleportEnabled ||
                !IsOpen ||
                !IsValidMapObjectIndex(mapObjectIndex))
            {
                return false;
            }

            bool changed = SelectedMapObjectIndex != mapObjectIndex;
            SelectedMapObjectIndex = mapObjectIndex;
            if (changed)
            {
                RetroAudio.Play(RetroSfxId.UiMove);
            }

            return true;
        }

        private Action<Vector3> cityArrivalPreparation;

        internal void SetCityArrivalPreparation(Action<Vector3> prepare) => cityArrivalPreparation = prepare;

        public bool ConfirmDebugTeleport()
        {
            if (!DebugTeleportEnabled ||
                !IsOpen ||
                GameSessionState.IsRidingAVehicle ||
                player.GameObject == null ||
                player.Motor == null ||
                !IsValidMapObjectIndex(SelectedMapObjectIndex))
            {
                return false;
            }

            BuildingLot target = SelectedMapObject;
            Vector2Int cell;
            Vector3 destination;
            Vector3 facing;
            if (target != null)
            {
                cell = target.Cell;
                destination = ResolveDebugTeleportDestination(target);
                facing = Vector3.zero;
            }
            else if (TryGetAreaTarget(
                         SelectedMapObjectIndex,
                         out CityMapAreaTarget area))
            {
                cell = area.Cell;
                destination = area.ArrivalPosition;
                facing = area.ArrivalFacing;
            }
            else
            {
                return false;
            }

            if (!TryClampToWalkableGround(destination, out destination))
            {
                GameLog.Warning(
                    "map",
                    "debug_teleport_unreachable",
                    GameLog.Field("cell_x", cell.x),
                    GameLog.Field("cell_y", cell.y));
                return false;
            }

            if (target != null) facing = target.DoorPosition - destination;
            facing.y = 0f;
            SelectedMapObjectIndex = -1;

            Close(false, "debug_teleport");
            cityArrivalPreparation?.Invoke(destination);
            player.Motor.Teleport(destination);
            if (facing.sqrMagnitude > 0.0001f)
            {
                player.GameObject.transform.rotation =
                    Quaternion.LookRotation(facing.normalized, Vector3.up);
            }

            RetroAudio.Play(RetroSfxId.UiConfirm);
            GameLog.Info(
                "map",
                "debug_teleported",
                GameLog.Field("cell_x", cell.x),
                GameLog.Field("cell_y", cell.y),
                GameLog.Field("x", destination.x),
                GameLog.Field("y", destination.y),
                GameLog.Field("z", destination.z));
            return true;
        }

        /// <summary>
        /// Holds an arrival to ground the player can actually stand on, in
        /// the area the player is actually standing in.
        ///
        /// It used to clamp against the city's mask unconditionally, which
        /// is right in the City and nonsense on the mountain road: the two
        /// worlds share a coordinate system - the mountain route starts at
        /// the world origin, on top of the city - so a mountain arrival was
        /// silently measured against city streets and either refused or
        /// dragged onto a pavement that is not in that scene.
        /// </summary>
        private bool TryClampToWalkableGround(
            Vector3 arrival,
            out Vector3 destination)
        {
            ICityMapTeleportGround ground = EnsureCurrentAreaGround();
            if (ground == null)
            {
                destination = arrival;
                return false;
            }

            return ground.TryClampArrival(arrival, out destination);
        }

        private Vector3 ResolveDebugTeleportDestination(
            BuildingLot target)
        {
            Vector3 destination = target.ReturnPosition;
            if (!Layout.TryGetFrontageEdge(target, out _))
            {
                float bestSquaredDistance = float.PositiveInfinity;
                for (int index = 0;
                     index < Layout.RoadEdges.Count;
                     index++)
                {
                    RoadEdge edge = Layout.RoadEdges[index];
                    CityRoadPath path = Layout.RoadGeometry.Get(edge);
                    CityRoadProjection projected = path.Project(new Vector2(target.Center.x, target.Center.z));
                    Vector3 candidate = new Vector3(projected.Position.x,
                        Layout.ElevationPlan.SampleRoadDatum(edge, projected.DistanceAlong / path.Length),
                        projected.Position.y);
                    float squaredDistance =
                        (candidate - target.Center).sqrMagnitude;
                    if (squaredDistance < bestSquaredDistance)
                    {
                        bestSquaredDistance = squaredDistance;
                        destination = candidate;
                    }
                }
            }

            return destination;
        }

        internal static bool TryGetPointOfInterestLocalizationKey(
            CityMapPointOfInterestKind kind,
            out string key)
        {
            switch (kind)
            {
                case CityMapPointOfInterestKind.OldTownWaterworksCourt:
                    key = "map.poi.old_town_waterworks_court";
                    return true;
                case CityMapPointOfInterestKind.ResidentialDryingYard:
                    key = "map.poi.residential_drying_yard";
                    return true;
                case CityMapPointOfInterestKind.IndustrialCannery:
                    key = "map.poi.industrial_cannery";
                    return true;
                case CityMapPointOfInterestKind.NightlifeLastRouteIsland:
                    key = "map.poi.nightlife_last_route_island";
                    return true;
                case CityMapPointOfInterestKind.Fair:
                    key = "map.poi.fair";
                    return true;
                case CityMapPointOfInterestKind.EasternPost:
                    key = "map.poi.eastern_post";
                    return true;
                case CityMapPointOfInterestKind.Docks:
                    key = "map.poi.docks";
                    return true;
                case CityMapPointOfInterestKind.ArchShelter:
                    key = "map.poi.arch";
                    return true;
                case CityMapPointOfInterestKind.Church:
                    key = "map.poi.church_entrance";
                    return true;
                case CityMapPointOfInterestKind.School:
                    key = "map.poi.school";
                    return true;
                case CityMapPointOfInterestKind.Cafe:
                    key = "map.mountain_road.cafe";
                    return true;
                case CityMapPointOfInterestKind.RidgeKiosk:
                    key = "map.poi.ridge_kiosk";
                    return true;
                case CityMapPointOfInterestKind.Pawnshop:
                    key = "map.poi.pawnshop";
                    return true;
                case CityMapPointOfInterestKind.PigeonLoft:
                    key = "map.poi.pigeon_loft";
                    return true;
                case CityMapPointOfInterestKind.GlassReturn:
                    key = "map.poi.glass_return";
                    return true;
                case CityMapPointOfInterestKind.Engraver:
                    key = "map.poi.engraver";
                    return true;
                case CityMapPointOfInterestKind.Cobbler:
                    key = "map.poi.cobbler";
                    return true;
                case CityMapPointOfInterestKind.PawnshopDescent:
                    key = "map.poi.pawnshop_descent";
                    return true;
                case CityMapPointOfInterestKind.RavineHouse:
                    key = "map.poi.ravine_house"; return true;
                case CityMapPointOfInterestKind.Theater: key = "map.poi.theater"; return true;
                case CityMapPointOfInterestKind.RidgeMotel:
                    key = "map.poi.ridge_motel"; return true;
                case CityMapPointOfInterestKind.RidgeCellars:
                    key = "map.poi.ridge_cellars"; return true;
                case CityMapPointOfInterestKind.RidgeGarage:
                    key = "map.poi.ridge_garage"; return true;
                case CityMapPointOfInterestKind.WorkshopWalk: key = "map.poi.workshop_walk"; return true;
                case CityMapPointOfInterestKind.CulvertWalk: key = "map.poi.culvert_walk"; return true;
                case CityMapPointOfInterestKind.ThroughHouse: key = "map.poi.through_house"; return true;
                case CityMapPointOfInterestKind.LaundryGallery: key = "map.poi.laundry_gallery"; return true;
                case CityMapPointOfInterestKind.CourtSteps: key = "map.poi.court_steps"; return true;
                case CityMapPointOfInterestKind.GableWalk: key = "map.poi.gable_walk"; return true;
                case CityMapPointOfInterestKind.RidgeGarageRoof:
                    key = "map.poi.ridge_garage_roof"; return true;
                case CityMapPointOfInterestKind.Parking:
                    key = "map.poi.parking";
                    return true;
                case CityMapPointOfInterestKind.Laundry:
                    key = "map.poi.laundry";
                    return true;
                case CityMapPointOfInterestKind.CityHall: key = "map.poi.city_hall"; return true;
                case CityMapPointOfInterestKind.DogPark:
                    key = "map.poi.dog_park";
                    return true;
                case CityMapPointOfInterestKind.TerraceCourts:
                    key = "map.poi.terrace_courts";
                    return true;
                case CityMapPointOfInterestKind.TerraceUnderpass:
                    key = "map.poi.terrace_underpass";
                    return true;
                case CityMapPointOfInterestKind.TerraceShortcut:
                    key = "map.poi.terrace_shortcut";
                    return true;
                case CityMapPointOfInterestKind.TerraceLanding:
                    key = "map.poi.terrace_landing";
                    return true;
                case CityMapPointOfInterestKind.ResidentialSummit:
                    key = "map.poi.residential_summit";
                    return true;
                case CityMapPointOfInterestKind.IndustrialSummit:
                    key = "map.poi.industrial_summit";
                    return true;
                case CityMapPointOfInterestKind.UpperCourtBridge:
                    key = "map.poi.upper_court_bridge";
                    return true;
                case CityMapPointOfInterestKind.UpperSummitBridge:
                    key = "map.poi.upper_summit_bridge";
                    return true;
                case CityMapPointOfInterestKind.UpperSharedCourt:
                    key = "map.poi.upper_shared_court";
                    return true;
                case CityMapPointOfInterestKind.TerraceLowerCourt:
                    key = "map.poi.terrace_lower_court";
                    return true;
                default:
                    key = string.Empty;
                    return false;
            }
        }

        public void QueueToggleMap()
        {
            pendingCommands.Enqueue(
                new PendingCommand(CommandType.ToggleMap));
        }

        public void QueueSelectMapObject(int mapObjectIndex)
        {
            pendingCommands.Enqueue(
                new PendingCommand(
                    CommandType.SelectMapObject,
                    barIndex: mapObjectIndex));
        }

        public void QueueConfirmDebugTeleport()
        {
            pendingCommands.Enqueue(
                new PendingCommand(CommandType.ConfirmDebugTeleport));
        }

        public void QueueToggleMapPointInspection()
        {
            pendingCommands.Enqueue(
                new PendingCommand(CommandType.ToggleMapPointInspection));
        }

        public void QueueSelectMapPoint(int pointIndex)
        {
            QueueSelectMapPoint(pointIndex, true);
        }

        public void QueueSelectMapPoint(int pointIndex, bool recentre)
        {
            pendingCommands.Enqueue(
                new PendingCommand(
                    CommandType.SelectMapPoint,
                    barIndex: pointIndex,
                    direction: recentre ? 1 : 0));
        }

        public void QueueConfirmMapPointTeleport()
        {
            pendingCommands.Enqueue(
                new PendingCommand(CommandType.ConfirmMapPointTeleport));
        }

        public void QueueConfirmMapPointTravel()
        {
            pendingCommands.Enqueue(
                new PendingCommand(CommandType.ConfirmMapPointTravel));
        }

        public void QueueConfirmMapPointDoorEntry()
        {
            pendingCommands.Enqueue(
                new PendingCommand(CommandType.ConfirmMapPointDoorEntry));
        }

        private void Update()
        {
            ProcessAreaMapCommands();
            ProcessQueuedCommands();

            if (!IsInitialized)
            {
                return;
            }

            if (!IsOpen)
            {
                if (WasMapTogglePressed())
                {
                    Open();
                }

                return;
            }

            if (SceneTransitionService.IsTransitioning ||
                AreaTravelService.IsTraveling)
            {
                Close(false, "transition");
                return;
            }

            if (Time.frameCount <= inputUnlockFrame)
            {
                return;
            }

            if (WasMapTogglePressed() || WasCancelPressed())
            {
                Close();
                return;
            }

            if (WasMapPointInspectionTogglePressed())
            {
                SetMapPointInspectionEnabled(
                    !MapPointInspectionEnabled);
                return;
            }

            int areaDelta = ReadAreaSelectionDelta();
            if (areaDelta != 0)
            {
                MoveAreaSelection(areaDelta);
                return;
            }

            int selectionDelta = ReadSelectionDelta();
            if (MapPointInspectionEnabled)
            {
                if (selectionDelta != 0)
                {
                    MoveMapPointSelection(selectionDelta);
                }

                // Coordinate mode is intentionally observational: travel
                // and debug teleport stay behind their own explicit modes
                // and cannot be triggered by a stale focus.
                return;
            }

            if (IsCityMapInteractionActive &&
                DebugTeleportEnabled &&
                selectionDelta != 0)
            {
                MoveMapObjectSelection(selectionDelta);
            }

            if (WasConfirmPressed())
            {
                if (!IsSelectedAreaCurrent)
                {
                    RequestSelectedAreaTravel();
                }
                else if (IsCityMapInteractionActive &&
                         DebugTeleportEnabled)
                {
                    ConfirmDebugTeleport();
                }
            }
        }

        private void OnDisable()
        {
            ClearAreaMapCommands();
            pendingCommands.Clear();
            Close(false, "disabled");
        }

        private void OnDestroy()
        {
            Close(false, "destroyed");
        }

        private void ProcessQueuedCommands()
        {
            while (pendingCommands.Count > 0)
            {
                PendingCommand command = pendingCommands.Dequeue();
                switch (command.Type)
                {
                    case CommandType.ToggleMap:
                        if (IsOpen)
                        {
                            Close();
                        }
                        else
                        {
                            Open();
                        }

                        break;
                    case CommandType.SelectMapObject:
                        SelectMapObject(command.BarIndex);
                        break;
                    case CommandType.ConfirmDebugTeleport:
                        ConfirmDebugTeleport();
                        break;
                    case CommandType.ToggleMapPointInspection:
                        if (IsOpen)
                        {
                            SetMapPointInspectionEnabled(
                                !MapPointInspectionEnabled);
                        }

                        break;
                    case CommandType.SelectMapPoint:
                        if (IsOpen)
                        {
                            SelectMapPoint(
                                command.BarIndex,
                                command.Direction != 0);
                        }

                        break;
                    case CommandType.ConfirmMapPointTeleport:
                        ConfirmMapPointTeleport();
                        break;
                    case CommandType.ConfirmMapPointTravel:
                        ConfirmMapPointTravel();
                        break;
                    case CommandType.ConfirmMapPointDoorEntry:
                        ConfirmMapPointDoorEntry();
                        break;
                }
            }
        }

        private long GetOpenDurationMilliseconds()
        {
            if (openedTimestamp <= 0L)
            {
                return 0L;
            }

            long elapsedTicks =
                Stopwatch.GetTimestamp() - openedTimestamp;
            return Math.Max(
                0L,
                (long)(
                    (elapsedTicks * 1000d) /
                    Stopwatch.Frequency));
        }

        private void MoveMapObjectSelection(int delta)
        {
            int count = MapSelectionCount;
            if (count == 0 || delta == 0)
            {
                SelectedMapObjectIndex = -1;
                return;
            }

            // Stepping back from nothing lands on the last entry, which is
            // the final open precinct - one press from the yards and the
            // lake, instead of walking the whole lot list to reach them.
            int nextIndex = SelectedMapObjectIndex < 0
                ? delta > 0 ? 0 : count - 1
                : (SelectedMapObjectIndex + Math.Sign(delta)) % count;
            if (nextIndex < 0)
            {
                nextIndex += count;
            }

            SelectMapObject(nextIndex);
        }

        private bool IsValidBarIndex(int index)
        {
            return index >= 0 && index < bars.Count;
        }

        private bool IsValidMapObjectIndex(int index)
        {
            return index >= 0 && index < MapSelectionCount;
        }

        // Lots first, then the open precincts appended after them.
        private int MapSelectionCount =>
            MapObjects.Count + mapAreaTargets.Count;

        private bool TryGetAreaTarget(
            int mapObjectIndex,
            out CityMapAreaTarget target)
        {
            int areaIndex = mapObjectIndex - MapObjects.Count;
            if (areaIndex < 0 || areaIndex >= mapAreaTargets.Count)
            {
                target = default;
                return false;
            }

            target = mapAreaTargets[areaIndex];
            return true;
        }

        internal bool IsPointOfInterestLot(Vector2Int cell)
        {
            return FindPointOfInterestIndex(cell) >= 0;
        }

        private int FindPointOfInterestIndex(Vector2Int cell)
        {
            for (int index = 0; index < pointsOfInterest.Count; index++)
            {
                // A named place carries a default cell; without the flag
                // it would claim whichever lot sits at (0, 0).
                if (pointsOfInterest[index].HasLotCell &&
                    pointsOfInterest[index].LotCell == cell)
                {
                    return index;
                }
            }

            return -1;
        }

        /// <summary>
        /// One selectable target per open precinct that has an authored
        /// street access. Urban districts and the central park are absent
        /// on purpose: their cells already carry building lots, so they
        /// are already selectable through <see cref="MapObjects"/>.
        /// </summary>
        private void CollectMapAreaTargets()
        {
            mapAreaTargets.Clear();
            IReadOnlyList<CityOpenAreaAccessDescriptor> accesses =
                Layout.OpenAreaAccesses;
            for (int index = 0; index < areaRegions.Count; index++)
            {
                CityMapAreaRegion region = areaRegions[index];
                for (int other = 0; other < accesses.Count; other++)
                {
                    CityOpenAreaAccessDescriptor access = accesses[other];
                    if (!string.Equals(
                            access.AreaId,
                            region.AreaId,
                            StringComparison.Ordinal) ||
                        !TryResolveAreaArrival(
                            access,
                            out Vector3 arrival))
                    {
                        continue;
                    }

                    mapAreaTargets.Add(new CityMapAreaTarget(
                        MapObjects.Count + mapAreaTargets.Count,
                        region,
                        access.Cell,
                        arrival,
                        access.OutwardNormal));
                    break;
                }
            }
        }

        /// <summary>
        /// Where a teleport into an open precinct lands. The access centre
        /// itself sits on the seam between the street and the precinct
        /// ground, which the per-rectangle walkable test cannot pass, so
        /// the arrival steps one stride inward along the access normal and
        /// takes its height from the drawn terrain rather than from the
        /// road datum the lot path uses.
        /// </summary>
        private bool TryResolveAreaArrival(
            CityOpenAreaAccessDescriptor access,
            out Vector3 arrival)
        {
            const float arrivalDepth = 1.5f;
            Vector3 inward = access.OutwardNormal;
            var groundXZ = new Vector2(
                access.Center.x + inward.x * arrivalDepth,
                access.Center.z + inward.z * arrivalDepth);
            if (!CityTerrainSurfacePlan.TrySampleGroundTop(
                    Layout,
                    groundXZ,
                    out float groundTop,
                    out _))
            {
                arrival = Vector3.zero;
                return false;
            }

            arrival = new Vector3(
                groundXZ.x,
                groundTop + PlayerFactory.GroundedRootOffset,
                groundXZ.y);
            return true;
        }

        private void CollectPointsOfInterest()
        {
            pointsOfInterest.Clear();
            var descriptors = Layout.DistrictPointsOfInterest;
            for (int index = 0; index < descriptors.Count; index++)
            {
                var descriptor = descriptors[index];

                pointsOfInterest.Add(
                    new CityMapPointOfInterest(
                        descriptor.Id,
                        CityMapPointOfInterest.FromDistrictKind(descriptor.Kind),
                        descriptor.District,
                        descriptor.Cell,
                        descriptor.Center));
            }

            pointsOfInterest.Sort(ComparePointsOfInterest);
        }

        /// <summary>
        /// The places the map names without a lot of their own, after the
        /// sorted district lots and in legend order. Each planner is the
        /// memoised one the teleport ground already consults, so a place is
        /// present exactly when the world builds it; every position is the
        /// standing point the XYZ teleport will be asked to land on.
        /// </summary>
        private IEnumerator AppendNamedPlaces(float progress)
        {
            float rootOffset = PlayerFactory.GroundedRootOffset;

            CityFairPlan fair = CityFairPlanner.Create(Layout);
            if (fair.IsEnabled)
            {
                // The gap between two ordinary lots: the marker stands on
                // the validated south clear lane, and the ground is drawn
                // because the neighbouring lot rects overrun it.
                pointsOfInterest.Add(
                    new CityMapPointOfInterest(
                        "fair",
                        CityMapPointOfInterestKind.Fair,
                        Layout.SpatialPlan.IsCompactCoastal ? CityDistrictKind.Residential : CityDistrictKind.Nightlife,
                        fair.CenterPathSouth + Vector3.up * rootOffset,
                        fair.Bounds,
                        true));
            }

            yield return new CompositionStep("map_fair", progress);
            CityEastExitPlan eastExit = CityEastExitPlanner.Create(Layout);
            if (eastExit.IsEnabled)
            {
                // The gate itself lies inside the closed ground the
                // teleport refuses first; two metres back is the last apron
                // sample the exit fixture certifies as standable.
                float x = eastExit.CheckpointPosition.x - 2f;
                float z = eastExit.CheckpointPosition.z;
                pointsOfInterest.Add(
                    new CityMapPointOfInterest(
                        "eastern-post",
                        CityMapPointOfInterestKind.EasternPost,
                        CityDistrictKind.Yard,
                        new Vector3(
                            x,
                            eastExit.SampleRoadTop(x, z) + rootOffset,
                            z)));
            }

            // The road and village roots chart the City without a seacoast
            // plan; the port is a function of the layout, so the docks are
            // listed from every root, like the other four places.
            CityPortPlan port = SeacoastPlan?.Port ??
                                CitySeacoastPlanner.CreatePortPlan(Layout);
            if (port != null)
            {
                // The quay has no terrain sample, so the arrival keeps its
                // own deck height through the teleport's over-water path.
                pointsOfInterest.Add(
                    new CityMapPointOfInterest(
                        "docks",
                        CityMapPointOfInterestKind.Docks,
                        CityDistrictKind.NorthWaterfront,
                        port.ArrivalWorld));
            }

            yield return new CompositionStep("map_port", progress);
            CityArchShelterPlan arch = CityArchShelterPlanner.Create(Layout);
            if (arch.IsEnabled)
            {
                // The west clear lane's east edge: the west lot's teleport
                // obstacle follows lot.Size, which overruns the built
                // envelope the passage is measured from by up to 1.5 m.
                CityArchShelterClearLaneDescriptor lane = arch.ClearLanes[0];
                pointsOfInterest.Add(
                    new CityMapPointOfInterest(
                        "arch",
                        CityMapPointOfInterestKind.ArchShelter,
                        Layout.SpatialPlan.IsCompactCoastal ? CityDistrictKind.Residential : CityDistrictKind.Nightlife,
                        new Vector3(
                            lane.Footprint.xMax -
                            CityGroundTraversalPlanner.MaximumAgentRadius,
                            lane.SurfaceY + rootOffset,
                            arch.Placement.PassageFootprint.center.y)));
            }

            CityChurchPlan church = CityChurchPlanner.Create(Layout);
            if (church != null)
            {
                // Two metres before the leaf, the certified standing point;
                // the door dock is an interaction pose, not an arrival.
                Vector3 door = church.DoorGroundPosition +
                               church.EntranceOutwardDirection * 2f;
                pointsOfInterest.Add(
                    new CityMapPointOfInterest(
                        "church-entrance",
                        CityMapPointOfInterestKind.Church,
                        CityDistrictKind.Church,
                        new Vector3(
                            door.x,
                            church.GroundTopY + rootOffset,
                            door.z)));
            }
            if (CitySchoolPlan.ForLayout(Layout) is { } school)
                pointsOfInterest.Add(new CityMapPointOfInterest("city-school", CityMapPointOfInterestKind.School,
                    CityDistrictKind.Residential, ResolveNamedPlaceArrival(school.Street), school.Main, true));
            CityCafePlan cafe = CityCafePlan.Create(Layout);
            if (cafe != null)
            {
                Vector3 arrival = cafe.Cafe.DoorCenter + cafe.Cafe.DoorForward * 1.5f;
                arrival.y = cafe.FloorY + rootOffset;
                pointsOfInterest.Add(new CityMapPointOfInterest(
                    "city-cafe", CityMapPointOfInterestKind.Cafe, CityDistrictKind.Residential,
                    arrival, cafe.Bounds, true));
            }
            yield return new CompositionStep("map_buildings", progress);
            CityLaundryPlan laundry = CityLaundryPlan.ForLayout(Layout);
            if (laundry.IsEnabled)
                pointsOfInterest.Add(new CityMapPointOfInterest(
                    "laundry", CityMapPointOfInterestKind.Laundry, CityDistrictKind.Residential,
                    ResolveNamedPlaceArrival(laundry.ApproachWorld)));
            foreach (DistrictParkingPlan site in DistrictParkingPlan.ForLayout(Layout))
                pointsOfInterest.Add(new CityMapPointOfInterest(site.Id, CityMapPointOfInterestKind.Parking,
                    site.District, site.PedestrianArrival + Vector3.up * rootOffset, site.Lot, true));
            CityDogParkPlan dogPark = CityDogParkPlan.ForLayout(Layout);
            if (dogPark.IsEnabled)
                pointsOfInterest.Add(new CityMapPointOfInterest(
                    "dog-park", CityMapPointOfInterestKind.DogPark, CityDistrictKind.Residential,
                    ResolveNamedPlaceArrival(dogPark.ApproachWorld), dogPark.Footprint, true));

            yield return new CompositionStep("map_parking", progress);
            CityTerraceDistrictPlan terraces = CityTerraceDistrictPlan.ForLayout(Layout);
            if (terraces.IsEnabled)
            {
                pointsOfInterest.Add(new CityMapPointOfInterest(
                    "city-hall", CityMapPointOfInterestKind.CityHall, CityDistrictKind.Residential,
                    terraces.CityHall.Arrival, terraces.CityHall.Footprint, true));
                pointsOfInterest.Add(new CityMapPointOfInterest(
                    "terrace-courts", CityMapPointOfInterestKind.TerraceCourts, CityDistrictKind.Residential,
                    terraces.UpperArrivalWorld + Vector3.up * rootOffset));
                pointsOfInterest.Add(new CityMapPointOfInterest(
                    "terrace-underpass", CityMapPointOfInterestKind.TerraceUnderpass, CityDistrictKind.Residential,
                    terraces.LowerCrossingWorld + Vector3.up * rootOffset));
                pointsOfInterest.Add(new CityMapPointOfInterest(
                    "terrace-lower-court", CityMapPointOfInterestKind.TerraceLowerCourt, CityDistrictKind.Residential,
                    terraces.LowerCourtArrivalWorld + Vector3.up * rootOffset));
                if (terraces.HasShortcut) pointsOfInterest.Add(new CityMapPointOfInterest(
                    "terrace-shortcut", CityMapPointOfInterestKind.TerraceShortcut, CityDistrictKind.Residential,
                    terraces.ShortcutCourtArrivalWorld + Vector3.up * rootOffset));
                if (terraces.HasCourtyardLink) pointsOfInterest.Add(new CityMapPointOfInterest(
                    "terrace-landing", CityMapPointOfInterestKind.TerraceLanding, CityDistrictKind.Residential,
                    terraces.CourtyardLinkArrivalWorld + Vector3.up * rootOffset));
            }
            foreach (var bank in new[] { CityTerraceTransportBank.East, CityTerraceTransportBank.West })
            {
                foreach (CityHillsideStreetRoute route in CityHillsideStreetPlan.ForLayout(Layout).Routes)
                {
                    if (route.Bank != bank) continue;
                    bool east = bank == CityTerraceTransportBank.East;
                    pointsOfInterest.Add(new CityMapPointOfInterest(east ? "residential-summit" : "industrial-summit",
                        east ? CityMapPointOfInterestKind.ResidentialSummit : CityMapPointOfInterestKind.IndustrialSummit,
                        CityDistrictKind.Residential,
                        route.SummitArrivalWorld + Vector3.up * rootOffset));
                }
            }
            yield return new CompositionStep("map_terraces", progress);
            var court = CityHillsideAccessPlan.ForLayout(Layout).SharedCourt;
            if (court != null)
                pointsOfInterest.Add(new CityMapPointOfInterest("upper-shared-court", CityMapPointOfInterestKind.UpperSharedCourt,
                    CityDistrictKind.Residential, court.RouteWorld[0] + Vector3.up * rootOffset));
            var quarter = CityHillsideQuarterPlan.ForLayout(Layout);
            for (int i = 0; i < quarter.Bridges.Count; i++)
            {
                var bridge = quarter.Bridges[i];
                var link = bridge.Link;
                bool summit = link.Id == "summit";
                Vector3 centre = bridge.DeckCenterWorld;
                Vector3 foot = new Vector3(centre.x, link.PavementTopAt(centre.x), link.NorthSidewalk[0].z);
                pointsOfInterest.Add(new CityMapPointOfInterest("upper-" + link.Id + "-bridge",
                    summit ? CityMapPointOfInterestKind.UpperSummitBridge : CityMapPointOfInterestKind.UpperCourtBridge,
                    CityDistrictKind.Residential, foot + Vector3.up * rootOffset, bridge.DeckBounds, true));
            }
            yield return new CompositionStep("map_ridge", progress);
            foreach (CityKioskSitePlan kiosk in CityKioskSites.ForLayout(Layout).Sites)
                pointsOfInterest.Add(new CityMapPointOfInterest(kiosk.StableId, CityMapPointOfInterestKind.RidgeKiosk,
                    kiosk.District, kiosk.Approach + Vector3.up * rootOffset, kiosk.Bounds, true));
            if (CityPawnshopPlan.TryCreate(Layout, out var pawnshop))
                pointsOfInterest.Add(new CityMapPointOfInterest("pawnshop", CityMapPointOfInterestKind.Pawnshop,
                    CityDistrictKind.Residential, pawnshop.ReturnWorld, pawnshop.Bounds, true));
            yield return new CompositionStep("map_shops", progress);
            var loft = CityPigeonLoftPlan.ForLayout(Layout);
            if (loft.IsEnabled)
                pointsOfInterest.Add(new CityMapPointOfInterest("ridge-pigeon-loft", CityMapPointOfInterestKind.PigeonLoft,
                    CityDistrictKind.Residential, loft.Approach + Vector3.up * rootOffset, loft.Bounds, true));
            var descent = CityPawnshopDescentPlan.ForLayout(Layout);
            if (descent.IsEnabled)
                pointsOfInterest.Add(new CityMapPointOfInterest("pawnshop-descent", CityMapPointOfInterestKind.PawnshopDescent,
                    CityDistrictKind.Residential, descent.UpperArrivalWorld + Vector3.up * rootOffset));
            var glass = CityGlassReturnSitePlan.ForLayout(Layout);
            if (glass.IsEnabled)
                pointsOfInterest.Add(new CityMapPointOfInterest(CityGlassReturnSitePlan.StableId, CityMapPointOfInterestKind.GlassReturn,
                    CityDistrictKind.Residential, glass.Approach + Vector3.up * rootOffset, glass.Bounds, true));
            if (RidgeRavinePlan.ForLayout(Layout) is { } ruin)
                pointsOfInterest.Add(new CityMapPointOfInterest("ravine-house", CityMapPointOfInterestKind.RavineHouse,
                    CityDistrictKind.Residential, ruin.Arrival, ruin.Bounds, true));
            if (TheaterPlan.ForLayout(Layout) is { } theater)
                pointsOfInterest.Add(new CityMapPointOfInterest(TheaterPlan.Id, CityMapPointOfInterestKind.Theater,
                    CityDistrictKind.Industrial, theater.Arrival, theater.Footprint, true));
            if (RidgeMotelPlan.ForLayout(Layout) is { } motel)
                pointsOfInterest.Add(new CityMapPointOfInterest(RidgeMotelPlan.Id, CityMapPointOfInterestKind.RidgeMotel,
                    CityDistrictKind.Residential, motel.Arrival + Vector3.up * rootOffset, motel.Court, true));
            if (RidgeGaragePlan.ForLayout(Layout) is { } garage)
            {
                pointsOfInterest.Add(new CityMapPointOfInterest(RidgeGaragePlan.StableId, CityMapPointOfInterestKind.RidgeGarage,
                    CityDistrictKind.Residential, garage.LowerArrival + Vector3.up * rootOffset));
                pointsOfInterest.Add(new CityMapPointOfInterest(RidgeGaragePlan.StableId + "-roof", CityMapPointOfInterestKind.RidgeGarageRoof,
                    CityDistrictKind.Residential, garage.RoofArrival + Vector3.up * rootOffset));
            }
            yield return new CompositionStep("map_services", progress);
            if (CemeteryEngravingWorkshop.ForLayout(Layout) is { } workshop)
                pointsOfInterest.Add(new CityMapPointOfInterest(CemeteryEngravingWorkshop.StableId,
                    CityMapPointOfInterestKind.Engraver, CityDistrictKind.Cemetery,
                    workshop.Approach + Vector3.up * rootOffset, workshop.Footprint, true));
            var cobbler = CityCobblerSitePlan.ForLayout(Layout);
            if (cobbler.IsEnabled)
                pointsOfInterest.Add(new CityMapPointOfInterest(CityCobblerSitePlan.StableId, CityMapPointOfInterestKind.Cobbler,
                    CityDistrictKind.Residential, cobbler.Approach + Vector3.up * rootOffset, cobbler.Bounds, true));
            foreach (var stair in CityServiceStairPlan.Lowland(Layout))
            {
                bool hall = stair.Id == CityHillsideShortcut.Workshop;
                var landing = hall ? stair.Floors[1] : stair.Floors[0];
                pointsOfInterest.Add(new CityMapPointOfInterest(stair.Id, hall ? CityMapPointOfInterestKind.WorkshopWalk :
                    CityMapPointOfInterestKind.CulvertWalk, CityDistrictKind.Industrial, landing.Center + Vector3.up * rootOffset));
            }
            foreach (var stair in CityHillsideAccessPlan.ForLayout(Layout).Passages)
            {
                var kind = stair.Id switch
                {
                    RidgePassagePlan.House => CityMapPointOfInterestKind.ThroughHouse,
                    RidgePassagePlan.Gallery => CityMapPointOfInterestKind.LaundryGallery,
                    _ => CityMapPointOfInterestKind.CourtSteps
                };
                var landing = stair.Floors[stair.Id == RidgePassagePlan.Gallery ? 2 : 0];
                pointsOfInterest.Add(new CityMapPointOfInterest(stair.Id, kind, CityDistrictKind.Residential,
                    landing.Center + Vector3.up * rootOffset));
            }
            if (CityHillsideAccessPlan.ForLayout(Layout).GableCourt is { } gable)
                pointsOfInterest.Add(new CityMapPointOfInterest(gable.Id, CityMapPointOfInterestKind.GableWalk,
                    CityDistrictKind.Residential, gable.Floors[gable.Floors.Count - 2].Center + Vector3.up * rootOffset));
            if (RidgeCellarPlan.ForLayout(Layout) is { } cellars)
                pointsOfInterest.Add(new CityMapPointOfInterest(RidgeCellarPlan.Id, CityMapPointOfInterestKind.RidgeCellars,
                    CityDistrictKind.Residential, cellars.Arrival + Vector3.up * rootOffset,
                    CityRoadPolygon.Bounds(cellars.ShellOutline), true));
        }

        private Vector3 ResolveNamedPlaceArrival(Vector3 approach)
        {
            if (CityTerrainSurfacePlan.TrySampleGroundTop(Layout, new Vector2(approach.x, approach.z),
                out float top, out CitySurfaceDescriptor surface) && !surface.IsWater) approach.y = top;
            return approach + Vector3.up * PlayerFactory.GroundedRootOffset;
        }

        private static int CompareBarLots(BuildingLot left, BuildingLot right)
        {
            int rowComparison = left.Cell.y.CompareTo(right.Cell.y);
            return rowComparison != 0
                ? rowComparison
                : left.Cell.x.CompareTo(right.Cell.x);
        }

        private static int ComparePointsOfInterest(
            CityMapPointOfInterest left,
            CityMapPointOfInterest right)
        {
            int districtComparison =
                left.District.CompareTo(right.District);
            return districtComparison != 0
                ? districtComparison
                : string.Compare(
                    left.StableId,
                    right.StableId,
                    StringComparison.Ordinal);
        }

        private static bool WasMapTogglePressed()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard != null && keyboard.mKey.wasPressedThisFrame)
            {
                return true;
            }

            Gamepad gamepad = Gamepad.current;
            return gamepad != null &&
                   gamepad.selectButton.wasPressedThisFrame;
        }

        private static bool WasCancelPressed()
        {
            return GameInput.WasPressed(
                GameInputAction.Cancel, GameInputContext.Menu);
        }

        private static bool WasConfirmPressed()
        {
            return GameInput.WasPressed(
                GameInputAction.Interact, GameInputContext.Menu);
        }

        private static int ReadSelectionDelta()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard != null)
            {
                if (keyboard.leftArrowKey.wasPressedThisFrame)
                {
                    return -1;
                }

                if (keyboard.rightArrowKey.wasPressedThisFrame)
                {
                    return 1;
                }
            }

            Gamepad gamepad = Gamepad.current;
            if (gamepad != null)
            {
                if (gamepad.dpad.left.wasPressedThisFrame)
                {
                    return -1;
                }

                if (gamepad.dpad.right.wasPressedThisFrame)
                {
                    return 1;
                }
            }

            return 0;
        }

    }
}
