using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Экран скиллов: вкладки «Техники» и «Пассивные», статусы изучения,
/// описание эффекта и назначение техники на панель быстрого доступа.
/// </summary>
[DisallowMultipleComponent]
public class SkillListUI : MonoBehaviour
{
    [Header("Размеры")]
    [SerializeField] private Vector2 windowSize = new Vector2(1040f, 640f);
    [SerializeField, Min(80f)] private float rowHeight = DefaultRowHeight;

    internal const float DefaultRowHeight = 124f;
    internal const float LeftColumnX = 88f;
    internal const float RightColumnWidth = 344f;
    internal const float ColumnGap = 8f;
    internal const float RightColumnMargin = 12f;
    internal const float DescriptionRightInset = RightColumnWidth + RightColumnMargin + ColumnGap;
    internal const float SlotButtonWidth = 160f;

    /// <summary>Ширина левой текстовой колонки при заданной ширине строки (без наезда на правую).</summary>
    internal static float ComputeDescriptionWidth(float rowWidth)
    {
        return Mathf.Max(180f, rowWidth - LeftColumnX - DescriptionRightInset);
    }

    private DaoSystem dao;
    private CultivationSystem cultivation;
    private PassiveSkillService passives;
    private CultivationAbilityBridge bridge;
    private DaoTreeUI tree;
    private Button treeButton;

    private RectTransform window;
    private RectTransform content;
    private SmoothScrollRect smoothScroll;
    private Image dim;
    private Button closeButton;
    private TextMeshProUGUI titleLabel;
    private DaoSettingsPanelUI host;
    private TextMeshProUGUI countLabel;
    private TextMeshProUGUI hintLabel;
    private float hintTimer;
    private Button[] tabButtons;
    private Image[] tabBackgrounds;
    private Button experimentalButton;
    private TextMeshProUGUI experimentalLabel;

    private int tabIndex;
    private bool showExperimental;

    private const string PauseOwner = "SkillListUI";

    public bool IsOpen { get; private set; }

    /// <summary>Собирает окно под указанным родителем (изначально скрыто).</summary>
    public void Build(DaoSystem daoSystem, CultivationSystem cultivationSystem,
        PassiveSkillService passiveService, CultivationAbilityBridge abilityBridge, Transform parent)
    {
        dao = daoSystem;
        cultivation = cultivationSystem;
        passives = passiveService;
        bridge = abilityBridge;

        var root = (RectTransform)transform;
        root.SetParent(parent, false);
        CultivationUIFactory.Stretch(root);

        dim = CultivationUIFactory.CreateImage("Dim", root, new Color(0f, 0f, 0f, 0.55f));
        CultivationUIFactory.Stretch(dim.rectTransform);
        dim.raycastTarget = true;

        var windowRect = CultivationUIFactory.CreateRect("Window", root);
        CultivationUIFactory.Place(windowRect, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
            Vector2.zero, windowSize);
        window = windowRect;

        var background = CultivationUIFactory.CreatePanel("Background", windowRect,
            new Color(0.07f, 0.08f, 0.1f, 0.97f));
        CultivationUIFactory.Stretch(background.rectTransform);

        titleLabel = CultivationUIFactory.CreateText("Title", windowRect, "Скиллы", 26f,
            CultivationUIFactory.Gold);
        CultivationUIFactory.Place(titleLabel.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(24f, -18f), new Vector2(300f, 32f));

        countLabel = CultivationUIFactory.CreateText("Count", windowRect, string.Empty, 14f,
            CultivationUIFactory.TextMuted);
        CultivationUIFactory.Place(countLabel.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(180f, -22f), new Vector2(560f, 24f));

        closeButton = CultivationUIFactory.CreateButton("Close", windowRect, "×",
            new Vector2(36f, 36f), Close, CultivationUIFactory.Danger, 22f);
        CultivationUIFactory.Place((RectTransform)closeButton.transform, new Vector2(1f, 1f), new Vector2(1f, 1f),
            new Vector2(-16f, -14f), new Vector2(36f, 36f));

        BuildTabs(windowRect);
        BuildScroll(windowRect);

        hintLabel = CultivationUIFactory.CreateText("Hint", windowRect, string.Empty, 14f,
            CultivationUIFactory.Gold, TextAlignmentOptions.Center);
        CultivationUIFactory.Place(hintLabel.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
            new Vector2(0f, 10f), new Vector2(windowSize.x - 60f, 26f));

        gameObject.SetActive(false);
        Subscribe();
    }

