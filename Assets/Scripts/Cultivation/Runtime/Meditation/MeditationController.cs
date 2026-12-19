using System;
using System.Collections;
using System.Collections.Generic;
using DarkCrossroad.World;
using UnityEngine;

/// <summary>
/// Медитация: тик опыта Ци и очков Дао, ускоренный реген Ци, прерывание уроном.
/// На время медитации персонаж блокируется, принимает процедурную позу лотоса
/// (bone-local оси, дыхание, посадка на землю) и скрывает оружие.
/// </summary>
[DisallowMultipleComponent]
public class MeditationController : MonoBehaviour
{
    [Header("Ссылки")]
    [SerializeField] private CultivationSystem cultivation;
    [SerializeField] private DaoSystem dao;
    [SerializeField] private QiComponent qi;

    [Header("Тик медитации")]
    [SerializeField, Min(0.1f)] private float tickInterval = 1f;
    [SerializeField, Min(0)] private int experienceQiPerTick = 15;
    [SerializeField, Min(0)] private int daoPointsPerTick = 2;
    [SerializeField, Min(0f)] private float qiRestorePerSecond = 6f;
    [SerializeField, Min(0f)] private float comprehensionPerMinute = 1f;

    [Header("Прерывание")]
    [SerializeField] private bool interruptOnDamage = true;

    [Header("Риск и последствия")]
    [SerializeField] private MeditationRiskConfig riskConfig;
    [SerializeField] private CultivationDebuffController debuffs;
    [SerializeField] private MeditationConsequenceService consequences;
    [SerializeField] private PlayerHealth playerHealth;
    [Tooltip("Радиус поиска угрозы, если MeditationRiskConfig не назначен.")]
    [SerializeField, Min(0f)] private float threatRadiusFallback = 8f;
    [SerializeField, Min(0.1f)] private float eyeHeight = 1.7f;
    [Tooltip("Слои, перекрывающие обзор врагу. Пусто — линия видимости не проверяется.")]
    [SerializeField] private LayerMask obstacleMask = ~0;

    [Header("Анимация (необязательно)")]
    [Tooltip("Имя триггера Animator. Пусто = Animator не трогаем: состояния Meditate в проекте нет.")]
    [SerializeField] private string animatorTriggerName = "";

    [Header("VFX (опционально)")]
    [Tooltip("Префаб эффекта медитации. Пусто = процедурные частицы из CultivationVfxFactory.")]
    [SerializeField] private GameObject meditationVfxPrefab;

    [Header("Поза и оружие")]
    [Tooltip("Необязательно: если пусто, ищется на этом же объекте.")]
    [SerializeField] private WeaponManager weaponManager;
    [Tooltip("Посадка таза на землю: зазор от самой низкой кости до поверхности, м.")]
    [SerializeField, Min(0f)] private float hipGroundClearance = MeditationPoseMath.HipGroundClearance;

    internal const int JointHips = 0;
    internal const int JointSpine = 1;
    internal const int JointChest = 2;
    internal const int JointNeck = 3;
    internal const int JointHead = 4;
    internal const int JointLeftUpperLeg = 5;
    internal const int JointRightUpperLeg = 6;
    internal const int JointLeftLowerLeg = 7;
    internal const int JointRightLowerLeg = 8;
    internal const int JointLeftUpperArm = 9;
    internal const int JointRightUpperArm = 10;
    internal const int JointLeftLowerArm = 11;
    internal const int JointRightLowerArm = 12;
    internal const int JointLeftHand = 13;
    internal const int JointRightHand = 14;
    internal const int JointLeftFoot = 15;
    internal const int JointRightFoot = 16;
    internal const int JointLeftToes = 17;
    internal const int JointRightToes = 18;
    internal const int PoseJointCount = 19;

    private readonly List<MeditationZone> zones = new List<MeditationZone>();
    private readonly List<IMeditationInterrupter> interrupters = new List<IMeditationInterrupter>();

    private Coroutine tickRoutine;
    private GameObject meditationVfx;
    private float savedRegenPerSecond;
    private bool savedRegenerate;
    private float restoreAccumulator;
    private float comprehensionAccumulator;
    private float daoAccumulator;
    private float threatTimer;
    private bool cultivationSubscribed;

    private PlayerController playerController;
    private Animator poseAnimator;
    private Transform[] poseJoints;
    private Quaternion[] poseBaseRotations;
    private Vector3[] poseBasePositions;
    private Quaternion[] poseBaseWorldRotations;
    private Quaternion[] poseBaseParentWorldRotations;
    private Vector3[] poseBaseChildDirections;
    private Vector3[] poseBaseWorldPositions;
    private Quaternion[] poseTargetLocalRotations;
    private Quaternion[] poseTargetWorldRotations;
    private int[] poseParentJointIndices;
    private bool poseBonesResolved;
    private bool poseBaseCaptured;
    private float meditationPoseWeight;
    private bool weaponHiddenByMeditation;
    private Animator poseFrozenAnimator;
    private float poseSavedAnimatorSpeed = 1f;

    public event Action OnMeditationStarted;
    public event Action OnMeditationStopped;
    /// <summary>(получено опыта Ци, получено очков Дао, множитель зоны)</summary>
    public event Action<int, int, float> OnMeditationTick;
    public event Action OnMeditationInterrupted;

    public bool IsMeditating { get; private set; }
    public CultivationSystem Cultivation => cultivation;
    public DaoSystem Dao => dao;
    public QiComponent Qi => qi;
    public bool InterruptOnDamage { get => interruptOnDamage; set => interruptOnDamage = value; }
    /// <summary>Причина последнего отказа EnterMeditation (пусто — вход удался).</summary>
    public string LastBlockReason { get; private set; } = string.Empty;
    /// <summary>Итог последнего прерывания (стадия, потеря опыта, текст тоста).</summary>
    public MeditationInterruptionResult LastInterruption { get; private set; } = new MeditationInterruptionResult();
    public string LastInterruptionMessage => LastInterruption != null ? LastInterruption.Message : string.Empty;

    /// <summary>Снимок текущей медитации: сколько накоплено до прерывания.</summary>
    public MeditationSession Session { get; } = new MeditationSession();

    /// <summary>Игрок стоит в зоне медитации (алтарь/пещера).</summary>
    public bool IsInSafeZone => zones.Count > 0;

    public float CurrentMultiplier
    {
        get
        {
            float multiplier = 1f;
            for (int i = 0; i < zones.Count; i++)
            {
                if (zones[i] == null) continue;
                if (zones[i].BonusMultiplier > multiplier)
                    multiplier = zones[i].BonusMultiplier;
            }
            return multiplier;
        }
    }

    // Внешние множители (знамение дня/события): временные, не сохраняются в статы.
    private float externalXpMultiplier = 1f;
    private float externalDaoMultiplier = 1f;
    private float externalComprehensionMultiplier = 1f;

    public float ExternalXpMultiplier
    {
        get => externalXpMultiplier;
        set => externalXpMultiplier = Mathf.Max(0f, value);
    }

    public float ExternalDaoMultiplier
    {
        get => externalDaoMultiplier;
        set => externalDaoMultiplier = Mathf.Max(0f, value);
    }

