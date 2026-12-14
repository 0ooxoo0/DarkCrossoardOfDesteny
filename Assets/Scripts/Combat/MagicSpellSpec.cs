using UnityEngine;

/// <summary>Стихия магии: цвет прицела, иконки и будущие сопротивления.</summary>
public enum MagicElement
{
    Arcane,
    Fire,
    Poison,
    Ice,
    Lightning,
    Wind
}

/// <summary>Что делает постоянная зона: бьёт тиками или вешает постепенный урон.</summary>
public enum MagicZoneMode
{
    TickDamage,
    ApplyDot
}

/// <summary>Как показывать прицел для конкретного способа доставки.</summary>
public enum MagicAimMode
{
    None,
    Crosshair,
    Arc,
    GroundArea
}

/// <summary>
/// Всё, что нужно снаряду/зоне для работы, собранное из AbilityData в момент каста.
/// Отдельная структура, чтобы рантайм-компоненты не зависели от ScriptableObject.
/// </summary>
public struct MagicSpellSpec
{
    public AbilityDelivery Delivery;
    public MagicElement Element;

    public Vector3 AimPoint;
    public Vector3 SpawnPoint;

    /// <summary>Суммарная сила каста. Для зон делится на тики, для DoT — на тики яда.</summary>
    public float Power;
    public float Radius;
    public float Speed;
    public float Lifetime;
    public float HitboxLifetime;

    public float ArcFlightTime;
    public float ArcGravity;

    public float ZoneTickInterval;
    public MagicZoneMode ZoneMode;

    public float DotDuration;
    public float DotTickInterval;
    public bool DotOnHit;

    public bool Homing;
    public Transform Owner;
    public LayerMask Layers;
    /// <summary>Слои физических препятствий для снаряда. 0 — считать все слои.</summary>
    public LayerMask CollisionLayers;
    public GameObject ImpactPrefab;
    public string DamageTag;

    /// <summary>Радиус SphereCast снаряда. Должен совпадать у превью и реального полёта.</summary>
    public float ProjectileCollisionRadius => Mathf.Clamp(Radius * 0.15f, 0.12f, 0.4f);

    /// <summary>Маска столкновений: если дизайнер оставил 0, снаряд не должен летать сквозь стены.</summary>
    public LayerMask ResolveCollisionLayers =>
        CollisionLayers.value != 0 ? CollisionLayers : (LayerMask)~0;

    /// <summary>Команда владельца для фильтра своих целей в полёте и превью.</summary>
    public CombatTeam ResolveOwnerTeam()
    {
        if (Owner == null) return CombatTeam.Neutral;
        IDamageable damageable = Owner.GetComponentInParent<IDamageable>();
        return damageable != null ? damageable.Team : CombatTeam.Neutral;
    }

    /// <summary>Гравитация дуги: 0 — земная, иначе заданное значение.</summary>
    public float ResolveGravity
    {
        get
        {
            if (ArcGravity > 0.01f) return ArcGravity;
            float gravity = Mathf.Abs(Physics.gravity.y);
            return gravity > 0.01f ? gravity : 9.81f;
        }
    }

    /// <summary>Сколько тиков успеет сделать постоянная зона за время жизни.</summary>
    public float ZoneTickCount => Mathf.Max(1f, Lifetime / Mathf.Max(0.1f, ZoneTickInterval));

    /// <summary>Урон одного тика зоны. Для ApplyDot не используется.</summary>
    public float ZoneDamagePerTick => Mathf.Max(0f, Power) / ZoneTickCount;

    /// <summary>Сколько раз тикнет яд на цели.</summary>
    public float DotTickCount => Mathf.Max(1f, DotDuration / Mathf.Max(0.1f, DotTickInterval));

    /// <summary>Урон одного тика яда на одну цель.</summary>
    public float DotDamagePerTick => Mathf.Max(0f, Power) / DotTickCount;

    public MagicAimMode AimMode => ResolveAimMode(Delivery);

    /// <summary>Способ доставки → тип прицела. Одна точка правды для UI и контроллера.</summary>
    public static MagicAimMode ResolveAimMode(AbilityDelivery delivery)
    {
        switch (delivery)
        {
            case AbilityDelivery.Projectile:
            case AbilityDelivery.Impact:
            case AbilityDelivery.Beam:
                return MagicAimMode.Crosshair;
            case AbilityDelivery.Arc:
                return MagicAimMode.Arc;
            case AbilityDelivery.Zone:
                return MagicAimMode.GroundArea;
            default:
                return MagicAimMode.None;
        }
    }
}

/// <summary>Подписи и цвета стихий: один источник для слотов, прицела и подсказок.</summary>
public static class MagicElementInfo
{
    public static Color GetColor(MagicElement element)
    {
        switch (element)
        {
            case MagicElement.Fire: return new Color(1f, 0.43f, 0.12f, 1f);
            case MagicElement.Poison: return new Color(0.42f, 0.95f, 0.32f, 1f);
            case MagicElement.Ice: return new Color(0.42f, 0.85f, 1f, 1f);
            case MagicElement.Lightning: return new Color(1f, 0.9f, 0.3f, 1f);
            case MagicElement.Wind: return new Color(0.68f, 0.95f, 0.9f, 1f);
            default: return new Color(0.62f, 0.52f, 1f, 1f);
        }
    }

    public static string GetDisplayName(MagicElement element)
    {
        switch (element)
        {
            case MagicElement.Fire: return "огонь";
            case MagicElement.Poison: return "яд";
            case MagicElement.Ice: return "лёд";
            case MagicElement.Lightning: return "молния";
            case MagicElement.Wind: return "ветер";
            default: return "тайная магия";
        }
    }
}
