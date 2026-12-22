using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;
using Surface = BarPromenade.CityNpcCrowdSkin.Surface;
using Pose = BarPromenade.CityNpcCrowdSkin.Pose;

namespace BarPromenade
{
    /// <summary>
    /// A shared GPU skin per compatible set of surfaces. Sparse views
    /// keep the ordinary cached renderer. Close-ups and shadows-only views
    /// always retain the original path.
    /// </summary>
    internal sealed class CityNpcCrowd : IDisposable
    {
        private const int Limit = 32;
        // The crosswalk's five actors saved only four section draws. In the
        // wider view eight actors saved ten. Leave a one-actor margin when
        // a walker briefly crosses the frustum edge.
        private const int EnterCrowd = 8, KeepCrowd = 7;
        private static readonly int BaseMap = Shader.PropertyToID("_BaseMap");
        private static readonly int Tile = Shader.PropertyToID("_BaseMap_ST");
        private static readonly int Pigment = Shader.PropertyToID("_BaseColor");
        private static readonly int Detail = Shader.PropertyToID("_DetailNormalMapScale");
        private static readonly int FrameData = Shader.PropertyToID("_StreetFrames");
        private static readonly int FrameOffset = Shader.PropertyToID("_StreetOffset");
        private static readonly int MorphData = Shader.PropertyToID("_StreetMorphs");
        private static readonly int WeightOffset = Shader.PropertyToID("_StreetWeights");
        private static readonly List<CityNpcDetail> Pending = new(Limit);
        private static readonly List<Batch> Batches = new();
        private static readonly List<Batch> Submitted = new();
        private static readonly Dictionary<Material, Material> Materials = new();
        private static readonly MaterialPropertyBlock Properties = new();
        private static Material shaderAsset;
        private static bool requested;
        private static int buildFrame = -1;

        // Last primary City camera, counted at submission (not registration).
        internal static int Actors { get; private set; }
        internal static int Groups { get; private set; }
        internal static int Instances { get; private set; }
        internal static int SingleDraws { get; private set; }
        internal static int PoseHits { get; private set; }
        internal static int PoseWrites { get; private set; }
        internal static int SharedHits { get; private set; }
        internal static int SharedPoseHits { get; private set; }
        internal static int GaitHits => CityStreetGait.Hits;
        internal static int GaitMisses => CityStreetGait.Misses;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            foreach (var batch in Batches) batch.Dispose();
            Batches.Clear();
            ReleaseMaterials();
            requested = false;
            shaderAsset = null;
            buildFrame = -1;
            Begin();
        }

        internal static void Begin()
        {
            Pending.Clear();
            Submitted.Clear();
            Actors = Groups = Instances = SingleDraws = PoseHits = PoseWrites = SharedHits = SharedPoseHits = 0;
        }

        internal static void Queue(CityNpcDetail body, float now)
        {
            if (Pending.Count < Limit && Application.isPlaying && SystemInfo.supportsInstancing &&
                SystemInfo.supportsComputeShaders && SystemInfo.graphicsShaderLevel >= 45)
                Pending.Add(body);
            else body.DrawPose(false, now);
        }

        internal static void WarmMaterial()
        {
            if (requested) return;
            requested = true;
            shaderAsset = Resources.Load<Material>("Shaders/CityNpcCrowdMaterial");
        }

        internal static void End(Camera camera, float now)
        {
            int minimum = EnterCrowd;
            if (Pending.Count >= KeepCrowd)
                foreach (var actor in Pending)
                    if (actor.Instanced) { minimum = KeepCrowd; break; }
            if (Pending.Count >= minimum) WarmMaterial();

            bool instancing = Pending.Count >= minimum && shaderAsset && shaderAsset.shader.isSupported;
            int peers = 0;
            if (instancing)
            {
                foreach (var actor in Pending)
                {
                    if (!actor.CrowdPrepared && buildFrame != Time.frameCount && HasPeer(actor))
                    {
                        // Bound construction after a camera cut or wave of arrivals.
                        buildFrame = Time.frameCount;
                        actor.RequestCrowd();
                    }
                }
                // Identify real overlap before submitting any single sections.
                foreach (var actor in Pending) actor.Crowd?.CountSections(1);
                foreach (var actor in Pending)
                    if (actor.CrowdReady && actor.Crowd.HasSharedSection()) peers++;
            }
            foreach (var actor in Pending)
                actor.DrawPose(peers >= minimum && actor.CrowdReady && actor.Crowd.HasSharedSection(), now);
            if (instancing)
                foreach (var actor in Pending) actor.Crowd?.CountSections(-1);
            foreach (var batch in Submitted) batch.Draw(camera);
            Submitted.Clear();
            Pending.Clear();
        }

