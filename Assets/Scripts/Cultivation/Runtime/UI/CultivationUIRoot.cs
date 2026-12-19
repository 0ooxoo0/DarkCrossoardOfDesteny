using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Корень UI культивации: собирает все панели под существующим Canvas и раздаёт ввод.
/// Чужие элементы HUD (хотбар, HP-бар, инвентарь) не изменяются.
/// </summary>
[DisallowMultipleComponent]
public class CultivationUIRoot : MonoBehaviour
{
    public static CultivationUIRoot Instance { get; private set; }

    public Canvas Canvas { get; private set; }
    public PlayerVitalsUI Vitals { get; private set; }
    public DebuffPanelUI Debuffs { get; private set; }
    public AlchemyPanelUI Alchemy { get; private set; }
    public SkillListUI Skills { get; private set; }
    public DaoTreeUI DaoTree { get; private set; }
    public DaoHudBarUI DaoBar { get; private set; }
    public MeditationScreenUI MeditationScreen { get; private set; }
    public QiBarUI QiBar { get; private set; }
    public CultivationUI CultivationPanel { get; private set; }
    public TechniqueListUI Techniques { get; private set; }
    public MeditationUI MeditationOverlay { get; private set; }
    public BreakthroughUI BreakthroughPanel { get; private set; }
    public CultivationQuickBarUI QuickBar { get; private set; }
    public DaoSettingsPanelUI DaoSettings { get; private set; }
    public CultivationToastUI Toast { get; private set; }

    private MeditationController meditation;
    private CultivationCastController caster;
    private UiManager uiManager;
    private DarkCrossroad.World.WorldMapOverlay worldMapOverlay;
    private float nextWorldMapScan;

    /// <summary>Открыта ли любая модальная панель культивации/медитации (без полной карты).</summary>
    public bool HasAnyOpenPanel =>
        (CultivationPanel != null && CultivationPanel.IsOpen) ||
        (Techniques != null && Techniques.IsOpen) ||
        (Alchemy != null && Alchemy.IsOpen) ||
        (Skills != null && Skills.IsOpen) ||
        (DaoTree != null && DaoTree.IsOpen) ||
        (DaoSettings != null && DaoSettings.IsOpen) ||
        (MeditationScreen != null && MeditationScreen.IsOpen) ||
        (BreakthroughPanel != null && BreakthroughPanel.gameObject.activeSelf);

    public bool IsInputBlocked =>
        HasAnyOpenPanel ||
        IsFullMapOpen() ||
        (GameMenuController.Instance != null && GameMenuController.Instance.IsAnyPanelOpen) ||
        (RetentionService.Instance != null && RetentionService.Instance.IsPanelOpen);

    private bool IsFullMapOpen()
    {
        if (worldMapOverlay == null && Time.unscaledTime >= nextWorldMapScan)
        {
            nextWorldMapScan = Time.unscaledTime + 1f;
            worldMapOverlay = FindFirstObjectByType<DarkCrossroad.World.WorldMapOverlay>(FindObjectsInactive.Include);
        }

        return worldMapOverlay != null && worldMapOverlay.IsFullMapOpen;
    }

    public static CultivationUIRoot Create(QiComponent qi, CultivationSystem cultivation, DaoSystem dao,
        MeditationController meditationController, BreakthroughSequence breakthrough, CultivationConfig config,
        CultivationCastController caster, Action<TechniqueData> assignHandler, UiManager manager,
        CultivationDebuffController debuffController = null, AlchemyService alchemyService = null,
        AlchemySkill alchemySkill = null, IReadOnlyList<AlchemyRecipe> alchemyRecipes = null,
        PassiveSkillService passiveService = null, CultivationAbilityBridge abilityBridge = null)
    {
        if (Instance != null) return Instance;

        CultivationUIFactory.EnsureEventSystem();
        var canvas = CultivationUIFactory.FindOrCreateCanvas();
        var rootRect = CultivationUIFactory.CreateRect("Cultivation UI", canvas.transform);
        CultivationUIFactory.Stretch(rootRect);

        var root = rootRect.gameObject.AddComponent<CultivationUIRoot>();
        root.Build(canvas, qi, cultivation, dao, meditationController, breakthrough, config, caster,
            assignHandler, manager, debuffController, alchemyService, alchemySkill, alchemyRecipes,
            passiveService, abilityBridge);
        return root;
    }

