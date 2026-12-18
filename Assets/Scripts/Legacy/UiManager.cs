using UnityEngine;
using UnityEngine.InputSystem;

public class UiManager : MonoBehaviour
{
    [Header("UI")]
    [SerializeField] private GameObject uiPanel;
    [SerializeField] private GameObject mainPanel;

    [Header("Игрок (можно оставить пустым)")]
    [SerializeField] private PlayerController playerController;
    [SerializeField] private PlayerInteraction playerInteraction;

    public bool IsOpen { get; private set; }
    public GameObject Panel => uiPanel;

    private void Awake()
    {
        ResolveMainPanel();
    }

    private void Start()
    {
        // Синхронизируем состояние на старте: UI закрыт, курсор спрятан
        CloseUI();
    }

    private void Update()
    {
        if (Keyboard.current == null) return;

        if (Keyboard.current.escapeKey.wasPressedThisFrame)
        {
            // Владелец Esc — GameMenuController; старый Toggle остаётся запасным.
            if (GameMenuController.Instance != null)
                GameMenuController.Instance.ToggleMenu();
            else
                Toggle();
        }
    }

    private void OnDestroy()
    {
        // Чтобы не оставить игру на паузе при перезагрузке сцены
        Time.timeScale = 1f;
    }

    public void Toggle()
    {
        if (IsOpen) CloseUI();
        else OpenUI();
    }

    public void OpenUI()
    {
        if (IsOpen) return;
        IsOpen = true;

        if (uiPanel != null) uiPanel.SetActive(true);
        ShowMainPanel();

        Time.timeScale = 0f;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        if (playerController != null) playerController.enabled = false;
        if (playerInteraction != null) playerInteraction.enabled = false;

        GameMenuController.Instance?.RefreshAudioState();
    }

    public void CloseUI()
    {
        if (GameMenuController.Instance != null && GameMenuController.Instance.HandlePauseCloseRequest())
            return;

        IsOpen = false;

        HideSubpanels();
        if (uiPanel != null) uiPanel.SetActive(false);

        // Не перебиваем паузу, если её держит PauseCoordinator/панель «Знамения».
        if (Time.timeScale <= 0f && PauseCoordinator.CanResumeGameplay()) Time.timeScale = 1f;
        if (!HudAltModeController.IsHeld && !HudPointerMode.IsActive)
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }

        if (playerController != null) playerController.enabled = true;
        if (playerInteraction != null) playerInteraction.enabled = true;

        GameMenuController.Instance?.RefreshAudioState();
    }

    /// <summary>
    /// Показывает только главный экран паузы. Все подпанели — дочерние объекты
    /// корня, поэтому сброс состояния не зависит от того, чем именно закрыли паузу.
    /// </summary>
    private void ShowMainPanel()
    {
        if (uiPanel == null) return;

        ResolveMainPanel();
        if (mainPanel == null) return;

        Transform root = uiPanel.transform;
        for (int i = 0; i < root.childCount; i++)
        {
            Transform child = root.GetChild(i);
            child.gameObject.SetActive(child.gameObject == mainPanel);
        }
    }

    private void HideSubpanels()
    {
        if (uiPanel == null) return;

        ResolveMainPanel();
        Transform root = uiPanel.transform;
        for (int i = 0; i < root.childCount; i++)
        {
            Transform child = root.GetChild(i);
            if (child.gameObject != mainPanel && child.gameObject.activeSelf)
                child.gameObject.SetActive(false);
        }
    }

    private void ResolveMainPanel()
    {
        if (mainPanel != null || uiPanel == null) return;

        Transform found = uiPanel.transform.Find("Кнопки");
        if (found != null) mainPanel = found.gameObject;
    }
}