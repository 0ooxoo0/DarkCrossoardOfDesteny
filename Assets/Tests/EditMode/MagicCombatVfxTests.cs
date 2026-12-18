using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Взрывы (Toon Explosion/Explosion Bomb), щиты (Self-VFX вокруг игрока,
/// техники-щиты, поглощение урона) и трейл оружия/кулаков.
/// </summary>
public class MagicCombatVfxTests
{
    private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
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

    [Test]
    public void FireballAndMagicBurst_UseCompactExplosionPrefabs()
    {
        AbilityData fireball = AssetDatabase.LoadAssetAtPath<AbilityData>("Assets/Combat/Abilities/Fireball.asset");
        AbilityData burst = AssetDatabase.LoadAssetAtPath<AbilityData>("Assets/Combat/Abilities/MagicBurst.asset");
        Assert.That(fireball, Is.Not.Null);
        Assert.That(burst, Is.Not.Null);

        Assert.That(fireball.impactPrefab, Is.Not.Null);
        Assert.That(AssetDatabase.GetAssetPath(fireball.impactPrefab),
            Is.EqualTo("Assets/Magic/2Dammage/Toon Explosion.prefab"),
            "Взрыв огненного шара должен использовать Toon Explosion.");
        Assert.That(burst.impactPrefab, Is.Not.Null);
        Assert.That(AssetDatabase.GetAssetPath(burst.impactPrefab),
            Is.EqualTo("Assets/Magic/2Dammage/Explosion Bomb.prefab"));

        GameObject toonPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Magic/2Dammage/Toon Explosion.prefab");
        GameObject toon = Track(Object.Instantiate(toonPrefab));
        float toonLifetime = ImpactEffectNormalizer.ApplyMagicImpact(toon);
        Assert.That(toon.transform.localScale.x, Is.InRange(0.30f, 0.36f),
            "Toon Explosion должен быть компактным (3–4 м), а не 10-метровым.");
        Assert.That(toonLifetime, Is.InRange(2.5f, 3.0f));
        AssertDisabled(toon.transform, "FaintOrange");
        AssertDisabled(toon.transform, "Burnmark");
        Assert.That(toon.transform.localScale.x * 10f, Is.LessThanOrEqualTo(4f),
            "ExpansionWave (10 м в префабе) после масштабирования не должен заливать экран.");
        foreach (ParticleSystem system in toon.GetComponentsInChildren<ParticleSystem>(true))
        {
            Assert.That(system.main.maxParticles, Is.LessThanOrEqualTo(150),
                "Частицы взрыва должны быть ограничены.");
        }

        GameObject bombPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Magic/2Dammage/Explosion Bomb.prefab");
        GameObject bomb = Track(Object.Instantiate(bombPrefab));
        float bombLifetime = ImpactEffectNormalizer.ApplyMagicImpact(bomb);
        Assert.That(bomb.transform.localScale.x, Is.InRange(0.25f, 0.30f));
        Assert.That(bombLifetime, Is.InRange(2.0f, 2.5f));
        AssertDisabled(bomb.transform, "SmokeSide");
        AssertDisabled(bomb.transform, "Burnmark");
    }

    [Test]
    public void ShieldPrefabs_NormalizeToPlayerSize_AndDisableColliders()
    {
        Assert.That(ShieldVfxNormalizer.ResolveScale("Unknown Shield", 0f), Is.EqualTo(0.25f).Within(0.001f));
        Assert.That(ShieldVfxNormalizer.ResolveScale("Unknown Shield", 10f),
            Is.EqualTo(ShieldVfxNormalizer.TargetDiameter / 10f).Within(0.001f));

        string[] names = { "Fire Shield", "Sand Shield", "SciFi Shield", "SciFi Shield 2", "Water Shield" };
        float[] min = { 0.22f, 0.25f, 0.20f, 0.45f, 0.12f };
        float[] max = { 0.28f, 0.30f, 0.25f, 0.55f, 0.16f };

        for (int i = 0; i < names.Length; i++)
        {
            string path = "Assets/Magic/Shield/" + names[i] + ".prefab";
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            Assert.That(prefab, Is.Not.Null, "Не найден " + path);

            var parent = Track(new GameObject("ShieldRoot_" + i));
            GameObject instance = Track(Object.Instantiate(prefab, parent.transform, false));
            float scale = ShieldVfxNormalizer.ResolveScale(prefab.name, ShieldVfxNormalizer.MeasureDiameter(instance));
            ShieldVfxNormalizer.Normalize(instance, scale);

            Assert.That(instance.transform.localScale.x, Is.InRange(min[i], max[i]),
                names[i] + ": масштаб щита должен давать диаметр ~1.4 м вокруг игрока.");
            Assert.That(instance.transform.localScale.x, Is.LessThanOrEqualTo(2f));

            foreach (Collider collider in instance.GetComponentsInChildren<Collider>(true))
                Assert.That(collider.enabled, Is.False,
                    names[i] + ": коллайдеры щита обязаны быть выключены (SciFi-префабы с кубами).");

            foreach (ParticleSystem system in instance.GetComponentsInChildren<ParticleSystem>(true))
                Assert.That(system.main.maxParticles, Is.LessThanOrEqualTo(ShieldVfxNormalizer.MaxParticlesPerSystem),
                    names[i] + ": частицы щита должны быть ограничены.");

            foreach (Light light in instance.GetComponentsInChildren<Light>(true))
                Assert.That(light.intensity, Is.LessThanOrEqualTo(ShieldVfxNormalizer.MaxLightIntensity));
        }
    }

    [Test]
    public void AbilitySystem_SelfSpell_AttachesShieldVfxToCaster_AndAbsorbsDamage()
    {
        var host = Track(new GameObject("ShieldCastProbe"));
        host.transform.position = new Vector3(3f, 0f, 4f);
        PlayerHealth health = host.AddComponent<PlayerHealth>();
        health.EnsureInitialized();
        int maxHp = health.Max;
        AbilitySystem abilities = host.AddComponent<AbilitySystem>();

        GameObject fireShield = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Magic/Shield/Fire Shield.prefab");
        AbilityData ability = Track(ScriptableObject.CreateInstance<AbilityData>());
        ability.abilityId = "test_shield";
        ability.type = AbilityType.Magic;
        ability.delivery = AbilityDelivery.Self;
        ability.power = 35;
        ability.lifetime = 5f;
        ability.vfxPrefab = fireShield;

        Invoke(abilities, "SpawnVfx", ability, Vector3.zero);

        Transform vfx = host.transform.Find("SelfVfx_test_shield");
        Assert.That(vfx, Is.Not.Null, "Self-VFX щита должен быть привязан к игроку.");
        Assert.That(vfx.parent, Is.EqualTo(host.transform));
        Assert.That(vfx.localPosition.y, Is.InRange(0.95f, 1.2f), "Щит должен быть на высоте корпуса игрока.");
        Assert.That(vfx.localScale.x, Is.InRange(0.22f, 0.28f), "Fire Shield вокруг игрока ~1.3–1.6 м, не 10-метровый купол.");
        foreach (Collider collider in vfx.GetComponentsInChildren<Collider>(true))
            Assert.That(collider.enabled, Is.False);

        Assert.That(health.HasShield, Is.True, "Self-техника должна включать щит PlayerHealth.");
        Assert.That(health.ShieldRemaining, Is.EqualTo(35f).Within(0.01f));

        // Ближний/дальний урон идёт через один канал TakeDamage: щит съедает его первым.
        health.TakeDamage(new DamageInfo(20f, host, host.transform.position));
        Assert.That(health.Current, Is.EqualTo(maxHp), "Щит обязан поглотить урон до HP.");
        Assert.That(health.ShieldRemaining, Is.EqualTo(15f).Within(0.01f));

        // Повторный каст заменяет VFX и щит, а не плодит экземпляры.
        Invoke(abilities, "SpawnVfx", ability, Vector3.zero);
        int selfVfxCount = 0;
        foreach (Transform child in host.GetComponentsInChildren<Transform>(true))
            if (child != null && child.name.StartsWith("SelfVfx_")) selfVfxCount++;
        Assert.That(selfVfxCount, Is.EqualTo(1), "Повторный каст обязан заменить старый VFX щита.");
        Assert.That(health.ShieldRemaining, Is.EqualTo(35f).Within(0.01f));
    }

    [Test]
    public void ShieldTechniques_HaveVfx_AreBlockKind_AndResolveAsSelfMagic()
    {
        string[,] map =
        {
            { "Technique_fire_2", "Assets/Magic/Shield/Fire Shield.prefab" },
            { "Technique_body_2", "Assets/Magic/Shield/Sand Shield.prefab" },
            { "Technique_sword_2", "Assets/Magic/Shield/SciFi Shield.prefab" },
            { "Technique_fist_2", "Assets/Magic/Shield/SciFi Shield 2.prefab" },
            { "Technique_thunder_2", "Assets/Magic/Shield/Water Shield.prefab" }
        };

        for (int i = 0; i < map.GetLength(0); i++)
        {
            TechniqueData technique = AssetDatabase.LoadAssetAtPath<TechniqueData>(
                "Assets/Scripts/Cultivation/Data/Techniques/" + map[i, 0] + ".asset");
            Assert.That(technique, Is.Not.Null, "Не найдена техника " + map[i, 0]);
            Assert.That(technique.Kind, Is.EqualTo(TechniqueKind.Block), map[i, 0] + ": должен быть щитом (Block).");
            Assert.That(technique.Power, Is.GreaterThanOrEqualTo(35));
            Assert.That(technique.Lifetime, Is.InRange(4f, 6f));
            Assert.That(technique.VfxPrefab, Is.Not.Null, map[i, 0] + ": не назначен VFX щита.");
            Assert.That(AssetDatabase.GetAssetPath(technique.VfxPrefab), Is.EqualTo(map[i, 1]));
            Assert.That(CultivationAbilityBridge.IsMeleeTechnique(technique), Is.False,
                map[i, 0] + ": щит — Self-магия, а не ближняя атака (даже у школы Меча/Кулака/Тела).");
        }

        // Пять узлов-заглушек Tree_Shield_* больше не пустышки.
        foreach (string guid in AssetDatabase.FindAssets("t:TechniqueData", new[] { "Assets/Scripts/Cultivation/Data/Techniques" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (path.IndexOf("Technique_Tree_Shield_", System.StringComparison.Ordinal) < 0) continue;
            TechniqueData treeShield = AssetDatabase.LoadAssetAtPath<TechniqueData>(path);
            Assert.That(treeShield, Is.Not.Null);
            Assert.That(treeShield.Kind, Is.EqualTo(TechniqueKind.Block), path + ": Tree-щит должен быть Block.");
            Assert.That(treeShield.Power, Is.GreaterThan(0f), path + ": Tree-щит не должен быть заглушкой power=0.");
            Assert.That(treeShield.VfxPrefab, Is.Not.Null, path + ": у Tree-щита должен быть VFX.");
            Assert.That(treeShield.Lifetime, Is.InRange(4f, 6f));
        }

        // Runtime-мост превращает щит Меча в Self-магию со щитом.
        TechniqueData swordShield = AssetDatabase.LoadAssetAtPath<TechniqueData>(
            "Assets/Scripts/Cultivation/Data/Techniques/Technique_sword_2.asset");
        var host = Track(new GameObject("ShieldTechniqueBridgeProbe"));
        AbilitySystem abilitySystem = host.AddComponent<AbilitySystem>();
        CultivationAbilityBridge bridge = host.AddComponent<CultivationAbilityBridge>();
        bridge.Initialize(null, null, abilitySystem);
        Assert.That(bridge.AssignTechnique(swordShield, 3), Is.True, "Щит должен назначаться в слот 4.");

        AbilityData converted = abilitySystem.GetAbility(3);
        Assert.That(converted, Is.Not.Null);
        Assert.That(converted.type, Is.EqualTo(AbilityType.Magic));
        Assert.That(converted.delivery, Is.EqualTo(AbilityDelivery.Self));
        Assert.That(converted.power, Is.EqualTo(35));
        Assert.That(converted.lifetime, Is.EqualTo(5f).Within(0.01f));
        Assert.That(converted.vfxPrefab, Is.Not.Null);
        Assert.That(AssetDatabase.GetAssetPath(converted.vfxPrefab),
            Is.EqualTo("Assets/Magic/Shield/SciFi Shield.prefab"));
    }

    [Test]
    public void WeaponTrailController_EmitsOnlyInAttack_AndRebuildsOnWeaponSwap()
    {
        Assert.That(WeaponTrailController.ShouldEmit(false, false), Is.False);
        Assert.That(WeaponTrailController.ShouldEmit(true, false), Is.True);
        Assert.That(WeaponTrailController.ShouldEmit(true, true), Is.False);

        GameObject playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Player.prefab");
        Assert.That(playerPrefab, Is.Not.Null);
        WeaponTrailController prefabTrail = playerPrefab.GetComponent<WeaponTrailController>();
        Assert.That(prefabTrail, Is.Not.Null, "На игроке должен быть WeaponTrailController.");
        var serializedTrail = new SerializedObject(prefabTrail);
        Assert.That(serializedTrail.FindProperty("trailMaterial").objectReferenceValue, Is.Not.Null,
            "На префабе игрока должен быть назначен материал трейла из Trail-префабов.");

        WeaponData fists = AssetDatabase.LoadAssetAtPath<WeaponData>("Assets/Combat/Weapons/Fists.asset");
        WeaponData sword = AssetDatabase.LoadAssetAtPath<WeaponData>("Assets/Combat/Weapons/Sword.asset");
        Assert.That(fists, Is.Not.Null);
        Assert.That(sword, Is.Not.Null);

        var host = Track(new GameObject("WeaponTrailProbe"));
        var hand = new GameObject("R_wrist_joint");
        hand.transform.SetParent(host.transform, false);
        hand.transform.localPosition = new Vector3(0.3f, 1.2f, 0.1f);

        WeaponManager manager = host.AddComponent<WeaponManager>();
        SetField(manager, "rightHand", hand.transform);
        WeaponTrailController trail = host.AddComponent<WeaponTrailController>();
        trail.Initialize(manager, null, null);

        Assert.That(trail.TrailCount, Is.EqualTo(1), "Для кулаков нужен короткий trail у правой кисти.");
        TrailRenderer renderer = trail.TrailRenderers[0];
        Assert.That(renderer, Is.Not.Null);
        Assert.That(renderer.time, Is.InRange(0.12f, 0.2f));
        Assert.That(renderer.widthMultiplier, Is.InRange(0.05f, 0.08f));
        Assert.That(renderer.sharedMaterial, Is.Not.Null, "У трейла обязан быть материал.");
        Assert.That(renderer.emitting, Is.False, "Вне атаки trail не горит.");
        Assert.That(renderer.transform.parent, Is.EqualTo(hand.transform));

        trail.UpdateEmittingForTests(true, false);
        Assert.That(renderer.emitting, Is.True, "В окне атаки trail включается.");
        trail.UpdateEmittingForTests(false, false);
        Assert.That(renderer.emitting, Is.False);
        trail.UpdateEmittingForTests(true, true);
        Assert.That(renderer.emitting, Is.False, "В медитации/панели/смерти trail выключен.");

        manager.EquipWeapon(fists);
        Assert.That(trail.TrailCount, Is.EqualTo(1));
        Assert.That(trail.TrailRenderers[0].transform.parent, Is.EqualTo(hand.transform));

        manager.EquipWeapon(sword);
        Assert.That(manager.WeaponModelInstance, Is.Not.Null, "Меч должен быть создан в руке.");
        Assert.That(trail.TrailCount, Is.EqualTo(1), "Для меча trail крепится к кончику клинка.");
        TrailRenderer swordTrail = trail.TrailRenderers[0];
        Assert.That(swordTrail, Is.Not.Null);
        Assert.That(swordTrail.transform.parent, Is.EqualTo(manager.WeaponModelInstance.transform));
        Assert.That(swordTrail.transform.localPosition.magnitude, Is.GreaterThan(0.3f),
            "Точка трейла меча должна быть у кончика клинка, а не в рукояти.");
        Assert.That(swordTrail.sharedMaterial, Is.Not.Null);
        Assert.That(swordTrail.emitting, Is.False);

        manager.EquipWeapon(fists);
        Assert.That(manager.WeaponModelInstance, Is.Null);
        Assert.That(trail.TrailCount, Is.EqualTo(1));
        Assert.That(trail.TrailRenderers[0].transform.parent, Is.EqualTo(hand.transform),
            "После смены оружия trail пересоздаётся под текущее оружие без ошибок.");
    }

    private static void AssertDisabled(Transform root, string childName)
    {
        Transform child = FindDeep(root, childName);
        Assert.That(child, Is.Not.Null, "В префабе взрыва нет узла " + childName);
        Assert.That(child.gameObject.activeSelf, Is.False, "Тяжёлый узел " + childName + " должен быть отключён.");
    }

    private static Transform FindDeep(Transform root, string name)
    {
        Transform[] all = root.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < all.Length; i++)
            if (all[i] != null && all[i].name == name) return all[i];
        return null;
    }

    private static void SetField(object target, string name, object value)
    {
        FieldInfo field = target.GetType().GetField(name, Private);
        Assert.That(field, Is.Not.Null, "Не найдено поле " + name);
        field.SetValue(target, value);
    }

    private static void Invoke(object target, string methodName, params object[] arguments)
    {
        MethodInfo method = target.GetType().GetMethod(methodName, Private);
        Assert.That(method, Is.Not.Null, "Не найден метод " + methodName);
        method.Invoke(target, arguments);
    }
}