    private void Update()
    {
        if (hintTimer <= 0f) return;

        hintTimer -= Time.unscaledDeltaTime;
        if (hintTimer <= 0f && hintLabel != null) hintLabel.text = string.Empty;
    }

    private void OnDestroy()
    {
        ResumeGame();
        Unsubscribe();
    }

    private void BuildTabs(RectTransform parent)
    {
        tabButtons = new Button[2];
        tabBackgrounds = new Image[2];

        string[] labels = { "Техники", "Пассивные" };
        for (int i = 0; i < labels.Length; i++)
        {
            int captured = i;
            var button = CultivationUIFactory.CreateButton("Tab " + labels[i], parent, labels[i],
                new Vector2(180f, 40f), () => SelectTab(captured), CultivationUIFactory.Gold, 17f);
            CultivationUIFactory.Place((RectTransform)button.transform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(24f + i * 190f, -58f), new Vector2(180f, 40f));

            tabButtons[i] = button;
            tabBackgrounds[i] = button.GetComponent<Image>();
        }

        // Третья кнопка ведёт в древо Дао: список остаётся плоским, дерево — отдельный экран.
        var tree = CultivationUIFactory.CreateButton("Open Tree", parent, "Древо Дао",
            new Vector2(180f, 40f), OpenTree, CultivationUIFactory.Success, 17f);
        CultivationUIFactory.Place((RectTransform)tree.transform, new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(24f + labels.Length * 190f, -58f), new Vector2(180f, 40f));
        treeButton = tree;

        experimentalButton = CultivationUIFactory.CreateButton("Toggle Experimental", parent,
            "Эксперимент: показать", new Vector2(300f, 40f), ToggleExperimental,
            CultivationUIFactory.GoldDim, 14f);
        CultivationUIFactory.Place((RectTransform)experimentalButton.transform, new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(24f + (labels.Length + 1) * 190f, -58f), new Vector2(300f, 40f));
        experimentalLabel = experimentalButton.GetComponentInChildren<TextMeshProUGUI>(true);
    }

    private void ToggleExperimental()
    {
        showExperimental = !showExperimental;
        if (IsOpen) Rebuild();
    }

    /// <summary>
    /// Древо Дао открывается поверх списка скиллов, как из панели культивации:
    /// после закрытия дерева игрок возвращается обратно в «Скиллы», а не в игру.
    /// </summary>
    private void OpenTree()
    {
        if (host != null)
        {
            host.OpenTab(DaoSettingsTab.DaoTree);
            return;
        }

        if (tree == null)
        {
            ShowHint("Древо Дао недоступно: экран не собран.");
            return;
        }

        tree.OpenFromPanel();
    }

    /// <summary>Ссылка на экран дерева (задаёт CultivationUIRoot).</summary>
    public void SetTree(DaoTreeUI treeUi)
    {
        tree = treeUi;
        if (treeButton != null) treeButton.interactable = tree != null;
    }

