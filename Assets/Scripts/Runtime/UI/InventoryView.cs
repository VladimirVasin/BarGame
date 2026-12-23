using System;
using UnityEngine;

namespace BarPromenade
{
    [DisallowMultipleComponent]
    public sealed class InventoryView : MonoBehaviour
    {
        private const int VisibleItemRows = 2;
        private const int VisibleItemSlots = InventoryController.GridColumns * VisibleItemRows;
        private static readonly Rect InventoryFrame =
            new Rect(12f, 12f, 616f, 336f);
        private static readonly Rect StatusPanel =
            new Rect(12f, 12f, 150f, 172f);
        private static readonly Rect ItemsPanel =
            new Rect(162f, 12f, 466f, 172f);
        private static readonly Rect DescriptionPanel =
            new Rect(12f, 184f, 470f, 164f);
        private static readonly Rect CommandPanel =
            new Rect(482f, 184f, 146f, 164f);
        private static readonly Rect ExaminePanel =
            new Rect(132f, 14f, 376f, 334f);

        private InventoryController controller;
        private GUIStyle headingStyle;
        private GUIStyle statusStyle;
        private GUIStyle statusCaptionStyle;
        private GUIStyle statusValueStyle;
        private GUIStyle itemNameStyle;
        private GUIStyle sipMarkStyle;
        private GUIStyle selectedItemStyle;
        private GUIStyle descriptionStyle;
        private GUIStyle commandStyle;
        private GUIStyle transparentButtonStyle;
        private GUIStyle emptyStyle;
        private GUIStyle examineTitleStyle;
        private GUIStyle examineDescriptionStyle;
        private GUIStyle examineFeedbackStyle;
        private int displayedHealth = -1, displayedMaximumHealth = -1;
        private string healthValueText = string.Empty;
        private int lastCigaretteCount = -1;
        private bool draggingItemScroll;
        private float itemScrollGrabOffset;
        internal int FirstVisibleRow { get; private set; }
        internal string CigarettePackBadge { get; private set; }

        public InventoryItemPreviewRenderer PreviewRenderer
        {
            get;
            private set;
        }
        public string CurrentGameTimeText =>
            $"{GameSessionState.GameHour:00}:" +
            $"{GameSessionState.GameMinute:00}";
        public int CurrentGameDayNumber =>
            GameSessionState.GameDayNumber;
        public string CurrentGameDayTimeText =>
            string.Format(
                LocalizationService.Get("inventory.time"),
                CurrentGameDayNumber,
                CurrentGameTimeText);

        public void Initialize(InventoryController inventoryController)
        {
            controller = inventoryController != null
                ? inventoryController
                : throw new ArgumentNullException(
                    nameof(inventoryController));
            PreviewRenderer = GetComponent<
                InventoryItemPreviewRenderer>();
            if (PreviewRenderer == null)
            {
                PreviewRenderer = gameObject.AddComponent<
                    InventoryItemPreviewRenderer>();
            }

            PreviewRenderer.Initialize(controller);
        }

        public void RefreshPreview()
        {
            PreviewRenderer?.RefreshNow();
        }

        public void HidePreview()
        {
            draggingItemScroll = false;
            PreviewRenderer?.Hide();
        }

        private static int ItemRows(int count) =>
            (count + InventoryController.GridColumns - 1) / InventoryController.GridColumns;

        internal void RevealSelectedRow()
        {
            int row = Mathf.Max(0, controller.SelectedItemIndex) / InventoryController.GridColumns;
            int first = Mathf.Clamp(FirstVisibleRow, row - VisibleItemRows + 1, row);
            FirstVisibleRow = Mathf.Clamp(first, 0, Mathf.Max(0, ItemRows(GameSessionState.InventoryItems.Count) - VisibleItemRows));
        }

        private void OnGUI()
        {
            if (GameSessionState.BlackoutPending) return;
            using var input = RetroUiInput.Begin();
            if (controller == null || !controller.IsOpen)
            {
                return;
            }

            EnsureStyles();
            GUI.depth = -300;
            RetroUiCanvas canvas = RetroUiTheme.CalculateCanvas(
                Screen.width,
                Screen.height);
            Matrix4x4 previousMatrix = RetroUiTheme.BeginCanvas(canvas);
            try
            {
                RetroUiTheme.FillRect(
                    canvas.LogicalRect,
                    RetroUiTheme.Backdrop);
                if (controller.IsExamining)
                {
                    DrawExamine();
                }
                else
                {
                    DrawInventory();
                }
            }
            finally
            {
                RetroUiTheme.EndCanvas(previousMatrix);
            }
        }

