using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using UnityEngine;
using UnityEngine.Rendering;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace BarPromenade
{
    public sealed class MountainRoadWorldResult
    {
        internal MountainRoadWorldResult(
            GameObject root,
            GameObject physicalRoot,
            GameObject backdropRoot,
            GameObject roadSurface,
            GameObject terminalApron,
            GameObject terrainRoot,
            MountainRoadWalkableArea walkableArea,
            MountainRoadBridgeWorldResult bridge,
            MountainRoadCafeWorldResult cafe,
            MountainCablewayWorldResult cableway,
            MountainRoadTerminalSiteWorldResult site,
            MountainRoadVistaWorldResult vista,
            IDictionary<string, Transform> semanticObjects)
        {
            Root = root ?? throw new ArgumentNullException(nameof(root));
            PhysicalRoot = physicalRoot ??
                throw new ArgumentNullException(nameof(physicalRoot));
            BackdropRoot = backdropRoot ??
                throw new ArgumentNullException(nameof(backdropRoot));
            RoadSurface = roadSurface ??
                throw new ArgumentNullException(nameof(roadSurface));
            TerminalApron = terminalApron ??
                throw new ArgumentNullException(nameof(terminalApron));
            TerrainRoot = terrainRoot ??
                throw new ArgumentNullException(nameof(terrainRoot));
            WalkableArea = walkableArea ??
                throw new ArgumentNullException(nameof(walkableArea));
            Bridge = bridge ?? throw new ArgumentNullException(nameof(bridge));
            Cafe = cafe;
            Cableway = cableway ??
                throw new ArgumentNullException(nameof(cableway));
            Site = site ?? throw new ArgumentNullException(nameof(site));
            Vista = vista ?? throw new ArgumentNullException(nameof(vista));
            SemanticObjects = new ReadOnlyDictionary<string, Transform>(
                new Dictionary<string, Transform>(
                    semanticObjects,
                    StringComparer.Ordinal));
        }

        public GameObject Root { get; }
        public GameObject PhysicalRoot { get; }
        public GameObject BackdropRoot { get; }
        public GameObject RoadSurface { get; }
        public GameObject TerminalApron { get; }
        public GameObject TerrainRoot { get; }
        public MountainRoadWalkableArea WalkableArea { get; }
        public MountainRoadBridgeWorldResult Bridge { get; }
        public MountainRoadCafeWorldResult Cafe { get; }
        public MountainCablewayWorldResult Cableway { get; }
        public MountainRoadTerminalSiteWorldResult Site { get; }
        public MountainRoadVistaWorldResult Vista { get; }
        public IReadOnlyDictionary<string, Transform> SemanticObjects { get; }
    }

    /// <summary>
    /// Composes only the separately loaded mountain-road world. It owns no
    /// scene transition and never keeps the City world alive behind it.
    /// </summary>
    public static class MountainRoadWorldBuilder
    {
        internal const float ForestChunkSize = 48f;

        private static readonly Color RoadColor =
            new Color(0.115f, 0.125f, 0.118f, 1f);
        private static readonly Color TerminalApronColor =
            new Color(0.075f, 0.084f, 0.080f, 1f);
        private static readonly Color SoilColor =
            new Color(0.17f, 0.18f, 0.155f, 1f);
        private static readonly Color SnowColor =
            new Color(0.63f, 0.665f, 0.65f, 1f);
        private static readonly Color TrunkColor =
            new Color(0.19f, 0.165f, 0.135f, 1f);
        private static readonly Color DeadWoodColor =
            new Color(0.27f, 0.25f, 0.21f, 1f);
        private static readonly Color IronColor =
            new Color(0.20f, 0.23f, 0.22f, 1f);
        private static readonly Color RustColor =
            new Color(0.33f, 0.245f, 0.17f, 1f);
        private static readonly Color RockColor =
            new Color(0.245f, 0.265f, 0.245f, 1f);
        private static readonly Color TunnelRockColor =
            new Color(0.115f, 0.13f, 0.12f, 1f);
        private static readonly Color TunnelDarkColor =
            new Color(0.025f, 0.03f, 0.028f, 1f);
        private static readonly Color MiddleRidgeColor =
            new Color(0.19f, 0.215f, 0.205f, 1f);
        private static readonly Color FarSnowyRidgeColor =
            new Color(0.47f, 0.52f, 0.525f, 1f);
        private static readonly Color CabinetColor =
            new Color(0.20f, 0.265f, 0.24f, 1f);
        private static readonly Color MirrorFaceColor =
            new Color(0.48f, 0.54f, 0.52f, 1f);
        private static readonly Color SnowPoleColor =
            new Color(0.62f, 0.22f, 0.18f, 1f);
        private static readonly Color LampLensColor =
            new Color(0.88f, 0.63f, 0.32f, 1f);

        private static float StoneMetersPerTile =>
            MountainRoadSurfaceAppearance.GetRecipe(
                MountainRoadSurfaceKind.LayeredStone).MetersPerTile;

        private static float BarkMetersPerTile =>
            MountainRoadSurfaceAppearance.GetRecipe(
                MountainRoadSurfaceKind.BarkAndDeadwood).MetersPerTile;

        public static MountainRoadWorldResult Build(
            Transform parent,
            MountainRoadPlan plan,
            Camera camera)
        {
            MountainRoadWorldResult result = null;
            RuntimeComposition.RunSynchronously(BuildSteps(parent, plan,
                camera, value => result = value));
            return result;
        }

        internal static IEnumerator BuildSteps(Transform parent,
            MountainRoadPlan plan, Camera camera,
            Action<MountainRoadWorldResult> completed)
        {
            if (parent == null)
            {
                throw new ArgumentNullException(nameof(parent));
            }

            if (plan == null)
            {
                throw new ArgumentNullException(nameof(plan));
            }

            MountainRoadValidator.ValidateOrThrow(plan);
            ConfigureCamera(camera);

            // The root's timer brackets this whole enumerator as one
            // `world_build` phase; these blocks say which builder inside it
            // the time went to. Reported before each yield and restarted
            // after it, so a frame's wait never lands on a block.
            Stopwatch blockTimer = Stopwatch.StartNew();
            Stopwatch blocksTotal = Stopwatch.StartNew();
            var root = new GameObject("Mountain Road World");
            root.transform.SetParent(parent, false);
            root.AddComponent<MountainRoadSurfaceScope>();
            root.AddComponent<MountainRoadStructureDetails>();
            var physicalRoot = new GameObject("Physical World");
            physicalRoot.transform.SetParent(root.transform, false);
            var backdropRoot = new GameObject("Mountain Backdrop");
            backdropRoot.transform.SetParent(root.transform, false);
            var semanticObjects = new Dictionary<string, Transform>(
                StringComparer.Ordinal);

            GameObject terrainRoot = BuildTerrain(
                physicalRoot.transform,
                plan);
            ReportBlock("terrain", blockTimer);
            yield return new CompositionStep("terrain", 0.20f);
            blockTimer.Restart();
            GameObject road = CreateTerrainMeshObject(
                "Continuous Narrow Road",
                physicalRoot.transform,
                MountainRoadSurfaceMeshFactory.Create(plan),
                blockTimer.Elapsed.TotalMilliseconds,
                RoadColor,
                true,
                ShadowCastingMode.On,
                MountainRoadSurfaceKind.Asphalt);
            FootstepGround.Stamp(road, FootstepGroundKind.Concrete);
            const MountainRoadSurfaceKind shoulder = MountainRoadSurfaceKind.ForestFloor;
            GroundSurfaceAppearance.BlendShoulders(road.GetComponent<Renderer>(), .38f,
                MountainRoadSurfaceAppearance.GetTexture(shoulder),
                MountainRoadSurfaceAppearance.CreateDisplayTint(SoilColor, shoulder),
                MountainRoadSurfaceAppearance.GetRecipe(shoulder));
            GameObject terminalApron = CreateMeshObject(
                "Visible Terminal Vehicle Apron",
                physicalRoot.transform,
                MountainRoadSurfaceMeshFactory.CreateTerminalApron(
                    plan.Terminal.VehicleApron,
                    plan.Plateau.EntryDistance),
                TerminalApronColor,
                false,
                ShadowCastingMode.Off,
                MountainRoadSurfaceKind.Asphalt);
            // Casts nothing — a flat ground plate shadowing itself is acne
            // and there is nothing underneath it — but it RECEIVES now. The
            // car stops on this apron under its own headlights, and it is
            // the surface the passenger is looking at when he gets out.
            terminalApron.GetComponent<MeshRenderer>().receiveShadows = true;
            ReportBlock("road_and_apron", blockTimer);
            blockTimer.Restart();
            MountainRoadBridgeWorldResult bridge =
                MountainRoadBridgeWorldBuilder.Build(
                    physicalRoot.transform,
                    plan.Bridge);
            MergeSemanticObjects(
                semanticObjects,
                bridge.SemanticObjects);
            ReportBlock("bridge", blockTimer);
            blockTimer.Restart();
            BuildTunnel(physicalRoot.transform, plan.Tunnel);
            ReportBlock("tunnel", blockTimer);
            yield return new CompositionStep("road_bridge_tunnel", 0.40f);
            blockTimer.Restart();
            MountainCablewayWorldResult cableway =
                MountainCablewayWorldBuilder.Build(
                    physicalRoot.transform,
                    plan.Terminal.Cableway);
            MergeSemanticObjects(
                semanticObjects,
                cableway.SemanticObjects);
            ReportBlock("cableway", blockTimer);
            blockTimer.Restart();
            MountainRoadTerminalSiteWorldResult site =
                MountainRoadTerminalSiteWorldBuilder.Build(
                    physicalRoot.transform,
                    plan.Terminal.Site);
            MergeSemanticObjects(
                semanticObjects,
                site.SemanticObjects);
            ReportBlock("terminal_site", blockTimer);
            yield return new CompositionStep("terminal", 0.70f);
            blockTimer.Restart();
            BuildForest(physicalRoot.transform, plan.Forest);
            ReportBlock(
                "forest",
                blockTimer,
                GameLog.Field("tree_count", plan.Forest.Count));
            yield return new CompositionStep("forest", 0.80f);
            blockTimer.Restart();
            BuildMisc(
                physicalRoot.transform,
                plan.Misc,
                semanticObjects);
            ReportBlock(
                "misc",
                blockTimer,
                GameLog.Field("item_count", plan.Misc.Count));
            blockTimer.Restart();

            // Keep the existing semantic anchor for the sound and the map.
            // The two stone faces share the water plan, including its grade.
            Transform headwall = semanticObjects[plan.Brook.CulvertStableId];
            Vector3 flow = Vector3.ProjectOnPlane(plan.Brook.OutletMouth - plan.Brook.InletMouth, Vector3.up).normalized;
            BuildCulvert(headwall, plan.Brook.InletMouth + Vector3.up * .21f, -flow, plan.Brook.BoreRadius);
            BuildCulvert(headwall, plan.Brook.Bore, flow, plan.Brook.BoreRadius);
            MountainRoadBrookBuilder.Build(physicalRoot.transform, plan);
            ReportBlock("brook", blockTimer);
            yield return new CompositionStep("roadside", 0.90f);
            blockTimer.Restart();
            BuildRidges(backdropRoot.transform, plan.Ridges);
            ReportBlock(
                "ridges",
                blockTimer,
                GameLog.Field("ridge_count", plan.Ridges.Count));
            blockTimer.Restart();
            MountainRoadVistaWorldResult vista =
                MountainRoadVistaWorldBuilder.Build(
                    backdropRoot.transform,
                    plan.Vista);
            ReportBlock("vista", blockTimer);
            blockTimer.Restart();

            completed(new MountainRoadWorldResult(
                root,
                physicalRoot,
                backdropRoot,
                road,
                terminalApron,
                terrainRoot,
                new MountainRoadWalkableArea(plan),
                bridge,
                null,
                cableway,
                site,
                vista,
                semanticObjects));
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
            GameLog.Debug("mountain_road", "world_build_block", fields);
        }

        /// <summary>
        /// One row per generated ground-like mesh: what it cost to make and
        /// what its collider cost on top. Internal so the brook builder,
        /// which makes the same kind of mesh, files its rows under the same
        /// event and category.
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

            var fields = new GameLogField[5 + extra.Length];
            fields[0] = GameLog.Field("name", name);
            fields[1] = GameLog.Field("vertices", mesh.vertexCount);
            fields[2] = GameLog.Field("indices", CountIndices(mesh));
            fields[3] = GameLog.Field("mesh_ms", meshMs);
            fields[4] = GameLog.Field("collider_ms", colliderMs);
            Array.Copy(extra, 0, fields, 5, extra.Length);
            GameLog.Debug("mountain_road", "terrain_mesh", fields);
        }

        /// <summary>Every submesh, so a split ground counts its whole
        /// surface rather than its first material's share.</summary>
        internal static long CountIndices(Mesh mesh)
        {
            long total = 0;
            for (int index = 0; index < mesh.subMeshCount; index++)
            {
                total += (long)mesh.GetIndexCount(index);
            }

            return total;
        }

        private static void MergeSemanticObjects(
            IDictionary<string, Transform> target,
            IReadOnlyDictionary<string, Transform> source)
        {
            foreach (KeyValuePair<string, Transform> pair in source)
            {
                if (target.ContainsKey(pair.Key))
                {
                    throw new InvalidOperationException(
                        "Duplicate mountain semantic object ID '" +
                        pair.Key + "'.");
                }

                target.Add(pair.Key, pair.Value);
            }
        }

        private static void ConfigureCamera(Camera camera)
        {
            if (camera == null)
            {
                return;
            }

            camera.nearClipPlane = Mathf.Min(camera.nearClipPlane, 0.06f);
            camera.farClipPlane = RuntimeSceneSetup.MountainRoadFarClipPlane;
        }

        private static GameObject BuildTerrain(
            Transform parent,
            MountainRoadPlan plan)
        {
            var root = new GameObject("Continuous Mountain Terrain");
            root.transform.SetParent(parent, false);
            MountainRoadTerrainMeshes meshes =
                MountainRoadTerrainMeshFactory.Create(plan);

            // The grid row carries what the two meshes share - one sampled
            // vertex grid, one split, one normal pass - and each mesh row
            // below carries only its own upload and collider, so the sum
            // of the rows is the terrain and nothing is counted twice.
            GameLog.Debug(
                "mountain_road",
                "terrain_grid",
                GameLog.Field("name", root.name),
                GameLog.Field("columns", meshes.Columns),
                GameLog.Field("rows", meshes.Rows),
                GameLog.Field("vertices", meshes.Soil.vertexCount),
                GameLog.Field("sample_ms", meshes.SampleMs),
                GameLog.Field("split_ms", meshes.SplitMs),
                GameLog.Field("normals_ms", meshes.NormalsMs));
            GameObject soil = CreateTerrainMeshObject(
                "Forest Soil",
                root.transform,
                meshes.Soil,
                meshes.SoilMeshMs,
                SoilColor,
                true,
                ShadowCastingMode.On,
                MountainRoadSurfaceKind.ForestFloor,
                null,
                GameLog.Field("columns", meshes.Columns),
                GameLog.Field("rows", meshes.Rows));
            FootstepGround.Stamp(soil, FootstepGroundKind.Soil);
            GameObject snow = CreateTerrainMeshObject(
                "Upper Snow",
                root.transform,
                meshes.Snow,
                meshes.SnowMeshMs,
                SnowColor,
                true,
                ShadowCastingMode.On,
                MountainRoadSurfaceKind.WindSnow,
                null,
                GameLog.Field("columns", meshes.Columns),
                GameLog.Field("rows", meshes.Rows));
            Renderer snowRenderer = snow.GetComponent<Renderer>();
            GroundSurfaceAppearance.EnableVertexData(snowRenderer);
            var snowProperties = new MaterialPropertyBlock();
            snowRenderer.GetPropertyBlock(snowProperties);
            snowProperties.SetColor("_GroundSubstrateColor", MountainRoadSurfaceLibrary.CreateDisplayTint(
                SoilColor, MountainRoadSurfaceKind.ForestFloor));
            snowRenderer.SetPropertyBlock(snowProperties);
            // Two colliders cut from one grid, so soil and snow are told
            // apart for free: the ray lands on one or the other.
            FootstepGround.Stamp(snow, FootstepGroundKind.Snow);
            return root;
        }

        /// <summary>
        /// <see cref="CreateMeshObject"/> for a ground-like mesh, with the
        /// collider added under its own clock and the row filed. The
        /// collider still goes on last, exactly where the plain path puts
        /// it; only the measurement is new.
        /// </summary>
        private static GameObject CreateTerrainMeshObject(
            string name,
            Transform parent,
            Mesh mesh,
            double meshMs,
            Color color,
            bool collider,
            ShadowCastingMode shadowCasting,
            MountainRoadSurfaceKind surface,
            Material sharedMaterial = null,
            params GameLogField[] extra)
        {
            GameObject result = CreateMeshObject(
                name,
                parent,
                mesh,
                color,
                false,
                shadowCasting,
                surface,
                sharedMaterial);
            double colliderMs = 0d;
            if (collider)
            {
                Stopwatch colliderTimer = Stopwatch.StartNew();
                result.AddComponent<MeshCollider>().sharedMesh = mesh;
                colliderMs = colliderTimer.Elapsed.TotalMilliseconds;
            }

            ReportTerrainMesh(name, mesh, meshMs, colliderMs, extra);
            return result;
        }

        private static void BuildTunnel(
            Transform parent,
            MountainRoadTunnelDescriptor tunnel)
        {
            var root = new GameObject("Tunnel Exit");
            // The physical shell carries the floor the car and the hero
            // stand on; its walls are vertical and a downward ray never
            // lands on them, so the root answers for the floor.
            FootstepGround.Stamp(root, FootstepGroundKind.Concrete);
            root.transform.SetParent(parent, false);
            const float wallThickness = 0.72f;
            var physicalShell = new List<RuntimeOrientedBox>();
            var visualShell = new List<RuntimeOrientedBox>();
            var visualFloor = new List<RuntimeOrientedBox>();
            for (int index = 0; index < tunnel.Segments.Count; index++)
            {
                CityMountainTunnelSegmentDescriptor segment = tunnel.Segments[index];
                Vector3 right = Vector3.Cross(Vector3.up, segment.Forward).normalized;
                Quaternion rotation = Quaternion.LookRotation(segment.Forward, Vector3.up);
                // As at the city mouth, only turning joints overlap. Straight
                // lining remains continuous without coplanar strips in headlights.
                bool turns = index > 0 && Vector3.Dot(segment.Forward,
                    tunnel.Segments[index - 1].Forward) < 0.9999f ||
                    index + 1 < tunnel.Segments.Count && Vector3.Dot(segment.Forward,
                    tunnel.Segments[index + 1].Forward) < 0.9999f;
                float depth = segment.Length + (turns ? 0.36f : 0f);
                Vector3 middle = segment.Center;
                List<RuntimeOrientedBox> shell = segment.HasCollision
                    ? physicalShell : visualShell;
                shell.Add(new RuntimeOrientedBox(
                    middle - right *
                    (tunnel.OpeningWidth * 0.5f + wallThickness * 0.5f) +
                    Vector3.up * (tunnel.OpeningHeight * 0.5f),
                    rotation,
                    new Vector3(wallThickness, tunnel.OpeningHeight, depth)));
                shell.Add(new RuntimeOrientedBox(
                    middle + right *
                    (tunnel.OpeningWidth * 0.5f + wallThickness * 0.5f) +
                    Vector3.up * (tunnel.OpeningHeight * 0.5f),
                    rotation,
                    new Vector3(wallThickness, tunnel.OpeningHeight, depth)));
                shell.Add(new RuntimeOrientedBox(
                    middle + Vector3.up *
                    (tunnel.OpeningHeight + wallThickness * 0.5f),
                    rotation,
                    new Vector3(
                        tunnel.OpeningWidth + wallThickness * 2f,
                        wallThickness,
                        depth)));
                if (!segment.HasCollision)
                    visualFloor.Add(new RuntimeOrientedBox(
                        middle - Vector3.up *
                        (MountainRoadSurfaceMeshFactory.SurfaceThickness * 0.5f),
                        rotation,
                        new Vector3(tunnel.OpeningWidth + wallThickness * 2f,
                            MountainRoadSurfaceMeshFactory.SurfaceThickness, depth)));
            }
            BuildTunnelBatch(root.transform, "Tunnel Rock Shell", physicalShell,
                TunnelRockColor, true, MountainRoadSurfaceKind.LayeredStone);
            BuildTunnelBatch(root.transform, "Tunnel Lining Continuation", visualShell,
                TunnelRockColor, false, MountainRoadSurfaceKind.LayeredStone);
            BuildTunnelBatch(root.transform, "Tunnel Floor Continuation", visualFloor,
                RoadColor, false, MountainRoadSurfaceKind.Asphalt);
            MountainRoadStructureDetails.CreatePortal(root.transform, tunnel);
            // The far end is deliberately uncapped. The bend, opaque side
            // walls and ordinary fog conceal it; a dark plate is still a wall
            // when the descending car shines its headlights onto it.
        }

        private static void BuildTunnelBatch(Transform parent, string name,
            List<RuntimeOrientedBox> boxes, Color color, bool collision,
            MountainRoadSurfaceKind surface)
        {
            GameObject shellBatch =
                RuntimePrimitiveFactory.CreateCombinedOrientedBoxes(
                    name, parent, boxes, color, collision,
                    MountainRoadSurfaceAppearance.GetRecipe(surface).MetersPerTile,
                    RuntimeWorldUvMode.BoxProjected);
            MountainRoadSurfaceAppearance.ApplyCombined(
                shellBatch.GetComponent<Renderer>(), surface, color);
        }

        internal static GameObject BuildForest(
            Transform parent,
            IReadOnlyList<MountainRoadForestDescriptor> forest)
        {
            if (parent == null) throw new ArgumentNullException(nameof(parent));
            if (forest == null) throw new ArgumentNullException(nameof(forest));
            var root = new GameObject("Batched Melancholic Forest");
            root.transform.SetParent(parent, false);
            Vector2Int? gradientChunk = null;
            foreach (MountainRoadForestDescriptor tree in forest)
            {
                if (tree.Layer != MountainRoadForestLayer.Physical) continue;
                gradientChunk = new Vector2Int(Mathf.FloorToInt(tree.Position.x / ForestChunkSize),
                    Mathf.FloorToInt(tree.Position.z / ForestChunkSize));
                break;
            }
            MountainRoadForestLayer[] layers =
            {
                MountainRoadForestLayer.Physical,
                MountainRoadForestLayer.Mid,
                MountainRoadForestLayer.Far
            };
            Color[] crownColors =
            {
                new Color(0.115f, 0.165f, 0.125f, 1f),
                new Color(0.095f, 0.14f, 0.115f, 1f),
                new Color(0.075f, 0.105f, 0.09f, 1f)
            };
            for (int layerIndex = 0; layerIndex < layers.Length; layerIndex++)
            {
                // The village uses the same 48 m partition. Preserve the
                // authored layer and world-space vertices/UVs inside each
                // part, while allowing camera and shadow culling to reject
                // the rest of a long forest stand.
                var chunks = new SortedDictionary<Vector2Int, List<MountainRoadForestDescriptor>>(
                    Comparer<Vector2Int>.Create((a, b) => a.x != b.x ? a.x.CompareTo(b.x) : a.y.CompareTo(b.y)));
                var physicalTrunks = new List<RuntimeOrientedBox>();
                for (int index = 0; index < forest.Count; index++)
                {
                    MountainRoadForestDescriptor tree = forest[index];
                    if (tree.Layer != layers[layerIndex])
                    {
                        continue;
                    }

                    var key = new Vector2Int(
                        Mathf.FloorToInt(tree.Position.x / ForestChunkSize),
                        Mathf.FloorToInt(tree.Position.z / ForestChunkSize));
                    if (!chunks.TryGetValue(key, out List<MountainRoadForestDescriptor> trees))
                    {
                        trees = new List<MountainRoadForestDescriptor>();
                        chunks.Add(key, trees);
                    }
                    trees.Add(tree);
                    if (tree.Layer == MountainRoadForestLayer.Physical)
                        physicalTrunks.Add(CreateForestTrunkBox(tree));
                }

                // Every layer casts and receives now, the far one included.
                // It used to be excused as backdrop, but it stands 17-28 m
                // out — inside both the shadow distance and the reach of
                // the car's headlights — and during the climb it is the
                // only thing between the beam and the void. A forest the
                // headlights sweep without anything changing is the whole
                // effect thrown away.
                foreach (KeyValuePair<Vector2Int, List<MountainRoadForestDescriptor>> entry in chunks)
                {
                    bool gradientPilot = layerIndex == 0 && gradientChunk.HasValue && entry.Key == gradientChunk.Value;
                    var chunk = new GameObject($"Forest {layers[layerIndex]} {entry.Key.x} {entry.Key.y}");
                    chunk.transform.SetParent(root.transform, false);
                    GameObject crowns = CreateMeshObject(
                        $"{layers[layerIndex]} Conifer Crowns",
                        chunk.transform,
                        MountainRoadSceneryMeshFactory.CreateConiferCrowns(
                            $"{layers[layerIndex]} Conifer Crowns", entry.Value, gradientPilot),
                        crownColors[layerIndex],
                        false,
                        ShadowCastingMode.On,
                        MountainRoadSurfaceKind.ConiferNeedles,
                        MountainRoadSurfaceAppearance.FoliageMaterial);
                    if (gradientPilot)
                        crowns.AddComponent<MountainRoadCrownGradientPilot>().Initialize(
                            crowns.GetComponent<Renderer>(), entry.Key, entry.Value[0].Position);
                    var trunks = new List<RuntimeOrientedBox>(entry.Value.Count);
                    foreach (MountainRoadForestDescriptor tree in entry.Value)
                        trunks.Add(CreateForestTrunkBox(tree));
                    GameObject trunkBatch = RuntimePrimitiveFactory.CreateCombinedOrientedBoxes(
                        $"{layers[layerIndex]} Conifer Trunks",
                        chunk.transform,
                        trunks,
                        TrunkColor,
                        false,
                        BarkMetersPerTile,
                        RuntimeWorldUvMode.BoxProjected);
                    MountainRoadSurfaceAppearance.ApplyCombined(
                        trunkBatch.GetComponent<Renderer>(),
                        MountainRoadSurfaceKind.BarkAndDeadwood,
                        TrunkColor);
                }

                // Rendering is partitioned; physics keeps the original one
                // combined physical-trunk mesh rather than gaining colliders
                // as a side effect. The generated mesh owner still releases it.
                if (physicalTrunks.Count > 0)
                {
                    GameObject collision = RuntimePrimitiveFactory.CreateCombinedOrientedBoxes(
                        "Physical Conifer Trunk Collision", root.transform,
                        physicalTrunks, TrunkColor, true, BarkMetersPerTile,
                        RuntimeWorldUvMode.BoxProjected);
                    MeshRenderer renderer = collision.GetComponent<MeshRenderer>();
                    renderer.enabled = false;
                    MeshFilter filter = collision.GetComponent<MeshFilter>();
                    if (Application.isPlaying)
                    {
                        UnityEngine.Object.Destroy(renderer);
                        UnityEngine.Object.Destroy(filter);
                    }
                    else
                    {
                        UnityEngine.Object.DestroyImmediate(renderer);
                        UnityEngine.Object.DestroyImmediate(filter);
                    }
                }
            }
            return root;
        }

        private static RuntimeOrientedBox CreateForestTrunkBox(MountainRoadForestDescriptor tree)
        {
            float height = tree.Height * 0.32f;
            return new RuntimeOrientedBox(
                tree.Position + Vector3.up * (height * 0.5f),
                Quaternion.Euler(0f, tree.YawDegrees, 0f),
                new Vector3(tree.TrunkRadius * 2f, height, tree.TrunkRadius * 2f));
        }

        private static void BuildMisc(
            Transform parent,
            IReadOnlyList<MountainRoadMiscDescriptor> misc,
            IDictionary<string, Transform> semanticObjects)
        {
            var root = new GameObject("Authored Forest Misc");
            root.transform.SetParent(parent, false);
            var boulders = new List<MountainRoadMiscDescriptor>();
            var logColliders = new List<RuntimeOrientedBox>();
            var stumpColliders = new List<RuntimeOrientedBox>();
            var deadTreeColliders = new List<RuntimeOrientedBox>();
            var importedBatches =
                new Dictionary<int, ImportedMiscBatch>();
            MountainRoadMiscAssetProvider provider = null;
            for (int index = 0; index < misc.Count; index++)
            {
                MountainRoadMiscDescriptor item = misc[index];
                switch (item.Kind)
                {
                    case MountainRoadMiscKind.Boulder:
                        boulders.Add(item);
                        break;
                    case MountainRoadMiscKind.FallenLog:
                        EnsureImportedProvider(ref provider);
                        AppendImportedParts(
                            importedBatches,
                            provider,
                            item);
                        logColliders.Add(new RuntimeOrientedBox(
                            item.Position,
                            item.Rotation,
                            item.Size));
                        break;
                    case MountainRoadMiscKind.Stump:
                        EnsureImportedProvider(ref provider);
                        AppendImportedParts(
                            importedBatches,
                            provider,
                            item);
                        stumpColliders.Add(new RuntimeOrientedBox(
                            item.Position,
                            item.Rotation,
                            item.Size));
                        break;
                    case MountainRoadMiscKind.DeadTree:
                        EnsureImportedProvider(ref provider);
                        AppendImportedParts(
                            importedBatches,
                            provider,
                            item);
                        AppendDeadTree(deadTreeColliders, item);
                        break;
                    default:
                        if (MountainRoadMiscAssetProvider.Supports(item.Kind))
                        {
                            EnsureImportedProvider(ref provider);
                            AppendImportedParts(
                                importedBatches,
                                provider,
                                item);
                        }

                        Transform semantic = BuildSemanticObject(
                            root.transform,
                            item);
                        semanticObjects.Add(item.StableId, semantic);
                        break;
                }
            }

            if (boulders.Count > 0)
            {
                CreateMeshObject(
                    "Grounded Rockfall",
                    root.transform,
                    MountainRoadSceneryMeshFactory.CreateBoulders(
                        boulders,
                        MountainRoadSurfaceKind.LayeredStone),
                    RockColor,
                    true,
                    ShadowCastingMode.On,
                    MountainRoadSurfaceKind.LayeredStone);
            }

            BuildImportedBatches(root.transform, importedBatches);
            CreateColliderProxies(
                root.transform,
                "Fallen Log Collision",
                logColliders);
            CreateColliderProxies(
                root.transform,
                "Cut Stump Collision",
                stumpColliders);
            CreateColliderProxies(
                root.transform,
                "Dead Tree Collision",
                deadTreeColliders);
        }

        private sealed class ImportedMiscBatch
        {
            internal ImportedMiscBatch(
                MountainRoadMiscKind kind,
                MountainRoadMiscMeshRole role)
            {
                Kind = kind;
                Role = role;
                Placements = new List<RuntimeMeshPlacement>(32);
            }

            internal MountainRoadMiscKind Kind { get; }
            internal MountainRoadMiscMeshRole Role { get; }
            internal List<RuntimeMeshPlacement> Placements { get; }
        }

        private static void EnsureImportedProvider(
            ref MountainRoadMiscAssetProvider provider)
        {
            if (provider == null)
            {
                provider = MountainRoadMiscAssetProvider.LoadOrThrow();
            }
        }

        private static void AppendImportedParts(
            IDictionary<int, ImportedMiscBatch> batches,
            MountainRoadMiscAssetProvider provider,
            MountainRoadMiscDescriptor item)
        {
            int partCount = provider.GetPartCount(item.Kind);
            Vector3 scale = item.Kind == MountainRoadMiscKind.DeadTree
                ? Vector3.one * item.Size.y
                : item.Size;
            for (int partIndex = 0; partIndex < partCount; partIndex++)
            {
                MountainRoadMiscMeshPart part = provider.GetPartOrThrow(
                    item.Kind,
                    item.StableId,
                    partIndex);
                int key = ((int)item.Kind << 8) | partIndex;
                if (!batches.TryGetValue(key, out ImportedMiscBatch batch))
                {
                    batch = new ImportedMiscBatch(item.Kind, part.Role);
                    batches.Add(key, batch);
                }
                else if (batch.Role != part.Role)
                {
                    throw new InvalidOperationException(
                        $"Imported misc part role drifted for {item.Kind}, " +
                        $"part {partIndex}.");
                }

                batch.Placements.Add(new RuntimeMeshPlacement(
                    part.Mesh,
                    item.Position,
                    item.Rotation,
                    scale));
            }
        }

        private static void BuildImportedBatches(
            Transform parent,
            IReadOnlyDictionary<int, ImportedMiscBatch> batches)
        {
            var keys = new List<int>(batches.Keys);
            keys.Sort();
            for (int index = 0; index < keys.Count; index++)
            {
                ImportedMiscBatch batch = batches[keys[index]];
                ResolveImportedAppearance(
                    batch.Role,
                    out MountainRoadSurfaceKind surface,
                    out Color tint);
                HomeSurfaceRecipe recipe =
                    MountainRoadSurfaceAppearance.GetRecipe(surface);
                GameObject combined =
                    RuntimePrimitiveFactory.CreateCombinedMeshes(
                        ImportedBatchName(batch.Kind, batch.Role),
                        parent,
                        batch.Placements,
                        tint,
                        false,
                        recipe.MetersPerTile,
                        RuntimeWorldUvMode.BoxProjected,
                        Vector3.zero);
                MountainRoadSurfaceAppearance.ApplyCombined(
                    combined.GetComponent<Renderer>(),
                    surface,
                    tint);
            }
        }

        private static string ImportedBatchName(
            MountainRoadMiscKind kind,
            MountainRoadMiscMeshRole role)
        {
            switch (kind)
            {
                case MountainRoadMiscKind.FallenLog:
                    return "Imported Fallen Logs";
                case MountainRoadMiscKind.Stump:
                    return "Imported Cut Stumps";
                case MountainRoadMiscKind.DeadTree:
                    return "Imported Dead Trees";
                case MountainRoadMiscKind.GuardRail:
                    return "Imported Guard Rails";
                case MountainRoadMiscKind.SnowPole:
                    return role == MountainRoadMiscMeshRole.SnowPoleBody
                        ? "Imported Snow Pole Bodies"
                        : "Imported Snow Pole Bands";
                case MountainRoadMiscKind.ConvexMirror:
                    return $"Imported Convex Mirror {role}";
                case MountainRoadMiscKind.UtilityCabinet:
                    return $"Imported Utility Cabinet {role}";
                case MountainRoadMiscKind.AbandonedChair:
                    return "Imported Abandoned Chair";
                default:
                    throw new ArgumentOutOfRangeException(
                        nameof(kind),
                        kind,
                        null);
            }
        }

        private static void ResolveImportedAppearance(
            MountainRoadMiscMeshRole role,
            out MountainRoadSurfaceKind surface,
            out Color tint)
        {
            switch (role)
            {
                case MountainRoadMiscMeshRole.Wood:
                    surface = MountainRoadSurfaceKind.BarkAndDeadwood;
                    tint = DeadWoodColor;
                    return;
                case MountainRoadMiscMeshRole.GuardRailIron:
                case MountainRoadMiscMeshRole.ConvexMirrorPole:
                case MountainRoadMiscMeshRole.ConvexMirrorFrame:
                    surface = MountainRoadSurfaceKind.RustedIron;
                    tint = RustColor;
                    return;
                case MountainRoadMiscMeshRole.SnowPoleBody:
                    surface = MountainRoadSurfaceKind.PaleEnamel;
                    tint = SnowPoleColor;
                    return;
                case MountainRoadMiscMeshRole.SnowPoleBand:
                    surface = MountainRoadSurfaceKind.PaleEnamel;
                    tint = SnowColor;
                    return;
                case MountainRoadMiscMeshRole.ConvexMirrorFace:
                    surface = MountainRoadSurfaceKind.PaleEnamel;
                    tint = MirrorFaceColor;
                    return;
                case MountainRoadMiscMeshRole.UtilityCabinetBody:
                    surface = MountainRoadSurfaceKind.PaintedMetal;
                    tint = CabinetColor;
                    return;
                case MountainRoadMiscMeshRole.UtilityCabinetTrim:
                    surface = MountainRoadSurfaceKind.RustedIron;
                    tint = IronColor;
                    return;
                default:
                    throw new ArgumentOutOfRangeException(
                        nameof(role),
                        role,
                        null);
            }
        }

        private static void CreateColliderProxies(
            Transform parent,
            string name,
            IReadOnlyList<RuntimeOrientedBox> boxes)
        {
            for (int index = 0; index < boxes.Count; index++)
            {
                RuntimeOrientedBox box = boxes[index];
                GameObject proxy = CreateBoxColliderProxy(
                    $"{name} {index:00}",
                    parent,
                    box.Center,
                    box.Rotation,
                    box.Size);
                proxy.layer = parent.gameObject.layer;
            }
        }

        private static void AppendDeadTree(
            ICollection<RuntimeOrientedBox> target,
            MountainRoadMiscDescriptor item)
        {
            target.Add(new RuntimeOrientedBox(
                item.Position,
                item.Rotation,
                item.Size));
            Vector3 up = item.Rotation * Vector3.up;
            Quaternion firstBranch = item.Rotation *
                                     Quaternion.Euler(38f, 32f, 0f);
            Quaternion secondBranch = item.Rotation *
                                      Quaternion.Euler(-34f, -48f, 0f);
            target.Add(new RuntimeOrientedBox(
                item.Position + up * (item.Size.y * 0.23f),
                firstBranch,
                new Vector3(
                    item.Size.x * 0.34f,
                    item.Size.x * 0.34f,
                    item.Size.y * 0.28f)));
            target.Add(new RuntimeOrientedBox(
                item.Position + up * (item.Size.y * 0.36f),
                secondBranch,
                new Vector3(
                    item.Size.x * 0.29f,
                    item.Size.x * 0.29f,
                    item.Size.y * 0.21f)));
        }

        private static Transform BuildSemanticObject(
            Transform parent,
            MountainRoadMiscDescriptor item)
        {
            var root = new GameObject(item.StableId);
            root.transform.SetParent(parent, false);
            root.transform.localPosition = item.Position;
            root.transform.localRotation = item.Rotation;
            switch (item.Kind)
            {
                case MountainRoadMiscKind.GuardRail:
                    BuildGuardRailCollision(root.transform, item.Size);
                    break;
                case MountainRoadMiscKind.Culvert:
                    // Both headwalls are fitted to the channel after the anchors exist.
                    break;
                case MountainRoadMiscKind.ConvexMirror:
                    BuildMirrorCollision(root.transform, item.Size);
                    break;
                case MountainRoadMiscKind.UtilityCabinet:
                    BuildCabinetCollision(root.transform, item.Size);
                    break;
                case MountainRoadMiscKind.UtilityCable:
                    BuildUtilityCable(root.transform, item.Size);
                    break;
                case MountainRoadMiscKind.SnowPole:
                    // This marker is visual-only. Its stable root remains the
                    // source of the authored wind sound.
                    break;
                case MountainRoadMiscKind.AbandonedChair:
                    BuildChairCollision(root.transform, item.Size);
                    break;
                case MountainRoadMiscKind.TunnelLamp:
                    BuildTunnelLamp(root.transform, item.Size);
                    break;
                default:
                    throw new ArgumentOutOfRangeException(
                        nameof(item.Kind),
                        item.Kind,
                        null);
            }

            return root.transform;
        }

        private static void BuildGuardRailCollision(
            Transform root,
            Vector3 size)
        {
            CreateBoxColliderProxy(
                "Loose Iron Beam",
                root,
                Vector3.up * 0.19f,
                Quaternion.identity,
                new Vector3(size.x, 0.18f, size.z));
            for (int index = -1; index <= 1; index++)
            {
                CreateBoxColliderProxy(
                    "Guard Post",
                    root,
                    new Vector3(0f, -0.12f, index * size.z * 0.38f),
                    Quaternion.identity,
                    new Vector3(0.18f, size.y, 0.18f));
            }
        }

        private static void BuildCulvert(Transform root, Vector3 centre, Vector3 outward, float radius)
        {
            // A recessed throat, chipped lip and splayed stone cheek form a
            // single open mesh. The disk only closes the dark end of the pipe.
            const int sides = 16, rings = 9;
            var vertices = new Vector3[sides * rings];
            var uv = new Vector2[vertices.Length];
            var triangles = new int[((rings - 2) * 6 + 3) * sides];
            int cursor = 0;
            for (int i = 0; i < sides; i++)
            {
                float angle = i * (2f * Mathf.PI / sides);
                Vector2 spoke = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                Vector2 edge = spoke / Mathf.Max(Mathf.Abs(spoke.x), Mathf.Abs(spoke.y));
                Vector2 wall = new Vector2(edge.x * (1.06f - .09f * edge.y), edge.y * .73f);
                Add(0, spoke * radius, -.44f);
                Add(1, spoke * radius, -.035f);
                Add(2, spoke * (radius + .038f), .008f);
                Add(3, spoke * (radius + .115f), .008f);
                Add(4, spoke * (radius + .15f), -.04f);
                Add(5, wall * .94f, -.04f);
                Add(6, wall, -.12f);
                Add(7, wall, -.57f);
                Add(8, Vector2.zero, -.57f);
                void Add(int row, Vector2 xy, float depth)
                {
                    int id = row * sides + i;
                    vertices[id] = new Vector3(xy.x, xy.y, depth);
                    uv[id] = xy;
                    if (row == 0) return;
                    int next = row * sides + (i + 1) % sides;
                    if (row < rings - 1)
                    {
                        triangles[cursor++] = id - sides; triangles[cursor++] = id; triangles[cursor++] = next;
                    }
                    triangles[cursor++] = id - sides; triangles[cursor++] = next; triangles[cursor++] = next - sides;
                }
            }
            var stone = new GameObject("Culvert Headwall");
            stone.transform.SetParent(root, false);
            stone.transform.SetPositionAndRotation(root.parent.TransformPoint(centre),
                root.parent.rotation * Quaternion.LookRotation(outward));
            var mesh = new Mesh { name = stone.name, vertices = vertices, uv = uv, triangles = triangles };
            mesh.RecalculateNormals();
            stone.AddComponent<MeshFilter>().sharedMesh = mesh;
            stone.AddComponent<RuntimeGeneratedMeshOwner>().Initialize(mesh);
            stone.AddComponent<MeshRenderer>().sharedMaterial = RuntimePrimitiveFactory.DefaultMaterial;
            TextureSurface(stone, MountainRoadSurfaceKind.LayeredStone, SurfaceProjection.BoxXY, RockColor);
            var mouth = RuntimePrimitiveFactory.CreateCylinder("Visible Culvert Mouth", stone.transform,
                Vector3.back * .445f, new Vector3(radius * 2.04f, .015f, radius * 2.04f), TunnelDarkColor, false);
            mouth.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        }

        private static void BuildMirrorCollision(
            Transform root,
            Vector3 size)
        {
            CreateBoxColliderProxy(
                "Mirror Pole",
                root,
                new Vector3(0f, -0.15f, 0f),
                Quaternion.identity,
                new Vector3(0.10f, size.y, 0.10f));
        }

        private static void BuildCabinetCollision(
            Transform root,
            Vector3 size)
        {
            CreateBoxColliderProxy(
                "Service Cabinet",
                root,
                Vector3.zero,
                Quaternion.identity,
                size);
        }

        private static void BuildUtilityCable(Transform root, Vector3 size)
        {
            float half = size.x * 0.5f;
            for (int side = -1; side <= 1; side += 2)
            {
                TextureSurface(
                    RuntimePrimitiveFactory.CreateBox(
                        "Cable Pole",
                        root,
                        new Vector3(side * half, -0.05f, 0f),
                        new Vector3(0.16f, size.y, 0.16f),
                        DeadWoodColor,
                        true),
                    MountainRoadSurfaceKind.BarkAndDeadwood,
                    SurfaceProjection.BoxZY,
                    DeadWoodColor);
            }

            for (int segment = 0; segment < 3; segment++)
            {
                float t = (segment + 0.5f) / 3f;
                float x = Mathf.Lerp(-half, half, t);
                float sag = 0.28f * (1f - Mathf.Abs(t * 2f - 1f));
                // Fifty-five millimetres of cable is under one texel of
                // the composite; a sheet on it would only alias.
                RuntimePrimitiveFactory.CreateBox(
                    "Sagging Visible Cable",
                    root,
                    new Vector3(x, size.y * 0.44f - sag, 0f),
                    new Vector3(size.x / 3f + 0.04f, 0.055f, 0.055f),
                    TunnelDarkColor,
                    false);
            }
        }

        private static void BuildChairCollision(
            Transform root,
            Vector3 size)
        {
            CreateBoxColliderProxy(
                "Chair Seat",
                root,
                new Vector3(0f, -0.06f, 0f),
                Quaternion.identity,
                new Vector3(size.x, 0.12f, size.z));
            CreateBoxColliderProxy(
                "Chair Back",
                root,
                new Vector3(0f, size.y * 0.32f, size.z * 0.42f),
                Quaternion.identity,
                new Vector3(size.x, size.y * 0.65f, 0.10f));
            for (int x = -1; x <= 1; x += 2)
            {
                for (int z = -1; z <= 1; z += 2)
                {
                    CreateBoxColliderProxy(
                        "Chair Leg",
                        root,
                        new Vector3(
                            x * size.x * 0.36f,
                            -size.y * 0.32f,
                            z * size.z * 0.36f),
                        Quaternion.identity,
                        new Vector3(0.08f, size.y * 0.6f, 0.08f));
                }
            }
        }

        private static GameObject CreateBoxColliderProxy(
            string name,
            Transform parent,
            Vector3 localPosition,
            Quaternion localRotation,
            Vector3 size)
        {
            var proxy = new GameObject(name);
            proxy.transform.SetParent(parent, false);
            proxy.transform.localPosition = localPosition;
            proxy.transform.localRotation = localRotation;
            proxy.AddComponent<BoxCollider>().size = size;
            return proxy;
        }

        private static void BuildTunnelLamp(Transform root, Vector3 size)
        {
            TextureSurface(
                RuntimePrimitiveFactory.CreateBox(
                    "Lamp Housing",
                    root,
                    Vector3.up * 0.07f,
                    size,
                    IronColor,
                    false),
                MountainRoadSurfaceKind.RustedIron,
                IronColor);

            // MountainRoadAtmosphere drives this lens through its own
            // property block every frame; it is a practical, not a
            // material, and takes no sheet.
            RuntimePrimitiveFactory.CreateBox(
                "Warm Lamp Lens",
                root,
                Vector3.down * 0.035f,
                new Vector3(size.x * 0.72f, 0.06f, size.z * 0.78f),
                LampLensColor,
                false);
        }

        private static void BuildRidges(
            Transform parent,
            IReadOnlyList<MountainRoadRidgeDescriptor> ridges)
        {
            var mid = new List<MountainRoadRidgeDescriptor>();
            var snowy = new List<MountainRoadRidgeDescriptor>();
            for (int index = 0; index < ridges.Count; index++)
            {
                if (ridges[index].Layer == MountainRoadRidgeLayer.Mid)
                {
                    mid.Add(ridges[index]);
                }
                else
                {
                    snowy.Add(ridges[index]);
                }
            }

            // The two rings do not wear the same sheet, so each names its
            // kind ONCE and hands the same value to the bake and to the
            // recipe. Splitting them would tile the far ring at the stone
            // pitch while its snow recipe declared another.
            const MountainRoadSurfaceKind midSurface =
                MountainRoadSurfaceKind.LayeredStone;
            const MountainRoadSurfaceKind snowSurface =
                MountainRoadSurfaceKind.WindSnow;
            Stopwatch meshTimer = Stopwatch.StartNew();
            Mesh midMesh = MountainRoadSceneryMeshFactory.CreateRidges(
                "Middle Rock Ridges",
                mid,
                midSurface);
            CreateTerrainMeshObject(
                "Middle Rock Ridges",
                parent,
                midMesh,
                meshTimer.Elapsed.TotalMilliseconds,
                MiddleRidgeColor,
                false,
                ShadowCastingMode.On,
                midSurface,
                null,
                GameLog.Field("ridge_count", mid.Count));
            meshTimer.Restart();
            Mesh snowMesh = MountainRoadSceneryMeshFactory.CreateRidges(
                "Far Snowy Mountain Ring",
                snowy,
                snowSurface);
            GameObject snow = CreateTerrainMeshObject(
                "Far Snowy Mountain Ring",
                parent,
                snowMesh,
                meshTimer.Elapsed.TotalMilliseconds,
                FarSnowyRidgeColor,
                false,
                ShadowCastingMode.Off,
                snowSurface,
                null,
                GameLog.Field("ridge_count", snowy.Count));
            snow.GetComponent<MeshRenderer>().receiveShadows = false;
        }

        private static void CreateBoxBatch(
            Transform parent,
            string name,
            IReadOnlyList<RuntimeOrientedBox> boxes,
            Color color,
            bool collider)
        {
            if (boxes.Count == 0)
            {
                return;
            }

            GameObject batch =
                RuntimePrimitiveFactory.CreateCombinedOrientedBoxes(
                    name,
                    parent,
                    boxes,
                    color,
                    collider,
                    BarkMetersPerTile,
                    RuntimeWorldUvMode.BoxProjected);
            MountainRoadSurfaceAppearance.ApplyCombined(
                batch.GetComponent<Renderer>(),
                MountainRoadSurfaceKind.BarkAndDeadwood,
                color);
        }

        /// <summary>
        /// One hand-built mountain mesh. Every such mesh bakes its UVs at
        /// its own recipe's metre pitch, so it takes the combined path: the
        /// sheet, the compensated tint and the surface response ride a
        /// property block and no per-object material is created.
        /// </summary>
        private static GameObject CreateMeshObject(
            string name,
            Transform parent,
            Mesh mesh,
            Color color,
            bool collider,
            ShadowCastingMode shadowCasting,
            MountainRoadSurfaceKind surface,
            Material sharedMaterial = null)
        {
            if (mesh == null)
            {
                throw new ArgumentNullException(nameof(mesh));
            }

            var result = new GameObject(name);
            result.transform.SetParent(parent, false);
            result.AddComponent<MeshFilter>().sharedMesh = mesh;
            result.AddComponent<RuntimeGeneratedMeshOwner>().Initialize(mesh);
            var renderer = result.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode = shadowCasting;
            RuntimePrimitiveFactory.SetColor(renderer, color);
            MountainRoadSurfaceAppearance.ApplyCombined(
                renderer,
                surface,
                color,
                sharedMaterial ?? RuntimePrimitiveFactory.DefaultMaterial);
            if (collider)
            {
                result.AddComponent<MeshCollider>().sharedMesh = mesh;
            }

            return result;
        }

        /// <summary>
        /// Gives one mountain primitive its sheet. A caller with nothing to
        /// sample - the darkness behind the tunnel mouth, the culvert bore,
        /// a sagging span of cable, the lamp lens the atmosphere flickers -
        /// passes no surface and keeps its flat colour.
        /// </summary>
        private static void TextureSurface(
            GameObject instance,
            MountainRoadSurfaceKind? surface,
            Color tint)
        {
            if (instance == null || !surface.HasValue)
            {
                return;
            }

            MountainRoadSurfaceAppearance.Apply(
                instance.GetComponent<Renderer>(),
                surface.Value,
                tint);
        }

        /// <summary>
        /// The same, for a primitive whose readable face its proportions
        /// would not find - a thin seam panel, a bent marker pole.
        /// </summary>
        private static void TextureSurface(
            GameObject instance,
            MountainRoadSurfaceKind surface,
            SurfaceProjection projection,
            Color tint)
        {
            if (instance == null)
            {
                return;
            }

            MountainRoadSurfaceAppearance.Apply(
                instance.GetComponent<Renderer>(),
                surface,
                projection,
                tint);
        }
    }
}
