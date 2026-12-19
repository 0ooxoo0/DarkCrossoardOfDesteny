using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Проверки ядра Codex: полнота реестра по реальным данным игры, уникальность id,
/// поиск/категории, rich-ссылки и безопасные null-guard'ы UI.
/// </summary>
public class CodexTests
{
    private static CodexDatabase LoadDatabase()
    {
        CodexDatabase.ResetCache();
        CodexDatabase database = CodexDatabase.Load();
        Assert.That(database, Is.Not.Null, "CodexDatabase.Load() обязан возвращать реестр.");
        return database;
    }

    [Test]
    public void Load_ReturnsRegistry_WithManualCoreArticles()
    {
        CodexDatabase database = LoadDatabase();
        Assert.That(database.Count, Is.GreaterThan(100), "Реестр должен содержать все предметы, техники и статьи.");

        string[] requiredIds =
        {
            CodexIds.StationAlchemy,
            CodexIds.StationAltar,
            CodexIds.StatusQi,
            CodexIds.StatusShield,
            CodexIds.StatusQiSurge,
            CodexIds.StatusQiDeviation,
            CodexIds.StatusSevering,
            CodexIds.StatusComprehension,
            CodexIds.StatusRealm,
            CodexIds.StatusMeditation,
            CodexIds.StatusDaoPoints,
            CodexIds.StatusBreakthrough,
            CodexIds.StatusStreak,
            CodexIds.StatusDaySeal,
            CodexIds.StatusSpiritualStones,
            CodexIds.DaoOverview,
            CodexIds.TechniqueOverview,
            CodexIds.OmenOverview,
            CodexIds.SeedOverview,
            CodexIds.EnemySwarmSpider,
            CodexIds.EnemyBoar,
            CodexIds.EnemySheep,
            CodexIds.EnemyHorse,
            CodexIds.EnemyDummy
        };

        for (int i = 0; i < requiredIds.Length; i++)
        {
            Assert.That(database.TryGet(requiredIds[i], out CodexEntry entry), Is.True,
                "Нет статьи Codex: " + requiredIds[i]);
            Assert.That(entry.Title, Is.Not.Null.And.Not.Empty, "Пустой заголовок: " + requiredIds[i]);
            Assert.That(entry.Summary, Is.Not.Null.And.Not.Empty, "Пустой summary: " + requiredIds[i]);
            Assert.That(entry.Body, Is.Not.Null.And.Not.Empty, "Пустой body: " + requiredIds[i]);
        }

        Assert.That(database.Find("codex:station.alchemy"), Is.Not.Null,
            "Find должен принимать ссылку с префиксом codex:.");
        Assert.That(database.Find("station.alchemy").Body, Does.Contain("E"));
        Assert.That(database.Find(CodexIds.StationAltar).Body, Does.Contain("×2"));
        Assert.That(database.Find(CodexIds.StatusQiSurge).Body, Does.Contain("Срыв Ци"));
    }

