using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using UnityEngine;
using UnityEngine.InputSystem;

namespace BarPromenade
{
    public enum CityMapPointKind
    {
        MapObject,
        Bar,
        Home,
        Supermarket,
        PointOfInterest,
        OpenArea,
        BusStop,
        Player,
        Tunnel,
        BoatStation,
        Hairpin,
        Bridge,
        Plateau,
        Cafe,
        Cableway,

        /// <summary>A village house, the chapel, the adit or the graves.
        /// </summary>
        Village,

        /// <summary>
        /// The one at the head of the lane. Its own kind because the whole
        /// village points at it and the chart should say so too.
        /// </summary>
        MothersHouse,

        /// <summary>
        /// One square of the map's even teleport lattice. It names no
        /// landmark - it is the ground itself, offered so the whole chart is
        /// a destination and not only the places something happens to stand.
        /// </summary>
        GroundSquare
    }

    /// <summary>
    /// One semantic point on either map tab. This is deliberately separate
    /// from the debug-teleport selection: WorldPosition is the coordinate the
    /// chart presents, not a promise that it is a safe spawn destination.
    /// </summary>
    public readonly struct CityMapPointDescriptor
    {
        internal CityMapPointDescriptor(
            string stableId,
            GameAreaId area,
            CityMapPointKind kind,
            string label,
            Vector3 worldPosition,
            int priority,
            Vector2 screenHitSize,
            Rect worldXZHitBounds = default,
            bool usesWorldHitBounds = false)
        {
            StableId = stableId ?? string.Empty;
            Area = area;
            Kind = kind;
            Label = label ?? string.Empty;
            WorldPosition = worldPosition;
            Priority = priority;
            ScreenHitSize = screenHitSize;
            WorldXZHitBounds = worldXZHitBounds;
            UsesWorldHitBounds = usesWorldHitBounds;
        }

        public string StableId { get; }
        public GameAreaId Area { get; }
        public CityMapPointKind Kind { get; }
        public string Label { get; }
        public Vector3 WorldPosition { get; }
        internal int Priority { get; }
        internal Vector2 ScreenHitSize { get; }
        internal Rect WorldXZHitBounds { get; }
        internal bool UsesWorldHitBounds { get; }
    }

    public sealed partial class CityMapController
    {
        private enum AreaMapCommandType
        {
            SelectArea,
            RequestTravel
        }

        private readonly struct AreaMapCommand
        {
            public AreaMapCommand(
                AreaMapCommandType type,
                GameAreaId area)
            {
                Type = type;
                Area = area;
            }

            public AreaMapCommandType Type { get; }
            public GameAreaId Area { get; }
        }

        private static readonly IReadOnlyList<GameAreaId> MapAreas =
            new ReadOnlyCollection<GameAreaId>(
                new List<GameAreaId>
                {
                    GameAreaId.City,
                    GameAreaId.MountainRoad,
                    GameAreaId.AlpineVillage
                });

        private readonly Queue<AreaMapCommand> pendingAreaMapCommands =
            new Queue<AreaMapCommand>();
        private readonly List<CityMapPointDescriptor> cityMapPoints =
            new List<CityMapPointDescriptor>(176);
        private readonly List<CityMapPointDescriptor> mountainMapPoints =
            new List<CityMapPointDescriptor>(20);
        private readonly List<CityMapPointDescriptor> villageMapPoints =
            new List<CityMapPointDescriptor>(24);

        private Func<AreaTravelRequest, bool> areaTravelRequested;
        private bool areaTabsConfigured;

        // The charting of the tabs, held back until somebody looks at them.
        // The two foreign tabs are pure plans that cost over a second to
        // build, and a scene root used to pay for them under the loading
        // bar to draw a chart nobody had opened. Null once it has run.
        private Action deferredAreaConfiguration;
        private GameAreaId currentArea = GameAreaId.City;
        private GameAreaId selectedArea = GameAreaId.City;
        private CityMapMountainRoadOverlay mountainRoadOverlay =
            CityMapMountainRoadOverlay.Empty;

        // The village charts with the same presentation type: a polyline and
        // a rectangle is all either tab is. Its polyline is the lane and its
        // rectangle is the walkable extent, and it carries no landmarks -
        // the places up there are map POINTS, which is the mechanism the
        // inspector and the teleport already use.
        private CityMapMountainRoadOverlay villageOverlay =
            CityMapMountainRoadOverlay.Empty;
        private IReadOnlyList<AlpineVillagePlotDescriptor> villagePlots =
            Array.Empty<AlpineVillagePlotDescriptor>();
        private int selectedMapPointIndex = -1;
        private int mapPointFocusRevision;

        // The ground of the area the player is STANDING in. Only that one is
        // ever needed: the other tab charts a scene that is not loaded, and
        // reaching it is a transition rather than a teleport.
        private ICityMapTeleportGround currentAreaGround;
        private CityMapTeleportLattice teleportLattice =
            CityMapTeleportLattice.Empty;
        private bool teleportLatticeBuilt;

        // Where the lattice squares begin inside the current area's point
        // catalog, so a pointer that lands on empty ground can be turned
        // into a point index without searching.
        private int teleportSquarePointOffset = -1;

        /// <summary>
        /// One mountain-road square in metres. The city takes its own cell
        /// spacing instead, so a square there is a city cell and the lattice
        /// never cuts a block in half.
        /// </summary>
        public const float MountainRoadTeleportCellSize = 8f;

        /// <summary>
        /// How long the map waits after its scene reports ready before it
        /// charts the deferred tabs on its own. Long enough that the first
        /// frames go to the world the player is standing in; short enough
        /// that an M press a moment later finds them already drawn.
        /// Unscaled seconds: the warm must not wait out a paused clock.
        /// </summary>
        public const float IdleAreaWarmDelaySeconds = 3f;

        public bool AreaTabsConfigured => areaTabsConfigured;
        public IReadOnlyList<GameAreaId> AreaTabs => MapAreas;
        public GameAreaId CurrentArea => currentArea;
        public GameAreaId SelectedArea => selectedArea;
        public CityMapMountainRoadOverlay MountainRoadOverlay =>
            mountainRoadOverlay;
        public CityMapMountainRoadOverlay AlpineVillageOverlay =>
            villageOverlay;
        public AlpineVillagePlan AlpineVillagePlan => villageOverlay.SourceVillagePlan;

        /// <summary>The overlay of whichever tab is showing, or empty on the
        /// City tab, which draws itself from the layout.</summary>
        public CityMapMountainRoadOverlay ActiveAreaOverlay =>
            GetAreaOverlay(selectedArea);
        public bool IsSelectedAreaCurrent => selectedArea == currentArea;
        public bool CanRequestSelectedAreaTravel =>
            areaTabsConfigured &&
            selectedArea != currentArea &&
            !GameSessionState.IsRidingAVehicle &&
            areaTravelRequested != null;
        public bool IsCityMapInteractionActive =>
            selectedArea == GameAreaId.City &&
            currentArea == GameAreaId.City;
        public bool ShouldDrawPlayerOnSelectedArea =>
            selectedArea == currentArea;
        public bool MapPointInspectionEnabled { get; private set; }
        public int SelectedMapPointIndex => selectedMapPointIndex;
        public int MapPointFocusRevision => mapPointFocusRevision;
        public IReadOnlyList<CityMapPointDescriptor> ActiveMapPoints =>
            GetMapPoints(selectedArea);

