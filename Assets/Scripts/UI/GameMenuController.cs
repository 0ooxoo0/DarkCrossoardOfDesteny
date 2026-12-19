using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

#if UNITY_ANDROID
#error This project currently targets PC only; Android touch input is not supported.
#endif

/// <summary>
/// Единый владелец Esc: стек открытых панелей, пауза и кнопки меню.
/// Панели сообщают об открытии и закрытии, Esc закрывает верхнюю панель,
/// а когда стек пуст — открывает или закрывает паузу через <see cref="UiManager"/>.
/// </summary>
[DisallowMultipleComponent]
public class GameMenuController : MonoBehaviour
{
    [Header("Кнопки паузы")]
    [SerializeField] private Button cultivationButton;
    [SerializeField] private Button skillsButton;
    [SerializeField] private Button craftingButton;
    [SerializeField] private Button journalButton;

    [Header("Legacy scene lookup")]
    [SerializeField] private string pauseMenuRootName = "PauseMenu";
    [SerializeField] private string buttonContainerName = "Кнопки";

    private readonly List<GameObject> openPanels = new List<GameObject>();
    private readonly HashSet<GameObject> registered = new HashSet<GameObject>();

    private UiManager uiManager;
    private bool buttonsWired;

    public static GameMenuController Instance { get; private set; }

    /// <summary>Открыта ли хотя бы одна панель стека.</summary>
    public bool IsAnyPanelOpen => openPanels.Count > 0;

    /// <summary>Стек открытых панелей (последняя — верхняя).</summary>
    public IReadOnlyList<GameObject> OpenPanels => openPanels;

    /// <summary>Является ли панель верхней в стеке Esc.</summary>
    public bool IsTopPanel(GameObject panel)
    {
        if (panel == null) return false;
        for (int i = openPanels.Count - 1; i >= 0; i--)
        {
            if (openPanels[i] != null) return openPanels[i] == panel;
        }

        return false;
    }

    /// <summary>Открыта ли сейчас пауза (корневое меню UiManager).</summary>
    public bool IsPauseOpen
    {
        get
        {
            ResolveUiManager();
            return uiManager != null && uiManager.IsOpen;
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (FindFirstObjectByType<GameMenuController>() != null) return;

        var go = new GameObject("[Game Menu]");
        go.AddComponent<GameMenuController>();
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }

        Instance = this;
        ResolveUiManager();
        WirePauseButtons();
    }

