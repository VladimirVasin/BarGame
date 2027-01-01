using System;
using UnityEngine;

namespace BarPromenade
{
    // The grounded hero can follow only the start of a local door's arc.
    // Load the panel before the latch gives, let the right hand slip off the
    // lever, then release the guiding palm as the leaf swings beyond reach.
    internal readonly struct LocalDoorSwing
    {
        private readonly Transform hinge;
        private readonly Vector3 palm;
        private readonly float side, start;
        internal readonly float Target;

        internal LocalDoorSwing(Transform hinge, Transform surface, Bounds bounds, Vector3 dock,
            Vector3 facing, Vector3 handle, float fraction)
        {
            this.hinge = hinge;
            start = fraction;
            Target = start < .5f ? 1f : 0f;
            // Either the hinge or the mesh may carry an FBX unit conversion.
            // Keep the hand margins in metres and one spot fixed on the leaf.
            Matrix4x4 local = Matrix4x4.TRS(hinge.position, hinge.rotation, Vector3.one).inverse;
            Matrix4x4 map = local * surface.localToWorldMatrix;
            Bounds panel = new Bounds(map.MultiplyPoint3x4(bounds.center), Vector3.zero);
            Vector3 min = bounds.min, max = bounds.max;
            for (int i = 0; i < 8; ++i)
                panel.Encapsulate(map.MultiplyPoint3x4(new Vector3((i & 1) == 0 ? min.x : max.x,
                    (i & 2) == 0 ? min.y : max.y, (i & 4) == 0 ? min.z : max.z)));
            Vector3 shoulder = local.MultiplyPoint3x4(dock + Vector3.Cross(facing, Vector3.up) * .20f + Vector3.up * 1.42f);
            side = Mathf.Sign(local.MultiplyPoint3x4(dock).z - panel.center.z);
            float aboveGrip = Mathf.Max(shoulder.y, local.MultiplyPoint3x4(handle).y + .23f);
            palm = new Vector3(Mathf.Clamp(shoulder.x, panel.min.x + .05f, panel.max.x - .05f),
                Mathf.Min(aboveGrip, panel.max.y - .12f),
                panel.center.z + side * panel.extents.z);
        }

        internal float Fraction(float elapsed) =>
            Mathf.SmoothStep(start, Target, (elapsed - .14f) / 1.06f);

        internal float Apply(PlayerRuntime player, PlayerAnimatedInteractionController controller,
            VillageWorkroomHandContacts hands, ref DoorArmBalance arm, Vector3 handle, float fraction,
            float travelScale = 1f)
        {
            arm.Restore();
            if (controller.Phase is not (PlayerAnimatedInteractionPhase.Entering or PlayerAnimatedInteractionPhase.Looping))
                return 0f;
            float load = controller.Phase == PlayerAnimatedInteractionPhase.Entering ? controller.PhaseProgress : 1f;
            float travel = Mathf.Abs(fraction - start) * travelScale;
            float grip = Mathf.SmoothStep(0f, 1f, load) * Mathf.SmoothStep(1f, 0f, (travel - .015f) / .145f);
            float pressure = Mathf.SmoothStep(0f, 1f, load / .90f) * Mathf.SmoothStep(1f, 0f, (travel - .075f) / .27f);
            if (pressure > 0f)
            {
                VillageWorkroomHandContacts.RefreshPresentation(player, controller);
                var brace = new PlayerWallReachPose(false, hinge.position + hinge.rotation * palm, hinge.forward * side,
                    pressure, SurfaceGesture.Brace, 0f, 0f);
                arm.Reach(hands, player.Motor.transform, pressure, brace);
                if (grip > 0f) hands.Apply(handle, null, grip);
            }
            return grip;
        }
    }

