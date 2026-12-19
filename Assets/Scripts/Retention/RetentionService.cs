using System;
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using DarkCrossroad.World;

/// <summary>
/// Рантайм-служба удержания «Знамение Небес»: загружает/сохраняет состояние,
/// подписывается на события медитации/способностей/опыта/алхимии, выдаёт омен-множители
/// и предоставляет действия для UI. Создаётся только в AutoMap.
/// </summary>
[DefaultExecutionOrder(-70)]
public class RetentionService : MonoBehaviour
{
    private const string AutoMapSceneName = "AutoMap";
    private const float BootstrapWaitSeconds = 30f;
    private const float DateCheckInterval = 30f;
    private const float ReferenceRetryInterval = 2f;

    private static bool booted;

    public static RetentionService Instance { get; private set; }

    public RetentionState State { get; private set; }
    public RetentionConfig Config { get; private set; }
    public Inventory Inventory { get; private set; }
    public string LastActionReason { get; private set; } = string.Empty;
    public bool IsInitialized => initialized;
    public RetentionPanelUI Panel { get; private set; }
    public RetentionHudChipUI HudChip { get; private set; }
    public bool IsPanelOpen => Panel != null && Panel.IsOpen;

    public event Action OnChanged;

    private CultivationBootstrap bootstrap;
    private CultivationSystem cultivation;
    private MeditationController meditation;
    private AlchemyService alchemy;
    private AbilitySystem abilitySystem;
    private ItemCatalog itemCatalog;

    private bool subscribedCultivation;
    private bool subscribedAlchemy;
    private bool subscribedAbility;
    private bool subscribedInventory;
    private bool initialized;
    private bool xpInitialized;
    private int lastExperienceQi;
    private float nextDateCheck;
    private float nextSaveTime;
    private float nextReferenceRetryTime;
    private float meditationAccumulator;
    private bool dirty;
    private string lastReturnToastDayKey = string.Empty;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void InitializeOnLoad()
    {
        SceneManager.sceneLoaded -= HandleSceneLoaded;
        SceneManager.sceneLoaded += HandleSceneLoaded;
        booted = false;
        TryBoot();
    }

