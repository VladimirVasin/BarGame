using System;
using System.Collections.Generic;
using UnityEngine;

namespace BarPromenade
{
    /// <summary>Stable head profile, hair and clothing on the shared ordinary body.</summary>
    [DisallowMultipleComponent]
    public sealed class DefaultNpcAppearance : MonoBehaviour
    {
        [Serializable] public sealed class FaceBinding
        {
            [SerializeField] private string id;
            [SerializeField] private Texture2D atlas;
            [SerializeField] private bool transitOnly;
            [SerializeField] private bool hasBlinkTile;
            [SerializeField] private bool usesChildTiles;
            [SerializeField] private int childRow;
            public string Id => id;
            public Texture2D Atlas => atlas;
            public bool TransitOnly => transitOnly;
            internal bool HasBlinkTile => usesChildTiles && hasBlinkTile;
            public FaceBinding(string id, Texture2D atlas, bool transitOnly = false)
            {
                this.id = id;
                this.atlas = atlas;
                this.transitOnly = transitOnly;
            }
            public FaceBinding(string id, Texture2D atlas, int childRow, bool hasBlinkTile = false)
                : this(id, atlas)
            {
                // The boy mesh takes a single row of polygon pigments. Only
                // the girls have two-dimensional portrait/expression tiles.
                usesChildTiles = atlas != null && atlas.height > 1;
                this.childRow = childRow;
                this.hasBlinkTile = usesChildTiles && hasBlinkTile;
            }
            internal bool UsesChildTiles => usesChildTiles;
            internal bool UsesBoyPigments => !usesChildTiles && atlas && atlas.height == 1;
            internal int ChildRow => childRow;
            internal Vector4 ChildTile => new Vector4(.25f, .25f, 0f, .75f - .25f * childRow);
        }

        [Serializable] public sealed class HairColorBinding
        {
            [SerializeField] private string id;
            [SerializeField] private Color color;
            public string Id => id;
            public Color Color => color;
            public HairColorBinding(string id, Color color) { this.id = id; this.color = color; }
        }

        [SerializeField] private FaceBinding[] faces = Array.Empty<FaceBinding>();
        [SerializeField] private Renderer[] permanentRenderers = Array.Empty<Renderer>();
        [SerializeField] private Renderer separateFaceRenderer;
        [SerializeField] private Renderer blinkSurface;
        [SerializeField] private string currentFaceId;
        [SerializeField] private string appearanceKey;
        [SerializeField] private HairColorBinding[] hairColors = Array.Empty<HairColorBinding>();
        [SerializeField] private Renderer[] hairRenderers = Array.Empty<Renderer>();
        [SerializeField] private string currentHairColorId = "gray";
        [SerializeField] private NpcWardrobe wardrobe;
        private MaterialPropertyBlock properties;
        private static readonly int BaseMapTransform = Shader.PropertyToID("_BaseMap_ST");
        private bool blinkClosed;
        public const string AngularShape = "Identity.Angular";
        public const string FullShape = "Identity.Full";
        internal const string TransitShape = "Face.Transit";
        internal const string WhiskersShape = "Face.Whiskers";
        internal const string BeardShape = "Face.Beard";
        internal const string StubbleShape = "Face.Stubble";
        internal const string CheeksShape = "Identity.Cheeks";
        internal const string ArchShape = "Identity.Arch";
        internal const string VolumeShape = "Identity.Volume";
        internal const string TipShape = "Identity.Tip";
        internal const string OrbitShape = "Identity.Orbit";
        internal const string ChinShape = "Identity.Chin";
        internal const string CantShape = "Identity.Cant";
        internal static readonly (string Shape, float Width, float Cant)[] EyeCuts =
        {
            ("Identity.EyeRound", 8f, 45f), ("Identity.EyeAlmond", 78f, 71f),
            ("Identity.EyeHooded", 57f, 38f), ("Identity.EyeUpswept", 86f, 94f),
            ("Identity.EyeDrooping", 37f, 10f), ("Identity.EyeOval", 47f, 57f)
        };
        private int openingShape = -1;
        internal const string LidsShape = "Identity.Lids";
        internal const string SquareShape = "Identity.Square";
        internal const string EyesShape = "Identity.Eyes";
        internal const string BridgeShape = "Identity.Bridge";
        internal const string LipsShape = "Identity.Lips";
        internal const string BrowShape = "Identity.Brow";
        private bool UsesWomanFace => wardrobe && wardrobe.WardrobeId == DefaultNpcCatalog.OrdinaryWoman;
        private Vector4 womanFeatures = Vector4.one * 50f;
        private string appliedContour;
        private int lidShape = -1;
        internal bool HasPortrait { get; private set; }

