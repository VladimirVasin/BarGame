using System;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace BarPromenade
{
    /// <summary>
    /// Drives one drying-yard babushka: a single authored loop —
    /// BabushkaBeat for the two carpet beaters, BabushkaSmoke for the
    /// strolling smoker — through a small manual PlayableGraph,
    /// exactly like the yard wheelchair. A beater also owns her
    /// carpet's reaction: around the authored strike moment the hung
    /// cloth receives a short acceleration pulse away from her. The
    /// smoker walks her corridor back and forth, turning at the ends,
    /// while her loop keeps gesturing. The body ships empty-handed;
    /// this attaches the one hand prop her role holds (the beater or
    /// the cigarette) through <see cref="CityPedestrianHandProps"/>.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DryingYardBabushkaPresentation : MonoBehaviour
    {
        /// <summary>A hitch longer than this advances the loop by a
        /// bounded step instead of teleporting mid-swing.</summary>
        public const float MaximumStepSeconds = 0.1f;

        /// <summary>Normalized moment of BabushkaBeat's authored
        /// carpet contact.</summary>
        public const float StrikeNormalizedTime = 0.28f;

        /// <summary>How long the strike pulse shakes the carpet.</summary>
        public const float StrikePulseSeconds = 0.16f;

        /// <summary>Peak cloth acceleration of one strike, away from
        /// the beater.</summary>
        public const float StrikePulseAcceleration = 16f;

        private const float TurnDegreesPerSecond = 220f;

        private CityPedestrianHandPropRegistry heldProp;

        private PlayableGraph graph;
        private AnimationClipPlayable playable;
        private float playbackSpeed = 1f;
        private bool hasGraph;

        private Cloth carpet;
        private Renderer litTip;
        private float nextWisp;
        private CourtyardPortrait portrait;
        private float expressionClock;
        private int yardSlot;
        private Transform upperArm, forearm, hand, mouth;
        private Transform leftUpper, leftForearm, leftHand;
        private Quaternion leftPalm;
        private Vector3 filterOffset;
        private Quaternion handFrame;
        private Vector3 strikeDirection;
        private float previousNormalizedTime;
        private float strikePulseRemaining;

        private Vector3 pathStart;
        private Vector3 pathEnd;
        private float moveSpeed;
        private float pathLength;
        private float pathDistance;
        private bool strolls;

        public bool IsInitialized { get; private set; }
        public DryingYardBabushkaRole Role { get; private set; }
        public AnimationClip ActiveClip { get; private set; }
        public Cloth Carpet => carpet;
        public bool Strolls => strolls;
        public int StrikeCount { get; private set; }

        /// <summary>The one hand prop this role holds: the carpet beater
        /// for a beater, the cigarette for the smoker. Null before
        /// <see cref="Initialize"/> and after release.</summary>
        public CityPedestrianHandPropRegistry HeldProp => heldProp;

        /// <summary>
        /// Raised at the authored frame where the beater actually meets the
        /// cloth. Positional audio and other reactions subscribe to the real
        /// action instead of guessing from an ambience timer.
        /// </summary>
        public event Action<DryingYardBabushkaPresentation> StrikeOccurred;

        public void Initialize(
            CityPedestrianAssetRegistry registry,
            DryingYardBabushkaStance stance)
        {
            if (registry == null)
            {
                throw new ArgumentNullException(nameof(registry));
            }

            if (registry.Animator == null)
            {
                throw new InvalidOperationException(
                    "The babushka prefab has no Animator.");
            }

            // Idle slot carries the smoking stroll, walk slot the
            // beating loop — the same mapping the art build declares.
            AnimationClip clip =
                stance.Role == DryingYardBabushkaRole.CarpetBeater
                    ? registry.WalkClip
                    : registry.IdleClip;
            if (clip == null)
            {
                throw new InvalidOperationException(
                    "The babushka prefab is missing its " +
                    $"{stance.Role} loop.");
            }

            Role = stance.Role;
            ActiveClip = clip;
            playbackSpeed = Mathf.Max(0.05f, stance.PlaybackSpeed);
            registry.ApplyPaletteVariant(stance.PaletteVariant);
            // The variant is a tint within a tenth of one, so all three
            // women wore the same dark dress at the same frame. Each
            // slot now owns a real scarf, robe and apron.
            registry.ApplyOutfit(
                CityBabushkaOutfits.ForYardSlot(stance.PaletteVariant));
            yardSlot = stance.PaletteVariant;
            portrait = new CourtyardPortrait(registry, yardSlot);
            AttachHeldProp(registry, stance.Role);
            if (heldProp && stance.Role != DryingYardBabushkaRole.CarpetBeater)
            {
                litTip = heldProp.FindRenderer("ACC_CigaretteEmber");
                BindSmokingArm(registry);
            }

            if (stance.Role == DryingYardBabushkaRole.CarpetBeater)
            {
                // The beater shakes exactly the carpet she faces; a
                // missing registration leaves the strike silent
                // rather than broken.
                carpet = CityDryingYardCarpetRegistry.Find(
                    stance.CarpetId);
                strikeDirection = stance.Facing;
                if (carpet == null)
                {
                    GameLog.Warning(
                        "city",
                        "drying_yard_carpet_missing",
                        GameLog.Field(
                            "carpet_id",
                            stance.CarpetId ?? "<null>"));
                }
            }

            strolls = stance.Strolls;
            if (strolls)
            {
                pathStart = stance.Position;
                pathEnd = stance.PathEnd;
                moveSpeed = stance.MoveSpeed;
                pathLength = Vector3.Distance(pathStart, pathEnd);
                pathDistance = 0f;
            }

            graph = PlayableGraph.Create(
                $"Drying Yard Babushka {stance.Role}");
            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            playable = AnimationClipPlayable.Create(graph, clip);
            playable.SetApplyFootIK(false);
            playable.SetApplyPlayableIK(false);
            playable.SetTime(Mathf.Repeat(
                stance.PhaseOffsetSeconds,
                clip.length));
            previousNormalizedTime = NormalizedTime;
            AnimationPlayableOutput
                .Create(graph, "Drying Yard Babushka Pose",
                    registry.Animator)
                .SetSourcePlayable(playable);
            graph.Play();
            graph.Evaluate(0f);
            if (hand) PoseSmokingArm(NormalizedTime);
            hasGraph = true;
            IsInitialized = true;
        }

        /// <summary>The active loop's current normalized 0..1 time.</summary>
        public float NormalizedTime
        {
            get
            {
                if (!playable.IsValid() || ActiveClip == null)
                {
                    return 0f;
                }

                return Mathf.Repeat(
                    (float)playable.GetTime(),
                    ActiveClip.length) / ActiveClip.length;
            }
        }

        private void LateUpdate()
        {
            if (!hasGraph)
            {
                return;
            }

            float step = Mathf.Min(Time.deltaTime, MaximumStepSeconds);
            graph.Evaluate(step * playbackSpeed);
            expressionClock += step;
            float phase = NormalizedTime;
            float effort = yardSlot == 2
                ? Mathf.Clamp01(1.45f - Mathf.Abs(phase - .56f) * 8f)
                : Mathf.Clamp01(1f - Mathf.Abs(phase - StrikeNormalizedTime) * 6f);
            portrait.Apply(expressionClock + yardSlot * .92f, effort * (yardSlot == 0 ? .55f : 1f),
                yardSlot == 2 ? Mathf.Clamp01(1f - Mathf.Abs(phase - .24f) * 8f) : 0f);
            if (Role == DryingYardBabushkaRole.CarpetBeater)
            {
                AdvanceStrikePulse(step);
            }
            else
            {
                if (hand) PoseSmokingArm(phase);
                CityContactAir.Smoulder(litTip, ref nextWisp, false);
            }

            if (strolls)
            {
                AdvanceStroll(step);
            }
        }

        private void BindSmokingArm(CityPedestrianAssetRegistry registry)
        {
            Transform Bone(string name) => CityPedestrianHandProps.FindSocket(registry.ModelRoot, name);
            upperArm = Bone("upper_arm.R");
            forearm = Bone("forearm.R");
            hand = Bone("hand.R");
            mouth = Bone(CityPedestrianHandProps.MouthSocketName);
            leftUpper = Bone("upper_arm.L");
            leftForearm = Bone("forearm.L");
            leftHand = Bone("hand.L");
            Vector3 reach = Bone("SOCKET_Grip.L").position - leftHand.position;
            leftPalm = Quaternion.Inverse(Quaternion.LookRotation(reach, transform.up)) * leftHand.rotation;
            var (a, b) = FitCigarette(heldProp);
            Vector3 fingers = Bone("SOCKET_Grip.R").position - hand.position;
            filterOffset = Quaternion.Inverse(hand.rotation) * (a - hand.position);
            handFrame = Quaternion.Inverse(Quaternion.LookRotation(b - a, fingers)) * hand.rotation;
        }

        internal static (Vector3 filter, Vector3 tip) FitCigarette(CityPedestrianHandPropRegistry cigarette)
        {
            var paper = cigarette.FindRenderer("ACC_Cigarette").GetComponent<MeshFilter>();
            Bounds bounds = paper.sharedMesh.bounds;
            int axis = bounds.size.x > bounds.size.y ? 0 : 1;
            if (bounds.size.z > bounds.size[axis]) axis = 2;
            Vector3 extent = Vector3.zero;
            extent[axis] = bounds.extents[axis];
            Vector3 a = paper.transform.TransformPoint(bounds.center - extent);
            Vector3 b = paper.transform.TransformPoint(bounds.center + extent);
            Vector3 ember = cigarette.FindRenderer("ACC_CigaretteEmber").bounds.center;
            if ((a - ember).sqrMagnitude < (b - ember).sqrMagnitude) (a, b) = (b, a);
            // Slide only this prop instance along its axis into the sculpted
            // pinch. The root stays exactly at the common cigarette socket.
            Vector3 slide = (a - b).normalized * .065f;
            cigarette.Mount.position += slide;
            return (a + slide, b + slide);
        }

        // The shared socket is ahead of the smaller, pursed mouth. Keep the
        // filter at the lip and the ember outside the scarf through the puff.
        private void PoseSmokingArm(float phase)
        {
            float lift = Mathf.SmoothStep(0, 1, (phase - .34f) / .16f) *
                         (1f - Mathf.SmoothStep(0, 1, (phase - .625f) / .19f));
            Vector3 right = transform.right;
            Vector3 up = transform.up;
            Vector3 outward = mouth.up;
            Vector3 lip = mouth.position - outward * .017f - up * .012f;
            Vector3 rest = upperArm.position + transform.forward * .32f - up * .22f - right * .04f;
            Vector3 filter = Vector3.Lerp(rest, lip, lift) + transform.forward * (.34f * lift * (1f - lift));
            Vector3 direction = Vector3.Lerp(transform.forward - up * .42f, outward + right * .57f - up * .08f, lift);
            Quaternion rotation = Quaternion.LookRotation(direction, up - right * 1.2f) * handFrame;
            Vector3 hint = upperArm.position + right * .24f - up * .32f + transform.forward * .075f;
            LimbTwoBoneIk.Solve(upperArm, forearm, hand, filter - rotation * filterOffset, rotation, hint);

            // Bring the free hand forward for the short chopping gesture.
            float beat = Mathf.Clamp01(1f - Mathf.Abs(phase - .31f) * 5f);
            Vector3 forward = transform.forward;
            Vector3 target = leftUpper.position + forward * (.32f + .10f * beat) -
                             up * (.30f - .10f * beat) + right * .065f;
            Quaternion palm = Quaternion.LookRotation(forward - up * (.42f - .40f * beat), up) * leftPalm;
            LimbTwoBoneIk.Solve(leftUpper, leftForearm, leftHand, target, palm,
                leftUpper.position - right * .18f - up * .36f);
        }

        private void OnDestroy()
        {
            if (carpet != null)
            {
                carpet.externalAcceleration = Vector3.zero;
            }

            if (hasGraph && graph.IsValid())
            {
                graph.Destroy();
            }

            hasGraph = false;

            // The prop is a child of her hand socket and dies with the
            // body anyway; detaching here keeps the reference honest for
            // anything still holding this presentation.
            CityPedestrianHandProps.Detach(ref heldProp);
        }

        /// <summary>Fires the carpet pulse when the loop crosses the
        /// authored contact moment and decays it afterwards.</summary>
        private void AdvanceStrikePulse(float deltaTime)
        {
            if (carpet == null)
            {
                return;
            }

            float normalized = NormalizedTime;
            bool crossedStrike =
                previousNormalizedTime <= StrikeNormalizedTime
                    ? normalized >= StrikeNormalizedTime &&
                      previousNormalizedTime < normalized
                    : normalized >= StrikeNormalizedTime &&
                      normalized < previousNormalizedTime;
            if (crossedStrike)
            {
                strikePulseRemaining = StrikePulseSeconds;
                StrikeCount++;
                // The cloth origin is its top seam. Dust leaves the opposite face.
                Vector3 at = carpet.transform.position - Vector3.up * .46f;
                CityContactAir.Dust(at + strikeDirection * .04f, strikeDirection * 1.45f, .39f, 10);
                CityContactAir.Dust(at - strikeDirection * .04f, -strikeDirection, .22f, 4);
                StrikeOccurred?.Invoke(this);
            }

            previousNormalizedTime = normalized;
            if (strikePulseRemaining > 0f)
            {
                strikePulseRemaining -= deltaTime;
                float envelope = Mathf.Clamp01(
                    strikePulseRemaining / StrikePulseSeconds);
                carpet.externalAcceleration =
                    strikeDirection *
                    (StrikePulseAcceleration * envelope);
            }
            else
            {
                carpet.externalAcceleration = Vector3.zero;
            }
        }

        /// <summary>Ping-pong stroll along the corridor with a smooth
        /// turn toward the current travel direction.</summary>
        private void AdvanceStroll(float deltaTime)
        {
            if (pathLength < 0.01f)
            {
                return;
            }

            pathDistance += moveSpeed * deltaTime;
            float wrapped = Mathf.Repeat(pathDistance, pathLength * 2f);
            bool returning = wrapped > pathLength;
            float along = returning
                ? pathLength * 2f - wrapped
                : wrapped;
            Vector3 axis = (pathEnd - pathStart) / pathLength;
            transform.position = pathStart + axis * along;
            Vector3 travel = returning ? -axis : axis;
            transform.rotation = Quaternion.RotateTowards(
                transform.rotation,
                Quaternion.LookRotation(travel, Vector3.up),
                TurnDegreesPerSecond * deltaTime);
        }

        /// <summary>
        /// Attaches exactly the prop this role holds: the two beaters get
        /// the carpet beater and the smoker her cigarette. Attached AFTER
        /// the palette is applied so the prop copies the variant the body
        /// already wears, and replaced rather than stacked if Initialize
        /// is ever run twice on one body.
        /// </summary>
        private void AttachHeldProp(
            CityPedestrianAssetRegistry registry,
            DryingYardBabushkaRole role)
        {
            CityPedestrianHandProps.Detach(ref heldProp);
            heldProp = CityPedestrianHandProps.Attach(
                registry,
                role == DryingYardBabushkaRole.CarpetBeater
                    ? CityPedestrianHandPropId.CarpetBeater
                    : CityPedestrianHandPropId.Cigarette);
        }
    }
}
