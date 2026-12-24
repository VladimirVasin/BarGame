using System;
using UnityEngine;

namespace BarPromenade
{
    /// <summary>Authored duty body and face; the precinct owns time, movement and dialogue.</summary>
    [DisallowMultipleComponent]
    public sealed class EastGuardActor : MonoBehaviour, ISpeechFaceActor
    {
        [SerializeField] private int index;
        [SerializeField] private VillageResidentPresentation motion;
        [SerializeField] private Renderer faceRenderer;
        [SerializeField] private NpcWardrobe wardrobe;
        [SerializeField] private Transform carrySocket, rifleRoot;
        [SerializeField] private float height, groundOffset;
        private readonly SpeechFaceAtlasPresenter face = new SpeechFaceAtlasPresenter();
        private SkinnedMeshRenderer skin;
        private int glanceShape, warmthShape;
        private float glance, warmth;
        private object speechOwner;
        private SpeechFacePose leasedPose;
        private double lastSeconds;
        public int Index => index;
        public VillageResidentPresentation Motion => motion;
        public Renderer FaceRenderer => faceRenderer;
        public NpcWardrobe Wardrobe => wardrobe;
        public Transform CarrySocket => carrySocket;
        public Transform RifleRoot => rifleRoot;
        public float Height => height;
        public float GroundOffset => groundOffset;
        public SpeechFacePose CurrentSpeechFace { get; private set; }
        public bool IsFaceReady => face.IsConfigured;
        public SpeechFaceProfile FaceProfile => index == 0 ? SpeechFaceProfile.EastGuardSenior : SpeechFaceProfile.EastGuardJunior;

        public void Configure(int guardIndex, VillageResidentPresentation body, Renderer sculptedFace,
            Transform socket, Transform rifle, float authoredHeight, float authoredGroundOffset)
        {
            if (guardIndex < 0 || guardIndex > 1) throw new ArgumentOutOfRangeException(nameof(guardIndex));
            index = guardIndex; motion = body; faceRenderer = sculptedFace;
            wardrobe = GetComponent<NpcWardrobe>(); carrySocket = socket; rifleRoot = rifle;
            height = authoredHeight; groundOffset = authoredGroundOffset;
            Initialize();
        }

        public void Initialize()
        {
            if (motion == null || faceRenderer == null || wardrobe == null || carrySocket == null || rifleRoot == null ||
                !face.ConfigureSculpt(faceRenderer))
                throw new InvalidOperationException("East guard requires his own rig, outfit, slung rifle and sculpted face.");
            skin = (SkinnedMeshRenderer)faceRenderer;
            glanceShape = CharacterJointDeformation.FindShape(skin.sharedMesh, "Face.Glance");
            warmthShape = CharacterJointDeformation.FindShape(skin.sharedMesh, "Face.Warmth");
            if (glanceShape < 0 || warmthShape < 0)
                throw new InvalidOperationException("Missing east post glance or warmth shape.");
            SculptSwatches.Apply(faceRenderer, index == 0 ? SculptSwatches.Design.Senior : SculptSwatches.Design.Junior);
            ApplyFaceAt(lastSeconds);
        }

        public void ApplyAt(double seconds, float speed, float gaitCycles,
            Vector3? lookAt = null, NpcSpeechBubbleView bubbles = null, float listeningWeight = 0f)
        {
            if (speed <= .01f)
                motion.ApplyIdleVariation((float)seconds, true, listeningWeight, lookAt);
            else
                motion.ApplyLocomotion(speed, false, gaitCycles * motion.ClipLength(VillageResidentAction.Walk), lookAt);
            ApplyFaceAt(seconds, bubbles);
        }

        public void ApplyFaceAt(double seconds, NpcSpeechBubbleView bubbles = null)
        {
            if (!face.IsConfigured) return;
            lastSeconds = seconds;
            SpeechFacePose pose = speechOwner != null ? leasedPose :
                bubbles != null && bubbles.TryGetSpeechFaceSample(motion, out SpeechFaceSample sample)
                    ? SpeechFaceAnimation.Resolve(sample, FaceProfile, seconds)
                    : SpeechFaceAnimation.ResolveListening(FaceProfile, seconds);
            if (face.Apply(pose)) CurrentSpeechFace = pose;
            // Speech owns the mouth and eyelids. Never tug the eyelids sideways
            // when shut or superimpose a smile on a line directed at the player.
            float eyes = pose.Expression == SpeechFaceExpression.Blink ? 0f :
                pose.Expression == SpeechFaceExpression.HalfBlink ? .5f : 1f;
            SetShape(glanceShape, speechOwner == null ? glance * eyes : 0f);
            SetShape(warmthShape, speechOwner == null && pose.Mouth == SpeechMouthPose.Closed ? warmth : 0f);
        }

        internal void AttendToPartner(float eyeWeight, float expressionWeight, float dt)
        {
            glance = Mathf.MoveTowards(glance, eyeWeight, dt * 10f);
            warmth = Mathf.MoveTowards(warmth, expressionWeight, dt * (expressionWeight > warmth ? 2.4f : 5f));
        }

        private void SetShape(int shape, float amount)
        {
            float weight = amount * 100f;
            if (skin.GetBlendShapeWeight(shape) != weight)
                skin.SetBlendShapeWeight(shape, weight);
        }

        public bool TrySetSpeechFace(object owner, SpeechFacePose pose)
        {
            if (owner == null || !isActiveAndEnabled || !face.IsConfigured ||
                speechOwner != null && !ReferenceEquals(owner, speechOwner)) return false;
            speechOwner = owner; leasedPose = pose; ApplyFaceAt(lastSeconds); return true;
        }

        public void ReleaseSpeechFace(object owner)
        {
            if (owner == null || !ReferenceEquals(owner, speechOwner)) return;
            speechOwner = null; ApplyFaceAt(lastSeconds);
        }

        private void OnEnable()
        {
            if (motion != null && faceRenderer != null) Initialize();
            if (Application.isPlaying) NpcFootstepSources.Register(transform);
        }
        private void OnDisable()
        {
            speechOwner = null; glance = warmth = 0f; face.Clear();
            if (Application.isPlaying) NpcFootstepSources.Unregister(transform);
        }
    }
}
