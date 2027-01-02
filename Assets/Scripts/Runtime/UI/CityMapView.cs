using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.InputSystem;

namespace BarPromenade
{
    [DisallowMultipleComponent]
    public sealed partial class CityMapView : MonoBehaviour
    {
        // A precinct name is the background layer of the map: it answers
        // "what is this ground" only where no named marker answers first,
        // so it is resolved after every foreground target has missed.
        internal const int AreaHoverPriority = -10;
        private const int ForegroundHoverPriorityFloor = 0;
        private const int PointOfInterestHoverPriority = 10;
        internal const int BusStopHoverPriority = 15;
        private const int BarHoverPriority = 20;
        private const int LandmarkHoverPriority = 30;
        // Highest of the foreground ranks, so when the hero shares a
        // spot with a landmark - their own front door, say - the tie
        // goes to the hero.
        private const int PlayerHoverPriority = 40;
        private const float MinimumMapCellPixels = 22f;
        // A backstop, not a budget: the lattice step comes from the same
        // world size the viewport keeps readable, so a tab can only ask for
        // more lines than this if that contract has been broken.
        private const int MaximumLatticeLinesPerAxis = 512;
        private const float KeyboardPanSpeed = 116f;
        private const float MouseWheelStep = 18f;
        private CityMountainBoundaryPlan talusMapSource;
        private CityLayout boundaryMapSource;
        private readonly List<(Rect Bounds, Color Fill)> boundaryMapStrips = new();
        private IReadOnlyList<Vector2> cemeteryDrainageLine;
        private readonly List<(Vector3 A, Vector3 B, Vector3 Toe)> talusMapStrokes = new();
        private const float MountainTunnelMarkerWidth = 19f;
        private const float MountainTunnelMarkerHeight = 17f;
        private const float MountainTunnelMarkerEdgePadding = 3f;

        private readonly struct MapProjection
        {
            public MapProjection(
                Rect screenRect,
                float minimumX,
                float maximumX,
                float minimumZ,
                float maximumZ)
            {
                ScreenRect = screenRect;
                MinimumX = minimumX;
                MaximumX = maximumX;
                MinimumZ = minimumZ;
                MaximumZ = maximumZ;
            }

            public Rect ScreenRect { get; }
            public float MinimumX { get; }
            public float MaximumX { get; }
            public float MinimumZ { get; }
            public float MaximumZ { get; }

            public Vector2 WorldToScreen(Vector3 worldPosition)
            {
                float normalizedX = Mathf.InverseLerp(
                    MinimumX,
                    MaximumX,
                    worldPosition.x);
                float normalizedZ = Mathf.InverseLerp(
                    MinimumZ,
                    MaximumZ,
                    worldPosition.z);
                return new Vector2(
                    Mathf.Lerp(
                        ScreenRect.xMin,
                        ScreenRect.xMax,
                        normalizedX),
                    Mathf.Lerp(
                        ScreenRect.yMax,
                        ScreenRect.yMin,
                        normalizedZ));
            }

            /// <summary>
            /// The chart coordinate a screen point sits over. Clamped to the
            /// chart on purpose: the drawn map is the whole world the tab
            /// has, so a pointer beyond its edge names the edge rather than
            /// inventing ground outside it.
            /// </summary>
            public Vector2 ScreenToWorld(Vector2 screenPosition)
            {
                float normalizedX = Mathf.InverseLerp(
                    ScreenRect.xMin,
                    ScreenRect.xMax,
                    screenPosition.x);
                float normalizedZ = Mathf.InverseLerp(
                    ScreenRect.yMax,
                    ScreenRect.yMin,
                    screenPosition.y);
                return new Vector2(
                    Mathf.Lerp(MinimumX, MaximumX, normalizedX),
                    Mathf.Lerp(MinimumZ, MaximumZ, normalizedZ));
            }
        }

        internal readonly struct MapHoverTarget
        {
            internal MapHoverTarget(
                Rect hitbox,
                Vector2 anchor,
                string label,
                int priority,
                int mapPointIndex = -1)
            {
                Hitbox = hitbox;
                Anchor = anchor;
                Label = label ?? string.Empty;
                Priority = priority;
                MapPointIndex = mapPointIndex;
            }

            public Rect Hitbox { get; }
            public Vector2 Anchor { get; }
            public string Label { get; }
            public int Priority { get; }
            public int MapPointIndex { get; }
        }

        private static readonly Color Backdrop =
            RetroUiTheme.WithAlpha(RetroUiTheme.Backdrop, 0.96f);
        private static readonly Color MapGround =
            RetroUiTheme.MapGround;
        private static readonly Color MapVoid =
            RetroUiTheme.Ink;
        private static readonly Color Building =
            RetroUiTheme.MapBuilding;
        private static readonly Color OldTownBuilding =
            Color.Lerp(
                RetroUiTheme.MapBuilding,
                RetroUiTheme.Muted,
                0.18f);
        private static readonly Color ResidentialBuilding =
            Color.Lerp(
                RetroUiTheme.MapBuilding,
                RetroUiTheme.BorderMuted,
                0.14f);
        private static readonly Color IndustrialBuilding =
            Color.Lerp(
                RetroUiTheme.MapBuilding,
                RetroUiTheme.Text,
                0.06f);
        private static readonly Color NightlifeBuilding =
            Color.Lerp(
                RetroUiTheme.MapBuilding,
                RetroUiTheme.Ink,
                0.18f);
        private static readonly Color ParkLand =
            Color.Lerp(
                RetroUiTheme.MapGround,
                RetroUiTheme.PanelRaised,
                0.24f);
        private static readonly Color WaterfrontLand =
            Color.Lerp(
                RetroUiTheme.MapGround,
                RetroUiTheme.BorderMuted,
                0.34f);
        private static readonly Color CemeteryLand =
            Color.Lerp(
                RetroUiTheme.MapGround,
                RetroUiTheme.Muted,
                0.12f);
        private static readonly Color YardLand =
            Color.Lerp(
                RetroUiTheme.MapGround,
                RetroUiTheme.PanelRaised,
                0.40f);
        private static readonly Color ChurchLand =
            Color.Lerp(
                RetroUiTheme.MapGround,
                RetroUiTheme.Muted,
                0.28f);
        private static readonly Color WaterLand =
            Color.Lerp(
                RetroUiTheme.Ink,
                RetroUiTheme.MapBuilding,
                0.42f);
        private static readonly Color PierTimber =
            Color.Lerp(
                RetroUiTheme.MapRoad,
                RetroUiTheme.BorderMuted,
                0.22f);
        private static readonly Color BoatHut =
            Color.Lerp(
                RetroUiTheme.MapRoad,
                RetroUiTheme.Muted,
                0.32f);
        // Seacoast landmarks separate by value and silhouette rather than
        // by unrelated local hues.
        private static readonly Color MolConcrete =
            RetroUiTheme.Muted;
        private static readonly Color LighthouseLight =
            RetroUiTheme.Text;
        private static readonly Color BargeRust =
            RetroUiTheme.PanelRaised;
        private static readonly Color CemeteryMarker =
            RetroUiTheme.Muted;
        private static readonly Color BeachSand =
            Color.Lerp(
                RetroUiTheme.MapGround,
                RetroUiTheme.Text,
                0.32f);
        private static readonly Color YardTexture =
            Color.Lerp(
                RetroUiTheme.MapGround,
                RetroUiTheme.Muted,
                0.24f);
        private static readonly Color ChurchMarker =
            RetroUiTheme.AccentPale;
        private static readonly Color AreaGate =
            RetroUiTheme.Text;
        private static readonly Color RiverWater =
            WaterLand;
        private static readonly Color RiverPromenade =
            RetroUiTheme.MapRoad;
        private static readonly Color MountainToe =
            RetroUiTheme.BorderMuted;
        private static readonly Color MountainOuter =
            RetroUiTheme.PanelRaised;
        private static readonly Color MountainHatch =
            RetroUiTheme.Muted;
        private static readonly Color MountainTunnelThroat =
            RetroUiTheme.Ink;
        private static readonly Color MountainRiverCaveMouth =
            RetroUiTheme.Shadow;
        private static readonly Color MountainTunnelFrame =
            RetroUiTheme.AccentPale;
        private static readonly Color WorksBridge =
            RetroUiTheme.Muted;
        private static readonly Color TimberBridge =
            RetroUiTheme.BorderMuted;
        private static readonly Color MouthBridge =
            Color.Lerp(
                RetroUiTheme.Muted,
                RetroUiTheme.BorderMuted,
                0.50f);
        private static readonly Color PublicPlaceLand =
            RetroUiTheme.PanelRaised;
        private static readonly Color BarBuilding =
            RetroUiTheme.MapBar;
        private static readonly Color HomeBuilding =
            RetroUiTheme.Accent;
        private static readonly Color Road =
            RetroUiTheme.MapRoad;
        private static readonly Color ParkPath =
            RetroUiTheme.Muted;
        private static readonly Color WestBusLine = new Color32(240, 203, 81, 255);
        private static readonly Color EastBusLine = new Color32(234, 112, 94, 255);
        private static readonly Color HillBusLine = new Color32(121, 201, 132, 255);
        private static readonly Color BarMarker =
            RetroUiTheme.MapBar;
        private static readonly Color Player =
            RetroUiTheme.AccentPale;
        private static readonly Color PlayerHome =
            RetroUiTheme.AccentPale;
        private static readonly Color Supermarket =
            RetroUiTheme.AccentPale;
        private static readonly Color TooltipBackdrop =
            RetroUiTheme.WithAlpha(RetroUiTheme.Ink, 0.98f);

        // The even lattice the point inspector rules over the whole chart,
        // and the scrim that puts out the squares nothing can stand in.
        //
        // Marking the DEAD squares rather than the live ones is deliberate:
        // every square of the city is a destination, so tinting the live
        // ones there would be a wash over the whole chart that says nothing.
        // The mountain road keeps about two squares in five, and there the
        // scrim is the whole answer.
        private static readonly Color TeleportLatticeLine =
            RetroUiTheme.WithAlpha(RetroUiTheme.Muted, 0.19f);
        private static readonly Color TeleportDeadSquareScrim =
            RetroUiTheme.WithAlpha(RetroUiTheme.Ink, 0.36f);

        internal static Color BusRouteColor(int number) => number == 3 ? HillBusLine :
            number == 2 ? EastBusLine : WestBusLine;

        // Every marker plus one background target per visible area cell.
        // Reused across IMGUI events: identical number strings and a
        // tooltip GUIContent were otherwise re-allocated every pass for
        // as long as the map stays open.
        private readonly GUIContent tooltipContent = new GUIContent();
        private string[] numberLabelCache;

        private readonly List<MapHoverTarget> hoverTargets =
            new List<MapHoverTarget>(320);
        private readonly CityMapViewport mapViewport =
            new CityMapViewport();

        private CityMapController controller;
        public Texture2D IllustratedMapTexture { get; private set; }
        public Rect IllustratedMapBounds { get; private set; }
        public bool IsUsingIllustratedMap => IllustratedMapTexture != null && controller != null &&
            controller.SelectedArea == GameAreaId.City;
        public Texture2D IllustratedVillageMapTexture { get; private set; }
        public Rect IllustratedVillageMapBounds { get; private set; }
        public Rect IllustratedVillageMapUvRect { get; private set; }
        public bool IsUsingIllustratedVillageMap => IllustratedVillageMapTexture != null && controller != null &&
            controller.SelectedArea == GameAreaId.AlpineVillage;
        private AlpineVillagePlan boundVillageMapPlan;
        private bool wasOpen;
        private int lastMapPointFocusRevision = -1;
        private bool isPointerPanning;
        private int pointerPanButton = -1;
        private Vector2 previousPanPointer;
        private Vector2 hoverCoordinateOffset;
        private Rect hoverClipRect;
        // What the bus legend covers: the map under it is hidden, so
        // a pointer resting on the legend names nothing.
        private Rect hoverBlockRect;
        private bool isMapLineContextActive;
        private Rect mapLineClipRect;
        private Vector2 mapLineGroupOffset;
        // Kept from the map pass so the tooltip, drawn after the group has
        // closed, can still say which square the pointer rests on.
        private MapProjection lastInspectionProjection;
        private bool hasInspectionProjection;
        private GUIStyle titleStyle;
        private GUIStyle subtitleStyle;
        private GUIStyle centeredStyle;
        private GUIStyle markerButtonStyle;
        private GUIStyle ordinalBadgeStyle;
        private GUIStyle busCodeStyle;
        private GUIStyle hintStyle;
        private GUIStyle smallButtonStyle;
        private GUIStyle pointOfInterestTitleStyle;
        private GUIStyle pointOfInterestItemStyle;
        private GUIStyle tooltipStyle;

        public void Initialize(CityMapController mapController)
        {
            CityMapArtResources.ResetBinding(mapController);
            InitializePrepared(mapController);
        }

        internal void InitializePrepared(CityMapController mapController)
        {
            controller = mapController;
            CityMapArtResources.TryGet(controller, out Texture2D image, out Rect bounds);
            IllustratedMapTexture = image; IllustratedMapBounds = bounds;
            boundVillageMapPlan = null;
            IllustratedVillageMapTexture = null;
            BindVillageArtwork();
            ResetIllustratedMapLabels();
        }

        private void BindVillageArtwork()
        {
            AlpineVillagePlan plan = controller?.AlpineVillagePlan;
            if (ReferenceEquals(boundVillageMapPlan, plan)) return;
            boundVillageMapPlan = plan;
            AlpineVillageMapArtResources.TryGet(plan, out Texture2D image, out Rect bounds, out Rect uvRect);
            IllustratedVillageMapTexture = image;
            IllustratedVillageMapBounds = bounds;
            IllustratedVillageMapUvRect = uvRect;
        }

        private void Update()
        {
            if (controller == null || !controller.IsOpen)
            {
                return;
            }

            Vector2 panInput = ReadPanInput();
            if (panInput.sqrMagnitude <= 0.0001f)
            {
                return;
            }

            mapViewport.ScrollBy(
                panInput.normalized *
                KeyboardPanSpeed *
                Time.unscaledDeltaTime);
        }

        private void OnGUI()
        {
            if (GameSessionState.BlackoutPending) return;
            using var input = RetroUiInput.Begin();
            if (controller == null || !controller.IsInitialized)
            {
                return;
            }

            EnsureStyles();
            GUI.depth = -90;
            if (!controller.IsOpen)
            {
                wasOpen = false;
                isPointerPanning = false;
                pointerPanButton = -1;
                return;
            }

            RetroUiCanvas canvas = RetroUiTheme.CalculateCanvas(
                Screen.width,
                Screen.height);
            Vector2 logicalPointer =
                RetroUiTheme.LogicalMousePosition(canvas);

            RetroUiTheme.FillRect(
                new Rect(0f, 0f, Screen.width, Screen.height),
                Backdrop);
            Matrix4x4 previousMatrix =
                RetroUiTheme.BeginCanvas(canvas);
            try
            {
                Rect panel = canvas.ViewportRect;
                FullscreenPanelRect = panel;
                RetroUiTheme.DrawPanel(
                    panel,
                    RetroUiTheme.Panel,
                    RetroUiTheme.BorderMuted,
                    false,
                    0f,
                    1f);

                GUI.Label(
                    new Rect(
                        panel.x + 12f,
                        panel.y + 7f,
                        panel.width - 24f,
                        22f),
                    LocalizationService.Get("map.title"),
                    titleStyle);

                if (controller.AreaTabsConfigured)
                {
                    DrawAreaTabs(panel);
                }

                const float outerMargin = 11f;
                float headerHeight = controller.AreaTabsConfigured
                    ? 55f
                    : 33f;
                float sidePanelWidth = Mathf.Clamp(
                    panel.width * 0.28f,
                    130f,
                    170f);
                Rect content = new Rect(
                    panel.x + outerMargin,
                    panel.y + headerHeight,
                    panel.width - outerMargin * 2f,
                    panel.height - headerHeight - outerMargin);
                Rect mapArea = new Rect(
                    content.x,
                    content.y,
                    content.width - sidePanelWidth - 9f,
                    content.height);
                Rect sidePanel = new Rect(
                    mapArea.xMax + 9f,
                    content.y,
                    sidePanelWidth,
                    content.height);

                BindVillageArtwork();
                Rect viewportWorldBounds = IsUsingIllustratedVillageMap
                    ? AlpineVillageMapArtResources.GetSheetWorldBounds(IllustratedVillageMapBounds, IllustratedVillageMapUvRect)
                    : controller.ActiveDisplayWorldXZBounds;
                // Preserve the printed sheet's pixel aspect, while the map
                // panel below retains its independent geographic projection.
                Rect viewportSizingBounds = IsUsingIllustratedVillageMap
                    ? new Rect(0f, 0f, IllustratedVillageMapTexture.width, IllustratedVillageMapTexture.height)
                    : viewportWorldBounds;
                mapViewport.Configure(
                    viewportSizingBounds,
                    controller.ActiveMapReferenceWorldSize,
                    mapArea.size,
                    IsUsingIllustratedVillageMap ? .01f : MinimumMapCellPixels);
                if (!wasOpen ||
                    lastPresentedArea != controller.SelectedArea)
                {
                    ClearSelectedPlace();
                    mapViewport.CenterOnWorld(
                        controller.ShouldDrawPlayerOnSelectedArea
                            ? controller.PlayerWorldPosition
                            : controller.GetSelectedAreaTravelTargetPosition(),
                        viewportWorldBounds);
                    wasOpen = true;
                    lastPresentedArea = controller.SelectedArea;
                }

                if (controller.MapPointInspectionEnabled &&
                    lastMapPointFocusRevision !=
                    controller.MapPointFocusRevision &&
                    controller.TryGetSelectedMapPoint(
                        out _,
                        out Vector3 selectedPointPosition))
                {
                    mapViewport.CenterOnWorld(
                        selectedPointPosition,
                        viewportWorldBounds);
                }

                lastMapPointFocusRevision =
                    controller.MapPointFocusRevision;
                EnsurePlaceCatalog();
                if (focusSelectedPlace && selectedPlaceSlot >= 0)
                {
                    mapViewport.CenterOnWorld(controller.ResolveMapPointWorldPosition(
                        illustratedLabelCatalog[illustratedMapLabels[selectedPlaceSlot].PointIndex]), viewportWorldBounds);
                    focusSelectedPlace = false;
                }

                HandlePointerScrolling(mapArea, logicalPointer);
                hoverTargets.Clear();
                hasInspectionProjection = false;
                hoverBlockRect = Rect.zero;
                hoverCoordinateOffset = mapArea.position;
                hoverClipRect = mapArea;
                DrawSolidRect(mapArea, MapVoid);
                GUI.BeginGroup(mapArea);
                try
                {
                    isMapLineContextActive = true;
                    mapLineClipRect = new Rect(
                        Vector2.zero,
                        mapArea.size);
                    mapLineGroupOffset = mapArea.position;
                    MapProjection projection = CreateProjection(
                        mapViewport.ContentRect);
                    DrawMap(projection);
                }
                finally
                {
                    isMapLineContextActive = false;
                    GUI.EndGroup();
                    hoverCoordinateOffset = Vector2.zero;
                }

                RetroUiTheme.StrokeRect(
                    mapArea,
                    1f,
                    RetroUiTheme.BorderMuted);
                DrawScrollIndicators(mapArea);
                DrawSidePanel(sidePanel);
                DrawHoverTooltip(
                    mapArea,
                    logicalPointer);
            }
            finally
            {
                RetroUiTheme.EndCanvas(previousMatrix);
            }
        }

