using System.Collections.Generic;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Проверки интеграции Codex с UI: ссылки в карточках обучения, «Знамениях Небес»,
/// Древе Дао, тултипе инвентаря и алхимии ведут на существующие статьи.
/// </summary>
public class CodexIntegrationTests
{
    private static readonly Regex LinkRegex = new Regex(@"<link=""codex:([^""]+)"">", RegexOptions.Compiled);

    private static CodexDatabase LoadDatabase()
    {
        CodexDatabase.ResetCache();
        CodexDatabase database = CodexDatabase.Load();
        Assert.That(database, Is.Not.Null);
        return database;
    }

    private static HashSet<string> ExtractLinkIds(string text)
    {
        var result = new HashSet<string>();
        if (string.IsNullOrEmpty(text)) return result;
        foreach (Match match in LinkRegex.Matches(text))
            result.Add(match.Groups[1].Value);
        return result;
    }

    [Test]
    public void TutorialContent_AfterLinkify_HasCodexLinks_ForKeyTerms()
    {
        CodexDatabase database = LoadDatabase();
        IReadOnlyList<TutorialStepDefinition> steps = TutorialContent.CreateSteps();
        var allIds = new HashSet<string>();
        int stepsWithLinks = 0;
        string allVisibleText = string.Empty;

        for (int i = 0; i < steps.Count; i++)
        {
            TutorialStepDefinition step = steps[i];
            string body = CodexRichText.Linkify(step.Body);
            string objective = CodexRichText.Linkify(step.Objective);
            Assert.That(body, Does.Not.Contain("[[codex:"));
            Assert.That(objective, Does.Not.Contain("[[codex:"));

            HashSet<string> bodyIds = ExtractLinkIds(body);
            HashSet<string> objectiveIds = ExtractLinkIds(objective);
            if (bodyIds.Count + objectiveIds.Count > 0) stepsWithLinks++;

            foreach (string id in bodyIds) allIds.Add(id);
            foreach (string id in objectiveIds) allIds.Add(id);
            allVisibleText += CodexRichText.StripCodexLinks(body) + "\n" + CodexRichText.StripCodexLinks(objective) + "\n";
        }

        Assert.That(stepsWithLinks, Is.GreaterThanOrEqualTo(6), "Ссылки должны быть в нескольких карточках обучения.");
        foreach (string id in allIds)
        {
            Assert.That(database.Has(id), Is.True, "Ссылка обучения ведёт на несуществующую статью: " + id);
        }

        string[] expectedIds =
        {
            CodexIds.StatusQi,
            CodexIds.StatusComprehension,
            CodexIds.StatusDaoPoints,
            CodexIds.StatusMeditation,
            CodexIds.StatusQiSurge,
            CodexIds.StatusBreakthrough,
            CodexIds.StationAlchemy,
            CodexIds.StationAltar,
            CodexIds.SeedOverview,
            CodexIds.OmenOverview,
            CodexIds.StatusSpiritualStones,
            CodexIds.StatusDaySeal,
            CodexIds.StatusStreak,
            CodexIds.TechniqueOverview,
            CodexIds.StatusRealm,
            CodexIds.DaoOverview
        };
        for (int i = 0; i < expectedIds.Length; i++)
            Assert.That(allIds, Does.Contain(expectedIds[i]), "В туториале нет ссылки на " + expectedIds[i]);

        Assert.That(allVisibleText, Does.Contain("Срыв Ци"));
        Assert.That(allVisibleText, Does.Contain("Семена Дао"));
        Assert.That(allVisibleText, Does.Contain("Ци"));
        Assert.That(allVisibleText, Does.Contain("Прозрение"));
    }