        /// <summary>
        /// The one point of a given kind on the tab being looked at.
        /// The chart draws its own marks from the plan and does not
        /// otherwise read the point list, which is built for the
        /// inspector and the teleport; this is how a chart mark finds
        /// the coordinate those two already agree on.
        /// </summary>
        internal bool TryGetActiveMapPoint(
            CityMapPointKind kind,
            out CityMapPointDescriptor point)
        {
            IReadOnlyList<CityMapPointDescriptor> points =
                ActiveMapPoints;
            for (int index = 0; index < points.Count; index++)
            {
                if (points[index].Kind == kind)
                {
                    point = points[index];
                    return true;
                }
            }

            point = default;
            return false;
        }

        public Rect ActiveDisplayWorldXZBounds
        {
            get
            {
                CityMapMountainRoadOverlay overlay =
                    GetAreaOverlay(selectedArea);
                return overlay != null && !overlay.IsEmpty
                    ? overlay.DisplayWorldXZBounds
                    : DisplayWorldXZBounds;
            }
        }

        public Vector2 ActiveMapReferenceWorldSize =>
            selectedArea == GameAreaId.City && Layout != null
                ? Layout.NodeSpacing
                : new Vector2(
                    MountainRoadTeleportCellSize,
                    MountainRoadTeleportCellSize);

        /// <summary>
        /// The chart data of one tab, or null for the City, which is drawn
        /// from its own layout rather than from an overlay.
        /// </summary>
        public CityMapMountainRoadOverlay GetAreaOverlay(GameAreaId area)
        {
            switch (area)
            {
                case GameAreaId.MountainRoad:
                    return mountainRoadOverlay;
                case GameAreaId.AlpineVillage:
                    return villageOverlay;
                default:
                    return null;
            }
        }

        /// <summary>
        /// The side of one teleport square on the selected tab. It is the
        /// same length the viewport keeps readable, so a square is never
        /// smaller on screen than a comfortable click.
        /// </summary>
        public float ActiveTeleportCellSize
        {
            get
            {
                Vector2 reference = ActiveMapReferenceWorldSize;
                return Mathf.Max(
                    CityMapTeleportLatticeBuilder.MinimumCellSize,
                    Mathf.Min(reference.x, reference.y));
            }
        }

        /// <summary>
        /// What the lattice lines are measured from, so they land on the
        /// features the chart already draws: the city's own world origin,
        /// and the tunnel portal on the mountain road.
        /// </summary>
        public Vector2 ActiveTeleportOriginAnchor =>
            selectedArea == GameAreaId.City && Layout != null
                ? new Vector2(Layout.WorldOrigin.x, Layout.WorldOrigin.z)
                : Vector2.zero;

        /// <summary>
        /// The squares of the selected tab that are real destinations. Empty
        /// on the tab the player is not standing in, and empty until the
        /// point inspector asks for it.
        /// </summary>
        public CityMapTeleportLattice ActiveTeleportLattice =>
            selectedArea == currentArea
                ? teleportLattice
                : CityMapTeleportLattice.Empty;

        public void ConfigureAreas(
            GameAreaId activeArea,
            IReadOnlyList<Vector3> mountainRouteSamples,
            Rect mountainPlateauBounds,
            Func<AreaTravelRequest, bool> travelRequested)
        {
            ConfigureAreas(
                activeArea,
                CityMapMountainRoadOverlayBuilder.Create(
                    mountainRouteSamples,
                    mountainPlateauBounds),
                travelRequested);
        }

        public void ConfigureAreas(
            GameAreaId activeArea,
            CityMapMountainRoadOverlay mountainPresentation,
            Func<AreaTravelRequest, bool> travelRequested,
            ICityMapTeleportGround activeAreaGround = null,
            CityMapMountainRoadOverlay villagePresentation = null,
            IReadOnlyList<AlpineVillagePlotDescriptor> villageLandmarks = null)
        {
            if (!IsKnownArea(activeArea))
            {
                throw new ArgumentOutOfRangeException(nameof(activeArea));
            }

            mountainRoadOverlay = mountainPresentation ??
                throw new ArgumentNullException(nameof(mountainPresentation));
            if (mountainRoadOverlay.IsEmpty)
            {
                throw new ArgumentException(
                    "The mountain-road tab needs a visible route.",
                    nameof(mountainPresentation));
            }

            // The village tab may be absent - a caller charting only the two
            // older areas is still valid - but standing in it without one is
            // not, because the tab the player is on has to draw something.
            villageOverlay = villagePresentation ??
                CityMapMountainRoadOverlay.Empty;
            if (activeArea == GameAreaId.AlpineVillage &&
                villageOverlay.IsEmpty)
            {
                throw new ArgumentException(
                    "The village tab needs a visible lane.",
                    nameof(villagePresentation));
            }

            villagePlots = villageLandmarks ??
                Array.Empty<AlpineVillagePlotDescriptor>();

            if (activeAreaGround != null &&
                activeAreaGround.Area != activeArea)
            {
                throw new ArgumentException(
                    "The teleport ground must belong to the active area.",
                    nameof(activeAreaGround));
            }

            areaTravelRequested = travelRequested;
            currentArea = activeArea;
            selectedArea = activeArea;
            areaTabsConfigured = true;
            // A direct configuration supersedes a deferred one; the deferred
            // closure itself lands here with the field already cleared.
            deferredAreaConfiguration = null;
            pendingAreaMapCommands.Clear();
            SelectedMapObjectIndex = -1;
            selectedMapPointIndex = -1;
            currentAreaGround = activeAreaGround;
            ResetTeleportLattice();
            RebuildMapPointCatalogs();
        }

        /// <summary>
        /// Holds the charting of the tabs until the map is first looked at.
        /// The closure is expected to end in one of the ConfigureAreas
        /// overloads; until it runs the controller reports no tabs at all,
        /// exactly as an unconfigured one always has.
        /// </summary>
        internal void ConfigureAreasOnFirstUse(Action configure)
        {
            deferredAreaConfiguration = configure ??
                throw new ArgumentNullException(nameof(configure));
        }

        /// <summary>
        /// Charts the deferred tabs after <see cref="IdleAreaWarmDelaySeconds"/>
        /// of the scene being ready, so the first M press does not stall on
        /// them. A press that comes sooner charts them itself and the warm
        /// then finds nothing left to do. Started by the scene root once it
        /// reports initialized; a no-op when nothing was deferred.
        /// </summary>
        internal void ScheduleIdleAreaWarm()
        {
            if (deferredAreaConfiguration == null)
            {
                return;
            }

            StartCoroutine(WarmAreasWhenIdle());
        }

