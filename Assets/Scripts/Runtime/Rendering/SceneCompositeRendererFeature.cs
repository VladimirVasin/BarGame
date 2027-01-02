using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;

namespace BarPromenade.Rendering
{
    public sealed class SceneCompositeRendererFeature : ScriptableRendererFeature
    {
        private const string MaterialResource = "Materials/SceneComposite";

        [SerializeField] private Material compositeMaterial;
        [SerializeField] private RenderPassEvent injectionPoint =
            RenderPassEvent.AfterRenderingPostProcessing;

        private SceneCompositePass pass;
        private CleanGlobalsPass globalsPass;
        private CityStreetViewRangePass streetRangePass;
        private HomeToiletUnderwaterPass toiletUnderwaterPass;
        private AlpineColdFrostPass coldFrostPass;
        private OpeningNightmareFoldPass openingFold;
        private NpcNameplatePass nameplatePass;
        private bool loggedMissingResources;
        private WarehouseFanVolumePass volumePass;
        private AlpineVillageLightVolumePass villageVolumePass;
        private MothersHouseLightVolumePass mothersHouseVolumePass;
        private OutdoorFogPass outdoorFogPass;
        private bool volumeScheduled;
        private bool villageVolumeScheduled;
        private bool mothersHouseVolumeScheduled;

        public Material CompositeMaterial => compositeMaterial;

        internal RenderTexture DebugHangoverOptics => pass?.HangoverOptics;
        internal bool DebugCleanSmaaApplied => pass != null && pass.SmaaApplied;
        internal bool DebugCleanHalationApplied => pass != null && pass.HalationApplied;
        internal int DebugHawthornSnapshotCount => pass?.HawthornHistory.CaptureCount ?? 0;
        internal bool DebugHawthornSnapshotValid => pass != null && pass.HawthornHistory.HasSnapshot;
        internal RenderTexture DebugHawthornSnapshotTexture => pass?.HawthornHistory.Texture;
        internal float DebugHawthornSnapshotAge => pass?.HawthornHistory.AgeSeconds ?? 0f;
        internal float DebugHawthornAfterimageStrength => pass?.HawthornHistory.Strength ?? 0f;
        internal bool DebugCleanVolumeApplied =>
            volumeScheduled && volumePass != null && volumePass.LastLightIndex >= 0 ||
            villageVolumeScheduled && villageVolumePass != null && villageVolumePass.LastSourceCount > 0 ||
            mothersHouseVolumeScheduled && mothersHouseVolumePass != null && mothersHouseVolumePass.LastSourceCount > 0;
        internal Vector2Int DebugOutdoorFogResolution => outdoorFogPass?.LastResolution ?? Vector2Int.zero;
        internal Vector2Int DebugCleanVolumeResolution => mothersHouseVolumeScheduled
            ? mothersHouseVolumePass?.LastResolution ?? Vector2Int.zero : villageVolumeScheduled
            ? villageVolumePass?.LastResolution ?? Vector2Int.zero
            : volumePass?.LastResolution ?? Vector2Int.zero;
        internal int DebugAlpineVolumeSourceCount => villageVolumeScheduled
            ? villageVolumePass?.LastSourceCount ?? 0 : 0;
        internal int DebugMothersHouseVolumeSourceCount => mothersHouseVolumeScheduled
            ? mothersHouseVolumePass?.LastSourceCount ?? 0 : 0;
        internal Vector2Int DebugMothersHouseVolumeResolution => mothersHouseVolumeScheduled
            ? mothersHouseVolumePass?.LastResolution ?? Vector2Int.zero : Vector2Int.zero;
        internal bool DebugMothersHouseDepthRepairDisabled
        {
            get => mothersHouseVolumePass?.DebugDisableDepthRepair ?? false;
            set { if (mothersHouseVolumePass != null) mothersHouseVolumePass.DebugDisableDepthRepair = value; }
        }

        internal int DebugNameplateCandidateCount => nameplatePass?.CandidateCount ?? 0;
        internal Rect DebugNameplatePanelRect => nameplatePass?.LastPanelRect ?? default;
        internal float DebugNameplateOpacity => nameplatePass?.LastOpacity ?? 0f;
        internal string DebugNameplateText => nameplatePass?.LastText ?? string.Empty;
        internal bool DebugTryGetNameplate(NpcNameplateTarget target, out Rect rect, out float opacity)
        {
            if (nameplatePass != null) return nameplatePass.TryGetLayout(target, out rect, out opacity);
            rect = default;
            opacity = 0f;
            return false;
        }

        public override void OnCameraPreCull(ScriptableRenderer renderer, in CameraData cameraData)
        {
            Camera camera = cameraData.camera;
            RuntimePerformanceCapture.ObserveCamera(in cameraData);
            if (CityRenderBudget.TryGetActive(camera, out CityRenderBudget budget))
                budget.PrepareOcclusion(
                    VolumeManager.instance.stack.GetComponent<ScreenSpaceAmbientOcclusionVolumeOverride>());
            if (camera.cameraType == CameraType.Game && !camera.orthographic &&
                camera.TryGetComponent(out LocalContactLighting contacts) && contacts.isActiveAndEnabled)
                contacts.Prepare(VolumeManager.instance.stack.GetComponent<ScreenSpaceAmbientOcclusionVolumeOverride>());
            CityFacadeBake.Flush();
            CityShadowBudget.Prepare(camera);
        }

