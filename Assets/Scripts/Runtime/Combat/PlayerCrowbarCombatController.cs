using UnityEngine;

namespace BarPromenade
{
    /// <summary>Session-owned acquired-weapon input outside the warehouse; motion and contacts stay in CombatActor.</summary>
    [DefaultExecutionOrder(-35)]
    [DisallowMultipleComponent]
    public sealed class PlayerCrowbarCombatController : MonoBehaviour
    {
        private enum PendingCommand { None, Strike, Parry }
        private PlayerRuntime player;
        private PlayerAnimatedInteractionController interaction;
        private PendingCommand pending;
        private bool queuedReload;
        internal PlayerHandEquipmentController Hands { get; set; }
        private IInteractable pendingInteraction;
        private bool equipmentDirty = true, attackRelease, parryRelease, stowing, equipmentVisible;
        private CombatWeaponId? desiredWeapon;
        private bool equipmentRequestPending = true;
        private PlayerCameraFollow cameraFollow;
        private Camera gameplayCamera;
        private Transform aimShoulder;
        private bool allowPistolShots;
        private PawnshopPistolChoice choice;
        internal PawnshopPistolChoice PistolChoice => choice;
        private CombatProjectilePool projectiles;
        private CombatCasingPool casings;
        private readonly CombatActor[] loneParticipant = new CombatActor[1];
        private RaycastHit[] aimHits = new RaycastHit[32];
        public CombatActor Actor { get; private set; }
        public bool HasPendingAction => pending != PendingCommand.None;
        public bool IsPreparingInteraction => pendingInteraction != null;

        public static PlayerCrowbarCombatController Install(PlayerRuntime runtime, Camera camera = null)
        {
            string scene = runtime.GameObject.scene.name;
            if (scene == SceneIds.CombatTest) return null;
            var controller = runtime.GameObject.AddComponent<PlayerCrowbarCombatController>();
            controller.allowPistolShots = AllowsWorldPistolShots(scene, GameSessionState.HomeSleepAppearanceActive);
            controller.player = runtime;
            controller.interaction = runtime.GameObject.GetComponent<PlayerAnimatedInteractionController>();
            controller.desiredWeapon = EquippedWeapon();
            controller.gameplayCamera = camera;
            controller.cameraFollow = camera != null ? camera.GetComponent<PlayerCameraFollow>() : null;
            GameSessionState.WorldItemsChanged += controller.OnWorldItemsChanged;
            GameSessionState.InventoryEquipmentChanged += controller.OnEquipmentChanged;
            return controller;
        }

        // The post-sleep labyrinth shares the ordinary stairwell's scene. The warehouse has its own controller.
        internal static bool AllowsWorldPistolShots(string scene, bool afterSleep) =>
            scene is SceneIds.MountainRoad or SceneIds.AlpineVillage ||
            scene == SceneIds.StairwellInterior && afterSleep;

        private void OnWorldItemsChanged() => equipmentDirty = true;

        private static CombatWeaponId? EquippedWeapon() =>
            GameSessionState.RightHandItem == InventoryItemId.CombatPistol ? CombatWeaponId.Pistol :
            GameSessionState.RightHandItem == InventoryItemId.CombatCrowbar ? CombatWeaponId.Crowbar : null;

        private void OnEquipmentChanged()
        {
            CombatWeaponId? equipped = EquippedWeapon();
            queuedReload = false;
            pending = PendingCommand.None;
            attackRelease = parryRelease = true;
            ReleasePistolAim();
            if (desiredWeapon == equipped) return;
            desiredWeapon = equipped;
            equipmentRequestPending = true;
        }

        private void RecordEquipment(bool equipped) => RecordWeapon(equipped ? Actor.WeaponId : null);

        private void RecordWeapon(CombatWeaponId? weapon)
        {
            desiredWeapon = weapon;
            if (weapon.HasValue)
                GameSessionState.TrySetInventoryItemEquipped(weapon == CombatWeaponId.Pistol
                    ? InventoryItemId.CombatPistol : InventoryItemId.CombatCrowbar, true);
            else
            {
                GameSessionState.TrySetInventoryItemEquipped(InventoryItemId.CombatCrowbar, false);
                GameSessionState.TrySetInventoryItemEquipped(InventoryItemId.CombatPistol, false);
            }
        }