        private IEnumerator WarmAreasWhenIdle()
        {
            double earliest = Time.realtimeSinceStartupAsDouble + IdleAreaWarmDelaySeconds;
            // DestinationReady prunes non-neighbour plans. The City map also
            // needs the village, even though the road is the only direct exit.
            while (deferredAreaConfiguration != null)
            {
                if (!SceneTransitionService.IsTransitioning && !AreaTravelService.IsTraveling)
                {
                    bool ready = CityLayoutCache.PrimeForeignAreaPlans(Layout.Seed);
                    double delay = earliest - Time.realtimeSinceStartupAsDouble;
                    if (delay > 0)
                    {
                        yield return new WaitForSecondsRealtime((float)delay);
                        continue;
                    }
                    if (ready)
                    {
                        EnsureAreasConfigured();
                        yield break;
                    }
                }
                yield return null;
            }
        }

        private void EnsureAreasConfigured()
        {
            Action configure = deferredAreaConfiguration;
            if (configure == null)
            {
                return;
            }

            // Cleared before it runs: a closure that throws is a programming
            // error to surface once, not on every frame the map is open.
            deferredAreaConfiguration = null;
            configure();
        }

        public bool SelectArea(GameAreaId area)
        {
            EnsureAreasConfigured();
            if (!areaTabsConfigured || !IsKnownArea(area))
            {
                return false;
            }

            if (area == GameAreaId.City) LoadDeferredCityBusNetwork();
            bool changed = selectedArea != area;
            selectedArea = area;
            SelectedMapObjectIndex = -1;
            selectedMapPointIndex = -1;
            mapPointFocusRevision++;
            if (changed)
            {
                RetroAudio.Play(RetroSfxId.UiMove);
                GameLog.Info(
                    "map",
                    "area_tab_selected",
                    GameLog.Field("area", area.ToString()),
                    GameLog.Field(
                        "current_area",
                        currentArea.ToString()));
            }

            return changed;
        }

        public bool RequestSelectedAreaTravel()
        {
            return RequestAreaTravel(selectedArea);
        }

        public bool RequestAreaTravel(GameAreaId destinationArea)
        {
            return RequestAreaTravel(
                new AreaTravelRequest(
                    destinationArea,
                    AreaArrivalToken.MapTeleport),
                "area_travel");
        }

        private bool RequestAreaTravel(
            AreaTravelRequest request,
            string closeReason)
        {
            EnsureAreasConfigured();
            if (!areaTabsConfigured ||
                !IsKnownArea(request.DestinationArea) ||
                request.DestinationArea == currentArea ||
                GameSessionState.IsRidingAVehicle ||
                areaTravelRequested == null)
            {
                // The ride is itself an area travel already in flight. A
                // second one asked for from the chart would race it.
                return false;
            }

            if (!areaTravelRequested(request))
            {
                GameLog.Warning(
                    "map",
                    "area_travel_rejected",
                    GameLog.Field("from_area", currentArea.ToString()),
                    GameLog.Field(
                        "to_area",
                        request.DestinationArea.ToString()),
                    GameLog.Field(
                        "arrival",
                        request.ArrivalToken.ToString()));
                return false;
            }

            if (IsOpen)
            {
                Close(false, closeReason);
            }

            RetroAudio.Play(RetroSfxId.UiConfirm);
            GameLog.Info(
                "map",
                "area_travel_requested",
                GameLog.Field("from_area", currentArea.ToString()),
                GameLog.Field(
                    "to_area",
                    request.DestinationArea.ToString()),
                GameLog.Field(
                    "arrival",
                    request.ArrivalToken.ToString()),
                GameLog.Field(
                    "has_point",
                    request.HasArrivalPosition),
                GameLog.Field("x", request.ArrivalPosition.x),
                GameLog.Field("z", request.ArrivalPosition.z));
            return true;
        }

        public string GetAreaLabel(GameAreaId area)
        {
            switch (area)
            {
                case GameAreaId.City:
                    return LocalizationService.Get("map.area.city");
                case GameAreaId.MountainRoad:
                    return LocalizationService.Get(
                        "map.area.mountain_road");
                case GameAreaId.AlpineVillage:
                    return LocalizationService.Get(
                        "map.area.alpine_village");
                default:
                    return area.ToString();
            }
        }

        public Vector3 GetSelectedAreaTravelTargetPosition()
        {
            EnsureAreasConfigured();
            if (selectedArea == GameAreaId.MountainRoad)
            {
                return mountainRoadOverlay.TunnelPosition;
            }

            if (selectedArea == GameAreaId.AlpineVillage)
            {
                // The lane foot, which is where the cabin puts you down.
                return villageOverlay.TunnelPosition;
            }

            if (MountainBoundaryPlan != null &&
                MountainBoundaryPlan.HasTunnel)
            {
                return MountainBoundaryPlan.Tunnel.PortalGroundCenter;
            }

            Rect bounds = DisplayWorldXZBounds;
            return new Vector3(bounds.center.x, 0f, bounds.center.y);
        }

        public IReadOnlyList<CityMapPointDescriptor> GetMapPoints(
            GameAreaId area)
        {
            switch (area)
            {
                case GameAreaId.City:
                    return cityMapPoints;
                case GameAreaId.MountainRoad:
                    return mountainMapPoints;
                case GameAreaId.AlpineVillage:
                    return villageMapPoints;
                default:
                    return Array.Empty<CityMapPointDescriptor>();
            }
        }

        public bool SetMapPointInspectionEnabled(bool enabled)
        {
            if (MapPointInspectionEnabled == enabled)
            {
                return false;
            }

            MapPointInspectionEnabled = enabled;
            selectedMapPointIndex = -1;
            mapPointFocusRevision++;
            if (enabled)
            {
                // The lattice is charted the first time somebody asks to
                // see it, not at Initialize: it probes the walkable mask a
                // few thousand times, and a player who never opens the
                // inspector should never pay for it.
                EnsureTeleportLattice();

                // Only the LOT selection is dropped, not debug mode itself.
                // The two used to cancel each other on the grounds that a
                // map click cannot mean two things at once - which is true
                // of the click and false of the modes. Turning the
                // inspector on meant losing the ability to teleport at all,
                // and picking a precise point is exactly when you most want
                // it. The click stays unambiguous because the inspector
                // takes it: while it is on, markers pick POINTS and the
                // whole-lot buttons go quiet.
                SelectedMapObjectIndex = -1;
            }

            RetroAudio.Play(RetroSfxId.UiMove);
            GameLog.Info(
                "map",
                "point_inspection_mode_changed",
                GameLog.Field("enabled", enabled),
                GameLog.Field("area", selectedArea.ToString()));
            return true;
        }

        public bool SelectMapPoint(int pointIndex)
        {
            return SelectMapPoint(pointIndex, true);
        }