        private void DrawMap(MapProjection projection)
        {
            PrepareIllustratedMapLabels(projection);
            if (controller.SelectedArea == GameAreaId.MountainRoad)
            {
                DrawMountainRoadMap(projection);
                DrawMapPointInspectionPass(projection);
                DrawIllustratedMapLabels();
                DrawPlayer(projection);
                return;
            }

            if (controller.SelectedArea == GameAreaId.AlpineVillage)
            {
                DrawAlpineVillageMap(projection);
                DrawMapPointInspectionPass(projection);
                DrawIllustratedMapLabels();
                DrawPlayer(projection);
                return;
            }

            RetroUiTheme.DrawPanel(
                projection.ScreenRect,
                MapVoid,
                RetroUiTheme.BorderMuted,
                false,
                0f,
                1f);
            bool illustrated = IsUsingIllustratedMap;
            if (illustrated)
            {
                RetroUiTexture.DrawTexture(ProjectWorldRect(projection, IllustratedMapBounds), IllustratedMapTexture,
                    ScaleMode.StretchToFill, false);
                DrawAreaGrounds(projection, false);
                DrawBuildings(projection, false);
                DrawSeacoastLandmarks(projection, false);
            }
            else
            {
                DrawSurfaces(projection);
                DrawAreaGrounds(projection);
                DrawRiver(projection);
                foreach (CityHillsideStreetRoute road in CityHillsideStreetPlan.ForLayout(controller.Layout).Routes)
                    DrawSolidRect(ProjectWorldRect(projection, CityHillsideNeighborhoodPlan.TerrainBounds(road)), MapGround);
                Rect sharedLand = CityHillsideQuarterPlan.ForLayout(controller.Layout).TerrainBounds;
                if (sharedLand.width > 0f) DrawSolidRect(ProjectWorldRect(projection, sharedLand), MapGround);
                DrawMountainBoundary(projection);
                DrawBuildings(projection);
                DrawRoads(projection);
                foreach (var entrance in CityBuildingEntrancePlan.ForLayout(controller.Layout).Workplaces)
                {
                    var points = entrance.Points;
                    for (int i = 1; i < points.Count; i++)
                        DrawLine(projection.WorldToScreen(points[i - 1]), projection.WorldToScreen(points[i]),
                            1f, GetPathColor(CityPathKind.ParkPath));
                }
                DrawHillsideStreets(projection);
                DrawTerraceCourts(projection);
                DrawRiverBridges(projection);
                float pixelsPerMetre = projection.ScreenRect.width / (projection.MaximumX - projection.MinimumX);
                foreach (var stripe in CityStreetSurfacePlanner.Create(controller.Layout).CrosswalkMarkingGeometry)
                {
                    CityMapArtResources.CrosswalkStroke(stripe, out var a, out var b, out float width);
                    DrawLine(projection.WorldToScreen(a), projection.WorldToScreen(b), Mathf.Max(.6f, width * pixelsPerMetre), RetroUiTheme.Text);
                }
                DrawAreaOutlines(projection);
                DrawMountainTunnel(projection);
                DrawSeacoastLandmarks(projection);
                var exit = CityEastExitPlanner.Create(controller.Layout);
                if (exit.IsEnabled)
                {
                    DrawWall(exit.Fences);
                    DrawWall(exit.ShoreWall);
                    DrawWall(exit.SeaWall, .77f);
                }
                void DrawWall(IReadOnlyList<CityEastExitFence> spans, float fraction = 1f)
                {
                    for (int i = 0; i < spans.Count; i++)
                    {
                        var span = spans[i];
                        DrawLine(projection.WorldToScreen(span.Start),
                            projection.WorldToScreen(Vector3.Lerp(span.Start, span.End, fraction)),
                            Mathf.Max(1.25f, pixelsPerMetre * CityEastExitPlan.FenceThickness), MountainToe);
                    }
                }
            }
            DrawBusRoute(projection);
            DrawBusStops(projection);
            // Small service structures are inked over both city backgrounds like street equipment.
            if (CityWatchPlan.Applies(controller.Layout))
            {
                foreach (var site in CityWatchPlan.ForLayout(controller.Layout).Towers)
                {
                    RetroUiTheme.StrokeRect(ProjectWorldRect(projection, site.Bounds), 1f, new Color(.61f,.49f,.39f));
                    DrawSolidRect(ProjectWorldRect(projection, site.GeneratorPad), new Color(.49f,.41f,.34f));
                }
                foreach (var site in CityWatchPlan.ForLayout(controller.Layout).Posts)
                    DrawSolidRect(ProjectWorldRect(projection, site.Bounds), new Color(.49f,.41f,.34f));
            }
            DrawPointsOfInterest(projection, !illustrated);
            DrawSupermarket(projection);
            DrawBars(projection);
            DrawPlayerHome(projection);
            DrawMountainTunnelMarker(projection);
            DrawBusLegend();
            DrawAreaSelectionPass(projection);
            DrawMapPointInspectionPass(projection);
            DrawIllustratedMapLabels();
            DrawPlayer(projection);
        }

        /// <summary>
        /// Makes the open precincts clickable in test-teleport mode. The
        /// lake, the cemetery, the beach and the yards carry no building
        /// lot, so nothing else on the map offers them a hit box.
        ///
        /// Issued dead last on purpose: IMGUI gives a press to the first
        /// control that claims it, so every lot, bar, stop and landmark
        /// button above has already had its chance and a full-cell button
        /// can never swallow their clicks.
        /// </summary>
        private void DrawAreaSelectionPass(MapProjection projection)
        {
            if (!controller.IsCityMapInteractionActive ||
                !controller.DebugTeleportEnabled)
            {
                return;
            }

            IReadOnlyList<CityMapAreaTarget> targets =
                controller.MapAreaTargets;
            for (int index = 0; index < targets.Count; index++)
            {
                CityMapAreaTarget target = targets[index];
                bool selected = target.SelectionIndex ==
                                controller.SelectedMapObjectIndex;
                DrawAreaSelectionCells(
                    projection,
                    target.Region.LandBounds,
                    target.SelectionIndex);
                DrawAreaSelectionCells(
                    projection,
                    target.Region.WaterBounds,
                    target.SelectionIndex);
                if (!selected)
                {
                    continue;
                }

                // The same acknowledgement a selected lot gets, drawn on
                // the outline the precinct already has rather than as a
                // box around every one of its cells.
                IReadOnlyList<CityMapAreaEdge> outline =
                    target.Region.Outline;
                for (int edge = 0; edge < outline.Count; edge++)
                {
                    DrawLine(
                        projection.WorldToScreen(new Vector3(
                            outline[edge].Start.x,
                            0f,
                            outline[edge].Start.y)),
                        projection.WorldToScreen(new Vector3(
                            outline[edge].End.x,
                            0f,
                            outline[edge].End.y)),
                        2f,
                        RetroUiTheme.AccentPale);
                }
            }
        }

        private void DrawAreaSelectionCells(
            MapProjection projection,
            IReadOnlyList<Rect> bounds,
            int selectionIndex)
        {
            for (int index = 0; index < bounds.Count; index++)
            {
                // The same rect the hover layer registers, so what the map
                // names under the pointer is what the pointer can click.
                Rect cell = ProjectWorldRect(projection, bounds[index]);
                if (RetroUiInput.Button(cell, GUIContent.none, GUIStyle.none))
                {
                    controller.QueueSelectMapObject(selectionIndex);
                }
            }
        }

        private void DrawMapPointInspectionPass(MapProjection projection)
        {
            if (!controller.MapPointInspectionEnabled)
            {
                return;
            }

            lastInspectionProjection = projection;
            hasInspectionProjection = true;
            DrawTeleportLattice(projection);

            IReadOnlyList<CityMapPointDescriptor> points =
                controller.ActiveMapPoints;
            int selectedIndex = controller.SelectedMapPointIndex;
            for (int index = 0; index < points.Count; index++)
            {
                CityMapPointDescriptor point = points[index];

                // A ground square is the layer UNDER the markers, so it
                // registers no hover target of its own. Registering one
                // would put a whole square into the same distance-first
                // contest a bar marker wins by being small and near, and a
                // square is neither. The pointer finds it arithmetically
                // instead, once everything named has missed.
                if (point.Kind == CityMapPointKind.GroundSquare)
                {
                    if (index == selectedIndex)
                    {
                        DrawSelectedTeleportSquare(projection, point);
                    }

                    continue;
                }

                Vector3 worldPosition =
                    controller.ResolveMapPointWorldPosition(point);
                Vector2 anchor = projection.WorldToScreen(worldPosition);
                Rect hitbox;
                if (point.UsesWorldHitBounds)
                {
                    hitbox = ProjectWorldRect(
                        projection,
                        point.WorldXZHitBounds);
                    hitbox.width = Mathf.Max(4f, hitbox.width);
                    hitbox.height = Mathf.Max(4f, hitbox.height);
                }
                else
                {
                    Vector2 size = point.ScreenHitSize;
                    hitbox = CreateCenteredRect(
                        anchor,
                        Mathf.Max(11f, size.x),
                        Mathf.Max(11f, size.y));
                }

                // The city tunnel can sit beyond the authored city chart.
                // Match its clamped visible marker for picking while keeping
                // the descriptor's real portal coordinate in the card.
                if (point.Area == GameAreaId.City &&
                    point.Kind == CityMapPointKind.Tunnel)
                {
                    CityMountainTunnelDescriptor tunnel =
                        controller.MountainBoundaryPlan.Tunnel;
                    Vector3 displayPosition =
                        tunnel.PortalGroundCenter +
                        FlattenMountainAxis(tunnel.Axis) *
                        (tunnel.MapDisplayDepth * 0.45f);
                    anchor = projection.WorldToScreen(displayPosition);
                    hitbox = CreateMountainTunnelMarkerRect(
                        anchor,
                        mapLineClipRect);
                    anchor = hitbox.center;
                }

                if (IsUsingIllustratedVillageMap)
                    hitbox = Intersect(hitbox, projection.ScreenRect);

                RegisterHoverTarget(
                    hitbox,
                    anchor,
                    point.Label,
                    point.Priority,
                    index);
                if (index == selectedIndex)
                {
                    if (point.UsesWorldHitBounds)
                    {
                        RetroUiTheme.StrokeRect(
                            hitbox,
                            2f,
                            RetroUiTheme.AccentPale);
                    }

                    DrawOpenOctagonOutline(
                        anchor,
                        11f,
                        2f,
                        RetroUiTheme.AccentPale);
                }
            }

            Vector2 localPointer = RetroUiInput.MousePosition;
            Vector2 globalPointer =
                localPointer + hoverCoordinateOffset;
            bool clicked = RetroUiInput.Button(
                mapLineClipRect,
                GUIContent.none,
                GUIStyle.none);
            if (!clicked || hoverBlockRect.Contains(globalPointer) ||
                (IsUsingIllustratedVillageMap && !projection.ScreenRect.Contains(localPointer)))
            {
                return;
            }

            int pointIndex = ResolveMapPointIndex(
                hoverTargets,
                globalPointer);
            if (pointIndex < 0 &&
                TryResolveTeleportSquarePoint(
                    projection,
                    localPointer,
                    out int squarePointIndex))
            {
                pointIndex = squarePointIndex;
            }

            if (pointIndex >= 0)
            {
                // No recentre on a pointer pick: what was clicked is already
                // under the hand, and pulling the chart out from under it on
                // every click makes choosing a square into chasing one.
                controller.QueueSelectMapPoint(pointIndex, false);
            }
        }

        /// <summary>
        /// The even lattice of squares the point inspector rules over the
        /// whole chart, so that every part of the map is a place and not
        /// only the parts something happens to stand on.
        ///
        /// Lines are ruled across the tab whatever the tab is. The scrim
        /// belongs to the squares the area's own ground refused, and the tab
        /// the player is not standing in gets none of it, because reaching
        /// that scene is a transition rather than a teleport.
        /// </summary>
        private void DrawTeleportLattice(MapProjection projection)
        {
            float cellSize = controller.ActiveTeleportCellSize;
            if (cellSize < CityMapTeleportLatticeBuilder.MinimumCellSize)
            {
                return;
            }

            Rect chart = controller.ActiveDisplayWorldXZBounds;
            Vector2 firstCorner = projection.ScreenToWorld(
                new Vector2(mapLineClipRect.xMin, mapLineClipRect.yMax));
            Vector2 secondCorner = projection.ScreenToWorld(
                new Vector2(mapLineClipRect.xMax, mapLineClipRect.yMin));
            Rect visible = Intersect(
                Rect.MinMaxRect(
                    Mathf.Min(firstCorner.x, secondCorner.x),
                    Mathf.Min(firstCorner.y, secondCorner.y),
                    Mathf.Max(firstCorner.x, secondCorner.x),
                    Mathf.Max(firstCorner.y, secondCorner.y)),
                chart);
            if (visible.width <= 0f || visible.height <= 0f)
            {
                return;
            }

            DrawDeadTeleportSquares(projection, visible);
            Vector2 anchor = controller.ActiveTeleportOriginAnchor;
            DrawTeleportLatticeLines(
                projection,
                visible,
                anchor.x,
                cellSize,
                true);
            DrawTeleportLatticeLines(
                projection,
                visible,
                anchor.y,
                cellSize,
                false);
        }

        /// <summary>
        /// Puts out the squares of the current area that no arrival fits in.
        /// The tab the player is not standing in has no lattice at all, and
        /// gets no scrim - an unbuilt chart is not the same claim as a chart
        /// of dead ground.
        /// </summary>
        private void DrawDeadTeleportSquares(
            MapProjection projection,
            Rect visible)
        {
            CityMapTeleportLattice lattice =
                controller.ActiveTeleportLattice;
            if (lattice.IsEmpty)
            {
                return;
            }

            Vector2Int first = lattice.GetCell(visible.min);
            Vector2Int last = lattice.GetCell(visible.max);
            first = Vector2Int.Max(first, lattice.MinimumCell);
            last = Vector2Int.Min(last, lattice.MaximumCell);
            if (last.x - first.x > MaximumLatticeLinesPerAxis ||
                last.y - first.y > MaximumLatticeLinesPerAxis)
            {
                return;
            }

            for (int cellZ = first.y; cellZ <= last.y; cellZ++)
            {
                for (int cellX = first.x; cellX <= last.x; cellX++)
                {
                    var cell = new Vector2Int(cellX, cellZ);
                    if (lattice.TryGetSquareIndex(cell, out _))
                    {
                        continue;
                    }

                    DrawSolidRect(
                        ProjectWorldRect(
                            projection,
                            lattice.GetCellWorldBounds(cell)),
                        TeleportDeadSquareScrim);
                }
            }
        }

        private void DrawTeleportLatticeLines(
            MapProjection projection,
            Rect visible,
            float anchor,
            float cellSize,
            bool vertical)
        {
            float minimum = vertical ? visible.xMin : visible.yMin;
            float maximum = vertical ? visible.xMax : visible.yMax;
            int first = Mathf.CeilToInt((minimum - anchor) / cellSize);
            int last = Mathf.FloorToInt((maximum - anchor) / cellSize);
            if (last - first > MaximumLatticeLinesPerAxis)
            {
                return;
            }

            for (int index = first; index <= last; index++)
            {
                float coordinate = anchor + index * cellSize;
                Vector3 start = vertical
                    ? new Vector3(coordinate, 0f, visible.yMin)
                    : new Vector3(visible.xMin, 0f, coordinate);
                Vector3 end = vertical
                    ? new Vector3(coordinate, 0f, visible.yMax)
                    : new Vector3(visible.xMax, 0f, coordinate);
                DrawLine(
                    projection.WorldToScreen(start),
                    projection.WorldToScreen(end),
                    1f,
                    TeleportLatticeLine);
            }
        }

        private void DrawSelectedTeleportSquare(
            MapProjection projection,
            CityMapPointDescriptor point)
        {
            Rect box = ProjectWorldRect(
                projection,
                point.WorldXZHitBounds);
            RetroUiTheme.StrokeRect(box, 2f, RetroUiTheme.AccentPale);
            DrawOpenOctagonOutline(
                projection.WorldToScreen(point.WorldPosition),
                7f,
                2f,
                RetroUiTheme.AccentPale);
        }

        private bool TryResolveTeleportSquarePoint(
            MapProjection projection,
            Vector2 localPointer,
            out int pointIndex)
        {
            pointIndex = -1;
            return projection.ScreenRect.Contains(localPointer) &&
                   controller.TryGetTeleportSquarePointIndex(
                       projection.ScreenToWorld(localPointer),
                       out pointIndex);
        }

        private void HandlePointerScrolling(
            Rect mapBounds,
            Vector2 logicalPointer)
        {
            // Shared pointer edges are sampled once per frame and exposed
            // only while painting; Layout must not cancel a held drag.
            if (Event.current.type != EventType.Repaint) return;
            if (isPointerPanning)
            {
                if (RetroUiInput.GetPointerDragged(pointerPanButton))
                {
                    mapViewport.ScrollBy(
                        previousPanPointer - logicalPointer);
                    previousPanPointer = logicalPointer;
                    RetroUiInput.ConsumePointerDrag(pointerPanButton);
                    return;
                }

                if (RetroUiInput.GetPointerReleased(pointerPanButton))
                {
                    RetroUiInput.ConsumePointerRelease(pointerPanButton);
                    isPointerPanning = false;
                    pointerPanButton = -1;
                    return;
                }

                // Focus/modal loss can suppress the release edge. Do not
                // resume an old pan when the pointer later returns.
                if (!RetroUiInput.GetPointerHeld(pointerPanButton))
                {
                    isPointerPanning = false;
                    pointerPanButton = -1;
                }
            }

            if (!mapBounds.Contains(logicalPointer))
            {
                return;
            }

            int pressedPanButton = RetroUiInput.GetPointerPressed(1) ? 1 :
                RetroUiInput.GetPointerPressed(2) ? 2 : -1;
            if (pressedPanButton >= 0 &&
                !IsPointerOverIllustratedMapLabel(logicalPointer - mapBounds.position) &&
                (mapViewport.CanScrollHorizontal ||
                 mapViewport.CanScrollVertical))
            {
                isPointerPanning = true;
                pointerPanButton = pressedPanButton;
                previousPanPointer = logicalPointer;
                RetroUiInput.ConsumePointerPress(pointerPanButton);
                return;
            }

            Vector2 wheel = RetroUiInput.ScrollDelta * MouseWheelStep;
            if (wheel.sqrMagnitude == 0f)
            {
                return;
            }

            Vector2 scrollDelta = Vector2.zero;
            if (RetroUiInput.ShiftHeld && mapViewport.CanScrollHorizontal)
            {
                scrollDelta.x = Mathf.Abs(wheel.x) > 0.01f
                    ? wheel.x
                    : wheel.y;
            }
            else if (mapViewport.CanScrollVertical)
            {
                scrollDelta.y = wheel.y;
                if (mapViewport.CanScrollHorizontal &&
                    Mathf.Abs(wheel.x) > 0.01f)
                {
                    scrollDelta.x = wheel.x;
                }
            }
            else if (mapViewport.CanScrollHorizontal)
            {
                scrollDelta.x = Mathf.Abs(wheel.x) > 0.01f
                    ? wheel.x
                    : wheel.y;
            }

            if (mapViewport.ScrollBy(scrollDelta))
            {
                RetroUiInput.ConsumeScroll();
            }
        }

        private void DrawScrollIndicators(Rect mapBounds)
        {
            const float edgeInset = 4f;
            const float trackThickness = 4f;
            const float otherAxisClearance = 7f;
            Color trackColor = RetroUiTheme.WithAlpha(
                RetroUiTheme.Ink,
                0.72f);
            Color thumbColor = RetroUiTheme.AccentPale;

            if (mapViewport.CanScrollHorizontal)
            {
                float rightInset = mapViewport.CanScrollVertical
                    ? edgeInset + otherAxisClearance
                    : edgeInset;
                Rect track = new Rect(
                    mapBounds.x + edgeInset,
                    mapBounds.yMax - edgeInset - trackThickness,
                    mapBounds.width - edgeInset - rightInset,
                    trackThickness);
                DrawSolidRect(track, trackColor);
                DrawSolidRect(
                    mapViewport.CreateHorizontalThumb(track),
                    thumbColor);
            }

            if (mapViewport.CanScrollVertical)
            {
                float bottomInset = mapViewport.CanScrollHorizontal
                    ? edgeInset + otherAxisClearance
                    : edgeInset;
                Rect track = new Rect(
                    mapBounds.xMax - edgeInset - trackThickness,
                    mapBounds.y + edgeInset,
                    trackThickness,
                    mapBounds.height - edgeInset - bottomInset);
                DrawSolidRect(track, trackColor);
                DrawSolidRect(
                    mapViewport.CreateVerticalThumb(track),
                    thumbColor);
            }
        }

        private static Vector2 ReadPanInput()
        {
            Vector2 input = Vector2.zero;
            Keyboard keyboard = Keyboard.current;
            if (keyboard != null)
            {
                input.x += keyboard.dKey.isPressed ? 1f : 0f;
                input.x -= keyboard.aKey.isPressed ? 1f : 0f;
                input.y += keyboard.sKey.isPressed ? 1f : 0f;
                input.y -= keyboard.wKey.isPressed ? 1f : 0f;
            }

            Gamepad gamepad = Gamepad.current;
            if (gamepad != null)
            {
                Vector2 stick = gamepad.rightStick.ReadValue();
                if (stick.sqrMagnitude >= 0.04f)
                {
                    input += new Vector2(stick.x, -stick.y);
                }
            }

            return Vector2.ClampMagnitude(input, 1f);
        }