        public override void Create()
        {
            ResolveResources();
            streetRangePass?.Dispose();
            streetRangePass = new CityStreetViewRangePass();

            pass?.Dispose();
            volumePass?.Dispose();
            volumePass = new WarehouseFanVolumePass();
            villageVolumePass?.Dispose();
            villageVolumePass = new AlpineVillageLightVolumePass();
            mothersHouseVolumePass?.Dispose();
            mothersHouseVolumePass = new MothersHouseLightVolumePass();
            outdoorFogPass?.Dispose();
            outdoorFogPass = new OutdoorFogPass();
            toiletUnderwaterPass?.Dispose();
            coldFrostPass?.Dispose();
            nameplatePass?.Dispose();
            nameplatePass = new NpcNameplatePass { renderPassEvent = injectionPoint };
            toiletUnderwaterPass = new HomeToiletUnderwaterPass();
            openingFold?.Dispose();
            openingFold = new OpeningNightmareFoldPass { renderPassEvent = injectionPoint };
            coldFrostPass = new AlpineColdFrostPass
            {
                // URP groups 550..599 before its DOF, bloom and tonemapping.
                // Share the composite's after-post event, then enqueue frost
                // first: URP's stable sort preserves that order within it.
                renderPassEvent = injectionPoint
            };
            pass = new SceneCompositePass
            {
                renderPassEvent = injectionPoint
            };
            // Camera-scoped lighting flags also clear for preview and cube captures.
            globalsPass = new CleanGlobalsPass
            {
                renderPassEvent = RenderPassEvent.BeforeRendering
            };
        }

