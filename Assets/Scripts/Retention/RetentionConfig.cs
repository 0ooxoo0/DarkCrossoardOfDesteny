using System;
using System.Collections.Generic;
using UnityEngine;

public enum RetentionShopLimitKind
{
    Daily = 0,
    Weekly = 1,
    OncePerSave = 2
}

[Serializable]
public class RetentionTaskConfig
{
    public string id;
    public int target = 1;
    public int reward = 1;
}

[Serializable]
public class RetentionShopEntryConfig
{
    public string id;
    public ItemData item;
    public string itemId;
    public int price = 1;
    public int quantity = 1;
    public int limit = 1;
    public int limitKind;
    public int seedIndex = -1;

    public RetentionShopLimitKind LimitKind =>
        (RetentionShopLimitKind)Mathf.Clamp(limitKind, (int)RetentionShopLimitKind.Daily, (int)RetentionShopLimitKind.OncePerSave);

    public int Price => Mathf.Max(0, price);
    public int Quantity => Mathf.Max(1, quantity);
    public int Limit => Mathf.Max(1, limit);
    public string ResolvedItemId => item != null && !string.IsNullOrEmpty(item.itemId) ? item.itemId : itemId;
    public string DisplayName => item != null ? item.DisplayName : (string.IsNullOrEmpty(itemId) ? id : itemId);
}

/// <summary>Стандартные ID и названия ежедневных «Испытаний Знамения».</summary>
public static class RetentionDailyTasks
{
    public const string Meditate = "meditate_60";
    public const string Cast = "cast_8";
    public const string Xp = "xp_120";
    public const string Brew = "brew_1";

    public static string GetTitle(string id)
    {
        switch (id)
        {
            case Meditate: return "Дыхание Небес";
            case Cast: return "Искусство Дао";
            case Xp: return "Шлифовка Ци";
            case Brew: return "Печь и трава";
            default: return id;
        }
    }
}

/// <summary>
/// Настройки удержания в Resources: seed, цены, лимиты, цели и награды.
/// Ссылки на ItemData лежат в ассете, чтобы предметы попали в билд.
/// </summary>
[CreateAssetMenu(fileName = "RetentionConfig", menuName = "Retention/Retention Config")]
public class RetentionConfig : ScriptableObject
{
    public const string ResourcesPath = "Retention/RetentionConfig";

    [Header("Общие")]
    [SerializeField] private int defaultSeed = 20261218;
    [SerializeField] private int rerollCost = 20;
    [SerializeField] private int daySealReward = 12;
    [SerializeField] private int streakShieldMax = 2;
    [SerializeField] private int streakShieldEveryDays = 7;

    [Header("Ежедневные задания")]
    [SerializeField] private List<RetentionTaskConfig> tasks = new List<RetentionTaskConfig>();

    [Header("Лавка Скитальца Дао")]
    [SerializeField] private List<RetentionShopEntryConfig> shopEntries = new List<RetentionShopEntryConfig>();

    [Header("Серия «Непрерывность Пути»")]
    [SerializeField] private int[] streakRewards = { 5, 5, 8, 8, 12, 12, 25 };

    [Header("Недельные «Испытания Луны» (R2-6)")]
    [SerializeField] private int[] weeklyTargets = { 600, 40, 3 };
    [SerializeField] private int[] weeklyRewards = { 25, 25, 30 };

    public int DefaultSeed => defaultSeed > 0 ? defaultSeed : 1;
    public int RerollCost => Mathf.Max(0, rerollCost);
    public int DaySealReward => Mathf.Max(0, daySealReward);
    public int StreakShieldMax => Mathf.Max(0, streakShieldMax);
    public int StreakShieldEveryDays => Mathf.Max(1, streakShieldEveryDays);
    public IReadOnlyList<RetentionTaskConfig> Tasks => tasks;
    public IReadOnlyList<RetentionShopEntryConfig> ShopEntries => shopEntries;
    public IReadOnlyList<int> StreakRewards => streakRewards;
    public IReadOnlyList<int> WeeklyTargets => weeklyTargets;
    public IReadOnlyList<int> WeeklyRewards => weeklyRewards;

    public int GetStreakReward(int streak)
    {
        if (streakRewards == null || streakRewards.Length == 0) return 0;
        int safeStreak = Mathf.Max(1, streak);
        int index = (safeStreak - 1) % streakRewards.Length;
        return Mathf.Max(0, streakRewards[index]);
    }

    public int GetWeeklyTarget(int index)
    {
        return weeklyTargets != null && index >= 0 && index < weeklyTargets.Length ? Mathf.Max(1, weeklyTargets[index]) : 1;
    }

    public int GetWeeklyReward(int index)
    {
        return weeklyRewards != null && index >= 0 && index < weeklyRewards.Length ? Mathf.Max(0, weeklyRewards[index]) : 0;
    }

    public RetentionTaskConfig GetTask(int index)
    {
        if (tasks == null || index < 0 || index >= tasks.Count) return null;
        return tasks[index];
    }

