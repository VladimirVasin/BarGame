using System;
using System.Collections.Generic;
using UnityEngine;

namespace BarPromenade
{
    [Serializable]
    public sealed class CityPedestrianRendererBinding
    {
        [SerializeField] private string rendererName;
        [SerializeField] private string role;
        [SerializeField] private string paletteName;
        [SerializeField] private Renderer renderer;
        [SerializeField] private Color baseColor = Color.white;
        [SerializeField] private Color variantOneColor = Color.white;
        [SerializeField] private Color variantTwoColor = Color.white;
        [SerializeField] private Color variantThreeColor = Color.white;
        [SerializeField] private bool usesDetailAtlas;

        public CityPedestrianRendererBinding(
            string configuredRendererName,
            string configuredRole,
            string configuredPaletteName,
            Renderer configuredRenderer,
            Color configuredBaseColor,
            Color configuredVariantOneColor,
            Color configuredVariantTwoColor,
            Color configuredVariantThreeColor,
            bool usesDetailAtlas = false)
        {
            rendererName = configuredRendererName ?? string.Empty;
            role = configuredRole ?? string.Empty;
            paletteName = configuredPaletteName ?? string.Empty;
            renderer = configuredRenderer;
            baseColor = configuredBaseColor;
            variantOneColor = configuredVariantOneColor;
            variantTwoColor = configuredVariantTwoColor;
            variantThreeColor = configuredVariantThreeColor;
            this.usesDetailAtlas = usesDetailAtlas;
        }

        public string RendererName => rendererName;
        public string Role => role;
        public string PaletteName => paletteName;
        public Renderer Renderer => renderer;
        public Color BaseColor => baseColor;
        public Color VariantOneColor => variantOneColor;
        public Color VariantTwoColor => variantTwoColor;
        public Color VariantThreeColor => variantThreeColor;

        /// <summary>
        /// True for a part whose UVs are authored into the registry's
        /// detail atlas. The atlas is light greys multiplied by the palette
        /// tint, so the four variants keep sharing one texture and one
        /// material; a part outside the atlas samples nothing and stays
        /// flat colour.
        /// </summary>
        public bool UsesDetailAtlas => usesDetailAtlas;

        public Color GetColor(int paletteVariant)
        {
            switch (NormalizeVariant(paletteVariant))
            {
                case 1:
                    return variantOneColor;
                case 2:
                    return variantTwoColor;
                case 3:
                    return variantThreeColor;
                default:
                    return baseColor;
            }
        }

        private static int NormalizeVariant(int paletteVariant)
        {
            int normalized = paletteVariant % 4;
            return normalized < 0 ? normalized + 4 : normalized;
        }
    }

    [DisallowMultipleComponent]
    public sealed class CityPedestrianAssetRegistry : MonoBehaviour
    {
        public const string PrefabResourcePath =
            "Pedestrians/CityPedestrian3D";

        private static readonly int BaseColorId =
            Shader.PropertyToID("_BaseColor");
        private static readonly int LegacyColorId =
            Shader.PropertyToID("_Color");
        private static readonly int BaseMapId =
            Shader.PropertyToID("_BaseMap");
        private static readonly int LegacyMapId =
            Shader.PropertyToID("_MainTex");

        [SerializeField] private Animator animator;
        [SerializeField] private Transform modelRoot;
        [SerializeField] private Renderer[] renderers =
            Array.Empty<Renderer>();
        [SerializeField] private CityPedestrianRendererBinding[] rendererBindings =
            Array.Empty<CityPedestrianRendererBinding>();
        [SerializeField] private Transform headAnchor;
        [SerializeField] private Transform pelvisAnchor;
        [SerializeField] private Transform leftFootAnchor;
        [SerializeField] private Transform rightFootAnchor;
        [SerializeField] private AnimationClip idleClip;
        [SerializeField] private AnimationClip walkClip;
        /// <summary>
        /// The street gait, for a design that also has a placed role.
        ///
        /// The babushka's `walkClip` is `BabushkaBeat` - a stationary carpet
        /// beating her yard presentation plays deliberately - so a promoted
        /// resident cannot simply have its walk slot rewritten. The roaming
        /// pool reads this pair when it is set; every staged presentation
        /// goes on reading `idleClip` / `walkClip` untouched.
        /// </summary>
        [SerializeField] private AnimationClip ambientIdleClip;

