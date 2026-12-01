using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Строит ту же панель настроек звука кодом — для сцен без нарисованного UI
/// (AutoMap, Menu). Компонент AudioSettingsPanel вешает бутстрап, здесь только визуал.
/// </summary>
public static class AudioSettingsPanelFactory
{
    private static readonly Color PanelColor = new Color32(0x1B, 0x14, 0x10, 0xF0);
    private static readonly Color BorderColor = new Color32(0xC8, 0xA4, 0x5C, 0xFF);
    private static readonly Color TextColor = new Color32(0xE6, 0xE1, 0xD6, 0xFF);
    private static readonly Color MutedColor = new Color32(0x9A, 0x95, 0x8A, 0xFF);

    private static Font cachedFont;

    public const string RuntimeName = "Настройки звука (Runtime)";

    public static GameObject CreateRuntime()
    {
        EnsureEventSystem();

        var root = new GameObject(RuntimeName, typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        var canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 100;

        var scaler = root.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        var rootRect = (RectTransform)root.transform;
        rootRect.anchorMin = Vector2.zero;
        rootRect.anchorMax = Vector2.one;
        rootRect.offsetMin = Vector2.zero;
        rootRect.offsetMax = Vector2.zero;

        // Затемнение: блокирует клики по миру, пока открыты настройки.
        Image dim = CreateImage("Dim", rootRect, new Color(0f, 0f, 0f, 0.72f));
        Stretch(dim.rectTransform);

        Image panel = CreateImage("Panel", rootRect, PanelColor);
        RectTransform panelRect = panel.rectTransform;
        panelRect.anchorMin = new Vector2(0.5f, 0.5f);
        panelRect.anchorMax = new Vector2(0.5f, 0.5f);
        panelRect.pivot = new Vector2(0.5f, 0.5f);
        panelRect.anchoredPosition = Vector2.zero;
        panelRect.sizeDelta = new Vector2(560f, 620f);

        AddBorder(panel.gameObject, BorderColor, 2f);

        CreateText(panelRect, "Title", "НАСТРОЙКИ ЗВУКА", 28, BorderColor,
            new Vector2(0f, -40f), new Vector2(520f, 44f), TextAnchor.MiddleCenter);

        string[] rows =
        {
            "Общая громкость",
            "Музыка",
            "Кнопки",
            "Окружение",
            "Удары",
            "Передвижение"
        };

        for (int i = 0; i < rows.Length; i++)
        {
            float y = 40f - i * 62f;
            CreateSliderRow(panelRect, rows[i], y);
        }

        CreateToggleRow(panelRect, "Звук вкл", -330f);

        CreateButton(panelRect, "Проверить", new Vector2(-140f, -400f), null);
        CreateButton(panelRect, "Сброс", new Vector2(0f, -400f), null);
        CreateButton(panelRect, "Закрыть", new Vector2(140f, -400f), null);

        // Заголовки строк — те же имена, что и в нарисованной панели Game.unity,
        // чтобы AudioSettingsPanel нашёл их одинаковым поиском.
        CreateText(panelRect, "Назад (1)", "", 1, MutedColor, Vector2.zero, Vector2.zero, TextAnchor.MiddleCenter);

        return root;
    }

    public static Canvas FindOrCreateCanvas()
    {
        Canvas existing = UnityEngine.Object.FindFirstObjectByType<Canvas>();
        if (existing != null && existing.renderMode == RenderMode.ScreenSpaceOverlay) return existing;

        var go = new GameObject("Audio Canvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        var canvas = go.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;

        var scaler = go.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        return canvas;
    }

    public static void EnsureEventSystem()
    {
        if (UnityEngine.Object.FindFirstObjectByType<EventSystem>() != null) return;

        var go = new GameObject("EventSystem", typeof(EventSystem));

        Type module = Type.GetType("UnityEngine.InputSystem.UI.InputSystemUIInputModule, Unity.InputSystem");
        if (module != null) go.AddComponent(module);
        else go.AddComponent<StandaloneInputModule>();
    }

    private static void CreateSliderRow(RectTransform parent, string label, float y)
    {
        var row = new GameObject(label, typeof(RectTransform));
        var rect = (RectTransform)row.transform;
        rect.SetParent(parent, false);
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = new Vector2(0f, y);
        rect.sizeDelta = new Vector2(460f, 44f);

        CreateText(rect, "Label", label, 20, TextColor, new Vector2(-150f, 0f), new Vector2(220f, 36f), TextAnchor.MiddleLeft);

        var sliderGo = new GameObject("Slider", typeof(RectTransform), typeof(Slider));
        var sliderRect = (RectTransform)sliderGo.transform;
        sliderRect.SetParent(rect, false);
        sliderRect.anchorMin = new Vector2(0.5f, 0.5f);
        sliderRect.anchorMax = new Vector2(0.5f, 0.5f);
        sliderRect.pivot = new Vector2(0.5f, 0.5f);
        sliderRect.anchoredPosition = new Vector2(20f, 0f);
        sliderRect.sizeDelta = new Vector2(200f, 16f);

        Image background = CreateImage("Background", sliderRect, new Color(0.12f, 0.10f, 0.08f, 1f));
        Stretch(background.rectTransform);

        var fillArea = new GameObject("Fill Area", typeof(RectTransform));
        var fillAreaRect = (RectTransform)fillArea.transform;
        fillAreaRect.SetParent(sliderRect, false);
        fillAreaRect.anchorMin = new Vector2(0f, 0.25f);
        fillAreaRect.anchorMax = new Vector2(1f, 0.75f);
        fillAreaRect.offsetMin = new Vector2(0f, 0f);
        fillAreaRect.offsetMax = new Vector2(-16f, 0f);

        Image fill = CreateImage("Fill", fillAreaRect, BorderColor);
        Stretch(fill.rectTransform);

        var handleArea = new GameObject("Handle Slide Area", typeof(RectTransform));
        var handleAreaRect = (RectTransform)handleArea.transform;
        handleAreaRect.SetParent(sliderRect, false);
        handleAreaRect.anchorMin = Vector2.zero;
        handleAreaRect.anchorMax = Vector2.one;
        handleAreaRect.offsetMin = new Vector2(8f, 0f);
        handleAreaRect.offsetMax = new Vector2(-8f, 0f);

        Image handle = CreateImage("Handle", handleAreaRect, TextColor);
        handle.rectTransform.sizeDelta = new Vector2(16f, 26f);

        var slider = sliderGo.GetComponent<Slider>();
        slider.fillRect = fill.rectTransform;
        slider.handleRect = handle.rectTransform;
        slider.targetGraphic = handle;
        slider.direction = Slider.Direction.LeftToRight;
        slider.minValue = 0f;
        slider.maxValue = 1f;

        CreateText(rect, "Value", label + ": 100%", 18, MutedColor,
            new Vector2(180f, 0f), new Vector2(120f, 32f), TextAnchor.MiddleRight);
    }

    private static void CreateToggleRow(RectTransform parent, string label, float y)
    {
        var row = new GameObject(label, typeof(RectTransform), typeof(Toggle));
        var rect = (RectTransform)row.transform;
        rect.SetParent(parent, false);
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = new Vector2(0f, y);
        rect.sizeDelta = new Vector2(240f, 40f);

        Image background = CreateImage("Background", rect, new Color(0.12f, 0.10f, 0.08f, 1f));
        background.rectTransform.anchorMin = new Vector2(0f, 0.5f);
        background.rectTransform.anchorMax = new Vector2(0f, 0.5f);
        background.rectTransform.pivot = new Vector2(0f, 0.5f);
        background.rectTransform.anchoredPosition = new Vector2(0f, 0f);
        background.rectTransform.sizeDelta = new Vector2(28f, 28f);

        Image checkmark = CreateImage("Checkmark", background.rectTransform, BorderColor);
        Stretch(checkmark.rectTransform, 5f);

        CreateText(rect, "Label", label, 20, TextColor, new Vector2(80f, 0f), new Vector2(160f, 32f), TextAnchor.MiddleLeft);

        var toggle = row.GetComponent<Toggle>();
        toggle.targetGraphic = background;
        toggle.graphic = checkmark;
        toggle.isOn = true;
    }

    private static Button CreateButton(RectTransform parent, string label, Vector2 position, Action onClick)
    {
        var go = new GameObject(label, typeof(RectTransform), typeof(Image), typeof(Button));
        var rect = (RectTransform)go.transform;
        rect.SetParent(parent, false);
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = new Vector2(120f, 44f);

        var image = go.GetComponent<Image>();
        image.color = new Color(0.18f, 0.14f, 0.10f, 1f);

        var button = go.GetComponent<Button>();
        button.targetGraphic = image;
        if (onClick != null) button.onClick.AddListener(() => onClick());

        CreateText(rect, "Label", label, 20, BorderColor, Vector2.zero, Vector2.zero, TextAnchor.MiddleCenter, true);
        return button;
    }

    private static Text CreateText(RectTransform parent, string name, string value, int size, Color color,
                                   Vector2 position, Vector2 sizeDelta, TextAnchor anchor, bool stretch = false)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Text));
        var rect = (RectTransform)go.transform;
        rect.SetParent(parent, false);

