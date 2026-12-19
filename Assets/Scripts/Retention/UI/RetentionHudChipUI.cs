using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Информационный HUD-чип «Знамение Небес» под миникартой (top-right).
/// Позиция считается от пикселей IMGUI-миникарты и пересчитывается при смене
/// разрешения/масштаба Canvas, чтобы чип не перекрывался на любых экранах.
/// Обновляется по событию OnChanged и раз в 30 секунд (таймер до полуночи),
/// не перехватывает ввод и не аллоцирует строки каждый кадр.
/// </summary>
[DisallowMultipleComponent]
public class RetentionHudChipUI : MonoBehaviour
{
    private const float RefreshIntervalSeconds = 30f;
    private const float LayoutCheckIntervalSeconds = 0.5f;
    private const float DateCheckThrottleSeconds = 1f;
    private const float ChipWidth = RetentionHudLayout.ChipWidth;
    private const float ChipHeight = RetentionHudLayout.ChipHeight;

    private RetentionService service;
    private Canvas parentCanvas;
    private TextMeshProUGUI omenLabel;
    private TextMeshProUGUI tasksLabel;
    private TextMeshProUGUI stonesLabel;
    private float nextRefreshTime;
    private float nextLayoutCheckTime;
    private float nextDateCheckTime;
    private float lastCanvasScale = -1f;
    private int lastScreenWidth = -1;
    private int lastScreenHeight = -1;
    private string lastOmenLine = string.Empty;
    private string lastTasksLine = string.Empty;
    private string lastStonesLine = string.Empty;

    public void Build(RetentionService retentionService, Transform parent)
    {
        service = retentionService;

        var root = (RectTransform)transform;
        root.SetParent(parent, false);
        root.anchorMin = new Vector2(1f, 1f);
        root.anchorMax = new Vector2(1f, 1f);
        root.pivot = new Vector2(1f, 1f);
        root.sizeDelta = new Vector2(ChipWidth, ChipHeight);
        parentCanvas = parent != null ? parent.GetComponentInParent<Canvas>() : null;
        ApplyPosition(ResolveCanvasScale(), true);

        Image panel = CultivationUIFactory.CreatePanel("Background", root, new Color(0.05f, 0.06f, 0.08f, 0.92f));
        CultivationUIFactory.Stretch(panel.rectTransform);
        panel.raycastTarget = true;

        // Клик по чипу открывает панель «Знамения Небес» (в Alt-режиме курсор свободен).
        Button panelButton = panel.gameObject.AddComponent<Button>();
        panelButton.targetGraphic = panel;
        panelButton.transition = Selectable.Transition.ColorTint;
        panelButton.navigation = new Navigation { mode = Navigation.Mode.None };
        ColorBlock colors = panelButton.colors;
        colors.normalColor = new Color(0.9f, 0.9f, 0.9f, 1f);
        colors.highlightedColor = Color.white;
        colors.pressedColor = new Color(0.72f, 0.72f, 0.72f, 1f);
        colors.selectedColor = new Color(0.9f, 0.9f, 0.9f, 1f);
        colors.fadeDuration = 0.1f;
        panelButton.colors = colors;
        panelButton.onClick.AddListener(OpenPanel);

        omenLabel = CultivationUIFactory.CreateText("Omen", root, string.Empty, 15f,
            CultivationUIFactory.Gold, TextAlignmentOptions.MidlineLeft);
        CultivationUIFactory.Place(omenLabel.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(14f, -8f), new Vector2(ChipWidth - 28f, 24f));
        omenLabel.overflowMode = TextOverflowModes.Ellipsis;

        tasksLabel = CultivationUIFactory.CreateText("Tasks", root, string.Empty, 14f,
            CultivationUIFactory.TextMain, TextAlignmentOptions.MidlineLeft);
        CultivationUIFactory.Place(tasksLabel.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(14f, -32f), new Vector2(ChipWidth - 28f, 22f));
        tasksLabel.overflowMode = TextOverflowModes.Ellipsis;

        stonesLabel = CultivationUIFactory.CreateText("Stones", root, string.Empty, 14f,
            CultivationUIFactory.TextMain, TextAlignmentOptions.MidlineLeft);
        CultivationUIFactory.Place(stonesLabel.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(14f, -56f), new Vector2(ChipWidth - 28f, 24f));

        if (service != null) service.OnChanged += HandleServiceChanged;
        nextRefreshTime = Time.unscaledTime + RefreshIntervalSeconds;
        nextLayoutCheckTime = Time.unscaledTime + LayoutCheckIntervalSeconds;
        nextDateCheckTime = Time.unscaledTime;
        Refresh();
    }