    [Test]
    public void Database_CoversAllItemsTechniquesDaoRetentionAlchemyAndBooks()
    {
        CodexDatabase database = LoadDatabase();

        ItemCatalog itemCatalog = Resources.Load<ItemCatalog>(ItemCatalog.ResourcesPath);
        Assert.That(itemCatalog, Is.Not.Null, "Нет ItemCatalog в Resources.");
        Assert.That(itemCatalog.Items, Is.Not.Null.And.Count.GreaterThan(0));
        for (int i = 0; i < itemCatalog.Items.Count; i++)
        {
            ItemData item = itemCatalog.Items[i];
            Assert.That(item, Is.Not.Null);
            string id = CodexIds.Item(item.itemId);
            Assert.That(database.TryGet(id, out CodexEntry entry), Is.True, "Нет статьи предмета: " + id);
            Assert.That(entry.Title, Is.Not.Null.And.Not.Empty);
            Assert.That(entry.Body, Does.Contain("Тип:"));
        }

        ItemData seedFire = itemCatalog.FindById("seed_fire");
        Assert.That(seedFire, Is.Not.Null);
        Assert.That(database.TryGet(CodexIds.Seed(DaoType.Fire), out CodexEntry seedEntry), Is.True);
        Assert.That(seedEntry.Body, Does.Contain("навсегда"));
        Assert.That(seedEntry.Body, Does.Contain("60"));
        Assert.That(seedEntry.Category, Is.EqualTo(CodexCategory.Seeds));

        ItemData scroll = itemCatalog.FindById("scroll_sword_1");
        if (scroll != null)
        {
            Assert.That(database.Find(CodexIds.Item(scroll.itemId)).Body, Does.Contain("Удар клинка"));
        }

        CultivationConfig config = CultivationConfig.Load();
        Assert.That(config, Is.Not.Null);
        Assert.That(config.DaoPaths, Is.Not.Null.And.Count.EqualTo(5));
        var techniqueIds = new HashSet<string>();
        for (int p = 0; p < config.DaoPaths.Count; p++)
        {
            DaoPath path = config.DaoPaths[p];
            Assert.That(path, Is.Not.Null);
            IReadOnlyList<TechniqueData> techniques = path.Techniques;
            for (int t = 0; t < techniques.Count; t++)
            {
                TechniqueData technique = techniques[t];
                if (technique == null) continue;
                if (!techniqueIds.Add(technique.TechniqueId)) continue;
                string id = CodexIds.Technique(technique.TechniqueId);
                Assert.That(database.TryGet(id, out CodexEntry entry), Is.True, "Нет статьи техники: " + id);
                Assert.That(entry.Title, Is.EqualTo(technique.DisplayName));
            }
        }

        for (int i = 0; i < CultivationDefaults.Techniques.Length; i++)
        {
            string id = CodexIds.Technique(CultivationDefaults.Techniques[i].Id);
            Assert.That(database.Has(id), Is.True, "Нет статьи базовой техники: " + id);
        }

        for (int i = 0; i < DaoTypeInfo.All.Length; i++)
        {
            DaoType type = DaoTypeInfo.All[i];
            string daoId = CodexIds.Dao(type);
            Assert.That(database.TryGet(daoId, out CodexEntry entry), Is.True, "Нет статьи Дао: " + daoId);
            Assert.That(entry.Body, Does.Contain(DaoTypeInfo.GetDisplayName(type)));
        }

        RetentionConfig retention = RetentionConfig.Load();
        Assert.That(retention, Is.Not.Null, "Нет RetentionConfig в Resources.");
        for (int i = 0; i < RetentionOmens.All.Length; i++)
        {
            string omenId = CodexIds.Omen(RetentionOmens.All[i].Id);
            Assert.That(database.Has(omenId), Is.True, "Нет статьи знамения: " + omenId);
        }
        Assert.That(retention.Tasks, Is.Not.Null.And.Count.GreaterThan(0));
        for (int i = 0; i < retention.Tasks.Count; i++)
        {
            string trialId = CodexIds.Trial(retention.Tasks[i].id);
            Assert.That(database.Has(trialId), Is.True, "Нет статьи испытания: " + trialId);
        }
        Assert.That(retention.ShopEntries, Is.Not.Null.And.Count.GreaterThan(0));
        for (int i = 0; i < retention.ShopEntries.Count; i++)
        {
            string shopId = CodexIds.Shop(retention.ShopEntries[i].id);
            Assert.That(database.Has(shopId), Is.True, "Нет статьи товара лавки: " + shopId);
        }

        Assert.That(database.Has(CodexIds.StatusStreak), Is.True);
        Assert.That(database.Has(CodexIds.StatusDaySeal), Is.True);
        Assert.That(database.Has(CodexIds.StatusSpiritualStones), Is.True);

        IReadOnlyList<AlchemyRecipe> recipes = config.AlchemyRecipes;
        Assert.That(recipes, Is.Not.Null.And.Count.GreaterThan(0));
        for (int i = 0; i < recipes.Count; i++)
        {
            Assert.That(recipes[i], Is.Not.Null);
            string recipeId = CodexIds.Recipe(recipes[i].RecipeId);
            Assert.That(database.Has(recipeId), Is.True, "Нет статьи рецепта: " + recipeId);
        }

        BookCatalog books = BookCatalog.Load();
        Assert.That(books, Is.Not.Null, "Нет BookCatalog в Resources.");
        for (int i = 0; i < books.Entries.Count; i++)
        {
            BookDefinition book = books.Entries[i].book;
            Assert.That(book, Is.Not.Null);
            string bookId = CodexIds.Book(book.BookId);
            Assert.That(database.Has(bookId), Is.True, "Нет статьи книги: " + bookId);
        }
    }

