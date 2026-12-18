using System;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Читалка книг в духе скайримской: разворот с титульной страницей слева и текстом справа.
/// Строится в рантайме под существующим Canvas, держит паузу через <see cref="PauseCoordinator"/>
/// и регистрируется в стеке Esc через <see cref="GameMenuController"/>. Листание — A/D,
/// стрелки, PageUp/PageDown, пробел, колесо мыши или кнопки; закрытие — Esc или кнопка.
/// </summary>
[DisallowMultipleComponent]
public class BookReaderUI : MonoBehaviour
{
    private const string PauseOwner = "BookReaderUI";
    private const float PageWidth = 642f;
    private const float PageHeight = 714f;
    private const float PageGap = 24f;
    private const float PageTopMargin = 30f;
    private const float SideInset = 40f;

    private static readonly Color Ink = Hex("#2B2118");
    private static readonly Color InkSoft = Hex("#4A3A2B");
    private static readonly Color InkMuted = Hex("#7A6854");
    private static readonly Color ButtonGold = Hex("#D7B877");
    private static readonly Color ButtonBackground = new Color(0.075f, 0.060f, 0.050f, 0.94f);
    private static readonly Color PaperRule = new Color(0.30f, 0.22f, 0.15f, 0.35f);

    private static Sprite parchmentSprite;

    private bool built;
    private bool isOpen;
    private BookDefinition currentBook;
    private bool wasReadBefore;
    private int pageIndex;

    private Image coverImage;
    private Image spineImage;
    private TextMeshProUGUI genreLabel;
    private TextMeshProUGUI statusLabel;
    private TextMeshProUGUI titleLabel;
    private TextMeshProUGUI authorLabel;
    private TextMeshProUGUI summaryLabel;
    private TextMeshProUGUI headingLabel;
    private TextMeshProUGUI bodyLabel;
    private TextMeshProUGUI pageCounterLabel;
    private GameObject headingRule;
    private Button previousButton;
    private Button nextButton;

    public bool IsOpen => isOpen;
    public BookDefinition CurrentBook => currentBook;
    public int CurrentPageIndex => pageIndex;

    public static BookReaderUI EnsureExists()
    {
        BookReaderUI existing = FindFirstObjectByType<BookReaderUI>(FindObjectsInactive.Include);
        if (existing != null)
        {
            if (!existing.built) existing.Build();
            return existing;
        }

        CultivationUIFactory.EnsureEventSystem();
        Canvas canvas = CultivationUIFactory.FindOrCreateCanvas();

        var rootRect = CultivationUIFactory.CreateRect("Book Reader UI", canvas.transform);
        CultivationUIFactory.Stretch(rootRect);

        var reader = rootRect.gameObject.AddComponent<BookReaderUI>();
        reader.Build();
        return reader;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        parchmentSprite = null;
    }