        /// <summary>
        /// Picks a point, and says whether the chart should be pulled back
        /// under it.
        ///
        /// Key cycling has to recentre - the next point is usually off
        /// screen and there is no other way to see where it went. A POINTER
        /// pick must not: the square is already under the cursor, and
        /// dragging the map out from under the hand on every click is the
        /// difference between choosing a square and chasing one. That did
        /// not matter while every point was a landmark and clicks were rare;
        /// with a lattice, clicking is the whole interaction.
        /// </summary>
        public bool SelectMapPoint(int pointIndex, bool recentre)
        {
            IReadOnlyList<CityMapPointDescriptor> points = ActiveMapPoints;
            if (!MapPointInspectionEnabled ||
                pointIndex < 0 ||
                pointIndex >= points.Count)
            {
                return false;
            }

            bool changed = selectedMapPointIndex != pointIndex;
            selectedMapPointIndex = pointIndex;
            if (changed)
            {
                if (recentre)
                {
                    mapPointFocusRevision++;
                }

                RetroAudio.Play(RetroSfxId.UiMove);
                CityMapPointDescriptor point = points[pointIndex];
                Vector3 position = ResolveMapPointWorldPosition(point);
                GameLog.Info(
                    "map",
                    "point_selected",
                    GameLog.Field("area", point.Area.ToString()),
                    GameLog.Field("point_id", point.StableId),
                    GameLog.Field("world_x", position.x),
                    GameLog.Field("world_y", position.y),
                    GameLog.Field("world_z", position.z));
            }

            return true;
        }

        public bool TryGetSelectedMapPoint(
            out CityMapPointDescriptor point,
            out Vector3 worldPosition)
        {
            IReadOnlyList<CityMapPointDescriptor> points = ActiveMapPoints;
            if (!MapPointInspectionEnabled ||
                selectedMapPointIndex < 0 ||
                selectedMapPointIndex >= points.Count)
            {
                point = default;
                worldPosition = default;
                return false;
            }

            point = points[selectedMapPointIndex];
            worldPosition = ResolveMapPointWorldPosition(point);
            return true;
        }

        /// <summary>
        /// Whether the selected point is somewhere the map can actually put
        /// the player right now.
        ///
        /// This used to demand debug mode ON TOP of the inspector, on the
        /// grounds that it is a debug tool and not a fast-travel system.
        /// That gate cost more than it bought. The inspector is already a
        /// mode nobody enters by accident, and the second switch lived in
        /// another window in another scene - so the mode simply looked
        /// broken: you pick a point, you read its coordinates, and there is
        /// nothing to press. Turning the inspector on IS the decision.
        ///
        /// What still has to hold is the area. The other tab's points chart
        /// somewhere else, and moving between areas is a scene transition
        /// rather than a `Motor.Teleport` - that is what
        /// <see cref="RequestAreaTravel"/> is for.
        /// </summary>
        public bool CanTeleportToSelectedMapPoint =>
            MapPointInspectionEnabled &&
            IsOpen &&
            !GameSessionState.IsRidingAVehicle &&
            player.GameObject != null &&
            player.Motor != null &&
            TryGetSelectedMapPoint(
                out CityMapPointDescriptor point,
                out _) &&
            point.Area == currentArea;

        /// <summary>
        /// Sends the player to the exact point that is selected, rather than
        /// to the middle of whatever region contains it.
        ///
        /// This is the half the whole-lot teleport never had. A precinct like
        /// the cemetery or the yards is one entry in
        /// <see cref="MapObjects"/> covering a whole area, so confirming it
        /// could only ever mean "somewhere in there". A map point is a
        /// coordinate, and this puts the player on it.
        ///
        /// The arrival is still clamped to walkable ground, exactly as the
        /// area teleport clamps its own: a point is a place the chart draws,
        /// not a promise that a capsule fits there. A point that cannot be
        /// clamped is refused and logged rather than dropping the hero into
        /// scenery.
        /// </summary>
        public bool ConfirmMapPointTeleport()
        {
            if (!CanTeleportToSelectedMapPoint ||
                !TryGetSelectedMapPoint(
                    out CityMapPointDescriptor point,
                    out Vector3 worldPosition))
            {
                return false;
            }

            if (!TryClampToWalkableGround(
                    worldPosition,
                    out Vector3 destination))
            {
                RetroAudio.Play(RetroSfxId.UiCancel);
                GameLog.Warning(
                    "map",
                    "map_point_teleport_unreachable",
                    GameLog.Field("point_id", point.StableId),
                    GameLog.Field("world_x", worldPosition.x),
                    GameLog.Field("world_z", worldPosition.z));
                return false;
            }

            Close(false, "map_point_teleport");
            cityArrivalPreparation?.Invoke(destination);
            player.Motor.Teleport(destination);
            RetroAudio.Play(RetroSfxId.UiConfirm);
            GameLog.Info(
                "map",
                "map_point_teleported",
                GameLog.Field("area", point.Area.ToString()),
                GameLog.Field("point_id", point.StableId),
                GameLog.Field("x", destination.x),
                GameLog.Field("z", destination.z));
            return true;
        }

        /// <summary>
        /// Whether the selected point is a door the chart can open rather
        /// than a place it can only put the hero next to.
        ///
        /// Only the mother's house has one. Every other point on every tab
        /// is somewhere out of doors, and the whole village is charted by
        /// its door docks, so "go there" and "go in" are the same gesture
        /// everywhere else. Hers is the one the village points at, and the
        /// chart stopping on her doorstep was the one place the answer
        /// "you are there" was not the answer.
        ///
        /// Unlike the teleport this does not care which tab the hero stands
        /// in. It is a scene load rather than a `Motor.Teleport`, and the
        /// way back does not depend on the way in: the exit asks the village
        /// for its own dock rather than remembering where the hero came
        /// from, so whoever opens this door walks out into her lane.
        ///
        /// Opening it from below is therefore a one-way trip up, and that is
        /// deliberate rather than overlooked. The chart is already a way up
        /// - area travel carries the hero City to village today - so this
        /// adds no route the map did not have; `§18` forbids a second way up
        /// ON FOOT, and the cableway is still the only one. What it does
        /// change is the picture: a cross-area move normally shows the
        /// mountain-to-village loading art, and this shows the door instead,
        /// which for "go inside her house" is arguably the truer of the two.
        /// </summary>
        public bool CanEnterSelectedMapPointDoor =>
            MapPointInspectionEnabled &&
            IsOpen &&
            !GameSessionState.IsRidingAVehicle &&
            !SceneTransitionService.IsTransitioning &&
            TryGetSelectedMapPoint(
                out CityMapPointDescriptor point,
                out _) &&
            point.Kind == CityMapPointKind.MothersHouse;

