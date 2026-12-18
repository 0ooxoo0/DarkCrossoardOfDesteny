using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Пять слотов способностей: ввод 1-5, кулдауны, melee через штатную атаку
/// оружия и магия через временную trigger-зону с тегом DammageObject.
/// </summary>
public class AbilitySystem : MonoBehaviour
{
    public const int SlotCount = 5;

    public event Action OnAbilitiesChanged;
    public event Action<int, AbilityData> OnAbilityActivated;
    /// <summary>(слот, способность, причина) — способность не запущена из-за Ци/Дао/реалма/оружия.</summary>
    public event Action<int, AbilityData, string> OnAbilityActivationBlocked;

    [SerializeField] private WeaponManager weaponManager;
    [SerializeField] private PlayerController playerController;
    [SerializeField] private List<AbilityData> globalAbilities = new List<AbilityData>();

    [Header("Cultivation")]
    [SerializeField] private QiComponent qi;
    [SerializeField] private DaoSystem dao;
    [SerializeField] private CultivationSystem cultivation;

    [Header("Прицел")]
    [Tooltip("Слои, по которым ищется точка прицела. Trigger-коллайдеры игнорируются всегда.")]
    [SerializeField] private LayerMask aimMask = ~0;
    [Tooltip("Высота точки вылета над корнем персонажа.")]
    [SerializeField, Min(0f)] private float aimHeight = 1.2f;
    [Tooltip("Боевые звуки каста. Пусто — ищется на игроке.")]
    [SerializeField] private CombatAudio combatAudio;

    private float damageMultiplier = 1f;

    /// <summary>
    /// Единственный множитель урона способностей. Пассивные скиллы пишут сюда,
    /// потребители урона умножают силу на это значение.
    /// </summary>
    public float DamageMultiplier
    {
        get => damageMultiplier;
        set => damageMultiplier = Mathf.Max(0f, value);
    }

    /// <summary>
    /// Пока MagicAimController держит режим прицела, прямые нажатия 1–5 не должны
    /// кастовать второй раз: выбор слота и ЛКМ обрабатывает контроллер прицела.
    /// </summary>
    public bool InputSuppressed { get; set; }

    /// <summary>Слои, по которым ищется точка прицела. Нужны превью и снарядам.</summary>
    public LayerMask AimMask => aimMask;

    /// <summary>Высота точки вылета над корнем персонажа.</summary>
    public float AimHeight => aimHeight;

    private readonly List<AbilityData> techniqueAbilities = new List<AbilityData>();

    private static readonly Key[] SlotKeys =
    {
        Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4, Key.Digit5
    };

    private readonly AbilityData[] abilities = new AbilityData[SlotCount];
    private readonly float[] cooldownEnd = new float[SlotCount];
    private readonly List<AbilityData> weaponAbilities = new List<AbilityData>();

    private UiManager uiManager;
    private PlayerHealth playerHealth;
    private Coroutine activeAbility;
    private Coroutine auraQiRegen;
    private SpellHandAnchor handAnchor;
    private SpellHandVfx handVfx;
    private SpellCastAnimator castAnimator;
    private GameObject selfVfxInstance;

    // Окно генерации Ци от Impact: подписываемся на CombatEvents, пока зона урона жива.
    private Transform impactQiOwner;
    private AbilityData impactQiAbility;
    private float impactQiUntil;
    private int impactQiPerVictim;
    private int impactQiCap;
    private int impactQiGranted;
    private readonly HashSet<int> impactQiVictims = new HashSet<int>();
    private float qiRegenCarry;
    private static readonly Collider[] AuraPresenceBuffer = new Collider[16];

    private void OnEnable()
    {
        CombatEvents.Impact += HandleCombatImpact;
    }

    private void OnDisable()
    {
        CombatEvents.Impact -= HandleCombatImpact;
        StopAuraQiRegen();
        DestroySelfVfx();
    }

    private void Awake()
    {
        if (weaponManager == null) weaponManager = GetComponent<WeaponManager>();
        if (playerController == null) playerController = GetComponent<PlayerController>();
        EnsureCultivationRefs();
        EnsureAimController();
        EnsureSpellSystems();
        uiManager = FindFirstObjectByType<UiManager>();
        RebuildSlots();
    }

    /// <summary>Прицел магии живёт рядом с системой способностей и создаётся сам.</summary>
    private void EnsureAimController()
    {
        if (GetComponent<MagicAimController>() != null) return;
        gameObject.AddComponent<MagicAimController>();
    }

    /// <summary>Якорь руки и огонь в руке создаются лениво на игроке (в т.ч. в тестах без Awake).</summary>
    private void EnsureSpellSystems()
    {
        if (handAnchor == null) handAnchor = GetComponent<SpellHandAnchor>();
        if (handAnchor == null) handAnchor = gameObject.AddComponent<SpellHandAnchor>();

        if (handVfx == null) handVfx = GetComponent<SpellHandVfx>();
        if (handVfx == null) handVfx = gameObject.AddComponent<SpellHandVfx>();

        if (castAnimator == null) castAnimator = GetComponent<SpellCastAnimator>();
        if (castAnimator == null) castAnimator = gameObject.AddComponent<SpellCastAnimator>();
    }

