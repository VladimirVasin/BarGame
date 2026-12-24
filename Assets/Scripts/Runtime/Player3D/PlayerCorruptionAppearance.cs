using System;
using System.Collections.Generic;
using UnityEngine;

namespace BarPromenade
{
    /// <summary>Seven authored appearances on the same rig. Passive copies never advance session state.</summary>
    [DisallowMultipleComponent]
    public sealed class PlayerCorruptionAppearance : MonoBehaviour
    {
        public const string ShapeName = "HeroCorruption";
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
        private static readonly int MainTexId = Shader.PropertyToID("_MainTex");
        private static readonly Texture2D[,] textures = new Texture2D[7, 4];
        private static readonly bool[,] resolved = new bool[7, 4];
        private static readonly string[] textureNames = { "Face", "BareSkin", "Dialogue", "Clothing" };
        private readonly List<Surface> surfaces = new List<Surface>();
        private MaterialPropertyBlock properties;
        private Player3DAssetRegistry registry;
        private Texture2D originalBare;
        private Texture2D originalClothing;
        private PlayerHair hair;
        private static readonly int SoilSwitch = Shader.PropertyToID("_DetailAlbedoMapScale");
        private static readonly int SoilContact = Shader.PropertyToID("_DetailAlbedoMap_ST");
        private Vector2Int appliedSoil;
        private Renderer jacket;
        private int spillStep;

        private void LateUpdate()
        {
            if (jacket == null) return;
            int step = Mathf.RoundToInt(GameSessionState.JacketSpill * 64);
            if (step == spillStep) return;
            jacket.GetPropertyBlock(properties);
            ApplyJacketContact(step);
            jacket.SetPropertyBlock(properties);
        }

        // Only the jacket body has two atlas cells. Preserve both street contacts
        // when the spilled drink dries, including on a passive mirror copy.
        private void ApplyJacketContact(int step)
        {
            spillStep = step;
            bool clean = step == 0 && appliedSoil == Vector2Int.zero;
            properties.SetFloat(SoilSwitch, clean ? 1f : -32f);
            properties.SetVector(SoilContact, clean ? new Vector4(1, 1, 0, 0) :
                new Vector4(SoilCoverage(appliedSoil.x, .69f), SoilCoverage(appliedSoil.y, .69f), step / 64f, 2));
        }

        private void OnEnable()
        {
            GameSessionState.StreetSoilingChanged += RefreshPalette;
            if (appliedSoil != GameSessionState.StreetSoiling) RefreshPalette();
        }

        private void OnDisable() => GameSessionState.StreetSoilingChanged -= RefreshPalette;

        private sealed class Surface
        {
            public Renderer Renderer;
            public SkinnedMeshRenderer Skin;
            public int Shape, ContactSide;
            public bool Face;
            public float ContactCells;
            public int HairShort, HairLong;
            public Color Original;
            public bool BareAtlas, FlatSkin, Clothing, ClothingAtlas;
        }

        public int AppliedLevel { get; private set; } = 1;
        public float Severity => HeroCorruptionRules.Severity(AppliedLevel);
        public int DeformedSurfaceCount { get; private set; }
        internal Texture2D FaceTexture => AppliedLevel > 1 ? ResolveTexture(0) : null;
        internal Texture2D SpeechTexture => AppliedLevel > 1 ? ResolveTexture(2) : null;
        internal Texture2D BareSkinTexture => AppliedLevel > 1 ? ResolveTexture(1) ?? originalBare : originalBare;

