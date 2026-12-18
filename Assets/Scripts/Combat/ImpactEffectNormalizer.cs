using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Тип impact-эффекта: от него зависит масштаб, время жизни и отключаемые тяжёлые узлы.</summary>
public enum ImpactVfxProfile
{
    Impact,
    Critical,
    Kill,
    MagicImpact
}

/// <summary>
/// Нормализация боевых VFX: исходные префабы (Red Impact, Fire Impact, Explosion Bomb)
/// рассчитаны на крупные сцены и на игроке закрывают весь экран. Здесь единая точка
/// правды для масштаба/времени жизни/отключения тяжёлых частиц, плюс чистая логика
/// для EditMode-тестов.
/// </summary>
public static class ImpactEffectNormalizer
{
    public const float ImpactScale = 0.32f;
    public const float CriticalScale = 0.2f;
    public const float KillScale = 1f;
    public const float MagicImpactScale = 0.22f;

    public const float ImpactLifetime = 0.9f;
    public const float CriticalLifetime = 0.7f;
    public const float MagicImpactLifetime = 1.5f;
    public const float KillLifetimeDefault = 2f;

    private static readonly string[] ImpactDisabled = { "ImpactSmoke" };
    private static readonly string[] CriticalDisabled =
    {
        "ImpactGlow", "ImpactGlowLight", "ImpactFlare", "ImpactSmoke"
    };
    private static readonly string[] MagicDisabled =
    {
        "ImpactGlow", "ImpactGlowLight", "ImpactFlare", "ImpactSmoke",
        "Glow", "ShockwaveDistortion"
    };
    private static readonly string[] NoneDisabled = Array.Empty<string>();

    /// <summary>Выбор профиля по тем же правилам, что и выбор префаба в CombatFeedback.</summary>
    public static ImpactVfxProfile ResolveProfile(bool isCritical, bool isKilled,
        bool hasCriticalPrefab, bool hasKillPrefab)
    {
        if (isCritical && hasCriticalPrefab) return ImpactVfxProfile.Critical;
        if (isKilled && hasKillPrefab) return ImpactVfxProfile.Kill;
        return ImpactVfxProfile.Impact;
    }

    public static float ResolveScale(ImpactVfxProfile profile)
    {
        switch (profile)
        {
            case ImpactVfxProfile.Critical: return CriticalScale;
            case ImpactVfxProfile.Kill: return KillScale;
            case ImpactVfxProfile.MagicImpact: return MagicImpactScale;
            default: return ImpactScale;
        }
    }

    public static float ResolveLifetime(ImpactVfxProfile profile, float configuredLifetime)
    {
        switch (profile)
        {
            case ImpactVfxProfile.Critical:
                return CriticalLifetime;
            case ImpactVfxProfile.Impact:
                return ImpactLifetime;
            case ImpactVfxProfile.MagicImpact:
                return MagicImpactLifetime;
            case ImpactVfxProfile.Kill:
                return Mathf.Clamp(configuredLifetime > 0f ? configuredLifetime : KillLifetimeDefault, 1f, 3f);
            default:
                return Mathf.Clamp(configuredLifetime > 0f ? configuredLifetime : ImpactLifetime, 0.5f, 3f);
        }
    }

    /// <summary>Имена дочерних объектов, которые отключаются для профиля.</summary>
    public static IReadOnlyList<string> GetDisabledChildren(ImpactVfxProfile profile)
    {
        switch (profile)
        {
            case ImpactVfxProfile.Critical: return CriticalDisabled;
            case ImpactVfxProfile.MagicImpact: return MagicDisabled;
            case ImpactVfxProfile.Impact: return ImpactDisabled;
            default: return NoneDisabled;
        }
    }

    /// <summary>
    /// Применяет профиль к уже созданному экземпляру префаба: масштаб, отключение тяжёлых
    /// дочерних эффектов и возврат времени жизни для Destroy.
    /// </summary>
    public static float Apply(GameObject instance, ImpactVfxProfile profile, float configuredLifetime = KillLifetimeDefault)
    {
        if (instance == null) return 0.5f;

        Transform root = instance.transform;
        float scale = ResolveScale(profile);
        if (scale > 0f && !Mathf.Approximately(scale, 1f))
            root.localScale = root.localScale * scale;

        IReadOnlyList<string> disabled = GetDisabledChildren(profile);
        for (int i = 0; i < disabled.Count; i++)
        {
            string childName = disabled[i];
            if (!string.IsNullOrEmpty(childName)) DisableByName(root, childName);
        }

        return ResolveLifetime(profile, configuredLifetime);
    }

    /// <summary>Взрыв снаряда/магии: локальный эффект без 9-метрового глоу и полноэкранной вспышки.</summary>
    public static float ApplyMagicImpact(GameObject instance)
    {
        return Apply(instance, ImpactVfxProfile.MagicImpact);
    }

    private static void DisableByName(Transform root, string targetName)
    {
        Transform[] all = root.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < all.Length; i++)
        {
            Transform child = all[i];
            if (child == null || child == root) continue;
            if (child.name != targetName) continue;

            child.gameObject.SetActive(false);
        }
    }
}