    public float ExternalComprehensionMultiplier
    {
        get => externalComprehensionMultiplier;
        set => externalComprehensionMultiplier = Mathf.Max(0f, value);
    }

    public float ExperiencePerSecond => tickInterval <= 0f
        ? 0f
        : experienceQiPerTick / tickInterval * CurrentMultiplier * externalXpMultiplier;
    public float DaoPointsPerSecond => tickInterval <= 0f
        ? 0f
        : daoPointsPerTick / tickInterval * CurrentMultiplier * externalDaoMultiplier;
    public float QiRestorePerSecond => qiRestorePerSecond * CurrentMultiplier;
    public float ComprehensionPerMinuteEffective => comprehensionPerMinute * externalComprehensionMultiplier *
                                                     (cultivation != null ? cultivation.ComprehensionGainMultiplier : 1f);
    public float ComprehensionPerSecond => ComprehensionPerMinuteEffective / 60f;
    /// <summary>Дробная часть Прозрения к следующему +1 (0..1).</summary>
    public float ComprehensionAccumulator => Mathf.Clamp01(comprehensionAccumulator);

    private void OnEnable()
    {
        CollectInterrupters();
        SubscribeInterrupters(true);
        SubscribeCultivation(true);

        if (playerHealth != null)
        {
            playerHealth.OnDamaged += HandlePlayerDamaged;
            playerHealth.OnDied += HandlePlayerDied;
        }
    }

    private void OnDisable()
    {
        if (IsMeditating) ExitMeditation();
        if (meditationPoseWeight > 0f || poseBaseCaptured) RestorePoseBase();
        RestorePoseAnimator();
        if (weaponHiddenByMeditation) SetWeaponHidden(false);

        SubscribeInterrupters(false);
        interrupters.Clear();
        SubscribeCultivation(false);

        if (playerHealth != null)
        {
            playerHealth.OnDamaged -= HandlePlayerDamaged;
            playerHealth.OnDied -= HandlePlayerDied;
        }
    }

    private void OnDestroy()
    {
        SubscribeCultivation(false);
    }

    public void Initialize(CultivationSystem cultivationSystem, DaoSystem daoSystem, QiComponent qiComponent,
        float tick, int experiencePerTick, int daoPoints, float qiRestore, float comprehension)
    {
        if (cultivationSubscribed && cultivation != cultivationSystem)
        {
            cultivation.OnStageChanged -= HandleStageAdvanced;
            cultivationSubscribed = false;
        }
        cultivation = cultivationSystem;
        SubscribeCultivation(true);
        dao = daoSystem;
        qi = qiComponent;
        tickInterval = Mathf.Max(0.1f, tick);
        experienceQiPerTick = Mathf.Max(0, experiencePerTick);
        daoPointsPerTick = Mathf.Max(0, daoPoints);
        qiRestorePerSecond = Mathf.Max(0f, qiRestore);
        comprehensionPerMinute = Mathf.Max(0f, comprehension);
        daoAccumulator = 0f;
    }

    /// <summary>Префаб петли медитации из конфига VFX; пусто — процедурные частицы.</summary>
    public void SetVfxPrefab(GameObject prefab)
    {
        meditationVfxPrefab = prefab;
    }

    /// <summary>Подключает риск медитации, дебафы и здоровье из bootstrap.</summary>
    public void InitializeRisk(MeditationRiskConfig risk, CultivationDebuffController debuffController,
        MeditationConsequenceService consequenceService, PlayerHealth health)
    {
        riskConfig = risk;
        debuffs = debuffController;
        consequences = consequenceService;

        if (playerHealth == health) return;

        if (playerHealth != null)
        {
            playerHealth.OnDamaged -= HandlePlayerDamaged;
            playerHealth.OnDied -= HandlePlayerDied;
        }

        playerHealth = health;

        // Компонент мог быть уже включён — подписка из OnEnable не повторится.
        if (isActiveAndEnabled && playerHealth != null)
        {
            playerHealth.OnDamaged += HandlePlayerDamaged;
            playerHealth.OnDied += HandlePlayerDied;
        }
    }

    private void Update()
    {
        if (!IsMeditating) return;

        ScanForThreat();
        RestoreQi(Time.deltaTime);
    }

    private void RestoreQi(float deltaTime)
    {
        if (qi == null || qiRestorePerSecond <= 0f) return;

        restoreAccumulator += qiRestorePerSecond * CurrentMultiplier * Mathf.Max(0f, deltaTime);
        int whole = Mathf.FloorToInt(restoreAccumulator);
        if (whole <= 0) return;

        restoreAccumulator -= whole;
        int restored = qi.Restore(whole);
        if (restored > 0) Session.AddQi(restored);
    }

    internal void RestoreQiForTests(float deltaTime) => RestoreQi(deltaTime);

    public bool EnterMeditation()
    {
        return EnterMeditation(out _);
    }

    /// <summary>Вход в медитацию с причиной отказа (для тоста/подсказки UI).</summary>
    public bool EnterMeditation(out string reason)
    {
        reason = string.Empty;
        LastBlockReason = string.Empty;

        if (IsMeditating)
        {
            reason = "Медитация уже идёт";
            LastBlockReason = reason;
            return false;
        }

        if (cultivation == null)
        {
            reason = "Нет системы культивации — медитация невозможна";
            LastBlockReason = reason;
            Debug.LogWarning("[Meditation] Нет CultivationSystem — медитация невозможна.");
            return false;
        }

        if (playerHealth != null && playerHealth.IsDead)
        {
            reason = "Персонаж мёртв — медитация невозможна";
            LastBlockReason = reason;
            return false;
        }

        if (debuffs != null && debuffs.IsMeditationBlocked)
        {
            if (debuffs.MeditationBlockRemaining > 0f)
                reason = "Медитация недоступна ещё " + Mathf.CeilToInt(debuffs.MeditationBlockRemaining) +
                         " с (последствия срыва Ци)";
            else if (debuffs.QiRegenMultiplier <= 0f)
                reason = "Ци не восстанавливается — медитация невозможна";
            else
                reason = "Медитация заблокирована последствиями срыва Ци";

            LastBlockReason = reason;
            Debug.Log("[Meditation] " + reason);
            return false;
        }

        IsMeditating = true;
        restoreAccumulator = 0f;
        comprehensionAccumulator = 0f;
        daoAccumulator = 0f;
        threatTimer = 0f;
        Session.Start(IsInSafeZone);

        if (playerController == null) playerController = GetComponent<PlayerController>();
        if (playerController != null) playerController.EnterMeditationState();

        if (poseBaseCaptured) RestorePoseBase();
        ResolvePoseBones();
        meditationPoseWeight = 0f;
        if (poseBonesResolved)
        {
            CapturePoseBase();
            FreezePoseAnimator();
        }
        SetWeaponHidden(true);

        if (qi != null)
        {
            savedRegenPerSecond = qi.RegenPerSecond;
            savedRegenerate = qi.Regenerate;
            qi.Regenerate = false;
        }

        StartMeditationVfx();
        ApplyAnimatorTrigger(true);
        if (Application.isPlaying) tickRoutine = StartCoroutine(TickRoutine());
        OnMeditationStarted?.Invoke();
        return true;
    }