        public override void AddRenderPasses(
            ScriptableRenderer renderer,
            ref RenderingData renderingData)
        {
            HawthornHealingPulse.AdvanceFrame();
            volumeScheduled = false;
            villageVolumeScheduled = false;
            mothersHouseVolumeScheduled = false;
            pass?.ResetDebugState();
            CameraData cameraData = renderingData.cameraData;
#if BP_GRAPHICS_BENCH && !UNITY_EDITOR
            WorldPerformanceProbe.Observe(in cameraData, renderingData.lightData.visibleLights.Length);
            CityPerformanceJourney.Observe(in cameraData, renderingData.lightData.visibleLights.Length);
#endif
            // Native culling has consumed the direct-light list. Bounce,
            // halos and local air still read the full scheduled fixture state.
            if (CityRenderBudget.TryGetActive(cameraData.camera, out var cityBudget) && cityBudget.Shadows != null)
                cityBudget.Shadows.RestoreFixtures();
            if (CityStreetViewRange.IsActive(cameraData.camera))
            {
                renderer.EnqueuePass(streetRangePass);
                if (cameraData.renderType == CameraRenderType.Base && cameraData.resolveFinalTarget &&
                    SceneLightingPresentation.Resolve(cameraData.camera) is CityLightingPresentation city &&
                    city.WindowLights != null)
                    city.WindowLights.EnqueueShadows(renderer);
            }
            if (toiletUnderwaterPass != null && cameraData.resolveFinalTarget &&
                toiletUnderwaterPass.IsNeeded(cameraData.camera))
                renderer.EnqueuePass(toiletUnderwaterPass);
            bool excluded = cameraData.camera.TryGetComponent(
                out ScenePresentationExclusion _);
            bool present = !excluded &&
                cameraData.cameraType == CameraType.Game &&
                cameraData.resolveFinalTarget &&
                compositeMaterial != null;
            if (outdoorFogPass != null && outdoorFogPass.Setup(cameraData.camera,
                    present && cameraData.renderType == CameraRenderType.Base && GraphicsEffectsSettings.CleanVolumeEnabled))
                renderer.EnqueuePass(outdoorFogPass);
            int outputWidth = cameraData.cameraTargetDescriptor.width;
            int outputHeight = cameraData.cameraTargetDescriptor.height;
            // A shot can close even on an already pillarboxed display. Keep
            // its mask independent of the player's saved presentation ratio.
            float aspectFraction = GraphicsEffectsSettings.AspectRatio43Enabled
                ? AspectFraction43(outputWidth, outputHeight, out _) : 1f;
            if (cameraData.camera.TryGetComponent(out PlayerCameraFollow follow) && follow.FixedPoseActive)
                // Keep one texel for lens divisions until the transition covers the frame.
                aspectFraction = Mathf.Max(1f / Mathf.Max(1, outputWidth),
                    aspectFraction * (1f - Mathf.Clamp01(follow.FixedPoseCrop)));
            int effectiveWidth = Mathf.Max(1, Mathf.RoundToInt(outputWidth * aspectFraction));

            // Lens strengths are authored in a fixed reference pixel space;
            // the picture itself always retains the full camera target resolution.
            Vector2Int referenceResolution = LensReferenceResolution(effectiveWidth, outputHeight);

            SceneLightingPresentation lighting = SceneLightingPresentation.Resolve(cameraData.camera);
            bool cleanWorld = present && !excluded &&
                lighting != null;
            SceneLightingPresentation.ClearCameraGlobals();
            if (lighting != null) lighting.PrepareForCamera(cameraData.camera);
            Vector4 cleanEffects = cleanWorld ? new Vector4(
                GraphicsEffectsSettings.CleanReflectionsEnabled ? 1f : 0f,
                GraphicsEffectsSettings.CleanDirectionalHighlightsEnabled ? 1f : 0f,
                GraphicsEffectsSettings.CleanBounceEnabled ? 1f : 0f, 0f) : Vector4.zero;
            SceneLocalLightParameters localLights = null;
            if (cleanWorld && GraphicsEffectsSettings.CleanVolumeEnabled && villageVolumePass != null &&
                lighting is ISceneLocalLightVolumeSource local && villageVolumePass.Setup(cameraData.camera, local))
            {
                villageVolumeScheduled = true;
                localLights = villageVolumePass.Parameters;
                renderer.EnqueuePass(villageVolumePass);
            }
            if (cleanWorld && GraphicsEffectsSettings.CleanVolumeEnabled && mothersHouseVolumePass != null &&
                lighting is IMothersHouseLightVolumeSource interior && mothersHouseVolumePass.Setup(cameraData.camera, interior))
            {
                mothersHouseVolumeScheduled = true;
                renderer.EnqueuePass(mothersHouseVolumePass);
            }
            globalsPass.Setup(cleanEffects, localLights, mothersHouseVolumeScheduled
                ? mothersHouseVolumePass.ConfiguredSourceCount : 0);
            if (cleanWorld && GraphicsEffectsSettings.CleanVolumeEnabled &&
                volumePass != null && volumePass.Setup(lighting.VolumeLight))
            {
                volumeScheduled = true;
                renderer.EnqueuePass(volumePass);
            }
            renderer.EnqueuePass(globalsPass);

            bool cityEclipse = AlcoholBlackout.CitySkyFor(cameraData.camera) > 0f;
            if (cameraData.resolveFinalTarget && (cityEclipse || OpeningNightmareStage.TryGetFold(cameraData.camera, out _)))
            {
                // The ridge replaces clear sky pixels. Draw outdoor snow over that sky.
                openingFold.renderPassEvent = cityEclipse || OpeningNightmareStage.HasOutdoorSnow
                    ? RenderPassEvent.BeforeRenderingTransparents : injectionPoint;
                renderer.EnqueuePass(openingFold);
            }

            bool frostNeeded = coldFrostPass != null && cameraData.resolveFinalTarget &&
                coldFrostPass.IsNeeded(cameraData.camera);
            if (frostNeeded)
            {
                // The frost uses the same visible window that the following
                // composite crops.
                coldFrostPass.Setup(present ? aspectFraction : 1f);
                renderer.EnqueuePass(coldFrostPass);
            }

            if (!present)
            {
                EnqueueNameplates(renderer, cameraData, 1f);
                return;
            }

            // The vertigo whirlpool is projected here rather than in
            // gameplay: this runs after every LateUpdate, so the camera pose
            // is final and the eye cannot lag a frame behind an orbiting
            // camera. An excluded camera renders something else entirely -
            // projecting the hero through its frustum would be nonsense.
            IntoxicationRenderParameters intoxication =
                IntoxicationRenderState.Current;
            Vector4 vertigo = Vector4.zero;
            Vector4 vertigoShape = Vector4.zero;
            if (!excluded)
            {
                IntoxicationWhirlpool.TryResolve(
                    cameraData.camera.WorldToViewportPoint(
                        intoxication.VertigoEyeWorldPosition),
                    aspectFraction,
                    effectiveWidth,
                    outputHeight,
                    intoxication.VertigoTwistRadians,
                    intoxication.VertigoCorePixels,
                    out vertigo,
                    out vertigoShape);
            }

            pass.Setup(compositeMaterial, aspectFraction, intoxication,
                vertigo, vertigoShape, referenceResolution,
                GraphicsEffectsSettings.CleanAntialiasingEnabled && !excluded,
                cleanWorld ? lighting : null,
                cameraData.camera, renderingData.lightData.visibleLights, follow ? follow.PeepholeLook : null);
            if (pass.ShouldRender)
                renderer.EnqueuePass(pass);
            if (!PistolChoiceStage.Enqueue(renderer, cameraData, aspectFraction, injectionPoint))
                EnqueueNameplates(renderer, cameraData, aspectFraction);
        }

        private void EnqueueNameplates(ScriptableRenderer renderer, CameraData cameraData, float fraction)
        {
            if (nameplatePass == null || !cameraData.resolveFinalTarget ||
                !nameplatePass.IsNeeded(cameraData.camera)) return;
            // The final URP upscale runs after the world composite. Keep
            // captions in output pixels alongside the native overlay UI.
            nameplatePass.renderPassEvent = cameraData.renderScale < 1f &&
                CityRenderBudget.TryGetActive(cameraData.camera, out _)
                ? RenderPassEvent.AfterRendering : injectionPoint;
            nameplatePass.Setup(fraction);
            renderer.EnqueuePass(nameplatePass);
        }

