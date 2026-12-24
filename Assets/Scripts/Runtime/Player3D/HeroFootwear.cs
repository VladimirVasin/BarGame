using System;
using System.Collections.Generic;
using UnityEngine;

namespace BarPromenade
{
    // Both pairs use the existing four foot renderers. A change of last
    // preserves all camera, wardrobe, toe roll, mud and bathing bindings.
    internal sealed class HeroFootwear
    {
        private readonly struct Part
        {
            internal readonly SkinnedMeshRenderer Skin;
            internal readonly Mesh Leather, Canvas;

            internal Part(SkinnedMeshRenderer skin, SkinnedMeshRenderer donor)
            {
                Skin = skin;
                Leather = skin.sharedMesh;
                Canvas = donor.sharedMesh;
                Transform[] bones = skin.bones, other = donor.bones;
                if (bones.Length != other.Length || Canvas.blendShapeCount != Leather.blendShapeCount)
                    throw new InvalidOperationException("Incompatible footwear on " + skin.name);
                for (int i=0; i<bones.Length; i++)
                    if (bones[i].name != other[i].name)
                        throw new InvalidOperationException("Mismatched footwear joint " + other[i].name);
                static string Channel(string key) => key.Substring(key.LastIndexOf("Boot", StringComparison.Ordinal));
                for (int i=0; i<Canvas.blendShapeCount; i++)
                    if (!Leather.GetBlendShapeName(i).EndsWith(Channel(Canvas.GetBlendShapeName(i)), StringComparison.Ordinal))
                        throw new InvalidOperationException("Mismatched ankle or toe channel " + skin.name);
            }
        }

        private readonly Part[] parts;
        private readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
        private static readonly int BaseMap = Shader.PropertyToID("_BaseMap");
        private static readonly int Main = Shader.PropertyToID("_MainTex");
        private readonly Texture2D canvas;
        internal bool Worn { get; private set; }

        internal HeroFootwear(IReadOnlyList<Renderer> boots)
        {
            var donor = Resources.Load<GameObject>("Player/TornSneakers");
            canvas = Resources.Load<Texture2D>("Player/FadedCanvas");
            if (!canvas || !donor) throw new InvalidOperationException("Missing hero canvas shoes.");
            parts = new Part[boots.Count];
            var shapes = donor.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            for (int i=0; i<parts.Length; i++)
            {
                var skin = (SkinnedMeshRenderer)boots[i];
                parts[i] = new Part(skin,Array.Find(shapes,s=>s.name==skin.name));
            }
        }

        internal void Change(bool worn)
        {
            if (Worn==worn) return;
            Worn = worn;
            foreach (var part in parts)
            {
                var skin = part.Skin;
                skin.sharedMesh = worn ? part.Canvas : part.Leather;
                skin.GetPropertyBlock(block);
                Texture surface = worn ? canvas : skin.sharedMaterial.mainTexture;
                if (!surface) surface = Texture2D.whiteTexture;
                if (skin.name.StartsWith("CLO_BootSole",StringComparison.Ordinal))
                {
                    Color tint = worn ? Color.white : new Color32(52,44,36,255);
                    block.SetColor("_BaseColor",tint);
                    block.SetColor("_Color",tint);
                }
                block.SetTexture(BaseMap,surface);
                block.SetTexture(Main,surface);
                skin.SetPropertyBlock(block);
            }
        }

        internal Texture2D TextureFor(Renderer target, Texture2D other)
        {
            if (Worn)
                foreach (var part in parts)
                    if (part.Skin == target) return canvas;
            return other;
        }
    }
}
