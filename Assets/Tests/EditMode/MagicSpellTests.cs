using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Магические способы доставки: дуга, постоянные зоны и яд. Тесты проверяют
/// формулы и реальные ассеты, не открывая сцену и не входя в Play Mode.
/// </summary>
public class MagicSpellTests
{

    [Test]
    public void DeliveryEnum_PreservesLegacyValues()
    {
        Assert.That((int)AbilityDelivery.Impact, Is.EqualTo(0));
        Assert.That((int)AbilityDelivery.Projectile, Is.EqualTo(1));
        Assert.That((int)AbilityDelivery.Beam, Is.EqualTo(2));
        Assert.That((int)AbilityDelivery.Aura, Is.EqualTo(3));
        Assert.That((int)AbilityDelivery.Self, Is.EqualTo(4));
        Assert.That((int)AbilityDelivery.Arc, Is.EqualTo(5),
            "Arc добавлен в конец: старые ассеты не должны сменить поведение.");
        Assert.That((int)AbilityDelivery.Zone, Is.EqualTo(6));
    }

    [Test]
    public void ArcLaunchVelocity_ReachesTargetAtFlightTime()
    {
        Vector3 start = new Vector3(1f, 1.5f, 2f);
        Vector3 target = new Vector3(14f, 0.4f, 9f);
        float flightTime = 1.15f;
        float gravity = 22f;

        Vector3 velocity = MagicBallistics.SolveLaunchVelocity(start, target, flightTime, gravity);
        Vector3 landing = MagicBallistics.Evaluate(start, velocity, gravity, flightTime);

        Assert.That(Vector3.Distance(landing, target), Is.LessThan(0.001f),
            "Предсказанная дуга обязана попадать в точку прицела.");
        Assert.That(velocity.y, Is.GreaterThan(0f), "Навесной снаряд должен уходить вверх.");
    }

    [Test]
    public void ZoneSpec_SplitsTotalPowerAcrossTicks()
    {
        var spec = new MagicSpellSpec
        {
            Power = 90f,
            Lifetime = 6f,
            ZoneTickInterval = 0.5f
        };

        Assert.That(spec.ZoneTickCount, Is.EqualTo(12f).Within(0.001f));
        Assert.That(spec.ZoneDamagePerTick, Is.EqualTo(7.5f).Within(0.001f));
    }

    [Test]
    public void DotSpec_SplitsTotalPowerAcrossDotTicks()
    {
        var spec = new MagicSpellSpec
        {
            Power = 40f,
            DotDuration = 6f,
            DotTickInterval = 1f
        };

        Assert.That(spec.DotTickCount, Is.EqualTo(6f).Within(0.001f));
        Assert.That(spec.DotDamagePerTick, Is.EqualTo(40f / 6f).Within(0.001f));
    }

    [Test]
    public void AimMode_MapsDeliveryToPreview()
    {
        Assert.That(MagicSpellSpec.ResolveAimMode(AbilityDelivery.Projectile),
            Is.EqualTo(MagicAimMode.Crosshair));
        Assert.That(MagicSpellSpec.ResolveAimMode(AbilityDelivery.Arc),
            Is.EqualTo(MagicAimMode.Arc));
        Assert.That(MagicSpellSpec.ResolveAimMode(AbilityDelivery.Zone),
            Is.EqualTo(MagicAimMode.GroundArea));
        Assert.That(MagicSpellSpec.ResolveAimMode(AbilityDelivery.Aura),
            Is.EqualTo(MagicAimMode.None));
        Assert.That(MagicSpellSpec.ResolveAimMode(AbilityDelivery.Self),
            Is.EqualTo(MagicAimMode.None));
    }

    [Test]
    public void AimRange_ClampKeepsPointWithinCasterRange()
    {
        Vector3 origin = new Vector3(1f, 2f, 3f);
        Vector3 point = AimResolver.ClampToRange(new Vector3(20f, 2f, 3f), origin, 4f);

        Assert.That(Vector3.Distance(point, origin), Is.EqualTo(4f).Within(0.001f),
            "Дальность считается от персонажа, а не от камеры.");
    }

    [Test]
    public void CollisionLayers_FallBackToAllLayers()
    {
        var spec = new MagicSpellSpec();
        Assert.That(spec.ResolveCollisionLayers.value, Is.EqualTo(-1),
            "Пустая маска столкновений не должна пропускать снаряд сквозь стены.");

        spec.CollisionLayers = LayerMask.GetMask("Default");
        Assert.That(spec.ResolveCollisionLayers.value, Is.EqualTo(LayerMask.GetMask("Default")));
    }

