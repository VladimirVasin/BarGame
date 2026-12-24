using System;
using UnityEngine;

namespace BarPromenade
{
    [DefaultExecutionOrder(-850)]
    [DisallowMultipleComponent]
    public sealed class InventoryController : MonoBehaviour
    {
        public const int GridColumns = 5;

        private static InventoryController activeController;
        private PlayerAnimatedInteractionController seatedInteraction;

        private readonly BarMinigameModalLock modalLock =
            new BarMinigameModalLock();
        private readonly InventoryMenuModel model =
            new InventoryMenuModel();

        private PlayerRuntime player;
        private PlayerVodkaBottleController drinkController;
        private PlayerStreetSmokingController smoking;
        private PlayerPieEatingController pieEating;
        private CombatActor healthActor;
        private PlayerCameraFollow cameraFollow;
        private IntoxicationHudView intoxicationHud;
        private Func<bool> additionalCanOpen;
        private IDisposable timePause;
        private int inputUnlockFrame;
        private bool ownsTimeState;

        public static bool IsAnyOpen =>
            activeController != null && activeController.IsOpen;
        public bool IsInitialized { get; private set; }
        public bool IsOpen { get; private set; }
        public bool IsExamining => model.IsExamining;
        public int SelectedItemIndex => model.SelectedItemIndex;
        public InventoryView View { get; private set; }
        public string UseFeedbackMessage { get; private set; } =
            string.Empty;
        public bool UseFeedbackSucceeded { get; private set; }
        public bool HasCombatHealth => healthActor != null;
        private MeleeCombatant Vitals => HasCombatHealth ? healthActor.State : GameSessionState.StreetVitals;
        public float Health => Vitals.Health;
        public float MaximumHealth => Vitals.Settings.MaxHealth;

        public bool HasSelection =>
            SelectedItemIndex >= 0 &&
            SelectedItemIndex < GameSessionState.InventoryItems.Count;

        public InventoryItemStack SelectedStack =>
            HasSelection
                ? GameSessionState.InventoryItems[SelectedItemIndex]
                : default;

        public InventoryItemDefinition SelectedDefinition =>
            HasSelection
                ? InventoryItemCatalog.Get(SelectedStack.ItemId)
                : default;

        public InventoryItemUseResult SelectedUseEvaluation =>
            HasSelection
                ? GameSessionState.EvaluateInventoryItemUse(
                    SelectedStack.ItemId)
                : default;

        public bool SelectedIsEquippable =>
            HasSelection && SelectedDefinition.IsEquippable;

        public bool SelectedIsEquipped =>
            HasSelection && GameSessionState.IsInventoryItemEquipped(
                SelectedStack.ItemId);

        internal bool ShowsSelectedStatus => SelectedIsEquippable || SelectedStack.ItemId == InventoryItemId.CigarettePack;

        internal bool CanSwapSelected => HasSelection && SelectedStack.ItemId == GameSessionState.LeftHandItem;
        internal bool SwapSelected()
        {
            if (!IsOpen || IsExamining || !CanSwapSelected || !GameSessionState.SwapHands()) return false;
            ClearUseFeedback();
            View.RefreshPreview();
            RetroAudio.Play(RetroSfxId.UiConfirm);
            return true;
        }

        public string SelectedEquipmentStatusLabel
        {
            get
            {
                if (!HasSelection || !CanSwapSelected && SelectedStack.ItemId != GameSessionState.RightHandItem)
                    return EquipmentStatus;
                string hand = LocalizationService.Get(CanSwapSelected ? "inventory.hand.left" : "inventory.hand.right");
                return DrinkContainerCatalog.IsDrink(SelectedStack.ItemId) ? hand + " · " + EquipmentStatus : hand;
            }
        }

