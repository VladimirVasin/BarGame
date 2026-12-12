using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace BarPromenade.Tests.EditMode
{
    public sealed class CityFountainWaterTests
    {
        private static CityLayout CreateDefaultLayout()
        {
            return CityLayoutGenerator.Generate(
                CityBlueprintCatalog.Default,
                CityGenerationSettings.Default,
                GameSessionState.DefaultCitySeed);
        }

        private static CityDecorationPlan CreatePlan(CityLayout layout)
        {
            return CityDecorationPlanner.CreatePlan(
                layout,
                RoadFencePlanner.CreatePlan(layout),
                CityNightFixturePlanner.CreatePlan(layout));
        }

        [Test]
        public void Build_StandsWaterInEveryFountain()
        {
            CityLayout layout = CreateDefaultLayout();
            CityDecorationPlan plan = CreatePlan(layout);

            var fountains = new List<CityDecorationDescriptor>();
            foreach (CityDecorationDescriptor descriptor
                     in plan.Descriptors)
            {
                if (descriptor.Kind ==
                    CityDecorationKind.ParkFountainAndStatue)
                {
                    fountains.Add(descriptor);
                }
            }

            Assert.That(
                fountains,
                Is.Not.Empty,
                "The default city lost its park fountain.");

            var parent = new GameObject("Fountain Water Test");
            try
            {
                GameObject root = CityFountainWaterBuilder.Build(
                    parent.transform,
                    layout,
                    plan);
                Assert.That(root, Is.Not.Null);

                // One imported assembly and one rain-receiving water sheet per site.
                Assert.That(root.transform.childCount, Is.EqualTo(fountains.Count * 2 + 1));

                // The Morrowind mirror: one controller, bound to the
                // shared basin material, camera prepared but never
                // enabled - Update re-renders it as the night turns.
                var mirror = root.GetComponentInChildren<
                    CityFountainReflectionController>();
                Assert.That(mirror, Is.Not.Null);
                var mirrorCamera =
                    mirror.GetComponentInChildren<Camera>();
                Assert.That(mirrorCamera, Is.Not.Null);
                Assert.That(mirrorCamera.enabled, Is.False);
                Assert.That(
                    CityFountainWaterResources.BasinMaterial
                        .GetTexture("_ReflectionCube"),
                    Is.Not.Null,
                    "The basin material lost its mirror cube.");

                Assert.That(mirrorCamera.cullingMask, Is.EqualTo(1 << CityFountainReflectionController.CastingLayer));
                Assert.That(mirrorCamera.farClipPlane, Is.LessThanOrEqualTo(6f));
                Assert.That(root.GetComponentsInChildren<Light>(true), Is.Empty);
                Assert.That(root.GetComponentsInChildren<Collider>(true), Is.Empty);
                foreach (var material in new[] { CityFountainWaterResources.MasonryMaterial,
                    CityFountainWaterResources.JetsMaterial, CityFountainWaterResources.BasinMaterial })
                {
                    var matches = System.Array.FindAll(root.GetComponentsInChildren<MeshRenderer>(true),
                        r => r.sharedMaterial == material);
                    Assert.That(matches.Length, Is.EqualTo(fountains.Count), material.name);
                    Assert.That(UnityEditor.ShaderUtil.ShaderHasError(material.shader), Is.False);
                }

                // The water stands in the imported fountain's own
                // frame: a round sheet at the basin's level inside the
                // rim, streams from the spout arms down past the
                // surface.
                CityDecorationWorldBuilder.GetDecorationFrame(
                    layout,
                    fountains[0],
                    out Vector3 origin,
                    out _,
                    out _);
                float top = origin.y +
                            CityFountainWaterBuilder.BasinWaterTopY;

                Assert.That(
                    CityFountainWaterBuilder.BasinWaterTopY,
                    Is.GreaterThan(
                        CityFountainWaterBuilder.BasinFloorTopY),
                    "The sheet must stand over the basin floor.");
                Assert.That(
                    CityFountainWaterBuilder.BasinWaterTopY,
                    Is.LessThan(
                        CityFountainWaterBuilder.BasinRimTopY - 0.10f),
                    "The rim must still stand out of the water.");

                Transform basin = root.transform.Find(
                    "Fountain Basin Water 0");
                Assert.That(basin, Is.Not.Null);
                Assert.That(
                    basin.position.y,
                    Is.EqualTo(top).Within(0.001f));

                // Every vertex inside the rim, and the sheet reaching
                // it. A square sheet in this round bowl hung its four
                // corners over the grass; a radius check on the mesh
                // itself is what catches that, not one on the bounds.
                Vector3[] basinVertices =
                    basin.GetComponent<MeshFilter>().sharedMesh.vertices;
                Assert.That(basinVertices.Length, Is.GreaterThan(3));
                float widest = 0f;
                for (int vertex = 0;
                     vertex < basinVertices.Length;
                     vertex++)
                {
                    Vector3 local = basinVertices[vertex];
                    Assert.That(
                        local.y,
                        Is.EqualTo(0f).Within(0.001f),
                        "The basin sheet is flat.");
                    float radius = new Vector2(local.x, local.z)
                        .magnitude;
                    Assert.That(
                        radius,
                        Is.LessThanOrEqualTo(
                            CityFountainWaterBuilder
                                .BasinInnerRadius + 0.001f),
                        "The sheet must stay inside the basin rim.");
                    widest = Mathf.Max(widest, radius);
                }

                Assert.That(
                    widest,
                    Is.EqualTo(
                        CityFountainWaterBuilder.BasinInnerRadius)
                        .Within(0.01f),
                    "The sheet must reach the rim, not puddle short.");

                Transform casting = root.transform.Find("Park Fountain 0");
                Assert.That(casting.position, Is.EqualTo(origin));
                Assert.That(casting.rotation, Is.EqualTo(basin.rotation));
                foreach (var part in casting.GetComponentsInChildren<MeshFilter>())
                {
                    Assert.That(part.sharedMesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.TexCoord1), Is.True);
                    Assert.That(part.sharedMesh.subMeshCount, Is.EqualTo(1));
                }
                Assert.That(CityFountainWaterResources.BasinMaterial.GetFloat("_ParkBasin"), Is.EqualTo(1f));
            }
            finally
            {
                Object.DestroyImmediate(parent);
            }
        }

        [Test]
        public void BasinMaterial_KeepsPondCalmContracts()
        {
            Material basin = CityFountainWaterResources.BasinMaterial;

            // Standing water: no current, and the summed crest stays
            // inside the surface factory's culling headroom - the
            // sea test's contract, restated for the bowl.
            Vector4 flow = basin.GetVector("_FlowDirection");
            Assert.That(flow.x, Is.Zero);
            Assert.That(flow.y, Is.Zero);
            Assert.That(
                basin.GetFloat("_WaveHeight") * 1.73f,
                Is.LessThan(CityWaterSurfaceFactory.CrestAllowance));

            // The lamps must be able to glint on it - that is what a
            // still pool in a lit park is for.
            Assert.That(
                basin.GetFloat("_AdditionalSpecular"),
                Is.GreaterThan(0f));

            // Shallower than the bowl is deep, so the whole basin
            // reads as water over stone rather than an abyss.
            Assert.That(
                basin.GetFloat("_FoamDistance"),
                Is.LessThan(basin.GetFloat("_DepthFadeDistance")));

            // The Morrowind mirror is the fountain's alone: the
            // basin turns it on, the river and the sea keep the
            // shader's zero and render exactly as they always did.
            Assert.That(
                basin.GetFloat("_ReflectionStrength"),
                Is.GreaterThan(0f));
            Assert.That(
                CityRiverResources.WaterMaterial
                    .GetFloat("_ReflectionStrength"),
                Is.Zero);
            Assert.That(
                CitySeaResources.WaterMaterial
                    .GetFloat("_ReflectionStrength"),
                Is.Zero);
        }

        [Test]
        public void StreamShader_CompilesAndScrollsApart()
        {
            Material stream = CityFountainWaterResources.StreamMaterial;
            Material splash = CityFountainWaterResources.SplashMaterial;

            Shader shader = stream.shader;
            Assert.That(shader, Is.EqualTo(splash.shader));
            Assert.That(
                UnityEditor.ShaderUtil.ShaderHasError(shader),
                Is.False,
                "The fountain stream shader fails to compile.");

            // The column falls along world Y; the ring creeps along
            // the plane, slower - one shader, two motions.
            Assert.That(
                stream.GetFloat("_PlanarScroll"),
                Is.EqualTo(0f).Within(0.001f));
            Assert.That(
                splash.GetFloat("_PlanarScroll"),
                Is.EqualTo(1f).Within(0.001f));
            Assert.That(
                splash.GetFloat("_ScrollSpeed"),
                Is.LessThan(stream.GetFloat("_ScrollSpeed")));
        }
    }
}
