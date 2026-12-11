using System;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RendererUtils;
using UnityEngine.Rendering.Universal;

namespace BarPromenade.Rendering
{
    // A sharp transient mask drives the glass and pulse. Only softened emitter light
    // and its moving trail survive between frames, at quarter mask resolution.
    internal sealed class HangoverLightHistory : IDisposable
    {
        internal static readonly int OpticsId = Shader.PropertyToID("_HangoverOptics");
        internal static readonly int TrailId = Shader.PropertyToID("_HangoverTrail");
        // Retain each renderer's normal lighting layers. Only the emitting mesh carries this extra bit.
        internal const uint GlassRenderingLayer = 1u << 23;
        internal const uint HeroRenderingLayer = 1u << 24;
        private static readonly ShaderTagId[] GlassPasses = { new("UniversalForward"), new("UniversalForwardOnly"), new("SRPDefaultUnlit") };
        private static readonly int GlassId = Shader.PropertyToID("_HangoverGlass");
        private static readonly int DepthId = Shader.PropertyToID("_HangoverGlassDepth");
        private static readonly int PixelId = Shader.PropertyToID("_HangoverGlassPixel");
        private static readonly int FixturesId = Shader.PropertyToID("_HangoverFixtures");
        private static readonly int PreviousId = Shader.PropertyToID("_HangoverPrevious");
        private static readonly int MaskParamsId = Shader.PropertyToID("_HangoverMaskParams");
        private static readonly int TrailStepId = Shader.PropertyToID("_HangoverTrailStep");
        private static readonly int PreviousClipId = Shader.PropertyToID("_HangoverPreviousClip");
        private RTHandle previous, next;
        internal RenderTexture Texture => previous?.rt;
        private Camera owner;
        private Vector3 previousPosition;
        private float previousFov, previousAspect;
        private Quaternion previousRotation;
        private Matrix4x4 previousViewProjection;
        private double recordedAt;

        private sealed class PassData
        {
            internal TextureHandle Source, Fixtures, Glass;
            internal Material Material;
            internal Vector4 Step;
        }

        internal void ResetFor(Camera camera)
        {
            if (previous != null && (owner == null || owner == camera)) Dispose();
        }

        internal TextureHandle Record(RenderGraph graph, TextureHandle source, TextureHandle fixtures,
            Camera camera, Material material, float aspect, TextureHandle depth, CullingResults culling, bool surfaceWave, out TextureHandle trail)
        {
            trail = default;
            TextureDesc desc = graph.GetTextureDesc(source);
            if (desc.dimension != TextureDimension.Tex2D) return default;
            Vector2Int size = desc.CalculateFinalDimensions();
            float scale = Mathf.Min(1f, Mathf.Min(960f / size.x, 540f / size.y));
            int width = Mathf.Max(1, Mathf.CeilToInt(size.x * scale));
            int height = Mathf.Max(1, Mathf.CeilToInt(size.y * scale));
            TextureHandle glass = depth.IsValid() ? DrawGlass(graph, camera, material, depth, culling, width, height, surfaceWave) : default;
            var mask = graph.CreateTexture(new TextureDesc(width, height)
            {
                name = "Hangover Live Light", colorFormat = surfaceWave ? GraphicsFormat.R8G8_UNorm : GraphicsFormat.R8_UNorm,
                filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp
            });
            using (var builder = graph.AddRasterRenderPass<PassData>("Hangover Visible Light", out var data))
            {
                data.Material = material;
                data.Source = source;
                data.Fixtures = fixtures;
                data.Glass = glass;
                data.Step = new Vector4(fixtures.IsValid() ? 1f : 0f, aspect, 0, 0);
                builder.UseTexture(source);
                if (fixtures.IsValid()) builder.UseTexture(fixtures);
                if (glass.IsValid()) builder.UseTexture(glass);
                builder.SetRenderAttachment(mask, 0, AccessFlags.WriteAll);
                builder.SetRenderFunc(static (PassData pass, RasterGraphContext context) =>
                {
                    if (pass.Fixtures.IsValid()) pass.Material.SetTexture(FixturesId, pass.Fixtures);
                    else pass.Material.SetTexture(FixturesId, Texture2D.blackTexture);
                    if (pass.Glass.IsValid()) pass.Material.SetTexture(GlassId, pass.Glass);
                    else pass.Material.SetTexture(GlassId, Texture2D.blackTexture);
                    pass.Material.SetVector(MaskParamsId, pass.Step);
                    Blitter.BlitTexture(context.cmd, (RTHandle)pass.Source, new Vector4(1, 1, 0, 0), pass.Material, 4);
                });
            }
            trail = RecordTrail(graph, mask, camera, material, aspect, (width + 3) / 4, (height + 3) / 4);
            return mask;
        }

        private sealed class TrailData
        {
            internal TextureHandle Mask, Previous;
            internal Material Material;
            internal Vector4 Step;
            internal Matrix4x4 PreviousClip;
        }