    private static void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        booted = false;
        TryBoot();
    }

    private static bool IsAutoMapScene()
    {
        return SceneManager.GetActiveScene().name == AutoMapSceneName || WorldBootstrap.Active != null;
    }

    private static void TryBoot()
    {
        if (booted || !IsAutoMapScene() || Instance != null) return;

        booted = true;
        var go = new GameObject("[Retention]");
        go.AddComponent<RetentionService>();
    }

    private void Awake()
    {
        Instance = this;
    }

    private IEnumerator Start()
    {
        float deadline = Time.realtimeSinceStartup + BootstrapWaitSeconds;
        while (Time.realtimeSinceStartup < deadline)
        {
            bootstrap = CultivationBootstrap.Instance;
            if (bootstrap != null && bootstrap.Cultivation != null && bootstrap.Player != null) break;
            yield return null;
        }

        if (bootstrap == null || bootstrap.Cultivation == null)
        {
            Debug.LogWarning("[Retention] CultivationBootstrap не готов — удержание отключено.");
            Destroy(gameObject);
            yield break;
        }

        EnsureReferences();
        Config = RetentionConfig.Load();
        if (Config == null)
        {
            Debug.LogWarning("[Retention] Не найден Resources/Retention/RetentionConfig — используются встроенные значения.");
            Config = RetentionConfig.CreateDefault();
        }

        itemCatalog = ItemCatalog.Load();
        Config.ResolveMissingItems(itemCatalog);

        string today = RetentionState.TodayKey();
        State = RetentionStore.LoadOrCreate(Config, today);
        Subscribe();
        ApplyOmenMultipliers();
        initialized = true;
        nextDateCheck = Time.unscaledTime + DateCheckInterval;
        nextSaveTime = Time.unscaledTime;
        nextReferenceRetryTime = Time.unscaledTime + ReferenceRetryInterval;
        Debug.Log("[Retention] Знамение дня: " + State.Omen.Name + ", камни: " + State.Stones +
                  ", серия: " + State.Streak + ".");
        BuildUi();
        InstallPauseMenuHook();
        NotifyReturnSummaryIfNeeded();
        OnChanged?.Invoke();
    }

    private void EnsureReferences()
    {
        if (bootstrap == null) bootstrap = CultivationBootstrap.Instance;
        if (bootstrap == null) return;

        cultivation = bootstrap.Cultivation;
        meditation = bootstrap.Meditation;
        alchemy = bootstrap.AlchemyService;
        if (Inventory == null)
        {
            Inventory = bootstrap.PlayerInventory;
            if (Inventory == null)
                Inventory = FindFirstObjectByType<Inventory>(FindObjectsInactive.Include);
        }
        if (abilitySystem == null && bootstrap.Player != null)
            abilitySystem = bootstrap.Player.GetComponent<AbilitySystem>();
    }

    private void Subscribe()
    {
        if (cultivation != null && !subscribedCultivation)
        {
            cultivation.OnExperienceQiChanged -= HandleExperienceQiChanged;
            cultivation.OnExperienceQiChanged += HandleExperienceQiChanged;
            cultivation.OnBreakthroughSucceeded -= HandleBreakthroughSucceeded;
            cultivation.OnBreakthroughSucceeded += HandleBreakthroughSucceeded;
            subscribedCultivation = true;
            lastExperienceQi = cultivation.ExperienceQi;
            xpInitialized = true;
        }
        if (alchemy != null && !subscribedAlchemy)
        {
            alchemy.OnCrafted -= HandleCrafted;
            alchemy.OnCrafted += HandleCrafted;
            subscribedAlchemy = true;
        }
        if (abilitySystem != null && !subscribedAbility)
        {
            abilitySystem.OnAbilityActivated -= HandleAbilityActivated;
            abilitySystem.OnAbilityActivated += HandleAbilityActivated;
            subscribedAbility = true;
        }
        if (Inventory != null && !subscribedInventory)
        {
            Inventory.OnItemAdded -= HandleInventoryItemAdded;
            Inventory.OnItemAdded += HandleInventoryItemAdded;
            subscribedInventory = true;
        }
    }

    private void Unsubscribe()
    {
        if (cultivation != null && subscribedCultivation)
        {
            cultivation.OnExperienceQiChanged -= HandleExperienceQiChanged;
            cultivation.OnBreakthroughSucceeded -= HandleBreakthroughSucceeded;
            subscribedCultivation = false;
        }
        if (alchemy != null && subscribedAlchemy)
        {
            alchemy.OnCrafted -= HandleCrafted;
            subscribedAlchemy = false;
        }
        if (abilitySystem != null && subscribedAbility)
        {
            abilitySystem.OnAbilityActivated -= HandleAbilityActivated;
            subscribedAbility = false;
        }
        if (Inventory != null && subscribedInventory)
        {
            Inventory.OnItemAdded -= HandleInventoryItemAdded;
            subscribedInventory = false;
        }
    }

    private void Update()
    {
        if (!initialized) return;

        if ((!subscribedCultivation || !subscribedAlchemy || !subscribedAbility || !subscribedInventory) &&
            Time.unscaledTime >= nextReferenceRetryTime)
        {
            nextReferenceRetryTime = Time.unscaledTime + ReferenceRetryInterval;
            EnsureReferences();
            Subscribe();
            ApplyOmenMultipliers();
        }

        if (Time.unscaledTime >= nextDateCheck)
        {
            nextDateCheck = Time.unscaledTime + DateCheckInterval;
            RefreshNow();
        }

        if (meditation != null && meditation.IsMeditating)
        {
            float dt = Time.deltaTime;
            if (dt > 0f)
            {
                meditationAccumulator += dt;
                int whole = Mathf.FloorToInt(meditationAccumulator);
                if (whole > 0)
                {
                    meditationAccumulator -= whole;
                    int maskBefore = CompletedTaskMask();
                    if (State.RegisterMeditationSeconds(whole))
                        AfterProgressChanged(maskBefore);
                }
            }
        }

        if (dirty && RetentionSavePolicy.ShouldSaveProgress(Time.unscaledTime, nextSaveTime))
            SaveNow();
    }

    private void OnApplicationQuit() => SaveNow();
    private void OnApplicationPause(bool pauseStatus) { if (pauseStatus) SaveNow(); }
    private void OnApplicationFocus(bool hasFocus) { if (!hasFocus) SaveNow(); }

    private void OnDisable()
    {
        Unsubscribe();
        ResetExternalMultipliers();
    }

    private void OnDestroy()
    {
        if (Panel != null) Panel.Close();
        SaveNow();
        Unsubscribe();
        ResetExternalMultipliers();
        if (Instance == this) Instance = null;
    }

    public void OpenPanel()
    {
        if (Panel != null) Panel.Open();
    }

    public void ClosePanel()
    {
        if (Panel != null) Panel.Close();
    }

    private void BuildUi()
    {
        if (Panel != null) return;

        CultivationUIFactory.EnsureEventSystem();
        Canvas canvas = CultivationUIFactory.FindOrCreateCanvas();
        if (canvas == null) return;

        var panelGo = new GameObject("Retention Panel", typeof(RectTransform));
        Panel = panelGo.AddComponent<RetentionPanelUI>();
        Panel.Build(this, canvas.transform);

        var chipGo = new GameObject("Retention HUD Chip", typeof(RectTransform));
        HudChip = chipGo.AddComponent<RetentionHudChipUI>();
        HudChip.Build(this, canvas.transform);
    }

    private void InstallPauseMenuHook()
    {
        Transform pauseMenu = FindPauseMenuRoot();
        if (pauseMenu == null) return;

        RetentionPauseMenuHook hook = pauseMenu.GetComponent<RetentionPauseMenuHook>();
        if (hook == null) hook = pauseMenu.gameObject.AddComponent<RetentionPauseMenuHook>();
        hook.Install(this);
    }

    private static Transform FindPauseMenuRoot()
    {
        Scene scene = SceneManager.GetActiveScene();
        if (!scene.IsValid() || !scene.isLoaded) return null;

        GameObject[] roots = scene.GetRootGameObjects();
        for (int i = 0; i < roots.Length; i++)
        {
            Transform[] transforms = roots[i].GetComponentsInChildren<Transform>(true);
            for (int j = 0; j < transforms.Length; j++)
            {
                if (transforms[j].name == TutorialBootstrap.PauseMenuRootName) return transforms[j];
            }
        }
        return null;
    }

    private void ApplyOmenMultipliers()
    {
        int omenId = State != null && State.HasActiveOmen ? State.ActiveOmenId : -1;

        if (meditation != null)
        {
            meditation.ExternalXpMultiplier = RetentionOmens.XpMultiplier(omenId);
            meditation.ExternalDaoMultiplier = RetentionOmens.DaoMultiplier(omenId);
            meditation.ExternalComprehensionMultiplier = RetentionOmens.ComprehensionMultiplier(omenId);
        }
        if (alchemy != null)
            alchemy.ExternalSuccessBonus = RetentionOmens.AlchemyBonus(omenId);
    }

    private void ResetExternalMultipliers()
    {
        if (meditation != null)
        {
            meditation.ExternalXpMultiplier = 1f;
            meditation.ExternalDaoMultiplier = 1f;
            meditation.ExternalComprehensionMultiplier = 1f;
        }
        if (alchemy != null)
            alchemy.ExternalSuccessBonus = 0f;
    }

    private void HandleExperienceQiChanged(int current, int max)
    {
        if (State == null) return;
        if (!xpInitialized)
        {
            lastExperienceQi = current;
            xpInitialized = true;
            return;
        }

        int delta = current - lastExperienceQi;
        lastExperienceQi = current;
        if (delta <= 0) return;

        int maskBefore = CompletedTaskMask();
        if (State.RegisterXpDelta(delta))
            AfterProgressChanged(maskBefore);
    }

    private void HandleAbilityActivated(int slot, AbilityData ability)
    {
        if (State == null) return;
        int maskBefore = CompletedTaskMask();
        if (State.RegisterAbilityCast())
            AfterProgressChanged(maskBefore);
    }

    private void HandleBreakthroughSucceeded(CultivationRealm realm)
    {
        if (State == null) return;
        int maskBefore = CompletedTaskMask();
        if (State.RegisterBreakthrough())
            AfterProgressChanged(maskBefore);
    }

    private void HandleCrafted(AlchemyResult result)
    {
        if (State == null) return;
        int maskBefore = CompletedTaskMask();
        if (State.RegisterCraft())
            AfterProgressChanged(maskBefore);
    }

    /// <summary>Травы, которые засчитываются в «Дар земли».</summary>
    public static bool IsGatherItemId(string itemId)
    {
        return itemId == "res.herb.mortal" || itemId == "res.herb.spirit" || itemId == "res.herb.blood";
    }

    /// <summary>Материалы зверя, которые засчитываются в «След зверя».</summary>
    public static bool IsHuntItemId(string itemId)
    {
        return itemId == "res.meat.raw" || itemId == "res.pelt" || itemId == "res.core.beast";
    }

    private void HandleInventoryItemAdded(ItemData item, int count)
    {
        if (State == null || item == null || count <= 0) return;
        // Покупка трав в лавке тоже идёт через Inventory.AddItem и засчитывается в «Дар земли»:
        // 2×herb_mortal = 12 камней → 4 травы → награда 10, net −2 (невыгодно).
        if (IsGatherItemId(item.itemId))
        {
            int maskBefore = CompletedTaskMask();
            if (State.RegisterGather(count)) AfterProgressChanged(maskBefore);
        }
        else if (IsHuntItemId(item.itemId))
        {
            int maskBefore = CompletedTaskMask();
            if (State.RegisterHunt(count)) AfterProgressChanged(maskBefore);
        }
    }

    private int CompletedTaskMask()
    {
        if (State == null) return 0;
        int mask = 0;
        for (int i = 0; i < State.TaskCount; i++)
        {
            if (State.IsTaskComplete(i)) mask |= 1 << i;
        }
        return mask;
    }

    private static int CountBits(int mask)
    {
        int count = 0;
        while (mask != 0)
        {
            count += mask & 1;
            mask >>= 1;
        }
        return count;
    }

    private static void ShowToast(string text, float duration)
    {
        if (string.IsNullOrEmpty(text)) return;
        CultivationUIRoot uiRoot = CultivationUIRoot.Instance;
        if (uiRoot != null) uiRoot.ShowToast(text, duration);
    }

    private void AfterProgressChanged(int completedMaskBefore)
    {
        if (State != null)
        {
            int afterMask = CompletedTaskMask();
            int newlyCompleted = afterMask & ~completedMaskBefore;
            if (newlyCompleted != 0)
            {
                for (int i = 0; i < State.TaskCount; i++)
                {
                    if ((newlyCompleted & (1 << i)) == 0) continue;
                    ShowToast(RetentionPanelModel.FormatTaskCompletedToast(State, i), 5f);
                }
            }
            if (newlyCompleted != 0 && CountBits(afterMask) == State.TaskCount &&
                State.TaskCount > 0 && !State.DaySealClaimed)
                ShowToast(RetentionPanelModel.FormatAllTasksToast(State), 5f);
        }

        // Прогресс сохраняется с троттлингом не чаще 1 раза в секунду;
        // завершение задания тоже проходит через него (SaveNow сработает сразу,
        // если с прошлой записи прошла секунда).
        ScheduleSave();
        OnChanged?.Invoke();
    }

    private void ScheduleSave()
    {
        dirty = true;
        if (RetentionSavePolicy.ShouldSaveProgress(Time.unscaledTime, nextSaveTime))
            SaveNow();
    }

    public void SaveNow()
    {
        if (State == null) return;
        RetentionStore.Save(State.Data);
        dirty = false;
        nextSaveTime = Time.unscaledTime + RetentionSavePolicy.ProgressSaveIntervalSeconds;
    }

    /// <summary>Проверяет смену даты/недели; при изменении сохраняет и обновляет множители.</summary>
    public bool RefreshNow(string todayKey = null)
    {
        if (State == null) return false;

        string today = string.IsNullOrWhiteSpace(todayKey) ? RetentionState.TodayKey() : todayKey;
        string previousDay = State.DayKey;
        if (!State.Refresh(today)) return false;

        if (previousDay != State.DayKey)
        {
            meditationAccumulator = 0f;
            NotifyReturnSummaryIfNeeded();
        }
        ApplyOmenMultipliers();
        SaveNow();
        OnChanged?.Invoke();
        return true;
    }

    private void NotifyReturnSummaryIfNeeded()
    {
        if (State == null || !State.HasReturnSummary) return;
        if (State.DayKey == lastReturnToastDayKey) return;
        string text = RetentionPanelModel.FormatReturnSummary(State);
        if (string.IsNullOrEmpty(text)) return;
        lastReturnToastDayKey = State.DayKey;
        ShowToast(text, 10f);
    }

    /// <summary>Скрывает «Сводку странствий» до следующего дня и сразу сохраняет состояние.</summary>
    public bool DismissReturnSummary()
    {
        if (State == null || !State.DismissReturnSummary()) return false;
        SaveNow();
        OnChanged?.Invoke();
        return true;
    }

    // -------------------------------------------------------- Действия для UI

    public bool TryClaimTask(int taskIndex)
    {
        if (State == null || !State.TryClaimTask(taskIndex)) return false;
        AfterActionChanged();
        return true;
    }

    public bool TryClaimTask(string taskId)
    {
        if (State == null || !State.TryClaimTask(taskId)) return false;
        AfterActionChanged();
        return true;
    }

    public bool TryClaimAllReady()
    {
        if (State == null) return false;
        int gained = State.TryClaimAllReady();
        if (gained <= 0) return false;
        AfterActionChanged();
        return true;
    }

    public bool TryClaimSeal()
    {
        if (State == null || !State.TryClaimSeal()) return false;
        AfterActionChanged();
        return true;
    }

    public bool TryClaimWeekly(int index)
    {
        if (State == null || !State.TryClaimWeekly(index)) return false;
        AfterActionChanged();
        return true;
    }

    public bool TryClaimMilestone(string milestoneId)
    {
        LastActionReason = string.Empty;
        if (State == null || !RetentionMilestones.TryClaim(State, milestoneId))
        {
            LastActionReason = "Награда «Летописи» ещё недоступна";
            return false;
        }
        AfterActionChanged();
        return true;
    }

    public bool TryRerollOmen()
    {
        LastActionReason = string.Empty;
        if (State == null) return false;

        string reason;
        if (!State.TryRerollOmen(out reason))
        {
            LastActionReason = reason;
            return false;
        }

        AfterActionChanged();
        return true;
    }

    public bool TryBuy(string entryId, Inventory inventory = null)
    {
        LastActionReason = string.Empty;
        if (State == null)
        {
            LastActionReason = "Служба удержания не инициализирована";
            return false;
        }

        Inventory target = inventory != null ? inventory : Inventory;
        string reason;
        if (!State.TryBuy(entryId, target, out reason, ResolveShopItem))
        {
            LastActionReason = reason;
            return false;
        }

        AfterActionChanged();

        // Принудительно сохраняем инвентарь после покупки.
        AutoMapPersistenceBootstrap persistence = AutoMapPersistenceBootstrap.Instance;
        if (persistence != null && persistence.SaveSystem != null)
            persistence.SaveSystem.SaveInventory();

        return true;
    }

    public bool TryBuy(string entryId, out string reason, Inventory inventory = null)
    {
        bool result = TryBuy(entryId, inventory);
        reason = LastActionReason;
        return result;
    }

    private ItemData ResolveShopItem(RetentionShopEntryConfig entry)
    {
        if (entry == null) return null;
        if (entry.item != null) return entry.item;
        if (itemCatalog == null) itemCatalog = ItemCatalog.Load();
        return itemCatalog != null ? itemCatalog.FindById(entry.itemId) : null;
    }

    private void AfterActionChanged()
    {
        ApplyOmenMultipliers();
        SaveNow();
        OnChanged?.Invoke();
    }
}

/// <summary>
/// Чистое правило записи прогресса удержания: тик медитации/каст/варка пишутся
/// на диск не чаще раза в 5 секунд; награды, покупки, перековка и смена дня
/// сохраняются мгновенно через SaveNow().
/// </summary>
public static class RetentionSavePolicy
{
    public const float ProgressSaveIntervalSeconds = 5f;

    public static bool ShouldSaveProgress(float now, float nextAllowed)
    {
        return now >= nextAllowed;
    }
}