    private void Update()
    {
        UpdateSelfVfxState();

        InputRemapManager remap = InputRemapManager.Instance;
        if (remap == null && Keyboard.current == null) return;
        if (Time.timeScale <= 0f) return;
        if (uiManager != null && uiManager.IsOpen) return;
        // Панель культивации/техник перекрывает ввод 1–5.
        if (CultivationUIRoot.Instance != null && CultivationUIRoot.Instance.IsInputBlocked) return;
        if (playerController != null && playerController.IsMeditationLocked) return;
        // Режим прицеливания сам обрабатывает выбор слота и каст.
        if (InputSuppressed) return;

        for (int i = 0; i < SlotCount; i++)
        {
            bool pressed = remap != null
                ? remap.GetKeyDown(InputActionIds.Ability(i))
                : Keyboard.current[SlotKeys[i]].wasPressedThisFrame;
            if (pressed) TryActivate(i);
        }
    }

    public void SetAbilities(List<AbilityData> list)
    {
        weaponAbilities.Clear();
        if (list != null) weaponAbilities.AddRange(list);
        RebuildSlots();
    }

    public void SetGlobalAbilities(List<AbilityData> list)
    {
        globalAbilities.Clear();
        if (list != null) globalAbilities.AddRange(list);
        RebuildSlots();
    }

    /// <summary>Техники Дао. Хранятся отдельно, чтобы не затирать globalAbilities (магию оружия).</summary>
    public void SetTechniqueAbilities(List<AbilityData> list)
    {
        techniqueAbilities.Clear();
        if (list != null) techniqueAbilities.AddRange(list);
        RebuildSlots();
    }

    private void RebuildSlots()
    {
        AbilityData[] next = new AbilityData[SlotCount];

        // Базовые атаки оружия — слоты 1–3.
        int weaponCount = Mathf.Min(3, weaponAbilities.Count);
        for (int i = 0; i < weaponCount; i++)
            next[i] = weaponAbilities[i];

        if (globalAbilities != null)
        {
            foreach (AbilityData ability in globalAbilities)
            {
                if (ability == null) continue;

                int slot = HotkeyToSlot(ability.hotkey);
                if (slot < 0) slot = FirstFreeSlot(next);
                if (slot >= 0) next[slot] = ability;
            }
        }

        // Техники Дао — приоритетно слоты 4–5 (индексы 3–4), поверх магии.
        for (int i = 0; i < techniqueAbilities.Count; i++)
        {
            AbilityData ability = techniqueAbilities[i];
            if (ability == null) continue;

            int slot = HotkeyToSlot(ability.hotkey);
            if (slot < 3 || slot >= SlotCount)
                slot = FirstFreeSlot(next, 3, SlotCount - 1);
            if (slot >= 0) next[slot] = ability;
        }

        AbilityData[] oldAbilities = (AbilityData[])abilities.Clone();
        float[] oldCooldown = (float[])cooldownEnd.Clone();

        for (int i = 0; i < SlotCount; i++)
        {
            abilities[i] = next[i];
            int oldIndex = IndexOf(oldAbilities, next[i]);
            cooldownEnd[i] = oldIndex >= 0 ? oldCooldown[oldIndex] : 0f;
        }

        OnAbilitiesChanged?.Invoke();
    }

    private static int HotkeyToSlot(KeyCode hotkey)
    {
        int index = (int)hotkey - (int)KeyCode.Alpha1;
        return index >= 0 && index < SlotCount ? index : -1;
    }

    private static int FirstFreeSlot(AbilityData[] array)
    {
        for (int i = 0; i < array.Length; i++)
        {
            if (array[i] == null) return i;
        }
        return -1;
    }

    private static int FirstFreeSlot(AbilityData[] array, int start, int end)
    {
        int from = Mathf.Max(0, start);
        int to = Mathf.Min(array.Length - 1, end);
        for (int i = from; i <= to; i++)
        {
            if (array[i] == null) return i;
        }
        return -1;
    }

    private static int IndexOf(AbilityData[] array, AbilityData value)
    {
        if (value == null) return -1;

        for (int i = 0; i < array.Length; i++)
        {
            if (array[i] == value) return i;
        }
        return -1;
    }

    public bool ActivateAbility(int index) => TryActivate(index);

    public AbilityData GetAbility(int index)
    {
        return index >= 0 && index < SlotCount ? abilities[index] : null;
    }

    public float GetCooldownRemaining(int index)
    {
        if (index < 0 || index >= SlotCount) return 0f;
        return Mathf.Max(0f, cooldownEnd[index] - Time.time);
    }

    public float GetCooldownFraction(int index)
    {
        AbilityData ability = GetAbility(index);
        if (ability == null || ability.EffectiveCooldown <= 0.0001f) return 0f;
        return Mathf.Clamp01(GetCooldownRemaining(index) / ability.EffectiveCooldown);
    }

    public bool IsAbilityAvailable(int index)
    {
        return CanActivateAbility(index, out _);
    }

