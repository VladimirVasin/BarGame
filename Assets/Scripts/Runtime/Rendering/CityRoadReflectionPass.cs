using System;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace BarPromenade.Rendering
{
    // Keep the opaque colour and its matching eye depth together. Only actual wet
    // fragments trace this image, using the road material's final relief normal.
    internal sealed class CityRoadReflectionPass : ScriptableRenderPass, IDisposable
    {
        internal static readonly int HistoryId = Shader.PropertyToID("_CityRoadHistory");
        internal static readonly int ParametersId = Shader.PropertyToID("_CityRoadTrace");
        internal static readonly int ProjectionId = Shader.PropertyToID("_CityRoadProjection");
        private static readonly int DepthId = Shader.PropertyToID("_CityRoadDepth");
        private static readonly int FlipId = Shader.PropertyToID("_CityRoadDepthFlip");
        private const GraphicsFormat Format = GraphicsFormat.R16G16B16A16_SFloat;
        private readonly Material material;
        private RTHandle next;
        private bool captured;
        internal RTHandle Previous { get; private set; }
        internal Matrix4x4 Projection { get; private set; }
        internal Vector4 Parameters { get; private set; }

        private CityRoadReflectionPass(Shader shader)
        {
            material = CoreUtils.CreateEngineMaterial(shader);
            renderPassEvent = RenderPassEvent.BeforeRenderingTransparents;
            requiresIntermediateTexture = true;
            ConfigureInput(ScriptableRenderPassInput.Depth);
        }

        internal static CityRoadReflectionPass TryCreate()
        {
            if (!SystemInfo.IsFormatSupported(Format, GraphicsFormatUsage.Render) ||
                !SystemInfo.IsFormatSupported(Format, GraphicsFormatUsage.Sample)) return null;
            var shader = Resources.Load<Shader>("Shaders/CityRoadHistory");
            return shader && shader.isSupported ? new CityRoadReflectionPass(shader) : null;
        }

        // Two independent textures avoid writing the image still published to
        // opaque draws. Bound the pair even for unscaled screenshot cameras.
        internal static Vector2Int HistorySize(int width, int height)
        {
            float scale = Mathf.Min(.5f, Mathf.Min(960f / width, 540f / height));
            return new Vector2Int(Mathf.Max(1, Mathf.CeilToInt(width * scale)),
                Mathf.Max(1, Mathf.CeilToInt(height * scale)));
        }

        private static RTHandle Allocate(Vector2Int size, string name) =>
            RTHandles.Alloc(size.x, size.y, colorFormat: Format, filterMode: FilterMode.Bilinear,
                wrapMode: TextureWrapMode.Clamp, name: name);

        internal bool Prepare(in RenderTextureDescriptor target, bool cut)
        {
            if (target.dimension != TextureDimension.Tex2D || target.width <= 0 || target.height <= 0)
            {
                ReleaseHistory();
                return false;
            }
            var size = HistorySize(target.width, target.height);
            if (Previous == null || Previous.rt.width != size.x || Previous.rt.height != size.y ||
                !Previous.rt.IsCreated() || !next.rt.IsCreated())
            {
                ReleaseHistory();
                Previous = Allocate(size, "City road history A");
                next = Allocate(size, "City road history B");
                Parameters = new Vector4(SceneScreenSpaceReflectionFeature.ReflectionStrength,
                    SceneScreenSpaceReflectionFeature.MaximumRayLength, 1f / size.x, 1f / size.y);
            }
            if (cut) captured = false;
            return captured;
        }

        // Project world positions straight to (u*w, v*w, _, eye depth).
        // Use the source colour orientation, including Metal render textures.
        internal static Matrix4x4 ProjectToHistory(Matrix4x4 view, Matrix4x4 projection, bool topLeft)
        {
            Matrix4x4 result = projection * view;
            result.SetRow(0, .5f * (result.GetRow(0) + result.GetRow(3)));
            result.SetRow(1, (topLeft ? -.5f : .5f) * result.GetRow(1) + .5f * result.GetRow(3));
            return result;
        }

        private sealed class PassData
        {
            internal TextureHandle Source, Depth;
            internal Matrix4x4 View, Projection;
            internal CityRoadReflectionPass Owner;
        }

        public override void RecordRenderGraph(RenderGraph graph, ContextContainer frameData)
        {
            captured = false;
            var resources = frameData.Get<UniversalResourceData>();
            if (next == null || resources.isActiveTargetBackBuffer || !resources.activeColorTexture.IsValid() ||
                !resources.cameraDepthTexture.IsValid()) return;
            var camera = frameData.Get<UniversalCameraData>();
            using var builder = graph.AddRasterRenderPass<PassData>("City wet road history", out var data);
            data.Source = resources.activeColorTexture;
            data.Depth = resources.cameraDepthTexture;
            data.Owner = this;
            data.View = camera.GetViewMatrix();
            data.Projection = camera.GetProjectionMatrix();
            builder.UseTexture(data.Source);
            builder.UseTexture(data.Depth);
            builder.SetRenderAttachment(graph.ImportTexture(next), 0, AccessFlags.WriteAll);
            builder.SetRenderFunc(static (PassData pass, RasterGraphContext context) =>
            {
                var owner = pass.Owner;
                var origin = context.GetTextureUVOrigin(pass.Source);
                owner.material.SetTexture(DepthId, pass.Depth);
                owner.material.SetFloat(FlipId, origin != context.GetTextureUVOrigin(pass.Depth) ? 1f : 0f);
                Blitter.BlitTexture(context.cmd, (RTHandle)pass.Source,
                    new Vector4(1f, 1f, 0f, 0f), owner.material, 0);
                owner.Projection = ProjectToHistory(pass.View, pass.Projection, origin == TextureUVOrigin.TopLeft);
                (owner.Previous, owner.next) = (owner.next, owner.Previous);
                owner.captured = true;
            });
        }

        internal void ReleaseHistory()
        {
            captured = false;
            if (Previous != null)
            {
                var bound = Shader.GetGlobalTexture(HistoryId);
                if (bound == Previous.rt || bound == next.rt)
                {
                    Shader.SetGlobalVector(ParametersId, Vector4.zero);
                    Shader.SetGlobalTexture(HistoryId, Texture2D.blackTexture);
                }
            }
            Previous?.Release();
            next?.Release();
            Previous = next = null;
        }

        public void Dispose()
        {
            ReleaseHistory();
            CoreUtils.Destroy(material);
        }
    }
}
