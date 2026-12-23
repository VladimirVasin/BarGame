using System;
using UnityEngine;

namespace BarPromenade
{
    public enum PawnshopTradeBranch { None, Buy, Sell }

    /// <summary>Owns the pawnshop counter and its purchase and sale menus.</summary>
    [DefaultExecutionOrder(-830)]
    [DisallowMultipleComponent]
    public sealed partial class PawnshopTradeController : MonoBehaviour, IInteractable
    {
        private readonly BarMinigameModalLock modalLock = new BarMinigameModalLock();
        private PlayerRuntime player;
        private PlayerCameraFollow follow;
        private IntoxicationHudView hud;
        private GUIStyle titleStyle, textStyle, optionStyle, selectedStyle;
        private WorldItemFoundScreen purchaseScreen;
        private Transform purchaseModel;
        private IDisposable purchaseVisibility;
        private int selectedPurchase;
        private string purchaseFeedback = string.Empty;
        private static int PurchaseCount => GameSessionState.PawnshopPurchaseOffers.Count;
        private int inputUnlockFrame, selectedOption;
        private bool initialized;
        private PawnshopArgument argument;
        internal bool CanAskAboutAmmunition => clerk && GameSessionState.IsQuestActive(QuestId.FindAmmunition);
        internal DialogueSessionController Conversation => argument ? argument.Session : null;
        private int OptionCount => CanAskAboutAmmunition ? 4 : 3;

        internal void PrepareConversation()
        {
            if (argument || !CanAskAboutAmmunition) return;
            argument = gameObject.AddComponent<PawnshopArgument>();
            argument.Initialize(player, clerk);
        }

        public string PromptKey => "pawnshop.trade.prompt";
        public Vector3 InteractionPosition => transform.position + Vector3.up * 1.05f;
        public bool IsOpen { get; private set; }
        public PawnshopTradeBranch SelectedBranch { get; private set; }
        public string FeedbackKey => SelectedBranch == PawnshopTradeBranch.Buy ? purchaseFeedback :
            SelectedBranch == PawnshopTradeBranch.Sell ? "pawnshop.trade.empty_sell" : "pawnshop.trade.select";

        public void Initialize(PlayerRuntime runtime, PlayerCameraFollow cameraFollow, IntoxicationHudView intoxicationHud)
        {
            if (runtime.GameObject == null || runtime.Interactor == null) throw new ArgumentException("Pawnshop service needs the live hero.");
            player = runtime; follow = cameraFollow; hud = intoxicationHud; initialized = true;
        }

        public bool CanInteract(PlayerInteractor interactor) => initialized && isActiveAndEnabled && !IsOpen &&
            interactor != null && interactor == player.Interactor && interactor.InputEnabled &&
            !interactor.InteractKeyClaimed && !SceneTransitionService.IsTransitioning &&
            !GameTimeScaleRuntime.IsPaused && !BarMinigameModalLock.IsAnyLocked && !CounterMenuInput.IsBlockedByOtherUi();

        public void Interact(PlayerInteractor interactor) => Open(interactor);

        public bool Open(PlayerInteractor interactor)
        {
            if (!CanInteract(interactor) || !modalLock.TryCaptureAndDisable(interactor, follow, hud)) return false;
            PrepareConversation();
            IsOpen = true; SelectedBranch = PawnshopTradeBranch.None; selectedOption = 0;
            inputUnlockFrame = Time.frameCount + 1;
            return true;
        }

        public bool SelectBuy()
        {
            if (!Select(PawnshopTradeBranch.Buy, 0)) return false;
            selectedPurchase = 0;
            purchaseFeedback = string.Empty;
            return true;
        }

        private void ActivatePurchaseRow(int index)
        {
            if (index == PurchaseCount)
            {
                Select(PawnshopTradeBranch.None, 0);
                return;
            }

            selectedPurchase = index;
            var offer = GameSessionState.PawnshopPurchaseOffers[index];
            purchaseFeedback = GameSessionState.PawnshopPurchaseBlocker(offer) ?? string.Empty;
            if (purchaseFeedback.Length != 0) return;

            var screen = WorldItemFoundScreen.For(player.Interactor);
            if (!screen || !counterFrame || !screen.IsInitialized || screen.IsPresenting)
            {
                purchaseFeedback = "pawnshop.trade.unavailable_buy";
                return;
            }
            try
            {
                purchaseModel = InventoryItemModelFactory.BuildPreviewModel(offer.Item, transform);
                purchaseModel.position = counterFrame.TransformPoint(PawnshopInteriorLayoutPlan.SaleTrayEntry);
                purchaseVisibility = player.PresentationVisibility?.AcquireHidden(this, PlayerPresentationVisibilityScope.Renderers);
                string buyLabel = string.Format(LocalizationService.Get("pawnshop.trade.buy_price"), offer.Price);
                purchaseScreen = screen;
                if (screen.TryPresentPurchaseOfferWithin(modalLock, player.Interactor, offer.Item, purchaseModel,
                    buyLabel, SupermarketShelfShopController.ReceivedFeedbackKey, "pawnshop.trade.unavailable_buy",
                    () => GameSessionState.TryBuyPawnshopItem(offer), FinishPurchase)) return;
                ReleasePurchase();
                purchaseFeedback = "pawnshop.trade.unavailable_buy";
            }
            catch
            {
                Close();
                throw;
            }
        }

