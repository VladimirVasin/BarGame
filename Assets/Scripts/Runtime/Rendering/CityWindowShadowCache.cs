using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;
using UnityEngine.Rendering.Universal.Internal;

namespace BarPromenade.Rendering
{
    // URP still owns allocation, light selection, filtering and receiver constants.
    // Cache only immutable depth. Each spot or point face keeps its actual
    // allocation, and every moving caster still renders on every camera draw.
    internal sealed class CityWindowShadowCache
    {
        // Changing the silhouette of one building must refresh the lamps
        // which reach it. It must not evict all the depth tiles as the
        // camera moves. A sleeping fixture can miss the whole journal; in
        // that case explicitly request a fresh bake.
        private static readonly Bounds[] Changed = new Bounds[64];
        internal static uint Revision { get; private set; }

        internal static void Invalidate(Bounds world)
        {
            Changed[Revision % (uint)Changed.Length] = world;
            unchecked { Revision++; }
        }

        internal static bool Untouched(uint revision, Vector3 position, float range)
        {
            if (unchecked(Revision - revision) > Changed.Length) return false;
            float limit = (range + .1f) * (range + .1f);
            while (revision != Revision)
            {
                if (Changed[revision % (uint)Changed.Length].SqrDistance(position) <= limit) return false;
                unchecked { revision++; }
            }
            return true;
        }

        // A nearby mast can point entirely into the shadow distance while
        // the unused half of its range sphere sticks out behind the lamp.
        // The farthest point of a truncated cone is either its apex or on
        // the outer cap. Include a guard around the cone for PCF taps.
        internal static bool SpotInside(Vector3 offset, Vector3 forward, float angle, float range, float distance)
        {
            if (angle <= 0f || angle >= 170f || distance <= .1f || forward.sqrMagnitude < .99f) return false;
            float limit = (distance - .1f) * (distance - .1f);
            float d2 = offset.sqrMagnitude;
            if (d2 >= limit) return false;

            float half = (.5f * angle + 5f) * Mathf.Deg2Rad;
            float cosine = Mathf.Cos(half);
            float axial = Vector3.Dot(offset, forward);
            float reach = Mathf.Sqrt(d2);
            if (axial < reach * cosine)
                reach = axial * cosine + Mathf.Sqrt(Mathf.Max(0f, d2 - axial * axial)) * Mathf.Sin(half);
            return d2 + range * (range + 2f * reach) < limit;
        }

        internal bool DebugBypass { get; set; }
        internal static bool DebugWindowsOnly { get; set; }
        internal enum Fixture { Window, Street, Stop, Industrial }

        internal readonly struct FixedSource
        {
            internal readonly Fixture Kind;
            private readonly Vector3 position;
            private readonly float range;
            private readonly CityShadowFootprint reach;

            internal FixedSource(Light light, Fixture kind)
            {
                Kind = kind;
                position = light.transform.position;
                range = light.range;
                reach = Reach(position, range);
            }

            private static CityShadowFootprint Reach(Vector3 center, float radius) =>
                new(new Bounds(center, Vector3.one * (2f * radius + .2f)));

            // Staging can reparent a bank after registration. Use the live
            // reach in that case, just as the slice key uses the live pose.
            internal ulong Stamp(Vector3 center, float radius) =>
                (position.Equals(center) && range == radius ? reach : Reach(center, radius)).Stamp;
        }

        // A lamp at the edge of the shadow distance can have a perfectly
        // stable, but incomplete, set of casters. Such depth belongs only
        // to the exact culling view that produced it, including zoom.
        internal readonly struct ShadowView
        {
            private readonly Matrix4x4 culling;
            private readonly Vector3 eye;
            private readonly float distance;

            internal ShadowView(Matrix4x4 culling, Vector3 eye, float distance)
            { this.culling = culling; this.eye = eye; this.distance = distance; }

            internal bool Matches(in ShadowView other) =>
                distance == other.distance && eye.Equals(other.eye) && culling.Equals(other.culling);
        }

        // Separate pools avoid reallocating RTHandles when URP repacks its
        // atlas. At full occupancy D32 storage is bounded by 32.5 MiB.
        private const int SmallEnd = 8, LowEnd = SmallEnd + 32, MediumEnd = LowEnd + 8, Limit = MediumEnd + 4;
        private static readonly int BiasId = Shader.PropertyToID("_ShadowBias");
        private static readonly int PositionId = Shader.PropertyToID("_LightPosition");
        private static readonly GlobalKeyword Punctual = GlobalKeyword.Create("_CASTING_PUNCTUAL_LIGHT_SHADOW");
        private readonly IReadOnlyDictionary<Light, FixedSource> fixtures;
        private ShadowView lastView;
        private readonly int[] hits = new int[4], builds = new int[4];
        private readonly Tile[] tiles = new Tile[Limit];
        private readonly Tile[] draw = new Tile[Limit];
        private readonly SelectPass select;
        private readonly ResolvePass resolve;
        private readonly Material copy;
        private List<short> indices;
        private int count, generation;
        private short skip;
        private bool selected;

