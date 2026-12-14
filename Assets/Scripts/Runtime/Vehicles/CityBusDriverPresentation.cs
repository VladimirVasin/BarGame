using System;
using System.Collections.Generic;
using UnityEngine;

namespace BarPromenade
{
    [DisallowMultipleComponent]
    public sealed class CityBusDriverPresentation : MonoBehaviour
    {
        // The front door is slightly aft of the seated eyes. Share this turn
        // between the neck and head while the shoulders stay on the controls.
        public const float MaximumHeadYaw = 74f;
        public const float MaximumHeadPitch = 12f;
        public const float MaximumGripError = 0.02f;
        public const float PlayerFocusFullDistance = 2.25f;
        public const float PlayerFocusZeroDistance = 2.75f;
        public const float MaximumPlayerFocusStretch = 0.10f;
        public const float MaximumNeckStretchRatio = 1.35f;
        public const float BlinkCycleDuration = 3.60f;
        public const float BlinkStartTime = 2.70f;
        public const float BlinkCloseDuration = 0.06f;
        public const float BlinkHoldDuration = 0.07f;
        public const float BlinkOpenDuration = 0.09f;

        /// <summary>
        /// Metres the driver's pelvis bone sits above the cushion anchor.
        /// Clearance includes the upper-thigh surface over the actual
        /// cushion footprint. A hip-only measurement left that surface
        /// three centimetres inside the seat. Pedal targets remain anchored
        /// to the cushion independently of this body placement.
        /// </summary>
        private const float DriverSeatLift = 0.078f;
        // All three uniform trousers sit on the drawn cushion at this
        // height. The measured short coat also clears the backrest.
        private const float DriverSeatBackOffset = 0.010f;
        private const float KneeForwardOffset = 0.30f;
        private const float KneeSideOffset = 0.14f;
        private const float KneeHintLift = 0.10f;
        private const float ReachArcHeight = 0.055f;
        private const float BreathingDegrees = 0.55f;
        private const float BreathingRadiansPerSecond = 1.25f;
        private const float PlayerFocusFallbackEyeHeight = 1.58f;
        private const float PlayerFocusHeadLift = 0.12f;
        private const float PlayerFocusSideInset = 0.15f;
        private const float PlayerFocusEnterSpeed = 3.5f;
        private const float PlayerFocusExitSpeed = 2f;
        private const float EyesClosedThreshold = 0.78f;

        private readonly List<BonePose> baseBonePoses =
            new List<BonePose>(24);

        private CityBusDriverRig registry;
        private CityBusAssetRegistry busRegistry;
        private Transform presentationRoot;
        private CityBusPresentation busPresentation;
        private NpcHandPose fingers;
        private Transform rightIndexTip;
        private Quaternion rightIndexFrame;
        private Vector3 rightIndexOffset;
        private Vector3 leftRimContact, rightRimContact;
        private CityDriverGlance streetGlance;
        private bool crossing;
        internal bool HeroCrossing { set => crossing = value; }
        internal float StreetGlanceWeight => streetGlance.Weight;
        private Transform playerFocusRoot;
        private Transform playerFocusHead;
        private SeatedArmHandAttachment leftHandAttachment;
        private SeatedArmHandAttachment rightHandAttachment;
        private Quaternion leftFootRotationInDriver;
        private Quaternion rightFootRotationInDriver;
        private float breathingPhase;
        private float blinkPhase;

        public bool IsInitialized { get; private set; }
        public float RightHandButtonBlend { get; private set; }
        public float DoorLookWeight { get; private set; }
        public float LeftGripDistance { get; private set; }
        public float RightGripDistance { get; private set; }
        public float RightHandButtonDistance { get; private set; }
        public float DoorLookAlignment { get; private set; }
        public float PlayerFocusWeight { get; private set; }
        public bool IsPlayerNearFrontDoor { get; private set; }
        public Vector3 PlayerFocusPoint { get; private set; }
        public float FocusStretchDistance { get; private set; }
        public float NeckStretchRatio { get; private set; } = 1f;
        public float BlinkClosure { get; private set; }
        public bool EyesClosed { get; private set; }
        public CityBusDriverRig Registry => registry;

