using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Rendering;
using Triangle = BarPromenade.GroundSurfacePartitioner.Triangle;
using Vertex = BarPromenade.GroundSurfacePartitioner.Vertex;

namespace BarPromenade
{
    /// <summary>The physical material and coating precedence of one source submesh.</summary>
    internal readonly struct CityGroundSurfaceRegion
    {
        internal CityGroundSurfaceRegion(FootstepGroundKind kind, int priority, bool carriageway = false)
        { Kind = kind; Priority = priority; Carriageway = carriageway; }
        internal FootstepGroundKind Kind { get; }
        internal int Priority { get; }
        internal bool Carriageway { get; }
    }

    /// <summary>One owner for the City's ground coatings. Builders supply their
    /// measured surfaces; priority partitioning removes buried/overlapping skins,
    /// and render/collision sectors preserve their exact planes and UVs.</summary>
    [DisallowMultipleComponent]
    internal sealed partial class CityGroundSurfaceSystem : MonoBehaviour
    {
        internal const float SectorSize = 48f;
        internal const float MaximumPaintProjectionDistance = .45f;
        private const float SurfaceBucketSize = 2f;
        private const float SupportBucketSize = 1f;
        private const float EdgeBucketSize = .5f;
        private readonly List<Source> sources = new List<Source>();
        private readonly List<Style> styles = new List<Style>();
        private readonly List<Collider> replacedColliders = new List<Collider>();
        private readonly List<DynamicRegion> dynamicRegions = new List<DynamicRegion>();
        private readonly Dictionary<Vector2Int, List<int>> supports = new Dictionary<Vector2Int, List<int>>();
        private readonly List<Triangle> supportFaces = new List<Triangle>();
        private readonly List<Rect> supportBounds = new List<Rect>();
        private readonly List<SupportPlane> supportPlanes = new List<SupportPlane>();
        private readonly List<GroundSurfacePartitioner.Footprint> supportContours = new List<GroundSurfacePartitioner.Footprint>();
        private readonly Dictionary<(int, FootstepGroundKind, bool, bool), int> projectedStyles = new();
        private bool buildCollision;
        private CityLayout talusLayout;
        private bool sealedSurface;
        private CityLayout grassLayout;
        private CityDecorationPlan grassDecorations;
        private CitySeacoastPlan grassCoast;
        private HomeExteriorContextPlan grassHome;
        private CityGrassSurface grassSupport;
        internal bool CanGrowGrassAt(Vector2 cityPoint) =>
            grassSupport != null && grassSupport.TrySample(cityPoint, out _, out _, out _);
        private bool recordingGrass;
        private readonly Dictionary<int, FootstepGroundKind> plantingKinds = new();
        private static readonly int PlantingGroundKindId = Shader.PropertyToID("_GroundKind");
        private readonly List<Source> grassScenery = new List<Source>();
        private readonly List<Source> jointScenery = new List<Source>();
        internal void RegisterGrassScenery(Transform root)
        {
            if(root==null)return;
            foreach(var filter in root.GetComponentsInChildren<MeshFilter>(true))
            {
                if(filter.sharedMesh==null||!filter.sharedMesh.isReadable||!filter.TryGetComponent<Renderer>(out var renderer))continue;
                bool ground=false;
                foreach(Material material in renderer.sharedMaterials)
                    if(material!=null&&material.HasProperty("_GroundKind")){ground=true;break;}
                if (ground) grassScenery.Add(new Source(renderer, 0, false, false, null));
            }
        }

        internal static void RegisterJointScenery(Renderer renderer)
        {
            CityGroundSurfaceSystem system = renderer.GetComponentInParent<CityGroundSurfaceSystem>(true);
            if (system != null) system.jointScenery.Add(new Source(renderer, 0, false, false, null));
        }
        internal void SetGrassContext(CityLayout layout, CitySeacoastPlan coast = null, HomeExteriorContextPlan home = null,
            CityDecorationPlan decorations = null)
        { grassLayout = layout; grassCoast = coast; grassHome = home; grassDecorations = decorations; }
        internal void BuildSoilTreesAndLeaves(bool lower, bool ridge) =>
            RuntimeComposition.RunSynchronously(BuildSoilTreesAndLeavesSteps(lower, ridge));

        internal IEnumerator BuildSoilTreesAndLeavesSteps(bool lower, bool ridge,
            CityCemeteryPlan cemetery = null, RoadWalkableArea walkable = null)
        {
            if (grassSupport == null) yield break;
            var sites = CityLeafSite.Build(grassLayout, lower, ridge, cemetery, grassHome);
            if (lower)
            {
                yield return CitySoilTrees.BuildLowerSteps(transform, grassLayout, grassSupport, sites, walkable);
                yield return new CompositionStep("soil_tree_placement", .99f);
            }
            CityLeafField.Create(transform, grassSupport, GetComponent<CityWindField>(), sites);
        }

        internal int SourceCount => sources.Count;
        internal int SurfaceTriangleCount { get; private set; }
        internal int SectorCount { get; private set; }
        internal double BuildMilliseconds { get; private set; }

        internal static CityGroundSurfaceSystem Begin(Transform parent, bool collision = true,
            CityLayout talusLayout = null)
        {
            var system = parent.gameObject.AddComponent<CityGroundSurfaceSystem>();
            system.buildCollision = collision;
            system.talusLayout = talusLayout;
            return system;
        }

        internal static void Register(GameObject source, int priority = 10, bool paint = false, bool dynamic = false)
        {
            if (source == null) return;
            foreach (Renderer renderer in source.GetComponents<Renderer>()) Register(renderer, priority, paint, dynamic);
        }

        internal static void Register(Renderer renderer, int priority = 10, bool paint = false, bool dynamic = false)
            => Register(renderer, priority, paint, dynamic, null);

        internal static void RegisterPaintRelief(Renderer renderer, int priority, Func<Vector2, float> depthAtUv)
            => Register(renderer, priority, true, false, null, depthAtUv);

        internal static void Register(GameObject source, IReadOnlyList<CityGroundSurfaceRegion> regions, bool dynamic = false)
        {
            if (source == null) return;
            foreach (Renderer renderer in source.GetComponents<Renderer>()) Register(renderer, regions, dynamic);
        }

        internal static void Register(Renderer renderer, IReadOnlyList<CityGroundSurfaceRegion> regions, bool dynamic = false)
        {
            if (regions == null) throw new ArgumentNullException(nameof(regions));
            int priority = int.MinValue;
            for (int i = 0; i < regions.Count; i++) priority = Mathf.Max(priority, regions[i].Priority);
            Register(renderer, priority, false, dynamic, regions);
        }

        private static void Register(Renderer renderer, int priority, bool paint, bool dynamic,
            IReadOnlyList<CityGroundSurfaceRegion> regions, Func<Vector2, float> depthAtUv = null)
        {
            if (renderer == null) return;
            CityGroundSurfaceSystem system = renderer.GetComponentInParent<CityGroundSurfaceSystem>(true);
            if (system == null) return;
            for (int i = 0; i < system.sources.Count; i++)
                if (system.sources[i].Renderer == renderer)
                {
                    Source existing = system.sources[i];
                    existing.Priority = priority; existing.Paint = paint; existing.PaintDepth = depthAtUv; existing.SetRegions(regions);
                    return;
                }
            var source = new Source(renderer, priority, paint, dynamic, regions) { PaintDepth = depthAtUv };
            // Sand stays readable for treading. Register its material in order,
            // then capture the dense mesh once, with the final ground sources.
            bool deferredSand = !system.sealedSurface && dynamic && renderer.TryGetComponent<CitySandTreading>(out _);
            system.Capture(source, stylesOnly: deferredSand || (system.indexRead != null && !dynamic));
            if (system.sealedSurface)
            {
                if (!dynamic) throw new InvalidOperationException("Static ground registered after City surface completion: " + renderer.name);
                system.RebuildDynamic(source);
            }
            else system.sources.Add(source);
        }

