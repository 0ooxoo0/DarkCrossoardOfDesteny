using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Навигация игрового меню паузы в AutoMap: главный экран, «Настройки» и подпанели.
/// Все действия навешиваются в рантайме, чтобы в сцене не оставалось мёртвых
/// persistent-call'ов на удалённый Pause_menu.cs.
/// </summary>
[DisallowMultipleComponent]
public sealed class PauseMenuController : MonoBehaviour
{
    private UiManager uiManager;
    private GameMenuController gameMenu;
    private Transform pauseRoot;
    private Transform mainPanel;
    private Transform settingsPanel;
    private bool wired;

    private void Start()
    {
        Resolve();
        Wire();
        ApplyVisibility();
    }

    private void Resolve()
    {
        if (uiManager == null) uiManager = FindFirstObjectByType<UiManager>(FindObjectsInactive.Include);
        if (gameMenu == null) gameMenu = FindFirstObjectByType<GameMenuController>(FindObjectsInactive.Include);

        if (pauseRoot == null)
        {
            GameObject panel = uiManager != null ? uiManager.Panel : null;
            if (panel != null) pauseRoot = panel.transform;
        }

        if (pauseRoot == null)
        {
            Canvas canvas = FindFirstObjectByType<Canvas>(FindObjectsInactive.Include);
            if (canvas != null) pauseRoot = canvas.transform.Find("PauseMenu");
        }

        if (pauseRoot == null) return;
        if (mainPanel == null) mainPanel = pauseRoot.Find("Кнопки");
        if (settingsPanel == null) settingsPanel = pauseRoot.Find("Настройки");
    }

    private void Wire()
    {
        if (wired) return;
        Resolve();
        if (pauseRoot == null || mainPanel == null || settingsPanel == null) return;

        wired = true;

        WireButton(mainPanel, "Назад (1)", ClosePause);
        WireButton(mainPanel, "Настройки", OpenSettings);
        WireButton(mainPanel, "Выход", QuitGame);
        WireButton(mainPanel, "Инвентарь", OpenInventory);

        WireButton(settingsPanel, "Графика", () => OpenSubpanel("Настройки графики"));
        WireButton(settingsPanel, "Звук", () => OpenSubpanel("Настройки звука"));
        WireButton(settingsPanel, "Управление", () => OpenSubpanel("Настройки Управления"));
        WireButton(settingsPanel, "Назад (1)", CloseSettings);
    }

    /// <summary>
    /// Прячем кнопки, за которыми пока нет рабочей системы (старые сохранения, карта,
    /// журнал, гардероб) и дубль «Навыки» (его заменяет «Техники»).
    /// </summary>
    private void ApplyVisibility()
    {
        if (pauseRoot == null) return;

        HideButton(mainPanel, "Навыки");
        HideButton(mainPanel, "Карта");
        HideButton(mainPanel, "Сохранение");
        HideButton(mainPanel, "Журнал");
        HideButton(settingsPanel, "гардероб");
        HideButton(settingsPanel, "Управление");
        HideButton(settingsPanel, "Сохранение");

        Transform legacyUpgrade = pauseRoot.Find("Улучшение навыков");
        if (legacyUpgrade != null && legacyUpgrade.gameObject.activeSelf)
            legacyUpgrade.gameObject.SetActive(false);
    }

    private void OpenSettings()
    {
        if (settingsPanel == null) return;
        if (gameMenu != null) gameMenu.OpenSubpanel(settingsPanel.gameObject);
        else settingsPanel.gameObject.SetActive(true);
    }

    private void CloseSettings()
    {
        if (settingsPanel == null) return;
        if (gameMenu != null) gameMenu.CloseSubpanel(settingsPanel.gameObject);
        else settingsPanel.gameObject.SetActive(false);
    }

    private void OpenSubpanel(string panelName)
    {
        if (pauseRoot == null) return;
        Transform panel = pauseRoot.Find(panelName);
        if (panel == null) return;

        if (gameMenu != null) gameMenu.OpenSubpanel(panel.gameObject);
        else panel.gameObject.SetActive(true);
    }

    private void ClosePause()
    {
        if (uiManager != null) uiManager.CloseUI();
        else if (pauseRoot != null) pauseRoot.gameObject.SetActive(false);
    }

    private void OpenInventory()
    {
        if (gameMenu != null)
        {
            gameMenu.OpenInventory();
            return;
        }

        if (uiManager != null) uiManager.CloseUI();
        InventoryPanelUI inventory = FindFirstObjectByType<InventoryPanelUI>(FindObjectsInactive.Include);
        if (inventory != null) inventory.Open();
    }

    private void QuitGame()
    {
        Time.timeScale = 1f;
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    private static void WireButton(Transform root, string objectName, UnityEngine.Events.UnityAction action)
    {
        if (root == null || action == null) return;

        Transform child = root.Find(objectName);
        if (child == null) return;

        Button button = child.GetComponent<Button>();
        if (button == null) return;

        button.onClick.RemoveListener(action);
        button.onClick.AddListener(action);
    }

    private static void HideButton(Transform root, string objectName)
    {
        if (root == null) return;

        Transform child = root.Find(objectName);
        if (child != null && child.gameObject.activeSelf)
            child.gameObject.SetActive(false);
    }
}
