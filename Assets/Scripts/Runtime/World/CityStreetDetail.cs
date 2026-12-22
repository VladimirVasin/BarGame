using System.Collections.Generic;
using BarPromenade.Rendering;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;
using UnityEngine.Rendering;

namespace BarPromenade
{
    // Each loaded sector owns its static fittings and opaque shell entries.
    // Moving props, light sources and window glass never opt in.
    [DisallowMultipleComponent]
    internal sealed class CityStreetDetail : MonoBehaviour
    {
        private static readonly List<CityStreetDetail> Active = new();
        private static Vector3 lastEye;
        private static float lastZoom, lastNear, lastAspect, lastFov;
        internal static int HiddenCount { get; private set; }
        internal static int GeometryVersion { get; private set; }
        internal static void InvalidateGeometry()
        {
            CityShadowFootprint.InvalidateAll();
            GeometryChanged();
        }

        internal static void GeometryChanged() { GeometryVersion++; dirty = true; }
        private static bool dirty;
        internal static bool DebugLocalDetail { get; set; }
        internal bool Hidden => hidden;
        private bool merged, shadowMerged;
        private Renderer part;
        private MeshFilter rail;
        private Mesh full, simplified;
        private Bounds bounds;
        private float range;
        private int slot;
        private bool litter, far, hidden, measured;
        private bool fixedCaster;
        private Bounds published;
        private Sector sector;
        internal bool InDistantSector => sector != null && sector.Visible;

        // Group only identical passive rail finishes under one district owner.
        // The nearest local batch controls the transition. Never draw a hidden
        // member in the proxy unless another member needs that sector.
        private sealed class Sector
        {
            internal CityStreetDetail[] Members;
            internal Renderer Proxy;
            internal bool Visible;

            internal void Refresh()
            {
                bool visible = false;
                foreach (var item in Members)
                {
                    if (!item || !item.isActiveAndEnabled || !item.far || !item.part || !item.part.enabled)
                    {
                        visible = false;
                        break;
                    }
                    visible |= !item.hidden;
                }
                SetVisible(visible);
            }

            internal void SetVisible(bool value)
            {
                if (Visible == value) return;
                Visible = value;
                if (Proxy) Proxy.forceRenderingOff = !value;
                foreach (var item in Members)
                    if (item && item.part) item.part.forceRenderingOff = value || (item.hidden && item.far);
            }
        }