    [Test]
    public void UiTargetIds_ForItemsRetentionRecipesAndBooks_ResolveInDatabase()
    {
        CodexDatabase database = LoadDatabase();

        ItemCatalog catalog = Resources.Load<ItemCatalog>(ItemCatalog.ResourcesPath);
        Assert.That(catalog, Is.Not.Null);
        for (int i = 0; i < catalog.Items.Count; i++)
        {
            ItemData item = catalog.Items[i];
            Assert.That(database.Has(CodexIds.Item(item.itemId)), Is.True, "Нет статьи предмета " + item.itemId);
        }

        RetentionConfig retention = Resources.Load<RetentionConfig>(RetentionConfig.ResourcesPath);
        Assert.That(retention, Is.Not.Null);
        for (int i = 0; i < retention.Tasks.Count; i++)
            Assert.That(database.Has(CodexIds.Trial(retention.Tasks[i].id)), Is.True, "Нет статьи испытания " + retention.Tasks[i].id);
        for (int i = 0; i < retention.ShopEntries.Count; i++)
            Assert.That(database.Has(CodexIds.Shop(retention.ShopEntries[i].id)), Is.True, "Нет статьи товара " + retention.ShopEntries[i].id);
        for (int i = 0; i < RetentionOmens.All.Length; i++)
            Assert.That(database.Has(CodexIds.Omen(RetentionOmens.All[i].Id)), Is.True, "Нет статьи знамения " + RetentionOmens.All[i].Id);
        for (int i = 0; i < 3; i++)
            Assert.That(database.Has(CodexIds.WeeklyTrial(i)), Is.True, "Нет статьи недельного испытания " + i);

        CultivationConfig cultivation = CultivationConfig.Load();
        for (int i = 0; i < cultivation.AlchemyRecipes.Count; i++)
        {
            AlchemyRecipe recipe = cultivation.AlchemyRecipes[i];
            Assert.That(database.Has(CodexIds.Recipe(recipe.RecipeId)), Is.True, "Нет статьи рецепта " + recipe.RecipeId);
        }

        BookCatalog books = BookCatalog.Load();
        for (int i = 0; i < books.Entries.Count; i++)
        {
            BookDefinition book = books.Entries[i].book;
            Assert.That(database.Has(CodexIds.Book(book.BookId)), Is.True, "Нет статьи книги " + book.BookId);
        }
    }

    [Test]
    public void RetentionPanelLinkHelpers_ProduceValidCodexLinks()
    {
        CodexDatabase database = LoadDatabase();
        ItemCatalog catalog = Resources.Load<ItemCatalog>(ItemCatalog.ResourcesPath);
        Assert.That(catalog, Is.Not.Null);

        RetentionConfig config = RetentionConfig.CreateDefault();
        config.ResolveMissingItems(catalog);
        try
        {
            RetentionState state = RetentionState.CreateNew(config, 4242, "2026-01-10");

            string omenTitle = RetentionPanelUI.FormatOmenLinkTitle(state);
            Assert.That(omenTitle, Does.Contain("<link=\"codex:omen."));
            Assert.That(omenTitle, Does.Contain(state.Omen.Name));

            RetentionTaskRowModel[] tasks = RetentionPanelModel.BuildTaskRows(state);
            string taskTitle = RetentionPanelUI.FormatTaskLinkTitle(tasks[0]);
            Assert.That(taskTitle, Does.Contain("<link=\"codex:" + CodexIds.Trial("meditate_60") + "\">"));
            Assert.That(taskTitle, Does.Contain(tasks[0].Title));

            RetentionShopRowModel[] shop = RetentionPanelModel.BuildShopRows(state, null);
            for (int i = 0; i < shop.Length; i++)
            {
                string shopTitle = RetentionPanelUI.FormatShopLinkTitle(shop[i]);
                Assert.That(shopTitle, Does.Contain("<link=\"codex:shop." + shop[i].Id + "\">"),
                    "Товар лавки должен быть ссылкой Codex: " + shop[i].Id);
                if (!string.IsNullOrEmpty(shop[i].QuantityText))
                    Assert.That(shopTitle, Does.EndWith(shop[i].QuantityText));
            }

            RetentionWeeklyRowModel[] weekly = RetentionPanelModel.BuildWeeklyRows(state);
            for (int i = 0; i < weekly.Length; i++)
            {
                string weeklyTitle = RetentionPanelUI.FormatWeeklyLinkTitle(weekly[i]);
                Assert.That(weeklyTitle, Does.Contain("<link=\"codex:" + CodexIds.WeeklyTrial(i) + "\">"));
            }

            Assert.That(RetentionPanelUI.FormatStreakLinkLine(state),
                Does.Contain("<link=\"codex:" + CodexIds.StatusStreak + "\">"));
            Assert.That(RetentionPanelUI.FormatStonesLinkLine(state),
                Does.Contain("<link=\"codex:" + CodexIds.StatusSpiritualStones + "\">"));
            Assert.That(RetentionPanelUI.FormatRerollReasonLink(state),
                Does.Contain("<link=\"codex:" + CodexIds.OmenOverview + "\">"));

            HashSet<string> ids = ExtractLinkIds(taskTitle + omenTitle + RetentionPanelUI.FormatStonesLinkLine(state));
            foreach (string id in ids)
                Assert.That(database.Has(id), Is.True, "Ссылка Знамений ведёт в пустоту: " + id);
        }
        finally
        {
            Object.DestroyImmediate(config);
        }
    }