        /// <summary>
        /// Opens the selected door and loads what is behind it.
        ///
        /// This is the same door load the entrance itself performs, so the
        /// interior cannot tell the two apart and neither can the exit.
        /// </summary>
        public bool ConfirmMapPointDoorEntry()
        {
            if (!CanEnterSelectedMapPointDoor ||
                !TryGetSelectedMapPoint(
                    out CityMapPointDescriptor point,
                    out _))
            {
                return false;
            }

            // Every other door load in the game silences the motor first
            // and hands input back only if the request is refused. The
            // load is Single, so on success this player is destroyed and
            // the destination builds its own.
            player.Motor?.SetInputEnabled(false);
            if (!SceneTransitionService.RequestDoorLoad(
                    SceneIds.MothersHouseInterior,
                    DoorTransitionDirection.EnterApartment,
                    out string operationId))
            {
                player.Motor?.SetInputEnabled(true);
                RetroAudio.Play(RetroSfxId.UiCancel);
                GameLog.Warning(
                    "map",
                    "map_point_door_rejected",
                    GameLog.Field("point_id", point.StableId),
                    GameLog.Field("operation_id", operationId));
                return false;
            }

            GameSessionState.EnterMothersHouse();
            Close(false, "map_point_door_entry");
            RetroAudio.Play(RetroSfxId.UiConfirm);
            GameLog.Info(
                "map",
                "map_point_door_entered",
                GameLog.Field("from_area", currentArea.ToString()),
                GameLog.Field("point_id", point.StableId),
                GameLog.Field("operation_id", operationId));
            return true;
        }

        /// <summary>
        /// Whether the selected point is on the OTHER tab and the trip there
        /// can be started.
        ///
        /// The panel used to stop at "point is in another area", which is a
        /// statement of fact standing in for an answer. Getting there is a
        /// scene transition rather than a `Motor.Teleport` - that part was
        /// always right - but the transition is a thing the map can start,
        /// and it can carry the coordinate with it.
        /// </summary>
        public bool CanTravelToSelectedMapPoint =>
            MapPointInspectionEnabled &&
            IsOpen &&
            areaTabsConfigured &&
            areaTravelRequested != null &&
            TryGetSelectedMapPoint(
                out CityMapPointDescriptor travelPoint,
                out _) &&
            travelPoint.Area != currentArea &&
            IsKnownArea(travelPoint.Area);

        /// <summary>
        /// Loads the other area and arrives ON the selected point.
        ///
        /// The destination root clamps the coordinate to its own ground
        /// before spawning, because a chart draws places and does not
        /// promise a capsule fits in them - and if that fails it falls back
        /// to its ordinary front door rather than dropping the hero into
        /// scenery.
        /// </summary>
        public bool ConfirmMapPointTravel()
        {
            if (!CanTravelToSelectedMapPoint ||
                !TryGetSelectedMapPoint(
                    out CityMapPointDescriptor point,
                    out Vector3 worldPosition))
            {
                return false;
            }

            if (!RequestAreaTravel(
                    AreaTravelRequest.ToPoint(point.Area, worldPosition),
                    "map_point_travel"))
            {
                return false;
            }

            GameLog.Info(
                "map",
                "map_point_travel_requested",
                GameLog.Field("from_area", currentArea.ToString()),
                GameLog.Field("to_area", point.Area.ToString()),
                GameLog.Field("point_id", point.StableId),
                GameLog.Field("x", worldPosition.x),
                GameLog.Field("z", worldPosition.z));
            return true;
        }

        public Vector3 ResolveMapPointWorldPosition(
            CityMapPointDescriptor point)
        {
            return point.Kind == CityMapPointKind.Player &&
                   point.Area == currentArea &&
                   player.GameObject != null
                ? PlayerWorldPosition
                : point.WorldPosition;
        }

        private void MoveMapPointSelection(int delta)
        {
            IReadOnlyList<CityMapPointDescriptor> points = ActiveMapPoints;
            if (!MapPointInspectionEnabled || points.Count == 0 || delta == 0)
            {
                selectedMapPointIndex = -1;
                return;
            }

            int next = selectedMapPointIndex < 0
                ? delta > 0 ? 0 : points.Count - 1
                : (selectedMapPointIndex + Math.Sign(delta)) % points.Count;
            if (next < 0)
            {
                next += points.Count;
            }

            SelectMapPoint(next);
        }

        private void ResetMapPointInspection()
        {
            MapPointInspectionEnabled = false;
            selectedMapPointIndex = -1;
            mapPointFocusRevision++;
        }

        private void RebuildMapPointCatalogs()
        {
            cityMapPoints.Clear();
            mountainMapPoints.Clear();
            villageMapPoints.Clear();
            selectedMapPointIndex = -1;
            teleportSquarePointOffset = -1;
            mapPointFocusRevision++;

            BuildCityMapPoints();
            BuildMountainMapPoints();
            BuildVillageMapPoints();
        }

        /// <summary>
        /// The village's own catalog. Short by design: the station you arrive
        /// at, the house at the top, and the three things on the spurs. No
        /// route furniture, because there is one lane and it needs no naming.
        /// </summary>
        private void BuildVillageMapPoints()
        {
            if (villageOverlay.IsEmpty)
            {
                return;
            }

            if (currentArea == GameAreaId.AlpineVillage &&
                player.GameObject != null)
            {
                AddMapPoint(
                    villageMapPoints,
                    "alpine-village:player",
                    GameAreaId.AlpineVillage,
                    CityMapPointKind.Player,
                    LocalizationService.Get("map.player"),
                    PlayerWorldPosition,
                    40,
                    new Vector2(17f, 17f));
            }

            AddMapPoint(
                villageMapPoints,
                "alpine-village:station",
                GameAreaId.AlpineVillage,
                CityMapPointKind.Cableway,
                LocalizationService.Get("map.alpine_village.station"),
                villageOverlay.TunnelPosition,
                30,
                new Vector2(22f, 18f));

            if (AlpineVillagePlan != null)
            {
                // The old skiing complex is closed. Its intact lodge approach
                // remains an ordinary, safe destination outside the avalanche.
                AddMapPoint(villageMapPoints, "alpine-village:ski-resort",
                    GameAreaId.AlpineVillage, CityMapPointKind.Village,
                    LocalizationService.Get("map.alpine_village.ski_resort"),
                    AlpineVillagePlan.Expansion.LodgeApproach, 28, new Vector2(24f, 20f));
            }

            for (int index = 0;
                 index < villagePlots.Count;
                 index++)
            {
                AlpineVillagePlotDescriptor plot = villagePlots[index];
                if (!TryDescribeVillagePlot(
                        plot,
                        out CityMapPointKind kind,
                        out string label))
                {
                    continue;
                }

                AddMapPoint(
                    villageMapPoints,
                    "alpine-village:" + plot.StableId,
                    GameAreaId.AlpineVillage,
                    kind,
                    label,
                    plot.DoorDockPosition,
                    kind == CityMapPointKind.MothersHouse ? 34 : 26,
                    new Vector2(
                        Mathf.Max(16f, plot.FootprintSize.x * 2.2f),
                        Mathf.Max(14f, plot.FootprintSize.y * 2.2f)));
            }
        }

