using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.IO;
using System.Security.Cryptography;
using UnityEngine;
using UnityEngine.Rendering;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace BarPromenade
{
    /// <summary>
    /// Exact, ordinal source-area selection for a continuous terrain batch.
    /// Keeping the selection as data rather than a caller-supplied predicate
    /// makes complementary include/exclude batches auditable and prevents
    /// culture-sensitive area matching from splitting one authored area.
    /// </summary>
    internal sealed class CityTerrainSurfaceAreaFilter
    {
        private readonly HashSet<string> areaIds;
        private readonly bool includeMatches;

        private CityTerrainSurfaceAreaFilter(
            IEnumerable<string> sourceAreaIds,
            bool includeMatches)
        {
            if (sourceAreaIds == null)
            {
                throw new ArgumentNullException(nameof(sourceAreaIds));
            }

            areaIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (string areaId in sourceAreaIds)
            {
                if (string.IsNullOrWhiteSpace(areaId))
                {
                    throw new ArgumentException(
                        "A terrain area filter requires non-empty area IDs.",
                        nameof(sourceAreaIds));
                }

                areaIds.Add(areaId);
            }

            this.includeMatches = includeMatches;
        }

        internal static CityTerrainSurfaceAreaFilter IncludeOnly(
            IEnumerable<string> areaIds)
        {
            return new CityTerrainSurfaceAreaFilter(areaIds, true);
        }

        internal static CityTerrainSurfaceAreaFilter Excluding(
            IEnumerable<string> areaIds)
        {
            return new CityTerrainSurfaceAreaFilter(areaIds, false);
        }

        internal bool Includes(string areaId)
        {
            bool matches = areaIds.Contains(areaId ?? string.Empty);
            return includeMatches ? matches : !matches;
        }
    }

    /// <summary>
    /// The sampled lists a continuous terrain mesh is set from. A caller
    /// that reshapes the drawn skin afterwards (the loose beach sand)
    /// works on these instead of reading the finished mesh back through
    /// the marshal; the mesh itself is made here so there is one place
    /// that decides its name, flags and index format.
    /// </summary>
    internal readonly struct CityTerrainMeshSource
    {
        internal CityTerrainMeshSource(
            List<Vector3> vertices,
            List<Vector3> normals,
            List<Vector2> uvs,
            List<int> triangles)
        {
            Vertices = vertices;
            Normals = normals;
            Uvs = uvs;
            Triangles = triangles;
        }

        internal List<Vector3> Vertices { get; }
        internal List<Vector3> Normals { get; }
        internal List<Vector2> Uvs { get; }
        internal List<int> Triangles { get; }
        internal bool IsEmpty => Triangles == null || Triangles.Count == 0;

        internal Mesh CreateMesh(string meshName)
        {
            var mesh = new Mesh
            {
                name = meshName,
                hideFlags = HideFlags.HideAndDontSave,
                indexFormat = Vertices.Count > ushort.MaxValue
                    ? IndexFormat.UInt32
                    : IndexFormat.UInt16
            };
            mesh.SetVertices(Vertices);
            mesh.SetNormals(Normals);
            mesh.SetUVs(0, Uvs);
            // SetTriangles already recalculates the bounds.
            mesh.SetTriangles(Triangles, 0, true);
            return mesh;
        }
    }

    /// <summary>
    /// Materializes the continuous city-terrain contract as one static mesh.
    /// The mesh owns only its upward-facing terrain skin: authored retaining
    /// walls and safety rails remain responsible for deliberate exposed drops.
    /// </summary>
    internal static class CityTerrainSurfaceWorldBuilder
    {
        private const float MaximumTriangleSpan = 3f;
        private const float MinimumPatchSize = 0.001f;
        private const float CoordinateTolerance = 0.0001f;
        private const int DiscSegments = 16;
        private const int DiscRings = 4;

        internal static GameObject Build(
            string name,
            Transform parent,
            CityLayout layout,
            CitySurfaceKind kind,
            Color color,
            bool applyGroundAppearance,
            float? worldUvTileSize = null,
            IReadOnlyList<Rect> excavations = null,
            CityTerrainSurfaceAreaFilter areaFilter = null,
            bool seabedOnly = false,
            CityTerrainMeshSource primedVisual = default,
            CityTerrainMeshSource primedCollision = default)
        {
            return BuildWithSource(
                name,
                parent,
                layout,
                kind,
                color,
                applyGroundAppearance,
                worldUvTileSize,
                excavations,
                areaFilter,
                seabedOnly,
                out _,
                primedVisual,
                primedCollision);
        }

        /// <summary>
        /// <see cref="Build"/>, also handing back the sampled lists the
        /// drawn mesh was set from, for a caller that reshapes that skin.
        /// The beach collides on a coarser second mesh of the same plan
        /// (see <see cref="CityBeachSandPlan.CollisionPitch"/>); every
        /// other kind collides on what it draws. A caller holding lists
        /// already sampled for exactly these inputs - the beach and seabed
        /// sources a City-interior start primes on a pool thread through
        /// <see cref="CityLayoutCache"/> - passes them as
        /// <paramref name="primedVisual"/> / <paramref name="primedCollision"/>
        /// and only the mesh and its cook stay on this thread.
        /// </summary>
        internal static IEnumerator BuildTerrainSteps(string name, Transform parent, CityLayout layout,
            CitySurfaceKind kind, Color color, bool applyGroundAppearance, float? worldUvTileSize,
            IReadOnlyList<Rect> excavations, CityTerrainSurfaceAreaFilter areaFilter, bool background,
            Action<GameObject> built)
        {
            CityTerrainMeshSource source = default;
            if (background)
            {
                var sample = Task.Run(() => SampleDistrictSource(layout, kind, worldUvTileSize,
                    excavations, areaFilter, false, CityBeachSandPlan.MeshPitch));
                yield return sample;
                source = sample.GetAwaiter().GetResult();
                if (source.IsEmpty)
                {
                    built(null);
                    yield break;
                }
            }

            built(BuildWithSource(name, parent, layout, kind, color, applyGroundAppearance, worldUvTileSize,
                excavations, areaFilter, false, out _, source));
        }

        internal static GameObject BuildWithSource(
            string name,
            Transform parent,
            CityLayout layout,
            CitySurfaceKind kind,
            Color color,
            bool applyGroundAppearance,
            float? worldUvTileSize,
            IReadOnlyList<Rect> excavations,
            CityTerrainSurfaceAreaFilter areaFilter,
            bool seabedOnly,
            out CityTerrainMeshSource visualSource,
            CityTerrainMeshSource primedVisual = default,
            CityTerrainMeshSource primedCollision = default)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                throw new ArgumentException(
                    "A terrain surface name is required.",
                    nameof(name));
            }

            if (parent == null)
            {
                throw new ArgumentNullException(nameof(parent));
            }

            Stopwatch meshTimer = Stopwatch.StartNew();
            bool primed = !primedVisual.IsEmpty;
            visualSource = primed
                ? primedVisual
                : CreateMeshSource(
                    layout,
                    kind,
                    worldUvTileSize,
                    excavations,
                    areaFilter,
                    seabedOnly,
                    CityBeachSandPlan.MeshPitch);
            double sampleMs = meshTimer.Elapsed.TotalMilliseconds;
            if (visualSource.IsEmpty)
            {
                return null;
            }

            Mesh mesh = visualSource.CreateMesh(ContinuousMeshName(name));
            var result = new GameObject(name);
            result.transform.SetParent(parent, false);
            MeshFilter filter = result.AddComponent<MeshFilter>();
            filter.sharedMesh = mesh;
            MeshRenderer renderer = result.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = RuntimePrimitiveFactory.DefaultMaterial;
            RuntimePrimitiveFactory.SetColor(renderer, color);
            if (applyGroundAppearance)
            {
                CityExteriorAppearance.ApplyGroundSurface(renderer);
            }

            meshTimer.Stop();
            double colliderMs = 0d;
            double cookMs = 0d;
            int colliderVertices = 0;
            Mesh collisionMesh = null;
            if (!seabedOnly)
            {
                Stopwatch colliderTimer = Stopwatch.StartNew();
                if (kind == CitySurfaceKind.Beach)
                {
                    string collisionName = ContinuousMeshName($"{name} Collision");
                    if (!primedCollision.IsEmpty)
                    {
                        primed = true;
                        collisionMesh = primedCollision.CreateMesh(collisionName);
                    }
                    else
                    {
                        collisionMesh = CreateMesh(
                            $"{name} Collision",
                            layout,
                            kind,
                            worldUvTileSize,
                            excavations,
                            areaFilter,
                            false,
                            CityBeachSandPlan.CollisionPitch);
                    }
                }

                // The cook is the sharedMesh assignment; the row tells it
                // apart from the collision skin's own sampling.
                Stopwatch cookTimer = Stopwatch.StartNew();
                MeshCollider terrainCollider =
                    result.AddComponent<MeshCollider>();
                terrainCollider.sharedMesh =
                    collisionMesh != null ? collisionMesh : mesh;
                cookMs = cookTimer.Elapsed.TotalMilliseconds;
                colliderTimer.Stop();
                colliderMs = colliderTimer.Elapsed.TotalMilliseconds;
                colliderVertices = terrainCollider.sharedMesh.vertexCount;
            }

            ReportTerrainMesh(
                result.name,
                mesh,
                meshTimer.Elapsed.TotalMilliseconds,
                sampleMs,
                colliderMs,
                cookMs,
                colliderVertices,
                primed);
            result.AddComponent<RuntimeGeneratedMeshOwner>()
                .Initialize(mesh);
            if (collisionMesh != null)
            {
                // Never drawn, so it is not sent to the GPU.
                result.AddComponent<RuntimeGeneratedMeshOwner>()
                    .Initialize(collisionMesh);
            }

            mesh.UploadMeshData(false);
            return result;
        }

        /// <summary>
        /// Re-skins a terrain surface built earlier with a different
        /// set of excavations cut out of it. The renderer, its
        /// property block and the place in the hierarchy all survive:
        /// only the mesh under the filter and the collider is
        /// replaced, and the one it replaces dies with it.
        ///
        /// This is what digging a grave does to the ground. The hole
        /// is a rectangle missing from the skin, not a decal laid over
        /// it.
        /// </summary>
        internal static bool TryRebuild(
            GameObject target,
            CityLayout layout,
            CitySurfaceKind kind,
            float? worldUvTileSize,
            IReadOnlyList<Rect> excavations)
        {
            if (target == null)
            {
                throw new ArgumentNullException(nameof(target));
            }

            MeshFilter filter = target.GetComponent<MeshFilter>();
            if (filter == null)
            {
                return false;
            }

            Mesh mesh = CreateMesh(
                target.name,
                layout,
                kind,
                worldUvTileSize,
                excavations,
                null);
            if (mesh == null)
            {
                return false;
            }

            Mesh previous = filter.sharedMesh;
            filter.sharedMesh = mesh;
            MeshCollider collider = target.GetComponent<MeshCollider>();
            if (collider != null)
            {
                collider.sharedMesh = mesh;
            }

            var owner =
                target.GetComponent<RuntimeGeneratedMeshOwner>();
            if (owner == null)
            {
                owner =
                    target.AddComponent<RuntimeGeneratedMeshOwner>();
            }

            owner.Initialize(mesh);
            mesh.UploadMeshData(false);
            if (previous != null)
            {
                if (Application.isPlaying)
                {
                    UnityEngine.Object.Destroy(previous);
                }
                else
                {
                    UnityEngine.Object.DestroyImmediate(previous);
                }
            }

            return true;
        }

        /// <summary>
        /// The upward-facing skin of one surface kind, with the
        /// authored stair and river cuts and any runtime excavations
        /// subtracted. Null when the kind covers no ground at all.
        /// </summary>
        internal static Mesh CreateMesh(
            string name,
            CityLayout layout,
            CitySurfaceKind kind,
            float? worldUvTileSize,
            IReadOnlyList<Rect> excavations,
            CityTerrainSurfaceAreaFilter areaFilter,
            bool seabedOnly = false,
            float beachPitch = CityBeachSandPlan.MeshPitch)
        {
            CityTerrainMeshSource source = CreateMeshSource(
                layout,
                kind,
                worldUvTileSize,
                excavations,
                areaFilter,
                seabedOnly,
                beachPitch);
            return source.IsEmpty
                ? null
                : source.CreateMesh(ContinuousMeshName(name));
        }

        private static string ContinuousMeshName(string name)
        {
            return $"{name} Continuous Terrain Mesh";
        }

        /// <summary>
        /// The lists <see cref="CreateMesh"/> sets its mesh from.
        /// <paramref name="beachPitch"/> is the sand's vertex pitch: the
        /// drawn skin passes <see cref="CityBeachSandPlan.MeshPitch"/>;
        /// the sand's collider passes its coarser pitch and keeps the
        /// drawn pitch only inside the port's graded box, whose earthwork
        /// blend a coarse chord would miss (see
        /// <see cref="CityBeachSandPlan.CollisionPitch"/>).
        /// </summary>
        internal static CityTerrainMeshSource SampleDistrictSource(CityLayout layout, CitySurfaceKind kind,
            float? tile, IReadOnlyList<Rect> cuts, CityTerrainSurfaceAreaFilter filter, bool seabed, float pitch)
        {
            bool baked = CitySectorArchive.CanRead(layout);
#if UNITY_EDITOR
            bool exporting = CitySectorArchive.OutputDirectory != null && layout.UsesBakedSectors;
#else
            const bool exporting = false;
#endif
            if (!baked && !exporting) return CreateMeshSource(layout, kind, tile, cuts, filter, seabed, pitch);

            using var query = new MemoryStream();
            using var key = new BinaryWriter(query);
            key.Write((int)kind); key.Write(tile ?? -1f); key.Write(seabed); key.Write(pitch);
            foreach (var area in layout.Surfaces) key.Write(filter?.Includes(area.AreaId) ?? true);
            if (cuts != null) foreach (Rect cut in cuts) { key.Write(cut.x); key.Write(cut.y); key.Write(cut.width); key.Write(cut.height); }
            using var digest = SHA256.Create();
            string file = "source-" + BitConverter.ToString(digest.ComputeHash(query.ToArray())).Replace("-", "") + ".bin";
            if (baked && File.Exists(Path.Combine(CitySectorArchive.DirectoryPath, file)))
            {
                using var r = CitySectorArchive.Open(file);
                return new CityTerrainMeshSource(new List<Vector3>(r.ReadArray<Vector3>()), new List<Vector3>(r.ReadArray<Vector3>()),
                    new List<Vector2>(r.ReadArray<Vector2>()), new List<int>(r.ReadArray<int>()));
            }
            var source = CreateMeshSource(layout, kind, tile, cuts, filter, seabed, pitch);
#if UNITY_EDITOR
            if (exporting && !source.IsEmpty)
            {
                using var output = File.Create(Path.Combine(CitySectorArchive.OutputDirectory, file));
                CitySectorArchive.WriteRecord(output, w => {
                    w.WriteArray(source.Vertices.ToArray()); w.WriteArray(source.Normals.ToArray());
                    w.WriteArray(source.Uvs.ToArray()); w.WriteArray(source.Triangles.ToArray());
                });
            }
#endif
            return source;
        }

        internal static CityTerrainMeshSource CreateMeshSource(
            CityLayout layout,
            CitySurfaceKind kind,
            float? worldUvTileSize,
            IReadOnlyList<Rect> excavations,
            CityTerrainSurfaceAreaFilter areaFilter,
            bool seabedOnly,
            float beachPitch,
            Rect? worldBounds = null)
        {
            if (layout == null)
            {
                throw new ArgumentNullException(nameof(layout));
            }

            if (seabedOnly && kind != CitySurfaceKind.Beach)
            {
                throw new ArgumentException("Only the beach continues into the sea.", nameof(kind));
            }

            if (beachPitch <= 0f || float.IsNaN(beachPitch) || float.IsInfinity(beachPitch))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(beachPitch),
                    "A beach vertex pitch must be finite and positive.");
            }

            float tileSize = ResolveTileSize(worldUvTileSize);
            CityPortPlan port = seabedOnly ? CitySeacoastPlanner.CreatePortPlan(layout) : null;
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();
            var pieces = new List<Rect>();
            for (int surfaceIndex = 0;
                 surfaceIndex < layout.Surfaces.Count;
                 surfaceIndex++)
            {
                CitySurfaceDescriptor surface =
                    layout.Surfaces[surfaceIndex];
                if (surface.Kind != kind ||
                    !CityTerrainSurfacePlan.UsesContinuousTop(surface) ||
                    (seabedOnly && surface.Feature != CityAreaFeatureKind.NorthWaterfront) ||
                    (areaFilter != null &&
                     !areaFilter.Includes(surface.AreaId)) ||
                    (worldBounds.HasValue && !surface.WorldBounds.Overlaps(worldBounds.Value)))
                {
                    continue;
                }

                if (!seabedOnly && layout.RoadGeometry.HasReplannedGround(surface.Cell))
                {
                    AppendCurvedCellGround(layout, surface, excavations, tileSize,
                        vertices, normals, uvs, triangles, worldBounds);
                    continue;
                }

                List<Rect> patches = CreateSurfacePatches(
                    layout,
                    surface,
                    excavations);
                // The cell corners and the port plan are the surface's, not
                // the vertex's; the seabed extension samples through the
                // same context instead of resolving it fifteen times a vertex.
                CityTerrainSurfacePlan.SurfaceContext context =
                    CityTerrainSurfacePlan.ResolveSurfaceContext(
                        layout,
                        surface);
                // Both beach skins use the same subdivision inside the steep
                // port grade. The seabed retains its own shore sampling.
                Rect? gradedCore = !seabedOnly &&
                                   surface.Kind == CitySurfaceKind.Beach &&
                                   context.Access != null
                    ? context.Access.GradedBounds
                    : (Rect?)null;
                for (int patchIndex = 0;
                     patchIndex < patches.Count;
                     patchIndex++)
                {
                    Rect patch = patches[patchIndex];
                    if (seabedOnly)
                    {
                        // Extend only the north-facing sand edge. The
                        // existing terrain cuts keep the river mouth open.
                        if (Mathf.Abs(patch.yMax - surface.WorldBounds.yMax) > 0.001f)
                            continue;
                        patch = Rect.MinMaxRect(patch.xMin, patch.yMax,
                            patch.xMax, port != null && patch.xMin < port.SeaBounds.xMax && patch.xMax > port.SeaBounds.xMin
                                ? port.SeaBounds.yMax : patch.yMax + CitySeacoastSeaLayout.SeabedReach);
                    }

                    if (worldBounds.HasValue)
                    {
                        Rect clip = worldBounds.Value;
                        patch = Rect.MinMaxRect(Mathf.Max(patch.xMin, clip.xMin), Mathf.Max(patch.yMin, clip.yMin),
                            Mathf.Min(patch.xMax, clip.xMax), Mathf.Min(patch.yMax, clip.yMax));
                        if (patch.width <= MinimumPatchSize || patch.height <= MinimumPatchSize) continue;
                    }
                    if (!seabedOnly && surface.Kind == CitySurfaceKind.Beach &&
                        context.StreetBoundary != null && context.StreetBoundary.HasBoundaries)
                    {
                        // The sharper transition to the coastal sidewalk is built at
                        // the same pitch on both skins, including intersection ends.
                        float lip = surface.WorldBounds.yMin + layout.RoadWidth * .5f +
                            CityStreetSurfacePlanner.PublicSidewalkWidth - CityStreetSurfacePlanner.SidewalkWidth +
                            CityTerrainStreetBoundaryPlan.BlendDistance;
                        float fineEnd = Mathf.Min(patch.yMax, lip);
                        if (fineEnd - patch.yMin > MinimumPatchSize)
                        {
                            Rect nearStreet = Rect.MinMaxRect(patch.xMin, patch.yMin, patch.xMax, fineEnd);
                            AppendPatch(layout, surface, in context, nearStreet, tileSize,
                                vertices, normals, uvs, triangles, CityBeachSandPlan.MeshPitch);
                            if (patch.yMax - fineEnd <= MinimumPatchSize) continue;
                            patch.yMin = fineEnd;
                        }
                    }
                    if (!gradedCore.HasValue)
                    {
                        AppendPatch(
                            layout,
                            surface,
                            in context,
                            patch,
                            tileSize,
                            vertices,
                            normals,
                            uvs,
                            triangles,
                            beachPitch,
                            seabedOnly, port);
                        continue;
                    }

                    // Share the fine grid inside the graded box. Outside it,
                    // the collision skin can sample the gentler grade more sparsely.
                    Rect core = gradedCore.Value;
                    pieces.Clear();
                    SubtractRectangle(patch, core, pieces);
                    for (int pieceIndex = 0;
                         pieceIndex < pieces.Count;
                         pieceIndex++)
                    {
                        AppendPatch(
                            layout,
                            surface,
                            in context,
                            pieces[pieceIndex],
                            tileSize,
                            vertices,
                            normals,
                            uvs,
                            triangles,
                            beachPitch);
                    }

                    pieces.Clear();
                    AddRectIfPositive(
                        pieces,
                        Mathf.Max(patch.xMin, core.xMin),
                        Mathf.Max(patch.yMin, core.yMin),
                        Mathf.Min(patch.xMax, core.xMax),
                        Mathf.Min(patch.yMax, core.yMax));
                    for (int pieceIndex = 0;
                         pieceIndex < pieces.Count;
                         pieceIndex++)
                    {
                        AppendPatch(
                            layout,
                            surface,
                            in context,
                            pieces[pieceIndex],
                            tileSize,
                            vertices,
                            normals,
                            uvs,
                            triangles,
                            CityBeachSandPlan.MeshPitch);
                    }
                }
            }

            if (kind == CitySurfaceKind.Beach && !seabedOnly && beachPitch != CityBeachSandPlan.MeshPitch)
                CompactCollisionVertices(vertices, normals, uvs, triangles);

            return new CityTerrainMeshSource(
                vertices,
                normals,
                uvs,
                triangles);
        }

        private static void CompactCollisionVertices(List<Vector3> vertices, List<Vector3> normals,
            List<Vector2> uvs, List<int> triangles)
        {
            var used = new bool[vertices.Count];
            foreach (int index in triangles) used[index] = true;

            var compactIndices = new int[vertices.Count];
            var compactVertices = new Dictionary<Vector3, int>();
            int kept = 0;
            for (int index = 0; index < vertices.Count; index++)
            {
                if (!used[index]) continue;
                Vector3 point = vertices[index];
                if (!compactVertices.TryGetValue(point, out int destination))
                {
                    destination = kept++;
                    compactVertices.Add(point, destination);
                    vertices[destination] = point;
                    normals[destination] = normals[index];
                    uvs[destination] = uvs[index];
                }
                compactIndices[index] = destination;
            }

            for (int index = 0; index < triangles.Count; index++)
                triangles[index] = compactIndices[triangles[index]];
            vertices.RemoveRange(kept, vertices.Count - kept);
            normals.RemoveRange(kept, normals.Count - kept);
            uvs.RemoveRange(kept, uvs.Count - kept);
        }

        /// <summary>
        /// The metre pitch this terrain mesh bakes into its UVs. Most
        /// surfaces share the city ground sheet's pitch; a surface with
        /// its own packaged sheet - the park lawn, its plazas - passes
        /// the pitch that sheet was measured at.
        /// </summary>
        private static float ResolveTileSize(float? worldUvTileSize)
        {
            if (!worldUvTileSize.HasValue)
            {
                return CityExteriorAppearance.GroundTextureTileSize;
            }

            float tileSize = worldUvTileSize.Value;
            if (tileSize <= 0f ||
                float.IsNaN(tileSize) ||
                float.IsInfinity(tileSize))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(worldUvTileSize),
                    "A terrain UV tile size must be finite and positive.");
            }

            return tileSize;
        }

        internal static List<Rect> CreateSurfacePatches(
            CityLayout layout,
            CitySurfaceDescriptor surface,
            IReadOnlyList<Rect> excavations = null)
        {
            if (layout == null)
            {
                throw new ArgumentNullException(nameof(layout));
            }

            var patches = new List<Rect> { surface.WorldBounds };
            foreach (Rect cut in CityTerraceDistrictPlan.ForLayout(layout).GroundCuts)
                SubtractFromPatches(patches, cut, surface.WorldBounds);
            foreach (var stair in CityServiceStairPlan.Lowland(layout))
                if (stair.Bounds.Overlaps(surface.WorldBounds))
                    foreach (Rect cut in stair.WalkableBounds) SubtractFromPatches(patches, cut, surface.WorldBounds);
            foreach (Rect cut in CityBuildingEntrancePlan.CachedWorkFloorCuts(layout, surface))
                SubtractFromPatches(patches, cut, surface.WorldBounds);
            // Runtime holes come out first. A dug grave is a rectangle
            // missing from the skin exactly like an authored stair cut,
            // and it has to survive everything the authored cuts do to
            // the patch list afterwards.
            if (excavations != null)
            {
                for (int index = 0; index < excavations.Count; index++)
                {
                    SubtractFromPatches(
                        patches,
                        excavations[index],
                        surface.WorldBounds);
                }
            }

            for (int stairIndex = 0;
                 stairIndex < layout.ElevationPlan.SignatureStairs.Count;
                 stairIndex++)
            {
                CityElevationStairPlacement placement =
                    CityElevationStairPlacementPlanner.Create(
                        layout,
                        layout.ElevationPlan.SignatureStairs[stairIndex]);
                SubtractFromPatches(
                    patches,
                    placement.GroundCutFootprint,
                    surface.WorldBounds);
            }

            if (surface.Kind == CitySurfaceKind.RiverWater ||
                !layout.River.IsEnabled)
            {
                return patches;
            }

            for (int segmentIndex = 0;
                 segmentIndex < layout.River.Segments.Count;
                 segmentIndex++)
            {
                SubtractFromPatches(
                    patches,
                    layout.River.Segments[segmentIndex].WaterBounds,
                    surface.WorldBounds);
            }

            return patches;
        }

        internal static GameObject BuildConformingDisc(
            string name,
            Transform parent,
            CityLayout layout,
            Vector3 center,
            float radius,
            float topOffset,
            float thickness,
            Color color,
            float? worldUvTileSize = null)
        {
            if (parent == null)
            {
                throw new ArgumentNullException(nameof(parent));
            }

            if (layout == null)
            {
                throw new ArgumentNullException(nameof(layout));
            }

            if (radius <= 0f || thickness <= topOffset)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(radius),
                    "A conforming disc requires positive radius and a " +
                    "thickness deeper than its top offset.");
            }

            Stopwatch meshTimer = Stopwatch.StartNew();
            int surfaceVertexCount = 1 + DiscSegments * DiscRings;
            var vertices = new List<Vector3>(
                surfaceVertexCount * 2 + DiscSegments * 2);
            var normals = new List<Vector3>(vertices.Capacity);
            var uvs = new List<Vector2>(vertices.Capacity);
            var triangles = new List<int>(DiscSegments * DiscRings * 12);
            float tilesPerMeter = 1f / ResolveTileSize(worldUvTileSize);

            AppendDiscSurfaceVertices(
                layout,
                center,
                radius,
                topOffset,
                false,
                tilesPerMeter,
                vertices,
                normals,
                uvs);
            AppendDiscSurfaceVertices(
                layout,
                center,
                radius,
                topOffset - thickness,
                true,
                tilesPerMeter,
                vertices,
                normals,
                uvs);
            AppendDiscSurfaceTriangles(0, false, triangles);
            AppendDiscSurfaceTriangles(
                surfaceVertexCount,
                true,
                triangles);
            AppendDiscSides(
                layout,
                center,
                radius,
                topOffset,
                thickness,
                tilesPerMeter,
                vertices,
                normals,
                uvs,
                triangles);

            var mesh = new Mesh
            {
                name = $"{name} Conforming Mesh",
                hideFlags = HideFlags.HideAndDontSave,
                indexFormat = vertices.Count > ushort.MaxValue
                    ? IndexFormat.UInt32
                    : IndexFormat.UInt16
            };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0, true);
            mesh.RecalculateBounds();

            var result = new GameObject(name);
            result.transform.SetParent(parent, false);
            MeshFilter filter = result.AddComponent<MeshFilter>();
            filter.sharedMesh = mesh;
            MeshRenderer renderer = result.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = RuntimePrimitiveFactory.DefaultMaterial;
            RuntimePrimitiveFactory.SetColor(renderer, color);
            meshTimer.Stop();
            Stopwatch colliderTimer = Stopwatch.StartNew();
            MeshCollider collider = result.AddComponent<MeshCollider>();
            collider.sharedMesh = mesh;
            colliderTimer.Stop();
            ReportTerrainMesh(
                result.name,
                mesh,
                meshTimer.Elapsed.TotalMilliseconds,
                meshTimer.Elapsed.TotalMilliseconds,
                colliderTimer.Elapsed.TotalMilliseconds,
                colliderTimer.Elapsed.TotalMilliseconds,
                mesh.vertexCount,
                false);
            result.AddComponent<RuntimeGeneratedMeshOwner>()
                .Initialize(mesh);
            mesh.UploadMeshData(false);
            return result;
        }

        private static void ReportTerrainMesh(
            string name,
            Mesh mesh,
            double meshMs,
            double sampleMs,
            double colliderMs,
            double cookMs,
            int colliderVertices,
            bool primed)
        {
            GameLog.Debug(
                "city",
                "terrain_mesh",
                GameLog.Field("name", name),
                GameLog.Field("vertices", mesh.vertexCount),
                GameLog.Field("indices", (long)mesh.GetIndexCount(0)),
                GameLog.Field("mesh_ms", meshMs),
                GameLog.Field("sample_ms", sampleMs),
                GameLog.Field("collider_ms", colliderMs),
                GameLog.Field("cook_ms", cookMs),
                GameLog.Field("collider_vertices", colliderVertices),
                GameLog.Field("primed", primed));
        }

        private static void AppendDiscSurfaceVertices(
            CityLayout layout,
            Vector3 center,
            float radius,
            float offset,
            bool underside,
            float tilesPerMeter,
            ICollection<Vector3> vertices,
            ICollection<Vector3> normals,
            ICollection<Vector2> uvs)
        {
            var centerXZ = new Vector2(center.x, center.z);
            vertices.Add(new Vector3(
                center.x,
                SamplePhysicalTop(layout, centerXZ) + offset,
                center.z));
            Vector3 centerNormal = SamplePhysicalNormal(layout, centerXZ);
            normals.Add(underside ? -centerNormal : centerNormal);
            uvs.Add(centerXZ * tilesPerMeter);
            for (int ring = 1; ring <= DiscRings; ring++)
            {
                float ringRadius = radius * ring / DiscRings;
                for (int segment = 0;
                     segment < DiscSegments;
                     segment++)
                {
                    float angle = segment * Mathf.PI * 2f / DiscSegments;
                    var xz = centerXZ + new Vector2(
                        Mathf.Cos(angle),
                        Mathf.Sin(angle)) * ringRadius;
                    vertices.Add(new Vector3(
                        xz.x,
                        SamplePhysicalTop(layout, xz) + offset,
                        xz.y));
                    Vector3 normal = SamplePhysicalNormal(layout, xz);
                    normals.Add(underside ? -normal : normal);
                    uvs.Add(xz * tilesPerMeter);
                }
            }
        }

        private static void AppendDiscSurfaceTriangles(
            int firstVertex,
            bool reverse,
            ICollection<int> triangles)
        {
            for (int segment = 0;
                 segment < DiscSegments;
                 segment++)
            {
                int current = firstVertex + 1 + segment;
                int next = firstVertex + 1 +
                           (segment + 1) % DiscSegments;
                AddTriangle(
                    triangles,
                    firstVertex,
                    next,
                    current,
                    reverse);
            }

            for (int ring = 1; ring < DiscRings; ring++)
            {
                int innerStart = firstVertex +
                                 1 +
                                 (ring - 1) * DiscSegments;
                int outerStart = innerStart + DiscSegments;
                for (int segment = 0;
                     segment < DiscSegments;
                     segment++)
                {
                    int next = (segment + 1) % DiscSegments;
                    AddTriangle(
                        triangles,
                        innerStart + segment,
                        innerStart + next,
                        outerStart + segment,
                        reverse);
                    AddTriangle(
                        triangles,
                        innerStart + next,
                        outerStart + next,
                        outerStart + segment,
                        reverse);
                }
            }
        }

        private static void AppendDiscSides(
            CityLayout layout,
            Vector3 center,
            float radius,
            float topOffset,
            float thickness,
            float tilesPerMeter,
            ICollection<Vector3> vertices,
            ICollection<Vector3> normals,
            ICollection<Vector2> uvs,
            ICollection<int> triangles)
        {
            var centerXZ = new Vector2(center.x, center.z);
            int firstSideVertex = vertices.Count;
            for (int segment = 0; segment < DiscSegments; segment++)
            {
                float angle = segment * Mathf.PI * 2f / DiscSegments;
                var outward = new Vector2(
                    Mathf.Cos(angle),
                    Mathf.Sin(angle));
                Vector2 xz = centerXZ + outward * radius;
                float terrainTop = SamplePhysicalTop(layout, xz);
                vertices.Add(new Vector3(
                    xz.x,
                    terrainTop + topOffset,
                    xz.y));
                vertices.Add(new Vector3(
                    xz.x,
                    terrainTop + topOffset - thickness,
                    xz.y));
                var sideNormal = new Vector3(
                    outward.x,
                    0f,
                    outward.y);
                normals.Add(sideNormal);
                normals.Add(sideNormal);
                uvs.Add(xz * tilesPerMeter);
                uvs.Add(xz * tilesPerMeter);
            }

            for (int segment = 0; segment < DiscSegments; segment++)
            {
                int next = (segment + 1) % DiscSegments;
                int topCurrent = firstSideVertex + segment * 2;
                int bottomCurrent = topCurrent + 1;
                int topNext = firstSideVertex + next * 2;
                int bottomNext = topNext + 1;
                triangles.Add(topCurrent);
                triangles.Add(topNext);
                triangles.Add(bottomCurrent);
                triangles.Add(topNext);
                triangles.Add(bottomNext);
                triangles.Add(bottomCurrent);
            }
        }

        private static void AddTriangle(
            ICollection<int> triangles,
            int first,
            int second,
            int third,
            bool reverse)
        {
            triangles.Add(first);
            triangles.Add(reverse ? third : second);
            triangles.Add(reverse ? second : third);
        }

        private static float SamplePhysicalTop(
            CityLayout layout,
            Vector2 worldXZ)
        {
            bool found = CityTerrainSurfacePlan.TrySampleGroundTop(
                layout,
                worldXZ,
                out float top,
                out _);
            if (layout.ElevationPlan.TrySampleSurface(
                    worldXZ,
                    CitySurfaceRole.RoadTop,
                    out float roadTop,
                    out _))
            {
                top = found ? Mathf.Max(top, roadTop) : roadTop;
                found = true;
            }

            if (!found)
            {
                throw new InvalidOperationException(
                    $"No physical terrain below {worldXZ}.");
            }

            return top;
        }

        private static Vector3 SamplePhysicalNormal(
            CityLayout layout,
            Vector2 worldXZ)
        {
            const float offset = 0.10f;
            float west = SamplePhysicalTop(
                layout,
                worldXZ + Vector2.left * offset);
            float east = SamplePhysicalTop(
                layout,
                worldXZ + Vector2.right * offset);
            float south = SamplePhysicalTop(
                layout,
                worldXZ + Vector2.down * offset);
            float north = SamplePhysicalTop(
                layout,
                worldXZ + Vector2.up * offset);
            var tangentX = new Vector3(offset * 2f, east - west, 0f);
            var tangentZ = new Vector3(0f, north - south, offset * 2f);
            return Vector3.Cross(tangentZ, tangentX).normalized;
        }

        private static void AppendPatch(
            CityLayout layout,
            CitySurfaceDescriptor surface,
            in CityTerrainSurfacePlan.SurfaceContext context,
            Rect patch,
            float worldUvTileSize,
            ICollection<Vector3> vertices,
            ICollection<Vector3> normals,
            ICollection<Vector2> uvs,
            ICollection<int> triangles,
            float beachPitch,
            bool seabedOnly = false,
            CityPortPlan port = null)
        {
            Rect cellBounds = layout.SpatialPlan.GetCellBounds(surface.Cell);
            float cellMinimumX = layout.ElevationPlan.WorldOrigin.x + cellBounds.xMin;
            float cellMinimumZ = layout.ElevationPlan.WorldOrigin.z + cellBounds.yMin;
            float halfRoad = layout.ElevationPlan.RoadWidth * 0.5f;
            var xAnchors = new List<float>();
            var zAnchors = new List<float>();
            if (surface.AreaId is "yard-south-west" or "yard-south-east")
                RidgeFootPlan.AddSeamBreaks(layout, patch, xAnchors);
            if (!seabedOnly && CityTerrainSurfacePlan.ReceivesMountainTalus(surface))
            {
                var xs = new SortedSet<float>();
                var zs = new SortedSet<float>();
                CityMountainTalusPlan.ForLayout(layout).AddBreaks(patch, xs, zs);
                xAnchors.AddRange(xs);
                zAnchors.AddRange(zs);
            }
            if (surface.Kind == CitySurfaceKind.Beach)
            {
                for (float x = patch.xMin + beachPitch; x < patch.xMax;
                     x += beachPitch)
                    xAnchors.Add(x);
                if (!seabedOnly)
                    for (float z = patch.yMin + beachPitch; z < patch.yMax;
                         z += beachPitch)
                        zAnchors.Add(z);
            }
            if (seabedOnly)
            {
                float shore = surface.WorldBounds.yMax;
                foreach (float distance in new[] { 0.5f, 1f, 1.8f, 2.6f, 4f, 6f, 9f, 12f })
                    zAnchors.Add(shore + distance);
            }
            if (surface.Kind == CitySurfaceKind.ChurchGround)
            {
                zAnchors.Add(CityChurchGroundPlan.GetFlatGardenNorthZ(
                    layout, surface.AreaId));
            }

            AppendDistrictPointAnchors(
                layout,
                surface,
                patch,
                xAnchors,
                zAnchors);
            if (surface.AreaId == "yard-east" || surface.AreaId == "yard-north-east")
            {
                CityEastExitPlan east = CityEastExitPlanner.Create(layout);
                if (east.IsEnabled)
                {
                    // One metre sampling resolves the broad relief on both
                    // sides. World-aligned cuts keep neighbouring cells joined;
                    // the original mesh still supplies its collision skin.
                    for (float x = Mathf.Ceil(patch.xMin); x < patch.xMax; x += 1f)
                        xAnchors.Add(x);
                    for (float z = Mathf.Ceil(patch.yMin); z < patch.yMax; z += 1f)
                        zAnchors.Add(z);
                    xAnchors.Add(east.YardBounds.xMin);
                    xAnchors.Add(east.CheckpointPosition.x);
                    xAnchors.Add(east.ApproachStart.x + CityEastExitPlan.StreetGradeBlendLength);
                    xAnchors.Add(east.CheckpointPosition.x - CityEastExitPlan.CheckpointApronLength);
                    foreach (float offset in new[] { -7f, -4f, 0f, 4f, 7f })
                        zAnchors.Add(east.CheckpointPosition.z + offset);
                    foreach (float offset in new[] { -2f, 0f, 2f })
                    {
                        xAnchors.Add(east.BoothPad.xMin + offset);
                        xAnchors.Add(east.BoothPad.xMax + offset);
                        zAnchors.Add(east.BoothPad.yMin + offset);
                        zAnchors.Add(east.BoothPad.yMax + offset);
                    }
                    // The hollow is sampled by the original mesh and its
                    // collider. One global grid keeps adjoining cells aligned.
                    Rect swale = east.Swale.Bounds;
                    if (swale.Overlaps(patch))
                    {
                        for (float x = Mathf.Floor(Mathf.Max(patch.xMin, swale.xMin) * 4f) * .25f;
                             x < Mathf.Min(patch.xMax, swale.xMax); x += .25f)
                            xAnchors.Add(x);
                        for (float z = Mathf.Floor(Mathf.Max(patch.yMin, swale.yMin) * 2f) * .5f;
                             z < Mathf.Min(patch.yMax, swale.yMax); z += .5f)
                            zAnchors.Add(z);
                    }
                    // Thin imported ground traces need the rendered grade,
                    // not a three-metre chord across its curved transition.
                    // Refine only their source patches, on one shared grid.
                    foreach (CityEastExitDressingPart part in CityEastExitDressingPlan.Create(east).Parts)
                    {
                        if (part.Fit != CityEastExitDressingFit.Ground ||
                            !part.Footprint.Overlaps(patch)) continue;
                        Rect footprint = part.Footprint;
                        for (float x = Mathf.Floor(Mathf.Max(patch.xMin, footprint.xMin - .5f) * 2f) * .5f;
                             x < Mathf.Min(patch.xMax, footprint.xMax + .5f); x += .5f)
                            xAnchors.Add(x);
                        for (float z = Mathf.Floor(Mathf.Max(patch.yMin, footprint.yMin - .5f) * 2f) * .5f;
                             z < Mathf.Min(patch.yMax, footprint.yMax + .5f); z += .5f)
                            zAnchors.Add(z);
                    }
                }
            }
            if (!seabedOnly)
                CityEastGroundTransitionPlan.Create(layout).AppendSharedSeamAnchors(surface, patch, xAnchors, zAnchors);
            if (!seabedOnly && context.StreetBoundary != null)
                context.StreetBoundary.AppendAxisAnchors(patch, xAnchors, zAnchors);
            CityFairGroundSupportPlan rigidSupports = CityFairGroundSupportPlan.ForLayout(layout);
            if (!seabedOnly) rigidSupports.AppendAxisAnchors(patch, xAnchors, zAnchors);
            if (!seabedOnly && CitySchoolPlan.ForLayout(layout) is { } school && school.Yard.Overlaps(patch))
            {
                xAnchors.Add(school.Yard.xMin); xAnchors.Add(school.Yard.xMax);
                zAnchors.Add(school.Yard.yMin); zAnchors.Add(school.Yard.yMax);
            }
            if (!seabedOnly) CityCafePlan.Create(layout)?.AppendAxisAnchors(patch, xAnchors, zAnchors);
            List<float> xCoordinates = CreateAxisCoordinates(
                patch.xMin,
                patch.xMax,
                cellMinimumX + halfRoad,
                layout.ElevationPlan.WorldOrigin.x + cellBounds.xMax - halfRoad,
                xAnchors);
            List<float> zCoordinates = CreateAxisCoordinates(
                patch.yMin,
                patch.yMax,
                cellMinimumZ + halfRoad,
                layout.ElevationPlan.WorldOrigin.z + cellBounds.yMax - halfRoad,
                zAnchors);

            int firstVertex = vertices.Count;
            float tilesPerMeter = 1f / worldUvTileSize;
            // The seabed's shore taps are per column; one cache per patch.
            CitySeacoastSeaLayout.SeabedShoreColumns shoreColumns = seabedOnly
                ? new CitySeacoastSeaLayout.SeabedShoreColumns()
                : null;
            for (int zIndex = 0;
                 zIndex < zCoordinates.Count;
                 zIndex++)
            {
                for (int xIndex = 0;
                     xIndex < xCoordinates.Count;
                     xIndex++)
                {
                    var worldXZ = new Vector2(
                        xCoordinates[xIndex],
                        zCoordinates[zIndex]);
                    vertices.Add(new Vector3(
                        worldXZ.x,
                        seabedOnly
                            ? CitySeacoastSeaLayout.SampleSeabedTop(
                                layout, surface, worldXZ, port, in context, shoreColumns)
                            : CityTerrainSurfacePlan.SampleTop(layout, surface, worldXZ, in context),
                        worldXZ.y));
                    normals.Add(seabedOnly
                        ? CitySeacoastSeaLayout.SampleSeabedNormal(
                            layout, surface, worldXZ, port, in context, shoreColumns)
                        : CityTerrainSurfacePlan.SampleNormal(layout, surface, worldXZ, in context));
                    uvs.Add(worldXZ * tilesPerMeter);
                }
            }

            int rowLength = xCoordinates.Count;
            for (int zIndex = 0;
                 zIndex < zCoordinates.Count - 1;
                 zIndex++)
            {
                for (int xIndex = 0;
                     xIndex < xCoordinates.Count - 1;
                     xIndex++)
                {
                    Rect cell = Rect.MinMaxRect(xCoordinates[xIndex], zCoordinates[zIndex],
                        xCoordinates[xIndex + 1], zCoordinates[zIndex + 1]);
                    if (!seabedOnly && ((context.StreetBoundary != null && context.StreetBoundary.HasCut(cell)) ||
                        rigidSupports.HasCut(cell) || context.KioskCourt?.OverlapsGround(cell) == true))
                    {
                        AppendConstrainedPolygon(layout, surface, in context,
                            CityRoadPolygon.Rectangle(cell), worldUvTileSize,
                            vertices, normals, uvs, triangles);
                        continue;
                    }
                    // The deformable beach is drawn outside the static ground partition.
                    // Every crossing cell was split above, so this whole cell has one owner.
                    if (!seabedOnly && surface.Kind == CitySurfaceKind.Beach &&
                        context.StreetBoundary.ContainsStreet(cell.center)) continue;
                    int southWest = firstVertex +
                                    zIndex * rowLength +
                                    xIndex;
                    int southEast = southWest + 1;
                    int northWest = southWest + rowLength;
                    int northEast = northWest + 1;
                    triangles.Add(southWest);
                    triangles.Add(northWest);
                    triangles.Add(southEast);
                    triangles.Add(southEast);
                    triangles.Add(northWest);
                    triangles.Add(northEast);
                }
            }
        }

        private static void AppendCurvedCellGround(CityLayout layout, CitySurfaceDescriptor surface,
            IReadOnlyList<Rect> excavations, float tileSize, List<Vector3> vertices,
            List<Vector3> normals, List<Vector2> uvs, List<int> triangles, Rect? worldBounds = null)
        {
            var pieces = new List<Vector2[]>(layout.RoadGeometry.GetGroundPolygons(surface.Cell));
            if (worldBounds.HasValue)
            {
                Vector2[] clip = CityRoadPolygon.Rectangle(worldBounds.Value);
                var clipped = new List<Vector2[]>();
                foreach (Vector2[] piece in pieces)
                {
                    IReadOnlyList<Vector2> polygon = piece;
                    for (int side = 0; side < clip.Length && polygon.Count >= 3; side++)
                        polygon = CityRoadPolygon.Clip(polygon, clip[side], clip[(side + 1) % clip.Length]);
                    if (polygon.Count >= 3 && CityRoadPolygon.Area(polygon) > .00001f)
                        clipped.Add(new List<Vector2>(polygon).ToArray());
                }
                pieces = clipped;
            }
            var cuts = new List<Rect>();
            if (excavations != null) cuts.AddRange(excavations);
            cuts.AddRange(CityTerraceDistrictPlan.ForLayout(layout).GroundCuts);
            foreach (var stair in CityServiceStairPlan.Lowland(layout))
                if (stair.Bounds.Overlaps(surface.WorldBounds)) cuts.AddRange(stair.WalkableBounds);
            cuts.AddRange(CityBuildingEntrancePlan.CachedWorkFloorCuts(layout, surface));
            foreach (CityElevationStairDescriptor stair in layout.ElevationPlan.SignatureStairs)
                cuts.Add(CityElevationStairPlacementPlanner.Create(layout, stair).GroundCutFootprint);
            foreach (CityRiverSegmentDescriptor river in layout.River.Segments) cuts.Add(river.WaterBounds);
            foreach (Rect cut in cuts)
            {
                var remaining = new List<Vector2[]>();
                Vector2[] rectangle = CityRoadPolygon.Rectangle(cut);
                foreach (Vector2[] piece in pieces)
                    if (CityRoadPolygon.Bounds(piece).Overlaps(cut))
                        remaining.AddRange(CityRoadPolygon.Subtract(piece, rectangle));
                    else remaining.Add(piece);
                pieces = remaining;
            }
            CityTerrainSurfacePlan.SurfaceContext context =
                CityTerrainSurfacePlan.ResolveSurfaceContext(layout, surface);
            // A shared world-metre grid resolves the bounded curved grade and
            // makes neighbouring cells sample identical points at their seams.
            foreach (Vector2[] piece in pieces)
            {
                Rect bounds = CityRoadPolygon.Bounds(piece);
                for (float z = Mathf.Floor(bounds.yMin); z < bounds.yMax; z += 1f)
                    for (float x = Mathf.Floor(bounds.xMin); x < bounds.xMax; x += 1f)
                    {
                        IReadOnlyList<Vector2> polygon = piece;
                        Vector2[] square = CityRoadPolygon.Rectangle(new Rect(x, z, 1f, 1f));
                        for (int side = 0; side < square.Length && polygon.Count >= 3; side++)
                            polygon = CityRoadPolygon.Clip(polygon, square[side], square[(side + 1) % square.Length]);
                        if (polygon.Count < 3 || CityRoadPolygon.Area(polygon) < .00001f) continue;
                        var clean = new List<Vector2>();
                        foreach (Vector2 point in polygon)
                            if (clean.Count == 0 || (point - clean[clean.Count - 1]).sqrMagnitude > .00000001f)
                                clean.Add(point);
                        if (clean.Count > 1 && (clean[0] - clean[clean.Count - 1]).sqrMagnitude < .00000001f)
                            clean.RemoveAt(clean.Count - 1);
                        polygon = clean;
                        if (polygon.Count < 3) continue;
                        Rect polygonBounds = CityRoadPolygon.Bounds(polygon);
                        if ((context.StreetBoundary != null && context.StreetBoundary.HasCut(polygonBounds)) ||
                            CityFairGroundSupportPlan.ForLayout(layout).HasCut(polygonBounds) ||
                            context.KioskCourt?.OverlapsGround(polygonBounds) == true)
                        {
                            AppendConstrainedPolygon(layout, surface, in context, polygon, tileSize,
                                vertices, normals, uvs, triangles);
                            continue;
                        }
                        if (surface.Kind == CitySurfaceKind.Beach &&
                            context.StreetBoundary.ContainsStreet(PolygonCenter(polygon))) continue;
                        int first = vertices.Count;
                        foreach (Vector2 point in polygon)
                        {
                            vertices.Add(new Vector3(point.x,
                                CityTerrainSurfacePlan.SampleTop(layout, surface, point, in context), point.y));
                            normals.Add(CityTerrainSurfacePlan.SampleNormal(layout, surface, point, in context));
                            uvs.Add(point / tileSize);
                        }
                        for (int corner = 1; corner < polygon.Count - 1; corner++)
                        {
                            if (Mathf.Abs(CityRoadPolygon.Cross(polygon[corner] - polygon[0],
                                polygon[corner + 1] - polygon[0])) < .000001f) continue;
                            triangles.Add(first); triangles.Add(first + corner + 1); triangles.Add(first + corner);
                        }
                    }
            }
        }

        /// <summary>
        /// Split only the grid cells crossed by an actual street seam or
        /// its grade-break station. A coarse chord across a change of plane
        /// would reopen a gap even when the endpoint sampler was correct.
        /// </summary>
        private static void AppendConstrainedPolygon(CityLayout layout, CitySurfaceDescriptor surface,
            in CityTerrainSurfacePlan.SurfaceContext context, IReadOnlyList<Vector2> polygon,
            float tileSize, ICollection<Vector3> vertices, ICollection<Vector3> normals,
            ICollection<Vector2> uvs, ICollection<int> triangles)
        {
            var pieces = new List<IReadOnlyList<Vector2>> { polygon };
            Rect bounds = CityRoadPolygon.Bounds(polygon);
            var constraintCuts = new List<CityTerrainStreetBoundaryPlan.Cut>();
            if (context.StreetBoundary != null)
                foreach (CityTerrainStreetBoundaryPlan.Cut cut in context.StreetBoundary.Cuts) constraintCuts.Add(cut);
            CityFairGroundSupportPlan.ForLayout(layout).AppendCuts(bounds, constraintCuts);
            context.KioskCourt?.AppendFoundationCuts(bounds, constraintCuts);
            foreach (CityTerrainStreetBoundaryPlan.Cut cut in constraintCuts)
            {
                if (!cut.Bounds.Overlaps(bounds)) continue;
                var next = new List<IReadOnlyList<Vector2>>(pieces.Count + 1);
                foreach (IReadOnlyList<Vector2> piece in pieces)
                {
                    bool positive = false, negative = false;
                    for (int i = 0; i < piece.Count; i++)
                    {
                        float side = CityRoadPolygon.Cross(cut.Second - cut.First, piece[i] - cut.First);
                        positive |= side > .000001f;
                        negative |= side < -.000001f;
                    }
                    if (!positive || !negative) { next.Add(piece); continue; }
                    List<Vector2> left = CityRoadPolygon.Clip(piece, cut.First, cut.Second);
                    List<Vector2> right = CityRoadPolygon.Clip(piece, cut.First, cut.Second, false);
                    if (left.Count >= 3 && CityRoadPolygon.Area(left) > .000001f) next.Add(left);
                    if (right.Count >= 3 && CityRoadPolygon.Area(right) > .000001f) next.Add(right);
                }
                pieces = next;
            }
            CityTerrainSurfacePlan.SurfaceContext sampledContext = context;
            foreach (IReadOnlyList<Vector2> piece in pieces)
            {
                Vector2 centerXZ = PolygonCenter(piece);
                if (surface.Kind == CitySurfaceKind.Beach && context.StreetBoundary.ContainsStreet(centerXZ)) continue;
                Vector3 center = new Vector3(centerXZ.x,
                    CityTerrainSurfacePlan.SampleTop(layout, surface, centerXZ, in context), centerXZ.y);
                var firstTops = new Vector3[piece.Count];
                var secondTops = new Vector3[piece.Count];
                for (int i = 0; i < piece.Count; i++)
                {
                    int next = (i + 1) % piece.Count;
                    Vector2 first = piece[i], second = piece[next];
                    float firstTop = CityTerrainSurfacePlan.SampleTop(layout, surface, first, in context);
                    float secondTop = CityTerrainSurfacePlan.SampleTop(layout, surface, second, in context);
                    // A raised corner and a lowered apron may intentionally
                    // have two top heights at one projected endpoint. Keep
                    // each boundary edge's own pair instead of overwriting a
                    // shared corner's one Y with whichever edge ran last.
                    if (context.StreetBoundary != null && context.StreetBoundary.TrySampleSharedEdge(first, second,
                        out float sharedFirst, out float sharedSecond))
                    {
                        firstTop = sharedFirst;
                        secondTop = sharedSecond;
                    }
                    firstTops[i] = new Vector3(first.x, firstTop, first.y);
                    secondTops[i] = new Vector3(second.x, secondTop, second.y);
                    AppendTerrainFace(firstTops[i], center, secondTops[i], false);
                }
                for (int i = 0; i < piece.Count; i++)
                {
                    int previous = (i + piece.Count - 1) % piece.Count;
                    Vector3 prior = secondTops[previous], next = firstTops[i];
                    if (Mathf.Abs(prior.y - next.y) <= .00001f) continue;
                    // Close the radial wedge between the two owned endpoint
                    // heights. Adjacent cells retain their scalar edge, while
                    // the exterior edge meets its exact street support. This
                    // is a real closed step face, never an open triangle slit.
                    Vector3 lowerInterior = prior.y < next.y
                        ? (firstTops[previous] + prior + center) / 3f
                        : (next + secondTops[i] + center) / 3f;
                    Vector3 normal = Vector3.Cross(next - prior, center - prior);
                    if (Vector3.Dot(normal, lowerInterior - (prior + next + center) / 3f) < 0f)
                        AppendTerrainFace(prior, center, next, true);
                    else AppendTerrainFace(prior, next, center, true);
                }
            }

            void AppendTerrainFace(Vector3 a, Vector3 b, Vector3 c, bool vertical)
            {
                Vector3 faceNormal = Vector3.Cross(b - a, c - a);
                if (faceNormal.sqrMagnitude < .000000000001f) return;
                faceNormal.Normalize();
                int first = vertices.Count;
                Append(a); Append(b); Append(c);
                triangles.Add(first); triangles.Add(first + 1); triangles.Add(first + 2);

                void Append(Vector3 point)
                {
                    Vector2 xz = new Vector2(point.x, point.z);
                    vertices.Add(point);
                    normals.Add(vertical ? faceNormal : CityTerrainSurfacePlan.SampleNormal(layout, surface, xz, in sampledContext));
                    uvs.Add(xz / tileSize);
                }
            }
        }

        private static Vector2 PolygonCenter(IReadOnlyList<Vector2> polygon)
        {
            Vector2 sum = Vector2.zero;
            for (int i = 0; i < polygon.Count; i++) sum += polygon[i];
            return sum / polygon.Count;
        }

        internal static List<float> CreateAxisCoordinates(
            float minimum,
            float maximum,
            float firstSlopeBoundary,
            float secondSlopeBoundary,
            IReadOnlyList<float> additionalAnchors)
        {
            var anchors = new List<float> { minimum, maximum };
            AddInteriorCoordinate(
                anchors,
                firstSlopeBoundary,
                minimum,
                maximum);
            AddInteriorCoordinate(
                anchors,
                secondSlopeBoundary,
                minimum,
                maximum);
            for (int index = 0;
                 index < additionalAnchors.Count;
                 index++)
            {
                AddInteriorCoordinate(
                    anchors,
                    additionalAnchors[index],
                    minimum,
                    maximum);
            }

            anchors.Sort();

            var result = new List<float>();
            for (int anchorIndex = 0;
                 anchorIndex < anchors.Count - 1;
                 anchorIndex++)
            {
                float start = anchors[anchorIndex];
                float end = anchors[anchorIndex + 1];
                int segmentCount = Mathf.Max(
                    1,
                    Mathf.CeilToInt(
                        (end - start) / MaximumTriangleSpan));
                if (result.Count == 0)
                {
                    result.Add(start);
                }

                for (int segment = 1;
                     segment <= segmentCount;
                     segment++)
                {
                    result.Add(Mathf.Lerp(
                        start,
                        end,
                        segment / (float)segmentCount));
                }
            }

            return result;
        }

        private static void AppendDistrictPointAnchors(
            CityLayout layout,
            CitySurfaceDescriptor surface,
            Rect patch,
            ICollection<float> xAnchors,
            ICollection<float> zAnchors)
        {
            if (surface.Kind != CitySurfaceKind.BuildableGround)
            {
                return;
            }

            float blend =
                CityTerrainSurfacePlan.DistrictPointBlendDistance;
            for (int index = 0;
                 index < layout.DistrictPointsOfInterest.Count;
                 index++)
            {
                Rect bounds = layout.DistrictPointsOfInterest[index]
                    .PublicBounds;
                Rect blendBounds = Rect.MinMaxRect(
                    bounds.xMin - blend,
                    bounds.yMin - blend,
                    bounds.xMax + blend,
                    bounds.yMax + blend);
                if (!patch.Overlaps(blendBounds))
                {
                    continue;
                }

                xAnchors.Add(bounds.xMin);
                xAnchors.Add(bounds.xMax);
                xAnchors.Add(blendBounds.xMin);
                xAnchors.Add(blendBounds.xMax);
                zAnchors.Add(bounds.yMin);
                zAnchors.Add(bounds.yMax);
                zAnchors.Add(blendBounds.yMin);
                zAnchors.Add(blendBounds.yMax);
            }
        }

        private static void AddInteriorCoordinate(
            ICollection<float> coordinates,
            float value,
            float minimum,
            float maximum)
        {
            if (value <= minimum + CoordinateTolerance ||
                value >= maximum - CoordinateTolerance)
            {
                return;
            }

            foreach (float coordinate in coordinates)
            {
                if (Mathf.Abs(coordinate - value) <= CoordinateTolerance)
                {
                    return;
                }
            }

            coordinates.Add(value);
        }

        internal static void SubtractFromPatches(
            List<Rect> patches,
            Rect cut,
            Rect surfaceBounds)
        {
            if (!surfaceBounds.Overlaps(cut))
            {
                return;
            }

            var next = new List<Rect>();
            for (int patchIndex = 0;
                 patchIndex < patches.Count;
                 patchIndex++)
            {
                SubtractRectangle(patches[patchIndex], cut, next);
            }

            patches.Clear();
            patches.AddRange(next);
        }

        private static void SubtractRectangle(
            Rect source,
            Rect cut,
            ICollection<Rect> destination)
        {
            float xMin = Mathf.Max(source.xMin, cut.xMin);
            float xMax = Mathf.Min(source.xMax, cut.xMax);
            float zMin = Mathf.Max(source.yMin, cut.yMin);
            float zMax = Mathf.Min(source.yMax, cut.yMax);
            if (xMax <= xMin || zMax <= zMin)
            {
                destination.Add(source);
                return;
            }

            AddRectIfPositive(
                destination,
                source.xMin,
                source.yMin,
                xMin,
                source.yMax);
            AddRectIfPositive(
                destination,
                xMax,
                source.yMin,
                source.xMax,
                source.yMax);
            AddRectIfPositive(
                destination,
                xMin,
                source.yMin,
                xMax,
                zMin);
            AddRectIfPositive(
                destination,
                xMin,
                zMax,
                xMax,
                source.yMax);
        }

        private static void AddRectIfPositive(
            ICollection<Rect> destination,
            float xMin,
            float zMin,
            float xMax,
            float zMax)
        {
            if (xMax - xMin <= MinimumPatchSize ||
                zMax - zMin <= MinimumPatchSize)
            {
                return;
            }

            destination.Add(Rect.MinMaxRect(
                xMin,
                zMin,
                xMax,
                zMax));
        }
    }
}
