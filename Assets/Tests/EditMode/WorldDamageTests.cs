using System.Collections.Generic;
using System.Reflection;
using DarkCrossroad.World;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Урон по животным и паукам: trigger-коллайдеры животных ловят удары/магию и дают лут,
/// пауки убиваются через IDamageable, а планировщик спавнит их группами в скрытых зонах.
/// </summary>
public class WorldDamageTests
{
    private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;

    private readonly List<Object> created = new List<Object>();
    private float savedTimeScale;

    [SetUp]
    public void SetUp()
    {
        savedTimeScale = Time.timeScale;
    }

    [TearDown]
    public void TearDown()
    {
        Time.timeScale = savedTimeScale;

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
    public void AnimalAI_ReplacesSolidColliders_WithSingleTriggerCapsule()
    {
        var host = Track(new GameObject("AnimalColliderProbe"));
        var model = new GameObject("Model");
        model.transform.SetParent(host.transform, false);
        BoxCollider modelBox = model.AddComponent<BoxCollider>();
        CapsuleCollider rootCapsule = host.AddComponent<CapsuleCollider>();
        rootCapsule.isTrigger = false;

        var ai = host.AddComponent<AnimalAI>();
        Invoke(ai, "Awake");

        Collider[] colliders = host.GetComponentsInChildren<Collider>(true);
        Assert.That(colliders.Length, Is.EqualTo(1), "У животного должен остаться ровно один коллайдер.");
        CapsuleCollider capsule = colliders[0] as CapsuleCollider;
        Assert.That(capsule, Is.Not.Null, "Коллайдер животного обязан быть капсулой.");
        Assert.That(capsule.isTrigger, Is.True,
            "Коллайдер животного обязан быть триггером, чтобы не блокировать игрока и камеру.");
        Assert.That(capsule.enabled, Is.True);
        Assert.That(capsule.radius, Is.InRange(0.35f, 0.45f));
        Assert.That(capsule.height, Is.InRange(1.0f, 1.2f));
        Assert.That(modelBox == null || modelBox.enabled == false, Is.True,
            "Твёрдая коробка модели не должна оставаться активной.");
    }

    [Test]
    public void AnimalWithTriggerCapsule_TakesHitboxDamage_AndDropsAnimalLoot()
    {
        WorldResourceConfig config = Resources.Load<WorldResourceConfig>(WorldResourceConfig.ResourcesPath);
        Assert.That(config, Is.Not.Null, "Нужен WorldResourceConfig для таблицы лута животных.");
        Assert.That(config.AnimalLoot, Is.Not.Null);

        var lootHost = Track(new GameObject("AnimalLootServiceProbe"));
        WorldLootService service = lootHost.AddComponent<WorldLootService>();
        service.Configure(config.LootContainerPrefab);

        var animalHost = Track(new GameObject("AnimalDamageProbe"));
        animalHost.transform.position = Vector3.zero;
        HarvestableObject health = animalHost.AddComponent<HarvestableObject>();
        health.Configure(ResourceType.Crate, 1, 10f, config.AnimalLoot);
        var ai = animalHost.AddComponent<AnimalAI>();
        Invoke(ai, "Awake");

        var ownerHost = Track(new GameObject("AnimalDamageOwner"));
        ownerHost.transform.position = new Vector3(0f, 0f, -2f);

        var hitboxHost = Track(new GameObject("AnimalDamageHitbox"));
        hitboxHost.transform.position = new Vector3(0f, 0.5f, 0f);
        BoxCollider collider = hitboxHost.AddComponent<BoxCollider>();
        collider.size = new Vector3(1f, 1f, 1f);
        collider.isTrigger = true;
        CombatHitbox hitbox = hitboxHost.AddComponent<CombatHitbox>();
        Invoke(hitbox, "Awake");
        hitbox.Configure(15f, CombatTeam.Player, ownerHost.transform);
        hitbox.RequireLineOfSight = false;
        hitbox.TargetLayers = ~0;
        hitbox.PeriodicImpacts = true; // без хит-стопа/VFX в EditMode-проверке урона
        hitbox.SetActive(true);

        Physics.SyncTransforms();
        Invoke(hitbox, "FixedUpdate");

        Assert.That(health.WillDie, Is.True,
            "CombatHitbox обязан наносить урон животному через trigger-капсулу.");
        Assert.That(health.IsDead, Is.False, "Смерть животного откладывается до конца кадра.");

        Invoke(health, "LateUpdate");

        WorldLootContainer container = lootHost.GetComponentInChildren<WorldLootContainer>(true);
        Assert.That(container, Is.Not.Null,
            "Смерть животного обязана создать контейнер лута через WorldLootService.");
        Assert.That(container.IsEmpty, Is.False, "Контейнер животного должен содержать добычу.");
    }

    [Test]
    public void MagicCollision_FindsAnimalTriggerCapsule()
    {
        var animalHost = Track(new GameObject("AnimalMagicProbe"));
        animalHost.transform.position = Vector3.zero;
        HarvestableObject health = animalHost.AddComponent<HarvestableObject>();
        health.Configure(ResourceType.Crate, 1, 30f, null);
        var ai = animalHost.AddComponent<AnimalAI>();
        Invoke(ai, "Awake");
        Physics.SyncTransforms();

        var spec = new MagicSpellSpec
        {
            Owner = null,
            Layers = ~0,
            Radius = 1f,
            CollisionLayers = ~0
        };

        bool hit = MagicCollision.TrySweep(
            spec,
            new Vector3(-3f, 0.5f, 0f),
            Vector3.right,
            10f,
            out RaycastHit raycastHit);

        Assert.That(hit, Is.True, "Луч снаряда обязан находить животное с trigger-капсулой.");
        Assert.That(raycastHit.collider, Is.Not.Null);
        Assert.That(raycastHit.collider.GetComponentInParent<IDamageable>(), Is.SameAs(health),
            "Попадание должно указывать на HarvestableObject животного.");
    }

    [Test]
    public void SwarmSpider_ImplementsDamageable_AndSquashDecalOnDeath()
    {
        var spiderHost = Track(new GameObject("SpiderDamageProbe"));
        var spider = spiderHost.AddComponent<SwarmSpider>();
        Invoke(spider, "Awake");

        Assert.That(spider, Is.InstanceOf<IDamageable>());
        var damageable = (IDamageable)spider;
        Assert.That(damageable.Team, Is.EqualTo(CombatTeam.Neutral));
        Assert.That(damageable.DamageRoot, Is.SameAs(spiderHost.transform));
        Assert.That(damageable.IsDead, Is.False);
        Assert.That(spiderHost.GetComponent<Collider>(), Is.Not.Null,
            "У паука должен быть коллайдер для попаданий.");
        Assert.That(spiderHost.GetComponent<Collider>().isTrigger, Is.True);

        damageable.TakeDamage(new DamageInfo(5f, null, spiderHost.transform.position));

        Assert.That(spider.IsSquashed, Is.True, "Любой урон обязан убивать паука.");
        Assert.That(damageable.IsDead, Is.True);
    }

    [Test]
    public void SwarmSpider_TriggerCollider_CoversWorldSize_AndDoesNotBlock()
    {
        var spiderHost = Track(new GameObject("SpiderColliderProbe"));
        spiderHost.transform.localScale = Vector3.one * 0.28f;
        var spider = spiderHost.AddComponent<SwarmSpider>();
        Invoke(spider, "Awake");
        spider.Initialize(null, null, 0.9f, 45f);

        CapsuleCollider capsule = spiderHost.GetComponent<CapsuleCollider>();
        Assert.That(capsule, Is.Not.Null);
        Assert.That(capsule.isTrigger, Is.True);
        Assert.That(capsule.enabled, Is.True);

        float worldRadius = capsule.radius * 0.28f;
        float worldHeight = capsule.height * 0.28f;
        Assert.That(worldRadius, Is.GreaterThan(0.25f), "Мировой радиус коллайдера паука слишком мал для удара.");
        Assert.That(worldHeight, Is.GreaterThan(0.6f), "Мировая высота коллайдера паука слишком мала.");
    }

    [Test]
    public void SpiderSpawnPlanner_UsesHiddenZonesAtDistance_AndGroupsOfTwoToFour()
    {
        var settings = new SwarmSpiderSpawnSettings();
        var player = new Vector3(0f, 0f, 0f);
        Vector3 cameraForward = Vector3.forward; // камера смотрит в +Z
        const float terrainHeight = 50f;
        const float waterLevel = 40f;

        bool excludedCalled = false;
        var rng = new System.Random(12345);
        var positions = new List<Vector3>();

        bool planned = SwarmSpiderSpawnPlanner.TryPlanGroup(
            player,
            cameraForward,
            settings,
            (x, z) => terrainHeight,
            (x, z) => 10f,
            waterLevel,
            (x, z) => { excludedCalled = true; return false; },
            rng,
            out Vector3 anchor,
            positions);

        Assert.That(planned, Is.True, "Планировщик обязан найти скрытую зону.");
        Assert.That(excludedCalled, Is.True, "Проверка дорог/POI должна вызываться.");
        Assert.That(positions.Count, Is.InRange(2, 4), "Группа пауков должна состоять из 2–4 особей.");

        float distance = Flat(anchor - player).magnitude;
        Assert.That(distance, Is.InRange(16f, 35f), "Якорь группы обязан быть на расстоянии 16–35 м.");
        float viewAngle = Vector3.Angle(cameraForward, Flat(anchor - player));
        Assert.That(viewAngle, Is.GreaterThanOrEqualTo(79.5f),
            "Зона спавна не должна попадать в конус обзора камеры впереди.");

        for (int i = 0; i < positions.Count; i++)
        {
            Assert.That(positions[i].y, Is.EqualTo(terrainHeight).Within(0.001f));
            float fromAnchor = Flat(positions[i] - anchor).magnitude;
            Assert.That(fromAnchor, Is.LessThanOrEqualTo(3.05f),
                "Особи группы должны быть в радиусе ~1.5–3 м от якоря.");
        }
    }

    [Test]
    public void SpiderSpawnPlanner_RejectsWaterSlopeRoads_AndLimits()
    {
        var settings = new SwarmSpiderSpawnSettings();
        Vector3 player = Vector3.zero;
        Vector3 viewForward = Vector3.forward;

        // Все точки — вода: планировщик обязан отказаться от спавна.
        var rng = new System.Random(7);
        var positions = new List<Vector3>();
        bool planned = SwarmSpiderSpawnPlanner.TryPlanGroup(
            player, viewForward, settings,
            (x, z) => 10f, (x, z) => 0f, 20f, null, rng, out _, positions);
        Assert.That(planned, Is.False, "В воде пауки спавниться не должны.");
        Assert.That(positions.Count, Is.EqualTo(0));

        // Крутой склон: тоже отказ.
        planned = SwarmSpiderSpawnPlanner.TryPlanGroup(
            player, viewForward, settings,
            (x, z) => 50f, (x, z) => 45f, 10f, null, new System.Random(8), out _, positions);
        Assert.That(planned, Is.False, "На склоне круче 30° пауки спавниться не должны.");

        // Дорога/POI: тоже отказ.
        planned = SwarmSpiderSpawnPlanner.TryPlanGroup(
            player, viewForward, settings,
            (x, z) => 50f, (x, z) => 5f, 10f, (x, z) => true, new System.Random(9), out _, positions);
        Assert.That(planned, Is.False, "На дороге/POI пауки спавниться не должны.");

        // Точка прямо перед камерой (в конусе обзора) не считается скрытой.
        Assert.That(SwarmSpiderSpawnPlanner.IsHiddenFromView(
            Vector3.zero, new Vector3(0f, 0f, 20f), viewForward, 80f), Is.False);
        Assert.That(SwarmSpiderSpawnPlanner.IsHiddenFromView(
            Vector3.zero, new Vector3(0f, 0f, -20f), viewForward, 80f), Is.True,
            "Точка за спиной должна считаться скрытой.");

        // Лимиты групп/особей и интервал.
        Assert.That(SwarmSpiderSpawnPlanner.CanSpawnGroup(0, 0, 12, 4), Is.True);
        Assert.That(SwarmSpiderSpawnPlanner.CanSpawnGroup(12, 0, 12, 4), Is.False,
            "Лимит живых особей должен блокировать спавн.");
        Assert.That(SwarmSpiderSpawnPlanner.CanSpawnGroup(0, 4, 12, 4), Is.False,
            "Лимит групп должен блокировать спавн.");
        Assert.That(SwarmSpiderSpawnPlanner.ClampGroupSize(4, 10, 12, 2), Is.EqualTo(2),
            "Размер группы обязан урезаться под остаток лимита.");
        Assert.That(SwarmSpiderSpawnPlanner.ClampGroupSize(4, 12, 12, 2), Is.EqualTo(0));
        Assert.That(SwarmSpiderSpawnPlanner.ClampGroupSize(4, 11, 12, 2), Is.EqualTo(0),
            "При одном свободном слоте группа не создаётся: только 2–4 особи.");

        float interval = SwarmSpiderSpawnPlanner.RollGroupInterval(8f, 15f, new System.Random(1));
        Assert.That(interval, Is.InRange(8f, 15f));
    }

    [Test]
    public void SpiderSpawnPlanner_ExcludesSafeZone_AndDefaultsSoftenIdleStart()
    {
        var settings = new SwarmSpiderSpawnSettings
        {
            MinDistance = 5f,
            MaxDistance = 8f,
            MinViewAngleDegrees = 0f,
            SafeZoneRadius = 15f
        };
        Vector3 player = Vector3.zero;
        var safeZones = new List<Vector3> { player };
        var positions = new List<Vector3>();

        bool planned = SwarmSpiderSpawnPlanner.TryPlanGroup(
            player, Vector3.zero, settings,
            (x, z) => 50f, (x, z) => 0f, 10f, null, new System.Random(42),
            out _, positions, safeZones);
        Assert.That(planned, Is.False, "Точки в радиусе безопасной зоны Алтаря/старта запрещены.");
        Assert.That(positions.Count, Is.EqualTo(0));

        Assert.That(SwarmSpiderSpawnPlanner.IsInsideSafeZone(3f, 4f, safeZones, 14f), Is.True);
        Assert.That(SwarmSpiderSpawnPlanner.IsInsideSafeZone(15f, 0f, safeZones, 14f), Is.False);

        planned = SwarmSpiderSpawnPlanner.TryPlanGroup(
            player, Vector3.zero, settings,
            (x, z) => 50f, (x, z) => 0f, 10f, null, new System.Random(42),
            out Vector3 anchor, positions, new List<Vector3> { new Vector3(100f, 0f, 100f) });
        Assert.That(planned, Is.True, "Вдали от безопасной зоны спавн разрешён.");
        Assert.That(Flat(anchor - player).magnitude, Is.InRange(5f, 8f));

        var spawnerHost = Track(new GameObject("SpiderDefaultsProbe"));
        var spawner = spawnerHost.AddComponent<SwarmSpiderSpawner>();
        float initialDelay = GetField<float>(spawner, "_initialDelay");
        int maxGroups = GetField<int>(spawner, "_maxGroups");
        float intervalMin = GetField<float>(spawner, "_groupIntervalMin");
        float intervalMax = GetField<float>(spawner, "_groupIntervalMax");
        float safeRadius = GetField<float>(spawner, "_safeZoneRadius");
        int groupSizeMax = GetField<int>(spawner, "_groupSizeMax");
        Assert.That(initialDelay, Is.InRange(8f, 12f));
        Assert.That(maxGroups, Is.InRange(2, 3));
        Assert.That(intervalMin, Is.InRange(18f, 30f));
        Assert.That(intervalMax, Is.InRange(intervalMin, 30f));
        Assert.That(safeRadius, Is.InRange(12f, 15f));
        Assert.That(GetField<int>(spawner, "_groupSizeMin"), Is.EqualTo(2));
        Assert.That(groupSizeMax, Is.EqualTo(4));
        Assert.That(GetField<float>(spawner, "_minSpawnDistance"), Is.EqualTo(16f));
        Assert.That(GetField<float>(spawner, "_maxSpawnDistance"), Is.EqualTo(35f));
        Assert.That(GetField<float>(spawner, "_despawnDistance"), Is.EqualTo(45f));

        var spiderHost = Track(new GameObject("SpiderSoftDefaultsProbe"));
        var spider = spiderHost.AddComponent<SwarmSpider>();
        float biteDamage = GetField<float>(spider, "_biteDamage");
        float biteCooldown = GetField<float>(spider, "_biteCooldown");
        float squashDelay = GetField<float>(spider, "_contactSquashDelay");
        float decalLifetime = GetField<float>(spider, "_decalLifetime");
        float squashMinSpeed = GetField<float>(spider, "_squashMinPlayerSpeed");
        Assert.That(biteDamage, Is.InRange(2f, 3f));
        Assert.That(biteCooldown, Is.InRange(2.5f, 3f));
        Assert.That(squashDelay, Is.GreaterThan(0f).And.LessThan(biteCooldown),
            "Паук кусает не более одного раза до раздавливания.");
        Assert.That(squashMinSpeed, Is.GreaterThan(0f));
        Assert.That(decalLifetime, Is.InRange(20f, 30f), "Декали должны исчезать.");

        // Idle-симуляция 120 с у старта: даже при максимальных группах потеря HP ограничена.
        int worstGroups = 1 + Mathf.FloorToInt((120f - initialDelay) / intervalMin);
        float worstLoss = worstGroups * groupSizeMax * biteDamage;
        Assert.That(worstLoss, Is.LessThanOrEqualTo(40f),
            "Бездействие у старта не должно сливать HP постоянным потоком (worst=" + worstLoss + ").");
    }

    [Test]
    public void TrainingDummy_HasHealthBarReaction_Loot_AndDiesInExpectedHits()
    {
        WorldResourceConfig config = Resources.Load<WorldResourceConfig>(WorldResourceConfig.ResourcesPath);
        Assert.That(config, Is.Not.Null);
        Assert.That(config.EnemyLoot, Is.Not.Null);

        var dummyHost = Track(new GameObject("TrainingDummyProbe"));
        dummyHost.transform.position = Vector3.zero;
        var visual = Track(GameObject.CreatePrimitive(PrimitiveType.Capsule));
        Renderer visualRenderer = visual.GetComponent<Renderer>();
        Object.DestroyImmediate(visual.GetComponent<Collider>());
        visual.transform.SetParent(dummyHost.transform, false);

        EnemyHealth health = AutoMapWorldContentBootstrap.ConfigureTrainingDummy(
            dummyHost, config, visualRenderer);

        Assert.That(dummyHost.GetComponent<EnemyHealthBar>(), Is.Not.Null,
            "У манекена обязан быть world-space HP-бар.");
        Assert.That(dummyHost.GetComponent<EnemyHitReaction>(), Is.Not.Null,
            "У манекена обязана быть реакция на удар (вспышка).");
        Assert.That(health.MaxHealth, Is.EqualTo(45f), "Учебный манекен — 45 HP.");
        Assert.That(health.LootTable, Is.SameAs(config.EnemyLoot), "С манекена выпадает вражеский лут.");

        EnemyHealthBar bar = dummyHost.GetComponent<EnemyHealthBar>();
        health.TakeDamage(new DamageInfo(20f, dummyHost, Vector3.zero));
        Assert.That(health.CurrentHealth, Is.EqualTo(25f).Within(0.01f));
        Assert.That(bar.IsVisibleForTests, Is.True,
            "После первого урона HP-бар обязан стать видимым.");

        health.TakeDamage(new DamageInfo(20f, dummyHost, Vector3.zero));
        Assert.That(health.WillDie, Is.False, "После двух ударов мечом (20+20) манекен ещё жив.");
        health.TakeDamage(new DamageInfo(20f, dummyHost, Vector3.zero));
        Assert.That(health.WillDie, Is.True, "Третий удар мечом (20) добивает 45 HP манекен.");

        // Второй манекен: два фаербола по 35 убивают 45 HP.
        var secondHost = Track(new GameObject("TrainingDummyProbe2"));
        EnemyHealth second = AutoMapWorldContentBootstrap.ConfigureTrainingDummy(secondHost, config);
        second.TakeDamage(new DamageInfo(35f, secondHost, Vector3.zero));
        Assert.That(second.WillDie, Is.False, "Один фаербол (35) не убивает 45 HP манекен.");
        second.TakeDamage(new DamageInfo(35f, secondHost, Vector3.zero));
        Assert.That(second.WillDie, Is.True, "Два фаербола (35+35) убивают манекен.");
    }

    private static Vector3 Flat(Vector3 value)
    {
        value.y = 0f;
        return value;
    }

    private static void Invoke(object target, string methodName, params object[] arguments)
    {
        MethodInfo method = target.GetType().GetMethod(methodName, Private);
        Assert.That(method, Is.Not.Null, "Не найден приватный метод " + methodName);
        method.Invoke(target, arguments);
    }

    private static T GetField<T>(object target, string name)
    {
        FieldInfo field = target.GetType().GetField(name, Private);
        Assert.That(field, Is.Not.Null, "Не найдено поле " + name);
        return (T)field.GetValue(target);
    }
}