        public void Initialize(
            CityBusDriverRig driverRegistry,
            CityBusAssetRegistry configuredBusRegistry,
            Transform configuredPresentationRoot)
        {
            if (IsInitialized)
            {
                throw new InvalidOperationException(
                    "The city bus driver presentation is already initialized.");
            }

            registry = driverRegistry != null
                ? driverRegistry
                : throw new ArgumentNullException(nameof(driverRegistry));
            busRegistry = configuredBusRegistry != null
                ? configuredBusRegistry
                : throw new ArgumentNullException(
                    nameof(configuredBusRegistry));
            presentationRoot = configuredPresentationRoot != null
                ? configuredPresentationRoot
                : throw new ArgumentNullException(
                    nameof(configuredPresentationRoot));
            ValidateBindings();

            if (registry.Animator != null)
            {
                registry.Animator.applyRootMotion = false;
                registry.Animator.runtimeAnimatorController = null;
                registry.Animator.enabled = false;
            }

            Transform driverRoot = registry.transform;
            driverRoot.SetParent(busRegistry.Body, true);
            busPresentation = presentationRoot.GetComponent<CityBusPresentation>();
            Vector3 cabinUp = busPresentation != null ? busPresentation.CabinUp : presentationRoot.up;
            driverRoot.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(presentationRoot.forward, cabinUp), cabinUp);
            Vector3 seatTarget = busRegistry.DriverSeatAnchor.position +
                driverRoot.up * DriverSeatLift - driverRoot.forward * DriverSeatBackOffset;
            driverRoot.position += seatTarget - registry.Pelvis.position;

            leftHandAttachment = new SeatedArmHandAttachment(
                registry.LeftHand,
                registry.LeftGripSocket);
            rightHandAttachment = new SeatedArmHandAttachment(
                registry.RightHand,
                registry.RightGripSocket);
            leftFootRotationInDriver = Quaternion.Inverse(
                    driverRoot.rotation) *
                registry.LeftFoot.rotation;
            rightFootRotationInDriver = Quaternion.Inverse(
                    driverRoot.rotation) *
                registry.RightFoot.rotation;

            fingers = registry.Hands;
            rightIndexTip = registry.RightIndexTip;
            rightIndexOffset = Quaternion.Inverse(registry.RightHand.rotation) * (rightIndexTip.position - registry.RightHand.position);
            rightIndexFrame = MeasureHandFrame(registry.RightHand, rightIndexTip);
            // Solve the fixed seat and pedals once. These bones and the driver root
            // follow the sprung cabin; breathing, steering and looks move above them.
            ApplySeatedPose();
            CaptureBaseBonePoses();
            IsInitialized = true;
            ResetForPool();
        }

        public void SetPlayerFocusTarget(Transform playerRoot)
        {
            playerFocusRoot = playerRoot;
            Player3DAssetRegistry playerRegistry = playerRoot != null
                ? playerRoot.GetComponentInChildren<
                    Player3DAssetRegistry>(true)
                : null;
            playerFocusHead = playerRegistry != null
                ? playerRegistry.Anchors.Head
                : null;
            IsPlayerNearFrontDoor = false;
            PlayerFocusWeight = 0f;
            FocusStretchDistance = 0f;
            NeckStretchRatio = 1f;
        }

