using System;
using System.Collections.Generic;
using System.Text;

/// <summary>Чистая модель панели «Библиотека знаний»: фильтр, категории, текст статьи.</summary>
public static class CodexPanelModel
{
    public const string PanelTitle = "Библиотека знаний";
    public const string AllCategoriesLabel = "Все";

    public static IReadOnlyList<CodexEntry> Filter(CodexDatabase database, CodexCategory? category, string search)
    {
        if (database == null) return Array.Empty<CodexEntry>();
        return database.Search(category, search);
    }

    public static List<CodexCategory> GetCategories(CodexDatabase database)
    {
        var result = new List<CodexCategory>();
        if (database == null || database.All == null) return result;

        var present = new HashSet<CodexCategory>();
        IReadOnlyList<CodexEntry> all = database.All;
        for (int i = 0; i < all.Count; i++)
        {
            if (all[i] != null) present.Add(all[i].category);
        }

        for (int i = 0; i < CodexCategoryInfo.All.Length; i++)
        {
            if (present.Contains(CodexCategoryInfo.All[i])) result.Add(CodexCategoryInfo.All[i]);
        }
        return result;
    }

    public static string FormatMeta(CodexEntry entry)
    {
        return entry == null ? string.Empty : CodexCategoryInfo.GetDisplayName(entry.category);
    }

    /// <summary>Полный текст статьи: body (с Linkify) + связанные статьи как кликабельные ссылки.</summary>
    public static string ComposeArticleText(CodexDatabase database, CodexEntry entry)
    {
        if (entry == null) return string.Empty;

        var builder = new StringBuilder(CodexRichText.Linkify(entry.Body));
        IReadOnlyList<string> related = entry.RelatedIds;
        if (related == null || related.Count == 0) return builder.ToString();

        var links = new List<string>();
        for (int i = 0; i < related.Count; i++)
        {
            string id = related[i];
            if (string.IsNullOrWhiteSpace(id)) continue;
            string title = id;
            if (database != null && database.TryGet(id, out CodexEntry linked) && linked != null)
                title = linked.Title;
            links.Add(CodexRichText.Link(id, title));
        }

        if (links.Count > 0)
            builder.Append("\n\nСвязанные статьи: ").Append(string.Join(" · ", links));
        return builder.ToString();
    }

    /// <summary>Какую статью показать при открытии панели: запрошенную или первую из списка.</summary>
    public static string ResolveInitialEntryId(CodexDatabase database, CodexCategory? category,
        string search, string preferredId)
    {
        CodexEntry preferred = database != null ? database.Find(preferredId) : null;
        if (preferred != null) return preferred.Id;

        IReadOnlyList<CodexEntry> filtered = Filter(database, category, search);
        return filtered.Count > 0 ? filtered[0].Id : string.Empty;
    }
}
