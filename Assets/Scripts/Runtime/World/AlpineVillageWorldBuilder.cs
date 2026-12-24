using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using UnityEngine;
using UnityEngine.Rendering;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace BarPromenade
{
    public sealed class AlpineVillageWorldResult
    {
        internal AlpineVillageWorldResult(
            GameObject root,
            GameObject terrainRoot,
            GameObject laneSurface,
            MountainCablewayWorldResult cableway,
            AlpineVillageWalkableArea walkableArea,
            IDictionary<string, Transform> semanticObjects,
            AlpineVillageSnowTreading snowTreading,
            MothersHouseEntrance mothersHouseEntrance,
            IList<LockedDoorInteraction> houseDoors)
        {
            SnowTreading = snowTreading;
            Root = root ?? throw new ArgumentNullException(nameof(root));
            TerrainRoot = terrainRoot ??
                throw new ArgumentNullException(nameof(terrainRoot));
            LaneSurface = laneSurface ??
                throw new ArgumentNullException(nameof(laneSurface));
            Cableway = cableway ??
                throw new ArgumentNullException(nameof(cableway));
            WalkableArea = walkableArea ??
                throw new ArgumentNullException(nameof(walkableArea));
            MothersHouseEntrance = mothersHouseEntrance ??
                throw new ArgumentNullException(nameof(mothersHouseEntrance));
            HouseDoors = new ReadOnlyCollection<LockedDoorInteraction>(
                new List<LockedDoorInteraction>(
                    houseDoors ??
                    throw new ArgumentNullException(nameof(houseDoors))));
            SemanticObjects = new ReadOnlyDictionary<string, Transform>(
                new Dictionary<string, Transform>(
                    semanticObjects,
                    StringComparer.Ordinal));
            var residentDoors = new Dictionary<string, VillageResidentDoor>(StringComparer.Ordinal);
            foreach (VillageResidentDoor door in root.GetComponentsInChildren<VillageResidentDoor>())
                residentDoors.Add(door.PlotId, door);
            ResidentDoors = new ReadOnlyDictionary<string, VillageResidentDoor>(residentDoors);
            Workroom = root.GetComponentInChildren<VillageWorkroomInstance>();
        }

        public GameObject Root { get; }
        public GameObject TerrainRoot { get; }
        public GameObject LaneSurface { get; }

        /// <summary>The upper terminal and its running line.</summary>
        public MountainCablewayWorldResult Cableway { get; }

        /// <summary>The lying snow, and the thing a boot presses into it.
        /// Null only if the plan yielded no snow at all.</summary>
        public AlpineVillageSnowTreading SnowTreading { get; }

        public GameObject StationRoot => Cableway.StationRoot;
        public AlpineVillageWalkableArea WalkableArea { get; }
        public IReadOnlyDictionary<string, Transform> SemanticObjects { get; }
        public IReadOnlyDictionary<string, VillageResidentDoor> ResidentDoors { get; }
        public VillageWorkroomInstance Workroom { get; }
        public MothersHouseEntrance MothersHouseEntrance { get; }

        /// <summary>
        /// The shut doors: one per house on the lane, the mother's excepted.
        /// They carry the ordinary door gesture and answer with a line.
        /// </summary>
        public IReadOnlyList<LockedDoorInteraction> HouseDoors { get; }
    }

    /// <summary>
    /// Composes the village world from its validated plan.
    ///
    /// This is the broad-strokes pass: ground, lane, station and one shell per
    /// plot, all from runtime primitives, so the place can be walked and its
    /// composition judged before any authored geometry exists. The crooked
    /// houses, the chapel, the adit and the garlands arrive later from the
    /// village Blender kit and replace the shells in place - the plan does not
    /// change when they do, because the plan already owns every position.
    /// </summary>
    public static class AlpineVillageWorldBuilder
    {
        /// <summary>Terrain grid pitch. Fine enough that a gentle slope reads
        /// as ground rather than as facets.</summary>
        /// <summary>Sampling pitch of the ground mesh. The sampler owns the
        /// number, because its station shelf has to be at least this wide to
        /// survive being turned into triangles.</summary>
        public const float TerrainCellSize =
            AlpineVillageTerrainSampler.TerrainCell;

        /// <summary>
        /// The ground mesh's surface slots. Index `0` is the bowl floor on
        /// shared layered ground material; index `1` is the
        /// enclosing rise on <see cref="AlpineVillageRidgeAppearance"/>'s
        /// fog-floored material; `2` is the ordinary road and `3` the baked
        /// junction paintings. The warmth pass and the tests address the
        /// floor by this index rather than by "the first one".
        /// </summary>
        public const int TerrainFloorMaterialIndex = 0;

        public const int TerrainRiseMaterialIndex = 1;

        public const int TerrainAsphaltMaterialIndex = 2;
        public const int TerrainJunctionMaterialIndex = 3;
        public const int TerrainSoilMaterialIndex = 4;

        /// <summary>
        /// The one object holding the lying snow. Named here because the
        /// contract that keeps it visual - that it carries no collider - is
        /// asserted against this name.
        /// </summary>
        internal const string SnowDriftObjectName = "Village Snow Drifts";

        /// <summary>How far the lane skin is laid over the ground it covers.
        /// </summary>
        internal const float LaneSkinLift = 0.08f;

        /// <summary>
        /// How many quads the lane skin is cut into across its width. At
        /// `3.6 m` that is `0.9 m` a quad, which is fine enough that the
        /// ground's own curve cannot bulge through the chord between two of
        /// them.
        /// </summary>
        internal const int LaneSkinCrossSteps = 6;

        private static readonly Color SnowColor =
            new Color(0.695f, 0.685f, 0.655f, 1f);
        private static readonly Color SoilColor =
            new Color(0.285f, 0.255f, 0.205f, 1f);
        private static readonly Color LaneColor =
            new Color(0.330f, 0.325f, 0.295f, 1f);
        private static readonly Color TimberColor =
            new Color(0.345f, 0.245f, 0.170f, 1f);
        private static readonly Color WhitewashColor =
            new Color(0.700f, 0.670f, 0.605f, 1f);
        private static readonly Color RoofColor =
            new Color(0.225f, 0.190f, 0.160f, 1f);
        private static readonly Color StoneColor =
            new Color(0.410f, 0.400f, 0.370f, 1f);
        private static readonly Color IronColor =
            new Color(0.200f, 0.215f, 0.205f, 1f);
        private static readonly Color RustColor =
            new Color(0.345f, 0.250f, 0.170f, 1f);
        private static readonly Color ChimneyColor =
            new Color(0.265f, 0.215f, 0.185f, 1f);
        private static readonly Color DoorColor =
            new Color(0.135f, 0.145f, 0.132f, 1f);
        private static readonly Color AditTimberColor =
            new Color(0.250f, 0.155f, 0.088f, 1f);
        private static readonly Color CartIronColor =
            new Color(0.290f, 0.155f, 0.078f, 1f);
        private static readonly Color CartWheelColor =
            new Color(0.170f, 0.105f, 0.062f, 1f);
        private static readonly Color FirewoodColor =
            new Color(0.245f, 0.150f, 0.082f, 1f);
        private static readonly Color FadedGreenColor =
            new Color(0.150f, 0.185f, 0.160f, 1f);
        private static readonly Color FadedBlueColor =
            new Color(0.145f, 0.170f, 0.180f, 1f);
        private static readonly Color FadedRedColor =
            new Color(0.180f, 0.158f, 0.140f, 1f);

        /// <summary>A door is a door at every house on the lane, whatever
        /// the house is. That is why the kit ships none.</summary>
        public const float DoorHeight = 2.05f;

        public const float DoorWidth = 0.92f;

        /// <summary>Where a hand meets a door.</summary>
        public const float DoorHandleHeight = 1.02f;

        /// <summary>
        /// How high over the threshold a door's interaction trigger sits.
        /// Chest height, so the interactor's own overlap sphere - which is
        /// cast from `0.8 m` over the hero's root - meets it squarely rather
        /// than clipping its bottom cap.
        /// </summary>
        public const float DoorInteractionHeight = 0.82f;

        /// <summary>What a house door on the lane offers.</summary>
        public const string HouseDoorPromptKey =
            "interaction.open_village_door";

        /// <summary>
        /// What it answers with. Every house but the mother's is shut: the
        /// village has one interior and the rest are lived in by people the
        /// hero has no business calling on.
        /// </summary>
        public const string HouseDoorLockedKey =
            "alpine_village.house_door.locked";

        /// <summary>The one object carrying a shut house's interaction.
        /// Named here because the tests address it by name.</summary>
        internal const string HouseDoorObjectName = "Interactive House Door";

        public const float GarlandHeight = 4.6f;
        public const float GarlandAnchorReach = 1.8f;
        public const float GarlandSag = 0.85f;
        public const int GarlandSegments = 14;
        public const float GarlandPostHeight = 3.1f;
        public const float GarlandPostWireAnchorHeight = 2.58f;
        public const float GarlandLampIntensity = 52f;
        public const float WindowSnowPoolIntensity = 34f;
        public const float SummitWindowSnowPoolIntensity = 44f;

        private const float GarlandHouseReach = 6.5f;
        internal const float GarlandHouseAnchorSlack = 1f;
        private static readonly float[] GarlandDistanceBeats =
        {
            8.5f, 16.5f, 27.5f, 37f, 46.5f,
            55f, 63.5f, 71.5f, 76f
        };

        internal static int GarlandSpanCount => GarlandDistanceBeats.Length;

        // The spring's wet ground and its water moved to
        // `AlpineVillageBrookBuilder` when the water stopped being a stone
        // box and became a real surface: both belong to the brook, which
        // runs the length of the village and never fitted in a plot.

        private static readonly Color GarlandWireColor =
            new Color(0.085f, 0.075f, 0.062f, 1f);
        private static readonly Color GarlandBulbColor =
            new Color(1f, 0.775f, 0.44f, 1f);

        /// <summary>
        /// The one colour that carries the zone. Everything else here is a
        /// mountain tone; this is why the place is not the city.
        /// </summary>
        private static readonly Color WindowGlowColor =
            new Color(1f, 0.735f, 0.395f, 1f);

        internal static Color CleanSnowTint => SnowColor;
        internal static Color GarlandBulbTint => GarlandBulbColor;
        internal static Color WarmWindowTint => WindowGlowColor;

        public static AlpineVillageWorldResult Build(
            Transform parent,
            AlpineVillagePlan plan)
        {
            AlpineVillageWorldResult result = null;
            RuntimeComposition.RunSynchronously(BuildSteps(parent, plan,
                value => result = value));
            return result;
        }

        internal static IEnumerator BuildSteps(Transform parent,
            AlpineVillagePlan plan, Action<AlpineVillageWorldResult> completed)
        {
            if (parent == null)
            {
                throw new ArgumentNullException(nameof(parent));
            }

            if (plan == null)
            {
                throw new ArgumentNullException(nameof(plan));
            }

            // The root's timer brackets this whole enumerator as one
            // `world_build` phase; these blocks say which builder inside it
            // the time went to. Reported before each yield and restarted
            // after it, so a frame's wait never lands on a block.
            Stopwatch blockTimer = Stopwatch.StartNew();
            Stopwatch blocksTotal = Stopwatch.StartNew();
            plan.ValidateOrThrow();
            VillageAssetProvider kit = VillageAssetProvider.LoadOrThrow();
            ReportBlock("validate_and_kit", blockTimer);
            yield return new CompositionStep("validate_and_kit", 0.02f);
            blockTimer.Restart();

            var root = new GameObject("Alpine Village");
            root.transform.SetParent(parent, false);
            var semanticObjects = new Dictionary<string, Transform>(
                StringComparer.Ordinal);

            // Build the incoming rims first so terrain and paths can share
            // their boundary subdivisions before render sectors are uploaded.
            BuildPathSurfaces(root.transform, plan);
            ReportBlock("paths", blockTimer);
            yield return new CompositionStep("paths", 0.05f);
            blockTimer.Restart();
            GameObject terrainRoot = null;
            foreach (var step in BuildTerrain(root.transform, plan, value => terrainRoot = value))
            {
                blockTimer.Stop();
                yield return step;
                blockTimer.Start();
            }
            ReportBlock("terrain", blockTimer);
            yield return new CompositionStep("terrain", 0.12f);
            blockTimer.Restart();
            AlpineVillageRockBuilder.Build(root.transform, plan);
            ReportBlock("rock", blockTimer);
            yield return new CompositionStep("rocks", 0.17f);
            blockTimer.Restart();

            // Beside the rock, because both dress the same wall from the same
            // walk along its four sides, and the trees are keyed to the panels.
            AlpineVillageTreeBuilder.Build(root.transform, plan);
            ReportBlock("trees", blockTimer);
            yield return new CompositionStep("forest", 0.21f);
            blockTimer.Restart();
            GameObject laneSurface = BuildLane(root.transform, plan);
            ReportBlock("lane", blockTimer);
            yield return new CompositionStep("terrain_and_lane", 0.25f);
            blockTimer.Restart();

            // Before the snow, so the drifts can be told where the open
            // water is and keep off it.
            AlpineVillageBrookBuilder.Build(
                root.transform,
                plan,
                kit,
                semanticObjects);
            ReportBlock("brook", blockTimer);
            yield return new CompositionStep("brook", 0.27f);
            blockTimer.Restart();
            AlpineVillageSnowTreading snowTreading = null;
            foreach (var step in BuildSnowDrifts(root.transform, plan, value => snowTreading = value))
            {
                blockTimer.Stop();
                yield return step;
                blockTimer.Start();
            }
            ReportBlock("snow_drifts", blockTimer);
            yield return new CompositionStep("brook_and_snow", 0.45f);
            blockTimer.Restart();

            // The station is the cableway builder's, not this one's. Both
            // terminals are the same building and the second must not be a
            // hand-copy of the first - only its machinery differs, and the
            // station kind is what says how.
            MountainCablewayWorldResult cableway =
                MountainCablewayWorldBuilder.Build(
                    root.transform,
                    plan.Station.Cableway,
                    MountainCablewayStationKind.Return,
                    villageSurfaces: true);
            foreach (KeyValuePair<string, Transform> entry in
                     cableway.SemanticObjects)
            {
                semanticObjects[entry.Key] = entry.Value;
            }
            semanticObjects[
                AlpineVillageDressingPlanner
                    .StationMechanismOwnerStableId] =
                cableway.Bullwheel;

            var houseDoors = new List<LockedDoorInteraction>();
            ReportBlock("cableway", blockTimer);
            yield return new CompositionStep("cableway", 0.60f);
            blockTimer.Restart();
            BuildPlots(
                root.transform,
                plan,
                kit,
                semanticObjects,
                houseDoors);
            blockTimer.Stop();
            yield return new CompositionStep("plots", .70f);
            blockTimer.Start();
            AlpineVillageExpansionBuilder.Build(root.transform, plan);
            AlpineVillageWoodpileBuilder.Build(root.transform, plan, plan.MothersHouseWoodpile);
            ReportBlock(
                "plots",
                blockTimer,
                GameLog.Field("plot_count", plan.Plots.Count));
            yield return new CompositionStep("houses", 0.80f);
            blockTimer.Restart();
            MothersHouseEntrance mothersHouseEntrance =
                BuildMothersHouseEntrance(
                    root.transform,
                    plan.MothersHouse,
                    plan.MothersHouseReturnPosition);
            BuildVillageDressing(
                root.transform,
                plan,
                kit,
                semanticObjects);
            ReportBlock("entrance_and_dressing", blockTimer);
            yield return new CompositionStep("entrance_and_dressing", 0.88f);
            blockTimer.Restart();
            BuildGarlands(root.transform, plan, kit, semanticObjects);
            ReportBlock("garlands", blockTimer);
            yield return new CompositionStep("garlands", 0.94f);
            blockTimer.Restart();

            var walkableArea = new AlpineVillageWalkableArea(plan);
            AlpineVillageNarrativeBuilder.Build(root.transform, plan, walkableArea);
            completed(new AlpineVillageWorldResult(
                root,
                terrainRoot,
                laneSurface,
                cableway,
                walkableArea,
                semanticObjects,
                snowTreading,
                mothersHouseEntrance,
                houseDoors));
            ReportBlock(
                "world_complete",
                blockTimer,
                GameLog.Field(
                    "blocks_total_ms",
                    blocksTotal.Elapsed.TotalMilliseconds));
            yield return new CompositionStep("world_complete", 1f);
        }

        private static void ReportBlock(
            string block,
            Stopwatch timer,
            params GameLogField[] extra)
        {
            timer.Stop();
            var fields = new GameLogField[2 + extra.Length];
            fields[0] = GameLog.Field("block", block);
            fields[1] = GameLog.Field(
                "duration_ms",
                timer.Elapsed.TotalMilliseconds);
            Array.Copy(extra, 0, fields, 2, extra.Length);
            GameLog.Debug("alpine_village", "world_build_block", fields);
        }

        /// <summary>
        /// One row per generated ground-like mesh: what it cost to make and
        /// what its collider cost on top. Internal so the brook and path
        /// builders, which make the same kind of mesh, file their rows under
        /// the same event and category.
        /// </summary>
        internal static void ReportTerrainMesh(
            string name,
            Mesh mesh,
            double meshMs,
            double colliderMs,
            params GameLogField[] extra)
        {
            if (mesh == null)
            {
                return;
            }

            ReportTerrainMesh(
                name,
                mesh.vertexCount,
                CountIndices(mesh),
                meshMs,
                colliderMs,
                extra);
        }

        /// <summary>The same row from counts, for a builder that sums
        /// several small meshes into one line rather than logging each.
        /// </summary>
        internal static void ReportTerrainMesh(
            string name,
            int vertices,
            long indices,
            double meshMs,
            double colliderMs,
            params GameLogField[] extra)
        {
            var fields = new GameLogField[5 + extra.Length];
            fields[0] = GameLog.Field("name", name);
            fields[1] = GameLog.Field("vertices", vertices);
            fields[2] = GameLog.Field("indices", indices);
            fields[3] = GameLog.Field("mesh_ms", meshMs);
            fields[4] = GameLog.Field("collider_ms", colliderMs);
            Array.Copy(extra, 0, fields, 5, extra.Length);
            GameLog.Debug("alpine_village", "terrain_mesh", fields);
        }

        /// <summary>Every submesh, so the split ground counts its whole
        /// surface rather than the floor material's share.</summary>
        internal static long CountIndices(Mesh mesh)
        {
            long total = 0;
            for (int index = 0; index < mesh.subMeshCount; index++)
            {
                total += (long)mesh.GetIndexCount(index);
            }

            return total;
        }

        /// <summary>
        /// One grid mesh over the whole plan, sampled from the shared height
        /// contract, with ONE collider and TWO submeshes.
        ///
        /// The floor needs no second material. The enclosing rise does:
        /// on the floor's plain Exp2 fog a wall `85 m` off is at `12 %`
        /// between gusts and gone at a gust crest, so the bowl that was
        /// moved in to loom would vanish exactly when the storm is fullest.
        /// A cell is rise when the sampler's ridge term is non-zero there,
        /// and that is the whole rule.
        ///
        /// The cableway cut used to be carved out of it and handed to the
        /// FLOOR material, on the argument that the cabin passes those
        /// slopes at a few metres and should not meet the distant wall's
        /// fog floor and cold tint. What that produced, seen from the
        /// village, was a bright band `38 m` wide running straight up a
        /// `50 m` dark wall - and a pale vertical strip in a dark mountain
        /// does not read as a valley, it reads as a HOLE. The lead saw it
        /// as a gap in the overhang and was right. One material over the
        /// whole rise leaves no seam to misread: the cut is a gorge cut
        /// into the mountain, which is what it is. The ride keeps its
        /// close-up honesty from the shader instead of from the split -
        /// inside `NativeFogNearDistance` the wall is on the same native
        /// Exp2 the floor is. Adjacent floor and rise cells share the grid's
        /// exact toe indices under native projection. No duplicated
        /// coplanar ring is needed, and the
        /// collider remains the one unsplit grid mesh.
        ///
        /// IT CARRIES NO VERTEX COLOURS, and it never usefully did. Every
        /// vertex used to be tinted snow-to-soil by its distance from the
        /// lane and the paths, on the reasoning above - and `Lit` is a
        /// verbatim copy of URP Lit, whose `Attributes` has no `COLOR`
        /// semantic at all, so not one of those colours ever reached a
        /// shader. The compacted ground a player actually sees is the path
        /// ribbons' own `ForestFloor` sheet, which is a different mesh and a
        /// different texture. Reviving the tint would mean hand-editing a
        /// clone the architecture notes require to stay verbatim, for one
        /// mesh in one scene; the dead field is gone instead.
        /// </summary>
        private static IEnumerable<CompositionStep> BuildTerrain(
            Transform parent,
            AlpineVillagePlan plan,
            Action<GameObject> completed)
        {
            // TerrainBounds is the inhabited inner bowl. Sampling only that
            // rectangle means SampleRidgeRise is zero at every built vertex:
            // the planned mountains exist only as descriptors and the ground
            // simply ends. TerrainMeshBounds carries the complete physical
            // rise, the hidden crest and the cableway brink.
            //
            // Timed in stages because the sampler is pure arithmetic per
            // vertex and the upload is Unity's: a slow ground has to say
            // which of the two it is before anyone tunes either.
            Stopwatch stageTimer = Stopwatch.StartNew();
            AlpineVillageTerrainGrid grid = AlpineVillageTerrainGrid.Get(plan);
            int columns = grid.Columns;
            int rows = grid.Rows;

            int gridVertexCount = (columns + 1) * (rows + 1);
            var vertices = new List<Vector3>(gridVertexCount);
            var uvs = new List<Vector2>(gridVertexCount);
            for (int row = 0; row <= rows; row++)
            {
                if (row > 0 && row % 16 == 0)
                {
                    stageTimer.Stop();
                    yield return new CompositionStep("terrain_heights", .05f + .03f * row / rows);
                    stageTimer.Start();
                }
                for (int column = 0; column <= columns; column++)
                {
                    float x = grid.XCoordinates[column];
                    float z = grid.ZCoordinates[row];
                    var point = new Vector2(x, z);
                    float height = grid.SampleHeight(column, row);
                    vertices.Add(new Vector3(x, height, z));
                    uvs.Add(AlpineVillageRidgeAppearance.CreateWorldUv(point));
                }
            }

            double sampleMs = stageTimer.Elapsed.TotalMilliseconds;
            stageTimer.Restart();

            // Classify and append in the original row-major order, without
            // retaining a second grid just to route cells to the two lists.
            var floorTriangles = new List<int>(columns * rows * 6);
            var riseTriangles = new List<int>();
            for (int row = 0; row < rows; row++)
            {
                if (row % 16 == 0)
                {
                    stageTimer.Stop();
                    yield return new CompositionStep("terrain_cells", .08f + .02f * row / rows);
                    stageTimer.Start();
                }
                for (int column = 0; column < columns; column++)
                {
                    var centre = new Vector2(
                        (grid.XCoordinates[column] + grid.XCoordinates[column + 1]) * 0.5f,
                        (grid.ZCoordinates[row] + grid.ZCoordinates[row + 1]) * 0.5f);
                    AppendCell(IsRiseCellCentre(plan, centre) ? riseTriangles : floorTriangles,
                        row * (columns + 1) + column, columns);
                }
            }

            double splitMs = stageTimer.Elapsed.TotalMilliseconds;
            yield return new CompositionStep("terrain_mesh", .10f);
            stageTimer.Restart();
            var mesh = new Mesh
            {
                name = "Alpine Village Ground",
                indexFormat = vertices.Count > 65000
                    ? IndexFormat.UInt32
                    : IndexFormat.UInt16
            };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            mesh.subMeshCount = 2;
            mesh.SetTriangles(floorTriangles, TerrainFloorMaterialIndex);
            mesh.SetTriangles(riseTriangles, TerrainRiseMaterialIndex);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            var paths = new List<Mesh>();
            foreach (MeshFilter path in parent.Find("Visible Village Paths").GetComponentsInChildren<MeshFilter>())
                paths.Add(path.sharedMesh);
            AlpineVillageRoadSurfaceBuilder.Apply(mesh, plan, paths);
            FitWorkroomGround(mesh, plan);
            double uploadMs = stageTimer.Elapsed.TotalMilliseconds;

            var host = new GameObject("Village Ground");
            host.transform.SetParent(parent, false);
            host.AddComponent<MeshFilter>().sharedMesh = mesh;
            host.AddComponent<RuntimeGeneratedMeshOwner>().Initialize(mesh);
            MeshRenderer renderer = host.AddComponent<MeshRenderer>();
            // Shadows stay on for the renderer: the floor casts them as
            // before. The rise's shader has no ShadowCaster pass, so the
            // wall casts none - recorded on AlpineVillageRidgeAppearance.
            renderer.shadowCastingMode = ShadowCastingMode.On;
            renderer.receiveShadows = true;

            // All slots exist before any indexed apply, and the array is
            // populated before the appearance owners select each shared
            // surface shader. Preserve those selections below.
            Material[] materials =
            {
                RuntimePrimitiveFactory.DefaultMaterial,
                AlpineVillageRidgeAppearance.RidgeMaterial,
                RuntimePrimitiveFactory.DefaultMaterial,
                RuntimePrimitiveFactory.DefaultMaterial,
                RuntimePrimitiveFactory.DefaultMaterial
            };
            renderer.sharedMaterials = materials;
            VillageSurfaceAppearance.ApplyCombined(
                renderer,
                AlpineVillageRidgeAppearance.Surface,
                SnowColor,
                TerrainFloorMaterialIndex);

            AlpineVillageRidgeAppearance.Apply(
                renderer,
                TerrainRiseMaterialIndex);
            VillageSurfaceAppearance.ApplyCombined(
                renderer,
                MountainRoadSurfaceKind.Asphalt,
                AlpineVillageRoadSurfaceBuilder.AsphaltTint,
                TerrainAsphaltMaterialIndex);
            GroundSurfaceCoordinates.Enable(renderer, TerrainAsphaltMaterialIndex);
            VillageSurfaceAppearance.ApplySnowShoulder(renderer, .42f, TerrainAsphaltMaterialIndex);
            AlpineVillageJunctionAppearance.Apply(renderer, TerrainJunctionMaterialIndex);
            VillageSurfaceAppearance.ApplyCombined(renderer,
                MountainRoadSurfaceKind.ForestFloor,
                AlpineVillageRoadSurfaceBuilder.JunctionSoilTint,
                TerrainSoilMaterialIndex);

            stageTimer.Restart();
            host.AddComponent<MeshCollider>().sharedMesh = mesh;
            // Keep the continuous collision mesh and shared grid contract,
            // but let distant sides of the larger valley leave the draw set.
            AlpineVillageTerrainChunks.Create(host.transform, mesh, renderer);
            // For the residents' steps: the hero's own are claimed by the
            // snow treading, which reads the depth instead.
            FootstepGround.Stamp(host, FootstepGroundKind.Snow);
            double colliderMs = stageTimer.Elapsed.TotalMilliseconds;
            ReportTerrainMesh(
                mesh.name,
                mesh,
                sampleMs + splitMs + uploadMs,
                colliderMs,
                GameLog.Field("columns", columns),
                GameLog.Field("rows", rows),
                GameLog.Field("sample_ms", sampleMs),
                GameLog.Field("split_ms", splitMs),
                GameLog.Field("upload_ms", uploadMs));
            completed(host);
        }

        private static void FitWorkroomGround(Mesh mesh, AlpineVillagePlan plan)
        {
            AlpineVillagePlotDescriptor house = null;
            foreach (AlpineVillagePlotDescriptor plot in plan.Plots)
                if (plot.StableId == VillageWorkroomPlan.HouseId) { house = plot; break; }
            if (house == null) return;

            // Sampling a deep vertex bed cannot guarantee clearance at the
            // rotated floor edge: a neighbouring outdoor corner may be above
            // the shelf datum. Split at the physical plinth instead. Exterior
            // fragments retain their exact plane, normals and appearance;
            // only its hidden soil cap is lowered. The same final mesh feeds
            // collision and spatial render batches below.
            var positions = new List<Vector3>(mesh.vertices);
            var normals = new List<Vector3>(mesh.normals);
            var uvs = new List<Vector2>(mesh.uv);
            var road = new List<Vector4>();
            mesh.GetUVs(3, road);
            bool hasRoad = road.Count == positions.Count;
            Quaternion rotation = Quaternion.LookRotation(house.Facing);
            Quaternion inverse = Quaternion.Inverse(rotation);
            Vector3 centre = house.GroundCenter;
            Rect broad = house.BoundsXZ, cavity = VillageWorkroomPlan.TerrainCavity(house);
            var result = new List<int>[mesh.subMeshCount];
            for (int material = 0; material < mesh.subMeshCount; material++)
            {
                int[] indices = mesh.GetTriangles(material);
                var kept = new List<int>(indices.Length);
                result[material] = kept;
                for (int index = 0; index < indices.Length; index += 3)
                {
                    int a = indices[index], b = indices[index + 1], c = indices[index + 2];
                    Vector3 first = positions[a], second = positions[b], third = positions[c];
                    if (Mathf.Max(first.x, Mathf.Max(second.x, third.x)) <= broad.xMin ||
                        Mathf.Min(first.x, Mathf.Min(second.x, third.x)) >= broad.xMax ||
                        Mathf.Max(first.z, Mathf.Max(second.z, third.z)) <= broad.yMin ||
                        Mathf.Min(first.z, Mathf.Min(second.z, third.z)) >= broad.yMax)
                    { Keep(); continue; }
                    // Most interior faces already lie on the deep bed. Keep
                    // their shared vertices; only the narrow return needs cuts.
                    float bed = centre.y - VillageWorkroomPlan.TerrainBedDepth;
                    if (Mathf.Abs(first.y - bed) < .00001f && Mathf.Abs(second.y - bed) < .00001f &&
                        Mathf.Abs(third.y - bed) < .00001f) { Keep(); continue; }
                    var source = new GroundSurfacePartitioner.Triangle(Pack(a), Pack(b), Pack(c), material);
                    List<GroundSurfacePartitioner.Triangle> inside = GroundSurfacePartitioner.ClipToRect(source, cavity);
                    if (inside.Count == 0) { Keep(); continue; }
                    foreach (GroundSurfacePartitioner.Triangle piece in GroundSurfacePartitioner.SubtractRect(source, cavity))
                    { Append(piece.A, false); Append(piece.B, false); Append(piece.C, false); }
                    foreach (GroundSurfacePartitioner.Triangle piece in inside)
                    { Append(piece.A, true); Append(piece.B, true); Append(piece.C, true); }
                    void Keep() { kept.Add(a); kept.Add(b); kept.Add(c); }
                    void Append(GroundSurfacePartitioner.Vertex vertex, bool belowFloor)
                    {
                        Vector3 local = vertex.Position;
                        if (belowFloor) local.y = -VillageWorkroomPlan.TerrainBedDepth;
                        kept.Add(positions.Count);
                        positions.Add(centre + rotation * local);
                        normals.Add(belowFloor ? Vector3.up : rotation * vertex.Normal);
                        uvs.Add(vertex.Uv0);
                        if (hasRoad) road.Add(vertex.RoadCoordinates);
                    }
                }
            }
            mesh.indexFormat = positions.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            mesh.SetVertices(positions); mesh.SetNormals(normals); mesh.SetUVs(0, uvs);
            if (hasRoad) mesh.SetUVs(3, road);
            for (int material = 0; material < result.Length; material++) mesh.SetTriangles(result[material], material);
            mesh.RecalculateBounds();

            GroundSurfacePartitioner.Vertex Pack(int index) => new GroundSurfacePartitioner.Vertex(
                inverse * (positions[index] - centre), inverse * normals[index], uvs[index],
                hasRoad ? road[index] : Vector4.zero, Color.white);
        }

        /// <summary>
        /// The classification rule at one point, pure, so the mesh test can
        /// re-derive every cell from the plan. One term: the cableway cut
        /// is carved out of the wall and stays part of it.
        /// </summary>
        internal static bool IsRiseCellCentre(
            AlpineVillagePlan plan,
            Vector2 centre)
        {
            return AlpineVillageTerrainSampler.SampleRidgeRise(
                plan,
                centre) > 0f;
        }

        private static void AppendCell(
            List<int> triangles,
            int origin,
            int columns)
        {
            int nearRight = origin + 1;
            int farLeft = origin + columns + 1;
            int farRight = farLeft + 1;
            triangles.Add(origin);
            triangles.Add(farLeft);
            triangles.Add(nearRight);
            triangles.Add(nearRight);
            triangles.Add(farLeft);
            triangles.Add(farRight);
        }

        /// <summary>
        /// The visible half of every traversal branch. The physical terrain
        /// remains the collider; these lifted ribbons are only compacted soil
        /// and snow, sampled from the same ground under each metre.
        /// </summary>
        private static void BuildPathSurfaces(
            Transform parent,
            AlpineVillagePlan plan)
        {
            var root = new GameObject("Visible Village Paths");
            root.transform.SetParent(parent, false);
            IReadOnlyList<AlpineVillagePathDescriptor> paths =
                AlpineVillagePathPlanner.Create(plan);
            AlpineVillagePathSurfaceBuilder.Build(
                root.transform, plan, paths, LaneColor);
        }

        /// <summary>
        /// The snow lying beside every trodden route, as one mesh.
        ///
        /// The ground the village stands on is sampled on a `2 m` grid, and a
        /// two-metre quad cannot hold a drift - so this is not a term in the
        /// height contract but its own skin laid over it, dense where it needs
        /// to be and nowhere else. That split is what makes the feature cheap:
        /// <see cref="AlpineVillageTerrainSampler"/> is untouched, and with it
        /// the collider, the shelves, the cableway brink and the walkable
        /// mask.
        ///
        /// IT CARRIES NO COLLIDER, deliberately. The hero walks the same flat
        /// ground he always did and the snow closes over his shins, which is
        /// both the cheapest and the most honest way to read deep snow -
        /// planar velocity is read back from achieved movement, so ground he
        /// could catch a boot on would read as a crawl.
        /// </summary>
        private static IEnumerable<CompositionStep> BuildSnowDrifts(
            Transform parent,
            AlpineVillagePlan plan,
            Action<AlpineVillageSnowTreading> completed)
        {
            Stopwatch stageTimer = Stopwatch.StartNew();
            IReadOnlyList<AlpineVillagePathDescriptor> paths =
                AlpineVillagePathPlanner.Create(plan);
            var vertices = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();
            // Kept beside the vertices so the treading pass can lower each
            // one back towards its own ground without re-deriving anything.
            var grounds = new List<float>();
            var depths = new List<float>();

            // Three stages, because each asks the depth field a different
            // number of times: the ribbons per station, the field per cell,
            // and the cull only per triangle it is about to keep.
            AppendLaneDrifts(
                plan, paths, vertices, uvs, triangles, grounds, depths);
            for (int index = 0; index < paths.Count; index++)
            {
                if (index % 8 == 0)
                {
                    stageTimer.Stop();
                    yield return new CompositionStep("snow_ribbons", .27f + .02f * index / paths.Count);
                    stageTimer.Start();
                }
                AppendPathDrifts(
                    plan,
                    paths,
                    paths[index],
                    vertices,
                    uvs,
                    triangles,
                    grounds,
                    depths);
            }

            double ribbonsMs = stageTimer.Elapsed.TotalMilliseconds;
            stageTimer.Restart();
            foreach (var step in AppendSnowField(plan, paths, vertices, uvs, triangles, grounds, depths))
            {
                stageTimer.Stop();
                yield return step;
                stageTimer.Start();
            }
            AppendJunctionSnowPatches(
                plan, paths, vertices, uvs, triangles, grounds, depths);
            double fieldMs = stageTimer.Elapsed.TotalMilliseconds;
            yield return new CompositionStep("snow_water", .39f);
            stageTimer.Restart();

            if (plan.Brook != null)
            {
                // Depth samples alone cannot keep a coarse snow triangle
                // from bridging the water. Reject its whole XZ bounding circle
                // near wet ground; the existing snow-coloured terrain remains
                // underneath. Keep vertex indices intact for snow treading.
                const float WetGroundMargin = 0.20f;
                int kept = 0;
                for (int index = 0; index < triangles.Count; index += 3)
                {
                    if (index > 0 && index % 12288 == 0)
                    {
                        stageTimer.Stop();
                        yield return new CompositionStep("snow_water", .39f + .01f * index / triangles.Count);
                        stageTimer.Start();
                    }
                    Vector3 first = vertices[triangles[index]];
                    Vector3 second = vertices[triangles[index + 1]];
                    Vector3 third = vertices[triangles[index + 2]];
                    var a = new Vector2(first.x, first.z);
                    var b = new Vector2(second.x, second.z);
                    var c = new Vector2(third.x, third.z);
                    Vector2 centre = (a + b + c) / 3f;
                    float radius = Mathf.Sqrt(Mathf.Max(
                        (a - centre).sqrMagnitude,
                        Mathf.Max((b - centre).sqrMagnitude,
                            (c - centre).sqrMagnitude)));
                    if (plan.Brook.DistanceOutsideWetGround(centre) <=
                        radius + WetGroundMargin ||
                        plan.Expansion.DistanceOutsideLodge(centre) <= radius + .12f)
                    {
                        continue;
                    }

                    triangles[kept++] = triangles[index];
                    triangles[kept++] = triangles[index + 1];
                    triangles[kept++] = triangles[index + 2];
                }
                triangles.RemoveRange(kept, triangles.Count - kept);
            }

            CutWorkroomSnow(plan, vertices, uvs, triangles, grounds, depths);
            CompactSnowVertices(vertices, uvs, triangles, grounds, depths);
            Func<Vector2, float> asphaltWeight = AlpineVillageRoadSurfaceBuilder.CreateSnowAsphaltSampler(plan);
            var surfaceControls = new List<Color>(vertices.Count);
            var pavedYards = new List<AlpineVillageAbandonedPlot>();
            foreach (AlpineVillageAbandonedPlot plot in plan.Expansion.Abandonment.Plots)
                if (plot.Yard != null && !plot.Yard.StartsWith("Household", StringComparison.Ordinal))
                    pavedYards.Add(plot);
            // Imported paving is above the terrain shelf. Keep both the
            // visible snow and its treading floor above that same surface;
            // changing only initial vertex height would fail on the next stamp.
            for (int index = 0; index < vertices.Count; index++)
            {
                if (index % 1024 == 0)
                {
                    stageTimer.Stop();
                    yield return new CompositionStep("snow_surface", .40f + .04f * index / vertices.Count);
                    stageTimer.Start();
                }
                Vector3 vertex = vertices[index];
                Vector2 point = new Vector2(vertex.x, vertex.z);
                Vector2 local = plan.Expansion.ToLocal(point);
                float asphalt = asphaltWeight(point);
                // Untouched field rests on the terrain's WindSnow sheet, not
                // hidden soil. Only a real route/junction/road may reveal dirt
                // or asphalt when its lying snow becomes thin.
                float reveal = asphalt > 0f || AlpineVillagePathPlanner.MeasureDistanceOutsideTrodden(
                    plan, paths, point, out _) <= 0f ? 1f : 0f;
                foreach (AlpineVillageAbandonedPlot plot in pavedYards)
                {
                    if (reveal <= 0f) break;
                    reveal = Mathf.Min(reveal, Mathf.SmoothStep(0f, 1f,
                        plot.OutsideYard(local) / (AlpineVillageSnowDrift.FieldCellSize * 1.5f)));
                }
                float support = plan.Expansion.Abandonment.SampleSnowSupport(point, grounds[index]);
                if (support > grounds[index] + .001f) reveal = 0f;
                surfaceControls.Add(new Color(0f, 0f, asphalt, reveal));
                if (depths[index] <= 0f) continue;
                vertex.y += support - grounds[index];
                vertices[index] = vertex;
                grounds[index] = support;
            }
            double cullMs = stageTimer.Elapsed.TotalMilliseconds;
            if (triangles.Count == 0) yield break;

            yield return new CompositionStep("snow_mesh", .44f);
            stageTimer.Restart();

            var mesh = new Mesh
            {
                name = "Alpine Village Snow Drifts",
                indexFormat = vertices.Count > 65000
                    ? IndexFormat.UInt32
                    : IndexFormat.UInt16
            };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            mesh.SetColors(surfaceControls);
            mesh.SetTriangles(triangles, 0);
            AlpineVillageRoadSurfaceBuilder.AssignSnowRoadCoordinates(mesh, plan, vertices);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            double uploadMs = stageTimer.Elapsed.TotalMilliseconds;
            ReportTerrainMesh(
                mesh.name,
                mesh,
                ribbonsMs + fieldMs + cullMs + uploadMs,
                0d,
                GameLog.Field("ribbons_ms", ribbonsMs),
                GameLog.Field("field_ms", fieldMs),
                GameLog.Field("cull_ms", cullMs),
                GameLog.Field("upload_ms", uploadMs));

            var host = new GameObject(SnowDriftObjectName);
            host.transform.SetParent(parent, false);
            host.AddComponent<MeshFilter>().sharedMesh = mesh;
            host.AddComponent<RuntimeGeneratedMeshOwner>().Initialize(mesh);
            MeshRenderer renderer = host.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = RuntimePrimitiveFactory.DefaultMaterial;
            // A `0.45 m` lip casting into a `640x360` frame is acne, not
            // shape; the ground under it carries the shadow it already had.
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = true;
            // The floor's own sheet and tint, so the drift is the ground
            // getting deeper rather than a second material lying on it.
            VillageSurfaceAppearance.ApplyCombined(
                renderer,
                AlpineVillageRidgeAppearance.Surface,
                SnowColor,
                0);
            GroundSurfaceAppearance.EnableVertexData(renderer, 0);
            GroundSurfaceCoordinates.Enable(renderer, 0);
            GroundSurfaceAppearance.SetSnowJunctions(renderer, plan, 0);
            var snowProperties = new MaterialPropertyBlock();
            renderer.GetPropertyBlock(snowProperties, 0);
            snowProperties.SetColor("_GroundSubstrateColor", VillageSurfaceAppearance.CreateDisplayTint(
                LaneColor, MountainRoadSurfaceKind.ForestFloor));
            renderer.SetPropertyBlock(snowProperties, 0);

            // The snow keeps its own vertices so a boot can press them. It
            // is armed here and given its walker by the scene root, because
            // the builder has no player and must not wait for one.
            AlpineVillageSnowTreading treading =
                host.AddComponent<AlpineVillageSnowTreading>();
            treading.Initialize(
                mesh,
                vertices.ToArray(),
                grounds.ToArray(),
                depths.ToArray(),
                null,
                null);
            completed(treading);
        }

        private static void CutWorkroomSnow(AlpineVillagePlan plan, List<Vector3> vertices,
            List<Vector2> uvs, List<int> triangles, List<float> grounds, List<float> depths)
        {
            AlpineVillagePlotDescriptor house = null;
            foreach (AlpineVillagePlotDescriptor plot in plan.Plots)
                if (plot.StableId == VillageWorkroomPlan.HouseId) { house = plot; break; }
            if (house == null) return;

            // Zero depth at a sampled foundation does not prevent the coarse
            // triangle beside it from rising through the occupied floor. Cut
            // only under the real plinth, retaining every exterior fragment on
            // its original plane. Ground/depth must be interpolated with UVs:
            // treading and refill still own the resulting vertices afterwards.
            Quaternion rotation = Quaternion.LookRotation(house.Facing);
            Quaternion inverse = Quaternion.Inverse(rotation);
            Vector3 centre = house.GroundCenter;
            Rect broad = house.BoundsXZ;
            Vector2 half = Vector2.Scale(house.FootprintSize, new Vector2(.475f, .445f));
            Rect cut = Rect.MinMaxRect(-half.x, -half.y, half.x, half.y);
            var added = new List<int>();
            int kept = 0;
            int count = triangles.Count;
            for (int index = 0; index < count; index += 3)
            {
                int a = triangles[index], b = triangles[index + 1], c = triangles[index + 2];
                Vector3 first = vertices[a], second = vertices[b], third = vertices[c];
                if (Mathf.Max(first.x, Mathf.Max(second.x, third.x)) <= broad.xMin ||
                    Mathf.Min(first.x, Mathf.Min(second.x, third.x)) >= broad.xMax ||
                    Mathf.Max(first.z, Mathf.Max(second.z, third.z)) <= broad.yMin ||
                    Mathf.Min(first.z, Mathf.Min(second.z, third.z)) >= broad.yMax)
                { Keep(); continue; }

                var source = new GroundSurfacePartitioner.Triangle(Pack(a), Pack(b), Pack(c), 0);
                List<GroundSurfacePartitioner.Triangle> outside = GroundSurfacePartitioner.SubtractRect(source, cut);
                if (outside.Count == 1 && outside[0].A.Position.Equals(source.A.Position) &&
                    outside[0].B.Position.Equals(source.B.Position) && outside[0].C.Position.Equals(source.C.Position))
                { Keep(); continue; }
                foreach (GroundSurfacePartitioner.Triangle piece in outside)
                { Append(piece.A); Append(piece.B); Append(piece.C); }

                void Keep()
                { triangles[kept++] = a; triangles[kept++] = b; triangles[kept++] = c; }
            }
            triangles.RemoveRange(kept, triangles.Count - kept);
            triangles.AddRange(added);

            GroundSurfacePartitioner.Vertex Pack(int index) => new GroundSurfacePartitioner.Vertex(
                inverse * (vertices[index] - centre), Vector3.up, uvs[index],
                new Vector4(grounds[index], depths[index], 0f, 0f), Color.white);
            void Append(GroundSurfacePartitioner.Vertex vertex)
            {
                added.Add(vertices.Count);
                vertices.Add(centre + rotation * vertex.Position);
                uvs.Add(vertex.Uv0);
                grounds.Add(vertex.RoadCoordinates.x);
                depths.Add(vertex.RoadCoordinates.y);
            }
        }

        private static void CompactSnowVertices(List<Vector3> vertices, List<Vector2> uvs,
            List<int> triangles, List<float> grounds, List<float> depths)
        {
            // A rectangular sampling envelope includes closed ridges and the
            // space between valleys. Unrendered points must not enlarge every
            // subsequent footprint update or mesh upload.
            var used = new bool[vertices.Count];
            foreach (int index in triangles) used[index] = true;
            var remap = new int[vertices.Count];
            int kept = 0;
            for (int index = 0; index < vertices.Count; index++)
            {
                if (!used[index]) continue;
                remap[index] = kept;
                vertices[kept] = vertices[index];
                uvs[kept] = uvs[index];
                grounds[kept] = grounds[index];
                depths[kept++] = depths[index];
            }
            for (int index = 0; index < triangles.Count; index++) triangles[index] = remap[triangles[index]];
            int removed = vertices.Count - kept;
            vertices.RemoveRange(kept, removed);
            uvs.RemoveRange(kept, removed);
            grounds.RemoveRange(kept, removed);
            depths.RemoveRange(kept, removed);
        }

        /// <summary>The old shoulders follow individual route ends. Replace
        /// them around each common junction with one dense field sampling its
        /// shared contour, including the snowy corners between the mouths.</summary>
        private static void AppendJunctionSnowPatches(
            AlpineVillagePlan plan,
            IReadOnlyList<AlpineVillagePathDescriptor> paths,
            List<Vector3> vertices,
            List<Vector2> uvs,
            List<int> triangles,
            List<float> grounds,
            List<float> depths)
        {
            const float cell = .35f;
            const float edgeBlend = 1.5f;
            float margin = AlpineVillageSnowDrift.RibbonReach + AlpineVillageSnowDrift.FieldCellSize;
            var patches = new List<Rect>(plan.Expansion.Junctions.Count);
            foreach (AlpineVillageJunctionPlan junction in plan.Expansion.Junctions)
            {
                Rect bounds = junction.Bounds;
                Rect patch = Rect.MinMaxRect(bounds.xMin - margin, bounds.yMin - margin,
                    bounds.xMax + margin, bounds.yMax + margin);
                foreach (Rect previous in patches)
                    if (previous.Overlaps(patch))
                        throw new InvalidOperationException("Village junction snow patches overlap at " + junction.StableId);
                patches.Add(patch);
            }
            if (patches.Count == 0) return;

            // Preserve only triangles crossing the outer seam or lying beyond
            // it. The interior has one mesh, rather than stacked old ribbons.
            int kept = 0;
            for (int index = 0; index < triangles.Count; index += 3)
            {
                bool replaced = false;
                foreach (Rect patch in patches)
                    if (Inside(patch, vertices[triangles[index]]) &&
                        Inside(patch, vertices[triangles[index + 1]]) &&
                        Inside(patch, vertices[triangles[index + 2]]))
                    { replaced = true; break; }
                if (replaced) continue;
                triangles[kept++] = triangles[index];
                triangles[kept++] = triangles[index + 1];
                triangles[kept++] = triangles[index + 2];
            }
            triangles.RemoveRange(kept, triangles.Count - kept);

            foreach (Rect patch in patches)
            {
                int columns = Mathf.Max(1, Mathf.CeilToInt(patch.width / cell));
                int rows = Mathf.Max(1, Mathf.CeilToInt(patch.height / cell));
                int origin = vertices.Count;
                for (int row = 0; row <= rows; row++)
                for (int column = 0; column <= columns; column++)
                {
                    var point = new Vector2(Mathf.Lerp(patch.xMin, patch.xMax, column / (float)columns),
                        Mathf.Lerp(patch.yMin, patch.yMax, row / (float)rows));
                    float depth = AlpineVillageSnowDrift.SampleDepth(plan, paths, point);
                    bool bare = depth <= .0005f;
                    // Positive edge samples must share the same ground too:
                    // an analytic shelf above a coarse terrain triangle would
                    // pull the adjoining bare snow face through the asphalt.
                    float ground = AlpineVillageTerrainSampler.SampleMeshHeight(plan, point);
                    float height = bare ? ground - AlpineVillageSnowDrift.ToeBurial : ground + depth;
                    float edgeDistance = Mathf.Min(point.x - patch.xMin, patch.xMax - point.x,
                        point.y - patch.yMin, patch.yMax - point.y);
                    // Remaining old triangles cover this seam. Sink the new
                    // field under them with the same burial as the outer field.
                    height -= AlpineVillageSnowDrift.FieldBurial *
                        (1f - Mathf.SmoothStep(0f, 1f, edgeDistance / edgeBlend));
                    vertices.Add(new Vector3(point.x, height, point.y));
                    uvs.Add(AlpineVillageRidgeAppearance.CreateWorldUv(point));
                    grounds.Add(ground);
                    depths.Add(Mathf.Max(0f, height - ground));
                }
                for (int row = 0; row < rows; row++)
                for (int column = 0; column < columns; column++)
                {
                    int corner = origin + row * (columns + 1) + column;
                    triangles.Add(corner);
                    triangles.Add(corner + columns + 1);
                    triangles.Add(corner + 1);
                    triangles.Add(corner + 1);
                    triangles.Add(corner + columns + 1);
                    triangles.Add(corner + columns + 2);
                }
            }

            bool Inside(Rect bounds, Vector3 point) => point.x >= bounds.xMin && point.x <= bounds.xMax &&
                point.z >= bounds.yMin && point.z <= bounds.yMax;
        }

        /// <summary>
        /// The lying snow everywhere the routes do not reach.
        ///
        /// The fitted ribbons carry everything that BENDS - the rise out of
        /// each trodden edge, which has to follow its route exactly - and
        /// this carries the flat remainder, where the depth has already
        /// saturated and only the world-space undulation moves it. So the
        /// pitch is set by that undulation's `15 m` waves rather than by
        /// anything near a route, and a cell whose centre the ribbons already
        /// cover is never emitted at all.
        ///
        /// The one cell of deliberate overlap is what closes the join: both
        /// surfaces are at full depth there, so the sheet is drawn
        /// <see cref="AlpineVillageSnowDrift.FieldBurial"/> under its own
        /// height and the fitted ribbon always wins.
        /// </summary>
        private static IEnumerable<CompositionStep> AppendSnowField(
            AlpineVillagePlan plan,
            IReadOnlyList<AlpineVillagePathDescriptor> paths,
            List<Vector3> vertices,
            List<Vector2> uvs,
            List<int> triangles,
            List<float> grounds,
            List<float> depths)
        {
            Rect bowl = plan.TerrainBounds;
            float outset = AlpineVillageTerrainSampler.RidgeStandoff;
            float cell = AlpineVillageSnowDrift.FieldCellSize;
            var bounds = Rect.MinMaxRect(
                bowl.xMin - outset,
                bowl.yMin - outset,
                bowl.xMax + outset,
                bowl.yMax + outset);
            int columns = Mathf.Max(1, Mathf.CeilToInt(bounds.width / cell));
            int rows = Mathf.Max(1, Mathf.CeilToInt(bounds.height / cell));

            // Select the same cells before sampling heights. The expanded
            // bowl's rectangular envelope contains large ridges and gaps;
            // their unused vertices used to run the complete snow/ground
            // samplers, only to be discarded by CompactSnowVertices below.
            var used = new bool[(rows + 1) * (columns + 1)];
            var fieldTriangles = new List<int>();
            for (int row = 0; row < rows; row++)
            {
                if (row % 4 == 0)
                    yield return new CompositionStep("snow_cells", .29f + .04f * row / rows);
                for (int column = 0; column < columns; column++)
                {
                    var centre = new Vector2(
                        bounds.xMin +
                        bounds.width * ((column + 0.5f) / columns),
                        bounds.yMin +
                        bounds.height * ((row + 0.5f) / rows));
                    if (AlpineVillageTerrainSampler.SampleRidgeRise(plan, centre) > 0f ||
                        plan.Expansion.DistanceOutsideLodge(centre) < cell)
                    {
                        continue;
                    }

                    float outside = AlpineVillagePathPlanner
                        .MeasureDistanceOutsideTrodden(
                            plan,
                            paths,
                            centre,
                            out _);
                    if (outside <
                        AlpineVillageSnowDrift.RibbonReach - cell)
                    {
                        continue;
                    }

                    int corner = row * (columns + 1) + column;
                    used[corner] = used[corner + 1] = true;
                    used[corner + columns + 1] = used[corner + columns + 2] = true;
                    fieldTriangles.Add(corner);
                    fieldTriangles.Add(corner + columns + 1);
                    fieldTriangles.Add(corner + 1);
                    fieldTriangles.Add(corner + 1);
                    fieldTriangles.Add(corner + columns + 1);
                    fieldTriangles.Add(corner + columns + 2);
                }
            }

            // Keep the original row-major order and vertex arithmetic. The
            // final compacted mesh, including treading indices, is unchanged.
            var remap = new int[used.Length];
            for (int row = 0; row <= rows; row++)
            {
                if (row % 4 == 0)
                    yield return new CompositionStep("snow_heights", .33f + .06f * row / rows);
                for (int column = 0; column <= columns; column++)
                {
                    int index = row * (columns + 1) + column;
                    if (!used[index]) continue;
                    remap[index] = vertices.Count;
                    var point = new Vector2(
                        bounds.xMin + bounds.width * (column / (float)columns),
                        bounds.yMin + bounds.height * (row / (float)rows));
                    float depth = AlpineVillageSnowDrift.SampleDepth(plan, paths, point);
                    // Neighboring vertices must share the rendered ground
                    // plane even when their depths differ across an edge.
                    float ground = AlpineVillageTerrainSampler.SampleMeshHeight(plan, point);
                    float height = ground + depth - AlpineVillageSnowDrift.FieldBurial;
                    vertices.Add(new Vector3(point.x, height, point.y));
                    grounds.Add(ground);
                    depths.Add(Mathf.Max(0f, height - ground));
                    uvs.Add(AlpineVillageRidgeAppearance.CreateWorldUv(point));
                }
            }
            foreach (int index in fieldTriangles) triangles.Add(remap[index]);
        }

        /// <summary>
        /// Both shoulders of the street. The lane's own plan samples are used
        /// rather than a re-walk: they already carry the carriageway's width
        /// and its right vector at every metre.
        /// </summary>
        private static void AppendLaneDrifts(
            AlpineVillagePlan plan,
            IReadOnlyList<AlpineVillagePathDescriptor> paths,
            List<Vector3> vertices,
            List<Vector2> uvs,
            List<int> triangles,
            List<float> grounds,
            List<float> depths)
        {
            IReadOnlyList<AlpineVillageLaneSample> samples =
                plan.Lane.Samples;
            for (int side = -1; side <= 1; side += 2)
            {
                var stations = new List<DriftStation>(samples.Count);
                for (int index = 0; index < samples.Count; index++)
                {
                    AlpineVillageLaneSample sample = samples[index];
                    Vector3 outward = sample.Right * side;
                    Vector3 edge = sample.Position +
                                   outward * (sample.Width * 0.5f);
                    stations.Add(new DriftStation(
                        new Vector2(edge.x, edge.z),
                        new Vector2(outward.x, outward.z).normalized));
                }

                AppendDriftStrip(
                    plan,
                    paths,
                    stations,
                    side < 0,
                    vertices,
                    uvs,
                    triangles,
                    grounds,
                    depths);
            }
        }

        private static void AppendPathDrifts(
            AlpineVillagePlan plan,
            IReadOnlyList<AlpineVillagePathDescriptor> paths,
            AlpineVillagePathDescriptor path,
            List<Vector3> vertices,
            List<Vector2> uvs,
            List<int> triangles,
            List<float> grounds,
            List<float> depths)
        {
            Vector3 direction = path.End - path.Start;
            direction.y = 0f;
            if (direction.sqrMagnitude <= 0.000001f)
            {
                return;
            }

            direction.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, direction).normalized;
            int steps = Mathf.Max(
                1,
                Mathf.CeilToInt(
                    path.LengthXZ /
                    AlpineVillageSnowDrift.PathSampleStep));
            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 outward = right * side;
                var stations = new List<DriftStation>(steps + 1);
                for (int step = 0; step <= steps; step++)
                {
                    float amount = step / (float)steps;
                    Vector3 centre = Vector3.Lerp(
                        path.Start,
                        path.End,
                        amount);
                    Vector3 edge = centre +
                                   outward * path.SurfaceHalfWidth;
                    stations.Add(new DriftStation(
                        new Vector2(edge.x, edge.z),
                        new Vector2(outward.x, outward.z).normalized));
                }

                AppendDriftStrip(
                    plan,
                    paths,
                    stations,
                    side < 0,
                    vertices,
                    uvs,
                    triangles,
                    grounds,
                    depths);
            }
        }

        /// <summary>
        /// One shoulder: four vertices per station, marched outward from the
        /// trodden edge. Every vertex asks the depth field for ITS OWN point
        /// rather than sharing the station's, which is what lets a drift
        /// pinch shut on its own where another route crosses under it.
        /// </summary>
        private static void AppendDriftStrip(
            AlpineVillagePlan plan,
            IReadOnlyList<AlpineVillagePathDescriptor> paths,
            List<DriftStation> stations,
            bool mirrored,
            List<Vector3> vertices,
            List<Vector2> uvs,
            List<int> triangles,
            List<float> grounds,
            List<float> depths)
        {
            if (stations.Count < 2)
            {
                return;
            }

            // Every station carries the same count, because the strip is
            // indexed as a grid. Exposure only stretches WHERE the offsets
            // fall, never how many there are.
            var offsets = new List<float>();
            AlpineVillageSnowDrift.AppendCrossSectionOffsets(1f, offsets);
            int across = offsets.Count;

            int origin = vertices.Count;
            for (int index = 0; index < stations.Count; index++)
            {
                DriftStation station = stations[index];
                float exposure = AlpineVillageSnowDrift.MeasureExposure(
                    plan,
                    station.Outward);
                AlpineVillageSnowDrift.AppendCrossSectionOffsets(
                    exposure,
                    offsets);
                for (int step = 0; step < across; step++)
                {
                    // The outer edge meets the field sheet, which is drawn
                    // under its own height so the ribbon wins their overlap.
                    // Sink that one with it, or the ribbon ends in a step the
                    // height of that burial, ringing every route.
                    AppendDriftVertex(
                        plan,
                        paths,
                        station,
                        offsets[Mathf.Min(step, offsets.Count - 1)],
                        step == across - 1,
                        vertices,
                        uvs,
                        grounds,
                        depths);
                }
            }

            for (int index = 0; index < stations.Count - 1; index++)
            {
                for (int step = 0; step < across - 1; step++)
                {
                    int a = origin + index * across + step;
                    int b = a + across;
                    int c = a + 1;
                    int d = b + 1;
                    if (mirrored)
                    {
                        // The outward axis flips with the shoulder, and with
                        // it the handedness; without this the far shoulder of
                        // every route is back-face culled and reads as a hole.
                        triangles.Add(a);
                        triangles.Add(c);
                        triangles.Add(b);
                        triangles.Add(c);
                        triangles.Add(d);
                        triangles.Add(b);
                        continue;
                    }

                    triangles.Add(a);
                    triangles.Add(b);
                    triangles.Add(c);
                    triangles.Add(c);
                    triangles.Add(b);
                    triangles.Add(d);
                }
            }
        }

        private static void AppendDriftVertex(
            AlpineVillagePlan plan,
            IReadOnlyList<AlpineVillagePathDescriptor> paths,
            DriftStation station,
            float offset,
            bool meetsTheField,
            List<Vector3> vertices,
            List<Vector2> uvs,
            List<float> grounds,
            List<float> depths)
        {
            Vector2 point = station.Edge + station.Outward * offset;
            float depth = AlpineVillageSnowDrift.SampleDepth(
                plan,
                paths,
                point);
            float ground = AlpineVillageTerrainSampler.SampleMeshHeight(plan, point);
            float height = depth <= 0.0005f
                ? ground - AlpineVillageSnowDrift.ToeBurial
                : ground + depth;
            if (meetsTheField)
            {
                height -= AlpineVillageSnowDrift.FieldBurial;
            }

            vertices.Add(new Vector3(point.x, height, point.y));
            grounds.Add(ground);
            depths.Add(Mathf.Max(0f, height - ground));
            // The ground's own planar UV, so the one sheet runs across the
            // toe at the pitch the snow beside it already has.
            uvs.Add(AlpineVillageRidgeAppearance.CreateWorldUv(point));
        }

        private readonly struct DriftStation
        {
            internal DriftStation(Vector2 edge, Vector2 outward)
            {
                Edge = edge;
                Outward = outward;
            }

            /// <summary>The trodden edge this shoulder starts from.</summary>
            internal Vector2 Edge { get; }

            /// <summary>Unit, away from the route.</summary>
            internal Vector2 Outward { get; }
        }

        /// <summary>
        /// The lane skin, laid as a ribbon over its own cut. Like the mountain
        /// road's asphalt it sits proud of the soil rather than relying on a
        /// coplanar cutout in it.
        /// </summary>
        private static GameObject BuildLane(
            Transform parent,
            AlpineVillagePlan plan)
        {
            IReadOnlyList<AlpineVillageLaneSample> samples =
                plan.Lane.Samples;
            float texturePitch = VillageSurfaceAppearance.GetRecipe(
                MountainRoadSurfaceKind.ForestFloor).MetersPerTile;
            // ACROSS AS WELL AS ALONG, and each vertex on its own ground.
            //
            // The skin used to be one quad the full `3.6 m` width, laid flat
            // at the plan's centreline height, while the ground under it is
            // the sampler's. Wherever a plot shelf lifted that ground the
            // terrain won the depth test and showed through as a pale wedge
            // with hard polygon edges lying across the street - reported as
            // snow on the path, and not snow at all: the same wedges are
            // there with the snow renderer off. Measured before this: `423`
            // of `2490` probes across the carriageway, the worst standing
            // `0.44 m` proud. Two vertices cannot follow a curve; the path
            // ribbons never showed it only because they are narrower.
            int across = LaneSkinCrossSteps + 1;
            var vertices = new Vector3[samples.Count * across];
            var uvs = new Vector2[vertices.Length];
            Stopwatch stageTimer = Stopwatch.StartNew();
            for (int index = 0; index < samples.Count; index++)
            {
                AlpineVillageLaneSample sample = samples[index];
                float half = sample.Width * 0.5f;
                for (int step = 0; step < across; step++)
                {
                    float side = Mathf.Lerp(
                        -half,
                        half,
                        step / (float)LaneSkinCrossSteps);
                    Vector3 point = sample.Position + sample.Right * side;
                    point.y = LaneSkinHeight(plan, point);
                    int vertex = index * across + step;
                    vertices[vertex] = point;
                    uvs[vertex] = new Vector2(
                        point.x / texturePitch,
                        point.z / texturePitch);
                }
            }

            var triangles =
                new int[(samples.Count - 1) * LaneSkinCrossSteps * 6];
            int cursor = 0;
            for (int index = 0; index < samples.Count - 1; index++)
            {
                for (int step = 0; step < LaneSkinCrossSteps; step++)
                {
                    int origin = index * across + step;
                    triangles[cursor++] = origin;
                    triangles[cursor++] = origin + across;
                    triangles[cursor++] = origin + 1;
                    triangles[cursor++] = origin + 1;
                    triangles[cursor++] = origin + across;
                    triangles[cursor++] = origin + across + 1;
                }
            }

            var mesh = new Mesh { name = "Alpine Village Lane" };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            double meshMs = stageTimer.Elapsed.TotalMilliseconds;

            var host = new GameObject("Village Lane");
            host.transform.SetParent(parent, false);
            host.AddComponent<MeshFilter>().sharedMesh = mesh;
            host.AddComponent<RuntimeGeneratedMeshOwner>().Initialize(mesh);
            MeshRenderer renderer = host.AddComponent<MeshRenderer>();
            renderer.sharedMaterial =
                RuntimePrimitiveFactory.DefaultMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = true;
            VillageSurfaceAppearance.ApplyCombined(
                renderer,
                MountainRoadSurfaceKind.ForestFloor,
                LaneColor);
            stageTimer.Restart();
            host.AddComponent<MeshCollider>().sharedMesh = mesh;
            FootstepGround.Stamp(host, FootstepGroundKind.Soil);
            ReportTerrainMesh(
                mesh.name,
                mesh,
                meshMs,
                stageTimer.Elapsed.TotalMilliseconds,
                GameLog.Field("sample_count", samples.Count));
            return host;
        }
        /// <summary>
        /// Where the lane skin sits over its own ground at one point.
        ///
        /// The lift has to clear more than the two surfaces disagree by: the
        /// terrain is drawn on a `2 m` grid and interpolates straight between
        /// samples, so across a shelf's curve its chord stands above the
        /// smooth height the skin is placed at. `SeamBurial` solves the same
        /// problem at the bowl's toe with the same order of number.
        /// </summary>
        private static float LaneSkinHeight(
            AlpineVillagePlan plan,
            Vector3 point)
        {
            var xz = new Vector2(point.x, point.z);
            return Mathf.Max(
                AlpineVillageTerrainSampler.SampleHeight(plan, xz),
                AlpineVillageTerrainSampler.SampleMeshHeight(plan, xz)) +
                LaneSkinLift;
        }

        /// <summary>
        /// Every plot, dressed from the authored village kit.
        ///
        /// The kit owns mass and material; the plan owns every opening a
        /// person uses and every collider gameplay touches. That split is the
        /// church's, and it is the reason a door is drawn here at real metre
        /// scale instead of being modelled into a cube that is stretched from
        /// a four-metre cottage to the seven-metre house at the top.
        /// </summary>
        private static void BuildPlots(
            Transform parent,
            AlpineVillagePlan plan,
            VillageAssetProvider kit,
            IDictionary<string, Transform> semanticObjects,
            ICollection<LockedDoorInteraction> houseDoors)
        {
            for (int index = 0; index < plan.Plots.Count; index++)
            {
                AlpineVillagePlotDescriptor plot = plan.Plots[index];
                var root = new GameObject("Village Plot - " + plot.StableId);
                root.transform.SetParent(parent, false);
                root.transform.SetPositionAndRotation(
                    plot.GroundCenter,
                    Quaternion.LookRotation(plot.Facing, Vector3.up));
                semanticObjects[plot.StableId] = root.transform;
                switch (plot.Kind)
                {
                    case AlpineVillagePlotKind.Spring:
                        BuildSpring(root.transform, plot, kit);
                        break;
                    default:
                        BuildBuilding(root.transform, plot, kit);
                        break;
                }

                // The mother's door is the one that opens, and it is built
                // with its destination further down. The chapel is a spur
                // errand rather than a home and keeps its plain threshold.
                if (plot.Kind == AlpineVillagePlotKind.House &&
                    !VillageResidentDoorPlan.IsResidentHouse(plot.StableId))
                {
                    houseDoors.Add(BuildHouseDoor(root.transform, plot));
                }
            }
        }

        /// <summary>
        /// Places one authored assembly into a plot.
        ///
        /// The meshes are normalized into a unit cube whose floor is the
        /// descriptor's ground, so the whole placement is one scale and one
        /// lift - no measuring, and nothing that can drift when the kit is
        /// re-authored.
        /// </summary>
        internal static void PlaceKitAssembly(
            Transform parent,
            VillageAssetProvider kit,
            VillageAssetKind kind,
            int variant,
            Vector2 footprint,
            float height,
            Func<VillageMeshRole, Color> tintFor,
            string residentHouseId = null)
        {
            VillageMeshRole[] roles = VillageAssetProvider.GetRoles(kind);
            for (int index = 0; index < roles.Length; index++)
            {
                VillageMeshRole role = roles[index];
                VillageMeshPart part = kit.GetPartOrThrow(
                    kind,
                    variant,
                    role);

                var host = new GameObject($"{kind} {role}");
                host.transform.SetParent(parent, false);
                host.transform.localPosition =
                    Vector3.up * (height * 0.5f);
                host.transform.localRotation = Quaternion.identity;
                host.transform.localScale = new Vector3(
                    footprint.x,
                    height,
                    footprint.y);
                Mesh mesh = part.Mesh;
                if (VillageResidentDoorAssets.TryGetShellPart(residentHouseId, role, out MeshFilter doorwayPart))
                {
                    host.transform.localPosition = doorwayPart.transform.position;
                    host.transform.localRotation = doorwayPart.transform.rotation;
                    host.transform.localScale = doorwayPart.transform.lossyScale;
                    mesh = doorwayPart.sharedMesh;
                }
                host.AddComponent<MeshFilter>().sharedMesh = mesh;
                MeshRenderer renderer = host.AddComponent<MeshRenderer>();
                renderer.sharedMaterial =
                    RuntimePrimitiveFactory.DefaultMaterial;
                renderer.shadowCastingMode = ShadowCastingMode.On;
                renderer.receiveShadows = true;
                if (kind == VillageAssetKind.House ||
                    kind == VillageAssetKind.TopHouse ||
                    kind == VillageAssetKind.FacadeDetail)
                {
                    VillageFacadeAppearance.Apply(
                        renderer, part.Surface, tintFor(role),
                        verticalTimber: kind == VillageAssetKind.FacadeDetail,
                        roofTimber: role == VillageMeshRole.Roof);
                }
                else
                {
                    VillageSurfaceAppearance.Apply(
                        renderer, part.Surface, tintFor(role));
                }
            }
        }

        private static readonly Color HeideHouseTimberColor =
            new Color(0.140f, 0.147f, 0.134f, 1f);
        private static readonly Color RenaissanceHouseTimberColor =
            new Color(0.160f, 0.166f, 0.150f, 1f);
        private static readonly Color MothersHouseTimberColor =
            new Color(0.235f, 0.240f, 0.222f, 1f);
        private static readonly Color HouseCourseTimberColor =
            new Color(0.090f, 0.100f, 0.090f, 1f);
        private static readonly Color RenaissancePlinthColor =
            new Color(0.340f, 0.350f, 0.327f, 1f);
        private static readonly Color HousePlinthColor =
            new Color(0.285f, 0.298f, 0.280f, 1f);
        private static readonly Color HouseRoofColor =
            new Color(0.130f, 0.139f, 0.130f, 1f);

        private static Color HouseTint(
            AlpineVillagePlotDescriptor plot,
            int houseVariant,
            VillageMeshRole role)
        {
            bool mothersHouse =
                plot.Kind == AlpineVillagePlotKind.MothersHouse;
            switch (role)
            {
                case VillageMeshRole.Roof:
                    return HouseRoofColor;
                case VillageMeshRole.Snow:
                    return SnowColor;
                case VillageMeshRole.Plinth:
                    if (mothersHouse)
                    {
                        return new Color(0.360f, 0.370f, 0.346f, 1f);
                    }
                    return !mothersHouse && houseVariant == 1
                        ? RenaissancePlinthColor
                        : HousePlinthColor;
                case VillageMeshRole.Chimney:
                    // The top-house generator groups its whitewashed side
                    // wing with the chimney so the timber body can keep the
                    // ordinary Walls role and surface family.
                    return mothersHouse
                        ? new Color(0.635f, 0.640f, 0.608f, 1f)
                        : ChimneyColor;
                case VillageMeshRole.Timber:
                case VillageMeshRole.Walls:
                    if (mothersHouse)
                    {
                        return MothersHouseTimberColor;
                    }

                    // Variant zero is the compact dark Heide house. Variant
                    // one is the taller Renaissance block house; both stay
                    // weathered timber, and light remains the only warmth.
                    return houseVariant == 0
                        ? HeideHouseTimberColor
                        : RenaissanceHouseTimberColor;
                default:
                    return TimberColor;
            }
        }

        private static Color ChapelTint(VillageMeshRole role)
        {
            switch (role)
            {
                case VillageMeshRole.Roof:
                    return RoofColor;
                case VillageMeshRole.Snow:
                    return SnowColor;
                case VillageMeshRole.Plinth:
                    return StoneColor;
                default:
                    return WhitewashColor;
            }
        }

        private static Color FacadeDetailTint(
            AlpineVillagePlotDescriptor plot,
            int houseVariant,
            int detailVariant,
            VillageMeshRole role)
        {
            switch (role)
            {
                case VillageMeshRole.Repair:
                    return plot.Kind == AlpineVillagePlotKind.MothersHouse
                        ? new Color(0.370f, 0.390f, 0.360f, 1f)
                        : houseVariant == 0
                            ? HousePlinthColor
                            : RenaissancePlinthColor;
                case VillageMeshRole.Bracket:
                    return RustColor;
                case VillageMeshRole.Shutters:
                    if (plot.Kind == AlpineVillagePlotKind.MothersHouse)
                    {
                        return FadedGreenColor;
                    }

                    if (houseVariant == 0)
                    {
                        return detailVariant % 2 == 0
                            ? FadedBlueColor
                            : FadedGreenColor;
                    }

                    return detailVariant % 2 == 0
                        ? FadedRedColor
                        : FadedGreenColor;
                default:
                    return TimberColor;
            }
        }

        /// <summary>
        /// A house, a chapel or the house at the top of the lane: authored
        /// shell, plan-drawn door and windows, and plan-derived collision.
        /// The mother's stepped footprint has one collider per built mass.
        ///
        /// The windows are the whole zone. They are emissive geometry and not
        /// a hundred point lights, because URP has an additional-light budget
        /// and a village has a great many windows; what lights the snow in
        /// front of a house is a handful of real lamps along the lane.
        /// </summary>
        private static void BuildBuilding(
            Transform parent,
            AlpineVillagePlotDescriptor plot,
            VillageAssetProvider kit)
        {
            bool chapel = plot.Kind == AlpineVillagePlotKind.Chapel;
            bool tallest = plot.Kind == AlpineVillagePlotKind.MothersHouse;
            VillageAssetKind kind = chapel
                ? VillageAssetKind.Chapel
                : tallest
                    ? VillageAssetKind.TopHouse
                    : VillageAssetKind.House;
            int variant =
                VillageAssetProvider.SelectVariant(kind, plot.StableId);

            // Where the WALL actually is, which is not where the plot's
            // footprint is. The authored shell stops short of its own cube so
            // the roof can overhang it, and hanging a door on the footprint
            // instead leaves it floating half a metre out in the snow with
            // its own shadow behind it. The mesh knows: ask it.
            var face = new Vector2(
                plot.FootprintSize.x * 0.5f,
                plot.FootprintSize.y * 0.5f);

            if (kit != null)
            {
                PlaceKitAssembly(
                    parent,
                    kit,
                    kind,
                    variant,
                    plot.FootprintSize,
                    plot.Height,
                    chapel ? (Func<VillageMeshRole, Color>)ChapelTint
                        : role => HouseTint(plot, variant, role),
                    VillageResidentDoorPlan.IsResidentHouse(plot.StableId) ? plot.StableId : null);
                if (!chapel && !tallest)
                {
                    // Roof pitch is unchanged along its ridge. Reversing or
                    // shortening the authored drift on that axis gives each
                    // house weathering independent of its architectural type.
                    Transform snow = parent.Find("House Snow");
                    if (snow != null)
                    {
                        uint weatherHash = CitySoundStableHash.SourceEvent(
                            0, plot.StableId + "/roof-snow", 0u);
                        Vector3 snowScale = snow.localScale;
                        float length = 0.92f +
                            (weatherHash % 7u) * 0.01f;
                        snowScale.z *= (weatherHash & 8u) == 0u
                            ? length
                            : -length;
                        snow.localScale = snowScale;
                    }
                }
                if (kit.TryGetPart(
                        kind,
                        variant,
                        VillageMeshRole.Walls,
                        out VillageMeshPart walls))
                {
                    Bounds local = walls.Mesh.bounds;
                    face = new Vector2(
                        Mathf.Max(
                            Mathf.Abs(local.min.x),
                            Mathf.Abs(local.max.x)) *
                        plot.FootprintSize.x,
                        local.max.z * plot.FootprintSize.y);

                    // The mother's whitewashed wing lives in the existing
                    // masonry Chimney bucket and reaches farther right than
                    // the timber Walls mesh. Side openings address the full
                    // authored envelope rather than the asymmetric body.
                    if (tallest && kit.TryGetPart(
                            kind,
                            variant,
                            VillageMeshRole.Chimney,
                            out VillageMeshPart wing))
                    {
                        Bounds wingBounds = wing.Mesh.bounds;
                        face.x = Mathf.Max(
                            face.x,
                            Mathf.Max(
                                Mathf.Abs(wingBounds.min.x),
                                Mathf.Abs(wingBounds.max.x)) *
                            plot.FootprintSize.x);
                    }
                }
            }
            else
            {
                // No kit, no village: a plain block so the composition can
                // still be walked and judged.
                Texture(
                    RuntimePrimitiveFactory.CreateBox(
                        "Fallback Massing",
                        parent,
                        Vector3.up * (plot.Height * 0.5f),
                        new Vector3(
                            plot.FootprintSize.x,
                            plot.Height,
                            plot.FootprintSize.y),
                        chapel ? WhitewashColor : TimberColor,
                        false),
                    chapel
                        ? MountainRoadSurfaceKind.Masonry
                        : MountainRoadSurfaceKind.Timber,
                    chapel ? WhitewashColor : TimberColor);
            }

            // Ordinary houses use plan shells. Door actions and mounted
            // inspections need the real wall face, inside the roof envelope;
            // only the already transformed wall/plinth/timber meshes collide.
            var collider = new GameObject("Physical Shell");
            collider.transform.SetParent(parent, false);
            if (VillageResidentDoorPlan.IsResidentHouse(plot.StableId) ||
                plot.StableId == "village-house-02" || plot.StableId == "village-house-10")
            {
                foreach (VillageMeshRole role in new[] { VillageMeshRole.Walls,
                             VillageMeshRole.Plinth, VillageMeshRole.Timber })
                {
                    MeshFilter mesh = parent.Find("House " + role).GetComponent<MeshFilter>();
                    mesh.gameObject.AddComponent<MeshCollider>().sharedMesh = mesh.sharedMesh;
                }
            }
            else if (tallest)
            {
                void AddMass(string name, Bounds bounds)
                {
                    var mass = new GameObject(name);
                    mass.transform.SetParent(collider.transform, false);
                    mass.transform.localPosition = bounds.center;
                    mass.AddComponent<BoxCollider>().size = bounds.size;
                }
                AddMass("Timber Body", AlpineVillagePlanner.MothersHouseTimberCollisionBounds);
                AddMass("Stone Wing", AlpineVillagePlanner.MothersHouseWingCollisionBounds);
            }
            else
            {
                collider.transform.localPosition =
                    Vector3.up * (plot.Height * 0.5f);
                BoxCollider box = collider.AddComponent<BoxCollider>();
                box.size = new Vector3(
                    plot.FootprintSize.x,
                    plot.Height,
                    plot.FootprintSize.y);
            }

            if (VillageResidentDoorPlan.IsResidentHouse(plot.StableId)) VillageResidentDoor.Create(parent, plot);
            else BuildDoor(parent, plot, chapel, face.y, kit);
            if (plot.StableId == VillageWorkroomPlan.HouseId) VillageWorkroomAssets.Create(parent, plot);
            if (chapel)
            {
                // No lit windows: the chapel has none, and nothing about it
                // may read as a place anyone is inside.
                return;
            }

            BuildFacadeDetail(parent, plot, kit, variant, face);
            BuildLitWindows(parent, plot, tallest, variant, face, kit);
            if (tallest || plot.StableId == "village-house-04" || plot.StableId == "village-house-08")
            {
                BuildWindowSnowPool(parent, plot, tallest, face.y);
            }
        }

        /// <summary>
        /// One close-read repair per house: old shutters, a patch of later
        /// whitewash and the iron bracket that has kept them up. It is an
        /// authored Blender assembly at real human scale, never stretched to
        /// fill the building descriptor.
        /// </summary>
        private static void BuildFacadeDetail(
            Transform parent,
            AlpineVillagePlotDescriptor plot,
            VillageAssetProvider kit,
            int houseVariant,
            Vector2 wallFace)
        {
            if (kit == null)
            {
                return;
            }

            int variant = VillageAssetProvider.SelectVariant(
                VillageAssetKind.FacadeDetail,
                plot.StableId);
            bool mothersHouse =
                plot.Kind == AlpineVillagePlotKind.MothersHouse;
            float across;
            float baseHeight;
            Vector2 footprint;
            float height;
            float facadeDirection = 1f;
            if (mothersHouse)
            {
                // The retained north-wall common-room opening on the timber
                // side keeps its repaired shutters at their original scale.
                Vector3 opening = MothersHouseInteriorLayoutPlanner.EastWindowPosition;
                across = plot.DoorAcrossOffset - opening.x;
                height = 1.74f;
                baseHeight = opening.y - height * 0.5f;
                footprint = new Vector2(4.02f, 0.18f);
                facadeDirection = -1f;
            }
            else if (houseVariant == 0)
            {
                bool leftWindow = variant % 2 == 0;
                across = wallFace.x * (leftWindow ? -0.36f : 0.24f);
                baseHeight = Mathf.Clamp(
                    plot.Height * 0.31f, 1.28f, 1.90f) +
                    (leftWindow ? 0f : 0.10f) - 0.55f;
                footprint = new Vector2(1.62f, 0.18f);
                height = 1.10f;
            }
            else
            {
                across = (variant % 2 == 0 ? 1f : -1f) *
                         wallFace.x * 0.52f;
                baseHeight = Mathf.Clamp(
                    plot.Height * 0.50f, 2.05f, 3.00f) - 0.64f;
                footprint = new Vector2(1.86f, 0.18f);
                height = 1.28f;
            }

            var anchor = new GameObject("Weathered Facade Detail");
            anchor.transform.SetParent(parent, false);
            anchor.transform.localPosition = new Vector3(
                across,
                baseHeight,
                mothersHouse
                    ? AlpineVillagePlanner.MothersHouseLocalDepthShift -
                      AlpineVillagePlanner.MothersHouseOriginalFacadeDepth - 0.09f
                    : facadeDirection * (wallFace.y + 0.09f));
            anchor.transform.localRotation = Quaternion.LookRotation(
                Vector3.forward * facadeDirection, Vector3.up);
            PlaceKitAssembly(
                anchor.transform,
                kit,
                VillageAssetKind.FacadeDetail,
                variant,
                footprint,
                height,
                role => FacadeDetailTint(
                    plot,
                    houseVariant,
                    variant,
                    role));
        }

        /// <summary>
        /// The door, at real metres.
        ///
        /// This is why the kit ships none. A door modelled into the
        /// normalized cube scales with the house, and these run from a four
        /// metre cottage to the seven metre one at the head of the lane - the
        /// same mesh would be a hatch on one and a barn opening on the other.
        /// </summary>
        private static void BuildDoor(
            Transform parent,
            AlpineVillagePlotDescriptor plot,
            bool chapel,
            float wallFace,
            VillageAssetProvider kit)
        {
            float half = wallFace;

            // The plan's, for every kind. It used to be the plan's only for
            // the mother's house and a mesh-variant guess for the rest,
            // which was survivable while nothing stood at these doors; now
            // the hero walks to one, and the leaf has to be where the plan
            // put the threshold, the dock and the path.
            float across = plot.DoorAcrossOffset;
            if (!chapel && kit != null)
            {
                BuildAuthoredDoor(parent, plot, kit, half);
                BuildDoorStep(parent, across, half);
                return;
            }

            var frame = RuntimePrimitiveFactory.CreateBox(
                "Door Frame",
                parent,
                new Vector3(
                    across,
                    DoorHeight * 0.5f + 0.06f,
                    half + 0.02f),
                new Vector3(DoorWidth + 0.22f, DoorHeight + 0.16f, 0.09f),
                StoneColor,
                false);
            Texture(
                frame,
                chapel
                    ? MountainRoadSurfaceKind.LayeredStone
                    : MountainRoadSurfaceKind.Timber,
                chapel ? StoneColor : DoorColor);

            Texture(
                RuntimePrimitiveFactory.CreateBox(
                    "Door Leaf",
                    parent,
                    new Vector3(
                        across,
                        DoorHeight * 0.5f,
                        half + 0.07f),
                    new Vector3(DoorWidth, DoorHeight, 0.07f),
                    DoorColor,
                    false),
                MountainRoadSurfaceKind.Timber,
                DoorColor);

            // The handle. Small, and the only part of a door anyone ever
            // touches - which is exactly why it is here: the leaf alone
            // reads as a panel, and a panel does not invite the key that
            // now does something at every house on the lane.
            float handleSide = across >= 0f ? 1f : -1f;
            Texture(
                RuntimePrimitiveFactory.CreateBox(
                    "Door Handle",
                    parent,
                    new Vector3(
                        across + handleSide * DoorWidth * 0.33f,
                        DoorHandleHeight,
                        half + 0.135f),
                    new Vector3(0.055f, 0.055f, 0.16f),
                    IronColor,
                    false),
                MountainRoadSurfaceKind.RustedIron,
                IronColor);

            BuildDoorStep(parent, across, half);
        }

        private static void BuildDoorStep(
            Transform parent,
            float across,
            float half)
        {
            // The same collider and metre dimensions serve authored and
            // fallback leaves. Door interaction docks remain plan-owned.
            GameObject step = RuntimePrimitiveFactory.CreateBox("Physical Door Step", parent,
                new Vector3(across, 0.05f, half + 0.28f), new Vector3(DoorWidth + 0.5f, 0.1f, 0.55f),
                StoneColor, true);
            RuntimePrimitiveFactory.ProfileStructuralBox(step, .018f);
            Texture(step, MountainRoadSurfaceKind.LayeredStone, StoneColor);
        }

        private static void BuildAuthoredDoor(
            Transform parent,
            AlpineVillagePlotDescriptor plot,
            VillageAssetProvider kit,
            float wallFace)
        {
            VillageMeshRole[] roles =
                VillageAssetProvider.GetRoles(VillageAssetKind.Door);
            for (int index = 0; index < roles.Length; index++)
            {
                VillageMeshRole role = roles[index];
                bool frame = role == VillageMeshRole.Timber;
                bool hardware = role == VillageMeshRole.Bracket;
                var part = new GameObject(frame ? "Door Frame"
                    : hardware ? "Door Handle" : "Door Leaf");
                part.transform.SetParent(parent, false);
                part.transform.localPosition = new Vector3(
                    plot.DoorAcrossOffset,
                    (DoorHeight + 0.16f) * 0.5f,
                    wallFace + 0.07f);
                // The authored leaf measures exactly 0.92 x 2.05 m inside
                // the wider frame. Only its hardware mirrors with the
                // existing handle-side rule; the dock and leaf never move.
                float handleSide = plot.DoorAcrossOffset >= 0f ? 1f : -1f;
                part.transform.localScale = new Vector3(
                    (DoorWidth + 0.22f) * (hardware ? handleSide : 1f),
                    DoorHeight + 0.16f,
                    0.32f);
                VillageMeshPart authored = kit.GetPartOrThrow(
                    VillageAssetKind.Door, 0, role);
                part.AddComponent<MeshFilter>().sharedMesh = authored.Mesh;
                MeshRenderer renderer = part.AddComponent<MeshRenderer>();
                renderer.shadowCastingMode = ShadowCastingMode.On;
                renderer.receiveShadows = true;
                VillageFacadeAppearance.Apply(
                    renderer, authored.Surface,
                    hardware ? IronColor : frame ? HouseCourseTimberColor : DoorColor,
                    verticalTimber: true);
            }
        }

        /// <summary>
        /// The standard door interaction, on a house that stays shut.
        ///
        /// It is <see cref="BuildMothersHouseEntrance"/> with the
        /// destination removed: the same trigger over the plan's threshold,
        /// the same plan-owned dock and facing, the same door gesture. Only
        /// the ending differs - one line instead of a scene load.
        ///
        /// Every position it uses is read from the plan rather than measured
        /// off the shell, so the trigger, the dock, the trodden path that
        /// arrives at it and the leaf the hero reaches for are the same four
        /// numbers. The dock keeps the plot shelf's own height, which is the
        /// only reason the gesture ever starts: a dock more than
        /// <see cref="PlayerMotor.InteractionVerticalTolerance"/> off the
        /// hero's root is refused in silence.
        /// </summary>
        private static LockedDoorInteraction BuildHouseDoor(
            Transform parent,
            AlpineVillagePlotDescriptor plot)
        {
            Vector3 dock = plot.DoorDockPosition +
                           Vector3.up * PlayerFactory.GroundedRootOffset;
            Vector3 interaction = plot.DoorGroundPosition +
                                  Vector3.up * DoorInteractionHeight;
            var host = new GameObject(HouseDoorObjectName);
            host.transform.SetParent(parent, false);
            host.transform.position = interaction;
            SphereCollider trigger = host.AddComponent<SphereCollider>();
            trigger.isTrigger = true;
            trigger.radius = AlpineVillagePlanner.HouseDoorTriggerRadius;

            LockedDoorInteraction door =
                host.AddComponent<LockedDoorInteraction>();
            door.Configure(HouseDoorPromptKey, VillageHouseholdCatalog.IsOccupied(plot.StableId)
                ? HouseDoorLockedKey : "alpine_village.house_door.abandoned");
            PlayerDoorActionTarget doorAction =
                host.AddComponent<PlayerDoorActionTarget>();
            doorAction.Configure(
                PlayerDoorActionPlan.CreateStationary(
                    interaction,
                    dock,
                    -plot.Facing));
            return door;
        }

        private static MothersHouseEntrance BuildMothersHouseEntrance(
            Transform parent,
            AlpineVillagePlotDescriptor house,
            Vector3 returnGroundPosition)
        {
            if (house == null ||
                house.Kind != AlpineVillagePlotKind.MothersHouse)
            {
                throw new ArgumentException(
                    "The village entrance requires the mother's house plan.",
                    nameof(house));
            }

            Vector3 dock = house.DoorDockPosition +
                           Vector3.up * PlayerFactory.GroundedRootOffset;
            Vector3 interaction = house.DoorGroundPosition +
                                  Vector3.up * DoorInteractionHeight;
            var entranceObject = new GameObject(
                "Interactive Mothers House Entrance");
            entranceObject.transform.SetParent(parent, false);
            entranceObject.transform.position = interaction;
            SphereCollider trigger =
                entranceObject.AddComponent<SphereCollider>();
            trigger.isTrigger = true;
            trigger.radius =
                AlpineVillagePlanner.MothersHouseEntranceTriggerRadius;

            MothersHouseEntrance entrance =
                entranceObject.AddComponent<MothersHouseEntrance>();
            entrance.Configure(
                returnGroundPosition +
                Vector3.up * PlayerFactory.GroundedRootOffset);
            PlayerDoorActionTarget doorAction =
                entranceObject.AddComponent<PlayerDoorActionTarget>();
            doorAction.Configure(
                PlayerDoorActionPlan.CreateStationary(
                    interaction,
                    dock,
                    -house.Facing));
            doorAction.BindTravel(DoorView.MotherIn, house.DoorGroundPosition + house.Facing * .07f);
            return entrance;
        }

        private static void BuildLitWindows(
            Transform parent,
            AlpineVillagePlotDescriptor plot,
            bool tallest,
            int houseVariant,
            Vector2 wallFace,
            VillageAssetProvider kit)
        {
            VillageHousehold household = VillageHouseholdCatalog.FindHouse(plot.StableId);
            var joinery = household != null && kit != null ? new VillageResidentialFrontages(parent, household) : null;
            void CreateWindow(
                Transform windowParent,
                Vector3 position,
                Vector3 dimensions)
            {
                AlpineVillageWorldBuilder.CreateWindow(
                    windowParent, position, dimensions, kit, lit: household?.Occupied ?? false);
                joinery?.Window(position, dimensions);
            }

            float half = wallFace.y;
            float halfWidth = wallFace.x;
            if (tallest)
            {
                // Interior +Z is north/inward, while plot +Z faces the
                // lane/south. Rotate the plan 180 degrees and align its
                // x=0 entry with the existing exterior door. The enlarged
                // envelope shifts the local depth origin by 0.45 m; each
                // opening projects onto its own timber/wing wall plane.
                // Widths, floors and positions along that wall stay exact.
                float leftFace = -halfWidth;
                float leftPlinthFace = leftFace;
                float plinthHead = 0f;
                float rightFace = halfWidth;
                if (kit != null)
                {
                    Bounds body = kit.GetPartOrThrow(VillageAssetKind.TopHouse,
                        0, VillageMeshRole.Walls).Mesh.bounds;
                    Bounds courses = kit.GetPartOrThrow(VillageAssetKind.TopHouse,
                        0, VillageMeshRole.Timber).Mesh.bounds;
                    Bounds wing = kit.GetPartOrThrow(VillageAssetKind.TopHouse,
                        0, VillageMeshRole.Chimney).Mesh.bounds;
                    Bounds plinth = kit.GetPartOrThrow(VillageAssetKind.TopHouse,
                        0, VillageMeshRole.Plinth).Mesh.bounds;
                    // The side courses project farther than the solid wall.
                    // Seat the reveal on their surface so they cannot stripe
                    // across the panes of the east-facing interior openings.
                    leftFace = Mathf.Min(body.min.x, courses.min.x) *
                        plot.FootprintSize.x;
                    leftPlinthFace = Mathf.Min(leftFace,
                        plinth.min.x * plot.FootprintSize.x);
                    plinthHead = (plinth.max.y + 0.5f) * plot.Height;
                    rightFace = wing.max.x * plot.FootprintSize.x;
                }

                foreach (MothersHouseWindowDescriptor opening in
                         MothersHouseInteriorLayoutPlanner.Windows)
                {
                    Vector3 interior = opening.CenterPosition;
                    bool sideWall = Mathf.Abs(opening.Outward.x) > 0.5f;
                    float casingBottom = interior.y - opening.Height / 0.804f * 0.5f;
                    float leftOpeningFace = casingBottom < plinthHead
                        ? leftPlinthFace : leftFace;
                    float depthShift = AlpineVillagePlanner.MothersHouseLocalDepthShift;
                    float wallExtension = Mathf.Abs(opening.WallPlane) -
                        MothersHouseInteriorLayoutPlanner.RoomDepth * 0.5f;
                    Vector3 position = sideWall
                        ? new Vector3(opening.Outward.x > 0f
                                ? leftOpeningFace - 0.03f : rightFace + 0.03f,
                            interior.y, depthShift - interior.z)
                        : new Vector3(plot.DoorAcrossOffset - interior.x,
                            interior.y, depthShift - opening.Outward.z *
                            (AlpineVillagePlanner.MothersHouseOriginalFacadeDepth +
                             wallExtension + 0.03f));
                    Vector3 dimensions = sideWall
                        ? new Vector3(0.05f, opening.Height, opening.Width)
                        : new Vector3(opening.Width, opening.Height, 0.05f);
                    var window = new GameObject(
                        "Mothers House Window - " + opening.StableId);
                    window.transform.SetParent(parent, false);
                    AlpineVillageWorldBuilder.CreateWindow(
                        window.transform, position, dimensions, kit,
                        exactOpening: true, frosted: opening.Frosted);
                    if (!opening.Frosted) joinery?.Window(position, dimensions);
                }
                joinery?.Finish();
                return;
            }

            if (houseVariant == 0)
            {
                // The compact Heide house keeps small, slightly irregular
                // openings in the timber block.
                float sill = Mathf.Clamp(
                    plot.Height * 0.31f,
                    1.28f,
                    1.90f);
                float[] across = { -0.36f, 0.24f };
                for (int side = -1; side <= 1; side += 2)
                {
                    for (int index = 0; index < across.Length; index++)
                    {
                        CreateWindow(
                            parent,
                            new Vector3(
                                halfWidth *
                                    (side > 0
                                        ? across[index]
                                        : -across[index]),
                                sill + index * 0.10f,
                                side * (half + 0.03f)),
                            new Vector3(0.60f, 0.74f, 0.05f));
                    }

                    if (plot.Height > 5.15f)
                    {
                        CreateWindow(
                            parent,
                            new Vector3(
                                side * halfWidth * 0.07f,
                                plot.Height * 0.62f,
                                side * (half + 0.03f)),
                            new Vector3(0.52f, 0.54f, 0.05f));
                    }
                }

                for (int side = -1; side <= 1; side += 2)
                {
                    CreateWindow(
                        parent,
                        new Vector3(
                            side * (halfWidth + 0.03f),
                            sill + (side > 0 ? 0.08f : 0f),
                            side * half * 0.12f),
                        new Vector3(0.05f, 0.72f, 0.58f));
                }

                joinery?.Finish();
                return;
            }

            // The Renaissance house exposes a high masonry base and a more
            // regular, denser window rhythm in the projecting timber floors.
            float upperSill = Mathf.Clamp(
                plot.Height * 0.50f,
                2.05f,
                3.00f);
            float[] regularAcross = { -0.52f, 0f, 0.52f };
            for (int side = -1; side <= 1; side += 2)
            {
                for (int index = 0; index < regularAcross.Length; index++)
                {
                    CreateWindow(
                        parent,
                        new Vector3(
                            halfWidth * regularAcross[index],
                            upperSill,
                            side * (half + 0.03f)),
                        new Vector3(0.68f, 0.82f, 0.05f));
                }

                if (plot.Height > 5f)
                {
                    CreateWindow(
                        parent,
                        new Vector3(
                            0f,
                            plot.Height * 0.66f,
                            side * (half + 0.03f)),
                        new Vector3(0.58f, 0.60f, 0.05f));
                }
            }

            for (int side = -1; side <= 1; side += 2)
            {
                for (int index = -1; index <= 1; index += 2)
                {
                    CreateWindow(
                        parent,
                        new Vector3(
                            side * (halfWidth + 0.03f),
                            upperSill,
                            index * half * 0.24f),
                        new Vector3(0.05f, 0.80f, 0.62f));
                }
            }
            joinery?.Finish();
        }

        /// <summary>
        /// Three windows in the whole village earn a real light. They point
        /// into the snow immediately in front of the wall, never into the air;
        /// every other pane remains emissive geometry on the same shared
        /// material.
        /// </summary>
        private static void BuildWindowSnowPool(
            Transform parent,
            AlpineVillagePlotDescriptor plot,
            bool summit,
            float wallFace)
        {
            var lightObject = new GameObject(
                summit ? "Summit Window Snow Pool" : "Window Snow Pool");
            lightObject.transform.SetParent(parent, false);
            Vector3 opening = MothersHouseInteriorLayoutPlanner.UpperSouthWindowPosition;
            lightObject.transform.localPosition = new Vector3(
                summit ? plot.DoorAcrossOffset - opening.x : 0f,
                summit ? opening.y : 1.55f,
                wallFace + 0.22f);
            lightObject.transform.localRotation = Quaternion.LookRotation(
                new Vector3(0f, summit ? -1.25f : -0.62f, 1f).normalized,
                Vector3.up);
            Light light = lightObject.AddComponent<Light>();
            light.type = LightType.Spot;
            light.color = new Color(1f, 0.75f, 0.46f);
            light.intensity = summit
                ? SummitWindowSnowPoolIntensity
                : WindowSnowPoolIntensity;
            light.range = summit ? 8.5f : 7.2f;
            light.spotAngle = summit ? 76f : 70f;
            light.innerSpotAngle = light.spotAngle * 0.42f;
            light.shadows = LightShadows.None;
            light.renderMode = LightRenderMode.ForcePixel;
            light.bounceIntensity = 0.08f;
        }

        /// <summary>
        /// The three close-read traces that make the old mine part of daily
        /// life: cable as a yard gate, rail as a ditch bridge, and the ordinary
        /// stone catch basin below the chapel pipe.
        /// </summary>
        private static void BuildVillageDressing(
            Transform parent,
            AlpineVillagePlan plan,
            VillageAssetProvider kit,
            IDictionary<string, Transform> semanticObjects)
        {
            AlpineVillagePlotDescriptor chapel = FindPlot(
                plan,
                AlpineVillagePlotKind.Chapel);
            Vector3 bowlGround = AlpineVillagePathPlanner
                .GetChapelSourceBowlPosition(plan, chapel);
            var bowl = new GameObject("Chapel Overflow Catch Basin");
            bowl.transform.SetParent(parent, false);
            bowl.transform.SetPositionAndRotation(
                bowlGround,
                Quaternion.LookRotation(chapel.Facing, Vector3.up));
            PlaceKitAssembly(
                bowl.transform,
                kit,
                VillageAssetKind.SourceBowl,
                0,
                new Vector2(1.15f, 0.75f),
                0.55f,
                _ => StoneColor);
            BoxCollider bowlCollider = bowl.AddComponent<BoxCollider>();
            bowlCollider.center = new Vector3(0f, 0.24f, 0f);
            bowlCollider.size = new Vector3(1.02f, 0.48f, 0.62f);
            semanticObjects[
                AlpineVillageDressingPlanner.SourceBowlOwnerStableId] =
                bowl.transform;

            AlpineVillagePlotDescriptor dogHouse = FindClosestHouse(
                plan,
                plan.Lane.Length *
                AlpineVillageDressingPlanner.DogHouseLaneFraction,
                1);
            Vector3 gateGround = AlpineVillageDressingPlanner
                .GetCableGatePosition(plan, dogHouse);
            var gate = new GameObject("Mine Cable Yard Gate");
            gate.transform.SetParent(parent, false);
            gate.transform.SetPositionAndRotation(
                gateGround,
                Quaternion.LookRotation(dogHouse.Facing, Vector3.up));
            PlaceKitAssembly(
                gate.transform,
                kit,
                VillageAssetKind.CableGate,
                0,
                new Vector2(3.2f, 0.42f),
                1.25f,
                role => role == VillageMeshRole.Cable
                    ? RustColor
                    : TimberColor);
            BoxCollider gateCollider = gate.AddComponent<BoxCollider>();
            gateCollider.center = new Vector3(0f, 0.62f, 0f);
            gateCollider.size = new Vector3(3.06f, 1.20f, 0.18f);
            semanticObjects[
                AlpineVillageDressingPlanner.CableGateOwnerStableId] =
                gate.transform;

            IReadOnlyList<AlpineVillagePathDescriptor> paths =
                AlpineVillagePathPlanner.Create(plan);
            for (int index = 0; index < paths.Count; index++)
            {
                AlpineVillagePathDescriptor path = paths[index];
                if (path.StableId != "village-adit-path-b")
                {
                    continue;
                }

                Vector3 bridgeGround = Vector3.Lerp(
                    path.Start,
                    path.End,
                    0.58f);
                bridgeGround.y = AlpineVillageTerrainSampler.SampleHeight(
                    plan,
                    new Vector2(bridgeGround.x, bridgeGround.z));
                Vector3 bridgeForward = path.End - path.Start;
                bridgeForward.y = 0f;
                bridgeForward.Normalize();
                var bridge = new GameObject("Mine Rail Ditch Bridge");
                bridge.transform.SetParent(parent, false);
                bridge.transform.SetPositionAndRotation(
                    bridgeGround,
                    Quaternion.LookRotation(bridgeForward, Vector3.up));
                PlaceKitAssembly(
                    bridge.transform,
                    kit,
                    VillageAssetKind.RailBridge,
                    0,
                    new Vector2(1.35f, 3.2f),
                    0.16f,
                    role => role == VillageMeshRole.Rails
                        ? RustColor
                        : TimberColor);
                BoxCollider collider = bridge.AddComponent<BoxCollider>();
                collider.center = new Vector3(0f, 0.02f, 0f);
                collider.size = new Vector3(1.22f, 0.04f, 3.0f);
                semanticObjects["village-rail-ditch-bridge"] =
                    bridge.transform;
                break;
            }
        }

        private static AlpineVillagePlotDescriptor FindPlot(
            AlpineVillagePlan plan,
            AlpineVillagePlotKind kind)
        {
            for (int index = 0; index < plan.Plots.Count; index++)
            {
                if (plan.Plots[index].Kind == kind)
                {
                    return plan.Plots[index];
                }
            }

            throw new InvalidOperationException(
                $"The village is missing its '{kind}' plot.");
        }

        private static AlpineVillagePlotDescriptor FindClosestHouse(
            AlpineVillagePlan plan,
            float laneDistance,
            int side)
        {
            AlpineVillagePlotDescriptor closest = null;
            float best = float.PositiveInfinity;
            for (int index = 0; index < plan.Plots.Count; index++)
            {
                AlpineVillagePlotDescriptor plot = plan.Plots[index];
                if (plot.Kind != AlpineVillagePlotKind.House ||
                    plot.Side != side)
                {
                    continue;
                }

                float distance = Mathf.Abs(plot.LaneDistance - laneDistance);
                if (distance >= best)
                {
                    continue;
                }

                closest = plot;
                best = distance;
            }

            return closest ?? throw new InvalidOperationException(
                $"The village needs a house on side {side}.");
        }

        /// <summary>
        /// Where the water comes out of the hill - MVP.
        ///
        /// This stands where the adit used to, and it is deliberately the
        /// smallest honest thing: a stone catch at the head, the wet ground
        /// it keeps around itself, and the beginning of the runnel leaving
        /// it downhill. The detailed source - flow, sound, the chapel's own
        /// outlet answering it - is the next step, so nothing here invents a
        /// mechanism it cannot yet keep.
        ///
        /// The stone is the kit's own `SourceBowl`, the same piece the
        /// chapel's catch basin is made of. One spring, two places it is
        /// visible, one asset.
        /// </summary>
        /// <summary>
        /// The spring's plot: the stone the water comes out from under.
        ///
        /// THE WATER ITSELF IS NO LONGER HERE. It used to be: a wet apron, a
        /// catch and a runnel, the last two drawn as boxes tinted
        /// `SpringWaterColor` and textured as LAYERED STONE, and this file
        /// said so plainly - "flat and cold for now: the MOVING surface, its
        /// sound and the chapel outlet answering it are the next step, and
        /// faking them with a stone sheet would be a thing to unpick rather
        /// than build on". So it was unpicked rather than built on.
        ///
        /// Water is now a plan - <see cref="AlpineVillageBrookPlan"/>, traced
        /// down the real fall line and cut into the terrain sampler - and is
        /// drawn in one place, by <see cref="AlpineVillageBrookBuilder"/>,
        /// against the whole village rather than inside one plot's local
        /// space. A brook that ran `97 m` could not have lived in a `6 x 5 m`
        /// footprint anyway.
        /// </summary>
        private static void BuildSpring(
            Transform parent,
            AlpineVillagePlotDescriptor plot,
            VillageAssetProvider kit)
        {
            // Nothing. The plot is the SITE of the spring, not its contents:
            // the ledge, the catch, the water and the wet ground are all one
            // feature that runs the length of the village, and it is built
            // once, in world space, by `AlpineVillageBrookBuilder`.
            //
            // The stone catch stood here until the water became real, placed
            // at a local offset while the water was placed from the brook
            // plan - and the first capture showed the result plainly: an
            // EMPTY basin with its water lying in the snow beside it. Two
            // owners of one position is how that happens.
        }

        /// <summary>
        /// Garlands across the lane, in every season and for no occasion.
        ///
        /// This is the zone. It is also the one place where a naive
        /// implementation would fall over: a bulb is not a light. Eighty-odd
        /// real point lights would blow URP's additional-light budget on its
        /// own, so the bulbs are EMISSIVE GEOMETRY in one combined mesh per
        /// span. Two authored spans carry an actual lamp; together with three
        /// window spots that keeps the whole village to five realtime lights.
        /// </summary>
        private static void BuildGarlands(
            Transform parent,
            AlpineVillagePlan plan,
            VillageAssetProvider kit,
            IDictionary<string, Transform> semanticObjects)
        {
            var root = new GameObject("Village Garlands");
            root.transform.SetParent(parent, false);

            for (int span = 0; span < GarlandDistanceBeats.Length; span++)
            {
                float distance = GarlandDistanceBeats[span];
                if (distance >= plan.Lane.Length - 4f)
                {
                    break;
                }

                GetGarlandSpan(
                    plan,
                    span,
                    out Vector3 left,
                    out Vector3 right,
                    out bool leftPost,
                    out bool rightPost);
                AlpineVillageLaneSample sample = plan.Lane.Sample(distance);
                if (leftPost)
                {
                    BuildGarlandPost(
                        root.transform,
                        kit,
                        left - Vector3.up * GarlandPostWireAnchorHeight,
                        sample.Forward,
                        span,
                        "L");
                }

                if (rightPost)
                {
                    BuildGarlandPost(
                        root.transform,
                        kit,
                        right - Vector3.up * GarlandPostWireAnchorHeight,
                        sample.Forward,
                        span,
                        "R");
                }

                string stableId = $"village-garland-wire-{span:00}";
                BuildGarlandSpan(
                    root.transform,
                    left,
                    right,
                    span,
                    span == 1 || span == 6,
                    stableId,
                    semanticObjects);
            }
        }

        /// <summary>
        /// The sound plan reads the exact same cord as the renderer. No hum
        /// may hover where a regularly spaced wire used to be.
        /// </summary>
        internal static void GetGarlandSpan(
            AlpineVillagePlan plan,
            int span,
            out Vector3 left,
            out Vector3 right)
        {
            GetGarlandSpan(
                plan,
                span,
                out left,
                out right,
                out _,
                out _);
        }

        private static void GetGarlandSpan(
            AlpineVillagePlan plan,
            int span,
            out Vector3 left,
            out Vector3 right,
            out bool leftPost,
            out bool rightPost)
        {
            if (plan == null)
            {
                throw new ArgumentNullException(nameof(plan));
            }

            if (span < 0 || span >= GarlandDistanceBeats.Length)
            {
                throw new ArgumentOutOfRangeException(nameof(span));
            }

            AlpineVillageLaneSample sample = plan.Lane.Sample(
                GarlandDistanceBeats[span]);
            left = ResolveGarlandAnchor(plan, sample, -1, out leftPost);
            right = ResolveGarlandAnchor(plan, sample, 1, out rightPost);
        }

        private static Vector3 ResolveGarlandAnchor(
            AlpineVillagePlan plan,
            AlpineVillageLaneSample sample,
            int side,
            out bool usesPost)
        {
            AlpineVillagePlotDescriptor nearest = null;
            float nearestDistance = float.PositiveInfinity;
            for (int index = 0; index < plan.Plots.Count; index++)
            {
                AlpineVillagePlotDescriptor plot = plan.Plots[index];
                if (plot.Kind != AlpineVillagePlotKind.House ||
                    plot.Side != side)
                {
                    continue;
                }

                float distance = Mathf.Abs(
                    plot.LaneDistance - sample.Distance);
                if (distance >= nearestDistance)
                {
                    continue;
                }

                nearest = plot;
                nearestDistance = distance;
            }

            if (nearest != null && nearestDistance <= GarlandHouseReach)
            {
                float height = Mathf.Clamp(
                    nearest.Height * 0.72f,
                    GarlandPostHeight,
                    GarlandHeight);
                Vector3 houseAnchor =
                    nearest.GroundCenter +
                    nearest.Facing * (nearest.FootprintSize.y * 0.47f) +
                    Vector3.up * height;
                float lateralReach = Mathf.Abs(Vector3.Dot(
                    houseAnchor - sample.Position,
                    sample.Right));
                float maximumHouseReach =
                    sample.Width * 0.5f +
                    GarlandAnchorReach +
                    GarlandHouseAnchorSlack;
                if (lateralReach <= maximumHouseReach)
                {
                    usesPost = false;
                    return houseAnchor;
                }
            }

            usesPost = true;
            float reach = sample.Width * 0.5f + GarlandAnchorReach;
            Vector3 ground = sample.Position + sample.Right * (side * reach);
            ground.y = AlpineVillageTerrainSampler.SampleHeight(
                plan,
                new Vector2(ground.x, ground.z));
            return ground + Vector3.up * GarlandPostWireAnchorHeight;
        }

        private static void BuildGarlandPost(
            Transform parent,
            VillageAssetProvider kit,
            Vector3 ground,
            Vector3 forward,
            int span,
            string side)
        {
            if (kit == null)
            {
                return;
            }

            var post = new GameObject($"Garland Post {span:00} {side}");
            post.transform.SetParent(parent, false);
            post.transform.SetPositionAndRotation(
                ground,
                Quaternion.LookRotation(forward, Vector3.up));
            PlaceKitAssembly(
                post.transform,
                kit,
                VillageAssetKind.GarlandPost,
                0,
                new Vector2(0.38f, 0.38f),
                GarlandPostHeight,
                role => role == VillageMeshRole.Bracket
                    ? RustColor
                    : TimberColor);
        }

        private static void BuildGarlandSpan(
            Transform parent,
            Vector3 left,
            Vector3 right,
            int span,
            bool realLamp,
            string stableId,
            IDictionary<string, Transform> semanticObjects)
        {
            var wire = new List<RuntimeOrientedBox>(GarlandSegments);
            var bulbs = new List<RuntimeOrientedBox>(GarlandSegments);
            Vector3 previous = SampleGarlandPoint(left, right, 0f);
            for (int step = 1; step <= GarlandSegments; step++)
            {
                float amount = step / (float)GarlandSegments;
                Vector3 current = SampleGarlandPoint(left, right, amount);
                Vector3 delta = current - previous;
                float length = delta.magnitude;
                if (length > 0.0001f)
                {
                    wire.Add(new RuntimeOrientedBox(
                        parent.InverseTransformPoint(
                            (previous + current) * 0.5f),
                        Quaternion.FromToRotation(
                            Vector3.forward,
                            delta / length),
                        new Vector3(0.028f, 0.028f, length + 0.01f)));
                }

                if (step % 2 == 0)
                {
                    bulbs.Add(new RuntimeOrientedBox(
                        parent.InverseTransformPoint(
                            current + Vector3.down * 0.09f),
                        Quaternion.identity,
                        new Vector3(0.10f, 0.13f, 0.10f)));
                }

                previous = current;
            }

            GameObject cord = RuntimePrimitiveFactory
                .CreateCombinedOrientedBoxes(
                    $"Garland Wire {span:00}",
                    parent,
                    wire,
                    GarlandWireColor,
                    false,
                    1f,
                    RuntimeWorldUvMode.BoxProjected,
                    true);
            MeshRenderer cordRenderer = cord.GetComponent<MeshRenderer>();
            cordRenderer.shadowCastingMode = ShadowCastingMode.Off;

            // Combined-box vertices are already baked into the garland
            // parent's local space, so the mesh object's transform stays at
            // the parent origin. Register a real midpoint transform instead;
            // semantic consumers must never mistake a batching pivot for the
            // physical wire that explains their sound.
            var semanticAnchor = new GameObject(
                $"Garland Semantic Anchor {span:00}");
            semanticAnchor.transform.SetParent(parent, false);
            semanticAnchor.transform.position = SampleGarlandPoint(
                left,
                right,
                0.5f);
            semanticObjects[stableId] = semanticAnchor.transform;

            GameObject lamps = RuntimePrimitiveFactory
                .CreateCombinedOrientedBoxes(
                    $"Garland Bulbs {span:00}",
                    parent,
                    bulbs,
                    GarlandBulbColor,
                    false,
                    1f,
                    RuntimeWorldUvMode.BoxProjected,
                    true);
            MeshRenderer bulbRenderer = lamps.GetComponent<MeshRenderer>();

            // The combined factory has no material overload, so the emissive
            // sheet is swapped in afterwards; the colour property block it
            // already wrote survives the swap.
            bulbRenderer.sharedMaterial = CityNightResources.EmissiveMaterial;
            bulbRenderer.shadowCastingMode = ShadowCastingMode.Off;

            Transform lampTransform = null;
            if (realLamp)
            {
                // Two authored cords carry real lamps. Intensity is set by
                // THROW, not by taste: this hangs about four metres over the
                // lane and is asked for a warm pool a few metres across,
                // which puts it below the City's door bulbs at `64-110` over
                // `7-8 m`.
                var lightObject = new GameObject(
                    $"Garland Lamp {span:00}");
                lightObject.transform.SetParent(parent, false);
                lightObject.transform.position =
                    SampleGarlandPoint(left, right, 0.5f) +
                    Vector3.down * 0.2f;
                lampTransform = lightObject.transform;
                Light lamp = lightObject.AddComponent<Light>();
                lamp.type = LightType.Point;
                lamp.color = new Color(1f, 0.79f, 0.52f);
                lamp.intensity = GarlandLampIntensity;
                lamp.range = 11f;
                lamp.shadows = LightShadows.None;
                lamp.renderMode = LightRenderMode.ForcePixel;
                lamp.bounceIntensity = 0.1f;
            }

            // Both combined meshes keep the batching pivot at the garland
            // root. A bounded vertex deformation is what lets the free middle
            // show the gale while both physical anchors remain attached.
            AlpineVillageGarlandWind motion =
                cord.AddComponent<AlpineVillageGarlandWind>();
            motion.Configure(
                cord.GetComponent<MeshFilter>(),
                lamps.GetComponent<MeshFilter>(),
                semanticAnchor.transform,
                lampTransform,
                left,
                right,
                span * 1.6180339f);
        }

        /// <summary>
        /// A point on the sagging cord. Parabolic rather than a true
        /// catenary: at this span the two are a couple of centimetres apart
        /// and one of them is free.
        /// </summary>
        internal static Vector3 SampleGarlandPoint(
            Vector3 left,
            Vector3 right,
            float amount)
        {
            Vector3 straight = Vector3.Lerp(left, right, amount);
            float sag = 4f * GarlandSag * amount * (1f - amount);
            return straight - Vector3.up * sag;
        }

        private static void CreateWindow(
            Transform parent,
            Vector3 localPosition,
            Vector3 size,
            VillageAssetProvider kit,
            bool exactOpening = false,
            bool frosted = false,
            bool lit = true)
        {
            if (kit == null)
            {
                return;
            }

            bool sideWall = size.x < size.z;
            Vector3 outward = sideWall
                ? Vector3.right * Mathf.Sign(localPosition.x)
                : Vector3.forward * Mathf.Sign(localPosition.z);
            Quaternion rotation = Quaternion.LookRotation(outward, Vector3.up);
            var scale = new Vector3(
                (sideWall ? size.z : size.x) * (exactOpening ? 1.25f : 1.12f),
                size.y * (exactOpening ? 1f / 0.804f : 1.10f),
                0.28f);
            VillageMeshRole[] roles =
                VillageAssetProvider.GetRoles(VillageAssetKind.Window);
            for (int index = 0; index < roles.Length; index++)
            {
                VillageMeshRole role = roles[index];
                bool frame = role == VillageMeshRole.Timber;
                bool shaded = role == VillageMeshRole.GlassShade;
                var window = new GameObject(frame
                    ? "Window Frame"
                    : lit ? (shaded ? "Lit Window Shade" : "Lit Window") : "Dark Window");
                window.transform.SetParent(parent, false);
                window.transform.localPosition =
                    localPosition + outward * 0.06f;
                window.transform.localRotation = rotation;
                window.transform.localScale = scale;
                window.AddComponent<MeshFilter>().sharedMesh =
                    kit.GetPartOrThrow(VillageAssetKind.Window, 0, role).Mesh;
                MeshRenderer renderer = window.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = frame || !lit
                    ? RuntimePrimitiveFactory.DefaultMaterial
                    : CityNightResources.EmissiveMaterial;
                renderer.shadowCastingMode = frame
                    ? ShadowCastingMode.On
                    : ShadowCastingMode.Off;
                renderer.receiveShadows = frame;
                if (frame)
                {
                    VillageFacadeAppearance.Apply(
                        renderer, MountainRoadSurfaceKind.Timber,
                        HouseCourseTimberColor, verticalTimber: true);
                }
                else
                {
                    Color tint = WindowGlowColor * (frosted
                        ? (shaded ? 0.72f : 0.78f)
                        : (shaded ? 0.58f : 1f));
                    if (!lit) tint = new Color(.085f, .092f, .086f, 1f);
                    tint.a = 1f;
                    var properties = new MaterialPropertyBlock();
                    properties.SetColor("_BaseColor", tint);
                    properties.SetColor("_Color", tint);
                    renderer.SetPropertyBlock(properties);
                }
            }
        }

        private static void Texture(
            GameObject instance,
            MountainRoadSurfaceKind surface,
            Color tint)
        {
            if (instance == null)
            {
                return;
            }

            VillageSurfaceAppearance.Apply(
                instance.GetComponent<Renderer>(),
                surface,
                tint);
        }
    }
}
