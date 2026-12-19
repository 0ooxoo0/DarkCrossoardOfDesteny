using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Чистый стек владельцев паузы. Не зависит от Unity: позволяет тестировать
/// порядок открытия/закрытия панелей и возврат игры только после последнего владельца.
/// </summary>
public sealed class PauseStack
{
    private readonly List<string> owners = new List<string>();

    public int Count => owners.Count;
    public bool IsPaused => owners.Count > 0;
    public string Top => owners.Count > 0 ? owners[owners.Count - 1] : null;

    /// <summary>Добавляет владельца (повторный вызов для того же владельца — no-op).</summary>
    public bool Push(string owner)
    {
        if (string.IsNullOrEmpty(owner)) return false;
        if (owners.Contains(owner)) return false;
        owners.Add(owner);
        return true;
    }

    /// <summary>Убирает владельца. Возвращает true, если он действительно был в стеке.</summary>
    public bool Remove(string owner)
    {
        if (string.IsNullOrEmpty(owner)) return false;
        int index = owners.LastIndexOf(owner);
        if (index < 0) return false;
        owners.RemoveAt(index);
        return true;
    }

    public bool Contains(string owner)
    {
        return !string.IsNullOrEmpty(owner) && owners.Contains(owner);
    }

    /// <summary>Снимает верхнего владельца (закрытие верхней панели).</summary>
    public bool RemoveTop(out string owner)
    {
        owner = null;
        if (owners.Count == 0) return false;
        int index = owners.Count - 1;
        owner = owners[index];
        owners.RemoveAt(index);
        return true;
    }

    public void Clear()
    {
        owners.Clear();
    }
}

/// <summary>
/// Единая точка управления Time.timeScale для панелей культивации/алхимии:
/// пауза держится, пока в стеке есть хотя бы один владелец или открыто внешнее меню.
/// </summary>
public static class PauseCoordinator
{
    private const float ExternalResolveIntervalSeconds = 1f;
    private static readonly PauseStack Stack = new PauseStack();
    private static UiManager cachedUiManager;
    private static InventoryPanelUI cachedInventoryPanel;
    private static float nextExternalResolveTime;

    public static PauseStack Owners => Stack;
    public static bool IsPaused => Stack.IsPaused;
    public static int OwnerCount => Stack.Count;

    /// <summary>
    /// Активна ли пауза по любому владельцу, внешней легаси-панели или открытой панели «Знамения».
    /// </summary>
    public static bool IsPauseActive()
    {
        if (Stack.IsPaused) return true;
        if (IsExternalPauseActive()) return true;
        return RetentionService.Instance != null && RetentionService.Instance.IsPanelOpen;
    }

    /// <summary>Можно ли возвращать timeScale=1: ни один владелец/панель паузы не активен.</summary>
    public static bool CanResumeGameplay()
    {
        return !IsPauseActive();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnLoad()
    {
        Stack.Clear();
        SceneManager.sceneLoaded -= HandleSceneLoaded;
        SceneManager.sceneLoaded += HandleSceneLoaded;
        ClearExternalCache();
    }

    private static void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        ClearExternalCache();
    }

    private static void ClearExternalCache()
    {
        cachedUiManager = null;
        cachedInventoryPanel = null;
        nextExternalResolveTime = 0f;
    }

    /// <summary>Захватывает паузу для владельца. Повторный вызов безопасен.</summary>
    public static bool Acquire(string owner)
    {
        if (!Stack.Push(owner)) return false;
        if (Time.timeScale > 0f) Time.timeScale = 0f;
        return true;
    }

    /// <summary>Отпускает паузу владельца; возобновляет игру только если владельцев не осталось.</summary>
    public static bool Release(string owner)
    {
        if (!Stack.Remove(owner)) return false;
        if (IsPauseActive()) return true;
        if (Time.timeScale <= 0f) Time.timeScale = 1f;
        return true;
    }

    public static bool IsExternalPauseActive()
    {
        EnsureExternalCache();
        if (cachedUiManager != null && cachedUiManager.IsOpen) return true;
        if (cachedInventoryPanel != null && cachedInventoryPanel.IsOpen) return true;
        return false;
    }

    private static void EnsureExternalCache()
    {
        bool uiMissing = cachedUiManager == null;
        bool inventoryMissing = cachedInventoryPanel == null;
        if (!uiMissing && !inventoryMissing) return;
        if (Time.unscaledTime < nextExternalResolveTime) return;

        nextExternalResolveTime = Time.unscaledTime + ExternalResolveIntervalSeconds;
        if (uiMissing) cachedUiManager = Object.FindFirstObjectByType<UiManager>(FindObjectsInactive.Include);
        if (inventoryMissing) cachedInventoryPanel = Object.FindFirstObjectByType<InventoryPanelUI>(FindObjectsInactive.Include);
    }

    /// <summary>Сброс состояния для EditMode-тестов (не трогает внешние панели).</summary>
    internal static void ResetForTests()
    {
        Stack.Clear();
        ClearExternalCache();
    }
}
