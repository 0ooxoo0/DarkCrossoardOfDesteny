using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>Проверки ассета RetentionConfig в Resources и его ссылок на ItemData/ItemCatalog.</summary>
public class RetentionAssetTests
{
    private static readonly Dictionary<string, int> ExpectedPrices = new Dictionary<string, int>
    {
        { "qi_return", 10 },
        { "healing", 12 },
        { "herb_mortal", 6 },
        { "herb_spirit", 16 },
        { "ore_jade", 20 },
        { "core_beast", 28 },
        { "essence_golden", 35 },
        { "enlightenment", 30 },
        { "seed_fire", 60 },
        { "seed_body", 60 },
        { "seed_thunder", 60 },
        { "breakthrough_veins", 90 }
    };

    [Test]
    public void RetentionConfig_LoadsFromResources_WithValidTasksAndShop()
    {
        RetentionConfig config = Resources.Load<RetentionConfig>(RetentionConfig.ResourcesPath);
        Assert.That(config, Is.Not.Null, "Resources/Retention/RetentionConfig.asset обязан существовать.");
        Assert.That(config.DefaultSeed, Is.GreaterThan(0));
        Assert.That(config.RerollCost, Is.EqualTo(20));
        Assert.That(config.DaySealReward, Is.EqualTo(12));
        Assert.That(config.StreakShieldMax, Is.EqualTo(2));
        Assert.That(config.StreakShieldEveryDays, Is.EqualTo(7));

        Assert.That(config.TotalDailyStones, Is.EqualTo(50));
        Assert.That(config.Tasks, Is.Not.Null.And.Count.EqualTo(6));
        var taskIds = new HashSet<string>();
        for (int i = 0; i < config.Tasks.Count; i++)
        {
            RetentionTaskConfig task = config.Tasks[i];
            Assert.That(task, Is.Not.Null);
            Assert.That(string.IsNullOrWhiteSpace(task.id), Is.False);
            Assert.That(taskIds.Add(task.id), Is.True, "ID заданий должны быть уникальны: " + task.id);
            Assert.That(task.target, Is.GreaterThan(0), "Цель задания должна быть > 0.");
            Assert.That(task.reward, Is.GreaterThan(0), "Награда задания должна быть > 0.");
        }

        Assert.That(taskIds.SetEquals(new[]
        {
            RetentionDailyTasks.Meditate,
            RetentionDailyTasks.Cast,
            RetentionDailyTasks.Xp,
            RetentionDailyTasks.Brew,
            RetentionDailyTasks.Gather,
            RetentionDailyTasks.Hunt
        }), Is.True);
        Assert.That(config.Tasks[0].id, Is.EqualTo(RetentionDailyTasks.Meditate));
        Assert.That(config.Tasks[0].target, Is.EqualTo(60));
        Assert.That(config.Tasks[0].reward, Is.EqualTo(8));
        Assert.That(config.Tasks[4].id, Is.EqualTo(RetentionDailyTasks.Gather));
        Assert.That(config.Tasks[4].target, Is.EqualTo(3));
        Assert.That(config.Tasks[4].reward, Is.EqualTo(10));
        Assert.That(config.Tasks[5].id, Is.EqualTo(RetentionDailyTasks.Hunt));
        Assert.That(config.Tasks[5].target, Is.EqualTo(2));
        Assert.That(config.Tasks[5].reward, Is.EqualTo(10));

        Assert.That(config.StreakRewards, Is.EqualTo(new[] { 5, 5, 8, 8, 12, 12, 25 }));

        Assert.That(config.ShopEntries, Is.Not.Null.And.Count.GreaterThanOrEqualTo(12));
        var entryIds = new HashSet<string>();
        for (int i = 0; i < config.ShopEntries.Count; i++)
        {
            RetentionShopEntryConfig entry = config.ShopEntries[i];
            Assert.That(entry, Is.Not.Null);
            Assert.That(string.IsNullOrWhiteSpace(entry.id), Is.False);
            Assert.That(entryIds.Add(entry.id), Is.True, "ID товаров должны быть уникальны: " + entry.id);
            Assert.That(entry.item, Is.Not.Null, "У товара " + entry.id + " нет ссылки ItemData.");
            Assert.That(entry.itemId, Is.Not.Null.And.Not.Empty);
            Assert.That(entry.item.itemId, Is.EqualTo(entry.itemId),
                "itemId товара " + entry.id + " не совпадает с ассетом ItemData.");
            Assert.That(entry.price, Is.GreaterThan(0));
            Assert.That(entry.quantity, Is.GreaterThan(0));
            Assert.That(entry.limit, Is.GreaterThan(0));
        }

        foreach (KeyValuePair<string, int> pair in ExpectedPrices)
        {
            RetentionShopEntryConfig entry = config.FindShopEntry(pair.Key);
            Assert.That(entry, Is.Not.Null, "Нет товара лавки: " + pair.Key);
            Assert.That(entry.price, Is.EqualTo(pair.Value), "Неверная цена товара " + pair.Key);
        }

        Assert.That(config.FindShopEntry("herb_mortal").quantity, Is.EqualTo(2));
        Assert.That(config.FindShopEntry("seed_fire").LimitKind, Is.EqualTo(RetentionShopLimitKind.OncePerSave));
        Assert.That(config.FindShopEntry("seed_body").LimitKind, Is.EqualTo(RetentionShopLimitKind.OncePerSave));
        Assert.That(config.FindShopEntry("seed_thunder").LimitKind, Is.EqualTo(RetentionShopLimitKind.OncePerSave));
        Assert.That(config.FindShopEntry("breakthrough_veins").LimitKind, Is.EqualTo(RetentionShopLimitKind.Weekly));

        ItemCatalog catalog = AssetDatabase.LoadAssetAtPath<ItemCatalog>("Assets/Resources/Items/ItemCatalog.asset");
        Assert.That(catalog, Is.Not.Null);
        for (int i = 0; i < config.ShopEntries.Count; i++)
        {
            string itemId = config.ShopEntries[i].ResolvedItemId;
            Assert.That(catalog.FindById(itemId), Is.Not.Null,
                "Товар " + itemId + " отсутствует в ItemCatalog.");
        }
    }

