using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;

namespace BarPromenade.Rendering
{
    // The shutter owns the clock, the camera and both clean exposures. No UI or
    // previous distortion can feed back into a snapshot.
    internal sealed class InspectionOptics
    {
        private static InspectionOptics active;
        private Camera owner;
        private RTHandle recent, older;
        private Vector2 recentAnchor, olderAnchor, heldEye;
        private Vector4 anatomy, cue;
        private Vector2 anchor;
        private float clock, lastSample;
        private int count;
        internal bool HasHistory => count > 0;
        internal static InspectionOptics For(Camera camera) =>
            active != null && active.owner == camera ? active : null;

        internal void Present(Camera camera, float time, Vector3 eye, Vector3 belly,
            Vector3 fixedPoint, float pull, float tear, float echo, float hold)
        {
            if (active != this) active?.Clear();
            active = this;
            owner = camera;
            clock = time;
            anatomy = new Vector4(eye.x, eye.y, belly.x, belly.y);
            anchor = fixedPoint;
            if (hold <= 0f) heldEye = eye;
            cue = new Vector4(pull, tear, echo, hold);
        }

        internal void Clear()
        {
            if (active == this) active = null;
            owner = null;
            recent?.Release();
            older?.Release();
            recent = older = null;
            count = 0;
        }

        private sealed class Exposure
        {
            internal Material Material;
            internal TextureHandle Source, Recent, Older;
            internal Vector4 Anatomy, Cue, Offsets, Frame;
        }

        private static readonly int RecentId = Shader.PropertyToID("_ShutterRecent");
        private static readonly int OlderId = Shader.PropertyToID("_ShutterOlder");
        private static readonly int CueId = Shader.PropertyToID("_ShutterCue");
        private static readonly int FrameId = Shader.PropertyToID("_ShutterFrame");
        private static readonly int AnatomyId = Shader.PropertyToID("_ShutterAnatomy");
        private static readonly int OffsetsId = Shader.PropertyToID("_ShutterOffsets");

        internal TextureHandle Record(RenderGraph graph, TextureHandle source, Material material)
        {
            var desc = graph.GetTextureDesc(source);
            if (desc.dimension != TextureDimension.Tex2D) return source;
            Vector2Int size = desc.CalculateFinalDimensions();
            if (size.x < 1 || size.y < 1) return source;
            float scale = Mathf.Min(1f, Mathf.Min(960f / size.x, 540f / size.y));
            int width = Mathf.CeilToInt(size.x * scale), height = Mathf.CeilToInt(size.y * scale);
            if (recent == null || !recent.rt || recent.rt.width != width || recent.rt.height != height ||
                recent.rt.graphicsFormat != desc.colorFormat)
            {
                recent?.Release();
                older?.Release();
                recent = Allocate("Bedroom exposure A");
                older = Allocate("Bedroom exposure B");
                count = 0;
            }

            TextureHandle live = source;
            bool hold = cue.w < 0f && count > 0;
            bool sample = !hold && (count == 0 ||
                ((cue.x > 0f || cue.z > 0f) && clock - lastSample >= .055f));
            bool mix = count > 0 && (hold || cue.z > 0f);
            TextureHandle first = mix ? graph.ImportTexture(recent) : default;
            TextureHandle second = sample || (mix && count > 1) ? graph.ImportTexture(older) : default;
            if (cue != Vector4.zero)
            {
                desc.name = "Bedroom perception";
                desc.depthBufferBits = DepthBits.None;
                desc.msaaSamples = MSAASamples.None;
                desc.clearBuffer = false;
                live = graph.CreateTexture(desc);
                using var builder = graph.AddRasterRenderPass("Bedroom perception", out Exposure data);
                data.Material = material;
                data.Source = source;
                data.Recent = first;
                data.Older = mix && count > 1 ? second : default;
                data.Anatomy = anatomy;
                data.Cue = mix ? cue : new Vector4(cue.x, cue.y, 0f, Mathf.Max(0f, cue.w));
                data.Frame = new Vector4(heldEye.x, heldEye.y, (float)size.x / size.y, clock);
                Vector2 a = recentAnchor - anchor, b = olderAnchor - anchor;
                data.Offsets = new Vector4(a.x, a.y, b.x, b.y);
                builder.UseTexture(source, AccessFlags.Read);
                if (first.IsValid()) builder.UseTexture(first, AccessFlags.Read);
                if (data.Older.IsValid()) builder.UseTexture(second, AccessFlags.Read);
                builder.SetRenderAttachment(live, 0, AccessFlags.WriteAll);
                builder.SetRenderFunc(static (Exposure pass, RasterGraphContext context) =>
                {
                    var mat = pass.Material;
                    var frame = pass.Frame;
                    if (context.GetTextureUVOrigin(pass.Source) != TextureUVOrigin.BottomLeft) frame.z *= -1f;
                    mat.SetVector(FrameId, frame);
                    mat.SetVector(AnatomyId, pass.Anatomy);
                    mat.SetVector(CueId, pass.Cue);
                    mat.SetVector(OffsetsId, pass.Offsets);
                    if (pass.Recent.IsValid()) mat.SetTexture(RecentId, pass.Recent);
                    else mat.SetTexture(RecentId, Texture2D.blackTexture);
                    if (pass.Older.IsValid()) mat.SetTexture(OlderId, pass.Older);
                    else if (pass.Recent.IsValid()) mat.SetTexture(OlderId, pass.Recent);
                    else mat.SetTexture(OlderId, Texture2D.blackTexture);
                    Blitter.BlitTexture(context.cmd, (RTHandle)pass.Source, new Vector4(1f, 1f, 0f, 0f), mat, 8);
                });
            }

            // Read both previous poses before overwriting the oldest one.
            if (sample)
            {
                graph.AddBlitPass(source, second, Vector2.one, Vector2.zero, passName: "Bedroom clean exposure");
                (recent, older) = (older, recent);
                olderAnchor = recentAnchor;
                recentAnchor = anchor;
                count = Mathf.Min(count + 1, 2);
                lastSample = clock;
            }
            return live;

            RTHandle Allocate(string label) => RTHandles.Alloc(width, height, colorFormat: desc.colorFormat,
                filterMode: FilterMode.Bilinear, wrapMode: TextureWrapMode.Clamp, name: label);
        }
    }
}
