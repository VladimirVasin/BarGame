using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace BarPromenade
{
    // One owner per streamed root. Only the builders of passive fittings opt in.
    // A court switches as a unit, including its different material batches.
    [DisallowMultipleComponent]
    internal sealed class CityCourtyardLod : MonoBehaviour
    {
        private static readonly List<CityCourtyardLod> Active = new();
        private readonly List<Group> groups = new();
        private readonly Dictionary<Vector2Int, List<Transform>> pending = new();

        internal static int GroupCount { get; private set; }
        internal static int SourceCount { get; private set; }
        internal static int ProxyCount { get; private set; }
        internal static int SourceTriangles { get; private set; }
        internal static int ProxyTriangles { get; private set; }
        internal static int ActiveGroupCount { get; private set; }
        internal static int SavedDraws { get; private set; }
        internal static int SavedTriangles { get; private set; }

        private sealed class Group
        {
            internal readonly List<MeshRenderer> Sources = new(), Proxies = new();
            internal Bounds Bounds;
            internal int NearTriangles, FarTriangles;
            internal bool Far;

            internal void Publish(int change)
            {
                GroupCount += change;
                SourceCount += change * Sources.Count;
                ProxyCount += change * Proxies.Count;
                SourceTriangles += change * NearTriangles;
                ProxyTriangles += change * FarTriangles;
            }

            internal void SetFar(bool value)
            {
                if (value == Far) return;
                Far = value;
                int change = value ? 1 : -1;
                ActiveGroupCount += change;
                SavedDraws += change * (Sources.Count - Proxies.Count);
                SavedTriangles += change * (NearTriangles - FarTriangles);
                foreach (var source in Sources) if (source) source.forceRenderingOff = value;
                foreach (var proxy in Proxies) if (proxy) proxy.forceRenderingOff = !value;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOwners()
        {
            Active.Clear();
            GroupCount = SourceCount = ProxyCount = SourceTriangles = ProxyTriangles = 0;
            ActiveGroupCount = SavedDraws = SavedTriangles = 0;
        }

        internal static void Register(Transform root, Transform passive, Vector2Int cell)
        {
            if (!root.TryGetComponent(out CityCourtyardLod owner))
                owner = root.gameObject.AddComponent<CityCourtyardLod>();
            if (!owner.pending.TryGetValue(cell, out var entries))
                owner.pending.Add(cell, entries = new List<Transform>());
            entries.Add(passive);
        }

        // Called after shared finishes and terrain fitting but before reflection
        // and metal presenters collect their receivers. Include unpublished banks.
        internal static void Build(Transform root)
        {
            if (!root) return;
            foreach (var owner in root.GetComponentsInChildren<CityCourtyardLod>(true)) owner.BuildPending();
        }

        private void OnEnable()
        {
            Active.Add(this);
            foreach (var group in groups) group.Publish(1);
            CityStreetDetail.Invalidate();
        }

        private void OnDisable()
        {
            if (!Active.Remove(this)) return;
            foreach (var group in groups)
            {
                group.SetFar(false);
                group.Publish(-1);
            }
            CityStreetDetail.Invalidate();
        }

        internal static void Refresh(Camera camera)
        {
            Vector3 eye = camera.transform.position;
            float zoom = camera.orthographic ? float.PositiveInfinity :
                Mathf.Max(1f, .57735f / Mathf.Tan(camera.fieldOfView * .5f * Mathf.Deg2Rad));
            foreach (var owner in Active)
            {
                Vector3 localEye = owner.transform.InverseTransformPoint(eye);
                foreach (var group in owner.groups)
                {
                    float limit = (group.Far ? 40f : 46f) * zoom;
                    group.SetFar(group.Bounds.SqrDistance(localEye) > limit * limit);
                }
            }
        }

        internal static void Restore()
        {
            foreach (var owner in Active)
            foreach (var group in owner.groups) group.SetFar(false);
        }

        private void BuildPending()
        {
            if (pending.Count == 0) return;
            var reduced = new Dictionary<(Mesh, int, Vector3), Mesh>();
            var renderers = new List<MeshRenderer>();
            var batches = new Dictionary<(Material, int, uint, bool, ShadowCastingMode,
                LightProbeUsage, ReflectionProbeUsage), List<MeshRenderer>>();
            try
            {
                foreach (var court in pending.Values)
                {
                    batches.Clear();
                    foreach (var model in court)
                    {
                        if (!model || !model.gameObject.activeSelf) continue;
                        model.GetComponentsInChildren(true, renderers);
                        foreach (var part in renderers)
                        {
                            if (!Eligible(part)) continue;
                            var key = (part.sharedMaterial, part.gameObject.layer, part.renderingLayerMask,
                                part.receiveShadows, part.shadowCastingMode, part.lightProbeUsage, part.reflectionProbeUsage);
                            if (!batches.TryGetValue(key, out var members)) batches.Add(key, members = new());
                            members.Add(part);
                        }
                    }
                    var group = new Group();
                    foreach (var members in batches.Values) Combine(group, members, reduced);
                    if (group.Proxies.Count == 0) continue;
                    groups.Add(group);
                    if (isActiveAndEnabled) group.Publish(1);
                }
                pending.Clear();
                CityStreetDetail.Invalidate();
            }
            finally
            {
                foreach (var pair in reduced)
                {
                    if (pair.Value == pair.Key.Item1) continue;
                    if (Application.isPlaying) Destroy(pair.Value);
                    else DestroyImmediate(pair.Value);
                }
            }
        }

        private static bool Eligible(MeshRenderer part)
        {
            if (!part.enabled || !part.gameObject.activeSelf || part.forceRenderingOff || part.HasPropertyBlock() ||
                part.TryGetComponent<CityStreetDetail>(out _) || !part.TryGetComponent(out MeshFilter filter) ||
                !filter.sharedMesh || !filter.sharedMesh.isReadable || filter.sharedMesh.subMeshCount != 1 ||
                filter.sharedMesh.GetTopology(0) != MeshTopology.Triangles || !part.sharedMaterial ||
                part.sharedMaterial.renderQueue >= 2500 || part.sharedMaterials.Length != 1) return false;
            string name = part.name;
            return !name.EndsWith("__Lens", StringComparison.Ordinal) &&
                   !name.EndsWith("__Foliage", StringComparison.Ordinal) &&
                   !name.EndsWith("__Soil", StringComparison.Ordinal) &&
                   !name.StartsWith("UtilityBoltedSupports", StringComparison.Ordinal);
        }

        private void Combine(Group group, List<MeshRenderer> members, Dictionary<(Mesh, int, Vector3), Mesh> reduced)
        {
            int vertices = 0, original = 0, distant = 0;
            var instances = new CombineInstance[members.Count];
            Matrix4x4 local = transform.worldToLocalMatrix;
            for (int i = 0; i < members.Count; i++)
            {
                var part = members[i];
                var source = part.GetComponent<MeshFilter>().sharedMesh;
                // Only the residential courtyard kit uses the measured cap profile.
                // Bank joinery shares an atlas and combines without changing topology.
                var mesh = part.name == "Joinery" ? source :
                    CityCourtyardLodMesh.Reduce(source, part.transform, reduced);
                instances[i] = new CombineInstance { mesh = mesh, transform = local * part.transform.localToWorldMatrix };
                vertices += mesh.vertexCount;
                original += (int)source.GetIndexCount(0) / 3;
                distant += (int)mesh.GetIndexCount(0) / 3;
            }
            if (members.Count == 1 && distant >= original) return;

            for (int i = 0; i < instances.Length; i++)
            {
                var instance = instances[i];
                var bounds = CityStreetDetail.BatchBounds(instance.mesh.bounds, instance.transform);
                if (group.Proxies.Count == 0 && i == 0) group.Bounds = bounds;
                else group.Bounds.Encapsulate(bounds);
            }
            var first = members[0];
            // Retain semantic suffixes such as __SteelDark for the metal presenter.
            var host = new GameObject("Distant court " + first.name) { layer = first.gameObject.layer };
            var combined = new Mesh { name = host.name };
            // Activate the disposable owner once even if this bank is never published.
            host.AddComponent<RuntimeGeneratedMeshOwner>().Initialize(combined);
            host.transform.SetParent(transform, false);
            if (vertices > ushort.MaxValue) combined.indexFormat = IndexFormat.UInt32;
            combined.CombineMeshes(instances, true, true, false);
            combined.UploadMeshData(true);
            host.AddComponent<MeshFilter>().sharedMesh = combined;
            var proxy = host.AddComponent<MeshRenderer>();
            proxy.forceRenderingOff = true;
            proxy.sharedMaterial = first.sharedMaterial;
            proxy.shadowCastingMode = first.shadowCastingMode;
            proxy.receiveShadows = first.receiveShadows;
            proxy.renderingLayerMask = first.renderingLayerMask;
            proxy.lightProbeUsage = first.lightProbeUsage;
            proxy.reflectionProbeUsage = first.reflectionProbeUsage;
            proxy.motionVectorGenerationMode = MotionVectorGenerationMode.Camera;
            group.Proxies.Add(proxy);
            group.Sources.AddRange(members);
            group.NearTriangles += original;
            group.FarTriangles += distant;
        }
    }
}