    private void BuildScroll(RectTransform parent)
    {
        var scrollRect = CultivationUIFactory.CreateRect("Scroll", parent);
        CultivationUIFactory.Place(scrollRect, new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(24f, -108f), new Vector2(windowSize.x - 48f, windowSize.y - 136f));

        var scroll = scrollRect.gameObject.AddComponent<SmoothScrollRect>();
        scroll.horizontal = false;
        scroll.vertical = true;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 0f;
        scroll.inertia = true;
        scroll.decelerationRate = 0.135f;

        var viewport = CultivationUIFactory.CreateRect("Viewport", scrollRect);
        viewport.anchorMin = Vector2.zero;
        viewport.anchorMax = Vector2.one;
        viewport.pivot = new Vector2(0.5f, 0.5f);
        viewport.offsetMin = Vector2.zero;
        viewport.offsetMax = new Vector2(-24f, 0f);
        var viewportImage = viewport.gameObject.AddComponent<Image>();
        viewportImage.color = new Color(0f, 0f, 0f, 0.001f);
        viewport.gameObject.AddComponent<RectMask2D>();

        content = CultivationUIFactory.CreateRect("Content", viewport);
        content.anchorMin = new Vector2(0f, 1f);
        content.anchorMax = new Vector2(1f, 1f);
        content.pivot = new Vector2(0.5f, 1f);
        content.anchoredPosition = Vector2.zero;
        content.sizeDelta = Vector2.zero;

        var layout = content.gameObject.AddComponent<VerticalLayoutGroup>();
        layout.spacing = 8f;
        layout.padding = new RectOffset(4, 4, 4, 4);
        layout.childAlignment = TextAnchor.UpperCenter;
        layout.childControlHeight = false;
        layout.childControlWidth = true;
        layout.childForceExpandHeight = false;
        layout.childForceExpandWidth = true;

        var fitter = content.gameObject.AddComponent<ContentSizeFitter>();
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        scroll.viewport = viewport;
        scroll.content = content;
        BuildVerticalScrollbar(scrollRect, scroll);
        smoothScroll = scroll;
    }

    /// <summary>Видимая полоса прокрутки со стрелками направления и ползунком позиции.</summary>
    private static void BuildVerticalScrollbar(RectTransform scrollRoot, ScrollRect scroll)
    {
        var scrollbarRect = CultivationUIFactory.CreateRect("Scrollbar", scrollRoot);
        scrollbarRect.anchorMin = new Vector2(1f, 0f);
        scrollbarRect.anchorMax = new Vector2(1f, 1f);
        scrollbarRect.pivot = new Vector2(1f, 0.5f);
        scrollbarRect.anchoredPosition = new Vector2(-2f, 0f);
        scrollbarRect.sizeDelta = new Vector2(16f, 0f);

        var background = scrollbarRect.gameObject.AddComponent<Image>();
        background.sprite = CultivationUIFactory.RoundedSprite;
        background.type = Image.Type.Sliced;
        background.color = new Color(0.04f, 0.05f, 0.07f, 0.9f);
        background.raycastTarget = true;

        var sliding = CultivationUIFactory.CreateRect("Sliding Area", scrollbarRect);
        sliding.anchorMin = Vector2.zero;
        sliding.anchorMax = Vector2.one;
        sliding.pivot = new Vector2(0.5f, 0.5f);
        sliding.offsetMin = new Vector2(3f, 20f);
        sliding.offsetMax = new Vector2(-3f, -20f);

        var handleRect = CultivationUIFactory.CreateRect("Handle", sliding);
        CultivationUIFactory.Stretch(handleRect);
        var handle = handleRect.gameObject.AddComponent<Image>();
        handle.sprite = CultivationUIFactory.RoundedSprite;
        handle.type = Image.Type.Sliced;
        handle.color = new Color(0.78f, 0.64f, 0.36f, 0.95f);
        handle.raycastTarget = true;

        var scrollbar = scrollbarRect.gameObject.AddComponent<Scrollbar>();
        scrollbar.handleRect = handleRect;
        scrollbar.targetGraphic = handle;
        scrollbar.direction = Scrollbar.Direction.BottomToTop;
        scrollbar.transition = Selectable.Transition.ColorTint;

        CreateScrollArrow(scrollbarRect, "Up", "▲", new Vector2(0.5f, 1f), new Vector2(0f, -2f), new Vector2(0.5f, 1f));
        CreateScrollArrow(scrollbarRect, "Down", "▼", new Vector2(0.5f, 0f), new Vector2(0f, 2f), new Vector2(0.5f, 0f));

        scroll.verticalScrollbar = scrollbar;
        scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
        scroll.verticalScrollbarSpacing = 0f;
    }

    private static void CreateScrollArrow(RectTransform parent, string name, string glyph,
        Vector2 anchor, Vector2 position, Vector2 pivot)
    {
        TextMeshProUGUI label = CultivationUIFactory.CreateText(name, parent, glyph, 11f,
            CultivationUIFactory.GoldDim, TextAlignmentOptions.Center);
        CultivationUIFactory.Place(label.rectTransform, anchor, pivot, position, new Vector2(16f, 16f));
    }

