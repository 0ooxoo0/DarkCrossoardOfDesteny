using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Информационный HUD-чип «Знамение Небес» под миникартой (top-right).
/// Обновляется по событию OnChanged и раз в 30 секунд (таймер до полуночи),
/// не перехватывает ввод и не аллоцирует строки каждый кадр.
/// </summary>
[DisallowMultipleComponent]
public class RetentionHudChipUI : MonoBehaviour
{
    private const float RefreshIntervalSeconds = 30f;
    private const float ChipWidth = 360f;
    private const float ChipHeight = 72f;
    private const float RightOffset = 12f;
    private const float TopOffset = 224f; // ниже миникарты 200×200

    private RetentionService service;
    private TextMeshProUGUI omenLabel;
    private TextMeshProUGUI stonesLabel;
    private float nextRefreshTime;
    private string lastOmenLine = string.Empty;
    private string lastStonesLine = string.Empty;

    public void Build(RetentionService retentionService, Transform parent)
    {
        service = retentionService;

        var root = (RectTransform)transform;
        root.SetParent(parent, false);
        root.anchorMin = new Vector2(1f, 1f);
        root.anchorMax = new Vector2(1f, 1f);
        root.pivot = new Vector2(1f, 1f);
        root.anchoredPosition = new Vector2(-RightOffset, -TopOffset);
        root.sizeDelta = new Vector2(ChipWidth, ChipHeight);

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
            new Vector2(14f, -8f), new Vector2(ChipWidth - 28f, 26f));
        omenLabel.overflowMode = TextOverflowModes.Ellipsis;

        stonesLabel = CultivationUIFactory.CreateText("Stones", root, string.Empty, 14f,
            CultivationUIFactory.TextMain, TextAlignmentOptions.MidlineLeft);
        CultivationUIFactory.Place(stonesLabel.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f),
            new Vector2(14f, 8f), new Vector2(ChipWidth - 28f, 24f));

        if (service != null) service.OnChanged += HandleServiceChanged;
        nextRefreshTime = Time.unscaledTime + RefreshIntervalSeconds;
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
        if (Time.unscaledTime < nextRefreshTime) return;
        nextRefreshTime = Time.unscaledTime + RefreshIntervalSeconds;
        Refresh();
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

        string omenLine = RetentionPanelModel.FormatHudOmenLine(service.State, DateTime.Now);
        if (omenLine != lastOmenLine && omenLabel != null)
        {
            omenLabel.text = omenLine;
            lastOmenLine = omenLine;
        }

        string stonesLine = RetentionPanelModel.FormatHudStonesLine(service.State);
        if (stonesLine != lastStonesLine && stonesLabel != null)
        {
            stonesLabel.text = stonesLine;
            lastStonesLine = stonesLine;
        }
    }
}