    public int FindTaskIndex(string taskId)
    {
        if (tasks == null || string.IsNullOrEmpty(taskId)) return -1;
        for (int i = 0; i < tasks.Count; i++)
        {
            if (tasks[i] != null && tasks[i].id == taskId) return i;
        }
        return -1;
    }

    public string GetTaskTitle(int index)
    {
        RetentionTaskConfig task = GetTask(index);
        if (task == null) return string.Empty;
        return RetentionDailyTasks.GetTitle(task.id);
    }

    public RetentionShopEntryConfig FindShopEntry(string entryId)
    {
        if (shopEntries == null || string.IsNullOrEmpty(entryId)) return null;
        for (int i = 0; i < shopEntries.Count; i++)
        {
            if (shopEntries[i] != null && shopEntries[i].id == entryId) return shopEntries[i];
        }
        return null;
    }

    /// <summary>Заполняет отсутствующие ссылки ItemData по itemId из каталога.</summary>
    public void ResolveMissingItems(ItemCatalog catalog)
    {
        if (catalog == null || shopEntries == null) return;

        for (int i = 0; i < shopEntries.Count; i++)
        {
            RetentionShopEntryConfig entry = shopEntries[i];
            if (entry == null || entry.item != null) continue;
            if (!string.IsNullOrEmpty(entry.itemId))
                entry.item = catalog.FindById(entry.itemId);
        }
    }

    public static RetentionConfig Load()
    {
        return Resources.Load<RetentionConfig>(ResourcesPath);
    }

    /// <summary>Безопасный фолбэк, если ассет конфига отсутствует.</summary>
    public static RetentionConfig CreateDefault()
    {
        var config = CreateInstance<RetentionConfig>();
        config.name = "RetentionConfig (Runtime Default)";
        config.hideFlags = HideFlags.DontSave;
        config.defaultSeed = 20261218;
        config.rerollCost = 20;
        config.daySealReward = 12;
        config.streakShieldMax = 2;
        config.streakShieldEveryDays = 7;
        config.streakRewards = new[] { 5, 5, 8, 8, 12, 12, 25 };

        config.tasks = new List<RetentionTaskConfig>
        {
            new RetentionTaskConfig { id = RetentionDailyTasks.Meditate, target = 60, reward = 8 },
            new RetentionTaskConfig { id = RetentionDailyTasks.Cast, target = 8, reward = 8 },
            new RetentionTaskConfig { id = RetentionDailyTasks.Xp, target = 120, reward = 10 },
            new RetentionTaskConfig { id = RetentionDailyTasks.Brew, target = 1, reward = 12 }
        };

        config.shopEntries = new List<RetentionShopEntryConfig>
        {
            new RetentionShopEntryConfig { id = "qi_return", itemId = "pill.qi.return.normal", price = 10, quantity = 1, limit = 3, limitKind = 0 },
            new RetentionShopEntryConfig { id = "healing", itemId = "pill.healing.normal", price = 12, quantity = 1, limit = 3, limitKind = 0 },
            new RetentionShopEntryConfig { id = "herb_mortal", itemId = "res.herb.mortal", price = 6, quantity = 2, limit = 3, limitKind = 0 },
            new RetentionShopEntryConfig { id = "herb_spirit", itemId = "res.herb.spirit", price = 16, quantity = 1, limit = 2, limitKind = 0 },
            new RetentionShopEntryConfig { id = "ore_jade", itemId = "res.ore.jade", price = 20, quantity = 1, limit = 2, limitKind = 0 },
            new RetentionShopEntryConfig { id = "core_beast", itemId = "res.core.beast", price = 28, quantity = 1, limit = 2, limitKind = 0 },
            new RetentionShopEntryConfig { id = "essence_golden", itemId = "res.essence.golden", price = 35, quantity = 1, limit = 1, limitKind = 0 },
            new RetentionShopEntryConfig { id = "enlightenment", itemId = "pill.enlightenment.normal", price = 30, quantity = 1, limit = 1, limitKind = 0 },
            new RetentionShopEntryConfig { id = "seed_fire", itemId = "seed_fire", price = 60, quantity = 1, limit = 1, limitKind = 2, seedIndex = 0 },
            new RetentionShopEntryConfig { id = "seed_body", itemId = "seed_body", price = 60, quantity = 1, limit = 1, limitKind = 2, seedIndex = 1 },
            new RetentionShopEntryConfig { id = "seed_thunder", itemId = "seed_thunder", price = 60, quantity = 1, limit = 1, limitKind = 2, seedIndex = 2 },
            new RetentionShopEntryConfig { id = "breakthrough_veins", itemId = "pill.breakthrough.veins", price = 90, quantity = 1, limit = 1, limitKind = 1 }
        };

        config.weeklyTargets = new[] { 600, 40, 3 };
        config.weeklyRewards = new[] { 25, 25, 30 };
        return config;
    }
}