        private Vector2 portraitWeights;

        internal void BindPortrait(SkinnedMeshRenderer face, Vector2 weights)
        {
            portraitWeights = weights;
            blinkSurface = face;
            HasPortrait = true;
            appliedContour = null;
            RestoreContour();
        }

        private void RestoreContour()
        {
            if (appliedContour == currentFaceId) return;
            lidShape = -1;
            // The same blend is applied on both sides of the open UV boundary.
            // Child and bespoke meshes have no adult contour channels.
            var (angular, full) = currentFaceId switch
            {
                "face-01" => (12f, 24f),
                "face-02" => (95f, 0f),
                "face-03" => (0f, 100f),
                "face-04" => (58f, 6f),
                "face-05" => (0f, 65f),
                "face-06" => (78f, 12f),
                _ => (0f, 0f)
            };
            if (HasPortrait && blinkSurface is SkinnedMeshRenderer portrait)
            {
                lidShape = CharacterJointDeformation.FindShape(portrait.sharedMesh, "Face.Blink");
                if (lidShape < 0) throw new InvalidOperationException("Missing portrait lids on " + portrait.sharedMesh.name);
                portrait.SetBlendShapeWeight(lidShape, blinkClosed ? 100f : 0f);
                // Shared duty and trade skins follow the population's contour allocation.
                int jawShape = CharacterJointDeformation.FindShape(portrait.sharedMesh, AngularShape);
                int cheekShape = CharacterJointDeformation.FindShape(portrait.sharedMesh, FullShape);
                if (jawShape >= 0 && cheekShape >= 0)
                {
                    portrait.SetBlendShapeWeight(jawShape, portraitWeights.x);
                    portrait.SetBlendShapeWeight(cheekShape, portraitWeights.y);
                }
                appliedContour = currentFaceId;
                return;
            }
            foreach (Renderer part in permanentRenderers)
            {
                if (!(part is SkinnedMeshRenderer skin) ||
                    (part.name != "GEO_FaceSurface" && part.name != "GEO_Head" && part.name != "HAIR_Chin")) continue;
                int jaw = CharacterJointDeformation.FindShape(skin.sharedMesh, AngularShape);
                int cheeks = CharacterJointDeformation.FindShape(skin.sharedMesh, FullShape);
                if (jaw < 0 || cheeks < 0) continue;
                skin.SetBlendShapeWeight(jaw, angular);
                skin.SetBlendShapeWeight(cheeks, full);
                void Set(string name, float value)
                {
                    int index = CharacterJointDeformation.FindShape(skin.sharedMesh, name);
                    if (index >= 0) skin.SetBlendShapeWeight(index, value);
                }
                if (UsesWomanFace)
                {
                    string key = string.IsNullOrEmpty(appearanceKey) ? currentFaceId : appearanceKey;
                    float Trait(string channel) => DefaultNpcAppearanceSelection.Index(key, channel, 7) / 6f;
                    float width = Trait("mandible");
                    Set(SquareShape, currentFaceId switch
                    {
                        "face-01" => 65f + 35f * width,
                        "face-04" => 25f + 70f * width,
                        _ => 35f * width
                    });
                    Set(ChinShape, 100f * Trait("chin"));
                    if (skin != blinkSurface) continue;
                    Set(ArchShape, 100f * Trait("arch"));
                    Set(VolumeShape, 100f * Trait("lip-fullness"));
                    Set(TipShape, 100f * Trait("tip"));
                    Set(OrbitShape, 100f * Trait("orbit"));
                    int cut = DefaultNpcAppearanceSelection.Index(key, "eye-cut", EyeCuts.Length);
                    Set(LidsShape, Mathf.Clamp(EyeCuts[cut].Width + 25f * (Trait("lids") - .5f), 0f, 100f));
                    Set(CantShape, Mathf.Clamp(EyeCuts[cut].Cant + 18f * (Trait("cant") - .5f), 0f, 100f));
                    // A freshly instantiated prefab can carry the preview cut.
                    foreach (var eye in EyeCuts) Set(eye.Shape, 0f);
                    openingShape = CharacterJointDeformation.FindShape(skin.sharedMesh, EyeCuts[cut].Shape);
                    ApplyEyeOpening(skin, blinkClosed ? 100f : 0f);
                    Set(CheeksShape, 100f * Trait("cheekbones"));
                    Set(EyesShape, womanFeatures.x);
                    Set(BridgeShape, womanFeatures.y);
                    Set(LipsShape, womanFeatures.z);
                    Set(BrowShape, womanFeatures.w);
                    lidShape = CharacterJointDeformation.FindShape(skin.sharedMesh, "Face.Blink");
                    skin.SetBlendShapeWeight(lidShape, blinkClosed ? 100f : 0f);
                    continue;
                }
                if (separateFaceRenderer || !blinkSurface) continue;
                Set(WhiskersShape, currentFaceId is "face-02" or "face-03" or "face-06" ? 100f : 0f);
                Set(BeardShape, currentFaceId == "face-03" ? 100f : 0f);
                Set(StubbleShape, currentFaceId is "face-01" or "face-05" ? 100f : 0f);
                if (skin != blinkSurface) continue;
                lidShape = CharacterJointDeformation.FindShape(skin.sharedMesh, "Face.Blink");
                if (lidShape < 0) continue;
                Set(TransitShape, currentFaceId is "face-05" or "face-06" ? 100f : 0f);
                skin.SetBlendShapeWeight(lidShape, blinkClosed ? 100f : 0f);
            }
            appliedContour = currentFaceId;
        }
        public IReadOnlyList<FaceBinding> Faces => faces;
        internal IReadOnlyList<Renderer> PermanentRenderers => permanentRenderers;
        public string CurrentFaceId => currentFaceId;
        public string AppearanceKey => appearanceKey;
        public IReadOnlyList<HairColorBinding> HairColors => hairColors;
        public string CurrentHairColorId => currentHairColorId;
        public Texture2D CurrentAtlas => RequireFace(currentFaceId).Atlas;