        public void ApplyPose(
            float rightHandButtonBlend,
            float doorLookWeight,
            float deltaTime,
            float hornReach = 0f)
        {
            if (!IsInitialized)
            {
                return;
            }

            RightHandButtonBlend = Sanitize01(rightHandButtonBlend);
            DoorLookWeight = Sanitize01(doorLookWeight);
            float safeDeltaTime = IsFinite(deltaTime)
                ? Mathf.Max(0f, deltaTime)
                : 0f;
            breathingPhase = Mathf.Repeat(
                breathingPhase +
                safeDeltaTime * BreathingRadiansPerSecond,
                Mathf.PI * 2f);
            AdvanceBlink(safeDeltaTime);
            UpdatePlayerFocus(safeDeltaTime);

            RestoreBaseBonePoses();
            ApplyBreathing();
            ApplyLookAt(
                busRegistry.DriverDoorLookAnchor.position,
                DoorLookWeight);
            if (PlayerFocusWeight > 0f)
            {
                Vector3 headBeforeFocus = registry.Head.position;
                float neckLengthBeforeFocus = Vector3.Distance(
                    registry.Neck.position,
                    registry.Head.position);
                ApplyPlayerFocusStretch(
                    PlayerFocusPoint,
                    PlayerFocusWeight * PlayerFocusWeight);
                ApplyLookAt(PlayerFocusPoint, PlayerFocusWeight);
                FocusStretchDistance = Vector3.Distance(
                    headBeforeFocus,
                    registry.Head.position);
                NeckStretchRatio = neckLengthBeforeFocus > 0.0001f
                    ? Vector3.Distance(
                        registry.Neck.position,
                        registry.Head.position) / neckLengthBeforeFocus
                    : 1f;
            }
            else
            {
                FocusStretchDistance = 0f;
                NeckStretchRatio = 1f;
            }
            if (DoorLookWeight > 0f || PlayerFocusWeight > 0f || !playerFocusRoot)
                streetGlance = default;
            else
            {
                streetGlance.Advance(safeDeltaTime, crossing, registry.transform, registry.Head, playerFocusRoot.position);
                streetGlance.Apply(registry.transform, registry.Head);
            }
            ApplySteeringHands(RightHandButtonBlend, hornReach);
            RefreshContactDiagnostics();
        }

        public void ResetForPool()
        {
            if (!IsInitialized)
            {
                return;
            }

            streetGlance = default;
            crossing = false;
            breathingPhase = 0f;
            blinkPhase = 0f;
            RightHandButtonBlend = 0f;
            DoorLookWeight = 0f;
            PlayerFocusWeight = 0f;
            IsPlayerNearFrontDoor = false;
            FocusStretchDistance = 0f;
            NeckStretchRatio = 1f;
            RestoreBaseBonePoses();
            ApplyLookAt(
                busRegistry.DriverDoorLookAnchor.position,
                0f);
            ApplySteeringHands(0f, 0f);
            SetBlinkClosure(0f);
            RefreshContactDiagnostics();
        }

        private void ValidateBindings()
        {
            Transform[] requiredBusBindings =
            {
                busRegistry.Body,
                busRegistry.DriverSeatAnchor,
                busRegistry.LeftSteeringGrip,
                busRegistry.RightSteeringGrip,
                busRegistry.DoorButtonPressAnchor,
                busRegistry.DriverDoorLookAnchor
            };
            for (int index = 0;
                 index < requiredBusBindings.Length;
                 index++)
            {
                if (requiredBusBindings[index] == null)
                {
                    throw new InvalidOperationException(
                        "The city bus is missing a driver seat, steering " +
                        "grip, door button or door-look binding.");
                }
            }
        }

        private void CaptureBaseBonePoses()
        {
            baseBonePoses.Clear();
            AddBasePose(registry.Pelvis);
            AddBasePose(registry.Spine);
            AddBasePose(registry.Chest);
            AddBasePose(registry.Neck);
            AddBasePose(registry.Head);
            AddBasePose(registry.FaceEyeLeft);
            AddBasePose(registry.FaceEyeRight);
            AddBasePose(registry.LeftUpperArm);
            AddBasePose(registry.LeftForearm);
            AddBasePose(registry.LeftHand);
            AddBasePose(registry.RightUpperArm);
            AddBasePose(registry.RightForearm);
            AddBasePose(registry.RightHand);
            AddBasePose(registry.LeftThigh);
            AddBasePose(registry.LeftShin);
            AddBasePose(registry.LeftFoot);
            AddBasePose(registry.RightThigh);
            AddBasePose(registry.RightShin);
            AddBasePose(registry.RightFoot);
        }

        private void AddBasePose(Transform target)
        {
            baseBonePoses.Add(new BonePose(target));
        }

        private void RestoreBaseBonePoses()
        {
            for (int index = 0; index < baseBonePoses.Count; index++)
            {
                baseBonePoses[index].Restore();
            }
        }

