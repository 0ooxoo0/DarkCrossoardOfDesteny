using System;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Интерфейс для панелей настроек, которые должны перехватывать закрытие
/// (кнопка «Назад», Esc, F10) и при несохранённых изменениях спрашивать
/// «Сохранить или отменить?».
/// </summary>
public interface ISettingsCloseGuard
{
    /// <summary>
    /// Возвращает true, если панель закрыта (или может быть закрыта штатно).
    /// false — закрытие перехвачено и показан диалог подтверждения.
    /// </summary>
    bool TryCloseFromMenu();
}

/// <summary>
/// Модальный диалог выхода из панели настроек с несохранёнными изменениями.
/// Строится в рантайме поверх любого Canvas и не завязан на ручную разметку сцен.
/// </summary>
[DisallowMultipleComponent]
public sealed class SettingsSavePrompt : MonoBehaviour
{
    private const int PromptSortingOrder = 2000;

    private static SettingsSavePrompt active;

    public static int EscapeConsumedFrame { get; private set; } = -1;
    public static bool EscapeConsumedThisFrame => EscapeConsumedFrame == Time.frameCount;

    private GameObject owner;
    private Action onSave;
    private Action onRevert;
    private Action onCancel;
    private bool resolved;

    public static bool IsOpen => active != null && active.gameObject != null && active.gameObject.activeSelf;

    public static SettingsSavePrompt Show(GameObject owner, string title, string message,
        Action onSave, Action onRevert, Action onCancel = null)
    {
        if (active != null)
        {
            SettingsSavePrompt previous = active;
            active = null;
            if (previous != null)
            {
                previous.gameObject.SetActive(false);
                Destroy(previous.gameObject);
            }
        }

        CultivationUIFactory.EnsureEventSystem();

        var root = new GameObject("[Settings Save Prompt]",
            typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        var canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = PromptSortingOrder;

        var scaler = root.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        var prompt = root.AddComponent<SettingsSavePrompt>();
        prompt.owner = owner;
        prompt.onSave = onSave;
        prompt.onRevert = onRevert;
        prompt.onCancel = onCancel;
        prompt.Build(title, message);
        active = prompt;

        if (Cursor.lockState != CursorLockMode.None) Cursor.lockState = CursorLockMode.None;
        if (!Cursor.visible) Cursor.visible = true;
        return prompt;
    }

    /// <summary>Закрывает диалог, если он принадлежит указанной панели (без вызова колбэков).</summary>
    public static void CloseFor(GameObject panelOwner)
    {
        if (active == null) return;
        if (active.owner != panelOwner) return;

        SettingsSavePrompt prompt = active;
        active = null;
        prompt.onSave = null;
        prompt.onRevert = null;
        prompt.onCancel = null;
        if (prompt != null)
        {
            prompt.gameObject.SetActive(false);
            Destroy(prompt.gameObject);
        }
    }

    /// <summary>Обрабатывает Esc как «Назад» (остаться в настройках).</summary>
    public static bool HandleEscape()
    {
        if (!IsOpen) return false;
        EscapeConsumedFrame = Time.frameCount;
        active.Cancel();
        return true;
    }

    public static void CloseActive()
    {
        if (active == null) return;
        SettingsSavePrompt prompt = active;
        active = null;
        prompt.onSave = null;
        prompt.onRevert = null;
        prompt.onCancel = null;
        if (prompt != null)
        {
            prompt.gameObject.SetActive(false);
            Destroy(prompt.gameObject);
        }
    }

    private void Update()
    {
        if (active != this) return;

        // Если в сцене нет GameMenuController, Esc обрабатываем здесь.
        if (GameMenuController.Instance == null && Keyboard.current != null &&
            Keyboard.current.escapeKey.wasPressedThisFrame)
        {
            EscapeConsumedFrame = Time.frameCount;
            Cancel();
        }
    }

    private void OnDestroy()
    {
        if (active == this) active = null;
    }

    private void Build(string title, string message)
    {
        var rootRect = (RectTransform)transform;
        CultivationUIFactory.Stretch(rootRect);

        Image dim = CultivationUIFactory.CreateImage("Dim", transform, new Color(0f, 0f, 0f, 0.68f));
        CultivationUIFactory.Stretch(dim.rectTransform);
        dim.raycastTarget = true;

        Image window = CultivationUIFactory.CreatePanel("Window", transform,
            new Color(0.07f, 0.08f, 0.1f, 0.98f));
        CultivationUIFactory.Place(window.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
            Vector2.zero, new Vector2(680f, 340f));
        window.raycastTarget = true;

        TextMeshProUGUI titleLabel = CultivationUIFactory.CreateText("Title", window.rectTransform,
            string.IsNullOrEmpty(title) ? "Сохранить изменения?" : title, 26f,
            CultivationUIFactory.Gold, TextAlignmentOptions.Center);
        CultivationUIFactory.Place(titleLabel.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
            new Vector2(0f, -28f), new Vector2(620f, 44f));

        TextMeshProUGUI messageLabel = CultivationUIFactory.CreateText("Message", window.rectTransform,
            message ?? string.Empty, 18f, CultivationUIFactory.TextMain, TextAlignmentOptions.Center);
        messageLabel.textWrappingMode = TextWrappingModes.Normal;
        CultivationUIFactory.Place(messageLabel.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
            new Vector2(0f, 14f), new Vector2(600f, 96f));

        Button save = CultivationUIFactory.CreateButton("Save", window.rectTransform, "Сохранить",
            new Vector2(190f, 50f), ConfirmSave, CultivationUIFactory.Success, 17f);
        CultivationUIFactory.Place((RectTransform)save.transform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
            new Vector2(-204f, 34f), new Vector2(190f, 50f));

        Button revert = CultivationUIFactory.CreateButton("Revert", window.rectTransform, "Отменить изменения",
            new Vector2(190f, 50f), ConfirmRevert, CultivationUIFactory.Danger, 16f);
        CultivationUIFactory.Place((RectTransform)revert.transform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
            new Vector2(0f, 34f), new Vector2(190f, 50f));

        Button back = CultivationUIFactory.CreateButton("Back", window.rectTransform, "Назад",
            new Vector2(190f, 50f), Cancel, CultivationUIFactory.GoldDim, 17f);
        CultivationUIFactory.Place((RectTransform)back.transform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
            new Vector2(204f, 34f), new Vector2(190f, 50f));
    }

    private void ConfirmSave()
    {
        if (resolved) return;
        resolved = true;

        Action callback = onSave;
        CloseWithoutCallbacks();
        callback?.Invoke();
    }

    private void ConfirmRevert()
    {
        if (resolved) return;
        resolved = true;

        Action callback = onRevert;
        CloseWithoutCallbacks();
        callback?.Invoke();
    }

    private void Cancel()
    {
        if (resolved) return;
        resolved = true;

        Action callback = onCancel;
        CloseWithoutCallbacks();
        callback?.Invoke();
    }

    private void CloseWithoutCallbacks()
    {
        if (active == this) active = null;
        onSave = null;
        onRevert = null;
        onCancel = null;
        owner = null;
        resolved = true;
        if (gameObject != null)
        {
            gameObject.SetActive(false);
            Destroy(gameObject);
        }
    }
}