        internal static void ReplaceCollider(Collider collider)
        {
            if (collider == null) return;
            CityGroundSurfaceSystem system = collider.GetComponentInParent<CityGroundSurfaceSystem>(true);
            if (system != null && !system.replacedColliders.Contains(collider)) system.replacedColliders.Add(collider);
        }

        internal void FinalizeSurface() => RuntimeComposition.RunSynchronously(FinalizeSurfaceSteps(false));

        internal IEnumerator FinalizeSurfaceSteps(bool background, CityBankStreaming banks = null,
            Camera streamingView = null, Action<CityGrassSurface> fitToGround = null)
        {
            if (sealedSurface) yield break;
            yield return OpenSectorArchive(banks);
            using var partitionAllocations = CreatePartitionAllocationRecorder(out string partitionAllocationStatus);
            bool recordPartitionAllocations = partitionAllocationStatus == "available";
            long partitionAllocationCount = -1;
            var timer = System.Diagnostics.Stopwatch.StartNew();
            foreach (Source source in sources)
            {
                // The archive already owns static support. Sand only contributes
                // its ordered top faces to planting. A rejected archive below
                // recaptures all sources, including the coarse support mesh.
                bool sandTop = background && bakedGround != null && source.Dynamic &&
                    source.Renderer.TryGetComponent<CitySandTreading>(out _);
                Capture(source, stylesOnly: bakedGround != null && !source.Dynamic, topOnly: sandTop);
                if (sandTop)
                {
                    var faces = source.Top;
                    yield return Task.Run(() => SortTopFaces(faces));
                }
                if (background) yield return new CompositionStep("ground_capture", .98f);
            }
            if (background) yield return new CompositionStep("ground_capture", .98f);
            double captureMilliseconds = timer.Elapsed.TotalMilliseconds;
            sources.Sort((a, b) => a.Priority != b.Priority ? b.Priority.CompareTo(a.Priority) : a.Order.CompareTo(b.Order));
            supports.Clear();
            supportFaces.Clear(); supportBounds.Clear(); supportPlanes.Clear(); supportContours.Clear();
            foreach (Source source in sources)
                if (source.Dynamic && source.Renderer.GetComponent<CitySandTreading>() == null)
                    dynamicRegions.Add(new DynamicRegion(source));

            int capturedStyles = styles.Count;
#if UNITY_EDITOR
            if (bakingGround != null) bakingGround.CapturedStyles = capturedStyles;
#endif
            if (bakedGround != null && !bakedGround.Matches(capturedStyles, dynamicRegions.Count))
            {
                // A different source composition uses the authoring path, including its full triangles.
                bakedGround = null;
                foreach (Source source in sources) Capture(source);
            }
            if (bakedGround == null)
            {
                int indexed = 0;
                foreach (Source source in sources)
                {
                    if (source.Paint) continue;
                    foreach (Triangle triangle in source.Support)
                    {
                        IndexSupport(triangle);
                        if (background && ++indexed % 1024 == 0)
                            yield return new CompositionStep("ground_support_index", .98f);
                    }
                }
                // Painting is projected onto the actual support triangles, including
                // their grade breaks. Merely moving a paint quad's corners would
                // introduce a second plane across a road bend.
                foreach (Source source in sources)
                    if (source.Paint)
                        yield return ProjectPaint(source, background);
            }
            else
            {
                int checkedBrushes = 0;
                foreach (var brush in bakedGround.Brushes)
                {
                    if (ProjectedStyle(brush.Paint, brush.Kind, brush.Road, brush.Shared) != brush.Result)
                        throw new System.IO.InvalidDataException("Invalid baked ground paint slot.");
                    if (background && ++checkedBrushes % 128 == 0)
                        yield return new CompositionStep("ground_paint_styles", .98f);
                }
                if (styles.Count != bakedGround.BaseStyles)
                    throw new System.IO.InvalidDataException("Invalid baked ground material count.");
                for (int i = 0; i < dynamicRegions.Count; i++)
                {
                    dynamicRegions[i].Coatings.AddRange(bakedGround.DynamicCoatings[i]);
                    if (background && (i + 1) % 16 == 0)
                        yield return new CompositionStep("ground_dynamic_coatings", .98f);
                }
            }
            double paintMilliseconds = timer.Elapsed.TotalMilliseconds;
            bakeBaseStyles = styles.Count;
            var input = new List<Triangle>();
            var sides = new List<Triangle>();
            int routed = 0;
            if (bakedGround == null)
            {
                foreach (Source source in sources)
                {
                    if (source.Dynamic) continue;
                    foreach (Triangle triangle in source.Top)
                    {
                        if (background && ++routed % 1024 == 0)
                            yield return new CompositionStep("ground_route_faces", .98f);
                        Rect bounds = Bounds(triangle);
                        bool meetsDynamic = false;
                        foreach (DynamicRegion region in dynamicRegions)
                            if (bounds.Overlaps(region.Bounds)) { meetsDynamic = true; break; }
                        if (!meetsDynamic) { input.Add(triangle); continue; }
                        var pieces = new List<Triangle> { triangle };
                        foreach (DynamicRegion region in dynamicRegions)
                        {
                            foreach (Triangle piece in pieces) region.Coatings.AddRange(GroundSurfacePartitioner.ClipToRect(piece, region.Bounds));
                            var outside = new List<Triangle>();
                            foreach (Triangle piece in pieces) outside.AddRange(GroundSurfacePartitioner.SubtractRect(piece, region.Bounds));
                            pieces = outside;
                        }
                        input.AddRange(pieces);
                    }
                    if (!source.Paint) sides.AddRange(source.Sides);
                }
            }
            double routingMilliseconds = timer.Elapsed.TotalMilliseconds;
            if (background) yield return new CompositionStep("ground_project_paint", .98f);
            List<Triangle> surface = null;
            GroundSurfacePartitioner.Statistics statistics = default;
            double partitionMilliseconds = routingMilliseconds, perimeterMilliseconds = routingMilliseconds;
            if (bakedGround == null)
            {
                OrderByPriority(input);
                if (background && !recordPartitionAllocations)
                {
                    // Triangles carry plain positions, attributes and style indices.
                    // Meshes, materials and contacts are still captured and published on the main thread.
                    var partition = Task.Run(() =>
                    {
                        var result = GroundSurfacePartitioner.Partition(input, out var stats, SurfaceBucketSize);
                        return (result, stats);
                    });
                    yield return partition;
                    (surface, statistics) = partition.GetAwaiter().GetResult();
                }
                else
                {
                    if (recordPartitionAllocations) { partitionAllocations.Reset(); partitionAllocations.Start(); }
                    try
                    {
                        surface = GroundSurfacePartitioner.Partition(input, out statistics, SurfaceBucketSize);
                    }
                    finally
                    {
                        if (recordPartitionAllocations) partitionAllocations.Stop();
                    }
                }
                if (recordPartitionAllocations)
                {
                    ProfilerRecorderSample sample = partitionAllocations.Count > 0 ? partitionAllocations.GetSample(0) : default;
                    // Partition constructs result storage even for empty input;
                    // an absent/zero sample cannot describe this measured scope.
                    if (sample.Count > 0) partitionAllocationCount = sample.Count;
                    else partitionAllocationStatus = "unavailable";
                }
                partitionMilliseconds = timer.Elapsed.TotalMilliseconds;
                if (background) yield return new CompositionStep("ground_partition", .98f);
                surface = ApplyBuildingPerimeters(surface);
                surface = ApplyResidentialCourtyards(surface);
                perimeterMilliseconds = timer.Elapsed.TotalMilliseconds;
                if (background)
                {
                    List<Triangle> prepared = surface;
                    var conform = Task.Run(() => GroundSurfacePartitioner.Conform(prepared, bucketSize: EdgeBucketSize));
                    yield return conform;
                    surface = conform.GetAwaiter().GetResult();
                }
                else surface = GroundSurfacePartitioner.Conform(surface, bucketSize: EdgeBucketSize);
                if (background) yield return new CompositionStep("ground_conform", .98f);
            }
            else
            {
                RestoreCoatingStyles(bakedGround);
                if (background) yield return new CompositionStep("ground_restore_styles", .98f);
            }
            double conformMilliseconds = timer.Elapsed.TotalMilliseconds;
            CityGrassSurface grass = null;
            if (grassLayout != null)
            {
                grass = new CityGrassSurface(grassLayout, grassHome, grassCoast, grassDecorations?.Descriptors,
                    playgroundLandscape);
                grassSupport=grass;
                int plantedFaces = 0;
                if (bakedGround != null)
                {
                    grass.UseIndex(bakedGround.Grass);
                    if (background) yield return new CompositionStep("ground_grass_index", .98f);
                    // Profiles in the joint palette still refer to the live donor materials.
                    int donors = 0;
                    foreach (Source source in grassScenery)
                    {
                        Capture(source, stylesOnly: true);
                        if (background && ++donors % 64 == 0) yield return new CompositionStep("ground_grass_styles", .98f);
                    }
                    foreach (Source source in jointScenery)
                    {
                        Capture(source, stylesOnly: true);
                        if (background && ++donors % 64 == 0) yield return new CompositionStep("ground_joint_styles", .98f);
                    }
                }
                else
                {
                    foreach (Triangle triangle in surface)
                    {
                        AddGrassFace(triangle);
                        if (background && ++plantedFaces % 4096 == 0)
                            yield return new CompositionStep("ground_planting_faces", .98f);
                    }
                    foreach (Source source in grassScenery) AddSceneryGrassFaces(source);
                    foreach (Source source in jointScenery) AddSceneryGrassFaces(source);
#if UNITY_EDITOR
                    if (bakingGround != null)
                    {
                        using var bytes = new System.IO.MemoryStream();
                        using var writer = new System.IO.BinaryWriter(bytes);
                        grass.WritePlantingIndex(writer);
                        bakingGround.Grass = bytes.ToArray();
                    }
#endif
                }
                // Sand is deformable, but its upper-beach plant roots are stable.
                // Grave excavation regions deliberately never receive rooted plants.
                foreach (Source source in sources)
                    if (source.Dynamic && source.Renderer.GetComponent<CitySandTreading>() != null)
                        foreach (Triangle triangle in source.Top)
                        {
                            AddGrassFace(triangle);
                            if (background && ++plantedFaces % 4096 == 0)
                                yield return new CompositionStep("ground_sand_roots", .98f);
                        }
            }
            SurfaceTriangleCount = bakedGround?.TriangleCount ?? surface.Count;
            var localSurfaces = new List<Triangle>[dynamicRegions.Count];
            recordingGrass = grass != null;
            for (int i = 0; i < localSurfaces.Length; i++)
            {
                int index = i;
                yield return ComposeDynamicSteps(dynamicRegions[i], background, value => localSurfaces[index] = value);
                if (background) yield return new CompositionStep("ground_dynamic_surface", .98f);
            }
            recordingGrass = false;
            fitToGround?.Invoke(grass);
            yield return ApplyGroundedFacades(surface, localSurfaces, background);
            if (background) yield return new CompositionStep("ground_grass", .98f);
            double beforeJoints = timer.Elapsed.TotalMilliseconds;
            yield return PrepareStaticJointSteps(surface, localSurfaces, background);
            if (background) yield return new CompositionStep("ground_joints", .98f);
            CoatingJointBuildMilliseconds = timer.Elapsed.TotalMilliseconds - beforeJoints;
            grassScenery.Clear();
            jointScenery.Clear();
            surface?.AddRange(sides);
            Transform sectors = new GameObject("City Ground").transform;
            sectors.SetParent(transform, false);
            if (bakedGround != null) yield return LoadBakedSectors(sectors, banks);
            else yield return BuildSectorSteps(sectors, surface, buildCollision, background, banks);
#if UNITY_EDITOR
            if (bakingGround != null) SaveBakeIndex();
#endif
            bakedGround = null;
            for (int i = 0; i < localSurfaces.Length; i++)
                PublishDynamic(dynamicRegions[i], localSurfaces[i], staticJointField);
            foreach (Source source in sources)
            {
                if (source.Dynamic) continue;
                source.Renderer.enabled = false;
                CityWetSurfaceRegistry.Unregister(source.Renderer);
                foreach (Collider collider in source.Renderer.GetComponents<Collider>()) collider.enabled = false;
            }
            foreach (Collider collider in replacedColliders) if (collider != null) collider.enabled = false;
            if (grass != null)
            {
                if (background) yield return new CompositionStep("ground_publish", .99f);
                int inspected = 0;
                foreach (Collider collider in GetComponentsInChildren<Collider>(true))
                {
                    if (background && ++inspected % 768 == 0)
                        yield return new CompositionStep("ground_obstacles", .99f);
                    if (!collider.enabled || collider.isTrigger) continue;
                    Bounds bounds = collider.bounds;
                    if (bounds.size.y < .1f || bounds.size.x < .05f || bounds.size.z < .05f) continue;
                    var stamped = collider.GetComponentInParent<FootstepGround>();
                    if (stamped != null && (collider is not BoxCollider ||
                        stamped.Kind is not (FootstepGroundKind.Stone or FootstepGroundKind.Concrete))) continue;
                    if (grass.Home == null)
                    {
                        grass.AddObstacle(bounds, collider is MeshCollider ? collider : null);
                        continue;
                    }
                    // Home's view is rotated; transform all bounds corners, not just its centre.
                    Bounds cityBounds = new Bounds(grass.ToCity(bounds.center), Vector3.zero);
                    for (int corner = 0; corner < 8; corner++)
                        cityBounds.Encapsulate(grass.ToCity(new Vector3((corner & 1) == 0 ? bounds.min.x : bounds.max.x,
                            (corner & 2) == 0 ? bounds.min.y : bounds.max.y, (corner & 4) == 0 ? bounds.min.z : bounds.max.z)));
                    grass.AddObstacle(cityBounds, collider is MeshCollider ? collider : null);
                }
                if (buildingPerimeters != null)
                    foreach (var footprint in buildingPerimeters.Footprints)
                    {
                        Rect body = footprint.BodyFootprint.Bounds;
                        grass.AddObstacle(new Bounds(new Vector3(body.center.x, 0, body.center.y),
                            new Vector3(body.width, 1000, body.height)));
                    }
                if (background) yield return new CompositionStep("ground_obstacles", .99f);
                var wind = gameObject.AddComponent<CityWindField>();
                wind.Initialize(grass);
                var field = CityGrassField.Create(transform, grassLayout, grass, wind);
                if (streamingView != null)
                {
                    yield return new CompositionStep("ground_grass_templates", .99f);
                    yield return field.PrepareViewSteps(streamingView);
                }
            }
            supports.Clear();
            supportFaces.Clear(); supportBounds.Clear(); supportPlanes.Clear(); supportContours.Clear();
            foreach (Source source in sources)
            {
                source.Support = null;
                if (!source.Dynamic || source.Renderer.GetComponent<CitySandTreading>() != null)
                { source.Top = null; source.Sides = null; }
            }
            sealedSurface = true;
            BuildMilliseconds = timer.Elapsed.TotalMilliseconds;
            GameLog.Debug("city", "ground_surface_complete", GameLog.Field("sources", sources.Count),
                GameLog.Field("sectors", SectorCount), GameLog.Field("triangles", SurfaceTriangleCount),
                GameLog.Field("candidates", statistics.CandidatePairs), GameLog.Field("bucket_entries", statistics.BucketEntriesVisited),
                GameLog.Field("clipped_pairs", statistics.ClippedPairs),
                GameLog.Field("input_triangles", statistics.InputTriangles),
                GameLog.Field("partition_allocation_status", partitionAllocationStatus),
                GameLog.Field("partition_allocation_count", partitionAllocationCount),
                GameLog.Field("duration_ms", BuildMilliseconds),
                GameLog.Field("capture_ms", captureMilliseconds), GameLog.Field("paint_ms", paintMilliseconds - captureMilliseconds),
                GameLog.Field("routing_ms", routingMilliseconds - paintMilliseconds),
                GameLog.Field("partition_ms", partitionMilliseconds - routingMilliseconds),
                GameLog.Field("perimeter_ms", perimeterMilliseconds - partitionMilliseconds),
                GameLog.Field("conform_ms", conformMilliseconds - perimeterMilliseconds),
                GameLog.Field("joints_ms", CoatingJointBuildMilliseconds),
                GameLog.Field("publish_ms", BuildMilliseconds - conformMilliseconds));
        }

