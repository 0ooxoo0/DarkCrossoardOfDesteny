using System.Collections.Generic;

/// <summary>Счётчик, по которому измеряется долгосрочная цель «Летописи странника».</summary>
public enum RetentionMilestoneMetric
{
    Seals = 0,
    LongestStreak = 1,
    Crafts = 2,
    MeditationSeconds = 3,
    Casts = 4,
    DaysVisited = 5,
    Breakthroughs = 6
}

/// <summary>Описание одной долгосрочной цели «Летописи странника».</summary>
public sealed class RetentionMilestoneDefinition
{
    public string Id { get; }
    public string Title { get; }
    public string Description { get; }
    public RetentionMilestoneMetric Metric { get; }
    public int Target { get; }
    public int Reward { get; }

    public RetentionMilestoneDefinition(string id, string title, string description,
        RetentionMilestoneMetric metric, int target, int reward)
    {
        Id = id;
        Title = title;
        Description = description;
        Metric = metric;
        Target = target > 0 ? target : 1;
        Reward = reward > 0 ? reward : 0;
    }
}

/// <summary>
/// Чистая логика «Летописи странника»: 9 долгосрочных целей (D7/D30) и награды
/// суммарно 330 камней. Прогресс читается из счётчиков RetentionSaveData,
/// награда забирается один раз и записывается в milestonesClaimed.
/// </summary>
public static class RetentionMilestones
{
    public const string FirstSeal = "first_seal";
    public const string Streak7 = "streak_7";
    public const string Streak30 = "streak_30";
    public const string Alchemist10 = "alchemist_10";
    public const string Meditation600 = "meditation_600";
    public const string Casts100 = "casts_100";
    public const string Days7 = "days_7";
    public const string Days30 = "days_30";
    public const string FirstBreakthrough = "first_breakthrough";

    private static readonly RetentionMilestoneDefinition[] definitions =
    {
        new RetentionMilestoneDefinition(FirstSeal, "Первая печать",
            "Заберите «Печать дня» один раз.", RetentionMilestoneMetric.Seals, 1, 10),
        new RetentionMilestoneDefinition(Streak7, "Неделя пути",
            "Непрерывная серия входов достигнет 7 дней.", RetentionMilestoneMetric.LongestStreak, 7, 30),
        new RetentionMilestoneDefinition(Streak30, "Месяц пути",
            "Непрерывная серия входов достигнет 30 дней.", RetentionMilestoneMetric.LongestStreak, 30, 100),
        new RetentionMilestoneDefinition(Alchemist10, "Алхимик-практик",
            "Сварите 10 пилюль.", RetentionMilestoneMetric.Crafts, 10, 25),
        new RetentionMilestoneDefinition(Meditation600, "Глубокое дыхание",
            "Проведите в медитации 600 секунд.", RetentionMilestoneMetric.MeditationSeconds, 600, 20),
        new RetentionMilestoneDefinition(Casts100, "Сто техник",
            "Примените способности 100 раз.", RetentionMilestoneMetric.Casts, 100, 20),
        new RetentionMilestoneDefinition(Days7, "Семь дней в пути",
            "Заходите в игру 7 разных дней.", RetentionMilestoneMetric.DaysVisited, 7, 20),
        new RetentionMilestoneDefinition(Days30, "Тридцать дней в пути",
            "Заходите в игру 30 разных дней.", RetentionMilestoneMetric.DaysVisited, 30, 80),
        new RetentionMilestoneDefinition(FirstBreakthrough, "Первый прорыв",
            "Совершите первый успешный прорыв.", RetentionMilestoneMetric.Breakthroughs, 1, 25)
    };

    public static IReadOnlyList<RetentionMilestoneDefinition> Definitions => definitions;

    public static RetentionMilestoneDefinition Find(string id)
    {
        if (string.IsNullOrEmpty(id)) return null;
        for (int i = 0; i < definitions.Length; i++)
        {
            if (definitions[i].Id == id) return definitions[i];
        }
        return null;
    }

    public static int GetProgress(RetentionState state, string id)
    {
        if (state == null || state.Data == null) return 0;
        RetentionMilestoneDefinition definition = Find(id);
        if (definition == null) return 0;
        return GetMetricValue(state.Data, definition.Metric);
    }

    private static int GetMetricValue(RetentionSaveData data, RetentionMilestoneMetric metric)
    {
        switch (metric)
        {
            case RetentionMilestoneMetric.Seals: return data.totalSeals;
            case RetentionMilestoneMetric.LongestStreak: return data.longestStreak;
            case RetentionMilestoneMetric.Crafts: return data.totalCrafts;
            case RetentionMilestoneMetric.MeditationSeconds: return data.totalMeditationSeconds;
            case RetentionMilestoneMetric.Casts: return data.totalCasts;
            case RetentionMilestoneMetric.DaysVisited: return data.totalDaysVisited;
            case RetentionMilestoneMetric.Breakthroughs: return data.breakthroughs;
            default: return 0;
        }
    }

    public static bool IsComplete(RetentionState state, string id)
    {
        RetentionMilestoneDefinition definition = Find(id);
        if (state == null || definition == null) return false;
        return GetProgress(state, id) >= definition.Target;
    }

    public static bool IsClaimed(RetentionState state, string id)
    {
        if (state == null || state.Data == null || state.Data.milestonesClaimed == null || string.IsNullOrEmpty(id))
            return false;
        return state.Data.milestonesClaimed.Contains(id);
    }

    public static bool CanClaim(RetentionState state, string id)
    {
        return IsComplete(state, id) && !IsClaimed(state, id);
    }

    /// <summary>Начисляет камни за выполненную цель один раз; повторный вызов возвращает false.</summary>
    public static bool TryClaim(RetentionState state, string id)
    {
        if (!CanClaim(state, id)) return false;
        RetentionMilestoneDefinition definition = Find(id);
        if (definition == null) return false;
        if (state.Data.milestonesClaimed == null) state.Data.milestonesClaimed = new List<string>();
        state.Data.milestonesClaimed.Add(id);
        state.Data.stones += definition.Reward;
        return true;
    }
}