        private void ApplySeatedPose()
        {
            Transform driverRoot = registry.transform;
            Vector3 up = driverRoot.up;
            Vector3 forward = driverRoot.forward;
            Vector3 right = driverRoot.right;
            // The bus owns both pedal surfaces. The work shoe owns its planted
            // point, so imported scale and shin rotation cannot move the contact.
            Vector3 seat = busRegistry.DriverSeatAnchor.position;
            SeatFoot("L", registry.LeftThigh, registry.LeftShin, registry.LeftFoot,
                registry.LeftSole, driverRoot.rotation * leftFootRotationInDriver, -1f);
            SeatFoot("R", registry.RightThigh, registry.RightShin, registry.RightFoot,
                registry.RightSole, driverRoot.rotation * rightFootRotationInDriver, 1f);

            void SeatFoot(string side, Transform thigh, Transform shin, Transform foot, Transform sole,
                Quaternion rotation, float sign)
            {
                Transform pedal = CityPedestrianHandProps.FindSocket(busRegistry.Body, "ANCHOR_DriverFoot." + side)
                    ?? throw new InvalidOperationException("Bus driver pedal support is missing: " + side);
                Vector3 soleInAnkle = Quaternion.Inverse(foot.rotation) * (sole.position - foot.position);
                Vector3 ankleTarget = pedal.position - rotation * soleInAnkle;
                Vector3 knee = seat + sign * right * KneeSideOffset + forward * KneeForwardOffset + up * KneeHintLift;
                ApplyLegPose(thigh, shin, foot, ankleTarget, knee, rotation);
            }

            registry.Spine.rotation = Quaternion.AngleAxis(
                    5f,
                    right) *
                registry.Spine.rotation;
            registry.Chest.rotation = Quaternion.AngleAxis(
                    3f,
                    right) *
                registry.Chest.rotation;
        }

        private static void ApplyLegPose(
            Transform thigh,
            Transform shin,
            Transform foot,
            Vector3 ankleTarget,
            Vector3 kneeHint,
            Quaternion footRotation)
        {
            SeatedArmIk.SolveTwoBone(
                thigh,
                shin,
                foot,
                ankleTarget,
                footRotation,
                kneeHint);
        }

        private void ApplyBreathing()
        {
            float amount = Mathf.Sin(breathingPhase) * BreathingDegrees;
            float reach = RightHandButtonBlend * (1f - PlayerFocusWeight);
            registry.Spine.rotation = Quaternion.AngleAxis(1.8f * reach, registry.transform.up) *
                Quaternion.AngleAxis(1.3f * reach, registry.transform.right) * registry.Spine.rotation;
            amount += .24f * Mathf.Sin(breathingPhase * 2f - .5f);
            registry.Chest.rotation = Quaternion.AngleAxis(
                    amount,
                    registry.transform.right) *
                registry.Chest.rotation;
        }

        private void ApplyLookAt(Vector3 targetPosition, float weight)
        {
            Transform driverRoot = registry.transform;
            Vector3 origin = registry.Head.position;
            Vector3 toTarget = targetPosition - origin;
            if (toTarget.sqrMagnitude < 0.0001f)
            {
                DoorLookAlignment = 0f;
                return;
            }

            Vector3 up = driverRoot.up;
            Vector3 forward = ResolvePlanarFaceForward(up);
            Vector3 planarTarget = Vector3.ProjectOnPlane(toTarget, up);
            float yaw = planarTarget.sqrMagnitude > 0.0001f
                ? Mathf.Clamp(
                    Vector3.SignedAngle(forward, planarTarget, up),
                    -MaximumHeadYaw,
                    MaximumHeadYaw) * weight
                : 0f;
            Vector3 normalizedTarget = toTarget.normalized;
            float pitch = Mathf.Clamp(
                    Vector3.SignedAngle(
                        planarTarget.normalized,
                        normalizedTarget,
                        driverRoot.right),
                    -MaximumHeadPitch,
                    MaximumHeadPitch) * weight;

            Quaternion neckTurn =
                Quaternion.AngleAxis(yaw * 0.42f, up) *
                Quaternion.AngleAxis(-pitch * 0.35f, driverRoot.right);
            Quaternion headTurn =
                Quaternion.AngleAxis(yaw * 0.58f, up) *
                Quaternion.AngleAxis(-pitch * 0.65f, driverRoot.right);
            registry.Neck.rotation = neckTurn * registry.Neck.rotation;
            registry.Head.rotation = headTurn * registry.Head.rotation;

            Vector3 resolvedLook = ResolvePlanarFaceForward(up);
            Vector3 resolvedTarget = Vector3.ProjectOnPlane(
                targetPosition -
                registry.Head.position,
                up);
            DoorLookAlignment = Vector3.Dot(
                resolvedLook.normalized,
                resolvedTarget.normalized);
        }

