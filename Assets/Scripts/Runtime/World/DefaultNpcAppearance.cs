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
                if (separateFaceRenderer || !blinkSurface) continue;
                void Set(string name, float value)
                {
                    int index = CharacterJointDeformation.FindShape(skin.sharedMesh, name);
                    if (index >= 0) skin.SetBlendShapeWeight(index, value);
                }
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
            ApplyFace(faceId);
        }

        public void ApplySelection(string stableIdentity, string faceId, IReadOnlyList<string> itemIds)
            => ApplySelection(stableIdentity, faceId, currentHairColorId, itemIds);

        public void ApplySelection(string stableIdentity, string faceId, string hairColorId, IReadOnlyList<string> itemIds)
        {
            if (string.IsNullOrWhiteSpace(stableIdentity)) throw new ArgumentException("A stable character ID is required.", nameof(stableIdentity));
            RequireFace(faceId);
            RequireHairColor(hairColorId);
            wardrobe.ApplyItems(itemIds);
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
                RestoreFaceTexture(separateFaceRenderer, texture, face.UsesChildTiles ? face.ChildTile : null);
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

        /// <summary>Male eyelids move without changing material or UV coordinates.</summary>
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
            skin.SetBlendShapeWeight(lidShape, closed ? 100f : 0f);
            blinkClosed = closed;
        }

        private void OnEnable() { appliedContour = null; RestoreFace(); }
    }
}
