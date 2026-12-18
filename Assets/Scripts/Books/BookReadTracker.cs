using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Какие книги игрок уже открывал. Хранится в PlayerPrefs, чтобы отметка
/// «Прочитано» на титульной странице переживала перезапуск игры.
/// </summary>
public static class BookReadTracker
{
    private const string PrefsKey = "darkcrossroad.books.read.v1";

    private static readonly HashSet<string> ReadIds = new HashSet<string>(StringComparer.Ordinal);
    private static bool loaded;

    /// <summary>Книга впервые отмечена прочитанной. Аргумент — её bookId.</summary>
    public static event Action<string> BookOpened;

    public static int ReadCount
    {
        get
        {
            EnsureLoaded();
            return ReadIds.Count;
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnLoad()
    {
        ReadIds.Clear();
        loaded = false;
        BookOpened = null;
    }

    /// <summary>Открывал ли игрок книгу с таким id раньше.</summary>
    public static bool IsRead(string bookId)
    {
        if (string.IsNullOrWhiteSpace(bookId)) return false;
        EnsureLoaded();
        return ReadIds.Contains(bookId.Trim());
    }

    /// <summary>Отмечает книгу прочитанной. True — если она отмечена впервые.</summary>
    public static bool MarkRead(string bookId)
    {
        if (string.IsNullOrWhiteSpace(bookId)) return false;
        EnsureLoaded();

        string id = bookId.Trim();
        if (!ReadIds.Add(id)) return false;

        Save();
        BookOpened?.Invoke(id);
        return true;
    }

    /// <summary>Снимок списка прочитанных книг (например, для будущего журнала).</summary>
    public static List<string> GetReadBookIds()
    {
        EnsureLoaded();
        return new List<string>(ReadIds);
    }

    /// <summary>Сброс отметок, например при начале новой игры.</summary>
    public static void ResetAll()
    {
        EnsureLoaded();
        ReadIds.Clear();
        PlayerPrefs.DeleteKey(PrefsKey);
        PlayerPrefs.Save();
    }

    /// <summary>Перечитать сохранённый список (для тестов и отладки).</summary>
    public static void ReloadFromPrefs()
    {
        ReadIds.Clear();
        loaded = false;
        EnsureLoaded();
    }

    private static void EnsureLoaded()
    {
        if (loaded) return;
        loaded = true;

        string raw = PlayerPrefs.GetString(PrefsKey, string.Empty);
        if (string.IsNullOrEmpty(raw)) return;

        string[] parts = raw.Split(new[] { '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i < parts.Length; i++)
        {
            string id = parts[i].Trim();
            if (id.Length > 0) ReadIds.Add(id);
        }
    }

    private static void Save()
    {
        string raw = string.Join("\n", ReadIds);
        PlayerPrefs.SetString(PrefsKey, raw);
        PlayerPrefs.Save();
    }
}