    /// <summary>Полная проверка перед кастом: слот, КД, оружие, Дао, реалм и Ци.</summary>
    public bool CanActivateAbility(int index, out string reason)
    {
        reason = string.Empty;

        if (index < 0 || index >= SlotCount)
        {
            reason = "Неверный слот";
            return false;
        }

        AbilityData ability = GetAbility(index);
        if (ability == null)
        {
            reason = "Пустой слот";
            return false;
        }

        if (activeAbility != null)
        {
            reason = "Уже идёт другой каст";
            return false;
        }

        if (Time.time < cooldownEnd[index])
        {
            reason = "Перезарядка";
            return false;
        }

        if (!IsWeaponCompatible(ability))
        {
            reason = "Не подходит оружие";
            return false;
        }

        if (playerController != null && playerController.IsAttacking)
        {
            reason = "Идёт атака";
            return false;
        }

        if (playerController != null && playerController.IsBlocking)
        {
            reason = "Идёт блок";
            return false;
        }

        return ValidateCultivation(ability, out reason);
    }

    private bool ValidateCultivation(AbilityData ability, out string reason)
    {
        reason = string.Empty;
        EnsureCultivationRefs();

        if (ability.requiredDao.HasValue)
        {
            DaoType required = ability.requiredDao.Value;

            if (dao == null)
            {
                reason = "На игроке нет DaoSystem";
                return false;
            }

            if (!dao.IsDaoUnlocked(required))
            {
                reason = "Дао не открыт: " + DaoTypeInfo.GetDisplayName(required);
                return false;
            }

            if (!dao.ActiveDao.HasValue || dao.ActiveDao.Value != required)
            {
                reason = "Нужен активный Дао: " + DaoTypeInfo.GetDisplayName(required);
                return false;
            }

            int requiredLevel = Mathf.Max(0, ability.requiredDaoLevel);
            if (dao.GetLevel(required) < requiredLevel)
            {
                reason = "Нужен уровень Дао " + requiredLevel;
                return false;
            }
        }

        int requiredRealm = Mathf.Max(0, ability.requiredRealmIndex);
        if (requiredRealm > 0)
        {
            if (cultivation == null)
            {
                reason = "На игроке нет CultivationSystem";
                return false;
            }

            if (cultivation.CurrentRealmIndex < requiredRealm)
            {
                reason = "Нужен реалм " + (requiredRealm + 1);
                return false;
            }
        }

        int cost = Mathf.Max(0, ability.qiCost);
        if (cost > 0)
        {
            if (qi == null)
            {
                reason = "На игроке нет QiComponent";
                return false;
            }

            if (!qi.HasQi(cost))
            {
                reason = "Не хватает Ци: нужно " + cost;
                return false;
            }
        }

        return true;
    }

    private void EnsureCultivationRefs()
    {
        if (qi == null) qi = GetComponent<QiComponent>();
        if (dao == null) dao = GetComponent<DaoSystem>();
        if (cultivation == null) cultivation = GetComponent<CultivationSystem>();
    }

    public void CancelCurrentAbility()
    {
        if (activeAbility != null)
        {
            StopCoroutine(activeAbility);
            activeAbility = null;
        }

        StopAuraQiRegen();
        ClearImpactQiWindow();

        if (weaponManager != null) weaponManager.SuppressHitbox = false;
        if (playerController != null) playerController.ResumeMovement();
    }

    private bool TryActivate(int index)
    {
        Debug.Log("[AbilitySystem] TryActivate index=" + index + " timeScale=" + Time.timeScale + " uiOpen=" + (uiManager != null && uiManager.IsOpen));
        if (index < 0 || index >= SlotCount) return false;
        if (Time.timeScale <= 0f) return false;
        if (uiManager != null && uiManager.IsOpen) return false;
        if (playerController != null && playerController.IsMeditationLocked) return false;

        AbilityData ability = GetAbility(index);
        if (ability == null) return false;

        if (!CanActivateAbility(index, out string reason))
        {
            OnAbilityActivationBlocked?.Invoke(index, ability, reason);
            return false;
        }

        int cost = Mathf.Max(0, ability.qiCost);
        if (cost > 0)
        {
            if (qi == null || !qi.Spend(cost))
            {
                OnAbilityActivationBlocked?.Invoke(index, ability, "Не хватает Ци: нужно " + cost);
                return false;
            }
        }

        cooldownEnd[index] = Time.time + ability.EffectiveCooldown;
        OnAbilityActivated?.Invoke(index, ability);
        activeAbility = StartCoroutine(ExecuteAbility(index, ability));
        return true;
    }

    private IEnumerator ExecuteAbility(int index, AbilityData ability)
    {
        if (ability.type == AbilityType.Melee)
            yield return ExecuteMelee(index, ability);
        else
            yield return ExecuteMagic(index, ability);

        activeAbility = null;
    }

    /// <summary>
    /// Power > 0 — урон техники, Power = 0 (Block) — урон оружия.
    /// Сила учитывается только у техник Дао (слоты 4–5): способности оружия 1–3
    /// сохраняют своё поведение, даже если в их ассете появится power.
    /// </summary>
    private float? ResolveTechniqueDamage(AbilityData ability)
    {
        if (ability == null || ability.power <= 0) return null;
        if (!techniqueAbilities.Contains(ability)) return null;
        return ability.power * Mathf.Max(0f, DamageMultiplier);
    }

    /// <summary>Боевой звук каста: живёт на игроке, сцена ссылку не хранит.</summary>
    private CombatAudio ResolveCombatAudio()
    {
        if (combatAudio == null)
            combatAudio = playerController != null
                ? playerController.GetComponent<CombatAudio>()
                : GetComponent<CombatAudio>();
        return combatAudio;
    }