        internal int Hits { get; private set; }
        internal int Builds { get; private set; }
        internal int WindowHits => hits[(int)Fixture.Window];
        internal int WindowBuilds => builds[(int)Fixture.Window];
        internal int StreetHits => hits[(int)Fixture.Street];
        internal int StreetBuilds => builds[(int)Fixture.Street];
        internal int StopHits => hits[(int)Fixture.Stop];
        internal int StopBuilds => builds[(int)Fixture.Stop];
        internal int IndustrialHits => hits[(int)Fixture.Industrial];
        internal int IndustrialBuilds => builds[(int)Fixture.Industrial];
        internal int PointFaceHits { get; private set; }
        internal int PointFaceBuilds { get; private set; }
        internal int ClippedHits { get; private set; }

        internal CityWindowShadowCache(IReadOnlyDictionary<Light, FixedSource> lights)
        {
            fixtures = lights;
            select = new SelectPass(this);
            resolve = new ResolvePass(this);
            Shader shader = Resources.Load<Shader>("Shaders/CityWindowShadowDepth");
            if (shader && shader.isSupported) copy = CoreUtils.CreateEngineMaterial(shader);
        }

        internal void Enqueue(ScriptableRenderer renderer)
        {
            if (DebugBypass || !copy || !Layout.Supported || renderer is not UniversalRenderer) return;
            renderer.EnqueuePass(select);
            renderer.EnqueuePass(resolve);
        }

        internal void Dispose()
        {
            Restore();
            foreach (var tile in tiles) tile?.Depth.Release();
            CoreUtils.Destroy(copy);
        }

        // This narrow adapter is specific to URP 17.7. There is no public API
        // to get the actual (possibly downscaled and repacked) atlas rectangles.
        private static class Layout
        {
            private const BindingFlags Fields = BindingFlags.Instance | BindingFlags.NonPublic;
            private static readonly FieldInfo Group = typeof(UniversalShadowData).GetField("shadowPassGroup", Fields);
            private static readonly PropertyInfo Additional = Group?.FieldType.GetProperty("additionalLightShadowmapPass", Fields);
            private static FieldInfo Field(string name) => typeof(AdditionalLightsShadowCasterPass).GetField(name, Fields);
            private static readonly FieldInfo Indices = Field("m_ShadowSliceToAdditionalLightIndex");
            private static readonly FieldInfo Faces = Field("m_GlobalShadowSliceIndexToPerLightShadowSliceIndex");
            private static readonly FieldInfo Mode = Field("m_ShadowPassMode");
            private static readonly object DrawGeometry = Mode?.FieldType.IsEnum == true &&
                System.Enum.IsDefined(Mode.FieldType, "DrawGeometry") ? System.Enum.Parse(Mode.FieldType, "DrawGeometry") : null;
            private static readonly FieldInfo Visible = Field("m_AdditionalLightIndexToVisibleLightIndex");
            private static readonly FieldInfo Params = Field("m_AdditionalLightIndexToShadowParams");
            private static readonly FieldInfo Slices = Field("m_AdditionalLightsShadowSlices");

            internal static bool Supported => Additional != null && Indices != null && Faces != null &&
                DrawGeometry != null && Visible != null &&
                Params != null && Slices != null && Application.unityVersion.StartsWith("6000.7.", System.StringComparison.Ordinal);

            internal static bool Read(UniversalShadowData data, out List<short> indices,
                out List<byte> faces, out short[] visible, out Vector4[] parameters, out ShadowSliceData[] slices)
            {
                object group = Group.GetValue(data);
                object pass = group == null ? null : Additional.GetValue(group);
                if (pass != null && !DrawGeometry.Equals(Mode.GetValue(pass))) pass = null;
                indices = pass == null ? null : Indices.GetValue(pass) as List<short>;
                faces = pass == null ? null : Faces.GetValue(pass) as List<byte>;
                visible = pass == null ? null : Visible.GetValue(pass) as short[];
                parameters = pass == null ? null : Params.GetValue(pass) as Vector4[];
                slices = pass == null ? null : Slices.GetValue(pass) as ShadowSliceData[];
                return indices != null && indices.Count >= 2 && faces?.Count == indices.Count && visible != null && parameters != null &&
                    slices != null && slices.Length >= indices.Count;
            }
        }

