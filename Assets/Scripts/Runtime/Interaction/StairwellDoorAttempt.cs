using UnityEngine;

namespace BarPromenade
{
    // Only the occupied, ordinary stairwell owns these actions. A staged view
    // through the home peephole has the same geometry but no live triggers.
    [DefaultExecutionOrder(310)]
    internal sealed class StairwellDoorAttempt : MonoBehaviour, IInteractable
    {
        private static readonly PlayerAnimatedInteractionDefinition Gesture = new(
            "DoorUseEnter", "DoorUseLoop", "DoorUseExit", 6, 12f, 2, 8f, 6, 12f);
        private static readonly float[] Knocks = { .145f, .385f, .715f };
        private static readonly float[] Pulls = { .22f, .665f };
        private StairwellInteriorRoot root;
        private PlayerAnimatedInteractionController actor;
        private Transform hinge, handle, wrist, head;
        private VillageWorkroomHandContacts hands;
        private NpcHeroUpperBodyPose.Binding saved;
        private float floorY, elapsed, anticipation;
        private bool ownsAction;

        public string PromptKey => hinge ? "interaction.stairwell_grille" : "interaction.neighbour_knock";
        public Vector3 InteractionPosition => transform.position;
        internal int Impacts { get; private set; }
        internal Vector3 Target => handle ? handle.position : transform.position - transform.forward * .055f;
        internal Vector3 Grip => hands.RightGrip.position;
        internal float ViewYaw(float side) => transform.eulerAngles.y - (hinge ? 30f : 44f) * side;

        internal static void Install(StairwellInteriorRoot root)
        {
            var space = root.World.Root;
            // Grip and hinge are measured from the imported wicket. The blocker
            // stays on the frame for the entire action, even at maximum play.
            var pivot = space.Find("Wicket hinge");
            var grip = pivot.Find("Walkup Wicket grip");
            var gate = Add("Third floor latch", space.InverseTransformPoint(grip.position), 0f,
                root.Layout.ApartmentElevation);
            gate.hinge = pivot;
            gate.handle = grip;
            Flat(1, -1, 0f);
            Flat(2, 1, 0f);
            Flat(3, -1, root.Layout.ApartmentElevation);

            void Flat(int number, int side, float floor)
            {
                // Plain face of the padded leaf, offset from the peephole.
                float center = side < 0 ? -3.5f : -3.72f;
                Add("Neighbour " + number, new Vector3(side * 4.1225f, floor + 1.43f,
                    center - side * .19f), side * 90f, floor);
            }

            StairwellDoorAttempt Add(string label, Vector3 contact, float yaw, float floor)
            {
                var host = new GameObject(label);
                host.transform.SetParent(space, false);
                host.transform.SetLocalPositionAndRotation(contact, Quaternion.Euler(0f, yaw, 0f));
                var trigger = host.AddComponent<BoxCollider>();
                trigger.isTrigger = true;
                trigger.size = new Vector3(.96f, 1.22f, .12f);
                var target = host.AddComponent<StairwellDoorAttempt>();
                target.root = root;
                target.actor = root.AnimatedInteraction;
                target.floorY = space.position.y + floor + PlayerFactory.GroundedRootOffset;
                return target;
            }
        }

        public bool CanInteract(PlayerInteractor interactor)
        {
            if (!isActiveAndEnabled || !root || !root.IsInitialized || !actor || actor.IsActive ||
                !interactor || root.Player.Interactor != interactor || !interactor.InputEnabled ||
                !root.Player.Motor.InputEnabled || SceneTransitionService.IsTransitioning ||
                PauseMenuController.IsAnyPaused) return false;
            Vector3 p = interactor.transform.position;
            Vector3 local = transform.InverseTransformPoint(p);
            return Mathf.Abs(p.y - floorY) < .14f &&
                   local.z < -.08f && local.z > -1.44f && Mathf.Abs(local.x) < 1.05f;
        }

        public void Interact(PlayerInteractor interactor)
        {
            if (!CanInteract(interactor)) return;
            if (hands == null)
            {
                var registry = interactor.GetComponentInChildren<Player3DAssetRegistry>();
                hands = new VillageWorkroomHandContacts(interactor.transform, registry);
                saved = new NpcHeroUpperBodyPose.Binding(registry.ModelRoot);
                wrist = CityPedestrianHandProps.FindSocket(registry.ModelRoot, "hand.R");
                head = registry.Anchors.Head;
            }

            Vector3 dock = transform.position - transform.right * .265f - transform.forward * (hinge ? .51f : .545f);
            dock.y = floorY;
            var plan = PlayerDoorActionPlan.CreateStationary(transform.position, dock, transform.forward);
            if (!actor.BeginPositioned(Gesture, plan.EntryPose, plan.ActionHipPosition, plan.ExitPose, .14f)) return;

            elapsed = anticipation = 0f;
            Impacts = 0;
            ownsAction = true;
            root.DoorAttempt = this;
            actor.PhaseChanged += OnPhase;
        }

