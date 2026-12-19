using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Компактный тултип статьи Codex: категория, заголовок, краткое описание и подсказка
/// «Клик — открыть статью». Следует за курсором с клэмпом по экрану, не перехватывает клики.
/// Создаётся лениво в отдельном Canvas с высоким sortingOrder (выше HUD/панелей/туториала).
/// </summary>
[DisallowMultipleComponent]
public class CodexTooltipUI : MonoBehaviour
{
    public const int SortingOrder = 650;
    private const float Width = 420f;
    private const float Height = 172f;
    private const float CursorOffset = 22f;

    private static CodexTooltipUI instance;

    private RectTransform root;
    private RectTransform canvasRect;
    private CanvasGroup group;
    private TextMeshProUGUI categoryText;
    private TextMeshProUGUI titleText;
    private TextMeshProUGUI summaryText;
    private TextMeshProUGUI hintText;
    private bool built;
    private bool visible;
    private CodexEntry current;
    private GameObject owner;

    public static CodexTooltipUI Instance => instance;
    public static bool IsVisible => instance != null && instance.visible;
    public CodexEntry CurrentEntry => current;

    /// <summary>Показывает тултип статьи; null — скрывает. owner — объект-ссылка, чей слой проверяется.</summary>
    public static void Show(CodexEntry entry, Vector2 screenPosition, GameObject owner = null)
    {
        if (entry == null)
        {
            Hide();
            return;
        }

        CodexTooltipUI ui = EnsureInstance();
        if (ui == null) return;
        ui.owner = owner;
        ui.ShowInternal(entry, screenPosition);
    }

    /// <summary>Показывает тултип по id статьи; если статьи нет — скрывает.</summary>
    public static void Show(string codexId, Vector2 screenPosition, GameObject owner = null)
    {
        CodexDatabase database = CodexDatabase.Load();
        CodexEntry entry = database != null ? database.Find(codexId) : null;
        Show(entry, screenPosition, owner);
    }

    /// <summary>Двигает видимый тултип за курсором.</summary>
    public static void Follow(Vector2 screenPosition)
    {
        if (instance != null && instance.visible) instance.Position(screenPosition);
    }

    /// <summary>Скрывает тултип (безопасно, даже если он ещё не создан).</summary>
    public static void Hide()
    {
        if (instance != null) instance.HideInternal();
    }

    /// <summary>Сброс статического состояния для тестов.</summary>
    public static void ResetForTests()
    {
        if (instance != null)
        {
            instance.HideInternal();
            Destroy(instance.gameObject);
            instance = null;
        }
    }