    private void Build(Canvas canvas, QiComponent qi, CultivationSystem cultivation, DaoSystem dao,
        MeditationController meditationController, BreakthroughSequence breakthrough, CultivationConfig config,
        CultivationCastController caster, Action<TechniqueData> assignHandler, UiManager manager,
        CultivationDebuffController debuffController, AlchemyService alchemyService,
        AlchemySkill alchemySkill, IReadOnlyList<AlchemyRecipe> alchemyRecipes,
        PassiveSkillService passiveService, CultivationAbilityBridge abilityBridge)
    {
        Instance = this;
        Canvas = canvas;
        meditation = meditationController;
        this.caster = caster;
        uiManager = manager;

        var vitalsRect = CultivationUIFactory.CreateRect("Player Vitals", canvas.transform);
        Vitals = vitalsRect.gameObject.AddComponent<PlayerVitalsUI>();
        PlayerHealth playerHealth = FindFirstObjectByType<PlayerHealth>();
        Vitals.Build(playerHealth, qi, cultivation, dao, canvas.transform);
        QiBar = Vitals.QiBar;

        if (debuffController != null)
        {
            var debuffRect = CultivationUIFactory.CreateRect("Debuff Panel", canvas.transform);
            Debuffs = debuffRect.gameObject.AddComponent<DebuffPanelUI>();
            Debuffs.Build(debuffController, canvas.transform);
        }

        var meditationScreenRect = CultivationUIFactory.CreateRect("Meditation Screen", canvas.transform);
        MeditationScreen = meditationScreenRect.gameObject.AddComponent<MeditationScreenUI>();
        MeditationScreen.Build(meditation, cultivation, dao, debuffController,
            config != null ? config.MeditationRisk : null, canvas.transform);
        Vitals.ConfigureMeditationScreen(MeditationScreen);

        var daoBarRect = CultivationUIFactory.CreateRect("Dao Bar", canvas.transform);
        DaoBar = daoBarRect.gameObject.AddComponent<DaoHudBarUI>();
        DaoBar.Build(dao, cultivation, MeditationScreen, canvas.transform);

        if (alchemyService != null)
        {
            var alchemyRect = CultivationUIFactory.CreateRect("Alchemy Panel", canvas.transform);
            Alchemy = alchemyRect.gameObject.AddComponent<AlchemyPanelUI>();
            Alchemy.Build(alchemyService, alchemySkill, FindFirstObjectByType<Inventory>(FindObjectsInactive.Include),
                cultivation, dao, alchemyRecipes, canvas.transform);
        }

        var skillsRect = CultivationUIFactory.CreateRect("Skill List", canvas.transform);
        Skills = skillsRect.gameObject.AddComponent<SkillListUI>();
        Skills.Build(dao, cultivation, passiveService, abilityBridge, canvas.transform);

        var treeRect = CultivationUIFactory.CreateRect("Dao Tree", canvas.transform);
        DaoTree = treeRect.gameObject.AddComponent<DaoTreeUI>();
        DaoTree.Build(dao, cultivation, canvas.transform);
        Skills.SetTree(DaoTree);

        var daoSettingsRect = CultivationUIFactory.CreateRect("Dao Settings", canvas.transform);
        DaoSettings = daoSettingsRect.gameObject.AddComponent<DaoSettingsPanelUI>();
        DaoSettings.Build(Skills, DaoTree, Alchemy, canvas.transform);

        var techniqueRect = CultivationUIFactory.CreateRect("Technique List", transform);
        Techniques = techniqueRect.gameObject.AddComponent<TechniqueListUI>();
        Techniques.Build(dao, cultivation, config);

        if (assignHandler != null)
            Techniques.AssignFallback = assignHandler;

        var cultivationRect = CultivationUIFactory.CreateRect("Cultivation Panel", transform);
        CultivationPanel = cultivationRect.gameObject.AddComponent<CultivationUI>();
        CultivationPanel.Build(cultivation, dao, meditation, breakthrough, config, Techniques, uiManager);
        // Кнопка «Техники» в панели ведёт в единый экран скиллов.
        CultivationPanel.SetSkillList(Skills);
        CultivationPanel.SetTree(DaoTree);

        var meditationRect = CultivationUIFactory.CreateRect("Meditation Overlay", transform);
        MeditationOverlay = meditationRect.gameObject.AddComponent<MeditationUI>();
        MeditationOverlay.Build(meditation, cultivation, dao);

        var breakthroughRect = CultivationUIFactory.CreateRect("Breakthrough Panel", transform);
        BreakthroughPanel = breakthroughRect.gameObject.AddComponent<BreakthroughUI>();
        BreakthroughPanel.Build(breakthrough, cultivation);

        var toastRect = CultivationUIFactory.CreateRect("Cultivation Toast", canvas.transform);
        Toast = toastRect.gameObject.AddComponent<CultivationToastUI>();
        Toast.Build(canvas.transform);

        if (caster == null) return;

        var quickRect = CultivationUIFactory.CreateRect("Quick Bar", transform);
        QuickBar = quickRect.gameObject.AddComponent<CultivationQuickBarUI>();
        QuickBar.Build(caster, Techniques, dao);
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private void Update()
    {
        if (CultivationPanel == null) return;

        // Под открытой модальной панелью удержания B/Tab не должны трогать медитацию/культивацию.
        if (RetentionService.Instance != null && RetentionService.Instance.IsPanelOpen)
        {
            UpdateQuickBarVisibility();
            return;
        }

        // C6-10/C6-17: окно медитации модально, а в Alt-режиме (и на карте) мышь
        // принадлежит HUD — Tab/B/I не должны открывать/закрывать панели.
        if (MeditationScreenUI.AnyOpen || HudPointerMode.GameplayHotkeysBlocked)
        {
            UpdateQuickBarVisibility();
            return;
        }

        bool panelPressed = CultivationInput.Pressed(InputActionIds.TechniquePanel, Key.Tab, KeyCode.Tab) ||
                            (InputRemapManager.Instance == null && CultivationInput.Pressed(Key.C, KeyCode.C));
        if (panelPressed)
        {
            // Tab закрывает только верхнюю панель: дочерние оверлеи не должны
            // оставаться открытыми, пока родитель закрыт и игра продолжается.
            if (DaoSettings != null && DaoSettings.IsOpen) DaoSettings.Close();
            else if (DaoTree != null && DaoTree.IsOpen) DaoTree.Close();
            else if (Skills != null && Skills.IsOpen) Skills.Close();
            else if (Techniques != null && Techniques.IsOpen) Techniques.Close();
            else CultivationPanel.Toggle();
        }

        if (CultivationInput.Pressed(InputActionIds.Meditation, Key.B, KeyCode.B) && !IsInputBlocked && meditation != null)
        {
            if (meditation.IsMeditating)
            {
                meditation.RequestManualStop();
            }
            else if (!meditation.EnterMeditation(out string reason))
            {
                string message = string.IsNullOrEmpty(reason) ? "причина неизвестна" : reason;
                ShowToast(message.StartsWith("Медитация") ? message : "Медитация недоступна: " + message);
            }
        }

        UpdateQuickBarVisibility();
    }

    /// <summary>Показать тост культивации (причина отказа, последствия прерывания).</summary>
    public void ShowToast(string message, float duration = 6f)
    {
        if (Toast != null) Toast.Show(message, duration);
    }

    /// <summary>Открыть панель культивации (например, кнопкой «Открыть культивацию» при заполненном опыте).</summary>
    public void OpenCultivationPanel()
    {
        if (MeditationScreen != null && MeditationScreen.IsOpen) MeditationScreen.Close();
        if (CultivationPanel == null || CultivationPanel.IsOpen) return;
        CultivationPanel.Open();
    }

    private void UpdateQuickBarVisibility()
    {
        if (QuickBar == null) return;

        bool meditating = meditation != null && meditation.IsMeditating;
        bool suppressed = caster != null && caster.IsSuppressed;
        bool shouldShow = !meditating && !suppressed && !HudVisibilityController.CurrentHudHidden;

        if (QuickBar.gameObject.activeSelf != shouldShow)
            QuickBar.gameObject.SetActive(shouldShow);
    }
}
