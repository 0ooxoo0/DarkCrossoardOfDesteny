using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Проверки правил культивации: штраф за провал прорыва (опыт и материалы)
/// и дерево Дао (уровень от заработанных очков, требования узлов).
/// </summary>
public class CultivationRulesTests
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

    private CultivationRealm MakeRealm(int index, List<string> materials, int comprehension = 0, float chance = 0.55f)
    {
        var realm = Track(ScriptableObject.CreateInstance<CultivationRealm>());
        realm.Setup("Реалм " + (index + 1), string.Empty, string.Empty, index, 3, 0f, 0f, 0f,
            comprehension, chance, materials);
        return realm;
    }

    private TechniqueData MakeTechnique(string id, DaoType dao, TechniqueKind kind, int rank,
        int requiredDaoLevel, int requiredRealmIndex)
    {
        var technique = Track(ScriptableObject.CreateInstance<TechniqueData>());
        technique.Setup(id, id, string.Empty, string.Empty, dao, kind, rank,
            requiredDaoLevel, requiredRealmIndex, 10, 5f, 20, null, null, null);
        return technique;
    }

    private DaoSystem MakeDao(out CultivationSystem cultivation, params TechniqueData[] swordTechniques)
    {
        var cultivationHost = Track(new GameObject("CultivationHost"));
        cultivation = cultivationHost.AddComponent<CultivationSystem>();
        cultivation.Initialize(new List<CultivationRealm>
            {
                MakeRealm(0, new List<string>()),
                MakeRealm(1, new List<string>())
            },
            0, 1, 100, 1.45f, 0.35f);

        var daoHost = Track(new GameObject("DaoHost"));
        DaoSystem dao = daoHost.AddComponent<DaoSystem>();
        var swordPath = Track(ScriptableObject.CreateInstance<DaoPath>());
        swordPath.Setup(DaoType.Sword, "Меч", string.Empty, string.Empty, Color.white, 4, null,
            new List<TechniqueData>(swordTechniques));
        var firePath = Track(ScriptableObject.CreateInstance<DaoPath>());
        firePath.Setup(DaoType.Fire, "Огонь", string.Empty, string.Empty, Color.white, 4, null,
            new List<TechniqueData>());

        dao.Initialize(new List<DaoPath> { swordPath, firePath }, cultivation, true,
            new List<DaoType> { DaoType.Sword, DaoType.Fire }, 10, 1);
        return dao;
    }

    private ItemData MakeMaterial(string itemId, string tag)
    {
        var item = Track(ScriptableObject.CreateInstance<ItemData>());
        item.itemId = itemId;
        item.itemName = itemId;
        item.stackable = true;
        item.maxStackSize = 10;
        item.breakthroughTags = new List<string> { tag };
        return item;
    }

    [Test]
    public void FailedBreakthrough_Loses25PercentExperience_AndRaisesFailureOnce()
    {
        var host = Track(new GameObject("CultivationHost"));
        CultivationSystem cultivation = host.AddComponent<CultivationSystem>();
        CultivationRealm realm = MakeRealm(0, new List<string> { "herb.mortal" });
        cultivation.Initialize(new List<CultivationRealm> { realm }, 0, 1, 100, 1.45f, 0.35f);
        cultivation.ConfigureBreakthroughFailurePenalty(0.25f);
        cultivation.HasBreakthroughMaterials = () => true;

        int failedEvents = 0;
        int successEvents = 0;
        int lostTotal = 0;
        cultivation.OnBreakthroughFailed += _ => failedEvents++;
        cultivation.OnBreakthroughSucceeded += _ => successEvents++;
        cultivation.OnExperienceLost += amount => lostTotal += amount;

        cultivation.AddExperienceQi(100);
        Assert.That(cultivation.ExperienceQi, Is.EqualTo(100));

        BreakthroughResult failResult = cultivation.TryBreakthrough(1f);
        Assert.That(failResult, Is.EqualTo(BreakthroughResult.Failed));
        Assert.That(cultivation.ExperienceQi, Is.EqualTo(75), "Провал отнимает 25% опыта ступени.");
        Assert.That(failedEvents, Is.EqualTo(1), "Событие провала должно сработать ровно один раз.");
        Assert.That(successEvents, Is.EqualTo(0));
        Assert.That(lostTotal, Is.EqualTo(25));

        // Повторная попытка (успех) не должна списывать штраф ещё раз.
        cultivation.AddExperienceQi(25);
        BreakthroughResult successResult = cultivation.TryBreakthrough(0f);
        Assert.That(successResult, Is.EqualTo(BreakthroughResult.Success));
        Assert.That(cultivation.CurrentStage, Is.EqualTo(2));
        Assert.That(cultivation.ExperienceQi, Is.EqualTo(0));
        Assert.That(failedEvents, Is.EqualTo(1), "Успех не вызывает провал повторно.");
        Assert.That(successEvents, Is.EqualTo(1));
        Assert.That(lostTotal, Is.EqualTo(25), "Успех не списывает опыт как провал.");
    }

    [Test]
    public void DefaultConfig_FailedBreakthrough_DoesNotConsumeMaterials_AndAllowsRetry()
    {
        CultivationConfig config = CultivationConfig.Load();
        Assert.That(config, Is.Not.Null);
        Assert.That(config.BreakthroughFailureMaterialPenalty, Is.False,
            "По умолчанию материальный штраф за провал выключен.");

        CultivationRealm realm = MakeRealm(0, new List<string> { "herb.mortal" });
        var invHost = Track(new GameObject("InventoryHost"));
        Inventory inventory = invHost.AddComponent<Inventory>();
        ItemData herb = MakeMaterial("herb", "herb.mortal");
        Assert.That(inventory.AddItem(herb, 3), Is.True);

        var cultHost = Track(new GameObject("CultivationHost"));
        CultivationSystem cultivation = cultHost.AddComponent<CultivationSystem>();
        cultivation.Initialize(new List<CultivationRealm> { realm }, 0, 1, 100, 1.45f, 0.35f);
        cultivation.ConfigureBreakthroughFailurePenalty(
            config.BreakthroughFailureExperienceLoss, config.BreakthroughFailureMaterialPenalty);
        cultivation.HasBreakthroughMaterials = () => inventory.HasAllItemsWithTags(realm.RequiredMaterials);

        int failEvents = 0;
        int successEvents = 0;
        cultivation.OnBreakthroughFailed += r =>
        {
            failEvents++;
            CultivationBootstrap.ApplyFailureMaterialPenaltyIfEnabled(
                inventory, r, config.BreakthroughFailureMaterialPenalty);
        };
        cultivation.OnBreakthroughSucceeded += r =>
        {
            successEvents++;
            CultivationBootstrap.ApplySuccessMaterialCost(inventory, r);
        };

        cultivation.AddExperienceQi(100);
        Assert.That(cultivation.TryBreakthrough(1f), Is.EqualTo(BreakthroughResult.Failed));
        Assert.That(cultivation.ExperienceQi, Is.EqualTo(75), "Опыт всё так же теряет 25%.");
        Assert.That(failEvents, Is.EqualTo(1));
        Assert.That(inventory.GetItemCount(herb), Is.EqualTo(3),
            "При дефолтном конфиге провал не тратит материалы.");

        // Повторная попытка возможна: опыт снова заполнен, трава на месте.
        cultivation.AddExperienceQi(25);
        Assert.That(cultivation.CanAttemptBreakthrough(out _), Is.True);
        Assert.That(cultivation.TryBreakthrough(1f), Is.EqualTo(BreakthroughResult.Failed));
        Assert.That(failEvents, Is.EqualTo(2), "Каждый провал — одно событие.");
        Assert.That(inventory.GetItemCount(herb), Is.EqualTo(3));

        // Включённый режим всё ещё умеет списывать материалы, а успех — как раньше.
        int removedIfEnabled = CultivationBootstrap.ApplyFailureMaterialPenaltyIfEnabled(inventory, realm, true);
        Assert.That(removedIfEnabled, Is.EqualTo(1));
        Assert.That(inventory.GetItemCount(herb), Is.EqualTo(2));

        cultivation.AddExperienceQi(25);
        Assert.That(cultivation.TryBreakthrough(0f), Is.EqualTo(BreakthroughResult.Success));
        Assert.That(successEvents, Is.EqualTo(1));
        Assert.That(failEvents, Is.EqualTo(2), "Успех не вызывает штраф провала.");
        Assert.That(inventory.GetItemCount(herb), Is.EqualTo(1),
            "Успешный прорыв по-прежнему списывает 1 материал за тег.");
    }

    [Test]
    public void FailureMaterialPenalty_ToggleAndOnlyPresentMaterials()
    {
        CultivationRealm realm = MakeRealm(0, new List<string> { "herb.mortal", "ore.jade" });

        var invHost = Track(new GameObject("InventoryHost"));
        Inventory inventory = invHost.AddComponent<Inventory>();
        ItemData herb = MakeMaterial("herb", "herb.mortal");
        ItemData ore = MakeMaterial("ore", "ore.jade");

        Assert.That(inventory.AddItem(herb, 2), Is.True);
        Assert.That(CultivationBootstrap.ApplyFailureMaterialPenaltyIfEnabled(inventory, realm, false),
            Is.EqualTo(0), "Выключенный режим не трогает материалы.");
        Assert.That(inventory.GetItemCount(herb), Is.EqualTo(2));

        Assert.That(CultivationBootstrap.ApplyFailureMaterialPenaltyIfEnabled(inventory, realm, true),
            Is.EqualTo(1), "Включённый режим списывает только реально имеющийся материал.");
        Assert.That(inventory.GetItemCount(herb), Is.EqualTo(1));
        Assert.That(inventory.GetItemCount(ore), Is.EqualTo(0));

        Assert.That(inventory.AddItem(ore, 1), Is.True);
        Assert.That(CultivationBootstrap.ApplySuccessMaterialCost(inventory, realm), Is.EqualTo(2));
        Assert.That(inventory.GetItemCount(herb), Is.EqualTo(0));
        Assert.That(inventory.GetItemCount(ore), Is.EqualTo(0));
    }

    [Test]
    public void BreakthroughFailureText_MatchesMaterialPenaltySetting()
    {
        var host = Track(new GameObject("CultivationHost"));
        CultivationSystem cultivation = host.AddComponent<CultivationSystem>();
        CultivationRealm realm = MakeRealm(0, new List<string> { "herb.mortal" });
        cultivation.Initialize(new List<CultivationRealm> { realm }, 0, 1, 100, 1.45f, 0.35f);

        cultivation.ConfigureBreakthroughFailurePenalty(0.25f);
        string text = cultivation.GetBreakthroughFailurePenaltyText();
        Assert.That(text, Does.Contain("25%"));
        Assert.That(text.ToLowerInvariant(), Does.Contain("провал"));
        Assert.That(text, Does.Not.Contain("материал"),
            "При выключенном штрафе материалов текст не должен его обещать.");

        cultivation.ConfigureBreakthroughFailurePenalty(0.25f, true);
        string withMaterials = cultivation.GetBreakthroughFailurePenaltyText();
        Assert.That(withMaterials, Does.Contain("25%"));
        Assert.That(withMaterials, Does.Contain("материал"));
    }

    [Test]
    public void DaoLevel_CountsEarnedPoints_AndDoesNotDropWhenSpending()
    {
        TechniqueData sword1 = MakeTechnique("sword_1", DaoType.Sword, TechniqueKind.Active, 1, 1, 0);
        sword1.SetTree(1, new string[0], false);
        DaoSystem dao = MakeDao(out _, sword1);

        dao.AddPoints(DaoType.Sword, 10);
        Assert.That(dao.GetLevel(DaoType.Sword), Is.EqualTo(2), "10 очков = следующий уровень.");
        Assert.That(dao.GetPoints(DaoType.Sword), Is.EqualTo(10));

        Assert.That(dao.TryUnlockTechnique(sword1), Is.True);
        Assert.That(dao.GetSpentPoints(DaoType.Sword), Is.EqualTo(1));
        Assert.That(dao.GetFreePoints(DaoType.Sword), Is.EqualTo(9));
        Assert.That(dao.GetLevel(DaoType.Sword), Is.EqualTo(2),
            "Трата очков на дерево не должна снижать уровень Дао.");
        Assert.That(dao.GetUnlockBlockReason(sword1), Is.EqualTo("Изучено"));
    }

    [Test]
    public void DaoTechnique_RequiresDaoLevelAndRealm()
    {
        TechniqueData late = MakeTechnique("late", DaoType.Sword, TechniqueKind.Active, 1, 4, 1);
        late.SetTree(1, new string[0], false);
        DaoSystem dao = MakeDao(out CultivationSystem cultivation, late);

        dao.AddPoints(DaoType.Sword, 10);
        Assert.That(dao.GetLevel(DaoType.Sword), Is.EqualTo(2));
        Assert.That(dao.TryUnlockTechnique(late), Is.False, "Уровень Дао ниже требуемого.");
        Assert.That(dao.GetUnlockBlockReason(late), Does.Contain("уровень"));

        dao.AddPoints(DaoType.Sword, 30);
        Assert.That(dao.GetLevel(DaoType.Sword), Is.EqualTo(4));
        Assert.That(dao.TryUnlockTechnique(late), Is.False, "Реалм ещё недостаточен.");
        Assert.That(dao.GetUnlockBlockReason(late), Does.Contain("реалм"));

        cultivation.RestoreState(1, 1, 0, 0);
        Assert.That(dao.MeetsTreeRequirements(late), Is.True);
        Assert.That(dao.TryUnlockTechnique(late), Is.True, "После прокачки уровня и реалма техника доступна.");
    }

    [Test]
    public void Rank2And3_HaveNonTrivialCost_AndRequirePreviousRank()
    {
        TechniqueData rank1 = MakeTechnique("sword_1", DaoType.Sword, TechniqueKind.Active, 1, 1, 0);
        rank1.SetTree(1, new string[0], false);
        // Без SetTree: имитируем базовые ассеты, где unlockCost не задан (дефолт 1).
        TechniqueData rank2 = MakeTechnique("sword_2", DaoType.Sword, TechniqueKind.Block, 2, 2, 0);
        TechniqueData rank3 = MakeTechnique("sword_3", DaoType.Sword, TechniqueKind.Aura, 3, 4, 1);

        Assert.That(rank2.UnlockCost, Is.GreaterThan(1), "Ранг 2 не должен стоить 1 очко.");
        Assert.That(rank3.UnlockCost, Is.GreaterThan(1), "Ранг 3 не должен стоить 1 очко.");

        DaoSystem dao = MakeDao(out _, rank1, rank2, rank3);
        dao.AddPoints(DaoType.Sword, 20);

        Assert.That(dao.TryUnlockTechnique(rank2), Is.False,
            "Ранг 2 недоступен без техники предыдущего яруса.");
        Assert.That(dao.GetUnlockBlockReason(rank2), Does.Contain("Нужно"));

        Assert.That(dao.TryUnlockTechnique(rank1), Is.True);
        Assert.That(dao.TryUnlockTechnique(rank2), Is.True,
            "После изучения ранга 1 и при достатке очков ранг 2 открывается.");
        Assert.That(dao.GetSpentPoints(DaoType.Sword), Is.EqualTo(1 + rank2.UnlockCost));
        Assert.That(dao.GetLevel(DaoType.Sword), Is.EqualTo(3),
            "20 заработанных очков = уровень 3, трата их не снижает.");
    }
}
