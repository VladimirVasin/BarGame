using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using Joint = BarPromenade.PlayerPoseInertializer.Joint;
using Family = BarPromenade.PlayerLocomotionDatabase.Family;

namespace BarPromenade
{
    public sealed partial class Player3DCharacterPresentation
    {
        private AnimationMixerPlayable streetMixer, stairMixer;
        private readonly PlayerLocomotionDatabase.Track[] stairTracks = new PlayerLocomotionDatabase.Track[6];
        private BoxCollider stairTread;
        private float stairRun, stairWeight, stairDose, stairDirection;
        internal float StairDose => stairDose;
        internal bool StairTravel => StreetActive && matcher.OnStairs;
        private PlayerMotor streetMotor;
        private PlayerPoseMatcher matcher;
        private PlayerPoseInertializer inertia;
        private AnimationClipPlayable[] streetTakes;
        private float streetWeight;
        private PlayerBodyDynamics dynamics;
        internal PlayerBodyDynamics MovementDynamics => dynamics;
        internal float MovementWeight => StreetActive && (!IsClipActive || MobileDrink) ? streetWeight : 0f;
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
            stairMixer = AnimationMixerPlayable.Create(graph, stairTracks.Length);
            for (int i = 0; i < streetTakes.Length; ++i)
            {
                var take = AnimationClipPlayable.Create(graph, bank.tracks[i].Clip);
                take.SetApplyFootIK(false);
                take.SetApplyPlayableIK(false);
                take.SetSpeed(0d);
                streetTakes[i] = take;
                var track = bank.tracks[i];
                if (track.family != Family.StairUp && track.family != Family.StairDown) continue;
                int slot = (track.family == Family.StairUp ? 0 : 3) + (track.speed < .5f ? 0 : track.speed < 1f ? 1 : 2);
                if (!track.loop || stairMixer.GetInput(slot).IsValid())
                    throw new System.InvalidOperationException("Invalid stair motion " + track.name);
                stairTracks[slot] = track;
                graph.Connect(take, 0, stairMixer, slot);
            }
            if (System.Array.IndexOf(stairTracks, null) >= 0)
                throw new System.InvalidOperationException("Incomplete stair motions");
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
            streetWeight = stairRun = stairWeight = stairDose = stairDirection = 0f;
            stairTread = null;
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
                (!IsClipActive || MobileDrink) && !interactionHandoffLocked && !risePose.Active && fallAmount <= .001f &&
                SnowBlend < .01f && balancePose.Phase != BalancePhase.Toppling &&
                balancePose.Phase != BalancePhase.Fallen;
            streetPushed |= streetMotor && streetMotor.ExternalPushActive;
            streetChange = false;
            streetWeight = Mathf.MoveTowards(streetWeight, free ? 1f : 0f, dt / (free ? .18f : .14f));
            var mix = Mathf.SmoothStep(0f, 1f, streetWeight);
            streetMixer.SetInputWeight(0, 1f - mix);
            streetMixer.SetInputWeight(1, mix);
            stairTread = null;
            if (free && !streetMotor.InteractionPoseMoveActive && !streetPushed)
            {
                stairTread = streetMotor.StairTread;
                // The motor chose its speed before moving. On a crossing
                // use the actual tread now beneath the rendered body.
                if (stairTread && DownhillProgress(stairTread) >= 1f)
                    StairWalkableSurface.TryTread(streetMotor.transform.position, out stairTread);
            }
            stairWeight = Mathf.MoveTowards(stairWeight, stairTread ? 1f : 0f, dt / .12f);
            // The ordinary status is capped at 100. Keep the final pre-blackout
            // range local to this pose, never feeding it back into balance.
            float excess = Mathf.InverseLerp(IntoxicationStageRules.MaximumLevel,
                GameSessionState.BlackoutThreshold - 1, GameSessionState.AlcoholLoad);
            stairDose = stairWeight * intoxicationAmount * intoxicationAmount * (1f + .38f * excess);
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
            if (stairTread && AdvanceStairs(dt, mix)) return;
            stairRun = 0f;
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

        private float DownhillProgress(BoxCollider tread)
        {
            float z = tread.transform.InverseTransformPoint(streetMotor.transform.position).z;
            return .5f + (tread.center.z - z) / tread.size.z;
        }

