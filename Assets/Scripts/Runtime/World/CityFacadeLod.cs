using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace BarPromenade
{
    // Two aggregation levels, both below the streaming owner. Panes, lamps,
    // occupants, doors, collision and light-space casters stay on the lot.
    internal sealed class CityFacadeLod : MonoBehaviour
    {
        private static readonly List<CityFacadeLod> Active = new();
        private readonly List<Block> blocks = new();
        private static readonly MaterialPropertyBlock Properties = new();
        internal static int BuildingDraws { get; private set; }
        internal static int BlockDraws { get; private set; }
        internal static int ReplacedDraws { get; private set; }
        internal static int ShadowDraws { get; private set; }
        internal static int SavedShadowDraws { get; private set; }
        internal static int SavedShadowTriangles { get; private set; }

        private static void ClearCounts()
        {
            BuildingDraws = BlockDraws = ReplacedDraws = 0;
            ShadowDraws = SavedShadowDraws = SavedShadowTriangles = 0;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOwners()
        {
            Active.Clear();
            ClearCounts();
        }

        private void Awake() => CityFacadeTiles.Retain();
        private void OnDestroy() => CityFacadeTiles.Release();
        private void OnEnable()
        {
            Active.Add(this);
            CityStreetDetail.Invalidate();
        }

        private void OnDisable()
        {
            Active.Remove(this);
            foreach (var block in blocks) block.Restore();
            CityStreetDetail.Invalidate();
        }

        private readonly struct Part
        {
            internal readonly CityStreetDetail Site;
            internal readonly MeshRenderer Source;
            internal readonly Mesh Mesh;
            internal readonly int Layer;
            internal Part(CityStreetDetail site, MeshRenderer source, Mesh mesh, int layer)
            {
                Site = site;
                Source = source;
                Mesh = mesh;
                Layer = layer;
            }
        }

        private sealed class House
        {
            internal readonly List<Part> Parts = new(4);
            internal Bounds Bounds;
            internal MeshRenderer Proxy, Caster;
            internal int SavedTriangles;
            internal int BakeIndex;
            internal bool Shell;
            internal bool Mid, Visible, Valid, ShadowRange;
            private bool merged, shadowMerged;

            internal void Inspect(Vector3 eye, float zoom)
            {
                Valid = true;
                Visible = false;
                foreach (var part in Parts)
                {
                    if (!part.Site || !part.Site.isActiveAndEnabled || !part.Source || !part.Source.enabled)
                    {
                        Valid = false;
                        break;
                    }
                    Visible |= !part.Site.Hidden;
                }
                float distance2 = Bounds.SqrDistance(eye);
                float limit = (Mid ? 22f : 26f) * zoom;
                Mid = Valid && distance2 > limit * limit;
                // Live local lights reach a shorter distance than the visual
                // batches. Keep the complete source silhouette at street level.
                float shadowLimit = (shadowMerged ? 14f : 18f) * zoom;
                ShadowRange = Valid && Caster && distance2 > shadowLimit * shadowLimit;
            }

            internal void Present(bool local, bool block)
            {
                if (Proxy && Proxy.forceRenderingOff == local) Proxy.forceRenderingOff = !local;
                bool next = local || block;
                if (merged == next && shadowMerged == ShadowRange) return;
                if (Shell && merged != next) CityFacadeBake.SetMerged(BakeIndex, next);
                if (Caster && shadowMerged != ShadowRange)
                {
                    Caster.forceRenderingOff = !ShadowRange;
                    // The original lot bounds cover both caster variants,
                    // even while its sector is being reparented.
                    Transform sector = Caster.transform.parent;
                    if (sector) Rendering.CityWindowShadowCache.Invalidate(
                        CityStreetDetail.BatchBounds(Bounds, sector.localToWorldMatrix));
                    else CityStreetDetail.InvalidateGeometry();
                }
                merged = next;
                shadowMerged = ShadowRange;
                foreach (var part in Parts)
                    if (part.Site) part.Site.SetMerged(merged, shadowMerged);
            }
        }

        private sealed class Block
        {
            internal readonly List<House> Lots = new();
            internal MeshRenderer Proxy;
            internal Bounds Bounds;
            private bool distant;

            internal void Refresh(Vector3 eye, float zoom)
            {
                float limit = (distant ? 38f : 44f) * zoom;
                bool far = Proxy && Bounds.SqrDistance(eye) > limit * limit;
                bool anyVisible = false;
                foreach (var lot in Lots)
                {
                    lot.Inspect(eye, zoom);
                    far &= lot.Mid;
                    anyVisible |= lot.Visible;
                }
                distant = far && anyVisible;
                if (Proxy && Proxy.forceRenderingOff == distant) Proxy.forceRenderingOff = !distant;
                if (distant) BlockDraws++;
                foreach (var lot in Lots)
                {
                    bool local = !distant && lot.Mid && lot.Visible && lot.Proxy;
                    if (local) BuildingDraws++;
                    if (local || distant) ReplacedDraws += lot.Parts.Count;
                    if (lot.ShadowRange)
                    {
                        ShadowDraws++;
                        SavedShadowDraws += lot.Parts.Count - 1;
                        SavedShadowTriangles += lot.SavedTriangles;
                    }
                    lot.Present(local, distant);
                }
            }

            internal void Restore()
            {
                distant = false;
                if (Proxy) Proxy.forceRenderingOff = true;
                foreach (var lot in Lots)
                {
                    lot.Mid = false;
                    lot.ShadowRange = false;
                    lot.Present(false, false);
                }
            }
        }

        internal static void Refresh(Camera camera, float zoom)
        {
            Vector3 eye = camera.transform.position;
            ClearCounts();
            foreach (var owner in Active)
            {
                // City sectors use metre units. Keep both the camera and
                // the immutable batch bounds in the sector's own space.
                Vector3 localEye = owner.transform.InverseTransformPoint(eye);
                foreach (var block in owner.blocks) block.Refresh(localEye, zoom);
            }
        }

        internal static void Restore()
        {
            ClearCounts();
            foreach (var owner in Active)
                foreach (var block in owner.blocks) block.Restore();
        }

        // Diagnostic lookup only. Verify the replacement for a particular
        // source, not just the presence of some batch elsewhere in the city.
        internal static MeshRenderer ActiveReplacement(Renderer source, bool shadows = false)
        {
            foreach (var owner in Active)
            foreach (var block in owner.blocks)
            foreach (var lot in block.Lots)
            foreach (var part in lot.Parts)
            {
                if (part.Source != source) continue;
                var proxy = shadows ? lot.Caster :
                    block.Proxy && !block.Proxy.forceRenderingOff ? block.Proxy : lot.Proxy;
                return proxy && proxy.enabled && !proxy.forceRenderingOff &&
                    proxy.gameObject.activeInHierarchy ? proxy : null;
            }
            return null;
        }

        // Compile once, after the surface bindings and before metal and
        // reflection receivers are collected. No mesh reads in camera callbacks.
        internal static IEnumerator Build(Transform root, bool incremental)
        {
            if (!Application.isPlaying || !SystemInfo.supports2DArrayTextures) yield break;
            var groups = new Dictionary<(Transform sector, Vector2Int cell, bool steel, uint layers, int layer), Block>();
            var builder = new CityFacadeMesh();
            int processed = 0;
            foreach (var registry in root.GetComponentsInChildren<CityBuildingAssetRegistry>(true))
            {
                Transform lot = registry.transform.parent;
                Transform sector = lot ? lot.parent : null;
                if (!sector || sector.TryGetComponent<CityFacadeLod>(out _)) continue;
                Vector3 center = sector.InverseTransformPoint(registry.transform.position);
                var cell = Vector2Int.FloorToInt(new Vector2(center.x, center.z) / 42f);
                House shell = null, steel = null;
                foreach (var part in registry.Parts)
                {
                    if (part.Role > CityBuildingMeshRole.WindowFrame ||
                        part.Renderer is not MeshRenderer r || !r.enabled ||
                        !r.TryGetComponent(out CityStreetDetail detail) ||
                        !r.TryGetComponent(out MeshFilter filter) || !filter.sharedMesh ||
                        filter.sharedMesh.subMeshCount != 1 || r.lightmapIndex >= 0) continue;
                    Material source = r.sharedMaterial;
                    if (!source || source.shader.name != CitySurfaceLibrary.ShaderName ||
                        source.renderQueue > (int)RenderQueue.GeometryLast ||
                        source.IsKeywordEnabled("_ALPHATEST_ON") || source.IsKeywordEnabled("_EMISSION")) continue;
                    r.GetPropertyBlock(Properties);
                    if (!Properties.HasProperty("_FacadeFinish") || !Properties.HasProperty("_BaseColor") ||
                        !Properties.HasFloat("_Metallic") || !Properties.HasFloat("_Smoothness")) continue;
                    int layer = CityFacadeTiles.Layer(source, Properties);
                    if (layer < 0) continue;
                    var bounds = CityStreetDetail.BatchBounds(filter.sharedMesh.bounds,
                        sector.worldToLocalMatrix * r.transform.localToWorldMatrix);
                    bool metal = part.Role is CityBuildingMeshRole.Metal or CityBuildingMeshRole.WindowFrame;
                    House house = metal ? steel : shell;
                    if (house == null)
                    {
                        house = new House { Bounds = bounds };
                        if (metal) steel = house; else shell = house;
                    }
                    else
                    {
                        var first = house.Parts[0].Source;
                        if (first.renderingLayerMask != r.renderingLayerMask || first.gameObject.layer != r.gameObject.layer)
                            continue;
                        house.Bounds.Encapsulate(bounds);
                    }
                    house.Parts.Add(new Part(detail, r, filter.sharedMesh, layer));
                }
                if (shell?.Parts.Count >= 2 || steel?.Parts.Count >= 2)
                {
                    int bakeIndex = CityFacadeBake.Index(registry);
                    Add(shell, false, bakeIndex);
                    Add(steel, true, bakeIndex);
                }
                if (incremental && ++processed % 12 == 0) yield return new CompositionStep("district_facade_layers", .98f);

                void Add(House house, bool metal, int bakeIndex)
                {
                    if (house == null || house.Parts.Count < 2) return;
                    house.BakeIndex = bakeIndex;
                    house.Shell = !metal;
                    var first = house.Parts[0].Source;
                    var key = (sector, cell, metal, first.renderingLayerMask, first.gameObject.layer);
                    if (!groups.TryGetValue(key, out var block))
                        groups.Add(key, block = new Block { Bounds = house.Bounds });
                    block.Bounds.Encapsulate(house.Bounds);
                    block.Lots.Add(house);
                }
            }

            foreach (var pair in groups)
            {
                var block = pair.Value;
                var sector = pair.Key.sector;
                bool metal = pair.Key.steel;
                if (!sector.TryGetComponent<CityFacadeLod>(out var owner))
                    owner = sector.gameObject.AddComponent<CityFacadeLod>();
                owner.blocks.Add(block);
                // Mid-distance walls use one draw per building. Keep frame
                // hardware independent until the whole block can switch.
                if (!metal)
                    foreach (var house in block.Lots)
                        house.Proxy = Combine(builder, sector, block, house, false);
                if (block.Lots.Count > 1 || metal)
                    block.Proxy = Combine(builder, sector, block, null, metal);
                if (incremental && ++processed % 3 == 0)
                    yield return new CompositionStep("district_facade_batches", .98f);
            }
            CityStreetDetail.Invalidate();
        }

        private static MeshRenderer Combine(CityFacadeMesh builder, Transform sector, Block block, House only, bool metal)
        {
            builder.Clear();
            Bounds bounds = only?.Bounds ?? block.Bounds;
            Vector3 local = bounds.center;
            Matrix4x4 toBatch = Matrix4x4.Translate(-local) * sector.worldToLocalMatrix;
            foreach (var house in block.Lots)
            {
                if (only != null && only != house) continue;
                foreach (var part in house.Parts)
                {
                    part.Source.GetPropertyBlock(Properties);
                    if (!builder.Append(part.Mesh, toBatch * part.Source.transform.localToWorldMatrix,
                        Properties, part.Layer, house.BakeIndex, only != null))
                        return null;
                }
            }
            Mesh mesh = builder.Finish();
            if (!mesh) return null;
            // Refuse incomplete geometry even on a device with non-standard
            // mesh readback. Keep the original source renderers in that case.
            var coverage = mesh.bounds;
            coverage.Expand(.01f);
            foreach (var house in block.Lots)
            {
                if (only != null && only != house) continue;
                foreach (var part in house.Parts)
                {
                    var center = part.Source.transform.TransformPoint(part.Mesh.bounds.center);
                    if (coverage.Contains(toBatch.MultiplyPoint3x4(center))) continue;
                    Object.Destroy(mesh);
                    return null;
                }
            }
            var original = (only ?? block.Lots[0]).Parts[0].Source;
            if (only != null && builder.FinishShadow() is Mesh shadow)
            {
                var caster = CreateRenderer("Building shadow", shadow, original, sector, local);
                caster.sharedMaterial = original.sharedMaterial;
                caster.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
                caster.staticShadowCaster = true;
                caster.receiveShadows = false;
                caster.lightProbeUsage = LightProbeUsage.Off;
                caster.reflectionProbeUsage = ReflectionProbeUsage.Off;
                only.Caster = caster;
                only.SavedTriangles = (int)(mesh.GetIndexCount(0) - shadow.GetIndexCount(0)) / 3;
            }
            string name = metal ? "Block fittings__Metal" : only == null ? "Block facades" : "Building facade";
            var proxy = CreateRenderer(name, mesh, original, sector, local);
            proxy.sharedMaterial = CityFacadeTiles.Material;
            proxy.shadowCastingMode = ShadowCastingMode.Off;
            proxy.receiveShadows = original.receiveShadows;
            proxy.lightProbeUsage = original.lightProbeUsage;
            proxy.reflectionProbeUsage = original.reflectionProbeUsage;
            return proxy;
        }

        private static MeshRenderer CreateRenderer(string name, Mesh mesh, MeshRenderer original, Transform sector, Vector3 local)
        {
            var go = new GameObject(name) { layer = original.gameObject.layer };
            // Awake the disposer even when a bank has not yet been published.
            go.AddComponent<RuntimeGeneratedMeshOwner>().Initialize(mesh);
            go.transform.SetParent(sector, false);
            go.transform.localPosition = local;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var proxy = go.AddComponent<MeshRenderer>();
            proxy.forceRenderingOff = true;
            proxy.motionVectorGenerationMode = MotionVectorGenerationMode.Camera;
            proxy.renderingLayerMask = original.renderingLayerMask;
            return proxy;
        }
    }
}
