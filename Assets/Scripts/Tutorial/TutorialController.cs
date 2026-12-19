using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Обучение в рантайме: оверлей-карточка поверх игры, проверка действий игрока,
/// переходы по шагам и запуск по кнопке «Обучение» в меню паузы.
/// </summary>
[DisallowMultipleComponent]
public sealed class TutorialController : MonoBehaviour
{
    private const int TutorialCanvasSortingOrder = 500;
    private const float CardWidth = 460f;
    private const float CardHeight = 620f;
    private const float AutoAdvanceDelay = 0.55f;
    private const float MeditationAutoAdvanceDelay = 2.5f;

    public static TutorialController Instance { get; private set; }

    private readonly TutorialProgress progress = new TutorialProgress(TutorialContent.CreateSteps());
    private TutorialActionTracker tracker;

    private Transform pauseMenuRoot;
    private Canvas canvas;
    private GameObject rootObject;

    private TextMeshProUGUI sectionLabel;
    private TextMeshProUGUI counterLabel;
    private TextMeshProUGUI titleLabel;
    private TextMeshProUGUI bodyLabel;
    private TextMeshProUGUI objectiveLabel;
    private CodexLinkBinder bodyBinder;
    private CodexLinkBinder objectiveBinder;
    private TextMeshProUGUI statusLabel;
    private Image progressFill;
    private Button backButton;
    private Button skipButton;
    private Button nextButton;
    private TextMeshProUGUI nextLabel;

    private bool uiBuilt;
    private bool savedStateCaptured;
    private bool dismissed;
    private float savedTimeScale;
    private float autoAdvanceAt = -1f;
    private Coroutine autoStartRoutine;