    public void Open()
    {
        if (host != null)
        {
            host.OpenTab(DaoSettingsTab.Techniques);
            return;
        }

        IsOpen = true;
        gameObject.SetActive(true);
        GameMenuController.Instance?.OpenPanel(gameObject);
        transform.SetAsLastSibling();
        PauseGame();
        Rebuild();
        ResetScrollToTop();
    }

    public void Close()
    {
        if (host != null)
        {
            if (host.IsOpen) host.Close();
            else CloseHosted();
            return;
        }

        if (!IsOpen) return;

        if (tree != null && tree.IsOpen) tree.Close();

        IsOpen = false;
        gameObject.SetActive(false);
        GameMenuController.Instance?.NotifyClosed(gameObject);
        ResumeGame();
    }

    /// <summary>Открытие из панели культивации: родитель держит паузу, владелец тоже регистрируется.</summary>
    public void OpenFromPanel()
    {
        if (host != null)
        {
            host.OpenTab(DaoSettingsTab.Techniques);
            return;
        }

        IsOpen = true;
        gameObject.SetActive(true);
        GameMenuController.Instance?.OpenPanel(gameObject);
        transform.SetAsLastSibling();
        PauseGame();
        Rebuild();
        ResetScrollToTop();
    }

    /// <summary>Встраивает экран скиллов вкладкой в «Настройки Дао» (без своего затемнения/окна/паузы).</summary>
    public void AttachToHost(RectTransform hostContent, DaoSettingsPanelUI hostPanel)
    {
        host = hostPanel;

        var root = (RectTransform)transform;
        root.SetParent(hostContent, false);
        CultivationUIFactory.Stretch(root);

        if (dim != null) dim.gameObject.SetActive(false);
        if (closeButton != null) closeButton.gameObject.SetActive(false);
        if (titleLabel != null) titleLabel.gameObject.SetActive(false);

        IsOpen = false;
        gameObject.SetActive(false);
    }

    internal void OpenHosted()
    {
        IsOpen = true;
        if (!gameObject.activeSelf) gameObject.SetActive(true);
        Rebuild();
        ResetScrollToTop();
    }

    internal void CloseHosted()
    {
        IsOpen = false;
        if (gameObject.activeSelf) gameObject.SetActive(false);
    }

    private void PauseGame()
    {
        PauseCoordinator.Acquire(PauseOwner);
    }

    private void ResumeGame()
    {
        PauseCoordinator.Release(PauseOwner);
    }

    public void Toggle()
    {
        if (IsOpen) Close();
        else Open();
    }

    public void SelectTab(int index)
    {
        int nextTab = Mathf.Clamp(index, 0, 1);
        bool changed = nextTab != tabIndex;
        tabIndex = nextTab;
        RefreshTabColors();
        if (!IsOpen) return;

        Rebuild();
        if (changed) ResetScrollToTop();
    }

    private void ResetScrollToTop()
    {
        if (smoothScroll != null) smoothScroll.ResetToTop(true);
    }

    private void Rebuild()
    {
        if (content == null || dao == null) return;

        CultivationUIFactory.DestroyChildren(content);
        RefreshTabColors();

        List<TechniqueData> all = dao.GetAllTechniques();
        int shown = 0;
        int shownExperimental = 0;
        int hiddenExperimental = 0;

        for (int i = 0; i < all.Count; i++)
        {
            TechniqueData technique = all[i];
            if (technique == null) continue;

            bool passive = technique.Kind == TechniqueKind.Passive;
            if (passive != (tabIndex == 1)) continue;

            if (DaoProgressionModel.IsExperimentalTechnique(technique))
            {
                if (!showExperimental)
                {
                    hiddenExperimental++;
                    continue;
                }
                shownExperimental++;
            }
            else
            {
                shown++;
            }

            BuildRow(technique);
        }

        if (countLabel != null)
        {
            string label = tabIndex == 0 ? "Активные техники: " + shown : "Пассивные скиллы: " + shown;
            if (showExperimental && shownExperimental > 0)
                label += " · эксперимент: " + shownExperimental;
            else if (hiddenExperimental > 0)
                label += " · скрыто эксперимент.: " + hiddenExperimental;
            countLabel.text = label;
        }

        int experimentalInTab = shownExperimental + hiddenExperimental;
        if (experimentalLabel != null)
        {
            experimentalLabel.text = "Эксперимент (" + experimentalInTab + "): " +
                                     (showExperimental ? "скрыть" : "показать");
        }

        if (smoothScroll != null) smoothScroll.RefreshBounds();
    }

