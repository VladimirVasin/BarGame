using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace BarPromenade.Rendering
{
    /// <summary>Wet road tracing in City and native URP SSR in the warehouse.</summary>
    public sealed class SceneScreenSpaceReflectionFeature : ScreenSpaceReflectionRendererFeature
    {
        public const float ReflectionStrength = .35f;
        public const float MaximumRayLength = 20f;
        public const int MaximumRaySteps = 32;
        public const int HistoryWarmupFrames = 2;
        private static readonly int ReadyId = Shader.PropertyToID("_SceneScreenSpaceReflectionReady");
        private Camera historyCamera;
        private Vector3 lastPosition;
        private Quaternion lastRotation;
        private RenderTexture lastTarget;
        private float lastFieldOfView;
        private int lastWidth, lastHeight, lastFrame = -1, warmupUntil;
        private uint lastSourceState;
        private ReadyPass readyPass;
        private SceneScreenSpaceReflectionScope materialScope;
        private bool useCityReflectionMips;

        public bool LastCameraEligible { get; private set; }
        public bool LastCameraReady { get; private set; }
        public Camera LastCamera { get; private set; }
        // Focused A/B diagnostics; cubemap reflections and the saved preference stay on.
        public bool DebugDisableTracing { get; set; }

        public override void Create()
        {
            afterOpaque = false;
            useCityReflectionMips = Application.platform != RuntimePlatform.OSXPlayer ||
                SystemInfo.graphicsDeviceType != GraphicsDeviceType.Metal;
            readyPass = new ReadyPass { renderPassEvent = RenderPassEvent.BeforeRendering };
            ResetHistory();
            base.Create();
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            CameraData cameraData = renderingData.cameraData;
            Camera camera = cameraData.camera;
            ScreenSpaceReflectionVolumeSettings settings = VolumeManager.instance.stack
                .GetComponent<ScreenSpaceReflectionVolumeSettings>();
            LastCamera = camera;
            LastCameraEligible = IsEligible(camera, cameraData.resolveFinalTarget,
                out SceneLightingPresentation presentation, out uint sourceState);
            LastCameraEligible &= !DebugDisableTracing;
            LastCameraReady = false;
            CityRoadReflectionPass road = null;
            if (LastCameraEligible)
            {
                if (materialScope == null || materialScope.Owner != presentation)
                {
                    if (materialScope != null) materialScope.SetRequested(false);
                    materialScope = presentation.GetComponent<SceneScreenSpaceReflectionScope>();
                    if (materialScope == null)
                        materialScope = presentation.gameObject.AddComponent<SceneScreenSpaceReflectionScope>();
                    materialScope.Initialize(presentation);
                }
                materialScope.SetRequested(true);
                var descriptor = cameraData.cameraTargetDescriptor;
                bool discontinuity = historyCamera != camera || lastFrame < Time.frameCount - 1 ||
                    lastWidth != descriptor.width || lastHeight != descriptor.height ||
                    lastTarget != camera.targetTexture || lastSourceState != sourceState ||
                    (camera.transform.position - lastPosition).sqrMagnitude > 4f ||
                    Quaternion.Angle(camera.transform.rotation, lastRotation) > 35f ||
                    Mathf.Abs(camera.fieldOfView - lastFieldOfView) > 3f;
                if (discontinuity) warmupUntil = Time.frameCount + HistoryWarmupFrames;
                LastCameraReady = Time.frameCount >= warmupUntil;
                historyCamera = camera;
                lastFrame = Time.frameCount;
                lastWidth = descriptor.width; lastHeight = descriptor.height;
                lastTarget = camera.targetTexture; lastSourceState = sourceState;
                lastPosition = camera.transform.position; lastRotation = camera.transform.rotation;
                lastFieldOfView = camera.fieldOfView;
                road = materialScope.Road;
                if (road != null)
                {
                    settings.mode.value = ScreenSpaceReflectionVolumeSettings.ReflectionMode.Disabled;
                    // Even while warming up, collect the next opaque frame.
                    LastCameraReady &= road.Prepare(descriptor, discontinuity);
                }
                else
                {
                    Configure(settings, LastCameraReady ? ReflectionStrength : 0f,
                        useCityReflectionMips || presentation is not CityLightingPresentation,
                        presentation is CityLightingPresentation && CityRenderBudget.TryGetActive(camera, out _));
                }
            }
            else
            {
                // Probe/preview renders may interrupt the game camera within a frame.
                // Clear this camera's contribution without discarding the game's history.
                settings.mode.value = ScreenSpaceReflectionVolumeSettings.ReflectionMode.Disabled;
                if (camera == historyCamera) ResetHistory();
            }
            readyPass.Ready = LastCameraReady;
            readyPass.Road = LastCameraReady ? road : null;
            renderer.EnqueuePass(readyPass);
            if (road != null) renderer.EnqueuePass(road);
            else if (LastCameraEligible) base.AddRenderPasses(renderer, ref renderingData);
        }

        private static bool IsEligible(Camera camera, bool finalTarget,
            out SceneLightingPresentation presentation, out uint sourceState)
        {
            presentation = null;
            sourceState = 0;
            if (camera == null || !finalTarget || camera.cameraType != CameraType.Game ||
                camera.orthographic || camera.TryGetComponent(out ScenePresentationExclusion _) ||
                !GraphicsEffectsSettings.CleanReflectionsEnabled) return false;
            presentation = SceneLightingPresentation.Resolve(camera);
            // Only roads and their blended joints can receive City SSR. Both
            // masks are zero at the dry endpoint, including after rain has
            // stopped and the remaining film has evaporated.
            if (presentation is CityLightingPresentation city)
                return city.Root != null && CityWetSurfaceRegistry.CurrentWetness > 0f;
            if (!(presentation is WarehouseCleanPresentation warehouse) || warehouse.IsBlackout) return false;
            // Abrupt source removal must not retain the previous lit floor in history.
            // Continuous brightness changes retain native motion reprojection.
            var lights = warehouse.LightSources;
            for (int i = 0; i < lights.Count && i < 24; i++)
            {
                Light light = lights[i];
                if (light != null && light.isActiveAndEnabled && light.intensity > .001f)
                    sourceState |= 1u << i;
            }
            return sourceState != 0;
        }

        internal static void Configure(ScreenSpaceReflectionVolumeSettings settings, float strength,
            bool useRoughnessMips, bool cityStreet)
        {
            settings.mode.value = ScreenSpaceReflectionVolumeSettings.ReflectionMode.OpaquesOnly;
            settings.reflectionStrength.value = strength;
            settings.resolution.value = ScreenSpaceReflectionVolumeSettings.Resolution.Half;
            settings.upscalingMethod.value = ScreenSpaceReflectionVolumeSettings.UpscalingMethod.Bilateral;
            settings.marchingMethod.value = ScreenSpaceReflectionVolumeSettings.MarchingMethod.Linear;
            settings.maxRayLength.value = MaximumRayLength;
            settings.maxRaySteps.value = cityStreet ? 24 : MaximumRaySteps;
            settings.hitRefinementSteps.value = cityStreet ? 4 : 5;
            settings.objectThickness.value = .325f;
            settings.finalThicknessMultiplier.value = .05f;
            settings.rayLengthFade.value = 2f;
            settings.minimumSmoothness.value = .2f;
            settings.smoothnessFadeStart.value = .45f;
            settings.screenEdgeFadeDistance.value = .2f;
            // The roughness mip chain corrupts City reflections in macOS Metal players.
            // The base trace still uses the material smoothness fade and blends with probes.
            settings.roughnessFilter.value = useRoughnessMips
                ? ScreenSpaceReflectionVolumeSettings.RoughReflectionsQuality.GaussianBlur
                : ScreenSpaceReflectionVolumeSettings.RoughReflectionsQuality.Disabled;
            settings.reflectSky.value = false;
            settings.temporalFiltering.value = false;
            settings.clampReflectedColor.value = true;
            settings.maxColorValue.value = 8f;
        }

        public void ResetHistory()
        {
            if (materialScope != null) materialScope.SetRequested(false);
            historyCamera = null;
            lastTarget = null;
            lastFrame = -1;
            LastCameraReady = false;
        }

        protected override void Dispose(bool disposing)
        {
            ResetHistory();
            Shader.SetGlobalFloat(ReadyId, 0f);
            Shader.SetGlobalVector(CityRoadReflectionPass.ParametersId, Vector4.zero);
            Shader.SetGlobalTexture(CityRoadReflectionPass.HistoryId, Texture2D.blackTexture);
            base.Dispose(disposing);
        }

        private sealed class ReadyPass : ScriptableRenderPass
        {
            public bool Ready;
            internal CityRoadReflectionPass Road;
            private sealed class PassData
            {
                internal float Ready;
                internal Vector4 Parameters;
                internal Matrix4x4 Projection;
            }
            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frameData)
            {
                using IUnsafeRenderGraphBuilder builder = graph.AddUnsafePass(
                    "Scene Screen Space Reflection Scope", out PassData data);
                data.Ready = Ready ? 1f : 0f;
                data.Parameters = Road?.Parameters ?? Vector4.zero;
                data.Projection = Road?.Projection ?? Matrix4x4.identity;
                var history = Road != null ? graph.ImportTexture(Road.Previous) : graph.defaultResources.blackTexture;
                builder.UseTexture(history);
                builder.SetGlobalTextureAfterPass(history, CityRoadReflectionPass.HistoryId);
                builder.AllowPassCulling(false);
                builder.AllowGlobalStateModification(true);
                builder.SetRenderFunc(static (PassData pass, UnsafeGraphContext context) =>
                {
                    context.cmd.SetGlobalFloat(ReadyId, pass.Ready);
                    context.cmd.SetGlobalVector(CityRoadReflectionPass.ParametersId, pass.Parameters);
                    context.cmd.SetGlobalMatrix(CityRoadReflectionPass.ProjectionId, pass.Projection);
                });
            }
        }
    }
}
