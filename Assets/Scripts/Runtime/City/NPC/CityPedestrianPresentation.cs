using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace BarPromenade
{
    /// <summary>
    /// Which of a design's two clip pairs a body plays.
    ///
    /// Every promoted resident carries TWO: the working loop it was authored
    /// for - the watchman's `WatchmanWatch`, the weigher's `WeigherCheck`,
    /// the babushka's `BabushkaSmoke` - and a shared citizen gait so that an
    /// anonymous copy of it on the promenade reads as a passer-by rather than
    /// as that person doing their job in the middle of the street.
    ///
    /// Until 2026-09-02 the graph only ever built the roaming pair, so a
    /// figure POSED at a courtyard dock played a one-and-a-half-second
    /// pavement breath for ever. That is what the user was looking at when he
    /// asked for «осмысленную и активную idle анимацию»: the meaningful
    /// animation already existed, one field away, and nothing selected it.
    /// </summary>
    public enum CityPedestrianClipSource
    {
        /// <summary>The shared citizen gait: anyone on the street.</summary>
        Roaming = 0,

        /// <summary>The design's own working loop: a body standing where it
        /// belongs, doing what it is for.</summary>
        Placed = 1
    }

    /// <summary>
    /// Lightweight, manually advanced Idle/Walk/Sit presentation for a pooled
    /// city pedestrian. Route motion remains entirely code-owned.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed partial class CityPedestrianPresentation : MonoBehaviour
    {
        public const float LocomotionBlendDuration = 0.15f;

        private PlayableGraph graph;
        private AnimationMixerPlayable locomotionMixer;
        private AnimationClipPlayable idlePlayable;
        private AnimationClipPlayable walkPlayable;
        private AnimationClipPlayable childWalk, childRun;
        internal bool ChildRunning { get; private set; }
        private AnimationClipPlayable sitPlayable;
        private AnimationClipPlayable authoredActionPlayable;
        private AnimationLayerMixerPlayable doorStepLayer;
        private AnimationClipPlayable doorSteps;
        private AvatarMask doorStepMask;
        private AnimationClip authoredActionClip;
        private bool hasSitPlayable;
        private bool hasAuthoredActionPlayable;
        private int authoredActionInputIndex = -1;
        private float authoredActionWeight;
        private Transform seatAnchor;
        private CityBusStandingPose standing;
        private CityPedestrianShoeContacts shoes;
        private CityPedestrianSeatedPose seatedPose;
        private CityRailRestPose railRest;
        internal bool IsRestingAtRail => railRest != null && railRest.Bound;
        internal bool IsSmokingAtRail => IsRestingAtRail && railRest.Smoking;

        internal void RestAtRail(CityRailRestSpot spot, bool smoking, float phase)
        {
            ClearAttention();
            // Take a grounded idle once. A stationary encounter owns its pose
            // from activation, including Unity's first Animator update.
            SetMoving(false);
            EvaluateGraph(0f);
            railRest ??= new CityRailRestPose(registry);
            railRest.Bind(spot, smoking, phase);
            Advance(0f, false, true);
        }
        private Vector3 seatLocalUp;
        private CityPedestrianSeatedRide seatedRide;
        private CityPedestrianAssetRegistry registry;
        private DefaultNpcBodyShape defaultBodyShape;
        private VillageResidentPresentation resident;
        private CityPedestrianClipSource clipSource =
            CityPedestrianClipSource.Roaming;
        private AnimationClip activeIdleClip;
        private AnimationClip activeWalkClip;
        private Vector3 modelBaseLocalPosition;
        private Quaternion modelBaseLocalRotation;
        private float animationSpeed = 0.91f;
        private float targetWalkWeight;
        private float pendingEvaluationTime;
        private float walkCycleMetres;
        private float pendingWalkSeconds;
        private DefaultNpcAppearance streetBlink;
        private float streetBlinkPhase, blinkPeriod = StreetBlinkPeriod;
        private float detail = 1f, detailTarget = 1f, approachLean, previousWalk;
        private bool streetChild;
        private float bodyPhase;

        private CityNpcDetail streetDetail;
        private CityStreetGait streetGait;
        private bool ordinaryStreetWalk;
        internal bool RequiresLiveStreetPose => walkingThroughBusDoor || IsStandingInBus ||
            seatTransitionDuration > 0f || authoredActionWeight > 0f || IsRestingAtRail ||
            IsScolding || RespondingToGust || GreetingPartner || busArrivalTarget || RoadContact.Active ||
            StreetShoulderTurn != 0f;

        internal static void PrepareStreetCamera(Camera camera) => CityNpcDetail.PrepareCamera(camera);

        internal void SetStreetDetail(float distanceSquared, bool active, bool hidden = false)
        {
            // AdvanceTravelled accumulates all skipped distance. Authored seats,
            // aisle steps and owned actions still sample every simulation tick.
            active |= IsSeated || RequiresLiveStreetPose;
            if (streetDetail != null)
            {
                ordinaryStreetWalk = !active;
                streetDetail.SetAction(active && !IsSeated);
                // A close-up through a narrow lens also needs the near pose rate.
                distanceSquared = Mathf.Min(distanceSquared, streetDetail.ProjectedDistanceSquared);
                if (distanceSquared < 225f) hidden = false;
            }
            MinimumEvaluationInterval = active ? 0f : hidden && distanceSquared >= 900f ? .2f
                : hidden || distanceSquared >= 900f ? .125f
                : distanceSquared >= 225f ? 1f / 15f : 0f;
            detailTarget = active ? 1f : hidden ? 0f :
                1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(25f, 225f, distanceSquared));
        }

        private void ResetStreetMotion()
        {
            ordinaryStreetWalk = false;
            streetDetail?.ResetMotion();
            legLayer.ResetSupport();
            detail = detailTarget = 1f;
            previousWalk = approachLean = 0f;
        }
        private const float StreetBlinkPeriod = 4.1f;
        private float groundedFootHeightOffset;
        private bool groundedFootHeightOffsetCaptured;
        private float archetypeGroundTrim;
        private bool archetypeGroundTrimResolved;
        // The hero's leg layer, legs only: per-foot probes and a two-bone
        // solve so a walker's boots rest on the kerb or tread under each
        // of them instead of the whole model being pinned to its lowest
        // sole. Airborne designs and seated riders keep the old paths.
        private readonly Player3DProceduralLocomotionLayer legLayer =
            new Player3DProceduralLocomotionLayer();
        private bool legLayerBound;
        private bool walkingThroughBusDoor;
        internal bool UseAuthoredFloor { get; set; }
        private readonly NpcAttentionHeadLayer attention =
            new NpcAttentionHeadLayer();
        private readonly NpcAttentionNotice heroNotice = new NpcAttentionNotice();
        private CityPedestrianPresentation attentionPeer;
        internal float StreetShoulderTurn { get; set; }
        internal float StreetPassingMargin { get; set; }
        internal StreetTemperament Temperament { get; private set; }
        internal float PassPhase { get; private set; }
        internal StreetEncounter Pass { get; private set; }
        internal bool CanSeeStreetHero { get; set; }
        private float shoulderYaw, passLean, stopping;
        private bool clothPlayed;
        private CityStreetArmPose passingLeft, passingRight;
        private float brushTime, brushStrength;
        private Vector3 brushAway;
        internal Vector3 PassingDisplacement { private get; set; }
        private Transform passingElbowL, passingElbowR;
        internal float BrushTime => brushTime;

        internal void BrushShoulder(Vector3 away, float strength)
        {
            brushAway = away;
            brushStrength = strength;
            brushTime = .72f;
        }

        // Follow the near sleeve on the actual rig, including a turn at the
        // waist. Keep the contact below the shoulder and above the elbow.
        internal Transform PassingElbow(Vector3 from)
        {
            if (!passingElbowL || !passingElbowR)
            {
                passingElbowL = CityPedestrianHandProps.FindSocket(registry.ModelRoot, "hand.L")?.parent;
                passingElbowR = CityPedestrianHandProps.FindSocket(registry.ModelRoot, "hand.R")?.parent;
            }
            if (!passingElbowL || !passingElbowR) return null;
            return (passingElbowL.parent.position - from).sqrMagnitude <
                (passingElbowR.parent.position - from).sqrMagnitude ? passingElbowL : passingElbowR;
        }

        internal void SetPass(StreetEncounter motion)
        {
            Pass = motion;
            StreetShoulderTurn = motion.Turn;
            StreetPassingMargin = motion.Margin;
        }

        // A railing can force the route onto the other shoulder.
        internal void AlignPass(float separation)
        {
            if (Mathf.Abs(separation) > .01f)
                StreetShoulderTurn = Mathf.Sign(separation) * Mathf.Abs(StreetShoulderTurn);
        }

        internal void ResetPass()
        {
            CanSeeStreetHero = false;
            SetPass(default);
            brushTime = brushStrength = 0f;
            PassingDisplacement = default;
            passLean = stopping = 0f;
            clothPlayed = false;
            passingLeft?.Restore();
            passingRight?.Restore();
            RestoreStreetShoulder();
            shoulderYaw = 0f;
        }

        internal void ProtectCigarette(bool close)
        {
            if (IsSmokingAtRail) railRest.ProtectHand = close;
        }
        private Transform shoulderSpine;
        private Quaternion shoulderBase;
        private bool shoulderWritten;

        private void RestoreStreetShoulder()
        {
            if (shoulderWritten && shoulderSpine != null) shoulderSpine.localRotation = shoulderBase;
            shoulderWritten = false;
        }

        private void ApplyStreetShoulder(float delta)
        {
            brushTime = Mathf.Max(0f, brushTime - delta);
            float flinch = brushStrength * Mathf.SmoothStep(0f, 1f,
                Mathf.Min((.72f - brushTime) / .095f, (brushTime - .19f) / .41f));
            shoulderYaw = Mathf.MoveTowards(shoulderYaw, StreetShoulderTurn, 90f * delta);
            float lean = Mathf.Sign(StreetShoulderTurn) * Mathf.Abs(Pass.Lean);
            passLean = Mathf.MoveTowards(passLean, lean, delta * 4.8f);
            stopping = Mathf.MoveTowards(stopping, Pass.Brake, delta * 5f);
            if (Mathf.Abs(passLean) < .04f) clothPlayed = false;
            if (IsInBus || IsSeated || AuthoredActionWeight > 0f || IsScolding || RespondingToGust ||
                GreetingPartner || busArrivalTarget || RoadContact.Active ||
                Mathf.Abs(shoulderYaw) < .01f && Mathf.Abs(passLean) < .01f && stopping < .01f && flinch <= 0f) return;
            if (shoulderSpine == null) shoulderSpine = CityPedestrianHandProps.FindSocket(registry.ModelRoot, "spine");
            if (shoulderSpine == null) return;
            shoulderBase = shoulderSpine.localRotation;
            shoulderWritten = true;
            shoulderSpine.rotation = Quaternion.AngleAxis(flinch * 17f, Vector3.Cross(transform.up, brushAway)) *
                Quaternion.AngleAxis(shoulderYaw, transform.up) *
                Quaternion.AngleAxis(-6f * passLean, transform.forward) *
                Quaternion.AngleAxis(-7f * stopping, transform.right) * shoulderSpine.rotation;
            if (Mathf.Abs(passLean) < .01f || resident == null) return;
            // Fold the exposed elbow in. The opposite hand remains in the walk.
            if (passLean > 0f) (passingLeft ??= new CityStreetArmPose(registry, true)).Tuck(passLean);
            else (passingRight ??= new CityStreetArmPose(registry)).Tuck(-passLean);
            if (!clothPlayed && Mathf.Abs(passLean) > .60f)
            {
                clothPlayed = true;
                if (!AudioListener.pause) RetroAudio.PlayAt(RetroSfxId.JacketStep, shoulderSpine.position, .38f);
            }
        }

        private CityStreetArmPose streetArm, scoldingArm;
        internal bool IsScolding { get; private set; }
        internal bool PrefersShove { get; private set; }
        private float scoldSeconds;

        internal void AdvanceScolding(Vector3 target, float seconds, float delta, Vector3 displacement)
        {
            if (!IsScolding && walkCycleMetres <= 0f) walkPlayable.SetSpeed(-animationSpeed);
            IsScolding = true;
            scoldSeconds = seconds;
            SetAttentionFocus(target);
            AdvanceTravelled(delta, displacement.sqrMagnitude > .000001f, displacement);
        }

        internal void EndScolding()
        {
            if (!IsScolding) return;
            scoldingArm?.Restore();
            if (walkCycleMetres <= 0f && walkPlayable.IsValid()) walkPlayable.SetSpeed(animationSpeed);
            IsScolding = false;
            SetAttentionFocus(null);
        }
        internal bool RespondingToGust { get; private set; }
        internal bool CanMakeStreetGesture => isActiveAndEnabled && IsInitialized && IsMoving &&
            StreetCargo == CityWalkerLoad.None &&
            !IsInBus && !IsRestingAtRail && !IsScolding && AuthoredActionWeight <= 0f && StreetShoulderTurn == 0f;
        internal CityPedestrianPresentation GreetingPartner { get; private set; }

        internal void BeginGreeting(CityPedestrianPresentation partner)
        {
            GreetingPartner = partner;
            heroNotice.Reset();
        }

        internal void SampleGreeting(float seconds)
        {
            streetArm ??= new CityStreetArmPose(registry);
            streetArm.Wave(GreetingPartner.Registry.HeadAnchor.position, seconds);
        }

        internal void EndGreeting()
        {
            if (!ReferenceEquals(GreetingPartner, null))
            {
                streetArm?.Restore();
                SetAttentionFocus(null);
            }
            GreetingPartner = null;
        }

        internal void BraceForGust(Vector3 wind, float weight)
        {
            streetArm ??= new CityStreetArmPose(registry);
            RespondingToGust = true;
            streetArm.Brace(wind, weight);
        }

        internal void EndGust()
        {
            if (RespondingToGust) streetArm?.Restore();
            RespondingToGust = false;
        }

        internal CityWalkerRoadContact RoadContact;

        internal void SampleRoadFall(Vector3 direction, float weight, Transform supportFoot, Vector3 plant, float plantWeight)
        {
            if (weight <= 0f)
            {
                if (authoredActionWeight > 0f) ClearAuthoredAction();
                RestoreModelBasePosition();
                return;
            }
            RestoreModelBasePosition();
            // Bend at the hips and knees, then roll the seated pose onto its side.
            if (registry.SitClip != null) ApplyAuthoredAction(registry.SitClip, .5f, weight);
            var model = registry.ModelRoot;
            if (model == null || model == transform) return;
            Quaternion basis = model.parent.rotation * modelBaseLocalRotation;
            Vector3 axis = Vector3.Cross(Vector3.up, direction).normalized;
            float catchWeight = Mathf.Sin(Mathf.PI * weight) * plantWeight;
            float side = Vector3.Dot(transform.right, direction);
            model.rotation = Quaternion.AngleAxis(-9f * side * catchWeight, Vector3.up) *
                Quaternion.AngleAxis(68f * weight - 4f * catchWeight, axis) * basis;
            if (registry.HeadAnchor && catchWeight > .001f)
                registry.HeadAnchor.rotation = Quaternion.AngleAxis(-8f * catchWeight, axis) *
                    registry.HeadAnchor.rotation;
            if (registry.Pelvis != null)
            {
                float height = registry.Pelvis.position.y - transform.position.y;
                model.position += Vector3.up * ((.24f - height) * weight);
            }
            if (supportFoot != null && plantWeight > 0f)
                model.position += (plant - supportFoot.position) * plantWeight;
        }

        public bool IsInitialized { get; private set; }
        public bool IsMoving { get; private set; }
        public bool IsSeated => seatAnchor != null;
        internal float SeatedPelvisForward => seatedPose != null && seatedPose.IsBound ? seatedPose.PelvisForward : 0f;
        public bool IsStandingInBus => standing != null && standing.IsBound;
        internal bool IsInBus => walkingThroughBusDoor || IsSeated || IsStandingInBus;
        public float WalkWeight { get; private set; }
        public float AnimationSpeed => animationSpeed;
        internal float WalkCycle => walkPlayable.IsValid() && activeWalkClip.length > 0f
            ? (float)(walkPlayable.GetTime() / activeWalkClip.length) : 0f;
        public CityPedestrianAssetRegistry Registry => registry;
        public AnimationClip AuthoredActionClip => authoredActionClip;
        public float AuthoredActionWeight => authoredActionWeight;

        /// <summary>Minimum interval between ordinary locomotion evaluations.
        /// World movement keeps its own rate; skipped animation time is consumed
        /// at the next evaluation. Seats and authored actions always evaluate.</summary>
        public float MinimumEvaluationInterval { get; set; }

        /// <summary>The seat this walker is aligned to, or <c>null</c> on
        /// the pavement.</summary>
        public Transform SeatAnchor => seatAnchor;

        /// <summary>Where the head is asked to look, or <c>null</c> for
        /// nothing; the last value handed to <see cref="SetAttentionFocus"/>.</summary>
        public Vector3? AttentionFocus => attention.Focus;

        /// <summary>How far the glance is blended in, 0..1.</summary>
        public float AttentionWeight => attention.Weight;
        internal bool IsAttendingToHero => heroNotice.IsHeld;

        /// <summary>Whether this rig has a head bone the glance can turn.</summary>
        public bool HasAttentionHead => attention.HasHead;

        /// <summary>The elapsed animation time consumed by the last evaluation,
        /// including ordinary locomotion ticks accumulated by distance LOD.</summary>
        public float LastAdvanceDeltaTime { get; private set; }

        /// <summary>
        /// Raised right after the graph has written the bones for one
        /// <see cref="Advance(float, bool, bool)"/>, with the same delta.
        /// Secondary motion that must stay in step with the body whatever
        /// state it is in - the kettle's boil - rides this rather than a
        /// clock of its own. <see cref="ConfigureCycle"/> evaluates the
        /// graph directly and does not raise it.
        /// </summary>
        public event Action<float> Advanced;

        public void Initialize(
            CityPedestrianAssetRegistry assetRegistry)
        {
            Initialize(assetRegistry, CityPedestrianClipSource.Roaming);
        }

        /// <summary>
        /// The same, choosing which pair of clips the body lives on. Every
        /// caller that does not say gets <see cref="CityPedestrianClipSource.
        /// Roaming"/>, which is what the thirteen pooled walkers, the bar
        /// patrons, the bus passengers and the balcony smokers all want.
        /// </summary>
        public void Initialize(
            CityPedestrianAssetRegistry assetRegistry,
            CityPedestrianClipSource source)
        {
            Initialize(assetRegistry, source, null);
        }

        internal void Initialize(CityPedestrianAssetRegistry assetRegistry, CityPedestrianClipSource source,
            Player3DFootGroundProbe.SoleBuffer soleBuffer)
        {
            clipSource = source;
            if (IsInitialized)
            {
                throw new InvalidOperationException(
                    "The city pedestrian presentation is already initialized.");
            }

            registry = assetRegistry != null
                ? assetRegistry
                : throw new ArgumentNullException(nameof(assetRegistry));
            var defaultBody = registry.GetComponent<CityPedestrianDefaultNpcBody>();
            resident = defaultBody != null ? defaultBody.Character : null;
            if (resident && resident.TryGetComponent(out NpcWardrobe wardrobe) && wardrobe.IsModular)
            {
                streetDetail = wardrobe.Street;
                streetDetail.Bind(this, registry);
            }
            string person = defaultBody != null ? defaultBody.CharacterId : registry.DesignId;
            uint identity = CityPedestrianStableHash.String(person);
            PrefersShove = (identity & 0x40000000u) != 0;
            Temperament = (StreetTemperament)(identity % 6u);
            PassPhase = ((identity >> 8) & 1023u) / 1023f;
            defaultBodyShape = defaultBody != null && defaultBody.Character != null
                ? defaultBody.Character.GetComponent<DefaultNpcBodyShape>() : null;
            streetChild = DefaultNpcCatalog.IsStreetChild(registry.DesignId);
            bodyPhase = (CityPedestrianStableHash.String(person) % 1024u) * (6.283185f / 1024f);
            if (resident != null)
                streetBlink = defaultBody.Character.GetComponent<DefaultNpcAppearance>();
            walkCycleMetres = DefaultNpcCatalog.IsStreetChild(registry.DesignId)
                ? CityFairChildActions.StreetCycleMetres
                : defaultBody != null && defaultBody.Character != null
                ? CityPedestrianResources.DefaultNpcWalkCycleMetres * defaultBody.Character.transform.localScale.y : 0f;
            if (registry.Animator == null ||
                registry.IdleClip == null ||
                registry.WalkClip == null)
            {
                throw new InvalidOperationException(
                    "The city pedestrian registry requires an Animator and " +
                    "archetype Idle/Walk clips.");
            }

            Animator animator = registry.Animator;
            animator.applyRootMotion = false;
            animator.runtimeAnimatorController = null;
            animator.cullingMode =
                AnimatorCullingMode.CullUpdateTransforms;
            modelBaseLocalPosition = registry.ModelRoot != null
                ? registry.ModelRoot.localPosition
                : Vector3.zero;
            modelBaseLocalRotation = registry.ModelRoot != null
                ? registry.ModelRoot.localRotation
                : Quaternion.identity;

            BuildGraph(animator);
            IsInitialized = true;
            ConfigureCycle(animationSpeed, 0f);
            if (defaultBody != null && registry.LeftFoot != null && registry.RightFoot != null)
                shoes = new CityPedestrianShoeContacts(registry, transform.rotation);
            BindLegLayer(soleBuffer);
            BindAttentionBones();
            SetMoving(false);
        }

        /// <summary>
        /// Supplies a world-space focus for after the graph has written the bones.
        /// </summary>
        public void SetAttentionFocus(Vector3? focus)
        {
            attention.SetFocus(focus);
        }

        internal void UpdateStreetAttention(Vector3? heroFocus, CityPedestrianDirector street)
        {
            if (busArrivalTarget != null)
            {
                SetAttentionFocus(busArrivalTarget.position + Vector3.up * 1.5f);
                return;
            }
            if (GreetingPartner != null && GreetingPartner.GreetingPartner == this)
            {
                SetAttentionFocus(GreetingPartner.Registry.HeadAnchor.position);
                return;
            }
            if (IsScolding) return;
            if (street != null && street.HasResidentLife)
            {
                if (!CanSeeStreetHero || !Pass.Looking && brushTime <= 0f) heroFocus = null;
            }
            Vector3? focus = heroNotice.Resolve(transform.position, transform.eulerAngles.y, heroFocus);
            if (!focus.HasValue && (Pass.Looking || brushTime > 0f) && heroFocus.HasValue)
            {
                // A runner draws level from behind. Aim toward that shoulder
                // rather than twisting the head through the back of the neck.
                float side = Vector3.Dot(heroFocus.Value - transform.position, transform.right);
                focus = transform.position + Vector3.up * 1.5f + transform.right *
                    (Mathf.Abs(side) > .04f ? Mathf.Sign(side) : -Pass.PassingSide);
            }
            attentionPeer = focus.HasValue ? null : street?.ResolveAttentionPeer(this, attentionPeer);
            if (attentionPeer != null) focus = attentionPeer.Registry.HeadAnchor.position;
            SetAttentionFocus(focus);
        }

        /// <summary>
        /// Drops the glance at once: focus, blend and the bones it moved.
        /// A body going back to the pool calls this explicitly - it cannot
        /// wait for <c>OnDisable</c>, which edit mode never raises - so no
        /// spawn inherits the last hero its predecessor was looking at.
        /// </summary>
        public void ClearAttention()
        {
            EndScolding();
            ResetPass();
            ClearBusArrival();
            EndGreeting();
            EndGust();
            heroNotice.Reset();
            attentionPeer = null;
            attention.Restore();
            attention.Clear();
        }

        public void ConfigureCycle(
            float walkAnimationSpeed,
            float phase01)
        {
            if (!IsInitialized)
            {
                throw new InvalidOperationException(
                    "Initialize the city pedestrian presentation first.");
            }

            animationSpeed = Mathf.Clamp(
                IsFinite(walkAnimationSpeed)
                    ? walkAnimationSpeed
                    : GetMinimumAnimationSpeed(),
                GetMinimumAnimationSpeed(),
                GetMaximumAnimationSpeed());
            float phase = IsFinite(phase01)
                ? Mathf.Repeat(phase01, 1f)
                : 0f;
            ResetStreetMotion();
            blinkPeriod = StreetBlinkPeriod + .65f * Mathf.Sin(bodyPhase);
            streetBlinkPhase = phase * blinkPeriod;
            pendingEvaluationTime = 0f;
            pendingWalkSeconds = 0f;
            MinimumEvaluationInterval = 0f;
            idlePlayable.SetSpeed(1d);
            walkPlayable.SetSpeed(walkCycleMetres > 0f ? 0f : animationSpeed);
            idlePlayable.SetTime(phase * activeIdleClip.length);
            walkPlayable.SetTime(phase * activeWalkClip.length);
            EvaluateGraph(0f);
        }

        public void SetMoving(bool moving)
        {
            SetMoving(moving, true);
        }

        // Default street bodies have standing idles and can blend into the next
        // stride. Legacy actors whose idle is seated must resume the walk directly.
        internal void ResumeStreetWalk() => SetMoving(true, walkCycleMetres <= 0f);

        public void SetMoving(bool moving, bool immediately)
        {
            if (!IsInitialized || !locomotionMixer.IsValid())
            {
                return;
            }

            IsMoving = moving;
            targetWalkWeight = moving ? 1f : 0f;
            if (immediately)
            {
                WalkWeight = targetWalkWeight;
            }

            ApplyMixerWeights();
        }

        /// <summary>
        /// Binds this walker to a live passenger seat. The seat anchor belongs
        /// to the sprung bus body, so it keeps moving under the design while
        /// the design keeps its own authored seated posture.
        /// </summary>
        public bool TrySeat(Transform anchor, CityPedestrianSeatedRide ride)
        {
            return TrySeat(anchor, ride, transform.up);
        }

        public bool TrySeat(Transform anchor, CityPedestrianSeatedRide ride, Vector3 surfaceUp)
            => BindSeat(anchor, ride, surfaceUp, null, transform.forward);

        public bool TrySeat(Transform anchor, CityPedestrianSeatedRide ride, Vector3 surfaceUp,
            Vector3 floorPoint, Vector3 facing) => BindSeat(anchor, ride, surfaceUp, floorPoint, facing);

        private bool BindSeat(Transform anchor, CityPedestrianSeatedRide ride, Vector3 surfaceUp,
            Vector3? floorPoint, Vector3 facing)
        {
            if (!IsInitialized ||
                anchor == null ||
                ride == null ||
                !hasSitPlayable ||
                registry == null ||
                registry.PelvisAnchor == null ||
                !IsFinite(surfaceUp.x) || !IsFinite(surfaceUp.y) || !IsFinite(surfaceUp.z) ||
                surfaceUp.sqrMagnitude < .001f)
            {
                return false;
            }

            FlushPendingEvaluation();
            carrier?.Stow();
            standing?.Release();
            seatedPose?.Release();
            if (floorPoint.HasValue && shoes != null)
            {
                seatedPose ??= new CityPedestrianSeatedPose(registry, shoes);
                if (!seatedPose.Bind(anchor, surfaceUp.normalized, facing, floorPoint.Value)) return false;
            }
            streetDetail?.ResetMotion();
            seatAnchor = anchor;
            walkingThroughBusDoor = false;
            // Imported FBX empty axes need not match the cushion plane.
            // The owner supplies its physical normal; retain it in anchor
            // space so subsequent suspension/seat motion carries that plane.
            seatLocalUp = anchor.InverseTransformDirection(surfaceUp.normalized);
            seatedRide = ride;
            IsMoving = false;
            targetWalkWeight = 0f;
            WalkWeight = 0f;
            ApplyMixerWeights();
            EvaluateGraph(0f);
            return true;
        }

        internal bool TryStandInBus(Transform floor, Transform grip, Vector3 up)
        {
            if (!IsInitialized || floor == null || grip == null || up.sqrMagnitude < .5f) return false;
            carrier?.Stow();
            ClearSeat();
            ClearAttention();
            SetMoving(false);
            RestoreModelBasePosition();
            legLayer.Restore();
            graph.Evaluate(0f);
            standing ??= new CityBusStandingPose(this, shoes);
            return standing.Bind(floor, grip, up.normalized);
        }

        public void ClearSeat()
        {
            walkingThroughBusDoor = false;
            seatedPose?.Release();
            if (IsStandingInBus)
            {
                standing.Release();
                RestoreModelBasePosition();
            }
            if (seatAnchor == null && seatedRide == null)
            {
                return;
            }

            streetDetail?.ResetMotion();
            seatAnchor = null;
            seatedRide = null;
            if (IsInitialized && locomotionMixer.IsValid())
            {
                ApplyMixerWeights();
            }
        }

        internal void BeginBusTransfer()
        {
            ClearSeat();
            walkingThroughBusDoor = true;
            carrier?.Stow();
            legLayer.UseRouteGroundReference();
            // Sample the upright gait at the handoff itself, even if the next
            // distance-limited animation tick falls after the first step.
            EvaluateGraph(0f);
        }

        /// <summary>
        /// Samples one full-body authored action on the presentation's own
        /// graph. Scene-local tableaux use this instead of creating a second
        /// PlayableGraph for the same Animator. The ordinary idle/sit pose
        /// remains input zero and the caller owns the blend envelope.
        /// </summary>
        public bool ApplyAuthoredAction(
            AnimationClip clip,
            float normalizedTime,
            float weight,
            bool preserveAuthoredContacts = false)
        {
            if (!IsInitialized ||
                clip == null ||
                !IsFinite(normalizedTime) ||
                !IsFinite(weight) ||
                !locomotionMixer.IsValid())
            {
                return false;
            }

            FlushPendingEvaluation();
            carrier?.Stow();
            EnsureAuthoredActionPlayable(clip);
            authoredActionPlayable.SetTime(
                Mathf.Clamp01(normalizedTime) * clip.length);
            authoredActionPlayable.SetSpeed(0d);
            authoredActionWeight = Mathf.Clamp01(weight);
            ApplyMixerWeights();
            if (preserveAuthoredContacts)
            {
                // Contact poses are authoritative even before the rider enters
                // the camera frame. Ordinary locomotion keeps its culling.
                Animator animator = registry.Animator;
                AnimatorCullingMode culling = animator.cullingMode;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                try { EvaluateGraph(0f, true); }
                finally { animator.cullingMode = culling; }
                return true;
            }
            EvaluateGraph(0f);
            return true;
        }

        internal void SampleWalkingDoor(VillageResidentPresentation character, float seconds, float signedMetres, float delta)
        {
            if (!doorStepLayer.IsValid())
            {
                doorStepMask = character.CreateDoorStepMask();
                doorStepLayer = AnimationLayerMixerPlayable.Create(graph, 2);
                doorSteps = AnimationClipPlayable.Create(graph, activeWalkClip);
                doorSteps.SetSpeed(0d);
                doorSteps.SetApplyFootIK(false);
                doorSteps.SetApplyPlayableIK(false);
                graph.Connect(locomotionMixer, 0, doorStepLayer, 0);
                graph.Connect(doorSteps, 0, doorStepLayer, 1);
                doorStepLayer.SetInputWeight(0, 1f);
                doorStepLayer.SetLayerMaskFromAvatarMask(1, doorStepMask);
                graph.GetOutput(0).SetSourcePlayable(doorStepLayer);
            }
            if (authoredActionWeight == 0f) doorSteps.SetTime(walkPlayable.GetTime());
            float clipTime = (float)doorSteps.GetTime() + signedMetres * activeWalkClip.length / walkCycleMetres;
            doorSteps.SetTime(Mathf.Repeat(clipTime, activeWalkClip.length));
            doorStepLayer.SetInputWeight(1, delta > 0f ? Mathf.Clamp01(Mathf.Abs(signedMetres) / (delta * .65f)) : 0f);
            ApplyAuthoredAction(character.GetClip(VillageResidentAction.DoorOpen),
                seconds / VillageResidentPresentation.DoorDurationSeconds, 1f);
        }

        public void ClearAuthoredAction()
        {
            if (!IsInitialized || !locomotionMixer.IsValid())
            {
                return;
            }

            FlushPendingEvaluation();
            if (doorStepLayer.IsValid()) doorStepLayer.SetInputWeight(1, 0f);
            authoredActionWeight = 0f;
            ApplyMixerWeights();
            EvaluateGraph(0f);
        }

        private void ApplyMixerWeights()
        {
            float baseWeight = 1f - authoredActionWeight;
            if (IsSeated)
            {
                locomotionMixer.SetInputWeight(0, 0f);
                locomotionMixer.SetInputWeight(1, 0f);
                if (hasSitPlayable)
                {
                    locomotionMixer.SetInputWeight(2, baseWeight);
                }
            }
            else
            {
                locomotionMixer.SetInputWeight(
                    0,
                    (1f - WalkWeight) * baseWeight);
                locomotionMixer.SetInputWeight(
                    1,
                    WalkWeight * baseWeight);
                if (hasSitPlayable)
                {
                    locomotionMixer.SetInputWeight(2, 0f);
                }
            }

            if (authoredActionInputIndex >= 0)
            {
                locomotionMixer.SetInputWeight(
                    authoredActionInputIndex,
                    hasAuthoredActionPlayable
                        ? authoredActionWeight
                        : 0f);
            }
        }

        public void Advance(float deltaTime, bool moving)
        {
            Advance(deltaTime, moving, false);
        }

        public void Advance(
            float deltaTime,
            bool moving,
            bool immediately)
            => Advance(deltaTime, moving, immediately, null);

        internal void SetChildRunning(bool running)
        {
            if (running == ChildRunning || !IsInitialized) return;
            if (!childRun.IsValid())
            {
                childWalk = walkPlayable;
                childRun = AnimationClipPlayable.Create(graph, CityFairChildActions.GetClip(CityFairChildAction.StreetRun));
                childRun.SetApplyFootIK(false);
                childRun.SetApplyPlayableIK(false);
                childRun.SetSpeed(0d);
            }
            FlushPendingEvaluation();
            float phase = Mathf.Repeat(WalkCycle, 1f);
            graph.Disconnect(locomotionMixer, 1);
            walkPlayable = running ? childRun : childWalk;
            activeWalkClip = walkPlayable.GetAnimationClip();
            walkCycleMetres = running ? CityFairChildActions.RunCycleMetres : CityFairChildActions.StreetCycleMetres;
            walkPlayable.SetTime(phase * activeWalkClip.length);
            graph.Connect(walkPlayable, 0, locomotionMixer, 1);
            ChildRunning = running;
            ApplyMixerWeights();
        }

        internal void AdvanceTravelled(float deltaTime, bool moving, Vector3 displacement)
        {
            if (PassingDisplacement.sqrMagnitude > .0000001f)
            {
                displacement += PassingDisplacement;
                moving = displacement.sqrMagnitude > .0000001f;
                PassingDisplacement = default;
            }
            Advance(deltaTime, moving, false, displacement);
        }

        private void Advance(float deltaTime, bool moving, bool immediately, Vector3? displacement)
        {
            if (!IsInitialized)
            {
                return;
            }

            float safeDeltaTime = SanitizeDeltaTime(deltaTime);
            SetMoving(IsSeated || IsStandingInBus ? false : moving, immediately);
            if (walkCycleMetres > 0f && IsMoving && safeDeltaTime > 0f)
            {
                float clipSeconds = safeDeltaTime * animationSpeed;
                if (displacement.HasValue)
                {
                    Vector3 planar = displacement.Value;
                    planar.y = 0f;
                    float distance = planar.magnitude;
                    clipSeconds = IsFinite(distance) ? activeWalkClip.length * distance / walkCycleMetres : 0f;
                }
                // Accumulate before the render interval gate so distant walkers
                // consume all of their travel when the pose is next evaluated.
                pendingWalkSeconds += IsScolding ? -clipSeconds : clipSeconds;
            }
            if (!immediately &&
                Mathf.Abs(WalkWeight - targetWalkWeight) > 0.0001f)
            {
                WalkWeight = Mathf.MoveTowards(
                    WalkWeight,
                    targetWalkWeight,
                    safeDeltaTime / LocomotionBlendDuration);
                ApplyMixerWeights();
            }

            pendingEvaluationTime += safeDeltaTime;
            // Travel and blend weights above still advance. ResumeVisiblePose
            // samples the accumulated gait before the next visible camera pass.
            if (!immediately && ordinaryStreetWalk && streetDetail.Outside && !IsSeated && !RequiresLiveStreetPose)
                return;
            float interval = IsFinite(MinimumEvaluationInterval)
                ? Mathf.Max(0f, MinimumEvaluationInterval) : 0f;
            if (!immediately && !IsSeated && authoredActionWeight <= 0f &&
                interval > 0f && pendingEvaluationTime < interval)
                return;

            float elapsed = pendingEvaluationTime;
            pendingEvaluationTime = 0f;
            EvaluateAnimation(elapsed);
        }

        private void FlushPendingEvaluation()
        {
            if (pendingEvaluationTime <= 0f) return;
            float elapsed = pendingEvaluationTime;
            pendingEvaluationTime = 0f;
            EvaluateAnimation(elapsed);
        }

        internal void ResumeVisiblePose()
        {
            if (!ordinaryStreetWalk || pendingEvaluationTime <= 0f || !IsInitialized || !isActiveAndEnabled) return;
            Animator animator = registry.Animator;
            var culling = animator.cullingMode;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            try { FlushPendingEvaluation(); }
            finally { animator.cullingMode = culling; }
        }

        private Transform[] seatTransitionBones;
        private Quaternion[] seatTransitionStart;
        private Vector3 seatTransitionRoot;
        private float seatTransitionTime, seatTransitionDuration;

        internal void BeginGroundSeatTransition(float seconds)
        {
            if (seatTransitionBones == null)
            {
                var bones = new HashSet<Transform>();
                foreach (var renderer in registry.Renderers)
                    if (renderer is SkinnedMeshRenderer skin)
                        foreach (Transform bone in skin.bones)
                            if (bone && bone != registry.ModelRoot) bones.Add(bone);
                seatTransitionBones = new Transform[bones.Count];
                bones.CopyTo(seatTransitionBones);
                seatTransitionStart = new Quaternion[bones.Count];
            }
            for (int i = 0; i < seatTransitionBones.Length; i++)
                seatTransitionStart[i] = seatTransitionBones[i].localRotation;
            seatTransitionRoot = registry.ModelRoot.localPosition;
            seatTransitionTime = 0f;
            seatTransitionDuration = seconds;
        }

        internal void CancelGroundSeatTransition() => seatTransitionDuration = 0f;

        private void BlendGroundSeatTransition(float elapsed)
        {
            if (seatTransitionDuration <= 0f) return;
            seatTransitionTime += elapsed;
            float blend = Mathf.SmoothStep(0f, 1f, seatTransitionTime / seatTransitionDuration);
            registry.ModelRoot.localPosition = Vector3.Lerp(seatTransitionRoot, registry.ModelRoot.localPosition, blend);
            for (int i = 0; i < seatTransitionBones.Length; i++)
            {
                Transform bone = seatTransitionBones[i];
                bone.localRotation = Quaternion.Slerp(seatTransitionStart[i], bone.localRotation, blend);
            }
            if (blend >= 1f) seatTransitionDuration = 0f;
        }

        private void EvaluateAnimation(float elapsed)
        {
            if (IsRestingAtRail)
            {
                railRest.RestoreBones();
                railRest.Apply(elapsed);
            }
            else
            {
                EvaluateGraph(elapsed);
                BlendGroundSeatTransition(elapsed);
                attention.Apply(elapsed);
                ApplyBusArrivalPose();
                ApplyStreetShoulder(elapsed);
                if (IsScolding)
                {
                    scoldingArm ??= new CityStreetArmPose(registry, left: true);
                    scoldingArm.Scold(scoldSeconds);
                }
            }
            carrier?.Apply(elapsed);
            LastAdvanceDeltaTime = elapsed;
            Advanced?.Invoke(elapsed);
        }

        public void Shutdown()
        {
            carrier?.Release();
            ResetStreetMotion();
            streetDetail?.Dispose();
            streetDetail = null;
            streetGait?.Dispose();
            streetGait = null;
            if (!IsInitialized && !graph.IsValid())
            {
                return;
            }

            EndGreeting();
            EndGust();
            ResetPass();
            ClearBusArrival();
            streetArm = null;
            railRest?.Release();
            if (doorStepMask != null)
            {
                if (Application.isPlaying) Destroy(doorStepMask);
                else DestroyImmediate(doorStepMask);
                doorStepMask = null;
            }
            standing?.Release();
            seatedPose?.Release();
            CancelGroundSeatTransition();
            RestoreModelBasePosition();
            if (graph.IsValid())
            {
                graph.Destroy();
            }

            ChildRunning = false;
            IsInitialized = false;
            IsMoving = false;
            walkingThroughBusDoor = false;
            seatAnchor = null;
            seatedRide = null;
            hasSitPlayable = false;
            hasAuthoredActionPlayable = false;
            authoredActionClip = null;
            authoredActionInputIndex = -1;
            authoredActionWeight = 0f;
            WalkWeight = 0f;
            targetWalkWeight = 0f;
            pendingEvaluationTime = 0f;
            pendingWalkSeconds = 0f;
            MinimumEvaluationInterval = 0f;
            archetypeGroundTrim = 0f;
            archetypeGroundTrimResolved = false;
            legLayer.Dispose();
            legLayerBound = false;
            heroNotice.Reset();
            attentionPeer = null;
            attention.Unbind();
            registry = null;
            Advanced = null;
        }

        private void BuildGraph(Animator animator)
        {
            graph = PlayableGraph.Create(
                $"City Pedestrian {GetEntityId()}");
            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            hasSitPlayable = registry.SitClip != null;
            authoredActionInputIndex = hasSitPlayable ? 3 : 2;
            locomotionMixer = AnimationMixerPlayable.Create(
                graph,
                authoredActionInputIndex + 1);
            // Which pair this body lives on. ROAMING is the ambient one
            // where a design declares it and the ordinary slots otherwise: a
            // promoted resident walks the street on the shared citizen gait
            // while its PLACED copy goes on beating a carpet or holding a
            // gate.
            //
            // Cached, and not only for speed: `ConfigureCycle` seeds the
            // phase off a clip length, and it used to read `registry.IdleClip`
            // while the playable had been built from `RoamingIdleClip`. For
            // the babushka that pushed a `phase x 4.0 s` seek into a `2.0 s`
            // clip - it wrapped instead of erroring, quietly aliasing the
            // phase spread the director asks for so that bodies meant to be
            // out of step were not.
            activeIdleClip = clipSource == CityPedestrianClipSource.Placed
                ? registry.IdleClip
                : registry.RoamingIdleClip;
            activeWalkClip = clipSource == CityPedestrianClipSource.Placed
                ? registry.WalkClip
                : registry.RoamingWalkClip;
            idlePlayable = AnimationClipPlayable.Create(
                graph,
                activeIdleClip);
            walkPlayable = AnimationClipPlayable.Create(
                graph,
                activeWalkClip);
            idlePlayable.SetApplyFootIK(false);
            idlePlayable.SetApplyPlayableIK(false);
            walkPlayable.SetApplyFootIK(false);
            walkPlayable.SetApplyPlayableIK(false);
            graph.Connect(idlePlayable, 0, locomotionMixer, 0);
            graph.Connect(walkPlayable, 0, locomotionMixer, 1);
            locomotionMixer.SetInputWeight(0, 1f);
            locomotionMixer.SetInputWeight(1, 0f);
            if (hasSitPlayable)
            {
                sitPlayable = AnimationClipPlayable.Create(
                    graph,
                    registry.SitClip);
                sitPlayable.SetApplyFootIK(false);
                sitPlayable.SetApplyPlayableIK(false);
                graph.Connect(sitPlayable, 0, locomotionMixer, 2);
                locomotionMixer.SetInputWeight(2, 0f);
            }
            locomotionMixer.SetInputWeight(authoredActionInputIndex, 0f);

            AnimationPlayableOutput output =
                AnimationPlayableOutput.Create(
                    graph,
                    "City Pedestrian Animator",
                    animator);
            output.SetSourcePlayable(locomotionMixer);
            graph.Play();
        }

        private void EnsureAuthoredActionPlayable(AnimationClip clip)
        {
            if (hasAuthoredActionPlayable && authoredActionClip == clip)
            {
                return;
            }

            if (hasAuthoredActionPlayable)
            {
                graph.Disconnect(
                    locomotionMixer,
                    authoredActionInputIndex);
                authoredActionPlayable.Destroy();
                hasAuthoredActionPlayable = false;
                authoredActionClip = null;
            }

            authoredActionPlayable = AnimationClipPlayable.Create(
                graph,
                clip);
            authoredActionPlayable.SetApplyFootIK(false);
            authoredActionPlayable.SetApplyPlayableIK(false);
            authoredActionPlayable.SetSpeed(0d);
            graph.Connect(
                authoredActionPlayable,
                0,
                locomotionMixer,
                authoredActionInputIndex);
            authoredActionClip = clip;
            hasAuthoredActionPlayable = true;
        }

        private bool SampleStreetGait(float deltaTime)
        {
            if (!ordinaryStreetWalk || streetChild || !streetDetail.DistantPose || WalkWeight != 1f ||
                !IsMoving || RequiresLiveStreetPose || IsSeated || UseAuthoredFloor || StreetCargo != CityWalkerLoad.None ||
                clipSource != CityPedestrianClipSource.Roaming || walkPlayable.GetSpeed() != 0d ||
                locomotionMixer.GetInputWeight(1) != 1f || doorStepLayer.IsValid()) return false;
            streetGait ??= new CityStreetGait(registry, activeWalkClip);
            if (!streetGait.Sample(graph, walkPlayable)) return false;
            // The gait already consumed the exact travelled distance. Keep
            // the other clocks advancing through a later blend or seat change.
            idlePlayable.SetTime(idlePlayable.GetTime() + deltaTime * idlePlayable.GetSpeed());
            if (hasSitPlayable) sitPlayable.SetTime(sitPlayable.GetTime() + deltaTime * sitPlayable.GetSpeed());
            return true;
        }

        private void EvaluateGraph(float deltaTime, bool preserveAuthoredContacts = false)
        {
            if (!graph.IsValid())
            {
                return;
            }

            carrier?.Restore();
            RestoreModelBasePosition();
            streetArm?.Restore();
            scoldingArm?.Restore();
            passingLeft?.Restore();
            passingRight?.Restore();
            standing?.RestoreBones();
            seatedPose?.RestoreBones();
            legLayer.Restore();
            RestoreStreetShoulder();
            RestoreBusArrivalPose();
            attention.Restore();
            if (pendingWalkSeconds != 0f)
            {
                walkPlayable.SetTime(walkPlayable.GetTime() + pendingWalkSeconds);
                pendingWalkSeconds = 0f;
            }
            if (preserveAuthoredContacts || !SampleStreetGait(deltaTime)) graph.Evaluate(deltaTime);
            if (streetBlink != null)
            {
                streetBlinkPhase += deltaTime;
                if (streetBlinkPhase >= blinkPeriod)
                {
                    streetBlinkPhase = Mathf.Repeat(streetBlinkPhase, blinkPeriod);
                    blinkPeriod = StreetBlinkPeriod + .84f * Mathf.Sin((float)idlePlayable.GetTime() * .83f + bodyPhase);
                }
                // Keep the atlas switch discrete. Wet lashes linger slightly longer.
                float lidTime = .116f + .039f * CityWetSurfaceRegistry.CurrentWetness;
                streetBlink.SetEyesClosed(Pass.Flinching || streetBlinkPhase >= blinkPeriod - lidTime);
            }
            if (preserveAuthoredContacts || IsInBus || UseAuthoredFloor || authoredActionWeight > 0f)
                legLayer.ResetSupport();
            if (preserveAuthoredContacts) return;
            if (IsStandingInBus)
            {
                standing.Apply();
                return;
            }
            if (IsSeated)
            {
                AlignPelvisToSeat();
                if (seatedPose != null && seatedPose.IsBound) seatedPose.Apply(deltaTime);
                return;
            }

            if (walkingThroughBusDoor || UseAuthoredFloor)
            {
                // The scripted root carries the pavement, threshold and aisle
                // heights. Keep the clip's relative foot lift and put the
                // supporting shoe on that path, above the road collider.
                if (legLayerBound && legLayer.TryGetRenderedSoleHeight(out float plantedSole))
                    registry.ModelRoot.position += Vector3.up * (transform.position.y - plantedSole);
                else GroundFeetToPresentationRoot();
                return;
            }

            bool free = resident != null && authoredActionWeight <= 0f && !IsRestingAtRail && !IsScolding;
            if (free)
            {
                detail = Mathf.MoveTowards(detail, detailTarget, deltaTime * 4f);
                float seconds = (float)idlePlayable.GetTime();
                bool gesture = StreetCargo == CityWalkerLoad.None && !RespondingToGust && !GreetingPartner && !busArrivalTarget &&
                    StreetShoulderTurn == 0f && WalkWeight < 1f;
                if (streetChild) ApplyChildRhythm(seconds);
                else resident.ApplyPosture(seconds, WalkCycle, WalkWeight, 1f, detail, gesture);
                if (deltaTime > 0f)
                {
                    float change = Mathf.Clamp((WalkWeight - previousWalk) / deltaTime, -6f, 6f);
                    approachLean = Mathf.Lerp(approachLean, .63f * change, 1f - Mathf.Exp(-11f * deltaTime));
                    previousWalk = WalkWeight;
                }
                if (Mathf.Abs(approachLean) > .01f)
                {
                    if (!shoulderSpine) shoulderSpine = CityPedestrianHandProps.FindSocket(registry.ModelRoot, "spine");
                    if (shoulderSpine) shoulderSpine.rotation = Quaternion.AngleAxis(approachLean, transform.right) *
                        shoulderSpine.rotation;
                }
            }

            if (legLayerBound && !registry.PreservesAirborneMotion)
            {
                ApplyLegLayer(deltaTime);
                return;
            }

            GroundFeetToPresentationRoot();
        }

        /// <summary>
        /// A seated design must not be sole-pinned: its boots leave the ground
        /// plane the pin measures against, so the pin would drag the whole
        /// model down until the feet touched the cabin floor. Every walker
        /// shares the hero's rest pelvis, so aligning that one bone to the
        /// cushion seats all four riding proportions with the same rule.
        /// </summary>
        private void AlignPelvisToSeat()
        {
            if (registry == null ||
                registry.ModelRoot == null ||
                registry.PelvisAnchor == null ||
                seatAnchor == null ||
                seatedRide == null)
            {
                return;
            }

            // The sprung cushion may tilt after the pedestrian's animation
            // tick. Keep the whole seated body on its plane, including both
            // hips, and retain the model's imported facing convention.
            Transform model = registry.ModelRoot;
            Vector3 seatUp = seatAnchor.TransformDirection(seatLocalUp).normalized;
            Quaternion baseRotation = model.parent != null
                ? model.parent.rotation * modelBaseLocalRotation
                : modelBaseLocalRotation;
            model.rotation = Quaternion.FromToRotation(
                transform.up, seatUp) * baseRotation;
            Vector3 forward = Vector3.ProjectOnPlane(
                transform.forward, seatUp).normalized;
            bool supported = seatedPose != null && seatedPose.IsBound;
            if (supported)
            {
                model.rotation = seatedPose.Basis * Quaternion.Inverse(transform.rotation) * baseRotation;
                forward = seatedPose.Basis * Vector3.forward;
            }
            float statureRatio = defaultBodyShape != null ? defaultBodyShape.HeightRatio : 1f;
            Vector3 target = seatAnchor.position +
                (seatUp * (seatedRide.SeatLift * statureRatio)) +
                forward * (supported ? seatedPose.PelvisForward : -seatedRide.SeatBackOffset * statureRatio);
            registry.ModelRoot.position +=
                target - registry.PelvisAnchor.position;
        }

        // The passenger controller moves its root after the bus has moved,
        // later than the pedestrian animation tick. Reapply only the contact;
        // advancing the graph here would tick animation and effects twice.
        internal void SynchronizeSeatContact()
        {
            if (IsStandingInBus) standing.FollowFloor();
            if (IsInitialized && IsSeated)
            {
                AlignPelvisToSeat();
                if (seatedPose != null && seatedPose.IsBound)
                    registry.ModelRoot.position += seatedPose.Basis * Vector3.up * seatedPose.Correction;
            }
        }

        private void GroundFeetToPresentationRoot()
        {
            if (registry == null || registry.ModelRoot == null)
            {
                return;
            }

            if (!TryGetGroundingHeight(out float lowestFoot))
            {
                return;
            }

            // An airborne design authors its own vertical arc, proved grounded
            // at its landing frames by the deterministic generator, so pinning
            // its lowest sole every frame would erase the hop. It is lowered
            // by one declared constant instead. The lift being cancelled comes
            // from retargeting a squat skeleton through the hero's shared
            // Generic Avatar rather than from the clip, so no measurement of
            // the clip can predict it and the archetype declares it directly.
            if (registry.PreservesAirborneMotion)
            {
                float trim = GetArchetypeGroundTrim();
                if (trim != 0f)
                {
                    registry.ModelRoot.position -= Vector3.up * trim;
                }

                return;
            }

            if (!groundedFootHeightOffsetCaptured)
            {
                groundedFootHeightOffset =
                    lowestFoot - transform.position.y;
                groundedFootHeightOffsetCaptured = true;
            }

            float targetFootHeight = transform.position.y +
                                     groundedFootHeightOffset;
            registry.ModelRoot.position += Vector3.up *
                (targetFootHeight - lowestFoot);
        }

        private float GetArchetypeGroundTrim()
        {
            if (!archetypeGroundTrimResolved)
            {
                archetypeGroundTrim =
                    registry != null &&
                    CityPedestrianResources.TryGetArchetype(
                        registry.DesignId,
                        out CityPedestrianArchetype archetype)
                        ? archetype.GroundTrim
                        : 0f;
                archetypeGroundTrimResolved = true;
            }

            return archetypeGroundTrim;
        }

        private void RestoreModelBasePosition()
        {
            if (registry != null && registry.ModelRoot != null)
            {
                registry.ModelRoot.localPosition = modelBaseLocalPosition;
                registry.ModelRoot.localRotation = modelBaseLocalRotation;
            }
        }

        private void OnDisable()
        {
            carrier?.Release();
            ResetPass();
            ResetStreetMotion();
            RoadContact.Clear();
            if (streetBlink != null) streetBlink.SetEyesClosed(false);
            railRest?.Release();
            walkingThroughBusDoor = false;
            standing?.Release();
            seatedPose?.Release();
            IsMoving = false;
            WalkWeight = 0f;
            targetWalkWeight = 0f;
            pendingEvaluationTime = 0f;
            pendingWalkSeconds = 0f;
            MinimumEvaluationInterval = 0f;
            authoredActionWeight = 0f;
            if (locomotionMixer.IsValid())
            {
                ApplyMixerWeights();
            }

            legLayer.Restore();
            ClearAttention();
            RestoreModelBasePosition();
        }

        private void OnDestroy()
        {
            Shutdown();
        }

        private bool TryGetGroundingHeight(out float height)
        {
            height = float.PositiveInfinity;
            IncludeHeight(registry.LeftFootAnchor, ref height);
            IncludeHeight(registry.RightFootAnchor, ref height);
            return !float.IsPositiveInfinity(height);
        }

        /// <summary>
        /// Adopts the hero's leg layer for this walker: pelvis, thigh, shin
        /// and foot bones found by the names every humanoid rig in the
        /// project shares, boot soles from the renderer bindings. A rig
        /// missing any of them keeps the legacy whole-model pin.
        /// </summary>
        private void BindLegLayer(Player3DFootGroundProbe.SoleBuffer soleBuffer)
        {
            legLayerBound = false;
            if (registry == null ||
                registry.Animator == null ||
                registry.PelvisAnchor == null ||
                registry.PreservesAirborneMotion)
            {
                return;
            }

            Transform bones = registry.Animator.transform;
            Transform leftThigh = FindBone(bones, "thigh.L");
            Transform leftShin = FindBone(bones, "shin.L");
            Transform leftFoot = registry.LeftFootAnchor != null
                ? registry.LeftFootAnchor
                : FindBone(bones, "foot.L");
            Transform rightThigh = FindBone(bones, "thigh.R");
            Transform rightShin = FindBone(bones, "shin.R");
            Transform rightFoot = registry.RightFootAnchor != null
                ? registry.RightFootAnchor
                : FindBone(bones, "foot.R");
            if (leftThigh == null || leftShin == null || leftFoot == null ||
                rightThigh == null || rightShin == null || rightFoot == null)
            {
                return;
            }

            CollectSoleRenderers(
                out List<SkinnedMeshRenderer> leftSoles,
                out List<SkinnedMeshRenderer> rightSoles);
            legLayer.Bind(
                null,
                transform,
                registry.PelvisAnchor,
                null,
                null,
                null,
                leftThigh,
                leftShin,
                leftFoot,
                rightThigh,
                rightShin,
                rightFoot,
                Player3DFootGroundProbe.Create(
                    leftSoles,
                    rightSoles,
                    transform,
                    soleBuffer));
            legLayer.Calibrate();
            legLayerBound = legLayer.HasGroundedFootHeightOffset;
            if (!legLayerBound)
            {
                legLayer.Dispose();
            }
        }

        /// <summary>
        /// The head anchor every pedestrian registry carries and the neck
        /// above the chest, by the name every humanoid rig in the project
        /// shares. A rig without a head keeps its head still; one without a
        /// neck turns the head alone. The glance is measured against this
        /// presentation's own facing, which the actor keeps aligned with
        /// its root.
        /// </summary>
        private void BindAttentionBones()
        {
            attention.Bind(
                transform,
                registry != null ? registry.HeadAnchor : null,
                registry != null ? registry.Animator : null);
        }

        private void ApplyChildRhythm(float seconds)
        {
            Transform head = registry.HeadAnchor;
            if (!head || detail <= 0f) return;
            float turn = (1f - WalkWeight) * Mathf.Sin(seconds * 1.7f + bodyPhase) * 6f;
            float spring = WalkWeight * Mathf.Sin(WalkCycle * 12.56637f - .45f) * 2f;
            head.rotation = Quaternion.AngleAxis(turn * detail, transform.up) *
                Quaternion.AngleAxis(spring * detail, transform.right) * head.rotation;
        }

        private void ApplyLegLayer(float deltaTime)
        {
            bool measured = resident != null && !streetChild && !IsScolding && authoredActionWeight <= 0f;
            float plant = 1f, leftPlant = 1f, rightPlant = 1f;
            if (WalkWeight > 0.0001f &&
                walkPlayable.IsValid() &&
                activeWalkClip != null &&
                activeWalkClip.length > 0.0001f)
            {
                PlayerFootPlacementRules.FootPlantAmounts(
                    WalkCycle,
                    false,
                    0.68f,
                    out float left,
                    out float right);
                plant = Mathf.Lerp(
                    1f,
                    PlayerFootPlacementRules.CombinedPlant(left, right),
                    WalkWeight);
                leftPlant = measured ? Mathf.Lerp(1f, left, WalkWeight) : plant;
                rightPlant = measured ? Mathf.Lerp(1f, right, WalkWeight) : plant;
            }

            legLayer.TrackSupport(Player3DLocomotionState.Walk, Mathf.Repeat(WalkCycle, 1f), 0f,
                measured ? WalkWeight : 0f, deltaTime);
            legLayer.Apply(
                new Player3DProceduralLayerInput(
                    true,
                    0f,
                    0f,
                    0f,
                    0f,
                    0f,
                    0f,
                    0f,
                    0f,
                    leftPlant,
                    rightPlant,
                    0f,
                    false,
                    WalkWeight > 0.5f),
                deltaTime);
        }

        /// <summary>
        /// The boot soles the leg layer probes, by the names every rig in
        /// the project gives them: a library design's `LeftBootSole` /
        /// `ShoeSole.L`, a default NPC's equipped `CLO_Boot_*Sole.L`. Read
        /// from the registry's renderer list rather than its palette
        /// bindings, because a population body binds no palette - its
        /// wardrobe owns the colours - and its visible renderers are the
        /// garments the population equipped.
        /// </summary>
        private void CollectSoleRenderers(
            out List<SkinnedMeshRenderer> leftSoles,
            out List<SkinnedMeshRenderer> rightSoles)
        {
            leftSoles = new List<SkinnedMeshRenderer>();
            rightSoles = new List<SkinnedMeshRenderer>();
            IReadOnlyList<Renderer> renderers = registry.Renderers;
            bool child = DefaultNpcCatalog.IsStreetChild(registry.DesignId);
            for (int index = 0; index < renderers.Count; index++)
            {
                if (!(renderers[index] is SkinnedMeshRenderer skinned))
                {
                    continue;
                }

                string rendererName = skinned.name ?? string.Empty;
                if (rendererName.IndexOf("LeftBootSole", StringComparison.Ordinal) >= 0 ||
                    rendererName.EndsWith("Sole.L", StringComparison.Ordinal) ||
                    child && rendererName.EndsWith("Boots.L", StringComparison.Ordinal))
                {
                    leftSoles.Add(skinned);
                }
                else if (rendererName.IndexOf("RightBootSole", StringComparison.Ordinal) >= 0 ||
                         rendererName.EndsWith("Sole.R", StringComparison.Ordinal) ||
                         child && rendererName.EndsWith("Boots.R", StringComparison.Ordinal))
                {
                    rightSoles.Add(skinned);
                }
            }
        }

        private static Transform FindBone(Transform root, string boneName)
        {
            if (root == null)
            {
                return null;
            }

            if (root.name == boneName)
            {
                return root;
            }

            for (int index = 0; index < root.childCount; index++)
            {
                Transform found = FindBone(root.GetChild(index), boneName);
                if (found != null)
                {
                    return found;
                }
            }

            return null;
        }

        private static void IncludeHeight(
            Transform anchor,
            ref float lowestHeight)
        {
            if (anchor != null && IsFinite(anchor.position.y))
            {
                lowestHeight = Mathf.Min(
                    lowestHeight,
                    anchor.position.y);
            }
        }

        private static float SanitizeDeltaTime(float deltaTime)
        {
            return IsFinite(deltaTime)
                ? Mathf.Max(0f, deltaTime)
                : 0f;
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        private float GetMinimumAnimationSpeed()
        {
            return registry != null &&
                   CityPedestrianResources.TryGetArchetype(
                       registry.DesignId,
                       out CityPedestrianArchetype archetype)
                ? archetype.MinimumAnimationSpeed
                : CityPedestrianPlanner.MinimumAnimationSpeed;
        }

        private float GetMaximumAnimationSpeed()
        {
            return registry != null &&
                   CityPedestrianResources.TryGetArchetype(
                       registry.DesignId,
                       out CityPedestrianArchetype archetype)
                ? archetype.MaximumAnimationSpeed
                : CityPedestrianPlanner.MaximumAnimationSpeed;
        }
    }
}
