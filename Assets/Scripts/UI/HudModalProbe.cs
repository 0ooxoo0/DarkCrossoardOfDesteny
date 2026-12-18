using DarkCrossroad.World;
using UnityEngine;

/// <summary>
/// Дешёвая проверка «открыт ли любой модальный экран/меню» с кэшем ссылок:
/// используется Alt-режимом и панелью полной карты в Update без поиска объектов каждый кадр.
/// </summary>
public sealed class HudModalProbe
{
    private UiManager uiManager;
    private InventoryPanelUI inventoryPanel;
    private BookReaderUI bookReader;
    private WorldMapOverlay worldMap;
    private float nextScanTime;

    public void Reset()
    {
        uiManager = null;
        inventoryPanel = null;
        bookReader = null;
        worldMap = null;
        nextScanTime = 0f;
    }

    /// <summary>Открыт ли хоть один модальный экран (включая полную карту, если попросить).</summary>
    public bool IsAnyModalOpen(bool includeFullMap = true)
    {
        if (PauseCoordinator.IsPaused) return true;

        GameMenuController menu = GameMenuController.Instance;
        if (menu != null && (menu.IsAnyPanelOpen || menu.IsPauseOpen)) return true;

        CultivationUIRoot root = CultivationUIRoot.Instance;
        if (root != null && root.HasAnyOpenPanel) return true;

        RetentionService retention = RetentionService.Instance;
        if (retention != null && retention.IsPanelOpen) return true;

        RefreshReferences();

        if (uiManager != null && uiManager.IsOpen) return true;
        if (inventoryPanel != null && inventoryPanel.IsOpen) return true;
        if (bookReader != null && bookReader.IsOpen) return true;
        if (includeFullMap && worldMap != null && worldMap.IsFullMapOpen) return true;
        return false;
    }

    private void RefreshReferences()
    {
        bool missing = uiManager == null || inventoryPanel == null || bookReader == null || worldMap == null;
        if (!missing) return;
        if (Time.unscaledTime < nextScanTime) return;

        nextScanTime = Time.unscaledTime + 1f;
        if (uiManager == null) uiManager = Object.FindFirstObjectByType<UiManager>(FindObjectsInactive.Include);
        if (inventoryPanel == null) inventoryPanel = Object.FindFirstObjectByType<InventoryPanelUI>(FindObjectsInactive.Include);
        if (bookReader == null) bookReader = Object.FindFirstObjectByType<BookReaderUI>(FindObjectsInactive.Include);
        if (worldMap == null) worldMap = Object.FindFirstObjectByType<WorldMapOverlay>(FindObjectsInactive.Include);
    }
}