        [SerializeField] private AnimationClip ambientWalkClip;
        [SerializeField] private AnimationClip sitClip;
        [SerializeField] private AnimationClip actionClip;
        [SerializeField] private AnimationClip personalSpaceGuardClip;
        [SerializeField] private AnimationClip personalSpaceShoveClip;
        [SerializeField] private Bounds localBounds;
        [SerializeField] private int sourceTriangleCount;
        [SerializeField] private string sourceGeneratorVersion;
        [SerializeField] private string designId;
        [SerializeField] private string buildSignature;
        [SerializeField] private int paletteVariant;
        [SerializeField] private Light headLamp;
        [SerializeField] private bool preservesAirborneMotion;
        [SerializeField] private Texture2D detailAtlas;

        /// <summary>
        /// The hero's expression grid, on the designs that carry one. Null
        /// on every ambient walker; see <see cref="ConfigureFaceAtlas"/>.
        /// </summary>
        [SerializeField] private Player3DFaceAtlasBinding faceAtlas;

        /// <summary>
        /// A deliberate outfit for this body, or null. Not serialized: a
        /// staged site dresses its own copy at initialization and the
        /// choice belongs to the site, not to the shared prefab.
        /// </summary>
        private CityPedestrianOutfit outfit;

        public Animator Animator => animator;
        public Transform ModelRoot => modelRoot;
        public IReadOnlyList<Renderer> Renderers => renderers;
        public IReadOnlyList<CityPedestrianRendererBinding> RendererBindings =>
            rendererBindings;
        public Transform HeadAnchor => headAnchor;
        public Transform Head => headAnchor;

        /// <summary>
        /// The rest pelvis every design shares at `0.70 m`. Seating aligns
        /// this bone to the cushion anchor instead of pinning the lowest
        /// sole, which is what lets one seat rule serve five proportions.
        /// </summary>
        public Transform PelvisAnchor => pelvisAnchor;
        public Transform Pelvis => pelvisAnchor;
        public Transform LeftFootAnchor => leftFootAnchor;
        public Transform LeftFoot => leftFootAnchor;
        public Transform RightFootAnchor => rightFootAnchor;
        public Transform RightFoot => rightFootAnchor;
        public AnimationClip IdleClip => idleClip;
        public AnimationClip WalkClip => walkClip;

        /// <summary>
        /// The design's authored seated loop, or <c>null</c> for a design that
        /// declares no seated ride.
        /// </summary>
        public AnimationClip AmbientIdleClip => ambientIdleClip;
        public AnimationClip AmbientWalkClip => ambientWalkClip;

        /// <summary>The pair the roaming pool should actually play.</summary>
        public AnimationClip RoamingIdleClip =>
            ambientIdleClip != null ? ambientIdleClip : idleClip;

        public AnimationClip RoamingWalkClip =>
            ambientWalkClip != null ? ambientWalkClip : walkClip;

        public AnimationClip SitClip => sitClip;

        /// <summary>
        /// The design's one authored non-locomotion beat — the shout at
        /// the chess set — or <c>null</c> for a design that has nothing
        /// to say. It is a slot rather than a list because no design has
        /// ever needed two; a second one earns the list.
        /// </summary>
        public AnimationClip ActionClip => actionClip;
        public AnimationClip PersonalSpaceGuardClip => personalSpaceGuardClip;
        public AnimationClip PersonalSpaceShoveClip => personalSpaceShoveClip;
        public Bounds LocalBounds => localBounds;
        public int SourceTriangleCount => sourceTriangleCount;
        public string SourceGeneratorVersion => sourceGeneratorVersion;
        public string DesignId => designId;
        public string BuildSignature => buildSignature;
        public int PaletteVariant => paletteVariant;

