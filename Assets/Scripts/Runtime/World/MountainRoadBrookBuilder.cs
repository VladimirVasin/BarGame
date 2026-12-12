using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace BarPromenade
{
    /// <summary>
    /// Draws the water either side of the road's culvert, and the pour out of
    /// the bore itself.
    ///
    /// Water follows the same centreline and channel depth as the terrain.
    /// </summary>
    internal static class MountainRoadBrookBuilder
    {
        public const string RootName = "Mountain Road Water";

        private const int WaterCrossSteps = 4;
        private const int BedCrossSteps = 8;

        /// <summary>Wet channel stone: the road's own layered rock, dark.
        /// </summary>
        private static readonly Color BedColor =
            new Color(0.300f, 0.302f, 0.296f, 1f);

        public static GameObject Build(
            Transform parent,
            MountainRoadPlan plan)
        {
            if (parent == null || plan == null)
            {
                return null;
            }

            MountainRoadBrookPlan brook = plan.Brook;
            var root = new GameObject(RootName);
            root.transform.SetParent(parent, false);

            // The material's flow bearing is the road's fall line, taken from
            // the two mouths the water actually runs between.
            Vector3 fall = brook.OutletMouth - brook.InletMouth;
            AlpineSpringWaterResources.ConfigureRoadBrookFlow(
                new Vector2(fall.x, fall.z));

            BuildReach(root.transform, "Culvert Inlet", brook.Inlet);
            BuildReach(root.transform, "Culvert Outlet", brook.Outlet);
            BuildBorePour(root.transform, brook);
            return root;
        }

        private static void BuildReach(
            Transform parent,
            string name,
            IReadOnlyList<MountainRoadBrookSample> samples)
        {
            if (samples == null || samples.Count < 2)
            {
                return;
            }

            var bedCentres = new List<Vector3>(samples.Count);
            var waterCentres = new List<Vector3>(samples.Count);
            var rights = new List<Vector3>(samples.Count);
            var waterHalfWidths = new List<float>(samples.Count);

            for (int index = 0; index < samples.Count; index++)
            {
                MountainRoadBrookSample sample = samples[index];
                waterCentres.Add(sample.Position);
                bedCentres.Add(
                    sample.Position - Vector3.up * sample.BedDepth);
                rights.Add(sample.Right);
                waterHalfWidths.Add(sample.HalfWidth);
            }

            // The bed first and always: the water shader composites against
            // `_CameraOpaqueTexture`, so a sheet over nothing samples sky.
            GameObject bed = CreateGroundRibbon(
                $"{name} Bed",
                parent,
                bedCentres,
                rights,
                waterHalfWidths,
                BedCrossSteps);
            MountainRoadSurfaceAppearance.Apply(
                bed.GetComponent<Renderer>(),
                MountainRoadSurfaceKind.LayeredStone,
                BedColor);

            Stopwatch waterTimer = Stopwatch.StartNew();
            GameObject water = CityWaterSurfaceFactory.CreateRibbonSurface(
                $"{name} Water",
                parent,
                waterCentres,
                rights,
                waterHalfWidths,
                WaterCrossSteps,
                AlpineSpringWaterResources.RoadBrookMaterial);
            double waterMs = waterTimer.Elapsed.TotalMilliseconds;
            ConfigureWaterRenderer(water);
            MeshFilter waterFilter = water == null
                ? null
                : water.GetComponent<MeshFilter>();
            MountainRoadWorldBuilder.ReportTerrainMesh(
                $"{name} Water",
                waterFilter == null ? null : waterFilter.sharedMesh,
                waterMs,
                0d);
        }

        private static void BuildBorePour(
            Transform parent,
            MountainRoadBrookPlan brook)
        {
            Vector3 flow = Vector3.ProjectOnPlane(brook.OutletMouth - brook.InletMouth, Vector3.up).normalized;
            Vector3 right = Vector3.Cross(Vector3.up, flow);
            Vector3 lip = brook.Bore - Vector3.up * (brook.BoreRadius * .66f);
            Vector3 impact = brook.Outlet[0].Position + flow * .36f;
            // A short free fall from the lower part of the pipe. Widen the
            // receiving ring along the current, keeping it within the bed.
            const int segments = 12;
            Create("Culvert Pour", 6, AlpineSpringWaterResources.FallMaterial, (t, x, z) =>
                lip + flow * (.34f * t - .085f + z * .068f) + right * (x * (.205f - .046f * t)) +
                Vector3.up * (.038f - (lip.y - impact.y + .065f) * t * t));
            Create("Culvert Splash", 3, AlpineSpringWaterResources.SplashMaterial, (t, x, z) =>
                impact + (right * (x * .32f) + flow * (z * .28f)) * (.32f + .68f * t) +
                Vector3.up * (.025f - .04f * Mathf.Abs(2f * t - 1f)));

            void Create(string name, int rows, Material material, System.Func<float, float, float, Vector3> point)
            {
                var vertices = new Vector3[rows * segments];
                var uv = new Vector2[vertices.Length];
                var triangles = new int[6 * (rows - 1) * segments];
                int cursor = 0;
                for (int row = 0; row < rows; row++)
                for (int i = 0; i < segments; i++)
                {
                    float angle = i * (2f * Mathf.PI / segments);
                    int j = row * segments + i, next = row * segments + (i + 1) % segments;
                    float t = row / (float)(rows - 1);
                    uv[j] = new Vector2(t, 0f);
                    vertices[j] = point(t, Mathf.Cos(angle), Mathf.Sin(angle));
                    if (row == 0) continue;
                    triangles[cursor++] = j - segments; triangles[cursor++] = next; triangles[cursor++] = j;
                    triangles[cursor++] = j - segments; triangles[cursor++] = next - segments; triangles[cursor++] = next;
                }
                var water = new GameObject(name);
                water.transform.SetParent(parent, false);
                var mesh = new Mesh { name = name, vertices = vertices, triangles = triangles, uv = uv };
                water.AddComponent<MeshFilter>().sharedMesh = mesh;
                water.AddComponent<RuntimeGeneratedMeshOwner>().Initialize(mesh);
                var renderer = water.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                var properties = new MaterialPropertyBlock();
                properties.SetFloat("_FollowAmbient", 1f);
                renderer.SetPropertyBlock(properties);
                ConfigureWaterRenderer(water);
            }
        }

        private static GameObject CreateGroundRibbon(
            string name,
            Transform parent,
            IReadOnlyList<Vector3> centres,
            IReadOnlyList<Vector3> rights,
            IReadOnlyList<float> halfWidths,
            int crossSteps)
        {
            int across = Mathf.Max(1, crossSteps) + 1;
            var vertices = new Vector3[centres.Count * across];
            var uvs = new Vector2[vertices.Length];
            var triangles = new int[(centres.Count - 1) * (across - 1) * 6];

            Stopwatch meshTimer = Stopwatch.StartNew();
            for (int index = 0; index < centres.Count; index++)
            {
                Vector3 right = rights[index];
                right.y = 0f;
                right = right.sqrMagnitude <= 0.000001f
                    ? Vector3.right
                    : right.normalized;
                for (int step = 0; step < across; step++)
                {
                    int band = Mathf.Abs(step - across / 2);
                    float width = halfWidths[index];
                    float radius = band == 0 ? 0f : band == 1 ? width * .8f :
                        band == 2 ? width + .04f : band == 3 ? width + .24f : width + .78f;
                    float rise = band == 0 ? 0f : band == 1 ? .025f :
                        band == 2 ? .126f : band == 3 ? .173f : -.54f;
                    Vector3 point = centres[index] + right * (step < across / 2 ? -radius : radius) + Vector3.up * rise;
                    int vertex = index * across + step;
                    vertices[vertex] = point;
                    uvs[vertex] = new Vector2(point.x, point.z);
                }
            }

            int triangle = 0;
            for (int index = 0; index < centres.Count - 1; index++)
            {
                for (int step = 0; step < across - 1; step++)
                {
                    int here = index * across + step;
                    int ahead = here + across;
                    triangles[triangle++] = here;
                    triangles[triangle++] = ahead;
                    triangles[triangle++] = here + 1;
                    triangles[triangle++] = here + 1;
                    triangles[triangle++] = ahead;
                    triangles[triangle++] = ahead + 1;
                }
            }

            var mesh = new Mesh
            {
                name = $"{name} Mesh",
                hideFlags = HideFlags.HideAndDontSave
            };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            MountainRoadWorldBuilder.ReportTerrainMesh(
                name,
                mesh,
                meshTimer.Elapsed.TotalMilliseconds,
                0d);

            var host = new GameObject(name);
            host.transform.SetParent(parent, false);
            host.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer renderer = host.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = RuntimePrimitiveFactory.DefaultMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = true;
            host.AddComponent<RuntimeGeneratedMeshOwner>().Initialize(mesh);

            // No collider: the road's terrain already carries collision, and
            // a second surface a few centimetres over it is only something
            // for the hero to graze - and a graze reads back as a crawl.
            return host;
        }

        private static void ConfigureWaterRenderer(GameObject instance)
        {
            if (instance == null)
            {
                return;
            }

            var renderer = instance.GetComponent<Renderer>();
            if (renderer == null)
            {
                return;
            }

            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }
    }
}