        private static ProfilerRecorder CreatePartitionAllocationRecorder(out string status)
        {
            status = "disabled";
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-bp-ground-allocations") < 0) return default;
            status = "unavailable";
            ProfilerRecorder recorder = default;
            bool retained = false;
            long calibrationCount = -1, calibrationValue = -1;
            try
            {
                recorder = new ProfilerRecorder(ProfilerCategory.Memory, "GC.Alloc", 1,
                    ProfilerRecorderOptions.WrapAroundWhenCapacityReached | ProfilerRecorderOptions.SumAllSamplesInFrame |
                    ProfilerRecorderOptions.CollectOnlyOnCurrentThread);
                if (!recorder.Valid) return default;
                recorder.Start();
                GC.KeepAlive(new byte[16]);
                recorder.Stop();
                if (recorder.Count > 0) recorder.GetSample(0);
                recorder.Reset(); recorder.Start();
                var control = new byte[16384];
                recorder.Stop();
                ProfilerRecorderSample positive = recorder.Count > 0 ? recorder.GetSample(0) : default;
                GC.KeepAlive(control);
                calibrationCount = positive.Count; calibrationValue = positive.Value;
                if (positive.Count != 1) return default;
                recorder.Reset();
                status = "available";
                retained = true;
                return recorder;
            }
            catch (Exception) { return default; }
            finally
            {
                if (!retained) recorder.Dispose();
                GameLog.Debug("city", "ground_allocation_calibration", GameLog.Field("status", status),
                    GameLog.Field("count", calibrationCount), GameLog.Field("raw_value", calibrationValue));
            }
        }