        /// <summary>
        /// The single shadowless Spot a design may carry as worn equipment,
        /// or <c>null</c> for every ordinary walker.
        /// </summary>
        public Light HeadLamp => headLamp;

        /// <summary>
        /// True when the design's clips deliberately leave the pavement. The
        /// presentation must then stop pinning the lowest sole every frame,
        /// which would otherwise flatten the authored arc.
        /// </summary>
        public bool PreservesAirborneMotion => preservesAirborneMotion;

        /// <summary>
        /// The design's detail atlas, or <c>null</c> for a flat-colour
        /// design. It reaches the renderers through the same property block
        /// as the palette tint, never through a material of its own: the
        /// whole pedestrian library is validated to share one material.
        /// </summary>
        public Texture2D DetailAtlas => detailAtlas;

        public Player3DFaceAtlasBinding FaceAtlas => faceAtlas;

        /// <summary>
        /// Whether this design can change expression at all. All-or-nothing
        /// on purpose: the binding refuses to report itself configured
        /// unless every one of the five canonical cells resolves, so a
        /// half-authored atlas reads as no atlas instead of as a face with
        /// holes in it.
        /// </summary>
        public bool HasFaceAtlas => faceAtlas != null && faceAtlas.IsConfigured;

        public static GameObject LoadPrefab()
        {
            return Resources.Load<GameObject>(PrefabResourcePath);
        }

        public void Configure(
            Animator configuredAnimator,
            Transform configuredModelRoot,
            Renderer[] configuredRenderers,
            CityPedestrianRendererBinding[] configuredRendererBindings,
            Transform configuredHeadAnchor,
            Transform configuredLeftFootAnchor,
            Transform configuredRightFootAnchor,
            AnimationClip configuredIdleClip,
            AnimationClip configuredWalkClip,
            Bounds configuredLocalBounds,
            int configuredSourceTriangleCount,
            string configuredSourceGeneratorVersion,
            string configuredDesignId,
            string configuredBuildSignature,
            Light configuredHeadLamp = null,
            bool configuredPreservesAirborneMotion = false,
            Transform configuredPelvisAnchor = null,
            AnimationClip configuredSitClip = null,
            AnimationClip configuredActionClip = null,
            AnimationClip configuredAmbientIdleClip = null,
            AnimationClip configuredAmbientWalkClip = null)
        {
            headLamp = configuredHeadLamp;
            preservesAirborneMotion = configuredPreservesAirborneMotion;
            animator = configuredAnimator;
            modelRoot = configuredModelRoot;
            renderers = configuredRenderers ?? Array.Empty<Renderer>();
            rendererBindings = configuredRendererBindings ??
                Array.Empty<CityPedestrianRendererBinding>();
            headAnchor = configuredHeadAnchor;
            pelvisAnchor = configuredPelvisAnchor;
            leftFootAnchor = configuredLeftFootAnchor;
            rightFootAnchor = configuredRightFootAnchor;
            idleClip = configuredIdleClip;
            walkClip = configuredWalkClip;
            sitClip = configuredSitClip;
            actionClip = configuredActionClip;
            ambientIdleClip = configuredAmbientIdleClip;
            ambientWalkClip = configuredAmbientWalkClip;
            localBounds = configuredLocalBounds;
            sourceTriangleCount = configuredSourceTriangleCount;
            sourceGeneratorVersion = configuredSourceGeneratorVersion ??
                string.Empty;
            designId = configuredDesignId ?? string.Empty;
            buildSignature = configuredBuildSignature ?? string.Empty;
            NpcSkinnedMeshCullingGuard.EnableDynamicBounds(modelRoot);
            ApplyPaletteVariant(0);
        }

        public void ConfigurePersonalSpaceClips(AnimationClip guard, AnimationClip shove)
        {
            personalSpaceGuardClip = guard;
            personalSpaceShoveClip = shove;
        }