    /// <summary>Мягко завершить медитацию без последствий: смерть, прорыв, каст.</summary>
    public void ExitMeditation()
    {
        if (!IsMeditating) return;

        IsMeditating = false;
        daoAccumulator = 0f;
        if (tickRoutine != null)
        {
            StopCoroutine(tickRoutine);
            tickRoutine = null;
        }

        if (qi != null)
        {
            qi.RegenPerSecond = savedRegenPerSecond;
            qi.Regenerate = savedRegenerate;
        }

        if (playerController != null) playerController.ExitMeditationState();

        // Поза плавно возвращается в LateUpdate (weight → 0), оружие показываем сразу.
        SetWeaponHidden(false);
        if (!Application.isPlaying || !poseBaseCaptured)
        {
            RestorePoseBase();
            RestorePoseAnimator();
        }
        else
        {
            // Animator снова может писать кости: дальше его обновления перекроют
            // плавный возврат позы, как только вес дойдёт до нуля.
            RestorePoseAnimator();
        }

        StopMeditationVfx();
        ApplyAnimatorTrigger(false);
        OnMeditationStopped?.Invoke();
    }

    /// <summary>
    /// Единая ручная остановка медитации (клавиша B, кнопки UI):
    /// в безопасной зоне — мягкий выход, вне зоны — прерывание со штрафом.
    /// </summary>
    public void RequestManualStop()
    {
        if (!IsMeditating) return;

        if (ManualStopAppliesPenalty(IsInSafeZone || Session.WasSafe))
        {
            Interrupt(MeditationInterruptionReason.Manual);
            return;
        }

        ExitMeditation();
        LastInterruption = new MeditationInterruptionResult
        {
            Applied = false,
            Severity = 0,
            Message = SafeZoneManualStopMessage
        };
        OnMeditationInterrupted?.Invoke();
    }

    internal static bool ManualStopAppliesPenalty(bool isInSafeZone)
    {
        return !isInSafeZone;
    }

    internal const string SafeZoneManualStopMessage = "Медитация завершена — безопасная зона Алтаря, без штрафа";
    internal const string StageAdvanceStopMessage = "Ступень пройдена — медитация завершена без штрафа";

    private void SubscribeCultivation(bool subscribe)
    {
        if (cultivation == null) return;

        if (subscribe)
        {
            if (cultivationSubscribed) return;
            cultivation.OnStageChanged += HandleStageAdvanced;
            cultivationSubscribed = true;
        }
        else if (cultivationSubscribed)
        {
            cultivation.OnStageChanged -= HandleStageAdvanced;
            cultivationSubscribed = false;
        }
    }

    /// <summary>
    /// Переход на следующую ступень/реалм (прорыв или внешний хук) всегда завершает
    /// медитацию мягко: без потери опыта, дебафа и блока. Иначе запоздалый укус паука
    /// после перехода мог бы начислить «Срыв Ци» за уже завершённую медитацию.
    /// </summary>
    private void HandleStageAdvanced(CultivationRealm realm, int stage)
    {
        if (!IsMeditating) return;

        ExitMeditation();
        LastInterruption = new MeditationInterruptionResult
        {
            Applied = false,
            Severity = 0,
            Message = StageAdvanceStopMessage
        };
        Session.Reset();
        OnMeditationInterrupted?.Invoke();
    }

    /// <summary>Прервать медитацию по урону (совместимость со старым API).</summary>
    public void Interrupt()
    {
        Interrupt(MeditationInterruptionReason.Damage);
    }

    /// <summary>
    /// Прервать медитацию с последствиями. <see cref="MeditationInterruptionReason.Death"/>
    /// и мягкий выход через <see cref="ExitMeditation"/> последствий не дают.
    /// </summary>
    public void Interrupt(MeditationInterruptionReason reason)
    {
        if (!IsMeditating) return;
        if (reason == MeditationInterruptionReason.Death)
        {
            StopMeditationForDeath();
            return;
        }

        bool wasSafe = Session.WasSafe || IsInSafeZone;

        // В безопасной зоне Алтаря урон/угроза/ручная остановка — мягкий выход
        // с понятным тостом, без потери опыта, дебафа и блока медитации.
        if (wasSafe)
        {
            ExitMeditation();
            LastInterruption = new MeditationInterruptionResult
            {
                Applied = false,
                Severity = 0,
                Message = MeditationConsequenceService.SafeZoneMessage
            };
            Session.Reset();
            OnMeditationInterrupted?.Invoke();
            return;
        }

        ExitMeditation();

        LastInterruption = new MeditationInterruptionResult();
        if (consequences != null)
        {
            consequences.Apply(reason, Session, false);
            LastInterruption = consequences.LastResult ?? new MeditationInterruptionResult();
        }

        if (string.IsNullOrEmpty(LastInterruption.Message))
            LastInterruption.Message = "Медитация прервана.";

        Session.Reset();
        OnMeditationInterrupted?.Invoke();
    }

    /// <summary>Завершает медитацию перед смертью: без дебафа, смерть сама по себе штраф.</summary>
    public void StopMeditationForDeath()
    {
        if (!IsMeditating) return;

        ExitMeditation();
        Session.Reset();
    }

    /// <summary>Совместимый вход: то же, что <see cref="EnterMeditation"/>.</summary>
    public bool StartMeditation() => EnterMeditation();

    public void ToggleMeditation()
    {
        if (IsMeditating) RequestManualStop();
        else EnterMeditation();
    }

    private IEnumerator TickRoutine()
    {
        var wait = new WaitForSeconds(Mathf.Max(0.1f, tickInterval));

        while (IsMeditating)
        {
            yield return wait;
            if (!IsMeditating) yield break;

            ApplyTick(out int experience, out int points, out float multiplier);
            OnMeditationTick?.Invoke(experience, points, multiplier);
        }
    }

    /// <summary>Один тик медитации: опыт (клампится ступенью), очки Дао, Прозрение.</summary>
    private void ApplyTick(out int experience, out int points, out float multiplier)
    {
        multiplier = CurrentMultiplier;
        experience = Mathf.RoundToInt(experienceQiPerTick * multiplier * externalXpMultiplier);
        points = 0;

        if (cultivation != null)
        {
            int before = cultivation.ExperienceQi;
            cultivation.AddExperienceQi(experience);
            Session.AddExperience(cultivation.ExperienceQi - before);
        }

        if (dao != null && dao.ActiveDao.HasValue)
        {
            // Дробное накопление: омен ×1.2 даёт +20% за серию тиков, а не 0 при RoundToInt(2 × 1.2).
            float raw = daoPointsPerTick * multiplier * externalDaoMultiplier;
            daoAccumulator += raw;
            points = Mathf.FloorToInt(daoAccumulator + 0.0001f);
            daoAccumulator = Mathf.Max(0f, daoAccumulator - points);

            DaoType active = dao.ActiveDao.Value;
            int before = dao.GetPoints(active);
            dao.AddPoints(active, points);
            Session.AddDaoPoints(dao.GetPoints(active) - before);
        }

        if (cultivation != null && comprehensionPerMinute > 0f)
        {
            comprehensionAccumulator += comprehensionPerMinute * externalComprehensionMultiplier * (tickInterval / 60f);
            int comprehension = Mathf.FloorToInt(comprehensionAccumulator);
            if (comprehension > 0)
            {
                comprehensionAccumulator -= comprehension;
                int before = cultivation.Comprehension;
                cultivation.AddComprehension(comprehension);
                Session.AddComprehension(cultivation.Comprehension - before);
            }
        }
    }

