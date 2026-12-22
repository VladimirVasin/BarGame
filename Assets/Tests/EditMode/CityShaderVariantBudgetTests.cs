using System;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Rendering;
using UnityEngine;
using UnityEngine.Rendering;

namespace BarPromenade.Tests.EditMode
{
    [Category("CityShaderStates")]
    public sealed class CityShaderVariantBudgetTests
    {
        private static readonly MethodInfo Policy = Type.GetType(
                "BarPromenade.Editor.CityShaderVariantBudget, BarPromenade.Editor", true)
            .GetMethod("CanStripLinear", BindingFlags.Static | BindingFlags.NonPublic);

        private static bool Allows(string shader, string pass = "ForwardLit",
            BuildTarget target = BuildTarget.StandaloneOSX,
            ShaderCompilerPlatform compiler = ShaderCompilerPlatform.Metal) =>
            (bool)Policy.Invoke(null, new object[] { shader, pass, target, compiler });

        [TestCase("Bar Promenade/City Surface")]
        [TestCase("Bar Promenade/City Surface Foliage")]
        [TestCase("Bar Promenade/City Facade Array")]
        [TestCase("Bar Promenade/City NPC Crowd")]
        [TestCase("Bar Promenade/Layered Ground")]
        public void DedicatedForwardShaders_KeepCityFogAndCookies(string name)
        {
            Shader shader = Shader.Find(name);
            Assert.That(shader, Is.Not.Null);
            Assert.That(ShaderUtil.ShaderHasError(shader), Is.False, name);
            Assert.That(shader.keywordSpace.FindKeyword("FOG_EXP2").isValid, Is.True);
            Assert.That(shader.keywordSpace.FindKeyword("_LIGHT_COOKIES").isValid, Is.True);
            Assert.That(Allows(name), Is.True);
            Assert.That(Allows(name, "ForwardLit", BuildTarget.StandaloneWindows64, ShaderCompilerPlatform.D3D12), Is.True);
            Assert.That(Allows(name, "ForwardLit", BuildTarget.iOS, ShaderCompilerPlatform.Metal), Is.False);
            Assert.That(Allows(name, "ForwardLit", BuildTarget.StandaloneWindows64, ShaderCompilerPlatform.Vulkan), Is.False);
            foreach (string pass in new[] { "ShadowCaster", "DepthOnly", "DepthNormals", "MotionVectors", "Meta" })
                Assert.That(Allows(name, pass), Is.False, pass);
        }

        [Test]
        public void StairwellAndUnknownMaterials_RetainLinearFog()
        {
            var stairwell = Resources.Load<Material>(RuntimePrimitiveFactory.DefaultMaterialResourcePath);
            Assert.That(stairwell, Is.Not.Null);
            Assert.That(stairwell.shader.keywordSpace.FindKeyword("FOG_LINEAR").isValid, Is.True);
            Assert.That(Allows(stairwell.shader.name), Is.False);
            Assert.That(Allows("Bar Promenade/City Surface Experimental"), Is.False);
        }

        [TestCase("Bar Promenade/City Surface")]
        [TestCase("Bar Promenade/City Surface Foliage")]
        [TestCase("Bar Promenade/Layered Ground")]
        public void OpaqueSurfaces_KeepDynamicLightingAndDepthWithoutBakedOrTransparentModes(string name)
        {
            var shader = Shader.Find(name);
            Assert.That(shader, Is.Not.Null);
            foreach (string keyword in new[] { "LIGHTMAP_ON", "DYNAMICLIGHTMAP_ON",
                         "_SURFACE_TYPE_TRANSPARENT", "_DBUFFER_MRT1", "LOD_FADE_CROSSFADE" })
                Assert.That(shader.keywordSpace.FindKeyword(keyword).isValid, Is.False, keyword);
            foreach (string keyword in new[] { "_MAIN_LIGHT_SHADOWS_CASCADE", "_ADDITIONAL_LIGHT_SHADOWS", "_ALPHATEST_ON" })
                Assert.That(shader.keywordSpace.FindKeyword(keyword).isValid, Is.True, keyword);
            var material = new Material(shader);
            try
            {
                foreach (string pass in new[] { "ForwardLit", "ShadowCaster", "DepthOnly", "DepthNormals", "MotionVectors" })
                    Assert.That(material.FindPass(pass), Is.GreaterThanOrEqualTo(0), pass);
            }
            finally { UnityEngine.Object.DestroyImmediate(material); }
        }

