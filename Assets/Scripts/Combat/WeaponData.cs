using System.Collections.Generic;
using UnityEngine;

public enum WeaponType
{
    Any,
    Fists,
    Sword
}

[CreateAssetMenu(menuName = "Combat/Weapon Data", fileName = "NewWeapon")]
public class WeaponData : ScriptableObject
{
    [Header("Identity")]
    public string weaponId;
    public string displayName;

    [Header("Animation")]
    [Tooltip("Устаревший override-контроллер. Не применяется: используется единый PlayerCombat.controller (WeaponMode) и слои каста CastAim/Cast.")]
    public AnimatorOverrideController animatorOverride;
    public WeaponType type;

    [Tooltip("true — хитбокс переключают AnimationEvent; false — PlayerController по normalizedTime. Два источника одновременно не работают.")]
    public bool useAnimationEvents = true;

    [Header("Abilities")]
    public List<AbilityData> abilities = new List<AbilityData>();

    [Header("Damage")]
    [Tooltip("Урон за одно попадание этим оружием. Используется CombatHitbox.")]
    [Min(0f)] public float damage = 15f;
    [Tooltip("Сейчас используется только первый тег (по умолчанию DammageObject). Список оставлен для расширения.")]
    public List<string> damageTags = new List<string> { "DammageObject" };

    [Header("Visual")]
    public GameObject weaponModelPrefab;
    public Vector3 weaponLocalPosition;
    public Vector3 weaponLocalEulerAngles;
    public Vector3 weaponLocalScale = Vector3.one;

    [Header("Grip Calibration")]
    [Tooltip("Включить калибровку хвата/лезвия по полям ниже (для мечей). Иначе используются старые weaponLocal*/hitbox*.")]
    public bool useGripCalibration;
    [Tooltip("Точка хвата в локальных координатах модели (центр рукояти).")]
    public Vector3 gripPointLocal;
    [Tooltip("Смещение модели в пространстве кисти после выравнивания лезвия.")]
    public Vector3 gripLocalPosition;
    [Tooltip("Дополнительный поворот модели (Euler) в локальных осях модели.")]
    public Vector3 gripLocalEulerAngles;
    public Vector3 gripLocalScale = Vector3.one;
    [Tooltip("Ось лезвия в локальных координатах модели (у SM_Wep_Sword_01 — +Y).")]
    public Vector3 bladeAxis = Vector3.up;
    [Tooltip("Ось гарды/плоскости клинка в локальных координатах модели.")]
    public Vector3 guardAxis = Vector3.right;
    [Tooltip("Начало клинка (гарда) в локальных координатах модели.")]
    public Vector3 bladeBaseLocal = new Vector3(0f, 0.14f, 0f);
    [Min(0.05f)] public float bladeLength = 1.15f;
    [Min(0.01f)] public float bladeRadius = 0.075f;
    [Tooltip("Дополнительное смещение хитбокса в локальных координатах модели.")]
    public Vector3 hitboxLocalOffset;

    [Header("Sword Hitbox (legacy fallback)")]
    public Vector3 hitboxLocalPosition;
    public Vector3 hitboxLocalEulerAngles;
    public Vector3 hitboxSize = new Vector3(0.15f, 0.15f, 1.2f);

    // Первый непустой тег списка. Поведение сейчас прежнее: только DammageObject.
    public string PrimaryDamageTag
    {
        get
        {
            if (damageTags != null)
            {
                for (int i = 0; i < damageTags.Count; i++)
                {
                    if (!string.IsNullOrWhiteSpace(damageTags[i]))
                        return damageTags[i];
                }
            }

            return "DammageObject";
        }
    }
}
