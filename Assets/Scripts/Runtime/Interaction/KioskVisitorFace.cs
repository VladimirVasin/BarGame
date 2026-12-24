using UnityEngine;

namespace BarPromenade
{
    /// <summary>Uses the same facial poses as the kiosk seller.</summary>
    internal sealed class KioskVisitorFace : ISpeechFaceActor
    {
        private readonly Renderer face;
        private readonly SpeechFaceAtlasPresenter presenter = new();
        private object owner;

        internal KioskVisitorFace(VillageResidentPresentation actor)
        {
            face = CityPedestrianHandProps.FindSocket(actor.ModelRoot, "GEO_FaceSurface").GetComponent<Renderer>();
        }

        public bool TrySetSpeechFace(object requester, SpeechFacePose pose)
        {
            if (!face || owner != null && !ReferenceEquals(owner, requester)) return false;
            if (owner == null)
            {
                if (!presenter.IsConfigured && !presenter.ConfigureSculpt(face)) return false;
                owner = requester;
            }
            return presenter.Apply(pose);
        }

        public void ReleaseSpeechFace(object requester)
        {
            if (!ReferenceEquals(owner, requester)) return;
            presenter.ReleaseWorker();
            owner = null;
        }
    }
}
