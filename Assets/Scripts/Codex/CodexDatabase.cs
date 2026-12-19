using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Реестр статей библиотеки знаний. Ассет лежит в Resources/Codex/CodexDatabase;
/// если он пуст или отсутствует — база собирается из игровых данных через
/// <see cref="CodexDatabaseBuilder"/>. Лукап — регистронезависимый словарь.
/// </summary>
[CreateAssetMenu(fileName = "CodexDatabase", menuName = "Codex/Codex Database")]
public class CodexDatabase : ScriptableObject
{
    public const string ResourcesPath = "Codex/CodexDatabase";
    public const int CurrentVersion = 1;

    [SerializeField] private int version = CurrentVersion;
    [SerializeField] private List<CodexEntry> entries = new List<CodexEntry>();

    private Dictionary<string, CodexEntry> lookup;
    private bool built;
    private static CodexDatabase cached;

    public int Version => version;
    public int Count
    {
        get
        {
            EnsureBuilt();
            return entries.Count;
        }
    }

    public IReadOnlyList<CodexEntry> All
    {
        get
        {
            EnsureBuilt();
            return entries;
        }
    }

    /// <summary>Загружает базу из Resources; при отсутствии/пустоте собирает базу по умолчанию.</summary>
    public static CodexDatabase Load()
    {
        if (cached != null) return cached;

        CodexDatabase asset = Resources.Load<CodexDatabase>(ResourcesPath);
        if (asset != null && asset.HasSerializedEntries)
        {
            asset.EnsureBuilt();
            cached = asset;
            return asset;
        }

        cached = CreateDefault();
        return cached;
    }

    /// <summary>Новая база в памяти со всеми статьями, собранными из игровых данных.</summary>
    public static CodexDatabase CreateDefault()
    {
        var database = CreateInstance<CodexDatabase>();
        database.name = "CodexDatabase (Runtime Default)";
        database.hideFlags = HideFlags.DontSave;
        database.Configure(CodexDatabaseBuilder.BuildAll());
        return database;
    }

    /// <summary>Собирает словарь и (если список пуст) наполняет базу стандартными статьями.</summary>
    public void EnsureBuilt()
    {
        if (built) return;

        if (entries == null) entries = new List<CodexEntry>();
        if (entries.Count == 0)
            entries.AddRange(CodexDatabaseBuilder.BuildAll());

        RebuildLookup();
        built = true;
    }

    /// <summary>Полная замена списка статей (дубли и пустые id отбрасываются).</summary>
    public void Configure(IEnumerable<CodexEntry> newEntries)
    {
        entries = new List<CodexEntry>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (newEntries != null)
        {
            foreach (CodexEntry entry in newEntries)
            {
                if (entry == null || !entry.IsValid) continue;
                if (!seen.Add(entry.Id)) continue;
                entries.Add(entry);
            }
        }

        lookup = null;
        built = false;
        EnsureBuilt();
    }

    /// <summary>Добавляет статью; пустые и дублирующиеся id игнорируются.</summary>
    public bool Add(CodexEntry entry)
    {
        EnsureBuilt();
        if (entry == null || !entry.IsValid) return false;
        if (lookup.ContainsKey(entry.Id)) return false;

        entries.Add(entry);
        lookup[entry.Id] = entry;
        return true;
    }

    public bool TryGet(string id, out CodexEntry entry)
    {
        EnsureBuilt();
        entry = null;
        string clean = CodexRichText.ResolveLinkId(id);
        if (string.IsNullOrEmpty(clean)) return false;
        if (!lookup.TryGetValue(clean, out entry) || entry == null)
        {
            entry = null;
            return false;
        }
        return true;
    }

    public CodexEntry Find(string id)
    {
        return TryGet(id, out CodexEntry entry) ? entry : null;
    }

    public bool Has(string id)
    {
        return Find(id) != null;
    }

    /// <summary>Поиск по категории и подстроке (без учёта регистра) в id, названии, summary и body.</summary>
    public List<CodexEntry> Search(CodexCategory? category, string query)
    {
        EnsureBuilt();

        string needle = string.IsNullOrWhiteSpace(query) ? string.Empty : query.Trim();
        var result = new List<CodexEntry>();
        for (int i = 0; i < entries.Count; i++)
        {
            CodexEntry entry = entries[i];
            if (entry == null || !entry.IsValid) continue;
            if (category.HasValue && entry.category != category.Value) continue;
            if (needle.Length > 0 && !Matches(entry, needle)) continue;
            result.Add(entry);
        }
        return result;
    }

    public List<CodexEntry> Search(string query)
    {
        return Search(null, query);
    }

    private static bool Matches(CodexEntry entry, string needle)
    {
        if (Contains(entry.Id, needle)) return true;
        if (Contains(entry.Title, needle)) return true;
        if (Contains(entry.Summary, needle)) return true;
        if (Contains(entry.Body, needle)) return true;
        return Contains(CodexCategoryInfo.GetDisplayName(entry.category), needle);
    }

    private static bool Contains(string source, string needle)
    {
        return !string.IsNullOrEmpty(source) &&
               source.IndexOf(needle, StringComparison.OrdinalIgnoreCase) >= 0;
    }

    private bool HasSerializedEntries => entries != null && entries.Count > 0;

    private void RebuildLookup()
    {
        lookup = new Dictionary<string, CodexEntry>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < entries.Count; i++)
        {
            CodexEntry entry = entries[i];
            if (entry == null || !entry.IsValid) continue;
            if (!lookup.ContainsKey(entry.Id)) lookup[entry.Id] = entry;
        }
    }

    /// <summary>Сброс кэша загрузки (смена сцены/тесты).</summary>
    public static void ResetCache()
    {
        cached = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnLoad()
    {
        cached = null;
    }
}