        private void DrawInventory()
        {
            RetroUiTheme.FillRect(
                InventoryFrame,
                RetroUiTheme.PanelInset);
            RetroUiTheme.DrawFrame(
                InventoryFrame,
                RetroUiTheme.FrameOuter,
                RetroUiTheme.FrameInner);
            DrawSectionRule(
                new Rect(162f, 12f, 1f, 172f));
            DrawSectionRule(
                new Rect(12f, 184f, 616f, 1f));
            DrawSectionRule(
                new Rect(482f, 184f, 1f, 164f));
            DrawHeading(StatusPanel, "inventory.status");
            DrawHeading(ItemsPanel, "inventory.items");
            DrawHeading(DescriptionPanel, "inventory.selected_item");
            DrawHeading(CommandPanel, "inventory.command");
            DrawStatus();
            DrawItems();
            DrawDescription();
            DrawCommands();
        }

        private static void DrawSectionRule(Rect rect)
        {
            RetroUiTheme.FillRect(rect, RetroUiTheme.FrameOuter);
        }

        private void DrawHeading(Rect rect, string headingKey)
        {
            GUI.Label(
                new Rect(rect.x + 8f, rect.y + 4f, rect.width - 16f, 20f),
                LocalizationService.Get(headingKey),
                headingStyle);
            RetroUiTheme.FillRect(
                new Rect(rect.x + 8f, rect.y + 26f, rect.width - 16f, 1f),
                RetroUiTheme.FrameInner);
        }

        private void DrawStatus()
        {
            Rect portraitRect = new Rect(22f, 49f, 68f, 68f);
            RetroUiTheme.FillRect(
                portraitRect,
                RetroUiTheme.Ink);
            RetroUiTheme.DrawFrame(
                portraitRect,
                RetroUiTheme.FrameOuter,
                RetroUiTheme.FrameInner);
            RetroUiTexture.DrawTextureWithTexCoords(
                new Rect(portraitRect.x + 2f, portraitRect.y + 2f, 64f, 64f),
                InventoryIconLibrary.GetHeroPortrait(),
                InventoryIconLibrary.HeroPortraitUv,
                true);

            const float needY = 62f;
            const float rowStep = 19f;
            const float rowHeight = 18f;
            float health = controller.Health;
            float maximum = controller.MaximumHealth;
            int roundedHealth = Mathf.RoundToInt(health);
            int roundedMaximum = Mathf.RoundToInt(maximum);
            if (roundedHealth != displayedHealth || roundedMaximum != displayedMaximumHealth)
            {
                displayedHealth = roundedHealth;
                displayedMaximumHealth = roundedMaximum;
                healthValueText = $"{roundedHealth}/{roundedMaximum}";
            }
            DrawStatusBar(new Rect(94f, 43f, 58f, rowHeight), "combat.health",
                health, maximum, healthValueText, valueAbove: true);
            DrawStatusBar(
                new Rect(94f, needY, 58f, rowHeight),
                "inventory.status.intoxication",
                GameSessionState.IntoxicationLevel);
            DrawStatusBar(
                new Rect(94f, needY + rowStep, 58f, rowHeight),
                "inventory.status.hunger",
                GameSessionState.HungerLevel);
            DrawStatusBar(
                new Rect(94f, needY + rowStep * 2f, 58f, rowHeight),
                "inventory.status.stress",
                GameSessionState.StressLevel);
            DrawStatusBar(
                new Rect(94f, needY + rowStep * 3f, 58f, rowHeight),
                "inventory.status.fatigue",
                GameSessionState.FatigueLevel);
            if (GameSessionState.IsHungover)
                GUI.Label(new Rect(portraitRect.x - 3f, portraitRect.yMax + 2f, portraitRect.width + 6f, 15f),
                    LocalizationService.Get(IntoxicationHudView.HangoverLabelKey), statusStyle);
            GUI.Label(
                new Rect(23f, 142f, 128f, 18f),
                string.Format(
                    LocalizationService.Get("inventory.cash"),
                    GameSessionState.CashBalance),
                statusStyle);
            GUI.Label(
                new Rect(23f, 161f, 128f, 18f),
                CurrentGameDayTimeText,
                statusStyle);
        }