        /// <summary>One registry-bound pass at construction; no hierarchy searches in presentation updates.</summary>
        public static PlayerCorruptionAppearance Ensure(Player3DAssetRegistry source)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));
            PlayerCorruptionAppearance owner = source.GetComponent<PlayerCorruptionAppearance>();
            if (owner == null) owner = source.gameObject.AddComponent<PlayerCorruptionAppearance>();
            if (owner.registry != source) owner.Initialize(source);
            return owner;
        }

        private void Initialize(Player3DAssetRegistry source)
        {
            registry = source;
            properties ??= new MaterialPropertyBlock();
            originalBare = Player3DBathingAppearance.BareSkinAtlas;
            hair = source.GetComponent<PlayerHair>();
            surfaces.Clear();
            jacket = null;
            DeformedSurfaceCount = 0;
            foreach (Player3DMeshBinding binding in source.MeshBindings)
            {
                if (binding?.Renderer == null) continue;
                Renderer renderer = binding.Renderer;
                if (binding.MeshName == "CLO_JacketBody") jacket = renderer;
                var skin = renderer as SkinnedMeshRenderer;
                int shape = skin != null ? CharacterJointDeformation.FindShape(skin.sharedMesh, ShapeName) : -1;
                properties.Clear();
                renderer.GetPropertyBlock(properties);
                bool bare = originalBare != null && properties.GetTexture(BaseMapId) == originalBare;
                bool clothingAtlas = binding.PaletteMaterialName == "MAT_JacketAtlas" ||
                    binding.PaletteMaterialName == "MAT_JeansAtlas";
                // Opt only this hero's surfaces into the rain film, leaving
                // palette, expression UV, street soil and wardrobe maps intact.
                float finish = binding.PaletteMaterialName switch
                {
                    "MAT_Hair" => -13f,
                    "MAT_FaceAtlas" => -14f,
                    "MAT_Skin" or "MAT_SkinShadow" => -15f,
                    _ when binding.MeshName.StartsWith("CLO_Boot", StringComparison.Ordinal) => -12f,
                    _ when clothingAtlas || binding.Role == "clothing" => -11f,
                    _ => 0f
                };
                if (finish != 0f)
                {
                    properties.SetFloat("_DetailNormalMapScale", finish);
                    renderer.SetPropertyBlock(properties);
                }
                if (clothingAtlas && originalClothing == null)
                    originalClothing = renderer.sharedMaterial != null ? renderer.sharedMaterial.mainTexture as Texture2D : null;
                surfaces.Add(new Surface
                {
                    Renderer = renderer, Skin = skin, Shape = shape,
                    Face = binding.PaletteMaterialName == "MAT_FaceAtlas",
                    ContactSide = binding.MeshName.EndsWith(".L", StringComparison.Ordinal) ? -1 :
                        binding.MeshName.EndsWith(".R", StringComparison.Ordinal) ? 1 : 0,
                    ContactCells = clothingAtlas ? (binding.MeshName == "CLO_JacketBody" ? 2 : 4) : 1,
                    HairShort = skin != null ? CharacterJointDeformation.FindShape(skin.sharedMesh, "HeroHairShort") : -1,
                    HairLong = skin != null ? CharacterJointDeformation.FindShape(skin.sharedMesh, "HeroHairLong") : -1,
                    Original = bare ? Color.white : binding.BaseColor, BareAtlas = bare,
                    FlatSkin = !bare && binding.PaletteMaterialName != null &&
                        binding.PaletteMaterialName.StartsWith("MAT_Skin", StringComparison.Ordinal),
                    Clothing = binding.Role == "clothing", ClothingAtlas = clothingAtlas
                });
                if (shape >= 0) DeformedSurfaceCount++;
            }
            ApplyLevel(AppliedLevel);
        }

        /// <summary>Explicit preview may reverse; normal progression is owned by the session.</summary>
        public void ApplyLevel(int level)
        {
            if (level < HeroCorruptionRules.FirstLevel || level > HeroCorruptionRules.LastLevel)
                throw new ArgumentOutOfRangeException(nameof(level));
            AppliedLevel = level;
            float weight = Severity * 100f;
            foreach (Surface surface in surfaces)
            {
                if (surface.Skin == null) continue;
                if (surface.Shape >= 0) surface.Skin.SetBlendShapeWeight(surface.Shape, weight);
                if (surface.HairShort >= 0) surface.Skin.SetBlendShapeWeight(surface.HairShort,
                    HeroCorruptionRules.ShortHairWeight(level) * 100f);
                if (surface.HairLong >= 0) surface.Skin.SetBlendShapeWeight(surface.HairLong,
                    HeroCorruptionRules.LongHairWeight(level) * 100f);
            }
            hair?.ApplyCorruptionLevel(level);
            RefreshPalette();
        }

        /// <summary>Reapplies after wardrobe/bathing palette restoration, preserving expressions and UV selection.</summary>
        internal void RefreshPalette()
        {
            if (registry == null) return;
            bool clearSoil = appliedSoil != Vector2Int.zero;
            appliedSoil = GameSessionState.StreetSoiling;
            float amount = Severity;
            Texture2D bare = BareSkinTexture;
            Texture2D clothing = AppliedLevel == 1 ? originalClothing : ResolveTexture(3) ?? originalClothing;
            var wardrobe = registry.GetComponent<PlayerWardrobe>();
            foreach (Surface surface in surfaces)
            {
                if (surface.Renderer == null || !(surface.BareAtlas || surface.FlatSkin || surface.Clothing || surface.Face)) continue;
                properties.Clear();
                surface.Renderer.GetPropertyBlock(properties);
                if (surface.Renderer == jacket)
                    ApplyJacketContact(Mathf.RoundToInt(GameSessionState.JacketSpill * 64));
                else if (clearSoil || appliedSoil != Vector2Int.zero)
                {
                    properties.SetFloat(SoilSwitch, appliedSoil == Vector2Int.zero ? 1f : -32f);
                    float coverageLeft = surface.ContactSide == 0 ? .69f : surface.ContactSide < 0 ? .98f : .28f;
                    float coverageRight = surface.ContactSide == 0 ? .69f : surface.ContactSide > 0 ? .98f : .28f;
                    properties.SetVector(SoilContact, appliedSoil == Vector2Int.zero ? new Vector4(1, 1, 0, 0) :
                        new Vector4(SoilCoverage(appliedSoil.x, coverageLeft), SoilCoverage(appliedSoil.y, coverageRight),
                            0f, surface.Face ? 0 : surface.ContactCells));
                }
                if (surface.Face)
                {
                    surface.Renderer.SetPropertyBlock(properties);
                    continue;
                }
                Color multiplier = surface.FlatSkin
                    ? Color.Lerp(Color.white, new Color(.80f, .91f, .82f), amount).linear
                    : surface.Clothing && !surface.ClothingAtlas
                        ? Color.Lerp(Color.white, new Color(.78f, .77f, .67f), amount) : Color.white;
                Color tint = surface.Original * multiplier;
                if (!surface.ClothingAtlas && wardrobe && wardrobe.InSneakers &&
                    wardrobe.GarmentAtlas(surface.Renderer,null)) tint = multiplier;
                tint.a = surface.Original.a;
                properties.SetColor(BaseColorId, tint);
                properties.SetColor(ColorId, tint);
                if (surface.BareAtlas && bare != null)
                {
                    properties.SetTexture(BaseMapId, bare);
                    properties.SetTexture(MainTexId, bare);
                }
                if (surface.ClothingAtlas && clothing != null)
                {
                    var texture = wardrobe ? wardrobe.GarmentAtlas(surface.Renderer,clothing) : clothing;
                    properties.SetTexture(BaseMapId, texture);
                    properties.SetTexture(MainTexId, texture);
                }
                surface.Renderer.SetPropertyBlock(properties);
            }
        }

        private static float SoilCoverage(int deposit, float coverage) =>
            deposit == 0 ? 0f : deposit == 2 ? -coverage : coverage;

        private Texture2D ResolveTexture(int kind)
        {
            int stage = AppliedLevel - 1;
            if (!resolved[stage, kind])
            {
                resolved[stage, kind] = true;
                textures[stage, kind] = Resources.Load<Texture2D>(
                    "Player/Corruption/" + textureNames[kind] + AppliedLevel);
            }
            return textures[stage, kind];
        }

        public void CopyAppearanceTo(PlayerCorruptionAppearance target)
        {
            if (target != null && target.AppliedLevel != AppliedLevel) target.ApplyLevel(AppliedLevel);
        }
    }
}
