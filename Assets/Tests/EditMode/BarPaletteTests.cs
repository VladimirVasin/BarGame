using NUnit.Framework;
using UnityEngine;

namespace BarPromenade.Tests.EditMode
{
    public sealed class BarPaletteTests
    {
        private static readonly int BaseColorId =
            Shader.PropertyToID("_BaseColor");

        [Test]
        public void WorldBuilder_KeepsTheCityBarFinishesAndLamps()
        {
            var parent = new GameObject("Bar Palette Test");
            try
            {
                var plan = BarInteriorLayoutPlanner.Generate(
                    GameSessionState.DefaultCitySeed, CityBar.DefaultHomeBarId);
                Vector3 counterBefore = plan.CounterPosition;
                Vector3 stationBefore = plan.CounterStationPosition;
                Transform room = BarInteriorWorldBuilder.Build(
                    parent.transform,
                    plan);
                Assert.That(
                    plan.CounterPosition,
                    Is.EqualTo(counterBefore));
                Assert.That(
                    plan.CounterStationPosition,
                    Is.EqualTo(stationBefore));

                Assert.That(room.Find("Household Wall Field"), Is.Not.Null);
                Assert.That(room.Find("Household Wall Detail"), Is.Not.Null);
                Assert.That(BarPalette.PendantColor, Is.EqualTo(new Color(1f, .54f, .20f)));
                Assert.That(BarPalette.PendantIntensityScale, Is.EqualTo(.9f));
                AssertRendererColor(
                    FindDescendant(room, "Ceiling"),
                    BarSurfaceAppearance.CreateDisplayTint(BarPalette.CeilingTint, BarSurfaceKind.CeilingPlaster));
                AssertRendererColor(
                    room.Find("Backbar Amber Sign"),
                    BarPalette.SignGlowColor);
                AssertRendererColor(
                    room.Find("Practical Bulb 1"),
                    BarPalette.PendantColor * 2.2f);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(parent);
            }
        }

        private static Transform FindDescendant(Transform root, string name)
        {
            foreach (Transform candidate in
                     root.GetComponentsInChildren<Transform>(true))
            {
                if (candidate.name == name)
                {
                    return candidate;
                }
            }

            return null;
        }

        private static void AssertRendererColor(
            Transform part,
            Color expected)
        {
            Assert.That(part, Is.Not.Null);
            Renderer renderer = part.GetComponent<Renderer>();
            Assert.That(renderer, Is.Not.Null);
            var properties = new MaterialPropertyBlock();
            renderer.GetPropertyBlock(properties);
            Color actual = properties.GetColor(BaseColorId);
            Assert.That(actual.r, Is.EqualTo(expected.r).Within(0.0001f));
            Assert.That(actual.g, Is.EqualTo(expected.g).Within(0.0001f));
            Assert.That(actual.b, Is.EqualTo(expected.b).Within(0.0001f));
        }
    }
}