        /// <summary>
        /// The fraction of the output width a centered 4:3 window keeps,
        /// and that window's width in pixels. 1 on a display already at
        /// or narrower than 4:3.
        /// </summary>
        public static float AspectFraction43(
            int outputWidth,
            int outputHeight,
            out int windowWidth)
        {
            windowWidth = outputWidth;
            float croppedWidth = outputHeight * (4f / 3f);
            if (croppedWidth >= outputWidth || outputWidth <= 0)
            {
                return 1f;
            }

            windowWidth = Mathf.Max(1, Mathf.RoundToInt(croppedWidth));
            return croppedWidth / outputWidth;
        }

        private static Vector2Int LensReferenceResolution(int width, int height)
        {
            float aspect = Mathf.Max(1, width) / (float)Mathf.Max(1, height);
            return aspect >= 16f / 9f
                ? new Vector2Int(640, Mathf.Max(1, Mathf.RoundToInt(640f / aspect)))
                : new Vector2Int(Mathf.Max(1, Mathf.RoundToInt(360f * aspect)), 360);
        }

        public void SetConfiguration(Material material)
        {
            compositeMaterial = material;
            Create();
        }

        protected override void Dispose(bool disposing)
        {
            pass?.Dispose();
            pass = null;
            volumePass?.Dispose();
            volumePass = null;
            villageVolumePass?.Dispose();
            villageVolumePass = null;
            mothersHouseVolumePass?.Dispose();
            mothersHouseVolumePass = null;
            outdoorFogPass?.Dispose();
            outdoorFogPass = null;
            globalsPass = null;
            streetRangePass?.Dispose();
            streetRangePass = null;
            toiletUnderwaterPass?.Dispose();
            toiletUnderwaterPass = null;
            coldFrostPass?.Dispose();
            coldFrostPass = null;
            openingFold?.Dispose();
            openingFold = null;
            nameplatePass?.Dispose();
            nameplatePass = null;
        }

        private void ResolveResources()
        {
            if (compositeMaterial == null)
            {
                compositeMaterial = Resources.Load<Material>(MaterialResource);
            }

            if (compositeMaterial != null)
            {
                loggedMissingResources = false;
                return;
            }

            if (!loggedMissingResources)
            {
                Debug.LogWarning(
                    "Scene composite is disabled because its shared material is missing.");
                loggedMissingResources = true;
            }
        }

        /// <summary>Keep optional world lighting local to the GPU camera timeline.</summary>
        private sealed class CleanGlobalsPass : ScriptableRenderPass
        {
            private static readonly int CleanEffectsId = Shader.PropertyToID("_WarehouseCleanEffects");
            private static readonly int FacadeContactsId = Shader.PropertyToID("_CityFacadeContacts");
            private static readonly int InteriorAirCountId = Shader.PropertyToID("_MothersHouseAirSourceCount");
            private static readonly int SurfaceReflectionCountId = Shader.PropertyToID("_SceneSurfaceReflectionCount");
            private Vector4 cleanEffects;
            private SceneLocalLightParameters localLights;
            private int interiorAirCount;
            private int surfaceReflectionCount;

            private sealed class PassData
            {
                public Vector4 CleanEffects;
                public readonly SceneLocalLightParameters LocalLights = new SceneLocalLightParameters();
                public int InteriorAirCount;
                public int SurfaceReflectionCount;
                public bool FacadeContacts;
            }

            public void Setup(Vector4 effects, SceneLocalLightParameters lights, int houseAirCount)
            {
                cleanEffects = effects;
                localLights = lights;
                interiorAirCount = houseAirCount;
                // Providers bind receivers during PrepareForCamera. Retain
                // the count on this camera's GPU timeline, including zero.
                surfaceReflectionCount = Shader.GetGlobalInt(SurfaceReflectionCountId);
            }

            public override void RecordRenderGraph(
                RenderGraph renderGraph,
                ContextContainer frameData)
            {
                using IUnsafeRenderGraphBuilder builder =
                    renderGraph.AddUnsafePass(
                        "Scene Lighting Globals",
                        out PassData data);
                data.CleanEffects = cleanEffects;
                data.LocalLights.CopyFrom(localLights);
                data.LocalLights.ResolveShadowIndices(frameData.Get<UniversalLightData>());
                data.InteriorAirCount = interiorAirCount;
                data.SurfaceReflectionCount = surfaceReflectionCount;
                Camera camera = frameData.Get<UniversalCameraData>().camera;
                data.FacadeContacts = CityRenderBudget.TryGetActive(camera, out _) &&
                    camera.TryGetComponent(out LocalContactLighting contacts) && contacts.isActiveAndEnabled;
                // The pass writes no texture, so the graph would prune it.
                builder.AllowPassCulling(false);
                builder.AllowGlobalStateModification(true);
                builder.SetRenderFunc(
                    static (PassData passData, UnsafeGraphContext context) =>
                    {
                        context.cmd.SetGlobalVector(CleanEffectsId, passData.CleanEffects);
                        context.cmd.SetGlobalFloat(FacadeContactsId, passData.FacadeContacts ? 1f : 0f);
                        passData.LocalLights.BindGlobals(context.cmd);
                        context.cmd.SetGlobalInt(InteriorAirCountId, passData.InteriorAirCount);
                        context.cmd.SetGlobalInt(SurfaceReflectionCountId, passData.SurfaceReflectionCount);
                        context.cmd.SetGlobalInt(OutdoorFogPass.ActiveId, 0);
                    });
            }
        }