        public void Configure(FaceBinding[] bindings, string defaultFaceId)
            => Configure(bindings, defaultFaceId, new[] { new HairColorBinding("gray", Color.white),
                new HairColorBinding("brunette", Color.white), new HairColorBinding("blond", Color.white) }, Array.Empty<Renderer>());

        public void Configure(FaceBinding[] bindings, string defaultFaceId, HairColorBinding[] colors, Renderer[] hair,
            Renderer faceRenderer = null, Renderer eyelidSurface = null)
        {
            if (bindings == null || bindings.Length == 0)
                throw new ArgumentException("The default NPC needs authored faces.", nameof(bindings));
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (FaceBinding binding in bindings)
                if (binding == null || string.IsNullOrWhiteSpace(binding.Id) || binding.Atlas == null || !ids.Add(binding.Id))
                    throw new ArgumentException("Faces require unique IDs and authored atlases.", nameof(bindings));
            if (!ids.Contains(defaultFaceId)) throw new ArgumentException("Unknown default face.", nameof(defaultFaceId));
            if (colors == null || colors.Length == 0 || hair == null)
                throw new ArgumentException("Authored hair colors and renderer bindings are required.");
            var hairIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (HairColorBinding color in colors)
            {
                if (color == null || string.IsNullOrWhiteSpace(color.Id) || !hairIds.Add(color.Id))
                    throw new ArgumentException("Hair colors require unique IDs.", nameof(colors));
            }
            if (!hairIds.Contains("gray")) throw new ArgumentException("The initial gray hair color is required.", nameof(colors));
            NpcWardrobe nextWardrobe = GetComponent<NpcWardrobe>();
            if (nextWardrobe == null || !nextWardrobe.IsModular)
                throw new InvalidOperationException("Default NPC appearance requires a modular wardrobe.");
            var permanent = new List<Renderer>();
            foreach (Renderer renderer in GetComponentsInChildren<Renderer>(true))
                if (!nextWardrobe.Owns(renderer)) permanent.Add(renderer);
            if (permanent.Count == 0) throw new InvalidOperationException("Default NPC appearance requires its permanent body.");
            if (faceRenderer != null && !permanent.Contains(faceRenderer))
                throw new ArgumentException("A separate face surface must be part of the permanent body.", nameof(faceRenderer));
            if (Array.Exists(bindings, face => face.HasBlinkTile) &&
                (eyelidSurface == null || !permanent.Contains(eyelidSurface)))
                throw new ArgumentException("Blink tiles require the permanent painted face surface.", nameof(eyelidSurface));
            var uniqueHair = new HashSet<Renderer>();
            foreach (Renderer renderer in hair)
                if (renderer == null || !permanent.Contains(renderer) || !uniqueHair.Add(renderer))
                    throw new ArgumentException("Hair renderers must be unique permanent parts of this body.", nameof(hair));
            wardrobe = nextWardrobe; faces = (FaceBinding[])bindings.Clone();
            permanentRenderers = permanent.ToArray(); separateFaceRenderer = faceRenderer; currentFaceId = defaultFaceId;
            blinkSurface = eyelidSurface; blinkClosed = false; appliedContour = null;
            hairColors = (HairColorBinding[])colors.Clone(); hairRenderers = (Renderer[])hair.Clone();
            currentHairColorId = "gray";
            appearanceKey = null;
            RestoreFace();
        }

