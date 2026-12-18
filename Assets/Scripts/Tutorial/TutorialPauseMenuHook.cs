using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// При открытии меню паузы приводит его к главному экрану с кнопками,
/// добавляет кнопку «Обучение» в PauseMenu/Кнопки и запускает обучение по клику.
/// Вешается в рантайме из <see cref="TutorialBootstrap"/>.
/// </summary>
[DisallowMultipleComponent]
public sealed class TutorialPauseMenuHook : MonoBehaviour
{
    private const string BackdropName = "Background";
    private const float TutorialButtonX = 450f;
    private const float TutorialButtonY = -150f;

    private Transform buttonContainer;
    private Button tutorialButton;
    private TutorialController wiredController;

    public void Install(TutorialController controller)
    {
        ResolveContainer();
        if (buttonContainer == null) return;

        EnsureTutorialButton(controller);

        if (isActiveAndEnabled)
            ResetPauseMenu();
    }

    private void OnEnable()
    {
        ResetPauseMenu();
    }

    /// <summary>Показывает главный экран паузы (кнопки) и скрывает открытые подпанели.</summary>
    public void ResetPauseMenu()
    {
        ResolveContainer();

        for (int i = 0; i < transform.childCount; i++)
        {
            Transform child = transform.GetChild(i);
            bool isMain = child == buttonContainer || child.name == BackdropName;
            if (isMain)
            {
                if (!child.gameObject.activeSelf) child.gameObject.SetActive(true);
            }
            else if (child.gameObject.activeSelf)
            {
                child.gameObject.SetActive(false);
            }
        }

        if (tutorialButton != null && !tutorialButton.gameObject.activeSelf)
            tutorialButton.gameObject.SetActive(true);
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

    private void EnsureTutorialButton(TutorialController controller)
    {
        if (buttonContainer == null) return;

        Transform existing = buttonContainer.Find(TutorialBootstrap.TutorialButtonName);
        if (existing != null)
        {
            tutorialButton = existing.GetComponent<Button>();
            if (tutorialButton != null) WireButton(controller);
            return;
        }

        Transform template = buttonContainer.Find("Инвентарь");
        if (template == null) template = buttonContainer.Find("Навыки");
        if (template == null) template = FindFirstButtonTemplate();
        if (template == null) return;

        GameObject clone = Instantiate(template.gameObject, buttonContainer);
        clone.name = TutorialBootstrap.TutorialButtonName;
        clone.SetActive(true);

        var rect = clone.transform as RectTransform;
        var templateRect = template as RectTransform;
        if (rect != null)
        {
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = new Vector2(TutorialButtonX, TutorialButtonY);
            if (templateRect != null) rect.sizeDelta = templateRect.sizeDelta;
        }

        TextMeshProUGUI label = clone.GetComponentInChildren<TextMeshProUGUI>(true);
        if (label != null) label.text = TutorialBootstrap.TutorialButtonName;

        tutorialButton = clone.GetComponent<Button>();
        if (tutorialButton == null) tutorialButton = clone.AddComponent<Button>();
        tutorialButton.onClick = new Button.ButtonClickedEvent();
        tutorialButton.interactable = true;

        WireButton(controller);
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

    private void WireButton(TutorialController controller)
    {
        if (tutorialButton == null || wiredController == controller) return;
        wiredController = controller;
        tutorialButton.onClick.AddListener(HandleClick);
    }

    private void HandleClick()
    {
        TutorialController controller = wiredController != null ? wiredController : TutorialController.Instance;
        if (controller != null) controller.OpenTutorial();
    }
}