    [Test]
    public void SeedItems_AreLocalized_AndExplainInventoryUse()
    {
        string[] paths =
        {
            "Assets/Combat/Items/Seed_Fire.asset",
            "Assets/Combat/Items/Seed_Body.asset",
            "Assets/Combat/Items/Seed_Thunder.asset"
        };
        string[] expectedNames = { "Семя Дао Огня", "Семя Дао Тела", "Семя Дао Грома" };

        for (int i = 0; i < paths.Length; i++)
        {
            ItemData seed = AssetDatabase.LoadAssetAtPath<ItemData>(paths[i]);
            Assert.That(seed, Is.Not.Null, "Не найден ассет " + paths[i]);
            Assert.That(seed.DisplayName, Is.EqualTo(expectedNames[i]),
                "Имя семени должно быть на русском: " + paths[i]);
            Assert.That(seed.description, Does.Contain("Открывает Путь"));
            Assert.That(seed.description.ToLowerInvariant(), Does.Contain("инвентар"),
                "Описание должно объяснять использование в инвентаре.");
            Assert.That(seed.useKind, Is.EqualTo(ItemUseKind.DaoSeed));
        }
    }

    [Test]
    public void RetentionConfig_CreateDefault_MatchesBasicShape()
    {
        RetentionConfig config = RetentionConfig.CreateDefault();
        try
        {
            Assert.That(config.Tasks, Has.Count.EqualTo(6));
            Assert.That(config.TotalDailyStones, Is.EqualTo(50));
            Assert.That(config.StreakShieldMax, Is.EqualTo(2));
            Assert.That(config.StreakShieldEveryDays, Is.EqualTo(7));
            RetentionConfig asset = Resources.Load<RetentionConfig>(RetentionConfig.ResourcesPath);
            Assert.That(asset, Is.Not.Null);
            Assert.That(asset.TotalDailyStones, Is.EqualTo(config.TotalDailyStones));
            Assert.That(asset.Tasks, Has.Count.EqualTo(config.Tasks.Count));
            for (int i = 0; i < config.Tasks.Count; i++)
            {
                Assert.That(asset.Tasks[i].id, Is.EqualTo(config.Tasks[i].id), "Пул заданий CreateDefault совпадает с ассетом.");
                Assert.That(asset.Tasks[i].target, Is.EqualTo(config.Tasks[i].target));
                Assert.That(asset.Tasks[i].reward, Is.EqualTo(config.Tasks[i].reward));
            }
            Assert.That(config.ShopEntries, Has.Count.EqualTo(12));
            Assert.That(config.GetStreakReward(1), Is.EqualTo(5));
            Assert.That(config.GetStreakReward(7), Is.EqualTo(25));
            Assert.That(config.GetStreakReward(8), Is.EqualTo(5), "Цикл серии повторяется.");
            Assert.That(config.RerollCost, Is.EqualTo(20));
            Assert.That(config.DaySealReward, Is.EqualTo(12));
            Assert.That(config.StreakShieldMax, Is.EqualTo(2));
            Assert.That(config.StreakShieldEveryDays, Is.EqualTo(7));

            for (int i = 0; i < config.ShopEntries.Count; i++)
            {
                RetentionShopEntryConfig entry = config.ShopEntries[i];
                Assert.That(entry.itemId, Is.Not.Null.And.Not.Empty);
                Assert.That(entry.price, Is.GreaterThan(0));
            }
        }
        finally
        {
            Object.DestroyImmediate(config);
        }
    }
}
