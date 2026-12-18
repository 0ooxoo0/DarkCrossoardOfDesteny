using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Проверки R2-2: конфиг ресурсов AutoMap, покрытие материалов прорывов/рецептов
/// таблицами лута, чистый планировщик размещения и конфигурация компонентов.
/// </summary>
public class AutoMapGatheringTests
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

    private static bool HasReliableRoll(LootTable[] tables, string itemId, string tag)
    {
        for (int t = 0; t < tables.Length; t++)
        {
            LootTable table = tables[t];
            if (table == null || table.Rolls == null) continue;

            for (int i = 0; i < table.Rolls.Count; i++)
            {
                LootRoll roll = table.Rolls[i];
                if (roll == null || roll.item == null) continue;
                if (!roll.guaranteed && roll.chance < 0.5f) continue;

                if (!string.IsNullOrEmpty(tag))
                {
                    if (roll.item.HasBreakthroughTag(tag)) return true;
                }
                else if (roll.item.itemId == itemId)
                {
                    return true;
                }
            }
        }
        return false;
    }

    [Test]
    public void WorldResourceConfig_IsValidAndHasAllTablesAndPrefab()
    {
        WorldResourceConfig config = Resources.Load<WorldResourceConfig>(WorldResourceConfig.ResourcesPath);
        Assert.That(config, Is.Not.Null, "WorldResourceConfig должен лежать в Resources.");

        Assert.That(config.PlantLoot, Is.Not.Null);
        Assert.That(config.RockLoot, Is.Not.Null);
        Assert.That(config.TreeLoot, Is.Not.Null);
        Assert.That(config.EnemyLoot, Is.Not.Null);
        Assert.That(config.AnimalLoot, Is.Not.Null);
        Assert.That(config.LootContainerPrefab, Is.Not.Null);
        Assert.That(config.LootContainerPrefab.GetComponent<WorldLootContainer>(), Is.Not.Null,
            "Префаб контейнера должен содержать WorldLootContainer.");

        Assert.That(config.MortalHerbNodes, Is.GreaterThanOrEqualTo(3));
        Assert.That(config.SpiritHerbNodes, Is.GreaterThanOrEqualTo(2));
        Assert.That(config.JadeRockNodes, Is.GreaterThanOrEqualTo(2));
        Assert.That(config.TreeNodes, Is.GreaterThanOrEqualTo(1));
        Assert.That(config.TrainingDummies, Is.GreaterThanOrEqualTo(3));
        Assert.That(config.RespawnDelaySeconds, Is.InRange(45f, 90f));
        Assert.That(config.MinSpawnDistance, Is.GreaterThanOrEqualTo(8f));
        Assert.That(config.MaxSpawnDistance, Is.LessThanOrEqualTo(25f));
        Assert.That(config.MaxSpawnDistance, Is.GreaterThan(config.MinSpawnDistance));
    }

    [Test]
    public void LootTables_CoverAllRealmMaterials_AndAllRecipeIngredients()
    {
        WorldResourceConfig world = Resources.Load<WorldResourceConfig>(WorldResourceConfig.ResourcesPath);
        Assert.That(world, Is.Not.Null);
        LootTable[] tables = world.GetLootTables();
        Assert.That(tables.Length, Is.EqualTo(5));
        for (int i = 0; i < tables.Length; i++)
            Assert.That(tables[i], Is.Not.Null, "Пустая таблица лута в конфиге.");

        CultivationConfig config = CultivationConfig.Load();
        Assert.That(config, Is.Not.Null);
        Assert.That(config.Realms, Is.Not.Null.And.Count.GreaterThanOrEqualTo(4));

        for (int r = 0; r < config.Realms.Count; r++)
        {
            CultivationRealm realm = config.Realms[r];
            if (realm == null || realm.RequiredMaterials == null) continue;

            for (int i = 0; i < realm.RequiredMaterials.Count; i++)
            {
                string tag = realm.RequiredMaterials[i];
                Assert.That(string.IsNullOrEmpty(tag), Is.False);
                Assert.That(HasReliableRoll(tables, null, tag), Is.True,
                    "Нет надёжного источника (>=50% или гарантированно) для тега " + tag +
                    " из реалма " + realm.RealmName);
            }
        }

        Assert.That(config.AlchemyRecipes, Is.Not.Null.And.Count.EqualTo(5));
        for (int r = 0; r < config.AlchemyRecipes.Count; r++)
        {
            AlchemyRecipe recipe = config.AlchemyRecipes[r];
            Assert.That(recipe, Is.Not.Null, "Пустой рецепт в CultivationConfig.");
            Assert.That(recipe.Ingredients, Is.Not.Null.And.Count.GreaterThan(0));

            for (int i = 0; i < recipe.Ingredients.Count; i++)
            {
                AlchemyIngredient ingredient = recipe.Ingredients[i];
                Assert.That(ingredient, Is.Not.Null);
                Assert.That(ingredient.Item, Is.Not.Null, "У рецепта " + recipe.RecipeId + " пустой ингредиент.");
                Assert.That(HasReliableRoll(tables, ingredient.Item.itemId, null), Is.True,
                    "Ингредиент " + ingredient.Item.itemId + " рецепта " + recipe.RecipeId +
                    " не добывается из таблиц WorldResourceConfig.");
            }
        }
    }

    [Test]
    public void Planner_IsDeterministic_EnoughNodes_AndRespectsDistances()
    {
        WorldResourceConfig config = Resources.Load<WorldResourceConfig>(WorldResourceConfig.ResourcesPath);
        Assert.That(config, Is.Not.Null);

        Vector3 origin = new Vector3(12f, 0f, -7f);
        const float terrainHeight = 40f;
        const float waterLevel = 28f;

        List<WorldContentPlacement> first = WorldContentPlanner.Plan(
            origin, config, (x, z) => terrainHeight, (x, z) => 8f, waterLevel);
        List<WorldContentPlacement> second = WorldContentPlanner.Plan(
            origin, config, (x, z) => terrainHeight, (x, z) => 8f, waterLevel);

        int expected = config.MortalHerbNodes + config.SpiritHerbNodes + config.JadeRockNodes +
                       config.TreeNodes + config.TrainingDummies + 2;
        Assert.That(first.Count, Is.EqualTo(expected), "Планировщик должен разместить все запланированные объекты.");
        Assert.That(second.Count, Is.EqualTo(first.Count));

        var counts = new Dictionary<WorldContentKind, int>();
        for (int i = 0; i < first.Count; i++)
        {
            Assert.That(first[i].Kind, Is.EqualTo(second[i].Kind));
            Assert.That((first[i].Position - second[i].Position).sqrMagnitude, Is.LessThan(0.0001f),
                "Планировщик должен быть детерминированным.");
            Assert.That(first[i].Position.y, Is.EqualTo(terrainHeight).Within(0.001f));

            if (!counts.ContainsKey(first[i].Kind)) counts[first[i].Kind] = 0;
            counts[first[i].Kind]++;

            float dx = first[i].Position.x - origin.x;
            float dz = first[i].Position.z - origin.z;
            float distance = Mathf.Sqrt(dx * dx + dz * dz);

            if (first[i].Kind == WorldContentKind.TrainingDummy)
            {
                Assert.That(distance, Is.InRange(config.DummyMinDistance - 0.01f, config.DummyMaxDistance + 0.01f));
            }
            else if (first[i].Kind == WorldContentKind.AlchemyStation || first[i].Kind == WorldContentKind.Altar)
            {
                Assert.That(distance, Is.InRange(3f, 5f), "Станция должна стоять в 3–5 м от старта.");
            }
            else
            {
                Assert.That(distance, Is.InRange(config.MinSpawnDistance - 0.01f, config.MaxSpawnDistance + 0.01f));
            }
        }

        Assert.That(counts[WorldContentKind.MortalHerb], Is.EqualTo(config.MortalHerbNodes));
        Assert.That(counts[WorldContentKind.SpiritHerb], Is.EqualTo(config.SpiritHerbNodes));
        Assert.That(counts[WorldContentKind.JadeRock], Is.EqualTo(config.JadeRockNodes));
        Assert.That(counts[WorldContentKind.Tree], Is.EqualTo(config.TreeNodes));
        Assert.That(counts[WorldContentKind.TrainingDummy], Is.EqualTo(config.TrainingDummies));
        Assert.That(counts[WorldContentKind.AlchemyStation], Is.EqualTo(1));
        Assert.That(counts[WorldContentKind.Altar], Is.EqualTo(1));

        Assert.That(counts[WorldContentKind.MortalHerb], Is.GreaterThanOrEqualTo(3));
        Assert.That(counts[WorldContentKind.SpiritHerb], Is.GreaterThanOrEqualTo(2));
        Assert.That(counts[WorldContentKind.JadeRock], Is.GreaterThanOrEqualTo(2));
        Assert.That(counts[WorldContentKind.Tree], Is.GreaterThanOrEqualTo(1));
        Assert.That(counts[WorldContentKind.TrainingDummy], Is.GreaterThanOrEqualTo(3));

        float minSepSq = config.MinSeparation * config.MinSeparation;
        for (int i = 0; i < first.Count; i++)
        {
            for (int j = i + 1; j < first.Count; j++)
            {
                float dx = first[i].Position.x - first[j].Position.x;
                float dz = first[i].Position.z - first[j].Position.z;
                Assert.That(dx * dx + dz * dz, Is.GreaterThanOrEqualTo(minSepSq - 0.0001f),
                    "Объекты не должны спавниться друг в друге.");
            }
        }
    }

    [Test]
    public void Planner_SkipsWaterAndSteepSlopes()
    {
        WorldResourceConfig config = Resources.Load<WorldResourceConfig>(WorldResourceConfig.ResourcesPath);
        Assert.That(config, Is.Not.Null);

        const float waterLevel = 28f;
        var origin = Vector3.zero;

        // Вода при x <= 0, крутой склон при z <= 0; валидна только четверть строго x > 0, z > 0.
        // Граница невалидна, чтобы контракт предикатов совпадал с проверками Position.x/z > 0 ниже.
        List<WorldContentPlacement> placements = WorldContentPlanner.Plan(
            origin, config,
            (x, z) => x <= 0f ? waterLevel - 5f : 50f,
            (x, z) => z <= 0f ? 55f : 6f,
            waterLevel);

        int expected = config.MortalHerbNodes + config.SpiritHerbNodes + config.JadeRockNodes +
                       config.TreeNodes + config.TrainingDummies + 2; // + печь и Алтарь
        Assert.That(placements.Count, Is.EqualTo(expected));

        int stations = 0;
        for (int i = 0; i < placements.Count; i++)
        {
            if (placements[i].Kind == WorldContentKind.AlchemyStation ||
                placements[i].Kind == WorldContentKind.Altar)
            {
                stations++;
            }
            Assert.That(placements[i].Position.x, Is.GreaterThan(0f), "Узел не должен спавниться в воде.");
            Assert.That(placements[i].Position.z, Is.GreaterThan(0f), "Узел не должен спавниться на склоне.");
            Assert.That(placements[i].Position.y, Is.EqualTo(50f).Within(0.001f));
        }
        Assert.That(stations, Is.EqualTo(2), "Печь и Алтарь тоже обязаны избегать воды и склонов.");
    }

    [Test]
    public void Components_CanBeConfiguredAtRuntime()
    {
        WorldResourceConfig config = Resources.Load<WorldResourceConfig>(WorldResourceConfig.ResourcesPath);
        Assert.That(config, Is.Not.Null);

        var harvestHost = Track(new GameObject("HarvestTest"));
        HarvestableObject harvest = harvestHost.AddComponent<HarvestableObject>();
        harvest.Configure(ResourceType.Stone, 2, 25f, config.RockLoot);
        Assert.That(harvest.GetResourceType(), Is.EqualTo(ResourceType.Stone));
        Assert.That(harvest.GetLevel(), Is.EqualTo(2));
        Assert.That(harvest.MaxHealth, Is.EqualTo(25f));
        Assert.That(harvest.CurrentHealth, Is.EqualTo(25f));
        Assert.That(harvest.LootTable, Is.EqualTo(config.RockLoot));

        var enemyHost = Track(new GameObject("EnemyTest"));
        enemyHost.AddComponent<CapsuleCollider>();
        EnemyHealth enemy = enemyHost.AddComponent<EnemyHealth>();
        enemy.Configure(config.EnemyLoot, 15, true, 0f, 40f);
        Assert.That(enemy.MaxHealth, Is.EqualTo(40f));
        Assert.That(enemy.CurrentHealth, Is.EqualTo(40f));
        Assert.That(enemy.LootTable, Is.EqualTo(config.EnemyLoot));
        Assert.That(enemy.ExperienceReward, Is.EqualTo(15));
        Assert.That(enemy.DestroyOnDeath, Is.True);
        Assert.That(enemy.DestroyDelay, Is.EqualTo(0f));

        enemy.TakeDamage(new DamageInfo(10f, null, Vector3.zero));
        Assert.That(enemy.CurrentHealth, Is.EqualTo(30f).Within(0.001f));
        Assert.That(enemy.IsDead, Is.False);

        var lootHost = Track(new GameObject("LootServiceTest"));
        WorldLootService lootService = lootHost.AddComponent<WorldLootService>();
        lootService.Configure(config.LootContainerPrefab);
        Assert.That(lootService.ContainerPrefab, Is.EqualTo(config.LootContainerPrefab));
    }
}
