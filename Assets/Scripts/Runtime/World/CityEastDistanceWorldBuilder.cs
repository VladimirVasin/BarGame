using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace BarPromenade
{
    /// <summary>
    /// Passive, authored mainland panorama. The imported metre geometry keeps
    /// its true angles while the shader brings depth inside City's far clip.
    /// Neither the road nor the distant city is a gameplay area.
    /// </summary>
    public static class CityEastDistanceWorldBuilder
    {
        public const string ResourcePath = "City/EastExit/CityEastDistance3D";
        public const string ObjectName = "Distant Mainland Road and City";
        public const float DepthBandMeters = .20f;
        public const float CheckpointCityFullDistance = 14f;
        public const float CheckpointCityHiddenDistance = 26f;

        private static readonly int CheckpointViewId = Shader.PropertyToID("_CheckpointView");

        private static readonly string[] Roles =
        {
            "DistanceLand", "DistanceShoulder", "DistanceRoad",
            "DistanceCity", "DistanceWindows", "DistanceGlow",
            "DistanceRock", "DistanceVegetation", "DistanceTrafficBody",
            "DistanceTrafficGlass", "DistanceTrafficHead", "DistanceTrafficTail",
            "DistanceLampBody", "DistanceLampLens", "DistanceLampHalo", "DistanceLampPool"
        };
        private static readonly Color[] Colours =
        {
            new Color(.20f, .235f, .20f), new Color(.29f, .28f, .24f),
            new Color(.075f, .085f, .085f), new Color(.095f, .12f, .12f),
            new Color(1.02f, .65f, .32f), new Color(.92f, .62f, .32f),
            new Color(.25f, .27f, .24f), new Color(.16f, .21f, .16f),
            new Color(.10f, .125f, .115f), new Color(.19f, .24f, .235f),
            new Color(1.4f, 1.18f, .77f), new Color(.85f, .16f, .075f),
            new Color(.085f, .095f, .12f), new Color(3.2f, 1.65f, .45f),
            new Color(2.2f, 1.25f, .42f), new Color(.75f, .51f, .25f)
        };
        // Opaque panorama surfaces share compressed depth. Only the soft glow
        // is blended afterwards; the road can no longer paint through a ridge.
        private static readonly int[] Queues = { 2820, 2821, 2822, 2820, 2823, 2825,
            2820, 2820, 2823, 2824, 2824, 2824, 2823, 2824, 2825, 2824 };
        private static Material[] sharedMaterials;
        private static Material[] villageMaterials;

        public static GameObject Build(Transform parent, CityEastExitPlan plan)
        {
            if (parent == null) throw new ArgumentNullException(nameof(parent));
            if (plan == null) throw new ArgumentNullException(nameof(plan));
            if (!plan.IsEnabled) return null;
            GameObject source = Resources.Load<GameObject>(ResourcePath);
            if (source == null)
                throw new InvalidOperationException("Missing authored mainland panorama: " + ResourcePath);
            GameObject instance = UnityEngine.Object.Instantiate(source, parent, false);
            instance.name = ObjectName;
            instance.transform.SetPositionAndRotation(plan.RoadEnd, source.transform.rotation);
            // Preserve the imported FBX root scale. Changing it to one would
            // reduce both road and city to one hundredth of their dimensions.
            int[] roleCounts = new int[Roles.Length];
            var hillView = new MaterialPropertyBlock();
            var checkpointView = new MaterialPropertyBlock();
            hillView.SetFloat("_YardEdge", plan.YardBounds.xMax);
            // The checkpoint valley's broad lateral flanks overhang the low beach
            // and the cemetery drainage. Both have their own physical ground.
            float yardEdge = plan.NorthYardBounds.yMax;
            var valleyView = new Vector4(yardEdge - 24f, yardEdge - 7f, 0f, 0f);
            foreach (var route in CityHillsideStreetPlan.ForLayout(plan.Layout).Routes)
            {
                Rect land = CityHillsideNeighborhoodPlan.TerrainBounds(route);
                if (route.Bank == CityTerraceTransportBank.East)
                {
                    valleyView.z = land.yMax + 23f;
                    valleyView.w = valleyView.z + 16f;
                }
                // Source valley geometry is authored from the original city bowl.
                // Its lateral cut edge would be exposed from the new southern streets.
                int id = route.Bank == CityTerraceTransportBank.East
                    ? Shader.PropertyToID("_EastHillView") : Shader.PropertyToID("_WestHillView");
                var zone = new Vector4(land.xMin, land.xMax, land.yMax, 12f);
                hillView.SetVector(id, zone);
                checkpointView.SetVector(id, zone);
            }
            int valleyViewId = Shader.PropertyToID("_ValleyViewZ");
            hillView.SetVector(valleyViewId, valleyView);
            checkpointView.SetVector(valleyViewId, valleyView);
            var quarter = CityHillsideQuarterPlan.ForLayout(plan.Layout);
            if (quarter.Links.Count > 0)
            {
                // Overlap the two side masks so the distant valley cannot flash at the seams.
                Rect shared = quarter.TerrainBounds;
                var zone = new Vector4(shared.xMin - 24f, shared.xMax + 24f, shared.yMax, 12f);
                int id = Shader.PropertyToID("_QuarterView");
                hillView.SetVector(id, zone);
                checkpointView.SetVector(id, zone);
            }
            checkpointView.SetVector("_WallView", new Vector4(plan.YardBounds.yMin,
                plan.NorthYardBounds.yMax, 16f, 28f));
            SetViewpoint(checkpointView, plan.CheckpointPosition, CheckpointCityFullDistance, CheckpointCityHiddenDistance);
            foreach (MeshRenderer renderer in instance.GetComponentsInChildren<MeshRenderer>(true))
            {
                int role = RoleOf(renderer.name);
                if (role < 0)
                    throw new InvalidOperationException("Unknown mainland mesh role: " + renderer.name);
                roleCounts[role]++;
                ConfigureRenderer(renderer, MaterialFor(role));
                // Only the skyline, its windows and glow belong to this local
                // sightline. Per-renderer data leaves the shared village
                // profile and any other generated City's anchor untouched.
                renderer.SetPropertyBlock(role >= 3 && role <= 5 ? checkpointView : hillView);
            }
            for (int i = 0; i < roleCounts.Length; i++)
                if (roleCounts[i] == 0)
                    throw new InvalidOperationException("Missing mainland mesh role: " + Roles[i]);
            if (instance.GetComponentsInChildren<Collider>(true).Length != 0 ||
                instance.GetComponentsInChildren<Light>(true).Length != 0 ||
                instance.GetComponentsInChildren<AudioSource>(true).Length != 0)
                throw new InvalidOperationException("The mainland panorama must remain passive.");
            instance.AddComponent<CityEastDistanceTraffic>().Initialize(plan.RoadEnd, plan.Layout.Seed);
            return instance;
        }

        internal static void SetViewpoint(MaterialPropertyBlock properties, Vector3 point, float full, float hidden)
        {
            properties.SetVector(CheckpointViewId, new Vector4(point.x, point.z, full, hidden));
            properties.SetFloat("_ViewpointEyeY", point.y + 1.6f);
        }

        internal static int RoleOf(string meshName)
        {
            for (int i = 0; i < Roles.Length; i++)
                if (meshName.StartsWith(Roles[i], StringComparison.Ordinal)) return i;
            return -1;
        }

        internal static void ConfigureRenderer(MeshRenderer renderer, Material material)
        {
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            // Shader-displaced distant geometry must not be culled by its
            // unprojected source bounds. This is a renderer override, not
            // a mutation or clone of the shared imported mesh asset.
            if (material.GetFloat("_DepthBandMeters") <= 0f) return;
            float units = Mathf.Max(.0001f, renderer.transform.lossyScale.x);
            renderer.localBounds = new Bounds(Vector3.zero, Vector3.one * (50000f / units));
        }

        internal static Material MaterialFor(int role, bool village = false)
        {
            if (village)
            {
                if (villageMaterials == null) villageMaterials = new Material[Roles.Length];
            }
            else if (sharedMaterials == null) sharedMaterials = new Material[Roles.Length];
            Material[] materials = village ? villageMaterials : sharedMaterials;
            if (materials[role] != null) return materials[role];
            Shader shader = Resources.Load<Shader>("Shaders/CityEastDistance");
            if (shader == null || !shader.isSupported)
                throw new InvalidOperationException("Missing or unsupported mainland distance shader.");
            bool skyline = role >= 3 && role <= 5;
            var material = new Material(shader)
            {
                name = (village ? "Village Distance " : "East Distance ") + Roles[role] + " (Shared)",
                hideFlags = HideFlags.HideAndDontSave,
                enableInstancing = true,
                renderQueue = Queues[role]
            };
            material.SetColor("_HazeColor", village
                ? RuntimeSceneSetup.AlpineVillageFogColor : RuntimeSceneSetup.CityFogColor);
            material.SetColor("_Tint", Colours[role]);
            material.SetFloat("_Role", role);
            material.SetFloat("_DepthBandMeters", village || skyline ? DepthBandMeters : 0f);
            material.SetFloat("_StreetSkyline", !village && skyline ? 1f : 0f);
            material.SetFloat("_DepthWrite", role == 5 || role >= 14 ? 0f : 1f);
            material.SetVector("_ViewDirection", Vector3.right);
            material.SetFloat("_Visibility", 1f);
            material.SetTexture("_RockMap", Resources.Load<Texture2D>(
                CityMountainSurfaceAppearance.RockTextureResourcePath));
            material.SetTexture("_RoadMap", CityExteriorAppearance.RoadTexture);
            materials[role] = material;
            return material;
        }

        internal static void SetVillageVisibility(Color hazeColor, float visibility)
        {
            if (villageMaterials == null) return;
            foreach (Material material in villageMaterials)
            {
                if (material == null) continue;
                material.SetColor("_HazeColor", hazeColor);
                material.SetFloat("_Visibility", visibility);
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            DestroyMaterials(sharedMaterials);
            DestroyMaterials(villageMaterials);
            sharedMaterials = null;
            villageMaterials = null;
        }

        private static void DestroyMaterials(Material[] materials)
        {
            if (materials == null) return;
            foreach (Material material in materials)
                if (material != null) UnityEngine.Object.Destroy(material);
        }
    }
}