        private sealed class SceneCompositePass : ScriptableRenderPass
        {
            private static readonly int AspectFractionId =
                Shader.PropertyToID("_SceneAspectFraction");
            private static readonly int ArrivalDarknessId = Shader.PropertyToID("_ArrivalDarkness");
            private static readonly int IntoxicationPixelSizeId = Shader.PropertyToID("_IntoxicationPixelSize");
            private static readonly int IntoxicationVignetteId =
                Shader.PropertyToID("_IntoxicationVignette");
            private static readonly int IntoxicationGhostPixelsId =
                Shader.PropertyToID("_IntoxicationGhostPixels");
            private static readonly int IntoxicationWarpId =
                Shader.PropertyToID("_IntoxicationWarp");
            private static readonly int IntoxicationWarmthId =
                Shader.PropertyToID("_IntoxicationWarmth");
            private static readonly int HangoverUvUpId = Shader.PropertyToID("_HangoverUvUp");
            private static readonly int HangoverLensId = Shader.PropertyToID("_HangoverLens");
            private static readonly int IntoxicationExposurePulseId =
                Shader.PropertyToID("_IntoxicationExposurePulse");
            private static readonly int IntoxicationTimeId =
                Shader.PropertyToID("_IntoxicationTime");
            private static readonly int IntoxicationVertigoId =
                Shader.PropertyToID("_IntoxicationVertigo");
            private static readonly int IntoxicationVertigoShapeId =
                Shader.PropertyToID("_IntoxicationVertigoShape");
            private static readonly int HawthornPulseId = Shader.PropertyToID("_HawthornPulse");
            private static readonly int HawthornAfterimageId = Shader.PropertyToID("_HawthornAfterimage");
            private static readonly int HawthornSnapshotId = Shader.PropertyToID("_HawthornSnapshot");
            private static readonly int WaveOriginId = Shader.PropertyToID("_HangoverWaveOrigin");
            private static readonly int WaveDirectionId = Shader.PropertyToID("_HangoverWaveDirection");
            private static readonly int WaveDepthId = Shader.PropertyToID("_HangoverWaveDepth");
            private static readonly int HangoverNightId = Shader.PropertyToID("_HangoverNight");
            private static readonly int HangoverSensitivityId = Shader.PropertyToID("_HangoverSensitivity");
            private static readonly int FocusEyeId = Shader.PropertyToID("_BlackoutFocusEye");
            private static readonly int FocusDirectionId = Shader.PropertyToID("_BlackoutFocusDirection");
            private static readonly int FocusDepthId = Shader.PropertyToID("_BlackoutFocusDepth");
            private static readonly int SoftSceneId = Shader.PropertyToID("_BlackoutSoftScene");
            private static readonly int CoarseSceneId = Shader.PropertyToID("_BlackoutCoarseScene");
            private readonly CleanSmaaPass smaa = new CleanSmaaPass();
            private readonly HangoverLightHistory lightHistory = new HangoverLightHistory();
            internal RenderTexture HangoverOptics => lightHistory.Texture;
            private readonly CleanHalationPass halation = new CleanHalationPass();
            internal HawthornAfterimageHistory HawthornHistory { get; } = new HawthornAfterimageHistory();
            private sealed class CompositeData
            {
                internal Material Material;
                internal TextureHandle Source, Snapshot, Optics, Trail;
                internal float LightSensitivity, Night;
                internal Vector4 Pulse, Afterimage, FocusEye, FocusDirection, Hangover;
                internal int MaterialPass;
                internal TextureHandle FocusDepth, SoftScene, CoarseScene, WaveDepth;
                internal Vector4 WaveOrigin, WaveDirection;
            }
            private Material material;
            private bool nativeEffectsNeeded, antialiasing, halationEnabled, hasFixtureMask;
            private float currentAspect = 1f, arrivalDarkness;
            private Vector4 focusEye, hangover, waveDirection;
            private Vector4 focusDirection;
            public bool SmaaApplied { get; private set; }
            public bool HalationApplied { get; private set; }
            private float eyeClosure, watchGlare;
            private static readonly int WatchGlareId = Shader.PropertyToID("_WatchGlare");
            private static readonly int EyeClosureId = Shader.PropertyToID("_EyeClosure");
            private static readonly int BlackoutLensId = Shader.PropertyToID("_BlackoutLens");
            private static readonly int PeepholeId = Shader.PropertyToID("_PeepholeLens");
            private bool peephole;
            public bool ShouldRender => peephole || nativeEffectsNeeded || antialiasing || halationEnabled || arrivalDarkness > 0f || eyeClosure > 0f || watchGlare > 0f;
            public SceneCompositePass() => profilingSampler = new ProfilingSampler("World Composite");
            public void ResetDebugState() { SmaaApplied = false; HalationApplied = false; }