        private sealed class Tile
        {
            internal readonly RTHandle Depth;
            internal Tile(int size) => Depth = RTHandles.Alloc(size, size, depthBufferBits: DepthBits.Depth32,
                colorFormat: UnityEngine.Experimental.Rendering.GraphicsFormat.None,
                filterMode: FilterMode.Point, name: "City fixed fixture depth");
            internal Light Light;
            internal Fixture Kind;
            internal byte Face;
            internal bool Point;
            internal int CullingMask, CameraMask;
            internal uint Layers;
            internal uint Revision;
            internal ShadowSliceData Slice;
            internal Vector4 Bias, Position;
            internal float Slope;
            internal int Used, Index;
            internal ulong Stamp;
            internal ShadowView View;
            internal bool Complete;
            internal short Original;
            internal TextureHandle Source;
            internal RendererListHandle Dynamic;
            internal bool Ready;
        }

        // The graph records both passes before executing either. Only bypass
        // entries for which the replacement draw was successfully recorded.
        // Use an existing empty entry so the native loop takes its normal
        // skip path. Leave at least one real slice for URP's keyword setup.
        private sealed class SelectPass : ScriptableRenderPass
        {
            private sealed class Data { internal CityWindowShadowCache Cache; }
            private readonly CityWindowShadowCache cache;
            internal SelectPass(CityWindowShadowCache cache)
            { this.cache = cache; renderPassEvent = RenderPassEvent.BeforeRenderingShadows; }

            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
            {
                cache.Restore();
                cache.count = 0;
                using var builder = graph.AddUnsafePass<Data>("Select fixed City shadows", out var data);
                data.Cache = cache;
                builder.AllowGlobalStateModification(true);
                builder.AllowPassCulling(false);
                builder.SetRenderFunc(static (Data d, UnsafeGraphContext _) => d.Cache.Select());
            }
        }

        private void Select()
        {
            if (count == 0) return;
            selected = true;
            for (int i = 0; i < count; i++) indices[draw[i].Index] = skip;
        }

        internal void Restore()
        {
            if (!selected) return;
            for (int i = 0; i < count; i++)
                if (draw[i].Index < indices.Count && indices[draw[i].Index] == skip)
                    indices[draw[i].Index] = draw[i].Original;
            selected = false;
        }

        private sealed class ResolvePass : ScriptableRenderPass
        {
            private readonly CityWindowShadowCache cache;
            internal ResolvePass(CityWindowShadowCache cache)
            { this.cache = cache; renderPassEvent = RenderPassEvent.AfterRenderingShadows; }

            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame) => cache.Record(graph, frame);
        }

        private sealed class StaticData
        {
            internal Tile Tile;
            internal RendererListHandle List;
            internal CityWindowShadowCache Cache;
        }

        private sealed class CompositeData
        {
            internal CityWindowShadowCache Cache;
            internal Matrix4x4 View, Projection;
            internal Rect Viewport;
        }