        private TextureHandle RecordTrail(RenderGraph graph, TextureHandle mask, Camera camera, Material material,
            float aspect, int width, int height)
        {
            double now = Time.timeAsDouble;
            float dt = Mathf.Max(0f, (float)(now - recordedAt));
            bool resized = previous == null || previous.rt.width != width || previous.rt.height != height;
            bool valid = !resized && owner == camera && previousAspect == aspect && dt < .25f &&
                (camera.transform.position - previousPosition).sqrMagnitude < 9f &&
                Quaternion.Angle(camera.transform.rotation, previousRotation) < 25f &&
                Mathf.Abs(previousFov - camera.fieldOfView) < 15f;
            if (resized)
            {
                Dispose();
                previous = Allocate(width, height, "Hangover Trail A");
                next = Allocate(width, height, "Hangover Trail B");
            }
            var projection = camera.projectionMatrix;
            var viewProjection = projection * camera.worldToCameraMatrix;
            var clipToPrevious = valid ? previousViewProjection * viewProjection.inverse : Matrix4x4.identity;
            // A turn reprojects every ray exactly. For translational parallax use a
            // nearby fixture plane, so a passing foreground coat cannot steer the trail.
            float plane = projection.MultiplyPoint(new Vector3(0, 0, -6f)).z;
            clipToPrevious.SetColumn(3, clipToPrevious.GetColumn(3) + plane * clipToPrevious.GetColumn(2));
            var output = graph.ImportTexture(next);
            using var builder = graph.AddRasterRenderPass<TrailData>("Hangover Swept Light", out var data);
            data.Material = material;
            data.Mask = mask;
            data.Previous = valid ? graph.ImportTexture(previous) : default;
            data.PreviousClip = clipToPrevious;
            data.Step = new Vector4(1f / width, 1f / height, valid ? dt : 0f, 1f);
            builder.UseTexture(mask);
            if (valid) builder.UseTexture(data.Previous);
            builder.SetRenderAttachment(output, 0, AccessFlags.WriteAll);
            builder.SetRenderFunc(static (TrailData pass, RasterGraphContext context) =>
            {
                if (pass.Previous.IsValid()) pass.Material.SetTexture(PreviousId, pass.Previous);
                else pass.Material.SetTexture(PreviousId, Texture2D.blackTexture);
                Vector4 step = pass.Step;
                step.w = context.GetTextureUVOrigin(pass.Mask) == TextureUVOrigin.BottomLeft ? 1f : -1f;
                pass.Material.SetVector(TrailStepId, step);
                pass.Material.SetMatrix(PreviousClipId, pass.PreviousClip);
                Blitter.BlitTexture(context.cmd, (RTHandle)pass.Mask, new Vector4(1, 1, 0, 0), pass.Material, 6);
            });
            (previous, next) = (next, previous);
            owner = camera;
            recordedAt = now;
            previousPosition = camera.transform.position;
            previousRotation = camera.transform.rotation;
            previousFov = camera.fieldOfView;
            previousAspect = aspect;
            previousViewProjection = viewProjection;
            return output;
        }

        private sealed class GlassData
        {
            internal RendererListHandle List;
            internal TextureHandle Depth;
            internal Material Material;
            internal Vector4 Pixel;
        }

        private static TextureHandle DrawGlass(RenderGraph graph, Camera camera, Material material,
            TextureHandle depth, CullingResults culling, int width, int height, bool surfaceWave)
        {
            var desc = new TextureDesc(width, height)
            {
                name = "Visible Hangover Glass", colorFormat = surfaceWave ? GraphicsFormat.R8G8_UNorm : GraphicsFormat.R8_UNorm,
                clearBuffer = true, clearColor = Color.clear, filterMode = FilterMode.Bilinear
            };
            TextureHandle glass = graph.CreateTexture(desc);
            var draw = new RendererListDesc(GlassPasses, culling, camera)
            {
                renderQueueRange = RenderQueueRange.all, renderingLayerMask = GlassRenderingLayer | (surfaceWave ? HeroRenderingLayer : 0u),
                layerMask = camera.cullingMask, sortingCriteria = SortingCriteria.CommonOpaque,
                overrideMaterial = material, overrideMaterialPassIndex = 5
            };
            using var builder = graph.AddRasterRenderPass<GlassData>("Hangover Glass Geometry", out var data);
            data.List = graph.CreateRendererList(draw);
            data.Depth = depth;
            data.Material = material;
            data.Pixel = new Vector4(1f / width, 1f / height, 0, 0);
            builder.UseRendererList(data.List);
            builder.UseTexture(depth);
            builder.SetRenderAttachment(glass, 0, AccessFlags.Write);
            builder.SetRenderFunc(static (GlassData pass, RasterGraphContext context) =>
            {
                pass.Material.SetTexture(DepthId, pass.Depth);
                pass.Material.SetVector(PixelId, pass.Pixel);
                context.cmd.DrawRendererList(pass.List);
            });
            return glass;
        }

        private static RTHandle Allocate(int width, int height, string name) =>
            RTHandles.Alloc(width, height, colorFormat: GraphicsFormat.R16G16_SFloat,
                filterMode: FilterMode.Bilinear, wrapMode: TextureWrapMode.Clamp, name: name);

        public void Dispose()
        {
            previous?.Release();
            next?.Release();
            previous = next = null;
            owner = null;
        }
    }
}