        /// <summary>
        /// Which plots the chart names. Ordinary houses are deliberately not
        /// on it: a village where every door is labelled is a menu.
        /// </summary>
        private static bool TryDescribeVillagePlot(
            AlpineVillagePlotDescriptor plot,
            out CityMapPointKind kind,
            out string label)
        {
            switch (plot.Kind)
            {
                case AlpineVillagePlotKind.MothersHouse:
                    kind = CityMapPointKind.MothersHouse;
                    label = LocalizationService.Get(
                        "map.alpine_village.mothers_house");
                    return true;
                case AlpineVillagePlotKind.Chapel:
                    kind = CityMapPointKind.Village;
                    label = LocalizationService.Get(
                        "map.alpine_village.chapel");
                    return true;
                case AlpineVillagePlotKind.Spring:
                    kind = CityMapPointKind.Village;
                    label = LocalizationService.Get(
                        "map.alpine_village.spring");
                    return true;
                default:
                    kind = CityMapPointKind.Village;
                    label = string.Empty;
                    return false;
            }
        }

        internal void ResetTeleportLattice()
        {
            teleportLattice = CityMapTeleportLattice.Empty;
            teleportLatticeBuilt = false;
            teleportSquarePointOffset = -1;
        }

        /// <summary>
        /// The ground of the area the player is standing in.
        ///
        /// A scene root hands its own in, because only it knows what its
        /// world is made of. The City is the exception and needs no wiring:
        /// its ground is the layout the map already holds, so an unwired
        /// controller in the City still teleports exactly as it always did.
        /// </summary>
        internal ICityMapTeleportGround EnsureCurrentAreaGround()
        {
            // The deferred configuration is what names the current area and
            // hands over its ground; without it an exterior would measure
            // itself against the city layout the map holds for its own tab.
            EnsureAreasConfigured();
            if (currentAreaGround != null &&
                currentAreaGround.Area == currentArea)
            {
                return currentAreaGround;
            }

            if (currentArea != GameAreaId.City || Layout == null)
            {
                return null;
            }

            currentAreaGround = new CityMapCityTeleportGround(Layout);
            return currentAreaGround;
        }

        /// <summary>
        /// Charts every square of the current area that a capsule can be put
        /// down in, and appends them to that area's point catalog behind the
        /// named markers.
        /// </summary>
        private void EnsureTeleportLattice()
        {
            // Before the built flag: the configuration resets the lattice,
            // and running it from inside the build would undo the flag.
            EnsureAreasConfigured();
            if (teleportLatticeBuilt)
            {
                return;
            }

            teleportLatticeBuilt = true;
            ICityMapTeleportGround ground = EnsureCurrentAreaGround();
            if (ground == null)
            {
                return;
            }

            Rect chart = currentArea == GameAreaId.MountainRoad
                ? mountainRoadOverlay.DisplayWorldXZBounds
                : DisplayWorldXZBounds;
            float cellSize = currentArea == GameAreaId.City &&
                             Layout != null
                ? Mathf.Max(
                    CityMapTeleportLatticeBuilder.MinimumCellSize,
                    Mathf.Min(
                        Layout.NodeSpacing.x,
                        Layout.NodeSpacing.y))
                : MountainRoadTeleportCellSize;
            Vector2 anchor = currentArea == GameAreaId.City &&
                             Layout != null
                ? new Vector2(Layout.WorldOrigin.x, Layout.WorldOrigin.z)
                : Vector2.zero;

            teleportLattice = CityMapTeleportLatticeBuilder.Create(
                chart,
                anchor,
                cellSize,
                ground);
            RebuildMapPointCatalogs();
            GameLog.Info(
                "map",
                "teleport_lattice_built",
                GameLog.Field("area", currentArea.ToString()),
                GameLog.Field("cell_size", cellSize),
                GameLog.Field("square_count", teleportLattice.Squares.Count));
        }

        /// <summary>
        /// The lattice square under a chart coordinate, as an index into the
        /// active point catalog. This is the map's last-resort pick: the
        /// view only asks after every named marker has missed, so a square
        /// can never swallow a click meant for a bar, a stop or a landmark.
        /// </summary>
        public bool TryGetTeleportSquarePointIndex(
            Vector2 worldXZ,
            out int pointIndex)
        {
            pointIndex = -1;
            CityMapTeleportLattice lattice = ActiveTeleportLattice;
            if (teleportSquarePointOffset < 0 ||
                lattice.IsEmpty ||
                !lattice.TryGetSquareIndexAt(worldXZ, out int squareIndex))
            {
                return false;
            }

            pointIndex = teleportSquarePointOffset + squareIndex;
            return pointIndex < ActiveMapPoints.Count;
        }

        private void AppendTeleportSquares(
            List<CityMapPointDescriptor> destination,
            GameAreaId area,
            string stableIdPrefix)
        {
            if (teleportLattice.IsEmpty ||
                teleportLattice.Area != area ||
                area != currentArea)
            {
                return;
            }

            teleportSquarePointOffset = destination.Count;
            string labelFormat = LocalizationService.Get("map.point.square");
            IReadOnlyList<CityMapTeleportSquare> squares =
                teleportLattice.Squares;
            for (int index = 0; index < squares.Count; index++)
            {
                CityMapTeleportSquare square = squares[index];
                AddMapPoint(
                    destination,
                    $"{stableIdPrefix}:square:{square.Cell.x}:{square.Cell.y}",
                    area,
                    CityMapPointKind.GroundSquare,
                    string.Format(
                        labelFormat,
                        square.Cell.x,
                        square.Cell.y),
                    square.StandingPosition,
                    GroundSquarePriority,
                    Vector2.zero,
                    square.WorldBounds,
                    true);
            }
        }

        /// <summary>
        /// Under everything, including the precinct names: the ground is
        /// what the map reports when nothing else is there.
        /// </summary>
        private const int GroundSquarePriority = -20;