        public void ConfigureDetailAtlas(Texture2D atlas)
        {
            detailAtlas = atlas;
            ApplyPaletteVariant(paletteVariant);
        }

        /// <summary>
        /// Optional binding used by the mother. Sculpted pedestrians keep
        /// their facial colours fixed and animate the mesh itself.
        /// </summary>
        public void ConfigureFaceAtlas(Player3DFaceAtlasBinding binding)
        {
            faceAtlas = binding;
        }

        /// <summary>
        /// Dresses this body in a named outfit, or clears one with
        /// <c>null</c>. The palette variant tints a garment by a tenth,
        /// which tells two copies of one design apart only if you stand
        /// them side by side; an outfit replaces the colour of every
        /// palette it names outright. It survives a disable and enable,
        /// because the colours are reapplied through this same path.
        /// </summary>
        public void ApplyOutfit(CityPedestrianOutfit dress)
        {
            outfit = dress;
            ApplyPaletteVariant(paletteVariant);
        }

        public void ApplyPaletteVariant(int variant)
        {
            int normalized = variant % 4;
            paletteVariant = normalized < 0 ? normalized + 4 : normalized;

            MaterialPropertyBlock properties = new MaterialPropertyBlock();
            for (int index = 0; index < rendererBindings.Length; index++)
            {
                CityPedestrianRendererBinding binding =
                    rendererBindings[index];
                if (binding == null || binding.Renderer == null)
                {
                    continue;
                }

                Renderer target = binding.Renderer;
                target.GetPropertyBlock(properties);
                if (binding.PaletteName is "yard_sculpt" or "board_sculpt" or "mourner_sculpt" or "fisher_sculpt" or "watch_sculpt" or "roller_face")
                {
                    SculptSwatches.Apply(target, binding.PaletteName switch
                    {
                        "yard_sculpt" => paletteVariant switch
                        {
                            1 => SculptSwatches.Design.North,
                            2 => SculptSwatches.Design.Smoker,
                            _ => SculptSwatches.Design.South
                        },
                        "board_sculpt" => SculptSwatches.Design.Board,
                        "mourner_sculpt" => SculptSwatches.Design.Mourner,
                        "roller_face" => SculptSwatches.Design.Rider,
                        "watch_sculpt" => SculptSwatches.Design.Watchman,
                        _ => SculptSwatches.Design.Fisherman
                    }, properties);
                    properties.Clear();
                    continue;
                }
                Color color =
                    outfit != null &&
                    outfit.TryGetColor(binding.PaletteName, out Color dressed)
                        ? dressed
                        : binding.GetColor(paletteVariant);
                // SetColor takes sRGB, while these neighbouring skin surfaces
                // arrive in scene-linear Blender units.
                if (binding.PaletteName is "neighbour_skin" or "gran_folds") color = color.gamma;
                properties.SetColor(BaseColorId, color);
                properties.SetColor(LegacyColorId, color);
                // No _BaseMap_ST: the UVs are authored straight into the
                // atlas sub-rectangles, so the texture is bound whole.
                if (binding.UsesDetailAtlas && detailAtlas != null)
                {
                    properties.SetTexture(BaseMapId, detailAtlas);
                    properties.SetTexture(LegacyMapId, detailAtlas);
                }

                target.SetPropertyBlock(properties);
                properties.Clear();
            }
        }

        private void Awake()
        {
            NpcSkinnedMeshCullingGuard.EnableDynamicBounds(modelRoot);
            NpcGlareReaction.Install(transform, modelRoot, headAnchor);
            if (headLamp != null) NpcGlareSource.Bind(headLamp, transform);
        }

        private void OnEnable()
        {
            ApplyPaletteVariant(paletteVariant);
            // Every body this prefab dresses can be heard walking: the
            // pooled passer-by, the park players, the watchman, the
            // ferryman on his way to the car.
            NpcFootstepSources.Register(transform);
        }

        private void OnDisable()
        {
            NpcFootstepSources.Unregister(transform);
        }
    }
}
