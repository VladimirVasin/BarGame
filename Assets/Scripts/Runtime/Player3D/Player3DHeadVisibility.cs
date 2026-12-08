using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace BarPromenade
{
    /// <summary>Hides the real rig's head, neck, face and hair from the eye camera
    /// while the same animated meshes continue to cast their world shadows.</summary>
    public sealed class Player3DHeadVisibility
    {
        public const string HeadBoneName = "head";
        public const string NeckBoneName = "neck";
        public const string FaceBonePrefix = "face.";

        private readonly HashSet<Renderer> sources = new();
        private static readonly Dictionary<Renderer, (ShadowCastingMode original, int holds)> masks = new();
        private static readonly Dictionary<Renderer, List<Renderer>> derived = new();

        internal static void RegisterDerived(Renderer source, Renderer renderer)
        {
            if (!derived.TryGetValue(source, out var surfaces)) derived.Add(source, surfaces = new List<Renderer>());
            surfaces.Add(renderer);
            if (masks.TryGetValue(source, out var mask)) Mask(renderer, mask.holds);
        }

        internal static void UnregisterDerived(Renderer source, Renderer renderer)
        {
            if (!derived.TryGetValue(source, out var surfaces) || !surfaces.Remove(renderer)) return;
            if (surfaces.Count == 0) derived.Remove(source);
            if (masks.TryGetValue(source, out var mask)) Unmask(renderer, mask.holds);
        }

        private static void Mask(Renderer renderer, int holds)
        {
            if (masks.TryGetValue(renderer, out var mask))
                masks[renderer] = (mask.original, mask.holds + holds);
            else
            {
                masks.Add(renderer, (renderer.shadowCastingMode, holds));
                renderer.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
            }
        }

        private static void Unmask(Renderer renderer, int holds)
        {
            if (!masks.TryGetValue(renderer, out var mask)) return;
            if (mask.holds > holds)
                masks[renderer] = (mask.original, mask.holds - holds);
            else
            {
                masks.Remove(renderer);
                if (renderer != null) renderer.shadowCastingMode = mask.original;
            }
        }

        public int HiddenRendererCount { get; private set; }

        /// <summary>
        /// Whether a mesh weighted to this bone is part of the head.
        /// Pure, so the classification can be checked against the real
        /// model rather than assumed.
        /// </summary>
        public static bool IsHeadGeometry(string boneName)
        {
            if (string.IsNullOrEmpty(boneName))
            {
                return false;
            }

            return string.Equals(
                       boneName,
                       HeadBoneName,
                       StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(
                       boneName,
                       NeckBoneName,
                       StringComparison.OrdinalIgnoreCase) ||
                   boneName.StartsWith(
                       FaceBonePrefix,
                       StringComparison.OrdinalIgnoreCase) ||
                   IsHairGeometry(boneName);
        }

        public static bool IsHairGeometry(string boneName) =>
            !string.IsNullOrEmpty(boneName) &&
            (boneName.StartsWith("HairBack.", StringComparison.OrdinalIgnoreCase) ||
             boneName.StartsWith("HairLeft.", StringComparison.OrdinalIgnoreCase) ||
             boneName.StartsWith("HairRight.", StringComparison.OrdinalIgnoreCase));

        /// <summary>
        /// Whether the hero's head is currently on screen at all. Every
        /// first-person view in the game — the counter stool, the cafe seat,
        /// the car, the cableway cabin, the board game — takes it off through
        /// <see cref="Hide"/>, so one question answers all of them without the
        /// asker having to know any of them by name. Anything that hangs over
        /// his head has to ask it first.
        /// </summary>
        public static bool IsHeadDrawn(Player3DAssetRegistry registry)
        {
            if (registry == null)
            {
                return false;
            }

            IReadOnlyList<Player3DMeshBinding> bindings =
                registry.MeshBindings;
            for (int index = 0; index < bindings.Count; index++)
            {
                Player3DMeshBinding binding = bindings[index];
                if (binding != null &&
                    binding.Renderer != null &&
                    binding.Renderer.enabled &&
                    binding.Renderer.shadowCastingMode != ShadowCastingMode.ShadowsOnly &&
                    IsHeadGeometry(binding.BoneName))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Masks head geometry on one rig and returns the handle that restores it. Never null: a rig with no head
        /// bindings simply hides nothing.
        /// </summary>
        public static Player3DHeadVisibility Hide(
            Player3DAssetRegistry registry)
        {
            var visibility = new Player3DHeadVisibility();
            if (registry == null)
            {
                return visibility;
            }

            IReadOnlyList<Player3DMeshBinding> bindings =
                registry.MeshBindings;
            for (int index = 0; index < bindings.Count; index++)
            {
                Player3DMeshBinding binding = bindings[index];
                if (binding == null ||
                    binding.Renderer == null ||
                    !IsHeadGeometry(binding.BoneName))
                {
                    continue;
                }

                var source = binding.Renderer;
                if (!visibility.sources.Add(source)) continue;
                Mask(source, 1);
                if (source.enabled) visibility.HiddenRendererCount++;
                if (derived.TryGetValue(source, out var surfaces))
                    foreach (var surface in surfaces)
                    {
                        if (surface == null) continue;
                        Mask(surface, 1);
                        if (surface.enabled) visibility.HiddenRendererCount++;
                    }
            }

            return visibility;
        }

        public void Restore()
        {
            foreach (var source in sources)
            {
                Unmask(source, 1);
                if (derived.TryGetValue(source, out var surfaces))
                    foreach (var surface in surfaces) Unmask(surface, 1);
            }
            sources.Clear();
            HiddenRendererCount = 0;
        }
    }
}
