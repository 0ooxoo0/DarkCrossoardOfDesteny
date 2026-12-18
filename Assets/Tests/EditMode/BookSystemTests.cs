using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Проверки заготовки книжной системы: каталоги, образцовые тексты всех жанров,
/// префабы-кубы и подбор книги в инвентарь.
/// </summary>
public class BookSystemTests
{
    private const string BookCatalogPath = "Assets/Resources/Books/BookCatalog.asset";
    private const string ItemCatalogPath = "Assets/Resources/Items/ItemCatalog.asset";
    private const string PrefabFolder = "Assets/Books/Prefabs";

    private readonly List<UnityEngine.Object> created = new List<UnityEngine.Object>();

    [TearDown]
    public void TearDown()
    {
        for (int i = created.Count - 1; i >= 0; i--)
        {
            if (created[i] != null) UnityEngine.Object.DestroyImmediate(created[i]);
        }
        created.Clear();
    }

    private T Track<T>(T value) where T : UnityEngine.Object
    {
        created.Add(value);
        return value;
    }

    private static BookCatalog LoadBookCatalog()
    {
        BookCatalog catalog = AssetDatabase.LoadAssetAtPath<BookCatalog>(BookCatalogPath);
        Assert.That(catalog, Is.Not.Null, "Нет каталога книг: " + BookCatalogPath);
        return catalog;
    }

    [Test]
    public void BookCatalog_ContainsEveryGenre_WithValidContentAndItems()
    {
        BookCatalog catalog = LoadBookCatalog();

        Assert.That(catalog.Count, Is.GreaterThanOrEqualTo(BookGenreInfo.Count),
            "В каталоге должно быть по книге на каждый жанр.");

        var genres = new HashSet<BookGenre>();
        var bookIds = new HashSet<string>();
        var itemIds = new HashSet<string>();

        for (int i = 0; i < catalog.Entries.Count; i++)
        {
            BookCatalogEntry entry = catalog.Entries[i];
            Assert.That(entry, Is.Not.Null);
            Assert.That(entry.book, Is.Not.Null, "Запись " + i + " без книги.");
            Assert.That(entry.item, Is.Not.Null, "Запись " + i + " без предмета инвентаря.");

            BookDefinition book = entry.book;
            ItemData item = entry.item;

            Assert.That(book.IsValid(out string error), Is.True, error);
            Assert.That(bookIds.Add(book.BookId), Is.True, "Повторяющийся bookId: " + book.BookId);
            Assert.That(book.PageCount, Is.GreaterThanOrEqualTo(3),
                "Книга «" + book.Title + "» слишком короткая для образца.");

            Assert.That(item.type, Is.EqualTo(ItemType.Book), "Предмет книги должен иметь тип Book.");
            Assert.That(item.useKind, Is.EqualTo(ItemUseKind.Book), "Предмет книги должен иметь useKind Book.");
            Assert.That(item.stackable, Is.False, "Книги не должны стакаться.");
            Assert.That(item.MaxStack, Is.EqualTo(1));
            Assert.That(item.icon, Is.Not.Null, "У предмета «" + item.DisplayName + "» нет иконки.");
            Assert.That(item.DataVersion, Is.GreaterThanOrEqualTo(1),
                "Книжный предмет не должен попадать под legacy-миграцию ItemType.");
            Assert.That(itemIds.Add(item.itemId), Is.True, "Повторяющийся itemId: " + item.itemId);

            Assert.That(catalog.FindBook(item), Is.SameAs(book));
            Assert.That(catalog.FindItem(book), Is.SameAs(item));

            genres.Add(book.Genre);
        }

        foreach (BookGenre genre in System.Enum.GetValues(typeof(BookGenre)))
        {
            Assert.That(genres.Contains(genre), Is.True, "Нет образцовой книги жанра " + genre + ".");
        }
    }

    [Test]
    public void BookCatalog_ContainsArgonianMaidComedy()
    {
        BookCatalog catalog = LoadBookCatalog();
        BookDefinition book = catalog.FindById("book.comedy.argonian_maid");

        Assert.That(book, Is.Not.Null, "В каталоге нет «Аргонианской уборщицы».");
        Assert.That(book.Title, Is.EqualTo("Аргонианская уборщица"));
        Assert.That(book.Genre, Is.EqualTo(BookGenre.ComedyPlay));
        Assert.That(book.PageCount, Is.GreaterThanOrEqualTo(3));
        Assert.That(book.GetPage(0).body, Does.Contain("Хелейна"));
        Assert.That(book.Summary, Does.Contain("копьё"));
    }

    [Test]
    public void ItemCatalog_ContainsEveryBookItem()
    {
        BookCatalog books = LoadBookCatalog();
        ItemCatalog items = AssetDatabase.LoadAssetAtPath<ItemCatalog>(ItemCatalogPath);
        Assert.That(items, Is.Not.Null, "Нет общего каталога предметов: " + ItemCatalogPath);

        for (int i = 0; i < books.Entries.Count; i++)
        {
            ItemData item = books.Entries[i].item;
            Assert.That(item, Is.Not.Null);
            Assert.That(items.FindById(item.itemId), Is.SameAs(item),
                "Книжный предмет отсутствует в ItemCatalog: " + item.itemId);
        }
    }

