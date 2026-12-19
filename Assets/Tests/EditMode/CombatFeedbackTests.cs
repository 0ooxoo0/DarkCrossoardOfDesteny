using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Боевой фидбек: хит-стоп обязан заканчиваться и не ломать паузу.
/// </summary>
public class CombatFeedbackTests
{
    private const string GameScenePath = "Assets/Scenes/Game.unity";
    private const string PlayerPrefabPath = "Assets/Player.prefab";

    private float savedTimeScale;
    private CombatFeedback feedback;

    [OneTimeSetUp]
    public void OneTimeSetUp()
    {
        EditorSceneManager.OpenScene(GameScenePath, OpenSceneMode.Single);
    }

    [SetUp]
    public void SetUp()
    {
        savedTimeScale = Time.timeScale;
        Time.timeScale = 1f;

        feedback = Object.FindFirstObjectByType<CombatFeedback>();
        Assert.That(feedback, Is.Not.Null, "В сцене Game нет CombatFeedback — фидбек удара не подключён.");

        // В EditMode Unity не вызывает OnEnable — входим тем же путём, что и игра.
        feedback.EnsureInitialized();
        feedback.ResetHitStopForTests();
    }

    [TearDown]
    public void TearDown()
    {
        Time.timeScale = savedTimeScale;
    }

    [Test]
    public void PlayerPrefab_ProvidesImpactEffects()
    {
        GameObject root = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
        Assert.That(root, Is.Not.Null, "Не найден префаб игрока: " + PlayerPrefabPath);

        CombatFeedback prefabFeedback = root.GetComponent<CombatFeedback>();
        Assert.That(prefabFeedback, Is.Not.Null, "На префабе игрока нет CombatFeedback.");

        var serialized = new UnityEditor.SerializedObject(prefabFeedback);
        Assert.That(serialized.FindProperty("impactEffect").objectReferenceValue, Is.Not.Null,
            "Не задан префаб impact-эффекта: удары не будут искрить.");
    }

    [Test]
    public void PlayerPrefab_DisablesFullscreenFlash_KeepsShortHitStopAndCombatAudio()
    {
        GameObject root = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
        Assert.That(root, Is.Not.Null, "Не найден префаб игрока: " + PlayerPrefabPath);

        PlayerDamageFeedback damageFeedback = root.GetComponent<PlayerDamageFeedback>();
        Assert.That(damageFeedback, Is.Not.Null);
        var damageSerialized = new UnityEditor.SerializedObject(damageFeedback);
        var flashAlpha = damageSerialized.FindProperty("flashAlpha");
        var flashDuration = damageSerialized.FindProperty("flashDuration");
        Assert.That(flashAlpha, Is.Not.Null);
        Assert.That(flashDuration, Is.Not.Null);
        Assert.That(flashAlpha.floatValue, Is.LessThanOrEqualTo(0.06f),
            "Полноэкранная красная заливка должна быть выключена/ослаблена.");
        Assert.That(flashDuration.floatValue, Is.LessThanOrEqualTo(0.15f + 0.0001f),
            "Вспышка не должна длиться долго.");

        CombatFeedback feedback = root.GetComponent<CombatFeedback>();
        Assert.That(feedback, Is.Not.Null);
        var combatSerialized = new UnityEditor.SerializedObject(feedback);
        var hitStop = combatSerialized.FindProperty("hitStopDuration");
        Assert.That(hitStop, Is.Not.Null);
        Assert.That(hitStop.floatValue, Is.InRange(0.03f, 0.045f),
            "Хит-стоп должен быть коротким (0.035–0.04 с).");

        Assert.That(root.GetComponent<CombatAudio>(), Is.Not.Null,
            "CombatAudio обязан оставаться на игроке: звук удара нужен на каждом попадании.");
    }

