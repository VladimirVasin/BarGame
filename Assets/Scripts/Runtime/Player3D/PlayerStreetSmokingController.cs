using UnityEngine;
using UnityEngine.InputSystem;

namespace BarPromenade
{
    [DefaultExecutionOrder(350)]
    [DisallowMultipleComponent]
    public sealed partial class PlayerStreetSmokingController : MonoBehaviour
    {
        internal enum SmokingPhase { Idle, Lighting, Carrying, Drawing, Exhaling, Throwing }

        private const float LightContact = .814f;
        private const float ThrowRelease = .53f;
        private const float DrawBurnSeconds = 5f;
        private const float BurnSeconds = HomeBalconySmokingTimeline.CigaretteBurnSeconds;

        private PlayerRuntime player;
        private Player3DCharacterPresentation visual;
        private PlayerAnimatedInteractionController interaction;
        private PlayerVodkaBottleController drinks;
        private CityBusRideController busRide;
        private PlayerScarfController.MouthAccess mouthAccess;
        private CombatActor combat;
        private IInteractable pendingInteraction;
        private int generation;
        private InventoryItemId returnRight, returnLeft;
        private PlayerHandEquipmentController handsEquipment;
        private bool queued, lit, freshClick, repeatDraw, exhaled, released;
        private float elapsed, burnSeconds;

        internal SmokingPhase Phase { get; private set; }
        internal int PuffCount { get; private set; }
        internal int DiscardCount { get; private set; }
        internal bool IsLit => lit;
        internal float BurnRemaining => Mathf.Max(0f, BurnSeconds - burnSeconds);
        private bool diningOnly;
        private float missedStrike;
        internal bool CanQueue => isActiveAndEnabled && !queued && Phase == SmokingPhase.Idle &&
            (!diningOnly || visual.Quiet && visual.Quiet.ByDoor ||
                visual.DiningView && visual.DiningView.Seated && visual.DiningView.Ashtray) &&
            !OnVehicle && !SceneTransitionService.IsTransitioning &&
            (!interaction.IsActive || interaction.CanUseStationarySeat) && !Incapacitated && (!WeaponSelected || handsEquipment) &&
            GameSessionState.CigarettesInCurrentPack > 0 && GameSessionState.HasInventoryItem(InventoryItemId.Lighter);

        private bool Incapacitated => player.Ragdoll != null && player.Ragdoll.IsActive ||
            combat != null && (combat.State.IsDefeated || combat.IsKnockedDown || combat.IsRagdollActive ||
                combat.IsRestrained || !combat.BodyDamage.CanUseRightHand || !combat.BodyDamage.CanUseLeftHand);
        private bool WeaponSelected => combat != null && (combat.HasWeaponInHand || combat.IsSwitchingWeapon) ||
            GameSessionState.IsInventoryItemEquipped(InventoryItemId.CombatCrowbar) ||
            GameSessionState.IsInventoryItemEquipped(InventoryItemId.CombatPistol);
        private bool OnVehicle => GameSessionState.IsRidingAVehicle ||
            busRide != null && busRide.State != CityBusRideState.Outside;
        private bool CanPresent => (interaction.AllowsHandEquipment ||
            player.Motor.InputEnabled && player.Interactor.InputEnabled && !interaction.IsActive) &&
            !Incapacitated && !OnVehicle && !DebugFreeCamera.BlocksWorldInput;
        private bool CanRead => player.Interactor.InputEnabled &&
            (!interaction.IsActive || interaction.CanUseStationarySeat) &&
            GameCursor.ApplicationFocused && GameCursor.GameplayMouseInputAllowed && GameInput.CanRead(GameInputContext.Gameplay);
        private bool Paused => GameTimeScaleRuntime.IsPaused || PauseMenuController.IsAnyPaused || InventoryController.IsAnyOpen;

        internal static void Install(PlayerRuntime runtime, PlayerAnimatedInteractionController interaction)
        {
            if (runtime.GameObject.scene.name is not (SceneIds.City or SceneIds.CityRidge or SceneIds.MountainRoad or SceneIds.AlpineVillage or SceneIds.HomeInterior) ||
                runtime.Visual is not Player3DCharacterPresentation presentation) return;
            var owner = runtime.GameObject.AddComponent<PlayerStreetSmokingController>();
            owner.diningOnly = runtime.GameObject.scene.name == SceneIds.HomeInterior;
            owner.player = runtime;
            owner.visual = presentation;
            owner.interaction = interaction;
            owner.drinks = runtime.GameObject.GetComponent<PlayerVodkaBottleController>();
            owner.generation = GameSessionState.SessionGeneration;
            owner.handsEquipment = runtime.GameObject.GetComponent<PlayerHandEquipmentController>();
        }