    private void Start()
    {
        ResolveUiManager();
        WirePauseButtons();
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private void Update()
    {
        WirePauseButtons();

        // Если UiManager в сцене есть, Esc приходит от него; иначе — здесь.
        ResolveUiManager();
        if (uiManager != null) return;
        if (Keyboard.current == null || !Keyboard.current.escapeKey.wasPressedThisFrame) return;

        ToggleMenu();
    }

    /// <summary>Регистрирует панель как управляемую (без открытия).</summary>
    public void RegisterPanel(GameObject panel)
    {
        if (panel != null) registered.Add(panel);
    }

    /// <summary>Добавляет панель в стек открытых и показывает её.</summary>
    public void OpenPanel(GameObject panel)
    {
        if (panel == null) return;

        RegisterPanel(panel);
        if (!panel.activeSelf) panel.SetActive(true);
        UnlockCursorForUi();

        if (!openPanels.Contains(panel))
        {
            openPanels.Add(panel);
            AudioService.EnsureExists().Play("ui.open");
            RefreshAudioState();
        }
    }

    /// <summary>Панель закрылась сама — убирает её из стека.</summary>
    public void NotifyClosed(GameObject panel)
    {
        if (panel == null) return;

        bool removed = openPanels.Remove(panel);
        if (!removed) return;

        AudioService.EnsureExists().Play("ui.close");
        RefreshAudioState();
        RestoreCursorIfIdle();
    }

    /// <summary>
    /// Открывает подпанель паузы и регистрирует её в стеке Esc.
    /// Панели с собственным OnEnable (звук, управление, графика) сами вызывают OpenPanel,
    /// поэтому повторной регистрации и лишнего звука не будет.
    /// </summary>
    public void OpenSubpanel(GameObject panel)
    {
        if (panel == null) return;

        if (!panel.activeSelf) panel.SetActive(true);
        UnlockCursorForUi();

        if (!openPanels.Contains(panel))
        {
            openPanels.Add(panel);
            AudioService.EnsureExists().Play("ui.open");
            RefreshAudioState();
        }
    }

    /// <summary>Закрывает конкретную подпанель и возвращает управление паузе/игре.</summary>
    public void CloseSubpanel(GameObject panel)
    {
        if (panel == null) return;
        if (TryCloseGuardedPanel(panel)) return;

        if (panel.activeSelf)
            InvokeClose(panel);
        if (panel.activeSelf) panel.SetActive(false);

        if (openPanels.Contains(panel))
            NotifyClosed(panel);

        RestoreCursorIfIdle();
    }

    /// <summary>
    /// Закрывает панель, если её компонент реализует <see cref="ISettingsCloseGuard"/>.
    /// Возвращает true, если закрытие обработано (панель закрыта или показан диалог).
    /// </summary>
    private bool TryCloseGuardedPanel(GameObject panel)
    {
        if (panel == null) return false;

        var guard = panel.GetComponent<ISettingsCloseGuard>();
        if (guard == null) return false;

        if (guard.TryCloseFromMenu())
        {
            if (panel != null && panel.activeSelf) panel.SetActive(false);
            if (panel != null && openPanels.Contains(panel)) NotifyClosed(panel);
            RestoreCursorIfIdle();
        }

        return true;
    }

    /// <summary>
    /// Вызывается из UiManager.CloseUI: если поверх паузы открыта панель настроек,
    /// не даём закрыть паузу в обход диалога сохранения.
    /// </summary>
    public bool HandlePauseCloseRequest()
    {
        if (openPanels.Count == 0) return false;

        GameObject top = openPanels[openPanels.Count - 1];
        if (top == null) return false;
        if (top.GetComponent<ISettingsCloseGuard>() == null) return false;

        CloseTopPanel();
        return true;
    }

    /// <summary>
    /// Вызывает Close() у компонента панели напрямую (без SendMessage):
    /// так закрытие работает и в Play Mode, и в EditMode-тестах, и на неактивных объектах.
    /// </summary>
    private static void InvokeClose(GameObject panel)
    {
        if (panel == null) return;

        MonoBehaviour[] behaviours = panel.GetComponents<MonoBehaviour>();
        for (int i = 0; i < behaviours.Length; i++)
        {
            MonoBehaviour behaviour = behaviours[i];
            if (behaviour == null) continue;

            System.Reflection.MethodInfo close = behaviour.GetType().GetMethod(
                "Close",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic,
                null, System.Type.EmptyTypes, null);
            if (close == null || close.DeclaringType == typeof(MonoBehaviour)) continue;

            try
            {
                close.Invoke(behaviour, null);
            }
            catch (System.Exception exception)
            {
                Debug.LogException(exception, behaviour);
            }

            return;
        }
    }

    /// <summary>Закрывает верхнюю панель стека.</summary>
    public void CloseTopPanel()
    {
        if (openPanels.Count == 0) return;

        GameObject panel = openPanels[openPanels.Count - 1];

        if (panel == null)
        {
            openPanels.RemoveAt(openPanels.Count - 1);
            RefreshAudioState();
            RestoreCursorIfIdle();
            return;
        }

        // Панели настроек сами решают, закрываться сразу или спросить о сохранении.
        if (TryCloseGuardedPanel(panel)) return;

        // У панелей разный Close (инвентарь, культивация, скиллы, алхимия, настройки).
        InvokeClose(panel);
        if (panel != null && panel.activeSelf) panel.SetActive(false);

        // Если у панели не было Close(), NotifyClosed снимает её со стеком,
        // играет звук закрытия и пересчитывает приглушение музыки.
        if (panel != null && openPanels.Contains(panel))
            NotifyClosed(panel);

        RestoreCursorIfIdle();
    }

    /// <summary>
    /// Приглушает музыку, только пока открыта пауза или любая панель поверх неё.
    /// Вызывается также из UiManager при открытии/закрытии паузы.
    /// </summary>
    public void RefreshAudioState()
    {
        ResolveUiManager();
        bool shouldDuck = openPanels.Count > 0 || (uiManager != null && uiManager.IsOpen);
        if (MusicDirector.Instance != null)
            MusicDirector.Instance.SetDucked(shouldDuck);
    }

    /// <summary>Esc: закрыть верхнюю панель или переключить меню паузы.</summary>
    public void ToggleMenu()
    {
        // Открытый диалог сохранения настроек — отдельный модальный слой:
        // Esc закрывает его как «Назад», не закрывая панель настроек.
        if (SettingsSavePrompt.IsOpen)
        {
            SettingsSavePrompt.HandleEscape();
            return;
        }
        if (SettingsSavePrompt.EscapeConsumedThisFrame) return;

        // Пока игрок назначает клавишу, Esc — это отмена ребинда,
        // а не закрытие паузы. Флаг EscapeConsumedThisFrame нужен потому,
        // что менеджер может отменить ребинд раньше в этом же кадре.
        if (InputRemapManager.IsRebinding || InputRemapManager.EscapeConsumedThisFrame)
            return;

        // Приоритет прицела магии: Esc в прицеле отменяет прицел и не открывает паузу.
        MagicAimController magicAim = FindFirstObjectByType<MagicAimController>();
        if (magicAim != null && magicAim.IsAiming)
        {
            magicAim.TryCancelAim();
            return;
        }

        CultivationUIRoot cultivationUi = CultivationUIRoot.Instance;
        if (cultivationUi != null && cultivationUi.MeditationScreen != null &&
            cultivationUi.MeditationScreen.IsOpen)
        {
            cultivationUi.MeditationScreen.Close();
            return;
        }

        if (openPanels.Count > 0)
        {
            CloseTopPanel();
            return;
        }

        // Полная карта мира — тоже модальный экран: Esc закрывает её до открытия паузы.
        DarkCrossroad.World.WorldMapOverlay worldMap =
            FindFirstObjectByType<DarkCrossroad.World.WorldMapOverlay>(FindObjectsInactive.Include);
        if (worldMap != null && worldMap.IsFullMapOpen)
        {
            worldMap.CloseFullMap();
            return;
        }

        ResolveUiManager();
        if (uiManager == null)
        {
            Debug.LogWarning("[GameMenu] UiManager не найден — меню паузы недоступно.");
            return;
        }

        if (uiManager.IsOpen) uiManager.CloseUI();
        else uiManager.OpenUI();
    }

    /// <summary>Открывает панель культивации из меню. Пауза снимается: панель сама блокирует ввод.</summary>
    public void OpenCultivation()
    {
        ClosePauseForPanel();
        CultivationUIRoot ui = CultivationUIRoot.Instance;
        if (ui != null && ui.CultivationPanel != null) ui.CultivationPanel.Open();
    }

    /// <summary>Открывает экран скиллов (единый экран техник и пассивов).</summary>
    public void OpenSkills()
    {
        ClosePauseForPanel();
        CultivationUIRoot ui = CultivationUIRoot.Instance;
        if (ui != null && ui.Skills != null) ui.Skills.Open();
    }

    /// <summary>Открывает походный крафт.</summary>
    public void OpenCrafting()
    {
        ClosePauseForPanel();
        CultivationUIRoot ui = CultivationUIRoot.Instance;
        if (ui != null && ui.Alchemy != null) ui.Alchemy.OpenPortable();
    }

    /// <summary>Закрывает паузу и открывает инвентарь как отдельную панель со своим стеком.</summary>
    public void OpenInventory()
    {
        ClosePauseForPanel();
        InventoryPanelUI inventory = FindFirstObjectByType<InventoryPanelUI>(FindObjectsInactive.Include);
        if (inventory != null) inventory.Open();
        else Debug.LogWarning(name + ": InventoryPanelUI не найден в сцене.", this);
    }

    /// <summary>
    /// Кнопки паузы открывают панели культивации: UiManager закрывается,
    /// иначе <c>CultivationUI.Open</c> откажется открываться при активной паузе.
    /// </summary>
    private void ClosePauseForPanel()
    {
        ResolveUiManager();
        if (uiManager != null && uiManager.IsOpen) uiManager.CloseUI();
    }

    /// <summary>Журнал пока не реализован; его кнопка отключена.</summary>
    public void OpenJournal()
    {
        Debug.LogWarning(name + ": journal is not implemented.", this);
    }

    private void ResolveUiManager()
    {
        if (uiManager != null) return;
        uiManager = FindFirstObjectByType<UiManager>();
    }

    /// <summary>
    /// Игра держит курсор захваченным, а любой панели нужен свободный указатель:
    /// иначе мышью нельзя нажать ни одну кнопку (Time.timeScale = 0 только останавливает мир).
    /// </summary>
    private static void UnlockCursorForUi()
    {
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    /// <summary>Зажат Alt или активен режим свободного курсора HUD/карты.</summary>
    internal static bool CursorRestoreBlockedByAlt =>
        HudAltModeController.IsHeld || HudPointerMode.IsActive || HudPointerMode.IsMapOverlayActive;

    /// <summary>Подмена записи курсора в EditMode-тестах (в редакторе Cursor.lockState ненадёжен).</summary>
    internal static System.Action<CursorLockMode, bool> CursorSetterForTests;

    /// <summary>
    /// Возвращает захват курсора, когда стек панелей опустел и меню паузы закрыто.
    /// Пока зажат Alt (или открыт экран карты/культивации), курсор не захватываем.
    /// </summary>
    public void RestoreCursorIfIdle()
    {
        if (openPanels.Count > 0) return;

        ResolveUiManager();
        if (uiManager != null && uiManager.IsOpen) return;
        if (CursorRestoreBlockedByAlt) return;

        CultivationUIRoot cultivationUi = CultivationUIRoot.Instance;
        if (cultivationUi != null && cultivationUi.MeditationScreen != null &&
            cultivationUi.MeditationScreen.IsOpen)
            return;

        ApplyCursorLock(CursorLockMode.Locked, false);
    }

    private static void ApplyCursorLock(CursorLockMode lockMode, bool visible)
    {
        if (CursorSetterForTests != null)
        {
            CursorSetterForTests(lockMode, visible);
            return;
        }

        Cursor.lockState = lockMode;
        Cursor.visible = visible;
    }

    private void WirePauseButtons()
    {
        if (buttonsWired) return;
        buttonsWired = true;

        ResolveButton(ref cultivationButton, "Культивация", nameof(cultivationButton));
        ResolveButton(ref skillsButton, "Техники", nameof(skillsButton));
        ResolveButton(ref craftingButton, "Крафт", nameof(craftingButton));
        ResolveButton(ref journalButton, "Журнал", nameof(journalButton));

        WireButton(cultivationButton, OpenCultivation, nameof(cultivationButton));
        WireButton(skillsButton, OpenSkills, nameof(skillsButton));
        WireButton(craftingButton, OpenCrafting, nameof(craftingButton));

        if (journalButton != null)
        {
            journalButton.interactable = false;
            Debug.LogWarning(name + ": journalButton disabled because the journal is not implemented.", this);
        }
    }

    private void ResolveButton(ref Button button, string legacyName, string fieldName)
    {
        if (button == null)
        {
            Transform container = FindButtonContainer();
            if (container != null)
            {
                Transform legacyObject = container.Find(legacyName);
                if (legacyObject != null) button = legacyObject.GetComponent<Button>();
            }
        }

        if (button == null)
            Debug.LogWarning(name + ": " + fieldName + " is not assigned or found.", this);
    }

    private void WireButton(Button button, UnityEngine.Events.UnityAction action, string fieldName)
    {
        if (button == null) return;
        button.onClick.AddListener(action);
    }

    private Transform FindButtonContainer()
    {
        var transforms = FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < transforms.Length; i++)
        {
            Transform candidate = transforms[i];
            if (candidate.name != buttonContainerName) continue;

            Transform parent = candidate.parent;
            while (parent != null)
            {
                if (parent.name == pauseMenuRootName) return candidate;
                parent = parent.parent;
            }
        }

        return null;
    }
}