    private void Build()
    {
        if (built) return;
        built = true;

        var root = (RectTransform)transform;
        CultivationUIFactory.Stretch(root);

        // Затемнение перехватывает клики: под открытой книгой не должно быть кликабельного HUD.
        Image dim = CultivationUIFactory.CreateImage("Dim", transform, new Color(0.012f, 0.010f, 0.008f, 0.80f), null, false);
        dim.sprite = null;
        dim.raycastTarget = true;
        CultivationUIFactory.Stretch(dim.rectTransform);

        var bookRect = CultivationUIFactory.CreateRect("Book", transform);
        CultivationUIFactory.Place(bookRect, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
            new Vector2(0f, 4f), new Vector2(1380f, 840f));

        Image shadow = CultivationUIFactory.CreateImage("Shadow", bookRect, new Color(0f, 0f, 0f, 0.58f));
        shadow.raycastTarget = false;
        CultivationUIFactory.Place(shadow.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
            new Vector2(0f, -18f), new Vector2(1428f, 884f));

        coverImage = CultivationUIFactory.CreateImage("Cover", bookRect, new Color(0.24f, 0.15f, 0.11f, 1f));
        coverImage.raycastTarget = true;
        CultivationUIFactory.Place(coverImage.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
            Vector2.zero, new Vector2(1380f, 840f));
        CultivationUIFactory.AddGoldBorder(coverImage, 0.80f, 3f);

        spineImage = CultivationUIFactory.CreateImage("Spine", bookRect, new Color(0.10f, 0.07f, 0.05f, 0.65f));
        spineImage.raycastTarget = false;
        CultivationUIFactory.Place(spineImage.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
            Vector2.zero, new Vector2(26f, 804f));

        float pageOffset = (PageWidth + PageGap) * 0.5f;
        Image leftPage = CreatePaperPage("Left Page", bookRect, -pageOffset, Color.white);
        Image rightPage = CreatePaperPage("Right Page", bookRect, pageOffset, new Color(1f, 0.992f, 0.972f, 1f));

        BuildTitlePage(leftPage.transform);
        BuildTextPage(rightPage.transform);
        BuildCoverControls(bookRect);

        gameObject.SetActive(false);
    }

    private static Image CreatePaperPage(string name, Transform parent, float xOffset, Color tint)
    {
        Image page = CultivationUIFactory.CreateImage(name, parent, tint, GetParchmentSprite(), false);
        page.raycastTarget = false;
        CultivationUIFactory.Place(page.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
            new Vector2(xOffset, -PageTopMargin), new Vector2(PageWidth, PageHeight));

        var edge = page.gameObject.AddComponent<Outline>();
        edge.effectColor = new Color(0.08f, 0.055f, 0.035f, 0.55f);
        edge.effectDistance = new Vector2(2f, -2f);
        edge.useGraphicAlpha = false;
        return page;
    }

    private void BuildTitlePage(Transform page)
    {
        genreLabel = CultivationUIFactory.CreateText("Genre", page, string.Empty, 15f,
            BookGenreInfo.GetInkColor(BookGenre.DaoTreatise), TextAlignmentOptions.TopLeft);
        genreLabel.fontStyle = FontStyles.Bold;
        genreLabel.characterSpacing = 5f;
        PlaceTopLeft(genreLabel.rectTransform, new Vector2(SideInset, -28f), new Vector2(390f, 24f));

        statusLabel = CultivationUIFactory.CreateText("Status", page, string.Empty, 13f,
            InkMuted, TextAlignmentOptions.TopRight);
        statusLabel.fontStyle = FontStyles.Bold;
        statusLabel.characterSpacing = 4f;
        PlaceTopRight(statusLabel.rectTransform, new Vector2(-SideInset, -29f), new Vector2(210f, 22f));

        titleLabel = CultivationUIFactory.CreateText("Title", page, string.Empty, 40f,
            Ink, TextAlignmentOptions.Center);
        titleLabel.fontStyle = FontStyles.Bold;
        titleLabel.enableAutoSizing = true;
        titleLabel.fontSizeMin = 24f;
        titleLabel.fontSizeMax = 40f;
        titleLabel.textWrappingMode = TextWrappingModes.Normal;
        PlaceTopCenter(titleLabel.rectTransform, new Vector2(0f, -66f), new Vector2(PageWidth - SideInset * 2f, 160f));

        Image titleRule = CreateRule("Title Rule", page, 2f);
        PlaceTopCenter(titleRule.rectTransform, new Vector2(0f, -238f), new Vector2(270f, 2f));

        authorLabel = CultivationUIFactory.CreateText("Author", page, string.Empty, 20f,
            InkSoft, TextAlignmentOptions.Center);
        authorLabel.fontStyle = FontStyles.Italic;
        authorLabel.enableAutoSizing = true;
        authorLabel.fontSizeMin = 15f;
        authorLabel.fontSizeMax = 21f;
        PlaceTopCenter(authorLabel.rectTransform, new Vector2(0f, -250f), new Vector2(520f, 42f));

        CreateOrnament("Top Ornament", page, -304f);

        summaryLabel = CultivationUIFactory.CreateText("Summary", page, string.Empty, 20f,
            InkSoft, TextAlignmentOptions.Top);
        summaryLabel.enableAutoSizing = true;
        summaryLabel.fontSizeMin = 15f;
        summaryLabel.fontSizeMax = 21f;
        summaryLabel.lineSpacing = 8f;
        summaryLabel.paragraphSpacing = 4f;
        summaryLabel.richText = true;
        PlaceTopCenter(summaryLabel.rectTransform, new Vector2(0f, -332f), new Vector2(520f, 246f));

        CreateOrnament("Bottom Ornament", page, null);
    }

