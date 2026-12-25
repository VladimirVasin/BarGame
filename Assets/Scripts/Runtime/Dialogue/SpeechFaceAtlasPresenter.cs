using UnityEngine;

namespace BarPromenade
{
    /// <summary>A conversation leases the face; the actor retains its ordinary presentation.</summary>
    public interface ISpeechFaceActor
    {
        bool TrySetSpeechFace(object owner, SpeechFacePose pose);
        void ReleaseSpeechFace(object owner);
    }

    public static class SpeechFaceAtlasResources
    {
        public const string HeroPath = "Dialogue/Faces/HeroDialogueFace";
        public const int CellSize = 64, Columns = 8, SoiledOffset = 32;
    }

    /// <summary>Speech drives the same pose on sculpted faces and illustrated expression tiles.</summary>
    internal sealed class SpeechFaceAtlasPresenter
    {
        private static readonly int BaseMap = Shader.PropertyToID("_BaseMap");
        private static readonly int BaseMapST = Shader.PropertyToID("_BaseMap_ST");
        private static readonly int MainTex = Shader.PropertyToID("_MainTex");
        private static readonly int MainTexST = Shader.PropertyToID("_MainTex_ST");
        private MaterialPropertyBlock properties;
        private Renderer renderer;
        private Texture2D texture;
        private int rows;
        private bool hero;
        private Rect sourceUv;
        private Sculpt sculpt;
        public bool IsConfigured => renderer != null && (texture != null || sculpt != null);

        internal bool ConfigureSculpt(Renderer target)
        {
            Clear();
            if (!(target is SkinnedMeshRenderer skin) || !Sculpt.HasVolumes(skin)) return false;
            renderer = target;
            sculpt = new Sculpt(skin);
            rows = 4;
            return true;
        }

        internal void ReleaseWorker()
        {
            if (renderer) sculpt?.Apply(0);
        }

        public bool Configure(Renderer target, string resourcePath, bool hasSoiledFaces, Rect? sourceRegion = null)
        {
            sourceUv = sourceRegion ?? new Rect(0, 0, 1, 1);
            renderer = target;
            hero = resourcePath == SpeechFaceAtlasResources.HeroPath;
            sculpt = null;
            texture = Resources.Load<Texture2D>(resourcePath);
            rows = hasSoiledFaces ? 8 : 4;
            if (renderer != null && texture != null && texture.width == 512 && texture.height == rows * 64)
                return true;
            renderer = null; texture = null;
            return false;
        }

        public bool Apply(SpeechFacePose pose, bool soiled = false, Texture2D textureOverride = null)
            => ApplyCell(pose.AtlasCell + (soiled && rows == 8 ? SpeechFaceAtlasResources.SoiledOffset : 0), textureOverride);

        /// <summary>Optional authored quiet expressions use spare cells in the same atlas.</summary>
        public bool ApplyCell(int cell, Texture2D textureOverride = null)
        {
            if (!IsConfigured || cell < 0 || cell >= rows * 8) return false;
            if (sculpt != null)
            {
                sculpt.Apply(cell);
                return true;
            }
            properties ??= new MaterialPropertyBlock();
            // Authoring counts rows from the image top; Unity counts from the bottom.
            Vector4 transform = new Vector4(1f / 8f, 1f / rows,
                (cell % 8) / 8f, (rows - 1 - cell / 8) / (float)rows);
            // Some actors map their face into one tile on a wardrobe atlas.
            transform.x /= sourceUv.width;
            transform.y /= sourceUv.height;
            transform.z -= sourceUv.x * transform.x;
            transform.w -= sourceUv.y * transform.y;
            renderer.GetPropertyBlock(properties);
            // A dialogue can take over mid-blink. Never sample a neighbouring speech tile.
            if (hero && Mathf.Abs(properties.GetFloat("_DetailNormalMapScale") + 15f) < .5f)
                properties.SetFloat("_DetailNormalMapScale", -15f);
            Texture2D selected = textureOverride != null ? textureOverride : texture;
            properties.SetTexture(BaseMap, selected); properties.SetTexture(MainTex, selected);
            properties.SetVector(BaseMapST, transform); properties.SetVector(MainTexST, transform);
            renderer.SetPropertyBlock(properties);
            properties.Clear();
            return true;
        }

        public void Clear() { renderer = null; texture = null; sculpt = null; properties?.Clear(); }

        internal sealed class Sculpt
        {
            private readonly SkinnedMeshRenderer skin;
            private readonly DefaultNpcAppearance eyeOwner;
            private readonly int blink, open, round, wide, teeth, raise, frown, smirkShape, grinShape;

            internal static bool HasVolumes(SkinnedMeshRenderer skin) =>
                CharacterJointDeformation.FindShape(skin.sharedMesh, "Face.Blink") >= 0;

            internal Sculpt(SkinnedMeshRenderer skin)
            {
                this.skin = skin;
                int Index(string key) => CharacterJointDeformation.FindShape(skin.sharedMesh, key);
                blink = Index("Face.Blink");
                if (Index(DefaultNpcAppearance.CantShape) >= 0)
                    eyeOwner = skin.GetComponentInParent<DefaultNpcAppearance>();
                open = Index("Face.Open");
                round = Index("Face.Round");
                wide = Index("Face.Wide");
                teeth = Index("Face.Teeth");
                raise = Index("Face.Raise");
                frown = Index("Face.Frown");
                smirkShape = Index("Face.Smirk");
                grinShape = Index("Face.Grin");
            }

            private void Set(int index, float weight)
            {
                if (index >= 0 && skin.GetBlendShapeWeight(index) != weight)
                    skin.SetBlendShapeWeight(index, weight);
            }

            internal void Apply(int cell)
            {
                bool smirk = cell == CanneryReceiverPresentation.SmirkCell;
                bool grin = cell == CanneryReceiverPresentation.GrinCell;
                var expression = (SpeechFaceExpression)(cell / SpeechFaceAnimation.MouthCount);
                var mouth = (SpeechMouthPose)(cell % SpeechFaceAnimation.MouthCount);
                float closed = expression switch
                {
                    SpeechFaceExpression.HalfBlink => 50f,
                    SpeechFaceExpression.Blink => 100f,
                    SpeechFaceExpression.Skeptical => 24f,
                    _ => 0f
                };
                if (eyeOwner) eyeOwner.ApplyEyeOpening(skin, closed);
                Set(blink, closed);
                Set(smirkShape, smirk ? 100f : 0f);
                Set(grinShape, grin ? 100f : 0f);
                Set(raise, expression == SpeechFaceExpression.Emphasis ? 85f : grin ? 35f : 0f);
                Set(frown, expression == SpeechFaceExpression.Skeptical ? 100f : 0f);
                Set(open, mouth == SpeechMouthPose.Open ? 94f : mouth == SpeechMouthPose.Narrow && !grin ? 28f : 0f);
                Set(round, mouth == SpeechMouthPose.Round ? 100f : 0f);
                Set(wide, mouth == SpeechMouthPose.Wide ? 100f : 0f);
                Set(teeth, mouth == SpeechMouthPose.Teeth ? 100f : 0f);
            }
        }
    }
}