    /// <summary>Тестовый вызов одного тика без ожидания корутины (EditMode).</summary>
    internal void ApplyTickForTests()
    {
        ApplyTick(out _, out _, out _);
    }

    /// <summary>Собирает входные данные для чистой модели прогресса медитации.</summary>
    internal MeditationProgressInput BuildProgressInput()
    {
        var input = new MeditationProgressInput();
        if (cultivation != null)
        {
            input.ExperienceQi = cultivation.ExperienceQi;
            input.ExperienceToNext = cultivation.ExperienceQiToNextStageInt;
            input.AtMaxStage = cultivation.IsAtMaxStage;
            input.CanBreakthrough = cultivation.CanAttemptBreakthrough(out _);
            input.Comprehension = cultivation.Comprehension;
        }

        if (dao != null && dao.ActiveDao.HasValue)
        {
            DaoType active = dao.ActiveDao.Value;
            input.HasActiveDao = true;
            input.DaoName = DaoProgressionModel.GetPathName(dao, active);
            input.DaoTotalPoints = dao.GetPoints(active);
            input.DaoFreePoints = dao.GetFreePoints(active);
            input.DaoLevel = dao.GetLevel(active);
            input.DaoIntoLevel = dao.GetPointsIntoLevel(active);
            input.DaoPointsPerLevel = dao.PointsPerLevel;
            input.DaoMaxLevel = dao.IsMaxLevel(active);
        }

        if (dao != null)
        {
            for (int i = 0; i < DaoTypeInfo.All.Length; i++)
            {
                DaoType type = DaoTypeInfo.All[i];
                if (dao.IsDaoUnlocked(type) && dao.GetFreePoints(type) > 0)
                {
                    input.AnyFreeDaoPoints = true;
                    break;
                }
            }
        }

        input.ComprehensionFraction = comprehensionAccumulator;
        input.XpPerSecond = ExperiencePerSecond;
        input.DaoPerSecond = DaoPointsPerSecond;
        input.QiPerSecond = QiRestorePerSecond;
        input.ComprehensionPerMinute = ComprehensionPerMinuteEffective;
        input.SessionExperience = Session.AccumulatedExperience;
        input.SessionDaoPoints = Session.AccumulatedDaoPoints;
        input.SessionComprehension = Session.AccumulatedComprehension;
        input.SessionQi = Session.AccumulatedQi;
        input.IsMeditating = IsMeditating;
        input.IsSafeZone = IsInSafeZone;
        input.Multiplier = CurrentMultiplier;
        return input;
    }

    /// <summary>Готовый снимок строк/шкал прогресса для оверлея и окна медитации.</summary>
    public MeditationProgressSnapshot GetProgressSnapshot()
    {
        return MeditationProgressModel.Build(BuildProgressInput());
    }

    private void StartMeditationVfx()
    {
        if (meditationVfx != null) return;

        if (meditationVfxPrefab != null)
        {
            if (IsMeditationVfxPrefabAllowed(meditationVfxPrefab))
            {
                GameObject instance = Instantiate(meditationVfxPrefab, transform);
                if (!IsMeditationVfxTooLarge(instance))
                {
                    meditationVfx = instance;
                    meditationVfx.transform.localPosition = Vector3.zero;
                    PlayParticles(meditationVfx);
                    return;
                }

                Debug.LogWarning("[Meditation] Префаб эффекта медитации слишком большой — заменён локальными частицами.");
                if (Application.isPlaying) Destroy(instance);
                else DestroyImmediate(instance);
            }
            else
            {
                Debug.LogWarning("[Meditation] Префаб эффекта медитации содержит MeshRenderer — заменён локальными частицами.");
            }
        }

        ParticleSystem motes = CultivationVfxFactory.CreateMeditationMotes(transform, ResolveDaoColor());
        meditationVfx = motes.gameObject;
        motes.Play();
    }

    /// <summary>Защита от тяжёлых/мешевых префабов (например, Green Area) в слоте эффекта медитации.</summary>
    public static bool IsMeditationVfxPrefabAllowed(GameObject prefab)
    {
        if (prefab == null) return false;
        if (prefab.GetComponentInChildren<MeshRenderer>(true) != null) return false;
        if (prefab.GetComponentInChildren<SkinnedMeshRenderer>(true) != null) return false;
        return prefab.GetComponentInChildren<ParticleSystem>(true) != null;
    }

    /// <summary>Габарит инстанса эффекта не должен превышать ~3 м (иначе он перекрывает экран/UI).</summary>
    public static bool IsMeditationVfxTooLarge(GameObject instance, float maxSize = 3f)
    {
        if (instance == null) return false;
        Renderer[] renderers = instance.GetComponentsInChildren<Renderer>(true);
        if (renderers.Length == 0) return false;

        Bounds bounds = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++)
        {
            if (renderers[i] != null) bounds.Encapsulate(renderers[i].bounds);
        }

