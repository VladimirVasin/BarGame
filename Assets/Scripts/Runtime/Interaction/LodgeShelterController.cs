using System;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace BarPromenade
{
    /// <summary>The two moving leaves commit only their end stops to the shelter state.</summary>
    [DefaultExecutionOrder(300)]
    public sealed class LodgeShelterController : MonoBehaviour
    {
        private AlpineVillageRoot village;
        private readonly Transform[] hinges = new Transform[2];
        private readonly Transform[] outsideGrips = new Transform[2], insideGrips = new Transform[2];
        private readonly MeshFilter[] panels = new MeshFilter[2];
        private readonly Bounds[] closedBounds = new Bounds[2];
        private readonly LodgeShelterInteraction[] doors = new LodgeShelterInteraction[2];
        private Renderer mantle;
        private MaterialPropertyBlock lampProperties;
        private readonly RaycastHit[] sightHits = new RaycastHit[24];
        private CharacterController playerBody;
        private static readonly PlayerAnimatedInteractionDefinition DoorUse = new PlayerAnimatedInteractionDefinition(
            "DoorUseEnter", "DoorUseLoop", "DoorUseExit", 6, 12f, 2, 8f, 6, 12f);
        private PlayerAnimatedInteractionController controller;
        private VillageWorkroomHandContacts hands;
        private DoorArmBalance freeArm;
        private LocalDoorSwing swing;
        private Vector3 localGrip;
        private int activeLeaf = -1;
        private float elapsed, fraction;
        internal bool OperatingDoor => activeLeaf >= 0;

        public int OpenDoorCount => (LodgeShelterSessionState.LeftDoorOpen ? 1 : 0) +
            (LodgeShelterSessionState.RightDoorOpen ? 1 : 0);
        public Light LanternLight { get; private set; }
        public LodgeShelterInteraction Cot { get; private set; }
        public LodgeShelterInteraction Kettle { get; private set; }
        public LodgeShelterInteraction Lantern { get; private set; }
        public LodgeShelterInteraction Door(int index) => doors[index];
        public Transform Hinge(int index) => hinges[index];

        public void Initialize(AlpineVillageRoot owner)
        {
            village = owner != null ? owner : throw new ArgumentNullException(nameof(owner));
            lampProperties = new MaterialPropertyBlock();
            playerBody = village.Player.GameObject.GetComponent<CharacterController>();
            controller = village.Player.GameObject.GetComponent<PlayerAnimatedInteractionController>();
            controller.PhaseChanged += OnPhase;
            for (int i = 0; i < 2; i++)
            {
                string side = i == 0 ? "Left" : "Right";
                hinges[i] = Anchor("LodgeDoor" + side + "Hinge");
                outsideGrips[i] = Anchor("LodgeDoor" + side + "Handle");
                insideGrips[i] = Anchor("LodgeDoor" + side + "InsideHandle");
                var panel = panels[i] = Anchor("LodgeDoor" + side + "Panel").GetComponent<MeshFilter>();
                if (panel == null) throw new InvalidOperationException("Missing solid lodge door panel.");
                closedBounds[i] = MeasureInRoom(panel);
                // Keep the E target in the opening even when parked against the wall.
                var dock = new GameObject("Lodge Door " + side + " Interaction");
                dock.transform.SetParent(transform, false);
                Vector3 centre = closedBounds[i].center;
                dock.transform.localPosition = new Vector3(centre.x, .02f, centre.z);
                doors[i] = AddInteraction(dock.transform, i == 0 ? LodgeShelterAction.LeftDoor : LodgeShelterAction.RightDoor);
                // Handles and braces project beyond the core panel and are
                // solid too. They must not appear through the capsule either.
                foreach (MeshCollider solid in hinges[i].GetComponentsInChildren<MeshCollider>())
                    closedBounds[i].Encapsulate(MeasureInRoom(solid.GetComponent<MeshFilter>()));
            }
            Cot = AddInteraction(Anchor("CotInteractionDock"), LodgeShelterAction.Cot);
            Kettle = AddInteraction(Anchor("KettleInteractionDock"), LodgeShelterAction.Kettle);
            Lantern = AddInteraction(Anchor("LanternInteractionDock"), LodgeShelterAction.Lantern);
            mantle = Anchor("LanternMantle").GetComponent<Renderer>();
            LanternLight = Anchor("LanternLightDock").gameObject.AddComponent<Light>();
            ConfigureLantern(LanternLight);
            RestoreState();
        }

        internal static void ConfigureLantern(Light source)
        {
            source.type = LightType.Point;
            source.color = new Color(1f, .74f, .43f);
            source.range = 6f;
            source.intensity = 5f;
            source.shadows = LightShadows.Soft;
            source.shadowStrength = .85f;
            source.shadowBias = .025f;
            source.shadowNormalBias = .08f;
            source.GetUniversalAdditionalLightData().additionalLightsShadowResolutionTier =
                UniversalAdditionalLightData.AdditionalLightsShadowResolutionTierMedium;
        }

        public bool ContainsInterior(Vector3 position)
        {
            Vector3 local = transform.InverseTransformPoint(position);
            return Mathf.Abs(local.x) < 8.68f && local.z > -5.68f && local.z < 5.68f &&
                local.y >= -.3f && local.y < 3.6f;
        }

        public bool ContainsWeatherShelter(Vector3 position)
        {
            Vector3 local = transform.InverseTransformPoint(position);
            // Follow the inside of the pitched roof. Precipitation outside the
            // windows remains visible instead of disappearing in a hero-centred hole.
            return Mathf.Abs(local.x) < 8.68f && Mathf.Abs(local.z) < 5.68f &&
                local.y >= -.3f && local.y < 4.95f - Mathf.Abs(local.z) * .235f;
        }

        public void RestoreState()
        {
            if (village == null) return;
            CancelDoor();
            for (int i = 0; i < 2; i++) ApplyDoor(i);
            ApplyLantern();
            Physics.SyncTransforms();
        }

        public bool TrySetDoorOpen(int index, bool open)
        {
            if (index < 0 || index > 1 || OperatingDoor || village == null || !isActiveAndEnabled ||
                GameTimeScaleRuntime.IsPaused || SceneTransitionService.IsTransitioning) return false;
            if (LodgeShelterSessionState.IsDoorOpen(index) == open) return true;
            // Direct state restoration also respects the occupied destination.
            if (playerBody != null && playerBody.enabled && OccupiesDestination(index, open)) return false;
            LodgeShelterSessionState.SetDoorOpen(index, open);
            ApplyDoor(index);
            Physics.SyncTransforms();
            return true;
        }

        internal bool BeginDoor(int index)
        {
            if (OperatingDoor || !controller || controller.IsActive || !controller.isActiveAndEnabled) return false;
            Transform hinge = hinges[index];
            bool open = LodgeShelterSessionState.IsDoorOpen(index);
            bool inside = transform.InverseTransformPoint(playerBody.transform.position).z > closedBounds[index].center.z;
            float sign = index == 0 ? -1f : 1f;
            Vector3 dock = hinge.localPosition;
            Vector3 contact;
            if (inside && open)
            {
                // The parked handle is behind masonry. Hook the exposed
                // edge beside the jamb and let it swing away from the palm.
                contact = hinge.TransformPoint(new Vector3(-sign * .015f, 1.16f, .12f));
                dock.x -= sign * .40f;
                dock.z += .66f;
            }
            else
            {
                contact = (inside || open ? insideGrips[index] : outsideGrips[index]).position;
                // Stand clear of the full exterior half-circle, on the
                // latch side of the shut door or beyond the parked tip.
                dock.x += sign * (inside ? -1.04f : open ? 1.61f : -1.69f);
                dock.z += inside ? .66f : open ? -.74f : -.50f;
            }
            dock.y = .02f + PlayerFactory.GroundedRootOffset;
            dock = transform.TransformPoint(dock);
            Vector3 facing = Quaternion.AngleAxis(-30f, Vector3.up) *
                Vector3.ProjectOnPlane(contact - dock, Vector3.up).normalized;
            var plan = PlayerDoorActionPlan.CreateStationary(contact, dock, facing);
            hands ??= new VillageWorkroomHandContacts(playerBody.transform,
                playerBody.GetComponentInChildren<Player3DAssetRegistry>());
            localGrip = hinge.InverseTransformPoint(contact);
            fraction = open ? 1f : 0f;
            var surface = panels[index];
            swing = new LocalDoorSwing(hinge, surface.transform, surface.sharedMesh.bounds, dock, facing, contact, fraction);
            elapsed = 0f;
            if (!controller.BeginPositioned(DoorUse, plan.EntryPose, plan.ActionHipPosition, plan.ExitPose,
                .35f, settleOnSupport: true)) return false;
            activeLeaf = index;
            return true;
        }

        private void Update()
        {
            if (!OperatingDoor) return;
            if (!controller || !controller.isActiveAndEnabled || !controller.IsActive || village.IsDormant ||
                SceneTransitionService.IsTransitioning) { CancelDoor(); return; }
            if (GameTimeScaleRuntime.IsPaused || controller.Phase != PlayerAnimatedInteractionPhase.Looping ||
                fraction == swing.Target) return;
            Transform hinge = hinges[activeLeaf];
            // Even the projecting handles must clear the capsule. The
            // exterior arc fits a disc. Inside, its nearest point is closed.
            Vector3 centre = transform.InverseTransformPoint(playerBody.transform.TransformPoint(playerBody.center));
            Bounds box = closedBounds[activeLeaf];
            Vector3 radius = box.extents + AbsOffset(box.center - hinge.localPosition);
            Vector3 offset = centre - hinge.localPosition;
            float clearance = playerBody.radius + playerBody.skinWidth;
            if (centre.z < box.max.z + clearance &&
                new Vector2(offset.x, offset.z).magnitude < new Vector2(radius.x, radius.z).magnitude + clearance)
            {
                CancelDoor();
                return;
            }
            elapsed += Mathf.Min(.05f, Time.deltaTime);
            float next = swing.Fraction(elapsed * .72f);
            DoorHingeAudio.Motion(fraction, next, hinge.position + Vector3.up);
            fraction = next;
            hinge.localRotation = Quaternion.Euler(0f, (activeLeaf == 0 ? 180f : -180f) * next, 0f);
            if (fraction != swing.Target) return;
            LodgeShelterSessionState.SetDoorOpen(activeLeaf, fraction == 1f);
            Physics.SyncTransforms();
            controller.RequestExitAtLoopBoundaryWithClip("DoorUseExit");
        }

        private static Vector3 AbsOffset(Vector3 value) => new Vector3(Mathf.Abs(value.x), 0f, Mathf.Abs(value.z));

        private void LateUpdate()
        {
            if (OperatingDoor)
                swing.Apply(village.Player, controller, hands, ref freeArm,
                    hinges[activeLeaf].TransformPoint(localGrip), fraction, travelScale: 2f);
        }

        private void OnPhase(PlayerAnimatedInteractionPhase phase)
        {
            if (phase == PlayerAnimatedInteractionPhase.Idle) CancelDoor();
        }

        private void CancelDoor()
        {
            if (!OperatingDoor) return;
            freeArm.Restore();
            ApplyDoor(activeLeaf);
            activeLeaf = -1;
            if (controller && controller.IsActive) controller.CancelActiveInteraction();
        }

        public bool SetLanternLit(bool lit)
        {
            if (village == null || !isActiveAndEnabled || GameTimeScaleRuntime.IsPaused ||
                SceneTransitionService.IsTransitioning) return false;
            LodgeShelterSessionState.SetLanternLit(lit);
            ApplyLantern();
            return true;
        }

        internal bool CanInteract(PlayerInteractor interactor, LodgeShelterInteraction target)
        {
            if (village == null || village.IsDormant || !isActiveAndEnabled || OperatingDoor ||
                interactor != village.Player.Interactor || !interactor.isActiveAndEnabled ||
                !interactor.InputEnabled || interactor.InteractKeyClaimed || GameTimeScaleRuntime.IsPaused ||
                BarMinigameModalLock.IsAnyLocked || SceneTransitionService.IsTransitioning ||
                CounterMenuInput.IsBlockedByOtherUi()) return false;
            Vector3 ground = target.InteractionPosition;
            Vector3 difference = ground - interactor.transform.position;
            if (Mathf.Abs(difference.y) > .35f || difference.sqrMagnitude > 1.65f * 1.65f) return false;
            Vector3 start = interactor.transform.position + Vector3.up * .9f;
            Vector3 end = ground + Vector3.up * .9f;
            Vector3 ray = end - start;
            int count = Physics.RaycastNonAlloc(start, ray.normalized, sightHits, ray.magnitude,
                PlayerInteractor.InteractionLayerMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Transform hit = sightHits[i].transform;
                if (hit.IsChildOf(interactor.transform)) continue;
                // A door is reachable from either face; only its own solid parts
                // may stand between the hero and its doorway interaction dock.
                if (target.IsDoor && hit.IsChildOf(hinges[target.DoorIndex])) continue;
                return false;
            }
            return count < sightHits.Length;
        }

        private LodgeShelterInteraction AddInteraction(Transform dock, LodgeShelterAction action)
        {
            var target = dock.gameObject.AddComponent<LodgeShelterInteraction>();
            target.Initialize(this, action);
            var trigger = dock.gameObject.AddComponent<SphereCollider>();
            trigger.isTrigger = true;
            trigger.radius = .18f;
            // Floor docks are probed at torso height by the shared interactor.
            trigger.center = Vector3.up * .8f;
            return target;
        }

        internal Vector3 InteractionGround(Transform target)
        {
            Vector3 local = transform.InverseTransformPoint(target.position);
            local.y = .02f + PlayerFactory.GroundedRootOffset;
            return transform.TransformPoint(local);
        }

        private bool OccupiesDestination(int index, bool open)
        {
            Bounds bounds = closedBounds[index];
            if (open)
            {
                Vector3 hinge = hinges[index].localPosition;
                Vector3 centre = bounds.center;
                centre.x = 2f * hinge.x - centre.x;
                centre.z = 2f * hinge.z - centre.z;
                bounds.center = centre;
            }
            Vector3 centreLocal = transform.InverseTransformPoint(playerBody.transform.TransformPoint(playerBody.center));
            float radius = playerBody.radius + playerBody.skinWidth;
            if (centreLocal.y + playerBody.height * .5f < bounds.min.y ||
                centreLocal.y - playerBody.height * .5f > bounds.max.y) return false;
            float dx = Mathf.Max(bounds.min.x - centreLocal.x, 0f, centreLocal.x - bounds.max.x);
            float dz = Mathf.Max(bounds.min.z - centreLocal.z, 0f, centreLocal.z - bounds.max.z);
            return dx * dx + dz * dz <= radius * radius;
        }

        private Bounds MeasureInRoom(MeshFilter panel)
        {
            Bounds bounds = default;
            bool first = true;
            foreach (Vector3 vertex in panel.sharedMesh.vertices)
            {
                Vector3 point = transform.InverseTransformPoint(panel.transform.TransformPoint(vertex));
                if (first) { bounds = new Bounds(point, Vector3.zero); first = false; }
                else bounds.Encapsulate(point);
            }
            return bounds;
        }

        private void ApplyDoor(int index) => hinges[index].localRotation = Quaternion.Euler(0f,
            LodgeShelterSessionState.IsDoorOpen(index) ? (index == 0 ? 180f : -180f) : 0f, 0f);

        private void ApplyLantern()
        {
            bool lit = isActiveAndEnabled && LodgeShelterSessionState.LanternLit;
            LanternLight.enabled = lit;
            SetMantle(mantle, lampProperties, lit);
        }

        internal static void SetMantle(Renderer mantle, MaterialPropertyBlock lampProperties, bool lit)
        {
            mantle.sharedMaterial = lit ? CityNightResources.EmissiveMaterial : RuntimePrimitiveFactory.DefaultMaterial;
            mantle.GetPropertyBlock(lampProperties);
            Color colour = lit ? new Color(1f, .81f, .5f) : new Color(.46f, .43f, .34f);
            lampProperties.SetColor("_BaseColor", colour);
            lampProperties.SetColor("_Color", colour);
            lampProperties.SetColor("_EmissionColor", lit ? colour * 2.4f : Color.black);
            mantle.SetPropertyBlock(lampProperties);
        }

        private Transform Anchor(string name) => LodgeStovePlan.Require(transform, name);
        private void OnEnable() { if (LanternLight != null) RestoreState(); }
        private void OnDisable()
        {
            CancelDoor();
            if (LanternLight != null) ApplyLantern();
        }
        private void OnDestroy() { if (controller) controller.PhaseChanged -= OnPhase; }
    }
}