            public void Setup(
                Material composite,
                float aspectFraction,
                IntoxicationRenderParameters intoxication,
                Vector4 vertigo,
                Vector4 vertigoShape,
                Vector2Int referenceResolution,
                bool cleanAntialiasing,
                SceneLightingPresentation lighting, Camera camera, Unity.Collections.NativeArray<VisibleLight> visibleLights,
                Vector2? peepholeLook)
            {
                material = composite;
                antialiasing = cleanAntialiasing && smaa.IsAvailable;
                SmaaApplied = false;
                currentAspect = aspectFraction;
                peephole = peepholeLook.HasValue;
                if (peepholeLook is Vector2 eye)
                {
                    float halfAngle = camera.fieldOfView * .5f * Mathf.Deg2Rad;
                    material.SetVector(PeepholeId, new Vector4(eye.x, eye.y, halfAngle, 1f / Mathf.Tan(halfAngle)));
                }
                arrivalDarkness = OpeningNightmareStage.ArrivalDarkness(camera);
                material.SetFloat(ArrivalDarknessId,arrivalDarkness);
                Vector4 hawthorn = HawthornHealingPulse.ForCamera(camera);
                eyeClosure = AlcoholBlackout.ClosureFor(camera);
                material.SetFloat(EyeClosureId, eyeClosure);
                watchGlare = lighting is CityLightingPresentation city && city.Root != null &&
                    city.Root.EastWatch != null ? city.Root.EastWatch.Glare : 0f;
                material.SetFloat(WatchGlareId, watchGlare);
                Vector4 blackout = AlcoholBlackout.Lens(camera);
                material.SetVector(BlackoutLensId, blackout);
                float focusLoss = AlcoholBlackout.FocusFor(camera, out Ray gaze);
                focusEye = new Vector4(gaze.origin.x, gaze.origin.y, gaze.origin.z, focusLoss);
                focusDirection = gaze.direction;
                focusDirection.w = AlcoholBlackout.HalfTurnFor(camera);
                hangover = IntoxicationRenderState.HangoverFor(camera);
                waveDirection = hangover.x > 0f ? IntoxicationRenderState.SurfaceWaveDirection : Vector4.zero;
                nativeEffectsNeeded = hangover.x > 0f || focusLoss > 0f || blackout.x > 0f || currentAspect < 1f ||
                    intoxication.VignetteStrength > 0f || intoxication.GhostPixels > 0f ||
                    intoxication.WarpStrength > 0f || intoxication.Warmth > 0f ||
                    intoxication.ExposurePulse > 0f || vertigo.w != 0f ||
                    vertigoShape.z != 0f || vertigoShape.w != 0f || hawthorn.x > 0f;
                material.SetVector(HawthornPulseId, hawthorn);
                Vector4 referenceTexelSize = new Vector4(
                    1f / Mathf.Max(1, referenceResolution.x), 1f / Mathf.Max(1, referenceResolution.y),
                    referenceResolution.x, referenceResolution.y);
                material.SetVector(IntoxicationPixelSizeId, referenceTexelSize);
                material.SetFloat(AspectFractionId, currentAspect);
                material.SetFloat(
                    IntoxicationVignetteId,
                    Mathf.Clamp01(
                        intoxication.VignetteStrength));
                material.SetFloat(
                    IntoxicationGhostPixelsId,
                    Mathf.Max(0f, intoxication.GhostPixels));
                material.SetFloat(
                    IntoxicationWarpId,
                    Mathf.Max(0f, intoxication.WarpStrength));
                material.SetFloat(
                    IntoxicationWarmthId,
                    Mathf.Clamp01(intoxication.Warmth));
                material.SetFloat(
                    IntoxicationExposurePulseId,
                    Mathf.Max(0f, intoxication.ExposurePulse));
                material.SetFloat(
                    IntoxicationTimeId,
                    Mathf.Max(0f, intoxication.AnimationTime));
                // Pushed every frame even when still: the material is shared,
                // and a stale eye would leak between cameras and scenes.
                material.SetVector(IntoxicationVertigoId, vertigo);
                material.SetVector(
                    IntoxicationVertigoShapeId,
                    vertigoShape);
                hasFixtureMask = (hangover.x > 0f || lighting != null && GraphicsEffectsSettings.CleanHalationEnabled)
                    && halation.Setup(camera, lighting, visibleLights, hangover.x > 0f);
                halationEnabled = hasFixtureMask && GraphicsEffectsSettings.CleanHalationEnabled;
                var inputs = focusLoss > 0f || hasFixtureMask || hangover.x > 0f
                    ? ScriptableRenderPassInput.Depth : ScriptableRenderPassInput.None;
                ConfigureInput(inputs);
                if (hangover.x <= 0f) lightHistory.ResetFor(camera);
                HalationApplied = false;
                requiresIntermediateTexture = true;
            }

            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frameData)
            {
                UniversalResourceData resources = frameData.Get<UniversalResourceData>();
                if (resources.isActiveTargetBackBuffer || !resources.activeColorTexture.IsValid()) return;
                TextureHandle source = resources.activeColorTexture;
                TextureHandle fixtures = hasFixtureMask
                    ? halation.BuildMask(graph, source, resources.cameraDepthTexture, frameData.Get<UniversalCameraData>(), hangover.x > 0f) : default;
                TextureHandle glow = halationEnabled ? fixtures : default;
                TextureHandle live = source;
                if (nativeEffectsNeeded)
                {
                    Camera camera = frameData.Get<UniversalCameraData>().camera;
                    Vector4 pulse = HawthornHealingPulse.ForCamera(camera);
                    TextureHandle snapshot = HawthornHistory.Prepare(graph, source, camera, pulse, out Vector4 afterimage);
                    live = CreateTexture(graph, source, "Clean Shared Effects");
                    TextureHandle trail = default;
                    TextureHandle optics = hangover.x > 0f
                        ? lightHistory.Record(graph, source, fixtures, camera, material, currentAspect,
                            resources.cameraDepthTexture, frameData.Get<UniversalRenderingData>().cullResults, waveDirection.z > 0f, out trail) : default;
                    RecordComposite(graph, source, live, snapshot, pulse, afterimage, resources.cameraDepthTexture, optics, trail);
                    HawthornHistory.RecordCapture(graph, source, HawthornHistory.CueTime);
                    if (glow.IsValid())
                    {
                        TextureHandle warpedGlow = CreateTexture(graph, glow, "Clean Warped Light Sources");
                        RecordComposite(graph, glow, warpedGlow, default, pulse, default, default, lightMask: true);
                        glow = warpedGlow;
                    }
                }
                TextureHandle optical = default;
                if (glow.IsValid())
                {
                    TextureHandle blurred = halation.Diffuse(graph, glow);
                    if (antialiasing && CityRenderBudget.TryGetActive(
                            frameData.Get<UniversalCameraData>().camera, out _) && smaa.CanCombineHalation)
                        optical = blurred;
                    else
                        live = halation.Composite(graph, live, blurred);
                    HalationApplied = true;
                }
                if (antialiasing)
                {
                    live = smaa.Record(graph, live, optical);
                    SmaaApplied = true;
                }
                var inspection = InspectionOptics.For(frameData.Get<UniversalCameraData>().camera);
                if (inspection != null) live = inspection.Record(graph, live, material);
                if (peephole)
                {
                    TextureHandle glass = CreateTexture(graph, source, "Door Peephole");
                    graph.AddBlitPass(new RenderGraphUtils.BlitMaterialParameters(
                        live, glass, material, 7), "Door Peephole");
                    live = glass;
                }
                if (currentAspect < 1f || arrivalDarkness > 0f || eyeClosure > 0f || watchGlare > 0f)
                {
                    TextureHandle framed = CreateTexture(graph, source, "Clean Frame Mask");
                    graph.AddBlitPass(new RenderGraphUtils.BlitMaterialParameters(
                        live, framed, material, 1), "Clean Frame Mask");
                    live = framed;
                }
                resources.cameraColor = live;
            }

