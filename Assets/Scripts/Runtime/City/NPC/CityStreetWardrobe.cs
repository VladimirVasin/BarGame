using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace BarPromenade
{
    /// <summary>
    /// One skin for the current resident, one submesh per distinct finish.
    /// Original renderers remain the authority for the wardrobe, grips, joints
    /// and contacts. The mesh never bakes a pose into the bind vertices.
    /// </summary>
    internal sealed partial class CityStreetWardrobe : IDisposable
    {
        private readonly List<(SkinnedMeshRenderer source, int shape)> movingShapes = new();
        private readonly List<SkinnedMeshRenderer> finishes = new();
        private readonly List<List<SkinnedMeshRenderer>> groups = new();
        private readonly MaterialPropertyBlock properties = new();
        private readonly SkinnedMeshRenderer skin;
        private Mesh full, reduced;
        private bool bound;
        private Transform[] fullBones, reducedBones;
        private readonly Material[] materials;
        private MeshRenderer snapshot;
        private Mesh pose;
        private int blinkSlot = -1;
        private Vector4 blinkTile;
        private bool shadowsOnly;

        internal bool Ready => skin != null;
        internal bool Reduced { get; private set; }
        internal int SavedVertices { get; private set; }
        internal int SavedBones { get; private set; }
        internal bool HasMesh(bool distant) => distant ? reduced : full;
        internal bool Visible => !shadowsOnly && (skin && skin.enabled && skin.isVisible ||
            snapshot && snapshot.enabled && snapshot.isVisible);

        internal static bool Readable(Mesh source)
        {
            if (!source || !source.isReadable || source.subMeshCount != 1 ||
                source.GetTopology(0) != MeshTopology.Triangles ||
                // One-influence vertices store the joint index and an implicit
                // weight of one. GetAllBoneWeights expands both layouts.
                !source.HasVertexAttribute(VertexAttribute.BlendIndices) ||
                !source.HasVertexAttribute(VertexAttribute.Normal) ||
                !source.HasVertexAttribute(VertexAttribute.TexCoord0)) return false;
            for (int i = 0; i < source.blendShapeCount; i++)
                if (source.GetBlendShapeFrameCount(i) != 1 || source.GetBlendShapeFrameWeight(i, 0) <= 0f) return false;
            return true;
        }

        internal static bool Eligible(SkinnedMeshRenderer part, SkinnedMeshRenderer first)
        {
            Mesh source = part.sharedMesh;
            if (!Readable(source) || part.shadowCastingMode != ShadowCastingMode.On || !part.sharedMaterial ||
                part.sharedMaterial.renderQueue > (int)RenderQueue.GeometryLast ||
                part.sharedMaterials.Length != 1) return false;
            return !first || part.quality == first.quality && part.receiveShadows == first.receiveShadows &&
                part.probeAnchor == first.probeAnchor && part.lightProbeUsage == first.lightProbeUsage &&
                part.reflectionProbeUsage == first.reflectionProbeUsage && part.gameObject.layer == first.gameObject.layer &&
                part.renderingLayerMask == first.renderingLayerMask &&
                source.HasVertexAttribute(VertexAttribute.Tangent) == first.sharedMesh.HasVertexAttribute(VertexAttribute.Tangent);
        }

        internal CityStreetWardrobe(Transform root, List<SkinnedMeshRenderer> sources)
        {
            CityNpcLod.Retain();
            if (sources.Count < 2) return;
            var slots = new Dictionary<(Material, Color, Texture, Vector4, float), int>();
            foreach (var part in sources)
            {
                part.GetPropertyBlock(properties);
                var tile = properties.GetVector("_BaseMap_ST");
                float detail = properties.GetFloat("_DetailNormalMapScale");
                var key = (part.sharedMaterial, properties.GetColor("_BaseColor"),
                    properties.GetTexture("_BaseMap"), tile, detail);
                if (!slots.TryGetValue(key, out int index))
                {
                    index = groups.Count;
                    slots.Add(key, index);
                    groups.Add(new());
                    finishes.Add(part);
                    // The face atlas changes tile on a blink. The same finish
                    // discriminator is used by DefaultNpcAppearance and Lit.
                    if (detail == -16f) { blinkSlot = index; blinkTile = tile; }
                }
                groups[index].Add(part);
            }

            materials = new Material[finishes.Count];
            for (int i = 0; i < materials.Length; i++) materials[i] = finishes[i].sharedMaterial;
            var first = sources[0];
            skin = Create<SkinnedMeshRenderer>(root, first);
            skin.rootBone = first.rootBone ? first.rootBone : root;
            skin.quality = first.quality;
            skin.skinnedMotionVectors = first.skinnedMotionVectors;
            skin.updateWhenOffscreen = false;
        }

        // Keep one renderer. A camera move may cross the threshold repeatedly,
        // but each version is built at most once for the current outfit.
        internal bool Select(bool distant)
        {
            if (!HasMesh(distant)) return false;
            if (bound && distant == Reduced) return true;
            skin.sharedMesh = distant ? reduced : full;
            skin.bones = distant ? reducedBones : fullBones;
            Reduced = distant;
            bound = true;
            return true;
        }

        private T Create<T>(Transform root, Renderer first) where T : Renderer
        {
            var go = new GameObject(typeof(T) == typeof(MeshRenderer) ? "Street pose" : "Street body")
                { layer = first.gameObject.layer };
            go.transform.SetParent(root, false);
            var result = go.AddComponent<T>();
            result.enabled = false;
            result.receiveShadows = first.receiveShadows;
            result.motionVectorGenerationMode = first.motionVectorGenerationMode;
            result.renderingLayerMask = first.renderingLayerMask;
            result.probeAnchor = first.probeAnchor;
            result.lightProbeUsage = first.lightProbeUsage;
            result.reflectionProbeUsage = first.reflectionProbeUsage;
            result.sharedMaterials = materials;
            for (int i = 0; i < finishes.Count; i++)
            {
                finishes[i].GetPropertyBlock(properties);
                result.SetPropertyBlock(properties, i);
            }
            return result;
        }

        internal void Show(bool live, bool cached, bool behind)
        {
            if (!skin) return;
            if (skin.enabled != live)
            {
                skin.updateWhenOffscreen = live;
                skin.enabled = live;
            }
            if (snapshot && snapshot.enabled != cached) snapshot.enabled = cached;
            if (shadowsOnly == behind) return;
            shadowsOnly = behind;
            skin.shadowCastingMode = behind ? ShadowCastingMode.ShadowsOnly : ShadowCastingMode.On;
            if (snapshot) snapshot.shadowCastingMode = skin.shadowCastingMode;
        }

        internal void Sample(bool cachePose)
        {
            for (int i = 0; i < movingShapes.Count; i++)
            {
                var (part, index) = movingShapes[i];
                float weight = part.GetBlendShapeWeight(index);
                if (skin.GetBlendShapeWeight(i) != weight) skin.SetBlendShapeWeight(i, weight);
            }
            if (blinkSlot >= 0)
            {
                finishes[blinkSlot].GetPropertyBlock(properties);
                var tile = properties.GetVector("_BaseMap_ST");
                if (tile != blinkTile)
                {
                    blinkTile = tile;
                    skin.SetPropertyBlock(properties, blinkSlot);
                    if (snapshot) snapshot.SetPropertyBlock(properties, blinkSlot);
                }
            }
            if (!cachePose) return;
            // Both renderers share the same local frame. Movement, a parent's
            // suspension and changes of heading still apply every frame.
            skin.BakeMesh(pose, false);
            pose.RecalculateBounds();
        }

        private void PrepareSnapshot()
        {
            pose = new Mesh { name = "Street pose" };
            pose.MarkDynamic();
            snapshot = Create<MeshRenderer>(skin.transform.parent, skin);
            snapshot.shadowCastingMode = skin.shadowCastingMode;
            snapshot.gameObject.AddComponent<MeshFilter>().sharedMesh = pose;
        }

        public void Dispose()
        {
            Show(false, false, false);
            if (snapshot) Release(snapshot.gameObject);
            if (pose) Release(pose);
            if (skin) Release(skin.gameObject);
            if (full) Release(full);
            if (reduced) Release(reduced);
            CityNpcLod.Release();
        }

        private static void Release(Object item)
        {
            if (Application.isPlaying) Object.Destroy(item);
            else Object.DestroyImmediate(item);
        }
    }
}