    /// <summary>One solid leaf shared by visible hero actions and reserved NPC visits.</summary>
    [DefaultExecutionOrder(300)]
    [DisallowMultipleComponent]
    public sealed class InteriorHingedDoorInteraction : MonoBehaviour, IInteractable
    {
        public const float SwingSeconds = .65f;
        private static readonly PlayerAnimatedInteractionDefinition Definition = new PlayerAnimatedInteractionDefinition(
            "DoorUseEnter", "DoorUseLoop", "DoorUseExit", 6, 12f, 2, 8f, 6, 12f);
        private PlayerRuntime player;
        private PlayerAnimatedInteractionController controller;
        private CharacterController body;
        private Transform hinge, outsideHandle, insideHandle;
        private BoxCollider leaf;
        private VillageWorkroomHandContacts hands;
        private DoorArmBalance freeArm;
        private Quaternion closedRotation;
        private Matrix4x4 leafFromHinge;
        private Vector3 outsideDock, insideDock, closedNormal, contactLocal;
        private LocalDoorSwing swing;
        private float angle, initialFraction, elapsed;
        private bool owns, exitRequested;
        private BarWashroomAccess washroomAccess;
        private Collider[] nearbyBodies = new Collider[16];
        private UnityEngine.Object npcBodyOwner;
        private Transform npcBody;
        private float npcRadius, npcHeight;
        private string openPrompt = "interaction.open_village_door", closePrompt = "interaction.close_village_door";
        private Func<Vector3, Vector3> resolveDock;

        public event Action<bool> InteractionFinished;
        public float OpenFraction { get; private set; }
        public bool IsOpen => OpenFraction >= .999f;
        public bool IsClosed => OpenFraction <= .001f;
        public bool OwnsActiveInteraction => owns;
        public PlayerDoorActionPlan Plan { get; private set; }
        public Transform RightGrip => hands?.RightGrip;
        public float RightWristDistance => hands?.RightWristDistance ?? 0f;
        public float RightReachLimit => hands?.RightReachLimit ?? 0f;
        public float ContactWeight { get; private set; }
        internal bool Braced => freeArm.Braced;
        public string PromptKey => washroomAccess != null && washroomAccess.IsLocked && !IsInside
            ? BarWashroomAccess.OccupiedKey
            : OpenFraction >= .5f ? closePrompt : openPrompt;
        public Vector3 GroundedOutsideDock => outsideDock;
        public Vector3 GroundedInsideDock => insideDock;
        public Vector3 InteractionPosition => hinge != null ?
            (IsInside ? insideHandle.position : outsideHandle.position) : transform.position;

        private bool IsInside => player.GameObject != null &&
            Vector3.Dot(player.GameObject.transform.position - hinge.position, closedNormal) > 0f;

        public void Initialize(PlayerRuntime runtime, PlayerAnimatedInteractionController sharedController,
            Transform pivot, BoxCollider solidLeaf, Transform outerHandle, Transform innerHandle,
            Vector3 groundedOutsideDock, Vector3 groundedInsideDock, float openAngle = -90f,
            float initialOpenFraction = 0f, Func<Vector3, Vector3> groundedDock = null)
        {
            if (runtime.GameObject == null || sharedController == null || !sharedController.IsInitialized ||
                pivot == null || solidLeaf == null || solidLeaf.isTrigger || !solidLeaf.enabled ||
                outerHandle == null || innerHandle == null || !solidLeaf.transform.IsChildOf(pivot) ||
                float.IsNaN(openAngle) || float.IsInfinity(openAngle) || Mathf.Abs(openAngle) > 90f || Mathf.Abs(openAngle) < 1f ||
                float.IsNaN(initialOpenFraction) || initialOpenFraction < 0f || initialOpenFraction > 1f)
                throw new ArgumentException("An interior door requires a solid leaf, measured handles/docks and the live shared hero.");
            Cancel(); Unsubscribe();
            player = runtime; controller = sharedController; hinge = pivot; leaf = solidLeaf;
            outsideHandle = outerHandle; insideHandle = innerHandle;
            outsideDock = groundedOutsideDock; insideDock = groundedInsideDock; angle = openAngle;
            resolveDock = groundedDock;
            closedRotation = hinge.localRotation * Quaternion.Inverse(Quaternion.Euler(0f, angle * initialOpenFraction, 0f));
            closedNormal = hinge.parent != null ? hinge.parent.rotation * closedRotation * Vector3.forward : closedRotation * Vector3.forward;
            leafFromHinge = hinge.worldToLocalMatrix * leaf.transform.localToWorldMatrix;
            body = runtime.GameObject.GetComponent<CharacterController>();
            Player3DAssetRegistry registry = runtime.GameObject.GetComponentInChildren<Player3DAssetRegistry>();
            if (body == null || registry == null) throw new InvalidOperationException("The door requires the production hero capsule and rig.");
            hands = new VillageWorkroomHandContacts(runtime.GameObject.transform, registry);
            OpenFraction = initialOpenFraction;
            controller.PhaseChanged += OnPhase;
            controller.InteractionCompleted += OnCompleted;
        }