        internal static bool IsHandOccupied(GameObject actor) => actor != null &&
            actor.TryGetComponent(out PlayerStreetSmokingController controller) && controller.isActiveAndEnabled &&
            controller.Phase != SmokingPhase.Idle;

        internal void BindBusRide(CityBusRideController ride) => busRide = ride;

        internal bool TryQueue()
        {
            combat ??= GetComponent<CombatActor>();
            if (!CanQueue) return false;
            returnLeft = GameSessionState.LeftHandItem;
            returnRight = GameSessionState.RightHandItem;
            if (returnLeft != InventoryItemId.None) GameSessionState.TrySetInventoryItemEquipped(returnLeft, false);
            if (returnRight != InventoryItemId.None) GameSessionState.TrySetInventoryItemEquipped(returnRight, false);
            drinks?.CancelMedicineForHandSelection();
            queued = true;
            return true;
        }

        internal bool TryPrepareInteraction(IInteractable target)
        {
            if (queued) Finish();
            if (Phase == SmokingPhase.Idle) return false;
            if (!diningOnly && Phase != SmokingPhase.Throwing && target is IHandEquipmentSeat { AllowsHandEquipment: true } &&
                target is not CityBusRideController) return false;
            if (!lit && Phase == SmokingPhase.Lighting)
            {
                Finish();
                return false;
            }

            pendingInteraction = target;
            player.Interactor.SetOwnedInteractKeyClaim(this, true);
            BeginDiscard();
            return true;
        }

        // Sample before the hero adds balance. Only the hand and prop contacts
        // follow the final mouth and shoulder positions in LateUpdate.
        private void Update()
        {
            if (generation != GameSessionState.SessionGeneration || SceneTransitionService.IsTransitioning)
            {
                Finish();
                ClearButts();
                generation = GameSessionState.SessionGeneration;
                return;
            }

            bool paused = Paused || !GameCursor.ApplicationFocused;
            TickButts(paused ? 0f : Time.deltaTime);
            if (Phase == SmokingPhase.Idle)
            {
                if (!queued || paused || !CanRead) return;
                if (GameSessionState.RightHandItem != InventoryItemId.None) { Finish(); return; }
                if (drinks != null && drinks.OccupiesHand || handsEquipment && handsEquipment.HasLeft ||
                    combat && (combat.HasWeaponInHand || combat.IsSwitchingWeapon)) return;
                queued = false;
                if (!CanPresent || WeaponSelected || !interaction.CanUseStationarySeat && !player.Motor.IsGrounded || !Prepare())
                { Finish(); return; }
                mouthAccess = PlayerScarfController.RequireMouthAccess(player, this);
                StartPhase(SmokingPhase.Lighting);
            }

            if (!paused && !CanPresent)
            {
                Finish();
                return;
            }

            paused |= visual.FightingFall || visual.HandWithdrawal > 0f;
            bool held = Mouse.current != null && Mouse.current.leftButton.isPressed;
            bool canRead = !paused && CanRead;
            if (!canRead) { freshClick = true; repeatDraw = false; }
            else if (!held) { freshClick = false; repeatDraw = false; }

            float step = paused ? 0f : Time.deltaTime;
            if (!paused && (WeaponSelected || GameSessionState.EquippedDrinkItem != InventoryItemId.None ||
                drinks != null && drinks.HasPendingMedicineUse))
            {
                RequestContextualDiscard();
                if (Phase == SmokingPhase.Idle) return;
            }

            if (lit) burnSeconds += step;
            if (!paused && Phase == SmokingPhase.Carrying)
            {
                if (burnSeconds >= BurnSeconds) BeginDiscard();
                else if (canRead && !freshClick && Mouse.current != null &&
                    (Mouse.current.leftButton.wasPressedThisFrame || held && repeatDraw))
                {
                    repeatDraw = held;
                    if (!StartDraw()) { Finish(); return; }
                }
            }

            if (!paused && elapsed >= PhaseDuration && Phase != SmokingPhase.Carrying)
            {
                if (!AdvancePhase()) return;
            }

            if (Phase == SmokingPhase.Lighting && mouthAccess != null && !mouthAccess.IsReady) step = 0f;
            float duration = PhaseDuration;
            float next = Mathf.Min(1f, (elapsed + step) / duration);
            float previous = elapsed / duration;
            if (Phase == SmokingPhase.Lighting)
                next = StopAt(previous, next, .142f, .358f, .714f, LightContact);
            if (Phase == SmokingPhase.Exhaling)
                next = StopAt(previous, next, .16f);
            if (Phase == SmokingPhase.Throwing)
                next = StopAt(previous, next, ThrowRelease);
            elapsed = next >= 1f ? duration : next * duration;
            if (!SamplePose(next, !paused)) Finish();
        }

