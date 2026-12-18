using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Медитация: тик опыта Ци и очков Дао, ускоренный реген Ци, прерывание уроном.
/// На время медитации персонаж блокируется и принимает процедурную позу сидя.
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

    private const int JointHips = 0;
    private const int JointSpine = 1;
    private const int JointChest = 2;
    private const int JointNeck = 3;
    private const int JointHead = 4;
    private const int JointLeftUpperLeg = 5;
    private const int JointRightUpperLeg = 6;
    private const int JointLeftLowerLeg = 7;
    private const int JointRightLowerLeg = 8;
    private const int JointLeftUpperArm = 9;
    private const int JointRightUpperArm = 10;
    private const int JointLeftLowerArm = 11;
    private const int JointRightLowerArm = 12;
    private const int JointLeftHand = 13;
    private const int JointRightHand = 14;
    private const int PoseJointCount = 15;

    private const float PoseBlendInSpeed = 5.5f;
    private const float HipSeatDrop = 0.55f;

    private readonly List<MeditationZone> zones = new List<MeditationZone>();
    private readonly List<IMeditationInterrupter> interrupters = new List<IMeditationInterrupter>();

    private Coroutine tickRoutine;
    private GameObject meditationVfx;
    private float savedRegenPerSecond;
    private bool savedRegenerate;
    private float restoreAccumulator;
    private float comprehensionAccumulator;
    private float threatTimer;

    private PlayerController playerController;
    private Animator poseAnimator;
    private Transform[] poseJoints;
    private Quaternion[] poseBaseRotations;
    private Vector3[] poseBasePositions;
    private bool poseBonesResolved;
    private bool poseBaseCaptured;
    private float meditationPoseWeight;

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

        if (playerHealth != null)
        {
            playerHealth.OnDamaged += HandlePlayerDamaged;
            playerHealth.OnDied += HandlePlayerDied;
        }
    }

    private void OnDisable()
    {
        if (IsMeditating) ExitMeditation();

        SubscribeInterrupters(false);
        interrupters.Clear();

        if (playerHealth != null)
        {
            playerHealth.OnDamaged -= HandlePlayerDamaged;
            playerHealth.OnDied -= HandlePlayerDied;
        }
    }

    public void Initialize(CultivationSystem cultivationSystem, DaoSystem daoSystem, QiComponent qiComponent,
        float tick, int experiencePerTick, int daoPoints, float qiRestore, float comprehension)
    {
        cultivation = cultivationSystem;
        dao = daoSystem;
        qi = qiComponent;
        tickInterval = Mathf.Max(0.1f, tick);
        experienceQiPerTick = Mathf.Max(0, experiencePerTick);
        daoPointsPerTick = Mathf.Max(0, daoPoints);
        qiRestorePerSecond = Mathf.Max(0f, qiRestore);
        comprehensionPerMinute = Mathf.Max(0f, comprehension);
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

        if (qi == null || qiRestorePerSecond <= 0f) return;

        restoreAccumulator += qiRestorePerSecond * CurrentMultiplier * Time.deltaTime;
        int whole = Mathf.FloorToInt(restoreAccumulator);
        if (whole <= 0) return;

        restoreAccumulator -= whole;
        int restored = qi.Restore(whole);
        if (restored > 0) Session.AddQi(restored);
    }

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
        threatTimer = 0f;
        Session.Start(IsInSafeZone);

        if (playerController == null) playerController = GetComponent<PlayerController>();
        if (playerController != null) playerController.EnterMeditationState();
        ResolvePoseBones();
        meditationPoseWeight = 0f;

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
        RestorePoseBase();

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

        if (ManualStopAppliesPenalty(IsInSafeZone))
            Interrupt(MeditationInterruptionReason.Manual);
        else
            ExitMeditation();
    }

    internal static bool ManualStopAppliesPenalty(bool isInSafeZone)
    {
        return !isInSafeZone;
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

        bool wasSafe = Session.WasSafe;
        ExitMeditation();

        LastInterruption = new MeditationInterruptionResult();
        if (consequences != null)
        {
            consequences.Apply(reason, Session, wasSafe);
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
        if (IsMeditating) Interrupt(MeditationInterruptionReason.Manual);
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
        points = Mathf.RoundToInt(daoPointsPerTick * multiplier * externalDaoMultiplier);

        if (cultivation != null)
        {
            int before = cultivation.ExperienceQi;
            cultivation.AddExperienceQi(experience);
            Session.AddExperience(cultivation.ExperienceQi - before);
        }

        if (dao != null && dao.ActiveDao.HasValue)
        {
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
            meditationVfx = Instantiate(meditationVfxPrefab, transform);
            meditationVfx.transform.localPosition = Vector3.zero;
            PlayParticles(meditationVfx);
            return;
        }

        ParticleSystem motes = CultivationVfxFactory.CreateMeditationMotes(transform, ResolveDaoColor());
        meditationVfx = motes.gameObject;
        motes.Play();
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
        Destroy(meditationVfx);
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
        if (!IsMeditating) return;

        if (!poseBonesResolved) ResolvePoseBones();
        if (!poseBonesResolved) return;

        // На паузе (timeScale = 0) Animator не обновляет кости, поэтому берём
        // исходную позу из последнего живого кадра, иначе вращения накопятся.
        if (!poseBaseCaptured || Time.timeScale > 0f)
            CapturePoseBase();

        meditationPoseWeight = Mathf.MoveTowards(meditationPoseWeight, 1f,
            PoseBlendInSpeed * Time.unscaledDeltaTime);

        ApplyMeditationPose(meditationPoseWeight);
    }

    private void ResolvePoseBones()
    {
        if (poseBonesResolved) return;
        poseBonesResolved = true;

        if (poseAnimator == null) poseAnimator = GetComponentInChildren<Animator>();
        if (poseAnimator == null)
        {
            poseBonesResolved = false;
            return;
        }

        Transform root = poseAnimator.transform;
        poseJoints = new Transform[PoseJointCount];

        poseJoints[JointHips] = FindBone(poseAnimator, HumanBodyBones.Hips, root, "pelvis_joint");
        poseJoints[JointSpine] = FindBone(poseAnimator, HumanBodyBones.Spine, root, "waist_joint");
        poseJoints[JointChest] = FindBone(poseAnimator, HumanBodyBones.Chest, root, "chest_joint");
        poseJoints[JointNeck] = FindBone(poseAnimator, HumanBodyBones.Neck, root, "neck_joint");
        poseJoints[JointHead] = FindBone(poseAnimator, HumanBodyBones.Head, root, "head_joint");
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

        poseBaseRotations = new Quaternion[PoseJointCount];
        poseBasePositions = new Vector3[PoseJointCount];

        bool anyBone = false;
        for (int i = 0; i < poseJoints.Length; i++)
            if (poseJoints[i] != null) { anyBone = true; break; }

        poseBonesResolved = anyBone;
    }

    private static Transform FindBone(Animator animator, HumanBodyBones humanBone, Transform root, string fallbackName)
    {
        Transform bone = null;
        if (animator != null && animator.avatar != null && animator.avatar.isHuman)
        {
            try { bone = animator.GetBoneTransform(humanBone); }
            catch (Exception) { bone = null; }
        }

        if (bone != null) return bone;

        Transform[] all = root.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i] != null && all[i].name == fallbackName) return all[i];
        }

        return null;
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

    private void ApplyMeditationPose(float weight)
    {
        if (poseJoints == null || poseBaseRotations == null) return;

        weight = Mathf.Clamp01(weight);
        Vector3 right = transform.right;
        Vector3 up = transform.up;
        Vector3 forward = transform.forward;

        ApplyPoseJoint(JointHips, Compose(right, up, forward, 4f, 0f, 0f), weight, true);
        ApplyPoseJoint(JointSpine, Compose(right, up, forward, 6f, 0f, 0f), weight);
        ApplyPoseJoint(JointChest, Compose(right, up, forward, 4f, 0f, 0f), weight);
        ApplyPoseJoint(JointNeck, Compose(right, up, forward, 4f, 0f, 0f), weight);
        ApplyPoseJoint(JointHead, Compose(right, up, forward, 8f, 0f, 0f), weight);

        // Ноги: бёдра разведены в стороны и выведены вперёд, голени сходятся к центру.
        ApplyPoseJoint(JointLeftUpperLeg, Compose(right, up, forward, -68f, 0f, -55f), weight);
        ApplyPoseJoint(JointRightUpperLeg, Compose(right, up, forward, -68f, 0f, 55f), weight);
        ApplyPoseJoint(JointLeftLowerLeg, Compose(right, up, forward, 0f, 120f, 0f), weight);
        ApplyPoseJoint(JointRightLowerLeg, Compose(right, up, forward, 0f, -120f, 0f), weight);

        // Руки опущены вдоль коленей, предплечья выведены вперёд к бёдрам.
        ApplyPoseJoint(JointLeftUpperArm, Compose(right, up, forward, -18f, 0f, -22f), weight);
        ApplyPoseJoint(JointRightUpperArm, Compose(right, up, forward, -18f, 0f, 22f), weight);
        ApplyPoseJoint(JointLeftLowerArm, Compose(right, up, forward, -68f, 14f, 0f), weight);
        ApplyPoseJoint(JointRightLowerArm, Compose(right, up, forward, -68f, -14f, 0f), weight);
        ApplyPoseJoint(JointLeftHand, Compose(right, up, forward, -10f, 0f, 0f), weight);
        ApplyPoseJoint(JointRightHand, Compose(right, up, forward, -10f, 0f, 0f), weight);
    }

    private static Quaternion Compose(Vector3 right, Vector3 up, Vector3 forward,
        float pitch, float yaw, float roll)
    {
        return Quaternion.AngleAxis(yaw, up) *
               Quaternion.AngleAxis(pitch, right) *
               Quaternion.AngleAxis(roll, forward);
    }

    private void ApplyPoseJoint(int index, Quaternion worldDelta, float weight, bool lowerHips = false)
    {
        Transform bone = poseJoints[index];
        if (bone == null) return;

        Quaternion baseLocal = poseBaseRotations[index];
        Quaternion parentRotation = bone.parent != null ? bone.parent.rotation : Quaternion.identity;
        Quaternion desiredLocal = Quaternion.Inverse(parentRotation) * worldDelta * parentRotation * baseLocal;
        bone.localRotation = weight >= 0.9995f
            ? desiredLocal
            : Quaternion.Slerp(baseLocal, desiredLocal, weight);

        if (lowerHips && bone.parent != null)
        {
            Vector3 drop = Vector3.down * (HipSeatDrop * weight);
            bone.localPosition = poseBasePositions[index] + bone.parent.InverseTransformVector(drop);
        }
    }
}
