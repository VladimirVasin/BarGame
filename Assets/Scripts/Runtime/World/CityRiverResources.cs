using System;
using UnityEngine;

namespace BarPromenade
{
    /// <summary>
    /// The river's shared water material and the two sheets its shader
    /// samples.
    ///
    /// This builds a material from <see cref="Shader.Find"/>, which
    /// works only because the shader lives under `Resources/Shaders`,
    /// where the build cannot strip it. Everything else shares an
    /// authored `.mat`; the water has no `.mat` because there is nothing
    /// to author - it carries no per-renderer variation at all, which is
    /// also why the water renderers write no property block. Night
    /// factor and rain intensity reach every segment at once through
    /// <see cref="CityWaterResources"/>, which this material registers
    /// with as soon as it exists.
    ///
    /// The sheets are assigned to the material rather than through a
    /// property block for the same reason. They are not albedos and do
    /// not go through `CityRiverSurfaceAppearance`: one is a linear
    /// derivative map, the other a mask.
    /// </summary>
    internal static class CityRiverResources
    {
        private const string ShaderName =
            "Bar Promenade/City River Water";

        public const string RippleTextureResourcePath =
            "Textures/CityRiverWaterNormal";
        public const string FoamTextureResourcePath =
            "Textures/CityRiverWaterFoam";

        /// <summary>
        /// Metre pitch each sheet was measured at, transcribed from the
        /// `waterSheets` block of `ArtSource/City/river-textures.json`.
        /// </summary>
        public const float RippleMetersPerTile = 4.0f;
        public const float FoamMetersPerTile = 3.0f;

        /// <summary>
        /// The river runs south to north, into the sea. A still body
        /// passes <see cref="Vector2.zero"/>, which the shader reads as
        /// "no current" rather than as a direction - see
        /// <see cref="CitySeaResources"/>.
        /// </summary>
        public static readonly Vector2 RiverFlowDirection =
            new Vector2(0f, 1f);

        private static readonly int AdditionalSpecularId =
            Shader.PropertyToID("_AdditionalSpecular");
        private static readonly int SpecularPowerId =
            Shader.PropertyToID("_SpecularPower");
        private static readonly int RippleMapId =
            Shader.PropertyToID("_RippleMap");
        private static readonly int FoamMapId =
            Shader.PropertyToID("_FoamMap");
        private static readonly int RippleTilingId =
            Shader.PropertyToID("_RippleTiling");
        private static readonly int FoamTilingId =
            Shader.PropertyToID("_FoamTiling");
        private static readonly int FlowDirectionId =
            Shader.PropertyToID("_FlowDirection");

        private static Material waterMaterial;

        public static Material WaterMaterial
        {
            get
            {
                if (waterMaterial == null)
                {
                    Shader shader = Shader.Find(ShaderName);
                    if (shader == null)
                    {
                        throw new InvalidOperationException(
                            $"Missing river shader '{ShaderName}'.");
                    }

                    waterMaterial = new Material(shader)
                    {
                        name = "City River Water (Shared)",
                        hideFlags = HideFlags.HideAndDontSave
                    };
                    ApplySheets(waterMaterial);
                    waterMaterial.SetVector(
                        FlowDirectionId,
                        new Vector4(
                            RiverFlowDirection.x,
                            RiverFlowDirection.y,
                            0f,
                            0f));

                    // The waterside lanterns hang about a metre over
                    // the channel now, so the old rationale - lamps
                    // too far up the bank to glint - is dead: the
                    // river takes the sea's full 2.0, and widens its
                    // highlight from the shader's tight 48 toward the
                    // sea's 20 so a lantern lays a glitter road the
                    // fog can be seen eating, not a pin-prick it
                    // swallows whole. Foam colour keeps the shader's
                    // white default: white water is what a current
                    // makes.
                    waterMaterial.SetFloat(AdditionalSpecularId, 2.0f);
                    waterMaterial.SetFloat(SpecularPowerId, 24f);
                    CityWaterResources.Register(waterMaterial);
                }

                return waterMaterial;
            }
        }

        // Only the shared current has a survey. The sea, basin and puddles retain
        // zero width. Derive all reaches from the active layout on each rebuild.
        internal static void SetChannel(CityRiverPlan river, CityMountainBoundaryPlan mountain)
        {
            Rect water = river.Segments[0].WaterBounds;
            float throat = mountain.HasRiverCave ? mountain.RiverCave.WaterApproachBounds.yMin : water.yMin - 10f;
            Material material = WaterMaterial;
            material.SetVector("_ChannelLimits", new Vector4(water.center.x, water.width*.5f,
                throat, river.Segments[river.Segments.Count-1].WaterBounds.yMax));
            foreach (var bridge in river.Bridges)
            {
                Rect r = bridge.SpanBounds;
                bool works = bridge.Definition.Style == CityBridgeStyle.Works;
                string property = works ? "_ChannelWorks" : bridge.Definition.Style == CityBridgeStyle.Mouth
                    ? "_ChannelMouth" : "_ChannelTimber";
                float landing = 0f;
                foreach (var floor in river.Landings)
                    if (bridge.Definition.Id == floor.BridgeId) { landing = floor.PlatformBounds.center.y; break; }
                material.SetVector(property, new Vector4(r.yMin, r.yMax, r.width*.30f, landing));
            }
        }

        private static void ApplySheets(Material material)
        {
            material.SetTexture(
                RippleMapId,
                LoadSheet(RippleTextureResourcePath));
            material.SetTexture(
                FoamMapId,
                LoadSheet(FoamTextureResourcePath));
            material.SetFloat(RippleTilingId, RippleMetersPerTile);
            material.SetFloat(FoamTilingId, FoamMetersPerTile);
        }

        private static Texture2D LoadSheet(string resourcePath)
        {
            var sheet = Resources.Load<Texture2D>(resourcePath);
            if (sheet == null)
            {
                throw new InvalidOperationException(
                    $"Missing river water sheet '{resourcePath}'.");
            }

            return sheet;
        }

        [RuntimeInitializeOnLoadMethod(
            RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            if (waterMaterial != null)
            {
                CityWaterResources.Unregister(waterMaterial);
                UnityEngine.Object.Destroy(waterMaterial);
                waterMaterial = null;
            }
        }
    }
}
