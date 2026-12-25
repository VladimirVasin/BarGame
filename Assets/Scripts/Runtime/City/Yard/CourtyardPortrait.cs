using UnityEngine;

namespace BarPromenade
{
    // Bind the permanent portrait once. Only the three expression channels
    // below change with the resident's existing animation clock.
    internal readonly struct CourtyardPortrait
    {
        private readonly SkinnedMeshRenderer face;
        private readonly int blink, raise, frown;

        internal CourtyardPortrait(CityPedestrianAssetRegistry registry, int yardSlot = -1)
        {
            face = null;
            blink = raise = frown = -1;
            bool yard = registry.DesignId == CityPedestrianResources.BabushkaDesignId;
            bool player = registry.DesignId == CityPedestrianResources.WeighAttendantDesignId;
            if (!yard && !player) return;
            foreach (var binding in registry.RendererBindings)
            {
                if (!(binding.Renderer is SkinnedMeshRenderer skin) || skin.sharedMesh.blendShapeCount == 0)
                    continue;
                if (yard)
                {
                    // The bicycle neighbour uses a separate outfit and a free
                    // smoking hand. She never holds the carpet paddle.
                    bool hand = binding.RendererName == "GEO_Hand.R";
                    Set(skin, "Portrait.North", yardSlot == 1 ? 100 : yardSlot < 0 ? 42 : 0);
                    Set(skin, "Portrait.Smoker", yardSlot == 2 || (yardSlot < 0 && hand) ? 100 : 0);
                }
                else Set(skin, "Portrait.Board", 100);
                if (binding.RendererName != "GEO_FaceSurface") continue;
                face = skin;
                blink = CharacterJointDeformation.FindShape(skin.sharedMesh, "Face.Blink");
                raise = CharacterJointDeformation.FindShape(skin.sharedMesh, "Face.Raise");
                frown = CharacterJointDeformation.FindShape(skin.sharedMesh, "Face.Frown");
            }
        }

        private static void Set(SkinnedMeshRenderer skin, string shape, float weight)
        {
            int index = CharacterJointDeformation.FindShape(skin.sharedMesh, shape);
            if (index >= 0) skin.SetBlendShapeWeight(index, weight);
        }

        internal void Apply(float seconds, float effort, float curiosity)
        {
            if (!face || !face.isVisible) return;
            float shut = Mathf.Clamp01(1f - Mathf.Abs(Mathf.Repeat(seconds, 3.83f) - 1.7f) / .113f);
            Set(blink, Mathf.Max(shut * 100f, effort * 36f));
            Set(raise, curiosity * 62f);
            Set(frown, effort * 67f);
        }

        private void Set(int index, float weight)
        {
            if (index >= 0 && face.GetBlendShapeWeight(index) != weight)
                face.SetBlendShapeWeight(index, weight);
        }
    }
}
