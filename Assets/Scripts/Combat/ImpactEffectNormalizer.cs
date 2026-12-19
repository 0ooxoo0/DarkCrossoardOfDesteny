using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Тип impact-эффекта: от него зависит масштаб, время жизни и отключаемые тяжёлые узлы.</summary>
public enum ImpactVfxProfile
{
    Impact,
    Critical,
    Kill,
    MagicImpact,
    Explosion,
    ExplosionBomb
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
    public const float ExplosionScale = 0.33f;
    public const float ExplosionBombScale = 0.28f;

    public const float ImpactLifetime = 0.9f;
    public const float CriticalLifetime = 0.7f;
    public const float MagicImpactLifetime = 1.5f;
    public const float ExplosionLifetime = 2.7f;
    public const float ExplosionBombLifetime = 2.3f;
    public const float KillLifetimeDefault = 2f;
    public const int ExplosionMaxParticlesPerSystem = 120;
    public const int CriticalMaxParticlesPerSystem = 300;
    public const float CriticalMaxLightIntensity = 1.5f;
    public const float CriticalMaxLightRange = 6f;

    private static readonly string[] ImpactDisabled = { "ImpactSmoke" };
    private static readonly string[] CriticalDisabled =
    {
        "ImpactGlow", "ImpactGlowLight", "ImpactFlare", "ImpactSmoke",
        "FadeLight", "Parent", "ImpactGlowSphere", "GlowSphere"
    };
    private static readonly string[] MagicDisabled =
    {
        "ImpactGlow", "ImpactGlowLight", "ImpactFlare", "ImpactSmoke",
        "Glow", "ShockwaveDistortion"
    };
    private static readonly string[] ExplosionDisabled =
    {
        "FaintOrange", "Burnmark", "Burnmark2", "Distort", "SmokeVerticalToon", "SmokeSideToon"
    };
    private static readonly string[] ExplosionBombDisabled =
    {
        "Glow", "GlowSphere", "Burnmark", "LateSmoke", "SmokeSide", "SmokeTop",
        "ShockwaveDistortion", "FadeLight", "Parent"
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
            case ImpactVfxProfile.Explosion: return ExplosionScale;
            case ImpactVfxProfile.ExplosionBomb: return ExplosionBombScale;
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
            case ImpactVfxProfile.Explosion:
                return ExplosionLifetime;
            case ImpactVfxProfile.ExplosionBomb:
                return ExplosionBombLifetime;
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
            case ImpactVfxProfile.Explosion: return ExplosionDisabled;
            case ImpactVfxProfile.ExplosionBomb: return ExplosionBombDisabled;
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

        if (profile == ImpactVfxProfile.Critical || profile == ImpactVfxProfile.ExplosionBomb)
        {
            // Крит и компактный взрыв не должны оставлять яркий свет (intensity 5/range 15)
            // и тяжёлые системы частиц (например, Parent/GlowSphere на 1000 частиц).
            DisableLightsExceeding(root, CriticalMaxLightIntensity, CriticalMaxLightRange);
            if (profile == ImpactVfxProfile.Critical)
                DisableHeavyParticles(root, CriticalMaxParticlesPerSystem);
        }

        if (profile == ImpactVfxProfile.Explosion || profile == ImpactVfxProfile.ExplosionBomb)
            ClampParticles(root, ExplosionMaxParticlesPerSystem);

        return ResolveLifetime(profile, configuredLifetime);
    }

    private static void DisableLightsExceeding(Transform root, float maxIntensity, float maxRange)
    {
        Light[] lights = root.GetComponentsInChildren<Light>(true);
        for (int i = 0; i < lights.Length; i++)
        {
            Light light = lights[i];
            if (light == null) continue;
            if (light.intensity > maxIntensity || light.range > maxRange)
                light.gameObject.SetActive(false);
        }
    }

    private static void DisableHeavyParticles(Transform root, int maxParticles)
    {
        ParticleSystem[] systems = root.GetComponentsInChildren<ParticleSystem>(true);
        for (int i = 0; i < systems.Length; i++)
        {
            ParticleSystem system = systems[i];
            if (system == null) continue;
            if (system.main.maxParticles > Mathf.Max(1, maxParticles))
                system.gameObject.SetActive(false);
        }
    }

    /// <summary>
    /// Взрыв снаряда/магии: локальный эффект без 9-метрового глоу и полноэкранной вспышки.
    /// Toon Explosion и Explosion Bomb получают собственные компактные профили (3–4 м / 2–3 с).
    /// </summary>
    public static float ApplyMagicImpact(GameObject instance)
    {
        if (instance != null)
        {
            string name = instance.name ?? string.Empty;
            if (name.IndexOf("Toon Explosion", StringComparison.OrdinalIgnoreCase) >= 0)
                return Apply(instance, ImpactVfxProfile.Explosion);
            if (name.IndexOf("Explosion Bomb", StringComparison.OrdinalIgnoreCase) >= 0)
                return Apply(instance, ImpactVfxProfile.ExplosionBomb);
        }

        return Apply(instance, ImpactVfxProfile.MagicImpact);
    }

    /// <summary>Ограничивает частицы каждого PS взрыва, чтобы 12–15 тысяч частиц не заливали экран.</summary>
    private static void ClampParticles(Transform root, int maxPerSystem)
    {
        ParticleSystem[] systems = root.GetComponentsInChildren<ParticleSystem>(true);
        for (int i = 0; i < systems.Length; i++)
        {
            ParticleSystem system = systems[i];
            if (system == null) continue;
            ParticleSystem.MainModule main = system.main;
            main.maxParticles = Mathf.Min(Mathf.Max(1, main.maxParticles), Mathf.Max(1, maxPerSystem));
            main.stopAction = ParticleSystemStopAction.None;
        }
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
