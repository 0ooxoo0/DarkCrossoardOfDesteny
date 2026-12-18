#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

/// <summary>
/// Идемпотентная сборка книжной системы: семь образцовых книг разных жанров,
/// предметы инвентаря, иконки, материалы, префабы-кубы и каталоги.
/// Меню: Tools → Books → Setup Book System. Открытые сцены не изменяются.
/// </summary>
public static partial class BookSetup
{
    private const string BooksRoot = "Assets/Books";
    private const string DefinitionsFolder = BooksRoot + "/Definitions";
    private const string ItemsFolder = BooksRoot + "/Items";
    private const string IconsFolder = BooksRoot + "/Icons";
    private const string MaterialsFolder = BooksRoot + "/Materials";
    private const string PrefabsFolder = BooksRoot + "/Prefabs";
    private const string CatalogFolder = "Assets/Resources/Books";
    private const string BookCatalogPath = CatalogFolder + "/BookCatalog.asset";
    private const string ItemCatalogPath = "Assets/Resources/Items/ItemCatalog.asset";
    private const string CoverMaterialPath = MaterialsFolder + "/Book_Cover.mat";
    private const string PagesMaterialPath = MaterialsFolder + "/Book_Pages.mat";
    private const string ClaspMaterialPath = MaterialsFolder + "/Book_Clasp.mat";
    private const string SharedOutlineMaterialPath = "Assets/Scripts/Inventary/Materials/OutlineMaterial.mat";
    private const string FallbackOutlineMaterialPath = MaterialsFolder + "/Book_Outline.mat";
    private const int ItemDataVersion = 1;
    private const int IconSize = 128;

    [MenuItem("Tools/Books/Setup Book System", priority = 0)]
    public static void SetupAll()
    {
        if (EditorApplication.isPlaying)
        {
            Debug.LogWarning("[BookSetup] Выйдите из Play mode перед запуском Tools → Books → Setup Book System.");
            return;
        }

        EnsureFolder(BooksRoot);
        EnsureFolder(DefinitionsFolder);
        EnsureFolder(ItemsFolder);
        EnsureFolder(IconsFolder);
        EnsureFolder(MaterialsFolder);
        EnsureFolder(PrefabsFolder);
        EnsureFolder("Assets/Resources");
        EnsureFolder(CatalogFolder);

        BookSpec[] specs = CreateSampleSpecs();

        Material coverMaterial = CreateOrUpdateMaterial(CoverMaterialPath,
            new Color(0.24f, 0.16f, 0.12f, 1f), 0f, 0.24f);
        Material pagesMaterial = CreateOrUpdateMaterial(PagesMaterialPath,
            new Color(0.86f, 0.80f, 0.67f, 1f), 0f, 0.10f);
        Material claspMaterial = CreateOrUpdateMaterial(ClaspMaterialPath,
            new Color(0.72f, 0.56f, 0.30f, 1f), 0.65f, 0.52f);
        Material outlineMaterial = ResolveOutlineMaterial();

        var entries = new List<BookCatalogEntry>();
        GameObject basePrefab = null;

        for (int i = 0; i < specs.Length; i++)
        {
            BookSpec spec = specs[i];
            BookDefinition book = CreateOrUpdateBook(spec);
            Sprite icon = CreateBookIcon(IconsFolder + "/Icon_Book_" + spec.Slug + ".png", ParseColor(spec.CoverHex));
            ItemData item = CreateOrUpdateItem(spec, icon);
            entries.Add(new BookCatalogEntry { book = book, item = item });

            CreateBookPrefab("Book_" + spec.Slug, book, item, coverMaterial, pagesMaterial, claspMaterial, outlineMaterial);

            if (i == 0)
                basePrefab = CreateBookPrefab("Book_Cube", book, item, coverMaterial, pagesMaterial, claspMaterial, outlineMaterial);
        }

        SaveBookCatalog(entries);
        int addedToItemCatalog = AddItemsToItemCatalog(entries);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        Debug.Log("[BookSetup] Готово: " + specs.Length + " книг, " + (specs.Length + 1) + " префабов, " +
                  "BookCatalog: " + BookCatalogPath + ", новых предметов в ItemCatalog: " + addedToItemCatalog +
                  ". Открытые сцены не изменялись." + (basePrefab != null ? " Базовый префаб: " + BasePrefabFileName() : ""));
    }

