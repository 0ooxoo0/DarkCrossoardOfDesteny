using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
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

    private Button continueButton;
    private TMP_Text quitLabel;
    private float quitArmedUntil;
    private bool wasPauseOpen;
    private bool wired;

    private const float QuitArmSeconds = 3f;
    private const string QuitLabel = "Выход";
    private const string QuitConfirmLabel = "Точно выйти?";

    private void Start()
    {
        Resolve();
        Wire();
        ApplyVisibility();
        ConfigureButtons();
    }

    private void Update()
    {
        if (pauseRoot == null) return;

        bool pauseOpen = pauseRoot.gameObject.activeInHierarchy;
        if (pauseOpen && !wasPauseOpen)
        {
            quitArmedUntil = 0f;
            if (quitLabel != null) quitLabel.text = QuitLabel;
            if (EventSystem.current != null && continueButton != null)
                EventSystem.current.SetSelectedGameObject(continueButton.gameObject);
        }
        wasPauseOpen = pauseOpen;

        if (quitArmedUntil > 0f && Time.unscaledTime >= quitArmedUntil)
        {
            quitArmedUntil = 0f;
            if (quitLabel != null) quitLabel.text = QuitLabel;
        }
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

        continueButton = WireButton(mainPanel, "Назад (1)", ClosePause);
        WireButton(mainPanel, "Настройки", OpenSettings);
        WireQuitButton();
        WireButton(mainPanel, "Инвентарь", OpenInventory);

        WireButton(settingsPanel, "Графика", () => OpenSubpanel("Настройки графики"));
        WireButton(settingsPanel, "Звук", () => OpenSubpanel("Настройки звука"));
        WireButton(settingsPanel, "Управление", () => OpenSubpanel("Настройки Управления"));
        WireButton(settingsPanel, "Назад (1)", CloseSettings);
    }

    private void WireQuitButton()
    {
        if (mainPanel == null) return;
        Transform child = mainPanel.Find("Выход");
        if (child == null) return;

        Button button = child.GetComponent<Button>();
        if (button == null) return;

        quitLabel = child.GetComponentInChildren<TMP_Text>(true);
        button.onClick.RemoveAllListeners();
        button.onClick.AddListener(OnQuitClicked);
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
        HideButton(settingsPanel, "Сохранение");

        Transform legacyUpgrade = pauseRoot.Find("Улучшение навыков");
        if (legacyUpgrade != null && legacyUpgrade.gameObject.activeSelf)
            legacyUpgrade.gameObject.SetActive(false);
    }

    /// <summary>Кнопки паузы живут при Time.timeScale = 0, поэтому анимации — unscaled.</summary>
    private void ConfigureButtons()
    {
        if (pauseRoot == null) return;

        Button[] buttons = pauseRoot.GetComponentsInChildren<Button>(true);
        for (int i = 0; i < buttons.Length; i++)
        {
            Button button = buttons[i];
            if (button == null) continue;

            Animator animator = button.GetComponent<Animator>();
            if (animator != null) animator.updateMode = AnimatorUpdateMode.UnscaledTime;

            Navigation navigation = button.navigation;
            if (navigation.mode == Navigation.Mode.None)
            {
                navigation.mode = Navigation.Mode.Automatic;
                button.navigation = navigation;
            }
        }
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

        if (gameMenu != null)
        {
            // Закрываем верхнюю панель стека: если поверх меню настроек открыта
            // дочерняя панель с несохранёнными изменениями, она покажет диалог.
            if (gameMenu.IsAnyPanelOpen && settingsPanel.gameObject.activeSelf)
                gameMenu.CloseTopPanel();
            else
                gameMenu.CloseSubpanel(settingsPanel.gameObject);
        }
        else
        {
            settingsPanel.gameObject.SetActive(false);
        }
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

    private void OnQuitClicked()
    {
        if (Time.unscaledTime > quitArmedUntil)
        {
            quitArmedUntil = Time.unscaledTime + QuitArmSeconds;
            if (quitLabel != null) quitLabel.text = QuitConfirmLabel;
            return;
        }

        quitArmedUntil = 0f;
        if (quitLabel != null) quitLabel.text = QuitLabel;
        QuitGame();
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

    private static Button WireButton(Transform root, string objectName, UnityEngine.Events.UnityAction action)
    {
        if (root == null || action == null) return null;

        Transform child = root.Find(objectName);
        if (child == null) return null;

        Button button = child.GetComponent<Button>();
        if (button == null) return null;

        button.onClick.RemoveAllListeners();
        button.onClick.AddListener(action);
        return button;
    }

    private static void HideButton(Transform root, string objectName)
    {
        if (root == null) return;

        Transform child = root.Find(objectName);
        if (child != null && child.gameObject.activeSelf)
            child.gameObject.SetActive(false);
    }
}