        private static bool HasPeer(CityNpcDetail actor)
        {
            var family = actor.CrowdFamily;
            foreach (var other in Pending)
                if (actor != other && family == other.CrowdFamily) return true;
            return false;
        }

        private void CountSections(int step)
        {
            foreach (var section in sections) section.Batch.Candidates += step;
        }

        private bool HasSharedSection()
        {
            foreach (var section in sections)
                if (section.Batch.Candidates > 1) return true;
            return false;
        }

        private readonly Transform root;
        private readonly List<Binding> sections = new();
        private int lastSubmission = -2;
        private Matrix4x4 previous;
        internal bool Ready => sections.Count > 0;
        internal int SavedBones { get; private set; }

        // RenderMeshInstanced recognises these two field names. The current
        // and previous owner frames correspond to the old MeshRenderer path.
        private struct Instance
        {
            public Matrix4x4 objectToWorld;
            public Matrix4x4 prevObjectToWorld;
        }

        internal CityNpcCrowd(Transform root, DefaultNpcAppearance appearance, List<SkinnedMeshRenderer> sources)
        {
            this.root = root;
            var groups = new Dictionary<(Material material, Texture atlas, int region, float detail), List<Surface>>();
            foreach (var source in sources)
            {
                var material = source.sharedMaterial;
                var mesh = source.sharedMesh;
                if (!material || material.shader.name != "Bar Promenade/Lit" ||
                    !material.IsKeywordEnabled("_ENVIRONMENTREFLECTIONS_OFF") ||
                    material.IsKeywordEnabled("_NORMALMAP") != material.IsKeywordEnabled("_METALLICSPECGLOSSMAP") ||
                    !mesh.HasVertexAttribute(VertexAttribute.Tangent) || !source.receiveShadows ||
                    source.quality is SkinQuality.Bone1 or SkinQuality.Bone2) return;
                foreach (byte count in CityNpcLod.Read(mesh).Counts)
                    if (count == 0 || count > 4) return;

                source.GetPropertyBlock(Properties);
                var texture = Properties.GetTexture(BaseMap) ?? material.GetTexture(BaseMap);
                float detail = Properties.HasFloat(Detail) ? Properties.GetFloat(Detail) : material.GetFloat(Detail);
                // Preserve the individual's face and blink tiles. Other male
                // tiles use the shared fabric and skin area of that same atlas.
                bool face = detail == -16f;
                if (!face && Properties.HasVector(Tile) && Properties.GetVector(Tile) != new Vector4(1f, 1f, 0f, 0f))
                    return;
                if (!face && appearance) texture = appearance.StreetSurfaceAtlas(texture);
                int region = face ? 0 : source.name.StartsWith("GEO_", StringComparison.Ordinal) ? 1 : 2;
                var key = (material, texture, region, detail);
                if (!groups.TryGetValue(key, out var parts)) groups.Add(key, parts = new());
                // Read shader values directly. SetColor has already applied
                // the project's colour-space conversion to this vector.
                Vector4 color = Properties.HasVector(Pigment) ? Properties.GetVector(Pigment) : Vector4.one;
                parts.Add(new Surface(source, color, CityNpcLod.Geometry(source)));
            }
            foreach (var pair in groups)
            {
                var key = pair.Key;
                var first = pair.Value[0].Source;
                Batch batch = null;
                foreach (var candidate in Batches)
                    if (candidate.Matches(pair.Value, key.material, key.atlas, key.detail))
                    {
                        batch = candidate;
                        break;
                    }
                if (batch == null)
                {
                    batch = new Batch(pair.Value, key.material, key.atlas, key.detail);
                    Batches.Add(batch);
                }
                sections.Add(new Binding(batch, new Pose(batch.Skin, pair.Value), first, key.region == 0));
                SavedBones += batch.Skin.SavedBones;
                batch.Users++;
            }
        }

