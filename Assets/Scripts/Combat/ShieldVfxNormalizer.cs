using UnityEngine;

/// <summary>
/// Нормализация Self-VFX щитов: префабы щитов рассчитаны на крупные масштабы
/// (Parent ×5, WaterSphere ×7.5, коллайдеры у SciFi), поэтому вокруг игрока
/// они приводятся к диаметру ~1.4 м: масштаб по таблице/замерам, коллайдеры
/// выключаются, свет ослабляется, частицы ограничиваются.
/// </summary>
public static class ShieldVfxNormalizer
{
    public const float TargetDiameter = 1.45f;
    public const float ShieldHeight = 1.05f;
    public const int MaxParticlesPerSystem = 300;
    public const float MaxLightIntensity = 0.8f;

    private struct Preset
    {
        public string Name;
        public float Scale;
        public Preset(string name, float scale) { Name = name; Scale = scale; }
    }

    private static readonly Preset[] Presets =
    {
        new Preset("Fire Shield", 0.25f),
        new Preset("Sand Shield", 0.27f),
        new Preset("SciFi Shield", 0.22f),
        new Preset("SciFi Shield 2", 0.5f),
        new Preset("Water Shield", 0.14f)
    };

    public static bool TryGetPresetScale(string prefabName, out float scale)
    {
        scale = 0f;
        if (string.IsNullOrEmpty(prefabName)) return false;

        string clean = prefabName.Replace("(Clone)", string.Empty).Trim();
        for (int i = 0; i < Presets.Length; i++)
        {
            if (string.Equals(clean, Presets[i].Name, System.StringComparison.OrdinalIgnoreCase))
            {
                scale = Presets[i].Scale;
                return true;
            }
        }

        return false;
    }

    /// <summary>Масштаб щита: по таблице известных префабов, иначе авто по диаметру bounds.</summary>
    public static float ResolveScale(string prefabName, float measuredDiameter = 0f)
    {
        if (TryGetPresetScale(prefabName, out float preset)) return preset;
        if (measuredDiameter > 0.05f)
            return Mathf.Clamp(TargetDiameter / measuredDiameter, 0.05f, 1.5f);
        return 0.25f;
    }

    /// <summary>Максимальный габарит рендереров экземпляра в мировых единицах.</summary>
    public static float MeasureDiameter(GameObject root)
    {
        if (root == null) return 0f;
        Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
        if (renderers.Length == 0) return 0f;

        bool hasBounds = false;
        Bounds bounds = default;
        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer renderer = renderers[i];
            if (renderer == null) continue;
            if (!hasBounds)
            {
                bounds = renderer.bounds;
                hasBounds = true;
            }
            else
            {
                bounds.Encapsulate(renderer.bounds);
            }
        }

        if (!hasBounds) return 0f;
        Vector3 size = bounds.size;
        return Mathf.Max(size.x, size.y, size.z);
    }

    public static void Normalize(GameObject root, float scale)
    {
        if (root == null) return;

        float safeScale = Mathf.Clamp(scale, 0.05f, 1.5f);
        root.transform.localScale = Vector3.one * safeScale;

        Collider[] colliders = root.GetComponentsInChildren<Collider>(true);
        for (int i = 0; i < colliders.Length; i++)
        {
            Collider collider = colliders[i];
            if (collider != null) collider.enabled = false;
        }

        Rigidbody[] bodies = root.GetComponentsInChildren<Rigidbody>(true);
        for (int i = 0; i < bodies.Length; i++)
        {
            Rigidbody body = bodies[i];
            if (body == null) continue;
            body.isKinematic = true;
            body.useGravity = false;
            body.detectCollisions = false;
        }

        Light[] lights = root.GetComponentsInChildren<Light>(true);
        for (int i = 0; i < lights.Length; i++)
        {
            Light light = lights[i];
            if (light == null) continue;
            light.intensity = Mathf.Min(light.intensity, MaxLightIntensity);
            light.shadows = LightShadows.None;
        }

        ParticleSystem[] systems = root.GetComponentsInChildren<ParticleSystem>(true);
        for (int i = 0; i < systems.Length; i++)
        {
            ParticleSystem system = systems[i];
            if (system == null) continue;
            ParticleSystem.MainModule main = system.main;
            main.maxParticles = Mathf.Min(Mathf.Max(1, main.maxParticles), MaxParticlesPerSystem);
            main.stopAction = ParticleSystemStopAction.None;
        }
    }
}