    private IEnumerator ExecuteMelee(int index, AbilityData ability)
    {
        // Melee переиспользует штатный триггер Attack и хитбокс оружия.
        bool started;
        float? damageOverride = ResolveTechniqueDamage(ability);
        if (weaponManager != null) weaponManager.SetDamageOverride(damageOverride);

        try
        {
            if (ability.castAnimation != null && weaponManager != null)
                started = weaponManager.PlayCastAnimation(ability.castAnimation);
            else if (playerController != null)
                started = playerController.PlayAttackAnimation();
            else
                started = false;

            if (!started)
            {
                // Каст не начался: КД не ставим и возвращаем Ци.
                cooldownEnd[index] = 0f;
                RefundQi(ability);
                yield break;
            }

            // Окно удара открывает Animation Event в конце клипа, поэтому ждём не саму
            // атаку, а фактическое срабатывание хитбокса: иначе override сбросится раньше
            // попадания и меч ударит базовым уроном оружия.
            float waitWindow = 1.5f;
            while (waitWindow > 0f && !(weaponManager != null && weaponManager.IsHitboxActive))
            {
                waitWindow -= Time.deltaTime;
                yield return null;
            }

            // Ближний Impact: попадание оружием тоже возвращает Ци — окно открывается с хитбоксом.
            if (ability.qiOnImpact > 0) ArmImpactQiWindow(ability, ResolveCaster(), 0.75f);

            float waitClose = 5f;
            while (waitClose > 0f && weaponManager != null && weaponManager.IsHitboxActive)
            {
                waitClose -= Time.deltaTime;
                yield return null;
            }

            // Хитбокса нет вовсе (техника без оружия) — ждём хотя бы конец атаки.
            float waitAttack = 2f;
            while (waitAttack > 0f && playerController != null && playerController.IsAttacking)
            {
                waitAttack -= Time.deltaTime;
                yield return null;
            }
        }
        finally
        {
            if (weaponManager != null) weaponManager.SetDamageOverride(null);
            ClearImpactQiWindow();
        }
    }

    private IEnumerator ExecuteMagic(int index, AbilityData ability)
    {
        if (weaponManager != null) weaponManager.SuppressHitbox = true;
        if (playerController != null) playerController.StopMovement();

        CombatAudio audio = ResolveCombatAudio();
        if (audio != null) audio.PlayCast();

        EnsureSpellSystems();

        bool started = true;
        bool castViaLayer = false;
        if (castAnimator != null && castAnimator.CanPlay(ability.castAnimation))
        {
            // Штатный путь: один закэшированный SpellCast-слой поверх PlayerCombat.controller.
            castAnimator.PlayCast(ability.castAnimation);
            castViaLayer = true;
        }
        else if (ability.castAnimation != null && weaponManager != null)
        {
            // Фолбэк для способностей с собственным клипом каста вне слоя SpellCast.
            started = weaponManager.PlayCastAnimation(ability.castAnimation);
        }

        if (!started)
        {
            if (weaponManager != null) weaponManager.SuppressHitbox = false;
            if (playerController != null) playerController.ResumeMovement();
            cooldownEnd[index] = 0f;
            RefundQi(ability);
            yield break;
        }

        if (handVfx != null) handVfx.NotifyCast();

        yield return new WaitForSeconds(Mathf.Max(0f, ability.vfxDelay));

        // Точка считается после задержки: за 0.2 с игрок успевает довернуть камеру,
        // и снаряд должен уйти уже по новой цели. Не кэшируем между кастами.
        Vector3 aimPoint = ResolveAimPoint(ability);
        if (playerController != null) playerController.FaceTowards(aimPoint, 0.35f);

        SpawnVfx(ability, aimPoint);

        // Уникальная механика Aura: пока эффект живёт на игроке — восстанавливает Ци.
        // Повторный каст ауры заменяет предыдущую, а не складывается с ней.
        if (ability.delivery == AbilityDelivery.Aura)
        {
            StopAuraQiRegen();
            if (ability.qiRegenPerSecond > 0f)
                auraQiRegen = StartCoroutine(AuraQiRegen(ability));
        }

        if (castViaLayer)
        {
            // Слой Cast доигрывает верхней частью тела; движение возвращаем почти сразу,
            // чтобы каст не ощущался долгим станом (как было с override-атакой).
            yield return new WaitForSeconds(0.12f);
        }
        else
        {
            // Фолбэк-путь: ждём окончания атаки, чтобы Animator не остался в Attack.
            float timeout = ability.castAnimation != null
                ? ability.castAnimation.length / 1.25f + 1f
                : 0.5f;

            while (playerController != null && playerController.IsAttacking && timeout > 0f)
            {
                timeout -= Time.deltaTime;
                yield return null;
            }
        }

        if (weaponManager != null) weaponManager.SuppressHitbox = false;
        if (playerController != null) playerController.ResumeMovement();
    }

    /// <summary>Корень кастующего: игрок, иначе сам объект способностей.</summary>
    private Transform ResolveCaster()
    {
        return playerController != null ? playerController.transform : transform;
    }

