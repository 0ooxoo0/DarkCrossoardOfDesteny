using DarkCrossroad.World;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

/// <summary>
/// Рантайм-обвязка полной карты мира: клик по миникарте в Alt-режиме открывает карту,
/// карта сама освобождает курсор и блокирует боевой ввод, а кнопки «Инвентарь» /
/// «Настройки Дао» / «Закрыть» (рисуются IMGUI в WorldMapOverlay) ведут в нужные панели.
/// Также закрывает карту, если поверх неё открылось другое меню.
/// </summary>
[DefaultExecutionOrder(-100)]
[DisallowMultipleComponent]
public class MapOverlayPanelUI : MonoBehaviour
{
    private readonly HudModalProbe modalProbe = new HudModalProbe();
    private WorldMapOverlay worldMap;
    private bool wasFullMapOpen;
    private bool ownsOverlayState;
    private float nextOverlayScan;

    public bool IsBound => worldMap != null;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void InitializeOnLoad()
    {
        SceneManager.sceneLoaded -= HandleSceneLoaded;
        SceneManager.sceneLoaded += HandleSceneLoaded;
        Setup(SceneManager.GetActiveScene());
    }

    private static void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        HudPointerMode.SetMapOverlayActive(false);
        Setup(scene);
    }

    private static void Setup(Scene scene)
    {
        if (!scene.IsValid() || !scene.isLoaded) return;
        if (FindFirstObjectByType<MapOverlayPanelUI>(FindObjectsInactive.Include) != null) return;

        WorldMapOverlay overlay = FindFirstObjectByType<WorldMapOverlay>(FindObjectsInactive.Include);
        if (overlay == null) return;

        var go = new GameObject("[Map Overlay UI]");
        SceneManager.MoveGameObjectToScene(go, scene);
        go.AddComponent<MapOverlayPanelUI>().Bind(overlay);
    }

    /// <summary>Привязывает обвязку к оверлею карты (используется бутстрапом и тестами).</summary>
    public void Bind(WorldMapOverlay overlay)
    {
        if (worldMap == overlay) return;
        UnbindEvents();
        worldMap = overlay;
        wasFullMapOpen = false;
        if (worldMap != null)
        {
            worldMap.InventoryRequested += HandleInventoryRequested;
            worldMap.DaoSettingsRequested += HandleDaoSettingsRequested;
        }
    }

    private void OnDestroy()
    {
        UnbindEvents();
        if (ownsOverlayState)
        {
            ownsOverlayState = false;
            HudPointerMode.SetMapOverlayActive(false);
        }
        modalProbe.Reset();
    }

    private void UnbindEvents()
    {
        if (worldMap == null) return;
        worldMap.InventoryRequested -= HandleInventoryRequested;
        worldMap.DaoSettingsRequested -= HandleDaoSettingsRequested;
    }

    private void Update()
    {
        if (worldMap == null)
        {
            EnsureOverlay();
            if (worldMap == null) return;
        }

        SyncMapState();
        HandleMinimapClick();
    }

    private void EnsureOverlay()
    {
        if (Time.unscaledTime < nextOverlayScan) return;
        nextOverlayScan = Time.unscaledTime + 1f;
        WorldMapOverlay overlay = FindFirstObjectByType<WorldMapOverlay>(FindObjectsInactive.Include);
        if (overlay != null) Bind(overlay);
    }

    private void HandleMinimapClick()
    {
        if (worldMap == null || worldMap.IsFullMapOpen || worldMap.HudHidden) return;
        if (!HudPointerMode.IsActive || Mouse.current == null) return;
        if (!Mouse.current.leftButton.wasPressedThisFrame) return;
        if (!worldMap.IsPointerOverMinimap(Mouse.current.position.ReadValue())) return;

        worldMap.OpenFullMap();
        SyncMapState();
    }

    /// <summary>Синхронизирует состояние карты: открытие/закрытие, курсор, автозакрытие при меню.</summary>
    private void SyncMapState()
    {
        if (worldMap == null) return;

        bool isOpen = worldMap.IsFullMapOpen;
        if (isOpen && modalProbe.IsAnyModalOpen(includeFullMap: false))
        {
            worldMap.CloseFullMap();
            isOpen = false;
        }

        if (isOpen == wasFullMapOpen) return;

        wasFullMapOpen = isOpen;
        if (isOpen) EnterMapState();
        else ExitMapState();
    }

    private void EnterMapState()
    {
        ownsOverlayState = true;
        HudPointerMode.SetMapOverlayActive(true);
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    private void ExitMapState()
    {
        ownsOverlayState = false;
        HudPointerMode.SetMapOverlayActive(false);

        if (HudAltModeController.IsHeld || HudPointerMode.IsActive) return;
        if (modalProbe.IsAnyModalOpen(includeFullMap: false)) return;

        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    private void HandleInventoryRequested()
    {
        if (GameMenuController.Instance != null)
        {
            GameMenuController.Instance.OpenInventory();
            return;
        }

        InventoryPanelUI panel = FindFirstObjectByType<InventoryPanelUI>(FindObjectsInactive.Include);
        if (panel != null) panel.Open();
    }

    private void HandleDaoSettingsRequested()
    {
        DaoSettingsPanelUI panel = CultivationUIRoot.Instance != null ? CultivationUIRoot.Instance.DaoSettings : null;
        if (panel == null) panel = FindFirstObjectByType<DaoSettingsPanelUI>(FindObjectsInactive.Include);
        if (panel != null) panel.OpenTab(DaoSettingsPanelModel.Techniques);
    }

    internal void TickForTests()
    {
        // В тестах объекты-панели могут создаваться между тиками — сбрасываем кэш проб.
        modalProbe.Reset();
        SyncMapState();
    }
}