        public bool CanInteract(PlayerInteractor interactor) => isActiveAndEnabled && !owns && hinge != null &&
            leaf != null && leaf.enabled && !leaf.isTrigger && controller != null && controller.isActiveAndEnabled &&
            controller.Phase == PlayerAnimatedInteractionPhase.Idle && interactor != null &&
            interactor == player.Interactor && interactor.InputEnabled && !GameTimeScaleRuntime.IsPaused &&
            !SceneTransitionService.IsTransitioning && !CounterMenuInput.IsBlockedByOtherUi();

        public void Interact(PlayerInteractor interactor) { if (CanInteract(interactor)) Begin(); }

        public bool Begin() => Begin(null, 0);

        public bool Begin(System.Collections.Generic.IReadOnlyList<Vector3> approachWaypoints, int approachWaypointCount)
        {
            if (!CanInteract(player.Interactor)) return false;
            if (washroomAccess != null && !washroomAccess.CanHeroOperateDoor(IsInside)) return false;
            bool inside = IsInside;
            initialFraction = OpenFraction;
            Vector3 dock = inside ? insideDock : outsideDock;
            contactLocal = hinge.InverseTransformPoint((inside ? insideHandle : outsideHandle).position);
            if (OpenFraction >= .5f)
            {
                if (inside)
                {
                    // Beyond the entire leaf arc, not in the wedge that it must cross.
                    float width = Mathf.Max(leaf.size.x, leaf.size.z) * Mathf.Abs(leaf.transform.lossyScale.x);
                    Vector3 local = new Vector3(.35f, 0f, width + .35f);
                    dock = ClosedPoint(local) + Vector3.up * PlayerFactory.GroundedRootOffset;
                }
                else
                {
                    // An inward open handle is out of reach from the hall. Take
                    // the near panel edge, then release the same physical leaf.
                    contactLocal.x = .18f;
                    dock = ClosedPoint(new Vector3(.40f, 0f, -.42f)) +
                        Vector3.up * PlayerFactory.GroundedRootOffset;
                }
            }
            if (resolveDock != null) dock = resolveDock(dock);
            Vector3 contact = hinge.TransformPoint(contactLocal);
            Vector3 facing = contact - dock; facing.y = 0f;
            if (facing.sqrMagnitude < .0001f) return false;
            facing = Quaternion.AngleAxis(-45f, Vector3.up) * facing.normalized;
            swing = new LocalDoorSwing(hinge, leaf.transform, new Bounds(leaf.center, leaf.size),
                dock, facing, contact, initialFraction);
            if (IntersectsSweep(OpenFraction, swing.Target, dock - player.GameObject.transform.position)) return false;
            Plan = PlayerDoorActionPlan.CreateStationary(contact, dock, facing);
            owns = true; exitRequested = false; elapsed = 0f;
            try
            {
                bool accepted = controller.BeginPositioned(Definition, Plan.EntryPose, Plan.ActionHipPosition,
                    Plan.ExitPose, .35f, approachWaypoints, approachWaypointCount,
                    approachWaypointCount > 0 ? .03f : PlayerAnimatedInteractionController.ApproachWaypointArrivalRadius);
                if (!accepted) Finish(false);
                return accepted;
            }
            catch { Finish(false); throw; }
        }

        private Vector3 ClosedPoint(Vector3 local) =>
            hinge.parent != null ? hinge.parent.TransformPoint(hinge.localPosition + closedRotation * local) : hinge.position + closedRotation * local;

        public void ConfigureWashroomAccess(BarWashroomAccess access) => washroomAccess = access;