        private bool AdvanceStairs(float dt, float mix)
        {
            Vector3 uphill = stairTread.transform.forward;
            float climb = Vector3.Dot(streetMotor.PlanarVelocity, uphill);
            float alignment = Mathf.Abs(climb) / Mathf.Max(.01f, planarSpeed);
            // Hysteresis at rest and when crossing a flight sideways.
            if (planarSpeed < (matcher.OnStairs ? .06f : .12f) ||
                alignment < (matcher.OnStairs ? .18f : .3f)) return false;

            bool backwards = forwardTravelSpeed < -.04f;
            stairDirection = Mathf.Sign(climb);
            // A backward ascent reverses a forward descent, with the
            // leading leg exchanged so the planted foot keeps its phase.
            int first = (climb > 0f) != backwards ? 0 : 3;
            var pace = new StairPace(stairTread, streetMotor.PlanarVelocity.normalized);
            if (!pace.Active) return false;
            float scale = streetMotor.StairSpeedScale;
            float walk = pace.WalkSpeed * scale;
            float slow = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.45f * walk, .95f * walk, planarSpeed));
            float running = backwards ? 0f : pace.Blend(planarSpeed, scale);
            stairRun = Mathf.SmoothStep(0f, 1f, running);
            int dominant = first + (slow > .5f ? 0 : stairRun > .5f ? 2 : 1);
            float step = Mathf.Lerp(pace.WalkStep, pace.RunStep, running);
            float stagger = Mathf.Sin(statusSwayPhase * 1.7f + matcher.Phase * Mathf.PI * 2f);
            float cadence = Mathf.Lerp(balancePose.Gait.CadenceMultiplier, 1f, .65f) *
                (1f + stagger * stairDose * (.09f + .04f * stairRun));
            bool entering = !matcher.OnStairs;
            // On descent sway may delay weight transfer inside a step,
            // but neither speed nor alcohol can create an extra contact.
            float progress = 0f;
            if (climb < 0f)
            {
                progress = Mathf.Clamp01(DownhillProgress(stairTread));
                progress += progress * (1f - progress) * (cadence - 1f);
            }
            float travel = Mathf.Min(planarSpeed * cadence, step * 3.65f);
            streetChange = matcher.AdvanceStairs(stairTracks[dominant], travel * dt,
                2f * step, planarSpeed, backwards, climb < 0f ? stairTread : null, progress);
            if (entering)
            {
                if (streetMixer.GetInput(1).IsValid()) graph.Disconnect(streetMixer, 1);
                graph.Connect(stairMixer, 0, streetMixer, 1);
                streetMixer.SetInputWeight(1, mix);
            }
            for (int i = 0; i < stairTracks.Length; i++)
            {
                float weight = i == first ? slow : i == first + 1 ? 1f - slow - stairRun :
                    i == first + 2 ? stairRun : 0f;
                stairMixer.SetInputWeight(i, weight);
                if (weight > 0f) stairMixer.GetInput(i).SetTime(matcher.Time01 * stairTracks[i].Clip.length);
            }
            dynamics.Advance(streetMotor, headBone.position.y - streetMotor.transform.position.y, stairRun, dt);
            return true;
        }

        private float SwingLift(float offset)
        {
            if (!StreetActive || matcher.Turning || matcher.Current.family == Family.Rest) return 0f;
            float swing = Mathf.InverseLerp(.51f, .98f, Mathf.Repeat(matcher.Phase + offset, 1f));
            float arc = Mathf.Sin(Mathf.PI * swing);
            if (matcher.OnStairs)
                return arc * arc * (.018f + .026f * stairDose * (offset == 0f ? 1f : .62f));
            return arc * arc * dynamics.Lift * streetWeight * .7f;
        }

        private void PlantStreetFeet()
        {
            if (!StreetActive) return;
            forwardGaitCycle = matcher.Phase;
            float amount = matcher.Current.family == Family.Rest ? 0f : streetWeight;
            PlayerFootPlacementRules.FootPlantAmounts(matcher.Phase, false, .68f, out float l, out float r);
            PlayerFootPlacementRules.FootPlantAmounts(matcher.Phase, true, .42f, out float a, out float b);
            float run = matcher.OnStairs ? stairRun : runBlend;
            float left = Mathf.Lerp(1f, Mathf.Lerp(l,a,run), amount);
            float right = Mathf.Lerp(1f, Mathf.Lerp(r,b,run), amount);
            SetFootPlant(PlayerFootPlacementRules.CombinedPlant(left,right), left, right,
                matcher.OnStairs || !matcher.Turning && forwardTravelSpeed > .01f);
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
            float support = stairTread ? 1f - balancePose.BraceWeight : 1f - Mathf.Clamp01(balancePose.Weight);
            layer.TrackStreetSupport(phase, matcher.OnStairs ? stairRun : runBlend,
                streetWeight * support, matcher.Turning, resting, stairTread, matcher.Descending);
        }
    }
}
