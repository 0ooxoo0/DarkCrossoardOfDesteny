using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Модальная панель «Знамения Небес»: вкладки «Сегодня» (омен, 4 испытания,
/// печать дня, серия, перековка), «Лавка» (товары за духовные камни), «Путь»
/// (недельные цели) и «Летопись» (долгосрочные цели странника).
/// Управляет паузой через PauseCoordinator и стеком Esc через GameMenuController.
/// </summary>
[DisallowMultipleComponent]
public class RetentionPanelUI : MonoBehaviour
{
    private const string PauseOwner = "RetentionPanelUI";
    private const float WindowWidth = 1000f;
    private const float WindowHeight = 700f;
    private const float ContentWidth = 932f;
    private const float ContentHeight = 480f;
    private const float ContentTopOffset = -160f;
    private const float TimerRefreshIntervalSeconds = 1f;

    private sealed class TaskRowWidgets
    {
        public TextMeshProUGUI Title;
        public Slider Bar;
        public TextMeshProUGUI Progress;
        public TextMeshProUGUI Reward;
        public TextMeshProUGUI Hint;
        public Button ClaimButton;
        public TextMeshProUGUI ClaimLabel;
    }

    private sealed class ShopRowWidgets
    {
        public TextMeshProUGUI Title;
        public TextMeshProUGUI Price;
        public TextMeshProUGUI Limit;
        public TextMeshProUGUI Hint;
        public Button BuyButton;
        public TextMeshProUGUI BuyLabel;
    }

    private sealed class WeeklyRowWidgets
    {
        public TextMeshProUGUI Title;
        public Slider Bar;
        public TextMeshProUGUI Progress;
        public TextMeshProUGUI Reward;
        public Button ClaimButton;
        public TextMeshProUGUI ClaimLabel;
    }

    private RetentionService service;

    private RectTransform todayTab;
    private RectTransform shopTab;
    private RectTransform pathTab;
    private Image todayTabImage;
    private Image shopTabImage;
    private Image pathTabImage;
    private RectTransform chronicleTab;
    private Image chronicleTabImage;
    private RectTransform returnSummaryRoot;
    private TextMeshProUGUI returnSummaryLine1;
    private TextMeshProUGUI returnSummaryLine2;
    private TextMeshProUGUI headerStonesLabel;

    private TextMeshProUGUI omenNameLabel;
    private TextMeshProUGUI omenDescriptionLabel;
    private TextMeshProUGUI omenEffectLabel;
    private TextMeshProUGUI omenTimerLabel;
    private TextMeshProUGUI clockWarningLabel;

    private readonly List<TaskRowWidgets> taskRows = new List<TaskRowWidgets>();
    private Button claimAllButton;
    private TextMeshProUGUI claimAllLabel;
    private TextMeshProUGUI sealProgressLabel;
    private Button sealButton;
    private TextMeshProUGUI sealLabel;
    private TextMeshProUGUI sealReasonLabel;
    private TextMeshProUGUI streakLabel;
    private readonly Image[] streakDots = new Image[7];
    private Button rerollButton;
    private TextMeshProUGUI rerollLabel;
    private TextMeshProUGUI rerollReasonLabel;

    private TextMeshProUGUI shopStonesLabel;
    private TextMeshProUGUI shopStatusLabel;
    private readonly List<ShopRowWidgets> shopRows = new List<ShopRowWidgets>();
    private readonly RetentionShopStatusModel shopStatus = new RetentionShopStatusModel();

    private TextMeshProUGUI weeklyLegendLabel;
    private readonly List<WeeklyRowWidgets> weeklyRows = new List<WeeklyRowWidgets>();

    private sealed class MilestoneRowWidgets
    {
        public TextMeshProUGUI Title;
        public TextMeshProUGUI Progress;
        public Button ClaimButton;
        public TextMeshProUGUI ClaimLabel;
    }

    private readonly List<MilestoneRowWidgets> milestoneRows = new List<MilestoneRowWidgets>();

    private int currentTab;
    private bool built;
    private float nextTimerRefreshTime;
    private string lastTimerText = string.Empty;

    public bool IsOpen { get; private set; }

    /// <summary>Заголовок знамения дня с TMP-ссылкой Codex.</summary>
    public static string FormatOmenLinkTitle(RetentionState state)
    {
        string title = RetentionPanelModel.FormatOmenCardTitle(state);
        return state != null ? CodexRichText.Link(CodexIds.Omen(state.Omen.Id), title) : title;
    }

    /// <summary>Название ежедневного испытания как ссылка Codex (trial.*).</summary>
    public static string FormatTaskLinkTitle(RetentionTaskRowModel row)
    {
        if (row == null) return string.Empty;
        return string.IsNullOrEmpty(row.Id) ? row.Title : CodexRichText.Link(CodexIds.Trial(row.Id), row.Title);
    }

    /// <summary>Название товара лавки как ссылка Codex (shop.*) с количеством.</summary>
    public static string FormatShopLinkTitle(RetentionShopRowModel row)
    {
        if (row == null) return string.Empty;
        string title = string.IsNullOrEmpty(row.Id) ? row.Title : CodexRichText.Link(CodexIds.Shop(row.Id), row.Title);
        return string.IsNullOrEmpty(row.QuantityText) ? title : title + " " + row.QuantityText;
    }

    /// <summary>Название недельного испытания как ссылка Codex (trial.weekly_*).</summary>
    public static string FormatWeeklyLinkTitle(RetentionWeeklyRowModel row)
    {
        if (row == null) return string.Empty;
        return CodexRichText.Link(CodexIds.WeeklyTrial(row.Index), row.Title);
    }

    /// <summary>Строка серии дней со ссылкой Codex (status.streak).</summary>
    public static string FormatStreakLinkLine(RetentionState state)
    {
        return CodexRichText.Link(CodexIds.StatusStreak, RetentionPanelModel.FormatStreakLine(state));
    }

    /// <summary>Строка духовных камней со ссылкой Codex (status.spiritual_stones).</summary>
    public static string FormatStonesLinkLine(RetentionState state)
    {
        return CodexRichText.Link(CodexIds.StatusSpiritualStones, RetentionPanelModel.FormatStonesLine(state));
    }

    /// <summary>Причина/подсказка перековки со ссылкой Codex на знамения.</summary>
    public static string FormatRerollReasonLink(RetentionState state)
    {
        return CodexRichText.Link(CodexIds.OmenOverview, "Перековка знамения") + " · " +
               RetentionPanelModel.FormatRerollReason(state);
    }

    public void Build(RetentionService retentionService, Transform parent)
    {
        if (built) return;
        built = true;
        service = retentionService;

        var root = (RectTransform)transform;
        root.SetParent(parent, false);
        CultivationUIFactory.Stretch(root);

        Image dim = CultivationUIFactory.CreateImage("Dim", root, new Color(0.02f, 0.02f, 0.03f, 0.8f));
        CultivationUIFactory.Stretch(dim.rectTransform);
        dim.raycastTarget = true;

        Image windowImage = CultivationUIFactory.CreatePanel("Window", root, new Color(0.05f, 0.055f, 0.07f, 0.98f));
        CultivationUIFactory.Place(windowImage.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
            Vector2.zero, new Vector2(WindowWidth, WindowHeight));
        RectTransform window = windowImage.rectTransform;

        TextMeshProUGUI title = CultivationUIFactory.CreateText("Title", window, "Знамения Небес", 30f,
            CultivationUIFactory.Gold, TextAlignmentOptions.TopLeft);
        CultivationUIFactory.Place(title.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(28f, -20f), new Vector2(460f, 40f));

        Button close = CultivationUIFactory.CreateButton("Close", window, "×", new Vector2(38f, 38f),
            Close, CultivationUIFactory.Danger, 22f);
        CultivationUIFactory.Place((RectTransform)close.transform, new Vector2(1f, 1f), new Vector2(1f, 1f),
            new Vector2(-18f, -16f), new Vector2(38f, 38f));

        Button todayButton = CultivationUIFactory.CreateButton("Tab Today", window,
            RetentionPanelModel.TabToday, new Vector2(170f, 38f), () => SelectTab(0),
            CultivationUIFactory.Gold, 17f);
        CultivationUIFactory.Place((RectTransform)todayButton.transform, new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(28f, -66f), new Vector2(170f, 38f));
        todayTabImage = todayButton.targetGraphic as Image;

        Button shopButton = CultivationUIFactory.CreateButton("Tab Shop", window,
            RetentionPanelModel.TabShop, new Vector2(170f, 38f), () => SelectTab(1),
            CultivationUIFactory.GoldDim, 17f);
        CultivationUIFactory.Place((RectTransform)shopButton.transform, new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(208f, -66f), new Vector2(170f, 38f));
        shopTabImage = shopButton.targetGraphic as Image;

        Button pathButton = CultivationUIFactory.CreateButton("Tab Path", window,
            RetentionPanelModel.TabPath, new Vector2(170f, 38f), () => SelectTab(2),
            CultivationUIFactory.GoldDim, 17f);
        CultivationUIFactory.Place((RectTransform)pathButton.transform, new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(388f, -66f), new Vector2(170f, 38f));
        pathTabImage = pathButton.targetGraphic as Image;

        Button chronicleButton = CultivationUIFactory.CreateButton("Tab Chronicle", window,
            RetentionPanelModel.TabChronicle, new Vector2(170f, 38f), () => SelectTab(3),
            CultivationUIFactory.GoldDim, 17f);
        CultivationUIFactory.Place((RectTransform)chronicleButton.transform, new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(568f, -66f), new Vector2(170f, 38f));
        chronicleTabImage = chronicleButton.targetGraphic as Image;

        BuildReturnSummaryBanner(window);

        headerStonesLabel = CultivationUIFactory.CreateText("HeaderStones", window, string.Empty, 18f,
            CultivationUIFactory.Gold, TextAlignmentOptions.TopRight);
        CultivationUIFactory.Place(headerStonesLabel.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f),
            new Vector2(-70f, -24f), new Vector2(420f, 30f));
        CodexLinkBinder.Attach(headerStonesLabel);

        var todayRect = CultivationUIFactory.CreateRect("Today Tab", window);
        CultivationUIFactory.Place(todayRect, new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(28f, ContentTopOffset), new Vector2(ContentWidth, ContentHeight));
        todayTab = todayRect;
        BuildTodayTab(todayRect);

        var shopRect = CultivationUIFactory.CreateRect("Shop Tab", window);
        CultivationUIFactory.Place(shopRect, new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(28f, ContentTopOffset), new Vector2(ContentWidth, ContentHeight));
        shopTab = shopRect;
        BuildShopTab(shopRect);

        var pathRect = CultivationUIFactory.CreateRect("Path Tab", window);
        CultivationUIFactory.Place(pathRect, new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(28f, ContentTopOffset), new Vector2(ContentWidth, ContentHeight));
        pathTab = pathRect;
        BuildPathTab(pathRect);

        var chronicleRect = CultivationUIFactory.CreateRect("Chronicle Tab", window);
        CultivationUIFactory.Place(chronicleRect, new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(28f, ContentTopOffset), new Vector2(ContentWidth, ContentHeight));
        chronicleTab = chronicleRect;
        BuildChronicleTab(chronicleRect);

        if (service != null) service.OnChanged += HandleServiceChanged;
        gameObject.SetActive(false);
        currentTab = 0;
    }

    private void BuildReturnSummaryBanner(RectTransform window)
    {
        var root = CultivationUIFactory.CreateRect("Return Summary", window);
        // Строка сводки под вкладками во всю ширину: не пересекается с 4-й вкладкой «Летопись».
        CultivationUIFactory.Place(root, new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(28f, -110f), new Vector2(ContentWidth, 42f));
        returnSummaryRoot = root;

        Image background = CultivationUIFactory.CreateImage("Background", root, new Color(0.1f, 0.09f, 0.06f, 0.92f));
        CultivationUIFactory.Stretch(background.rectTransform);
        background.raycastTarget = false;

        returnSummaryLine1 = CultivationUIFactory.CreateText("Line 1", root, string.Empty, 11f,
            CultivationUIFactory.Gold, TextAlignmentOptions.MidlineLeft);
        CultivationUIFactory.Place(returnSummaryLine1.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(10f, -3f), new Vector2(ContentWidth - 108f, 18f));
        returnSummaryLine1.overflowMode = TextOverflowModes.Ellipsis;

        returnSummaryLine2 = CultivationUIFactory.CreateText("Line 2", root, string.Empty, 11f,
            CultivationUIFactory.TextMain, TextAlignmentOptions.MidlineLeft);
        CultivationUIFactory.Place(returnSummaryLine2.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(10f, -21f), new Vector2(ContentWidth - 108f, 18f));
        returnSummaryLine2.overflowMode = TextOverflowModes.Ellipsis;

        Button dismiss = CultivationUIFactory.CreateButton("Dismiss Return Summary", root, "Понятно",
            new Vector2(84f, 28f), OnDismissReturnSummary, CultivationUIFactory.GoldDim, 12f);
        CultivationUIFactory.Place((RectTransform)dismiss.transform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f),
            new Vector2(-6f, 0f), new Vector2(84f, 28f));

        root.gameObject.SetActive(false);
    }

    private void OnDismissReturnSummary()
    {
        if (service == null) return;
        service.DismissReturnSummary();
        Refresh();
    }

    private void BuildTodayTab(RectTransform parent)
    {
        Image omenCard = CultivationUIFactory.CreatePanel("Omen Card", parent, new Color(0.08f, 0.09f, 0.12f, 0.95f));
        CultivationUIFactory.Place(omenCard.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(0f, 0f), new Vector2(ContentWidth, 88f));

        omenNameLabel = CultivationUIFactory.CreateText("Omen Name", omenCard.rectTransform, string.Empty, 20f,
            CultivationUIFactory.Gold, TextAlignmentOptions.TopLeft);
        CultivationUIFactory.Place(omenNameLabel.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(14f, -6f), new Vector2(ContentWidth - 28f, 28f));
        CodexLinkBinder.Attach(omenNameLabel);

        omenDescriptionLabel = CultivationUIFactory.CreateText("Omen Description", omenCard.rectTransform,
            string.Empty, 13f, CultivationUIFactory.TextMuted, TextAlignmentOptions.TopLeft);
        CultivationUIFactory.Place(omenDescriptionLabel.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(14f, -34f), new Vector2(ContentWidth - 28f, 22f));

        omenEffectLabel = CultivationUIFactory.CreateText("Omen Effect", omenCard.rectTransform, string.Empty,
            14f, CultivationUIFactory.Success, TextAlignmentOptions.TopLeft);
        CultivationUIFactory.Place(omenEffectLabel.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(14f, -58f), new Vector2(560f, 22f));

        omenTimerLabel = CultivationUIFactory.CreateText("Omen Timer", omenCard.rectTransform, string.Empty,
            13f, CultivationUIFactory.TextMuted, TextAlignmentOptions.TopRight);
        CultivationUIFactory.Place(omenTimerLabel.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f),
            new Vector2(-14f, -58f), new Vector2(320f, 22f));

        int taskCount = RetentionState.DailyTaskCount;
        for (int i = 0; i < taskCount; i++)
        {
            int index = i;
            Image rowImage = CultivationUIFactory.CreateImage("Task Row " + i, parent,
                new Color(0.08f, 0.09f, 0.11f, 0.9f));
            CultivationUIFactory.Place(rowImage.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(0f, -92f - i * 54f), new Vector2(ContentWidth, 50f));

            var widgets = new TaskRowWidgets();
            widgets.Title = CultivationUIFactory.CreateText("Title", rowImage.rectTransform, string.Empty, 15f,
                CultivationUIFactory.TextMain, TextAlignmentOptions.MidlineLeft);
            CultivationUIFactory.Place(widgets.Title.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(12f, -4f), new Vector2(270f, 22f));
            CodexLinkBinder.Attach(widgets.Title);

            widgets.Bar = CultivationUIFactory.CreateBar("Progress", rowImage.rectTransform,
                CultivationUIFactory.Gold, out _, out _);
            CultivationUIFactory.Place((RectTransform)widgets.Bar.transform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(290f, -17f), new Vector2(220f, 16f));

            widgets.Progress = CultivationUIFactory.CreateText("Progress Text", rowImage.rectTransform,
                string.Empty, 13f, CultivationUIFactory.TextMuted, TextAlignmentOptions.MidlineLeft);
            CultivationUIFactory.Place(widgets.Progress.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(524f, -4f), new Vector2(110f, 22f));

            widgets.Reward = CultivationUIFactory.CreateText("Reward", rowImage.rectTransform, string.Empty, 13f,
                CultivationUIFactory.Gold, TextAlignmentOptions.MidlineLeft);
            CultivationUIFactory.Place(widgets.Reward.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(640f, -4f), new Vector2(160f, 22f));

            widgets.Hint = CultivationUIFactory.CreateText("Hint", rowImage.rectTransform, string.Empty, 11f,
                CultivationUIFactory.TextMuted, TextAlignmentOptions.MidlineLeft);
            CultivationUIFactory.Place(widgets.Hint.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(12f, -34f), new Vector2(560f, 14f));
            widgets.Hint.overflowMode = TextOverflowModes.Ellipsis;

            widgets.ClaimButton = CultivationUIFactory.CreateButton("Claim", rowImage.rectTransform, "Забрать",
                new Vector2(110f, 36f), () => OnClaimTask(index), CultivationUIFactory.Gold, 14f);
            CultivationUIFactory.Place((RectTransform)widgets.ClaimButton.transform, new Vector2(1f, 0.5f),
                new Vector2(1f, 0.5f), new Vector2(-10f, 0f), new Vector2(110f, 36f));
            widgets.ClaimLabel = widgets.ClaimButton.GetComponentInChildren<TextMeshProUGUI>(true);

            taskRows.Add(widgets);
        }

        sealProgressLabel = CultivationUIFactory.CreateText("Seal Progress", parent, string.Empty, 15f,
            CultivationUIFactory.TextMain, TextAlignmentOptions.MidlineLeft);
        CultivationUIFactory.Place(sealProgressLabel.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(4f, -320f), new Vector2(520f, 22f));

        sealReasonLabel = CultivationUIFactory.CreateText("Seal Reason", parent, string.Empty, 12f,
            CultivationUIFactory.TextMuted, TextAlignmentOptions.MidlineLeft);
        CultivationUIFactory.Place(sealReasonLabel.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(4f, -342f), new Vector2(540f, 18f));

        sealButton = CultivationUIFactory.CreateButton("Seal", parent, "Печать дня",
            new Vector2(190f, 42f), OnClaimSeal, CultivationUIFactory.Success, 14f);
        CultivationUIFactory.Place((RectTransform)sealButton.transform, new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(556f, -322f), new Vector2(190f, 42f));
        sealLabel = sealButton.GetComponentInChildren<TextMeshProUGUI>(true);

        claimAllButton = CultivationUIFactory.CreateButton("Claim All", parent, "Забрать всё",
            new Vector2(170f, 42f), OnClaimAll, CultivationUIFactory.Gold, 14f);
        CultivationUIFactory.Place((RectTransform)claimAllButton.transform, new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(758f, -322f), new Vector2(170f, 42f));
        claimAllLabel = claimAllButton.GetComponentInChildren<TextMeshProUGUI>(true);

        streakLabel = CultivationUIFactory.CreateText("Streak", parent, string.Empty, 14f,
            CultivationUIFactory.TextMain, TextAlignmentOptions.MidlineLeft);
        CultivationUIFactory.Place(streakLabel.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(4f, -380f), new Vector2(560f, 22f));
        CodexLinkBinder.Attach(streakLabel);

        for (int i = 0; i < streakDots.Length; i++)
        {
            Image dot = CultivationUIFactory.CreateImage("Streak Dot " + (i + 1), parent,
                new Color(0.16f, 0.17f, 0.2f, 0.9f), CultivationUIFactory.RadialSprite, false);
            CultivationUIFactory.Place(dot.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(22f + i * 26f, -408f), new Vector2(20f, 20f));
            dot.raycastTarget = false;
            streakDots[i] = dot;
        }

        clockWarningLabel = CultivationUIFactory.CreateText("Clock Warning", parent, string.Empty, 12f,
            CultivationUIFactory.Danger, TextAlignmentOptions.MidlineRight);
        CultivationUIFactory.Place(clockWarningLabel.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f),
            new Vector2(0f, -380f), new Vector2(370f, 22f));

        rerollButton = CultivationUIFactory.CreateButton("Reroll", parent, "Перековать знамение",
            new Vector2(250f, 38f), OnReroll, CultivationUIFactory.Gold, 14f);
        CultivationUIFactory.Place((RectTransform)rerollButton.transform, new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(4f, -438f), new Vector2(250f, 38f));
        rerollLabel = rerollButton.GetComponentInChildren<TextMeshProUGUI>(true);

        rerollReasonLabel = CultivationUIFactory.CreateText("Reroll Reason", parent, string.Empty, 12f,
            CultivationUIFactory.TextMuted, TextAlignmentOptions.MidlineLeft);
        CultivationUIFactory.Place(rerollReasonLabel.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(268f, -444f), new Vector2(660f, 26f));
        CodexLinkBinder.Attach(rerollReasonLabel);
    }

    private void BuildShopTab(RectTransform parent)
    {
        shopStonesLabel = CultivationUIFactory.CreateText("Shop Stones", parent, string.Empty, 17f,
            CultivationUIFactory.Gold, TextAlignmentOptions.MidlineLeft);
        CultivationUIFactory.Place(shopStonesLabel.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(4f, 0f), new Vector2(600f, 24f));
        CodexLinkBinder.Attach(shopStonesLabel);

        shopStatusLabel = CultivationUIFactory.CreateText("Shop Status", parent, string.Empty, 13f,
            CultivationUIFactory.Danger, TextAlignmentOptions.MidlineLeft);
        CultivationUIFactory.Place(shopStatusLabel.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(4f, -24f), new Vector2(ContentWidth - 8f, 22f));

        int count = service != null && service.Config != null ? service.Config.ShopEntries.Count : 0;
        for (int i = 0; i < count; i++)
        {
            int index = i;
            RetentionShopEntryConfig entry = service.Config.ShopEntries[i];
            if (entry == null) continue;

            int column = i % 2;
            int row = i / 2;
            float x = column * 476f;
            float y = -52f - row * 70f;

            Image rowImage = CultivationUIFactory.CreateImage("Shop Row " + i, parent,
                new Color(0.08f, 0.09f, 0.11f, 0.9f));
            CultivationUIFactory.Place(rowImage.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(x, y), new Vector2(456f, 64f));

            var widgets = new ShopRowWidgets();
            widgets.Title = CultivationUIFactory.CreateText("Title", rowImage.rectTransform, string.Empty, 14f,
                CultivationUIFactory.TextMain, TextAlignmentOptions.TopLeft);
            CultivationUIFactory.Place(widgets.Title.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(10f, -3f), new Vector2(310f, 18f));
            widgets.Title.overflowMode = TextOverflowModes.Ellipsis;
            CodexLinkBinder.Attach(widgets.Title);

            widgets.Price = CultivationUIFactory.CreateText("Price", rowImage.rectTransform, string.Empty, 12f,
                CultivationUIFactory.Gold, TextAlignmentOptions.TopLeft);
            CultivationUIFactory.Place(widgets.Price.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(10f, -20f), new Vector2(160f, 16f));

            widgets.Limit = CultivationUIFactory.CreateText("Limit", rowImage.rectTransform, string.Empty, 10f,
                CultivationUIFactory.TextMuted, TextAlignmentOptions.TopLeft);
            CultivationUIFactory.Place(widgets.Limit.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(10f, -35f), new Vector2(240f, 14f));

            widgets.Hint = CultivationUIFactory.CreateText("Hint", rowImage.rectTransform, string.Empty, 9f,
                CultivationUIFactory.GoldDim, TextAlignmentOptions.TopLeft);
            CultivationUIFactory.Place(widgets.Hint.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(10f, -49f), new Vector2(330f, 13f));
            widgets.Hint.overflowMode = TextOverflowModes.Ellipsis;

            widgets.BuyButton = CultivationUIFactory.CreateButton("Buy", rowImage.rectTransform, "Купить",
                new Vector2(112f, 40f), () => OnBuy(entry.id), CultivationUIFactory.Gold, 14f);
            CultivationUIFactory.Place((RectTransform)widgets.BuyButton.transform, new Vector2(1f, 0.5f),
                new Vector2(1f, 0.5f), new Vector2(-8f, 0f), new Vector2(112f, 40f));
            widgets.BuyLabel = widgets.BuyButton.GetComponentInChildren<TextMeshProUGUI>(true);

            shopRows.Add(widgets);
        }
    }

    private void BuildPathTab(RectTransform parent)
    {
        weeklyLegendLabel = CultivationUIFactory.CreateText("Weekly Legend", parent,
            RetentionPanelModel.FormatWeeklyLegend(), 14f, CultivationUIFactory.TextMuted, TextAlignmentOptions.TopLeft);
        CultivationUIFactory.Place(weeklyLegendLabel.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(4f, 0f), new Vector2(ContentWidth - 8f, 24f));

        int count = service != null && service.Config != null && service.Config.WeeklyTargets != null
            ? service.Config.WeeklyTargets.Count
            : 3;

        for (int i = 0; i < count; i++)
        {
            int index = i;
            Image rowImage = CultivationUIFactory.CreateImage("Weekly Row " + i, parent,
                new Color(0.08f, 0.09f, 0.11f, 0.9f));
            CultivationUIFactory.Place(rowImage.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(0f, -40f - i * 82f), new Vector2(ContentWidth, 66f));

            var widgets = new WeeklyRowWidgets();
            widgets.Title = CultivationUIFactory.CreateText("Title", rowImage.rectTransform, string.Empty, 16f,
                CultivationUIFactory.Gold, TextAlignmentOptions.MidlineLeft);
            CultivationUIFactory.Place(widgets.Title.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(12f, -6f), new Vector2(360f, 24f));
            CodexLinkBinder.Attach(widgets.Title);

            widgets.Bar = CultivationUIFactory.CreateBar("Progress", rowImage.rectTransform,
                CultivationUIFactory.Success, out _, out _);
            CultivationUIFactory.Place((RectTransform)widgets.Bar.transform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(12f, -38f), new Vector2(480f, 16f));

            widgets.Progress = CultivationUIFactory.CreateText("Progress Text", rowImage.rectTransform,
                string.Empty, 13f, CultivationUIFactory.TextMuted, TextAlignmentOptions.MidlineLeft);
            CultivationUIFactory.Place(widgets.Progress.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(510f, -6f), new Vector2(160f, 24f));

            widgets.Reward = CultivationUIFactory.CreateText("Reward", rowImage.rectTransform, string.Empty, 13f,
                CultivationUIFactory.Gold, TextAlignmentOptions.MidlineLeft);
            CultivationUIFactory.Place(widgets.Reward.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(510f, -36f), new Vector2(170f, 22f));

            widgets.ClaimButton = CultivationUIFactory.CreateButton("Claim Weekly", rowImage.rectTransform,
                "Забрать", new Vector2(150f, 40f), () => OnClaimWeekly(index), CultivationUIFactory.Gold, 14f);
            CultivationUIFactory.Place((RectTransform)widgets.ClaimButton.transform, new Vector2(1f, 0.5f),
                new Vector2(1f, 0.5f), new Vector2(-10f, 0f), new Vector2(150f, 40f));
            widgets.ClaimLabel = widgets.ClaimButton.GetComponentInChildren<TextMeshProUGUI>(true);

            weeklyRows.Add(widgets);
        }
    }

    private void BuildChronicleTab(RectTransform parent)
    {
        int count = RetentionMilestones.Definitions.Count;
        for (int i = 0; i < count; i++)
        {
            int index = i;
            Image rowImage = CultivationUIFactory.CreateImage("Milestone Row " + i, parent,
                new Color(0.08f, 0.09f, 0.11f, 0.9f));
            CultivationUIFactory.Place(rowImage.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(0f, -i * 52f), new Vector2(ContentWidth, 48f));

            var widgets = new MilestoneRowWidgets();
            widgets.Title = CultivationUIFactory.CreateText("Title", rowImage.rectTransform, string.Empty, 14f,
                CultivationUIFactory.TextMain, TextAlignmentOptions.MidlineLeft);
            CultivationUIFactory.Place(widgets.Title.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(12f, -3f), new Vector2(520f, 20f));
            widgets.Title.overflowMode = TextOverflowModes.Ellipsis;

            widgets.Progress = CultivationUIFactory.CreateText("Progress", rowImage.rectTransform, string.Empty, 11f,
                CultivationUIFactory.TextMuted, TextAlignmentOptions.MidlineLeft);
            CultivationUIFactory.Place(widgets.Progress.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(12f, -24f), new Vector2(780f, 18f));
            widgets.Progress.overflowMode = TextOverflowModes.Ellipsis;

            widgets.ClaimButton = CultivationUIFactory.CreateButton("Claim Milestone", rowImage.rectTransform,
                "Забрать", new Vector2(120f, 34f), () => OnClaimMilestone(index), CultivationUIFactory.Gold, 13f);
            CultivationUIFactory.Place((RectTransform)widgets.ClaimButton.transform, new Vector2(1f, 0.5f),
                new Vector2(1f, 0.5f), new Vector2(-10f, 0f), new Vector2(120f, 34f));
            widgets.ClaimLabel = widgets.ClaimButton.GetComponentInChildren<TextMeshProUGUI>(true);

            milestoneRows.Add(widgets);
        }
    }

    private void OnDestroy()
    {
        if (service != null) service.OnChanged -= HandleServiceChanged;
        shopStatus.Reset();
        if (IsOpen)
        {
            IsOpen = false;
            GameMenuController.Instance?.NotifyClosed(gameObject);
            PauseCoordinator.Release(PauseOwner);
        }
    }

    private void HandleServiceChanged()
    {
        if (IsOpen) Refresh();
    }

    private void Update()
    {
        if (!IsOpen) return;
        if (Time.unscaledTime < nextTimerRefreshTime) return;

        nextTimerRefreshTime = Time.unscaledTime + TimerRefreshIntervalSeconds;
        RefreshTimerLabel(DateTime.Now);
    }

    public void Open()
    {
        if (IsOpen) return;

        IsOpen = true;
        shopStatus.Reset();
        gameObject.SetActive(true);
        transform.SetAsLastSibling();
        GameMenuController.Instance?.OpenPanel(gameObject);
        PauseCoordinator.Acquire(PauseOwner);
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        nextTimerRefreshTime = Time.unscaledTime + TimerRefreshIntervalSeconds;
        if (service != null) service.RefreshNow();
        Refresh();
    }

    public void Close()
    {
        if (!IsOpen) return;

        IsOpen = false;
        shopStatus.Reset();
        nextTimerRefreshTime = 0f;
        gameObject.SetActive(false);
        GameMenuController.Instance?.NotifyClosed(gameObject);
        PauseCoordinator.Release(PauseOwner);
    }

    public void SelectTab(int tabIndex)
    {
        shopStatus.Reset();
        currentTab = Mathf.Clamp(tabIndex, 0, 3);
        if (IsOpen) Refresh();
    }

    private void OnClaimTask(int index)
    {
        if (service == null) return;
        service.TryClaimTask(index);
    }

    private void OnClaimSeal()
    {
        if (service == null) return;
        service.TryClaimSeal();
    }

    private void OnClaimAll()
    {
        if (service == null) return;
        service.TryClaimAllReady();
    }

    private void OnReroll()
    {
        if (service == null) return;
        service.TryRerollOmen();
    }

    private void OnClaimWeekly(int index)
    {
        if (service == null) return;
        service.TryClaimWeekly(index);
    }

    private void OnClaimMilestone(int index)
    {
        if (service == null) return;
        if (index < 0 || index >= RetentionMilestones.Definitions.Count) return;
        service.TryClaimMilestone(RetentionMilestones.Definitions[index].Id);
    }

    private void OnBuy(string entryId)
    {
        if (service == null || service.State == null) return;
        bool bought = service.TryBuy(entryId);
        RetentionShopEntryConfig entry = service.Config != null ? service.Config.FindShopEntry(entryId) : null;
        shopStatus.SetPurchaseResult(bought, service.LastActionReason,
            RetentionPanelModel.FormatSeedPurchaseMessage(entry, bought));
        ApplyShopStatus(RetentionPanelModel.BuildShopRows(service.State, service.Inventory));
    }

    public void Refresh()
    {
        if (service == null || service.State == null) return;
        RetentionState state = service.State;

        if (headerStonesLabel != null)
            headerStonesLabel.text = FormatStonesLinkLine(state);

        if (todayTab != null) todayTab.gameObject.SetActive(currentTab == 0);
        if (shopTab != null) shopTab.gameObject.SetActive(currentTab == 1);
        if (pathTab != null) pathTab.gameObject.SetActive(currentTab == 2);
        if (chronicleTab != null) chronicleTab.gameObject.SetActive(currentTab == 3);
        Color activeTabColor = new Color(0.24f, 0.2f, 0.12f, 0.95f);
        if (todayTabImage != null)
            todayTabImage.color = currentTab == 0 ? activeTabColor : CultivationUIFactory.PanelLight;
        if (shopTabImage != null)
            shopTabImage.color = currentTab == 1 ? activeTabColor : CultivationUIFactory.PanelLight;
        if (pathTabImage != null)
            pathTabImage.color = currentTab == 2 ? activeTabColor : CultivationUIFactory.PanelLight;
        if (chronicleTabImage != null)
            chronicleTabImage.color = currentTab == 3 ? activeTabColor : CultivationUIFactory.PanelLight;

        RefreshToday(state);
        RefreshShop(state);
        RefreshWeekly(state);
        RefreshChronicle(state);
    }

    private void RefreshChronicle(RetentionState state)
    {
        RetentionMilestoneRowModel[] rows = RetentionPanelModel.BuildMilestoneRows(state);
        for (int i = 0; i < milestoneRows.Count; i++)
        {
            MilestoneRowWidgets widgets = milestoneRows[i];
            if (i >= rows.Length)
            {
                widgets.ClaimButton.interactable = false;
                continue;
            }

            RetentionMilestoneRowModel row = rows[i];
            widgets.Title.text = row.Title;
            widgets.Progress.text = row.ProgressText;
            widgets.ClaimButton.interactable = row.CanClaim;
            if (widgets.ClaimLabel != null) widgets.ClaimLabel.text = row.ButtonLabel;
        }
    }

    private void RefreshWeekly(RetentionState state)
    {
        if (weeklyLegendLabel != null)
            weeklyLegendLabel.text = RetentionPanelModel.FormatWeeklyLegend();

        RetentionWeeklyRowModel[] rows = RetentionPanelModel.BuildWeeklyRows(state);
        for (int i = 0; i < weeklyRows.Count; i++)
        {
            WeeklyRowWidgets widgets = weeklyRows[i];
            if (i >= rows.Length)
            {
                widgets.ClaimButton.interactable = false;
                continue;
            }

            RetentionWeeklyRowModel row = rows[i];
            widgets.Title.text = FormatWeeklyLinkTitle(row);
            widgets.Progress.text = row.ProgressText;
            widgets.Reward.text = row.RewardText;
            if (widgets.Bar != null) widgets.Bar.value = row.Progress01;
            widgets.ClaimButton.interactable = row.CanClaim;
            if (widgets.ClaimLabel != null) widgets.ClaimLabel.text = row.ButtonLabel;
        }
    }

    private void RefreshToday(RetentionState state)
    {
        RetentionReturnSummary returnSummary = RetentionPanelModel.BuildReturnSummary(state);
        if (returnSummaryRoot != null)
        {
            bool showSummary = returnSummary != null;
            if (returnSummaryRoot.gameObject.activeSelf != showSummary)
                returnSummaryRoot.gameObject.SetActive(showSummary);
            if (showSummary)
            {
                if (returnSummaryLine1 != null) returnSummaryLine1.text = returnSummary.Line1;
                if (returnSummaryLine2 != null) returnSummaryLine2.text = returnSummary.Line2;
            }
        }

        if (omenNameLabel != null)
            omenNameLabel.text = FormatOmenLinkTitle(state);
        if (omenDescriptionLabel != null)
            omenDescriptionLabel.text = RetentionPanelModel.FormatOmenDescription(state);
        if (omenEffectLabel != null)
            omenEffectLabel.text = RetentionPanelModel.FormatOmenEffect(state);
        RefreshTimerLabel(DateTime.Now);
        if (clockWarningLabel != null)
            clockWarningLabel.text = RetentionPanelModel.FormatClockWarning(state);

        RetentionTaskRowModel[] rows = RetentionPanelModel.BuildTaskRows(state);
        for (int i = 0; i < taskRows.Count; i++)
        {
            TaskRowWidgets widgets = taskRows[i];
            if (i >= rows.Length)
            {
                widgets.ClaimButton.interactable = false;
                continue;
            }

            RetentionTaskRowModel row = rows[i];
            widgets.Title.text = FormatTaskLinkTitle(row);
            widgets.Progress.text = row.ProgressText;
            widgets.Reward.text = row.RewardText;
            if (widgets.Hint != null) widgets.Hint.text = row.Hint ?? string.Empty;
            if (widgets.Bar != null) widgets.Bar.value = row.Progress01;
            widgets.ClaimButton.interactable = row.CanClaim;
            if (widgets.ClaimLabel != null) widgets.ClaimLabel.text = row.ButtonLabel;
        }

        if (claimAllButton != null)
            claimAllButton.interactable = RetentionPanelModel.IsClaimAllEnabled(state);
        if (sealProgressLabel != null)
            sealProgressLabel.text = RetentionPanelModel.FormatSealProgress(state);
        if (sealReasonLabel != null)
            sealReasonLabel.text = RetentionPanelModel.FormatSealReason(state);
        if (sealButton != null)
            sealButton.interactable = state.CanClaimSeal;
        if (sealLabel != null)
            sealLabel.text = RetentionPanelModel.FormatSealButtonLabel(state);
        if (streakLabel != null)
            streakLabel.text = FormatStreakLinkLine(state);

        int cycleDay = RetentionPanelModel.GetStreakCycleDay(state);
        for (int i = 0; i < streakDots.Length; i++)
        {
            if (streakDots[i] == null) continue;
            bool marked = RetentionPanelModel.IsStreakDayMarked(state, i + 1);
            bool current = i + 1 == cycleDay;
            streakDots[i].color = marked
                ? CultivationUIFactory.Gold
                : current ? CultivationUIFactory.GoldDim : new Color(0.16f, 0.17f, 0.2f, 0.9f);
        }

        if (rerollButton != null)
            rerollButton.interactable = state.CanRerollOmen(out _);
        if (rerollLabel != null)
            rerollLabel.text = RetentionPanelModel.FormatRerollButton(state);
        if (rerollReasonLabel != null)
            rerollReasonLabel.text = FormatRerollReasonLink(state);
    }

    private void RefreshShop(RetentionState state)
    {
        if (shopStonesLabel != null)
            shopStonesLabel.text = FormatStonesLinkLine(state);

        RetentionShopRowModel[] rows = RetentionPanelModel.BuildShopRows(state, service.Inventory);

        for (int i = 0; i < shopRows.Count; i++)
        {
            ShopRowWidgets widgets = shopRows[i];
            if (i >= rows.Length)
            {
                widgets.BuyButton.interactable = false;
                continue;
            }

            RetentionShopRowModel row = rows[i];
            widgets.Title.text = FormatShopLinkTitle(row);
            widgets.Price.text = row.PriceText;
            widgets.Limit.text = row.LimitText;
            if (widgets.Hint != null) widgets.Hint.text = row.Hint ?? string.Empty;
            widgets.BuyButton.interactable = row.CanBuy;
            if (widgets.BuyLabel != null) widgets.BuyLabel.text = row.ButtonLabel;
        }

        ApplyShopStatus(rows);
    }

    private void ApplyShopStatus(RetentionShopRowModel[] rows)
    {
        if (shopStatusLabel == null) return;
        shopStatusLabel.text = RetentionPanelModel.FormatShopStatusMessage(shopStatus, rows);
        shopStatusLabel.color = RetentionPanelModel.IsShopStatusSuccess(shopStatus)
            ? CultivationUIFactory.Success
            : CultivationUIFactory.Danger;
    }

    private void RefreshTimerLabel(DateTime now)
    {
        if (omenTimerLabel == null) return;
        string text = RetentionPanelModel.FormatResetCountdown(now);
        if (text == lastTimerText) return;
        lastTimerText = text;
        omenTimerLabel.text = text;
    }
}