            // Three small, frame-local colour levels. Each reduction integrates the
            // source footprint before the next; a bright moving edge cannot leave a trail.
            private TextureHandle ReduceScene(RenderGraph graph, TextureHandle source, int maxHeight, string name)
            {
                TextureDesc desc = graph.GetTextureDesc(source);
                Vector2Int size = desc.CalculateFinalDimensions();
                float scale = Mathf.Min(.5f, Mathf.Min((2f * maxHeight) / size.x, (float)maxHeight / size.y));
                desc.sizeMode = TextureSizeMode.Explicit;
                desc.width = Mathf.Max(1, Mathf.CeilToInt(size.x * scale));
                desc.height = Mathf.Max(1, Mathf.CeilToInt(size.y * scale));
                desc.filterMode = FilterMode.Bilinear;
                desc.wrapMode = TextureWrapMode.Clamp;
                desc.depthBufferBits = DepthBits.None;
                desc.msaaSamples = MSAASamples.None;
                desc.bindTextureMS = desc.useMipMap = desc.autoGenerateMips = desc.clearBuffer = false;
                desc.name = name;
                TextureHandle reduced = graph.CreateTexture(desc);
                graph.AddBlitPass(new RenderGraphUtils.BlitMaterialParameters(source, reduced, material, 3), name);
                return reduced;
            }