        private void DrawStatusBar(
            Rect rect,
            string captionLocalizationKey,
            int level) => DrawStatusBar(rect, captionLocalizationKey, level, 100f,
                Mathf.Clamp(level, 0, 100).ToString());

        private void DrawStatusBar(
            Rect rect,
            string captionLocalizationKey,
            float level,
            float maximum,
            string value,
            bool valueAbove = false)
        {
            GUI.Label(
                new Rect(rect.x, rect.y, valueAbove ? 32f : rect.width, 9f),
                LocalizationService.Get(captionLocalizationKey),
                statusCaptionStyle);
            if (valueAbove)
                GUI.Label(new Rect(rect.x + 32f, rect.y, rect.width - 32f, 9f), value, statusValueStyle);
            Rect track = new Rect(
                rect.x,
                rect.y + 10f,
                rect.width,
                rect.height - 10f);
            RetroUiTheme.FillRect(track, RetroUiTheme.Ink);
            RetroUiTheme.StrokeRect(
                track,
                1f,
                RetroUiTheme.FrameInner);
            Rect fill = new Rect(
                track.x + 2f,
                track.y + 2f,
                Mathf.Round(
                    (track.width - 4f) *
                    Mathf.Clamp01(maximum > 0f ? level / maximum : 0f)),
                track.height - 4f);
            if (fill.width > 0f)
            {
                RetroUiTheme.FillRect(
                    fill,
                    RetroUiTheme.SelectionText);
            }

            if (!valueAbove) GUI.Label(track, value, statusValueStyle);
        }