        private void OnPhase(PlayerAnimatedInteractionPhase phase)
        {
            if (phase == PlayerAnimatedInteractionPhase.Looping)
                root.Player.Interactor.SetInputEnabled(false);
            if (phase == PlayerAnimatedInteractionPhase.Idle) Release();
        }

        private static float Ease(float a, float b, float t) =>
            Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a, b, t));

        private void LateUpdate()
        {
            if (!ownsAction) return;
            if (!actor || !actor.IsActive) { Release(); return; }
            if (actor.Phase == PlayerAnimatedInteractionPhase.Positioning) return;

            bool loop = actor.Phase == PlayerAnimatedInteractionPhase.Looping;
            bool gate = hinge != null;
            float[] beats = gate ? Pulls : Knocks;
            bool impact = false;
            if (loop && !PauseMenuController.IsAnyPaused)
            {
                // When E is pressed looking away, let the shoulder catch up
                // before the first strike. Never depend on camera availability.
                bool turning = elapsed == 0f && anticipation < .6f && root.CameraFollow &&
                    Mathf.Abs(Mathf.DeltaAngle(root.CameraFollow.WalkingYaw, ViewYaw(1f))) > 9f;
                if (turning) anticipation += Time.deltaTime;
                else elapsed += Time.deltaTime;
                // Always present the contact sample, even when a hitch skips its time.
                if (Impacts < beats.Length && elapsed >= beats[Impacts])
                {
                    elapsed = beats[Impacts++];
                    impact = true;
                }
            }

            float pressure = 0f;
            for (int i = 0; i < beats.Length; ++i)
            {
                float t = elapsed - beats[i];
                float stroke = Ease(gate ? -.166f : -.108f, 0f, t) * (1f - Ease(0f, gate ? .088f : .126f, t));
                if (gate && t > 0f) stroke += .21f * Mathf.Sin(86f * t) * Mathf.Exp(-17f * t);
                pressure += stroke * (gate && i == 1 ? .72f : 1f);
            }
            if (gate) hinge.localRotation = Quaternion.Euler(0f, 1.32f * pressure, 0f);

            float reach = loop ? 1f : Ease(.08f, .98f, actor.PhaseProgress);
            if (actor.Phase == PlayerAnimatedInteractionPhase.Exiting) reach = 1f - reach;
            saved.Restore();
            VillageWorkroomHandContacts.RefreshPresentation(root.Player, actor);
            saved.Capture();
            if (gate)
            {
                hands.Spine.rotation = Quaternion.AngleAxis(-4f * pressure, transform.right) * hands.Spine.rotation;
                // The other palm takes the strain on the horizontal crosspiece.
                var brace = hinge.TransformPoint(new Vector3(.285f, -.031f, .007f));
                hands.Apply(Target, brace, reach);
            }
            else
            {
                float listen = Ease(.82f, 1.16f, elapsed);
                head.rotation = Quaternion.AngleAxis(-12f * listen * reach, transform.up) * head.rotation;
                Vector3 withdrawal = transform.forward * (.118f + .032f * listen) +
                                     transform.up * (.036f + .153f * listen);
                Quaternion turn = Quaternion.FromToRotation(hands.RightGrip.position - wrist.position,
                    transform.forward + transform.up * .34f);
                wrist.rotation = Quaternion.Slerp(Quaternion.identity, turn, reach) * wrist.rotation;
                hands.Apply(Target - withdrawal * (1f - pressure), null, reach, rightElbowDrop: 2.5f);
            }
            saved.IncludeContactCorrections();
            if (impact)
                RetroAudio.PlayAt(gate ? RetroSfxId.HitMetal : RetroSfxId.HitWood,
                    transform.position, Impacts == 1 ? .88f : Impacts == 2 ? .65f : .78f);
            if (loop && elapsed >= (gate ? 1.03f : 1.61f)) actor.RequestExit();
        }

        private void Release()
        {
            if (!ownsAction) return;
            ownsAction = false;
            if (actor) actor.PhaseChanged -= OnPhase;
            if (root && root.DoorAttempt == this) root.DoorAttempt = null;
            if (hinge) hinge.localRotation = Quaternion.identity;
            saved.Restore();
        }

        private void OnDisable()
        {
            if (!ownsAction) return;
            Release();
            if (actor && actor.IsActive) actor.CancelActiveInteraction();
        }
    }
}