    private static string BasePrefabFileName()
    {
        return "Book_Cube.prefab";
    }

    // ---------------------------------------------------------------- Книги и предметы

    private static BookDefinition CreateOrUpdateBook(BookSpec spec)
    {
        string path = DefinitionsFolder + "/Book_" + spec.Slug + ".asset";
        BookDefinition book = AssetDatabase.LoadAssetAtPath<BookDefinition>(path);
        if (book == null)
        {
            book = ScriptableObject.CreateInstance<BookDefinition>();
            AssetDatabase.CreateAsset(book, path);
        }

        book.Configure(spec.Id, spec.Title, spec.Author, spec.Genre, spec.Summary, ParseColor(spec.CoverHex), spec.Pages);
        EditorUtility.SetDirty(book);
        return book;
    }

    private static ItemData CreateOrUpdateItem(BookSpec spec, Sprite icon)
    {
        string path = ItemsFolder + "/Book_" + spec.Slug + ".asset";
        ItemData item = AssetDatabase.LoadAssetAtPath<ItemData>(path);
        if (item == null)
        {
            item = ScriptableObject.CreateInstance<ItemData>();
            AssetDatabase.CreateAsset(item, path);
        }

        item.itemId = spec.Id;
        item.itemName = spec.Title;
        item.description = spec.ItemDescription;
        item.icon = icon;
        item.type = ItemType.Book;
        item.stackable = false;
        item.maxStackSize = 1;
        item.sellPrice = Mathf.Max(0, spec.Price);
        item.useKind = ItemUseKind.Book;
        item.consumable = false;
        item.weaponData = null;
        item.technique = null;
        item.breakthroughTags = new List<string>();
        // Книги не участвуют в старой миграции ItemType — сразу помечаем актуальную версию.
        item.MarkMigrated(ItemDataVersion);
        EditorUtility.SetDirty(item);
        return item;
    }

    private static void SaveBookCatalog(List<BookCatalogEntry> entries)
    {
        BookCatalog catalog = AssetDatabase.LoadAssetAtPath<BookCatalog>(BookCatalogPath);
        if (catalog == null)
        {
            catalog = ScriptableObject.CreateInstance<BookCatalog>();
            AssetDatabase.CreateAsset(catalog, BookCatalogPath);
        }

        catalog.Configure(entries);
        EditorUtility.SetDirty(catalog);
    }

    private static int AddItemsToItemCatalog(List<BookCatalogEntry> entries)
    {
        ItemCatalog catalog = AssetDatabase.LoadAssetAtPath<ItemCatalog>(ItemCatalogPath);
        if (catalog == null)
        {
            catalog = ScriptableObject.CreateInstance<ItemCatalog>();
            AssetDatabase.CreateAsset(catalog, ItemCatalogPath);
        }

        var serialized = new SerializedObject(catalog);
        SerializedProperty list = serialized.FindProperty("items");
        if (list == null || !list.isArray)
        {
            Debug.LogWarning("[BookSetup] В ItemCatalog не найдено поле items — книги не добавлены в общий каталог предметов.");
            return 0;
        }

        var existing = new HashSet<Object>();
        for (int i = 0; i < list.arraySize; i++)
        {
            Object value = list.GetArrayElementAtIndex(i).objectReferenceValue;
            if (value != null) existing.Add(value);
        }

        int added = 0;
        for (int i = 0; i < entries.Count; i++)
        {
            ItemData item = entries[i].item;
            if (item == null || existing.Contains(item)) continue;

            list.InsertArrayElementAtIndex(list.arraySize);
            list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = item;
            existing.Add(item);
            added++;
        }

        serialized.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(catalog);
        return added;
    }

    // ---------------------------------------------------------------- Материалы