        private void AddGrassFace(Triangle triangle)
        {
            if (!plantingKinds.TryGetValue(triangle.Surface, out FootstepGroundKind plants))
            {
                Style style = styles[triangle.Surface];
                // The fallback footsteps alone do not grant permission to plant a deck.
                plants = style.Material.HasProperty(PlantingGroundKindId)
                    ? (GroundSurfaceKind)style.Properties.GetFloat(PlantingGroundKindId) switch
                    {
                        GroundSurfaceKind.Soil => FootstepGroundKind.Soil,
                        GroundSurfaceKind.Lawn => FootstepGroundKind.Grass,
                        GroundSurfaceKind.Sand => FootstepGroundKind.Sand,
                        _ => FootstepGroundKind.None
                    }
                    : FootstepGroundKind.None;
                plantingKinds.Add(triangle.Surface, plants);
            }
            grassSupport.Add(grassSupport.ToCity(triangle.A.Position), grassSupport.ToCity(triangle.B.Position),
                grassSupport.ToCity(triangle.C.Position), plants);
        }

        private void AddSceneryGrassFaces(Source source)
        {
            if (source.Top == null) Capture(source);
            foreach (Triangle triangle in source.Top) AddGrassFace(triangle);
        }

        private void Capture(Source source, bool stylesOnly = false, bool topOnly = false)
        {
            MeshFilter filter = source.Renderer.GetComponent<MeshFilter>();
            if (filter == null || filter.sharedMesh == null) throw new InvalidOperationException("Ground needs a MeshFilter: " + source.Renderer.name);
            Mesh mesh = filter.sharedMesh;
            if (source.Regions != null && source.Regions.Length != mesh.subMeshCount)
                throw new InvalidOperationException("Ground region count must match its submeshes: " + source.Renderer.name);
            if (!stylesOnly && !mesh.isReadable)
            {
                if (source.Top != null) return;
                throw new InvalidOperationException("Ground source uploaded before registration: " + source.Renderer.name);
            }
            Matrix4x4 matrix = transform.worldToLocalMatrix * source.Renderer.transform.localToWorldMatrix;
            bool identity = matrix.Equals(Matrix4x4.identity);
            Vertex[] vertices = null;
            if (!stylesOnly)
            {
                Vector3[] positions = mesh.vertices, normals = mesh.normals;
                Vector2[] uv = mesh.uv;
                Color[] colors = mesh.colors;
                var road = new List<Vector4>(); mesh.GetUVs(GroundSurfaceCoordinates.Channel, road);
                Matrix4x4 normalMatrix = matrix.inverse.transpose;
                vertices = new Vertex[positions.Length];
                for (int i = 0; i < vertices.Length; i++)
                {
                    Vector3 normal = normals.Length == positions.Length ? normals[i] : Vector3.up;
                    vertices[i] = new Vertex(identity ? positions[i] : matrix.MultiplyPoint3x4(positions[i]),
                        (identity ? normal : normalMatrix.MultiplyVector(normal)).normalized,
                        uv.Length == positions.Length ? uv[i] : Vector2.zero,
                        road.Count == positions.Length ? road[i] : Vector4.zero,
                        colors.Length == positions.Length ? colors[i] : Color.white);
                }
                int triangleCapacity = 0;
                for (int i = 0; i < mesh.subMeshCount; i++) triangleCapacity += (int)mesh.GetIndexCount(i) / 3;
                if (source.Top == null) source.Top = new List<Triangle>(triangleCapacity); else source.Top.Clear();
                if (source.Sides == null) source.Sides = new List<Triangle>(); else source.Sides.Clear();
            }
            Material[] materials = source.Renderer.sharedMaterials;
            FootstepGround marker = source.Renderer.GetComponentInParent<FootstepGround>(true);
            FootstepGroundKind kind = marker != null ? marker.Kind : source.Paint ? FootstepGroundKind.None : FootstepGroundKind.Soil;
            for (int slot = 0; slot < mesh.subMeshCount; slot++)
            {
                FootstepGroundKind regionKind = source.Regions != null ? source.Regions[slot].Kind : kind;
                int priority = source.Regions != null ? source.Regions[slot].Priority : source.Priority;
                var block = new MaterialPropertyBlock();
                source.Renderer.GetPropertyBlock(block, slot);
                if (block.isEmpty) source.Renderer.GetPropertyBlock(block);
                bool carriageway = source.Regions != null && source.Regions[slot].Carriageway;
                int style = FindStyle(new Style(source.Renderer, slot, materials[Mathf.Min(slot, materials.Length - 1)],
                    block, regionKind, priority, carriageway, source.Regions != null));
                if (stylesOnly) continue;
                int[] indices = mesh.GetTriangles(slot);
                for (int index = 0; index < indices.Length; index += 3)
                {
                    Triangle triangle = new Triangle(vertices[indices[index]], vertices[indices[index + 1]], vertices[indices[index + 2]], style);
                    Vector3 cross = Vector3.Cross(triangle.B.Position - triangle.A.Position, triangle.C.Position - triangle.A.Position);
                    if (cross.y > .0000001f) source.Top.Add(triangle);
                    else if (Mathf.Abs(cross.y) < cross.magnitude * .05f && !source.Paint) source.Sides.Add(triangle);
                }
            }
            if (stylesOnly || topOnly) return;
            // Combined imported paving can contain nested terraces. Highest
            // faces own their footprint before lower faces of the same source.
            SortTopFaces(source.Top);
            source.Support = source.Paint ? null : source.Top;
            MeshCollider collision = source.Renderer.GetComponent<MeshCollider>();
            if (!source.Paint && collision != null && collision.sharedMesh != null && collision.sharedMesh != mesh && collision.sharedMesh.isReadable)
            {
                source.Support = new List<Triangle>(source.Top);
                // Church grass is cut away visually beneath paving; its full
                // collision mesh still supplies the paving's exact substrate.
                Mesh substrate = collision.sharedMesh;
                Vector3[] supportVertices = substrate.vertices;
                int[] supportIndices = substrate.triangles;
                for (int i = 0; i < supportIndices.Length; i += 3)
                {
                    Vector3 a = supportVertices[supportIndices[i]];
                    Vector3 b = supportVertices[supportIndices[i + 1]];
                    Vector3 c = supportVertices[supportIndices[i + 2]];
                    if (!identity)
                    {
                        a = matrix.MultiplyPoint3x4(a); b = matrix.MultiplyPoint3x4(b); c = matrix.MultiplyPoint3x4(c);
                    }
                    Vector3 normal = Vector3.Cross(b - a, c - a).normalized;
                    if (normal.y <= .01f) continue;
                    source.Support.Add(new Triangle(new Vertex(a, normal, Vector2.zero, Vector4.zero, Color.white),
                        new Vertex(b, normal, Vector2.zero, Vector4.zero, Color.white),
                        new Vertex(c, normal, Vector2.zero, Vector4.zero, Color.white), source.Top.Count > 0 ? source.Top[0].Surface : 0));
                }
            }
        }

