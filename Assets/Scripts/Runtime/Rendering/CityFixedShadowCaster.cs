using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace BarPromenade.Rendering
{
    // Only rigid shell regions and archived ground opt in. Hinges, machinery, glass,
    // signs, people and vehicles stay in the live shadow renderer lists.
    [DisallowMultipleComponent]
    internal sealed class CityFixedShadowCaster : MonoBehaviour
    {
        private MeshRenderer part;
        private Bounds published;

        internal static void BindShell(Transform root, string first, string second = null)
        {
            if (!root) return;
            foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (renderer.staticShadowCaster || renderer.shadowCastingMode != ShadowCastingMode.On ||
                    !renderer.enabled || renderer.TryGetComponent<CityFixedShadowCaster>(out _)) continue;
                string name = renderer.name;
                if (!name.StartsWith(first, StringComparison.Ordinal) &&
                    (second == null || !name.StartsWith(second, StringComparison.Ordinal))) continue;
                if (name.EndsWith(" BacklitSign", StringComparison.Ordinal) ||
                    !renderer.sharedMaterial || renderer.sharedMaterial.renderQueue >= (int)RenderQueue.AlphaTest) continue;
                renderer.gameObject.AddComponent<CityFixedShadowCaster>();
            }
        }

        private void OnEnable()
        {
            part = GetComponent<MeshRenderer>();
            if (!part) return;
            part.staticShadowCaster = true;
            published = CityStreetDetail.BatchBounds(part.localBounds, part.transform.localToWorldMatrix);
            CityShadowFootprint.Invalidate(published);
            CityStreetDetail.GeometryChanged();
        }

        private void OnDisable()
        {
            if (part) part.staticShadowCaster = false;
            // The bank can already have moved or lost its renderer.
            CityShadowFootprint.Invalidate(published);
            CityStreetDetail.GeometryChanged();
        }
    }
}
