using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Автоподключение культивации: находит игрока в сцене, вешает компоненты,
/// грузит CultivationConfig, восстанавливает прогресс и собирает UI.
/// Чужие скрипты не модифицируются.
/// </summary>
[DefaultExecutionOrder(-90)]
[DisallowMultipleComponent]
public class CultivationBootstrap : MonoBehaviour
{
    private static CultivationBootstrap instance;

    public static CultivationBootstrap Instance => instance;

    /// <summary>(qiBonus, hpBonus, regenBonus) — владелец HP (Промт B) применяет бонусы реалма.</summary>
    public static event Action<int, int, float> PlayerRealmBonusesChanged;

    public CultivationConfig Config { get; private set; }
    public GameObject Player { get; private set; }
    public QiComponent Qi { get; private set; }
    public CultivationSystem Cultivation { get; private set; }
    public DaoSystem Dao { get; private set; }
    public MeditationController Meditation { get; private set; }
    public CultivationDebuffController Debuffs { get; private set; }
    public MeditationConsequenceService Consequences { get; private set; }
    public PlayerHealth Health { get; private set; }
    public AlchemySkill AlchemySkill { get; private set; }
    public AlchemyService AlchemyService { get; private set; }
    public PassiveSkillService Passives { get; private set; }
    public CultivationVfxBridge Vfx { get; private set; }
    public PlayerRespawnService Respawn { get; private set; }
    public BreakthroughSequence Breakthrough { get; private set; }
    public DaoAuraController Aura { get; private set; }
    public CultivationCastController Caster { get; private set; }
    public CultivationAbilityBridge Bridge { get; private set; }
    public CultivationUIRoot UI { get; private set; }
    public Inventory PlayerInventory { get; private set; }

    private const float PeriodicPersistSeconds = 20f;

    private float baseMaxQi;
    private float baseQiRegen;
    private Coroutine persistLoop;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void InitializeOnLoad()
    {
        SceneManager.sceneLoaded -= HandleSceneLoaded;
        SceneManager.sceneLoaded += HandleSceneLoaded;
        BootScene();
    }

