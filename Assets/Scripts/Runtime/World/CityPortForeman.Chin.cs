using System;
using UnityEngine;

namespace BarPromenade
{
    public sealed partial class CityPortForeman
    {
        private static readonly string[] ChinShapeNames =
            { "ChinDrop", "ChinLift", "ChinLeft", "ChinRight", "ChinForward", "ChinBack" };
        private readonly ForemanChinDynamics chinDynamics = new ForemanChinDynamics();
        private SkinnedMeshRenderer chinRenderer;
        private readonly int[] chinShapes = new int[ChinShapeNames.Length];
        private Quaternion chinHeadReference = Quaternion.identity;
        private double chinReferenceSeconds = double.NaN;

        /// <summary>Normalized left/down/forward displacement, separate from the rigid head pose.</summary>
        public Vector3 ChinDisplacement
        {
            get
            {
                ForemanChinDisplacement value = chinDynamics.Current;
                return new Vector3((float)value.X, (float)value.Y, (float)value.Z);
            }
        }
        public bool ChinMotionActive => chinDynamics.IsMoving;

        private void InitializeChin()
        {
            chinRenderer = CityPedestrianHandProps.FindSocket(modelRoot, "GEO_FaceSurface")
                .GetComponent<SkinnedMeshRenderer>();
            if (chinRenderer == null || chinRenderer.sharedMesh == null)
                throw new InvalidOperationException("Foreman requires a continuous skinned face.");
            for (int i = 0; i < ChinShapeNames.Length; i++)
            {
                chinShapes[i] = CharacterJointDeformation.FindShape(chinRenderer.sharedMesh, ChinShapeNames[i]);
                if (chinShapes[i] < 0)
                    throw new InvalidOperationException("Foreman face lacks " + ChinShapeNames[i]);
            }
            ResetChin();
        }

        private void UpdateChin(double lifeSeconds)
        {
            if (Head == null || chinRenderer == null ||
                double.IsNaN(lifeSeconds) || double.IsInfinity(lifeSeconds) || lifeSeconds == chinReferenceSeconds) return;
            Quaternion currentHead = Quaternion.Inverse(transform.rotation) * Head.rotation;
            double step = lifeSeconds - chinReferenceSeconds;
            if (double.IsNaN(chinReferenceSeconds) || step < 0d || step > ForemanChinDynamics.MaximumStepSeconds)
                chinHeadReference = currentHead;
            chinReferenceSeconds = lifeSeconds;
            // The imported bone's rest axes need not face forward and may sit at an Euler
            // singularity. Remove that orientation first; the remaining small turn is measured
            // in actor axes. Initial sampling and seeks rebase without a false head impulse.
            Vector3 headAngles = (currentHead * Quaternion.Inverse(chinHeadReference)).eulerAngles;
            // A carrot bite can change the mouth pose but cannot energize this speech motion.
            // After ownership ends the physical velocity remains, then naturally settles.
            chinDynamics.Advance(lifeSeconds, CurrentSpeechFace.Mouth, speechFaceOwner != null || IsSpeaking,
                headAngles.x, headAngles.y);
            ApplyChinWeights();
        }

        private void ResetChin()
        {
            chinDynamics.Reset();
            chinHeadReference = Quaternion.identity;
            chinReferenceSeconds = double.NaN;
            ApplyChinWeights();
        }

        private void ApplyChinWeights()
        {
            if (chinRenderer == null) return;
            ForemanChinDisplacement displacement = chinDynamics.Current;
            Set(0, displacement.Y); Set(1, -displacement.Y);
            Set(2, displacement.X); Set(3, -displacement.X);
            Set(4, displacement.Z); Set(5, -displacement.Z);
            void Set(int shape, double amount) => chinRenderer.SetBlendShapeWeight(chinShapes[shape],
                Mathf.Clamp01((float)amount) * 100f);
        }
    }
}
