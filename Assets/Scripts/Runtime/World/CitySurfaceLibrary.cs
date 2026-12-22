using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace BarPromenade
{
    /// <summary>City-owned maps bound after semantic construction, including consolidated indexed ground slots.</summary>
    internal static class CitySurfaceLibrary
    {
        internal const string ManifestResourcePath = "City/Surfaces/CitySurfaceTextures";
        internal const string ShaderName = "Bar Promenade/City Surface";
        internal const string FoliageShaderName = "Bar Promenade/City Surface Foliage";
        internal const long MaximumTextureBytesBudget = 224L * 1024L * 1024L;
        private const int MaximumSheets = 512, MaximumSharedMaterials = 512, MaximumSceneBindings = 131072;
        private static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
        private static readonly int ResponseId = Shader.PropertyToID("_SceneMaterialResponse");
        private static readonly int GroundResponseId = Shader.PropertyToID("_GroundResponse");
        private static readonly int PavingMetresId = Shader.PropertyToID("_GroundPavingMetres");
        private static readonly int SidewalkMetresId = Shader.PropertyToID("_GroundSidewalkMetres");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int TransformId = Shader.PropertyToID("_BaseMap_ST");
        private static readonly int ResponseStrengthId = Shader.PropertyToID("_SceneResponseStrength");
        private static readonly int NormalStrengthId = Shader.PropertyToID("_SceneNormalStrength");
        internal static readonly int DirectionalId = Shader.PropertyToID("_ClearCoatMask");
        internal static readonly int ContactId = Shader.PropertyToID("_ClearCoatSmoothness");
        private static readonly Dictionary<string, Texture2D> textures = new Dictionary<string, Texture2D>(StringComparer.Ordinal);
        private static readonly Dictionary<string, List<CitySurfaceSheet>> sourceNames = new Dictionary<string, List<CitySurfaceSheet>>(StringComparer.Ordinal);
        private static readonly Dictionary<string, CitySurfaceSheet> uniqueBarNames = new Dictionary<string, CitySurfaceSheet>(StringComparer.Ordinal);
        private static readonly Dictionary<Texture, CitySurfaceSheet> resolvedSources = new Dictionary<Texture, CitySurfaceSheet>();
        private static readonly Dictionary<(Material, CitySurfaceSheet, bool, int), Material> materials = new();
        private static readonly Dictionary<Material, Material> surfaceOwners = new();
        private static readonly Dictionary<(Material, float, float), Material> metalVariants = new();
        private static readonly MaterialPropertyBlock properties = new MaterialPropertyBlock();
        private static readonly MaterialPropertyBlock indexed = new MaterialPropertyBlock();
        private static CitySurfaceManifest manifest;

        internal static int SharedMaterialCount => materials.Count + metalVariants.Count + (CityFacadeTiles.Material ? 1 : 0);

        internal static bool RegisterFacadeMaterial(Material shared)
        {
            if (SharedMaterialCount >= MaximumSharedMaterials) return false;
            surfaceOwners.Add(shared, shared);
            return true;
        }

        internal static void ReleaseFacadeMaterial(Material shared)
        {
            using var pooled = UnityEngine.Pool.ListPool<(Material, float, float)>.Get(out var removed);
            foreach (var entry in metalVariants)
                if (entry.Key.Item1 == shared) removed.Add(entry.Key);
            foreach (var key in removed)
            {
                Material variant = metalVariants[key];
                surfaceOwners.Remove(variant);
                metalVariants.Remove(key);
                UnityEngine.Rendering.CoreUtils.Destroy(variant);
            }
            surfaceOwners.Remove(shared);
        }
        internal static CitySurfaceManifest Manifest
        {
            get
            {
                if (manifest != null) return manifest;
                TextAsset asset = Resources.Load<TextAsset>(ManifestResourcePath);
                if (asset == null) throw new InvalidOperationException("Missing City surface manifest.");
                manifest = ParseManifestOrThrow(asset.text);
                foreach (CitySurfaceSheet sheet in manifest.sheets)
                {
                    if (sheet.unique_uv)
                    {
                        foreach (string name in sheet.renderer_names) uniqueBarNames.Add(name, sheet);
                        continue;
                    }
                    string nameKey = !string.IsNullOrEmpty(sheet.source_name) ? sheet.source_name : ResourceName(sheet.source);
                    if (!sourceNames.TryGetValue(nameKey, out List<CitySurfaceSheet> candidates))
                        sourceNames.Add(nameKey, candidates = new List<CitySurfaceSheet>(1));
                    candidates.Add(sheet);
                }
                return manifest;
            }
        }

        internal static CitySurfaceManifest ParseManifestOrThrow(string json)
        {
            CitySurfaceManifest value = JsonUtility.FromJson<CitySurfaceManifest>(json);
            if (value == null || value.design_id != "city_material_surfaces_v1" || value.generator_version != "1.0.0" ||
                value.gpu_budget_bytes <= 0 || value.gpu_budget_bytes > MaximumTextureBytesBudget ||
                value.estimated_gpu_bytes <= 0 || value.estimated_gpu_bytes > value.gpu_budget_bytes ||
                value.sheets == null || value.sheets.Length == 0 || value.sheets.Length > MaximumSheets)
                throw new InvalidOperationException("Invalid City surface manifest or texture budget.");
            var families = new HashSet<string>(StringComparer.Ordinal);
            var sources = new HashSet<string>(StringComparer.Ordinal);
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (CitySurfaceSheet sheet in value.sheets)
            {
                if (sheet == null || string.IsNullOrEmpty(sheet.family) || !families.Add(sheet.family) ||
                    !IsCityResource(sheet.albedo) || !IsCityResource(sheet.response) ||
                    sheet.size <= 0 || sheet.response_size <= 0 || sheet.mean_linear_luminance <= 0f)
                    throw new InvalidOperationException("Invalid City surface sheet.");
                if (!string.IsNullOrEmpty(sheet.ground_response) && !IsCityResource(sheet.ground_response))
                    throw new InvalidOperationException("City ground response must remain scene-owned.");
                if (sheet.unique_uv)
                {
                    if (sheet.renderer_names == null || sheet.renderer_names.Length == 0)
                        throw new InvalidOperationException("A unique City sheet needs explicit facade source names.");
                    foreach (string name in sheet.renderer_names)
                        if (string.IsNullOrEmpty(name) || !names.Add(name)) throw new InvalidOperationException("Duplicate unique City facade source name.");
                }
                else if ((string.IsNullOrEmpty(sheet.source) && string.IsNullOrEmpty(sheet.source_name)) ||
                    !sources.Add(!string.IsNullOrEmpty(sheet.source) ? sheet.source : "name:" + sheet.source_name))
                    throw new InvalidOperationException("Each City surface source must have one binding.");
            }
            return value;
        }

        private static bool IsCityResource(string path) => !string.IsNullOrEmpty(path) &&
            path.StartsWith("City/Surfaces/", StringComparison.Ordinal) && path.IndexOf("..", StringComparison.Ordinal) < 0;
        private static string ResourceName(string path) => path.Substring(path.LastIndexOf('/') + 1);

        internal static int ApplyHierarchy(Transform root)
        {
            int bound = 0;
            RuntimeComposition.RunSynchronously(ApplyHierarchySteps(root, false, value => bound = value));
            return bound;
        }

        internal static IEnumerator ApplyHierarchySteps(Transform root, bool incremental, Action<int> completed = null)
        {
            if (root == null) throw new ArgumentNullException(nameof(root));
            _ = Manifest;
            int bound = 0, processed = 0;
            var slots = new List<Material>(8);
            foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                if (incremental && ++processed % 128 == 0)
                    yield return new CompositionStep("district_surface_bindings", .98f);
                if (renderer is not MeshRenderer || renderer.GetComponentInParent<Animator>(true) != null ||
                    renderer.GetComponentInParent<VillageResidentPresentation>(true) != null ||
                    renderer.GetComponentInParent<PlayerMotor>(true) != null) continue;
                bound += ApplyRenderer(renderer, slots);
                if (bound > MaximumSceneBindings) throw new InvalidOperationException("City surface binding budget exceeded.");
            }
            CityCourtyardLod.Build(root);
            completed?.Invoke(bound);
        }

        internal static int ApplyRenderer(Renderer renderer)
        {
            if (renderer == null) return 0;
            using var pooled = UnityEngine.Pool.ListPool<Material>.Get(out var slots);
            return ApplyRenderer(renderer, slots);
        }

        private static int ApplyRenderer(Renderer renderer, List<Material> slots)
        {
            _ = Manifest;
            int bound = 0;
            renderer.GetSharedMaterials(slots);
            bool changedMaterials = false;
            for (int slot = 0; slot < slots.Count; slot++)
            {
                Material original = slots[slot];
                if (!CanBind(original, out bool ground, out bool foliage)) continue;
                indexed.Clear(); renderer.GetPropertyBlock(indexed, slot);
                bool hasIndex = !indexed.isEmpty;
                properties.Clear(); renderer.GetPropertyBlock(properties);
                Texture texture = hasIndex && indexed.HasProperty(BaseMapId) ? indexed.GetTexture(BaseMapId) :
                    properties.HasProperty(BaseMapId) ? properties.GetTexture(BaseMapId) : original.GetTexture(BaseMapId);
                if (!TryResolve(texture, out CitySurfaceSheet sheet) || !IsSourceScope(renderer, original, sheet)) continue;
                if (ground && string.IsNullOrEmpty(sheet.ground_response))
                    throw new InvalidOperationException("Missing packed ground response for City source: " + sheet.source);
                // No per-object data to preserve. The exact source material retains
                // its tint, UV transform, keywords, pass settings and smoothness.
                // Indexed ground, wind and genuinely individual finishes stay local.
                if (renderer is MeshRenderer && !ground && !foliage && slots.Count == 1 &&
                    !hasIndex && properties.isEmpty)
                {
                    slots[slot] = GetShared(original, false, sheet: sheet);
                    changedMaterials = true;
                    bound++;
                    continue;
                }
                int materialIndex = slots.Count == 1 && !hasIndex ? -1 : slot;
                if (hasIndex) renderer.GetPropertyBlock(properties, slot);
                // An indexed block has precedence over the renderer block. A new indexed block starts with
                // the complete existing renderer block, retaining tint, wetness, wind and road-mask values.
                BindMaps(properties, sheet, ground);
                GroundSurfaceAppearance.WriteProperties(renderer, properties, materialIndex);
                if (!ground) { slots[slot] = GetShared(original, foliage); changedMaterials = true; }
                bound++;
            }
            if (changedMaterials) renderer.SetSharedMaterials(slots);
            return bound;
        }

        internal static void ApplyWind(MeshRenderer renderer, CityWindGeometry geometry, float maximumTravel)
        {
            ApplyRenderer(renderer);
            renderer.sharedMaterial = GetShared(renderer.sharedMaterial, true, (int)geometry);
            renderer.motionVectorGenerationMode = MotionVectorGenerationMode.Object;
            Bounds bounds = renderer.localBounds;
            float localTravel = maximumTravel / Mathf.Min(renderer.transform.lossyScale.x, renderer.transform.lossyScale.z);
            bounds.Expand(new Vector3(2f * localTravel, 0f, 2f * localTravel));
            renderer.localBounds = bounds;
        }

        // The builder calls this while it still owns BarAssetRegistry metadata, before flattening/destroying it.
        // Generic City or interior source names never opt into the unique facade atlas.
        internal static void ApplyBarFacade(Renderer renderer, string sourceName)
        {
            _ = Manifest;
            if (renderer == null || !uniqueBarNames.TryGetValue(sourceName, out CitySurfaceSheet sheet) ||
                !CanBind(renderer.sharedMaterial, out bool ground, out bool foliage) || ground) return;
            properties.Clear(); renderer.GetPropertyBlock(properties);
            BindMaps(properties, sheet, false);
            renderer.sharedMaterial = GetShared(renderer.sharedMaterial, foliage);
            renderer.SetPropertyBlock(properties);
        }

        private static void BindMaps(MaterialPropertyBlock target, CitySurfaceSheet sheet, bool ground)
        {
            target.SetTexture(BaseMapId, Load(sheet.albedo));
            if (ground)
            {
                target.SetTexture(GroundResponseId, Load(sheet.ground_response));
                target.SetFloat(PavingMetresId, sheet.source == CityExteriorAppearance.RoadTextureResourcePath
                    ? sheet.meters_per_tile : 0f);
                target.SetFloat(SidewalkMetresId, sheet.source == CityExteriorAppearance.SidewalkTextureResourcePath
                    ? sheet.meters_per_tile : 0f);
            }
            else
            {
                target.SetTexture(ResponseId, Load(sheet.response));
                target.SetFloat(ResponseStrengthId, 1f); target.SetFloat(NormalStrengthId, .65f);
            }
            if (!sheet.unique_uv) return;
            target.SetVector(TransformId, new Vector4(1f, 1f, 0f, 0f));
            if (sheet.full_color) { target.SetColor(BaseColorId, Color.white); target.SetColor(ColorId, Color.white); }
        }

        private static bool CanBind(Material material, out bool ground, out bool foliage)
        {
            ground = foliage = false;
            if (material == null || material.shader == null || !material.HasProperty(BaseMapId) || material.renderQueue >= 2500 ||
                material.IsKeywordEnabled("_SURFACE_TYPE_TRANSPARENT") || material.IsKeywordEnabled("_EMISSION")) return false;
            string shader = material.shader.name;
            // Already-bound unique facade maps must not be replaced by a later hierarchy pass.
            if (shader == ShaderName || shader == FoliageShaderName) return false;
            ground = material.HasProperty(GroundResponseId);
            foliage = shader == "Bar Promenade/Lit Foliage";
            return ground || foliage || shader == "Bar Promenade/Lit";
        }

        internal static void BindGroundCover(MaterialPropertyBlock target, Texture2D source)
        {
            _ = Manifest;
            if (!TryResolve(source, out var sheet) || string.IsNullOrEmpty(sheet.ground_response))
                throw new InvalidOperationException("Missing City ground cover sheet for " + source);
            target.SetTexture("_GroundSubstrateMap", Load(sheet.albedo));
            target.SetTexture("_GroundSubstrateResponse", Load(sheet.ground_response));
        }

        internal static bool TryGroundJointMaps(Texture source, out Texture2D albedo, out Texture2D response)
        {
            _ = Manifest;
            if (TryResolve(source, out CitySurfaceSheet sheet) && !sheet.unique_uv &&
                !string.IsNullOrEmpty(sheet.ground_response))
            {
                albedo = Load(sheet.albedo);
                response = Load(sheet.ground_response);
                return true;
            }
            albedo = response = null;
            return false;
        }

        private static bool TryResolve(Texture source, out CitySurfaceSheet sheet)
        {
            sheet = null;
            if (source == null) return false;
            if (resolvedSources.TryGetValue(source, out sheet)) return sheet != null;
            if (sourceNames.TryGetValue(source.name, out List<CitySurfaceSheet> candidates))
            {
                foreach (CitySurfaceSheet candidate in candidates)
                    // District building sources deliberately repeat names such as Metal; retain their exact owner.
                    if (!string.IsNullOrEmpty(candidate.source) ? Resources.Load<Texture2D>(candidate.source) == source :
                        candidate.source_name == source.name)
                    { sheet = candidate; break; }
            }
            if (resolvedSources.Count >= MaximumSheets * 4) throw new InvalidOperationException("City source texture cache budget exceeded.");
            resolvedSources.Add(source, sheet);
            return sheet != null;
        }

        private static bool IsSourceScope(Renderer renderer, Material material, CitySurfaceSheet sheet)
        {
            if (!string.IsNullOrEmpty(sheet.source)) return true;
            // Church maps are prefab-linked assets outside Resources. Restrict that explicit exception to
            // a registered exterior part and its exact authored material slot, never a same-named interior prop.
            if (string.IsNullOrEmpty(sheet.source_asset) || !sheet.source_asset.StartsWith("Assets/Church/Textures/", StringComparison.Ordinal)) return false;
            ChurchAssetRegistry registry = renderer.GetComponentInParent<ChurchAssetRegistry>(true);
            if (registry == null || registry.Kind != ChurchAssetKind.Exterior) return false;
            foreach (ChurchRendererBinding binding in registry.RendererBindings)
                if (binding.Renderer == renderer && material.name == "Church" + binding.MaterialSlot) return true;
            return false;
        }

        private static Texture2D Load(string path)
        {
            if (textures.TryGetValue(path, out Texture2D result)) return result;
            result = Resources.Load<Texture2D>(path);
            if (result == null) throw new InvalidOperationException("Missing City surface map: " + path);
            textures.Add(path, result); return result;
        }

        private static Material GetShared(Material original, bool foliage, int wind = 0, CitySurfaceSheet sheet = null)
        {
            var key = (original, sheet, foliage, wind);
            if (materials.TryGetValue(key, out Material shared)) return shared;
            if (SharedMaterialCount >= MaximumSharedMaterials) throw new InvalidOperationException("City shared surface material budget exceeded.");
            Shader shader = Resources.Load<Shader>(foliage ? "Shaders/CitySurfaceFoliage" : "Shaders/CitySurfaceLit");
            if (shader == null || !shader.isSupported) throw new InvalidOperationException("Missing supported City surface shader.");
            shared = new Material(original)
            {
                name = original.name + " City Surface Shared", shader = shader,
                hideFlags = HideFlags.HideAndDontSave, enableInstancing = true
            };
            if (wind != 0)
            {
                shared.SetFloat("_CityWindGeometry", wind);
                shared.SetShaderPassEnabled("MotionVectors", true);
            }
            if (sheet != null)
            {
                shared.SetTexture(BaseMapId, Load(sheet.albedo));
                shared.SetTexture(ResponseId, Load(sheet.response));
                shared.SetFloat(ResponseStrengthId, 1f);
                shared.SetFloat(NormalStrengthId, .65f);
                surfaceOwners.Add(shared, shared);
            }
            materials.Add(key, shared); return shared;
        }

        // Highlights own the mask and the magnitude of contact. Reflection
        // owns its sign. Both presenters read the CURRENT variant, so either
        // can release its lease first without changing the other or a second
        // district using the same source material.
        internal static Material SharedFinish(Renderer renderer, int index, MaterialPropertyBlock block)
        {
            if (index >= 0 || block.HasProperty(ContactId) || block.HasProperty(DirectionalId)) return null;
            Material current = renderer.sharedMaterial;
            return current && surfaceOwners.ContainsKey(current) ? current : null;
        }

        internal static Material FinishOwner(Material current)
            => current && surfaceOwners.TryGetValue(current, out Material owner) ? owner : current;

        internal static bool TrySetFinish(Renderer renderer, Material current, float directional, float contact)
        {
            if (!current || !surfaceOwners.TryGetValue(current, out Material owner)) return false;
            Material next = owner;
            if (directional != owner.GetFloat(DirectionalId) || contact != owner.GetFloat(ContactId))
            {
                var key = (owner, directional, contact);
                if (!metalVariants.TryGetValue(key, out next))
                {
                    // Fall back to the existing block path for unusual combinations.
                    if (SharedMaterialCount >= MaximumSharedMaterials) return false;
                    next = new Material(owner) { name = owner.name, hideFlags = HideFlags.HideAndDontSave };
                    next.SetFloat(DirectionalId, directional);
                    next.SetFloat(ContactId, contact);
                    metalVariants.Add(key, next);
                    surfaceOwners.Add(next, owner);
                }
            }
            if (current != next) renderer.sharedMaterial = next;
            return true;
        }

        internal static bool SupportsOpaque(Renderer renderer) => renderer != null && renderer.sharedMaterial != null &&
            SupportsOpaque(renderer.sharedMaterial);
        internal static bool SupportsOpaque(Material material)
        {
            Shader shader = material != null ? material.shader : null;
            if (shader == null) return false;
            string name = shader.name;
            return name == "Bar Promenade/Lit" || name == ShaderName || name == CityFacadeTiles.ShaderName;
        }

        internal static int PropertyIndex(Renderer renderer, int slotCount, int slot, MaterialPropertyBlock scratch)
        {
            if (slotCount > 1) return slot;
            scratch.Clear(); renderer.GetPropertyBlock(scratch, slot);
            return scratch.isEmpty ? -1 : slot;
        }

        internal static void ReadProperties(Renderer renderer, int materialIndex, MaterialPropertyBlock scratch)
        {
            scratch.Clear();
            if (materialIndex >= 0) renderer.GetPropertyBlock(scratch, materialIndex);
            if (materialIndex < 0 || scratch.isEmpty) renderer.GetPropertyBlock(scratch);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            Release(materials.Values);
            Release(metalVariants.Values);
            materials.Clear(); metalVariants.Clear(); surfaceOwners.Clear();
            textures.Clear(); resolvedSources.Clear(); sourceNames.Clear(); uniqueBarNames.Clear(); manifest = null;
        }

        private static void Release(IEnumerable<Material> owned)
        {
            foreach (Material material in owned)
            {
                if (material == null) continue;
                if (Application.isPlaying) UnityEngine.Object.Destroy(material); else UnityEngine.Object.DestroyImmediate(material);
            }
        }
    }

    [Serializable]
    internal sealed class CitySurfaceManifest
    {
        public string design_id, generator_version;
        public long gpu_budget_bytes, estimated_gpu_bytes;
        public CitySurfaceSheet[] sheets;
    }
    [Serializable]
    internal sealed class CitySurfaceSheet
    {
        public string family, source, source_name, source_asset, albedo, response, ground_response;
        public string[] renderer_names;
        public int size, response_size;
        public float mean_linear_luminance, meters_per_tile;
        public bool unique_uv, full_color;
    }
}
