using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace BarPromenade.Rendering
{
    internal sealed class OpeningNightmareFoldPass : ScriptableRenderPass
    {
        private static readonly int StreetEclipse = Shader.PropertyToID("_StreetEclipse");
        private static readonly int Fold = Shader.PropertyToID("_Fold");
        private static readonly int SkyEye = Shader.PropertyToID("_SkyEye");
        private static readonly int VillageFrame = Shader.PropertyToID("_VillageFrame");
        private static readonly int Tracks = Shader.PropertyToID("_SkyTracks");
        private static readonly int RidgeLift = Shader.PropertyToID("_RidgeLift");
        private static readonly int EclipseDisc = Shader.PropertyToID("_EclipseDisc");
        private static readonly int CoronaPhase = Shader.PropertyToID("_CoronaPhase");
        private static readonly int ValleyGlow = Shader.PropertyToID("_ValleyGlow");
        private Material material;

        private sealed class Data
        {
            public TextureHandle Source;
            public Material Material;
            public Vector4 Settings, SkyEye, EclipseDisc;
            public float RidgeLift, CoronaPhase, ValleyGlow, StreetEclipse;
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
            float eclipse = AlcoholBlackout.CitySkyFor(camera);
            if (!OpeningNightmareStage.TryGetFold(camera, out Vector4 settings) && eclipse <= 0f) return;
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
                data.StreetEclipse = eclipse;
                if (eclipse > 0f)
                {
                    Vector3 sun = AlcoholBlackout.CitySunDirection;
                    data.EclipseDisc = new Vector4(sun.x, sun.y, sun.z, .093f);
                    data.CoronaPhase = AlcoholBlackout.CoronaPhase;
                    data.SkyEye = Vector4.zero;
                }
                else
                {
                    data.SkyTracks = OpeningNightmareStage.SkyTracks;
                    OpeningNightmareStage.GetSkyFrame(camera, out data.VillageFrame, out data.SkyEye, out data.RidgeLift);
                    data.EclipseDisc = OpeningNightmareStage.EclipseDisc(data.SkyEye);
                    data.CoronaPhase = OpeningNightmareStage.CoronaPhase;
                    data.ValleyGlow = OpeningNightmareStage.ValleyGlow(data.SkyEye);
                }
                pass.UseTexture(source);
                pass.UseTexture(resources.cameraDepthTexture);
                pass.SetRenderAttachment(output, 0, AccessFlags.WriteAll);
                pass.SetRenderFunc(static (Data d, RasterGraphContext ctx) =>
                {
                    d.Material.SetVector(Fold, d.Settings);
                    d.Material.SetFloat(StreetEclipse, d.StreetEclipse);
                    if (d.StreetEclipse <= 0f) d.Material.SetVectorArray(Tracks,d.SkyTracks);
                    d.Material.SetMatrix(VillageFrame, d.VillageFrame);
                    d.Material.SetVector(SkyEye, d.SkyEye);
                    d.Material.SetFloat(RidgeLift, d.RidgeLift);
                    d.Material.SetVector(EclipseDisc,d.EclipseDisc);
                    d.Material.SetFloat(CoronaPhase,d.CoronaPhase);
                    d.Material.SetFloat(ValleyGlow,d.ValleyGlow);
                    Blitter.BlitTexture(ctx.cmd, (RTHandle)d.Source, new Vector4(1, 1, 0, 0), d.Material, 0);
                });
            }
            resources.cameraColor = output;
        }

        public void Dispose() => CoreUtils.Destroy(material);
    }
}
