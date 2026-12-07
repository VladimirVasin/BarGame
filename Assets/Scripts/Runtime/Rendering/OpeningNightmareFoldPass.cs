using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace BarPromenade.Rendering
{
    internal sealed class OpeningNightmareFoldPass : ScriptableRenderPass
    {
        private static readonly int Fold = Shader.PropertyToID("_Fold");
        private static readonly int SkyEye = Shader.PropertyToID("_SkyEye");
        private static readonly int VillageFrame = Shader.PropertyToID("_VillageFrame");
        private static readonly int Tracks = Shader.PropertyToID("_SkyTracks");
        private Material material;

        private sealed class Data
        {
            public TextureHandle Source;
            public Material Material;
            public Vector4 Settings, SkyEye;
            public Vector4[] SkyTracks;
            public Matrix4x4 VillageFrame;
        }

        public OpeningNightmareFoldPass()
        {
            ConfigureInput(ScriptableRenderPassInput.Color | ScriptableRenderPassInput.Depth);
            requiresIntermediateTexture = true;
        }

        public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
        {
            var camera = frame.Get<UniversalCameraData>().camera;
            if (!OpeningNightmareStage.TryGetFold(camera, out Vector4 settings)) return;
            var resources = frame.Get<UniversalResourceData>();
            if (resources.isActiveTargetBackBuffer || !resources.cameraDepthTexture.IsValid()) return;
            if (material == null)
                material = CoreUtils.CreateEngineMaterial(Resources.Load<Shader>("Shaders/OpeningNightmareFold"));
            var source = resources.activeColorTexture;
            var desc = graph.GetTextureDesc(source);
            desc.name = "Opening nightmare fold";
            desc.depthBufferBits = DepthBits.None;
            desc.msaaSamples = MSAASamples.None;
            desc.bindTextureMS = false;
            var output = graph.CreateTexture(desc);
            using (var pass = graph.AddRasterRenderPass<Data>(desc.name, out var data))
            {
                data.Source = source;
                data.Material = material;
                data.Settings = settings;
                data.SkyTracks = OpeningNightmareStage.SkyTracks;
                OpeningNightmareStage.GetSkyFrame(camera, out data.VillageFrame, out data.SkyEye);
                pass.UseTexture(source);
                pass.UseTexture(resources.cameraDepthTexture);
                pass.SetRenderAttachment(output, 0, AccessFlags.WriteAll);
                pass.SetRenderFunc(static (Data d, RasterGraphContext ctx) =>
                {
                    d.Material.SetVector(Fold, d.Settings);
                    d.Material.SetVectorArray(Tracks,d.SkyTracks);
                    d.Material.SetMatrix(VillageFrame, d.VillageFrame);
                    d.Material.SetVector(SkyEye, d.SkyEye);
                    Blitter.BlitTexture(ctx.cmd, (RTHandle)d.Source, new Vector4(1, 1, 0, 0), d.Material, 0);
                });
            }
            resources.cameraColor = output;
        }

        public void Dispose() => CoreUtils.Destroy(material);
    }
}