        private void FinishPurchase(bool purchased)
        {
            purchaseScreen = null;
            ReleasePurchase();
            // Remove the previous gesture before the normal hero rig samples.
            if (argument) argument.Unpose();
            if (!IsOpen) return;
            purchaseFeedback = purchased ? "pawnshop.trade.sold_out" : string.Empty;
            inputUnlockFrame = Time.frameCount + 1;
        }

        private void ReleasePurchase()
        {
            var screen = purchaseScreen;
            purchaseScreen = null;
            if (screen && screen.IsPresenting) screen.Abandon();
            purchaseVisibility?.Dispose();
            purchaseVisibility = null;
            if (!purchaseModel) return;
            purchaseModel.gameObject.SetActive(false);
            Destroy(purchaseModel.gameObject);
            purchaseModel = null;
        }

        public bool SelectSell()
        {
            if (!Select(PawnshopTradeBranch.Sell, 1)) return false;
            selectedFind = 0;
            RefreshSellable();
            return true;
        }

        private bool Select(PawnshopTradeBranch branch, int option)
        {
            if (!IsOpen || purchaseScreen || saleScreen || IsHandingOver) return false;
            SelectedBranch = branch; selectedOption = option;
            return true;
        }

        public bool Close()
        {
            if (!IsOpen && !modalLock.IsLocked) return false;
            IsOpen = false; SelectedBranch = PawnshopTradeBranch.None;
            ReleasePurchase();
            ReleaseSale();
            modalLock.Restore();
            return true;
        }

        private void Update()
        {
            // Advance guided steps before the hero samples gait. The argument's
            // LateUpdate still runs after the rig and dialogue camera.
            if (argument && argument.isActiveAndEnabled) argument.AdvanceAftermath();
            if (!IsOpen) return;
            if (player.GameObject == null || SceneTransitionService.IsTransitioning || GameTimeScaleRuntime.IsPaused)
            { Close(); return; }
            if (purchaseScreen || saleScreen || Time.frameCount <= inputUnlockFrame) return;
            if (IsHandingOver)
            {
                if (!credited && GameInput.WasPressed(GameInputAction.Cancel, GameInputContext.Menu)) Close();
                return;
            }
            if (GameInput.WasPressed(GameInputAction.Cancel, GameInputContext.Menu))
            {
                if (SelectedBranch == PawnshopTradeBranch.Buy) Select(PawnshopTradeBranch.None, 0);
                else Close();
                return;
            }
            int delta = GameInput.ReadMenuSelectionDelta(GameInputContext.Menu);
            if (SelectedBranch == PawnshopTradeBranch.Buy)
            {
                int rows = PurchaseCount + 1;
                if (delta != 0)
                {
                    selectedPurchase = (selectedPurchase + (delta > 0 ? 1 : rows - 1)) % rows;
                    purchaseFeedback = string.Empty;
                }
                if (GameInput.WasPressed(GameInputAction.Confirm, GameInputContext.Menu)) ActivatePurchaseRow(selectedPurchase);
                return;
            }
            if (SelectedBranch == PawnshopTradeBranch.Sell)
            {
                int rows = sellableCount + 1;
                if (delta != 0) selectedFind = (selectedFind + (delta > 0 ? 1 : rows - 1)) % rows;
                if (GameInput.WasPressed(GameInputAction.Confirm, GameInputContext.Menu))
                {
                    if (selectedFind == sellableCount) Close();
                    else BeginQuote(selectedFind);
                }
                return;
            }
            int options = OptionCount;
            if (delta != 0) selectedOption = (selectedOption + (delta > 0 ? 1 : options - 1)) % options;
            if (GameInput.WasPressed(GameInputAction.Confirm, GameInputContext.Menu)) ActivateSelected();
        }

        private void ActivateSelected()
        {
            if (selectedOption == 0) SelectBuy();
            else if (selectedOption == 1) SelectSell();
            else if (selectedOption == 2 && CanAskAboutAmmunition)
            {
                PrepareConversation();
                Close();
                if (!argument.Begin() && Open(player.Interactor)) selectedOption = 2;
            }
            else Close();
        }

