using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Модальная панель «Библиотека знаний»: поиск, категории, прокручиваемый список статей
/// и текст выбранной статьи со ссылками. Открывается по клику на ссылку Codex.
/// Управляет паузой через PauseCoordinator и стеком Esc через GameMenuController.
/// </summary>
[DisallowMultipleComponent]
public class CodexPanelUI : MonoBehaviour
{
    private const string PauseOwner = "CodexPanelUI";
    public const int SortingOrder = 600;
    private const float WindowWidth = 1000f;
    private const float WindowHeight = 650f;

    private static CodexPanelUI instance;
    private static int lastOpenFrame = -1;

    private readonly List<string> history = new List<string>();
    private readonly List<Image> categoryBackgrounds = new List<Image>();
    private readonly List<CodexCategory?> categoryValues = new List<CodexCategory?>();

    private RectTransform listContent;
    private ScrollRect listScroll;
    private ScrollRect articleScroll;
    private TMP_InputField searchField;
    private TextMeshProUGUI resultCountLabel;
    private TextMeshProUGUI titleLabel;
    private TextMeshProUGUI metaLabel;
    private TextMeshProUGUI articleText;
    private CodexLinkBinder articleBinder;
    private bool built;

    private CodexCategory? selectedCategory;
    private string searchQuery = string.Empty;
    private string currentEntryId = string.Empty;

    public static CodexPanelUI Instance => instance;
    public static bool IsPanelOpen => instance != null && instance.IsOpen;
    public static string CurrentEntryId => instance != null ? instance.currentEntryId : string.Empty;

    public bool IsOpen { get; private set; }
    public string ActiveCategoryName => selectedCategory.HasValue
        ? CodexCategoryInfo.GetDisplayName(selectedCategory.Value)
        : CodexPanelModel.AllCategoriesLabel;

    /// <summary>Открывает панель и (если передан id) показывает статью.</summary>
    public static void Open(string codexId = null)
    {
        CodexPanelUI panel = EnsureInstance();
        if (panel != null) panel.OpenInternal(codexId);
    }

    /// <summary>Закрывает открытую панель; безопасно, если панель ещё не создана.</summary>
    public static void CloseIfOpen()
    {
        if (instance != null && instance.IsOpen) instance.Close();
    }

