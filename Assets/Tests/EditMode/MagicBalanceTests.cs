using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Формулы магического баланса: КД от силы и щит техник Блок.
/// Тесты не открывают сцену: данные и здоровье создаются в памяти.
/// </summary>
public class MagicBalanceTests
{
    private GameObject player;
    private PlayerHealth health;

    [SetUp]
    public void SetUp()
    {
        player = new GameObject("MagicBalanceTestPlayer");
        health = player.AddComponent<PlayerHealth>();
        // В EditMode Awake не вызывается — инициализация тем же путём, что и в игре.
        health.EnsureInitialized();
    }

    [TearDown]
    public void TearDown()
    {
        if (player != null) Object.DestroyImmediate(player);
    }

    private static AbilityData CreateAbility(float cooldown, int power, float scale)
    {
        var ability = ScriptableObject.CreateInstance<AbilityData>();
        ability.cooldown = cooldown;
        ability.power = power;
        ability.cooldownPowerScale = scale;
        return ability;
    }

    [Test]
    public void EffectiveCooldown_WithoutScale_EqualsBase()
    {
        AbilityData ability = CreateAbility(10f, 100, 0f);
        try
        {
            Assert.That(ability.EffectiveCooldown, Is.EqualTo(10f).Within(0.001f));
        }
        finally
        {
            Object.DestroyImmediate(ability);
        }
    }

    [Test]
    public void EffectiveCooldown_GrowsWithPower()
    {
        AbilityData ability = CreateAbility(10f, 50, 0.5f);
        try
        {
            // 10 × (1 + 0.5 × 50/50) = 15 с
            Assert.That(ability.EffectiveCooldown, Is.EqualTo(15f).Within(0.001f));
        }
        finally
        {
            Object.DestroyImmediate(ability);
        }
    }

    [Test]
    public void EffectiveCooldown_IsClampedToTwoAndHalf()
    {
        AbilityData ability = CreateAbility(10f, 500, 0.5f);
        try
        {
            // Сырая формула дала бы ×6; дизайнерский предел — ×2.5.
            Assert.That(ability.EffectiveCooldown, Is.EqualTo(25f).Within(0.001f));
        }
        finally
        {
            Object.DestroyImmediate(ability);
        }
    }

    [Test]
    public void EffectiveCooldown_IgnoresZeroPower()
    {
        AbilityData ability = CreateAbility(7f, 0, 0.45f);
        try
        {
            Assert.That(ability.EffectiveCooldown, Is.EqualTo(7f).Within(0.001f));
        }
        finally
        {
            Object.DestroyImmediate(ability);
        }
    }

    [Test]
    public void Shield_IsCappedAt35PercentOfMaxHealth()
    {
        health.ApplyShield(1000f, 5f);
        Assert.That(health.ShieldRemaining, Is.EqualTo(0.35f * health.Max).Within(0.01f));
    }

    [Test]
    public void Shield_AbsorbsDamageBeforeHealth()
    {
        int maxHp = health.Max;
        health.ApplyShield(30f, 5f);

        health.TakeDamage(new DamageInfo(20f, null, Vector3.zero));
        Assert.That(health.Current, Is.EqualTo(maxHp), "20 урона должен съесть щит.");
        Assert.That(health.ShieldRemaining, Is.EqualTo(10f).Within(0.01f));

        health.TakeDamage(new DamageInfo(30f, null, Vector3.zero));
        Assert.That(health.ShieldRemaining, Is.EqualTo(0f).Within(0.01f));
        Assert.That(health.Current, Is.EqualTo(maxHp - 20), "Остаток 20 урона идёт в HP.");
    }

    [Test]
    public void Shield_ReplacesInsteadOfStacking()
    {
        health.ApplyShield(30f, 5f);
        health.ApplyShield(30f, 5f);

        Assert.That(health.ShieldRemaining, Is.EqualTo(30f).Within(0.01f),
            "Повторный каст заменяет щит, а не складывается.");
    }

    [Test]
    public void Shield_DoesNotStackPercentDamageReduction()
    {
        // Щит — отдельный пул: множители входящего урона не должны его обходить.
        health.ApplyShield(20f, 5f);
        health.IncomingDamageMultiplier = 2f;

        health.TakeDamage(new DamageInfo(5f, null, Vector3.zero));
        Assert.That(health.ShieldRemaining, Is.EqualTo(10f).Within(0.01f));
        Assert.That(health.Current, Is.EqualTo(health.Max), "Щит принял весь удар.");
    }
}
