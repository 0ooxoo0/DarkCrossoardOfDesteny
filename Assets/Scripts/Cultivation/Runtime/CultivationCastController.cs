using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Быстрый демо-каст техник на клавишах 1–5, пока в проекте нет AbilitySystem.
/// Проверяет требования Дао/реалма, списывает Ци, запускает КД и VFX.
/// Как только на игроке появится AbilitySystem/WeaponManager — отключается сам.
/// </summary>
[DisallowMultipleComponent]
public class CultivationCastController : MonoBehaviour
{
    public const int SlotCount = 5;

    [Header("Ссылки")]
    [SerializeField] private DaoSystem dao;
    [SerializeField] private QiComponent qi;
    [SerializeField] private CultivationSystem cultivation;
    [SerializeField] private MeditationController meditation;

    [Header("Демо-каст")]
    [SerializeField] private bool enableDemoCasting = true;
    [SerializeField] private bool dealDamage = true;
    [SerializeField, Min(0.5f)] private float damageRadius = 3.5f;
    [SerializeField, Min(0f)] private float casterReach = 1.1f;

    private readonly TechniqueData[] slots = new TechniqueData[SlotCount];
    private readonly float[] cooldowns = new float[SlotCount];
    private readonly HashSet<int> warnedMissingVfx = new HashSet<int>();
    private float checkTimer;
    private bool suppressed;
    private AbilitySystem abilitySystem;

    public event Action<int, TechniqueData> OnSlotChanged;
    public event Action<int, TechniqueData> OnCast;
    public event Action<string> OnMessage;

    public bool IsSuppressed => suppressed;
    public bool IsEnabled => enableDemoCasting && !suppressed;

    public void Initialize(DaoSystem daoSystem, QiComponent qiComponent, CultivationSystem cultivationSystem,
        MeditationController meditationController, bool allowCasting, bool allowDamage)
    {
        dao = daoSystem;
        qi = qiComponent;
        cultivation = cultivationSystem;
        meditation = meditationController;
        enableDemoCasting = allowCasting;
        dealDamage = allowDamage;
        CheckExternalSystems();
    }

    public TechniqueData GetSlot(int index)
    {
        return index >= 0 && index < SlotCount ? slots[index] : null;
    }

    public float GetCooldown(int index)
    {
        return index >= 0 && index < SlotCount ? cooldowns[index] : 0f;
    }

    public int Assign(TechniqueData technique, int slotIndex = -1)
    {
        if (technique == null) return -1;

        for (int i = 0; i < SlotCount; i++)
        {
            if (slots[i] == technique)
            {
                OnSlotChanged?.Invoke(i, technique);
                return i;
            }
        }

        int index = slotIndex;
        if (index < 0 || index >= SlotCount) index = FindFreeSlot();
        if (index < 0) index = 0;

        slots[index] = technique;
        cooldowns[index] = 0f;
        OnSlotChanged?.Invoke(index, technique);
        return index;
    }

    public void ClearSlot(int index)
    {
        if (index < 0 || index >= SlotCount) return;
        slots[index] = null;
        cooldowns[index] = 0f;
        OnSlotChanged?.Invoke(index, null);
    }

    public bool TryCast(int index)
    {
        if (!IsEnabled) return false;
        if (index < 0 || index >= SlotCount) return false;

        TechniqueData technique = slots[index];
        if (technique == null)
        {
            Message("Слот " + (index + 1) + " пуст — назначь технику в списке (Техники)");
            return false;
        }

        if (technique.Kind == TechniqueKind.Passive)
        {
            Message(technique.DisplayName + " — пассивная техника, действует постоянно");
            return false;
        }

        if (cooldowns[index] > 0f)
        {
            Message("Перезарядка: " + cooldowns[index].ToString("0.0") + " с");
            return false;
        }

        if (dao != null && !dao.IsTechniqueAvailable(technique))
        {
            Message("Недоступно: нужно Дао " + technique.RequiredDaoLevel + " ур. и реалм " + (technique.RequiredRealmIndex + 1));
            return false;
        }

        if (qi != null && !qi.HasQi(technique.QiCost))
        {
            Message("Не хватает Ци: нужно " + technique.QiCost);
            return false;
        }

        if (qi != null) qi.Spend(technique.QiCost);
        cooldowns[index] = technique.Cooldown;

        if (meditation != null && meditation.IsMeditating)
            meditation.ExitMeditation();

        SpawnVfx(technique);
        ApplyDamage(technique);
        OnCast?.Invoke(index, technique);
        Message(technique.DisplayName + (technique.Power > 0 ? " · сила " + technique.Power : string.Empty));
        return true;
    }

    private void Update()
    {
        for (int i = 0; i < SlotCount; i++)
        {
            if (cooldowns[i] > 0f)
                cooldowns[i] = Mathf.Max(0f, cooldowns[i] - Time.deltaTime);
        }

        checkTimer -= Time.deltaTime;
        if (checkTimer <= 0f)
        {
            checkTimer = 2f;
            CheckExternalSystems();
        }

        if (!IsEnabled) return;
        if (CultivationUIRoot.Instance != null && CultivationUIRoot.Instance.IsInputBlocked) return;
        if (meditation != null && meditation.IsMeditating) return;

        for (int i = 0; i < SlotCount; i++)
        {
            bool pressed = CultivationInput.Pressed(InputActionIds.Ability(i), Key.Digit1 + i, KeyCode.Alpha1 + i);
            if (!pressed && InputRemapManager.Instance == null)
                pressed = CultivationInput.Pressed(Key.Numpad1 + i, KeyCode.Keypad1 + i);
            if (pressed)
            {
                TryCast(i);
                return;
            }
        }
    }