        private void ApplyEquipmentRequest(bool attackHeld, bool parryHeld)
        {
            if (!equipmentRequestPending) return;
            if (desiredWeapon.HasValue && (PlayerVodkaBottleController.IsHandOccupied(gameObject) ||
                PlayerStreetSmokingController.IsHandOccupied(gameObject))) return;
            if (Actor.State.IsDefeated || Actor.IsKnockedDown || Actor.IsRagdollActive ||
                !Actor.BodyDamage.CanUseRightHand) return;
            Actor.SetCombatFocused(false);
            Actor.SetBlock(false);
            Actor.State.CancelParry();
            bool accepted = desiredWeapon.HasValue
                ? Actor.TrySelectWeapon(desiredWeapon.Value)
                : Actor.TryStowWeapon();
            if (accepted) equipmentRequestPending = false;
            attackRelease |= attackHeld;
            parryRelease |= parryHeld;
        }

        private bool CanReadCommands => player.Motor != null && player.Motor.InputEnabled &&
            player.Interactor.InputEnabled && !player.Interactor.InteractKeyClaimed &&
            !interaction.IsActive && GameCursor.ApplicationFocused && GameCursor.GameplayMouseInputAllowed &&
            !DebugFreeCamera.BlocksWorldInput && !SceneTransitionService.IsTransitioning &&
            !CounterMenuInput.IsBlockedByOtherUi() && GameInput.CanRead(GameInputContext.Gameplay);

        private void RefreshEquipment()
        {
            if (!equipmentDirty) return;
            bool hasPistol = GameSessionState.HasInventoryItem(InventoryItemId.CombatPistol);
            bool hasCrowbar = GameSessionState.HasInventoryItem(InventoryItemId.CombatCrowbar);
            bool owned = hasCrowbar || hasPistol;
            // A pickup's confirmation frame still belongs to its item screen.
            if (owned && !CanReadCommands) return;
            equipmentDirty = false;
            if (owned && Actor == null)
            {
                Actor = gameObject.AddComponent<CombatActor>();
                var loadout = !hasPistol ? CombatLoadoutSelection.CrowbarOnly :
                    hasCrowbar ? CombatLoadoutSelection.CrowbarAndPistol : CombatLoadoutSelection.PistolOnly;
                Actor.InitializeHero(player, loadout, initiallyStowed: true);
                GameSessionState.BindStreetVitals(Actor.State);
                Actor.SetCombatFocused(false);
                attackRelease = GameInput.IsHeld(GameInputAction.MeleeAttack, GameInputContext.PauseMenu);
                parryRelease = GameInput.IsHeld(GameInputAction.MeleeBlock, GameInputContext.PauseMenu);
            }
            if (Actor == null) return;
            // A retained City may wake with a second item bought while its actor was disabled.
            if (equipmentVisible != owned || Actor.enabled != owned)
            {
                equipmentVisible = owned;
                Actor.SetCarriedEquipmentActive(owned);
                Actor.enabled = owned;
                if (!owned) CancelCommands();
            }
            if (hasPistol && hasCrowbar && !Actor.TryCompleteStoryLoadout())
            {
                equipmentDirty = true;
                return;
            }
            if (hasPistol && !allowPistolShots && choice == null && GameSessionState.BoughtPawnshopPistol &&
                gameplayCamera && player.Visual is Player3DCharacterPresentation visual)
            {
                choice = gameObject.AddComponent<PawnshopPistolChoice>();
                choice.Prepare(player, visual, interaction, Actor, gameplayCamera, OnChoiceEnded);
            }
            if (hasPistol && aimShoulder == null)
            {
                GameSessionState.ApplyStoryPistolState(Actor);
                aimShoulder = Actor.Ragdoll.PhysicsController.ChestBody.transform;
                if (allowPistolShots)
                {
                    projectiles = new CombatProjectilePool(transform);
                    casings = new CombatCasingPool(transform);
                }
            }
        }