    private void BuildRow(TechniqueData technique)
    {
        var rowRect = CultivationUIFactory.CreateRect("Skill " + technique.TechniqueId, content);
        rowRect.sizeDelta = new Vector2(0f, rowHeight);
        var layoutElement = rowRect.gameObject.AddComponent<LayoutElement>();
        layoutElement.preferredHeight = rowHeight;

        var background = CultivationUIFactory.CreateImage("Background", rowRect,
            new Color(0.1f, 0.11f, 0.14f, 0.95f));
        CultivationUIFactory.Stretch(background.rectTransform);

        bool learned = dao != null && dao.HasLearnedTechnique(technique);
        bool passive = technique.Kind == TechniqueKind.Passive;
        bool passiveActive = passive && passives != null && passives.IsPassiveActive(technique);
        DaoTechniqueStatus techStatus = passive ? null : DaoProgressionModel.DescribeTechnique(dao, technique);
        bool highlighted = learned || (techStatus != null && techStatus.Tone == DaoTechniqueTone.Available) || passiveActive;
        Color accent = learned || passiveActive ? CultivationUIFactory.Gold : CultivationUIFactory.GoldDim;
        CultivationUIFactory.AddGoldBorder(background, highlighted ? 0.75f : 0.3f, 1.2f);

        var icon = CultivationUIFactory.CreateImage("Icon", rowRect,
            technique.Icon != null ? Color.white : DaoTypeInfo.GetColor(technique.DaoType),
            technique.Icon, false);
        CultivationUIFactory.Place(icon.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
            new Vector2(12f, 0f), new Vector2(64f, 64f));

        string techniqueLink = CodexRichText.Link(CodexIds.Technique(technique.TechniqueId), technique.DisplayName);
        var name = CultivationUIFactory.CreateText("Name", rowRect, techniqueLink, 18f,
            CultivationUIFactory.TextMain, TextAlignmentOptions.MidlineLeft);
        PlaceLeftColumn(name.rectTransform, 8f, 24f);
        name.overflowMode = TextOverflowModes.Ellipsis;
        CodexLinkBinder.Attach(name);

        string school = DaoTypeInfo.GetDisplayName(technique.DaoType) + " · " + technique.GetKindName();
        var sub = CultivationUIFactory.CreateText("School", rowRect,
            CodexRichText.Link(CodexIds.Dao(technique.DaoType), school), 13f,
            CultivationUIFactory.TextMuted, TextAlignmentOptions.MidlineLeft);
        PlaceLeftColumn(sub.rectTransform, 33f, 18f);
        sub.overflowMode = TextOverflowModes.Ellipsis;
        CodexLinkBinder.Attach(sub);

        string foreignDao = BuildForeignDaoWarning(technique);
        string descriptionText = string.IsNullOrEmpty(foreignDao)
            ? technique.Description ?? string.Empty
            : foreignDao + (string.IsNullOrEmpty(technique.Description) ? string.Empty : "\n" + technique.Description);

        float descriptionTop = 54f;
        float descriptionHeight = Mathf.Max(40f, rowHeight - descriptionTop - 8f);
        var description = CultivationUIFactory.CreateText("Description", rowRect, descriptionText,
            12.5f, string.IsNullOrEmpty(foreignDao) ? CultivationUIFactory.TextMuted : CultivationUIFactory.GoldDim,
            TextAlignmentOptions.TopLeft);
        PlaceLeftColumn(description.rectTransform, descriptionTop, descriptionHeight);
        description.textWrappingMode = TextWrappingModes.Normal;
        description.overflowMode = TextOverflowModes.Ellipsis;
        description.maxVisibleLines = 3;
        description.lineSpacing = 0f;

        string statusText = passive ? BuildPassiveStatus(technique, passiveActive) : techStatus.Text;
        Color statusColor = passive
            ? (passiveActive ? CultivationUIFactory.Success : CultivationUIFactory.Danger)
            : ToneToColor(techStatus.Tone);
        var status = CultivationUIFactory.CreateText("Status", rowRect, statusText, 13f, statusColor,
            TextAlignmentOptions.TopRight);
        CultivationUIFactory.Place(status.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f),
            new Vector2(-RightColumnMargin, -6f), new Vector2(RightColumnWidth, 20f));
        status.overflowMode = TextOverflowModes.Ellipsis;