        private Vector3 ResolvePlanarFaceForward(Vector3 up)
        {
            Vector3 eyeCenter =
                (registry.FaceEyeLeft.position +
                 registry.FaceEyeRight.position) * 0.5f;
            Vector3 faceForward = Vector3.ProjectOnPlane(
                eyeCenter - registry.Head.position,
                up);
            if (faceForward.sqrMagnitude > 0.0001f)
            {
                return faceForward.normalized;
            }

            Vector3 fallback = Vector3.ProjectOnPlane(
                registry.transform.forward,
                up);
            return fallback.sqrMagnitude > 0.0001f
                ? fallback.normalized
                : Vector3.forward;
        }

        private void UpdatePlayerFocus(float deltaTime)
        {
            float targetWeight = 0f;
            if (playerFocusRoot != null &&
                busRegistry.FrontDoorEntryAnchor != null)
            {
                PlayerFocusPoint = ResolvePlayerFocusPoint();
                Vector3 up = presentationRoot.up;
                Vector3 playerFromDoor = Vector3.ProjectOnPlane(
                    playerFocusRoot.position -
                    busRegistry.FrontDoorEntryAnchor.position,
                    up);
                float distance = playerFromDoor.magnitude;
                Vector3 outward = Vector3.ProjectOnPlane(
                    busRegistry.FrontDoorEntryAnchor.position -
                    busRegistry.DriverSeatAnchor.position,
                    up);
                if (outward.sqrMagnitude < 0.0001f)
                {
                    outward = presentationRoot.right;
                }

                float outsideDepth = Vector3.Dot(
                    playerFromDoor,
                    outward.normalized);
                if (outsideDepth >= -PlayerFocusSideInset)
                {
                    targetWeight = 1f - SmoothStep01(
                        Mathf.InverseLerp(
                            PlayerFocusFullDistance,
                            PlayerFocusZeroDistance,
                            distance));
                }

            }
            else
            {
                PlayerFocusPoint =
                    busRegistry.DriverDoorLookAnchor.position;
            }

            // Proximity is a fact about the hero; permission to stare is a
            // fact about the door. `DoorLookWeight` already carries that
            // envelope - it rises through Opening, holds while the doors are
            // open, falls through Closing and is zero under way - so gating
            // the focus by it stops the driver tracking a hero he can no
            // longer serve. Left ungated, the focus stayed live through
            // closing and departure, and since hero and driver were then
            // moving relative to each other, the head jerked away from every
            // stop.
            IsPlayerNearFrontDoor = targetWeight > 0.0001f;
            targetWeight *= DoorLookWeight;
            float response = targetWeight > PlayerFocusWeight
                ? PlayerFocusEnterSpeed
                : PlayerFocusExitSpeed;
            PlayerFocusWeight = Mathf.MoveTowards(
                PlayerFocusWeight,
                targetWeight,
                response * deltaTime);
        }

        private Vector3 ResolvePlayerFocusPoint()
        {
            if (playerFocusHead != null)
            {
                return playerFocusHead.position +
                    playerFocusRoot.up * PlayerFocusHeadLift;
            }

            return playerFocusRoot.position +
                playerFocusRoot.up * PlayerFocusFallbackEyeHeight;
        }

