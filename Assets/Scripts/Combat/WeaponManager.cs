using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Экипировка оружия: модель в правой руке, активный хитбокс и передача способностей.
/// Один Animator Controller используется и для меча, и для кулаков;
/// переключение делает параметр WeaponMode (0 = кулаки, 1 = меч).
/// </summary>
public class WeaponManager : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private Animator animator;
    [SerializeField] private PlayerController playerController;
    [SerializeField] private AbilitySystem abilitySystem;

    [Header("Fists")]
    [SerializeField] private Weapon fistWeapon;

    [Header("Animation")]
    [Tooltip("Базовый контроллер. Если пусто — берётся текущий контроллер Animator.")]
    [SerializeField] private RuntimeAnimatorController baseController;
    [Tooltip("Клип, который временно заменяется клипом каста из AbilitySystem.")]
    [SerializeField] private AnimationClip baseAttackClip;
    [SerializeField] private string weaponModeParam = "WeaponMode";

    [Header("Sword")]
    [SerializeField] private Transform rightHand;

    [Header("Start")]
    [SerializeField] private WeaponData startingWeapon;

    [Header("Critical Hits")]
    [Tooltip("Шанс критического удара игрока (0..1).")]
    [SerializeField, Range(0f, 1f)] private float criticalChance = 0.3f;
    [Tooltip("Множитель урона критического удара.")]
    [SerializeField, Min(1f)] private float criticalDamageMultiplier = 2f;

    public WeaponData CurrentWeapon => currentWeapon;
    public GameObject WeaponModelInstance => weaponModelInstance;
    public Transform RightHand => rightHand;
    public Animator Animator => animator;
    public CombatHitbox SwordHitbox => swordHitbox;
    public bool WeaponVisualHidden => weaponVisualHidden;

    public event Action<WeaponData> OnWeaponEquipped;

    public bool UseAnimationEvents => currentWeapon != null && currentWeapon.useAnimationEvents;

    public bool SuppressHitbox
    {
        get => suppressHitbox;
        set
        {
            suppressHitbox = value;
            if (suppressHitbox) ApplyHitbox(false);
        }
    }

    private Garderob[] garderobs;
    private WeaponData currentWeapon;
    private GameObject weaponModelInstance;
    private CombatHitbox swordHitbox;
    private CombatHitbox fistHitbox;
    private AnimatorOverrideController castOverrideInstance;
    private Coroutine castRestoreRoutine;
    private bool suppressHitbox;
    private bool weaponVisualHidden;
    private float playerDamageMultiplier = 1f;
    private float? techniqueDamage;
    private WeaponData fistsWeaponData;

    /// <summary>Сила текущей техники: переживает пересоздание модели оружия внутри каста.</summary>
    private float? TechniqueDamage => techniqueDamage;

    private void Awake()
    {
        if (animator == null) animator = GetComponent<Animator>();
        if (playerController == null) playerController = GetComponent<PlayerController>();
        if (abilitySystem == null) abilitySystem = GetComponent<AbilitySystem>();

        if (animator != null && animator.runtimeAnimatorController != null)
            baseController = animator.runtimeAnimatorController;

        if (baseAttackClip == null)
            baseAttackClip = FindClipByName(baseController, "Left Jab");
        if (baseAttackClip == null)
            baseAttackClip = FindClipByName(baseController, "Normal Attack 1");

        if (rightHand == null && animator != null)
            rightHand = animator.GetBoneTransform(HumanBodyBones.RightHand);

        if (fistWeapon == null) fistWeapon = FindFistWeapon();
        if (fistWeapon != null)
        {
            fistHitbox = fistWeapon.GetComponent<CombatHitbox>();
            if (fistHitbox == null)
                fistHitbox = fistWeapon.gameObject.AddComponent<CombatHitbox>();
            fistHitbox.DamageMultiplier = playerDamageMultiplier;
            ApplyCritical(fistHitbox);
        }

        EnsureFistRigidbody();
    }

    private void Start()
    {
        garderobs = FindObjectsByType<Garderob>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        foreach (Garderob garderob in garderobs)
        {
            if (garderob != null) garderob.OnWeaponChanged += EquipWeapon;
        }

        if (startingWeapon == null)
        {
            startingWeapon = ScriptableObject.CreateInstance<WeaponData>();
            startingWeapon.type = WeaponType.Fists;
            startingWeapon.damage = 12f;
            startingWeapon.useAnimationEvents = true;
        }

        if (startingWeapon.type == WeaponType.Fists) fistsWeaponData = startingWeapon;

        if (currentWeapon == null) EquipWeapon(startingWeapon);
    }

    /// <summary>
    /// Возвращает в руки оружие без предмета (кулаки). Используется при снятии
    /// оружия из слота экипировки и мостом инвентаря.
    /// </summary>
    public void EquipUnarmed()
    {
        if (fistsWeaponData == null)
        {
            if (startingWeapon != null && startingWeapon.type == WeaponType.Fists)
                fistsWeaponData = startingWeapon;
            else if (currentWeapon != null && currentWeapon.type == WeaponType.Fists)
                fistsWeaponData = currentWeapon;
            else
            {
                fistsWeaponData = ScriptableObject.CreateInstance<WeaponData>();
                fistsWeaponData.name = "Fists (Runtime)";
                fistsWeaponData.type = WeaponType.Fists;
                fistsWeaponData.damage = 12f;
                fistsWeaponData.useAnimationEvents = true;
            }
        }

        EquipWeapon(fistsWeaponData);
    }

    private void OnDestroy()
    {
        if (garderobs != null)
        {
            foreach (Garderob garderob in garderobs)
            {
                if (garderob != null) garderob.OnWeaponChanged -= EquipWeapon;
            }
        }

        if (castRestoreRoutine != null)
        {
            StopCoroutine(castRestoreRoutine);
            castRestoreRoutine = null;
        }

        DestroyCastOverride();
        ClearWeaponModel();
    }

    public void EquipWeapon(WeaponData weapon)
    {
        if (weapon == null) return;
        if (currentWeapon == weapon) return;

        if (castRestoreRoutine != null)
        {
            StopCoroutine(castRestoreRoutine);
            castRestoreRoutine = null;
        }

        RestoreWeaponController();
        DestroyCastOverride();
        if (abilitySystem != null) abilitySystem.CancelCurrentAbility();

        currentWeapon = weapon;
        if (weapon.type == WeaponType.Fists) fistsWeaponData = weapon;

        // Один контроллер на оба оружия: Animator сам выбирает ветку атак.
        if (animator != null)
            animator.SetInteger(weaponModeParam, weapon.type == WeaponType.Sword ? 1 : 0);

        ClearWeaponModel();

        if (weapon.type == WeaponType.Sword)
        {
            CreateSword(weapon);
            if (weaponModelInstance != null && weaponVisualHidden) weaponModelInstance.SetActive(false);
            if (fistWeapon != null) fistWeapon.gameObject.SetActive(false);
        }
        else
        {
            if (fistWeapon != null)
            {
                fistWeapon.SetHitboxActive(false);
                fistWeapon.gameObject.SetActive(!weaponVisualHidden);
                EnsureFistRigidbody();

                if (fistHitbox != null)
                {
                    fistHitbox.Configure(weapon.damage, CombatTeam.Player, transform);
                    fistHitbox.DamageMultiplier = playerDamageMultiplier;
                    ApplyCritical(fistHitbox);
                }
            }
        }

        if (abilitySystem != null) abilitySystem.SetAbilities(weapon.abilities);

        ApplyHitbox(false);
        if (playerController != null) playerController.ResetHitboxState();

        OnWeaponEquipped?.Invoke(weapon);
    }

    /// <summary>
    /// fromAnimationEvent = true только из PlayerController/AnimationEventRelay.
    /// Флаг useAnimationEvents решает, какой источник управляет хитбоксом.
    /// </summary>
    /// <summary>
    /// Скрывает/показывает модель оружия и кулаки (медитация, катсцены). Хитбокс при скрытии
    /// выключается; состояние сохраняется при смене оружия до повторного вызова.
    /// </summary>
    public void SetWeaponVisualVisible(bool visible)
    {
        weaponVisualHidden = !visible;

        if (weaponModelInstance != null)
            weaponModelInstance.SetActive(visible);

        bool sword = currentWeapon != null && currentWeapon.type == WeaponType.Sword;
        if (fistWeapon != null)
        {
            if (!visible || sword)
            {
                fistWeapon.SetHitboxActive(false);
                fistWeapon.gameObject.SetActive(false);
            }
            else
            {
                fistWeapon.gameObject.SetActive(true);
            }
        }

        if (!visible) ApplyHitbox(false);
    }

    public void SetHitboxActive(bool active, bool fromAnimationEvent = false)
    {
        if (suppressHitbox)
        {
            ApplyHitbox(false);
            return;
        }

        if (currentWeapon != null && currentWeapon.useAnimationEvents != fromAnimationEvent)
            return;

        if (currentWeapon == null && fromAnimationEvent)
            return;

        ApplyHitbox(active);
    }

    public void EnableHitbox()
    {
        SetHitboxActive(true, true);
    }

    /// <summary>Временная замена урона активного хитбокса (сила техники). null — урон оружия.</summary>
    public void SetDamageOverride(float? value)
    {
        techniqueDamage = value;
        if (fistHitbox != null) fistHitbox.SetDamageOverride(value);
        if (swordHitbox != null) swordHitbox.SetDamageOverride(value);
    }

    /// <summary>Открыто ли окно удара: нужно технике, чтобы дождаться попадания.</summary>
    public bool IsHitboxActive =>
        (fistHitbox != null && fistHitbox.IsActive) || (swordHitbox != null && swordHitbox.IsActive);

    /// <summary>Множитель урона оружия от пассивов. Override техники не затрагивает.</summary>
    public float PlayerDamageMultiplier
    {
        get => playerDamageMultiplier;
        set
        {
            playerDamageMultiplier = Mathf.Max(0f, value);
            if (fistHitbox != null) fistHitbox.DamageMultiplier = playerDamageMultiplier;
            if (swordHitbox != null) swordHitbox.DamageMultiplier = playerDamageMultiplier;
        }
    }

    public void DisableHitbox()
    {
        SetHitboxActive(false, true);
    }

    /// <summary>
    /// Временно заменяет боевой клип клипом каста и запускает атаку.
    /// </summary>
    public bool PlayCastAnimation(AnimationClip clip)
    {
        if (clip == null || animator == null || playerController == null) return false;

        if (baseAttackClip == null)
            baseAttackClip = FindClipByName(baseController, "Left Jab");

        if (baseAttackClip == null)
        {
            Debug.LogWarning("[WeaponManager] В контроллере нет клипа Left Jab / Normal Attack 1 для каста.");
            return false;
        }

        if (castRestoreRoutine != null)
        {
            StopCoroutine(castRestoreRoutine);
            castRestoreRoutine = null;
        }

        // Один кэшированный override на все касты: не создаём новый контроллер каждый раз.
        if (baseController == null) baseController = animator.runtimeAnimatorController;
        if (baseController == null) return false;
        if (castOverrideInstance == null)
            castOverrideInstance = new AnimatorOverrideController(baseController);

        castOverrideInstance[baseAttackClip] = clip;
        animator.runtimeAnimatorController = castOverrideInstance;

        if (!playerController.PlayAttackAnimation())
        {
            RestoreWeaponController();
            return false;
        }

        castRestoreRoutine = StartCoroutine(RestoreAfterCast(clip.length / 1.25f + 0.15f));
        return true;
    }

    private IEnumerator RestoreAfterCast(float delay)
    {
        yield return new WaitForSeconds(delay);

        RestoreWeaponController();
        ApplyHitbox(false);

        if (playerController != null)
        {
            playerController.ResetHitboxState();
            playerController.ResumeMovement();
        }

        castRestoreRoutine = null;
    }

    private void RestoreWeaponController()
    {
        if (animator == null) return;
        if (baseController != null) animator.runtimeAnimatorController = baseController;
    }

    private void DestroyCastOverride()
    {
        if (castOverrideInstance == null) return;
        Destroy(castOverrideInstance);
        castOverrideInstance = null;
    }

    private void ApplyHitbox(bool active)
    {
        bool swordActive = currentWeapon != null && currentWeapon.type == WeaponType.Sword;

        if (fistWeapon != null)
        {
            bool fistActive = !swordActive && active;
            fistWeapon.SetHitboxActive(fistActive);
            if (fistHitbox != null) fistHitbox.SetActive(fistActive);
        }

        if (swordHitbox != null)
            swordHitbox.SetActive(swordActive && active);
    }

    private void CreateSword(WeaponData weapon)
    {
        if (weapon.weaponModelPrefab == null || rightHand == null)
        {
            Debug.LogWarning("[WeaponManager] Не задана модель меча или кость правой руки.");
            return;
        }

        weaponModelInstance = Instantiate(weapon.weaponModelPrefab, rightHand);
        if (weapon.useGripCalibration)
        {
            // Ось лезвия — вдоль кисти (кисть → костяшки), гарда — по линии костяшек:
            // рукоять ложится в ладонь, клинок смотрит по направлению удара.
            Vector3 bladeDirection = ResolveHandBladeDirection(rightHand);
            Vector3 guardDirection = ResolveHandGuardDirection(rightHand, bladeDirection);
            // Направления кисти — мировые; модель же дочерняя к rightHand, поэтому
            // переводим их в локальное пространство кисти до расчёта позы.
            WeaponGripMath.ComputeModelPoseForHand(weapon, rightHand, bladeDirection, guardDirection,
                out Vector3 localPosition, out Quaternion localRotation, out Vector3 localScale);
            weaponModelInstance.transform.localPosition = localPosition;
            weaponModelInstance.transform.localRotation = localRotation;
            weaponModelInstance.transform.localScale = localScale;
        }
        else
        {
            weaponModelInstance.transform.localPosition = weapon.weaponLocalPosition;
            weaponModelInstance.transform.localEulerAngles = weapon.weaponLocalEulerAngles;
            weaponModelInstance.transform.localScale = weapon.weaponLocalScale;
        }

        foreach (Collider modelCollider in weaponModelInstance.GetComponentsInChildren<Collider>(true))
            modelCollider.enabled = false;

        GameObject hitboxObject = new GameObject(weapon.useGripCalibration ? "BladeHitbox" : "Hitbox");
        hitboxObject.transform.SetParent(weaponModelInstance.transform, false);

        BoxCollider box = hitboxObject.AddComponent<BoxCollider>();
        box.isTrigger = true;
        box.enabled = false;
        if (weapon.useGripCalibration)
        {
            hitboxObject.transform.localPosition = WeaponGripMath.ComputeBladeCenterLocal(weapon);
            hitboxObject.transform.localRotation = WeaponGripMath.ComputeHitboxLocalRotation(weapon);
            box.size = WeaponGripMath.ComputeHitboxSize(weapon);
        }
        else
        {
            hitboxObject.transform.localPosition = weapon.hitboxLocalPosition;
            hitboxObject.transform.localEulerAngles = weapon.hitboxLocalEulerAngles;
            box.size = weapon.hitboxSize;
        }

        TrySetTag(hitboxObject, weapon.PrimaryDamageTag);

        Rigidbody body = hitboxObject.AddComponent<Rigidbody>();
        body.isKinematic = true;
        body.useGravity = false;

        swordHitbox = hitboxObject.AddComponent<CombatHitbox>();
        swordHitbox.Configure(weapon.damage, CombatTeam.Player, transform);
        swordHitbox.DamageMultiplier = playerDamageMultiplier;
        ApplyCritical(swordHitbox);
        if (TechniqueDamage.HasValue) swordHitbox.SetDamageOverride(TechniqueDamage);
        swordHitbox.SetActive(false);
    }

    /// <summary>Переносит параметры крита игрока на хитбокс оружия или кулаков.</summary>
    private void ApplyCritical(CombatHitbox hitbox)
    {
        if (hitbox == null) return;
        hitbox.ConfigureCritical(criticalChance, criticalDamageMultiplier);
    }

    /// <summary>
    /// Направление лезвия в системе кисти: от запястья к костяшкам (или от локтя
    /// к запястью), fallback — forward кисти. Не зависит от локальных осей кости.
    /// </summary>
    private Vector3 ResolveHandBladeDirection(Transform hand)
    {
        if (hand == null) return Vector3.forward;
        if (animator != null)
        {
            Transform knuckle = animator.GetBoneTransform(HumanBodyBones.RightMiddleProximal);
            if (knuckle != null)
            {
                Vector3 toKnuckle = knuckle.position - hand.position;
                if (toKnuckle.sqrMagnitude > 0.000001f) return toKnuckle.normalized;
            }

            Transform forearm = animator.GetBoneTransform(HumanBodyBones.RightLowerArm);
            if (forearm != null)
            {
                Vector3 along = hand.position - forearm.position;
                if (along.sqrMagnitude > 0.000001f) return along.normalized;
            }
        }

        Vector3 forward = hand.forward;
        if (forward.sqrMagnitude < 0.000001f) forward = transform.forward;
        return forward.sqrMagnitude > 0.000001f ? forward.normalized : Vector3.forward;
    }

    /// <summary>Направление гарды в системе кисти: линия костяшек (указательный → мизинец).</summary>
    private Vector3 ResolveHandGuardDirection(Transform hand, Vector3 bladeDirection)
    {
        if (animator != null && hand != null)
        {
            Transform index = animator.GetBoneTransform(HumanBodyBones.RightIndexProximal);
            Transform little = animator.GetBoneTransform(HumanBodyBones.RightLittleProximal);
            if (index != null && little != null)
            {
                Vector3 line = index.position - little.position;
                line -= bladeDirection * Vector3.Dot(line, bladeDirection);
                if (line.sqrMagnitude > 0.000001f) return line.normalized;
            }
        }

        Vector3 right = hand != null ? hand.right : transform.right;
        right -= bladeDirection * Vector3.Dot(right, bladeDirection);
        if (right.sqrMagnitude < 0.000001f) right = Vector3.Cross(bladeDirection, Vector3.up);
        if (right.sqrMagnitude < 0.000001f) right = Vector3.right;
        return right.normalized;
    }

    private void ClearWeaponModel()
    {
        swordHitbox = null;
        if (weaponModelInstance == null) return;

        if (Application.isPlaying) Destroy(weaponModelInstance);
        else DestroyImmediate(weaponModelInstance);
        weaponModelInstance = null;
    }

    private void EnsureFistRigidbody()
    {
        if (fistWeapon == null) return;
        if (fistWeapon.GetComponent<Rigidbody>() != null) return;

        Rigidbody body = fistWeapon.gameObject.AddComponent<Rigidbody>();
        body.isKinematic = true;
        body.useGravity = false;
    }

    private Weapon FindFistWeapon()
    {
        Weapon[] weapons = GetComponentsInChildren<Weapon>(true);
        Weapon fallback = null;

        foreach (Weapon candidate in weapons)
        {
            if (candidate == null) continue;
            if (fallback == null) fallback = candidate;
            if (candidate.CompareTag("DammageObject")) return candidate;
        }

        return fallback;
    }

    private static AnimationClip FindClipByName(RuntimeAnimatorController controller, string clipName)
    {
        if (controller == null) return null;

        foreach (AnimationClip clip in controller.animationClips)
        {
            if (clip != null && clip.name == clipName) return clip;
        }

        return null;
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
            Debug.LogWarning("[WeaponManager] Тег не объявлен в Tag Manager: " + tagName +
                             ". Хитбокс останется Untagged.");
        }
    }
}
