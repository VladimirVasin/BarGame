using BarPromenade.Rendering;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace BarPromenade
{
    /// <summary>Scope the shared URP settings to one City gameplay camera render.</summary>
    [DisallowMultipleComponent, RequireComponent(typeof(Camera))]
    internal sealed class CityRenderBudget : MonoBehaviour
    {
        internal const int PixelBudget = 1600 * 900;
        private const string SpatialUpscaler = "amd.fsr1";
        private Camera owner;
        private UniversalRenderPipelineAsset asset;
        private UniversalRenderPipeline upscalerOwner;
        private ScreenSpaceAmbientOcclusionVolumeOverride downsampled;
        private float previousScale, previousDistance;
        internal CityShadowBudget Shadows { get; private set; }
        internal CityGameRoot Root { get; private set; }

        internal static void Install(Camera camera)
        {
            if (!camera.TryGetComponent(out CityRenderBudget budget))
                budget = camera.gameObject.AddComponent<CityRenderBudget>();
            if (!camera.TryGetComponent(out CityShadowBudget shadows))
                shadows = camera.gameObject.AddComponent<CityShadowBudget>();
            budget.Shadows = shadows;
            LocalContactLighting.Install(camera, SceneIds.City);
        }

        internal static float Scale(int width, int height, float configured)
        {
            if (width <= 0 || height <= 0) return configured;
            float limit = Mathf.Sqrt(PixelBudget / ((float)width * height));
            // URP snaps scales within 5% of native back to one.
            return Mathf.Min(configured, limit > .95f ? 1f : limit);
        }

        internal static float ShadowDistance(float fieldOfView, float configured)
        {
            float zoom = .57735027f / Mathf.Tan(.5f * fieldOfView * Mathf.Deg2Rad);
            return Mathf.Min(configured, Mathf.Max(18f, 22f * zoom));
        }

        private void OnEnable()
        {
            owner = GetComponent<Camera>();
            RenderPipelineManager.beginCameraRendering += BeginCamera;
            RenderPipelineManager.endCameraRendering += EndCamera;
        }

        private void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= BeginCamera;
            RenderPipelineManager.endCameraRendering -= EndCamera;
            Restore();
        }

        private void BeginCamera(ScriptableRenderContext context, Camera camera)
        {
            Restore();
            if (camera != owner || camera.orthographic ||
                SceneLightingPresentation.Resolve(camera) is not CityLightingPresentation city ||
                city.Root == null || GraphicsSettings.currentRenderPipeline is not UniversalRenderPipelineAsset urp)
                return;

            // URP reads both settings immediately after beginCameraRendering,
            // before creating the camera data and culling shadow casters.
            Root = city.Root;
            Apply(urp, RenderPipelineManager.currentPipeline as UniversalRenderPipeline,
                camera.pixelWidth, camera.pixelHeight, camera.fieldOfView, camera.targetTexture == null);
        }

        internal void Apply(UniversalRenderPipelineAsset urp, UniversalRenderPipeline pipeline,
            int width, int height, float fov, bool onScreen)
        {
            asset = urp;
            previousScale = asset.renderScale;
            previousDistance = asset.shadowDistance;
            asset.shadowDistance = ShadowDistance(fov, previousDistance);
            // Captures on this same camera request an exact texture size.
            // They still exercise the same lighting and reflection settings.
            if (!onScreen) return;
            float scale = Scale(width, height, previousScale);
            if (scale >= previousScale) return;
            asset.renderScale = scale;
            // The shipped PC asset has no active upscaler. Keep explicitly
            // selected upscalers, including any temporal history they own.
            if (pipeline != null && string.IsNullOrEmpty(pipeline.activeUpscalerName) && FSRUtils.IsSupported() &&
                pipeline.SetUpscaler(SpatialUpscaler))
                upscalerOwner = pipeline;
        }

        internal static bool TryGetActive(Camera camera, out CityRenderBudget budget) =>
            camera.TryGetComponent(out budget) && budget.asset != null;

        // At pre-cull the camera volume stack has been resolved, but SSAO
        // hasn't copied its settings yet. Never edit a shared VolumeProfile.
        internal void PrepareOcclusion(ScreenSpaceAmbientOcclusionVolumeOverride ao)
        {
            if (ao == null || !ao.active || !ao.IsActive() || ao.quality != ScreenSpaceAmbientOcclusionQuality.Custom ||
                ao.downsample) return;
            downsampled = ao;
            ao.downsample = true;
        }

        private void EndCamera(ScriptableRenderContext context, Camera camera)
        {
            if (camera == owner) Restore();
        }

        internal void Restore()
        {
            if (Shadows != null) Shadows.Restore();
            Root = null;
            if (downsampled != null) downsampled.downsample = false;
            downsampled = null;
            if (asset != null)
            {
                asset.renderScale = previousScale;
                asset.shadowDistance = previousDistance;
                asset = null;
            }
            if (upscalerOwner != null && RenderPipelineManager.currentPipeline == upscalerOwner)
                // In URP 17.7 an empty ID clears the active upscaler.
                upscalerOwner.SetUpscaler(string.Empty);
            upscalerOwner = null;
        }
    }
}