        internal static void BuildRailSectors(Transform root)
        {
            var groups = new Dictionary<(Vector3Int, Material), List<CityStreetDetail>>();
            foreach (var item in root.GetComponentsInChildren<CityStreetDetail>(true))
            {
                if (!item.rail || item.sector != null || item.part.HasPropertyBlock()) continue;
                Vector3 p = root.InverseTransformPoint(item.part.bounds.center);
                var cell = Vector3Int.FloorToInt(new Vector3(p.x / 28f, p.y / 10f, p.z / 28f));
                var key = (cell, item.part.sharedMaterial);
                if (!groups.TryGetValue(key, out var members)) groups.Add(key, members = new());
                members.Add(item);
            }
            foreach (var pair in groups)
            {
                var members = pair.Value;
                if (members.Count > 1)
                {
                    var first = members[0].part;
                    var go = new GameObject("Terrace rail sector__SteelDark") { layer = first.gameObject.layer };
                    go.transform.SetParent(root, false);
                    go.transform.position = first.bounds.center;
                    var pieces = new CombineInstance[members.Count];
                    int vertices = 0;
                    for (int i = 0; i < pieces.Length; i++)
                    {
                        var item = members[i];
                        vertices += item.simplified.vertexCount;
                        pieces[i] = new CombineInstance { mesh = item.simplified,
                            transform = go.transform.worldToLocalMatrix * item.transform.localToWorldMatrix };
                    }
                    var mesh = new Mesh { name = "Distant terrace rails" };
                    if (vertices > 65535) mesh.indexFormat = IndexFormat.UInt32;
                    go.AddComponent<RuntimeGeneratedMeshOwner>().Initialize(mesh);
                    mesh.CombineMeshes(pieces);
                    mesh.UploadMeshData(true);
                    go.AddComponent<MeshFilter>().sharedMesh = mesh;
                    var proxy = go.AddComponent<MeshRenderer>();
                    proxy.forceRenderingOff = true;
                    proxy.sharedMaterial = first.sharedMaterial;
                    proxy.receiveShadows = first.receiveShadows;
                    proxy.shadowCastingMode = ShadowCastingMode.Off;
                    proxy.motionVectorGenerationMode = MotionVectorGenerationMode.Camera;
                    proxy.renderingLayerMask = first.renderingLayerMask;
                    proxy.lightProbeUsage = first.lightProbeUsage;
                    proxy.reflectionProbeUsage = first.reflectionProbeUsage;
                    var group = new Sector { Proxy = proxy, Members = members.ToArray() };
                    foreach (var item in members) item.sector = group;
                }
                foreach (var item in members) item.simplified.UploadMeshData(true);
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetSites()
        {
            Active.Clear();
            DebugLocalDetail = false;
            ReleaseBuffers();
            dirty = true;
        }

        private static NativeArray<Site> sites;
        private static NativeArray<CityWallOcclusion.Panel> panels;
        private static NativeArray<byte> results;

        private static void ReleaseBuffers()
        {
            if (sites.IsCreated) sites.Dispose();
            if (results.IsCreated) results.Dispose();
            if (panels.IsCreated) panels.Dispose();
        }

        private struct Site
        {
            internal Vector3 Center, Extent;
            internal float Range;
            internal bool Litter;
        }

        [BurstCompile]
        private struct Visibility : IJobParallelFor
        {
            [ReadOnly] public NativeArray<Site> Sites;
            [ReadOnly] public NativeArray<CityWallOcclusion.Panel> Panels;
            [WriteOnly] public NativeArray<byte> Results;
            public Vector3 Eye;
            public float Zoom;
            public int Count;

            public void Execute(int i)
            {
                Site site = Sites[i];
                Vector3 d = site.Center - Eye;
                Vector3 edge = new Vector3(Mathf.Abs(d.x), Mathf.Abs(d.y), Mathf.Abs(d.z)) - site.Extent;
                float distance = Vector3.Max(edge, Vector3.zero).sqrMagnitude;
                float limit = site.Range * Zoom;
                byte state = distance > limit * limit ? (byte)1 : (byte)0;
                if (!site.Litter && distance > 12f * 12f &&
                    distance < RuntimeSceneSetup.CityFarClipPlane * RuntimeSceneSetup.CityFarClipPlane)
                    for (int j = 0; j < Count; j++)
                        if (Panels[j].Contains(d, site.Extent))
                        {
                            state |= 2;
                            break;
                        }
                Results[i] = state;
            }
        }

        internal static void BindFacade(CityBuildingAssetRegistry building)
        {
            CityWallOcclusion.Attach(building);
            foreach (var binding in building.Parts)
                if (binding.Role is CityBuildingMeshRole.FacadePrimary or CityBuildingMeshRole.FacadeSecondary
                    or CityBuildingMeshRole.Plinth or CityBuildingMeshRole.Metal or CityBuildingMeshRole.Roof)
                    BindSolid(binding.Renderer);
            if (building.TryGetRenderer(CityBuildingMeshRole.WindowFrame, out var frame))
                BindShadow(frame);
            BindJoinery(building);
        }

        internal static void BindSolid(Renderer target)
        {
            if (target != null && target.shadowCastingMode == ShadowCastingMode.On)
            {
                target.staticShadowCaster = true;
                var item = Bind(target, float.PositiveInfinity);
                item.fixedCaster = true;
                // AddComponent enables before Bind assigns the renderer.
                if (item.isActiveAndEnabled) item.PublishCaster();
            }
        }

        private void PublishCaster()
        {
            if (!part.staticShadowCaster) part.staticShadowCaster = true;
            published = BatchBounds(part.localBounds, part.transform.localToWorldMatrix);
            CityShadowFootprint.Invalidate(published);
        }

        internal static void Invalidate() => dirty = true;

        // Unpublished banks can still have a stale rendering matrix and
        // world bounds. Build batches from the transform hierarchy instead.
        internal static Bounds BatchBounds(Bounds mesh, Matrix4x4 toOwner)
        {
            Vector3 e = mesh.extents;
            var bounds = new Bounds(toOwner.MultiplyPoint3x4(mesh.center), Vector3.zero);
            bounds.extents = new Vector3(
                Mathf.Abs(toOwner.m00) * e.x + Mathf.Abs(toOwner.m01) * e.y + Mathf.Abs(toOwner.m02) * e.z,
                Mathf.Abs(toOwner.m10) * e.x + Mathf.Abs(toOwner.m11) * e.y + Mathf.Abs(toOwner.m12) * e.z,
                Mathf.Abs(toOwner.m20) * e.x + Mathf.Abs(toOwner.m21) * e.y + Mathf.Abs(toOwner.m22) * e.z);
            return bounds;
        }

        internal static void BindJoinery(CityBuildingAssetRegistry building)
        {
            var joinery = building.transform.Find(ResidentialFrontage.RootName + "/Joinery and belongings");
            if (joinery != null) BindShadow(joinery.GetComponent<Renderer>());
        }

        internal static void BindShadow(Renderer target)
        {
            if (target == null || target.shadowCastingMode != ShadowCastingMode.On) return;
            Bind(target, 32f);
        }

        internal static void BindLitter(Renderer target) => Bind(target, 48f).litter = true;

        internal static void BindRail(MeshFilter filter, Mesh distant)
        {
            var detail = Bind(filter.GetComponent<Renderer>(), 36f);
            detail.rail = filter;
            detail.full = filter.sharedMesh;
            detail.simplified = distant;
        }

        private static CityStreetDetail Bind(Renderer target, float distance)
        {
            var detail = target.gameObject.AddComponent<CityStreetDetail>();
            detail.part = target;
            detail.range = distance;
            // Only immutable fittings register here. Camera motion still
            // contributes through the full-screen velocity pass.
            target.motionVectorGenerationMode = MotionVectorGenerationMode.Camera;
            return detail;
        }

        private void OnEnable()
        {
            GeometryVersion++;
            if (fixedCaster && part) PublishCaster();
            measured = false;
            dirty = true;
            slot = Active.Count;
            Active.Add(this);
        }

        private void OnDisable()
        {
            GeometryVersion++;
            if (fixedCaster)
            {
                // A disabled owner may leave its renderer alive. Until it
                // registers again, let the live pass own that geometry.
                if (part) part.staticShadowCaster = false;
                CityShadowFootprint.Invalidate(published);
            }
            int tail = Active.Count - 1;
            if (slot <= tail && Active[slot] == this)
            {
                Active[slot] = Active[tail];
                Active[slot].slot = slot;
                Active.RemoveAt(tail);
            }
            SetMerged(false, false);
            sector?.SetVisible(false);
            dirty = true;
            if (Active.Count == 0) ReleaseBuffers();
            SetPresentation(false, false);
        }

        internal static void Refresh(Camera camera)
        {
            Vector3 eye = camera.transform.position;
            float zoom = camera.orthographic ? float.PositiveInfinity :
                Mathf.Max(1f, .57735f / Mathf.Tan(camera.fieldOfView * .5f * Mathf.Deg2Rad));
            if (!dirty && eye.Equals(lastEye) && zoom == lastZoom &&
                camera.nearClipPlane == lastNear && camera.aspect == lastAspect && camera.fieldOfView == lastFov) return;
            lastFov = camera.fieldOfView;
            lastNear = camera.nearClipPlane;
            lastAspect = camera.aspect;
            lastEye = eye;
            lastZoom = zoom;
            CityWallOcclusion.Prepare(camera);
            HiddenCount = 0;
            if (DebugLocalDetail) CityCourtyardLod.Restore();
            else CityCourtyardLod.Refresh(camera);
            if (Active.Count == 0) return;
            if (!sites.IsCreated || sites.Length < Active.Count)
            {
                ReleaseBuffers();
                int size = Mathf.NextPowerOfTwo(Active.Count);
                sites = new NativeArray<Site>(size, Allocator.Persistent);
                results = new NativeArray<byte>(size, Allocator.Persistent);
                panels = new NativeArray<CityWallOcclusion.Panel>(CityWallOcclusion.PanelCapacity, Allocator.Persistent);
                dirty = true;
            }
            // Swap removal and district resume invalidate the slot layout.
            if (dirty)
            {
                for (int i = 0; i < Active.Count; i++)
                {
                    var item = Active[i];
                    if (item.part == null) continue;
                    if (!item.measured)
                    {
                        item.bounds = item.part.bounds;
                        item.measured = true;
                    }
                    sites[i] = new Site { Center = item.bounds.center, Extent = item.bounds.extents,
                        Range = item.range - (item.far ? 4f : 0f), Litter = item.litter };
                }
                dirty = false;
            }
            var visibility = new Visibility
            {
                Sites = sites, Panels = panels, Results = results,
                Eye = eye, Zoom = zoom, Count = CityWallOcclusion.CopyPanels(panels)
            };
            if (Active.Count >= 256 && visibility.Count > 0)
                visibility.Schedule(Active.Count, 64).Complete();
            else
                visibility.Run(Active.Count);
            for (int i = 0; i < Active.Count; i++)
            {
                byte state = results[i];
                bool distant = (state & 1) != 0, occluded = (state & 2) != 0;
                if (occluded) HiddenCount++;
                var item = Active[i];
                if (item.far != distant)
                {
                    Site site = sites[i];
                    site.Range = item.range - (distant ? 4f : 0f);
                    sites[i] = site;
                }
                item.SetPresentation(distant, occluded);
            }
            if (DebugLocalDetail) CityFacadeLod.Restore();
            else CityFacadeLod.Refresh(camera, zoom);
            foreach (var item in Active)
                if (item.sector != null && item.sector.Members[0] == item) item.sector.Refresh();
        }

        internal static void Restore()
        {
            if (lastZoom == 0f) return;
            CityCourtyardLod.Restore();
            CityFacadeLod.Restore();
            lastZoom = 0f;
            dirty = true;
            HiddenCount = 0;
            foreach (var item in Active)
            {
                item.sector?.SetVisible(false);
                item.SetPresentation(false, false);
            }
        }

        // A district colour mesh and a per-building shadow silhouette have
        // independent ranges. Occluded lots must still cast in light space.
        internal void SetMerged(bool value, bool shadow)
        {
            if (merged == value && shadowMerged == shadow) return;
            merged = value;
            shadowMerged = shadow;
            if (part) ApplyCaster();
        }

        private void ApplyCaster()
        {
            bool noCaster = far || shadowMerged;
            part.forceRenderingOff = InDistantSector || (noCaster && (hidden || merged));
            part.shadowCastingMode = noCaster ? ShadowCastingMode.Off :
                hidden || merged ? ShadowCastingMode.ShadowsOnly : ShadowCastingMode.On;
        }

        private void SetPresentation(bool distant, bool occluded)
        {
            if (far == distant && hidden == occluded) return;
            bool changeMesh = far != distant;
            far = distant;
            hidden = occluded;
            if (part == null) return;
            if (litter) part.forceRenderingOff = distant;
            else
            {
                if (changeMesh && rail != null) rail.sharedMesh = distant ? simplified : full;
                // A wall can hide an object while its shadow remains visible.
                ApplyCaster();
            }
        }
    }
}