        private void Update()
        {
            Hands?.BeginFrame();
            if (choice && choice.Active)
            {
                choice.Advance();
                return;
            }
            RefreshEquipment();
            bool canRead = CanReadCommands;
            if (Actor == null || !equipmentVisible)
            {
                Hands?.Tick(canRead, false);
                return;
            }
            if (Actor.LoadingLastCartridge)
            {
                // The cartridge owns E and movement while the regular carry
                // controller finishes any hand transfer and draws the pistol.
                attackRelease = parryRelease = true;
                if (interaction.IsActive || GameTimeScaleRuntime.IsPaused || PauseMenuController.IsAnyPaused) return;
                ReleasePistolAim();
                Actor.SuspendPistolInput();
                Hands?.Tick(true, true);
                if (!Hands || !Hands.HasLeft) ApplyEquipmentRequest(false, false);
                StepActor();
                return;
            }
            if (pendingInteraction != null)
            {
                Hands?.Tick(true, true);
                if (Hands && Hands.HasLeft && GameCursor.ApplicationFocused && !SceneTransitionService.IsTransitioning) return;
                AdvanceInteractionPreparation();
                return;
            }
            bool attackHeld = GameInput.IsHeld(GameInputAction.MeleeAttack, GameInputContext.PauseMenu);
            bool parryHeld = GameInput.IsHeld(GameInputAction.MeleeBlock, GameInputContext.PauseMenu);
            if (!canRead)
            {
                Hands?.Tick(false, false);
                queuedReload = false;
                attackRelease |= attackHeld; parryRelease |= parryHeld;
                pending = PendingCommand.None;
                equipmentRequestPending |= desiredWeapon.HasValue != Actor.HasWeaponInHand ||
                    desiredWeapon.HasValue && desiredWeapon.Value != Actor.WeaponId;
                if (!GameTimeScaleRuntime.IsPaused && !PauseMenuController.IsAnyPaused)
                {
                    ReleasePistolAim();
                    Actor.SuspendPistolInput();
                }
                Actor.SetBlock(false); Actor.State.CancelParry();
                // Pause freezes the current pose. A different rig/modal owner takes a clean handoff.
                if (!GameTimeScaleRuntime.IsPaused && !PauseMenuController.IsAnyPaused)
                {
                    Actor.State.CancelAction();
                    Actor.SetCombatFocused(false);
                }
                return;
            }
            if (!attackHeld) attackRelease = false;
            if (!parryHeld) parryRelease = false;
            ReadWeaponSelectionInput();
            Hands?.Tick(true, queuedReload || pending != PendingCommand.None);
            if (Hands && Hands.BlockDraw)
            {
                attackRelease |= attackHeld; parryRelease |= parryHeld;
                ReleasePistolAim();
                Actor.SetBlock(false);
                Actor.SetCombatFocused(false);
                Actor.SuspendPistolInput();
                StepActor();
                return;
            }
            ApplyEquipmentRequest(attackHeld, parryHeld);
            if (GameSessionState.EquippedDrinkItem != InventoryItemId.None ||
                PlayerVodkaBottleController.IsHandOccupied(gameObject) ||
                PlayerStreetSmokingController.IsHandOccupied(gameObject))
            {
                pending = PendingCommand.None;
                attackRelease |= attackHeld; parryRelease |= parryHeld;
                ReleasePistolAim(); Actor.SuspendPistolInput();
                Actor.SetBlock(false); Actor.State.CancelParry(); Actor.SetCombatFocused(false);
                StepActor();
                return;
            }
            if (Actor.IsPistol)
            {
                UpdatePistolCommands(attackHeld, parryHeld);
                StepActor();
                return;
            }
            ReleasePistolAim();
            bool strike = !attackRelease && GameInput.WasPressed(GameInputAction.MeleeAttack, GameInputContext.Gameplay);
            bool parry = !parryRelease && GameInput.WasPressed(GameInputAction.MeleeBlock, GameInputContext.Gameplay);
            if (equipmentRequestPending || Actor.IsSwitchingWeapon)
            {
                strike = parry = false;
                attackRelease |= attackHeld;
                parryRelease |= parryHeld;
            }
            if (Hands && Hands.HasLeft && Actor.HasWeaponInHand &&
                (strike || parry || pending != PendingCommand.None))
            {
                if (pending == PendingCommand.None) pending = parry ? PendingCommand.Parry : PendingCommand.Strike;
                StepActor();
                return;
            }
            if (strike || parry || pending != PendingCommand.None) Actor.SetCombatFocused(true);
            if (!Actor.HasWeaponInHand && pending == PendingCommand.None && (strike || parry))
            {
                if (Actor.TrySelectWeapon(CombatWeaponId.Crowbar))
                {
                    RecordEquipment(true);
                    pending = parry ? PendingCommand.Parry : PendingCommand.Strike;
                }
                attackRelease |= attackHeld; parryRelease |= parryHeld;
            }
            else if (!Actor.IsSwitchingWeapon && Actor.HasWeaponInHand && pending == PendingCommand.None)
            {
                Actor.SetBlock(parryHeld && !parryRelease);
                if (parry) parryRelease = true;
                if (strike && !Actor.State.IsBlocking) Actor.TryAttack();
            }
            StepActor();
            if (pending != PendingCommand.None && !Actor.IsSwitchingWeapon && Actor.HasWeaponInHand && Actor.GuardReady)
            {
                PendingCommand command = pending;
                pending = PendingCommand.None;
                if (command == PendingCommand.Parry) Actor.SetBlock(true);
                else Actor.TryAttack();
            }
            if (pending == PendingCommand.None && !Actor.IsSwitchingWeapon &&
                Actor.State.Phase == MeleePhase.Ready && !Actor.State.IsBlocking)
                Actor.SetCombatFocused(false);
        }

