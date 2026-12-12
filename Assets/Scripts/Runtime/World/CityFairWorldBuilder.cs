using System;
using System.Collections.Generic;
using UnityEngine;

namespace BarPromenade
{
    public static class CityFairWorldBuilder
    {
        public static CityFairWorld Build(Transform parent, CityFairPlan plan)
        {
            CityFairWorld result = null;
            RuntimeComposition.RunSynchronously(BuildSteps(parent, plan, false, world => result = world).GetEnumerator());
            return result;
        }

        internal static IEnumerable<CompositionStep> BuildSteps(Transform parent, CityFairPlan plan, bool staged,
            Action<CityFairWorld> completed = null)
        {
            if (parent == null) throw new ArgumentNullException(nameof(parent));
            if (plan == null) throw new ArgumentNullException(nameof(plan));
            if (!plan.IsEnabled) yield break;
            var host = new GameObject("City Fair");
            host.transform.SetParent(parent, false);
            var world = host.AddComponent<CityFairWorld>();
            foreach (var step in world.BuildSteps(plan, staged)) yield return step;
            completed?.Invoke(world);
        }
    }
}
