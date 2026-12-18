using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Проверки R2-3: печь и Алтарь у старта, все 5 рецептов и доступность ингредиентов,
/// чистое позиционирование станций и актуальные тексты обучения.
/// </summary>
public class AutoMapStationsTests
{
    private readonly List<Object> created = new List<Object>();

    [TearDown]
    public void TearDown()
    {
        for (int i = created.Count - 1; i >= 0; i--)
        {
            if (created[i] != null) Object.DestroyImmediate(created[i]);
        }
        created.Clear();
    }

    private T Track<T>(T value) where T : Object
    {
        created.Add(value);
        return value;
    }

    private static bool IsObtainable(LootTable[] tables, ItemData item)
    {
        if (item == null) return false;

        for (int i = 0; i < InventoryStarterKit.Items.Length; i++)
        {
            if (InventoryStarterKit.Items[i].itemId == item.itemId) return true;
        }

        for (int t = 0; t < tables.Length; t++)
        {
            LootTable table = tables[t];
            if (table == null || table.Rolls == null) continue;

            for (int r = 0; r < table.Rolls.Count; r++)
            {
                LootRoll roll = table.Rolls[r];
                if (roll == null || roll.item == null) continue;
                if (!roll.guaranteed && roll.chance < 0.5f) continue;
                if (roll.item.itemId == item.itemId) return true;
            }
        }
        return false;
    }

    [Test]
    public void AlchemyRecipes_AllFiveConfigured_AndIngredientsObtainable()
    {
        CultivationConfig config = CultivationConfig.Load();
        Assert.That(config, Is.Not.Null);
        Assert.That(config.AlchemyRecipes, Is.Not.Null.And.Count.EqualTo(5),
            "В CultivationConfig должно быть ровно 5 рецептов.");

        var expectedIds = new HashSet<string>
        {
            "recipe.healing",
            "recipe.qi.return",
            "recipe.bone.marrow",
            "recipe.breakthrough",
            "recipe.enlightenment"
        };
        var actualIds = new HashSet<string>();

        WorldResourceConfig world = Resources.Load<WorldResourceConfig>(WorldResourceConfig.ResourcesPath);
        Assert.That(world, Is.Not.Null);
        LootTable[] tables = world.GetLootTables();

        for (int i = 0; i < config.AlchemyRecipes.Count; i++)
        {
            AlchemyRecipe recipe = config.AlchemyRecipes[i];
            Assert.That(recipe, Is.Not.Null);
            Assert.That(actualIds.Add(recipe.RecipeId), Is.True, "Дублирующийся рецепт: " + recipe.RecipeId);
            Assert.That(recipe.Output, Is.Not.Null, "У рецепта " + recipe.RecipeId + " нет результата.");
            Assert.That(recipe.Ingredients, Is.Not.Null.And.Count.GreaterThan(0));

            for (int g = 0; g < recipe.Ingredients.Count; g++)
            {
                AlchemyIngredient ingredient = recipe.Ingredients[g];
                Assert.That(ingredient, Is.Not.Null);
                Assert.That(ingredient.Item, Is.Not.Null);
                Assert.That(IsObtainable(tables, ingredient.Item), Is.True,
                    "Ингредиент " + ingredient.Item.itemId + " рецепта " + recipe.RecipeId +
                    " недоступен в AutoMap (нет в таблицах лута и стартовом наборе).");
            }
        }

        Assert.That(actualIds.SetEquals(expectedIds), Is.True,
            "Набор ID рецептов не совпадает с ожидаемыми 5 рецептами.");
    }

    [Test]
    public void AlchemyStation_Configure_StoresAllRecipesAndConfig()
    {
        CultivationConfig config = CultivationConfig.Load();
        Assert.That(config, Is.Not.Null);

        var host = Track(new GameObject("StationTest"));
        AlchemyStation station = host.AddComponent<AlchemyStation>();
        station.Configure(config.AlchemyConfig, config.AlchemyRecipes);

        Assert.That(station.Config, Is.EqualTo(config.AlchemyConfig));
        Assert.That(station.Recipes, Is.Not.Null.And.Count.EqualTo(5));
        for (int i = 0; i < config.AlchemyRecipes.Count; i++)
            Assert.That(station.Recipes, Does.Contain(config.AlchemyRecipes[i]));
    }

    [Test]
    public void WorldResourceConfig_HasStationSettings()
    {
        WorldResourceConfig world = Resources.Load<WorldResourceConfig>(WorldResourceConfig.ResourcesPath);
        Assert.That(world, Is.Not.Null);

        Assert.That(world.StationDistance, Is.InRange(3f, 5f),
            "Станции должны стоять в 3–5 м от старта.");
        Assert.That(world.MaxStationSlopeDegrees, Is.GreaterThan(0f));
        Assert.That(world.AlchemyStationAngleDegrees, Is.Not.EqualTo(world.AltarAngleDegrees));
    }