    [Test]
    public void Database_IdsAreUnique_AndAllEntriesAreWellFormed()
    {
        CodexDatabase database = LoadDatabase();
        var ids = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase);
        IReadOnlyList<CodexEntry> all = database.All;
        for (int i = 0; i < all.Count; i++)
        {
            CodexEntry entry = all[i];
            Assert.That(entry, Is.Not.Null);
            Assert.That(entry.Id, Is.Not.Null.And.Not.Empty);
            Assert.That(ids.Add(entry.Id), Is.True, "Дублируется id статьи: " + entry.Id);
            Assert.That(entry.Title, Is.Not.Null.And.Not.Empty, "Пустой title у " + entry.Id);
            Assert.That(entry.Summary, Is.Not.Null.And.Not.Empty, "Пустой summary у " + entry.Id);
            Assert.That(entry.Body, Is.Not.Null.And.Not.Empty, "Пустой body у " + entry.Id);
            Assert.That(database.TryGet(entry.Id, out CodexEntry found), Is.True);
            Assert.That(found, Is.SameAs(entry));
        }
    }

    [Test]
    public void SearchAndFilter_WorkCaseInsensitive_AndByCategory()
    {
        CodexDatabase database = LoadDatabase();

        List<CodexEntry> stations = database.Search(CodexCategory.Stations, null);
        Assert.That(stations.Count, Is.GreaterThanOrEqualTo(2));
        Assert.That(stations.Exists(e => e.Id == CodexIds.StationAlchemy), Is.True);
        Assert.That(stations.Exists(e => e.Category != CodexCategory.Stations), Is.False);

        List<CodexEntry> lower = database.Search(null, "семя дао");
        List<CodexEntry> upper = database.Search(null, "СЕМЯ ДАО");
        Assert.That(lower.Count, Is.GreaterThan(0));
        Assert.That(upper.Count, Is.EqualTo(lower.Count), "Поиск не должен зависеть от регистра.");
        Assert.That(lower.Exists(e => e.Id == CodexIds.SeedOverview), Is.True);

        List<CodexEntry> seeds = database.Search(CodexCategory.Seeds, "семя");
        Assert.That(seeds.Count, Is.GreaterThan(0));
        Assert.That(seeds.Exists(e => e.Category != CodexCategory.Seeds), Is.False);

        List<CodexEntry> none = database.Search(null, "несуществующий-запрос-xyz");
        Assert.That(none, Is.Empty);
        Assert.That(database.Search(null, string.Empty).Count, Is.EqualTo(database.Count));
    }

    [Test]
    public void RichText_LinkLinkifyResolveStrip_WorkAsExpected()
    {
        string link = CodexRichText.Link("seed.fire", "семя Дао");
        Assert.That(link, Does.Contain("<link=\"codex:seed.fire\">"));
        Assert.That(link, Does.Contain("семя Дао"));
        Assert.That(link, Does.Contain("<u>"));
        Assert.That(link, Does.Contain("<b>"));
        Assert.That(link, Does.Contain(CodexRichText.LinkColor));
        Assert.That(link, Does.EndWith("</link>"));

        Assert.That(CodexRichText.ResolveLinkId("codex:seed.fire"), Is.EqualTo("seed.fire"));
        Assert.That(CodexRichText.ResolveLinkId("seed.fire"), Is.EqualTo("seed.fire"));
        Assert.That(CodexRichText.ResolveLinkId("  codex:item.seed_fire  "), Is.EqualTo("item.seed_fire"));
        Assert.That(CodexRichText.ResolveLinkId(null), Is.Empty);
        Assert.That(CodexLinkBinder.ResolveLinkId("codex:seed.fire"), Is.EqualTo("seed.fire"));

        string marker = "Откройте [[codex:seed.fire|семя Дао]] и [[status.qi]].";
        string linked = CodexRichText.Linkify(marker);
        Assert.That(linked, Does.Contain("<link=\"codex:seed.fire\">"));
        Assert.That(linked, Does.Contain("семя Дао"));
        Assert.That(linked, Does.Contain("<link=\"codex:status.qi\">"));
        Assert.That(linked, Does.Not.Contain("[["));
        Assert.That(linked, Does.Not.Contain("]]"));

        string plain = "Текст без маркеров <b>жирный</b>.";
        Assert.That(CodexRichText.Linkify(plain), Is.EqualTo(plain));

        string stripped = CodexRichText.StripCodexLinks(link);
        Assert.That(stripped, Does.Not.Contain("<link"));
        Assert.That(stripped, Does.Contain("семя Дао"));
    }

    [Test]
    public void PanelModel_FiltersAndComposesArticleWithRelatedLinks()
    {
        CodexDatabase database = LoadDatabase();

        IReadOnlyList<CodexEntry> filtered = CodexPanelModel.Filter(database, CodexCategory.Omens, "лавк");
        Assert.That(filtered.Count, Is.GreaterThan(0));

        List<CodexCategory> categories = CodexPanelModel.GetCategories(database);
        Assert.That(categories, Does.Contain(CodexCategory.Items));
        Assert.That(categories, Does.Contain(CodexCategory.Techniques));
        Assert.That(categories, Does.Contain(CodexCategory.Dao));
        Assert.That(categories, Does.Contain(CodexCategory.Stations));

        CodexEntry alchemy = database.Find(CodexIds.StationAlchemy);
        string text = CodexPanelModel.ComposeArticleText(database, alchemy);
        Assert.That(text, Does.Contain("Связанные статьи:"));
        Assert.That(text, Does.Contain("<link=\"codex:"));
        Assert.That(CodexPanelModel.FormatMeta(alchemy), Is.EqualTo("Станции"));

        Assert.That(CodexPanelModel.ResolveInitialEntryId(database, null, null, CodexIds.StationAltar),
            Is.EqualTo(CodexIds.StationAltar));
        Assert.That(CodexPanelModel.ResolveInitialEntryId(database, CodexCategory.Stations, null, "no.such.id"),
            Is.Not.Null.And.Not.Empty);
    }

    [Test]
    public void Builder_HandlesMissingSources_AndStillBuildsManualEntries()
    {
        List<CodexEntry> entries = CodexDatabaseBuilder.BuildAll(null, null, null, null);
        Assert.That(entries, Is.Not.Null.And.Count.GreaterThan(15));

        var ids = new HashSet<string>();
        bool hasAlchemy = false;
        bool hasQi = false;
        bool hasDaoOverview = false;
        for (int i = 0; i < entries.Count; i++)
        {
            Assert.That(ids.Add(entries[i].Id), Is.True, "Дубль id: " + entries[i].Id);
            if (entries[i].Id == CodexIds.StationAlchemy) hasAlchemy = true;
            if (entries[i].Id == CodexIds.StatusQi) hasQi = true;
            if (entries[i].Id == CodexIds.DaoOverview) hasDaoOverview = true;
        }
        Assert.That(hasAlchemy, Is.True);
        Assert.That(hasQi, Is.True);
        Assert.That(hasDaoOverview, Is.True);
    }

    [Test]
    public void ItemEffectDescriptions_ExplainSeedsScrollsAndPills()
    {
        ItemCatalog catalog = Resources.Load<ItemCatalog>(ItemCatalog.ResourcesPath);
        Assert.That(catalog, Is.Not.Null);

        ItemData seed = catalog.FindById("seed_fire");
        Assert.That(seed, Is.Not.Null);
        string seedEffects = CodexDatabaseBuilder.DescribeItemEffects(seed);
        Assert.That(seedEffects, Does.Contain("навсегда"));
        Assert.That(seedEffects.ToLowerInvariant(), Does.Contain("инвентар"));

        ItemData scroll = catalog.FindById("scroll_sword_1");
        Assert.That(scroll, Is.Not.Null);
        Assert.That(CodexDatabaseBuilder.DescribeItemEffects(scroll), Does.Contain("Удар клинка"));

        ItemData pill = catalog.FindById("pill.healing.normal");
        Assert.That(pill, Is.Not.Null);
        Assert.That(CodexDatabaseBuilder.DescribeItemEffects(pill), Does.Contain("HP"));
    }

    [Test]
    public void TooltipPanelAndHoverTarget_NullGuards_DoNotThrow()
    {
        Assert.DoesNotThrow(() =>
        {
            CodexTooltipUI.Hide();
            CodexTooltipUI.Follow(Vector2.zero);
            CodexTooltipUI.Show((CodexEntry)null, Vector2.zero);
            CodexPanelUI.CloseIfOpen();
        });
        Assert.That(CodexPanelUI.IsPanelOpen, Is.False);

        var host = new GameObject("CodexGuardsHost");
        try
        {
            CodexLinkBinder binder = host.AddComponent<CodexLinkBinder>();
            Assert.DoesNotThrow(() => binder.Bind(null));
            Assert.DoesNotThrow(() => binder.ClearHover());
            Assert.That(binder.IsHoveringLink, Is.False);

            CodexHoverTarget hover = CodexHoverTarget.Attach(host, "codex:seed.fire");
            Assert.That(hover, Is.Not.Null);
            Assert.That(hover.CodexId, Is.EqualTo("seed.fire"));
            Assert.DoesNotThrow(() => hover.OnPointerExit(null));
            Assert.That(hover.IsHovered, Is.False);
        }
        finally
        {
            Object.DestroyImmediate(host);
        }
    }

    [Test]
    public void CodexLinkLayer_TopModalPanel_BlocksUnderlyingBinders()
    {
        var host = new GameObject("CodexLayerProbe");
        var under = new GameObject("UnderPanel");
        var underText = new GameObject("UnderText");
        var codex = new GameObject("CodexPanel");
        var codexText = new GameObject("CodexText");
        try
        {
            under.transform.SetParent(host.transform, false);
            underText.transform.SetParent(under.transform, false);
            codex.transform.SetParent(host.transform, false);
            codexText.transform.SetParent(codex.transform, false);

            var stack = new List<GameObject> { under, codex };

            // Codex открыт поверх подложки: активны только ссылки Codex.
            Assert.That(CodexLinkBinder.IsOnTopInteractiveLayer(codexText.transform, stack, true, codex),
                Is.True);
            Assert.That(CodexLinkBinder.IsOnTopInteractiveLayer(underText.transform, stack, true, codex),
                Is.False, "Ссылки подложки под Codex не должны ловить hover/клик.");

            // Codex закрыли: активна подложка, ссылки Codex больше не активны.
            stack.Remove(codex);
            Assert.That(CodexLinkBinder.IsOnTopInteractiveLayer(underText.transform, stack, false, codex),
                Is.True, "После закрытия Codex ссылки подложки снова работают.");
            Assert.That(CodexLinkBinder.IsOnTopInteractiveLayer(codexText.transform, stack, false, codex),
                Is.False);

            // Codex открыт без записи в стеке (защитный случай): подложка всё равно заблокирована.
            Assert.That(CodexLinkBinder.IsOnTopInteractiveLayer(underText.transform, null, true, codex),
                Is.False);
            Assert.That(CodexLinkBinder.IsOnTopInteractiveLayer(codexText.transform, null, true, codex),
                Is.True);

            // Без модалок ссылки активны (Alt/туториал).
            Assert.That(CodexLinkBinder.IsOnTopInteractiveLayer(underText.transform, null, false, null),
                Is.True);
            Assert.That(CodexLinkBinder.IsOnTopInteractiveLayer(null, stack, false, null), Is.False);

            // CanvasGroup.interactable=false у предка блокирует слой.
            var group = under.AddComponent<CanvasGroup>();
            group.interactable = false;
            Assert.That(CodexLinkBinder.HasInteractableCanvasGroup(underText.transform), Is.False);
            group.interactable = true;
            Assert.That(CodexLinkBinder.HasInteractableCanvasGroup(underText.transform), Is.True);
        }
        finally
        {
            if (host != null) Object.DestroyImmediate(host);
        }
    }
}