            private void RecordComposite(RenderGraph graph, TextureHandle source, TextureHandle destination,
                TextureHandle snapshot, Vector4 pulse, Vector4 afterimage, TextureHandle depth, TextureHandle optics = default, TextureHandle trail = default, bool lightMask = false)
            {
                TextureHandle soft = default, coarse = default;
                if (focusEye.w > 0f && depth.IsValid())
                {
                    var first = ReduceScene(graph, source, 384, "Blackout Colour Reduction");
                    soft = ReduceScene(graph, first, 96, "Blackout Soft Detail");
                    coarse = ReduceScene(graph, soft, 24, "Blackout Broad Shapes");
                }
                using IRasterRenderGraphBuilder builder = graph.AddRasterRenderPass(
                    lightMask ? "Clean Light Source Lens" : "Clean Shared Effects", out CompositeData data);
                data.Material = material;
                data.Source = source;
                data.Snapshot = snapshot;
                data.WaveDepth = default;
                data.WaveDirection = Vector4.zero;
                if (!lightMask && waveDirection.z > 0f && depth.IsValid())
                {
                    data.WaveOrigin = IntoxicationRenderState.SurfaceWaveOrigin;
                    data.WaveDirection = waveDirection;
                    data.WaveDepth = depth;
                    if (!soft.IsValid()) builder.UseTexture(depth);
                }
                data.Optics = optics;
                data.Trail = trail;
                if (trail.IsValid()) builder.UseTexture(trail);
                data.LightSensitivity = IntoxicationRenderState.LightSensitivity;
                if (optics.IsValid()) builder.UseTexture(optics, AccessFlags.Read);
                data.MaterialPass = lightMask ? 2 : 0;
                data.Hangover = hangover;
                data.Night = IntoxicationRenderState.HangoverNight;
                data.FocusEye = soft.IsValid() ? focusEye : Vector4.zero;
                data.FocusDirection = focusDirection;
                if (soft.IsValid())
                {
                    data.FocusDepth = depth;
                    data.SoftScene = soft;
                    data.CoarseScene = coarse;
                    builder.UseTexture(depth, AccessFlags.Read);
                    builder.UseTexture(soft, AccessFlags.Read);
                    builder.UseTexture(coarse, AccessFlags.Read);
                }
                data.Pulse = pulse;
                data.Afterimage = afterimage;
                builder.UseTexture(source, AccessFlags.Read);
                if (snapshot.IsValid()) builder.UseTexture(snapshot, AccessFlags.Read);
                builder.SetRenderAttachment(destination, 0, AccessFlags.WriteAll);
                builder.SetRenderFunc(static (CompositeData pass, RasterGraphContext context) =>
                {
                    // Bind the held frame at execution, with its RenderGraph read
                    // dependency declared above; another camera cannot replace it.
                    pass.Material.SetFloat(HangoverUvUpId,
                        context.GetTextureUVOrigin(pass.Source) == TextureUVOrigin.BottomLeft ? 1f : -1f);
                    pass.Material.SetVector(HangoverLensId, pass.Hangover);
                    pass.Material.SetFloat(HangoverNightId, pass.Night);
                    // The subsequent light-mask warp uses the same material but
                    // never samples optics. Keep its draw from unbinding the scene's maps.
                    if (pass.MaterialPass == 0)
                    {
                        pass.Material.SetVector(WaveDirectionId, pass.WaveDirection);
                        if (pass.WaveDepth.IsValid())
                        {
                            pass.Material.SetVector(WaveOriginId, pass.WaveOrigin);
                            pass.Material.SetTexture(WaveDepthId, pass.WaveDepth);
                        }
                        if (pass.Optics.IsValid()) pass.Material.SetTexture(HangoverLightHistory.OpticsId, pass.Optics);
                        else pass.Material.SetTexture(HangoverLightHistory.OpticsId, Texture2D.blackTexture);
                        if (pass.Trail.IsValid()) pass.Material.SetTexture(HangoverLightHistory.TrailId, pass.Trail);
                        else pass.Material.SetTexture(HangoverLightHistory.TrailId, Texture2D.blackTexture);
                    }
                    pass.Material.SetFloat(HangoverSensitivityId, pass.LightSensitivity);
                    pass.Material.SetVector(FocusEyeId, pass.FocusEye);
                    pass.Material.SetVector(FocusDirectionId, pass.FocusDirection);
                    if (pass.SoftScene.IsValid())
                    {
                        pass.Material.SetTexture(FocusDepthId, pass.FocusDepth);
                        pass.Material.SetTexture(SoftSceneId, pass.SoftScene);
                        pass.Material.SetTexture(CoarseSceneId, pass.CoarseScene);
                    }
                    pass.Material.SetVector(HawthornPulseId, pass.Pulse);
                    pass.Material.SetVector(HawthornAfterimageId, pass.Afterimage);
                    if (pass.Snapshot.IsValid()) pass.Material.SetTexture(HawthornSnapshotId, pass.Snapshot);
                    else pass.Material.SetTexture(HawthornSnapshotId, Texture2D.blackTexture);
                    Blitter.BlitTexture(context.cmd, (RTHandle)pass.Source,
                        new Vector4(1f, 1f, 0f, 0f), pass.Material, pass.MaterialPass);
                });
            }

            private static TextureHandle CreateTexture(RenderGraph graph, TextureHandle source, string name)
            {
                TextureDesc descriptor = graph.GetTextureDesc(source);
                descriptor.depthBufferBits = DepthBits.None;
                descriptor.msaaSamples = MSAASamples.None;
                descriptor.clearBuffer = false;
                descriptor.name = name;
                return graph.CreateTexture(descriptor);
            }

            public void Dispose()
            {
                smaa.Dispose();
                halation.Dispose();
                lightHistory.Dispose();
                HawthornHistory.Dispose();
                material = null;
            }
        }
    }
}