    [Test]
    public void Planner_PlacesAlchemyStationAndAltarNearStart_AvoidingWaterAndSlope()
    {
        WorldResourceConfig config = Resources.Load<WorldResourceConfig>(WorldResourceConfig.ResourcesPath);
        Assert.That(config, Is.Not.Null);

        const float waterLevel = 28f;
        var origin = new Vector3(5f, 0f, 5f);

        List<WorldContentPlacement> flat = WorldContentPlanner.Plan(
            origin, config, (x, z) => 40f, (x, z) => 5f, waterLevel);

        WorldContentPlacement alchemy = default;
        WorldContentPlacement altar = default;
        int alchemyCount = 0;
        int altarCount = 0;
        for (int i = 0; i < flat.Count; i++)
        {
            if (flat[i].Kind == WorldContentKind.AlchemyStation)
            {
                alchemy = flat[i];
                alchemyCount++;
            }
            else if (flat[i].Kind == WorldContentKind.Altar)
            {
                altar = flat[i];
                altarCount++;
            }
        }

        Assert.That(alchemyCount, Is.EqualTo(1), "Нужна ровно одна печь у старта.");
        Assert.That(altarCount, Is.EqualTo(1), "Нужен ровно один Алтарь у старта.");

        float alchemyDist = PlanarDistance(alchemy.Position, origin);
        float altarDist = PlanarDistance(altar.Position, origin);
        Assert.That(alchemyDist, Is.InRange(3f, 5f));
        Assert.That(altarDist, Is.InRange(3f, 5f));
        Assert.That(alchemyDist, Is.EqualTo(config.StationDistance).Within(0.01f));
        Assert.That(altarDist, Is.EqualTo(config.StationDistance).Within(0.01f));
        Assert.That(alchemy.Position.y, Is.EqualTo(40f).Within(0.001f));
        Assert.That(altar.Position.y, Is.EqualTo(40f).Within(0.001f));
        Assert.That(PlanarDistance(alchemy.Position, altar.Position),
            Is.GreaterThanOrEqualTo(config.MinSeparation));

        // Вода слева (x <= origin.x), крутой склон снизу (z <= origin.z);
        // граница невалидна, валидна только четверть строго x > origin.x, z > origin.z.
        List<WorldContentPlacement> filtered = WorldContentPlanner.Plan(
            origin, config,
            (x, z) => x <= origin.x ? waterLevel - 5f : 50f,
            (x, z) => z <= origin.z ? 55f : 4f,
            waterLevel);

        int placedAlchemy = 0;
        int placedAltar = 0;
        for (int i = 0; i < filtered.Count; i++)
        {
            if (filtered[i].Kind != WorldContentKind.AlchemyStation &&
                filtered[i].Kind != WorldContentKind.Altar) continue;

            Assert.That(filtered[i].Position.x, Is.GreaterThan(origin.x), "Станция не должна быть в воде.");
            Assert.That(filtered[i].Position.z, Is.GreaterThan(origin.z), "Станция не должна быть на склоне.");
            Assert.That(filtered[i].Position.y, Is.EqualTo(50f).Within(0.001f));
            if (filtered[i].Kind == WorldContentKind.AlchemyStation) placedAlchemy++;
            else placedAltar++;
        }

        Assert.That(placedAlchemy, Is.EqualTo(1));
        Assert.That(placedAltar, Is.EqualTo(1));
    }

    private static float PlanarDistance(Vector3 a, Vector3 b)
    {
        float dx = a.x - b.x;
        float dz = a.z - b.z;
        return Mathf.Sqrt(dx * dx + dz * dz);
    }

    [Test]
    public void TutorialTexts_ReflectStationsAtStart_AndNoMaterialFailurePenalty()
    {
        IReadOnlyList<TutorialStepDefinition> steps = TutorialContent.CreateSteps();
        string allText = string.Empty;
        for (int i = 0; i < steps.Count; i++)
            allText += steps[i].Body + "\n" + steps[i].Objective + "\n";

        string lower = allText.ToLowerInvariant();
        Assert.That(lower, Does.Contain("печ"));
        Assert.That(lower, Does.Contain("алтар"));
        Assert.That(lower, Does.Contain("у старта"));

        Assert.That(allText, Does.Not.Contain("если они есть рядом"));
        Assert.That(allText, Does.Not.Contain("когда она встретится"));
        Assert.That(allText, Does.Not.Contain("по одному материалу"));
        Assert.That(allText, Does.Not.Contain("по 1 материалу"));
    }
}