        private void ApplyPlayerFocusStretch(
            Vector3 targetPosition,
            float weight)
        {
            Vector3 up = presentationRoot.up;
            Vector3 focusDirection = Vector3.ProjectOnPlane(
                targetPosition - registry.Head.position,
                up);
            Vector3 neckSegment =
                registry.Head.position - registry.Neck.position;
            float neckLength = neckSegment.magnitude;
            if (focusDirection.sqrMagnitude < 0.0001f ||
                neckLength < 0.0001f)
            {
                return;
            }

            Vector3 desiredSegment = neckSegment +
                focusDirection.normalized *
                (MaximumPlayerFocusStretch * Mathf.Clamp01(weight));
            float desiredLength = Mathf.Clamp(
                desiredSegment.magnitude,
                neckLength,
                neckLength * MaximumNeckStretchRatio);
            desiredSegment = desiredSegment.normalized * desiredLength;

            registry.Neck.rotation = Quaternion.FromToRotation(
                    neckSegment,
                    desiredSegment) *
                registry.Neck.rotation;
            Vector3 headInNeck = registry.Head.localPosition;
            Vector3 neckScale = registry.Neck.localScale;
            float scaleRatio = desiredLength / neckLength;
            if (Mathf.Abs(headInNeck.x) >= Mathf.Abs(headInNeck.y) &&
                Mathf.Abs(headInNeck.x) >= Mathf.Abs(headInNeck.z))
            {
                neckScale.x *= scaleRatio;
            }
            else if (Mathf.Abs(headInNeck.y) >= Mathf.Abs(headInNeck.z))
            {
                neckScale.y *= scaleRatio;
            }
            else
            {
                neckScale.z *= scaleRatio;
            }

            registry.Neck.localScale = neckScale;
            registry.Head.position =
                registry.Neck.position + desiredSegment;
        }

        private void AdvanceBlink(float deltaTime)
        {
            blinkPhase = Mathf.Repeat(
                blinkPhase + deltaTime,
                BlinkCycleDuration);
            float closeEnd = BlinkStartTime + BlinkCloseDuration;
            float holdEnd = closeEnd + BlinkHoldDuration;
            float openEnd = holdEnd + BlinkOpenDuration;
            float closure;
            if (blinkPhase < BlinkStartTime || blinkPhase >= openEnd)
            {
                closure = 0f;
            }
            else if (blinkPhase < closeEnd)
            {
                closure = SmoothStep01(
                    (blinkPhase - BlinkStartTime) /
                    BlinkCloseDuration);
            }
            else if (blinkPhase < holdEnd)
            {
                closure = 1f;
            }
            else
            {
                closure = 1f - SmoothStep01(
                    (blinkPhase - holdEnd) /
                    BlinkOpenDuration);
            }

            SetBlinkClosure(closure);
        }

        private void SetBlinkClosure(float closure)
        {
            BlinkClosure = Mathf.Clamp01(closure);
            EyesClosed = BlinkClosure >= EyesClosedThreshold;
            registry.Appearance.SetEyesClosed(EyesClosed);
        }

        private static float SmoothStep01(float amount)
        {
            float clamped = Mathf.Clamp01(amount);
            return clamped *
                   clamped *
                   clamped *
                   (clamped * (clamped * 6f - 15f) + 10f);
        }

        // Measure the visible fingers' rest direction and thumb side once rather
        // than assuming the FBX hand or rim pivot has an anatomical up axis.
        private Quaternion MeasureHandFrame(Transform hand, Transform grip) =>
            Quaternion.Inverse(Quaternion.LookRotation(grip.position - hand.position, registry.transform.forward)) * hand.rotation;

        private void ApplySteeringHands(float buttonBlend, float hornReach)
        {
            Transform wheel = busRegistry.SteeringWheelPivot;
            Vector3 shaft = -wheel.TransformDirection(busRegistry.SteeringWheelAxisLocal).normalized;
            float angle = busPresentation != null ? busPresentation.SteeringWheelAngle : 0f;
            // Read a rotating material point until the hand reaches the side of
            // its short stroke. Feed the rim back under that palm while the other
            // hand pulls, alternating the feed without turning either wrist over.
            leftRimContact = RimPoint(busRegistry.LeftSteeringGrip, angle >= 0f ? 12f : 27f);
            rightRimContact = RimPoint(busRegistry.RightSteeringGrip, angle >= 0f ? 27f : 12f);
            Pose left = WheelWrist(true, leftRimContact, leftHandAttachment);
            Pose right = WheelWrist(false, rightRimContact, rightHandAttachment);
            if (fingers.LeftGripWeight < 1f) fingers.SetGrip(true, 1f);
            float rightGrip = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(Mathf.Max(buttonBlend, hornReach) / .25f));
            if (!Mathf.Approximately(fingers.RightGripWeight, rightGrip)) fingers.SetGrip(false, rightGrip);

