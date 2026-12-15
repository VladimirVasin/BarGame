using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using Joint = BarPromenade.PlayerPoseInertializer.Joint;
using Family = BarPromenade.PlayerLocomotionDatabase.Family;

namespace BarPromenade
{
    public sealed partial class Player3DCharacterPresentation
    {
        private AnimationMixerPlayable streetMixer;
        private PlayerMotor streetMotor;
        private PlayerPoseMatcher matcher;
        private PlayerPoseInertializer inertia;
        private AnimationClipPlayable[] streetTakes;
        private float streetWeight;
        private PlayerBodyDynamics dynamics;
        internal PlayerBodyDynamics MovementDynamics => dynamics;
        internal float MovementWeight => StreetActive && !IsClipActive ? streetWeight : 0f;
        private bool streetChange, streetPushed;
        private bool StreetActive => streetWeight > 0f && matcher?.Current != null;
        internal string StreetAction => StreetActive ? matcher.Current.name : null;
        internal int StreetChanges => matcher?.Changes ?? 0;
        internal float StreetPhase => matcher?.Phase ?? 0f;

        private void BuildStreetMotion()
        {
            streetMixer = AnimationMixerPlayable.Create(graph, 2);
            graph.Connect(locomotionMixer, 0, streetMixer, 0);
            graph.Connect(streetMixer, 0, layerMixer, 0);
            streetMixer.SetInputWeight(0, 1f);
        }

        internal void BindStreetMotion(PlayerMotor motor)
        {
            streetMotor = motor;
            if (!graph.IsValid() || streetTakes != null) return;
            var bank = PlayerLocomotionDatabase.Load();
            matcher = new PlayerPoseMatcher(bank);
            streetTakes = new AnimationClipPlayable[bank.tracks.Length];
            for (int i = 0; i < streetTakes.Length; ++i)
            {
                var take = AnimationClipPlayable.Create(graph, bank.tracks[i].Clip);
                take.SetApplyFootIK(false);
                take.SetApplyPlayableIK(false);
                take.SetSpeed(0d);
                streetTakes[i] = take;
            }
            inertia = new PlayerPoseInertializer(
                new Joint(pelvisBone,.19f), new Joint(registry.Anchors.Spine,.21f),
                new Joint(chestBone,.225f), new Joint(neckBone,.19f), new Joint(headBone,.165f),
                new Joint(leftThighBone,.145f), new Joint(rightThighBone,.145f),
                new Joint(leftShinBone,.145f), new Joint(rightShinBone,.145f),
                new Joint(leftFootBone,.125f), new Joint(rightFootBone,.125f),
                new Joint(leftUpperArmBone,.24f), new Joint(rightUpperArmBone,.24f),
                new Joint(leftForearmBone,.26f), new Joint(rightForearmBone,.26f),
                new Joint(leftHandBone,.28f), new Joint(rightHandBone,.28f));
        }

        internal void ResetStreetPose()
        {
            matcher?.Clear();
            inertia?.Clear();
            ResetLifeMotion();
            streetWeight = 0f;
            dynamics = default;
            streetPushed = streetChange = false;
            if (streetMixer.IsValid())
            {
                streetMixer.SetInputWeight(0, 1f);
                streetMixer.SetInputWeight(1, 0f);
            }
            ResetSupportPhase();
        }

        private void AdvanceStreetMotion(float dt)
        {
#if UNITY_EDITOR
            using var cost = new PlayerGaitCost(false);
#endif
            if (matcher == null || dt <= 0f) return;
            bool free = streetMotor && streetMotor.isActiveAndEnabled && streetMotor.UsesStreetGait &&
                (streetMotor.IsGrounded || streetMotor.InteractionPoseMoveActive) &&
                !IsClipActive && !interactionHandoffLocked && !risePose.Active && fallAmount <= .001f &&
                SnowBlend < .01f && balancePose.Phase != BalancePhase.Toppling &&
                balancePose.Phase != BalancePhase.Fallen;
            streetPushed |= streetMotor && streetMotor.ExternalPushActive;
            streetChange = false;
            streetWeight = Mathf.MoveTowards(streetWeight, free ? 1f : 0f, dt / (free ? .18f : .14f));
            var mix = Mathf.SmoothStep(0f, 1f, streetWeight);
            streetMixer.SetInputWeight(0, 1f - mix);
            streetMixer.SetInputWeight(1, mix);
            if (!free)
            {
                if (streetWeight <= 0f && matcher.Current != null)
                {
                    matcher.Clear(streetPushed);
                    inertia.Clear();
                    dynamics = default;
                    ResetSupportPhase();
                }
                return;
            }
            if (streetPushed)
            {
                matcher.Clear(true);
                streetPushed = false;
            }
            streetChange = matcher.Advance(streetMotor, dt, forwardTravelSpeed, planarSpeed,
                runBlend, balancePose.Gait.CadenceMultiplier, freeTravelIntent == FreeTravelIntent.Sprint);
            if (streetChange)
            {
                if (streetMixer.GetInput(1).IsValid()) graph.Disconnect(streetMixer, 1);
                int index = System.Array.IndexOf(PlayerLocomotionDatabase.Load().tracks, matcher.Current);
                graph.Connect(streetTakes[index], 0, streetMixer, 1);
                streetMixer.SetInputWeight(1, mix);
            }
            streetMixer.GetInput(1).SetTime(matcher.Time01 * matcher.Current.Clip.length);
            dynamics.Advance(streetMotor, headBone.position.y - streetMotor.transform.position.y, runBlend, dt);
        }

        private float SwingLift(float offset)
        {
            if (!StreetActive || matcher.Turning || matcher.Current.family == Family.Rest) return 0f;
            float swing = Mathf.InverseLerp(.51f, .98f, Mathf.Repeat(matcher.Phase + offset, 1f));
            float arc = Mathf.Sin(Mathf.PI * swing);
            return arc * arc * dynamics.Lift * streetWeight * .7f;
        }

        private void PlantStreetFeet()
        {
            if (!StreetActive) return;
            forwardGaitCycle = matcher.Phase;
            float amount = matcher.Current.family == Family.Rest ? 0f : streetWeight;
            PlayerFootPlacementRules.FootPlantAmounts(matcher.Phase, false, .68f, out float l, out float r);
            PlayerFootPlacementRules.FootPlantAmounts(matcher.Phase, true, .42f, out float a, out float b);
            float left = Mathf.Lerp(1f, Mathf.Lerp(l,a,runBlend), amount);
            float right = Mathf.Lerp(1f, Mathf.Lerp(r,b,runBlend), amount);
            SetFootPlant(PlayerFootPlacementRules.CombinedPlant(left,right), left, right,
                !matcher.Turning && forwardTravelSpeed > .01f);
        }

        private void SampleStreetSupport(float dt)
        {
#if UNITY_EDITOR
            using var cost = new PlayerGaitCost(false);
#endif
            if (dt <= 0f) return;
            float phase = matcher.Phase;
            bool resting = matcher.Current.family == Family.Rest;
            contactReady = !resting && contactMode == Player3DLocomotionState.Walk &&
                (phase < .5f) != (contactPhase < .5f) &&
                Mathf.Repeat(phase - contactPhase, 1f) < .5f && streetWeight > .5f &&
                (planarSpeed > .08f || matcher.Turning);
            contactMode = resting ? Player3DLocomotionState.Idle : Player3DLocomotionState.Walk;
            contactPhase = phase;
            layer.TrackStreetSupport(phase, runBlend, streetWeight * (1f - Mathf.Clamp01(balancePose.Weight)),
                matcher.Turning, resting);
        }
    }
}
