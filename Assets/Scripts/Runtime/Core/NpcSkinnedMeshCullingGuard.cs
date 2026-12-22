using UnityEngine;

namespace BarPromenade
{
    /// <summary>
    /// Keeps modular humanoid meshes visible outside their imported bind pose.
    /// NPC models and their animation banks live in separate FBX files, so the
    /// model importer cannot bake the animated poses into each part's bounds.
    /// </summary>
    public static class NpcSkinnedMeshCullingGuard
    {
        public static int EnableDynamicBounds(Transform modelRoot)
        {
            if (modelRoot == null)
            {
                return 0;
            }

            using var lease = UnityEngine.Pool.ListPool<SkinnedMeshRenderer>.Get(out var renderers);
            modelRoot.GetComponentsInChildren(true, renderers);
            int configuredCount = 0;
            for (int index = 0; index < renderers.Count; index++)
            {
                SkinnedMeshRenderer renderer = renderers[index];
                if (renderer == null)
                {
                    continue;
                }

                // Unity recalculates the current skinned bounds every frame
                // only under this contract. Otherwise a hand, head or whole
                // modular figure can be culled by its bind-pose box.
                if (!renderer.updateWhenOffscreen) renderer.updateWhenOffscreen = true;
                configuredCount++;
            }

            return configuredCount;
        }
    }
}
