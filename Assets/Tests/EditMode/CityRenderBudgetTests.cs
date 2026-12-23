using BarPromenade.Rendering;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace BarPromenade.Tests.EditMode
{
    public sealed class CityRenderBudgetTests
    {
        [Test]
        public void ChoiceCaptions_ReadBackBufferAndIntermediateDimensions()
        {
            var graph = new RenderGraph("City choice captions");
            try
            {
                const GraphicsFormat format = GraphicsFormat.R8G8B8A8_UNorm;
                var screen = graph.ImportBackbuffer(BuiltinRenderTextureType.CameraTarget, new RenderTargetInfo
                {
                    width = 2560, height = 1080, volumeDepth = 1, msaaSamples = 1, format = format
                });
                var scene = graph.CreateTexture(new TextureDesc(1600, 900) { colorFormat = format });
                Assert.That(PistolChoiceStage.CaptionAspect(graph, screen), Is.EqualTo(2560f / 1080f));
                Assert.That(PistolChoiceStage.CaptionAspect(graph, scene), Is.EqualTo(1600f / 900f));
            }
            finally { graph.Cleanup(); }
        }

        [Test]
        public void OpticalResolve_AppliesHeadroomBeforeNeighbourhoodFiltering()
        {
            var shader = Resources.Load<Shader>("Shaders/CityOpticalSmaa");
            Assert.That(shader, Is.Not.Null);
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            Assert.That(shader.isSupported, Is.True);
            Assert.That(UnityEditor.ShaderUtil.ShaderHasError(shader), Is.False);
            var material = new Material(shader);
            var source = new Texture2D(8, 8, TextureFormat.RGBA32, false, true);
            var weights = new Texture2D(8, 8, TextureFormat.RGBA32, false, true);
            var previous = RenderTexture.active;
            var target = RenderTexture.GetTemporary(8, 8, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            try
            {
                Assert.That(material.FindPass("OpticalEdges"), Is.Zero);
                Assert.That(material.FindPass("OpticalResolve"), Is.EqualTo(1));
                for (int y = 0; y < 8; y++)
                for (int x = 0; x < 8; x++)
                {
                    source.SetPixel(x, y, x < 4 ? Color.black : Color.white);
                    weights.SetPixel(x, y, x == 4 ? new Color(0, 0, 0, .5f) : Color.clear);
                }
                source.Apply();
                weights.Apply();
                material.SetVector("_Metrics", new Vector4(.125f, .125f, 8, 8));
                material.SetVector("_BlitScaleBias", new Vector4(1, 1, 0, 0));
                material.SetTexture("_BlitTexture", source);
                material.SetTexture("_BlendTexture", weights);
                material.SetTexture("_CleanHalationTexture", Texture2D.whiteTexture);
                using var commands = new UnityEngine.Rendering.CommandBuffer();
                commands.SetRenderTarget(target);
                commands.DrawProcedural(Matrix4x4.identity, material, 1, MeshTopology.Triangles, 3);
                Graphics.ExecuteCommandBuffer(commands);
                RenderTexture.active = target;
                source.ReadPixels(new Rect(0, 0, 8, 8), 0, 0);
                Assert.That(source.GetPixel(1, 3).r, Is.EqualTo(.145f).Within(.008f));
                Assert.That(source.GetPixel(3, 3).r, Is.EqualTo(.5725f).Within(.008f));
                Assert.That(source.GetPixel(6, 3).r, Is.EqualTo(1f).Within(.008f));
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(target);
                Object.DestroyImmediate(material);
                Object.DestroyImmediate(source);
                Object.DestroyImmediate(weights);
            }
        }

        [TestCase(1280, 720, 1f, 1f)]
        [TestCase(1600, 900, 1f, 1f)]
        [TestCase(1920, 1080, 1f, 900f / 1080f)]
        [TestCase(2560, 1440, 1f, .625f)]
        [TestCase(2560, 1440, .5f, .5f)]
        [TestCase(3840, 2160, 1f, 900f / 2160f)]
        [TestCase(0, 0, 1f, 1f)]
        public void Scale_PreservesSmallWindowsAndLowerConfiguredScales(
            int width, int height, float configured, float expected)
        {
            Assert.That(CityRenderBudget.Scale(width, height, configured), Is.EqualTo(expected).Within(.0001f));
        }

        [TestCase(3024, 1964)]
        [TestCase(3440, 1440)]
        [TestCase(1440, 2560)]
        public void Scale_UsesTheSamePixelBudgetForEveryAspect(int width, int height)
        {
            float scale = CityRenderBudget.Scale(width, height, 1f);
            Assert.That(width * scale * height * scale, Is.EqualTo(1600f * 900f).Within(1f));
        }

        [TestCase(60f, 50f, 22f)]
        [TestCase(90f, 50f, 18f)]
        [TestCase(30f, 50f, 47.4f)]
        [TestCase(20f, 50f, 50f)]
        [TestCase(60f, 12f, 12f)]
        public void Shadows_FollowZoomWithinTheConfiguredDistance(float fov, float limit, float expected)
        {
            Assert.That(CityRenderBudget.ShadowDistance(fov, limit), Is.EqualTo(expected).Within(.05f));
        }

        [Test]
        public void CameraScope_RestoresPipelineAndGtaoWithoutChangingItsStrength()
        {
            var asset = ScriptableObject.CreateInstance<UniversalRenderPipelineAsset>();
            var ao = ScriptableObject.CreateInstance<ScreenSpaceAmbientOcclusionVolumeOverride>();
            var owner = new GameObject("City scope", typeof(Camera));
            var camera = owner.GetComponent<Camera>();
            try
            {
                asset.renderScale = .85f;
                asset.shadowDistance = 40f;
                ao.mode = ScreenSpaceAmbientOcclusionMode.GTAO;
                ao.quality = ScreenSpaceAmbientOcclusionQuality.Custom;
                ao.downsample = false;
                ao.intensity = .46f;
                ao.radius = .26f;
                ao.falloffDistance = 100f;
                CityRenderBudget.Install(camera);
                CityRenderBudget.Install(camera);
                var budget = owner.GetComponent<CityRenderBudget>();
                Assert.That(owner.GetComponents<CityRenderBudget>().Length, Is.EqualTo(1));
                budget.Apply(asset, null, 2560, 1440, 60f, true);
                budget.PrepareOcclusion(ao);
                Assert.That(CityRenderBudget.TryGetActive(camera, out _), Is.True);
                Assert.That(asset.renderScale, Is.EqualTo(.625f));
                Assert.That(asset.shadowDistance, Is.EqualTo(22f).Within(.01f));
                Assert.That(ao.downsample, Is.True);
                Assert.That(ao.intensity, Is.EqualTo(.46f));
                Assert.That(ao.radius, Is.EqualTo(.26f));
                Assert.That(ao.mode, Is.EqualTo(ScreenSpaceAmbientOcclusionMode.GTAO));
                budget.Restore();
                budget.Restore();
                Assert.That(CityRenderBudget.TryGetActive(camera, out _), Is.False);
                Assert.That(asset.renderScale, Is.EqualTo(.85f));
                Assert.That(asset.shadowDistance, Is.EqualTo(40f));
                Assert.That(ao.downsample, Is.False);
                budget.Apply(asset, null, 2560, 1440, 60f, false);
                Assert.That(asset.renderScale, Is.EqualTo(.85f));
                Assert.That(asset.shadowDistance, Is.EqualTo(22f).Within(.01f));
                budget.Restore();
            }
            finally
            {
                Object.DestroyImmediate(owner);
                Object.DestroyImmediate(ao);
                Object.DestroyImmediate(asset);
            }
        }

        [Test]
        public void AdditionalShadows_ReserveAllPointFacesAndRestoreAuthoredModes()
        {
            var host = new GameObject("City shadows", typeof(Camera));
            try
            {
                var camera = host.GetComponent<Camera>();
                CityRenderBudget.Install(camera);
                var budget = host.GetComponent<CityShadowBudget>();
                Light[] lamps = ShadowLights(host.transform, 12);
                lamps[0].type = lamps[1].type = LightType.Point;
                lamps[11].type = LightType.Directional;
                lamps[10].enabled = false;
                lamps[9].shadows = LightShadows.None;
                budget.Cache(lamps, host.scene, default);
                budget.Select(camera, 22f, 1, .02f);
                Assert.That(budget.CandidateCount, Is.EqualTo(9));
                Assert.That(budget.SelectedCount, Is.EqualTo(2));
                Assert.That(budget.FaceCount, Is.EqualTo(12));
                Assert.That(lamps[0].shadows, Is.EqualTo(LightShadows.Soft));
                Assert.That(lamps[1].shadows, Is.EqualTo(LightShadows.Hard));
                Assert.That(lamps[2].shadows, Is.EqualTo(LightShadows.None));
                Assert.That(lamps[11].shadows, Is.EqualTo(LightShadows.Hard));
                budget.Restore();
                Assert.That(lamps[2].shadows, Is.EqualTo(LightShadows.Soft));
                Assert.That(lamps[9].shadows, Is.EqualTo(LightShadows.None));
                Assert.That(lamps[10].enabled, Is.False);
                lamps[1].type = LightType.Spot;
                budget.Select(camera, 22f, 2, .2f);
                Assert.That(budget.SelectedCount, Is.EqualTo(7));
                Assert.That(budget.FaceCount, Is.EqualTo(12));
                budget.Restore();
            }
            finally { Object.DestroyImmediate(host); }
        }

        [Test]
        public void HeadlightEnteringTheView_WaitsForAReleasedSlotAndFadesWithoutChangingTheSource()
        {
            var host = new GameObject("City traffic shadows", typeof(Camera));
            try
            {
                var camera = host.GetComponent<Camera>();
                CityRenderBudget.Install(camera);
                var budget = host.GetComponent<CityShadowBudget>();
                Light[] lamps = ShadowLights(host.transform, 9);
                var beam = lamps[8];
                NpcGlareSource.Bind(beam, host.transform);
                beam.transform.position = new Vector3(100f, 0f, 10f);
                budget.Cache(lamps, host.scene, default);
                budget.Select(camera, 22f, 1, .06f);
                Assert.That(budget.SelectedCount, Is.EqualTo(8));
                budget.Restore();
                beam.transform.position = Vector3.forward * 8.9f;
                budget.Select(camera, 22f, 2, .06f);
                Assert.That(budget.CandidateCount, Is.EqualTo(9));
                Assert.That(beam.shadows, Is.EqualTo(LightShadows.None), "Keep the incumbent near a tie.");
                budget.Restore();
                beam.transform.position = Vector3.forward;
                budget.Select(camera, 22f, 3, .06f);
                Assert.That(budget.SelectedCount, Is.EqualTo(8));
                Assert.That(lamps[7].shadowStrength, Is.EqualTo(.4f).Within(.001f));
                Assert.That(beam.shadows, Is.EqualTo(LightShadows.None));
                budget.Restore();
                Assert.That(lamps[7].shadowStrength, Is.EqualTo(.8f).Within(.001f));
                budget.Select(camera, 22f, 4, .06f);
                Assert.That(budget.SelectedCount, Is.EqualTo(8));
                Assert.That(beam.shadowStrength, Is.EqualTo(.4f).Within(.001f));
                Assert.That(lamps[7].shadows, Is.EqualTo(LightShadows.None));
                budget.Restore();
                Assert.That(beam.shadowStrength, Is.EqualTo(.8f).Within(.001f));
                Assert.That(lamps[7].shadows, Is.EqualTo(LightShadows.Hard));
            }
            finally { Object.DestroyImmediate(host); }
        }

        private static Light[] ShadowLights(Transform parent, int count)
        {
            var lamps = new Light[count];
            for (int i = 0; i < count; i++)
            {
                var lamp = lamps[i] = new GameObject("Shadow fixture").AddComponent<Light>();
                lamp.transform.SetParent(parent, false);
                lamp.transform.localPosition = Vector3.forward * (2f + i);
                lamp.type = LightType.Spot;
                lamp.range = 3f;
                lamp.shadows = i % 2 == 0 ? LightShadows.Soft : LightShadows.Hard;
                lamp.shadowStrength = .8f;
            }
            return lamps;
        }

        [Test]
        public void Capture_ComparesTheSceneTargetSeparatelyFromTheRestoredPipeline()
        {
            var report = new PerformanceCaptureReport
            {
                renderWidth = 2560, renderHeight = 1440, renderScale = 1f, configuredRenderScale = 1f
            };
            Assert.That(report.RecordInternalResolution(.625f, 1600, 900), Is.True);
            Assert.That(report.RecordInternalResolution(.625f, 1600, 900), Is.True);
            Assert.That(report.RecordInternalResolution(.5f, 1280, 720), Is.False);
            Assert.That(report.configuredRenderScale, Is.EqualTo(1f));
            Assert.That(report.renderScale, Is.EqualTo(.625f));
            Assert.That(report.renderWidth, Is.EqualTo(2560));
            Assert.That(report.internalRenderWidth, Is.EqualTo(1600));
        }

        [Test]
        public void ReflectionBudget_PreservesMetalFallbackAndWarehouseQuality()
        {
            var settings = ScriptableObject.CreateInstance<ScreenSpaceReflectionVolumeSettings>();
            try
            {
                SceneScreenSpaceReflectionFeature.Configure(settings, .35f, false, true);
                Assert.That(settings.maxRaySteps.value, Is.EqualTo(24));
                Assert.That(settings.hitRefinementSteps.value, Is.EqualTo(4));
                Assert.That(settings.reflectionStrength.value, Is.EqualTo(.35f));
                Assert.That(settings.resolution.value, Is.EqualTo(ScreenSpaceReflectionVolumeSettings.Resolution.Half));
                Assert.That(settings.upscalingMethod.value,
                    Is.EqualTo(ScreenSpaceReflectionVolumeSettings.UpscalingMethod.Bilateral));
                Assert.That(settings.roughnessFilter.value,
                    Is.EqualTo(ScreenSpaceReflectionVolumeSettings.RoughReflectionsQuality.Disabled));
                SceneScreenSpaceReflectionFeature.Configure(settings, .35f, true, false);
                Assert.That(settings.maxRaySteps.value, Is.EqualTo(32));
                Assert.That(settings.hitRefinementSteps.value, Is.EqualTo(5));
                Assert.That(settings.roughnessFilter.value,
                    Is.EqualTo(ScreenSpaceReflectionVolumeSettings.RoughReflectionsQuality.GaussianBlur));
            }
            finally { Object.DestroyImmediate(settings); }
        }
    }
}
