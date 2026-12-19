using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

/// <summary>
/// Собирает базу Codex из реальных игровых данных: ItemCatalog, CultivationConfig
/// (пути Дао и техники), RetentionConfig, AlchemyRecipe, BookCatalog, плюс
/// ручные статьи для станций, статусов, врагов и обзорных тем.
/// </summary>
public static class CodexDatabaseBuilder
{
    private const string PathsResourcesPath = "Cultivation/CultivationConfig";
    private const string RecipesResourcesFolder = "Cultivation/Alchemy";

    private static readonly Dictionary<string, string> LegacyItemNames =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "mat_core_beast", "Ядро зверя" },
            { "mat_essence_golden", "Золотая эссенция" },
            { "mat_herb_mortal", "Трава смертного" },
            { "mat_herb_spirit", "Духовная трава" },
            { "mat_ore_jade", "Нефритиновая руда" },
            { "pill_insight", "Пилюля озарения" },
            { "pill_qi", "Пилюля Ци" }
        };

    private sealed class BuildContext
    {
        public CultivationConfig Config;
        public RetentionConfig Retention;
        public AlchemyConfig Alchemy;
        public List<DaoPath> Paths = new List<DaoPath>();
        public List<TechniqueData> Techniques = new List<TechniqueData>();
        public List<AlchemyRecipe> Recipes = new List<AlchemyRecipe>();
        public ItemCatalog Catalog;
    }

    /// <summary>Собирает базу из ресурсов проекта (без исключений при отсутствии ассетов).</summary>
    public static List<CodexEntry> BuildAll()
    {
        ItemCatalog catalog = ItemCatalog.Load();
        CultivationConfig config = LoadConfigSafe();
        RetentionConfig retention = LoadRetentionSafe(catalog);
        BookCatalog books = BookCatalog.Load();
        return BuildAll(catalog, config, retention, books);
    }

    /// <summary>Собирает базу из переданных источников. Null-источники безопасно пропускаются.</summary>
    public static List<CodexEntry> BuildAll(ItemCatalog itemCatalog, CultivationConfig config,
        RetentionConfig retention, BookCatalog bookCatalog)
    {
        if (config == null) config = LoadConfigSafe();
        if (retention == null) retention = LoadRetentionSafe(itemCatalog);
        retention.ResolveMissingItems(itemCatalog);

        var context = new BuildContext
        {
            Catalog = itemCatalog,
            Config = config,
            Retention = retention,
            Alchemy = config != null ? config.AlchemyConfig : null
        };

        CollectPathsAndTechniques(context, config);
        CollectRecipes(context, config);

        var entries = new List<CodexEntry>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (itemCatalog != null && itemCatalog.Items != null)
        {
            for (int i = 0; i < itemCatalog.Items.Count; i++)
                AddUnique(entries, seen, BuildItemEntry(itemCatalog.Items[i], context));
        }

        BuildSeedAliasEntries(entries, seen, itemCatalog, context);
        BuildTechniqueEntries(entries, seen, context);
        BuildDaoEntries(entries, seen, context);
        BuildRetentionEntries(entries, seen, context);
        BuildRecipeEntries(entries, seen, context);
        BuildBookEntries(entries, seen, bookCatalog);
        BuildManualEntries(entries, seen, context);

        return entries;
    }

    /// <summary>Человекочитаемое описание эффекта предмета (без rich-text ссылок).</summary>
    public static string DescribeItemEffects(ItemData item)
    {
        if (item == null) return string.Empty;

        if (item.useKind == ItemUseKind.DaoSeed)
        {
            string pathName = DaoTypeInfo.GetDisplayName(item.unlocksDao);
            return "Открывает путь Дао «" + pathName + "» навсегда. " +
                   "Используйте в инвентаре, чтобы открыть путь Дао навсегда.";
        }

        if (item.useKind == ItemUseKind.Scroll || item.technique != null)
        {
            string techniqueName = item.technique != null ? item.technique.DisplayName : "технику";
            return "Свиток техники: учит технике «" + techniqueName + "». " +
                   "Используйте в инвентаре, чтобы изучить технику.";
        }

        if (item.IsBook)
            return "Книга: откройте из инвентаря, чтобы прочитать.";

        if (item.useKind == ItemUseKind.BreakthroughMaterial)
            return "Материал прорыва: используется системой культивации при прорыве реалма.";

        var parts = new List<string>();
        if (item.healAmount > 0) parts.Add("лечит " + item.healAmount + " HP");
        if (item.qiRestore > 0) parts.Add("восстанавливает " + item.qiRestore + " Ци");
        if (item.experienceQiGain > 0) parts.Add("даёт " + item.experienceQiGain + " опыта Ци");
        if (item.comprehensionGain > 0) parts.Add("даёт " + item.comprehensionGain + " Прозрения");

        if (parts.Count > 0)
            return "При применении в инвентаре: " + string.Join(", ", parts) + ".";

        if (item.useKind == ItemUseKind.Potion)
            return "Зелье: применяется из инвентаря.";

        return string.Empty;
    }

    /// <summary>Отображаемое имя предмета с русским фолбэком для старых англоязычных ассетов.</summary>
    public static string GetItemDisplayName(ItemData item)
    {
        if (item == null) return string.Empty;
        string name = item.DisplayName ?? string.Empty;
        if (LegacyItemNames.TryGetValue(item.itemId ?? string.Empty, out string localized) &&
            !ContainsCyrillic(name))
        {
            return localized;
        }
        return name;
    }

    public static string DescribePassiveEffect(PassiveEffectKind kind, float value)
    {
        int percent = Mathf.RoundToInt(Mathf.Abs(value) * 100f);
        switch (kind)
        {
            case PassiveEffectKind.MaxHealthPercent: return "+" + percent + "% к максимуму HP";
            case PassiveEffectKind.QiRegenPercent: return "+" + percent + "% к регенерации Ци";
            case PassiveEffectKind.MaxQiPercent: return "+" + percent + "% к максимуму Ци";
            case PassiveEffectKind.SpellPowerPercent: return "+" + percent + "% к силе техник";
            case PassiveEffectKind.MeleeDamagePercent: return "+" + percent + "% к урону оружием и кулаками";
            case PassiveEffectKind.DamageReductionPercent: return "−" + percent + "% получаемого урона";
            case PassiveEffectKind.ComprehensionGainPercent: return "+" + percent + "% к получению Прозрения";
            case PassiveEffectKind.AlchemySuccessPercent: return "+" + percent + "% к успеху алхимии";
            default: return percent + "%";
        }
    }

    private static void CollectPathsAndTechniques(BuildContext context, CultivationConfig config)
    {
        if (context.Paths == null) context.Paths = new List<DaoPath>();
        if (config != null && config.DaoPaths != null)
        {
            for (int i = 0; i < config.DaoPaths.Count; i++)
            {
                if (config.DaoPaths[i] != null) context.Paths.Add(config.DaoPaths[i]);
            }
        }

        if (context.Paths.Count == 0)
            context.Paths = CultivationDefaults.CreateDaoPaths();

        var seenTechniques = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int p = 0; p < context.Paths.Count; p++)
        {
            DaoPath path = context.Paths[p];
            if (path == null || path.Techniques == null) continue;
            for (int t = 0; t < path.Techniques.Count; t++)
            {
                TechniqueData technique = path.Techniques[t];
                if (technique == null || string.IsNullOrWhiteSpace(technique.TechniqueId)) continue;
                if (!seenTechniques.Add(technique.TechniqueId)) continue;
                context.Techniques.Add(technique);
            }
        }

        if (context.Techniques.Count == 0)
        {
            for (int i = 0; i < CultivationDefaults.Techniques.Length; i++)
            {
                TechniqueData created = CultivationDefaults.CreateTechnique(CultivationDefaults.Techniques[i]);
                if (created != null) context.Techniques.Add(created);
            }
        }
    }

    private static void CollectRecipes(BuildContext context, CultivationConfig config)
    {
        if (config != null && config.AlchemyRecipes != null)
        {
            for (int i = 0; i < config.AlchemyRecipes.Count; i++)
            {
                if (config.AlchemyRecipes[i] != null) context.Recipes.Add(config.AlchemyRecipes[i]);
            }
        }

        if (context.Recipes.Count > 0) return;

        AlchemyRecipe[] loaded = Resources.LoadAll<AlchemyRecipe>(RecipesResourcesFolder);
        if (loaded == null) return;
        for (int i = 0; i < loaded.Length; i++)
        {
            if (loaded[i] != null) context.Recipes.Add(loaded[i]);
        }
    }

    private static CodexEntry BuildItemEntry(ItemData item, BuildContext context)
    {
        if (item == null || string.IsNullOrWhiteSpace(item.itemId)) return null;

        string id = CodexIds.Item(item.itemId);
        string title = GetItemDisplayName(item);
        string description = CleanText(item.description);
        bool seed = item.useKind == ItemUseKind.DaoSeed ||
                    (!string.IsNullOrEmpty(item.itemId) &&
                     item.itemId.StartsWith("seed", StringComparison.OrdinalIgnoreCase));

        CodexCategory category;
        if (seed) category = CodexCategory.Seeds;
        else if (item.IsBook) category = CodexCategory.Books;
        else if (item.type == ItemType.Misc) category = CodexCategory.Resources;
        else category = CodexCategory.Items;

        string effects = DescribeItemEffects(item);
        string summary = MakeSummary(description, BuildFallbackItemSummary(item, effects));

        var builder = new StringBuilder();
        if (!string.IsNullOrEmpty(description)) builder.AppendLine(description).AppendLine();
        builder.AppendLine("Тип: " + ItemTypeInfo.GetDisplayName(item.type) +
                           (item.useKind != ItemUseKind.None
                               ? " · " + ItemUseKindInfo.GetDisplayName(item.useKind)
                               : string.Empty) + ".");
        if (!string.IsNullOrEmpty(effects)) builder.AppendLine(effects);

        if (item.useKind == ItemUseKind.Scroll && item.technique != null)
        {
            builder.AppendLine("Техника: " +
                               CodexRichText.Link(CodexIds.Technique(item.technique.TechniqueId),
                                   item.technique.DisplayName) + ".");
        }

        if (seed)
        {
            builder.AppendLine("Путь: " +
                               CodexRichText.Link(CodexIds.Dao(item.unlocksDao),
                                   DaoTypeInfo.GetDisplayName(item.unlocksDao)) + ".");
            builder.AppendLine("Семя открывает путь навсегда; после покупки используйте его в инвентаре.");
        }

        if (item.IsEquipment)
        {
            builder.AppendLine("Слот экипировки: " +
                               EquipmentSlotInfo.GetDisplayName(item.EquipmentSlot) + ".");
        }

        builder.AppendLine(item.stackable
            ? "Стакается: до " + item.MaxStack + " шт. в одном слоте."
            : "Не стакается: 1 шт. в слоте.");
        if (item.sellPrice > 0)
            builder.AppendLine("Цена продажи: " + item.sellPrice + ".");
        if (item.breakthroughTags != null && item.breakthroughTags.Count > 0)
            builder.AppendLine("Теги материалов прорыва: " + string.Join(", ", item.breakthroughTags) + ".");

        var entry = CodexEntry.Create(id, title, category, summary, builder.ToString().Trim());
        entry.icon = item.icon;
        if (item.useKind == ItemUseKind.Scroll && item.technique != null)
            entry.AddRelated(CodexIds.Technique(item.technique.TechniqueId));
        if (seed)
        {
            entry.AddRelated(CodexIds.Dao(item.unlocksDao));
            string seedAlias = CodexIds.Seed(item.unlocksDao);
            if (!string.Equals(seedAlias, CodexIds.SeedOverview, StringComparison.OrdinalIgnoreCase))
                entry.AddRelated(seedAlias);
        }
        return entry;
    }

    private static string BuildFallbackItemSummary(ItemData item, string effects)
    {
        if (!string.IsNullOrEmpty(effects)) return effects;
        string type = ItemTypeInfo.GetDisplayName(item.type);
        string kind = ItemUseKindInfo.GetDisplayName(item.useKind);
        return string.IsNullOrEmpty(kind) ? type + "." : type + " · " + kind + ".";
    }

    private static void BuildSeedAliasEntries(List<CodexEntry> entries, HashSet<string> seen,
        ItemCatalog catalog, BuildContext context)
    {
        if (catalog == null) return;
        DaoType[] seedDaos = { DaoType.Fire, DaoType.Body, DaoType.Thunder };
        for (int i = 0; i < seedDaos.Length; i++)
        {
            DaoType type = seedDaos[i];
            string itemId = CodexIds.SeedItemId(type);
            ItemData item = catalog.FindById(itemId);
            if (item == null) continue;

            string aliasId = CodexIds.Seed(type);
            string title = GetItemDisplayName(item);
            string priceText = "60";
            string limitText = "1 раз за сохранение";
            if (context.Retention != null && context.Retention.ShopEntries != null)
            {
                for (int s = 0; s < context.Retention.ShopEntries.Count; s++)
                {
                    RetentionShopEntryConfig shop = context.Retention.ShopEntries[s];
                    if (shop == null) continue;
                    if (shop.ResolvedItemId == itemId || shop.item == item)
                    {
                        priceText = shop.Price.ToString();
                        limitText = DescribeLimitKind(shop.LimitKind, shop.Limit);
                        break;
                    }
                }
            }

            var builder = new StringBuilder();
            string description = CleanText(item.description);
            if (!string.IsNullOrEmpty(description)) builder.AppendLine(description).AppendLine();
            builder.AppendLine("Используйте в инвентаре, чтобы открыть путь Дао навсегда.");
            builder.AppendLine("Открывает путь: " +
                               CodexRichText.Link(CodexIds.Dao(type), DaoTypeInfo.GetDisplayName(type)) + ".");
            builder.AppendLine("Источник: «Лавка Скитальца Дао» в «Знамениях Небес» — " +
                               priceText + " духовных камней (" + limitText + ").");
            builder.AppendLine("Предмет: " +
                               CodexRichText.Link(CodexIds.Item(itemId), title) + ".");

            var entry = CodexEntry.Create(aliasId, title, CodexCategory.Seeds,
                MakeSummary(description, "Семя Дао: открывает путь «" + DaoTypeInfo.GetDisplayName(type) + "» навсегда."),
                builder.ToString().Trim(), CodexIds.Dao(type), CodexIds.Item(itemId),
                CodexIds.OmenOverview, CodexIds.StatusSpiritualStones);
            entry.icon = item.icon;
            AddUnique(entries, seen, entry);
        }
    }

    private static void BuildTechniqueEntries(List<CodexEntry> entries, HashSet<string> seen, BuildContext context)
    {
        for (int i = 0; i < context.Techniques.Count; i++)
        {
            TechniqueData technique = context.Techniques[i];
            if (technique == null || string.IsNullOrWhiteSpace(technique.TechniqueId)) continue;

            string id = CodexIds.Technique(technique.TechniqueId);
            string description = CleanText(technique.Description);
            bool experimental = DaoProgressionModel.IsExperimentalTechnique(technique);
            string summary = MakeSummary(description,
                (experimental ? "Экспериментальный эффект. " : string.Empty) +
                technique.GetKindName() + " · " + DaoTypeInfo.GetDisplayName(technique.DaoType) +
                " · Ци " + technique.QiCost + " · КД " + technique.Cooldown.ToString("0.#") + " с");

            var builder = new StringBuilder();
            if (!string.IsNullOrEmpty(description)) builder.AppendLine(description).AppendLine();
            if (experimental)
                builder.AppendLine("Экспериментальный эффект: скрыт за кнопкой «Эксперимент» в списке техник и дереве Дао.");

            builder.AppendLine("Тип: " + technique.GetKindName() + " · ранг " + technique.Rank + ".");
            builder.AppendLine("Путь: " +
                               CodexRichText.Link(CodexIds.Dao(technique.DaoType),
                                   DaoTypeInfo.GetDisplayName(technique.DaoType)) + ".");
            builder.AppendLine("Требования: уровень Дао " + technique.RequiredDaoLevel +
                               ", реалм " + (technique.RequiredRealmIndex + 1) + ".");
            builder.AppendLine("Изучение: " +
                               (technique.Starter
                                   ? "стартовая техника, бесплатно."
                                   : technique.UnlockCost + " очков Дао в «Скиллах» или «Древе Дао»."));

            string[] prerequisites = technique.PrerequisiteIds;
            if (prerequisites != null && prerequisites.Length > 0)
            {
                var links = new List<string>();
                for (int p = 0; p < prerequisites.Length; p++)
                {
                    string prerequisiteId = prerequisites[p];
                    if (string.IsNullOrWhiteSpace(prerequisiteId)) continue;
                    TechniqueData prerequisite = FindTechnique(context, prerequisiteId);
                    string prerequisiteTitle = prerequisite != null ? prerequisite.DisplayName : prerequisiteId;
                    links.Add(CodexRichText.Link(CodexIds.Technique(prerequisiteId), prerequisiteTitle));
                }
                if (links.Count > 0) builder.AppendLine("Предпосылки: " + string.Join(", ", links) + ".");
            }

            AppendTechniqueMechanics(builder, technique);
            builder.AppendLine("Использование: назначьте изученную технику в слот 4 или 5 и нажмите клавишу слота в бою.");

            var entry = CodexEntry.Create(id, technique.DisplayName, CodexCategory.Techniques, summary,
                builder.ToString().Trim());
            entry.icon = technique.Icon;
            entry.AddRelated(CodexIds.Dao(technique.DaoType));
            if (prerequisites != null)
            {
                for (int p = 0; p < prerequisites.Length; p++)
                {
                    if (!string.IsNullOrWhiteSpace(prerequisites[p]))
                        entry.AddRelated(CodexIds.Technique(prerequisites[p]));
                }
            }
            AddUnique(entries, seen, entry);
        }
    }

    private static void AppendTechniqueMechanics(StringBuilder builder, TechniqueData technique)
    {
        if (technique.Kind == TechniqueKind.Passive)
        {
            builder.AppendLine("Пассивный эффект: " +
                               DescribePassiveEffect(technique.PassiveEffect, technique.PassiveValue) + ".");
            builder.AppendLine("Пассив активен, пока открыт путь техники и выполнены требования по уровню Дао и реалму.");
            return;
        }

        if (technique.Kind == TechniqueKind.Block)
        {
            builder.AppendLine("Поглощает урон (ближний/дальний). Запас прочности щита: " + technique.Power + ".");
            builder.AppendLine("Стоимость: Ци " + technique.QiCost + " · КД " + technique.Cooldown.ToString("0.#") + " с.");
            return;
        }

        builder.AppendLine("Стоимость: Ци " + technique.QiCost + " · КД " + technique.Cooldown.ToString("0.#") + " с" +
                           (technique.Power > 0 ? " · сила " + technique.Power : string.Empty) + ".");
        builder.AppendLine("Доставка: " + DescribeDelivery(technique.Delivery) +
                           " · дальность " + technique.Range.ToString("0.#") + " м" +
                           " · радиус " + technique.Radius.ToString("0.#") + " м" +
                           (technique.Kind == TechniqueKind.Aura
                               ? " · длительность " + technique.Lifetime.ToString("0.#") + " с"
                               : string.Empty) + ".");
        if (technique.Kind == TechniqueKind.Aura && technique.QiRegenPerSecond > 0f)
            builder.AppendLine("Аура восстанавливает " + technique.QiRegenPerSecond.ToString("0.#") + " Ци в секунду.");
        if (technique.Delivery == DeliveryType.Beam && technique.BeamDamagePerQi > 0f)
            builder.AppendLine("Луч усиливается на " + Mathf.RoundToInt(technique.BeamDamagePerQi * 100f) + "% при полной шкале Ци.");
        if (technique.QiOnImpact > 0)
            builder.AppendLine("Возвращает " + technique.QiOnImpact + " Ци за каждое попадание зоны.");
    }

    private static void BuildDaoEntries(List<CodexEntry> entries, HashSet<string> seen, BuildContext context)
    {
        CultivationConfig config = context.Config;
        int pointsPerLevel = config != null ? Mathf.Max(1, config.PointsPerLevel) : 10;
        int startingPoints = config != null ? Mathf.Max(0, config.StartingDaoPoints) : 10;
        int daoPerTick = config != null ? Mathf.Max(0, config.MeditationDaoPointsPerTick) : 2;
        float tickInterval = config != null ? Mathf.Max(0.1f, config.MeditationTickInterval) : 1f;
        float daoPerSecond = daoPerTick / tickInterval;

        for (int i = 0; i < DaoTypeInfo.All.Length; i++)
        {
            DaoType type = DaoTypeInfo.All[i];
            DaoPath path = FindPath(context, type);
            string id = CodexIds.Dao(type);
            string title = path != null && !string.IsNullOrWhiteSpace(path.DisplayName)
                ? path.DisplayName
                : DaoTypeInfo.GetDisplayName(type);
            string pathDescription = path != null ? CleanText(path.Description) : string.Empty;
            string curated = DaoFlavour(type);
            string summary = curated;

            bool unlockedAtStart = IsStartingDao(config, type);
            string seedName = DaoProgressionModel.GetSeedName(type);
            string seedId = CodexIds.Seed(type);
            string seedItemId = CodexIds.SeedItemId(type);

            var builder = new StringBuilder();
            builder.AppendLine(curated).AppendLine();
            if (!string.IsNullOrEmpty(pathDescription) && !string.Equals(pathDescription, curated, StringComparison.Ordinal))
                builder.AppendLine(pathDescription).AppendLine();

            if (unlockedAtStart)
            {
                builder.AppendLine("Как открыть: путь открыт с начала игры (стартовый).");
            }
            else
            {
                builder.AppendLine("Как открыть: купите «" + seedName + "» в «Лавке Скитальца Дао» за 60 духовных камней " +
                                   "(вкладка «Лавка» в «Знамениях Небес») и используйте семя в инвентаре — путь откроется навсегда.");
                if (!string.IsNullOrEmpty(seedItemId))
                {
                    builder.AppendLine("Семя: " + CodexRichText.Link(seedId, seedName) + " · " +
                                       CodexRichText.Link(CodexIds.Item(seedItemId), "предмет в библиотеке") + ".");
                }
            }

            builder.AppendLine("Развитие: максимум уровня " + (path != null ? path.MaxLevel : 10) +
                               " · " + pointsPerLevel + " очков Дао за уровень.");
            builder.AppendLine("Очки Дао: медитация даёт +" + daoPerSecond.ToString("0.#") +
                               " очка в секунду активному пути (у Алтаря ×2)." +
                               (startingPoints > 0 ? " Новый игрок получает " + startingPoints + " стартовых очков." : string.Empty));
            builder.AppendLine("Активный путь: меняется у Алтаря (E); выбранный путь получает очки медитации и бонусы аур. " +
                               "Техники других открытых путей работают и без смены активного.");

            var techniqueLinks = new List<string>();
            if (path != null && path.Techniques != null)
            {
                for (int t = 0; t < path.Techniques.Count; t++)
                {
                    TechniqueData technique = path.Techniques[t];
                    if (technique == null || string.IsNullOrWhiteSpace(technique.TechniqueId)) continue;
                    if (DaoProgressionModel.IsExperimentalTechnique(technique)) continue;
                    techniqueLinks.Add(CodexRichText.Link(CodexIds.Technique(technique.TechniqueId), technique.DisplayName));
                }
            }
            if (techniqueLinks.Count > 0)
                builder.AppendLine("Техники пути: " + string.Join(", ", techniqueLinks) + ".");

            var entry = CodexEntry.Create(id, title, CodexCategory.Dao, summary, builder.ToString().Trim());
            if (path != null) entry.icon = path.Icon;
            if (!unlockedAtStart) entry.AddRelated(seedId);
            entry.AddRelated(CodexIds.StatusDaoPoints);
            if (path != null && path.Techniques != null)
            {
                for (int t = 0; t < path.Techniques.Count && entry.relatedIds.Count < 4; t++)
                {
                    TechniqueData technique = path.Techniques[t];
                    if (technique == null || DaoProgressionModel.IsExperimentalTechnique(technique)) continue;
                    entry.AddRelated(CodexIds.Technique(technique.TechniqueId));
                }
            }
            AddUnique(entries, seen, entry);
        }
    }

    private static string DaoFlavour(DaoType type)
    {
        switch (type)
        {
            case DaoType.Sword: return "Путь Меча — школа быстрых клинков, точных ударов и клинкового дождя. Стартовый путь.";
            case DaoType.Fist: return "Путь Кулака — школа ближнего боя, силы удара и железной кожи. Стартовый путь.";
            case DaoType.Body: return "Путь Тела — закалка плоти, живучесть и мощные ауры.";
            case DaoType.Fire: return "Путь Огня — дальние огненные техники и пламенные щиты.";
            case DaoType.Thunder: return "Путь Грома — громовые удары на дистанции и грозовые ауры.";
            default: return DaoTypeInfo.GetDisplayName(type);
        }
    }

    private static void BuildRetentionEntries(List<CodexEntry> entries, HashSet<string> seen, BuildContext context)
    {
        RetentionConfig config = context.Retention;
        int rerollCost = config != null ? config.RerollCost : 20;
        int totalDailyStones = config != null ? config.TotalDailyStones : 50;

        for (int i = 0; i < RetentionOmens.All.Length; i++)
        {
            RetentionOmenDefinition omen = RetentionOmens.All[i];
            string id = CodexIds.Omen(omen.Id);
            string rerollLine = omen.Id == RetentionOmens.Grand
                ? "Великое Знамение Небес выпадает каждое воскресенье и не перековывается — все четыре бонуса действуют сразу."
                : "Перековать знамение можно 1 раз в день за " + rerollCost +
                  " духовных камней (вкладка «Сегодня» → «Перековать знамение»).";
            string body = omen.Description +
                          "\n\nЭффект: " + omen.EffectText +
                          "\n\nЗнамение дня определяется по дате и seed и действует до полуночи." +
                          "\n" + rerollLine;
            var entry = CodexEntry.Create(id, omen.Name, CodexCategory.Omens, omen.EffectText, body,
                CodexIds.OmenOverview, CodexIds.StatusStreak, CodexIds.StatusSpiritualStones);
            AddUnique(entries, seen, entry);
        }

        if (config != null && config.Tasks != null)
        {
            for (int i = 0; i < config.Tasks.Count; i++)
            {
                RetentionTaskConfig task = config.Tasks[i];
                if (task == null || string.IsNullOrWhiteSpace(task.id)) continue;

                string title = RetentionDailyTasks.GetTitle(task.id);
                string action = DescribeDailyTask(task.id, task.target);
                string summary = "Ежедневное испытание Знамения: " + action;
                var body = new StringBuilder();
                body.AppendLine("Цель: " + action);
                body.AppendLine("Награда: +" + task.reward + " духовных камней.");
                body.AppendLine("Испытание обновляется каждый день (4 из 6 по ротации). После выполнения всех 4 активных испытаний открывается «Печать дня» — она дополняет награды дня до " +
                                totalDailyStones + " камней.");
                body.AppendLine("Испытания входят в «Знамения Небес» — вкладка «Сегодня».");

                var entry = CodexEntry.Create(CodexIds.Trial(task.id), title, CodexCategory.Trials,
                    MakeSummary(summary, "Ежедневное испытание Знамения."), body.ToString().Trim(),
                    CodexIds.OmenOverview, CodexIds.StatusDaySeal, CodexIds.StatusSpiritualStones);
                AddUnique(entries, seen, entry);
            }
        }

        BuildWeeklyTrialEntries(entries, seen, config);

        if (config != null && config.ShopEntries != null)
        {
            for (int i = 0; i < config.ShopEntries.Count; i++)
            {
                RetentionShopEntryConfig shop = config.ShopEntries[i];
                if (shop == null || string.IsNullOrWhiteSpace(shop.id)) continue;

                ItemData item = shop.item;
                string itemId = shop.ResolvedItemId;
                string title = item != null ? GetItemDisplayName(item) : shop.DisplayName;
                string summary = "Лавка Скитальца Дао: " + shop.Price + " духовных камней, " +
                                 DescribeLimitKind(shop.LimitKind, shop.Limit) + ".";
                var body = new StringBuilder();
                body.AppendLine("Товар «Лавки Скитальца Дао» (вкладка «Лавка» в «Знамениях Небес»).");
                body.AppendLine("Цена: " + shop.Price + " духовных камней за " + shop.Quantity + " шт.");
                body.AppendLine("Лимит: " + DescribeLimitKind(shop.LimitKind, shop.Limit) + ".");
                if (!string.IsNullOrEmpty(itemId))
                    body.AppendLine("Предмет: " + CodexRichText.Link(CodexIds.Item(itemId), title) + ".");
                if (item != null)
                {
                    string effects = DescribeItemEffects(item);
                    if (!string.IsNullOrEmpty(effects)) body.AppendLine(effects);
                }
                if (RetentionPanelModel.IsSeedEntry(shop))
                {
                    string hint = RetentionPanelModel.SeedUsageHint;
                    body.AppendLine("Семя Дао: " + hint + ".");
                    DaoType seedDao = ResolveSeedDao(shop, item);
                    if (seedDao == DaoType.Fire || seedDao == DaoType.Body || seedDao == DaoType.Thunder)
                    {
                        body.AppendLine("Путь: " + CodexRichText.Link(CodexIds.Dao(seedDao),
                            DaoTypeInfo.GetDisplayName(seedDao)) + " · " +
                            CodexRichText.Link(CodexIds.Seed(seedDao), "статья о семени") + ".");
                    }
                }
                body.AppendLine("Духовные камни дают испытания Знамения, Печать дня, серия дней и недельные Испытания Луны.");

                var entry = CodexEntry.Create(CodexIds.Shop(shop.id), title, CodexCategory.Omens, summary,
                    body.ToString().Trim());
                if (!string.IsNullOrEmpty(itemId)) entry.AddRelated(CodexIds.Item(itemId));
                entry.AddRelated(CodexIds.OmenOverview);
                entry.AddRelated(CodexIds.StatusSpiritualStones);
                if (RetentionPanelModel.IsSeedEntry(shop))
                {
                    DaoType seedDao = ResolveSeedDao(shop, item);
                    if (seedDao == DaoType.Fire || seedDao == DaoType.Body || seedDao == DaoType.Thunder)
                        entry.AddRelated(CodexIds.Seed(seedDao));
                }
                if (item != null) entry.icon = item.icon;
                AddUnique(entries, seen, entry);
            }
        }
    }

    private static void BuildWeeklyTrialEntries(List<CodexEntry> entries, HashSet<string> seen,
        RetentionConfig config)
    {
        const int count = 3;
        for (int i = 0; i < count; i++)
        {
            int target = config != null ? config.GetWeeklyTarget(i) : (i == 0 ? 600 : i == 1 ? 40 : 3);
            int reward = config != null ? config.GetWeeklyReward(i) : (i == 0 ? 25 : i == 1 ? 25 : 30);
            string title = RetentionPanelModel.GetWeeklyTitle(i);
            string action;
            switch (i)
            {
                case 0: action = "Медитируйте " + target + " секунд за неделю."; break;
                case 1: action = "Примените техники " + target + " раз за неделю."; break;
                default: action = "Сварите " + target + " пилюли за неделю."; break;
            }

            var body = new StringBuilder();
            body.AppendLine("Цель недели: " + action);
            body.AppendLine("Награда: +" + reward + " духовных камней.");
            body.AppendLine("Недельные «Испытания Луны» сбрасываются в понедельник в 00:00.");
            body.AppendLine("Входят в «Знамения Небес» — вкладка «Путь».");

            var entry = CodexEntry.Create(CodexIds.WeeklyTrial(i), title, CodexCategory.Trials,
                MakeSummary("Недельное испытание: " + action, action), body.ToString().Trim(),
                CodexIds.OmenOverview, CodexIds.StatusSpiritualStones);
            AddUnique(entries, seen, entry);
        }
    }

    private static void BuildRecipeEntries(List<CodexEntry> entries, HashSet<string> seen, BuildContext context)
    {
        for (int i = 0; i < context.Recipes.Count; i++)
        {
            AlchemyRecipe recipe = context.Recipes[i];
            if (recipe == null) continue;
            string recipeId = string.IsNullOrWhiteSpace(recipe.RecipeId) ? recipe.name : recipe.RecipeId;
            string id = CodexIds.Recipe(recipeId);
            string description = CleanText(recipe.Description);
            string outputName = recipe.Output != null ? GetItemDisplayName(recipe.Output) : string.Empty;
            string summary = MakeSummary(description, "Рецепт алхимии: " + (string.IsNullOrEmpty(outputName) ? recipe.DisplayName : outputName) + ".");

            var body = new StringBuilder();
            if (!string.IsNullOrEmpty(description)) body.AppendLine(description).AppendLine();
            body.AppendLine("Ингредиенты:");
            IReadOnlyList<AlchemyIngredient> ingredients = recipe.Ingredients;
            if (ingredients != null)
            {
                for (int k = 0; k < ingredients.Count; k++)
                {
                    AlchemyIngredient ingredient = ingredients[k];
                    if (ingredient == null || ingredient.Item == null) continue;
                    body.AppendLine("  • " +
                                    CodexRichText.Link(CodexIds.Item(ingredient.Item.itemId),
                                        GetItemDisplayName(ingredient.Item)) +
                                    " ×" + ingredient.Count);
                }
            }

            if (recipe.Output != null)
            {
                body.AppendLine("Результат: " +
                                CodexRichText.Link(CodexIds.Item(recipe.Output.itemId), outputName) +
                                (recipe.OutputCount > 1 ? " ×" + recipe.OutputCount : string.Empty) + ".");
            }
            if (recipe.VeinsOutput != null)
                body.AppendLine("Вариант «Жилки»: " + CodexRichText.Link(CodexIds.Item(recipe.VeinsOutput.itemId), GetItemDisplayName(recipe.VeinsOutput)) + ".");
            if (recipe.CloudOutput != null)
                body.AppendLine("Вариант «Облако»: " + CodexRichText.Link(CodexIds.Item(recipe.CloudOutput.itemId), GetItemDisplayName(recipe.CloudOutput)) + ".");

            body.AppendLine("Базовый шанс успеха: " + Pct(recipe.BaseSuccessChance) +
                            " (у печи +" + Pct(context.Alchemy != null ? context.Alchemy.StationBonus : 0.15f) +
                            "; походный крафт сложнее).");
            body.AppendLine("Требования: грейд алхимика " + recipe.RequiredGrade.DisplayName +
                            ", уровень Дао " + recipe.RequiredDaoLevel +
                            ", реалм " + (recipe.RequiredRealmIndex + 1) + ".");
            body.AppendLine("Походный крафт: " +
                            (recipe.PortableAllowed ? "доступен из меню паузы." : "только у алхимической печи.") +
                            " Успех: " + Pct(recipe.BaseSuccessChance) + " базовых, качество зависит от грейда.");
            body.AppendLine("При провале теряется часть ингредиентов; мастерство алхимика растёт за каждую варку.");

            var entry = CodexEntry.Create(id, recipe.DisplayName, CodexCategory.Misc, summary, body.ToString().Trim());
            if (recipe.Output != null) entry.AddRelated(CodexIds.Item(recipe.Output.itemId));
            if (ingredients != null)
            {
                for (int k = 0; k < ingredients.Count && entry.relatedIds.Count < 4; k++)
                {
                    if (ingredients[k] != null && ingredients[k].Item != null)
                        entry.AddRelated(CodexIds.Item(ingredients[k].Item.itemId));
                }
            }
            entry.AddRelated(CodexIds.StationAlchemy);
            AddUnique(entries, seen, entry);
        }
    }

    private static void BuildBookEntries(List<CodexEntry> entries, HashSet<string> seen, BookCatalog bookCatalog)
    {
        if (bookCatalog == null || bookCatalog.Entries == null) return;
        for (int i = 0; i < bookCatalog.Entries.Count; i++)
        {
            BookCatalogEntry catalogEntry = bookCatalog.Entries[i];
            if (catalogEntry == null || catalogEntry.book == null) continue;
            BookDefinition book = catalogEntry.book;
            string bookId = string.IsNullOrWhiteSpace(book.BookId) ? book.name : book.BookId;
            string id = CodexIds.Book(bookId);
            var body = new StringBuilder();
            body.AppendLine(book.Summary).AppendLine();
            body.AppendLine("Автор: " + book.Author + ".");
            body.AppendLine("Жанр: " + book.GenreDisplayName + ".");
            body.AppendLine("Страниц: " + book.PageCount + ".");
            body.AppendLine("Книгу можно найти в мире и прочитать из инвентаря.");

            var entry = CodexEntry.Create(id, book.Title, CodexCategory.Books, MakeSummary(book.Summary, book.Title),
                body.ToString().Trim());
            if (catalogEntry.item != null)
                entry.AddRelated(CodexIds.Item(catalogEntry.item.itemId));
            AddUnique(entries, seen, entry);
        }
    }

    private static void BuildManualEntries(List<CodexEntry> entries, HashSet<string> seen, BuildContext context)
    {
        CultivationConfig config = context.Config;
        RetentionConfig retention = context.Retention;
        AlchemyConfig alchemy = context.Alchemy;
        int rerollCost = retention != null ? retention.RerollCost : 20;
        int totalDailyStones = retention != null ? retention.TotalDailyStones : 50;
        int maxQi = config != null ? Mathf.RoundToInt(config.MaxQi) : 100;
        float qiRegen = config != null ? config.QiRegenPerSecond : 1f;
        float meditationQi = config != null ? config.MeditationQiRestorePerSecond : 6f;
        int xpPerTick = config != null ? config.MeditationXpPerTick : 15;
        float tickInterval = config != null ? Mathf.Max(0.1f, config.MeditationTickInterval) : 1f;
        int daoPerTick = config != null ? config.MeditationDaoPointsPerTick : 2;
        float comprehensionPerMinute = config != null ? config.MeditationComprehensionPerMinute : 3f;
        float breakthroughDuration = config != null ? config.BreakthroughDuration : 3f;
        float failureLoss = config != null ? config.BreakthroughFailureExperienceLoss : 0.25f;

        // --- Станции ---
        string recipeCount = context.Recipes.Count > 0 ? context.Recipes.Count.ToString() : "5";
        string stationBonus = Pct(alchemy != null ? alchemy.StationBonus : 0.15f);
        string portablePenalty = Pct(alchemy != null ? alchemy.PortablePenalty : 0.25f);
        string failLoss = Pct(alchemy != null ? alchemy.IngredientLossOnFail : 0.5f);

        var alchemyBody = new StringBuilder();
        alchemyBody.AppendLine("Алхимическая печь стоит рядом со стартом. Подойдите и нажмите E, чтобы открыть окно алхимии.");
        alchemyBody.AppendLine("В печи доступны все рецепты (" + recipeCount + ") и бонус станции: шанс успеха +" + stationBonus + ".");
        alchemyBody.AppendLine("Ингредиенты: травы, руды, ядра зверей и другие ресурсы; при провале теряется " + failLoss + " каждого ингредиента.");
        alchemyBody.AppendLine("Качество пилюли зависит от грейда алхимика: обычная, с «жилками» или «облачная» — чем выше качество, тем сильнее эффект.");
        alchemyBody.AppendLine("Походный крафт из меню паузы доступен только для простых рецептов и слабее печи (шанс −" + portablePenalty + ").");
        alchemyBody.AppendLine("Готовые пилюли применяйте из инвентаря. Знамение «Час Небесной Печи» дополнительно повышает шанс на 10%.");
        var alchemyEntry = CodexEntry.Create(CodexIds.StationAlchemy, "Алхимическая печь", CodexCategory.Stations,
            "Варит пилюли из трав, руд и ядер: " + recipeCount + " рецептов, бонус печи +" + stationBonus + ", открывается по E.",
            alchemyBody.ToString().Trim(), CodexIds.Omen(RetentionOmens.HeavenlyFurnace), CodexIds.StatusComprehension);
        if (context.Recipes.Count > 0)
        {
            for (int i = 0; i < context.Recipes.Count && alchemyEntry.relatedIds.Count < 4; i++)
            {
                string recipeId = string.IsNullOrWhiteSpace(context.Recipes[i].RecipeId) ? context.Recipes[i].name : context.Recipes[i].RecipeId;
                alchemyEntry.AddRelated(CodexIds.Recipe(recipeId));
            }
        }
        AddUnique(entries, seen, alchemyEntry);

        var altarBody = new StringBuilder();
        altarBody.AppendLine("Алтарь Дао стоит рядом со стартом (на расстоянии пары шагов от печи).");
        altarBody.AppendLine("E — открыть панель культивации; у Алтаря можно сменить активный путь Дао.");
        altarBody.AppendLine("Безопасная зона: медитация рядом с Алтарём даёт ×2 к скорости; любое прерывание (урон, угроза, ручная остановка) проходит без штрафа, дебафа и блока.");
        altarBody.AppendLine("Вне безопасной зоны ручная остановка и полученный урон прерывают медитацию и вызывают «Срыв Ци».");
        altarBody.AppendLine("Алтарь также служит безопасной точкой возрождения у старта.");
        var altarEntry = CodexEntry.Create(CodexIds.StationAltar, "Алтарь Дао", CodexCategory.Stations,
            "Смена активного Дао, безопасная медитация ×2 и возрождение. E — панель культивации.",
            altarBody.ToString().Trim(), CodexIds.DaoOverview, CodexIds.StatusMeditation, CodexIds.StatusQiSurge);
        AddUnique(entries, seen, altarEntry);

        // --- Обзоры ---
        var daoPathsBody = new StringBuilder();
        daoPathsBody.AppendLine("В игре пять путей Дао:");
        for (int i = 0; i < DaoTypeInfo.All.Length; i++)
        {
            DaoType type = DaoTypeInfo.All[i];
            string open = IsStartingDao(config, type)
                ? "открыт с начала игры"
                : "открывается семенем: " + CodexRichText.Link(CodexIds.Seed(type), DaoProgressionModel.GetSeedName(type)) + " (60 камней в лавке)";
            daoPathsBody.AppendLine("  • " + CodexRichText.Link(CodexIds.Dao(type), DaoTypeInfo.GetDisplayName(type)) + " — " + open + ".");
        }
        daoPathsBody.AppendLine();
        daoPathsBody.AppendLine("Очки Дао даёт медитация (B): +" + (daoPerTick / tickInterval).ToString("0.#") +
                                " очка в секунду активному пути, у Алтаря ×2.");
        daoPathsBody.AppendLine("Очки тратятся на изучение техник в «Скиллах» и «Древе Дао». " +
                                "Смена активного пути — у Алтаря (E).");
        var daoPathsEntry = CodexEntry.Create(CodexIds.DaoOverview, "Пути Дао", CodexCategory.Dao,
            "Пять путей: Меч, Кулак, Тело, Огонь и Гром. Меч и Кулак открыты сразу, остальные — через Семена Дао.",
            daoPathsBody.ToString().Trim(), CodexIds.StatusDaoPoints, CodexIds.SeedOverview, CodexIds.StatusMeditation);
        for (int i = 0; i < DaoTypeInfo.All.Length && daoPathsEntry.relatedIds.Count < 4; i++)
            daoPathsEntry.AddRelated(CodexIds.Dao(DaoTypeInfo.All[i]));
        AddUnique(entries, seen, daoPathsEntry);

        var techniqueOverviewBody = new StringBuilder();
        techniqueOverviewBody.AppendLine("Техники бывают активными, пассивными, аурами и щитами (блок).");
        techniqueOverviewBody.AppendLine("Изучение: откройте «Скиллы» (кнопка в панели культивации или «Настройках Дао») или «Древо Дао». " +
                                         "Стартовые техники бесплатны, остальные стоят очки Дао. Неизученную технику нельзя назначить в слот.");
        techniqueOverviewBody.AppendLine("Слоты 4 и 5: назначьте изученную технику кнопками «В слот 4» / «В слот 5»; в бою нажимайте клавиши 4 и 5.");
        techniqueOverviewBody.AppendLine("Требования: открытый путь Дао, уровень Дао, реалм и предпосылки. Свиток техники учит технике сразу.");
        techniqueOverviewBody.AppendLine("Активный Дао нужен для медитации и аур; техники других открытых путей работают и без его смены.");
        techniqueOverviewBody.AppendLine("Служебные экспериментальные эффекты Tree_* скрыты кнопкой «Эксперимент».");
        AddUnique(entries, seen, CodexEntry.Create(CodexIds.TechniqueOverview, "Техники", CodexCategory.Techniques,
            "Активные, пассивные, ауры и щиты: изучение за очки Дао, слоты 4–5, свитки и требования.",
            techniqueOverviewBody.ToString().Trim(), CodexIds.DaoOverview, CodexIds.StatusDaoPoints, CodexIds.StatusRealm));

        var omenOverviewBody = new StringBuilder();
        omenOverviewBody.AppendLine("«Знамения Небес» открываются кнопкой «Знамения» в меню паузы или кликом по чипу HUD (в Alt-режиме).");
        omenOverviewBody.AppendLine("Каждый день выпадает «Знамение дня» с бонусом к медитации, опыту или алхимии: " +
                                    CodexRichText.Link(CodexIds.Omen(RetentionOmens.ClearSky), "Час Ясного Неба") + ", " +
                                    CodexRichText.Link(CodexIds.Omen(RetentionOmens.QuietDao), "Час Тихого Дао") + ", " +
                                    CodexRichText.Link(CodexIds.Omen(RetentionOmens.Insight), "Час Прозрения") + ", " +
                                    CodexRichText.Link(CodexIds.Omen(RetentionOmens.HeavenlyFurnace), "Час Небесной Печи") + ".");
        omenOverviewBody.AppendLine("По воскресеньям выпадает «" +
                                    CodexRichText.Link(CodexIds.Omen(RetentionOmens.Grand), "Великое Знамение Небес") +
                                    "»: все четыре бонуса сразу, перековка недоступна.");
        omenOverviewBody.AppendLine("Ежедневные «Испытания Знамения» (4 из 6 по ротации) дают духовные камни; «Печать дня» дополняет их до " +
                                    (retention != null ? retention.TotalDailyStones : 50) + " камней в день.");
        omenOverviewBody.AppendLine("Серия дней «Непрерывность Пути» приносит награду за каждый день; пропуск дня сбрасывает серию.");
        omenOverviewBody.AppendLine("«Лавка Скитальца Дао» продаёт пилюли, травы, руды и Семена Дао (60 камней; открывают путь навсегда).");
        omenOverviewBody.AppendLine("Перековать знамение можно 1 раз в день за " + rerollCost + " духовных камней.");
        omenOverviewBody.AppendLine("Недельные «Испытания Луны» на вкладке «Путь» сбрасываются в понедельник в 00:00.");
        AddUnique(entries, seen, CodexEntry.Create(CodexIds.OmenOverview, "Знамения Небес", CodexCategory.Omens,
            "Ежедневные знамения, испытания, печать дня, серия, лавка за духовные камни и перековка за " + rerollCost + " камней.",
            omenOverviewBody.ToString().Trim(), CodexIds.StatusSpiritualStones, CodexIds.StatusDaySeal,
            CodexIds.StatusStreak, CodexIds.SeedOverview));

        var seedOverviewBody = new StringBuilder();
        seedOverviewBody.AppendLine("Семена Дао открывают новые пути Дао навсегда:");
        seedOverviewBody.AppendLine("  • " + CodexRichText.Link("seed.fire", "Семя Дао Огня") + " — путь Огня.");
        seedOverviewBody.AppendLine("  • " + CodexRichText.Link("seed.body", "Семя Дао Тела") + " — путь Тела.");
        seedOverviewBody.AppendLine("  • " + CodexRichText.Link("seed.thunder", "Семя Дао Грома") + " — путь Грома.");
        seedOverviewBody.AppendLine("Где купить: «Лавка Скитальца Дао» в «Знамениях Небес», 60 духовных камней, лимит 1 раз за сохранение.");
        seedOverviewBody.AppendLine("Как использовать: откройте инвентарь и примените семя — путь откроется навсегда.");
        AddUnique(entries, seen, CodexEntry.Create(CodexIds.SeedOverview, "Семена Дао", CodexCategory.Seeds,
            "Открывают новые пути Дао навсегда: купите в «Лавке Скитальца Дао» за 60 духовных камней и используйте в инвентаре.",
            seedOverviewBody.ToString().Trim(), "seed.fire", "seed.body", "seed.thunder", CodexIds.DaoOverview));

        // --- Статусы ---
        AddUnique(entries, seen, CodexEntry.Create(CodexIds.StatusQi, "Ци", CodexCategory.Statuses,
            "Ресурс техник: тратится на каст и восстанавливается со временем и в медитации.",
            "Максимум Ци: " + maxQi + " (растёт с реалмом и пассивами).\n" +
            "Регенерация: " + qiRegen.ToString("0.#") + " Ци/с.\n" +
            "В медитации Ци восстанавливается на " + meditationQi.ToString("0.#") + " в секунду.\n" +
            "Каждая техника стоит Ци и имеет кулдаун; при нехватке Ци слот тускнеет и показывает причину.\n\n" +
            "Связанные темы: " + CodexRichText.Link(CodexIds.StatusShield, "Щит") + ", " +
            CodexRichText.Link(CodexIds.StatusQiSurge, "Срыв Ци") + ".",
            CodexIds.TechniqueOverview, CodexIds.StatusMeditation, CodexIds.StatusRealm));

        AddUnique(entries, seen, CodexEntry.Create(CodexIds.StatusShield, "Щит", CodexCategory.Statuses,
            "Поглощает урон (ближний и дальний) в течение времени действия.",
            "Техники-щиты («Стойка клинка», «Железная кожа», «Каменное тело», «Пламенный щит», «Громоотвод») " +
            "окружают персонажа барьером и поглощают урон от ближних и дальних атак.\n" +
            "Базовый запас прочности щита: 35 ед. (поле power техники).\n" +
            "Щит активируется как Self-техника за Ци, имеет кулдаун и длительность; после исчерпания или окончания времени исчезает.\n" +
            "Щиты не блокируют управление и не мешают атаковать.",
            CodexIds.StatusQi, CodexIds.TechniqueOverview));

        AppendFailureStageEntry(entries, seen, config, 1, CodexIds.StatusQiSurge, "Срыв Ци", CodexCategory.Statuses,
            "Прерывание медитации вне безопасной зоны: штраф к опыту сессии и краткий дебафф.",
            "Любое прерывание медитации вне безопасной зоны (ручная остановка, полученный урон или угроза) вызывает «Срыв Ци».\n" +
            "Как избежать: медитируйте у Алтаря — в безопасной зоне (×2 к скорости) любое прерывание, включая ручную остановку и урон, проходит без штрафа, дебафа и блока.\n");
        if (config?.MeditationRisk != null)
        {
            // Дополняем статью конкретными числами первой стадии из конфига риска.
            CodexEntry surgeEntry = FindEntry(entries, CodexIds.StatusQiSurge);
            if (surgeEntry != null)
            {
                CultivationFailureStage stage = config.MeditationRisk.GetStage(1);
                if (stage != null)
                {
                    surgeEntry.body += "\nСрыв Ци (стадия 1): длительность " + stage.DurationSeconds.ToString("0.#") +
                                       " с, реген Ци ×" + stage.QiRegenMultiplier.ToString("0.##") +
                                       ", урон ×" + stage.DamageDealtMultiplier.ToString("0.##") +
                                       ", HP ×" + stage.MaxHealthMultiplier.ToString("0.##") +
                                       "; потеря опыта сессии " + Pct(stage.SessionExperienceLossPercent) +
                                       ", медитация недоступна " + stage.MeditationBlockSeconds.ToString("0.#") + " с.";
                }
            }
        }
        AddUnique(entries, seen, CodexEntry.Create(CodexIds.StatusQiDeviation, "Отклонение Ци", CodexCategory.Statuses,
            "Вторая стадия последствий прерывания медитации: сильнее режет реген, урон и здоровье.",
            BuildFailureStageBody(config, 2, "Отклонение Ци",
                "Наступает при повторных прерываниях медитации, пока предыдущий дебафф не затух. " +
                "Избегайте серии прерываний: после срыва подождите, пока стадия затухнет, или медитируйте у Алтаря."),
            CodexIds.StatusQiSurge, CodexIds.StatusSevering, CodexIds.StationAltar));
        AddUnique(entries, seen, CodexEntry.Create(CodexIds.StatusSevering, "Обрыв культивации", CodexCategory.Statuses,
            "Тяжёлая стадия последствий: реген Ци отключён, сильные штрафы к урону, HP и опыту.",
            BuildFailureStageBody(config, 3, "Обрыв культивации",
                "Третья стадия последствий прерывания медитации. Требует длительного восстановления; " +
                "медитация у Алтаря в безопасной зоне исключает штраф при любом прерывании."),
            CodexIds.StatusQiDeviation, CodexIds.StatusQiSurge, CodexIds.StationAltar));

        AddUnique(entries, seen, CodexEntry.Create(CodexIds.StatusComprehension, "Прозрение", CodexCategory.Statuses,
            "Понимание Дао: повышает шанс прорыва и успех алхимии; растёт в медитации и от пилюль.",
            "Прозрение увеличивает шанс успешного прорыва (+1% за единицу Прозрения) и шанс алхимии (+1% за единицу).\n" +
            "В медитации Прозрение растёт на " + comprehensionPerMinute.ToString("0.#") + " в минуту.\n" +
            "Дополнительно Прозрение дают «Пилюля озарения» и победы над сильными противниками.\n\n" +
            "Связанные темы: " + CodexRichText.Link(CodexIds.StatusRealm, "Реалмы и культивация") + ", " +
            CodexRichText.Link(CodexIds.StationAlchemy, "Алхимическая печь") + ".",
            CodexIds.StatusMeditation, CodexIds.StatusBreakthrough, CodexIds.StatusRealm));

        AppendRealmsEntry(entries, seen, config, breakthroughDuration, failureLoss);

        AddUnique(entries, seen, CodexEntry.Create(CodexIds.StatusMeditation, "Медитация", CodexCategory.Statuses,
            "Клавиша B: восстанавливает Ци, даёт опыт Ци, очки Дао активному пути и Прозрение.",
            "Нажмите B, чтобы начать или завершить медитацию. Во время медитации на экране видны шкалы и скорость начисления.\n" +
            "За тик (" + tickInterval.ToString("0.#") + " с): +" + xpPerTick + " опыта Ци, +" + daoPerTick +
            " очка Дао активному пути, +" + meditationQi.ToString("0.#") + " Ци/с; Прозрение +" +
            comprehensionPerMinute.ToString("0.#") + " в минуту.\n" +
            "У Алтаря действует безопасная зона: скорость ×2, а любое прерывание (ручная остановка, урон, угроза) проходит без штрафа, дебафа и блока.\n" +
            "Вне безопасной зоны ручная остановка, полученный урон или угроза прерывают медитацию и вызывают " +
            CodexRichText.Link(CodexIds.StatusQiSurge, "Срыв Ци") + ".\n" +
            "Когда опыт ступени заполнен, откройте культивацию (Tab) и нажмите «Прорыв».",
            CodexIds.StatusDaoPoints, CodexIds.StatusQiSurge, CodexIds.StatusComprehension, CodexIds.StationAltar));

        int pointsPerLevel = config != null ? Mathf.Max(1, config.PointsPerLevel) : 10;
        int startingDaoPoints = config != null ? Mathf.Max(0, config.StartingDaoPoints) : 10;
        AddUnique(entries, seen, CodexEntry.Create(CodexIds.StatusDaoPoints, "Очки Дао", CodexCategory.Statuses,
            "Валюта изучения техник: копятся в медитации активному пути и тратятся в «Скиллах»/«Древе Дао».",
            "Медитация даёт +" + (daoPerTick / tickInterval).ToString("0.#") + " очка Дао в секунду активному пути (у Алтаря ×2).\n" +
            "Каждые " + pointsPerLevel + " очков повышают уровень пути. Потраченные на техники очки не снижают уровень.\n" +
            (startingDaoPoints > 0 ? "Новый игрок получает " + startingDaoPoints + " стартовых очков.\n" : string.Empty) +
            "Стартовые техники «Удар клинка» и «Кулак горы» бесплатны; остальные стоят очки согласно «Древу Дао».\n" +
            "Смена активного пути (кому идут очки медитации) — у Алтаря (E).",
            CodexIds.DaoOverview, CodexIds.StatusMeditation, CodexIds.TechniqueOverview, CodexIds.StationAltar));

        AddUnique(entries, seen, CodexEntry.Create(CodexIds.StatusBreakthrough, "Прорыв", CodexCategory.Statuses,
            "Когда опыт ступени заполнен, нажмите «Прорыв» в панели культивации и переживите " + breakthroughDuration.ToString("0.#") + " с.",
            "Прорыв доступен, когда опыт Ци ступени заполнен. Нажмите «Прорыв» в панели культивации (Tab).\n" +
            "Длительность: " + breakthroughDuration.ToString("0.#") + " с; шанс успеха зависит от реалма и Прозрения (+1% за единицу).\n" +
            "Успех повышает ступень или реалм, даёт бонусы к HP, Ци и регенерации и открывает новые техники.\n" +
            "Провал отнимает " + Pct(failureLoss) + " опыта ступени; материалы списываются только за успешный прорыв.\n" +
            "Перед попыткой запаситесь травой и повышайте Прозрение.",
            CodexIds.StatusRealm, CodexIds.StatusComprehension, CodexIds.StatusMeditation));

        AddUnique(entries, seen, CodexEntry.Create(CodexIds.StatusSpiritualStones, "Духовные камни", CodexCategory.Statuses,
            "Валюта «Знамений Небес»: за испытания, печать дня, серию и недельные цели; тратится в лавке.",
            "Духовные камни начисляются за ежедневные «Испытания Знамения» (4 из 6 по ротации), «Печать дня» (добор до " +
            totalDailyStones + " камней в день), серию дней «Непрерывность Пути» и недельные «Испытания Луны».\n" +
            "Всего за день можно получить до " + DescribeDailyStoneTotal(retention) + " камней.\n" +
            "Камни тратят в «Лавке Скитальца Дао»: пилюли, травы, руды, ядра, эссенции и Семена Дао (60 камней, 1 раз за сохранение).\n" +
            "Перековка знамения стоит " + rerollCost + " камней (1 раз в день); Великое Знамение Небес по воскресеньям не перековывается.\n" +
            "Связанные темы: " + CodexRichText.Link(CodexIds.OmenOverview, "Знамения Небес") + ", " +
            CodexRichText.Link(CodexIds.StatusDaySeal, "Печать дня") + ", " +
            CodexRichText.Link(CodexIds.StatusStreak, "Непрерывность Пути") + ".",
            CodexIds.OmenOverview, CodexIds.StatusDaySeal, CodexIds.StatusStreak));

        AddUnique(entries, seen, CodexEntry.Create(CodexIds.StatusDaySeal, "Печать дня", CodexCategory.Statuses,
            "Награда за выполнение всех 4 активных ежедневных испытаний Знамения: добор до " + totalDailyStones + " камней в день.",
            "Выполните все 4 активных ежедневных «Испытания Знамения» и заберите «Печать дня» на вкладке «Сегодня».\n" +
            "Награда: добор до " + totalDailyStones + " камней в день — сумма наград 4 активных заданий и печати всегда равна этому числу. " +
            "Кнопка «Забрать всё» собирает готовые награды заданий и печати.\n" +
            "Печать и задания обновляются каждый день: 4 задания выбираются из пула 6 по ротации.",
            CodexIds.OmenOverview, CodexIds.StatusSpiritualStones, CodexIds.StatusStreak));

        AddUnique(entries, seen, CodexEntry.Create(CodexIds.StatusStreak, "Непрерывность Пути", CodexCategory.Statuses,
            "Серия дней: за каждый день подряд начисляются духовные камни; «Небесная отсрочка» закрывает один пропущенный день.",
            "Каждый день, заходя в игру, вы получаете награду серии: +" + DescribeStreakRewards(retention) +
            " духовных камней по кругу 7 дней.\n" +
            "На каждом 7-м дне непрерывной серии вы получаете заряд «Небесной отсрочки» (до 2). Если пропустить ровно один день, " +
            "отсрочка сохранит серию и потратит один заряд; пропуск двух и более дней сбрасывает серию к первому дню.\n" +
            "После возвращения в игру «Сводка странствий» покажет, сколько дней прошло, что случилось с серией и какое новое знамение ждёт.\n" +
            "Прогресс серии виден на вкладке «Сегодня» в «Знамениях Небес».",
            CodexIds.OmenOverview, CodexIds.StatusDaySeal, CodexIds.StatusSpiritualStones));

        // --- Враги и животные ---
        AddUnique(entries, seen, CodexEntry.Create(CodexIds.EnemySwarmSpider, "Паук (Swarm)", CodexCategory.Enemies,
            "Мелкий паук: появляется группами 2–4 в укрытиях и бежит к игроку; давится прыжком или убивается ударом.",
            "Роями появляется в скрытых зонах на расстоянии 16–35 м вне поля зрения камеры, группами по 2–4 особи; у стартовой площадки и Алтаря (радиус 14 м) точки спавна исключены.\n" +
            "Первая группа приходит примерно через 10 с, следующие — раз в ~28–30 с; одновременно не более 2 групп.\n" +
            "Бежит к ногам игрока и кусает при контакте (2 урона, перезарядка укуса 2.8 с).\n" +
            "1–2 HP: давится, если прыгнуть на него или долго стоять в контакте; также убивается оружием и магией. Медитирующего у Алтаря не кусает.\n" +
            "После раздавливания оставляет след на земле, который исчезает примерно через 25 с. Далеко от игрока (45 м) деспавнится.\n" +
            "Появляется в тёмных/удалённых местах, не в кадре — смотрите по сторонам.",
            CodexIds.StatusQi, CodexIds.StatusShield));

        AddUnique(entries, seen, CodexEntry.Create(CodexIds.EnemyBoar, "Кабан", CodexCategory.Enemies,
            "Мирное животное с запасом здоровья: бродит, убегает при атаке; даёт мясо и шкуру.",
            "Дикий кабан обитает в мире: бродит вокруг дома, при получении урона пугается и убегает (4 с).\n" +
            "Его можно убить оружием или магией; после смерти выпадают ресурсы (мясо, шкура).\n" +
            "Не нападает первым, но удобен для проверки урона и добычи ресурсов.",
            CodexIds.StatusQi, CodexIds.StatusShield));

        AddUnique(entries, seen, CodexEntry.Create(CodexIds.EnemySheep, "Овца", CodexCategory.Enemies,
            "Мирное животное: бродит, убегает при атаке; даёт мясо и шкуру.",
            "Овца мирно бродит по лугам и убегает при получении урона.\n" +
            "Убивается оружием или магией; после смерти выпадает добыча (мясо, шкура).\n" +
            "Подходит для первых опытов охоты и сбора материалов.",
            CodexIds.StatusQi, CodexIds.StatusShield));

        AddUnique(entries, seen, CodexEntry.Create(CodexIds.EnemyHorse, "Лошадь", CodexCategory.Enemies,
            "Мирное животное: бродит, убегает при атаке; даёт мясо и шкуру.",
            "Лошадь встречается в мире и ведёт себя как пугливое животное: при уроне убегает.\n" +
            "Убивается оружием или магией; после смерти выпадает добыча (мясо, шкура).",
            CodexIds.StatusQi, CodexIds.StatusShield));

        AddUnique(entries, seen, CodexEntry.Create(CodexIds.EnemyDummy, "Манекен", CodexCategory.Enemies,
            "Тренировочный манекен: 45 HP, показывает полосу здоровья и цифры урона, не атакует, оставляет лут.",
            "Манекен стоит рядом с тренировочной площадкой и предназначен для проверки ударов и техник.\n" +
            "Запас здоровья: 45 HP; над головой отображается полоса здоровья, при попадании — цифры урона.\n" +
            "Не двигается и не наносит урон. После разрушения оставляет добычу; со временем восстанавливается/возвращается.\n" +
            "Удобен, чтобы проверить новую технику, щит или критические удары.",
            CodexIds.StatusQi, CodexIds.StatusShield));
    }

    private static void AppendFailureStageEntry(List<CodexEntry> entries, HashSet<string> seen,
        CultivationConfig config, int stageIndex, string id, string title, CodexCategory category,
        string summary, string intro)
    {
        string body = BuildFailureStageBody(config, stageIndex, title, intro);
        AddUnique(entries, seen, CodexEntry.Create(id, title, category, summary, body,
            CodexIds.StationAltar, CodexIds.StatusMeditation, CodexIds.StatusQi));
    }

    private static string BuildFailureStageBody(CultivationConfig config, int stageIndex, string stageTitle, string intro)
    {
        var builder = new StringBuilder();
        builder.AppendLine(intro);
        CultivationFailureStage stage = config?.MeditationRisk != null ? config.MeditationRisk.GetStage(stageIndex) : null;
        if (stage != null)
        {
            builder.AppendLine();
            builder.AppendLine(stageTitle + " (стадия " + stageIndex + "): длительность " + stage.DurationSeconds.ToString("0.#") + " с.");
            builder.AppendLine("Регенерация Ци: ×" + stage.QiRegenMultiplier.ToString("0.##") +
                               " · наносимый урон: ×" + stage.DamageDealtMultiplier.ToString("0.##") +
                               " · получаемый урон: ×" + stage.DamageTakenMultiplier.ToString("0.##") +
                               " · максимум HP: ×" + stage.MaxHealthMultiplier.ToString("0.##") + ".");
            builder.AppendLine("Потеря опыта сессии медитации: " + Pct(stage.SessionExperienceLossPercent) +
                               " · потеря опыта ступени: " + Pct(stage.StageExperienceLossPercent) +
                               " · медитация недоступна: " + stage.MeditationBlockSeconds.ToString("0.#") + " с.");
        }
        else
        {
            builder.AppendLine(stageTitle + ": стадия последствий прерывания медитации.");
        }
        builder.AppendLine("Как избежать: медитируйте у Алтаря в безопасной зоне (×2 к скорости; любое прерывание, включая ручную остановку и урон, проходит без штрафа, дебафа и блока).");
        return builder.ToString().Trim();
    }

    private static void AppendRealmsEntry(List<CodexEntry> entries, HashSet<string> seen,
        CultivationConfig config, float breakthroughDuration, float failureLoss)
    {
        var builder = new StringBuilder();
        builder.AppendLine("Культивация состоит из реалмов и ступеней. Опыт Ци растёт в медитации, от пилюль и побед над врагами.");
        if (config != null && config.Realms != null && config.Realms.Count > 0)
        {
            builder.AppendLine();
            builder.AppendLine("Реалмы:");
            for (int i = 0; i < config.Realms.Count; i++)
            {
                CultivationRealm realm = config.Realms[i];
                if (realm == null) continue;
                builder.AppendLine("  " + (i + 1) + ". " + realm.RealmName + " — " +
                                   (string.IsNullOrEmpty(realm.Description) ? "ступени и бонусы реалма." : realm.Description));
            }
        }
        builder.AppendLine();
        builder.AppendLine("Базовый опыт первой ступени: " + (config != null ? config.BaseExperienceQi : 100) +
                           "; каждая следующая ступень требует больше опыта (рост ×" +
                           (config != null ? config.ExperienceGrowth.ToString("0.##") : "1.45") + ").");
        builder.AppendLine("Когда опыт ступени заполнен, в панели культивации становится доступен «Прорыв»: " +
                           breakthroughDuration.ToString("0.#") + " с, шанс зависит от реалма и Прозрения.");
        builder.AppendLine("Провал прорыва отнимает " + Pct(failureLoss) + " опыта ступени; успех повышает реалм и даёт бонусы к HP, Ци и регенерации.");
        AddUnique(entries, seen, CodexEntry.Create(CodexIds.StatusRealm, "Реалмы и культивация", CodexCategory.Statuses,
            "Реалмы, ступени, опыт Ци и бонусы: медитация копит опыт, «Прорыв» повышает реалм.",
            builder.ToString().Trim(), CodexIds.StatusBreakthrough, CodexIds.StatusMeditation, CodexIds.StatusComprehension));
    }

    // ---------- Вспомогательные методы ----------

    private static CultivationConfig LoadConfigSafe()
    {
        CultivationConfig asset = Resources.Load<CultivationConfig>(PathsResourcesPath);
        return asset != null ? asset : CultivationConfig.CreateRuntimeDefault();
    }

    private static RetentionConfig LoadRetentionSafe(ItemCatalog catalog)
    {
        RetentionConfig asset = RetentionConfig.Load();
        if (asset == null) asset = RetentionConfig.CreateDefault();
        asset.ResolveMissingItems(catalog);
        return asset;
    }

    private static void AddUnique(List<CodexEntry> entries, HashSet<string> seen, CodexEntry entry)
    {
        if (entry == null || !entry.IsValid) return;
        if (!seen.Add(entry.Id)) return;
        entries.Add(entry);
    }

    private static DaoPath FindPath(BuildContext context, DaoType type)
    {
        if (context.Paths == null) return null;
        for (int i = 0; i < context.Paths.Count; i++)
        {
            if (context.Paths[i] != null && context.Paths[i].DaoType == type) return context.Paths[i];
        }
        return null;
    }

    private static TechniqueData FindTechnique(BuildContext context, string techniqueId)
    {
        for (int i = 0; i < context.Techniques.Count; i++)
        {
            if (context.Techniques[i] != null && context.Techniques[i].TechniqueId == techniqueId)
                return context.Techniques[i];
        }
        return null;
    }

    private static CodexEntry FindEntry(List<CodexEntry> entries, string id)
    {
        for (int i = 0; i < entries.Count; i++)
        {
            if (entries[i] != null && string.Equals(entries[i].Id, id, StringComparison.OrdinalIgnoreCase))
                return entries[i];
        }
        return null;
    }

    private static bool IsStartingDao(CultivationConfig config, DaoType type)
    {
        if (config != null && config.StartingUnlockedDaos != null)
        {
            for (int i = 0; i < config.StartingUnlockedDaos.Count; i++)
            {
                if (config.StartingUnlockedDaos[i] == type) return true;
            }
            return false;
        }
        return type == DaoType.Sword || type == DaoType.Fist;
    }

    private static DaoType ResolveSeedDao(RetentionShopEntryConfig shop, ItemData item)
    {
        if (item != null && item.useKind == ItemUseKind.DaoSeed) return item.unlocksDao;
        switch (shop != null ? shop.seedIndex : -1)
        {
            case 0: return DaoType.Fire;
            case 1: return DaoType.Body;
            case 2: return DaoType.Thunder;
            default: return DaoType.Sword;
        }
    }

    private static string DescribeDailyTask(string taskId, int target)
    {
        switch (taskId)
        {
            case RetentionDailyTasks.Meditate: return "медитируйте " + target + " секунд (клавиша B).";
            case RetentionDailyTasks.Cast: return "примените техники " + target + " раз (слоты 1–5 или клик в Alt-режиме).";
            case RetentionDailyTasks.Xp: return "получите " + target + " опыта Ци (медитация, пилюли, победы над врагами).";
            case RetentionDailyTasks.Brew: return "сварите " + target + " пилюлю у алхимической печи или в походном крафте.";
            case RetentionDailyTasks.Gather: return "соберите " + target + " травы в мире (или купите в лавке).";
            case RetentionDailyTasks.Hunt: return "добудьте " + target + " материалов зверя (охота, манекены, лавка).";
            default: return "выполните задание (" + target + ").";
        }
    }

    private static string DescribeLimitKind(RetentionShopLimitKind kind, int limit)
    {
        int safeLimit = Mathf.Max(1, limit);
        switch (kind)
        {
            case RetentionShopLimitKind.Daily: return "дневной лимит: " + safeLimit;
            case RetentionShopLimitKind.Weekly: return "недельный лимит: " + safeLimit;
            default: return "лимит: " + safeLimit + " раз за сохранение";
        }
    }

    private static string DescribeDelivery(DeliveryType delivery)
    {
        switch (delivery)
        {
            case DeliveryType.Impact: return "мгновенная зона в точке прицела";
            case DeliveryType.Projectile: return "снаряд летит в точку прицела";
            case DeliveryType.Beam: return "луч от кастера к цели";
            case DeliveryType.Aura: return "аура вокруг персонажа";
            case DeliveryType.Self: return "эффект на персонаже";
            default: return delivery.ToString();
        }
    }

    private static string DescribeDailyStoneTotal(RetentionConfig config)
    {
        return config != null ? config.TotalDailyStones.ToString() : "50";
    }

    private static string DescribeStreakRewards(RetentionConfig config)
    {
        if (config == null || config.StreakRewards == null || config.StreakRewards.Count == 0)
            return "5, 5, 8, 8, 12, 12, 25";
        var parts = new List<string>();
        for (int i = 0; i < config.StreakRewards.Count; i++)
            parts.Add(config.StreakRewards[i].ToString());
        return string.Join(", ", parts);
    }

    private static string Pct(float value)
    {
        return Mathf.RoundToInt(value * 100f) + "%";
    }

    private static string CleanText(string text)
    {
        return string.IsNullOrWhiteSpace(text) ? string.Empty : text.Trim();
    }

    private static string MakeSummary(string preferred, string fallback)
    {
        string source = !string.IsNullOrWhiteSpace(preferred) ? preferred : fallback;
        if (string.IsNullOrEmpty(source)) return string.Empty;
        string oneLine = source.Replace("\r", " ").Replace("\n", " ").Trim();
        while (oneLine.IndexOf("  ", StringComparison.Ordinal) >= 0)
            oneLine = oneLine.Replace("  ", " ");
        const int maxLength = 140;
        if (oneLine.Length > maxLength)
            oneLine = oneLine.Substring(0, maxLength - 1).TrimEnd() + "…";
        return oneLine;
    }

    private static bool ContainsCyrillic(string text)
    {
        if (string.IsNullOrEmpty(text)) return false;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c >= 'А' && c <= 'я') return true;
            if (c == 'Ё' || c == 'ё') return true;
        }
        return false;
    }
}