        private void Record(RenderGraph graph, ContextContainer frame)
        {
            var shadows = frame.Get<UniversalShadowData>();
            var atlas = frame.Get<UniversalResourceData>().additionalShadowsTexture;
            if (!shadows.supportsAdditionalLightShadows || !atlas.IsValid() ||
                atlas.Equals(graph.defaultResources.defaultShadowTexture) ||
                !Layout.Read(shadows, out indices, out var faces, out var visible, out var parameters, out var slices)) return;
            skip = -1;
            for (short i = 0; i < parameters.Length; i++)
                if (parameters[i].x == 0f && parameters[i].w == -1f) { skip = i; break; }
            if (skip < 0) return;
            var lights = frame.Get<UniversalLightData>().visibleLights;
            var rendering = frame.Get<UniversalRenderingData>();
            var camera = frame.Get<UniversalCameraData>();
            Vector3 eye = camera.camera.transform.position;
            var view = new ShadowView(camera.camera.cullingMatrix, eye, camera.maxShadowDistance);
            bool stationary = view.Matches(lastView);
            lastView = view;
            // URP enables soft filtering from the slices it actually draws.
            // Reserve a real soft slice when present, preferably on a moving
            // light which cannot be cached anyway. Keep native constants too.
            int native = -1;
            for (int i = 0; i < indices.Count; i++)
            {
                int id = indices[i];
                if ((uint)id >= visible.Length || id >= parameters.Length || parameters[id].x <= .0001f ||
                    parameters[id].w < 0f || (uint)visible[id] >= lights.Length) continue;
                Light source = lights[visible[id]].light;
                if (!source || source.shadows == LightShadows.None) continue;
                if (native < 0) native = i;
                if (source.shadows != LightShadows.Soft) continue;
                native = i;
                if (!fixtures.ContainsKey(source)) break;
            }
            if (native < 0) return;
            bool layerTest = UniversalRenderPipeline.asset.useRenderingLayers;
            int cameraMask = camera.camera.cullingMask;
            int buildBudget = DebugWindowsOnly ? 1 : 2;
            generation++;
            for (int i = 0; i < indices.Count && count < Limit; i++)
            {
                if (i == native) continue;
                short id = indices[i];
                if (id < 0 || id >= visible.Length || id >= parameters.Length || parameters[id].x <= .0001f ||
                    parameters[id].w < 0f) continue;
                int index = visible[id];
                if ((uint)index >= lights.Length) continue;
                var light = lights[index];
                Light source = light.light;
                if (!source || source.shadows == LightShadows.None || !fixtures.TryGetValue(source, out FixedSource lamp)) continue;
                Fixture kind = lamp.Kind;
                if (DebugWindowsOnly && (kind != Fixture.Window || slices[i].resolution != 256 ||
                    source.shadows != LightShadows.Hard || source.type != LightType.Spot)) continue;
                // Use the actual per-light face index, never just the first
                // slice. Uncached or incomplete faces stay in URP's own loop.
                bool point = light.lightType == LightType.Point;
                byte face = faces[i];
                if ((!point && light.lightType != LightType.Spot) || face >= (point ? 6 : 1) ||
                    parameters[id].w + face != i) continue;
                Vector3 position = light.localToWorldMatrix.GetColumn(3);
                Vector3 offset = position - eye;
                bool complete = offset.magnitude + light.range < camera.maxShadowDistance ||
                    (!point && SpotInside(offset, ((Vector3)light.localToWorldMatrix.GetColumn(2)).normalized, light.spotAngle,
                        light.range, camera.maxShadowDistance));
                // Let URP draw clipped lights while moving. Rebuilding them on
                // every pan would steal the limited bake budget from full tiles.
                if (!complete && (!stationary || DebugWindowsOnly)) continue;
                var slice = slices[i];
                int size = slice.resolution;
                var tile = Find(source, face, size, buildBudget > 0);
                if (tile == null || tile.Used == generation) continue;
                Vector4 bias = ShadowUtils.GetShadowBias(ref light, index, shadows, slice.projectionMatrix, size);
                float slope = ShadowUtils.GetSlopeScaleDepthBias(ref light, shadows, index);
                uint layers = layerTest ? (uint)source.renderingLayerMask : uint.MaxValue;
                ulong stamp = lamp.Stamp(position, light.range);
                bool hit = tile.Ready && tile.Light == source && tile.Face == face && tile.Point == point &&
                    tile.CullingMask == source.cullingMask && tile.CameraMask == cameraMask &&
                    tile.Layers == layers && tile.Stamp == stamp && tile.Complete == complete &&
                    (complete || view.Matches(tile.View)) &&
                    tile.Slice.viewMatrix.Equals(slice.viewMatrix) && tile.Slice.projectionMatrix.Equals(slice.projectionMatrix) &&
                    tile.Bias.Equals(bias) && tile.Slope == slope && tile.Depth.rt.IsCreated() &&
                    Untouched(tile.Revision, position, light.range);
                if (!hit && buildBudget <= 0) continue;
                tile.Light = source;
                tile.Kind = kind;
                tile.Face = face;
                tile.Point = point;
                tile.CullingMask = source.cullingMask;
                tile.CameraMask = cameraMask;
                tile.Layers = layers;
                tile.Used = generation;
                tile.Slice = slice;
                tile.Position = new Vector4(position.x, position.y, position.z, 1f);
                tile.Stamp = stamp;
                tile.Revision = Revision;
                tile.Bias = bias;
                tile.Slope = slope;
                tile.Index = i;
                tile.Original = id;
                tile.Source = graph.ImportTexture(tile.Depth);
                var settings = new ShadowDrawingSettings(rendering.cullResults, index)
                {
                    useRenderingLayerMaskTest = layerTest,
                    objectsFilter = ShadowObjectsFilter.DynamicOnly
                };
                tile.Dynamic = graph.CreateShadowRendererList(ref settings);
                if (!hit)
                {
                    tile.Ready = false;
                    tile.Complete = complete;
                    tile.View = view;
                    buildBudget -= size > 256 ? 2 : 1;
                    settings.objectsFilter = ShadowObjectsFilter.StaticOnly;
                    using var writer = graph.AddRasterRenderPass<StaticData>("Bake fixed City depth", out var data);
                    data.Tile = tile;
                    data.Cache = this;
                    data.List = graph.CreateShadowRendererList(ref settings);
                    writer.UseRendererList(data.List);
                    writer.SetRenderAttachmentDepth(tile.Source, AccessFlags.WriteAll);
                    writer.AllowGlobalStateModification(true);
                    writer.AllowPassCulling(false);
                    writer.SetRenderFunc(static (StaticData d, RasterGraphContext ctx) =>
                    {
                        ctx.cmd.ClearRenderTarget(RTClearFlags.Depth, Color.clear, 1f, 0);
                        int resolution = d.Tile.Slice.resolution;
                        ctx.cmd.SetViewport(new Rect(0, 0, resolution, resolution));
                        // An unavailable list must not make cleared depth
                        // reusable by the following frames.
                        RendererList list = d.List;
                        if (!list.isValid) return;
                        Draw(ctx.cmd, d.Tile, list);
                        d.Tile.Ready = true;
                        d.Cache.Builds++;
                        d.Cache.builds[(int)d.Tile.Kind]++;
                        if (d.Tile.Point) d.Cache.PointFaceBuilds++;
                    });
                }
                else
                {
                    Hits++;
                    hits[(int)kind]++;
                    if (point) PointFaceHits++;
                    if (!complete) ClippedHits++;
                }
                draw[count++] = tile;
            }
            if (count == 0) return;
            using var builder = graph.AddRasterRenderPass<CompositeData>("Overlay moving City casters", out var pass);
            pass.Cache = this;
            pass.View = camera.GetViewMatrix();
            pass.Projection = camera.GetProjectionMatrix();
            pass.Viewport = camera.camera.pixelRect;
            for (int i = 0; i < count; i++)
            {
                builder.UseRendererList(draw[i].Dynamic);
                builder.UseTexture(draw[i].Source);
            }
            builder.SetRenderAttachmentDepth(atlas, AccessFlags.ReadWrite);
            builder.AllowGlobalStateModification(true);
            builder.AllowPassCulling(false);
            builder.SetRenderFunc(static (CompositeData d, RasterGraphContext ctx) =>
            {
                var cache = d.Cache;
                cache.Restore();
                for (int i = 0; i < cache.count; i++)
                {
                    var tile = cache.draw[i];
                    ctx.cmd.SetViewport(new Rect(tile.Slice.offsetX, tile.Slice.offsetY, tile.Slice.resolution, tile.Slice.resolution));
                    Blitter.BlitTexture(ctx.cmd, (RTHandle)tile.Source, new Vector4(1, 1, 0, 0), cache.copy, 0);
                    Draw(ctx.cmd, tile, tile.Dynamic);
                }
                ctx.cmd.SetViewProjectionMatrices(d.View, d.Projection);
                ctx.cmd.SetViewport(d.Viewport);
            });
        }

