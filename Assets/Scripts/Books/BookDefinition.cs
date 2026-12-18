using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Одна страница книги: необязательный заголовок и текст в формате TMP.</summary>
[Serializable]
public class BookPage
{
    [Tooltip("Необязательный заголовок страницы: «Глава первая», «Песнь вторая» и т. п.")]
    public string heading;

    [TextArea(6, 20)]
    public string body;

    public BookPage() { }

    public BookPage(string heading, string body)
    {
        this.heading = heading;
        this.body = body;
    }

    public string DisplayHeading => string.IsNullOrWhiteSpace(heading) ? string.Empty : heading.Trim();

    public bool HasBody => !string.IsNullOrWhiteSpace(body);
}

/// <summary>
/// Содержимое книги: название, автор, жанр, аннотация и страницы.
/// Один ассет — одна книга. В мире её представляет <see cref="BookPickup"/>,
/// а в инвентаре — <see cref="ItemData"/> типа <see cref="ItemType.Book"/>.
/// </summary>
[CreateAssetMenu(fileName = "Book_New", menuName = "Books/Book Definition", order = 0)]
public class BookDefinition : ScriptableObject
{
    [Header("Титул")]
    [Tooltip("Стабильный id для сохранений и будущей статистики. Не меняйте после релиза.")]
    [SerializeField] private string bookId = "";

    [SerializeField] private string title = "";
    [SerializeField] private string author = "";
    [SerializeField] private BookGenre genre = BookGenre.DaoTreatise;

    [TextArea(2, 4)]
    [SerializeField] private string summary = "";

    [Tooltip("Цвет обложки: им окрашиваются префаб-куб и корешок читалки.")]
    [SerializeField] private Color coverColor = new Color(0.36f, 0.20f, 0.14f, 1f);

    [Header("Страницы")]
    [SerializeField] private List<BookPage> pages = new List<BookPage>();

    public string BookId => string.IsNullOrWhiteSpace(bookId) ? name : bookId.Trim();
    public string Title => string.IsNullOrWhiteSpace(title) ? name : title.Trim();
    public string Author => string.IsNullOrWhiteSpace(author) ? "Автор неизвестен" : author.Trim();
    public BookGenre Genre => genre;
    public string GenreDisplayName => BookGenreInfo.GetDisplayName(genre);
    public string Summary => string.IsNullOrWhiteSpace(summary)
        ? "Краткая заметка о книге не сохранилась."
        : summary.Trim();
    public Color CoverColor => coverColor;
    public IReadOnlyList<BookPage> Pages => pages;
    public int PageCount => pages != null ? pages.Count : 0;

    /// <summary>Страница по индексу или null, если индекс вне диапазона.</summary>
    public BookPage GetPage(int index)
    {
        if (pages == null || index < 0 || index >= pages.Count) return null;
        return pages[index];
    }

    /// <summary>Проверка данных для редакторских тестов и валидаторов.</summary>
    public bool IsValid(out string error)
    {
        if (string.IsNullOrWhiteSpace(BookId))
        {
            error = "У книги пустой bookId.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(title))
        {
            error = "У книги «" + name + "» пустое название.";
            return false;
        }

        if (pages == null || pages.Count == 0)
        {
            error = "У книги «" + Title + "» нет ни одной страницы.";
            return false;
        }

        for (int i = 0; i < pages.Count; i++)
        {
            BookPage page = pages[i];
            if (page == null || !page.HasBody)
            {
                error = "У книги «" + Title + "» пустая страница " + (i + 1) + ".";
                return false;
            }
        }

        error = null;
        return true;
    }

    /// <summary>Заполняет ассет из редакторского генератора или инструментов разработчика.</summary>
    public void Configure(string id, string displayTitle, string displayAuthor, BookGenre bookGenre,
        string description, Color cover, IEnumerable<BookPage> pageList)
    {
        bookId = id ?? string.Empty;
        title = displayTitle ?? string.Empty;
        author = displayAuthor ?? string.Empty;
        genre = bookGenre;
        summary = description ?? string.Empty;
        coverColor = cover;

        pages = new List<BookPage>();
        if (pageList == null) return;

        foreach (BookPage page in pageList)
        {
            if (page != null) pages.Add(new BookPage(page.heading ?? string.Empty, page.body ?? string.Empty));
        }
    }
}