    private void BuildTextPage(Transform page)
    {
        headingLabel = CultivationUIFactory.CreateText("Heading", page, string.Empty, 26f,
            Ink, TextAlignmentOptions.TopLeft);
        headingLabel.fontStyle = FontStyles.Bold;
        headingLabel.enableAutoSizing = true;
        headingLabel.fontSizeMin = 18f;
        headingLabel.fontSizeMax = 27f;
        PlaceTopLeft(headingLabel.rectTransform, new Vector2(SideInset, -28f), new Vector2(PageWidth - SideInset * 2f, 46f));

        Image headingLine = CreateRule("Heading Rule", page, 1.6f);
        headingRule = headingLine.gameObject;
        PlaceTopLeft(headingLine.rectTransform, new Vector2(SideInset, -78f), new Vector2(108f, 2f));

        bodyLabel = CultivationUIFactory.CreateText("Body", page, string.Empty, 23f,
            Ink, TextAlignmentOptions.TopLeft);
        bodyLabel.enableAutoSizing = true;
        bodyLabel.fontSizeMin = 14f;
        bodyLabel.fontSizeMax = 23f;
        bodyLabel.lineSpacing = 7f;
        bodyLabel.paragraphSpacing = 10f;
        bodyLabel.richText = true;
        bodyLabel.overflowMode = TextOverflowModes.Overflow;
        PlaceTopLeft(bodyLabel.rectTransform, new Vector2(SideInset, -98f), new Vector2(PageWidth - SideInset * 2f, 528f));

        pageCounterLabel = CultivationUIFactory.CreateText("Page Counter", page, "1 / 1", 16f,
            InkMuted, TextAlignmentOptions.BottomRight);
        pageCounterLabel.characterSpacing = 2f;
        PlaceBottomRight(pageCounterLabel.rectTransform, new Vector2(-SideInset, 26f), new Vector2(220f, 26f));
    }

    private void BuildCoverControls(Transform cover)
    {
        previousButton = CreateCoverButton("Previous Page", cover, "← Назад", new Vector2(190f, 46f), PreviousPage);
        PlaceBottomLeft((RectTransform)previousButton.transform, new Vector2(44f, 20f), new Vector2(190f, 46f));

        Button closeButton = CreateCoverButton("Close", cover, "Закрыть · Esc", new Vector2(210f, 46f), Close);
        PlaceBottomCenter((RectTransform)closeButton.transform, new Vector2(0f, 20f), new Vector2(210f, 46f));

        nextButton = CreateCoverButton("Next Page", cover, "Вперёд →", new Vector2(190f, 46f), NextPage);
        PlaceBottomRight((RectTransform)nextButton.transform, new Vector2(-44f, 20f), new Vector2(190f, 46f));

        TextMeshProUGUI hint = CultivationUIFactory.CreateText("Nav Hint", cover,
            "A / D или ← / → — листать страницы", 14f,
            new Color(ButtonGold.r, ButtonGold.g, ButtonGold.b, 0.62f), TextAlignmentOptions.Center);
        PlaceBottomCenter(hint.rectTransform, new Vector2(0f, 74f), new Vector2(620f, 20f));
    }

