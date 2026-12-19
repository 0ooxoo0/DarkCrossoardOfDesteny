using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Категории единой библиотеки знаний (Codex).</summary>
public enum CodexCategory
{
    Items = 0,
    Resources = 1,
    Techniques = 2,
    Dao = 3,
    Seeds = 4,
    Omens = 5,
    Trials = 6,
    Stations = 7,
    Statuses = 8,
    Enemies = 9,
    Books = 10,
    Misc = 11
}

/// <summary>Русские названия категорий Codex в порядке отображения.</summary>
public static class CodexCategoryInfo
{
    public static readonly CodexCategory[] All =
    {
        CodexCategory.Items,
        CodexCategory.Resources,
        CodexCategory.Techniques,
        CodexCategory.Dao,
        CodexCategory.Seeds,
        CodexCategory.Omens,
        CodexCategory.Trials,
        CodexCategory.Stations,
        CodexCategory.Statuses,
        CodexCategory.Enemies,
        CodexCategory.Books,
        CodexCategory.Misc
    };

    public static string GetDisplayName(CodexCategory category)
    {
        switch (category)
        {
            case CodexCategory.Items: return "Предметы";
            case CodexCategory.Resources: return "Ресурсы";
            case CodexCategory.Techniques: return "Техники";
            case CodexCategory.Dao: return "Дао";
            case CodexCategory.Seeds: return "Семена";
            case CodexCategory.Omens: return "Знамения";
            case CodexCategory.Trials: return "Испытания";
            case CodexCategory.Stations: return "Станции";
            case CodexCategory.Statuses: return "Статусы";
            case CodexCategory.Enemies: return "Враги";
            case CodexCategory.Books: return "Книги";
            case CodexCategory.Misc: return "Прочее";
            default: return category.ToString();
        }
    }
}

/// <summary>
/// Одна статья библиотеки знаний. id — стабильный ключ (item.*, technique.*, dao.*,
/// seed.*, omen.*, trial.*, shop.*, recipe.*, book.*, station.*, status.*, enemy.*).
/// summary показывается в тултипе (1–2 строки), body — полный текст статьи.
/// </summary>
[Serializable]
public class CodexEntry
{
    public string id;
    public string title;
    public CodexCategory category;
    [TextArea(2, 4)] public string summary;
    [TextArea(4, 16)] public string body;
    public Sprite icon;
    public List<string> relatedIds = new List<string>();

    public string Id => string.IsNullOrEmpty(id) ? string.Empty : id.Trim();
    public string Title => string.IsNullOrEmpty(title) ? Id : title.Trim();
    public CodexCategory Category => category;
    public string Summary => summary ?? string.Empty;
    public string Body => body ?? string.Empty;

    public IReadOnlyList<string> RelatedIds
    {
        get
        {
            if (relatedIds == null) relatedIds = new List<string>();
            return relatedIds;
        }
    }

    public bool IsValid => !string.IsNullOrWhiteSpace(id) && !string.IsNullOrWhiteSpace(title);

    public static CodexEntry Create(string id, string title, CodexCategory category,
        string summary, string body, params string[] relatedIds)
    {
        var entry = new CodexEntry
        {
            id = (id ?? string.Empty).Trim(),
            title = (title ?? string.Empty).Trim(),
            category = category,
            summary = (summary ?? string.Empty).Trim(),
            body = (body ?? string.Empty).Trim(),
            relatedIds = new List<string>()
        };

        if (relatedIds != null)
        {
            for (int i = 0; i < relatedIds.Length; i++)
                entry.AddRelated(relatedIds[i]);
        }
        return entry;
    }

    /// <summary>Добавляет связанную статью (без пустых, дублей и ссылок на себя).</summary>
    public void AddRelated(string relatedId)
    {
        if (string.IsNullOrWhiteSpace(relatedId)) return;
        string clean = CodexRichText.ResolveLinkId(relatedId);
        if (string.IsNullOrEmpty(clean) || string.Equals(clean, Id, StringComparison.OrdinalIgnoreCase)) return;
        if (relatedIds == null) relatedIds = new List<string>();
        for (int i = 0; i < relatedIds.Count; i++)
        {
            if (string.Equals(relatedIds[i], clean, StringComparison.OrdinalIgnoreCase)) return;
        }
        relatedIds.Add(clean);
    }
}