        private void DrawSurfaces(MapProjection projection)
        {
            if (controller.Layout.SpatialPlan.IsCompactCoastal && controller.SeacoastPlan != null)
                DrawSolidRect(ProjectWorldRect(projection, CitySeacoastSeaLayout.WestCapeWater(controller.SeacoastPlan.Frame)), WaterLand);
            if (boundaryMapSource != controller.Layout)
            {
                boundaryMapSource = controller.Layout;
                boundaryMapStrips.Clear();
                var ravine = CityCemeteryRavinePlan.Create(boundaryMapSource);
                cemeteryDrainageLine = ravine?.Channel;
                if (ravine != null) CacheBoundaryFill(ravine.Outline, YardLand);
                if (boundaryMapSource.EastCove is { } cove)
                {
                    CacheBoundaryFill(cove.SandOutline(), BeachSand);
                    CacheBoundaryFill(cove.WaterOutline(), WaterLand);
                }
            }
            foreach (var strip in boundaryMapStrips)
                DrawSolidRect(ProjectWorldRect(projection, strip.Bounds), strip.Fill);
            if (cemeteryDrainageLine != null)
            {
                for (int i = 1; i < cemeteryDrainageLine.Count; i++)
                {
                    Vector2 a = cemeteryDrainageLine[i - 1], b = cemeteryDrainageLine[i];
                    if (!TryClipLineToRect(controller.DisplayWorldXZBounds, 0f, ref a, ref b)) continue;
                    DrawLine(projection.WorldToScreen(new Vector3(a.x, 0f, a.y)),
                        projection.WorldToScreen(new Vector3(b.x, 0f, b.y)), 1.5f, MountainHatch);
                }
            }
            IReadOnlyList<CitySurfaceDescriptor> surfaces =
                controller.Layout.Surfaces;
            for (int index = 0; index < surfaces.Count; index++)
            {
                CitySurfaceDescriptor surface = surfaces[index];
                Vector2 topLeft = projection.WorldToScreen(
                    new Vector3(
                        surface.WorldBounds.xMin,
                        0f,
                        surface.WorldBounds.yMax));
                Vector2 bottomRight = projection.WorldToScreen(
                    new Vector3(
                        surface.WorldBounds.xMax,
                        0f,
                        surface.WorldBounds.yMin));
                DrawSolidRect(
                    Rect.MinMaxRect(
                        topLeft.x,
                        topLeft.y,
                        bottomRight.x,
                        bottomRight.y),
                    ResolveSurfaceMapColor(surface));
            }
        }

        // IMGUI uses rectangular fills. Clip to the chart and scan the physical
        // contours once, including the two banks of a concave shore in one column.
        private void CacheBoundaryFill(IReadOnlyList<Vector2> outline, Color fill)
        {
            Rect chart = controller.DisplayWorldXZBounds;
            Rect area = CityRoadPolygon.Bounds(outline);
            float xMax = Mathf.Min(chart.xMax, area.xMax);
            var crossings = new List<float>();
            for (float left = Mathf.Max(chart.xMin, area.xMin); left < xMax; left += .5f)
            {
                float right = Mathf.Min(left + .5f, xMax), x = (left + right) * .5f;
                crossings.Clear();
                Vector2 a = outline[outline.Count - 1];
                foreach (Vector2 b in outline)
                {
                    if ((a.x <= x && x < b.x) || (b.x <= x && x < a.x))
                        crossings.Add(Mathf.Lerp(a.y, b.y, (x - a.x) / (b.x - a.x)));
                    a = b;
                }
                crossings.Sort();
                for (int i = 1; i < crossings.Count; i += 2)
                {
                    float south = Mathf.Max(chart.yMin, crossings[i - 1]);
                    float north = Mathf.Min(chart.yMax, crossings[i]);
                    if (north > south)
                        boundaryMapStrips.Add((Rect.MinMaxRect(left, south, right, north), fill));
                }
            }
        }

        private void DrawBuildings(MapProjection projection, bool drawGeometry = true)
        {
            IReadOnlyList<BuildingLot> lots =
                controller.Layout.BuildingLots;
            for (int index = 0; index < lots.Count; index++)
            {
                BuildingLot lot = lots[index];
                Vector3 minimum = lot.Center - new Vector3(
                    lot.Size.x * 0.5f,
                    0f,
                    lot.Size.y * 0.5f);
                Vector3 maximum = lot.Center + new Vector3(
                    lot.Size.x * 0.5f,
                    0f,
                    lot.Size.y * 0.5f);
                Vector2 topLeft = projection.WorldToScreen(
                    new Vector3(minimum.x, 0f, maximum.z));
                Vector2 bottomRight = projection.WorldToScreen(
                    new Vector3(maximum.x, 0f, minimum.z));
                Rect buildingRect = Rect.MinMaxRect(
                    topLeft.x,
                    topLeft.y,
                    bottomRight.x,
                    bottomRight.y);
                bool isPointOfInterest =
                    controller.IsPointOfInterestLot(lot.Cell);
                if (drawGeometry) DrawSolidRect(buildingRect, GetLotColor(lot, isPointOfInterest));
                if (drawGeometry && isPointOfInterest)
                {
                    DrawOpenPublicPlaceLot(
                        buildingRect,
                        GetDistrictColor(lot.District));
                }

                if (controller.DebugTeleportEnabled)
                {
                    int mapObjectIndex = index;
                    RegisterHoverTarget(
                        buildingRect,
                        buildingRect.center,
                        controller.GetMapObjectLabel(mapObjectIndex),
                        PointOfInterestHoverPriority);
                    if (mapObjectIndex ==
                        controller.SelectedMapObjectIndex)
                    {
                        RetroUiTheme.StrokeRect(
                            buildingRect,
                            2f,
                            RetroUiTheme.AccentPale);
                    }

                    if (RetroUiInput.Button(
                        buildingRect,
                        GUIContent.none,
                        GUIStyle.none))
                    {
                        controller.QueueSelectMapObject(mapObjectIndex);
                    }
                }
            }
            // Residual infill sits beyond the real housing envelopes; draw
            // it after the schematic lot rectangles, which can overrun them.
            CityLaundryPlan laundry = CityLaundryPlan.ForLayout(controller.Layout);
            if (drawGeometry && laundry.IsEnabled)
                foreach (Rect solid in laundry.BodyFootprints)
                    DrawSolidRect(ProjectWorldRect(projection, solid), new Color(.28f, .36f, .34f, 1f));
        }

        private void DrawRiver(MapProjection projection)
        {
            CityRiverPlan river = controller.Layout.River;
            if (!river.IsEnabled)
            {
                return;
            }

            for (int index = 0; index < river.Segments.Count; index++)
            {
                DrawSolidRect(
                    ProjectWorldRect(
                        projection,
                        river.Segments[index].WaterBounds),
                    RiverWater);
            }

            for (int index = 0; index < river.Promenades.Count; index++)
            {
                Rect promenade = ProjectWorldRect(
                    projection,
                    river.Promenades[index].Bounds);
                DrawSolidRect(promenade, RiverPromenade);
                RetroUiTheme.StrokeRect(
                    promenade,
                    1f,
                    RetroUiTheme.WithAlpha(RetroUiTheme.Ink, 0.72f));
            }
        }

        private void DrawMountainBoundary(MapProjection projection)
        {
            CityMountainBoundaryPlan plan =
                controller.MountainBoundaryPlan;
            if (plan == null || !plan.IsEnabled)
            {
                return;
            }

            if (plan.HasRiverCave)
            {
                DrawRiverCaveApproach(projection, plan.RiverCave);
            }

            for (int index = 0; index < plan.Ridges.Count; index++)
            {
                DrawMountainRidge(projection, plan.Ridges[index]);
            }

            DrawMountainTalus(projection, plan);
            if (plan.HasRiverCave)
            {
                DrawRiverCaveMouth(projection, plan.RiverCave);
            }
        }

        private void DrawMountainTalus(MapProjection projection, CityMountainBoundaryPlan plan)
        {
            // Survey once per bound plan. IMGUI repaint only projects the cached
            // contour and hatches, matching the ImageGen reference geography.
            if (talusMapSource != plan)
            {
                talusMapSource = plan;
                talusMapStrokes.Clear();
                var talus = CityMountainTalusPlan.ForLayout(controller.Layout);
                foreach (var ridge in plan.Ridges)
                for (int index = 1; index < ridge.Stations.Count; index++)
                {
                    Vector2 a = ridge.Stations[index - 1].WorldXZ, b = ridge.Stations[index].WorldXZ;
                    Vector2 inward = CityMapArtResources.TalusInward(a, b, ridge.Stations[index - 1].OutwardNormal);
                    Vector2 previous = CityMapArtResources.TalusEdge(talus, a, inward);
                    int samples = Mathf.CeilToInt(Vector2.Distance(a, b) / 3f);
                    for (int sample = 1; sample <= samples; sample++)
                    {
                        Vector2 toe = Vector2.Lerp(a, b, sample / (float)samples);
                        Vector2 edge = CityMapArtResources.TalusEdge(talus, toe, inward);
                        if ((edge - toe).sqrMagnitude > .0225f)
                            talusMapStrokes.Add((new Vector3(previous.x, 0f, previous.y),
                                new Vector3(edge.x, 0f, edge.y), new Vector3(toe.x, 0f, toe.y)));
                        previous = edge;
                    }
                }
            }
            foreach (var stroke in talusMapStrokes)
            {
                DrawLine(projection.WorldToScreen(stroke.A), projection.WorldToScreen(stroke.B), 1f, MountainHatch);
                DrawLine(projection.WorldToScreen(stroke.B), projection.WorldToScreen(stroke.Toe), 1f, MountainHatch);
            }
        }

        private void DrawRiverCaveApproach(
            MapProjection projection,
            CityMountainRiverNotchDescriptor cave)
        {
            DrawRiverCaveBank(projection, cave.WestBankBounds);
            DrawRiverCaveBank(projection, cave.EastBankBounds);
            DrawSolidRect(
                ProjectWorldRect(projection, cave.WaterApproachBounds),
                RiverWater);
        }

        private void DrawRiverCaveBank(
            MapProjection projection,
            Rect worldBounds)
        {
            Rect bank = ProjectWorldRect(projection, worldBounds);
            DrawSolidRect(bank, RiverPromenade);
            RetroUiTheme.StrokeRect(
                bank,
                1f,
                RetroUiTheme.WithAlpha(RetroUiTheme.Ink, 0.72f));
        }

        private void DrawRiverCaveMouth(
            MapProjection projection,
            CityMountainRiverNotchDescriptor cave)
        {
            Rect mouth = ProjectWorldRect(projection, cave.MouthBounds);
            DrawSolidRect(mouth, MountainRiverCaveMouth);
            RetroUiTheme.StrokeRect(
                mouth,
                2f,
                RetroUiTheme.Ink);
            float hatchDepth = Mathf.Min(5f, mouth.height);
            float hatchRun = Mathf.Min(4f, mouth.width * 0.18f);
            for (int index = 1; index <= 3; index++)
            {
                float x = Mathf.Lerp(
                    mouth.xMin,
                    mouth.xMax,
                    index * 0.25f);
                DrawLine(
                    new Vector2(x, mouth.yMin),
                    new Vector2(x - hatchRun, mouth.yMin + hatchDepth),
                    1f,
                    MountainHatch);
            }
        }

        private void DrawMountainRidge(
            MapProjection projection,
            CityMountainRidgeDescriptor ridge)
        {
            IReadOnlyList<CityMountainRidgeStation> stations =
                ridge.Stations;
            for (int index = 1; index < stations.Count; index++)
            {
                CityMountainRidgeStation first = stations[index - 1];
                CityMountainRidgeStation second = stations[index];
                Vector2 firstToe = projection.WorldToScreen(first.Toe);
                Vector2 secondToe = projection.WorldToScreen(second.Toe);
                Vector2 firstOuter = projection.WorldToScreen(
                    first.OuterFoot);
                Vector2 secondOuter = projection.WorldToScreen(
                    second.OuterFoot);

                DrawLine(
                    firstOuter,
                    secondOuter,
                    3f,
                    RetroUiTheme.Ink);
                DrawLine(
                    firstOuter,
                    secondOuter,
                    1f,
                    MountainOuter);
                DrawLine(firstToe, secondOuter, 1f, MountainHatch);
                DrawLine(secondToe, firstOuter, 1f, MountainHatch);
                DrawLine(
                    firstToe,
                    secondToe,
                    4f,
                    RetroUiTheme.Ink);
                DrawLine(firstToe, secondToe, 2f, MountainToe);
            }
        }

        private void DrawMountainTunnel(MapProjection projection)
        {
            CityMountainBoundaryPlan plan =
                controller.MountainBoundaryPlan;
            if (plan == null || !plan.IsEnabled || !plan.HasTunnel)
            {
                return;
            }

            CityMountainTunnelDescriptor tunnel = plan.Tunnel;
            Rect throat = ProjectWorldRect(
                projection,
                CreateMountainTunnelThroatBounds(tunnel));
            DrawSolidRect(throat, MountainTunnelThroat);
            RetroUiTheme.StrokeRect(
                throat,
                1f,
                RetroUiTheme.Ink);
        }

        private void DrawMountainTunnelMarker(MapProjection projection)
        {
            CityMountainBoundaryPlan plan =
                controller.MountainBoundaryPlan;
            if (plan == null || !plan.IsEnabled || !plan.HasTunnel)
            {
                return;
            }

            CityMountainTunnelDescriptor tunnel = plan.Tunnel;
            Vector3 axis = FlattenMountainAxis(tunnel.Axis);
            Vector3 markerCenter = tunnel.PortalGroundCenter +
                                   axis * (tunnel.MapDisplayDepth * 0.45f);
            Vector2 projectedCenter =
                projection.WorldToScreen(markerCenter);
            Rect marker = CreateMountainTunnelMarkerRect(
                projectedCenter,
                mapLineClipRect);

            if (!mapLineClipRect.Contains(projectedCenter))
            {
                Vector2 direction = projectedCenter - marker.center;
                if (direction.sqrMagnitude > 0.01f)
                {
                    DrawLine(
                        marker.center,
                        marker.center + direction.normalized * 16f,
                        3f,
                        MountainTunnelFrame);
                }
            }

            DrawSolidRect(marker, RetroUiTheme.Ink);
            Rect mouth = new Rect(
                marker.x + 2f,
                marker.y + 2f,
                marker.width - 4f,
                marker.height - 4f);
            DrawSolidRect(mouth, MountainTunnelThroat);

            Vector2 leftBottom = new Vector2(
                mouth.x + 1f,
                mouth.yMax - 1f);
            Vector2 leftShoulder = new Vector2(
                mouth.x + 1f,
                mouth.y + 4f);
            Vector2 crown = new Vector2(
                mouth.center.x,
                mouth.y + 1f);
            Vector2 rightShoulder = new Vector2(
                mouth.xMax - 1f,
                mouth.y + 4f);
            Vector2 rightBottom = new Vector2(
                mouth.xMax - 1f,
                mouth.yMax - 1f);
            DrawLine(
                leftBottom,
                leftShoulder,
                2f,
                MountainTunnelFrame);
            DrawLine(
                leftShoulder,
                crown,
                2f,
                MountainTunnelFrame);
            DrawLine(
                crown,
                rightShoulder,
                2f,
                MountainTunnelFrame);
            DrawLine(
                rightShoulder,
                rightBottom,
                2f,
                MountainTunnelFrame);

            RegisterHoverTarget(
                Rect.MinMaxRect(
                    marker.xMin - 2f,
                    marker.yMin - 2f,
                    marker.xMax + 2f,
                    marker.yMax + 2f),
                marker.center,
                LocalizationService.Get(
                    "map.mountain.tunnel"),
                LandmarkHoverPriority);
        }

        internal static Rect CreateMountainTunnelMarkerRect(
            Vector2 projectedCenter,
            Rect viewport)
        {
            float halfWidth = MountainTunnelMarkerWidth * 0.5f;
            float halfHeight = MountainTunnelMarkerHeight * 0.5f;
            float centerX = viewport.width >=
                            MountainTunnelMarkerWidth +
                            MountainTunnelMarkerEdgePadding * 2f
                ? Mathf.Clamp(
                    projectedCenter.x,
                    viewport.xMin + halfWidth +
                    MountainTunnelMarkerEdgePadding,
                    viewport.xMax - halfWidth -
                    MountainTunnelMarkerEdgePadding)
                : viewport.center.x;
            float centerY = viewport.height >=
                            MountainTunnelMarkerHeight +
                            MountainTunnelMarkerEdgePadding * 2f
                ? Mathf.Clamp(
                    projectedCenter.y,
                    viewport.yMin + halfHeight +
                    MountainTunnelMarkerEdgePadding,
                    viewport.yMax - halfHeight -
                    MountainTunnelMarkerEdgePadding)
                : viewport.center.y;
            return CreateCenteredRect(
                new Vector2(centerX, centerY),
                MountainTunnelMarkerWidth,
                MountainTunnelMarkerHeight);
        }

        internal static Rect CreateMountainTunnelThroatBounds(
            CityMountainTunnelDescriptor tunnel)
        {
            Vector3 axis = FlattenMountainAxis(tunnel.Axis);
            Vector3 right = Vector3.Cross(Vector3.up, axis).normalized;
            float halfWidth = tunnel.OpeningWidth * 0.5f;
            Vector3 start = tunnel.PortalGroundCenter;
            Vector3 end = start + axis * tunnel.MapDisplayDepth;
            Vector3 startLeft = start - right * halfWidth;
            Vector3 startRight = start + right * halfWidth;
            Vector3 endLeft = end - right * halfWidth;
            Vector3 endRight = end + right * halfWidth;
            return Rect.MinMaxRect(
                Mathf.Min(
                    startLeft.x,
                    startRight.x,
                    endLeft.x,
                    endRight.x),
                Mathf.Min(
                    startLeft.z,
                    startRight.z,
                    endLeft.z,
                    endRight.z),
                Mathf.Max(
                    startLeft.x,
                    startRight.x,
                    endLeft.x,
                    endRight.x),
                Mathf.Max(
                    startLeft.z,
                    startRight.z,
                    endLeft.z,
                    endRight.z));
        }

        private static Vector3 FlattenMountainAxis(Vector3 direction)
        {
            direction.y = 0f;
            return direction.sqrMagnitude <= 0.0001f
                ? Vector3.back
                : direction.normalized;
        }

        private void DrawOpenPublicPlaceLot(
            Rect lotRect,
            Color districtColor)
        {
            float tick = Mathf.Max(
                1f,
                Mathf.Min(lotRect.width, lotRect.height) * 0.22f);
            Color accent =
                RetroUiTheme.WithAlpha(districtColor, 0.9f);
            Vector2[] corners =
            {
                new Vector2(lotRect.xMin, lotRect.yMin),
                new Vector2(lotRect.xMax, lotRect.yMin),
                new Vector2(lotRect.xMax, lotRect.yMax),
                new Vector2(lotRect.xMin, lotRect.yMax)
            };
            Vector2[] horizontalDirections =
            {
                Vector2.right,
                Vector2.left,
                Vector2.left,
                Vector2.right
            };
            Vector2[] verticalDirections =
            {
                Vector2.down,
                Vector2.down,
                Vector2.up,
                Vector2.up
            };
            for (int index = 0; index < corners.Length; index++)
            {
                DrawLine(
                    corners[index],
                    corners[index] + horizontalDirections[index] * tick,
                    1f,
                    accent);
                DrawLine(
                    corners[index],
                    corners[index] + verticalDirections[index] * tick,
                    1f,
                    accent);
            }
        }

