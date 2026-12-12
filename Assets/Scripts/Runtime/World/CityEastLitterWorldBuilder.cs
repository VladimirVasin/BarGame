using UnityEngine;

namespace BarPromenade
{
    /// <summary>Rigid shared Blender meshes settle on the existing ground, without per-instance mesh copies.</summary>
    public static class CityEastLitterWorldBuilder
    {
        public const string RootName = "Eastern Roadside Litter";

        internal static System.Collections.Generic.IEnumerable<CompositionStep> BuildSteps(Transform parent, CityEastExitPlan exit, CityLitterGroundSample sample)
        {
            CityEastLitterPlan plan = CityEastLitterPlan.Create(exit);
            yield return new CompositionStep("east_exit_litter_plan", .398f);
            int placed = 0;
            var instancer = new CityLitterInstancer(CityLitterCatalog.Load());
            Transform root = new GameObject(RootName).transform;
            root.SetParent(parent, false);
            int triangles = 0;
            foreach (CityEastLitterPart part in plan.Parts)
            {
                instancer.Place(root, part.Id, part.Item, part.Position, part.Rotation, part.Scale, sample);
                triangles += part.Item.TriangleCount;
                if (++placed % 48 == 0) yield return new CompositionStep("east_exit_litter", .398f);
            }
            GameLog.Debug("city", "east_litter_built", GameLog.Field("parts", plan.Parts.Count),
                GameLog.Field("variants", instancer.VariantCount), GameLog.Field("triangles", triangles));
            yield return new CompositionStep("east_exit_litter", .398f);
        }
    }
}