        private void ReadWeaponSelectionInput()
        {
            CombatWeaponId? selected = null;
            if (GameInput.WasPressed(GameInputAction.EquipPistol, GameInputContext.Gameplay)) selected = CombatWeaponId.Pistol;
            else if (GameInput.WasPressed(GameInputAction.EquipCrowbar, GameInputContext.Gameplay)) selected = CombatWeaponId.Crowbar;
            else if (GameInput.WasPressed(GameInputAction.CombatNextWeapon, GameInputContext.Gameplay))
                selected = Actor.WeaponId == CombatWeaponId.Crowbar && Actor.LoadoutSelection.Contains(CombatWeaponId.Pistol)
                    ? CombatWeaponId.Pistol : CombatWeaponId.Crowbar;
            if (!selected.HasValue || !Actor.LoadoutSelection.Contains(selected.Value)) return;
            GetComponent<PlayerVodkaBottleController>()?.CancelMedicineForHandSelection();
            RecordWeapon(selected);
            equipmentRequestPending = true;
            attackRelease = parryRelease = true;
        }

        private void UpdatePistolCommands(bool attackHeld, bool aimHeld)
        {
            Actor.SetCombatFocused(false, preservePistolAim: true);
            Actor.SetBlock(false);
            bool ready = !equipmentRequestPending && !Actor.IsSwitchingWeapon && Actor.HasWeaponInHand;
            bool aim = ready && aimHeld && !parryRelease && Actor.PistolAimBodyAvailable;
            if (cameraFollow == null && gameplayCamera != null)
                cameraFollow = gameplayCamera.GetComponent<PlayerCameraFollow>();
            if (aim && cameraFollow != null && cameraFollow.SetFreeAim(this, aimShoulder))
            {
                cameraFollow.PrepareFreeAimFrame(this);
                player.Motor.SetMovementBasis(this, cameraFollow.Camera.transform.forward);
                Actor.SetPistolAim(true, ResolvePistolAim(cameraFollow.Camera.ViewportPointToRay(new Vector3(.5f, .5f, 0f))));
            }
            else { ReleasePistolAim(); Actor.SetPistolAim(false); }
            if (!ready) { queuedReload = false; attackRelease |= attackHeld; parryRelease |= aimHeld; return; }
            if (queuedReload || GameInput.WasPressed(GameInputAction.CombatReload, GameInputContext.Gameplay))
            {
                queuedReload = Hands && Hands.HasLeft;
                if (!queuedReload) Actor.TryReloadPistol();
                return;
            }
            if (attackRelease || !GameInput.WasPressed(GameInputAction.MeleeAttack, GameInputContext.Gameplay)) return;
            if (allowPistolShots) Actor.RequestPistolShot();
            else if (choice && aim && cameraFollow && cameraFollow.FreeAimActive && Actor.Pistol.IsAiming &&
                GameSessionState.BoughtPawnshopPistol && GameInput.PistolChoiceRequested && choice.TryBegin(cameraFollow))
            {
                ReleasePistolAim();
                cameraFollow.CancelAimTransition();
                Actor.YieldPistolAim();
                attackRelease = parryRelease = true;
            }
        }

        private void OnChoiceEnded(bool stowed)
        {
            attackRelease = parryRelease = true;
            if (!stowed) return;
            RecordEquipment(false);
            equipmentRequestPending = false;
        }

