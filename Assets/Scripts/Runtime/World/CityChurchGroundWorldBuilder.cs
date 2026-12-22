using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace BarPromenade
{
    /// <summary>
    /// A continuous church terrain skin, a solid outer skirt and imported
    /// transparent iron on its genuinely closed edges. Paving replaces the
    /// visible grass beneath it; collision retains the continuous terrain.
    /// </summary>
    public static class CityChurchGroundWorldBuilder
    {
        public const string ObjectName = "Church Ground";
        public const string FenceObjectName = "Church Garden Boundary";
        public const float TerrainBottomDrop = 0.32f;
        public const float MinimumSlabHeight = 0.32f;
        private const float Tolerance = 0.001f;
        private static readonly Color GardenGrass =
            new Color(0.20f, 0.26f, 0.17f);

        public static GameObject Build(
            Transform parent,
            CityLayout layout,
            IReadOnlyList<Rect> boundaryApertures = null)
        {
            if (parent == null)
            {
                throw new ArgumentNullException(nameof(parent));
            }

            if (layout == null)
            {
                throw new ArgumentNullException(nameof(layout));
            }

            GameObject result = null;
            RuntimeComposition.RunSynchronously(BuildSteps(parent, layout, boundaryApertures,
                value => result = value).GetEnumerator());
            return result;
        }

        internal static IEnumerable<object> BuildSteps(Transform parent, CityLayout layout,
            IReadOnlyList<Rect> boundaryApertures, Action<GameObject> completed, bool background = false)
        {
            CityChurchPlan church = CityChurchPlanner.Create(layout);
            if (church == null)
            {
                completed(null);
                yield break;
            }

            CityChurchCourtyardPlan courtyard = CityChurchCourtyardPlanner.Create(
                layout, church, CityChurchCemeteryPassagePlanner.Create(layout, church));
            var cuts = new List<Rect>();
            foreach (CityChurchCourtyardSurfaceDescriptor surface in courtyard.Surfaces)
                if (surface.Kind != CityChurchCourtyardSurfaceKind.Lawn) cuts.Add(surface.Bounds);

            // Sample both surfaces from the same immutable layout. The worker
            // never sees the owner, renderer, mesh or collider. Await the pair
            // before publishing either surface, including on a forced arrival.
            float tile = CityParkSurfaceAppearance.GetRecipe(CityParkSurfaceKind.Lawn).MetersPerTile;
            CityTerrainMeshSource Sample(List<Rect> holes) => CityTerrainSurfaceWorldBuilder.CreateMeshSource(
                layout, CitySurfaceKind.ChurchGround, tile, holes, null, false, CityBeachSandPlan.MeshPitch);
            CityTerrainMeshSource support = default, skin = default;
            if (background)
            {
                var sampling = Task.Run(() => (Sample(null), Sample(cuts)));
                yield return sampling;
                (support, skin) = sampling.GetAwaiter().GetResult();
            }

            GameObject ground = CityTerrainSurfaceWorldBuilder.Build(ObjectName, parent, layout,
                CitySurfaceKind.ChurchGround, GardenGrass, false, tile, primedVisual: support);
            CityParkSurfaceAppearance.ApplyCombined(
                ground.GetComponent<Renderer>(),
                CityParkSurfaceKind.Lawn,
                GardenGrass);
            CloseTerrainSkirt(ground, layout, church.Grounds);
            yield return new CompositionStep("fringe_ground_support", .141f);
            ReplaceGrassUnderPaving(ground, layout, church, courtyard, background ? skin : Sample(cuts));
            yield return new CompositionStep("fringe_ground_paving", .142f);
            FootstepGround.Stamp(ground, FootstepGroundKind.Grass);
            BuildFence(ground.transform,
                CityChurchGroundPlan.CreateFenceSpans(
                    layout,
                    church,
                    boundaryApertures));
            BuildWallSedges(ground.transform, layout, church);
            completed(ground);
        }

        private static void BuildWallSedges(Transform parent, CityLayout layout, CityChurchPlan church)
        {
            CityEastExitPlan exit = CityEastExitPlanner.Create(layout);
            if (!exit.IsEnabled) return;
            ChurchGardenModelProvider provider = ChurchGardenModelProvider.Load();
            Rect land = church.Grounds;
            float east = exit.InlandClosedBounds.xMin;
            float north = exit.ClosedGroundBounds.yMin;
            float west = exit.ClosedGroundBounds.xMin;
            int index = 0;
            // Broken groups follow the two inner faces of the actual wall.
            // Keep the public continuation west of the checkpoint open.
            for (float x = west + 1.8f; x < east - 1.5f; x += 2.04f)
                if (index++ % 5 != 3) Plant(x, north - .8f, 0f);
            for (float z = land.yMin + 2.2f; z < north - 1.6f; z += 2.26f)
                if (index++ % 7 != 2) Plant(east - .86f, z, 90f);
            foreach (Vector2 offset in new[] { new Vector2(7f, 41f), new Vector2(9f, 41.6f),
                new Vector2(16f, 44f), new Vector2(18f, 43.45f), new Vector2(30f, 40.1f),
                new Vector2(32.1f, 40.52f), new Vector2(37f, 41f), new Vector2(39f, 40.48f) })
            {
                Vector2 point = CityChurchGroundPlan.GetGardenOrigin(church) + offset;
                if (point.y < north - 8.5f) Plant(point.x, point.y, ++index * 27f);
            }

            void Plant(float x, float z, float yaw)
            {
                var p = new Vector2(x, z);
                if (!land.Contains(p) ||
                    !CityTerrainSurfacePlan.TrySampleGroundTop(layout, p, out float top, out _)) return;
                var instance = provider.Instantiate(ChurchGardenAssetKind.WallSedge, parent,
                    new Vector3(x, top, z), yaw + index % 3 * 6f - 6f + index % 2 * 180f);
                instance.transform.localScale = new Vector3(.84f + .06f * (index % 4),
                    .68f + .19f * (index % 5), 1f);
            }
        }

        private static void ReplaceGrassUnderPaving(GameObject ground, CityLayout layout,
            CityChurchPlan church, CityChurchCourtyardPlan courtyard, CityTerrainMeshSource source)
        {
            // The 12 mm paving offset cannot hide a second, differently
            // tessellated surface reliably under screen-space vertex snapping.
            // Keep the full terrain collider and its owner, replacing only skin.
            ChurchGardenTrail trail = null;
            if (courtyard.WallWalk.Count > 0)
            {
                trail = ground.AddComponent<ChurchGardenTrail>();
                trail.Configure(layout, courtyard.WallWalk, source, ground.GetComponent<Renderer>());
            }
            Mesh skin = source.CreateMesh(ObjectName + " Continuous Terrain Mesh");
            AppendTerrainSkirt(skin, layout, church.Grounds);
            if (trail != null) trail.AssignContour(skin, skin.vertices);
            ground.GetComponent<MeshFilter>().sharedMesh = skin;
            ground.AddComponent<RuntimeGeneratedMeshOwner>().Initialize(skin);
            skin.UploadMeshData(false);
        }

        private static void CloseTerrainSkirt(
            GameObject ground,
            CityLayout layout,
            Rect bounds)
        {
            Mesh mesh = ground.GetComponent<MeshFilter>().sharedMesh;
            AppendTerrainSkirt(mesh, layout, bounds);
            MeshCollider collider = ground.GetComponent<MeshCollider>();
            collider.sharedMesh = null;
            collider.sharedMesh = mesh;
            mesh.UploadMeshData(false);
        }

        private static void AppendTerrainSkirt(
            Mesh mesh, CityLayout layout, Rect bounds)
        {
            Vector3[] top = mesh.vertices;
            var vertices = new List<Vector3>(top);
            var normals = new List<Vector3>(mesh.normals);
            var uvs = new List<Vector2>(mesh.uv);
            var triangles = new List<int>(mesh.triangles);
            float bottom = Mathf.Min(
                layout.ElevationPlan.MinimumElevation - TerrainBottomDrop,
                mesh.bounds.min.y - MinimumSlabHeight);
            AppendSkirt(top, false, bounds.xMin, bottom, Vector3.left,
                vertices, normals, uvs, triangles);
            AppendSkirt(top, false, bounds.xMax, bottom, Vector3.right,
                vertices, normals, uvs, triangles);
            AppendSkirt(top, true, bounds.yMin, bottom, Vector3.back,
                vertices, normals, uvs, triangles);
            AppendSkirt(top, true, bounds.yMax, bottom, Vector3.forward,
                vertices, normals, uvs, triangles);
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0, true);
            mesh.RecalculateBounds();
        }

        private static void AppendSkirt(
            IReadOnlyList<Vector3> top,
            bool horizontal,
            float coordinate,
            float bottom,
            Vector3 normal,
            List<Vector3> vertices,
            List<Vector3> normals,
            List<Vector2> uvs,
            List<int> triangles)
        {
            var edge = new SortedDictionary<float, Vector3>();
            for (int index = 0; index < top.Count; index++)
            {
                Vector3 point = top[index];
                if (Mathf.Abs((horizontal ? point.z : point.x) -
                    coordinate) < Tolerance)
                {
                    edge[horizontal ? point.x : point.z] = point;
                }
            }

            bool hasPrevious = false;
            Vector3 previous = default;
            float pitch = 1f / CityParkSurfaceAppearance
                .GetRecipe(CityParkSurfaceKind.Lawn).MetersPerTile;
            foreach (Vector3 point in edge.Values)
            {
                if (hasPrevious)
                {
                    int first = vertices.Count;
                    vertices.Add(previous);
                    vertices.Add(point);
                    vertices.Add(new Vector3(point.x, bottom, point.z));
                    vertices.Add(new Vector3(previous.x, bottom, previous.z));
                    for (int corner = 0; corner < 4; corner++)
                    {
                        Vector3 vertex = vertices[first + corner];
                        normals.Add(normal);
                        uvs.Add(new Vector2(horizontal ? vertex.x : vertex.z,
                            vertex.y) * pitch);
                    }

                    bool forward = Vector3.Dot(Vector3.Cross(
                        vertices[first + 1] - vertices[first],
                        vertices[first + 2] - vertices[first]), normal) > 0f;
                    triangles.Add(first);
                    triangles.Add(first + (forward ? 1 : 2));
                    triangles.Add(first + (forward ? 2 : 1));
                    triangles.Add(first);
                    triangles.Add(first + (forward ? 2 : 3));
                    triangles.Add(first + (forward ? 3 : 2));
                }

                previous = point;
                hasPrevious = true;
            }
        }

        private static void BuildFence(
            Transform parent,
            IReadOnlyList<CityChurchGroundFenceSpan> spans)
        {
            if (spans.Count == 0)
            {
                return;
            }

            CityMiscAssetProvider provider = CityMiscAssetProvider.LoadOrThrow();
            Mesh post = provider.GetPartOrThrow(
                CityMiscKind.CemeteryFencePost, 0, 0).Mesh;
            Mesh rail = provider.GetPartOrThrow(
                CityMiscKind.CemeteryFenceRail, 0, 0).Mesh;
            var placements = new List<RuntimeMeshPlacement>();
            var posts = new HashSet<Vector3>();
            Transform root = new GameObject(FenceObjectName).transform;
            root.SetParent(parent, false);
            for (int index = 0; index < spans.Count; index++)
            {
                CityChurchGroundFenceSpan span = spans[index];
                AppendPost(post, span.First, span.FirstTopY, posts, placements);
                AppendPost(post, span.Second, span.SecondTopY, posts, placements);
                AppendRail(rail, span, 0.42f, placements);
                AppendRail(rail, span, 0.90f, placements);

                Vector3 delta = span.Second - span.First;
                Vector3 horizontal = new Vector3(delta.x, 0f, delta.z);
                int divisions = Mathf.CeilToInt(horizontal.magnitude / .27f);
                for (int i = 1; i < divisions; i++)
                {
                    float t = (float)i / divisions;
                    Vector3 foot = Vector3.Lerp(span.First, span.Second, t);
                    float rise = Mathf.Lerp(span.FirstTopY, span.SecondTopY, t) - foot.y;
                    placements.Add(new RuntimeMeshPlacement(post, foot + Vector3.up * (.16f * rise),
                        Quaternion.identity, new Vector3(.21f, rise * .795f / 1.48f, .21f)));
                }
                float bottom = Mathf.Min(span.First.y, span.Second.y);
                float top = Mathf.Max(span.FirstTopY, span.SecondTopY);
                var collision = new GameObject($"Garden Fence Collision {index:00}");
                collision.transform.SetParent(root, false);
                collision.transform.localPosition = new Vector3(
                    (span.First.x + span.Second.x) * 0.5f,
                    (bottom + top) * 0.5f,
                    (span.First.z + span.Second.z) * 0.5f);
                collision.transform.localRotation =
                    Quaternion.FromToRotation(Vector3.right, horizontal.normalized);
                collision.AddComponent<BoxCollider>().size = new Vector3(
                    horizontal.magnitude, top - bottom,
                    CityChurchGroundPlan.FenceThickness);
            }

            RuntimePrimitiveFactory.CreateCombinedMeshes(
                "Garden Iron Fence", root, placements,
                new Color(0.16f, 0.17f, 0.15f), false);
        }

        private static void AppendPost(
            Mesh mesh,
            Vector3 ground,
            float topY,
            ISet<Vector3> used,
            ICollection<RuntimeMeshPlacement> placements)
        {
            if (used.Add(ground))
            {
                placements.Add(new RuntimeMeshPlacement(mesh, ground,
                    Quaternion.identity,
                    new Vector3(1f, (topY - ground.y) / 1.48f, 1f)));
            }
        }

        private static void AppendRail(
            Mesh mesh,
            CityChurchGroundFenceSpan span,
            float fraction,
            ICollection<RuntimeMeshPlacement> placements)
        {
            Vector3 first = span.First;
            first.y = Mathf.Lerp(first.y, span.FirstTopY, fraction);
            Vector3 second = span.Second;
            second.y = Mathf.Lerp(second.y, span.SecondTopY, fraction);
            Vector3 delta = second - first;
            Quaternion rotation = Quaternion.FromToRotation(
                Vector3.right, delta.normalized);
            placements.Add(new RuntimeMeshPlacement(mesh,
                (first + second) * 0.5f - rotation * Vector3.up * 0.06f,
                rotation, new Vector3(delta.magnitude, 1f, 1f)));
        }
    }
}
