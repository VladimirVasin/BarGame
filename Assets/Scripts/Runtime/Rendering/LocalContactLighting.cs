using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace BarPromenade
{
    // Only the gameplay camera owns these values. The renderer has resolved
    // its stack at pre-cull and URP copies it into the existing GTAO pass next.
    [DisallowMultipleComponent, RequireComponent(typeof(Camera))]
    internal sealed class LocalContactLighting : MonoBehaviour
    {
        private Camera owner;
        private Vector3 target, previous;
        private ScreenSpaceAmbientOcclusionVolumeOverride applied;

        internal static void Install(Camera camera, string area)
        {
            if (!camera.TryGetComponent(out LocalContactLighting lighting))
                lighting = camera.gameObject.AddComponent<LocalContactLighting>();
            // Indirect occlusion, radius in metres and contribution to direct
            // lighting. Keep the reach shorter around faces and furniture.
            lighting.target = area switch
            {
                SceneIds.City => new Vector3(1.16f, .52f, .46f),
                SceneIds.BarInterior => new Vector3(.98f, .34f, .38f),
                SceneIds.StairwellInterior => new Vector3(1.12f, .42f, .44f),
                SceneIds.SupermarketInterior => new Vector3(1.04f, .36f, .42f),
                _ => throw new System.ArgumentOutOfRangeException(nameof(area))
            };
        }

        private void OnEnable()
        {
            owner = GetComponent<Camera>();
            RenderPipelineManager.endCameraRendering += EndCamera;
        }

        internal void Prepare(ScreenSpaceAmbientOcclusionVolumeOverride ao)
        {
            Restore();
            if (ao == null || !ao.active || !ao.IsActive() || ao.afterOpaque ||
                ao.mode != ScreenSpaceAmbientOcclusionMode.GTAO ||
                ao.quality != ScreenSpaceAmbientOcclusionQuality.Custom) return;
            previous = new Vector3(ao.intensity, ao.radius, ao.directLightingStrength);
            applied = ao;
            Set(target);
        }

        private void Set(Vector3 values)
        {
            applied.intensity = values.x;
            applied.radius = values.y;
            applied.directLightingStrength = values.z;
        }

        private void EndCamera(ScriptableRenderContext context, Camera camera)
        {
            if (camera == owner) Restore();
        }

        private void OnDisable()
        {
            RenderPipelineManager.endCameraRendering -= EndCamera;
            Restore();
        }

        private void Restore()
        {
            if (applied != null) Set(previous);
            applied = null;
        }
    }
}
