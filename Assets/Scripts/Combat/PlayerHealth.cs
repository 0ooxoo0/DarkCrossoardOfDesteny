using System;
using UnityEngine;

/// <summary>
/// Здоровье игрока: урон, реген, смерть и восстановление.
/// Не знает о контроллере игрока — только события, чтобы смерть и респавн
/// оставались снаружи и не ломали <c>PlayerController</c>.
/// </summary>
[DisallowMultipleComponent]
public class PlayerHealth : MonoBehaviour, IDamageable, IHealthProvider
{
    [Header("Базовые значения")]
    [SerializeField, Min(1f)] private float baseMaxHealth = 100f;
    [SerializeField, Min(0f)] private float regenPerSecond = 0.5f;
    [SerializeField, Min(0f)] private float regenDelayAfterDamage = 5f;

    [Header("Ссылки")]
    [Tooltip("Необязательно: если задан, к максимуму HP прибавляется бонус реалма.")]
    [SerializeField] private CultivationSystem cultivation;
    [Tooltip("Animator игрока. Должен иметь параметры Hit (Trigger) и IsDead (Bool).")]
    [SerializeField] private Animator animator;

    private float current;
    private float regenDelayRemaining;
    private float invulnerableRemaining;
    private bool dead;
    private bool initialized;

    // Щит техник Блок: поглощает урон до HP, не складывается, живёт ограниченное время.
    private float shield;
    private float shieldRemaining;

    /// <summary>Текущее здоровье, округлённое для UI.</summary>
    public int Current => Mathf.Clamp(Mathf.RoundToInt(current), 0, Max);

    /// <summary>Максимум здоровья с учётом реалма и множителей дебафов.</summary>
    public int Max
    {
        get
        {
            float realmBonus = cultivation != null ? cultivation.TotalHpBonus : 0f;
            float raw = (baseMaxHealth + realmBonus) * Mathf.Max(0.1f, MaxHealthMultiplier)
                        * Mathf.Max(0.1f, passiveMaxHealthMultiplier);
            return Mathf.Max(1, Mathf.FloorToInt(raw));
        }
    }

    /// <summary>Доля здоровья от 0 до 1 — для полосы HUD.</summary>
    public float Normalized => Max <= 0 ? 0f : Mathf.Clamp01(current / Max);

    /// <summary>Мёртв ли игрок. Сбрасывается только через <see cref="NotifyRespawned"/>.</summary>
    public bool IsDead => dead;

    /// <summary>Корень, по которому CombatHitbox отличает владельца от цели.</summary>
    public Transform DamageRoot => transform;

    /// <summary>Смерть уже произошла в этом кадре: респавн идёт отдельным шагом.</summary>
    public bool WillDie => dead;

    /// <summary>Игрок — своя команда: урон врагов проходит, урон своих техник нет.</summary>
    public CombatTeam Team => CombatTeam.Player;

    /// <summary>Множитель получаемого урона: дебафы и защита.</summary>
    public float IncomingDamageMultiplier { get; set; } = 1f;

    /// <summary>Множитель получаемого урона от пассивов (снижение урона).</summary>
    public float PassiveIncomingDamageMultiplier { get; set; } = 1f;

    /// <summary>Остаток щита в единицах урона. 0 — щита нет.</summary>
    public float ShieldRemaining => shield;

    /// <summary>Есть ли активный щит: UI и фидбек могут мигать рамкой.</summary>
    public bool HasShield => shield > 0.01f;

    /// <summary>Изменение щита: новое значение в единицах урона.</summary>
    public event Action<float> OnShieldChanged;

    private float maxHealthMultiplier = 1f;
    private float passiveMaxHealthMultiplier = 1f;

    /// <summary>Множитель максимума HP от пассивных скиллов.</summary>
    public float PassiveMaxHealthMultiplier
    {
        get => passiveMaxHealthMultiplier;
        set
        {
            passiveMaxHealthMultiplier = Mathf.Max(0.1f, value);
            RecalculateMaxHealth();
        }
    }

    /// <summary>Множитель максимума HP: дебафы и пассивные скиллы.</summary>
    public float MaxHealthMultiplier
    {
        get => maxHealthMultiplier;
        set
        {
            maxHealthMultiplier = Mathf.Max(0.1f, value);
            RecalculateMaxHealth();
        }
    }
    public event Action<int, int> OnHealthChanged;
    public event Action<DamageInfo> OnDamaged;
    public event Action OnDied;
    public event Action OnRespawned;

    private void Awake()
    {
        EnsureInitialized();
    }

    /// <summary>
    /// Идемпотентная инициализация здоровья. В EditMode Unity не вызывает <c>Awake</c>,
    /// поэтому состояние готовится явным вызовом — тем же путём, что и в игре.
    /// </summary>
    internal void EnsureInitialized()
    {
        if (initialized) return;
        initialized = true;

        if (animator == null) animator = GetComponent<Animator>();
        current = Max;
        RaiseHealthChanged();
    }

    private void OnEnable()
    {
        EnsureInitialized();

        if (cultivation != null)
            cultivation.OnRealmBonusesChanged += HandleRealmBonusesChanged;
    }

    private void OnDisable()
    {
        if (cultivation != null)
            cultivation.OnRealmBonusesChanged -= HandleRealmBonusesChanged;
    }

