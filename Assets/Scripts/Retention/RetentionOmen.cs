using System;
using System.Text;

/// <summary>Описание одного знамения дня.</summary>
public sealed class RetentionOmenDefinition
{
    public int Id { get; }
    public string Name { get; }
    public string Description { get; }
    public string EffectText { get; }

    public RetentionOmenDefinition(int id, string name, string description, string effectText)
    {
        Id = id;
        Name = name;
        Description = description;
        EffectText = effectText;
    }
}

/// <summary>
/// Справочник знамений и детерминированный выбор омена дня.
/// FNV-1a32 от dayKey + ":" + seed, без string.GetHashCode — одинаков на всех запусках.
/// </summary>
public static class RetentionOmens
{
    public const int ClearSky = 0;
    public const int QuietDao = 1;
    public const int Insight = 2;
    public const int HeavenlyFurnace = 3;
    public const int Grand = 4;
    public const int NormalCount = 4;
    public const int Count = 5;

    public const float ClearSkyXpMultiplier = 1.20f;
    public const float QuietDaoMultiplier = 1.20f;
    public const float InsightMultiplier = 1.25f;
    public const float HeavenlyFurnaceAlchemyBonus = 0.10f;

    public static readonly RetentionOmenDefinition[] All =
    {
        new RetentionOmenDefinition(ClearSky, "Час Ясного Неба",
            "Небеса благоволят дыханию мира: опыт Ци в медитации растёт быстрее.",
            "Опыт Ци в медитации ×1.20"),
        new RetentionOmenDefinition(QuietDao, "Час Тихого Дао",
            "Потоки Дао спокойны и глубоки: очки Дао в медитации приходят быстрее.",
            "Очки Дао в медитации ×1.20"),
        new RetentionOmenDefinition(Insight, "Час Прозрения",
            "Разум ясен, как гладь горного озера: Прозрение приходит чаще.",
            "Прозрение в медитации ×1.25"),
        new RetentionOmenDefinition(HeavenlyFurnace, "Час Небесной Печи",
            "Небесный огонь благоволит алхимику: шанс успешной варки повышается.",
            "Шанс алхимии +10%"),
        new RetentionOmenDefinition(Grand, "Великое Знамение Небес",
            "Все знамения сходятся в один час: благословение получают и дыхание, и Дао, и разум, и печь.",
            "Опыт Ци ×1.20 · Очки Дао ×1.20 · Прозрение ×1.25 · Алхимия +10%")
    };

    public static RetentionOmenDefinition Get(int id)
    {
        if (id < 0 || id >= All.Length) id = 0;
        return All[id];
    }

    /// <summary>FNV-1a 32-bit по UTF-8 байтам строки (детерминированно между запусками).</summary>
    public static uint Fnv1a32(string text)
    {
        const uint offsetBasis = 2166136261u;
        const uint prime = 16777619u;

        uint hash = offsetBasis;
        if (string.IsNullOrEmpty(text)) return hash;

        byte[] bytes = Encoding.UTF8.GetBytes(text);
        unchecked
        {
            for (int i = 0; i < bytes.Length; i++)
            {
                hash ^= bytes[i];
                hash *= prime;
            }
        }
        return hash;
    }

    /// <summary>Великое Знамение выпадает по воскресеньям при любом seed; невалидная дата — false.</summary>
    public static bool IsGrandOmenDay(string dayKey)
    {
        DateTime date;
        if (!RetentionState.TryParseDayKey(dayKey, out date)) return false;
        return date.DayOfWeek == DayOfWeek.Sunday;
    }

    public static int ComputeOmenId(string dayKey, int seed)
    {
        if (IsGrandOmenDay(dayKey)) return Grand;
        uint hash = Fnv1a32((dayKey ?? string.Empty) + ":" + seed);
        return (int)(hash % (uint)NormalCount);
    }

    /// <summary>Детерминированный следующий омен при перековке: (omenId + 1 + seed % 3) % 4 (обычные омены).</summary>
    public static int ComputeRerolledOmenId(int currentOmenId, int seed)
    {
        int seedMod = ((seed % 3) + 3) % 3;
        int offset = 1 + seedMod;
        return (((currentOmenId + offset) % NormalCount) + NormalCount) % NormalCount;
    }

    public static float XpMultiplier(int omenId) =>
        omenId == ClearSky || omenId == Grand ? ClearSkyXpMultiplier : 1f;

    public static float DaoMultiplier(int omenId) =>
        omenId == QuietDao || omenId == Grand ? QuietDaoMultiplier : 1f;

    public static float ComprehensionMultiplier(int omenId) =>
        omenId == Insight || omenId == Grand ? InsightMultiplier : 1f;

    public static float AlchemyBonus(int omenId) =>
        omenId == HeavenlyFurnace || omenId == Grand ? HeavenlyFurnaceAlchemyBonus : 0f;
}
