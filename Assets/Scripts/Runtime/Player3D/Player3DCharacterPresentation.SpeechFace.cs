namespace BarPromenade
{
    public sealed partial class Player3DCharacterPresentation : ISpeechFaceActor
    {
        private readonly SpeechFaceAtlasPresenter speechFacePresenter = new SpeechFaceAtlasPresenter();
        private object speechFaceOwner;
        private SpeechFacePose speechFacePose;
        public bool HasSpeechFace => speechFaceOwner != null;
        public SpeechFacePose CurrentSpeechFace => speechFacePose;

        internal bool PrepareSpeechFace() => speechFacePresenter.IsConfigured ||
            registry != null && registry.HasFaceAtlas && speechFacePresenter.Configure(
                registry.FaceAtlas.Renderer, SpeechFaceAtlasResources.HeroPath, true);

        public bool TrySetSpeechFace(object owner, SpeechFacePose pose)
        {
            if (owner == null || !isActiveAndEnabled || registry == null || !registry.HasFaceAtlas ||
                (speechFaceOwner != null && !ReferenceEquals(speechFaceOwner, owner)) ||
                (contextualFaceOwner != null && !ReferenceEquals(contextualFaceOwner, owner))) return false;
            if (!PrepareSpeechFace()) return false;
            speechFaceOwner = owner; speechFacePose = pose;
            return ApplySpeechFacePose();
        }

        private bool ApplySpeechFacePose()
        {
            if (!speechFacePresenter.Apply(speechFacePose, IsMouthSoiledVisible, corruptionAppearance?.SpeechTexture))
                return false;
            faceDeformation?.Apply(speechFacePose);
            return true;
        }

        internal void ShapeChoiceFace(object owner, float lids, float breath, float reach,
            float tension, float alarm, float tremor)
        {
            if (ReferenceEquals(speechFaceOwner, owner))
                faceDeformation?.ShapeChoice(lids, breath, reach, tension, alarm, tremor);
        }

        public void ReleaseSpeechFace(object owner)
        {
            if (owner == null || !ReferenceEquals(speechFaceOwner, owner)) return;
            ClearSpeechFace();
            ReapplyFacialPose();
        }

        private void ClearSpeechFace()
        {
            speechFaceOwner = null; speechFacePose = default;
            speechFacePresenter.Clear();
        }
    }
}