        public void ApplyFace(string id)
        {
            RequireFace(id);
            SetEyesClosed(false);
            currentFaceId = id;
            RestoreFace();
        }

        public void SetFace(string id) => ApplyFace(id);

        public void ApplyHairColor(string id)
        {
            RequireHairColor(id);
            currentHairColorId = id;
            RestoreFace();
        }

        /// <summary>Authoring preview mixing; population allocations use ApplySelection.</summary>
        public void Randomize(string stableIdentity)
        {
            var ids = new List<string>();
            foreach (FaceBinding face in faces) ids.Add(face.Id);
            ids.Sort(StringComparer.Ordinal);
            string faceId = ids[DefaultNpcAppearanceSelection.Index(stableIdentity, "face", ids.Count)];
            var hairIds = new List<string>();
            foreach (HairColorBinding hair in hairColors) hairIds.Add(hair.Id);
            hairIds.Sort(StringComparer.Ordinal);
            string hairId = hairIds[DefaultNpcAppearanceSelection.Index(stableIdentity, "hair", hairIds.Count)];
            wardrobe.Randomize(stableIdentity);
            appearanceKey = stableIdentity; currentHairColorId = hairId;
            if (UsesWomanFace)
            {
                womanFeatures = DefaultNpcPopulation.ChooseWomanFeatures(stableIdentity);
                appliedContour = null;
            }
            ApplyFace(faceId);
        }

        public void ApplySelection(string stableIdentity, string faceId, IReadOnlyList<string> itemIds)
            => ApplySelection(stableIdentity, faceId, currentHairColorId, itemIds);

        public void ApplySelection(string stableIdentity, string faceId, string hairColorId, IReadOnlyList<string> itemIds)
            => ApplySelection(stableIdentity, faceId, hairColorId, itemIds, null);

        internal void ApplySelection(string stableIdentity, string faceId, string hairColorId,
            IReadOnlyList<string> itemIds, Vector4? features)
        {
            if (string.IsNullOrWhiteSpace(stableIdentity)) throw new ArgumentException("A stable character ID is required.", nameof(stableIdentity));
            RequireFace(faceId);
            RequireHairColor(hairColorId);
            wardrobe.ApplyItems(itemIds);
            if (UsesWomanFace)
            {
                womanFeatures = features ?? DefaultNpcPopulation.ChooseWomanFeatures(stableIdentity);
                appliedContour = null;
            }
            SetEyesClosed(false);
            appearanceKey = stableIdentity; currentFaceId = faceId; currentHairColorId = hairColorId;
            RestoreFace();
        }

        private FaceBinding RequireFace(string id)
        {
            FaceBinding face = Array.Find(faces, candidate => candidate.Id == id);
            if (face == null || face.Atlas == null) throw new ArgumentException("Unknown default NPC face: " + id, nameof(id));
            return face;
        }

        private HairColorBinding RequireHairColor(string id)
        {
            HairColorBinding color = Array.Find(hairColors, candidate => candidate.Id == id);
            if (color == null) throw new ArgumentException("Unknown default NPC hair color: " + id, nameof(id));
            return color;
        }

        /// <summary>Called after the compatible animation sampler restores its permanent appearance.</summary>
        public void RestoreFace()
        {
            if (string.IsNullOrEmpty(currentFaceId)) return;
            RestoreContour();
            FaceBinding face = RequireFace(currentFaceId);
            Texture2D texture = face.Atlas;
            properties ??= new MaterialPropertyBlock();
            Color hairColor = RequireHairColor(currentHairColorId).Color;
            if (separateFaceRenderer != null)
            {
                if (face.UsesBoyPigments)
                    CityFairChildAssetProvider.SetHeadRow(separateFaceRenderer, face.ChildRow,
                        face.Id.StartsWith(DefaultNpcPopulation.ChurchChoirPrefix, StringComparison.Ordinal));
                Vector4? tile = face.UsesChildTiles ? face.ChildTile : null;
                if (UsesWomanFace)
                {
                    int complexion = 0;
                    if (!string.IsNullOrEmpty(appearanceKey))
                    {
                        complexion = DefaultNpcAppearanceSelection.Index(appearanceKey, "complexion", WomanSkin.Length);
                        hairColor = RestoreWomanTones(hairColor, complexion);
                    }
                    int row = complexion * faces.Length + Array.IndexOf(faces, face);
                    tile = new Vector4(1f, 1f / WomanSkin.Length, 0f, row / (float)texture.height);
                }
                RestoreFaceTexture(separateFaceRenderer, texture, tile);
                if ((face.UsesChildTiles || face.UsesBoyPigments) && blinkClosed)
                    CityFairChildAssetProvider.SetFace(separateFaceRenderer, properties, 2);
                wardrobe.SetHairColor(hairColor);
                return;
            }
            foreach (Renderer renderer in permanentRenderers)
            {
                if (renderer == null) continue;
                RestoreFaceTexture(renderer, texture);
            }
            foreach (Renderer renderer in hairRenderers)
            {
                if (renderer == null) continue;
                renderer.GetPropertyBlock(properties);
                properties.SetColor("_BaseColor", hairColor); properties.SetColor("_Color", hairColor);
                renderer.SetPropertyBlock(properties); properties.Clear();
            }
            wardrobe.SetAtlas(texture);
        }