        private void DrawItems()
        {
            var items = GameSessionState.InventoryItems;
            if (items.Count == 0)
            {
                GUI.Label(
                    new Rect(188f, 54f, 424f, 104f),
                    LocalizationService.Get("inventory.empty"),
                    emptyStyle);
                return;
            }

            Vector2 logicalMouse =
                RetroUiTheme.LogicalMousePosition(
                    RetroUiTheme.CalculateCanvas(
                        Screen.width,
                        Screen.height));
            const float slotWidth = 80f;
            const float slotHeight = 61f;
            const float horizontalGap = 6f;
            const float verticalGap = 7f;
            int rows = ItemRows(items.Count);
            int lastStartRow = Mathf.Max(0, rows - VisibleItemRows);
            FirstVisibleRow = Mathf.Min(FirstVisibleRow, lastStartRow);
            float wheel = RetroUiInput.ScrollDelta.y;
            if (lastStartRow > 0 && ItemsPanel.Contains(logicalMouse) && wheel != 0f)
            {
                FirstVisibleRow = Mathf.Clamp(FirstVisibleRow + (wheel > 0f ? 1 : -1), 0, lastStartRow);
                RetroUiInput.ConsumeScroll();
            }
            if (lastStartRow > 0) DrawItemScrollbar(logicalMouse, rows, lastStartRow);
            else draggingItemScroll = false;
            int first = FirstVisibleRow * InventoryController.GridColumns;
            int end = Mathf.Min(first + VisibleItemSlots, items.Count);
            for (int index = first; index < end; index++)
            {
                int offset = index - first;
                int column = offset % InventoryController.GridColumns;
                int row = offset / InventoryController.GridColumns;
                Rect slot = new Rect(
                    184f + column * (slotWidth + horizontalGap),
                    42f + row * (slotHeight + verticalGap),
                    slotWidth,
                    slotHeight);
                bool selected = index == controller.SelectedItemIndex;

                if (RetroUiInput.Button(
                        slot,
                        string.Empty,
                        transparentButtonStyle))
                {
                    controller.SelectItem(index);
                    selected = index == controller.SelectedItemIndex;
                }

                if (selected)
                {
                    RetroUiTheme.DrawSelection(slot, true);
                }
                else
                {
                    RetroUiTheme.FillRect(
                        slot,
                        RetroUiTheme.PanelInset);
                    RetroUiTheme.DrawFrame(
                        slot,
                        RetroUiTheme.FrameInner,
                        RetroUiTheme.FrameInner);
                }
                InventoryItemStack stack = items[index];
                bool right = stack.ItemId == GameSessionState.RightHandItem;
                if (right || stack.ItemId == GameSessionState.LeftHandItem)
                {
                    var frame = new Rect(slot.x + 2, slot.y + 2, slot.width - 4, slot.height - 4);
                    var tint = right ? RetroUiTheme.AccentPale : RetroUiTheme.Muted;
                    RetroUiTheme.DrawFrame(frame, tint, tint);
                    var badge = new Rect(slot.x + 4, slot.y + 4, 16, 15);
                    RetroUiTheme.FillRect(badge, RetroUiTheme.Ink);
                    GUI.Label(badge, LocalizationService.Get(right ? "inventory.hand.right.mark" :
                        "inventory.hand.left.mark"), sipMarkStyle);
                }
                bool lastSip = DrinkContainerCatalog.IsLastSip(stack.ItemId);
                bool cigarettePack = stack.ItemId == InventoryItemId.CigarettePack;
                bool marked = lastSip || cigarettePack;
                bool cartridge = stack.ItemId == InventoryItemId.LastCartridge;
                float iconSize = marked || cartridge ? 28f : 36f;
                RetroUiTexture.DrawTexture(
                    new Rect(slot.center.x - iconSize * .5f, slot.y + 5f, iconSize, iconSize),
                    InventoryIconLibrary.GetIcon(stack.ItemId),
                    ScaleMode.ScaleToFit,
                    true);
                if (marked)
                {
                    if (cigarettePack && lastCigaretteCount != GameSessionState.CigarettesInCurrentPack)
                    {
                        lastCigaretteCount = GameSessionState.CigarettesInCurrentPack;
                        CigarettePackBadge = $"{lastCigaretteCount}/{InventoryState.CigarettesPerPack}";
                    }
                    var mark = new Rect(slot.center.x - 22f, slot.y + 31f, 44f, 11f);
                    RetroUiTheme.FillRect(mark, RetroUiTheme.PanelInset);
                    GUI.Label(mark, cigarettePack ? CigarettePackBadge : LocalizationService.Get("inventory.bottle.one_sip"), sipMarkStyle);
                }
                if (stack.ItemId == InventoryItemId.HomeBills)
                {
                    var mark = new Rect(slot.center.x - 18f, slot.y + 29f, 36f, 11f);
                    RetroUiTheme.FillRect(mark, RetroUiTheme.PanelInset);
                    GUI.Label(mark, HomeBills.TotalLabel, sipMarkStyle);
                }
                string name = LocalizationService.Get(
                    InventoryItemCatalog.Get(stack.ItemId)
                        .NameLocalizationKey);
                GUI.Label(
                    new Rect(slot.x + 3f, slot.y + (cartridge ? 31f : marked ? 43f : 42f), slot.width - 6f, cartridge ? 26f : 15f),
                    name,
                    marked ? sipMarkStyle : selected ? selectedItemStyle : itemNameStyle);
                if (stack.Count > 1)
                {
                    GUI.Label(
                        new Rect(slot.x + 54f, slot.y + 4f, 21f, 14f),
                        "x" + stack.Count,
                        selectedItemStyle);
                }
            }
        }

        private void DrawItemScrollbar(Vector2 pointer, int rows, int lastStartRow)
        {
            var track = new Rect(612f, 42f, 10f, 129f);
            float height = Mathf.Max(18f, track.height * VisibleItemRows / rows);
            float travel = track.height - height;
            float top = track.y + travel * FirstVisibleRow / lastStartRow;
            if (Event.current.type == EventType.Repaint)
            {
                bool pressed = RetroUiInput.PointerPressed && track.Contains(pointer);
                if (pressed)
                {
                    draggingItemScroll = true;
                    itemScrollGrabOffset = pointer.y >= top && pointer.y <= top + height ? pointer.y - top : height * .5f;
                    RetroUiInput.ConsumePointerPress();
                }

                if (draggingItemScroll)
                {
                    bool held = RetroUiInput.PointerHeld;
                    if (held || pressed)
                    {
                        float position = Mathf.Clamp01((pointer.y - track.y - itemScrollGrabOffset) / travel);
                        FirstVisibleRow = Mathf.RoundToInt(position * lastStartRow);
                        top = track.y + travel * FirstVisibleRow / lastStartRow;
                        RetroUiInput.ConsumePointerDrag();
                    }
                    if (!held)
                    {
                        draggingItemScroll = false;
                        if (RetroUiInput.PointerReleased) RetroUiInput.ConsumePointerRelease();
                    }
                }
            }

            RetroUiTheme.FillRect(track, RetroUiTheme.Ink);
            RetroUiTheme.StrokeRect(track, 1f, RetroUiTheme.FrameInner);
            RetroUiTheme.FillRect(new Rect(track.x + 2f, top + 1f, track.width - 4f, height - 2f),
                RetroUiTheme.SelectionText);
        }