        private sealed class Binding
        {
            internal readonly Batch Batch;
            internal readonly Pose Pose;
            private readonly SkinnedMeshRenderer face;

            internal Binding(Batch batch, Pose pose, SkinnedMeshRenderer first, bool isFace)
            {
                Batch = batch;
                Pose = pose;
                if (isFace) face = first;
            }

            internal void Sample(Matrix4x4 inverse)
            {
                Vector4 tile = new(1f, 1f, 0f, 0f);
                if (face)
                {
                    face.GetPropertyBlock(Properties);
                    if (Properties.HasVector(Tile)) tile = Properties.GetVector(Tile);
                }
                Pose.Sample(inverse, tile);
            }
        }

        internal void Submit(bool sample, Bounds bounds)
        {
            Actors++;
            Matrix4x4 transform = root.localToWorldMatrix;
            Matrix4x4 inverse = sample ? root.worldToLocalMatrix : default;
            var instance = new Instance { objectToWorld = transform,
                prevObjectToWorld = lastSubmission + 1 == Time.frameCount ? previous : transform };
            foreach (var section in sections)
            {
                if (sample) section.Sample(inverse);
                section.Batch.Add(section.Pose, instance, bounds);
            }
            previous = transform;
            lastSubmission = Time.frameCount;
        }

        public void Dispose()
        {
            foreach (var section in sections)
            {
                var batch = section.Batch;
                batch.Forget(section.Pose);
                if (--batch.Users != 0) continue;
                Batches.Remove(batch);
                batch.Dispose();
            }
            sections.Clear();
            if (Batches.Count == 0) ReleaseMaterials();
        }

        private static void ReleaseMaterials()
        {
            foreach (var item in Materials.Values) if (item) Object.Destroy(item);
            Materials.Clear();
            CityNpcCrowdSkin.ClearScratch();
        }

        private sealed class Batch : IDisposable
        {
            private readonly Mesh[] geometry;
            private readonly Vector4[] pigment;
            private readonly Material source;
            private readonly Texture texture;
            private readonly float detail;
            private readonly MaterialPropertyBlock block = new();
            private readonly Instance[] transforms = new Instance[Limit];
            private readonly Vector4[] offsets = new Vector4[Limit];
            private readonly Pose[] cache = new Pose[Limit];
            private readonly int[] revisions = new int[Limit];
            private readonly RenderParams parameters;
            private GraphicsBuffer frames;
            private Vector4[] rows;
            private int count, palettes;
            private bool dirty;
            private Bounds bounds;
            internal readonly CityNpcCrowdSkin Skin;
            internal int Users;
            internal int Candidates;

            internal Batch(List<Surface> parts, Material material, Texture atlas, float scale)
            {
                source = material;
                texture = atlas;
                detail = scale;
                geometry = new Mesh[parts.Count];
                pigment = new Vector4[parts.Count];
                for (int i = 0; i < parts.Count; i++)
                {
                    geometry[i] = parts[i].Geometry;
                    pigment[i] = parts[i].Pigment;
                }
                Skin = new CityNpcCrowdSkin(parts);
                Skin.Upload();
                if (!Materials.TryGetValue(material, out var shared))
                {
                    shared = new Material(shaderAsset);
                    shared.CopyPropertiesFromMaterial(material);
                    shared.enableInstancing = true;
                    if (material.IsKeywordEnabled("_NORMALMAP")) shared.EnableKeyword("NPC_DETAIL");
                    Materials.Add(material, shared);
                }
                var first = parts[0].Source;
                parameters = new RenderParams(shared)
                {
                    matProps = block, layer = first.gameObject.layer, renderingLayerMask = first.renderingLayerMask,
                    receiveShadows = true, shadowCastingMode = ShadowCastingMode.On,
                    motionVectorMode = first.motionVectorGenerationMode,
                    lightProbeUsage = first.lightProbeUsage, reflectionProbeUsage = first.reflectionProbeUsage
                };
                if (atlas) block.SetTexture(BaseMap, atlas);
                block.SetColor(Pigment, Color.white);
                block.SetVector(Tile, new Vector4(1f, 1f, 0f, 0f));
                block.SetFloat(Detail, scale);
                block.SetBuffer(MorphData, Skin.Morphs);
                block.SetFloat(WeightOffset, Skin.WeightOffset);
            }

