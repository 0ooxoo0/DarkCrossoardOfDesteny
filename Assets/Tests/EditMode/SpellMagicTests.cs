using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Магия от руки: SpellMuzzle у кисти, вылет снаряда из spec.SpawnPoint,
/// огонь в руке (нормализация костра и вкл/выкл по прицелу/касту).
/// </summary>
public class SpellMagicTests
{
    private readonly List<Object> created = new List<Object>();

    [TearDown]
    public void TearDown()
    {
        for (int i = created.Count - 1; i >= 0; i--)
        {
            if (created[i] != null) Object.DestroyImmediate(created[i]);
        }

        created.Clear();
    }

    private T Track<T>(T value) where T : Object
    {
        created.Add(value);
        return value;
    }

    private static AbilityData CreateMagicAbility()
    {
        var ability = ScriptableObject.CreateInstance<AbilityData>();
        ability.name = "SpellHandTestAbility";
        ability.type = AbilityType.Magic;
        ability.delivery = AbilityDelivery.Projectile;
        ability.magicRange = 20f;
        ability.magicRadius = 1.5f;
        ability.magicSpawnDistance = 1.5f;
        ability.speed = 20f;
        ability.lifetime = 2f;
        return ability;
    }

    [Test]
    public void SpellHandAnchor_CreatesMuzzleAtRightHandBone_AndAbilitySpecUsesIt()
    {
        var host = Track(new GameObject("SpellHandAnchorProbe"));
        host.transform.position = new Vector3(1f, 0f, 2f);

        var hand = new GameObject("R_wrist_joint");
        hand.transform.SetParent(host.transform, false);
        hand.transform.localPosition = new Vector3(0.3f, 1.2f, 0.1f);
        hand.transform.localRotation = Quaternion.Euler(0f, 35f, 0f);

        SpellHandAnchor anchor = host.AddComponent<SpellHandAnchor>();
        anchor.Initialize(hand.transform);

        Assert.That(anchor.HasHand, Is.True, "SpellHandAnchor обязан найти/принять кисть.");
        Assert.That(anchor.Muzzle, Is.Not.Null, "SpellMuzzle должен быть создан под кистью.");
        Assert.That(anchor.Muzzle.parent, Is.EqualTo(hand.transform));
        Vector3 offset = anchor.Muzzle.localPosition;
        Assert.That(offset.x, Is.EqualTo(0.06f).Within(0.001f));
        Assert.That(offset.y, Is.EqualTo(0.02f).Within(0.001f));
        Assert.That(offset.z, Is.EqualTo(0.06f).Within(0.001f));

        AbilitySystem abilities = host.AddComponent<AbilitySystem>();
        AbilityData ability = Track(CreateMagicAbility());

        Vector3 muzzle = abilities.ResolveMuzzle(ability);
        Assert.That(Vector3.Distance(muzzle, hand.transform.position), Is.LessThanOrEqualTo(0.35f),
            "Точка вылета магии должна быть у кисти правой руки.");

        MagicSpellSpec spec = abilities.BuildSpellSpec(ability, new Vector3(5f, 1f, 8f));
        Assert.That(Vector3.Distance(spec.SpawnPoint, muzzle), Is.LessThan(0.001f),
            "BuildSpellSpec.SpawnPoint обязан совпадать с точкой вылета от руки.");
    }

    [Test]
    public void SpellHandAnchor_WithoutHand_UsesLegacyMuzzleFallback()
    {
        var host = Track(new GameObject("SpellHandFallbackProbe"));
        host.transform.position = Vector3.zero;
        host.transform.rotation = Quaternion.identity;

        AbilitySystem abilities = host.AddComponent<AbilitySystem>();
        AbilityData ability = Track(CreateMagicAbility());
        ability.magicSpawnDistance = 1.5f;

        Vector3 muzzle = abilities.ResolveMuzzle(ability);
        Assert.That(muzzle.z, Is.EqualTo(1.5f).Within(0.05f),
            "Без руки должен остаться старый вылет впереди персонажа.");
        Assert.That(muzzle.y, Is.EqualTo(1.2f).Within(0.05f));
    }

    [Test]
    public void MagicProjectile_LaunchesFromSpecSpawnPoint()
    {
        var projectileHost = Track(new GameObject("ProjectileSpawnProbe"));
        projectileHost.transform.position = new Vector3(5f, 5f, 5f);
        MagicProjectile projectile = projectileHost.AddComponent<MagicProjectile>();

        var spec = new MagicSpellSpec
        {
            Delivery = AbilityDelivery.Projectile,
            SpawnPoint = new Vector3(1.2f, 1.4f, 2.3f),
            AimPoint = new Vector3(1.2f, 1.4f, 12.3f),
            Speed = 10f,
            Radius = 1f,
            Lifetime = 1f,
            Layers = ~0,
            CollisionLayers = ~0
        };

        projectile.Launch(spec, false);

        Assert.That(Vector3.Distance(projectileHost.transform.position, spec.SpawnPoint), Is.LessThan(0.001f),
            "Снаряд обязан стартовать из spec.SpawnPoint, а не из позиции инстанса.");
    }

    [Test]
    public void SpellHandVfx_NormalizesBlueFirePrefab_ForHandUse()
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Magic/Fire/Blue Fire.prefab");
        Assert.That(prefab, Is.Not.Null, "Не найден Blue Fire.prefab.");