        private void DrawDescription()
        {
            if (!controller.HasSelection)
            {
                GUI.Label(
                    new Rect(26f, 229f, 442f, 96f),
                    LocalizationService.Get("inventory.empty"),
                    emptyStyle);
                return;
            }

            InventoryItemDefinition definition =
                controller.SelectedDefinition;
            DrawPreview(new Rect(25f, 226f, 94f, 108f));
            GUI.Label(
                new Rect(128f, 231f, 334f, 25f),
                LocalizationService.Get(definition.NameLocalizationKey),
                selectedItemStyle);
            bool showsStatus = controller.ShowsSelectedStatus;
            if (showsStatus)
            {
                GUI.Label(
                    new Rect(128f, 256f, 334f, 20f),
                    controller.SelectedEquipmentStatusLabel,
                    descriptionStyle);
            }

            GUI.Label(
                new Rect(
                    128f,
                    showsStatus ? 280f : 258f,
                    334f,
                    string.IsNullOrEmpty(
                        controller.UseFeedbackMessage)
                        ? (showsStatus ? 45f : 67f)
                        : (showsStatus ? 23f : 45f)),
                InventoryItemCatalog.Describe(definition),
                descriptionStyle);
            DrawUseFeedback();
        }

        private void DrawCommands()
        {
            float y = controller.CanSwapSelected ? 220f : 229f;
            float step = controller.CanSwapSelected ? 31f : 39f;
            if (controller.CanSwapSelected)
            {
                DrawCommandButton(new Rect(506f, y, 108f, 29f), "inventory.hand.swap", true, controller.SwapSelected);
                y += step;
            }
            if (controller.HasSelectedUseAction)
            {
                DrawCommandButtonLabel(
                    new Rect(506f, y, 108f, 29f),
                    controller.SelectedUseActionLabel,
                    controller.CanUseSelected,
                    controller.UseSelected);
                y += step;
            }
            DrawCommandButton(
                new Rect(506f, y, 108f, 29f),
                "inventory.action.examine",
                controller.HasSelection,
                controller.ExamineSelected);
            DrawCommandButton(
                new Rect(506f, y + step, 108f, 29f),
                "inventory.action.close",
                true,
                controller.Close);
        }

        private void DrawUseFeedback()
        {
            if (string.IsNullOrEmpty(controller.UseFeedbackMessage))
            {
                return;
            }

            Color previousColor = GUI.color;
            GUI.color = RetroUiTheme.ToGuiColor(controller.UseFeedbackSucceeded
                ? RetroUiTheme.SelectionText
                : RetroUiTheme.Text);
            GUI.Label(
                new Rect(128f, 307f, 334f, 28f),
                controller.UseFeedbackMessage,
                descriptionStyle);
            GUI.color = previousColor;
        }

        private void DrawExamine()
        {
            RetroUiTheme.DrawPanel(
                ExaminePanel,
                RetroUiTheme.PanelInset,
                RetroUiTheme.FrameOuter,
                false,
                0f,
                1f);
            if (!controller.HasSelection)
            {
                controller.Cancel();
                return;
            }

            InventoryItemDefinition definition =
                controller.SelectedDefinition;
            GUI.Label(
                RetroItemPanel.TitleRect,
                LocalizationService.Get(definition.NameLocalizationKey),
                examineTitleStyle);
            DrawPreview(new Rect(230f, 62f, 180f, 144f), false);
            GUI.Label(
                RetroItemPanel.DescriptionBounds(definition.Id, new Rect(150f, 268f, 340f, 30f)),
                InventoryItemCatalog.Describe(definition),
                examineDescriptionStyle);
            if (controller.ShowsSelectedStatus)
            {
                GUI.Label(
                    RetroItemPanel.FeedbackRect,
                    controller.SelectedEquipmentStatusLabel,
                    examineFeedbackStyle);
            }

            DrawCommandButton(
                RetroItemPanel.SoleActionRect,
                "inventory.action.back",
                true,
                controller.Cancel);
        }

