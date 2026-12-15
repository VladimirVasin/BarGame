using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace BarPromenade.Tests.EditMode
{
    /// <summary>
    /// The river's sheets, checked along the chain that can actually
    /// drift: the PNG on disk is pinned to
    /// `ArtSource/City/river-textures.json` by hash, the manifest's
    /// measured numbers are pinned to `CityRiverSurfaceAppearance`'s
    /// recipes, and the compensation rule is evaluated against the tints
    /// the built embankment really passes. Regenerating the sheets
    /// without updating the recipes, or editing the river palette without
    /// regenerating, fails here rather than in a screenshot.
    ///
    /// The four albedos and the two water sheets are checked separately
    /// because they are different contracts. An albedo is a tinted
    /// diffuse colour and answers to the linear compensation rule; the
    /// water sheets are a derivative map and a mask, which answer only
    /// for their hash and their import.
    /// </summary>
    public sealed class CityRiverSurfaceAppearanceTests
    {
        private const int Seed = GameSessionState.DefaultCitySeed;

        // The compensation contract is the linear rule from
        // tools/build-city-river-textures.py: below this channel value the
        // sRGB toe makes relative error meaningless, so only the clamp
        // check applies there.
        private const float TintChannelFloor = 0.09f;
        private const double BrightnessErrorLimit = 0.085;
        private const float MinimumUvScale = 0.35f;

        private static readonly int BaseMapId =
            Shader.PropertyToID("_BaseMap");
        private static readonly int BaseMapTransformId =
            Shader.PropertyToID("_BaseMap_ST");
        private static readonly int BaseColorId =
            Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId =
            Shader.PropertyToID("_Color");
        private static readonly int SmoothnessId =
            Shader.PropertyToID("_Smoothness");
        private static readonly int MetallicId =
            Shader.PropertyToID("_Metallic");

        // CityRiverWorldBuilder's embankment palette. Asserted against
        // the manifest the generator solved its compensation from, and
        // against the tints the built river actually applies, so the
        // three cannot drift apart.
        private static readonly
            Dictionary<CityRiverSurfaceKind, Color> BuilderTints =
                new Dictionary<CityRiverSurfaceKind, Color>
                {
                    [CityRiverSurfaceKind.Paving] =
                        new Color(0.340f, 0.360f, 0.340f),
                    [CityRiverSurfaceKind.Quay] =
                        new Color(0.250f, 0.280f, 0.270f),
                    [CityRiverSurfaceKind.Iron] =
                        new Color(0.075f, 0.100f, 0.105f),
                    [CityRiverSurfaceKind.Bed] =
                        new Color(0.185f, 0.190f, 0.155f),
                };

        private static SheetManifest manifest;

        [OneTimeSetUp]
        public void LoadManifest()
        {
            string path = Path.GetFullPath(Path.Combine(
                Application.dataPath,
                "..",
                "ArtSource",
                "City",
                "river-textures.json"));
            Assert.That(
                File.Exists(path),
                Is.True,
                $"Missing the measured river contract at {path}.");
            manifest = JsonUtility.FromJson<SheetManifest>(
                File.ReadAllText(path));
            Assert.That(manifest, Is.Not.Null);
            Assert.That(manifest.sheets, Has.Length.EqualTo(4));
            Assert.That(manifest.waterSheets, Has.Length.EqualTo(2));
        }

        [TestCase(
            (int)CityRiverSurfaceKind.Paving,
            "CityRiverPavingAlbedo")]
        [TestCase(
            (int)CityRiverSurfaceKind.Quay,
            "CityRiverQuayAlbedo")]
        [TestCase(
            (int)CityRiverSurfaceKind.Iron,
            "CityRiverIronAlbedo")]
        [TestCase(
            (int)CityRiverSurfaceKind.Bed,
            "CityRiverBedAlbedo")]
        public void Recipe_MatchesTheMeasuredContractAndItsImport(
            int kindValue,
            string expectedKey)
        {
            var kind = (CityRiverSurfaceKind)kindValue;
            SheetRecord record = FindRecord(expectedKey);
            HomeSurfaceRecipe recipe =
                CityRiverSurfaceAppearance.GetRecipe(kind);

            Assert.That(
                recipe.ResourcePath,
                Is.EqualTo(record.resourcePath));
            Assert.That(
                recipe.MetersPerTile,
                Is.EqualTo(record.metersPerTile).Within(0.0001f));
            Assert.That(
                recipe.Smoothness,
                Is.EqualTo(record.smoothness).Within(0.0001f));
            Assert.That(
                recipe.Metallic,
                Is.EqualTo(record.metallic).Within(0.0001f));
            Assert.That(
                recipe.AlbedoCompensation,
                Is.EqualTo(record.albedoCompensation).Within(0.0001f),
                $"{expectedKey} was regenerated without updating its " +
                "recipe.");

            Texture2D resource = Resources.Load<Texture2D>(
                recipe.ResourcePath);
            Assert.That(resource, Is.Not.Null);
            Assert.That(
                CityRiverSurfaceAppearance.GetTexture(kind),
                Is.SameAs(resource));
            Assert.That(resource.width, Is.EqualTo(512));
            Assert.That(resource.height, Is.EqualTo(512));

            string assetPath = AssetDatabase.GetAssetPath(resource);
            var importer =
                AssetImporter.GetAtPath(assetPath) as TextureImporter;
            Assert.That(importer, Is.Not.Null);
            Assert.That(
                importer.wrapMode,
                Is.EqualTo(TextureWrapMode.Repeat),
                "Metre-scale embankment UVs run far past 0..1.");
            Assert.That(importer.sRGBTexture, Is.True);
            Assert.That(importer.mipmapEnabled, Is.True);
            Assert.That(importer.maxTextureSize, Is.EqualTo(512));
            Assert.That(
                importer.textureCompression,
                Is.EqualTo(TextureImporterCompression.Uncompressed));

            byte[] pngBytes = File.ReadAllBytes(
                Path.GetFullPath(assetPath));
            Assert.That(pngBytes, Has.Length.GreaterThan(25));
            Assert.That(
                pngBytes[25],
                Is.EqualTo(2),
                $"{expectedKey} must use opaque RGB PNG storage.");
            Assert.That(
                Sha256(pngBytes),
                Is.EqualTo(record.sha256),
                $"{expectedKey} on disk is not the sheet the contract " +
                "was measured from.");

            AssertCompensationPreservesTheBuilderTint(kind, record);
        }

        /// <summary>
        /// The linear rule shared with the generator: the builder tint
        /// multiplied by the compensated sheet must keep the brightness
        /// the flat colour had. Channels in the sRGB toe are held to the
        /// clamp check only.
        /// </summary>
        private static void AssertCompensationPreservesTheBuilderTint(
            CityRiverSurfaceKind kind,
            SheetRecord record)
        {
            Color tint = BuilderTints[kind];
            bool sawEligibleChannel = false;
            foreach (float channel in new[] { tint.r, tint.g, tint.b })
            {
                Assert.That(
                    channel * record.albedoCompensation,
                    Is.LessThanOrEqualTo(1.0001f),
                    $"{kind} compensation clamps a builder tint channel " +
                    "and would crush its hue.");
                if (channel < TintChannelFloor)
                {
                    continue;
                }

                sawEligibleChannel = true;
                double compensated = SrgbToLinear(Math.Min(
                    1.0,
                    channel * (double)record.albedoCompensation));
                double error = Math.Abs(
                    compensated *
                    record.meanLinearLuminance /
                    SrgbToLinear(channel) -
                    1.0);
                Assert.That(
                    error,
                    Is.LessThanOrEqualTo(BrightnessErrorLimit),
                    $"{kind} compensation shifts the builder tint's " +
                    $"brightness by {error * 100.0:F1}%.");
            }

            Assert.That(sawEligibleChannel, Is.True);
        }

        /// <summary>
        /// A primitive takes the plane its own proportions choose, tiled
        /// at true metre scale. Getting this wrong is what smears one
        /// stretched patch of the sheet along a five-metre rail.
        /// </summary>
        [TestCase(4f, 0.18f, 12f, (int)CityRiverSurfaceKind.Paving)]
        [TestCase(0.44f, 2.2f, 26f, (int)CityRiverSurfaceKind.Quay)]
        [TestCase(0.14f, 0.14f, 5f, (int)CityRiverSurfaceKind.Iron)]
        public void Apply_TilesEachShapeOnItsOwnVisiblePlane(
            float sizeX,
            float sizeY,
            float sizeZ,
            int kindValue)
        {
            var kind = (CityRiverSurfaceKind)kindValue;
            Color tint = BuilderTints[kind];
            GameObject surface = RuntimePrimitiveFactory.CreateBox(
                "River Surface Test Box",
                null,
                Vector3.zero,
                new Vector3(sizeX, sizeY, sizeZ),
                tint,
                false);
            try
            {
                Renderer renderer = surface.GetComponent<Renderer>();
                CityRiverSurfaceAppearance.Apply(renderer, kind, tint);

                HomeSurfaceRecipe recipe =
                    CityRiverSurfaceAppearance.GetRecipe(kind);
                Assert.That(
                    renderer.sharedMaterial,
                    Is.SameAs(ExpectedMaterial(kind)),
                    "Embankment surfaces retain the shared material for their role.");
                var properties = new MaterialPropertyBlock();
                renderer.GetPropertyBlock(properties);
                Assert.That(
                    properties.GetTexture(BaseMapId),
                    Is.SameAs(
                        CityRiverSurfaceAppearance.GetTexture(kind)));

                Color display = properties.GetColor(BaseColorId);
                Assert.That(
                    display.r,
                    Is.EqualTo(tint.r * recipe.AlbedoCompensation)
                        .Within(0.0001f));
                Assert.That(
                    properties.GetColor(ColorId),
                    Is.EqualTo(display));
                Assert.That(
                    properties.GetFloat(SmoothnessId),
                    Is.EqualTo(recipe.Smoothness).Within(0.0001f));
                Assert.That(
                    properties.GetFloat(MetallicId),
                    Is.EqualTo(recipe.Metallic).Within(0.0001f));

                // The thinnest axis is dropped and the sheet spans the
                // two that remain at true metre scale: the slab shows
                // its top, the wall its face, the bar its length. Which
                // of the two lands on U does not matter; a bar sampling
                // one stretched patch along five metres does.
                Vector4 transform =
                    properties.GetVector(BaseMapTransformId);
                var visible = new List<float> { sizeX, sizeY, sizeZ };
                visible.Sort();
                var applied = new List<float>
                {
                    transform.x,
                    transform.y,
                };
                applied.Sort();
                Assert.That(
                    applied[1],
                    Is.EqualTo(Mathf.Max(
                        MinimumUvScale,
                        visible[2] / recipe.MetersPerTile))
                        .Within(0.0005f),
                    "The sheet must span the longest visible dimension.");
                Assert.That(
                    applied[0],
                    Is.EqualTo(Mathf.Max(
                        MinimumUvScale,
                        visible[1] / recipe.MetersPerTile))
                        .Within(0.0005f),
                    "The sheet must span the second visible dimension.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(surface);
            }
        }

        /// <summary>
        /// Every renderer the river builds carries the sheet its material
        /// names: the banks and the two road bridges take the embankment's
        /// three, the channel floor and its submerged sides take the bed
        /// sheet, the park footbridge takes the park's timber, and only
        /// the water and the lamp glow stay flat. A new quay object or
        /// bridge member that ships untextured fails here. The lantern
        /// fog halos are flat too: billboards, not surfaces.
        /// </summary>
        [Test]
        public void BuildRiver_TexturesEveryBankAndBridgeMember()
        {
            CityLayout layout = CityLayoutGenerator.Generate(
                CityBlueprintCatalog.Default,
                CityGenerationSettings.Default,
                Seed);
            var parent = new GameObject("River Surface Test");
            try
            {
                GameObject river = CityRiverWorldBuilder.Build(
                    parent.transform,
                    layout);
                Assert.That(river, Is.Not.Null);

                var sheets =
                    new Dictionary<Texture, CityRiverSurfaceKind>();
                foreach (CityRiverSurfaceKind kind in
                         Enum.GetValues(typeof(CityRiverSurfaceKind)))
                {
                    sheets.Add(
                        CityRiverSurfaceAppearance.GetTexture(kind),
                        kind);
                }

                var seen = new HashSet<CityRiverSurfaceKind>();
                int retainingWallCount = 0;
                foreach (Renderer renderer in
                         river.GetComponentsInChildren<Renderer>(true))
                {
                    var properties = new MaterialPropertyBlock();
                    renderer.GetPropertyBlock(properties);
                    Texture texture = properties.GetTexture(BaseMapId);
                    if (HasAncestor(renderer, CityQuayArt.RootName))
                    {
                        bool works = renderer.name.StartsWith("Iron ", StringComparison.Ordinal) ||
                            renderer.name.StartsWith("Concrete ", StringComparison.Ordinal);
                        Assert.That(renderer.sharedMaterial, Is.SameAs(Resources.Load<Material>(
                            works ? CityWorksBridgeArt.FinishPath : CityMouthBridgeArt.FinishPath)), renderer.name);
                        continue;
                    }
                    if (HasAncestor(renderer, "works-bridge Road Bridge") ||
                        ((HasAncestor(renderer, "works-bridge-west-landing") || HasAncestor(renderer, "works-bridge-east-landing"))
                         && renderer.name != CityRiverWorldBuilder.LandingCutRetainingWallsName))
                    {
                        Assert.That(renderer.sharedMaterial, Is.SameAs(Resources.Load<Material>(CityWorksBridgeArt.FinishPath)), renderer.name);
                        continue;
                    }
                    if (HasAncestor(renderer, "mouth-bridge Road Bridge") ||
                        ((renderer.name == "Granite Stair Flight" || renderer.name == "Lower Waterside Platform") &&
                         (HasAncestor(renderer, "mouth-bridge-west-landing") || HasAncestor(renderer, "mouth-bridge-east-landing"))))
                    {
                        Assert.That(renderer.sharedMaterial, Is.SameAs(Resources.Load<Material>(CityMouthBridgeArt.FinishPath)), renderer.name);
                        continue;
                    }
                    if (IsParkTimber(renderer))
                    {
                        Assert.That(renderer.sharedMaterial, Is.SameAs(Resources.Load<Material>("City/Surfaces/ParkFootbridge")));
                        Assert.That(renderer.sharedMaterial.GetTexture(BaseMapId), Is.Not.Null, renderer.name);
                        continue;
                    }

                    CityRiverSurfaceKind? expected = ResolveExpectedKind(
                        renderer);
                    if (!expected.HasValue)
                    {
                        Assert.That(
                            texture,
                            Is.Null,
                            $"'{renderer.name}' is water or lamp glow and " +
                            "must not carry an embankment sheet.");
                        continue;
                    }

                    Assert.That(
                        texture,
                        Is.Not.Null,
                        $"'{renderer.name}' is an embankment surface " +
                        "with no sheet.");
                    Assert.That(
                        sheets.ContainsKey(texture),
                        Is.True,
                        $"'{renderer.name}' carries a sheet that is not " +
                        "one of the river's.");
                    Assert.That(
                        sheets[texture],
                        Is.EqualTo(expected.Value),
                        $"'{renderer.name}' carries the wrong sheet.");
                    Assert.That(
                        renderer.sharedMaterial,
                        Is.SameAs(
                            ExpectedMaterial(expected.Value)),
                        $"'{renderer.name}' must share one material.");

                    seen.Add(expected.Value);
                    if (IsBridge(renderer))
                    {
                        // A bridge shares the bank's sheets but not its
                        // palette: its steel, stone and timber keep their
                        // own authored tints.
                        continue;
                    }

                    // The applied tint ties the live palette back to the
                    // manifest the compensation was solved from.
                    SheetRecord record = FindRecord(
                        Path.GetFileName(
                            CityRiverSurfaceAppearance
                                .GetRecipe(expected.Value)
                                .ResourcePath));
                    Color tint = HasAncestor(renderer, CityRiverDressingWorldBuilder.RootName)
                        ? expected.Value == CityRiverSurfaceKind.Iron
                            ? new Color(0.10f, 0.125f, 0.12f)
                            : expected.Value == CityRiverSurfaceKind.Paving
                                ? new Color(0.38f, 0.395f, 0.37f)
                                : new Color(0.39f, 0.405f, 0.375f)
                        : BuilderTints[expected.Value];
                    Color display = properties.GetColor(BaseColorId);
                    Assert.That(
                        display.g,
                        Is.EqualTo(tint.g * record.albedoCompensation)
                            .Within(0.001f),
                        $"'{renderer.name}' is tinted with a colour the " +
                        "contract was not measured from.");
                    if (renderer.name == "Lower Waterside Platform")
                    {
                        AssertBoxProjectedWorldUvs(
                            renderer,
                            CityRiverSurfaceAppearance
                                .GetRecipe(CityRiverSurfaceKind.Paving)
                                .MetersPerTile);
                    }

                    if (renderer.name ==
                        CityRiverWorldBuilder.LandingCutRetainingWallsName)
                    {
                        retainingWallCount++;
                        AssertBoxProjectedWorldUvs(
                            renderer,
                            CityRiverSurfaceAppearance
                                .GetRecipe(CityRiverSurfaceKind.Quay)
                                .MetersPerTile);
                        AssertLandingCutIsClosed(renderer);
                    }
                }

                Assert.That(
                    seen,
                    Is.EquivalentTo(
                        new[]
                        {
                            CityRiverSurfaceKind.Paving,
                            CityRiverSurfaceKind.Quay,
                            CityRiverSurfaceKind.Iron,
                            CityRiverSurfaceKind.Bed,
                        }));
                Assert.That(
                    retainingWallCount,
                    Is.EqualTo(layout.River.Landings.Count),
                    "Every river landing must line the landward and terminal " +
                    "sides of its cut instead of showing fog through the " +
                    "embankment.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(parent);
            }
        }

        /// <summary>
        /// Combined landing slabs and cut walls expose both horizontal and
        /// vertical faces. Box-projected mesh UVs keep every face at its
        /// surface sheet's true metre pitch.
        /// </summary>
        private static void AssertBoxProjectedWorldUvs(
            Renderer renderer,
            float tileSize)
        {
            Mesh mesh = renderer.GetComponent<MeshFilter>().sharedMesh;
            Assert.That(mesh, Is.Not.Null);
            Vector3[] vertices = mesh.vertices;
            Vector2[] uvs = mesh.uv;
            Assert.That(uvs, Has.Length.EqualTo(vertices.Length));

            int[] indices = mesh.triangles;
            var projectionAxes = new[] { Vector3.right, Vector3.up, Vector3.forward };
            for (int index = 0; index < indices.Length; index += 3)
            {
                Vector3 a = vertices[indices[index]];
                Vector3 normal = Vector3.Cross(vertices[indices[index + 1]] - a,
                    vertices[indices[index + 2]] - a).normalized;
                bool hasMetricChart = false;
                foreach (Vector3 axis in projectionAxes)
                {
                    if (Mathf.Abs(Vector3.Dot(axis, normal)) < .4f) continue;
                    bool matches = true;
                    for (int corner = 0; corner < 3; corner++)
                    {
                        int vertex = indices[index + corner];
                        Vector2 expected = RuntimePrimitiveFactory.ProjectBoxUv(vertices[vertex], axis) / tileSize;
                        matches &= (uvs[vertex] - expected).sqrMagnitude < 1e-8f;
                    }
                    hasMetricChart |= matches;
                }
                Assert.That(hasMetricChart, Is.True, $"'{renderer.name}' triangle {index / 3} needs one metre UV chart.");
            }
        }

        private static void AssertLandingCutIsClosed(Renderer renderer)
        {
            CityRiverLandingDescriptor landing =
                FindLanding(renderer.transform);
            Bounds bounds = renderer.bounds;
            if (landing.WestBank)
            {
                Assert.That(
                    bounds.min.x,
                    Is.LessThan(landing.StairBounds.xMin - 0.05f),
                    $"'{renderer.transform.parent.name}' has no landward " +
                    "lining.");
                Assert.That(
                    bounds.max.x,
                    Is.EqualTo(landing.PlatformBounds.xMax).Within(0.001f));
            }
            else
            {
                Assert.That(
                    bounds.max.x,
                    Is.GreaterThan(landing.StairBounds.xMax + 0.05f),
                    $"'{renderer.transform.parent.name}' has no landward " +
                    "lining.");
                Assert.That(
                    bounds.min.x,
                    Is.EqualTo(landing.PlatformBounds.xMin).Within(0.001f));
            }

            Assert.That(
                bounds.min.y,
                Is.EqualTo(landing.LowerY).Within(0.001f));
            Assert.That(
                bounds.max.y,
                Is.EqualTo(landing.UpperY).Within(0.001f));

            float expectedZMin = Mathf.Min(
                landing.StairBounds.yMin,
                landing.PlatformBounds.yMin);
            float expectedZMax = Mathf.Max(
                landing.StairBounds.yMax,
                landing.PlatformBounds.yMax);
            Assert.That(bounds.min.z, Is.LessThanOrEqualTo(expectedZMin));
            Assert.That(bounds.max.z, Is.GreaterThanOrEqualTo(expectedZMax));

            Mesh mesh = renderer.GetComponent<MeshFilter>().sharedMesh;
            int minimumBoxVertexCount = (landing.StepCount + 2) * 24;
            Assert.That(
                mesh.vertexCount,
                Is.GreaterThanOrEqualTo(minimumBoxVertexCount),
                $"'{renderer.transform.parent.name}' must line every stair " +
                "tread plus the platform side and terminal cut.");
            Assert.That(
                renderer.GetComponent<MeshCollider>(),
                Is.Not.Null,
                "The retaining wall must remain physically solid.");
        }

        private static CityRiverLandingDescriptor FindLanding(
            Transform renderer)
        {
            CityLayout layout = CityLayoutGenerator.Generate(
                CityBlueprintCatalog.Default,
                CityGenerationSettings.Default,
                Seed);
            for (int index = 0; index < layout.River.Landings.Count; index++)
            {
                CityRiverLandingDescriptor landing =
                    layout.River.Landings[index];
                if (renderer.parent != null &&
                    renderer.parent.name == landing.Id)
                {
                    return landing;
                }
            }

            Assert.Fail(
                $"Retaining walls '{renderer.name}' are not parented to a " +
                "planned river landing.");
            return default;
        }

        /// <summary>
        /// Granite underfoot, coursed blocks in the wall that holds the
        /// river, silt below the waterline, and iron everywhere a hand
        /// can reach. A road bridge is read from its own style: the works
        /// crossing is steel, the mouth crossing is quay stone. Null
        /// means the renderer has nothing to sample - the water, whose
        /// sheets live on its own material, or the lamp glow that owns an
        /// emissive material.
        /// </summary>
        private static CityRiverSurfaceKind? ResolveExpectedKind(
            Renderer renderer)
        {
            for (Transform current = renderer.transform;
                 current != null;
                 current = current.parent)
            {
                if (current.name == "Flowing Water")
                {
                    return null;
                }

                if (current.name == "Channel Floor")
                {
                    return CityRiverSurfaceKind.Bed;
                }

                if (current.name.EndsWith(
                        "Road Bridge",
                        StringComparison.Ordinal))
                {
                    return current.name.StartsWith(
                        "works-bridge",
                        StringComparison.Ordinal)
                        ? CityRiverSurfaceKind.Iron
                        : CityRiverSurfaceKind.Quay;
                }
            }

            string name = renderer.name;
            if (name == "River Details Quay") return CityRiverSurfaceKind.Quay;
            if (name == "River Details Paving") return CityRiverSurfaceKind.Paving;
            if (name == "Promenade Lamp Glow" ||
                name == "Quay Wall Lamp Glow" ||
                name == "Quay Wall Lamp Halo" ||
                name == "Fog Light Halo")
            {
                return null;
            }

            if (name.Contains("Quay Wall") ||
                name.Contains("Quay Frontage") ||
                name == CityRiverWorldBuilder.LandingCutRetainingWallsName)
            {
                return CityRiverSurfaceKind.Quay;
            }

            if (name.StartsWith(
                    "river-promenade",
                    StringComparison.Ordinal) ||
                name == "Granite Stair Flight" ||
                name == "Lower Waterside Platform")
            {
                return CityRiverSurfaceKind.Paving;
            }

            return CityRiverSurfaceKind.Iron;
        }

        private static bool IsParkTimber(Renderer renderer)
        {
            return HasAncestor(
                renderer,
                "Central Park Timber Footbridge");
        }

        private static bool IsBridge(Renderer renderer)
        {
            return HasAncestor(renderer, "River Bridges");
        }

        private static bool HasAncestor(Renderer renderer, string name)
        {
            for (Transform current = renderer.transform;
                 current != null;
                 current = current.parent)
            {
                if (string.Equals(
                        current.name,
                        name,
                        StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// The two sheets the water shader samples itself. They never
        /// reach `CityRiverSurfaceAppearance`, so nothing else pins them:
        /// the hash keeps the PNG honest, the pitch keeps
        /// `CityRiverResources` honest, and the sRGB flag is the one that
        /// matters most. The ripple sheet stores signed derivatives, not
        /// colour; imported through the sRGB curve its neutral 128 stops
        /// being neutral and the whole river lights as if lit from one
        /// corner.
        /// </summary>
        [TestCase("CityRiverWaterNormal", false, 4.0f)]
        [TestCase("CityRiverWaterFoam", true, 3.0f)]
        public void WaterSheet_MatchesTheContractAndItsImport(
            string expectedKey,
            bool expectedSrgb,
            float expectedMetersPerTile)
        {
            WaterSheetRecord record = FindWaterRecord(expectedKey);
            Assert.That(
                record.linear,
                Is.EqualTo(!expectedSrgb),
                $"{expectedKey}'s contract disagrees with the import the " +
                "shader needs.");
            Assert.That(
                record.metersPerTile,
                Is.EqualTo(expectedMetersPerTile).Within(0.0001f));

            string resourcePath = expectedKey == "CityRiverWaterNormal"
                ? CityRiverResources.RippleTextureResourcePath
                : CityRiverResources.FoamTextureResourcePath;
            float declaredPitch = expectedKey == "CityRiverWaterNormal"
                ? CityRiverResources.RippleMetersPerTile
                : CityRiverResources.FoamMetersPerTile;
            Assert.That(resourcePath, Is.EqualTo(record.resourcePath));
            Assert.That(
                declaredPitch,
                Is.EqualTo(record.metersPerTile).Within(0.0001f),
                $"{expectedKey} was regenerated at a different pitch than " +
                "CityRiverResources hands the shader.");

            var resource = Resources.Load<Texture2D>(resourcePath);
            Assert.That(resource, Is.Not.Null);
            Assert.That(resource.width, Is.EqualTo(512));
            Assert.That(resource.height, Is.EqualTo(512));

            string assetPath = AssetDatabase.GetAssetPath(resource);
            var importer =
                AssetImporter.GetAtPath(assetPath) as TextureImporter;
            Assert.That(importer, Is.Not.Null);
            Assert.That(
                importer.sRGBTexture,
                Is.EqualTo(expectedSrgb),
                $"{expectedKey} must be imported " +
                $"{(expectedSrgb ? "sRGB" : "linear")}.");
            Assert.That(
                importer.wrapMode,
                Is.EqualTo(TextureWrapMode.Repeat),
                "The shader scrolls these far past 0..1.");
            Assert.That(importer.mipmapEnabled, Is.True);
            Assert.That(importer.maxTextureSize, Is.EqualTo(512));
            Assert.That(
                importer.textureCompression,
                Is.EqualTo(TextureImporterCompression.Uncompressed));

            byte[] pngBytes = File.ReadAllBytes(
                Path.GetFullPath(assetPath));
            Assert.That(
                Sha256(pngBytes),
                Is.EqualTo(record.sha256),
                $"{expectedKey} on disk is not the sheet the contract " +
                "was measured from.");
        }

        private static WaterSheetRecord FindWaterRecord(string key)
        {
            foreach (WaterSheetRecord record in manifest.waterSheets)
            {
                if (string.Equals(record.key, key, StringComparison.Ordinal))
                {
                    return record;
                }
            }

            Assert.Fail($"The river contract has no water sheet '{key}'.");
            return null;
        }

        private static SheetRecord FindRecord(string key)
        {
            foreach (SheetRecord record in manifest.sheets)
            {
                if (string.Equals(record.key, key, StringComparison.Ordinal))
                {
                    return record;
                }
            }

            Assert.Fail($"The river contract has no sheet '{key}'.");
            return null;
        }

        private static string Sha256(byte[] bytes)
        {
            using (var algorithm = SHA256.Create())
            {
                byte[] hash = algorithm.ComputeHash(bytes);
                var text = new System.Text.StringBuilder(hash.Length * 2);
                for (int index = 0; index < hash.Length; index++)
                {
                    text.Append(hash[index].ToString(
                        "X2",
                        CultureInfo.InvariantCulture));
                }

                return text.ToString();
            }
        }

        private static double SrgbToLinear(double value)
        {
            if (value <= 0.04045)
            {
                return value / 12.92;
            }

            return Math.Pow((value + 0.055) / 1.055, 2.4);
        }

        private static Material ExpectedMaterial(CityRiverSurfaceKind kind)
        {
            return kind == CityRiverSurfaceKind.Iron
                ? RuntimePrimitiveFactory.DefaultMaterial : GroundSurfaceAppearance.SharedMaterial;
        }

        [Serializable]
        private sealed class SheetManifest
        {
            public int sheetSize;
            public SheetRecord[] sheets;
            public WaterSheetRecord[] waterSheets;
        }

        [Serializable]
        private sealed class WaterSheetRecord
        {
            public string key;
            public string resourcePath;
            public float metersPerTile;
            public bool linear;
            public string sha256;
        }

        [Serializable]
        private sealed class SheetRecord
        {
            public string key;
            public string resourcePath;
            public float meanLinearLuminance;
            public float albedoCompensation;
            public float metersPerTile;
            public float smoothness;
            public float metallic;
            public string sha256;
        }
    }
}
