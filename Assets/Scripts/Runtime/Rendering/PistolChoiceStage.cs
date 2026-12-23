using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace BarPromenade.Rendering
{
    // The city keeps simulating. Only the borrowed game camera sees the private
    // portrait, so there are no layer, fog or light changes to undo on interruption.
    internal sealed class PistolChoiceStage : ScriptableRenderPass
    {
        private static PistolChoiceStage current;
        private static readonly int LightId = Shader.PropertyToID("_PortraitKey");
        private static readonly int FaceId = Shader.PropertyToID("_PortraitFace");
        private static readonly int FeetId = Shader.PropertyToID("_PortraitFeet");
        private static readonly int ImageId = Shader.PropertyToID("_PortraitImage");
        private static readonly int DepthId = Shader.PropertyToID("_PortraitDepth");
        private readonly List<Renderer> actors = new(64);
        private readonly List<Renderer> equipment = new(16);
        private readonly List<Material> slots = new(8);
        private readonly Dictionary<Material, Material> finishes = new();
        private readonly Captions captions = new();
        private Camera view;
        private Material composite;
        private float amount, time;
        private Vector4 impression;
        private Texture2D ink;
        private Vector3 centre, ground;

        internal bool Ready => composite && ink && captions.Ready;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStage() => current = null;

        internal void Prepare(Camera camera)
        {
            view = camera;
            renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing;
            ConfigureInput(ScriptableRenderPassInput.Depth);
            var shader = Resources.Load<Shader>("Shaders/PistolChoice");
            if (!shader || !shader.isSupported) return;
            composite = CoreUtils.CreateEngineMaterial(shader);
            ink = Resources.Load<Texture2D>("Home/AmmunitionInk");
            composite.SetTexture("_QuestInk", ink);
            captions.Prepare(composite);
        }

        private void IncludeEquipment(Transform item, Transform rig)
        {
            if (!item || item.IsChildOf(rig)) return;
            item.GetComponentsInChildren(true, equipment);
            actors.AddRange(equipment);
            equipment.Clear();
        }

        internal void Begin(Player3DCharacterPresentation rig, GameObject weapon, Transform carriedLeft)
        {
            rig.GetComponentsInChildren(true, actors);
            IncludeEquipment(weapon.transform, rig.transform);
            IncludeEquipment(carriedLeft, rig.transform);
            foreach (var actor in actors)
            {
                if (actor is not (MeshRenderer or SkinnedMeshRenderer)) continue;
                actor.GetSharedMaterials(slots);
                foreach (var source in slots)
                {
                    if (!source || !source.HasProperty("_BaseMap")) continue;
                    if (!finishes.TryGetValue(source, out var portrait))
                    {
                        portrait = CoreUtils.CreateEngineMaterial(composite.shader);
                        finishes.Add(source, portrait);
                    }
                    // DrawRenderer retains live atlas, wetness and soil property blocks.
                    portrait.CopyMatchingPropertiesFromMaterial(source);
                }
            }
            current = this;
        }

        internal void Sample(float isolation, float clock, float exit, Vector3 face, Vector3 feet, float title, float choice,
            Vector4 stamp, float prompt)
        {
            amount = isolation;
            time = clock;
            centre = face;
            ground = feet;
            impression = stamp;
            captions.SetFade(clock, exit, title, choice, prompt);
        }

        internal void End()
        {
            if (current == this) current = null;
            amount = 0f;
            actors.Clear();
            slots.Clear();
        }

        internal void Dispose()
        {
            End();
            captions.Dispose();
            foreach (var material in finishes.Values) CoreUtils.Destroy(material);
            finishes.Clear();
            CoreUtils.Destroy(composite);
        }

        internal static bool Enqueue(ScriptableRenderer renderer, CameraData data, float fraction, RenderPassEvent finish)
        {
            var stage = current;
            if (stage == null || stage.view != data.camera || stage.amount <= 0f) return false;
            renderer.EnqueuePass(stage);
            var labels = stage.captions;
            if (labels.Visible)
            {
                labels.renderPassEvent = data.renderScale < 1f && CityRenderBudget.TryGetActive(data.camera, out _)
                    ? RenderPassEvent.AfterRendering : finish;
                labels.Fraction = fraction;
                renderer.EnqueuePass(labels);
            }
            return true;
        }

        private sealed class Data
        {
            internal PistolChoiceStage Stage;
            internal TextureHandle Color, Depth, Image;
        }

        public override void RecordRenderGraph(RenderGraph graph, ContextContainer frameData)
        {
            var resources = frameData.Get<UniversalResourceData>();
            var color = resources.activeColorTexture;
            var depth = resources.cameraDepthTexture;
            if (!color.IsValid() || !depth.IsValid() || resources.isActiveTargetBackBuffer) return;
            var desc = graph.GetTextureDesc(color);
            desc.name = "Choice composite";
            desc.msaaSamples = MSAASamples.None;
            desc.bindTextureMS = desc.useMipMap = desc.autoGenerateMips = false;
            desc.clearBuffer = false;
            var result = graph.CreateTexture(desc);
            desc.name = "Choice portrait";
            desc.format = GraphicsFormat.R8G8B8A8_SRGB;
            desc.clearBuffer = true;
            desc.clearColor = Color.clear;
            var image = graph.CreateTexture(desc);
            desc.name = "Choice portrait depth";
            desc.format = GraphicsFormatUtility.GetDepthStencilFormat(24);
            var z = graph.CreateTexture(desc);
            using (var b = graph.AddRasterRenderPass("Choice spotlight", out Data d))
            {
                d.Stage = this;
                b.SetRenderAttachment(image, 0, AccessFlags.Write);
                b.SetRenderAttachmentDepth(z, AccessFlags.Write);
                b.AllowGlobalStateModification(true);
                b.SetRenderFunc(static (Data pass, RasterGraphContext ctx) => pass.Stage.DrawPortrait(ctx));
            }
            using (var b = graph.AddRasterRenderPass("Choice darkness", out Data d))
            {
                d.Stage = this;
                b.UseTexture(d.Color = color);
                b.UseTexture(d.Depth = depth);
                b.UseTexture(d.Image = image);
                b.SetRenderAttachment(result, 0, AccessFlags.WriteAll);
                b.SetRenderFunc(static (Data pass, RasterGraphContext ctx) =>
                {
                    var stage = pass.Stage;
                    var mat = stage.composite;
                    mat.SetVector(FeetId, new Vector4(stage.ground.x, stage.ground.y, stage.ground.z, stage.time));
                    mat.SetTexture(ImageId, pass.Image);
                    mat.SetTexture(DepthId, pass.Depth);
                    mat.SetFloat("_Isolation", stage.amount);
                    mat.SetVector("_Impression", stage.impression);
                    mat.SetFloat("_PortraitUvUp", ctx.GetTextureUVOrigin(pass.Color) == TextureUVOrigin.BottomLeft ? 1f : -1f);
                    Blitter.BlitTexture(ctx.cmd, (RTHandle)pass.Color, new Vector4(1, 1, 0, 0), mat, 1);
                });
            }
            resources.cameraColor = result;
        }

        private void DrawPortrait(RasterGraphContext context)
        {
            var camera = view.transform;
            Vector3 key = (Vector3.up - camera.forward * .94f + camera.right * .45f).normalized;
            context.cmd.SetGlobalVector(LightId, key);
            context.cmd.SetGlobalVector(FaceId, centre);
            foreach (var actor in actors)
            {
                if (!actor || !actor.enabled || !actor.gameObject.activeInHierarchy || actor.forceRenderingOff ||
                    actor.shadowCastingMode == ShadowCastingMode.ShadowsOnly ||
                    actor is not (MeshRenderer or SkinnedMeshRenderer)) continue;
                actor.GetSharedMaterials(slots);
                for (int i = 0; i < slots.Count; i++)
                    if (slots[i] && finishes.TryGetValue(slots[i], out var material))
                        context.cmd.DrawRenderer(actor, material, i, 0);
            }
            context.cmd.SetGlobalVector(LightId, Vector4.zero);
            context.cmd.SetGlobalVector(FaceId, Vector4.zero);
        }

        // City lettering runs after upscaling. The imported back buffer has
        // render target dimensions, but no full texture creation descriptor.
        internal static float CaptionAspect(RenderGraph graph, TextureHandle color)
        {
            var target = graph.GetRenderTargetInfo(color);
            return target.width / (float)target.height;
        }

        // One mesh for both lines and the two drawn mouse glyphs. The font atlas
        // can be repacked by unrelated UI, including while the choice is held.
        private sealed class Captions : ScriptableRenderPass
        {
            private const int Size = 40;
            private readonly List<Vector3> positions = new(160);
            private readonly List<Vector4> uv = new(160);
            private readonly List<int> indices = new(240);
            private Material material;
            private Mesh mesh;
            private Font font;
            private string left, right, glyphs;
            private bool dirty;
            private Vector4 fade;
            private float fill;
            internal float Fraction;
            internal bool Ready => font && mesh;
            internal bool Visible => fade.x > 0f || fade.y > 0f || fade.w > 0f;

            internal void Prepare(Material target)
            {
                material = target;
                font = RetroUiTheme.InterfaceFont;
                if (!font) return;
                left = LocalizationService.Get("pawnshop.pistol.give_up");
                right = LocalizationService.Get("pawnshop.pistol.continue");
                glyphs = left + right + "[ E ]";
                mesh = new Mesh { name = "Two thoughts", hideFlags = HideFlags.HideAndDontSave };
                Font.textureRebuilt += Invalidate;
                Build();
            }

            private void Invalidate(Font changed) { if (changed == font) dirty = true; }

            internal void SetFade(float clock, float exit, float title, float choice, float prompt)
            {
                fill = choice;
                float active = 1f - Mathf.SmoothStep(0, 1, (exit - .12f) / .36f);
                float inactive = 1f - Mathf.SmoothStep(0, 1, exit / .19f);
                float dim = inactive * (1f - .65f * Mathf.Abs(choice));
                fade = new Vector4(title * (choice < 0 ? active : dim),
                    title * (choice > 0 ? active : dim), clock, title * prompt);
            }

            private void Build()
            {
                font.RequestCharactersInTexture(glyphs, Size);
                positions.Clear();
                uv.Clear();
                indices.Clear();
                AddLine(left, -1);
                AddLine(right, 1);
                AddLine("[ E ]", 0);
                mesh.Clear();
                mesh.SetVertices(positions);
                mesh.SetUVs(0, uv);
                mesh.SetTriangles(indices, 0);
                dirty = false;
            }

            private void AddLine(string text, int side)
            {
                float width = 0f;
                foreach (char c in text)
                    if (font.GetCharacterInfo(c, out var glyph, Size)) width += glyph.advance;
                float scale = Mathf.Min(14.5f / Size, 146f / Mathf.Max(1, width));
                float x = -width * scale * .5f;
                foreach (char c in text)
                {
                    if (!font.GetCharacterInfo(c, out var glyph, Size)) continue;
                    if (glyph.glyphWidth > 0)
                        Quad(new Rect(x + glyph.minX * scale, glyph.minY * scale,
                            glyph.glyphWidth * scale, glyph.glyphHeight * scale), side, 0,
                            glyph.uvBottomLeft, glyph.uvBottomRight, glyph.uvTopRight, glyph.uvTopLeft);
                    x += glyph.advance * scale;
                }
                if (side == 0) return;
                Quad(new Rect(-17, -29, 14, 20), side, 1, Vector2.zero, Vector2.right, Vector2.one, Vector2.up);
                Quad(new Rect(1, -28, 18, 18), side, 2, Vector2.zero, Vector2.right, Vector2.one, Vector2.up);
            }

            private void Quad(Rect rect, int side, int icon, Vector2 a, Vector2 b, Vector2 c, Vector2 d)
            {
                int index = positions.Count;
                positions.Add(new Vector3(rect.xMin, rect.yMin));
                positions.Add(new Vector3(rect.xMax, rect.yMin));
                positions.Add(new Vector3(rect.xMax, rect.yMax));
                positions.Add(new Vector3(rect.xMin, rect.yMax));
                uv.Add(new Vector4(a.x, a.y, side, icon));
                uv.Add(new Vector4(b.x, b.y, side, icon));
                uv.Add(new Vector4(c.x, c.y, side, icon));
                uv.Add(new Vector4(d.x, d.y, side, icon));
                indices.Add(index); indices.Add(index + 1); indices.Add(index + 2);
                indices.Add(index); indices.Add(index + 2); indices.Add(index + 3);
            }

            private sealed class DrawData
            {
                internal Captions Labels;
                internal TextureHandle Color;
                internal float Aspect;
            }

            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frameData)
            {
                var color = frameData.Get<UniversalResourceData>().activeColorTexture;
                if (!color.IsValid()) return;
                using var b = graph.AddRasterRenderPass("Choice lettering", out DrawData d);
                d.Labels = this;
                d.Aspect = CaptionAspect(graph, color);
                b.SetRenderAttachment(d.Color = color, 0, AccessFlags.ReadWrite);
                b.SetRenderFunc(static (DrawData pass, RasterGraphContext ctx) =>
                {
                    var labels = pass.Labels;
                    if (labels.dirty) labels.Build();
                    var mat = labels.material;
                    mat.SetTexture("_LetterAtlas", labels.font.material.mainTexture);
                    mat.SetVector("_ChoiceFade", labels.fade);
                    mat.SetVector("_ChoiceLayout", new Vector4(pass.Aspect, labels.Fraction,
                        (ctx.GetTextureUVOrigin(pass.Color) == TextureUVOrigin.TopLeft) == SystemInfo.graphicsUVStartsAtTop ? 1f : -1f, labels.fill));
                    ctx.cmd.DrawMesh(labels.mesh, Matrix4x4.identity, mat, 0, 2);
                });
            }

            internal void Dispose()
            {
                Font.textureRebuilt -= Invalidate;
                CoreUtils.Destroy(mesh);
            }
        }
    }
}
