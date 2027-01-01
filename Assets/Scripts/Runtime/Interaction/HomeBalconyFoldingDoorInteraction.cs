using System;
using UnityEngine;

namespace BarPromenade
{
    /// <summary>Four solid imported leaves, folded on the room side of the threshold.</summary>
    [DefaultExecutionOrder(300)]
    [DisallowMultipleComponent]
    public sealed partial class HomeBalconyFoldingDoorInteraction : MonoBehaviour, IInteractable, IAlternateInteraction
    {
        public const int PanelCount = 4;
        public const float FoldAngle = 80f;
        public const float MoveSeconds = 2.56f;
        private const float CrossSeconds = 3.32f;
        private static readonly PlayerAnimatedInteractionDefinition Definition = new PlayerAnimatedInteractionDefinition(
            "DoorUseEnter", "DoorUseLoop", "DoorUseExit", 6, 12f, 2, 8f, 6, 12f);
        private PlayerRuntime player;
        private PlayerAnimatedInteractionController controller;
        private CharacterController body;
        private DoorPassageRig rig;
        private PlayerCameraFollow follow;
        private DoorStride stride;
        private Pose initialView;
        private float initialLens, approachTime, approachSeconds, progress;
        private bool guided, fromOutside;
        private Transform room;
        private BoxCollider threshold, northGuard;
        private float outsideFloorDockX, outsideMaximumZ;
        private PlayerAnimatedInteractionPhase previousPhase;
        private Collider[] overlaps = new Collider[16];
        private float width, height, motionTime;
        private bool owns, exitRequested, completed, gripPresented;
        private bool retryClose;

        public Transform DoorRoot => transform;
        public Transform[] Panels { get; private set; }
        public BoxCollider[] PanelColliders { get; private set; }
        public Transform InsideHandle { get; private set; }
        public Transform OutsideHandle { get; private set; }
        public float OpenFraction { get; private set; }
        public float LeafHeight => height;
        public bool IsOpen => OpenFraction >= .999f;
        public bool IsClosed => OpenFraction <= .001f;
        public bool IsSealed { get; private set; }
        public bool OwnsActiveInteraction => owns;
        public PlayerDoorActionPlan Plan { get; private set; }
        public Transform RightGrip => rig?.Hands.RightGrip;
        public float RightWristDistance => rig?.Hands.RightWristDistance ?? 0f;
        public float RightReachLimit => rig?.Hands.RightReachLimit ?? 0f;
        public float ContactWeight { get; private set; }
        public string LastBlockReason { get; private set; } = string.Empty;
        public Vector3 GroundedInsideDock => Dock(false);
        public Vector3 GroundedOutsideDock => Dock(true);
        public string PromptKey => LookingOutside ? "interaction.balcony.step_back" :
            IsOutside ? "interaction.balcony.return" :
            WindowAvailable && !GameInputDevice.UsingGamepad ? "interaction.balcony.window" : "interaction.balcony.exit";
        public bool ClosingAfterPassage => guided && (stride == DoorStride.Close || stride == DoorStride.Leave ||
            stride == DoorStride.Cross && progress >= .5f);
        internal bool HasDoorShot => owns;
        internal Transform SupportFoot => rig?.SupportFoot;
        internal bool Braced => rig?.Braced ?? false;
        internal void BindCamera(PlayerCameraFollow cameraFollow) => follow = cameraFollow;
        private bool IsOutside => player.GameObject != null &&
            transform.InverseTransformPoint(player.GameObject.transform.position).x > 0f;
        public Vector3 InteractionPosition => (IsOutside ? OutsideHandle : InsideHandle) != null
            ? (IsOutside ? OutsideHandle : InsideHandle).position : transform.position;

        internal void Initialize(Transform[] panels, BoxCollider[] colliders, Transform insideHandle,
            Transform outsideHandle, float closedWidth, float closedHeight)
        {
            if (panels == null || panels.Length != PanelCount || colliders == null || colliders.Length != PanelCount ||
                insideHandle == null || outsideHandle == null || closedWidth <= 0f || closedHeight <= 0f)
                throw new ArgumentException("The folding door requires four measured imported leaves and two contacts.");
            Panels = panels; PanelColliders = colliders; InsideHandle = insideHandle; OutsideHandle = outsideHandle;
            width = closedWidth; height = closedHeight; room = transform.parent.parent;
            threshold = transform.parent.Find("Home Balcony Threshold")?.GetComponent<BoxCollider>();
            northGuard = transform.parent.Find("Home Balcony North Guard")?.GetComponent<BoxCollider>();
            if (threshold == null || northGuard == null)
                throw new InvalidOperationException("The folding door requires its measured threshold and balcony boundary.");
            ValidateHandleMount(insideHandle, true);
            ValidateHandleMount(outsideHandle, false);
            ApplyPose(0f);
        }