            internal bool Matches(List<Surface> parts, Material material, Texture atlas, float scale)
            {
                var first = parts[0].Source;
                if (source != material || texture != atlas || scale != detail || parts.Count != geometry.Length ||
                    parameters.layer != first.gameObject.layer || parameters.renderingLayerMask != first.renderingLayerMask ||
                    parameters.motionVectorMode != first.motionVectorGenerationMode ||
                    parameters.lightProbeUsage != first.lightProbeUsage || parameters.reflectionProbeUsage != first.reflectionProbeUsage)
                    return false;
                for (int i = 0; i < parts.Count; i++)
                    if (geometry[i] != parts[i].Geometry || !pigment[i].Equals(parts[i].Pigment)) return false;
                return true;
            }

            internal void Add(Pose pose, Instance transform, Bounds actorBounds)
            {
                if (count == 0)
                {
                    Submitted.Add(this);
                    bounds = actorBounds;
                }
                else
                {
                    SharedHits++;
                    bounds.Encapsulate(actorBounds);
                }
                transforms[count] = transform;
                // Exact sharing only. A hand or sole displaced by even one
                // joint needs its own palette, including on the same clip.
                int frame = 0;
                for (; frame < palettes; frame++)
                    if (pose.Rows.AsSpan().SequenceEqual(cache[frame].Rows)) break;
                offsets[count++] = new Vector4(frame * Skin.Stride, 0f, 0f, 0f);
                if (frame < palettes)
                {
                    SharedPoseHits++;
                    PoseHits++;
                    return;
                }

                palettes++;
                if (cache[frame] == pose && revisions[frame] == pose.Revision)
                {
                    PoseHits++;
                    return;
                }
                cache[frame] = pose;
                revisions[frame] = pose.Revision;
                PoseWrites++;
                dirty = true;
            }

            internal void Draw(Camera camera)
            {
                int size = Skin.Stride * palettes;
                if (frames == null || frames.count < size)
                {
                    frames?.Dispose();
                    int capacity = Skin.Stride * Mathf.NextPowerOfTwo(palettes);
                    rows = new Vector4[capacity];
                    frames = new GraphicsBuffer(GraphicsBuffer.Target.Structured, capacity, 16);
                    block.SetBuffer(FrameData, frames);
                    dirty = true;
                }
                if (dirty)
                {
                    for (int i = 0; i < palettes; i++) cache[i].Rows.CopyTo(rows, i * Skin.Stride);
                    frames.SetData(rows, 0, 0, size);
                    dirty = false;
                }

                var settings = parameters;
                settings.camera = camera;
                settings.worldBounds = bounds;
                block.SetVectorArray(FrameOffset, offsets);
                if (count > 1)
                {
                    Graphics.RenderMeshInstanced(settings, Skin.Geometry, 0, transforms, count);
                    Groups++;
                    Instances += count;
                }
                else
                {
                    Graphics.RenderMesh(settings, Skin.Geometry, 0, transforms[0].objectToWorld, transforms[0].prevObjectToWorld);
                    SingleDraws++;
                }
                count = palettes = 0;
            }

            internal void Forget(Pose pose)
            {
                for (int i = 0; i < cache.Length; i++) if (cache[i] == pose) cache[i] = null;
            }

            public void Dispose()
            {
                frames?.Dispose();
                Skin.Morphs.Dispose();
                if (Skin.Geometry) Object.Destroy(Skin.Geometry);
            }
        }
    }
}