    /// <summary>
    /// Точка прицела из центра экрана. Для навесных и постоянных зон дополнительно
    /// прижимается к земле: смерч и яд должны стоять на поверхности, а не висеть на враге.
    /// </summary>
    public Vector3 ResolveAimPoint(AbilityData ability)
    {
        Transform caster = ResolveCaster();
        float range = ability != null ? Mathf.Max(1f, ability.magicRange) : 10f;
        Vector3 point = AimResolver.Resolve(caster, range, aimMask, aimHeight, caster.forward);

        if (ability != null &&
            (ability.delivery == AbilityDelivery.Arc || ability.delivery == AbilityDelivery.Zone))
        {
            if (!AimResolver.TrySnapToGround(point, 30f, aimMask, caster, out point))
            {
                // Над пропастью/в воздухе зона не должна висеть в небе:
                // ставим её на высоту земли под кастером в той же точке XZ.
                Vector3 casterGround = caster.position;
                if (AimResolver.TrySnapToGround(caster.position + Vector3.up * 2f, 10f,
                        aimMask, caster, out Vector3 ground))
                {
                    casterGround = ground;
                }

                point = new Vector3(point.x, casterGround.y, point.z);
            }

            // Прижатие к земле могло увести точку дальше дальности каста:
            // область не должна появляться за пределом magicRange.
            Vector3 flat = point - caster.position;
            flat.y = 0f;
            if (flat.sqrMagnitude > range * range)
            {
                Vector3 clamped = caster.position + flat.normalized * range;
                if (!AimResolver.TrySnapToGround(clamped, 30f, aimMask, caster, out clamped))
                    clamped = new Vector3(clamped.x, caster.position.y, clamped.z);
                point = clamped;
            }
        }

        return point;
    }

    /// <summary>Точка вылета эффекта: из руки (SpellMuzzle), иначе старый фолбэк впереди персонажа.</summary>
    public Vector3 ResolveMuzzle(AbilityData ability)
    {
        return ResolveMuzzle(ResolveCaster(), ability);
    }

    private Vector3 ResolveMuzzle(Transform caster, AbilityData ability)
    {
        SpellHandAnchor anchor = ResolveHandAnchor(caster);
        if (anchor != null)
        {
            anchor.EnsureInitialized();
            if (anchor.TryGetMuzzlePosition(out Vector3 handPoint)) return handPoint;
        }

        float distance = ability != null ? ability.magicSpawnDistance : 0f;
        return AimResolver.ResolveMuzzle(caster, aimHeight, distance, aimMask);
    }

    private SpellHandAnchor ResolveHandAnchor(Transform caster)
    {
        if (caster == null) return null;
        if (handAnchor != null && handAnchor.transform == caster) return handAnchor;

        handAnchor = caster.GetComponent<SpellHandAnchor>();
        if (handAnchor == null) handAnchor = caster.gameObject.AddComponent<SpellHandAnchor>();
        return handAnchor;
    }

    /// <summary>
    /// Собирает рантайм-описание каста из ассета. Один и тот же spec используют
    /// прицел, снаряд и постоянная зона, поэтому предсказание совпадает с реальностью.
    /// </summary>
    public MagicSpellSpec BuildSpellSpec(AbilityData ability, Vector3 aimPoint)
    {
        Transform caster = ResolveCaster();

        return new MagicSpellSpec
        {
            Delivery = ability.delivery,
            Element = ability.element,
            AimPoint = aimPoint,
            SpawnPoint = ResolveMuzzle(caster, ability),
            Power = ResolveMagicPower(ability),
            Radius = Mathf.Max(0.1f, ability.magicRadius),
            Speed = Mathf.Max(0f, ability.speed),
            Lifetime = Mathf.Max(0.1f, ability.lifetime),
            HitboxLifetime = Mathf.Max(0.05f, ability.magicHitboxLifetime),
            ArcFlightTime = Mathf.Max(0.1f, ability.arcFlightTime),
            ArcGravity = Mathf.Max(0f, ability.arcGravity),
            ZoneTickInterval = Mathf.Max(0.1f, ability.zoneTickInterval),
            ZoneMode = ability.zoneMode,
            DotDuration = Mathf.Max(0.1f, ability.dotDuration),
            DotTickInterval = Mathf.Max(0.1f, ability.dotTickInterval),
            DotOnHit = ability.dotOnHit,
            Homing = ability.homing,
            Owner = caster,
            Layers = ability.damageLayers,
            CollisionLayers = ~0,
            ImpactPrefab = ability.impactPrefab,
            DamageTag = ability.PrimaryDamageTag
        };
    }