        private Tile Find(Light light, byte face, int size, bool allocate)
        {
            int first, end;
            switch (size)
            {
                case 128: first = 0; end = SmallEnd; break;
                case 256: first = SmallEnd; end = DebugWindowsOnly ? SmallEnd + 16 : LowEnd; break;
                case 512: first = LowEnd; end = MediumEnd; break;
                case 1024: first = MediumEnd; end = Limit; break;
                default: return null;
            }
            int oldest = -1;
            for (int i = first; i < end; i++)
            {
                var tile = tiles[i];
                if (tile == null) return allocate ? tiles[i] = new Tile(size) : null;
                if (tile.Light == light && tile.Face == face) return tile;
                if (tile.Used < generation - 1 && (oldest < 0 || tile.Used < tiles[oldest].Used)) oldest = i;
            }
            return allocate && oldest >= 0 ? tiles[oldest] : null;
        }

        private static void Draw(RasterCommandBuffer cmd, Tile tile, RendererList list)
        {
            if (!list.isValid) return;
            cmd.SetKeyword(Punctual, true);
            cmd.SetGlobalVector(BiasId, tile.Bias);
            cmd.SetGlobalVector(PositionId, tile.Position);
            cmd.SetGlobalDepthBias(1f, tile.Slope);
            cmd.SetViewProjectionMatrices(tile.Slice.viewMatrix, tile.Slice.projectionMatrix);
            cmd.DrawRendererList(list);
            cmd.DisableScissorRect();
            cmd.SetGlobalDepthBias(0f, 0f);
            cmd.SetKeyword(Punctual, false);
        }
    }
}
