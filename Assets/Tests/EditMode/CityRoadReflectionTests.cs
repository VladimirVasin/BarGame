using BarPromenade.Rendering;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace BarPromenade.Tests.EditMode
{
    public sealed class CityRoadReflectionTests
    {
        [Test]
        public void History_ProjectsTheSameWorldRayThroughBothTextureOrigins()
        {
            var pose = Matrix4x4.TRS(new Vector3(130, 10, -90), Quaternion.Euler(-11, 32, 7), Vector3.one);
            var projection = Matrix4x4.Perspective(90, 1.5f, .03f, 96f);
            Vector4 origin = pose * new Vector4(.75f, .25f, -2, 1);
            Vector4 ray = pose * new Vector4(.75f, .25f, -2, 0);
            foreach (bool top in new[] { false, true })
            {
                var uv = CityRoadReflectionPass.ProjectToHistory(pose.inverse, projection, top);
                Vector4 point = uv * origin + uv * ray;
                Assert.That(point.w, Is.EqualTo(4f).Within(.0001f), "Linear eye depth");
                Assert.That(point.x / point.w, Is.EqualTo(.625f).Within(.0001f));
                Assert.That(point.y / point.w, Is.EqualTo(top ? .4375f : .5625f).Within(.0001f));
            }
        }

        [Test]
        public void History_RequestsOnlyDepthAndFallsBackUntilAnOpaqueFrameExists()
        {
            Assert.That(CityRoadReflectionPass.HistorySize(1600, 900), Is.EqualTo(new Vector2Int(800, 450)));
            Assert.That(CityRoadReflectionPass.HistorySize(3840, 2160), Is.EqualTo(new Vector2Int(960, 540)));
            foreach (var path in new[] { "Shaders/CityRoadHistory", "Shaders/GroundSurfaceLit" })
            {
                var shader = Resources.Load<Shader>(path);
                Assert.That(shader, Is.Not.Null);
                Assert.That(UnityEditor.ShaderUtil.ShaderHasError(shader), Is.False, path);
            }
            using var pass = CityRoadReflectionPass.TryCreate();
            if (pass == null) return; // Hardware without HDR sampling uses the native path.
            Assert.That(pass.input, Is.EqualTo(ScriptableRenderPassInput.Depth));
            Assert.That(pass.renderPassEvent, Is.EqualTo(RenderPassEvent.BeforeRenderingTransparents));
            Assert.That(pass.Prepare(new RenderTextureDescriptor(128, 64), true), Is.False);
            Assert.That(pass.Previous.rt.width, Is.EqualTo(64));
            pass.ReleaseHistory();
            Assert.That(pass.Previous, Is.Null);
        }
    }
}