    [Test]
    public void BookPrefabs_ExistAndBaseCubeHasPickupComponents()
    {
        GameObject basePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabFolder + "/Book_Cube.prefab");
        Assert.That(basePrefab, Is.Not.Null, "Нет базового префаба Book_Cube.prefab.");

        BoxCollider box = basePrefab.GetComponent<BoxCollider>();
        BookPickup pickup = basePrefab.GetComponent<BookPickup>();
        Assert.That(box, Is.Not.Null, "У префаба книги должен быть кубический BoxCollider.");
        Assert.That(pickup, Is.Not.Null, "На префабе книги должен быть BookPickup.");
        Assert.That(box.size.x, Is.GreaterThan(0.1f));
        Assert.That(box.size.y, Is.GreaterThan(0.05f));
        Assert.That(box.size.z, Is.GreaterThan(0.1f));
        Assert.That(pickup.Book, Is.Not.Null, "У BookPickup не назначена книга.");
        Assert.That(pickup.InventoryItem, Is.Not.Null, "У книги нет предмета для инвентаря.");

        OutlineTarget baseOutline = basePrefab.GetComponent<OutlineTarget>();
        Assert.That(baseOutline, Is.Not.Null, "На префабе книги должен быть OutlineTarget для подсветки.");
        var outlineSerialized = new SerializedObject(baseOutline);
        Assert.That(outlineSerialized.FindProperty("outlineMaterial").objectReferenceValue, Is.Not.Null,
            "У OutlineTarget книги не назначен материал контура.");

        Transform coverTop = basePrefab.transform.Find("Cover Top");
        Transform pages = basePrefab.transform.Find("Pages");
        Assert.That(coverTop, Is.Not.Null, "У префаба нет куба обложки Cover Top.");
        Assert.That(pages, Is.Not.Null, "У префаба нет куба страниц Pages.");
        Assert.That(coverTop.GetComponent<MeshFilter>(), Is.Not.Null);
        Assert.That(coverTop.GetComponent<MeshRenderer>(), Is.Not.Null);