    private static CodexPanelUI EnsureInstance()
    {
        if (instance != null) return instance;

        var go = new GameObject("Codex Panel Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        go.layer = 5;

        Canvas canvas = go.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = SortingOrder;

        CanvasScaler scaler = go.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        CultivationUIFactory.EnsureEventSystem();

        var ui = go.AddComponent<CodexPanelUI>();
        ui.Build(canvas);
        instance = ui;
        return ui;
    }

    private void Build(Canvas canvas)
    {
        if (built) return;
        built = true;

        var root = CultivationUIFactory.CreateRect("Codex Root", canvas.transform);
        CultivationUIFactory.Stretch(root);

        Image dim = CultivationUIFactory.CreateImage("Dim", root, new Color(0.02f, 0.02f, 0.03f, 0.82f));
        CultivationUIFactory.Stretch(dim.rectTransform);
        dim.raycastTarget = true;

        Image windowImage = CultivationUIFactory.CreatePanel("Window", root,
            new Color(0.05f, 0.055f, 0.07f, 0.98f));
        CultivationUIFactory.Place(windowImage.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
            Vector2.zero, new Vector2(WindowWidth, WindowHeight));
        RectTransform window = windowImage.rectTransform;

        TextMeshProUGUI panelTitle = CultivationUIFactory.CreateText("Title", window,
            CodexPanelModel.PanelTitle, 30f, CultivationUIFactory.Gold, TextAlignmentOptions.TopLeft);
        Place(panelTitle.rectTransform, 28f, 16f, 480f, 40f);

        Button closeButton = CultivationUIFactory.CreateButton("Close", window, "×", new Vector2(38f, 34f),
            Close, CultivationUIFactory.Danger, 22f);
        CultivationUIFactory.Place((RectTransform)closeButton.transform, new Vector2(1f, 1f), new Vector2(1f, 1f),
            new Vector2(-16f, -14f), new Vector2(38f, 34f));

        Button backButton = CultivationUIFactory.CreateButton("Back", window, "← Назад", new Vector2(96f, 32f),
            Back, CultivationUIFactory.GoldDim, 14f);
        CultivationUIFactory.Place((RectTransform)backButton.transform, new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(28f, -62f), new Vector2(96f, 32f));

        BuildSearchField(window);

        resultCountLabel = CultivationUIFactory.CreateText("Count", window, string.Empty, 12f,
            CultivationUIFactory.TextMuted, TextAlignmentOptions.MidlineLeft);
        CultivationUIFactory.Place(resultCountLabel.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(568f, -64f), new Vector2(400f, 26f));

        BuildCategoryPanel(window);
        BuildListPanel(window);
        BuildArticlePanel(window);

        gameObject.SetActive(false);
    }

    private void BuildSearchField(RectTransform parent)
    {
        Image background = CultivationUIFactory.CreateImage("Search", parent,
            new Color(0.09f, 0.1f, 0.13f, 0.95f));
        CultivationUIFactory.Place(background.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(136f, -62f), new Vector2(420f, 32f));
        background.raycastTarget = true;

        var inputField = background.gameObject.AddComponent<TMP_InputField>();

        RectTransform textArea = CultivationUIFactory.CreateRect("Text Area", background.rectTransform);
        CultivationUIFactory.Stretch(textArea);
        textArea.offsetMin = new Vector2(10f, 4f);
        textArea.offsetMax = new Vector2(-10f, -4f);
        textArea.gameObject.AddComponent<RectMask2D>();

        TextMeshProUGUI placeholder = CultivationUIFactory.CreateText("Placeholder", textArea,
            "Поиск по библиотеке…", 14f, CultivationUIFactory.TextMuted, TextAlignmentOptions.MidlineLeft);
        CultivationUIFactory.Stretch(placeholder.rectTransform);
        placeholder.raycastTarget = false;

        TextMeshProUGUI inputText = CultivationUIFactory.CreateText("Text", textArea,
            string.Empty, 14f, CultivationUIFactory.TextMain, TextAlignmentOptions.MidlineLeft);
        CultivationUIFactory.Stretch(inputText.rectTransform);
        inputText.raycastTarget = false;
        inputText.richText = false;

        inputField.textViewport = textArea;
        inputField.textComponent = inputText;
        inputField.placeholder = placeholder;
        inputField.targetGraphic = background;
        inputField.transition = Selectable.Transition.None;
        inputField.lineType = TMP_InputField.LineType.SingleLine;
        inputField.characterLimit = 60;
        if (CultivationUIFactory.Font != null) inputField.fontAsset = CultivationUIFactory.Font;
        inputField.onValueChanged.AddListener(HandleSearchChanged);
        searchField = inputField;
    }

    private void BuildCategoryPanel(RectTransform parent)
    {
        var panelRect = CultivationUIFactory.CreateRect("Categories", parent);
        CultivationUIFactory.Place(panelRect, new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(28f, -106f), new Vector2(190f, 516f));

        Image background = CultivationUIFactory.CreatePanel("Background", panelRect,
            new Color(0.06f, 0.065f, 0.085f, 0.92f));
        CultivationUIFactory.Stretch(background.rectTransform);
        background.raycastTarget = false;

        var values = new List<CodexCategory?> { null };
        for (int i = 0; i < CodexCategoryInfo.All.Length; i++)
            values.Add(CodexCategoryInfo.All[i]);

        for (int i = 0; i < values.Count; i++)
        {
            CodexCategory? captured = values[i];
            string label = captured.HasValue
                ? CodexCategoryInfo.GetDisplayName(captured.Value)
                : CodexPanelModel.AllCategoriesLabel;
            Button button = CultivationUIFactory.CreateButton("Category " + label, panelRect, label,
                new Vector2(174f, 28f), () => SelectCategory(captured), CultivationUIFactory.GoldDim, 13f);
            CultivationUIFactory.Place((RectTransform)button.transform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(8f, -8f - i * 31f), new Vector2(174f, 28f));

            categoryBackgrounds.Add(button.targetGraphic as Image);
            categoryValues.Add(captured);
        }
        RefreshCategoryColors();
    }

    private void BuildListPanel(RectTransform parent)
    {
        var scrollRect = CultivationUIFactory.CreateRect("Article List", parent);
        CultivationUIFactory.Place(scrollRect, new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(230f, -106f), new Vector2(270f, 516f));

        Image background = scrollRect.gameObject.AddComponent<Image>();
        background.sprite = CultivationUIFactory.RoundedSprite;
        background.type = Image.Type.Sliced;
        background.color = new Color(0.06f, 0.065f, 0.085f, 0.92f);
        background.raycastTarget = true;

        var scroll = scrollRect.gameObject.AddComponent<ScrollRect>();
        scroll.horizontal = false;
        scroll.vertical = true;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 30f;

        var viewport = CultivationUIFactory.CreateRect("Viewport", scrollRect);
        CultivationUIFactory.Stretch(viewport);
        viewport.offsetMin = new Vector2(4f, 4f);
        viewport.offsetMax = new Vector2(-4f, -4f);
        var viewportImage = viewport.gameObject.AddComponent<Image>();
        viewportImage.color = new Color(0f, 0f, 0f, 0.001f);
        viewportImage.raycastTarget = true;
        viewport.gameObject.AddComponent<RectMask2D>();

        listContent = CultivationUIFactory.CreateRect("Content", viewport);
        listContent.anchorMin = new Vector2(0f, 1f);
        listContent.anchorMax = new Vector2(1f, 1f);
        listContent.pivot = new Vector2(0.5f, 1f);
        listContent.anchoredPosition = Vector2.zero;
        listContent.sizeDelta = Vector2.zero;

        var layout = listContent.gameObject.AddComponent<VerticalLayoutGroup>();
        layout.spacing = 2f;
        layout.padding = new RectOffset(2, 2, 2, 2);
        layout.childAlignment = TextAnchor.UpperCenter;
        layout.childControlHeight = false;
        layout.childControlWidth = true;
        layout.childForceExpandHeight = false;
        layout.childForceExpandWidth = true;

        var fitter = listContent.gameObject.AddComponent<ContentSizeFitter>();
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        scroll.viewport = viewport;
        scroll.content = listContent;
        listScroll = scroll;
    }

    private void BuildArticlePanel(RectTransform parent)
    {
        var panelRect = CultivationUIFactory.CreateRect("Article", parent);
        CultivationUIFactory.Place(panelRect, new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(512f, -106f), new Vector2(460f, 516f));

        Image background = CultivationUIFactory.CreatePanel("Background", panelRect,
            new Color(0.06f, 0.065f, 0.085f, 0.92f));
        CultivationUIFactory.Stretch(background.rectTransform);
        background.raycastTarget = false;

        titleLabel = CultivationUIFactory.CreateText("Article Title", panelRect, string.Empty, 21f,
            CultivationUIFactory.Gold, TextAlignmentOptions.TopLeft);
        Place(titleLabel.rectTransform, 12f, 10f, 436f, 32f);
        titleLabel.overflowMode = TextOverflowModes.Ellipsis;

        metaLabel = CultivationUIFactory.CreateText("Article Meta", panelRect, string.Empty, 12f,
            CultivationUIFactory.TextMuted, TextAlignmentOptions.TopLeft);
        Place(metaLabel.rectTransform, 12f, 44f, 436f, 18f);

        Image separator = CultivationUIFactory.CreateImage("Separator", panelRect,
            new Color(0.78f, 0.64f, 0.36f, 0.22f));
        separator.raycastTarget = false;
        Place(separator.rectTransform, 12f, 68f, 436f, 1f);

        var scrollRect = CultivationUIFactory.CreateRect("Article Scroll", panelRect);
        CultivationUIFactory.Place(scrollRect, new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(8f, -74f), new Vector2(444f, 434f));

        var scrollBackground = scrollRect.gameObject.AddComponent<Image>();
        scrollBackground.color = new Color(0f, 0f, 0f, 0.001f);
        scrollBackground.raycastTarget = true;

        var scroll = scrollRect.gameObject.AddComponent<ScrollRect>();
        scroll.horizontal = false;
        scroll.vertical = true;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 30f;

        var viewport = CultivationUIFactory.CreateRect("Viewport", scrollRect);
        CultivationUIFactory.Stretch(viewport);
        viewport.offsetMin = new Vector2(2f, 2f);
        viewport.offsetMax = new Vector2(-2f, -2f);
        var viewportImage = viewport.gameObject.AddComponent<Image>();
        viewportImage.color = new Color(0f, 0f, 0f, 0.001f);
        viewportImage.raycastTarget = true;
        viewport.gameObject.AddComponent<RectMask2D>();

        RectTransform content = CultivationUIFactory.CreateRect("Content", viewport);
        content.anchorMin = new Vector2(0f, 1f);
        content.anchorMax = new Vector2(1f, 1f);
        content.pivot = new Vector2(0.5f, 1f);
        content.anchoredPosition = Vector2.zero;
        content.sizeDelta = new Vector2(0f, 100f);

        articleText = content.gameObject.AddComponent<TextMeshProUGUI>();
        if (CultivationUIFactory.Font != null) articleText.font = CultivationUIFactory.Font;
        articleText.text = string.Empty;
        articleText.fontSize = 15f;
        articleText.color = CultivationUIFactory.TextMain;
        articleText.alignment = TextAlignmentOptions.TopLeft;
        articleText.lineSpacing = 4f;
        articleText.margin = new Vector4(2f, 2f, 2f, 2f);
        articleText.raycastTarget = false;

        var fitter = content.gameObject.AddComponent<ContentSizeFitter>();
        fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        articleBinder = content.gameObject.AddComponent<CodexLinkBinder>();
        articleBinder.Bind(articleText);

        scroll.viewport = viewport;
        scroll.content = content;
        articleScroll = scroll;
    }

    private void OpenInternal(string codexId)
    {
        if (!built) return;

        string requestedId = CodexRichText.ResolveLinkId(codexId);
        if (Time.frameCount == lastOpenFrame &&
            string.Equals(currentEntryId, requestedId, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }
        lastOpenFrame = Time.frameCount;

        bool wasOpen = IsOpen;
        if (!IsOpen)
        {
            IsOpen = true;
            gameObject.SetActive(true);
            transform.SetAsLastSibling();
            GameMenuController.Instance?.OpenPanel(gameObject);
            PauseCoordinator.Acquire(PauseOwner);
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        CodexTooltipUI.Hide();
        articleBinder?.ClearHover();

        if (!wasOpen)
        {
            history.Clear();
            selectedCategory = null;
            searchQuery = string.Empty;
            if (searchField != null) searchField.SetTextWithoutNotify(string.Empty);
            RefreshCategoryColors();
        }

        CodexDatabase database = CodexDatabase.Load();
        if (database != null && !string.IsNullOrEmpty(requestedId))
        {
            CodexEntry entry = database.Find(requestedId);
            if (entry != null)
            {
                RebuildList();
                if (wasOpen && !string.IsNullOrEmpty(currentEntryId) &&
                    !string.Equals(currentEntryId, entry.Id, StringComparison.OrdinalIgnoreCase))
                {
                    history.Add(currentEntryId);
                }
                ShowEntry(entry);
                return;
            }
        }

        if (!wasOpen)
            SelectDefault();
        else if (!string.IsNullOrEmpty(currentEntryId))
            ShowEntry(database != null ? database.Find(currentEntryId) : null);
        else
            SelectDefault();
    }

    private void SelectDefault()
    {
        CodexDatabase database = CodexDatabase.Load();
        List<CodexEntry> filtered = RebuildList();
        if (filtered != null && filtered.Count > 0)
            ShowEntry(filtered[0]);
        else
            ShowEmpty();
    }

    private void HandleSearchChanged(string value)
    {
        searchQuery = value ?? string.Empty;
        CodexDatabase database = CodexDatabase.Load();
        List<CodexEntry> filtered = RebuildList();
        if (filtered == null || filtered.Count == 0)
        {
            ShowEmpty();
            return;
        }

        if (string.IsNullOrEmpty(currentEntryId) || !ContainsId(filtered, currentEntryId))
            ShowEntry(filtered[0]);
        else if (database != null)
            ShowEntry(database.Find(currentEntryId));
    }

    private void SelectCategory(CodexCategory? category)
    {
        selectedCategory = category;
        RefreshCategoryColors();
        CodexDatabase database = CodexDatabase.Load();
        List<CodexEntry> filtered = RebuildList();
        if (filtered == null || filtered.Count == 0)
        {
            ShowEmpty();
            return;
        }

        if (string.IsNullOrEmpty(currentEntryId) || !ContainsId(filtered, currentEntryId))
            ShowEntry(filtered[0]);
        else if (database != null)
            ShowEntry(database.Find(currentEntryId));
    }

    private void RefreshCategoryColors()
    {
        for (int i = 0; i < categoryBackgrounds.Count; i++)
        {
            if (categoryBackgrounds[i] == null) continue;
            bool active = i < categoryValues.Count && categoryValues[i] == selectedCategory;
            categoryBackgrounds[i].color = active
                ? new Color(0.28f, 0.23f, 0.14f, 1f)
                : CultivationUIFactory.PanelLight;
        }
    }

    private List<CodexEntry> RebuildList()
    {
        CodexDatabase database = CodexDatabase.Load();
        List<CodexEntry> filtered = database != null
            ? database.Search(selectedCategory, searchQuery)
            : new List<CodexEntry>();

        if (resultCountLabel != null)
            resultCountLabel.text = "Найдено: " + filtered.Count;

        if (listContent != null)
        {
            CultivationUIFactory.DestroyChildren(listContent);
            for (int i = 0; i < filtered.Count; i++)
                BuildListRow(filtered[i]);
        }

        if (listScroll != null) listScroll.verticalNormalizedPosition = 1f;
        return filtered;
    }

    private void BuildListRow(CodexEntry entry)
    {
        if (entry == null) return;

        var rowRect = CultivationUIFactory.CreateRect("Row " + entry.Id, listContent);
        rowRect.sizeDelta = new Vector2(0f, 34f);
        var layoutElement = rowRect.gameObject.AddComponent<LayoutElement>();
        layoutElement.preferredHeight = 34f;

        var background = rowRect.gameObject.AddComponent<Image>();
        background.sprite = CultivationUIFactory.RoundedSprite;
        background.type = Image.Type.Sliced;
        background.color = CultivationUIFactory.PanelLight;
        background.raycastTarget = true;

        var button = rowRect.gameObject.AddComponent<Button>();
        button.targetGraphic = background;
        button.navigation = new Navigation { mode = Navigation.Mode.None };
        CodexEntry captured = entry;
        button.onClick.AddListener(() => SelectEntryFromList(captured));

        TextMeshProUGUI label = CultivationUIFactory.CreateText("Label", rowRect, entry.Title, 13f,
            CultivationUIFactory.TextMain, TextAlignmentOptions.MidlineLeft);
        CultivationUIFactory.Stretch(label.rectTransform);
        label.margin = new Vector4(8f, 2f, 8f, 2f);
        label.overflowMode = TextOverflowModes.Ellipsis;
        label.raycastTarget = false;
    }

    private void SelectEntryFromList(CodexEntry entry)
    {
        if (entry == null) return;
        if (!string.IsNullOrEmpty(currentEntryId) &&
            !string.Equals(currentEntryId, entry.Id, StringComparison.OrdinalIgnoreCase))
        {
            history.Add(currentEntryId);
        }
        ShowEntry(entry);
        articleBinder?.ClearHover();
    }

    private void ShowEntry(CodexEntry entry)
    {
        if (entry == null)
        {
            ShowEmpty();
            return;
        }

        CodexDatabase database = CodexDatabase.Load();
        currentEntryId = entry.Id;
        if (titleLabel != null) titleLabel.text = entry.Title;
        if (metaLabel != null) metaLabel.text = CodexPanelModel.FormatMeta(entry);
        if (articleText != null) articleText.text = CodexPanelModel.ComposeArticleText(database, entry);
        articleBinder?.ClearHover();
        if (articleScroll != null) articleScroll.verticalNormalizedPosition = 1f;
    }

    private void ShowEmpty()
    {
        currentEntryId = string.Empty;
        if (titleLabel != null) titleLabel.text = "Статья не найдена";
        if (metaLabel != null) metaLabel.text = string.Empty;
        if (articleText != null) articleText.text = "Выберите статью слева или измените поиск.";
        articleBinder?.ClearHover();
    }

    private void Back()
    {
        if (history.Count > 0)
        {
            string previous = history[history.Count - 1];
            history.RemoveAt(history.Count - 1);
            CodexDatabase database = CodexDatabase.Load();
            CodexEntry entry = database != null ? database.Find(previous) : null;
            if (entry != null)
            {
                ShowEntry(entry);
                return;
            }
            SelectDefault();
            return;
        }
        Close();
    }

    public void Close()
    {
        if (!IsOpen) return;

        CodexTooltipUI.Hide();
        articleBinder?.ClearHover();
        IsOpen = false;
        history.Clear();
        gameObject.SetActive(false);
        GameMenuController.Instance?.NotifyClosed(gameObject);
        PauseCoordinator.Release(PauseOwner);
    }

    private void Update()
    {
        if (!IsOpen) return;
        if (GameMenuController.Instance != null) return;
        if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
            Close();
    }

    private void OnDestroy()
    {
        articleBinder?.ClearHover();
        if (IsOpen)
        {
            IsOpen = false;
            GameMenuController.Instance?.NotifyClosed(gameObject);
        }
        PauseCoordinator.Release(PauseOwner);
        if (instance == this) instance = null;
    }

    private static bool ContainsId(List<CodexEntry> entries, string id)
    {
        for (int i = 0; i < entries.Count; i++)
        {
            if (entries[i] != null && string.Equals(entries[i].Id, id, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    private static void Place(RectTransform rect, float x, float y, float width, float height)
    {
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = new Vector2(x, -y);
        rect.sizeDelta = new Vector2(width, height);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnLoad()
    {
        instance = null;
        lastOpenFrame = -1;
    }
}
