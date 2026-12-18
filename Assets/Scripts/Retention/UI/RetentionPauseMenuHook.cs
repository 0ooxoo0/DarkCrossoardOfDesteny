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
    private const float ButtonX = 450f;
    private const float ButtonY = -220f;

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

        var rect = clone.transform as RectTransform;
        var templateRect = template as RectTransform;
        if (rect != null)
        {
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = new Vector2(ButtonX, ButtonY);
            if (templateRect != null) rect.sizeDelta = templateRect.sizeDelta;
        }

        TextMeshProUGUI label = clone.GetComponentInChildren<TextMeshProUGUI>(true);
        if (label != null) label.text = PauseButtonName;

        retentionButton = clone.GetComponent<Button>();
        if (retentionButton == null) retentionButton = clone.AddComponent<Button>();
        retentionButton.interactable = true;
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

    private void WireButton()
    {
        if (retentionButton == null) return;
        retentionButton.onClick = new Button.ButtonClickedEvent();
        retentionButton.onClick.AddListener(HandleClick);
    }

    private void HandleClick()
    {
        RetentionService target = wiredService != null ? wiredService : RetentionService.Instance;
        UiManager ui = FindFirstObjectByType<UiManager>(FindObjectsInactive.Include);
        if (ui != null && ui.IsOpen) ui.CloseUI();
        if (target != null) target.OpenPanel();
    }
}