    [Test]
    public void ProjectileCollisionRadius_IsClamped()
    {
        Assert.That(new MagicSpellSpec { Radius = 0f }.ProjectileCollisionRadius,
            Is.EqualTo(0.12f).Within(0.001f));
        Assert.That(new MagicSpellSpec { Radius = 100f }.ProjectileCollisionRadius,
            Is.EqualTo(0.4f).Within(0.001f));
    }

    [Test]
    public void DotEffect_TicksTotalDamageInPortions()
    {
        var go = new GameObject("DotTestTarget");
        var damageable = go.AddComponent<MagicTestDamageable>();

        try
        {
            MagicDotEffect effect = MagicDotEffect.Apply(go.transform, 10f, 4f, 1f, null);
            Assert.That(effect, Is.Not.Null);

            effect.TickForTests();
            effect.TickForTests();

            Assert.That(damageable.Received, Is.EqualTo(5f).Within(0.01f),
                "10 урона за 4 секунды с тиком 1 с — это 2.5 за тик.");
            Assert.That(damageable.Health, Is.EqualTo(95f).Within(0.01f));
        }
        finally
        {
            Object.DestroyImmediate(go);
        }
    }

    [Test]
    public void SpellAssets_UseMagicPrefabsAndExpectedDeliveries()
    {
        AbilityData fireball = LoadAbility("Fireball");
        AbilityData arcane = LoadAbility("MagicBurst");
        AbilityData poison = LoadAbility("PoisonCloud");
        AbilityData tornado = LoadAbility("FireTornado");

        Assert.That(fireball.delivery, Is.EqualTo(AbilityDelivery.Projectile));
        Assert.That(fireball.element, Is.EqualTo(MagicElement.Fire));

        Assert.That(arcane.delivery, Is.EqualTo(AbilityDelivery.Arc),
            "MagicBurst переведён в навесной снаряд.");
        Assert.That(arcane.arcFlightTime, Is.GreaterThan(0.1f));

        Assert.That(poison.delivery, Is.EqualTo(AbilityDelivery.Zone));
        Assert.That(poison.zoneMode, Is.EqualTo(MagicZoneMode.ApplyDot),
            "Яд обязан наносить только постепенный урон.");
        Assert.That(poison.power, Is.GreaterThan(0f));

        Assert.That(tornado.delivery, Is.EqualTo(AbilityDelivery.Zone));
        Assert.That(tornado.zoneMode, Is.EqualTo(MagicZoneMode.TickDamage));
        Assert.That(tornado.lifetime, Is.GreaterThan(1f));

        AssertMagicVfx(fireball);
        AssertMagicVfx(arcane);
        AssertMagicVfx(poison);
        AssertMagicVfx(tornado);
    }

    [Test]
    public void PlayerPrefab_HasAimControllerAndFullSpellbook()
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Player.prefab");
        Assert.That(prefab, Is.Not.Null);

        Assert.That(prefab.GetComponent<MagicAimController>(), Is.Not.Null,
            "На игроке обязан быть контроллер прицеливания магии.");

        AbilitySystem abilitySystem = prefab.GetComponent<AbilitySystem>();
        Assert.That(abilitySystem, Is.Not.Null);

        var serialized = new SerializedObject(abilitySystem);
        SerializedProperty global = serialized.FindProperty("globalAbilities");
        Assert.That(global, Is.Not.Null);
        Assert.That(global.arraySize, Is.GreaterThanOrEqualTo(4),
            "В книге игрока должны быть огненный шар, дуга, яд и смерч.");
    }

    private static AbilityData LoadAbility(string assetName)
    {
        var ability = AssetDatabase.LoadAssetAtPath<AbilityData>(
            "Assets/Combat/Abilities/" + assetName + ".asset");
        Assert.That(ability, Is.Not.Null, "Не найден ассет " + assetName);
        return ability;
    }

    private static void AssertMagicVfx(AbilityData ability)
    {
        Assert.That(ability.vfxPrefab, Is.Not.Null, ability.name + ": нет VFX.");
        Assert.That(ability.castAnimation, Is.Not.Null, ability.name + ": нет анимации каста.");
        Assert.That(ability.power, Is.GreaterThan(0), ability.name + ": нет урона.");

        string path = AssetDatabase.GetAssetPath(ability.vfxPrefab);
        Assert.That(path, Does.StartWith("Assets/Magic/"),
            ability.name + ": VFX должен быть взят из папки Magic.");
    }
}