    [Test]
    public void DaoTreeAndCultivationLinks_DecorateHeaderHintsAndSeeds()
    {
        CodexDatabase database = LoadDatabase();

        string closedHeader = DaoTreeUI.DecorateTreeHeader(
            "Путь Огня · Путь закрыт. Открыть: Семя Дао Огня (Лавка Знамений, 60 камней; использовать в инвентаре)",
            "Путь Огня", DaoType.Fire);
        Assert.That(closedHeader, Does.Contain("<link=\"codex:dao.fire\">"));
        Assert.That(closedHeader, Does.Contain("<link=\"codex:seed.fire\">"));
        Assert.That(closedHeader, Does.Contain("Семя Дао Огня"));

        string openHeader = DaoTreeUI.DecorateTreeHeader(
            "Путь Меча · узлов: 3 · свободно очков: 10 · Медитация (B) даёт +2 очка/с активному пути, у Алтаря ×2",
            "Путь Меча", DaoType.Sword);
        Assert.That(openHeader, Does.Contain("<link=\"codex:dao.sword\">"));
        Assert.That(openHeader, Does.Contain("<link=\"codex:" + CodexIds.StatusDaoPoints + "\">"));
        Assert.That(openHeader, Does.Contain("<link=\"codex:" + CodexIds.StatusMeditation + "\">"));
        Assert.That(openHeader, Does.Contain("<link=\"codex:" + CodexIds.StationAltar + "\">"));

        string treeHint = DaoTreeUI.DecorateTreeHint(DaoProgressionModel.GetSeedUnlockHint(DaoType.Body), DaoType.Body);
        Assert.That(treeHint, Does.Contain("<link=\"codex:seed.body\">"));
        Assert.That(treeHint, Does.Contain("Семя Дао Тела"));

        string cultivationHint = CultivationUI.DecorateSeedHint(
            DaoProgressionModel.GetSeedUnlockHint(DaoType.Thunder), DaoType.Thunder);
        Assert.That(cultivationHint, Does.Contain("<link=\"codex:seed.thunder\">"));

        foreach (string id in ExtractLinkIds(closedHeader + openHeader + treeHint + cultivationHint))
            Assert.That(database.Has(id), Is.True, "Ссылка дерева/культивации ведёт в пустоту: " + id);
    }