    /// <summary>
    /// Единственное место выбора поведения по типу доставки. Префабы остаются визуальными:
    /// коллайдеры и полёт добавляются в рантайме.
    /// </summary>
    private void SpawnVfx(AbilityData ability, Vector3 aimPoint)
    {
        Transform caster = ResolveCaster();
        Vector3 spawn = ResolveMuzzle(caster, ability);
        Vector3 direction = aimPoint - spawn;
        Quaternion rotation = direction.sqrMagnitude > 0.0001f
            ? Quaternion.LookRotation(direction)
            : caster.rotation;

        if (ability.muzzlePrefab != null)
            Destroy(Instantiate(ability.muzzlePrefab, spawn, rotation), 5f);

        switch (ability.delivery)
        {
            case AbilityDelivery.Projectile:
                SpawnProjectile(ability, spawn, rotation, aimPoint, caster);
                break;

            case AbilityDelivery.Arc:
                SpawnArc(ability, spawn, rotation, aimPoint, caster);
                break;

            case AbilityDelivery.Zone:
                SpawnZone(ability, aimPoint, caster);
                break;

            case AbilityDelivery.Beam:
                SpawnBeam(ability, spawn, rotation, aimPoint);
                break;

            case AbilityDelivery.Aura:
                SpawnAura(ability, caster);
                break;

            case AbilityDelivery.Self:
                // Щит/бафф на игроке: VFX привязан к игроку и нормализован под ~1.4 м.
                // Без префаба механика щита всё равно работает.
                SpawnSelfVfx(ability, caster);
                ApplySelfShield(ability);
                break;

            default:
                if (ability.vfxPrefab != null)
                {
                    GameObject vfx = Instantiate(ability.vfxPrefab, spawn, rotation);
                    if (ability.vfxLifetime > 0f) Destroy(vfx, ability.vfxLifetime);
                }
                CreateMagicHitbox(ability, aimPoint);
                break;
        }
    }

    /// <summary>
    /// Инстанс эффекта: префаб, если задан, иначе пустой объект — механика без визуала.
    /// Так техники из 24 ассетов без VFX продолжают бить, лететь и лечить Ци.
    /// </summary>
    private static GameObject CreateEffectInstance(AbilityData ability, Vector3 position, Quaternion rotation)
    {
        if (ability.vfxPrefab != null)
            return Instantiate(ability.vfxPrefab, position, rotation);

        var instance = new GameObject("AbilityEffect_" + (string.IsNullOrEmpty(ability.displayName) ? ability.name : ability.displayName));
        instance.transform.SetPositionAndRotation(position, rotation);
        return instance;
    }

    private void SpawnProjectile(AbilityData ability, Vector3 spawn, Quaternion rotation, Vector3 aimPoint, Transform caster)
    {
        GameObject instance = CreateEffectInstance(ability, spawn, rotation);
        var projectile = instance.GetComponent<MagicProjectile>();
        if (projectile == null) projectile = instance.AddComponent<MagicProjectile>();

        // Урон считает снаряд: зона появляется по прибытии, а не в момент каста.
        projectile.Launch(BuildSpellSpec(ability, aimPoint), false);
    }

    private void SpawnArc(AbilityData ability, Vector3 spawn, Quaternion rotation, Vector3 aimPoint, Transform caster)
    {
        GameObject instance = CreateEffectInstance(ability, spawn, rotation);
        var projectile = instance.GetComponent<MagicProjectile>();
        if (projectile == null) projectile = instance.AddComponent<MagicProjectile>();

        // Начальная скорость считается из времени полёта: дуга гарантированно
        // приводит в точку прицела, а не «примерно туда же».
        projectile.Launch(BuildSpellSpec(ability, aimPoint), true);
    }

    private void SpawnZone(AbilityData ability, Vector3 aimPoint, Transform caster)
    {
        // Точка уже прижата к земле и ограничена дальностью в ResolveAimPoint.
        // Повторный Snap здесь сдвигал зону относительно показанного кольца.
        GameObject instance = CreateEffectInstance(ability, aimPoint, Quaternion.identity);

        var zone = instance.GetComponent<MagicGroundZone>();
        if (zone == null) zone = instance.AddComponent<MagicGroundZone>();
        zone.Configure(BuildSpellSpec(ability, aimPoint));
    }

    private void SpawnBeam(AbilityData ability, Vector3 spawn, Quaternion rotation, Vector3 aimPoint)
    {
        GameObject beam = CreateEffectInstance(ability, spawn, rotation);
        var line = beam.AddComponent<MagicBeam>();
        line.Configure(aimPoint, ResolveMagicPower(ability), ability.magicRadius,
            ability.lifetime, ability.magicHitboxLifetime, ResolveCaster(), ability.damageLayers);
    }

    /// <summary>
    /// Self-VFX щита: один экземпляр-ребёнок игрока на высоте груди, нормализованный
    /// по диаметру, без коллайдеров; предыдущий щит заменяется, смерть/выключение убирают VFX.
    /// </summary>
    private void SpawnSelfVfx(AbilityData ability, Transform caster)
    {
        DestroySelfVfx();
        if (ability == null || ability.vfxPrefab == null || caster == null) return;

        GameObject vfx = Instantiate(ability.vfxPrefab, caster, false);
        vfx.name = "SelfVfx_" + (string.IsNullOrEmpty(ability.abilityId) ? ability.name : ability.abilityId);
        vfx.transform.localPosition = new Vector3(0f, ShieldVfxNormalizer.ShieldHeight, 0f);
        vfx.transform.localRotation = Quaternion.identity;

        float diameter = ShieldVfxNormalizer.MeasureDiameter(vfx);
        float scale = ShieldVfxNormalizer.ResolveScale(ability.vfxPrefab.name, diameter);
        ShieldVfxNormalizer.Normalize(vfx, scale);

        selfVfxInstance = vfx;
        if (Application.isPlaying)
            Destroy(vfx, Mathf.Max(0.1f, ability.lifetime));
    }

