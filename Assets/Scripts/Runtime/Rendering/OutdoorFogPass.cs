using System;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace BarPromenade.Rendering
{
    internal sealed class OutdoorFogPass : ScriptableRenderPass, IDisposable
    {
        internal const int MaximumWidth = 320, MaximumHeight = 180;
        internal static readonly int ActiveId = Shader.PropertyToID("_OutdoorVolumeActive");
        private static readonly int DepthId = Shader.PropertyToID("_OutdoorFogDepth");
        private static readonly int VolumeId = Shader.PropertyToID("_OutdoorFogIntegral");
        private static readonly int TexelSizeId = Shader.PropertyToID("_OutdoorFogTexelSize");
        internal static readonly int NoiseId = Shader.PropertyToID("_OutdoorFogDensityNoise");
        private static readonly int RangeId = Shader.PropertyToID("_OutdoorFogRange");
        private static readonly int FlowId = Shader.PropertyToID("_OutdoorFogFlow");
        private static readonly int ObserverId = Shader.PropertyToID("_OutdoorFogObserver");

        private readonly Material material;
        private Vector4 range, flow, observer;
        internal Vector2Int LastResolution { get; private set; }

        private sealed class PassData
        {
            internal Material Material;
            internal Texture3D Noise;
            internal TextureHandle Depth, Volume;
            internal Vector4 Range, Flow, Observer, TexelSize;
        }

        internal OutdoorFogPass()
        {
            Shader shader = Resources.Load<Shader>("Shaders/OutdoorVolumetricFog");
            if (shader != null && shader.isSupported) material = CoreUtils.CreateEngineMaterial(shader);
            renderPassEvent = RenderPassEvent.BeforeRenderingTransparents;
            requiresIntermediateTexture = true;
            ConfigureInput(ScriptableRenderPassInput.Depth);
            profilingSampler = new ProfilingSampler("Outdoor Volumetric Fog");
        }

        internal bool Setup(Camera camera, bool enabled)
        {
            LastResolution = Vector2Int.zero;
            return enabled && material != null && !camera.orthographic &&
                camera.TryGetComponent(out OutdoorFogCamera fog) &&
                fog.TryGetParameters(out range, out flow, out observer);
        }

        public override void RecordRenderGraph(RenderGraph graph, ContextContainer frameData)
        {
            UniversalResourceData resources = frameData.Get<UniversalResourceData>();
            TextureHandle depth = resources.cameraDepthTexture;
            TextureHandle color = resources.activeColorTexture;
            if (!depth.IsValid() || !color.IsValid() || resources.isActiveTargetBackBuffer) return;

            TextureDesc descriptor = graph.GetTextureDesc(color);
            Vector2Int dimensions = descriptor.CalculateFinalDimensions();
            float scale = Mathf.Min(1f, Mathf.Min(MaximumWidth / (float)Mathf.Max(1, dimensions.x),
                MaximumHeight / (float)Mathf.Max(1, dimensions.y)));
            int width = Mathf.Max(1, Mathf.FloorToInt(dimensions.x * scale));
            int height = Mathf.Max(1, Mathf.FloorToInt(dimensions.y * scale));
            descriptor.name = "Outdoor Fog Integral";
            descriptor.sizeMode = TextureSizeMode.Explicit;
            descriptor.width = width;
            descriptor.height = height;
            descriptor.colorFormat = GraphicsFormat.R16G16_SFloat;
            descriptor.depthBufferBits = DepthBits.None;
            descriptor.msaaSamples = MSAASamples.None;
            descriptor.bindTextureMS = false;
            descriptor.useDynamicScale = false;
            descriptor.useDynamicScaleExplicit = false;
            descriptor.filterMode = FilterMode.Point;
            descriptor.wrapMode = TextureWrapMode.Clamp;
            descriptor.clearBuffer = false;
            TextureHandle volume = graph.CreateTexture(descriptor);

            using (IRasterRenderGraphBuilder builder = graph.AddRasterRenderPass(
                       "Outdoor Fog Integration", out PassData data))
            {
                SetData(data, depth);
                builder.UseTexture(depth, AccessFlags.Read);
                builder.SetRenderAttachment(volume, 0, AccessFlags.WriteAll);
                builder.SetRenderFunc(static (PassData pass, RasterGraphContext context) =>
                {
                    BindMaterial(pass);
                    Blitter.BlitTexture(context.cmd, new Vector4(1, 1, 0, 0), pass.Material, 0);
                });
            }

            using (IRasterRenderGraphBuilder builder = graph.AddRasterRenderPass(
                       "Outdoor Fog Depth Resolve", out PassData data))
            {
                SetData(data, depth);
                data.Volume = volume;
                data.TexelSize = new Vector4(1f / width, 1f / height, width, height);
                builder.UseTexture(depth, AccessFlags.Read);
                builder.UseTexture(volume, AccessFlags.Read);
                builder.SetRenderAttachment(color, 0, AccessFlags.ReadWrite);
                // Only a scheduled resolve replaces the camera's legacy fog particles.
                builder.AllowGlobalStateModification(true);
                builder.SetRenderFunc(static (PassData pass, RasterGraphContext context) =>
                {
                    BindMaterial(pass);
                    pass.Material.SetTexture(VolumeId, pass.Volume);
                    pass.Material.SetVector(TexelSizeId, pass.TexelSize);
                    Blitter.BlitTexture(context.cmd, new Vector4(1, 1, 0, 0), pass.Material, 1);
                    context.cmd.SetGlobalVector(FlowId, pass.Flow);
                    context.cmd.SetGlobalInt(ActiveId, 1);
                });
            }

            LastResolution = new Vector2Int(width, height);
        }

        private void SetData(PassData data, TextureHandle depth)
        {
            data.Material = material;
            data.Noise = CityNightResources.FogDensityNoise;
            data.Depth = depth;
            data.Range = range;
            data.Flow = flow;
            data.Observer = observer;
        }

        private static void BindMaterial(PassData data)
        {
            data.Material.SetTexture(DepthId, data.Depth);
            data.Material.SetTexture(NoiseId, data.Noise);
            data.Material.SetVector(RangeId, data.Range);
            data.Material.SetVector(FlowId, data.Flow);
            data.Material.SetVector(ObserverId, data.Observer);
        }

        public void Dispose() => CoreUtils.Destroy(material);
    }
}