            Vector3 button = busRegistry.DoorButtonPressAnchor.position;
            Vector3 pressDirection = (busRegistry.DoorButtonPivot.position - button).normalized;
            Quaternion buttonRotation = Quaternion.LookRotation(pressDirection, -registry.transform.right) * rightIndexFrame;
            Vector3 buttonWrist = button - buttonRotation * rightIndexOffset;
            Vector3 reach = Vector3.Lerp(right.position, buttonWrist, buttonBlend) +
                registry.transform.up * (Mathf.Sin(buttonBlend * Mathf.PI) * ReachArcHeight);
            Quaternion rightRotation = Quaternion.Slerp(right.rotation, buttonRotation, buttonBlend);
            if (hornReach > 0f)
            {
                if (Vector3.Dot(shaft, registry.RightUpperArm.position - wheel.position) < 0f) shaft = -shaft;
                Pose press = CityHornHand.PressPose(wheel, shaft, registry.transform.up, fingers, .018f);
                reach = Vector3.Lerp(reach, press.position, hornReach);
                rightRotation = Quaternion.Slerp(rightRotation, press.rotation, hornReach);
            }
            ApplyArmPose(registry.LeftUpperArm, registry.LeftForearm, registry.LeftHand, left.position, left.rotation, -registry.transform.right);
            ApplyArmPose(registry.RightUpperArm, registry.RightForearm, registry.RightHand, reach,
                rightRotation, registry.transform.right);

            Vector3 RimPoint(Transform anchor, float firstFeed)
            {
                const float stroke = 30f, feedDuration = 12f;
                float past = Mathf.Abs(angle) - firstFeed;
                if (past <= 0f) return anchor.position;
                int completed = Mathf.FloorToInt(past / stroke);
                float inFeed = Mathf.Clamp01((past - completed * stroke) / feedDuration);
                float correction = -Mathf.Sign(angle) * stroke * (completed + Mathf.SmoothStep(0f, 1f, inFeed));
                return wheel.position + Quaternion.AngleAxis(correction, shaft) * (anchor.position - wheel.position);
            }

            Pose WheelWrist(bool isLeft, Vector3 centre, SeatedArmHandAttachment attachment)
            {
                Vector3 inward = Vector3.ProjectOnPlane(wheel.position - centre, shaft).normalized;
                Vector3 tangent = Vector3.Cross(shaft, inward);
                if (Vector3.Dot(tangent, registry.transform.up) < 0f) tangent = -tangent;
                // The authored cylinder's positive axis is the index end of
                // either fist. Its palm reference points along the opposed thumb,
                // so the two thumbs face each other across the wheel's hub.
                Pose socket = fingers.GetSocketPose(isLeft, centre, tangent, inward);
                return new Pose(socket.position - socket.rotation * attachment.SocketPositionInHand, socket.rotation);
            }
        }

        private void ApplyArmPose(Transform upperArm, Transform forearm, Transform hand, Vector3 wrist,
            Quaternion handRotation, Vector3 elbowSide)
        {
            Vector3 elbowHint = upperArm.position + elbowSide * .085f -
                registry.transform.forward * .06f - registry.transform.up * .30f;
            SeatedArmIk.SolveTwoBone(upperArm, forearm, hand, wrist, handRotation, elbowHint);
        }

        private void RefreshContactDiagnostics()
        {
            LeftGripDistance = Vector3.Distance(fingers.CylinderCentre(true), leftRimContact);
            RightGripDistance = Vector3.Distance(fingers.CylinderCentre(false), rightRimContact);
            RightHandButtonDistance = Vector3.Distance(rightIndexTip.position, busRegistry.DoorButtonPressAnchor.position);
        }

        private static float Sanitize01(float value)
        {
            return IsFinite(value) ? Mathf.Clamp01(value) : 0f;
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        private readonly struct BonePose
        {
            private readonly Transform target;
            private readonly Vector3 localPosition;
            private readonly Quaternion localRotation;
            private readonly Vector3 localScale;

            public BonePose(Transform configuredTarget)
            {
                target = configuredTarget;
                localPosition = configuredTarget.localPosition;
                localRotation = configuredTarget.localRotation;
                localScale = configuredTarget.localScale;
            }

            public void Restore()
            {
                target.localPosition = localPosition;
                target.localRotation = localRotation;
                target.localScale = localScale;
            }
        }
    }
}