        BookCatalog catalog = LoadBookCatalog();
        for (int i = 0; i < catalog.Entries.Count; i++)
        {
            BookCatalogEntry entry = catalog.Entries[i];
            string path = PrefabFolder + "/" + entry.book.name + ".prefab";
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            Assert.That(prefab, Is.Not.Null, "Нет готового префаба книги: " + path);

            BookPickup prefabPickup = prefab.GetComponent<BookPickup>();
            Assert.That(prefabPickup, Is.Not.Null, "В префабе " + path + " нет BookPickup.");
            Assert.That(prefabPickup.Book, Is.SameAs(entry.book), "Префаб " + path + " ссылается на другую книгу.");
            Assert.That(prefabPickup.InventoryItem, Is.SameAs(entry.item),
                "Префаб " + path + " ссылается на другой предмет инвентаря.");

            OutlineTarget prefabOutline = prefab.GetComponent<OutlineTarget>();
            Assert.That(prefabOutline, Is.Not.Null, "В префабе " + path + " нет OutlineTarget.");
            var prefabOutlineSerialized = new SerializedObject(prefabOutline);
            Assert.That(prefabOutlineSerialized.FindProperty("outlineMaterial").objectReferenceValue, Is.Not.Null,
                "В префабе " + path + " не назначен материал контура.");
        }
    }

    [Test]
    public void BookPickup_SetHighlighted_TogglesVisibleOutline()
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabFolder + "/Book_Cube.prefab");
        Assert.That(prefab, Is.Not.Null);

        var instance = Track((GameObject)PrefabUtility.InstantiatePrefab(prefab));
        BookPickup pickup = instance.GetComponent<BookPickup>();
        OutlineTarget outline = instance.GetComponent<OutlineTarget>();
        Assert.That(pickup, Is.Not.Null);
        Assert.That(outline, Is.Not.Null);

        Transform coverTop = instance.transform.Find("Cover Top");
        Assert.That(coverTop, Is.Not.Null);

        pickup.SetHighlighted(true);

        Assert.That(pickup.IsHighlighted, Is.True);
        Assert.That(outline.IsVisible, Is.True, "Подсвеченная книга должна показывать контур.");
        Assert.That(outline.CopyCount, Is.GreaterThan(0), "OutlineTarget должен построить копии мешей книги.");

        Transform copy = coverTop.Find("Outline");
        Assert.That(copy, Is.Not.Null, "У куба обложки должна появиться вывернутая копия контура.");
        Assert.That(copy.gameObject.activeSelf, Is.True);

        int copiesBefore = outline.CopyCount;
        pickup.SetHighlighted(true);
        Assert.That(outline.CopyCount, Is.EqualTo(copiesBefore), "Повторная подсветка не должна пересоздавать копии мешей книги.");

        pickup.SetHighlighted(false);
        Assert.That(pickup.IsHighlighted, Is.False);
        Assert.That(outline.IsVisible, Is.False, "После снятия подсветки контур должен погаснуть.");
        Assert.That(copy.gameObject.activeSelf, Is.False);
    }

    [Test]
    public void BookPickup_AddsBookToInventory_AndCannotBePickedTwice()
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabFolder + "/Book_Cube.prefab");
        Assert.That(prefab, Is.Not.Null);

        var instance = Track((GameObject)PrefabUtility.InstantiatePrefab(prefab));
        var host = Track(new GameObject("BookPickupInventoryHost"));
        Inventory inventory = host.AddComponent<Inventory>();

        // Добавление любого предмета инициализирует слоты и в EditMode-тесте.
        ItemData filler = AssetDatabase.LoadAssetAtPath<ItemData>("Assets/Combat/Items/SwordItem.asset");
        Assert.That(filler, Is.Not.Null);
        Assert.That(inventory.AddItem(filler, 1), Is.True);

        BookPickup pickup = instance.GetComponent<BookPickup>();
        Assert.That(pickup.CanInteract, Is.True);

        BookPickupResult result = pickup.TryPickup(inventory, out BookDefinition picked, out bool stored);

        Assert.That(result, Is.EqualTo(BookPickupResult.PickedUp));
        Assert.That(stored, Is.True);
        Assert.That(picked, Is.SameAs(pickup.Book));
        Assert.That(inventory.GetItemCount(pickup.InventoryItem), Is.EqualTo(1));
        Assert.That(pickup.CanInteract, Is.False);
        Assert.That(instance.activeSelf, Is.False, "Подобранный куб книги должен исчезнуть из мира.");

        BookPickupResult second = pickup.TryPickup(inventory, out _, out bool secondStored);
        Assert.That(second, Is.EqualTo(BookPickupResult.Unavailable));
        Assert.That(secondStored, Is.False);
        Assert.That(inventory.GetItemCount(pickup.InventoryItem), Is.EqualTo(1), "Повторный подбор не должен дублировать книгу.");
    }

    [Test]
    public void BookPickup_LeavesCubeInWorld_WhenInventoryIsFull()
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabFolder + "/Book_Cube.prefab");
        Assert.That(prefab, Is.Not.Null);

        var instance = Track((GameObject)PrefabUtility.InstantiatePrefab(prefab));
        var host = Track(new GameObject("BookPickupFullInventoryHost"));
        Inventory inventory = host.AddComponent<Inventory>();

        ItemData filler = AssetDatabase.LoadAssetAtPath<ItemData>("Assets/Combat/Items/SwordItem.asset");
        Assert.That(filler, Is.Not.Null);
        Assert.That(filler.stackable, Is.False);

        int capacity = inventory.Width * inventory.Height;
        for (int i = 0; i < capacity; i++)
            Assert.That(inventory.AddItem(filler, 1), Is.True, "Не удалось занять слот " + i);

        BookPickup pickup = instance.GetComponent<BookPickup>();
        Assert.That(inventory.GetFreeSpace(pickup.InventoryItem), Is.EqualTo(0));

        BookPickupResult result = pickup.TryPickup(inventory, out BookDefinition picked, out bool stored);

        Assert.That(result, Is.EqualTo(BookPickupResult.InventoryFull));
        Assert.That(stored, Is.False);
        Assert.That(picked, Is.Null);
        Assert.That(instance.activeSelf, Is.True, "При полном инвентаре книга должна остаться в мире.");
        Assert.That(pickup.CanInteract, Is.True);
    }

    [Test]
    public void BookDefinition_ConfigureAndValidation_HandleEmptyPages()
    {
        var book = Track(ScriptableObject.CreateInstance<BookDefinition>());
        book.Configure("test.book", "Тестовая книга", "Тестовый автор", BookGenre.Poetry,
            "Краткое описание", Color.cyan,
            new[] { new BookPage("Первая", "Текст первой страницы."), new BookPage("", "Текст второй страницы.") });

        Assert.That(book.IsValid(out string error), Is.True, error);
        Assert.That(book.PageCount, Is.EqualTo(2));
        Assert.That(book.GetPage(0).DisplayHeading, Is.EqualTo("Первая"));
        Assert.That(book.GetPage(1).DisplayHeading, Is.Empty);
        Assert.That(book.GetPage(2), Is.Null);
        Assert.That(book.GetPage(-1), Is.Null);
        Assert.That(book.Title, Is.EqualTo("Тестовая книга"));
        Assert.That(book.GenreDisplayName, Is.EqualTo(BookGenreInfo.GetDisplayName(BookGenre.Poetry)));

        var empty = Track(ScriptableObject.CreateInstance<BookDefinition>());
        empty.Configure("test.empty", "Пустая", "Никто", BookGenre.Folklore, "", Color.gray,
            new[] { new BookPage("Пробел", "   ") });
        Assert.That(empty.IsValid(out string emptyError), Is.False);
        Assert.That(emptyError, Does.Contain("пустая страница"));
    }
}
