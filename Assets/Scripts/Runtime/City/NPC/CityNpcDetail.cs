using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace BarPromenade
{
    /// <summary>
    /// The wardrobe is common to pedestrians, seated travellers, drivers and
    /// local residents. Only the City camera chooses a cheaper representation.
    /// Animation owners retain their clocks, contacts and authoritative rig.
    /// </summary>
    internal sealed partial class CityNpcDetail : IDisposable
    {
        private enum Level { Original, Combined, Pose, Outside }

        private readonly struct Part
        {
            internal readonly SkinnedMeshRenderer Skin;
            internal readonly bool Dynamic, Trim;
            internal readonly ShadowCastingMode Shadow;

            internal Part(SkinnedMeshRenderer skin)
            {
                Skin = skin;
                Dynamic = skin.updateWhenOffscreen;
                Shadow = skin.shadowCastingMode;
                string name = skin.name;
                // Relief on top of opaque surfaces, never the underlying
                // clothing, body, hair, silhouette or contact geometry.
                Trim = Shadow == ShadowCastingMode.On && (name.StartsWith("GEO_EarFold.", StringComparison.Ordinal) ||
                    name.StartsWith("CLO_", StringComparison.Ordinal) &&
                    (name.Contains("Button") || name.Contains("Pocket") || name.Contains("Eyestay") ||
                    name.Contains("KneePatch") || name.Contains("FrontBinding")));
            }
        }

        private static readonly List<CityNpcDetail> Active = new();
        // Retain a full view plus the previous side of a turn. Rotation
        // alone must not rebuild an outfit every few seconds.
        private const int RetainedLimit = 48;
        private static readonly List<CityNpcDetail> Retained = new(RetainedLimit);
        private static readonly Plane[] Planes = new Plane[6];
        private static int buildFrame = -1;
        internal static int LodActors { get; private set; }
        internal static int LodVerticesSaved { get; private set; }
        internal static int LodBonesSaved { get; private set; }
        private readonly NpcWardrobe wardrobe;
        private readonly Transform root;
        private readonly DefaultNpcBodyShape shape;
        private readonly DefaultNpcAppearance appearance;
        private readonly CharacterJointDeformation joints;
        private readonly Animator animator;
        private readonly List<Part> parts = new();
        private readonly List<SkinnedMeshRenderer> sources = new();
        private readonly List<Part> remainder = new();
        private CityPedestrianPresentation walker;
        private CityPedestrianAssetRegistry registry;
        private CityStreetWardrobe model;
        private CityNpcCrowd crowd;
        private bool instanced, incompatible;
        private Bounds drawBounds;
        private Renderer visibilityWitness;
        private IReadOnlyList<string> outfit;
        private Texture atlas;
        private string face, hair;
        private int selectionVersion;
        private Level level;
        private bool active, action, hidden, deferred, ownsAnimator, complete;
        private AnimatorCullingMode originalCulling;
        private float nextPose;
        private int lastCrowdDraw;
        internal bool Outside => level == Level.Outside;
        internal bool DistantPose => level == Level.Pose;
        internal bool Visible => instanced || model?.Visible == true;
        internal bool Instanced => instanced;
        internal bool CrowdPrepared => incompatible || crowd != null;
        internal bool CrowdReady => crowd?.Ready == true;
        internal CityNpcCrowd Crowd => crowd;
        internal Texture CrowdFamily => appearance && appearance.Faces.Count != 0 ? appearance.Faces[0].Atlas : null;
        internal float ProjectedDistanceSquared { get; private set; } = float.PositiveInfinity;

        internal CityNpcDetail(NpcWardrobe wardrobe)
        {
            this.wardrobe = wardrobe;
            var actor = wardrobe.GetComponent<VillageResidentPresentation>();
            root = actor && actor.ModelRoot ? actor.ModelRoot : wardrobe.transform;
            animator = actor ? actor.Animator : null;
            appearance = wardrobe.GetComponent<DefaultNpcAppearance>();
            shape = wardrobe.GetComponent<DefaultNpcBodyShape>();
            joints = wardrobe.GetComponent<CharacterJointDeformation>();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            current?.Dispose();
            Active.Clear();
            Retained.Clear();
            buildFrame = -1;
            LodActors = LodVerticesSaved = LodBonesSaved = 0;
        }

        internal void Register()
        {
            if (active || !wardrobe.isActiveAndEnabled) return;
            Active.Add(this);
            active = true;
        }

        internal void Unregister()
        {
            if (!active) return;
            active = false;
            Active.Remove(this);
            ResetMotion();
            ReleaseCrowd();
        }

        internal void Bind(CityPedestrianPresentation owner, CityPedestrianAssetRegistry assets)
        {
            Invalidate();
            walker = owner;
            registry = assets;
            Register();
        }

        internal void SetAction(bool value)
        {
            if (action == value) return;
            action = value;
            if (value && level != Level.Outside) SetLevel(Level.Original, false);
        }

        internal void ResetMotion()
        {
            requested = Request.None;
            action = false;
            ProjectedDistanceSquared = float.PositiveInfinity;
            SetLevel(Level.Original, false);
        }

        internal void CheckOutfit()
        {
            if (outfit != wardrobe.EquippedItemIds || atlas != wardrobe.Atlas) Invalidate();
        }

        internal void Invalidate()
        {
            SetLevel(Level.Original, false);
            ReleaseCrowd();
            requested = prefetched = Request.None;
            unsupported = false;
            incompatible = false;
            model?.Dispose();
            model = null;
            parts.Clear();
            sources.Clear();
            remainder.Clear();
            visibilityWitness = null;
        }

        public void Dispose()
        {
            Unregister();
            Invalidate();
            walker = null;
            registry = null;
        }

        internal static void PrepareCamera(Camera camera)
        {
#if BP_GRAPHICS_BENCH && !UNITY_EDITOR
            using var measured = new GraphicCosts.Scope(GraphicCosts.Work.StreetModels);
#endif
            LodActors = LodVerticesSaved = LodBonesSaved = 0;
            // Edit-mode previews may destroy an inactive hierarchy without
            // Unity delivering OnDisable to all of its components.
            if (!Application.isPlaying)
                for (int i = Active.Count - 1; i >= 0; i--)
                    if (!Active[i].root || !Active[i].wardrobe) Active[i].Dispose();
            if (!camera || camera.orthographic)
            {
                foreach (var npc in Active)
                {
                    npc.ProjectedDistanceSquared = float.PositiveInfinity;
                    npc.SetLevel(Level.Original, false);
                }
                return;
            }

            GeometryUtility.CalculateFrustumPlanes(camera, Planes);
            CityNpcCrowd.Begin();
            Vector3 eye = camera.transform.position;
            float zoom = Mathf.Max(1f, .57735027f / Mathf.Tan(camera.fieldOfView * .5f * Mathf.Deg2Rad));
            float shadow = GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset pipeline
                ? Mathf.Min(pipeline.shadowDistance, camera.farClipPlane) : camera.farClipPlane;
            // A person outside the camera may still cast a shadow into view.
            // Leave room for arms, leaning and seated poses around the model origin.
            float shadowLimit = shadow + 5f;
            float range = CityStreetViewRange.IsActive(camera) ? camera.farClipPlane + 5f : float.PositiveInfinity;
            float now = Time.time;
            foreach (var npc in Active)
            {
                Vector3 position = npc.root.position;
                float distance = (position - eye).sqrMagnitude;
                npc.ProjectedDistanceSquared = distance / (zoom * zoom);
                var bounds = new Bounds(position + Vector3.up * .85f, Vector3.one * 5f);
                bool inView = distance <= range * range && GeometryUtility.TestPlanesAABB(Planes, bounds);
                bool behind = !inView || distance < 100f * 100f && CityWallOcclusion.Hidden(bounds);
                npc.drawBounds = bounds;
                npc.Prepare(behind && distance > shadowLimit * shadowLimit, behind, now);
                if (current != null && npc.requested == Request.None && npc.walker &&
                    distance <= CityAmbientPedestrians.ReleaseRadius * CityAmbientPedestrians.ReleaseRadius)
                    npc.Anticipate(inView);
            }
            CityNpcCrowd.End(camera, now);
        }

        private void Prepare(bool outside, bool behind, float now)
        {
            requested = Request.None;
            if (level == Level.Outside && !outside && walker) walker.ResumeVisiblePose();
            if (Stale) Invalidate();

            bool combined = level is Level.Combined or Level.Pose;
            float enter = combined ? 8f : 10f;
            bool full = action || walker && (!walker.isActiveAndEnabled || walker.RequiresLiveStreetPose) ||
                ProjectedDistanceSquared < enter * enter;
            if (!outside && full)
            {
                SetLevel(Level.Original, false);
                return;
            }

            if (parts.Count == 0) CaptureParts();
            if (parts.Count == 0) return;
            // Some workplaces switch an entire crew through the original
            // renderers. A non-equipped garment observes their force-off bit
            // independently of this layer's overrides on the worn garment.
            if (outside || !parts[0].Skin.enabled || visibilityWitness && visibilityWitness.forceRenderingOff)
            {
                SetLevel(Level.Outside, false);
                return;
            }

            float poseDistance = level == Level.Pose ? 19f : 23f;
            bool far = ProjectedDistanceSquared > poseDistance * poseDistance;
            // Real game cameras only select a prepared variant. During
            // assembly retain the full source rig, including on a zoom.
            if (!unsupported && (model == null || !model.HasMesh(far && complete)))
            {
                if (current != null) requested = far ? Request.Far : Request.Full;
                else if (!Application.isPlaying || buildFrame != Time.frameCount)
                {
                    // Standalone previews can render without a City owner.
                    buildFrame = Time.frameCount;
                    BuildImmediate(new CityStreetWardrobe.Builder(), far);
                }
            }

            // If an unsupported part needs a live rig, keep the rest live too.
            // Never let a cached sleeve separate from an animated hand.
            bool cache = complete && far && model != null && model.HasMesh(true);
            if (model == null || !model.Select(cache))
            {
                SetLevel(Level.Original, false);
                return;
            }
            if (prefetched == (cache ? Request.PrefetchFar : Request.PrefetchFull)) prefetched = Request.None;
            SetLevel(cache ? Level.Pose : Level.Combined, behind);
            if (!cache) model.Sample(false);
            else if (behind) DrawPose(false, now);
            else CityNpcCrowd.Queue(this, now);
        }

        internal void RequestCrowd()
        {
            if (current == null) PrepareCrowd();
            else requested = Request.Crowd;
        }

        private void PrepareCrowd()
        {
            if (crowd != null) return;
            if (Retained.Count >= RetainedLimit)
            {
                CityNpcDetail oldest = null;
                foreach (var entry in Retained)
                    if (!entry.instanced && (oldest == null || entry.lastCrowdDraw < oldest.lastCrowdDraw))
                        oldest = entry;
                if (oldest == null) return;
                oldest.ReleaseCrowd();
            }
            crowd = new CityNpcCrowd(registry ? registry.transform : wardrobe.transform, appearance, sources);
            incompatible = !crowd.Ready;
            if (incompatible) { ReleaseCrowd(); return; }
            Retained.Add(this);
            lastCrowdDraw = Time.frameCount;
        }

        private void ReleaseCrowd()
        {
            if (crowd == null) return;
            Retained.Remove(this);
            crowd.Dispose();
            crowd = null;
        }

        internal void DrawPose(bool shared, float now)
        {
            if (!hidden && model.Reduced)
            {
                LodActors++;
                LodVerticesSaved += model.SavedVertices;
                LodBonesSaved += shared ? crowd.SavedBones : model.SavedBones;
            }
            bool refresh = instanced != shared || now >= nextPose;
            if (refresh)
            {
                if (deferred && joints && joints.gameObject.activeInHierarchy) joints.ApplyPose();
                if (!shared) model.Sample(true);
                model.Show(false, !shared, hidden);
                instanced = shared;
                nextPose = now + (ProjectedDistanceSquared > 45f * 45f ? .2f : .125f);
            }
            if (shared)
            {
                lastCrowdDraw = Time.frameCount;
                crowd.Submit(refresh, drawBounds);
            }
        }

        private void CaptureParts()
        {
            outfit = wardrobe.EquippedItemIds;
            atlas = wardrobe.Atlas;
            if (shape) selectionVersion = shape.SelectionVersion;
            if (appearance) { face = appearance.CurrentFaceId; hair = appearance.CurrentHairColorId; }
            // BodyRenderers can be only the coverable subset (children).
            // The permanent selection also includes eyes and uncovered hands.
            var body = appearance ? appearance.PermanentRenderers : wardrobe.BodyRenderers;
            for (int i = 0; i < body.Count; i++) Add(body[i]);
            var items = wardrobe.Items;
            for (int i = 0; i < items.Count; i++)
            {
                var item = items[i];
                if (wardrobe.IsEquipped(item.Id))
                {
                    for (int j = 0; j < item.Parts.Count; j++) Add(item.Parts[j].Renderer);
                }
                else if (!visibilityWitness && item.Parts.Count > 0) visibilityWitness = item.Parts[0].Renderer;
            }

            void Add(Renderer renderer)
            {
                if (renderer is SkinnedMeshRenderer skin && skin.enabled && skin.gameObject.activeInHierarchy)
                    parts.Add(new Part(skin));
            }
        }

        private void SetLevel(Level target, bool behind)
        {
            bool replaced = target is Level.Combined or Level.Pose;
            if (target == level && behind == hidden)
            {
                if (target == Level.Original || parts.Count == 0) return;
                var witness = replaced ? sources[0] : parts[0].Skin;
                if (witness && witness.forceRenderingOff) return;
            }
            if (target != level || hidden != behind)
            {
                instanced = false;
                nextPose = 0f;
            }
            level = target;
            hidden = behind;
            bool external = visibilityWitness && visibilityWitness.forceRenderingOff;
            if (replaced)
            {
                foreach (var part in sources)
                {
                    part.updateWhenOffscreen = false;
                    part.forceRenderingOff = true;
                }
            }
            foreach (var part in replaced ? remainder : parts)
            {
                var skin = part.Skin;
                if (!skin) continue;
                bool suppress = target == Level.Outside || target == Level.Pose && part.Trim;
                skin.updateWhenOffscreen = !suppress && part.Dynamic;
                skin.forceRenderingOff = suppress || external;
                skin.shadowCastingMode = behind && part.Shadow == ShadowCastingMode.On
                    ? ShadowCastingMode.ShadowsOnly : part.Shadow;
            }
            model?.Show(target == Level.Combined, target == Level.Pose && !instanced, behind);

            // The merged renderer isn't necessarily under the Animator. Manual
            // graph evaluations must still sample bones used by the pose cache.
            if (animator && replaced != ownsAnimator)
            {
                if (replaced) originalCulling = animator.cullingMode;
                animator.cullingMode = replaced ? AnimatorCullingMode.AlwaysAnimate : originalCulling;
                ownsAnimator = replaced;
            }
            if (joints)
            {
                bool defer = target is Level.Outside or Level.Pose;
                // Pause this NPC's LateUpdate only while we own its visual
                // sampling. Explicit contact evaluations remain callable.
                if (defer && !deferred && joints.enabled)
                {
                    deferred = true;
                    joints.enabled = false;
                }
                else if (!defer && deferred)
                {
                    deferred = false;
                    joints.enabled = true;
                    if (joints.isActiveAndEnabled) joints.ApplyPose();
                }
            }
        }
    }
}