        internal bool ShowPistolCrosshair => Actor && Actor.IsPistol && Actor.IsFreePistolAiming &&
            Actor.PistolMuzzle && cameraFollow && cameraFollow.FreeAimActive && !cameraFollow.PresentationSuspended &&
            !GameSessionState.BlackoutPending && !GameTimeScaleRuntime.IsPaused &&
            !PauseMenuController.IsAnyPaused && CanReadCommands;

        private void OnGUI()
        {
            if (Event.current.type != EventType.Repaint || !ShowPistolCrosshair) return;
            // Follow the posed barrel, including sway and nearby obstructions.
            Transform muzzle = Actor.PistolMuzzle;
            Vector3 hit = ResolvePistolAim(new Ray(muzzle.position, muzzle.forward), fromMuzzle: true);
            RetroUiCanvas canvas = RetroUiTheme.CalculateCanvas(Screen.width, Screen.height);
            Matrix4x4 matrix = RetroUiTheme.BeginCanvas(canvas);
            int depth = GUI.depth;
            try
            {
                GUI.depth = -50;
                CombatFirearmCrosshair.Draw(canvas, cameraFollow.Camera, Actor, hit,
                    CombatFirearmCrosshair.BaseSpread(Actor));
            }
            finally
            {
                GUI.depth = depth;
                RetroUiTheme.EndCanvas(matrix);
            }
        }