        private static void SortTopFaces(List<Triangle> top)
        {
            if (top.Count < 2) return;
            float previous = HeightKey(top[0]);
            bool sorted = true;
            for (int i = 1; i < top.Count; i++)
            {
                float current = HeightKey(top[i]);
                if (current.CompareTo(previous) > 0) { sorted = false; break; }
                previous = current;
            }
            if (sorted) return;

            // Move compact indices during sorting, rather than repeatedly
            // copying three complete vertex records for every comparison.
            var heights = new float[top.Count];
            var order = new int[top.Count];
            for (int i = 0; i < top.Count; i++) { heights[i] = HeightKey(top[i]); order[i] = i; }
            Array.Sort(order, (first, last) => heights[last].CompareTo(heights[first]));
            for (int first = 0; first < order.Length; first++)
            {
                if (order[first] == first) continue;
                Triangle saved = top[first];
                int destination = first;
                while (order[destination] != first)
                {
                    int next = order[destination];
                    top[destination] = top[next];
                    order[destination] = destination;
                    destination = next;
                }
                top[destination] = saved;
                order[destination] = destination;
            }

            static float HeightKey(Triangle triangle) => triangle.A.Position.y + triangle.B.Position.y + triangle.C.Position.y;
        }

        private void IndexSupport(Triangle triangle)
        {
            Rect bounds = Bounds(triangle);
            int index = supportFaces.Count;
            supportFaces.Add(triangle); supportBounds.Add(bounds);
            supportPlanes.Add(new SupportPlane(triangle));
            supportContours.Add(null);
            for (int x = Mathf.FloorToInt(bounds.xMin / SupportBucketSize); x <= Mathf.FloorToInt(bounds.xMax / SupportBucketSize); x++)
            for (int z = Mathf.FloorToInt(bounds.yMin / SupportBucketSize); z <= Mathf.FloorToInt(bounds.yMax / SupportBucketSize); z++)
            {
                var key = new Vector2Int(x, z);
                if (!supports.TryGetValue(key, out List<int> bucket)) supports.Add(key, bucket = new List<int>());
                bucket.Add(index);
            }
        }

        private IEnumerator ProjectPaint(Source source, bool incremental)
        {
            var result = new List<Triangle>();
            var candidates = new HashSet<int>();
            var projected = new List<Triangle>();
            int processed = 0, comparisons = 0;
            foreach (Triangle triangle in source.Top)
            {
                if (incremental && ++processed % 64 == 0)
                    yield return new CompositionStep("ground_project_paint", .98f);
                Rect bounds = Bounds(triangle);
                candidates.Clear(); projected.Clear();
                for (int x = Mathf.FloorToInt(bounds.xMin / SupportBucketSize); x <= Mathf.FloorToInt(bounds.xMax / SupportBucketSize); x++)
                for (int z = Mathf.FloorToInt(bounds.yMin / SupportBucketSize); z <= Mathf.FloorToInt(bounds.yMax / SupportBucketSize); z++)
                {
                    if (!supports.TryGetValue(new Vector2Int(x, z), out List<int> bucket)) continue;
                    foreach (int supportIndex in bucket)
                    {
                        if (incremental && ++comparisons % 4096 == 0)
                            yield return new CompositionStep("ground_project_paint", .98f);
                        if (!bounds.Overlaps(supportBounds[supportIndex]) || !candidates.Add(supportIndex)) continue;
                        Triangle support = supportFaces[supportIndex];
                        SupportPlane plane = supportPlanes[supportIndex];
                        GroundSurfacePartitioner.Footprint contour = supportContours[supportIndex];
                        if (contour == null) supportContours[supportIndex] = contour = GroundSurfacePartitioner.Prepare(support);
                        foreach (Triangle part in GroundSurfacePartitioner.Intersect(triangle, contour))
                        {
                            Vector3 centre = (part.A.Position + part.B.Position + part.C.Position) / 3f;
                            float y = plane.Height(centre);
                            if (Mathf.Abs(y - centre.y) > MaximumPaintProjectionDistance) continue;
                            FootstepGroundKind paintKind = styles[part.Surface].Kind;
                            Style substrate = styles[support.Surface];
                            int style = ProjectedStyle(part.Surface, paintKind == FootstepGroundKind.None ? substrate.Kind : paintKind,
                                substrate.Carriageway, substrate.SharedRoute);
                            projected.Add(new Triangle(plane.Project(part.A, source.PaintDepth), plane.Project(part.B, source.PaintDepth),
                                plane.Project(part.C, source.PaintDepth), style));
                        }
                    }
                }
                // Highest support wins over buried ground, even if both had a
                // footprint before partitioning. Stable source ordering breaks ties.
                projected.Sort(CompareHeight);
                result.AddRange(GroundSurfacePartitioner.Partition(projected, SurfaceBucketSize));
            }
            source.Top = result;
        }

        private static int CompareHeight(Triangle a, Triangle b) =>
            (b.A.Position.y + b.B.Position.y + b.C.Position.y).CompareTo(a.A.Position.y + a.B.Position.y + a.C.Position.y);