    [Test]
    public void ImpactNormalizer_ClampsImpactAndCriticalEffects_DisablesHeavyChildren()
    {
        GameObject redPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
            "Assets/Magic/FihtEffect/Red Impact.prefab");
        GameObject firePrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
            "Assets/Magic/FihtEffect/Fire Impact.prefab");
        Assert.That(redPrefab, Is.Not.Null, "Не найден Red Impact.prefab.");
        Assert.That(firePrefab, Is.Not.Null, "Не найден Fire Impact.prefab.");

        Assert.That(ImpactEffectNormalizer.ResolveProfile(true, true, true, true),
            Is.EqualTo(ImpactVfxProfile.Critical), "Крит важнее добивания.");
        Assert.That(ImpactEffectNormalizer.ResolveProfile(false, true, true, true),
            Is.EqualTo(ImpactVfxProfile.Kill));
        Assert.That(ImpactEffectNormalizer.ResolveProfile(true, true, false, false),
            Is.EqualTo(ImpactVfxProfile.Impact), "Без префаба крита остаётся обычный impact.");

        GameObject red = Object.Instantiate(redPrefab);
        try
        {
            float lifetime = ImpactEffectNormalizer.Apply(red, ImpactVfxProfile.Impact);
            Assert.That(lifetime, Is.InRange(0.8f, 1.0f), "Время жизни обычного impact — 0.8–1.0 с.");
            Assert.That(red.transform.localScale.x, Is.InRange(0.30f, 0.35f),
                "Обычный impact должен быть уменьшен до 0.30–0.35.");
            Transform smoke = FindDeep(red.transform, "ImpactSmoke");
            Assert.That(smoke, Is.Not.Null);
            Assert.That(smoke.gameObject.activeSelf, Is.False, "Тяжёлый ImpactSmoke должен отключаться.");
        }
        finally
        {
            Object.DestroyImmediate(red);
        }

        GameObject fire = Object.Instantiate(firePrefab);
        try
        {
            float lifetime = ImpactEffectNormalizer.Apply(fire, ImpactVfxProfile.Critical);
            Assert.That(lifetime, Is.InRange(0.6f, 0.8f), "Время жизни крита — 0.6–0.8 с.");
            Assert.That(fire.transform.localScale.x, Is.InRange(0.18f, 0.22f),
                "Критический Fire Impact должен быть уменьшен до 0.18–0.22.");

            string[] heavy = { "ImpactGlow", "ImpactGlowLight", "ImpactFlare" };
            for (int i = 0; i < heavy.Length; i++)
            {
                Transform child = FindDeep(fire.transform, heavy[i]);
                Assert.That(child, Is.Not.Null, "В Fire Impact нет узла " + heavy[i]);
                Assert.That(child.gameObject.activeSelf, Is.False,
                    "Тяжёлый узел " + heavy[i] + " не должен гореть на крите.");
            }

            // Полная нормализация C6-08: FadeLight (intensity 5/range 15), Parent (PS 1000)
            // и ImpactGlowSphere больше не активны, других ярких Light/тяжёлых PS нет.
            string[] extraHeavy = { "FadeLight", "Parent", "ImpactGlowSphere" };
            for (int i = 0; i < extraHeavy.Length; i++)
            {
                Transform child = FindDeep(fire.transform, extraHeavy[i]);
                Assert.That(child, Is.Not.Null, "В Fire Impact нет узла " + extraHeavy[i]);
                Assert.That(child.gameObject.activeSelf, Is.False,
                    "Узел " + extraHeavy[i] + " должен быть отключён на критическом impact.");
            }

            foreach (Light light in fire.GetComponentsInChildren<Light>(true))
            {
                if (light == null || !light.gameObject.activeInHierarchy) continue;
                Assert.That(light.intensity, Is.LessThanOrEqualTo(ImpactEffectNormalizer.CriticalMaxLightIntensity),
                    "На крите не должно быть яркого света.");
                Assert.That(light.range, Is.LessThanOrEqualTo(ImpactEffectNormalizer.CriticalMaxLightRange),
                    "На крите не должно быть света с большим радиусом.");
            }
            foreach (ParticleSystem system in fire.GetComponentsInChildren<ParticleSystem>(true))
            {
                if (system == null || !system.gameObject.activeInHierarchy) continue;
                Assert.That(system.main.maxParticles,
                    Is.LessThanOrEqualTo(ImpactEffectNormalizer.CriticalMaxParticlesPerSystem),
                    "На крите не должно быть тяжёлых PS на сотни частиц.");
            }
        }
        finally
        {
            Object.DestroyImmediate(fire);
        }

        GameObject bombPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
            "Assets/Magic/2Dammage/Explosion Bomb.prefab");
        Assert.That(bombPrefab, Is.Not.Null, "Не найден Explosion Bomb.prefab.");
        GameObject bomb = Object.Instantiate(bombPrefab);
        try
        {
            float lifetime = ImpactEffectNormalizer.Apply(bomb, ImpactVfxProfile.ExplosionBomb);
            Assert.That(lifetime, Is.InRange(2.0f, 2.5f));
            Assert.That(bomb.transform.localScale.x, Is.InRange(0.25f, 0.30f));
            Transform glowSphere = FindDeep(bomb.transform, "GlowSphere");
            Assert.That(glowSphere, Is.Not.Null);
            Assert.That(glowSphere.gameObject.activeSelf, Is.False,
                "GlowSphere (1000 частиц) должен отключаться в ExplosionBomb.");
            foreach (Light light in bomb.GetComponentsInChildren<Light>(true))
            {
                if (light == null || !light.gameObject.activeInHierarchy) continue;
                Assert.That(light.intensity, Is.LessThanOrEqualTo(ImpactEffectNormalizer.CriticalMaxLightIntensity));
                Assert.That(light.range, Is.LessThanOrEqualTo(ImpactEffectNormalizer.CriticalMaxLightRange));
            }
            foreach (ParticleSystem system in bomb.GetComponentsInChildren<ParticleSystem>(true))
            {
                if (system == null || !system.gameObject.activeInHierarchy) continue;
                Assert.That(system.main.maxParticles,
                    Is.LessThanOrEqualTo(ImpactEffectNormalizer.CriticalMaxParticlesPerSystem),
                    "В ExplosionBomb не должно остаться активных тяжёлых PS.");
            }
        }
        finally
        {
            Object.DestroyImmediate(bomb);
        }

        GameObject magic = Object.Instantiate(firePrefab);
        try
        {
            float lifetime = ImpactEffectNormalizer.ApplyMagicImpact(magic);
            Assert.That(magic.transform.localScale.x, Is.InRange(0.18f, 0.30f),
                "Взрыв снаряда тоже должен быть локальным (0.18–0.30).");
            Assert.That(lifetime, Is.LessThanOrEqualTo(2f));
            Transform glow = FindDeep(magic.transform, "ImpactGlow");
            Assert.That(glow.gameObject.activeSelf, Is.False);
        }
        finally
        {
            Object.DestroyImmediate(magic);
        }
    }

    private static Transform FindDeep(Transform root, string name)
    {
        Transform[] all = root.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i] != null && all[i].name == name) return all[i];
        }

        return null;
    }

    [Test]
    public void HitStop_SlowsThenRestoresTimeScale()
    {
        Time.timeScale = 1f;

        HitEnemy();

        Assert.That(feedback.IsHitStopActiveForTests, Is.True, "Хит-стоп обязан запуститься на попадании.");
        Assert.That(Time.timeScale, Is.LessThan(1f), "На хит-стопе время обязано замедлиться.");

        // Один длинный unscaled-шаг: хит-стоп обязан сам себя завершить.
        feedback.TickHitStopForTests(1f);

        Assert.That(feedback.IsHitStopActiveForTests, Is.False, "Хит-стоп обязан завершаться.");
        Assert.That(Time.timeScale, Is.EqualTo(1f).Within(0.0001f),
            "Время обязано вернуться к 1: иначе игра залипает в замедлении.");
    }

    [Test]
    public void HitStop_DoesNotResumePausedGame()
    {
        HitEnemy();
        Assert.That(feedback.IsHitStopActiveForTests, Is.True, "Хит-стоп обязан запуститься на попадании.");

        // Пауза меню во время хит-стопа: фидбек не имеет права её снимать.
        Time.timeScale = 0f;
        feedback.TickHitStopForTests(1f);

        Assert.That(Time.timeScale, Is.EqualTo(0f).Within(0.0001f),
            "Хит-стоп обязан уважать паузу и не включать время обратно.");
    }

    [Test]
    public void BlockedImpact_DoesNotSlowTime()
    {
        CombatEvents.Report(new CombatImpact
        {
            Point = Vector3.zero,
            Damage = 0f,
            Attacker = feedback.gameObject,
            Victim = feedback.transform,
            Kind = ImpactKind.Blocked
        });

        Assert.That(feedback.IsHitStopActiveForTests, Is.False, "Блок не замедляет время.");
        Assert.That(Time.timeScale, Is.EqualTo(1f).Within(0.0001f), "Блок не трогает Time.timeScale.");
    }

    private static void HitEnemy()
    {
        CombatEvents.Report(new CombatImpact
        {
            Point = Vector3.zero,
            Damage = 10f,
            Attacker = null,
            Victim = null,
            Kind = ImpactKind.Hit
        });
    }
}