    private static Material CreateOrUpdateMaterial(string path, Color color, float metallic, float smoothness)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) shader = Shader.Find("Standard");
        if (shader == null) shader = Shader.Find("Sprites/Default");

        Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            material = new Material(shader);
            AssetDatabase.CreateAsset(material, path);
        }
        else if (shader != null && material.shader != shader)
        {
            material.shader = shader;
        }

        if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
        if (material.HasProperty("_Color")) material.SetColor("_Color", color);
        if (material.HasProperty("_Metallic")) material.SetFloat("_Metallic", metallic);
        if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", smoothness);
        if (material.HasProperty("_Glossiness")) material.SetFloat("_Glossiness", smoothness);

        material.name = Path.GetFileNameWithoutExtension(path);
        EditorUtility.SetDirty(material);
        return material;
    }

    private static Material ResolveOutlineMaterial()
    {
        Material shared = AssetDatabase.LoadAssetAtPath<Material>(SharedOutlineMaterialPath);
        if (shared != null) return shared;

        Shader shader = Shader.Find("Inventory/Outline");
        if (shader == null)
        {
            Debug.LogWarning("[BookSetup] Не найден шейдер Inventory/Outline — книги будут без контура подсветки.");
            return null;
        }

        EnsureFolder(MaterialsFolder);
        Material fallback = AssetDatabase.LoadAssetAtPath<Material>(FallbackOutlineMaterialPath);
        if (fallback == null)
        {
            fallback = new Material(shader);
            AssetDatabase.CreateAsset(fallback, FallbackOutlineMaterialPath);
        }
        else
        {
            fallback.shader = shader;
        }

        fallback.SetColor("_OutlineColor", new Color(1f, 0.82f, 0.3f, 1f));
        fallback.SetFloat("_OutlineWidth", 0.06f);
        EditorUtility.SetDirty(fallback);
        return fallback;
    }

    // ---------------------------------------------------------------- Префабы

    private static GameObject CreateBookPrefab(string prefabName, BookDefinition book, ItemData item,
        Material coverMaterial, Material pagesMaterial, Material claspMaterial, Material outlineMaterial)
    {
        string path = PrefabsFolder + "/" + prefabName + ".prefab";

        Scene preview = EditorSceneManager.NewPreviewScene();
        GameObject root = null;

        try
        {
            root = new GameObject(prefabName, typeof(BoxCollider));
            EditorSceneManager.MoveGameObjectToScene(root, preview);
            root.layer = 0;

            BoxCollider box = root.GetComponent<BoxCollider>();
            box.center = Vector3.zero;
            box.size = new Vector3(0.31f, 0.105f, 0.41f);
            box.isTrigger = false;

            BookPickup pickup = root.AddComponent<BookPickup>();
            OutlineTarget outlineTarget = root.AddComponent<OutlineTarget>();

            // Кубическая книга из примитивов: обложка сверху/снизу, корешок, блок страниц и застёжка.
            GameObject coverTop = CreateCube("Cover Top", root.transform, preview, coverMaterial,
                new Vector3(0.30f, 0.016f, 0.40f), new Vector3(0f, 0.032f, 0f));
            CreateCube("Cover Bottom", root.transform, preview, coverMaterial,
                new Vector3(0.30f, 0.016f, 0.40f), new Vector3(0f, -0.032f, 0f));
            CreateCube("Spine", root.transform, preview, coverMaterial,
                new Vector3(0.022f, 0.080f, 0.40f), new Vector3(-0.139f, 0f, 0f));
            CreateCube("Pages", root.transform, preview, pagesMaterial,
                new Vector3(0.274f, 0.048f, 0.384f), new Vector3(0.008f, 0f, 0f));
            CreateCube("Clasp", root.transform, preview, claspMaterial,
                new Vector3(0.034f, 0.010f, 0.085f), new Vector3(0.096f, 0.045f, 0f));

            var serialized = new SerializedObject(pickup);
            SetObject(serialized, "book", book);
            SetObject(serialized, "inventoryItem", item);
            SetObject(serialized, "coverRenderer", coverTop.GetComponent<MeshRenderer>());
            SetFloat(serialized, "pickupRange", 3f);
            SetInt(serialized, "fallbackInteractKey", (int)Key.E);
            SetBool(serialized, "destroyAfterPickup", true);
            SetBool(serialized, "openReaderAfterPickup", true);
            SetString(serialized, "coverColorProperty", "_BaseColor");
            serialized.ApplyModifiedPropertiesWithoutUndo();

            // Контур подсветки: тот же Inventory/Outline, что у контейнеров лута.
            var outlineSerialized = new SerializedObject(outlineTarget);
            SetObject(outlineSerialized, "outlineMaterial", outlineMaterial);
            outlineSerialized.ApplyModifiedPropertiesWithoutUndo();

            GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, path);
            if (saved == null)
                Debug.LogError("[BookSetup] Не удалось сохранить префаб " + path);
            return saved;
        }
        finally
        {
            if (preview.IsValid()) EditorSceneManager.ClosePreviewScene(preview);
        }
    }

    private static GameObject CreateCube(string name, Transform parent, Scene previewScene, Material material,
        Vector3 scale, Vector3 localPosition)
    {
        GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
        EditorSceneManager.MoveGameObjectToScene(cube, previewScene);
        cube.name = name;
        cube.layer = 0;

        Collider collider = cube.GetComponent<Collider>();
        if (collider != null) Object.DestroyImmediate(collider);

        cube.transform.SetParent(parent, false);
        cube.transform.localPosition = localPosition;
        cube.transform.localRotation = Quaternion.identity;
        cube.transform.localScale = scale;

        MeshRenderer renderer = cube.GetComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.On;
        renderer.receiveShadows = true;
        return cube;
    }

    private static void SetObject(SerializedObject serialized, string propertyName, Object value)
    {
        SerializedProperty property = serialized.FindProperty(propertyName);
        if (property != null) property.objectReferenceValue = value;
    }

    private static void SetFloat(SerializedObject serialized, string propertyName, float value)
    {
        SerializedProperty property = serialized.FindProperty(propertyName);
        if (property != null) property.floatValue = value;
    }

    private static void SetInt(SerializedObject serialized, string propertyName, int value)
    {
        SerializedProperty property = serialized.FindProperty(propertyName);
        if (property != null) property.intValue = value;
    }

    private static void SetBool(SerializedObject serialized, string propertyName, bool value)
    {
        SerializedProperty property = serialized.FindProperty(propertyName);
        if (property != null) property.boolValue = value;
    }

    private static void SetString(SerializedObject serialized, string propertyName, string value)
    {
        SerializedProperty property = serialized.FindProperty(propertyName);
        if (property != null) property.stringValue = value;
    }

    // ---------------------------------------------------------------- Иконки инвентаря

    /// <summary>
    /// Рисует процедурную пиксельную иконку книги в цвете обложки и импортирует её как Sprite.
    /// Иконка детерминирована и не требует внешних картинок.
    /// </summary>
    private static Sprite CreateBookIcon(string path, Color cover)
    {
        const int size = IconSize;
        var pixels = new Color32[size * size];
        var clear = new Color32(0, 0, 0, 0);
        for (int i = 0; i < pixels.Length; i++) pixels[i] = clear;

        Color32 page = new Color32(228, 213, 181, 255);
        Color32 pageShade = new Color32(196, 179, 145, 255);
        Color32 pageEdge = new Color32(160, 142, 110, 255);
        Color32 coverMain = ToColor32(cover);
        Color32 coverSpine = ToColor32(Color.Lerp(cover, Color.black, 0.46f));
        Color32 coverDark = ToColor32(Color.Lerp(cover, Color.black, 0.30f));
        Color32 coverLight = ToColor32(Color.Lerp(cover, Color.white, 0.24f));
        Color32 gold = new Color32(210, 174, 100, 255);
        Color32 goldDim = new Color32(150, 116, 64, 255);

        // Блок страниц, выглядывающий справа из-под обложки.
        FillRoundedRect(pixels, size, 82, 20, 102, 108, 2, page);
        FillRect(pixels, size, 84, 20, 102, 22, pageEdge);
        FillRect(pixels, size, 101, 22, 102, 108, pageEdge);
        for (int y = 30; y <= 96; y += 12)
            FillRect(pixels, size, 88, y, 99, y + 1, pageShade);

        // Задняя тень обложки.
        FillRoundedRect(pixels, size, 21, 13, 85, 115, 4, coverDark);

        // Передняя обложка с закруглёнными углами.
        for (int y = 14; y <= 114; y++)
        {
            for (int x = 21; x <= 85; x++)
            {
                if (!InsideRoundedRect(x, y, 21, 14, 85, 114, 4)) continue;

                Color32 c = coverMain;
                if (x <= 32) c = coverSpine; // корешок
                else if (x <= 35) c = coverDark; // сгиб у корешка
                if (x == 22 && y > 17 && y < 111) c = coverLight;
                if (x >= 37 && x <= 84 && y == 113) c = coverLight;
                if (x >= 37 && x <= 84 && y == 15) c = coverDark;

                pixels[y * size + x] = c;
            }
        }

        // Золотая рамка на передней обложке.
        FillRect(pixels, size, 40, 24, 41, 104, goldDim);
        FillRect(pixels, size, 78, 24, 79, 104, goldDim);
        FillRect(pixels, size, 40, 103, 79, 104, goldDim);
        FillRect(pixels, size, 40, 24, 79, 25, goldDim);

        // Ромб-эмблема в центре обложки.
        const int cx = 60;
        const int cy = 64;
        for (int dy = -13; dy <= 13; dy++)
        {
            for (int dx = -13; dx <= 13; dx++)
            {
                int dist = Mathf.Abs(dx) + Mathf.Abs(dy);
                Color32 c;
                if (dist == 13 || dist == 12) c = goldDim;
                else if (dist == 11 || dist == 10) c = coverDark;
                else if (dist <= 6) c = gold;
                else c = coverMain;

                if (dist <= 6 && dist <= 2) c = coverDark;
                PutPixel(pixels, size, cx + dx, cy + dy, c);
            }
        }

        // Маленькие золотые точки над и под эмблемой.
        FillRect(pixels, size, 59, 92, 61, 94, goldDim);
        FillRect(pixels, size, 59, 34, 61, 36, goldDim);

        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
        texture.SetPixels32(pixels);
        texture.Apply();

        string directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory)) Directory.CreateDirectory(directory);

        File.WriteAllBytes(path, texture.EncodeToPNG());
        Object.DestroyImmediate(texture);

        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        var importer = AssetImporter.GetAtPath(path) as TextureImporter;
        if (importer != null)
        {
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.spritePixelsPerUnit = 128f;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = false;
            importer.filterMode = FilterMode.Bilinear;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SaveAndReimport();
        }

        Sprite sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
        if (sprite == null) Debug.LogWarning("[BookSetup] Не удалось загрузить иконку книги: " + path);
        return sprite;
    }

    private static Color32 ToColor32(Color color)
    {
        return new Color32(
            (byte)Mathf.RoundToInt(Mathf.Clamp01(color.r) * 255f),
            (byte)Mathf.RoundToInt(Mathf.Clamp01(color.g) * 255f),
            (byte)Mathf.RoundToInt(Mathf.Clamp01(color.b) * 255f),
            (byte)Mathf.RoundToInt(Mathf.Clamp01(color.a) * 255f));
    }

    private static void PutPixel(Color32[] pixels, int size, int x, int y, Color32 color)
    {
        if (x < 0 || x >= size || y < 0 || y >= size) return;
        pixels[y * size + x] = color;
    }

    private static void FillRect(Color32[] pixels, int size, int x0, int y0, int x1, int y1, Color32 color)
    {
        for (int y = y0; y <= y1; y++)
        {
            for (int x = x0; x <= x1; x++)
                PutPixel(pixels, size, x, y, color);
        }
    }

    private static bool InsideRoundedRect(int x, int y, int x0, int y0, int x1, int y1, int radius)
    {
        if (x < x0 || x > x1 || y < y0 || y > y1) return false;

        int dx = 0;
        int dy = 0;
        if (x < x0 + radius) dx = x0 + radius - x;
        else if (x > x1 - radius) dx = x - (x1 - radius);

        if (y < y0 + radius) dy = y0 + radius - y;
        else if (y > y1 - radius) dy = y - (y1 - radius);

        return dx * dx + dy * dy <= radius * radius;
    }

    private static void FillRoundedRect(Color32[] pixels, int size, int x0, int y0, int x1, int y1, int radius, Color32 color)
    {
        for (int y = y0; y <= y1; y++)
        {
            for (int x = x0; x <= x1; x++)
            {
                if (InsideRoundedRect(x, y, x0, y0, x1, y1, radius))
                    PutPixel(pixels, size, x, y, color);
            }
        }
    }

    // ---------------------------------------------------------------- Утилиты

    private static Color ParseColor(string html)
    {
        return ColorUtility.TryParseHtmlString(html, out Color color) ? color : new Color(0.35f, 0.22f, 0.16f, 1f);
    }

    private static void EnsureFolder(string assetPath)
    {
        if (string.IsNullOrEmpty(assetPath) || AssetDatabase.IsValidFolder(assetPath)) return;

        string normalized = assetPath.Replace('\\', '/');
        int slash = normalized.LastIndexOf('/');
        if (slash <= 0)
        {
            Debug.LogWarning("[BookSetup] Не удалось создать папку " + assetPath);
            return;
        }

        string parent = normalized.Substring(0, slash);
        string leaf = normalized.Substring(slash + 1);
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, leaf);
    }
}
#endif