    private void CheckExternalSystems()
    {
        if (suppressed) return;

        var behaviours = GetComponents<MonoBehaviour>();
        for (int i = 0; i < behaviours.Length; i++)
        {
            if (behaviours[i] == null) continue;

            string typeName = behaviours[i].GetType().Name;
            if (typeName == "AbilitySystem" || typeName == "WeaponManager")
            {
                suppressed = true;
                Message("Найден " + typeName + " — демо-каст отключён, техники применяет панель способностей.");
                return;
            }
        }
    }

    private int FindFreeSlot()
    {
        for (int i = 0; i < SlotCount; i++)
        {
            if (slots[i] == null) return i;
        }
        return -1;
    }

    private void SpawnVfx(TechniqueData technique)
    {
        Vector3 point = ResolveAimPoint(technique);

        if (technique.VfxPrefab != null)
        {
            // Эффект смотрит в сторону цели и вылетает из руки (SpellMuzzle), как в AbilitySystem.
            Vector3 spawn = transform.position + Vector3.up * 1f + transform.forward * casterReach;
            SpellHandAnchor anchor = GetComponent<SpellHandAnchor>();
            if (anchor == null) anchor = gameObject.AddComponent<SpellHandAnchor>();
            anchor.EnsureInitialized();
            if (anchor.TryGetMuzzlePosition(out Vector3 handPoint)) spawn = handPoint;

            Vector3 direction = point - spawn;
            Quaternion rotation = direction.sqrMagnitude > 0.0001f
                ? Quaternion.LookRotation(direction)
                : Quaternion.identity;

            var instance = Instantiate(technique.VfxPrefab, spawn, rotation);
            Destroy(instance, 5f);
            return;
        }

        // Без префаба остаётся только процедурный эффект. Предупреждаем один раз
        // на технику, иначе каждый каст засоряет консоль (24 ассета без VFX).
        WarnMissingVfxOnce(technique);

        CultivationVfxFactory.CreateCastBurst(point, ResolveColor(technique.DaoType));
    }

    /// <summary>Точка прицела из центра экрана; без камеры — вперёд по персонажу.</summary>
    private Vector3 ResolveAimPoint(TechniqueData technique)
    {
        float range = technique.Kind == TechniqueKind.Passive ? casterReach : technique.Range;
        return AimResolver.Resolve(transform, Mathf.Max(casterReach, range), ~0, 1f, transform.forward);
    }

    private void ApplyDamage(TechniqueData technique)
    {
        if (!dealDamage || technique.Power <= 0) return;

        if (abilitySystem == null) abilitySystem = GetComponent<AbilitySystem>();
        float multiplier = abilitySystem != null ? Mathf.Max(0f, abilitySystem.DamageMultiplier) : 1f;
        int damage = Mathf.RoundToInt(technique.Power * multiplier);
        if (damage <= 0) return;

        Vector3 center = transform.position + Vector3.up * 0.9f;
        var colliders = Physics.OverlapSphere(center, damageRadius);
        // Дедупликация по корню цели: одна цель — один удар, сколько бы у неё ни было коллайдеров.
        var visited = new HashSet<IDamageable>();
        Transform selfRoot = transform.root;
        GameObject source = gameObject;

        for (int i = 0; i < colliders.Length; i++)
        {
            var col = colliders[i];
            if (col == null) continue;

            // Идём от коллайдера вверх: враг может быть в контейнере, а HP — на его корне.
            Transform current = col.transform;
            for (int depth = 0; depth < 4 && current != null; depth++)
            {
                if (current == selfRoot) break;

                var damageable = current.GetComponent<IDamageable>();
                if (damageable != null)
                {
                    if (damageable.IsDead) break;

                    Transform root = damageable.DamageRoot != null ? damageable.DamageRoot : current.root;
                    if (root == selfRoot) break;
                    if (!visited.Add(damageable)) break;

                    // Единый канал урона проекта: IDamageable + DamageInfo.
                    // Раньше здесь был SendMessage с int: он не совпадал ни с одной сигнатурой TakeDamage.
                    damageable.TakeDamage(new DamageInfo(damage, source, col.ClosestPoint(center)));
                    break;
                }

                current = current.parent;
            }
        }
    }

    private Color ResolveColor(DaoType type)
    {
        if (dao != null)
        {
            var path = dao.GetDaoPath(type);
            if (path != null) return path.Color;
        }
        return DaoTypeInfo.GetColor(type);
    }

    private void Message(string text)
    {
        OnMessage?.Invoke(text);
        Debug.Log("[Cultivation] " + text);
    }

    /// <summary>Предупреждение о незаполненном VFX — один раз на технику за сессию.</summary>
    private void WarnMissingVfxOnce(TechniqueData technique)
    {
        if (technique == null) return;
        if (!warnedMissingVfx.Add(technique.GetInstanceID())) return;

        Debug.LogWarning(
            $"[Cultivation] VFXPrefab не задан для техники «{technique.DisplayName}» — используется процедурный эффект.",
            technique);
    }
}