        private void LateUpdate()
        {
            if (Phase == SmokingPhase.Idle) return;
            if (!visual.OwnsEquipmentPose(this) || !Present()) Finish();
            else visual.RefreshFallContacts();
        }

        private float PhaseDuration => Phase switch
        {
            SmokingPhase.Lighting => 3.7f,
            SmokingPhase.Drawing => 4f,
            SmokingPhase.Exhaling => .85f,
            SmokingPhase.Throwing => discardTray ? 1.08f : .52f,
            _ => 1f
        };

        private static float StopAt(float previous, float next, float first,
            float second = 1f, float third = 1f, float fourth = 1f)
        {
            const float epsilon = .00001f;
            if (previous + epsilon < first) return Mathf.Min(first, next);
            if (previous + epsilon < second) return Mathf.Min(second, next);
            if (previous + epsilon < third) return Mathf.Min(third, next);
            if (previous + epsilon < fourth) return Mathf.Min(fourth, next);
            return next;
        }

        private void StartPhase(SmokingPhase phase)
        {
            Phase = phase;
            if (phase == SmokingPhase.Lighting)
                missedStrike = visual.Quiet ? visual.Quiet.TakeMiss() : 0f;
            elapsed = 0f;
        }

        private bool AdvancePhase()
        {
            switch (Phase)
            {
                case SmokingPhase.Lighting:
                    if (!lit) { Finish(); return false; }
                    if (ownsLeftGrip) hands.ReleaseGrip(this, true);
                    ownsLeftGrip = false;
                    if (!AcquireClip(HomeBalconySmokingInteraction.DeepDrawClip)) { Finish(); return false; }
                    StartPhase(SmokingPhase.Exhaling);
                    break;
                case SmokingPhase.Drawing:
                    burnSeconds += DrawBurnSeconds;
                    StartPhase(SmokingPhase.Exhaling);
                    break;
                case SmokingPhase.Exhaling:
                    if (burnSeconds >= BurnSeconds) BeginDiscard();
                    else StartPhase(SmokingPhase.Carrying);
                    break;
                case SmokingPhase.Throwing:
                    IInteractable target = pendingInteraction;
                    Finish();
                    if (target is not null && (target is not Object obj || obj != null))
                        player.Interactor.ResumeAfterSmoking(target);
                    return false;
            }
            return true;
        }

        private void BeginDiscard()
        {
            if (Phase == SmokingPhase.Throwing) return;
            CaptureThrowStart();
            repeatDraw = false;
            StartPhase(SmokingPhase.Throwing);
        }

        internal void RequestContextualDiscard()
        {
            if (Phase == SmokingPhase.Idle) return;
            if (!lit && Phase == SmokingPhase.Lighting) Finish();
            else BeginDiscard();
        }

        private void Finish()
        {
            discardTray = null;
            queued = false;
            lit = repeatDraw = exhaled = released = false;
            freshClick = true;
            burnSeconds = 0f;
            if (generation == GameSessionState.SessionGeneration && GameSessionState.RightHandItem == InventoryItemId.None &&
                !SceneTransitionService.IsTransitioning && !Incapacitated && !GameSessionState.BlackoutPending)
            {
                if (returnLeft != InventoryItemId.None) GameSessionState.TrySetInventoryItemEquipped(returnLeft, true);
                if (returnRight != InventoryItemId.None) GameSessionState.TrySetInventoryItemEquipped(returnRight, true);
            }
            returnLeft = returnRight = InventoryItemId.None;
            if (Phase == SmokingPhase.Idle) return;
            StartPhase(SmokingPhase.Idle);
            mouthAccess?.Dispose();
            mouthAccess = null;
            ReleasePose();
            pendingInteraction = null;
            player.Interactor.SetOwnedInteractKeyClaim(this, false);
        }

        private void OnDisable()
        {
            Finish();
            exhale?.StopAndClear();
            ClearButts();
        }

        private void OnDestroy()
        {
            if (pack != null) Destroy(pack);
            if (lighter != null) Destroy(lighter);
            if (exhale != null) Destroy(exhale);
        }
    }
}
