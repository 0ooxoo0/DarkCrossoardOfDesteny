using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Лёгкий тост культивации: показывает причину отказа медитации и последствия
/// прерывания с цифрами. Не перехватывает клики и сам скрывается по таймеру.
/// </summary>
[DisallowMultipleComponent]
public class CultivationToastUI : MonoBehaviour
{
    private Image background;
    private TextMeshProUGUI label;
    private float timer;

    public string CurrentMessage { get; private set; } = string.Empty;
    public float Remaining => Mathf.Max(0f, timer);
    public bool IsShowing => timer > 0f && gameObject.activeSelf;

    public void Build(Transform parent)
    {
        var root = (RectTransform)transform;
        root.SetParent(parent, false);
        root.anchorMin = new Vector2(0.5f, 1f);
        root.anchorMax = new Vector2(0.5f, 1f);
        root.pivot = new Vector2(0.5f, 1f);
        root.anchoredPosition = new Vector2(0f, -78f);
        root.sizeDelta = new Vector2(1120f, 68f);

        background = CultivationUIFactory.CreatePanel("Background", root,
            new Color(0.055f, 0.06f, 0.075f, 0.95f));
        CultivationUIFactory.Stretch(background.rectTransform);
        background.raycastTarget = false;
        CultivationUIFactory.AddGoldBorder(background, 0.7f, 1.2f);

        label = CultivationUIFactory.CreateText("Message", root, string.Empty, 16f,
            CultivationUIFactory.TextMain, TextAlignmentOptions.Center);
        CultivationUIFactory.Stretch(label.rectTransform);
        label.margin = new Vector4(18f, 6f, 18f, 6f);
        label.textWrappingMode = TextWrappingModes.Normal;
        label.raycastTarget = false;

        gameObject.SetActive(false);
    }

    public void Show(string message, float duration = 6f)
    {
        if (string.IsNullOrEmpty(message) || label == null) return;

        CurrentMessage = message;
        label.text = message;
        timer = Mathf.Max(0.5f, duration);
        if (!gameObject.activeSelf) gameObject.SetActive(true);
        transform.SetAsLastSibling();
    }

    public void Hide()
    {
        timer = 0f;
        CurrentMessage = string.Empty;
        if (background != null) background.raycastTarget = false;
        if (gameObject.activeSelf) gameObject.SetActive(false);
    }

    private void Update()
    {
        Tick(Time.unscaledDeltaTime);
    }

    internal void Tick(float deltaTime)
    {
        if (timer <= 0f) return;
        timer -= Mathf.Max(0f, deltaTime);
        if (timer <= 0f) Hide();
    }
}