        internal void ConfigurePromptKeys(string openKey, string closeKey)
        {
            openPrompt = openKey;
            closePrompt = closeKey;
        }

        public Transform GetNpcHandle(bool inside) => inside ? insideHandle : outsideHandle;

        public Vector3 GetNpcDock(bool inside, bool targetOpen)
        {
            // The NPC's ordinary arm graph reaches from outside the complete
            // swept leaf. Hero docking remains owned by its authored action.
            if (targetOpen)
                return ClosedPoint(inside ? new Vector3(1.25f, 0f, .50f) : new Vector3(.55f, 0f, -.40f)) +
                    Vector3.up * PlayerFactory.GroundedRootOffset;
            float width = Mathf.Max(leaf.size.x, leaf.size.z) * Mathf.Abs(leaf.transform.lossyScale.x);
            return ClosedPoint(inside ? new Vector3(.20f, 0f, width + .22f) : new Vector3(.30f, 0f, -.30f)) +
                Vector3.up * PlayerFactory.GroundedRootOffset;
        }

        public Vector3 GetNpcContact(bool inside, bool targetOpen)
        {
            Transform handle = GetNpcHandle(inside);
            Vector3 local = hinge.InverseTransformPoint(handle.position);
            if (!targetOpen && !inside) local.x = .18f;
            return hinge.TransformPoint(local);
        }

        internal void RegisterNpcBody(UnityEngine.Object owner, Transform actor, float radius, float height)
        {
            npcBodyOwner = owner; npcBody = actor; npcRadius = radius; npcHeight = height;
        }

        internal void UnregisterNpcBody(UnityEngine.Object owner)
        {
            if (!ReferenceEquals(owner, npcBodyOwner)) return;
            npcBodyOwner = null; npcBody = null;
        }

        /// <summary>Uses the same solid leaf and sweep as the foreground hero action.</summary>
        public bool TrySetNpcOpenFraction(UnityEngine.Object owner, float fraction)
        {
            if (owns || washroomAccess == null || !washroomAccess.CanNpcOperateDoor(owner)) return false;
            return ApplyFraction(fraction, false);
        }

        /// <summary>Moves only through a capsule-free sweep; never disables the solid leaf.</summary>
        public bool TrySetOpenFraction(float fraction) => ApplyFraction(fraction, false);

        internal static void PlayMotion(float from, float to, Vector3 at, bool folding = false)
        {
            DoorHingeAudio.Motion(from, to, at, folding ? .75f : 1f);
            if (from <= .02f && to > .02f || from >= .98f && to < .98f)
                RetroAudio.PlayAt(RetroSfxId.Handle, at);
            if (from <= .32f && to > .32f || from >= .68f && to < .68f)
                RetroAudio.PlayAt(folding ? RetroSfxId.HingeFold : RetroSfxId.PanelMove, at);
            if (from > .015f && to <= .015f) RetroAudio.PlayAt(RetroSfxId.DoorSeat, at);
        }

        private bool ApplyFraction(float fraction, bool cleanup)
        {
            if (hinge == null || body == null || !cleanup && GameTimeScaleRuntime.IsPaused ||
                float.IsNaN(fraction) || float.IsInfinity(fraction)) return false;
            fraction = Mathf.Clamp01(fraction);
            if (IntersectsSweep(OpenFraction, fraction, Vector3.zero)) return false;
            if (!cleanup)
            {
                Vector3 handle = outsideHandle ? outsideHandle.position : hinge.position;
                PlayMotion(OpenFraction, fraction, handle);
                LocalAir.Door(handle, closedNormal, OpenFraction, fraction);
            }
            OpenFraction = fraction;
            hinge.localRotation = closedRotation * Quaternion.Euler(0f, angle * fraction, 0f);
            return true;
        }

        public bool Cancel()
        {
            if (!owns) return false;
            // A blocked rollback stays physically where it is; the next E may
            // finish either direction, and the collider never traps a capsule.
            ApplyFraction(initialFraction, true);
            Finish(false);
            controller?.CancelActiveInteraction();
            return true;
        }

