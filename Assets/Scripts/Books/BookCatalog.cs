using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Связка «книга в мире ↔ предмет в инвентаре».</summary>
[Serializable]
public class BookCatalogEntry
{
    public BookDefinition book;
    public ItemData item;
}

/// <summary>
/// Каталог всех книг игры в Resources. По нему подбор в мире находит предмет для инвентаря,
/// а использование книги из инвентаря — её текст. Ассет лежит в Resources/Books/BookCatalog.
/// </summary>
[CreateAssetMenu(fileName = "BookCatalog", menuName = "Books/Book Catalog", order = 1)]
public class BookCatalog : ScriptableObject
{
    public const string ResourcesPath = "Books/BookCatalog";

    [SerializeField] private List<BookCatalogEntry> entries = new List<BookCatalogEntry>();

    public IReadOnlyList<BookCatalogEntry> Entries => entries;
    public int Count => entries != null ? entries.Count : 0;

    /// <summary>Загружает каталог из Resources; null, если ассет ещё не создан.</summary>
    public static BookCatalog Load()
    {
        return Resources.Load<BookCatalog>(ResourcesPath);
    }

    /// <summary>Книга по предмету инвентаря. Сравнение идёт по ссылке, затем по itemId.</summary>
    public BookDefinition FindBook(ItemData item)
    {
        if (item == null || entries == null) return null;

        for (int i = 0; i < entries.Count; i++)
        {
            BookCatalogEntry entry = entries[i];
            if (entry == null || entry.book == null || entry.item == null) continue;

            if (entry.item == item) return entry.book;
            if (!string.IsNullOrEmpty(entry.item.itemId) && entry.item.itemId == item.itemId)
                return entry.book;
        }

        return null;
    }

    /// <summary>Предмет инвентаря по книге. Null, если книга не зарегистрирована.</summary>
    public ItemData FindItem(BookDefinition book)
    {
        if (book == null || entries == null) return null;

        for (int i = 0; i < entries.Count; i++)
        {
            BookCatalogEntry entry = entries[i];
            if (entry == null || entry.book == null || entry.item == null) continue;

            if (entry.book == book) return entry.item;
            if (!string.IsNullOrEmpty(book.BookId) && entry.book.BookId == book.BookId)
                return entry.item;
        }

        return null;
    }

    /// <summary>Книга по стабильному bookId.</summary>
    public BookDefinition FindById(string bookId)
    {
        if (string.IsNullOrWhiteSpace(bookId) || entries == null) return null;

        for (int i = 0; i < entries.Count; i++)
        {
            BookCatalogEntry entry = entries[i];
            if (entry?.book != null && entry.book.BookId == bookId.Trim()) return entry.book;
        }

        return null;
    }

    /// <summary>Полная замена списка записей. Используется редакторским генератором и тестами.</summary>
    public void Configure(IEnumerable<BookCatalogEntry> newEntries)
    {
        entries = new List<BookCatalogEntry>();
        if (newEntries == null) return;

        foreach (BookCatalogEntry entry in newEntries)
        {
            if (entry == null || entry.book == null || entry.item == null) continue;
            entries.Add(new BookCatalogEntry { book = entry.book, item = entry.item });
        }
    }
}