        [Test]
        public void Warmup_UsesBoundedProfilesForGameplayAndKeepsTransitionStatesShared()
        {
            int states = 0;
            var seen = new System.Collections.Generic.HashSet<string>();
            for (PlayerShaderWarmup.Group group = 0; group < PlayerShaderWarmup.Group.Count; group++)
            {
                string path = PlayerShaderWarmup.ResourcePath(RuntimePlatform.OSXPlayer, GraphicsDeviceType.Metal, "PC", group);
                Assert.That(seen.Add(path), Is.True, path);
                var profile = AssetDatabase.LoadAssetAtPath<GraphicsStateCollection>("Assets/Resources/" + path + ".graphicsstate");
                Assert.That(profile, Is.Not.Null, path);
                Assert.That(profile.totalGraphicsStateCount, Is.Positive, path);
                Assert.That(profile.runtimePlatform, Is.EqualTo(RuntimePlatform.OSXPlayer));
                Assert.That(profile.graphicsDeviceType, Is.EqualTo(GraphicsDeviceType.Metal));
                Assert.That(profile.qualityLevelName, Is.EqualTo("PC"));
                states += profile.totalGraphicsStateCount;
            }
            Assert.That(states, Is.LessThanOrEqualTo(PlayerShaderWarmup.MaximumStates));
            Assert.That(PlayerShaderWarmup.ForScene(SceneIds.DoorTransition, false), Is.EqualTo(PlayerShaderWarmup.Group.Common));
            Assert.That(PlayerShaderWarmup.ForScene(SceneIds.AreaLoading, false), Is.EqualTo(PlayerShaderWarmup.Group.Common));
            Assert.That(PlayerShaderWarmup.ForScene(SceneIds.CityRidge, false), Is.EqualTo(PlayerShaderWarmup.Group.City));
            Assert.That(PlayerShaderWarmup.ForScene(SceneIds.StairwellInterior, false), Is.EqualTo(PlayerShaderWarmup.Group.Interiors));
            Assert.That(PlayerShaderWarmup.ForScene(SceneIds.StairwellInterior, true), Is.EqualTo(PlayerShaderWarmup.Group.Combat));
            Assert.That(PlayerShaderWarmup.ForScene(SceneIds.HomeInterior, true), Is.EqualTo(PlayerShaderWarmup.Group.Dreams));
            Assert.That(PlayerShaderWarmup.ForScene(SceneIds.MothersHouseInterior, false), Is.EqualTo(PlayerShaderWarmup.Group.Alpine));
            Assert.That(Allows("Bar Promenade/Lit"), Is.False);
        }

        [Test]
        public void Warmup_NoBatchDuringOrdinaryGameplayOrAPan()
        {
            Assert.That(PlayerShaderWarmup.CanSchedule(false, false), Is.False);
            Assert.That(PlayerShaderWarmup.CanSchedule(false, true), Is.True);
            Assert.That(PlayerShaderWarmup.CanSchedule(true, false), Is.True);
            Assert.That(PlayerShaderWarmup.ForScene(SceneIds.City, true), Is.EqualTo(PlayerShaderWarmup.Group.Dreams));
        }

        [Test]
        public void Warmup_DoesNotCrossPlatformsApisOrQualityLevels()
        {
            string mac = PlayerShaderWarmup.ResourcePath(RuntimePlatform.OSXPlayer, GraphicsDeviceType.Metal, "PC");
            Assert.That(mac, Is.Not.EqualTo(PlayerShaderWarmup.ResourcePath(
                RuntimePlatform.WindowsPlayer, GraphicsDeviceType.Direct3D12, "PC")));
            Assert.That(mac, Is.Not.EqualTo(PlayerShaderWarmup.ResourcePath(
                RuntimePlatform.OSXPlayer, GraphicsDeviceType.Metal, "Low")));
            Assert.That(PlayerShaderWarmup.ResourcePath(RuntimePlatform.WindowsPlayer, GraphicsDeviceType.Direct3D11, "PC"),
                Is.Not.EqualTo(PlayerShaderWarmup.ResourcePath(RuntimePlatform.WindowsPlayer, GraphicsDeviceType.Direct3D12, "PC")));
        }
    }
}
