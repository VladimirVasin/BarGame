using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace BarPromenade
{
    // The holiday broadcast's flying star takes us from the toast to the stage.
    internal sealed class NewYearMusicWipe : ScriptableRenderPass, System.IDisposable
    {
        internal const float Lead = .65f, Tail = .91f;
        private static readonly int Sweep = Shader.PropertyToID("_MusicSweep");
        private static readonly int Palm = Shader.PropertyToID("_MusicPalm");
        private readonly Camera lens;
        private readonly UniversalAdditionalCameraData cameraData;
        private readonly Material material;
        private bool active;

        internal NewYearMusicWipe(Camera lens)
        {
            this.lens = lens;
            cameraData = lens.GetUniversalAdditionalCameraData();
            material = CoreUtils.CreateEngineMaterial(Resources.Load<Shader>("Shaders/NewYearMusicWipe"));
            renderPassEvent = RenderPassEvent.AfterRenderingPostProcessing;
        }

        internal void Frame(float secondsFromCut, Vector3 palm)
        {
            bool show = secondsFromCut > -Lead && secondsFromCut < Tail;
            if (show != active)
            {
                active = show;
                if (active) RenderPipelineManager.beginCameraRendering += Enqueue;
                else RenderPipelineManager.beginCameraRendering -= Enqueue;
            }
            if (!active) return;
            // Follow the solved right hand for the flick, then release the
            // star into the centre. No dependency on the previous frame.
            var anchor=new Vector2(.5f,.5f);
            if (secondsFromCut<0)
                anchor=Vector2.Lerp(lens.WorldToViewportPoint(palm),anchor,
                    NewYearCut.Smooth(.105f,.48f,secondsFromCut+Lead));
            material.SetVector(Palm,new Vector4(anchor.x,anchor.y,0,0));
            // The ribbon covers the edit while the gold star keeps spinning.
            float close = Mathf.InverseLerp(-Lead, -.05f, secondsFromCut);
            float open = Mathf.InverseLerp(.06f, Tail, secondsFromCut);
            float shine = Mathf.InverseLerp(-Lead, Tail, secondsFromCut);
            material.SetVector(Sweep, new Vector4(close, open, shine, 0));
        }

        private void Enqueue(ScriptableRenderContext context, Camera camera)
        {
            if (camera == lens) cameraData.scriptableRenderer.EnqueuePass(this);
        }

        private sealed class PassData { internal Material Material; }

        public override void RecordRenderGraph(RenderGraph graph, ContextContainer frameData)
        {
            TextureHandle colour = frameData.Get<UniversalResourceData>().activeColorTexture;
            if (!active || !colour.IsValid()) return;
            // Blend directly over the live frame. No copy of either shot or history buffer.
            using var builder = graph.AddRasterRenderPass<PassData>("New Year music wipe", out var data);
            data.Material = material;
            builder.SetRenderAttachment(colour, 0, AccessFlags.ReadWrite);
            builder.SetRenderFunc(static (PassData pass, RasterGraphContext context) =>
                Blitter.BlitTexture(context.cmd, new Vector4(1,1,0,0), pass.Material, 0));
        }

        public void Dispose()
        {
            if (active) RenderPipelineManager.beginCameraRendering -= Enqueue;
            active = false;
            CoreUtils.Destroy(material);
        }
    }
}