        private void BuildCityMapPoints()
        {
            if (Layout == null)
            {
                return;
            }

            var claimedLots = new HashSet<int>();
            if (currentArea == GameAreaId.City && player.GameObject != null)
            {
                AddMapPoint(
                    cityMapPoints,
                    "city:player",
                    GameAreaId.City,
                    CityMapPointKind.Player,
                    LocalizationService.Get("map.player"),
                    PlayerWorldPosition,
                    40,
                    new Vector2(17f, 17f));
            }

            for (int index = 0; index < bars.Count; index++)
            {
                BuildingLot bar = bars[index];
                int lotIndex = FindMapObjectIndex(bar);
                if (lotIndex >= 0 && !claimedLots.Add(lotIndex))
                {
                    continue;
                }

                AddMapPoint(
                    cityMapPoints,
                    "city:bar:" + bar.BarId,
                    GameAreaId.City,
                    CityMapPointKind.Bar,
                    GetBarLabel(index),
                    bar.ReturnPosition,
                    20,
                    new Vector2(17f, 17f));
            }

            AddSpecialLotPoint(
                PlayerHome,
                "city:home",
                CityMapPointKind.Home,
                LocalizationService.Get("map.home"),
                30,
                new Vector2(17f, 17f),
                claimedLots);
            AddSpecialLotPoint(
                Supermarket,
                "city:supermarket",
                CityMapPointKind.Supermarket,
                GetSupermarketLabel(),
                30,
                new Vector2(19f, 19f),
                claimedLots);

            for (int index = 0; index < pointsOfInterest.Count; index++)
            {
                CityMapPointOfInterest point = pointsOfInterest[index];
                int lotIndex = point.HasLotCell
                    ? FindMapObjectIndex(point.LotCell)
                    : -1;
                if (lotIndex >= 0 && !claimedLots.Add(lotIndex))
                {
                    continue;
                }

                AddMapPoint(
                    cityMapPoints,
                    "city:poi:" + point.StableId,
                    GameAreaId.City,
                    CityMapPointKind.PointOfInterest,
                    GetPointOfInterestLabel(index),
                    point.WorldPosition,
                    10,
                    new Vector2(17f, 17f));
            }

            for (int index = 0; index < BusOverlay.Stops.Count; index++)
            {
                CityMapBusStopMarker stop = BusOverlay.Stops[index];
                AddMapPoint(
                    cityMapPoints,
                    "city:bus-stop:" + stop.StableId,
                    GameAreaId.City,
                    CityMapPointKind.BusStop,
                    GetBusStopLabel(index),
                    stop.StandingPosition,
                    15,
                    stop.MarkerSize);
            }

            if (MountainBoundaryPlan != null &&
                MountainBoundaryPlan.IsEnabled &&
                MountainBoundaryPlan.HasTunnel)
            {
                AddMapPoint(
                    cityMapPoints,
                    "city:mountain-tunnel",
                    GameAreaId.City,
                    CityMapPointKind.Tunnel,
                    LocalizationService.Get("map.mountain.tunnel"),
                    MountainBoundaryPlan.Tunnel.PortalGroundCenter,
                    30,
                    new Vector2(23f, 21f));
            }

            if (TryGetSeacoastPartBounds(
                    CitySeacoastPartKind.Hut,
                    out Bounds hutBounds))
            {
                AddMapPoint(
                    cityMapPoints,
                    "city:boat-station",
                    GameAreaId.City,
                    CityMapPointKind.BoatStation,
                    LocalizationService.Get("map.seacoast.boat_station"),
                    hutBounds.center,
                    30,
                    new Vector2(21f, 21f));
            }

            for (int index = 0; index < mapAreaTargets.Count; index++)
            {
                CityMapAreaTarget target = mapAreaTargets[index];
                Rect areaBounds = CreateAreaWorldXZBounds(target.Region);
                AddMapPoint(
                    cityMapPoints,
                    "city:open-area:" + target.Region.AreaId,
                    GameAreaId.City,
                    CityMapPointKind.OpenArea,
                    GetMapObjectLabel(target.SelectionIndex),
                    target.ArrivalPosition,
                    -10,
                    Vector2.zero,
                    areaBounds,
                    true);
            }

            // Keep every legacy debug destination available, but put
            // anonymous lots after the useful named markers in key cycling.
            for (int index = 0; index < MapObjects.Count; index++)
            {
                if (claimedLots.Contains(index))
                {
                    continue;
                }

                BuildingLot lot = MapObjects[index];
                Rect bounds = CreateLotWorldXZBounds(lot);
                AddMapPoint(
                    cityMapPoints,
                    $"city:lot:{lot.Cell.x}:{lot.Cell.y}",
                    GameAreaId.City,
                    CityMapPointKind.MapObject,
                    GetMapObjectLabel(index),
                    lot.Center,
                    0,
                    Vector2.zero,
                    bounds,
                    true);
            }

            AppendTeleportSquares(cityMapPoints, GameAreaId.City, "city");
        }

        private void BuildMountainMapPoints()
        {
            if (mountainRoadOverlay.IsEmpty)
            {
                return;
            }

            if (currentArea == GameAreaId.MountainRoad &&
                player.GameObject != null)
            {
                AddMapPoint(
                    mountainMapPoints,
                    "mountain-road:player",
                    GameAreaId.MountainRoad,
                    CityMapPointKind.Player,
                    LocalizationService.Get("map.player"),
                    PlayerWorldPosition,
                    40,
                    new Vector2(17f, 17f));
            }

            AddMapPoint(
                mountainMapPoints,
                "mountain-road:tunnel-exit",
                GameAreaId.MountainRoad,
                CityMapPointKind.Tunnel,
                LocalizationService.Get("map.mountain_road.tunnel_exit"),
                mountainRoadOverlay.TunnelPosition,
                30,
                new Vector2(20f, 18f));

            for (int index = 0;
                 index < mountainRoadOverlay.HairpinPositions.Count;
                 index++)
            {
                AddMapPoint(
                    mountainMapPoints,
                    $"mountain-road:hairpin:{index + 1:00}",
                    GameAreaId.MountainRoad,
                    CityMapPointKind.Hairpin,
                    string.Format(
                        LocalizationService.Get(
                            "map.mountain_road.hairpin"),
                        index + 1),
                    mountainRoadOverlay.HairpinPositions[index],
                    30,
                    new Vector2(15f, 15f));
            }

            if (mountainRoadOverlay.HasBridge)
            {
                AddMapPoint(
                    mountainMapPoints,
                    "mountain-road:bridge",
                    GameAreaId.MountainRoad,
                    CityMapPointKind.Bridge,
                    LocalizationService.Get("map.mountain_road.bridge"),
                    mountainRoadOverlay.BridgePosition,
                    30,
                    new Vector2(30f, 22f));
            }

            AddMapPoint(
                mountainMapPoints,
                "mountain-road:plateau",
                GameAreaId.MountainRoad,
                CityMapPointKind.Plateau,
                LocalizationService.Get("map.mountain_road.plateau"),
                mountainRoadOverlay.EndpointPosition,
                30,
                Vector2.zero,
                mountainRoadOverlay.PlateauBounds,
                true);

            for (int index = 0;
                 index < mountainRoadOverlay.TerminalLandmarks.Count;
                 index++)
            {
                MountainRoadTerminalLandmark landmark =
                    mountainRoadOverlay.TerminalLandmarks[index];
                CityMapPointKind kind = landmark.Kind ==
                                        MountainRoadTerminalLandmarkKind.Cafe
                    ? CityMapPointKind.Cafe
                    : CityMapPointKind.Cableway;
                AddMapPoint(
                    mountainMapPoints,
                    "mountain-road:terminal:" + index,
                    GameAreaId.MountainRoad,
                    kind,
                    LocalizationService.Get(landmark.LocalizationKey),
                    landmark.Position,
                    30,
                    new Vector2(24f, 24f));
            }

            AppendTeleportSquares(
                mountainMapPoints,
                GameAreaId.MountainRoad,
                "mountain-road");
        }

        private void AddSpecialLotPoint(
            BuildingLot lot,
            string stableId,
            CityMapPointKind kind,
            string label,
            int priority,
            Vector2 screenHitSize,
            ISet<int> claimedLots)
        {
            if (lot == null)
            {
                return;
            }

            int lotIndex = FindMapObjectIndex(lot);
            if (lotIndex >= 0 && !claimedLots.Add(lotIndex))
            {
                return;
            }

            AddMapPoint(
                cityMapPoints,
                stableId,
                GameAreaId.City,
                kind,
                label,
                lot.Center,
                priority,
                screenHitSize);
        }