        // Partitioning is first-owner-wins. A combined source can straddle
        // another source's priority, so ordering renderers alone is insufficient.
        // Bucket only the priorities and permute compact indices in place;
        // equal-priority faces retain source/height ordering.
        private void OrderByPriority(List<Triangle> triangles)
        {
            bool sorted = true;
            for (int i = 1; i < triangles.Count; i++)
                if (styles[triangles[i - 1].Surface].Priority < styles[triangles[i].Surface].Priority)
                { sorted = false; break; }
            if (sorted) return;
            var starts = new Dictionary<int, int>();
            foreach (Triangle triangle in triangles)
            {
                int priority = styles[triangle.Surface].Priority;
                starts.TryGetValue(priority, out int count); starts[priority] = count + 1;
            }
            var priorities = new List<int>(starts.Keys); priorities.Sort((a, b) => b.CompareTo(a));
            int next = 0;
            foreach (int priority in priorities)
            { int count = starts[priority]; starts[priority] = next; next += count; }
            var order = new int[triangles.Count];
            for (int i = 0; i < triangles.Count; i++)
            {
                int priority = styles[triangles[i].Surface].Priority;
                int destination = starts[priority]; order[destination] = i; starts[priority] = destination + 1;
            }
            for (int first = 0; first < order.Length; first++)
            {
                if (order[first] == first) continue;
                Triangle saved = triangles[first];
                int destination = first;
                while (order[destination] != first)
                {
                    int source = order[destination]; triangles[destination] = triangles[source];
                    order[destination] = destination; destination = source;
                }
                triangles[destination] = saved; order[destination] = destination;
            }
        }

        private int ProjectedStyle(int paint, FootstepGroundKind kind, bool carriageway, bool sharedRoute)
        {
            var key = (paint, kind, carriageway, sharedRoute);
            if (!projectedStyles.TryGetValue(key, out int index))
            {
                index = FindStyle(new Style(styles[paint], kind, carriageway, sharedRoute));
                projectedStyles.Add(key, index);
            }
            return index;
        }

        private int FindStyle(Style candidate)
        {
            for (int i = 0; i < styles.Count; i++) if (styles[i].Equivalent(candidate)) return i;
            styles.Add(candidate);
            return styles.Count - 1;
        }

        private readonly struct SupportPlane
        {
            internal SupportPlane(Triangle triangle)
            { Origin = triangle.A.Position; RawNormal = Vector3.Cross(triangle.B.Position - Origin, triangle.C.Position - Origin); Normal = RawNormal.normalized; }
            private readonly Vector3 Origin, RawNormal, Normal;
            internal float Height(Vector3 position) => Origin.y - (RawNormal.x * (position.x - Origin.x) +
                RawNormal.z * (position.z - Origin.z)) / RawNormal.y;
            internal Vertex Project(Vertex vertex, Func<Vector2, float> depthAtUv)
            {
                Vector3 position = vertex.Position; position.y = Height(position) - (depthAtUv?.Invoke(vertex.Uv0) ?? 0f);
                return new Vertex(position, Normal, vertex.Uv0, vertex.RoadCoordinates, vertex.Color);
            }
        }

        private IEnumerator BuildSectorSteps(Transform parent, IReadOnlyList<Triangle> triangles, bool collision,
            bool incremental, CityBankStreaming banks)
        {
            // An overlap identifies a collider, not the triangle it touched. Keep
            // road tops, their seams and their paint apart from neighbouring solids.
            var groups = new Dictionary<(Vector2Int sector, bool road, bool sharedRoute), List<Triangle>>();
            int grouped = 0;
            foreach (Triangle triangle in triangles)
            {
                Vector3 centre = (triangle.A.Position + triangle.B.Position + triangle.C.Position) / 3f;
                var sector = new Vector2Int(Mathf.FloorToInt(centre.x / SectorSize), Mathf.FloorToInt(centre.z / SectorSize));
                Style style = styles[triangle.Surface];
                var key = (sector, collision && style.Carriageway, banks != null && style.SharedRoute);
                if (!groups.TryGetValue(key, out List<Triangle> group)) groups.Add(key, group = new List<Triangle>());
                group.Add(triangle);
                if (incremental && ++grouped % 8192 == 0)
                    yield return new CompositionStep("ground_group_sectors", .99f);
            }
            SectorCount = groups.Count;
            foreach (var entry in groups)
            {
                string name = "Ground sector " + entry.Key.sector +
                    (entry.Key.road ? " roadway" : entry.Key.sharedRoute ? " footway" : "");
                var faces = entry.Value;
#if UNITY_EDITOR
                if (bakingGround != null)
                {
                    var key = entry.Key;
                    var baked = BuildMesh(name, parent, faces, collision, staticJointField, (mesh, slots) =>
                        WriteSector(key.sector, key.road, key.sharedRoute, mesh, slots));
                    if (!key.road && !key.sharedRoute)
                        banks.OwnTerrain(transform, baked, baked.GetComponent<MeshFilter>().sharedMesh.bounds);
                    yield return new CompositionStep("bake_ground_sector", .99f);
                    continue;
                }
#endif
                if (banks != null && !entry.Key.sharedRoute && !entry.Key.road)
                {
                    Bounds extent = new Bounds(faces[0].A.Position, Vector3.zero);
                    foreach (Triangle face in faces)
                    {
                        extent.Encapsulate(face.A.Position);
                        extent.Encapsulate(face.B.Position);
                        extent.Encapsulate(face.C.Position);
                    }
                    Rect bounds = Rect.MinMaxRect(extent.min.x, extent.min.z, extent.max.x, extent.max.z);
                    if (banks.QueueTerrain(transform, bounds, owner => BuildMesh(name, owner, faces, collision, staticJointField)))
                        continue;
                }
                var sector = BuildMesh(name, parent, faces, collision, staticJointField);
                if (entry.Key.road) sector.AddComponent<CityTrafficRoadSurface>();
                if (incremental) yield return new CompositionStep("ground_sector", .99f);
            }
        }

