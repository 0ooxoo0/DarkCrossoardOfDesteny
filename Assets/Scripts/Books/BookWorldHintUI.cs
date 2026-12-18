using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Нижняя подсказка мира: «[E] Прочитать „...“» или предупреждение о полном инвентаре.
/// Живёт отдельно от читалки, чтобы читалка могла полностью выключаться, когда закрыта.
/// </summary>
[DisallowMultipleComponent]
public class BookWorldHintUI : MonoBehaviour
{
    private static readonly Color HintGold = new Color(0.93f, 0.83f, 0.62f, 1f);
    private static readonly Color HintWarning = new Color(0.93f, 0.55f, 0.42f, 1f);
    private static readonly Color HintBackground = new Color(0.055f, 0.048f, 0.042f, 0.93f);

    private TextMeshProUGUI label;
    private Outline outline;
    private bool built;

    public bool IsVisible => built && gameObject.activeSelf;
    public string CurrentText => label != null ? label.text : string.Empty;

    /// <summary>Находит существующую подсказку или создаёт её под указанным Canvas.</summary>
    public static BookWorldHintUI EnsureExists(Transform canvasParent)
    {
        BookWorldHintUI existing = FindFirstObjectByType<BookWorldHintUI>(FindObjectsInactive.Include);
        if (existing != null)
        {
            if (!existing.built) existing.Build();
            return existing;
        }

        if (canvasParent == null)
        {
            Canvas canvas = CultivationUIFactory.FindOrCreateCanvas();
            canvasParent = canvas.transform;
        }

        var root = CultivationUIFactory.CreateRect("Book World Hint", canvasParent);
        var hint = root.gameObject.AddComponent<BookWorldHintUI>();
        hint.Build();
        return hint;
    }

    private void Build()
    {
        if (built) return;
        built = true;

        var rect = (RectTransform)transform;
        CultivationUIFactory.Place(rect, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
            new Vector2(0f, 96f), new Vector2(820f, 48f));

        var background = gameObject.AddComponent<Image>();
        background.sprite = CultivationUIFactory.RoundedSprite;
        background.type = Image.Type.Sliced;
        background.color = HintBackground;
        background.raycastTarget = false;

        outline = gameObject.AddComponent<Outline>();
        outline.effectColor = new Color(CultivationUIFactory.Gold.r, CultivationUIFactory.Gold.g, CultivationUIFactory.Gold.b, 0.55f);
        outline.effectDistance = new Vector2(1.4f, -1.4f);
        outline.useGraphicAlpha = false;

        label = CultivationUIFactory.CreateText("Label", transform, string.Empty, 21f, HintGold,
            TextAlignmentOptions.Center);
        CultivationUIFactory.Stretch(label.rectTransform);
        label.margin = new Vector4(22f, 0f, 22f, 0f);
        label.enableAutoSizing = true;
        label.fontSizeMin = 15f;
        label.fontSizeMax = 21f;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        label.overflowMode = TextOverflowModes.Ellipsis;

        gameObject.SetActive(false);
    }

    /// <summary>Показывает подсказку. Пустая строка скрывает её.</summary>
    public void Show(string text, bool warning = false)
    {
        if (!built) Build();
        if (string.IsNullOrWhiteSpace(text))
        {
            Hide();
            return;
        }

        label.text = text;
        label.color = warning ? HintWarning : HintGold;
        if (outline != null)
        {
            Color accent = warning ? HintWarning : CultivationUIFactory.Gold;
            outline.effectColor = new Color(accent.r, accent.g, accent.b, 0.55f);
        }

        if (!gameObject.activeSelf) gameObject.SetActive(true);
        transform.SetAsLastSibling();
    }

    public void Hide()
    {
        if (built && gameObject.activeSelf) gameObject.SetActive(false);
    }
}
