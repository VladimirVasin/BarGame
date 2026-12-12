using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace BarPromenade
{
    public sealed class MountainRoadTerrainMeshes
    {
        internal MountainRoadTerrainMeshes(
            Mesh soil,
            Mesh snow,
            int columns,
            int rows,
            double sampleMs,
            double splitMs,
            double normalsMs,
            double soilMeshMs,
            double snowMeshMs)
        {
            Soil = soil;
            Snow = snow;
            Columns = columns;
            Rows = rows;
            SampleMs = sampleMs;
            SplitMs = splitMs;
            NormalsMs = normalsMs;
            SoilMeshMs = soilMeshMs;
            SnowMeshMs = snowMeshMs;
        }

        public Mesh Soil { get; }
        public Mesh Snow { get; }

        /// <summary>Grid cells along X and Z. The two meshes are cut from
        /// this one grid, so the count belongs to the pair.</summary>
        internal int Columns { get; }

        internal int Rows { get; }

        /// <summary>
        /// Where the factory's time went, kept on the result so the world
        /// builder can put it on the log row beside the collider cost it
        /// alone can measure. The first three are shared by both meshes -
        /// one vertex grid, one triangle split, one normal pass - and the
        /// last two are each mesh's own upload.
        /// </summary>
        internal double SampleMs { get; }

        internal double SplitMs { get; }

        internal double NormalsMs { get; }

        internal double SoilMeshMs { get; }

        internal double SnowMeshMs { get; }
    }

    public static class MountainRoadTerrainMeshFactory
    {
        public const float GridSpacing = 1.6f;

        /// <summary>
        /// Soil and snow are cut out of one vertex grid and therefore share
        /// one UV array, so the two recipes must agree on the pitch. Both
        /// are read from the packaged contract rather than restated here.
        /// </summary>
        public static float MetersPerTile
        {
            get
            {
                float soil = MountainRoadSurfaceAppearance.GetRecipe(
                    MountainRoadSurfaceKind.ForestFloor).MetersPerTile;
                float snow = MountainRoadSurfaceAppearance.GetRecipe(
                    MountainRoadSurfaceKind.WindSnow).MetersPerTile;
                if (!Mathf.Approximately(soil, snow))
                {
                    throw new InvalidOperationException(
                        "The mountain forest floor and wind snow share one " +
                        "vertex grid, so their sheets must share one metre " +
                        $"pitch; got {soil} and {snow}.");
                }

                return soil;
            }
        }

        public static MountainRoadTerrainMeshes Create(MountainRoadPlan plan)
        {
            if (plan == null)
            {
                throw new ArgumentNullException(nameof(plan));
            }

            MountainRoadValidator.ValidateOrThrow(plan);
            float tile = MetersPerTile;
            Rect bounds = plan.TerrainBoundsXZ;
            int xSteps = Mathf.CeilToInt(bounds.width / GridSpacing);
            int zSteps = Mathf.CeilToInt(bounds.height / GridSpacing);
            float xPitch = bounds.width / xSteps;
            float zPitch = bounds.height / zSteps;
            var vertices = new List<Vector3>((xSteps + 1) * (zSteps + 1));
            var uvs = new List<Vector2>(vertices.Capacity);

            // Timed in stages because the sampler is pure arithmetic per
            // vertex and the upload is Unity's: a slow terrain has to say
            // which of the two it is before anyone tunes either.
            Stopwatch stageTimer = Stopwatch.StartNew();
            for (int z = 0; z <= zSteps; z++)
            {
                float worldZ = Mathf.Lerp(bounds.yMin, bounds.yMax, z / (float)zSteps);
                for (int x = 0; x <= xSteps; x++)
                {
                    float worldX = Mathf.Lerp(bounds.xMin, bounds.xMax, x / (float)xSteps);
                    float y = MountainRoadTerrainSampler.SampleHeight(
                        plan.Route,
                        plan.Plateau,
                        new Vector2(worldX, worldZ));
                    y = LowerBelowTunnel(plan.Tunnel, new Vector2(worldX, worldZ), y);
                    vertices.Add(new Vector3(worldX, y, worldZ));
                    uvs.Add(new Vector2(worldX / tile, worldZ / tile));
                }
            }

            // Only visit grid cells alongside this short reach. The player,
            // the two terrain materials and the road still share one grid.
            CutChannel(plan.Brook.Inlet);
            CutChannel(plan.Brook.Outlet);
            void CutChannel(IReadOnlyList<MountainRoadBrookSample> samples)
            {
                // Apply each vertex once using its nearest cross-section. Taking the
                // minimum over several segments cuts a trench beneath descending banks.
                var targets = new Dictionary<int, (float distance, float y)>();
                for (int i = 1; i < samples.Count; i++)
                {
                    Vector3 a = samples[i - 1].Position, b = samples[i].Position;
                    Vector2 line = new Vector2(b.x - a.x, b.z - a.z);
                    float padding = samples[i].HalfWidth + GridSpacing * 1.8f;
                    int x0 = Mathf.Max(0, Mathf.FloorToInt((Mathf.Min(a.x, b.x) - padding - bounds.xMin) / xPitch));
                    int x1 = Mathf.Min(xSteps, Mathf.CeilToInt((Mathf.Max(a.x, b.x) + padding - bounds.xMin) / xPitch));
                    int z0 = Mathf.Max(0, Mathf.FloorToInt((Mathf.Min(a.z, b.z) - padding - bounds.yMin) / zPitch));
                    int z1 = Mathf.Min(zSteps, Mathf.CeilToInt((Mathf.Max(a.z, b.z) + padding - bounds.yMin) / zPitch));
                    for (int z = z0; z <= z1; z++)
                    for (int x = x0; x <= x1; x++)
                    {
                        int vertex = z * (xSteps + 1) + x;
                        Vector3 p = vertices[vertex];
                        var point = new Vector2(p.x - a.x, p.z - a.z);
                        float t = Mathf.Clamp01(Vector2.Dot(point, line) / Mathf.Max(.0001f, line.sqrMagnitude));
                        float distance = (point - line * t).magnitude;
                        if (distance >= padding) continue;
                        if (targets.TryGetValue(vertex, out var old) && old.distance <= distance) continue;
                        targets[vertex] = (distance, Mathf.Lerp(a.y, b.y, t) - samples[i].BedDepth - .105f);
                    }
                }
                foreach (var pair in targets)
                {
                    Vector3 p = vertices[pair.Key];
                    MountainRoadTerrainSampler.FindClosest(plan.Route, new Vector2(p.x, p.z),
                        out float road, out _, out _, out float halfWidth);
                    if (road <= halfWidth + .35f) continue;
                    float weight = Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(1.85f, 3.4f, pair.Value.distance));
                    float graded = Mathf.Lerp(p.y, pair.Value.y, weight);
                    p.y = graded > p.y ? LowerBelowTunnel(plan.Tunnel, new Vector2(p.x, p.z), graded) : graded;
                    vertices[pair.Key] = p;
                }
            }

            double sampleMs = stageTimer.Elapsed.TotalMilliseconds;
            stageTimer.Restart();
            var soilTriangles = new List<int>(xSteps * zSteps * 6);
            var snowTriangles = new List<int>(xSteps * zSteps);
            int row = xSteps + 1;
            for (int z = 0; z < zSteps; z++)
            {
                for (int x = 0; x < xSteps; x++)
                {
                    int a = z * row + x;
                    int b = a + 1;
                    int c = a + row;
                    int d = c + 1;
                    Vector3 center =
                        (vertices[a] + vertices[b] + vertices[c] + vertices[d]) *
                        0.25f;
                    IList<int> target = IsSnowCell(plan, center)
                        ? snowTriangles
                        : soilTriangles;
                    target.Add(a);
                    target.Add(c);
                    target.Add(b);
                    target.Add(b);
                    target.Add(c);
                    target.Add(d);
                }
            }

            // Soil and snow are two cuts of one surface, so their normals
            // are averaged once over BOTH triangle sets. Letting each mesh
            // recalculate its own would give the vertices along the snow
            // line two different normals for the same ground and light the
            // boundary as a seam that is not there.
            double splitMs = stageTimer.Elapsed.TotalMilliseconds;
            stageTimer.Restart();
            List<Vector3> normals = CreateSharedNormals(
                vertices,
                soilTriangles,
                snowTriangles);
            Color[] snowControls = CreateSnowControls(vertices.Count, row, soilTriangles, snowTriangles);
            double normalsMs = stageTimer.Elapsed.TotalMilliseconds;
            stageTimer.Restart();
            Mesh soil = CreateMesh(
                "Mountain Road Soil",
                vertices,
                uvs,
                normals,
                soilTriangles,
                null);
            double soilMeshMs = stageTimer.Elapsed.TotalMilliseconds;
            stageTimer.Restart();
            Mesh snow = CreateMesh(
                "Mountain Road Snow",
                vertices,
                uvs,
                normals,
                snowTriangles,
                snowControls);
            double snowMeshMs = stageTimer.Elapsed.TotalMilliseconds;
            return new MountainRoadTerrainMeshes(
                soil,
                snow,
                xSteps,
                zSteps,
                sampleMs,
                splitMs,
                normalsMs,
                soilMeshMs,
                snowMeshMs);
        }

        private static float LowerBelowTunnel(MountainRoadTunnelDescriptor tunnel,
            Vector2 point, float terrainY)
        {
            // The visual continuation is not new walkable space. Lower only
            // terrain that would otherwise pierce its floor. A full grid-cell
            // diagonal of padding also protects triangles between sampled vertices.
            float halfWidth = tunnel.OpeningWidth * 0.5f + GridSpacing * 1.5f;
            foreach (CityMountainTunnelSegmentDescriptor segment in tunnel.Segments)
            {
                Vector2 start = new Vector2(segment.Start.x, segment.Start.z);
                Vector2 end = new Vector2(segment.End.x, segment.End.z);
                Vector2 delta = end - start;
                float t = Mathf.Clamp01(Vector2.Dot(point - start, delta) / delta.sqrMagnitude);
                if ((point - Vector2.Lerp(start, end, t)).sqrMagnitude <= halfWidth * halfWidth)
                    return Mathf.Min(terrainY, tunnel.PortalGroundCenter.y -
                        MountainRoadTerrainSampler.RoadBedClearance);
            }
            return terrainY;
        }

        private static List<Vector3> CreateSharedNormals(
            List<Vector3> vertices,
            List<int> soilTriangles,
            List<int> snowTriangles)
        {
            var normals = new List<Vector3>(vertices.Count);
            for (int index = 0; index < vertices.Count; index++)
            {
                normals.Add(Vector3.zero);
            }

            AccumulateFaceNormals(vertices, soilTriangles, normals);
            AccumulateFaceNormals(vertices, snowTriangles, normals);
            for (int index = 0; index < normals.Count; index++)
            {
                Vector3 normal = normals[index];
                normals[index] = normal.sqrMagnitude > 1e-12f
                    ? normal.normalized
                    : Vector3.up;
            }

            return normals;
        }

        private static void AccumulateFaceNormals(
            List<Vector3> vertices,
            List<int> triangles,
            List<Vector3> normals)
        {
            for (int index = 0; index + 2 < triangles.Count; index += 3)
            {
                int a = triangles[index];
                int b = triangles[index + 1];
                int c = triangles[index + 2];

                // Unweighted cross products, so a vertex takes the area-
                // weighted average Unity's own RecalculateNormals produces.
                Vector3 face = Vector3.Cross(
                    vertices[b] - vertices[a],
                    vertices[c] - vertices[a]);
                normals[a] += face;
                normals[b] += face;
                normals[c] += face;
            }
        }

        private static bool IsSnowCell(
            MountainRoadPlan plan,
            Vector3 center)
        {
            float snowLine = plan.Route.Start.y +
                             plan.Route.ElevationGain * 0.72f;
            float horizontalProgress = Mathf.InverseLerp(
                plan.Route.Start.x,
                plan.Route.End.x,
                center.x);
            if (center.y < snowLine - 0.3f || horizontalProgress < 0.62f)
            {
                return false;
            }

            float brokenEdge = Mathf.Sin(center.x * 0.67f) +
                               Mathf.Cos(center.z * 0.49f);
            return center.y + brokenEdge * 0.32f > snowLine;
        }

        /// <summary>The classifier still owns the two collision meshes. Fade
        /// only the snow's material inward from their exact shared vertices,
        /// so both renderers meet as soil with the same UVs and normals.</summary>
        private static Color[] CreateSnowControls(int vertexCount, int row,
            List<int> soilTriangles, List<int> snowTriangles)
        {
            var soil = new bool[vertexCount];
            var snow = new bool[vertexCount];
            foreach (int vertex in soilTriangles) soil[vertex] = true;
            foreach (int vertex in snowTriangles) snow[vertex] = true;
            var distance = new byte[vertexCount];
            var frontier = new Queue<int>();
            for (int vertex = 0; vertex < vertexCount; vertex++)
            {
                distance[vertex] = byte.MaxValue;
                if (!soil[vertex] || !snow[vertex]) continue;
                distance[vertex] = 0;
                frontier.Enqueue(vertex);
            }
            const byte transitionCells = 3;
            while (frontier.Count > 0)
            {
                int vertex = frontier.Dequeue();
                if (distance[vertex] >= transitionCells) continue;
                if (vertex % row > 0) Visit(vertex - 1, vertex);
                if (vertex % row < row - 1) Visit(vertex + 1, vertex);
                if (vertex >= row) Visit(vertex - row, vertex);
                if (vertex + row < vertexCount) Visit(vertex + row, vertex);
            }
            var controls = new Color[vertexCount];
            for (int vertex = 0; vertex < vertexCount; vertex++)
                controls[vertex] = new Color(0f, 1f - Mathf.SmoothStep(0f, 1f,
                    Mathf.Clamp01(distance[vertex] / (float)transitionCells)), 0f, 1f);
            return controls;

            void Visit(int next, int from)
            {
                if (!snow[next] || distance[next] != byte.MaxValue) return;
                distance[next] = (byte)(distance[from] + 1);
                frontier.Enqueue(next);
            }
        }

        private static Mesh CreateMesh(
            string name,
            List<Vector3> vertices,
            List<Vector2> uvs,
            List<Vector3> normals,
            List<int> triangles,
            Color[] controls)
        {
            var mesh = new Mesh
            {
                name = name,
                hideFlags = HideFlags.HideAndDontSave
            };
            if (vertices.Count > ushort.MaxValue)
            {
                mesh.indexFormat = IndexFormat.UInt32;
            }

            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            mesh.SetNormals(normals);
            if (controls != null) mesh.SetColors(controls);
            mesh.SetTriangles(triangles, 0, true);
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