        private GameObject BuildMesh(string name, Transform parent, IReadOnlyList<Triangle> triangles, bool collision,
            CityGroundJointField jointField, Action<Mesh, List<int>> record = null)
        {
            int vertexCount = triangles.Count * 3;
            var positions = new List<Vector3>(vertexCount);
            var normals = new List<Vector3>(vertexCount);
            var uv = new List<Vector2>(vertexCount);
            var road = new List<Vector4>(vertexCount);
            var colors = new List<Color>(vertexCount);
            var slots = new List<int>(); var indices = new List<List<int>>();
            var styleSlots = new Dictionary<int, int>();
            foreach (Triangle triangle in triangles)
            {
                if (!styleSlots.TryGetValue(triangle.Surface, out int slot))
                {
                    slot = -1;
                    for (int i = 0; i < slots.Count; i++)
                        if (styles[slots[i]].Equivalent(styles[triangle.Surface], includePriority: false)) { slot = i; break; }
                    if (slot < 0) { slot = slots.Count; slots.Add(triangle.Surface); indices.Add(new List<int>()); }
                    styleSlots.Add(triangle.Surface, slot);
                }
                int first = positions.Count;
                Append(triangle.A); Append(triangle.B); Append(triangle.C);
                indices[slot].Add(first); indices[slot].Add(first + 1); indices[slot].Add(first + 2);
            }
            var mesh = new Mesh { name = name, indexFormat = positions.Count > ushort.MaxValue ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.SetVertices(positions); mesh.SetNormals(normals); mesh.SetUVs(0, uv);
            mesh.SetUVs(GroundSurfaceCoordinates.Channel, road); mesh.SetColors(colors);
            mesh.subMeshCount = slots.Count;
            var materials = new Material[slots.Count];
            for (int i = 0; i < slots.Count; i++)
            {
                mesh.SetTriangles(indices[i], i, false);
                Material original = styles[slots[i]].Material;
                materials[i] = jointField != null && original == GroundSurfaceAppearance.SharedMaterial
                    ? JointMaterial : original;

            }
            if (Array.Exists(materials, material => material.IsKeywordEnabled("_NORMALMAP")))
                mesh.RecalculateTangents();
            // Partitioning carries the ordinary road/verge channels. Rebuild the
            // local talus mask from final positions only for sectors receiving it.
            if (talusLayout != null)
                for (int slot = 0; slot < slots.Count; slot++)
                    if (styles[slots[slot]].Properties.GetFloat(Shader.PropertyToID("_GroundMountainTalus")) > .5f)
                    {
                        CityMountainTalusAppearance.BakeGround(mesh, talusLayout);
                        break;
                    }
            mesh.RecalculateBounds();
            record?.Invoke(mesh, slots);
            return AttachGroundMesh(mesh, parent, slots, materials, collision, jointField);

            void Append(Vertex vertex)
            { positions.Add(vertex.Position); normals.Add(vertex.Normal); uv.Add(vertex.Uv0); road.Add(vertex.RoadCoordinates); colors.Add(vertex.Color); }
        }

        private GameObject AttachGroundMesh(Mesh mesh, Transform parent, IReadOnlyList<int> slots, Material[] materials,
            bool collision, CityGroundJointField jointField)
        {
            var host = new GameObject(mesh.name); host.transform.SetParent(parent, false);
            // Source coordinates are local to this system, not to a dynamic parent.
            host.transform.SetPositionAndRotation(transform.position, transform.rotation);
            host.transform.localScale = Vector3.one;
            host.AddComponent<MeshFilter>().sharedMesh = mesh;
            host.AddComponent<RuntimeGeneratedMeshOwner>().Initialize(mesh);
            MeshRenderer renderer = host.AddComponent<MeshRenderer>(); renderer.sharedMaterials = materials;
            for (int i = 0; i < slots.Count; i++)
            {
                Style style = styles[slots[i]];
                renderer.SetPropertyBlock(style.Properties, i);
                if (style.HasWeather) CityWetSurfaceRegistry.Register(renderer, style.WetKind, style.DryTint, i);
            }
            // Dynamic cemetery sectors reuse style snapshots after a dig. Bind their indexed maps here too,
            // so rebuilding a local cut cannot revert to donor pigment or the old ground response.
            CitySurfaceLibrary.ApplyRenderer(renderer);
            if (jointField != null)
            {
                var block = new MaterialPropertyBlock();
                for (int i = 0; i < slots.Count; i++)
                    if (materials[i] == jointMaterial) BindJointSlot(renderer, i, jointField, block);
            }
            if (collision)
            {
                host.AddComponent<MeshCollider>().sharedMesh = mesh;
                var kinds = new List<FootstepGroundKind>();
                for (int slot = 0; slot < slots.Count; slot++)
                {
                    var kind = styles[slots[slot]].Kind;
                    int count = (int)mesh.GetIndexCount(slot) / 3;
                    for (int j = 0; j < count; j++) kinds.Add(kind);
                }
                FootstepGround.Stamp(host, FootstepGroundKind.Soil, kinds);
            }
            return host;
        }

        private List<Triangle> ComposeDynamic(DynamicRegion region)
        {
            List<Triangle> surface = null;
            RuntimeComposition.RunSynchronously(ComposeDynamicSteps(region, false, value => surface = value));
            return surface;
        }

        private IEnumerator ComposeDynamicSteps(DynamicRegion region, bool background, Action<List<Triangle>> completed)
        {
            var input = new List<Triangle>(region.Coatings);
            // A grave cuts through every coating, including a path that happens
            // to cross its mouth. Only this sector is rebuilt after a dig.
            CityCemeteryGroundExcavation excavation = region.Source.Renderer.GetComponentInParent<CityCemeteryGroundExcavation>(true);
            if (excavation != null)
                foreach (Rect cut in excavation.Cuts)
                {
                    var remaining = new List<Triangle>();
                    foreach (Triangle triangle in input) remaining.AddRange(GroundSurfacePartitioner.SubtractRect(triangle, cut));
                    input = remaining;
                }
            input.AddRange(region.Source.Top);
            OrderByPriority(input);
            List<Triangle> surface;
            if (background)
            {
                var preparedInput = input;
                var partition = Task.Run(() => GroundSurfacePartitioner.Partition(preparedInput, SurfaceBucketSize));
                yield return partition;
                surface = ApplyBuildingPerimeters(partition.GetAwaiter().GetResult());
                var preparedSurface = surface;
                var conform = Task.Run(() => GroundSurfacePartitioner.Conform(preparedSurface, bucketSize: EdgeBucketSize));
                yield return conform;
                surface = conform.GetAwaiter().GetResult();
            }
            else
            {
                surface = GroundSurfacePartitioner.Partition(input, SurfaceBucketSize);
                surface = ApplyBuildingPerimeters(surface);
                surface = GroundSurfacePartitioner.Conform(surface, bucketSize: EdgeBucketSize);
            }
            if(recordingGrass)
            {
                if(excavation!=null)grassSupport.SetExcavation(excavation,region.Bounds);
                foreach(Triangle triangle in surface)AddGrassFace(triangle);
            }
            else if(grassSupport!=null)
                GetComponentInChildren<CityGrassField>(true)?.Invalidate(region.Bounds);
            completed(surface);
        }

        private void PublishDynamic(DynamicRegion region, List<Triangle> surface, CityGroundJointField field)
        {
            surface.AddRange(region.Source.Sides);
            if (region.Built != null) { region.Built.SetActive(false); DestroyGenerated(region.Built); }
            region.Built = BuildMesh("Dynamic ground sector - " + region.Name, region.Source.Renderer.transform,
                surface, buildCollision, field);
            region.Source.Renderer.enabled = false;
            CityWetSurfaceRegistry.Unregister(region.Source.Renderer);
            foreach (Collider collider in region.Source.Renderer.GetComponents<Collider>()) collider.enabled = false;
        }

        private void RebuildDynamic(Source source)
        {
            foreach (DynamicRegion region in dynamicRegions)
                if (region.Name == source.Renderer.name)
                {
                    region.Source = source;
                    List<Triangle> surface = ComposeDynamic(region);
                    CityGroundJointField replacement = null;
                    if (region.JointNeighbours != null && staticJointField != null)
                    {
                        var neighbourhood = new List<Triangle>(region.JointNeighbours);
                        neighbourhood.AddRange(surface);
                        neighbourhood = GroundSurfacePartitioner.Conform(neighbourhood, bucketSize: EdgeBucketSize);
                        replacement = CreateJointField(neighbourhood, false);
                    }
                    PublishDynamic(region, surface, replacement ?? staticJointField);
                    CityRainContactField.InvalidateGeometry(gameObject.scene);
                    region.JointField?.Dispose();
                    region.JointField = replacement;
                    return;
                }
        }

        private static void DestroyGenerated(UnityEngine.Object target)
        { if (Application.isPlaying) Destroy(target); else DestroyImmediate(target); }
        private static Rect Bounds(Triangle triangle) => Rect.MinMaxRect(
            Mathf.Min(triangle.A.Position.x, Mathf.Min(triangle.B.Position.x, triangle.C.Position.x)),
            Mathf.Min(triangle.A.Position.z, Mathf.Min(triangle.B.Position.z, triangle.C.Position.z)),
            Mathf.Max(triangle.A.Position.x, Mathf.Max(triangle.B.Position.x, triangle.C.Position.x)),
            Mathf.Max(triangle.A.Position.z, Mathf.Max(triangle.B.Position.z, triangle.C.Position.z)));

        private sealed class Source
        {
            private static int nextOrder;
            internal Source(Renderer renderer, int priority, bool paint, bool dynamic, IReadOnlyList<CityGroundSurfaceRegion> regions)
            { Renderer = renderer; Priority = priority; Paint = paint; Dynamic = dynamic; Order = nextOrder++; SetRegions(regions); }
            internal readonly Renderer Renderer; internal readonly bool Dynamic; internal readonly int Order;
            internal int Priority; internal bool Paint;
            internal Func<Vector2, float> PaintDepth;
            internal CityGroundSurfaceRegion[] Regions;
            internal List<Triangle> Top, Sides, Support;
            internal void SetRegions(IReadOnlyList<CityGroundSurfaceRegion> regions)
            {
                if (regions == null) { Regions = null; return; }
                Regions = new CityGroundSurfaceRegion[regions.Count];
                for (int i = 0; i < regions.Count; i++) Regions[i] = regions[i];
            }
        }
        private sealed class Style
        {
            private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Shader, PropertyLayout>
                PropertyLayouts = new System.Runtime.CompilerServices.ConditionalWeakTable<Shader, PropertyLayout>();
            private readonly PropertyLayout propertyLayout;
            private readonly PropertyValue[] propertyValues;

            internal Style(Renderer source, int slot, Material material, MaterialPropertyBlock properties,
                FootstepGroundKind kind, int priority, bool carriageway, bool sharedRoute)
            {
                Material = material; Properties = properties; Kind = kind; Priority = priority; Carriageway = carriageway;
                SharedRoute = sharedRoute;
                HasWeather = CityWetSurfaceRegistry.TryReadRegistration(source, slot, out CityWetSurfaceKind wetKind, out Color dryTint) ||
                    CityWetSurfaceRegistry.TryReadRegistration(source, -1, out wetKind, out dryTint);
                WetKind = wetKind; DryTint = dryTint;
                // Wetness is applied again when a finished sector is registered. A changing
                // wet film during construction must not split one authored material into new slots.
                if (HasWeather) CityWetSurfaceRegistry.SetDryProperties(properties, wetKind, dryTint);
                propertyLayout = PropertyLayouts.GetValue(material.shader, ReadPropertyLayout);
                propertyValues = new PropertyValue[propertyLayout.Ids.Length];
                for (int p = 0; p < propertyValues.Length; p++)
                    propertyValues[p] = new PropertyValue(properties, propertyLayout.Ids[p], propertyLayout.Types[p]);
            }
            internal Style(Style source, FootstepGroundKind kind, bool carriageway, bool sharedRoute)
            {
                Material = source.Material; Properties = source.Properties; Kind = kind; Carriageway = carriageway;
                SharedRoute = sharedRoute;
                Priority = source.Priority;
                HasWeather = source.HasWeather; WetKind = source.WetKind; DryTint = source.DryTint;
                propertyLayout = source.propertyLayout; propertyValues = source.propertyValues;
            }
            internal Style(MaterialPropertyBlock asphaltProperties)
                : this(asphaltProperties, FootstepGroundKind.Concrete, CityWetSurfaceKind.Road, Color.white) { }

            internal Style(MaterialPropertyBlock properties, FootstepGroundKind kind,
                CityWetSurfaceKind wetKind, Color dryTint, bool hasWeather = true)
            {
                Material = GroundSurfaceAppearance.SharedMaterial;
                Properties = properties; Kind = kind; Priority = 0;
                HasWeather = hasWeather; WetKind = wetKind; DryTint = dryTint;
                propertyLayout = PropertyLayouts.GetValue(Material.shader, ReadPropertyLayout);
                propertyValues = new PropertyValue[propertyLayout.Ids.Length];
                for (int p = 0; p < propertyValues.Length; p++)
                    propertyValues[p] = new PropertyValue(Properties, propertyLayout.Ids[p], propertyLayout.Types[p]);
            }
            internal readonly Material Material;
            internal readonly MaterialPropertyBlock Properties; internal readonly FootstepGroundKind Kind;
            internal readonly int Priority;
            internal readonly bool Carriageway;
            internal readonly bool SharedRoute;
            internal readonly bool HasWeather; internal readonly CityWetSurfaceKind WetKind; internal readonly Color DryTint;

            internal bool Equivalent(Style other, bool includePriority = true)
            {
                if ((includePriority && Priority != other.Priority) || Carriageway != other.Carriageway ||
                    (includePriority && SharedRoute != other.SharedRoute) ||
                    Material != other.Material || Kind != other.Kind || HasWeather != other.HasWeather ||
                    (HasWeather && (WetKind != other.WetKind || DryTint != other.DryTint))) return false;
                if (!ReferenceEquals(propertyLayout, other.propertyLayout)) return false;
                // Capture native shader/MPB state once. Comparisons happen for
                // every possible style match and must only read these snapshots.
                for (int p = 0; p < propertyValues.Length; p++)
                {
                    PropertyValue value = propertyValues[p], otherValue = other.propertyValues[p];
                    if (value.Present != otherValue.Present) return false;
                    if (!value.Present) continue;
                    switch (propertyLayout.Types[p])
                    {
                        case ShaderPropertyType.Texture:
                            if (value.Texture != otherValue.Texture) return false; break;
                        case ShaderPropertyType.Color:
                        case ShaderPropertyType.Vector:
                            if (value.Vector != otherValue.Vector) return false; break;
                        default:
                            if (value.Scalar != otherValue.Scalar) return false; break;
                    }
                }
                return true;
            }

            private static PropertyLayout ReadPropertyLayout(Shader shader)
            {
                int count = shader.GetPropertyCount();
                var layout = new PropertyLayout(count);
                for (int p = 0; p < count; p++)
                {
                    layout.Ids[p] = shader.GetPropertyNameId(p);
                    layout.Types[p] = shader.GetPropertyType(p);
                }
                return layout;
            }

            private sealed class PropertyLayout
            {
                internal PropertyLayout(int count)
                { Ids = new int[count]; Types = new ShaderPropertyType[count]; }
                internal readonly int[] Ids;
                internal readonly ShaderPropertyType[] Types;
            }

            private readonly struct PropertyValue
            {
                internal PropertyValue(MaterialPropertyBlock properties, int id, ShaderPropertyType type)
                {
                    Present = properties.HasProperty(id);
                    Texture = null; Vector = default; Scalar = 0f;
                    if (!Present) return;
                    switch (type)
                    {
                        case ShaderPropertyType.Texture: Texture = properties.GetTexture(id); break;
                        case ShaderPropertyType.Color:
                        case ShaderPropertyType.Vector: Vector = properties.GetVector(id); break;
                        default: Scalar = properties.GetFloat(id); break;
                    }
                }
                internal readonly bool Present;
                internal readonly Texture Texture;
                internal readonly Vector4 Vector;
                internal readonly float Scalar;
            }
        }
        private sealed class DynamicRegion
        {
            internal DynamicRegion(Source source)
            {
                Source = source; Name = source.Renderer.name;
                Bounds = CityGroundSurfaceSystem.Bounds(source.Top[0]);
                foreach (Triangle triangle in source.Top)
                {
                    Rect bounds = CityGroundSurfaceSystem.Bounds(triangle);
                    Bounds = Rect.MinMaxRect(Mathf.Min(Bounds.xMin, bounds.xMin), Mathf.Min(Bounds.yMin, bounds.yMin),
                        Mathf.Max(Bounds.xMax, bounds.xMax), Mathf.Max(Bounds.yMax, bounds.yMax));
                }
            }
            internal Source Source; internal readonly string Name; internal Rect Bounds;
            internal readonly List<Triangle> Coatings = new List<Triangle>(); internal GameObject Built;
            internal List<Triangle> JointNeighbours;
            internal CityGroundJointField JointField;
        }
    }
}