        private void DrawPreview(Rect rect, bool framed = true)
        {
            if (framed)
            {
                RetroUiTheme.FillRect(rect, RetroUiTheme.Ink);
                RetroUiTheme.DrawFrame(
                    rect,
                    RetroUiTheme.FrameOuter,
                    RetroUiTheme.FrameInner);
            }
            Texture texture = PreviewRenderer != null
                ? PreviewRenderer.Texture
                : null;
            if (texture != null && PreviewRenderer.IsRendering)
            {
                RetroUiTexture.DrawTexture(
                    new Rect(
                        rect.x + 2f,
                        rect.y + 2f,
                        rect.width - 4f,
                        rect.height - 4f),
                    texture,
                    ScaleMode.ScaleToFit,
                    true);
            }
        }

        private void DrawCommandButton(
            Rect rect,
            string localizationKey,
            bool enabled,
            Func<bool> action)
        {
            DrawCommandButtonLabel(
                rect,
                LocalizationService.Get(localizationKey),
                enabled,
                action);
        }

        private void DrawCommandButtonLabel(
            Rect rect,
            string label,
            bool enabled,
            Func<bool> action)
        {
            bool previousEnabled = GUI.enabled;
            GUI.enabled = enabled;
            RetroUiCanvas canvas = RetroUiTheme.CalculateCanvas(
                Screen.width,
                Screen.height);
            bool focused = enabled &&
                           rect.Contains(
                               RetroUiTheme.LogicalMousePosition(
                                   canvas));
            if (focused)
            {
                RetroUiTheme.DrawSelection(rect, true);
            }
            else
            {
                RetroUiTheme.FillRect(
                    rect,
                    RetroUiTheme.PanelInset);
                RetroUiTheme.DrawFrame(
                    rect,
                    RetroUiTheme.FrameInner,
                    RetroUiTheme.FrameInner);
            }
            if (RetroUiInput.Button(
                    rect,
                    label,
                    commandStyle))
            {
                action();
            }

            GUI.enabled = previousEnabled;
        }

        private void EnsureStyles()
        {
            if (headingStyle != null)
            {
                return;
            }

            headingStyle = RetroUiTheme.CreateLabelStyle(
                14,
                TextAnchor.MiddleCenter,
                RetroUiTheme.Text,
                false);
            examineTitleStyle = RetroItemPanel.CreateTitleStyle();
            examineDescriptionStyle = RetroItemPanel.CreateDescriptionStyle();
            examineFeedbackStyle = RetroItemPanel.CreateFeedbackStyle();
            statusStyle = RetroUiTheme.CreateLabelStyle(
                10,
                TextAnchor.MiddleCenter,
                RetroUiTheme.SelectionText,
                false,
                true);
            statusCaptionStyle = RetroUiTheme.CreateLabelStyle(
                7,
                TextAnchor.MiddleCenter,
                RetroUiTheme.Muted,
                false);
            statusValueStyle = RetroUiTheme.CreateLabelStyle(
                7,
                TextAnchor.MiddleCenter,
                RetroUiTheme.Text,
                false);
            itemNameStyle = RetroUiTheme.CreateLabelStyle(
                7,
                TextAnchor.MiddleCenter,
                RetroUiTheme.Muted,
                false);
            sipMarkStyle = RetroUiTheme.CreateLabelStyle(8, TextAnchor.MiddleCenter, RetroUiTheme.Text, false);
            selectedItemStyle = RetroUiTheme.CreateLabelStyle(
                10,
                TextAnchor.MiddleCenter,
                RetroUiTheme.SelectionText,
                false,
                true);
            descriptionStyle = RetroUiTheme.CreateLabelStyle(
                11,
                TextAnchor.MiddleLeft,
                RetroUiTheme.Text,
                false,
                true);
            commandStyle = RetroUiTheme.CreateButtonStyle(
                10,
                TextAnchor.MiddleCenter,
                RetroUiTheme.Text,
                false);
            transparentButtonStyle = RetroUiTheme.CreateButtonStyle(
                10, TextAnchor.MiddleCenter, RetroUiTheme.Text, false);
            emptyStyle = RetroUiTheme.CreateLabelStyle(
                12,
                TextAnchor.MiddleCenter,
                RetroUiTheme.Muted,
                false,
                true);
        }
    }
}