        GameObject instance = Track(Object.Instantiate(prefab));
        SpellHandVfx.ConfigureInstance(instance);

        Assert.That(instance.transform.localScale.x, Is.InRange(0.07f, 0.10f),
            "Огонь в руке должен быть маленьким (0.07–0.10), а не костром.");
        Assert.That(instance.transform.localPosition, Is.EqualTo(Vector3.zero));

        string[] disabled = { "Smoke", "DistortionSmoke", "BackgroundFire" };
        for (int i = 0; i < disabled.Length; i++)
        {
            Transform child = FindDeep(instance.transform, disabled[i]);
            Assert.That(child, Is.Not.Null, "В Blue Fire нет ожидаемого узла " + disabled[i]);
            Assert.That(child.gameObject.activeSelf, Is.False,
                "Тяжёлый узел " + disabled[i] + " не должен гореть в руке.");
        }

        int activeSystems = 0;
        foreach (ParticleSystem system in instance.GetComponentsInChildren<ParticleSystem>(true))
        {
            if (!system.gameObject.activeInHierarchy) continue;
            activeSystems++;
            ParticleSystem.MainModule main = system.main;
            Assert.That(main.maxParticles, Is.LessThanOrEqualTo(80),
                "maxParticles огня в руке должен быть ограничен 60–80.");
            Assert.That(main.playOnAwake, Is.False, "playOnAwake должен быть выключен.");
            Assert.That(main.loop, Is.False, "loop должен быть выключен.");
        }

        Assert.That(activeSystems, Is.GreaterThan(0), "В руке должен остаться хотя бы один активный PS огня.");
    }

    [Test]
    public void SpellHandVfx_EmitsOnlyWhileAimingOrCasting_AndIsBlockedWhenDeadOrPaused()
    {
        Assert.That(SpellHandVfx.ShouldEmit(false, false, false), Is.False);
        Assert.That(SpellHandVfx.ShouldEmit(true, false, false), Is.True);
        Assert.That(SpellHandVfx.ShouldEmit(false, true, false), Is.True);
        Assert.That(SpellHandVfx.ShouldEmit(true, true, true), Is.False,
            "В блокировке (смерть/медитация/панель) огонь обязан гаснуть.");

        GameObject blueFire = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Magic/Fire/Blue Fire.prefab");
        Assert.That(blueFire, Is.Not.Null);

        var host = Track(new GameObject("SpellHandVfxProbe"));
        var hand = new GameObject("R_wrist_joint");
        hand.transform.SetParent(host.transform, false);
        hand.transform.localPosition = new Vector3(0.25f, 1.15f, 0f);

        SpellHandAnchor anchor = host.AddComponent<SpellHandAnchor>();
        anchor.Initialize(hand.transform);
        SpellHandVfx vfx = host.AddComponent<SpellHandVfx>();
        vfx.Initialize(anchor, blueFire);

        vfx.TickForTests(0.1f, false, false);
        Assert.That(vfx.IsEmitting, Is.False);
        Assert.That(vfx.Instance, Is.Null, "Вне прицела/каста огонь не должен даже создаваться.");

        vfx.TickForTests(0.1f, true, false);
        Assert.That(vfx.IsEmitting, Is.True, "В прицеле огонь в руке обязан гореть.");
        Assert.That(vfx.Instance, Is.Not.Null);
        Assert.That(vfx.Instance.transform.parent, Is.EqualTo(anchor.Muzzle));
        Assert.That(vfx.Instance.transform.localScale.x, Is.InRange(0.07f, 0.10f));

        GameObject firstInstance = vfx.Instance;
        vfx.TickForTests(0.1f, false, false);
        Assert.That(vfx.IsEmitting, Is.False, "После выхода из прицела огонь гаснет.");
        Assert.That(vfx.Instance, Is.SameAs(firstInstance), "Инстанс огня переиспользуется, а не создаётся каждый раз.");

        vfx.NotifyCast(0.5f);
        vfx.TickForTests(0.1f, false, false);
        Assert.That(vfx.IsEmitting, Is.True, "Коротко после каста огонь ещё виден.");
        vfx.TickForTests(0.6f, false, false);
        Assert.That(vfx.IsEmitting, Is.False, "Окно каста истекло — огонь гаснет.");

        vfx.NotifyCast(0.5f);
        vfx.TickForTests(0.1f, true, true);
        Assert.That(vfx.IsEmitting, Is.False, "Блокировка гасит огонь даже в прицеле.");
    }

    [Test]
    public void PlayerPrefab_HasSpellHandVfxWithBlueFire()
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Player.prefab");
        Assert.That(prefab, Is.Not.Null);

        SpellHandVfx vfx = prefab.GetComponent<SpellHandVfx>();
        Assert.That(vfx, Is.Not.Null, "На игроке должен быть SpellHandVfx для огня в руке.");

        var serialized = new SerializedObject(vfx);
        SerializedProperty prefabProperty = serialized.FindProperty("handFirePrefab");
        Assert.That(prefabProperty, Is.Not.Null);
        GameObject handFire = prefabProperty.objectReferenceValue as GameObject;
        Assert.That(handFire, Is.Not.Null, "Не задан префаб огня в руке.");
        Assert.That(AssetDatabase.GetAssetPath(handFire), Is.EqualTo("Assets/Magic/Fire/Blue Fire.prefab"));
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
}