    private static void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        BootScene();
    }

    private static void BootScene()
    {
        if (instance != null) return;

        var go = new GameObject("[Cultivation]");
        instance = go.AddComponent<CultivationBootstrap>();
    }

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }

        instance = this;
    }

    private void Start()
    {
        StartCoroutine(BootRoutine());
    }

    private void OnApplicationPause(bool pause)
    {
        if (pause) Persist();
    }

    private void OnApplicationQuit()
    {
        Persist();
    }

    private void OnApplicationFocus(bool hasFocus)
    {
        if (!hasFocus) Persist();
    }

    private void OnDestroy()
    {
        Persist();
        UnsubscribeStateCapture();

        if (Cultivation != null)
        {
            Cultivation.OnRealmBonusesChanged -= HandleRealmBonuses;
            Cultivation.OnBreakthroughSucceeded -= HandleBreakthroughSucceeded;
            Cultivation.OnBreakthroughFailed -= HandleBreakthroughFailed;
        }

        UnsubscribeTechniqueEvents();
        UnsubscribeDebuffEffects();

        if (instance == this) instance = null;
    }

    private IEnumerator BootRoutine()
    {
        // Ждём кадр, чтобы PlayerController и HUD успели инициализироваться.
        yield return null;

        Config = CultivationConfig.Load();
        if (Config == null || !Config.AutoBootstrap)
        {
            Destroy(gameObject);
            yield break;
        }

        Player = FindPlayer();

        // Игрок может появиться чуть позже — подождём до 5 секунд.
        for (int attempt = 0; attempt < 10 && Player == null; attempt++)
        {
            yield return new WaitForSecondsRealtime(0.5f);
            Player = FindPlayer();
        }

        if (Player == null)
        {
            Destroy(gameObject);
            yield break;
        }

        if (Player.GetComponent<CultivationSystem>() == null)
            WireNewComponents();
        else
            BindExistingComponents();

        BuildUI();
    }

    private void WireNewComponents()
    {
        Qi = AddOrGet<QiComponent>(Player);
        Cultivation = AddOrGet<CultivationSystem>(Player);
        Dao = AddOrGet<DaoSystem>(Player);
        AddOrGet<MeditationInterruptSource>(Player);
        Meditation = AddOrGet<MeditationController>(Player);
        Breakthrough = AddOrGet<BreakthroughSequence>(Player);
        Aura = AddOrGet<DaoAuraController>(Player);
        Health = AddOrGet<PlayerHealth>(Player);
        Health.Initialize(Cultivation);

        baseMaxQi = Config.MaxQi;
        Qi.Configure(Config.MaxQi, Config.QiRegenPerSecond, true);

        var realms = new List<CultivationRealm>(Config.Realms);
        var paths = new List<DaoPath>(Config.DaoPaths);
        var startingDaos = new List<DaoType>(Config.StartingUnlockedDaos);

        Cultivation.Initialize(realms, Config.StartRealmIndex, Config.StartStage,
            Config.BaseExperienceQi, Config.ExperienceGrowth, Config.BaseBreakthroughChance);
        Cultivation.ConfigureBreakthroughFailurePenalty(
            Config.BreakthroughFailureExperienceLoss, Config.BreakthroughFailureMaterialPenalty);
        Dao.Initialize(paths, Cultivation, Config.CanSwitchAnywhere, startingDaos,
            Config.PointsPerLevel, Config.StartingDaoLevel);
        Meditation.Initialize(Cultivation, Dao, Qi, Config.MeditationTickInterval, Config.MeditationXpPerTick,
            Config.MeditationDaoPointsPerTick, Config.MeditationQiRestorePerSecond, Config.MeditationComprehensionPerMinute);
        Breakthrough.Initialize(Cultivation, Config.BreakthroughDuration);
        WireMeditationRisk();
        WireAlchemy();

        Cultivation.OnRealmBonusesChanged += HandleRealmBonuses;
        HandleRealmBonuses(Cultivation.TotalQiBonus, Cultivation.TotalHpBonus, Cultivation.TotalRegenBonus);

        CultivationStateCache.LoadFromPrefs();

        // Стартовые очки Дао — только новому игроку (без сохранения); существующие сейвы
        // восстанавливаются через TryRestore и не получают добавку.
        GrantStartingDaoPoints();

        // Мост техник создаётся и инициализируется до TryRestore, иначе слоты 4–5
        // не восстанавливаются из сохранения (RestoreAssignments получает null).
        SetupTechniqueOutput();
        bool restored = CultivationStateCache.TryRestore(
            Cultivation, Dao, Qi, Debuffs, Health, AlchemySkill, Bridge);
        if (restored) Debug.Log("[Cultivation] Прогресс восстановлен.");

        WirePassives();
        RestoreTechniqueAssignments(restored);
        WireInventory();
        Aura.Initialize(Dao, Cultivation);
        WireVfx();
        WireRespawn();
        SubscribeStateCapture();

        Debug.Log("[Cultivation] Подключено: " + Cultivation.GetProgressLabel() +
                  ", Ци " + Qi.Current + "/" + Qi.Max +
                  (Bridge != null ? ", техники → AbilitySystem (хотбар 4–5)" : ", демо-каст (1–5)") +
                  ". Tab — панель, B — медитация.");
    }

    private void BindExistingComponents()
    {
        Cultivation = Player.GetComponent<CultivationSystem>();
        Qi = Player.GetComponent<QiComponent>();
        Dao = Player.GetComponent<DaoSystem>();
        Meditation = Player.GetComponent<MeditationController>();
        Breakthrough = Player.GetComponent<BreakthroughSequence>();
        Aura = Player.GetComponent<DaoAuraController>();
        Caster = Player.GetComponent<CultivationCastController>();
        Bridge = Player.GetComponent<CultivationAbilityBridge>();
        Health = Player.GetComponent<PlayerHealth>();

        if (Health != null) Health.Initialize(Cultivation);

        if (Qi != null) baseMaxQi = Qi.MaxQi;
        if (Qi != null) baseQiRegen = Qi.RegenPerSecond;
        if (Cultivation != null && Config != null)
            Cultivation.ConfigureBreakthroughFailurePenalty(
                Config.BreakthroughFailureExperienceLoss, Config.BreakthroughFailureMaterialPenalty);

        if (Cultivation != null)
        {
            Cultivation.OnRealmBonusesChanged -= HandleRealmBonuses;
            Cultivation.OnRealmBonusesChanged += HandleRealmBonuses;
        }

        WireMeditationRisk();
        WireAlchemy();

        CultivationStateCache.LoadFromPrefs();

        SetupTechniqueOutput();
        bool restored = false;
        if (Qi != null || Cultivation != null)
            restored = CultivationStateCache.TryRestore(
                Cultivation, Dao, Qi, Debuffs, Health, AlchemySkill, Bridge);

        WirePassives();
        RestoreTechniqueAssignments(restored);
        WireInventory();
        WireVfx();
        WireRespawn();
        SubscribeStateCapture();
    }

    /// <summary>
    /// Если на игроке есть AbilitySystem (Промт B) — техники уходят в его слоты 4–5.
    /// Иначе включается демо-каст с собственной панелью.
    /// </summary>
    private void SetupTechniqueOutput()
    {
        var abilitySystem = Player.GetComponent<AbilitySystem>();

        if (abilitySystem != null)
        {
            Bridge = AddOrGet<CultivationAbilityBridge>(Player);
            Bridge.Initialize(Dao, Qi, abilitySystem);
            return;
        }

        Caster = AddOrGet<CultivationCastController>(Player);
        Caster.Initialize(Dao, Qi, Cultivation, Meditation, Config.EnableDemoCasting, Config.DemoDealsDamage);
    }

    /// <summary>
    /// Первый запуск: одна активная техника, совместимая с текущим оружием,
    /// сразу попадает в слот 4 (с кулаками sword_1 не назначается).
    /// </summary>
    private void AutoRegisterStarterTechnique()
    {
        if (Bridge == null || Dao == null) return;
        if (Bridge.RegisteredCount > 0) return;

        TechniqueData starter = FindStarterTechnique(requireWeaponCompatibility: true);
        if (starter == null) return;

        // Стартовая техника может быть ещё не изучена (например, старый сейв без неё):
        // бесплатный стартовый узел изучаем сразу, чтобы назначение в слот прошло.
        if (!Dao.HasLearnedTechnique(starter) && string.IsNullOrEmpty(Dao.GetUnlockBlockReason(starter)))
            Dao.TryUnlockTechnique(starter);

        Bridge.AssignTechnique(starter, 3);
    }

    /// <summary>Чистое правило: стартовые очки Дао начисляются только при отсутствии сохранения.</summary>
    internal static bool ShouldGrantStartingDaoPoints(bool hasSavedState, int startingDaoPoints)
    {
        return !hasSavedState && startingDaoPoints > 0;
    }

    private void GrantStartingDaoPoints()
    {
        if (Config == null || Dao == null) return;
        if (!ShouldGrantStartingDaoPoints(CultivationStateCache.HasState, Config.StartingDaoPoints)) return;
        if (!Dao.ActiveDao.HasValue) return;
        Dao.AddPoints(Dao.ActiveDao.Value, Config.StartingDaoPoints);
    }

    /// <summary>
    /// Слоты 4–5 восстанавливаются в TryRestore после Dao.RestoreState. Если сохранённых
    /// назначений нет (старый сейв/новый игрок) и мост пуст — выдаём стартовую технику.
    /// Явные сохранённые слоты (даже пустые) автоназначением не перезаписываются.
    /// </summary>
    private void RestoreTechniqueAssignments(bool restoredFromSave)
    {
        if (Bridge == null) return;

        Bridge.OnTechniqueRegistered -= HandleTechniqueRegisteredPersist;
        Bridge.OnTechniqueRegistered += HandleTechniqueRegisteredPersist;

        bool hasSavedSlots = restoredFromSave && CultivationStateCache.HasSavedTechniqueSlots;
        if (!ShouldAutoAssignStarter(Bridge.RegisteredCount, restoredFromSave, hasSavedSlots)) return;

        AutoRegisterStarterTechnique();
        AutoAssignStarterTechnique();
    }

    /// <summary>Чистое правило автоназначения стартовой техники (покрыто тестами).</summary>
    internal static bool ShouldAutoAssignStarter(int registeredCount, bool restoredFromSave, bool hasSavedSlots)
    {
        if (registeredCount > 0) return false;
        if (restoredFromSave && hasSavedSlots) return false;
        return true;
    }

    private void HandleTechniqueRegisteredPersist(TechniqueData technique) => Persist();

    private void AutoAssignStarterTechnique()
    {
        if (Caster == null || Dao == null) return;
        if (Caster.GetSlot(0) != null) return;

        TechniqueData starter = FindStarterTechnique(requireWeaponCompatibility: false);
        if (starter != null) Caster.Assign(starter, 0);
    }

    /// <summary>Первая активная доступная техника; для боевого моста — под текущее оружие.</summary>
    private TechniqueData FindStarterTechnique(bool requireWeaponCompatibility)
    {
        if (Dao == null) return null;
        var available = Dao.GetAvailableTechniques();
        if (!requireWeaponCompatibility)
        {
            for (int i = 0; i < available.Count; i++)
            {
                TechniqueData technique = available[i];
                if (technique != null && technique.Kind == TechniqueKind.Active) return technique;
            }
            return null;
        }

        return CultivationAbilityBridge.SelectStarterTechnique(available, ResolveCurrentWeaponType());
    }

    private WeaponType ResolveCurrentWeaponType()
    {
        WeaponManager weaponManager = Player != null ? Player.GetComponent<WeaponManager>() : null;
        if (weaponManager == null) weaponManager = FindFirstObjectByType<WeaponManager>(FindObjectsInactive.Include);
        if (weaponManager != null && weaponManager.CurrentWeapon != null)
            return weaponManager.CurrentWeapon.type;
        return WeaponType.Fists;
    }

    private void HandleRealmBonuses(int qiBonus, int hpBonus, float regenBonus)
    {
        baseQiRegen = Config != null ? Config.QiRegenPerSecond + regenBonus : 0f;

        if (Qi != null)
            Qi.SetMaxQi(baseMaxQi + qiBonus, true);

        ApplyDebuffEffects();
        PlayerRealmBonusesChanged?.Invoke(qiBonus, hpBonus, regenBonus);
    }

    /// <summary>
    /// Создаёт контроллер дебафов и сервис последствий, раздаёт им конфиг риска
    /// и подписывает медитацию. Без PlayerHealth медитация работает, но без прерываний уроном.
    /// </summary>
    private void WireMeditationRisk()
    {
        if (Cultivation == null) return;

        Debuffs = AddOrGet<CultivationDebuffController>(Player);
        Debuffs.Initialize(Config != null ? Config.MeditationRisk : null, Cultivation, Qi);

        Consequences = AddOrGet<MeditationConsequenceService>(Player);
        Consequences.Initialize(Config != null ? Config.MeditationRisk : null, Debuffs, Cultivation);

        if (Meditation != null)
            Meditation.InitializeRisk(Config != null ? Config.MeditationRisk : null, Debuffs, Consequences, Health);

        SubscribeDebuffEffects();
        ApplyDebuffEffects();
    }

    /// <summary>Создаёт навык и сервис алхимии, раздаёт конфиг и рецепты.</summary>
    private void WireAlchemy()
    {
        if (Cultivation == null) return;

        AlchemySkill = AddOrGet<AlchemySkill>(Player);
        AlchemySkill.Initialize(Config != null ? Config.AlchemyConfig : null);

        AlchemyService = AddOrGet<AlchemyService>(Player);
        AlchemyService.Initialize(Config != null ? Config.AlchemyConfig : null, AlchemySkill, Cultivation, Dao);
    }

    /// <summary>Подключает пассивы школ к здоровью, Ци, урону и алхимии.</summary>
    private void WirePassives()
    {
        if (Cultivation == null) return;

        Passives = AddOrGet<PassiveSkillService>(Player);
        Passives.Initialize(Dao, Cultivation, Health, Qi, Player.GetComponent<AbilitySystem>(), AlchemyService);
    }

    /// <summary>Создаёт мост VFX и передаёт ему ауру из конфига, если она задана.</summary>
    private void WireVfx()
    {
        CultivationVfxConfig vfx = Config != null ? Config.VfxConfig : null;

        Vfx = AddOrGet<CultivationVfxBridge>(Player);
        Vfx.Initialize(vfx, Meditation, Breakthrough, Debuffs);

        // DaoAuraController умеет работать только с частицами, поэтому из префаба
        // ауры берётся первая ParticleSystem; без неё остаётся плейсхолдер контроллера.
        if (Aura != null && vfx != null && vfx.AuraPrefab != null)
        {
            ParticleSystem auraParticles = vfx.AuraPrefab.GetComponentInChildren<ParticleSystem>(true);
            if (auraParticles != null) Aura.SetAuraPrefab(auraParticles);
        }

        if (Meditation != null && vfx != null && vfx.MeditationLoopPrefab != null)
            Meditation.SetVfxPrefab(vfx.MeditationLoopPrefab);
    }

    /// <summary>
    /// Подключает смерть и респавн: здоровье, потеря опыта и возврат к алтарю.
    /// Точка возрождения — первый алтарь в сцене, иначе сам игрок.
    /// </summary>
    private void WireRespawn()
    {
        if (Health == null) return;

        Respawn = AddOrGet<PlayerRespawnService>(Player);

        Altar altar = FindFirstObjectByType<Altar>();
        Transform point = altar != null ? altar.transform : Player.transform;

        Respawn.Initialize(Health, Cultivation, Breakthrough, point, Player.transform);
    }

    private void SubscribeDebuffEffects()
    {
        if (Debuffs == null) return;

        Debuffs.OnDebuffApplied -= HandleDebuffEffectChanged;
        Debuffs.OnDebuffExpired -= HandleDebuffEffectChanged;
        Debuffs.OnSeverityChanged -= HandleSeverityChanged;

        Debuffs.OnDebuffApplied += HandleDebuffEffectChanged;
        Debuffs.OnDebuffExpired += HandleDebuffEffectChanged;
        Debuffs.OnSeverityChanged += HandleSeverityChanged;
    }

    private void UnsubscribeDebuffEffects()
    {
        if (Debuffs == null) return;

        Debuffs.OnDebuffApplied -= HandleDebuffEffectChanged;
        Debuffs.OnDebuffExpired -= HandleDebuffEffectChanged;
        Debuffs.OnSeverityChanged -= HandleSeverityChanged;
    }

    private void HandleDebuffEffectChanged(ActiveCultivationDebuff debuff) => ApplyDebuffEffects();
    private void HandleSeverityChanged(int severity) => ApplyDebuffEffects();

    /// <summary>Переносит множители дебафов на здоровье и регенерацию Ци.</summary>
    private void ApplyDebuffEffects()
    {
        if (Debuffs == null) return;

        if (Health != null)
        {
            Health.IncomingDamageMultiplier = Debuffs.IncomingDamageMultiplier;
            Health.MaxHealthMultiplier = Debuffs.MaxHealthMultiplier;
        }

        if (Qi != null)
            Qi.RegenPerSecond = baseQiRegen * Debuffs.QiRegenMultiplier;
    }

    /// <summary>Связка культивации с инвентарём: материалы прорыва и расходники.</summary>
    private void WireInventory()
    {
        if (Cultivation == null) return;

        if (PlayerInventory == null)
            PlayerInventory = FindFirstObjectByType<Inventory>(FindObjectsInactive.Include);

        Cultivation.HasBreakthroughMaterials = HasBreakthroughMaterials;
        Cultivation.OnBreakthroughSucceeded -= HandleBreakthroughSucceeded;
        Cultivation.OnBreakthroughSucceeded += HandleBreakthroughSucceeded;
        Cultivation.OnBreakthroughFailed -= HandleBreakthroughFailed;
        Cultivation.OnBreakthroughFailed += HandleBreakthroughFailed;

        if (PlayerInventory == null)
        {
            Debug.Log("[Cultivation] Inventory не найден — материалы прорыва и расходники отключены.");
            return;
        }

        var itemBridge = AddOrGet<CultivationItemBridge>(Player);
        itemBridge.Initialize(Qi, Cultivation, Dao, PlayerInventory, Health);
    }

    private bool HasBreakthroughMaterials()
    {
        if (Cultivation == null) return false;

        // Инвентаря в сцене нет — материалы не требуем: иначе прорыв невозможен в принципе.
        if (PlayerInventory == null) return true;

        CultivationRealm realm = Cultivation.CurrentRealm;
        if (realm == null) return false;

        var materials = realm.RequiredMaterials;
        if (materials == null || materials.Count == 0) return true;

        return PlayerInventory != null && PlayerInventory.HasAllItemsWithTags(materials);
    }

    private void HandleBreakthroughSucceeded(CultivationRealm realm)
    {
        if (PlayerInventory == null || realm == null) return;

        int removed = ApplySuccessMaterialCost(PlayerInventory, realm);
        if (removed > 0)
            Debug.Log("[Cultivation] Материалы прорыва списаны: " + removed);
    }

    private void HandleBreakthroughFailed(CultivationRealm realm)
    {
        if (PlayerInventory == null || realm == null) return;

        bool enabled = Config != null && Config.BreakthroughFailureMaterialPenalty;
        int removed = ApplyFailureMaterialPenaltyIfEnabled(PlayerInventory, realm, enabled);
        if (removed > 0)
            Debug.Log("[Cultivation] Провал прорыва: списано материалов: " + removed);
    }

    /// <summary>Списание материалов при провале только если включено в конфиге.</summary>
    internal static int ApplyFailureMaterialPenaltyIfEnabled(Inventory inventory, CultivationRealm realm, bool enabled)
    {
        if (!enabled) return 0;
        return ApplyFailureMaterialPenalty(inventory, realm);
    }

    /// <summary>Успех: по 1 материалу за каждый тег реалма (как и раньше).</summary>
    internal static int ApplySuccessMaterialCost(Inventory inventory, CultivationRealm realm)
    {
        if (inventory == null || realm == null) return 0;

        var materials = realm.RequiredMaterials;
        if (materials == null || materials.Count == 0) return 0;
        return inventory.RemoveItemsByTags(materials, 1);
    }

    /// <summary>Провал: по 1 материалу за тег, но только если материал реально есть.</summary>
    internal static int ApplyFailureMaterialPenalty(Inventory inventory, CultivationRealm realm)
    {
        if (inventory == null || realm == null) return 0;

        var materials = realm.RequiredMaterials;
        if (materials == null || materials.Count == 0) return 0;
        return inventory.RemoveItemsByTags(materials, 1);
    }

    private void BuildUI()
    {
        if (CultivationUIRoot.Instance != null) return;

        UI = CultivationUIRoot.Create(Qi, Cultivation, Dao, Meditation, Breakthrough, Config,
            Caster, GetAssignHandler(), FindUiManager(), Debuffs, AlchemyService, AlchemySkill,
            Config != null ? Config.AlchemyRecipes : null, Passives, Bridge);
        SubscribeTechniqueEvents();
    }

    private void SubscribeTechniqueEvents()
    {
        if (UI == null || UI.Techniques == null) return;
        UI.Techniques.OnTechniqueAssignRequested -= HandleTechniqueAssignRequested;
        UI.Techniques.OnTechniqueAssignRequested += HandleTechniqueAssignRequested;
    }

    private void UnsubscribeTechniqueEvents()
    {
        if (UI == null || UI.Techniques == null) return;
        UI.Techniques.OnTechniqueAssignRequested -= HandleTechniqueAssignRequested;
    }

    private void HandleTechniqueAssignRequested(TechniqueData technique)
    {
        if (Bridge != null)
            Bridge.AssignTechnique(technique);
        else if (Caster != null)
            Caster.Assign(technique);
    }

    private Action<TechniqueData> GetAssignHandler()
    {
        if (Bridge != null) return technique => Bridge.AssignTechnique(technique);
        if (Caster != null) return technique => Caster.Assign(technique);
        return null;
    }

    private static UiManager FindUiManager()
    {
        return UnityEngine.Object.FindFirstObjectByType<UiManager>();
    }

    private void Persist()
    {
        if (Cultivation == null) return;

        CultivationStateCache.Capture(Cultivation, Dao, Qi, Debuffs, Health, AlchemySkill, Bridge);
        if (Config != null && Config.PersistBetweenSessions)
            CultivationStateCache.SaveToPrefs();
    }

    private void SubscribeStateCapture()
    {
        if (Cultivation != null)
        {
            Cultivation.OnRealmChanged += HandleRealmChangedCapture;
            Cultivation.OnStageChanged += HandleStageChangedCapture;
            Cultivation.OnExperienceQiChanged += HandleExperienceChangedCapture;
            Cultivation.OnComprehensionChanged += HandleComprehensionChangedCapture;
        }

        if (Dao != null)
        {
            Dao.OnDaoLevelChanged += HandleDaoLevelChangedCapture;
            Dao.OnDaoPointsChanged += HandleDaoPointsChangedCapture;
            Dao.OnActiveDaoChanged += HandleActiveDaoChangedCapture;
            Dao.OnDaoUnlocked += HandleDaoUnlockedCapture;
            Dao.OnTechniqueLearned += HandleTechniqueLearnedCapture;
        }

        if (Qi != null)
            Qi.OnQiChanged += HandleQiChangedCapture;

        if (persistLoop == null && isActiveAndEnabled)
            persistLoop = StartCoroutine(PeriodicPersistLoop());
    }

    /// <summary>Периодическая запись прогресса: страхует от потери при краше/убийстве процесса.</summary>
    private IEnumerator PeriodicPersistLoop()
    {
        var wait = new WaitForSecondsRealtime(PeriodicPersistSeconds);
        while (true)
        {
            yield return wait;
            Persist();
        }
    }

    private void UnsubscribeStateCapture()
    {
        if (Cultivation != null)
        {
            Cultivation.OnRealmChanged -= HandleRealmChangedCapture;
            Cultivation.OnStageChanged -= HandleStageChangedCapture;
            Cultivation.OnExperienceQiChanged -= HandleExperienceChangedCapture;
            Cultivation.OnComprehensionChanged -= HandleComprehensionChangedCapture;
        }

        if (Dao != null)
        {
            Dao.OnDaoLevelChanged -= HandleDaoLevelChangedCapture;
            Dao.OnDaoPointsChanged -= HandleDaoPointsChangedCapture;
            Dao.OnActiveDaoChanged -= HandleActiveDaoChangedCapture;
            Dao.OnDaoUnlocked -= HandleDaoUnlockedCapture;
            Dao.OnTechniqueLearned -= HandleTechniqueLearnedCapture;
        }

        if (Qi != null)
            Qi.OnQiChanged -= HandleQiChangedCapture;
    }

    private void CaptureState()
    {
        CultivationStateCache.Capture(Cultivation, Dao, Qi, Debuffs, Health, AlchemySkill, Bridge);
    }

    private void HandleRealmChangedCapture(CultivationRealm realm) => CaptureState();
    private void HandleStageChangedCapture(CultivationRealm realm, int stage) => CaptureState();
    private void HandleExperienceChangedCapture(int current, int max) => CaptureState();
    private void HandleComprehensionChangedCapture(int value) => CaptureState();
    private void HandleDaoLevelChangedCapture(DaoType type, int level) => CaptureState();
    private void HandleDaoPointsChangedCapture(DaoType type, int points, int cost) => CaptureState();
    private void HandleActiveDaoChangedCapture(DaoType type) => CaptureState();
    private void HandleDaoUnlockedCapture(DaoType type) => CaptureState();
    private void HandleTechniqueLearnedCapture(TechniqueData technique) => CaptureState();
    private void HandleQiChangedCapture(int current, int max) => CaptureState();

    /// <summary>
    /// Возвращает компонент, добавляя его только при отсутствии.
    /// Тесты проверяют, что повторный вызов не создаёт дубликат.
    /// </summary>
    internal static T AddOrGet<T>(GameObject target) where T : Component
    {
        var component = target.GetComponent<T>();
        if (component == null)
            component = target.AddComponent<T>();
        return component;
    }

    private static GameObject FindPlayer()
    {
        var controller = UnityEngine.Object.FindFirstObjectByType<PlayerController>();
        if (controller != null) return controller.gameObject;

        try
        {
            return GameObject.FindWithTag("Player");
        }
        catch (UnityException)
        {
            return null;
        }
    }
}