        private void Update()
        {
            if (!owns) return;
            if (hinge == null || leaf == null || controller == null || !controller.isActiveAndEnabled ||
                SceneTransitionService.IsTransitioning) { Cancel(); return; }
            if (GameTimeScaleRuntime.IsPaused || exitRequested || controller.Phase != PlayerAnimatedInteractionPhase.Looping) return;
            elapsed += Mathf.Min(.05f, Time.deltaTime);
            float next = swing.Fraction(elapsed);
            if (next != OpenFraction && !TrySetOpenFraction(next)) { Cancel(); return; }
            if (OpenFraction == swing.Target)
            {
                exitRequested = true;
                controller.RequestExitAtLoopBoundaryWithClip("DoorUseExit");
            }
        }

        private void OnPhase(PlayerAnimatedInteractionPhase phase)
        {
            if (owns && phase == PlayerAnimatedInteractionPhase.Idle)
            {
                ApplyFraction(initialFraction, true);
                Finish(false);
            }
        }
        private void OnCompleted() { if (owns) Finish(exitRequested); }
        private void LateUpdate() => RefreshHandContact();

        public void RefreshHandContact()
        {
            if (!owns || controller == null || hinge == null) return;
            ContactWeight = swing.Apply(player, controller, hands, ref freeArm,
                hinge.TransformPoint(contactLocal), OpenFraction);
        }