        private Vector3 ResolvePistolAim(Ray ray, bool fromMuzzle = false)
        {
            float distance = CombatProjectilePool.MaximumDistance;
            int count;
            while (true)
            {
                count = Physics.RaycastNonAlloc(ray, aimHits, distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                if (count < aimHits.Length || aimHits.Length >= 1024) break;
                aimHits = new RaycastHit[aimHits.Length * 2];
            }
            RaycastHit[] hits = count == aimHits.Length
                ? Physics.RaycastAll(ray, distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) : aimHits;
            if (!ReferenceEquals(hits, aimHits)) count = hits.Length;
            for (int i = 0; i < count; i++)
                if (CombatProjectilePool.IsWorld(hits[i].collider, Actor)) distance = Mathf.Min(distance, hits[i].distance);
            var participants = Actor.CombatParticipants;
            if (participants != null)
                foreach (CombatActor target in participants)
                {
                    if (target == Actor || !CombatActor.HasPhysicalBody(target)) continue;
                    if (!target.Hurtboxes.MayIntersectProjectile(ray.origin, ray.GetPoint(distance), 0f, out bool poseCurrent)) continue;
                    if (!poseCurrent)
                    {
                        target.Hurtboxes.Capture();
                        target.Hurtboxes.CaptureProjectileAimBounds();
                    }
                    if (target.Hurtboxes.SweepProjectile(ray.origin, ray.GetPoint(distance), 0f, ray.direction, out var hit))
                        distance *= hit.Fraction;
                }
            return ray.GetPoint(fromMuzzle ? distance :
                Mathf.Max(distance, Vector3.Dot(aimShoulder.position - ray.origin, ray.direction) + .5f));
        }

        private void ReleasePistolAim()
        {
            if (cameraFollow != null) cameraFollow.ClearFreeAim(this);
            if (player.Motor != null) player.Motor.ClearMovementBasis(this);
        }

        private void StepActor()
        {
            float seconds = Mathf.Min(Time.deltaTime, CombatTestRoot.MaximumFrameSubsteps * CombatTestRoot.SimulationStep);
            Actor.SetLocomotion(player.Motor.PlanarVelocity);
            Actor.Step(seconds);
            if (projectiles == null) return;
            var participants = Actor.CombatParticipants;
            if (participants == null) { loneParticipant[0] = Actor; participants = loneParticipant; }
            Actor.CaptureContactPose();
            projectiles.Advance(seconds, participants);
            casings.Tick(seconds);
            if (Actor.CommitPistolShot(projectiles)) casings.BeginShot(Actor);
            projectiles.ApplyContacts();
            projectiles.AdvancePresentation(seconds);
        }

        /// <summary>Consume one deliberate E request and run the existing visible stow before its original target.</summary>
        public bool TryPrepareInteraction(IInteractable target)
        {
            if (target == null || Actor == null || !equipmentVisible || !Actor.HasWeaponInHand && !Actor.IsSwitchingWeapon)
                return false;
            if (pendingInteraction != null) return true;
            pending = PendingCommand.None;
            pendingInteraction = target;
            ReleasePistolAim(); Actor.SetPistolAim(false);
            Actor.SetBlock(false); Actor.State.CancelParry();
            player.Interactor.SetOwnedInteractKeyClaim(this, true);
            player.Motor.SetOwnedMovementConstraint(this, 0f, 0f);
            return true;
        }

        private void AdvanceInteractionPreparation()
        {
            if (!GameCursor.ApplicationFocused) { CancelCommands(); return; }
            if (GameTimeScaleRuntime.IsPaused || PauseMenuController.IsAnyPaused) return;
            if (SceneTransitionService.IsTransitioning || !GameInput.CanRead(GameInputContext.Gameplay) ||
                pendingInteraction is Object targetObject && targetObject == null)
            { CancelInteractionPreparation(); return; }
            float seconds = Mathf.Min(Time.deltaTime, CombatTestRoot.MaximumFrameSubsteps * CombatTestRoot.SimulationStep);
            if (!stowing)
            {
                Actor.Step(seconds);
                if (!Actor.CanBeginStandingInspection) return;
                Actor.PrepareStandingInspection();
                stowing = Actor.BeginDoorAmbushWeaponStow(this);
                if (!stowing) { CancelInteractionPreparation(); return; }
            }
            if (!Actor.AdvanceDoorAmbushWeaponStow(this, seconds))
            { CancelInteractionPreparation(); return; }
            if (!Actor.IsDoorAmbushWeaponStowed) return;
            RecordEquipment(false);
            equipmentRequestPending = false;
            IInteractable target = pendingInteraction;
            CancelInteractionPreparation();
            if (target != null && (!(target is Object value) || value != null) && target.CanInteract(player.Interactor))
                target.Interact(player.Interactor);
        }

        private void CancelInteractionPreparation()
        {
            bool preparedStow = stowing;
            Actor?.CancelDoorAmbushWeaponStow(this);
            if (preparedStow && Actor != null && !Actor.HasWeaponInHand)
            {
                RecordEquipment(false);
                equipmentRequestPending = false;
            }
            pendingInteraction = null; stowing = false;
            player.Interactor?.SetOwnedInteractKeyClaim(this, false);
            player.Motor?.ReleaseMovementConstraint(this);
        }

        private void CancelCommands()
        {
            if (Actor) Actor.CancelLastCartridge();
            if (choice) choice.Cancel();
            queuedReload = false;
            pending = PendingCommand.None;
            attackRelease = parryRelease = true;
            Actor?.SetBlock(false); Actor?.State.CancelParry();
            Actor?.SuspendPistolInput();
            ReleasePistolAim();
            CancelInteractionPreparation();
        }

        internal void ResetForLocalRetry()
        {
            if (aimShoulder) GameSessionState.CaptureStoryPistolState(Actor);
            CancelCommands();
            projectiles?.Clear(); casings?.ResetRound();
            // ResetActor returns this acquired loadout to storage. Forget the
            // interrupted draw intent and keep the inventory marker in step.
            RecordEquipment(false);
            equipmentRequestPending = true;
        }

        private void OnEnable()
        {
            // A retained street can wake after a different scene loaded or
            // fired the same story weapon. Its shoulder and pools still exist.
            if (Actor && aimShoulder) GameSessionState.ApplyStoryPistolState(Actor);
            equipmentDirty = equipmentRequestPending = true;
            desiredWeapon = EquippedWeapon();
        }
        private void OnDisable()
        {
            // An interrupted InitializeHero still has the arena's full magazine.
            // The shoulder is bound only after restoring the story pistol.
            if (aimShoulder) GameSessionState.CaptureStoryPistolState(Actor);
            CancelCommands();
            projectiles?.Clear(); casings?.ResetRound();
            if (Actor != null) Actor.enabled = false;
        }
        private void OnDestroy()
        {
            // OnDisable already captured this actor. A dormant scene being
            // evicted must not overwrite the current scene's ammunition.
            GameSessionState.WorldItemsChanged -= OnWorldItemsChanged;
            GameSessionState.InventoryEquipmentChanged -= OnEquipmentChanged;
            CancelCommands();
        }
    }
}