    private void UpdateSelfVfxState()
    {
        if (selfVfxInstance == null) return;
        PlayerHealth health = ResolvePlayerHealth();
        if (health != null && health.IsDead) DestroySelfVfx();
    }

    private void DestroySelfVfx()
    {
        if (selfVfxInstance == null) return;
        SafeDestroy(selfVfxInstance);
        selfVfxInstance = null;
    }

    private static void SafeDestroy(GameObject target)
    {
        if (target == null) return;
        if (Application.isPlaying) Destroy(target);
        else DestroyImmediate(target);
    }

    private void SpawnAura(AbilityData ability, Transform caster)
    {
        // Аура едет на игроке, а не остаётся в мировой точке.
        GameObject aura = CreateEffectInstance(ability, caster.position, caster.rotation);
        aura.transform.SetParent(caster, true);

        var zone = aura.AddComponent<MagicAura>();
        zone.Configure(ResolveMagicPower(ability), ability.magicRadius,
            ability.lifetime, ability.magicHitboxLifetime, caster, ability.damageLayers);
    }

    /// <summary>
    /// Урон за одно применение. `power` трактуется как суммарный урон за каст:
    /// для Beam/Aura он делится на число тиков, чтобы описание «45 урона» совпадало с фактом.
    /// Beam дополнительно масштабируется от текущего Ци (снапшот в момент каста).
    /// </summary>
    private float ResolveMagicPower(AbilityData ability)
    {
        float total = Mathf.Max(0, ability.power) * Mathf.Max(0f, DamageMultiplier);

        switch (ability.delivery)
        {
            case AbilityDelivery.Beam:
                float beamMultiplier = 1f;
                if (ability.beamDamagePerQi > 0f && qi != null)
                    beamMultiplier += ability.beamDamagePerQi * Mathf.Clamp01(qi.Normalized);
                total *= Mathf.Min(beamMultiplier, 1.6f);

                // Дизайн-контроль: луч живёт не дольше 2 с — иначе один каст превращается в крейт.
                float beamDuration = Mathf.Min(ability.lifetime, 2f);
                return total / TickCount(beamDuration, MagicBeam.TickInterval);

            case AbilityDelivery.Aura:
                return total / TickCount(ability.lifetime, MagicAura.TickInterval);

            case AbilityDelivery.Zone:
                // Power — суммарный урон за весь срок зоны (или суммарный DoT на цель).
                // Делит его сам MagicGroundZone: прицел и тултип должны видеть одно число.
                return total;

            default:
                return total;
        }
    }

    private static float TickCount(float lifetime, float interval)
    {
        return Mathf.Max(1f, lifetime / Mathf.Max(0.05f, interval));
    }

    /// <summary>
    /// Self-техники (Kind = Block) — щит на игроке. `power` трактуется как поглощаемый урон,
    /// `lifetime` — время жизни щита. Повторный каст заменяет предыдущий.
    /// </summary>
    private void ApplySelfShield(AbilityData ability)
    {
        float amount = Mathf.Max(0f, ability.power) * Mathf.Max(0f, DamageMultiplier);
        if (amount <= 0f) return;

        PlayerHealth health = ResolvePlayerHealth();
        if (health == null) return;

        health.ApplyShield(amount, ability.lifetime);
    }

    private PlayerHealth ResolvePlayerHealth()
    {
        if (playerHealth == null)
        {
            playerHealth = playerController != null
                ? playerController.GetComponent<PlayerHealth>()
                : GetComponent<PlayerHealth>();

            if (playerHealth == null) playerHealth = GetComponentInParent<PlayerHealth>();
        }

        return playerHealth;
    }

    private void CreateMagicHitbox(AbilityData ability, Vector3 aimPoint)
    {
        // Меле-техники оружия бьют штатным хитбоксом: зона им не нужна.
        if (ability.type != AbilityType.Magic) return;

        Transform caster = ResolveCaster();
        MagicZone.Spawn(aimPoint, ability.magicRadius, ResolveMagicPower(ability),
            ability.magicHitboxLifetime, caster, ability.damageLayers, ability.PrimaryDamageTag, false);

        // Уникальная механика Impact: попадания зоны возвращают Ци.
        if (ability.qiOnImpact > 0) ArmImpactQiWindow(ability, caster);
    }

    /// <summary>
    /// Уникальная механика Aura: пока эффект живёт и рядом есть враг, восстанавливает Ци.
    /// `qiRegenPerSecond` — проценты maxQi в секунду (5 = 5%/с), с капом 50% стоимости и 20% шкалы.
    /// </summary>
    private IEnumerator AuraQiRegen(AbilityData ability)
    {
        float duration = Mathf.Max(0.1f, ability.lifetime);
        float perSecond = Mathf.Max(0f, ability.qiRegenPerSecond);
        float elapsed = 0f;

        float maxQi = qi != null ? qi.MaxQi : 100f;
        int cap = Mathf.Min(
            Mathf.CeilToInt(0.5f * Mathf.Max(0, ability.qiCost)),
            Mathf.CeilToInt(0.2f * maxQi));
        cap = Mathf.Max(0, cap);
        int granted = 0;

        float ratePerSecond = perSecond * maxQi / 100f;
        Transform caster = ResolveCaster();

        while (elapsed < duration && qi != null && granted < cap)
        {
            float step = Mathf.Min(Time.deltaTime, duration - elapsed);
            elapsed += step;

            // Реген только в бою: аура не должна быть бесплатной батарейкой вне врагов.
            if (ratePerSecond > 0f && HasLiveEnemyNear(caster, ability.magicRadius, ability.damageLayers))
            {
                qiRegenCarry += ratePerSecond * step;
                int whole = Mathf.FloorToInt(qiRegenCarry);
                if (whole > 0)
                {
                    whole = Mathf.Min(whole, cap - granted);
                    qiRegenCarry -= whole;
                    if (whole > 0)
                    {
                        qi.Restore(whole);
                        granted += whole;
                    }
                }
            }

            yield return null;
        }

        qiRegenCarry = 0f;
        auraQiRegen = null;
    }

