using DarkCrossroad.World;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Прячет игровой HUD (виталы HP/Ци, полосу Дао, дебафы, хотбар способностей,
/// чип «Знамения», быстрый бар и миникарту) при открытых меню/панелях и во время
/// медитации, возвращая его после закрытия. Модальные панели, оверлей медитации
/// (MeditationUI), карточка обучения, панель лута и всплывающий урон не трогаются.
/// </summary>
[DefaultExecutionOrder(-250)]
[DisallowMultipleComponent]
public class HudVisibilityController : MonoBehaviour
{
    private static bool currentHudHidden;

    /// <summary>HUD сейчас скрыт правилом (читает CultivationUIRoot для быстрого бара).</summary>
    public static bool CurrentHudHidden => currentHudHidden;

    private CultivationUIRoot root;
    private PlayerVitalsUI vitals;
    private DaoHudBarUI daoBar;
    private DebuffPanelUI debuffs;
    private AbilityBarUI abilityBar;
    private RetentionHudChipUI retentionChip;
    private UiManager uiManager;
    private InventoryPanelUI inventoryPanel;
    private BookReaderUI bookReader;
    private BookWorldHintUI bookWorldHint;
    private LootPanelUI lootPanel;
    private WorldMapOverlay worldMap;
    private MeditationController meditation;

    private float nextScanTime;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void InitializeOnLoad()
    {
        SceneManager.sceneLoaded -= HandleSceneLoaded;
        SceneManager.sceneLoaded += HandleSceneLoaded;
        Setup(SceneManager.GetActiveScene());
    }

    private static void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        ResetForTests();
        Setup(scene);
    }

    private static void Setup(Scene scene)
    {
        if (!scene.IsValid() || !scene.isLoaded) return;
        if (FindFirstObjectByType<HudVisibilityController>(FindObjectsInactive.Include) != null) return;

        bool hasPlayer = FindFirstObjectByType<PlayerController>(FindObjectsInactive.Include) != null;
        if (!hasPlayer && scene.name != "AutoMap") return;

        var go = new GameObject("[Hud Visibility]");
        SceneManager.MoveGameObjectToScene(go, scene);
        go.AddComponent<HudVisibilityController>();
    }

    private void Update()
    {
        Tick();
    }

    private void OnDisable()
    {
        ResetState();
    }

    private void OnDestroy()
    {
        ResetState();
    }

    private void ResetState()
    {
        if (currentHudHidden) RestoreElementsVisible();
        currentHudHidden = false;
    }

    private void RestoreElementsVisible()
    {
        SetElementActive(vitals, true);
        SetElementActive(daoBar, true);
        SetElementActive(debuffs, true);
        if (abilityBar != null) abilityBar.SetHudHidden(false);
        if (retentionChip != null && !retentionChip.gameObject.activeSelf)
            retentionChip.gameObject.SetActive(true);
        if (worldMap != null) worldMap.SetHudHidden(false);
    }

    internal static void ResetForTests()
    {
        currentHudHidden = false;
    }

    internal void TickForTests()
    {
        Tick();
    }

    private void Tick()
    {
        ResolveReferences();
        HudVisibilityState state = BuildState();
        bool showHud = HudVisibilityRule.ShouldShowHud(state);
        bool showMinimap = HudVisibilityRule.ShouldShowMinimap(state);
        ApplyVisibility(showHud, showMinimap);
    }

    private void ResolveReferences()
    {
        bool hasWindowRefs = uiManager != null && inventoryPanel != null && bookReader != null &&
                             worldMap != null && meditation != null;
        bool hasHudRefs = vitals != null && daoBar != null && debuffs != null &&
                          abilityBar != null && retentionChip != null;
        if (hasWindowRefs && hasHudRefs) return;
        if (Time.unscaledTime < nextScanTime) return;
        nextScanTime = Time.unscaledTime + 0.5f;

        if (root == null) root = CultivationUIRoot.Instance;
        if (root != null)
        {
            if (vitals == null) vitals = root.Vitals;
            if (daoBar == null) daoBar = root.DaoBar;
            if (debuffs == null) debuffs = root.Debuffs;
        }

        if (uiManager == null) uiManager = FindFirstObjectByType<UiManager>(FindObjectsInactive.Include);
        if (inventoryPanel == null) inventoryPanel = FindFirstObjectByType<InventoryPanelUI>(FindObjectsInactive.Include);
        if (bookReader == null) bookReader = FindFirstObjectByType<BookReaderUI>(FindObjectsInactive.Include);
        if (bookWorldHint == null) bookWorldHint = FindFirstObjectByType<BookWorldHintUI>(FindObjectsInactive.Include);
        if (lootPanel == null) lootPanel = FindFirstObjectByType<LootPanelUI>(FindObjectsInactive.Include);
        if (worldMap == null) worldMap = FindFirstObjectByType<WorldMapOverlay>(FindObjectsInactive.Include);
        if (meditation == null) meditation = FindFirstObjectByType<MeditationController>(FindObjectsInactive.Include);
        if (abilityBar == null) abilityBar = FindFirstObjectByType<AbilityBarUI>(FindObjectsInactive.Include);
        if (retentionChip == null) retentionChip = FindFirstObjectByType<RetentionHudChipUI>(FindObjectsInactive.Include);
    }

    private HudVisibilityState BuildState()
    {
        var state = new HudVisibilityState();

        state.PauseMenuOpen = uiManager != null && uiManager.IsOpen;
        GameMenuController menu = GameMenuController.Instance;
        state.AnyGameMenuPanel = menu != null && menu.IsAnyPanelOpen;
        state.InventoryOpen = inventoryPanel != null && inventoryPanel.IsOpen;
        state.RetentionOpen = RetentionService.Instance != null && RetentionService.Instance.IsPanelOpen;
        state.FullMapOpen = worldMap != null && worldMap.IsFullMapOpen;
        state.BookReaderOpen = bookReader != null && bookReader.IsOpen;
        state.Meditating = meditation != null && meditation.IsMeditating;
        state.PauseCoordinatorActive = PauseCoordinator.IsPaused;

        CultivationUIRoot r = root;
        if (r != null)
        {
            state.CultivationPanelOpen = r.CultivationPanel != null && r.CultivationPanel.IsOpen;
            state.DaoTreeOpen = r.DaoTree != null && r.DaoTree.IsOpen;
            state.SkillsOpen = r.Skills != null && r.Skills.IsOpen;
            state.AlchemyOpen = r.Alchemy != null && r.Alchemy.IsOpen;
            state.TechniquesOpen = r.Techniques != null && r.Techniques.IsOpen;
            state.BreakthroughOpen = r.BreakthroughPanel != null && r.BreakthroughPanel.gameObject.activeSelf;
            state.DaoSettingsOpen = r.DaoSettings != null && r.DaoSettings.IsOpen;
            state.MeditationScreenOpen = r.MeditationScreen != null && r.MeditationScreen.IsOpen;
        }

        return state;
    }

    private void ApplyVisibility(bool showHud, bool showMinimap)
    {
        bool hidden = !showHud;
        currentHudHidden = hidden;

        SetElementActive(vitals, !hidden);
        SetElementActive(daoBar, !hidden);
        SetElementActive(debuffs, !hidden);

        if (abilityBar != null) abilityBar.SetHudHidden(hidden);

        if (retentionChip != null)
        {
            bool shouldBeActive = !hidden;
            if (retentionChip.gameObject.activeSelf != shouldBeActive)
            {
                retentionChip.gameObject.SetActive(shouldBeActive);
                if (shouldBeActive) retentionChip.Refresh();
            }
        }

        if (worldMap != null) worldMap.SetHudHidden(!showMinimap);
        // Контекстная подсказка книги и панель лута не должны оставаться поверх медитации/модалок.
        if (hidden)
        {
            if (bookWorldHint != null) bookWorldHint.Hide();
            if (lootPanel != null) lootPanel.Hide();
        }
    }

    private static void SetElementActive(Component component, bool active)
    {
        if (component == null) return;
        GameObject go = component.gameObject;
        if (go.activeSelf != active) go.SetActive(active);
    }
}