    /// <summary>
    /// Подключает систему культивации после создания компонента в рантайме:
    /// иначе бонус HP реалма не учитывался бы.
    /// </summary>
    public void Initialize(CultivationSystem system)
    {
        if (cultivation == system) return;

        if (cultivation != null)
            cultivation.OnRealmBonusesChanged -= HandleRealmBonusesChanged;

        cultivation = system;

        if (cultivation != null)
            cultivation.OnRealmBonusesChanged += HandleRealmBonusesChanged;

        RecalculateMaxHealth();
    }

    private void Update()
    {
        if (dead) return;

        if (invulnerableRemaining > 0f)
            invulnerableRemaining = Mathf.Max(0f, invulnerableRemaining - Time.deltaTime);

        TickShield();

        if (regenDelayRemaining > 0f)
        {
            regenDelayRemaining = Mathf.Max(0f, regenDelayRemaining - Time.deltaTime);
            return;
        }

        if (regenPerSecond <= 0f || current >= Max) return;

        current = Mathf.Min(Max, current + regenPerSecond * Time.deltaTime);
        RaiseHealthChanged();
    }

    /// <summary>
    /// Наносит урон. Неуязвимость и смерть игнорируют вызов.
    /// </summary>
    public void TakeDamage(DamageInfo info)
    {
        if (dead || invulnerableRemaining > 0f) return;

        float incoming = Mathf.Max(0f, info.Amount) * Mathf.Max(0f, IncomingDamageMultiplier)
                         * Mathf.Max(0f, PassiveIncomingDamageMultiplier);
        if (incoming <= 0f) return;

        // Щит съедает урон первым: HP, анимация удара и всплывашки видят остаток.
        if (shield > 0f)
        {
            float absorbed = Mathf.Min(shield, incoming);
            shield -= absorbed;
            incoming -= absorbed;
            if (shield <= 0.0001f) shield = 0f;
            OnShieldChanged?.Invoke(shield);

            if (incoming <= 0f)
            {
                regenDelayRemaining = regenDelayAfterDamage;
                return;
            }
        }

        current = Mathf.Max(0f, current - incoming);
        regenDelayRemaining = regenDelayAfterDamage;

        var applied = new DamageInfo(incoming, info.Source, info.HitPoint, info.IsCritical);
        OnDamaged?.Invoke(applied);
        RaiseHealthChanged();

        if (animator != null && current > 0f)
            animator.SetTrigger("Hit");

        if (current <= 0f)
            Die();
    }

    /// <summary>Лечит живого игрока. Мёртвого не воскрешает.</summary>
    public void Heal(int amount)
    {
        if (dead || amount <= 0) return;

        current = Mathf.Min(Max, current + amount);
        RaiseHealthChanged();
    }

    /// <summary>
    /// Восстанавливает долю максимума. Меняет HP даже у мёртвого,
    /// но флаг смерти снимает только <see cref="NotifyRespawned"/>.
    /// </summary>
    public void RestorePercent(float percent)
    {
        float clamped = Mathf.Clamp01(percent);
        current = Mathf.Max(0f, Max * clamped);
        RaiseHealthChanged();
    }

    /// <summary>Включает неуязвимость на указанное время.</summary>
    public void SetInvulnerable(float seconds)
    {
        invulnerableRemaining = Mathf.Max(invulnerableRemaining, seconds);
    }

    /// <summary>
    /// Идёт ли неуязвимость прямо сейчас. Нужна фидбеку, чтобы мигать модель
    /// и в i-frames кувырка, и после респавна — без отдельного события.
    /// </summary>
    public bool IsInvulnerable => invulnerableRemaining > 0f;

    /// <summary>
    /// Ставит щит техники Блок. Повторный каст заменяет щит, а не складывается;
    /// потолок — 35% максимума HP (сильная техника не может закрыть весь бар).
    /// </summary>
    public void ApplyShield(float amount, float seconds)
    {
        if (dead) return;

        float cap = 0.35f * Max;
        shield = Mathf.Clamp(amount, 0f, cap);
        shieldRemaining = Mathf.Max(0.1f, seconds);
        OnShieldChanged?.Invoke(shield);
    }

    private void TickShield()
    {
        if (shield <= 0f) return;

        shieldRemaining -= Time.deltaTime;
        if (shieldRemaining > 0f) return;

        shield = 0f;
        shieldRemaining = 0f;
        OnShieldChanged?.Invoke(0f);
    }

    private void ClearShield()
    {
        if (shield <= 0f) return;

        shield = 0f;
        shieldRemaining = 0f;
        OnShieldChanged?.Invoke(0f);
    }

    /// <summary>Пересчитывает максимум после смены множителя и клампит текущее HP.</summary>
    public void RecalculateMaxHealth()
    {
        current = Mathf.Clamp(current, 0f, Max);
        RaiseHealthChanged();
    }

    /// <summary>Завершает респавн: снимает флаг смерти и сообщает подписчикам.</summary>
    public void NotifyRespawned()
    {
        dead = false;
        if (current <= 0f)
            current = 1f;

        if (animator != null)
        {
            animator.SetBool("IsDead", false);
            animator.ResetTrigger("Hit");
        }

        RaiseHealthChanged();
        OnRespawned?.Invoke();
    }

    private void Die()
    {
        if (dead) return;

        dead = true;
        current = 0f;
        ClearShield();
        if (animator != null) animator.SetBool("IsDead", true);
        RaiseHealthChanged();
        OnDied?.Invoke();
    }

    private void HandleRealmBonusesChanged(int qiBonus, int hpBonus, float regenBonus)
    {
        RecalculateMaxHealth();
    }

    private void RaiseHealthChanged()
    {
        OnHealthChanged?.Invoke(Current, Max);
    }
}