        private void ValidateHandleMount(Transform handle, bool inside)
        {
            Transform freeLeaf = Panels[PanelCount - 1];
            Mesh mesh = handle.GetComponent<MeshFilter>()?.sharedMesh;
            if (handle.parent != freeLeaf || mesh == null)
                throw new InvalidOperationException("A folding-door pull must use the imported handle on the free last leaf.");
            Bounds bounds = mesh.bounds;
            Vector3 first = freeLeaf.InverseTransformPoint(handle.TransformPoint(bounds.min));
            Vector3 second = freeLeaf.InverseTransformPoint(handle.TransformPoint(bounds.max));
            float minZ = Mathf.Min(first.z, second.z), maxZ = Mathf.Max(first.z, second.z);
            float innerX = inside ? Mathf.Max(first.x, second.x) : Mathf.Min(first.x, second.x);
            float panelWidth = width / PanelCount;
            // The stile is 42 mm wide; its bevel leaves a 34 mm flat mounting face.
            // The 28 mm pull base stays wholly inside it and meets its 22.5 mm face.
            if (minZ < panelWidth - .038f - .001f || maxZ > panelWidth - .004f + .001f ||
                Mathf.Abs(innerX - (inside ? -.0225f : .0225f)) > .001f)
                throw new InvalidOperationException("A folding-door pull must touch the free wooden stile without overlapping glass.");
        }