        private string EquipmentStatus => SelectedStack.ItemId == InventoryItemId.CigarettePack
            ? string.Format(LocalizationService.Get("inventory.cigarette_pack.remaining"), GameSessionState.CigarettesInCurrentPack,
                InventoryState.CigarettesPerPack)
            : DrinkContainerCatalog.IsDrink(SelectedStack.ItemId)
            ? string.Format(LocalizationService.Get("inventory.bottle.remaining"), GameSessionState.DrinkPreviewRemainingMl(SelectedStack.ItemId))
            : SelectedIsEquippable
                ? LocalizationService.Get(SelectedIsEquipped ? "inventory.equipment.used" : "inventory.equipment.unused")
                : string.Empty;

        public bool HasSelectedUseAction =>
            HasSelection &&
            !HidesUnannouncedQuestFood &&
            (SelectedStack.ItemId is InventoryItemId.LastCartridge or InventoryItemId.CigarettePack || SelectedIsEquippable || InventoryConsumableCatalog.TryGet(
                SelectedStack.ItemId, out _));

        private bool HidesUnannouncedQuestFood =>
            SelectedStack.ItemId == InventoryItemId.OpenStewCan &&
            GameSessionState.GetQuestStatus(QuestId.FeedTheCat) ==
                QuestStatus.NotStarted;

        public bool CanUseSelected =>
            HasSelectedUseAction &&
            (SelectedStack.ItemId == InventoryItemId.LastCartridge ? healthActor && healthActor.CanLoadLastCartridge :
                SelectedStack.ItemId == InventoryItemId.CigarettePack ? smoking != null && smoking.CanQueue :
                DrinkContainerCatalog.IsLastSip(SelectedStack.ItemId)
                ? drinkController != null && drinkController.CanQueueLastSip(SelectedStack.ItemId)
                : SelectedStack.ItemId == InventoryItemId.HawthornTincture
                ? drinkController != null && drinkController.CanQueueMedicineUse
                : SelectedIsEquippable || SelectedUseEvaluation.Succeeded);

        public string SelectedUseActionLabel
        {
            get
            {
                if (SelectedStack.ItemId == InventoryItemId.LastCartridge)
                    return LocalizationService.Get("inventory.action.load_cartridge");
                if (SelectedStack.ItemId == InventoryItemId.CigarettePack)
                    return LocalizationService.Get("inventory.action.cigarette_pack.light");
                if (HasSelection && SelectedStack.ItemId == InventoryItemId.HawthornTincture)
                    return LocalizationService.Get("inventory.action.use");
                if (HasSelection && DrinkContainerCatalog.IsLastSip(SelectedStack.ItemId))
                    return LocalizationService.Get("inventory.action.bottle.finish");
                if (SelectedIsEquippable)
                {
                    if (DrinkContainerCatalog.IsDrink(SelectedStack.ItemId))
                        return LocalizationService.Get(SelectedIsEquipped
                            ? "inventory.action.bottle.stow" : "inventory.action.bottle.draw");
                    if (SelectedStack.ItemId is InventoryItemId.CombatCrowbar or InventoryItemId.CombatPistol)
                        return LocalizationService.Get(SelectedIsEquipped
                            ? "inventory.action.weapon.stow"
                            : "inventory.action.weapon.draw");
                    return LocalizationService.Get(SelectedIsEquipped
                        ? "inventory.action.unequip"
                        : "inventory.action.equip");
                }

                if (!HasSelectedUseAction ||
                    !InventoryConsumableCatalog.TryGet(
                        SelectedStack.ItemId,
                        out _))
                {
                    return string.Empty;
                }

                InventoryItemUseResult evaluation =
                    SelectedUseEvaluation;
                if (evaluation.Kind == InventoryConsumableKind.Food && evaluation.ActualHungerRelief == 0)
                {
                    return LocalizationService.Get("inventory.action.eat.plain");
                }

                if (evaluation.Kind == InventoryConsumableKind.Alcohol)
                {
                    return string.Format(
                        LocalizationService.Get(
                            "inventory.action.drink"),
                        evaluation.ActualStressRelief);
                }

                return string.Format(
                    LocalizationService.Get("inventory.action.eat"),
                    evaluation.ActualHungerRelief);
            }
        }

