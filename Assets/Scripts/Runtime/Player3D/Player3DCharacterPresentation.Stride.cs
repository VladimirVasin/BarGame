using System;
using UnityEngine;

namespace BarPromenade
{
    public sealed partial class Player3DCharacterPresentation
    {
        internal event Action<bool> OrdinaryFootContact;
        private Player3DLocomotionState contactMode;
        private float contactPhase;
        private bool contactReady;
        private float landingTime, landingStrength;

        internal void Land(float downwardSpeed)
        {
            if (downwardSpeed < 3.5f || IsClipActive || interactionHandoffLocked || ragdollPoseActive) return;
            landingStrength = Mathf.InverseLerp(3.5f, 10f, downwardSpeed);
            landingTime = 0f;
        }

        private void SampleSupport(float deltaTime)
        {
            if (StreetActive)
            {
                SampleStreetSupport(deltaTime);
                return;
            }
            var mode = CurrentLocomotionState;
            float phase;
            switch (mode)
            {
                case Player3DLocomotionState.Walk:
                case Player3DLocomotionState.Run:
                    mode = Player3DLocomotionState.Walk;
                    phase = NormalizedGaitCycle(walkPlayable, walkBinding);
                    break;
                case Player3DLocomotionState.WalkBack:
                    phase = Mathf.Repeat(NormalizedGaitCycle(walkBackPlayable, walkBackBinding) + .5f, 1f);
                    break;
                case Player3DLocomotionState.StrafeLeft:
                    phase = Mathf.Repeat(NormalizedGaitCycle(strafeLeftPlayable, strafeLeftBinding) + .5f, 1f);
                    break;
                case Player3DLocomotionState.StrafeRight:
                    phase = NormalizedGaitCycle(strafeRightPlayable, strafeRightBinding);
                    break;
                case Player3DLocomotionState.TurnLeft:
                    phase = NormalizedGaitCycle(turnLeftPlayable, turnLeftBinding);
                    break;
                case Player3DLocomotionState.TurnRight:
                    phase = NormalizedGaitCycle(turnRightPlayable, turnRightBinding);
                    break;
                default:
                    ResetSupportPhase();
                    return;
            }
            if (deltaTime <= 0f) return;
            bool changed = mode != contactMode;
            contactReady = !changed && (phase < .5f) != (contactPhase < .5f) &&
                Mathf.Repeat(phase - contactPhase, 1f) < .5f && locomotionBlend > .10f && planarSpeed > .12f;
            contactMode = mode;
            contactPhase = phase;
            layer.TrackSupport(mode, phase, runBlend, locomotionBlend * (1f - SnowBlend) *
                (1f - Mathf.Clamp01(balancePose.Weight)), deltaTime);
        }

        private void ResetSupportPhase()
        {
            contactMode = Player3DLocomotionState.Idle;
            contactReady = false;
            layer.ResetSupport();
        }
    }
}