    private static Button CreateCoverButton(string name, Transform parent, string label, Vector2 size, Action onClick)
    {
        Button button = CultivationUIFactory.CreateButton(name, parent, label, size, onClick, ButtonGold, 21f);
        Image background = button.GetComponent<Image>();
        if (background != null) background.color = ButtonBackground;

        Outline outline = button.GetComponent<Outline>();
        if (outline != null)
            outline.effectColor = new Color(ButtonGold.r, ButtonGold.g, ButtonGold.b, 0.55f);

        TextMeshProUGUI text = button.GetComponentInChildren<TextMeshProUGUI>();
        if (text != null)
        {
            text.color = ButtonGold;
            text.enableAutoSizing = true;
            text.fontSizeMin = 15f;
            text.fontSizeMax = 21f;
        }

        return button;
    }

    private static Image CreateRule(string name, Transform parent, float height)
    {
        Image rule = CultivationUIFactory.CreateImage(name, parent, PaperRule, null, false);
        rule.raycastTarget = false;
        rule.rectTransform.sizeDelta = new Vector2(100f, height);
        return rule;
    }

    private static void CreateOrnament(string name, Transform page, float? topOffset)
    {
        RectTransform root = CultivationUIFactory.CreateRect(name, page);
        if (topOffset.HasValue)
        {
            PlaceTopCenter(root, new Vector2(0f, topOffset.Value), new Vector2(190f, 12f));
        }
        else
        {
            PlaceBottomCenter(root, new Vector2(0f, 36f), new Vector2(190f, 12f));
        }

        Color lineColor = new Color(0.30f, 0.22f, 0.15f, 0.42f);

        Image left = CultivationUIFactory.CreateImage("Left Line", root, lineColor, null, false);
        left.raycastTarget = false;
        CultivationUIFactory.Place(left.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
            new Vector2(-50f, 0f), new Vector2(70f, 1.5f));

        Image right = CultivationUIFactory.CreateImage("Right Line", root, lineColor, null, false);
        right.raycastTarget = false;
        CultivationUIFactory.Place(right.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
            new Vector2(50f, 0f), new Vector2(70f, 1.5f));

        Image diamond = CultivationUIFactory.CreateImage("Diamond", root, new Color(0.30f, 0.22f, 0.15f, 0.60f));
        diamond.raycastTarget = false;
        diamond.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 45f);
        CultivationUIFactory.Place(diamond.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
            Vector2.zero, new Vector2(8f, 8f));
    }

    /// <summary>Открывает книгу с первой страницы и ставит игру на паузу до закрытия читалки.</summary>
    public void OpenBook(BookDefinition book)
    {
        if (book == null) return;
        if (book.PageCount == 0)
        {
            Debug.LogWarning("[BookReaderUI] У книги «" + book.name + "» нет страниц — открывать нечего.");
            return;
        }

        if (!built) Build();

        // Если книгу открыли двойным кликом из инвентаря, инвентарь закрывается,
        // а читалка становится верхней панелью в общем стеке Esc.
        CloseOpenInventory();

        currentBook = book;
        wasReadBefore = BookReadTracker.IsRead(book.BookId);
        BookReadTracker.MarkRead(book.BookId);
        pageIndex = 0;

        if (!isOpen)
        {
            isOpen = true;
            gameObject.SetActive(true);
            transform.SetAsLastSibling();
            GameMenuController.Instance?.OpenPanel(gameObject);
            PauseCoordinator.Acquire(PauseOwner);

            if (Application.isPlaying)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
        }

        Refresh();
    }

    /// <summary>Закрывает читалку. Вызывается кнопкой и стеком Esc через SendMessage("Close").</summary>
    public void Close()
    {
        if (!isOpen) return;

        isOpen = false;
        currentBook = null;
        pageIndex = 0;

        GameMenuController.Instance?.NotifyClosed(gameObject);
        gameObject.SetActive(false);
        PauseCoordinator.Release(PauseOwner);
    }

    /// <summary>Следующая страница, если она есть.</summary>
    public void NextPage()
    {
        if (!isOpen || currentBook == null) return;

        int max = Mathf.Max(0, currentBook.PageCount - 1);
        int next = Mathf.Clamp(pageIndex + 1, 0, max);
        if (next == pageIndex) return;

        pageIndex = next;
        PlayPageSound();
        Refresh();
    }

    /// <summary>Предыдущая страница, если она есть.</summary>
    public void PreviousPage()
    {
        if (!isOpen || currentBook == null) return;

        int next = Mathf.Clamp(pageIndex - 1, 0, Mathf.Max(0, currentBook.PageCount - 1));
        if (next == pageIndex) return;

        pageIndex = next;
        PlayPageSound();
        Refresh();
    }

    private void Update()
    {
        if (!isOpen) return;

        Keyboard keyboard = Keyboard.current;
        if (keyboard != null)
        {
            if (keyboard.aKey.wasPressedThisFrame || keyboard.leftArrowKey.wasPressedThisFrame ||
                keyboard.pageUpKey.wasPressedThisFrame)
            {
                PreviousPage();
            }
            else if (keyboard.dKey.wasPressedThisFrame || keyboard.rightArrowKey.wasPressedThisFrame ||
                     keyboard.pageDownKey.wasPressedThisFrame || keyboard.spaceKey.wasPressedThisFrame)
            {
                NextPage();
            }
        }

        Mouse mouse = Mouse.current;
        if (mouse != null)
        {
            float scroll = mouse.scroll.ReadValue().y;
            if (scroll > 0.1f) PreviousPage();
            else if (scroll < -0.1f) NextPage();
        }
    }

    private void OnDisable()
    {
        if (!isOpen) return;

        isOpen = false;
        currentBook = null;
        GameMenuController.Instance?.NotifyClosed(gameObject);
        PauseCoordinator.Release(PauseOwner);
    }

    private void OnDestroy()
    {
        if (!isOpen) return;

        isOpen = false;
        PauseCoordinator.Release(PauseOwner);
    }

    private void Refresh()
    {
        if (currentBook == null) return;

        int pageCount = Mathf.Max(1, currentBook.PageCount);
        pageIndex = Mathf.Clamp(pageIndex, 0, pageCount - 1);
        BookPage page = currentBook.GetPage(pageIndex);

        genreLabel.text = currentBook.GenreDisplayName.ToUpperInvariant();
        genreLabel.color = BookGenreInfo.GetInkColor(currentBook.Genre);
        statusLabel.text = wasReadBefore ? "ПРОЧИТАНО" : "НОВАЯ КНИГА";
        statusLabel.color = wasReadBefore ? InkMuted : BookGenreInfo.GetInkColor(currentBook.Genre);

        titleLabel.text = currentBook.Title;
        authorLabel.text = currentBook.Author;
        summaryLabel.text = currentBook.Summary;

        string heading = page != null ? page.DisplayHeading : string.Empty;
        headingLabel.text = heading;
        if (headingRule != null) headingRule.SetActive(!string.IsNullOrEmpty(heading));

        string body = page != null && page.HasBody ? page.body.Trim() : "Эта страница пуста.";
        bodyLabel.text = body;
        pageCounterLabel.text = (pageIndex + 1) + " / " + pageCount;

        if (previousButton != null) previousButton.interactable = pageIndex > 0;
        if (nextButton != null) nextButton.interactable = pageIndex < pageCount - 1;

        if (coverImage != null)
        {
            Color cover = currentBook.CoverColor;
            coverImage.color = cover;
            if (spineImage != null) spineImage.color = Color.Lerp(cover, Color.black, 0.48f);
        }
    }

    private static void CloseOpenInventory()
    {
        InventoryPanelUI[] panels = FindObjectsByType<InventoryPanelUI>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        for (int i = 0; i < panels.Length; i++)
        {
            if (panels[i] != null && panels[i].IsOpen) panels[i].Close();
        }
    }

    private static void PlayPageSound()
    {
        AudioService audio = AudioService.EnsureExists();
        if (audio != null) audio.Play("ui.tab", 0.55f);
    }

    private static Sprite GetParchmentSprite()
    {
        if (parchmentSprite != null) return parchmentSprite;

        const int size = 256;
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            name = "BookParchment",
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear,
            hideFlags = HideFlags.HideAndDontSave
        };

        var pixels = new Color32[size * size];
        float inv = 1f / (size - 1);

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float u = x * inv * 2f - 1f;
                float v = y * inv * 2f - 1f;

                float fiber = Mathf.PerlinNoise(x * 0.055f + 11.3f, y * 0.19f + 4.7f) - 0.5f;
                float grain = Mathf.PerlinNoise(x * 0.37f + 2.1f, y * 0.33f + 8.4f) - 0.5f;
                float cloud = Mathf.PerlinNoise(x * 0.022f + 6.6f, y * 0.026f + 1.9f) - 0.5f;

                float edge = Mathf.Max(Mathf.Abs(u), Mathf.Abs(v));
                float vignette = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((edge - 0.70f) / 0.30f));
                float shade = fiber * 0.055f + grain * 0.025f + cloud * 0.045f - vignette * 0.075f;

                float spots = Mathf.PerlinNoise(x * 0.83f + 17.2f, y * 0.79f + 3.4f);
                float foxing = spots > 0.83f ? (spots - 0.83f) * 0.45f : 0f;

                float r = 0.905f + shade * 1.25f - foxing * 0.35f;
                float g = 0.835f + shade * 1.08f - foxing * 0.55f;
                float b = 0.705f + shade * 0.85f - foxing * 0.85f;

                pixels[y * size + x] = new Color32(
                    (byte)Mathf.RoundToInt(Mathf.Clamp01(r) * 255f),
                    (byte)Mathf.RoundToInt(Mathf.Clamp01(g) * 255f),
                    (byte)Mathf.RoundToInt(Mathf.Clamp01(b) * 255f),
                    255);
            }
        }

        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        parchmentSprite = Sprite.Create(texture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
        parchmentSprite.name = "BookParchmentSprite";
        parchmentSprite.hideFlags = HideFlags.HideAndDontSave;
        return parchmentSprite;
    }

    private static Color Hex(string html)
    {
        return ColorUtility.TryParseHtmlString(html, out Color color) ? color : Color.white;
    }

    private static void PlaceTopLeft(RectTransform rect, Vector2 position, Vector2 size)
    {
        CultivationUIFactory.Place(rect, new Vector2(0f, 1f), new Vector2(0f, 1f), position, size);
    }

    private static void PlaceTopCenter(RectTransform rect, Vector2 position, Vector2 size)
    {
        CultivationUIFactory.Place(rect, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), position, size);
    }

    private static void PlaceTopRight(RectTransform rect, Vector2 position, Vector2 size)
    {
        CultivationUIFactory.Place(rect, new Vector2(1f, 1f), new Vector2(1f, 1f), position, size);
    }

    private static void PlaceBottomLeft(RectTransform rect, Vector2 position, Vector2 size)
    {
        CultivationUIFactory.Place(rect, new Vector2(0f, 0f), new Vector2(0f, 0f), position, size);
    }

    private static void PlaceBottomCenter(RectTransform rect, Vector2 position, Vector2 size)
    {
        CultivationUIFactory.Place(rect, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), position, size);
    }

    private static void PlaceBottomRight(RectTransform rect, Vector2 position, Vector2 size)
    {
        CultivationUIFactory.Place(rect, new Vector2(1f, 0f), new Vector2(1f, 0f), position, size);
    }
}