        internal static readonly Color32[] WomanSkin =
        {
            new(183,154,135,255), new(207,174,153,255), new(196,157,136,255),
            new(171,135,111,255), new(146,108,91,255), new(191,163,141,255)
        };

        private Color RestoreWomanTones(Color hair, int complexion)
        {
            float Tone(string channel) => DefaultNpcAppearanceSelection.Index(appearanceKey, channel, 11) * .1f;
            // Match the skin swatch without tinting the whites of the eyes.
            Color color = WomanSkin[complexion];
            foreach (var part in permanentRenderers)
            {
                if (part == separateFaceRenderer) continue;
                part.GetPropertyBlock(properties);
                properties.SetColor("_BaseColor", color);
                properties.SetColor("_Color", color);
                part.SetPropertyBlock(properties);
                properties.Clear();
            }
            bool fringe = DefaultNpcAppearanceSelection.Index(appearanceKey, "fringe", 3) == 0;
            foreach (var garment in wardrobe.Garments)
            {
                if (garment.Slot != NpcWardrobe.HairStyleSlot || garment.Renderer is not SkinnedMeshRenderer skin) continue;
                int shape = CharacterJointDeformation.FindShape(skin.sharedMesh, "Hair.Fringe");
                if (shape >= 0) skin.SetBlendShapeWeight(shape, fringe ? 100f : 0f);
            }
            Color shade = Color.Lerp(new Color(.74f, .71f, .72f), new Color(1.29f, 1.20f, 1.13f), Tone("hair-value"));
            if (currentHairColorId != "gray")
                shade *= Color.Lerp(new Color(.96f, 1f, 1.08f), new Color(1.12f, .94f, .86f), Tone("hair-warmth"));
            return hair * shade;
        }

        private void RestoreFaceTexture(Renderer renderer, Texture2D texture, Vector4? tile = null)
        {
            renderer.GetPropertyBlock(properties);
            properties.SetTexture("_BaseMap", texture); properties.SetTexture("_MainTex", texture);
            if (renderer == separateFaceRenderer || renderer == blinkSurface)
                properties.SetFloat("_DetailNormalMapScale", -16f);
            if (tile.HasValue)
                properties.SetVector(BaseMapTransform, tile.Value);
            renderer.SetPropertyBlock(properties); properties.Clear();
        }

        // The shared blink collapses the two lid margins. Fade only the
        // individual aperture, preserving eye spacing and both canthi.
        internal void ApplyEyeOpening(SkinnedMeshRenderer skin, float closed)
        {
            if (openingShape >= 0 && skin == blinkSurface)
                skin.SetBlendShapeWeight(openingShape, 100f - closed);
        }

        /// <summary>Sculpted eyelids move without changing material or UV coordinates.</summary>
        internal void SetEyesClosed(bool closed)
        {
            if (closed == blinkClosed || (blinkSurface == null && separateFaceRenderer == null)) return;
            FaceBinding face = RequireFace(currentFaceId);
            if (separateFaceRenderer && (face.UsesChildTiles || face.UsesBoyPigments))
            {
                blinkClosed = closed;
                properties ??= new MaterialPropertyBlock();
                CityFairChildAssetProvider.SetFace(separateFaceRenderer, properties, closed ? 2 : 0);
                return;
            }
            if (lidShape < 0 || !(blinkSurface is SkinnedMeshRenderer skin)) return;
            ApplyEyeOpening(skin, closed ? 100f : 0f);
            skin.SetBlendShapeWeight(lidShape, closed ? 100f : 0f);
            blinkClosed = closed;
        }

        private void OnEnable() { appliedContour = null; RestoreFace(); }
    }
}
