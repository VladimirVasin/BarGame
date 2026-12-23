using System;
using UnityEngine;

namespace BarPromenade
{
    // Both counters use the worker's own wardrobe atlas and the hero's standing dialogue clips.
    internal sealed class CounterDialogue : ISpeechFaceActor
    {
        internal DialogueSessionController Session { get; }
        private readonly DialogueParticipant seller;
        internal NpcSpeaker SellerSpeech => seller.Speech;
        private readonly SpeechFaceAtlasPresenter facePresenter = new();
        private readonly MaterialPropertyBlock ordinaryFace = new();
        private readonly Renderer face;
        private object faceOwner;

        internal CounterDialogue(Component host, VillageResidentPresentation actor, string characterId)
        {
            face = CityPedestrianHandProps.FindSocket(actor.ModelRoot, "GEO_FaceSurface").GetComponent<Renderer>();
            face.GetPropertyBlock(ordinaryFace);
            string atlas = actor.GetComponent<DefaultNpcAppearance>().CurrentAtlas.name;
            if (!facePresenter.Configure(face, "Dialogue/Faces/Workers/" + atlas, false,
                    new Rect(.75f, 0, .25f, .25f)))
                throw new InvalidOperationException("Missing counter speech face for " + atlas);
            Session = host.gameObject.AddComponent<DialogueSessionController>();
            seller = new DialogueParticipant(new NpcSpeaker(host, actor.Head, characterId, NpcEarshotProfile.Conversation),
                actor.transform, this, SpeechFaceProfile.Foreman);
        }

        internal bool Begin(DialogueGraph graph, PlayerInteractor player, Vector3 ground, Quaternion facing,
            bool partitioned = false, Action<DialogueNode> onLineCompleted = null)
        {
            if (!Physics.Raycast(ground + Vector3.up * .4f, Vector3.down, out var hit, .85f, ~0,
                    QueryTriggerInteraction.Ignore) || hit.normal.y < .8f) return false;
            ground.y = hit.point.y;
            Vector3 root = ground + Vector3.up * PlayerFactory.GroundedRootOffset;
            var entry = new PlayerAnimatedInteractionPose(root + facing * PlayerDialogueActions.EntryGroundOffset,
                facing, ground + facing * PlayerDialogueActions.EntryPelvisFromGround);
            var exit = new PlayerAnimatedInteractionPose(root + facing * PlayerDialogueActions.ExitGroundOffset,
                facing, ground + facing * PlayerDialogueActions.ExitPelvisFromGround);
            var staging = new DialogueStagingPlan(entry, ground + facing * PlayerDialogueActions.ActionPelvisFromGround, exit, partitioned);
            return Session.Begin(graph, staging, seller, player, null, null, onLineCompleted);
        }

        public bool TrySetSpeechFace(object owner, SpeechFacePose pose)
        {
            if (!face) return false;
            if (faceOwner != null && !ReferenceEquals(owner, faceOwner)) return false;
            faceOwner = owner;
            return facePresenter.Apply(pose);
        }

        public void ReleaseSpeechFace(object owner)
        {
            if (!ReferenceEquals(owner, faceOwner)) return;
            if (face != null) face.SetPropertyBlock(ordinaryFace);
            faceOwner = null;
        }
    }
}