/// <summary>
/// Стабильные ID статей Codex. Используются генератором базы и UI-интеграцией,
/// чтобы ссылки в разных панелях вели на одни и те же статьи.
/// </summary>
public static class CodexIds
{
    public const string StationAlchemy = "station.alchemy";
    public const string StationAltar = "station.altar";
    public const string StatusQi = "status.qi";
    public const string StatusShield = "status.shield";
    public const string StatusQiSurge = "status.qi_surge";
    public const string StatusQiDeviation = "status.qi_deviation";
    public const string StatusSevering = "status.severing";
    public const string StatusComprehension = "status.comprehension";
    public const string StatusRealm = "status.realm";
    public const string StatusMeditation = "status.meditation";
    public const string StatusDaoPoints = "status.dao_points";
    public const string StatusBreakthrough = "status.breakthrough";
    public const string StatusStreak = "status.streak";
    public const string StatusDaySeal = "status.day_seal";
    public const string StatusSpiritualStones = "status.spiritual_stones";
    public const string DaoOverview = "dao.paths";
    public const string TechniqueOverview = "technique.overview";
    public const string OmenOverview = "omen.overview";
    public const string SeedOverview = "seed.overview";
    public const string EnemySwarmSpider = "enemy.swarm_spider";
    public const string EnemyBoar = "enemy.animal.boar";
    public const string EnemySheep = "enemy.animal.sheep";
    public const string EnemyHorse = "enemy.animal.horse";
    public const string EnemyDummy = "enemy.dummy";

    public static string Item(string itemId) => "item." + Clean(itemId);
    public static string Technique(string techniqueId) => "technique." + Clean(techniqueId);
    public static string Dao(DaoType type) => "dao." + type.ToString().ToLowerInvariant();

    public static string Seed(DaoType type)
    {
        switch (type)
        {
            case DaoType.Fire: return "seed.fire";
            case DaoType.Body: return "seed.body";
            case DaoType.Thunder: return "seed.thunder";
            default: return SeedOverview;
        }
    }

    /// <summary>itemId семени Дао для пути (или пустая строка, если семени нет).</summary>
    public static string SeedItemId(DaoType type)
    {
        switch (type)
        {
            case DaoType.Fire: return "seed_fire";
            case DaoType.Body: return "seed_body";
            case DaoType.Thunder: return "seed_thunder";
            default: return string.Empty;
        }
    }

    public static string Omen(int omenId)
    {
        switch (omenId)
        {
            case RetentionOmens.ClearSky: return "omen.clear_sky";
            case RetentionOmens.QuietDao: return "omen.quiet_dao";
            case RetentionOmens.Insight: return "omen.insight";
            case RetentionOmens.HeavenlyFurnace: return "omen.heavenly_furnace";
            case RetentionOmens.Grand: return "omen.grand";
            default: return "omen.clear_sky";
        }
    }

    public static string Trial(string taskId) => "trial." + Clean(taskId);

    public static string WeeklyTrial(int index)
    {
        switch (index)
        {
            case 0: return "trial.weekly_moon_breath";
            case 1: return "trial.weekly_technique_dance";
            case 2: return "trial.weekly_alchemy_debt";
            default: return "trial.weekly_moon_breath";
        }
    }

    public static string Shop(string entryId) => "shop." + Clean(entryId);

    public static string Recipe(string recipeId)
    {
        string clean = Clean(recipeId);
        if (clean.StartsWith("recipe.", StringComparison.OrdinalIgnoreCase)) return clean;
        return "recipe." + clean;
    }

    public static string Book(string bookId)
    {
        string clean = Clean(bookId);
        if (clean.StartsWith("book.", StringComparison.OrdinalIgnoreCase)) return clean;
        return "book." + clean;
    }

    private static string Clean(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return string.Empty;
        return value.Trim();
    }
}