    private static CodexTooltipUI EnsureInstance()
    {
        if (instance != null) return instance;

        var go = new GameObject("Codex Tooltip Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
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

        var ui = go.AddComponent<CodexTooltipUI>();
        ui.Build(canvas);
        instance = ui;
        return ui;
    }

    private void Build(Canvas canvas)
    {
        if (built) return;
        built = true;
        canvasRect = canvas.rootCanvas != null ? canvas.rootCanvas.transform as RectTransform : transform as RectTransform;

        root = CultivationUIFactory.CreateRect("Tooltip Root", canvas.transform);
        root.anchorMin = new Vector2(0.5f, 0.5f);
        root.anchorMax = new Vector2(0.5f, 0.5f);
        root.pivot = new Vector2(0f, 1f);
        root.sizeDelta = new Vector2(Width, Height);
        root.anchoredPosition = Vector2.zero;

        group = root.gameObject.AddComponent<CanvasGroup>();
        group.alpha = 0f;
        group.blocksRaycasts = false;
        group.interactable = false;

        Image background = CultivationUIFactory.CreatePanel("Background", root,
            new Color(0.055f, 0.06f, 0.075f, 0.97f));
        CultivationUIFactory.Stretch(background.rectTransform);
        background.raycastTarget = false;

        categoryText = CultivationUIFactory.CreateText("Category", root, string.Empty, 11f,
            CultivationUIFactory.GoldDim, TextAlignmentOptions.TopLeft);
        Place(categoryText.rectTransform, 16f, 12f, Width - 32f, 16f);
        categoryText.characterSpacing = 2f;

        titleText = CultivationUIFactory.CreateText("Title", root, string.Empty, 18f,
            CultivationUIFactory.Gold, TextAlignmentOptions.TopLeft);
        Place(titleText.rectTransform, 16f, 30f, Width - 32f, 26f);
        titleText.overflowMode = TextOverflowModes.Ellipsis;

        summaryText = CultivationUIFactory.CreateText("Summary", root, string.Empty, 13f,
            CultivationUIFactory.TextMain, TextAlignmentOptions.TopLeft);
        Place(summaryText.rectTransform, 16f, 60f, Width - 32f, 74f);
        summaryText.lineSpacing = 2f;
        summaryText.overflowMode = TextOverflowModes.Ellipsis;

        hintText = CultivationUIFactory.CreateText("Hint", root, "Клик — открыть статью", 11f,
            CultivationUIFactory.TextMuted, TextAlignmentOptions.BottomLeft);
        Place(hintText.rectTransform, 16f, 142f, Width - 32f, 18f);

        root.gameObject.SetActive(false);
        visible = false;
    }

    private void ShowInternal(CodexEntry entry, Vector2 screenPosition)
    {
        if (!built) return;
        current = entry;

        if (categoryText != null)
            categoryText.text = CodexCategoryInfo.GetDisplayName(entry.category).ToUpperInvariant();
        if (titleText != null)
            titleText.text = entry.Title;
        if (summaryText != null)
            summaryText.text = string.IsNullOrEmpty(entry.Summary) ? "Описание скоро появится." : entry.Summary;
        if (hintText != null)
            hintText.text = "Клик — открыть статью";

        root.gameObject.SetActive(true);
        root.SetAsLastSibling();
        if (group != null)
        {
            group.alpha = 1f;
            group.blocksRaycasts = false;
            group.interactable = false;
        }
        visible = true;
        Position(screenPosition);
    }

    private void HideInternal()
    {
        visible = false;
        current = null;
        owner = null;
        if (group != null) group.alpha = 0f;
        if (root != null && root.gameObject.activeSelf) root.gameObject.SetActive(false);
    }

    private void Update()
    {
        if (!visible) return;
        if (!CodexLinkBinder.IsPointerAvailable())
        {
            HideInternal();
            return;
        }
        if (owner != null && !CodexLinkBinder.IsGameObjectOnTopLayer(owner))
            HideInternal();
    }

    private void Position(Vector2 screenPosition)
    {
        if (root == null || canvasRect == null) return;
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                canvasRect, screenPosition, null, out Vector2 localPoint))
        {
            return;
        }

        Rect bounds = canvasRect.rect;
        float x = localPoint.x + CursorOffset;
        float y = localPoint.y - CursorOffset;

        if (x + Width > bounds.xMax) x = localPoint.x - CursorOffset - Width;
        if (y - Height < bounds.yMin) y = localPoint.y + CursorOffset + Height;

        x = Mathf.Clamp(x, bounds.xMin, Mathf.Max(bounds.xMin, bounds.xMax - Width));
        y = Mathf.Clamp(y, bounds.yMin + Height, bounds.yMax);

        root.anchorMin = new Vector2(0.5f, 0.5f);
        root.anchorMax = new Vector2(0.5f, 0.5f);
        root.pivot = new Vector2(0f, 1f);
        root.anchoredPosition = new Vector2(x, y);
    }

    private static void Place(RectTransform rect, float x, float y, float width, float height)
    {
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = new Vector2(x, -y);
        rect.sizeDelta = new Vector2(width, height);
    }

    private void OnDestroy()
    {
        if (instance == this) instance = null;
    }
}