        private void OnGUI()
        {
            if (GameSessionState.BlackoutPending) return;
            if (!IsOpen || purchaseScreen || saleScreen || IsHandingOver || GameTimeScaleRuntime.IsPaused || SceneTransitionService.IsTransitioning) return;
            if (titleStyle == null)
            {
                titleStyle = RetroUiTheme.CreateLabelStyle(15, TextAnchor.MiddleLeft, RetroUiTheme.Text);
                textStyle = RetroUiTheme.CreateLabelStyle(11, TextAnchor.MiddleLeft, RetroUiTheme.Text);
                textStyle.wordWrap = true;
                optionStyle = RetroUiTheme.CreateButtonStyle(12, TextAnchor.MiddleLeft, RetroUiTheme.Text, false);
                selectedStyle = RetroUiTheme.CreateButtonStyle(12, TextAnchor.MiddleLeft, RetroUiTheme.SelectionText, false);
            }
            GUI.depth = -85;
            using var input = RetroUiInput.Begin(GameInputContext.Menu);
            Matrix4x4 previous = RetroUiTheme.BeginCanvas(RetroUiTheme.CalculateCanvas(Screen.width, Screen.height));
            bool previousEnabled = GUI.enabled;
            try
            {
                RetroUiTheme.FillRect(new Rect(0f, 0f, RetroUiTheme.LogicalWidth, RetroUiTheme.LogicalHeight),
                    RetroUiTheme.WithAlpha(RetroUiTheme.Backdrop, .5f));
                var panel = new Rect(154f, 83f, 332f, 194f);
                RetroUiTheme.DrawPanel(panel, RetroUiTheme.Panel, RetroUiTheme.BorderMuted, true);
                GUI.Label(new Rect(170f, 94f, 300f, 25f), LocalizationService.Get("pawnshop.trade.title"), titleStyle);
                GUI.enabled = previousEnabled && Time.frameCount > inputUnlockFrame;
                if (SelectedBranch == PawnshopTradeBranch.Buy)
                {
                    DrawPurchaseList();
                    return;
                }
                if (SelectedBranch == PawnshopTradeBranch.Sell && sellableCount > 0)
                {
                    DrawSellList();
                    return;
                }
                GUI.Label(new Rect(170f, 122f, 300f, 37f), LocalizationService.Get(FeedbackKey), textStyle);
                if (SelectedBranch == PawnshopTradeBranch.Sell)
                {
                    if (DrawRow(LocalizationService.Get("pawnshop.trade.close"), 237f, true)) Close();
                    return;
                }
                bool talk = CanAskAboutAmmunition;
                DrawOption(0, "pawnshop.trade.buy", talk ? 153f : 167f);
                DrawOption(1, "pawnshop.trade.sell", talk ? 181f : 197f);
                if (talk) DrawOption(2, "pawnshop.trade.ammunition", 209f);
                DrawOption(talk ? 3 : 2, "pawnshop.trade.close", 237f);
            }
            finally { GUI.enabled = previousEnabled; RetroUiTheme.EndCanvas(previous); }
        }

        private void DrawPurchaseList()
        {
            if (purchaseFeedback.Length != 0)
                GUI.Label(new Rect(170f, 121f, 300f, 26f), LocalizationService.Get(purchaseFeedback), textStyle);
            for (int index = 0; index < PurchaseCount; index++)
            {
                var offer = GameSessionState.PawnshopPurchaseOffers[index];
                string name = LocalizationService.Get(InventoryItemCatalog.Get(offer.Item).NameLocalizationKey);
                string label = string.Format(LocalizationService.Get("pawnshop.trade.buy_row"), name, offer.Price);
                if (DrawRow(label, 150f + index * 30f, selectedPurchase == index))
                {
                    ActivatePurchaseRow(index);
                    return;
                }
            }
            if (DrawRow(LocalizationService.Get("supermarket.shop.back"), 237f, selectedPurchase == PurchaseCount))
                ActivatePurchaseRow(PurchaseCount);
        }

        private void DrawOption(int index, string key, float y)
        {
            var rect = new Rect(170f, y, 300f, 25f);
            RetroUiTheme.DrawSelection(rect, selectedOption == index);
            if (RetroUiInput.Button(rect, LocalizationService.Get(key), selectedOption == index ? selectedStyle : optionStyle))
            { selectedOption = index; ActivateSelected(); }
        }

        private void OnDisable()
        {
            if (argument) argument.Stop();
            Close();
        }
        private void OnDestroy() => Close();
    }
}