        private bool IntersectsSweep(float from, float to, Vector3 bodyOffset)
        {
            if (body == null || !body.enabled || leaf == null || !leaf.enabled) return true;
            Vector3 scale = body.transform.lossyScale;
            float radius = body.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z));
            float halfSegment = Mathf.Max(0f, body.height * Mathf.Abs(scale.y) * .5f - radius);
            Vector3 centre = body.transform.TransformPoint(body.center) + bodyOffset;
            Vector3 a = centre - body.transform.up * halfSegment, b = centre + body.transform.up * halfSegment;
            if (CapsuleIntersectsSweep(from, to, a, b, radius)) return true;
            if (npcBodyOwner != null && npcBody != null)
            {
                Vector3 up = npcBody.up;
                Vector3 actorCentre = npcBody.position + up * (npcHeight * .5f);
                float segment = Mathf.Max(0f, npcHeight * .5f - npcRadius);
                if (CapsuleIntersectsSweep(from, to, actorCentre - up * segment,
                    actorCentre + up * segment, npcRadius)) return true;
            }
            // A bounded broad phase includes other real actor capsules near the
            // hinge. It does not scan the scene or alter collision ownership.
            Physics.SyncTransforms();
            Vector3 queryCentre = hinge.position + Vector3.up * 1.1f;
            int count;
            while (true)
            {
                count = Physics.OverlapSphereNonAlloc(queryCentre, 3.5f, nearbyBodies,
                    Physics.AllLayers, QueryTriggerInteraction.Ignore);
                if (count < nearbyBodies.Length) break;
                if (nearbyBodies.Length >= 64)
                {
                    Collider[] all = Physics.OverlapSphere(queryCentre, 3.5f,
                        Physics.AllLayers, QueryTriggerInteraction.Ignore);
                    for (int i = 0; i < all.Length; i++)
                        if (OtherBodyIntersectsSweep(all[i], from, to)) return true;
                    return false;
                }
                Array.Resize(ref nearbyBodies, nearbyBodies.Length * 2);
            }
            for (int i = 0; i < count; i++)
                if (OtherBodyIntersectsSweep(nearbyBodies[i], from, to)) return true;
            return false;
        }

        private bool OtherBodyIntersectsSweep(Collider candidate, float from, float to)
        {
            if (candidate == null || candidate == body || !candidate.enabled || candidate.isTrigger) return false;
            Vector3 scale = candidate.transform.lossyScale;
            Vector3 centre, up;
            float radius, height;
            if (candidate is CharacterController character)
            {
                centre = character.transform.TransformPoint(character.center);
                up = character.transform.up;
                radius = character.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z));
                height = character.height * Mathf.Abs(scale.y);
            }
            else if (candidate is CapsuleCollider capsule)
            {
                centre = capsule.transform.TransformPoint(capsule.center);
                Vector3 axis = capsule.direction == 0 ? Vector3.right : capsule.direction == 1 ? Vector3.up : Vector3.forward;
                up = capsule.transform.TransformDirection(axis).normalized;
                float axisScale = capsule.direction == 0 ? Mathf.Abs(scale.x) : capsule.direction == 1 ? Mathf.Abs(scale.y) : Mathf.Abs(scale.z);
                float radialScale = capsule.direction == 0 ? Mathf.Max(Mathf.Abs(scale.y), Mathf.Abs(scale.z)) :
                    capsule.direction == 1 ? Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z)) : Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.y));
                radius = capsule.radius * radialScale;
                height = capsule.height * axisScale;
            }
            else return false;
            float segment = Mathf.Max(0f, height * .5f - radius);
            return CapsuleIntersectsSweep(from, to, centre - up * segment, centre + up * segment, radius);
        }

        private bool CapsuleIntersectsSweep(float from, float to, Vector3 a, Vector3 b, float radius)
        {
            Bounds bounds = new Bounds(leaf.center, leaf.size);
            Vector3 leafScale = leaf.transform.lossyScale;
            float minimumScale = Mathf.Max(.0001f, Mathf.Min(Mathf.Abs(leafScale.x), Mathf.Abs(leafScale.y), Mathf.Abs(leafScale.z)));
            float reach = 0f;
            for (int corner = 0; corner < 4; corner++)
            {
                Vector3 local = new Vector3((corner & 1) == 0 ? bounds.min.x : bounds.max.x,
                    bounds.center.y, (corner & 2) == 0 ? bounds.min.z : bounds.max.z);
                Vector3 point = leafFromHinge.MultiplyPoint3x4(local);
                reach = Mathf.Max(reach, new Vector2(point.x, point.z).magnitude);
            }
            reach *= Mathf.Max(Mathf.Abs(hinge.lossyScale.x), Mathf.Abs(hinge.lossyScale.z));
            int steps = Mathf.Max(1, Mathf.CeilToInt(Mathf.Abs(to - from) * Mathf.Abs(angle) / 2f));
            float arcMargin = Mathf.Abs(to - from) * Mathf.Abs(angle) * Mathf.Deg2Rad / steps * .5f * reach;
            float clearance = (radius + .003f + arcMargin) / minimumScale;
            Matrix4x4 parent = hinge.parent != null ? hinge.parent.localToWorldMatrix : Matrix4x4.identity;
            for (int i = 0; i <= steps; i++)
            {
                Quaternion rotation = closedRotation * Quaternion.Euler(0f, angle * Mathf.Lerp(from, to, i / (float)steps), 0f);
                Matrix4x4 inverse = (parent * Matrix4x4.TRS(hinge.localPosition, rotation, hinge.localScale) * leafFromHinge).inverse;
                if (SegmentBoxDistanceSquared(inverse.MultiplyPoint3x4(a), inverse.MultiplyPoint3x4(b), bounds) <= clearance * clearance) return true;
            }
            return false;
        }

        private static float SegmentBoxDistanceSquared(Vector3 a, Vector3 b, Bounds bounds)
        {
            float low = 0f, high = 1f;
            for (int i = 0; i < 20; i++)
            {
                float first = (2f * low + high) / 3f, second = (low + 2f * high) / 3f;
                if (bounds.SqrDistance(Vector3.Lerp(a, b, first)) <= bounds.SqrDistance(Vector3.Lerp(a, b, second))) high = second;
                else low = first;
            }
            return Mathf.Min(bounds.SqrDistance(a), bounds.SqrDistance(b), bounds.SqrDistance(Vector3.Lerp(a, b, (low + high) * .5f)));
        }
        private void Finish(bool completed)
        {
            if (!owns) return;
            freeArm.Restore();
            owns = false; ContactWeight = 0f;
            InteractionFinished?.Invoke(completed);
        }
        private void Unsubscribe()
        {
            if (controller == null) return;
            controller.PhaseChanged -= OnPhase;
            controller.InteractionCompleted -= OnCompleted;
        }
        private void OnDisable() => Cancel();
        private void OnDestroy() { Cancel(); Unsubscribe(); InteractionFinished = null; }
    }
}
