using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Добавляет кнопку «Знамения» в PauseMenu/Кнопки (по образцу TutorialPauseMenuHook),
/// клонируя существующую кнопку. Защищён от дубля при повторном Install.
/// </summary>
[DisallowMultipleComponent]
public sealed class RetentionPauseMenuHook : MonoBehaviour
{
    public const string PauseButtonName = "Знамения";

    private Transform buttonContainer;
    private Button retentionButton;
    private RetentionService wiredService;

    public void Install(RetentionService service)
    {
        wiredService = service;
        ResolveContainer();
        if (buttonContainer == null) return;
        EnsureButton();
    }

    private void OnEnable()
    {
        if (wiredService != null) EnsureButton();
    }

    private void ResolveContainer()
    {
        if (buttonContainer != null) return;

        for (int i = 0; i < transform.childCount; i++)
        {
            Transform child = transform.GetChild(i);
            if (child.name == TutorialBootstrap.PauseButtonsContainerName)
            {
                buttonContainer = child;
                return;
            }
        }
    }

    private void EnsureButton()
    {
        if (buttonContainer == null) return;

        Transform existing = buttonContainer.Find(PauseButtonName);
        if (existing != null)
        {
            retentionButton = existing.GetComponent<Button>();
            if (retentionButton != null)
            {
                ApplyRetentionLayout(retentionButton);
                WireButton();
                return;
            }
        }

        Transform template = buttonContainer.Find(TutorialBootstrap.TutorialButtonName);
        if (template == null) template = buttonContainer.Find("Инвентарь");
        if (template == null) template = buttonContainer.Find("Навыки");
        if (template == null) template = FindFirstButtonTemplate();
        if (template == null) return;

        GameObject clone = Instantiate(template.gameObject, buttonContainer);
        clone.name = PauseButtonName;
        clone.SetActive(true);
        ApplyRetentionLayout(clone.GetComponent<Button>());

        TextMeshProUGUI label = clone.GetComponentInChildren<TextMeshProUGUI>(true);
        if (label != null) label.text = PauseButtonName;

        retentionButton = clone.GetComponent<Button>();
        if (retentionButton == null) retentionButton = clone.AddComponent<Button>();
        WireButton();
    }

    private Transform FindFirstButtonTemplate()
    {
        for (int i = 0; i < buttonContainer.childCount; i++)
        {
            Transform child = buttonContainer.GetChild(i);
            if (child.GetComponent<Button>() != null) return child;
        }
        return null;
    }

    private static void ApplyRetentionLayout(Button button)
    {
        if (button == null) return;
        PauseMenuButtonLayout.Apply(button.transform as RectTransform, PauseMenuButtonLayout.RetentionCenter);
    }

    private void WireButton()
    {
        if (retentionButton == null) return;
        retentionButton.onClick = new Button.ButtonClickedEvent();
        retentionButton.onClick.AddListener(HandleClick);
        retentionButton.interactable = true;
    }

    private void HandleClick()
    {
        RetentionService target = wiredService != null ? wiredService : RetentionService.Instance;
        UiManager ui = FindFirstObjectByType<UiManager>(FindObjectsInactive.Include);
        if (ui != null && ui.IsOpen) ui.CloseUI();
        if (target != null) target.OpenPanel();
    }
}