        private void DrawRoads(MapProjection projection)
        {
            float worldWidth =
                projection.MaximumX - projection.MinimumX;
            float roadWidth = Mathf.Clamp(
                Mathf.Round(
                    controller.Layout.RoadWidth /
                    Mathf.Max(0.01f, worldWidth) *
                    projection.ScreenRect.width),
                2f,
                8f);

            IReadOnlyList<RoadEdge> roads =
                controller.Layout.RoadEdges;
            for (int index = 0; index < roads.Count; index++)
            {
                RoadEdge edge = roads[index];
                CityPathKind pathKind =
                    controller.Layout.GetPathKind(edge);
                IReadOnlyList<Vector2> vertices = controller.Layout.RoadGeometry.Get(edge).Vertices;
                float width = GetPathWidth(pathKind, roadWidth);
                Color color = GetPathColor(pathKind);
                for (int vertex = 1; vertex < vertices.Count; vertex++)
                {
                    Vector2 first = vertices[vertex - 1], last = vertices[vertex];
                    DrawLine(projection.WorldToScreen(new Vector3(first.x, 0f, first.y)),
                        projection.WorldToScreen(new Vector3(last.x, 0f, last.y)), width, color);
                }
            }
            CityPortAccessPlan port = CityPortAccessPlan.ForLayout(controller.Layout);
            if (port != null)
            {
                for (int i=1;i<port.RoadSamples.Count;i++)
                    DrawLine(projection.WorldToScreen(port.World(port.RoadSamples[i-1].center)),
                        projection.WorldToScreen(port.World(port.RoadSamples[i].center)),
                        Mathf.Max(2f,roadWidth*port.CarriagewayWidth/controller.Layout.RoadWidth),
                        GetPathColor(CityPathKind.Street));
            }
            CityEastExitPlan eastExit = CityEastExitPlanner.Create(controller.Layout);
            if (eastExit.IsEnabled)
            {
                Color roadColor = GetPathColor(CityPathKind.Street);
                DrawLine(projection.WorldToScreen(eastExit.ApproachStart),
                    projection.WorldToScreen(eastExit.CheckpointPosition), roadWidth, roadColor);
                DrawLine(projection.WorldToScreen(eastExit.CheckpointPosition),
                    projection.WorldToScreen(eastExit.RoadEnd), Mathf.Max(1f, roadWidth * .55f),
                    new Color(.40f, .41f, .34f));
                Vector2 gate = projection.WorldToScreen(eastExit.CheckpointPosition);
                DrawLine(gate + Vector2.up * 5f, gate - Vector2.up * 5f, 2f, new Color(.66f, .48f, .29f));
                DrawSolidRect(ProjectWorldRect(projection, eastExit.BoothBounds), new Color(.48f, .47f, .36f));
            }
        }

        private void DrawHillsideStreets(MapProjection projection)
        {
            var quarter = CityHillsideQuarterPlan.ForLayout(controller.Layout);
            // The teeth point down into the dry rock cut. They stop underneath a
            // deck when its solid surface is drawn on top in the following pass.
            var rim = quarter.RavineOutline;
            for (int i = 0; i < rim.Count; i++)
            {
                Vector2 a = rim[i], b = rim[(i + 1) % rim.Count];
                Vector2 inward = new Vector2(a.y - b.y, b.x - a.x).normalized;
                DrawLine(Project(a), Project(b), 2f, MountainToe);
                int teeth = Mathf.FloorToInt(Vector2.Distance(a, b) / 3f);
                for (int j = 0; j < teeth; j++)
                {
                    Vector2 from = Vector2.Lerp(a, b, (j + .5f) / teeth);
                    DrawLine(Project(from), Project(from + inward * 1.25f), 1f, MountainHatch);
                }
            }
            foreach (CityHillsideBuilding building in CityHillsideNeighborhoodPlan.ForLayout(controller.Layout).AllBuildings)
            {
                foreach (Rect body in building.MapFootprints)
                    DrawSolidRect(ProjectWorldRect(projection, body), ResidentialBuilding);
                DrawSolidRect(ProjectWorldRect(projection, building.CourtBounds), PublicPlaceLand);
                DrawSolidRect(ProjectWorldRect(projection, building.ApproachBounds), PublicPlaceLand);
            }
            foreach (var pocket in CityHillsideBenchPocketPlan.ForLayout(controller.Layout).Pockets)
            {
                DrawSolidRect(ProjectWorldRect(projection, pocket.Placement.AccessBounds), PublicPlaceLand);
                float pathPixels = CityHillsideBenchPocketPlan.PathWidth * projection.ScreenRect.width /
                    (projection.MaximumX - projection.MinimumX);
                for (int i = 1; i < pocket.ApproachPath.Count; i++)
                    DrawLine(projection.WorldToScreen(pocket.ApproachPath[i - 1]),
                        projection.WorldToScreen(pocket.ApproachPath[i]), Mathf.Max(1f, pathPixels), PublicPlaceLand);
            }
            var benchTerrace=CityPawnshopBenchTerracePlan.ForLayout(controller.Layout);
            if(benchTerrace.IsEnabled)
            {
                DrawSolidRect(ProjectWorldRect(projection,benchTerrace.UpperLanding.Bounds),PublicPlaceLand);
                DrawSolidRect(ProjectWorldRect(projection,benchTerrace.StairFootprint),PublicPlaceLand);
                DrawSolidRect(ProjectWorldRect(projection,benchTerrace.LowerLandingBounds),PublicPlaceLand);
                var flight=benchTerrace.Flight;
                for(int step=0;step<=flight.StepCount;step++)
                {
                    Vector3 center=flight.Start+flight.Direction*(step*flight.TreadDepth);
                    Vector3 side=flight.Right*(flight.Width*.5f);
                    DrawLine(projection.WorldToScreen(center-side),projection.WorldToScreen(center+side),1f,GetPathColor(CityPathKind.ParkPath));
                }
            }
            foreach (CityKioskSitePlan kiosk in CityKioskSites.ForLayout(controller.Layout).Sites)
            {
                DrawGroundQuad(kiosk.Footprint,
                    kiosk.District == CityDistrictKind.Industrial ? IndustrialBuilding : ResidentialBuilding);
                foreach (Vector2[] apron in kiosk.ApronPolygons) DrawGroundQuad(apron, PublicPlaceLand);
                if (kiosk.DistrictCourt is { } districtCourt)
                {
                    foreach (var floor in districtCourt.Floors) DrawGroundQuad(floor, PublicPlaceLand);
                    foreach (Rect solid in districtCourt.Obstacles)
                        DrawGroundQuad(CityRoadPolygon.Rectangle(solid), ResidentialBuilding);
                }
                if (kiosk is RidgeKioskSitePlan { Court: { } court })
                {
                    DrawGroundQuad(CityRoadPolygon.Rectangle(court.Slab), PublicPlaceLand);
                    DrawGroundQuad(CityRoadPolygon.Rectangle(court.PhoneBounds), ResidentialBuilding);
                }
            }
            if (RidgeParkingPlan.ForLayout(controller.Layout) is { } parking)
            {
                DrawGroundQuad(CityRoadPolygon.Rectangle(parking.SurfaceBounds), PublicPlaceLand);
                for (int bay = 0; bay <= RidgeParkingPlan.Capacity; bay++)
                {
                    Vector3 a = parking.Point((bay - 2f) * RidgeParkingPlan.BayWidth, -20.2f);
                    Vector3 b = parking.Point((bay - 2f) * RidgeParkingPlan.BayWidth, -14.4f);
                    DrawLine(projection.WorldToScreen(a), projection.WorldToScreen(b), 1f, GetPathColor(CityPathKind.ParkPath));
                }
            }
            foreach (DistrictParkingPlan site in DistrictParkingPlan.ForLayout(controller.Layout))
            {
                foreach (Rect surface in site.Surfaces)
                    DrawGroundQuad(CityRoadPolygon.Rectangle(surface), PublicPlaceLand);
                for (int bay = 0; bay <= DistrictParkingPlan.Capacity; bay++)
                {
                    float z = (bay - 2) * RidgeParkingPlan.BayWidth;
                    Vector3 a = site.Point(DistrictParkingPlan.ParkX - RidgeParkingPlan.BayLength * .5f, z);
                    Vector3 b = site.Point(DistrictParkingPlan.ParkX + RidgeParkingPlan.BayLength * .5f, z);
                    DrawLine(projection.WorldToScreen(a), projection.WorldToScreen(b), 1f, GetPathColor(CityPathKind.ParkPath));
                }
            }
            var pawnshopDescent = CityPawnshopDescentPlan.ForLayout(controller.Layout);
            if (pawnshopDescent.IsEnabled)
            {
                foreach (Vector2[] polygon in pawnshopDescent.SurfacePolygons)
                    DrawGroundQuad(polygon, PublicPlaceLand);
                foreach (var flight in pawnshopDescent.FlightsWorld)
                for (int step = 0; step <= flight.StepCount; step++)
                {
                    Vector3 center = flight.Start + flight.Direction * (step * flight.TreadDepth);
                    Vector3 side = flight.Right * (flight.Width * .5f);
                    DrawLine(projection.WorldToScreen(center - side), projection.WorldToScreen(center + side),
                        1f, GetPathColor(CityPathKind.ParkPath));
                }
            }
            if (CityPawnshopPlan.TryCreate(controller.Layout, out var pawnshop))
            {
                float pathPixels = CityPawnshopPlan.ApproachWidth * projection.ScreenRect.width /
                    (projection.MaximumX - projection.MinimumX);
                DrawLine(projection.WorldToScreen(pawnshop.ApproachPath[0]),
                    projection.WorldToScreen(pawnshop.DoorWorld), Mathf.Max(1f, pathPixels), PublicPlaceLand);
                Vector2 front = projection.WorldToScreen(pawnshop.Origin + pawnshop.DoorOutward * (CityPawnshopPlan.Depth * .5f));
                Vector2 back = projection.WorldToScreen(pawnshop.Origin - pawnshop.DoorOutward * (CityPawnshopPlan.Depth * .5f));
                float pixelsPerMetre = projection.ScreenRect.width / (projection.MaximumX - projection.MinimumX);
                DrawLine(front, back, CityPawnshopPlan.Width * pixelsPerMetre, ResidentialBuilding);
            }
            var loft = CityPigeonLoftPlan.ForLayout(controller.Layout);
            if (loft.IsEnabled)
            {
                DrawSolidRect(ProjectWorldRect(projection, loft.Bounds), ResidentialBuilding);
                var posts = loft.Courtyard.FencePosts;
                // The last and first posts flank the gate opening.
                for (int i = 1; i < posts.Count; i++)
                    DrawLine(projection.WorldToScreen(posts[i - 1]), projection.WorldToScreen(posts[i]),
                        1f, RetroUiTheme.Muted);
            }
            var glass = CityGlassReturnSitePlan.ForLayout(controller.Layout);
            if (glass.IsEnabled)
            {
                DrawGroundQuad(glass.Footprint, ResidentialBuilding);
                DrawGroundQuad(glass.YardFootprint, PublicPlaceLand);
            }
            if (RidgeRavinePlan.ForLayout(controller.Layout) is { } ruin)
                for (int i = 0; i < ruin.Outline.Length; i++)
                    DrawLine(Project(ruin.Outline[i]), Project(ruin.Outline[(i + 1) % ruin.Outline.Length]), 1.5f, ResidentialBuilding);
            if (RidgeCellarPlan.ForLayout(controller.Layout) is { } cellars)
            {
                foreach (var surface in cellars.WalkSurfaces)
                {
                    if (surface.Length == 4) DrawGroundQuad(surface, PublicPlaceLand);
                    else DrawBoundary(surface, PublicPlaceLand);
                }
                DrawBoundary(cellars.ShellOutline, ResidentialBuilding);
            }
            if (TheaterPlan.ForLayout(controller.Layout) is { } theater)
            {
                DrawSolidRect(ProjectWorldRect(projection, theater.Apron), PublicPlaceLand);
                DrawSolidRect(ProjectWorldRect(projection, theater.Footprint), IndustrialBuilding);
            }
            if (RidgeMotelPlan.ForLayout(controller.Layout) is { } motel)
            {
                DrawSolidRect(ProjectWorldRect(projection, motel.Court), PublicPlaceLand);
                DrawSolidRect(ProjectWorldRect(projection, motel.Shell), ResidentialBuilding);
                DrawSolidRect(ProjectWorldRect(projection, motel.Office), ResidentialBuilding);
                DrawSolidRect(ProjectWorldRect(projection, motel.Stair), PublicPlaceLand);
            }
            if (RidgeGaragePlan.ForLayout(controller.Layout) is { } garage)
            {
                DrawSolidRect(ProjectWorldRect(projection, garage.Apron), PublicPlaceLand);
                DrawSolidRect(ProjectWorldRect(projection, garage.UpperPath), PublicPlaceLand);
                DrawSolidRect(ProjectWorldRect(projection, garage.Stair), PublicPlaceLand);
                DrawSolidRect(ProjectWorldRect(projection, garage.Shell), ResidentialBuilding);
            }
            var cobbler = CityCobblerSitePlan.ForLayout(controller.Layout);
            if (cobbler.IsEnabled) DrawGroundQuad(cobbler.Footprint, ResidentialBuilding);
            void DrawGroundQuad(Vector2[] polygon, Color color)
            {
                // A thick centre line preserves the rotated rectangle, unlike its axis-aligned bounds.
                Vector2 a = Project((polygon[0] + polygon[1]) * .5f);
                Vector2 b = Project((polygon[2] + polygon[3]) * .5f);
                float width = Vector2.Distance(Project(polygon[0]), Project(polygon[1]));
                DrawLine(a, b, width, color);
                Vector2 Project(Vector2 point) => projection.WorldToScreen(new Vector3(point.x, 0f, point.y));
            }
            float metresToPixels = projection.ScreenRect.width / (projection.MaximumX - projection.MinimumX);
            float width = Mathf.Max(2f, metresToPixels * CityHillsideStreetRoute.RoadHalfWidth * 2f);
            foreach (CityHillsideStreetRoute route in CityHillsideStreetPlan.ForLayout(controller.Layout).Routes)
            {
                var path = route.Path.Vertices;
                for (int i = 1; i < path.Count; i++)
                {
                    Vector2 a = path[i - 1], b = path[i];
                    DrawLine(projection.WorldToScreen(new Vector3(a.x, 0f, a.y)),
                        projection.WorldToScreen(new Vector3(b.x, 0f, b.y)), width, GetPathColor(CityPathKind.Street));
                }
            }
            foreach (var link in quarter.Links)
            {
                var line = link.Centreline;
                for (int i = 1; i < line.Count; i++)
                    DrawLine(projection.WorldToScreen(line[i - 1]), projection.WorldToScreen(line[i]), width, GetPathColor(CityPathKind.Street));
            }
            foreach (var bridge in quarter.Bridges)
            {
                Rect deck = ProjectWorldRect(projection, bridge.DeckBounds);
                float parapet = bridge.Id == "summit" ? 2f : 1f;
                DrawSolidRect(deck, MouthBridge);
                DrawLine(new Vector2(deck.xMin, deck.yMin), new Vector2(deck.xMax, deck.yMin), parapet, RetroUiTheme.Ink);
                DrawLine(new Vector2(deck.xMin, deck.yMax), new Vector2(deck.xMax, deck.yMax), parapet, RetroUiTheme.Ink);
                Joint(bridge.WestBearingWorld.x);
                Joint(bridge.EastBearingWorld.x);

                void Joint(float x)
                {
                    float screenX = projection.WorldToScreen(new Vector3(x, 0f, bridge.DeckCenterWorld.z)).x;
                    DrawLine(new Vector2(screenX, deck.yMin), new Vector2(screenX, deck.yMax), 1f, MountainHatch);
                }
            }
            foreach (var walk in RidgeFootPlan.For(controller.Layout))
                foreach (var patch in walk.Paving) DrawGroundQuad(patch, PublicPlaceLand);
            foreach (var wall in CityHillsideAccessPlan.ForLayout(controller.Layout).PassageWalls)
                DrawSolidRect(ProjectWorldRect(projection, wall), GetDistrictColor(CityDistrictKind.Residential));
            foreach (CityHillsideShortcut stair in CityHillsideAccessPlan.ForLayout(controller.Layout).MappedStairs)
            {
                foreach (var patch in stair.WalkableBounds)
                    DrawSolidRect(ProjectWorldRect(projection, patch), PublicPlaceLand);
                foreach (var apron in stair.SideAprons)
                    DrawSolidRect(ProjectWorldRect(projection, apron.Bounds), PublicPlaceLand);
                foreach (var flight in stair.Flights)
                {
                    Vector3 side = Vector3.Cross(Vector3.up, flight.Direction) * (flight.Width * .5f);
                    for (int step = 0; step <= flight.StepCount; step++)
                    {
                        Vector3 mid = Vector3.Lerp(flight.Start, flight.End, step / (float)flight.StepCount);
                        DrawLine(projection.WorldToScreen(mid - side), projection.WorldToScreen(mid + side),
                            1f, GetPathColor(CityPathKind.ParkPath));
                    }
                }
            }

            Vector2 Project(Vector2 xz) => projection.WorldToScreen(new Vector3(xz.x, 0f, xz.y));
            void DrawBoundary(Vector2[] polygon, Color color)
            {
                for (int i = 0; i < polygon.Length; i++)
                    DrawLine(Project(polygon[i]), Project(polygon[(i + 1) % polygon.Length]), 1f, color);
            }
        }