        var info = CultivationUIFactory.CreateText("Info", rowRect, BuildEffect(technique), 12.5f,
            accent, TextAlignmentOptions.TopRight);
        CultivationUIFactory.Place(info.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f),
            new Vector2(-RightColumnMargin, -27f), new Vector2(RightColumnWidth, 30f));
        info.textWrappingMode = TextWrappingModes.Normal;
        info.overflowMode = TextOverflowModes.Ellipsis;
        info.maxVisibleLines = 2;

        if (technique.Kind == TechniqueKind.Passive) return;

        BuildLearnControl(technique, rowRect, techStatus);
        BuildAssignControls(technique, rowRect, learned);
    }

    /// <summary>Левая текстовая колонка: растягивается по ширине, не заходя в правую колонку кнопок/статуса.</summary>
    private static void PlaceLeftColumn(RectTransform rect, float top, float height)
    {
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(1f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.offsetMin = new Vector2(LeftColumnX, -top - height);
        rect.offsetMax = new Vector2(-DescriptionRightInset, -top);
    }

    private static Color ToneToColor(DaoTechniqueTone tone)
    {
        switch (tone)
        {
            case DaoTechniqueTone.Learned: return CultivationUIFactory.Success;
            case DaoTechniqueTone.Available: return CultivationUIFactory.Gold;
            default: return CultivationUIFactory.Danger;
        }
    }

    /// <summary>Кнопка «Изучить»: доступна, когда требования и очки позволяют (GetUnlockBlockReason пуст).</summary>
    private void BuildLearnControl(TechniqueData technique, RectTransform rowRect, DaoTechniqueStatus status)
    {
        if (status == null || status.Learned) return;
        if (technique.Kind == TechniqueKind.Passive) return;

        var learn = CultivationUIFactory.CreateButton("Learn", rowRect, "Изучить",
            new Vector2(84f, 26f), () => Learn(technique), CultivationUIFactory.Success, 12f);
        CultivationUIFactory.Place((RectTransform)learn.transform, new Vector2(1f, 0f), new Vector2(1f, 0f),
            new Vector2(-RightColumnMargin, 6f), new Vector2(84f, 26f));
        learn.interactable = status.CanLearn;
    }

    private void Learn(TechniqueData technique)
    {
        if (dao == null || technique == null) return;

        string reason = dao.GetUnlockBlockReason(technique);
        if (!string.IsNullOrEmpty(reason))
        {
            ShowHint(technique.DisplayName + ": " + reason);
            return;
        }

        if (dao.TryUnlockTechnique(technique))
        {
            int cost = technique.UnlockCost;
            ShowHint("Изучено: " + technique.DisplayName + (cost > 0 ? " (−" + cost + " очк.)" : " (бесплатно)"));
        }
        else
        {
            ShowHint("Не удалось изучить: " + technique.DisplayName);
        }

        if (IsOpen) Rebuild();
    }

    /// <summary>
    /// Слоты 4 и 5 явными кнопками с пометкой «занято: X» и снятие. Пассив в слот не кладётся;
    /// Block — щит на игроке (Self), поэтому назначается как обычная техника.
    /// </summary>
    private void BuildAssignControls(TechniqueData technique, RectTransform rowRect, bool learned)
    {
        if (technique.Kind == TechniqueKind.Passive ||
            (technique.Kind == TechniqueKind.Block && technique.Power <= 0))
        {
            string noteText = technique.Kind == TechniqueKind.Passive
                ? "Пассивная техника"
                : "Щит не настроен (power = 0)";
            var note = CultivationUIFactory.CreateText("AssignNote", rowRect, noteText,
                13f, CultivationUIFactory.Danger, TextAlignmentOptions.BottomRight);
            CultivationUIFactory.Place(note.rectTransform, new Vector2(1f, 0f), new Vector2(1f, 0f),
                new Vector2(-RightColumnMargin, 8f), new Vector2(RightColumnWidth, 26f));
            return;
        }

        // Слоты 4–5 в правой колонке: две кнопки в один ряд, под ними «Изучить»/«Снять».
        for (int slot = 3; slot < AbilitySystem.SlotCount; slot++)
        {
            int captured = slot;
            TechniqueData occupant = bridge != null ? bridge.GetAssignedTechnique(slot) : null;
            bool mine = occupant == technique;
            string label = mine
                ? "В слоте " + (slot + 1)
                : "В слот " + (slot + 1) + (occupant != null ? " (занято)" : string.Empty);

            var button = CultivationUIFactory.CreateButton("AssignSlot" + (slot + 1), rowRect, label,
                new Vector2(SlotButtonWidth, 26f), () => Assign(technique, captured), CultivationUIFactory.Gold, 12f);
            float x = slot == 3
                ? -(RightColumnMargin + SlotButtonWidth + 6f)
                : -RightColumnMargin;
            CultivationUIFactory.Place((RectTransform)button.transform, new Vector2(1f, 0f), new Vector2(1f, 0f),
                new Vector2(x, 36f), new Vector2(SlotButtonWidth, 26f));
            button.interactable = bridge != null && learned && !mine;
            TextMeshProUGUI labelText = button.GetComponentInChildren<TextMeshProUGUI>(true);
            if (labelText != null) labelText.overflowMode = TextOverflowModes.Ellipsis;
        }

        var unassign = CultivationUIFactory.CreateButton("Unassign", rowRect, "Снять",
            new Vector2(84f, 26f), () => Unassign(technique), CultivationUIFactory.Danger, 12f);
        CultivationUIFactory.Place((RectTransform)unassign.transform, new Vector2(1f, 0f), new Vector2(1f, 0f),
            new Vector2(-102f, 6f), new Vector2(84f, 26f));
        unassign.interactable = bridge != null && learned && IsAssigned(technique);
    }

    /// <summary>
    /// Техника другой школы теперь работает без смены активного Дао; строка лишь поясняет,
    /// какому пути копятся очки медитации и где меняют активный путь.
    /// </summary>
    private string BuildForeignDaoWarning(TechniqueData technique)
    {
        if (technique.Kind == TechniqueKind.Passive || dao == null || !dao.ActiveDao.HasValue) return string.Empty;
        if (dao.ActiveDao.Value == technique.DaoType) return string.Empty;

        return "Школа " + DaoTypeInfo.GetDisplayName(technique.DaoType) + " · активный Дао: " +
               DaoTypeInfo.GetDisplayName(dao.ActiveDao.Value) + " (сменить — у Алтаря, E)";
    }

    private bool IsAssigned(TechniqueData technique)
    {
        if (bridge == null || technique == null) return false;

        for (int slot = 3; slot < AbilitySystem.SlotCount; slot++)
        {
            if (bridge.GetAssignedTechnique(slot) == technique) return true;
        }
        return false;
    }

    private static string Shorten(string value)
    {
        if (string.IsNullOrEmpty(value)) return "?";
        return value.Length <= 14 ? value : value.Substring(0, 13) + "…";
    }

    private string BuildPassiveStatus(TechniqueData technique, bool passiveActive)
    {
        if (passiveActive) return "Активна";
        if (passives != null)
        {
            string reason = passives.GetInactiveReason(technique);
            if (!string.IsNullOrEmpty(reason)) return reason;
        }
        return "Неактивна";
    }

    private string BuildEffect(TechniqueData technique)
    {
        if (technique.Kind == TechniqueKind.Passive)
            return DescribePassive(technique.PassiveEffect, technique.PassiveValue);

        string effect = "Ци " + technique.QiCost + "   ·   КД " + technique.Cooldown.ToString("0.#") + " с";
        if (technique.Kind == TechniqueKind.Block && technique.Power > 0)
            effect += "   ·   щит " + technique.Power;
        else if (technique.Power > 0)
            effect += "   ·   сила " + technique.Power;

        string requirements = "Дао " + technique.RequiredDaoLevel + " ур.   ·   реалм " +
                              (technique.RequiredRealmIndex + 1);
        return effect + "\n" + requirements;
    }

    private static string DescribePassive(PassiveEffectKind kind, float value)
    {
        int percent = Mathf.RoundToInt(Mathf.Abs(value) * 100f);
        string sign = value >= 0f ? "+" : "−";

        switch (kind)
        {
            case PassiveEffectKind.MaxHealthPercent: return sign + percent + "% к максимуму HP";
            case PassiveEffectKind.QiRegenPercent: return sign + percent + "% к регену Ци";
            case PassiveEffectKind.MaxQiPercent: return sign + percent + "% к максимуму Ци";
            case PassiveEffectKind.SpellPowerPercent: return sign + percent + "% к силе техник";
            case PassiveEffectKind.MeleeDamagePercent: return sign + percent + "% к урону оружием";
            case PassiveEffectKind.DamageReductionPercent: return "−" + percent + "% получаемого урона";
            case PassiveEffectKind.ComprehensionGainPercent: return sign + percent + "% к Прозрению";
            case PassiveEffectKind.AlchemySuccessPercent: return sign + percent + "% к успеху алхимии";
            default: return string.Empty;
        }
    }

    private void Assign(TechniqueData technique, int slotIndex = -1)
    {
        if (bridge == null || technique == null) return;

        if (dao != null && !dao.HasLearnedTechnique(technique))
        {
            ShowHint("Сначала изучите технику: " + technique.DisplayName + ".");
            return;
        }

        TechniqueData occupant = slotIndex >= 3 ? bridge.GetAssignedTechnique(slotIndex) : null;
        if (occupant != null && occupant != technique)
            ShowHint("Слот " + (slotIndex + 1) + " занят: " + occupant.DisplayName + ". Нажмите ещё раз, чтобы заменить.");

        bridge.AssignTechnique(technique, slotIndex);
        ShowHint(bridge.LastAssignMessage);
        if (IsOpen) Rebuild();
    }

    private void Unassign(TechniqueData technique)
    {
        if (bridge == null || technique == null) return;

        for (int slot = 3; slot < AbilitySystem.SlotCount; slot++)
        {
            if (bridge.GetAssignedTechnique(slot) != technique) continue;
            bridge.UnassignTechnique(slot);
            ShowHint(bridge.LastAssignMessage);
            if (IsOpen) Rebuild();
            return;
        }
    }

    private void ShowHint(string message)
    {
        if (hintLabel == null) return;
        hintLabel.text = message;
        hintTimer = 4f;
    }

    private void RefreshTabColors()
    {
        if (tabBackgrounds == null) return;

        for (int i = 0; i < tabBackgrounds.Length; i++)
        {
            if (tabBackgrounds[i] == null) continue;
            tabBackgrounds[i].color = i == tabIndex
                ? new Color(0.28f, 0.23f, 0.14f, 1f)
                : CultivationUIFactory.PanelLight;
        }
    }

    private void Subscribe()
    {
        if (dao != null)
        {
            dao.OnTechniqueLearned -= HandleTechniqueChanged;
            dao.OnTechniqueLearned += HandleTechniqueChanged;
            dao.OnDaoLevelChanged -= HandleDaoLevelChanged;
            dao.OnDaoLevelChanged += HandleDaoLevelChanged;
        }

        if (passives != null)
        {
            passives.OnModifiersChanged -= HandleModifiersChanged;
            passives.OnModifiersChanged += HandleModifiersChanged;
        }
    }

    private void Unsubscribe()
    {
        if (dao != null)
        {
            dao.OnTechniqueLearned -= HandleTechniqueChanged;
            dao.OnDaoLevelChanged -= HandleDaoLevelChanged;
        }

        if (passives != null)
            passives.OnModifiersChanged -= HandleModifiersChanged;
    }

    private void HandleTechniqueChanged(TechniqueData technique)
    {
        if (IsOpen) Rebuild();
    }

    private void HandleDaoLevelChanged(DaoType type, int level)
    {
        if (IsOpen) Rebuild();
    }

    private void HandleModifiersChanged()
    {
        if (IsOpen) Rebuild();
    }
}