        if (stretch)
        {
            Stretch(rect);
        }
        else
        {
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = sizeDelta;
        }

        var text = go.GetComponent<Text>();
        text.text = value;
        text.font = Font;
        text.fontSize = size;
        text.color = color;
        text.alignment = anchor;
        text.horizontalOverflow = HorizontalWrapMode.Overflow;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        text.raycastTarget = false;
        return text;
    }

    private static Image CreateImage(string name, Transform parent, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        var rect = (RectTransform)go.transform;
        rect.SetParent(parent, false);

        var image = go.GetComponent<Image>();
        image.color = color;
        image.raycastTarget = name == "Dim" || name == "Background";
        return image;
    }

    private static void AddBorder(GameObject target, Color color, float thickness)
    {
        var border = new GameObject("Border", typeof(RectTransform), typeof(Image));
        var rect = (RectTransform)border.transform;
        rect.SetParent(target.transform, false);
        Stretch(rect);

        var image = border.GetComponent<Image>();
        image.color = color;
        image.raycastTarget = false;

        var outline = border.AddComponent<Outline>();
        outline.effectColor = color;
        outline.effectDistance = new Vector2(thickness, thickness);
        image.color = new Color(0f, 0f, 0f, 0f);
    }

    private static void Stretch(RectTransform rect, float padding = 0f)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = new Vector2(padding, padding);
        rect.offsetMax = new Vector2(-padding, -padding);
    }

    private static Font Font
    {
        get
        {
            if (cachedFont != null) return cachedFont;

            cachedFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (cachedFont == null) cachedFont = Font.CreateDynamicFontFromOSFont("Segoe UI", 18);
            return cachedFont;
        }
    }
}