        private static void AddMapPoint(
            ICollection<CityMapPointDescriptor> destination,
            string stableId,
            GameAreaId area,
            CityMapPointKind kind,
            string label,
            Vector3 position,
            int priority,
            Vector2 screenHitSize,
            Rect worldXZHitBounds = default,
            bool usesWorldHitBounds = false)
        {
            destination.Add(
                new CityMapPointDescriptor(
                    stableId,
                    area,
                    kind,
                    label,
                    position,
                    priority,
                    screenHitSize,
                    worldXZHitBounds,
                    usesWorldHitBounds));
        }

        private int FindMapObjectIndex(Vector2Int cell)
        {
            for (int index = 0; index < MapObjects.Count; index++)
            {
                if (MapObjects[index].Cell == cell)
                {
                    return index;
                }
            }

            return -1;
        }

        private bool TryGetSeacoastPartBounds(
            CitySeacoastPartKind kind,
            out Bounds bounds)
        {
            if (SeacoastPlan == null)
            {
                bounds = default;
                return false;
            }

            Vector3 minimum = new Vector3(
                float.PositiveInfinity,
                float.PositiveInfinity,
                float.PositiveInfinity);
            Vector3 maximum = new Vector3(
                float.NegativeInfinity,
                float.NegativeInfinity,
                float.NegativeInfinity);
            for (int index = 0; index < SeacoastPlan.Parts.Count; index++)
            {
                CitySeacoastPartDescriptor part = SeacoastPlan.Parts[index];
                if (part.Kind != kind)
                {
                    continue;
                }

                Vector3 extents = part.Rotation * part.Size;
                extents = new Vector3(
                    Mathf.Abs(extents.x),
                    Mathf.Abs(extents.y),
                    Mathf.Abs(extents.z)) * 0.5f;
                minimum = Vector3.Min(minimum, part.Center - extents);
                maximum = Vector3.Max(maximum, part.Center + extents);
            }

            if (float.IsPositiveInfinity(minimum.x))
            {
                bounds = default;
                return false;
            }

            bounds = new Bounds(
                (minimum + maximum) * 0.5f,
                maximum - minimum);
            return true;
        }

        private static Rect CreateLotWorldXZBounds(BuildingLot lot)
        {
            if (lot.HasFacadeRotation)
            {
                Bounds bounds = lot.WorldBounds;
                return Rect.MinMaxRect(bounds.min.x, bounds.min.z, bounds.max.x, bounds.max.z);
            }
            return new Rect(
                lot.Center.x - lot.Size.x * 0.5f,
                lot.Center.z - lot.Size.y * 0.5f,
                lot.Size.x,
                lot.Size.y);
        }

        private static Rect CreateAreaWorldXZBounds(
            CityMapAreaRegion region)
        {
            float minimumX = float.PositiveInfinity;
            float minimumZ = float.PositiveInfinity;
            float maximumX = float.NegativeInfinity;
            float maximumZ = float.NegativeInfinity;
            IncludeWorldXZBounds(
                region.LandBounds,
                ref minimumX,
                ref minimumZ,
                ref maximumX,
                ref maximumZ);
            IncludeWorldXZBounds(
                region.WaterBounds,
                ref minimumX,
                ref minimumZ,
                ref maximumX,
                ref maximumZ);
            return float.IsPositiveInfinity(minimumX)
                ? new Rect(
                    region.Gates.Count > 0
                        ? region.Gates[0].center
                        : Vector2.zero,
                    Vector2.one)
                : Rect.MinMaxRect(
                    minimumX,
                    minimumZ,
                    maximumX,
                    maximumZ);
        }

        private static void IncludeWorldXZBounds(
            IReadOnlyList<Rect> source,
            ref float minimumX,
            ref float minimumZ,
            ref float maximumX,
            ref float maximumZ)
        {
            for (int index = 0; index < source.Count; index++)
            {
                Rect bounds = source[index];
                minimumX = Mathf.Min(minimumX, bounds.xMin);
                minimumZ = Mathf.Min(minimumZ, bounds.yMin);
                maximumX = Mathf.Max(maximumX, bounds.xMax);
                maximumZ = Mathf.Max(maximumZ, bounds.yMax);
            }
        }

        public void QueueSelectArea(GameAreaId area)
        {
            pendingAreaMapCommands.Enqueue(
                new AreaMapCommand(
                    AreaMapCommandType.SelectArea,
                    area));
        }

        public void QueueRequestAreaTravel(GameAreaId area)
        {
            pendingAreaMapCommands.Enqueue(
                new AreaMapCommand(
                    AreaMapCommandType.RequestTravel,
                    area));
        }

        private void ProcessAreaMapCommands()
        {
            while (pendingAreaMapCommands.Count > 0)
            {
                AreaMapCommand command = pendingAreaMapCommands.Dequeue();
                if (!IsOpen)
                {
                    continue;
                }

                if (command.Type == AreaMapCommandType.SelectArea)
                {
                    SelectArea(command.Area);
                }
                else
                {
                    RequestAreaTravel(command.Area);
                }
            }
        }

        private void ClearAreaMapCommands()
        {
            pendingAreaMapCommands.Clear();
        }

        private void MoveAreaSelection(int delta)
        {
            EnsureAreasConfigured();
            if (!areaTabsConfigured || delta == 0)
            {
                return;
            }

            int index = 0;
            for (int areaIndex = 0;
                 areaIndex < MapAreas.Count;
                 areaIndex++)
            {
                if (MapAreas[areaIndex] == selectedArea)
                {
                    index = areaIndex;
                    break;
                }
            }

            int next = (index + Math.Sign(delta)) % MapAreas.Count;
            if (next < 0)
            {
                next += MapAreas.Count;
            }

            SelectArea(MapAreas[next]);
        }

        private static int ReadAreaSelectionDelta()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard != null &&
                keyboard.tabKey.wasPressedThisFrame)
            {
                return keyboard.leftShiftKey.isPressed ||
                       keyboard.rightShiftKey.isPressed
                    ? -1
                    : 1;
            }

            Gamepad gamepad = Gamepad.current;
            if (gamepad != null)
            {
                if (gamepad.leftTrigger.wasPressedThisFrame)
                {
                    return -1;
                }

                if (gamepad.rightTrigger.wasPressedThisFrame)
                {
                    return 1;
                }
            }

            return 0;
        }

        private static bool WasMapPointInspectionTogglePressed()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard != null && keyboard.cKey.wasPressedThisFrame)
            {
                return true;
            }

            Gamepad gamepad = Gamepad.current;
            return gamepad != null &&
                   gamepad.buttonNorth.wasPressedThisFrame;
        }

        private static bool IsKnownArea(GameAreaId area)
        {
            return area == GameAreaId.City ||
                   area == GameAreaId.MountainRoad ||
                   area == GameAreaId.AlpineVillage;
        }
    }
}