    private static bool HasLiveEnemyNear(Transform caster, float radius, LayerMask layers)
    {
        if (caster == null) return false;

        int count = Physics.OverlapSphereNonAlloc(caster.position, Mathf.Max(0.5f, radius),
            AuraPresenceBuffer, layers, QueryTriggerInteraction.Ignore);

        for (int i = 0; i < count; i++)
        {
            Collider hit = AuraPresenceBuffer[i];
            if (hit == null) continue;

            var victim = hit.GetComponentInParent<IDamageable>();
            if (victim == null || victim.IsDead || victim.Team == CombatTeam.Player) continue;

            Transform root = victim.DamageRoot != null ? victim.DamageRoot : hit.transform.root;
            if (root == caster.root) continue;

            return true;
        }

        return false;
    }

    private void StopAuraQiRegen()
    {
        if (auraQiRegen != null)
        {
            StopCoroutine(auraQiRegen);
            auraQiRegen = null;
        }
        qiRegenCarry = 0f;
    }

    private void ArmImpactQiWindow(AbilityData ability, Transform owner, float windowSeconds = -1f)
    {
        impactQiAbility = ability;
        impactQiOwner = owner;
        float window = windowSeconds > 0f
            ? windowSeconds
            : Mathf.Max(0.1f, ability.magicHitboxLifetime) + 0.25f;
        impactQiUntil = Time.time + window;
        impactQiVictims.Clear();

        int cost = Mathf.Max(0, ability.qiCost);
        int maxQi = qi != null ? qi.Max : 0;

        // На цель — не больше 20% стоимости; за каст — не больше 50% стоимости и 20% шкалы.
        impactQiPerVictim = Mathf.Min(Mathf.Max(0, ability.qiOnImpact), Mathf.CeilToInt(0.2f * cost));
        impactQiCap = Mathf.Min(
            Mathf.CeilToInt(0.5f * cost),
            maxQi > 0 ? Mathf.CeilToInt(0.2f * maxQi) : int.MaxValue);
        impactQiCap = Mathf.Max(0, impactQiCap);
        impactQiGranted = 0;
    }

    private void ClearImpactQiWindow()
    {
        impactQiAbility = null;
        impactQiOwner = null;
        impactQiUntil = 0f;
        impactQiVictims.Clear();
        impactQiGranted = 0;
    }

    /// <summary>
    /// Уникальная механика Impact: попадание зоны возвращает Ци. Одна цель — одна выплата,
    /// не больше 3 целей и не больше капа за каст.
    /// </summary>
    private void HandleCombatImpact(CombatImpact impact)
    {
        if (impactQiAbility == null || qi == null || impactQiOwner == null) return;

        if (Time.time > impactQiUntil)
        {
            ClearImpactQiWindow();
            return;
        }

        if (impact.Kind == ImpactKind.Blocked) return;
        if (impact.Attacker == null) return;
        if (impact.Attacker.transform.root != impactQiOwner.root) return;
        if (impactQiVictims.Count >= 3 || impactQiGranted >= impactQiCap) return;

        int victimId = impact.Victim != null ? impact.Victim.GetInstanceID() : 0;
        if (!impactQiVictims.Add(victimId)) return;

        int grant = Mathf.Clamp(impactQiPerVictim, 0, impactQiCap - impactQiGranted);
        if (grant <= 0) return;

        qi.Restore(grant);
        impactQiGranted += grant;
    }

    /// <summary>Возврат Ци, если каст не состоялся. КД при этом не ставится.</summary>
    private void RefundQi(AbilityData ability)
    {
        int cost = Mathf.Max(0, ability != null ? ability.qiCost : 0);
        if (cost > 0 && qi != null) qi.Restore(cost);
    }

    private bool IsWeaponCompatible(AbilityData ability)
    {
        if (ability.requiredWeapon == WeaponType.Any) return true;
        if (weaponManager == null) weaponManager = GetComponent<WeaponManager>();
        if (weaponManager == null || weaponManager.CurrentWeapon == null) return false;
        return weaponManager.CurrentWeapon.type == ability.requiredWeapon;
    }

    private static void TrySetTag(GameObject target, string tagName)
    {
        if (target == null || string.IsNullOrWhiteSpace(tagName)) return;

        try
        {
            target.tag = tagName;
        }
        catch (UnityException)
        {
            Debug.LogWarning("[AbilitySystem] Тег не объявлен в Tag Manager: " + tagName);
        }
    }
}