        public void BindPlayer(PlayerRuntime runtime, PlayerAnimatedInteractionController sharedController)
        {
            Cancel(); Unsubscribe();
            player = runtime; controller = sharedController;
            if (runtime.GameObject == null || controller == null || !controller.IsInitialized)
                throw new ArgumentException("The folding door requires the live shared hero interaction controller.");
            body = runtime.GameObject.GetComponent<CharacterController>();
            var registry = runtime.GameObject.GetComponentInChildren<Player3DAssetRegistry>();
            if (body == null || registry == null) throw new InvalidOperationException("Missing folding-door hero contacts.");
            rig = new DoorPassageRig(runtime, Path, FootOffset);
            window = new WindowLook(this, registry);
            // Floor support starts beyond the sill plus the actual capsule and
            // its skin. Reuse that clearance at the balcony's north guard.
            Vector3 scale = body.transform.lossyScale;
            float radialScale = Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z));
            float clearance = (body.radius + body.skinWidth) * radialScale + .03f;
            Vector3 outerSill = threshold.transform.TransformPoint(threshold.center + Vector3.right * threshold.size.x * .5f);
            Vector3 innerGuard = northGuard.transform.TransformPoint(northGuard.center - Vector3.forward * northGuard.size.z * .5f);
            outsideFloorDockX = transform.InverseTransformPoint(outerSill).x + clearance / Mathf.Abs(transform.lossyScale.x);
            outsideMaximumZ = transform.InverseTransformPoint(innerGuard).z - clearance / Mathf.Abs(transform.lossyScale.z);
            controller.PhaseChanged += OnPhase;
            controller.InteractionCompleted += OnCompleted;
        }

        public bool CanInteract(PlayerInteractor interactor) => isActiveAndEnabled && !IsSealed && !owns && IsClosed && !retryClose &&
            Panels != null && controller != null && controller.isActiveAndEnabled &&
            controller.Phase == (LookingOutside ? PlayerAnimatedInteractionPhase.Looping : PlayerAnimatedInteractionPhase.Idle) &&
            interactor != null && interactor == player.Interactor &&
            interactor.InputEnabled && InApproachLane() && !GameTimeScaleRuntime.IsPaused && !SceneTransitionService.IsTransitioning &&
            !CounterMenuInput.IsBlockedByOtherUi();

        private bool InApproachLane()
        {
            Vector3 point = transform.InverseTransformPoint(player.GameObject.transform.position);
            return Mathf.Abs(point.x) < 1.78f && point.z > -.21f && point.z < width + .24f;
        }

        public void Interact(PlayerInteractor interactor)
        {
            if (!CanInteract(interactor)) return;
            if (LookingOutside) controller.RequestExit();
            else Begin();
        }

        public bool Begin()
        {
            if (LookingOutside || !CanInteract(player.Interactor)) { LastBlockReason = "Interaction is not eligible."; return false; }
            owns = true;
            player.Interactor.SetInteractionFilter(this, _ => false);
            fromOutside = IsOutside;
            Vector3 dock = Dock(fromOutside);
            if (SweepBlocked(OpenFraction, 1f, dock - player.GameObject.transform.position))
            {
                Finish();
                return false;
            }
            Plan = PlayerDoorActionPlan.CreateStationary(InteractionPosition, dock,
                transform.rotation * Quaternion.Euler(0f, GripYaw(fromOutside, 0f), 0f) * Vector3.forward);
            motionTime = progress = approachTime = approachSeconds = 0f;
            stride = DoorStride.Push;
            exitRequested = completed = gripPresented = guided = false;
            if (follow && follow.Camera)
            {
                Camera view = follow.Camera;
                initialView = new Pose(view.transform.position, view.transform.rotation);
                initialLens = view.fieldOfView;
                approachSeconds = Mathf.Max(.85f, Quaternion.Angle(initialView.rotation, Shoulder(fromOutside, 0f).rotation) / 88f);
            }
            try
            {
                bool accepted = controller.BeginPositioned(Definition, Plan.EntryPose, Plan.ActionHipPosition,
                    Plan.ExitPose, .35f);
                if (!accepted) { LastBlockReason = "Shared controller rejected the authored approach."; Finish(); }
                return accepted;
            }
            catch { Finish(); throw; }
        }

        private Vector3 Dock(bool outside) => Mark(outside, OpenFraction).position;

        private static float GripYaw(bool outside, float fold) =>
            outside ? Mathf.Lerp(-72f, -136f, Smooth(fold)) : Mathf.Lerp(94f, 84f, fold);

        private Pose Mark(bool outside, float fold)
        {
            // Sample the imported pull, including the last hinge's nonlinear travel.
            PanelPose(PanelCount - 1, fold, out Vector3 hinge, out Quaternion turn);
            Vector3 pull = hinge + turn * (outside ? OutsideHandle : InsideHandle).localPosition;
            // Square the chest between the pull and the bracing palm. Step
            // back as the first knuckle of the stack comes into the room.
            float z = pull.z + .09f * fold;
            if (outside) return FloorPose(outsideFloorDockX, Mathf.Min(z, outsideMaximumZ), GripYaw(true, fold));
            float load = 1f - Smooth(fold / .56f);
            return FloorPose(-.72f + .06f * load, z - .13f * load, GripYaw(false, fold));
        }

        private Pose FloorPose(float x, float z, float yaw)
        {
            Vector3 point = transform.TransformPoint(new Vector3(x, 0f, z));
            point.y = room.position.y + PlayerFactory.GroundedRootOffset;
            return new Pose(point, transform.rotation * Quaternion.Euler(0f, yaw, 0f));
        }

        private Pose Path(DoorStride part, float u)
        {
            float t = Smooth(u);
            if (part == DoorStride.Push) return Mark(fromOutside, t);
            if (part == DoorStride.Close) return Mark(!fromOutside, 1f - t);
            if (part == DoorStride.Leave)
            {
                Pose closed = Mark(!fromOutside, 0f);
                Vector3 end = transform.InverseTransformPoint(closed.position);
                float yaw = GripYaw(!fromOutside, 0f);
                return FloorPose(Mathf.Lerp(end.x, fromOutside ? -1.06f : .88f, t),
                    Mathf.Lerp(end.z, .72f, t), Mathf.Lerp(yaw, fromOutside ? 90f : -163f, t));
            }

            // Clear the stack before crossing. Turn via the folded stile,
            // keeping the entire capsule in the lane until past the sill.
            Vector3 a = transform.InverseTransformPoint(Mark(fromOutside, 1f).position);
            Vector3 b = transform.InverseTransformPoint(Mark(!fromOutside, 1f).position);
            float lane = width * .60f;
            float z = Mathf.Lerp(a.z, lane, Smooth(u / .25f)) + (b.z - lane) * Smooth((u - .75f) / .25f);
            float travel = fromOutside ? -90f : 90f;
            float heading = Mathf.Lerp(GripYaw(fromOutside, 1f), travel, Smooth(u / .35f));
            float reverse = GripYaw(!fromOutside, 1f) + (fromOutside ? -360f : 360f);
            return FloorPose(Mathf.Lerp(a.x, b.x, Smooth((u - .18f) / .64f)), z,
                Mathf.Lerp(heading, reverse, Smooth((u - .48f) / .52f)));
        }

        private Vector3 FootOffset(Pose root, Vector3 rest)
        {
            float across = Vector3.Dot(root.rotation * Vector3.right, transform.forward);
            // Open the stance on a step, never by shifting a planted foot
            // sideways as the neutral DoorUse pose ends or resumes.
            float z = transform.InverseTransformPoint(root.position).z;
            float spread = stride == DoorStride.Leave ? 0f : Smooth((Mathf.Min(width - .055f, outsideMaximumZ) - z) / .40f);
            rest.x += Mathf.Sign(rest.x) * .073f * across * across * spread;
            Vector3 foot = threshold.transform.InverseTransformPoint(root.position + root.rotation * rest);
            if (Mathf.Abs(foot.x - threshold.center.x) < threshold.size.x * .5f + .075f)
                rest.y += threshold.bounds.max.y - room.position.y;
            return rest;
        }

        public bool TrySetOpenFraction(float fraction)
        {
            if (Panels == null || IsSealed || LookingOutside || GameTimeScaleRuntime.IsPaused || !Finite(fraction)) return false;
            fraction = Mathf.Clamp01(fraction);
            if (SweepBlocked(OpenFraction, fraction, Vector3.zero)) return false;
            ApplyPose(fraction);
            return true;
        }

        internal bool TrySeal()
        {
            if (Panels == null || owns || LookingOutside) return false;
            if (SweepBlocked(OpenFraction, 0f, Vector3.zero)) return false;
            ApplyPose(0f); IsSealed = true;
            return true;
        }

        internal void RestoreOrdinary()
        {
            Cancel(); IsSealed = false;
            CloseWhenClear();
        }

        private void ApplyPose(float fraction)
        {
            OpenFraction = Mathf.Clamp01(fraction);
            for (int i = 0; i < PanelCount; i++)
            {
                PanelPose(i, OpenFraction, out Vector3 position, out Quaternion rotation);
                Panels[i].SetLocalPositionAndRotation(position, rotation);
            }
        }

        private void PanelPose(int index, float fraction, out Vector3 position, out Quaternion rotation)
        {
            float angle = FoldAngle * Mathf.Clamp01(fraction) * Mathf.Deg2Rad;
            float panelWidth = width / PanelCount;
            position = new Vector3((index & 1) == 0 ? 0f : -panelWidth * Mathf.Sin(angle),
                0f, index * panelWidth * Mathf.Cos(angle));
            rotation = Quaternion.Euler(0f, ((index & 1) == 0 ? -1f : 1f) * angle * Mathf.Rad2Deg, 0f);
        }

        private void Update()
        {
            if (!owns)
            {
                if (retryClose && !GameTimeScaleRuntime.IsPaused) CloseWhenClear();
                return;
            }
            if (controller == null || !controller.isActiveAndEnabled || SceneTransitionService.IsTransitioning)
            { Cancel(); return; }
            if (GameTimeScaleRuntime.IsPaused) return;
            float dt = Mathf.Min(.05f, Time.deltaTime);
            if (!guided)
            {
                approachTime += dt;
                if (gripPresented && !exitRequested && approachTime >= approachSeconds)
                    exitRequested = controller.RequestExit(.46f);
                return;
            }
            // DoorUse releases the neutral pose at the end of LateUpdate.
            // Let that last frame finish before asking the legs to plant.
            if (dt <= 0f || ((Player3DCharacterPresentation)player.Visual).InteractionHandoffLocked) return;
            bool crossing = stride == DoorStride.Cross;
            bool leaving = stride == DoorStride.Leave;
            motionTime += dt;
            progress = Mathf.Clamp01(motionTime / (crossing ? CrossSeconds : leaving ? 1.7f : MoveSeconds));
            bool leftFirst = crossing || leaving ? fromOutside : !fromOutside;
            if (!rig.Guide(stride, progress, crossing ? 10 : leaving ? 5 : 7, dt, leftFirst, crossing ? threshold.size.y : 0f))
            {
                LastBlockReason = "Balcony step blocked during " + stride;
                Cancel();
                return;
            }
            if (!crossing && !leaving)
            {
                float previous = OpenFraction;
                float fold = Smooth(progress);
                if (!TrySetOpenFraction(stride == DoorStride.Push ? fold : 1f - fold)) { Cancel(); return; }
                InteriorHingedDoorInteraction.PlayMotion(previous, OpenFraction, InsideHandle.position, true);
                LocalAir.Door(InsideHandle.position, InsideHandle.forward, previous, OpenFraction);
            }
            if (progress < 1f) return;
            if (leaving) { controller.EndStationaryAction(Finish); return; }
            stride = crossing ? DoorStride.Close : stride == DoorStride.Push ? DoorStride.Cross : DoorStride.Leave;
            progress = motionTime = 0f;
        }

        private void LateUpdate()
        {
            if (LookingOutside) window.Present();
            else RefreshHandContact();
        }

        public void RefreshHandContact()
        {
            if (!owns || controller == null || rig == null) return;
            rig.Restore();
            if (guided)
            {
                ContactWeight = stride == DoorStride.Cross
                    ? 1f - Smooth(progress / .16f) + Smooth((progress - .82f) / .18f)
                    : stride == DoorStride.Leave ? 1f - Smooth(motionTime / .32f) : 1f;
            }
            else
            {
                ContactWeight = controller.Phase == PlayerAnimatedInteractionPhase.Entering
                    ? Smooth(controller.PhaseProgress) : exitRequested || controller.Phase == PlayerAnimatedInteractionPhase.Looping ? 1f : 0f;
                if (controller.Phase == PlayerAnimatedInteractionPhase.Looping) gripPresented = true;
            }
            if (ContactWeight > 0f)
            {
                bool outside = fromOutside != ClosingAfterPassage;
                var pull = outside ? OutsideHandle : InsideHandle;
                rig.ApplyGrip(controller, pull.position, ContactWeight, BraceStile(outside, pull));
            }
            else if (guided) rig.FollowStride();
        }

        private PlayerWallReachPose BraceStile(bool outside, Transform pull)
        {
            // Press on the wood as the right hand takes the pull. The
            // opposite stile faces the left shoulder on the balcony. Peel
            // away before the joint pinches and catch it on the way back.
            float release = outside ? Smooth((OpenFraction - .12f) / .28f)
                : Smooth((OpenFraction - .24f) / .30f);
            float weight = Mathf.Min(1f, ContactWeight * 1.25f) * (1f - release);
            if (weight <= 0f) return default;
            Transform leaf = Panels[PanelCount - 1];
            var collider = PanelColliders[PanelCount - 1];
            Vector3 point = pull.localPosition;
            point.x = (outside ? .5f : -.5f) * collider.size.x;
            if (outside) point.z = collider.size.z - point.z;
            point.y += .34f;
            return new PlayerWallReachPose(false, leaf.TransformPoint(point), outside ? leaf.right : -leaf.right,
                weight, SurfaceGesture.Brace, 0f, 0f);
        }

        private Pose Shoulder(bool outside, float fold)
        {
            float side = outside ? 1f : -1f;
            // Stay off the reaching shoulder. On the room side swing back
            // towards the clear lane as the last panels gather by the jamb.
            float pull = transform.InverseTransformPoint((outside ? OutsideHandle : InsideHandle).position).z;
            float gather = outside ? 0f : Smooth((fold - .36f) / .64f);
            float z = Mathf.Lerp(pull + side * .94f, 1.08f, gather);
            Vector3 eye = transform.TransformPoint(new Vector3(side * 1.53f, 1.57f, z));
            float yaw = outside ? -126f : Mathf.Lerp(54f, 122f, gather);
            return new Pose(eye, transform.rotation * Quaternion.Euler(17f, yaw, -side * 1.2f));
        }

        internal void ApplyView(HomeCameraShot selected)
        {
            Pose start = Shoulder(fromOutside, OpenFraction);
            Pose end = Shoulder(!fromOutside, OpenFraction);
            float t = stride == DoorStride.Push ? 0f : stride == DoorStride.Cross ? Smooth((progress - .18f) / .82f) : 1f;
            Vector3 eye = Vector3.Lerp(start.position, end.position, t);
            float turn = stride == DoorStride.Cross ? Smooth((progress - .30f) / .70f) : t;
            Quaternion angle = Quaternion.Slerp(start.rotation, end.rotation, turn);
            float lens = Mathf.Lerp(56f, 62f, 4f * t * (1f - t));
            if (!guided && approachSeconds > 0f)
            {
                float blend = Smooth(approachTime / approachSeconds);
                eye = Vector3.Lerp(initialView.position, eye, blend);
                angle = Quaternion.Slerp(initialView.rotation, angle, blend);
                lens = Mathf.Lerp(initialLens, lens, blend);
            }
            if (stride == DoorStride.Leave && selected.Kind == HomeCameraShotKind.Balcony)
            {
                float blend = Smooth(progress);
                eye = Vector3.Lerp(eye, selected.Position, blend);
                angle = Quaternion.Slerp(angle, selected.Rotation, blend);
                lens = Mathf.Lerp(lens, selected.FieldOfView, blend);
            }
            follow.SetFixedPose(eye, angle, lens);
        }

        private bool SweepBlocked(float from, float to, Vector3 actorOffset)
        {
            LastBlockReason = string.Empty;
            if (body == null || Panels == null) return false;
            Physics.SyncTransforms();
            int steps = Mathf.Max(1, Mathf.CeilToInt(Mathf.Abs(to - from) * FoldAngle / 4f));
            // Each sample covers half an angular interval on either side. The
            // analytic derivative bound is per panel and per axis: the fixed
            // first hinge never inherits the last leaf's full-width travel.
            float halfStep = Mathf.Abs(to - from) * FoldAngle * Mathf.Deg2Rad / steps * .5f;
            Vector3 scale = transform.lossyScale;
            for (int sample = 0; sample <= steps; sample++)
            {
                float fraction = Mathf.Lerp(from, to, sample / (float)steps);
                for (int panel = 0; panel < PanelCount; panel++)
                {
                    PanelPose(panel, fraction, out Vector3 position, out Quaternion rotation);
                    Quaternion worldRotation = transform.rotation * rotation;
                    BoxCollider leaf = PanelColliders[panel];
                    Vector3 centre = transform.TransformPoint(position + rotation * leaf.center);
                    float panelWidth = width / PanelCount;
                    Vector3 travelMargin = Vector3.Scale(new Vector3(panelWidth + leaf.size.x * .5f, 0f,
                        (panel + 1) * panelWidth + leaf.size.x * .5f) * halfStep, Abs(scale));
                    float sine = Mathf.Abs(Mathf.Sin(FoldAngle * fraction * Mathf.Deg2Rad));
                    float cosine = Mathf.Abs(Mathf.Cos(FoldAngle * fraction * Mathf.Deg2Rad));
                    Vector3 localMargin = new Vector3(travelMargin.x * cosine + travelMargin.z * sine, 0f,
                        travelMargin.x * sine + travelMargin.z * cosine);
                    Vector3 half = Vector3.Scale(leaf.size * .5f, Abs(scale)) + localMargin + Vector3.one * .002f;
                    Matrix4x4 inverse = Matrix4x4.TRS(centre, worldRotation, Vector3.one).inverse;
                    if (CapsuleTouchesBox(body, actorOffset, inverse, half))
                    { LastBlockReason = "Hero capsule intersects panel " + (panel + 1) + " sweep."; return true; }
                    int count;
                    while (true)
                    {
                        count = Physics.OverlapBoxNonAlloc(centre, half, overlaps, worldRotation,
                            Physics.AllLayers, QueryTriggerInteraction.Ignore);
                        if (count < overlaps.Length) break;
                        if (overlaps.Length >= 128)
                        {
                            Collider[] all = Physics.OverlapBox(centre, half, worldRotation, Physics.AllLayers, QueryTriggerInteraction.Ignore);
                            for (int i = 0; i < all.Length; i++) if (Blocks(all[i])) return true;
                            count = 0; break;
                        }
                        Array.Resize(ref overlaps, overlaps.Length * 2);
                    }
                    for (int i = 0; i < count; i++) if (Blocks(overlaps[i])) return true;
                }
            }
            return false;
        }

        private bool Blocks(Collider candidate)
        {
            bool blocked = candidate != null && candidate != body && candidate.enabled &&
                !candidate.isTrigger && !candidate.transform.IsChildOf(transform);
            if (blocked) LastBlockReason = "Door sweep intersects " + candidate.name + ".";
            return blocked;
        }

        private static bool CapsuleTouchesBox(CharacterController capsule, Vector3 offset, Matrix4x4 inverse, Vector3 half)
        {
            if (!capsule.enabled) return false;
            Vector3 scale = capsule.transform.lossyScale;
            float radius = capsule.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z));
            float segment = Mathf.Max(0f, capsule.height * Mathf.Abs(scale.y) * .5f - radius);
            Vector3 centre = capsule.transform.TransformPoint(capsule.center) + offset;
            Vector3 a = inverse.MultiplyPoint3x4(centre - capsule.transform.up * segment);
            Vector3 b = inverse.MultiplyPoint3x4(centre + capsule.transform.up * segment);
            var bounds = new Bounds(Vector3.zero, half * 2f);
            float lo = 0f, hi = 1f;
            for (int i = 0; i < 16; i++)
            {
                float first = (2f * lo + hi) / 3f, second = (lo + 2f * hi) / 3f;
                if (bounds.SqrDistance(Vector3.Lerp(a, b, first)) < bounds.SqrDistance(Vector3.Lerp(a, b, second))) hi = second;
                else lo = first;
            }
            return Mathf.Min(Mathf.Min(bounds.SqrDistance(a), bounds.SqrDistance(b)),
                bounds.SqrDistance(Vector3.Lerp(a, b, (lo + hi) * .5f))) <= radius * radius;
        }

        public bool Cancel()
        {
            if (LookingOutside)
            {
                if (controller) controller.CancelActiveInteraction();
                window.Release();
                return true;
            }
            if (!owns) return false;

            if (guided && controller && controller.OwnsStationaryAction(this)) controller.EndStationaryAction(Finish);
            else if (guided) Finish();
            else { Finish(); controller?.CancelActiveInteraction(); }
            return true;
        }

        private void OnPhase(PlayerAnimatedInteractionPhase phase)
        {
            if (LookingOutside && phase == PlayerAnimatedInteractionPhase.Idle) window.Release();
            if (owns && phase == PlayerAnimatedInteractionPhase.Idle)
            {
                // Retake modal input before the next gameplay sample. Keep the
                // acquired grip through the handoff to procedural steps.
                if (completed && controller.TryBeginGroundedSequence(follow, Finish))
                {
                    guided = true;
                    rig.CaptureStance();
                    return;
                }
                if (completed) LastBlockReason = "Cannot take grounded balcony steps.";
                if (!completed) LastBlockReason = "Shared " + previousPhase +
                    " cancelled before door completion at " + player.GameObject.transform.position +
                    "; authored dock=" + Plan.EntryRootPosition + ".";
                Finish();
            }
            previousPhase = phase;
        }
        private void OnCompleted() { if (owns && exitRequested) completed = true; }

        private void CloseWhenClear()
        {
            // A cancelled crossing must never close a panel through the capsule.
            retryClose = OpenFraction > 0f && SweepBlocked(OpenFraction, 0f, Vector3.zero);
            if (!retryClose && OpenFraction > 0f) ApplyPose(0f);
        }

        private void Finish()
        {
            if (guided) player.Motor?.CancelInteractionPoseMove();
            rig?.Restore();
            rig?.ClearSupport();
            guided = owns = false;
            ContactWeight = 0f;
            if (player.Interactor) player.Interactor.SetInteractionFilter(this, null);
            CloseWhenClear();
        }
        private void Unsubscribe()
        {
            if (controller == null) return;
            controller.PhaseChanged -= OnPhase; controller.InteractionCompleted -= OnCompleted;
        }
        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        private static Vector3 Abs(Vector3 value) => new Vector3(Mathf.Abs(value.x), Mathf.Abs(value.y), Mathf.Abs(value.z));
        private static float Smooth(float value) { value = Mathf.Clamp01(value); return value * value * (3f - 2f * value); }
        private void OnDisable() => Cancel();
        private void OnDestroy() { Cancel(); Unsubscribe(); }
    }
}