    public bool IsOpen => progress.IsOpen;
    public int CurrentStepIndex => progress.CurrentIndex;
    public int StepCount => progress.StepCount;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        tracker = new TutorialActionTracker();
        tracker.SetPauseMenuRoot(pauseMenuRoot);
        dismissed = TutorialPersistence.LoadState().dismissed;
    }

    private void OnDestroy()
    {
        tracker?.Dispose();

        if (progress.IsOpen)
        {
            SaveTutorialProgress(dismissed);
            RestoreGameplayState();
            if (rootObject != null) rootObject.SetActive(false);
        }

        if (Instance == this) Instance = null;
    }

    /// <summary>Планирует авто-запуск обучения после загрузки AutoMap (если игрок его ещё не закрывал).</summary>
    public void ScheduleAutoStart(float delay = 0.75f)
    {
        if (progress.IsOpen || autoStartRoutine != null) return;
        if (!isActiveAndEnabled) return;
        autoStartRoutine = StartCoroutine(AutoStartRoutine(Mathf.Max(0f, delay)));
    }

    private IEnumerator AutoStartRoutine(float delay)
    {
        if (delay > 0f) yield return new WaitForSecondsRealtime(delay);
        autoStartRoutine = null;

        if (progress.IsOpen) yield break;

        TutorialSaveState state = TutorialPersistence.LoadState();
        dismissed = state.dismissed;
        if (!TutorialPersistence.ShouldAutoStart(state)) yield break;

        // Ждём появления игрока, но не дольше 5 секунд.
        float deadline = Time.realtimeSinceStartup + 5f;
        while (FindFirstObjectByType<PlayerController>() == null && Time.realtimeSinceStartup < deadline)
            yield return null;

        if (progress.IsOpen) yield break;
        OpenTutorial();
    }

    private void SaveTutorialProgress(bool markDismissed)
    {
        if (markDismissed) dismissed = true;

        TutorialSaveState state = TutorialPersistence.Capture(progress, dismissed);
        if (state.dismissed) dismissed = true;
        TutorialPersistence.SaveState(state);
    }

    public void BindPauseMenu(Transform pauseMenu)
    {
        pauseMenuRoot = pauseMenu;
        if (tracker != null) tracker.SetPauseMenuRoot(pauseMenu);
    }

    /// <summary>
    /// Открывает обучение. Незавершённое продолжается с сохранённого шага,
    /// завершённое — начинается заново по явному нажатию кнопки «Обучение».
    /// </summary>
    public void OpenTutorial()
    {
        if (progress.IsOpen) return;

        EnsureUI();

        savedTimeScale = Time.timeScale;
        savedStateCaptured = true;

        ClosePauseMenu();
        if (Time.timeScale <= 0f && PauseCoordinator.CanResumeGameplay()) Time.timeScale = 1f;

        TutorialSaveState state = TutorialPersistence.LoadState();
        dismissed = state.dismissed;
        TutorialPersistence.RestoreProgress(progress, state);
        autoAdvanceAt = -1f;
        tracker.SetPauseMenuRoot(pauseMenuRoot);
        tracker.BeginStep(progress.CurrentStep.Requirement);

        if (rootObject != null) rootObject.SetActive(true);
        HideTutorialCursorIfNoPanelOpen();
        RefreshUI();
    }

    public void CloseTutorial()
    {
        if (!progress.IsOpen)
        {
            if (rootObject != null && rootObject.activeSelf) rootObject.SetActive(false);
            return;
        }

        progress.Close();
        SaveTutorialProgress(true);
        ClosePanelsForReturn();
        RestoreGameplayState();
        if (rootObject != null) rootObject.SetActive(false);
    }

    public void GoToNextStep()
    {
        if (!progress.IsOpen || !progress.IsCurrentComplete) return;

        TutorialStepDefinition left = progress.CurrentStep;
        if (!progress.TryAdvance(out TutorialStepDefinition _, out TutorialStepDefinition next)) return;
        autoAdvanceAt = -1f;

        ApplyLeaveAction(left.LeaveAction);

        if (next == null)
        {
            SaveTutorialProgress(true);
            ClosePanelsForReturn();
            RestoreGameplayState();
            if (rootObject != null) rootObject.SetActive(false);
            return;
        }

        SaveTutorialProgress(false);
        tracker.BeginStep(next.Requirement);
        HideTutorialCursorIfNoPanelOpen();
        RefreshUI();
    }

    public void GoToPreviousStep()
    {
        if (!progress.IsOpen) return;
        if (!progress.GoBack()) return;

        autoAdvanceAt = -1f;
        SaveTutorialProgress(false);
        tracker.BeginStep(progress.CurrentStep.Requirement);
        HideTutorialCursorIfNoPanelOpen();
        RefreshUI();
    }

    public void SkipCurrentStep()
    {
        if (!progress.IsOpen) return;
        if (!progress.IsCurrentComplete) progress.SkipCurrent();
        GoToNextStep();
    }

    private void Update()
    {
        if (!progress.IsOpen) return;

        HandleTutorialKeys();
        if (!progress.IsOpen) return;

        TutorialStepDefinition step = progress.CurrentStep;
        if (step == null)
        {
            CloseTutorial();
            return;
        }

        // Держим курсор в актуальном состоянии: в игровых шагах он скрыт,
        // пока не открыта панель, а на справочных карточках свободен для кликов.
        HideTutorialCursorIfNoPanelOpen();

        if (!progress.IsCurrentComplete)
        {
            if (tracker.Tick(step.Requirement, Time.unscaledDeltaTime))
            {
                progress.MarkCurrentComplete();
                SaveTutorialProgress(false);
                autoAdvanceAt = Time.unscaledTime +
                    (step.Requirement == TutorialRequirement.Meditate ? MeditationAutoAdvanceDelay : AutoAdvanceDelay);
                RefreshUI();
            }

            return;
        }

        if (!step.IsInformational && autoAdvanceAt > 0f && Time.unscaledTime >= autoAdvanceAt)
        {
            autoAdvanceAt = -1f;
            GoToNextStep();
        }
    }

    private void HandleTutorialKeys()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard == null) return;

        if (keyboard.f3Key.wasPressedThisFrame)
        {
            CloseTutorial();
            return;
        }

        if (keyboard.f2Key.wasPressedThisFrame)
        {
            SkipCurrentStep();
            return;
        }

        if (keyboard.f1Key.wasPressedThisFrame && progress.IsCurrentComplete)
            GoToNextStep();
    }

    private void ApplyLeaveAction(TutorialLeaveAction action)
    {
        if (action == TutorialLeaveAction.None)
        {
            HideTutorialCursorIfNoPanelOpen();
            return;
        }

        switch (action)
        {
            case TutorialLeaveAction.ClosePause:
                ClosePauseMenu();
                break;
            case TutorialLeaveAction.CloseInventory:
                CloseInventoryPanel();
                break;
            case TutorialLeaveAction.CloseCultivation:
                CloseCultivationPanels();
                break;
            case TutorialLeaveAction.StopMeditation:
                StopMeditationIfNeeded();
                break;
        }

        if (Time.timeScale <= 0f && !IsUiBlockingPause() && PauseCoordinator.CanResumeGameplay())
            Time.timeScale = 1f;
        HideTutorialCursorIfNoPanelOpen();
    }

    private void ClosePauseMenu()
    {
        UiManager ui = Object.FindFirstObjectByType<UiManager>(FindObjectsInactive.Include);
        if (ui != null && ui.IsOpen) ui.CloseUI();

        if (pauseMenuRoot != null && pauseMenuRoot.gameObject.activeSelf)
            pauseMenuRoot.gameObject.SetActive(false);

        // Уважаем другого владельца паузы (например, открытую панель «Знамения»).
        if (Time.timeScale <= 0f && PauseCoordinator.CanResumeGameplay()) Time.timeScale = 1f;
    }

    private void CloseInventoryPanel()
    {
        InventoryPanelUI panel = Object.FindFirstObjectByType<InventoryPanelUI>(FindObjectsInactive.Include);
        if (panel != null && panel.IsOpen) panel.Close();
    }

    private void CloseCultivationPanels()
    {
        CultivationUIRoot root = CultivationUIRoot.Instance;
        if (root == null) return;

        if (root.DaoTree != null && root.DaoTree.IsOpen) root.DaoTree.Close();
        if (root.Skills != null && root.Skills.IsOpen) root.Skills.Close();
        if (root.CultivationPanel != null && root.CultivationPanel.IsOpen) root.CultivationPanel.Close();
        if (root.Alchemy != null && root.Alchemy.IsOpen) root.Alchemy.Close();
    }

    private void StopMeditationIfNeeded()
    {
        MeditationController meditation = CultivationBootstrap.Instance != null
            ? CultivationBootstrap.Instance.Meditation
            : null;
        if (meditation == null)
            meditation = Object.FindFirstObjectByType<MeditationController>(FindObjectsInactive.Include);
        if (meditation != null && meditation.IsMeditating) meditation.ExitMeditation();
    }

    private bool IsUiBlockingPause()
    {
        UiManager ui = Object.FindFirstObjectByType<UiManager>(FindObjectsInactive.Include);
        if (ui != null && ui.IsOpen) return true;

        InventoryPanelUI panel = Object.FindFirstObjectByType<InventoryPanelUI>(FindObjectsInactive.Include);
        return panel != null && panel.IsOpen;
    }

    private void ClosePanelsForReturn()
    {
        ClosePauseMenu();
        CloseInventoryPanel();
        CloseCultivationPanels();

        CultivationUIRoot root = CultivationUIRoot.Instance;
        if (root != null && root.Alchemy != null && root.Alchemy.IsOpen) root.Alchemy.Close();
    }

    private void RestoreGameplayState()
    {
        if (!savedStateCaptured) return;

        if (PauseCoordinator.CanResumeGameplay())
            Time.timeScale = savedTimeScale > 0f ? savedTimeScale : 1f;
        savedStateCaptured = false;

        // После обучения возвращаем игровой курсор: он скрыт и захвачен,
        // если поверх игры не осталось открытой панели.
        if (IsAnyPanelOpen() || HudAltModeController.IsHeld || HudPointerMode.IsActive) KeepTutorialCursorFree();
        else HideTutorialCursor();
    }

    private static void HideTutorialCursor()
    {
        if (HudAltModeController.IsHeld || HudPointerMode.IsActive) return;
        if (Cursor.lockState != CursorLockMode.Locked) Cursor.lockState = CursorLockMode.Locked;
        if (Cursor.visible) Cursor.visible = false;
    }

    private void HideTutorialCursorIfNoPanelOpen()
    {
        if (HudAltModeController.IsHeld || HudPointerMode.IsActive)
        {
            KeepTutorialCursorFree();
            return;
        }

        TutorialStepDefinition step = progress.IsOpen ? progress.CurrentStep : null;
        bool gameplayStep = step != null && !step.IsInformational;

        if (gameplayStep && !IsAnyPanelOpen())
            HideTutorialCursor();
        else
            KeepTutorialCursorFree();
    }

    private bool IsAnyPanelOpen()
    {
        UiManager ui = Object.FindFirstObjectByType<UiManager>(FindObjectsInactive.Include);
        if (ui != null && ui.IsOpen) return true;

        if (pauseMenuRoot != null && pauseMenuRoot.gameObject.activeInHierarchy) return true;
        if (GameMenuController.Instance != null && GameMenuController.Instance.IsAnyPanelOpen) return true;
        if (HudPointerMode.IsMapOverlayActive) return true;

        InventoryPanelUI inventory = Object.FindFirstObjectByType<InventoryPanelUI>(FindObjectsInactive.Include);
        if (inventory != null && inventory.IsOpen) return true;

        LootPanelUI loot = Object.FindFirstObjectByType<LootPanelUI>(FindObjectsInactive.Include);
        if (loot != null && loot.IsVisible) return true;

        CultivationUIRoot root = CultivationUIRoot.Instance;
        if (root != null)
        {
            if (root.IsInputBlocked) return true;
            if (root.MeditationScreen != null && root.MeditationScreen.IsOpen) return true;
        }

        return false;
    }

    private static void KeepTutorialCursorFree()
    {
        if (Cursor.lockState != CursorLockMode.None) Cursor.lockState = CursorLockMode.None;
        if (!Cursor.visible) Cursor.visible = true;
    }

    private void EnsureUI()
    {
        if (uiBuilt) return;
        uiBuilt = true;

        CultivationUIFactory.EnsureEventSystem();

        var canvasGo = new GameObject("Tutorial Canvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        canvasGo.transform.SetParent(transform, false);

        canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = TutorialCanvasSortingOrder;

        var scaler = canvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        var rootRect = CultivationUIFactory.CreateRect("Tutorial Root", canvas.transform);
        CultivationUIFactory.Stretch(rootRect);
        rootObject = rootRect.gameObject;

        var cardImage = CultivationUIFactory.CreatePanel("Card", rootRect,
            new Color(0.07f, 0.08f, 0.1f, 0.96f));
        cardImage.raycastTarget = true;

        RectTransform card = cardImage.rectTransform;
        card.anchorMin = new Vector2(1f, 0.5f);
        card.anchorMax = new Vector2(1f, 0.5f);
        card.pivot = new Vector2(1f, 0.5f);
        card.anchoredPosition = new Vector2(-24f, 0f);
        card.sizeDelta = new Vector2(CardWidth, CardHeight);

        var topLine = CultivationUIFactory.CreateImage("TopLine", card, new Color(0.78f, 0.64f, 0.36f, 0.45f));
        topLine.raycastTarget = false;
        PlaceTopLeft(topLine.rectTransform, 24f, 8f, 412f, 2f);

        sectionLabel = CultivationUIFactory.CreateText("Section", card, string.Empty, 13f,
            CultivationUIFactory.GoldDim, TextAlignmentOptions.MidlineLeft);
        sectionLabel.characterSpacing = 4f;
        PlaceTopLeft(sectionLabel.rectTransform, 24f, 18f, 250f, 24f);

        counterLabel = CultivationUIFactory.CreateText("Counter", card, string.Empty, 14f,
            CultivationUIFactory.TextMuted, TextAlignmentOptions.MidlineRight);
        PlaceTopRight(counterLabel.rectTransform, 62f, 18f, 110f, 24f);

        titleLabel = CultivationUIFactory.CreateText("Title", card, string.Empty, 26f,
            CultivationUIFactory.TextMain, TextAlignmentOptions.TopLeft);
        PlaceTopLeft(titleLabel.rectTransform, 24f, 50f, 412f, 58f);

        var track = CultivationUIFactory.CreateImage("ProgressTrack", card, new Color(0.04f, 0.05f, 0.07f, 0.95f));
        track.raycastTarget = false;
        PlaceTopLeft(track.rectTransform, 24f, 114f, 412f, 6f);

        progressFill = CultivationUIFactory.CreateImage("ProgressFill", track.rectTransform, CultivationUIFactory.Gold);
        progressFill.raycastTarget = false;
        progressFill.rectTransform.anchorMin = new Vector2(0f, 0f);
        progressFill.rectTransform.anchorMax = new Vector2(1f, 1f);
        progressFill.rectTransform.pivot = new Vector2(0f, 0.5f);
        progressFill.rectTransform.offsetMin = Vector2.zero;
        progressFill.rectTransform.offsetMax = Vector2.zero;

        bodyLabel = CultivationUIFactory.CreateText("Body", card, string.Empty, 17f,
            CultivationUIFactory.TextMain, TextAlignmentOptions.TopLeft);
        bodyLabel.lineSpacing = 4f;
        PlaceTopLeft(bodyLabel.rectTransform, 24f, 132f, 412f, 262f);
        bodyBinder = CodexLinkBinder.Attach(bodyLabel);

        var separator = CultivationUIFactory.CreateImage("Separator", card, new Color(0.78f, 0.64f, 0.36f, 0.25f));
        separator.raycastTarget = false;
        PlaceTopLeft(separator.rectTransform, 24f, 402f, 412f, 1f);

        var objectiveCaption = CultivationUIFactory.CreateText("ObjectiveCaption", card, "ЦЕЛЬ", 12f,
            CultivationUIFactory.GoldDim, TextAlignmentOptions.MidlineLeft);
        objectiveCaption.characterSpacing = 6f;
        PlaceTopLeft(objectiveCaption.rectTransform, 24f, 410f, 160f, 18f);

        var objectiveBox = CultivationUIFactory.CreateImage("ObjectiveBox", card,
            new Color(0.1f, 0.11f, 0.14f, 0.95f));
        objectiveBox.raycastTarget = false;
        CultivationUIFactory.AddGoldBorder(objectiveBox, 0.22f, 1f);
        PlaceTopLeft(objectiveBox.rectTransform, 24f, 432f, 412f, 54f);

        objectiveLabel = CultivationUIFactory.CreateText("Objective", objectiveBox.rectTransform, string.Empty, 15f,
            CultivationUIFactory.TextMain, TextAlignmentOptions.MidlineLeft);
        CultivationUIFactory.Stretch(objectiveLabel.rectTransform);
        objectiveLabel.margin = new Vector4(12f, 4f, 12f, 4f);
        objectiveBinder = CodexLinkBinder.Attach(objectiveLabel);

        statusLabel = CultivationUIFactory.CreateText("Status", card, string.Empty, 14f,
            CultivationUIFactory.TextMuted, TextAlignmentOptions.MidlineLeft);
        PlaceTopLeft(statusLabel.rectTransform, 24f, 494f, 412f, 22f);

        backButton = CultivationUIFactory.CreateButton("Back", card, "Назад", new Vector2(100f, 48f),
            GoToPreviousStep, CultivationUIFactory.GoldDim, 16f);
        PlaceTopLeft((RectTransform)backButton.transform, 24f, 532f, 100f, 48f);

        skipButton = CultivationUIFactory.CreateButton("Skip", card, "Пропустить", new Vector2(130f, 48f),
            SkipCurrentStep, CultivationUIFactory.GoldDim, 14f);
        PlaceTopLeft((RectTransform)skipButton.transform, 134f, 532f, 130f, 48f);

        nextButton = CultivationUIFactory.CreateButton("Next", card, "Далее", new Vector2(140f, 48f),
            GoToNextStep, CultivationUIFactory.Gold, 16f);
        PlaceTopLeft((RectTransform)nextButton.transform, 296f, 532f, 140f, 48f);
        nextLabel = nextButton.GetComponentInChildren<TextMeshProUGUI>(true);

        var closeButton = CultivationUIFactory.CreateButton("Close", card, "×", new Vector2(34f, 34f),
            CloseTutorial, CultivationUIFactory.Danger, 22f);
        PlaceTopRight((RectTransform)closeButton.transform, 14f, 12f, 34f, 34f);

        var keyHint = CultivationUIFactory.CreateText("KeyHint", card,
            "F1 — далее   ·   F2 — пропустить   ·   F3 — закрыть", 11f,
            CultivationUIFactory.TextMuted, TextAlignmentOptions.Center);
        PlaceTopLeft(keyHint.rectTransform, 24f, 586f, 412f, 22f);

        rootObject.SetActive(false);
    }

    private void RefreshUI()
    {
        if (!uiBuilt) return;

        TutorialStepDefinition step = progress.CurrentStep;
        if (step == null) return;

        bool complete = progress.IsCurrentComplete;
        bool last = progress.CurrentIndex >= progress.StepCount - 1;

        sectionLabel.text = step.Section.ToUpperInvariant();
        counterLabel.text = (progress.CurrentIndex + 1) + " / " + progress.StepCount;
        titleLabel.text = step.Title;
        bodyBinder?.ClearHover();
        objectiveBinder?.ClearHover();
        bodyLabel.text = CodexRichText.Linkify(step.Body);
        objectiveLabel.text = CodexRichText.Linkify(step.Objective);

        if (step.IsInformational)
        {
            statusLabel.text = "Справочная карточка";
            statusLabel.color = CultivationUIFactory.GoldDim;
        }
        else if (complete)
        {
            statusLabel.text = "Действие выполнено — переход к следующему шагу…";
            statusLabel.color = CultivationUIFactory.Success;
        }
        else
        {
            statusLabel.text = "Выполните действие из блока «Цель»";
            statusLabel.color = CultivationUIFactory.TextMuted;
        }

        SetProgressFill(progress.Progress01);

        backButton.interactable = progress.CurrentIndex > 0;
        skipButton.gameObject.SetActive(!step.IsInformational);
        nextButton.interactable = complete;
        if (nextLabel != null)
            nextLabel.text = last ? "Завершить" : step.ConfirmLabel;
    }

    private void SetProgressFill(float value)
    {
        if (progressFill == null) return;
        RectTransform rect = progressFill.rectTransform;
        rect.anchorMin = new Vector2(0f, 0f);
        rect.anchorMax = new Vector2(Mathf.Clamp01(value), 1f);
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }

    private static void PlaceTopLeft(RectTransform rect, float x, float y, float width, float height)
    {
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = new Vector2(x, -y);
        rect.sizeDelta = new Vector2(width, height);
    }

    private static void PlaceTopRight(RectTransform rect, float x, float y, float width, float height)
    {
        rect.anchorMin = new Vector2(1f, 1f);
        rect.anchorMax = new Vector2(1f, 1f);
        rect.pivot = new Vector2(1f, 1f);
        rect.anchoredPosition = new Vector2(-x, -y);
        rect.sizeDelta = new Vector2(width, height);
    }
}