        Vector3 size = bounds.size;
        float limit = Mathf.Max(0.1f, maxSize);
        return size.x > limit || size.y > limit || size.z > limit;
    }

    /// <summary>Запускает все частицы префаба: у мешевых эффектов их может не быть.</summary>
    private static void PlayParticles(GameObject root)
    {
        ParticleSystem[] systems = root.GetComponentsInChildren<ParticleSystem>(true);
        for (int i = 0; i < systems.Length; i++)
            systems[i].Play(true);
    }

    private void StopMeditationVfx()
    {
        if (meditationVfx == null) return;
        // В EditMode-тестах Destroy недоступен — используем DestroyImmediate.
        if (Application.isPlaying) Destroy(meditationVfx);
        else DestroyImmediate(meditationVfx);
        meditationVfx = null;
    }

    private Color ResolveDaoColor()
    {
        if (dao != null && dao.ActiveDao.HasValue)
        {
            var path = dao.GetDaoPath(dao.ActiveDao.Value);
            if (path != null) return path.Color;
            return DaoTypeInfo.GetColor(dao.ActiveDao.Value);
        }
        return DaoTypeInfo.GetColor(DaoType.Sword);
    }

    public void RegisterZone(MeditationZone zone)
    {
        if (zone == null || zones.Contains(zone)) return;
        zones.Add(zone);
    }

    public void UnregisterZone(MeditationZone zone)
    {
        if (zone == null) return;
        zones.Remove(zone);
    }

    private void CollectInterrupters()
    {
        interrupters.Clear();
        var behaviours = GetComponents<MonoBehaviour>();
        for (int i = 0; i < behaviours.Length; i++)
        {
            if (behaviours[i] is IMeditationInterrupter interrupter && !ReferenceEquals(behaviours[i], this))
                interrupters.Add(interrupter);
        }
    }

    private void SubscribeInterrupters(bool subscribe)
    {
        for (int i = 0; i < interrupters.Count; i++)
        {
            if (interrupters[i] == null) continue;
            if (subscribe) interrupters[i].OnInterrupted += HandleInterrupted;
            else interrupters[i].OnInterrupted -= HandleInterrupted;
        }
    }

    private void HandleInterrupted()
    {
        if (!interruptOnDamage) return;
        Interrupt(MeditationInterruptionReason.Damage);
    }

    private void HandlePlayerDamaged(DamageInfo info)
    {
        if (!interruptOnDamage) return;

        // Смертельный удар обрабатывает HandlePlayerDied: дебаф за смерть не нужен.
        if (playerHealth != null && playerHealth.Current <= 0) return;

        Interrupt(MeditationInterruptionReason.Damage);
    }

    private void HandlePlayerDied()
    {
        StopMeditationForDeath();
    }

    /// <summary>Раз в интервал ищет агрессивного врага рядом с линией видимости.</summary>
    private void ScanForThreat()
    {
        threatTimer -= Time.deltaTime;
        if (threatTimer > 0f) return;

        threatTimer = riskConfig != null ? riskConfig.ThreatScanInterval : 0.25f;

        float radius = riskConfig != null ? riskConfig.ThreatRadius : threatRadiusFallback;
        if (radius <= 0f) return;

        Collider[] hits = Physics.OverlapSphere(transform.position, radius, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < hits.Length; i++)
        {
            if (hits[i] == null) continue;

            // Боевой враг важнее старого: без него медитацию прерывал только legacy-EnemyAI.
            EnemyCombatAI combat = hits[i].GetComponentInParent<EnemyCombatAI>();
            if (combat != null)
            {
                if (combat.IsDead || combat.CurrentState == EnemyCombatAI.State.Idle) continue;
                if (!HasLineOfSight(combat.transform)) continue;

                Interrupt(MeditationInterruptionReason.Threat);
                return;
            }

#pragma warning disable CS0618
            EnemyAI enemy = hits[i].GetComponentInParent<EnemyAI>();
#pragma warning restore CS0618
            if (enemy == null || !enemy.IsAggroed) continue;
            if (!HasLineOfSight(enemy.transform)) continue;

            Interrupt(MeditationInterruptionReason.Threat);
            return;
        }
    }

    private bool HasLineOfSight(Transform target)
    {
        if (target == null) return false;
        if (obstacleMask.value == 0) return true;

        Vector3 eye = transform.position + Vector3.up * eyeHeight;
        Vector3 aim = target.position + Vector3.up * (eyeHeight * 0.5f);

        if (!Physics.Linecast(eye, aim, out RaycastHit hit, obstacleMask, QueryTriggerInteraction.Ignore))
            return true;

#pragma warning disable CS0618
        // Линия может задеть самого врага — это не препятствие.
        return hit.collider != null && hit.collider.GetComponentInParent<EnemyAI>() != null;
#pragma warning restore CS0618
    }

    private void ApplyAnimatorTrigger(bool entering)
    {
        if (string.IsNullOrEmpty(animatorTriggerName)) return;

        var animator = GetComponentInChildren<Animator>();
        if (animator == null) return;

        var parameters = animator.parameters;
        for (int i = 0; i < parameters.Length; i++)
        {
            if (parameters[i].name != animatorTriggerName) continue;
            if (parameters[i].type != AnimatorControllerParameterType.Trigger) continue;

            if (entering) animator.SetTrigger(animatorTriggerName);
            else animator.ResetTrigger(animatorTriggerName);
            return;
        }
    }

    // ------------------------------------------------------------------
    // Поза медитации
    // ------------------------------------------------------------------

    private void LateUpdate()
    {
        if (IsMeditating)
        {
            if (!poseBonesResolved) ResolvePoseBones();
            if (!poseBonesResolved) return;

            if (!poseBaseCaptured) CapturePoseBase();
            meditationPoseWeight = MeditationPoseMath.AdvanceWeight(meditationPoseWeight, 1f,
                Time.unscaledDeltaTime, MeditationPoseMath.BlendInSpeed);
            ApplyMeditationPose(meditationPoseWeight);
            return;
        }

        // Плавный выход из позы после ExitMeditation (вход/выход ~0.25–0.3 с).
        if (meditationPoseWeight > 0f || poseBaseCaptured)
        {
            if (!poseBonesResolved || poseBaseRotations == null)
            {
                RestorePoseBase();
                return;
            }

            meditationPoseWeight = MeditationPoseMath.AdvanceWeight(meditationPoseWeight, 0f,
                Time.unscaledDeltaTime, MeditationPoseMath.BlendOutSpeed);
            if (meditationPoseWeight <= 0.0001f)
            {
                RestorePoseBase();
                return;
            }
            ApplyMeditationPose(meditationPoseWeight);
        }
    }

    private void ResolvePoseBones()
    {
        if (poseBonesResolved) return;
        poseBonesResolved = true;

        if (poseAnimator == null) poseAnimator = GetComponentInChildren<Animator>();
        // Fallback по именам костей работает и без Animator (синтетический скелет в EditMode-тестах).
        Transform root = poseAnimator != null ? poseAnimator.transform : transform;
        poseJoints = new Transform[PoseJointCount];

        poseJoints[JointHips] = FindBone(poseAnimator, HumanBodyBones.Hips, root, "pelvis_joint", "Hips");
        poseJoints[JointSpine] = FindBone(poseAnimator, HumanBodyBones.Spine, root, "waist_joint", "Spine");
        poseJoints[JointChest] = FindBone(poseAnimator, HumanBodyBones.Chest, root, "chest_joint", "Spine1", "Spine1_M", "Chest");
        poseJoints[JointNeck] = FindBone(poseAnimator, HumanBodyBones.Neck, root, "neck_joint", "Neck");
        poseJoints[JointHead] = FindBone(poseAnimator, HumanBodyBones.Head, root, "head_joint", "Head");
        poseJoints[JointLeftUpperLeg] = FindBone(poseAnimator, HumanBodyBones.LeftUpperLeg, root, "L_thigh_joint");
        poseJoints[JointRightUpperLeg] = FindBone(poseAnimator, HumanBodyBones.RightUpperLeg, root, "R_thigh_joint");
        poseJoints[JointLeftLowerLeg] = FindBone(poseAnimator, HumanBodyBones.LeftLowerLeg, root, "L_knee_joint");
        poseJoints[JointRightLowerLeg] = FindBone(poseAnimator, HumanBodyBones.RightLowerLeg, root, "R_knee_joint");
        poseJoints[JointLeftUpperArm] = FindBone(poseAnimator, HumanBodyBones.LeftUpperArm, root, "L_shoulder_joint");
        poseJoints[JointRightUpperArm] = FindBone(poseAnimator, HumanBodyBones.RightUpperArm, root, "R_shoulder_joint");
        poseJoints[JointLeftLowerArm] = FindBone(poseAnimator, HumanBodyBones.LeftLowerArm, root, "L_elbow_joint");
        poseJoints[JointRightLowerArm] = FindBone(poseAnimator, HumanBodyBones.RightLowerArm, root, "R_elbow_joint");
        poseJoints[JointLeftHand] = FindBone(poseAnimator, HumanBodyBones.LeftHand, root, "L_wrist_joint");
        poseJoints[JointRightHand] = FindBone(poseAnimator, HumanBodyBones.RightHand, root, "R_wrist_joint");
        poseJoints[JointLeftFoot] = FindBone(poseAnimator, HumanBodyBones.LeftFoot, root, "L_ankle_joint");
        poseJoints[JointRightFoot] = FindBone(poseAnimator, HumanBodyBones.RightFoot, root, "R_ankle_joint");
        poseJoints[JointLeftToes] = FindBone(poseAnimator, HumanBodyBones.LeftToes, root, "L_toes_joint", "L_ball_joint");
        poseJoints[JointRightToes] = FindBone(poseAnimator, HumanBodyBones.RightToes, root, "R_toes_joint", "R_ball_joint");

        poseBaseRotations = new Quaternion[PoseJointCount];
        poseBasePositions = new Vector3[PoseJointCount];
        poseBaseWorldRotations = new Quaternion[PoseJointCount];
        poseBaseParentWorldRotations = new Quaternion[PoseJointCount];
        poseBaseChildDirections = new Vector3[PoseJointCount];
        poseBaseWorldPositions = new Vector3[PoseJointCount];
        poseTargetLocalRotations = new Quaternion[PoseJointCount];
        poseTargetWorldRotations = new Quaternion[PoseJointCount];
        poseParentJointIndices = new int[PoseJointCount];
        for (int i = 0; i < PoseJointCount; i++) poseParentJointIndices[i] = -1;

        for (int i = 0; i < PoseJointCount; i++)
        {
            Transform bone = poseJoints[i];
            if (bone == null || bone.parent == null) continue;
            for (int j = 0; j < PoseJointCount; j++)
            {
                if (j == i || poseJoints[j] == null) continue;
                if (poseJoints[j] == bone.parent)
                {
                    poseParentJointIndices[i] = j;
                    break;
                }
            }
        }

        bool anyBone = false;
        for (int i = 0; i < poseJoints.Length; i++)
            if (poseJoints[i] != null) { anyBone = true; break; }

        poseBonesResolved = anyBone;
    }

    private static Transform FindBone(Animator animator, HumanBodyBones humanBone, Transform root, params string[] fallbackNames)
    {
        Transform bone = null;
        if (animator != null && animator.avatar != null && animator.avatar.isHuman)
        {
            try { bone = animator.GetBoneTransform(humanBone); }
            catch (Exception) { bone = null; }
        }

        if (bone != null) return bone;
        if (root == null) return null;

        Transform[] all = root.GetComponentsInChildren<Transform>(true);
        for (int n = 0; n < fallbackNames.Length; n++)
        {
            string fallbackName = fallbackNames[n];
            if (string.IsNullOrEmpty(fallbackName)) continue;
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] != null && all[i].name == fallbackName) return all[i];
            }
        }

        return null;
    }

    private static int ChildJointIndex(int jointIndex)
    {
        switch (jointIndex)
        {
            case JointLeftUpperLeg: return JointLeftLowerLeg;
            case JointRightUpperLeg: return JointRightLowerLeg;
            case JointLeftLowerLeg: return JointLeftFoot;
            case JointRightLowerLeg: return JointRightFoot;
            case JointLeftFoot: return JointLeftToes;
            case JointRightFoot: return JointRightToes;
            case JointLeftUpperArm: return JointLeftLowerArm;
            case JointRightUpperArm: return JointRightLowerArm;
            case JointLeftLowerArm: return JointLeftHand;
            case JointRightLowerArm: return JointRightHand;
            default: return -1;
        }
    }

    private void CapturePoseBase()
    {
        if (!poseBonesResolved || poseJoints == null) return;

        for (int i = 0; i < poseJoints.Length; i++)
        {
            Transform bone = poseJoints[i];
            if (bone == null) continue;

            poseBaseRotations[i] = bone.localRotation;
            poseBasePositions[i] = bone.localPosition;
            poseBaseWorldRotations[i] = bone.rotation;
            poseBaseWorldPositions[i] = bone.position;
            poseBaseParentWorldRotations[i] = bone.parent != null ? bone.parent.rotation : Quaternion.identity;

            Vector3 childDirection = Vector3.zero;
            int childIndex = ChildJointIndex(i);
            if (childIndex >= 0 && poseJoints[childIndex] != null)
            {
                Vector3 delta = poseJoints[childIndex].position - bone.position;
                if (delta.sqrMagnitude > 0.0000001f) childDirection = delta.normalized;
            }
            if (childDirection.sqrMagnitude < 0.0000001f && (i == JointLeftFoot || i == JointRightFoot))
            {
                Vector3 forward = bone.rotation * Vector3.forward;
                if (forward.sqrMagnitude > 0.0000001f) childDirection = forward.normalized;
            }
            poseBaseChildDirections[i] = childDirection;
        }

        poseBaseCaptured = true;
    }

    private void RestorePoseBase()
    {
        if (poseBaseCaptured && poseJoints != null)
        {
            for (int i = 0; i < poseJoints.Length; i++)
            {
                Transform bone = poseJoints[i];
                if (bone == null) continue;

                bone.localRotation = poseBaseRotations[i];
                if (i == JointHips) bone.localPosition = poseBasePositions[i];
            }
        }

        poseBaseCaptured = false;
        meditationPoseWeight = 0f;
    }

    /// <summary>
    /// Детерминированная лотос-поза: целевые точки ног/рук в локальных осях
    /// персонажа, двухзвенная IK для коленей и локтей, посадка таза на
    /// ground + SeatHeight, дыхание корпуса, плавное смешивание 0..1.
    /// </summary>
    private void ApplyMeditationPose(float weight)
    {
        if (!poseBaseCaptured || poseJoints == null || poseBaseRotations == null) return;

        weight = Mathf.Clamp01(weight);
        float breath = MeditationPoseMath.ComputeBreathAngle(Time.unscaledTime);
        Vector3 right = Vector3.ProjectOnPlane(transform.right, Vector3.up);
        if (right.sqrMagnitude < 0.000001f) right = Vector3.right;
        right.Normalize();

        // 1) Корпус: вертикально, лёгкий наклон вперёд + дыхание.
        Quaternion hipsWorld = Quaternion.AngleAxis(MeditationPoseMath.HipLeanDegrees, right) *
                               poseBaseWorldRotations[JointHips];
        Quaternion spineWorld = Quaternion.AngleAxis(
            MeditationPoseMath.SpineLeanDegrees + breath * MeditationPoseMath.BreathSpineDegrees, right) *
            poseBaseWorldRotations[JointSpine];
        Quaternion chestWorld = Quaternion.AngleAxis(
            MeditationPoseMath.ChestLeanDegrees + breath * MeditationPoseMath.BreathChestDegrees, right) *
            poseBaseWorldRotations[JointChest];
        Quaternion neckWorld = Quaternion.AngleAxis(MeditationPoseMath.NeckLeanDegrees, right) *
                               poseBaseWorldRotations[JointNeck];
        Quaternion headWorld = Quaternion.AngleAxis(
            MeditationPoseMath.HeadLeanDegrees - breath * MeditationPoseMath.BreathHeadDegrees, right) *
            poseBaseWorldRotations[JointHead];

        SetWorldRotation(JointHips, hipsWorld, poseBaseParentWorldRotations[JointHips]);
        SetWorldRotation(JointSpine, spineWorld, hipsWorld);
        SetWorldRotation(JointChest, chestWorld, spineWorld);
        SetWorldRotation(JointNeck, neckWorld, chestWorld);
        SetWorldRotation(JointHead, headWorld, neckWorld);

        // 2) Посадка: применяем повороты корпуса и ставим таз на ground + SeatHeight,
        // затем читаем фактические позиции суставов для IK (с учётом наклона таза).
        for (int i = JointHips; i <= JointHead; i++)
        {
            Transform trunkBone = poseJoints[i];
            if (trunkBone != null) trunkBone.localRotation = poseTargetLocalRotations[i];
        }

        Transform hips = poseJoints[JointHips];
        Vector3 targetHipsLocal = poseBasePositions[JointHips];
        float groundY = ResolveGroundY();
        if (hips != null)
        {
            hips.localPosition = poseBasePositions[JointHips];
            float seatHeight = Mathf.Max(MeditationPoseMath.LotusSeatHeight,
                Mathf.Max(hipGroundClearance, MeditationPoseMath.HipMinHeightAboveGround));
            Vector3 shiftWorld = Vector3.up * (groundY + seatHeight - hips.position.y);
            targetHipsLocal += hips.parent != null
                ? hips.parent.InverseTransformVector(shiftWorld)
                : shiftWorld;
            hips.localPosition = targetHipsLocal;
        }

        Vector3 groundOrigin = new Vector3(transform.position.x, groundY, transform.position.z);
        Vector3 forward = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
        if (forward.sqrMagnitude < 0.000001f) forward = Vector3.forward;
        forward.Normalize();

        // 3) Ноги: колени разведены в стороны-вперёд, стопы скрещены перед тазом.
        ApplyLegIk(true, groundOrigin, right, forward);
        ApplyLegIk(false, groundOrigin, right, forward);

        // 4) Стопы: носки направлены к противоположному бедру/голени.
        Quaternion leftKneeWorld = poseTargetWorldRotations[JointLeftLowerLeg];
        Quaternion rightKneeWorld = poseTargetWorldRotations[JointRightLowerLeg];
        Vector3 leftFootDirection = DirectionInBasis(MeditationPoseMath.FootDirection(true), right, forward);
        Vector3 rightFootDirection = DirectionInBasis(MeditationPoseMath.FootDirection(false), right, forward);
        SetWorldRotation(JointLeftFoot, AimWorldRotationTowards(JointLeftFoot, leftFootDirection), leftKneeWorld);
        SetWorldRotation(JointRightFoot, AimWorldRotationTowards(JointRightFoot, rightFootDirection), rightKneeWorld);

        // 5) Руки: кисти около коленей (мудра), локти чуть согнуты и разведены.
        Quaternion chestDelta = chestWorld * Quaternion.Inverse(poseBaseWorldRotations[JointChest]);
        ApplyArmIk(true, groundOrigin, right, forward, chestDelta);
        ApplyArmIk(false, groundOrigin, right, forward, chestDelta);

        // 6) Кисти и пальцы наследуют локальный поворот родителя.
        for (int i = 0; i < PoseJointCount; i++)
        {
            if (IsExplicitPoseJoint(i)) continue;
            Quaternion parentWorld = ResolveInheritedParentWorld(i);
            poseTargetLocalRotations[i] = poseBaseRotations[i];
            poseTargetWorldRotations[i] = parentWorld * poseBaseRotations[i];
        }

        // 7) Плавное смешивание из сохранённой rest-позы в целевую (0..1).
        for (int i = 0; i < PoseJointCount; i++)
        {
            Transform bone = poseJoints[i];
            if (bone == null) continue;

            bone.localRotation = weight >= 0.9995f
                ? poseTargetLocalRotations[i]
                : Quaternion.Slerp(poseBaseRotations[i], poseTargetLocalRotations[i], weight);
        }

        if (hips != null)
            hips.localPosition = Vector3.LerpUnclamped(poseBasePositions[JointHips], targetHipsLocal, weight);
    }

    private static bool IsExplicitPoseJoint(int index)
    {
        return index <= JointRightLowerArm || index == JointLeftFoot || index == JointRightFoot;
    }

    private void SetWorldRotation(int jointIndex, Quaternion targetWorld, Quaternion parentWorld)
    {
        poseTargetWorldRotations[jointIndex] = targetWorld;
        poseTargetLocalRotations[jointIndex] = Quaternion.Inverse(parentWorld) * targetWorld;
    }

    private static Vector3 DirectionInBasis(Vector3 localDirection, Vector3 right, Vector3 forward)
    {
        Vector3 world = right * localDirection.x + Vector3.up * localDirection.y + forward * localDirection.z;
        return world.sqrMagnitude > 0.000001f ? world.normalized : forward;
    }

    private static Vector3 BasisPoint(Vector3 origin, Vector3 right, Vector3 forward, Vector3 offset)
    {
        return origin + right * offset.x + Vector3.up * offset.y + forward * offset.z;
    }

    private void ApplyLegIk(bool left, Vector3 groundOrigin, Vector3 right, Vector3 forward)
    {
        int thighIndex = left ? JointLeftUpperLeg : JointRightUpperLeg;
        int kneeIndex = left ? JointLeftLowerLeg : JointRightLowerLeg;
        int footIndex = left ? JointLeftFoot : JointRightFoot;

        Transform thighBone = poseJoints[thighIndex];
        Transform kneeBone = poseJoints[kneeIndex];
        if (thighBone == null || kneeBone == null)
        {
            poseTargetLocalRotations[thighIndex] = poseBaseRotations[thighIndex];
            poseTargetWorldRotations[thighIndex] = poseBaseWorldRotations[thighIndex];
            poseTargetLocalRotations[kneeIndex] = poseBaseRotations[kneeIndex];
            poseTargetWorldRotations[kneeIndex] = poseBaseWorldRotations[kneeIndex];
            return;
        }

        float thighLength = Vector3.Distance(poseBaseWorldPositions[kneeIndex], poseBaseWorldPositions[thighIndex]);
        float shinLength = Vector3.Distance(poseBaseWorldPositions[footIndex], poseBaseWorldPositions[kneeIndex]);
        if (thighLength < 0.01f) thighLength = 0.45f;
        if (shinLength < 0.01f) shinLength = 0.4f;

        Vector3 hipPosition = thighBone.position;
        Vector3 ankleRequested = BasisPoint(groundOrigin, right, forward, MeditationPoseMath.AnkleTargetOffset(left));
        Vector3 ankleTarget = MeditationPoseMath.ClampTwoBoneTarget(hipPosition, ankleRequested, thighLength, shinLength);
        Vector3 poleWorld = DirectionInBasis(MeditationPoseMath.KneePole(left), right, forward);
        Vector3 kneeTarget = MeditationPoseMath.SolveTwoBoneJoint(hipPosition, ankleTarget, poleWorld,
            thighLength, shinLength);

        Vector3 thighDirection = (kneeTarget - hipPosition).normalized;
        Vector3 shinDirection = (ankleTarget - kneeTarget).normalized;

        Quaternion thighWorld = AimWorldRotationTowards(thighIndex, thighDirection);
        Quaternion kneeWorld = AimWorldRotationTowards(kneeIndex, shinDirection);
        SetWorldRotation(thighIndex, thighWorld, poseTargetWorldRotations[JointHips]);
        SetWorldRotation(kneeIndex, kneeWorld, thighWorld);
    }

    private void ApplyArmIk(bool left, Vector3 groundOrigin, Vector3 right, Vector3 forward, Quaternion chestDelta)
    {
        int shoulderIndex = left ? JointLeftUpperArm : JointRightUpperArm;
        int elbowIndex = left ? JointLeftLowerArm : JointRightLowerArm;
        int handIndex = left ? JointLeftHand : JointRightHand;

        Transform shoulderBone = poseJoints[shoulderIndex];
        Transform elbowBone = poseJoints[elbowIndex];
        if (shoulderBone == null || elbowBone == null)
        {
            poseTargetLocalRotations[shoulderIndex] = poseBaseRotations[shoulderIndex];
            poseTargetWorldRotations[shoulderIndex] = poseBaseWorldRotations[shoulderIndex];
            poseTargetLocalRotations[elbowIndex] = poseBaseRotations[elbowIndex];
            poseTargetWorldRotations[elbowIndex] = poseBaseWorldRotations[elbowIndex];
            return;
        }

        float upperLength = Vector3.Distance(poseBaseWorldPositions[elbowIndex], poseBaseWorldPositions[shoulderIndex]);
        float lowerLength = Vector3.Distance(poseBaseWorldPositions[handIndex], poseBaseWorldPositions[elbowIndex]);
        if (upperLength < 0.01f) upperLength = 0.3f;
        if (lowerLength < 0.01f) lowerLength = 0.3f;

        Vector3 shoulderPosition = shoulderBone.position;
        Vector3 handRequested = BasisPoint(groundOrigin, right, forward, MeditationPoseMath.HandTargetOffset(left));
        Vector3 handTarget = MeditationPoseMath.ClampTwoBoneTarget(shoulderPosition, handRequested, upperLength, lowerLength);
        Vector3 poleWorld = DirectionInBasis(MeditationPoseMath.ElbowPole(left), right, forward);
        Vector3 elbowTarget = MeditationPoseMath.SolveTwoBoneJoint(shoulderPosition, handTarget, poleWorld,
            upperLength, lowerLength);

        Quaternion shoulderWorld = AimWorldRotationTowards(shoulderIndex, (elbowTarget - shoulderPosition).normalized);
        Quaternion elbowWorld = AimWorldRotationTowards(elbowIndex, (handTarget - elbowTarget).normalized);
        // Плечо — ребёнок ключицы, которая наследует поворот груди.
        Quaternion shoulderParentWorld = chestDelta * poseBaseParentWorldRotations[shoulderIndex];
        SetWorldRotation(shoulderIndex, shoulderWorld, shoulderParentWorld);
        SetWorldRotation(elbowIndex, elbowWorld, shoulderWorld);
    }

    private Quaternion ResolveInheritedParentWorld(int jointIndex)
    {
        int parentIndex = poseParentJointIndices != null ? poseParentJointIndices[jointIndex] : -1;
        if (parentIndex >= 0) return poseTargetWorldRotations[parentIndex];
        return poseBaseParentWorldRotations[jointIndex];
    }

    private Quaternion AimWorldRotationTowards(int jointIndex, Vector3 worldDirection)
    {
        Vector3 baseDirection = poseBaseChildDirections[jointIndex];
        if (baseDirection.sqrMagnitude < 0.0000001f || worldDirection.sqrMagnitude < 0.0000001f)
            return poseBaseWorldRotations[jointIndex];

        return Quaternion.FromToRotation(baseDirection, worldDirection.normalized) *
               poseBaseWorldRotations[jointIndex];
    }

    private void FreezePoseAnimator()
    {
        if (poseAnimator == null) poseAnimator = GetComponentInChildren<Animator>();
        if (poseAnimator == null) return;
        poseSavedAnimatorSpeed = poseAnimator.speed;
        poseFrozenAnimator = poseAnimator;
        poseFrozenAnimator.speed = 0f;
    }

    private void RestorePoseAnimator()
    {
        if (poseFrozenAnimator == null) return;
        if (poseFrozenAnimator != null) poseFrozenAnimator.speed = poseSavedAnimatorSpeed;
        poseFrozenAnimator = null;
    }

    private float ResolveGroundY()
    {
        Vector3 position = transform.position;
        WorldBootstrap world = WorldBootstrap.Active;
        if (world != null && world.HeightField != null)
            return world.HeightField.SampleHeight(position.x, position.z);

        RaycastHit[] hits = Physics.RaycastAll(position + Vector3.up * 0.75f, Vector3.down, 5f,
            ~0, QueryTriggerInteraction.Ignore);
        float groundY = position.y;
        float bestDistance = float.PositiveInfinity;
        for (int i = 0; i < hits.Length; i++)
        {
            Collider collider = hits[i].collider;
            if (collider == null || collider.transform.IsChildOf(transform)) continue;
            if (hits[i].distance < bestDistance)
            {
                bestDistance = hits[i].distance;
                groundY = hits[i].point.y;
            }
        }
        return groundY;
    }

    private void ResolveWeaponManager()
    {
        if (weaponManager == null) weaponManager = GetComponent<WeaponManager>();
        if (weaponManager == null) weaponManager = GetComponentInParent<WeaponManager>();
    }

    private void SetWeaponHidden(bool hidden)
    {
        ResolveWeaponManager();
        weaponHiddenByMeditation = hidden;
        if (weaponManager != null) weaponManager.SetWeaponVisualVisible(!hidden);
    }

    // Тестовые точки доступа (InternalsVisibleTo) для EditMode-проверок позы и веса.
    internal float PoseWeightForTests => meditationPoseWeight;
    internal bool PoseBonesResolvedForTests => poseBonesResolved;
    internal bool PoseBaseCapturedForTests => poseBaseCaptured;
    internal bool WeaponHiddenForTests => weaponHiddenByMeditation;

    internal void ResolveAndCapturePoseForTests()
    {
        poseBonesResolved = false;
        poseBaseCaptured = false;
        poseAnimator = null;
        ResolvePoseBones();
        if (poseBonesResolved) CapturePoseBase();
    }

    internal void ApplyPoseForTests(float weight)
    {
        if (!poseBaseCaptured) return;
        meditationPoseWeight = Mathf.Clamp01(weight);
        ApplyMeditationPose(meditationPoseWeight);
    }

    internal void AdvancePoseForTests(float target, float deltaTime)
    {
        if (!poseBaseCaptured) return;
        float speed = target > meditationPoseWeight
            ? MeditationPoseMath.BlendInSpeed
            : MeditationPoseMath.BlendOutSpeed;
        meditationPoseWeight = MeditationPoseMath.AdvanceWeight(meditationPoseWeight, target, deltaTime, speed);
        if (meditationPoseWeight <= 0.0001f) RestorePoseBase();
        else ApplyMeditationPose(meditationPoseWeight);
    }

    internal void RestorePoseForTests() => RestorePoseBase();
    internal Transform GetPoseJointForTests(int index) =>
        poseJoints != null && index >= 0 && index < poseJoints.Length ? poseJoints[index] : null;
    internal Quaternion GetBaseLocalRotationForTests(int index) =>
        poseBaseRotations != null ? poseBaseRotations[index] : Quaternion.identity;
}