        private void DrawTerraceCourts(MapProjection projection)
        {
            CityTerraceDistrictPlan terraces = CityTerraceDistrictPlan.ForLayout(controller.Layout);
            if (!terraces.IsEnabled) return;
            Color ink = GetDistrictColor(CityDistrictKind.Residential);
            DrawSolidRect(ProjectWorldRect(projection, terraces.EntryBounds), PublicPlaceLand);
            DrawSolidRect(ProjectWorldRect(projection, terraces.LowerPassBounds), PublicPlaceLand);
            if (terraces.HasCourtyardLink)
                DrawSolidRect(ProjectWorldRect(projection, terraces.CourtyardLinkRampBounds), PublicPlaceLand);
            for (int index = 0; index < terraces.Floors.Count; index++)
            {
                CityTerracePilotFloor floor = terraces.Floors[index];
                Rect bounds = floor.Bounds;
                Vector3 a = terraces.World(new Vector3(bounds.xMin, floor.Center.y, bounds.yMin));
                Vector3 b = terraces.World(new Vector3(bounds.xMax, floor.Center.y, bounds.yMax));
                Rect world = Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.z, b.z),
                    Mathf.Max(a.x, b.x), Mathf.Max(a.z, b.z));
                Rect screen = ProjectWorldRect(projection, world);
                DrawSolidRect(screen, PublicPlaceLand);
                RetroUiTheme.StrokeRect(screen, 1f, ink);
            }
            Rect hall = ProjectWorldRect(projection, terraces.CityHall.Footprint);
            RetroUiTheme.StrokeRect(ProjectWorldRect(projection, terraces.CityHall.ClockWing), 1.6f, ink);
            RetroUiTheme.StrokeRect(hall, 1.6f, ink);
            Rect crossing = terraces.BridgeWorldBounds;
            for (int dash = 0; dash < 3; dash++)
            {
                float first = Mathf.Lerp(crossing.xMin, crossing.xMax, dash / 3f);
                float last = Mathf.Lerp(crossing.xMin, crossing.xMax, (dash + .55f) / 3f);
                DrawLine(projection.WorldToScreen(new Vector3(first, 0f, crossing.center.y)),
                    projection.WorldToScreen(new Vector3(last, 0f, crossing.center.y)), 1f, ink);
            }
            for (int index = 0; index < terraces.Flights.Count; index++)
            {
                CityExteriorStairFlightDescriptor flight = terraces.Flights[index];
                Vector3 side = flight.Right * (flight.Width * .5f);
                DrawLine(projection.WorldToScreen(terraces.World(flight.Start - side)),
                    projection.WorldToScreen(terraces.World(flight.End - side)), 1f, ink);
                DrawLine(projection.WorldToScreen(terraces.World(flight.Start + side)),
                    projection.WorldToScreen(terraces.World(flight.End + side)), 1f, ink);
                for (int step = 0; step <= flight.StepCount; step++)
                {
                    Vector3 at = Vector3.Lerp(flight.Start, flight.End, step / (float)flight.StepCount);
                    DrawLine(projection.WorldToScreen(terraces.World(at - side)),
                        projection.WorldToScreen(terraces.World(at + side)), 1f, ink);
                }
            }
        }

        private void DrawRiverBridges(MapProjection projection)
        {
            CityRiverPlan river = controller.Layout.River;
            if (!river.IsEnabled)
            {
                return;
            }

            float worldWidth =
                projection.MaximumX - projection.MinimumX;
            float streetWidth = Mathf.Clamp(
                Mathf.Round(
                    controller.Layout.RoadWidth /
                    Mathf.Max(0.01f, worldWidth) *
                    projection.ScreenRect.width),
                2f,
                8f);
            for (int index = 0; index < river.Bridges.Count; index++)
            {
                CityRiverBridgeDescriptor bridge = river.Bridges[index];
                Rect bounds = bridge.DeckBounds;
                Vector2 west = projection.WorldToScreen(
                    new Vector3(bounds.xMin, 0f, bounds.center.y));
                Vector2 east = projection.WorldToScreen(
                    new Vector3(bounds.xMax, 0f, bounds.center.y));
                float width = GetRiverBridgeMapWidth(
                    bridge.Definition,
                    streetWidth);
                DrawLine(
                    west,
                    east,
                    width + 2f,
                    RetroUiTheme.Ink);
                DrawLine(
                    west,
                    east,
                    width,
                    GetRiverBridgeMapColor(bridge.Definition.Style));

                if (bridge.Definition.Style ==
                    CityBridgeStyle.TimberPark)
                {
                    DrawTimberBridgePlanks(west, east, width);
                }
            }
        }

        private void DrawTimberBridgePlanks(
            Vector2 west,
            Vector2 east,
            float width)
        {
            Vector2 across = east - west;
            Vector2 normal = new Vector2(-across.y, across.x).normalized;
            for (int index = 1; index <= 4; index++)
            {
                Vector2 center = Vector2.Lerp(
                    west,
                    east,
                    index / 5f);
                DrawLine(
                    center - normal * width * 0.36f,
                    center + normal * width * 0.36f,
                    1f,
                    RetroUiTheme.WithAlpha(RetroUiTheme.Ink, 0.72f));
            }
        }

        /// <summary>
        /// Draws what each precinct is made of, and registers its name as
        /// the background hover layer. Nothing here prints text: an area
        /// says what it is by how it is drawn, and gives its name only to
        /// a pointer resting on it.
        /// </summary>
        private void DrawAreaGrounds(MapProjection projection, bool drawGeometry = true)
        {
            IReadOnlyList<CityMapAreaRegion> regions =
                controller.AreaRegions;
            for (int index = 0; index < regions.Count; index++)
            {
                CityMapAreaRegion region = regions[index];
                RegisterAreaHoverTargets(projection, region);
                if (region.IsUrban || !drawGeometry)
                {
                    continue;
                }

                DrawAreaTexture(projection, region);
            }
        }

        private void RegisterAreaHoverTargets(
            MapProjection projection,
            CityMapAreaRegion region)
        {
            string label = LocalizationService.Get(
                region.LocalizationKey);
            RegisterAreaHoverTargets(projection, region.LandBounds, label);
            RegisterAreaHoverTargets(projection, region.WaterBounds, label);
        }

        private void RegisterAreaHoverTargets(
            MapProjection projection,
            IReadOnlyList<Rect> bounds,
            string label)
        {
            for (int index = 0; index < bounds.Count; index++)
            {
                Rect cell = ProjectWorldRect(projection, bounds[index]);
                RegisterHoverTarget(
                    cell,
                    cell.center,
                    label,
                    AreaHoverPriority);
            }
        }

        /// <summary>
        /// The motif that tells one open precinct from another once the
        /// permanent labels are gone: grave crosses for the cemetery, a
        /// Latin cross for the Catholic church, sand for the beach and
        /// drying lines for a yard.
        /// </summary>
        private void DrawAreaTexture(
            MapProjection projection,
            CityMapAreaRegion region)
        {
            if (region.Feature == CityAreaFeatureKind.Church)
            {
                DrawLatinChurchCross(projection, region.LandBounds);
                return;
            }

            for (int index = 0;
                 index < region.LandBounds.Count;
                 index++)
            {
                Rect cell = ProjectWorldRect(
                    projection,
                    region.LandBounds[index]);
                if (cell.width < 6f || cell.height < 6f)
                {
                    continue;
                }

                switch (region.Feature)
                {
                    case CityAreaFeatureKind.Cemetery:
                        DrawCemeteryGraves(cell);
                        break;
                    case CityAreaFeatureKind.NorthWaterfront:
                        DrawBeachSand(cell);
                        break;
                    case CityAreaFeatureKind.Yard:
                        DrawYardLines(cell);
                        break;
                }
            }
        }

        /// <summary>
        /// One conventional Latin cross identifies the Catholic church as
        /// a precinct landmark without repeating a glyph in every cell.
        /// </summary>
        private void DrawLatinChurchCross(
            MapProjection projection,
            IReadOnlyList<Rect> landBounds)
        {
            if (landBounds.Count == 0)
            {
                return;
            }

            Rect markerBounds = ProjectWorldRect(
                projection,
                landBounds[0]);
            for (int index = 1; index < landBounds.Count; index++)
            {
                Rect cell = ProjectWorldRect(projection, landBounds[index]);
                markerBounds = Rect.MinMaxRect(
                    Mathf.Min(markerBounds.xMin, cell.xMin),
                    Mathf.Min(markerBounds.yMin, cell.yMin),
                    Mathf.Max(markerBounds.xMax, cell.xMax),
                    Mathf.Max(markerBounds.yMax, cell.yMax));
            }

            Vector2 center = markerBounds.center;
            float height = Mathf.Clamp(
                markerBounds.height * 0.52f,
                13f,
                25f);
            float stemWidth = Mathf.Max(2f, height * 0.10f);
            DrawSolidRect(
                new Rect(
                    center.x - stemWidth * 0.5f,
                    center.y - height * 0.5f,
                    stemWidth,
                    height),
                ChurchMarker);
            DrawSolidRect(
                new Rect(
                    center.x - height * 0.32f,
                    center.y - height * 0.20f,
                    height * 0.64f,
                    stemWidth),
                ChurchMarker);
        }

        private void DrawCemeteryGraves(Rect cell)
        {
            const int columns = 3;
            const int rows = 3;
            float stemHeight = Mathf.Min(
                4f,
                Mathf.Max(2f, cell.height / (rows * 2.4f)));
            for (int column = 0; column < columns; column++)
            {
                float x = Mathf.Round(
                    cell.x + cell.width * (column + 0.5f) / columns);
                for (int row = 0; row < rows; row++)
                {
                    float y = Mathf.Round(
                        cell.y + cell.height * (row + 0.5f) / rows);
                    DrawSolidRect(
                        new Rect(x, y - stemHeight * 0.5f, 1f, stemHeight),
                        CemeteryMarker);
                    DrawSolidRect(
                        new Rect(
                            x - 1f,
                            y - stemHeight * 0.5f + 1f,
                            3f,
                            1f),
                        CemeteryMarker);
                }
            }
        }

        private void DrawBeachSand(Rect cell)
        {
            for (int index = 0; index < 4; index++)
            {
                float x = Mathf.Round(
                    cell.x + cell.width * (index + 0.5f) / 4f);
                float y = Mathf.Round(
                    cell.y + cell.height * (index % 2 == 0 ? 0.34f : 0.66f));
                DrawSolidRect(new Rect(x, y, 2f, 1f), BeachSand);
            }
        }

        private void DrawYardLines(Rect cell)
        {
            float inset = Mathf.Min(3f, cell.width * 0.2f);
            for (int index = 0; index < 2; index++)
            {
                float y = Mathf.Round(
                    cell.y + cell.height * (index + 1f) / 3f);
                DrawSolidRect(
                    new Rect(
                        cell.x + inset,
                        y,
                        Mathf.Max(1f, cell.width - inset * 2f),
                        1f),
                    YardTexture);
            }
        }

        /// <summary>
        /// The edge of every non-urban precinct, plus the street openings
        /// that are the only way into it.
        /// </summary>
        private void DrawAreaOutlines(MapProjection projection)
        {
            IReadOnlyList<CityMapAreaRegion> regions =
                controller.AreaRegions;
            for (int index = 0; index < regions.Count; index++)
            {
                CityMapAreaRegion region = regions[index];
                if (region.IsUrban)
                {
                    continue;
                }

                Color outline = RetroUiTheme.WithAlpha(
                    Brighten(
                        ResolveAreaRegionMapColor(region.Feature),
                        0.42f),
                    0.92f);
                for (int edge = 0;
                     edge < region.Outline.Count;
                     edge++)
                {
                    CityMapAreaEdge segment = region.Outline[edge];
                    DrawLine(
                        projection.WorldToScreen(
                            new Vector3(segment.Start.x, 0f, segment.Start.y)),
                        projection.WorldToScreen(
                            new Vector3(segment.End.x, 0f, segment.End.y)),
                        1f,
                        outline);
                }

                for (int gate = 0; gate < region.Gates.Count; gate++)
                {
                    DrawAreaGate(projection, region.Gates[gate]);
                }

                for (int passage = 0;
                     passage < region.InternalPassages.Count;
                     passage++)
                {
                    DrawAreaGate(
                        projection,
                        region.InternalPassages[passage]);
                }
            }
        }

        private void DrawAreaGate(
            MapProjection projection,
            Rect approach)
        {
            Rect gate = ProjectWorldRect(projection, approach);
            bool horizontal = gate.width >= gate.height;
            Vector2 start = horizontal
                ? new Vector2(gate.xMin, gate.center.y)
                : new Vector2(gate.center.x, gate.yMin);
            Vector2 end = horizontal
                ? new Vector2(gate.xMax, gate.center.y)
                : new Vector2(gate.center.x, gate.yMax);
            DrawLine(start, end, 3f, RetroUiTheme.Ink);
            DrawLine(start, end, 1f, AreaGate);
        }

        /// <summary>
        /// The seacoast's anchors, straight from the coast plan: the
        /// mol, the boat station's sea pier and hut, the mouth
        /// footbridge, the sea wall line, the rotten pile row and the
        /// stranded barge. Projected part unions over an ink backing,
        /// so the map and the world cannot disagree. The lighthouse
        /// island stands past the chart's north edge, so its dot pins
        /// to the border at the island's true easting — off the map,
        /// the way it is off the shore.
        /// </summary>
        private void DrawSeacoastLandmarks(MapProjection projection, bool drawGeometry = true)
        {
            CitySeacoastPlan coast = controller.SeacoastPlan;
            if (coast == null)
            {
                return;
            }

            if (!drawGeometry)
            {
                DrawSeacoastLighthouseMarker(projection, coast);
                if (TryProjectSeacoastParts(projection, coast, CitySeacoastPartKind.Hut, out Rect hutBounds))
                    RegisterHoverTarget(Expand(hutBounds, 4f), hutBounds.center,
                        LocalizationService.Get("map.seacoast.boat_station"), LandmarkHoverPriority);
                return;
            }

            if (coast.Port != null)
            {
                foreach (Rect footprint in new[] { coast.Port.QuayBounds, coast.Port.BreakwaterBounds,
                    coast.Port.BreakwaterHeadBounds, coast.Port.WarehouseBounds })
                {
                    Rect projected = ProjectWorldRect(projection, footprint);
                    DrawSolidRect(Expand(projected, 1f), RetroUiTheme.Ink);
                    DrawSolidRect(projected, MolConcrete);
                }
            }

            if (TryProjectSeacoastParts(
                    projection,
                    coast,
                    CitySeacoastPartKind.EsplanadeParapet,
                    out Rect seaWall))
            {
                DrawSolidRect(seaWall, MolConcrete);
            }

            if (TryProjectSeacoastParts(
                    projection,
                    coast,
                    CitySeacoastPartKind.FootbridgeDeck,
                    out Rect footbridge))
            {
                DrawSolidRect(Expand(footbridge, 1f), RetroUiTheme.Ink);
                DrawSolidRect(footbridge, PierTimber);
            }

            if (TryProjectSeacoastParts(
                    projection,
                    coast,
                    CitySeacoastPartKind.MolDeck,
                    out Rect mol))
            {
                DrawSolidRect(Expand(mol, 1f), RetroUiTheme.Ink);
                DrawSolidRect(mol, MolConcrete);
            }

            DrawSeacoastLighthouseMarker(projection, coast);

            for (int index = 0; index < coast.Parts.Count; index++)
            {
                CitySeacoastPartDescriptor part = coast.Parts[index];
                if (part.Kind != CitySeacoastPartKind.RottenPile)
                {
                    continue;
                }

                Vector2 pile = projection.WorldToScreen(new Vector3(
                    part.Center.x,
                    0f,
                    part.Center.z));
                DrawSolidRect(
                    new Rect(pile.x - 1f, pile.y - 1f, 2f, 2f),
                    RetroUiTheme.Ink);
            }

            if (TryProjectSeacoastParts(
                    projection,
                    coast,
                    CitySeacoastPartKind.Barge,
                    out Rect barge))
            {
                DrawSolidRect(Expand(barge, 1f), RetroUiTheme.Ink);
                DrawSolidRect(barge, BargeRust);
            }

            if (TryProjectSeacoastParts(
                    projection,
                    coast,
                    CitySeacoastPartKind.PierDeck,
                    out Rect pier))
            {
                DrawSolidRect(Expand(pier, 1f), RetroUiTheme.Ink);
                DrawSolidRect(pier, PierTimber);
            }

            if (!TryProjectSeacoastParts(
                    projection,
                    coast,
                    CitySeacoastPartKind.Hut,
                    out Rect hut))
            {
                return;
            }

            Rect marker = Expand(hut, 1f);
            DrawSolidRect(marker, RetroUiTheme.Ink);
            DrawSolidRect(hut, BoatHut);
            RegisterHoverTarget(
                Expand(marker, 3f),
                marker.center,
                LocalizationService.Get("map.seacoast.boat_station"),
                LandmarkHoverPriority);
        }

        private void DrawSeacoastLighthouseMarker(MapProjection projection, CitySeacoastPlan coast)
        {
            if (!CityLighthouseIslandPlanner.TryResolveLanternPosition(coast, out Vector3 lantern)) return;
            // The off-shore island stays on the north chart edge at its
            // real easting through the shared normalized projection.
            Vector2 island = projection.WorldToScreen(new Vector3(lantern.x, 0f, lantern.z));
            DrawSolidRect(new Rect(island.x - 2f, island.y - 2f, 4f, 4f), RetroUiTheme.Ink);
            DrawSolidRect(new Rect(island.x - 1f, island.y - 1f, 2f, 2f), LighthouseLight);
        }

        private static bool TryProjectSeacoastParts(
            MapProjection projection,
            CitySeacoastPlan coast,
            CitySeacoastPartKind kind,
            out Rect screenRect)
        {
            float minimumX = float.PositiveInfinity;
            float maximumX = float.NegativeInfinity;
            float minimumZ = float.PositiveInfinity;
            float maximumZ = float.NegativeInfinity;
            for (int index = 0; index < coast.Parts.Count; index++)
            {
                CitySeacoastPartDescriptor part = coast.Parts[index];
                if (part.Kind != kind)
                {
                    continue;
                }

                Vector3 extents = part.Rotation * part.Size;
                float halfX = Mathf.Abs(extents.x) * 0.5f;
                float halfZ = Mathf.Abs(extents.z) * 0.5f;
                minimumX = Mathf.Min(minimumX, part.Center.x - halfX);
                maximumX = Mathf.Max(maximumX, part.Center.x + halfX);
                minimumZ = Mathf.Min(minimumZ, part.Center.z - halfZ);
                maximumZ = Mathf.Max(maximumZ, part.Center.z + halfZ);
            }

            if (minimumX > maximumX || minimumZ > maximumZ)
            {
                screenRect = default;
                return false;
            }

            Rect projected = ProjectWorldRect(
                projection,
                Rect.MinMaxRect(minimumX, minimumZ, maximumX, maximumZ));
            screenRect = new Rect(
                projected.x,
                projected.y,
                Mathf.Max(2f, projected.width),
                Mathf.Max(2f, projected.height));
            return true;
        }

        private static Rect Expand(Rect rectangle, float amount)
        {
            return new Rect(
                rectangle.x - amount,
                rectangle.y - amount,
                rectangle.width + amount * 2f,
                rectangle.height + amount * 2f);
        }

        private static Color Brighten(Color color, float amount)
        {
            return new Color(
                Mathf.Lerp(color.r, 1f, amount),
                Mathf.Lerp(color.g, 1f, amount),
                Mathf.Lerp(color.b, 1f, amount),
                color.a);
        }

        private void DrawBusRoute(MapProjection projection)
        {
            var overlay = controller.BusOverlay;
            for (int index = 0; index < overlay.Lines.Count; index++)
            {
                CityMapBusLine line = overlay.Lines[index];
                Color color = BusRouteColor(line.Number);
                DrawBusRoutePass(projection, line.Points, 4f, RetroUiTheme.Ink);
                DrawBusRoutePass(projection, line.Points, 2f, color);
                float untilArrow = 46f;
                for (int sample = 1; sample < line.Points.Count; sample++)
                {
                    Vector2 start = projection.WorldToScreen(line.Points[sample - 1]);
                    Vector2 delta = projection.WorldToScreen(line.Points[sample]) - start;
                    float distance = delta.magnitude;
                    while (untilArrow <= distance)
                    {
                        Vector2 heading = delta / distance;
                        Vector2 tip = start + heading * untilArrow;
                        Vector2 side = new Vector2(-heading.y, heading.x) * 2.5f;
                        DrawLine(tip - heading * 5f + side, tip, 2f, color);
                        DrawLine(tip - heading * 5f - side, tip, 2f, color);
                        untilArrow += 108f;
                    }
                    untilArrow -= distance;
                }
            }
            foreach (var walk in overlay.TransferWalks)
            {
                float phase = 0f;
                for (int i = 1; i < walk.Count; i++)
                {
                    Vector2 start = projection.WorldToScreen(walk[i - 1]);
                    Vector2 delta = projection.WorldToScreen(walk[i]) - start;
                    float length = delta.magnitude;
                    if (length < .001f) continue;
                    Vector2 heading = delta / length;
                    for (float at = -phase; at < length; at += 7f)
                        if (at + 3f > 0f) DrawLine(start + heading * Mathf.Max(0f, at),
                            start + heading * Mathf.Min(at + 3f, length), 2f, RetroUiTheme.Text);
                    phase = Mathf.Repeat(phase + length, 7f);
                }
            }
        }

        private void DrawBusRoutePass(
            MapProjection projection,
            IReadOnlyList<Vector3> points,
            float width,
            Color color)
        {
            for (int index = 1; index < points.Count; index++)
            {
                DrawLine(
                    projection.WorldToScreen(points[index - 1]),
                    projection.WorldToScreen(points[index]),
                    width,
                    color);
            }
        }

        private void DrawBusStops(MapProjection projection)
        {
            IReadOnlyList<CityMapBusStopMarker> stops =
                controller.BusOverlay.Stops;
            for (int index = 0; index < stops.Count; index++)
            {
                CityMapBusStopMarker stop = stops[index];
                Vector2 position = projection.WorldToScreen(
                    stop.WorldPosition);
                Rect marker = CreateCenteredRect(position, stop.MarkerSize.x, stop.MarkerSize.y);
                RegisterHoverTarget(marker, position, controller.GetBusStopLabel(index), BusStopHoverPriority);
                DrawBusStopMarker(marker, stop.Label.MarkerText, stop.RouteNumber, stop.TransferNumber, stop.SharedPlatform);
            }
        }

        private string GetNumberLabel(int value)
        {
            if (value < 0)
            {
                return value.ToString();
            }

            if (numberLabelCache == null ||
                numberLabelCache.Length <= value)
            {
                System.Array.Resize(
                    ref numberLabelCache,
                    Mathf.Max(16, value + 1));
            }

            return numberLabelCache[value] ??= value.ToString();
        }

        private void DrawBusStopMarker(Rect marker, string text, int number, int transferNumber, bool shared)
        {
            DrawSolidRect(marker, RetroUiTheme.Ink);
            Rect inside = Expand(marker, -1f);
            DrawSolidRect(inside, BusRouteColor(number));
            if (transferNumber > 0)
            {
                Rect stripe = shared
                    ? new Rect(inside.x, inside.center.y, inside.width, inside.height * .5f)
                    : new Rect(inside.xMax - 2f, inside.y, 2f, inside.height);
                DrawSolidRect(stripe, BusRouteColor(transferNumber));
            }
            if (!string.IsNullOrEmpty(text)) GUI.Label(marker, text, busCodeStyle);
        }

        private void DrawBusLegend()
        {
            CityMapBusOverlay overlay = controller.BusOverlay;
            if (overlay.IsEmpty)
            {
                return;
            }

            Rect legend = CreateBusLegendRect(mapLineClipRect, overlay.Stops.Count > 0, overlay.Lines.Count);
            hoverBlockRect = new Rect(
                legend.position + hoverCoordinateOffset,
                legend.size);
            DrawSolidRect(
                legend,
                RetroUiTheme.WithAlpha(RetroUiTheme.MapGround, 0.9f));
            RetroUiTheme.StrokeRect(
                legend,
                1f,
                RetroUiTheme.BorderMuted);

            for (int index = 0; index < overlay.Lines.Count; index++)
            {
                int number = overlay.Lines[index].Number;
                float y = legend.y + 9f + 15f * index;
                DrawLine(new Vector2(legend.x + 7f, y), new Vector2(legend.x + 25f, y), 3f, BusRouteColor(number));
                string numberLabel = number == 3 ? "03" : number == 2 ? "02" : "01";
                string key = overlay.Lines.Count == 1 ? "map.bus.route" :
                    number == 3 ? "map.bus.line.hills" : number == 2 ? "map.bus.line.east" : "map.bus.line.west";
                string title = LocalizationService.Get(key);
                GUI.Label(new Rect(legend.x + 31f, y - 7f, legend.width - 32f, 14f),
                    title == key ? numberLabel : title, pointOfInterestItemStyle);
            }
            if (overlay.Stops.Count == 0) return;
            float stopY = legend.y + 9f + 15f * overlay.Lines.Count;
            DrawBusStopMarker(CreateCenteredRect(new Vector2(legend.x + 16f, stopY), 15f, 11f),
                string.Empty, 1, overlay.Lines.Count > 1 ? 3 : 0, true);
            string stopKey = overlay.Lines.Count > 1 ? "map.bus.transfer.legend" : "map.bus.stop_legend";
            string stopLabel = LocalizationService.Get(stopKey);
            GUI.Label(new Rect(legend.x + 31f, stopY - 7f, legend.width - 32f, 14f),
                stopLabel == stopKey ? "01 ↔ 03" : stopLabel, pointOfInterestItemStyle);
        }

        internal static Rect CreateBusLegendRect(
            Rect visibleMapRect,
            bool includeStop, int lineCount = 1)
        {
            const float margin = 5f;
            float width = Mathf.Min(
                132f,
                Mathf.Max(1f, visibleMapRect.width - margin * 2f));
            float requestedHeight = 3f + 15f * (lineCount + (includeStop ? 1 : 0));
            float height = Mathf.Min(
                requestedHeight,
                Mathf.Max(1f, visibleMapRect.height - margin * 2f));
            return RetroUiTheme.SnapRect(new Rect(
                visibleMapRect.x + margin,
                visibleMapRect.y + margin,
                width,
                height));
        }

        private void DrawBars(MapProjection projection)
        {
            for (int index = 0; index < controller.Bars.Count; index++)
            {
                BuildingLot bar = controller.Bars[index];
                Vector2 position =
                    projection.WorldToScreen(bar.ReturnPosition);
                int mapObjectIndex =
                    controller.GetBarMapObjectIndex(index);
                bool focused = controller.DebugTeleportEnabled &&
                               mapObjectIndex ==
                               controller.SelectedMapObjectIndex;
                const float markerSize = 17f;
                Rect marker = new Rect(
                    position.x - markerSize * 0.5f,
                    position.y - markerSize * 0.5f,
                    markerSize,
                    markerSize);
                RegisterHoverTarget(
                    marker,
                    position,
                    controller.GetBarLabel(index),
                    BarHoverPriority);

                if (focused)
                {
                    DrawSolidRect(
                        new Rect(
                            marker.x - 2f,
                            marker.y - 2f,
                            marker.width + 4f,
                            marker.height + 4f),
                        RetroUiTheme.Text);
                }

                DrawSolidRect(marker, BarMarker);

                Color previousContentColor = GUI.contentColor;
                GUI.contentColor = RetroUiTheme.ToGuiColor(RetroUiTheme.Text);
                string markerLabel = GetNumberLabel(index + 1);
                // A bar is a place on the chart, not a control: only the
                // debug teleport mode makes its marker pick a destination.
                if (controller.DebugTeleportEnabled &&
                    !controller.MapPointInspectionEnabled)
                {
                    if (RetroUiInput.Button(marker, markerLabel, markerButtonStyle))
                    {
                        controller.QueueSelectMapObject(mapObjectIndex);
                    }
                }
                else
                {
                    GUI.Label(marker, markerLabel, markerButtonStyle);
                }

                GUI.contentColor = previousContentColor;
            }
        }

        private void DrawPointsOfInterest(MapProjection projection, bool drawGround = true)
        {
            IReadOnlyList<CityMapPointOfInterest> pointsOfInterest =
                controller.PointsOfInterest;
            for (int index = 0; index < pointsOfInterest.Count; index++)
            {
                CityMapPointOfInterest pointOfInterest =
                    pointsOfInterest[index];
                Color districtColor =
                    GetDistrictColor(pointOfInterest.District);
                if (drawGround && pointOfInterest.HasFootprint &&
                    pointOfInterest.Kind != CityMapPointOfInterestKind.RidgeKiosk &&
                    pointOfInterest.Kind != CityMapPointOfInterestKind.Pawnshop &&
                    pointOfInterest.Kind != CityMapPointOfInterestKind.PigeonLoft &&
                    pointOfInterest.Kind != CityMapPointOfInterestKind.RavineHouse &&
                    pointOfInterest.Kind != CityMapPointOfInterestKind.RidgeCellars &&
                    pointOfInterest.Kind != CityMapPointOfInterestKind.CityHall &&
                    pointOfInterest.Kind != CityMapPointOfInterestKind.Theater &&
                    pointOfInterest.Kind != CityMapPointOfInterestKind.RidgeMotel &&
                    pointOfInterest.Kind != CityMapPointOfInterestKind.GlassReturn &&
                    pointOfInterest.Kind != CityMapPointOfInterestKind.Cobbler &&
                    pointOfInterest.Kind != CityMapPointOfInterestKind.Parking &&
                    pointOfInterest.Kind != CityMapPointOfInterestKind.UpperCourtBridge &&
                    pointOfInterest.Kind != CityMapPointOfInterestKind.UpperSummitBridge)
                {
                    // A place squeezed between two ordinary lots: their
                    // drawn rects follow lot.Size and overrun the built
                    // facades, so the place paints its own open ground
                    // the way a public lot does.
                    Rect ground = ProjectWorldRect(
                        projection,
                        pointOfInterest.Footprint);
                    if (pointOfInterest.Kind == CityMapPointOfInterestKind.Engraver)
                        DrawSolidRect(ground, ResidentialBuilding);
                    else
                    {
                        DrawSolidRect(ground, PublicPlaceLand);
                        DrawOpenPublicPlaceLot(ground, districtColor);
                    }
                }

                Vector2 position = projection.WorldToScreen(
                    pointOfInterest.WorldPosition);
                DrawPointOfInterestMarker(
                    pointOfInterest.Kind,
                    position,
                    districtColor,
                    6f,
                    4f,
                    2f);
                RegisterHoverTarget(
                    CreateCenteredRect(position, 17f, 17f),
                    position,
                    controller.GetPointOfInterestLabel(index),
                    PointOfInterestHoverPriority);
            }
        }

        private void DrawSupermarket(MapProjection projection)
        {
            BuildingLot supermarket = controller.Supermarket;
            if (supermarket == null)
            {
                return;
            }

            Vector2 position =
                projection.WorldToScreen(supermarket.Center);
            Rect hitbox = CreateCenteredRect(position, 19f, 19f);
            RegisterHoverTarget(
                hitbox,
                position,
                controller.GetSupermarketLabel(),
                LandmarkHoverPriority);

            Rect bagBody = new Rect(
                position.x - 6f,
                position.y - 3f,
                12f,
                11f);
            DrawSolidRect(
                new Rect(
                    bagBody.x - 2f,
                    bagBody.y - 2f,
                    bagBody.width + 4f,
                    bagBody.height + 4f),
                RetroUiTheme.Ink);
            DrawSolidRect(bagBody, Supermarket);
            DrawLine(
                new Vector2(position.x - 4f, bagBody.y),
                new Vector2(position.x - 4f, position.y - 7f),
                2f,
                Supermarket);
            DrawLine(
                new Vector2(position.x - 4f, position.y - 7f),
                new Vector2(position.x + 4f, position.y - 7f),
                2f,
                Supermarket);
            DrawLine(
                new Vector2(position.x + 4f, position.y - 7f),
                new Vector2(position.x + 4f, bagBody.y),
                2f,
                Supermarket);
            DrawSolidRect(
                new Rect(position.x - 1f, position.y, 2f, 5f),
                RetroUiTheme.Ink);
        }

        private void DrawPlayer(MapProjection projection)
        {
            if (!controller.ShouldDrawPlayerOnSelectedArea)
            {
                return;
            }

            Vector2 position =
                projection.WorldToScreen(controller.PlayerWorldPosition);
            Vector3 forward = controller.PlayerForward;
            Vector2 screenForward = new Vector2(forward.x, -forward.z);
            if (screenForward.sqrMagnitude < 0.001f)
            {
                screenForward = Vector2.up;
            }

            screenForward.Normalize();
            // One solid arrowhead standing on the player's own position
            // and pointing where they face, outlined so it survives over
            // pale ground, with a notched tail to make its heading clear.
            const float ahead = 15f;
            const float behind = 9f;
            const float halfBase = 9f;
            Vector2 tip = position + screenForward * ahead;
            Vector2 tail = position - screenForward * behind;
            FillArrowhead(
                tip + screenForward * 2f,
                tail - screenForward * 2f,
                halfBase + 2.5f,
                IsUsingIllustratedVillageMap ? AlpineVillageBrochureInk : RetroUiTheme.Ink);
            FillArrowhead(tip, tail, halfBase, Player);
            // A dark notch separates the long nose from the broad tail.
            FillArrowhead(position - screenForward * 2f, tail + screenForward,
                3.5f, RetroUiTheme.Ink);
            RegisterHoverTarget(
                CreateCenteredRect(position, 17f, 17f),
                position,
                LocalizationService.Get("map.player"),
                PlayerHoverPriority);
        }

        /// <summary>
        /// Fills the triangle from <paramref name="tip"/> back to the base
        /// centred on <paramref name="tail"/>. IMGUI draws rectangles, so
        /// the triangle is laid down as rows that widen towards the base.
        /// </summary>
        private void FillArrowhead(
            Vector2 tip,
            Vector2 tail,
            float halfBase,
            Color color)
        {
            Vector2 axis = tail - tip;
            float length = axis.magnitude;
            if (length <= 0.01f)
            {
                return;
            }

            Vector2 direction = axis / length;
            Vector2 side = new Vector2(-direction.y, direction.x);
            int rows = Mathf.Clamp(Mathf.CeilToInt(length), 3, 24);
            float step = length / rows;
            for (int index = 0; index < rows; index++)
            {
                float across = (index + 0.5f) / rows;
                Vector2 center = tip + direction * (length * across);
                float half = Mathf.Max(0.5f, halfBase * across);
                DrawLine(
                    center - side * half,
                    center + side * half,
                    step + 1f,
                    color);
            }
        }

        private void DrawPlayerHome(MapProjection projection)
        {
            BuildingLot home = controller.PlayerHome;
            if (home == null)
            {
                return;
            }

            Vector2 position =
                projection.WorldToScreen(home.Center);
            const float bodyWidth = 13f;
            const float bodyHeight = 10f;
            Rect body = new Rect(
                position.x - bodyWidth * 0.5f,
                position.y - 2f,
                bodyWidth,
                bodyHeight);
            RegisterHoverTarget(
                Rect.MinMaxRect(
                    body.xMin - 2f,
                    body.yMin - 6f,
                    body.xMax + 2f,
                    body.yMax),
                position,
                LocalizationService.Get("map.home"),
                LandmarkHoverPriority);
            DrawSolidRect(body, PlayerHome);
            Vector2 roofLeft =
                new Vector2(body.x - 2f, body.y + 1f);
            Vector2 roofPeak =
                new Vector2(position.x, body.y - 6f);
            Vector2 roofRight =
                new Vector2(body.xMax + 2f, body.y + 1f);
            DrawLine(
                roofLeft,
                roofPeak,
                3f,
                PlayerHome);
            DrawLine(
                roofPeak,
                roofRight,
                3f,
                PlayerHome);
            DrawSolidRect(
                new Rect(
                    position.x - 1.5f,
                    body.yMax - 5f,
                    3f,
                    5f),
                RetroUiTheme.Ink);
        }

        private void RegisterHoverTarget(
            Rect hitbox,
            Vector2 anchor,
            string label,
            int priority,
            int mapPointIndex = -1)
        {
            if (string.IsNullOrWhiteSpace(label))
            {
                return;
            }

            Rect globalHitbox = new Rect(
                hitbox.position + hoverCoordinateOffset,
                hitbox.size);
            Rect clippedHitbox = Intersect(
                globalHitbox,
                hoverClipRect);
            if (clippedHitbox.width <= 0f ||
                clippedHitbox.height <= 0f)
            {
                return;
            }

            hoverTargets.Add(
                new MapHoverTarget(
                    clippedHitbox,
                    anchor + hoverCoordinateOffset,
                    label,
                    priority,
                    mapPointIndex));
        }

        private static Rect Intersect(Rect left, Rect right)
        {
            float xMin = Mathf.Max(left.xMin, right.xMin);
            float yMin = Mathf.Max(left.yMin, right.yMin);
            float xMax = Mathf.Min(left.xMax, right.xMax);
            float yMax = Mathf.Min(left.yMax, right.yMax);
            return Rect.MinMaxRect(
                xMin,
                yMin,
                Mathf.Max(xMin, xMax),
                Mathf.Max(yMin, yMax));
        }

        private void DrawHoverTooltip(
            Rect mapBounds,
            Vector2 logicalPointer)
        {
            if (!controller.MapPointInspectionEnabled || hoverBlockRect.Contains(logicalPointer))
            {
                return;
            }

            // Place names belong only to the right-list selection. XYZ
            // keeps its observational coordinate hover without a second name.
            string label = ResolveHoveredTeleportSquareLabel(logicalPointer);

            if (string.IsNullOrEmpty(label))
            {
                return;
            }

            tooltipContent.text = label;
            GUIContent content = tooltipContent;
            float maximumTextWidth = Mathf.Max(
                48f,
                Mathf.Min(176f, mapBounds.width - 20f));
            float naturalTextWidth =
                tooltipStyle.CalcSize(content).x;
            float textWidth = Mathf.Clamp(
                naturalTextWidth,
                48f,
                maximumTextWidth);
            float textHeight = Mathf.Max(
                12f,
                tooltipStyle.CalcHeight(content, textWidth));
            Rect tooltip = CreateTooltipRect(
                logicalPointer,
                new Vector2(textWidth + 12f, textHeight + 8f),
                mapBounds);

            RetroUiTheme.DrawPanel(
                tooltip,
                TooltipBackdrop,
                RetroUiTheme.BorderMuted,
                false,
                0f,
                1f);
            GUI.Label(
                new Rect(
                    tooltip.x + 6f,
                    tooltip.y + 4f,
                    tooltip.width - 12f,
                    tooltip.height - 8f),
                content,
                tooltipStyle);
        }

        private string ResolveHoveredTeleportSquareLabel(
            Vector2 logicalPointer)
        {
            if (!hasInspectionProjection ||
                !hoverClipRect.Contains(logicalPointer))
            {
                return string.Empty;
            }

            // The map draws inside a GUI group, so the projection speaks in
            // group-local coordinates while the tooltip runs after the group
            // has closed.
            if (!TryResolveTeleportSquarePoint(
                    lastInspectionProjection,
                    logicalPointer - hoverClipRect.position,
                    out int pointIndex))
            {
                return string.Empty;
            }

            IReadOnlyList<CityMapPointDescriptor> points =
                controller.ActiveMapPoints;
            return pointIndex < points.Count
                ? points[pointIndex].Label
                : string.Empty;
        }

        internal static string ResolveHoveredLabel(
            IReadOnlyList<MapHoverTarget> targets,
            Vector2 pointer)
        {
            if (targets == null)
            {
                return string.Empty;
            }

            // Markers first, and only then the ground they stand on: a
            // precinct covers whole cells, so on distance alone it would
            // outbid the very markers it lies under.
            string label = ResolveHoveredLabel(
                targets,
                pointer,
                ForegroundHoverPriorityFloor,
                int.MaxValue);
            return string.IsNullOrEmpty(label)
                ? ResolveHoveredLabel(
                    targets,
                    pointer,
                    int.MinValue,
                    ForegroundHoverPriorityFloor - 1)
                : label;
        }

        internal static int ResolveMapPointIndex(
            IReadOnlyList<MapHoverTarget> targets,
            Vector2 pointer)
        {
            if (targets == null)
            {
                return -1;
            }

            int index = ResolveMapPointIndex(
                targets,
                pointer,
                ForegroundHoverPriorityFloor,
                int.MaxValue);
            return index >= 0
                ? index
                : ResolveMapPointIndex(
                    targets,
                    pointer,
                    int.MinValue,
                    ForegroundHoverPriorityFloor - 1);
        }

        private static int ResolveMapPointIndex(
            IReadOnlyList<MapHoverTarget> targets,
            Vector2 pointer,
            int minimumPriority,
            int maximumPriority)
        {
            int bestIndex = -1;
            float bestDistance = float.PositiveInfinity;
            int bestPriority = int.MinValue;
            for (int index = 0; index < targets.Count; index++)
            {
                MapHoverTarget target = targets[index];
                if (target.MapPointIndex < 0 ||
                    target.Priority < minimumPriority ||
                    target.Priority > maximumPriority ||
                    !target.Hitbox.Contains(pointer))
                {
                    continue;
                }

                float distance =
                    (target.Anchor - pointer).sqrMagnitude;
                if (distance < bestDistance ||
                    (Mathf.Approximately(distance, bestDistance) &&
                     target.Priority > bestPriority))
                {
                    bestIndex = target.MapPointIndex;
                    bestDistance = distance;
                    bestPriority = target.Priority;
                }
            }

            return bestIndex;
        }

        private static string ResolveHoveredLabel(
            IReadOnlyList<MapHoverTarget> targets,
            Vector2 pointer,
            int minimumPriority,
            int maximumPriority)
        {
            string bestLabel = string.Empty;
            float bestDistance = float.PositiveInfinity;
            int bestPriority = int.MinValue;
            for (int index = 0; index < targets.Count; index++)
            {
                MapHoverTarget target = targets[index];
                if (target.Priority < minimumPriority ||
                    target.Priority > maximumPriority ||
                    string.IsNullOrEmpty(target.Label) ||
                    !target.Hitbox.Contains(pointer))
                {
                    continue;
                }

                float distance =
                    (target.Anchor - pointer).sqrMagnitude;
                if (distance < bestDistance ||
                    (Mathf.Approximately(distance, bestDistance) &&
                     target.Priority > bestPriority))
                {
                    bestLabel = target.Label;
                    bestDistance = distance;
                    bestPriority = target.Priority;
                }
            }

            return bestLabel;
        }

        internal static Rect CreateTooltipRect(
            Vector2 pointer,
            Vector2 requestedSize,
            Rect bounds)
        {
            const float edgePadding = 3f;
            const float pointerGap = 10f;
            Rect safeBounds = new Rect(
                bounds.x + edgePadding,
                bounds.y + edgePadding,
                Mathf.Max(1f, bounds.width - edgePadding * 2f),
                Mathf.Max(1f, bounds.height - edgePadding * 2f));
            float width = Mathf.Min(
                Mathf.Max(1f, requestedSize.x),
                safeBounds.width);
            float height = Mathf.Min(
                Mathf.Max(1f, requestedSize.y),
                safeBounds.height);
            float x = pointer.x + pointerGap;
            float y = pointer.y + pointerGap;

            if (x + width > safeBounds.xMax)
            {
                x = pointer.x - pointerGap - width;
            }

            if (y + height > safeBounds.yMax)
            {
                y = pointer.y - pointerGap - height;
            }

            x = Mathf.Clamp(
                x,
                safeBounds.xMin,
                safeBounds.xMax - width);
            y = Mathf.Clamp(
                y,
                safeBounds.yMin,
                safeBounds.yMax - height);
            return RetroUiTheme.SnapRect(
                new Rect(x, y, width, height));
        }

        internal static Rect CreateCenteredRect(
            Vector2 center,
            float width,
            float height)
        {
            return new Rect(
                center.x - width * 0.5f,
                center.y - height * 0.5f,
                width,
                height);
        }

        private void DrawSidePanel(Rect panel)
        {
            RetroUiTheme.DrawPanel(
                panel,
                RetroUiTheme.PanelInset,
                RetroUiTheme.BorderMuted,
                false,
                0f,
                1f);
            if (controller.MapPointInspectionEnabled)
            {
                DrawMapPointPanel(panel);
                DrawMapPointModeButton(panel);
                return;
            }

            if (controller.IsCityMapInteractionActive && controller.DebugTeleportEnabled)
            {
                DrawDebugTeleportPanel(panel);
                DrawMapPointModeButton(panel);
                return;
            }

            DrawPointOfInterestLegend(panel);
            if (!controller.IsCityMapInteractionActive) DrawAreaTravelPanel(panel);
            DrawMapPointModeButton(panel);
        }

        private void DrawMapPointPanel(Rect panel)
        {
            GUI.Label(
                new Rect(
                    panel.x + 6f,
                    panel.y + 5f,
                    panel.width - 58f,
                    18f),
                LocalizationService.Get("map.point.title"),
                subtitleStyle);

            GUI.Label(
                new Rect(
                    panel.x + 8f,
                    panel.y + 27f,
                    panel.width - 16f,
                    16f),
                controller.GetAreaLabel(controller.SelectedArea),
                pointOfInterestItemStyle);

            if (!controller.TryGetSelectedMapPoint(
                    out CityMapPointDescriptor point,
                    out Vector3 worldPosition))
            {
                GUI.Label(
                    new Rect(
                        panel.x + 10f,
                        panel.y + 67f,
                        panel.width - 20f,
                        56f),
                    LocalizationService.Get("map.point.select"),
                    centeredStyle);
            }
            else
            {
                GUI.Label(
                    new Rect(
                        panel.x + 9f,
                        panel.y + 50f,
                        panel.width - 18f,
                        42f),
                    point.Label,
                    centeredStyle);
                GUI.Label(
                    new Rect(
                        panel.x + 9f,
                        panel.y + 101f,
                        panel.width - 18f,
                        48f),
                    FormatInspectedCoordinates(worldPosition),
                    centeredStyle);
                GUI.Label(
                    new Rect(
                        panel.x + 9f,
                        panel.y + 154f,
                        panel.width - 18f,
                        16f),
                    string.Format(
                        CultureInfo.InvariantCulture,
                        "{0} / {1}",
                        controller.SelectedMapPointIndex + 1,
                        controller.ActiveMapPoints.Count),
                    pointOfInterestItemStyle);

                DrawMapPointTeleportButton(panel, point);
                DrawMapPointDoorButton(panel, point);
            }

            GUI.Label(
                new Rect(
                    panel.x + 8f,
                    panel.yMax - 43f,
                    panel.width - 16f,
                    35f),
                LocalizationService.Get("map.point.select_hint"),
                centeredStyle);
        }

        /// <summary>
        /// Go to the point that is selected, not to the middle of the region
        /// that contains it.
        ///
        /// The button belongs to the inspector itself now rather than to
        /// debug mode. It was hidden outright unless the F9 window had been
        /// used to arm the teleport - a switch in another window, and in the
        /// mountain-road scene one that did not exist at all - so the mode
        /// read as broken: a point, its coordinates, and nothing to press.
        ///
        /// It still only reaches the tab the player is standing in. The
        /// other tab charts somewhere else, and getting there is a scene
        /// transition that the area travel button already owns.
        /// </summary>
        private void DrawMapPointTeleportButton(
            Rect panel,
            CityMapPointDescriptor point)
        {
            var button = new Rect(
                panel.x + 18f,
                panel.y + 176f,
                panel.width - 36f,
                24f);
            bool reachable = controller.CanTeleportToSelectedMapPoint;
            bool travelable = !reachable &&
                              controller.CanTravelToSelectedMapPoint;
            RetroUiTheme.DrawPanel(
                button,
                RetroUiTheme.PanelRaised,
                reachable || travelable
                    ? RetroUiTheme.AccentPale
                    : RetroUiTheme.BorderMuted,
                false,
                0f,
                1f);
            if (travelable)
            {
                // The other tab is a scene that is not loaded, so this is a
                // transition and not a teleport - which the panel used to
                // report and then stop at. It is still a trip the map can
                // start, and the coordinate rides along.
                if (RetroUiInput.Button(
                        button,
                        LocalizationService.Get("map.point.travel"),
                        hintStyle))
                {
                    controller.QueueConfirmMapPointTravel();
                }

                return;
            }

            if (!reachable)
            {
                GUI.Label(
                    button,
                    LocalizationService.Get("map.point.teleport_elsewhere"),
                    hintStyle);
                return;
            }

            if (RetroUiInput.Button(
                    button,
                    LocalizationService.Get("map.point.teleport"),
                    hintStyle))
            {
                controller.QueueConfirmMapPointTeleport();
            }
        }

        /// <summary>
        /// The second thing a door can be asked, under the first.
        ///
        /// Every other point on the chart is out of doors, so "go there" is
        /// the whole of what it offers. The mother's house is the one place
        /// where standing on the mark is not arriving, and the button that
        /// says so belongs beside the one that only walks you up to it -
        /// not instead of it, because the doorstep is still somewhere a
        /// player may want to be put.
        /// </summary>
        private void DrawMapPointDoorButton(
            Rect panel,
            CityMapPointDescriptor point)
        {
            if (point.Kind != CityMapPointKind.MothersHouse)
            {
                return;
            }

            var button = new Rect(
                panel.x + 18f,
                panel.y + 204f,
                panel.width - 36f,
                24f);
            bool enterable = controller.CanEnterSelectedMapPointDoor;
            RetroUiTheme.DrawPanel(
                button,
                RetroUiTheme.PanelRaised,
                enterable
                    ? RetroUiTheme.AccentPale
                    : RetroUiTheme.BorderMuted,
                false,
                0f,
                1f);
            if (!enterable)
            {
                GUI.Label(
                    button,
                    LocalizationService.Get("map.point.enter_unavailable"),
                    hintStyle);
                return;
            }

            if (RetroUiInput.Button(
                    button,
                    LocalizationService.Get("map.point.enter"),
                    hintStyle))
            {
                controller.QueueConfirmMapPointDoorEntry();
            }
        }

        private void DrawMapPointModeButton(Rect panel)
        {
            Rect button = new Rect(
                panel.xMax - 45f,
                panel.y + 4f,
                39f,
                19f);
            RetroUiTheme.DrawPanel(
                button,
                RetroUiTheme.PanelInset,
                RetroUiTheme.BorderMuted,
                false,
                0f,
                1f);
            RetroUiTheme.DrawSelection(
                button,
                controller.MapPointInspectionEnabled);
            if (RetroUiInput.Button(button, "XYZ", smallButtonStyle))
            {
                controller.QueueToggleMapPointInspection();
            }
        }

        internal string FormatInspectedCoordinates(Vector3 position)
        {
            if (controller.SelectedArea != GameAreaId.City) return FormatMapPointCoordinates(position);
            Vector2 xz = new Vector2(position.x, position.z);
            if (CityHillsideQuarterPlan.ForLayout(controller.Layout).TerrainBounds.Contains(xz))
                return FormatMapPointCoordinates(position, true);
            var hills = CityHillsideStreetPlan.ForLayout(controller.Layout).Routes;
            for (int i = 0; i < hills.Count; i++)
                if (CityHillsideNeighborhoodPlan.TerrainBounds(hills[i]).Contains(xz))
                    return FormatMapPointCoordinates(position, true);
            return FormatMapPointCoordinates(position, CityTerraceDistrictPlan.ForLayout(controller.Layout).ContainsFootprint(xz));
        }

        /// <summary>
        /// Ordinary map points use XZ. At a stacked crossing the height
        /// distinguishes two reachable destinations at the same map position.
        /// </summary>
        internal static string FormatMapPointCoordinates(Vector3 position, bool includeHeight = false)
        {
            return string.Format(
                CultureInfo.InvariantCulture,
                LocalizationService.Get(includeHeight ? "map.point.coordinates_layered" : "map.point.coordinates"),
                NormalizeMapCoordinate(position.x),
                NormalizeMapCoordinate(position.z),
                NormalizeMapCoordinate(position.y));
        }

        private static float NormalizeMapCoordinate(float value)
        {
            return Mathf.Abs(value) < 0.05f ? 0f : value;
        }

        private void DrawDebugTeleportPanel(Rect panel)
        {
            GUI.Label(
                new Rect(
                    panel.x + 6f,
                    panel.y + 5f,
                    panel.width - 58f,
                    18f),
                LocalizationService.Get("map.teleport.title"),
                subtitleStyle);

            if (controller.SelectedMapObjectIndex < 0)
            {
                GUI.Label(
                    new Rect(
                        panel.x + 9f,
                        panel.y + 34f,
                        panel.width - 18f,
                        58f),
                    LocalizationService.Get("map.teleport.select"),
                    centeredStyle);
                return;
            }

            GUI.Label(
                new Rect(
                    panel.x + 9f,
                    panel.y + 35f,
                    panel.width - 18f,
                    42f),
                controller.GetMapObjectLabel(
                    controller.SelectedMapObjectIndex),
                centeredStyle);
            GUI.Label(
                new Rect(
                    panel.x + 9f,
                    panel.y + 84f,
                    panel.width - 18f,
                    28f),
                LocalizationService.Get("map.teleport.question"),
                centeredStyle);

            Rect confirmButton = new Rect(
                panel.x + 18f,
                panel.y + 119f,
                panel.width - 36f,
                24f);
            RetroUiTheme.DrawPanel(
                confirmButton,
                RetroUiTheme.PanelRaised,
                RetroUiTheme.AccentPale,
                false,
                0f,
                1f);
            if (RetroUiInput.Button(
                confirmButton,
                LocalizationService.Get("common.yes"),
                hintStyle))
            {
                controller.QueueConfirmDebugTeleport();
            }
        }

        private void DrawPointOfInterestLegend(Rect panel)
        {
            GUI.Label(new Rect(panel.x + 8f, panel.y + 5f, panel.width - 58f, 18f),
                LocalizationService.Get("map.poi.title"), pointOfInterestTitleStyle);
            float footer = !controller.IsCityMapInteractionActive
                ? (controller.IsSelectedAreaCurrent ? 26f : 76f) : 6f;
            Rect list = new Rect(panel.x + 5f, panel.y + 29f, panel.width - 10f,
                Mathf.Max(0f, panel.height - 29f - footer));
            PointOfInterestListRect = list;
            for (int slot = 0; slot < illustratedLabelCatalogCount; slot++)
                illustratedMapLabels[slot].RowBounds = Rect.zero;
            if (illustratedLabelCatalogCount == 0 || list.height < 48f) return;
            int maximumFirst = Mathf.Max(0, illustratedLabelCatalogCount - 1);
            firstVisiblePlaceRow = Mathf.Clamp(firstVisiblePlaceRow, 0, maximumFirst);
            if (list.Contains(RetroUiInput.MousePosition) && RetroUiInput.ScrollDelta.y != 0f)
            {
                firstVisiblePlaceRow = Mathf.Clamp(firstVisiblePlaceRow +
                    (RetroUiInput.ScrollDelta.y > 0f ? 1 : -1), 0, maximumFirst);
                RetroUiInput.ConsumeScroll();
            }
            Rect up = new Rect(list.x, list.y, list.width, 15f);
            Rect down = new Rect(list.x, list.yMax - 15f, list.width, 15f);
            if (firstVisiblePlaceRow > 0 && RetroUiInput.Button(up, "↑", smallButtonStyle))
                firstVisiblePlaceRow--;
            float y = up.yMax + 2f;
            int next = firstVisiblePlaceRow;
            for (; next < illustratedLabelCatalogCount; next++)
            {
                int slot = illustratedMapLabelOrder[next];
                ref IllustratedMapLabel label = ref illustratedMapLabels[slot];
                float height = Mathf.Max(24f, pointOfInterestItemStyle.CalcHeight(label.Content, list.width - 20f) + 10f);
                if (y + height > down.y - 2f) break;
                Rect row = new Rect(list.x, y, list.width, height);
                label.RowBounds = row;
                RetroUiTheme.DrawSelection(row, selectedPlaceSlot == slot);
                RetroUiTheme.StrokeRect(row, 1f, RetroUiTheme.BorderMuted);
                if (RetroUiInput.Button(row, GUIContent.none, GUIStyle.none))
                {
                    selectedPlaceSlot = selectedPlaceSlot == slot ? -1 : slot;
                    focusSelectedPlace = selectedPlaceSlot >= 0;
                }
                DrawSolidRect(new Rect(row.x + 5f, row.center.y - 2f, 4f, 4f), RetroUiTheme.Text);
                GUI.Label(new Rect(row.x + 15f, row.y + 5f, row.width - 20f, height - 10f),
                    label.Content, pointOfInterestItemStyle);
                y += height + 3f;
            }
            if (next < illustratedLabelCatalogCount && RetroUiInput.Button(down, "↓", smallButtonStyle))
                firstVisiblePlaceRow = Mathf.Min(maximumFirst, firstVisiblePlaceRow + 1);
        }

        internal const float PointOfInterestLegendRowHeight = 12f;

        // Under the XYZ mode button in the panel's top-right corner.
        internal const float PointOfInterestLegendTop = 29f;
        internal const float PointOfInterestLegendFooterReserve = 5f;

        private const float PointOfInterestLegendTitleHeight = 19f;
        private const float PointOfInterestLegendBottomPadding = 3f;

        /// <summary>
        /// How many legend entries fit in the side panel. When not all
        /// do, one row is kept back for the overflow line, so the answer
        /// is at most rows - 1; below two rows the legend is not worth
        /// drawing at all.
        /// </summary>
        internal static int ResolvePointOfInterestLegendVisibleEntries(
            Rect panel,
            int entryCount)
        {
            if (entryCount <= 0)
            {
                return 0;
            }

            float preferredTop = panel.y + PointOfInterestLegendTop;
            int availableRows = Mathf.FloorToInt(
                (panel.yMax - PointOfInterestLegendFooterReserve -
                 preferredTop - PointOfInterestLegendTitleHeight -
                 PointOfInterestLegendBottomPadding) /
                PointOfInterestLegendRowHeight);
            if (availableRows < 2)
            {
                return 0;
            }

            return entryCount <= availableRows
                ? entryCount
                : availableRows - 1;
        }

        internal static Rect CreatePointOfInterestLegendRect(
            Rect panel,
            int rowCount)
        {
            float height = PointOfInterestLegendTitleHeight +
                           Mathf.Max(0, rowCount) *
                           PointOfInterestLegendRowHeight +
                           PointOfInterestLegendBottomPadding;
            float preferredTop = panel.y + PointOfInterestLegendTop;
            float maximumTop = panel.yMax -
                               PointOfInterestLegendFooterReserve -
                               height;
            float top = Mathf.Max(
                panel.y + 4f,
                Mathf.Min(preferredTop, maximumTop));
            return new Rect(
                panel.x + 6f,
                top,
                panel.width - 12f,
                height);
        }

        private MapProjection CreateProjection(Rect mapRect)
        {
            Rect bounds = controller.ActiveDisplayWorldXZBounds;
            if (IsUsingIllustratedVillageMap)
            {
                Rect uv = IllustratedVillageMapUvRect;
                mapRect = new Rect(mapRect.x + mapRect.width * uv.xMin,
                    mapRect.y + mapRect.height * (1f - uv.yMax),
                    mapRect.width * uv.width, mapRect.height * uv.height);
                bounds = IllustratedVillageMapBounds;
            }
            float minimumX = bounds.xMin;
            float maximumX = bounds.xMax;
            float minimumZ = bounds.yMin;
            float maximumZ = bounds.yMax;

            return new MapProjection(
                mapRect,
                minimumX,
                maximumX,
                minimumZ,
                maximumZ);
        }

        private void DrawLine(
            Vector2 start,
            Vector2 end,
            float width,
            Color color)
        {
            if (isMapLineContextActive &&
                !TryClipLineToRect(
                    mapLineClipRect,
                    width,
                    ref start,
                    ref end))
            {
                return;
            }

            Vector2 delta = end - start;
            float length = delta.magnitude;
            if (length <= 0.01f)
            {
                return;
            }

            Matrix4x4 previousMatrix = GUI.matrix;
            Color previousColor = GUI.color;
            GUI.color = RetroUiTheme.ToGuiColor(color);
            GUI.matrix = CreateLineMatrix(
                previousMatrix,
                start,
                end,
                isMapLineContextActive
                    ? mapLineGroupOffset
                    : Vector2.zero);
            RetroUiTexture.DrawTexture(
                new Rect(0f, -width * 0.5f, length, width),
                Texture2D.whiteTexture);
            GUI.matrix = previousMatrix;
            GUI.color = previousColor;
        }

        private void DrawPointOfInterestMarker(
            CityMapPointOfInterestKind kind,
            Vector2 center,
            Color districtColor,
            float halfSize,
            float haloWidth,
            float outlineWidth)
        {
            DrawPointOfInterestOutline(
                kind,
                center,
                halfSize,
                haloWidth,
                RetroUiTheme.Ink);
            DrawPointOfInterestOutline(
                kind,
                center,
                halfSize,
                outlineWidth,
                RetroUiTheme.Text);
            DrawSolidRect(
                new Rect(center.x - 1.5f, center.y - 1.5f, 3f, 3f),
                districtColor);
        }

        // Every kind is its own silhouette; the district colour only sits
        // in the core dot, so the chart reads without it (art bible §15a).
        private void DrawPointOfInterestOutline(
            CityMapPointOfInterestKind kind,
            Vector2 center,
            float halfSize,
            float width,
            Color color)
        {
            switch (kind)
            {
                case CityMapPointOfInterestKind.OldTownWaterworksCourt:
                    DrawDiamondOutline(
                        new Vector2(center.x, center.y - halfSize),
                        new Vector2(center.x + halfSize, center.y),
                        new Vector2(center.x, center.y + halfSize),
                        new Vector2(center.x - halfSize, center.y),
                        width,
                        color);
                    break;
                case CityMapPointOfInterestKind.ResidentialDryingYard:
                    RetroUiTheme.StrokeRect(
                        new Rect(
                            center.x - halfSize,
                            center.y - halfSize,
                            halfSize * 2f,
                            halfSize * 2f),
                        width,
                        color);
                    break;
                case CityMapPointOfInterestKind.IndustrialCannery:
                    RetroUiTheme.StrokeRect(
                        new Rect(
                            center.x - halfSize,
                            center.y - halfSize * 0.55f,
                            halfSize * 2f,
                            halfSize * 1.1f),
                        width,
                        color);
                    break;
                case CityMapPointOfInterestKind.NightlifeLastRouteIsland:
                    DrawOpenOctagonOutline(
                        center,
                        halfSize,
                        width,
                        color);
                    break;
                case CityMapPointOfInterestKind.Fair:
                    // A stall canopy: the only triangle on the chart.
                    DrawTriangleOutline(
                        new Vector2(center.x, center.y - halfSize),
                        new Vector2(center.x + halfSize, center.y + halfSize * 0.7f),
                        new Vector2(center.x - halfSize, center.y + halfSize * 0.7f),
                        width,
                        color);
                    break;
                case CityMapPointOfInterestKind.EasternPost:
                    // A lowered boom: post and bar, open on the right.
                    DrawLine(
                        new Vector2(center.x - halfSize * 0.7f, center.y - halfSize),
                        new Vector2(center.x - halfSize * 0.7f, center.y + halfSize),
                        width,
                        color);
                    DrawLine(
                        new Vector2(center.x - halfSize * 0.7f, center.y - halfSize * 0.2f),
                        new Vector2(center.x + halfSize, center.y - halfSize * 0.2f),
                        width,
                        color);
                    break;
                case CityMapPointOfInterestKind.Docks:
                    // A quay crane: mast, jib and the hanging cable.
                    DrawLine(
                        new Vector2(center.x - halfSize * 0.5f, center.y + halfSize),
                        new Vector2(center.x - halfSize * 0.5f, center.y - halfSize),
                        width,
                        color);
                    DrawLine(
                        new Vector2(center.x - halfSize * 0.5f, center.y - halfSize),
                        new Vector2(center.x + halfSize, center.y - halfSize),
                        width,
                        color);
                    DrawLine(
                        new Vector2(center.x + halfSize * 0.6f, center.y - halfSize),
                        new Vector2(center.x + halfSize * 0.6f, center.y - halfSize * 0.2f),
                        width,
                        color);
                    break;
                case CityMapPointOfInterestKind.ArchShelter:
                    DrawArchOutline(center, halfSize, width, color);
                    break;
                case CityMapPointOfInterestKind.School:
                    for (int side = -1; side <= 1; side += 2)
                    {
                        Vector2 edge = center + Vector2.right * (side * halfSize);
                        DrawLine(edge - Vector2.up * halfSize * .65f, edge + Vector2.up * halfSize * .8f, width, color);
                        DrawLine(edge + Vector2.up * halfSize * .8f, center + Vector2.up * halfSize * .48f, width, color);
                        DrawLine(edge - Vector2.up * halfSize * .65f, center - Vector2.up * halfSize, width, color);
                    }
                    DrawLine(center - Vector2.up * halfSize, center + Vector2.up * halfSize * .48f,width,color);
                    break;
                case CityMapPointOfInterestKind.Cafe:
                    DrawLine(center + new Vector2(-halfSize, -halfSize * .55f),
                        center + new Vector2(-halfSize * .8f, halfSize * .65f), width, color);
                    DrawLine(center + new Vector2(-halfSize * .8f, halfSize * .65f),
                        center + new Vector2(halfSize * .4f, halfSize * .65f), width, color);
                    DrawLine(center + new Vector2(halfSize * .4f, halfSize * .65f),
                        center + new Vector2(halfSize * .55f, -halfSize * .55f), width, color);
                    DrawLine(center + new Vector2(-halfSize, -halfSize * .55f),
                        center + new Vector2(halfSize * .55f, -halfSize * .55f), width, color);
                    DrawLine(center + new Vector2(halfSize * .55f, -halfSize * .35f),
                        center + new Vector2(halfSize, halfSize * .1f), width, color);
                    DrawLine(center + new Vector2(halfSize, halfSize * .1f),
                        center + new Vector2(halfSize * .5f, halfSize * .35f), width, color);
                    break;
                case CityMapPointOfInterestKind.Church:
                    // A Latin cross: the only glyph whose strokes intersect.
                    DrawLine(
                        new Vector2(center.x, center.y - halfSize),
                        new Vector2(center.x, center.y + halfSize),
                        width,
                        color);
                    DrawLine(
                        new Vector2(center.x - halfSize * 0.6f, center.y - halfSize * 0.35f),
                        new Vector2(center.x + halfSize * 0.6f, center.y - halfSize * 0.35f),
                        width,
                        color);
                    break;
                case CityMapPointOfInterestKind.CityHall:
                    // The clock wing projects from the northwest corner of the office block.
                    Vector2 leftBase = center + new Vector2(-halfSize, halfSize * .75f);
                    Vector2 wingTop = center + new Vector2(-halfSize, -halfSize);
                    Vector2 wingEdge = center + new Vector2(0f, -halfSize);
                    Vector2 blockJoin = center + new Vector2(0f, -halfSize * .4f);
                    Vector2 blockTop = center + new Vector2(halfSize, -halfSize * .4f);
                    Vector2 rightBase = center + new Vector2(halfSize, halfSize * .75f);
                    DrawLine(leftBase, wingTop, width, color);
                    DrawLine(wingTop, wingEdge, width, color);
                    DrawLine(wingEdge, blockJoin, width, color);
                    DrawLine(blockJoin, blockTop, width, color);
                    DrawLine(blockTop, rightBase, width, color);
                    DrawLine(rightBase, leftBase, width, color);
                    break;
                case CityMapPointOfInterestKind.RidgeKiosk:
                case CityMapPointOfInterestKind.Pawnshop:
                case CityMapPointOfInterestKind.PigeonLoft:
                case CityMapPointOfInterestKind.GlassReturn:
                case CityMapPointOfInterestKind.RavineHouse:
                case CityMapPointOfInterestKind.RidgeCellars:
                case CityMapPointOfInterestKind.Theater:
                case CityMapPointOfInterestKind.RidgeMotel:
                case CityMapPointOfInterestKind.RidgeGarage:
                case CityMapPointOfInterestKind.RidgeGarageRoof:
                case CityMapPointOfInterestKind.Engraver:
                case CityMapPointOfInterestKind.Cobbler:
                    RetroUiTheme.StrokeRect(new Rect(center.x - halfSize * .76f, center.y - halfSize * .48f,
                        halfSize * 1.52f, halfSize * 1.4f), width, color);
                    DrawLine(center + new Vector2(-halfSize, -halfSize * .68f),
                        center + new Vector2(halfSize, -halfSize * .68f), width, color);
                    DrawLine(center + new Vector2(-halfSize * .76f, halfSize * .22f),
                        center + new Vector2(halfSize * .76f, halfSize * .22f), width, color);
                    break;
                case CityMapPointOfInterestKind.Parking:
                    DrawLine(center + new Vector2(-halfSize * .65f, -halfSize),
                        center + new Vector2(-halfSize * .65f, halfSize), width, color);
                    RetroUiTheme.StrokeRect(new Rect(center.x - halfSize * .65f, center.y - halfSize,
                        halfSize * 1.3f, halfSize), width, color);
                    break;
                case CityMapPointOfInterestKind.Laundry:
                    // Washer body with a diamond-shaped drum: distinct in grayscale.
                    RetroUiTheme.StrokeRect(new Rect(center.x - halfSize, center.y - halfSize,
                        halfSize * 2f, halfSize * 2f), width, color);
                    DrawDiamondOutline(center + Vector2.up * (-halfSize * .55f),
                        center + Vector2.right * (halfSize * .55f),
                        center + Vector2.up * (halfSize * .55f),
                        center + Vector2.right * (-halfSize * .55f), width, color);
                    break;
                case CityMapPointOfInterestKind.DogPark:
                    // A paw pad and three toes. The same strokes serve map and legend.
                    DrawTriangleOutline(center + new Vector2(0f, -halfSize * .1f),
                        center + new Vector2(halfSize * .8f, halfSize),
                        center + new Vector2(-halfSize * .8f, halfSize), width, color);
                    for (int toe = -1; toe <= 1; toe++)
                    {
                        Vector2 at = center + new Vector2(toe * halfSize * .75f,
                            -halfSize * (toe == 0 ? .9f : .6f));
                        DrawLine(at + Vector2.up * (halfSize * -.2f),
                            at + Vector2.up * (halfSize * .2f), width, color);
                    }
                    break;
                case CityMapPointOfInterestKind.UpperCourtBridge:
                case CityMapPointOfInterestKind.UpperSummitBridge:
                    DrawLine(center + new Vector2(-halfSize, -halfSize * .4f),
                        center + new Vector2(halfSize, -halfSize * .4f), width, color);
                    for (int bank = -1; bank <= 1; bank += 2)
                    {
                        float x = center.x + bank * halfSize * .7f;
                        DrawLine(new Vector2(x, center.y - halfSize * .4f),
                            new Vector2(x, center.y + halfSize * .65f), width, color);
                    }
                    break;
                case CityMapPointOfInterestKind.UpperSharedCourt:
                case CityMapPointOfInterestKind.WorkshopWalk:
                case CityMapPointOfInterestKind.CulvertWalk:
                case CityMapPointOfInterestKind.ThroughHouse:
                case CityMapPointOfInterestKind.LaundryGallery:
                case CityMapPointOfInterestKind.CourtSteps:
                case CityMapPointOfInterestKind.GableWalk:
                case CityMapPointOfInterestKind.TerraceCourts:
                case CityMapPointOfInterestKind.TerraceShortcut:
                case CityMapPointOfInterestKind.PawnshopDescent:
                case CityMapPointOfInterestKind.TerraceLanding:
                case CityMapPointOfInterestKind.TerraceLowerCourt:
                    // Three steps: the same ordinary stair silhouette on map and legend.
                    for (int step = 0; step < 3; step++)
                    {
                        float run = halfSize * (2f / 3f);
                        Vector2 start = center + new Vector2(-halfSize + step * run,
                            halfSize - step * run);
                        Vector2 top = start - Vector2.up * run;
                        DrawLine(start, top, width, color);
                        DrawLine(top, top + Vector2.right * run, width, color);
                    }
                    break;
                case CityMapPointOfInterestKind.ResidentialSummit:
                case CityMapPointOfInterestKind.IndustrialSummit:
                    Vector2 crest = center + new Vector2(0f, -halfSize * .6f);
                    DrawLine(center + new Vector2(-halfSize, halfSize * .6f), crest, width, color);
                    DrawLine(crest, crest + Vector2.right * halfSize, width, color);
                    break;
                case CityMapPointOfInterestKind.TerraceUnderpass:
                    DrawLine(center + new Vector2(-halfSize, -halfSize),
                        center + new Vector2(halfSize, -halfSize), width, color);
                    DrawLine(center + new Vector2(-halfSize, -halfSize),
                        center + new Vector2(-halfSize, halfSize), width, color);
                    DrawLine(center + new Vector2(halfSize, -halfSize),
                        center + new Vector2(halfSize, halfSize), width, color);
                    break;
                default:
                    throw new ArgumentOutOfRangeException(
                        nameof(kind),
                        kind,
                        "Unsupported map point of interest kind.");
            }
        }

        private void DrawOpenOctagonOutline(
            Vector2 center,
            float radius,
            float width,
            Color color)
        {
            const float diagonal = 0.7071068f;
            Vector2[] points =
            {
                center + new Vector2(0f, -radius),
                center + new Vector2(radius * diagonal, -radius * diagonal),
                center + new Vector2(radius, 0f),
                center + new Vector2(radius * diagonal, radius * diagonal),
                center + new Vector2(0f, radius),
                center + new Vector2(-radius * diagonal, radius * diagonal),
                center + new Vector2(-radius, 0f),
                center + new Vector2(-radius * diagonal, -radius * diagonal)
            };
            for (int index = 0; index < points.Length; index++)
            {
                if (index == 4)
                {
                    continue;
                }

                DrawLine(
                    points[index],
                    points[(index + 1) % points.Length],
                    width,
                    color);
            }
        }

        private void DrawDiamondOutline(
            Vector2 top,
            Vector2 right,
            Vector2 bottom,
            Vector2 left,
            float width,
            Color color)
        {
            DrawLine(top, right, width, color);
            DrawLine(right, bottom, width, color);
            DrawLine(bottom, left, width, color);
            DrawLine(left, top, width, color);
        }

        private void DrawTriangleOutline(
            Vector2 apex,
            Vector2 right,
            Vector2 left,
            float width,
            Color color)
        {
            DrawLine(apex, right, width, color);
            DrawLine(right, left, width, color);
            DrawLine(left, apex, width, color);
        }

        // The upper half of the octagon ring on two straight legs: a
        // rounded arch open at the bottom, the chart's one curved top.
        private void DrawArchOutline(
            Vector2 center,
            float radius,
            float width,
            Color color)
        {
            const float diagonal = 0.7071068f;
            Vector2 leftFoot = center + new Vector2(-radius, radius);
            Vector2 rightFoot = center + new Vector2(radius, radius);
            Vector2[] crown =
            {
                center + new Vector2(-radius, 0f),
                center + new Vector2(-radius * diagonal, -radius * diagonal),
                center + new Vector2(0f, -radius),
                center + new Vector2(radius * diagonal, -radius * diagonal),
                center + new Vector2(radius, 0f)
            };
            DrawLine(leftFoot, crown[0], width, color);
            for (int index = 0; index + 1 < crown.Length; index++)
            {
                DrawLine(crown[index], crown[index + 1], width, color);
            }

            DrawLine(crown[crown.Length - 1], rightFoot, width, color);
        }

        internal static bool TryClipLineToRect(
            Rect clipRect,
            float width,
            ref Vector2 start,
            ref Vector2 end)
        {
            Vector2 origin = start;
            Vector2 delta = end - origin;
            if (delta.sqrMagnitude <= 0.0001f)
            {
                return false;
            }

            Vector2 direction = delta.normalized;
            float halfWidth = Mathf.Max(0f, width * 0.5f);
            float horizontalInset = Mathf.Abs(direction.y) * halfWidth;
            float verticalInset = Mathf.Abs(direction.x) * halfWidth;
            float xMin = clipRect.xMin + horizontalInset;
            float xMax = clipRect.xMax - horizontalInset;
            float yMin = clipRect.yMin + verticalInset;
            float yMax = clipRect.yMax - verticalInset;
            if (xMin > xMax || yMin > yMax)
            {
                return false;
            }

            float minimumTime = 0f;
            float maximumTime = 1f;
            if (!TryClipLineParameter(
                    -delta.x,
                    origin.x - xMin,
                    ref minimumTime,
                    ref maximumTime) ||
                !TryClipLineParameter(
                    delta.x,
                    xMax - origin.x,
                    ref minimumTime,
                    ref maximumTime) ||
                !TryClipLineParameter(
                    -delta.y,
                    origin.y - yMin,
                    ref minimumTime,
                    ref maximumTime) ||
                !TryClipLineParameter(
                    delta.y,
                    yMax - origin.y,
                    ref minimumTime,
                    ref maximumTime))
            {
                return false;
            }

            start = origin + delta * minimumTime;
            end = origin + delta * maximumTime;
            return (end - start).sqrMagnitude > 0.0001f;
        }

        private static bool TryClipLineParameter(
            float denominator,
            float numerator,
            ref float minimumTime,
            ref float maximumTime)
        {
            if (Mathf.Abs(denominator) <= Mathf.Epsilon)
            {
                return numerator >= 0f;
            }

            float time = numerator / denominator;
            if (denominator < 0f)
            {
                if (time > maximumTime)
                {
                    return false;
                }

                minimumTime = Mathf.Max(minimumTime, time);
            }
            else
            {
                if (time < minimumTime)
                {
                    return false;
                }

                maximumTime = Mathf.Min(maximumTime, time);
            }

            return true;
        }

        private static Matrix4x4 CreateLineMatrix(
            Matrix4x4 parentMatrix,
            Vector2 start,
            Vector2 end,
            Vector2 groupOffset)
        {
            Vector2 direction = (end - start).normalized;
            var logicalLineTransform = Matrix4x4.identity;
            logicalLineTransform.m00 = direction.x;
            logicalLineTransform.m01 = -direction.y;
            logicalLineTransform.m03 = start.x;
            logicalLineTransform.m10 = direction.y;
            logicalLineTransform.m11 = direction.x;
            logicalLineTransform.m13 = start.y;
            // BeginGroup contributes its offset before GUI.matrix. Conjugate
            // the line transform so rotation cannot rotate that group origin.
            Matrix4x4 groupTransform = Matrix4x4.Translate(
                new Vector3(groupOffset.x, groupOffset.y, 0f));
            Matrix4x4 inverseGroupTransform = Matrix4x4.Translate(
                new Vector3(-groupOffset.x, -groupOffset.y, 0f));
            return parentMatrix *
                   groupTransform *
                   logicalLineTransform *
                   inverseGroupTransform;
        }

        private static void DrawSolidRect(Rect rectangle, Color color)
        {
            RetroUiTheme.FillRect(rectangle, color);
        }

        private static Rect ProjectWorldRect(
            MapProjection projection,
            Rect worldBounds)
        {
            Vector2 topLeft = projection.WorldToScreen(
                new Vector3(
                    worldBounds.xMin,
                    0f,
                    worldBounds.yMax));
            Vector2 bottomRight = projection.WorldToScreen(
                new Vector3(
                    worldBounds.xMax,
                    0f,
                    worldBounds.yMin));
            return Rect.MinMaxRect(
                topLeft.x,
                topLeft.y,
                bottomRight.x,
                bottomRight.y);
        }

        private static Color GetLotColor(
            BuildingLot lot,
            bool isPointOfInterest)
        {
            if (isPointOfInterest)
            {
                return PublicPlaceLand;
            }

            if (lot.LandUse == CityLandUseKind.Park)
            {
                return ParkLand;
            }

            if (lot.IsBar)
            {
                return BarBuilding;
            }

            if (lot.IsPlayerHome)
            {
                return HomeBuilding;
            }

            return GetDistrictColor(lot.District);
        }

        private static Color GetDistrictColor(CityDistrictKind district)
        {
            switch (district)
            {
                case CityDistrictKind.OldTown:
                    return OldTownBuilding;
                case CityDistrictKind.Residential:
                    return ResidentialBuilding;
                case CityDistrictKind.Industrial:
                    return IndustrialBuilding;
                case CityDistrictKind.Nightlife:
                    return NightlifeBuilding;
                case CityDistrictKind.CentralPark:
                    return ParkLand;
                case CityDistrictKind.NorthWaterfront:
                    return WaterfrontLand;
                case CityDistrictKind.Cemetery:
                    return CemeteryLand;
                case CityDistrictKind.Yard:
                    return YardLand;
                case CityDistrictKind.Church:
                    return ChurchLand;
                default:
                    return Building;
            }
        }

        private static Color ResolveSurfaceMapColor(
            CitySurfaceDescriptor surface)
        {
            switch (surface.Kind)
            {
                case CitySurfaceKind.BuildableGround:
                    return MapGround;
                case CitySurfaceKind.ParkGround:
                    return ParkLand;
                case CitySurfaceKind.Water:
                    return WaterLand;
                case CitySurfaceKind.RiverWater:
                    return RiverWater;
                case CitySurfaceKind.Beach:
                    return WaterfrontLand;
                case CitySurfaceKind.CemeteryGround:
                    return CemeteryLand;
                case CitySurfaceKind.OpenGround:
                    return YardLand;
                case CitySurfaceKind.ChurchGround:
                    return ChurchLand;
                default:
                    return MapGround;
            }
        }

        private static Color ResolveAreaRegionMapColor(
            CityAreaFeatureKind feature)
        {
            switch (feature)
            {
                case CityAreaFeatureKind.CentralPark:
                    return ParkLand;
                case CityAreaFeatureKind.NorthWaterfront:
                    return WaterfrontLand;
                case CityAreaFeatureKind.Cemetery:
                    return CemeteryLand;
                case CityAreaFeatureKind.Yard:
                    return YardLand;
                case CityAreaFeatureKind.Church:
                    return ChurchLand;
                default:
                    return Building;
            }
        }

        private static Color GetRiverBridgeMapColor(
            CityBridgeStyle style)
        {
            switch (style)
            {
                case CityBridgeStyle.Works:
                    return WorksBridge;
                case CityBridgeStyle.TimberPark:
                    return TimberBridge;
                case CityBridgeStyle.Mouth:
                    return MouthBridge;
                default:
                    throw new ArgumentOutOfRangeException(
                        nameof(style),
                        style,
                        "Unsupported river bridge style.");
            }
        }

        private static float GetRiverBridgeMapWidth(
            CityBridgeDefinition bridge,
            float streetWidth)
        {
            return bridge.Role == CityBridgeRole.ParkFootbridge
                ? Mathf.Max(2f, streetWidth * 0.42f)
                : streetWidth;
        }

        private static string GetDistrictLocalizationKey(
            CityDistrictKind district)
        {
            switch (district)
            {
                case CityDistrictKind.OldTown:
                    return "map.district.old_town";
                case CityDistrictKind.Residential:
                    return "map.district.residential";
                case CityDistrictKind.Industrial:
                    return "map.district.industrial";
                case CityDistrictKind.Nightlife:
                    return "map.district.nightlife";
                case CityDistrictKind.CentralPark:
                    return "map.district.central_park";
                case CityDistrictKind.NorthWaterfront:
                    return "map.district.north_waterfront";
                case CityDistrictKind.Cemetery:
                    return "map.district.cemetery";
                case CityDistrictKind.Yard:
                    return "map.district.yard";
                case CityDistrictKind.Church:
                    return "map.district.church";
                default:
                    throw new ArgumentOutOfRangeException(
                        nameof(district),
                        district,
                        "Unsupported city district.");
            }
        }

        private static Color GetPathColor(CityPathKind pathKind)
        {
            return pathKind == CityPathKind.ParkPath
                ? ParkPath
                : Road;
        }

        private static float GetPathWidth(
            CityPathKind pathKind,
            float streetWidth)
        {
            return pathKind == CityPathKind.ParkPath
                ? Mathf.Max(2f, streetWidth * 0.55f)
                : streetWidth;
        }

        private void EnsureStyles()
        {
            if (titleStyle != null)
            {
                return;
            }

            titleStyle = RetroUiTheme.CreateLabelStyle(
                15,
                TextAnchor.MiddleCenter,
                RetroUiTheme.Text,
                true);
            subtitleStyle = RetroUiTheme.CreateLabelStyle(
                11,
                TextAnchor.MiddleCenter,
                RetroUiTheme.AccentPale,
                true);
            centeredStyle = RetroUiTheme.CreateLabelStyle(
                8,
                TextAnchor.MiddleCenter,
                RetroUiTheme.Text,
                false,
                true);
            markerButtonStyle = RetroUiTheme.CreateButtonStyle(
                9,
                TextAnchor.MiddleCenter,
                RetroUiTheme.Text,
                true);
            ordinalBadgeStyle = RetroUiTheme.CreateLabelStyle(
                7,
                TextAnchor.MiddleCenter,
                RetroUiTheme.Ink,
                true);
            busCodeStyle = RetroUiTheme.CreateLabelStyle(9, TextAnchor.MiddleCenter, RetroUiTheme.Ink, true);
            busCodeStyle.padding = new RectOffset(1, 1, 0, 0);
            hintStyle = RetroUiTheme.CreateButtonStyle(
                9,
                TextAnchor.MiddleCenter,
                RetroUiTheme.Text,
                true);
            smallButtonStyle = RetroUiTheme.CreateButtonStyle(
                8,
                TextAnchor.MiddleCenter,
                RetroUiTheme.Text,
                true);
            pointOfInterestTitleStyle = RetroUiTheme.CreateLabelStyle(
                10,
                TextAnchor.MiddleCenter,
                RetroUiTheme.AccentPale,
                true);
            pointOfInterestItemStyle = RetroUiTheme.CreateLabelStyle(
                9,
                TextAnchor.MiddleLeft,
                RetroUiTheme.Text,
                true,
                true);
            tooltipStyle = RetroUiTheme.CreateLabelStyle(
                9,
                TextAnchor.MiddleLeft,
                RetroUiTheme.Text,
                true,
                true);
        }
    }
}