    [Test]
    public void InventoryTooltipText_UsesItemCodexLinks_AndExplainsEffects()
    {
        CodexDatabase database = LoadDatabase();
        ItemCatalog catalog = Resources.Load<ItemCatalog>(ItemCatalog.ResourcesPath);
        Assert.That(catalog, Is.Not.Null);

        ItemData seed = catalog.FindById("seed_fire");
        Assert.That(seed, Is.Not.Null);
        string seedName = InventoryTooltipUI.FormatName(seed);
        Assert.That(seedName, Does.Not.Contain("<link"), "Тултип не должен выглядеть ссылкой без hover/клика (C6-14).");
        Assert.That(seedName, Does.Not.Contain("codex:"));
        Assert.That(seedName, Does.Contain("Семя Дао Огня"));
        Assert.That(InventoryTooltipUI.FormatPriceLine(seed), Does.Contain("?"));
        Assert.That(InventoryTooltipUI.FormatPriceLine(seed), Does.Contain("статья"));
        string seedDescription = InventoryTooltipUI.FormatDescription(seed);
        Assert.That(seedDescription.ToLowerInvariant(), Does.Contain("инвентар"));
        Assert.That(seedDescription, Does.Contain("навсегда"));
        Assert.That(database.Has(CodexIds.Item(seed.itemId)), Is.True);

        ItemData scroll = catalog.FindById("scroll_sword_1");
        Assert.That(scroll, Is.Not.Null);
        string scrollDescription = InventoryTooltipUI.FormatDescription(scroll);
        Assert.That(scrollDescription, Does.Contain("Удар клинка"));

        ItemData pill = catalog.FindById("pill.healing.normal");
        Assert.That(pill, Is.Not.Null);
        string pillDescription = InventoryTooltipUI.FormatDescription(pill);
        Assert.That(pillDescription, Does.Contain("HP"));
    }

    [Test]
    public void AlchemyPanelLinks_TitleUsesRecipeId_AndArticleListsIngredientsAndOutput()
    {
        CodexDatabase database = LoadDatabase();
        CultivationConfig config = CultivationConfig.Load();
        Assert.That(config, Is.Not.Null);
        Assert.That(config.AlchemyRecipes, Is.Not.Null.And.Count.GreaterThan(0));

        AlchemyRecipe recipe = config.AlchemyRecipes[0];
        Assert.That(recipe, Is.Not.Null);
        string title = AlchemyPanelUI.FormatRecipeLinkTitle(recipe);
        string recipeId = CodexIds.Recipe(recipe.RecipeId);
        Assert.That(title, Does.Contain("<link=\"codex:" + recipeId + "\">"));
        Assert.That(title, Does.Contain(recipe.DisplayName));

        CodexEntry entry = database.Find(recipeId);
        Assert.That(entry, Is.Not.Null);
        if (recipe.Output != null)
            Assert.That(entry.Body, Does.Contain("<link=\"codex:" + CodexIds.Item(recipe.Output.itemId) + "\">"));
        Assert.That(entry.Body, Does.Contain("Ингредиенты"));
        Assert.That(entry.Body, Does.Contain("шанс"));
    }

    [Test]
    public void CodexHoverTargetAndLinkBinder_SafeWithoutScene()
    {
        Assert.That(CodexLinkBinder.ResolveLinkId("codex:seed.fire"), Is.EqualTo("seed.fire"));
        var host = new GameObject("CodexIntegrationHost");
        try
        {
            CodexHoverTarget hover = CodexHoverTarget.Attach(host, "codex:item.seed_fire");
            Assert.That(hover, Is.Not.Null);
            Assert.That(hover.CodexId, Is.EqualTo("item.seed_fire"));
            Assert.DoesNotThrow(() => hover.OnPointerExit(null));
            Assert.That(hover.IsHovered, Is.False);

            Assert.DoesNotThrow(() =>
            {
                CodexTooltipUI.Hide();
                CodexPanelUI.CloseIfOpen();
            });
        }
        finally
        {
            Object.DestroyImmediate(host);
        }
    }
}