    private void OnDestroy()
    {
        if (service != null) service.OnChanged -= HandleServiceChanged;
    }

    private void HandleServiceChanged()
    {
        Refresh();
    }

    private void Update()
    {
        if (Time.unscaledTime >= nextLayoutCheckTime)
        {
            nextLayoutCheckTime = Time.unscaledTime + LayoutCheckIntervalSeconds;
            UpdateLayoutIfNeeded();
        }

        if (Time.unscaledTime < nextRefreshTime) return;
        nextRefreshTime = Time.unscaledTime + RefreshIntervalSeconds;
        Refresh();
    }

    private float ResolveCanvasScale()
    {
        if (parentCanvas == null) parentCanvas = GetComponentInParent<Canvas>();
        float scale = parentCanvas != null ? parentCanvas.scaleFactor : 1f;
        if (scale <= 0.01f) scale = RetentionHudLayout.CanvasScaleFor(Screen.width, Screen.height);
        return scale;
    }

    private void UpdateLayoutIfNeeded()
    {
        float scale = ResolveCanvasScale();
        if (Mathf.Approximately(scale, lastCanvasScale) &&
            Screen.width == lastScreenWidth && Screen.height == lastScreenHeight)
            return;
        ApplyPosition(scale, false);
    }

    private void ApplyPosition(float scale, bool force)
    {
        if (!force && Mathf.Approximately(scale, lastCanvasScale) &&
            Screen.width == lastScreenWidth && Screen.height == lastScreenHeight)
            return;

        lastCanvasScale = scale;
        lastScreenWidth = Screen.width;
        lastScreenHeight = Screen.height;
        var root = transform as RectTransform;
        if (root != null) root.anchoredPosition = RetentionHudLayout.ComputeAnchoredPosition(scale);
    }

    /// <summary>Клик по HUD-чипу: открывает «Знамения Небес».</summary>
    public void OpenPanel()
    {
        RetentionService target = service != null ? service : RetentionService.Instance;
        if (target == null) return;
        target.OpenPanel();
    }

    public void Refresh()
    {
        if (service == null || service.State == null) return;

        // Смена даты в полночь: чип сам обновляет состояние, не дожидаясь 30-секундного опроса.
        if (RetentionState.TodayKey() != service.State.DayKey && Time.unscaledTime >= nextDateCheckTime)
        {
            nextDateCheckTime = Time.unscaledTime + DateCheckThrottleSeconds;
            service.RefreshNow();
        }

        string omenLine = RetentionPanelModel.FormatHudOmenLine(service.State, DateTime.Now);
        if (omenLine != lastOmenLine && omenLabel != null)
        {
            omenLabel.text = omenLine;
            lastOmenLine = omenLine;
        }

        string tasksLine = RetentionPanelModel.FormatHudTasksLine(service.State);
        if (tasksLine != lastTasksLine && tasksLabel != null)
        {
            tasksLabel.text = tasksLine;
            tasksLabel.color = RetentionPanelModel.HasClaimableRewards(service.State)
                ? CultivationUIFactory.Success
                : CultivationUIFactory.TextMain;
            lastTasksLine = tasksLine;
        }

        string stonesLine = RetentionPanelModel.FormatHudStonesLine(service.State);
        if (stonesLine != lastStonesLine && stonesLabel != null)
        {
            stonesLabel.text = stonesLine;
            lastStonesLine = stonesLine;
        }
    }
}