        [RuntimeInitializeOnLoadMethod(
            RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            activeController = null;
        }

        public void Initialize(
            PlayerRuntime playerRuntime,
            PlayerCameraFollow follow,
            IntoxicationHudView hud,
            Func<bool> canOpen = null)
        {
            if (playerRuntime.GameObject == null ||
                playerRuntime.Interactor == null)
            {
                throw new ArgumentException(
                    "The inventory requires an initialized player.",
                    nameof(playerRuntime));
            }

            if (IsInitialized)
            {
                throw new InvalidOperationException(
                    "The inventory is already initialized.");
            }

            player = playerRuntime;
            drinkController = playerRuntime.GameObject.GetComponent<PlayerVodkaBottleController>();
            smoking = playerRuntime.GameObject.GetComponent<PlayerStreetSmokingController>();
            pieEating = playerRuntime.GameObject.GetComponent<PlayerPieEatingController>();
            healthActor = playerRuntime.GameObject.GetComponent<CombatActor>();
            seatedInteraction = playerRuntime.GameObject.GetComponent<PlayerAnimatedInteractionController>();
            cameraFollow = follow;
            intoxicationHud = hud;
            additionalCanOpen = canOpen;
            View = GetComponent<InventoryView>();
            if (View == null)
            {
                View = gameObject.AddComponent<InventoryView>();
            }

            View.Initialize(this);
            IsInitialized = true;
        }

        public bool Open()
        {
            if (!CanOpen() ||
                !modalLock.TryCaptureAndDisable(
                    player.Interactor,
                    cameraFollow,
                    intoxicationHud))
            {
                return false;
            }

            timePause = GameTimeScaleRuntime.AcquirePause();
            drinkController?.CancelQueuedLastSip();
            ownsTimeState = true;
            activeController = this;
            if (healthActor == null) healthActor = player.GameObject.GetComponent<CombatActor>();
            model.Open(GameSessionState.InventoryItems.Count);
            View.RevealSelectedRow();
            ClearUseFeedback();
            inputUnlockFrame = Time.frameCount + 1;
            IsOpen = true;
            View.RefreshPreview();
            RetroAudio.Play(RetroSfxId.InventoryOpen);
            GameLog.Info(
                "inventory",
                "opened",
                GameLog.Field("scene", gameObject.scene.name),
                GameLog.Field(
                    "item_stack_count",
                    GameSessionState.InventoryItems.Count));
            return true;
        }

        public bool Close()
        {
            return Close("user", true);
        }

        public bool SelectItem(int index)
        {
            if (!IsOpen || index == SelectedItemIndex ||
                !model.SelectItem(
                    index,
                    GameSessionState.InventoryItems.Count))
            {
                return false;
            }

            RetroAudio.Play(RetroSfxId.UiMove);
            ClearUseFeedback();
            View.RevealSelectedRow();
            View.RefreshPreview();
            return true;
        }

        public bool MoveSelection(int delta)
        {
            if (!IsOpen || IsExamining ||
                !model.MoveSelection(
                    delta,
                    GameSessionState.InventoryItems.Count))
            {
                return false;
            }

            RetroAudio.Play(RetroSfxId.UiMove);
            ClearUseFeedback();
            View.RevealSelectedRow();
            View.RefreshPreview();
            return true;
        }

        public bool ExamineSelected()
        {
            if (!IsOpen ||
                !model.BeginExamine(
                    GameSessionState.InventoryItems.Count))
            {
                return false;
            }

            RetroAudio.Play(RetroSfxId.UiConfirm);
            ClearUseFeedback();
            return true;
        }

        public bool UseSelected()
        {
            if (!IsOpen || IsExamining || !HasSelectedUseAction)
            {
                return false;
            }

            InventoryItemId itemId = SelectedStack.ItemId;
            if (itemId == InventoryItemId.LastCartridge)
            {
                bool queued = healthActor && healthActor.QueueLastCartridge(player, cameraFollow);
                if (queued) Close("user", false);
                RetroAudio.Play(queued ? RetroSfxId.UiConfirm : RetroSfxId.UiCancel);
                return queued;
            }
            if (itemId == InventoryItemId.CigarettePack)
            {
                bool queued = smoking != null && smoking.TryQueue();
                if (queued) Close("user", false);
                RetroAudio.Play(queued ? RetroSfxId.UiConfirm : RetroSfxId.UiCancel);
                return queued;
            }
            if (itemId == InventoryItemId.PotatoPirozhok)
            {
                bool prepared = pieEating != null && pieEating.TryPrepare(cameraFollow);
                Close("user", false);
                bool accepted = prepared && pieEating.BeginPrepared() ||
                    PlayerPieEatingController.EatWithoutAnimation(player.GameObject.transform);
                RetroAudio.Play(accepted ? RetroSfxId.UiConfirm : RetroSfxId.UiCancel);
                return accepted;
            }
            bool lastSip = DrinkContainerCatalog.IsLastSip(itemId);
            if (lastSip || itemId == InventoryItemId.HawthornTincture)
            {
                bool queued = drinkController != null && (lastSip
                    ? drinkController.TryQueueLastSip(itemId) : drinkController.TryQueueMedicineUse(this));
                ClearUseFeedback();
                UseFeedbackSucceeded = queued;
                RetroAudio.Play(queued ? RetroSfxId.UiConfirm : RetroSfxId.UiCancel);
                if (queued) Close("user", false);
                else View.RefreshPreview();
                return queued;
            }
            if (SelectedIsEquippable)
            {
                drinkController?.CancelMedicineForHandSelection();
                bool equipped = !SelectedIsEquipped;
                bool succeeded = GameSessionState.TrySetInventoryItemEquipped(
                    itemId, equipped);
                ClearUseFeedback();
                UseFeedbackSucceeded = succeeded;
                View.RefreshPreview();
                RetroAudio.Play(!succeeded ? RetroSfxId.UiCancel :
                    itemId == InventoryItemId.ChestFlashlight ? RetroSfxId.LampClick : RetroSfxId.UiConfirm);
                return succeeded;
            }

            InventoryItemUseResult result =
                GameSessionState.TryConsumeInventoryItem(itemId);
            SetUseFeedback(result);
            if (!result.Succeeded)
            {
                RetroAudio.Play(RetroSfxId.UiCancel);
                return false;
            }

            model.Open(GameSessionState.InventoryItems.Count);
            View.RevealSelectedRow();
            View.RefreshPreview();
            if (result.Kind == InventoryConsumableKind.Food)
            {
                if (itemId == InventoryItemId.ClosedStewCan) RetroAudio.Play(RetroSfxId.TinPeel);
                if (itemId == InventoryItemId.InstantNoodles) RetroAudio.Play(RetroSfxId.FoodWrap);
                RetroAudio.Play(RetroSfxId.EatBite);
            }
            else RetroAudio.Play(RetroSfxId.UiConfirm);
            return true;
        }

        public bool Cancel()
        {
            if (!IsOpen)
            {
                return false;
            }

            if (model.CancelExamine())
            {
                RetroAudio.Play(RetroSfxId.UiCancel);
                return true;
            }

            return Close();
        }

        private bool CanOpen()
        {
            return IsInitialized &&
                   isActiveAndEnabled &&
                   !IsOpen &&
                   !ownsTimeState &&
                   activeController == null &&
                   !BarMinigameModalLock.IsAnyLocked &&
                   !SceneTransitionService.IsTransitioning &&
                   player.Motor != null &&
                   (player.Motor.InputEnabled || seatedInteraction != null && seatedInteraction.AllowsHandEquipment &&
                    seatedInteraction.Phase == PlayerAnimatedInteractionPhase.Looping && !seatedInteraction.IsNestedLoopActionActive) &&
                   player.Interactor.InputEnabled &&
                   (additionalCanOpen == null || additionalCanOpen());
        }

        private void Update()
        {
            if (!IsOpen)
            {
                if (WasInventoryTogglePressed())
                {
                    Open();
                }

                return;
            }

            if (SceneTransitionService.IsTransitioning)
            {
                Close("transition", false);
                return;
            }

            if (Time.frameCount <= inputUnlockFrame)
            {
                return;
            }

            if (WasInventoryTogglePressed())
            {
                Close();
                return;
            }

            if (WasCancelPressed())
            {
                Cancel();
                return;
            }

            if (IsExamining)
            {
                if (WasConfirmPressed())
                {
                    Cancel();
                }

                return;
            }

            if (GameInput.SwapHandsPressed && GameSessionState.LeftHandItem != InventoryItemId.None)
            {
                GameSessionState.SwapHands();
                View.RefreshPreview();
                return;
            }

            int delta = ReadSelectionDelta();
            if (delta != 0)
            {
                MoveSelection(delta);
            }

            if (WasUsePressed())
            {
                UseSelected();
                return;
            }

            if (WasConfirmPressed())
            {
                ExamineSelected();
            }
        }

        private bool Close(string reason, bool playSound)
        {
            if (!IsOpen && !ownsTimeState)
            {
                return false;
            }

            if (ownsTimeState)
            {
                timePause?.Dispose();
                timePause = null;
                ownsTimeState = false;
            }

            modalLock.Restore();
            IsOpen = false;
            model.CancelExamine();
            ClearUseFeedback();
            View?.HidePreview();
            if (activeController == this)
            {
                activeController = null;
            }
            if (reason == "user") drinkController?.ReleaseQueuedMedicineUse(this);
            else drinkController?.CancelMedicineUse(this);

            if (playSound)
            {
                RetroAudio.Play(RetroSfxId.UiCancel);
            }

            GameLog.Info(
                "inventory",
                "closed",
                GameLog.Field("reason", reason));
            return true;
        }

        private void OnDisable()
        {
            Close("disabled", false);
        }

        private void OnDestroy()
        {
            Close("destroyed", false);
        }

        private static bool WasInventoryTogglePressed()
        {
            return GameInput.WasPressed(GameInputAction.Inventory);
        }

        private static bool WasCancelPressed()
        {
            return GameInput.WasPressed(GameInputAction.Cancel);
        }

        private static bool WasConfirmPressed()
        {
            return GameInput.WasPressed(GameInputAction.Confirm);
        }

        private static bool WasUsePressed()
        {
            return GameInput.WasPressed(GameInputAction.UseItem);
        }

        private void SetUseFeedback(InventoryItemUseResult result)
        {
            UseFeedbackSucceeded = result.Succeeded;
            if (result.Succeeded)
            {
                if (result.Kind == InventoryConsumableKind.Alcohol)
                {
                    UseFeedbackMessage = string.Format(
                        LocalizationService.Get(
                            "inventory.use.success.alcohol"),
                        result.ActualStressRelief,
                        result.ActualIntoxicationGain);
                    return;
                }

                UseFeedbackMessage = string.Format(
                    LocalizationService.Get(
                        "inventory.use.success.food"),
                    result.ActualHungerRelief);
                return;
            }

            string localizationKey;
            switch (result.Status)
            {
                case InventoryItemUseStatus.NotConsumable:
                    localizationKey =
                        "inventory.use.failure.not_consumable";
                    break;
                case InventoryItemUseStatus.MissingItem:
                    localizationKey =
                        "inventory.use.failure.missing_item";
                    break;
                case InventoryItemUseStatus.NoEffect:
                    localizationKey =
                        "inventory.use.failure.no_effect";
                    break;
                case InventoryItemUseStatus.MaximumIntoxication:
                    localizationKey =
                        "inventory.use.failure.maximum_intoxication";
                    break;
                case InventoryItemUseStatus.ReservedForQuest:
                    localizationKey =
                        "inventory.use.failure.reserved_for_quest";
                    break;
                case InventoryItemUseStatus.RequiresEquipment:
                    localizationKey = "inventory.use.failure.equip_bottle";
                    break;
                default:
                    localizationKey = "inventory.use.failure.generic";
                    break;
            }

            UseFeedbackMessage = LocalizationService.Get(localizationKey);
        }

        private void ClearUseFeedback()
        {
            UseFeedbackMessage = string.Empty;
            UseFeedbackSucceeded = false;
        }

        private static int ReadSelectionDelta()
        {
            return GameInput.ReadGridSelectionDelta(GridColumns);
        }
    }
}
